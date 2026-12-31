package rendezvous

import (
	"errors"
	"time"

	"fms/exchange-server/internal/accounts"
	"fms/exchange-server/internal/directory"
	"fms/exchange-server/internal/limits"
	"fms/exchange-server/internal/logx"
	"fms/exchange-server/internal/password"
	"fms/exchange-server/internal/wire"
)

// This file is ticket 163 on the wire side: a device's control stream - presence, keepalive, list,
// subscribe, publish, unpublish, the broadcast records - plus pairing and revoke of ticket 162. The
// directory itself is internal/directory; here is only what a handler call does with it.

// Control serves a device's control stream until it ends: a `bye`, an envelope invalid in the state,
// a missed keepalive window (the sweep closes the stream) or a drop. The device's presence IS this
// stream: online while it runs, offline after it.
func (e *Engine) Control(cs *ControlStream, first wire.Envelope) {
	sess := cs.Session()
	unlock := e.ops.LockAccountUse()
	if cs.st.aborted.Load() || !e.cfg.Accounts.Exists(sess.Account) {
		unlock()
		return // the device was revoked between its hello and now
	}
	e.ctlMu.Lock()
	// An older silent stream promoted after FirstFrameTimeout must never replace a newer
	// control stream (or resurrect presence after a newer stream already ran).
	if first == nil && e.hasNewerCtl(sess.DeviceID, sess.AuthSeq) {
		e.ctlMu.Unlock()
		unlock()
		cs.CloseReplacedSync()
		return
	}
	ok, replaced := e.cfg.Dir.OnlineReplaced(sess.Account, sess.DeviceID, cs)
	if !ok {
		e.ctlMu.Unlock()
		unlock()
		return // the device was revoked between its hello and now
	}
	since := e.now()
	if first == nil && !sess.AuthedAt.IsZero() {
		since = sess.AuthedAt
	}
	cs.heard.Store(since.UnixNano())
	e.registerCtl(cs, sess.Keepalive, since)
	e.ctlMu.Unlock()
	unlock()
	ev := logx.AuditEvent{Op: "device.connect", Remote: cs.st.raw.RemoteAddr().String(), Transport: cs.st.Transport()}
	auditSession(&ev, sess)
	emitLog, summaries := e.connectLog.AllowConnect(sess.DeviceID, cs.Addr(), ev, e.now())
	for _, s := range summaries {
		e.emitConnectSummary(s)
	}
	if emitLog {
		e.audit(ev)
	}
	e.cfg.Accounts.Touch(sess.DeviceID)
	if emitLog {
		if replaced {
			e.cfg.Log.State("online", logx.Device(sess.DeviceID), logx.Addr(cs.Addr()), logx.Text("replaced", "true"))
		} else {
			e.cfg.Log.State("online", logx.Device(sess.DeviceID), logx.Addr(cs.Addr()))
		}
	}
	defer func() {
		e.dropCtl(cs)
		var heard time.Time
		if n := cs.heard.Load(); n != 0 {
			heard = time.Unix(0, n)
		}
		e.cfg.Dir.OfflineAt(sess.Account, sess.DeviceID, cs, heard) // lastSeen = when the device was last heard
		wentOffline := !e.cfg.Dir.DeviceOnline(sess.Account, sess.DeviceID)
		if emitLog || wentOffline {
			ev.Op = "device.disconnect"
			e.audit(ev)
		}
		if wentOffline {
			e.castDeviceGone(sess.DeviceID) // a replaced stream leaves the device online: its offers stand
			e.cfg.Log.State("offline", logx.Device(sess.DeviceID))
		}
		e.cfg.Accounts.Touch(sess.DeviceID)
	}()
	if first != nil {
		e.touchCtl(cs)
		if !e.handle(cs, sess, first) {
			return
		}
	}
	for {
		next, err := cs.Next()
		if err != nil {
			return
		}
		e.touchCtl(cs)
		if !e.handle(cs, sess, next) {
			return
		}
	}
}

