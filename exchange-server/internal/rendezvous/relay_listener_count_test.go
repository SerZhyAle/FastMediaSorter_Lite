package rendezvous_test

import (
	"slices"
	"testing"
	"time"

	"fms/exchange-server/internal/rendezvous"
	"fms/exchange-server/internal/testkit"
	"fms/exchange-server/internal/wire"
)

func listenerCountEnv(t *testing.T, interval time.Duration) *testkit.Env {
	t.Helper()
	o := looseOpts("alice")
	o.WithRelay = true
	o.PublicEndpoint = "203.0.113.5:22022"
	o.RelayListenerCount = true
	o.RelayConfig = func(c *rendezvous.RelayConfig) {
		c.Grace = 120 * time.Millisecond
		if interval > 0 {
			c.ListenerCountInterval = interval
		}
	}
	return testkit.StartServer(t, o)
}

func startCountedUpload(t *testing.T, env *testkit.Env, maxListeners *int, listenerCount *bool) (*testkit.Producer, string, *testkit.Conn) {
	t.Helper()
	p := env.NewProducer("alice", "ssh-secret")
	if err := p.Start(); err != nil {
		t.Fatal(err)
	}
	t.Cleanup(p.Close)
	id := wire.NewID()
	r, err := p.Control().Request(&wire.BroadcastStart{
		Broadcast:     testkit.BroadcastJSON(id, "VIDEO_AUDIO", "Screen"),
		MaxListeners:  maxListeners,
		ListenerCount: listenerCount,
	}, 5*time.Second, wire.TypeBroadcastStarted, wire.TypeRefused)
	if err != nil {
		t.Fatal(err)
	}
	if ref, ok := r.(*wire.Refused); ok {
		t.Fatalf("broadcast-start refused: %s", ref.Reason)
	}
	up, ans, err := p.Upload(id, "video/mp2t")
	if err != nil || up == nil {
		t.Fatalf("upload: %v %+v", err, ans)
	}
	t.Cleanup(func() { _ = up.Close() })
	_ = up.WriteChunk(wire.ChunkJoinable, testkit.SeqPayload(1, 16))
	waitBytesIn(t, env, id, 16)
	return p, id, up
}

func awaitListenerCount(t *testing.T, p *testkit.Producer, id string, timeout time.Duration) int {
	t.Helper()
	frame, err := p.Control().Await(timeout, wire.TypeBroadcastListeners)
	if err != nil {
		t.Fatalf("expected broadcast-listeners frame: %v", err)
	}
	m, ok := frame.(*wire.BroadcastListeners)
	if !ok || m.BroadcastID != id {
		t.Fatalf("unexpected broadcast-listeners frame: %+v", frame)
	}
	return m.RelayListeners
}

