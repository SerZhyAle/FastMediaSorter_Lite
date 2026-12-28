package rendezvous

import (
	"crypto/sha256"
	"encoding/hex"
	"encoding/json"
	"errors"
	"io"
	"math"
	"slices"
	"sync"
	"time"

	"fms/exchange-server/internal/files"
	"fms/exchange-server/internal/logx"
	"fms/exchange-server/internal/wire"
)

// This file implements targeted sealed file transfers of DEVICE-EXCHANGE 1.36 (items HT to HZ, FMSWIN-0801).
// A sender puts sealed bytes addressed to a specific target device on a data stream (`file-put` -> `file-ready`
// -> `file-stored`); the target device lists (`file-list`), fetches (`file-get`), and acknowledges (`file-ack`);
// the sender can list outgoing transfers (`file-outgoing`), query states (`file-state`), and cancel (`file-cancel`).
//
// The server never opens a box (item DQ): a `box` is stored and delivered byte-for-byte, and log lines identify
// a transfer only by the first 8 hex characters of SHA-256(transferId) (item HW).

func (e *Engine) filesListed() bool { return e.cfg.Files != nil && e.cfg.Features.Sealed }

func fileTag(transferID string) string {
	sum := sha256.Sum256([]byte(transferID))
	return hex.EncodeToString(sum[:4])
}

func fileField(transferID string) logx.Field { return logx.Text("transfer", fileTag(transferID)) }

func (e *Engine) fileLimits(account string) files.Limits {
	l := e.cfg.Accounts.LimitsFor(account)
	return files.Limits{
		MaxBytes:        l.FileBytes,
		MaxTransfers:    l.FilesPerAccount,
		MaxAccountBytes: l.FileBytesPerAccount,
	}
}

func (e *Engine) isFileReceiver(account, deviceID string) bool {
	d, ok := e.cfg.Accounts.Device(account, deviceID)
	return ok && slices.Contains(d.Roles, wire.RoleFileInbox)
}

func (e *Engine) fileAccountGone(account string) bool {
	if e.cfg.Accounts.Exists(account) && !e.cfg.Accounts.IsGuest(account) {
		return false
	}
	if _, err := e.cfg.Files.Erase(account); err != nil {
		e.cfg.Log.Error("files-erase-failed", logx.Login(account))
	}
	return true
}

func filePutRefusal(err error) (wire.Reason, string) {
	switch {
	case errors.Is(err, files.ErrLimitReached):
		return wire.ReasonLimitReached, "limits"
	case errors.Is(err, files.ErrCapacity):
		return wire.ReasonCapacity, "capacity"
	case errors.Is(err, files.ErrDuplicate):
		return wire.ReasonDuplicate, "duplicate"
	}
	return wire.ReasonUnavailable, "store"
}

// fileDeliverable checks item HU: a `box` must allow single-record `file-queue`, `file-outgoing-list`,
// and `file-data` frames to fit within wire.MaxFrameAuth.
func fileDeliverable(transferID, source, target string, box json.RawMessage) bool {
	q, err := wire.Encode(&wire.FileQueue{Records: []wire.FileQueueRecord{{
		TransferID: transferID, Size: math.MaxInt64, StoredAt: notesWidestTime, SourceDeviceID: source, Box: box,
	}}, More: false})
	if err != nil || len(q) > wire.MaxFrameAuth {
		return false
	}
	o, err := wire.Encode(&wire.FileOutgoingList{Records: []wire.FileOutgoingRecord{{
		TransferID: transferID, TargetDeviceID: target, Size: math.MaxInt64, StoredAt: notesWidestTime,
		Stage: wire.FileStageCancelled, Box: box,
	}}, More: false})
	if err != nil || len(o) > wire.MaxFrameAuth {
		return false
	}
	d, err := wire.Encode(&wire.FileData{TransferID: transferID, Size: math.MaxInt64, Box: box})
	return err == nil && len(d) <= wire.MaxFrameAuth
}

// --- file-put (data stream, item HV) ---

