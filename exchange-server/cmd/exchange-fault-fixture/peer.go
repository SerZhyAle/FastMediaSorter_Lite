package main

import (
	"crypto/rand"
	"crypto/tls"
	"crypto/x509"
	"encoding/json"
	"errors"
	"fmt"
	"net"
	"strings"
	"sync"
	"time"

	"fms/exchange-server/internal/tlsid"
	"fms/exchange-server/internal/wire"
)

const broadcastDescriptorSchema = 1

// SeedNoteSpec describes one note to seal and put via the fixture peer device.
type SeedNoteSpec struct {
	NoteID   string `json:"noteId"`
	Title    string `json:"title"`
	Text     string `json:"text"`
	PadBytes int    `json:"padBytes"`
	Deleted  bool   `json:"deleted"`
}

// SeededNote reports the stored noteId and assigned server revision.
type SeededNote struct {
	NoteID   string `json:"noteId"`
	Revision int64  `json:"revision"`
	StoredAt string `json:"storedAt"`
	Deleted  bool   `json:"deleted,omitempty"`
}

// CommandSendResult reports the outcome of one command-request dispatched by the peer.
type CommandSendResult struct {
	RequestID     string          `json:"requestId"`
	Mode          string          `json:"mode"`
	FromDeviceID  string          `json:"fromDeviceId,omitempty"`
	Reason        string          `json:"reason,omitempty"`
	HasBox        bool            `json:"hasBox"`
	OpenedPayload json.RawMessage `json:"openedPayload,omitempty"`
	OpenError     string          `json:"openError,omitempty"`
}

// PeerClient keeps a live TLS control stream connected as an enrolled peer device on the fixture server.
type PeerClient struct {
	DeviceID string
	Key      *DeviceKey
	events   *FaultController

	conn net.Conn
	fr   *wire.FrameReader
	fw   *wire.FrameWriter

	token    string
	dial     func() (net.Conn, error)
	keyOf    func(deviceID string) string
	inboxDir string
	received []PeerFile
	arrived  chan struct{}

	inboxDone chan struct{}
	onOpen    func(*wire.Open) // the producer's tunnel handler (producer.go), under mu

	sendMu     sync.Mutex
	reqMu      sync.Mutex
	mu         sync.Mutex
	replyWait  chan wire.Envelope
	cmdWait    map[string]chan *wire.CommandResult
	broadcasts map[string]struct{}
	closed     bool
	done       chan struct{}
}

