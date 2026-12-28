package main

import (
	"bytes"
	"crypto/ecdh"
	"crypto/sha256"
	"crypto/subtle"
	"encoding/base64"
	"encoding/binary"
	"encoding/json"
	"fmt"
	"os"
	"testing"
	"time"

	"fms/exchange-server/internal/testkit"
	"fms/exchange-server/internal/wire"
)

type kitCircleVectorDoc struct {
	Generator      string `json:"generator"`
	Endpoint       string `json:"endpoint"`
	Login          string `json:"login"`
	ScopeBytesUTF8 string `json:"scopeBytesUtf8"`
	CircleID       string `json:"circleId"`
	CircleSecret1  string `json:"circleSecret1"`
	CircleSecret2  string `json:"circleSecret2"`
	LinkID         string `json:"linkId"`
	LinkSecret     string `json:"linkSecret"`
	LinkText       string `json:"linkText"`
	SessionID      string `json:"sessionId"`
	NonceA         string `json:"nonceA"`
	NonceB         string `json:"nonceB"`
	IssuedAt       string `json:"issuedAt"`
	Devices        struct {
		Inviter struct {
			DeviceID      string `json:"deviceId"`
			PrivateKeyHex string `json:"privateKeyHex"`
			KEM           string `json:"kem"`
			IK            string `json:"ik"`
		} `json:"inviter"`
		Joiner struct {
			DeviceID      string `json:"deviceId"`
			PrivateKeyHex string `json:"privateKeyHex"`
			KEM           string `json:"kem"`
		} `json:"joiner"`
		Third struct {
			DeviceID      string `json:"deviceId"`
			PrivateKeyHex string `json:"privateKeyHex"`
			KEM           string `json:"kem"`
		} `json:"third"`
		Removed struct {
			DeviceID string `json:"deviceId"`
		} `json:"removed"`
	} `json:"devices"`
	ServerCircleRecord struct {
		V     int    `json:"v"`
		ID    string `json:"id"`
		Epoch uint32 `json:"epoch"`
		Tag   string `json:"tag"`
	} `json:"serverCircleRecord"`
	DriveCircleRecord struct {
		V     int    `json:"v"`
		ID    string `json:"id"`
		Epoch uint32 `json:"epoch"`
		Tag   string `json:"tag"`
	} `json:"driveCircleRecord"`
	JoinProof          string            `json:"joinProof"`
	InviterProof       string            `json:"inviterProof"`
	SasCommitB         string            `json:"sasCommitB"`
	SasDigest          string            `json:"sasDigest"`
	SasCode            string            `json:"sasCode"`
	JoinBoxLink        json.RawMessage   `json:"joinBoxLink"`
	JoinBoxSas         json.RawMessage   `json:"joinBoxSas"`
	JoinBoxLocal       json.RawMessage   `json:"joinBoxLocal"`
	SecretBox          json.RawMessage   `json:"secretBox"`
	SecretBoxHashHex   string            `json:"secretBoxHashHex"`
	Frames             map[string]json.RawMessage `json:"frames"`
}

