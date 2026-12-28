package wire

import (
	"encoding/json"
	"strings"
	"testing"
)

const (
	sampleCircleID  = "24Ns3GBEVMb94CSQCJMrog"
	sampleCircleTag = "zKcLnzT0t-GGImh3_169nU06KVjIKWOsJ9pjxPFOaeA"
	sampleCircleRec = `{"v":1,"id":"` + sampleCircleID + `","epoch":1,"tag":"` + sampleCircleTag + `"}`
)

func uint32p(v uint32) *uint32 { return &v }

func circleSamples() []struct {
	name string
	e    Envelope
	json string
} {
	head := func(typ string) string { return `{"schemaVersion":2,"type":"` + typ + `"` }
	at := "2026-12-26T12:00:00Z"
	return []struct {
		name string
		e    Envelope
		json string
	}{
		{"circle-record-put", &CircleRecordPut{Circle: json.RawMessage(sampleCircleRec)},
			head("circle-record-put") + `,"circle":` + sampleCircleRec + `}`},
		{"circle-record-put-clear", &CircleRecordPut{Circle: json.RawMessage("null")},
			head("circle-record-put") + `,"circle":null}`},
		{"circle-join-request", &CircleJoinRequest{ToDeviceID: idB, LinkID: idA, Proof: sampleCircleTag},
			head("circle-join-request") + `,"toDeviceId":"` + idB + `","linkId":"` + idA + `","proof":"` + sampleCircleTag + `"}`},
		{"circle-join-request-forwarded", &CircleJoinRequest{FromDeviceID: idC, ToDeviceID: idB, LinkID: idA, Proof: sampleCircleTag},
			head("circle-join-request") + `,"fromDeviceId":"` + idC + `","toDeviceId":"` + idB + `","linkId":"` + idA + `","proof":"` + sampleCircleTag + `"}`},
		{"circle-sas-start", &CircleSASStart{ToDeviceID: idB, SessionID: idA, Commit: sampleCircleTag},
			head("circle-sas-start") + `,"toDeviceId":"` + idB + `","sessionId":"` + idA + `","commit":"` + sampleCircleTag + `"}`},
		{"circle-sas-accept", &CircleSASAccept{ToDeviceID: idB, SessionID: idA, Nonce: sampleCircleTag},
			head("circle-sas-accept") + `,"toDeviceId":"` + idB + `","sessionId":"` + idA + `","nonce":"` + sampleCircleTag + `"}`},
		{"circle-sas-reveal", &CircleSASReveal{ToDeviceID: idB, SessionID: idA, Nonce: sampleCircleTag},
			head("circle-sas-reveal") + `,"toDeviceId":"` + idB + `","sessionId":"` + idA + `","nonce":"` + sampleCircleTag + `"}`},
		{"circle-sas-abort", &CircleSASAbort{ToDeviceID: idB, SessionID: idA, Reason: CircleSASAbortDeclined},
			head("circle-sas-abort") + `,"toDeviceId":"` + idB + `","sessionId":"` + idA + `","reason":"declined"}`},
		{"circle-box-put-join", &CircleBoxPut{BoxID: idA, Kind: CircleBoxKindJoin, ContextRef: idC, ToDeviceIDs: []string{idB}, Box: json.RawMessage(sampleBox)},
			head("circle-box-put") + `,"boxId":"` + idA + `","kind":"join","contextRef":"` + idC + `","toDeviceIds":["` + idB + `"],"box":` + sampleBox + `}`},
		{"circle-box-put-secret", &CircleBoxPut{BoxID: idA, Kind: CircleBoxKindSecret, ContextRef: "2", Epoch: uint32p(2), ToDeviceIDs: []string{idB, idC}, Box: json.RawMessage(sampleBox)},
			head("circle-box-put") + `,"boxId":"` + idA + `","kind":"secret","contextRef":"2","epoch":2,"toDeviceIds":["` + idB + `","` + idC + `"],"box":` + sampleBox + `}`},
		{"circle-box-arrived", &CircleBoxArrived{Count: 3},
			head("circle-box-arrived") + `,"count":3}`},
		{"circle-box-list", &CircleBoxList{Since: int64p(0)},
			head("circle-box-list") + `,"since":0}`},
		{"circle-box-queue-empty", &CircleBoxQueue{},
			head("circle-box-queue") + `,"records":[],"more":false}`},
		{"circle-box-queue-populated", &CircleBoxQueue{More: true, Records: []CircleBoxRecord{
			{BoxID: idA, Kind: CircleBoxKindJoin, ContextRef: idC, StoredAt: at, SourceDeviceID: idB, Box: json.RawMessage(sampleBox)},
			{BoxID: idB, Kind: CircleBoxKindSecret, ContextRef: "2", Epoch: uint32p(2), StoredAt: at, SourceDeviceID: idC, Box: json.RawMessage(sampleBox)},
		}},
			head("circle-box-queue") + `,"records":[{"boxId":"` + idA + `","kind":"join","contextRef":"` + idC + `","storedAt":"` + at + `","sourceDeviceId":"` + idB + `","box":` + sampleBox + `},{"boxId":"` + idB + `","kind":"secret","contextRef":"2","epoch":2,"storedAt":"` + at + `","sourceDeviceId":"` + idC + `","box":` + sampleBox + `}],"more":true}`},
		{"circle-box-ack", &CircleBoxAck{BoxID: idA},
			head("circle-box-ack") + `,"boxId":"` + idA + `"}`},
		{"circle-ok-empty", &CircleOK{},
			head("circle-ok") + `}`},
		{"circle-ok-box", &CircleOK{BoxID: idA},
			head("circle-ok") + `,"boxId":"` + idA + `"}`},
		{"circle-ok-stored", &CircleOK{BoxID: idA, StoredAt: at},
			head("circle-ok") + `,"boxId":"` + idA + `","storedAt":"` + at + `"}`},
	}
}

