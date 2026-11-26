// Package tickets keeps the sealed ticket packets of DEVICE-EXCHANGE 1.21 (items GI to GO and GQ to GS, ticket
// FMSWIN-0389): per account, the packets that wait on the server for a receiving PC. A packet is the sealed bytes of
// one file on disk, its box, and a small stage record (`stored`, `received`, `answered`); the newest project-list
// box of the account sits beside them. The server never opens a box or a sealed segment (item DQ): a box is one JSON
// object that is stored and handed back as it came, and nothing in this package reads inside it. The package
// imports no other package of the server (like internal/notes), so the wire layer and the engine can both depend on
// it without a cycle.
//
// Layout (item GL), under the data directory:
//
//	tickets/<sha256(account)[:32]>/<sha256(packetId)[:32]>.json         the stage record, with the box
//	tickets/<sha256(account)[:32]>/<sha256(packetId)[:32]>-<seq>.bin    the sealed bytes of an unacknowledged packet
//	tickets/<sha256(account)[:32]>/projects.json                        the newest project-list box
//
// Names are derived from hashes so that neither a path nor an error ever shows a login or a packetId. A put writes a
// fresh `.part` file and renames it to a `.bin` of its own name: a retry replaces a packet by pointing its record at
// the new file and deleting the old one afterwards, so nothing is ever renamed or written over a file a receiver may
// be reading (on Windows that fails). A file that cannot be deleted yet is remembered and deleted by the next Sweep.
//
// Nothing here logs or prints a box, a segment or a packetId: an error never carries one.
package tickets

import (
	"bytes"
	"crypto/sha256"
	"encoding/hex"
	"encoding/json"
	"errors"
	"fmt"
	"os"
	"path/filepath"
	"sort"
	"strconv"
	"strings"
	"sync"
	"time"
)

// Dir is the store's folder inside the data directory. It exists from the first accepted put on, so a server that
// never saw a ticket keeps the directory it had before the channel existed.
const Dir = "tickets"

// StoreVersion is the shape of a record file and of the projects file.
const StoreVersion = 1

// DefaultRetention is the server's own retention of item GK: seven days after `storedAt`.
const DefaultRetention = 604800 * time.Second

// DefaultTotalBytes is the default of `ticketBytesTotal` (item GI): what the server holds for every account
// together before it refuses a put with `capacity`.
const DefaultTotalBytes int64 = 8 << 30

// MaxRecordsPerAccount is the server's own working bound on the records an account holds, of every stage (`stored`,
// `received` and `answered`): an acknowledged or answered record keeps its box (and a verdict) until the retention
// ends, and `ticketsPerAccount` counts only the packets that still wait, so without this bound an authenticated device
// could fill the disk and the memory of the server with acknowledged records. It is a working bound under DEVICE-
// EXCHANGE section 1.4 (a server may hold less than the contract allows and then refuses with the reason of item GK
// `capacity`: "the server cannot hold another packet now"), not a contract number and not an operator setting. A put
// that would make the account hold more is refused `capacity`, in the limits step of the order of item GK. Together
// with the bound of the engine on the box of a put (wire.MaxTicketBoxBytes, 96 KiB, refused `limit-reached` before any
// byte flows) it bounds the boxes an account keeps at 1024 x 96 KiB, in memory and on disk; the verdict boxes have
// MaxVerdictBytesPerAccount.
const MaxRecordsPerAccount = 1024

// MaxVerdictBytesPerAccount is the server's own working bound (the same section) on the bytes of the stored verdict
// boxes of one account together. A `ticket-result` that would pass it is refused `capacity` and stores nothing.
const MaxVerdictBytesPerAccount int64 = 64 << 20

// The stages of a packet as the record keeps them (item GK).
const (
	StageStored   = "stored"
	StageReceived = "received"
	StageAnswered = "answered"
)

const projectsFile = "projects.json"

var (
	// ErrLimitReached is a put above `ticketBytes` or above either account limit (item GK: `limit-reached`).
	ErrLimitReached = errors.New("tickets: a limit of the account would be exceeded")
	// ErrCapacity is a put the server cannot hold now: the bytes of every account together would pass
	// `ticketBytesTotal`, or the account would hold more than MaxRecordsPerAccount records (item GK: `capacity`); also
	// a verdict that would take the verdict bytes of the account above MaxVerdictBytesPerAccount.
	ErrCapacity = errors.New("tickets: the server cannot hold another packet now")
	// ErrDuplicate is a put for a packet a receiver already acknowledged (item GK: `duplicate`).
	ErrDuplicate = errors.New("tickets: the packet was acknowledged already")
	// ErrNotFound is a packet the store does not hold (for a read: one that holds no bytes any more).
	ErrNotFound = errors.New("tickets: no such packet")
	// ErrShort is a commit of a put that received fewer or more bytes than it declared.
	ErrShort = errors.New("tickets: the stream did not carry the declared size")
	// ErrClosed is a use of a put that was committed or aborted already.
	ErrClosed = errors.New("tickets: the put is finished")
)

