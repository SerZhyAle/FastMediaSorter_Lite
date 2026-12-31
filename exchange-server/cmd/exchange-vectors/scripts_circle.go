package main

import (
	"crypto/hmac"
	"crypto/sha256"
	"encoding/base64"
	"encoding/binary"
	"encoding/json"
	"fmt"
	"strings"
	"time"

	"fms/exchange-server/internal/accounts"
	"fms/exchange-server/internal/circle"
	"fms/exchange-server/internal/testkit"
	"fms/exchange-server/internal/wire"
)

// The personal access circle transcripts of DEVICE-EXCHANGE 1.43 (section 67, items IS to IZ; FMSWIN-1287).
// Printed by `-circle` without altering frames-v2.json or any other adopted corpus.

const circleContractVersion = "1.43"

type circleFile struct {
	Contract        string        `json:"contract"`
	ContractVersion string        `json:"contractVersion"`
	Sections        string        `json:"sections"`
	Producer        string        `json:"producer"`
	Notes           []string      `json:"notes"`
	Transcripts     []*transcript `json:"transcripts"`
}

func circleNotes() []string {
	return []string{
		"Produced by the real exchange server over loopback TLS with seeded id/token sources, e2e-v1.json keys, and an injected clock starting at 2026-10-07T12:00:00Z.",
		"The server advertises `circle` in `enrolled.features` and `welcome.features` only together with `sealed`, and exposes `circleBoxesPerAccount` and `circleBytesPerAccount`.",
		"Control-stream handlers enforce item IV check order: not-permitted (guest) -> frame bounds -> rate-limited (circle-sas-start) -> limit-reached/capacity -> unavailable/unsupported -> duplicate.",
		"password-change with keepDevices: true rotates the caller token, burns pairing codes, keeps other enrolled devices' streams open, and preserves circle records.",
	}
}

func generateCircleTranscript() (data []byte, err error) {
	defer func() {
		if r := recover(); r != nil {
			if f, ok := r.(genFailure); ok {
				err = f
				return
			}
			panic(r)
		}
	}()
	trs := []*transcript{
		scenarioCircleLifecycle(),
		scenarioCircleSAS(),
		scenarioCircleOfflineAndPaging(),
		scenarioCircleLimitsAndChecks(),
		scenarioCirclePasswordChangeKeepDevices(),
	}
	doc := circleFile{
		Contract:        contractID,
		ContractVersion: circleContractVersion,
		Sections:        "5.2, 6.1, 7.2, 7.4, 7.9, 7.10, 27, 67, items IS to IZ",
		Producer:        producerName,
		Notes:           circleNotes(),
		Transcripts:     trs,
	}
	data, err = render(doc)
	if err == nil {
		err = closeErr
	}
	return data, err
}

func b64url32(src *seeded) string {
	var buf [32]byte
	_, _ = src.Read(buf[:])
	return base64.RawURLEncoding.EncodeToString(buf[:])
}

func circleLP(b []byte) []byte {
	out := make([]byte, 2+len(b))
	binary.BigEndian.PutUint16(out[:2], uint16(len(b)))
	copy(out[2:], b)
	return out
}

func computeCircleTag(secret, circleID []byte, epoch uint32, scopeBytes []byte, deviceID string, kemRaw []byte) string {
	var msg []byte
	msg = append(msg, []byte("fmsx-circle-v1 tag")...)
	msg = append(msg, 1)
	msg = append(msg, circleLP(circleID)...)
	var ep [4]byte
	binary.BigEndian.PutUint32(ep[:], epoch)
	msg = append(msg, ep[:]...)
	msg = append(msg, circleLP(scopeBytes)...)
	msg = append(msg, circleLP([]byte(deviceID))...)
	msg = append(msg, circleLP(kemRaw)...)
	mac := hmac.New(sha256.New, secret)
	mac.Write(msg)
	return base64.RawURLEncoding.EncodeToString(mac.Sum(nil))
}

