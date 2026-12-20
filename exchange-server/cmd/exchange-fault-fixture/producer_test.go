package main

// Tests of the fixture's SFTP host (sftpserver.go) and producer peer (producer.go), ticket FMSWIN-0946.
// Everything runs on loopback with temp directories; the client below is a tiny SFTP v3 client over
// golang.org/x/crypto/ssh, so the host is exercised the way a real client reaches it.

import (
	"bytes"
	"encoding/binary"
	"encoding/json"
	"errors"
	"fmt"
	"io"
	"net"
	"net/http"
	"net/url"
	"os"
	"path/filepath"
	"slices"
	"strings"
	"testing"
	"time"

	"golang.org/x/crypto/ssh"

	"fms/exchange-server/internal/testkit"
	"fms/exchange-server/internal/wire"
)

// --- a tiny SFTP v3 client ---

type sftpStatusError struct {
	code uint32
	msg  string
}

func (e *sftpStatusError) Error() string { return fmt.Sprintf("sftp status %d: %s", e.code, e.msg) }

func isSftpStatus(err error, code uint32) bool {
	var se *sftpStatusError
	return errors.As(err, &se) && se.code == code
}

type sftpTestClient struct {
	conn net.Conn
	sc   ssh.Conn
	ch   ssh.Channel
	next uint32
}

func hostKeyIs(want string) ssh.HostKeyCallback {
	return func(_ string, _ net.Addr, k ssh.PublicKey) error {
		if got := ssh.FingerprintSHA256(k); want != "" && got != want {
			return fmt.Errorf("host key %s, want %s", got, want)
		}
		return nil
	}
}

// newSftpClient runs the SSH handshake over conn and starts the sftp subsystem.
func newSftpClient(conn net.Conn, user string, auth ssh.AuthMethod, wantFP string) (*sftpTestClient, error) {
	_ = conn.SetDeadline(time.Now().Add(10 * time.Second))
	cfg := &ssh.ClientConfig{User: user, Auth: []ssh.AuthMethod{auth}, HostKeyCallback: hostKeyIs(wantFP)}
	sc, chans, reqs, err := ssh.NewClientConn(conn, "fixture", cfg)
	if err != nil {
		_ = conn.Close()
		return nil, err
	}
	go ssh.DiscardRequests(reqs)
	go func() {
		for nc := range chans {
			_ = nc.Reject(ssh.Prohibited, "no")
		}
	}()
	ch, creqs, err := sc.OpenChannel("session", nil)
	if err != nil {
		_ = sc.Close()
		return nil, err
	}
	go ssh.DiscardRequests(creqs)
	ok, err := ch.SendRequest("subsystem", true, ssh.Marshal(struct{ Name string }{"sftp"}))
	if err != nil || !ok {
		_ = sc.Close()
		return nil, fmt.Errorf("sftp subsystem refused: %v", err)
	}
	c := &sftpTestClient{conn: conn, sc: sc, ch: ch}
	if _, err := ch.Write(binary.BigEndian.AppendUint32(nil, 5)); err != nil {
		_ = sc.Close()
		return nil, err
	}
	if _, err := ch.Write((&sftpOut{}).u8(sftpInit).u32(3).b); err != nil {
		_ = sc.Close()
		return nil, err
	}
	typ, in, err := c.readPacket()
	if err != nil || typ != sftpVersion || in.u32() != 3 {
		_ = sc.Close()
		return nil, fmt.Errorf("sftp init answered type %d: %v", typ, err)
	}
	return c, nil
}

func dialSftp(addr, user string, auth ssh.AuthMethod, wantFP string) (*sftpTestClient, error) {
	conn, err := net.DialTimeout("tcp", addr, 3*time.Second)
	if err != nil {
		return nil, err
	}
	return newSftpClient(conn, user, auth, wantFP)
}

func (c *sftpTestClient) close() { _ = c.sc.Close() }

func (c *sftpTestClient) readPacket() (byte, *sftpIn, error) {
	var lb [4]byte
	if _, err := io.ReadFull(c.ch, lb[:]); err != nil {
		return 0, nil, err
	}
	n := binary.BigEndian.Uint32(lb[:])
	if n == 0 || n > sftpMaxPacket {
		return 0, nil, fmt.Errorf("bad packet length %d", n)
	}
	buf := make([]byte, n)
	if _, err := io.ReadFull(c.ch, buf); err != nil {
		return 0, nil, err
	}
	return buf[0], &sftpIn{b: buf[1:]}, nil
}

// request sends one packet and reads its answer; a status other than OK comes back as *sftpStatusError.
func (c *sftpTestClient) request(typ byte, build func(*sftpOut)) (byte, *sftpIn, error) {
	c.next++
	o := (&sftpOut{}).u8(typ).u32(c.next)
	if build != nil {
		build(o)
	}
	pk := binary.BigEndian.AppendUint32(nil, uint32(len(o.b)))
	if _, err := c.ch.Write(append(pk, o.b...)); err != nil {
		return 0, nil, err
	}
	rt, in, err := c.readPacket()
	if err != nil {
		return 0, nil, err
	}
	if id := in.u32(); id != c.next {
		return 0, nil, fmt.Errorf("answer %d to request %d", id, c.next)
	}
	if rt == sftpStatus {
		if code, msg := in.u32(), in.str(); code != sftpOK {
			return rt, nil, &sftpStatusError{code, msg}
		}
	}
	return rt, in, nil
}