// Limits are the three limits of item GI that one put is checked against, resolved for the account. A limit of 0
// is a value: it refuses every put.
type Limits struct {
	MaxBytes        int64 // `ticketBytes`: the sealed size of one packet
	MaxPackets      int   // `ticketsPerAccount`: unacknowledged packets of the account
	MaxAccountBytes int64 // `ticketBytesPerAccount`: their sealed bytes together
}

// Options are the server-wide settings of the store.
type Options struct {
	Retention  time.Duration // 0 or less: DefaultRetention
	TotalBytes int64         // `ticketBytesTotal`

	// The two working bounds of the server (DEVICE-EXCHANGE section 1.4). Not settings of a deployment: the zero value
	// is the constant, and only a test sets another number.
	MaxRecords      int   // 0 or less: MaxRecordsPerAccount
	MaxVerdictBytes int64 // 0 or less: MaxVerdictBytesPerAccount
}

// Record is one stored packet as `ticket-queue` lists it (item GK). Box is shared with the store: the store never
// changes it, a caller must not either.
type Record struct {
	PacketID       string
	Size           int64
	StoredAt       string // RFC 3339, UTC
	SourceDeviceID string
	Box            json.RawMessage
}

// State is one packet as `ticket-states` reports it (item GR). Verdict is set only for the stage `answered`.
type State struct {
	PacketID string
	Stage    string
	Verdict  json.RawMessage
}

// Meta is what the operator may see of a packet (item GL): the packetId, size, storedAt, sourceDeviceId, stage and
// the size of its box. Never the box, a verdict or a byte of the packet.
type Meta struct {
	PacketID       string
	Size           int64
	StoredAt       string
	SourceDeviceID string
	Stage          string
	BoxBytes       int
}

// Blob is a stored packet opened for a fetch: the sealed bytes as a file, positioned at their start. The caller
// closes it.
type Blob struct {
	File *os.File
	Size int64
	Box  json.RawMessage
}

// Close closes the file.
func (b *Blob) Close() error { return b.File.Close() }

// packet is the memory form of one record.
type packet struct {
	id         string
	size       int64
	seq        int64
	storedAt   time.Time
	source     string
	stage      string
	file       string // name of the bytes file, empty once the packet was acknowledged
	box        []byte
	verdict    []byte
	receivedAt time.Time
	answeredAt time.Time
}

// recordFile is the shape of a record file. The two boxes are base64 (`[]byte`): a sealed box is kept byte for byte
// and encoding/json would otherwise rewrite parts of a JSON string in it.
type recordFile struct {
	StoreVersion   int    `json:"storeVersion"`
	Account        string `json:"account"`
	PacketID       string `json:"packetId"`
	Stage          string `json:"stage"`
	Size           int64  `json:"size"`
	Seq            int64  `json:"seq"`
	StoredAt       string `json:"storedAt"`
	SourceDeviceID string `json:"sourceDeviceId"`
	File           string `json:"file,omitempty"`
	ReceivedAt     string `json:"receivedAt,omitempty"`
	AnsweredAt     string `json:"answeredAt,omitempty"`
	Box            []byte `json:"box"`
	Verdict        []byte `json:"verdict,omitempty"`
}

type projectsShape struct {
	StoreVersion int    `json:"storeVersion"`
	Account      string `json:"account"`
	StoredAt     string `json:"storedAt"`
	Box          []byte `json:"box"`
}

// acct is the memory form of one account.
type acct struct {
	pkts       map[string]*packet
	projects   []byte
	projectsAt time.Time
}

// Store is the ticket packets of every account. It is safe for concurrent use.
type Store struct {
	dir  string
	now  func() time.Time
	opts Options

	mu        sync.Mutex
	accts     map[string]*acct
	seq       int64
	inflight  map[*Pending]struct{}
	leftovers map[string]struct{} // files that could not be deleted yet (open on Windows), retried by Sweep
}

func hashName(s string) string {
	sum := sha256.Sum256([]byte(s))
	return hex.EncodeToString(sum[:16])
}

