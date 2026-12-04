package tickets

import (
	"bytes"
	"encoding/json"
	"errors"
	"io"
	"io/fs"
	"os"
	"path/filepath"
	"strings"
	"sync"
	"testing"
	"time"
)

type clock struct {
	mu sync.Mutex
	t  time.Time
}

func newClock() *clock { return &clock{t: time.Date(2026, 11, 23, 10, 0, 0, 0, time.UTC)} }

func (c *clock) now() time.Time {
	c.mu.Lock()
	defer c.mu.Unlock()
	return c.t
}

func (c *clock) advance(d time.Duration) {
	c.mu.Lock()
	defer c.mu.Unlock()
	c.t = c.t.Add(d)
}

const box1 = `{"v":1,"from":"AAAAAAAAAAAAAAAAAAAAAA","ct":"AAAA","keys":[]}`

var roomy = Limits{MaxBytes: 1 << 20, MaxPackets: 4, MaxAccountBytes: 1 << 22}

func openStore(t *testing.T, dir string, c *clock, opts Options) *Store {
	t.Helper()
	s, err := Open(dir, c.now, opts)
	if err != nil {
		t.Fatalf("Open: %v", err)
	}
	return s
}

func put(t *testing.T, s *Store, account, id string, data []byte, lim Limits) time.Time {
	t.Helper()
	p, err := s.Begin(account, "device-1", id, int64(len(data)), json.RawMessage(box1), lim)
	if err != nil {
		t.Fatalf("Begin %s: %v", id, err)
	}
	if _, err := p.Write(data); err != nil {
		t.Fatalf("Write: %v", err)
	}
	at, err := p.Commit()
	if err != nil {
		t.Fatalf("Commit %s: %v", id, err)
	}
	return at
}

func files(t *testing.T, dir string) []string {
	t.Helper()
	var out []string
	err := filepath.WalkDir(dir, func(path string, d fs.DirEntry, err error) error {
		if err != nil {
			return err
		}
		if !d.IsDir() {
			rel, _ := filepath.Rel(dir, path)
			out = append(out, filepath.ToSlash(rel))
		}
		return nil
	})
	if err != nil && !errors.Is(err, os.ErrNotExist) {
		t.Fatal(err)
	}
	return out
}

func count(list []string, suffix string) int {
	n := 0
	for _, f := range list {
		if strings.HasSuffix(f, suffix) {
			n++
		}
	}
	return n
}

func TestAPacketIsStoredListedFetchedAcknowledgedAndAnswered(t *testing.T) {
	dir, c := t.TempDir(), newClock()
	s := openStore(t, dir, c, Options{TotalBytes: 1 << 30})
	data := bytes.Repeat([]byte{7}, 5000)
	at := put(t, s, "alice", "p1", data, roomy)
	if !at.Equal(c.now()) {
		t.Errorf("storedAt %v, the clock says %v", at, c.now())
	}
	if n := s.Unacknowledged("alice"); n != 1 {
		t.Fatalf("Unacknowledged = %d", n)
	}
	recs := s.List("alice", 0)
	if len(recs) != 1 || recs[0].PacketID != "p1" || recs[0].Size != 5000 || recs[0].SourceDeviceID != "device-1" ||
		recs[0].StoredAt != "2026-11-23T10:00:00Z" || string(recs[0].Box) != box1 {
		t.Fatalf("List = %+v", recs)
	}
	blob, err := s.Read("alice", "p1")
	if err != nil {
		t.Fatal(err)
	}
	got, _ := io.ReadAll(blob.File)
	_ = blob.Close()
	if !bytes.Equal(got, data) || blob.Size != 5000 || string(blob.Box) != box1 {
		t.Fatalf("Read returned %d bytes, size %d", len(got), blob.Size)
	}
	if st := s.States("alice", []string{"p1"}); len(st) != 1 || st[0].Stage != StageStored || st[0].Verdict != nil {
		t.Fatalf("States = %+v", st)
	}

	if err := s.Ack("alice", "p1"); err != nil {
		t.Fatal(err)
	}
	if n := count(files(t, dir), ".bin"); n != 0 {
		t.Errorf("an acknowledged packet keeps %d byte files", n)
	}
	if _, err := s.Read("alice", "p1"); !errors.Is(err, ErrNotFound) {
		t.Errorf("Read after ack: %v", err)
	}
	if n := s.Unacknowledged("alice"); n != 0 {
		t.Errorf("Unacknowledged after ack = %d", n)
	}
	if got := s.List("alice", 0); len(got) != 0 {
		t.Errorf("an acknowledged packet is still listed: %+v", got)
	}
	if err := s.Ack("alice", "p1"); err != nil {
		t.Errorf("a second ack must be a no-op: %v", err)
	}
	if st := s.States("alice", []string{"p1"}); len(st) != 1 || st[0].Stage != StageReceived {
		t.Fatalf("States after ack = %+v", st)
	}

	verdict := `{"v":1,"ct":"BBBB"}`
	if err := s.Result("alice", "p1", json.RawMessage(verdict)); err != nil {
		t.Fatal(err)
	}
	st := s.States("alice", []string{"p1"})
	if len(st) != 1 || st[0].Stage != StageAnswered || string(st[0].Verdict) != verdict {
		t.Fatalf("States after result = %+v", st)
	}
	if err := s.Ack("alice", "nope"); !errors.Is(err, ErrNotFound) {
		t.Errorf("ack of a packet not held: %v", err)
	}
	if err := s.Result("alice", "nope", json.RawMessage(verdict)); !errors.Is(err, ErrNotFound) {
		t.Errorf("result of a packet not held: %v", err)
	}
	if err := s.Ack("bob", "p1"); !errors.Is(err, ErrNotFound) {
		t.Errorf("another account must not reach the packet: %v", err)
	}
}

