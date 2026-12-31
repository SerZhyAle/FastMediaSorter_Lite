package rendezvous

import (
	"encoding/json"
	"errors"
	"time"

	"fms/exchange-server/internal/accounts"
	"fms/exchange-server/internal/directory"
	"fms/exchange-server/internal/limits"
	"fms/exchange-server/internal/logx"
	"fms/exchange-server/internal/password"
	"fms/exchange-server/internal/wire"
)

// This file is ticket 162: enroll and hello, and ticket 224: register. All run over TLS only (the state
// machine has already refused a plain stream). A failed sign-in is ONE answer, `bad-credentials`,
// whichever of the login, the password, the code or the token was wrong; the answers that are told only
// to someone who has proven something (`invitation-invalid`, `login-taken`, `signed-out`) are told after
// that proof (DEVICE-EXCHANGE 19 items AQ and AT).

func (e *Engine) welcomeBody(account string, interval int) wire.WelcomeBody {
	wb := wire.WelcomeBody{Account: account, AccountKind: e.cfg.Accounts.KindOf(account), PublicEndpoint: e.cfg.PublicEndpoint,
		KeepaliveSeconds: interval, Features: e.features(), ServerVersion: e.cfg.ServerVersion}
	if e.filesListed() {
		lim := e.fileLimits(account)
		wb.FileBytes = &lim.MaxBytes
		wb.FilesPerAccount = &lim.MaxTransfers
		wb.FileBytesPerAccount = &lim.MaxAccountBytes
	}
	if e.circleListed() {
		lim := e.circleLimits(account)
		wb.CircleBoxesPerAccount = &lim.MaxBoxes
		wb.CircleBytesPerAccount = &lim.MaxAccountBytes
	}
	return wb
}

// takeFailure charges a failed-attempt bucket BEFORE the work it protects (the 139 discipline: a
// parallel wave must not pass a "has a token" check before the first failure is counted) and says
// whether there was a token. The caller gives the token back with give() once the attempt succeeds.
// It guards what is not a password check: a pairing code (item J) and a token.
func takeFailure(l *limits.Limiter, key string, c limits.Class) (ok bool, give func()) {
	if !l.Allow(key, c) {
		return false, func() {}
	}
	return true, func() { l.Refund(key, c) }
}

// hashBounded makes the Argon2id record of a new password inside the bound on concurrent memory-hard
// work, so a registration or a password change cannot be the cheap way to exhaust the host. The error
// is the policy's (a password.Err*) or limits.ErrBusy.
func (e *Engine) hashBounded(pw string) (string, error) {
	var rec string
	var herr error
	if _, err := e.cfg.Verifier.Run(func() bool {
		rec, herr = e.cfg.Accounts.HashPassword(pw)
		return herr == nil
	}); err != nil {
		return "", err
	}
	return rec, herr
}

// deviceSpec is what an enroll or a register says about the device.
func deviceSpec(login, deviceID, name, product, version, platform string, roles, caps []string, receiver []byte, key *wire.E2EKey, circle json.RawMessage) accounts.EnrollSpec {
	return accounts.EnrollSpec{
		Account: login, DeviceID: deviceID, Name: name, Product: product, ProductVersion: version,
		Platform: platform, Roles: knownRoles(roles), Capabilities: caps, Receiver: receiver, E2EKey: key, Circle: circle,
	}
}

// admit makes the directory and the stream know a device that has just been enrolled and builds the
// session of its stream.
func (e *Engine) admit(st *Stream, d accounts.Device, keepalive int) (*Session, time.Duration) {
	e.cfg.Dir.DeviceEnrolled(directory.DeviceInfo{
		ID: d.ID, Account: d.Account, Name: d.Name, Product: d.Product, ProductVersion: d.ProductVersion,
		Platform: d.Platform, Roles: d.Roles, Capabilities: d.Capabilities, Receiver: d.Receiver, E2EKey: d.E2EKey, Circle: d.Circle,
	})
	e.track(d.ID, st)
	interval := e.p.clampKeepalive(keepalive)
	return &Session{
		Account: d.Account, DeviceID: d.ID, Keepalive: interval,
		AuthedAt: e.now(), AuthSeq: e.authSeq.Add(1),
		DeviceName: d.Name, Product: d.Product, ProductVersion: d.ProductVersion,
	}, interval
}

// auditAuthed is the [AUDIT] event of one sign-in outcome (spec 247): the identity the server knows
// after it, the reason when it refused. The device's own display text (name, product) is untrusted.
func (e *Engine) auditAuthed(op, login, addr, reason string, dev accounts.Device) {
	ev := logx.AuditEvent{Op: op, Actor: login, Device: dev.ID, DeviceName: dev.Name, Remote: addr,
		Product: productWord(dev.Product, dev.ProductVersion)}
	if reason == "" {
		ev.Status = logx.AuditStatusOK
	} else {
		ev.Status = logx.AuditRefusal(reason)
		ev.Actor, ev.Device, ev.DeviceName, ev.Product = "", "", "", ""
	}
	e.audit(ev)
}

