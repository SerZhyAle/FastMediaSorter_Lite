package rendezvous

import (
	"io"
	"sync"
	"sync/atomic"
	"time"

	"fms/exchange-server/internal/accounts"
	"fms/exchange-server/internal/admin"
	"fms/exchange-server/internal/cast"
	"fms/exchange-server/internal/circle"
	"fms/exchange-server/internal/clipboard"
	"fms/exchange-server/internal/directory"
	"fms/exchange-server/internal/files"
	"fms/exchange-server/internal/limits"
	"fms/exchange-server/internal/logx"
	"fms/exchange-server/internal/marks"
	"fms/exchange-server/internal/notes"
	"fms/exchange-server/internal/ports"
	"fms/exchange-server/internal/settings"
	"fms/exchange-server/internal/tickets"
	"fms/exchange-server/internal/tunnel"
	"fms/exchange-server/internal/wire"
)

// Features says which optional capabilities of `welcome.features` this build really implements
// (ticket 161 T-4: the list is driven by what is built, never claimed). Directory and pairing are
// always there; tunnel is there when the server knows its public endpoint (the URLs a producer
// builds cannot exist without it); relay is there when a RelayHandler is set, cast when the flag is -
// the last two arrive with tickets 165 and 166. Sealed is `sealed` (27 item DP, ticket 234): the server
// keeps and delivers the device key, the sealed access, the boxes, `devices` in `grants`, the replacing
// `grant` and the clipboard kind `sealed` - all of them together, which is why one flag stands for them.
type Features struct {
	Cast     bool
	Sealed   bool
	Schedule bool
	// Command is the remote command relay (DEVICE-EXCHANGE 1.18 item GC, ticket FMSWIN-0373). Listed only
	// with Sealed, like Schedule.
	Command bool
	// StreamMarks lists `stream-marks` (STREAM-MARKS-SYNC rule 30, ticket FMSWIN-1218), only with Sealed.
	// A server switches it on only after DEVICE-EXCHANGE accepts the carrier proposal of 2026-12-24.
	StreamMarks bool
	// RelayListenerCount lists `relay-listener-count` (DEVICE-EXCHANGE 1.58 item KA, FMSWIN-1541) when a relay is active.
	RelayListenerCount bool
}

// EngineConfig is everything the real Backend needs.
type EngineConfig struct {
	Params   Params
	Accounts *accounts.Store
	Dir      *directory.Dir
	// Pool is the third-party port pool; nil means a port request is `port-unavailable`.
	Pool     *ports.Pool
	Verifier *limits.Verifier
	// Limiter is the per-client-address limiter the Server also holds; LoginLimiter keeps the buckets
	// that are keyed by a login, an account or a device (a second table, so a stranger cycling logins
	// cannot push real addresses out of the first).
	Limiter      *limits.Limiter
	LoginLimiter *limits.Limiter
	Log          *logx.Logger
	// Audit is the local operational audit of spec 247 (DEVICE-EXCHANGE 1.5 section C): nil discards.
	Audit *logx.Audit
	Now   func() time.Time
	// PublicEndpoint is the host:port every client reaches the server by, announced in `welcome`.
	PublicEndpoint string
	ServerVersion  string
	Features       Features
	// Relay is ticket 165's handler; nil until it is built.
	Relay RelayHandler
	// Rand is the source of tunnel ids; nil is the system's generator (the vector generator of
	// ticket 205 injects a seeded one).
	Rand io.Reader
	// Settings is the store of the application settings standards (DEVICE-EXCHANGE 1.12, ticket L0296).
	// Nil: the server does not list `settings` and ignores the frames, as 7.1 says of an unknown type.
	Settings *settings.Store
	// Notes is the store of the notes of every account (DEVICE-EXCHANGE 1.13, ticket L0321). Nil: the server
	// does not list `notes` and ignores the frames, as 7.1 says of an unknown type. The feature is listed only
	// when Features.Sealed is listed too (a note is a box): a store without it is as good as no store.
	Notes *notes.Store
	// Marks is the stream-marks store (STREAM-MARKS-SYNC rule 31). It is erased with a device and an account
	// whether or not the feature is listed.
	Marks *marks.Store
	// MarksPageRecords caps the records of one `marks_changes` (0: the frame limit alone); tests only.
	MarksPageRecords int
	// Tickets is the store of the sealed ticket packets (DEVICE-EXCHANGE 1.21, ticket FMSWIN-0389). Nil: the
	// server does not list `tickets` and ignores the frames, as 7.1 says of an unknown type. The feature is
	// listed only when Features.Sealed is listed too (a packet is a sealed box): a store without it is as good as
	// no store.
	Tickets *tickets.Store
	// Files is the store of targeted sealed file transfers (DEVICE-EXCHANGE 1.36, FMSWIN-0801). Nil: the
	// server does not list `files` and ignores the frames per 7.1. Listed only together with Features.Sealed.
	Files *files.Store
	// Circle is the store of opaque personal-access-circle boxes (DEVICE-EXCHANGE 1.43 item IV). Nil: the
	// server does not list `circle` and ignores the frames per 7.1. Listed only together with Features.Sealed.
	Circle *circle.Store
	// Faults is an opt-in fault-injection seam for developer conformance tools. Production servers keep it nil.
	Faults FaultHooks
}

