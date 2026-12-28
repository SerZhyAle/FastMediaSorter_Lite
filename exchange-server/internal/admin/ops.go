// Package admin is how an operator changes accounts and devices: the operations themselves (Ops),
// which the running server and the offline command line share, and the local channel by which a
// second program reaches a running server (ticket 162 section 4, Q162-1).
//
// Live, the engine wires the directory's hooks so a revoke closes streams and releases ports.
// The offline command uses the same operations against the persisted stores.
package admin

import (
	"errors"
	"fmt"
	"sort"
	"sync"
	"time"

	"fms/exchange-server/internal/accounts"
	"fms/exchange-server/internal/circle"
	"fms/exchange-server/internal/clipboard"
	"fms/exchange-server/internal/directory"
	"fms/exchange-server/internal/files"
	"fms/exchange-server/internal/logx"
	"fms/exchange-server/internal/marks"
	"fms/exchange-server/internal/notes"
	"fms/exchange-server/internal/settings"
	"fms/exchange-server/internal/tickets"
	"fms/exchange-server/internal/wire"
)

// Clipboard is what the operator's operations touch of the clipboard slots (ticket 229, spec 246): the
// erasure that goes with an account removal and with an account becoming a guest, the counts
// of the status, and metadata inspection. Nil for an offline command line, which holds no slots of its own.
type Clipboard interface {
	Erase(account string)
	Counts() (values int, bytes int64)
	Info(account string) *clipboard.ClipboardSlotView
}

// Ops are the operator's operations.
type Ops struct {
	Accounts *accounts.Store
	Dir      *directory.Dir
	Log      *logx.Logger
	// Live is true only for the Ops of a running engine. What lives in the memory of the engine's store (the
	// pairing codes) is meaningless to an offline command that opens a store of its own, so those operations
	// refuse there instead of handing out a code that dies with the process.
	Live             bool
	KeepAwakeActive  bool
	SaveHostSettings func(bool, int) error
	ReadHostSettings func() (bool, int)
	// SaveLimits writes the deployment-wide policy (the cap on accounts and the defaults a new account
	// starts with) where the server reads it at start, exchange.json. Nil: the policy is kept for this run
	// only, and the answer says so.
	SaveLimits func(accounts.Policy) error
	// Clipboard is the running server's clipboard table (ticket 229); nil offline.
	Clipboard Clipboard
	// Settings is the store of the application settings standards (DEVICE-EXCHANGE 1.12, ticket L0296; 1.28 item HA,
	// ticket FMSWIN-0519); nil when the server keeps none. The standards are erased with the account (item AU)
	// and when its kind becomes guest (item AO).
	Settings *settings.Store
	// Notes is the store of the notes of every account (DEVICE-EXCHANGE notes sync, ticket L0321); nil when the
	// server keeps none. The notes are erased with the account (item AU) and when its kind becomes guest (item
	// AO), the same code path for the holder's own deletion, the operator's removal and the offline command line.
	Notes *notes.Store
	// Marks is the stream-marks store (STREAM-MARKS-SYNC rule 37): a device's records are erased with the
	// device, all of them with the account or when its kind becomes guest. Nil: nothing to erase.
	Marks *marks.Store
	// MarksListed puts the marks limit into the effective limits and the defaults. It follows the feature
	// `stream-marks`: until the server lists it, no admin answer changes shape.
	MarksListed bool
	// Tickets is the store of the sealed ticket packets (DEVICE-EXCHANGE 1.21, ticket FMSWIN-0389); nil when the
	// server keeps none. Its packets, stage records and project box are erased with the account (item AU) and when
	// its kind becomes guest (item AO), on the same two code paths as the notes - the holder's own deletion, the
	// operator's removal and the offline command line all pass through them. The operator sees the count and the
	// metadata of item GL (ListTickets), never a box.
	Tickets *tickets.Store
	// Files is the store of targeted sealed file transfers (DEVICE-EXCHANGE 1.36, FMSWIN-0801). Nil when
	// not opened. Erased with the account (item AU) and when it becomes a guest (item AO); exposes only
	// metadata (item HW).
	Files *files.Store
	// Circle is the store of opaque personal-access-circle boxes (DEVICE-EXCHANGE 1.43 item IV). Nil when
	// not opened. Erased with the account (item AU) and when it becomes a guest (item AO).
	Circle *circle.Store
	// Audit is the in-memory audit tracker for admin sessions and change history (spec 246 Group D).
	Audit    *AuditTracker
	AuditLog *logx.Audit
	auditMu  sync.Mutex
	// An exclusive removal drains account operations before their state is erased.
	accountUse sync.RWMutex
	// Sealed is true when the running server advertises `sealed` (DEVICE-EXCHANGE 27 item DP, ticket 234): a
	// surface that shows the operator statement then shows the honest text (internal/statement) instead of
	// the points of a server that cannot seal. A flag, never a key or a box.
	Sealed bool
	// Version is the running server version reported by the admin `status` operation (DEVICE-EXCHANGE REMOTE-ADMIN.md).
	Version string
}

// ErrNotLive is the refusal of an operation that needs the running server.
var ErrNotLive = errors.New("this operation needs the running server")

// ErrBadPolicy is a deployment policy that is not at least one account and limits of at least zero.
var ErrBadPolicy = errors.New("the cap on accounts is at least 1 and every limit at least 0")

// ErrNoTarget is a grant that names a resource or a broadcast the giving account does not hold.
var ErrNoTarget = errors.New("the account holds no such resource or broadcast")

// PairingCodeView is what the operator gets: the code, once, and when it stops being valid.
type PairingCodeView struct {
	Code      string `json:"code"`
	ExpiresAt string `json:"expiresAt"`
}

