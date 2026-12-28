package rendezvous_test

import (
	"bytes"
	"crypto/sha256"
	"encoding/binary"
	"encoding/hex"
	"encoding/json"
	"io"
	"slices"
	"strings"
	"testing"
	"time"

	"fms/exchange-server/internal/accounts"
	"fms/exchange-server/internal/testkit"
	"fms/exchange-server/internal/wire"
)

// Conformance tests for DEVICE-EXCHANGE 1.36 (items HT to HZ, FMSWIN-0801).

const (
	ftID1 = "AAAAAAAAAAAAAAAAAAAAAA"
	ftID2 = "BBBBBBBBBBBBBBBBBBBBBA"
	ftID3 = "CCCCCCCCCCCCCCCCCCCCCA"
)

func ftOpts(logins ...string) testkit.Options {
	o := looseOpts(logins...)
	o.Sealed = true
	o.Files = true
	return o
}

func ftTagOf(id string) string {
	sum := sha256.Sum256([]byte(id))
	return hex.EncodeToString(sum[:4])
}

func ftReceiver(t *testing.T, env *testkit.Env, login string) (*testkit.Device, *testkit.Control) {
	t.Helper()
	d := env.NewDevice(login)
	d.Roles = []string{wire.RoleFileInbox}
	d.E2EKey = newE2EKey(t)
	mustEnroll(t, d)
	ctl, err := d.OnlineQuietly()
	if err != nil {
		t.Fatal(err)
	}
	return d, ctl
}

func ftInt64Ptr(v int64) *int64 { return &v }

func ftExpect[T wire.Envelope](t *testing.T, c *testkit.Control) T {
	t.Helper()
	for {
		e, err := c.Await(5 * time.Second)
		if err != nil {
			t.Fatalf("recv: %v", err)
		}
		if _, ok := e.(*wire.Changed); ok {
			continue
		}
		v, ok := e.(T)
		if !ok {
			t.Fatalf("want %T, got %s", *new(T), ntDescribe(e))
		}
		return v
	}
}

func ftExpectConn[T wire.Envelope](t *testing.T, c *testkit.Conn) T {
	t.Helper()
	for {
		e, err := c.Recv(5 * time.Second)
		if err != nil {
			t.Fatalf("recv: %v", err)
		}
		if _, ok := e.(*wire.Changed); ok {
			continue
		}
		v, ok := e.(T)
		if !ok {
			t.Fatalf("want %T, got %s", *new(T), ntDescribe(e))
		}
		return v
	}
}

func ftSender(t *testing.T, env *testkit.Env, login string) (*testkit.Device, *testkit.Control) {
	t.Helper()
	return ntDeviceRoles(t, env, login, nil)
}

func ftPutOpen(t *testing.T, d *testkit.Device, id, targetID string, size int64, box json.RawMessage) (*testkit.Conn, wire.Envelope) {
	t.Helper()
	c, r, err := d.Hello()
	if err != nil || c == nil {
		t.Fatalf("hello: %v %s", err, ntDescribe(r))
	}
	if err := c.Send(&wire.FilePut{TransferID: id, TargetDeviceID: targetID, Size: size, Box: box}); err != nil {
		_ = c.Close()
		t.Fatal(err)
	}
	ans, err := c.Recv(5 * time.Second)
	if err != nil {
		_ = c.Close()
		t.Fatalf("file-put: no answer: %v", err)
	}
	return c, ans
}

func ftPut(t *testing.T, d *testkit.Device, id, targetID string, box json.RawMessage, data []byte) wire.Envelope {
	t.Helper()
	c, ans := ftPutOpen(t, d, id, targetID, int64(len(data)), box)
	defer c.Close()
	if _, ok := ans.(*wire.FileReady); !ok {
		return ans
	}
	if _, err := c.Conn.Write(data); err != nil {
		t.Fatal(err)
	}
	last, err := c.Recv(5 * time.Second)
	if err != nil {
		t.Fatalf("after %d bytes: %v", len(data), err)
	}
	return last
}