func TestAVerdictForAStoredPacketAcknowledgesItFirst(t *testing.T) {
	dir, c := t.TempDir(), newClock()
	s := openStore(t, dir, c, Options{TotalBytes: 1 << 30})
	put(t, s, "alice", "p1", []byte("sealed"), roomy)
	if err := s.Result("alice", "p1", json.RawMessage(`{"v":1}`)); err != nil {
		t.Fatal(err)
	}
	if n := count(files(t, dir), ".bin"); n != 0 {
		t.Errorf("the bytes of an answered packet stay: %d files", n)
	}
	if st := s.States("alice", []string{"p1"}); st[0].Stage != StageAnswered {
		t.Errorf("stage %q", st[0].Stage)
	}
	if err := s.Result("alice", "p1", json.RawMessage(`not json`)); err == nil {
		t.Error("a verdict that is no JSON was accepted")
	}
}

func TestTheLimitsAreCheckedInTheOrderOfItemGK(t *testing.T) {
	dir, c := t.TempDir(), newClock()
	s := openStore(t, dir, c, Options{TotalBytes: 100})
	lim := Limits{MaxBytes: 40, MaxPackets: 2, MaxAccountBytes: 60}
	if err := s.Check("alice", "x", 41, lim); !errors.Is(err, ErrLimitReached) {
		t.Errorf("above ticketBytes: %v", err)
	}
	put(t, s, "alice", "p1", bytes.Repeat([]byte{1}, 30), lim)
	if err := s.Check("alice", "p2", 31, lim); !errors.Is(err, ErrLimitReached) {
		t.Errorf("above ticketBytesPerAccount (30 held + 31 > 60): %v", err)
	}
	put(t, s, "alice", "p2", bytes.Repeat([]byte{1}, 30), lim)
	if err := s.Check("alice", "p3", 1, lim); !errors.Is(err, ErrLimitReached) {
		t.Errorf("above ticketsPerAccount: %v", err)
	}
	// a retry of a held packet replaces it and counts neither against the count nor against the bytes
	if err := s.Check("alice", "p2", 30, lim); err != nil {
		t.Errorf("a retry of a held packet: %v", err)
	}
	// ticketBytesTotal is capacity, and only after the account limits passed
	if err := s.Check("bob", "q1", 40, lim); err != nil {
		t.Errorf("bob 40 of 100 with 60 held: %v", err)
	}
	put(t, s, "bob", "q1", bytes.Repeat([]byte{1}, 40), lim)
	if err := s.Check("carol", "r1", 1, lim); !errors.Is(err, ErrCapacity) {
		t.Errorf("the server total: %v", err)
	}
	if err := s.Check("alice", "p3", 1, lim); !errors.Is(err, ErrLimitReached) {
		t.Errorf("an account limit wins over capacity: %v", err)
	}
	// a limit of 0 is a value: it refuses
	if err := s.Check("dave", "z", 1, Limits{MaxBytes: 0, MaxPackets: 9, MaxAccountBytes: 9}); !errors.Is(err, ErrLimitReached) {
		t.Errorf("ticketBytes 0: %v", err)
	}
	if err := s.Check("dave", "z", 1, Limits{MaxBytes: 9, MaxPackets: 0, MaxAccountBytes: 9}); !errors.Is(err, ErrLimitReached) {
		t.Errorf("ticketsPerAccount 0: %v", err)
	}
	if err := s.Check("dave", "z", 1, Limits{MaxBytes: 9, MaxPackets: 9, MaxAccountBytes: 0}); !errors.Is(err, ErrLimitReached) {
		t.Errorf("ticketBytesPerAccount 0: %v", err)
	}
	// the sealed bytes of a refused put are never written
	if n := count(files(t, dir), ".part"); n != 0 {
		t.Errorf("%d part files after refusals", n)
	}
}

func TestABeginChecksTheLimitsBeforeTheDuplicateRule(t *testing.T) {
	dir, c := t.TempDir(), newClock()
	s := openStore(t, dir, c, Options{TotalBytes: 1 << 30})
	put(t, s, "alice", "p1", []byte("sealed"), roomy)
	if err := s.Ack("alice", "p1"); err != nil {
		t.Fatal(err)
	}
	if _, err := s.Begin("alice", "d", "p1", 6, json.RawMessage(box1), roomy); !errors.Is(err, ErrDuplicate) {
		t.Errorf("a put of an acknowledged packet: %v", err)
	}
	tight := Limits{MaxBytes: 1, MaxPackets: 9, MaxAccountBytes: 9}
	if _, err := s.Begin("alice", "d", "p1", 6, json.RawMessage(box1), tight); !errors.Is(err, ErrLimitReached) {
		t.Errorf("the limits come before duplicate: %v", err)
	}
	if err := s.Result("alice", "p1", json.RawMessage(`{"v":1}`)); err != nil {
		t.Fatal(err)
	}
	if _, err := s.Begin("alice", "d", "p1", 6, json.RawMessage(box1), roomy); !errors.Is(err, ErrDuplicate) {
		t.Errorf("a put of an answered packet: %v", err)
	}
	if _, err := s.Begin("alice", "d", "p9", 6, json.RawMessage(`nope`), roomy); err == nil {
		t.Error("a box that is no JSON was accepted")
	}
}

