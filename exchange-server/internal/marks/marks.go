// Package marks keeps the stream-marks records of STREAM-MARKS-SYNC section 8 (rules 31, 34, 37, ticket
// FMSWIN-1218): for every member account, the last sealed record each device put under each part, in one JSON
// file. The server never opens, merges or compares a box, so there are no conflicts and no tombstones: a delete
// drops the record. The package imports no other package of the server.
//
// Nothing here logs or prints a box, and no error carries one.
package marks

import (
	"encoding/json"
	"errors"
	"fmt"
	"os"
	"path/filepath"
	"sort"
	"sync"
	"time"
)

// File is the store's file in the data directory. It exists from the first accepted put on.
const File = "marks.json"

// StoreVersion is the shape of File.
const StoreVersion = 1

// ErrLimitReached is a put whose box would take the account's records above the byte limit (rule 36).
var ErrLimitReached = errors.New("marks: the account's records would exceed the limit")

// ErrCapacity is a put whose record could not be carried in one frame (rule 36); nothing is stored.
var ErrCapacity = errors.New("marks: the record does not fit one delivery frame")

// Record is one record of rule 31. Sealed is the box as the compact JSON it arrived as; in the file it is
// base64, so that it comes back byte for byte. A Record handed out shares its Sealed bytes with the store.
type Record struct {
	DeviceID string `json:"deviceId"`
	Part     int    `json:"part"`
	Revision int64  `json:"revision"`
	StoredAt string `json:"storedAt"` // RFC 3339, UTC
	Sealed   []byte `json:"sealed"`
}

type accountFile struct {
	Account  string   `json:"account"`
	Revision int64    `json:"revision"`
	Records  []Record `json:"records"`
}

type fileShape struct {
	StoreVersion int           `json:"storeVersion"`
	Accounts     []accountFile `json:"accounts"`
}

type key struct {
	device string
	part   int
}

type ledger struct {
	revision int64
	records  map[key]Record
}

// Store is the marks records of every account. It is safe for concurrent use.
type Store struct {
	dir string
	now func() time.Time

	mu  sync.Mutex
	led map[string]*ledger
}

// Open reads the store of a data directory; an absent file is an empty store, and nothing is written until the
// first accepted put.
func Open(dir string, now func() time.Time) (*Store, error) {
	if now == nil {
		now = time.Now
	}
	s := &Store{dir: dir, now: now, led: map[string]*ledger{}}
	data, err := os.ReadFile(filepath.Join(dir, File))
	if errors.Is(err, os.ErrNotExist) {
		return s, nil
	}
	if err != nil {
		return nil, err
	}
	var f fileShape
	if err := json.Unmarshal(data, &f); err != nil {
		return nil, fmt.Errorf("%s is not valid JSON: %w", File, err)
	}
	if f.StoreVersion != StoreVersion {
		return nil, fmt.Errorf("%s has storeVersion %d, this server reads %d", File, f.StoreVersion, StoreVersion)
	}
	for _, af := range f.Accounts {
		if _, dup := s.led[af.Account]; dup {
			return nil, fmt.Errorf("%s holds an account twice", File)
		}
		l := &ledger{revision: af.Revision, records: make(map[key]Record, len(af.Records))}
		for _, r := range af.Records {
			k := key{r.DeviceID, r.Part}
			if _, dup := l.records[k]; dup {
				return nil, fmt.Errorf("%s holds a record twice", File)
			}
			l.revision = max(l.revision, r.Revision) // a revision never comes back
			l.records[k] = r
		}
		s.led[af.Account] = l
	}
	return s, nil
}

