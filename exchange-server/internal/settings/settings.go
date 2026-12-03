// Package settings keeps the application settings standards of DEVICE-EXCHANGE 1.12 (items EN to ER,
// ticket L0296) and 1.28 (section 52, items GY to HC, ticket FMSWIN-0519): at most one JSON document per
// (account, appId), on disk, erased on account deletion (item AU) and downgrade to guest (item AO).
// formatVersion 2 standards are sealed and opaque to the operator; CheckPayload checks only structure and bounds.
package settings

import (
	"bytes"
	"encoding/json"
	"errors"
	"fmt"
	"os"
	"path/filepath"
	"sort"
	"sync"
	"time"
	"unicode/utf8"
)

// File is the store's file in the data directory. It exists from the first accepted save on.
const File = "settings.json"

// StoreVersion is the shape of File.
const StoreVersion = 1

const (
	sealedBoxVersion = 1
	sealedMaxFrom    = 128
	sealedMaxFromKey = 128
	sealedMaxNonce   = 32
	sealedMinKeys    = 1
	sealedMaxKeys    = 40
)

// ErrNotFound is a get for a pair that has no standard.
var ErrNotFound = errors.New("settings: no standard")

// Standard is one stored standard.
type Standard struct {
	Account       string `json:"account"`
	AppID         string `json:"appId"`
	FormatVersion int    `json:"formatVersion"`
	Payload       string `json:"settingsPayload"`
	Version       int64  `json:"version"`
	UpdatedAt     string `json:"updatedAt"`
}

// String never prints Payload (item HA / item DQ: formatVersion 2 standards are opaque).
func (s Standard) String() string {
	return fmt.Sprintf("settings.Standard{account=%q appId=%q formatVersion=%d version=%d updatedAt=%q bytes=%d}",
		s.Account, s.AppID, s.FormatVersion, s.Version, s.UpdatedAt, len(s.Payload))
}

// GoString never prints Payload.
func (s Standard) GoString() string { return s.String() }

// Meta is the operator-visible metadata of one stored standard (item HA): account, appId,
// formatVersion, version, updatedAt and byte length, never settingsPayload or box contents.
type Meta struct {
	Account       string `json:"account"`
	AppID         string `json:"appId"`
	FormatVersion int    `json:"formatVersion"`
	Version       int64  `json:"version"`
	UpdatedAt     string `json:"updatedAt"`
	Bytes         int    `json:"bytes"`
}

type fileShape struct {
	StoreVersion int        `json:"storeVersion"`
	Standards    []Standard `json:"standards"`
}

type key struct{ account, app string }

// Store is the standards of every account. It is safe for concurrent use.
type Store struct {
	dir string
	now func() time.Time

	mu  sync.Mutex
	std map[key]*Standard
}

// Open reads the store of a data directory; an absent file is an empty store.
func Open(dir string, now func() time.Time) (*Store, error) {
	if now == nil {
		now = time.Now
	}
	s := &Store{dir: dir, now: now, std: map[key]*Standard{}}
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
	for i := range f.Standards {
		st := f.Standards[i]
		s.std[key{st.Account, st.AppID}] = &st
	}
	return s, nil
}

// CheckPayload validates `settingsPayload` up to maxBytes of UTF-8 for formatVersion 1 (item EO:
// integer version == 1 and `groups` object of objects) or formatVersion 2 (item HA: integer version == 2
// and `sealed` box wrapper with v == 1, non-empty from <= 128, fromKey <= 128, n <= 32, ct, and 1..40
// keys entries with non-empty to/enc/wk). Nothing deeper is read.
func CheckPayload(formatVersion int, payload string, maxBytes int) bool {
	if len(payload) > maxBytes || !utf8.ValidString(payload) || !json.Valid([]byte(payload)) {
		return false // json.Valid also refuses anything after the one value
	}
	var top map[string]json.RawMessage
	if err := json.Unmarshal([]byte(payload), &top); err != nil || top == nil {
		return false
	}
	if !jsonIntEqual(top["version"], int64(formatVersion)) {
		return false
	}
	switch formatVersion {
	case 1:
		var groups map[string]json.RawMessage
		if err := json.Unmarshal(top["groups"], &groups); err != nil || groups == nil {
			return false
		}
		for _, g := range groups {
			var obj map[string]json.RawMessage
			if err := json.Unmarshal(g, &obj); err != nil || obj == nil {
				return false
			}
		}
		return true
	case 2:
		return checkSealedBox(top["sealed"])
	default:
		return false
	}
}

func checkSealedBox(raw json.RawMessage) bool {
	trimmed := bytes.TrimSpace(raw)
	if len(trimmed) == 0 || trimmed[0] != '{' {
		return false
	}
	var box map[string]json.RawMessage
	if err := json.Unmarshal(trimmed, &box); err != nil || box == nil {
		return false
	}
	if !jsonIntEqual(box["v"], sealedBoxVersion) {
		return false
	}
	if !jsonNonEmptyString(box["from"], sealedMaxFrom) ||
		!jsonNonEmptyString(box["fromKey"], sealedMaxFromKey) ||
		!jsonNonEmptyString(box["n"], sealedMaxNonce) ||
		!jsonNonEmptyString(box["ct"], 0) {
		return false
	}
	keysRaw := bytes.TrimSpace(box["keys"])
	if len(keysRaw) == 0 || keysRaw[0] != '[' {
		return false
	}
	var keys []json.RawMessage
	if err := json.Unmarshal(keysRaw, &keys); err != nil || len(keys) < sealedMinKeys || len(keys) > sealedMaxKeys {
		return false
	}
	for _, rk := range keys {
		kt := bytes.TrimSpace(rk)
		if len(kt) == 0 || kt[0] != '{' {
			return false
		}
		var entry map[string]json.RawMessage
		if err := json.Unmarshal(kt, &entry); err != nil || entry == nil {
			return false
		}
		if !jsonNonEmptyString(entry["to"], 0) ||
			!jsonNonEmptyString(entry["enc"], 0) ||
			!jsonNonEmptyString(entry["wk"], 0) {
			return false
		}
	}
	return true
}

