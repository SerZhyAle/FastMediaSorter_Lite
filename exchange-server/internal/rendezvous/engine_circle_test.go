package rendezvous_test

import (
	"crypto/rand"
	"encoding/base64"
	"encoding/json"
	"fmt"
	"os"
	"path/filepath"
	"slices"
	"strings"
	"sync"
	"testing"
	"time"

	"fms/exchange-server/internal/accounts"
	"fms/exchange-server/internal/circle"
	"fms/exchange-server/internal/testkit"
	"fms/exchange-server/internal/wire"
)

func b64urlRand(t *testing.T, n int) string {
	t.Helper()
	b := make([]byte, n)
	if _, err := rand.Read(b); err != nil {
		t.Fatal(err)
	}
	return base64.RawURLEncoding.EncodeToString(b)
}

func u32p(v uint32) *uint32 { return &v }
func i64p(v int64) *int64   { return &v }

func enrollCircleDevice(t *testing.T, d *testkit.Device, withCircleCap bool) *wire.Enrolled {
	t.Helper()
	e2eDevice(t, d)
	d.Capabilities = []string{wire.E2ECapability}
	if withCircleCap {
		d.Capabilities = append(d.Capabilities, wire.CapabilityCircle)
	}
	ans, err := d.Enroll()
	if err != nil {
		t.Fatal(err)
	}
	en, ok := ans.(*wire.Enrolled)
	if !ok {
		t.Fatalf("enroll got %T (%+v), want *wire.Enrolled", ans, ans)
	}
	return en
}

func startCircleControl(t *testing.T, d *testkit.Device, withCircleCap bool) (*testkit.Control, *wire.Enrolled) {
	t.Helper()
	en := enrollCircleDevice(t, d, withCircleCap)
	c, err := d.OnlineQuietly()
	if err != nil {
		t.Fatal(err)
	}
	return c, en
}

func TestCircleFeatureGating(t *testing.T) {
	cases := []struct {
		name         string
		sealed       bool
		circle       bool
		wantFeature  bool
	}{
		{"both-on", true, true, true},
		{"circle-without-sealed", false, true, false},
		{"sealed-without-circle", true, false, false},
		{"neither", false, false, false},
	}
	for _, tc := range cases {
		t.Run(tc.name, func(t *testing.T) {
			o := looseOpts("alice")
			o.Sealed = tc.sealed
			o.Circle = tc.circle
			env := testkit.StartServer(t, o)
			d := env.NewDevice("alice")
			c, en := startCircleControl(t, d, true)
			defer d.Close()

			has := slices.Contains(en.Features, wire.FeatureCircle)
			if has != tc.wantFeature {
				t.Fatalf("enrolled features=%v want circle=%v", en.Features, tc.wantFeature)
			}
			if tc.wantFeature {
				if en.CircleBoxesPerAccount == nil || *en.CircleBoxesPerAccount != circle.DefaultBoxesPerAccount {
					t.Fatalf("unexpected circleBoxesPerAccount: %v", en.CircleBoxesPerAccount)
				}
				if en.CircleBytesPerAccount == nil || *en.CircleBytesPerAccount != circle.DefaultBytesPerAccount {
					t.Fatalf("unexpected circleBytesPerAccount: %v", en.CircleBytesPerAccount)
				}
			} else if en.CircleBoxesPerAccount != nil || en.CircleBytesPerAccount != nil {
				t.Fatalf("circle limits must be omitted when feature is off")
			}

			// When feature is off, circle frames are ignored without closing the stream.
			if !tc.wantFeature {
				if err := c.Send(&wire.CircleBoxList{Since: i64p(0)}); err != nil {
					t.Fatal(err)
				}
				if ans, err := c.Request(&wire.Keepalive{}, 2*time.Second, wire.TypeKeepalive); err != nil || ans.TypeName() != wire.TypeKeepalive {
					t.Fatalf("stream should stay open after ignored circle frame: %v %+v", err, ans)
				}
			}
		})
	}
}

func TestCircleRecordPutPersistsAndClears(t *testing.T) {
	dir := t.TempDir()
	o := looseOpts("alice")
	o.DataDir = dir
	o.Sealed, o.Circle = true, true
	env := testkit.StartServer(t, o)

	a := env.NewDevice("alice")
	ac, _ := startCircleControl(t, a, true)
	b := env.NewDevice("alice")
	bc, _ := startCircleControl(t, b, true)
	if err := bc.Send(&wire.Subscribe{}); err != nil {
		t.Fatal(err)
	}
	// subscribe has no answer: without this wait the put below can win and push to nobody
	eventually(t, "the second device to subscribe", func() bool { return env.Dir.Counts().Subscribers == 1 })

	circleJSON := json.RawMessage(fmt.Sprintf(`{"v":1,"id":%q,"epoch":1,"tag":%q,"extra":"keep"}`, b64urlRand(t, 16), b64urlRand(t, 32)))
	ans, err := ac.Request(&wire.CircleRecordPut{Circle: circleJSON}, 2*time.Second, wire.TypeCircleOK, wire.TypeRefused)
	if err != nil || ans.TypeName() != wire.TypeCircleOK {
		t.Fatalf("circle-record-put set: %v %+v", err, ans)
	}
	ch, err := bc.Await(2*time.Second, wire.TypeChanged)
	if err != nil || ch.TypeName() != wire.TypeChanged {
		t.Fatalf("expected changed push: %v %+v", err, ch)
	}

	// Restart server on the same DataDir and verify persistence.
	a.Close()
	b.Close()
	env.Stop()
	o2 := looseOpts("alice")
	o2.DataDir = dir
	o2.Sealed, o2.Circle = true, true
	env2 := testkit.StartServer(t, o2)
	// Re-dial against env2's new ephemeral address.
	a2 := env2.NewDevice("alice")
	a2.ID = a.ID
	a2.Token = a.Token
	ac2, err := a2.OnlineQuietly()
	if err != nil {
		t.Fatal(err)
	}
	defer a2.Close()
	snap, err := ac2.ListDirectory()
	if err != nil {
		t.Fatal(err)
	}
	if !strings.Contains(string(bytesJoinDevices(snap.Devices)), `"extra":"keep"`) {
		t.Fatalf("circle did not persist across restart: %s", bytesJoinDevices(snap.Devices))
	}

	ans, err = ac2.Request(&wire.CircleRecordPut{Circle: json.RawMessage("null")}, 2*time.Second, wire.TypeCircleOK, wire.TypeRefused)
	if err != nil || ans.TypeName() != wire.TypeCircleOK {
		t.Fatalf("circle-record-put clear: %v %+v", err, ans)
	}
	snap2, err := ac2.ListDirectory()
	if err != nil {
		t.Fatal(err)
	}
	if strings.Contains(string(bytesJoinDevices(snap2.Devices)), `"circle"`) {
		t.Fatalf("cleared circle still in directory: %s", bytesJoinDevices(snap2.Devices))
	}
}

