package rendezvous_test

import (
	"testing"
	"time"

	"fms/exchange-server/internal/testkit"
	"fms/exchange-server/internal/wire"
)

func TestStreamsAndroidSettingsIsolationAndFormats(t *testing.T) {
	for _, sealed := range []bool{false, true} {
		t.Run(map[bool]string{false: "settings-only", true: "sealed"}[sealed], func(t *testing.T) {
			opts := settingsOpts("alice", "bob")
			opts.Sealed = sealed
			env := testkit.StartServer(t, opts)
			connect := func(account, product string) *testkit.Control {
				t.Helper()
				d := env.NewDevice(account)
				d.Product = product
				if _, err := d.Enroll(); err != nil {
					t.Fatal(err)
				}
				ctl, err := d.OnlineQuietly()
				if err != nil {
					t.Fatal(err)
				}
				return ctl
			}
			alice := connect("alice", "streamsplayer-android")
			bob := connect("bob", "streamsplayer-android")
			windows := connect("alice", "streamsplayer-windows")
			get := func(ctl *testkit.Control, app string) wire.Envelope {
				t.Helper()
				ans, err := ctl.Request(&wire.SettingsGetStandard{AppID: app}, 3*time.Second, wire.TypeSettingsStandardPayload, wire.TypeRefused)
				if err != nil {
					t.Fatal(err)
				}
				return ans
			}
			refusedWith(t, get(bob, "streamsplayer_a"), wire.ReasonNotFound)
			refusedWith(t, saveStd(t, windows, "streamsplayer_a", stdPayload), wire.ReasonAppIDMismatch)
			refusedWith(t, get(windows, "streamsplayer_a"), wire.ReasonAppIDMismatch)
			refusedWith(t, saveStd(t, alice, "streamsplayer", stdPayload), wire.ReasonAppIDMismatch)
			refusedWith(t, get(alice, "streamsplayer"), wire.ReasonAppIDMismatch)
			if v := savedVersion(t, saveStd(t, alice, "streamsplayer_a", stdPayload)); v != 1 {
				t.Fatalf("first version = %d", v)
			}
			if v := savedVersion(t, saveStd(t, windows, "streamsplayer", stdPayload)); v != 1 {
				t.Fatalf("windows version = %d", v)
			}
			refusedWith(t, get(bob, "streamsplayer_a"), wire.ReasonNotFound)
			if v := savedVersion(t, saveStd(t, bob, "streamsplayer_a", stdPayload)); v != 1 {
				t.Fatalf("bob version = %d", v)
			}
			if !sealed {
				refusedWith(t, saveStdV(t, alice, "streamsplayer_a", 2, sealedWebPayload), wire.ReasonVersionIncompatible)
			} else if v := savedVersion(t, saveStdV(t, alice, "streamsplayer_a", 2, sealedWebPayload)); v != 2 {
				t.Fatalf("sealed version = %d", v)
			}
			ans := get(alice, "streamsplayer_a")
			p, ok := ans.(*wire.SettingsStandardPayload)
			wantFormat, wantPayload := 1, stdPayload
			if sealed {
				wantFormat, wantPayload = 2, sealedWebPayload
			}
			if !ok || p.FormatVersion != wantFormat || p.SettingsPayload != wantPayload {
				t.Fatalf("alice standard = %+v", ans)
			}
			ans = get(bob, "streamsplayer_a")
			if p, ok := ans.(*wire.SettingsStandardPayload); !ok || p.FormatVersion != 1 || p.SettingsPayload != stdPayload {
				t.Fatalf("bob standard = %+v", ans)
			}
			ans = get(windows, "streamsplayer")
			if p, ok := ans.(*wire.SettingsStandardPayload); !ok || p.FormatVersion != 1 || p.SettingsPayload != stdPayload {
				t.Fatalf("windows standard = %+v", ans)
			}
		})
	}
}