func TestAPutOfAStoredPacketReplacesItAndLeavesOneByteFile(t *testing.T) {
	dir, c := t.TempDir(), newClock()
	s := openStore(t, dir, c, Options{TotalBytes: 1 << 30})
	put(t, s, "alice", "p1", []byte("first attempt"), roomy)
	c.advance(time.Minute)
	put(t, s, "alice", "p1", []byte("second, whole"), roomy)
	if n := count(files(t, dir), ".bin"); n != 1 {
		t.Errorf("%d byte files after a replacement", n)
	}
	blob, err := s.Read("alice", "p1")
	if err != nil {
		t.Fatal(err)
	}
	got, _ := io.ReadAll(blob.File)
	_ = blob.Close()
	if string(got) != "second, whole" {
		t.Errorf("Read returned %q", got)
	}
	if recs := s.List("alice", 0); len(recs) != 1 || recs[0].StoredAt != "2026-11-23T10:01:00Z" {
		t.Errorf("List = %+v", recs)
	}
}

func TestAnAcknowledgementDuringAPutRefusesItsCommit(t *testing.T) {
	dir, c := t.TempDir(), newClock()
	s := openStore(t, dir, c, Options{TotalBytes: 1 << 30})
	put(t, s, "alice", "p1", []byte("first"), roomy)
	p, err := s.Begin("alice", "d", "p1", 6, json.RawMessage(box1), roomy)
	if err != nil {
		t.Fatal(err)
	}
	_, _ = p.Write([]byte("second"))
	if err := s.Ack("alice", "p1"); err != nil {
		t.Fatal(err)
	}
	if _, err := p.Commit(); !errors.Is(err, ErrDuplicate) {
		t.Fatalf("Commit: %v", err)
	}
	left := files(t, dir)
	if count(left, ".bin") != 0 || count(left, ".part") != 0 {
		t.Errorf("files left: %v", left)
	}
}

func TestAShortOrLongPutStoresNothing(t *testing.T) {
	dir, c := t.TempDir(), newClock()
	s := openStore(t, dir, c, Options{TotalBytes: 1 << 30})
	p, err := s.Begin("alice", "d", "p1", 10, json.RawMessage(box1), roomy)
	if err != nil {
		t.Fatal(err)
	}
	_, _ = p.Write([]byte("short"))
	if _, err := p.Commit(); !errors.Is(err, ErrShort) {
		t.Fatalf("Commit of a short put: %v", err)
	}
	if _, err := p.Commit(); !errors.Is(err, ErrClosed) {
		t.Errorf("a second Commit: %v", err)
	}
	if got := s.Records(); got != 0 {
		t.Errorf("%d records", got)
	}
	if n := count(files(t, dir), ".part"); n != 0 {
		t.Errorf("%d part files", n)
	}
	q, err := s.Begin("alice", "d", "p2", 3, json.RawMessage(box1), roomy)
	if err != nil {
		t.Fatal(err)
	}
	if _, err := q.Write([]byte("four")); err == nil {
		t.Error("a write beyond the declared size was accepted")
	}
	q.Abort()
	q.Abort() // twice is fine
	if n := count(files(t, dir), ".part"); n != 0 {
		t.Errorf("%d part files after an abort", n)
	}
}

// TestFlushSyncsAndClosesTheBytesBeforeCommitAndIsIdempotent is audit finding S2 of ticket FMSWIN-0389: the fsync of a
// large packet is Flush's, which the engine runs before it takes its use lock, so Commit only renames and records. A
// Flush stores nothing: the put is in flight, its reservation held, until Commit or Abort.
func TestFlushSyncsAndClosesTheBytesBeforeCommitAndIsIdempotent(t *testing.T) {
	dir, c := t.TempDir(), newClock()
	s := openStore(t, dir, c, Options{TotalBytes: 1 << 30})
	lim := Limits{MaxBytes: 100, MaxPackets: 1, MaxAccountBytes: 100}
	p, err := s.Begin("alice", "d", "p1", 10, json.RawMessage(box1), lim)
	if err != nil {
		t.Fatal(err)
	}
	if _, err := p.Write([]byte("hello")); err != nil {
		t.Fatal(err)
	}
	// before the last byte it is ErrShort, changes nothing, and the put goes on
	if err := p.Flush(); !errors.Is(err, ErrShort) {
		t.Fatalf("Flush of a short put: %v", err)
	}
	if _, err := p.Write([]byte("world")); err != nil {
		t.Fatalf("Write after a refused Flush: %v", err)
	}
	if err := p.Flush(); err != nil {
		t.Fatalf("Flush: %v", err)
	}
	if err := p.Flush(); err != nil {
		t.Errorf("a second Flush: %v", err)
	}
	if _, err := p.Write([]byte("x")); !errors.Is(err, ErrClosed) {
		t.Errorf("Write after Flush: %v", err)
	}
	// the bytes are on disk and the file is closed (reading it works on every platform), but nothing is stored yet
	var part string
	for _, f := range files(t, dir) {
		if strings.HasSuffix(f, ".part") {
			part = f
		}
	}
	if part == "" {
		t.Fatalf("no part file after Flush: %v", files(t, dir))
	}
	if got, err := os.ReadFile(filepath.Join(dir, filepath.FromSlash(part))); err != nil || string(got) != "helloworld" {
		t.Errorf("the part file holds %q, %v", got, err)
	}
	if n := s.Records(); n != 0 {
		t.Errorf("Flush stored %d records", n)
	}
	// the reservation is held: the account's one place is taken
	if _, err := s.Begin("alice", "d", "p2", 10, json.RawMessage(box1), lim); !errors.Is(err, ErrLimitReached) {
		t.Errorf("a put while a flushed one is in flight: %v", err)
	}
	if _, err := p.Commit(); err != nil {
		t.Fatalf("Commit after Flush: %v", err)
	}
	blob, err := s.Read("alice", "p1")
	if err != nil {
		t.Fatal(err)
	}
	got, _ := io.ReadAll(blob.File)
	_ = blob.Close()
	if string(got) != "helloworld" {
		t.Errorf("Read returned %q", got)
	}
	left := files(t, dir)
	if count(left, ".part") != 0 || count(left, ".bin") != 1 {
		t.Errorf("files after the commit: %v", left)
	}
	if err := p.Flush(); !errors.Is(err, ErrClosed) {
		t.Errorf("Flush after Commit: %v", err)
	}
}

