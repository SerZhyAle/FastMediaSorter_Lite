package rendezvous_test

import (
	"testing"
	"time"

	"fms/exchange-server/internal/rendezvous"
	"fms/exchange-server/internal/testkit"
	"fms/exchange-server/internal/wire"
)

func boolPtr(v bool) *bool { return &v }

func startHintUpload(t *testing.T, env *testkit.Env, mode string, maxListeners *int, keyframeHint *bool) (*testkit.Producer, string, *testkit.Conn) {
	t.Helper()
	p := env.NewProducer("alice", "ssh-secret")
	if err := p.Start(); err != nil {
		t.Fatal(err)
	}
	t.Cleanup(p.Close)
	id := wire.NewID()
	r, err := p.Control().Request(&wire.BroadcastStart{
		Broadcast:    testkit.BroadcastJSON(id, mode, "Camera"),
		MaxListeners: maxListeners,
		KeyframeHint: keyframeHint,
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

func TestRelayKeyframeHintFollowsAdmittedListenerRateLimitAndRequests(t *testing.T) {
	if rendezvous.DefaultKeyframeHintInterval != 500*time.Millisecond {
		t.Fatalf("unexpected default interval: %v", rendezvous.DefaultKeyframeHintInterval)
	}
	env, clk := authRelay(t)
	p, id, _ := startHintUpload(t, env, "VIDEO_ONLY", intPtr(1), boolPtr(true))

	// First admitted GET triggers broadcast-keyframe-hint carrying only broadcastId.
	l1 := listen(t, env, id)
	defer l1.Close()
	envFrame, err := p.Control().Await(2*time.Second, wire.TypeBroadcastKeyframeHint)
	if err != nil {
		t.Fatalf("expected keyframe hint on first admitted listener: %v", err)
	}
	hint, ok := envFrame.(*wire.BroadcastKeyframeHint)
	if !ok || hint.BroadcastID != id {
		t.Fatalf("unexpected hint: %+v", envFrame)
	}

	// Refused listener (maxListeners=1 full) and HEAD request do not trigger or reset the window.
	if code, _ := statusOf(t, env, getRequest(id), "GET"); code != 503 {
		t.Fatalf("expected 503 when full, got %d", code)
	}
	if code, _ := statusOf(t, env, "HEAD "+wire.ListenPath(id)+" HTTP/1.1\r\nHost: x\r\n\r\n", "HEAD"); code != 405 {
		t.Fatalf("expected 405 on HEAD, got %d", code)
	}
	if _, err := p.Control().Await(150*time.Millisecond, wire.TypeBroadcastKeyframeHint); err == nil {
		t.Fatal("refused listener or HEAD must not trigger keyframe hint")
	}

	l1.Close()
	eventually(t, "listener count returns to 0", func() bool {
		return env.Relay.Listeners(id) == 0
	})

	// Admitted within DefaultKeyframeHintInterval (500 ms): hint is dropped, never queued.
	clk.Add(200 * time.Millisecond)
	l2 := listen(t, env, id)
	if _, err := p.Control().Await(150*time.Millisecond, wire.TypeBroadcastKeyframeHint); err == nil {
		l2.Close()
		t.Fatal("rate-limited hint must be dropped and never queued")
	}
	l2.Close()
	eventually(t, "listener 2 closed", func() bool {
		return env.Relay.Listeners(id) == 0
	})

	// After the 500 ms window expires (total +600 ms from first hint), the next admitted GET receives a hint.
	clk.Add(400 * time.Millisecond)
	l3 := listen(t, env, id)
	defer l3.Close()
	if _, err := p.Control().Await(2*time.Second, wire.TypeBroadcastKeyframeHint); err != nil {
		t.Fatalf("expected hint after rate-limit interval: %v", err)
	}
}

func TestRelayKeyframeHintOmittedWhenNotOptedIn(t *testing.T) {
	env, _ := authRelay(t)
	p, id, _ := startHintUpload(t, env, "AUDIO_ONLY", nil, nil)
	l := listen(t, env, id)
	defer l.Close()
	if _, err := p.Control().Await(150*time.Millisecond, wire.TypeBroadcastKeyframeHint); err == nil {
		t.Fatal("audio-only / unflagged broadcast must not receive broadcast-keyframe-hint")
	}
}