// ConnectPeer dials addr over TLS pinned to fingerprint, enrolls as a peer device, and starts the control loop.
func ConnectPeer(addr, fingerprint, login, password, inboxDir string, keyOf func(deviceID string) string, events *FaultController) (*PeerClient, error) {
	key, err := GenerateDeviceKey()
	if err != nil {
		return nil, err
	}
	devID := wire.NewID()

	cfg := &tls.Config{
		InsecureSkipVerify: true, // Pin checked below against the server leaf fingerprint.
		MinVersion:         tls.VersionTLS12,
		VerifyPeerCertificate: func(raw [][]byte, _ [][]*x509.Certificate) error {
			if len(raw) == 0 || tlsid.Fingerprint(raw[0]) != fingerprint {
				return errors.New("peer: server certificate mismatch")
			}
			return nil
		},
	}
	dial := func() (net.Conn, error) {
		return (&tls.Dialer{NetDialer: &net.Dialer{Timeout: 5 * time.Second}, Config: cfg}).Dial("tcp", addr)
	}
	conn, err := dial()
	if err != nil {
		return nil, err
	}

	fr := wire.NewFrameReader(conn, wire.MaxFrame)
	fw := wire.NewFrameWriter(conn, wire.MaxFrame)
	if err := fw.Write(&wire.Enroll{
		Login:            login,
		Password:         password,
		DeviceID:         devID,
		DeviceName:       "Conformance Fixture Peer",
		Product:          "fms-windows",
		ProductVersion:   "1.0.0",
		Platform:         "fixture",
		Roles:            []string{wire.RoleNotes, "resource-producer", "broadcaster", wire.RoleFileInbox},
		Capabilities:     []string{wire.E2ECapability},
		KeepaliveSeconds: 20,
		E2EKey:           key.WireKey(),
	}); err != nil {
		_ = conn.Close()
		return nil, err
	}
	_ = conn.SetReadDeadline(time.Now().Add(5 * time.Second))
	env, err := fr.Read()
	_ = conn.SetReadDeadline(time.Time{})
	if err != nil {
		_ = conn.Close()
		return nil, err
	}
	enrolled, ok := env.(*wire.Enrolled)
	if !ok {
		_ = conn.Close()
		return nil, fmt.Errorf("peer: expected enrolled, got %s", env.TypeName())
	}
	fr.SetLimit(wire.MaxFrameAuth)
	fw.SetLimit(wire.MaxFrameAuth)

	// Enter control mode cleanly with a Keepalive frame.
	if err := fw.Write(&wire.Keepalive{}); err != nil {
		_ = conn.Close()
		return nil, err
	}
	_ = conn.SetReadDeadline(time.Now().Add(5 * time.Second))
	firstReply, err := fr.Read()
	_ = conn.SetReadDeadline(time.Time{})
	if err != nil || firstReply.TypeName() != wire.TypeKeepalive {
		_ = conn.Close()
		return nil, fmt.Errorf("peer: control handshake failed: %v", err)
	}

	p := &PeerClient{
		DeviceID:   devID,
		Key:        key,
		events:     events,
		conn:       conn,
		fr:         fr,
		fw:         fw,
		cmdWait:    map[string]chan *wire.CommandResult{},
		broadcasts: map[string]struct{}{},
		done:       make(chan struct{}),
		token:      enrolled.DeviceToken,
		dial:       dial,
		keyOf:      keyOf,
		inboxDir:   inboxDir,
		arrived:    make(chan struct{}, 1),
		inboxDone:  make(chan struct{}),
	}
	go p.inboxLoop()
	go p.readLoop()
	go p.keepaliveLoop()
	return p, nil
}

func (p *PeerClient) send(env wire.Envelope) error {
	p.sendMu.Lock()
	defer p.sendMu.Unlock()
	_ = p.conn.SetWriteDeadline(time.Now().Add(5 * time.Second))
	err := p.fw.Write(env)
	_ = p.conn.SetWriteDeadline(time.Time{})
	return err
}

func (p *PeerClient) readLoop() {
	defer close(p.done)
	for {
		env, err := p.fr.Read()
		if err != nil {
			p.mu.Lock()
			p.closed = true
			if p.replyWait != nil {
				close(p.replyWait)
				p.replyWait = nil
			}
			for id, ch := range p.cmdWait {
				close(ch)
				delete(p.cmdWait, id)
			}
			p.mu.Unlock()
			return
		}
		switch m := env.(type) {
		case *wire.Keepalive, *wire.Changed, *wire.NotesChanged:
			continue
		case *wire.Open:
			p.mu.Lock()
			h := p.onOpen
			p.mu.Unlock()
			if h != nil {
				go h(m)
			}
			continue
		case *wire.FileArrived:
			select {
			case p.arrived <- struct{}{}:
			default: // a pass is already due
			}
		case *wire.FileStatus:
			p.record(Event{Kind: "file-status", RequestID: m.TransferID, Status: m.Stage})
		case *wire.CommandResult:
			if p.events != nil {
				p.events.Record(Event{
					Kind:      "command-result",
					DeviceID:  m.FromDeviceID,
					RequestID: m.RequestID,
					Status:    m.Reason,
					BoxBytes:  len(m.Box),
				})
			}
			p.mu.Lock()
			ch := p.cmdWait[m.RequestID]
			if ch != nil {
				delete(p.cmdWait, m.RequestID)
			}
			p.mu.Unlock()
			if ch != nil {
				ch <- m
				close(ch)
			}
		default:
			p.mu.Lock()
			ch := p.replyWait
			if ch != nil {
				p.replyWait = nil
			}
			p.mu.Unlock()
			if ch != nil {
				ch <- env
				close(ch)
			}
		}
	}
}