// refuseOrClose answers a directory error with its refusal and keeps the stream; an error that is no
// refusal (a malformed record, a device that is gone) closes it.
func (e *Engine) refuseOrClose(cs *ControlStream, err error) bool {
	if r := directory.Reason(err); r != "" {
		return cs.Send(wire.Refuse(r)) == nil
	}
	return false
}

// handle runs one envelope of a control stream and reports whether the stream goes on.
func (e *Engine) handle(cs *ControlStream, sess *Session, env wire.Envelope) bool {
	if m, ok := env.(*wire.AccountDelete); ok {
		return e.handleAccountDelete(cs, sess, m)
	}
	unlock := e.ops.LockAccountUse()
	defer unlock()
	if cs.st.aborted.Load() || !e.cfg.Accounts.Exists(sess.Account) {
		return false
	}
	acct, dev := sess.Account, sess.DeviceID
	var op, target string
	status := logx.AuditRefusal("not-permitted")
	defer func() {
		if op == "" {
			return
		}
		ev := logx.AuditEvent{Op: op, Target: target, Status: status, Remote: cs.st.raw.RemoteAddr().String(), Transport: cs.st.Transport(), Details: "directory mutation"}
		auditSession(&ev, sess)
		e.audit(ev)
	}()
	switch m := env.(type) {
	case *wire.Keepalive:
		e.cfg.Accounts.Touch(dev)
		return cs.Send(&wire.Keepalive{}) == nil
	case *wire.Bye:
		e.cfg.Dir.NoteOfflineReason(acct, dev, cs, m.OfflineReason)
		return false
	case *wire.List:
		if e.cfg.Accounts.IsGuest(acct) {
			// a guest lists its own devices and what was given to it, nothing else (19 item AO)
			rev, ds, rs, bs := e.cfg.Dir.GuestSnapshot(acct)
			return cs.Send(&wire.Directory{Revision: rev, Devices: ds, Resources: rs, Broadcasts: bs}) == nil
		}
		rev, ds, rs, bs, gs := e.cfg.Dir.SnapshotFull(acct, dev)
		return cs.Send(&wire.Directory{Revision: rev, Devices: ds, Resources: rs, Broadcasts: bs, Grants: gs}) == nil
	case *wire.Subscribe:
		e.cfg.Dir.Subscribe(acct, dev, cs)
		return true
	case *wire.Publish:
		op = "resource.publish"
		if e.cfg.Accounts.IsGuest(acct) {
			e.cfg.Log.Info("publish-refused", logx.Device(dev), logx.Text("why", "guest"))
			return cs.Send(wire.Refuse(wire.ReasonNotPermitted)) == nil
		}
		res, err := e.cfg.Dir.Publish(acct, dev, m.Resource)
		if err != nil {
			e.cfg.Log.Info("publish-refused", logx.Device(dev), logx.Text("why", publishWhy(err)))
			status = logx.AuditRefusal(publishWhy(err))
			return e.refuseOrClose(cs, err)
		}
		port := 0
		if res.PublicPort != nil {
			port = *res.PublicPort
		}
		status, target = logx.AuditStatusOK, res.ResourceID
		e.cfg.Log.State("published", logx.Device(dev), logx.Resource(res.ResourceID), logx.Int("port", port))
		return cs.Send(&wire.Published{ResourceID: res.ResourceID, PublicPort: res.PublicPort}) == nil
	case *wire.Unpublish:
		op = "resource.unpublish"
		target = m.ResourceID
		owned, exists := e.cfg.Dir.ResolveResource(acct, m.ResourceID)
		e.cfg.Dir.Unpublish(acct, dev, m.ResourceID)
		if exists && owned.DeviceID == dev {
			status = logx.AuditStatusOK
		}
		return true
	case *wire.BroadcastStart:
		op = "broadcast.start"
		if e.cfg.Accounts.IsGuest(acct) {
			e.cfg.Log.Info("broadcast-refused", logx.Device(dev), logx.Text("why", "guest"))
			return cs.Send(wire.Refuse(wire.ReasonNotPermitted)) == nil
		}
		if !e.cfg.LoginLimiter.Allow(dev, limits.BroadcastStart) {
			status = logx.AuditRefusal("rate-limited")
			return cs.Send(wire.Refuse(wire.ReasonRateLimited)) == nil
		}
		id, err := e.cfg.Dir.BroadcastStartAll(acct, dev, m.Broadcast, m.MaxListeners, m.Verifiers, m.KeyframeHint, m.ListenersFull, m.ListenerCount)
		if err != nil {
			e.cfg.Log.Info("broadcast-refused", logx.Device(dev), logx.Text("why", publishWhy(err)))
			status = logx.AuditRefusal(publishWhy(err))
			return e.refuseOrClose(cs, err)
		}
		status, target = logx.AuditStatusOK, id
		e.cfg.Log.State("broadcast-started", logx.Device(dev), logx.Broadcast(id))
		if cs.Send(&wire.BroadcastStarted{BroadcastID: id}) != nil {
			return false
		}
		if m.ListenerCount != nil && *m.ListenerCount {
			e.sendBroadcastListenersNow(cs, id)
		}
		return true
	case *wire.BroadcastUpdate:
		op = "broadcast.update"
		if rec, err := wire.ParseRecord(m.Broadcast); err == nil {
			target, _ = rec.Str("broadcastId")
		}
		_, owner, exists := e.cfg.Dir.LiveBroadcast(acct, target)
		if err := e.cfg.Dir.BroadcastUpdateAll(acct, dev, m.Broadcast, m.MaxListeners, m.Verifiers, m.KeyframeHint, m.ListenersFull, m.ListenerCount); err != nil {
			status = logx.AuditRefusal(publishWhy(err))
			return e.refuseOrClose(cs, err)
		}
		if exists && owner == dev {
			status = logx.AuditStatusOK
			if m.ListenerCount != nil && *m.ListenerCount {
				e.sendBroadcastListenersNow(cs, target)
			}
		}
		return true
	case *wire.BroadcastEnd:
		op = "broadcast.end"
		target = m.BroadcastID
		_, owner, exists := e.cfg.Dir.LiveBroadcast(acct, target)
		e.cfg.Dir.BroadcastEnd(acct, dev, m.BroadcastID)
		if exists && owner == dev {
			status = logx.AuditStatusOK
		}
		return true
	case *wire.PairingRequest:
		op = "device.pairing-code"
		if !e.cfg.LoginLimiter.Allow(acct, limits.PairingRequest) {
			status = logx.AuditRefusal("rate-limited")
			return cs.Send(wire.Refuse(wire.ReasonRateLimited)) == nil
		}
		code, exp, err := e.cfg.Accounts.NewPairingCode(acct)
		switch {
		case errors.Is(err, accounts.ErrCapacity):
			status = logx.AuditRefusal("capacity")
			return cs.Send(wire.Refuse(wire.ReasonCapacity)) == nil
		case err != nil:
			return false
		}
		status = logx.AuditStatusOK
		e.cfg.Log.State("pairing-code-issued", logx.Device(dev))
		return cs.Send(&wire.PairingCode{Code: code, ExpiresAt: wire.FormatTime(exp)}) == nil
	case *wire.Revoke:
		op = "device.revoke"
		target = m.DeviceID
		// Any enrolled device of the account may revoke another - or itself: the trust among an
		// account's devices is flat, an accepted limit of v1 (item Q). An unknown or foreign device
		// does nothing and is not answered; a real one is reported through `changed` and the log.
		e.cfg.Log.Info("revoke-requested", logx.Device(dev))
		if changed, err := e.ops.RevokeDevice(acct, m.DeviceID); err != nil {
			e.cfg.Log.Error("revoke-failed", logx.Device(dev), logx.Text("error", err.Error()))
		} else if changed {
			status = logx.AuditStatusOK
		}
		return true
	case *wire.Grant:
		return e.handleGrant(cs, sess, m)
	case *wire.Ungrant:
		e.handleUngrant(sess, m)
		return true
	case *wire.PasswordChange:
		return e.handlePasswordChange(cs, sess, m)
	case *wire.Cast:
		return e.handleCast(cs, sess, m)
	case *wire.CastAnswer:
		e.handleCastAnswer(sess, m)
		return true
	case *wire.CastStop:
		e.handleCastStop(sess, m)
		return true
	case *wire.ClipboardInfo:
		// 22 item BY: the one value, or no value when the clipboard is empty; a guest is answered
		// an empty state (it holds no slot and announces nothing)
		var st *wire.ClipboardState
		if !e.cfg.Accounts.IsGuest(acct) {
			if v := e.clip.Get(acct); v != nil {
				body := clipboardBody(v)
				st = &wire.ClipboardState{Value: &body}
			}
		}
		if st == nil {
			st = &wire.ClipboardState{}
		}
		return cs.Send(st) == nil
	case *wire.SettingsSaveStandard:
		if e.cfg.Settings == nil {
			return true // `settings` is not in features: ignored like an unknown type (item EO, 7.1)
		}
		return e.handleSettingsSave(cs, sess, m)
	case *wire.SettingsGetStandard:
		if e.cfg.Settings == nil {
			return true
		}
		return e.handleSettingsGet(cs, sess, m)
	case *wire.MarksList:
		if !e.marksListed() {
			return true // `stream-marks` is not in features: ignored like an unknown type (7.1)
		}
		return e.handleMarksList(cs, sess, m)
	case *wire.MarksPut:
		if !e.marksListed() {
			return true
		}
		return e.handleMarksPut(cs, sess, m)
	case *wire.NotesList:
		if !e.notesListed() {
			return true // `notes` is not in features: ignored like an unknown type (item FI, 7.1)
		}
		return e.handleNotesList(cs, sess, m)
	case *wire.NotesPut:
		if !e.notesListed() {
			return true
		}
		return e.handleNotesPut(cs, sess, m)
	case *wire.TicketList:
		if !e.ticketsListed() {
			return true // `tickets` is not in features: ignored like an unknown type (item GI, 7.1)
		}
		return e.handleTicketList(cs, sess, m)
	case *wire.TicketAck:
		if !e.ticketsListed() {
			return true
		}
		return e.handleTicketAck(cs, sess, m)
	case *wire.TicketResult:
		if !e.ticketsListed() {
			return true
		}
		return e.handleTicketResult(cs, sess, m)
	case *wire.TicketState:
		if !e.ticketsListed() {
			return true
		}
		return e.handleTicketState(cs, sess, m)
	case *wire.TicketProjectsPut:
		if !e.ticketsListed() {
			return true
		}
		return e.handleTicketProjectsPut(cs, sess, m)
	case *wire.TicketProjectsGet:
		if !e.ticketsListed() {
			return true
		}
		return e.handleTicketProjectsGet(cs, sess, m)
	case *wire.FileList:
		if !e.filesListed() {
			return true // `files` is not in features: ignored like an unknown type (item HT, 7.1)
		}
		return e.handleFileList(cs, sess, m)
	case *wire.FileOutgoing:
		if !e.filesListed() {
			return true
		}
		return e.handleFileOutgoing(cs, sess, m)
	case *wire.FileAck:
		if !e.filesListed() {
			return true
		}
		return e.handleFileAck(cs, sess, m)
	case *wire.FileCancel:
		if !e.filesListed() {
			return true
		}
		return e.handleFileCancel(cs, sess, m)
	case *wire.FileState:
		if !e.filesListed() {
			return true
		}
		return e.handleFileState(cs, sess, m)
	case *wire.ScheduleRequest:
		if !e.scheduleListed() {
			return true // `schedule` is not in features: ignored like an unknown type (item FQ, 7.1)
		}
		return e.handleScheduleRequest(cs, sess, m)
	case *wire.ScheduleResult:
		if !e.scheduleListed() {
			return true
		}
		return e.handleScheduleResult(sess, m)
	case *wire.CommandRequest:
		if !e.commandListed() {
			return true // `command` is not in features: ignored like an unknown type (item GC, 7.1)
		}
		return e.handleCommandRequest(cs, sess, m)
	case *wire.CommandResult:
		if !e.commandListed() {
			return true
		}
		return e.handleCommandResult(sess, m)
	case *wire.CircleRecordPut:
		if !e.circleListed() {
			return true // `circle` is not in features: ignored like an unknown type (7.1)
		}
		return e.handleCircleRecordPut(cs, sess, m)
	case *wire.CircleJoinRequest:
		if !e.circleListed() {
			return true
		}
		return e.handleCircleJoinRequest(cs, sess, m)
	case *wire.CircleSASStart:
		if !e.circleListed() {
			return true
		}
		return e.handleCircleSASStart(cs, sess, m)
	case *wire.CircleSASAccept:
		if !e.circleListed() {
			return true
		}
		return e.handleCircleSASAccept(cs, sess, m)
	case *wire.CircleSASReveal:
		if !e.circleListed() {
			return true
		}
		return e.handleCircleSASReveal(cs, sess, m)
	case *wire.CircleSASAbort:
		if !e.circleListed() {
			return true
		}
		return e.handleCircleSASAbort(cs, sess, m)
	case *wire.CircleBoxPut:
		if !e.circleListed() {
			return true
		}
		return e.handleCircleBoxPut(cs, sess, m)
	case *wire.CircleBoxList:
		if !e.circleListed() {
			return true
		}
		return e.handleCircleBoxList(cs, sess, m)
	case *wire.CircleBoxAck:
		if !e.circleListed() {
			return true
		}
		return e.handleCircleBoxAck(cs, sess, m)
	}
	return false // a known envelope that is invalid on a control stream closes it
}

