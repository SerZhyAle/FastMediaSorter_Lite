package main

import (
	"bytes"
	"encoding/json"
	"strings"
	"testing"
)

// Ticket FMSWIN-0981 (DEVICE-EXCHANGE 1.41 section 65 items IJ-IL): the -replaced-control-stream
// transcript is deterministic and proves session-replaced delivery, old stream close, and carryover
// of published resources and live broadcasts on the replacement stream.
func TestReplacedControlStreamTranscriptIsDeterministicAndCoversReplacementAndCarryover(t *testing.T) {
	first, err := generateReplacedControlStreamTranscript("test-commit")
	if err != nil {
		t.Fatal(err)
	}
	second, err := generateReplacedControlStreamTranscript("test-commit")
	if err != nil {
		t.Fatal(err)
	}
	if !bytes.Equal(first, second) {
		t.Fatal("the replaced-control-stream transcript is not deterministic")
	}
	var doc replacedControlStreamFile
	if err := json.Unmarshal(first, &doc); err != nil {
		t.Fatal(err)
	}
	if doc.ContractVersion != replacedControlStreamContractVersion || len(doc.Transcripts) != 1 || doc.Commit != "test-commit" {
		t.Fatalf("unexpected doc: version=%s transcripts=%d commit=%s", doc.ContractVersion, len(doc.Transcripts), doc.Commit)
	}
	var sawReplaced, sawFirstClosed, sawCarryoverDir bool
	for _, st := range doc.Transcripts[0].Steps {
		if st.Stream == "first-control" && st.Direction == s2c && st.JSON == `{"schemaVersion":2,"type":"session-replaced"}` {
			sawReplaced = true
		}
		if st.Stream == "first-control" && st.Closed {
			sawFirstClosed = true
		}
		if st.Stream == "replacement-control" && st.Direction == s2c &&
			strings.Contains(st.JSON, `"type":"directory"`) &&
			strings.Contains(st.JSON, `"access"`) &&
			strings.Contains(st.JSON, `"broadcastId"`) {
			sawCarryoverDir = true
		}
	}
	if !sawReplaced || !sawFirstClosed || !sawCarryoverDir {
		t.Fatalf("missing expected transcript steps: replaced=%v firstClosed=%v carryoverDir=%v",
			sawReplaced, sawFirstClosed, sawCarryoverDir)
	}
}