// Engine is the real Backend: accounts and enrollment (162), the directory and presence (163),
// tunnels and the third-party port (164).
type Engine struct {
	cfg EngineConfig
	p   Params
	now func() time.Time
	ops *admin.Ops

	tunnels *tunnel.Table
	cast    *cast.Table
	book    *portBook
	closing chan struct{}
	// sweepMu is held for a whole Sweep, so Close returns only after a sweep in flight has finished
	// writing, and no sweep starts writing after Close.
	sweepMu sync.Mutex
	// clip is the clipboard slot of every account (ticket 229): memory only, one value plus at
	// most one upload in flight per account.
	clip      *clipboard.Table
	circleSAS *circleSASLimiter

	authSeq atomic.Uint64
	// ctlMu serializes Control stream admission (hasNewerCtl + Dir.Online + registerCtl) so an
	// older silent stream timing out cannot race past a newer stream taking the control slot.
	ctlMu      sync.Mutex
	connectLog *connectLogLimiter

	mu      sync.Mutex
	ctl     map[string]*ctlEntry            // control streams by deviceId, for their keepalive windows
	ctlSeq  map[string]uint64               // highest AuthSeq that has entered Control per deviceId
	streams map[string]map[*Stream]struct{} // every authenticated stream by deviceId, for a revoke
	closed  bool
}

type ctlEntry struct {
	cs       *ControlStream
	interval time.Duration
	deadline time.Time
}

// NewEngine wires the directory's hooks and port granter to the engine and returns it.
func NewEngine(cfg EngineConfig) *Engine {
	if cfg.Now == nil {
		cfg.Now = time.Now
	}
	e := &Engine{cfg: cfg, p: cfg.Params, now: cfg.Now, tunnels: tunnel.NewTable(), closing: make(chan struct{}),
		cast:       cast.New(cfg.Now, cfg.Params.CastTimeout, cfg.Params.CastPerAccount),
		clip:       clipboard.NewTable(cfg.Now, cfg.Rand),
		circleSAS:  newCircleSASLimiter(),
		connectLog: newConnectLogLimiter(),
		ctl:        map[string]*ctlEntry{},
		ctlSeq:     map[string]uint64{},
		streams:    map[string]map[*Stream]struct{}{}}
	e.ops = &admin.Ops{Accounts: cfg.Accounts, Dir: cfg.Dir, Log: cfg.Log, Live: true, Clipboard: e.clip, Settings: cfg.Settings, Notes: cfg.Notes, Marks: cfg.Marks, MarksListed: cfg.Features.StreamMarks, Tickets: cfg.Tickets, Files: cfg.Files, Circle: cfg.Circle, Sealed: cfg.Features.Sealed,
		Version: cfg.ServerVersion, Audit: admin.NewAuditTracker(), AuditLog: cfg.Audit}
	if cfg.Rand != nil {
		e.tunnels.SetRand(cfg.Rand)
	}
	if b, ok := cfg.Relay.(interface{ bind(*Engine) }); ok {
		b.bind(e)
	}
	e.book = newPortBook(e)
	if cfg.Pool != nil {
		cfg.Dir.SetPorts(e.book)
	} else {
		cfg.Dir.SetPorts(nil)
	}
	dirHooks := directory.Hooks{
		ResourceGone:     e.resourceGone,
		BroadcastGone:    e.broadcastGone,
		CloseDevice:      e.closeDevice,
		GrantTargetGone:  e.grantTargetGone,
		BroadcastRemoved: e.broadcastRemoved,
	}
	if pf, ok := cfg.Faults.(DirectoryPushFaultHooks); ok {
		dirHooks.BeforePush = pf.BeforeDirectoryPush
	}
	cfg.Dir.SetHooks(dirHooks)
	// what members gave to guests, and the limits of each account (19 items AO and AS): both are the
	// accounts store's to say, and both are asked under the directory's lock, so neither calls back
	cfg.Dir.SetGrants(grantSource{cfg.Accounts})
	cfg.Dir.SetListeners(e.broadcastListeners)
	cfg.Dir.SetCapsFor(func(account string) directory.Caps {
		l := cfg.Accounts.LimitsFor(account)
		return directory.Caps{ResourcesPerAccount: l.Resources, BroadcastsPerAccount: l.Broadcasts, BroadcastsPerDevice: l.BroadcastsPerDevice}
	})
	return e
}

