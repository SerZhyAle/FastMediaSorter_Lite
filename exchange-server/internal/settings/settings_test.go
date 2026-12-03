package settings

import (
	"encoding/json"
	"fmt"
	"strings"
	"testing"
	"time"
)

const validSealedPayload = `{"version":2,"sealed":{"v":1,"from":"dev-web-a","fromKey":"BLsFOv1iiyddXnNtzpqF050HBwJsqT9BPUwH2i4psj6SBifrMrw9lWXBWVgKQJ6vW3Tzp3men1CEdAzsmi1Gsh0","n":"-SJMObUTZpTYLhji","ct":"QUOgXAnd_fO2ZB7dE6GSmDNr9CFLS00tGhkAd0XxxlPEWFmpePG7WwDJkHFdAnIL2t9HshYDXYZqKbdCl1PhU2Ts46D-Yvg57xQAgs7VrMcwPETEPo4YpqIwYODYzMvmAlM0Uo1CJEqUl4fdqEXJOn57","keys":[{"to":"dev-web-a","enc":"BPtqoXmytWtj4QoAqKRK5iGjgPDhEJJ3nSJLazq_LDtRvj4VcHygAImV5vKsSX53TEw5pl8lmqCgwRWHqpRdugQ","wk":"OoJSbnGmu2vYoHWnx64C4MWNoj9h6VslmMfn2fARCsJjl2CFE7YGASqzOAbHgRIQ"},{"to":"dev-web-b","enc":"BAMxynugIVanWygyjGjwwRK6ntYUoDuyO-c4X6xQVSB0cKN5HheSvsi8jO_01bSoDCz3pVovbjWy2bL2_nKI9ew","wk":"Uvx2Hh3H5sFccWV3WKZeZz79AFz8-BZZEosLHNhW0nkdMDaRdRbJ3pJLPfsYRJoT"}]}}`

func makeSealedPayload(fromLen, fromKeyLen, nonceLen, keyCount int, ct string) string {
	keys := make([]map[string]string, keyCount)
	for i := 0; i < keyCount; i++ {
		keys[i] = map[string]string{
			"to":  fmt.Sprintf("dev-%02d", i),
			"enc": "encval",
			"wk":  "wkval",
		}
	}
	doc := map[string]any{
		"version": 2,
		"sealed": map[string]any{
			"v":       1,
			"from":    strings.Repeat("a", fromLen),
			"fromKey": strings.Repeat("b", fromKeyLen),
			"n":       strings.Repeat("c", nonceLen),
			"ct":      ct,
			"keys":    keys,
		},
	}
	b, _ := json.Marshal(doc)
	return string(b)
}

