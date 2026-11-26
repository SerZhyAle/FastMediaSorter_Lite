package rendezvous

import (
	"crypto/sha256"
	"encoding/hex"
	"encoding/json"
	"errors"
	"math"
	"slices"
	"sync"
	"time"

	"fms/exchange-server/internal/logx"
	"fms/exchange-server/internal/tickets"
	"fms/exchange-server/internal/wire"
)

// This file is ticket FMSWIN-0389: the sealed ticket channel, DEVICE-EXCHANGE 1.21 (items GI to GO and GQ to GS). A
// sender puts the sealed bytes of a packet on a data stream (`ticket-put`, answered `ticket-ready` and, after exactly
// `size` raw bytes, `ticket-stored`); a receiver - a device that declared the role `ticket-inbox` - lists on its control
// stream, fetches on a data stream (`ticket-get`), acknowledges and answers with a verdict; the sender asks for the
// stage of its packets and for the receiver's project list. The hint `ticket-arrived` tells the receivers that a
// packet was stored.
//
// The server never opens a box (item DQ): a packet's box and a verdict are the bytes they came with, measured as they
// are written (item GS) and never logged, audited or put into an error text. A log line names a packet as the first 8
// hex characters of the SHA-256 of its packetId (item GL) - never the packetId, a box, a segment or a byte.

// ticketsListed reports whether this server lists `tickets` (item GI): it holds the store and `sealed` is listed,
// because a packet is a sealed box. The feature list, the two data streams and the control frames all ask this one
// question; a server that does not list the feature ignores its frames as it ignores any unknown type (7.1).
func (e *Engine) ticketsListed() bool { return e.cfg.Tickets != nil && e.cfg.Features.Sealed }

// ticketTag names a packet for the log: the first 8 hex characters of the SHA-256 of its packetId (item GL).
func ticketTag(packetID string) string {
	sum := sha256.Sum256([]byte(packetID))
	return hex.EncodeToString(sum[:4])
}

// ticketField is the one way a log line names a packet.
func ticketField(packetID string) logx.Field { return logx.Text("packet", ticketTag(packetID)) }

// ticketLimits resolves the three limits of item GI for an account (the deployment's numbers; no per-account override).
func (e *Engine) ticketLimits(account string) tickets.Limits {
	l := e.cfg.Accounts.LimitsFor(account)
	return tickets.Limits{MaxBytes: l.TicketBytes, MaxPackets: l.TicketsPerAccount, MaxAccountBytes: l.TicketBytesPerAccount}
}

// isTicketReceiver reports whether a device declared the role `ticket-inbox` (item GI). Unlike the notes role it is a
// gate: the receiver's frames need it.
func (e *Engine) isTicketReceiver(account, deviceID string) bool {
	d, ok := e.cfg.Accounts.Device(account, deviceID)
	return ok && slices.Contains(d.Roles, wire.RoleTicketInbox)
}

// hasTicketReceiver reports whether the entry has a device that declared the role and still holds a valid token
// (item GK: `no-receiver`). A device signed out by a password change is not a receiver until it signs in again.
func (e *Engine) hasTicketReceiver(account string) bool {
	for _, d := range e.cfg.Accounts.Devices(account) {
		if d.SignedOutAt == "" && slices.Contains(d.Roles, wire.RoleTicketInbox) {
			return true
		}
	}
	return false
}

// ticketAccountGone is the check that follows a write of the ticket store (a packet or a project box): the account
// may have been removed, or made a guest, while the write ran. Its tickets were erased BEFORE the write, and a write
// that outlives the erasure would leave a ledger behind (a later account of the same login would inherit it; a guest
// would keep a packet), so what was written is erased and the caller answers as for a guest.
func (e *Engine) ticketAccountGone(account string) bool {
	if e.cfg.Accounts.Exists(account) && !e.cfg.Accounts.IsGuest(account) {
		return false
	}
	if _, err := e.cfg.Tickets.Erase(account); err != nil {
		e.cfg.Log.Error("tickets-erase-failed", logx.Login(account))
	}
	return true
}