// grantSource gives the directory the accounts store's grants in the directory's own shape.
type grantSource struct{ s *accounts.Store }

func (g grantSource) GrantsTo(guest string) []directory.Grant {
	return directoryGrants(g.s.GrantsForGuest(guest))
}

func (g grantSource) GrantsBy(owner string) []directory.Grant {
	return directoryGrants(g.s.GrantsBy(owner))
}

func (g grantSource) GrantsOf(owner, target string) []directory.Grant {
	return directoryGrants(g.s.GrantsOf(owner, target))
}

func (g grantSource) GrantByShareID(shareID string) (directory.Grant, bool) {
	gr, ok := g.s.GrantByShareID(shareID)
	if !ok {
		return directory.Grant{}, false
	}
	return admin.DirectoryGrant(gr), true
}

func directoryGrants(in []accounts.Grant) []directory.Grant {
	out := make([]directory.Grant, 0, len(in))
	for _, x := range in {
		out = append(out, admin.DirectoryGrant(x))
	}
	return out
}

// Ops are the operator's operations over this engine's stores, for the admin channel.
func (e *Engine) Ops() *admin.Ops { return e.ops }

// audit writes one [AUDIT] event of the device path (spec 247): the actor is an authenticated
// account/device, the transport of every device stream is TLS. Nil-safe like the audit itself.
func (e *Engine) audit(ev logx.AuditEvent) {
	if e.cfg.Audit == nil {
		return
	}
	if ev.Transport == "" {
		ev.Transport = "TLS-stream"
	}
	if ev.Status == "" {
		ev.Status = logx.AuditStatusOK
	}
	e.cfg.Audit.Record(ev)
}

// auditSession fills the identity members of an event from a session.
func auditSession(ev *logx.AuditEvent, sess *Session) {
	if sess == nil {
		return
	}
	ev.Actor, ev.Device, ev.DeviceName = sess.Account, sess.DeviceID, sess.DeviceName
	if sess.Product != "" {
		ev.Product = sess.Product
		if sess.ProductVersion != "" {
			ev.Product += "/" + sess.ProductVersion
		}
	}
}

// Tunnels is the number of tunnels, pending or bridged (a count, never a list).
func (e *Engine) Tunnels() int { return e.tunnels.Total() }

// features is the `welcome.features` list in the order of the contract (7.2, 22 item BV).
func (e *Engine) features() []string {
	out := []string{"directory"}
	if e.cfg.PublicEndpoint != "" {
		out = append(out, "tunnel")
		if e.cfg.Relay != nil {
			out = append(out, "relay")
		}
	}
	if e.cfg.Features.Cast {
		out = append(out, "cast")
	}
	out = append(out, "pairing", "clipboard")
	if e.cfg.Features.Sealed {
		out = append(out, wire.FeatureSealed)
	}
	if e.cfg.Settings != nil {
		out = append(out, wire.FeatureSettings)
		if e.settingsSealedListed() {
			out = append(out, wire.FeatureSettingsSealed)
		}
	}
	if e.notesListed() {
		out = append(out, wire.FeatureNotes) // after settings (ticket L0321 Assumed 8)
	}
	if e.marksListed() {
		out = append(out, wire.FeatureStreamMarks)
	}
	if e.scheduleListed() {
		out = append(out, wire.FeatureSchedule)
	}
	if e.commandListed() {
		out = append(out, wire.FeatureCommand)
	}
	if e.ticketsListed() {
		out = append(out, wire.FeatureTickets)
	}
	if e.filesListed() {
		out = append(out, wire.FeatureFiles, wire.FeatureFileResume)
	}
	if e.circleListed() {
		out = append(out, wire.FeatureCircle)
	}
	if e.relayListenerCountListed() {
		out = append(out, wire.FeatureRelayListenerCount)
	}
	return out
}

