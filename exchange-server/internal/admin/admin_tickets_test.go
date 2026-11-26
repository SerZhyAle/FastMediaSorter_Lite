package admin

import (
	"encoding/json"
	"errors"
	"io/fs"
	"os"
	"path/filepath"
	"strings"
	"testing"

	"fms/exchange-server/internal/accounts"
	"fms/exchange-server/internal/logx"
	"fms/exchange-server/internal/tickets"
)

// Ticket FMSWIN-0389: what the operator's operations do with the ticket packets of DEVICE-EXCHANGE 1.21 - the erasure
// with the account (item AU) and on the way to a guest (item AO), the metadata the operator may see (item GL) and the
// counts of the status. The packets are put straight into the store, the way the notes tests put notes: the engine is
// the rendezvous package's to test.

const (
	tkPacketX = "PACKETX-0000000000000000000000001"
	tkPacketY = "PACKETY-0000000000000000000000002"
	tkPacketZ = "PACKETZ-0000000000000000000000003"
	// tkBoxSecret is a box in the compact form the store keeps; its member is what no operator surface may show.
	tkBoxSecret = `{"v":1,"k":"TICKETBOXSECRET"}`
)

var tkLimits = tickets.Limits{MaxBytes: 1 << 20, MaxPackets: 64, MaxAccountBytes: 1 << 30}

func tkStoreOptions() tickets.Options { return tickets.Options{TotalBytes: 1 << 30} }

// ticketsOps is newOps with a ticket store on a data directory of its own and two member accounts, alice and bobby.
func ticketsOps(t *testing.T) (*Ops, *logx.Capture, *tickets.Store, string) {
	t.Helper()
	o, log := newOps(t)
	dir := t.TempDir()
	ts, err := tickets.Open(dir, nil, tkStoreOptions())
	if err != nil {
		t.Fatal(err)
	}
	o.Tickets = ts
	for _, l := range []string{"alice", "bobby"} {
		if _, err := o.AddAccount(l, pw1); err != nil {
			t.Fatal(err)
		}
	}
	return o, log, ts, dir
}

// putTicket stores one packet of size sealed bytes straight in the store.
func putTicket(t *testing.T, ts *tickets.Store, account, id string, size int) {
	t.Helper()
	p, err := ts.Begin(account, "device-1", id, int64(size), json.RawMessage(tkBoxSecret), tkLimits)
	if err != nil {
		t.Fatal(err)
	}
	if _, err := p.Write(make([]byte, size)); err != nil {
		p.Abort()
		t.Fatal(err)
	}
	if _, err := p.Commit(); err != nil {
		t.Fatal(err)
	}
}

// seedTickets gives alice a stored packet (X), an acknowledged one (Y), an answered one (Z) and a project box, and
// bobby one stored packet and a project box.
func seedTickets(t *testing.T, ts *tickets.Store) {
	t.Helper()
	putTicket(t, ts, "alice", tkPacketX, 100)
	putTicket(t, ts, "alice", tkPacketY, 200)
	putTicket(t, ts, "alice", tkPacketZ, 300)
	if err := ts.Ack("alice", tkPacketY); err != nil {
		t.Fatal(err)
	}
	if err := ts.Result("alice", tkPacketZ, json.RawMessage(tkBoxSecret)); err != nil {
		t.Fatal(err)
	}
	if _, err := ts.PutProjects("alice", json.RawMessage(tkBoxSecret)); err != nil {
		t.Fatal(err)
	}
	putTicket(t, ts, "bobby", tkPacketX, 50)
	if _, err := ts.PutProjects("bobby", json.RawMessage(tkBoxSecret)); err != nil {
		t.Fatal(err)
	}
}

// ticketFileCounts counts the files under the store's folder: the sealed bytes and the JSON files (the stage records
// and the project boxes).
func ticketFileCounts(dir string) (bin, records int) {
	_ = filepath.WalkDir(filepath.Join(dir, tickets.Dir), func(p string, d fs.DirEntry, err error) error {
		if err != nil || d.IsDir() {
			return nil
		}
		switch filepath.Ext(p) {
		case ".bin":
			bin++
		case ".json":
			records++
		}
		return nil
	})
	return bin, records
}