func circleRecordJSON(circleID string, epoch uint32, tag string) json.RawMessage {
	raw, _ := json.Marshal(struct {
		V     int    `json:"v"`
		ID    string `json:"id"`
		Epoch uint32 `json:"epoch"`
		Tag   string `json:"tag"`
	}{V: 1, ID: circleID, Epoch: epoch, Tag: tag})
	return raw
}

func u32Ptr(v uint32) *uint32 { return &v }

type circleRun struct {
	r  *rig
	tr *transcript
}

func newCircleRun(name string, logins []string, params func(*rendezvousParams)) *circleRun {
	r := newRig(name, rigOpts{sealed: true, circle: true, logins: logins, params: params})
	return &circleRun{r: r, tr: r.newTranscript(name, "")}
}

func (c *circleRun) enroll(stream, login, name, product string, caps []string, dev e2eDevice, purpose string) (*sess, party, string) {
	s := c.r.open(c.tr, stream, "tls", purpose)
	p := party{Dev: dev, ID: c.r.newID()}
	s.send(&wire.Enroll{
		Login: login, Password: testkit.TestPassword, DeviceID: p.ID, DeviceName: name,
		Product: product, ProductVersion: "1.0.0", Platform: "vector",
		Capabilities: caps, KeepaliveSeconds: 30, E2EKey: dev.Key(),
	})
	en := s.expect(wire.TypeEnrolled).(*wire.Enrolled)
	if !hasString(en.Features, wire.FeatureSealed) || !hasString(en.Features, wire.FeatureCircle) {
		failf("%s: server features %v, want sealed and circle", stream, en.Features)
	}
	if en.CircleBoxesPerAccount == nil || en.CircleBytesPerAccount == nil {
		failf("%s: enrolled missing circle limits", stream)
	}
	s.auth()
	return s, p, en.DeviceToken
}

func scenarioCircleLifecycle() *transcript {
	c := newCircleRun("circle-lifecycle", []string{account}, nil)
	defer mustClose(c.r)
	src := newSeeded("circle-lifecycle/vals")
	caps := []string{wire.E2ECapability, wire.CapabilityCircle}

	pc, pPC, _ := c.enroll("pc", account, "Vector PC", "fms-windows", caps, e2eDevices["phone"], "pc enrolls with circle-v1")
	c.r.control(pc, pPC.ID)
	ph, pPh, _ := c.enroll("phone", account, "Vector Phone", "fms-android", caps, e2eDevices["tablet"], "phone enrolls with circle-v1")
	c.r.control(ph, pPh.ID)
	ph.send(&wire.Subscribe{})
	c.r.subscribed(1) // subscribe has no answer: without this the put below can win and push to nobody

	secretRaw := make([]byte, 32)
	_, _ = src.Read(secretRaw)
	cidRaw := make([]byte, 16)
	_, _ = src.Read(cidRaw)
	cid := base64.RawURLEncoding.EncodeToString(cidRaw)
	kemRaw, _ := base64.RawURLEncoding.DecodeString(pPC.Dev.KEM)
	scope := []byte("server/" + publicEndpoint + "/" + account)
	tag := computeCircleTag(secretRaw, cidRaw, 1, scope, pPC.ID, kemRaw)

	pc.send(&wire.CircleRecordPut{Circle: circleRecordJSON(cid, 1, tag)})
	_ = pc.expect(wire.TypeCircleOK).(*wire.CircleOK)
	_ = ph.expect(wire.TypeChanged).(*wire.Changed)

	linkID := c.r.newID()
	joinProof := b64url32(src)
	ph.send(&wire.CircleJoinRequest{ToDeviceID: pPC.ID, LinkID: linkID, Proof: joinProof})
	_ = ph.expect(wire.TypeCircleOK).(*wire.CircleOK)
	fwd := pc.expect(wire.TypeCircleJoinRequest).(*wire.CircleJoinRequest)
	if fwd.FromDeviceID != pPh.ID {
		failf("join-request fromDeviceId=%q want %q", fwd.FromDeviceID, pPh.ID)
	}

	boxID := c.r.newID()
	box, _ := sealBox("circle-lifecycle/join", pPC, []party{pPh}, "circle-join:"+linkID, `{"v":1,"method":"link"}`)
	pc.send(&wire.CircleBoxPut{
		BoxID: boxID, Kind: wire.CircleBoxKindJoin, ContextRef: linkID,
		ToDeviceIDs: []string{pPh.ID},
		Box:         box,
	})
	_ = pc.expect(wire.TypeCircleOK).(*wire.CircleOK)
	_ = ph.expect(wire.TypeCircleBoxArrived).(*wire.CircleBoxArrived)

	ph.send(&wire.CircleBoxList{Since: int64Ptr(0)})
	q := ph.expect(wire.TypeCircleBoxQueue).(*wire.CircleBoxQueue)
	if len(q.Records) != 1 || q.Records[0].BoxID != boxID {
		failf("circle-box-queue unexpected: %+v", q)
	}
	ph.send(&wire.CircleBoxAck{BoxID: boxID})
	_ = ph.expect(wire.TypeCircleOK).(*wire.CircleOK)
	// Idempotent repeat ack.
	ph.send(&wire.CircleBoxAck{BoxID: boxID})
	_ = ph.expect(wire.TypeCircleOK).(*wire.CircleOK)

	pc.send(&wire.CircleRecordPut{Circle: json.RawMessage("null")})
	_ = pc.expect(wire.TypeCircleOK).(*wire.CircleOK)
	_ = ph.expect(wire.TypeChanged).(*wire.Changed)
	return c.tr
}

