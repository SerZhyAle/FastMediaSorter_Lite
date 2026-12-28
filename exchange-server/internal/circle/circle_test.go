package circle

import (
	"crypto/sha256"
	"encoding/hex"
	"encoding/json"
	"errors"
	"fmt"
	"strings"
	"testing"
	"time"
)

func u32p(v uint32) *uint32 { return &v }

func TestCircleStoreLifecycleAndAck(t *testing.T) {
	now := time.Date(2026, 12, 26, 12, 0, 0, 0, time.UTC)
	dir := t.TempDir()
	s, err := Open(dir, func() time.Time { return now }, Options{})
	if err != nil {
		t.Fatal(err)
	}
	lim := Limits{MaxBoxes: DefaultBoxesPerAccount, MaxAccountBytes: DefaultBytesPerAccount}
	box1 := json.RawMessage(`{"v":1,"ct":"secret-payload-1"}`)
	box2 := json.RawMessage(`{"v":1,"ct":"join-payload-2"}`)

	if _, err := s.Put(PutInput{
		Account: "alice", SourceDeviceID: "devA", BoxID: "box-secret-1", Kind: KindSecret,
		ContextRef: "2", Epoch: u32p(2), ToDeviceIDs: []string{"devB", "devC"}, Box: box1,
	}, lim); err != nil {
		t.Fatal(err)
	}
	now = now.Add(5 * time.Second)
	if _, err := s.Put(PutInput{
		Account: "alice", SourceDeviceID: "devA", BoxID: "box-join-2", Kind: KindJoin,
		ContextRef: "link-1", ToDeviceIDs: []string{"devB"}, Box: box2,
	}, lim); err != nil {
		t.Fatal(err)
	}

	// Reopen and confirm persistence and oldest-first ordering.
	s2, err := Open(dir, func() time.Time { return now }, Options{})
	if err != nil {
		t.Fatal(err)
	}
	list := s2.ListForRecipient("alice", "devB", 0)
	if len(list) != 2 || list[0].BoxID != "box-secret-1" || list[1].BoxID != "box-join-2" {
		t.Fatalf("unexpected list order: %d items", len(list))
	}
	page := s2.ListForRecipient("alice", "devB", 1)
	if len(page) != 1 || page[0].BoxID != "box-join-2" {
		t.Fatalf("unexpected since=1 page: %d items", len(page))
	}
	if s2.PendingCount("alice", "devC") != 1 {
		t.Fatalf("expected 1 pending box for devC")
	}

	// Multi-recipient ack keeps box until all recipients ack.
	erased, err := s2.Ack("alice", "devB", "box-secret-1")
	if err != nil || erased {
		t.Fatalf("first ack should not erase box: erased=%v err=%v", erased, err)
	}
	// Idempotent repeat ack.
	erased, err = s2.Ack("alice", "devB", "box-secret-1")
	if err != nil || erased {
		t.Fatalf("repeat ack should be idempotent: erased=%v err=%v", erased, err)
	}
	if s2.PendingCount("alice", "devB") != 1 || s2.PendingCount("alice", "devC") != 1 {
		t.Fatalf("pending counts wrong after partial ack")
	}
	// Final recipient ack erases box from disk.
	erased, err = s2.Ack("alice", "devC", "box-secret-1")
	if err != nil || !erased {
		t.Fatalf("final ack should erase box: erased=%v err=%v", erased, err)
	}
	if boxes, _ := s2.Usage("alice"); boxes != 1 {
		t.Fatalf("expected 1 box remaining, got %d", boxes)
	}
}