func TestCheckPayloadFormatVersion2(t *testing.T) {
	const maxV2 = 122880
	if !CheckPayload(2, validSealedPayload, maxV2) {
		t.Fatal("validSealedPayload rejected")
	}
	if !CheckPayload(2, makeSealedPayload(128, 128, 32, 1, "x"), maxV2) {
		t.Fatal("1-key boundary payload rejected")
	}
	if !CheckPayload(2, makeSealedPayload(128, 128, 32, 40, "x"), maxV2) {
		t.Fatal("40-key boundary payload rejected")
	}

	// Exact byte bound 122880 passes; 122881 fails.
	base := makeSealedPayload(9, 10, 10, 1, "")
	// Replace "ct":"" with filled ct to hit exact byte count.
	idx := strings.Index(base, `"ct":""`)
	if idx < 0 {
		t.Fatal("unexpected template")
	}
	fill := maxV2 - len(base)
	exact := makeSealedPayload(9, 10, 10, 1, strings.Repeat("d", fill))
	over := makeSealedPayload(9, 10, 10, 1, strings.Repeat("d", fill+1))
	if len(exact) != maxV2 || len(over) != maxV2+1 {
		t.Fatalf("unexpected lengths: exact=%d over=%d", len(exact), len(over))
	}
	if !CheckPayload(2, exact, maxV2) {
		t.Fatal("exact 122880-byte payload rejected")
	}
	if CheckPayload(2, over, maxV2) {
		t.Fatal("122881-byte payload accepted")
	}

	bad := []struct {
		name    string
		fv      int
		payload string
	}{
		{"invalid-utf8", 2, `{"version":2,"sealed":{"v":1,"from":"a","fromKey":"b","n":"c","ct":"` + string([]byte{0xff}) + `","keys":[{"to":"a","enc":"e","wk":"w"}]}}`},
		{"trailing-tokens", 2, validSealedPayload + ` {}`},
		{"outer-version-1", 2, strings.Replace(validSealedPayload, `"version":2`, `"version":1`, 1)},
		{"outer-version-string", 2, strings.Replace(validSealedPayload, `"version":2`, `"version":"2"`, 1)},
		{"outer-version-float", 2, strings.Replace(validSealedPayload, `"version":2`, `"version":2.0`, 1)},
		{"outer-version-missing", 2, `{"sealed":{"v":1,"from":"a","fromKey":"b","n":"c","ct":"d","keys":[{"to":"a","enc":"e","wk":"w"}]}}`},
		{"missing-sealed", 2, `{"version":2,"groups":{}}`},
		{"null-sealed", 2, `{"version":2,"sealed":null}`},
		{"array-sealed", 2, `{"version":2,"sealed":[]}`},
		{"box-v-0", 2, `{"version":2,"sealed":{"v":0,"from":"a","fromKey":"b","n":"c","ct":"d","keys":[{"to":"a","enc":"e","wk":"w"}]}}`},
		{"box-v-2", 2, `{"version":2,"sealed":{"v":2,"from":"a","fromKey":"b","n":"c","ct":"d","keys":[{"to":"a","enc":"e","wk":"w"}]}}`},
		{"box-v-string", 2, `{"version":2,"sealed":{"v":"1","from":"a","fromKey":"b","n":"c","ct":"d","keys":[{"to":"a","enc":"e","wk":"w"}]}}`},
		{"box-v-float", 2, `{"version":2,"sealed":{"v":1.0,"from":"a","fromKey":"b","n":"c","ct":"d","keys":[{"to":"a","enc":"e","wk":"w"}]}}`},
		{"empty-from", 2, makeSealedPayload(0, 10, 10, 1, "d")},
		{"from-129", 2, makeSealedPayload(129, 10, 10, 1, "d")},
		{"empty-fromKey", 2, makeSealedPayload(10, 0, 10, 1, "d")},
		{"fromKey-129", 2, makeSealedPayload(10, 129, 10, 1, "d")},
		{"empty-n", 2, makeSealedPayload(10, 10, 0, 1, "d")},
		{"n-33", 2, makeSealedPayload(10, 10, 33, 1, "d")},
		{"empty-ct", 2, makeSealedPayload(10, 10, 10, 1, "")},
		{"nonstring-ct", 2, `{"version":2,"sealed":{"v":1,"from":"a","fromKey":"b","n":"c","ct":123,"keys":[{"to":"a","enc":"e","wk":"w"}]}}`},
		{"empty-keys", 2, makeSealedPayload(10, 10, 10, 0, "d")},
		{"keys-41", 2, makeSealedPayload(10, 10, 10, 41, "d")},
		{"keys-null", 2, `{"version":2,"sealed":{"v":1,"from":"a","fromKey":"b","n":"c","ct":"d","keys":null}}`},
		{"key-entry-null", 2, `{"version":2,"sealed":{"v":1,"from":"a","fromKey":"b","n":"c","ct":"d","keys":[null]}}`},
		{"key-missing-to", 2, `{"version":2,"sealed":{"v":1,"from":"a","fromKey":"b","n":"c","ct":"d","keys":[{"to":"","enc":"e","wk":"w"}]}}`},
		{"key-missing-enc", 2, `{"version":2,"sealed":{"v":1,"from":"a","fromKey":"b","n":"c","ct":"d","keys":[{"to":"a","wk":"w"}]}}`},
		{"key-missing-wk", 2, `{"version":2,"sealed":{"v":1,"from":"a","fromKey":"b","n":"c","ct":"d","keys":[{"to":"a","enc":"e","wk":""}]}}`},
		{"fv-0", 0, `{"version":0,"groups":{}}`},
		{"fv-3", 3, `{"version":3,"groups":{}}`},
	}
	for _, c := range bad {
		if CheckPayload(c.fv, c.payload, maxV2) {
			t.Errorf("%s: unexpectedly accepted", c.name)
		}
	}
}