// ticketStoreWhy is the text a store failure may put into the log: a file system error names a path and an
// operation, nothing of a packet. Any other error says only that the store failed.
func ticketStoreWhy(err error) string { return notesStoreWhy(err) }

// ticketPutRefusal maps a refusal of the store to a put to its reason and the word the log gets (item GK).
func ticketPutRefusal(err error) (wire.Reason, string) {
	switch {
	case errors.Is(err, tickets.ErrLimitReached):
		return wire.ReasonLimitReached, "limits"
	case errors.Is(err, tickets.ErrCapacity):
		return wire.ReasonCapacity, "capacity"
	case errors.Is(err, tickets.ErrDuplicate):
		return wire.ReasonDuplicate, "duplicate"
	}
	return wire.ReasonUnavailable, "store"
}

// ticketDeliverable reports whether a packet with this box can be delivered whole: the `ticket-queue` frame that lists
// it alone and the `ticket-data` frame that opens its fetch both fit MaxFrameAuth, measured at their widest (item GS:
// a server never accepts what it could not deliver). Item GJ and item DH bound a conforming box far below this, so a
// conforming sender never meets the test; it only keeps one oversized box from making every listing of the account
// fail.
func ticketDeliverable(packetID, source string, box json.RawMessage) bool {
	q, err := wire.Encode(&wire.TicketQueue{Records: []wire.TicketRecord{{PacketID: packetID, Size: math.MaxInt64,
		StoredAt: notesWidestTime, SourceDeviceID: source, Box: box}}, More: false})
	if err != nil || len(q) > wire.MaxFrameAuth {
		return false
	}
	d, err := wire.Encode(&wire.TicketData{PacketID: packetID, Size: math.MaxInt64, Box: box})
	return err == nil && len(d) <= wire.MaxFrameAuth
}

// --- ticket-put, a data stream (item GK) ---

