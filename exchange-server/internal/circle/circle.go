// Package circle implements the disk-backed opaque box queue store for the personal access circle
// (DEVICE-EXCHANGE 1.43 section 67 item IV, 7.9 / item DQ disk exception; FMSWIN-1285).
//
// Layout under the data directory:
//
//	circle/<sha256(account)[:32]>/<sha256(boxId)[:32]>.json
//
// Folder and file names are derived from hashes so paths and errors never reveal an account login or
// a boxId. Box bytes are stored opaquely without opening or inspecting inner members. This package
// imports only the Go standard library so both the engine and tests can depend on it without cycles.
package circle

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
	"strings"
	"sync"
	"time"
)

// Dir is the store's subdirectory inside the server data directory, created lazily on first Put.
const Dir = "circle"

// StoreVersion is the on-disk record format version.
const StoreVersion = 1

// Box kinds (DEVICE-EXCHANGE 1.43 item IV).
const (
	KindJoin   = "join"
	KindSecret = "secret"
)

// Retention lifetimes (DEVICE-EXCHANGE 1.43 item IV, section 7.3).
const (
	RetentionJoin   = 600 * time.Second
	RetentionSecret = 2592000 * time.Second // 30 days
)

// Working bounds and defaults (DEVICE-EXCHANGE 1.43 item IV, section 7.3).
const (
	DefaultBoxesPerAccount       = 32
	DefaultBytesPerAccount int64 = 4 << 20
	MaxBoxBytes                  = 98304 // 96 KiB wire box JSON ceiling
	MaxSecretRecipients          = 40
	DefaultTotalBytes      int64 = 256 << 20
)

// Store errors.
var (
	ErrLimitReached = errors.New("circle: account box limit exceeded")
	ErrCapacity     = errors.New("circle: server box store capacity exceeded")
	ErrDuplicate    = errors.New("circle: conflicting boxId already stored")
	ErrInvalid      = errors.New("circle: invalid box entry")
	ErrNewerStore   = errors.New("circle: store file was written by a newer server")
)

// Limits are the per-account caps checked on Put. A value <= 0 disables new puts with ErrLimitReached
// without trimming existing boxes.
type Limits struct {
	MaxBoxes        int
	MaxAccountBytes int64
}

// Options configure Open.
type Options struct {
	TotalBytes int64 // 0 or less uses DefaultTotalBytes
}

// PutInput describes one opaque box to store.
type PutInput struct {
	Account        string
	SourceDeviceID string
	BoxID          string
	Kind           string
	ContextRef     string
	Epoch          *uint32
	ToDeviceIDs    []string
	Box            json.RawMessage
}

// String never prints box contents or identifiers.
func (PutInput) String() string { return "circle.PutInput" }

// GoString never prints box contents or identifiers.
func (PutInput) GoString() string { return "circle.PutInput" }

// QueueRecord is one pending box returned by ListForRecipient.
type QueueRecord struct {
	BoxID          string
	Kind           string
	ContextRef     string
	Epoch          *uint32
	StoredAt       string
	SourceDeviceID string
	Box            json.RawMessage
}

// String never prints box contents or identifiers.
func (QueueRecord) String() string { return "circle.QueueRecord" }

// GoString never prints box contents or identifiers.
func (QueueRecord) GoString() string { return "circle.QueueRecord" }

// LogTag returns the first 8 lower-case hex characters of SHA-256(id) for log redaction
// (PERSONAL-ACCESS-CIRCLE-2026-12-26.md section 7.3).
func LogTag(id string) string {
	sum := sha256.Sum256([]byte(id))
	return hex.EncodeToString(sum[:4])
}

type entry struct {
	boxID      string
	source     string
	kind       string
	contextRef string
	epoch      *uint32
	storedAt   time.Time
	expiresAt  time.Time
	seq        int64
	pendingTo  []string
	box        []byte
}

type recordFile struct {
	StoreVersion   int      `json:"storeVersion"`
	Account        string   `json:"account"`
	BoxID          string   `json:"boxId"`
	SourceDeviceID string   `json:"sourceDeviceId"`
	Kind           string   `json:"kind"`
	ContextRef     string   `json:"contextRef"`
	Epoch          *uint32  `json:"epoch,omitempty"`
	StoredAt       string   `json:"storedAt"`
	ExpiresAt      string   `json:"expiresAt"`
	Seq            int64    `json:"seq"`
	PendingTo      []string `json:"pendingTo"`
	Box            []byte   `json:"box"`
}