func TestFileTransferRoundTripZeroByteRetryAndLogging(t *testing.T) {
	env := testkit.StartServer(t, ftOpts("alice"))
	sender, sc := ftSender(t, env, "alice")
	receiver, rc := ftReceiver(t, env, "alice")

	// Welcome advertises `files` and `sealed`, plus file limits.
	hc, hw, err := sender.Hello()
	if err != nil {
		t.Fatalf("sender hello: %v", err)
	}
	_ = hc.Close()
	if w, ok := hw.(*wire.Welcome); !ok || w.FileBytes == nil || *w.FileBytes != accounts.DefaultFileBytes {
		t.Fatalf("unexpected welcome file limits: %+v", hw)
	}

	// Zero-byte transfer uses 16 sealed bytes (single empty GCM tag).
	box := ntBox("file-box-secret-name-never-logged")
	firstData := make([]byte, 16)
	ans := ftPut(t, sender, ftID1, receiver.ID, box, firstData)
	if _, ok := ans.(*wire.FileStored); !ok {
		t.Fatalf("want file-stored, got %s", ntDescribe(ans))
	}
	arr := ftExpect[*wire.FileArrived](t, rc)
	if arr.Count != 1 {
		t.Fatalf("file-arrived count %d, want 1", arr.Count)
	}

	// Retry replacement with same (transferId, sourceDeviceId, targetDeviceId).
	retryData := []byte("0123456789abcdef0123456789abcdef")
	ans = ftPut(t, sender, ftID1, receiver.ID, box, retryData)
	if _, ok := ans.(*wire.FileStored); !ok {
		t.Fatalf("retry want file-stored, got %s", ntDescribe(ans))
	}
	_ = ftExpect[*wire.FileArrived](t, rc)

	// Short stream leaves prior committed transfer intact.
	shortConn, shortAns := ftPutOpen(t, sender, ftID1, receiver.ID, 64, box)
	if _, ok := shortAns.(*wire.FileReady); !ok {
		t.Fatalf("short want file-ready, got %s", ntDescribe(shortAns))
	}
	_, _ = shortConn.Conn.Write([]byte("short"))
	_ = shortConn.Conn.Close()
	time.Sleep(50 * time.Millisecond)

	// List incoming and outgoing.
	if err := rc.Send(&wire.FileList{Since: ftInt64Ptr(0)}); err != nil {
		t.Fatal(err)
	}
	q := ftExpect[*wire.FileQueue](t, rc)
	if len(q.Records) != 1 || q.Records[0].TransferID != ftID1 || q.Records[0].Size != int64(len(retryData)) {
		t.Fatalf("unexpected file-queue: %+v", q)
	}

	if err := sc.Send(&wire.FileOutgoing{Since: ftInt64Ptr(0)}); err != nil {
		t.Fatal(err)
	}
	og := ftExpect[*wire.FileOutgoingList](t, sc)
	if len(og.Records) != 1 || og.Records[0].Stage != wire.FileStageStored {
		t.Fatalf("unexpected file-outgoing-list: %+v", og)
	}

	// Fetch via file-get.
	gc, _, err := receiver.Hello()
	if err != nil {
		t.Fatal(err)
	}
	defer gc.Close()
	if err := gc.Send(&wire.FileGet{TransferID: ftID1}); err != nil {
		t.Fatal(err)
	}
	fd := ftExpectConn[*wire.FileData](t, gc)
	if fd.Size != int64(len(retryData)) {
		t.Fatalf("file-data size %d, want %d", fd.Size, len(retryData))
	}
	gotBytes := make([]byte, len(retryData))
	if _, err := io.ReadFull(gc.Conn, gotBytes); err != nil {
		t.Fatal(err)
	}
	if string(gotBytes) != string(retryData) {
		t.Fatalf("fetched bytes mismatch")
	}

	// Ack -> file-ok + file-status(delivered) pushed to sender + idempotent retry.
	if err := rc.Send(&wire.FileAck{TransferID: ftID1}); err != nil {
		t.Fatal(err)
	}
	okAck := ftExpect[*wire.FileOK](t, rc)
	if okAck.TransferID != ftID1 {
		t.Fatalf("file-ok id mismatch: %+v", okAck)
	}
	stPush := ftExpect[*wire.FileStatus](t, sc)
	if stPush.TransferID != ftID1 || stPush.Stage != wire.FileStageDelivered {
		t.Fatalf("file-status mismatch: %+v", stPush)
	}
	if err := rc.Send(&wire.FileAck{TransferID: ftID1}); err != nil {
		t.Fatal(err)
	}
	_ = ftExpect[*wire.FileOK](t, rc)

	// Cancel after delivered -> unavailable.
	if err := sc.Send(&wire.FileCancel{TransferID: ftID1}); err != nil {
		t.Fatal(err)
	}
	ref := ftExpect[*wire.Refused](t, sc)
	if ref.Reason != string(wire.ReasonUnavailable) {
		t.Fatalf("cancel delivered want unavailable, got %s", ref.Reason)
	}

	// Log check: raw transferId never logged, hashed tag is logged.
	logs := strings.Join(env.Log.Lines(), "\n")
	if strings.Contains(logs, ftID1) {
		t.Fatalf("raw transferId leaked into logs")
	}
	if !strings.Contains(logs, ftTagOf(ftID1)) {
		t.Fatalf("expected hashed transfer tag %s in logs", ftTagOf(ftID1))
	}
}

