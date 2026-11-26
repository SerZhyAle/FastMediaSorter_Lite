package wire

import (
	"encoding/json"
	"errors"
	"reflect"
	"strconv"
	"strings"
	"testing"
)

// The sealed ticket channel of DEVICE-EXCHANGE 1.21 (items GI to GO and GQ to GS). The samples below carry their
// expected JSON by hand and stay out of the golden file: the transcripts of the channel are generated at the
// release (proposed-vectors/ticket-channel-2026-11-21/), never typed.

const (
	samplePacketID  = "0a1b2c3d4e5f4a6b8c7d9e0f1a2b3c4d"
	samplePacketID2 = "pkt_2-B"
	sampleAt        = "2026-11-23T10:00:00Z"
)

func ticketSamples() []struct {
	name string
	e    Envelope
	json string
} {
	head := func(typ string) string { return `{"schemaVersion":2,"type":"` + typ + `"` }
	id := `"packetId":"` + samplePacketID + `"`
	return []struct {
		name string
		e    Envelope
		json string
	}{
		{"ticket-put", &TicketPut{PacketID: samplePacketID, Size: 1234, Box: json.RawMessage(sampleBox)},
			head("ticket-put") + `,` + id + `,"size":1234,"box":` + sampleBox + `}`},
		{"ticket-ready", &TicketReady{}, head("ticket-ready") + `}`},
		{"ticket-stored", &TicketStored{PacketID: samplePacketID, StoredAt: sampleAt},
			head("ticket-stored") + `,` + id + `,"storedAt":"` + sampleAt + `"}`},
		{"ticket-arrived", &TicketArrived{Count: 3}, head("ticket-arrived") + `,"count":3}`},
		{"ticket-arrived-zero", &TicketArrived{}, head("ticket-arrived") + `,"count":0}`},
		{"ticket-list", &TicketList{Since: int64p(0)}, head("ticket-list") + `,"since":0}`},
		{"ticket-queue", &TicketQueue{More: true, Records: []TicketRecord{{PacketID: samplePacketID, Size: 1234,
			StoredAt: sampleAt, SourceDeviceID: idA, Box: json.RawMessage(sampleBox)}}},
			head("ticket-queue") + `,"records":[{` + id + `,"size":1234,"storedAt":"` + sampleAt + `","sourceDeviceId":"` +
				idA + `","box":` + sampleBox + `}],"more":true}`},
		{"ticket-queue-empty", &TicketQueue{}, head("ticket-queue") + `,"records":[],"more":false}`},
		{"ticket-get", &TicketGet{PacketID: samplePacketID}, head("ticket-get") + `,` + id + `}`},
		{"ticket-data", &TicketData{PacketID: samplePacketID, Size: 1234, Box: json.RawMessage(sampleBox)},
			head("ticket-data") + `,` + id + `,"size":1234,"box":` + sampleBox + `}`},
		{"ticket-ack", &TicketAck{PacketID: samplePacketID}, head("ticket-ack") + `,` + id + `}`},
		{"ticket-result", &TicketResult{PacketID: samplePacketID, Box: json.RawMessage(sampleBox)},
			head("ticket-result") + `,` + id + `,"box":` + sampleBox + `}`},
		{"ticket-state", &TicketState{PacketIDs: []string{samplePacketID, samplePacketID2}},
			head("ticket-state") + `,"packetIds":["` + samplePacketID + `","` + samplePacketID2 + `"]}`},
		{"ticket-states", &TicketStates{Records: []TicketStateRecord{
			{PacketID: samplePacketID, Stage: TicketStageStored},
			{PacketID: samplePacketID2, Stage: TicketStageAnswered, Box: json.RawMessage(sampleBox)}}},
			head("ticket-states") + `,"records":[{` + id + `,"stage":"stored"},{"packetId":"` + samplePacketID2 +
				`","stage":"answered","box":` + sampleBox + `}]}`},
		{"ticket-states-empty", &TicketStates{}, head("ticket-states") + `,"records":[]}`},
		{"ticket-projects-put", &TicketProjectsPut{Box: json.RawMessage(sampleBox)},
			head("ticket-projects-put") + `,"box":` + sampleBox + `}`},
		{"ticket-projects-get", &TicketProjectsGet{}, head("ticket-projects-get") + `}`},
		{"ticket-projects", &TicketProjects{Box: json.RawMessage(sampleBox)},
			head("ticket-projects") + `,"box":` + sampleBox + `}`},
		{"ticket-ok", &TicketOK{PacketID: samplePacketID, StoredAt: sampleAt},
			head("ticket-ok") + `,` + id + `,"storedAt":"` + sampleAt + `"}`},
		{"ticket-ok-projects", &TicketOK{StoredAt: sampleAt}, head("ticket-ok") + `,"storedAt":"` + sampleAt + `"}`},
	}
}

