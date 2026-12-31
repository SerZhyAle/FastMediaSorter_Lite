package wire

import (
	"bytes"
	"encoding/hex"
	"encoding/json"
	"errors"
	"flag"
	"fmt"
	"io"
	"os"
	"path/filepath"
	"reflect"
	"strings"
	"testing"
)

var update = flag.Bool("update-golden", false, "rewrite testdata/vectors.json from the encoder")

const (
	idA = "AAAAAAAAAAAAAAAAAAAAAA"
	idB = "BBBBBBBBBBBBBBBBBBBBBA"
	idC = "CCCCCCCCCCCCCCCCCCCCCA"
	tok = "dGhpcy1pcy1hLTMyLWJ5dGUtdG9rZW4tZm9yLXRlc3Q" // 43 characters
)

func intp(n int) *int { return &n }

func strp(s string) *string { return &s }

// sampleSettings is the payload of the settings standard vectors 01 and 04 (DEVICE-EXCHANGE 1.12 item EO).
const sampleSettings = `{"version":1,"groups":{"appearance":{"theme":"dark","density":"compact"},"general":{"confirmDelete":true}}}`

const (
	sampleResource  = `{"resourceId":"` + idB + `","deviceId":"` + idA + `","kind":"sftp-share","name":"Photos","access":{"descriptor":"FMSSFTP2.secret","root":"/"},"future":{"a":{"b":{"c":1}}}}`
	sampleBroadcast = `{"broadcastId":"` + idC + `","deviceId":"` + idA + `","mode":"AUDIO_ONLY","title":"Mic","descriptor":{"endpoints":[]}}`
	sampleDevice    = `{"deviceId":"` + idA + `","deviceName":"Phone","product":"fms-android","presence":"online"}`
	// a box is opaque to the server (27 item DH); this one only has the shape of one
	sampleBox = `{"v":1,"from":"` + idA + `","fromKey":"BMHBNOi24fTvs6FVK82lwF9b1Kmd1yjW_czRpmXYba0FIgE5tdQz6-ECIg4o1ZsDxuymoQC3aCvBDvmY6UO4iZw","n":"AAAAAAAAAAAAAAAA","ct":"AAAA","keys":[{"to":"` + idB + `","enc":"AAAA","wk":"AAAA"}]}`
	// an element of a member account's `grants`: no secret, and the guest's devices (27 item DJ)
	sampleGrantEntry = `{"grantId":"` + idA + `","guest":"bob","resourceId":"` + idB + `","devices":[{"deviceId":"` + idC + `","deviceName":"Tablet","e2eKey":{"v":1,"kem":"BMHBNOi24fTvs6FVK82lwF9b1Kmd1yjW_czRpmXYba0FIgE5tdQz6-ECIg4o1ZsDxuymoQC3aCvBDvmY6UO4iZw"}}]}`
	// 64 lower-case hex characters: the form of a clipboard value's `sha256` (22 item BU).
	sampleSHA = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef"
)

