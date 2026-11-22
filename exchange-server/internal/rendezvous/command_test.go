package rendezvous_test

import (
	"encoding/json"
	"strings"
	"testing"
	"time"

	"fms/exchange-server/internal/testkit"
	"fms/exchange-server/internal/wire"
)

// Ticket FMSWIN-0373: remote command routing over the exchange (DEVICE-EXCHANGE 1.18 items GC to GF).
// The server forwards command-request and command-result frames without opening boxes,
// enforces the check order of item GC, lists `command` only with `sealed`, and keeps nothing.

func commandEnv(t *testing.T, mutate func(*testkit.Options), logins ...string) *testkit.Env {
	t.Helper()
	if len(logins) == 0 {
		logins = []string{"alice"}
	}
	o := looseOpts(logins...)
	o.Sealed = true
	o.Command = true
	if mutate != nil {
		mutate(&o)
	}
	return testkit.StartServer(t, o)
}

func TestCommandFeatureAdvertisedOnlyWithSealed(t *testing.T) {
	cases := []struct {
		name    string
		sealed  bool
		command bool
		want    bool
	}{
		{"both on", true, true, true},
		{"command on sealed off", false, true, false},
		{"command off sealed on", true, false, false},
		{"both off", false, false, false},
	}
	for _, tc := range cases {
		t.Run(tc.name, func(t *testing.T) {
			env := commandEnv(t, func(o *testkit.Options) {
				o.Sealed = tc.sealed
				o.Command = tc.command
			})
			d := env.NewDevice("alice")
			en := mustEnroll(t, d)
			hasCommand := strings.Contains(","+strings.Join(en.Features, ",")+",", ","+wire.FeatureCommand+",")
			if hasCommand != tc.want {
				t.Fatalf("features %v: got command=%v, want %v", en.Features, hasCommand, tc.want)
			}
		})
	}
}

func TestCommandFramesIgnoredWhenFeatureOff(t *testing.T) {
	env := commandEnv(t, func(o *testkit.Options) {
		o.Command = false
	})
	d := env.NewDevice("alice")
	mustEnroll(t, d)
	ctl, err := d.OnlineQuietly()
	if err != nil {
		t.Fatal(err)
	}
	t.Cleanup(d.Close)

	// An envelope of a type the server does not list is ignored like an unknown type (7.1, EO, GC).
	// The stream stays open.
	req := &wire.CommandRequest{
		ToDeviceID: "any-dev",
		RequestID:  "req-1",
		Box:        json.RawMessage(`{"v":1}`),
	}
	if err := ctl.Send(req); err != nil {
		t.Fatalf("send: %v", err)
	}
	// Send a keepalive to prove stream remains alive and responsive
	if _, err := ctl.Request(&wire.Keepalive{}, 2*time.Second, wire.TypeKeepalive); err != nil {
		t.Fatalf("keepalive after ignored command frame: %v", err)
	}
}

func TestCommandRequestRefusedForGuest(t *testing.T) {
	env := commandEnv(t, nil, "alice")
	// Make a guest account
	if _, _, err := env.Ops.AddAccountKind("visitor", testkit.TestPassword, "guest"); err != nil {
		t.Fatal(err)
	}
	d := env.NewDevice("visitor")
	mustEnroll(t, d)
	ctl, err := d.OnlineQuietly()
	if err != nil {
		t.Fatal(err)
	}
	t.Cleanup(d.Close)

	req := &wire.CommandRequest{
		ToDeviceID: "target-device",
		RequestID:  "req-guest-1",
		Box:        json.RawMessage(`{"v":1}`),
	}
	r, err := ctl.Request(req, 3*time.Second, wire.TypeCommandResult, wire.TypeRefused)
	if err != nil {
		t.Fatalf("request: %v", err)
	}
	res, ok := r.(*wire.CommandResult)
	if !ok {
		t.Fatalf("expected *wire.CommandResult, got %T (%+v)", r, r)
	}
	if res.Reason != wire.CommandReasonNotPermitted {
		t.Fatalf("expected reason %q, got %q", wire.CommandReasonNotPermitted, res.Reason)
	}
	if res.RequestID != "req-guest-1" {
		t.Fatalf("expected requestId req-guest-1, got %q", res.RequestID)
	}
	if res.FromDeviceID != "target-device" {
		t.Fatalf("expected fromDeviceId target-device, got %q", res.FromDeviceID)
	}
	if len(res.Box) != 0 {
		t.Fatalf("refusal must carry no box, got %s", string(res.Box))
	}
}

