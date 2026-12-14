package files

import (
	"encoding/json"
	"errors"
	"io"
	"os"
	"path/filepath"
	"testing"
	"time"
)

type fakeClock struct{ t time.Time }

func (c *fakeClock) Now() time.Time { return c.t }

func TestStoreLifecycleAckCancelStatesAndLimits(t *testing.T) {
	clk := &fakeClock{t: time.Date(2026, 12, 14, 1, 0, 0, 0, time.UTC)}
	dir := t.TempDir()
	st, err := Open(dir, clk.Now, Options{Retention: 7 * 24 * time.Hour, TotalBytes: 1024})
	if err != nil {
		t.Fatal(err)
	}
	// Empty dir does not create files/ on disk.
	if _, err := os.Stat(filepath.Join(dir, Dir)); !errors.Is(err, os.ErrNotExist) {
		t.Fatalf("empty Open should not create files dir: %v", err)
	}

	lim := Limits{MaxBytes: 512, MaxTransfers: 2, MaxAccountBytes: 600}
	box := json.RawMessage(`{"v":1}`)

	// Put 1: 100 bytes.
	p1, err := st.Begin("alice", "src1", "dst1", "tr1", 100, box, lim)
	if err != nil {
		t.Fatal(err)
	}
	if _, err := p1.Write(make([]byte, 100)); err != nil {
		t.Fatal(err)
	}
	at1, err := p1.Commit()
	if err != nil {
		t.Fatal(err)
	}
	if !at1.Equal(clk.t) {
		t.Fatalf("storedAt %v, want %v", at1, clk.t)
	}

	// Retry replacement with same (alice, src1, dst1, tr1) does not double count against MaxTransfers=2 or MaxAccountBytes.
	p1b, err := st.Begin("alice", "src1", "dst1", "tr1", 120, box, lim)
	if err != nil {
		t.Fatal(err)
	}
	if _, err := p1b.Write(make([]byte, 120)); err != nil {
		t.Fatal(err)
	}
	if _, err := p1b.Commit(); err != nil {
		t.Fatal(err)
	}

	// Cross-target reuse while stored -> ErrDuplicate.
	if _, err := st.Begin("alice", "src1", "dst2", "tr1", 10, box, lim); !errors.Is(err, ErrDuplicate) {
		t.Fatalf("want ErrDuplicate, got %v", err)
	}
	// Cross-sender reuse while stored -> ErrDuplicate.
	if _, err := st.Begin("alice", "src2", "dst1", "tr1", 10, box, lim); !errors.Is(err, ErrDuplicate) {
		t.Fatalf("want ErrDuplicate, got %v", err)
	}

	// Put 2: 100 bytes -> fills MaxTransfers=2.
	p2, err := st.Begin("alice", "src1", "dst2", "tr2", 100, box, lim)
	if err != nil {
		t.Fatal(err)
	}
	_, _ = p2.Write(make([]byte, 100))
	if _, err := p2.Commit(); err != nil {
		t.Fatal(err)
	}

	// Put 3 refused ErrLimitReached.
	if err := st.Check("alice", "src1", "dst1", "tr3", 10, lim); !errors.Is(err, ErrLimitReached) {
		t.Fatalf("want ErrLimitReached on count, got %v", err)
	}

	// Zero limit refuses new sends without trimming existing transfers.
	if err := st.Check("alice", "src1", "dst1", "tr3", 10, Limits{MaxBytes: 0, MaxTransfers: 10, MaxAccountBytes: 1000}); !errors.Is(err, ErrLimitReached) {
		t.Fatalf("want ErrLimitReached when MaxBytes=0, got %v", err)
	}

	// ListForTarget scopes strictly to targetDeviceID.
	if q := st.ListForTarget("alice", "dst1", 0); len(q) != 1 || q[0].TransferID != "tr1" || q[0].Size != 120 {
		t.Fatalf("unexpected dst1 queue: %+v", q)
	}
	if q := st.ListForTarget("alice", "dst2", 0); len(q) != 1 || q[0].TransferID != "tr2" {
		t.Fatalf("unexpected dst2 queue: %+v", q)
	}

	// Read scopes strictly to targetDeviceID.
	if _, err := st.Read("alice", "dst2", "tr1"); !errors.Is(err, ErrNotFound) {
		t.Fatalf("wrong target Read should be ErrNotFound, got %v", err)
	}
	blob, err := st.Read("alice", "dst1", "tr1")
	if err != nil {
		t.Fatal(err)
	}
	raw, _ := io.ReadAll(blob.File)
	_ = blob.Close()
	if len(raw) != 120 {
		t.Fatalf("read %d bytes, want 120", len(raw))
	}

	// Ack tr1.
	clk.t = clk.t.Add(5 * time.Minute)
	src, _, ackedAt, trans, err := st.Ack("alice", "dst1", "tr1")
	if err != nil || !trans || src != "src1" || !ackedAt.Equal(clk.t) {
		t.Fatalf("ack failed: src=%s trans=%v err=%v", src, trans, err)
	}
	// Idempotent ack.
	_, _, _, trans2, err := st.Ack("alice", "dst1", "tr1")
	if err != nil || trans2 {
		t.Fatalf("idempotent ack failed: trans=%v err=%v", trans2, err)
	}
	// Cancel after delivered -> ErrUnavailable.
	if _, _, _, err := st.Cancel("alice", "src1", "tr1"); !errors.Is(err, ErrUnavailable) {
		t.Fatalf("cancel delivered should be ErrUnavailable, got %v", err)
	}

	// Cancel tr2 from wrong device -> ErrNotPermitted.
	if _, _, _, err := st.Cancel("alice", "dst2", "tr2"); !errors.Is(err, ErrNotPermitted) {
		t.Fatalf("cancel by non-sender should be ErrNotPermitted, got %v", err)
	}
	// Cancel tr2 from sender.
	clk.t = clk.t.Add(2 * time.Minute)
	_, cat, ctrans, err := st.Cancel("alice", "src1", "tr2")
	if err != nil || !ctrans || !cat.Equal(clk.t) {
		t.Fatalf("cancel failed: trans=%v err=%v", ctrans, err)
	}
	// Ack after cancel -> ErrUnavailable.
	if _, _, _, _, err := st.Ack("alice", "dst2", "tr2"); !errors.Is(err, ErrUnavailable) {
		t.Fatalf("ack cancelled should be ErrUnavailable, got %v", err)
	}

	// States preserves order, deduplicates, omits unknown.
	states := st.States("alice", "src1", []string{"tr2", "missing", "tr1", "tr2"})
	if len(states) != 2 || states[0].TransferID != "tr2" || states[0].Stage != StageCancelled ||
		states[1].TransferID != "tr1" || states[1].Stage != StageDelivered {
		t.Fatalf("unexpected states: %+v", states)
	}

	// Reopen preserves state.
	st2, err := Open(dir, clk.Now, Options{Retention: 7 * 24 * time.Hour, TotalBytes: 1024})
	if err != nil {
		t.Fatal(err)
	}
	if out := st2.ListOutgoing("alice", "src1", 0); len(out) != 2 {
		t.Fatalf("reopen lost outgoing records: %+v", out)
	}

	// Retention sweep removes expired records.
	clk.t = clk.t.Add(8 * 24 * time.Hour)
	exp, err := st2.Sweep()
	if err != nil || exp != 2 {
		t.Fatalf("sweep exp=%d err=%v", exp, err)
	}
}