func (e *Engine) FilePut(st *Stream, sess *Session, m *wire.FilePut) {
	defer st.Close()
	if !e.filesListed() {
		return // `files` is not in features: ignored per 7.1
	}
	acct, dev := sess.Account, sess.DeviceID
	tf := fileField(m.TransferID)
	status := logx.AuditRefusal("incomplete")
	defer func() {
		ev := logx.AuditEvent{
			Op: "file.put", Remote: st.raw.RemoteAddr().String(), Transport: st.Transport(),
			Target: acct, Status: status, Details: "file transfer",
		}
		auditSession(&ev, sess)
		e.audit(ev)
	}()
	refused := func(r wire.Reason, why string) {
		status = logx.AuditRefusal(string(r))
		e.cfg.Log.Info("file-put-refused", logx.Device(dev), logx.Login(acct), tf,
			logx.Text("reason", string(r)), logx.Text("why", why))
		_ = st.Send(wire.Refuse(r))
	}

	unlock := e.ops.LockAccountUse()
	if st.aborted.Load() || !e.cfg.Accounts.Exists(acct) {
		unlock()
		return
	}
	// 1. guest -> not-permitted
	if e.cfg.Accounts.IsGuest(acct) {
		unlock()
		refused(wire.ReasonNotPermitted, "guest")
		return
	}
	// 2. frame members checked by wire Decode; box deliverable bound checked here
	if !fileDeliverable(m.TransferID, dev, m.TargetDeviceID, m.Box) {
		unlock()
		refused(wire.ReasonLimitReached, "box")
		return
	}
	// 3. limits (box <= 96 KiB, fileBytes, filesPerAccount, fileBytesPerAccount, MaxRecords, TotalBytes)
	if len(m.Box) > wire.MaxFileBoxBytes {
		unlock()
		refused(wire.ReasonLimitReached, "box-size")
		return
	}
	lim := e.fileLimits(acct)
	if err := e.cfg.Files.Check(acct, dev, m.TargetDeviceID, m.TransferID, m.Size, lim); err != nil {
		unlock()
		r, why := filePutRefusal(err)
		refused(r, why)
		return
	}
	// 4. target device must be an enrolled, non-revoked device of this account
	targetDev, ok := e.cfg.Accounts.Device(acct, m.TargetDeviceID)
	if !ok {
		unlock()
		refused(wire.ReasonNotFound, "target-not-found")
		return
	}
	// 5. target device must declare `file-inbox` and hold an e2eKey
	if !slices.Contains(targetDev.Roles, wire.RoleFileInbox) || targetDev.E2EKey == nil {
		unlock()
		refused(wire.ReasonNoReceiver, "no-receiver")
		return
	}
	// 6. duplicate check + atomic reservation
	p, err := e.cfg.Files.Begin(acct, dev, m.TargetDeviceID, m.TransferID, m.Size, m.Box, lim)
	unlock()
	if err != nil {
		r, why := filePutRefusal(err)
		if r == wire.ReasonUnavailable {
			e.cfg.Log.Error("file-put-failed", logx.Device(dev), logx.Login(acct), tf, logx.Text("error", notesStoreWhy(err)))
		}
		refused(r, why)
		return
	}
	defer p.Abort()

	e.cfg.Log.Info("file-put-ready", logx.Device(dev), logx.Login(acct), tf, logx.Text("size", sizeClass(m.Size)))
	if err := st.Send(&wire.FileReady{}); err != nil {
		return
	}

	conn := st.Conn()
	buf := make([]byte, clipChunk)
	got := int64(0)
	var whole time.Time
	if w := e.p.filePutWindow(m.Size); w > 0 {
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
				e.cfg.Log.Error("file-put-failed", logx.Device(dev), logx.Login(acct), tf, logx.Text("error", notesStoreWhy(werr)))
				refused(wire.ReasonUnavailable, "store")
				return
			}
			got += int64(n)
		}
		if rerr != nil && got < m.Size {
			why := putDropWhy(rerr)
			if why == "idle" && !whole.IsZero() && !time.Now().Before(whole) {
				why = "deadline"
			}
			e.cfg.Log.Info("file-put-dropped", logx.Device(dev), logx.Login(acct), tf,
				logx.Text("why", why), logx.Text("size", sizeClass(got)))
			_ = st.Send(wire.Refuse(wire.ReasonUnavailable))
			return
		}
	}
	_ = conn.SetReadDeadline(time.Time{})

	if err := p.Flush(); err != nil {
		e.cfg.Log.Error("file-put-failed", logx.Device(dev), logx.Login(acct), tf, logx.Text("error", notesStoreWhy(err)))
		refused(wire.ReasonUnavailable, "store")
		return
	}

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
	gone := err == nil && e.fileAccountGone(acct)
	unlock()
	switch {
	case err != nil:
		r, why := filePutRefusal(err)
		if r == wire.ReasonUnavailable {
			e.cfg.Log.Error("file-put-failed", logx.Device(dev), logx.Login(acct), tf, logx.Text("error", notesStoreWhy(err)))
		}
		refused(r, why)
		return
	case gone:
		refused(wire.ReasonNotPermitted, "account-changed")
		return
	}
	status = logx.AuditStatusOK
	e.cfg.Log.Info("file-stored", logx.Device(dev), logx.Login(acct), tf, logx.Text("size", sizeClass(m.Size)))
	_ = st.Send(&wire.FileStored{TransferID: m.TransferID, StoredAt: wire.FormatTime(at)})
	queued, skipped := e.pushFileArrived(acct, m.TargetDeviceID)
	e.cfg.Log.Info("file-arrived-pushed", logx.Device(dev), logx.Login(acct), logx.Int("queued", queued), logx.Int("skipped", skipped))
}