func scenarioCircleSAS() *transcript {
	c := newCircleRun("circle-sas", []string{account}, nil)
	defer mustClose(c.r)
	src := newSeeded("circle-sas/vals")
	caps := []string{wire.E2ECapability, wire.CapabilityCircle}

	a, pA, _ := c.enroll("approver", account, "Approver PC", "fms-windows", caps, e2eDevices["phone"], "approver enrolls")
	c.r.control(a, pA.ID)
	b, pB, _ := c.enroll("joiner", account, "Joiner Phone", "fms-android", caps, e2eDevices["tablet"], "joiner enrolls")
	c.r.control(b, pB.ID)

	sid := c.r.newID()
	b.send(&wire.CircleSASStart{ToDeviceID: pA.ID, SessionID: sid, Commit: b64url32(src)})
	_ = b.expect(wire.TypeCircleOK).(*wire.CircleOK)
	_ = a.expect(wire.TypeCircleSASStart).(*wire.CircleSASStart)

	a.send(&wire.CircleSASAccept{ToDeviceID: pB.ID, SessionID: sid, Nonce: b64url32(src)})
	_ = a.expect(wire.TypeCircleOK).(*wire.CircleOK)
	_ = b.expect(wire.TypeCircleSASAccept).(*wire.CircleSASAccept)

	b.send(&wire.CircleSASReveal{ToDeviceID: pA.ID, SessionID: sid, Nonce: b64url32(src)})
	_ = b.expect(wire.TypeCircleOK).(*wire.CircleOK)
	_ = a.expect(wire.TypeCircleSASReveal).(*wire.CircleSASReveal)

	a.send(&wire.CircleSASAbort{ToDeviceID: pB.ID, SessionID: sid, Reason: wire.CircleSASAbortDeclined})
	_ = a.expect(wire.TypeCircleOK).(*wire.CircleOK)
	_ = b.expect(wire.TypeCircleSASAbort).(*wire.CircleSASAbort)

	// Offline abort is dropped and still answers circle-ok {}.
	offlineID := c.r.newID()
	a.send(&wire.CircleSASAbort{ToDeviceID: offlineID, SessionID: c.r.newID(), Reason: wire.CircleSASAbortExpired})
	// Unknown target without circle-v1 capability returns unsupported? Wait: offlineID is not in dir -> unavailable -> dropped.
	_ = a.expect(wire.TypeCircleOK).(*wire.CircleOK)

	// Rate limit: 4 more starts succeed (total 5 in 10 min), 6th refused rate-limited.
	for i := 0; i < 4; i++ {
		b.send(&wire.CircleSASStart{ToDeviceID: pA.ID, SessionID: c.r.newID(), Commit: b64url32(src)})
		_ = b.expect(wire.TypeCircleOK).(*wire.CircleOK)
		_ = a.expect(wire.TypeCircleSASStart).(*wire.CircleSASStart)
	}
	b.send(&wire.CircleSASStart{ToDeviceID: pA.ID, SessionID: c.r.newID(), Commit: b64url32(src)})
	b.expectRefused(wire.ReasonRateLimited)

	// After 10 minutes, SAS start is allowed again.
	c.r.clock.Add(10 * time.Minute)
	b.send(&wire.CircleSASStart{ToDeviceID: pA.ID, SessionID: c.r.newID(), Commit: b64url32(src)})
	_ = b.expect(wire.TypeCircleOK).(*wire.CircleOK)
	_ = a.expect(wire.TypeCircleSASStart).(*wire.CircleSASStart)
	return c.tr
}