func TestCircleLiveRelaysStampFromAndDropOfflineAbort(t *testing.T) {
	o := looseOpts("alice")
	o.Sealed, o.Circle = true, true
	env := testkit.StartServer(t, o)

	a := env.NewDevice("alice")
	ac, _ := startCircleControl(t, a, true)
	defer a.Close()
	b := env.NewDevice("alice")
	bc, _ := startCircleControl(t, b, true)
	defer b.Close()
	legacy := env.NewDevice("alice")
	_, _ = startCircleControl(t, legacy, false)
	defer legacy.Close()

	spoof := b64urlRand(t, 16)
	lid := b64urlRand(t, 16)
	sid := b64urlRand(t, 16)
	proof := b64urlRand(t, 32)
	commit := b64urlRand(t, 32)
	nonceA := b64urlRand(t, 32)
	nonceB := b64urlRand(t, 32)

	// Spoofed fromDeviceId is overwritten by server.
	ans, err := ac.Request(&wire.CircleJoinRequest{FromDeviceID: spoof, ToDeviceID: b.ID, LinkID: lid, Proof: proof}, 2*time.Second, wire.TypeCircleOK)
	if err != nil || ans.TypeName() != wire.TypeCircleOK {
		t.Fatalf("join-request: %v %+v", err, ans)
	}
	got, err := bc.Await(2*time.Second, wire.TypeCircleJoinRequest)
	if err != nil {
		t.Fatal(err)
	}
	if fwd, ok := got.(*wire.CircleJoinRequest); !ok || fwd.FromDeviceID != a.ID || fwd.Proof != proof {
		t.Fatalf("join-request fwd mismatch: %+v", got)
	}

	// SAS start -> accept -> reveal -> abort.
	_, _ = ac.Request(&wire.CircleSASStart{FromDeviceID: spoof, ToDeviceID: b.ID, SessionID: sid, Commit: commit}, 2*time.Second, wire.TypeCircleOK)
	if f, _ := bc.Await(2*time.Second, wire.TypeCircleSASStart); f.(*wire.CircleSASStart).FromDeviceID != a.ID {
		t.Fatalf("sas-start bad fromDeviceId: %+v", f)
	}
	_, _ = bc.Request(&wire.CircleSASAccept{FromDeviceID: spoof, ToDeviceID: a.ID, SessionID: sid, Nonce: nonceA}, 2*time.Second, wire.TypeCircleOK)
	if f, _ := ac.Await(2*time.Second, wire.TypeCircleSASAccept); f.(*wire.CircleSASAccept).FromDeviceID != b.ID {
		t.Fatalf("sas-accept bad fromDeviceId: %+v", f)
	}
	_, _ = ac.Request(&wire.CircleSASReveal{FromDeviceID: spoof, ToDeviceID: b.ID, SessionID: sid, Nonce: nonceB}, 2*time.Second, wire.TypeCircleOK)
	if f, _ := bc.Await(2*time.Second, wire.TypeCircleSASReveal); f.(*wire.CircleSASReveal).FromDeviceID != a.ID {
		t.Fatalf("sas-reveal bad fromDeviceId: %+v", f)
	}
	_, _ = bc.Request(&wire.CircleSASAbort{FromDeviceID: spoof, ToDeviceID: a.ID, SessionID: sid, Reason: wire.CircleSASAbortMismatch}, 2*time.Second, wire.TypeCircleOK)
	if f, _ := ac.Await(2*time.Second, wire.TypeCircleSASAbort); f.(*wire.CircleSASAbort).FromDeviceID != b.ID {
		t.Fatalf("sas-abort bad fromDeviceId: %+v", f)
	}

	// Offline abort drops silently and answers circle-ok {}.
	ans, err = ac.Request(&wire.CircleSASAbort{ToDeviceID: b64urlRand(t, 16), SessionID: sid, Reason: wire.CircleSASAbortExpired}, 2*time.Second, wire.TypeCircleOK)
	if err != nil || ans.TypeName() != wire.TypeCircleOK {
		t.Fatalf("offline abort should return circle-ok: %v %+v", err, ans)
	}
	// Non-abort to legacy device -> no-receiver; to unknown -> unavailable.
	ans, _ = ac.Request(&wire.CircleJoinRequest{ToDeviceID: legacy.ID, LinkID: lid, Proof: proof}, 2*time.Second, wire.TypeRefused)
	refusedWith(t, ans, wire.ReasonNoReceiver)
	ans, _ = ac.Request(&wire.CircleJoinRequest{ToDeviceID: b64urlRand(t, 16), LinkID: lid, Proof: proof}, 2*time.Second, wire.TypeRefused)
	refusedWith(t, ans, wire.ReasonUnavailable)
}

