package main

// The fixture's producer peer (ticket FMSWIN-0946): the fixture peer, a device of the consumer's own account,
// publishes `sftp-share` resources the way the real producer does and serves each one over real SFTP.
//
//   - DEVICE-EXCHANGE 6.2 and 27 item DI: the record carries `sealedAccess` (a box only the account's devices
//     open, context `access:<resourceId>`, the 6.2 `access` object exactly as payload) and NO clear `access`, plus
//     `hostKeyFingerprint` and `root` (item BA). `access.descriptor` is an FMSSFTP2 code (ANYWHERE-ACCESS 4.1):
//     hosts, port, user, password, SHA256 host-key fingerprint, and the exchange pair `x` + `sid`.
//   - 7.5: the server sends `open` on the peer's control stream; the peer dials a new TLS stream, says `hello`,
//     `attach`es the tunnel id and serves the SFTP host on it.
//   - 17: a PIN resource carries `protection {scheme: pin-v1}` and its host answers keyboard-interactive only,
//     with the prompts Resource, Password, PIN (see sftpserver.go).
//   - Item DI/DG: a device that enrolls after a resource was published gets the box on the next pass: a ticker
//     reseals every published resource whenever the account's set of keyed devices changed.
//
// The SERVER refuses a record whose `protection.scheme` it does not know (`protection-unsupported`, item AG),
// so an unreadable resource cannot be made with a new scheme through it. The `unsupported` fault publishes a
// kind this kit does not know instead; a reader lists it and cannot open it (`CanOpen` false).

import (
	"bytes"
	"encoding/json"
	"errors"
	"fmt"
	"net"
	"net/http"
	"os"
	"path"
	"path/filepath"
	"sort"
	"strconv"
	"strings"
	"sync"
	"time"

	"fms/exchange-server/internal/accounts"
	"fms/exchange-server/internal/wire"
)

const (
	producerKind            = "sftp-share"
	producerUnsupportedKind = "sftp-share-future"
	producerMaxFileBytes    = 64 << 20
	producerReseal          = 250 * time.Millisecond
)

// ScratchFile is one file the fixture puts into a resource's scratch folder.
type ScratchFile struct {
	Path string `json:"path"` // slash separated, relative to the folder
	Text string `json:"text"`
	Data []byte `json:"data"` // base64; wins over text
	Size int    `json:"size"` // > 0 and no text or data: that many bytes of a fixed pattern
}

// ResourceSpec is the body of POST /resources/create.
type ResourceSpec struct {
	ResourceID  string        `json:"resourceId"`
	Name        string        `json:"name"`
	RootName    string        `json:"rootName"` // the first segment of the access root; default: the name
	Root        string        `json:"root"`     // the scratch folder; default: a new one in the fixture's data directory
	Files       []ScratchFile `json:"files"`
	User        string        `json:"user"`
	Password    string        `json:"password"`
	PIN         string        `json:"pin"`
	Direct      string        `json:"direct"` // "loopback" (default), "none" (empty host list) or "dead" (a host nobody answers on)
	TunnelOnly  bool          `json:"tunnelOnly"`
	Hosts       []string      `json:"hosts"` // advertised in place of 127.0.0.1
	Unsupported bool          `json:"unsupported"`
}

// ResourceFault is the body of POST /resources/fault: every member that is present changes the state.
type ResourceFault struct {
	ResourceID     string `json:"resourceId"`
	HostKey        *bool  `json:"hostKey"`        // true: new connections show a new host key; false: the published one again
	DropAfterBytes *int64 `json:"dropAfterBytes"` // > 0 drops a connection after that many bytes of file data; 0 clears
	DropTimes      *int   `json:"dropTimes"`      // with dropAfterBytes: only that many drops, then off (0: every connection)
	Unsupported    *bool  `json:"unsupported"`    // republish with a kind the kit cannot open (or the usual one)
}