// TicketPut serves a sender's data stream. It owns the stream. The order of the checks is the contract's, so two
// servers answer alike: a guest (`not-permitted`), the frame (the wire layer checked its members; a box that could not
// be delivered is `limit-reached` here), the limits (`limit-reached` for a box above wire.MaxTicketBoxBytes, for a size
// above `ticketBytes` and for either account limit; `capacity` for the server-wide byte bound and for the server's
// working bound on the records of the account, tickets.MaxRecordsPerAccount, of every stage), `no-receiver`,
// `duplicate`. A refusal stores nothing. Exactly `size` raw bytes follow `ticket-ready`; the packet is stored, and
// `ticket-stored` answered, once the last one has arrived. A stream that ends short, sits idle for the window, or
// takes longer than the whole put may (Params.TicketPutBase, TicketPutRate and TicketPutMax) leaves nothing behind.
func (e *Engine) TicketPut(st *Stream, sess *Session, m *wire.TicketPut) {
	defer st.Close()
	if !e.ticketsListed() {
		return // `tickets` is not in features: ignored like an unknown type (item GI, 7.1)
	}
	acct, dev := sess.Account, sess.DeviceID
	pkt := ticketField(m.PacketID)
	status := logx.AuditRefusal("incomplete")
	defer func() {
		ev := logx.AuditEvent{Op: "ticket.put", Remote: st.raw.RemoteAddr().String(), Transport: st.Transport(), Target: acct, Status: status, Details: "ticket channel"}
		auditSession(&ev, sess)
		e.audit(ev)
	}()
	refused := func(r wire.Reason, why string) {
		status = logx.AuditRefusal(string(r))
		e.cfg.Log.Info("ticket-put-refused", logx.Device(dev), logx.Login(acct), pkt,
			logx.Text("reason", string(r)), logx.Text("why", why))
		_ = st.Send(wire.Refuse(r))
	}

	unlock := e.ops.LockAccountUse()
	if st.aborted.Load() || !e.cfg.Accounts.Exists(acct) {
		unlock()
		return
	}
	// 1. a guest announces nothing
	if e.cfg.Accounts.IsGuest(acct) {
		unlock()
		refused(wire.ReasonNotPermitted, "guest")
		return
	}
	// 2. the frame members were checked by the wire layer; a box the listing could not carry is refused here
	if !ticketDeliverable(m.PacketID, dev, m.Box) {
		unlock()
		refused(wire.ReasonLimitReached, "box")
		return
	}
	// 3. the limits, on the box and on the declared size, before a byte flows. The box a packet carries stays in memory
	// and on disk until the retention ends, at every stage, so it has a bound of its own (S1): the widest conforming box
	// of items GJ and DH, with room for white space.
	if len(m.Box) > wire.MaxTicketBoxBytes {
		unlock()
		refused(wire.ReasonLimitReached, "box-size")
		return
	}
	lim := e.ticketLimits(acct)
	if err := e.cfg.Tickets.Check(acct, m.PacketID, m.Size, lim); err != nil {
		unlock()
		r, why := ticketPutRefusal(err)
		refused(r, why)
		return
	}
	// 4. the entry has a device that takes tickets
	if !e.hasTicketReceiver(acct) {
		unlock()
		refused(wire.ReasonNoReceiver, "no-receiver")
		return
	}
	// 5. the packet was acknowledged already (the limits are asked again under the store's lock, with the reservation)
	p, err := e.cfg.Tickets.Begin(acct, dev, m.PacketID, m.Size, m.Box, lim)
	unlock()
	if err != nil {
		r, why := ticketPutRefusal(err)
		if r == wire.ReasonUnavailable {
			e.cfg.Log.Error("ticket-put-failed", logx.Device(dev), logx.Login(acct), pkt, logx.Text("error", ticketStoreWhy(err)))
		}
		refused(r, why)
		return
	}
	defer p.Abort() // a no-op after Commit; every other way out of here drops the bytes and the reservation

	e.cfg.Log.Info("ticket-put-ready", logx.Device(dev), logx.Login(acct), pkt, logx.Text("size", sizeClass(m.Size)))
	if err := st.Send(&wire.TicketReady{}); err != nil {
		return
	}

	// exactly Size raw bytes, in pieces of any size (item GK: no frames, no chunk headers)
	conn := st.Conn()
	buf := make([]byte, clipChunk)
	got := int64(0)
	// The idle window is re-armed by every read, so on its own it lets a sender that trickles hold its reservation (and
	// the server-wide capacity) for ever; the put as a whole has a deadline too, in proportion to its size (S3).
	var whole time.Time
	if w := e.p.ticketPutWindow(m.Size); w > 0 {
		whole = time.Now().Add(w)
	}
	for got < m.Size {
		want := m.Size - got
		if want < int64(len(buf)) {
			buf = buf[:want]
		}
		next := time.Now().Add(e.p.ClipboardIdle)
		if !whole.IsZero() && whole.Before(next) {
			next = whole
		}
		_ = conn.SetReadDeadline(next)
		n, rerr := conn.Read(buf)
		if n > 0 {
			if _, werr := p.Write(buf[:n]); werr != nil {
				e.cfg.Log.Error("ticket-put-failed", logx.Device(dev), logx.Login(acct), pkt, logx.Text("error", ticketStoreWhy(werr)))
				refused(wire.ReasonUnavailable, "store")
				return
			}
			got += int64(n)
		}
		if rerr != nil && got < m.Size {
			// closed before size bytes, no byte for the idle window, or the whole put took too long: everything it
			// carried is dropped (item GK), and the deferred Abort frees the reservation
			why := putDropWhy(rerr)
			if why == "idle" && !whole.IsZero() && !time.Now().Before(whole) {
				why = "deadline"
			}
			e.cfg.Log.Info("ticket-put-dropped", logx.Device(dev), logx.Login(acct), pkt,
				logx.Text("why", why), logx.Text("size", sizeClass(got)))
			_ = st.Send(wire.Refuse(wire.ReasonUnavailable)) // best effort: the sender may be gone
			return
		}
	}
	_ = conn.SetReadDeadline(time.Time{})

	// The bytes are made durable (fsync of up to 210 MiB) BEFORE the use lock is taken (S2): the removal of any account
	// waits for the write lock, and a waiting writer holds every later reader - every control frame of every device -
	// back until the readers it found have left. Under the lock the commit is a rename and a record write.
	if err := p.Flush(); err != nil {
		e.cfg.Log.Error("ticket-put-failed", logx.Device(dev), logx.Login(acct), pkt, logx.Text("error", ticketStoreWhy(err)))
		refused(wire.ReasonUnavailable, "store")
		return
	}

	// The packet is stored only while the account is still a member: a removal drains the account's users first, so
	// the commit runs under the use lock and after a check; a conversion to guest takes no lock, so what it left is
	// looked for once more after the write.
	unlock = e.ops.LockAccountUse()
	if st.aborted.Load() {
		unlock()
		return
	}
	if !e.cfg.Accounts.Exists(acct) || e.cfg.Accounts.IsGuest(acct) {
		unlock()
		refused(wire.ReasonNotPermitted, "account-changed")
		return
	}
	at, err := p.Commit()
	gone := err == nil && e.ticketAccountGone(acct)
	unlock()
	switch {
	case err != nil:
		r, why := ticketPutRefusal(err)
		if r == wire.ReasonUnavailable {
			e.cfg.Log.Error("ticket-put-failed", logx.Device(dev), logx.Login(acct), pkt, logx.Text("error", ticketStoreWhy(err)))
		}
		refused(r, why)
		return
	case gone:
		refused(wire.ReasonNotPermitted, "account-changed")
		return
	}
	status = logx.AuditStatusOK
	e.cfg.Log.Info("ticket-stored", logx.Device(dev), logx.Login(acct), pkt, logx.Text("size", sizeClass(m.Size)))
	_ = st.Send(&wire.TicketStored{PacketID: m.PacketID, StoredAt: wire.FormatTime(at)})
	queued, skipped := e.pushTicketArrived(acct)
	e.cfg.Log.Info("ticket-arrived-pushed", logx.Device(dev), logx.Login(acct), logx.Int("queued", queued), logx.Int("skipped", skipped))
}

