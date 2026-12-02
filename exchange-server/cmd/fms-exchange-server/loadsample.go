package main

import (
	"context"
	"os"
	"runtime"
	"strconv"
	"strings"
	"time"

	"fms/exchange-server/internal/logx"
)

// loadSampleSeconds is the build default of the load-sample interval for a long-run load study. The
// debug-logging build sets it with -ldflags "-X main.loadSampleSeconds=60" (exchange-server\build.ps1
// -DebugLogging); a release build leaves it at 0, which is off.
var loadSampleSeconds = "0"

// loadSampleEnv overrides the build default on any build: 0 is off, other values are clamped to
// 5..86400 seconds, anything that is not a whole number keeps the build default.
const loadSampleEnv = "FMS_LOAD_SAMPLE_SECONDS"

// loadSampleInterval resolves the interval from the environment value and the build default.
func loadSampleInterval(env, build string) time.Duration {
	seconds := 0
	if n, err := strconv.Atoi(strings.TrimSpace(build)); err == nil {
		seconds = n
	}
	if v := strings.TrimSpace(env); v != "" {
		if n, err := strconv.Atoi(v); err == nil {
			seconds = n
		}
	}
	if seconds <= 0 {
		return 0
	}
	if seconds < 5 {
		seconds = 5
	}
	if seconds > 86400 {
		seconds = 86400
	}
	return time.Duration(seconds) * time.Second
}

// startLoadSampler writes one load-sample line now and one per interval until ctx ends. Counts and
// sizes only: nothing a client sent reaches these lines.
func startLoadSampler(ctx context.Context, log *logx.Logger) {
	every := loadSampleInterval(os.Getenv(loadSampleEnv), loadSampleSeconds)
	if every <= 0 || log == nil {
		return
	}
	log.Info("load-sampling-on", logx.Int("seconds", int(every/time.Second)), logx.Int("cpus", runtime.NumCPU()))
	go func() {
		ticker := time.NewTicker(every)
		defer ticker.Stop()
		writeLoadSample(log)
		for {
			select {
			case <-ctx.Done():
				return
			case <-ticker.C:
				writeLoadSample(log)
			}
		}
	}()
}

func writeLoadSample(log *logx.Logger) {
	var m runtime.MemStats
	runtime.ReadMemStats(&m)
	log.Info("load-sample",
		logx.Int("goroutines", runtime.NumGoroutine()),
		logx.Int("heapAllocKB", int(m.HeapAlloc/1024)),
		logx.Int("heapSysKB", int(m.HeapSys/1024)),
		logx.Int("heapObjects", int(m.HeapObjects)),
		logx.Int("sysKB", int(m.Sys/1024)),
		logx.Int("numGC", int(m.NumGC)),
		logx.Int("gcPauseTotalMs", int(m.PauseTotalNs/1e6)))
}