// ResourceView is what the control plane reports for one resource.
type ResourceView struct {
	ResourceID           string    `json:"resourceId"`
	ShareID              string    `json:"shareId"`
	Name                 string    `json:"name"`
	Kind                 string    `json:"kind"`
	Root                 string    `json:"root"`
	RootName             string    `json:"rootName"`
	Scratch              string    `json:"scratch"`
	User                 string    `json:"user"`
	Password             string    `json:"password"`
	PIN                  string    `json:"pin,omitempty"`
	Protected            bool      `json:"protected"`
	Direct               string    `json:"direct"`
	Hosts                []string  `json:"hosts"`
	Port                 int       `json:"port"`
	Descriptor           string    `json:"descriptor"`
	PublishedFingerprint string    `json:"publishedFingerprint"`
	Fingerprint          string    `json:"fingerprint"`
	HostKeyRotated       bool      `json:"hostKeyRotated"`
	Unsupported          bool      `json:"unsupported"`
	DropAfterBytes       int64     `json:"dropAfterBytes"`
	DropTimes            int       `json:"dropTimes"`
	SealedTo             int       `json:"sealedTo"`
	Published            bool      `json:"published"`
	Stats                SftpStats `json:"stats"`
}

type specError struct{ msg string }

func (e *specError) Error() string { return e.msg }

type prodResource struct {
	id, shareID, name, rootName, scratch string
	ownsScratch                          bool
	user, password, pin                  string
	direct                               string
	hosts                                []string
	port                                 int
	host                                 *sftpHost
	publishedFP                          string

	// guarded by Producer.mu
	unsupported bool
	published   bool
	sealedKey   string
	sealedTo    int
}

// Producer publishes and serves the fixture's sftp-share resources.
type Producer struct {
	peer       *PeerClient
	events     *FaultController
	recipients func() []Recipient
	exchange   string // the `x` of every code: the address the peer reached the exchange server on
	dir        string // where scratch folders made here live

	pubMu sync.Mutex // one publish or unpublish at a time, so a removal cannot be undone by a late reseal
	mu    sync.Mutex
	order []string
	res   map[string]*prodResource
	stop  chan struct{}
	done  chan struct{}
}

// newFixtureProducer builds the producer of a running fixture: it seals to every signed-in device of the account
// that holds an e2e key.
func newFixtureProducer(peer *PeerClient, events *FaultController, dir, exchange string, acct *accounts.Store, login string) *Producer {
	recipients := func() []Recipient {
		var out []Recipient
		for _, d := range acct.Devices(login) {
			if d.SignedOutAt != "" || d.E2EKey == nil || d.E2EKey.KEM == "" {
				continue
			}
			out = append(out, Recipient{DeviceID: d.ID, KEM: d.E2EKey.KEM})
		}
		return out
	}
	return newProducer(peer, events, dir, exchange, recipients)
}

func newProducer(peer *PeerClient, events *FaultController, dir, exchange string, recipients func() []Recipient) *Producer {
	p := &Producer{
		peer: peer, events: events, recipients: recipients, exchange: exchange, dir: dir,
		res: map[string]*prodResource{}, stop: make(chan struct{}), done: make(chan struct{}),
	}
	peer.setOpenHandler(p.handleOpen)
	go p.loop()
	return p
}

// setOpenHandler says what is done with an `open` the server sends on the peer's control stream.
func (pc *PeerClient) setOpenHandler(h func(*wire.Open)) {
	pc.mu.Lock()
	pc.onOpen = h
	pc.mu.Unlock()
}

func (p *Producer) note(kind, resourceID, status string) {
	if p.events != nil {
		p.events.Record(Event{Kind: kind, DeviceID: p.peer.DeviceID, RequestID: resourceID, Status: status})
	}
}

// --- the code and the record ---