func TestCircleSASRateLimitAndCheckOrder(t *testing.T) {
	var nowMu sync.Mutex
	now := time.Date(2026, 12, 26, 12, 0, 0, 0, time.UTC)
	o := looseOpts("alice", "bob", "guest1")
	o.Sealed, o.Circle = true, true
	o.Now = func() time.Time { nowMu.Lock(); defer nowMu.Unlock(); return now }
	p := testkit.TestParams()
	p.CircleBoxesPerAccount = 2
	p.CircleBytesPerAccount = 1024
	p.SweepInterval = time.Hour
	o.Params = &p
	env := testkit.StartServer(t, o)
	if _, err := env.Ops.SetKind("guest1", accounts.KindGuest); err != nil {
		t.Fatal(err)
	}

	a1 := env.NewDevice("alice")
	a1c, _ := startCircleControl(t, a1, true)
	defer a1.Close()
	a2 := env.NewDevice("alice")
	a2c, _ := startCircleControl(t, a2, true)
	defer a2.Close()
	b := env.NewDevice("bob")
	bc, _ := startCircleControl(t, b, true)
	defer b.Close()
	g := env.NewDevice("guest1")
	gc, _ := startCircleControl(t, g, true)
	defer g.Close()
	legacy := env.NewDevice("alice")
	_, _ = startCircleControl(t, legacy, false)
	defer legacy.Close()

	// Guest gets not-permitted even with unknown target / invalid limit state.
	ans, _ := gc.Request(&wire.CircleSASStart{ToDeviceID: b64urlRand(t, 16), SessionID: b64urlRand(t, 16), Commit: b64urlRand(t, 32)}, 2*time.Second, wire.TypeRefused)
	refusedWith(t, ans, wire.ReasonNotPermitted)

	// Consume 5 SAS starts on alice (4 from a1, 1 from a2).
	for i := 0; i < 4; i++ {
		ans, _ = a1c.Request(&wire.CircleSASStart{ToDeviceID: a2.ID, SessionID: b64urlRand(t, 16), Commit: b64urlRand(t, 32)}, 2*time.Second, wire.TypeCircleOK)
		if ans.TypeName() != wire.TypeCircleOK {
			t.Fatalf("start %d failed: %+v", i, ans)
		}
		_, _ = a2c.Await(2*time.Second, wire.TypeCircleSASStart)
	}
	ans, _ = a2c.Request(&wire.CircleSASStart{ToDeviceID: a1.ID, SessionID: b64urlRand(t, 16), Commit: b64urlRand(t, 32)}, 2*time.Second, wire.TypeCircleOK)
	if ans.TypeName() != wire.TypeCircleOK {
		t.Fatalf("start 5 failed: %+v", ans)
	}
	_, _ = a1c.Await(2*time.Second, wire.TypeCircleSASStart)

	// 6th SAS start hits rate-limited BEFORE unknown-target unavailable!
	ans, _ = a1c.Request(&wire.CircleSASStart{ToDeviceID: b64urlRand(t, 16), SessionID: b64urlRand(t, 16), Commit: b64urlRand(t, 32)}, 2*time.Second, wire.TypeRefused)
	refusedWith(t, ans, wire.ReasonRateLimited)
	ans, _ = a2c.Request(&wire.CircleSASStart{ToDeviceID: legacy.ID, SessionID: b64urlRand(t, 16), Commit: b64urlRand(t, 32)}, 2*time.Second, wire.TypeRefused)
	refusedWith(t, ans, wire.ReasonRateLimited)

	// Different account (bob) is unaffected.
	ans, _ = bc.Request(&wire.CircleSASStart{ToDeviceID: b.ID, SessionID: b64urlRand(t, 16), Commit: b64urlRand(t, 32)}, 2*time.Second, wire.TypeCircleOK)
	if ans.TypeName() != wire.TypeCircleOK {
		t.Fatalf("bob should not be rate-limited: %+v", ans)
	}
	_, _ = bc.Await(2*time.Second, wire.TypeCircleSASStart)

	// Advance clock by 10 minutes -> alice allowed again.
	nowMu.Lock()
	now = now.Add(10 * time.Minute)
	nowMu.Unlock()
	ans, _ = a1c.Request(&wire.CircleSASStart{ToDeviceID: a2.ID, SessionID: b64urlRand(t, 16), Commit: b64urlRand(t, 32)}, 2*time.Second, wire.TypeCircleOK)
	if ans.TypeName() != wire.TypeCircleOK {
		t.Fatalf("alice should recover after 10 min: %+v", ans)
	}

	// Box-put check order: over-size / limit-reached before target unavailable / unsupported / duplicate.
	small := json.RawMessage(`{"ct":"AA"}`)
	oversized := json.RawMessage(`{"ct":"` + strings.Repeat("a", wire.MaxCircleBoxBytes) + `"}`)
	ans, _ = a1c.Request(&wire.CircleBoxPut{BoxID: b64urlRand(t, 16), Kind: wire.CircleBoxKindJoin, ContextRef: b64urlRand(t, 16), ToDeviceIDs: []string{b64urlRand(t, 16)}, Box: oversized}, 2*time.Second, wire.TypeRefused)
	refusedWith(t, ans, wire.ReasonLimitReached)

	// Fill 2 boxes on alice.
	id1 := b64urlRand(t, 16)
	ans, _ = a1c.Request(&wire.CircleBoxPut{BoxID: id1, Kind: wire.CircleBoxKindJoin, ContextRef: b64urlRand(t, 16), ToDeviceIDs: []string{a2.ID}, Box: small}, 2*time.Second, wire.TypeCircleOK)
	if ans.TypeName() != wire.TypeCircleOK {
		t.Fatalf("box 1 failed: %+v", ans)
	}
	id2 := b64urlRand(t, 16)
	ans, _ = a1c.Request(&wire.CircleBoxPut{BoxID: id2, Kind: wire.CircleBoxKindSecret, ContextRef: "1", Epoch: u32p(1), ToDeviceIDs: []string{a2.ID}, Box: small}, 2*time.Second, wire.TypeCircleOK)
	if ans.TypeName() != wire.TypeCircleOK {
		t.Fatalf("box 2 failed: %+v", ans)
	}

	// 3rd box with unknown target + conflicting boxId -> limit-reached fires first.
	ans, _ = a1c.Request(&wire.CircleBoxPut{BoxID: id1, Kind: wire.CircleBoxKindSecret, ContextRef: "2", Epoch: u32p(2), ToDeviceIDs: []string{b64urlRand(t, 16)}, Box: small}, 2*time.Second, wire.TypeRefused)
	refusedWith(t, ans, wire.ReasonLimitReached)

	// Identical retry of id1 succeeds without double-counting.
	ans, _ = a1c.Request(&wire.CircleBoxPut{BoxID: id1, Kind: wire.CircleBoxKindJoin, ContextRef: b64urlRand(t, 16), ToDeviceIDs: []string{a2.ID}, Box: small}, 2*time.Second, wire.TypeCircleOK)
	if ans.TypeName() != wire.TypeCircleOK {
		t.Fatalf("identical retry failed: %+v", ans)
	}

	// Free 1 slot -> target checks fire before duplicate.
	_, _ = a2c.Request(&wire.CircleBoxAck{BoxID: id1}, 2*time.Second, wire.TypeCircleOK)
	ans, _ = a1c.Request(&wire.CircleBoxPut{BoxID: id2, Kind: wire.CircleBoxKindJoin, ContextRef: b64urlRand(t, 16), ToDeviceIDs: []string{b64urlRand(t, 16)}, Box: small}, 2*time.Second, wire.TypeRefused)
	refusedWith(t, ans, wire.ReasonUnavailable)
	ans, _ = a1c.Request(&wire.CircleBoxPut{BoxID: id2, Kind: wire.CircleBoxKindJoin, ContextRef: b64urlRand(t, 16), ToDeviceIDs: []string{legacy.ID}, Box: small}, 2*time.Second, wire.TypeRefused)
	refusedWith(t, ans, wire.ReasonNoReceiver)
	ans, _ = a1c.Request(&wire.CircleBoxPut{BoxID: id2, Kind: wire.CircleBoxKindJoin, ContextRef: b64urlRand(t, 16), ToDeviceIDs: []string{a2.ID}, Box: small}, 2*time.Second, wire.TypeRefused)
	refusedWith(t, ans, wire.ReasonDuplicate)
}