// PairingCode issues a single-use pairing code for an account (ten minutes, five outstanding at most). The
// log gets the account's short hash and never the code.
func (o *Ops) PairingCode(login string) (string, time.Time, error) {
	if !o.Live {
		return "", time.Time{}, ErrNotLive
	}
	l, ok := accounts.NormalizeLogin(login)
	if !ok || !o.Accounts.Exists(l) {
		return "", time.Time{}, accounts.ErrNoAccount
	}
	code, expires, err := o.Accounts.NewPairingCode(l)
	if err != nil {
		return "", time.Time{}, err
	}
	o.Log.State("pairing-code-issued", logx.Login(l))
	return code, expires, nil
}

// AddAccount creates a member account under the password policy and returns its normalised login.
func (o *Ops) AddAccount(login, pw string) (string, error) {
	l, _, err := o.AddAccountKind(login, pw, accounts.KindMember)
	return l, err
}

// AddAccountKind creates an account of a kind. The operator is never refused for the cap of 19 item AS
// (it binds `register`): overCap says that the count now exceeds it, so a surface can tell the operator.
func (o *Ops) AddAccountKind(login, pw, kind string) (l string, overCap bool, err error) {
	l, err = o.Accounts.AddAccountWithKind(login, pw, kind)
	if err != nil {
		return l, false, err
	}
	k := o.Accounts.KindOf(l)
	o.Log.State("account-added", logx.Login(l), logx.Text("kind", k))
	return l, o.Accounts.AccountCount() > o.Accounts.Policy().MaxAccounts, nil
}

// SetPassword is the operator's reset: a new password, and EVERY device of the account signed out, no
// device spared (19 item AT). The devices stay; their streams close and their next `hello` is answered
// `signed-out`. It reports how many devices were signed out.
func (o *Ops) SetPassword(login, pw string) (int, error) {
	l, ok := accounts.NormalizeLogin(login)
	if !ok || !o.Accounts.Exists(l) {
		return 0, accounts.ErrNoAccount
	}
	ids, err := o.Accounts.SetPassword(l, pw)
	if err != nil {
		return 0, err
	}
	for _, id := range ids {
		o.Dir.SignOutDevice(l, id)
	}
	o.Log.State("password-reset", logx.Login(l), logx.Int("signedOut", len(ids)))
	return len(ids), nil
}

// SetKind changes the kind of an account (19 item AO). An account that becomes a guest stops offering: what
// it published is withdrawn at once and what it gave goes; an account that becomes a member loses what it
// was given. Every guest concerned is told through its directory stream.
func (o *Ops) SetKind(login, kind string) (changed bool, err error) {
	l, ok := accounts.NormalizeLogin(login)
	if !ok || !o.Accounts.Exists(l) {
		return false, accounts.ErrNoAccount
	}
	k, err := accounts.NormalizeKind(kind)
	if err != nil {
		return false, err
	}
	if o.Accounts.KindOf(l) == k {
		return false, nil
	}
	received := o.Accounts.GrantsForGuest(l)
	if k == accounts.KindGuest {
		o.Dir.OwnerGone(l) // the guests of this account are told before the store forgets who they are
	}
	changed, err = o.Accounts.SetKind(l, k)
	if err != nil || !changed {
		return changed, err
	}
	if k == accounts.KindGuest {
		o.Dir.WithdrawAll(l)
		// a guest holds no clipboard slot: erased when the kind becomes a guest (22 item BU)
		if o.Clipboard != nil {
			o.Clipboard.Erase(l)
		}
		// nor does it keep notes: erased when the kind becomes a guest (item AO). The kind has changed already,
		// so a store that cannot be written is reported to the operator with changed still true.
		// The account goes on, so its revision counter is kept (EraseRecords): a revision never comes back (item FG).
		if nerr := o.eraseNotes(l, true); nerr != nil {
			err = nerr
		}
		if merr := o.eraseMarks(l, true); merr != nil && err == nil {
			err = merr
		}
		// nor does it keep ticket packets: erased when the kind becomes guest (item GL)
		if terr := o.eraseTickets(l); terr != nil && err == nil {
			err = terr
		}
		// nor does it keep sealed file transfers: erased when the kind becomes guest (item HW)
		if ferr := o.eraseFiles(l); ferr != nil && err == nil {
			err = ferr
		}
		// nor does it keep personal access circle boxes: erased when the kind becomes guest (item AO)
		if cerr := o.eraseCircle(l); cerr != nil && err == nil {
			err = cerr
		}
		// nor does it keep settings standards: erased when the kind becomes guest (item AO, item HA)
		if serr := o.eraseSettings(l); serr != nil && err == nil {
			err = serr
		}
	}
	for _, g := range received {
		o.Dir.GrantRemoved(DirectoryGrant(g), true)
	}
	o.Log.State("account-kind-changed", logx.Login(l), logx.Text("kind", k))
	return true, err
}

// eraseNotes removes the notes of an account with one write of the store (item AU, item AO). With keepCounter the
// account goes on (its kind became guest) and the store keeps its revision counter (EraseRecords); without it the
// account is gone and the whole entry is removed (Erase). A nil store is nothing to erase and an account the store
// does not hold is a no-op. The log gets the number of records removed and never a note member.
func (o *Ops) eraseNotes(l string, keepCounter bool) error {
	if o.Notes == nil {
		return nil
	}
	var n int
	var err error
	if keepCounter {
		n, err = o.Notes.EraseRecords(l)
	} else {
		n, err = o.Notes.Erase(l)
	}
	if err != nil {
		o.Log.Error("notes-erase-failed", logx.Login(l))
		return err
	}
	if n > 0 {
		o.Log.State("notes-erased", logx.Login(l), logx.Int("records", n))
	}
	return nil
}

// eraseMarks removes the stream-marks records of an account (rule 37). With keepCounter the account goes on.
func (o *Ops) eraseMarks(l string, keepCounter bool) error {
	if o.Marks == nil {
		return nil
	}
	erase := o.Marks.Erase
	if keepCounter {
		erase = o.Marks.EraseRecords
	}
	n, err := erase(l)
	if err != nil {
		o.Log.Error("marks-erase-failed", logx.Login(l))
		return err
	}
	if n > 0 {
		o.Log.State("marks-erased", logx.Login(l), logx.Int("records", n))
	}
	return nil
}