// formEncode is application/x-www-form-urlencoded over UTF-8 as the codes write it: letters, digits and .-*_ stay,
// a space is +, everything else is %XX in capitals.
func formEncode(s string) string {
	var b strings.Builder
	for _, c := range []byte(s) {
		switch {
		case c >= 'A' && c <= 'Z', c >= 'a' && c <= 'z', c >= '0' && c <= '9', c == '.', c == '-', c == '*', c == '_':
			b.WriteByte(c)
		case c == ' ':
			b.WriteByte('+')
		default:
			fmt.Fprintf(&b, "%%%02X", c)
		}
	}
	return b.String()
}

// sftpCode writes the FMSSFTP2 code of ANYWHERE-ACCESS 4.1 (the host list may be empty: item HO).
func sftpCode(hosts []string, port int, user, password, fingerprint, exchange, shareID string) string {
	enc := make([]string, len(hosts))
	for i, h := range hosts {
		enc[i] = formEncode(h)
	}
	return "FMSSFTP2:h=" + strings.Join(enc, ",") + "&p=" + strconv.Itoa(port) + "&u=" + formEncode(user) +
		"&pw=" + formEncode(password) + "&fp=" + formEncode(fingerprint) + "&x=" + formEncode(exchange) + "&sid=" + shareID
}

func (r *prodResource) accessRoot() string { return "/" + r.rootName }

func (r *prodResource) accessJSON(exchange string) []byte {
	var buf bytes.Buffer
	enc := json.NewEncoder(&buf)
	enc.SetEscapeHTML(false)
	_ = enc.Encode(struct {
		Descriptor string `json:"descriptor"`
		Root       string `json:"root"`
	}{sftpCode(r.hosts, r.port, r.user, r.password, r.publishedFP, exchange, r.shareID), r.accessRoot()})
	return bytes.TrimSpace(buf.Bytes())
}

// currentRecipients is the account's keyed devices, the peer first, sorted, at most the box's 40.
func (p *Producer) currentRecipients() []Recipient {
	seen := map[string]bool{p.peer.DeviceID: true}
	rest := []Recipient{}
	if p.recipients != nil {
		for _, r := range p.recipients() {
			if r.DeviceID == "" || r.KEM == "" || seen[r.DeviceID] {
				continue
			}
			seen[r.DeviceID] = true
			rest = append(rest, r)
		}
	}
	sort.Slice(rest, func(i, j int) bool { return rest[i].DeviceID < rest[j].DeviceID })
	out := append([]Recipient{{DeviceID: p.peer.DeviceID, KEM: p.peer.Key.KEM}}, rest...)
	if len(out) > 40 {
		out = out[:40]
	}
	return out
}

func recipientsKey(rs []Recipient) string {
	parts := make([]string, len(rs))
	for i, r := range rs {
		parts[i] = r.DeviceID + "=" + r.KEM
	}
	return strings.Join(parts, ";")
}

// publish seals the access to recs and publishes (or republishes) the record.
func (p *Producer) publish(r *prodResource, recs []Recipient) error {
	p.pubMu.Lock()
	defer p.pubMu.Unlock()
	p.mu.Lock()
	_, held := p.res[r.id]
	unsupported := r.unsupported
	p.mu.Unlock()
	if !held {
		return errors.New("resource was removed")
	}
	box, err := SealBox(p.peer.DeviceID, p.peer.Key, recs, "access:"+r.id, r.accessJSON(p.exchange))
	if err != nil {
		return err
	}
	rec := wire.NewRecord()
	rec.SetStr("resourceId", r.id)
	rec.SetStr("deviceId", p.peer.DeviceID)
	if unsupported {
		rec.SetStr("kind", producerUnsupportedKind)
	} else {
		rec.SetStr("kind", producerKind)
	}
	rec.SetStr("name", r.name)
	rec.SetTime("updatedAt", time.Now())
	if r.pin != "" {
		rec.SetRaw("protection", json.RawMessage(`{"scheme":"pin-v1"}`))
	}
	rec.SetRaw("sealedAccess", box)
	rec.SetStr("hostKeyFingerprint", r.publishedFP)
	rec.SetStr("root", r.accessRoot())
	rec.SetStr("shareId", r.shareID)
	ans, err := p.peer.requestSync(&wire.Publish{Resource: rec.Marshal()}, 5*time.Second)
	if err != nil {
		return err
	}
	switch a := ans.(type) {
	case *wire.Published:
		p.mu.Lock()
		r.published, r.sealedKey, r.sealedTo = true, recipientsKey(recs), len(recs)
		p.mu.Unlock()
		p.note("resource-published", r.id, fmt.Sprintf("sealed to %d", len(recs)))
		return nil
	case *wire.Refused:
		return fmt.Errorf("publish refused: %s", a.Reason)
	default:
		return fmt.Errorf("publish answered %s", ans.TypeName())
	}
}