func compact(raw []byte) ([]byte, error) {
	var buf bytes.Buffer
	if err := json.Compact(&buf, raw); err != nil {
		return nil, fmt.Errorf("tickets: a box is not valid JSON: %w", err)
	}
	return buf.Bytes(), nil
}

func formatTime(t time.Time) string { return t.UTC().Format(time.RFC3339) }

func parseTime(s string) time.Time {
	t, err := time.Parse(time.RFC3339, s)
	if err != nil {
		return time.Time{}
	}
	return t
}

// Open reads the store of a data directory; an absent folder is an empty store, and nothing is written until the
// first accepted put. A `.part`, `.tmp` or `.bin` file that no record names is the leftover of a put or a delete a
// kill cut short, and is deleted; a stored record whose bytes are missing or of another size is dropped.
func Open(dir string, now func() time.Time, opts Options) (*Store, error) {
	if now == nil {
		now = time.Now
	}
	if opts.Retention <= 0 {
		opts.Retention = DefaultRetention
	}
	if opts.MaxRecords <= 0 {
		opts.MaxRecords = MaxRecordsPerAccount
	}
	if opts.MaxVerdictBytes <= 0 {
		opts.MaxVerdictBytes = MaxVerdictBytesPerAccount
	}
	s := &Store{dir: dir, now: now, opts: opts, accts: map[string]*acct{}, inflight: map[*Pending]struct{}{},
		leftovers: map[string]struct{}{}}
	root := filepath.Join(dir, Dir)
	ents, err := os.ReadDir(root)
	if errors.Is(err, os.ErrNotExist) {
		return s, nil
	}
	if err != nil {
		return nil, err
	}
	for _, e := range ents {
		if !e.IsDir() {
			continue
		}
		if err := s.loadAccount(filepath.Join(root, e.Name())); err != nil {
			return nil, err
		}
	}
	return s, nil
}

func (s *Store) loadAccount(path string) error {
	ents, err := os.ReadDir(path)
	if err != nil {
		return err
	}
	dirName := filepath.Base(path)
	var account string
	var a *acct
	use := func(name string) (*acct, error) {
		if hashName(name) != dirName {
			return nil, errors.New("tickets: a record sits in the folder of another account")
		}
		if a == nil {
			account = name
			if _, dup := s.accts[account]; dup {
				return nil, errors.New("tickets: an account is held twice")
			}
			a = &acct{pkts: map[string]*packet{}}
			s.accts[account] = a
		}
		return a, nil
	}
	keep := map[string]bool{}
	for _, e := range ents {
		name := e.Name()
		if e.IsDir() || !strings.HasSuffix(name, ".json") {
			continue
		}
		full := filepath.Join(path, name)
		data, err := os.ReadFile(full)
		if err != nil {
			return err
		}
		if name == projectsFile {
			var ps projectsShape
			if err := json.Unmarshal(data, &ps); err != nil {
				return fmt.Errorf("tickets: %s is not valid JSON: %w", projectsFile, err)
			}
			if ps.StoreVersion != StoreVersion {
				return fmt.Errorf("tickets: %s has storeVersion %d, this server reads %d", projectsFile, ps.StoreVersion, StoreVersion)
			}
			ac, err := use(ps.Account)
			if err != nil {
				return err
			}
			ac.projects, ac.projectsAt = ps.Box, parseTime(ps.StoredAt)
			continue
		}
		var rf recordFile
		if err := json.Unmarshal(data, &rf); err != nil {
			return fmt.Errorf("tickets: a record file is not valid JSON: %w", err)
		}
		if rf.StoreVersion != StoreVersion {
			return fmt.Errorf("tickets: a record file has storeVersion %d, this server reads %d", rf.StoreVersion, StoreVersion)
		}
		if name != hashName(rf.PacketID)+".json" {
			return errors.New("tickets: a record file does not carry the name of its packet")
		}
		switch rf.Stage {
		case StageStored, StageReceived, StageAnswered:
		default:
			return errors.New("tickets: a record file holds an unknown stage")
		}
		ac, err := use(rf.Account)
		if err != nil {
			return err
		}
		p := &packet{id: rf.PacketID, size: rf.Size, seq: rf.Seq, storedAt: parseTime(rf.StoredAt), source: rf.SourceDeviceID,
			stage: rf.Stage, file: rf.File, box: rf.Box, verdict: rf.Verdict,
			receivedAt: parseTime(rf.ReceivedAt), answeredAt: parseTime(rf.AnsweredAt)}
		if p.stage == StageStored {
			fi, serr := os.Stat(filepath.Join(path, p.file))
			if p.file == "" || serr != nil || !fi.Mode().IsRegular() || fi.Size() != p.size {
				_ = os.Remove(full) // the bytes are gone: the packet is, the sender sees it absent
				continue
			}
			keep[p.file] = true
		}
		if p.seq > s.seq {
			s.seq = p.seq
		}
		ac.pkts[p.id] = p
	}
	for _, e := range ents {
		name := e.Name()
		if e.IsDir() {
			continue
		}
		switch {
		case strings.HasSuffix(name, ".part"), strings.HasSuffix(name, ".tmp"):
			_ = os.Remove(filepath.Join(path, name))
		case strings.HasSuffix(name, ".bin") && !keep[name]:
			_ = os.Remove(filepath.Join(path, name))
		}
	}
	if a != nil && len(a.pkts) == 0 && a.projects == nil {
		delete(s.accts, account)
	}
	return nil
}