type acct struct {
	items map[string]*entry
}

// Store holds pending opaque circle boxes per account on disk. Safe for concurrent use.
type Store struct {
	dir  string
	now  func() time.Time
	opts Options

	mu    sync.Mutex
	accts map[string]*acct
	seq   int64
}

func hashName(s string) string {
	sum := sha256.Sum256([]byte(s))
	return hex.EncodeToString(sum[:16])
}

func formatTime(t time.Time) string { return t.UTC().Format(time.RFC3339) }

func parseTime(s string) (time.Time, error) {
	return time.Parse(time.RFC3339, s)
}

func compactBox(raw []byte) ([]byte, error) {
	trimmed := bytes.TrimSpace(raw)
	if len(trimmed) == 0 || trimmed[0] != '{' || !json.Valid(trimmed) {
		return nil, ErrInvalid
	}
	var buf bytes.Buffer
	if err := json.Compact(&buf, trimmed); err != nil {
		return nil, ErrInvalid
	}
	return buf.Bytes(), nil
}

func retentionForKind(kind string) (time.Duration, bool) {
	switch kind {
	case KindJoin:
		return RetentionJoin, true
	case KindSecret:
		return RetentionSecret, true
	default:
		return 0, false
	}
}

func cloneEpoch(e *uint32) *uint32 {
	if e == nil {
		return nil
	}
	v := *e
	return &v
}

// Open loads existing circle box records from `<dir>/circle`. A missing folder is an empty store.
func Open(dir string, now func() time.Time, opts Options) (*Store, error) {
	if now == nil {
		now = time.Now
	}
	if opts.TotalBytes <= 0 {
		opts.TotalBytes = DefaultTotalBytes
	}
	s := &Store{
		dir:   dir,
		now:   now,
		opts:  opts,
		accts: map[string]*acct{},
	}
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
			return nil, errors.New("circle: record sits in folder of another account")
		}
		if a == nil {
			account = name
			if _, dup := s.accts[account]; dup {
				return nil, errors.New("circle: account loaded twice")
			}
			a = &acct{items: map[string]*entry{}}
			s.accts[account] = a
		}
		return a, nil
	}
	for _, e := range ents {
		name := e.Name()
		if e.IsDir() {
			continue
		}
		if strings.HasSuffix(name, ".tmp") {
			_ = os.Remove(filepath.Join(path, name))
			continue
		}
		if !strings.HasSuffix(name, ".json") {
			continue
		}
		full := filepath.Join(path, name)
		data, err := os.ReadFile(full)
		if err != nil {
			return err
		}
		var rf recordFile
		if err := json.Unmarshal(data, &rf); err != nil {
			return errors.New("circle: record file is not valid JSON")
		}
		if rf.StoreVersion > StoreVersion {
			return ErrNewerStore
		}
		if rf.StoreVersion != StoreVersion {
			return fmt.Errorf("circle: unexpected storeVersion %d", rf.StoreVersion)
		}
		if name != hashName(rf.BoxID)+".json" {
			return errors.New("circle: record filename does not match box hash")
		}
		if _, ok := retentionForKind(rf.Kind); !ok {
			return errors.New("circle: record holds unknown kind")
		}
		storedAt, err1 := parseTime(rf.StoredAt)
		expiresAt, err2 := parseTime(rf.ExpiresAt)
		if err1 != nil || err2 != nil {
			return errors.New("circle: record holds invalid timestamp")
		}
		if len(rf.PendingTo) == 0 {
			_ = os.Remove(full)
			continue
		}
		ac, err := use(rf.Account)
		if err != nil {
			return err
		}
		en := &entry{
			boxID:      rf.BoxID,
			source:     rf.SourceDeviceID,
			kind:       rf.Kind,
			contextRef: rf.ContextRef,
			epoch:      cloneEpoch(rf.Epoch),
			storedAt:   storedAt,
			expiresAt:  expiresAt,
			seq:        rf.Seq,
			pendingTo:  append([]string(nil), rf.PendingTo...),
			box:        append([]byte(nil), rf.Box...),
		}
		if en.seq > s.seq {
			s.seq = en.seq
		}
		ac.items[en.boxID] = en
	}
	if a != nil && len(a.items) == 0 {
		delete(s.accts, account)
	}
	return nil
}