// samples is one envelope of every type the wire defines, with members that exercise the codec.
func samples() []struct {
	name string
	e    Envelope
} {
	body := WelcomeBody{Account: "alice", AccountKind: "member", PublicEndpoint: "203.0.113.5:22022", KeepaliveSeconds: 30,
		Features: []string{"directory", "tunnel", "pairing"}, ServerVersion: "26.10.7.1200"}
	return []struct {
		name string
		e    Envelope
	}{
		{"enroll-password", &Enroll{Login: "alice", Password: "Passw0rdTest", DeviceID: idA, DeviceName: "Phone",
			Product: "fms-android", ProductVersion: "1.2", Platform: "android", Roles: []string{"resource-producer", "receiver"},
			Receiver: json.RawMessage(`{"modes":["AUDIO_ONLY"],"transports":["HTTP_ADTS"]}`), KeepaliveSeconds: 45}},
		{"enroll-code", &Enroll{Login: "alice", PairingCode: "ABCD2345", DeviceID: idA, DeviceName: "Watch", Product: "fms-wear"}},
		{"enrolled", &Enrolled{DeviceToken: tok, WelcomeBody: body}},
		{"hello", &Hello{DeviceID: idA, DeviceToken: tok, ProductVersion: "1.2", KeepaliveSeconds: 30}},
		{"welcome", &Welcome{WelcomeBody: body}},
		{"refused", Refuse(ReasonBadCredentials)},
		{"keepalive", &Keepalive{}},
		{"bye", &Bye{}},
		{"bye-time-limit", &Bye{OfflineReason: OfflineReasonTimeLimit}},
		{"list", &List{}},
		{"directory", &Directory{Revision: 7, Devices: []json.RawMessage{json.RawMessage(sampleDevice)},
			Resources: []json.RawMessage{json.RawMessage(sampleResource)}, Broadcasts: []json.RawMessage{json.RawMessage(sampleBroadcast)}}},
		{"subscribe", &Subscribe{}},
		{"changed", &Changed{Revision: 8, Upserts: Upserts{Resources: []json.RawMessage{json.RawMessage(sampleResource)}},
			Removals: Removals{BroadcastIDs: []string{idC}}}},
		{"publish", &Publish{Resource: json.RawMessage(sampleResource)}},
		{"published", &Published{ResourceID: idB, PublicPort: intp(40007)}},
		{"unpublish", &Unpublish{ResourceID: idB}},
		{"broadcast-start", &BroadcastStart{Broadcast: json.RawMessage(sampleBroadcast), MaxListeners: intp(4)}},
		{"broadcast-started", &BroadcastStarted{BroadcastID: idC}},
		{"broadcast-update", &BroadcastUpdate{Broadcast: json.RawMessage(sampleBroadcast), MaxListeners: intp(0)}},
		{"broadcast-end", &BroadcastEnd{BroadcastID: idC}},
		{"broadcast-keyframe-hint", &BroadcastKeyframeHint{BroadcastID: idC}},
		{"pairing-request", &PairingRequest{}},
		{"pairing-code", &PairingCode{Code: "ABCD2345", ExpiresAt: "2026-10-07T12:10:00Z"}},
		{"revoke", &Revoke{DeviceID: idB}},
		{"grant-resource-sealed", &Grant{GrantID: idA, Guest: "bob", ResourceID: idB, Sealed: json.RawMessage(sampleBox)}},
		{"grant-broadcast-credentials", &Grant{GrantID: idC, Guest: "bob", BroadcastID: idB, Credentials: json.RawMessage(`{"user":"u1","password":"p1"}`)}},
		{"granted", &Granted{GrantID: idA}},
		{"ungrant", &Ungrant{GrantID: idA}},
		{"directory-grants", &Directory{Revision: 9, Devices: []json.RawMessage{json.RawMessage(sampleDevice)},
			Grants: []json.RawMessage{json.RawMessage(sampleGrantEntry)}}},
		{"changed-grants", &Changed{Revision: 10, Upserts: Upserts{Grants: []json.RawMessage{json.RawMessage(sampleGrantEntry)}},
			Removals: Removals{GrantIDs: []string{idC}}}},
		{"connect-resource", &Connect{ResourceID: idB}},
		{"connect-share", &Connect{ShareID: idB}},
		{"connect-broadcast", &Connect{BroadcastID: idC, Scheme: "rtsp"}},
		{"connected", &Connected{}},
		{"open", &Open{TunnelID: idC, ResourceID: idB}},
		{"attach", &Attach{TunnelID: idC}},
		{"upload", &Upload{BroadcastID: idC, ContentType: "audio/aac"}},
		{"upload-accepted", &UploadAccepted{}},
		{"cast", &Cast{BroadcastID: idC, ReceiverDeviceID: idB}},
		{"cast-offer", &CastOffer{Broadcast: json.RawMessage(sampleBroadcast), FromDeviceID: idA}},
		{"cast-answer", &CastAnswer{BroadcastID: idC, Accepted: false, Reason: CastDeclined}},
		{"cast-result", &CastResult{BroadcastID: idC, ReceiverDeviceID: idB, Accepted: false, Reason: CastUnavailable}},
		{"cast-stop", &CastStop{BroadcastID: idC, ReceiverDeviceID: idB}},
		{"clipboard-put-text", &ClipboardPut{Kind: "text", Size: 11}},
		{"clipboard-put-image", &ClipboardPut{Kind: "image", Size: 4096, MimeType: "image/png", Name: "screenshot"}},
		{"clipboard-put-file", &ClipboardPut{Kind: "file", Size: 123456, MimeType: "application/pdf", Name: "notes.txt"}},
		{"clipboard-ready", &ClipboardReady{}},
		{"clipboard-stored", &ClipboardStored{ClipID: idB, SHA256: sampleSHA, StoredAt: "2026-10-07T12:00:00Z"}},
		{"clipboard-info", &ClipboardInfo{}},
		{"clipboard-state", &ClipboardState{Value: &ClipboardValueBody{ClipID: idB, Size: 123456, SHA256: sampleSHA,
			StoredAt: "2026-10-07T12:00:00Z", SourceDeviceID: idA, SourceDeviceName: "Phone",
			Kind: "file", MimeType: "application/pdf", Name: "notes.txt"}}},
		{"clipboard-get", &ClipboardGet{ClipID: idB}},
		{"clipboard-get-unnamed", &ClipboardGet{}},
		{"clipboard-value", &ClipboardValue{ClipboardValueBody: ClipboardValueBody{ClipID: idB, Size: 11, SHA256: sampleSHA,
			StoredAt: "2026-10-07T12:00:00Z", SourceDeviceID: idA, SourceDeviceName: "Phone", Kind: "text"}}},
		{"clipboard-empty", &ClipboardEmpty{}},
		{"register", &Register{InvitationCode: idC, Login: "bob", Password: "Passw0rdTest", DeviceID: idB, DeviceName: "Phone", Product: "fms-android"}},
		{"password-change", &PasswordChange{OldPassword: "OldPassw0rd1", NewPassword: "NewPassw0rd1"}},
		{"password-changed", &PasswordChanged{DeviceToken: tok}},
		{"account-delete", &AccountDelete{Password: "Passw0rdTest"}},
		{"account-deleted", &AccountDeleted{}},
		{"admin-auth", &AdminAuth{Password: "AdminPassw0rd1"}},
		{"admin-auth-ok", &AdminAuthOK{Token: tok, ExpiresSeconds: 900}},
		{"admin-request", &AdminRequest{ID: 1, Token: tok, Op: "status"}},
		{"admin-reply", &AdminReply{ID: 1, OK: true, Data: json.RawMessage(`{}`)}},
		{"settings_save_standard", &SettingsSaveStandard{AppID: "fms_win", FormatVersion: intp(1), SettingsPayload: strp(sampleSettings), Timestamp: "2026-11-10T02:00:00Z"}},
		{"settings_saved", &SettingsSaved{AppID: "fms_win", Version: 1, UpdatedAt: "2026-11-10T02:00:00Z"}},
		{"settings_get_standard", &SettingsGetStandard{AppID: "fms_win"}},
		{"settings_standard_payload", &SettingsStandardPayload{AppID: "fms_win", FormatVersion: 1, SettingsPayload: sampleSettings, UpdatedAt: "2026-11-10T02:00:00Z"}},
		{"notes_list", &NotesList{Since: int64p(7)}},
		{"notes_changes", &NotesChanges{NotesRevision: 9, NotesHorizon: 3, More: true, Full: true, Records: []NoteRecord{
			{NoteID: sampleNoteID, Revision: 8, StoredAt: "2026-11-14T10:00:00Z", SourceDeviceID: idA, Sealed: json.RawMessage(sampleBox)},
			{NoteID: sampleNoteID2, Revision: 9, StoredAt: "2026-11-14T10:05:00Z", SourceDeviceID: idB, Deleted: true}}}},
		{"notes_changes-empty", &NotesChanges{NotesRevision: 9}},
		{"notes_put", &NotesPut{NoteID: sampleNoteID, BaseRevision: int64p(0), Sealed: json.RawMessage(sampleBox)}},
		{"notes_put-delete", &NotesPut{NoteID: sampleNoteID, BaseRevision: int64p(8), Deleted: true}},
		{"notes_stored", &NotesStored{NoteID: sampleNoteID, Revision: 10, StoredAt: "2026-11-14T10:10:00Z"}},
		{"notes_changed", &NotesChanged{NotesRevision: 10}},
		{"refused-note-conflict", noteConflict(NoteRecord{NoteID: sampleNoteID, Revision: 9, StoredAt: "2026-11-14T10:05:00Z",
			SourceDeviceID: idB, Sealed: json.RawMessage(sampleBox)})},
		{"schedule-request", &ScheduleRequest{ToDeviceID: idB, RequestID: "req-1", Box: json.RawMessage(sampleBox)}},
		{"schedule-result", &ScheduleResult{FromDeviceID: idA, RequestID: "req-1", Box: json.RawMessage(sampleBox)}},
		{"schedule-result-reason", &ScheduleResult{FromDeviceID: idA, RequestID: "req-1", Reason: ScheduleReasonUnavailable}},
		{"command-request", &CommandRequest{ToDeviceID: idB, RequestID: "req-1", Box: json.RawMessage(sampleBox)}},
		{"command-result", &CommandResult{FromDeviceID: idA, RequestID: "req-1", Box: json.RawMessage(sampleBox)}},
		{"command-result-reason", &CommandResult{FromDeviceID: idA, RequestID: "req-1", Reason: CommandReasonUnavailable}},
	}
}

