package rendezvous_test

import (
	"testing"
	"time"

	"fms/exchange-server/internal/testkit"
	"fms/exchange-server/internal/wire"
)

// DEVICE-EXCHANGE 1.38 item IF: the producer's `listenersFull`. While true the relay admits no new listener (503 with
// Retry-After, at the step of the maxListeners check) and a tunnel `connect` by broadcastId is refused `unavailable`;
// nobody already connected is cut; HEAD costs no slot; the latest start or update decides.

// startListenersFullBroadcast enrolls a broadcaster, starts a broadcast with the given figure and listenersFull member
// (nil: absent) and attaches its upload with one joinable chunk already in the relay.
func startListenersFullBroadcast(t *testing.T, env *testkit.Env, maxListeners *int, full *bool) (*testkit.Producer, string, *testkit.Conn) {
	t.Helper()
	p := env.NewProducer("alice", "ssh-secret")
	if err := p.Start(); err != nil {
		t.Fatal(err)
	}
	t.Cleanup(p.Close)
	id := wire.NewID()
	r, err := p.Control().Request(&wire.BroadcastStart{
		Broadcast:     testkit.BroadcastJSON(id, "AUDIO_ONLY", "Desk"),
		MaxListeners:  maxListeners,
		ListenersFull: full,
	}, 5*time.Second, wire.TypeBroadcastStarted, wire.TypeRefused)
	if err != nil {
		t.Fatal(err)
	}
	if ref, ok := r.(*wire.Refused); ok {
		t.Fatalf("broadcast-start with listenersFull beside maxListeners %v is refused: %s", maxListeners, ref.Reason)
	}
	up, ans, err := p.Upload(id, "audio/aac")
	if err != nil || up == nil {
		t.Fatalf("upload: %v %+v", err, ans)
	}
	t.Cleanup(func() { _ = up.Close() })
	_ = up.WriteChunk(wire.ChunkJoinable, testkit.SeqPayload(1, 16))
	waitBytesIn(t, env, id, 16)
	return p, id, up
}

// updateListenersFull sends a `broadcast-update` (not answered) and waits for it with a keepalive barrier: the
// control stream is read in order, so the answer to the keepalive means the update has been applied.
func updateListenersFull(t *testing.T, p *testkit.Producer, id string, maxListeners *int, full *bool) {
	t.Helper()
	if err := p.Control().Send(&wire.BroadcastUpdate{
		Broadcast:     testkit.BroadcastJSON(id, "AUDIO_ONLY", "Desk"),
		MaxListeners:  maxListeners,
		ListenersFull: full,
	}); err != nil {
		t.Fatal(err)
	}
	if _, err := p.Control().Request(&wire.Keepalive{}, 5*time.Second, wire.TypeKeepalive); err != nil {
		t.Fatal(err)
	}
}

func TestListenersFullAdmitsNobodyNewAndCutsNobodyConnected(t *testing.T) {
	env := relayEnv(t, nil)
	p, id, up := startListenersFullBroadcast(t, env, nil, nil)

	l1 := listen(t, env, id)
	if l1.Resp.StatusCode != 200 {
		t.Fatalf("a listener before the member: %d", l1.Resp.StatusCode)
	}
	if _, err := l1.ReadSeq(16, 3*time.Second); err != nil {
		t.Fatal(err)
	}

	yes := true
	updateListenersFull(t, p, id, nil, &yes) // no cap at all, and full

	code, h := statusOf(t, env, getRequest(id), "GET")
	if code != 503 || h["Retry-After"] != "2" {
		t.Fatalf("a relay listener while listenersFull is true: %d %v", code, h)
	}
	if c, r, _ := env.OutsiderConnect(&wire.Connect{BroadcastID: id, Scheme: "http"}); c != nil {
		t.Fatalf("a tunnel while listenersFull is true must be refused: %+v", r)
	} else {
		refusedWith(t, r, wire.ReasonUnavailable)
	}
	// HEAD is not served and costs no slot, full or not
	if code, hh := statusOf(t, env, "HEAD "+wire.ListenPath(id)+" HTTP/1.1\r\nHost: x\r\n\r\n", "HEAD"); code != 405 || hh["Allow"] != "GET" {
		t.Fatalf("HEAD while listenersFull is true: %d %v", code, hh)
	}
	// the listener that was already connected is not cut: it receives the next chunk
	_ = up.WriteChunk(wire.ChunkJoinable, testkit.SeqPayload(2, 16))
	if _, err := l1.ReadSeq(16, 3*time.Second); err != nil {
		t.Fatalf("a connected listener was cut by listenersFull: %v", err)
	}

	// the latest message decides: an update that omits the member clears it, and a new listener is admitted again
	updateListenersFull(t, p, id, nil, nil)
	l2 := listen(t, env, id)
	if l2.Resp.StatusCode != 200 {
		t.Fatalf("a listener after an update that omits the member: %d", l2.Resp.StatusCode)
	}
}

func TestListenersFullIsHonouredWhateverMaxListenersSays(t *testing.T) {
	env := relayEnv(t, nil)
	yes := true
	one, zero, four := 1, 0, 4
	for _, tc := range []struct {
		name string
		max  *int
	}{
		{"no maxListeners", nil},
		{"maxListeners 0, no cap", &zero},
		{"maxListeners 1", &one},
		{"maxListeners 4, room left by the arithmetic", &four},
	} {
		p, id, _ := startListenersFullBroadcast(t, env, tc.max, &yes)
		if code, h := statusOf(t, env, getRequest(id), "GET"); code != 503 || h["Retry-After"] != "2" {
			t.Fatalf("%s: a start with listenersFull true admitted a relay listener: %d %v", tc.name, code, h)
		}
		if c, r, _ := env.OutsiderConnect(&wire.Connect{BroadcastID: id, Scheme: "http"}); c != nil {
			t.Fatalf("%s: a start with listenersFull true brokered a tunnel: %+v", tc.name, r)
		} else {
			refusedWith(t, r, wire.ReasonUnavailable)
		}
		// an update that repeats true keeps the broadcast shut, the figure alone changes nothing
		updateListenersFull(t, p, id, tc.max, &yes)
		if code, _ := statusOf(t, env, getRequest(id), "GET"); code != 503 {
			t.Fatalf("%s: an update that repeats true opened the broadcast: %d", tc.name, code)
		}
		// an update that omits the member clears it; the figure it leaves is the producer's own cap again
		updateListenersFull(t, p, id, tc.max, nil)
		l := listen(t, env, id)
		if l.Resp.StatusCode != 200 {
			t.Fatalf("%s: an update that omits the member must clear it: %d", tc.name, l.Resp.StatusCode)
		}
		l.Close()
	}
}