// productWord is the product and its version as one audit token.
func productWord(product, version string) string {
	if product == "" {
		return ""
	}
	if version == "" {
		return product
	}
	return product + "/" + version
}

// Enroll is `enroll` (5.2): the login and the password or a pairing code, then a token that is returned
// once. A password check is paced (item AW: at most one a second per login and per address, no counter
// and no lockout) and runs inside the bound on memory-hard work, an unknown login against a dummy record;
// a pairing code keeps the failed-attempt buckets of item J.
func (e *Engine) Enroll(st *Stream, m *wire.Enroll) Result {
	unlock := e.ops.LockAccountUse()
	defer unlock()
	addr := st.Addr()
	login, loginOK := accounts.NormalizeLogin(m.Login)
	dev := accounts.Device{ID: m.DeviceID, Name: m.DeviceName, Product: m.Product, ProductVersion: m.ProductVersion}
	refused := func(r wire.Reason) Result {
		e.cfg.Log.Info("enroll-refused", logx.Login(login), logx.Addr(addr), logx.Text("reason", string(r)))
		e.auditAuthed("device.enroll", login, st.raw.RemoteAddr().String(), string(r), dev)
		return Result{Refuse: r}
	}

	var ok bool
	if m.Password != "" {
		if !e.cfg.Accounts.Pacer().Wait(login, addr) {
			return refused(wire.ReasonRateLimited)
		}
		// the memory-hard hash runs inside the bound; for a login that is no account it runs against
		// a dummy record, so the answer's time does not tell a login from a password
		verified, err := e.cfg.Verifier.Run(func() bool { return e.cfg.Accounts.VerifyPassword(m.Login, m.Password) })
		if err != nil { // our own busy state is not the client's failure
			return refused(wire.ReasonCapacity)
		}
		ok = verified
	} else {
		okAddr, giveAddr := takeFailure(e.cfg.Limiter, addr, limits.FailedAuth)
		if !okAddr {
			return refused(wire.ReasonRateLimited)
		}
		okLogin, giveLogin := takeFailure(e.cfg.LoginLimiter, login, limits.FailedEnroll)
		if !okLogin {
			giveAddr()
			return refused(wire.ReasonRateLimited)
		}
		ok = loginOK && e.cfg.Accounts.RedeemPairingCode(login, m.PairingCode)
		if ok {
			giveAddr()
			giveLogin()
		}
	}
	if !ok {
		return refused(wire.ReasonBadCredentials)
	}

	en, err := e.cfg.Accounts.Enroll(deviceSpec(login, m.DeviceID, m.DeviceName, m.Product, m.ProductVersion, m.Platform, m.Roles, m.Capabilities, m.Receiver, m.E2EKey, m.Circle))
	switch {
	case errors.Is(err, accounts.ErrIDCollision):
		e.cfg.Log.Info("enroll-refused", logx.Login(login), logx.Device(m.DeviceID), logx.Text("reason", string(wire.ReasonIDCollision)))
		return Result{Refuse: wire.ReasonIDCollision}
	case errors.Is(err, accounts.ErrLimit):
		e.cfg.Log.Info("enroll-refused", logx.Login(login), logx.Device(m.DeviceID), logx.Text("reason", string(wire.ReasonLimitReached)))
		return Result{Refuse: wire.ReasonLimitReached}
	case err != nil:
		e.cfg.Log.Error("enroll-failed", logx.Login(login), logx.Text("error", err.Error()))
		return Result{Silent: true}
	}

	// the directory learns of the device; a rotated token closes the old streams (through the hook)
	sess, interval := e.admit(st, en.Device, m.KeepaliveSeconds)
	e.cfg.Log.State("enrolled", logx.Login(login), logx.Device(en.Device.ID), logx.Addr(addr), logx.Int("rotated", boolInt(en.Rotated)))
	e.auditAuthed("device.enroll", login, st.raw.RemoteAddr().String(), "", en.Device)
	return Result{
		Session: sess,
		Reply:   &wire.Enrolled{DeviceToken: en.Token, WelcomeBody: e.welcomeBody(login, int(interval/time.Second))},
	}
}

