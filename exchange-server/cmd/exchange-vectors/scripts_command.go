package main

import (
	"bytes"
	"encoding/json"

	"fms/exchange-server/internal/testkit"
	"fms/exchange-server/internal/wire"
)

// The command transcript of DEVICE-EXCHANGE 1.18 (ticket FMSWIN-0373, items GC to GF): the frames `command-request`
// and `command-result`. It is printed by `-command` and is NOT part of frames-v2.json: that file is the adopted
// 1.1 corpus and keeps its bytes, exactly as the settings, the notes and the schedule transcripts do. Its server
// advertises `sealed` AND `command` (rigOpts.sealed, rigOpts.command); no older scenario turns the forwarder on.
//
// It is the schedule transcript of scripts_schedule.go with `schedule` read as `command` (item GC). The server never
// opens a box and keeps nothing. The boxes of the round trip are real (sealer.go): the request opens, with the private
// key of the target, under the context `command:<requestId>`, the answer opens, with the private key of the
// controller, under `command-result:<requestId>`. The boxes of the frames the server refuses before it forwards
// anything are padding boxes: no device ever reads them. The clear payloads belong to REMOTE-CONTROL (rule 5); the
// server and this file never read them.

// commandContractVersion is the version whose items this file carries: items GC to GF (1.18).
const commandContractVersion = "1.18"

// The requests of the scenario: 1 to 64 characters of [A-Za-z0-9_-] (item GC), chosen by the controller.
const (
	cmdReqGuest       = "cmd-guest"
	cmdReqUnknown     = "cmd-unknown"
	cmdReqUnsupported = "cmd-unsupported"
	cmdReqStatus      = "cmd-status"
	cmdReqVersion     = "cmd-version"
	cmdReqOffline     = "cmd-offline"
	cmdReqOrphan      = "cmd-orphan"
)

// commandFile is what `-command` prints: the transcript, and the boxes it carries with what they open to.
type commandFile struct {
	Contract        string               `json:"contract"`
	ContractVersion string               `json:"contractVersion"`
	Sections        string               `json:"sections"`
	Producer        string               `json:"producer"`
	Notes           []string             `json:"notes"`
	Transcripts     []*transcript        `json:"transcripts"`
	Sealed          sealedFile           `json:"sealed"`
	TargetSamples   commandTargetSamples `json:"targetSamples"`
}

type commandTargetSamples struct {
	ContractVersion string            `json:"contractVersion"`
	Answers         []json.RawMessage `json:"answers"`
	Replay          commandReplay     `json:"replay"`
}

type commandReplay struct {
	Request       json.RawMessage `json:"request"`
	FirstHandled  string          `json:"firstHandled"`
	ReplayAt      string          `json:"replayAt"`
	KeepThrough   string          `json:"keepThrough"`
	ExpiredAt     string          `json:"expiredAt"`
	ExpiredAnswer json.RawMessage `json:"expiredAnswer"`
}

func remoteCommandSamples() commandTargetSamples {
	return commandTargetSamples{
		ContractVersion: "0.6",
		Answers: []json.RawMessage{
			json.RawMessage(`{"v":1,"status":"done","exit":0,"data":{"ready":true}}`),
			json.RawMessage(`{"v":1,"status":"accepted","exit":0}`),
			json.RawMessage(`{"v":1,"status":"refused","exit":12,"reason":"not-permitted"}`),
			json.RawMessage(`{"v":1,"status":"busy","exit":11,"reason":"busy"}`),
			json.RawMessage(`{"v":1,"status":"failed","exit":1,"reason":"error"}`),
		},
		Replay: commandReplay{
			Request:       json.RawMessage(`{"v":1,"verb":"status","args":{},"issuedAt":"2026-11-20T00:05:00Z","ttlSeconds":120}`),
			FirstHandled:  "2026-11-20T00:00:00Z",
			ReplayAt:      "2026-11-20T00:08:00Z",
			KeepThrough:   "2026-11-20T00:12:00Z",
			ExpiredAt:     "2026-11-20T00:12:01Z",
			ExpiredAnswer: json.RawMessage(`{"v":1,"status":"refused","exit":2,"reason":"expired"}`),
		},
	}
}

