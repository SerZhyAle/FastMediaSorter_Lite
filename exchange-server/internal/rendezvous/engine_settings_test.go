package rendezvous_test

import (
	"encoding/json"
	"fmt"
	"os"
	"path/filepath"
	"strings"
	"testing"
	"time"

	"fms/exchange-server/internal/accounts"
	"fms/exchange-server/internal/settings"
	"fms/exchange-server/internal/testkit"
	"fms/exchange-server/internal/wire"
)

// Ticket L0296: the application settings standard of DEVICE-EXCHANGE 1.12 (items EN to EP) over TLS on
// loopback - the cases of the amendment's Conformance table a transcript cannot hold (8, 9, the bound of
// 5, the closed stream of item EO) and the feature of case 14.

const stdPayload = `{"version":1,"groups":{"appearance":{"theme":"dark"},"general":{"confirmDelete":true}}}`

const sealedWebPayload = `{"version":2,"sealed":{"v":1,"from":"dev-web-a","fromKey":"BLsFOv1iiyddXnNtzpqF050HBwJsqT9BPUwH2i4psj6SBifrMrw9lWXBWVgKQJ6vW3Tzp3men1CEdAzsmi1Gsh0","n":"-SJMObUTZpTYLhji","ct":"QUOgXAnd_fO2ZB7dE6GSmDNr9CFLS00tGhkAd0XxxlPEWFmpePG7WwDJkHFdAnIL2t9HshYDXYZqKbdCl1PhU2Ts46D-Yvg57xQAgs7VrMcwPETEPo4YpqIwYODYzMvmAlM0Uo1CJEqUl4fdqEXJOn57","keys":[{"to":"dev-web-a","enc":"BPtqoXmytWtj4QoAqKRK5iGjgPDhEJJ3nSJLazq_LDtRvj4VcHygAImV5vKsSX53TEw5pl8lmqCgwRWHqpRdugQ","wk":"OoJSbnGmu2vYoHWnx64C4MWNoj9h6VslmMfn2fARCsJjl2CFE7YGASqzOAbHgRIQ"},{"to":"dev-web-b","enc":"BAMxynugIVanWygyjGjwwRK6ntYUoDuyO-c4X6xQVSB0cKN5HheSvsi8jO_01bSoDCz3pVovbjWy2bL2_nKI9ew","wk":"Uvx2Hh3H5sFccWV3WKZeZz79AFz8-BZZEosLHNhW0nkdMDaRdRbJ3pJLPfsYRJoT"}]}}`

func settingsOpts(logins ...string) testkit.Options {
	o := looseOpts(logins...)
	o.Settings = true
	return o
}

func settingsSealedOpts(logins ...string) testkit.Options {
	o := settingsOpts(logins...)
	o.Sealed = true
	return o
}

func intOf(n int) *int       { return &n }
func strOf(s string) *string { return &s }

func saveStd(t *testing.T, ctl *testkit.Control, app, payload string) wire.Envelope {
	t.Helper()
	return saveStdV(t, ctl, app, 1, payload)
}

func saveStdV(t *testing.T, ctl *testkit.Control, app string, formatVersion int, payload string) wire.Envelope {
	t.Helper()
	ans, err := ctl.Request(&wire.SettingsSaveStandard{AppID: app, FormatVersion: intOf(formatVersion), SettingsPayload: strOf(payload)},
		3*time.Second, wire.TypeSettingsSaved, wire.TypeRefused)
	if err != nil {
		t.Fatal(err)
	}
	return ans
}

func savedVersion(t *testing.T, ans wire.Envelope) int64 {
	t.Helper()
	s, ok := ans.(*wire.SettingsSaved)
	if !ok {
		t.Fatalf("want settings_saved, got %+v", ans)
	}
	return s.Version
}

// TestSettingsFeatureIsListedOnlyWhenTheStoreExists is the server half of case 14: `settings` is in
// `welcome.features` exactly when the server keeps standards, and a server without them ignores the frames.
func TestSettingsFeatureIsListedOnlyWhenTheStoreExists(t *testing.T) {
	on := testkit.StartServer(t, settingsOpts("alice"))
	d := on.NewDevice("alice")
	if _, err := d.Enroll(); err != nil {
		t.Fatal(err)
	}
	_, w, err := d.Hello()
	if err != nil {
		t.Fatal(err)
	}
	if wl, ok := w.(*wire.Welcome); !ok || !strings.Contains(","+strings.Join(wl.Features, ",")+",", ",settings,") {
		t.Fatalf("a server with the store must list settings: %+v", w)
	}

	off := testkit.StartServer(t, looseOpts("alice"))
	o := off.NewDevice("alice")
	if _, err := o.Enroll(); err != nil {
		t.Fatal(err)
	}
	ctl, err := o.OnlineQuietly()
	if err != nil {
		t.Fatal(err)
	}
	if _, err := ctl.Request(&wire.SettingsGetStandard{AppID: "fms_win"}, 500*time.Millisecond, wire.TypeSettingsStandardPayload, wire.TypeRefused); err == nil {
		t.Fatal("a server without settings answered a settings frame")
	}
	if _, err := ctl.Request(&wire.Keepalive{}, 3*time.Second, wire.TypeKeepalive); err != nil {
		t.Fatalf("the ignored frame must leave the stream open: %v", err)
	}
}