type vector struct {
	Name string `json:"name"`
	JSON string `json:"json"`
	Hex  string `json:"hex"` // the whole frame: 4-byte big-endian length, then the JSON body
}

func TestEverySampleCoversATypeAndEveryTypeHasASample(t *testing.T) {
	seen := map[string]bool{}
	for _, s := range samples() {
		seen[s.e.TypeName()] = true
	}
	// the ticket channel (1.21) keeps its samples in tickets_test.go, outside the golden file: its transcripts
	// are generated at the release under proposed-vectors/, never written by hand.
	for _, s := range ticketSamples() {
		seen[s.e.TypeName()] = true
	}
	for _, s := range fileSamples() {
		seen[s.e.TypeName()] = true
	}
	for _, s := range sessionReplacedSamples() {
		seen[s.e.TypeName()] = true
	}
	for _, s := range marksSamples() {
		seen[s.e.TypeName()] = true
	}
	for _, s := range circleSamples() {
		seen[s.e.TypeName()] = true
	}
	for _, s := range broadcastListenersSamples() {
		seen[s.e.TypeName()] = true
	}
	for _, typ := range Types() {
		if !seen[typ] {
			t.Errorf("no sample for type %q", typ)
		}
		if New(typ) == nil {
			t.Errorf("type %q has no constructor", typ)
		}
	}
	if len(Types()) != len(registry) {
		t.Errorf("Types() lists %d, the registry holds %d", len(Types()), len(registry))
	}
}

func TestGoldenFrames(t *testing.T) {
	path := filepath.Join("testdata", "vectors.json")
	if *update {
		var out []vector
		for _, s := range samples() {
			body, err := Encode(s.e)
			if err != nil {
				t.Fatalf("%s: %v", s.name, err)
			}
			frame, err := Frame(s.e)
			if err != nil {
				t.Fatal(err)
			}
			out = append(out, vector{s.name, string(body), hex.EncodeToString(frame)})
		}
		b, _ := json.MarshalIndent(out, "", "  ")
		if err := os.MkdirAll("testdata", 0o755); err != nil {
			t.Fatal(err)
		}
		if err := os.WriteFile(path, append(b, '\n'), 0o644); err != nil {
			t.Fatal(err)
		}
	}
	raw, err := os.ReadFile(path)
	if err != nil {
		t.Fatalf("golden frames missing (run with -update-golden): %v", err)
	}
	var vs []vector
	if err := json.Unmarshal(raw, &vs); err != nil {
		t.Fatal(err)
	}
	if len(vs) != len(samples()) {
		t.Fatalf("golden file has %d frames, the sample set %d", len(vs), len(samples()))
	}
	for i, s := range samples() {
		v := vs[i]
		if v.Name != s.name {
			t.Fatalf("frame %d is %q, expected %q", i, v.Name, s.name)
		}
		frame, err := Frame(s.e)
		if err != nil {
			t.Fatal(err)
		}
		if got := hex.EncodeToString(frame); got != v.Hex {
			t.Errorf("%s: frame bytes changed\n got  %s\n want %s", s.name, got, v.Hex)
		}
		fb, _ := hex.DecodeString(v.Hex)
		if len(fb) < 5 || int(fb[0])<<24|int(fb[1])<<16|int(fb[2])<<8|int(fb[3]) != len(fb)-4 || fb[0] != 0x00 {
			t.Errorf("%s: length prefix does not match the body, or the frame does not start with 0x00", s.name)
		}
		// the recorded bytes decode back to the same typed envelope
		back, err := NewFrameReader(bytes.NewReader(fb), MaxFrameAuth).Read()
		if err != nil {
			t.Fatalf("%s: %v", s.name, err)
		}
		want := s.e
		*want.head() = Head{SchemaVersion, want.TypeName()}
		if !reflect.DeepEqual(normalizeForCompare(back), normalizeForCompare(want)) {
			t.Errorf("%s: round trip changed the envelope:\n got  %+v\n want %+v", s.name, back, want)
		}
		// and encoding what was decoded gives the same bytes: the codec is a fixed point
		again, err := Frame(back)
		if err != nil || !bytes.Equal(again, fb) {
			t.Errorf("%s: re-encoding the decoded envelope changed the bytes (%v)", s.name, err)
		}
	}
}