func commandNotes() []string {
	return []string{
		"The transcript was produced by the real exchange server (engine, directory, accounts) over TLS on loopback, with seeded id and token sources and the fixed device keys of e2e-v1.json. The clock never moves. The bytes are a function of the code and nothing else. It is a separate file: frames-v2.json is the adopted 1.1 corpus and does not change.",
		"A step is one frame as it crossed the stream above TLS: `json` is the body, `hex` is the whole frame (the 4-byte big-endian length, then the body), in the order the script read or wrote it.",
		"The server lists `command` in `enrolled.features` because it lists `sealed` and its forwarder is on (item GC). The target declares the capability `command-v1` together with `e2e-v1`; a controller declares `e2e-v1` and never `command-v1`.",
		"The order of the server's checks is the one of item GC, and every outcome of it is a `command-result` that carries `requestId`, never a bare `refused`: a `guest` account (`not-permitted`), then a `toDeviceId` that is not a device of the account (`unavailable`), then a device that does not declare `command-v1` (`unsupported`), then presence (`unavailable` for an offline device, the same word as for an unknown id, so that the frame does not tell whether an id exists). The refusing result carries `fromDeviceId` (the device that was asked), `requestId` and `reason`, in clear and with no `box`.",
		"A request that passes every check is forwarded unchanged to the control stream of `toDeviceId`, with `fromDeviceId` added (the controller). The answering device sends `command-result` with `toDeviceId` (the controller), `requestId` and its box; the server forwards it to the controller with `fromDeviceId` (the answering device) in place of `toDeviceId`. A controller matches an answer by `requestId` and `fromDeviceId`. Two requests may be in flight at once, and the answers may come in any order.",
		"A `command-result` from a device whose `toDeviceId` is not an online device of the account is dropped with no answer: the next frame the sender reads is the echo of its own `keepalive`.",
		"The boxes of `sealed.cases` are the request and the answers of the round trip (contexts `command:<requestId>` and `command-result:<requestId>`). The boxes of the other frames are padding boxes ({\"ct\":\"AAAA\"}): the server never opens, checks or changes a box (item DH), so the refusals and the forwarding are the same for any object. The clear payloads are specimens of REMOTE-CONTROL rule 5 members (`v`, `verb`, `args`, `issuedAt`, `ttlSeconds` of a request; `v`, `status`, `exit`, `data`, `truncated` of an answer): the server never reads them.",
		"Still not in this file, because a transcript has one server and one life: a frame with a missing or mistyped member (the server closes the stream and sends no answer, item EO), the frames while the feature is off, and the feature listed only together with `sealed`. They are tests of the server (internal/rendezvous, internal/wire).",
	}
}

func commandSealedNotes() []string {
	return []string{
		"Every box here was sealed by the generator (cmd/exchange-vectors/sealer.go) over the fixed keys of the shared vector file e2e-v1.json, with the ephemeral keys, the content keys and the nonces drawn from seeded sources. The exchange server did not make, open or check any of them (item DH): it forwarded them.",
		"A `device` names a device of e2e-v1.json (`devices[].name`): that file holds its private key. A replaying product opens the `box` as a recipient of `to` with that key and the `context` given here (built from the `requestId` of the frame, never read from the box), trusting the key of `from` for the sender; the result must be the `payload`. A request is addressed to the one device `toDeviceId`, an answer to the controller alone.",
		"`deviceId` is the id this transcript's server knew the device by: the `to` of the box's `keys` entries and the `from` of the box.",
	}
}

// commandDocument is the file `-command` prints.
func commandDocument(tr *transcript, cases []sealedCase) commandFile {
	f := commandFile{
		Contract: contractID, ContractVersion: commandContractVersion, Sections: "7.2, 7.4, items GC to GF", Producer: producerName,
		Notes: commandNotes(), Transcripts: []*transcript{tr},
		TargetSamples: remoteCommandSamples(),
		Sealed: sealedFile{
			Section: "27 (item DH); the contexts of a command are command:<requestId> and command-result:<requestId> (item GD)",
			Keys:    "e2e-v1.json (DEVICE-EXCHANGE vectors, 27 items DF to DP): the private key of every device named here",
			Notes:   commandSealedNotes(),
			Cases:   cases,
		},
	}
	for _, n := range []string{"phone", "tablet"} {
		f.Sealed.Devices = append(f.Sealed.Devices, sealedDevice{Name: n, E2EKey: *e2eDevices[n].Key()})
	}
	return f
}

// enrollCommandDevice enrolls a keyed device and checks that the server lists `command`. A device that takes
// commands also declares `command-v1`; the stream comes back authenticated, its role not yet fixed.
func (r *rig) enrollCommandDevice(tr *transcript, id, name, product string, rl []string, dev e2eDevice, takes bool) (*sess, party) {
	purpose := "enroll with the account's password, declaring the capability e2e-v1 and the device key (item DF)"
	caps := []string{wire.E2ECapability}
	if takes {
		purpose = "enroll with the account's password, declaring the capabilities e2e-v1 and command-v1 (item GC) and the device key (item DF)"
		caps = append(caps, wire.CapabilityCommand)
	}
	s := r.open(tr, id, "tls", purpose)
	p := party{Dev: dev, ID: r.newID()}
	s.send(&wire.Enroll{Login: account, Password: testkit.TestPassword, DeviceID: p.ID, DeviceName: name, Product: product,
		ProductVersion: "1.0.0", Platform: "vector", Roles: rl, Capabilities: caps, KeepaliveSeconds: 30, E2EKey: dev.Key()})
	en := s.expect(wire.TypeEnrolled).(*wire.Enrolled)
	if !hasString(en.Features, wire.FeatureSealed) || !hasString(en.Features, wire.FeatureCommand) {
		failf("%s: the server lists %v, want sealed and command", id, en.Features)
	}
	s.auth()
	return s, p
}