// TestSettingsVersionSurvivesARestartAndTheAccountTakesItsStandards is cases 8 and 9.
func TestSettingsVersionSurvivesARestartAndTheAccountTakesItsStandards(t *testing.T) {
	env := testkit.StartServer(t, settingsOpts("alice", "bob"))
	d := env.NewDevice("alice")
	if _, err := d.Enroll(); err != nil {
		t.Fatal(err)
	}
	ctl, err := d.OnlineQuietly()
	if err != nil {
		t.Fatal(err)
	}
	if v := savedVersion(t, saveStd(t, ctl, "fms_win", stdPayload)); v != 1 {
		t.Fatalf("first save: version %d", v)
	}
	if v := savedVersion(t, saveStd(t, ctl, "fms_win", stdPayload)); v != 2 {
		t.Fatalf("second save: version %d", v)
	}
	ctl.Close()
	env.Stop()

	env2 := testkit.StartServer(t, func() testkit.Options { o := settingsOpts("alice", "bob"); o.DataDir = env.DataDir; return o }())
	d.Rebind(env2)
	ctl, err = d.OnlineQuietly()
	if err != nil {
		t.Fatal(err)
	}
	if v := savedVersion(t, saveStd(t, ctl, "fms_win", stdPayload)); v != 3 {
		t.Fatalf("the save after a restart: version %d, want 3", v)
	}
	ans, err := ctl.Request(&wire.SettingsGetStandard{AppID: "fms_win"}, 3*time.Second, wire.TypeSettingsStandardPayload, wire.TypeRefused)
	if err != nil {
		t.Fatal(err)
	}
	if p, ok := ans.(*wire.SettingsStandardPayload); !ok || p.SettingsPayload != stdPayload {
		t.Fatalf("the get after a restart: %+v", ans)
	}

	b := env2.NewDevice("bob")
	if _, err := b.Enroll(); err != nil {
		t.Fatal(err)
	}
	bc, err := b.OnlineQuietly()
	if err != nil {
		t.Fatal(err)
	}
	savedVersion(t, saveStd(t, bc, "fms_win", stdPayload))
	if err := env2.Ops.RemoveAccount("alice"); err != nil {
		t.Fatal(err)
	}
	if _, err := env2.Settings.Get("alice", "fms_win"); err != settings.ErrNotFound {
		t.Fatalf("a removed account kept its standard: %v", err)
	}
	if _, err := env2.Settings.Get("bob", "fms_win"); err != nil {
		t.Fatalf("another account's standard went with it: %v", err)
	}
	raw, err := os.ReadFile(filepath.Join(env2.DataDir, settings.File))
	if err != nil {
		t.Fatal(err)
	}
	if strings.Contains(string(raw), `"account": "alice"`) {
		t.Fatal("the removed account's standard is still on disk")
	}
}

// TestSettingsPayloadAboveTheBoundIsRefusedAndTheFrameFits is the bound of case 5: one byte above 65536 is
// invalid-payload, the frame that carries it is within the authenticated limit, and exactly 65536 is kept.
func TestSettingsPayloadAboveTheBoundIsRefusedAndTheFrameFits(t *testing.T) {
	env := testkit.StartServer(t, settingsOpts("alice"))
	d := env.NewDevice("alice")
	if _, err := d.Enroll(); err != nil {
		t.Fatal(err)
	}
	ctl, err := d.OnlineQuietly()
	if err != nil {
		t.Fatal(err)
	}
	head, tail := `{"version":1,"groups":{"general":{"k":"`, `"}}}`
	fill := wire.MaxSettingsPayload - len(head) - len(tail)
	exact := head + strings.Repeat("a", fill) + tail
	over := head + strings.Repeat("a", fill+1) + tail
	if _, err := wire.Frame(&wire.SettingsSaveStandard{AppID: "fms_win", FormatVersion: intOf(1), SettingsPayload: strOf(over)}); err != nil {
		t.Fatalf("the frame of an oversize payload must fit item T: %v", err)
	}
	refusedWith(t, saveStd(t, ctl, "fms_win", over), wire.ReasonInvalidPayload)
	if v := savedVersion(t, saveStd(t, ctl, "fms_win", exact)); v != 1 {
		t.Fatalf("a payload of exactly 65536 bytes: version %d", v)
	}
}

// TestSettingsFrameWithoutARequiredMemberClosesTheStream is item EO: a frame that lacks a required member
// or gives one the wrong type is invalid, closed with no refusal.
func TestSettingsFrameWithoutARequiredMemberClosesTheStream(t *testing.T) {
	env := testkit.StartServer(t, settingsOpts("alice"))
	d := env.NewDevice("alice")
	if _, err := d.Enroll(); err != nil {
		t.Fatal(err)
	}
	for _, body := range []string{
		`{"schemaVersion":2,"type":"settings_save_standard","appId":"fms_win","settingsPayload":"{}"}`,
		`{"schemaVersion":2,"type":"settings_save_standard","appId":"fms_win","formatVersion":1}`,
		`{"schemaVersion":2,"type":"settings_save_standard","appId":"fms_win","formatVersion":"1","settingsPayload":"{}"}`,
		`{"schemaVersion":2,"type":"settings_get_standard"}`,
	} {
		ctl, err := d.OnlineQuietly()
		if err != nil {
			t.Fatal(err)
		}
		if err := ctl.Conn.SendRaw(testkit.RawFrame(body)); err != nil {
			t.Fatal(err)
		}
		select {
		case <-ctl.Closed():
		case <-time.After(3 * time.Second):
			t.Fatalf("%s: the stream must be closed", body)
		}
		if ans, err := ctl.Await(0, wire.TypeRefused); err == nil {
			t.Fatalf("%s: a malformed frame is closed with no answer, got %+v", body, ans)
		}
	}
}