func (c *sftpTestClient) status(typ byte, build func(*sftpOut)) error {
	rt, _, err := c.request(typ, build)
	if err == nil && rt != sftpStatus {
		return fmt.Errorf("answer of type %d, want a status", rt)
	}
	return err
}

func (c *sftpTestClient) open(p string, flags uint32) (string, error) {
	rt, in, err := c.request(sftpOpenFile, func(o *sftpOut) { o.str(p).u32(flags).u32(0) })
	if err != nil {
		return "", err
	}
	if rt != sftpHandle {
		return "", fmt.Errorf("open answered type %d", rt)
	}
	return in.str(), nil
}

func (c *sftpTestClient) closeHandle(h string) error {
	return c.status(sftpClose, func(o *sftpOut) { o.str(h) })
}

func (c *sftpTestClient) list(p string) ([]string, error) {
	rt, in, err := c.request(sftpOpendir, func(o *sftpOut) { o.str(p) })
	if err != nil {
		return nil, err
	}
	if rt != sftpHandle {
		return nil, fmt.Errorf("opendir answered type %d", rt)
	}
	h := in.str()
	var names []string
	for {
		_, in, err := c.request(sftpReaddir, func(o *sftpOut) { o.str(h) })
		if isSftpStatus(err, sftpEOF) {
			break
		}
		if err != nil {
			return names, err
		}
		for n := in.u32(); n > 0; n-- {
			names = append(names, in.str())
			in.str()
			in.attrs()
		}
	}
	return names, c.closeHandle(h)
}

func (c *sftpTestClient) stat(p string) (size uint64, dir bool, err error) {
	_, in, err := c.request(sftpStat, func(o *sftpOut) { o.str(p) })
	if err != nil {
		return 0, false, err
	}
	flags := in.u32()
	if flags&attrSize != 0 {
		size = in.u64()
	}
	if flags&attrPerm != 0 {
		dir = in.u32()&0o170000 == 0o040000
	}
	return size, dir, nil
}

// readFile reads p in chunks of the given size; on a failure it returns what arrived so far with the error.
func (c *sftpTestClient) readFile(p string, chunk uint32) ([]byte, error) {
	h, err := c.open(p, 1)
	if err != nil {
		return nil, err
	}
	var data []byte
	for {
		_, in, err := c.request(sftpRead, func(o *sftpOut) { o.str(h).u64(uint64(len(data))).u32(chunk) })
		if isSftpStatus(err, sftpEOF) {
			break
		}
		if err != nil {
			return data, err
		}
		data = append(data, in.bytes()...)
	}
	return data, c.closeHandle(h)
}

// writeFile creates or truncates p and writes data in chunks; on a failure it returns the error at once.
func (c *sftpTestClient) writeFile(p string, data []byte, chunk int) error {
	h, err := c.open(p, 2|8|0x10) // WRITE | CREAT | TRUNC
	if err != nil {
		return err
	}
	for off := 0; off < len(data); off += chunk {
		end := min(off+chunk, len(data))
		if err := c.status(sftpWrite, func(o *sftpOut) { o.str(h).u64(uint64(off)).raw(data[off:end]) }); err != nil {
			return err
		}
	}
	return c.closeHandle(h)
}

func pattern(n int) []byte {
	b := make([]byte, n)
	for i := range b {
		b[i] = byte('A' + i%26)
	}
	return b
}

func kiAuth(seen *[]string, answers ...string) ssh.AuthMethod {
	return ssh.KeyboardInteractive(func(_, _ string, questions []string, _ []bool) ([]string, error) {
		*seen = append(*seen, questions...)
		return answers, nil
	})
}

// --- the host on its own ---

func testHost(t *testing.T, opt sftpOptions) (*sftpHost, string) {
	t.Helper()
	if opt.Dir == "" {
		opt.Dir = t.TempDir()
	}
	if opt.RootName == "" {
		opt.RootName = "Share"
	}
	if opt.User == "" {
		opt.User = "u"
	}
	if opt.Password == "" {
		opt.Password = "p"
	}
	h, err := newSftpHost(opt)
	if err != nil {
		t.Fatal(err)
	}
	t.Cleanup(h.Close)
	port, err := h.ListenDirect("127.0.0.1:0")
	if err != nil {
		t.Fatal(err)
	}
	return h, fmt.Sprintf("127.0.0.1:%d", port)
}

