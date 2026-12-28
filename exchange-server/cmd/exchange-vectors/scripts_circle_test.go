package main

import (
	"bytes"
	"encoding/binary"
	"encoding/hex"
	"encoding/json"
	"testing"

	"fms/exchange-server/internal/wire"
)

func TestCircleTranscriptIsDeterministicAndValid(t *testing.T) {
	first, err := generateCircleTranscript()
	if err != nil {
		t.Fatal(err)
	}
	second, err := generateCircleTranscript()
	if err != nil {
		t.Fatal(err)
	}
	if !bytes.Equal(first, second) {
		t.Fatal("circle transcript is not deterministic")
	}
	var doc circleFile
	if err := json.Unmarshal(first, &doc); err != nil {
		t.Fatal(err)
	}
	if doc.ContractVersion != circleContractVersion || len(doc.Transcripts) != 5 {
		t.Fatalf("unexpected circle doc: version=%s transcripts=%d", doc.ContractVersion, len(doc.Transcripts))
	}
	frames := 0
	for _, tr := range doc.Transcripts {
		for i, st := range tr.Steps {
			if st.JSON == "" {
				continue
			}
			raw, err := hex.DecodeString(st.Hex)
			if err != nil || len(raw) < 4 || string(raw[4:]) != st.JSON || int(binary.BigEndian.Uint32(raw)) != len(raw)-4 {
				t.Fatalf("%s step %d: invalid frame hex", tr.Name, i)
			}
			env, err := wire.NewFrameReader(bytes.NewReader(raw), wire.MaxFrameAuth).Read()
			if err != nil {
				t.Fatalf("%s step %d: frame decode failed: %v", tr.Name, i, err)
			}
			again, err := wire.Frame(env)
			if err != nil || !bytes.Equal(again, raw) {
				t.Fatalf("%s step %d: round-trip mismatch\n got  %s\n want %s", tr.Name, i, again, raw)
			}
			frames++
		}
	}
	if frames < 40 {
		t.Fatalf("expected >=40 circle transcript frames, got %d", frames)
	}
}