// eraseSettings removes every stored settings standard of an account (DEVICE-EXCHANGE items AU, AO, HA).
// A nil store is nothing to erase and an account the store does not hold is a no-op. The log gets the
// count removed and never any settingsPayload or box bytes.
func (o *Ops) eraseSettings(l string) error {
	if o.Settings == nil {
		return nil
	}
	n, err := o.Settings.Erase(l)
	if err != nil {
		o.Log.Error("settings-erase-failed", logx.Login(l))
		return err
	}
	if n > 0 {
		o.Log.State("settings-erased", logx.Login(l), logx.Int("standards", n))
	}
	return nil
}

// eraseTickets removes everything the ticket store holds of an account - the packets, their sealed bytes and stage
// records, and the project box (item GL: erased with the account, item AU, and when it becomes a guest, item AO). A
// nil store is nothing to erase and an account the store does not hold is a no-op. The log gets the number of
// packets removed and never a packetId or a member of a box.
func (o *Ops) eraseTickets(l string) error {
	if o.Tickets == nil {
		return nil
	}
	n, err := o.Tickets.Erase(l)
	if err != nil {
		o.Log.Error("tickets-erase-failed", logx.Login(l))
		return err
	}
	if n > 0 {
		o.Log.State("tickets-erased", logx.Login(l), logx.Int("packets", n))
	}
	return nil
}

func (o *Ops) eraseFiles(l string) error {
	if o.Files == nil {
		return nil
	}
	n, err := o.Files.Erase(l)
	if err != nil {
		o.Log.Error("files-erase-failed", logx.Login(l))
		return err
	}
	if n > 0 {
		o.Log.State("files-erased", logx.Login(l), logx.Int("transfers", n))
	}
	return nil
}

func (o *Ops) eraseCircle(l string) error {
	if o.Circle == nil {
		return nil
	}
	n, err := o.Circle.Erase(l)
	if err != nil {
		o.Log.Error("circle-erase-failed", logx.Login(l))
		return err
	}
	if n > 0 {
		o.Log.State("circle-erased", logx.Login(l), logx.Int("boxes", n))
	}
	return nil
}

// LockAccountUse lets a request finish using account state before removal can erase it.
func (o *Ops) LockAccountUse() func() {
	o.accountUse.RLock()
	return o.accountUse.RUnlock
}

// RemoveAccount uses the same erasure as the holder's request (DEVICE-EXCHANGE item AU).
func (o *Ops) RemoveAccount(login string) error {
	o.accountUse.Lock()
	defer o.accountUse.Unlock()
	return o.removeAccount(login, nil)
}

// RemoveAccountForHolder verifies the caller under the removal lock and leaves its control stream
// open for the final response.
func (o *Ops) RemoveAccountForHolder(login string, reply directory.Sink, verify func() wire.Reason) (wire.Reason, error) {
	o.accountUse.Lock()
	defer o.accountUse.Unlock()
	if reason := verify(); reason != "" {
		return reason, nil
	}
	return "", o.removeAccount(login, reply)
}

// ResumeAccountRemovals completes interrupted deletions before opening listeners or offline access.
func (o *Ops) ResumeAccountRemovals() error {
	o.accountUse.Lock()
	defer o.accountUse.Unlock()
	for _, login := range o.Accounts.PendingRemovals() {
		if err := o.removeAccount(login, nil); err != nil {
			return err
		}
	}
	return nil
}

func (o *Ops) removeAccount(login string, reply directory.Sink) error {
	l, ok := accounts.NormalizeLogin(login)
	if !ok {
		return accounts.ErrNoAccount
	}
	if err := o.Accounts.BeginAccountRemoval(l); err != nil {
		return err
	}
	received := o.Accounts.GrantsForGuest(l)
	o.Dir.OwnerGone(l)
	o.Dir.RemoveAccountKeeping(l, reply)
	if o.Clipboard != nil {
		o.Clipboard.Erase(l)
	}
	var errs []error
	if err := o.Dir.Flush(); err != nil {
		errs = append(errs, fmt.Errorf("erase account directory: %w", err))
	}
	if err := o.eraseSettings(l); err != nil {
		errs = append(errs, fmt.Errorf("erase account settings: %w", err))
	}
	if err := o.eraseNotes(l, false); err != nil {
		errs = append(errs, fmt.Errorf("erase account notes: %w", err))
	}
	if err := o.eraseMarks(l, false); err != nil {
		errs = append(errs, fmt.Errorf("erase account marks: %w", err))
	}
	if err := o.eraseTickets(l); err != nil {
		errs = append(errs, fmt.Errorf("erase account tickets: %w", err))
	}
	if err := o.eraseFiles(l); err != nil {
		errs = append(errs, fmt.Errorf("erase account files: %w", err))
	}
	if err := o.eraseCircle(l); err != nil {
		errs = append(errs, fmt.Errorf("erase account circle boxes: %w", err))
	}
	if err := errors.Join(errs...); err != nil {
		return err
	}
	_, err := o.Accounts.RemoveAccount(l)
	for _, g := range received {
		o.Dir.GrantRemoved(DirectoryGrant(g), true)
	}
	if err != nil {
		return err
	}
	o.Log.State("account-removed", logx.Login(l))
	return nil
}

// RevokeDevice kills a device's token and removes it from the directory (162 rule 7). It reports
// whether the account had the device; a device of another account is not found, so a revoke can
// never reach across accounts.
func (o *Ops) RevokeDevice(login, deviceID string) (bool, error) {
	l, ok := accounts.NormalizeLogin(login)
	if !ok {
		return false, nil
	}
	_, found, err := o.Accounts.Revoke(l, deviceID)
	if err != nil {
		return false, err
	}
	if !found {
		return false, nil
	}
	o.Dir.RevokeDevice(l, deviceID)
	if o.Marks != nil {
		// the token is dead already, so a failed write is reported with the device still revoked
		if _, err := o.Marks.EraseDevice(l, deviceID); err != nil {
			o.Log.Error("marks-erase-failed", logx.Login(l), logx.Device(deviceID))
			return true, err
		}
	}
	o.Log.State("device-revoked", logx.Login(l), logx.Device(deviceID))
	return true, nil
}

