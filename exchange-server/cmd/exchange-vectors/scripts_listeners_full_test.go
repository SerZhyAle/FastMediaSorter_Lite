package main

import (
	"bytes"
	"encoding/json"
	"strings"
	"testing"

	"fms/exchange-server/internal/wire"
)

// Ticket FMSWIN-0933 (DEVICE-EXCHANGE 1.38 item IF): the -listeners-full transcript is deterministic and holds the
// two vectors the contract owes the first server, in order.
func TestListenersFullTranscriptHoldsTheStartAndTheClearingUpdate(t *testing.T) {
	first, err := generateListenersFullTranscript("test-commit")
	if err != nil {
		t.Fatal(err)
	}
	second, err := generateListenersFullTranscript("test-commit")
	if err != nil {
		t.Fatal(err)
	}
	if !bytes.Equal(first, second) {
		t.Fatal("the listeners-full transcript is not deterministic")
	}
	var doc listenersFullFile
	if err := json.Unmarshal(first, &doc); err != nil {
		t.Fatal(err)
	}
	if doc.ContractVersion != listenersFullContractVersion || len(doc.Transcripts) != 1 || doc.Commit != "test-commit" {
		t.Fatalf("unexpected doc: version=%s transcripts=%d commit=%s", doc.ContractVersion, len(doc.Transcripts), doc.Commit)
	}
	var startAt, updateAt, refusedAt = -1, -1, -1
	var statuses []int
	for i, st := range doc.Transcripts[0].Steps {
		switch {
		case strings.Contains(st.JSON, `"type":"broadcast-start"`):
			startAt = i
			if !strings.Contains(st.JSON, `"listenersFull":true`) || !strings.Contains(st.JSON, `"maxListeners":4`) {
				t.Fatalf("the start must carry listenersFull true beside maxListeners 4: %s", st.JSON)
			}
		case strings.Contains(st.JSON, `"type":"broadcast-update"`):
			updateAt = i
			if strings.Contains(st.JSON, "listenersFull") {
				t.Fatalf("the update must omit listenersFull: %s", st.JSON)
			}
		case st.Direction == s2c && strings.Contains(st.JSON, `"reason":"`+string(wire.ReasonUnavailable)+`"`):
			refusedAt = i
		case st.HTTP != nil:
			statuses = append(statuses, st.HTTP.Status)
			if st.HTTP.Status == 503 && !strings.Contains(st.HTTP.ResponseHead, "Retry-After: 2") {
				t.Fatalf("the 503 of a full broadcast must say Retry-After: 2: %q", st.HTTP.ResponseHead)
			}
		}
	}
	if startAt < 0 || updateAt < 0 || refusedAt < 0 || !(startAt < refusedAt && refusedAt < updateAt) {
		t.Fatalf("expected start < tunnel refused unavailable < update, got %d %d %d", startAt, refusedAt, updateAt)
	}
	if len(statuses) != 2 || statuses[0] != 503 || statuses[1] != 200 {
		t.Fatalf("the listener statuses must be 503 while full and 200 after the update, got %v", statuses)
	}
}