// handlePasswordChange is `password-change` (19 item AT): the person's own change, with the old password.
// The old password is a password check, so it is paced like one (item AW) and runs inside the bound. On
// success the calling device receives a fresh token and stays signed in; every other device of the
// account is signed out - its streams close, its record stays and its next `hello` is `signed-out` - and
// the pairing codes are burned.
func (e *Engine) handlePasswordChange(cs *ControlStream, sess *Session, m *wire.PasswordChange) bool {
	acct, dev := sess.Account, sess.DeviceID
	status := logx.AuditRefusal("incomplete")
	defer func() {
		ev := logx.AuditEvent{Op: "account.passwd", Target: acct, Remote: cs.st.raw.RemoteAddr().String(), Transport: cs.st.Transport(), Status: status, Details: "password change"}
		auditSession(&ev, sess)
		e.audit(ev)
	}()
	refuse := func(r wire.Reason, why string) bool {
		status = logx.AuditRefusal(string(r))
		e.cfg.Log.Info("password-change-refused", logx.Device(dev), logx.Login(acct), logx.Text("reason", string(r)), logx.Text("why", why))
		return cs.Send(wire.Refuse(r)) == nil
	}
	if !e.cfg.Accounts.Pacer().Wait(acct, cs.Addr()) {
		return refuse(wire.ReasonRateLimited, "paced")
	}
	verified, err := e.cfg.Verifier.Run(func() bool { return e.cfg.Accounts.VerifyPassword(acct, m.OldPassword) })
	switch {
	case err != nil: // our own busy state is not the person's failure
		return refuse(wire.ReasonCapacity, "busy")
	case !verified:
		return refuse(wire.ReasonBadCredentials, "old-password")
	}
	if err := password.Check(m.NewPassword); err != nil {
		return refuse(wire.ReasonPasswordPolicy, "policy")
	}
	rec, err := e.hashBounded(m.NewPassword)
	switch {
	case errors.Is(err, limits.ErrBusy):
		return refuse(wire.ReasonCapacity, "busy")
	case err != nil:
		return refuse(wire.ReasonPasswordPolicy, "policy")
	}
	token, signedOut, err := e.cfg.Accounts.ChangePasswordWithOptions(acct, rec, dev, m.KeepDevices)
	if err != nil {
		e.cfg.Log.Error("password-change-failed", logx.Device(dev), logx.Login(acct), logx.Text("error", err.Error()))
		return refuse(wire.ReasonUnavailable, "store")
	}
	for _, id := range signedOut {
		e.cfg.Dir.SignOutDevice(acct, id)
	}
	status = logx.AuditStatusOK
	e.cfg.Log.State("password-changed", logx.Device(dev), logx.Login(acct), logx.Int("signedOut", len(signedOut)), logx.Int("keepDevices", boolInt(m.KeepDevices)))
	return cs.Send(&wire.PasswordChanged{DeviceToken: token}) == nil
}

