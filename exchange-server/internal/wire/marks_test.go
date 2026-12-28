package wire

import (
	"encoding/json"
	"testing"
)

// marksSamples are one frame of each `marks_` type (ticket FMSWIN-1218), outside the golden file: the wire
// proof of these frames is the server.json of STREAM-MARKS-SYNC.
func marksSamples() []struct {
	name string
	e    Envelope
} {
	box := json.RawMessage(`{"ct":"x"}`)
	part := 0
	return []struct {
		name string
		e    Envelope
	}{
		{"marks_list", &MarksList{Since: int64p(0)}},
		{"marks_changes", &MarksChanges{MarksRevision: 1, Now: 1, Records: []MarksRecord{{DeviceID: "d", Revision: 1, StoredAt: "2026-12-24T12:00:00Z", Sealed: box}}}},
		{"marks_put", &MarksPut{Part: &part, Sealed: box}},
		{"marks_stored", &MarksStored{Revision: 1, StoredAt: "2026-12-24T12:00:00Z"}},
		{"marks_changed", &MarksChanged{MarksRevision: 1}},
	}
}

func TestMarksFramesRoundTrip(t *testing.T) {
	for _, s := range marksSamples() {
		body, err := Encode(s.e)
		if err != nil {
			t.Fatalf("%s: %v", s.name, err)
		}
		got, err := Decode(body)
		if err != nil || got.TypeName() != s.name {
			t.Fatalf("%s: does not decode: %v", s.name, err)
		}
	}
}