func TestTheTicketNamesAreTheOnesOfTheContract(t *testing.T) {
	for _, p := range [][2]string{
		{TypeTicketPut, "ticket-put"}, {TypeTicketReady, "ticket-ready"}, {TypeTicketStored, "ticket-stored"},
		{TypeTicketArrived, "ticket-arrived"}, {TypeTicketList, "ticket-list"}, {TypeTicketQueue, "ticket-queue"},
		{TypeTicketGet, "ticket-get"}, {TypeTicketData, "ticket-data"}, {TypeTicketAck, "ticket-ack"},
		{TypeTicketResult, "ticket-result"}, {TypeTicketState, "ticket-state"}, {TypeTicketStates, "ticket-states"},
		{TypeTicketProjectsPut, "ticket-projects-put"}, {TypeTicketProjectsGet, "ticket-projects-get"},
		{TypeTicketProjects, "ticket-projects"}, {TypeTicketOK, "ticket-ok"},
		{FeatureTickets, "tickets"}, {RoleTicketInbox, "ticket-inbox"},
		{string(ReasonNoReceiver), "no-receiver"}, {string(ReasonDuplicate), "duplicate"},
		{TicketStageStored, "stored"}, {TicketStageReceived, "received"}, {TicketStageAnswered, "answered"},
	} {
		if p[0] != p[1] {
			t.Errorf("got %q, want %q", p[0], p[1])
		}
	}
	known := false
	for _, r := range KnownRoles {
		known = known || r == RoleTicketInbox
	}
	if !known {
		t.Error("an enroll would drop the role `ticket-inbox`")
	}
	for _, s := range ticketSamples() {
		if New(s.e.TypeName()) == nil {
			t.Errorf("type %q is not registered", s.e.TypeName())
		}
	}
	listed := map[string]bool{}
	for _, typ := range Types() {
		listed[typ] = true
	}
	n := 0
	for _, s := range ticketSamples() {
		if !listed[s.e.TypeName()] {
			t.Errorf("Types() does not list %q", s.e.TypeName())
		}
		n++
	}
	if n != 20 {
		t.Errorf("%d samples: the 16 types and four variants are expected", n)
	}
}

func TestEveryTicketSampleEncodesToItsJSONAndDecodesBack(t *testing.T) {
	for _, s := range ticketSamples() {
		body, err := Encode(s.e)
		if err != nil {
			t.Errorf("%s: %v", s.name, err)
			continue
		}
		if string(body) != s.json {
			t.Errorf("%s:\n got %s\nwant %s", s.name, body, s.json)
		}
		back, err := Decode(body)
		if err != nil {
			t.Errorf("%s: decode: %v", s.name, err)
			continue
		}
		if !reflect.DeepEqual(back, s.e) {
			t.Errorf("%s: decoded %+v, sent %+v", s.name, back, s.e)
		}
		if _, err := Frame(s.e); err != nil {
			t.Errorf("%s: frame: %v", s.name, err)
		}
	}
}

func TestValidPacketIDIsOneToSixtyFourOfTheKeyAlphabet(t *testing.T) {
	cases := []struct {
		name, id string
		ok       bool
	}{
		{"a uuid without dashes", samplePacketID, true},
		{"a uuid with dashes", "0a1b2c3d-4e5f-4a6b-8c7d-9e0f1a2b3c4d", true},
		{"one character", "a", true},
		{"upper case, digit, underscore, dash", "A_9-z", true},
		{"sixty-four", strings.Repeat("a", 64), true},
		{"sixty-five", strings.Repeat("a", 65), false},
		{"empty", "", false},
		{"a space", "a b", false},
		{"a dot", "a.b", false},
		{"a slash", "a/b", false},
		{"a backslash", `a\b`, false},
		{"a colon", "a:b", false},
		{"a newline", "a\nb", false},
		{"non-ASCII", "пакет", false},
		{"a NUL", "a\x00b", false},
	}
	for _, c := range cases {
		if got := ValidPacketID(c.id); got != c.ok {
			t.Errorf("%s: ValidPacketID(%q) = %v", c.name, c.id, got)
		}
	}
}