// pushTicketArrived queues `ticket-arrived` to every online device of the account that declared the role
// `ticket-inbox` (items GK and GR) and reports how many streams took it and how many could not. The count is the
// number of packets no receiver has acknowledged at this moment. The frame is a hint: it is queued and never awaited,
// a full or closed queue skips that device, and a receiver lists on connect and on an interval whether it comes or not.
func (e *Engine) pushTicketArrived(account string) (queued, skipped int) {
	frame, err := wire.EncodeFrame(&wire.TicketArrived{Count: e.cfg.Tickets.Unacknowledged(account)}, wire.MaxFrameAuth)
	if err != nil {
		return 0, 0
	}
	var to []*ControlStream
	e.mu.Lock()
	for _, en := range e.ctl {
		if en.cs.sess.Account == account {
			to = append(to, en.cs)
		}
	}
	e.mu.Unlock()
	for _, cs := range to {
		if !e.isTicketReceiver(account, cs.sess.DeviceID) {
			continue
		}
		if cs.TrySendFrame(frame) == nil {
			queued++
		} else {
			skipped++
		}
	}
	return queued, skipped
}

// --- ticket-get, a data stream (item GK) ---

// TicketGet serves a receiver's data stream. It owns the stream. The answer is `ticket-data` and then exactly `size`
// raw bytes, or `refused` with `not-found` for a packet whose bytes the server does not hold (never stored, expired, or
// acknowledged). Only a device that declared `ticket-inbox` may fetch; a guest may not do anything.
func (e *Engine) TicketGet(st *Stream, sess *Session, m *wire.TicketGet) {
	defer st.Close()
	if !e.ticketsListed() {
		return
	}
	acct, dev := sess.Account, sess.DeviceID
	pkt := ticketField(m.PacketID)
	status := logx.AuditRefusal("incomplete")
	defer func() {
		ev := logx.AuditEvent{Op: "ticket.get", Remote: st.raw.RemoteAddr().String(), Transport: st.Transport(), Target: acct, Status: status, Details: "ticket channel"}
		auditSession(&ev, sess)
		e.audit(ev)
	}()
	refused := func(r wire.Reason, why string) {
		status = logx.AuditRefusal(string(r))
		e.cfg.Log.Info("ticket-get-refused", logx.Device(dev), logx.Login(acct), pkt,
			logx.Text("reason", string(r)), logx.Text("why", why))
		_ = st.Send(wire.Refuse(r))
	}
	if e.cfg.Accounts.IsGuest(acct) {
		refused(wire.ReasonNotPermitted, "guest")
		return
	}
	if !e.isTicketReceiver(acct, dev) {
		refused(wire.ReasonNotPermitted, "not-receiver")
		return
	}
	blob, err := e.cfg.Tickets.Read(acct, m.PacketID)
	switch {
	case errors.Is(err, tickets.ErrNotFound):
		refused(wire.ReasonNotFound, "not-held")
		return
	case err != nil:
		e.cfg.Log.Error("ticket-get-failed", logx.Device(dev), logx.Login(acct), pkt, logx.Text("error", ticketStoreWhy(err)))
		refused(wire.ReasonUnavailable, "store")
		return
	}
	defer blob.Close()
	if err := st.Send(&wire.TicketData{PacketID: m.PacketID, Size: blob.Size, Box: blob.Box}); err != nil {
		return
	}
	e.cfg.Log.Info("ticket-get", logx.Device(dev), logx.Login(acct), pkt, logx.Text("size", sizeClass(blob.Size)))

	// exactly size raw bytes, then the server closes the stream
	buf := make([]byte, clipChunk)
	remaining := blob.Size
	for remaining > 0 {
		want := min(int64(len(buf)), remaining)
		n, rerr := blob.File.Read(buf[:want])
		if n > 0 {
			if err := st.WriteRaw(buf[:n]); err != nil {
				e.cfg.Log.Info("ticket-get-dropped", logx.Device(dev), logx.Login(acct), pkt, logx.Text("why", "stream"))
				return
			}
			remaining -= int64(n)
		}
		if rerr != nil && remaining > 0 {
			e.cfg.Log.Error("ticket-get-failed", logx.Device(dev), logx.Login(acct), pkt, logx.Text("error", "short-file"))
			return
		}
	}
	status = logx.AuditStatusOK
}

