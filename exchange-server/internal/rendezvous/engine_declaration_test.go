package rendezvous_test

import (
	"strings"
	"testing"
	"time"

	"fms/exchange-server/internal/testkit"
	"fms/exchange-server/internal/wire"
)

// DEVICE-EXCHANGE 1.51 item JM: a program updated in place keeps its record current. `hello` carries the new
// version; the new capabilities arrive by an `enroll` under the same deviceId with a pairing code, after which a
// `circle-join-request` to the device is accepted.
func TestStaleDeclarationIsRefreshedAndLinkable(t *testing.T) {
	o := looseOpts("alice")
	o.Sealed, o.Circle = true, true
	env := testkit.StartServer(t, o)

	old := env.NewDevice("alice")
	oc, _ := startCircleControl(t, old, false) // enrolled by a build that predates circle-v1
	defer old.Close()
	joiner := env.NewDevice("alice")
	jc, _ := startCircleControl(t, joiner, true)
	defer joiner.Close()

	lid, proof := b64urlRand(t, 16), b64urlRand(t, 32)
	ans, err := jc.Request(&wire.CircleJoinRequest{ToDeviceID: old.ID, LinkID: lid, Proof: proof}, 2*time.Second, wire.TypeRefused)
	if err != nil {
		t.Fatal(err)
	}
	refusedWith(t, ans, wire.ReasonNoReceiver)

	// The updated build says hello: the version of the record follows.
	conn, err := testkit.DialTLS(old.Addr, old.Pin)
	if err != nil {
		t.Fatal(err)
	}
	defer conn.Close()
	if err := conn.Send(&wire.Hello{DeviceID: old.ID, DeviceToken: old.Token, ProductVersion: "26.12.28.2002"}); err != nil {
		t.Fatal(err)
	}
	if r, err := conn.Recv(5 * time.Second); err != nil || r.TypeName() != wire.TypeWelcome {
		t.Fatalf("hello: %v %+v", err, r)
	}
	snap, err := jc.ListDirectory()
	if err != nil {
		t.Fatal(err)
	}
	if !strings.Contains(string(bytesJoinDevices(snap.Devices)), `"productVersion":"26.12.28.2002"`) {
		t.Fatalf("hello did not refresh productVersion: %s", bytesJoinDevices(snap.Devices))
	}

	// It then declares what it can do now, under the same id, with a code from its own stream.
	code, err := oc.Request(&wire.PairingRequest{}, 2*time.Second, wire.TypePairingCode, wire.TypeRefused)
	if err != nil {
		t.Fatal(err)
	}
	pc, ok := code.(*wire.PairingCode)
	if !ok {
		t.Fatalf("pairing-request got %T (%+v)", code, code)
	}
	old.Capabilities = []string{wire.E2ECapability, wire.CapabilityCircle}
	en, err := old.EnrollWithCode(pc.Code)
	if err != nil {
		t.Fatal(err)
	}
	if _, ok := en.(*wire.Enrolled); !ok {
		t.Fatalf("re-enroll got %T (%+v)", en, en)
	}
	if _, err := old.OnlineQuietly(); err != nil {
		t.Fatal(err)
	}
	ans, err = jc.Request(&wire.CircleJoinRequest{ToDeviceID: old.ID, LinkID: lid, Proof: proof}, 2*time.Second, wire.TypeCircleOK, wire.TypeRefused)
	if err != nil || ans.TypeName() != wire.TypeCircleOK {
		t.Fatalf("join-request to the refreshed device: %v %+v", err, ans)
	}
}
