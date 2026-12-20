package rendezvous

import (
	"testing"
	"time"

	"fms/exchange-server/internal/logx"
)

func TestConnectLogLimiterBurstSuppressionAndRolloverSummary(t *testing.T) {
	lim := newConnectLogLimiter()
	t0 := time.Date(2026, 12, 19, 12, 0, 0, 0, time.UTC)
	ev := logx.AuditEvent{Op: "device.connect", Actor: "alice", Device: "dev-A", Remote: "127.0.0.1:1234", Transport: "TLS-stream"}

	// First connectLogBurst (3) connects within 60 s emit normally.
	for i := 0; i < connectLogBurst; i++ {
		emit, sums := lim.AllowConnect("dev-A", "127.0.0.1", ev, t0.Add(time.Duration(i)*time.Second))
		if !emit || len(sums) != 0 {
			t.Fatalf("attempt %d: emit=%v summaries=%d, want true / 0", i, emit, len(sums))
		}
	}
	// Next 7 rapid reconnects within the same window are suppressed.
	for i := 0; i < 7; i++ {
		emit, sums := lim.AllowConnect("dev-A", "127.0.0.1", ev, t0.Add(time.Duration(connectLogBurst+i)*time.Second))
		if emit || len(sums) != 0 {
			t.Fatalf("suppressed %d: emit=%v summaries=%d, want false / 0", i, emit, len(sums))
		}
	}
	// A different device is unaffected by dev-A's flapping.
	emitOther, sumsOther := lim.AllowConnect("dev-B", "127.0.0.2", ev, t0.Add(15*time.Second))
	if !emitOther || len(sumsOther) != 0 {
		t.Fatalf("other device: emit=%v summaries=%d, want true / 0", emitOther, len(sumsOther))
	}
	// Next connect after window rollover emits the suppressed summary (7) and reopens burst.
	emit, sums := lim.AllowConnect("dev-A", "127.0.0.1", ev, t0.Add(connectLogWindow+time.Second))
	if !emit || len(sums) != 1 || sums[0].deviceID != "dev-A" || sums[0].suppressed != 7 {
		t.Fatalf("after rollover: emit=%v summaries=%+v", emit, sums)
	}
}

func TestConnectLogLimiterSweepAndBoundedCapacity(t *testing.T) {
	lim := newConnectLogLimiter()
	lim.maxDevices = 3
	t0 := time.Date(2026, 12, 19, 12, 0, 0, 0, time.UTC)
	ev := logx.AuditEvent{Op: "device.connect", Actor: "alice", Transport: "TLS-stream"}

	// Fill capacity with 3 devices; dev-0 suppresses 2 reconnects.
	for i := 0; i < connectLogBurst+2; i++ {
		lim.AllowConnect("dev-0", "10.0.0.1", ev, t0)
	}
	lim.AllowConnect("dev-1", "10.0.0.2", ev, t0.Add(time.Second))
	lim.AllowConnect("dev-2", "10.0.0.3", ev, t0.Add(2*time.Second))

	// Adding a 4th device evicts oldest (dev-0) and flushes its suppressed count (2).
	emit, sums := lim.AllowConnect("dev-3", "10.0.0.4", ev, t0.Add(3*time.Second))
	if !emit || len(sums) != 1 || sums[0].deviceID != "dev-0" || sums[0].suppressed != 2 {
		t.Fatalf("eviction: emit=%v summaries=%+v", emit, sums)
	}
	if len(lim.devices) != 3 {
		t.Fatalf("bounded size = %d, want 3", len(lim.devices))
	}

	// Suppress 4 reconnects on dev-1, then advance past window for Sweep to flush summary.
	for i := 0; i < connectLogBurst+3; i++ {
		lim.AllowConnect("dev-1", "10.0.0.2", ev, t0.Add(4*time.Second))
	}
	swept := lim.Sweep(t0.Add(connectLogWindow + 10*time.Second))
	if len(swept) != 1 || swept[0].deviceID != "dev-1" || swept[0].suppressed != 4 {
		t.Fatalf("sweep summary: %+v", swept)
	}

	// Idle eviction after connectLogIdleTTL removes all idle trackers.
	_ = lim.Sweep(t0.Add(connectLogIdleTTL + time.Minute))
	if len(lim.devices) != 0 {
		t.Fatalf("idle devices left after TTL: %d", len(lim.devices))
	}

	// FlushAll drains pending suppressed counts on shutdown.
	for i := 0; i < connectLogBurst+5; i++ {
		lim.AllowConnect("dev-final", "10.0.0.9", ev, t0.Add(connectLogIdleTTL+2*time.Minute))
	}
	flushed := lim.FlushAll()
	if len(flushed) != 1 || flushed[0].deviceID != "dev-final" || flushed[0].suppressed != 5 {
		t.Fatalf("FlushAll: %+v", flushed)
	}
	if len(lim.devices) != 0 {
		t.Fatalf("FlushAll left %d devices", len(lim.devices))
	}
}