func TestFileTransferCheckOrderCancelAndStates(t *testing.T) {
	o := ftOpts("alice", "bob")
	env := testkit.StartServer(t, o)
	if _, err := env.Ops.SetKind("bob", accounts.KindGuest); err != nil {
		t.Fatal(err)
	}
	guest, _ := ntDeviceRoles(t, env, "bob", nil)
	sender, sc := ftSender(t, env, "alice")
	noInbox, nc := ftSender(t, env, "alice")
	receiver, rc := ftReceiver(t, env, "alice")

	box := ntBox("b")
	// 1. Guest refused not-permitted.
	if r := ftPut(t, guest, ftID1, receiver.ID, box, []byte("x")); !isRefused(r, wire.ReasonNotPermitted) {
		t.Fatalf("guest put want not-permitted, got %s", ntDescribe(r))
	}
	// 3. Oversize box (>96 KiB) refused limit-reached before target check.
	bigBox := json.RawMessage(`{"ct":"` + strings.Repeat("a", wire.MaxFileBoxBytes+100) + `"}`)
	if r := ftPut(t, sender, ftID1, "NONEXISTENT_TARGET_ID1", bigBox, []byte("x")); !isRefused(r, wire.ReasonLimitReached) {
		t.Fatalf("oversize box want limit-reached, got %s", ntDescribe(r))
	}
	// 4. Unknown target refused not-found.
	if r := ftPut(t, sender, ftID1, "NONEXISTENT_TARGET_ID1", box, []byte("x")); !isRefused(r, wire.ReasonNotFound) {
		t.Fatalf("unknown target want not-found, got %s", ntDescribe(r))
	}
	// 5. Target without file-inbox refused no-receiver.
	if r := ftPut(t, sender, ftID1, noInbox.ID, box, []byte("x")); !isRefused(r, wire.ReasonNoReceiver) {
		t.Fatalf("non-inbox target want no-receiver, got %s", ntDescribe(r))
	}
	// Non-receiver file-list refused not-permitted.
	if err := nc.Send(&wire.FileList{Since: ftInt64Ptr(0)}); err != nil {
		t.Fatal(err)
	}
	if ref := ftExpect[*wire.Refused](t, nc); ref.Reason != string(wire.ReasonNotPermitted) {
		t.Fatalf("non-receiver file-list want not-permitted, got %s", ref.Reason)
	}

	// Put ftID2 -> cancel -> idempotent cancel -> ack refused unavailable -> duplicate on put.
	if s := ftPut(t, sender, ftID2, receiver.ID, box, []byte("hello-file")); !isType[*wire.FileStored](s) {
		t.Fatalf("want stored, got %s", ntDescribe(s))
	}
	_ = ftExpect[*wire.FileArrived](t, rc)

	// Other device cannot cancel.
	if err := nc.Send(&wire.FileCancel{TransferID: ftID2}); err != nil {
		t.Fatal(err)
	}
	if ref := ftExpect[*wire.Refused](t, nc); ref.Reason != string(wire.ReasonNotPermitted) {
		t.Fatalf("other device cancel want not-permitted, got %s", ref.Reason)
	}

	// Sender cancels ftID2.
	if err := sc.Send(&wire.FileCancel{TransferID: ftID2}); err != nil {
		t.Fatal(err)
	}
	_ = ftExpect[*wire.FileOK](t, sc)
	_ = ftExpect[*wire.FileStatus](t, sc)

	// Idempotent cancel.
	if err := sc.Send(&wire.FileCancel{TransferID: ftID2}); err != nil {
		t.Fatal(err)
	}
	_ = ftExpect[*wire.FileOK](t, sc)

	// Ack after cancel -> unavailable.
	if err := rc.Send(&wire.FileAck{TransferID: ftID2}); err != nil {
		t.Fatal(err)
	}
	if ref := ftExpect[*wire.Refused](t, rc); ref.Reason != string(wire.ReasonUnavailable) {
		t.Fatalf("ack cancelled want unavailable, got %s", ref.Reason)
	}

	// Put with cancelled id -> duplicate.
	if r := ftPut(t, sender, ftID2, receiver.ID, box, []byte("again")); !isRefused(r, wire.ReasonDuplicate) {
		t.Fatalf("reuse cancelled id want duplicate, got %s", ntDescribe(r))
	}

	// file-state preserves order, deduplicates, omits absent/other-sender.
	if err := sc.Send(&wire.FileState{TransferIDs: []string{ftID3, ftID2, ftID2}}); err != nil {
		t.Fatal(err)
	}
	st := ftExpect[*wire.FileStates](t, sc)
	if len(st.Records) != 1 || st.Records[0].TransferID != ftID2 || st.Records[0].Stage != wire.FileStageCancelled {
		t.Fatalf("unexpected file-states: %+v", st)
	}
}