func TestCircleFramesRoundTrip(t *testing.T) {
	for _, s := range circleSamples() {
		body, err := Encode(s.e)
		if err != nil {
			t.Fatalf("%s encode: %v", s.name, err)
		}
		if string(body) != s.json {
			t.Errorf("%s:\n got  %s\n want %s", s.name, body, s.json)
		}
		if _, err := Decode(body); err != nil {
			t.Errorf("%s decode: %v", s.name, err)
		}
	}
	// Default nil Circle on CircleRecordPut encodes as explicit null.
	b, err := Encode(&CircleRecordPut{})
	if err != nil {
		t.Fatal(err)
	}
	if !strings.Contains(string(b), `"circle":null`) {
		t.Fatalf("expected explicit null circle, got %s", b)
	}
	// Missing circle member is rejected on Decode.
	if _, err := Decode([]byte(`{"schemaVersion":2,"type":"circle-record-put"}`)); err == nil {
		t.Error("circle-record-put without circle member was accepted")
	}
	if len(AllReasons) != 25 {
		t.Fatalf("expected 25 reasons (zero new 7.10 reasons), got %d", len(AllReasons))
	}
}

func TestCircleRecordValidation(t *testing.T) {
	validWithExtra := `{"v":1,"id":"` + sampleCircleID + `","epoch":4294967295,"tag":"` + sampleCircleTag + `","future":{"x":1}}`
	if err := CheckCircleRecord([]byte(validWithExtra)); err != nil {
		t.Fatalf("valid circle with unknown inner member refused: %v", err)
	}
	// Exact 256-byte boundary accepted; 257 bytes rejected.
	padLen := MaxCircleRecordBytes - len(`{"v":1,"id":"`+sampleCircleID+`","epoch":1,"tag":"`+sampleCircleTag+`","x":""}`)
	exact256 := `{"v":1,"id":"` + sampleCircleID + `","epoch":1,"tag":"` + sampleCircleTag + `","x":"` + strings.Repeat("a", padLen) + `"}`
	if len(exact256) != MaxCircleRecordBytes {
		t.Fatalf("setup bug: len=%d", len(exact256))
	}
	if err := CheckCircleRecord([]byte(exact256)); err != nil {
		t.Fatalf("exact 256-byte circle refused: %v", err)
	}
	over256 := `{"v":1,"id":"` + sampleCircleID + `","epoch":1,"tag":"` + sampleCircleTag + `","x":"` + strings.Repeat("a", padLen+1) + `"}`
	if err := CheckCircleRecord([]byte(over256)); err == nil {
		t.Error("257-byte circle accepted")
	}

	bads := []struct {
		name string
		raw  string
	}{
		{"empty", ""},
		{"null", "null"},
		{"array", "[]"},
		{"bad-v", `{"v":2,"id":"` + sampleCircleID + `","epoch":1,"tag":"` + sampleCircleTag + `"}`},
		{"float-v", `{"v":1.0,"id":"` + sampleCircleID + `","epoch":1,"tag":"` + sampleCircleTag + `"}`},
		{"missing-v", `{"id":"` + sampleCircleID + `","epoch":1,"tag":"` + sampleCircleTag + `"}`},
		{"zero-epoch", `{"v":1,"id":"` + sampleCircleID + `","epoch":0,"tag":"` + sampleCircleTag + `"}`},
		{"leading-zero-epoch", `{"v":1,"id":"` + sampleCircleID + `","epoch":01,"tag":"` + sampleCircleTag + `"}`},
		{"overflow-epoch", `{"v":1,"id":"` + sampleCircleID + `","epoch":4294967296,"tag":"` + sampleCircleTag + `"}`},
		{"neg-epoch", `{"v":1,"id":"` + sampleCircleID + `","epoch":-1,"tag":"` + sampleCircleTag + `"}`},
		{"float-epoch", `{"v":1,"id":"` + sampleCircleID + `","epoch":1.5,"tag":"` + sampleCircleTag + `"}`},
		{"string-epoch", `{"v":1,"id":"` + sampleCircleID + `","epoch":"1","tag":"` + sampleCircleTag + `"}`},
		{"short-id", `{"v":1,"id":"short","epoch":1,"tag":"` + sampleCircleTag + `"}`},
		{"padded-id", `{"v":1,"id":"` + sampleCircleID + `==","epoch":1,"tag":"` + sampleCircleTag + `"}`},
		{"nonzero-pad-id", `{"v":1,"id":"AAAAAAAAAAAAAAAAAAAAAB","epoch":1,"tag":"` + sampleCircleTag + `"}`},
		{"short-tag", `{"v":1,"id":"` + sampleCircleID + `","epoch":1,"tag":"short"}`},
		{"nonzero-pad-tag", `{"v":1,"id":"` + sampleCircleID + `","epoch":1,"tag":"` + sampleCircleTag[:42] + `B"}`},
		{"missing-tag", `{"v":1,"id":"` + sampleCircleID + `","epoch":1}`},
	}
	for _, tc := range bads {
		if err := CheckCircleRecord([]byte(tc.raw)); err == nil {
			t.Errorf("%s: accepted bad circle %s", tc.name, tc.raw)
		}
	}
}

