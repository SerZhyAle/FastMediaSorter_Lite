package rendezvous

import (
	"bytes"
	"encoding/json"
	"errors"
	"math"
	"slices"

	"fms/exchange-server/internal/logx"
	"fms/exchange-server/internal/marks"
	"fms/exchange-server/internal/wire"
)

// Ticket FMSWIN-1218: the stream-marks store of STREAM-MARKS-SYNC section 8. The server never opens a box; the
// log names counts and reasons only.

// marksListed reports whether this server lists `stream-marks` (rule 30): switched on, holding the store, and
// `sealed` listed. The feature list and both handlers ask this one question.
func (e *Engine) marksListed() bool {
	return e.cfg.Features.StreamMarks && e.cfg.Features.Sealed && e.cfg.Marks != nil
}

// hasMarksRole reports whether the device of the account declared the role `stream-marks`.
func (e *Engine) hasMarksRole(account, deviceID string) bool {
	d, ok := e.cfg.Accounts.Device(account, deviceID)
	return ok && slices.Contains(d.Roles, wire.RoleStreamMarks)
}

// marksPermitted is the first check of rule 36: a member's device that holds the role.
func (e *Engine) marksPermitted(sess *Session) bool {
	return !e.cfg.Accounts.IsGuest(sess.Account) && e.hasMarksRole(sess.Account, sess.DeviceID)
}

func marksRecord(r marks.Record) wire.MarksRecord {
	return wire.MarksRecord{DeviceID: r.DeviceID, Part: r.Part, Revision: r.Revision, StoredAt: r.StoredAt, Sealed: r.Sealed}
}

// handleMarksPut is `marks_put`: permission, the byte limit, the delivery bound, the write. The members were
// checked by the wire layer.
func (e *Engine) handleMarksPut(cs *ControlStream, sess *Session, m *wire.MarksPut) bool {
	acct, dev := sess.Account, sess.DeviceID
	status := logx.AuditRefusal("incomplete")
	defer func() {
		ev := logx.AuditEvent{Op: "marks.put", Target: acct, Remote: cs.st.raw.RemoteAddr().String(), Transport: cs.st.Transport(), Status: status, Details: "marks store"}
		auditSession(&ev, sess)
		e.audit(ev)
	}()
	refuse := func(r wire.Reason, why string) bool {
		status = logx.AuditRefusal(string(r))
		e.cfg.Log.Info("marks-put-refused", logx.Device(dev), logx.Login(acct), logx.Text("reason", string(r)), logx.Text("why", why))
		return cs.Send(wire.Refuse(r)) == nil
	}
	if !e.marksPermitted(sess) {
		return refuse(wire.ReasonNotPermitted, "guest-or-role")
	}
	var box []byte
	deliverable := true
	if !m.Deleted {
		var buf bytes.Buffer
		if err := json.Compact(&buf, m.Sealed); err != nil {
			e.cfg.Log.Info("marks-put-malformed", logx.Device(dev), logx.Login(acct), logx.Text("why", "box"))
			return false
		}
		box = buf.Bytes()
		deliverable = wire.MarksFitsFrame(wire.MarksRecord{DeviceID: dev, Part: *m.Part, Revision: math.MaxInt64,
			StoredAt: notesWidestTime, Sealed: box})
	}

	rec, err := e.cfg.Marks.Put(acct, dev, *m.Part, box, e.cfg.Accounts.LimitsFor(acct).MarksBytes, deliverable)
	switch {
	case errors.Is(err, marks.ErrLimitReached):
		return refuse(wire.ReasonLimitReached, "limits")
	case errors.Is(err, marks.ErrCapacity):
		return refuse(wire.ReasonCapacity, "capacity")
	case err != nil:
		e.cfg.Log.Error("marks-put-failed", logx.Device(dev), logx.Login(acct), logx.Text("error", notesStoreWhy(err)))
		return refuse(wire.ReasonUnavailable, "store")
	}

	// The device or the account may have been removed, or made a guest, while this put ran: the erasure ran
	// before the write above, so erase what was just written (rule 37).
	_, held := e.cfg.Accounts.Device(acct, dev)
	if exists := e.cfg.Accounts.Exists(acct); !exists || e.cfg.Accounts.IsGuest(acct) || !held {
		var eerr error
		switch {
		case !exists:
			_, eerr = e.cfg.Marks.Erase(acct)
		case e.cfg.Accounts.IsGuest(acct):
			_, eerr = e.cfg.Marks.EraseRecords(acct)
		default:
			_, eerr = e.cfg.Marks.EraseDevice(acct, dev)
		}
		if eerr != nil {
			e.cfg.Log.Error("marks-erase-failed", logx.Device(dev), logx.Login(acct))
		}
		return refuse(wire.ReasonNotPermitted, "account-changed")
	}

	status = logx.AuditStatusOK
	op := "put"
	if m.Deleted {
		op = "delete"
	}
	e.cfg.Log.Info("marks-stored", logx.Device(dev), logx.Login(acct), logx.Text("op", op), logx.Int("revision", int(rec.Revision)))
	answered := cs.Send(&wire.MarksStored{Part: rec.Part, Revision: rec.Revision, StoredAt: rec.StoredAt}) == nil
	if !m.Deleted {
		queued, skipped := e.pushMarksChanged(acct, dev, rec.Revision)
		e.cfg.Log.Info("marks-changed-pushed", logx.Device(dev), logx.Login(acct), logx.Int("queued", queued), logx.Int("skipped", skipped))
	}
	return answered
}

