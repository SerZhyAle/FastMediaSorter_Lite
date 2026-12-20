package wire

import (
	"bytes"
	"testing"
)

func sessionReplacedSamples() []struct {
	name string
	e    Envelope
	json string
} {
	return []struct {
		name string
		e    Envelope
		json string
	}{
		{"session-replaced", &SessionReplaced{}, `{"schemaVersion":2,"type":"session-replaced"}`},
	}
}

func TestSessionReplacedEnvelopeRoundTrip(t *testing.T) {
	if TypeSessionReplaced != "session-replaced" {
		t.Fatalf("TypeSessionReplaced = %q, want session-replaced", TypeSessionReplaced)
	}
	for _, s := range sessionReplacedSamples() {
		body, err := Encode(s.e)
		if err != nil {
			t.Fatalf("%s encode: %v", s.name, err)
		}
		if string(body) != s.json {
			t.Fatalf("%s json = %s, want %s", s.name, body, s.json)
		}
		frame, err := Frame(s.e)
		if err != nil {
			t.Fatalf("%s frame: %v", s.name, err)
		}
		got, err := NewFrameReader(bytes.NewReader(frame), MaxFrameAuth).Read()
		if err != nil {
			t.Fatalf("%s decode frame: %v", s.name, err)
		}
		if _, ok := got.(*SessionReplaced); !ok {
			t.Fatalf("%s decoded as %T, want *SessionReplaced", s.name, got)
		}
		if got.TypeName() != TypeSessionReplaced {
			t.Fatalf("%s type = %q", s.name, got.TypeName())
		}
		again, err := Frame(got)
		if err != nil || !bytes.Equal(frame, again) {
			t.Fatalf("%s re-encode mismatch (%v)", s.name, err)
		}
	}
	// Unknown members on session-replaced are ignored per DEVICE-EXCHANGE 7.1.
	got, err := Decode([]byte(`{"schemaVersion":2,"type":"session-replaced","future":1}`))
	if err != nil {
		t.Fatalf("decode with unknown member: %v", err)
	}
	if _, ok := got.(*SessionReplaced); !ok {
		t.Fatalf("decoded as %T, want *SessionReplaced", got)
	}
}
