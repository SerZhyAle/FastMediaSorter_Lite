package main

// A minimal SFTP v3 server over golang.org/x/crypto/ssh for the fixture's producer peer (ticket FMSWIN-0946).
//
// One sftpHost serves ONE scratch folder as ONE resource: a virtual root "/" holding a single directory (the
// resource's root name, the first path segment of the access `root`) that maps onto the scratch folder. Every
// file operation goes through os.Root, so a path can never leave the folder, symlinks included. The host is
// served over any net.Conn: a direct loopback listener and the server's tunnel streams use the same Serve.
//
// Auth is the shape of DEVICE-EXCHANGE 17 item AH: an ordinary resource takes the login user and password; a
// PIN resource offers keyboard-interactive only, with the three prompts Resource, Password, PIN, and refuses
// anything else - a plain password login with the right password included.
//
// Faults a test can arm: a rotated host key (the next connection shows another key than the one published) and
// a connection dropped after N bytes of file data (counted per connection, reads and writes together).

import (
	"crypto/ed25519"
	"crypto/rand"
	"crypto/subtle"
	"encoding/binary"
	"errors"
	"fmt"
	"io"
	"io/fs"
	"net"
	"os"
	"path"
	"path/filepath"
	"sort"
	"strings"
	"sync"
	"sync/atomic"
	"time"

	"golang.org/x/crypto/ssh"
)

const (
	sftpInit     = 1
	sftpVersion  = 2
	sftpOpenFile = 3
	sftpClose    = 4
	sftpRead     = 5
	sftpWrite    = 6
	sftpLstat    = 7
	sftpFstat    = 8
	sftpSetstat  = 9
	sftpFsetstat = 10
	sftpOpendir  = 11
	sftpReaddir  = 12
	sftpRemove   = 13
	sftpMkdir    = 14
	sftpRmdir    = 15
	sftpRealpath = 16
	sftpStat     = 17
	sftpRename   = 18

	sftpStatus = 101
	sftpHandle = 102
	sftpData   = 103
	sftpName   = 104
	sftpAttrs  = 105

	sftpOK          = 0
	sftpEOF         = 1
	sftpNoSuchFile  = 2
	sftpPermission  = 3
	sftpFailure     = 4
	sftpBadMessage  = 5
	sftpUnsupported = 8

	attrSize     = 0x1
	attrUIDGID   = 0x2
	attrPerm     = 0x4
	attrTime     = 0x8
	attrExtended = 0x80000000

	sftpMaxPacket   = 1 << 20
	sftpMaxReadData = 64 << 10
	sftpDirBatch    = 128
)

// sftpOptions describes one served resource.
type sftpOptions struct {
	Dir      string // the scratch folder on disk
	RootName string // the one name under "/" that maps to Dir
	User     string
	Password string
	PIN      string // set: keyboard-interactive Resource / Password / PIN only
}

// sftpStats counts what a host did; read with the getters of sftpHost.Stats.
type sftpStats struct {
	conns, logins, refusals, drops, sent, received atomic.Int64
}

// SftpStats is the readable form of the counters.
type SftpStats struct {
	Connections   int64 `json:"connections"`
	Logins        int64 `json:"logins"`
	Refusals      int64 `json:"refusals"`
	Drops         int64 `json:"drops"`
	BytesSent     int64 `json:"bytesSent"`
	BytesReceived int64 `json:"bytesReceived"`
}

type sftpHost struct {
	opt  sftpOptions
	root *os.Root

	mu        sync.Mutex
	original  ssh.Signer
	current   ssh.Signer
	dropAfter int64 // bytes of file data per connection; 0 = off
	dropTimes int   // > 0: that many more drops, then off; 0 = every connection while armed
	ln        net.Listener
	conns     map[net.Conn]struct{}
	closed    bool
	stats     sftpStats
}

func newHostSigner() (ssh.Signer, error) {
	_, priv, err := ed25519.GenerateKey(rand.Reader)
	if err != nil {
		return nil, err
	}
	return ssh.NewSignerFromKey(priv)
}