// normalizeForCompare turns the nil slices an encoder fills with empty ones into one form.
func normalizeForCompare(e Envelope) Envelope {
	b, _ := Encode(e)
	out, _ := Decode(b)
	return out
}

func TestMemberOrderIsTheTableOrderAndSchemaVersionAndTypeComeFirst(t *testing.T) {
	for _, s := range samples() {
		body, err := Encode(s.e)
		if err != nil {
			t.Fatal(err)
		}
		if !strings.HasPrefix(string(body), `{"schemaVersion":2,"type":"`+s.e.TypeName()+`"`) {
			t.Errorf("%s: schemaVersion and type are not first: %s", s.name, body)
		}
	}
	e := &Enroll{Login: "a", Password: "p", DeviceID: idA, DeviceName: "n", Product: "x", Platform: "pl", ProductVersion: "v"}
	body, _ := Encode(e)
	order := []string{`"login"`, `"password"`, `"deviceId"`, `"deviceName"`, `"product"`, `"productVersion"`, `"platform"`}
	last := -1
	for _, k := range order {
		i := strings.Index(string(body), k)
		if i < last {
			t.Fatalf("members out of table order at %s: %s", k, body)
		}
		last = i
	}
}

func TestEncodeFixesTheHeadWhateverTheCallerWrote(t *testing.T) {
	e := &Keepalive{Head: Head{SchemaVersion: 9, Type: "bogus"}}
	body, err := Encode(e)
	if err != nil || string(body) != `{"schemaVersion":2,"type":"keepalive"}` {
		t.Fatalf("%s %v", body, err)
	}
	if _, err := Encode(nil); !errors.Is(err, ErrBadMessage) {
		t.Fatalf("nil: %v", err)
	}
	var nilKeep *Keepalive
	if _, err := Encode(nilKeep); !errors.Is(err, ErrBadMessage) {
		t.Fatalf("typed nil: %v", err)
	}
	if _, err := Encode(&Unknown{}); !errors.Is(err, ErrBadMessage) {
		t.Fatalf("unknown: %v", err)
	}
}

func TestDecodeIgnoresUnknownMembersAndTypes(t *testing.T) {
	e, err := Decode([]byte(`{"schemaVersion":2,"type":"connect","shareId":"x","future":{"a":1},"another":[1,2]}`))
	c, ok := e.(*Connect)
	if err != nil || !ok || c.ShareID != "x" {
		t.Fatalf("unknown members must be ignored: %v %+v", err, e)
	}
	e, err = Decode([]byte(`{"schemaVersion":2,"type":"hologram","x":1}`))
	if err != nil {
		t.Fatalf("an unknown type is not an error: %v", err)
	}
	if Known(e) {
		t.Fatal("an unknown type must report Known() == false")
	}
	if u := e.(*Unknown); u.Type != "hologram" || !bytes.Contains(u.Raw, []byte(`"x":1`)) {
		t.Fatalf("unknown envelope: %+v", u)
	}
}

func TestDecodeRefusals(t *testing.T) {
	cases := []struct {
		name string
		in   string
		want error
	}{
		{"absent schemaVersion", `{"type":"keepalive"}`, ErrSchema},
		{"future schemaVersion", `{"schemaVersion":3,"type":"keepalive"}`, ErrSchema},
		{"zero schemaVersion", `{"schemaVersion":0,"type":"keepalive"}`, ErrSchema},
		{"the legacy wire", `{"schemaVersion":1,"type":"register","shareId":"x"}`, ErrVersionRefused},
		{"the legacy wire, any type", `{"schemaVersion":1,"type":"keepalive"}`, ErrVersionRefused},
		{"no type", `{"schemaVersion":2}`, ErrNoType},
		{"not json", `nope`, ErrMalformed},
		{"an array", `[1]`, ErrMalformed},
		{"wrong member type", `{"schemaVersion":2,"type":"published","resourceId":"x","publicPort":"x"}`, ErrMalformed},
		{"enroll without a login", `{"schemaVersion":2,"type":"enroll","password":"p","deviceId":"` + idA + `","deviceName":"n","product":"x"}`, ErrMalformed},
		{"enroll without a secret", `{"schemaVersion":2,"type":"enroll","login":"a","deviceId":"` + idA + `","deviceName":"n","product":"x"}`, ErrMalformed},
		{"enroll with both secrets", `{"schemaVersion":2,"type":"enroll","login":"a","password":"p","pairingCode":"c","deviceId":"` + idA + `","deviceName":"n","product":"x"}`, ErrMalformed},
		{"enroll with a bad device id", `{"schemaVersion":2,"type":"enroll","login":"a","password":"p","deviceId":"short","deviceName":"n","product":"x"}`, ErrMalformed},
		{"enroll with a control character", `{"schemaVersion":2,"type":"enroll","login":"a","password":"p","deviceId":"` + idA + `","deviceName":"n\u0001","product":"x"}`, ErrMalformed},
		{"enroll with a C1 control character", `{"schemaVersion":2,"type":"enroll","login":"a","password":"p","deviceId":"` + idA + `","deviceName":"n\u0085","product":"x"}`, ErrMalformed},
		{"enroll with a long device name", `{"schemaVersion":2,"type":"enroll","login":"a","password":"p","deviceId":"` + idA + `","deviceName":"` + strings.Repeat("n", 65) + `","product":"x"}`, ErrMalformed},
		{"enroll with an oversize receiver list", `{"schemaVersion":2,"type":"enroll","login":"a","password":"p","deviceId":"` + idA + `","deviceName":"n","product":"x","receiver":{"modes":["1","2","3","4","5","6","7","8","9"]}}`, ErrMalformed},
		{"hello without a token", `{"schemaVersion":2,"type":"hello","deviceId":"` + idA + `"}`, ErrMalformed},
		{"publish without a resource", `{"schemaVersion":2,"type":"publish"}`, ErrMalformed},
		{"publish with a resource that is not an object", `{"schemaVersion":2,"type":"publish","resource":"x"}`, ErrMalformed},
		{"connect with no id", `{"schemaVersion":2,"type":"connect"}`, ErrMalformed},
		{"connect with two ids", `{"schemaVersion":2,"type":"connect","resourceId":"a","shareId":"b"}`, ErrMalformed},
		{"connect by broadcast without a scheme", `{"schemaVersion":2,"type":"connect","broadcastId":"a"}`, ErrMalformed},
		{"connect by broadcast with another scheme", `{"schemaVersion":2,"type":"connect","broadcastId":"a","scheme":"ftp"}`, ErrMalformed},
		{"connect by resource with a scheme", `{"schemaVersion":2,"type":"connect","resourceId":"a","scheme":"http"}`, ErrMalformed},
		{"attach without a tunnel", `{"schemaVersion":2,"type":"attach"}`, ErrMalformed},
		{"upload without a content type", `{"schemaVersion":2,"type":"upload","broadcastId":"a"}`, ErrMalformed},
	}
	for _, c := range cases {
		if _, err := Decode([]byte(c.in)); !errors.Is(err, c.want) {
			t.Errorf("%s: got %v, want %v", c.name, err, c.want)
		}
	}
}