func TestCheckTicketBoxIsOneJSONObjectAndNothingMore(t *testing.T) {
	for _, ok := range []string{`{}`, sampleBox, `{"x":{"y":[1,2,3]}}`} {
		if err := CheckTicketBox(json.RawMessage(ok)); err != nil {
			t.Errorf("rejected %q: %v", ok, err)
		}
	}
	for name, raw := range map[string]json.RawMessage{
		"empty": nil, "an array": json.RawMessage(`[]`), "a string": json.RawMessage(`"x"`),
		"null": json.RawMessage(`null`), "a number": json.RawMessage(`1`), "leading space": json.RawMessage(` {}`),
		"unclosed": json.RawMessage(`{`), "two objects": json.RawMessage(`{} {}`),
		"trailing bytes": json.RawMessage(`{"a":1}x`), "a bare key": json.RawMessage(`{"a"}`),
	} {
		if err := CheckTicketBox(raw); err == nil {
			t.Errorf("%s: accepted %q", name, raw)
		}
	}
}

func TestTicketListNeedsASinceOfZeroOrMore(t *testing.T) {
	head := `{"schemaVersion":2,"type":"ticket-list"`
	cases := []struct {
		name, in string
		ok       bool
	}{
		{"zero", head + `,"since":0}`, true},
		{"an offset", head + `,"since":12}`, true},
		{"the widest", head + `,"since":9223372036854775807}`, true},
		{"absent closes the stream", head + `}`, false},
		{"null is absent", head + `,"since":null}`, false},
		{"negative", head + `,"since":-1}`, false},
		{"a string", head + `,"since":"1"}`, false},
		{"a fraction", head + `,"since":1.5}`, false},
		{"beyond int64", head + `,"since":9223372036854775808}`, false},
	}
	for _, c := range cases {
		err := decodeErr([]byte(c.in))
		if c.ok != (err == nil) || (err != nil && !errors.Is(err, ErrMalformed)) {
			t.Errorf("%s: got %v, want ok=%v", c.name, err, c.ok)
		}
	}
	e, err := Decode([]byte(head + `,"since":0}`))
	if err != nil || e.(*TicketList).Since == nil || *e.(*TicketList).Since != 0 {
		t.Fatalf("a since of 0 must be present, not absent: %v %+v", err, e)
	}
}