// loop reseals every published resource whenever the set of keyed devices of the account changes.
func (p *Producer) loop() {
	defer close(p.done)
	t := time.NewTicker(producerReseal)
	defer t.Stop()
	for {
		select {
		case <-p.stop:
			return
		case <-t.C:
			recs := p.currentRecipients()
			key := recipientsKey(recs)
			var due []*prodResource
			p.mu.Lock()
			for _, id := range p.order {
				if r := p.res[id]; r.published && r.sealedKey != key {
					due = append(due, r)
				}
			}
			p.mu.Unlock()
			for _, r := range due {
				if err := p.publish(r, recs); err != nil {
					p.note("resource-reseal-failed", r.id, err.Error())
				}
			}
		}
	}
}

// --- tunnels ---

// handleOpen answers the server's `open`: a new TLS stream, hello, attach, and the SFTP host on the stream.
func (p *Producer) handleOpen(o *wire.Open) {
	p.mu.Lock()
	var r *prodResource
	for _, id := range p.order {
		if c := p.res[id]; (o.ResourceID != "" && c.id == o.ResourceID) || (o.ShareID != "" && c.shareID == o.ShareID) {
			r = c
			break
		}
	}
	p.mu.Unlock()
	if r == nil {
		p.note("tunnel-open", o.ResourceID, "unknown resource")
		return
	}
	conn, err := p.peer.dial()
	if err != nil {
		return
	}
	fr := wire.NewFrameReader(conn, wire.MaxFrame)
	fw := wire.NewFrameWriter(conn, wire.MaxFrame)
	if err := fw.Write(&wire.Hello{DeviceID: p.peer.DeviceID, DeviceToken: p.peer.token, ProductVersion: "1.0.0"}); err != nil {
		_ = conn.Close()
		return
	}
	_ = conn.SetReadDeadline(time.Now().Add(5 * time.Second))
	env, err := fr.Read()
	_ = conn.SetReadDeadline(time.Time{})
	if _, ok := env.(*wire.Welcome); err != nil || !ok {
		_ = conn.Close()
		return
	}
	if err := fw.Write(&wire.Attach{TunnelID: o.TunnelID}); err != nil {
		_ = conn.Close()
		return
	}
	p.note("tunnel-open", r.id, "attached")
	r.host.Serve(conn)
}

// --- the control operations ---

func scratchBytes(f ScratchFile) []byte {
	switch {
	case f.Data != nil:
		return f.Data
	case f.Text != "" || f.Size <= 0:
		return []byte(f.Text)
	}
	b := make([]byte, f.Size)
	for i := range b {
		b[i] = byte('A' + i%26)
	}
	return b
}

// seed writes files into the scratch folder through the host's confined root.
func (h *sftpHost) seed(files []ScratchFile) error {
	for _, f := range files {
		clean := path.Clean(strings.TrimPrefix(f.Path, "/"))
		if f.Path == "" || clean == "." || f.Size < 0 || f.Size > producerMaxFileBytes {
			return &specError{"files: a path and a size up to 64 MiB are required"}
		}
		for _, seg := range strings.Split(clean, "/") {
			if !okSegment(seg) {
				return &specError{"files: " + strconv.Quote(f.Path) + " is not a plain relative path"}
			}
		}
		rel := filepath.FromSlash(clean)
		if dir := filepath.Dir(rel); dir != "." {
			if err := h.root.MkdirAll(dir, 0o755); err != nil {
				return err
			}
		}
		if err := h.root.WriteFile(rel, scratchBytes(f), 0o644); err != nil {
			return err
		}
	}
	return nil
}