// Register is `register` (19 item AQ): the account and its first device in one exchange, by an
// invitation. The checks run in the contract order and the first failure is the answer, with nothing
// stored and nothing consumed: the rate, the invitation, the cap on accounts, the login, the password
// policy. The account, its first device and the use of the invitation are applied together or not at all.
func (e *Engine) Register(st *Stream, m *wire.Register) Result {
	unlock := e.ops.LockAccountUse()
	defer unlock()
	addr := st.Addr()
	login, loginOK := accounts.NormalizeLogin(m.Login)
	regDev := accounts.Device{ID: m.DeviceID, Name: m.DeviceName, Product: m.Product, ProductVersion: m.ProductVersion}
	refused := func(r wire.Reason) Result {
		e.cfg.Log.Info("register-refused", logx.Login(login), logx.Addr(addr), logx.Text("reason", string(r)))
		e.auditAuthed("account.register", login, st.raw.RemoteAddr().String(), string(r), regDev)
		return Result{Refuse: r}
	}

	// 1. the rate: a password-like secret is about to be checked
	if !e.cfg.Accounts.Pacer().Wait(m.Login, addr) {
		return refused(wire.ReasonRateLimited)
	}

	// 2. the invitation: a one-time code (used only by the registration that succeeds), or the shared
	// password (a memory-hard check, inside the bound)
	// (each is read under either spelling: `invitation` / `invitationPassword` of item AQ, or the first
	// names of this server, `invitationCode` / `sharedPassword`; Decode refuses a frame with both kinds)
	var kind, code string
	var shared *accounts.SharedInvitationAuthorization
	if offered := m.Code(); offered != "" {
		k, err := e.cfg.Accounts.OneTimeInvitation(offered)
		if err != nil {
			e.cfg.Log.Info("register-refused", logx.Login(login), logx.Addr(addr), logx.Invitation(offered),
				logx.Text("reason", string(wire.ReasonInvitationInvalid)))
			return Result{Refuse: wire.ReasonInvitationInvalid}
		}
		kind, code = k, offered
	} else {
		var k string
		ok, err := e.cfg.Verifier.Run(func() bool {
			var verr error
			shared, verr = e.cfg.Accounts.AuthorizeSharedInvitation(m.Shared())
			if verr == nil {
				k = shared.Kind()
			}
			return verr == nil
		})
		if err != nil {
			return refused(wire.ReasonCapacity)
		}
		if !ok {
			return refused(wire.ReasonInvitationInvalid)
		}
		kind = k
	}

	// 3. the cap on accounts
	if e.cfg.Accounts.AccountCount() >= e.cfg.Accounts.Policy().MaxAccounts {
		return refused(wire.ReasonLimitReached)
	}

	// 4. the login: its form, and that it is free (told only now that the invitation is proven)
	if !loginOK || e.cfg.Accounts.Exists(login) {
		return refused(wire.ReasonLoginTaken)
	}

	// 5. the password policy
	if err := password.Check(m.Password); err != nil {
		return refused(wire.ReasonPasswordPolicy)
	}
	rec, err := e.hashBounded(m.Password)
	switch {
	case errors.Is(err, limits.ErrBusy):
		return refused(wire.ReasonCapacity)
	case err != nil:
		return refused(wire.ReasonPasswordPolicy)
	}

	en, err := e.cfg.Accounts.RegisterAccount(accounts.RegisterSpec{
		Login: login, PasswordRecord: rec, Kind: kind, InvitationCode: code, SharedInvitation: shared,
		Device: deviceSpec(login, m.DeviceID, m.DeviceName, m.Product, m.ProductVersion, m.Platform, m.Roles, m.Capabilities, m.Receiver, m.E2EKey, m.Circle),
	})
	switch {
	case errors.Is(err, accounts.ErrInvitationInvalid):
		return refused(wire.ReasonInvitationInvalid) // used or withdrawn between the check and the write
	case errors.Is(err, accounts.ErrLimit):
		return refused(wire.ReasonLimitReached)
	case errors.Is(err, accounts.ErrExists):
		return refused(wire.ReasonLoginTaken)
	case errors.Is(err, accounts.ErrIDCollision):
		e.cfg.Log.Info("register-refused", logx.Login(login), logx.Device(m.DeviceID), logx.Text("reason", string(wire.ReasonIDCollision)))
		return Result{Refuse: wire.ReasonIDCollision}
	case err != nil:
		e.cfg.Log.Error("register-failed", logx.Login(login), logx.Text("error", err.Error()))
		return Result{Silent: true}
	}

	sess, interval := e.admit(st, en.Device, m.KeepaliveSeconds)
	e.auditAuthed("account.register", login, st.raw.RemoteAddr().String(), "", en.Device)
	if code != "" {
		e.cfg.Log.State("registered", logx.Login(login), logx.Device(en.Device.ID), logx.Addr(addr), logx.Invitation(code), logx.Text("kind", kind))
	} else {
		e.cfg.Log.State("registered", logx.Login(login), logx.Device(en.Device.ID), logx.Addr(addr), logx.Text("via", "shared-invitation"), logx.Text("kind", kind))
	}
	return Result{
		Session: sess,
		Reply:   &wire.Enrolled{DeviceToken: en.Token, WelcomeBody: e.welcomeBody(login, int(interval/time.Second))},
	}
}