func (e *Engine) relayListenerCountListed() bool {
	return e.cfg.PublicEndpoint != "" && e.cfg.Relay != nil && e.cfg.Features.RelayListenerCount
}

func (e *Engine) circleListed() bool {
	return e.cfg.Circle != nil && e.cfg.Features.Sealed
}

func (e *Engine) settingsSealedListed() bool {
	return e.cfg.Settings != nil && e.cfg.Features.Sealed
}

func (e *Engine) scheduleListed() bool {
	return e.cfg.Features.Schedule && e.cfg.Features.Sealed
}

func (e *Engine) commandListed() bool {
	return e.cfg.Features.Command && e.cfg.Features.Sealed
}

// Clipboard is the engine's clipboard table (ticket 229), for the tests that count its bytes and
// for a test that wants a value erased the way the operator's removal does.
func (e *Engine) Clipboard() *clipboard.Table { return e.clip }

// --- hooks of the directory ---

func (e *Engine) resourceGone(account, resourceID, deviceID string) {
	e.tunnels.AbortKey(tunnel.ResourceKey(account, resourceID))
	e.cfg.Log.State("resource-gone", logx.Login(account), logx.Resource(resourceID), logx.Device(deviceID))
}

func (e *Engine) broadcastGone(account, broadcastID, deviceID string) {
	e.tunnels.AbortKey(tunnel.BroadcastKey(broadcastID))
	if e.cfg.Relay != nil {
		e.cfg.Relay.End(broadcastID) // every listener's body ends cleanly, the ring is dropped
	}
	e.cast.DropBroadcast(broadcastID)
	e.cfg.Log.State("broadcast-ended", logx.Login(account), logx.Broadcast(broadcastID), logx.Device(deviceID))
}

// broadcastRemoved logs how a broadcast's removal was fanned out (ticket 271): why it ended, the revision
// of the `changed` that carried `removals.broadcastIds`, and how many control streams took it. Counts and
// hashed ids only.
func (e *Engine) broadcastRemoved(account string, r directory.BroadcastRemoval) {
	e.cfg.Log.State("broadcast-removal-pushed", logx.Login(account), logx.Broadcast(r.BroadcastID), logx.Device(r.DeviceID),
		logx.Text("why", r.Why), logx.Int("revision", int(r.Revision)), logx.Int("subscribers", r.Subscribers),
		logx.Int("queued", r.Queued), logx.Int("dropped", r.Dropped), logx.Int("guest-queued", r.GuestQueued))
}

// closeDevice ends every stream of a device, its control stream and its data streams, and its
// tunnels: a revoked or re-enrolled device must not keep any connection the old token opened.
func (e *Engine) closeDevice(deviceID string, reply directory.Sink) {
	e.mu.Lock()
	var sts []*Stream
	keep, _ := reply.(*ControlStream)
	for st := range e.streams[deviceID] {
		if keep != nil && st == keep.st {
			delete(e.streams[deviceID], st)
			continue
		}
		sts = append(sts, st)
	}
	delete(e.ctl, deviceID)
	delete(e.ctlSeq, deviceID)
	e.mu.Unlock()
	e.tunnels.AbortDevice(deviceID)
	for _, st := range sts {
		st.Abort()
	}
}

// track remembers an authenticated stream of a device until it closes.
func (e *Engine) track(deviceID string, st *Stream) {
	e.mu.Lock()
	m := e.streams[deviceID]
	if m == nil {
		m = map[*Stream]struct{}{}
		e.streams[deviceID] = m
	}
	m[st] = struct{}{}
	e.mu.Unlock()
	st.OnClose(func() {
		e.mu.Lock()
		if m := e.streams[deviceID]; m != nil {
			delete(m, st)
			if len(m) == 0 {
				delete(e.streams, deviceID)
			}
		}
		e.mu.Unlock()
	})
}

// --- keepalive windows (7.3) ---

func (e *Engine) registerCtl(cs *ControlStream, interval time.Duration, since time.Time) {
	if since.IsZero() {
		since = e.now()
	}
	e.mu.Lock()
	if cs.sess.AuthSeq > e.ctlSeq[cs.sess.DeviceID] {
		e.ctlSeq[cs.sess.DeviceID] = cs.sess.AuthSeq
	}
	e.ctl[cs.sess.DeviceID] = &ctlEntry{cs: cs, interval: interval, deadline: since.Add(interval * time.Duration(e.p.WindowMultiplier))}
	e.mu.Unlock()
}