func (s *Store) acctDir(account string) string {
	return filepath.Join(s.dir, Dir, hashName(account))
}

func (s *Store) recordPath(account, id string) string {
	return filepath.Join(s.acctDir(account), hashName(id)+".json")
}

// writeAtomic writes data to path through a temp file and a rename, so a kill leaves the previous file whole.
func writeAtomic(path string, data []byte) error {
	if err := os.MkdirAll(filepath.Dir(path), 0o700); err != nil {
		return err
	}
	tmp := path + ".tmp"
	if err := os.WriteFile(tmp, data, 0o600); err != nil {
		if fi, serr := os.Lstat(tmp); serr == nil && fi.Mode().IsRegular() {
			_ = os.Remove(tmp)
		}
		return err
	}
	if err := os.Rename(tmp, path); err != nil {
		_ = os.Remove(tmp)
		return err
	}
	return nil
}

func (s *Store) writeRecordLocked(account string, p *packet) error {
	rf := recordFile{StoreVersion: StoreVersion, Account: account, PacketID: p.id, Stage: p.stage, Size: p.size,
		Seq: p.seq, StoredAt: formatTime(p.storedAt), SourceDeviceID: p.source, File: p.file, Box: p.box, Verdict: p.verdict}
	if !p.receivedAt.IsZero() {
		rf.ReceivedAt = formatTime(p.receivedAt)
	}
	if !p.answeredAt.IsZero() {
		rf.AnsweredAt = formatTime(p.answeredAt)
	}
	data, err := json.MarshalIndent(rf, "", "  ")
	if err != nil {
		return err
	}
	return writeAtomic(s.recordPath(account, p.id), data)
}

// removeLocked deletes a file that is not the source of truth any more. A failure other than "it is gone" is the
// open file of a reader on Windows: it is remembered and deleted by the next Sweep, and Open deletes it at a restart
// because no record names it.
func (s *Store) removeLocked(path string) {
	if err := os.Remove(path); err != nil && !errors.Is(err, os.ErrNotExist) {
		s.leftovers[path] = struct{}{}
	}
}

func (s *Store) binPath(account string, p *packet) string {
	return filepath.Join(s.acctDir(account), p.file)
}

// limitsLocked is the limits step of the order of item GK. The packet being replaced (a retry of the same packetId)
// does not count against itself. After the three account limits and before the server total it applies the server's
// own bound on the records of the account (MaxRecordsPerAccount: the records of every stage, and the puts in flight
// for another packetId, each packet counted once): a put that would take the account above it is ErrCapacity.
func (s *Store) limitsLocked(account, id string, size int64, lim Limits) error {
	if size > lim.MaxBytes {
		return ErrLimitReached
	}
	var count int
	var acctBytes, total int64
	held := map[string]struct{}{} // the other packetIds the account holds a record or a put in flight for
	for name, a := range s.accts {
		for pid, p := range a.pkts {
			if name == account && pid != id {
				held[pid] = struct{}{}
			}
			if p.stage != StageStored || (name == account && pid == id) {
				continue
			}
			total += p.size
			if name == account {
				count++
				acctBytes += p.size
			}
		}
	}
	for q := range s.inflight {
		if q.account == account && q.id == id {
			continue
		}
		total += q.size
		if q.account == account {
			count++
			acctBytes += q.size
			held[q.id] = struct{}{}
		}
	}
	if count >= lim.MaxPackets || acctBytes+size > lim.MaxAccountBytes {
		return ErrLimitReached
	}
	if len(held)+1 > s.opts.MaxRecords {
		return ErrCapacity
	}
	if total+size > s.opts.TotalBytes {
		return ErrCapacity
	}
	return nil
}