func (p *PeerClient) keepaliveLoop() {
	ticker := time.NewTicker(10 * time.Second)
	defer ticker.Stop()
	for {
		select {
		case <-p.done:
			return
		case <-ticker.C:
			if err := p.send(&wire.Keepalive{}); err != nil {
				return
			}
		}
	}
}

func (p *PeerClient) requestSync(env wire.Envelope, timeout time.Duration) (wire.Envelope, error) {
	// one synchronous request at a time: the inbox pass runs beside the control handlers
	p.reqMu.Lock()
	defer p.reqMu.Unlock()

	ch := make(chan wire.Envelope, 1)
	p.mu.Lock()
	if p.closed {
		p.mu.Unlock()
		return nil, errors.New("peer: control stream is closed")
	}
	p.replyWait = ch
	p.mu.Unlock()

	if err := p.send(env); err != nil {
		p.mu.Lock()
		if p.replyWait == ch {
			p.replyWait = nil
		}
		p.mu.Unlock()
		return nil, err
	}

	timer := time.NewTimer(timeout)
	defer timer.Stop()
	select {
	case ans, ok := <-ch:
		if !ok || ans == nil {
			return nil, errors.New("peer: control stream closed while awaiting reply")
		}
		return ans, nil
	case <-timer.C:
		p.mu.Lock()
		if p.replyWait == ch {
			p.replyWait = nil
		}
		p.mu.Unlock()
		return nil, errors.New("peer: timed out awaiting reply")
	}
}

func newUUIDv4() (string, error) {
	var b [16]byte
	if _, err := rand.Read(b[:]); err != nil {
		return "", err
	}
	b[6] = (b[6] & 0x0f) | 0x40
	b[8] = (b[8] & 0x3f) | 0x80
	return fmt.Sprintf("%08x-%04x-%04x-%04x-%012x", b[0:4], b[4:6], b[6:8], b[8:10], b[10:16]), nil
}

// SeedNotes seals each requested note for the peer plus all supplied recipients and sends notes_put.
func (p *PeerClient) SeedNotes(recipients []Recipient, specs []SeedNoteSpec) ([]SeededNote, error) {
	allRecipients := make([]Recipient, 0, 1+len(recipients))
	seen := map[string]bool{p.DeviceID: true}
	allRecipients = append(allRecipients, Recipient{DeviceID: p.DeviceID, KEM: p.Key.KEM})
	for _, r := range recipients {
		if r.DeviceID == "" || r.KEM == "" || seen[r.DeviceID] {
			continue
		}
		seen[r.DeviceID] = true
		allRecipients = append(allRecipients, r)
	}

	out := make([]SeededNote, 0, len(specs))
	for i, sp := range specs {
		noteID := strings.ToLower(strings.TrimSpace(sp.NoteID))
		if noteID == "" {
			var err error
			noteID, err = newUUIDv4()
			if err != nil {
				return nil, err
			}
		}
		title := sp.Title
		if title == "" {
			title = fmt.Sprintf("Fixture note %d", i+1)
		}
		text := sp.Text
		if sp.PadBytes > len(text) {
			text += strings.Repeat("p", sp.PadBytes-len(text))
		}
		ts := time.Now().UTC().Format("2006-01-02T15:04:05.000Z")
		payloadObj := map[string]any{
			"formatVersion": 1,
			"title":         title,
			"kind":          "text",
			"text":          text,
			"createdAt":     ts,
			"updatedAt":     ts,
		}
		payload, err := json.Marshal(payloadObj)
		if err != nil {
			return nil, err
		}
		box, err := SealBox(p.DeviceID, p.Key, allRecipients, "note:"+noteID, payload)
		if err != nil {
			return nil, err
		}
		zero := int64(0)
		ans, err := p.requestSync(&wire.NotesPut{NoteID: noteID, BaseRevision: &zero, Sealed: box}, 5*time.Second)
		if err != nil {
			return nil, err
		}
		stored, ok := ans.(*wire.NotesStored)
		if !ok {
			return nil, fmt.Errorf("seed note %s failed: %+v", noteID, ans)
		}
		if sp.Deleted {
			rev := stored.Revision
			delAns, err := p.requestSync(&wire.NotesPut{NoteID: noteID, BaseRevision: &rev, Deleted: true}, 5*time.Second)
			if err != nil {
				return nil, err
			}
			delStored, ok := delAns.(*wire.NotesStored)
			if !ok {
				return nil, fmt.Errorf("delete seeded note %s failed: %+v", noteID, delAns)
			}
			stored = delStored
		}
		out = append(out, SeededNote{
			NoteID:   stored.NoteID,
			Revision: stored.Revision,
			StoredAt: stored.StoredAt,
			Deleted:  sp.Deleted,
		})
	}
	return out, nil
}