// hasNewerCtl reports whether a stream authenticated after seq has already taken this device's
// control slot, so an older silent stream must close instead of displacing it.
func (e *Engine) hasNewerCtl(deviceID string, seq uint64) bool {
	if seq == 0 {
		return false
	}
	e.mu.Lock()
	newer := e.ctlSeq[deviceID] > seq
	e.mu.Unlock()
	return newer
}

// touchCtl extends the window of a control stream that sent an envelope.
func (e *Engine) touchCtl(cs *ControlStream) {
	cs.heard.Store(e.now().UnixNano())
	e.mu.Lock()
	if en := e.ctl[cs.sess.DeviceID]; en != nil && en.cs == cs {
		en.deadline = e.now().Add(en.interval * time.Duration(e.p.WindowMultiplier))
	}
	e.mu.Unlock()
}

func (e *Engine) dropCtl(cs *ControlStream) {
	e.mu.Lock()
	if en := e.ctl[cs.sess.DeviceID]; en != nil && en.cs == cs {
		delete(e.ctl, cs.sess.DeviceID)
	}
	e.mu.Unlock()
}

// Sweep takes a device offline when its keepalive window has passed (its control stream is closed,
// and the loop that was reading it does the rest), forgets expired tombstones and pairing codes, and
// writes what is due to disk.
func (e *Engine) Sweep(now time.Time) {
	e.sweepMu.Lock()
	defer e.sweepMu.Unlock()
	e.mu.Lock()
	closed := e.closed
	e.mu.Unlock()
	if closed {
		return // Close has written what was in memory; nothing writes after it
	}
	e.expireCasts()
	var dead []*ControlStream
	e.mu.Lock()
	for id, en := range e.ctl {
		if now.After(en.deadline) {
			dead = append(dead, en.cs)
			delete(e.ctl, id)
		}
	}
	e.mu.Unlock()
	for _, cs := range dead {
		if cs.finalReply.Load() {
			continue
		}
		e.cfg.Log.Info("keepalive-expired", logx.Device(cs.sess.DeviceID))
		cs.abort()
	}
	if err := e.cfg.Accounts.Sweep(now); err != nil {
		e.cfg.Log.Error("store-write-failed", logx.Text("store", "devices"), logx.Text("error", err.Error()))
	}
	if err := e.cfg.Dir.Persist(now); err != nil {
		e.cfg.Log.Error("store-write-failed", logx.Text("store", "directory"), logx.Text("error", err.Error()))
	}
	e.sweepNotes(now)
	e.sweepTickets(now)
	e.sweepFiles(now)
	e.sweepCircle(now)
	for _, s := range e.connectLog.Sweep(now) {
		e.emitConnectSummary(s)
	}
}

// Close ends every tunnel and releases every port, and writes what is only in memory.
func (e *Engine) Close() {
	e.mu.Lock()
	if e.closed {
		e.mu.Unlock()
		return
	}
	e.closed = true
	close(e.closing)
	e.mu.Unlock()
	// a sweep already under way finishes its writes first; a later one sees closed and does nothing
	e.sweepMu.Lock()
	e.sweepMu.Unlock() //nolint:staticcheck // an empty critical section: waiting is the point
	if e.cfg.Relay != nil {
		e.cfg.Relay.Close()
	}
	e.tunnels.AbortAll()
	e.book.releaseAll()
	for _, s := range e.connectLog.FlushAll() {
		e.emitConnectSummary(s)
	}
	if err := e.cfg.Dir.Flush(); err != nil {
		e.cfg.Log.Error("store-write-failed", logx.Text("store", "directory"), logx.Text("error", err.Error()))
	}
	if err := e.cfg.Accounts.Flush(); err != nil {
		e.cfg.Log.Error("store-write-failed", logx.Text("store", "devices"), logx.Text("error", err.Error()))
	}
}

// Pacer returns the pacer of password checks.
func (e *Engine) Pacer() *accounts.Pacer { return e.cfg.Accounts.Pacer() }

// Verifier returns the concurrency-bounded password verifier.
func (e *Engine) Verifier() *limits.Verifier { return e.cfg.Verifier }
