package rendezvous_test

import (
	"fmt"
	"testing"
	"time"

	"fms/exchange-server/internal/testkit"
	"fms/exchange-server/internal/wire"
)

// Ticket FMSWIN-0515 (DEVICE-EXCHANGE 1.27 item GX and item DX): FastMediaSorter for Web uploads its sealed
// relay broadcast over the WebSocket opening (`GET /v2/ws`). The WebSocket opening runs the same stream state
// machine as the TLS opening: the raw phase reads binary messages as one byte stream, the empty binary message
// reads as io.EOF, the zero-length chunk ends the broadcast cleanly, and the ended id then answers 410.

// relayOnlySealedBroadcastJSON is a sealed broadcast record of section 6.3 carrying only a RELAY endpoint
// (no LAN or TUNNEL endpoint), matching what a browser broadcaster publishes.
func relayOnlySealedBroadcastJSON(id, title string, box testBox) []byte {
	return []byte(fmt.Sprintf(`{"broadcastId":%q,"mode":"VIDEO_AUDIO","title":%q,"descriptor":{"endpoints":[`+
		`{"transport":"HTTP_MPEGTS","kind":"RELAY","seal":{"v":1}}]},"sealed":%s}`,
		id, title, box.JSON))
}

// webBroadcaster enrolls a browser device (`fms-web`) with an E2E key and the broadcaster role, then closes
// the enrollment stream so the test can sign in over WebSocket.
func webBroadcaster(t *testing.T, env *testkit.Env, login string) (*testkit.Device, *wire.E2EKey) {
	t.Helper()
	d := env.NewDevice(login)
	d.Product = "fms-web"
	d.Roles = []string{"broadcaster"}
	kem := e2eDevice(t, d)
	mustEnroll(t, d)
	d.Close()
	env.AddSecret(d.Token)
	return d, kem
}

func appendWireChunk(t *testing.T, dst []byte, flags byte, payload []byte) []byte {
	t.Helper()
	out, err := wire.AppendChunk(dst, flags, payload)
	if err != nil {
		t.Fatal(err)
	}
	return out
}

func TestSealedRelayUploadOverWebSocket(t *testing.T) {
	cases := []struct {
		name             string
		sendBroadcastEnd bool
	}{
		{name: "gx end sequence with broadcast-end", sendBroadcastEnd: true},
		{name: "zero-length chunk and empty message without broadcast-end", sendBroadcastEnd: false},
	}

	for _, tc := range cases {
		t.Run(tc.name, func(t *testing.T) {
			env := sealedRelayEnv(t)
			d, kem := webBroadcaster(t, env, "alice")

			// Sign in over the WebSocket control stream and start a RELAY-only sealed broadcast.
			ctrl, w := wsHello(t, env, d, 120)
			if w.Account != "alice" {
				t.Fatalf("welcome account = %q, want alice", w.Account)
			}
			id := env.NewID()
			box := newTestBox(t, d.ID, kem.KEM, 120, d.ID)
			ctrl.send(&wire.BroadcastStart{Broadcast: relayOnlySealedBroadcastJSON(id, "Web Sealed", box)})
			wsExpect[*wire.BroadcastStarted](t, ctrl)

			// Open a second WebSocket for the sealed upload stream.
			up, _ := wsHello(t, env, d, 120)
			up.send(&wire.Upload{BroadcastID: id, ContentType: wire.SealedContentType})
			wsExpect[*wire.UploadAccepted](t, up)

			// Connect a listener before chunks arrive and verify the sealed Content-Type.
			l := listen(t, env, id)
			if l.Resp.StatusCode != 200 || l.Resp.Header.Get("Content-Type") != wire.SealedContentType {
				t.Fatalf("listen response: %d %v", l.Resp.StatusCode, l.Resp.Header)
			}

			// Encode a header chunk, a joinable chunk and a plain chunk, then split them across
			// multiple WebSocket binary messages (including inside a chunk header and mid-payload).
			const epoch = 1
			header := joinBytes(sealedKeyRing(t, epoch, "video/mp2t", 2), sealedMedia(t, epoch, 188))
			j1 := sealedMedia(t, epoch, 1024)
			n1 := sealedMedia(t, epoch, 512)

			var raw []byte
			raw = appendWireChunk(t, raw, wire.ChunkHeader, header)
			afterHeader := len(raw)
			raw = appendWireChunk(t, raw, wire.ChunkJoinable, j1)
			afterJ1 := len(raw)
			raw = appendWireChunk(t, raw, 0, n1)

			cuts := []int{2, 5, afterHeader + 3, afterJ1 - 17, len(raw)}
			prev := 0
			for _, cut := range cuts {
				up.sendBytes(raw[prev:cut])
				prev = cut
			}

			expectBody(t, l, "sealed chunks split across WebSocket messages", joinBytes(header, j1, n1))

			// End the broadcast using the GX sequence (with or without broadcast-end on control).
			if tc.sendBroadcastEnd {
				ctrl.send(&wire.BroadcastEnd{BroadcastID: id})
			}
			up.sendBytes(wire.EndChunk())
			up.halfClose()

			rest, err := l.ReadToEnd(5 * time.Second)
			if err != nil || len(rest) != 0 {
				t.Fatalf("listener body must end cleanly after upload end: err=%v trailing=%d", err, len(rest))
			}

			eventually(t, "the relay to drop the broadcast", func() bool {
				return env.Relay.Broadcasts() == 0 && env.Relay.ListenersTotal() == 0
			})
			eventually(t, "the record to leave the directory", func() bool {
				return env.Dir.Counts().Broadcasts == 0
			})

			if code, _ := statusOf(t, env, getRequest(id), "GET"); code != 410 {
				t.Fatalf("an ended broadcast must answer 410, got %d", code)
			}

			ctrl.send(&wire.Bye{})
			if code := ctrl.expectClosedWith(5 * time.Second); code != 1000 {
				t.Fatalf("control stream close after bye: got %d, want 1000", code)
			}
			env.AssertLogsClean(t)
		})
	}
}