func TestCircleErasureOnAccountDeleteAndGuestDowngrade(t *testing.T) {
	o := looseOpts("alice", "carol")
	o.Sealed, o.Circle = true, true
	env := testkit.StartServer(t, o)

	a := env.NewDevice("alice")
	ac, _ := startCircleControl(t, a, true)
	defer a.Close()
	ca := env.NewDevice("carol")
	cac, _ := startCircleControl(t, ca, true)
	defer ca.Close()

	box := json.RawMessage(`{"ct":"opaque"}`)
	_, _ = ac.Request(&wire.CircleBoxPut{BoxID: b64urlRand(t, 16), Kind: wire.CircleBoxKindSecret, ContextRef: "1", Epoch: u32p(1), ToDeviceIDs: []string{a.ID}, Box: box}, 2*time.Second, wire.TypeCircleOK)
	_, _ = cac.Request(&wire.CircleBoxPut{BoxID: b64urlRand(t, 16), Kind: wire.CircleBoxKindSecret, ContextRef: "1", Epoch: u32p(1), ToDeviceIDs: []string{ca.ID}, Box: box}, 2*time.Second, wire.TypeCircleOK)

	if n, _ := env.Circle.Usage("alice"); n != 1 {
		t.Fatalf("alice expected 1 box, got %d", n)
	}
	// Downgrade alice to guest -> boxes erased, subsequent circle calls refused.
	if _, err := env.Ops.SetKind("alice", accounts.KindGuest); err != nil {
		t.Fatal(err)
	}
	if n, _ := env.Circle.Usage("alice"); n != 0 {
		t.Fatalf("alice boxes not erased on guest downgrade: %d", n)
	}
	ans, _ := ac.Request(&wire.CircleBoxList{Since: i64p(0)}, 2*time.Second, wire.TypeRefused)
	refusedWith(t, ans, wire.ReasonNotPermitted)

	// Holder account-delete on carol erases carol's boxes.
	if n, _ := env.Circle.Usage("carol"); n != 1 {
		t.Fatalf("carol expected 1 box, got %d", n)
	}
	delAns, err := cac.Request(&wire.AccountDelete{Password: testkit.TestPassword}, 5*time.Second, wire.TypeAccountDeleted, wire.TypeRefused)
	if err != nil || delAns.TypeName() != wire.TypeAccountDeleted {
		t.Fatalf("account-delete carol: %v %+v", err, delAns)
	}
	if boxes, bytes := env.Circle.Held(); boxes != 0 || bytes != 0 {
		t.Fatalf("circle store not empty after account delete: boxes=%d bytes=%d", boxes, bytes)
	}
}