// TestACommitWithoutAFlushStillSyncsAndAnAbortAfterOneLeavesNothing: Commit is correct when its caller never flushed
// (it flushes itself), and a flushed put that is aborted frees its file and its reservation.
func TestACommitWithoutAFlushStillSyncsAndAnAbortAfterOneLeavesNothing(t *testing.T) {
	dir, c := t.TempDir(), newClock()
	s := openStore(t, dir, c, Options{TotalBytes: 1 << 30})
	lim := Limits{MaxBytes: 100, MaxPackets: 1, MaxAccountBytes: 100}
	put(t, s, "alice", "p1", []byte("no flush call"), lim) // put commits without a Flush
	blob, err := s.Read("alice", "p1")
	if err != nil {
		t.Fatal(err)
	}
	got, _ := io.ReadAll(blob.File)
	_ = blob.Close()
	if string(got) != "no flush call" {
		t.Errorf("Read returned %q", got)
	}

	if err := s.Ack("alice", "p1"); err != nil {
		t.Fatal(err)
	}
	p, err := s.Begin("alice", "d", "p2", 3, json.RawMessage(box1), lim)
	if err != nil {
		t.Fatal(err)
	}
	if _, err := p.Write([]byte("abc")); err != nil {
		t.Fatal(err)
	}
	if err := p.Flush(); err != nil {
		t.Fatal(err)
	}
	p.Abort()
	if err := p.Flush(); !errors.Is(err, ErrClosed) {
		t.Errorf("Flush after Abort: %v", err)
	}
	if _, err := p.Commit(); !errors.Is(err, ErrClosed) {
		t.Errorf("Commit after Abort: %v", err)
	}
	if n := count(files(t, dir), ".part"); n != 0 {
		t.Errorf("%d part files after the abort", n)
	}
	if next, err := s.Begin("alice", "d", "p3", 3, json.RawMessage(box1), lim); err != nil {
		t.Errorf("the reservation of the aborted put is still held: %v", err)
	} else {
		next.Abort() // an open part file would keep the temporary folder from being removed
	}
}

func TestAPutInFlightCountsAgainstTheLimits(t *testing.T) {
	dir, c := t.TempDir(), newClock()
	s := openStore(t, dir, c, Options{TotalBytes: 1 << 30})
	lim := Limits{MaxBytes: 100, MaxPackets: 1, MaxAccountBytes: 100}
	p, err := s.Begin("alice", "d", "p1", 10, json.RawMessage(box1), lim)
	if err != nil {
		t.Fatal(err)
	}
	if _, err := s.Begin("alice", "d", "p2", 10, json.RawMessage(box1), lim); !errors.Is(err, ErrLimitReached) {
		t.Errorf("a second put while the first is in flight: %v", err)
	}
	p.Abort()
	q, err := s.Begin("alice", "d", "p2", 10, json.RawMessage(box1), lim)
	if err != nil {
		t.Fatalf("after the abort: %v", err)
	}
	q.Abort()
}

func TestTheServerBoundsAreTheConstantsByDefault(t *testing.T) {
	s := openStore(t, t.TempDir(), newClock(), Options{TotalBytes: 1 << 30})
	if s.opts.MaxRecords != MaxRecordsPerAccount || MaxRecordsPerAccount != 1024 {
		t.Errorf("records bound %d, constant %d", s.opts.MaxRecords, MaxRecordsPerAccount)
	}
	if s.opts.MaxVerdictBytes != MaxVerdictBytesPerAccount || MaxVerdictBytesPerAccount != 64<<20 {
		t.Errorf("verdict bytes bound %d, constant %d", s.opts.MaxVerdictBytes, MaxVerdictBytesPerAccount)
	}
}