func TestCircleStoreRetentionSweepLimitsDuplicatesErase(t *testing.T) {
	now := time.Date(2026, 12, 26, 12, 0, 0, 0, time.UTC)
	dir := t.TempDir()
	s, err := Open(dir, func() time.Time { return now }, Options{TotalBytes: 2048})
	if err != nil {
		t.Fatal(err)
	}
	box := json.RawMessage(`{"ct":"abc"}`)
	lim := Limits{MaxBoxes: 2, MaxAccountBytes: 100}

	storedAt, err := s.Put(PutInput{
		Account: "alice", SourceDeviceID: "devA", BoxID: "b1", Kind: KindJoin,
		ContextRef: "lid1", ToDeviceIDs: []string{"devB"}, Box: box,
	}, lim)
	if err != nil {
		t.Fatal(err)
	}
	// Matching (boxId, sourceDeviceId, kind) is an idempotent retry.
	retryAt, err := s.Put(PutInput{
		Account: "alice", SourceDeviceID: "devA", BoxID: "b1", Kind: KindJoin,
		ContextRef: "lid1", ToDeviceIDs: []string{"devB"}, Box: box,
	}, lim)
	if err != nil || !retryAt.Equal(storedAt) {
		t.Fatalf("idempotent retry failed: err=%v at=%v want=%v", err, retryAt, storedAt)
	}
	// Conflicting sourceDeviceId or kind returns ErrDuplicate.
	if _, err := s.Put(PutInput{
		Account: "alice", SourceDeviceID: "devX", BoxID: "b1", Kind: KindJoin,
		ContextRef: "lid1", ToDeviceIDs: []string{"devB"}, Box: box,
	}, lim); !errors.Is(err, ErrDuplicate) {
		t.Fatalf("expected ErrDuplicate on source mismatch, got %v", err)
	}
	if _, err := s.Put(PutInput{
		Account: "alice", SourceDeviceID: "devA", BoxID: "b1", Kind: KindSecret,
		ContextRef: "1", Epoch: u32p(1), ToDeviceIDs: []string{"devB"}, Box: box,
	}, lim); !errors.Is(err, ErrDuplicate) {
		t.Fatalf("expected ErrDuplicate on kind mismatch, got %v", err)
	}
	// Zero limits disable new puts without trimming existing boxes.
	if _, err := s.Put(PutInput{
		Account: "alice", SourceDeviceID: "devA", BoxID: "b2", Kind: KindSecret,
		ContextRef: "1", Epoch: u32p(1), ToDeviceIDs: []string{"devB"}, Box: box,
	}, Limits{MaxBoxes: 0, MaxAccountBytes: 100}); !errors.Is(err, ErrLimitReached) {
		t.Fatalf("expected ErrLimitReached for MaxBoxes=0, got %v", err)
	}
	if boxes, _ := s.Usage("alice"); boxes != 1 {
		t.Fatalf("MaxBoxes=0 trimmed existing box: %d", boxes)
	}
	// Oversized box > 98304 rejected with ErrLimitReached.
	oversized := json.RawMessage(`{"ct":"` + strings.Repeat("a", MaxBoxBytes) + `"}`)
	if _, err := s.Put(PutInput{
		Account: "alice", SourceDeviceID: "devA", BoxID: "big", Kind: KindJoin,
		ContextRef: "lid2", ToDeviceIDs: []string{"devB"}, Box: oversized,
	}, Limits{MaxBoxes: 10, MaxAccountBytes: 10 << 20}); !errors.Is(err, ErrLimitReached) {
		t.Fatalf("expected ErrLimitReached for oversized box, got %v", err)
	}

	// Secret box stays for 30 days; join box expires at 600 s.
	if _, err := s.Put(PutInput{
		Account: "alice", SourceDeviceID: "devA", BoxID: "b2", Kind: KindSecret,
		ContextRef: "1", Epoch: u32p(1), ToDeviceIDs: []string{"devB"}, Box: box,
	}, lim); err != nil {
		t.Fatal(err)
	}
	// Third box hits MaxBoxes=2.
	if _, err := s.Put(PutInput{
		Account: "alice", SourceDeviceID: "devA", BoxID: "b3", Kind: KindSecret,
		ContextRef: "2", Epoch: u32p(2), ToDeviceIDs: []string{"devB"}, Box: box,
	}, lim); !errors.Is(err, ErrLimitReached) {
		t.Fatalf("expected ErrLimitReached on 3rd box, got %v", err)
	}

	now = now.Add(600 * time.Second)
	removed, err := s.Sweep()
	if err != nil || removed != 1 {
		t.Fatalf("expected join box expired at 600s, removed=%d err=%v", removed, err)
	}
	if boxes, _ := s.Usage("alice"); boxes != 1 {
		t.Fatalf("expected secret box to survive 600s, got %d", boxes)
	}

	// Erase removes everything for account.
	n, err := s.Erase("alice")
	if err != nil || n != 1 {
		t.Fatalf("Erase: n=%d err=%v", n, err)
	}
	if boxes, bytes := s.Held(); boxes != 0 || bytes != 0 {
		t.Fatalf("expected empty store after Erase, got boxes=%d bytes=%d", boxes, bytes)
	}

	// Verify 30-day secret retention expiry.
	if _, err := s.Put(PutInput{
		Account: "alice", SourceDeviceID: "devA", BoxID: "b4", Kind: KindSecret,
		ContextRef: "3", Epoch: u32p(3), ToDeviceIDs: []string{"devB"}, Box: box,
	}, lim); err != nil {
		t.Fatal(err)
	}
	now = now.Add(RetentionSecret - time.Second)
	if removed, _ := s.Sweep(); removed != 0 {
		t.Fatalf("secret box expired early: %d", removed)
	}
	now = now.Add(time.Second)
	if removed, _ := s.Sweep(); removed != 1 {
		t.Fatalf("secret box did not expire at 2592000s: %d", removed)
	}
}