func TestCircleStrictLogRedaction(t *testing.T) {
	o := looseOpts("alice")
	o.Sealed, o.Circle, o.LogFile = true, true, true
	env := testkit.StartServer(t, o)

	a := env.NewDevice("alice")
	ac, _ := startCircleControl(t, a, true)
	defer a.Close()
	b := env.NewDevice("alice")
	bc, _ := startCircleControl(t, b, true)
	defer b.Close()

	circleID := b64urlRand(t, 16)
	tag := b64urlRand(t, 32)
	circleSecret := b64urlRand(t, 32)
	linkSecret := b64urlRand(t, 32)
	linkID := b64urlRand(t, 16)
	sessionID := b64urlRand(t, 16)
	boxID := b64urlRand(t, 16)
	proof := b64urlRand(t, 32)
	commit := b64urlRand(t, 32)
	nonceA := b64urlRand(t, 32)
	nonceB := b64urlRand(t, 32)
	ctVal := b64urlRand(t, 48)
	encVal := b64urlRand(t, 65)
	wkVal := b64urlRand(t, 48)
	nVal := b64urlRand(t, 12)

	circleRec := json.RawMessage(fmt.Sprintf(`{"v":1,"id":%q,"epoch":1,"tag":%q}`, circleID, tag))
	box := json.RawMessage(fmt.Sprintf(`{"v":1,"from":%q,"fromKey":%q,"n":%q,"ct":%q,"keys":[{"to":%q,"enc":%q,"wk":%q}]}`,
		a.ID, a.E2EKey.KEM, nVal, ctVal, b.ID, encVal, wkVal))

	_, _ = ac.Request(&wire.CircleRecordPut{Circle: circleRec}, 2*time.Second, wire.TypeCircleOK)
	_, _ = bc.Request(&wire.CircleJoinRequest{ToDeviceID: a.ID, LinkID: linkID, Proof: proof}, 2*time.Second, wire.TypeCircleOK)
	_, _ = ac.Await(2*time.Second, wire.TypeCircleJoinRequest)
	_, _ = bc.Request(&wire.CircleSASStart{ToDeviceID: a.ID, SessionID: sessionID, Commit: commit}, 2*time.Second, wire.TypeCircleOK)
	_, _ = ac.Await(2*time.Second, wire.TypeCircleSASStart)
	_, _ = ac.Request(&wire.CircleSASAccept{ToDeviceID: b.ID, SessionID: sessionID, Nonce: nonceA}, 2*time.Second, wire.TypeCircleOK)
	_, _ = bc.Await(2*time.Second, wire.TypeCircleSASAccept)
	_, _ = bc.Request(&wire.CircleSASReveal{ToDeviceID: a.ID, SessionID: sessionID, Nonce: nonceB}, 2*time.Second, wire.TypeCircleOK)
	_, _ = ac.Await(2*time.Second, wire.TypeCircleSASReveal)
	_, _ = ac.Request(&wire.CircleBoxPut{BoxID: boxID, Kind: wire.CircleBoxKindJoin, ContextRef: linkID, ToDeviceIDs: []string{b.ID}, Box: box}, 2*time.Second, wire.TypeCircleOK)
	_, _ = bc.Await(2*time.Second, wire.TypeCircleBoxArrived)
	_, _ = bc.Request(&wire.CircleBoxList{Since: i64p(0)}, 2*time.Second, wire.TypeCircleBoxQueue)
	_, _ = bc.Request(&wire.CircleBoxAck{BoxID: boxID}, 2*time.Second, wire.TypeCircleOK)

	needles := []string{
		string(circleRec), string(box), tag, circleSecret, linkSecret,
		linkID, sessionID, boxID, proof, commit, nonceA, nonceB,
		ctVal, encVal, wkVal, nVal,
	}
	for _, n := range needles {
		env.AddSecret(n)
	}
	logText := strings.Join(env.Log.Lines(), "\n")
	assertNoNeedle(t, "captured log", logText, needles)

	diskLog, err := os.ReadFile(filepath.Join(env.DataDir, "logs", "exchange.log"))
	if err != nil {
		t.Fatal(err)
	}
	assertNoNeedle(t, "exchange.log", string(diskLog), needles)

	// Confirm the 8-char lower-case hex SHA-256 tags DO appear so the check isn't vacuous.
	for name, raw := range map[string]string{"linkId": linkID, "sessionId": sessionID, "boxId": boxID} {
		wantTag := circle.LogTag(raw)
		if !strings.Contains(logText, wantTag) {
			t.Errorf("log missing 8-hex SHA-256 tag %s for %s", wantTag, name)
		}
	}

	// Admin reports must not leak any needle.
	var report strings.Builder
	enc := json.NewEncoder(&report)
	_ = enc.Encode(env.Ops.Status())
	_ = enc.Encode(env.Ops.ListAccounts())
	devs, _ := env.Ops.ListDevices("alice")
	_ = enc.Encode(devs)
	assertNoNeedle(t, "admin reports", report.String(), needles)
}