func TestCircleCapabilityAndFeatureCoupling(t *testing.T) {
	// Enroll: circle-v1 without e2e-v1 rejected; with e2e-v1 accepted.
	enNoE2E := &Enroll{Login: "alice", Password: "Passw0rdTest", DeviceID: idA, DeviceName: "PC", Product: "fms-windows", Capabilities: []string{CapabilityCircle}}
	if err := enNoE2E.validate(); err == nil {
		t.Error("Enroll accepted circle-v1 without e2e-v1")
	}
	enOK := &Enroll{Login: "alice", Password: "Passw0rdTest", DeviceID: idA, DeviceName: "PC", Product: "fms-windows",
		Capabilities: []string{E2ECapability, CapabilityCircle}, Circle: json.RawMessage(sampleCircleRec)}
	if err := enOK.validate(); err != nil {
		t.Fatalf("Enroll rejected valid circle-v1 + e2e-v1 + circle: %v", err)
	}
	// Enroll: "circle": null treated as absent.
	enNull := &Enroll{Login: "alice", Password: "Passw0rdTest", DeviceID: idA, DeviceName: "PC", Product: "fms-windows", Circle: json.RawMessage("null")}
	if err := enNull.validate(); err != nil || enNull.Circle != nil {
		t.Fatalf("Enroll null circle: err=%v circle=%s", err, enNull.Circle)
	}
	// Register: circle-v1 without e2e-v1 rejected; with e2e-v1 accepted.
	regNoE2E := &Register{Invitation: idC, Login: "bob", Password: "Passw0rdTest", DeviceID: idB, DeviceName: "PC", Product: "fms-windows", Capabilities: []string{CapabilityCircle}}
	if err := regNoE2E.validate(); err == nil {
		t.Error("Register accepted circle-v1 without e2e-v1")
	}
	regOK := &Register{Invitation: idC, Login: "bob", Password: "Passw0rdTest", DeviceID: idB, DeviceName: "PC", Product: "fms-windows",
		Capabilities: []string{E2ECapability, CapabilityCircle}, Circle: json.RawMessage(sampleCircleRec)}
	if err := regOK.validate(); err != nil {
		t.Fatalf("Register rejected valid circle-v1 + e2e-v1 + circle: %v", err)
	}
	// Welcome & Enrolled: feature circle without sealed rejected; with sealed accepted.
	boxes, bytesLim := 32, int64(4194304)
	wNoSealed := &Welcome{WelcomeBody: WelcomeBody{Features: []string{FeatureCircle}}}
	if err := wNoSealed.validate(); err == nil {
		t.Error("Welcome accepted feature circle without sealed")
	}
	wOK := &Welcome{WelcomeBody: WelcomeBody{Features: []string{FeatureSealed, FeatureCircle}, CircleBoxesPerAccount: &boxes, CircleBytesPerAccount: &bytesLim}}
	if err := wOK.validate(); err != nil {
		t.Fatalf("Welcome rejected valid circle + sealed: %v", err)
	}
	body, err := Encode(wOK)
	if err != nil {
		t.Fatal(err)
	}
	if !strings.Contains(string(body), `"circleBoxesPerAccount":32`) || !strings.Contains(string(body), `"circleBytesPerAccount":4194304`) {
		t.Fatalf("Welcome missing circle limit fields: %s", body)
	}
	eNoSealed := &Enrolled{DeviceToken: sampleCircleTag, WelcomeBody: WelcomeBody{Features: []string{FeatureCircle}}}
	if err := eNoSealed.validate(); err == nil {
		t.Error("Enrolled accepted feature circle without sealed")
	}
	negBoxes := -1
	wNeg := &Welcome{WelcomeBody: WelcomeBody{Features: []string{FeatureSealed, FeatureCircle}, CircleBoxesPerAccount: &negBoxes}}
	if err := wNeg.validate(); err == nil {
		t.Error("Welcome accepted negative circleBoxesPerAccount")
	}
}