// --- the control stream (item GK) ---

// ticketGate is the first step of every ticket frame on the control stream: a guest is refused `not-permitted`, and so
// is a device that did not declare `ticket-inbox` when the frame is the receiver's (`receiver`). It returns the word
// for the log, "" when the call may go on.
func (e *Engine) ticketGate(account, deviceID string, receiver bool) string {
	switch {
	case e.cfg.Accounts.IsGuest(account):
		return "guest"
	case receiver && !e.isTicketReceiver(account, deviceID):
		return "not-receiver"
	}
	return ""
}

// ticketRefuse answers a ticket frame of the control stream `refused` and logs the reason; the stream stays open.
func (e *Engine) ticketRefuse(cs *ControlStream, sess *Session, event string, r wire.Reason, why string, extra ...logx.Field) bool {
	fields := append([]logx.Field{logx.Device(sess.DeviceID), logx.Login(sess.Account), logx.Text("reason", string(r)), logx.Text("why", why)}, extra...)
	e.cfg.Log.Info(event, fields...)
	return cs.Send(wire.Refuse(r)) == nil
}

// auditTicket writes the [AUDIT] event of a ticket frame that changes the store. Never a packetId, a box or a verdict.
func (e *Engine) auditTicket(cs *ControlStream, sess *Session, op, status string) {
	ev := logx.AuditEvent{Op: op, Target: sess.Account, Remote: cs.st.raw.RemoteAddr().String(), Transport: cs.st.Transport(), Status: status, Details: "ticket channel"}
	auditSession(&ev, sess)
	e.audit(ev)
}