func jsonIntEqual(raw json.RawMessage, want int64) bool {
	trimmed := bytes.TrimSpace(raw)
	if len(trimmed) == 0 || trimmed[0] == '"' {
		return false // absent, or a string where an integer belongs
	}
	var v json.Number
	dec := json.NewDecoder(bytes.NewReader(trimmed))
	dec.UseNumber()
	if err := dec.Decode(&v); err != nil {
		return false
	}
	n, err := v.Int64()
	return err == nil && n == want
}

func jsonNonEmptyString(raw json.RawMessage, maxBytes int) bool {
	trimmed := bytes.TrimSpace(raw)
	if len(trimmed) == 0 || trimmed[0] != '"' {
		return false
	}
	var s string
	if err := json.Unmarshal(trimmed, &s); err != nil || len(s) == 0 {
		return false
	}
	return maxBytes == 0 || len(s) <= maxBytes
}

// Save replaces the standard of the pair as a whole (item EN) and returns it with its new version. The
// file is written before the answer; a write that fails leaves the previous standard in memory and on disk.
func (s *Store) Save(account, appID string, formatVersion int, payload string) (Standard, error) {
	s.mu.Lock()
	defer s.mu.Unlock()
	k := key{account, appID}
	prev := s.std[k]
	next := &Standard{Account: account, AppID: appID, FormatVersion: formatVersion, Payload: payload, Version: 1,
		UpdatedAt: s.now().UTC().Format(time.RFC3339)}
	if prev != nil {
		next.Version = prev.Version + 1
	}
	s.std[k] = next
	if err := s.writeLocked(); err != nil {
		if prev != nil {
			s.std[k] = prev
		} else {
			delete(s.std, k)
		}
		return Standard{}, err
	}
	return *next, nil
}

// Get returns the standard of the pair, or ErrNotFound.
func (s *Store) Get(account, appID string) (Standard, error) {
	s.mu.Lock()
	defer s.mu.Unlock()
	if st := s.std[key{account, appID}]; st != nil {
		return *st, nil
	}
	return Standard{}, ErrNotFound
}

// Erase removes every standard of an account (item AU) and reports how many it removed.
func (s *Store) Erase(account string) (int, error) {
	s.mu.Lock()
	defer s.mu.Unlock()
	removed := map[key]*Standard{}
	for k, st := range s.std {
		if k.account == account {
			removed[k] = st
			delete(s.std, k)
		}
	}
	if len(removed) == 0 {
		return 0, nil
	}
	if err := s.writeLocked(); err != nil {
		for k, st := range removed {
			s.std[k] = st
		}
		return 0, err
	}
	return len(removed), nil
}

// Metas returns the operator-visible metadata for every stored standard of account, sorted by appId.
func (s *Store) Metas(account string) []Meta {
	s.mu.Lock()
	defer s.mu.Unlock()
	out := []Meta{}
	for _, st := range s.std {
		if st.Account == account {
			out = append(out, Meta{
				Account:       st.Account,
				AppID:         st.AppID,
				FormatVersion: st.FormatVersion,
				Version:       st.Version,
				UpdatedAt:     st.UpdatedAt,
				Bytes:         len(st.Payload),
			})
		}
	}
	sort.Slice(out, func(i, j int) bool { return out[i].AppID < out[j].AppID })
	return out
}

// Count is the number of stored standards (a count, never a list).
func (s *Store) Count() int {
	s.mu.Lock()
	defer s.mu.Unlock()
	return len(s.std)
}

// writeLocked writes the whole store through a temp file and a rename, so a kill leaves the previous file whole.
func (s *Store) writeLocked() error {
	f := fileShape{StoreVersion: StoreVersion, Standards: []Standard{}}
	for _, st := range s.std {
		f.Standards = append(f.Standards, *st)
	}
	sort.Slice(f.Standards, func(i, j int) bool {
		if f.Standards[i].Account != f.Standards[j].Account {
			return f.Standards[i].Account < f.Standards[j].Account
		}
		return f.Standards[i].AppID < f.Standards[j].AppID
	})
	data, err := json.MarshalIndent(f, "", "  ")
	if err != nil {
		return err
	}
	data = append(data, '\n')
	if err := os.MkdirAll(s.dir, 0o700); err != nil {
		return err
	}
	path := filepath.Join(s.dir, File)
	tmp := path + ".tmp"
	if err := os.WriteFile(tmp, data, 0o600); err != nil {
		return err
	}
	if err := os.Rename(tmp, path); err != nil {
		_ = os.Remove(tmp)
		return err
	}
	return nil
}