func TestSftpHostFileOperationsAndConfinement(t *testing.T) {
	dir := t.TempDir()
	scratch := filepath.Join(dir, "scratch")
	h, addr := testHost(t, sftpOptions{Dir: scratch})
	c, err := dialSftp(addr, "u", ssh.Password("p"), h.OriginalFingerprint())
	if err != nil {
		t.Fatal(err)
	}
	defer c.close()

	if got, err := c.list("/"); err != nil || !slices.Equal(got, []string{"Share"}) {
		t.Fatalf("list /: %v %v", got, err)
	}
	if err := c.writeFile("/Share/a.txt", []byte("hello"), 4096); err != nil {
		t.Fatal(err)
	}
	if err := c.status(sftpMkdir, func(o *sftpOut) { o.str("/Share/sub").u32(0) }); err != nil {
		t.Fatal(err)
	}
	big := pattern(200_000)
	if err := c.writeFile("/Share/sub/b.bin", big, 32_768); err != nil {
		t.Fatal(err)
	}
	if disk, err := os.ReadFile(filepath.Join(scratch, "sub", "b.bin")); err != nil || !bytes.Equal(disk, big) {
		t.Fatalf("file on disk: %d bytes, %v", len(disk), err)
	}
	if got, err := c.readFile("/Share/sub/b.bin", 30_000); err != nil || !bytes.Equal(got, big) {
		t.Fatalf("read back: %d bytes, %v", len(got), err)
	}
	if size, isDir, err := c.stat("/Share/a.txt"); err != nil || size != 5 || isDir {
		t.Fatalf("stat file: %d %v %v", size, isDir, err)
	}
	if _, isDir, err := c.stat("/Share/sub"); err != nil || !isDir {
		t.Fatalf("stat dir: %v %v", isDir, err)
	}
	if got, err := c.list("/Share"); err != nil || !slices.Equal(got, []string{"a.txt", "sub"}) {
		t.Fatalf("list /Share: %v %v", got, err)
	}
	if err := c.status(sftpRename, func(o *sftpOut) { o.str("/Share/a.txt").str("/Share/c.txt") }); err != nil {
		t.Fatal(err)
	}
	if _, err := c.readFile("/Share/a.txt", 100); !isSftpStatus(err, sftpNoSuchFile) {
		t.Fatalf("read of a renamed file: %v", err)
	}
	if err := c.status(sftpRmdir, func(o *sftpOut) { o.str("/Share/sub") }); err == nil {
		t.Fatal("rmdir removed a folder that holds a file")
	}
	for _, step := range []struct {
		typ  byte
		path string
	}{{sftpRemove, "/Share/c.txt"}, {sftpRemove, "/Share/sub/b.bin"}, {sftpRmdir, "/Share/sub"}} {
		if err := c.status(step.typ, func(o *sftpOut) { o.str(step.path) }); err != nil {
			t.Fatalf("%d %s: %v", step.typ, step.path, err)
		}
	}
	if got, err := c.list("/Share"); err != nil || len(got) != 0 {
		t.Fatalf("list of an emptied folder: %v %v", got, err)
	}

	// nothing outside the one root is reachable
	for _, p := range []string{"/Share/../outside", "/Other/x", "/etc/passwd", "/Share/../../x"} {
		if _, _, err := c.stat(p); !isSftpStatus(err, sftpNoSuchFile) {
			t.Fatalf("stat %s: %v", p, err)
		}
	}
	for _, p := range []string{"/Share/a:b", "/Share/x*", "/Share/dir./y", `/Share/back\slash`} {
		if _, err := c.readFile(p, 100); err == nil || isSftpStatus(err, sftpEOF) {
			t.Fatalf("read %s answered %v", p, err)
		}
	}
	if err := c.writeFile("/Share", []byte("x"), 10); err == nil {
		t.Fatal("the root itself was opened for writing")
	}
	outside := filepath.Join(dir, "outside")
	if err := os.MkdirAll(outside, 0o755); err != nil {
		t.Fatal(err)
	}
	if err := os.WriteFile(filepath.Join(outside, "secret.txt"), []byte("secret"), 0o644); err != nil {
		t.Fatal(err)
	}
	if err := os.Symlink(outside, filepath.Join(scratch, "link")); err != nil {
		t.Logf("symlink check skipped: %v", err)
	} else if got, err := c.readFile("/Share/link/secret.txt", 100); err == nil {
		t.Fatalf("a link led out of the scratch folder: %q", got)
	}
}

func TestSftpHostLoginsAreCounted(t *testing.T) {
	h, addr := testHost(t, sftpOptions{})
	if c, err := dialSftp(addr, "u", ssh.Password("wrong"), ""); err == nil {
		c.close()
		t.Fatal("a wrong password was accepted")
	}
	if c, err := dialSftp(addr, "other", ssh.Password("p"), ""); err == nil {
		c.close()
		t.Fatal("a wrong user was accepted")
	}
	c, err := dialSftp(addr, "u", ssh.Password("p"), "")
	if err != nil {
		t.Fatal(err)
	}
	c.close()
	if st := h.Stats(); st.Logins != 1 || st.Refusals < 2 || st.Connections != 3 {
		t.Fatalf("stats: %+v", st)
	}
}