func (s *Store) acctDir(account string) string {
	return filepath.Join(s.dir, Dir, hashName(account))
}

func (s *Store) recordPath(account, boxID string) string {
	return filepath.Join(s.acctDir(account), hashName(boxID)+".json")
}

func writeAtomic(path string, data []byte) error {
	if err := os.MkdirAll(filepath.Dir(path), 0o700); err != nil {
		return err
	}
	tmp := path + ".tmp"
	if err := os.WriteFile(tmp, data, 0o600); err != nil {
		_ = os.Remove(tmp)
		return err
	}
	if err := os.Rename(tmp, path); err != nil {
		_ = os.Remove(tmp)
		return err
	}
	return nil
}

func (s *Store) writeEntryLocked(account string, en *entry) error {
	rf := recordFile{
		StoreVersion:   StoreVersion,
		Account:        account,
		BoxID:          en.boxID,
		SourceDeviceID: en.source,
		Kind:           en.kind,
		ContextRef:     en.contextRef,
		Epoch:          cloneEpoch(en.epoch),
		StoredAt:       formatTime(en.storedAt),
		ExpiresAt:      formatTime(en.expiresAt),
		Seq:            en.seq,
		PendingTo:      en.pendingTo,
		Box:            en.box,
	}
	data, err := json.MarshalIndent(rf, "", "  ")
	if err != nil {
		return err
	}
	return writeAtomic(s.recordPath(account, en.boxID), data)
}

func (s *Store) reapAccountLocked(account string, now time.Time) int {
	a := s.accts[account]
	if a == nil {
		return 0
	}
	removed := 0
	for id, en := range a.items {
		if !en.expiresAt.After(now) {
			if err := os.Remove(s.recordPath(account, id)); err != nil && !errors.Is(err, os.ErrNotExist) {
				continue
			}
			delete(a.items, id)
			removed++
		}
	}
	if len(a.items) == 0 {
		delete(s.accts, account)
		_ = os.Remove(s.acctDir(account))
	}
	return removed
}

func validatePutInput(in PutInput) ([]byte, time.Duration, error) {
	if in.Account == "" || in.SourceDeviceID == "" || in.BoxID == "" || in.ContextRef == "" {
		return nil, 0, ErrInvalid
	}
	ret, ok := retentionForKind(in.Kind)
	if !ok {
		return nil, 0, ErrInvalid
	}
	switch in.Kind {
	case KindJoin:
		if in.Epoch != nil || len(in.ToDeviceIDs) != 1 {
			return nil, 0, ErrInvalid
		}
	case KindSecret:
		if in.Epoch == nil || *in.Epoch == 0 || len(in.ToDeviceIDs) < 1 || len(in.ToDeviceIDs) > MaxSecretRecipients {
			return nil, 0, ErrInvalid
		}
	}
	seen := make(map[string]struct{}, len(in.ToDeviceIDs))
	for _, id := range in.ToDeviceIDs {
		if id == "" {
			return nil, 0, ErrInvalid
		}
		if _, dup := seen[id]; dup {
			return nil, 0, ErrInvalid
		}
		seen[id] = struct{}{}
	}
	box, err := compactBox(in.Box)
	if err != nil {
		return nil, 0, err
	}
	return box, ret, nil
}

// CheckLimits validates input shape and checks storage limits without mutating state or checking
// ErrDuplicate, so rendezvous handlers can enforce target existence/capability before duplicate.
func (s *Store) CheckLimits(in PutInput, lim Limits) error {
	box, _, err := validatePutInput(in)
	if err != nil {
		return err
	}
	if len(box) > MaxBoxBytes {
		return ErrLimitReached
	}

	s.mu.Lock()
	defer s.mu.Unlock()
	now := s.now().UTC().Truncate(time.Second)
	s.reapAccountLocked(in.Account, now)

	if lim.MaxBoxes <= 0 || lim.MaxAccountBytes <= 0 {
		return ErrLimitReached
	}
	if a := s.accts[in.Account]; a != nil {
		if existing := a.items[in.BoxID]; existing != nil && existing.source == in.SourceDeviceID && existing.kind == in.Kind {
			return nil
		}
	}

	var acctBoxes int
	var acctBytes, totalBytes int64
	for name, a := range s.accts {
		for _, en := range a.items {
			sz := int64(len(en.box))
			totalBytes += sz
			if name == in.Account {
				acctBoxes++
				acctBytes += sz
			}
		}
	}
	if acctBoxes >= lim.MaxBoxes || acctBytes+int64(len(box)) > lim.MaxAccountBytes {
		return ErrLimitReached
	}
	if totalBytes+int64(len(box)) > s.opts.TotalBytes {
		return ErrCapacity
	}
	return nil
}