func sanitizeRootName(name string) string {
	var b strings.Builder
	for _, r := range name {
		if r < 0x20 || strings.ContainsRune(`\/:*?"<>|`, r) {
			r = '_'
		}
		b.WriteRune(r)
	}
	return strings.TrimRight(b.String(), ". ")
}

// Create starts the SFTP host of a new resource and publishes it sealed to the account's devices.
func (p *Producer) Create(spec ResourceSpec) (ResourceView, error) {
	id := spec.ResourceID
	if id == "" {
		id = wire.NewID()
	} else if !wire.ValidID(id) {
		return ResourceView{}, &specError{"resourceId is not an id"}
	}
	name := strings.TrimSpace(spec.Name)
	if name == "" {
		name = "Fixture folder"
	}
	if len(name) > 256 {
		return ResourceView{}, &specError{"name is longer than 256 bytes"}
	}
	rootName := spec.RootName
	if rootName == "" {
		rootName = sanitizeRootName(name)
	}
	if !okSegment(rootName) {
		return ResourceView{}, &specError{"rootName is not a plain name"}
	}
	direct := spec.Direct
	if spec.TunnelOnly {
		direct = "none"
	}
	switch direct {
	case "":
		direct = "loopback"
	case "loopback", "none", "dead":
	default:
		return ResourceView{}, &specError{`direct must be "loopback", "none" or "dead"`}
	}
	user := spec.User
	if user == "" {
		user = "fixture"
	}
	pw := spec.Password
	if pw == "" {
		var err error
		if pw, err = randomSecret(); err != nil {
			return ResourceView{}, err
		}
	}
	if strings.ContainsAny(spec.PIN, "\r\n\x00") {
		return ResourceView{}, &specError{"pin holds a control character"}
	}

	p.mu.Lock()
	if _, held := p.res[id]; held {
		p.mu.Unlock()
		return ResourceView{}, &specError{"resource " + id + " already exists"}
	}
	p.mu.Unlock()

	scratch, owns := spec.Root, false
	if scratch == "" {
		scratch, owns = filepath.Join(p.dir, id), true
	}
	abs, err := filepath.Abs(scratch)
	if err != nil {
		return ResourceView{}, err
	}
	host, err := newSftpHost(sftpOptions{Dir: abs, RootName: rootName, User: user, Password: pw, PIN: spec.PIN})
	if err != nil {
		return ResourceView{}, err
	}
	fail := func(err error) (ResourceView, error) {
		host.Close()
		if owns {
			_ = os.RemoveAll(abs)
		}
		return ResourceView{}, err
	}
	if err := host.seed(spec.Files); err != nil {
		return fail(err)
	}
	r := &prodResource{
		id: id, shareID: wire.NewID(), name: name, rootName: rootName, scratch: abs, ownsScratch: owns,
		user: user, password: pw, pin: spec.PIN, direct: direct, host: host, publishedFP: host.OriginalFingerprint(),
		unsupported: spec.Unsupported,
	}
	switch direct {
	case "loopback":
		port, err := host.ListenDirect("127.0.0.1:0")
		if err != nil {
			return fail(err)
		}
		r.hosts, r.port = []string{"127.0.0.1"}, port
		if len(spec.Hosts) > 0 {
			r.hosts = spec.Hosts
		}
	case "dead": // a port nobody listens on: the direct connection is refused at once
		ln, err := net.Listen("tcp", "127.0.0.1:0")
		if err != nil {
			return fail(err)
		}
		r.port = ln.Addr().(*net.TCPAddr).Port
		_ = ln.Close()
		r.hosts = []string{"127.0.0.1"}
	default: // none: the producer names no direct address; the tunnel is the only way
		r.port = 22
	}

	p.mu.Lock()
	p.res[id] = r
	p.order = append(p.order, id)
	p.mu.Unlock()
	if err := p.publish(r, p.currentRecipients()); err != nil {
		p.dropResource(r, false)
		return fail(err)
	}
	return p.View(id)
}