// requireBobbyKept checks that bobby holds his one packet and his project box, in memory and in a store opened again.
func requireBobbyKept(t *testing.T, ts *tickets.Store, dir string) {
	t.Helper()
	check := func(what string, s *tickets.Store) {
		t.Helper()
		got := s.Metas("bobby")
		if len(got) != 1 || got[0].PacketID != tkPacketX || got[0].Size != 50 || got[0].Stage != "stored" {
			t.Fatalf("%s: bobby's packet changed: %+v", what, got)
		}
		if box, ok := s.Projects("bobby"); !ok || string(box) != tkBoxSecret {
			t.Fatalf("%s: bobby's project box changed", what)
		}
	}
	check("in memory", ts)
	again, err := tickets.Open(dir, nil, tkStoreOptions())
	if err != nil {
		t.Fatal(err)
	}
	check("on disk", again)
}

// requireAliceErased checks that nothing of alice is left, in memory and in a store opened again.
func requireAliceErased(t *testing.T, ts *tickets.Store, dir string) {
	t.Helper()
	check := func(what string, s *tickets.Store) {
		t.Helper()
		if got := s.Metas("alice"); len(got) != 0 {
			t.Fatalf("%s: alice still holds %d packets", what, len(got))
		}
		if _, ok := s.Projects("alice"); ok {
			t.Fatalf("%s: alice's project box is still there", what)
		}
	}
	check("in memory", ts)
	again, err := tickets.Open(dir, nil, tkStoreOptions())
	if err != nil {
		t.Fatal(err)
	}
	check("on disk", again)
}

func TestRemoveAccountErasesItsTicketsAndLeavesTheOthers(t *testing.T) {
	o, log, ts, dir := ticketsOps(t)
	seedTickets(t, ts)
	if bin, rec := ticketFileCounts(dir); bin != 2 || rec != 6 {
		t.Fatalf("the seeded store holds %d sealed files and %d JSON files, want 2 and 6", bin, rec)
	}

	if err := o.RemoveAccount("alice"); err != nil {
		t.Fatalf("RemoveAccount: %v", err)
	}
	if o.Accounts.Exists("alice") {
		t.Fatal("the account is still there")
	}
	requireAliceErased(t, ts, dir)
	requireBobbyKept(t, ts, dir)
	if bin, rec := ticketFileCounts(dir); bin != 1 || rec != 2 {
		t.Fatalf("the store folder holds %d sealed files and %d JSON files after the removal, want 1 and 2 (bobby's)", bin, rec)
	}

	// the log carries the count of packets (every stage) and never a packetId, a box or a login
	erased := linesWith(log, "tickets-erased")
	if len(erased) != 1 || !strings.Contains(erased[0], "packets=3") {
		t.Fatalf("want one tickets-erased line with packets=3, got %q", erased)
	}
	log.AssertNone(t, "TICKETBOXSECRET", tkPacketX, tkPacketY, tkPacketZ, "alice")
}

func TestSetKindErasesTheTicketsOnlyOnTheWayToAGuest(t *testing.T) {
	o, log, ts, dir := ticketsOps(t)
	seedTickets(t, ts)
	if _, _, err := o.AddAccountKind("gina", pw1, accounts.KindGuest); err != nil {
		t.Fatal(err)
	}
	putTicket(t, ts, "gina", tkPacketX, 10) // a guest holds none through the engine; the store keeps what it is given

	// no change of kind: nothing is erased
	if changed, err := o.SetKind("alice", accounts.KindMember); changed || err != nil {
		t.Fatalf("a member made a member: changed %v, %v", changed, err)
	}
	if got := ts.Metas("alice"); len(got) != 3 {
		t.Fatalf("a kind that did not change erased tickets: %d packets left, want 3", len(got))
	}

	// a guest that becomes a member: only the way to a guest erases
	if changed, err := o.SetKind("gina", accounts.KindMember); !changed || err != nil {
		t.Fatalf("a guest made a member: changed %v, %v", changed, err)
	}
	if got := ts.Metas("gina"); len(got) != 1 {
		t.Fatalf("becoming a member erased tickets: %d packets left, want 1", len(got))
	}
	if got := linesWith(log, "tickets-erased"); len(got) != 0 {
		t.Fatalf("a tickets-erased line before any erasure: %q", got)
	}

	// a member that becomes a guest: its packets, records and project box go, the account stays, the others keep theirs
	if changed, err := o.SetKind("alice", accounts.KindGuest); !changed || err != nil {
		t.Fatalf("a member made a guest: changed %v, %v", changed, err)
	}
	if !o.Accounts.Exists("alice") {
		t.Fatal("the account went with its kind")
	}
	requireAliceErased(t, ts, dir)
	requireBobbyKept(t, ts, dir)
	if got := ts.Metas("gina"); len(got) != 1 {
		t.Fatalf("another account lost its packets: %d left, want 1", len(got))
	}
	erased := linesWith(log, "tickets-erased")
	if len(erased) != 1 || !strings.Contains(erased[0], "packets=3") {
		t.Fatalf("want one tickets-erased line with packets=3, got %q", erased)
	}
	log.AssertNone(t, "TICKETBOXSECRET", tkPacketX, tkPacketY, tkPacketZ, "alice")

	// made a member again, the account starts empty and may be made a guest once more with nothing to erase
	if changed, err := o.SetKind("alice", accounts.KindMember); !changed || err != nil {
		t.Fatalf("a guest made a member: changed %v, %v", changed, err)
	}
	if got := ts.Metas("alice"); len(got) != 0 {
		t.Fatalf("a member again holds %d packets", len(got))
	}
	if _, err := o.SetKind("alice", accounts.KindGuest); err != nil {
		t.Fatal(err)
	}
	if got := linesWith(log, "tickets-erased"); len(got) != 1 {
		t.Fatalf("an account that holds nothing wrote an erasure line: %q", got)
	}
}

