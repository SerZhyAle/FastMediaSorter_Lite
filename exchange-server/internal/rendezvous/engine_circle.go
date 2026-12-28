package rendezvous

import (
	"bytes"
	"errors"
	"sync"
	"time"

	"fms/exchange-server/internal/circle"
	"fms/exchange-server/internal/directory"
	"fms/exchange-server/internal/logx"
	"fms/exchange-server/internal/wire"
)

// Personal access circle control-stream handlers (DEVICE-EXCHANGE 1.43 section 67 items IS, IT, IV;
// PERSONAL-ACCESS-CIRCLE-2026-12-26.md sections 5.2 and 7).
//
// The server stores and relays circle records and boxes opaquely: it never opens a box, never validates
// a tag, never logs box/proof/commit/nonce/tag/circleSecret/linkSecret/circle or raw linkId/sessionId/
// boxId/contextRef, and adds zero section 7.10 refusal reasons.

const (
	circleSASLimit  = 5
	circleSASWindow = 10 * time.Minute
)

// circleSASLimiter enforces the exact sliding-window SAS limit (section 5.2): at most 5
// `circle-sas-start` frames per 10 minutes per account and per sending device.
type circleSASLimiter struct {
	mu        sync.Mutex
	byAccount map[string][]time.Time
	byDevice  map[string][]time.Time
}

func newCircleSASLimiter() *circleSASLimiter {
	return &circleSASLimiter{
		byAccount: map[string][]time.Time{},
		byDevice:  map[string][]time.Time{},
	}
}

func pruneTimes(ts []time.Time, cutoff time.Time) []time.Time {
	keep := 0
	for _, t := range ts {
		if t.After(cutoff) {
			ts[keep] = t
			keep++
		}
	}
	return ts[:keep]
}

// allow checks both account and sending-device windows before recording now, so a rejected call
// never charges either bucket.
func (l *circleSASLimiter) allow(now time.Time, account, deviceID string) bool {
	cutoff := now.Add(-circleSASWindow)
	l.mu.Lock()
	defer l.mu.Unlock()
	acct := pruneTimes(l.byAccount[account], cutoff)
	dev := pruneTimes(l.byDevice[deviceID], cutoff)
	if len(acct) >= circleSASLimit || len(dev) >= circleSASLimit {
		if len(acct) == 0 {
			delete(l.byAccount, account)
		} else {
			l.byAccount[account] = acct
		}
		if len(dev) == 0 {
			delete(l.byDevice, deviceID)
		} else {
			l.byDevice[deviceID] = dev
		}
		return false
	}
	l.byAccount[account] = append(acct, now)
	l.byDevice[deviceID] = append(dev, now)
	return true
}

func (l *circleSASLimiter) sweep(now time.Time) {
	cutoff := now.Add(-circleSASWindow)
	l.mu.Lock()
	defer l.mu.Unlock()
	for k, ts := range l.byAccount {
		next := pruneTimes(ts, cutoff)
		if len(next) == 0 {
			delete(l.byAccount, k)
		} else {
			l.byAccount[k] = next
		}
	}
	for k, ts := range l.byDevice {
		next := pruneTimes(ts, cutoff)
		if len(next) == 0 {
			delete(l.byDevice, k)
		} else {
			l.byDevice[k] = next
		}
	}
}

func circleLinkField(linkID string) logx.Field {
	return logx.Text("link", circle.LogTag(linkID))
}

func circleSessionField(sessionID string) logx.Field {
	return logx.Text("session", circle.LogTag(sessionID))
}

func circleBoxField(boxID string) logx.Field {
	return logx.Text("box", circle.LogTag(boxID))
}

