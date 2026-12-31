package main

import (
	"bytes"
	"crypto/ecdh"
	"crypto/hmac"
	"crypto/sha256"
	"crypto/subtle"
	"encoding/base64"
	"encoding/binary"
	"encoding/hex"
	"encoding/json"
	"fmt"
	"os"
	"path/filepath"
	"sort"
	"strings"
	"testing"
	"time"

	"fms/exchange-server/internal/testkit"
	"fms/exchange-server/internal/wire"
)

const circleCatalogDir = "../../testdata/catalog/circle-v1"

func readCircleCatalogJSON(t *testing.T, name string, dst any) []byte {
	t.Helper()
	b := catalogFile(t, "circle-v1/"+name)
	if err := json.Unmarshal(b, dst); err != nil {
		t.Fatalf("unmarshal circle-v1/%s: %v", name, err)
	}
	return b
}

func mustB64URL(t *testing.T, s string) []byte {
	t.Helper()
	b, err := base64.RawURLEncoding.DecodeString(s)
	if err != nil {
		t.Fatalf("base64url decode %q: %v", s, err)
	}
	return b
}

func mustHex(t *testing.T, s string) []byte {
	t.Helper()
	b, err := hex.DecodeString(s)
	if err != nil {
		t.Fatalf("hex decode %q: %v", s, err)
	}
	return b
}

func mustPrivKey(t *testing.T, hexKey string) *ecdh.PrivateKey {
	t.Helper()
	k, err := ecdh.P256().NewPrivateKey(mustHex(t, hexKey))
	if err != nil {
		t.Fatalf("p256 private key: %v", err)
	}
	return k
}

func lpBytes(b []byte) []byte {
	out := make([]byte, 2+len(b))
	binary.BigEndian.PutUint16(out[:2], uint16(len(b)))
	copy(out[2:], b)
	return out
}

func hmacSHA256(key, msg []byte) []byte {
	m := hmac.New(sha256.New, key)
	m.Write(msg)
	return m.Sum(nil)
}

func computeCircleBoxHash(t *testing.T, boxRaw json.RawMessage) string {
	t.Helper()
	var box struct {
		V       byte   `json:"v"`
		From    string `json:"from"`
		FromKey string `json:"fromKey"`
		N       string `json:"n"`
		CT      string `json:"ct"`
		Keys    []struct {
			To  string `json:"to"`
			Enc string `json:"enc"`
			WK  string `json:"wk"`
		} `json:"keys"`
	}
	if err := json.Unmarshal(boxRaw, &box); err != nil {
		t.Fatalf("unmarshal box for boxHash: %v", err)
	}
	keys := append([]struct {
		To  string `json:"to"`
		Enc string `json:"enc"`
		WK  string `json:"wk"`
	}(nil), box.Keys...)
	sort.Slice(keys, func(i, j int) bool { return keys[i].To < keys[j].To })
	for i := 1; i < len(keys); i++ {
		if keys[i].To == keys[i-1].To {
			t.Fatalf("duplicate recipient %q in box.keys", keys[i].To)
		}
	}
	ctRaw := mustB64URL(t, box.CT)
	var buf []byte
	buf = append(buf, []byte("fmsx-circle-v1 box-hash")...)
	buf = append(buf, box.V)
	buf = append(buf, lpBytes([]byte(box.From))...)
	buf = append(buf, lpBytes(mustB64URL(t, box.FromKey))...)
	buf = append(buf, lpBytes(mustB64URL(t, box.N))...)
	var ctLen [4]byte
	binary.BigEndian.PutUint32(ctLen[:], uint32(len(ctRaw)))
	buf = append(buf, ctLen[:]...)
	buf = append(buf, ctRaw...)
	var kLen [2]byte
	binary.BigEndian.PutUint16(kLen[:], uint16(len(keys)))
	buf = append(buf, kLen[:]...)
	for _, k := range keys {
		buf = append(buf, lpBytes([]byte(k.To))...)
		buf = append(buf, lpBytes(mustB64URL(t, k.Enc))...)
		buf = append(buf, lpBytes(mustB64URL(t, k.WK))...)
	}
	sum := sha256.Sum256(buf)
	return hex.EncodeToString(sum[:])
}

type circleTestDevicesDoc struct {
	Circle struct {
		ID            string `json:"id"`
		Epoch1Secret  string `json:"epoch1Secret"`
		Epoch2SecretA string `json:"epoch2SecretA"`
		Epoch2SecretB string `json:"epoch2SecretB"`
		Epoch3Secret  string `json:"epoch3Secret"`
	} `json:"circle"`
	Devices []struct {
		Name       string      `json:"name"`
		DeviceID   string      `json:"deviceId"`
		PrivateKey string      `json:"privateKey"`
		E2EKey     wire.E2EKey `json:"e2eKey"`
		KEMSha256  string      `json:"kemSha256"`
	} `json:"devices"`
}

func loadCircleDevices(t *testing.T) (circleTestDevicesDoc, map[string]struct {
	ID, PrivHex, KEM, KEMHash string
	Key                       *wire.E2EKey
}) {
	t.Helper()
	var doc circleTestDevicesDoc
	readCircleCatalogJSON(t, "00-test-devices.json", &doc)
	byName := make(map[string]struct {
		ID, PrivHex, KEM, KEMHash string
		Key                       *wire.E2EKey
	}, len(doc.Devices))
	for _, d := range doc.Devices {
		if !wire.ValidID(d.DeviceID) {
			t.Fatalf("%s: invalid deviceId %q", d.Name, d.DeviceID)
		}
		k := d.E2EKey
		if err := k.Validate(); err != nil {
			t.Fatalf("%s: invalid e2eKey: %v", d.Name, err)
		}
		sum := sha256.Sum256(mustB64URL(t, d.E2EKey.KEM))
		gotHash := base64.RawURLEncoding.EncodeToString(sum[:])
		if gotHash != d.KEMSha256 {
			t.Fatalf("%s: kemSha256=%s want %s", d.Name, gotHash, d.KEMSha256)
		}
		byName[d.Name] = struct {
			ID, PrivHex, KEM, KEMHash string
			Key                       *wire.E2EKey
		}{ID: d.DeviceID, PrivHex: d.PrivateKey, KEM: d.E2EKey.KEM, KEMHash: d.KEMSha256, Key: &k}
	}
	return doc, byName
}