// TestSettingsStoreCheckPayload holds the shape check of item EO without a server.
func TestSettingsStoreCheckPayload(t *testing.T) {
	for _, c := range []struct {
		payload string
		want    bool
	}{
		{stdPayload, true},
		{`{"version":1,"groups":{}}`, true},
		{` {"version":1,"groups":{"a":{}}} `, true},
		{`{"version":2,"groups":{}}`, false},
		{`{"version":"1","groups":{}}`, false},
		{`{"version":1.0,"groups":{}}`, false},
		{`{"version":1,"groups":[]}`, false},
		{`{"version":1,"groups":{"a":[]}}`, false},
		{`{"version":1,"groups":{"a":null}}`, false},
		{`{"version":1,"groups":{}} {}`, false},
		{`null`, false},
		{``, false},
		{`{"groups":{}}`, false},
	} {
		if got := settings.CheckPayload(1, c.payload, wire.MaxSettingsPayload); got != c.want {
			t.Errorf("%q: %v, want %v", c.payload, got, c.want)
		}
	}
}

func hasFeature(features []string, target string) bool {
	for _, f := range features {
		if f == target {
			return true
		}
	}
	return false
}

// TestSettingsSealedFeatureIsListedOnlyWithSettingsAndSealed verifies item HA feature advertisement:
// `settings-sealed` appears in `enrolled.features` and `welcome.features` only when both `settings`
// and `sealed` are listed, and formatVersion 2 is refused `version-incompatible` without `sealed`.
func TestSettingsSealedFeatureIsListedOnlyWithSettingsAndSealed(t *testing.T) {
	cases := []struct {
		name               string
		settings, sealed   bool
		wantSettings       bool
		wantSealed         bool
		wantSettingsSealed bool
	}{
		{"neither", false, false, false, false, false},
		{"settings-only", true, false, true, false, false},
		{"sealed-only", false, true, false, true, false},
		{"both", true, true, true, true, true},
	}
	for _, tc := range cases {
		t.Run(tc.name, func(t *testing.T) {
			o := looseOpts("alice")
			o.Settings = tc.settings
			o.Sealed = tc.sealed
			env := testkit.StartServer(t, o)
			d := env.NewDevice("alice")
			en := mustEnroll(t, d)
			if hasFeature(en.Features, wire.FeatureSettings) != tc.wantSettings ||
				hasFeature(en.Features, wire.FeatureSealed) != tc.wantSealed ||
				hasFeature(en.Features, wire.FeatureSettingsSealed) != tc.wantSettingsSealed {
				t.Fatalf("enrolled features %v mismatch for (%v,%v)", en.Features, tc.settings, tc.sealed)
			}
			conn, w, err := d.Hello()
			if err != nil || conn == nil {
				t.Fatalf("hello: %v", err)
			}
			defer conn.Close()
			wl, ok := w.(*wire.Welcome)
			if !ok {
				t.Fatalf("want welcome, got %T", w)
			}
			if hasFeature(wl.Features, wire.FeatureSettings) != tc.wantSettings ||
				hasFeature(wl.Features, wire.FeatureSealed) != tc.wantSealed ||
				hasFeature(wl.Features, wire.FeatureSettingsSealed) != tc.wantSettingsSealed {
				t.Fatalf("welcome features %v mismatch for (%v,%v)", wl.Features, tc.settings, tc.sealed)
			}
			if tc.settings && !tc.sealed {
				ctl, err := d.OnlineQuietly()
				if err != nil {
					t.Fatal(err)
				}
				refusedWith(t, saveStdV(t, ctl, "fms_win", 2, sealedWebPayload), wire.ReasonVersionIncompatible)
			}
		})
	}
}