// circleTargetReason maps a directory CircleTarget refusal onto the closed section 7.10 token set
// (zero new 7.10 reasons are added by DEVICE-EXCHANGE 1.43 item IV). A device lacking `circle-v1`
// uses `no-receiver`, matching item HV file-put capability/role refusal and keeping it distinct from
// `unavailable` (unknown or offline device).
func circleTargetReason(dirReason string) wire.Reason {
	if dirReason == wire.ScheduleReasonUnsupported {
		return wire.ReasonNoReceiver
	}
	return wire.ReasonUnavailable
}

func (e *Engine) circleLimits(account string) circle.Limits {
	l := e.cfg.Accounts.LimitsFor(account)
	return circle.Limits{
		MaxBoxes:        l.CircleBoxesPerAccount,
		MaxAccountBytes: l.CircleBytesPerAccount,
	}
}

func (e *Engine) circleRefuse(cs *ControlStream, sess *Session, event string, r wire.Reason, why string, extra ...logx.Field) bool {
	fields := append([]logx.Field{
		logx.Device(sess.DeviceID), logx.Login(sess.Account),
		logx.Text("reason", string(r)), logx.Text("why", why),
	}, extra...)
	e.cfg.Log.Info(event, fields...)
	return cs.Send(wire.Refuse(r)) == nil
}

func (e *Engine) auditCircle(cs *ControlStream, sess *Session, op, status string) {
	ev := logx.AuditEvent{
		Op: op, Target: sess.Account, Remote: cs.st.raw.RemoteAddr().String(),
		Transport: cs.st.Transport(), Status: status, Details: "circle",
	}
	auditSession(&ev, sess)
	e.audit(ev)
}

func circleBoxPutRefusal(err error) (wire.Reason, string) {
	switch {
	case errors.Is(err, circle.ErrLimitReached):
		return wire.ReasonLimitReached, "limits"
	case errors.Is(err, circle.ErrCapacity):
		return wire.ReasonCapacity, "capacity"
	case errors.Is(err, circle.ErrDuplicate):
		return wire.ReasonDuplicate, "duplicate"
	}
	return wire.ReasonUnavailable, "store"
}

var circleQueueBase = sync.OnceValues(func() (int, error) { return circleQueueLen(nil) })

func circleQueueLen(recs []wire.CircleBoxRecord) (int, error) {
	body, err := wire.Encode(&wire.CircleBoxQueue{Records: recs, More: false})
	return len(body), err
}

func circleBoxQueuePage(recs []circle.QueueRecord) (page []wire.CircleBoxRecord, more bool, err error) {
	base, err := circleQueueBase()
	if err != nil {
		return nil, false, err
	}
	page = make([]wire.CircleBoxRecord, 0, min(len(recs), 64))
	used := base
	for i, r := range recs {
		qr := wire.CircleBoxRecord{
			BoxID:          r.BoxID,
			Kind:           r.Kind,
			ContextRef:     r.ContextRef,
			Epoch:          r.Epoch,
			StoredAt:       r.StoredAt,
			SourceDeviceID: r.SourceDeviceID,
			Box:            r.Box,
		}
		one, err := circleQueueLen([]wire.CircleBoxRecord{qr})
		if err != nil {
			return nil, false, err
		}
		if i > 0 && used+1+(one-base) > wire.MaxFrameAuth {
			return page, true, nil
		}
		page = append(page, qr)
		used += one - base
		if i > 0 {
			used++
		}
	}
	return page, false, nil
}