func TestCircleV1CatalogProvenanceAndDevices(t *testing.T) {
	provBytes, err := os.ReadFile(filepath.Join(circleCatalogDir, "PROVENANCE.txt"))
	if err != nil {
		t.Fatal(err)
	}
	checked := 0
	for _, line := range strings.Split(string(provBytes), "\n") {
		f := strings.Fields(strings.TrimRight(line, "\r"))
		if len(f) != 2 || len(f[0]) != 64 || !strings.HasSuffix(f[1], ".json") {
			continue
		}
		b := catalogFile(t, "circle-v1/"+f[1])
		if got := sha256Hex(b); got != f[0] {
			t.Errorf("%s: sha256=%s want %s", f[1], got, f[0])
		}
		checked++
	}
	if checked != 7 {
		t.Fatalf("expected 7 JSON provenance entries, checked %d", checked)
	}
	doc, devs := loadCircleDevices(t)
	if !wire.ValidBase64URL16(doc.Circle.ID) || len(devs) != 5 {
		t.Fatalf("unexpected circle test devices: id=%q count=%d", doc.Circle.ID, len(devs))
	}
	for _, sec := range []string{doc.Circle.Epoch1Secret, doc.Circle.Epoch2SecretA, doc.Circle.Epoch2SecretB, doc.Circle.Epoch3Secret} {
		if !wire.ValidBase64URL32(sec) {
			t.Fatalf("invalid circle secret %q", sec)
		}
	}
}

func TestCircleV1Catalog01MembershipTag(t *testing.T) {
	var doc struct {
		CircleID string `json:"circleId"`
		Cases    []struct {
			Name           string          `json:"name"`
			Expected       string          `json:"expected"`
			Reason         string          `json:"reason"`
			LocalEpoch     uint32          `json:"localEpoch"`
			CircleSecret   string          `json:"circleSecret"`
			ScopeBytesUtf8 string          `json:"scopeBytesUtf8"`
			DeviceID       string          `json:"deviceId"`
			KEM            string          `json:"kem"`
			Circle         json.RawMessage `json:"circle"`
		} `json:"cases"`
	}
	readCircleCatalogJSON(t, "01-membership-tag.json", &doc)

	var validServerCircle json.RawMessage
	for _, c := range doc.Cases {
		var rec struct {
			V     int    `json:"v"`
			ID    string `json:"id"`
			Epoch uint32 `json:"epoch"`
			Tag   string `json:"tag"`
		}
		if err := json.Unmarshal(c.Circle, &rec); err != nil {
			t.Fatalf("%s: %v", c.Name, err)
		}
		gotTag := computeCircleTag(
			mustB64URL(t, c.CircleSecret),
			mustB64URL(t, rec.ID),
			rec.Epoch,
			[]byte(c.ScopeBytesUtf8),
			c.DeviceID,
			mustB64URL(t, c.KEM),
		)
		ok := rec.V == 1 && rec.ID == doc.CircleID && rec.Epoch == c.LocalEpoch &&
			subtle.ConstantTimeCompare([]byte(gotTag), []byte(rec.Tag)) == 1
		if c.Expected == "ACCEPT" && !ok {
			t.Errorf("%s: expected ACCEPT, got reject (gotTag=%s want=%s)", c.Name, gotTag, rec.Tag)
		}
		if c.Expected == "REJECT" && ok {
			t.Errorf("%s: expected REJECT (%s), got ACCEPT", c.Name, c.Reason)
		}
		if c.Name == "valid-server-tag" {
			validServerCircle = c.Circle
		}
	}

	// Replay valid-server-tag via circle-record-put against the real server.
	_, devs := loadCircleDevices(t)
	r := newRig("catalog-circle-01", rigOpts{sealed: true, circle: true, logins: []string{account}})
	defer mustClose(r)
	tr := r.newTranscript("catalog-01", "")
	a := r.open(tr, "a", "tls", "dev-pc-a enrolls with circle-v1")
	a.send(&wire.Enroll{
		Login: account, Password: testkit.TestPassword, DeviceID: devs["dev-pc-a"].ID,
		DeviceName: "PC", Product: "fms-windows", Capabilities: []string{wire.E2ECapability, wire.CapabilityCircle},
		KeepaliveSeconds: 30, E2EKey: devs["dev-pc-a"].Key,
	})
	_ = a.expect(wire.TypeEnrolled).(*wire.Enrolled)
	a.auth()
	r.control(a, devs["dev-pc-a"].ID)

	b := r.open(tr, "b", "tls", "subscriber enrolls")
	b.send(&wire.Enroll{
		Login: account, Password: testkit.TestPassword, DeviceID: devs["dev-phone-b"].ID,
		DeviceName: "Phone", Product: "fms-android", Capabilities: []string{wire.E2ECapability, wire.CapabilityCircle},
		KeepaliveSeconds: 30, E2EKey: devs["dev-phone-b"].Key,
	})
	_ = b.expect(wire.TypeEnrolled).(*wire.Enrolled)
	b.auth()
	r.control(b, devs["dev-phone-b"].ID)
	b.send(&wire.Subscribe{})
	b.send(&wire.List{})
	_ = b.expect(wire.TypeDirectory).(*wire.Directory)

	a.send(&wire.CircleRecordPut{Circle: validServerCircle})
	_ = a.expect(wire.TypeCircleOK).(*wire.CircleOK)
	ch := b.expect(wire.TypeChanged).(*wire.Changed)
	if len(ch.Upserts.Devices) != 1 || !strings.Contains(string(ch.Upserts.Devices[0]), `"zKcLnzT0t-GGImh3_169nU06KVjIKWOsJ9pjxPFOaeA"`) {
		t.Fatalf("changed push missing valid server circle record: %+v", ch)
	}
}