// pushMarksChanged queues `marks_changed`, never awaited, to the other online devices of the account that hold
// the role.
func (e *Engine) pushMarksChanged(account, source string, revision int64) (queued, skipped int) {
	frame, err := wire.EncodeFrame(&wire.MarksChanged{MarksRevision: revision}, wire.MaxFrameAuth)
	if err != nil {
		return 0, 0
	}
	var to []*ControlStream
	e.mu.Lock()
	for id, en := range e.ctl {
		if id != source && en.cs.sess.Account == account {
			to = append(to, en.cs)
		}
	}
	e.mu.Unlock()
	for _, cs := range to {
		if !e.hasMarksRole(account, cs.sess.DeviceID) {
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

// handleMarksList is `marks_list` answered by `marks_changes`: the records above `since` that fit one frame,
// at least one, and `more`.
func (e *Engine) handleMarksList(cs *ControlStream, sess *Session, m *wire.MarksList) bool {
	acct, dev := sess.Account, sess.DeviceID
	if !e.marksPermitted(sess) {
		e.cfg.Log.Info("marks-list-refused", logx.Device(dev), logx.Login(acct),
			logx.Text("reason", string(wire.ReasonNotPermitted)))
		return cs.Send(wire.Refuse(wire.ReasonNotPermitted)) == nil
	}
	revision, recs := e.cfg.Marks.List(acct, *m.Since)
	answer := &wire.MarksChanges{MarksRevision: revision, Now: e.now().UnixMilli(), Records: []wire.MarksRecord{}}
	for _, r := range recs {
		if n := e.cfg.MarksPageRecords; n > 0 && len(answer.Records) >= n {
			answer.More = true
			break
		}
		answer.Records = append(answer.Records, marksRecord(r))
		body, err := wire.Encode(answer)
		if err != nil {
			e.cfg.Log.Error("marks-list-failed", logx.Device(dev), logx.Login(acct), logx.Text("why", "encode"))
			return false
		}
		// room for `more: true` in place of `false` is not needed: it is the shorter word
		if len(answer.Records) > 1 && len(body) > wire.MaxFrameAuth {
			answer.Records = answer.Records[:len(answer.Records)-1]
			answer.More = true
			break
		}
	}
	return cs.Send(answer) == nil
}