// LimitsView is a set of limits as the operator sees them. For the four counts 0 is "no cap"; for
// clipboardBytes 0 turns the clipboard off (22 item BZ).
type LimitsView struct {
	Devices             int    `json:"devices"`
	Resources           int    `json:"resources"`
	Broadcasts          int    `json:"broadcasts"`
	BroadcastsPerDevice int    `json:"broadcastsPerDevice"`
	ClipboardBytes      int64  `json:"clipboardBytes"`
	Notes               int    `json:"notes"`
	NotesBytes          int64  `json:"notesBytes"`
	MarksBytes          *int64 `json:"marksBytesPerAccount,omitempty"`
}

func (o *Ops) limitsView(l accounts.Limits) LimitsView {
	v := baseLimitsView(l)
	if o.MarksListed {
		v.MarksBytes = &l.MarksBytes
	}
	return v
}

func baseLimitsView(l accounts.Limits) LimitsView {
	return LimitsView{Devices: l.Devices, Resources: l.Resources, Broadcasts: l.Broadcasts,
		BroadcastsPerDevice: l.BroadcastsPerDevice, ClipboardBytes: l.ClipboardBytes, Notes: l.Notes, NotesBytes: l.NotesBytes}
}

// AccountView is what the operator sees of an account: never a record.
type AccountView struct {
	Login     string                  `json:"login"`
	CreatedAt string                  `json:"createdAt"`
	Devices   int                     `json:"devices"`
	Kind      string                  `json:"kind,omitempty"`
	Limits    *accounts.AccountLimits `json:"limits,omitempty"`    // the account's own overrides
	Effective LimitsView              `json:"effective,omitempty"` // what is in force: overrides over the defaults
}

// DeviceView is what the operator sees of a device: never a token or its hash.
type DeviceView struct {
	DeviceID       string   `json:"deviceId"`
	Name           string   `json:"deviceName"`
	Product        string   `json:"product"`
	ProductVersion string   `json:"productVersion,omitempty"`
	Platform       string   `json:"platform,omitempty"`
	Roles          []string `json:"roles,omitempty"`
	EnrolledAt     string   `json:"enrolledAt"`
	LastSeen       string   `json:"lastSeen,omitempty"`
	Online         bool     `json:"online"`
	// SignedOut is true while the device's token is dead through a password change or a reset (19 item AT):
	// the record stays until the operator or the account deletes it (item AV).
	SignedOut bool `json:"signedOut,omitempty"`
}

// ListAccounts lists the accounts by login.
func (o *Ops) ListAccounts() []AccountView {
	out := []AccountView{}
	for _, a := range o.Accounts.Accounts() {
		out = append(out, AccountView{
			Login: a.Login, CreatedAt: a.CreatedAt, Devices: a.Devices,
			Kind: a.Kind, Limits: a.Limits, Effective: o.limitsView(o.Accounts.LimitsFor(a.Login)),
		})
	}
	return out
}

// ListDevices lists an account's devices by id.
func (o *Ops) ListDevices(login string) ([]DeviceView, error) {
	l, ok := accounts.NormalizeLogin(login)
	if !ok || !o.Accounts.Exists(l) {
		return nil, accounts.ErrNoAccount
	}
	out := []DeviceView{}
	for _, d := range o.Accounts.Devices(l) {
		out = append(out, DeviceView{DeviceID: d.ID, Name: d.Name, Product: d.Product, ProductVersion: d.ProductVersion,
			Platform: d.Platform, Roles: d.Roles, EnrolledAt: d.EnrolledAt, LastSeen: d.LastSeen,
			Online: o.Dir.DeviceOnline(l, d.ID), SignedOut: d.SignedOutAt != ""})
	}
	sort.Slice(out, func(i, j int) bool { return out[i].DeviceID < out[j].DeviceID })
	return out, nil
}

// Status is what a status request may show: counts, never a list and never a secret.
type Status struct {
	Accounts         int    `json:"accounts"`
	MaxAccounts      int    `json:"maxAccounts"`
	Devices          int    `json:"devices"`
	Online           int    `json:"online"`
	Resources        int    `json:"resources"`
	Broadcasts       int    `json:"broadcasts"`
	Tombstones       int    `json:"tombstones"`
	Clipboards       int    `json:"clipboards"`     // accounts holding a clipboard value now (ticket 229)
	ClipboardBytes   int64  `json:"clipboardBytes"` // bytes the slots hold now: values and uploads in flight
	Version          string `json:"version,omitempty"`
	KeepAwakeActive  bool   `json:"keepAwakeActive"`
	KeepAwake        bool   `json:"keepAwake"`
	LogRetentionDays int    `json:"logRetentionDays"`
	Sealed           bool   `json:"sealed"` // the server advertises `sealed`: the honest statement applies (ticket 234)
	// Tickets and TicketBytes are the stored packets no receiver acknowledged, and their sealed size, for every
	// account together (DEVICE-EXCHANGE 1.21 item GL). Left out while the server holds none, so a server without the
	// channel answers as it did before it existed.
	Tickets     int   `json:"tickets,omitempty"`
	TicketBytes int64 `json:"ticketBytes,omitempty"`
	Files       int   `json:"files,omitempty"`
	FileBytes   int64 `json:"fileBytes,omitempty"`
}