// Put stores one opaque box for its target recipients. An identical retry matching
// (boxId, sourceDeviceId, kind) returns the existing storedAt without double-counting.
// A conflicting (boxId, sourceDeviceId, kind) returns ErrDuplicate.
func (s *Store) Put(in PutInput, lim Limits) (time.Time, error) {
	box, ret, err := validatePutInput(in)
	if err != nil {
		return time.Time{}, err
	}
	if len(box) > MaxBoxBytes {
		return time.Time{}, ErrLimitReached
	}

	s.mu.Lock()
	defer s.mu.Unlock()
	now := s.now().UTC().Truncate(time.Second)
	s.reapAccountLocked(in.Account, now)

	if lim.MaxBoxes <= 0 || lim.MaxAccountBytes <= 0 {
		return time.Time{}, ErrLimitReached
	}

	if a := s.accts[in.Account]; a != nil {
		if existing := a.items[in.BoxID]; existing != nil && existing.source == in.SourceDeviceID && existing.kind == in.Kind {
			return existing.storedAt, nil
		}
	}

	var acctBoxes int
	var acctBytes, totalBytes int64
	for name, a := range s.accts {
		for _, en := range a.items {
			sz := int64(len(en.box))
			totalBytes += sz
			if name == in.Account {
				acctBoxes++
				acctBytes += sz
			}
		}
	}
	if acctBoxes >= lim.MaxBoxes || acctBytes+int64(len(box)) > lim.MaxAccountBytes {
		return time.Time{}, ErrLimitReached
	}
	if totalBytes+int64(len(box)) > s.opts.TotalBytes {
		return time.Time{}, ErrCapacity
	}

	if a := s.accts[in.Account]; a != nil {
		if existing := a.items[in.BoxID]; existing != nil {
			return time.Time{}, ErrDuplicate
		}
	}

	s.seq++
	en := &entry{
		boxID:      in.BoxID,
		source:     in.SourceDeviceID,
		kind:       in.Kind,
		contextRef: in.ContextRef,
		epoch:      cloneEpoch(in.Epoch),
		storedAt:   now,
		expiresAt:  now.Add(ret),
		seq:        s.seq,
		pendingTo:  append([]string(nil), in.ToDeviceIDs...),
		box:        box,
	}
	if err := s.writeEntryLocked(in.Account, en); err != nil {
		return time.Time{}, err
	}
	a := s.accts[in.Account]
	if a == nil {
		a = &acct{items: map[string]*entry{}}
		s.accts[in.Account] = a
	}
	a.items[en.boxID] = en
	return now, nil
}

// ListForRecipient returns non-expired pending boxes for deviceID, oldest first, from 0-based offset since.
func (s *Store) ListForRecipient(account, deviceID string, since int64) []QueueRecord {
	s.mu.Lock()
	defer s.mu.Unlock()
	now := s.now().UTC()
	s.reapAccountLocked(account, now)
	out := []QueueRecord{}
	a := s.accts[account]
	if a == nil || since < 0 {
		return out
	}
	var matching []*entry
	for _, en := range a.items {
		if containsString(en.pendingTo, deviceID) {
			matching = append(matching, en)
		}
	}
	sort.Slice(matching, func(i, j int) bool { return matching[i].seq < matching[j].seq })
	if since >= int64(len(matching)) {
		return out
	}
	for _, en := range matching[since:] {
		out = append(out, QueueRecord{
			BoxID:          en.boxID,
			Kind:           en.kind,
			ContextRef:     en.contextRef,
			Epoch:          cloneEpoch(en.epoch),
			StoredAt:       formatTime(en.storedAt),
			SourceDeviceID: en.source,
			Box:            append(json.RawMessage(nil), en.box...),
		})
	}
	return out
}