func TestRelayListenerCountFeatureAndLifecycle(t *testing.T) {
	if rendezvous.DefaultListenerCountInterval != 500*time.Millisecond {
		t.Fatalf("unexpected default interval: %v", rendezvous.DefaultListenerCountInterval)
	}
	env := listenerCountEnv(t, 60*time.Millisecond)
	p := env.NewProducer("alice", "ssh-secret")
	rawEnrolled, err := p.Enroll()
	if err != nil {
		t.Fatal(err)
	}
	t.Cleanup(p.Close)
	en, ok := rawEnrolled.(*wire.Enrolled)
	if !ok {
		t.Fatalf("expected enrolled, got %+v", rawEnrolled)
	}
	if !slices.Contains(en.Features, wire.FeatureRelayListenerCount) {
		t.Fatalf("expected feature %q in %v", wire.FeatureRelayListenerCount, en.Features)
	}
	if err := p.Control().Send(&wire.Subscribe{}); err != nil {
		t.Fatal(err)
	}
	id := wire.NewID()
	r, err := p.Control().Request(&wire.BroadcastStart{
		Broadcast:     testkit.BroadcastJSON(id, "VIDEO_AUDIO", "Screen"),
		MaxListeners:  intPtr(1),
		ListenerCount: boolPtr(true),
	}, 5*time.Second, wire.TypeBroadcastStarted, wire.TypeRefused)
	if err != nil {
		t.Fatal(err)
	}
	if ref, ok := r.(*wire.Refused); ok {
		t.Fatalf("broadcast-start refused: %s", ref.Reason)
	}
	up, ans, err := p.Upload(id, "video/mp2t")
	if err != nil || up == nil {
		t.Fatalf("upload: %v %+v", err, ans)
	}
	t.Cleanup(func() { _ = up.Close() })
	_ = up.WriteChunk(wire.ChunkJoinable, testkit.SeqPayload(1, 16))
	waitBytesIn(t, env, id, 16)

	// Fill 1: broadcast-start with listenerCount:true sends current figure (0) immediately.
	if got := awaitListenerCount(t, p, id, 2*time.Second); got != 0 {
		t.Fatalf("expected initial relayListeners=0, got %d", got)
	}

	// Admitted relay listener raises figure to 1.
	l1 := listen(t, env, id)
	if got := awaitListenerCount(t, p, id, 2*time.Second); got != 1 {
		l1.Close()
		t.Fatalf("expected relayListeners=1 after admit, got %d", got)
	}

	// Refused listener (503) and HEAD request (405) do not change figure.
	if code, _ := statusOf(t, env, getRequest(id), "GET"); code != 503 {
		l1.Close()
		t.Fatalf("expected 503 when full, got %d", code)
	}
	if code, _ := statusOf(t, env, "HEAD "+wire.ListenPath(id)+" HTTP/1.1\r\nHost: x\r\n\r\n", "HEAD"); code != 405 {
		l1.Close()
		t.Fatalf("expected 405 on HEAD, got %d", code)
	}
	if _, err := p.Control().Await(120*time.Millisecond, wire.TypeBroadcastListeners); err == nil {
		l1.Close()
		t.Fatal("refused listener or HEAD must not emit broadcast-listeners")
	}

	// Replaced upload keeps listeners counted.
	up2, ans, err := p.Upload(id, "video/mp2t")
	if err != nil || up2 == nil {
		l1.Close()
		t.Fatalf("replacement upload: %v %+v", err, ans)
	}
	t.Cleanup(func() { _ = up2.Close() })
	_ = up2.WriteChunk(wire.ChunkJoinable, testkit.SeqPayload(2, 16))
	_ = up.Close()
	if n := env.Relay.Listeners(id); n != 1 {
		l1.Close()
		t.Fatalf("replacement upload dropped listener: %d", n)
	}

	// Fill 1: broadcast-update with listenerCount:true sends current figure (1) right away.
	if err := p.Control().Send(&wire.BroadcastUpdate{
		Broadcast:     testkit.BroadcastJSON(id, "VIDEO_AUDIO", "Screen 2"),
		ListenerCount: boolPtr(true),
	}); err != nil {
		l1.Close()
		t.Fatal(err)
	}
	if got := awaitListenerCount(t, p, id, 2*time.Second); got != 1 {
		l1.Close()
		t.Fatalf("expected relayListeners=1 after update with listenerCount:true, got %d", got)
	}

	// Update omitting listenerCount keeps it enabled; closing listener emits 0.
	if err := p.Control().Send(&wire.BroadcastUpdate{
		Broadcast: testkit.BroadcastJSON(id, "VIDEO_AUDIO", "Screen 3"),
	}); err != nil {
		l1.Close()
		t.Fatal(err)
	}
	l1.Close()
	if got := awaitListenerCount(t, p, id, 2*time.Second); got != 0 {
		t.Fatalf("expected relayListeners=0 after release, got %d", got)
	}

	// Update with listenerCount:false stops further frames.
	if err := p.Control().Send(&wire.BroadcastUpdate{
		Broadcast:     testkit.BroadcastJSON(id, "VIDEO_AUDIO", "Screen 4"),
		ListenerCount: boolPtr(false),
	}); err != nil {
		t.Fatal(err)
	}
	if _, err := p.Control().Request(&wire.Keepalive{}, 2*time.Second, wire.TypeKeepalive); err != nil {
		t.Fatal(err)
	}
	l2 := listen(t, env, id)
	defer l2.Close()
	if _, err := p.Control().Await(150*time.Millisecond, wire.TypeBroadcastListeners); err == nil {
		t.Fatal("broadcast-update with listenerCount:false must suppress further frames")
	}
}

func TestRelayListenerCountRateLimitsWithTrailingFlushAndGraceZero(t *testing.T) {
	env := listenerCountEnv(t, 80*time.Millisecond)
	p, id, up := startCountedUpload(t, env, intPtr(4), boolPtr(true))
	if got := awaitListenerCount(t, p, id, 2*time.Second); got != 0 {
		t.Fatalf("expected initial 0, got %d", got)
	}

	// Admit two listeners rapidly and drop the first within the coalescing window: trailing flush sends latest (1).
	l1 := listen(t, env, id)
	if got := awaitListenerCount(t, p, id, 2*time.Second); got != 1 {
		l1.Close()
		t.Fatalf("expected 1 on first admit, got %d", got)
	}
	l2 := listen(t, env, id)
	l3 := listen(t, env, id)
	defer l2.Close()
	defer l3.Close()
	l1.Close()
	eventually(t, "relay holds 2 listeners", func() bool { return env.Relay.Listeners(id) == 2 })
	if got := awaitListenerCount(t, p, id, 2*time.Second); got != 2 {
		t.Fatalf("expected trailing flush to deliver latest count 2, got %d", got)
	}

	// Grace expiry emits 0 while the control stream stays open.
	_ = up.Close()
	if got := awaitListenerCount(t, p, id, 2*time.Second); got != 0 {
		t.Fatalf("expected 0 on grace expiry, got %d", got)
	}
}

func TestRelayListenerCountOmittedWhenNotRequested(t *testing.T) {
	env := listenerCountEnv(t, 60*time.Millisecond)
	p, id, _ := startCountedUpload(t, env, nil, nil)
	l := listen(t, env, id)
	defer l.Close()
	if _, err := p.Control().Await(150*time.Millisecond, wire.TypeBroadcastListeners); err == nil {
		t.Fatal("unflagged broadcast must not receive broadcast-listeners")
	}
}