func TestCircleV1Catalog02JoinBoxLink(t *testing.T) {
	_, devs := loadCircleDevices(t)
	var doc struct {
		Context string `json:"context"`
		Valid   struct {
			NowUnix int64 `json:"nowUnix"`
			Fields  struct {
				LID string `json:"lid"`
				LS  string `json:"ls"`
				INV string `json:"inv"`
				IK  string `json:"ik"`
				Exp string `json:"exp"`
			} `json:"fields"`
			ScopeBytesUtf8         string          `json:"scopeBytesUtf8"`
			JoinerDeviceID         string          `json:"joinerDeviceId"`
			JoinerKEM              string          `json:"joinerKem"`
			JoinProof              string          `json:"joinProof"`
			InviterProof           string          `json:"inviterProof"`
			CircleJoinRequestFrame json.RawMessage `json:"circleJoinRequestFrame"`
			CircleBoxPutFrame      json.RawMessage `json:"circleBoxPutFrame"`
			ExpectedClearPayload   json.RawMessage `json:"expectedClearPayload"`
		} `json:"valid"`
		Negative []struct {
			Name                   string          `json:"name"`
			NowUnix                int64           `json:"nowUnix"`
			Exp                    int64           `json:"exp"`
			AlreadyConsumed        bool            `json:"alreadyConsumed"`
			TamperedLinkSecret     string          `json:"tamperedLinkSecret"`
			JoinProof              string          `json:"joinProof"`
			ExpectedJoinProof      string          `json:"expectedJoinProof"`
			ExpectedIK             string          `json:"expectedIk"`
			PresentedFromKeySha256 string          `json:"presentedFromKeySha256"`
			ReplacedBox            json.RawMessage `json:"replacedBox"`
		} `json:"negative"`
	}
	readCircleCatalogJSON(t, "02-join-box-link.json", &doc)

	// Verify joinProof and inviterProof HMACs.
	var clear struct {
		V            int    `json:"v"`
		LinkID       string `json:"linkId"`
		Method       string `json:"method"`
		CircleID     string `json:"circleId"`
		Epoch        uint32 `json:"epoch"`
		CircleSecret string `json:"circleSecret"`
		Proof        string `json:"proof"`
		IssuedAt     string `json:"issuedAt"`
	}
	if err := json.Unmarshal(doc.Valid.ExpectedClearPayload, &clear); err != nil {
		t.Fatal(err)
	}
	var mJoin []byte
	mJoin = append(mJoin, []byte("fmsx-circle-v1 join-proof")...)
	mJoin = append(mJoin, 1)
	mJoin = append(mJoin, lpBytes(mustB64URL(t, doc.Valid.Fields.LID))...)
	mJoin = append(mJoin, lpBytes([]byte(doc.Valid.ScopeBytesUtf8))...)
	mJoin = append(mJoin, lpBytes([]byte(doc.Valid.Fields.INV))...)
	mJoin = append(mJoin, lpBytes(mustB64URL(t, doc.Valid.Fields.IK))...)
	mJoin = append(mJoin, lpBytes([]byte(doc.Valid.JoinerDeviceID))...)
	mJoin = append(mJoin, lpBytes(mustB64URL(t, doc.Valid.JoinerKEM))...)
	if got := base64.RawURLEncoding.EncodeToString(hmacSHA256(mustB64URL(t, doc.Valid.Fields.LS), mJoin)); got != doc.Valid.JoinProof {
		t.Fatalf("joinProof mismatch: got %s want %s", got, doc.Valid.JoinProof)
	}
	var mAck []byte
	mAck = append(mAck, []byte("fmsx-circle-v1 join-ack")...)
	mAck = append(mAck, 1)
	mAck = append(mAck, lpBytes(mustB64URL(t, doc.Valid.Fields.LID))...)
	mAck = append(mAck, lpBytes([]byte(doc.Valid.ScopeBytesUtf8))...)
	mAck = append(mAck, lpBytes(mustB64URL(t, clear.CircleID))...)
	var ep [4]byte
	binary.BigEndian.PutUint32(ep[:], clear.Epoch)
	mAck = append(mAck, ep[:]...)
	mAck = append(mAck, lpBytes([]byte(doc.Valid.Fields.INV))...)
	mAck = append(mAck, lpBytes(mustB64URL(t, devs["dev-pc-a"].KEM))...)
	mAck = append(mAck, lpBytes([]byte(doc.Valid.JoinerDeviceID))...)
	mAck = append(mAck, lpBytes(mustB64URL(t, doc.Valid.JoinerKEM))...)
	if got := base64.RawURLEncoding.EncodeToString(hmacSHA256(mustB64URL(t, doc.Valid.Fields.LS), mAck)); got != doc.Valid.InviterProof {
		t.Fatalf("inviterProof mismatch: got %s want %s", got, doc.Valid.InviterProof)
	}

	// Decode frames via wire.Decode and replay against the real server.
	reqEnv, err := wire.Decode(doc.Valid.CircleJoinRequestFrame)
	if err != nil {
		t.Fatalf("decode circleJoinRequestFrame: %v", err)
	}
	putEnv, err := wire.Decode(doc.Valid.CircleBoxPutFrame)
	if err != nil {
		t.Fatalf("decode circleBoxPutFrame: %v", err)
	}
	req := reqEnv.(*wire.CircleJoinRequest)
	put := putEnv.(*wire.CircleBoxPut)

	// Open HPKE Auth box using sealer.go openBox.
	opened, _, err := openBox(put.Box, devs["dev-phone-b"].ID, mustPrivKey(t, devs["dev-phone-b"].PrivHex), devs["dev-pc-a"].KEM, doc.Context)
	if err != nil {
		t.Fatalf("openBox join box: %v", err)
	}
	if !bytes.Equal(bytes.TrimSpace(opened), bytes.TrimSpace(doc.Valid.ExpectedClearPayload)) {
		// Compare normalized JSON objects.
		var gotObj, wantObj map[string]any
		if json.Unmarshal(opened, &gotObj) != nil || json.Unmarshal(doc.Valid.ExpectedClearPayload, &wantObj) != nil || fmt.Sprint(gotObj) != fmt.Sprint(wantObj) {
			t.Fatalf("join payload mismatch:\n got  %s\n want %s", opened, doc.Valid.ExpectedClearPayload)
		}
	}

	r := newRig("catalog-circle-02", rigOpts{sealed: true, circle: true, logins: []string{account}})
	defer mustClose(r)
	tr := r.newTranscript("catalog-02", "")
	inv := r.open(tr, "inv", "tls", "inviter")
	inv.send(&wire.Enroll{
		Login: account, Password: testkit.TestPassword, DeviceID: devs["dev-pc-a"].ID,
		DeviceName: "PC", Product: "fms-windows", Capabilities: []string{wire.E2ECapability, wire.CapabilityCircle},
		KeepaliveSeconds: 30, E2EKey: devs["dev-pc-a"].Key,
	})
	_ = inv.expect(wire.TypeEnrolled).(*wire.Enrolled)
	inv.auth()
	r.control(inv, devs["dev-pc-a"].ID)

	joiner := r.open(tr, "joiner", "tls", "joiner")
	joiner.send(&wire.Enroll{
		Login: account, Password: testkit.TestPassword, DeviceID: devs["dev-phone-b"].ID,
		DeviceName: "Phone", Product: "fms-android", Capabilities: []string{wire.E2ECapability, wire.CapabilityCircle},
		KeepaliveSeconds: 30, E2EKey: devs["dev-phone-b"].Key,
	})
	_ = joiner.expect(wire.TypeEnrolled).(*wire.Enrolled)
	joiner.auth()
	r.control(joiner, devs["dev-phone-b"].ID)

	joiner.send(req)
	_ = joiner.expect(wire.TypeCircleOK).(*wire.CircleOK)
	fwd := inv.expect(wire.TypeCircleJoinRequest).(*wire.CircleJoinRequest)
	if fwd.FromDeviceID != devs["dev-phone-b"].ID || fwd.Proof != req.Proof {
		t.Fatalf("forwarded join-request mismatch: %+v", fwd)
	}

	inv.send(put)
	_ = inv.expect(wire.TypeCircleOK).(*wire.CircleOK)
	arr := joiner.expect(wire.TypeCircleBoxArrived).(*wire.CircleBoxArrived)
	if arr.Count != 1 {
		t.Fatalf("arrived count=%d want 1", arr.Count)
	}
	joiner.send(&wire.CircleBoxList{Since: int64Ptr(0)})
	q := joiner.expect(wire.TypeCircleBoxQueue).(*wire.CircleBoxQueue)
	if len(q.Records) != 1 || q.Records[0].BoxID != put.BoxID {
		t.Fatalf("queued join box mismatch: %+v", q)
	}
	joiner.send(&wire.CircleBoxAck{BoxID: put.BoxID})
	_ = joiner.expect(wire.TypeCircleOK).(*wire.CircleOK)

	// Negative checks.
	for _, neg := range doc.Negative {
		switch neg.Name {
		case "used-link":
			if !neg.AlreadyConsumed {
				t.Errorf("used-link must have alreadyConsumed=true")
			}
		case "expired-link":
			if neg.NowUnix <= neg.Exp {
				t.Errorf("expired-link should have nowUnix > exp")
			}
		case "tampered-link-secret":
			got := base64.RawURLEncoding.EncodeToString(hmacSHA256(mustB64URL(t, neg.TamperedLinkSecret), mJoin))
			if got != neg.JoinProof || got == neg.ExpectedJoinProof {
				t.Errorf("tampered-link-secret mismatch: got=%s vec=%s", got, neg.JoinProof)
			}
		case "wrong-from-key":
			var rb struct {
				FromKey string `json:"fromKey"`
			}
			_ = json.Unmarshal(neg.ReplacedBox, &rb)
			sum := sha256.Sum256(mustB64URL(t, rb.FromKey))
			gotIK := base64.RawURLEncoding.EncodeToString(sum[:])
			if gotIK != neg.PresentedFromKeySha256 || gotIK == neg.ExpectedIK {
				t.Errorf("wrong-from-key pin mismatch: got=%s presented=%s", gotIK, neg.PresentedFromKeySha256)
			}
		}
	}
}

