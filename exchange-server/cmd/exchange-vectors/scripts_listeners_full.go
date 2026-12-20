package main

import (
	"encoding/json"
	"fmt"
	"time"

	"fms/exchange-server/internal/wire"
)

// The two vectors DEVICE-EXCHANGE 1.38 owes the first server (section 62, item IF, ticket FMSWIN-0933): a
// `broadcast-start` that carries `listenersFull: true` and a `broadcast-update` that clears it by omitting it.
// Printed by `-listeners-full` and NOT part of frames-v2.json: that file is the adopted corpus and keeps its bytes
// (the contract says no existing vector changes).

const listenersFullContractVersion = "1.38"

type listenersFullFile struct {
	Contract        string        `json:"contract"`
	ContractVersion string        `json:"contractVersion"`
	Sections        string        `json:"sections"`
	Rung            int           `json:"rung"`
	Producer        string        `json:"producer"`
	Commit          string        `json:"commit"`
	Notes           []string      `json:"notes"`
	Transcripts     []*transcript `json:"transcripts"`
}

func listenersFullNotes() []string {
	return []string{
		"Produced by the real exchange server (engine, directory, accounts, relay) over TLS on loopback, with an injected clock, seeded id and token sources. Separate from frames-v2.json so that no adopted corpus moves.",
		"Vector 1, `start-listeners-full`: the broadcaster's `broadcast-start` carries `listenersFull: true` beside `maxListeners: 4`, a cap the server's own count leaves room in. The server honours the member as it came, whatever `maxListeners` says (item IF, fill 2): the start is answered `broadcast-started`, nothing is refused for the pair.",
		"While the member is true, a relay listener of a broadcast whose upload is attached is answered `503` with `Retry-After: 2` (the answer of a listener over `maxListeners`, at the same step of the checks of 7.6; the `Retry-After: 1` of a broadcast with no upload attached is the other 503), and a tunnel `connect` by `broadcastId` is `refused {reason:\"unavailable\"}` after the minimum delay of item L (this rig runs with a delay of 5 ms; the transcript records no time). No reason is added to 7.10.",
		"Vector 2, `update-clears-listeners-full`: the broadcaster's `broadcast-update` omits `listenersFull`. The latest message decides, so the member is false from then on (item IF, fill 1; unlike `keyframeHint`, item HR, where absence on an update changes nothing): the next relay listener is admitted and answered `200`. A producer that is still full repeats `true` in every update it sends.",
		"A listener or tunnel that is already connected is never cut by the member, and `HEAD` costs no slot (item N): the transcript shows the admission step only, the cut is not an observable of a single request.",
		"The value lives in the server's memory with the broadcast and in no frame: no `directory` or `changed` frame carries it.",
	}
}

func generateListenersFullTranscript(commit string) (data []byte, err error) {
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
	tr := scenarioListenersFull()
	doc := listenersFullFile{
		Contract:        contractID,
		ContractVersion: listenersFullContractVersion,
		Sections:        "7.4, 7.5, 7.6, items L, M, N, DY, IF (section 62)",
		Rung:            2,
		Producer:        producerName,
		Commit:          commit,
		Notes:           listenersFullNotes(),
		Transcripts:     []*transcript{tr},
	}
	data, err = render(doc)
	if err == nil {
		err = closeErr
	}
	return data, err
}