// newSftpHost opens the scratch folder (made when missing) and takes a fresh ed25519 host key.
func newSftpHost(opt sftpOptions) (*sftpHost, error) {
	if opt.RootName == "" || !okSegment(opt.RootName) || opt.User == "" || opt.Password == "" {
		return nil, errors.New("sftp: a root name, a user and a password are required")
	}
	if err := os.MkdirAll(opt.Dir, 0o755); err != nil {
		return nil, err
	}
	root, err := os.OpenRoot(opt.Dir)
	if err != nil {
		return nil, err
	}
	signer, err := newHostSigner()
	if err != nil {
		_ = root.Close()
		return nil, err
	}
	return &sftpHost{opt: opt, root: root, original: signer, current: signer, conns: map[net.Conn]struct{}{}}, nil
}

// Fingerprint is the SHA256 fingerprint of the host key a connection shows now ("SHA256:" and 43 characters).
func (h *sftpHost) Fingerprint() string {
	h.mu.Lock()
	defer h.mu.Unlock()
	return ssh.FingerprintSHA256(h.current.PublicKey())
}

// OriginalFingerprint is the fingerprint of the key the host started with.
func (h *sftpHost) OriginalFingerprint() string {
	return ssh.FingerprintSHA256(h.original.PublicKey())
}

// SetHostKeyRotated shows a fresh key to every NEW connection (true) or the original key again (false).
func (h *sftpHost) SetHostKeyRotated(rotated bool) error {
	signer := h.original
	if rotated {
		var err error
		if signer, err = newHostSigner(); err != nil {
			return err
		}
	}
	h.mu.Lock()
	h.current = signer
	h.mu.Unlock()
	return nil
}

// SetDrop arms (bytes > 0) or clears (bytes <= 0) the drop of a connection after that many bytes of file data;
// times > 0 limits it to that many drops.
func (h *sftpHost) SetDrop(bytes int64, times int) {
	h.mu.Lock()
	defer h.mu.Unlock()
	if bytes <= 0 {
		h.dropAfter, h.dropTimes = 0, 0
		return
	}
	h.dropAfter, h.dropTimes = bytes, times
}

// Drop reports the armed drop.
func (h *sftpHost) Drop() (bytes int64, times int) {
	h.mu.Lock()
	defer h.mu.Unlock()
	return h.dropAfter, h.dropTimes
}

// consumeDrop is called when a drop fired: a counted drop spends one, the last one disarms the fault.
func (h *sftpHost) consumeDrop() {
	h.mu.Lock()
	defer h.mu.Unlock()
	if h.dropTimes > 0 {
		h.dropTimes--
		if h.dropTimes == 0 {
			h.dropAfter = 0
		}
	}
}

// Stats returns the counters.
func (h *sftpHost) Stats() SftpStats {
	return SftpStats{
		Connections: h.stats.conns.Load(), Logins: h.stats.logins.Load(), Refusals: h.stats.refusals.Load(),
		Drops: h.stats.drops.Load(), BytesSent: h.stats.sent.Load(), BytesReceived: h.stats.received.Load(),
	}
}

// ListenDirect starts the direct listener on addr (loopback in the fixture) and returns the port it got.
func (h *sftpHost) ListenDirect(addr string) (int, error) {
	ln, err := net.Listen("tcp", addr)
	if err != nil {
		return 0, err
	}
	h.mu.Lock()
	if h.closed || h.ln != nil {
		h.mu.Unlock()
		_ = ln.Close()
		return 0, errors.New("sftp: closed or already listening")
	}
	h.ln = ln
	h.mu.Unlock()
	go func() {
		for {
			c, err := ln.Accept()
			if err != nil {
				return
			}
			go h.Serve(c)
		}
	}()
	return ln.Addr().(*net.TCPAddr).Port, nil
}