// TestTicketsErasureIsANoOpWithoutPacketsOrWithoutAStore is item AU for a server that does not keep the channel: the
// same two operations, no store, no folder, no line.
func TestTicketsErasureIsANoOpWithoutPacketsOrWithoutAStore(t *testing.T) {
	t.Run("no store", func(t *testing.T) {
		o, log := newOps(t)
		for _, l := range []string{"alice", "bobby"} {
			if _, err := o.AddAccount(l, pw1); err != nil {
				t.Fatal(err)
			}
		}
		if changed, err := o.SetKind("alice", accounts.KindGuest); !changed || err != nil {
			t.Fatalf("a member made a guest: changed %v, %v", changed, err)
		}
		if err := o.RemoveAccount("bobby"); err != nil {
			t.Fatal(err)
		}
		if got := linesWith(log, "tickets-erased"); len(got) != 0 {
			t.Fatalf("a server with no ticket store wrote %q", got)
		}
		if got := linesWith(log, "tickets-erase-failed"); len(got) != 0 {
			t.Fatalf("a server with no ticket store wrote %q", got)
		}
	})
	t.Run("an account with no packets", func(t *testing.T) {
		o, log, ts, dir := ticketsOps(t)
		putTicket(t, ts, "bobby", tkPacketX, 50)
		if err := o.RemoveAccount("alice"); err != nil {
			t.Fatal(err)
		}
		if got := linesWith(log, "tickets-erased"); len(got) != 0 {
			t.Fatalf("an account that held nothing wrote %q", got)
		}
		if got := ts.Metas("bobby"); len(got) != 1 {
			t.Fatalf("another account lost its packets: %d left", len(got))
		}
		if bin, rec := ticketFileCounts(dir); bin != 1 || rec != 1 {
			t.Fatalf("the store folder holds %d sealed files and %d JSON files, want 1 and 1", bin, rec)
		}
	})
	t.Run("a server that never held a packet", func(t *testing.T) {
		o, _, _, dir := ticketsOps(t)
		if err := o.RemoveAccount("alice"); err != nil {
			t.Fatal(err)
		}
		if _, err := os.Stat(filepath.Join(dir, tickets.Dir)); !errors.Is(err, os.ErrNotExist) {
			t.Fatalf("an erasure with nothing to erase created the store folder: %v", err)
		}
	})
}