func TestKitGeneratedCircleVectors(t *testing.T) {
	raw, err := os.ReadFile("../../testdata/kit-circle-v1.json")
	if err != nil {
		t.Fatalf("read kit-circle-v1.json: %v", err)
	}
	var doc kitCircleVectorDoc
	if err := json.Unmarshal(raw, &doc); err != nil {
		t.Fatalf("unmarshal kit-circle-v1.json: %v", err)
	}
	if doc.Generator != "Sza.ExchangeKit" {
		t.Fatalf("unexpected generator %q", doc.Generator)
	}

	scopeBytes := []byte(doc.ScopeBytesUTF8)
	circleIDRaw := mustB64URL(t, doc.CircleID)
	secret1 := mustB64URL(t, doc.CircleSecret1)
	secret2 := mustB64URL(t, doc.CircleSecret2)
	linkIDRaw := mustB64URL(t, doc.LinkID)
	linkSecret := mustB64URL(t, doc.LinkSecret)
	sessionIDRaw := mustB64URL(t, doc.SessionID)
	nonceA := mustB64URL(t, doc.NonceA)
	nonceB := mustB64URL(t, doc.NonceB)
	invKemRaw := mustB64URL(t, doc.Devices.Inviter.KEM)
	joinKemRaw := mustB64URL(t, doc.Devices.Joiner.KEM)
	ikRaw := mustB64URL(t, doc.Devices.Inviter.IK)

	invPriv := mustPrivKey(t, doc.Devices.Inviter.PrivateKeyHex)
	joinPriv := mustPrivKey(t, doc.Devices.Joiner.PrivateKeyHex)
	thirdPriv := mustPrivKey(t, doc.Devices.Third.PrivateKeyHex)
	_ = invPriv

	// 1. Recompute server and Drive circle.tag independently in Go.
	computeTag := func(scope []byte) string {
		var m []byte
		m = append(m, []byte("fmsx-circle-v1 tag")...)
		m = append(m, 1)
		m = append(m, lpBytes(circleIDRaw)...)
		var ep [4]byte
		binary.BigEndian.PutUint32(ep[:], 1)
		m = append(m, ep[:]...)
		m = append(m, lpBytes(scope)...)
		m = append(m, lpBytes([]byte(doc.Devices.Inviter.DeviceID))...)
		m = append(m, lpBytes(invKemRaw)...)
		return base64.RawURLEncoding.EncodeToString(hmacSHA256(secret1, m))
	}
	if got := computeTag(scopeBytes); got != doc.ServerCircleRecord.Tag {
		t.Fatalf("server tag mismatch: go=%s kit=%s", got, doc.ServerCircleRecord.Tag)
	}
	if got := computeTag([]byte("drive")); got != doc.DriveCircleRecord.Tag {
		t.Fatalf("drive tag mismatch: go=%s kit=%s", got, doc.DriveCircleRecord.Tag)
	}

	// 2. Verify inviter key hash, joinProof, and inviterProof.
	ikCheck := sha256.Sum256(invKemRaw)
	if !bytes.Equal(ikCheck[:], ikRaw) {
		t.Fatalf("ik hash mismatch")
	}
	var mJoin []byte
	mJoin = append(mJoin, []byte("fmsx-circle-v1 join-proof")...)
	mJoin = append(mJoin, 1)
	mJoin = append(mJoin, lpBytes(linkIDRaw)...)
	mJoin = append(mJoin, lpBytes(scopeBytes)...)
	mJoin = append(mJoin, lpBytes([]byte(doc.Devices.Inviter.DeviceID))...)
	mJoin = append(mJoin, lpBytes(ikRaw)...)
	mJoin = append(mJoin, lpBytes([]byte(doc.Devices.Joiner.DeviceID))...)
	mJoin = append(mJoin, lpBytes(joinKemRaw)...)
	if got := base64.RawURLEncoding.EncodeToString(hmacSHA256(linkSecret, mJoin)); got != doc.JoinProof {
		t.Fatalf("joinProof mismatch: go=%s kit=%s", got, doc.JoinProof)
	}

	var mAck []byte
	mAck = append(mAck, []byte("fmsx-circle-v1 join-ack")...)
	mAck = append(mAck, 1)
	mAck = append(mAck, lpBytes(linkIDRaw)...)
	mAck = append(mAck, lpBytes(scopeBytes)...)
	mAck = append(mAck, lpBytes(circleIDRaw)...)
	var ep1 [4]byte
	binary.BigEndian.PutUint32(ep1[:], 1)
	mAck = append(mAck, ep1[:]...)
	mAck = append(mAck, lpBytes([]byte(doc.Devices.Inviter.DeviceID))...)
	mAck = append(mAck, lpBytes(invKemRaw)...)
	mAck = append(mAck, lpBytes([]byte(doc.Devices.Joiner.DeviceID))...)
	mAck = append(mAck, lpBytes(joinKemRaw)...)
	if got := base64.RawURLEncoding.EncodeToString(hmacSHA256(linkSecret, mAck)); got != doc.InviterProof {
		t.Fatalf("inviterProof mismatch: go=%s kit=%s", got, doc.InviterProof)
	}

	// 3. Verify SAS commitB, sasDigest, and DDD DDD code.
	var mCommit []byte
	mCommit = append(mCommit, []byte("fmsx-circle-v1 sas-commit")...)
	mCommit = append(mCommit, 1)
	mCommit = append(mCommit, lpBytes(sessionIDRaw)...)
	mCommit = append(mCommit, lpBytes(scopeBytes)...)
	mCommit = append(mCommit, lpBytes([]byte(doc.Devices.Joiner.DeviceID))...)
	mCommit = append(mCommit, lpBytes(joinKemRaw)...)
	mCommit = append(mCommit, lpBytes(nonceB)...)
	commitSum := sha256.Sum256(mCommit)
	if got := base64.RawURLEncoding.EncodeToString(commitSum[:]); got != doc.SasCommitB {
		t.Fatalf("sasCommitB mismatch: go=%s kit=%s", got, doc.SasCommitB)
	}

	var mSas []byte
	mSas = append(mSas, []byte("fmsx-circle-v1 sas-code")...)
	mSas = append(mSas, 1)
	mSas = append(mSas, lpBytes(sessionIDRaw)...)
	mSas = append(mSas, lpBytes(scopeBytes)...)
	mSas = append(mSas, lpBytes([]byte(doc.Devices.Inviter.DeviceID))...)
	mSas = append(mSas, lpBytes(invKemRaw)...)
	mSas = append(mSas, lpBytes([]byte(doc.Devices.Joiner.DeviceID))...)
	mSas = append(mSas, lpBytes(joinKemRaw)...)
	mSas = append(mSas, lpBytes(nonceA)...)
	mSas = append(mSas, lpBytes(nonceB)...)
	sasSum := sha256.Sum256(mSas)
	if got := base64.RawURLEncoding.EncodeToString(sasSum[:]); got != doc.SasDigest {
		t.Fatalf("sasDigest mismatch: go=%s kit=%s", got, doc.SasDigest)
	}
	sasVal := binary.BigEndian.Uint64(sasSum[:8]) % 1000000
	wantSasCode := fmt.Sprintf("%03d %03d", sasVal/1000, sasVal%1000)
	if wantSasCode != doc.SasCode {
		t.Fatalf("sasCode mismatch: go=%q kit=%q", wantSasCode, doc.SasCode)
	}

	// 4. Open kit-sealed HPKE Auth join boxes (link, sas, local with proof omitted).
	checkJoinBox := func(name string, boxRaw json.RawMessage, contextRef, wantMethod, wantProof string, requireNoProof bool) {
		t.Helper()
		plain, _, err := openBox(boxRaw, doc.Devices.Joiner.DeviceID, joinPriv, doc.Devices.Inviter.KEM, "circle-join:"+contextRef)
		if err != nil {
			t.Fatalf("openBox %s failed: %v", name, err)
		}
		var obj map[string]any
		if err := json.Unmarshal(plain, &obj); err != nil {
			t.Fatalf("unmarshal %s payload: %v", name, err)
		}
		if obj["method"] != wantMethod {
			t.Fatalf("%s method=%v want %s", name, obj["method"], wantMethod)
		}
		if obj["circleId"] != doc.CircleID || obj["circleSecret"] != doc.CircleSecret1 {
			t.Fatalf("%s circle fields mismatch", name)
		}
		proofVal, hasProof := obj["proof"]
		if requireNoProof {
			if hasProof {
				t.Fatalf("%s must omit proof, got %v", name, proofVal)
			}
		} else {
			if !hasProof || proofVal != wantProof {
				t.Fatalf("%s proof=%v want %s", name, proofVal, wantProof)
			}
		}
	}
	checkJoinBox("link", doc.JoinBoxLink, doc.LinkID, "link", doc.InviterProof, false)
	checkJoinBox("sas", doc.JoinBoxSas, doc.SessionID, "sas", doc.SasDigest, false)
	checkJoinBox("local", doc.JoinBoxLocal, doc.LinkID, "local", "", true)

	// 5. Verify canonical boxHash and open secret rotation box with both joiner and third.
	if gotHash := computeCircleBoxHash(t, doc.SecretBox); gotHash != doc.SecretBoxHashHex {
		t.Fatalf("boxHash mismatch: go=%s kit=%s", gotHash, doc.SecretBoxHashHex)
	}
	for _, recipient := range []struct {
		name string
		id   string
		priv *ecdh.PrivateKey
	}{
		{"joiner", doc.Devices.Joiner.DeviceID, joinPriv},
		{"third", doc.Devices.Third.DeviceID, thirdPriv},
	} {
		plain, _, err := openBox(doc.SecretBox, recipient.id, recipient.priv, doc.Devices.Inviter.KEM, "circle-secret:2")
		if err != nil {
			t.Fatalf("openBox secret (%s) failed: %v", recipient.name, err)
		}
		var payload struct {
			V                int      `json:"v"`
			CircleID         string   `json:"circleId"`
			Epoch            uint32   `json:"epoch"`
			PrevEpoch        uint32   `json:"prevEpoch"`
			CircleSecret     string   `json:"circleSecret"`
			RemovedDeviceIDs []string `json:"removedDeviceIds"`
		}
		if err := json.Unmarshal(plain, &payload); err != nil {
			t.Fatalf("unmarshal secret payload: %v", err)
		}
		if payload.V != 1 || payload.CircleID != doc.CircleID || payload.Epoch != 2 || payload.PrevEpoch != 1 {
			t.Fatalf("unexpected secret payload header: %+v", payload)
		}
		if subtle.ConstantTimeCompare(mustB64URL(t, payload.CircleSecret), secret2) != 1 {
			t.Fatalf("secret2 mismatch")
		}
		if len(payload.RemovedDeviceIDs) != 1 || payload.RemovedDeviceIDs[0] != doc.Devices.Removed.DeviceID {
			t.Fatalf("removedDeviceIds mismatch: %v", payload.RemovedDeviceIDs)
		}
	}

	// 6. Decode every kit-generated wire frame with wire.Decode and replay through a live Go exchange server.
	for name, rawFrame := range doc.Frames {
		if _, err := wire.Decode(rawFrame); err != nil {
			t.Fatalf("wire.Decode(%s) failed: %v", name, err)
		}
	}
	env := testkit.StartServer(t, testkit.Options{Sealed: true, Circle: true, Logins: []string{doc.Login}})
	defer env.Stop()

	inv := env.NewDevice(doc.Login)
	inv.ID = doc.Devices.Inviter.DeviceID
	inv.Capabilities = []string{"e2e-v1", "circle-v1"}
	inv.E2EKey = &wire.E2EKey{V: 1, KEM: doc.Devices.Inviter.KEM}
	if _, err := inv.Enroll(); err != nil {
		t.Fatalf("enroll inviter: %v", err)
	}
	invCtl, err := inv.Online()
	if err != nil {
		t.Fatalf("online inviter: %v", err)
	}
	defer invCtl.Close()

	joiner := env.NewDevice(doc.Login)
	joiner.ID = doc.Devices.Joiner.DeviceID
	joiner.Capabilities = []string{"e2e-v1", "circle-v1"}
	joiner.E2EKey = &wire.E2EKey{V: 1, KEM: doc.Devices.Joiner.KEM}
	if _, err := joiner.Enroll(); err != nil {
		t.Fatalf("enroll joiner: %v", err)
	}
	joinCtl, err := joiner.Online()
	if err != nil {
		t.Fatalf("online joiner: %v", err)
	}
	defer joinCtl.Close()

	third := env.NewDevice(doc.Login)
	third.ID = doc.Devices.Third.DeviceID
	third.Capabilities = []string{"e2e-v1", "circle-v1"}
	third.E2EKey = &wire.E2EKey{V: 1, KEM: doc.Devices.Third.KEM}
	if _, err := third.Enroll(); err != nil {
		t.Fatalf("enroll third: %v", err)
	}

	sendAndExpectOK := func(ctl *testkit.Control, frameName string) {
		t.Helper()
		f, err := wire.Decode(doc.Frames[frameName])
		if err != nil {
			t.Fatalf("decode %s: %v", frameName, err)
		}
		if err := ctl.Send(f); err != nil {
			t.Fatalf("send %s: %v", frameName, err)
		}
		resp, err := ctl.Await(3*time.Second, wire.TypeCircleOK, wire.TypeRefused)
		if err != nil {
			t.Fatalf("await circle-ok for %s: %v", frameName, err)
		}
		if _, ok := resp.(*wire.CircleOK); !ok {
			t.Fatalf("expected circle-ok for %s, got %+v", frameName, resp)
		}
	}

	sendAndExpectOK(invCtl, "circleRecordPut")
	sendAndExpectOK(joinCtl, "circleJoinRequest")
	sendAndExpectOK(joinCtl, "circleSasStart")
	sendAndExpectOK(invCtl, "circleSasAccept")
	sendAndExpectOK(joinCtl, "circleSasReveal")
	sendAndExpectOK(joinCtl, "circleSasAbort")
	sendAndExpectOK(invCtl, "circleBoxPutSecret")

	listFrame, _ := wire.Decode(doc.Frames["circleBoxList"])
	if err := joinCtl.Send(listFrame); err != nil {
		t.Fatalf("send circleBoxList: %v", err)
	}
	qEnv, err := joinCtl.Await(3*time.Second, wire.TypeCircleBoxQueue)
	if err != nil {
		t.Fatalf("await circle-box-queue: %v", err)
	}
	q := qEnv.(*wire.CircleBoxQueue)
	if len(q.Records) != 1 {
		t.Fatalf("expected 1 queued box, got %d", len(q.Records))
	}
	sendAndExpectOK(joinCtl, "circleBoxAck")

	// Replay password-change with keepDevices=true.
	pwFrame, _ := wire.Decode(doc.Frames["passwordChangeKeepDevices"])
	pw := pwFrame.(*wire.PasswordChange)
	if !pw.KeepDevices {
		t.Fatalf("expected keepDevices=true in kit password-change frame")
	}
	pw.OldPassword = testkit.TestPassword
	pw.NewPassword = "NewPass-Kit-Replay-9"
	if err := invCtl.Send(pw); err != nil {
		t.Fatalf("send passwordChangeKeepDevices: %v", err)
	}
	if _, err := invCtl.Await(3*time.Second, wire.TypePasswordChanged); err != nil {
		t.Fatalf("await password-changed: %v", err)
	}
}