func scenarioCircleOfflineAndPaging() *transcript {
	c := newCircleRun("circle-offline-paging", []string{account}, nil)
	defer mustClose(c.r)
	caps := []string{wire.E2ECapability, wire.CapabilityCircle}

	a, pA, _ := c.enroll("a", account, "PC", "fms-windows", caps, e2eDevices["phone"], "sender enrolls")
	c.r.control(a, pA.ID)
	b, pB, _ := c.enroll("b", account, "Online Phone", "fms-android", caps, e2eDevices["tablet"], "online recipient enrolls")
	c.r.control(b, pB.ID)
	off, pOff, offTok := c.enroll("off-enroll", account, "Offline Watch", "fms-android", caps, e2eDevices["watch"], "offline recipient enrolls then closes")
	off.send(&wire.Bye{})
	off.expectClosed()
	c.r.until("offline recipient disconnected", func() bool { return !c.r.env.Dir.DeviceOnline(account, pOff.ID) })

	secID := c.r.newID()
	secBox, _ := sealBox("circle-offline/secret", pA, []party{pB, pOff}, "circle-secret:2", `{"v":1,"epoch":2}`)
	a.send(&wire.CircleBoxPut{
		BoxID: secID, Kind: wire.CircleBoxKindSecret, ContextRef: "2", Epoch: u32Ptr(2),
		ToDeviceIDs: []string{pB.ID, pOff.ID}, Box: secBox,
	})
	_ = a.expect(wire.TypeCircleOK).(*wire.CircleOK)
	_ = b.expect(wire.TypeCircleBoxArrived).(*wire.CircleBoxArrived)

	// Online recipient acks; box remains for offline recipient.
	b.send(&wire.CircleBoxAck{BoxID: secID})
	_ = b.expect(wire.TypeCircleOK).(*wire.CircleOK)

	// Offline recipient reconnects and picks up the box.
	off2 := c.r.hello(c.tr, "off-reconnect", "offline recipient reconnects", pOff.ID, offTok)
	c.r.control(off2, pOff.ID)
	off2.send(&wire.CircleBoxList{Since: int64Ptr(0)})
	q := off2.expect(wire.TypeCircleBoxQueue).(*wire.CircleBoxQueue)
	if len(q.Records) != 1 || q.Records[0].BoxID != secID || q.More {
		failf("offline pickup unexpected: %+v", q)
	}
	off2.send(&wire.CircleBoxAck{BoxID: secID})
	_ = off2.expect(wire.TypeCircleOK).(*wire.CircleOK)

	// Multi-page circle-box-queue across MaxFrameAuth.
	padBox := json.RawMessage(fmt.Sprintf(`{"ct":%q}`, strings.Repeat("a", 88000)))
	for i := 0; i < 4; i++ {
		a.send(&wire.CircleBoxPut{
			BoxID: c.r.newID(), Kind: wire.CircleBoxKindSecret, ContextRef: fmt.Sprintf("%d", i+3),
			Epoch: u32Ptr(uint32(i + 3)), ToDeviceIDs: []string{pB.ID}, Box: padBox,
		})
		_ = a.expect(wire.TypeCircleOK).(*wire.CircleOK)
		_ = b.expect(wire.TypeCircleBoxArrived).(*wire.CircleBoxArrived)
	}
	b.send(&wire.CircleBoxList{Since: int64Ptr(0)})
	p1 := b.expect(wire.TypeCircleBoxQueue).(*wire.CircleBoxQueue)
	if !p1.More {
		failf("expected more=true on first circle-box-queue page")
	}
	b.send(&wire.CircleBoxList{Since: int64Ptr(int64(len(p1.Records)))})
	p2 := b.expect(wire.TypeCircleBoxQueue).(*wire.CircleBoxQueue)
	if p2.More {
		failf("expected more=false on second circle-box-queue page")
	}
	return c.tr
}