func (e *Engine) pushFileArrived(account, targetDeviceID string) (queued, skipped int) {
	count := e.cfg.Files.UnacknowledgedForTarget(account, targetDeviceID)
	frame, err := wire.EncodeFrame(&wire.FileArrived{Count: count}, wire.MaxFrameAuth)
	if err != nil {
		return 0, 0
	}
	var to []*ControlStream
	e.mu.Lock()
	for _, en := range e.ctl {
		if en.cs.sess.Account == account && en.cs.sess.DeviceID == targetDeviceID {
			to = append(to, en.cs)
		}
	}
	e.mu.Unlock()
	for _, cs := range to {
		if !e.isFileReceiver(account, cs.sess.DeviceID) {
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

func (e *Engine) pushFileStatus(account, sourceDeviceID, transferID, stage string, at time.Time) (queued, skipped int) {
	frame, err := wire.EncodeFrame(&wire.FileStatus{
		TransferID: transferID,
		Stage:      stage,
		At:         wire.FormatTime(at),
	}, wire.MaxFrameAuth)
	if err != nil {
		return 0, 0
	}
	var to []*ControlStream
	e.mu.Lock()
	for _, en := range e.ctl {
		if en.cs.sess.Account == account && en.cs.sess.DeviceID == sourceDeviceID {
			to = append(to, en.cs)
		}
	}
	e.mu.Unlock()
	for _, cs := range to {
		if cs.TrySendFrame(frame) == nil {
			queued++
		} else {
			skipped++
		}
	}
	return queued, skipped
}

// --- file-get (data stream, item HV) ---

func (e *Engine) FileGet(st *Stream, sess *Session, m *wire.FileGet) {
	defer st.Close()
	if !e.filesListed() {
		return
	}
	acct, dev := sess.Account, sess.DeviceID
	tf := fileField(m.TransferID)
	status := logx.AuditRefusal("incomplete")
	defer func() {
		ev := logx.AuditEvent{
			Op: "file.get", Remote: st.raw.RemoteAddr().String(), Transport: st.Transport(),
			Target: acct, Status: status, Details: "file transfer",
		}
		auditSession(&ev, sess)
		e.audit(ev)
	}()
	refused := func(r wire.Reason, why string) {
		status = logx.AuditRefusal(string(r))
		e.cfg.Log.Info("file-get-refused", logx.Device(dev), logx.Login(acct), tf,
			logx.Text("reason", string(r)), logx.Text("why", why))
		_ = st.Send(wire.Refuse(r))
	}
	if e.cfg.Accounts.IsGuest(acct) {
		refused(wire.ReasonNotPermitted, "guest")
		return
	}
	if !e.isFileReceiver(acct, dev) {
		refused(wire.ReasonNotPermitted, "not-receiver")
		return
	}
	blob, err := e.cfg.Files.Read(acct, dev, m.TransferID)
	switch {
	case errors.Is(err, files.ErrNotFound):
		refused(wire.ReasonNotFound, "not-held")
		return
	case err != nil:
		e.cfg.Log.Error("file-get-failed", logx.Device(dev), logx.Login(acct), tf, logx.Text("error", notesStoreWhy(err)))
		refused(wire.ReasonUnavailable, "store")
		return
	}
	defer blob.Close()
	// Check 5 (DEVICE-EXCHANGE 1.45 item JC): offset > 0 must sit on a 65552-byte sealed segment border
	// and be strictly less than blob.Size.
	var effectiveOffset int64
	var replyOffset *int64
	if m.Offset != nil {
		effectiveOffset = *m.Offset
		if effectiveOffset > 0 && (effectiveOffset%wire.SealedSegmentSize != 0 || effectiveOffset >= blob.Size) {
			refused(wire.ReasonInvalidPayload, "offset")
			return
		}
		if effectiveOffset > 0 {
			if _, err := blob.File.Seek(effectiveOffset, io.SeekStart); err != nil {
				e.cfg.Log.Error("file-get-failed", logx.Device(dev), logx.Login(acct), tf, logx.Text("error", notesStoreWhy(err)))
				refused(wire.ReasonUnavailable, "store")
				return
			}
		}
		served := effectiveOffset
		replyOffset = &served
	}
	if err := st.Send(&wire.FileData{TransferID: m.TransferID, Size: blob.Size, Offset: replyOffset, Box: blob.Box}); err != nil {
		return
	}
	e.cfg.Log.Info("file-get", logx.Device(dev), logx.Login(acct), tf, logx.Text("size", sizeClass(blob.Size-effectiveOffset)))

	buf := make([]byte, clipChunk)
	remaining := blob.Size - effectiveOffset
	for remaining > 0 {
		want := min(int64(len(buf)), remaining)
		n, rerr := blob.File.Read(buf[:want])
		if n > 0 {
			if err := st.WriteRaw(buf[:n]); err != nil {
				e.cfg.Log.Info("file-get-dropped", logx.Device(dev), logx.Login(acct), tf, logx.Text("why", "stream"))
				return
			}
			remaining -= int64(n)
		}
		if rerr != nil && remaining > 0 {
			e.cfg.Log.Error("file-get-failed", logx.Device(dev), logx.Login(acct), tf, logx.Text("error", "short-file"))
			return
		}
	}
	status = logx.AuditStatusOK
}

// --- control stream frames (item HV) ---

func (e *Engine) fileGate(account, deviceID string, receiver bool) string {
	switch {
	case e.cfg.Accounts.IsGuest(account):
		return "guest"
	case receiver && !e.isFileReceiver(account, deviceID):
		return "not-receiver"
	}
	return ""
}

func (e *Engine) fileRefuse(cs *ControlStream, sess *Session, event string, r wire.Reason, why string, extra ...logx.Field) bool {
	fields := append([]logx.Field{
		logx.Device(sess.DeviceID), logx.Login(sess.Account),
		logx.Text("reason", string(r)), logx.Text("why", why),
	}, extra...)
	e.cfg.Log.Info(event, fields...)
	return cs.Send(wire.Refuse(r)) == nil
}

func (e *Engine) auditFile(cs *ControlStream, sess *Session, op, status string) {
	ev := logx.AuditEvent{
		Op: op, Target: sess.Account, Remote: cs.st.raw.RemoteAddr().String(),
		Transport: cs.st.Transport(), Status: status, Details: "file transfer",
	}
	auditSession(&ev, sess)
	e.audit(ev)
}

var fileQueueBase = sync.OnceValues(func() (int, error) { return fileQueueLen(nil) })

func fileQueueLen(recs []wire.FileQueueRecord) (int, error) {
	body, err := wire.Encode(&wire.FileQueue{Records: recs, More: false})
	return len(body), err
}

func fileQueuePage(recs []files.QueueRecord) (page []wire.FileQueueRecord, more bool, err error) {
	base, err := fileQueueBase()
	if err != nil {
		return nil, false, err
	}
	page = make([]wire.FileQueueRecord, 0, min(len(recs), 64))
	used := base
	for i, r := range recs {
		qr := wire.FileQueueRecord{
			TransferID: r.TransferID, Size: r.Size, StoredAt: r.StoredAt,
			SourceDeviceID: r.SourceDeviceID, Box: r.Box,
		}
		one, err := fileQueueLen([]wire.FileQueueRecord{qr})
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

var fileOutgoingBase = sync.OnceValues(func() (int, error) { return fileOutgoingLen(nil) })

func fileOutgoingLen(recs []wire.FileOutgoingRecord) (int, error) {
	body, err := wire.Encode(&wire.FileOutgoingList{Records: recs, More: false})
	return len(body), err
}

func fileOutgoingPage(recs []files.OutgoingRecord) (page []wire.FileOutgoingRecord, more bool, err error) {
	base, err := fileOutgoingBase()
	if err != nil {
		return nil, false, err
	}
	page = make([]wire.FileOutgoingRecord, 0, min(len(recs), 64))
	used := base
	for i, r := range recs {
		or := wire.FileOutgoingRecord{
			TransferID: r.TransferID, TargetDeviceID: r.TargetDeviceID, Size: r.Size,
			StoredAt: r.StoredAt, Stage: r.Stage, Box: r.Box,
		}
		one, err := fileOutgoingLen([]wire.FileOutgoingRecord{or})
		if err != nil {
			return nil, false, err
		}
		if i > 0 && used+1+(one-base) > wire.MaxFrameAuth {
			return page, true, nil
		}
		page = append(page, or)
		used += one - base
		if i > 0 {
			used++
		}
	}
	return page, false, nil
}

func (e *Engine) handleFileList(cs *ControlStream, sess *Session, m *wire.FileList) bool {
	acct, dev := sess.Account, sess.DeviceID
	if why := e.fileGate(acct, dev, true); why != "" {
		return e.fileRefuse(cs, sess, "file-list-refused", wire.ReasonNotPermitted, why)
	}
	page, more, err := fileQueuePage(e.cfg.Files.ListForTarget(acct, dev, *m.Since))
	if err != nil {
		e.cfg.Log.Error("file-list-failed", logx.Device(dev), logx.Login(acct), logx.Text("why", "encode"))
		return false
	}
	e.cfg.Log.Info("file-listed", logx.Device(dev), logx.Login(acct), logx.Int("records", len(page)))
	return cs.Send(&wire.FileQueue{Records: page, More: more}) == nil
}

func (e *Engine) handleFileOutgoing(cs *ControlStream, sess *Session, m *wire.FileOutgoing) bool {
	acct, dev := sess.Account, sess.DeviceID
	if why := e.fileGate(acct, dev, false); why != "" {
		return e.fileRefuse(cs, sess, "file-outgoing-refused", wire.ReasonNotPermitted, why)
	}
	page, more, err := fileOutgoingPage(e.cfg.Files.ListOutgoing(acct, dev, *m.Since))
	if err != nil {
		e.cfg.Log.Error("file-outgoing-failed", logx.Device(dev), logx.Login(acct), logx.Text("why", "encode"))
		return false
	}
	e.cfg.Log.Info("file-outgoing-listed", logx.Device(dev), logx.Login(acct), logx.Int("records", len(page)))
	return cs.Send(&wire.FileOutgoingList{Records: page, More: more}) == nil
}

func (e *Engine) handleFileAck(cs *ControlStream, sess *Session, m *wire.FileAck) bool {
	acct, dev := sess.Account, sess.DeviceID
	tf := fileField(m.TransferID)
	status := logx.AuditRefusal("incomplete")
	defer func() { e.auditFile(cs, sess, "file.ack", status) }()
	refuse := func(r wire.Reason, why string) bool {
		status = logx.AuditRefusal(string(r))
		return e.fileRefuse(cs, sess, "file-ack-refused", r, why, tf)
	}
	if why := e.fileGate(acct, dev, true); why != "" {
		return refuse(wire.ReasonNotPermitted, why)
	}
	sourceDev, storedAt, at, transitioned, err := e.cfg.Files.Ack(acct, dev, m.TransferID)
	switch {
	case errors.Is(err, files.ErrNotFound):
		return refuse(wire.ReasonNotFound, "not-held")
	case errors.Is(err, files.ErrUnavailable):
		return refuse(wire.ReasonUnavailable, "cancelled")
	case err != nil:
		e.cfg.Log.Error("file-ack-failed", logx.Device(dev), logx.Login(acct), tf, logx.Text("error", notesStoreWhy(err)))
		return refuse(wire.ReasonUnavailable, "store")
	}
	status = logx.AuditStatusOK
	e.cfg.Log.State("file-acknowledged", logx.Device(dev), logx.Login(acct), tf)
	ok := cs.Send(&wire.FileOK{TransferID: m.TransferID, StoredAt: wire.FormatTime(storedAt)}) == nil
	if transitioned {
		e.pushFileStatus(acct, sourceDev, m.TransferID, wire.FileStageDelivered, at)
	}
	return ok
}

func (e *Engine) handleFileCancel(cs *ControlStream, sess *Session, m *wire.FileCancel) bool {
	acct, dev := sess.Account, sess.DeviceID
	tf := fileField(m.TransferID)
	status := logx.AuditRefusal("incomplete")
	defer func() { e.auditFile(cs, sess, "file.cancel", status) }()
	refuse := func(r wire.Reason, why string) bool {
		status = logx.AuditRefusal(string(r))
		return e.fileRefuse(cs, sess, "file-cancel-refused", r, why, tf)
	}
	if why := e.fileGate(acct, dev, false); why != "" {
		return refuse(wire.ReasonNotPermitted, why)
	}
	storedAt, at, transitioned, err := e.cfg.Files.Cancel(acct, dev, m.TransferID)
	switch {
	case errors.Is(err, files.ErrNotFound):
		return refuse(wire.ReasonNotFound, "not-held")
	case errors.Is(err, files.ErrNotPermitted):
		return refuse(wire.ReasonNotPermitted, "not-sender")
	case errors.Is(err, files.ErrUnavailable):
		return refuse(wire.ReasonUnavailable, "delivered")
	case err != nil:
		e.cfg.Log.Error("file-cancel-failed", logx.Device(dev), logx.Login(acct), tf, logx.Text("error", notesStoreWhy(err)))
		return refuse(wire.ReasonUnavailable, "store")
	}
	status = logx.AuditStatusOK
	e.cfg.Log.State("file-cancelled", logx.Device(dev), logx.Login(acct), tf)
	ok := cs.Send(&wire.FileOK{TransferID: m.TransferID, StoredAt: wire.FormatTime(storedAt)}) == nil
	if transitioned {
		e.pushFileStatus(acct, dev, m.TransferID, wire.FileStageCancelled, at)
	}
	return ok
}

func (e *Engine) handleFileState(cs *ControlStream, sess *Session, m *wire.FileState) bool {
	acct, dev := sess.Account, sess.DeviceID
	if why := e.fileGate(acct, dev, false); why != "" {
		return e.fileRefuse(cs, sess, "file-state-refused", wire.ReasonNotPermitted, why)
	}
	states := e.cfg.Files.States(acct, dev, m.TransferIDs)
	recs := make([]wire.FileStateRecord, 0, len(states))
	for _, s := range states {
		recs = append(recs, wire.FileStateRecord{TransferID: s.TransferID, Stage: s.Stage, At: s.At})
	}
	e.cfg.Log.Info("file-states", logx.Device(dev), logx.Login(acct), logx.Int("ids", len(m.TransferIDs)), logx.Int("records", len(recs)))
	return cs.Send(&wire.FileStates{Records: recs}) == nil
}

func (e *Engine) sweepFiles(now time.Time) {
	if e.cfg.Files == nil {
		return
	}
	n, err := e.cfg.Files.Sweep()
	if err != nil {
		e.cfg.Log.Error("store-write-failed", logx.Text("store", "files"), logx.Text("error", notesStoreWhy(err)))
	}
	if n > 0 {
		e.cfg.Log.State("files-expired", logx.Int("count", n))
	}
}