// ticketRecord is a stored packet in the wire's shape.
func ticketRecord(r tickets.Record) wire.TicketRecord {
	return wire.TicketRecord{PacketID: r.PacketID, Size: r.Size, StoredAt: r.StoredAt, SourceDeviceID: r.SourceDeviceID, Box: r.Box}
}

// ticketQueueBase is the encoded length of a `ticket-queue` that lists no record, with `more` at its widest. A record
// adds the length of its own encoding and one comma after the first.
var ticketQueueBase = sync.OnceValues(func() (int, error) { return ticketQueueLen(nil) })

func ticketQueueLen(recs []wire.TicketRecord) (int, error) {
	body, err := wire.Encode(&wire.TicketQueue{Records: recs, More: false})
	return len(body), err
}

// ticketPage cuts the longest run from the start of recs that still encodes into one `ticket-queue` within
// MaxFrameAuth, and says whether records were left out (`more`). At least one record always goes: the put check of
// ticketDeliverable makes one record fit alone. Each record is measured with the codec itself, so the page cannot
// disagree with the frame it is sent in.
func ticketPage(recs []tickets.Record) (page []wire.TicketRecord, more bool, err error) {
	base, err := ticketQueueBase()
	if err != nil {
		return nil, false, err
	}
	page = make([]wire.TicketRecord, 0, min(len(recs), 64))
	used := base
	for i, r := range recs {
		tr := ticketRecord(r)
		one, err := ticketQueueLen([]wire.TicketRecord{tr})
		if err != nil {
			return nil, false, err
		}
		if i > 0 && used+1+(one-base) > wire.MaxFrameAuth {
			return page, true, nil
		}
		page = append(page, tr)
		used += one - base
		if i > 0 {
			used++ // the comma between records
		}
	}
	return page, false, nil
}

// handleTicketList is `ticket-list`, answered by `ticket-queue` (item GK): the stored packets of the account above the
// cursor, oldest first, `more` when the frame could not hold them all. Receiver only.
func (e *Engine) handleTicketList(cs *ControlStream, sess *Session, m *wire.TicketList) bool {
	acct, dev := sess.Account, sess.DeviceID
	if why := e.ticketGate(acct, dev, true); why != "" {
		return e.ticketRefuse(cs, sess, "ticket-list-refused", wire.ReasonNotPermitted, why)
	}
	page, more, err := ticketPage(e.cfg.Tickets.List(acct, *m.Since))
	if err != nil {
		e.cfg.Log.Error("ticket-list-failed", logx.Device(dev), logx.Login(acct), logx.Text("why", "encode"))
		return false
	}
	e.cfg.Log.Info("ticket-listed", logx.Device(dev), logx.Login(acct), logx.Int("records", len(page)))
	return cs.Send(&wire.TicketQueue{Records: page, More: more}) == nil
}

// handleTicketAck is `ticket-ack`, answered by `ticket-ok` (items GK and GQ): the sealed bytes are deleted at once and
// the stage becomes `received`. The packet may have been deposited or refused by the receiver: either way the receiver
// has no further use for the bytes. Idempotent for a packet that is held; `not-found` for one that is not. Receiver only.
func (e *Engine) handleTicketAck(cs *ControlStream, sess *Session, m *wire.TicketAck) bool {
	acct, dev := sess.Account, sess.DeviceID
	pkt := ticketField(m.PacketID)
	status := logx.AuditRefusal("incomplete")
	defer func() { e.auditTicket(cs, sess, "ticket.ack", status) }()
	refuse := func(r wire.Reason, why string) bool {
		status = logx.AuditRefusal(string(r))
		return e.ticketRefuse(cs, sess, "ticket-ack-refused", r, why, pkt)
	}
	if why := e.ticketGate(acct, dev, true); why != "" {
		return refuse(wire.ReasonNotPermitted, why)
	}
	switch err := e.cfg.Tickets.Ack(acct, m.PacketID); {
	case errors.Is(err, tickets.ErrNotFound):
		return refuse(wire.ReasonNotFound, "not-held")
	case err != nil:
		e.cfg.Log.Error("ticket-ack-failed", logx.Device(dev), logx.Login(acct), pkt, logx.Text("error", ticketStoreWhy(err)))
		return refuse(wire.ReasonUnavailable, "store")
	}
	status = logx.AuditStatusOK
	e.cfg.Log.State("ticket-acknowledged", logx.Device(dev), logx.Login(acct), pkt)
	return cs.Send(&wire.TicketOK{PacketID: m.PacketID, StoredAt: wire.FormatTime(e.now())}) == nil
}

