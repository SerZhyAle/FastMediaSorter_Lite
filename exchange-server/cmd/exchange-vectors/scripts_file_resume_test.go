package main

import (
	"bytes"
	"encoding/json"
	"strings"
	"testing"
)

// Ticket FMSWIN-1371 (DEVICE-EXCHANGE 1.45 items JC to JF): the -file-resume transcript is deterministic
// and records every required rung-2 case.
func TestFileResumeTranscriptIsDeterministicAndComplete(t *testing.T) {
	first, err := generateFileResumeTranscript("test-commit")
	if err != nil {
		t.Fatal(err)
	}
	second, err := generateFileResumeTranscript("test-commit")
	if err != nil {
		t.Fatal(err)
	}
	if !bytes.Equal(first, second) {
		t.Fatal("the file-resume transcript is not deterministic")
	}
	var doc fileResumeFile
	if err := json.Unmarshal(first, &doc); err != nil {
		t.Fatal(err)
	}
	if doc.ContractVersion != fileResumeContractVersion || doc.Rung != 2 || len(doc.Transcripts) != 1 || doc.Commit != "test-commit" {
		t.Fatalf("unexpected doc header: version=%s rung=%d transcripts=%d commit=%s",
			doc.ContractVersion, doc.Rung, len(doc.Transcripts), doc.Commit)
	}
	wantCases := map[string]string{
		"offset-omitted-parity":                         "file-data",
		"offset-zero-explicit":                          "file-data",
		"resume-segment-1":                              "file-data",
		"resume-segment-2-last":                         "file-data",
		"offset-clear-border-65536":                     "refused:invalid-payload",
		"offset-one-byte":                               "refused:invalid-payload",
		"offset-past-end":                               "refused:invalid-payload",
		"offset-equal-to-size":                          "refused:invalid-payload",
		"check-order-not-found-before-invalid-payload":  "refused:not-found",
		"negative-offset-invalid-envelope":              "close",
	}
	seen := map[string]string{}
	for _, c := range doc.Cases {
		seen[c.Name] = c.Expect
		if c.Name == "offset-omitted-parity" && c.OffsetEmitted {
			t.Fatal("omitted offset must not emit offset in file-data")
		}
		if c.Name == "offset-zero-explicit" && (!c.OffsetEmitted || c.ServedOffset == nil || *c.ServedOffset != 0) {
			t.Fatalf("explicit offset 0 must emit offset:0, got emitted=%v val=%v", c.OffsetEmitted, c.ServedOffset)
		}
		if c.Name == "resume-segment-1" && (c.RawBytesLength != 66592 || c.StoredSize != 132144) {
			t.Fatalf("resume-segment-1 unexpected lengths: raw=%d stored=%d", c.RawBytesLength, c.StoredSize)
		}
		if c.Name == "resume-segment-2-last" && (c.RawBytesLength != 1040 || c.StoredSize != 132144) {
			t.Fatalf("resume-segment-2-last unexpected lengths: raw=%d stored=%d", c.RawBytesLength, c.StoredSize)
		}
	}
	for name, want := range wantCases {
		if got, ok := seen[name]; !ok || got != want {
			t.Errorf("case %s: got %q (present=%v), want %q", name, got, ok, want)
		}
	}
	var sawFeature, sawNeg, sawOmittedReply, sawZeroReply bool
	for _, st := range doc.Transcripts[0].Steps {
		if strings.Contains(st.JSON, `"file-resume"`) {
			sawFeature = true
		}
		if st.Stream == "get-negative" && st.Direction == c2s && strings.Contains(st.JSON, `"offset":-65552`) {
			sawNeg = true
		}
		if st.Stream == "get-omitted" && st.Direction == s2c && strings.Contains(st.JSON, `"type":"file-data"`) {
			if strings.Contains(st.JSON, `"offset"`) {
				t.Fatalf("get-omitted file-data must omit offset: %s", st.JSON)
			}
			sawOmittedReply = true
		}
		if st.Stream == "get-zero" && st.Direction == s2c && strings.Contains(st.JSON, `"type":"file-data"`) {
			if !strings.Contains(st.JSON, `"offset":0`) {
				t.Fatalf("get-zero file-data must emit offset:0: %s", st.JSON)
			}
			sawZeroReply = true
		}
	}
	if !sawFeature {
		t.Fatal("transcript does not advertise file-resume feature")
	}
	if !sawNeg {
		t.Fatal("transcript does not include negative offset envelope step")
	}
	if !sawOmittedReply {
		t.Fatal("transcript missing get-omitted file-data step")
	}
	if !sawZeroReply {
		t.Fatal("transcript missing get-zero file-data step")
	}
}