// scenarioCommand is the server side of the remote command routing (DEVICE-EXCHANGE 1.18, items GC to GF): a
// guest is refused, a request meets an unknown device, a device without `command-v1` and an offline one, two
// requests are forwarded and answered in the opposite order, and a result for a device that is not online is
// dropped. It returns the transcript and the boxes it carries.
func scenarioCommand() (*transcript, []sealedCase) {
	r := newRig("command", rigOpts{sealed: true, command: true, logins: []string{account}})
	defer mustClose(r)
	tr := r.newTranscript("command",
		"The routing of commands between the devices of one account (DEVICE-EXCHANGE 1.18, items GC to GF): a device sends "+
			"command-request with the requestId, the target and a sealed box; the server forwards it unchanged to the target's control "+
			"stream, adding fromDeviceId, and forwards the target's command-result the other way. The server opens nothing and keeps nothing. "+
			"Every outcome of its own is a command-result with a reason: not-permitted (a guest), unavailable (an unknown or an offline "+
			"device) or unsupported (a device without command-v1). `enrolled.features` carries `command` because the server lists `sealed` "+
			"and its forwarder is on.")
	var cases []sealedCase

	// seal makes the box of one frame for one device and records it with the clear payload.
	seal := func(name, context string, from, to party, payload string) json.RawMessage {
		box, _ := sealBox(tr.Name+"/"+name, from, []party{to}, context, payload)
		cases = append(cases, sealedCase{Name: tr.Name + "/" + name, Transcript: tr.Name, Context: context, From: from.view(),
			To: []sealedParty{to.view()}, Payload: json.RawMessage(payload), Box: box})
		return box
	}
	wantResult := func(what string, e wire.Envelope, from, requestID, reason string) {
		res := e.(*wire.CommandResult)
		if res.FromDeviceID != from || res.RequestID != requestID || res.Reason != reason || len(res.Box) != 0 || res.ToDeviceID != "" {
			failf("%s: %+v", what, res)
		}
	}
	wantForwarded := func(what string, e wire.Envelope, from party, to party, requestID string, box json.RawMessage) {
		req := e.(*wire.CommandRequest)
		if req.FromDeviceID != from.ID || req.ToDeviceID != to.ID || req.RequestID != requestID || !bytes.Equal(req.Box, box) {
			failf("%s: %+v", what, req)
		}
	}
	wantAnswer := func(what string, e wire.Envelope, from party, requestID string, box json.RawMessage) {
		res := e.(*wire.CommandResult)
		if res.FromDeviceID != from.ID || res.ToDeviceID != "" || res.RequestID != requestID || res.Reason != "" || !bytes.Equal(res.Box, box) {
			failf("%s: %+v", what, res)
		}
	}
	echo := func(s *sess) {
		s.send(&wire.Keepalive{})
		s.expect(wire.TypeKeepalive)
	}

	// --- the devices: the controller, the target, a device that cannot take a command ---
	a, phone := r.enrollCommandDevice(tr, "phone-control", "Vector phone", "fms-web", roles("resource-consumer"), e2eDevices["phone"], false)
	r.control(a, phone.ID)
	b, tablet := r.enrollCommandDevice(tr, "tablet-control", "Vector tablet", "fms-windows", roles("resource-producer"), e2eDevices["tablet"], true)
	r.control(b, tablet.ID)
	w, watch := r.enrollCommandDevice(tr, "watch-control", "Vector watch", "fms-wear", roles("receiver"), e2eDevices["watch"], false)
	r.control(w, watch.ID)
	tr.note("`enrolled.features` lists `command` with `sealed`; only the tablet declares `command-v1` (with `e2e-v1`), the phone is the controller and declares only `e2e-v1`, the watch holds a key but cannot take a command")

	// --- a guest: item AO, checked before anything else ---
	if _, _, err := r.env.Ops.AddAccountKind("visitor", testkit.TestPassword, "guest"); err != nil {
		failf("guest account: %v", err)
	}
	g, gDev, _ := r.enroll(tr, "guest-control", "visitor", "Vector guest", "fms-web", roles("resource-consumer"), "")
	r.controlAs("visitor", g, gDev)
	g.send(&wire.CommandRequest{ToDeviceID: tablet.ID, RequestID: cmdReqGuest, Box: unreadBox})
	wantResult("the guest's request", g.expect(wire.TypeCommandResult), tablet.ID, cmdReqGuest, wire.CommandReasonNotPermitted)
	tr.note("item AO: a `guest` account is answered with a command-result whose reason is `not-permitted`, not with a `refused`; `fromDeviceId` is the device that was asked and nothing is forwarded")

	// --- the target is not a device of the account ---
	ghost := r.newID()
	a.send(&wire.CommandRequest{ToDeviceID: ghost, RequestID: cmdReqUnknown, Box: unreadBox})
	wantResult("the request for an unknown device", a.expect(wire.TypeCommandResult), ghost, cmdReqUnknown, wire.CommandReasonUnavailable)
	tr.note("a `toDeviceId` that is not a device of the account is `unavailable`: the same answer as for an offline device, so the frame does not tell whether an id exists")

	// --- a device of the account that does not declare command-v1 ---
	a.send(&wire.CommandRequest{ToDeviceID: watch.ID, RequestID: cmdReqUnsupported, Box: unreadBox})
	wantResult("the request for a device without command-v1", a.expect(wire.TypeCommandResult), watch.ID, cmdReqUnsupported, wire.CommandReasonUnsupported)
	tr.note("a device that is online but did not declare `command-v1` is `unsupported`; nothing reaches the watch")
	echo(w)
	tr.note("the watch's stream was told nothing: the next frame it reads is the echo of its own keepalive")

	// --- two requests in flight, answered in the opposite order ---
	statusBox := seal("request-status", "command:"+cmdReqStatus, phone, tablet,
		`{"v":1,"verb":"status","args":{},"issuedAt":"2026-11-20T10:00:00Z","ttlSeconds":120}`)
	versionBox := seal("request-version", "command:"+cmdReqVersion, phone, tablet,
		`{"v":1,"verb":"version","args":{},"issuedAt":"2026-11-20T10:00:01Z","ttlSeconds":120}`)
	a.send(&wire.CommandRequest{ToDeviceID: tablet.ID, RequestID: cmdReqStatus, Box: statusBox})
	wantForwarded("the first request, forwarded", b.expect(wire.TypeCommandRequest), phone, tablet, cmdReqStatus, statusBox)
	tr.note("the request is forwarded unchanged to the target's control stream with `fromDeviceId` added; `toDeviceId` and `box` are as the controller sent them")
	a.send(&wire.CommandRequest{ToDeviceID: tablet.ID, RequestID: cmdReqVersion, Box: versionBox})
	wantForwarded("the second request, forwarded", b.expect(wire.TypeCommandRequest), phone, tablet, cmdReqVersion, versionBox)
	tr.note("a second request is in flight before the first is answered: these frames are not an answered request of item EF, so they do not count against the one request a control stream may await")

	versionAnswer := seal("answer-version", "command-result:"+cmdReqVersion, tablet, phone,
		`{"v":1,"status":"done","exit":0,"data":{},"truncated":false}`)
	b.send(&wire.CommandResult{ToDeviceID: phone.ID, RequestID: cmdReqVersion, Box: versionAnswer})
	wantAnswer("the answer to the second request", a.expect(wire.TypeCommandResult), tablet, cmdReqVersion, versionAnswer)
	statusAnswer := seal("answer-status", "command-result:"+cmdReqStatus, tablet, phone,
		`{"v":1,"status":"done","exit":0,"data":{},"truncated":false}`)
	b.send(&wire.CommandResult{ToDeviceID: phone.ID, RequestID: cmdReqStatus, Box: statusAnswer})
	wantAnswer("the answer to the first request", a.expect(wire.TypeCommandResult), tablet, cmdReqStatus, statusAnswer)
	tr.note("the answer goes the other way with `fromDeviceId` (the answering device) in place of `toDeviceId`, and carries a box or a reason, never both; the controller matches it by `requestId` and `fromDeviceId`, so the order of the answers is free")

	// --- a result for a device that is not online: dropped, no answer ---
	b.send(&wire.CommandResult{ToDeviceID: ghost, RequestID: cmdReqOrphan, Box: unreadBox})
	echo(b)
	tr.note("a command-result whose `toDeviceId` is not an online device of the account is dropped with no answer: the sender has no request waiting and the server keeps nothing; the next frame the sender reads is the echo of its own keepalive")

	// --- the target goes offline ---
	b.send(&wire.Bye{})
	r.offline(account, tablet.ID)
	b.close()
	a.send(&wire.CommandRequest{ToDeviceID: tablet.ID, RequestID: cmdReqOffline, Box: unreadBox})
	wantResult("the request for an offline device", a.expect(wire.TypeCommandResult), tablet.ID, cmdReqOffline, wire.CommandReasonUnavailable)
	tr.note("a device that declared `command-v1` but holds no control stream is `unavailable`: the server queues nothing and does not wake it (item BM)")
	return tr, cases
}