// SendCommand sends one command-request (valid, bad-seal, bad-wk, wrong-context, or corrupt-box) to target.
func (p *PeerClient) SendCommand(target Recipient, mode, verb string, args json.RawMessage, requestID string, ttlSeconds int, timeout time.Duration) (CommandSendResult, error) {
	if target.DeviceID == "" {
		return CommandSendResult{}, errors.New("target deviceId is required")
	}
	if mode == "" {
		mode = "valid"
	}
	if requestID == "" {
		requestID = "cmd-" + strings.ReplaceAll(wire.NewID(), "-", "")
		if len(requestID) > 32 {
			requestID = requestID[:32]
		}
	}
	if verb == "" {
		verb = "status"
	}
	if len(args) == 0 {
		args = json.RawMessage(`{}`)
	}
	if ttlSeconds <= 0 {
		ttlSeconds = 120
	}
	if timeout <= 0 {
		timeout = 10 * time.Second
	}

	reqPayload, err := json.Marshal(struct {
		V          int             `json:"v"`
		Verb       string          `json:"verb"`
		Args       json.RawMessage `json:"args"`
		IssuedAt   string          `json:"issuedAt"`
		TTLSeconds int             `json:"ttlSeconds"`
	}{
		V:          1,
		Verb:       verb,
		Args:       args,
		IssuedAt:   time.Now().UTC().Format(time.RFC3339),
		TTLSeconds: ttlSeconds,
	})
	if err != nil {
		return CommandSendResult{}, err
	}

	var box json.RawMessage
	switch mode {
	case "valid":
		box, err = SealBox(p.DeviceID, p.Key, []Recipient{target}, "command:"+requestID, reqPayload)
	case "bad-seal":
		box, err = SealBox(p.DeviceID, p.Key, []Recipient{target}, "command:"+requestID, reqPayload)
		if err == nil {
			box, err = TamperBoxCT(box)
		}
	case "bad-wk":
		box, err = SealBox(p.DeviceID, p.Key, []Recipient{target}, "command:"+requestID, reqPayload)
		if err == nil {
			box, err = TamperBoxWK(box)
		}
	case "wrong-context":
		box, err = SealBox(p.DeviceID, p.Key, []Recipient{target}, "command:wrong-"+requestID, reqPayload)
	case "corrupt-box":
		box, err = json.Marshal(map[string]any{
			"v":    1,
			"from": p.DeviceID,
			"ct":   "AAAA",
		})
	default:
		return CommandSendResult{}, fmt.Errorf("unknown command mode %q", mode)
	}
	if err != nil {
		return CommandSendResult{}, err
	}

	ch := make(chan *wire.CommandResult, 1)
	p.mu.Lock()
	if p.closed {
		p.mu.Unlock()
		return CommandSendResult{}, errors.New("peer: control stream is closed")
	}
	p.cmdWait[requestID] = ch
	p.mu.Unlock()

	if p.events != nil {
		p.events.Record(Event{
			Kind:      "command-send",
			DeviceID:  target.DeviceID,
			RequestID: requestID,
			Action:    mode,
		})
	}
	if err := p.send(&wire.CommandRequest{
		ToDeviceID: target.DeviceID,
		RequestID:  requestID,
		Box:        box,
	}); err != nil {
		p.mu.Lock()
		delete(p.cmdWait, requestID)
		p.mu.Unlock()
		return CommandSendResult{}, err
	}

	timer := time.NewTimer(timeout)
	defer timer.Stop()
	select {
	case res, ok := <-ch:
		if !ok || res == nil {
			return CommandSendResult{}, errors.New("peer: stream closed waiting for command-result")
		}
		out := CommandSendResult{
			RequestID:    res.RequestID,
			Mode:         mode,
			FromDeviceID: res.FromDeviceID,
			Reason:       res.Reason,
			HasBox:       len(res.Box) > 0,
		}
		if len(res.Box) > 0 && target.KEM != "" {
			opened, openErr := OpenBox(res.Box, p.DeviceID, p.Key.Priv, target.KEM, "command-result:"+requestID)
			if openErr != nil {
				out.OpenError = openErr.Error()
			} else {
				out.OpenedPayload = json.RawMessage(opened)
			}
		}
		return out, nil
	case <-timer.C:
		p.mu.Lock()
		delete(p.cmdWait, requestID)
		p.mu.Unlock()
		return CommandSendResult{}, fmt.Errorf("timed out waiting for command-result %s", requestID)
	}
}