// Status returns the totals.
func (o *Ops) Status() Status {
	c := o.Dir.Counts()
	s := Status{Accounts: o.Accounts.AccountCount(), MaxAccounts: o.Accounts.Policy().MaxAccounts,
		Devices: len(o.Accounts.AllDevices()), Online: c.Online,
		Resources: c.Resources, Broadcasts: c.Broadcasts, Tombstones: o.Accounts.Tombstones(),
		Version: o.Version, KeepAwakeActive: o.KeepAwakeActive, Sealed: o.Sealed}
	if o.Clipboard != nil {
		s.Clipboards, s.ClipboardBytes = o.Clipboard.Counts()
	}
	if o.Tickets != nil {
		s.Tickets, s.TicketBytes = o.Tickets.Held()
	}
	if o.Files != nil {
		s.Files, s.FileBytes = o.Files.Held()
	}
	if o.ReadHostSettings != nil {
		s.KeepAwake, s.LogRetentionDays = o.ReadHostSettings()
	}
	return s
}

// TicketView is what the operator sees of one ticket packet (DEVICE-EXCHANGE 1.21 item GL): the packetId, the sealed
// size, `storedAt`, the sending device, the stage and the size of the box. Never the box, a verdict, a byte of the
// packet, a file name, a project, a role or a ticket id - the server holds none of those in the clear.
type TicketView struct {
	PacketID       string `json:"packetId"`
	Size           int64  `json:"size"`
	StoredAt       string `json:"storedAt"`
	SourceDeviceID string `json:"sourceDeviceId"`
	Stage          string `json:"stage"`
	BoxSize        int    `json:"boxSize"`
}

// ListTickets lists an account's ticket packets, oldest first: metadata only (item GL). An account that holds none,
// or a server that keeps no ticket store, lists none.
func (o *Ops) ListTickets(login string) ([]TicketView, error) {
	l, ok := accounts.NormalizeLogin(login)
	if !ok || !o.Accounts.Exists(l) {
		return nil, accounts.ErrNoAccount
	}
	out := []TicketView{}
	if o.Tickets == nil {
		return out, nil
	}
	for _, m := range o.Tickets.Metas(l) {
		out = append(out, TicketView{PacketID: m.PacketID, Size: m.Size, StoredAt: m.StoredAt,
			SourceDeviceID: m.SourceDeviceID, Stage: m.Stage, BoxSize: m.BoxBytes})
	}
	return out, nil
}

// FileView is operator-visible metadata for one sealed file transfer (DEVICE-EXCHANGE 1.36 item HW).
// Never includes the box, file names, clear sizes, SHA-256 digests, MIME types, or file bytes.
type FileView struct {
	TransferID     string `json:"transferId"`
	Size           int64  `json:"size"`
	StoredAt       string `json:"storedAt"`
	SourceDeviceID string `json:"sourceDeviceId"`
	TargetDeviceID string `json:"targetDeviceId"`
	Stage          string `json:"stage"`
	At             string `json:"at"`
	BoxSize        int    `json:"boxSize"`
}

// ListFiles lists an account's file transfers, oldest first: metadata only (item HW).
func (o *Ops) ListFiles(login string) ([]FileView, error) {
	l, ok := accounts.NormalizeLogin(login)
	if !ok || !o.Accounts.Exists(l) {
		return nil, accounts.ErrNoAccount
	}
	out := []FileView{}
	if o.Files == nil {
		return out, nil
	}
	for _, m := range o.Files.Metas(l) {
		out = append(out, FileView{
			TransferID: m.TransferID, Size: m.Size, StoredAt: m.StoredAt,
			SourceDeviceID: m.SourceDeviceID, TargetDeviceID: m.TargetDeviceID,
			Stage: m.Stage, At: m.At, BoxSize: m.BoxBytes,
		})
	}
	return out, nil
}

// SettingsStandardView is what the operator sees of one stored settings standard (item HA): account, appId,
// formatVersion, version, updatedAt and byte length. Never group ids, setting keys, values or box contents.
type SettingsStandardView struct {
	Account       string `json:"account"`
	AppID         string `json:"appId"`
	FormatVersion int    `json:"formatVersion"`
	Version       int64  `json:"version"`
	UpdatedAt     string `json:"updatedAt"`
	Bytes         int    `json:"bytes"`
}

// ListSettingsStandards returns operator-visible metadata for an account's stored standards (item HA).
func (o *Ops) ListSettingsStandards(login string) ([]SettingsStandardView, error) {
	l, ok := accounts.NormalizeLogin(login)
	if !ok || !o.Accounts.Exists(l) {
		return nil, accounts.ErrNoAccount
	}
	out := []SettingsStandardView{}
	if o.Settings == nil {
		return out, nil
	}
	for _, m := range o.Settings.Metas(l) {
		out = append(out, SettingsStandardView{
			Account:       m.Account,
			AppID:         m.AppID,
			FormatVersion: m.FormatVersion,
			Version:       m.Version,
			UpdatedAt:     m.UpdatedAt,
			Bytes:         m.Bytes,
		})
	}
	return out, nil
}

// DeviceIDOK reports whether s has the form of a deviceId (the CLI checks it before asking).
func DeviceIDOK(s string) bool { return wire.ValidID(s) }

// --- invitations (19 items AP and AQ) ---

// InvitationView is what the operator sees of an invitation: never the plaintext code.
type InvitationView struct {
	CodeHash      string `json:"codeHash"`
	Kind          string `json:"kind"`
	CreatedAt     string `json:"createdAt"`
	ExpectedLogin string `json:"expectedLogin,omitempty"`
	Used          bool   `json:"used"`
	UsedAt        string `json:"usedAt,omitempty"`
	UsedBy        string `json:"usedBy,omitempty"`
}

func invitationView(inv accounts.Invitation) InvitationView {
	return InvitationView{CodeHash: inv.CodeHash, Kind: inv.Kind, CreatedAt: inv.CreatedAt,
		ExpectedLogin: inv.ExpectedLogin, Used: inv.Used, UsedAt: inv.UsedAt, UsedBy: inv.UsedBy}
}

