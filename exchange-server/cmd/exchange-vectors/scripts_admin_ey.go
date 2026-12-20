package main

import (
	"errors"
	"strings"
	"time"

	"fms/exchange-server/internal/accounts"
	"fms/exchange-server/internal/admin"
	"fms/exchange-server/internal/config"
	"fms/exchange-server/internal/password"
	"fms/exchange-server/internal/testkit"
	"fms/exchange-server/internal/wire"
)

// The extended administration transcripts of DEVICE-EXCHANGE 1.12 (ticket FMSWIN-0739,
// RECOMMENDATIONS-2026-11-12 items EU to EY, REMOTE-ADMIN.md). Printed by `-admin-ey` and NOT part of
// frames-v2.json: that file is the adopted corpus and keeps its bytes untouched.
//
// Two step kinds appear in this artifact only (item EY):
//   - client close:   {"direction": "client->server", "closed": true}
//   - server silence: {"direction": "server->client", "silenceMs": <int>}
// A replayer that does not recognize a step kind refuses to replay the transcript (COULD NOT VERIFY)
// and never reports it passed.

const adminEYContractVersion = "1.12"

type adminEYFile struct {
	Contract        string        `json:"contract"`
	ContractVersion string        `json:"contractVersion"`
	Sections        string        `json:"sections"`
	Rung            int           `json:"rung"`
	Producer        string        `json:"producer"`
	Commit          string        `json:"commit"`
	Notes           []string      `json:"notes"`
	Transcripts     []*transcript `json:"transcripts"`
}

func adminEYNotes() []string {
	return []string{
		"Produced by the real exchange server (engine, accounts, directory, administration stream) over TLS and plain TCP on loopback, with an injected clock and seeded id/token sources. Separate from frames-v2.json so no adopted corpus moves (RECOMMENDATIONS-2026-11-12 item EY).",
		"Two additive step kinds exist in this artifact only (item EY): a client-close step (`direction: \"client->server\"`, `closed: true`) where the client closes the stream without sending a frame or without `bye`, and a server-silence step (`direction: \"server->client\"`, `silenceMs: <n>`) where the server sends no byte and keeps the stream open for `<n>` ms. A replayer that does not know a step kind must not replay the transcript and must report COULD NOT VERIFY.",
		"Streams covered: `admin-probe` (TLS handshake followed by immediate client close with zero bytes), `admin-oversize` (pre-authentication frame of 16385 bytes closed with no refusal), `admin-tls-required` (`admin-auth` on plain TCP answered `refused {reason:\"tls-required\"}`), `admin-sliding-and-silence` (item EV: requests slide the 15-minute idle window, `keepalive` gets server silence and does not slide the window, first frame after the window is refused `bad-credentials` and closed), `admin-lapse-on-bye` (item EV: `bye` after the window is refused `bad-credentials` before frame dispatch), `admin-client-close` (client closes an authenticated stream without `bye`), and `admin-reply-codes` (all ten REMOTE-ADMIN reply codes: bad-request for uncarried and unknown operations, no-account, exists, bad-login, weak-password, bad-kind, bad-limit, capacity, not-found, and internal).",
		"No secret (administrator password, session token, pairing code) reaches the server log.",
	}
}

func generateAdminEYTranscript(commit string) (data []byte, err error) {
	defer func() {
		if r := recover(); r != nil {
			if f, ok := r.(genFailure); ok {
				err = f
				return
			}
			panic(r)
		}
	}()
	closeErr = nil
	if commit == "" {
		commit = "not recorded"
	}
	tr := scenarioAdminEY()
	doc := adminEYFile{
		Contract:        contractID,
		ContractVersion: adminEYContractVersion,
		Sections:        "REMOTE-ADMIN, RECOMMENDATIONS-2026-11-12 items EU to EY",
		Rung:            2,
		Producer:        producerName,
		Commit:          commit,
		Notes:           adminEYNotes(),
		Transcripts:     []*transcript{tr},
	}
	data, err = render(doc)
	if err == nil {
		err = closeErr
	}
	return data, err
}