func TestAcknowledgedAndAnsweredRecordsCountAgainstTheRecordBound(t *testing.T) {
	dir, c := t.TempDir(), newClock()
	s := openStore(t, dir, c, Options{TotalBytes: 1 << 30, MaxRecords: 3})
	lim := Limits{MaxBytes: 1 << 20, MaxPackets: 2, MaxAccountBytes: 1 << 22}

	// three records that no longer wait: ticketsPerAccount (2) counts none of them, the record bound counts all
	put(t, s, "alice", "p1", []byte("x"), lim)
	if err := s.Ack("alice", "p1"); err != nil {
		t.Fatal(err)
	}
	put(t, s, "alice", "p2", []byte("x"), lim)
	if err := s.Result("alice", "p2", json.RawMessage(`{"v":1}`)); err != nil {
		t.Fatal(err)
	}
	put(t, s, "alice", "p3", []byte("x"), lim)
	if got := s.Unacknowledged("alice"); got != 1 {
		t.Fatalf("one packet still waits, Unacknowledged = %d", got)
	}
	if err := s.Check("alice", "p4", 1, lim); !errors.Is(err, ErrCapacity) {
		t.Errorf("a fourth record: %v", err)
	}
	if _, err := s.Begin("alice", "d", "p4", 1, json.RawMessage(box1), lim); !errors.Is(err, ErrCapacity) {
		t.Errorf("Begin of a fourth record: %v", err)
	}
	if n := count(files(t, dir), ".part"); n != 0 {
		t.Errorf("%d part files after the refusal", n)
	}
	// a retry of a held packet adds no record: a stored one is replaced, an acknowledged one is a duplicate
	if err := s.Check("alice", "p3", 1, lim); err != nil {
		t.Errorf("a retry of the stored packet at the bound: %v", err)
	}
	if _, err := s.Begin("alice", "d", "p1", 1, json.RawMessage(box1), lim); !errors.Is(err, ErrDuplicate) {
		t.Errorf("a put of an acknowledged packet at the bound: %v", err)
	}
	// another account has its own bound
	put(t, s, "bob", "q1", []byte("x"), lim)
	// the retention frees the records (three of alice and the one of bob)
	c.advance(DefaultRetention)
	if n, err := s.Sweep(); n != 4 || err != nil {
		t.Fatalf("Sweep = %d %v", n, err)
	}
	if err := s.Check("alice", "p4", 1, lim); err != nil {
		t.Errorf("after the retention: %v", err)
	}
}

func TestAPutInFlightCountsAgainstTheRecordBoundOnce(t *testing.T) {
	dir, c := t.TempDir(), newClock()
	s := openStore(t, dir, c, Options{TotalBytes: 1 << 30, MaxRecords: 3})
	lim := Limits{MaxBytes: 1 << 20, MaxPackets: 9, MaxAccountBytes: 1 << 22}
	put(t, s, "alice", "p1", []byte("x"), lim)
	if err := s.Ack("alice", "p1"); err != nil {
		t.Fatal(err)
	}
	put(t, s, "alice", "p2", []byte("x"), lim)
	// a retry of the stored p2 is in flight: the packet is one record, not two
	retry, err := s.Begin("alice", "d", "p2", 1, json.RawMessage(box1), lim)
	if err != nil {
		t.Fatalf("a retry in flight: %v", err)
	}
	p3, err := s.Begin("alice", "d", "p3", 1, json.RawMessage(box1), lim)
	if err != nil {
		t.Fatalf("the third record (p1, p2 and p3): %v", err)
	}
	if err := s.Check("alice", "p4", 1, lim); !errors.Is(err, ErrCapacity) {
		t.Errorf("a fourth record while p3 is in flight: %v", err)
	}
	p3.Abort()
	retry.Abort()
	if err := s.Check("alice", "p4", 1, lim); err != nil {
		t.Errorf("after the aborts: %v", err)
	}
}

func TestTheAccountLimitsWinOverTheRecordBound(t *testing.T) {
	dir, c := t.TempDir(), newClock()
	s := openStore(t, dir, c, Options{TotalBytes: 1 << 30, MaxRecords: 2})
	lim := Limits{MaxBytes: 1 << 20, MaxPackets: 2, MaxAccountBytes: 1 << 22}
	put(t, s, "alice", "p1", []byte("x"), lim)
	put(t, s, "alice", "p2", []byte("x"), lim)
	if err := s.Check("alice", "p3", 1, lim); !errors.Is(err, ErrLimitReached) {
		t.Errorf("ticketsPerAccount comes before the record bound: %v", err)
	}
}