func TestSftpHostPinPrompts(t *testing.T) {
	_, addr := testHost(t, sftpOptions{PIN: "2468"})

	var seen []string
	c, err := dialSftp(addr, "u", kiAuth(&seen, "Share", "p", "2468"), "")
	if err != nil {
		t.Fatal(err)
	}
	if got, err := c.list("/Share"); err != nil || len(got) != 0 {
		t.Fatalf("list after a right proof: %v %v", got, err)
	}
	c.close()
	if !slices.Equal(seen, []string{"Resource", "Password", "PIN"}) {
		t.Fatalf("prompts: %q", seen)
	}

	for name, answers := range map[string][]string{
		"wrong pin":      {"Share", "p", "0000"},
		"wrong password": {"Share", "nope", "2468"},
		"wrong resource": {"Elsewhere", "p", "2468"},
		"no pin":         {"Share", "p", ""},
	} {
		var s []string
		if c, err := dialSftp(addr, "u", kiAuth(&s, answers...), ""); err == nil {
			c.close()
			t.Fatalf("%s: the proof was accepted", name)
		}
	}
	if c, err := dialSftp(addr, "u", ssh.Password("p"), ""); err == nil {
		c.close()
		t.Fatal("password authentication was offered on a PIN resource")
	}
}

func TestSftpHostDropsAfterBytes(t *testing.T) {
	scratch := t.TempDir()
	if err := os.WriteFile(filepath.Join(scratch, "big.bin"), pattern(100_000), 0o644); err != nil {
		t.Fatal(err)
	}
	h, addr := testHost(t, sftpOptions{Dir: scratch})
	h.SetDrop(5000, 1)

	c, err := dialSftp(addr, "u", ssh.Password("p"), "")
	if err != nil {
		t.Fatal(err)
	}
	got, err := c.readFile("/Share/big.bin", 1000)
	c.close()
	if err == nil || isSftpStatus(err, sftpEOF) {
		t.Fatalf("the read of a dropped connection ended with %v", err)
	}
	if len(got) != 5000 || !bytes.Equal(got, pattern(5000)) {
		t.Fatalf("got %d bytes before the drop, want exactly 5000", len(got))
	}
	if st := h.Stats(); st.Drops != 1 || st.BytesSent != 5000 {
		t.Fatalf("stats: %+v", st)
	}
	if b, n := h.Drop(); b != 0 || n != 0 {
		t.Fatalf("a drop that was asked for once stays armed: %d %d", b, n)
	}

	c, err = dialSftp(addr, "u", ssh.Password("p"), "")
	if err != nil {
		t.Fatal(err)
	}
	defer c.close()
	if all, err := c.readFile("/Share/big.bin", 8192); err != nil || len(all) != 100_000 {
		t.Fatalf("read after the drop was spent: %d bytes, %v", len(all), err)
	}

	// an upload is cut the same way: the file keeps exactly what arrived
	h.SetDrop(1000, 0)
	w, err := dialSftp(addr, "u", ssh.Password("p"), "")
	if err != nil {
		t.Fatal(err)
	}
	defer w.close()
	if err := w.writeFile("/Share/up.bin", pattern(3000), 500); err == nil {
		t.Fatal("an upload through a dropping host finished")
	}
	if disk, err := os.ReadFile(filepath.Join(scratch, "up.bin")); err != nil || len(disk) != 1000 {
		t.Fatalf("upload left %d bytes, %v", len(disk), err)
	}
	if b, n := h.Drop(); b != 1000 || n != 0 {
		t.Fatalf("an unlimited drop was disarmed: %d %d", b, n)
	}
}

func TestSftpHostKeyRotation(t *testing.T) {
	h, addr := testHost(t, sftpOptions{})
	original := h.OriginalFingerprint()
	if !strings.HasPrefix(original, "SHA256:") || len(original) != len("SHA256:")+43 {
		t.Fatalf("fingerprint %q", original)
	}
	connect := func() error {
		c, err := dialSftp(addr, "u", ssh.Password("p"), original)
		if err == nil {
			c.close()
		}
		return err
	}
	if err := connect(); err != nil {
		t.Fatal(err)
	}
	if err := h.SetHostKeyRotated(true); err != nil {
		t.Fatal(err)
	}
	if h.Fingerprint() == original || h.OriginalFingerprint() != original {
		t.Fatalf("rotation: shown %s, original %s", h.Fingerprint(), h.OriginalFingerprint())
	}
	if err := connect(); err == nil || !strings.Contains(err.Error(), "host key") {
		t.Fatalf("a rotated host key was accepted: %v", err)
	}
	if err := h.SetHostKeyRotated(false); err != nil {
		t.Fatal(err)
	}
	if err := connect(); err != nil {
		t.Fatalf("after the key was restored: %v", err)
	}
}

func TestSftpCodeRoundTrip(t *testing.T) {
	code := sftpCode([]string{"192.168.1.5", "nas.local"}, 2222, "us er", "p&w=ü;,", "SHA256:abc+/def", "10.0.2.2:8443", "SID_-")
	const want = "FMSSFTP2:h=192.168.1.5,nas.local&p=2222&u=us+er&pw=p%26w%3D%C3%BC%3B%2C&fp=SHA256%3Aabc%2B%2Fdef&x=10.0.2.2%3A8443&sid=SID_-"
	if code != want {
		t.Fatalf("code\n got %s\nwant %s", code, want)
	}
	pc := parseSftpCode(t, code)
	if !slices.Equal(pc.hosts, []string{"192.168.1.5", "nas.local"}) || pc.port != 2222 || pc.user != "us er" ||
		pc.pw != "p&w=ü;," || pc.fp != "SHA256:abc+/def" || pc.x != "10.0.2.2:8443" || pc.sid != "SID_-" {
		t.Fatalf("parsed %+v", pc)
	}
	if got := parseSftpCode(t, sftpCode(nil, 22, "u", "p", "SHA256:z", "h:1", "s")); len(got.hosts) != 0 {
		t.Fatalf("a tunnel-only code holds hosts: %+v", got)
	}
}