// Close stops the listener, ends every connection and closes the scratch folder handle (files stay).
func (h *sftpHost) Close() {
	h.mu.Lock()
	if h.closed {
		h.mu.Unlock()
		return
	}
	h.closed = true
	ln := h.ln
	conns := make([]net.Conn, 0, len(h.conns))
	for c := range h.conns {
		conns = append(conns, c)
	}
	h.mu.Unlock()
	if ln != nil {
		_ = ln.Close()
	}
	for _, c := range conns {
		_ = c.Close()
	}
	_ = h.root.Close()
}

func (h *sftpHost) track(c net.Conn) bool {
	h.mu.Lock()
	defer h.mu.Unlock()
	if h.closed {
		return false
	}
	h.conns[c] = struct{}{}
	return true
}

func (h *sftpHost) untrack(c net.Conn) {
	h.mu.Lock()
	delete(h.conns, c)
	h.mu.Unlock()
}

func ctEq(a, b string) int { return subtle.ConstantTimeCompare([]byte(a), []byte(b)) }

func (h *sftpHost) serverConfig() *ssh.ServerConfig {
	h.mu.Lock()
	signer := h.current
	h.mu.Unlock()
	cfg := &ssh.ServerConfig{MaxAuthTries: 5} // DEVICE-EXCHANGE item AH: at most 5 consecutive failed proofs
	if h.opt.PIN == "" {
		cfg.PasswordCallback = func(c ssh.ConnMetadata, pw []byte) (*ssh.Permissions, error) {
			if ctEq(c.User(), h.opt.User)&ctEq(string(pw), h.opt.Password) == 1 {
				h.stats.logins.Add(1)
				return nil, nil
			}
			h.stats.refusals.Add(1)
			return nil, errors.New("denied")
		}
	} else {
		cfg.KeyboardInteractiveCallback = func(c ssh.ConnMetadata, ask ssh.KeyboardInteractiveChallenge) (*ssh.Permissions, error) {
			answers, err := ask("", "", []string{"Resource", "Password", "PIN"}, []bool{false, false, false})
			if err == nil && len(answers) == 3 &&
				ctEq(c.User(), h.opt.User)&ctEq(answers[0], h.opt.RootName)&ctEq(answers[1], h.opt.Password)&ctEq(answers[2], h.opt.PIN) == 1 {
				h.stats.logins.Add(1)
				return nil, nil
			}
			h.stats.refusals.Add(1)
			return nil, errors.New("denied")
		}
	}
	cfg.AddHostKey(signer)
	return cfg
}

// Serve runs the SSH server and its SFTP subsystem on one connection until it ends. It closes conn.
func (h *sftpHost) Serve(conn net.Conn) {
	if !h.track(conn) {
		_ = conn.Close()
		return
	}
	defer h.untrack(conn)
	defer conn.Close()
	h.stats.conns.Add(1)
	_ = conn.SetDeadline(time.Now().Add(20 * time.Second))
	sc, chans, reqs, err := ssh.NewServerConn(conn, h.serverConfig())
	if err != nil {
		return
	}
	_ = conn.SetDeadline(time.Time{})
	defer sc.Close()
	go ssh.DiscardRequests(reqs)
	cc := &sftpConn{host: h, conn: conn, limit: -1}
	h.mu.Lock()
	if h.dropAfter > 0 {
		cc.limit = h.dropAfter
	}
	h.mu.Unlock()
	for nc := range chans {
		if nc.ChannelType() != "session" {
			_ = nc.Reject(ssh.UnknownChannelType, "session only")
			continue
		}
		ch, creqs, err := nc.Accept()
		if err != nil {
			continue
		}
		go cc.session(ch, creqs)
	}
}

// sftpConn is one accepted SSH connection: the byte budget of the drop fault belongs to it.
type sftpConn struct {
	host *sftpHost
	conn net.Conn

	mu      sync.Mutex
	limit   int64 // -1: no drop on this connection
	moved   int64
	dropped bool
}