func TestAVerdictAboveTheVerdictByteBoundIsRefusedAndStoresNothing(t *testing.T) {
	dir, c := t.TempDir(), newClock()
	verdict := json.RawMessage(`{"v":1,"pad":"` + strings.Repeat("a", 10) + `"}`)
	n := len(verdict)
	s := openStore(t, dir, c, Options{TotalBytes: 1 << 30, MaxVerdictBytes: int64(2*n + n/2)})
	for _, id := range []string{"p1", "p2", "p3"} {
		put(t, s, "alice", id, []byte("sealed"), roomy)
	}
	if err := s.Result("alice", "p1", verdict); err != nil {
		t.Fatal(err)
	}
	if err := s.Result("alice", "p2", verdict); err != nil {
		t.Fatal(err)
	}
	// the third would take the account to 3n of 2.5n: refused, p3 is as it was (stored, its bytes kept)
	if err := s.Result("alice", "p3", verdict); !errors.Is(err, ErrCapacity) {
		t.Fatalf("a verdict above the bound: %v", err)
	}
	st := s.States("alice", []string{"p3"})
	if len(st) != 1 || st[0].Stage != StageStored || st[0].Verdict != nil {
		t.Errorf("p3 after the refusal: %+v", st)
	}
	if got := count(files(t, dir), ".bin"); got != 1 {
		t.Errorf("the bytes of p3 must stay: %d .bin files", got)
	}
	// the second verdict of a packet replaces the first: it does not count twice
	if err := s.Result("alice", "p1", verdict); err != nil {
		t.Errorf("a replacing verdict: %v", err)
	}
	// a smaller one for p3 fits
	if err := s.Result("alice", "p3", json.RawMessage(`{"v":1}`)); err != nil {
		t.Errorf("a small verdict: %v", err)
	}
	// a verdict for a packet the store does not hold is not found, not capacity
	if err := s.Result("alice", "nope", verdict); !errors.Is(err, ErrNotFound) {
		t.Errorf("an unknown packet: %v", err)
	}
	// the bound is per account
	put(t, s, "bob", "q1", []byte("sealed"), roomy)
	if err := s.Result("bob", "q1", verdict); err != nil {
		t.Errorf("another account: %v", err)
	}
	// the refusal and the stored verdicts survive a restart as they are
	again := openStore(t, dir, c, Options{TotalBytes: 1 << 30, MaxVerdictBytes: int64(2*n + n/2)})
	if st := again.States("alice", []string{"p1", "p2", "p3"}); len(st) != 3 || st[0].Stage != StageAnswered || st[2].Stage != StageAnswered {
		t.Errorf("after a restart: %+v", st)
	}
}

func TestTheListCursorIsACountOfStoredPacketsToSkip(t *testing.T) {
	dir, c := t.TempDir(), newClock()
	s := openStore(t, dir, c, Options{TotalBytes: 1 << 30})
	for _, id := range []string{"a", "b", "c"} {
		put(t, s, "alice", id, []byte("x"), roomy)
		c.advance(time.Second)
	}
	ids := func(since int64) string {
		var out []string
		for _, r := range s.List("alice", since) {
			out = append(out, r.PacketID)
		}
		return strings.Join(out, ",")
	}
	if got := ids(0); got != "a,b,c" {
		t.Errorf("since 0: %s", got)
	}
	if got := ids(2); got != "c" {
		t.Errorf("since 2: %s", got)
	}
	if got := ids(3); got != "" {
		t.Errorf("since 3: %s", got)
	}
	if got := ids(99); got != "" {
		t.Errorf("since 99: %s", got)
	}
	_ = s.Ack("alice", "a")
	if got := ids(0); got != "b,c" {
		t.Errorf("after acking a: %s", got)
	}
	if s.List("nobody", 0) == nil {
		t.Error("List must never be nil")
	}
}

func TestStatesAnswerInTheOrderOfTheRequestOnceAndOnlyForHeldIds(t *testing.T) {
	dir, c := t.TempDir(), newClock()
	s := openStore(t, dir, c, Options{TotalBytes: 1 << 30})
	put(t, s, "alice", "a", []byte("x"), roomy)
	put(t, s, "alice", "b", []byte("x"), roomy)
	if err := s.Result("alice", "b", json.RawMessage(`{"v":1}`)); err != nil {
		t.Fatal(err)
	}
	st := s.States("alice", []string{"b", "missing", "a", "b"})
	if len(st) != 2 || st[0].PacketID != "b" || st[0].Stage != StageAnswered || st[0].Verdict == nil ||
		st[1].PacketID != "a" || st[1].Stage != StageStored || st[1].Verdict != nil {
		t.Fatalf("States = %+v", st)
	}
	if got := s.States("alice", []string{"missing"}); got == nil || len(got) != 0 {
		t.Errorf("none held must be an empty non-nil slice: %#v", got)
	}
	if got := s.States("nobody", []string{"a"}); got == nil || len(got) != 0 {
		t.Errorf("an unknown account: %#v", got)
	}
}

