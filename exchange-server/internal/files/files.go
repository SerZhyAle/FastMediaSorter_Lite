// Package files keeps the sealed file transfers of DEVICE-EXCHANGE 1.36 (items HT to HZ, FMSWIN-0801):
// per account, transfers waiting on the server for a named target device with `file-inbox`. A transfer keeps
// its sealed bytes on disk while `stored`, its opaque box, and a small stage record (`stored`, `delivered`,
// `cancelled`). The server never opens a box or a sealed segment (item DQ). The package imports no other
// package of the server, so the wire layer and the engine can both use it without a cycle.
//
// Layout (item HW), under the data directory:
//
//	files/<sha256(account)[:32]>/<sha256(transferId)[:32]>.json       the stage record, with the box
//	files/<sha256(account)[:32]>/<sha256(transferId)[:32]>-<seq>.bin  the sealed bytes of a `stored` transfer
//
// Nothing here logs or prints a box, a segment, or a transferId.
package files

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

// Dir is the store's folder inside the data directory, created lazily on first accepted put.
const Dir = "files"

// StoreVersion is the shape of a record file on disk.
const StoreVersion = 1

// DefaultRetention is seven days after `storedAt` (item HT).
const DefaultRetention = 604800 * time.Second

// DefaultTotalBytes caps total stored sealed bytes across every account (`capacity`).
const DefaultTotalBytes int64 = 8 << 30

// MaxRecordsPerAccount bounds stored + terminal records per account under DEVICE-EXCHANGE 1.4.
const MaxRecordsPerAccount = 1024

// Stages of a file transfer (items HT, HU, HV).
const (
	StageStored    = "stored"
	StageDelivered = "delivered"
	StageCancelled = "cancelled"
)

var (
	ErrLimitReached = errors.New("files: a limit of the account would be exceeded")
	ErrCapacity     = errors.New("files: the server cannot hold another transfer now")
	ErrDuplicate    = errors.New("files: the transfer id cannot be reused")
	ErrNotFound     = errors.New("files: no such transfer")
	ErrNotPermitted = errors.New("files: not the sending device")
	ErrUnavailable  = errors.New("files: transfer already in conflicting terminal stage")
	ErrShort        = errors.New("files: the stream did not carry the declared size")
	ErrClosed       = errors.New("files: the put is finished")
)

// Limits are the three limits of item HT checked on `file-put`. Any limit <= 0 refuses new sends.
type Limits struct {
	MaxBytes        int64 // `fileBytes`
	MaxTransfers    int   // `filesPerAccount`
	MaxAccountBytes int64 // `fileBytesPerAccount`
}

// Options are the server-wide settings of the store.
type Options struct {
	Retention  time.Duration
	TotalBytes int64
	MaxRecords int
}

// QueueRecord is one `stored` incoming transfer listed by `file-list` (item HV).
type QueueRecord struct {
	TransferID     string
	Size           int64
	StoredAt       string
	SourceDeviceID string
	Box            json.RawMessage
}

// OutgoingRecord is one outgoing transfer listed by `file-outgoing` (item HV).
type OutgoingRecord struct {
	TransferID     string
	TargetDeviceID string
	Size           int64
	StoredAt       string
	Stage          string
	Box            json.RawMessage
}

// StateRecord is one item reported by `file-state` (item HV).
type StateRecord struct {
	TransferID string
	Stage      string
	At         string
}

// Meta is operator-visible metadata (item HW): never the box, file names, digests, MIME types, or file bytes.
type Meta struct {
	TransferID     string
	Size           int64
	StoredAt       string
	SourceDeviceID string
	TargetDeviceID string
	Stage          string
	At             string
	BoxBytes       int
}

// Blob is a `stored` transfer opened for `file-get`.
type Blob struct {
	File *os.File
	Size int64
	Box  json.RawMessage
}

func (b *Blob) Close() error { return b.File.Close() }

type transfer struct {
	id       string
	source   string
	target   string
	size     int64
	seq      int64
	storedAt time.Time
	at       time.Time
	stage    string
	file     string
	box      []byte
}

type recordFile struct {
	StoreVersion   int    `json:"storeVersion"`
	Account        string `json:"account"`
	TransferID     string `json:"transferId"`
	Stage          string `json:"stage"`
	Size           int64  `json:"size"`
	Seq            int64  `json:"seq"`
	StoredAt       string `json:"storedAt"`
	At             string `json:"at"`
	SourceDeviceID string `json:"sourceDeviceId"`
	TargetDeviceID string `json:"targetDeviceId"`
	File           string `json:"file,omitempty"`
	Box            []byte `json:"box"`
}