// handleTicketResult is `ticket-result`, answered by `ticket-ok` (items GK and GS): the verdict box is kept as it was
// received and the stage becomes `answered`. A verdict whose `ticket-states` frame, alone, would be above MaxFrameAuth
// is refused `capacity` and nothing is stored (item GS: a server never accepts what it could not deliver); so is a
// verdict that would take the verdict bytes of the entry above the server's working bound (tickets.MaxVerdictBytesPerAccount,
// DEVICE-EXCHANGE section 1.4). Receiver only.
func (e *Engine) handleTicketResult(cs *ControlStream, sess *Session, m *wire.TicketResult) bool {
	acct, dev := sess.Account, sess.DeviceID
	pkt := ticketField(m.PacketID)
	status := logx.AuditRefusal("incomplete")
	defer func() { e.auditTicket(cs, sess, "ticket.result", status) }()
	refuse := func(r wire.Reason, why string) bool {
		status = logx.AuditRefusal(string(r))
		return e.ticketRefuse(cs, sess, "ticket-result-refused", r, why, pkt)
	}
	if why := e.ticketGate(acct, dev, true); why != "" {
		return refuse(wire.ReasonNotPermitted, why)
	}
	if !wire.TicketVerdictFits(m.PacketID, m.Box) {
		return refuse(wire.ReasonCapacity, "verdict-size")
	}
	switch err := e.cfg.Tickets.Result(acct, m.PacketID, m.Box); {
	case errors.Is(err, tickets.ErrNotFound):
		return refuse(wire.ReasonNotFound, "not-held")
	case errors.Is(err, tickets.ErrCapacity):
		return refuse(wire.ReasonCapacity, "verdict-bytes")
	case err != nil:
		e.cfg.Log.Error("ticket-result-failed", logx.Device(dev), logx.Login(acct), pkt, logx.Text("error", ticketStoreWhy(err)))
		return refuse(wire.ReasonUnavailable, "store")
	}
	status = logx.AuditStatusOK
	e.cfg.Log.State("ticket-answered", logx.Device(dev), logx.Login(acct), pkt)
	return cs.Send(&wire.TicketOK{PacketID: m.PacketID, StoredAt: wire.FormatTime(e.now())}) == nil
}

// handleTicketState is `ticket-state`, answered by `ticket-states` (items GK, GR and GS): per id the server holds, in
// the order of the request and once for a repeated id, the stage and - for `answered` only - the verdict box as it was
// received. An id the server does not hold is absent. An answer that would be above MaxFrameAuth is not sent: the
// answer is `refused` with `capacity`, and the sender asks again with fewer ids. Any member device (a sender's frame).
func (e *Engine) handleTicketState(cs *ControlStream, sess *Session, m *wire.TicketState) bool {
	acct, dev := sess.Account, sess.DeviceID
	if why := e.ticketGate(acct, dev, false); why != "" {
		return e.ticketRefuse(cs, sess, "ticket-state-refused", wire.ReasonNotPermitted, why)
	}
	states := e.cfg.Tickets.States(acct, m.PacketIDs)
	recs := make([]wire.TicketStateRecord, 0, len(states))
	for _, s := range states {
		recs = append(recs, wire.TicketStateRecord{PacketID: s.PacketID, Stage: s.Stage, Box: s.Verdict})
	}
	if n, err := wire.TicketStatesFrameLen(recs); err != nil || n > wire.MaxFrameAuth {
		return e.ticketRefuse(cs, sess, "ticket-state-refused", wire.ReasonCapacity, "answer-size", logx.Int("ids", len(m.PacketIDs)))
	}
	e.cfg.Log.Info("ticket-states", logx.Device(dev), logx.Login(acct), logx.Int("ids", len(m.PacketIDs)), logx.Int("records", len(recs)))
	return cs.Send(&wire.TicketStates{Records: recs}) == nil
}