// TestSettingsSealedWebRoundTripCheckOrderAndBounds covers DEVICE-EXCHANGE 1.28 items GY, GZ, HA and
// conformance cases 15-18 over real TLS.
func TestSettingsSealedWebRoundTripCheckOrderAndBounds(t *testing.T) {
	env := testkit.StartServer(t, settingsSealedOpts("alice"))
	if _, _, err := env.Ops.AddAccountKind("visitor", testkit.TestPassword, accounts.KindGuest); err != nil {
		t.Fatal(err)
	}

	webA := env.NewDevice("alice")
	webA.Product = "fms-web"
	if _, err := webA.Enroll(); err != nil {
		t.Fatal(err)
	}
	ctlA, err := webA.OnlineQuietly()
	if err != nil {
		t.Fatal(err)
	}

	webB := env.NewDevice("alice")
	webB.Product = "fms-web"
	if _, err := webB.Enroll(); err != nil {
		t.Fatal(err)
	}
	ctlB, err := webB.OnlineQuietly()
	if err != nil {
		t.Fatal(err)
	}

	// Case 15: save formatVersion 2 for fms_web and read exact payload back from second device.
	if v := savedVersion(t, saveStdV(t, ctlA, "fms_web", 2, sealedWebPayload)); v != 1 {
		t.Fatalf("first v2 save: version %d, want 1", v)
	}
	ans, err := ctlB.Request(&wire.SettingsGetStandard{AppID: "fms_web"}, 3*time.Second, wire.TypeSettingsStandardPayload, wire.TypeRefused)
	if err != nil {
		t.Fatal(err)
	}
	if p, ok := ans.(*wire.SettingsStandardPayload); !ok || p.FormatVersion != 2 || p.SettingsPayload != sealedWebPayload || p.AppID != "fms_web" {
		t.Fatalf("get after v2 save: %+v", ans)
	}

	// Case 16: fms_web sending formatVersion 1 is refused version-incompatible without changing stored standard.
	refusedWith(t, saveStdV(t, ctlA, "fms_web", 1, stdPayload), wire.ReasonVersionIncompatible)

	// Deterministic check order step 2 before step 3: wrong appId with unsupported formatVersion -> app-id-mismatch.
	refusedWith(t, saveStdV(t, ctlA, "fms_win", 99, sealedWebPayload), wire.ReasonAppIDMismatch)

	// Deterministic check order step 1 before step 2: guest with wrong appId & formatVersion -> not-permitted.
	guest := env.NewDevice("visitor")
	guest.Product = "fms-web"
	if _, err := guest.Enroll(); err != nil {
		t.Fatal(err)
	}
	ctlGuest, err := guest.OnlineQuietly()
	if err != nil {
		t.Fatal(err)
	}
	refusedWith(t, saveStdV(t, ctlGuest, "unknown_app", 99, "[]"), wire.ReasonNotPermitted)
	gGet, err := ctlGuest.Request(&wire.SettingsGetStandard{AppID: "fms_web"}, 3*time.Second, wire.TypeSettingsStandardPayload, wire.TypeRefused)
	if err != nil {
		t.Fatal(err)
	}
	refusedWith(t, gGet, wire.ReasonNotPermitted)

	// Case 17: invalid-payload for malformed sealed wrapper, empty keys, 41 keys, overlong fields, > 122880 bytes.
	makeV2 := func(from, fromKey, nonce, ct string, keyCount int) string {
		keys := make([]map[string]string, keyCount)
		for i := 0; i < keyCount; i++ {
			keys[i] = map[string]string{"to": fmt.Sprintf("d-%02d", i), "enc": "e", "wk": "w"}
		}
		b, _ := json.Marshal(map[string]any{
			"version": 2,
			"sealed": map[string]any{
				"v": 1, "from": from, "fromKey": fromKey, "n": nonce, "ct": ct, "keys": keys,
			},
		})
		return string(b)
	}
	baseV2 := makeV2("dev-web-a", "fk", "nn", "", 1)
	fill := wire.MaxSettingsPayloadSealed - len(baseV2)
	exactV2 := makeV2("dev-web-a", "fk", "nn", strings.Repeat("d", fill), 1)
	overV2 := makeV2("dev-web-a", "fk", "nn", strings.Repeat("d", fill+1), 1)

	for _, bad := range []string{
		`{"version":1,"sealed":{}}`,
		`{"version":2,"groups":{}}`,
		`{"version":2,"sealed":{"v":1,"from":"dev-web-a","fromKey":"fk","n":"nn","ct":"x","keys":[]}}`,
		makeV2("dev-web-a", "fk", "nn", "x", 41),
		makeV2(strings.Repeat("a", 129), "fk", "nn", "x", 1),
		makeV2("dev-web-a", strings.Repeat("b", 129), "nn", "x", 1),
		makeV2("dev-web-a", "fk", strings.Repeat("c", 33), "x", 1),
		overV2,
	} {
		refusedWith(t, saveStdV(t, ctlA, "fms_web", 2, bad), wire.ReasonInvalidPayload)
	}

	// Stored v1 standard stayed intact across all refusals.
	ans, err = ctlA.Request(&wire.SettingsGetStandard{AppID: "fms_web"}, 3*time.Second, wire.TypeSettingsStandardPayload, wire.TypeRefused)
	if err != nil {
		t.Fatal(err)
	}
	if p, ok := ans.(*wire.SettingsStandardPayload); !ok || p.SettingsPayload != sealedWebPayload {
		t.Fatalf("refusals altered stored payload: %+v", ans)
	}

	// Exact 122880-byte sealed payload succeeds and increments version to 2.
	if v := savedVersion(t, saveStdV(t, ctlA, "fms_web", 2, exactV2)); v != 2 {
		t.Fatalf("exact 122880-byte v2 save: version %d, want 2", v)
	}

	// Server logs never carry settingsPayload or box bytes (item HA / conformance case 19).
	for _, line := range env.Log.Lines() {
		if strings.Contains(line, "QUOgXAnd") || strings.Contains(line, "BLsFOv1iiydd") || strings.Contains(line, "BPtqoXmytWtj") {
			t.Fatalf("server log leaked formatVersion 2 payload/box bytes: %s", line)
		}
	}
}