// PublishBroadcast starts one live broadcast carrying the provided endpoint descriptors.
func (p *PeerClient) PublishBroadcast(title, mode string, endpoints []json.RawMessage) (string, error) {
	if mode == "" {
		mode = "AUDIO_ONLY"
	}
	if title == "" {
		title = "Fixture Broadcast"
	}
	bid := wire.NewID()
	recBytes, err := json.Marshal(struct {
		BroadcastID string `json:"broadcastId"`
		Mode        string `json:"mode"`
		Title       string `json:"title"`
		Descriptor  struct {
			SchemaVersion int               `json:"schemaVersion"`
			Mode          string            `json:"mode"`
			Endpoints     []json.RawMessage `json:"endpoints"`
		} `json:"descriptor"`
	}{
		BroadcastID: bid,
		Mode:        mode,
		Title:       title,
		Descriptor: struct {
			SchemaVersion int               `json:"schemaVersion"`
			Mode          string            `json:"mode"`
			Endpoints     []json.RawMessage `json:"endpoints"`
		}{
			SchemaVersion: broadcastDescriptorSchema,
			Mode:          mode,
			Endpoints:     endpoints,
		},
	})
	if err != nil {
		return "", err
	}
	ans, err := p.requestSync(&wire.BroadcastStart{Broadcast: json.RawMessage(recBytes)}, 5*time.Second)
	if err != nil {
		return "", err
	}
	started, ok := ans.(*wire.BroadcastStarted)
	if !ok {
		return "", fmt.Errorf("broadcast-start failed: %+v", ans)
	}
	p.mu.Lock()
	p.broadcasts[started.BroadcastID] = struct{}{}
	p.mu.Unlock()
	if p.events != nil {
		p.events.Record(Event{
			Kind:   "broadcast-published",
			Action: mode,
			Status: fmt.Sprintf("%d endpoints", len(endpoints)),
		})
	}
	return started.BroadcastID, nil
}

// EndBroadcast stops an active broadcast started by this peer.
func (p *PeerClient) EndBroadcast(broadcastID string) error {
	if err := p.send(&wire.BroadcastEnd{BroadcastID: broadcastID}); err != nil {
		return err
	}
	p.mu.Lock()
	delete(p.broadcasts, broadcastID)
	p.mu.Unlock()
	return nil
}

// EndAllBroadcasts ends all broadcasts published by this peer and returns their ids.
func (p *PeerClient) EndAllBroadcasts() []string {
	p.mu.Lock()
	ids := make([]string, 0, len(p.broadcasts))
	for id := range p.broadcasts {
		ids = append(ids, id)
	}
	p.broadcasts = map[string]struct{}{}
	p.mu.Unlock()
	for _, id := range ids {
		_ = p.send(&wire.BroadcastEnd{BroadcastID: id})
	}
	return ids
}

// Close closes the peer's control connection.
func (p *PeerClient) Close() {
	_ = p.send(&wire.Bye{})
	_ = p.conn.Close()
	<-p.done
	<-p.inboxDone
}