func TestAMalformedConnectIdIsStillAConnect(t *testing.T) {
	// A malformed id is answered `unavailable` like an unknown one (164 rule 5); the codec must let it through.
	e, err := Decode([]byte(`{"schemaVersion":2,"type":"connect","resourceId":"not-an-id"}`))
	if err != nil || e.(*Connect).ResourceID != "not-an-id" {
		t.Fatalf("%v %+v", err, e)
	}
}

func TestFrameLimitsFollowTheStreamState(t *testing.T) {
	frameOf := func(n int) []byte {
		// a Keepalive with a unknown member padded to n bytes of body
		pad := n - len(`{"schemaVersion":2,"type":"keepalive","p":""}`)
		body := `{"schemaVersion":2,"type":"keepalive","p":"` + strings.Repeat("a", pad) + `"}`
		if len(body) != n {
			t.Fatalf("test body is %d, want %d", len(body), n)
		}
		out := []byte{byte(n >> 24), byte(n >> 16), byte(n >> 8), byte(n)}
		return append(out, body...)
	}
	read := func(frame []byte, limit int) error {
		_, err := NewFrameReader(bytes.NewReader(frame), limit).Read()
		return err
	}
	// before authentication
	if err := read(frameOf(MaxFrame), MaxFrame); err != nil {
		t.Errorf("a frame of exactly %d bytes before authentication: %v", MaxFrame, err)
	}
	if err := read(frameOf(MaxFrame+1), MaxFrame); !errors.Is(err, ErrFrameSize) {
		t.Errorf("one above the pre-auth limit: %v", err)
	}
	// after authentication
	if err := read(frameOf(MaxFrameAuth), MaxFrameAuth); err != nil {
		t.Errorf("a frame of exactly %d bytes after authentication: %v", MaxFrameAuth, err)
	}
	if err := read(frameOf(MaxFrameAuth+1), MaxFrameAuth); !errors.Is(err, ErrFrameSize) {
		t.Errorf("one above the authenticated limit: %v", err)
	}
	// the limit changes in place, as a stream authenticates
	fr := NewFrameReader(bytes.NewReader(append(frameOf(MaxFrame+1), frameOf(MaxFrame+1)...)), MaxFrame)
	if _, err := fr.Read(); !errors.Is(err, ErrFrameSize) {
		t.Fatalf("first: %v", err)
	}
	// zero length
	if err := read([]byte{0, 0, 0, 0}, MaxFrameAuth); !errors.Is(err, ErrFrameSize) {
		t.Errorf("zero length: %v", err)
	}
	// 0xffffffff must not overflow into an allocation
	if err := read([]byte{0xff, 0xff, 0xff, 0xff}, MaxFrameAuth); !errors.Is(err, ErrFrameSize) {
		t.Errorf("a 4 GiB length: %v", err)
	}
	// truncated body
	if err := read([]byte{0, 0, 0, 10, '{'}, MaxFrameAuth); !errors.Is(err, io.ErrUnexpectedEOF) {
		t.Errorf("truncated body: %v", err)
	}
	// an empty stream is a clean EOF
	if err := read(nil, MaxFrameAuth); !errors.Is(err, io.EOF) {
		t.Errorf("empty stream: %v", err)
	}
}

