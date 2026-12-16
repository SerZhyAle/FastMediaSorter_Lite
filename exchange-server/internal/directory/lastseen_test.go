package directory

import (
	"testing"
	"time"

	"fms/exchange-server/internal/wire"
)

// lastSeenOf reads the device's lastSeen from the presence record.
func lastSeenOf(t *testing.T, e *env, id string) string {
	t.Helper()
	_, ds, _, _ := e.d.Snapshot(alice)
	for _, d := range recordsOf(ds) {
		if got, _ := d.Str("deviceId"); got == id {
			s, _ := d.Str("lastSeen")
			return s
		}
	}
	t.Fatalf("device %s not in the snapshot", id)
	return ""
}

// A window that ran out records when the device was last heard, not the moment it ran out (7.3).
func TestOfflineAtRecordsTheTimeTheDeviceWasLastHeard(t *testing.T) {
	e := newEnv(t, nil)
	s := e.online(alice, devA1)
	heard := e.ck.Now().Add(90 * time.Second)
	e.ck.Add(350 * time.Second)
	e.d.OfflineAt(alice, devA1, s, heard)
	if got, want := lastSeenOf(t, e, devA1), wire.FormatTime(heard); got != want {
		t.Fatalf("lastSeen = %s, want the last-heard time %s", got, want)
	}
}

// With no last-heard time (a zero one) the record keeps its old meaning: now.
func TestOfflineWithoutHeardTimeRecordsNow(t *testing.T) {
	e := newEnv(t, nil)
	s := e.online(alice, devA1)
	e.ck.Add(60 * time.Second)
	e.d.Offline(alice, devA1, s)
	if got, want := lastSeenOf(t, e, devA1), wire.FormatTime(e.ck.Now()); got != want {
		t.Fatalf("lastSeen = %s, want now %s", got, want)
	}
}