// CreateInvitationResult is returned once upon creation: the code, which the server keeps no copy of.
type CreateInvitationResult struct {
	Code       string         `json:"code"`
	Invitation InvitationView `json:"invitation"`
}

// SharedInvitationView is the status of the shared invitation password.
type SharedInvitationView struct {
	Enabled bool   `json:"enabled"`
	Kind    string `json:"kind,omitempty"`
}

// CreateInvitation creates a one-time invitation of a kind, with the login the operator expects the
// person to take (optional, a hint written into the invitation string as `u`, never enforced).
func (o *Ops) CreateInvitation(kind, expectedLogin string) (CreateInvitationResult, error) {
	code, inv, err := o.Accounts.CreateInvitation(kind, expectedLogin)
	if err != nil {
		return CreateInvitationResult{}, err
	}
	o.Log.State("invitation-created", logx.Text("kind", inv.Kind), logx.Invitation(code))
	return CreateInvitationResult{Code: code, Invitation: invitationView(inv)}, nil
}

// ListInvitations lists all invitations, oldest first.
func (o *Ops) ListInvitations() []InvitationView {
	invs := o.Accounts.ListInvitations()
	out := make([]InvitationView, 0, len(invs))
	for _, inv := range invs {
		out = append(out, invitationView(inv))
	}
	return out
}

// WithdrawInvitation deletes an invitation named by its hash or an unambiguous prefix of it.
func (o *Ops) WithdrawInvitation(codeHashOrPrefix string) (bool, error) {
	ok, err := o.Accounts.WithdrawInvitation(codeHashOrPrefix)
	if err != nil {
		return false, err
	}
	if ok {
		o.Log.State("invitation-withdrawn", logx.Text("hash", shortHash(codeHashOrPrefix)))
	}
	return ok, nil
}

func shortHash(h string) string {
	if len(h) > 8 {
		return h[:8]
	}
	return h
}

// SharedInvitationStatus returns whether the shared invitation password is on and the kind it registers.
func (o *Ops) SharedInvitationStatus() SharedInvitationView {
	enabled, kind := o.Accounts.SharedInvitationStatus()
	return SharedInvitationView{Enabled: enabled, Kind: kind}
}

// SetSharedInvitation sets the shared invitation password (under the policy of 1.2) and the kind it
// registers, or turns it off with an empty password. It touches no account already registered.
func (o *Ops) SetSharedInvitation(pw, kind string) error {
	if err := o.Accounts.SetSharedInvitation(pw, kind); err != nil {
		return err
	}
	if pw == "" {
		o.Log.State("shared-invitation-off")
	} else {
		_, k := o.Accounts.SharedInvitationStatus()
		o.Log.State("shared-invitation-set", logx.Text("kind", k))
	}
	return nil
}

// --- limits (19 item AS) ---

// SetAccountLimits sets the overrides of one account; nil clears them. A limit lowered below what the
// account holds refuses only the next request and trims nothing.
func (o *Ops) SetAccountLimits(login string, lim *accounts.AccountLimits) error {
	l, ok := accounts.NormalizeLogin(login)
	if !ok || !o.Accounts.Exists(l) {
		return accounts.ErrNoAccount
	}
	if err := o.Accounts.SetAccountLimits(l, lim); err != nil {
		return err
	}
	o.Log.State("account-limits-changed", logx.Login(l))
	return nil
}

// PolicyView is the deployment policy and how full it is.
type PolicyView struct {
	MaxAccounts int        `json:"maxAccounts"`
	Accounts    int        `json:"accounts"`
	Defaults    LimitsView `json:"defaults"`
	// Persisted is false when the change was made for this run only (nothing to write it to).
	Persisted bool `json:"persisted"`
}

// PolicyStatus is the policy in force.
func (o *Ops) PolicyStatus() PolicyView {
	p := o.Accounts.Policy()
	return PolicyView{MaxAccounts: p.MaxAccounts, Accounts: o.Accounts.AccountCount(), Defaults: o.limitsView(p.Defaults), Persisted: true}
}

// SetPolicy changes the cap on accounts and the defaults a new account starts with. Members left nil
// stay. It never trims what exists: a cap lowered below the count refuses only the next registration.
func (o *Ops) SetPolicy(maxAccounts *int, defaults *accounts.AccountLimits) (PolicyView, error) {
	cur := o.Accounts.Policy()
	next := cur
	if maxAccounts != nil {
		if *maxAccounts < 1 {
			return PolicyView{}, ErrBadPolicy
		}
		next.MaxAccounts = *maxAccounts
	}
	if err := defaults.Validate(); err != nil {
		return PolicyView{}, ErrBadPolicy
	}
	if defaults != nil {
		if defaults.DevicesPerAccount != nil {
			next.Defaults.Devices = *defaults.DevicesPerAccount
		}
		if defaults.ResourcesPerAccount != nil {
			next.Defaults.Resources = *defaults.ResourcesPerAccount
		}
		if defaults.BroadcastsPerAccount != nil {
			next.Defaults.Broadcasts = *defaults.BroadcastsPerAccount
		}
		if defaults.BroadcastsPerDevice != nil {
			next.Defaults.BroadcastsPerDevice = *defaults.BroadcastsPerDevice
		}
		if defaults.ClipboardMaxBytes != nil {
			next.Defaults.ClipboardBytes = *defaults.ClipboardMaxBytes
		}
		if defaults.NotesPerAccount != nil {
			next.Defaults.Notes = *defaults.NotesPerAccount
		}
		if defaults.NotesMaxBytes != nil {
			next.Defaults.NotesBytes = *defaults.NotesMaxBytes
		}
		if defaults.MarksMaxBytes != nil {
			next.Defaults.MarksBytes = *defaults.MarksMaxBytes
		}
	}
	persisted := true
	if o.SaveLimits != nil {
		if err := o.SaveLimits(next); err != nil {
			return PolicyView{}, err
		}
	} else {
		persisted = false
	}
	o.Accounts.SetPolicy(next)
	o.Log.State("policy-changed", logx.Int("maxAccounts", next.MaxAccounts))
	v := o.PolicyStatus()
	v.Persisted = persisted
	return v, nil
}