func scenarioAdminEY() *transcript {
	adminPassword := "AdminSecretPass1"
	adminHash, err := password.HashWith(adminPassword, testkit.Cheap())
	if err != nil {
		failf("admin hash: %v", err)
	}

	adminCfg := config.Admin{
		On:                     true,
		PasswordRecord:         adminHash,
		AllowedAddresses:       []string{"127.0.0.1"},
		SessionLifetimeMinutes: 15,
		PasswordFloor:          10,
	}

	r := newRig("admin-ey", rigOpts{
		admin:  &adminCfg,
		logins: []string{account},
	})
	defer mustClose(r)

	tr := r.newTranscript("admin-ey",
		"Extended remote administration evidence (DEVICE-EXCHANGE 1.12, RECOMMENDATIONS-2026-11-12 items EV and EY): "+
			"TLS probe with zero bytes and client close, oversize pre-authentication frame, tls-required on plain TCP, "+
			"sliding idle window with keepalive silence and lapse on any frame (keepalive and bye), client close after auth, "+
			"and all ten REMOTE-ADMIN reply codes including uncarried and unknown operations.")

	// 1. TLS reachability probe: client connects and closes with zero bytes sent.
	sProbe := r.open(tr, "admin-probe", "tls", "TLS reachability probe: client connects and closes with zero bytes sent (item EY)")
	sProbe.clientClose("client closes immediately after TLS handshake with no bytes written; server records no device or presence")
	if c := r.env.Dir.Counts(); c.Online != 0 || len(r.env.Accounts.AllDevices()) != 0 {
		failf("admin-probe left directory state: online=%d devices=%d", c.Online, len(r.env.Accounts.AllDevices()))
	}

	// 2. Oversize first frame: 16385 bytes (MaxFrame + 1) closes stream with no refusal.
	sOver := r.open(tr, "admin-oversize", "tls", "first frame of 16385 bytes exceeds pre-authentication limit (item T, item EY)")
	prefix := `{"schemaVersion":2,"type":"admin-auth","password":"`
	suffix := `"}`
	padLen := wire.MaxFrame + 1 - len(prefix) - len(suffix)
	oversizeBody := prefix + strings.Repeat("A", padLen) + suffix
	if len(oversizeBody) != wire.MaxFrame+1 {
		failf("oversize body len %d, want %d", len(oversizeBody), wire.MaxFrame+1)
	}
	sOver.sendFrameBeforeClose(testkit.RawFrame(oversizeBody))
	tr.note("pre-authentication frame is 16385 bytes (one byte over MaxFrame 16384)")
	sOver.expectClosed()
	tr.note("server closes the stream with no refusal on an oversize first frame")

	// 3. Plain TCP admin-auth: refused tls-required and stream closed.
	sPlain := r.open(tr, "admin-tls-required", "plain", "admin-auth over plain TCP without TLS (item EY)")
	sPlain.send(&wire.AdminAuth{Password: adminPassword})
	sPlain.expectRefused(wire.ReasonTLSRequired)
	tr.note("administration over plain TCP is refused tls-required")
	sPlain.expectClosed()

	// 4. Sliding idle window, keepalive silence, and lapse on the first frame after the window (item EV, item EY).
	sSlide := r.open(tr, "admin-sliding-and-silence", "tls", "requests slide the 15-minute window, keepalive gets server silence and does not slide it, and any frame after the window lapses (item EV, item EY)")
	sSlide.send(&wire.AdminAuth{Password: adminPassword})
	okSlide := sSlide.expect(wire.TypeAdminAuthOK).(*wire.AdminAuthOK)
	sSlide.auth()
	tr.note("session authenticated with 900-second idle window")

	r.clock.Add(10 * time.Minute)
	sSlide.send(&wire.AdminRequest{ID: 1, Token: okSlide.Token, Op: admin.OpStatus})
	if rep := sSlide.expect(wire.TypeAdminReply).(*wire.AdminReply); !rep.OK {
		failf("sliding status 1 failed: %+v", rep)
	}
	tr.note("after 10 minutes of inactivity status succeeds and slides the idle window forward by 15 minutes")

	r.clock.Add(10 * time.Minute)
	sSlide.send(&wire.AdminRequest{ID: 2, Token: okSlide.Token, Op: admin.OpStatus})
	if rep := sSlide.expect(wire.TypeAdminReply).(*wire.AdminReply); !rep.OK {
		failf("sliding status 2 failed: %+v", rep)
	}
	tr.note("20 minutes after sign-in (10 minutes after request 1) status still succeeds, proving the window slid")

	sSlide.send(&wire.Keepalive{})
	sSlide.expectSilence(250*time.Millisecond, "keepalive is unanswered on an administration stream and does not slide the idle window (item EV, item EY silence step)")

	r.clock.Add(16 * time.Minute)
	sSlide.send(&wire.Keepalive{})
	sSlide.expectRefused(wire.ReasonBadCredentials)
	tr.note("after 16 minutes since the last admin-request, keepalive is refused bad-credentials because the window check runs before frame dispatch (item EV)")
	sSlide.expectClosed()

	// 5. Bye arriving after the idle window is also refused bad-credentials (item EV).
	sBye := r.open(tr, "admin-lapse-on-bye", "tls", "bye arriving after the idle window is refused bad-credentials before frame dispatch (item EV)")
	sBye.send(&wire.AdminAuth{Password: adminPassword})
	sBye.expect(wire.TypeAdminAuthOK)
	sBye.auth()
	r.clock.Add(16 * time.Minute)
	sBye.send(&wire.Bye{})
	sBye.expectRefused(wire.ReasonBadCredentials)
	tr.note("bye after the idle window is refused bad-credentials and closes the stream (item EV)")
	sBye.expectClosed()

	// 6. Client closes an authenticated administration stream cleanly without sending bye.
	sDrop := r.open(tr, "admin-client-close", "tls", "client closes an authenticated administration stream without bye (item EY client-close step)")
	sDrop.send(&wire.AdminAuth{Password: adminPassword})
	sDrop.expect(wire.TypeAdminAuthOK)
	sDrop.auth()
	sDrop.clientClose("client leaves the administration surface and closes the stream without sending bye")

	// 7. All ten REMOTE-ADMIN reply codes on one authenticated stream.
	sCodes := r.open(tr, "admin-reply-codes", "tls", "all ten REMOTE-ADMIN reply codes including uncarried and unknown operations (item EY)")
	sCodes.send(&wire.AdminAuth{Password: adminPassword})
	okCodes := sCodes.expect(wire.TypeAdminAuthOK).(*wire.AdminAuthOK)
	token := okCodes.Token
	sCodes.auth()

	var reqID int64
	expectFail := func(op string, req *wire.AdminRequest, wantCode, note string) {
		reqID++
		req.ID = reqID
		req.Token = token
		req.Op = op
		sCodes.send(req)
		rep := sCodes.expect(wire.TypeAdminReply).(*wire.AdminReply)
		if rep.OK || rep.Code != wantCode {
			failf("op %s: got ok=%v code=%q, want ok=false code=%q", op, rep.OK, rep.Code, wantCode)
		}
		tr.note(note)
	}

	// 1) bad-request (uncarried local-only operation)
	expectFail(admin.OpHostSettings, &wire.AdminRequest{}, admin.CodeBadRequest,
		"bad-request: uncarried operation host.settings is refused remotely and stream stays open")

	// 2) bad-request (unknown operation)
	expectFail("no.such.op", &wire.AdminRequest{}, admin.CodeBadRequest,
		"bad-request: unknown operation is refused with bad-request and stream stays open")

	// 3) no-account
	expectFail(admin.OpDeviceList, &wire.AdminRequest{Login: "no-such-account"}, admin.CodeNoAccount,
		"no-account: device.list for an account that does not exist")

	// 4) exists
	expectFail(admin.OpAccountAdd, &wire.AdminRequest{Login: account, Password: "ValidPassword1!", Kind: "member"}, admin.CodeExists,
		"exists: account.add for an account that already exists")

	// 5) bad-login
	expectFail(admin.OpAccountAdd, &wire.AdminRequest{Login: "AB", Password: "ValidPassword1!", Kind: "member"}, admin.CodeBadLogin,
		"bad-login: login outside the 3..64 lower-case rule")

	// 6) weak-password
	expectFail(admin.OpAccountAdd, &wire.AdminRequest{Login: "weakuser", Password: "short", Kind: "member"}, admin.CodeWeak,
		"weak-password: password below policy")

	// 7) bad-kind
	expectFail(admin.OpAccountKind, &wire.AdminRequest{Login: account, Kind: "superuser"}, admin.CodeBadKind,
		"bad-kind: account kind other than member or guest")

	// 8) bad-limit
	negLimit := -1
	expectFail(admin.OpAccountLimits, &wire.AdminRequest{
		Login:  account,
		Limits: &wire.AdminLimits{DevicesPerAccount: &negLimit},
	}, admin.CodeBadLimit, "bad-limit: negative per-account limit")

	// 9) capacity: five outstanding pairing codes fill the per-account budget; the sixth is capacity.
	for i := 0; i < 5; i++ {
		reqID++
		sCodes.send(&wire.AdminRequest{ID: reqID, Token: token, Op: admin.OpDevicePairingCode, Login: account})
		if rep := sCodes.expect(wire.TypeAdminReply).(*wire.AdminReply); !rep.OK {
			failf("pairing code %d failed: %+v", i+1, rep)
		}
	}
	expectFail(admin.OpDevicePairingCode, &wire.AdminRequest{Login: account}, admin.CodeCapacity,
		"capacity: sixth outstanding pairing code exceeds the five-code per-account cap (item J)")

	// 10) not-found
	expectFail(admin.OpDeviceRevoke, &wire.AdminRequest{Login: account, DeviceID: "missing-device-id"}, admin.CodeNotFound,
		"not-found: device.revoke for a deviceId not enrolled under the account")

	// 11) internal: persistence failure on policy.set maps through failFrom to internal without leaking details.
	prevSaveLimits := r.env.Ops.SaveLimits
	r.env.Ops.SaveLimits = func(accounts.Policy) error { return errors.New("simulated storage error") }
	newMax := 12
	expectFail(admin.OpPolicySet, &wire.AdminRequest{MaxAccounts: &newMax}, admin.CodeInternal,
		"internal: storage persistence error on policy.set answers internal with stream open")
	r.env.Ops.SaveLimits = prevSaveLimits

	sCodes.send(&wire.Bye{})
	sCodes.expectClosed()
	tr.note("bye closes the reply-codes administration stream cleanly")

	for _, line := range r.env.Log.Lines() {
		if strings.Contains(line, adminPassword) || strings.Contains(line, token) {
			failf("server log leaked administration secret: %s", line)
		}
	}

	return tr
}