func TestTheStoreSurvivesARestartAndCleansWhatAKillLeft(t *testing.T) {
	dir, c := t.TempDir(), newClock()
	s := openStore(t, dir, c, Options{TotalBytes: 1 << 30})
	put(t, s, "alice", "a", []byte("aaaa"), roomy)
	put(t, s, "alice", "b", []byte("bbbb"), roomy)
	put(t, s, "bob", "c", []byte("cccc"), roomy)
	_ = s.Ack("alice", "b")
	if err := s.Result("alice", "b", json.RawMessage(`{"v":1,"ct":"ZZ"}`)); err != nil {
		t.Fatal(err)
	}
	if _, err := s.PutProjects("alice", json.RawMessage(`{"v":1,"ct":"PP"}`)); err != nil {
		t.Fatal(err)
	}
	// what a kill leaves: a part file, a temp file and a byte file no record names
	aliceDir := s.acctDir("alice")
	for _, junk := range []string{"x-9.part", "y.json.tmp", "z-8.bin"} {
		if err := os.WriteFile(filepath.Join(aliceDir, junk), []byte("junk"), 0o600); err != nil {
			t.Fatal(err)
		}
	}

	r := openStore(t, dir, c, Options{TotalBytes: 1 << 30})
	if recs := r.List("alice", 0); len(recs) != 1 || recs[0].PacketID != "a" || string(recs[0].Box) != box1 {
		t.Fatalf("List after restart = %+v", recs)
	}
	st := r.States("alice", []string{"a", "b"})
	if len(st) != 2 || st[0].Stage != StageStored || st[1].Stage != StageAnswered || string(st[1].Verdict) != `{"v":1,"ct":"ZZ"}` {
		t.Fatalf("States after restart = %+v", st)
	}
	if box, ok := r.Projects("alice"); !ok || string(box) != `{"v":1,"ct":"PP"}` {
		t.Errorf("Projects after restart = %q %v", box, ok)
	}
	blob, err := r.Read("bob", "c")
	if err != nil {
		t.Fatal(err)
	}
	got, _ := io.ReadAll(blob.File)
	_ = blob.Close()
	if string(got) != "cccc" {
		t.Errorf("bytes after restart = %q", got)
	}
	list := files(t, dir)
	if count(list, ".part") != 0 || count(list, ".tmp") != 0 || count(list, ".bin") != 2 {
		t.Errorf("after the restart: %v", list)
	}
	// the counter goes on: a new packet sorts after the old ones
	put(t, r, "alice", "d", []byte("dddd"), roomy)
	if recs := r.List("alice", 0); len(recs) != 2 || recs[1].PacketID != "d" {
		t.Errorf("List = %+v", recs)
	}
	p, bytesHeld := r.Held()
	if p != 3 || bytesHeld != 12 {
		t.Errorf("Held = %d, %d", p, bytesHeld)
	}
}

func TestARecordWhoseBytesAreGoneIsDroppedAtOpen(t *testing.T) {
	dir, c := t.TempDir(), newClock()
	s := openStore(t, dir, c, Options{TotalBytes: 1 << 30})
	put(t, s, "alice", "a", []byte("aaaa"), roomy)
	put(t, s, "alice", "b", []byte("bbbb"), roomy)
	for _, f := range files(t, dir) {
		if strings.HasSuffix(f, ".bin") {
			if err := os.WriteFile(filepath.Join(dir, filepath.FromSlash(f)), []byte("zz"), 0o600); err != nil { // another size
				t.Fatal(err)
			}
			break
		}
	}
	r := openStore(t, dir, c, Options{TotalBytes: 1 << 30})
	if got := r.Records(); got != 1 {
		t.Errorf("%d records after the restart, want the one whose bytes are whole", got)
	}
}

func TestACorruptRecordFileFailsOpen(t *testing.T) {
	dir, c := t.TempDir(), newClock()
	s := openStore(t, dir, c, Options{TotalBytes: 1 << 30})
	put(t, s, "alice", "a", []byte("aaaa"), roomy)
	rec := s.recordPath("alice", "a")
	if err := os.WriteFile(rec, []byte("{"), 0o600); err != nil {
		t.Fatal(err)
	}
	if _, err := Open(dir, c.now, Options{}); err == nil {
		t.Error("Open accepted a record file that is no JSON")
	} else if strings.Contains(err.Error(), "alice") {
		t.Errorf("an error names the account: %v", err)
	}
}

func TestTheRetentionEndsEveryStageAfterSevenDays(t *testing.T) {
	dir, c := t.TempDir(), newClock()
	s := openStore(t, dir, c, Options{TotalBytes: 1 << 30})
	put(t, s, "alice", "old", []byte("x"), roomy)
	put(t, s, "alice", "answered", []byte("x"), roomy)
	if err := s.Result("alice", "answered", json.RawMessage(`{"v":1}`)); err != nil {
		t.Fatal(err)
	}
	c.advance(DefaultRetention - time.Second)
	put(t, s, "alice", "new", []byte("x"), roomy)
	if n, err := s.Sweep(); n != 0 || err != nil {
		t.Fatalf("a second before the end: %d %v", n, err)
	}
	c.advance(time.Second)
	n, err := s.Sweep()
	if n != 2 || err != nil {
		t.Fatalf("Sweep at the end = %d %v", n, err)
	}
	if st := s.States("alice", []string{"old", "answered", "new"}); len(st) != 1 || st[0].PacketID != "new" {
		t.Errorf("States = %+v", st)
	}
	list := files(t, dir)
	if count(list, ".bin") != 1 || count(list, ".json") != 1 {
		t.Errorf("files after the sweep: %v", list)
	}
	c.advance(DefaultRetention)
	if n, _ := s.Sweep(); n != 1 {
		t.Errorf("the last packet: %d", n)
	}
	if got := files(t, dir); len(got) != 0 {
		t.Errorf("files left: %v", got)
	}
}

func TestAnOperatorRetentionIsUsed(t *testing.T) {
	dir, c := t.TempDir(), newClock()
	s := openStore(t, dir, c, Options{TotalBytes: 1 << 30, Retention: time.Hour})
	put(t, s, "alice", "a", []byte("x"), roomy)
	c.advance(time.Hour)
	if n, _ := s.Sweep(); n != 1 {
		t.Errorf("Sweep = %d", n)
	}
}