// Check answers whether a put of size bytes would pass the limits (item GK's third step: ErrLimitReached, or
// ErrCapacity for the server total). It changes nothing; Begin repeats it under the same lock as the reservation.
func (s *Store) Check(account, id string, size int64, lim Limits) error {
	s.mu.Lock()
	defer s.mu.Unlock()
	return s.limitsLocked(account, id, size, lim)
}

// Pending is a put in flight: the sealed bytes arrive through Write into a `.part` file, and Commit makes them a
// stored packet. The bytes of a put in flight count against the limits. A Pending is used by one goroutine.
type Pending struct {
	s       *Store
	account string
	id      string
	source  string
	size    int64
	box     []byte
	seq     int64
	part    string
	f       *os.File
	written int64
	done    bool
	flushed bool  // Flush ran: the file is synced and closed
	flushEr error // what Flush answered, repeated to a second call and to Commit
}

// Begin starts a put: the limits (ErrLimitReached, ErrCapacity), then the duplicate rule (ErrDuplicate: the packet
// is acknowledged and its record kept), in the order of item GK, and a `.part` file to write into. A packet that is
// stored and not yet acknowledged is replaced when the put commits (a retry overwrites a partial attempt).
func (s *Store) Begin(account, sourceDeviceID, id string, size int64, box json.RawMessage, lim Limits) (*Pending, error) {
	if size < 1 {
		return nil, errors.New("tickets: the size of a packet is at least 1")
	}
	own, err := compact(box)
	if err != nil {
		return nil, err
	}
	s.mu.Lock()
	defer s.mu.Unlock()
	if err := s.limitsLocked(account, id, size, lim); err != nil {
		return nil, err
	}
	if a := s.accts[account]; a != nil {
		if p := a.pkts[id]; p != nil && p.stage != StageStored {
			return nil, ErrDuplicate
		}
	}
	if err := os.MkdirAll(s.acctDir(account), 0o700); err != nil {
		return nil, err
	}
	s.seq++
	part := filepath.Join(s.acctDir(account), hashName(id)+"-"+strconv.FormatInt(s.seq, 10)+".part")
	f, err := os.OpenFile(part, os.O_WRONLY|os.O_CREATE|os.O_EXCL, 0o600)
	if err != nil {
		return nil, err
	}
	p := &Pending{s: s, account: account, id: id, source: sourceDeviceID, size: size, box: own, seq: s.seq, part: part, f: f}
	s.inflight[p] = struct{}{}
	return p, nil
}

// Write appends sealed bytes; more than the declared size is an error.
func (p *Pending) Write(b []byte) (int, error) {
	if p.done || p.flushed {
		return 0, ErrClosed
	}
	if p.written+int64(len(b)) > p.size {
		return 0, ErrShort
	}
	n, err := p.f.Write(b)
	p.written += int64(n)
	return n, err
}

// Written is the number of bytes received so far.
func (p *Pending) Written() int64 { return p.written }

// Abort drops a put that did not finish: the `.part` file is deleted and the reservation is released. It is safe
// to call after Commit or twice.
func (p *Pending) Abort() {
	s := p.s
	s.mu.Lock()
	defer s.mu.Unlock()
	if p.done {
		return
	}
	p.done = true
	delete(s.inflight, p)
	_ = p.f.Close()
	s.removeLocked(p.part)
}

// Flush makes the received bytes durable and closes the `.part` file: Sync, then Close. A packet may be 210 MiB, so
// the caller does it right after the last byte and BEFORE any lock of its own that other work waits on (ticket
// FMSWIN-0389, audit finding S2); Commit then only renames the file and writes the record. It is idempotent: until the
// put is finished a second call answers what the first did, without touching the file again. It stores nothing and
// does not release the reservation (Commit or Abort does). Before all the declared bytes arrived it is ErrShort and
// changes nothing, so the put may go on; after Commit or Abort it is ErrClosed. Commit calls it itself, so a caller
// that never flushes is still correct. Like the rest of Pending it is used by one goroutine.
func (p *Pending) Flush() error {
	if p.done {
		return ErrClosed
	}
	if p.flushed {
		return p.flushEr
	}
	if p.written != p.size {
		return ErrShort
	}
	p.flushed = true
	syncErr := p.f.Sync()
	closeErr := p.f.Close()
	if syncErr != nil {
		p.flushEr = syncErr
	} else {
		p.flushEr = closeErr
	}
	return p.flushEr
}