// TestSettingsSealedTransitionErasureAndOperatorOpacity covers monotonic version transitions between
// formatVersion 1 and 2, operator metadata opacity, and erasure of both formats on guest downgrade and
// account deletion (conformance case 19).
func TestSettingsSealedTransitionErasureAndOperatorOpacity(t *testing.T) {
	env := testkit.StartServer(t, settingsSealedOpts("alice", "bob"))
	win := env.NewDevice("alice")
	if _, err := win.Enroll(); err != nil {
		t.Fatal(err)
	}
	ctlWin, err := win.OnlineQuietly()
	if err != nil {
		t.Fatal(err)
	}

	web := env.NewDevice("alice")
	web.Product = "fms-web"
	if _, err := web.Enroll(); err != nil {
		t.Fatal(err)
	}
	ctlWeb, err := web.OnlineQuietly()
	if err != nil {
		t.Fatal(err)
	}

	bobWeb := env.NewDevice("bob")
	bobWeb.Product = "fms-web"
	if _, err := bobWeb.Enroll(); err != nil {
		t.Fatal(err)
	}
	ctlBob, err := bobWeb.OnlineQuietly()
	if err != nil {
		t.Fatal(err)
	}

	// Monotonic counter across v1 -> v2 -> v1 for native fms_win.
	if v := savedVersion(t, saveStdV(t, ctlWin, "fms_win", 1, stdPayload)); v != 1 {
		t.Fatalf("native v1 save: %d", v)
	}
	if v := savedVersion(t, saveStdV(t, ctlWin, "fms_win", 2, sealedWebPayload)); v != 2 {
		t.Fatalf("native v2 transition: %d", v)
	}
	if v := savedVersion(t, saveStdV(t, ctlWin, "fms_win", 1, stdPayload)); v != 3 {
		t.Fatalf("native v1 transition: %d", v)
	}
	if v := savedVersion(t, saveStdV(t, ctlWeb, "fms_web", 2, sealedWebPayload)); v != 1 {
		t.Fatalf("web v2 save: %d", v)
	}
	if v := savedVersion(t, saveStdV(t, ctlBob, "fms_web", 2, sealedWebPayload)); v != 1 {
		t.Fatalf("bob web v2 save: %d", v)
	}

	// Operator diagnostics expose only metadata, never payload/box bytes.
	views, err := env.Ops.ListSettingsStandards("alice")
	if err != nil || len(views) != 2 {
		t.Fatalf("ListSettingsStandards(alice): %+v, err=%v", views, err)
	}
	viewJSON, _ := json.Marshal(views)
	if strings.Contains(string(viewJSON), "QUOgXAnd") || strings.Contains(string(viewJSON), "confirmDelete") {
		t.Fatalf("operator metadata leaked payload: %s", viewJSON)
	}
	if st, err := env.Settings.Get("alice", "fms_web"); err != nil || strings.Contains(fmt.Sprintf("%+v", st), "QUOgXAnd") {
		t.Fatalf("Standard String/GoString leaked payload or missing: err=%v", err)
	}

	// Downgrade to guest erases both v1 and v2 standards for alice, leaving bob intact.
	if changed, err := env.Ops.SetKind("alice", accounts.KindGuest); err != nil || !changed {
		t.Fatalf("SetKind(guest): changed=%v err=%v", changed, err)
	}
	if _, err := env.Settings.Get("alice", "fms_win"); err != settings.ErrNotFound {
		t.Fatalf("alice fms_win remained after guest downgrade: %v", err)
	}
	if _, err := env.Settings.Get("alice", "fms_web"); err != settings.ErrNotFound {
		t.Fatalf("alice fms_web remained after guest downgrade: %v", err)
	}
	if _, err := env.Settings.Get("bob", "fms_web"); err != nil {
		t.Fatalf("bob fms_web lost on alice guest downgrade: %v", err)
	}

	// Promote back to member, save both v1 and v2, then remove account -> both erased in memory & on disk.
	if changed, err := env.Ops.SetKind("alice", accounts.KindMember); err != nil || !changed {
		t.Fatalf("SetKind(member): changed=%v err=%v", changed, err)
	}
	if v := savedVersion(t, saveStdV(t, ctlWin, "fms_win", 1, stdPayload)); v != 1 {
		t.Fatalf("native v1 after re-promote: %d", v)
	}
	if v := savedVersion(t, saveStdV(t, ctlWeb, "fms_web", 2, sealedWebPayload)); v != 1 {
		t.Fatalf("web v2 after re-promote: %d", v)
	}
	if err := env.Ops.RemoveAccount("alice"); err != nil {
		t.Fatalf("RemoveAccount(alice): %v", err)
	}
	if _, err := env.Settings.Get("alice", "fms_win"); err != settings.ErrNotFound {
		t.Fatalf("alice fms_win remained after RemoveAccount: %v", err)
	}
	if _, err := env.Settings.Get("alice", "fms_web"); err != settings.ErrNotFound {
		t.Fatalf("alice fms_web remained after RemoveAccount: %v", err)
	}
	raw, err := os.ReadFile(filepath.Join(env.DataDir, settings.File))
	if err != nil {
		t.Fatal(err)
	}
	if strings.Contains(string(raw), `"account": "alice"`) {
		t.Fatal("removed account standards remained on disk")
	}
	if _, err := env.Settings.Get("bob", "fms_web"); err != nil {
		t.Fatalf("bob fms_web lost on alice RemoveAccount: %v", err)
	}
}