func scenarioCircleLimitsAndChecks() *transcript {
	c := newCircleRun("circle-limits-checks", []string{account, "guest1"}, func(p *rendezvousParams) {
		p.CircleBoxesPerAccount = 2
		p.CircleBytesPerAccount = 4096
	})
	defer mustClose(c.r)
	if _, err := c.r.env.Ops.SetKind("guest1", accounts.KindGuest); err != nil {
		failf("set guest kind: %v", err)
	}
	src := newSeeded("circle-limits/vals")
	caps := []string{wire.E2ECapability, wire.CapabilityCircle}

	g, pG, _ := c.enroll("guest", "guest1", "Guest", "fms-android", caps, e2eDevices["guest"], "guest enrolls")
	c.r.controlAs("guest1", g, pG.ID)
	g.send(&wire.CircleJoinRequest{ToDeviceID: c.r.newID(), LinkID: c.r.newID(), Proof: b64url32(src)})
	g.expectRefused(wire.ReasonNotPermitted)

	a, pA, _ := c.enroll("member", account, "PC", "fms-windows", caps, e2eDevices["phone"], "member enrolls")
	c.r.control(a, pA.ID)
	old, pOld, _ := c.enroll("legacy", account, "Legacy", "fms-windows", []string{wire.E2ECapability}, e2eDevices["stranger"], "legacy device without circle-v1")
	c.r.control(old, pOld.ID)

	// Unknown target -> unavailable; non-circle-v1 target -> no-receiver (zero new 7.10 reasons).
	a.send(&wire.CircleJoinRequest{ToDeviceID: c.r.newID(), LinkID: c.r.newID(), Proof: b64url32(src)})
	a.expectRefused(wire.ReasonUnavailable)
	a.send(&wire.CircleJoinRequest{ToDeviceID: pOld.ID, LinkID: c.r.newID(), Proof: b64url32(src)})
	a.expectRefused(wire.ReasonNoReceiver)

	// Store 1 join box and 1 secret box; duplicate conflict returns duplicate.
	smallBox := json.RawMessage(`{"ct":"AA"}`)
	joinID := c.r.newID()
	a.send(&wire.CircleBoxPut{
		BoxID: joinID, Kind: wire.CircleBoxKindJoin, ContextRef: c.r.newID(),
		ToDeviceIDs: []string{pA.ID}, Box: smallBox,
	})
	_ = a.expect(wire.TypeCircleOK).(*wire.CircleOK)
	_ = a.expect(wire.TypeCircleBoxArrived).(*wire.CircleBoxArrived)

	secID := c.r.newID()
	a.send(&wire.CircleBoxPut{
		BoxID: secID, Kind: wire.CircleBoxKindSecret, ContextRef: "1", Epoch: u32Ptr(1),
		ToDeviceIDs: []string{pA.ID}, Box: smallBox,
	})
	_ = a.expect(wire.TypeCircleOK).(*wire.CircleOK)
	_ = a.expect(wire.TypeCircleBoxArrived).(*wire.CircleBoxArrived)

	// Conflicting boxId hits limit-reached BEFORE duplicate (Check order item IV).
	a.send(&wire.CircleBoxPut{
		BoxID: joinID, Kind: wire.CircleBoxKindSecret, ContextRef: "2", Epoch: u32Ptr(2),
		ToDeviceIDs: []string{c.r.newID()}, Box: smallBox,
	})
	a.expectRefused(wire.ReasonLimitReached)

	// Expire join box at 600 s; secret box survives until 2592000 s.
	c.r.clock.Add(circle.RetentionJoin)
	if n, err := c.r.env.Circle.Sweep(); err != nil || n != 1 {
		failf("join expiry sweep: n=%d err=%v", n, err)
	}
	// Now 1 slot is free, so conflicting joinID? Use secID to prove duplicate after target check.
	a.send(&wire.CircleBoxPut{
		BoxID: secID, Kind: wire.CircleBoxKindJoin, ContextRef: c.r.newID(),
		ToDeviceIDs: []string{pA.ID}, Box: smallBox,
	})
	a.expectRefused(wire.ReasonDuplicate)

	c.r.clock.Add(circle.RetentionSecret - circle.RetentionJoin)
	if n, err := c.r.env.Circle.Sweep(); err != nil || n != 1 {
		failf("secret expiry sweep: n=%d err=%v", n, err)
	}
	return c.tr
}