// dropResource takes the resource out of the registry (and the directory when unpublish is set).
func (p *Producer) dropResource(r *prodResource, unpublish bool) {
	p.pubMu.Lock()
	defer p.pubMu.Unlock()
	p.mu.Lock()
	delete(p.res, r.id)
	for i, id := range p.order {
		if id == r.id {
			p.order = append(p.order[:i:i], p.order[i+1:]...)
			break
		}
	}
	p.mu.Unlock()
	if unpublish {
		_ = p.peer.send(&wire.Unpublish{ResourceID: r.id})
	}
}

func (p *Producer) get(id string) *prodResource {
	p.mu.Lock()
	defer p.mu.Unlock()
	return p.res[id]
}

func (p *Producer) view(r *prodResource) ResourceView {
	dropBytes, dropTimes := r.host.Drop()
	p.mu.Lock()
	unsupported, published, sealedTo := r.unsupported, r.published, r.sealedTo
	p.mu.Unlock()
	kind := producerKind
	if unsupported {
		kind = producerUnsupportedKind
	}
	cur := r.host.Fingerprint()
	return ResourceView{
		ResourceID: r.id, ShareID: r.shareID, Name: r.name, Kind: kind, Root: r.accessRoot(), RootName: r.rootName,
		Scratch: r.scratch, User: r.user, Password: r.password, PIN: r.pin, Protected: r.pin != "", Direct: r.direct,
		Hosts: append([]string{}, r.hosts...), Port: r.port,
		Descriptor:           sftpCode(r.hosts, r.port, r.user, r.password, r.publishedFP, p.exchange, r.shareID),
		PublishedFingerprint: r.publishedFP, Fingerprint: cur, HostKeyRotated: cur != r.publishedFP,
		Unsupported: unsupported, DropAfterBytes: dropBytes, DropTimes: dropTimes, SealedTo: sealedTo, Published: published,
		Stats: r.host.Stats(),
	}
}

// View reports one resource.
func (p *Producer) View(id string) (ResourceView, error) {
	r := p.get(id)
	if r == nil {
		return ResourceView{}, errNoResource
	}
	return p.view(r), nil
}

// List reports every resource in the order they were created.
func (p *Producer) List() []ResourceView {
	p.mu.Lock()
	rs := make([]*prodResource, 0, len(p.order))
	for _, id := range p.order {
		rs = append(rs, p.res[id])
	}
	p.mu.Unlock()
	out := make([]ResourceView, 0, len(rs))
	for _, r := range rs {
		out = append(out, p.view(r))
	}
	return out
}

var errNoResource = errors.New("no such resource")

// Fault applies the members that are present.
func (p *Producer) Fault(f ResourceFault) (ResourceView, error) {
	r := p.get(f.ResourceID)
	if r == nil {
		return ResourceView{}, errNoResource
	}
	if f.HostKey != nil {
		if err := r.host.SetHostKeyRotated(*f.HostKey); err != nil {
			return ResourceView{}, err
		}
	}
	if f.DropAfterBytes != nil {
		times := 0
		if f.DropTimes != nil {
			times = *f.DropTimes
		}
		if *f.DropAfterBytes < 0 || times < 0 {
			return ResourceView{}, &specError{"dropAfterBytes and dropTimes must not be negative"}
		}
		r.host.SetDrop(*f.DropAfterBytes, times)
	}
	if f.Unsupported != nil {
		p.mu.Lock()
		changed := r.unsupported != *f.Unsupported
		r.unsupported = *f.Unsupported
		p.mu.Unlock()
		if changed {
			if err := p.publish(r, p.currentRecipients()); err != nil {
				return ResourceView{}, err
			}
		}
	}
	return p.view(r), nil
}