func TestBroadcastKeyframeHintRoundTripAndValidation(t *testing.T) {
	want := true
	nope := false
	for _, tc := range []struct {
		name string
		in   Envelope
		has  bool
		val  bool
	}{
		{"start-nil", &BroadcastStart{Broadcast: json.RawMessage(sampleBroadcast)}, false, false},
		{"start-true", &BroadcastStart{Broadcast: json.RawMessage(sampleBroadcast), KeyframeHint: &want}, true, true},
		{"update-nil", &BroadcastUpdate{Broadcast: json.RawMessage(sampleBroadcast)}, false, false},
		{"update-false", &BroadcastUpdate{Broadcast: json.RawMessage(sampleBroadcast), KeyframeHint: &nope}, true, false},
	} {
		raw, err := Encode(tc.in)
		if err != nil {
			t.Fatalf("%s encode: %v", tc.name, err)
		}
		if has := bytes.Contains(raw, []byte(`"keyframeHint"`)); has != tc.has {
			t.Fatalf("%s keyframeHint presence = %v, want %v (%s)", tc.name, has, tc.has, raw)
		}
		dec, err := Decode(raw)
		if err != nil {
			t.Fatalf("%s decode: %v", tc.name, err)
		}
		var got *bool
		switch m := dec.(type) {
		case *BroadcastStart:
			got = m.KeyframeHint
		case *BroadcastUpdate:
			got = m.KeyframeHint
		}
		if tc.has && (got == nil || *got != tc.val) {
			t.Fatalf("%s got %v, want %v", tc.name, got, tc.val)
		}
		if !tc.has && got != nil {
			t.Fatalf("%s expected nil KeyframeHint, got %v", tc.name, *got)
		}
	}
	if _, err := Decode([]byte(`{"schemaVersion":2,"type":"broadcast-keyframe-hint"}`)); !errors.Is(err, ErrMalformed) {
		t.Fatalf("missing broadcastId: %v", err)
	}
}

func broadcastListenersSamples() []struct {
	name string
	e    Envelope
} {
	return []struct {
		name string
		e    Envelope
	}{
		{"broadcast-listeners", &BroadcastListeners{BroadcastID: idC, RelayListeners: 2}},
	}
}

// DEVICE-EXCHANGE 1.58 item KA: `listenerCount` is an optional boolean of broadcast-start and broadcast-update,
// and `broadcast-listeners` reports a non-negative integer relayListeners (always serialized, 0 included).
func TestBroadcastListenersRoundTripAndValidation(t *testing.T) {
	yes := true
	no := false
	for _, tc := range []struct {
		name string
		in   Envelope
		has  bool
		val  bool
	}{
		{"start-nil", &BroadcastStart{Broadcast: json.RawMessage(sampleBroadcast)}, false, false},
		{"start-true", &BroadcastStart{Broadcast: json.RawMessage(sampleBroadcast), ListenerCount: &yes}, true, true},
		{"start-false", &BroadcastStart{Broadcast: json.RawMessage(sampleBroadcast), ListenerCount: &no}, true, false},
		{"update-nil", &BroadcastUpdate{Broadcast: json.RawMessage(sampleBroadcast)}, false, false},
		{"update-true", &BroadcastUpdate{Broadcast: json.RawMessage(sampleBroadcast), ListenerCount: &yes}, true, true},
		{"update-false", &BroadcastUpdate{Broadcast: json.RawMessage(sampleBroadcast), ListenerCount: &no}, true, false},
	} {
		raw, err := Encode(tc.in)
		if err != nil {
			t.Fatalf("%s encode: %v", tc.name, err)
		}
		if has := bytes.Contains(raw, []byte(`"listenerCount"`)); has != tc.has {
			t.Fatalf("%s listenerCount presence = %v, want %v (%s)", tc.name, has, tc.has, raw)
		}
		dec, err := Decode(raw)
		if err != nil {
			t.Fatalf("%s decode: %v", tc.name, err)
		}
		var got *bool
		switch m := dec.(type) {
		case *BroadcastStart:
			got = m.ListenerCount
		case *BroadcastUpdate:
			got = m.ListenerCount
		}
		if tc.has && (got == nil || *got != tc.val) {
			t.Fatalf("%s got %v, want %v", tc.name, got, tc.val)
		}
		if !tc.has && got != nil {
			t.Fatalf("%s expected nil ListenerCount, got %v", tc.name, *got)
		}
	}

	for _, n := range []int{0, 2} {
		raw, err := Encode(&BroadcastListeners{BroadcastID: idC, RelayListeners: n})
		if err != nil {
			t.Fatalf("encode relayListeners=%d: %v", n, err)
		}
		want := fmt.Sprintf(`"relayListeners":%d`, n)
		if !bytes.Contains(raw, []byte(want)) {
			t.Fatalf("encoded frame missing %s: %s", want, raw)
		}
		dec, err := Decode(raw)
		if err != nil {
			t.Fatalf("decode relayListeners=%d: %v", n, err)
		}
		m, ok := dec.(*BroadcastListeners)
		if !ok || m.BroadcastID != idC || m.RelayListeners != n {
			t.Fatalf("decoded mismatch: %+v", dec)
		}
	}

	for _, bad := range []string{
		`{"schemaVersion":2,"type":"broadcast-listeners","relayListeners":0}`,
		`{"schemaVersion":2,"type":"broadcast-listeners","broadcastId":"` + idC + `","relayListeners":-1}`,
		`{"schemaVersion":2,"type":"broadcast-start","broadcast":` + sampleBroadcast + `,"listenerCount":"yes"}`,
		`{"schemaVersion":2,"type":"broadcast-update","broadcast":` + sampleBroadcast + `,"listenerCount":1}`,
	} {
		if _, err := Decode([]byte(bad)); !errors.Is(err, ErrMalformed) {
			t.Fatalf("expected ErrMalformed for %s, got %v", bad, err)
		}
	}
}