// --- the producer on a running fixture ---

type parsedCode struct {
	hosts           []string
	port            int
	user, pw, fp, x string
	sid             string
}

func parseSftpCode(t *testing.T, code string) parsedCode {
	t.Helper()
	rest, ok := strings.CutPrefix(code, "FMSSFTP2:")
	if !ok {
		t.Fatalf("not an FMSSFTP2 code: %q", code)
	}
	q, err := url.ParseQuery(rest)
	if err != nil {
		t.Fatal(err)
	}
	var pc parsedCode
	if h := q.Get("h"); h != "" {
		pc.hosts = strings.Split(h, ",")
	}
	_, _ = fmt.Sscanf(q.Get("p"), "%d", &pc.port)
	pc.user, pc.pw, pc.fp, pc.x, pc.sid = q.Get("u"), q.Get("pw"), q.Get("fp"), q.Get("x"), q.Get("sid")
	return pc
}

type resourceReply struct {
	OK       bool         `json:"ok"`
	Error    string       `json:"error"`
	Resource ResourceView `json:"resource"`
	Removed  []string     `json:"removed"`
}

func (h *testHarness) createResource(t *testing.T, spec ResourceSpec) ResourceView {
	t.Helper()
	var r resourceReply
	if code := h.postJSON(t, "/resources/create", spec, &r); code != http.StatusOK || !r.OK {
		t.Fatalf("create %+v: %d %+v", spec, code, r)
	}
	return r.Resource
}

func (h *testHarness) faultResource(t *testing.T, body map[string]any) ResourceView {
	t.Helper()
	var r resourceReply
	if code := h.postJSON(t, "/resources/fault", body, &r); code != http.StatusOK || !r.OK {
		t.Fatalf("fault %v: %d %+v", body, code, r)
	}
	return r.Resource
}

func (h *testHarness) resources(t *testing.T) []ResourceView {
	t.Helper()
	var r struct {
		Resources []ResourceView `json:"resources"`
	}
	if code := h.getJSON(t, "/resources", &r); code != http.StatusOK {
		t.Fatalf("GET /resources: %d", code)
	}
	return r.Resources
}

type dirRecord map[string]json.RawMessage

func (r dirRecord) str(key string) string {
	var s string
	_ = json.Unmarshal(r[key], &s)
	return s
}

func directoryRecords(t *testing.T, c *simClient) map[string]dirRecord {
	t.Helper()
	if err := c.fw.Write(&wire.List{}); err != nil {
		t.Fatal(err)
	}
	dir, ok := c.readNonHint(t).(*wire.Directory)
	if !ok {
		t.Fatal("the answer to list is not a directory")
	}
	out := map[string]dirRecord{}
	for _, raw := range dir.Resources {
		var rec dirRecord
		if json.Unmarshal(raw, &rec) == nil {
			out[rec.str("resourceId")] = rec
		}
	}
	return out
}

type openedAccess struct {
	Descriptor string `json:"descriptor"`
	Root       string `json:"root"`
}

// waitSealed lists the directory until the record of id carries a box this device opens; it returns the record
// and the access inside.
func waitSealed(t *testing.T, h *testHarness, c *simClient, id string) (dirRecord, openedAccess) {
	t.Helper()
	deadline := time.Now().Add(8 * time.Second)
	for {
		if rec := directoryRecords(t, c)[id]; rec != nil && rec["sealedAccess"] != nil {
			plain, err := OpenBox(rec["sealedAccess"], c.id, c.key.Priv, h.info.PeerE2EKey, "access:"+id)
			if err == nil {
				var acc openedAccess
				if err := json.Unmarshal(plain, &acc); err != nil {
					t.Fatalf("access %s: %v", plain, err)
				}
				return rec, acc
			}
		}
		if time.Now().After(deadline) {
			t.Fatalf("no box of %s for device %s within 8 s", id, c.id)
		}
		time.Sleep(40 * time.Millisecond)
	}
}

func newConsumer(t *testing.T, h *testHarness) *simClient {
	t.Helper()
	return enrollSimDevice(t, h, []string{wire.E2ECapability, wire.PinCapability}, []string{wire.RoleNotes})
}

// dialTunnel connects by shareId through the server: no hello, then the bytes are the producer's host's.
func dialTunnel(t *testing.T, h *testHarness, shareID string) net.Conn {
	t.Helper()
	c, err := testkit.DialTLS(h.info.LocalDialAddr, h.info.Fingerprint)
	if err != nil {
		t.Fatal(err)
	}
	t.Cleanup(func() { _ = c.Close() })
	if err := c.Send(&wire.Connect{ShareID: shareID}); err != nil {
		t.Fatal(err)
	}
	r, err := c.Recv(5 * time.Second)
	if err != nil {
		t.Fatal(err)
	}
	if _, ok := r.(*wire.Connected); !ok {
		t.Fatalf("connect by shareId answered %s", r.TypeName())
	}
	return c.Conn
}