// handleTicketProjectsPut is `ticket-projects-put`, answered by `ticket-ok` (items GK and GS): the newest project-list
// box of the entry replaces the previous one. A box whose `ticket-projects` frame would be above MaxFrameAuth is refused
// `capacity`, nothing is stored and the newest stored box stays. Receiver only.
func (e *Engine) handleTicketProjectsPut(cs *ControlStream, sess *Session, m *wire.TicketProjectsPut) bool {
	acct, dev := sess.Account, sess.DeviceID
	status := logx.AuditRefusal("incomplete")
	defer func() { e.auditTicket(cs, sess, "ticket.projects", status) }()
	refuse := func(r wire.Reason, why string) bool {
		status = logx.AuditRefusal(string(r))
		return e.ticketRefuse(cs, sess, "ticket-projects-put-refused", r, why)
	}
	if why := e.ticketGate(acct, dev, true); why != "" {
		return refuse(wire.ReasonNotPermitted, why)
	}
	if !wire.TicketProjectsFits(m.Box) {
		return refuse(wire.ReasonCapacity, "box-size")
	}
	at, err := e.cfg.Tickets.PutProjects(acct, m.Box)
	if err != nil {
		e.cfg.Log.Error("ticket-projects-put-failed", logx.Device(dev), logx.Login(acct), logx.Text("error", ticketStoreWhy(err)))
		return refuse(wire.ReasonUnavailable, "store")
	}
	if e.ticketAccountGone(acct) {
		return refuse(wire.ReasonNotPermitted, "account-changed")
	}
	status = logx.AuditStatusOK
	e.cfg.Log.State("ticket-projects-stored", logx.Device(dev), logx.Login(acct))
	return cs.Send(&wire.TicketOK{StoredAt: wire.FormatTime(at)}) == nil
}

// handleTicketProjectsGet is `ticket-projects-get`, answered by `ticket-projects` or `refused` with `not-found` when
// the entry holds no box (item GK). Any member device (a sender's frame).
func (e *Engine) handleTicketProjectsGet(cs *ControlStream, sess *Session, m *wire.TicketProjectsGet) bool {
	acct, dev := sess.Account, sess.DeviceID
	if why := e.ticketGate(acct, dev, false); why != "" {
		return e.ticketRefuse(cs, sess, "ticket-projects-get-refused", wire.ReasonNotPermitted, why)
	}
	box, ok := e.cfg.Tickets.Projects(acct)
	if !ok {
		return e.ticketRefuse(cs, sess, "ticket-projects-get-refused", wire.ReasonNotFound, "none")
	}
	return cs.Send(&wire.TicketProjects{Box: box}) == nil
}

// --- the sweep ---

// sweepTickets deletes the packets, the stage records and the verdicts that the retention ended (item GK: 604800
// seconds after `storedAt` unless the operator changed it) and retries the files that could not be deleted before.
// The store reads its own clock; a write that fails is logged without a word of any packet and does not stop the
// sweep.
func (e *Engine) sweepTickets(now time.Time) {
	if e.cfg.Tickets == nil {
		return
	}
	n, err := e.cfg.Tickets.Sweep()
	if err != nil {
		e.cfg.Log.Error("store-write-failed", logx.Text("store", "tickets"), logx.Text("error", ticketStoreWhy(err)))
	}
	if n > 0 {
		e.cfg.Log.State("tickets-expired", logx.Int("count", n))
	}
}