func TestCircleOfflinePickupMultiRecipientPagingAndExpiry(t *testing.T) {
	var nowMu sync.Mutex
	now := time.Date(2026, 12, 26, 12, 0, 0, 0, time.UTC)
	o := looseOpts("alice")
	o.Sealed, o.Circle = true, true
	o.Now = func() time.Time { nowMu.Lock(); defer nowMu.Unlock(); return now }
	p := testkit.TestParams()
	p.SweepInterval = time.Hour
	o.Params = &p
	env := testkit.StartServer(t, o)

	a := env.NewDevice("alice")
	ac, _ := startCircleControl(t, a, true)
	defer a.Close()
	b := env.NewDevice("alice")
	bc, _ := startCircleControl(t, b, true)
	defer b.Close()
	off := env.NewDevice("alice")
	_ = enrollCircleDevice(t, off, true)

	secID := b64urlRand(t, 16)
	secBox := json.RawMessage(`{"ct":"rotation-2"}`)
	ans, _ := ac.Request(&wire.CircleBoxPut{
		BoxID: secID, Kind: wire.CircleBoxKindSecret, ContextRef: "2", Epoch: u32p(2),
		ToDeviceIDs: []string{b.ID, off.ID}, Box: secBox,
	}, 2*time.Second, wire.TypeCircleOK)
	if ans.TypeName() != wire.TypeCircleOK {
		t.Fatalf("box put failed: %+v", ans)
	}
	arr, err := bc.Await(2*time.Second, wire.TypeCircleBoxArrived)
	if err != nil || arr.(*wire.CircleBoxArrived).Count != 1 {
		t.Fatalf("expected circle-box-arrived count=1: %v %+v", err, arr)
	}
	// Online recipient acks; box stays on disk for offline recipient.
	ans, _ = bc.Request(&wire.CircleBoxAck{BoxID: secID}, 2*time.Second, wire.TypeCircleOK)
	if ans.TypeName() != wire.TypeCircleOK {
		t.Fatalf("online ack failed: %+v", ans)
	}
	if boxes, _ := env.Circle.Usage("alice"); boxes != 1 {
		t.Fatalf("box erased prematurely: boxes=%d", boxes)
	}
	// Idempotent repeat ack.
	ans, _ = bc.Request(&wire.CircleBoxAck{BoxID: secID}, 2*time.Second, wire.TypeCircleOK)
	if ans.TypeName() != wire.TypeCircleOK {
		t.Fatalf("repeat ack failed: %+v", ans)
	}

	// Offline recipient connects, lists oldest first, and acks to erase box.
	offc, err := off.OnlineQuietly()
	if err != nil {
		t.Fatal(err)
	}
	defer off.Close()
	qAns, err := offc.Request(&wire.CircleBoxList{Since: i64p(0)}, 2*time.Second, wire.TypeCircleBoxQueue)
	if err != nil {
		t.Fatal(err)
	}
	q := qAns.(*wire.CircleBoxQueue)
	if len(q.Records) != 1 || q.Records[0].BoxID != secID || q.More {
		t.Fatalf("offline pickup unexpected: %+v", q)
	}
	ans, _ = offc.Request(&wire.CircleBoxAck{BoxID: secID}, 2*time.Second, wire.TypeCircleOK)
	if ans.TypeName() != wire.TypeCircleOK {
		t.Fatalf("offline ack failed: %+v", ans)
	}
	if boxes, _ := env.Circle.Usage("alice"); boxes != 0 {
		t.Fatalf("box not erased after final ack: boxes=%d", boxes)
	}

	// Multi-page circle-box-queue across MaxFrameAuth.
	padBox := json.RawMessage(fmt.Sprintf(`{"ct":%q}`, strings.Repeat("x", 88000)))
	for i := 0; i < 4; i++ {
		ans, _ = ac.Request(&wire.CircleBoxPut{
			BoxID: b64urlRand(t, 16), Kind: wire.CircleBoxKindSecret, ContextRef: fmt.Sprintf("%d", i+3),
			Epoch: u32p(uint32(i + 3)), ToDeviceIDs: []string{b.ID}, Box: padBox,
		}, 2*time.Second, wire.TypeCircleOK)
		if ans.TypeName() != wire.TypeCircleOK {
			t.Fatalf("pad box %d failed: %+v", i, ans)
		}
		_, _ = bc.Await(2*time.Second, wire.TypeCircleBoxArrived)
	}
	p1Ans, _ := bc.Request(&wire.CircleBoxList{Since: i64p(0)}, 2*time.Second, wire.TypeCircleBoxQueue)
	p1 := p1Ans.(*wire.CircleBoxQueue)
	if !p1.More || len(p1.Records) == 0 {
		t.Fatalf("expected more=true on page 1: len=%d more=%v", len(p1.Records), p1.More)
	}
	p2Ans, _ := bc.Request(&wire.CircleBoxList{Since: i64p(int64(len(p1.Records)))}, 2*time.Second, wire.TypeCircleBoxQueue)
	p2 := p2Ans.(*wire.CircleBoxQueue)
	if p2.More || len(p1.Records)+len(p2.Records) != 4 {
		t.Fatalf("unexpected page 2: len1=%d len2=%d more=%v", len(p1.Records), len(p2.Records), p2.More)
	}

	// Expiry sweep: join box at 600 s, secret boxes at 30 days.
	_, _ = ac.Request(&wire.CircleBoxPut{
		BoxID: b64urlRand(t, 16), Kind: wire.CircleBoxKindJoin, ContextRef: b64urlRand(t, 16),
		ToDeviceIDs: []string{b.ID}, Box: json.RawMessage(`{"ct":"j"}`),
	}, 2*time.Second, wire.TypeCircleOK)
	_, _ = bc.Await(2*time.Second, wire.TypeCircleBoxArrived)
	nowMu.Lock()
	now = now.Add(circle.RetentionJoin)
	cur := now
	nowMu.Unlock()
	env.Engine.Sweep(cur)
	if boxes, _ := env.Circle.Usage("alice"); boxes != 4 {
		t.Fatalf("expected join box expired and 4 secret boxes kept, got %d", boxes)
	}
	nowMu.Lock()
	now = now.Add(circle.RetentionSecret - circle.RetentionJoin)
	cur = now
	nowMu.Unlock()
	env.Engine.Sweep(cur)
	if boxes, _ := env.Circle.Usage("alice"); boxes != 0 {
		t.Fatalf("expected all secret boxes expired at 30d, got %d", boxes)
	}
}

