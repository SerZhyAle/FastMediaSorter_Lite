package wire

import (
	"bytes"
	"strings"
	"testing"
)

func TestSettingsAppIDsIncludeFmsWeb(t *testing.T) {
	if got := SettingsAppIDFor("fms-web"); got != "fms_web" || SettingsAppIDFmsWeb != "fms_web" {
		t.Fatalf("SettingsAppIDFor(fms-web) = %q, want %q", got, "fms_web")
	}
	want := map[string]string{
		"fms_win":         "fms-windows",
		"fms_a":           "fms-android",
		"cyrflip":         "cyrflip-windows",
		"streamsplayer":   "streamsplayer-windows",
		"streamsplayer_a": "streamsplayer-android",
		"fms_web":         "fms-web",
	}
	ids := SettingsAppIDs()
	if len(ids) != len(want) {
		t.Fatalf("SettingsAppIDs() len = %d, want %d: %v", len(ids), len(want), ids)
	}
	seen := map[string]bool{}
	for _, id := range ids {
		seen[id] = true
		prod, ok := want[id]
		if !ok {
			t.Fatalf("unexpected appId %q", id)
		}
		if got := SettingsAppIDFor(prod); got != id {
			t.Fatalf("SettingsAppIDFor(%q) = %q, want %q", prod, got, id)
		}
	}
	for id := range want {
		if !seen[id] {
			t.Errorf("missing appId %q in SettingsAppIDs()", id)
		}
	}
}

func TestSettingsSealedConstants(t *testing.T) {
	if FeatureSettingsSealed != "settings-sealed" {
		t.Fatalf("FeatureSettingsSealed = %q", FeatureSettingsSealed)
	}
	if SettingsFormatVersionSealed != 2 {
		t.Fatalf("SettingsFormatVersionSealed = %d", SettingsFormatVersionSealed)
	}
	if MaxSettingsPayloadSealed != 122880 {
		t.Fatalf("MaxSettingsPayloadSealed = %d", MaxSettingsPayloadSealed)
	}
}

func TestSettingsSealedFramesRoundTripAndFitsFrame(t *testing.T) {
	sealedPayload := `{"version":2,"sealed":{"v":1,"from":"dev-web-a","fromKey":"BLsFOv1iiyddXnNtzpqF050HBwJsqT9BPUwH2i4psj6SBifrMrw9lWXBWVgKQJ6vW3Tzp3men1CEdAzsmi1Gsh0","n":"-SJMObUTZpTYLhji","ct":"QUOgXAnd","keys":[{"to":"dev-web-a","enc":"BPtqoXmytWtj4QoAqKRK5iGjgPDhEJJ3nSJLazq_LDtRvj4VcHygAImV5vKsSX53TEw5pl8lmqCgwRWHqpRdugQ","wk":"OoJSbnGmu2vYoHWnx64C4MWNoj9h6VslmMfn2fARCsJjl2CFE7YGASqzOAbHgRIQ"}]}}`

	save := &SettingsSaveStandard{
		AppID:           SettingsAppIDFmsWeb,
		FormatVersion:   intp(SettingsFormatVersionSealed),
		SettingsPayload: strp(sealedPayload),
		Timestamp:       "2026-12-02T00:00:00Z",
	}
	frame, err := Frame(save)
	if err != nil {
		t.Fatalf("Frame(save): %v", err)
	}
	dec, err := NewFrameReader(bytes.NewReader(frame), MaxFrameAuth).Read()
	if err != nil {
		t.Fatalf("Read(save): %v", err)
	}
	gotSave, ok := dec.(*SettingsSaveStandard)
	if !ok || gotSave.AppID != "fms_web" || *gotSave.FormatVersion != 2 || *gotSave.SettingsPayload != sealedPayload {
		t.Fatalf("decoded save mismatch: %+v", dec)
	}

	resp := &SettingsStandardPayload{
		AppID:           SettingsAppIDFmsWeb,
		FormatVersion:   SettingsFormatVersionSealed,
		SettingsPayload: sealedPayload,
		UpdatedAt:       "2026-12-02T00:00:00Z",
	}
	frame, err = Frame(resp)
	if err != nil {
		t.Fatalf("Frame(resp): %v", err)
	}
	dec, err = NewFrameReader(bytes.NewReader(frame), MaxFrameAuth).Read()
	if err != nil {
		t.Fatalf("Read(resp): %v", err)
	}
	gotResp, ok := dec.(*SettingsStandardPayload)
	if !ok || gotResp.AppID != "fms_web" || gotResp.FormatVersion != 2 || gotResp.SettingsPayload != sealedPayload {
		t.Fatalf("decoded resp mismatch: %+v", dec)
	}

	if !SettingsPayloadFitsFrame(SettingsAppIDFmsWeb, SettingsFormatVersionSealed, sealedPayload) {
		t.Fatal("SettingsPayloadFitsFrame returned false for valid v2 payload")
	}
	if SettingsPayloadFitsFrame(SettingsAppIDFmsWeb, SettingsFormatVersionSealed, strings.Repeat("a", MaxFrameAuth)) {
		t.Fatal("SettingsPayloadFitsFrame returned true for payload exceeding MaxFrameAuth")
	}
}