func TestProducerPublishesSealedAccessAndServesDirectAndTunnel(t *testing.T) {
	h := startTestHarness(t)
	phone := newConsumer(t, h)

	big := pattern(70_000)
	v := h.createResource(t, ResourceSpec{
		Name: "Photos", User: "u1",
		Files: []ScratchFile{{Path: "a/hello.txt", Text: "hi"}, {Path: "big.bin", Size: len(big)}},
	})
	if v.Kind != "sftp-share" || v.Root != "/Photos" || v.Direct != "loopback" || v.Protected || len(v.Hosts) != 1 || v.ShareID == "" {
		t.Fatalf("view: %+v", v)
	}

	rec, acc := waitSealed(t, h, phone, v.ResourceID)
	if rec["access"] != nil {
		t.Fatalf("the record carries a clear access: %s", rec["access"])
	}
	if rec.str("kind") != "sftp-share" || rec.str("name") != "Photos" || rec.str("deviceId") != h.info.PeerDeviceID ||
		rec.str("root") != "/Photos" || rec.str("shareId") != v.ShareID || rec["protection"] != nil {
		t.Fatalf("record: %v", rec)
	}
	fp := rec.str("hostKeyFingerprint")
	if fp == "" || fp != v.PublishedFingerprint {
		t.Fatalf("hostKeyFingerprint %q, view %q", fp, v.PublishedFingerprint)
	}
	if acc.Root != "/Photos" {
		t.Fatalf("access root %q", acc.Root)
	}
	pc := parseSftpCode(t, acc.Descriptor)
	if !slices.Equal(pc.hosts, []string{"127.0.0.1"}) || pc.port != v.Port || pc.user != "u1" || pc.pw != v.Password ||
		pc.fp != fp || pc.x != h.info.PublicEndpoint || pc.sid != v.ShareID {
		t.Fatalf("code %+v for view %+v", pc, v)
	}

	// directly, on the loopback listener the code names
	direct, err := dialSftp(fmt.Sprintf("%s:%d", pc.hosts[0], pc.port), pc.user, ssh.Password(pc.pw), pc.fp)
	if err != nil {
		t.Fatal(err)
	}
	defer direct.close()
	if got, err := direct.list("/Photos"); err != nil || !slices.Equal(got, []string{"a", "big.bin"}) {
		t.Fatalf("list direct: %v %v", got, err)
	}
	if got, err := direct.readFile("/Photos/a/hello.txt", 100); err != nil || string(got) != "hi" {
		t.Fatalf("read direct: %q %v", got, err)
	}
	if got, err := direct.readFile("/Photos/big.bin", 16_384); err != nil || !bytes.Equal(got, big) {
		t.Fatalf("read big direct: %d bytes %v", len(got), err)
	}

	// through the server tunnel, as a consumer that was given only `x` and `sid`
	via, err := newSftpClient(dialTunnel(t, h, pc.sid), pc.user, ssh.Password(pc.pw), pc.fp)
	if err != nil {
		t.Fatal(err)
	}
	defer via.close()
	if got, err := via.readFile("/Photos/a/hello.txt", 100); err != nil || string(got) != "hi" {
		t.Fatalf("read through the tunnel: %q %v", got, err)
	}
	if err := via.writeFile("/Photos/up.txt", []byte("uploaded"), 3); err != nil {
		t.Fatal(err)
	}
	if disk, err := os.ReadFile(filepath.Join(v.Scratch, "up.txt")); err != nil || string(disk) != "uploaded" {
		t.Fatalf("uploaded file on disk: %q %v", disk, err)
	}
	waitUntil(t, "the view to count both recipients", func() bool { return h.resources(t)[0].SealedTo >= 2 })
	if got := h.resources(t); len(got) != 1 || got[0].Stats.Connections < 2 || got[0].Stats.Logins < 2 || !got[0].Published {
		t.Fatalf("GET /resources: %+v", got)
	}

	// removal withdraws the record and takes the scratch folder made for it
	var rm resourceReply
	if code := h.postJSON(t, "/resources/remove", map[string]any{"resourceId": v.ResourceID}, &rm); code != http.StatusOK || !slices.Equal(rm.Removed, []string{v.ResourceID}) {
		t.Fatalf("remove: %d %+v", code, rm)
	}
	waitUntil(t, "the record to disappear", func() bool { return directoryRecords(t, phone)[v.ResourceID] == nil })
	if _, err := os.Stat(v.Scratch); !os.IsNotExist(err) {
		t.Fatalf("scratch folder after remove: %v", err)
	}
	if got := h.resources(t); len(got) != 0 {
		t.Fatalf("resources after remove: %+v", got)
	}
}

func waitUntil(t *testing.T, what string, ok func() bool) {
	t.Helper()
	deadline := time.Now().Add(8 * time.Second)
	for !ok() {
		if time.Now().After(deadline) {
			t.Fatalf("timed out waiting for %s", what)
		}
		time.Sleep(40 * time.Millisecond)
	}
}