func TestCirclePasswordChangeKeepDevicesAndOperatorReset(t *testing.T) {
	o := looseOpts("alice")
	o.Sealed, o.Circle = true, true
	env := testkit.StartServer(t, o)

	a := env.NewDevice("alice")
	ac, enA := startCircleControl(t, a, true)
	defer a.Close()
	b := env.NewDevice("alice")
	bc, enB := startCircleControl(t, b, true)
	defer b.Close()

	circleRec := json.RawMessage(fmt.Sprintf(`{"v":1,"id":%q,"epoch":1,"tag":%q}`, b64urlRand(t, 16), b64urlRand(t, 32)))
	_, _ = ac.Request(&wire.CircleRecordPut{Circle: circleRec}, 2*time.Second, wire.TypeCircleOK)
	codeAns, _ := ac.Request(&wire.PairingRequest{}, 2*time.Second, wire.TypePairingCode)
	code := codeAns.(*wire.PairingCode).Code

	// keepDevices: true rotates caller token, burns pairing code, keeps b online and valid.
	pcAns, err := ac.Request(&wire.PasswordChange{OldPassword: testkit.TestPassword, NewPassword: "NewPassw0rd2!", KeepDevices: true}, 5*time.Second, wire.TypePasswordChanged, wire.TypeRefused)
	if err != nil || pcAns.TypeName() != wire.TypePasswordChanged {
		t.Fatalf("password-change keepDevices=true: %v %+v", err, pcAns)
	}
	newTokA := pcAns.(*wire.PasswordChanged).DeviceToken
	if newTokA == enA.DeviceToken {
		t.Fatal("caller token was not rotated")
	}
	if env.Accounts.RedeemPairingCode("alice", code) {
		t.Fatal("pairing code was not burned")
	}
	if ka, err := bc.Request(&wire.Keepalive{}, 2*time.Second, wire.TypeKeepalive); err != nil || ka.TypeName() != wire.TypeKeepalive {
		t.Fatalf("other device stream should stay open: %v %+v", err, ka)
	}
	if _, st := env.Accounts.Hello(b.ID, enB.DeviceToken); st != accounts.HelloOK {
		t.Fatalf("other device token should stay valid: %v", st)
	}
	snap, _ := ac.ListDirectory()
	if !strings.Contains(string(bytesJoinDevices(snap.Devices)), string(circleRec)) {
		t.Fatalf("circle record changed after keepDevices password-change")
	}

	// keepDevices: false closes b's stream and marks b signed-out.
	pcAns2, err := ac.Request(&wire.PasswordChange{OldPassword: "NewPassw0rd2!", NewPassword: "ThirdPassw0rd3!", KeepDevices: false}, 5*time.Second, wire.TypePasswordChanged, wire.TypeRefused)
	if err != nil || pcAns2.TypeName() != wire.TypePasswordChanged {
		t.Fatalf("password-change keepDevices=false: %v %+v", err, pcAns2)
	}
	if _, st := env.Accounts.Hello(b.ID, enB.DeviceToken); st != accounts.HelloSignedOut {
		t.Fatalf("b should be signed-out after keepDevices=false, got %v", st)
	}

	// Operator reset signs out caller as well.
	if _, err := env.Ops.SetPassword("alice", "AdminResetPw4!"); err != nil {
		t.Fatal(err)
	}
	if _, st := env.Accounts.Hello(a.ID, pcAns2.(*wire.PasswordChanged).DeviceToken); st != accounts.HelloSignedOut {
		t.Fatalf("caller should be signed-out after operator reset, got %v", st)
	}
}