// DEVICE-EXCHANGE 1.38 item IF: `listenersFull` is an optional boolean of broadcast-start and broadcast-update;
// absent stays absent, an explicit false is kept on the wire, and a value that is no boolean is malformed.
func TestBroadcastListenersFullRoundTripAndValidation(t *testing.T) {
	yes := true
	no := false
	for _, tc := range []struct {
		name string
		in   Envelope
		has  bool
		val  bool
	}{
		{"start-nil", &BroadcastStart{Broadcast: json.RawMessage(sampleBroadcast)}, false, false},
		{"start-true", &BroadcastStart{Broadcast: json.RawMessage(sampleBroadcast), ListenersFull: &yes}, true, true},
		{"update-nil", &BroadcastUpdate{Broadcast: json.RawMessage(sampleBroadcast)}, false, false},
		{"update-false", &BroadcastUpdate{Broadcast: json.RawMessage(sampleBroadcast), ListenersFull: &no}, true, false},
		{"update-true-beside-cap", &BroadcastUpdate{Broadcast: json.RawMessage(sampleBroadcast), MaxListeners: intp(1), ListenersFull: &yes}, true, true},
	} {
		raw, err := Encode(tc.in)
		if err != nil {
			t.Fatalf("%s encode: %v", tc.name, err)
		}
		if has := bytes.Contains(raw, []byte(`"listenersFull"`)); has != tc.has {
			t.Fatalf("%s listenersFull presence = %v, want %v (%s)", tc.name, has, tc.has, raw)
		}
		dec, err := Decode(raw)
		if err != nil {
			t.Fatalf("%s decode: %v", tc.name, err)
		}
		var got *bool
		switch m := dec.(type) {
		case *BroadcastStart:
			got = m.ListenersFull
		case *BroadcastUpdate:
			got = m.ListenersFull
		}
		if tc.has && (got == nil || *got != tc.val) {
			t.Fatalf("%s got %v, want %v", tc.name, got, tc.val)
		}
		if !tc.has && got != nil {
			t.Fatalf("%s expected nil ListenersFull, got %v", tc.name, *got)
		}
	}
	bad := `{"schemaVersion":2,"type":"broadcast-start","broadcast":` + sampleBroadcast + `,"listenersFull":"yes"}`
	if _, err := Decode([]byte(bad)); err == nil {
		t.Fatal("a listenersFull that is no boolean must not decode")
	}
}

func TestWriterHoldsTheLimitInForce(t *testing.T) {
	big := &Directory{Resources: []json.RawMessage{json.RawMessage(`{"x":"` + strings.Repeat("a", MaxFrame) + `"}`)}}
	var sink bytes.Buffer
	fw := NewFrameWriter(&sink, MaxFrame)
	if err := fw.Write(big); !errors.Is(err, ErrFrameSize) {
		t.Fatalf("a body above the pre-auth limit must not be written: %v", err)
	}
	if sink.Len() != 0 {
		t.Fatal("a refused frame wrote bytes")
	}
	fw.SetLimit(MaxFrameAuth)
	if err := fw.Write(big); err != nil || sink.Len() <= MaxFrame {
		t.Fatalf("after authentication the same envelope fits: %v (%d bytes)", err, sink.Len())
	}
	tooBig := &Directory{Resources: []json.RawMessage{json.RawMessage(`{"x":"` + strings.Repeat("a", MaxFrameAuth) + `"}`)}}
	if err := fw.Write(tooBig); !errors.Is(err, ErrFrameSize) {
		t.Fatalf("a body above the authenticated limit: %v", err)
	}
}

func TestReaderLeavesFollowingBytes(t *testing.T) {
	frame, _ := Frame(&Connected{})
	stream := bytes.NewReader(append(frame, []byte("SSH-2.0-test\r\n")...))
	if _, err := NewFrameReader(stream, MaxFrame).Read(); err != nil {
		t.Fatal(err)
	}
	rest, _ := io.ReadAll(stream)
	if string(rest) != "SSH-2.0-test\r\n" {
		t.Fatalf("the reader consumed raw bytes that follow a frame: %q", rest)
	}
}

func TestVersionRefusalCarriesTheServersOwnSchemaVersion(t *testing.T) {
	body, err := Encode(Refuse(ReasonVersionUnsupported))
	if err != nil || string(body) != `{"schemaVersion":2,"type":"refused","reason":"version-unsupported"}` {
		t.Fatalf("%s %v", body, err)
	}
}

func TestReasonsAreTheTwentyFiveOfTheContract(t *testing.T) {
	want := []string{"bad-credentials", "device-revoked", "version-unsupported", "tls-required", "id-collision",
		"capacity", "port-unavailable", "unavailable", "rate-limited", "protection-unsupported",
		"invitation-invalid", "login-taken", "password-policy", "limit-reached", "not-permitted", "signed-out",
		"admin-disabled", "not-found", "invalid-payload", "app-id-mismatch", "version-incompatible",
		"note-conflict", "ended", "no-receiver", "duplicate"}
	if len(AllReasons) != 25 {
		t.Fatalf("%d reasons", len(AllReasons))
	}
	for i, r := range AllReasons {
		if string(r) != want[i] || !r.Valid() {
			t.Errorf("reason %d is %q", i, r)
		}
	}
	if Reason("nope").Valid() {
		t.Error("an unlisted reason is valid")
	}
	defer func() {
		if recover() == nil {
			t.Error("Refuse accepted a reason outside the twenty-five")
		}
	}()
	Refuse(Reason("nope"))
}

func TestIDsAndTokens(t *testing.T) {
	id := NewID()
	if !ValidID(id) {
		t.Fatalf("a fresh id is invalid: %q", id)
	}
	if NewID() == id {
		t.Fatal("two ids collided")
	}
	for _, bad := range []string{"", "short", id + "A", strings.Repeat("!", 22)} {
		if ValidID(bad) {
			t.Errorf("ValidID(%q) = true", bad)
		}
	}
	// 22 characters whose last one carries non-zero trailing bits decode only non-strictly.
	if ValidID(strings.Repeat("A", 21) + "B") {
		t.Error("an id with non-zero trailing bits must be rejected (strict base64url)")
	}
	token := NewToken()
	if !ValidToken(token) || len(token) != 43 || strings.ContainsAny(token, "=+/") {
		t.Fatalf("token form: %q", token)
	}
	if ValidToken(token[:42]) || ValidToken(token+"A") {
		t.Error("a token of the wrong length is valid")
	}
	// an injected source gives stable bytes
	a := NewIDFrom(bytes.NewReader(bytes.Repeat([]byte{7}, 16)))
	b := NewIDFrom(bytes.NewReader(bytes.Repeat([]byte{7}, 16)))
	if a != b || !ValidID(a) {
		t.Fatalf("injected source: %q %q", a, b)
	}
}

