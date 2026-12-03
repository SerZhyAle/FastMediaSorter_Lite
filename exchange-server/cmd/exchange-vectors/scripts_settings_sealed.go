package main

import (
	"encoding/json"
	"fmt"

	"fms/exchange-server/internal/testkit"
	"fms/exchange-server/internal/wire"
)

// The sealed application settings standard transcript of DEVICE-EXCHANGE 1.28 (section 52, items GY to HC,
// ticket FMSWIN-0519). It is printed by `-settings-sealed` and is NOT part of frames-v2.json: that file is
// the adopted 1.1 corpus and keeps its bytes, exactly as the 1.12 settings, notes, schedule, command and
// ticket transcripts do. Its server advertises `sealed`, `settings` and `settings-sealed` (rigOpts.sealed,
// rigOpts.settings).
//
// The server never opens a box. The boxes here are real (sealer.go): every one opens, with the private key of
// either recipient named in e2e-v1.json, under the context `settings:<appId>`, to the clear payload listed
// beside it in the `sealed` member.

const settingsSealedContractVersion = "1.28"

const clearSettingsWebPayload = `{"version":1,"groups":{"preferences":{"language":"en","theme":"dark"},"slideshow":{"interval":5}}}`

type settingsSealedFile struct {
	Contract        string        `json:"contract"`
	ContractVersion string        `json:"contractVersion"`
	Sections        string        `json:"sections"`
	Rung            int           `json:"rung"`
	Producer        string        `json:"producer"`
	Notes           []string      `json:"notes"`
	Transcripts     []*transcript `json:"transcripts"`
	Sealed          sealedFile    `json:"sealed"`
}

func settingsSealedNotes() []string {
	return []string{
		"The transcript was produced by the real exchange server (engine, settings store, accounts, directory) over TLS on loopback, with one injected clock instant, seeded id and token sources and the fixed device keys of e2e-v1.json. The bytes are a function of the code and nothing else. It is a separate file: frames-v2.json is the adopted 1.1 corpus and does not change.",
		"A step is one frame as it crossed the stream above TLS: `json` is the body, `hex` is the whole frame (the 4-byte big-endian length, then the body), in the order the script read or wrote it.",
		"The server lists `settings-sealed` in `enrolled.features` and `welcome.features` alongside `settings` and `sealed` (item HA). `appId` `fms_web` maps to `product` `fms-web` (item GY) and requires `formatVersion` 2; `formatVersion` 1 from `fms_web` is refused `version-incompatible`.",
		"Every box here was sealed by the generator (cmd/exchange-vectors/sealer.go) over e2e-v1.json keys under context `settings:<appId>` (item GZ) and wrapped as `{\"version\":2,\"sealed\":<box>}`. The server never opens, modifies or logs `settingsPayload` or box bytes (item HA).",
		"Still not in this file, because a transcript has one server and one life: a restart of the store, the 122880/122881 byte boundary, account deletion (item AU) and downgrade to guest (item AO). They are tests of the server (internal/rendezvous and internal/admin).",
	}
}

func settingsSealedFileNotes() []string {
	return []string{
		"Every box here was sealed by the generator (cmd/exchange-vectors/sealer.go) over the fixed keys of the shared vector file e2e-v1.json, with the ephemeral keys, the content keys and the nonces drawn from seeded sources. The exchange server did not make, open or check any of them (item HA): it stored and delivered them.",
		"A `device` names a device of e2e-v1.json (`devices[].name`): that file holds its private key. A replaying product opens the `box` as a recipient of `to` with that key and the `context` given here (never a value read from the box), trusting the key of `from` for the sender; the result must be the `payload`.",
		"`deviceId` is the id this transcript's server knew the device by: the `to` of the box's `keys` entries and the `from` of the box.",
	}
}