func (c *sftpConn) session(ch ssh.Channel, reqs <-chan *ssh.Request) {
	for r := range reqs {
		var p struct{ Name string }
		if r.Type == "subsystem" && ssh.Unmarshal(r.Payload, &p) == nil && p.Name == "sftp" {
			_ = r.Reply(true, nil)
			go ssh.DiscardRequests(reqs)
			s := &sftpSession{cc: c, ch: ch, handles: map[string]*sftpOpen{}}
			s.serve()
			s.closeAll()
			// a dropped connection ends with no goodbye: the channel is not closed politely
			if !c.isDropped() {
				_ = ch.Close()
			}
			return
		}
		_ = r.Reply(false, nil)
	}
	_ = ch.Close()
}

// take books n bytes of file data against the drop budget. allowed is how many of them may move; drop says the
// connection must be dropped right after they have.
func (c *sftpConn) take(n int) (allowed int, drop bool) {
	c.mu.Lock()
	defer c.mu.Unlock()
	if c.limit < 0 {
		return n, false
	}
	remaining := c.limit - c.moved
	if remaining <= 0 {
		return 0, true
	}
	if int64(n) >= remaining {
		c.moved = c.limit
		return int(remaining), true
	}
	c.moved += int64(n)
	return n, false
}

func (c *sftpConn) isDropped() bool {
	c.mu.Lock()
	defer c.mu.Unlock()
	return c.dropped
}

// drop ends the connection as a network failure would: the bytes already sent are flushed and followed by a FIN
// (never a reset that could eat them), then the connection is closed.
func (c *sftpConn) drop() {
	c.mu.Lock()
	if c.dropped {
		c.mu.Unlock()
		return
	}
	c.dropped = true
	c.mu.Unlock()
	c.host.stats.drops.Add(1)
	c.host.consumeDrop()
	go func() {
		if cw, ok := c.conn.(interface{ CloseWrite() error }); ok {
			_ = cw.CloseWrite()
		}
		time.Sleep(150 * time.Millisecond)
		_ = c.conn.Close()
	}()
}

type sftpOpen struct {
	f       *os.File
	dir     bool
	virtual bool // the virtual "/"
	appendM bool
	rel     string // the path inside the scratch folder the handle was opened by
	entries []sftpEntry
	listed  bool
	pos     int
}

type sftpEntry struct {
	name string
	info fs.FileInfo
}

type sftpSession struct {
	cc      *sftpConn
	ch      ssh.Channel
	handles map[string]*sftpOpen
	next    int
}

func (s *sftpSession) closeAll() {
	for k, o := range s.handles {
		if o.f != nil {
			_ = o.f.Close()
		}
		delete(s.handles, k)
	}
}

// --- wire helpers ---

type sftpIn struct {
	b   []byte
	bad bool
}

func (p *sftpIn) u32() uint32 {
	if len(p.b) < 4 {
		p.bad = true
		return 0
	}
	v := binary.BigEndian.Uint32(p.b)
	p.b = p.b[4:]
	return v
}

func (p *sftpIn) u64() uint64 {
	if len(p.b) < 8 {
		p.bad = true
		return 0
	}
	v := binary.BigEndian.Uint64(p.b)
	p.b = p.b[8:]
	return v
}

func (p *sftpIn) bytes() []byte {
	n := p.u32()
	if p.bad || uint64(n) > uint64(len(p.b)) {
		p.bad = true
		return nil
	}
	v := p.b[:n]
	p.b = p.b[n:]
	return v
}

func (p *sftpIn) str() string { return string(p.bytes()) }

// sftpAttrsIn is what a request's ATTRS member said (only the parts the server acts on).
type sftpAttrsIn struct {
	size    *uint64
	atime   uint32
	mtime   uint32
	hasTime bool
}