func TestCircleOlderBuildEnrollKeepsRecordAndGuestDowngradeClearsIt(t *testing.T) {
	o := looseOpts("alice")
	o.Sealed, o.Circle = true, true
	env := testkit.StartServer(t, o)

	a := env.NewDevice("alice")
	ac, _ := startCircleControl(t, a, true)
	defer a.Close()
	b := env.NewDevice("alice")
	bc, _ := startCircleControl(t, b, true)
	defer b.Close()

	circleRec := json.RawMessage(fmt.Sprintf(`{"v":1,"id":%q,"epoch":1,"tag":%q}`, b64urlRand(t, 16), b64urlRand(t, 32)))
	ans, err := ac.Request(&wire.CircleRecordPut{Circle: circleRec}, 2*time.Second, wire.TypeCircleOK, wire.TypeRefused)
	if err != nil || ans.TypeName() != wire.TypeCircleOK {
		t.Fatalf("circle-record-put: %v %+v", err, ans)
	}

	// Older build re-enrolls same deviceId & e2eKey without circle and without circle-v1.
	a.Capabilities = []string{wire.E2ECapability}
	enOld, err := a.Enroll()
	if err != nil {
		t.Fatal(err)
	}
	if _, ok := enOld.(*wire.Enrolled); !ok {
		t.Fatalf("older enroll got %T (%+v)", enOld, enOld)
	}
	if _, err := a.OnlineQuietly(); err != nil {
		t.Fatal(err)
	}
	snapOld, err := bc.ListDirectory()
	if err != nil {
		t.Fatal(err)
	}
	var devAOld struct {
		Capabilities []string        `json:"capabilities"`
		Circle       json.RawMessage `json:"circle"`
	}
	foundOld := false
	for _, raw := range snapOld.Devices {
		var hdr struct {
			DeviceID string `json:"deviceId"`
		}
		_ = json.Unmarshal(raw, &hdr)
		if hdr.DeviceID == a.ID {
			if err := json.Unmarshal(raw, &devAOld); err != nil {
				t.Fatal(err)
			}
			foundOld = true
		}
	}
	if !foundOld {
		t.Fatal("devA missing after older-build enroll")
	}
	if string(devAOld.Circle) != string(circleRec) {
		t.Fatalf("circle not preserved after older-build enroll: got %s want %s", devAOld.Circle, circleRec)
	}
	if slices.Contains(devAOld.Capabilities, wire.CapabilityCircle) {
		t.Fatalf("expected circle-v1 absent after older-build enroll, got %v", devAOld.Capabilities)
	}

	// Kept record grants nothing: join-request and box-put are refused no-receiver.
	lid, proof := b64urlRand(t, 16), b64urlRand(t, 32)
	ans, _ = bc.Request(&wire.CircleJoinRequest{ToDeviceID: a.ID, LinkID: lid, Proof: proof}, 2*time.Second, wire.TypeRefused)
	refusedWith(t, ans, wire.ReasonNoReceiver)
	ans, _ = bc.Request(&wire.CircleBoxPut{
		BoxID: b64urlRand(t, 16), Kind: wire.CircleBoxKindSecret, ContextRef: "1", Epoch: u32p(1),
		ToDeviceIDs: []string{a.ID}, Box: json.RawMessage(`{"ct":"AA"}`),
	}, 2*time.Second, wire.TypeRefused)
	refusedWith(t, ans, wire.ReasonNoReceiver)

	// hello with another productVersion leaves circle untouched.
	conn, err := testkit.DialTLS(a.Addr, a.Pin)
	if err != nil {
		t.Fatal(err)
	}
	if err := conn.Send(&wire.Hello{DeviceID: a.ID, DeviceToken: a.Token, ProductVersion: "26.12.20.1851"}); err != nil {
		conn.Close()
		t.Fatal(err)
	}
	if r, err := conn.Recv(5 * time.Second); err != nil || r.TypeName() != wire.TypeWelcome {
		conn.Close()
		t.Fatalf("hello: %v %+v", err, r)
	}
	conn.Close()
	snapHello, err := bc.ListDirectory()
	if err != nil {
		t.Fatal(err)
	}
	if !strings.Contains(string(bytesJoinDevices(snapHello.Devices)), string(circleRec)) {
		t.Fatalf("hello wiped circle record: %s", bytesJoinDevices(snapHello.Devices))
	}

	// Newer build returns with circle-v1 and no circle: record stays intact and join-request succeeds.
	a.Capabilities = []string{wire.E2ECapability, wire.CapabilityCircle}
	if enNew, err := a.Enroll(); err != nil {
		t.Fatal(err)
	} else if _, ok := enNew.(*wire.Enrolled); !ok {
		t.Fatalf("newer enroll got %T (%+v)", enNew, enNew)
	}
	if _, err := a.OnlineQuietly(); err != nil {
		t.Fatal(err)
	}
	snapNew, err := bc.ListDirectory()
	if err != nil {
		t.Fatal(err)
	}
	if !strings.Contains(string(bytesJoinDevices(snapNew.Devices)), string(circleRec)) {
		t.Fatalf("circle record lost on newer-build return: %s", bytesJoinDevices(snapNew.Devices))
	}
	ans, err = bc.Request(&wire.CircleJoinRequest{ToDeviceID: a.ID, LinkID: lid, Proof: proof}, 2*time.Second, wire.TypeCircleOK, wire.TypeRefused)
	if err != nil || ans.TypeName() != wire.TypeCircleOK {
		t.Fatalf("join-request after newer-build return: %v %+v", err, ans)
	}

	// Guest downgrade clears circle from both live directory and accounts store.
	if _, err := env.Ops.SetKind("alice", accounts.KindGuest); err != nil {
		t.Fatal(err)
	}
	snapGuest, err := bc.ListDirectory()
	if err != nil {
		t.Fatal(err)
	}
	if strings.Contains(string(bytesJoinDevices(snapGuest.Devices)), `"circle"`) {
		t.Fatalf("circle still in live directory after guest downgrade: %s", bytesJoinDevices(snapGuest.Devices))
	}
	if d, ok := env.Accounts.Device("alice", a.ID); !ok || len(d.Circle) != 0 {
		t.Fatalf("circle still in accounts store after guest downgrade: %s", d.Circle)
	}
}

func bytesJoinDevices(ds []json.RawMessage) []byte {
	var b strings.Builder
	for _, d := range ds {
		b.Write(d)
	}
	return []byte(b.String())
}