func isRefused(e wire.Envelope, want wire.Reason) bool {
	r, ok := e.(*wire.Refused)
	return ok && r.Reason == string(want)
}

func isType[T wire.Envelope](e wire.Envelope) bool {
	_, ok := e.(T)
	return ok
}

// Conformance tests for DEVICE-EXCHANGE 1.45 (FILE-TRANSFER-RESUME-2026-12-27.md, items JC to JF).

func ftRawFrame(body string) []byte {
	f := make([]byte, 4+len(body))
	binary.BigEndian.PutUint32(f, uint32(len(body)))
	copy(f[4:], body)
	return f
}

func ftReadOneFrame(t *testing.T, c *testkit.Conn) []byte {
	t.Helper()
	_ = c.Conn.SetReadDeadline(time.Now().Add(5 * time.Second))
	var hdr [4]byte
	if _, err := io.ReadFull(c.Conn, hdr[:]); err != nil {
		t.Fatalf("read frame header: %v", err)
	}
	n := binary.BigEndian.Uint32(hdr[:])
	body := make([]byte, n)
	if _, err := io.ReadFull(c.Conn, body); err != nil {
		t.Fatalf("read frame body (%d): %v", n, err)
	}
	return body
}

func TestFileResumeFeatureAdvertisementMatrix(t *testing.T) {
	cases := []struct {
		name           string
		files, sealed  bool
		wantFileResume bool
	}{
		{"neither", false, false, false},
		{"files-only", true, false, false},
		{"sealed-only", false, true, false},
		{"both", true, true, true},
	}
	for _, tc := range cases {
		t.Run(tc.name, func(t *testing.T) {
			o := looseOpts("alice")
			o.Files = tc.files
			o.Sealed = tc.sealed
			env := testkit.StartServer(t, o)
			d := env.NewDevice("alice")
			en := mustEnroll(t, d)
			if slices.Contains(en.Features, wire.FeatureFiles) != tc.wantFileResume ||
				slices.Contains(en.Features, wire.FeatureFileResume) != tc.wantFileResume {
				t.Fatalf("enrolled features %v mismatch for files=%v sealed=%v", en.Features, tc.files, tc.sealed)
			}
			hc, hw, err := d.Hello()
			if err != nil {
				t.Fatalf("hello: %v", err)
			}
			_ = hc.Close()
			wl, ok := hw.(*wire.Welcome)
			if !ok {
				t.Fatalf("want welcome, got %T", hw)
			}
			if slices.Contains(wl.Features, wire.FeatureFiles) != tc.wantFileResume ||
				slices.Contains(wl.Features, wire.FeatureFileResume) != tc.wantFileResume {
				t.Fatalf("welcome features %v mismatch for files=%v sealed=%v", wl.Features, tc.files, tc.sealed)
			}
		})
	}
}