func TestProducerTunnelOnlyAndDeadDirectHost(t *testing.T) {
	h := startTestHarness(t)
	phone := newConsumer(t, h)
	files := []ScratchFile{{Path: "note.txt", Text: "through the server"}}

	hidden := h.createResource(t, ResourceSpec{Name: "Hidden", TunnelOnly: true, Files: files})
	dead := h.createResource(t, ResourceSpec{Name: "Dead", Direct: "dead", Files: files})
	if hidden.Direct != "none" || len(hidden.Hosts) != 0 || dead.Direct != "dead" || len(dead.Hosts) != 1 {
		t.Fatalf("views: %+v %+v", hidden, dead)
	}

	for _, v := range []ResourceView{hidden, dead} {
		_, acc := waitSealed(t, h, phone, v.ResourceID)
		pc := parseSftpCode(t, acc.Descriptor)
		if v.Direct == "none" {
			if len(pc.hosts) != 0 || !strings.HasPrefix(acc.Descriptor, "FMSSFTP2:h=&") {
				t.Fatalf("a tunnel-only code names hosts: %s", acc.Descriptor)
			}
		} else {
			conn, err := net.DialTimeout("tcp", fmt.Sprintf("%s:%d", pc.hosts[0], pc.port), time.Second)
			if err == nil {
				_ = conn.Close()
				t.Fatalf("something answers on the dead host %s:%d", pc.hosts[0], pc.port)
			}
		}
		via, err := newSftpClient(dialTunnel(t, h, pc.sid), pc.user, ssh.Password(pc.pw), pc.fp)
		if err != nil {
			t.Fatalf("%s: %v", v.Name, err)
		}
		if got, err := via.readFile("/"+v.Name+"/note.txt", 100); err != nil || string(got) != "through the server" {
			t.Fatalf("%s through the tunnel: %q %v", v.Name, got, err)
		}
		via.close()
	}
}

func TestProducerPinResource(t *testing.T) {
	h := startTestHarness(t)
	phone := newConsumer(t, h)
	v := h.createResource(t, ResourceSpec{Name: "Vault", PIN: "2468", Files: []ScratchFile{{Path: "s.txt", Text: "sealed"}}})
	if !v.Protected || v.PIN != "2468" {
		t.Fatalf("view: %+v", v)
	}
	rec, acc := waitSealed(t, h, phone, v.ResourceID)
	if string(rec["protection"]) != `{"scheme":"pin-v1"}` {
		t.Fatalf("protection: %s", rec["protection"])
	}
	pc := parseSftpCode(t, acc.Descriptor)
	addr := fmt.Sprintf("%s:%d", pc.hosts[0], pc.port)
	rootName := strings.Split(strings.Trim(acc.Root, "/"), "/")[0] // what the kit answers to "Resource"

	var seen []string
	c, err := dialSftp(addr, pc.user, kiAuth(&seen, rootName, pc.pw, "2468"), pc.fp)
	if err != nil {
		t.Fatal(err)
	}
	if got, err := c.readFile("/Vault/s.txt", 100); err != nil || string(got) != "sealed" {
		t.Fatalf("read with the PIN: %q %v", got, err)
	}
	c.close()
	if !slices.Equal(seen, []string{"Resource", "Password", "PIN"}) {
		t.Fatalf("prompts %q", seen)
	}
	var s []string
	if c, err := dialSftp(addr, pc.user, kiAuth(&s, rootName, pc.pw, "1111"), pc.fp); err == nil {
		c.close()
		t.Fatal("a wrong PIN was accepted")
	}
	if got := h.resources(t); len(got) != 1 || got[0].Stats.Logins != 1 || got[0].Stats.Refusals != 1 {
		t.Fatalf("stats: %+v", got)
	}

	// and through the tunnel, with the same proof
	via, err := newSftpClient(dialTunnel(t, h, pc.sid), pc.user, kiAuth(&s, rootName, pc.pw, "2468"), pc.fp)
	if err != nil {
		t.Fatal(err)
	}
	via.close()
}