type acct struct {
	items map[string]*transfer
}

// Store holds sealed file transfers for every account. Safe for concurrent use.
type Store struct {
	dir  string
	now  func() time.Time
	opts Options

	mu        sync.Mutex
	accts     map[string]*acct
	seq       int64
	inflight  map[*Pending]struct{}
	leftovers map[string]struct{}
}

func hashName(s string) string {
	sum := sha256.Sum256([]byte(s))
	return hex.EncodeToString(sum[:16])
}

func compact(raw []byte) ([]byte, error) {
	var buf bytes.Buffer
	if err := json.Compact(&buf, raw); err != nil {
		return nil, fmt.Errorf("files: a box is not valid JSON: %w", err)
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

// Open loads any existing file-transfer records under `<dir>/files`. Missing directory means empty store.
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
	s := &Store{
		dir: dir, now: now, opts: opts,
		accts: map[string]*acct{}, inflight: map[*Pending]struct{}{}, leftovers: map[string]struct{}{},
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
			return nil, errors.New("files: a record sits in the folder of another account")
		}
		if a == nil {
			account = name
			if _, dup := s.accts[account]; dup {
				return nil, errors.New("files: an account is held twice")
			}
			a = &acct{items: map[string]*transfer{}}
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
		var rf recordFile
		if err := json.Unmarshal(data, &rf); err != nil {
			return fmt.Errorf("files: a record file is not valid JSON: %w", err)
		}
		if rf.StoreVersion != StoreVersion {
			return fmt.Errorf("files: a record file has storeVersion %d, this server reads %d", rf.StoreVersion, StoreVersion)
		}
		if name != hashName(rf.TransferID)+".json" {
			return errors.New("files: a record file does not carry the name of its transfer")
		}
		switch rf.Stage {
		case StageStored, StageDelivered, StageCancelled:
		default:
			return errors.New("files: a record file holds an unknown stage")
		}
		ac, err := use(rf.Account)
		if err != nil {
			return err
		}
		storedAt := parseTime(rf.StoredAt)
		at := parseTime(rf.At)
		if at.IsZero() {
			at = storedAt
		}
		tr := &transfer{
			id: rf.TransferID, source: rf.SourceDeviceID, target: rf.TargetDeviceID,
			size: rf.Size, seq: rf.Seq, storedAt: storedAt, at: at,
			stage: rf.Stage, file: rf.File, box: rf.Box,
		}
		if tr.stage == StageStored {
			fi, serr := os.Stat(filepath.Join(path, tr.file))
			if tr.file == "" || serr != nil || !fi.Mode().IsRegular() || fi.Size() != tr.size {
				_ = os.Remove(full)
				continue
			}
			keep[tr.file] = true
		}
		if tr.seq > s.seq {
			s.seq = tr.seq
		}
		ac.items[tr.id] = tr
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
	if a != nil && len(a.items) == 0 {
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

func (s *Store) binPath(account string, tr *transfer) string {
	return filepath.Join(s.acctDir(account), tr.file)
}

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

func (s *Store) writeRecordLocked(account string, tr *transfer) error {
	rf := recordFile{
		StoreVersion:   StoreVersion,
		Account:        account,
		TransferID:     tr.id,
		Stage:          tr.stage,
		Size:           tr.size,
		Seq:            tr.seq,
		StoredAt:       formatTime(tr.storedAt),
		At:             formatTime(tr.at),
		SourceDeviceID: tr.source,
		TargetDeviceID: tr.target,
		File:           tr.file,
		Box:            tr.box,
	}
	data, err := json.MarshalIndent(rf, "", "  ")
	if err != nil {
		return err
	}
	return writeAtomic(s.recordPath(account, tr.id), data)
}

func (s *Store) removeLocked(path string) {
	if err := os.Remove(path); err != nil && !errors.Is(err, os.ErrNotExist) {
		s.leftovers[path] = struct{}{}
	}
}

// isRetryLocked reports whether existing stored transfer is replaceable by (source, target).
func isRetryReplace(old *transfer, source, target string) bool {
	return old != nil && old.stage == StageStored && old.source == source && old.target == target
}

func (s *Store) limitsLocked(account, source, target, id string, size int64, lim Limits) error {
	if lim.MaxBytes <= 0 || lim.MaxTransfers <= 0 || lim.MaxAccountBytes <= 0 {
		return ErrLimitReached
	}
	if size > lim.MaxBytes {
		return ErrLimitReached
	}
	var count int
	var acctBytes, total int64
	held := map[string]struct{}{}
	for name, a := range s.accts {
		for tid, tr := range a.items {
			replacing := name == account && tid == id && isRetryReplace(tr, source, target)
			if name == account && !replacing {
				held[tid] = struct{}{}
			}
			if tr.stage != StageStored || replacing {
				continue
			}
			total += tr.size
			if name == account {
				count++
				acctBytes += tr.size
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
	if count >= lim.MaxTransfers || acctBytes+size > lim.MaxAccountBytes {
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

// Check runs item HV's limit check without modifying state.
func (s *Store) Check(account, sourceDeviceID, targetDeviceID, id string, size int64, lim Limits) error {
	s.mu.Lock()
	defer s.mu.Unlock()
	return s.limitsLocked(account, sourceDeviceID, targetDeviceID, id, size, lim)
}

// Pending is a `file-put` stream in flight.
type Pending struct {
	s       *Store
	account string
	id      string
	source  string
	target  string
	size    int64
	box     []byte
	seq     int64
	part    string
	f       *os.File
	written int64
	done    bool
	flushed bool
	flushEr error
}

// Begin validates limits and duplicate rules in item HV's order and reserves `.part`.
func (s *Store) Begin(account, sourceDeviceID, targetDeviceID, id string, size int64, box json.RawMessage, lim Limits) (*Pending, error) {
	if size < 1 {
		return nil, errors.New("files: the size of a transfer is at least 1")
	}
	own, err := compact(box)
	if err != nil {
		return nil, err
	}
	s.mu.Lock()
	defer s.mu.Unlock()
	if err := s.limitsLocked(account, sourceDeviceID, targetDeviceID, id, size, lim); err != nil {
		return nil, err
	}
	if a := s.accts[account]; a != nil {
		if tr := a.items[id]; tr != nil && !isRetryReplace(tr, sourceDeviceID, targetDeviceID) {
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
	p := &Pending{
		s: s, account: account, id: id, source: sourceDeviceID, target: targetDeviceID,
		size: size, box: own, seq: s.seq, part: part, f: f,
	}
	s.inflight[p] = struct{}{}
	return p, nil
}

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

func (p *Pending) Written() int64 { return p.written }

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

func (p *Pending) Commit() (time.Time, error) {
	s := p.s
	if p.done {
		return time.Time{}, ErrClosed
	}
	if p.written != p.size {
		p.Abort()
		return time.Time{}, ErrShort
	}
	flushErr := p.Flush()

	s.mu.Lock()
	defer s.mu.Unlock()
	p.done = true
	delete(s.inflight, p)
	if flushErr != nil {
		s.removeLocked(p.part)
		return time.Time{}, flushErr
	}
	a := s.accts[p.account]
	var old *transfer
	if a != nil {
		old = a.items[p.id]
	}
	if old != nil && !isRetryReplace(old, p.source, p.target) {
		s.removeLocked(p.part)
		return time.Time{}, ErrDuplicate
	}
	bin := strings.TrimSuffix(p.part, ".part") + ".bin"
	if err := os.Rename(p.part, bin); err != nil {
		s.removeLocked(p.part)
		return time.Time{}, err
	}
	at := s.now().UTC().Truncate(time.Second)
	tr := &transfer{
		id: p.id, source: p.source, target: p.target, size: p.size, seq: p.seq,
		storedAt: at, at: at, stage: StageStored, file: filepath.Base(bin), box: p.box,
	}
	if err := s.writeRecordLocked(p.account, tr); err != nil {
		s.removeLocked(bin)
		return time.Time{}, err
	}
	if a == nil {
		a = &acct{items: map[string]*transfer{}}
		s.accts[p.account] = a
	}
	a.items[p.id] = tr
	if old != nil && old.file != "" {
		s.removeLocked(s.binPath(p.account, old))
	}
	return at, nil
}

// Read opens the sealed bytes of a `stored` transfer addressed to targetDeviceID.
func (s *Store) Read(account, targetDeviceID, id string) (*Blob, error) {
	s.mu.Lock()
	defer s.mu.Unlock()
	a := s.accts[account]
	if a == nil {
		return nil, ErrNotFound
	}
	tr := a.items[id]
	if tr == nil || tr.stage != StageStored || tr.target != targetDeviceID {
		return nil, ErrNotFound
	}
	f, err := os.Open(s.binPath(account, tr))
	if errors.Is(err, os.ErrNotExist) {
		return nil, ErrNotFound
	}
	if err != nil {
		return nil, err
	}
	return &Blob{File: f, Size: tr.size, Box: tr.box}, nil
}

// ListForTarget returns `stored` incoming transfers for targetDeviceID, oldest first, skipping `since`.
func (s *Store) ListForTarget(account, targetDeviceID string, since int64) []QueueRecord {
	s.mu.Lock()
	defer s.mu.Unlock()
	out := []QueueRecord{}
	a := s.accts[account]
	if a == nil {
		return out
	}
	stored := make([]*transfer, 0, len(a.items))
	for _, tr := range a.items {
		if tr.stage == StageStored && tr.target == targetDeviceID {
			stored = append(stored, tr)
		}
	}
	sort.Slice(stored, func(i, j int) bool { return stored[i].seq < stored[j].seq })
	if since < 0 || since >= int64(len(stored)) {
		return out
	}
	for _, tr := range stored[since:] {
		out = append(out, QueueRecord{
			TransferID:     tr.id,
			Size:           tr.size,
			StoredAt:       formatTime(tr.storedAt),
			SourceDeviceID: tr.source,
			Box:            tr.box,
		})
	}
	return out
}

// ListOutgoing returns retained outgoing transfers sent by sourceDeviceID, oldest first, skipping `since`.
func (s *Store) ListOutgoing(account, sourceDeviceID string, since int64) []OutgoingRecord {
	s.mu.Lock()
	defer s.mu.Unlock()
	out := []OutgoingRecord{}
	a := s.accts[account]
	if a == nil {
		return out
	}
	list := make([]*transfer, 0, len(a.items))
	for _, tr := range a.items {
		if tr.source == sourceDeviceID {
			list = append(list, tr)
		}
	}
	sort.Slice(list, func(i, j int) bool { return list[i].seq < list[j].seq })
	if since < 0 || since >= int64(len(list)) {
		return out
	}
	for _, tr := range list[since:] {
		out = append(out, OutgoingRecord{
			TransferID:     tr.id,
			TargetDeviceID: tr.target,
			Size:           tr.size,
			StoredAt:       formatTime(tr.storedAt),
			Stage:          tr.stage,
			Box:            tr.box,
		})
	}
	return out
}

// UnacknowledgedForTarget counts `stored` transfers addressed to targetDeviceID (`file-arrived`).
func (s *Store) UnacknowledgedForTarget(account, targetDeviceID string) int {
	s.mu.Lock()
	defer s.mu.Unlock()
	a := s.accts[account]
	if a == nil {
		return 0
	}
	n := 0
	for _, tr := range a.items {
		if tr.stage == StageStored && tr.target == targetDeviceID {
			n++
		}
	}
	return n
}

// Ack handles `file-ack` for targetDeviceID: deletes sealed bytes, moves stage to `delivered`.
func (s *Store) Ack(account, targetDeviceID, id string) (sourceDeviceID string, storedAt, at time.Time, transitioned bool, err error) {
	s.mu.Lock()
	defer s.mu.Unlock()
	tr := s.lookupLocked(account, id)
	if tr == nil || tr.target != targetDeviceID {
		return "", time.Time{}, time.Time{}, false, ErrNotFound
	}
	switch tr.stage {
	case StageCancelled:
		return "", time.Time{}, time.Time{}, false, ErrUnavailable
	case StageDelivered:
		return tr.source, tr.at, tr.at, false, nil
	}
	now := s.now().UTC().Truncate(time.Second)
	prev := *tr
	tr.stage, tr.at, tr.file = StageDelivered, now, ""
	if err := s.writeRecordLocked(account, tr); err != nil {
		*tr = prev
		return "", time.Time{}, time.Time{}, false, err
	}
	if prev.file != "" {
		s.removeLocked(filepath.Join(s.acctDir(account), prev.file))
	}
	return tr.source, now, now, true, nil
}

// Cancel handles `file-cancel` for sourceDeviceID: deletes sealed bytes, moves stage to `cancelled`.
func (s *Store) Cancel(account, sourceDeviceID, id string) (storedAt, at time.Time, transitioned bool, err error) {
	s.mu.Lock()
	defer s.mu.Unlock()
	tr := s.lookupLocked(account, id)
	if tr == nil {
		return time.Time{}, time.Time{}, false, ErrNotFound
	}
	if tr.source != sourceDeviceID {
		return time.Time{}, time.Time{}, false, ErrNotPermitted
	}
	switch tr.stage {
	case StageDelivered:
		return time.Time{}, time.Time{}, false, ErrUnavailable
	case StageCancelled:
		return tr.at, tr.at, false, nil
	}
	now := s.now().UTC().Truncate(time.Second)
	prev := *tr
	tr.stage, tr.at, tr.file = StageCancelled, now, ""
	if err := s.writeRecordLocked(account, tr); err != nil {
		*tr = prev
		return time.Time{}, time.Time{}, false, err
	}
	if prev.file != "" {
		s.removeLocked(filepath.Join(s.acctDir(account), prev.file))
	}
	return now, now, true, nil
}

func (s *Store) lookupLocked(account, id string) *transfer {
	if a := s.accts[account]; a != nil {
		return a.items[id]
	}
	return nil
}

// States returns `file-states` records in the order of ids, deduplicated and scoped to sourceDeviceID.
func (s *Store) States(account, sourceDeviceID string, ids []string) []StateRecord {
	s.mu.Lock()
	defer s.mu.Unlock()
	out := []StateRecord{}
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
		tr := a.items[id]
		if tr == nil || tr.source != sourceDeviceID {
			continue
		}
		out = append(out, StateRecord{
			TransferID: tr.id,
			Stage:      tr.stage,
			At:         formatTime(tr.at),
		})
	}
	return out
}

// Erase removes all stored transfers, bytes, and stage records of an account (items AU, AO).
func (s *Store) Erase(account string) (int, error) {
	s.mu.Lock()
	defer s.mu.Unlock()
	a := s.accts[account]
	if a == nil {
		return 0, nil
	}
	delete(s.accts, account)
	var first error
	for _, tr := range a.items {
		if err := os.Remove(s.recordPath(account, tr.id)); err != nil && !errors.Is(err, os.ErrNotExist) && first == nil {
			first = err
		}
	}
	for _, tr := range a.items {
		if tr.file != "" {
			s.removeLocked(s.binPath(account, tr))
		}
	}
	_ = os.Remove(s.acctDir(account))
	return len(a.items), first
}

// Sweep removes expired records (`storedAt + Retention <= now`) and retries leftover file deletions.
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
		for id, tr := range a.items {
			if tr.storedAt.IsZero() || tr.storedAt.After(cutoff) {
				continue
			}
			if err := os.Remove(s.recordPath(account, id)); err != nil && !errors.Is(err, os.ErrNotExist) {
				if first == nil {
					first = err
				}
				continue
			}
			if tr.file != "" {
				s.removeLocked(s.binPath(account, tr))
			}
			delete(a.items, id)
			expired++
		}
		if len(a.items) == 0 {
			delete(s.accts, account)
			_ = os.Remove(s.acctDir(account))
		}
	}
	return expired, first
}

// Metas returns operator-visible metadata for an account's transfers, oldest first (item HW).
func (s *Store) Metas(account string) []Meta {
	s.mu.Lock()
	defer s.mu.Unlock()
	out := []Meta{}
	a := s.accts[account]
	if a == nil {
		return out
	}
	list := make([]*transfer, 0, len(a.items))
	for _, tr := range a.items {
		list = append(list, tr)
	}
	sort.Slice(list, func(i, j int) bool { return list[i].seq < list[j].seq })
	for _, tr := range list {
		out = append(out, Meta{
			TransferID:     tr.id,
			Size:           tr.size,
			StoredAt:       formatTime(tr.storedAt),
			SourceDeviceID: tr.source,
			TargetDeviceID: tr.target,
			Stage:          tr.stage,
			At:             formatTime(tr.at),
			BoxBytes:       len(tr.box),
		})
	}
	return out
}

// Held returns total count and sealed byte size of `stored` transfers across all accounts.
func (s *Store) Held() (transfers int, bytes int64) {
	s.mu.Lock()
	defer s.mu.Unlock()
	for _, a := range s.accts {
		for _, tr := range a.items {
			if tr.stage == StageStored {
				transfers++
				bytes += tr.size
			}
		}
	}
	return transfers, bytes
}

// Records returns total number of retained records across all stages and accounts.
func (s *Store) Records() int {
	s.mu.Lock()
	defer s.mu.Unlock()
	n := 0
	for _, a := range s.accts {
		n += len(a.items)
	}
	return n
}

func (s *Store) Leftovers() int {
	s.mu.Lock()
	defer s.mu.Unlock()
	return len(s.leftovers)
}