func TestCircleV1Catalog03SecretRotation(t *testing.T) {
	_, devs := loadCircleDevices(t)
	var doc struct {
		Valid struct {
			Context              string          `json:"context"`
			BoxID                string          `json:"boxId"`
			Epoch                uint32          `json:"epoch"`
			BoxHash              string          `json:"boxHash"`
			ReorderedKeysBoxHash string          `json:"reorderedKeysBoxHash"`
			CircleBoxPutFrame    json.RawMessage `json:"circleBoxPutFrame"`
			ExpectedClearPayload json.RawMessage `json:"expectedClearPayload"`
		} `json:"valid"`
		TieBreakers []struct {
			Name   string `json:"name"`
			Epoch3 *struct {
				Context              string          `json:"context"`
				BoxHash              string          `json:"boxHash"`
				Box                  json.RawMessage `json:"box"`
				ExpectedClearPayload json.RawMessage `json:"expectedClearPayload"`
			} `json:"epoch3"`
			CandidateA *struct {
				BoxHash              string          `json:"boxHash"`
				Box                  json.RawMessage `json:"box"`
				BoxWithReversedKeys  json.RawMessage `json:"boxWithReversedKeys"`
				ExpectedClearPayload json.RawMessage `json:"expectedClearPayload"`
			} `json:"candidateA"`
			CandidateB *struct {
				BoxHash              string          `json:"boxHash"`
				Box                  json.RawMessage `json:"box"`
				ExpectedClearPayload json.RawMessage `json:"expectedClearPayload"`
			} `json:"candidateB"`
		} `json:"tieBreakers"`
	}
	readCircleCatalogJSON(t, "03-secret-rotation.json", &doc)

	putEnv, err := wire.Decode(doc.Valid.CircleBoxPutFrame)
	if err != nil {
		t.Fatalf("decode secret rotation boxPut: %v", err)
	}
	put := putEnv.(*wire.CircleBoxPut)

	if h := computeCircleBoxHash(t, put.Box); h != doc.Valid.BoxHash || h != doc.Valid.ReorderedKeysBoxHash {
		t.Fatalf("boxHash=%s want %s / %s", h, doc.Valid.BoxHash, doc.Valid.ReorderedKeysBoxHash)
	}
	// dev-phone-b opens; dev-removed-d cannot.
	opened, _, err := openBox(put.Box, devs["dev-phone-b"].ID, mustPrivKey(t, devs["dev-phone-b"].PrivHex), devs["dev-pc-a"].KEM, doc.Valid.Context)
	if err != nil {
		t.Fatalf("dev-phone-b open rotation box: %v", err)
	}
	var gotObj, wantObj map[string]any
	if json.Unmarshal(opened, &gotObj) != nil || json.Unmarshal(doc.Valid.ExpectedClearPayload, &wantObj) != nil || fmt.Sprint(gotObj) != fmt.Sprint(wantObj) {
		t.Fatalf("rotation payload mismatch:\n got  %s\n want %s", opened, doc.Valid.ExpectedClearPayload)
	}
	if _, _, err := openBox(put.Box, devs["dev-removed-d"].ID, mustPrivKey(t, devs["dev-removed-d"].PrivHex), devs["dev-pc-a"].KEM, doc.Valid.Context); err == nil {
		t.Fatal("removed device must not open rotation box")
	}

	// Verify tie-breaker boxHashes and decryption.
	for _, tb := range doc.TieBreakers {
		if tb.Epoch3 != nil {
			if h := computeCircleBoxHash(t, tb.Epoch3.Box); h != tb.Epoch3.BoxHash {
				t.Errorf("%s: epoch3 boxHash=%s want %s", tb.Name, h, tb.Epoch3.BoxHash)
			}
			if _, _, err := openBox(tb.Epoch3.Box, devs["dev-tablet-c"].ID, mustPrivKey(t, devs["dev-tablet-c"].PrivHex), devs["dev-pc-a"].KEM, tb.Epoch3.Context); err != nil {
				t.Errorf("%s: open epoch3: %v", tb.Name, err)
			}
		}
		if tb.CandidateA != nil && tb.CandidateB != nil {
			ha := computeCircleBoxHash(t, tb.CandidateA.Box)
			hRev := computeCircleBoxHash(t, tb.CandidateA.BoxWithReversedKeys)
			hb := computeCircleBoxHash(t, tb.CandidateB.Box)
			if ha != tb.CandidateA.BoxHash || hRev != ha || hb != tb.CandidateB.BoxHash || !(ha < hb) {
				t.Errorf("%s: tie-breaker hashes wrong: ha=%s hRev=%s hb=%s", tb.Name, ha, hRev, hb)
			}
		}
	}

	// Replay over real server with online dev-phone-b and offline dev-tablet-c.
	r := newRig("catalog-circle-03", rigOpts{sealed: true, circle: true, logins: []string{account}})
	defer mustClose(r)
	tr := r.newTranscript("catalog-03", "")
	enrollDev := func(stream, name string, d struct {
		ID, PrivHex, KEM, KEMHash string
		Key                       *wire.E2EKey
	}) (*sess, string) {
		s := r.open(tr, stream, "tls", name)
		s.send(&wire.Enroll{
			Login: account, Password: testkit.TestPassword, DeviceID: d.ID, DeviceName: name,
			Product: "fms-windows", Capabilities: []string{wire.E2ECapability, wire.CapabilityCircle},
			KeepaliveSeconds: 30, E2EKey: d.Key,
		})
		en := s.expect(wire.TypeEnrolled).(*wire.Enrolled)
		s.auth()
		return s, en.DeviceToken
	}
	pc, _ := enrollDev("pc", "PC", devs["dev-pc-a"])
	r.control(pc, devs["dev-pc-a"].ID)
	ph, _ := enrollDev("phone", "Phone", devs["dev-phone-b"])
	r.control(ph, devs["dev-phone-b"].ID)
	tab, tabTok := enrollDev("tab-enroll", "Tablet", devs["dev-tablet-c"])
	tab.send(&wire.Bye{})
	tab.expectClosed()
	r.until("tablet offline", func() bool { return !r.env.Dir.DeviceOnline(account, devs["dev-tablet-c"].ID) })

	pc.send(put)
	_ = pc.expect(wire.TypeCircleOK).(*wire.CircleOK)
	_ = ph.expect(wire.TypeCircleBoxArrived).(*wire.CircleBoxArrived)
	ph.send(&wire.CircleBoxAck{BoxID: put.BoxID})
	_ = ph.expect(wire.TypeCircleOK).(*wire.CircleOK)

	tab2 := r.hello(tr, "tab-back", "tablet reconnects", devs["dev-tablet-c"].ID, tabTok)
	r.control(tab2, devs["dev-tablet-c"].ID)
	tab2.send(&wire.CircleBoxList{Since: int64Ptr(0)})
	q := tab2.expect(wire.TypeCircleBoxQueue).(*wire.CircleBoxQueue)
	if len(q.Records) != 1 || q.Records[0].BoxID != put.BoxID {
		t.Fatalf("tablet offline pickup mismatch: %+v", q)
	}
	tab2.send(&wire.CircleBoxAck{BoxID: put.BoxID})
	_ = tab2.expect(wire.TypeCircleOK).(*wire.CircleOK)
}

