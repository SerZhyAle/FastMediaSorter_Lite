package rendezvous

import (
	"fmt"
	"sync"
	"time"

	"fms/exchange-server/internal/logx"
)

// Per-device operational and audit log coalescer for control-stream connects / replacements
// (FMSWIN-0981, DEVICE-EXCHANGE 1.41 section 65 item IL). A single flapping device that
// reconnects repeatedly must not fill and rotate out the operational history of every other device.
const (
	connectLogWindow     = 60 * time.Second
	connectLogBurst      = 3
	connectLogMaxDevices = 1024
	connectLogIdleTTL    = 10 * time.Minute
)

type connectLogState struct {
	windowStart time.Time
	count       int
	suppressed  int
	lastAddr    string
	lastSeen    time.Time
	lastAudit   logx.AuditEvent
	hasAudit    bool
}

type connectLogSummary struct {
	deviceID   string
	addr       string
	suppressed int
	audit      logx.AuditEvent
	hasAudit   bool
}

type connectLogLimiter struct {
	mu         sync.Mutex
	window     time.Duration
	burst      int
	maxDevices int
	idleTTL    time.Duration
	devices    map[string]*connectLogState
}

func newConnectLogLimiter() *connectLogLimiter {
	return &connectLogLimiter{
		window:     connectLogWindow,
		burst:      connectLogBurst,
		maxDevices: connectLogMaxDevices,
		idleTTL:    connectLogIdleTTL,
		devices:    map[string]*connectLogState{},
	}
}

// AllowConnect decides whether one control-stream connect / replacement for deviceID should emit
// its full `online` + `device.connect` log lines or be coalesced into the current window. When a
// previous window rolled over with suppressed events, summaries holds the summary to emit.
func (l *connectLogLimiter) AllowConnect(deviceID, addr string, ev logx.AuditEvent, now time.Time) (emit bool, summaries []connectLogSummary) {
	l.mu.Lock()
	defer l.mu.Unlock()

	st := l.devices[deviceID]
	if st == nil {
		if len(l.devices) >= l.maxDevices {
			if evicted := l.evictOldestLocked(); evicted != nil {
				summaries = append(summaries, *evicted)
			}
		}
		st = &connectLogState{windowStart: now}
		l.devices[deviceID] = st
	} else if now.Sub(st.windowStart) >= l.window {
		if st.suppressed > 0 {
			summaries = append(summaries, st.takeSummary(deviceID))
		}
		st.windowStart = now
		st.count = 0
		st.suppressed = 0
	}

	st.count++
	st.lastSeen = now
	st.lastAddr = addr
	st.lastAudit = ev
	st.hasAudit = true

	if st.count <= l.burst {
		return true, summaries
	}
	st.suppressed++
	return false, summaries
}

// Sweep emits pending suppressed summaries whose window elapsed and evicts idle device trackers.
func (l *connectLogLimiter) Sweep(now time.Time) []connectLogSummary {
	l.mu.Lock()
	defer l.mu.Unlock()

	var out []connectLogSummary
	for id, st := range l.devices {
		if st.suppressed > 0 && now.Sub(st.windowStart) >= l.window {
			out = append(out, st.takeSummary(id))
			st.windowStart = now
			st.count = 0
			st.suppressed = 0
		}
		if now.Sub(st.lastSeen) >= l.idleTTL {
			if st.suppressed > 0 {
				out = append(out, st.takeSummary(id))
			}
			delete(l.devices, id)
		}
	}
	return out
}

// FlushAll returns every pending suppressed summary and clears the tracker (called on shutdown).
func (l *connectLogLimiter) FlushAll() []connectLogSummary {
	l.mu.Lock()
	defer l.mu.Unlock()

	var out []connectLogSummary
	for id, st := range l.devices {
		if st.suppressed > 0 {
			out = append(out, st.takeSummary(id))
		}
		delete(l.devices, id)
	}
	return out
}

func (l *connectLogLimiter) evictOldestLocked() *connectLogSummary {
	var oldestID string
	var oldest *connectLogState
	for id, st := range l.devices {
		if oldest == nil || st.lastSeen.Before(oldest.lastSeen) {
			oldestID = id
			oldest = st
		}
	}
	if oldest == nil {
		return nil
	}
	var sum *connectLogSummary
	if oldest.suppressed > 0 {
		s := oldest.takeSummary(oldestID)
		sum = &s
	}
	delete(l.devices, oldestID)
	return sum
}

func (s *connectLogState) takeSummary(deviceID string) connectLogSummary {
	return connectLogSummary{
		deviceID:   deviceID,
		addr:       s.lastAddr,
		suppressed: s.suppressed,
		audit:      s.lastAudit,
		hasAudit:   s.hasAudit,
	}
}

func (e *Engine) emitConnectSummary(s connectLogSummary) {
	if s.suppressed <= 0 {
		return
	}
	e.cfg.Log.Warn("online-suppressed", logx.Device(s.deviceID), logx.Addr(s.addr), logx.Int("suppressed", s.suppressed))
	if s.hasAudit {
		ev := s.audit
		ev.Op = "device.connect.suppressed"
		ev.Status = logx.AuditStatusOK
		ev.Details = fmt.Sprintf("suppressed %d rapid reconnects", s.suppressed)
		e.audit(ev)
	}
}
