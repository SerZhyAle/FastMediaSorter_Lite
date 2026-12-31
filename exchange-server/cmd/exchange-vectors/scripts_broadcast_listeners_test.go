package main

import (
	"bytes"
	"encoding/json"
	"strings"
	"testing"
)

// FMSWIN-1541 (DEVICE-EXCHANGE 1.58 item KA): the -broadcast-listeners transcript is deterministic and holds
// the advertised feature, opted-in start/update, and broadcast-listeners frames.
func TestBroadcastListenersTranscriptIsDeterministicAndComplete(t *testing.T) {
	first, err := generateBroadcastListenersTranscript("test-commit")
	if err != nil {
		t.Fatal(err)
	}
	second, err := generateBroadcastListenersTranscript("test-commit")
	if err != nil {
		t.Fatal(err)
	}
	if !bytes.Equal(first, second) {
		t.Fatal("the broadcast-listeners transcript is not deterministic")
	}
	var doc broadcastListenersFile
	if err := json.Unmarshal(first, &doc); err != nil {
		t.Fatal(err)
	}
	if doc.ContractVersion != broadcastListenersContractVersion || len(doc.Transcripts) != 1 || doc.Commit != "test-commit" {
		t.Fatalf("unexpected doc: version=%s transcripts=%d commit=%s", doc.ContractVersion, len(doc.Transcripts), doc.Commit)
	}
	var sawFeature, sawStartFlag, sawUpdateFlag, sawZero, sawOne bool
	for _, st := range doc.Transcripts[0].Steps {
		if strings.Contains(st.JSON, `"relay-listener-count"`) {
			sawFeature = true
		}
		if strings.Contains(st.JSON, `"type":"broadcast-start"`) && strings.Contains(st.JSON, `"listenerCount":true`) {
			sawStartFlag = true
		}
		if strings.Contains(st.JSON, `"type":"broadcast-update"`) && strings.Contains(st.JSON, `"listenerCount":true`) {
			sawUpdateFlag = true
		}
		if strings.Contains(st.JSON, `"type":"broadcast-listeners"`) {
			if strings.Contains(st.JSON, `"relayListeners":0`) {
				sawZero = true
			}
			if strings.Contains(st.JSON, `"relayListeners":1`) {
				sawOne = true
			}
		}
	}
	if !sawFeature || !sawStartFlag || !sawUpdateFlag || !sawZero || !sawOne {
		t.Fatalf("missing expected transcript steps: feature=%v start=%v update=%v zero=%v one=%v",
			sawFeature, sawStartFlag, sawUpdateFlag, sawZero, sawOne)
	}
}