func TestPasswordChangeKeepDevicesWire(t *testing.T) {
	// Absent and false omit keepDevices (preserving golden vector bytes).
	for _, tc := range []struct {
		name string
		pc   *PasswordChange
		want string
	}{
		{"absent", &PasswordChange{OldPassword: "OldPassw0rd1", NewPassword: "NewPassw0rd1"},
			`{"schemaVersion":2,"type":"password-change","oldPassword":"OldPassw0rd1","newPassword":"NewPassw0rd1"}`},
		{"false", &PasswordChange{OldPassword: "OldPassw0rd1", NewPassword: "NewPassw0rd1", KeepDevices: false},
			`{"schemaVersion":2,"type":"password-change","oldPassword":"OldPassw0rd1","newPassword":"NewPassw0rd1"}`},
		{"true", &PasswordChange{OldPassword: "OldPassw0rd1", NewPassword: "NewPassw0rd1", KeepDevices: true},
			`{"schemaVersion":2,"type":"password-change","oldPassword":"OldPassw0rd1","newPassword":"NewPassw0rd1","keepDevices":true}`},
	} {
		b, err := Encode(tc.pc)
		if err != nil {
			t.Fatalf("%s encode: %v", tc.name, err)
		}
		if string(b) != tc.want {
			t.Errorf("%s:\n got  %s\n want %s", tc.name, b, tc.want)
		}
		back, err := Decode(b)
		if err != nil {
			t.Fatalf("%s decode: %v", tc.name, err)
		}
		if back.(*PasswordChange).KeepDevices != tc.pc.KeepDevices {
			t.Errorf("%s round trip keepDevices=%v", tc.name, back.(*PasswordChange).KeepDevices)
		}
	}
}