func TestCircleV1Catalog04SASCommitment(t *testing.T) {
	_, devs := loadCircleDevices(t)
	var doc struct {
		Context string `json:"context"`
		Valid   struct {
			SessionID        string `json:"sessionId"`
			ScopeBytesUtf8   string `json:"scopeBytesUtf8"`
			ApproverDeviceID string `json:"approverDeviceId"`
			ApproverKEM      string `json:"approverKem"`
			JoinerDeviceID   string `json:"joinerDeviceId"`
			JoinerKEM        string `json:"joinerKem"`
			NonceA           string `json:"nonceA"`
			NonceB           string `json:"nonceB"`
			CommitB          string `json:"commitB"`
			SASDigest        string `json:"sasDigest"`
			SASCode          string `json:"sasCode"`
			Frames           struct {
				Start  json.RawMessage `json:"start"`
				Accept json.RawMessage `json:"accept"`
				Reveal json.RawMessage `json:"reveal"`
				BoxPut json.RawMessage `json:"boxPut"`
			} `json:"frames"`
			ExpectedClearPayload json.RawMessage `json:"expectedClearPayload"`
		} `json:"valid"`
		Negative []struct {
			Name                string          `json:"name"`
			CommitB             string          `json:"commitB"`
			RevealedNonceB      string          `json:"revealedNonceB"`
			RecomputedCommit    string          `json:"recomputedCommit"`
			AbortFrame          json.RawMessage `json:"abortFrame"`
			AlteredApproverKEM  string          `json:"alteredApproverKem"`
			AlteredJoinerKEM    string          `json:"alteredJoinerKem"`
			RecomputedSASDigest string          `json:"recomputedSasDigest"`
			RecomputedSASCode   string          `json:"recomputedSasCode"`
		} `json:"negative"`
	}
	readCircleCatalogJSON(t, "04-sas-commitment.json", &doc)

	commitOf := func(nonceB string) string {
		var m []byte
		m = append(m, []byte("fmsx-circle-v1 sas-commit")...)
		m = append(m, 1)
		m = append(m, lpBytes(mustB64URL(t, doc.Valid.SessionID))...)
		m = append(m, lpBytes([]byte(doc.Valid.ScopeBytesUtf8))...)
		m = append(m, lpBytes([]byte(doc.Valid.JoinerDeviceID))...)
		m = append(m, lpBytes(mustB64URL(t, doc.Valid.JoinerKEM))...)
		m = append(m, lpBytes(mustB64URL(t, nonceB))...)
		sum := sha256.Sum256(m)
		return base64.RawURLEncoding.EncodeToString(sum[:])
	}
	sasOf := func(appKEM, joinKEM string) (string, string) {
		var m []byte
		m = append(m, []byte("fmsx-circle-v1 sas-code")...)
		m = append(m, 1)
		m = append(m, lpBytes(mustB64URL(t, doc.Valid.SessionID))...)
		m = append(m, lpBytes([]byte(doc.Valid.ScopeBytesUtf8))...)
		m = append(m, lpBytes([]byte(doc.Valid.ApproverDeviceID))...)
		m = append(m, lpBytes(mustB64URL(t, appKEM))...)
		m = append(m, lpBytes([]byte(doc.Valid.JoinerDeviceID))...)
		m = append(m, lpBytes(mustB64URL(t, joinKEM))...)
		m = append(m, lpBytes(mustB64URL(t, doc.Valid.NonceA))...)
		m = append(m, lpBytes(mustB64URL(t, doc.Valid.NonceB))...)
		sum := sha256.Sum256(m)
		val := binary.BigEndian.Uint64(sum[:8]) % 1000000
		return base64.RawURLEncoding.EncodeToString(sum[:]), fmt.Sprintf("%03d %03d", val/1000, val%1000)
	}

	if got := commitOf(doc.Valid.NonceB); got != doc.Valid.CommitB {
		t.Fatalf("commitB=%s want %s", got, doc.Valid.CommitB)
	}
	if dig, code := sasOf(doc.Valid.ApproverKEM, doc.Valid.JoinerKEM); dig != doc.Valid.SASDigest || code != doc.Valid.SASCode {
		t.Fatalf("sas=(%s,%s) want (%s,%s)", dig, code, doc.Valid.SASDigest, doc.Valid.SASCode)
	}

	startEnv, _ := wire.Decode(doc.Valid.Frames.Start)
	acceptEnv, _ := wire.Decode(doc.Valid.Frames.Accept)
	revealEnv, _ := wire.Decode(doc.Valid.Frames.Reveal)
	boxPutEnv, _ := wire.Decode(doc.Valid.Frames.BoxPut)
	abortEnv, _ := wire.Decode(doc.Negative[0].AbortFrame)
	put := boxPutEnv.(*wire.CircleBoxPut)

	opened, _, err := openBox(put.Box, devs["dev-phone-b"].ID, mustPrivKey(t, devs["dev-phone-b"].PrivHex), devs["dev-pc-a"].KEM, doc.Context)
	if err != nil {
		t.Fatalf("openBox SAS join box: %v", err)
	}
	var gotObj, wantObj map[string]any
	if json.Unmarshal(opened, &gotObj) != nil || json.Unmarshal(doc.Valid.ExpectedClearPayload, &wantObj) != nil || fmt.Sprint(gotObj) != fmt.Sprint(wantObj) {
		t.Fatalf("SAS join payload mismatch:\n got  %s\n want %s", opened, doc.Valid.ExpectedClearPayload)
	}

	// Replay over real server.
	r := newRig("catalog-circle-04", rigOpts{sealed: true, circle: true, logins: []string{account}})
	defer mustClose(r)
	tr := r.newTranscript("catalog-04", "")
	a := r.open(tr, "a", "tls", "approver")
	a.send(&wire.Enroll{
		Login: account, Password: testkit.TestPassword, DeviceID: devs["dev-pc-a"].ID,
		DeviceName: "PC", Product: "fms-windows", Capabilities: []string{wire.E2ECapability, wire.CapabilityCircle},
		KeepaliveSeconds: 30, E2EKey: devs["dev-pc-a"].Key,
	})
	_ = a.expect(wire.TypeEnrolled).(*wire.Enrolled)
	a.auth()
	r.control(a, devs["dev-pc-a"].ID)

	b := r.open(tr, "b", "tls", "joiner")
	b.send(&wire.Enroll{
		Login: account, Password: testkit.TestPassword, DeviceID: devs["dev-phone-b"].ID,
		DeviceName: "Phone", Product: "fms-android", Capabilities: []string{wire.E2ECapability, wire.CapabilityCircle},
		KeepaliveSeconds: 30, E2EKey: devs["dev-phone-b"].Key,
	})
	_ = b.expect(wire.TypeEnrolled).(*wire.Enrolled)
	b.auth()
	r.control(b, devs["dev-phone-b"].ID)

	b.send(startEnv)
	_ = b.expect(wire.TypeCircleOK).(*wire.CircleOK)
	if fwd := a.expect(wire.TypeCircleSASStart).(*wire.CircleSASStart); fwd.FromDeviceID != devs["dev-phone-b"].ID {
		t.Fatalf("sas-start fromDeviceId=%q", fwd.FromDeviceID)
	}
	a.send(acceptEnv)
	_ = a.expect(wire.TypeCircleOK).(*wire.CircleOK)
	if fwd := b.expect(wire.TypeCircleSASAccept).(*wire.CircleSASAccept); fwd.FromDeviceID != devs["dev-pc-a"].ID {
		t.Fatalf("sas-accept fromDeviceId=%q", fwd.FromDeviceID)
	}
	b.send(revealEnv)
	_ = b.expect(wire.TypeCircleOK).(*wire.CircleOK)
	if fwd := a.expect(wire.TypeCircleSASReveal).(*wire.CircleSASReveal); fwd.FromDeviceID != devs["dev-phone-b"].ID {
		t.Fatalf("sas-reveal fromDeviceId=%q", fwd.FromDeviceID)
	}
	a.send(put)
	_ = a.expect(wire.TypeCircleOK).(*wire.CircleOK)
	_ = b.expect(wire.TypeCircleBoxArrived).(*wire.CircleBoxArrived)
	b.send(&wire.CircleBoxAck{BoxID: put.BoxID})
	_ = b.expect(wire.TypeCircleOK).(*wire.CircleOK)
	a.send(abortEnv)
	_ = a.expect(wire.TypeCircleOK).(*wire.CircleOK)
	if fwd := b.expect(wire.TypeCircleSASAbort).(*wire.CircleSASAbort); fwd.FromDeviceID != devs["dev-pc-a"].ID {
		t.Fatalf("sas-abort fromDeviceId=%q", fwd.FromDeviceID)
	}

	for _, neg := range doc.Negative {
		switch neg.Name {
		case "mismatched-commitment":
			if got := commitOf(neg.RevealedNonceB); got != neg.RecomputedCommit || got == neg.CommitB {
				t.Errorf("mismatched-commitment: got=%s want=%s", got, neg.RecomputedCommit)
			}
		case "altered-approver-key":
			if dig, code := sasOf(neg.AlteredApproverKEM, doc.Valid.JoinerKEM); dig != neg.RecomputedSASDigest || code != neg.RecomputedSASCode {
				t.Errorf("altered-approver-key: got=(%s,%s) want=(%s,%s)", dig, code, neg.RecomputedSASDigest, neg.RecomputedSASCode)
			}
		case "altered-joiner-key":
			if dig, code := sasOf(doc.Valid.ApproverKEM, neg.AlteredJoinerKEM); dig != neg.RecomputedSASDigest || code != neg.RecomputedSASCode {
				t.Errorf("altered-joiner-key: got=(%s,%s) want=(%s,%s)", dig, code, neg.RecomputedSASDigest, neg.RecomputedSASCode)
			}
		}
	}
}

