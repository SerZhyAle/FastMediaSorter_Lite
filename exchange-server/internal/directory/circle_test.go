package directory

import (
	"encoding/json"
	"errors"
	"strings"
	"testing"
	"time"

	"fms/exchange-server/internal/wire"
)

func TestDirectoryCircleLifecycle(t *testing.T) {
	now := time.Date(2026, 12, 26, 12, 0, 0, 0, time.UTC)
	d := New(Options{Now: func() time.Time { return now }})

	circle1 := json.RawMessage(`{"v":1,"id":"24Ns3GBEVMb94CSQCJMrog","epoch":1,"tag":"zKcLnzT0t-GGImh3_169nU06KVjIKWOsJ9pjxPFOaeA","extra":true}`)
	d.DeviceEnrolled(DeviceInfo{
		ID: devA1, Account: alice, Name: "PC", Product: "fms-windows",
		Capabilities: []string{wire.E2ECapability, wire.CapabilityCircle},
		Circle:       circle1,
	})
	d.DeviceEnrolled(DeviceInfo{
		ID: devA2, Account: alice, Name: "OldPhone", Product: "fms-android",
		Capabilities: []string{wire.E2ECapability},
	})

	s1 := &fakeSink{name: "devA1"}
	s2 := &fakeSink{name: "devA2"}
	d.Online(alice, devA1, s1)
	d.Online(alice, devA2, s2)
	d.Subscribe(alice, devA2, s2)
	s2.reset()

	// Snapshot includes opaque circle with unknown inner member.
	rev0, devs, _, _ := d.Snapshot(alice)
	if !strings.Contains(string(devs[0]), `"circle":{`) || !strings.Contains(string(devs[0]), `"extra":true`) {
		t.Fatalf("snapshot missing circle or unknown member: %s", devs[0])
	}

	// Update circle bumps revision and pushes changed.
	circle2 := json.RawMessage(`{"v":1,"id":"24Ns3GBEVMb94CSQCJMrog","epoch":2,"tag":"5qjM4-3bNvJLBW3vRxzVvEAnTYIrHwoJW-oW9zenUO0"}`)
	if err := d.SetDeviceCircle(alice, devA1, circle2); err != nil {
		t.Fatal(err)
	}
	rev1, devs, _, _ := d.Snapshot(alice)
	if rev1 != rev0+1 {
		t.Fatalf("expected revision %d, got %d", rev0+1, rev1)
	}
	if !strings.Contains(string(devs[0]), `"epoch":2`) {
		t.Fatalf("snapshot missing updated epoch: %s", devs[0])
	}
	ch := s2.changes(t)
	if len(ch) != 1 || ch[0].Revision != rev1 || len(ch[0].Upserts.Devices) != 1 {
		t.Fatalf("expected 1 changed push at rev %d, got %+v", rev1, ch)
	}

	// Clear circle with null bumps revision and omits circle member.
	s2.reset()
	if err := d.SetDeviceCircle(alice, devA1, json.RawMessage("null")); err != nil {
		t.Fatal(err)
	}
	rev2, devs, _, _ := d.Snapshot(alice)
	if rev2 != rev1+1 {
		t.Fatalf("expected revision %d, got %d", rev1+1, rev2)
	}
	if strings.Contains(string(devs[0]), `"circle"`) {
		t.Fatalf("cleared circle still present in snapshot: %s", devs[0])
	}
	ch = s2.changes(t)
	if len(ch) != 1 || ch[0].Revision != rev2 {
		t.Fatalf("expected 1 changed push on clear at rev %d, got %+v", rev2, ch)
	}

	// Malformed/oversized circle returns ErrMalformed; unknown device returns ErrNoDevice.
	if err := d.SetDeviceCircle(alice, devA1, json.RawMessage(`{"v":2}`)); !errors.Is(err, ErrMalformed) {
		t.Fatalf("expected ErrMalformed, got %v", err)
	}
	if err := d.SetDeviceCircle(alice, devB1, json.RawMessage("null")); !errors.Is(err, ErrNoDevice) {
		t.Fatalf("expected ErrNoDevice, got %v", err)
	}

	// CircleTarget and DeviceHasCapability.
	if sink, reason := d.CircleTarget(alice, devA1); sink != s1 || reason != "" {
		t.Fatalf("expected devA1 circle target, got sink=%v reason=%q", sink, reason)
	}
	if sink, reason := d.CircleTarget(alice, devA2); sink != nil || reason != wire.ScheduleReasonUnsupported {
		t.Fatalf("expected unsupported for devA2, got sink=%v reason=%q", sink, reason)
	}
	if sink, reason := d.CircleTarget(alice, devB1); sink != nil || reason != wire.ScheduleReasonUnavailable {
		t.Fatalf("expected unavailable for devB1, got sink=%v reason=%q", sink, reason)
	}
	if exists, has := d.DeviceHasCapability(alice, devA1, wire.CapabilityCircle); !exists || !has {
		t.Fatalf("expected devA1 to have circle-v1, got exists=%v has=%v", exists, has)
	}
	if exists, has := d.DeviceHasCapability(alice, devA2, wire.CapabilityCircle); !exists || has {
		t.Fatalf("expected devA2 to lack circle-v1, got exists=%v has=%v", exists, has)
	}
	if exists, _ := d.DeviceHasCapability(alice, devB1, wire.CapabilityCircle); exists {
		t.Fatal("expected devB1 not to exist in alice")
	}
}