func TestEraseRemovesTheAccountAndNothingOfAnother(t *testing.T) {
	dir, c := t.TempDir(), newClock()
	s := openStore(t, dir, c, Options{TotalBytes: 1 << 30})
	put(t, s, "alice", "a", []byte("aaaa"), roomy)
	put(t, s, "alice", "b", []byte("bbbb"), roomy)
	put(t, s, "bob", "c", []byte("cccc"), roomy)
	if _, err := s.PutProjects("alice", json.RawMessage(`{"v":1}`)); err != nil {
		t.Fatal(err)
	}
	if n, err := s.Erase("alice"); n != 2 || err != nil {
		t.Fatalf("Erase = %d %v", n, err)
	}
	if n, err := s.Erase("alice"); n != 0 || err != nil {
		t.Fatalf("a second Erase = %d %v", n, err)
	}
	if got := s.List("alice", 0); len(got) != 0 {
		t.Errorf("List = %+v", got)
	}
	if _, ok := s.Projects("alice"); ok {
		t.Error("the projects box survived")
	}
	if _, err := s.Read("alice", "a"); !errors.Is(err, ErrNotFound) {
		t.Errorf("Read: %v", err)
	}
	if blob, err := s.Read("bob", "c"); err != nil {
		t.Errorf("bob's packet: %v", err)
	} else {
		_ = blob.File.Close() // an open blob would keep the temporary folder from being removed
	}
	list := files(t, dir)
	if count(list, ".bin") != 1 || count(list, ".json") != 1 {
		t.Errorf("files after the erase: %v", list)
	}
	r := openStore(t, dir, c, Options{TotalBytes: 1 << 30})
	if got := r.Records(); got != 1 {
		t.Errorf("%d records after a restart", got)
	}
	// the account may start again
	put(t, s, "alice", "a", []byte("again"), roomy)
}

func TestTheProjectsBoxIsTheNewestOne(t *testing.T) {
	dir, c := t.TempDir(), newClock()
	s := openStore(t, dir, c, Options{TotalBytes: 1 << 30})
	if _, ok := s.Projects("alice"); ok {
		t.Fatal("a box from nowhere")
	}
	if _, err := s.PutProjects("alice", json.RawMessage(`{"v":1,"n":1}`)); err != nil {
		t.Fatal(err)
	}
	at, err := s.PutProjects("alice", json.RawMessage("{\"v\":1, \"n\":2}"))
	if err != nil || !at.Equal(c.now()) {
		t.Fatalf("PutProjects: %v %v", at, err)
	}
	if box, ok := s.Projects("alice"); !ok || string(box) != `{"v":1,"n":2}` {
		t.Errorf("Projects = %q %v", box, ok)
	}
	if _, err := s.PutProjects("alice", json.RawMessage(`nope`)); err == nil {
		t.Error("a box that is no JSON was stored")
	}
	if box, _ := s.Projects("alice"); string(box) != `{"v":1,"n":2}` {
		t.Errorf("a refused box replaced the newest: %q", box)
	}
	if _, err := s.Erase("alice"); err != nil {
		t.Fatal(err)
	}
}

func TestABoxIsKeptByteForByteThroughARestart(t *testing.T) {
	dir, c := t.TempDir(), newClock()
	s := openStore(t, dir, c, Options{TotalBytes: 1 << 30})
	box := "{\"v\":1,\"ct\":\"a b<&>\\u00e9\"}"
	p, err := s.Begin("alice", "d", "p1", 1, json.RawMessage("{ \"v\": 1,\n \"ct\": \"a b<&>\\u00e9\" }"), roomy)
	if err != nil {
		t.Fatal(err)
	}
	_, _ = p.Write([]byte("x"))
	if _, err := p.Commit(); err != nil {
		t.Fatal(err)
	}
	r := openStore(t, dir, c, Options{TotalBytes: 1 << 30})
	recs := r.List("alice", 0)
	if len(recs) != 1 {
		t.Fatalf("%d records after the restart", len(recs))
	}
	if string(recs[0].Box) != box {
		t.Fatalf("box after restart = %q, want %q", recs[0].Box, box)
	}
}

func TestNeitherAPathNorAnErrorShowsALoginOrAPacketID(t *testing.T) {
	dir, c := t.TempDir(), newClock()
	s := openStore(t, dir, c, Options{TotalBytes: 1 << 30})
	put(t, s, "alice-the-login", "packet-id-secret", []byte("x"), roomy)
	if _, err := s.PutProjects("alice-the-login", json.RawMessage(`{"v":1}`)); err != nil {
		t.Fatal(err)
	}
	for _, f := range files(t, dir) {
		if strings.Contains(f, "alice") || strings.Contains(f, "secret") || strings.Contains(f, "packet") {
			t.Errorf("a path shows a name: %s", f)
		}
	}
	for _, err := range []error{ErrLimitReached, ErrCapacity, ErrDuplicate, ErrNotFound, ErrShort, ErrClosed} {
		if strings.Contains(err.Error(), "alice") || strings.Contains(err.Error(), "secret") {
			t.Errorf("an error shows a name: %v", err)
		}
	}
	metas := s.Metas("alice-the-login")
	if len(metas) != 1 || metas[0].PacketID != "packet-id-secret" || metas[0].Size != 1 || metas[0].Stage != StageStored ||
		metas[0].BoxBytes != len(box1) || metas[0].SourceDeviceID != "device-1" {
		t.Errorf("Metas = %+v", metas)
	}
}