// Put replaces the record of (deviceID, part), or deletes it when sealed is empty. A delete takes a revision
// too, succeeds for an absent part and is never refused for a limit. A box is refused ErrLimitReached when the
// account's boxes would then exceed maxBytes (0 stores nothing), else ErrCapacity when deliverable is false.
// The file is written before the answer; a failed write leaves the previous state.
func (s *Store) Put(account, deviceID string, part int, sealed []byte, maxBytes int64, deliverable bool) (Record, error) {
	s.mu.Lock()
	defer s.mu.Unlock()
	l := s.led[account]
	created := l == nil
	if created {
		l = &ledger{records: map[key]Record{}}
	}
	k := key{deviceID, part}
	prev, exists := l.records[k]
	if len(sealed) > 0 {
		total := int64(len(sealed))
		for other, r := range l.records {
			if other != k {
				total += int64(len(r.Sealed))
			}
		}
		if total > maxBytes {
			return Record{}, ErrLimitReached
		}
		if !deliverable {
			return Record{}, ErrCapacity
		}
	}
	prevRevision := l.revision
	l.revision++
	rec := Record{DeviceID: deviceID, Part: part, Revision: l.revision,
		StoredAt: s.now().UTC().Format(time.RFC3339), Sealed: append([]byte(nil), sealed...)}
	if len(sealed) == 0 {
		delete(l.records, k)
	} else {
		l.records[k] = rec
	}
	s.led[account] = l
	if err := s.writeLocked(); err != nil {
		l.revision = prevRevision
		if exists {
			l.records[k] = prev
		} else {
			delete(l.records, k)
		}
		if created {
			delete(s.led, account)
		}
		return Record{}, err
	}
	return rec, nil
}

// List returns the account's counter and its records above since, ascending by revision, read together.
func (s *Store) List(account string, since int64) (revision int64, records []Record) {
	s.mu.Lock()
	defer s.mu.Unlock()
	records = []Record{}
	l := s.led[account]
	if l == nil {
		return 0, records
	}
	for _, r := range l.records {
		if r.Revision > since {
			records = append(records, r)
		}
	}
	sort.Slice(records, func(i, j int) bool { return records[i].Revision < records[j].Revision })
	return l.revision, records
}

// EraseDevice removes every record of one device of an account (rule 37) and reports how many.
func (s *Store) EraseDevice(account, deviceID string) (int, error) {
	return s.erase(account, func(r Record) bool { return r.DeviceID == deviceID })
}

// EraseRecords removes every record of an account that goes on (its kind becomes guest); the counter stays.
func (s *Store) EraseRecords(account string) (int, error) {
	return s.erase(account, func(Record) bool { return true })
}

func (s *Store) erase(account string, drop func(Record) bool) (int, error) {
	s.mu.Lock()
	defer s.mu.Unlock()
	l := s.led[account]
	if l == nil {
		return 0, nil
	}
	var dropped []Record
	for k, r := range l.records {
		if drop(r) {
			dropped = append(dropped, r)
			delete(l.records, k)
		}
	}
	if len(dropped) == 0 {
		return 0, nil
	}
	if err := s.writeLocked(); err != nil {
		for _, r := range dropped {
			l.records[key{r.DeviceID, r.Part}] = r
		}
		return 0, err
	}
	return len(dropped), nil
}

// Erase removes the whole entry of an account that is gone, counter included, and reports the records it held.
func (s *Store) Erase(account string) (int, error) {
	s.mu.Lock()
	defer s.mu.Unlock()
	l := s.led[account]
	if l == nil {
		return 0, nil
	}
	delete(s.led, account)
	if err := s.writeLocked(); err != nil {
		s.led[account] = l
		return 0, err
	}
	return len(l.records), nil
}

// Count is the number of records of every account together, for a log line.
func (s *Store) Count() int {
	s.mu.Lock()
	defer s.mu.Unlock()
	n := 0
	for _, l := range s.led {
		n += len(l.records)
	}
	return n
}

// writeLocked writes the whole store through a temp file and a rename, deterministically.
func (s *Store) writeLocked() error {
	f := fileShape{StoreVersion: StoreVersion, Accounts: make([]accountFile, 0, len(s.led))}
	for login, l := range s.led {
		recs := make([]Record, 0, len(l.records))
		for _, r := range l.records {
			recs = append(recs, r)
		}
		sort.Slice(recs, func(i, j int) bool { return recs[i].Revision < recs[j].Revision })
		f.Accounts = append(f.Accounts, accountFile{Account: login, Revision: l.revision, Records: recs})
	}
	sort.Slice(f.Accounts, func(i, j int) bool { return f.Accounts[i].Account < f.Accounts[j].Account })
	body, err := json.MarshalIndent(f, "", "  ")
	if err != nil {
		return err
	}
	if err := os.MkdirAll(s.dir, 0o700); err != nil {
		return err
	}
	path := filepath.Join(s.dir, File)
	tmp := path + ".tmp"
	if err := os.WriteFile(tmp, body, 0o600); err != nil {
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