func (p *sftpIn) attrs() sftpAttrsIn {
	var a sftpAttrsIn
	flags := p.u32()
	if flags&attrSize != 0 {
		v := p.u64()
		a.size = &v
	}
	if flags&attrUIDGID != 0 {
		p.u32()
		p.u32()
	}
	if flags&attrPerm != 0 {
		p.u32()
	}
	if flags&attrTime != 0 {
		a.atime, a.mtime, a.hasTime = p.u32(), p.u32(), true
	}
	if flags&attrExtended != 0 {
		for n := p.u32(); n > 0 && !p.bad; n-- {
			p.bytes()
			p.bytes()
		}
	}
	return a
}

type sftpOut struct{ b []byte }

func (o *sftpOut) u8(v byte) *sftpOut { o.b = append(o.b, v); return o }
func (o *sftpOut) u32(v uint32) *sftpOut {
	o.b = binary.BigEndian.AppendUint32(o.b, v)
	return o
}
func (o *sftpOut) u64(v uint64) *sftpOut {
	o.b = binary.BigEndian.AppendUint64(o.b, v)
	return o
}
func (o *sftpOut) str(v string) *sftpOut { return o.raw([]byte(v)) }
func (o *sftpOut) raw(v []byte) *sftpOut {
	o.u32(uint32(len(v)))
	o.b = append(o.b, v...)
	return o
}

func (s *sftpSession) send(o *sftpOut) error {
	pk := binary.BigEndian.AppendUint32(nil, uint32(len(o.b)))
	pk = append(pk, o.b...)
	_, err := s.ch.Write(pk)
	return err
}

func (s *sftpSession) status(id uint32, code uint32, msg string) error {
	return s.send((&sftpOut{}).u8(sftpStatus).u32(id).u32(code).str(msg).str("en"))
}

// fail answers with the status an error maps to; the message never carries a path.
func (s *sftpSession) fail(id uint32, err error) error {
	switch {
	case errors.Is(err, fs.ErrNotExist):
		return s.status(id, sftpNoSuchFile, "no such file")
	case errors.Is(err, fs.ErrPermission):
		return s.status(id, sftpPermission, "permission denied")
	case errors.Is(err, io.EOF):
		return s.status(id, sftpEOF, "end of file")
	default:
		return s.status(id, sftpFailure, "failure")
	}
}

func attrsBytes(o *sftpOut, fi fs.FileInfo) {
	if fi == nil {
		o.u32(0)
		return
	}
	mode := uint32(0o100644)
	if fi.IsDir() {
		mode = 0o040755
	}
	mt := uint32(fi.ModTime().Unix())
	o.u32(attrSize | attrPerm | attrTime).u64(uint64(fi.Size())).u32(mode).u32(mt).u32(mt)
}

func longName(fi fs.FileInfo, name string) string {
	perm := "-rw-r--r--"
	if fi.IsDir() {
		perm = "drwxr-xr-x"
	}
	return fmt.Sprintf("%s   1 fixture  fixture  %10d %s %s", perm, fi.Size(), fi.ModTime().Format("Jan _2 15:04"), name)
}

// virtualInfo is the attributes of the synthetic "/" and of nothing else.
type virtualInfo struct{ name string }

func (v virtualInfo) Name() string       { return v.name }
func (v virtualInfo) Size() int64        { return 0 }
func (v virtualInfo) Mode() fs.FileMode  { return fs.ModeDir | 0o755 }
func (v virtualInfo) ModTime() time.Time { return time.Now() }
func (v virtualInfo) IsDir() bool        { return true }
func (v virtualInfo) Sys() any           { return nil }

// --- paths ---

// okSegment accepts a name Windows and POSIX both keep as one plain file name.
func okSegment(n string) bool {
	if n == "" || n == "." || n == ".." || strings.HasSuffix(n, ".") || strings.HasSuffix(n, " ") {
		return false
	}
	for _, r := range n {
		if r < 0x20 || strings.ContainsRune(`\/:*?"<>|`, r) {
			return false
		}
	}
	return true
}