func (e *Engine) pushCircleBoxArrived(account string, targets []string) (queued, skipped int) {
	want := make(map[string]struct{}, len(targets))
	for _, id := range targets {
		want[id] = struct{}{}
	}
	var to []*ControlStream
	e.mu.Lock()
	for id, en := range e.ctl {
		if en.cs.sess.Account == account {
			if _, ok := want[id]; ok {
				to = append(to, en.cs)
			}
		}
	}
	e.mu.Unlock()
	for _, cs := range to {
		count := e.cfg.Circle.PendingCount(account, cs.sess.DeviceID)
		frame, err := wire.EncodeFrame(&wire.CircleBoxArrived{Count: count}, wire.MaxFrameAuth)
		if err != nil {
			skipped++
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

func (e *Engine) sweepCircle(now time.Time) {
	e.circleSAS.sweep(now)
	if e.cfg.Circle == nil {
		return
	}
	n, err := e.cfg.Circle.Sweep()
	if err != nil {
		e.cfg.Log.Error("store-write-failed", logx.Text("store", "circle"), logx.Text("error", notesStoreWhy(err)))
		return
	}
	if n > 0 {
		e.cfg.Log.State("circle-expired", logx.Int("count", n))
	}
}

func (e *Engine) handleCircleRecordPut(cs *ControlStream, sess *Session, m *wire.CircleRecordPut) bool {
	acct, dev := sess.Account, sess.DeviceID
	status := logx.AuditRefusal("incomplete")
	defer func() { e.auditCircle(cs, sess, "circle.record-put", status) }()
	if e.cfg.Accounts.IsGuest(acct) {
		status = logx.AuditRefusal(string(wire.ReasonNotPermitted))
		return e.circleRefuse(cs, sess, "circle-record-put-refused", wire.ReasonNotPermitted, "guest")
	}
	if err := e.cfg.Dir.SetDeviceCircle(acct, dev, m.Circle); err != nil {
		switch {
		case errors.Is(err, directory.ErrCapacity):
			status = logx.AuditRefusal(string(wire.ReasonCapacity))
			return e.circleRefuse(cs, sess, "circle-record-put-refused", wire.ReasonCapacity, "directory-capacity")
		default:
			status = logx.AuditRefusal("malformed")
			return false
		}
	}
	if err := e.cfg.Accounts.SetDeviceCircle(acct, dev, m.Circle); err != nil {
		e.cfg.Log.Error("circle-record-put-failed", logx.Device(dev), logx.Login(acct), logx.Text("why", "store"))
		status = logx.AuditRefusal(string(wire.ReasonUnavailable))
		return cs.Send(wire.Refuse(wire.ReasonUnavailable)) == nil
	}
	op := "set"
	if bytes.Equal(bytes.TrimSpace(m.Circle), []byte("null")) {
		op = "clear"
	}
	status = logx.AuditStatusOK
	e.cfg.Log.State("circle-record-put", logx.Device(dev), logx.Login(acct), logx.Text("op", op))
	return cs.Send(&wire.CircleOK{}) == nil
}

func (e *Engine) handleCircleJoinRequest(cs *ControlStream, sess *Session, m *wire.CircleJoinRequest) bool {
	acct, dev := sess.Account, sess.DeviceID
	lf := circleLinkField(m.LinkID)
	if e.cfg.Accounts.IsGuest(acct) {
		return e.circleRefuse(cs, sess, "circle-join-request-refused", wire.ReasonNotPermitted, "guest", lf)
	}
	sink, reason := e.cfg.Dir.CircleTarget(acct, m.ToDeviceID)
	if reason != "" {
		return e.circleRefuse(cs, sess, "circle-join-request-refused", circleTargetReason(reason), reason, lf)
	}
	fwd := &wire.CircleJoinRequest{
		FromDeviceID: dev,
		ToDeviceID:   m.ToDeviceID,
		LinkID:       m.LinkID,
		Proof:        m.Proof,
	}
	if err := sink.Send(fwd); err != nil {
		return e.circleRefuse(cs, sess, "circle-join-request-refused", wire.ReasonUnavailable, "send-failed", lf)
	}
	e.cfg.Log.Info("circle-join-request-forwarded", logx.Device(dev), logx.Device(m.ToDeviceID), lf)
	return cs.Send(&wire.CircleOK{}) == nil
}

func (e *Engine) handleCircleSASStart(cs *ControlStream, sess *Session, m *wire.CircleSASStart) bool {
	acct, dev := sess.Account, sess.DeviceID
	sf := circleSessionField(m.SessionID)
	if e.cfg.Accounts.IsGuest(acct) {
		return e.circleRefuse(cs, sess, "circle-sas-start-refused", wire.ReasonNotPermitted, "guest", sf)
	}
	if !e.circleSAS.allow(e.now(), acct, dev) {
		return e.circleRefuse(cs, sess, "circle-sas-start-refused", wire.ReasonRateLimited, "rate-limited", sf)
	}
	sink, reason := e.cfg.Dir.CircleTarget(acct, m.ToDeviceID)
	if reason != "" {
		return e.circleRefuse(cs, sess, "circle-sas-start-refused", circleTargetReason(reason), reason, sf)
	}
	fwd := &wire.CircleSASStart{
		FromDeviceID: dev,
		ToDeviceID:   m.ToDeviceID,
		SessionID:    m.SessionID,
		Commit:       m.Commit,
	}
	if err := sink.Send(fwd); err != nil {
		return e.circleRefuse(cs, sess, "circle-sas-start-refused", wire.ReasonUnavailable, "send-failed", sf)
	}
	e.cfg.Log.Info("circle-sas-start-forwarded", logx.Device(dev), logx.Device(m.ToDeviceID), sf)
	return cs.Send(&wire.CircleOK{}) == nil
}

func (e *Engine) handleCircleSASAccept(cs *ControlStream, sess *Session, m *wire.CircleSASAccept) bool {
	acct, dev := sess.Account, sess.DeviceID
	sf := circleSessionField(m.SessionID)
	if e.cfg.Accounts.IsGuest(acct) {
		return e.circleRefuse(cs, sess, "circle-sas-accept-refused", wire.ReasonNotPermitted, "guest", sf)
	}
	sink, reason := e.cfg.Dir.CircleTarget(acct, m.ToDeviceID)
	if reason != "" {
		return e.circleRefuse(cs, sess, "circle-sas-accept-refused", circleTargetReason(reason), reason, sf)
	}
	fwd := &wire.CircleSASAccept{
		FromDeviceID: dev,
		ToDeviceID:   m.ToDeviceID,
		SessionID:    m.SessionID,
		Nonce:        m.Nonce,
	}
	if err := sink.Send(fwd); err != nil {
		return e.circleRefuse(cs, sess, "circle-sas-accept-refused", wire.ReasonUnavailable, "send-failed", sf)
	}
	e.cfg.Log.Info("circle-sas-accept-forwarded", logx.Device(dev), logx.Device(m.ToDeviceID), sf)
	return cs.Send(&wire.CircleOK{}) == nil
}

func (e *Engine) handleCircleSASReveal(cs *ControlStream, sess *Session, m *wire.CircleSASReveal) bool {
	acct, dev := sess.Account, sess.DeviceID
	sf := circleSessionField(m.SessionID)
	if e.cfg.Accounts.IsGuest(acct) {
		return e.circleRefuse(cs, sess, "circle-sas-reveal-refused", wire.ReasonNotPermitted, "guest", sf)
	}
	sink, reason := e.cfg.Dir.CircleTarget(acct, m.ToDeviceID)
	if reason != "" {
		return e.circleRefuse(cs, sess, "circle-sas-reveal-refused", circleTargetReason(reason), reason, sf)
	}
	fwd := &wire.CircleSASReveal{
		FromDeviceID: dev,
		ToDeviceID:   m.ToDeviceID,
		SessionID:    m.SessionID,
		Nonce:        m.Nonce,
	}
	if err := sink.Send(fwd); err != nil {
		return e.circleRefuse(cs, sess, "circle-sas-reveal-refused", wire.ReasonUnavailable, "send-failed", sf)
	}
	e.cfg.Log.Info("circle-sas-reveal-forwarded", logx.Device(dev), logx.Device(m.ToDeviceID), sf)
	return cs.Send(&wire.CircleOK{}) == nil
}

func (e *Engine) handleCircleSASAbort(cs *ControlStream, sess *Session, m *wire.CircleSASAbort) bool {
	acct, dev := sess.Account, sess.DeviceID
	sf := circleSessionField(m.SessionID)
	if e.cfg.Accounts.IsGuest(acct) {
		return e.circleRefuse(cs, sess, "circle-sas-abort-refused", wire.ReasonNotPermitted, "guest", sf)
	}
	sink, reason := e.cfg.Dir.CircleTarget(acct, m.ToDeviceID)
	if reason == wire.ScheduleReasonUnsupported {
		return e.circleRefuse(cs, sess, "circle-sas-abort-refused", wire.ReasonNoReceiver, reason, sf)
	}
	if sink != nil {
		fwd := &wire.CircleSASAbort{
			FromDeviceID: dev,
			ToDeviceID:   m.ToDeviceID,
			SessionID:    m.SessionID,
			Reason:       m.Reason,
		}
		if err := sink.Send(fwd); err == nil {
			e.cfg.Log.Info("circle-sas-abort-forwarded", logx.Device(dev), logx.Device(m.ToDeviceID), sf, logx.Text("abort", m.Reason))
		} else {
			e.cfg.Log.Info("circle-sas-abort-dropped", logx.Device(dev), logx.Device(m.ToDeviceID), sf, logx.Text("abort", m.Reason))
		}
	} else {
		e.cfg.Log.Info("circle-sas-abort-dropped", logx.Device(dev), logx.Device(m.ToDeviceID), sf, logx.Text("abort", m.Reason))
	}
	return cs.Send(&wire.CircleOK{}) == nil
}

func (e *Engine) handleCircleBoxPut(cs *ControlStream, sess *Session, m *wire.CircleBoxPut) bool {
	acct, dev := sess.Account, sess.DeviceID
	bf := circleBoxField(m.BoxID)
	status := logx.AuditRefusal("incomplete")
	defer func() { e.auditCircle(cs, sess, "circle.box-put", status) }()
	refuse := func(r wire.Reason, why string) bool {
		status = logx.AuditRefusal(string(r))
		return e.circleRefuse(cs, sess, "circle-box-put-refused", r, why, bf)
	}

	// Check 1: guest -> not-permitted.
	if e.cfg.Accounts.IsGuest(acct) {
		return refuse(wire.ReasonNotPermitted, "guest")
	}

	// Check 4: bounds & storage limits before target existence/capability (item IV).
	if err := wire.CheckCircleBoxSize(m.Box); err != nil {
		return refuse(wire.ReasonLimitReached, "box-size")
	}
	if !wire.CircleBoxQueueFitsFrame(wire.CircleBoxRecord{
		BoxID:          m.BoxID,
		Kind:           m.Kind,
		ContextRef:     m.ContextRef,
		Epoch:          m.Epoch,
		StoredAt:       notesWidestTime,
		SourceDeviceID: dev,
		Box:            m.Box,
	}) {
		return refuse(wire.ReasonLimitReached, "box-frame")
	}
	in := circle.PutInput{
		Account:        acct,
		SourceDeviceID: dev,
		BoxID:          m.BoxID,
		Kind:           m.Kind,
		ContextRef:     m.ContextRef,
		Epoch:          m.Epoch,
		ToDeviceIDs:    m.ToDeviceIDs,
		Box:            m.Box,
	}
	lim := e.circleLimits(acct)
	if err := e.cfg.Circle.CheckLimits(in, lim); err != nil {
		r, why := circleBoxPutRefusal(err)
		return refuse(r, why)
	}

	// Check 5: target existence & circle-v1 capability (offline targets are allowed).
	for _, id := range m.ToDeviceIDs {
		exists, hasCap := e.cfg.Dir.DeviceHasCapability(acct, id, wire.CapabilityCircle)
		if !exists {
			return refuse(wire.ReasonUnavailable, "target-not-found")
		}
		if !hasCap {
			return refuse(wire.ReasonNoReceiver, "target-unsupported")
		}
	}

	// Check 6: atomic store + duplicate rejection.
	storedAt, err := e.cfg.Circle.Put(in, lim)
	if err != nil {
		r, why := circleBoxPutRefusal(err)
		if r == wire.ReasonUnavailable {
			e.cfg.Log.Error("circle-box-put-failed", logx.Device(dev), logx.Login(acct), bf, logx.Text("error", notesStoreWhy(err)))
		}
		return refuse(r, why)
	}

	// Account may have been deleted or downgraded to guest concurrently.
	if !e.cfg.Accounts.Exists(acct) || e.cfg.Accounts.IsGuest(acct) {
		if _, eerr := e.cfg.Circle.Erase(acct); eerr != nil {
			e.cfg.Log.Error("circle-erase-failed", logx.Login(acct))
		}
		return refuse(wire.ReasonNotPermitted, "account-changed")
	}

	status = logx.AuditStatusOK
	e.cfg.Log.State("circle-box-stored", logx.Device(dev), logx.Login(acct), bf,
		logx.Text("kind", m.Kind), logx.Int("recipients", len(m.ToDeviceIDs)), logx.Int("bytes", len(m.Box)))
	answered := cs.Send(&wire.CircleOK{BoxID: m.BoxID, StoredAt: wire.FormatTime(storedAt)}) == nil
	queued, skipped := e.pushCircleBoxArrived(acct, m.ToDeviceIDs)
	e.cfg.Log.Info("circle-box-arrived-pushed", logx.Device(dev), logx.Login(acct), bf,
		logx.Int("queued", queued), logx.Int("skipped", skipped))
	return answered
}

func (e *Engine) handleCircleBoxList(cs *ControlStream, sess *Session, m *wire.CircleBoxList) bool {
	acct, dev := sess.Account, sess.DeviceID
	if e.cfg.Accounts.IsGuest(acct) {
		return e.circleRefuse(cs, sess, "circle-box-list-refused", wire.ReasonNotPermitted, "guest")
	}
	page, more, err := circleBoxQueuePage(e.cfg.Circle.ListForRecipient(acct, dev, *m.Since))
	if err != nil {
		e.cfg.Log.Error("circle-box-list-failed", logx.Device(dev), logx.Login(acct), logx.Text("why", "encode"))
		return false
	}
	e.cfg.Log.Info("circle-box-listed", logx.Device(dev), logx.Login(acct), logx.Int("records", len(page)), logx.Int("more", boolInt(more)))
	return cs.Send(&wire.CircleBoxQueue{Records: page, More: more}) == nil
}

func (e *Engine) handleCircleBoxAck(cs *ControlStream, sess *Session, m *wire.CircleBoxAck) bool {
	acct, dev := sess.Account, sess.DeviceID
	bf := circleBoxField(m.BoxID)
	status := logx.AuditRefusal("incomplete")
	defer func() { e.auditCircle(cs, sess, "circle.box-ack", status) }()
	if e.cfg.Accounts.IsGuest(acct) {
		status = logx.AuditRefusal(string(wire.ReasonNotPermitted))
		return e.circleRefuse(cs, sess, "circle-box-ack-refused", wire.ReasonNotPermitted, "guest", bf)
	}
	erased, err := e.cfg.Circle.Ack(acct, dev, m.BoxID)
	if err != nil {
		e.cfg.Log.Error("circle-box-ack-failed", logx.Device(dev), logx.Login(acct), bf, logx.Text("error", notesStoreWhy(err)))
		status = logx.AuditRefusal(string(wire.ReasonUnavailable))
		return cs.Send(wire.Refuse(wire.ReasonUnavailable)) == nil
	}
	status = logx.AuditStatusOK
	e.cfg.Log.State("circle-box-acked", logx.Device(dev), logx.Login(acct), bf, logx.Int("erased", boolInt(erased)))
	return cs.Send(&wire.CircleOK{BoxID: m.BoxID}) == nil
}