func settingsSealedDocument(tr *transcript, cases []sealedCase) settingsSealedFile {
	f := settingsSealedFile{
		Contract:        contractID,
		ContractVersion: settingsSealedContractVersion,
		Sections:        "7.2, 7.4, 7.10, section 52 (items GY to HC)",
		Rung:            2,
		Producer:        producerName,
		Notes:           settingsSealedNotes(),
		Transcripts:     []*transcript{tr},
		Sealed: sealedFile{
			Section: "27 (item DH) and 52 (item GZ); the context is settings:<appId>",
			Keys:    "e2e-v1.json (DEVICE-EXCHANGE vectors, 27 items DF to DP): the private key of every device named here",
			Notes:   settingsSealedFileNotes(),
			Cases:   cases,
		},
	}
	for _, n := range []string{"phone", "tablet"} {
		f.Sealed.Devices = append(f.Sealed.Devices, sealedDevice{Name: n, E2EKey: *e2eDevices[n].Key()})
	}
	return f
}

func (r *rig) enrollSettingsSealedDevice(tr *transcript, id, login, name, product string, dev e2eDevice) (*sess, party, string) {
	s := r.open(tr, id, "tls", "enroll with the account's password, declaring capability e2e-v1 and the device key (item DF)")
	p := party{Dev: dev, ID: r.newID()}
	s.send(&wire.Enroll{
		Login: login, Password: testkit.TestPassword, DeviceID: p.ID, DeviceName: name, Product: product,
		ProductVersion: "1.0.0", Platform: "vector", Roles: roles("resource-consumer"),
		Capabilities: []string{wire.E2ECapability}, KeepaliveSeconds: 30, E2EKey: dev.Key(),
	})
	en := s.expect(wire.TypeEnrolled).(*wire.Enrolled)
	if !hasString(en.Features, wire.FeatureSealed) || !hasString(en.Features, wire.FeatureSettings) || !hasString(en.Features, wire.FeatureSettingsSealed) {
		failf("%s: the server lists %v, want sealed, settings and settings-sealed", id, en.Features)
	}
	s.auth()
	return s, p, en.DeviceToken
}

func wrapSealedSettingsPayload(box json.RawMessage) string {
	return fmt.Sprintf(`{"version":2,"sealed":%s}`, string(box))
}