func scenarioListenersFull() *transcript {
	r := newRig("listeners-full", rigOpts{relay: true})
	defer mustClose(r)
	tr := r.newTranscript("listeners-full",
		"A producer says the cap has no room (DEVICE-EXCHANGE 1.38 item IF): a broadcast-start with listenersFull true is honoured whatever maxListeners says, "+
			"a relay listener is answered 503 with Retry-After 2 and a tunnel connect is refused unavailable; a broadcast-update that omits the member clears it "+
			"and the next relay listener is admitted.")
	a, aDev, aToken := r.enroll(tr, "broadcaster-control", account, "Vector PC", "fms-windows", roles("broadcaster"), "")
	r.control(a, aDev)
	bid := r.newID()
	record := func(title string) json.RawMessage {
		return json.RawMessage(fmt.Sprintf(
			`{"broadcastId":%q,"mode":"VIDEO_AUDIO","title":%q,"descriptor":{"endpoints":[{"transport":"RELAY","url":"https://%s/v2/b/%s/stream"}]}}`,
			bid, title, publicEndpoint, bid))
	}

	// vector 1: a start that carries listenersFull true beside a cap of 4
	yes := true
	a.send(&wire.BroadcastStart{Broadcast: record("Desk"), MaxListeners: intPtr(4), ListenersFull: &yes})
	tr.note("vector 1, start-listeners-full: the member true beside maxListeners 4 is accepted as it came; the producer's own count of its LAN listeners is what fills the cap, which the server cannot see")
	a.expect(wire.TypeBroadcastStarted)

	up := r.hello(tr, "upload", "the broadcaster's data stream", aDev, aToken)
	up.send(&wire.Upload{BroadcastID: bid, ContentType: "video/mp2t"})
	up.expect(wire.TypeUploadAccepted)
	up.stopRecording()
	total := 0
	chunk := func(flags byte, payload string, note string) {
		b, err := wire.AppendChunk(nil, flags, []byte(payload))
		if err != nil {
			failf("%v", err)
		}
		tr.add(step{Stream: "upload", Direction: c2s, Note: note, Chunk: &chunkStep{Flags: int(flags), PayloadHex: hexOf([]byte(payload)), Hex: hexOf(b)}})
		if err := up.c.SendRaw(b); err != nil {
			failf("%v", err)
		}
		total += len(payload)
	}
	chunk(wire.ChunkHeader, "PAT+PMT", "a header chunk, replayed to every admitted listener")
	chunk(wire.ChunkJoinable, "IDR-1", "joinable: a listener may start here")
	r.until("the chunks to reach the relay", func() bool {
		_, _, _, in, ok := r.env.Relay.Held(bid)
		return ok && in >= int64(total)
	})

	// while the member is true: the relay and the tunnel admit nobody new
	r.rawHTTP(tr, "listener-while-full", "a relay listener of a broadcast whose upload is attached while listenersFull is true: 503 with Retry-After 2, the answer of a full house",
		fmt.Sprintf("GET %s HTTP/1.1\r\nHost: %s\r\nAccept: */*\r\n\r\n", wire.ListenPath(bid), publicEndpoint))
	tc := r.open(tr, "tunnel-while-full", "tls", "a tunnel connect by broadcastId while listenersFull is true: refused unavailable after the minimum delay of item L")
	tc.send(&wire.Connect{BroadcastID: bid, Scheme: "rtsp"})
	tc.expectRefused(wire.ReasonUnavailable)
	tc.expectClosed()
	if n := r.env.Relay.Listeners(bid); n != 0 {
		failf("a listener was admitted while listenersFull was true: %d", n)
	}

	// vector 2: an update that omits the member clears it (the cap is repeated, as a producer does)
	a.send(&wire.BroadcastUpdate{Broadcast: record("Desk, room again"), MaxListeners: intPtr(4)})
	tr.note("vector 2, update-clears-listeners-full: the update omits listenersFull, so the latest message decides it false; a producer that is still full repeats true in every update")
	a.send(&wire.Keepalive{})
	a.expect(wire.TypeKeepalive) // the update is not answered: the keepalive is the barrier that it has been applied

	done := make(chan struct{})
	go func() {
		defer close(done)
		r.rawHTTP(tr, "listener-after-update", "a relay listener after the update that omits listenersFull: admitted, 200",
			fmt.Sprintf("GET %s HTTP/1.1\r\nHost: %s\r\nAccept: */*\r\n\r\n", wire.ListenPath(bid), publicEndpoint))
	}()
	r.until("the listener to be admitted", func() bool { return r.env.Relay.Listeners(bid) == 1 })
	end := wire.EndChunk()
	tr.add(step{Stream: "upload", Direction: c2s, Note: "a length of zero ends the broadcast cleanly: every listener's body ends with the final chunk",
		Chunk: &chunkStep{Flags: 0, PayloadHex: "", Hex: hexOf(end)}})
	if err := up.c.SendRaw(end); err != nil {
		failf("%v", err)
	}
	select {
	case <-done:
	case <-time.After(5 * time.Second):
		failf("the listener never finished")
	}
	return tr
}