// Commit makes the received bytes a stored packet and returns its `storedAt` (the server clock at this moment). It
// fails with ErrShort when fewer bytes than declared arrived, and with ErrDuplicate when the packet was
// acknowledged while the bytes were on their way; in both cases nothing is stored. The record is written before the
// call returns; a write that fails leaves the previous state, in memory and on disk. The fsync of the bytes is
// Flush's: Commit runs it only when the caller did not, and a Flush that failed makes Commit fail the same way.
func (p *Pending) Commit() (time.Time, error) {
	s := p.s
	if p.done {
		return time.Time{}, ErrClosed
	}
	if p.written != p.size {
		p.Abort()
		return time.Time{}, ErrShort
	}
	flushErr := p.Flush() // a no-op when the caller flushed already

	s.mu.Lock()
	defer s.mu.Unlock()
	p.done = true
	delete(s.inflight, p)
	if flushErr != nil {
		s.removeLocked(p.part)
		return time.Time{}, flushErr
	}
	a := s.accts[p.account]
	var old *packet
	if a != nil {
		old = a.pkts[p.id]
	}
	if old != nil && old.stage != StageStored {
		s.removeLocked(p.part)
		return time.Time{}, ErrDuplicate
	}
	bin := strings.TrimSuffix(p.part, ".part") + ".bin"
	if err := os.Rename(p.part, bin); err != nil {
		s.removeLocked(p.part)
		return time.Time{}, err
	}
	at := s.now().UTC().Truncate(time.Second)
	pk := &packet{id: p.id, size: p.size, seq: p.seq, storedAt: at, source: p.source, stage: StageStored,
		file: filepath.Base(bin), box: p.box}
	if err := s.writeRecordLocked(p.account, pk); err != nil {
		s.removeLocked(bin) // the record write is atomic: the old record, if any, is still the truth
		return time.Time{}, err
	}
	if a == nil {
		a = &acct{pkts: map[string]*packet{}}
		s.accts[p.account] = a
	}
	a.pkts[p.id] = pk
	if old != nil && old.file != "" {
		s.removeLocked(s.binPath(p.account, old))
	}
	return at, nil
}

// Read opens the sealed bytes of a stored packet for a fetch. A packet that is not held, or that was acknowledged
// (its bytes are deleted), is ErrNotFound.
func (s *Store) Read(account, id string) (*Blob, error) {
	s.mu.Lock()
	defer s.mu.Unlock()
	a := s.accts[account]
	if a == nil {
		return nil, ErrNotFound
	}
	p := a.pkts[id]
	if p == nil || p.stage != StageStored {
		return nil, ErrNotFound
	}
	f, err := os.Open(s.binPath(account, p))
	if errors.Is(err, os.ErrNotExist) {
		return nil, ErrNotFound
	}
	if err != nil {
		return nil, err
	}
	return &Blob{File: f, Size: p.size, Box: p.box}, nil
}

// List returns the stored packets of an account, oldest first, without the first `since` of them: the cursor of
// `ticket-list` is a count of the packets the receiver already skipped. The slice is never nil and is the caller's
// own; the boxes in it are shared (see Record).
func (s *Store) List(account string, since int64) []Record {
	s.mu.Lock()
	defer s.mu.Unlock()
	out := []Record{}
	a := s.accts[account]
	if a == nil {
		return out
	}
	stored := make([]*packet, 0, len(a.pkts))
	for _, p := range a.pkts {
		if p.stage == StageStored {
			stored = append(stored, p)
		}
	}
	sort.Slice(stored, func(i, j int) bool { return stored[i].seq < stored[j].seq })
	if since < 0 || since >= int64(len(stored)) {
		return out
	}
	for _, p := range stored[since:] {
		out = append(out, Record{PacketID: p.id, Size: p.size, StoredAt: formatTime(p.storedAt), SourceDeviceID: p.source, Box: p.box})
	}
	return out
}

// Unacknowledged is the number of stored packets of an account that no receiver acknowledged: the `count` of
// `ticket-arrived` (item GR).
func (s *Store) Unacknowledged(account string) int {
	s.mu.Lock()
	defer s.mu.Unlock()
	a := s.accts[account]
	if a == nil {
		return 0
	}
	n := 0
	for _, p := range a.pkts {
		if p.stage == StageStored {
			n++
		}
	}
	return n
}

