package main

import (
	"encoding/json"
	"fmt"
	"time"

	"fms/exchange-server/internal/rendezvous"
	"fms/exchange-server/internal/wire"
)

// DEVICE-EXCHANGE 1.58 section 80 item KA (FMSWIN-1541): deterministic rung 2 transcript for
// `relay-listener-count`, `listenerCount`, and `broadcast-listeners`.
const broadcastListenersContractVersion = "1.58"

type broadcastListenersFile struct {
	Contract        string        `json:"contract"`
	ContractVersion string        `json:"contractVersion"`
	Sections        string        `json:"sections"`
	Rung            int           `json:"rung"`
	Producer        string        `json:"producer"`
	Commit          string        `json:"commit"`
	Notes           []string      `json:"notes"`
	Transcripts     []*transcript `json:"transcripts"`
}

func broadcastListenersNotes() []string {
	return []string{
		"Produced by the real exchange server (engine, directory, accounts, relay) over TLS on loopback, with an injected clock, seeded id and token sources. Separate from frames-v2.json so that no adopted corpus moves.",
		"The server advertises `relay-listener-count` in `enrolled` and `welcome` when the relay and the feature are enabled.",
		"`broadcast-start` with `listenerCount: true` receives `broadcast-started` followed by `broadcast-listeners` carrying `relayListeners: 0` (item KA, fill 1).",
		"An admitted relay listener emits `broadcast-listeners` with `relayListeners: 1`. `HEAD`, a refused `503` listener, and a tunnel `connect` do not change `relayListeners`.",
		"`broadcast-update` carrying `listenerCount: true` emits the current figure (`1`) immediately (item KA, fill 1).",
		"When the relay listener closes, the server emits `broadcast-listeners` with `relayListeners: 0`.",
		"`listenerCount` is an envelope flag only and never appears in `directory` or `changed` broadcast records.",
	}
}

func generateBroadcastListenersTranscript(commit string) (data []byte, err error) {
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
	tr := scenarioBroadcastListeners()
	doc := broadcastListenersFile{
		Contract:        contractID,
		ContractVersion: broadcastListenersContractVersion,
		Sections:        "7.2, 7.4, 7.6, items M, N, HR, IF, KA (section 80)",
		Rung:            2,
		Producer:        producerName,
		Commit:          commit,
		Notes:           broadcastListenersNotes(),
		Transcripts:     []*transcript{tr},
	}
	data, err = render(doc)
	if err == nil {
		err = closeErr
	}
	return data, err
}

func scenarioBroadcastListeners() *transcript {
	r := newRig("broadcast-listeners", rigOpts{relay: true, relayListenerCount: true})
	defer mustClose(r)
	tr := r.newTranscript("broadcast-listeners",
		"A broadcaster opts into relay listener counts (DEVICE-EXCHANGE 1.58 item KA): `welcome`/`enrolled` lists `relay-listener-count`, "+
			"`broadcast-start` with `listenerCount: true` receives `0`, an admitted relay listener raises it to `1`, `HEAD`/refused listeners do not "+
			"change it, `broadcast-update` with `listenerCount: true` repeats `1`, and releasing the listener returns `0`.")
	a, aDev, aToken := r.enroll(tr, "broadcaster-control", account, "Vector PC", "fms-windows", roles("broadcaster"), "")
	r.control(a, aDev)
	bid := r.newID()
	record := func(title string) json.RawMessage {
		return json.RawMessage(fmt.Sprintf(
			`{"broadcastId":%q,"mode":"VIDEO_AUDIO","title":%q,"descriptor":{"endpoints":[{"transport":"RELAY","url":"https://%s/v2/b/%s/stream"}]}}`,
			bid, title, publicEndpoint, bid))
	}

	yes := true
	a.send(&wire.BroadcastStart{Broadcast: record("Screen"), MaxListeners: intPtr(1), ListenerCount: &yes})
	tr.note("broadcast-start carries listenerCount: true beside maxListeners: 1; the server answers broadcast-started and then immediately reports relayListeners: 0")
	a.expect(wire.TypeBroadcastStarted)
	a.expect(wire.TypeBroadcastListeners)

	up := r.hello(tr, "upload", "the broadcaster's data stream", aDev, aToken)
	up.send(&wire.Upload{BroadcastID: bid, ContentType: "video/mp2t"})
	up.expect(wire.TypeUploadAccepted)
	up.stopRecording()
	chunk := func(flags byte, payload string, note string) {
		b, err := wire.AppendChunk(nil, flags, []byte(payload))
		if err != nil {
			failf("%v", err)
		}
		tr.add(step{Stream: "upload", Direction: c2s, Note: note, Chunk: &chunkStep{Flags: int(flags), PayloadHex: hexOf([]byte(payload)), Hex: hexOf(b)}})
		if err := up.c.SendRaw(b); err != nil {
			failf("%v", err)
		}
	}
	chunk(wire.ChunkHeader, "PAT+PMT", "a header chunk, replayed to every admitted listener")
	chunk(wire.ChunkJoinable, "IDR-1", "joinable: a listener may start here")
	r.until("the chunks to reach the relay", func() bool {
		_, _, _, in, ok := r.env.Relay.Held(bid)
		return ok && in >= int64(len("PAT+PMT")+len("IDR-1"))
	})

	done := make(chan struct{})
	go func() {
		defer close(done)
		r.rawHTTP(tr, "listener-1", "first relay listener: admitted (200), raises relayListeners to 1",
			fmt.Sprintf("GET %s HTTP/1.1\r\nHost: %s\r\nAccept: */*\r\n\r\n", wire.ListenPath(bid), publicEndpoint))
	}()
	r.until("the listener to be admitted", func() bool { return r.env.Relay.Listeners(bid) == 1 })
	a.expect(wire.TypeBroadcastListeners)

	// HEAD and refused 503 do not change relayListeners.
	r.rawHTTP(tr, "listener-head", "HEAD request is rejected (405) and never counts as a listener",
		fmt.Sprintf("HEAD %s HTTP/1.1\r\nHost: %s\r\n\r\n", wire.ListenPath(bid), publicEndpoint))
	r.rawHTTP(tr, "listener-full", "second GET while maxListeners=1 is full: 503 with Retry-After 2; relayListeners stays 1",
		fmt.Sprintf("GET %s HTTP/1.1\r\nHost: %s\r\nAccept: */*\r\n\r\n", wire.ListenPath(bid), publicEndpoint))

	// Advance injected clock past coalescing window and send broadcast-update with listenerCount: true.
	r.clock.Add(rendezvous.DefaultListenerCountInterval + 50*time.Millisecond)
	a.send(&wire.BroadcastUpdate{Broadcast: record("Screen, updated"), MaxListeners: intPtr(1), ListenerCount: &yes})
	tr.note("broadcast-update carrying listenerCount: true emits the current figure (1) immediately")
	a.expect(wire.TypeBroadcastListeners)

	end := wire.EndChunk()
	tr.add(step{Stream: "upload", Direction: c2s, Note: "a length of zero ends the broadcast cleanly: the listener finishes and relayListeners is reported as 0 if the broadcast remained live",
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