// --- grants (19 item AO, 20 item BD) ---

// GrantView is one thing given to a guest account.
type GrantView struct {
	GrantID   string `json:"grantId,omitempty"`
	TargetID  string `json:"targetId"`
	Kind      string `json:"kind"`
	Guest     string `json:"guest"`
	GrantedBy string `json:"grantedBy"`
	GrantedAt string `json:"grantedAt"`
}

func grantView(g accounts.Grant) GrantView {
	return GrantView{GrantID: g.GrantID, TargetID: g.TargetID, Kind: g.Kind, Guest: g.Account, GrantedBy: g.GrantedBy, GrantedAt: g.GrantedAt}
}

// DirectoryGrant is a grant of the accounts store in the shape the directory works with.
func DirectoryGrant(g accounts.Grant) directory.Grant {
	return directory.Grant{
		ID:        g.GrantID,
		Owner:     g.GrantedBy,
		Guest:     g.Account,
		Target:    g.TargetID,
		Broadcast: g.Kind == accounts.GrantBroadcast,
		Link:      g.Kind == accounts.GrantLink,
		ShareID:   g.ShareID,
	}
}

// heldTarget reports ErrNoTarget unless the giving account holds the resource, or the live broadcast, now.
func (o *Ops) heldTarget(owner, targetID, kind string) error {
	switch kind {
	case accounts.GrantResource:
		if _, held := o.Dir.ResourceRecord(owner, targetID); !held {
			return ErrNoTarget
		}
	case accounts.GrantBroadcast:
		if _, _, held := o.Dir.LiveBroadcast(owner, targetID); !held {
			return ErrNoTarget
		}
	}
	return nil
}

// AddGrant gives a resource or a broadcast of a member account to a guest account. The target must be
// held by the giving account right now; the guest is told through its directory stream.
func (o *Ops) AddGrant(owner, targetID, kind, guest string) error {
	ol, ok := accounts.NormalizeLogin(owner)
	if !ok || !o.Accounts.Exists(ol) {
		return accounts.ErrNoAccount
	}
	gl, ok := accounts.NormalizeLogin(guest)
	if !ok || !o.Accounts.Exists(gl) {
		return accounts.ErrNoAccount
	}
	if err := o.heldTarget(ol, targetID, kind); err != nil {
		return err
	}
	if err := o.Accounts.AddGrant(ol, targetID, kind, gl); err != nil {
		return err
	}
	// the store chose the grantId; the directory needs it to name the grant to the guest and to the member
	if g, ok := o.grantOf(ol, targetID, gl); ok {
		o.Dir.GrantAdded(DirectoryGrant(g), nil, false)
	}
	o.Log.State("grant-added", logx.Login(ol), grantTarget(kind, targetID))
	return nil
}

// grantOf finds the grant of one target to one guest that a given account made.
func (o *Ops) grantOf(owner, targetID, guest string) (accounts.Grant, bool) {
	for _, g := range o.Accounts.GrantsOf(owner, targetID) {
		if g.Account == guest {
			return g, true
		}
	}
	return accounts.Grant{}, false
}

// PutGrant is the `grant` of a device (20 item BD, amended by 27 item DJ): the member account `owner`
// gives a resource or a live broadcast to the guest account `guest`, under the grantId the device chose,
// with the payload p - the box, or the clear access or credentials - kept in memory for the guest. A grantId
// the account already holds for the same target and guest replaces the payload of that grant and changes
// nothing else (replaced). The error is one the caller turns into a refusal: ErrNoTarget, ErrNoAccount (an
// account that does not exist), accounts.ErrNotGuest, ErrNotMember, ErrGrantID.
func (o *Ops) PutGrant(owner, grantID, targetID, kind, guest string, p directory.GrantPayload) (replaced bool, err error) {
	ol, ok := accounts.NormalizeLogin(owner)
	if !ok || !o.Accounts.Exists(ol) {
		return false, accounts.ErrNoAccount
	}
	gl, ok := accounts.NormalizeLogin(guest)
	if !ok || !o.Accounts.Exists(gl) {
		return false, accounts.ErrNoAccount
	}
	if err := o.heldTarget(ol, targetID, kind); err != nil {
		return false, err
	}
	g, replaced, err := o.Accounts.PutGrant(ol, grantID, targetID, kind, gl)
	if err != nil {
		return false, err
	}
	o.Dir.GrantAdded(DirectoryGrant(g), &p, replaced)
	if replaced {
		o.Log.State("grant-replaced", logx.Login(ol), grantTarget(kind, targetID))
	} else {
		o.Log.State("grant-added", logx.Login(ol), grantTarget(kind, targetID))
	}
	return replaced, nil
}

// PutLinkGrant is the `grant` of a device for an outsider link with a password (20 item BE): the member
// account `owner` creates or re-registers a link grant on a resource it holds under its own shareId.
func (o *Ops) PutLinkGrant(owner, grantID, targetID, shareID string) (replaced bool, err error) {
	ol, ok := accounts.NormalizeLogin(owner)
	if !ok || !o.Accounts.Exists(ol) {
		return false, accounts.ErrNoAccount
	}
	if err := o.heldTarget(ol, targetID, accounts.GrantResource); err != nil {
		return false, err
	}
	if o.Dir.HasResourceShareID(shareID) {
		return false, accounts.ErrGrantID
	}
	_, replaced, err = o.Accounts.PutLinkGrant(ol, grantID, targetID, shareID)
	if err != nil {
		return false, err
	}
	if replaced {
		o.Log.State("link-grant-replaced", logx.Login(ol), grantTarget(accounts.GrantResource, targetID))
	} else {
		o.Log.State("link-grant-added", logx.Login(ol), grantTarget(accounts.GrantResource, targetID))
	}
	return replaced, nil
}

