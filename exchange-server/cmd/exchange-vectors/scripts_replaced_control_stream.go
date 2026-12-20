package main

import (
	"encoding/json"
	"fmt"

	"fms/exchange-server/internal/wire"
)

// The rung-2 transcript DEVICE-EXCHANGE 1.41 owes the first server (section 65, items IJ to IL,
// ticket FMSWIN-0981): a newer control stream of the same deviceId replaces an existing control
// stream; the server sends `session-replaced` best-effort on the superseded stream before closing
// it, while presence (`online`), published resources (`access` and `shareId`), and live broadcasts
// carry over to the replacement stream without going offline.
//
// Printed by `-replaced-control-stream` and NOT part of frames-v2.json so the adopted 1.1 corpus
// stays byte-identical.

const replacedControlStreamContractVersion = "1.41"

type replacedControlStreamFile struct {
	Contract        string        `json:"contract"`
	ContractVersion string        `json:"contractVersion"`
	Sections        string        `json:"sections"`
	Rung            int           `json:"rung"`
	Producer        string        `json:"producer"`
	Commit          string        `json:"commit"`
	Notes           []string      `json:"notes"`
	Transcripts     []*transcript `json:"transcripts"`
}

func replacedControlStreamNotes() []string {
	return []string{
		"Produced by the real exchange server (engine, directory, accounts) over TLS on loopback, with an injected clock and seeded id/token sources. Separate from frames-v2.json so no adopted corpus moves.",
		"When a newer control stream authenticates with the same deviceId and deviceToken and enters control mode, the server sends `{\"schemaVersion\":2,\"type\":\"session-replaced\"}` best-effort with a short bounded write deadline on the superseded control stream and closes it (DEVICE-EXCHANGE 1.41 section 65 item IJ).",
		"No `refused` frame is sent and no refusal reason is added to section 7.10, so older clients ignore the unknown envelope type (7.1) and never misattribute it to an in-flight request (item EF).",
		"The device stays online and its published resources (with live `access` and `shareId`) and live broadcasts carry over to the replacement control stream unchanged (section 7.3).",
	}
}

func generateReplacedControlStreamTranscript(commit string) (data []byte, err error) {
	defer func() {
		if r := recover(); r != nil {
			if f, ok := r.(genFailure); ok {
				err = f
				return
			}
			panic(r)
		}
	}()
	closeErr = nil
	if commit == "" {
		commit = "not recorded"
	}
	tr := scenarioReplacedControlStream()
	doc := replacedControlStreamFile{
		Contract:        contractID,
		ContractVersion: replacedControlStreamContractVersion,
		Sections:        "7.1, 7.3, 7.10 (item CZ), section 65 items IJ-IL, WEB-BINDING Close",
		Rung:            2,
		Producer:        producerName,
		Commit:          commit,
		Notes:           replacedControlStreamNotes(),
		Transcripts:     []*transcript{tr},
	}
	data, err = render(doc)
	if err == nil {
		err = closeErr
	}
	return data, err
}

func scenarioReplacedControlStream() *transcript {
	r := newRig("replaced-control-stream", rigOpts{})
	defer mustClose(r)
	tr := r.newTranscript("replaced-control-stream",
		"A newer control stream of the same deviceId replaces the old control stream (DEVICE-EXCHANGE 1.41 item IJ): "+
			"the server sends session-replaced on the old stream and closes it, while presence, published resource access, "+
			"and live broadcasts carry over to the replacement stream.")

	first, devID, devToken := r.enroll(tr, "first-control", account, "Vector PC", "fms-windows",
		roles("resource-producer", "broadcaster"), "")
	r.control(first, devID)

	resID := r.newID()
	shareID := r.newID()
	resRec := json.RawMessage(fmt.Sprintf(
		`{"resourceId":%q,"kind":"sftp-share","name":"Photos","access":{"descriptor":"FMSSFTP2:vector-not-a-secret","root":"/Photos"},"shareId":%q}`,
		resID, shareID))
	first.send(&wire.Publish{Resource: resRec})
	first.expect(wire.TypePublished)

	bid := r.newID()
	broRec := json.RawMessage(fmt.Sprintf(
		`{"broadcastId":%q,"mode":"AUDIO_ONLY","title":"Mic","descriptor":{"endpoints":[{"transport":"RELAY","url":"https://%s/v2/b/%s/stream"}]}}`,
		bid, publicEndpoint, bid))
	first.send(&wire.BroadcastStart{Broadcast: broRec})
	first.expect(wire.TypeBroadcastStarted)

	// A second control stream for the same deviceId replaces `first`:
	// `first` receives session-replaced and closes; `replacement` takes over with all state intact.
	repl := r.hello(tr, "replacement-control", "replacement control stream of the same deviceId", devID, devToken)
	repl.send(&wire.List{})
	tr.note("the replacement stream enters control mode and replaces first-control")
	dirEnv := repl.expect(wire.TypeDirectory)
	dir := dirEnv.(*wire.Directory)
	if len(dir.Resources) != 1 || len(dir.Broadcasts) != 1 {
		failf("expected 1 carried-over resource and 1 broadcast, got %d resources and %d broadcasts", len(dir.Resources), len(dir.Broadcasts))
	}

	first.expect(wire.TypeSessionReplaced)
	tr.note("item IJ: server notifies the superseded control stream with session-replaced before closing it")
	first.expectClosed()

	repl.send(&wire.Bye{})
	repl.expectClosed()
	return tr
}