func TestFileResumeSegmentBorderParityCheckOrderAndClose(t *testing.T) {
	o := ftOpts("alice", "bob")
	env := testkit.StartServer(t, o)
	if _, err := env.Ops.SetKind("bob", accounts.KindGuest); err != nil {
		t.Fatal(err)
	}
	guest, _ := ntDeviceRoles(t, env, "bob", nil)
	sender, _ := ftSender(t, env, "alice")
	noInbox, _ := ftSender(t, env, "alice")
	receiver, rc := ftReceiver(t, env, "alice")

	// 3-segment transfer matching vectors/file-resume-v1/00-transfer-fixture.json size (132144 bytes).
	blob3 := make([]byte, 132144)
	for i := range blob3 {
		blob3[i] = byte((i*31 + 7) & 0xff)
	}
	// 1-segment transfer matching 03-offset-past-end.json exact-size case (65552 bytes).
	blob1 := make([]byte, wire.SealedSegmentSize)
	for i := range blob1 {
		blob1[i] = byte((i*17 + 3) & 0xff)
	}
	box := ntBox("resume-box")
	if ans := ftPut(t, sender, ftID1, receiver.ID, box, blob3); !isType[*wire.FileStored](ans) {
		t.Fatalf("put blob3: want file-stored, got %s", ntDescribe(ans))
	}
	_ = ftExpect[*wire.FileArrived](t, rc)
	if ans := ftPut(t, sender, ftID2, receiver.ID, box, blob1); !isType[*wire.FileStored](ans) {
		t.Fatalf("put blob1: want file-stored, got %s", ntDescribe(ans))
	}
	_ = ftExpect[*wire.FileArrived](t, rc)

	getRaw := func(d *testkit.Device, fg *wire.FileGet) (wire.Envelope, []byte, []byte, bool) {
		t.Helper()
		gc, _, err := d.Hello()
		if err != nil {
			t.Fatal(err)
		}
		defer gc.Close()
		if err := gc.Send(fg); err != nil {
			t.Fatal(err)
		}
		rawResp := ftReadOneFrame(t, gc)
		envResp, err := wire.Decode(rawResp)
		if err != nil {
			t.Fatalf("decode response: %v (%s)", err, rawResp)
		}
		if _, ok := envResp.(*wire.FileData); !ok {
			return envResp, rawResp, nil, false
		}
		_ = gc.Conn.SetReadDeadline(time.Now().Add(5 * time.Second))
		rest, rerr := io.ReadAll(gc.Conn)
		if rerr != nil {
			t.Fatalf("read raw payload: %v", rerr)
		}
		return envResp, rawResp, rest, true
	}

	// 1. Omitted offset -> byte-for-byte 1.36 parity (no "offset" member in file-data) + full blob + EOF.
	envResp, rawResp, rest, _ := getRaw(receiver, &wire.FileGet{TransferID: ftID1})
	fd := envResp.(*wire.FileData)
	if strings.Contains(string(rawResp), `"offset"`) || fd.Offset != nil {
		t.Fatalf("omitted offset must omit offset in file-data, got %s", rawResp)
	}
	if fd.Size != int64(len(blob3)) || !bytes.Equal(rest, blob3) {
		t.Fatalf("omitted offset payload mismatch: size=%d got=%d", fd.Size, len(rest))
	}

	// 2. Explicit offset 0 -> file-data includes "offset":0 + full blob + EOF.
	envResp, rawResp, rest, _ = getRaw(receiver, &wire.FileGet{TransferID: ftID1, Offset: ftInt64Ptr(0)})
	fd = envResp.(*wire.FileData)
	if !strings.Contains(string(rawResp), `"offset":0`) || fd.Offset == nil || *fd.Offset != 0 {
		t.Fatalf("explicit offset 0 must emit offset:0 in file-data, got %s", rawResp)
	}
	if fd.Size != int64(len(blob3)) || !bytes.Equal(rest, blob3) {
		t.Fatalf("explicit offset 0 payload mismatch: size=%d got=%d", fd.Size, len(rest))
	}

	// 3. Valid segment-border resumes: offset 65552 (segment 1) and 131104 (segment 2, final).
	for _, off := range []int64{wire.SealedSegmentSize, 2 * wire.SealedSegmentSize} {
		envResp, rawResp, rest, _ = getRaw(receiver, &wire.FileGet{TransferID: ftID1, Offset: ftInt64Ptr(off)})
		fd = envResp.(*wire.FileData)
		if fd.Size != int64(len(blob3)) || fd.Offset == nil || *fd.Offset != off {
			t.Fatalf("offset %d: bad file-data header %s", off, rawResp)
		}
		want := blob3[off:]
		if !bytes.Equal(rest, want) {
			t.Fatalf("offset %d: got %d bytes, want %d bytes matching tail", off, len(rest), len(want))
		}
	}

	// 4. Deterministic check order (item JC):
	//    guest -> not-permitted (even with invalid offset & missing id)
	if r, _, _, _ := getRaw(guest, &wire.FileGet{TransferID: ftID3, Offset: ftInt64Ptr(1)}); !isRefused(r, wire.ReasonNotPermitted) {
		t.Fatalf("guest file-get want not-permitted, got %s", ntDescribe(r))
	}
	//    non-file-inbox -> not-permitted (even with invalid offset & missing id)
	if r, _, _, _ := getRaw(noInbox, &wire.FileGet{TransferID: ftID3, Offset: ftInt64Ptr(1)}); !isRefused(r, wire.ReasonNotPermitted) {
		t.Fatalf("non-inbox file-get want not-permitted, got %s", ntDescribe(r))
	}
	//    missing transfer -> not-found (before invalid-payload check)
	if r, _, _, _ := getRaw(receiver, &wire.FileGet{TransferID: ftID3, Offset: ftInt64Ptr(1)}); !isRefused(r, wire.ReasonNotFound) {
		t.Fatalf("missing transfer with bad offset want not-found, got %s", ntDescribe(r))
	}
	//    off-border (65536 clear size, 1) -> invalid-payload
	for _, badOff := range []int64{65536, 1, 196656} {
		if r, _, _, _ := getRaw(receiver, &wire.FileGet{TransferID: ftID1, Offset: ftInt64Ptr(badOff)}); !isRefused(r, wire.ReasonInvalidPayload) {
			t.Fatalf("blob3 offset %d want invalid-payload, got %s", badOff, ntDescribe(r))
		}
	}
	//    exact-size (65552 == 65552) -> invalid-payload
	if r, _, _, _ := getRaw(receiver, &wire.FileGet{TransferID: ftID2, Offset: ftInt64Ptr(wire.SealedSegmentSize)}); !isRefused(r, wire.ReasonInvalidPayload) {
		t.Fatalf("blob1 exact-size offset 65552 want invalid-payload, got %s", ntDescribe(r))
	}

	// 5. Invalid envelope offset (negative, fractional, wrong type, null) closes stream silently per 7.1.
	for _, badVal := range []string{`-65552`, `1.5`, `65552.0`, `"65552"`, `true`, `null`} {
		gc, _, err := receiver.Hello()
		if err != nil {
			t.Fatal(err)
		}
		raw := `{"schemaVersion":2,"type":"file-get","transferId":"` + ftID1 + `","offset":` + badVal + `}`
		if _, err := gc.Conn.Write(ftRawFrame(raw)); err != nil {
			_ = gc.Close()
			t.Fatal(err)
		}
		_ = gc.Conn.SetReadDeadline(time.Now().Add(2 * time.Second))
		var one [1]byte
		n, rerr := gc.Conn.Read(one[:])
		_ = gc.Close()
		if n != 0 || rerr != io.EOF {
			t.Fatalf("invalid offset %s: want silent close (0, EOF), got (%d, %v)", badVal, n, rerr)
		}
	}
}