func TestTicketFramesValidate(t *testing.T) {
	frame := func(typ, members string) []byte {
		if members != "" {
			members = "," + members
		}
		return []byte(`{"schemaVersion":2,"type":"` + typ + `"` + members + `}`)
	}
	id := `"packetId":"` + samplePacketID + `"`
	box := `"box":` + sampleBox
	cases := []struct {
		name string
		in   []byte
		ok   bool
	}{
		{"put", frame("ticket-put", id+`,"size":1,`+box), true},
		{"put: a box above MaxRecord is not the wire's business", frame("ticket-put",
			id+`,"size":1,"box":{"x":"`+strings.Repeat("a", MaxRecord*2)+`"}`), true},
		{"put: size 0", frame("ticket-put", id+`,"size":0,`+box), false},
		{"put: negative size", frame("ticket-put", id+`,"size":-1,`+box), false},
		{"put: no size", frame("ticket-put", id+`,`+box), false},
		{"put: no box", frame("ticket-put", id+`,"size":1`), false},
		{"put: a box that is no object", frame("ticket-put", id+`,"size":1,"box":"x"`), false},
		{"put: no packetId", frame("ticket-put", `"size":1,`+box), false},
		{"put: a packetId with a dot", frame("ticket-put", `"packetId":"a.b","size":1,`+box), false},
		{"put: a size beyond int64", frame("ticket-put", id+`,"size":9223372036854775808,`+box), false},

		{"ready", frame("ticket-ready", ""), true},
		{"stored", frame("ticket-stored", id+`,"storedAt":"`+sampleAt+`"`), true},
		{"stored: no time", frame("ticket-stored", id), false},
		{"arrived: zero", frame("ticket-arrived", `"count":0`), true},
		{"arrived: negative", frame("ticket-arrived", `"count":-1`), false},

		{"get", frame("ticket-get", id), true},
		{"get: no packetId", frame("ticket-get", ""), false},
		{"data", frame("ticket-data", id+`,"size":5,`+box), true},
		{"data: size 0", frame("ticket-data", id+`,"size":0,`+box), false},
		{"ack", frame("ticket-ack", id), true},
		{"ack: a bad packetId", frame("ticket-ack", `"packetId":""`), false},

		{"result", frame("ticket-result", id+`,`+box), true},
		{"result: no box", frame("ticket-result", id), false},
		{"result: a null box", frame("ticket-result", id+`,"box":null`), false},

		{"state: one id", frame("ticket-state", `"packetIds":["`+samplePacketID+`"]`), true},
		{"state: sixty-four ids", frame("ticket-state", `"packetIds":[`+idList(64)+`]`), true},
		{"state: sixty-five ids", frame("ticket-state", `"packetIds":[`+idList(65)+`]`), false},
		{"state: none", frame("ticket-state", `"packetIds":[]`), false},
		{"state: absent", frame("ticket-state", ""), false},
		{"state: a bad id inside", frame("ticket-state", `"packetIds":["a","b c"]`), false},

		{"states: empty", frame("ticket-states", `"records":[]`), true},
		{"states: stored without a box", frame("ticket-states", `"records":[{`+id+`,"stage":"stored"}]`), true},
		{"states: received without a box", frame("ticket-states", `"records":[{`+id+`,"stage":"received"}]`), true},
		{"states: answered with a box", frame("ticket-states", `"records":[{`+id+`,"stage":"answered",`+box+`}]`), true},
		{"states: answered without a box", frame("ticket-states", `"records":[{`+id+`,"stage":"answered"}]`), false},
		{"states: stored with a box", frame("ticket-states", `"records":[{`+id+`,"stage":"stored",`+box+`}]`), false},
		{"states: an unknown stage", frame("ticket-states", `"records":[{`+id+`,"stage":"lost"}]`), false},

		{"queue: a record", frame("ticket-queue", `"records":[{`+id+`,"size":3,"storedAt":"`+sampleAt+
			`","sourceDeviceId":"`+idA+`",`+box+`}],"more":false`), true},
		{"queue: a record without a box", frame("ticket-queue", `"records":[{`+id+`,"size":3,"storedAt":"`+sampleAt+
			`","sourceDeviceId":"`+idA+`"}],"more":false`), false},
		{"queue: a record with size 0", frame("ticket-queue", `"records":[{`+id+`,"size":0,"storedAt":"`+sampleAt+
			`","sourceDeviceId":"`+idA+`",`+box+`}]`), false},

		{"projects put", frame("ticket-projects-put", box), true},
		{"projects put: no box", frame("ticket-projects-put", ""), false},
		{"projects get", frame("ticket-projects-get", ""), true},
		{"projects", frame("ticket-projects", box), true},
		{"projects: no box", frame("ticket-projects", ""), false},

		{"ok: a packet", frame("ticket-ok", id+`,"storedAt":"`+sampleAt+`"`), true},
		{"ok: no packet", frame("ticket-ok", `"storedAt":"`+sampleAt+`"`), true},
		{"ok: a bad packetId", frame("ticket-ok", `"packetId":"a b","storedAt":"`+sampleAt+`"`), false},
		{"ok: no time", frame("ticket-ok", id), false},
	}
	for _, c := range cases {
		err := decodeErr(c.in)
		if c.ok != (err == nil) || (err != nil && !errors.Is(err, ErrMalformed)) {
			t.Errorf("%s: got %v, want ok=%v", c.name, err, c.ok)
		}
	}
}

// idList is n distinct valid packet ids as the body of a JSON array.
func idList(n int) string {
	ids := make([]string, n)
	for i := range ids {
		ids[i] = `"p` + strconv.Itoa(i) + `"`
	}
	return strings.Join(ids, ",")
}

func TestTheDeliveryBoundOfItemGSIsMeasuredOnTheEncodedFrame(t *testing.T) {
	small := json.RawMessage(sampleBox)
	if !TicketVerdictFits(samplePacketID, small) || !TicketProjectsFits(small) {
		t.Fatal("a small box must fit")
	}
	// a box that alone is below the frame bound but cannot be delivered once the envelope is added
	pad := MaxFrameAuth - 40
	edge := json.RawMessage(`{"x":"` + strings.Repeat("a", pad) + `"}`)
	if TicketVerdictFits(samplePacketID, edge) {
		t.Error("a verdict that overflows its ticket-states frame was accepted")
	}
	if TicketProjectsFits(edge) {
		t.Error("a projects box that overflows its ticket-projects frame was accepted")
	}
	huge := json.RawMessage(`{"x":"` + strings.Repeat("a", MaxFrameAuth) + `"}`)
	if TicketVerdictFits(samplePacketID, huge) || TicketProjectsFits(huge) {
		t.Error("a box above the frame bound was accepted")
	}
	n, err := TicketStatesFrameLen([]TicketStateRecord{{PacketID: samplePacketID, Stage: TicketStageStored}})
	if err != nil || n <= 0 {
		t.Errorf("TicketStatesFrameLen = %d, %v", n, err)
	}
}