func TestStoreTransitionsOpacityMetasAndErase(t *testing.T) {
	dir := t.TempDir()
	now := time.Date(2026, 12, 2, 1, 2, 3, 0, time.UTC)
	st, err := Open(dir, func() time.Time { return now })
	if err != nil {
		t.Fatal(err)
	}

	v1Payload := `{"version":1,"groups":{"general":{"confirmDelete":true}}}`
	s1, err := st.Save("alice", "fms_win", 1, v1Payload)
	if err != nil || s1.Version != 1 || s1.FormatVersion != 1 {
		t.Fatalf("v1 save: %+v, err=%v", s1, err)
	}
	now = now.Add(time.Minute)
	s2, err := st.Save("alice", "fms_win", 2, validSealedPayload)
	if err != nil || s2.Version != 2 || s2.FormatVersion != 2 {
		t.Fatalf("v2 transition save: %+v, err=%v", s2, err)
	}
	now = now.Add(time.Minute)
	s3, err := st.Save("alice", "fms_win", 1, v1Payload)
	if err != nil || s3.Version != 3 || s3.FormatVersion != 1 {
		t.Fatalf("v1 transition save: %+v, err=%v", s3, err)
	}

	sWeb, err := st.Save("alice", "fms_web", 2, validSealedPayload)
	if err != nil || sWeb.Version != 1 || sWeb.FormatVersion != 2 {
		t.Fatalf("fms_web save: %+v, err=%v", sWeb, err)
	}
	if _, err := st.Save("bob", "fms_web", 2, validSealedPayload); err != nil {
		t.Fatal(err)
	}

	// String / GoString must never leak Payload.
	for _, rendered := range []string{sWeb.String(), fmt.Sprintf("%+v", sWeb), fmt.Sprintf("%#v", sWeb)} {
		if strings.Contains(rendered, "QUOgXAnd") || strings.Contains(rendered, "dev-web-a") {
			t.Fatalf("Standard formatted string leaked payload: %s", rendered)
		}
	}

	metas := st.Metas("alice")
	if len(metas) != 2 || metas[0].AppID != "fms_web" || metas[1].AppID != "fms_win" {
		t.Fatalf("Metas order/count mismatch: %+v", metas)
	}
	if metas[0].Bytes != len(validSealedPayload) || metas[0].FormatVersion != 2 || metas[0].Version != 1 {
		t.Fatalf("fms_web meta mismatch: %+v", metas[0])
	}

	reopened, err := Open(dir, nil)
	if err != nil {
		t.Fatal(err)
	}
	gotWeb, err := reopened.Get("alice", "fms_web")
	if err != nil || gotWeb.FormatVersion != 2 || gotWeb.Payload != validSealedPayload || gotWeb.Version != 1 {
		t.Fatalf("reopened fms_web mismatch: %+v, err=%v", gotWeb, err)
	}
	gotWin, err := reopened.Get("alice", "fms_win")
	if err != nil || gotWin.FormatVersion != 1 || gotWin.Payload != v1Payload || gotWin.Version != 3 {
		t.Fatalf("reopened fms_win mismatch: %+v, err=%v", gotWin, err)
	}

	removed, err := reopened.Erase("alice")
	if err != nil || removed != 2 {
		t.Fatalf("Erase(alice) = %d, err=%v", removed, err)
	}
	if _, err := reopened.Get("alice", "fms_web"); err != ErrNotFound {
		t.Fatalf("alice fms_web remained after Erase: %v", err)
	}
	if _, err := reopened.Get("alice", "fms_win"); err != ErrNotFound {
		t.Fatalf("alice fms_win remained after Erase: %v", err)
	}
	if _, err := reopened.Get("bob", "fms_web"); err != nil {
		t.Fatalf("bob fms_web removed by alice Erase: %v", err)
	}
}