// Ack is `ticket-ack` (items GK and GQ): the sealed bytes are deleted and the stage moves to `received`. It is
// idempotent - a packet that is received or answered already stays as it is - and ErrNotFound for a packet the store
// does not hold. A write that fails leaves the packet as it was.
func (s *Store) Ack(account, id string) error {
	s.mu.Lock()
	defer s.mu.Unlock()
	p := s.lookupLocked(account, id)
	if p == nil {
		return ErrNotFound
	}
	if p.stage != StageStored {
		return nil
	}
	prev := *p
	p.stage, p.receivedAt, p.file = StageReceived, s.now().UTC().Truncate(time.Second), ""
	if err := s.writeRecordLocked(account, p); err != nil {
		*p = prev
		return err
	}
	if prev.file != "" {
		s.removeLocked(filepath.Join(s.acctDir(account), prev.file))
	}
	return nil
}

// Result is `ticket-result` (item GK): the verdict box is kept, the stage becomes `answered`. A verdict for a packet
// that is still `stored` acknowledges it first (the bytes are deleted). A second verdict replaces the first.
// ErrNotFound for a packet the store does not hold. ErrCapacity, and nothing stored, for a verdict that would take
// the stored verdict bytes of the account (the other packets' verdicts and this one) above MaxVerdictBytesPerAccount.
// A write that fails leaves the packet as it was.
func (s *Store) Result(account, id string, verdict json.RawMessage) error {
	own, err := compact(verdict)
	if err != nil {
		return err
	}
	s.mu.Lock()
	defer s.mu.Unlock()
	p := s.lookupLocked(account, id)
	if p == nil {
		return ErrNotFound
	}
	var others int64 // the verdicts of the account's other packets; the one this call replaces does not count
	for pid, q := range s.accts[account].pkts {
		if pid != id {
			others += int64(len(q.verdict))
		}
	}
	if others+int64(len(own)) > s.opts.MaxVerdictBytes {
		return ErrCapacity
	}
	prev := *p
	now := s.now().UTC().Truncate(time.Second)
	if p.stage == StageStored {
		p.receivedAt, p.file = now, ""
	}
	p.stage, p.verdict, p.answeredAt = StageAnswered, own, now
	if err := s.writeRecordLocked(account, p); err != nil {
		*p = prev
		return err
	}
	if prev.stage == StageStored && prev.file != "" {
		s.removeLocked(filepath.Join(s.acctDir(account), prev.file))
	}
	return nil
}

func (s *Store) lookupLocked(account, id string) *packet {
	if a := s.accts[account]; a != nil {
		return a.pkts[id]
	}
	return nil
}

// States is the answer of `ticket-state` (item GR): one State per id the store holds, in the order of ids, an id
// that repeats answered once at its first place, an id the store does not hold absent. The slice is never nil.
func (s *Store) States(account string, ids []string) []State {
	s.mu.Lock()
	defer s.mu.Unlock()
	out := []State{}
	a := s.accts[account]
	if a == nil {
		return out
	}
	seen := make(map[string]bool, len(ids))
	for _, id := range ids {
		if seen[id] {
			continue
		}
		seen[id] = true
		p := a.pkts[id]
		if p == nil {
			continue
		}
		st := State{PacketID: p.id, Stage: p.stage}
		if p.stage == StageAnswered {
			st.Verdict = p.verdict
		}
		out = append(out, st)
	}
	return out
}

// PutProjects keeps the newest project-list box of an account (item GK) and returns its `storedAt`. A write that
// fails leaves the previous box in place.
func (s *Store) PutProjects(account string, box json.RawMessage) (time.Time, error) {
	own, err := compact(box)
	if err != nil {
		return time.Time{}, err
	}
	s.mu.Lock()
	defer s.mu.Unlock()
	at := s.now().UTC().Truncate(time.Second)
	data, err := json.MarshalIndent(projectsShape{StoreVersion: StoreVersion, Account: account, StoredAt: formatTime(at), Box: own}, "", "  ")
	if err != nil {
		return time.Time{}, err
	}
	if err := writeAtomic(filepath.Join(s.acctDir(account), projectsFile), data); err != nil {
		return time.Time{}, err
	}
	a := s.accts[account]
	if a == nil {
		a = &acct{pkts: map[string]*packet{}}
		s.accts[account] = a
	}
	a.projects, a.projectsAt = own, at
	return at, nil
}

// Projects is the newest project-list box of an account, and whether there is one.
func (s *Store) Projects(account string) (json.RawMessage, bool) {
	s.mu.Lock()
	defer s.mu.Unlock()
	a := s.accts[account]
	if a == nil || a.projects == nil {
		return nil, false
	}
	return a.projects, true
}