// PendingCount returns the number of non-expired pending boxes for deviceID.
func (s *Store) PendingCount(account, deviceID string) int {
	s.mu.Lock()
	defer s.mu.Unlock()
	s.reapAccountLocked(account, s.now().UTC())
	a := s.accts[account]
	if a == nil {
		return 0
	}
	n := 0
	for _, en := range a.items {
		if containsString(en.pendingTo, deviceID) {
			n++
		}
	}
	return n
}

// Ack atomically removes deviceID from boxID's pending recipients and erases the box once all
// recipients have acknowledged. It is idempotent if already acknowledged or absent.
func (s *Store) Ack(account, deviceID, boxID string) (erased bool, err error) {
	s.mu.Lock()
	defer s.mu.Unlock()
	s.reapAccountLocked(account, s.now().UTC())
	a := s.accts[account]
	if a == nil {
		return false, nil
	}
	en := a.items[boxID]
	if en == nil {
		return false, nil
	}
	idx := -1
	for i, id := range en.pendingTo {
		if id == deviceID {
			idx = i
			break
		}
	}
	if idx < 0 {
		return false, nil
	}
	next := make([]string, 0, len(en.pendingTo)-1)
	next = append(next, en.pendingTo[:idx]...)
	next = append(next, en.pendingTo[idx+1:]...)
	if len(next) == 0 {
		if err := os.Remove(s.recordPath(account, boxID)); err != nil && !errors.Is(err, os.ErrNotExist) {
			return false, err
		}
		delete(a.items, boxID)
		if len(a.items) == 0 {
			delete(s.accts, account)
			_ = os.Remove(s.acctDir(account))
		}
		return true, nil
	}
	prev := en.pendingTo
	en.pendingTo = next
	if err := s.writeEntryLocked(account, en); err != nil {
		en.pendingTo = prev
		return false, err
	}
	return false, nil
}

// Erase removes every stored circle box for account on disk and in memory (items AU and AO).
func (s *Store) Erase(account string) (int, error) {
	s.mu.Lock()
	defer s.mu.Unlock()
	a := s.accts[account]
	if a == nil {
		return 0, nil
	}
	count := len(a.items)
	var first error
	for id := range a.items {
		if err := os.Remove(s.recordPath(account, id)); err != nil && !errors.Is(err, os.ErrNotExist) && first == nil {
			first = err
		}
	}
	delete(s.accts, account)
	_ = os.Remove(s.acctDir(account))
	return count, first
}

// Sweep removes all expired boxes across all accounts and deletes empty account directories.
func (s *Store) Sweep() (int, error) {
	s.mu.Lock()
	defer s.mu.Unlock()
	now := s.now().UTC()
	var accounts []string
	for name := range s.accts {
		accounts = append(accounts, name)
	}
	removed := 0
	for _, name := range accounts {
		removed += s.reapAccountLocked(name, now)
	}
	return removed, nil
}

// Usage returns the non-expired pending box count and sealed box bytes held for account.
func (s *Store) Usage(account string) (boxes int, bytes int64) {
	s.mu.Lock()
	defer s.mu.Unlock()
	s.reapAccountLocked(account, s.now().UTC())
	a := s.accts[account]
	if a == nil {
		return 0, 0
	}
	for _, en := range a.items {
		boxes++
		bytes += int64(len(en.box))
	}
	return boxes, bytes
}

// Held returns the total pending box count and sealed box bytes across all accounts.
func (s *Store) Held() (boxes int, bytes int64) {
	s.mu.Lock()
	defer s.mu.Unlock()
	now := s.now().UTC()
	var accounts []string
	for name := range s.accts {
		accounts = append(accounts, name)
	}
	for _, name := range accounts {
		s.reapAccountLocked(name, now)
	}
	for _, a := range s.accts {
		for _, en := range a.items {
			boxes++
			bytes += int64(len(en.box))
		}
	}
	return boxes, bytes
}

func containsString(list []string, target string) bool {
	for _, s := range list {
		if s == target {
			return true
		}
	}
	return false
}