// TestNoEnvelopePrintsAMember is the String guard of ticket 167 rule 5 for the wire types: every
// envelope, as a value and as a pointer, through every verb, prints no member - enroll holds a
// password, enrolled and hello a token, directory an `access`.
func TestNoEnvelopePrintsAMember(t *testing.T) {
	secrets := []string{"Passw0rdTest", tok, "FMSSFTP2.secret", "ABCD2345", "descriptor"}
	for _, s := range samples() {
		for _, v := range []any{s.e, reflect.ValueOf(s.e).Elem().Interface()} {
			for _, verb := range []string{"%v", "%+v", "%#v", "%s", "%q", "%x"} {
				out := fmt.Sprintf(verb, v)
				for _, sec := range secrets {
					if strings.Contains(out, sec) {
						t.Errorf("%s printed with %s carries %q: %s", s.name, verb, sec, out)
					}
				}
			}
		}
	}
	r, _ := ParseRecord([]byte(sampleResource))
	for _, verb := range []string{"%v", "%+v", "%#v", "%s"} {
		if out := fmt.Sprintf(verb, r); strings.Contains(out, "FMSSFTP2") {
			t.Errorf("a record printed with %s carries its access: %s", verb, out)
		}
	}
}

func TestHTTPOpening(t *testing.T) {
	read := func(s string) (HTTPRequest, error) { return ReadHTTPRequest(bufioReader(s)) }
	r, err := read("GET /v2/b/" + idC + "/stream?x=1 HTTP/1.1\r\nHost: a\r\nRange: bytes=0-\r\n\r\n")
	if err != nil || r.Method != "GET" || r.Path != "/v2/b/"+idC+"/stream" {
		t.Fatalf("%+v %v", r, err)
	}
	id, ok := ParseListenPath(r.Path)
	if !ok || id != idC {
		t.Fatalf("listen path: %q %v", id, ok)
	}
	for _, p := range []string{"/", "/v2/b/", "/v2/b//stream", "/v2/b/x/y/stream", "/v2/b/x/streams", "/v1/b/x/stream"} {
		if _, ok := ParseListenPath(p); ok {
			t.Errorf("%q is a listen path", p)
		}
	}
	for _, bad := range []string{"GET /\r\n\r\n", "NOPE\r\n\r\n", "GET / SPDY/3\r\n\r\n", "GET / HTTP/1.1\r\nHost: a\r\n", strings.Repeat("a", 9000)} {
		if _, err := read(bad); !errors.Is(err, ErrHTTPHead) {
			t.Errorf("%.20q accepted: %v", bad, err)
		}
	}
	if b := string(HTTPResponse(405, 0)); !strings.HasPrefix(b, "HTTP/1.1 405 Method Not Allowed\r\n") || !strings.Contains(b, "Allow: GET") {
		t.Errorf("405: %q", b)
	}
	if b := string(HTTPResponse(503, 5)); !strings.Contains(b, "Retry-After: 5") {
		t.Errorf("503: %q", b)
	}
}

func TestDirectoryFitsTheAuthenticatedFrame(t *testing.T) {
	rec := json.RawMessage(`{"x":"` + strings.Repeat("a", 1000) + `"}`)
	var many []json.RawMessage
	for i := 0; i < 100; i++ {
		many = append(many, rec)
	}
	if !DirectoryFits(nil, many, nil) {
		t.Fatal("100 KiB must fit")
	}
	for i := 0; i < 200; i++ {
		many = append(many, rec)
	}
	if DirectoryFits(nil, many, nil) {
		t.Fatal("300 KiB must not fit")
	}
	// the boundary is exact: grow one record until the next byte does not fit
	base := []json.RawMessage{}
	d := &Directory{Revision: 1<<62 - 1}
	overhead, _ := Encode(d)
	fill := MaxFrameAuth - len(overhead) - len(`""`) - 2
	for fill > 0 {
		n := fill
		if n > 15000 {
			n = 15000
		}
		base = append(base, json.RawMessage(`"`+strings.Repeat("a", n)+`"`))
		fill -= n + 3
	}
	if !DirectoryFits(nil, base, nil) {
		t.Fatal("a directory just under the frame limit must fit")
	}
	base[0] = json.RawMessage(`"` + strings.Repeat("a", 15003) + `"`)
	if DirectoryFits(nil, append(base, base...), nil) {
		t.Fatal("a directory over the frame limit fitted")
	}
}

func FuzzFrameReader(f *testing.F) {
	for _, s := range samples() {
		fr, _ := Frame(s.e)
		f.Add(fr)
	}
	f.Add([]byte{0, 0, 0, 0})
	f.Add([]byte{0xff, 0xff, 0xff, 0xff})
	f.Add([]byte{0, 0, 0, 2, '{', '}'})
	f.Fuzz(func(t *testing.T, data []byte) {
		r := NewFrameReader(bytes.NewReader(data), MaxFrameAuth)
		for i := 0; i < 8; i++ {
			if _, err := r.Read(); err != nil {
				return
			}
		}
	})
}

func FuzzDecode(f *testing.F) {
	for _, s := range samples() {
		b, _ := Encode(s.e)
		f.Add(b)
	}
	f.Add([]byte(`{"schemaVersion":1,"type":"register"}`))
	f.Add([]byte(`{"schemaVersion":2,"type":"connect","resourceId":"a","shareId":"b"}`))
	f.Fuzz(func(t *testing.T, data []byte) {
		e, err := Decode(data)
		if err != nil {
			return
		}
		// whatever decodes can be fed back to the encoder without a panic
		if Known(e) {
			_, _ = Encode(e)
		}
	})
}