// resolve maps an SFTP path to a path inside the scratch folder ("." for the folder itself) or says it is the
// virtual "/". A path that names another root, or a name no plain file can have, is fs.ErrNotExist / ErrInvalid.
func (s *sftpSession) resolve(p string) (rel string, virtual bool, err error) {
	if p == "" || p == "." {
		p = "/"
	}
	if !strings.HasPrefix(p, "/") {
		p = "/" + p
	}
	c := path.Clean(p)
	if c == "/" {
		return "", true, nil
	}
	segs := strings.Split(c[1:], "/")
	if segs[0] != s.cc.host.opt.RootName {
		return "", false, fs.ErrNotExist
	}
	rest := segs[1:]
	for _, seg := range rest {
		if !okSegment(seg) {
			return "", false, fs.ErrInvalid
		}
	}
	if len(rest) == 0 {
		return ".", false, nil
	}
	return filepath.FromSlash(strings.Join(rest, "/")), false, nil
}

func (s *sftpSession) newHandle(o *sftpOpen) string {
	s.next++
	h := fmt.Sprintf("h%d", s.next)
	s.handles[h] = o
	return h
}

// --- the protocol loop ---

func (s *sftpSession) serve() {
	typ, body, err := s.readPacket()
	if err != nil || typ != sftpInit {
		return
	}
	_ = body
	if s.send((&sftpOut{}).u8(sftpVersion).u32(3)) != nil {
		return
	}
	for {
		typ, body, err := s.readPacket()
		if err != nil || s.cc.isDropped() {
			return
		}
		in := &sftpIn{b: body}
		id := in.u32()
		if in.bad {
			return
		}
		if s.handle(typ, id, in) != nil {
			return
		}
	}
}

func (s *sftpSession) readPacket() (byte, []byte, error) {
	var lb [4]byte
	if _, err := io.ReadFull(s.ch, lb[:]); err != nil {
		return 0, nil, err
	}
	n := binary.BigEndian.Uint32(lb[:])
	if n == 0 || n > sftpMaxPacket {
		return 0, nil, errors.New("sftp: bad packet length")
	}
	buf := make([]byte, n)
	if _, err := io.ReadFull(s.ch, buf); err != nil {
		return 0, nil, err
	}
	return buf[0], buf[1:], nil
}