func TestProducerFaultsThroughTheControlRoutes(t *testing.T) {
	h := startTestHarness(t)
	phone := newConsumer(t, h)
	v := h.createResource(t, ResourceSpec{Name: "Faulty", Files: []ScratchFile{{Path: "big.bin", Size: 60_000}}})
	rec, acc := waitSealed(t, h, phone, v.ResourceID)
	pc := parseSftpCode(t, acc.Descriptor)
	addr := fmt.Sprintf("%s:%d", pc.hosts[0], pc.port)
	connect := func() (*sftpTestClient, error) { return dialSftp(addr, pc.user, ssh.Password(pc.pw), pc.fp) }

	// the host key rotates: the record and the code still say the old one, a new connection shows another
	rv := h.faultResource(t, map[string]any{"resourceId": v.ResourceID, "hostKey": true})
	if !rv.HostKeyRotated || rv.Fingerprint == rv.PublishedFingerprint || rv.PublishedFingerprint != rec.str("hostKeyFingerprint") {
		t.Fatalf("after rotation: %+v", rv)
	}
	if c, err := connect(); err == nil || !strings.Contains(err.Error(), "host key") {
		if c != nil {
			c.close()
		}
		t.Fatalf("a rotated host key was accepted: %v", err)
	}
	if rv = h.faultResource(t, map[string]any{"resourceId": v.ResourceID, "hostKey": false}); rv.HostKeyRotated {
		t.Fatalf("after restore: %+v", rv)
	}

	// the connection drops after 4000 bytes, once
	rv = h.faultResource(t, map[string]any{"resourceId": v.ResourceID, "dropAfterBytes": 4000, "dropTimes": 1})
	if rv.DropAfterBytes != 4000 || rv.DropTimes != 1 {
		t.Fatalf("after arming: %+v", rv)
	}
	c, err := connect()
	if err != nil {
		t.Fatal(err)
	}
	got, err := c.readFile("/Faulty/big.bin", 1000)
	c.close()
	if err == nil || len(got) != 4000 {
		t.Fatalf("dropped read: %d bytes, %v", len(got), err)
	}
	if now := h.resources(t)[0]; now.Stats.Drops != 1 || now.DropAfterBytes != 0 {
		t.Fatalf("after the drop: %+v", now)
	}
	if c, err = connect(); err != nil {
		t.Fatal(err)
	}
	if all, err := c.readFile("/Faulty/big.bin", 8192); err != nil || len(all) != 60_000 {
		t.Fatalf("read after the drop: %d bytes %v", len(all), err)
	}
	c.close()

	// a kind the kit does not know: listed, cannot be opened; and back
	rv = h.faultResource(t, map[string]any{"resourceId": v.ResourceID, "unsupported": true})
	if !rv.Unsupported || rv.Kind != "sftp-share-future" {
		t.Fatalf("after unsupported: %+v", rv)
	}
	if k := directoryRecords(t, phone)[v.ResourceID].str("kind"); k != "sftp-share-future" {
		t.Fatalf("directory kind %q", k)
	}
	h.faultResource(t, map[string]any{"resourceId": v.ResourceID, "unsupported": false})
	if rec, _ = waitSealed(t, h, phone, v.ResourceID); rec.str("kind") != "sftp-share" {
		t.Fatalf("kind after restore: %q", rec.str("kind"))
	}

	// errors
	var bad resourceReply
	if code := h.postJSON(t, "/resources/fault", map[string]any{"resourceId": "nope"}, &bad); code != http.StatusNotFound || bad.OK {
		t.Fatalf("fault of an unknown resource: %d %+v", code, bad)
	}
	if code := h.postJSON(t, "/resources/remove", map[string]any{"resourceId": "nope"}, &bad); code != http.StatusNotFound {
		t.Fatalf("remove of an unknown resource: %d", code)
	}
	if code := h.postJSON(t, "/resources/create", ResourceSpec{ResourceID: v.ResourceID}, &bad); code != http.StatusBadRequest {
		t.Fatalf("create of a held id: %d", code)
	}
	if code := h.postJSON(t, "/resources/create", ResourceSpec{ResourceID: "not an id"}, &bad); code != http.StatusBadRequest {
		t.Fatalf("create of a bad id: %d", code)
	}
	if code := h.postJSON(t, "/resources/create", ResourceSpec{Direct: "sideways"}, &bad); code != http.StatusBadRequest {
		t.Fatalf("create with a bad direct mode: %d", code)
	}
	if code := h.postJSON(t, "/resources/create", ResourceSpec{Files: []ScratchFile{{Path: "../x", Text: "x"}}}, &bad); code != http.StatusBadRequest {
		t.Fatalf("create with a path that climbs out: %d", code)
	}
	if got := h.resources(t); len(got) != 1 {
		t.Fatalf("a refused create left resources behind: %+v", got)
	}
}

func TestProducerSealsAgainForADeviceThatEnrollsLater(t *testing.T) {
	h := startTestHarness(t)
	v := h.createResource(t, ResourceSpec{Name: "Early"})
	if v.SealedTo != 1 {
		t.Fatalf("sealed to %d devices before anyone else enrolled", v.SealedTo)
	}
	late := newConsumer(t, h)
	waitSealed(t, h, late, v.ResourceID)
	waitUntil(t, "the view to count the new recipient", func() bool { return h.resources(t)[0].SealedTo == 2 })
}

func TestProducerResetClearsResources(t *testing.T) {
	h := startTestHarness(t)
	phone := newConsumer(t, h)
	a := h.createResource(t, ResourceSpec{Name: "One"})
	b := h.createResource(t, ResourceSpec{Name: "Two", ResourceID: wire.NewID()})
	if got := h.resources(t); len(got) != 2 || got[0].ResourceID != a.ResourceID || got[1].ResourceID != b.ResourceID {
		t.Fatalf("resources: %+v", got)
	}
	if code := h.postJSON(t, "/reset", map[string]any{}, nil); code != http.StatusOK {
		t.Fatalf("reset: %d", code)
	}
	if got := h.resources(t); len(got) != 0 {
		t.Fatalf("reset kept %+v", got)
	}
	waitUntil(t, "the directory to lose both", func() bool {
		recs := directoryRecords(t, phone)
		return recs[a.ResourceID] == nil && recs[b.ResourceID] == nil
	})
	for _, v := range []ResourceView{a, b} {
		if _, err := os.Stat(v.Scratch); !os.IsNotExist(err) {
			t.Fatalf("scratch folder of %s after reset: %v", v.Name, err)
		}
	}
	// the same names can be made again
	h.createResource(t, ResourceSpec{ResourceID: a.ResourceID, Name: "One"})
}
