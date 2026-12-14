package main

import (
	"bytes"
	"encoding/hex"
	"encoding/json"
	"testing"

	"fms/exchange-server/internal/admin"
	"fms/exchange-server/internal/wire"
)

// Ticket FMSWIN-0739: tests for item EY (-admin-ey) and item EC (-ws-negatives) separate generators.

func TestAdminEYScenarioCoversEveryStreamStepKindAndReplyCode(t *testing.T) {
	data, err := generateAdminEYTranscript("test-commit")
	if err != nil {
		t.Fatal(err)
	}
	var doc adminEYFile
	if err := json.Unmarshal(data, &doc); err != nil {
		t.Fatal(err)
	}
	if doc.Commit != "test-commit" {
		t.Fatalf("commit %q, want test-commit", doc.Commit)
	}
	if len(doc.Transcripts) != 1 || doc.Transcripts[0].Name != "admin-ey" {
		t.Fatalf("unexpected transcripts: %d", len(doc.Transcripts))
	}
	tr := doc.Transcripts[0]
	streams := map[string]bool{}
	for _, s := range tr.Streams {
		streams[s.ID] = true
	}
	for _, want := range []string{
		"admin-probe", "admin-oversize", "admin-tls-required",
		"admin-sliding-and-silence", "admin-lapse-on-bye",
		"admin-client-close", "admin-reply-codes",
	} {
		if !streams[want] {
			t.Errorf("missing EY stream %q", want)
		}
	}

	var sawClientClose, sawSilence, sawOversize bool
	reasons := map[string]bool{}
	codes := map[string]bool{}
	for i, st := range tr.Steps {
		if st.Closed && st.Direction == c2s {
			sawClientClose = true
		}
		if st.SilenceMs > 0 && st.Direction == s2c {
			sawSilence = true
		}
		if st.JSON == "" {
			continue
		}
		raw, err := hex.DecodeString(st.Hex)
		if err != nil || len(raw) < 4 || string(raw[4:]) != st.JSON {
			t.Fatalf("step %d: hex is not frame of json", i)
		}
		if len(st.JSON) > wire.MaxFrame {
			sawOversize = true
			continue
		}
		e, err := wire.NewFrameReader(bytes.NewReader(raw), wire.MaxFrameAuth).Read()
		if err != nil {
			t.Fatalf("step %d (%s): %v", i, st.JSON, err)
		}
		if again, err := wire.Frame(e); err != nil || !bytes.Equal(again, raw) {
			t.Errorf("step %d: re-encoding frame changed bytes", i)
		}
		switch v := e.(type) {
		case *wire.Refused:
			reasons[v.Reason] = true
		case *wire.AdminReply:
			if !v.OK {
				codes[v.Code] = true
			}
		}
	}
	if !sawClientClose {
		t.Error("missing client-close step (direction client->server, closed true)")
	}
	if !sawSilence {
		t.Error("missing server-silence step (direction server->client, silenceMs > 0)")
	}
	if !sawOversize {
		t.Error("missing oversize pre-auth frame (> 16384 bytes)")
	}
	for _, r := range []wire.Reason{wire.ReasonTLSRequired, wire.ReasonBadCredentials} {
		if !reasons[string(r)] {
			t.Errorf("missing refusal reason %q", r)
		}
	}
	for _, code := range []string{
		admin.CodeBadRequest, admin.CodeNoAccount, admin.CodeExists,
		admin.CodeBadLogin, admin.CodeWeak, admin.CodeNotFound,
		admin.CodeCapacity, admin.CodeBadKind, admin.CodeBadLimit, admin.CodeInternal,
	} {
		if !codes[code] {
			t.Errorf("missing REMOTE-ADMIN reply code %q", code)
		}
	}
}

func TestAdminEYTranscriptIsDeterministic(t *testing.T) {
	first, err := generateAdminEYTranscript("abc123")
	if err != nil {
		t.Fatal(err)
	}
	second, err := generateAdminEYTranscript("abc123")
	if err != nil {
		t.Fatal(err)
	}
	if len(first) == 0 || !bytes.Equal(first, second) {
		t.Fatal("admin-ey transcript is empty or non-deterministic")
	}
}

func TestWSNegativesScenarioCoversUpgradesMessagesAndTables(t *testing.T) {
	data, err := generateWSNegativesTranscript("test-commit")
	if err != nil {
		t.Fatal(err)
	}
	var doc wsNegativesFile
	if err := json.Unmarshal(data, &doc); err != nil {
		t.Fatal(err)
	}
	if doc.UpgradeTranscript == nil || len(doc.UpgradeTranscript.Steps) < 9 {
		t.Fatalf("unexpected upgrade steps: %+v", doc.UpgradeTranscript)
	}
	statuses := map[int]bool{}
	for _, st := range doc.UpgradeTranscript.Steps {
		if st.HTTP != nil {
			statuses[st.HTTP.Status] = true
		}
	}
	for _, code := range []int{400, 403, 101} {
		if !statuses[code] {
			t.Errorf("missing HTTP status %d in upgrade refusals", code)
		}
	}
	if doc.MessageTranscript == nil {
		t.Fatal("missing message refusal transcript")
	}
	closeCodes := map[string]bool{}
	var sawOversizeMeta bool
	for _, st := range doc.MessageTranscript.Steps {
		if st.Closed && st.Code != "" {
			closeCodes[st.Code] = true
		}
		if st.WS != nil && st.WS.PayloadBytes > 0 {
			sawOversizeMeta = true
		}
	}
	for _, code := range []string{"1000", "1002", "1003", "1009"} {
		if !closeCodes[code] {
			t.Errorf("missing WebSocket close code %s", code)
		}
	}
	if !sawOversizeMeta {
		t.Error("missing oversize ws.payloadBytes step")
	}
	if len(doc.OriginTable) < 20 {
		t.Errorf("originTable too small: %d", len(doc.OriginTable))
	}
	if len(doc.StaticPathTable) < 20 {
		t.Errorf("staticPathTable too small: %d", len(doc.StaticPathTable))
	}
}

func TestWSNegativesTranscriptIsDeterministic(t *testing.T) {
	first, err := generateWSNegativesTranscript("abc123")
	if err != nil {
		t.Fatal(err)
	}
	second, err := generateWSNegativesTranscript("abc123")
	if err != nil {
		t.Fatal(err)
	}
	if len(first) == 0 || !bytes.Equal(first, second) {
		t.Fatal("ws-negatives transcript is empty or non-deterministic")
	}
}