func TestCircleV1Catalog05PasswordChangeKeepDevices(t *testing.T) {
	_, devs := loadCircleDevices(t)
	var doc struct {
		Cases []struct {
			Name    string `json:"name"`
			Request struct {
				CurrentPassword string `json:"currentPassword"`
				OldPassword     string `json:"oldPassword"`
				NewPassword     string `json:"newPassword"`
				KeepDevices     *bool  `json:"keepDevices"`
			} `json:"request"`
			Expected struct {
				PasswordHashUpdated         bool            `json:"passwordHashUpdated"`
				CallerDeviceTokenRotated    bool            `json:"callerDeviceTokenRotated"`
				OutstandingPairingBurned    bool            `json:"outstandingPairingCodesBurned"`
				OtherDeviceTokensPreserved  bool            `json:"otherDeviceTokensPreserved"`
				OtherControlStreamsClosed   bool            `json:"otherControlStreamsClosed"`
				CircleTagUnchanged          bool            `json:"circleTagUnchanged"`
				UnchangedCircleRecord       json.RawMessage `json:"unchangedCircleRecord"`
			} `json:"expected"`
		} `json:"cases"`
	}
	readCircleCatalogJSON(t, "05-password-change-keep-devices.json", &doc)

	for _, tc := range doc.Cases {
		t.Run(tc.Name, func(t *testing.T) {
			oldPW := tc.Request.OldPassword
			if oldPW == "" {
				oldPW = tc.Request.CurrentPassword
			}
			r := newRig("catalog-circle-05-"+tc.Name, rigOpts{sealed: true, circle: true, logins: []string{account}})
			defer mustClose(r)
			if _, err := r.env.Accounts.SetPassword(account, oldPW); err != nil {
				t.Fatal(err)
			}
			tr := r.newTranscript("catalog-05-"+tc.Name, "")
			a := r.open(tr, "a", "tls", "caller")
			a.send(&wire.Enroll{
				Login: account, Password: oldPW, DeviceID: devs["dev-pc-a"].ID,
				DeviceName: "PC", Product: "fms-windows", Capabilities: []string{wire.E2ECapability, wire.CapabilityCircle},
				KeepaliveSeconds: 30, E2EKey: devs["dev-pc-a"].Key,
			})
			aTok := a.expect(wire.TypeEnrolled).(*wire.Enrolled).DeviceToken
			a.auth()
			r.control(a, devs["dev-pc-a"].ID)

			b := r.open(tr, "b", "tls", "other")
			b.send(&wire.Enroll{
				Login: account, Password: oldPW, DeviceID: devs["dev-phone-b"].ID,
				DeviceName: "Phone", Product: "fms-android", Capabilities: []string{wire.E2ECapability, wire.CapabilityCircle},
				KeepaliveSeconds: 30, E2EKey: devs["dev-phone-b"].Key,
			})
			bTok := b.expect(wire.TypeEnrolled).(*wire.Enrolled).DeviceToken
			b.auth()
			r.control(b, devs["dev-phone-b"].ID)

			if len(tc.Expected.UnchangedCircleRecord) > 0 {
				a.send(&wire.CircleRecordPut{Circle: tc.Expected.UnchangedCircleRecord})
				_ = a.expect(wire.TypeCircleOK).(*wire.CircleOK)
			}
			a.send(&wire.PairingRequest{})
			code := a.expect(wire.TypePairingCode).(*wire.PairingCode).Code

			keep := false
			if tc.Request.KeepDevices != nil {
				keep = *tc.Request.KeepDevices
			}
			a.send(&wire.PasswordChange{OldPassword: oldPW, NewPassword: tc.Request.NewPassword, KeepDevices: keep})
			pc := a.expect(wire.TypePasswordChanged).(*wire.PasswordChanged)

			if (pc.DeviceToken != aTok) != tc.Expected.CallerDeviceTokenRotated {
				t.Fatalf("caller token rotation mismatch")
			}
			if r.env.Accounts.VerifyPassword(account, tc.Request.NewPassword) != tc.Expected.PasswordHashUpdated {
				t.Fatalf("password hash update mismatch")
			}
			if r.env.Accounts.RedeemPairingCode(account, code) == tc.Expected.OutstandingPairingBurned {
				t.Fatalf("pairing code burn mismatch")
			}
			if tc.Expected.OtherControlStreamsClosed {
				b.expectClosed()
				chk := r.open(tr, "b-chk", "tls", "signed-out check")
				chk.send(&wire.Hello{DeviceID: devs["dev-phone-b"].ID, DeviceToken: bTok, KeepaliveSeconds: 30})
				chk.expectRefused(wire.ReasonSignedOut)
				chk.expectClosed()
			} else {
				b.send(&wire.Keepalive{})
				_ = b.expect(wire.TypeKeepalive).(*wire.Keepalive)
				chk := r.open(tr, "b-chk", "tls", "still valid check")
				chk.send(&wire.Hello{DeviceID: devs["dev-phone-b"].ID, DeviceToken: bTok, KeepaliveSeconds: 30})
				_ = chk.expect(wire.TypeWelcome).(*wire.Welcome)
				chk.send(&wire.Bye{})
				chk.expectClosed()
			}
			if tc.Expected.CircleTagUnchanged && len(tc.Expected.UnchangedCircleRecord) > 0 {
				a.send(&wire.List{})
				dir := a.expect(wire.TypeDirectory).(*wire.Directory)
				var joined strings.Builder
				for _, raw := range dir.Devices {
					joined.Write(raw)
				}
				if !strings.Contains(joined.String(), `"zKcLnzT0t-GGImh3_169nU06KVjIKWOsJ9pjxPFOaeA"`) {
					t.Fatalf("circle record changed after password-change: %s", joined.String())
				}
			}

			// Operator reset always closes every device stream, including caller.
			if _, err := r.env.Ops.SetPassword(account, "AdminResetPw9!"); err != nil {
				t.Fatal(err)
			}
			a.expectClosed()
			_ = time.Second
		})
	}
}

