package main

import (
	"bytes"
	"encoding/json"
	"testing"
)

func TestFilesTranscriptIsDeterministicAndValid(t *testing.T) {
	first, err := generateFilesTranscript()
	if err != nil {
		t.Fatal(err)
	}
	second, err := generateFilesTranscript()
	if err != nil {
		t.Fatal(err)
	}
	if !bytes.Equal(first, second) {
		t.Fatal("files transcript is not deterministic")
	}
	var doc filesFile
	if err := json.Unmarshal(first, &doc); err != nil {
		t.Fatal(err)
	}
	if doc.ContractVersion != filesContractVersion || len(doc.Transcripts) != 5 || len(doc.Negatives) != 3 {
		t.Fatalf("unexpected files doc: version=%s transcripts=%d negatives=%d", doc.ContractVersion, len(doc.Transcripts), len(doc.Negatives))
	}
}