func scenarioSettingsSealed() (*transcript, []sealedCase) {
	r := newRig("settings-standard-v2", rigOpts{sealed: true, settings: true, logins: []string{account, "bobby"}})
	defer mustClose(r)
	tr := r.newTranscript("settings-standard-v2",
		"Sealed application settings standards (DEVICE-EXCHANGE 1.28 section 52, items GY to HC): fms_web maps to fms-web and requires formatVersion 2; "+
			"welcome/enrolled list settings-sealed alongside settings and sealed; deterministic refusal order runs guest, appId, formatVersion, settingsPayload, stored; "+
			"native clients preserve formatVersion 1 and transition monotonically to formatVersion 2.")
	var cases []sealedCase

	webAStream, webA, webAToken := r.enrollSettingsSealedDevice(tr, "web-a-enroll", account, "Web Browser A", "fms-web", e2eDevices["phone"])
	tr.note("`enrolled.features` lists `sealed`, `settings` and `settings-sealed` (item HA)")
	r.control(webAStream, webA.ID)

	webAHello := r.open(tr, "web-a-hello", "tls", "reconnect with hello to observe welcome.features carrying settings-sealed")
	webAHello.send(&wire.Hello{DeviceID: webA.ID, DeviceToken: webAToken, ProductVersion: "1.0.0", KeepaliveSeconds: 30})
	wl := webAHello.expect(wire.TypeWelcome).(*wire.Welcome)
	if !hasString(wl.Features, wire.FeatureSealed) || !hasString(wl.Features, wire.FeatureSettings) || !hasString(wl.Features, wire.FeatureSettingsSealed) {
		failf("welcome lists %v, want sealed, settings and settings-sealed", wl.Features)
	}
	webAHello.auth()
	r.control(webAHello, webA.ID)

	webBStream, webB, _ := r.enrollSettingsSealedDevice(tr, "web-b-control", account, "Web Browser B", "fms-web", e2eDevices["tablet"])
	r.control(webBStream, webB.ID)

	webAHello.send(&wire.SettingsGetStandard{AppID: wire.SettingsAppIDFmsWeb})
	webAHello.expectRefused(wire.ReasonNotFound)
	tr.note("item HA check 5: settings_get_standard with no stored record for (alice, fms_web) is refused not-found")

	sealSettings := func(name, appID string, from party, to []party, clear string) string {
		ctx := "settings:" + appID
		box, _ := sealBox(tr.Name+"/"+name, from, to, ctx, clear)
		c := sealedCase{
			Name:       tr.Name + "/" + name,
			Transcript: tr.Name,
			Context:    ctx,
			From:       from.view(),
			Payload:    json.RawMessage(clear),
			Box:        box,
		}
		for _, rec := range to {
			c.To = append(c.To, rec.view())
		}
		cases = append(cases, c)
		return wrapSealedSettingsPayload(box)
	}

	webPayload := sealSettings("web-save", wire.SettingsAppIDFmsWeb, webA, []party{webA, webB}, clearSettingsWebPayload)
	webAHello.send(&wire.SettingsSaveStandard{
		AppID:           wire.SettingsAppIDFmsWeb,
		FormatVersion:   intPtr(wire.SettingsFormatVersionSealed),
		SettingsPayload: strPtr(webPayload),
		Timestamp:       "2026-12-02T00:00:00Z",
	})
	if s := webAHello.expect(wire.TypeSettingsSaved).(*wire.SettingsSaved); s.Version != 1 || s.AppID != wire.SettingsAppIDFmsWeb {
		failf("fms_web save: %+v", s)
	}
	tr.note("case 15: fms_web saves formatVersion 2 sealed standard -> settings_saved version 1")

	for _, s := range []*sess{webAHello, webBStream} {
		s.send(&wire.SettingsGetStandard{AppID: wire.SettingsAppIDFmsWeb})
		if p := s.expect(wire.TypeSettingsStandardPayload).(*wire.SettingsStandardPayload); p.FormatVersion != 2 || p.SettingsPayload != webPayload || p.AppID != wire.SettingsAppIDFmsWeb {
			failf("fms_web get mismatch: %+v", p)
		}
	}
	tr.note("case 15: both web devices read back the exact formatVersion 2 sealed settingsPayload")

	webAHello.send(&wire.SettingsSaveStandard{
		AppID:           wire.SettingsAppIDFmsWeb,
		FormatVersion:   intPtr(wire.SettingsFormatVersion),
		SettingsPayload: strPtr(settingsPayload),
	})
	webAHello.expectRefused(wire.ReasonVersionIncompatible)
	tr.note("case 16: fms_web sending formatVersion 1 is refused version-incompatible")

	webAHello.send(&wire.SettingsSaveStandard{
		AppID:           "fms_win",
		FormatVersion:   intPtr(99),
		SettingsPayload: strPtr(webPayload),
	})
	webAHello.expectRefused(wire.ReasonAppIDMismatch)
	webAHello.send(&wire.SettingsGetStandard{AppID: "unknown_app"})
	webAHello.expectRefused(wire.ReasonAppIDMismatch)
	tr.note("item HA check 2 before 3: appId mismatch or unknown appId is refused app-id-mismatch")

	tooManyKeys := make([]map[string]string, 41)
	for i := range tooManyKeys {
		tooManyKeys[i] = map[string]string{"to": fmt.Sprintf("dev-%02d", i), "enc": "e", "wk": "w"}
	}
	overKeysBytes, _ := json.Marshal(map[string]any{
		"version": 2,
		"sealed": map[string]any{
			"v": 1, "from": "dev-web-a", "fromKey": "fk", "n": "nn", "ct": "cc", "keys": tooManyKeys,
		},
	})
	for _, bad := range []string{
		`{"version":1,"sealed":{}}`,
		`{"version":2,"groups":{}}`,
		`{"version":2,"sealed":{"v":1,"from":"dev-web-a","fromKey":"fk","n":"nn","ct":"cc","keys":[]}}`,
		string(overKeysBytes),
		`{"version":2,"sealed":{"v":1,"from":"dev-web-a","fromKey":"fk","n":"nn","ct":"cc","keys":[{"to":"dev-web-a","enc":"e","wk":""}]}}`,
	} {
		webAHello.send(&wire.SettingsSaveStandard{
			AppID:           wire.SettingsAppIDFmsWeb,
			FormatVersion:   intPtr(wire.SettingsFormatVersionSealed),
			SettingsPayload: strPtr(bad),
		})
		webAHello.expectRefused(wire.ReasonInvalidPayload)
	}
	tr.note("case 17: invalid sealed wrapper, empty keys, 41 keys or empty wk are refused invalid-payload")

	webAHello.send(&wire.SettingsGetStandard{AppID: wire.SettingsAppIDFmsWeb})
	if p := webAHello.expect(wire.TypeSettingsStandardPayload).(*wire.SettingsStandardPayload); p.FormatVersion != 2 || p.SettingsPayload != webPayload {
		failf("refusals altered stored v2 standard: %+v", p)
	}

	// Native fms-windows saves formatVersion 1, then transitions monotonically to formatVersion 2.
	pcStream, pc, _ := r.enrollSettingsSealedDevice(tr, "pc-control", account, "Vector PC", "fms-windows", e2eDevices["phone"])
	r.control(pcStream, pc.ID)
	pcStream.send(&wire.SettingsSaveStandard{AppID: "fms_win", FormatVersion: intPtr(1), SettingsPayload: strPtr(settingsPayload)})
	if s := pcStream.expect(wire.TypeSettingsSaved).(*wire.SettingsSaved); s.Version != 1 || s.AppID != "fms_win" {
		failf("native v1 save: %+v", s)
	}
	nativeV2Payload := sealSettings("native-v2", "fms_win", pc, []party{pc}, settingsPayload)
	pcStream.send(&wire.SettingsSaveStandard{AppID: "fms_win", FormatVersion: intPtr(2), SettingsPayload: strPtr(nativeV2Payload)})
	if s := pcStream.expect(wire.TypeSettingsSaved).(*wire.SettingsSaved); s.Version != 2 || s.AppID != "fms_win" {
		failf("native v2 transition: %+v", s)
	}
	pcStream.send(&wire.SettingsGetStandard{AppID: "fms_win"})
	if p := pcStream.expect(wire.TypeSettingsStandardPayload).(*wire.SettingsStandardPayload); p.FormatVersion != 2 || p.SettingsPayload != nativeV2Payload {
		failf("native v2 get: %+v", p)
	}
	tr.note("item GY: native fms_win keeps formatVersion 1 and transitions monotonically to formatVersion 2 under context settings:fms_win")

	// Cross-account isolation.
	bobbyStream, bobby, _ := r.enrollSettingsSealedDevice(tr, "bobby-control", "bobby", "Bobby Web", "fms-web", e2eDevices["tablet"])
	r.controlAs("bobby", bobbyStream, bobby.ID)
	bobbyStream.send(&wire.SettingsGetStandard{AppID: wire.SettingsAppIDFmsWeb})
	bobbyStream.expectRefused(wire.ReasonNotFound)

	// Guest account refused not-permitted before any other check.
	if _, _, err := r.env.Ops.AddAccountKind("visitor", testkit.TestPassword, "guest"); err != nil {
		failf("guest account: %v", err)
	}
	guestStream, guest, _ := r.enrollSettingsSealedDevice(tr, "guest-control", "visitor", "Guest Web", "fms-web", e2eDevices["phone"])
	r.controlAs("visitor", guestStream, guest.ID)
	guestStream.send(&wire.SettingsSaveStandard{AppID: "unknown_app", FormatVersion: intPtr(99), SettingsPayload: strPtr("[]")})
	guestStream.expectRefused(wire.ReasonNotPermitted)
	guestStream.send(&wire.SettingsGetStandard{AppID: wire.SettingsAppIDFmsWeb})
	guestStream.expectRefused(wire.ReasonNotPermitted)
	tr.note("item HA check 1: guest is refused not-permitted before appId, formatVersion and payload checks")

	return tr, cases
}