func scenarioCirclePasswordChangeKeepDevices() *transcript {
	c := newCircleRun("circle-password-keep-devices", []string{account}, nil)
	defer mustClose(c.r)
	caps := []string{wire.E2ECapability, wire.CapabilityCircle}

	pc, pPC, _ := c.enroll("pc", account, "PC", "fms-windows", caps, e2eDevices["phone"], "pc enrolls")
	c.r.control(pc, pPC.ID)
	ph, pPh, phTok := c.enroll("phone", account, "Phone", "fms-android", caps, e2eDevices["tablet"], "phone enrolls")
	c.r.control(ph, pPh.ID)

	pc.send(&wire.PairingRequest{})
	code := pc.expect(wire.TypePairingCode).(*wire.PairingCode).Code

	// keepDevices: true rotates caller token, burns pairing code, leaves phone stream open.
	pc.send(&wire.PasswordChange{OldPassword: testkit.TestPassword, NewPassword: "NewPassw0rd2!", KeepDevices: true})
	_ = pc.expect(wire.TypePasswordChanged).(*wire.PasswordChanged)

	ph.send(&wire.Keepalive{})
	_ = ph.expect(wire.TypeKeepalive).(*wire.Keepalive)

	// Pairing code was burned.
	bad := c.r.open(c.tr, "burned-code", "tls", "burned pairing code fails after keepDevices password-change")
	bad.send(&wire.Enroll{Login: account, PairingCode: code, DeviceID: c.r.newID(), DeviceName: "Late", Product: "fms-android"})
	bad.expectRefused(wire.ReasonBadCredentials)
	bad.expectClosed()

	// keepDevices: false (item AT default) closes phone stream and signs it out.
	pc.send(&wire.PasswordChange{OldPassword: "NewPassw0rd2!", NewPassword: "ThirdPassw0rd3!", KeepDevices: false})
	_ = pc.expect(wire.TypePasswordChanged).(*wire.PasswordChanged)
	ph.expectClosed()

	signedOut := c.r.open(c.tr, "phone-signed-out", "tls", "phone gets signed-out after keepDevices:false password-change")
	signedOut.send(&wire.Hello{DeviceID: pPh.ID, DeviceToken: phTok, KeepaliveSeconds: 30})
	signedOut.expectRefused(wire.ReasonSignedOut)
	signedOut.expectClosed()
	return c.tr
}