func boolInt(b bool) int {
	if b {
		return 1
	}
	return 0
}

// knownRoles keeps only the roles of 6.1, as wire.KnownRoles lists them: the four of the first edition,
// `clipboard` (item BV) and `notes` (1.13 item FI).
func knownRoles(in []string) []string {
	var out []string
	for _, r := range in {
		for _, k := range wire.KnownRoles {
			if r == k {
				out = append(out, r)
				break
			}
		}
	}
	return out
}

// refreshVersion stores the version a `hello` names over the enrolled one (DEVICE-EXCHANGE 1.51 item JM) and
// returns the version the record now holds. A version that cannot be kept never refuses the `hello`.
func (e *Engine) refreshVersion(dev accounts.Device, version string) string {
	changed, err := e.cfg.Accounts.SetProductVersion(dev.Account, dev.ID, version)
	if err == nil && changed {
		err = e.cfg.Dir.SetProductVersion(dev.Account, dev.ID, version)
	}
	if err != nil {
		e.cfg.Log.Info("version-not-kept", logx.Device(dev.ID), logx.Text("reason", err.Error()))
		return dev.ProductVersion
	}
	if changed {
		return version
	}
	return dev.ProductVersion
}

// Hello is `hello` (5.2): the device found by deviceId alone, the SHA-256 of the presented token
// compared in constant time. The token is judged before the failed-attempt buckets are consulted:
// checking it runs only one SHA-256 and constant-time compare under a read lock (no password hash),
// after limits.Connection and TLS, so wrong hellos behind a shared address cannot lock out a neighbour
// holding a valid, signed-out, or revoked token. A token that matches the hash of a revoked device is
// `device-revoked` and the dead token of a signed-out device is `signed-out` (19 item AT); neither
// holder is guessing, so neither spends the address or account failure buckets. Every other failure is
// `bad-credentials` (or `rate-limited` once the address or account failure bucket is empty), so the
// reason cannot tell a stranger that a deviceId ever existed.
func (e *Engine) Hello(st *Stream, m *wire.Hello) (result Result) {
	unlock := e.ops.LockAccountUse()
	defer unlock()
	defer func() {
		ev := logx.AuditEvent{Op: "device.hello", Remote: st.raw.RemoteAddr().String(), Transport: st.Transport(), Status: logx.AuditRefusal(string(result.Refuse))}
		if result.Session != nil {
			auditSession(&ev, result.Session)
			ev.Status = logx.AuditStatusOK
		}
		e.audit(ev)
	}()
	addr := st.Addr()
	dev, status := e.cfg.Accounts.Hello(m.DeviceID, m.DeviceToken)
	switch status {
	case accounts.HelloOK:
		interval := e.p.clampKeepalive(m.KeepaliveSeconds)
		e.track(dev.ID, st)
		dev.ProductVersion = e.refreshVersion(dev, m.ProductVersion)
		return Result{
			Session: &Session{
				Account: dev.Account, DeviceID: dev.ID, Keepalive: interval,
				AuthedAt: e.now(), AuthSeq: e.authSeq.Add(1),
				DeviceName: dev.Name, Product: dev.Product, ProductVersion: dev.ProductVersion,
			},
			Reply: &wire.Welcome{WelcomeBody: e.welcomeBody(dev.Account, int(interval/time.Second))},
		}
	case accounts.HelloSignedOut:
		// the holder of the token this device was given is no guesser: it learns why and signs in again
		e.cfg.Log.Info("hello-refused", logx.Device(m.DeviceID), logx.Addr(addr), logx.Text("reason", string(wire.ReasonSignedOut)))
		return Result{Refuse: wire.ReasonSignedOut}
	case accounts.HelloRevoked:
		// the holder of the revoked device's token is no guesser either: it learns device-revoked without
		// spending the address or account failure buckets, leaving neighbours behind the same address untouched
		e.cfg.Log.Info("hello-refused", logx.Device(m.DeviceID), logx.Addr(addr), logx.Text("reason", string(wire.ReasonDeviceRevoked)))
		return Result{Refuse: wire.ReasonDeviceRevoked}
	}
	reason := wire.ReasonBadCredentials
	if !e.cfg.Limiter.Allow(addr, limits.FailedAuth) {
		reason = wire.ReasonRateLimited
	} else if dev.Account != "" && !e.cfg.LoginLimiter.Allow(dev.Account, limits.FailedHello) {
		reason = wire.ReasonRateLimited
	}
	e.cfg.Log.Info("hello-refused", logx.Device(m.DeviceID), logx.Addr(addr), logx.Text("reason", string(reason)))
	return Result{Refuse: reason}
}