func TestCircleV1Catalog07OlderBuildEnroll(t *testing.T) {
	_, devs := loadCircleDevices(t)
	var doc struct {
		OlderBuildEnroll struct {
			DeviceID            string `json:"deviceId"`
			OtherMemberDeviceID string `json:"otherMemberDeviceId"`
			StoredBefore        struct {
				Capabilities []string        `json:"capabilities"`
				Circle       json.RawMessage `json:"circle"`
			} `json:"storedBefore"`
			Steps []struct {
				Name                   string          `json:"name"`
				Frame                  string          `json:"frame"`
				Capabilities           []string        `json:"capabilities"`
				Circle                 json.RawMessage `json:"circle"`
				ExpectedStoredCircle   json.RawMessage `json:"expectedStoredCircle"`
				ExpectedVerifiedMember bool            `json:"expectedVerifiedMember"`
			} `json:"steps"`
		} `json:"olderBuildEnroll"`
	}
	readCircleCatalogJSON(t, "07-behind-and-handover.json", &doc)
	obe := doc.OlderBuildEnroll

	findDev := func(id string) struct {
		ID, PrivHex, KEM, KEMHash string
		Key                       *wire.E2EKey
	} {
		for _, d := range devs {
			if d.ID == id {
				return d
			}
		}
		t.Fatalf("deviceId %q not found in 00-test-devices.json", id)
		return struct {
			ID, PrivHex, KEM, KEMHash string
			Key                       *wire.E2EKey
		}{}
	}
	target := findDev(obe.DeviceID)
	other := findDev(obe.OtherMemberDeviceID)

	r := newRig("catalog-circle-07-jz", rigOpts{sealed: true, circle: true, logins: []string{account}})
	defer mustClose(r)
	tr := r.newTranscript("catalog-07-jz", "")

	// Enroll target with initial storedBefore capabilities and circle record.
	a := r.open(tr, "a", "tls", "initial linked enroll")
	a.send(&wire.Enroll{
		Login: account, Password: testkit.TestPassword, DeviceID: target.ID,
		DeviceName: "dev-phone-b", Product: "fms-windows", ProductVersion: "26.12.29.1406",
		Capabilities: obe.StoredBefore.Capabilities, KeepaliveSeconds: 30, E2EKey: target.Key,
		Circle: obe.StoredBefore.Circle,
	})
	_ = a.expect(wire.TypeEnrolled).(*wire.Enrolled)
	a.auth()
	r.control(a, target.ID)

	b := r.open(tr, "b", "tls", "other member")
	b.send(&wire.Enroll{
		Login: account, Password: testkit.TestPassword, DeviceID: other.ID,
		DeviceName: "dev-pc-a", Product: "fms-windows", ProductVersion: "26.12.29.1406",
		Capabilities: []string{wire.E2ECapability, wire.CapabilityCircle}, KeepaliveSeconds: 30, E2EKey: other.Key,
	})
	_ = b.expect(wire.TypeEnrolled).(*wire.Enrolled)
	b.auth()
	r.control(b, other.ID)

	readTargetCircle := func() (json.RawMessage, []string) {
		b.send(&wire.List{})
		dir := b.expect(wire.TypeDirectory).(*wire.Directory)
		for _, raw := range dir.Devices {
			var rec struct {
				DeviceID     string          `json:"deviceId"`
				Capabilities []string        `json:"capabilities"`
				Circle       json.RawMessage `json:"circle"`
			}
			if err := json.Unmarshal(raw, &rec); err != nil {
				t.Fatal(err)
			}
			if rec.DeviceID == target.ID {
				return bytes.TrimSpace(rec.Circle), rec.Capabilities
			}
		}
		t.Fatalf("target %s not in directory", target.ID)
		return nil, nil
	}
	assertCircleEqual := func(stepName string, got, want json.RawMessage) {
		want = bytes.TrimSpace(want)
		if len(want) == 0 || bytes.Equal(want, []byte("null")) {
			if len(got) != 0 && !bytes.Equal(got, []byte("null")) {
				t.Fatalf("%s: expected cleared circle, got %s", stepName, got)
			}
			return
		}
		var gm, wm map[string]any
		if err := json.Unmarshal(got, &gm); err != nil {
			t.Fatalf("%s: unmarshal got circle %q: %v", stepName, got, err)
		}
		if err := json.Unmarshal(want, &wm); err != nil {
			t.Fatalf("%s: unmarshal want circle %q: %v", stepName, want, err)
		}
		if gm["v"] != wm["v"] || gm["id"] != wm["id"] || gm["epoch"] != wm["epoch"] || gm["tag"] != wm["tag"] {
			t.Fatalf("%s: circle mismatch got %s want %s", stepName, got, want)
		}
	}

	lid := wire.NewID()
	proof := base64.RawURLEncoding.EncodeToString(bytes.Repeat([]byte{0x42}, 32))
	for _, st := range obe.Steps {
		switch st.Frame {
		case "enroll":
			prev := a
			a = r.open(tr, "a-"+st.Name, "tls", st.Name)
			a.send(&wire.Enroll{
				Login: account, Password: testkit.TestPassword, DeviceID: target.ID,
				DeviceName: "dev-phone-b", Product: "fms-windows", ProductVersion: st.Name,
				Capabilities: st.Capabilities, KeepaliveSeconds: 30, E2EKey: target.Key,
			})
			_ = a.expect(wire.TypeEnrolled).(*wire.Enrolled)
			a.auth()
			r.control(a, target.ID)
			prev.expectClosed()
		case "circle-record-put":
			a.send(&wire.CircleRecordPut{Circle: st.Circle})
			_ = a.expect(wire.TypeCircleOK).(*wire.CircleOK)
		default:
			t.Fatalf("unexpected frame %q in step %s", st.Frame, st.Name)
		}
		gotCircle, gotCaps := readTargetCircle()
		assertCircleEqual(st.Name, gotCircle, st.ExpectedStoredCircle)
		if !st.ExpectedVerifiedMember {
			if st.Name == "older-build-enrolls" {
				if bytes.Contains([]byte(strings.Join(gotCaps, ",")), []byte(wire.CapabilityCircle)) {
					t.Fatalf("%s: unexpected circle-v1 in %v", st.Name, gotCaps)
				}
				b.send(&wire.CircleJoinRequest{ToDeviceID: target.ID, LinkID: lid, Proof: proof})
				b.expectRefused(wire.ReasonNoReceiver)
			}
		} else {
			b.send(&wire.CircleJoinRequest{ToDeviceID: target.ID, LinkID: lid, Proof: proof})
			_ = b.expect(wire.TypeCircleOK).(*wire.CircleOK)
			_ = a.expect(wire.TypeCircleJoinRequest).(*wire.CircleJoinRequest)
		}
	}
}
