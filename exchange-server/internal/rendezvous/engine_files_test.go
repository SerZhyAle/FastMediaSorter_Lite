package rendezvous_test

import (
	"crypto/sha256"
	"encoding/hex"
	"encoding/json"
	"io"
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