// TestSettingsConformanceCase4AppIdMismatch covers SETTINGS-STANDARD-2026-11-12 conformance case 4:
// an unregistered appId, an appId belonging to another product, or a device whose product has no
// registered appId (fms-wear) is refused app-id-mismatch on both save and get, storing nothing.
func TestSettingsConformanceCase4AppIdMismatch(t *testing.T) {
	env := testkit.StartServer(t, settingsOpts("alice"))
	win := env.NewDevice("alice")
	win.Product = "fms-windows"
	if _, err := win.Enroll(); err != nil {
		t.Fatal(err)
	}
	ctlWin, err := win.OnlineQuietly()
	if err != nil {
		t.Fatal(err)
	}

	for _, badApp := range []string{"fms_a", "unknown_app"} {
		refusedWith(t, saveStd(t, ctlWin, badApp, stdPayload), wire.ReasonAppIDMismatch)
		ans, err := ctlWin.Request(&wire.SettingsGetStandard{AppID: badApp}, 3*time.Second, wire.TypeSettingsStandardPayload, wire.TypeRefused)
		if err != nil {
			t.Fatal(err)
		}
		refusedWith(t, ans, wire.ReasonAppIDMismatch)
	}

	wear := env.NewDevice("alice")
	wear.Product = "fms-wear"
	if _, err := wear.Enroll(); err != nil {
		t.Fatal(err)
	}
	ctlWear, err := wear.OnlineQuietly()
	if err != nil {
		t.Fatal(err)
	}
	refusedWith(t, saveStd(t, ctlWear, "fms_win", stdPayload), wire.ReasonAppIDMismatch)
	ans, err := ctlWear.Request(&wire.SettingsGetStandard{AppID: "fms_win"}, 3*time.Second, wire.TypeSettingsStandardPayload, wire.TypeRefused)
	if err != nil {
		t.Fatal(err)
	}
	refusedWith(t, ans, wire.ReasonAppIDMismatch)

	for _, app := range []string{"fms_win", "fms_a"} {
		if _, err := env.Settings.Get("alice", app); err != settings.ErrNotFound {
			t.Fatalf("app-id-mismatch stored a standard for %s: %v", app, err)
		}
	}
}

// TestSettingsConformanceCase5InvalidPayloadOnWire covers SETTINGS-STANDARD-2026-11-12 conformance case 5
// over real TLS: non-object, version mismatch, missing groups, non-object group, and >65536 bytes are
// refused invalid-payload while staying within the 262144-byte frame limit and leaving the stored standard
// and its version untouched.
func TestSettingsConformanceCase5InvalidPayloadOnWire(t *testing.T) {
	env := testkit.StartServer(t, settingsOpts("alice"))
	d := env.NewDevice("alice")
	if _, err := d.Enroll(); err != nil {
		t.Fatal(err)
	}
	ctl, err := d.OnlineQuietly()
	if err != nil {
		t.Fatal(err)
	}
	if v := savedVersion(t, saveStd(t, ctl, "fms_win", stdPayload)); v != 1 {
		t.Fatalf("baseline save: version %d, want 1", v)
	}

	head, tail := `{"version":1,"groups":{"general":{"k":"`, `"}}}`
	over := head + strings.Repeat("a", wire.MaxSettingsPayload-len(head)-len(tail)+1) + tail
	frame, err := wire.Frame(&wire.SettingsSaveStandard{AppID: "fms_win", FormatVersion: intOf(1), SettingsPayload: strOf(over)})
	if err != nil || len(frame)-4 > wire.MaxFrameAuth {
		t.Fatalf("oversize payload frame must fit 262144-byte frame limit: len=%d err=%v", len(frame), err)
	}

	for _, bad := range []string{
		`[1,2]`,
		`{"version":2,"groups":{}}`,
		`{"version":1}`,
		`{"version":1,"groups":[]}`,
		`{"version":1,"groups":{"general":1}}`,
		over,
	} {
		refusedWith(t, saveStd(t, ctl, "fms_win", bad), wire.ReasonInvalidPayload)
	}

	ans, err := ctl.Request(&wire.SettingsGetStandard{AppID: "fms_win"}, 3*time.Second, wire.TypeSettingsStandardPayload, wire.TypeRefused)
	if err != nil {
		t.Fatal(err)
	}
	if p, ok := ans.(*wire.SettingsStandardPayload); !ok || p.SettingsPayload != stdPayload {
		t.Fatalf("invalid-payload refusals altered stored standard: %+v", ans)
	}
	if v := savedVersion(t, saveStd(t, ctl, "fms_win", `{"version":1,"groups":{}}`)); v != 2 {
		t.Fatalf("next accepted save after refusals: version %d, want 2", v)
	}
}