func TestCommandRequestTargetUnavailableAndUnsupported(t *testing.T) {
	env := commandEnv(t, nil, "alice")

	// Target 1: not a device of the account -> unavailable
	reqDev := env.NewDevice("alice")
	mustEnroll(t, reqDev)
	reqCtl, err := reqDev.OnlineQuietly()
	if err != nil {
		t.Fatal(err)
	}
	t.Cleanup(reqDev.Close)

	r, err := reqCtl.Request(&wire.CommandRequest{
		ToDeviceID: "dev-does-not-exist",
		RequestID:  "req-unavail-1",
		Box:        json.RawMessage(`{"v":1}`),
	}, 3*time.Second, wire.TypeCommandResult)
	if err != nil {
		t.Fatalf("request non-existent target: %v", err)
	}
	res1 := r.(*wire.CommandResult)
	if res1.Reason != wire.CommandReasonUnavailable {
		t.Fatalf("expected unavailable for non-existent device, got %q", res1.Reason)
	}

	// Target 2: device of the account, but does NOT declare command-v1 -> unsupported
	noCmdDev := env.NewDevice("alice")
	noCmdDev.Capabilities = []string{"e2e-v1"} // no command-v1
	mustEnroll(t, noCmdDev)
	noCmdCtl, err := noCmdDev.OnlineQuietly()
	if err != nil {
		t.Fatal(err)
	}
	t.Cleanup(noCmdDev.Close)

	r2, err := reqCtl.Request(&wire.CommandRequest{
		ToDeviceID: noCmdDev.ID,
		RequestID:  "req-unsupp-1",
		Box:        json.RawMessage(`{"v":1}`),
	}, 3*time.Second, wire.TypeCommandResult)
	if err != nil {
		t.Fatalf("request target without command-v1: %v", err)
	}
	res2 := r2.(*wire.CommandResult)
	if res2.Reason != wire.CommandReasonUnsupported {
		t.Fatalf("expected unsupported for target without capability, got %q", res2.Reason)
	}

	// Target 3: device has command-v1, but is OFFLINE -> unavailable
	cmdDev := env.NewDevice("alice")
	cmdDev.Capabilities = []string{"command-v1", "e2e-v1"}
	mustEnroll(t, cmdDev)
	// Do not bring cmdDev online (stays offline)

	r3, err := reqCtl.Request(&wire.CommandRequest{
		ToDeviceID: cmdDev.ID,
		RequestID:  "req-offline-1",
		Box:        json.RawMessage(`{"v":1}`),
	}, 3*time.Second, wire.TypeCommandResult)
	if err != nil {
		t.Fatalf("request offline target: %v", err)
	}
	res3 := r3.(*wire.CommandResult)
	if res3.Reason != wire.CommandReasonUnavailable {
		t.Fatalf("expected unavailable for offline target, got %q", res3.Reason)
	}
	_ = noCmdCtl
}