// handle answers one request; a non-nil error ends the session (a write failed, a drop fired or the packet was garbage).
func (s *sftpSession) handle(typ byte, id uint32, in *sftpIn) error {
	root := s.cc.host.root
	switch typ {
	case sftpOpenFile:
		name, pflags := in.str(), in.u32()
		in.attrs()
		if in.bad {
			return errors.New("bad")
		}
		rel, virtual, err := s.resolve(name)
		if err != nil {
			return s.fail(id, err)
		}
		if virtual || rel == "." {
			return s.status(id, sftpPermission, "permission denied")
		}
		fl := os.O_RDONLY
		switch {
		case pflags&1 != 0 && pflags&2 != 0:
			fl = os.O_RDWR
		case pflags&2 != 0:
			fl = os.O_WRONLY
		}
		if pflags&4 != 0 {
			fl |= os.O_APPEND
		}
		if pflags&8 != 0 {
			fl |= os.O_CREATE
		}
		if pflags&0x10 != 0 {
			fl |= os.O_TRUNC
		}
		if pflags&0x20 != 0 {
			fl |= os.O_EXCL
		}
		f, err := root.OpenFile(rel, fl, 0o644)
		if err != nil {
			return s.fail(id, err)
		}
		h := s.newHandle(&sftpOpen{f: f, appendM: pflags&4 != 0, rel: rel})
		return s.send((&sftpOut{}).u8(sftpHandle).u32(id).str(h))
	case sftpClose:
		h := in.str()
		o := s.handles[h]
		if o == nil {
			return s.status(id, sftpFailure, "bad handle")
		}
		delete(s.handles, h)
		if o.f != nil {
			_ = o.f.Close()
		}
		return s.status(id, sftpOK, "ok")
	case sftpRead:
		h, off, want := in.str(), in.u64(), in.u32()
		o := s.handles[h]
		if in.bad || o == nil || o.f == nil || o.dir {
			return s.status(id, sftpFailure, "bad handle")
		}
		if want > sftpMaxReadData {
			want = sftpMaxReadData
		}
		buf := make([]byte, want)
		n, err := o.f.ReadAt(buf, int64(off))
		if n == 0 {
			if err == nil {
				err = io.EOF
			}
			return s.fail(id, err)
		}
		allowed, drop := s.cc.take(n)
		if allowed == 0 {
			s.cc.drop()
			return errors.New("dropped")
		}
		s.cc.host.stats.sent.Add(int64(allowed))
		if err := s.send((&sftpOut{}).u8(sftpData).u32(id).raw(buf[:allowed])); err != nil {
			return err
		}
		if drop {
			s.cc.drop()
			return errors.New("dropped")
		}
		return nil
	case sftpWrite:
		h, off, data := in.str(), in.u64(), in.bytes()
		o := s.handles[h]
		if in.bad || o == nil || o.f == nil || o.dir {
			return s.status(id, sftpFailure, "bad handle")
		}
		allowed, drop := s.cc.take(len(data))
		var werr error
		if allowed > 0 {
			if o.appendM {
				_, werr = o.f.Write(data[:allowed])
			} else {
				_, werr = o.f.WriteAt(data[:allowed], int64(off))
			}
			s.cc.host.stats.received.Add(int64(allowed))
		}
		if drop {
			s.cc.drop()
			return errors.New("dropped")
		}
		if werr != nil {
			return s.fail(id, werr)
		}
		return s.status(id, sftpOK, "ok")
	case sftpStat, sftpLstat:
		rel, virtual, err := s.resolve(in.str())
		if err != nil {
			return s.fail(id, err)
		}
		var fi fs.FileInfo
		if virtual {
			fi = virtualInfo{name: "/"}
		} else if fi, err = root.Stat(rel); err != nil {
			return s.fail(id, err)
		}
		o := (&sftpOut{}).u8(sftpAttrs).u32(id)
		attrsBytes(o, fi)
		return s.send(o)
	case sftpFstat:
		o := s.handles[in.str()]
		if o == nil {
			return s.status(id, sftpFailure, "bad handle")
		}
		var fi fs.FileInfo = virtualInfo{name: "/"}
		if o.f != nil {
			var err error
			if fi, err = o.f.Stat(); err != nil {
				return s.fail(id, err)
			}
		}
		out := (&sftpOut{}).u8(sftpAttrs).u32(id)
		attrsBytes(out, fi)
		return s.send(out)
	case sftpSetstat, sftpFsetstat:
		var rel string
		var f *os.File
		if typ == sftpSetstat {
			r, virtual, err := s.resolve(in.str())
			if err != nil {
				return s.fail(id, err)
			}
			if virtual {
				return s.status(id, sftpPermission, "permission denied")
			}
			rel = r
		} else if o := s.handles[in.str()]; o != nil && o.f != nil {
			f, rel = o.f, o.rel
		} else {
			return s.status(id, sftpFailure, "bad handle")
		}
		a := in.attrs()
		if in.bad {
			return errors.New("bad")
		}
		if a.size != nil {
			if f == nil {
				tf, err := root.OpenFile(rel, os.O_WRONLY, 0)
				if err != nil {
					return s.fail(id, err)
				}
				defer tf.Close()
				f = tf
			}
			if err := f.Truncate(int64(*a.size)); err != nil {
				return s.fail(id, err)
			}
		}
		if a.hasTime && rel != "" {
			if err := root.Chtimes(rel, time.Unix(int64(a.atime), 0), time.Unix(int64(a.mtime), 0)); err != nil {
				return s.fail(id, err)
			}
		}
		return s.status(id, sftpOK, "ok")
	case sftpOpendir:
		rel, virtual, err := s.resolve(in.str())
		if err != nil {
			return s.fail(id, err)
		}
		if virtual {
			h := s.newHandle(&sftpOpen{dir: true, virtual: true})
			return s.send((&sftpOut{}).u8(sftpHandle).u32(id).str(h))
		}
		f, err := root.Open(rel)
		if err != nil {
			return s.fail(id, err)
		}
		if fi, err := f.Stat(); err != nil || !fi.IsDir() {
			_ = f.Close()
			return s.status(id, sftpFailure, "not a directory")
		}
		h := s.newHandle(&sftpOpen{f: f, dir: true})
		return s.send((&sftpOut{}).u8(sftpHandle).u32(id).str(h))
	case sftpReaddir:
		o := s.handles[in.str()]
		if o == nil || !o.dir {
			return s.status(id, sftpFailure, "bad handle")
		}
		if !o.listed {
			o.listed = true
			if o.virtual {
				o.entries = []sftpEntry{{name: s.cc.host.opt.RootName, info: virtualInfo{name: s.cc.host.opt.RootName}}}
			} else {
				des, err := o.f.ReadDir(-1)
				if err != nil {
					return s.fail(id, err)
				}
				sort.Slice(des, func(i, j int) bool { return des[i].Name() < des[j].Name() })
				for _, de := range des {
					if fi, err := de.Info(); err == nil {
						o.entries = append(o.entries, sftpEntry{name: de.Name(), info: fi})
					}
				}
			}
		}
		if o.pos >= len(o.entries) {
			return s.status(id, sftpEOF, "end of file")
		}
		batch := o.entries[o.pos:]
		if len(batch) > sftpDirBatch {
			batch = batch[:sftpDirBatch]
		}
		o.pos += len(batch)
		out := (&sftpOut{}).u8(sftpName).u32(id).u32(uint32(len(batch)))
		for _, e := range batch {
			out.str(e.name).str(longName(e.info, e.name))
			attrsBytes(out, e.info)
		}
		return s.send(out)
	case sftpRealpath:
		p := in.str()
		if p == "" || p == "." {
			p = "/"
		}
		if !strings.HasPrefix(p, "/") {
			p = "/" + p
		}
		c := path.Clean(p)
		out := (&sftpOut{}).u8(sftpName).u32(id).u32(1).str(c).str(c)
		attrsBytes(out, nil)
		return s.send(out)
	case sftpRemove, sftpRmdir:
		rel, virtual, err := s.resolve(in.str())
		if err != nil {
			return s.fail(id, err)
		}
		if virtual || rel == "." {
			return s.status(id, sftpPermission, "permission denied")
		}
		fi, err := root.Lstat(rel)
		if err != nil {
			return s.fail(id, err)
		}
		if fi.IsDir() != (typ == sftpRmdir) {
			return s.status(id, sftpFailure, "wrong kind")
		}
		if err := root.Remove(rel); err != nil {
			return s.fail(id, err)
		}
		return s.status(id, sftpOK, "ok")
	case sftpMkdir:
		name := in.str()
		in.attrs()
		rel, virtual, err := s.resolve(name)
		if err != nil {
			return s.fail(id, err)
		}
		if virtual || rel == "." {
			return s.status(id, sftpFailure, "exists")
		}
		if err := root.Mkdir(rel, 0o755); err != nil {
			return s.fail(id, err)
		}
		return s.status(id, sftpOK, "ok")
	case sftpRename:
		from, to := in.str(), in.str()
		a, av, aerr := s.resolve(from)
		b, bv, berr := s.resolve(to)
		switch {
		case aerr != nil:
			return s.fail(id, aerr)
		case berr != nil:
			return s.fail(id, berr)
		case av || bv || a == "." || b == ".":
			return s.status(id, sftpPermission, "permission denied")
		}
		if _, err := root.Lstat(b); err == nil {
			return s.status(id, sftpFailure, "target exists")
		}
		if err := root.Rename(a, b); err != nil {
			return s.fail(id, err)
		}
		return s.status(id, sftpOK, "ok")
	default:
		return s.status(id, sftpUnsupported, "unsupported")
	}
}