// TestListTicketsShowsMetadataAndNeverABox is item GL: the packetId, the size, the time, the sending device, the stage
// and the size of the box, oldest first - and nothing of what is inside a box, a verdict or a project.
func TestListTicketsShowsMetadataAndNeverABox(t *testing.T) {
	o, _, ts, _ := ticketsOps(t)
	seedTickets(t, ts)

	got, err := o.ListTickets("alice")
	if err != nil {
		t.Fatal(err)
	}
	if len(got) != 3 {
		t.Fatalf("ListTickets lists %d packets, want 3", len(got))
	}
	want := []struct {
		id    string
		size  int64
		stage string
	}{{tkPacketX, 100, "stored"}, {tkPacketY, 200, "received"}, {tkPacketZ, 300, "answered"}}
	for i, w := range want {
		v := got[i]
		if v.PacketID != w.id || v.Size != w.size || v.Stage != w.stage {
			t.Fatalf("packet %d: id %s, size %d, stage %s; want id %s, size %d, stage %s", i, v.PacketID, v.Size, v.Stage, w.id, w.size, w.stage)
		}
		if v.SourceDeviceID != "device-1" || v.StoredAt == "" || v.BoxSize != len(tkBoxSecret) {
			t.Fatalf("packet %d: source %q, storedAt %q, a box of %d bytes", i, v.SourceDeviceID, v.StoredAt, v.BoxSize)
		}
	}
	raw, err := json.Marshal(got)
	if err != nil {
		t.Fatal(err)
	}
	if text := string(raw); strings.Contains(text, "TICKETBOXSECRET") || strings.Contains(text, `"box"`) || strings.Contains(text, `"verdict"`) {
		t.Fatalf("the operator's listing carries a box or a verdict: %s", text)
	}

	// an account that holds none lists none (an empty list, never nil), another account's packets are not shown
	if one, err := o.ListTickets("bobby"); err != nil || len(one) != 1 || one[0].PacketID != tkPacketX || one[0].Size != 50 {
		t.Fatalf("bobby's listing: %+v, %v", one, err)
	}
	if _, err := o.AddAccount("carol", pw1); err != nil {
		t.Fatal(err)
	}
	if none, err := o.ListTickets("carol"); err != nil || none == nil || len(none) != 0 {
		t.Fatalf("an account with no packets: %+v, %v", none, err)
	}
	if _, err := o.ListTickets("nobody"); !errors.Is(err, accounts.ErrNoAccount) {
		t.Fatalf("an unknown account: %v, want ErrNoAccount", err)
	}

	// a server that keeps no ticket store lists none for a member
	plain, _ := newOps(t)
	if _, err := plain.AddAccount("alice", pw1); err != nil {
		t.Fatal(err)
	}
	if none, err := plain.ListTickets("alice"); err != nil || none == nil || len(none) != 0 {
		t.Fatalf("a server with no ticket store: %+v, %v", none, err)
	}
}

// TestStatusCountsTheUnacknowledgedTickets is item GL: the status carries the number of packets no receiver has
// acknowledged and their sealed bytes, for every account together; it leaves both out while there are none.
func TestStatusCountsTheUnacknowledgedTickets(t *testing.T) {
	o, _, ts, _ := ticketsOps(t)
	if s := o.Status(); s.Tickets != 0 || s.TicketBytes != 0 {
		t.Fatalf("an empty store counts %d packets, %d bytes", s.Tickets, s.TicketBytes)
	}
	raw, err := json.Marshal(o.Status())
	if err != nil {
		t.Fatal(err)
	}
	if strings.Contains(string(raw), `"tickets"`) || strings.Contains(string(raw), `"ticketBytes"`) {
		t.Fatalf("a status with no packets names them: %s", raw)
	}

	seedTickets(t, ts) // alice: X stored (100), Y acknowledged, Z answered; bobby: X stored (50)
	s := o.Status()
	if s.Tickets != 2 || s.TicketBytes != 150 {
		t.Fatalf("the status counts %d packets, %d bytes, want 2 and 150 (only what is stored)", s.Tickets, s.TicketBytes)
	}
	raw, err = json.Marshal(s)
	if err != nil {
		t.Fatal(err)
	}
	if !strings.Contains(string(raw), `"tickets":2`) || !strings.Contains(string(raw), `"ticketBytes":150`) {
		t.Fatalf("the status JSON does not carry the counts: %s", raw)
	}

	// an account removed takes its packets out of the count
	if err := o.RemoveAccount("bobby"); err != nil {
		t.Fatal(err)
	}
	if s := o.Status(); s.Tickets != 1 || s.TicketBytes != 100 {
		t.Fatalf("after a removal the status counts %d packets, %d bytes, want 1 and 100", s.Tickets, s.TicketBytes)
	}

	// a server that keeps no store counts none
	plain, _ := newOps(t)
	if s := plain.Status(); s.Tickets != 0 || s.TicketBytes != 0 {
		t.Fatalf("a server with no ticket store counts %d packets, %d bytes", s.Tickets, s.TicketBytes)
	}
}