// TestSettingsConformanceCase6AccountAndAppIdIsolation covers SETTINGS-STANDARD-2026-11-12 conformance case 6:
// one account never reads another's standard, and two appId values of one account keep independent standards
// and independent version counters.
func TestSettingsConformanceCase6AccountAndAppIdIsolation(t *testing.T) {
	env := testkit.StartServer(t, settingsOpts("alice", "bob"))

	aliceWin := env.NewDevice("alice")
	aliceWin.Product = "fms-windows"
	if _, err := aliceWin.Enroll(); err != nil {
		t.Fatal(err)
	}
	ctlAliceWin, err := aliceWin.OnlineQuietly()
	if err != nil {
		t.Fatal(err)
	}

	aliceAndroid := env.NewDevice("alice")
	aliceAndroid.Product = "fms-android"
	if _, err := aliceAndroid.Enroll(); err != nil {
		t.Fatal(err)
	}
	ctlAliceAndroid, err := aliceAndroid.OnlineQuietly()
	if err != nil {
		t.Fatal(err)
	}

	bobWin := env.NewDevice("bob")
	bobWin.Product = "fms-windows"
	if _, err := bobWin.Enroll(); err != nil {
		t.Fatal(err)
	}
	ctlBobWin, err := bobWin.OnlineQuietly()
	if err != nil {
		t.Fatal(err)
	}

	aliceWinPayload := `{"version":1,"groups":{"general":{"owner":"alice-win"}}}`
	aliceAndroidPayload := `{"version":1,"groups":{"general":{"owner":"alice-android"}}}`
	bobWinPayload := `{"version":1,"groups":{"general":{"owner":"bob-win"}}}`

	if v := savedVersion(t, saveStd(t, ctlAliceWin, "fms_win", stdPayload)); v != 1 {
		t.Fatalf("alice fms_win v1: %d", v)
	}
	if v := savedVersion(t, saveStd(t, ctlAliceWin, "fms_win", aliceWinPayload)); v != 2 {
		t.Fatalf("alice fms_win v2: %d", v)
	}

	// Bob does not see Alice's fms_win standard.
	ans, err := ctlBobWin.Request(&wire.SettingsGetStandard{AppID: "fms_win"}, 3*time.Second, wire.TypeSettingsStandardPayload, wire.TypeRefused)
	if err != nil {
		t.Fatal(err)
	}
	refusedWith(t, ans, wire.ReasonNotFound)

	// Alice's Android appId does not see Alice's Windows appId.
	ans, err = ctlAliceAndroid.Request(&wire.SettingsGetStandard{AppID: "fms_a"}, 3*time.Second, wire.TypeSettingsStandardPayload, wire.TypeRefused)
	if err != nil {
		t.Fatal(err)
	}
	refusedWith(t, ans, wire.ReasonNotFound)

	// Each pair has its own counter starting at 1 and keeps its own payload.
	if v := savedVersion(t, saveStd(t, ctlBobWin, "fms_win", bobWinPayload)); v != 1 {
		t.Fatalf("bob fms_win version %d, want 1", v)
	}
	if v := savedVersion(t, saveStd(t, ctlAliceAndroid, "fms_a", aliceAndroidPayload)); v != 1 {
		t.Fatalf("alice fms_a version %d, want 1", v)
	}

	for _, check := range []struct {
		name string
		ctl  *testkit.Control
		app  string
		want string
	}{
		{"alice-win", ctlAliceWin, "fms_win", aliceWinPayload},
		{"alice-android", ctlAliceAndroid, "fms_a", aliceAndroidPayload},
		{"bob-win", ctlBobWin, "fms_win", bobWinPayload},
	} {
		got, err := check.ctl.Request(&wire.SettingsGetStandard{AppID: check.app}, 3*time.Second, wire.TypeSettingsStandardPayload, wire.TypeRefused)
		if err != nil {
			t.Fatalf("%s: %v", check.name, err)
		}
		if p, ok := got.(*wire.SettingsStandardPayload); !ok || p.SettingsPayload != check.want || p.AppID != check.app {
			t.Fatalf("%s: got %+v, want %s", check.name, got, check.want)
		}
	}
}

// TestSettingsConformanceCase7GuestRefusedBeforeOtherChecks covers SETTINGS-STANDARD-2026-11-12 conformance case 7
// on formatVersion 1: a guest account is refused not-permitted on both save and get before appId, formatVersion,
// and payload checks, and nothing is stored.
func TestSettingsConformanceCase7GuestRefusedBeforeOtherChecks(t *testing.T) {
	env := testkit.StartServer(t, settingsOpts("alice"))
	if _, _, err := env.Ops.AddAccountKind("visitor", testkit.TestPassword, accounts.KindGuest); err != nil {
		t.Fatal(err)
	}
	g := env.NewDevice("visitor")
	g.Product = "fms-windows"
	if _, err := g.Enroll(); err != nil {
		t.Fatal(err)
	}
	ctl, err := g.OnlineQuietly()
	if err != nil {
		t.Fatal(err)
	}
	refusedWith(t, saveStdV(t, ctl, "unknown_app", 99, "[]"), wire.ReasonNotPermitted)
	refusedWith(t, saveStd(t, ctl, "fms_win", stdPayload), wire.ReasonNotPermitted)
	ans, err := ctl.Request(&wire.SettingsGetStandard{AppID: "fms_win"}, 3*time.Second, wire.TypeSettingsStandardPayload, wire.TypeRefused)
	if err != nil {
		t.Fatal(err)
	}
	refusedWith(t, ans, wire.ReasonNotPermitted)
	if _, err := env.Settings.Get("visitor", "fms_win"); err != settings.ErrNotFound {
		t.Fatalf("guest stored a settings standard: %v", err)
	}
}

