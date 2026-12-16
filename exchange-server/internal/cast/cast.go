// Package cast is the table of pending and active casts of DEVICE-EXCHANGE 7.8: a device of an
// account asked one named receiver of its account to play a broadcast, the offer went out, and
// either the answer has not come back yet (pending) or the receiver accepted and the server retains
// the active caster so receiver-initiated cast-stop reaches it.
//
// Every entry is memory-only - nothing here ever reaches the disk - keyed by (broadcast, receiver,
// caster), and dies with either control stream or with the broadcast (pending offers also expire at
// their timeout; active entries are bounded per account with oldest-entry eviction). The table holds
// no record, no `access` and no address: only the ids and timestamps. The clock is injected, so
// timeouts and eviction are tested without sleeping.
package cast

import (
	"errors"
	"sort"
	"sync"
	"time"
)

// DefaultTimeout is how long a receiver has to answer (DEVICE-EXCHANGE item R, working default).
const DefaultTimeout = 60 * time.Second

// DefaultPerAccount is the most pending offers one account may have (ticket 166 rule 6).
const DefaultPerAccount = 16

// DefaultActivePerAccount is the most accepted active casts kept per account in memory so
// receiver-initiated cast-stop can reach third-party casters without unbounded growth.
const DefaultActivePerAccount = 64

// ErrCapacity: the account already has its maximum of pending offers.
var ErrCapacity = errors.New("cast: too many pending offers for this account")

// Pending is one offer waiting for its answer.
type Pending struct {
	Account     string
	BroadcastID string
	Receiver    string // the receiver's deviceId
	Caster      string // the caster's deviceId
	Deadline    time.Time
}

type key struct{ broadcast, receiver, caster string }

type activeCast struct {
	account    string
	acceptedAt time.Time
}

// Table is every pending offer and accepted active cast of the deployment.
type Table struct {
	now              func() time.Time
	timeout          time.Duration
	perAccount       int
	activePerAccount int

	mu          sync.Mutex
	pending     map[key]*Pending
	count       map[string]int // pending offers by account
	active      map[key]*activeCast
	activeCount map[string]int // active accepted casts by account
}

// New returns an empty table. Zero values keep the defaults; a nil clock is time.Now.
func New(now func() time.Time, timeout time.Duration, perAccount int) *Table {
	if now == nil {
		now = time.Now
	}
	if timeout <= 0 {
		timeout = DefaultTimeout
	}
	if perAccount <= 0 {
		perAccount = DefaultPerAccount
	}
	activePerAccount := DefaultActivePerAccount
	if perAccount*4 > activePerAccount {
		activePerAccount = perAccount * 4
	}
	return &Table{
		now:              now,
		timeout:          timeout,
		perAccount:       perAccount,
		activePerAccount: activePerAccount,
		pending:          map[key]*Pending{},
		count:            map[string]int{},
		active:           map[key]*activeCast{},
		activeCount:      map[string]int{},
	}
}

func keyLess(a, b key) bool {
	if a.broadcast != b.broadcast {
		return a.broadcast < b.broadcast
	}
	if a.receiver != b.receiver {
		return a.receiver < b.receiver
	}
	return a.caster < b.caster
}

func (t *Table) removeLocked(k key, p *Pending) {
	delete(t.pending, k)
	if t.count[p.Account]--; t.count[p.Account] <= 0 {
		delete(t.count, p.Account)
	}
}

func (t *Table) removeActiveLocked(k key, a *activeCast) {
	delete(t.active, k)
	if t.activeCount[a.account]--; t.activeCount[a.account] <= 0 {
		delete(t.activeCount, a.account)
	}
}

func (t *Table) evictOldestActiveLocked(account string) {
	var bestKey key
	var best *activeCast
	for k, a := range t.active {
		if a.account != account {
			continue
		}
		if best == nil || a.acceptedAt.Before(best.acceptedAt) ||
			(a.acceptedAt.Equal(best.acceptedAt) && keyLess(k, bestKey)) {
			bestKey = k
			best = a
		}
	}
	if best != nil {
		t.removeActiveLocked(bestKey, best)
	}
}

func (t *Table) addActiveLocked(account string, k key, now time.Time) {
	if old := t.active[k]; old != nil {
		if old.account != account {
			t.removeActiveLocked(k, old)
		} else {
			old.acceptedAt = now
			return
		}
	}
	if t.activeCount[account] >= t.activePerAccount {
		t.evictOldestActiveLocked(account)
	}
	t.active[k] = &activeCast{account: account, acceptedAt: now}
	t.activeCount[account]++
}

// Add records an offer. The same (broadcast, receiver, caster) offered again replaces the earlier
// one and restarts its timeout without counting twice; a new one past the account's maximum is
// ErrCapacity.
func (t *Table) Add(account, broadcastID, receiver, caster string) error {
	t.mu.Lock()
	defer t.mu.Unlock()
	k := key{broadcastID, receiver, caster}
	if old := t.pending[k]; old != nil {
		old.Deadline = t.now().Add(t.timeout)
		return nil
	}
	if t.count[account] >= t.perAccount {
		return ErrCapacity
	}
	t.pending[k] = &Pending{Account: account, BroadcastID: broadcastID, Receiver: receiver, Caster: caster, Deadline: t.now().Add(t.timeout)}
	t.count[account]++
	return nil
}