func TestCommandRequestForwardingAndResultRoundTrip(t *testing.T) {
	env := commandEnv(t, nil, "alice")

	requester := env.NewDevice("alice")
	mustEnroll(t, requester)
	reqCtl, err := requester.OnlineQuietly()
	if err != nil {
		t.Fatal(err)
	}
	t.Cleanup(requester.Close)

	target := env.NewDevice("alice")
	target.Capabilities = []string{"command-v1", "e2e-v1"}
	mustEnroll(t, target)
	targetCtl, err := target.OnlineQuietly()
	if err != nil {
		t.Fatal(err)
	}
	t.Cleanup(target.Close)

	// Requester sends command-request
	boxPayload := `{"v":1,"ct":"opaque-sealed-data"}`
	err = reqCtl.Send(&wire.CommandRequest{
		ToDeviceID: target.ID,
		RequestID:  "req-fwd-99",
		Box:        json.RawMessage(boxPayload),
	})
	if err != nil {
		t.Fatalf("send request: %v", err)
	}

	// Target receives the forwarded command-request with fromDeviceId added
	r, err := targetCtl.Await(3*time.Second, wire.TypeCommandRequest)
	if err != nil {
		t.Fatalf("target await request: %v", err)
	}
	fwdReq := r.(*wire.CommandRequest)
	if fwdReq.FromDeviceID != requester.ID {
		t.Fatalf("forwarded fromDeviceId: got %q, want %q", fwdReq.FromDeviceID, requester.ID)
	}
	if fwdReq.ToDeviceID != target.ID {
		t.Fatalf("forwarded toDeviceId: got %q, want %q", fwdReq.ToDeviceID, target.ID)
	}
	if fwdReq.RequestID != "req-fwd-99" {
		t.Fatalf("forwarded requestId: got %q, want req-fwd-99", fwdReq.RequestID)
	}
	if string(fwdReq.Box) != boxPayload {
		t.Fatalf("forwarded box: got %s, want %s", string(fwdReq.Box), boxPayload)
	}

	// Target answers with command-result addressed to requester
	resultBox := `{"v":1,"outcome":"ok","operations":[]}`
	err = targetCtl.Send(&wire.CommandResult{
		ToDeviceID: requester.ID,
		RequestID:  "req-fwd-99",
		Box:        json.RawMessage(resultBox),
	})
	if err != nil {
		t.Fatalf("target send result: %v", err)
	}

	// Requester receives forwarded command-result with fromDeviceId = target.ID
	r2, err := reqCtl.Await(3*time.Second, wire.TypeCommandResult)
	if err != nil {
		t.Fatalf("requester await result: %v", err)
	}
	fwdRes := r2.(*wire.CommandResult)
	if fwdRes.FromDeviceID != target.ID {
		t.Fatalf("result fromDeviceId: got %q, want %q", fwdRes.FromDeviceID, target.ID)
	}
	if fwdRes.RequestID != "req-fwd-99" {
		t.Fatalf("result requestId: got %q, want req-fwd-99", fwdRes.RequestID)
	}
	if string(fwdRes.Box) != resultBox {
		t.Fatalf("result box: got %s, want %s", string(fwdRes.Box), resultBox)
	}
}

func TestCommandResultDroppedWhenRequesterOffline(t *testing.T) {
	env := commandEnv(t, nil, "alice")

	target := env.NewDevice("alice")
	target.Capabilities = []string{"command-v1", "e2e-v1"}
	mustEnroll(t, target)
	targetCtl, err := target.OnlineQuietly()
	if err != nil {
		t.Fatal(err)
	}
	t.Cleanup(target.Close)

	// Target sends a command-result for a device that is offline or does not exist
	err = targetCtl.Send(&wire.CommandResult{
		ToDeviceID: "non-existent-device",
		RequestID:  "req-orphan-1",
		Box:        json.RawMessage(`{"v":1,"outcome":"ok"}`),
	})
	if err != nil {
		t.Fatalf("send result: %v", err)
	}

	// Stream remains healthy and open
	if _, err := targetCtl.Request(&wire.Keepalive{}, 2*time.Second, wire.TypeKeepalive); err != nil {
		t.Fatalf("keepalive failed: %v", err)
	}
}