// TestSettingsConformanceCase8And9RestartAndHolderAccountDelete covers cases 8 and 9 including
// RFC 3339 UTC updatedAt, unchanged version across a refused save and server restart, and holder-initiated
// account-delete (item AU) erasing both formatVersion 1 and formatVersion 2 standards.
func TestSettingsConformanceCase8And9RestartAndHolderAccountDelete(t *testing.T) {
	env := testkit.StartServer(t, settingsSealedOpts("alice", "bob"))
	win := env.NewDevice("alice")
	if _, err := win.Enroll(); err != nil {
		t.Fatal(err)
	}
	ctlWin, err := win.OnlineQuietly()
	if err != nil {
		t.Fatal(err)
	}
	saved1 := saveStd(t, ctlWin, "fms_win", stdPayload)
	s1, ok := saved1.(*wire.SettingsSaved)
	if !ok || s1.Version != 1 {
		t.Fatalf("first save: %+v", saved1)
	}
	if ts, err := time.Parse(time.RFC3339, s1.UpdatedAt); err != nil || !strings.HasSuffix(s1.UpdatedAt, "Z") {
		t.Fatalf("updatedAt must be RFC 3339 UTC, got %q (ts=%v err=%v)", s1.UpdatedAt, ts, err)
	}
	refusedWith(t, saveStdV(t, ctlWin, "fms_win", 99, stdPayload), wire.ReasonVersionIncompatible)
	if v := savedVersion(t, saveStd(t, ctlWin, "fms_win", stdPayload)); v != 2 {
		t.Fatalf("second save after refusal: version %d, want 2", v)
	}
	ctlWin.Close()
	env.Stop()

	env2 := testkit.StartServer(t, func() testkit.Options { o := settingsSealedOpts("alice", "bob"); o.DataDir = env.DataDir; return o }())
	win.Rebind(env2)
	ctlWin, err = win.OnlineQuietly()
	if err != nil {
		t.Fatal(err)
	}
	if v := savedVersion(t, saveStd(t, ctlWin, "fms_win", stdPayload)); v != 3 {
		t.Fatalf("third save after restart: version %d, want 3", v)
	}
	web := env2.NewDevice("alice")
	web.Product = "fms-web"
	if _, err := web.Enroll(); err != nil {
		t.Fatal(err)
	}
	ctlWeb, err := web.OnlineQuietly()
	if err != nil {
		t.Fatal(err)
	}
	if v := savedVersion(t, saveStdV(t, ctlWeb, "fms_web", 2, sealedWebPayload)); v != 1 {
		t.Fatalf("alice fms_web v2 save: %d", v)
	}
	bob := env2.NewDevice("bob")
	if _, err := bob.Enroll(); err != nil {
		t.Fatal(err)
	}
	ctlBob, err := bob.OnlineQuietly()
	if err != nil {
		t.Fatal(err)
	}
	if v := savedVersion(t, saveStd(t, ctlBob, "fms_win", stdPayload)); v != 1 {
		t.Fatalf("bob fms_win save: %d", v)
	}

	delReply, err := ctlWin.Request(&wire.AccountDelete{Password: testkit.TestPassword}, 5*time.Second, wire.TypeAccountDeleted, wire.TypeRefused)
	if err != nil {
		t.Fatal(err)
	}
	if _, ok := delReply.(*wire.AccountDeleted); !ok {
		t.Fatalf("holder account-delete: got %+v, want account-deleted", delReply)
	}
	for _, app := range []string{"fms_win", "fms_web"} {
		if _, err := env2.Settings.Get("alice", app); err != settings.ErrNotFound {
			t.Fatalf("holder account-delete left alice %s standard: %v", app, err)
		}
	}
	raw, err := os.ReadFile(filepath.Join(env2.DataDir, settings.File))
	if err != nil {
		t.Fatal(err)
	}
	if strings.Contains(string(raw), `"account": "alice"`) {
		t.Fatal("holder account-delete left alice standard on disk")
	}
	if _, err := env2.Settings.Get("bob", "fms_win"); err != nil {
		t.Fatalf("bob standard lost on alice holder account-delete: %v", err)
	}
}

// TestSettingsConformanceCase14FeatureAdvertisementAndIgnore covers SETTINGS-STANDARD-2026-11-12 conformance case 14
// on the server side: both enrolled.features and welcome.features advertise settings iff enabled, and a server
// without settings silently ignores both settings_save_standard and settings_get_standard while keeping the stream open.
func TestSettingsConformanceCase14FeatureAdvertisementAndIgnore(t *testing.T) {
	on := testkit.StartServer(t, settingsOpts("alice"))
	dOn := on.NewDevice("alice")
	enOn := mustEnroll(t, dOn)
	if !hasFeature(enOn.Features, wire.FeatureSettings) {
		t.Fatalf("enrolled.features must list settings when enabled: %v", enOn.Features)
	}
	cOn, wOn, err := dOn.Hello()
	if err != nil || cOn == nil {
		t.Fatalf("hello: %v", err)
	}
	defer cOn.Close()
	if wl, ok := wOn.(*wire.Welcome); !ok || !hasFeature(wl.Features, wire.FeatureSettings) {
		t.Fatalf("welcome.features must list settings when enabled: %+v", wOn)
	}

	off := testkit.StartServer(t, looseOpts("alice"))
	dOff := off.NewDevice("alice")
	enOff := mustEnroll(t, dOff)
	if hasFeature(enOff.Features, wire.FeatureSettings) {
		t.Fatalf("enrolled.features must omit settings when disabled: %v", enOff.Features)
	}
	cOff, wOff, err := dOff.Hello()
	if err != nil || cOff == nil {
		t.Fatalf("hello off: %v", err)
	}
	defer cOff.Close()
	if wl, ok := wOff.(*wire.Welcome); !ok || hasFeature(wl.Features, wire.FeatureSettings) {
		t.Fatalf("welcome.features must omit settings when disabled: %+v", wOff)
	}
	ctlOff, err := dOff.OnlineQuietly()
	if err != nil {
		t.Fatal(err)
	}
	if _, err := ctlOff.Request(&wire.SettingsSaveStandard{AppID: "fms_win", FormatVersion: intOf(1), SettingsPayload: strOf(stdPayload)},
		300*time.Millisecond, wire.TypeSettingsSaved, wire.TypeRefused); err == nil {
		t.Fatal("server without settings answered settings_save_standard")
	}
	if _, err := ctlOff.Request(&wire.Keepalive{}, 3*time.Second, wire.TypeKeepalive); err != nil {
		t.Fatalf("stream closed after ignored settings_save_standard: %v", err)
	}
	if _, err := ctlOff.Request(&wire.SettingsGetStandard{AppID: "fms_win"},
		300*time.Millisecond, wire.TypeSettingsStandardPayload, wire.TypeRefused); err == nil {
		t.Fatal("server without settings answered settings_get_standard")
	}
	if _, err := ctlOff.Request(&wire.Keepalive{}, 3*time.Second, wire.TypeKeepalive); err != nil {
		t.Fatalf("stream closed after ignored settings_get_standard: %v", err)
	}
}