// Erase removes everything of an account - packets, bytes, records and the project box - with the account
// (item AU) or when it becomes a guest (item AO), and reports how many packets it removed. The records go first: a
// byte file that cannot be deleted now (open on Windows) is no record's, is deleted by the next Sweep and by Open.
// The memory is cleared in any case; the first failure to delete a record is returned.
func (s *Store) Erase(account string) (int, error) {
	s.mu.Lock()
	defer s.mu.Unlock()
	a := s.accts[account]
	if a == nil {
		return 0, nil
	}
	delete(s.accts, account)
	var first error
	for _, p := range a.pkts {
		if err := os.Remove(s.recordPath(account, p.id)); err != nil && !errors.Is(err, os.ErrNotExist) && first == nil {
			first = err
		}
	}
	if err := os.Remove(filepath.Join(s.acctDir(account), projectsFile)); err != nil && !errors.Is(err, os.ErrNotExist) && first == nil {
		first = err
	}
	for _, p := range a.pkts {
		if p.file != "" {
			s.removeLocked(s.binPath(account, p))
		}
	}
	// A put in flight is not touched here: its Commit would write into a folder this call just removed, so the
	// engine finishes a put only while it holds the accounts' use lock and has checked that the account is still a
	// member (see engine_tickets.go); otherwise it aborts.
	_ = os.Remove(s.acctDir(account)) // only if empty
	return len(a.pkts), first
}

// Sweep deletes what the retention ended (item GK: 604800 seconds after `storedAt`, packets of every stage, their
// records included) and retries the files that could not be deleted before. It returns the number of packets that
// expired. A record that cannot be deleted stays and is tried again by the next Sweep; the first such error is
// returned.
func (s *Store) Sweep() (int, error) {
	s.mu.Lock()
	defer s.mu.Unlock()
	for path := range s.leftovers {
		if err := os.Remove(path); err == nil || errors.Is(err, os.ErrNotExist) {
			delete(s.leftovers, path)
		}
	}
	cutoff := s.now().Add(-s.opts.Retention)
	expired := 0
	var first error
	for account, a := range s.accts {
		for id, p := range a.pkts {
			if p.storedAt.IsZero() || p.storedAt.After(cutoff) {
				continue
			}
			if err := os.Remove(s.recordPath(account, id)); err != nil && !errors.Is(err, os.ErrNotExist) {
				if first == nil {
					first = err
				}
				continue
			}
			if p.file != "" {
				s.removeLocked(s.binPath(account, p))
			}
			delete(a.pkts, id)
			expired++
		}
		if len(a.pkts) == 0 && a.projects == nil {
			delete(s.accts, account)
			_ = os.Remove(s.acctDir(account))
		}
	}
	return expired, first
}

// Metas is what the operator sees of an account's packets (item GL), oldest first. The slice is never nil.
func (s *Store) Metas(account string) []Meta {
	s.mu.Lock()
	defer s.mu.Unlock()
	out := []Meta{}
	a := s.accts[account]
	if a == nil {
		return out
	}
	list := make([]*packet, 0, len(a.pkts))
	for _, p := range a.pkts {
		list = append(list, p)
	}
	sort.Slice(list, func(i, j int) bool { return list[i].seq < list[j].seq })
	for _, p := range list {
		out = append(out, Meta{PacketID: p.id, Size: p.size, StoredAt: formatTime(p.storedAt), SourceDeviceID: p.source,
			Stage: p.stage, BoxBytes: len(p.box)})
	}
	return out
}

// Held is the number of stored (unacknowledged) packets and their sealed bytes, for every account together.
func (s *Store) Held() (packets int, bytes int64) {
	s.mu.Lock()
	defer s.mu.Unlock()
	for _, a := range s.accts {
		for _, p := range a.pkts {
			if p.stage == StageStored {
				packets++
				bytes += p.size
			}
		}
	}
	return packets, bytes
}

// Records is the number of records of every stage and every account together, for a log line (a count, never a
// list).
func (s *Store) Records() int {
	s.mu.Lock()
	defer s.mu.Unlock()
	n := 0
	for _, a := range s.accts {
		n += len(a.pkts)
	}
	return n
}

// Leftovers is the number of files waiting for a delete that failed before (open on Windows).
func (s *Store) Leftovers() int {
	s.mu.Lock()
	defer s.mu.Unlock()
	return len(s.leftovers)
}