// RemoveGrantByID is the `ungrant` of a device: any device of the owning account takes a grant back by its
// grantId. An unknown grantId, or one of another account, is accounts.ErrNoGrant and changes nothing.
func (o *Ops) RemoveGrantByID(owner, grantID string) error {
	g, err := o.Accounts.RemoveGrantByID(owner, grantID)
	if err != nil {
		return err
	}
	if g.Kind != accounts.GrantLink {
		o.Dir.GrantRemoved(DirectoryGrant(g), true)
	}
	o.Log.State("grant-removed", logx.Login(g.GrantedBy), grantTarget(g.Kind, g.TargetID))
	return nil
}

// DropTargetGrants takes back every grant of a target that has just left the directory - a resource
// withdrawn, a broadcast ended (20 item BD, item BE). The guests were told with the target's own removal,
// so only the member's own devices are told here.
func (o *Ops) DropTargetGrants(owner, targetID string) {
	for _, g := range o.Accounts.GrantsOf(owner, targetID) {
		if _, err := o.Accounts.RemoveGrantByID(g.GrantedBy, g.GrantID); err != nil {
			continue
		}
		if g.Kind != accounts.GrantLink {
			o.Dir.GrantRemoved(DirectoryGrant(g), false)
		}
		o.Log.State("grant-ended", logx.Login(g.GrantedBy), grantTarget(g.Kind, g.TargetID))
	}
}

// RemoveGrant takes a grant back; the guest is told.
func (o *Ops) RemoveGrant(owner, targetID, guest string) error {
	g, err := o.Accounts.RemoveGrant(owner, targetID, guest)
	if err != nil {
		return err
	}
	o.Dir.GrantRemoved(DirectoryGrant(g), true)
	o.Log.State("grant-removed", logx.Login(g.GrantedBy), grantTarget(g.Kind, g.TargetID))
	return nil
}

// ListGrants lists what a guest account was given (guest set) or what a member account gave (owner set).
func (o *Ops) ListGrants(owner, guest string) []GrantView {
	var src []accounts.Grant
	switch {
	case guest != "":
		src = o.Accounts.GrantsForGuest(guest)
	case owner != "":
		src = o.Accounts.GrantsBy(owner)
	}
	out := make([]GrantView, 0, len(src))
	for _, g := range src {
		out = append(out, grantView(g))
	}
	return out
}

// grantTarget names what a grant gives in a log line, by the hashed form of its id.
func grantTarget(kind, id string) logx.Field {
	if kind == accounts.GrantBroadcast {
		return logx.Broadcast(id)
	}
	return logx.Resource(id)
}

// ListBroadcasts lists active broadcasts under an account (spec 246 Group A).
func (o *Ops) ListBroadcasts(login, deviceID string) []directory.BroadcastView {
	if o.Dir == nil {
		return []directory.BroadcastView{}
	}
	l, ok := accounts.NormalizeLogin(login)
	if !ok {
		return []directory.BroadcastView{}
	}
	return o.Dir.ListBroadcasts(l, deviceID)
}

// EndBroadcast administratively stops an active broadcast (spec 246 Group A).
func (o *Ops) EndBroadcast(login, broadcastID string) error {
	if !o.Live {
		return ErrNotLive
	}
	l, ok := accounts.NormalizeLogin(login)
	if !ok || !o.Accounts.Exists(l) {
		return accounts.ErrNoAccount
	}
	if err := o.Dir.EndBroadcast(l, broadcastID); err != nil {
		return err
	}
	o.Log.State("broadcast-ended-admin", logx.Login(l), logx.Broadcast(broadcastID))
	return nil
}

// ListResources lists published resources of an account (spec 246 Group B).
func (o *Ops) ListResources(login string) []directory.ResourceView {
	if o.Dir == nil {
		return []directory.ResourceView{}
	}
	l, ok := accounts.NormalizeLogin(login)
	if !ok {
		return []directory.ResourceView{}
	}
	return o.Dir.ListResources(l)
}

// UnpublishResource administratively revokes a published resource (spec 246 Group B).
func (o *Ops) UnpublishResource(login, resourceID string) error {
	if !o.Live {
		return ErrNotLive
	}
	l, ok := accounts.NormalizeLogin(login)
	if !ok || !o.Accounts.Exists(l) {
		return accounts.ErrNoAccount
	}
	if err := o.Dir.UnpublishResource(l, resourceID); err != nil {
		return err
	}
	o.Log.State("resource-unpublished-admin", logx.Login(l), logx.Resource(resourceID))
	return nil
}

// GetClipboardInfo inspects an account's clipboard slot metadata (spec 246 Group C).
func (o *Ops) GetClipboardInfo(login string) (*clipboard.ClipboardSlotView, error) {
	if !o.Live || o.Clipboard == nil {
		return &clipboard.ClipboardSlotView{Present: false}, nil
	}
	l, ok := accounts.NormalizeLogin(login)
	if !ok || !o.Accounts.Exists(l) {
		return nil, accounts.ErrNoAccount
	}
	return o.Clipboard.Info(l), nil
}

// EraseClipboard clears an account's clipboard slot (spec 246 Group C).
func (o *Ops) EraseClipboard(login string) error {
	if !o.Live || o.Clipboard == nil {
		return nil
	}
	l, ok := accounts.NormalizeLogin(login)
	if !ok || !o.Accounts.Exists(l) {
		return accounts.ErrNoAccount
	}
	o.Clipboard.Erase(l)
	o.Log.State("clipboard-erased", logx.Login(l))
	return nil
}

// ListAudit returns recent administrative audit events and active admin sessions (spec 246 Group D).
func (o *Ops) ListAudit() AdminAuditView {
	if o.Audit != nil {
		return o.Audit.View()
	}
	return AdminAuditView{
		ActiveSessions: []AdminSessionView{},
		Records:        []AdminAuditRecord{},
	}
}
