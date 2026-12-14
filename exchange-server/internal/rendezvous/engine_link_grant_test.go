package rendezvous_test

import (
	"bytes"
	"testing"
	"time"

	"fms/exchange-server/internal/testkit"
	"fms/exchange-server/internal/wire"
)

// DEVICE-EXCHANGE item BE: public links with a password via `grant {kind:"link"}`,
// outsider `connect {shareId}` -> `open {tunnelId, shareId, grantId}`, and revocation via
// `ungrant` or unpublishing the resource.
func TestLinkGrantLifecycleAndRouting(t *testing.T) {
	env := testkit.StartServer(t, looseOpts("alice"))
	prod := env.NewProducer("alice", sshPW)
	got := make(chan *wire.Open, 4)
	if err := prod.Start(); err != nil {
		t.Fatal(err)
	}
	prod.Control().OnOpen(func(o *wire.Open) {
		got <- o
		prod.Answer(o)
	})
	resID, _, ans, err := prod.PublishShare(false, nil)
	if err != nil || resID == "" || ans.TypeName() != wire.TypePublished {
		t.Fatalf("publish failed: %+v (%v)", ans, err)
	}

	grantID := env.NewID()
	shareID := env.NewID()
	r, err := prod.Control().Request(&wire.Grant{
		GrantID:    grantID,
		Kind:       wire.GrantKindLink,
		ResourceID: resID,
		ShareID:    shareID,
	}, 3*time.Second, wire.TypeGranted, wire.TypeRefused)
	if err != nil {
		t.Fatal(err)
	}
	gr, ok := r.(*wire.Granted)
	if !ok || gr.GrantID != grantID {
		t.Fatalf("expected granted %s, got %+v", grantID, r)
	}

	// Re-sending the same grantId/resourceId/shareId is idempotent.
	r, err = prod.Control().Request(&wire.Grant{
		GrantID:    grantID,
		Kind:       wire.GrantKindLink,
		ResourceID: resID,
		ShareID:    shareID,
	}, 3*time.Second, wire.TypeGranted, wire.TypeRefused)
	if err != nil || r.TypeName() != wire.TypeGranted {
		t.Fatalf("expected idempotent granted, got %+v (%v)", r, err)
	}

	// Outsider connects by the link's shareId; producer receives open carrying grantId.
	sc, resp, err := env.OutsiderConnect(&wire.Connect{ShareID: shareID})
	if err != nil || sc == nil {
		t.Fatalf("outsider connect failed: %v %+v", err, resp)
	}
	defer sc.Close()
	o := <-got
	if o.ShareID != shareID || o.GrantID != grantID || o.ResourceID != "" || !wire.ValidID(o.TunnelID) {
		t.Fatalf("unexpected open frame: %+v", o)
	}
	if out, err := testkit.SSHThrough(sc.Conn, sshPW, "pwd"); err != nil || out != "echo:pwd" {
		t.Fatalf("SSH through link grant tunnel: %q %v", out, err)
	}

	// Duplicate shareId under a new grantId or duplicate grantId with another shareId is refused id-collision.
	dupShare, err := prod.Control().Request(&wire.Grant{
		GrantID:    env.NewID(),
		Kind:       wire.GrantKindLink,
		ResourceID: resID,
		ShareID:    shareID,
	}, 3*time.Second, wire.TypeGranted, wire.TypeRefused)
	if err != nil {
		t.Fatal(err)
	}
	refusedWith(t, dupShare, wire.ReasonIDCollision)

	dupGrant, err := prod.Control().Request(&wire.Grant{
		GrantID:    grantID,
		Kind:       wire.GrantKindLink,
		ResourceID: resID,
		ShareID:    env.NewID(),
	}, 3*time.Second, wire.TypeGranted, wire.TypeRefused)
	if err != nil {
		t.Fatal(err)
	}
	refusedWith(t, dupGrant, wire.ReasonIDCollision)

	// Link grant without shareId or for unknown resource is refused unavailable.
	noShare, err := prod.Control().Request(&wire.Grant{
		GrantID:    env.NewID(),
		Kind:       wire.GrantKindLink,
		ResourceID: resID,
	}, 3*time.Second, wire.TypeGranted, wire.TypeRefused)
	if err != nil {
		t.Fatal(err)
	}
	refusedWith(t, noShare, wire.ReasonUnavailable)

	unknownRes, err := prod.Control().Request(&wire.Grant{
		GrantID:    env.NewID(),
		Kind:       wire.GrantKindLink,
		ResourceID: env.NewID(),
		ShareID:    env.NewID(),
	}, 3*time.Second, wire.TypeGranted, wire.TypeRefused)
	if err != nil {
		t.Fatal(err)
	}
	refusedWith(t, unknownRes, wire.ReasonUnavailable)

	// ungrant withdraws the link grant so subsequent connect returns unavailable.
	if err := prod.Control().Send(&wire.Ungrant{GrantID: grantID}); err != nil {
		t.Fatal(err)
	}
	// Send a follow-up request to synchronize stream processing before checking connect.
	if _, err := prod.Control().ListDirectory(); err != nil {
		t.Fatal(err)
	}
	b, _ := answerOf(t, env, nil, &wire.Connect{ShareID: shareID})
	if !bytes.Equal(b, unavailableFrame(t)) {
		t.Fatalf("expected unavailable after ungrant, got %q", b)
	}
}

func TestUnpublishDropsLinkGrantsAndGuestCannotCreateLinkGrant(t *testing.T) {
	env := testkit.StartServer(t, noAccounts())
	host := env.NewProducer("host", sshPW)
	hostEn := mustRegister(t, host.Device, mustInvite(t, env, "member"), "", "host", testkit.TestPassword)
	if hostEn.AccountKind != "member" {
		t.Fatalf("expected member, got %q", hostEn.AccountKind)
	}
	host.Control().OnOpen(host.Answer)
	resID, _, ans, err := host.PublishShare(false, nil)
	if err != nil || resID == "" || ans.TypeName() != wire.TypePublished {
		t.Fatalf("publish: %+v (%v)", ans, err)
	}

	grantID := env.NewID()
	shareID := env.NewID()
	r, err := host.Control().Request(&wire.Grant{
		GrantID:    grantID,
		Kind:       wire.GrantKindLink,
		ResourceID: resID,
		ShareID:    shareID,
	}, 3*time.Second, wire.TypeGranted, wire.TypeRefused)
	if err != nil || r.TypeName() != wire.TypeGranted {
		t.Fatalf("link grant: %+v (%v)", r, err)
	}

	// Guest account attempting to create a link grant is refused not-permitted.
	gd := env.NewDevice("visitor")
	mustRegister(t, gd, mustInvite(t, env, "guest"), "", "visitor", testkit.TestPassword)
	gr, err := gd.Control().Request(&wire.Grant{
		GrantID:    env.NewID(),
		Kind:       wire.GrantKindLink,
		ResourceID: resID,
		ShareID:    env.NewID(),
	}, 3*time.Second, wire.TypeGranted, wire.TypeRefused)
	if err != nil {
		t.Fatal(err)
	}
	refusedWith(t, gr, wire.ReasonNotPermitted)

	// Unpublishing the resource drops its link grants.
	if err := host.Control().Send(&wire.Unpublish{ResourceID: resID}); err != nil {
		t.Fatal(err)
	}
	if _, err := host.Control().ListDirectory(); err != nil {
		t.Fatal(err)
	}
	b, _ := answerOf(t, env, nil, &wire.Connect{ShareID: shareID})
	if !bytes.Equal(b, unavailableFrame(t)) {
		t.Fatalf("expected unavailable after unpublish, got %q", b)
	}
}