// The holder uses the operator's erasure. Its control stream survives just long enough to report
// the result over the existing DEVICE-EXCHANGE control protocol.
func (e *Engine) handleAccountDelete(cs *ControlStream, sess *Session, m *wire.AccountDelete) bool {
	acct, dev := sess.Account, sess.DeviceID
	status := logx.AuditRefusal("incomplete")
	defer func() {
		ev := logx.AuditEvent{Op: "account.remove", Target: acct, Remote: cs.st.raw.RemoteAddr().String(), Transport: cs.st.Transport(), Status: status, Details: "account removal"}
		auditSession(&ev, sess)
		e.audit(ev)
	}()
	refuse := func(r wire.Reason) bool {
		status = logx.AuditRefusal(string(r))
		e.cfg.Log.Info("account-delete-refused", logx.Device(dev), logx.Login(acct), logx.Text("reason", string(r)))
		return cs.Send(wire.Refuse(r)) == nil
	}
	if !e.cfg.Accounts.Pacer().Wait(acct, cs.Addr()) {
		return refuse(wire.ReasonRateLimited)
	}
	reason, err := e.ops.RemoveAccountForHolder(acct, cs, func() wire.Reason {
		if cs.st.aborted.Load() {
			return wire.ReasonBadCredentials
		}
		verified, err := e.cfg.Verifier.Run(func() bool { return e.cfg.Accounts.VerifyPassword(acct, m.Password) })
		switch {
		case err != nil:
			return wire.ReasonCapacity
		case !verified:
			return wire.ReasonBadCredentials
		}
		cs.finalReply.Store(true)
		e.dropCtl(cs)
		return ""
	})
	if reason != "" {
		return refuse(reason)
	}
	var response wire.Envelope = &wire.AccountDeleted{}
	if err != nil {
		status = logx.AuditRefusal(string(wire.ReasonUnavailable))
		e.cfg.Log.Error("account-delete-failed", logx.Device(dev), logx.Login(acct), logx.Text("error", err.Error()))
		response = wire.Refuse(wire.ReasonUnavailable)
	}
	if sendErr := cs.SendSync(response); sendErr != nil {
		status = logx.AuditRefusal("response-write-failed")
		e.cfg.Log.Warn("account-delete-response-failed", logx.Device(dev), logx.Login(acct))
	} else if err == nil {
		status = logx.AuditStatusOK
		e.cfg.Log.State("account-deleted", logx.Device(dev), logx.Login(acct))
	}
	return false
}

// sendBroadcastListenersNow sends the current relay listener figure on the broadcaster's control stream
// right after accepting a start or update that asked for `listenerCount: true` (DEVICE-EXCHANGE 1.58 item KA, fill 1).
func (e *Engine) sendBroadcastListenersNow(cs *ControlStream, id string) {
	if cs == nil || id == "" || e.cfg.Relay == nil {
		return
	}
	n := e.cfg.Relay.Listeners(id)
	if n < 0 {
		n = 0
	}
	_ = cs.Send(&wire.BroadcastListeners{BroadcastID: id, RelayListeners: n})
}

// publishWhy is a short, secret-free word for a refused publish, for the log.
func publishWhy(err error) string {
	switch {
	case errors.Is(err, directory.ErrProtectionUnsupported):
		return "protection-unsupported"
	case errors.Is(err, directory.ErrIDCollision):
		return "id-collision"
	case errors.Is(err, directory.ErrLimit):
		return "limit"
	case errors.Is(err, directory.ErrCapacity), errors.Is(err, wire.ErrRecordSize):
		return "capacity"
	case errors.Is(err, directory.ErrPortUnavail):
		return "port-unavailable"
	case errors.Is(err, directory.ErrMalformed):
		return "malformed"
	}
	return "other"
}