// Remove unpublishes one resource and ends its host; a scratch folder made here goes with it, one the caller named stays.
func (p *Producer) Remove(id string) error {
	r := p.get(id)
	if r == nil {
		return errNoResource
	}
	p.dropResource(r, true)
	r.host.Close()
	if r.ownsScratch {
		_ = os.RemoveAll(r.scratch)
	}
	return nil
}

// RemoveAll removes every resource and returns their ids.
func (p *Producer) RemoveAll() []string {
	if p == nil {
		return nil
	}
	p.mu.Lock()
	ids := append([]string{}, p.order...)
	p.mu.Unlock()
	for _, id := range ids {
		_ = p.Remove(id)
	}
	return ids
}

// Close stops the reseal loop and every host. Nothing is unpublished: the peer's stream is closing too.
func (p *Producer) Close() {
	select {
	case <-p.stop:
		return
	default:
		close(p.stop)
	}
	<-p.done
	p.mu.Lock()
	rs := make([]*prodResource, 0, len(p.res))
	for _, r := range p.res {
		rs = append(rs, r)
	}
	p.mu.Unlock()
	for _, r := range rs {
		r.host.Close()
	}
}

// --- the control routes ---

func producerErr(w http.ResponseWriter, err error) {
	var se *specError
	switch {
	case errors.Is(err, errNoResource):
		writeErr(w, http.StatusNotFound, err.Error())
	case errors.As(err, &se):
		writeErr(w, http.StatusBadRequest, err.Error())
	default:
		writeErr(w, http.StatusBadGateway, err.Error())
	}
}

// registerProducerRoutes adds POST /resources/create, GET /resources, POST /resources/fault and POST /resources/remove.
func registerProducerRoutes(mux *http.ServeMux, f *Fixture) {
	mux.HandleFunc("POST /resources/create", func(w http.ResponseWriter, r *http.Request) {
		var spec ResourceSpec
		if err := decodeBody(r, &spec); err != nil {
			writeErr(w, http.StatusBadRequest, err.Error())
			return
		}
		view, err := f.Producer.Create(spec)
		if err != nil {
			producerErr(w, err)
			return
		}
		writeJSON(w, http.StatusOK, map[string]any{"ok": true, "resource": view})
	})

	mux.HandleFunc("GET /resources", func(w http.ResponseWriter, _ *http.Request) {
		writeJSON(w, http.StatusOK, map[string]any{"resources": f.Producer.List()})
	})

	mux.HandleFunc("POST /resources/fault", func(w http.ResponseWriter, r *http.Request) {
		var req ResourceFault
		if err := decodeBody(r, &req); err != nil {
			writeErr(w, http.StatusBadRequest, err.Error())
			return
		}
		view, err := f.Producer.Fault(req)
		if err != nil {
			producerErr(w, err)
			return
		}
		writeJSON(w, http.StatusOK, map[string]any{"ok": true, "resource": view})
	})

	mux.HandleFunc("POST /resources/remove", func(w http.ResponseWriter, r *http.Request) {
		var req struct {
			ResourceID string `json:"resourceId"`
		}
		if err := decodeBody(r, &req); err != nil {
			writeErr(w, http.StatusBadRequest, err.Error())
			return
		}
		if req.ResourceID == "" {
			writeJSON(w, http.StatusOK, map[string]any{"ok": true, "removed": f.Producer.RemoveAll()})
			return
		}
		if err := f.Producer.Remove(req.ResourceID); err != nil {
			producerErr(w, err)
			return
		}
		writeJSON(w, http.StatusOK, map[string]any{"ok": true, "removed": []string{req.ResourceID}})
	})
}
