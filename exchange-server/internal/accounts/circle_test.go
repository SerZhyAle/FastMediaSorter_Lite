package accounts

import (
	"encoding/json"
	"strings"
	"testing"
	"time"

	"fms/exchange-server/internal/wire"
)

func TestCirclePolicyDefaults(t *testing.T) {
	p := DefaultPolicy()
	if p.Defaults.CircleBoxesPerAccount != 32 || p.Defaults.CircleBytesPerAccount != 4194304 {
		t.Fatalf("unexpected policy defaults: %+v", p.Defaults)
	}
	dir := t.TempDir()
	s, err := Open(Options{Dir: dir, Params: cheap, PaceInterval: -1})
	if err != nil {
		t.Fatal(err)
	}
	lim := s.LimitsFor("alice")
	if lim.CircleBoxesPerAccount != 32 || lim.CircleBytesPerAccount != 4194304 {
		t.Fatalf("LimitsFor defaults mismatch: %+v", lim)
	}
}

func TestChangePasswordKeepDevices(t *testing.T) {
	now := time.Date(2026, 12, 26, 12, 0, 0, 0, time.UTC)
	dir := t.TempDir()
	s, err := Open(Options{Dir: dir, Now: func() time.Time { return now }, Params: cheap, PaceInterval: -1})
	if err != nil {
		t.Fatal(err)
	}
	if _, err := s.AddAccount("alice", "OldPassw0rd1"); err != nil {
		t.Fatal(err)
	}
	d1, err := s.Enroll(EnrollSpec{Account: "alice", DeviceID: wire.NewID(), Name: "PC", Product: "fms-windows"})
	if err != nil {
		t.Fatal(err)
	}
	d2, err := s.Enroll(EnrollSpec{Account: "alice", DeviceID: wire.NewID(), Name: "Phone", Product: "fms-android"})
	if err != nil {
		t.Fatal(err)
	}
	code, _, err := s.NewPairingCode("alice")
	if err != nil {
		t.Fatal(err)
	}

	newHash, err := s.HashPassword("NewPassw0rd2")
	if err != nil {
		t.Fatal(err)
	}
	newTok, signedOut, err := s.ChangePasswordWithOptions("alice", newHash, d1.Device.ID, true)
	if err != nil {
		t.Fatal(err)
	}
	if len(signedOut) != 0 {
		t.Fatalf("keepDevices=true signed out devices: %v", signedOut)
	}
	if newTok == d1.Token {
		t.Fatal("caller deviceToken was not rotated")
	}
	if !s.VerifyPassword("alice", "NewPassw0rd2") || s.VerifyPassword("alice", "OldPassw0rd1") {
		t.Fatal("password hash was not updated")
	}
	if _, st := s.Hello(d1.Device.ID, newTok); st != HelloOK {
		t.Fatalf("caller new token failed: %v", st)
	}
	if _, st := s.Hello(d1.Device.ID, d1.Token); st != HelloBad {
		t.Fatalf("caller old token should fail: %v", st)
	}
	if _, st := s.Hello(d2.Device.ID, d2.Token); st != HelloOK {
		t.Fatalf("other device token should stay valid with keepDevices=true: %v", st)
	}
	if s.RedeemPairingCode("alice", code) {
		t.Fatal("outstanding pairing code was not burned with keepDevices=true")
	}

	// Absent/false preserves item AT unchanged: other devices are signed out.
	thirdHash, err := s.HashPassword("ThirdPassw0rd3")
	if err != nil {
		t.Fatal(err)
	}
	newTok2, signedOut2, err := s.ChangePassword("alice", thirdHash, d1.Device.ID)
	if err != nil {
		t.Fatal(err)
	}
	if len(signedOut2) != 1 || signedOut2[0] != d2.Device.ID {
		t.Fatalf("ChangePassword should sign out d2, got %v", signedOut2)
	}
	if _, st := s.Hello(d1.Device.ID, newTok2); st != HelloOK {
		t.Fatalf("caller rotated token failed: %v", st)
	}
	if _, st := s.Hello(d2.Device.ID, d2.Token); st != HelloSignedOut {
		t.Fatalf("d2 should be HelloSignedOut, got %v", st)
	}

	// Operator password reset still signs out every device including caller.
	revoked, err := s.SetPassword("alice", "AdminResetPw4")
	if err != nil {
		t.Fatal(err)
	}
	if len(revoked) != 2 {
		t.Fatalf("operator reset should sign out all 2 devices, got %v", revoked)
	}
	if _, st := s.Hello(d1.Device.ID, newTok2); st != HelloSignedOut {
		t.Fatalf("caller should be signed out by operator reset, got %v", st)
	}
}

func TestDeviceCirclePersistence(t *testing.T) {
	dir := t.TempDir()
	s, err := Open(Options{Dir: dir, Params: cheap, PaceInterval: -1})
	if err != nil {
		t.Fatal(err)
	}
	if _, err := s.AddAccount("alice", "ValidPassw0rd1"); err != nil {
		t.Fatal(err)
	}
	circleRaw := json.RawMessage(`{"v":1,"id":"24Ns3GBEVMb94CSQCJMrog","epoch":1,"tag":"zKcLnzT0t-GGImh3_169nU06KVjIKWOsJ9pjxPFOaeA","extra":"keep"}`)
	devID := wire.NewID()
	if _, err := s.Enroll(EnrollSpec{
		Account: "alice", DeviceID: devID, Name: "PC", Product: "fms-windows",
		Capabilities: []string{wire.E2ECapability, wire.CapabilityCircle},
		Circle:       circleRaw,
	}); err != nil {
		t.Fatal(err)
	}
	// Re-enrolling without circle keeps existing circle record.
	if _, err := s.Enroll(EnrollSpec{
		Account: "alice", DeviceID: devID, Name: "PC", Product: "fms-windows",
		Capabilities: []string{wire.E2ECapability, wire.CapabilityCircle},
	}); err != nil {
		t.Fatal(err)
	}
	d, ok := s.Device("alice", devID)
	if !ok || !strings.Contains(string(d.Circle), `"extra":"keep"`) {
		t.Fatalf("expected persisted circle with unknown inner member, got %s", d.Circle)
	}

	// Reopen store and verify persistence.
	s2, err := Open(Options{Dir: dir, Params: cheap, PaceInterval: -1})
	if err != nil {
		t.Fatal(err)
	}
	d2, ok := s2.Device("alice", devID)
	var parsed map[string]any
	if !ok || json.Unmarshal(d2.Circle, &parsed) != nil || parsed["epoch"] != float64(1) || parsed["extra"] != "keep" {
		t.Fatalf("circle did not persist across reopen: %s", d2.Circle)
	}
	// Clear with null.
	if err := s2.SetDeviceCircle("alice", devID, json.RawMessage("null")); err != nil {
		t.Fatal(err)
	}
	d3, ok := s2.Device("alice", devID)
	if !ok || len(d3.Circle) != 0 {
		t.Fatalf("expected cleared circle, got %s", d3.Circle)
	}
}