func TestLogTagAndRedaction(t *testing.T) {
	sum := sha256.Sum256([]byte("secret-link-id"))
	want := hex.EncodeToString(sum[:4])
	if got := LogTag("secret-link-id"); got != want || len(got) != 8 {
		t.Fatalf("LogTag=%q want %q", got, want)
	}
	in := PutInput{BoxID: "secret-box-id", ContextRef: "secret-ctx", Box: json.RawMessage(`{"ct":"NEVER-LOG"}`)}
	if s := fmt.Sprint(in); strings.Contains(s, "secret") || strings.Contains(s, "NEVER-LOG") {
		t.Fatalf("PutInput.String leaked data: %s", s)
	}
	rec := QueueRecord{BoxID: "secret-box-id", ContextRef: "secret-ctx", Box: json.RawMessage(`{"ct":"NEVER-LOG"}`)}
	if s := fmt.Sprint(rec); strings.Contains(s, "secret") || strings.Contains(s, "NEVER-LOG") {
		t.Fatalf("QueueRecord.String leaked data: %s", s)
	}
}

func TestCircleStoreCheckLimits(t *testing.T) {
	now := time.Date(2026, 12, 26, 12, 0, 0, 0, time.UTC)
	dir := t.TempDir()
	box := json.RawMessage(`{"ct":"0123456789"}`) // 19 bytes compacted
	s, err := Open(dir, func() time.Time { return now }, Options{TotalBytes: 40})
	if err != nil {
		t.Fatal(err)
	}
	in := PutInput{
		Account: "alice", SourceDeviceID: "devA", BoxID: "b1", Kind: KindJoin,
		ContextRef: "lid1", ToDeviceIDs: []string{"devB"}, Box: box,
	}
	// Zero limits -> ErrLimitReached.
	if err := s.CheckLimits(in, Limits{MaxBoxes: 0, MaxAccountBytes: 100}); !errors.Is(err, ErrLimitReached) {
		t.Fatalf("MaxBoxes=0: got %v, want ErrLimitReached", err)
	}
	if err := s.CheckLimits(in, Limits{MaxBoxes: 1, MaxAccountBytes: 0}); !errors.Is(err, ErrLimitReached) {
		t.Fatalf("MaxAccountBytes=0: got %v, want ErrLimitReached", err)
	}
	// Oversized box > 98304 -> ErrLimitReached.
	oversized := in
	oversized.Box = json.RawMessage(`{"ct":"` + strings.Repeat("a", MaxBoxBytes) + `"}`)
	if err := s.CheckLimits(oversized, Limits{MaxBoxes: 10, MaxAccountBytes: 10 << 20}); !errors.Is(err, ErrLimitReached) {
		t.Fatalf("oversized: got %v, want ErrLimitReached", err)
	}

	// Store b1 (19 bytes).
	if _, err := s.Put(in, Limits{MaxBoxes: 2, MaxAccountBytes: 100}); err != nil {
		t.Fatal(err)
	}
	// Idempotent retry passes CheckLimits even at MaxBoxes=1.
	if err := s.CheckLimits(in, Limits{MaxBoxes: 1, MaxAccountBytes: int64(len(box))}); err != nil {
		t.Fatalf("idempotent retry: got %v, want nil", err)
	}
	// Conflicting boxId passes CheckLimits when under cap (ErrDuplicate is Put's job).
	conflict := in
	conflict.SourceDeviceID = "devX"
	if err := s.CheckLimits(conflict, Limits{MaxBoxes: 2, MaxAccountBytes: 100}); err != nil {
		t.Fatalf("under-cap conflict: got %v, want nil", err)
	}
	// Box count cap -> ErrLimitReached.
	second := PutInput{
		Account: "alice", SourceDeviceID: "devA", BoxID: "b2", Kind: KindJoin,
		ContextRef: "lid2", ToDeviceIDs: []string{"devB"}, Box: box,
	}
	if err := s.CheckLimits(second, Limits{MaxBoxes: 1, MaxAccountBytes: 100}); !errors.Is(err, ErrLimitReached) {
		t.Fatalf("box cap: got %v, want ErrLimitReached", err)
	}
	// Account bytes cap -> ErrLimitReached.
	if err := s.CheckLimits(second, Limits{MaxBoxes: 5, MaxAccountBytes: 25}); !errors.Is(err, ErrLimitReached) {
		t.Fatalf("account bytes cap: got %v, want ErrLimitReached", err)
	}
	// Total bytes cap -> ErrCapacity (19 + 22 = 41 > 40).
	bigSecond := second
	bigSecond.Box = json.RawMessage(`{"ct":"0123456789abc"}`)
	if err := s.CheckLimits(bigSecond, Limits{MaxBoxes: 5, MaxAccountBytes: 100}); !errors.Is(err, ErrCapacity) {
		t.Fatalf("total bytes cap: got %v, want ErrCapacity", err)
	}
	// CheckLimits did not store b2.
	if boxes, _ := s.Usage("alice"); boxes != 1 {
		t.Fatalf("CheckLimits mutated store: boxes=%d", boxes)
	}
}