func sorted(ps []*Pending) []Pending {
	sort.Slice(ps, func(i, j int) bool {
		a, b := ps[i], ps[j]
		if !a.Deadline.Equal(b.Deadline) {
			return a.Deadline.Before(b.Deadline)
		}
		return a.Caster < b.Caster
	})
	out := make([]Pending, len(ps))
	for i, p := range ps {
		out[i] = *p
	}
	return out
}

// Answer takes the offers an answering receiver is answering - every pending offer of that broadcast
// to that receiver, whoever cast it - out of the table and returns them without recording an active
// cast. An offer whose time has passed is NOT returned (a late answer is dropped; Expire reports it
// as a timeout).
func (t *Table) Answer(broadcastID, receiver string) []Pending {
	return t.AnswerResult("", broadcastID, receiver, false)
}

// AnswerResult takes every non-expired pending offer of (broadcastID, receiver) for account (or any
// account when account is empty) out of the pending table and returns them. When accepted is true,
// each answered entry is recorded as an active cast under the same lock so a later receiver-initiated
// cast-stop can reach third-party casters; when accepted is false, any prior active entry for an
// answered key is cleared.
func (t *Table) AnswerResult(account, broadcastID, receiver string, accepted bool) []Pending {
	t.mu.Lock()
	defer t.mu.Unlock()
	now := t.now()
	var got []*Pending
	for k, p := range t.pending {
		if (account == "" || p.Account == account) && k.broadcast == broadcastID && k.receiver == receiver && now.Before(p.Deadline) {
			got = append(got, p)
			t.removeLocked(k, p)
		}
	}
	out := sorted(got)
	for _, p := range out {
		k := key{p.BroadcastID, p.Receiver, p.Caster}
		if accepted {
			t.addActiveLocked(p.Account, k, now)
		} else if old := t.active[k]; old != nil && old.account == p.Account {
			t.removeActiveLocked(k, old)
		}
	}
	return out
}

// StopCaster removes the active cast entry for (account, broadcastID, receiver, caster).
func (t *Table) StopCaster(account, broadcastID, receiver, caster string) {
	t.mu.Lock()
	defer t.mu.Unlock()
	k := key{broadcastID, receiver, caster}
	if a := t.active[k]; a != nil && a.account == account {
		t.removeActiveLocked(k, a)
	}
}

// StopReceiver removes and returns the caster device ids of every active cast matching
// (account, broadcastID, receiver), sorted lexicographically.
func (t *Table) StopReceiver(account, broadcastID, receiver string) []string {
	t.mu.Lock()
	defer t.mu.Unlock()
	var casters []string
	for k, a := range t.active {
		if a.account == account && k.broadcast == broadcastID && k.receiver == receiver {
			casters = append(casters, k.caster)
			t.removeActiveLocked(k, a)
		}
	}
	sort.Strings(casters)
	return casters
}

// Expire removes and returns the offers whose time has passed.
func (t *Table) Expire() []Pending {
	t.mu.Lock()
	defer t.mu.Unlock()
	now := t.now()
	var dead []*Pending
	for k, p := range t.pending {
		if !now.Before(p.Deadline) {
			dead = append(dead, p)
			t.removeLocked(k, p)
		}
	}
	return sorted(dead)
}

// DropDevice removes every pending offer and active cast a control stream that ended was part of.
// Pending offers the device had MADE are dropped (asCaster); pending offers MADE TO it (asReceiver)
// are returned so the caster can be told its receiver is gone.
func (t *Table) DropDevice(deviceID string) (asReceiver []Pending) {
	t.mu.Lock()
	defer t.mu.Unlock()
	var rcv []*Pending
	for k, p := range t.pending {
		switch {
		case k.caster == deviceID:
			t.removeLocked(k, p)
		case k.receiver == deviceID:
			rcv = append(rcv, p)
			t.removeLocked(k, p)
		}
	}
	for k, a := range t.active {
		if k.caster == deviceID || k.receiver == deviceID {
			t.removeActiveLocked(k, a)
		}
	}
	return sorted(rcv)
}

// DropBroadcast removes every pending offer and active cast of a broadcast that ended.
func (t *Table) DropBroadcast(broadcastID string) {
	t.mu.Lock()
	defer t.mu.Unlock()
	for k, p := range t.pending {
		if k.broadcast == broadcastID {
			t.removeLocked(k, p)
		}
	}
	for k, a := range t.active {
		if k.broadcast == broadcastID {
			t.removeActiveLocked(k, a)
		}
	}
}

// Len is how many offers are pending (a count, never a list).
func (t *Table) Len() int {
	t.mu.Lock()
	defer t.mu.Unlock()
	return len(t.pending)
}

// ActiveLen is how many accepted casts are currently tracked in memory (a count, never a list).
func (t *Table) ActiveLen() int {
	t.mu.Lock()
	defer t.mu.Unlock()
	return len(t.active)
}

// Timeout is how long a receiver has.
func (t *Table) Timeout() time.Duration { return t.timeout }