func TestCircleBoxAndRelayValidationBounds(t *testing.T) {
	bad16 := "AAAAAAAAAAAAAAAAAAAAAB" // non-zero pad bit
	bad32 := sampleCircleTag[:42] + "B"
	if err := (&CircleJoinRequest{ToDeviceID: idB, LinkID: bad16, Proof: sampleCircleTag}).validate(); err == nil {
		t.Error("CircleJoinRequest accepted bad linkId")
	}
	if err := (&CircleJoinRequest{ToDeviceID: idB, LinkID: idA, Proof: bad32}).validate(); err == nil {
		t.Error("CircleJoinRequest accepted bad proof")
	}
	if err := (&CircleSASStart{ToDeviceID: idB, SessionID: bad16, Commit: sampleCircleTag}).validate(); err == nil {
		t.Error("CircleSASStart accepted bad sessionId")
	}
	if err := (&CircleSASStart{ToDeviceID: idB, SessionID: idA, Commit: bad32}).validate(); err == nil {
		t.Error("CircleSASStart accepted bad commit")
	}
	if err := (&CircleSASAccept{ToDeviceID: idB, SessionID: idA, Nonce: bad32}).validate(); err == nil {
		t.Error("CircleSASAccept accepted bad nonce")
	}
	if err := (&CircleSASReveal{ToDeviceID: idB, SessionID: idA, Nonce: bad32}).validate(); err == nil {
		t.Error("CircleSASReveal accepted bad nonce")
	}
	if err := (&CircleSASAbort{ToDeviceID: idB, SessionID: idA, Reason: "other"}).validate(); err == nil {
		t.Error("CircleSASAbort accepted unknown reason")
	}
	// Join box: 2 recipients rejected, epoch rejected, non-id contextRef rejected.
	if err := (&CircleBoxPut{BoxID: idA, Kind: CircleBoxKindJoin, ContextRef: idC, ToDeviceIDs: []string{idB, idC}, Box: json.RawMessage(sampleBox)}).validate(); err == nil {
		t.Error("join box accepted 2 recipients")
	}
	if err := (&CircleBoxPut{BoxID: idA, Kind: CircleBoxKindJoin, ContextRef: idC, Epoch: uint32p(1), ToDeviceIDs: []string{idB}, Box: json.RawMessage(sampleBox)}).validate(); err == nil {
		t.Error("join box accepted epoch")
	}
	// Secret box: leading zero, mismatch epoch, 0 recipients, 41 recipients, duplicate recipient rejected.
	if err := (&CircleBoxPut{BoxID: idA, Kind: CircleBoxKindSecret, ContextRef: "02", Epoch: uint32p(2), ToDeviceIDs: []string{idB}, Box: json.RawMessage(sampleBox)}).validate(); err == nil {
		t.Error("secret box accepted leading zero contextRef")
	}
	if err := (&CircleBoxPut{BoxID: idA, Kind: CircleBoxKindSecret, ContextRef: "3", Epoch: uint32p(2), ToDeviceIDs: []string{idB}, Box: json.RawMessage(sampleBox)}).validate(); err == nil {
		t.Error("secret box accepted mismatched epoch/contextRef")
	}
	if err := (&CircleBoxPut{BoxID: idA, Kind: CircleBoxKindSecret, ContextRef: "2", Epoch: uint32p(2), ToDeviceIDs: []string{idB, idB}, Box: json.RawMessage(sampleBox)}).validate(); err == nil {
		t.Error("secret box accepted duplicate recipient")
	}
	rec40 := make([]string, MaxCircleSecretRecipients)
	for i := range rec40 {
		var raw [16]byte
		raw[0] = byte(i + 1)
		rec40[i] = idEncoding.EncodeToString(raw[:])
	}
	if err := (&CircleBoxPut{BoxID: idA, Kind: CircleBoxKindSecret, ContextRef: "2", Epoch: uint32p(2), ToDeviceIDs: rec40, Box: json.RawMessage(sampleBox)}).validate(); err != nil {
		t.Fatalf("secret box rejected 40 unique recipients: %v", err)
	}
	rec41 := append(append([]string(nil), rec40...), idA)
	if err := (&CircleBoxPut{BoxID: idA, Kind: CircleBoxKindSecret, ContextRef: "2", Epoch: uint32p(2), ToDeviceIDs: rec41, Box: json.RawMessage(sampleBox)}).validate(); err == nil {
		t.Error("secret box accepted 41 recipients")
	}
	// Wire box size ceiling check.
	bigBox := json.RawMessage(`{"ct":"` + strings.Repeat("a", MaxCircleBoxBytes) + `"}`)
	if err := CheckCircleBoxSize(bigBox); err == nil {
		t.Error("CheckCircleBoxSize accepted box > 98304 bytes")
	}
	// Single-record circle-box-queue frame gate at MaxCircleBoxBytes.
	pad := MaxCircleBoxBytes - len(`{"ct":""}`)
	maxBox := json.RawMessage(`{"ct":"` + strings.Repeat("a", pad) + `"}`)
	if !CircleBoxQueueFitsFrame(CircleBoxRecord{BoxID: idA, Kind: CircleBoxKindSecret, ContextRef: "4294967295", Epoch: uint32p(4294967295), StoredAt: "2026-12-26T12:00:00Z", SourceDeviceID: idB, Box: maxBox}) {
		t.Error("max 98304-byte secret box did not fit MaxFrameAuth in single-record circle-box-queue")
	}
}
