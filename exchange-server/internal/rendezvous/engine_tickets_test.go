package rendezvous_test

import (
	"bytes"
	"crypto/sha256"
	"encoding/hex"
	"encoding/json"
	"errors"
	"io"
	"io/fs"
	"os"
	"path/filepath"
	"slices"
	"strings"
	"testing"
	"time"

	"fms/exchange-server/internal/logx"
	"fms/exchange-server/internal/rendezvous"
	"fms/exchange-server/internal/testkit"
	"fms/exchange-server/internal/tickets"
	"fms/exchange-server/internal/wire"
)

// Ticket FMSWIN-0389: the sealed ticket channel of the exchange server, DEVICE-EXCHANGE 1.21 (items GI to GS), over TLS
// on loopback against the real engine and the real store. One test per behaviour. A sender is any member device; a
// receiver is a device that declared the role `ticket-inbox`. A test never prints a box or the sealed bytes: a failure
// names a type, a reason, a count or a packet by its letter.

// Packet ids. The letter after "PACKET" is how a failure names a packet.
const (
	tkA = "PACKETA-0000000000000000000000001"
	tkB = "PACKETB-0000000000000000000000002"
	tkC = "PACKETC-0000000000000000000000003"
	tkD = "PACKETD-0000000000000000000000004"
	tkE = "PACKETE-0000000000000000000000005"
)

func tkShort(id string) string { return id[6:7] }

// tkOpts is a server with the ticket store and the `sealed` feature on, the configuration a ticket client talks to.
func tkOpts(logins ...string) testkit.Options {
	o := looseOpts(logins...)
	o.Sealed = true
	o.Tickets = true
	return o
}

// tkParams hands o a copy of the test parameters that f has changed.
func tkParams(o *testkit.Options, f func(*rendezvous.Params)) {
	p := testkit.TestParams()
	f(&p)
	o.Params = &p
}

func tkBox(tag string) json.RawMessage { return ntBox(tag) }

// tkTagOf is the name of a packet in a log line: the first 8 hex characters of the SHA-256 of its packetId (item GL).
func tkTagOf(id string) string {
	sum := sha256.Sum256([]byte(id))
	return hex.EncodeToString(sum[:4])
}

// tkReceiver enrolls a device of login that declares `ticket-inbox` and puts it online on a control stream.
func tkReceiver(t *testing.T, env *testkit.Env, login string) (*testkit.Device, *testkit.Control) {
	t.Helper()
	return ntDeviceRoles(t, env, login, []string{wire.RoleTicketInbox})
}

// tkSender enrolls a member device that declares no ticket role (the default roles) and puts it online.
func tkSender(t *testing.T, env *testkit.Env, login string) (*testkit.Device, *testkit.Control) {
	t.Helper()
	return ntDeviceRoles(t, env, login, nil)
}

// tkFiles counts the regular files of the store's folder by kind: the sealed bytes, the unfinished puts and the
// records (the project box file included).
func tkFiles(env *testkit.Env) (bin, part, rec int) {
	_ = filepath.WalkDir(filepath.Join(env.DataDir, tickets.Dir), func(p string, d fs.DirEntry, err error) error {
		if err != nil || d.IsDir() {
			return nil
		}
		switch filepath.Ext(p) {
		case ".bin":
			bin++
		case ".part":
			part++
		case ".json":
			rec++
		}
		return nil
	})
	return bin, part, rec
}

// tkPutOpen opens a data stream with hello and `ticket-put` and returns it with the first answer: `ticket-ready`, or a
// refusal. The caller closes the stream.
func tkPutOpen(t *testing.T, d *testkit.Device, id string, size int64, box json.RawMessage) (*testkit.Conn, wire.Envelope) {
	t.Helper()
	c, r, err := d.Hello()
	if err != nil || c == nil {
		t.Fatalf("hello: %v %s", err, ntDescribe(r))
	}
	if err := c.Send(&wire.TicketPut{PacketID: id, Size: size, Box: box}); err != nil {
		_ = c.Close()
		t.Fatal(err)
	}
	ans, err := c.Recv(5 * time.Second)
	if err != nil {
		_ = c.Close()
		t.Fatalf("ticket-put: no answer: %v", err)
	}
	return c, ans
}

// tkPut sends a whole packet: the put, the sealed bytes after `ticket-ready`, and the answer that follows the last
// byte. A refusal that comes instead of `ticket-ready` is returned as it is.
func tkPut(t *testing.T, d *testkit.Device, id string, box json.RawMessage, data []byte) wire.Envelope {
	t.Helper()
	c, ans := tkPutOpen(t, d, id, int64(len(data)), box)
	defer c.Close()
	if _, ok := ans.(*wire.TicketReady); !ok {
		return ans
	}
	if _, err := c.Conn.Write(data); err != nil {
		t.Fatal(err)
	}
	last, err := c.Recv(5 * time.Second)
	if err != nil {
		t.Fatalf("after the %d bytes of a put: %v", len(data), err)
	}
	return last
}

func tkStored(t *testing.T, ans wire.Envelope) *wire.TicketStored {
	t.Helper()
	s, ok := ans.(*wire.TicketStored)
	if !ok {
		t.Fatalf("want ticket-stored, got %s", ntDescribe(ans))
	}
	return s
}

// tkRefusedPut declares a put and requires the refusal want before a byte flows; nothing is sent after it.
func tkRefusedPut(t *testing.T, d *testkit.Device, id string, size int64, box json.RawMessage, want wire.Reason) {
	t.Helper()
	c, ans := tkPutOpen(t, d, id, size, box)
	defer c.Close()
	ntRefused(t, ans, want)
}

// tkGet fetches a packet on a data stream. A packet that is delivered comes back as its `ticket-data`, its sealed
// bytes (exactly size of them, and then the stream is closed); a refusal comes back as other.
func tkGet(t *testing.T, d *testkit.Device, id string) (data *wire.TicketData, raw []byte, other wire.Envelope) {
	t.Helper()
	c, r, err := d.Hello()
	if err != nil || c == nil {
		t.Fatalf("hello: %v %s", err, ntDescribe(r))
	}
	defer c.Close()
	if err := c.Send(&wire.TicketGet{PacketID: id}); err != nil {
		t.Fatal(err)
	}
	ans, err := c.Recv(5 * time.Second)
	if err != nil {
		t.Fatalf("ticket-get: %v", err)
	}
	td, ok := ans.(*wire.TicketData)
	if !ok {
		return nil, nil, ans
	}
	if td.Size < 1 || td.Size > 64<<20 {
		t.Fatalf("ticket-data declares size %d", td.Size)
	}
	raw = make([]byte, td.Size)
	if _, err := io.ReadFull(c.Conn, raw); err != nil {
		t.Fatalf("reading the %d raw bytes of packet %s: %v", td.Size, tkShort(id), err)
	}
	requireNoAnswerAndClosed(t, "a fetch after its last byte", c)
	return td, raw, nil
}

// tkAsk sends a control frame and waits for the answer of type want or a refusal.
func tkAsk(t *testing.T, ctl *testkit.Control, e wire.Envelope, want string) wire.Envelope {
	t.Helper()
	ans, err := ctl.Request(e, 5*time.Second, want, wire.TypeRefused)
	if err != nil {
		t.Fatalf("%s: %v", e.TypeName(), err)
	}
	return ans
}

func tkListAns(t *testing.T, ctl *testkit.Control, since int64) wire.Envelope {
	t.Helper()
	return tkAsk(t, ctl, &wire.TicketList{Since: ntRev(since)}, wire.TypeTicketQueue)
}

func tkList(t *testing.T, ctl *testkit.Control, since int64) *wire.TicketQueue {
	t.Helper()
	ans := tkListAns(t, ctl, since)
	q, ok := ans.(*wire.TicketQueue)
	if !ok {
		t.Fatalf("ticket-list since %d: want ticket-queue, got %s", since, ntDescribe(ans))
	}
	return q
}

func tkQueueIDs(q *wire.TicketQueue) []string {
	out := make([]string, 0, len(q.Records))
	for _, r := range q.Records {
		out = append(out, tkShort(r.PacketID))
	}
	return out
}

func tkAck(t *testing.T, ctl *testkit.Control, id string) wire.Envelope {
	t.Helper()
	return tkAsk(t, ctl, &wire.TicketAck{PacketID: id}, wire.TypeTicketOK)
}

func tkResult(t *testing.T, ctl *testkit.Control, id string, box json.RawMessage) wire.Envelope {
	t.Helper()
	return tkAsk(t, ctl, &wire.TicketResult{PacketID: id, Box: box}, wire.TypeTicketOK)
}

func tkAskStates(t *testing.T, ctl *testkit.Control, ids ...string) wire.Envelope {
	t.Helper()
	return tkAsk(t, ctl, &wire.TicketState{PacketIDs: ids}, wire.TypeTicketStates)
}

func tkStates(t *testing.T, ctl *testkit.Control, ids ...string) *wire.TicketStates {
	t.Helper()
	ans := tkAskStates(t, ctl, ids...)
	s, ok := ans.(*wire.TicketStates)
	if !ok {
		t.Fatalf("ticket-state: want ticket-states, got %s", ntDescribe(ans))
	}
	return s
}

// tkStages names the records of a `ticket-states` answer as "<letter>=<stage>", in the order they came.
func tkStages(s *wire.TicketStates) []string {
	out := make([]string, 0, len(s.Records))
	for _, r := range s.Records {
		out = append(out, tkShort(r.PacketID)+"="+r.Stage)
	}
	return out
}

func tkProjectsPut(t *testing.T, ctl *testkit.Control, box json.RawMessage) wire.Envelope {
	t.Helper()
	return tkAsk(t, ctl, &wire.TicketProjectsPut{Box: box}, wire.TypeTicketOK)
}

func tkProjectsGet(t *testing.T, ctl *testkit.Control) wire.Envelope {
	t.Helper()
	return tkAsk(t, ctl, &wire.TicketProjectsGet{}, wire.TypeTicketProjects)
}

// tkProjects reads the project box a `ticket-projects-get` returns.
func tkProjects(t *testing.T, ctl *testkit.Control) json.RawMessage {
	t.Helper()
	ans := tkProjectsGet(t, ctl)
	p, ok := ans.(*wire.TicketProjects)
	if !ok {
		t.Fatalf("ticket-projects-get: want ticket-projects, got %s", ntDescribe(ans))
	}
	return p.Box
}

func tkOK(t *testing.T, ans wire.Envelope) *wire.TicketOK {
	t.Helper()
	ok, is := ans.(*wire.TicketOK)
	if !is {
		t.Fatalf("want ticket-ok, got %s", ntDescribe(ans))
	}
	return ok
}

// tkExpectDropped requires a put that stopped short to end with nothing stored: at most a refusal `unavailable`
// (best effort, the sender may be gone), and the server closes the stream.
func tkExpectDropped(t *testing.T, c *testkit.Conn, what string) {
	t.Helper()
	if ans, err := c.Recv(3 * time.Second); err == nil {
		if r, ok := ans.(*wire.Refused); !ok || r.Reason != string(wire.ReasonUnavailable) {
			t.Fatalf("%s: a dropped put answers nothing or refused unavailable, got %s", what, ntDescribe(ans))
		}
	}
	requireNoAnswerAndClosed(t, what, c)
}

// --- the feature ---

// TestTicketsFeatureIsListedOnlyWithTheStoreAndSealed is item GI: `tickets` is the last of the optional features, and
// is there only when the server holds the ticket store and lists `sealed`.
func TestTicketsFeatureIsListedOnlyWithTheStoreAndSealed(t *testing.T) {
	for _, c := range []struct {
		name string
		set  func(*testkit.Options)
		want string
	}{
		{"the store and sealed", func(o *testkit.Options) {}, "directory,pairing,clipboard,sealed,tickets"},
		{"with settings and notes", func(o *testkit.Options) { o.Settings = true; o.Notes = true }, "directory,pairing,clipboard,sealed,settings,settings-sealed,notes,tickets"},
		{"sealed without the store", func(o *testkit.Options) { o.Tickets = false }, "directory,pairing,clipboard,sealed"},
		{"the store without sealed", func(o *testkit.Options) { o.Sealed = false }, "directory,pairing,clipboard"},
	} {
		t.Run(c.name, func(t *testing.T) {
			o := tkOpts("alice")
			c.set(&o)
			env := testkit.StartServer(t, o)
			d := env.NewDevice("alice")
			if got := strings.Join(mustEnroll(t, d).Features, ","); got != c.want {
				t.Fatalf("enrolled lists %q, want %q", got, c.want)
			}
			conn, r, err := d.Hello()
			if err != nil || conn == nil {
				t.Fatalf("hello: %v", err)
			}
			defer conn.Close()
			w, ok := r.(*wire.Welcome)
			if !ok {
				t.Fatalf("hello: want welcome, got %s", ntDescribe(r))
			}
			if got := strings.Join(w.Features, ","); got != c.want {
				t.Fatalf("welcome lists %q, want %q", got, c.want)
			}
		})
	}
}

// TestTicketFramesAreIgnoredWhenTheServerDoesNotListTickets is item GI and 7.1: a server that does not list the
// feature treats its frames like an unknown type - no answer, the control stream stays open, a data stream is closed
// with nothing said, and nothing is stored.
func TestTicketFramesAreIgnoredWhenTheServerDoesNotListTickets(t *testing.T) {
	for _, c := range []struct {
		name string
		set  func(*testkit.Options)
	}{
		{"sealed without the store", func(o *testkit.Options) { o.Tickets = false }},
		{"the store without sealed", func(o *testkit.Options) { o.Sealed = false }},
	} {
		t.Run(c.name, func(t *testing.T) {
			o := tkOpts("alice")
			c.set(&o)
			env := testkit.StartServer(t, o)
			d, ctl := tkReceiver(t, env, "alice")
			for _, f := range []wire.Envelope{
				&wire.TicketList{Since: ntRev(0)},
				&wire.TicketAck{PacketID: tkA},
				&wire.TicketResult{PacketID: tkA, Box: tkBox("ignored")},
				&wire.TicketState{PacketIDs: []string{tkA}},
				&wire.TicketProjectsPut{Box: tkBox("ignored")},
				&wire.TicketProjectsGet{},
			} {
				if ans, err := ctl.Request(f, 300*time.Millisecond, wire.TypeTicketQueue, wire.TypeTicketOK, wire.TypeTicketStates,
					wire.TypeTicketProjects, wire.TypeRefused); err == nil {
					t.Fatalf("a server that does not list tickets answered %s to %s", ntDescribe(ans), f.TypeName())
				}
			}
			if _, err := ctl.Request(&wire.Keepalive{}, 3*time.Second, wire.TypeKeepalive); err != nil {
				t.Fatalf("the ignored frames must leave the stream open: %v", err)
			}
			for _, f := range []wire.Envelope{
				&wire.TicketPut{PacketID: tkA, Size: 10, Box: tkBox("ignored")},
				&wire.TicketGet{PacketID: tkA},
			} {
				conn, r, err := d.Hello()
				if err != nil || conn == nil {
					t.Fatalf("hello: %v %s", err, ntDescribe(r))
				}
				if err := conn.Send(f); err != nil {
					t.Fatal(err)
				}
				requireNoAnswerAndClosed(t, "a "+f.TypeName()+" the server does not list", conn)
				_ = conn.Close()
			}
			if env.Tickets != nil {
				if n := env.Tickets.Records(); n != 0 {
					t.Fatalf("an ignored frame stored %d records", n)
				}
			}
			if _, err := os.Stat(filepath.Join(env.DataDir, tickets.Dir)); !os.IsNotExist(err) {
				t.Fatalf("an ignored frame created the store folder: %v", err)
			}
		})
	}
}

// --- put ---

// TestAPutIsAnsweredReadyThenStoredAfterExactlySizeRawBytes is item GK: `ticket-ready`, exactly `size` raw bytes in
// pieces of any size, then `ticket-stored` with the packetId and the server's `storedAt`; the packet is held, listed
// and its bytes are on disk, and nothing is stored before the last byte.
func TestAPutIsAnsweredReadyThenStoredAfterExactlySizeRawBytes(t *testing.T) {
	clock := newClock()
	o := tkOpts("alice")
	o.Now = clock.Now
	env := testkit.StartServer(t, o)
	_, rc := tkReceiver(t, env, "alice")
	snd, _ := tkSender(t, env, "alice")
	data := sealedClipBytes(t, 100000) // crosses the server's read pieces
	box := tkBox("PUTBOXTAG0001")

	c, ans := tkPutOpen(t, snd, tkA, int64(len(data)), box)
	defer c.Close()
	if _, ok := ans.(*wire.TicketReady); !ok {
		t.Fatalf("want ticket-ready, got %s", ntDescribe(ans))
	}
	third := len(data) / 3
	for _, piece := range [][]byte{data[:1], data[1:third]} {
		if _, err := c.Conn.Write(piece); err != nil {
			t.Fatal(err)
		}
	}
	time.Sleep(100 * time.Millisecond)
	if n, held := env.Tickets.Records(), env.Tickets.Unacknowledged("alice"); n != 0 || held != 0 {
		t.Fatalf("a put before its last byte holds %d records, %d unacknowledged", n, held)
	}
	if _, err := c.Conn.Write(data[third:]); err != nil {
		t.Fatal(err)
	}
	last, err := c.Recv(5 * time.Second)
	if err != nil {
		t.Fatal(err)
	}
	stored := tkStored(t, last)
	if stored.PacketID != tkA || stored.StoredAt != wire.FormatTime(clock.Now()) {
		t.Fatalf("ticket-stored names packet %s at %s, want packet A at %s", tkShort(stored.PacketID), stored.StoredAt, wire.FormatTime(clock.Now()))
	}
	requireNoAnswerAndClosed(t, "a stored put", c)

	if p, b := env.Tickets.Held(); p != 1 || b != int64(len(data)) {
		t.Fatalf("the store holds %d packets and %d bytes", p, b)
	}
	q := tkList(t, rc, 0)
	if len(q.Records) != 1 || q.More {
		t.Fatalf("the listing has %d records, more %v", len(q.Records), q.More)
	}
	r := q.Records[0]
	snd2 := snd.ID
	if r.PacketID != tkA || r.Size != int64(len(data)) || r.StoredAt != stored.StoredAt || r.SourceDeviceID != snd2 || string(r.Box) != string(box) {
		t.Fatalf("the listed record: packet %s, size %d, storedAt %s, source %s, a box of %d bytes", tkShort(r.PacketID), r.Size, r.StoredAt, r.SourceDeviceID, len(r.Box))
	}
	eventually(t, "one sealed file and no unfinished put", func() bool {
		bin, part, _ := tkFiles(env)
		return bin == 1 && part == 0
	})
}

// TestAShortOrIdlePutLeavesNothingAndFreesItsReservation is item GK: a stream that ends before `size` bytes, is cut,
// or delivers no byte for the idle window leaves nothing behind - no record, no bytes, no reservation.
func TestAShortOrIdlePutLeavesNothingAndFreesItsReservation(t *testing.T) {
	o := tkOpts("alice")
	tkParams(&o, func(p *rendezvous.Params) { p.ClipboardIdle = 300 * time.Millisecond })
	env := testkit.StartServer(t, o)
	tkReceiver(t, env, "alice")
	snd, _ := tkSender(t, env, "alice")
	data := sealedClipBytes(t, 1000)
	box := tkBox("SHORTBOX0001")
	empty := func(what string) {
		t.Helper()
		eventually(t, what+": the store folder is empty", func() bool {
			bin, part, rec := tkFiles(env)
			return bin+part+rec == 0
		})
		if n := env.Tickets.Records(); n != 0 {
			t.Fatalf("%s: the store holds %d records", what, n)
		}
		if p, b := env.Tickets.Held(); p != 0 || b != 0 {
			t.Fatalf("%s: the store holds %d packets, %d bytes", what, p, b)
		}
		if got := env.Tickets.List("alice", 0); len(got) != 0 {
			t.Fatalf("%s: the store lists %d packets", what, len(got))
		}
	}
	open := func() *testkit.Conn {
		t.Helper()
		c, ans := tkPutOpen(t, snd, tkA, int64(len(data)), box)
		if _, ok := ans.(*wire.TicketReady); !ok {
			_ = c.Close()
			t.Fatalf("want ticket-ready, got %s", ntDescribe(ans))
		}
		return c
	}

	c := open() // the write side is closed half way: "that was all of it"
	_, _ = c.Conn.Write(data[:400])
	_ = halfClose(c)
	tkExpectDropped(t, c, "a put that ends short")
	_ = c.Close()
	empty("a put that ends short")

	c = open() // the connection is cut
	_, _ = c.Conn.Write(data[:400])
	_ = c.Close()
	empty("a put that is cut")

	c = open() // not a byte for the idle window
	tkExpectDropped(t, c, "an idle put")
	_ = c.Close()
	empty("an idle put")

	// the reservation went with them: the same packet goes through whole
	tkStored(t, tkPut(t, snd, tkA, box, data))
	if p, b := env.Tickets.Held(); p != 1 || b != int64(len(data)) {
		t.Fatalf("after the whole put the store holds %d packets, %d bytes", p, b)
	}
}

// TestAPutThatTricklesPastItsTotalDeadlineIsDroppedAndFreesItsReservation is audit finding S3 of ticket FMSWIN-0389:
// the idle window is re-armed by every byte, so a sender that trickles would hold its reservation for ever; the put as
// a whole has a deadline that no byte re-arms. The idle window is 30 seconds here, so only the total deadline can end
// this put within the 3 seconds the helpers wait.
func TestAPutThatTricklesPastItsTotalDeadlineIsDroppedAndFreesItsReservation(t *testing.T) {
	o := tkOpts("alice")
	tkParams(&o, func(p *rendezvous.Params) {
		p.ClipboardIdle = 30 * time.Second
		p.TicketPutBase = 400 * time.Millisecond
		p.TicketPutRate = 1 << 20
		p.TicketPutMax = 400 * time.Millisecond
	})
	env := testkit.StartServer(t, o)
	tkReceiver(t, env, "alice")
	snd, _ := tkSender(t, env, "alice")
	data := sealedClipBytes(t, 1000)
	box := tkBox("DEADLINEBOX01")

	c, ans := tkPutOpen(t, snd, tkA, int64(len(data)), box)
	defer c.Close()
	if _, ok := ans.(*wire.TicketReady); !ok {
		t.Fatalf("want ticket-ready, got %s", ntDescribe(ans))
	}
	for i := 0; i < 3; i++ { // a byte every 50 ms: each one re-arms the idle window and none of them the deadline
		if _, err := c.Conn.Write(data[i : i+1]); err != nil {
			t.Fatal(err)
		}
		time.Sleep(50 * time.Millisecond)
	}
	tkExpectDropped(t, c, "a put past its total deadline")
	eventually(t, "the dropped put to leave nothing", func() bool {
		bin, part, rec := tkFiles(env)
		return bin+part+rec == 0
	})
	if p, b := env.Tickets.Held(); p != 0 || b != 0 || env.Tickets.Records() != 0 {
		t.Fatalf("the store holds %d packets, %d bytes, %d records", p, b, env.Tickets.Records())
	}
	eventually(t, "the log to say the deadline ended the put", func() bool {
		for _, l := range env.Log.Lines() {
			if strings.Contains(l, "\tticket-put-dropped\t") && strings.Contains(l, "why=deadline") {
				return true
			}
		}
		return false
	})
	// the reservation went with it: the same packet goes through whole inside its window
	tkStored(t, tkPut(t, snd, tkA, box, data))
}

// --- the refusals of a put ---

// TestAPutIsRefusedByTheLimitsOfItemGI is item GK against the limits of item GI: `limit-reached` for a size above
// `ticketBytes`, for the packet count and the sealed bytes of one account (what a put in flight holds counts, what a
// receiver acknowledged does not), and `capacity` for the server-wide bound.
func TestAPutIsRefusedByTheLimitsOfItemGI(t *testing.T) {
	box := tkBox("LIMITBOX0001")
	t.Run("ticketBytes", func(t *testing.T) {
		o := tkOpts("alice")
		tkParams(&o, func(p *rendezvous.Params) { p.TicketBytes = 1000 })
		env := testkit.StartServer(t, o)
		tkReceiver(t, env, "alice")
		snd, _ := tkSender(t, env, "alice")
		tkRefusedPut(t, snd, tkA, 1001, box, wire.ReasonLimitReached)
		if n := env.Tickets.Records(); n != 0 {
			t.Fatalf("a refused put stored %d records", n)
		}
		tkStored(t, tkPut(t, snd, tkB, box, sealedClipBytes(t, 1000))) // the limit itself is allowed
	})
	t.Run("ticketsPerAccount", func(t *testing.T) {
		o := tkOpts("alice", "bob")
		tkParams(&o, func(p *rendezvous.Params) { p.TicketsPerAccount = 2 })
		env := testkit.StartServer(t, o)
		_, arc := tkReceiver(t, env, "alice")
		asnd, _ := tkSender(t, env, "alice")
		tkReceiver(t, env, "bob")
		bsnd, _ := tkSender(t, env, "bob")
		tkStored(t, tkPut(t, asnd, tkA, box, sealedClipBytes(t, 100)))
		tkStored(t, tkPut(t, asnd, tkB, box, sealedClipBytes(t, 100)))
		tkRefusedPut(t, asnd, tkC, 100, box, wire.ReasonLimitReached)
		// a retry of a held packet is not one more packet
		tkStored(t, tkPut(t, asnd, tkA, box, sealedClipBytes(t, 150)))
		// another account has its own count
		tkStored(t, tkPut(t, bsnd, tkA, box, sealedClipBytes(t, 100)))
		// an acknowledged packet leaves the count
		tkOK(t, tkAck(t, arc, tkA))
		tkStored(t, tkPut(t, asnd, tkC, box, sealedClipBytes(t, 100)))
	})
	t.Run("ticketBytesPerAccount", func(t *testing.T) {
		o := tkOpts("alice")
		tkParams(&o, func(p *rendezvous.Params) { p.TicketBytesPerAccount = 250 })
		env := testkit.StartServer(t, o)
		tkReceiver(t, env, "alice")
		snd, _ := tkSender(t, env, "alice")
		tkStored(t, tkPut(t, snd, tkA, box, sealedClipBytes(t, 100)))
		tkStored(t, tkPut(t, snd, tkB, box, sealedClipBytes(t, 100)))
		tkRefusedPut(t, snd, tkC, 100, box, wire.ReasonLimitReached) // 300 above 250
		tkStored(t, tkPut(t, snd, tkD, box, sealedClipBytes(t, 50))) // 250: the limit itself is allowed
		tkRefusedPut(t, snd, tkE, 1, box, wire.ReasonLimitReached)
	})
	t.Run("ticketBytesTotal", func(t *testing.T) {
		o := tkOpts("alice", "bob")
		o.TicketTotalBytes = 250
		env := testkit.StartServer(t, o)
		_, arc := tkReceiver(t, env, "alice")
		asnd, _ := tkSender(t, env, "alice")
		tkReceiver(t, env, "bob")
		bsnd, _ := tkSender(t, env, "bob")
		tkStored(t, tkPut(t, asnd, tkA, box, sealedClipBytes(t, 200)))
		tkRefusedPut(t, bsnd, tkA, 100, box, wire.ReasonCapacity) // another account: the server holds 200 of 250
		tkRefusedPut(t, asnd, tkB, 60, box, wire.ReasonCapacity)  // the same account, inside its own limits
		if n := env.Tickets.Records(); n != 1 {
			t.Fatalf("a refused put stored a record: %d records", n)
		}
		tkOK(t, tkAck(t, arc, tkA)) // an acknowledged packet holds no bytes
		tkStored(t, tkPut(t, bsnd, tkA, box, sealedClipBytes(t, 100)))
	})
	t.Run("a put in flight", func(t *testing.T) {
		o := tkOpts("alice")
		tkParams(&o, func(p *rendezvous.Params) { p.TicketsPerAccount = 1 })
		env := testkit.StartServer(t, o)
		tkReceiver(t, env, "alice")
		snd, _ := tkSender(t, env, "alice")
		c, ans := tkPutOpen(t, snd, tkA, 100, box)
		if _, ok := ans.(*wire.TicketReady); !ok {
			t.Fatalf("want ticket-ready, got %s", ntDescribe(ans))
		}
		// the first put holds the one place
		tkRefusedPut(t, snd, tkB, 100, box, wire.ReasonLimitReached)
		// dropped: the place is free again, as soon as the server has seen the stream end
		_ = c.Close()
		eventually(t, "the dropped put to release its place", func() bool {
			_, stored := tkPut(t, snd, tkB, box, sealedClipBytes(t, 100)).(*wire.TicketStored)
			return stored
		})
	})
}

// TestAPutWhoseBoxIsAboveTheCeilingIsRefusedLimitReachedBeforeAnyByteFlows is audit finding S1 of ticket FMSWIN-0389:
// the box a packet carries is kept at every stage until the retention ends, so it has a ceiling of its own (the widest
// conforming box of items GJ and DH, wire.MaxTicketBoxBytes). A box above it is `limit-reached` at the limits step: after
// the guest check, before `no-receiver`, with nothing stored and no byte read. A box at the ceiling is stored and listed
// as it came.
func TestAPutWhoseBoxIsAboveTheCeilingIsRefusedLimitReachedBeforeAnyByteFlows(t *testing.T) {
	env := testkit.StartServer(t, tkOpts("alice", "carol"))
	if _, _, err := env.Ops.AddAccountKind("visitor", testkit.TestPassword, "guest"); err != nil {
		t.Fatal(err)
	}
	over := ntSized(wire.MaxTicketBoxBytes+1, "OVER")
	at := ntSized(wire.MaxTicketBoxBytes, "AT")
	_, arc := tkReceiver(t, env, "alice") // alice has a receiver, carol has none
	asnd, _ := tkSender(t, env, "alice")
	csnd, _ := tkSender(t, env, "carol")
	vd, _ := ntDeviceRoles(t, env, "visitor", []string{wire.RoleTicketInbox})

	tkRefusedPut(t, vd, tkA, 10, over, wire.ReasonNotPermitted)   // a guest first
	tkRefusedPut(t, csnd, tkA, 10, over, wire.ReasonLimitReached) // the limits come before no-receiver
	tkRefusedPut(t, csnd, tkA, 10, at, wire.ReasonNoReceiver)     // the ceiling itself is allowed
	tkRefusedPut(t, asnd, tkA, 10, over, wire.ReasonLimitReached)
	if n := env.Tickets.Records(); n != 0 {
		t.Fatalf("a refused put stored %d records", n)
	}
	if bin, part, rec := tkFiles(env); bin+part+rec != 0 {
		t.Fatalf("a refused put left %d sealed files, %d unfinished puts, %d records", bin, part, rec)
	}

	tkStored(t, tkPut(t, asnd, tkA, at, sealedClipBytes(t, 100)))
	q := tkList(t, arc, 0)
	if len(q.Records) != 1 {
		t.Fatalf("the listing holds %d records, want 1", len(q.Records))
	}
	if b := q.Records[0].Box; len(b) != wire.MaxTicketBoxBytes || string(b) != string(at) {
		t.Fatalf("the listed box is %d bytes and not the one that was put", len(b))
	}
}

// TestAFloodOfPutsAcknowledgedAtOnceStopsAtTheRecordBoundAndTheSweepFreesIt is audit finding S1 of ticket FMSWIN-0389:
// an acknowledged packet keeps its record and box until the retention ends, and `ticketsPerAccount` counts only the
// packets that still wait, so the records of every stage count against the server's working bound (3 here). The put
// is refused `capacity` (item GK: the server cannot hold another packet now); a retry of a held id adds no record; a
// record that the sweep removed frees its place.
func TestAFloodOfPutsAcknowledgedAtOnceStopsAtTheRecordBoundAndTheSweepFreesIt(t *testing.T) {
	clock := newClock()
	o := tkOpts("alice")
	o.Now = clock.Now
	o.TicketRetention = 2 * time.Hour
	o.TicketMaxRecords = 3
	env := testkit.StartServer(t, o)
	_, rc := tkReceiver(t, env, "alice")
	snd, sc := tkSender(t, env, "alice")
	box := tkBox("FLOODBOX0001")
	for _, id := range []string{tkA, tkB, tkC} {
		tkStored(t, tkPut(t, snd, id, box, sealedClipBytes(t, 10)))
		tkOK(t, tkAck(t, rc, id))
	}
	if n := env.Tickets.Unacknowledged("alice"); n != 0 {
		t.Fatalf("%d packets still wait; none should, the three are acknowledged", n)
	}
	tkRefusedPut(t, snd, tkD, 10, box, wire.ReasonCapacity)  // a fourth record, though no packet waits
	tkRefusedPut(t, snd, tkA, 10, box, wire.ReasonDuplicate) // an acknowledged id is a record already, not a new one
	if n := env.Tickets.Records(); n != 3 {
		t.Fatalf("the store holds %d records, want 3", n)
	}

	// the streams of the account are closed first: a clock that jumps expires every keepalive window
	rc.Close()
	sc.Close()
	clock.Add(2*time.Hour + time.Second)
	env.Engine.Sweep(clock.Now())
	if n := env.Tickets.Records(); n != 0 {
		t.Fatalf("after the retention the store holds %d records", n)
	}
	tkStored(t, tkPut(t, snd, tkD, box, sealedClipBytes(t, 10)))
}

// TestTheRefusalsOfAPutRunInTheContractsOrder is item GK: a guest (`not-permitted`), the members of the frame, the
// limits (`limit-reached`, then `capacity`), `no-receiver`, `duplicate`. Each case below holds two conditions or
// more, so the answer proves which comes first.
func TestTheRefusalsOfAPutRunInTheContractsOrder(t *testing.T) {
	o := tkOpts("alice", "carol")
	o.TicketTotalBytes = 1500
	tkParams(&o, func(p *rendezvous.Params) { p.TicketBytes = 1000 })
	env := testkit.StartServer(t, o)
	if _, _, err := env.Ops.AddAccountKind("visitor", testkit.TestPassword, "guest"); err != nil {
		t.Fatal(err)
	}
	box := tkBox("ORDERBOX0001")
	arcv, arc := tkReceiver(t, env, "alice") // alice has a receiver, carol has none
	asnd, _ := tkSender(t, env, "alice")
	csnd, _ := tkSender(t, env, "carol")
	vd, _ := ntDeviceRoles(t, env, "visitor", []string{wire.RoleTicketInbox}) // a guest, even with the role

	// 1. a guest, with a size above ticketBytes: not-permitted comes first
	tkRefusedPut(t, vd, tkA, 5000, box, wire.ReasonNotPermitted)
	tkRefusedPut(t, vd, tkA, 10, box, wire.ReasonNotPermitted)

	// 2. the limits come before no-receiver, and limit-reached before capacity
	tkStored(t, tkPut(t, asnd, tkA, box, sealedClipBytes(t, 1000))) // the server now holds 1000 of 1500
	tkRefusedPut(t, csnd, tkB, 1001, box, wire.ReasonLimitReached)  // above ticketBytes, above the total, and no receiver
	tkRefusedPut(t, csnd, tkB, 600, box, wire.ReasonCapacity)       // above the total, and no receiver
	tkRefusedPut(t, csnd, tkB, 100, box, wire.ReasonNoReceiver)     // only no receiver

	// 3. no-receiver comes before duplicate: packet A is acknowledged, so it is a duplicate while a receiver exists
	tkOK(t, tkAck(t, arc, tkA))
	tkRefusedPut(t, asnd, tkA, 10, box, wire.ReasonDuplicate)
	if ok, err := env.Ops.RevokeDevice("alice", arcv.ID); err != nil || !ok {
		t.Fatalf("revoke the receiver: %v %v", ok, err)
	}
	tkRefusedPut(t, asnd, tkA, 10, box, wire.ReasonNoReceiver)

	// 4. the members of the frame are checked before all of it: a malformed put closes the stream with no answer, for a
	// member without a receiver as for a guest
	for _, fields := range []string{
		`,"packetId":"bad id!","size":10,"box":{"ct":"x"}`,
		`,"packetId":"` + tkB + `","size":0,"box":{"ct":"x"}`,
		`,"packetId":"` + tkB + `","size":-5,"box":{"ct":"x"}`,
		`,"packetId":"` + tkB + `","size":10,"box":[1]`,
		`,"packetId":"` + tkB + `","size":10`,
	} {
		for _, who := range []*testkit.Device{csnd, vd} {
			c, r, err := who.Hello()
			if err != nil || c == nil {
				t.Fatalf("hello: %v %s", err, ntDescribe(r))
			}
			if err := c.SendRaw(testkit.RawFrame(ntRaw(wire.TypeTicketPut, fields))); err != nil {
				t.Fatal(err)
			}
			requireNoAnswerAndClosed(t, "a malformed ticket-put", c)
			_ = c.Close()
		}
	}
}

// TestAPutIsRefusedNoReceiverWhenEveryReceiverIsSignedOut is item GK: a receiver is a device that declared the role
// and still holds a token; one signed out by a password reset is not.
func TestAPutIsRefusedNoReceiverWhenEveryReceiverIsSignedOut(t *testing.T) {
	env := testkit.StartServer(t, tkOpts("alice"))
	const newPassword = "Passw0rdOther"
	env.AddSecret(newPassword)
	tkReceiver(t, env, "alice")
	snd, _ := tkSender(t, env, "alice")
	box := tkBox("SIGNEDOUTBOX01")
	tkStored(t, tkPut(t, snd, tkA, box, sealedClipBytes(t, 50)))
	if n, err := env.Ops.SetPassword("alice", newPassword); err != nil || n != 2 {
		t.Fatalf("the password reset signed out %d devices, %v", n, err)
	}
	// every device of the account is signed out: the sender comes back as a new device that knows the new password
	nd := env.NewDevice("alice")
	nd.Password = newPassword
	mustEnroll(t, nd)
	tkRefusedPut(t, nd, tkB, 10, box, wire.ReasonNoReceiver)
}

// --- duplicate and retry ---

// TestARetryReplacesAnUnacknowledgedPacketAndAnAcknowledgedOneIsADuplicate is items GK and GQ: a retry of a packet no
// receiver has acknowledged replaces it (the old bytes go, the new ones are served), and a packet that was
// acknowledged, or answered, is a `duplicate` whatever the retry carries.
func TestARetryReplacesAnUnacknowledgedPacketAndAnAcknowledgedOneIsADuplicate(t *testing.T) {
	env := testkit.StartServer(t, tkOpts("alice"))
	rcv, rc := tkReceiver(t, env, "alice")
	snd, sc := tkSender(t, env, "alice")
	first, second := sealedClipBytes(t, 100), sealedClipBytes(t, 150)
	tkStored(t, tkPut(t, snd, tkA, tkBox("FIRSTBOX0001"), first))
	tkStored(t, tkPut(t, snd, tkA, tkBox("SECONDBOX0001"), second))

	q := tkList(t, rc, 0)
	if len(q.Records) != 1 {
		t.Fatalf("a retry leaves %d records, want 1", len(q.Records))
	}
	if q.Records[0].Size != 150 || string(q.Records[0].Box) != string(tkBox("SECONDBOX0001")) {
		t.Fatalf("a retry leaves a record of size %d, want the retry's 150 bytes and box", q.Records[0].Size)
	}
	td, raw, other := tkGet(t, rcv, tkA)
	if td == nil {
		t.Fatalf("get after a retry: %s", ntDescribe(other))
	}
	if !bytes.Equal(raw, second) || string(td.Box) != string(tkBox("SECONDBOX0001")) {
		t.Fatal("a fetch after a retry serves something other than the retry")
	}
	if bin, part, _ := tkFiles(env); bin != 1 || part != 0 {
		t.Fatalf("a retry leaves %d sealed files and %d unfinished puts, want 1 and 0", bin, part)
	}
	if p, b := env.Tickets.Held(); p != 1 || b != 150 {
		t.Fatalf("a retry leaves %d packets, %d bytes", p, b)
	}

	tkOK(t, tkAck(t, rc, tkA))
	tkRefusedPut(t, snd, tkA, 10, tkBox("THIRDBOX0001"), wire.ReasonDuplicate)
	tkRefusedPut(t, snd, tkA, 99999, tkBox("THIRDBOX0001"), wire.ReasonDuplicate)

	tkStored(t, tkPut(t, snd, tkB, tkBox("BBOX0001"), first))
	tkOK(t, tkResult(t, rc, tkB, tkBox("VERDICT0001")))
	tkRefusedPut(t, snd, tkB, 10, tkBox("THIRDBOX0001"), wire.ReasonDuplicate)

	if got := tkStages(tkStates(t, sc, tkA, tkB)); !slices.Equal(got, []string{"A=received", "B=answered"}) {
		t.Fatalf("the refused retries changed the stages: %v", got)
	}
}

// TestARetryAcknowledgedWhileItsBytesAreOnTheWayIsADuplicate is item GK: a retry that began while the packet was
// still held, and whose packet a receiver acknowledged before the last byte arrived, stores nothing.
func TestARetryAcknowledgedWhileItsBytesAreOnTheWayIsADuplicate(t *testing.T) {
	env := testkit.StartServer(t, tkOpts("alice"))
	_, rc := tkReceiver(t, env, "alice")
	snd, sc := tkSender(t, env, "alice")
	box := tkBox("RETRYBOX0001")
	tkStored(t, tkPut(t, snd, tkA, box, sealedClipBytes(t, 100)))

	c, ans := tkPutOpen(t, snd, tkA, 200, box)
	defer c.Close()
	if _, ok := ans.(*wire.TicketReady); !ok {
		t.Fatalf("want ticket-ready, got %s", ntDescribe(ans))
	}
	tkOK(t, tkAck(t, rc, tkA))
	if _, err := c.Conn.Write(sealedClipBytes(t, 200)); err != nil {
		t.Fatal(err)
	}
	last, err := c.Recv(5 * time.Second)
	if err != nil {
		t.Fatal(err)
	}
	ntRefused(t, last, wire.ReasonDuplicate)
	eventually(t, "no sealed file and no unfinished put", func() bool {
		bin, part, _ := tkFiles(env)
		return bin == 0 && part == 0
	})
	if got := tkStages(tkStates(t, sc, tkA)); !slices.Equal(got, []string{"A=received"}) {
		t.Fatalf("the stage after the refused retry: %v", got)
	}
}

// --- the hint ---

// TestTicketArrivedGoesToTheReceiversOfTheAccountOnly is items GK and GR: after a stored put every online device of
// the account that declared `ticket-inbox` is told with the number of packets nobody has acknowledged; no other
// device, no other account, and nobody on connect.
func TestTicketArrivedGoesToTheReceiversOfTheAccountOnly(t *testing.T) {
	env := testkit.StartServer(t, tkOpts("alice", "bob"))
	_, rc1 := tkReceiver(t, env, "alice")
	_, rc2 := tkReceiver(t, env, "alice")
	snd, sc := tkSender(t, env, "alice")
	_, nc := ntDeviceRoles(t, env, "alice", []string{wire.RoleNotes})
	_, bc := tkReceiver(t, env, "bob")
	arrived := func(what string, ctl *testkit.Control, count int) {
		t.Helper()
		ans, err := ctl.Await(3*time.Second, wire.TypeTicketArrived)
		if err != nil {
			t.Fatalf("%s: %v", what, err)
		}
		if got := ans.(*wire.TicketArrived).Count; got != count {
			t.Fatalf("%s: count %d, want %d", what, got, count)
		}
	}
	box := tkBox("ARRIVEDBOX0001")

	tkStored(t, tkPut(t, snd, tkA, box, sealedClipBytes(t, 50)))
	arrived("the first receiver", rc1, 1)
	arrived("the second receiver", rc2, 1)
	tkStored(t, tkPut(t, snd, tkB, box, sealedClipBytes(t, 50)))
	arrived("the first receiver, second packet", rc1, 2)
	arrived("the second receiver, second packet", rc2, 2)
	// the line is written after the push was queued: the barrier before saying who was not told
	eventually(t, "two pushes to be logged", func() bool { return ntLogCount(env, "ticket-arrived-pushed") >= 2 })
	for _, l := range env.Log.Lines() {
		if strings.Contains(l, "\tticket-arrived-pushed\t") && !strings.Contains(l, "queued=2") {
			t.Fatalf("a push reached other than the two receivers: %q", l)
		}
	}
	for name, ctl := range map[string]*testkit.Control{"the sender": sc, "a notes device": nc, "a receiver of another account": bc} {
		if ans, err := ctl.Await(200*time.Millisecond, wire.TypeTicketArrived); err == nil {
			t.Fatalf("%s was told %s", name, ntDescribe(ans))
		}
	}

	// an acknowledged packet leaves the count
	tkOK(t, tkAck(t, rc1, tkA))
	tkStored(t, tkPut(t, snd, tkC, box, sealedClipBytes(t, 50)))
	arrived("the first receiver, after an ack", rc1, 2)
	arrived("the second receiver, after an ack", rc2, 2)

	// nothing is pushed on connect: a receiver that comes online hears nothing until the next put
	_, late := tkReceiver(t, env, "alice")
	if ans, err := late.Await(300*time.Millisecond, wire.TypeTicketArrived); err == nil {
		t.Fatalf("a receiver that connected was told %s", ntDescribe(ans))
	}
}

// --- list ---

// TestTheListIsOldestFirstAndTheCursorSkipsWhatItAlreadyHas is item GK: `ticket-list` answers the stored packets of
// the account, oldest first, without the first `since` of them; a `since` past the end is an empty listing, and an
// acknowledged packet leaves the listing.
func TestTheListIsOldestFirstAndTheCursorSkipsWhatItAlreadyHas(t *testing.T) {
	env := testkit.StartServer(t, tkOpts("alice"))
	_, rc := tkReceiver(t, env, "alice")
	snd, _ := tkSender(t, env, "alice")
	for _, id := range []string{tkA, tkB, tkC, tkD} {
		tkStored(t, tkPut(t, snd, id, tkBox("LISTBOX"+tkShort(id)), sealedClipBytes(t, 50)))
	}
	check := func(what string, since int64, want ...string) {
		t.Helper()
		q := tkList(t, rc, since)
		if got := tkQueueIDs(q); !slices.Equal(got, want) || q.More {
			t.Fatalf("%s: records %v, more %v, want %v", what, got, q.More, want)
		}
	}
	check("since 0", 0, "A", "B", "C", "D")
	check("since 1", 1, "B", "C", "D")
	check("since 3", 3, "D")
	check("since 4", 4)
	check("since far past the end", 40)
	q := tkList(t, rc, 0)
	for _, r := range q.Records {
		if r.Size != 50 || r.SourceDeviceID != snd.ID || string(r.Box) != string(tkBox("LISTBOX"+tkShort(r.PacketID))) {
			t.Fatalf("record %s: size %d, a box of %d bytes", tkShort(r.PacketID), r.Size, len(r.Box))
		}
	}
	// what is acknowledged leaves the listing, so `since` counts what is still stored
	tkOK(t, tkAck(t, rc, tkB))
	check("since 0 after an ack", 0, "A", "C", "D")
	check("since 1 after an ack", 1, "C", "D")
}

// TestAListingTooBigForOneFrameIsPagedWithMore is item GK: records are added while the `ticket-queue` frame fits, at
// least one always goes, and `more` says that others are left; the receiver continues with `since`.
func TestAListingTooBigForOneFrameIsPagedWithMore(t *testing.T) {
	t.Run("two of three records fit", func(t *testing.T) {
		env := testkit.StartServer(t, tkOpts("alice"))
		_, rc := tkReceiver(t, env, "alice")
		snd, _ := tkSender(t, env, "alice")
		for _, id := range []string{tkA, tkB, tkC} {
			tkStored(t, tkPut(t, snd, id, ntSized(100000, "PAGE"+tkShort(id)), sealedClipBytes(t, 10)))
		}
		first := tkList(t, rc, 0)
		if got := tkQueueIDs(first); !slices.Equal(got, []string{"A", "B"}) || !first.More {
			t.Fatalf("the first page: records %v, more %v", got, first.More)
		}
		second := tkList(t, rc, 2)
		if got := tkQueueIDs(second); !slices.Equal(got, []string{"C"}) || second.More {
			t.Fatalf("the second page: records %v, more %v", got, second.More)
		}
	})
	t.Run("one record is always sent", func(t *testing.T) {
		env := testkit.StartServer(t, tkOpts("alice"))
		_, rc := tkReceiver(t, env, "alice")
		snd, _ := tkSender(t, env, "alice")
		for _, id := range []string{tkA, tkB} {
			tkStored(t, tkPut(t, snd, id, ntSized(200000, "BIG"+tkShort(id)), sealedClipBytes(t, 10)))
		}
		first := tkList(t, rc, 0)
		if got := tkQueueIDs(first); !slices.Equal(got, []string{"A"}) || !first.More {
			t.Fatalf("the first page: records %v, more %v", got, first.More)
		}
		second := tkList(t, rc, 1)
		if got := tkQueueIDs(second); !slices.Equal(got, []string{"B"}) || second.More {
			t.Fatalf("the second page: records %v, more %v", got, second.More)
		}
	})
}

// --- get ---

// TestAGetAnswersTicketDataThenExactlySizeRawBytes is item GK: `ticket-data` with the size and the box as they were
// stored, then exactly `size` raw bytes, then the server closes the stream; the packet stays held until it is
// acknowledged, and a packet the server does not hold is `not-found`.
func TestAGetAnswersTicketDataThenExactlySizeRawBytes(t *testing.T) {
	env := testkit.StartServer(t, tkOpts("alice"))
	rcv, _ := tkReceiver(t, env, "alice")
	snd, _ := tkSender(t, env, "alice")
	data := sealedClipBytes(t, 300000) // several of the server's read pieces
	box := tkBox("GETBOX0001")
	tkStored(t, tkPut(t, snd, tkA, box, data))

	for round := 1; round <= 2; round++ { // a fetch does not consume the packet
		td, raw, other := tkGet(t, rcv, tkA)
		if td == nil {
			t.Fatalf("round %d: %s", round, ntDescribe(other))
		}
		if td.PacketID != tkA || td.Size != int64(len(data)) || string(td.Box) != string(box) {
			t.Fatalf("round %d: ticket-data names packet %s, size %d, a box of %d bytes", round, tkShort(td.PacketID), td.Size, len(td.Box))
		}
		if !bytes.Equal(raw, data) {
			t.Fatalf("round %d: the raw bytes are not the sealed bytes that were put", round)
		}
	}
	if p, b := env.Tickets.Held(); p != 1 || b != int64(len(data)) {
		t.Fatalf("after two fetches the store holds %d packets, %d bytes", p, b)
	}
	if td, _, other := tkGet(t, rcv, tkB); td != nil {
		t.Fatal("a packet that was never stored was delivered")
	} else {
		ntRefused(t, other, wire.ReasonNotFound)
	}
}

// --- ack and result ---

// TestAnAckDeletesTheSealedBytesAndIsIdempotent is items GK and GQ: `ticket-ok` with the packetId and the time, the
// stage `received`, the sealed bytes gone, the packet no longer listed or served; a second ack of a held packet is ok
// again and a packet that is not held is `not-found`.
func TestAnAckDeletesTheSealedBytesAndIsIdempotent(t *testing.T) {
	clock := newClock()
	o := tkOpts("alice")
	o.Now = clock.Now
	env := testkit.StartServer(t, o)
	rcv, rc := tkReceiver(t, env, "alice")
	snd, sc := tkSender(t, env, "alice")
	tkStored(t, tkPut(t, snd, tkA, tkBox("ACKBOXA0001"), sealedClipBytes(t, 500)))
	tkStored(t, tkPut(t, snd, tkB, tkBox("ACKBOXB0001"), sealedClipBytes(t, 700)))

	ok := tkOK(t, tkAck(t, rc, tkA))
	if ok.PacketID != tkA || ok.StoredAt != wire.FormatTime(clock.Now()) {
		t.Fatalf("ticket-ok names packet %s at %s, want packet A at %s", tkShort(ok.PacketID), ok.StoredAt, wire.FormatTime(clock.Now()))
	}
	if got := tkStages(tkStates(t, sc, tkA, tkB)); !slices.Equal(got, []string{"A=received", "B=stored"}) {
		t.Fatalf("stages after an ack: %v", got)
	}
	eventually(t, "the sealed bytes of the acknowledged packet to be gone", func() bool {
		bin, _, _ := tkFiles(env)
		return bin == 1
	})
	if blob, err := env.Tickets.Read("alice", tkA); !errors.Is(err, tickets.ErrNotFound) {
		if blob != nil {
			_ = blob.Close()
		}
		t.Fatalf("an acknowledged packet is still readable: %v", err)
	}
	if got := tkQueueIDs(tkList(t, rc, 0)); !slices.Equal(got, []string{"B"}) {
		t.Fatalf("the listing after an ack: %v", got)
	}
	if td, _, other := tkGet(t, rcv, tkA); td != nil {
		t.Fatal("an acknowledged packet was delivered")
	} else {
		ntRefused(t, other, wire.ReasonNotFound)
	}
	if p, b := env.Tickets.Held(); p != 1 || b != 700 {
		t.Fatalf("the store holds %d packets, %d bytes after an ack, want packet B alone", p, b)
	}

	tkOK(t, tkAck(t, rc, tkA)) // idempotent
	if got := tkStages(tkStates(t, sc, tkA)); !slices.Equal(got, []string{"A=received"}) {
		t.Fatalf("stage after a second ack: %v", got)
	}
	ntRefused(t, tkAck(t, rc, tkC), wire.ReasonNotFound)
}

// TestAResultStoresTheVerdictAndTheStageBecomesAnswered is items GK and GQ: `ticket-ok` with the packetId, the
// verdict kept as it came and the stage `answered`; a verdict for a packet that is still stored acknowledges it
// first (the bytes go); a second verdict replaces the first; an unknown packet is `not-found`.
func TestAResultStoresTheVerdictAndTheStageBecomesAnswered(t *testing.T) {
	env := testkit.StartServer(t, tkOpts("alice"))
	_, rc := tkReceiver(t, env, "alice")
	snd, sc := tkSender(t, env, "alice")
	for _, id := range []string{tkA, tkB, tkC} {
		tkStored(t, tkPut(t, snd, id, tkBox("RESBOX"+tkShort(id)), sealedClipBytes(t, 300)))
	}

	// a verdict on a stored packet implies the ack
	v1, v2, v3 := tkBox("VERDICTONE"), tkBox("VERDICTTWO"), tkBox("VERDICTTHREE")
	if ok := tkOK(t, tkResult(t, rc, tkA, v1)); ok.PacketID != tkA {
		t.Fatalf("ticket-ok names packet %s", tkShort(ok.PacketID))
	}
	s := tkStates(t, sc, tkA)
	if got := tkStages(s); !slices.Equal(got, []string{"A=answered"}) || string(s.Records[0].Box) != string(v1) {
		t.Fatalf("after a verdict: %v", got)
	}
	eventually(t, "the sealed bytes of the answered packet to be gone", func() bool {
		bin, _, _ := tkFiles(env)
		return bin == 2
	})
	// acknowledged first, answered later
	tkOK(t, tkAck(t, rc, tkB))
	tkOK(t, tkResult(t, rc, tkB, v2))
	// a second verdict replaces the first
	tkOK(t, tkResult(t, rc, tkA, v3))
	s = tkStates(t, sc, tkA, tkB, tkC)
	if got := tkStages(s); !slices.Equal(got, []string{"A=answered", "B=answered", "C=stored"}) {
		t.Fatalf("stages: %v", got)
	}
	if string(s.Records[0].Box) != string(v3) || string(s.Records[1].Box) != string(v2) || len(s.Records[2].Box) != 0 {
		t.Fatal("the verdicts are not the ones that were sent last, or a stored packet carries a box")
	}
	if got := tkQueueIDs(tkList(t, rc, 0)); !slices.Equal(got, []string{"C"}) {
		t.Fatalf("the listing after the verdicts: %v", got)
	}
	ntRefused(t, tkResult(t, rc, tkD, v1), wire.ReasonNotFound)
}

// --- state ---

// TestTicketStateAnswersInTheOrderOfTheRequestAndSkipsWhatItDoesNotHold is items GK and GR: one record per held id,
// in the order of the request, a repeated id once at its first place, an absent id omitted, `[]` when none is held;
// only `answered` carries the verdict box; any member device may ask.
func TestTicketStateAnswersInTheOrderOfTheRequestAndSkipsWhatItDoesNotHold(t *testing.T) {
	env := testkit.StartServer(t, tkOpts("alice"))
	_, rc := tkReceiver(t, env, "alice")
	snd, sc := tkSender(t, env, "alice")
	for _, id := range []string{tkA, tkB, tkC} {
		tkStored(t, tkPut(t, snd, id, tkBox("STATEBOX"+tkShort(id)), sealedClipBytes(t, 100)))
	}
	tkOK(t, tkAck(t, rc, tkB))
	verdict := tkBox("STATEVERDICT")
	tkOK(t, tkResult(t, rc, tkC, verdict))

	s := tkStates(t, sc, tkC, tkA, tkE, tkB, tkA)
	if got := tkStages(s); !slices.Equal(got, []string{"C=answered", "A=stored", "B=received"}) {
		t.Fatalf("records for [C A E B A]: %v", got)
	}
	if string(s.Records[0].Box) != string(verdict) || len(s.Records[1].Box) != 0 || len(s.Records[2].Box) != 0 {
		t.Fatal("only the answered packet carries a box, and it is the verdict as sent")
	}
	none := tkStates(t, sc, tkD, tkE)
	if len(none.Records) != 0 || none.Records == nil {
		t.Fatalf("no id held: %d records, nil %v; want an empty list", len(none.Records), none.Records == nil)
	}
	if got := tkStages(tkStates(t, rc, tkA)); !slices.Equal(got, []string{"A=stored"}) {
		t.Fatalf("a receiver asking for its own account's packet: %v", got)
	}
}

// TestAStateAnswerAboveTheFrameBoundIsRefusedCapacity is item GS: a `ticket-states` answer above 262144 bytes is not
// sent; the answer is `capacity`, and the sender asks again with fewer ids.
func TestAStateAnswerAboveTheFrameBoundIsRefusedCapacity(t *testing.T) {
	env := testkit.StartServer(t, tkOpts("alice"))
	_, rc := tkReceiver(t, env, "alice")
	snd, sc := tkSender(t, env, "alice")
	verdicts := map[string]json.RawMessage{}
	for _, id := range []string{tkA, tkB, tkC} {
		tkStored(t, tkPut(t, snd, id, tkBox("CAPBOX"+tkShort(id)), sealedClipBytes(t, 10)))
		verdicts[id] = ntSized(110000, "VERDICT"+tkShort(id))
		tkOK(t, tkResult(t, rc, id, verdicts[id])) // each alone fits a ticket-states frame
	}
	ntRefused(t, tkAskStates(t, sc, tkA, tkB, tkC), wire.ReasonCapacity)
	s := tkStates(t, sc, tkA, tkB)
	if got := tkStages(s); !slices.Equal(got, []string{"A=answered", "B=answered"}) {
		t.Fatalf("two verdicts: %v", got)
	}
	if string(s.Records[0].Box) != string(verdicts[tkA]) || string(s.Records[1].Box) != string(verdicts[tkB]) {
		t.Fatal("a verdict came back changed")
	}
}

// TestAVerdictThatCouldNotBeDeliveredIsRefusedCapacityAndNothingIsStored is item GS: a verdict whose one-record
// `ticket-states` frame would be above 262144 bytes is `capacity` and is not kept (nor does it acknowledge the
// packet); the largest verdict that fits is kept.
func TestAVerdictThatCouldNotBeDeliveredIsRefusedCapacityAndNothingIsStored(t *testing.T) {
	env := testkit.StartServer(t, tkOpts("alice"))
	rcv, rc := tkReceiver(t, env, "alice")
	snd, sc := tkSender(t, env, "alice")
	data := sealedClipBytes(t, 100)
	tkStored(t, tkPut(t, snd, tkA, tkBox("VERDBOX0001"), data))

	lo, hi := 9, wire.MaxFrameAuth // the box of 9 bytes fits, a box of the frame's size cannot
	for hi-lo > 1 {
		mid := (lo + hi) / 2
		if wire.TicketVerdictFits(tkA, ntSized(mid, "")) {
			lo = mid
		} else {
			hi = mid
		}
	}
	over := ntSized(lo+1, "OVERVERDICT")
	body, err := wire.Encode(&wire.TicketResult{PacketID: tkA, Box: over})
	if err != nil || len(body) > wire.MaxFrameAuth {
		t.Fatalf("the test needs a ticket-result that a stream accepts (%d bytes, %v)", len(body), err)
	}
	ntRefused(t, tkResult(t, rc, tkA, over), wire.ReasonCapacity)
	if got := tkStages(tkStates(t, sc, tkA)); !slices.Equal(got, []string{"A=stored"}) {
		t.Fatalf("a refused verdict changed the stage: %v", got)
	}
	if td, raw, other := tkGet(t, rcv, tkA); td == nil || !bytes.Equal(raw, data) {
		t.Fatalf("a refused verdict acknowledged the packet: %s", ntDescribe(other))
	}
	// the largest box that fits is kept
	fits := ntSized(lo, "FITSVERDICT")
	tkOK(t, tkResult(t, rc, tkA, fits))
	s := tkStates(t, sc, tkA)
	if got := tkStages(s); !slices.Equal(got, []string{"A=answered"}) || string(s.Records[0].Box) != string(fits) {
		t.Fatalf("the verdict at the bound: %v", got)
	}
}

// --- projects ---

// TestProjectsPutThenGetReturnsTheNewestBoxAndNotFoundBeforeAny is items GK and GR: a receiver puts its project list
// and `ticket-ok` carries only `storedAt`; any member device gets the newest box; before any the answer is
// `not-found`; another account has its own.
func TestProjectsPutThenGetReturnsTheNewestBoxAndNotFoundBeforeAny(t *testing.T) {
	clock := newClock()
	o := tkOpts("alice", "bob")
	o.Now = clock.Now
	env := testkit.StartServer(t, o)
	_, rc := tkReceiver(t, env, "alice")
	_, sc := tkSender(t, env, "alice")
	_, bsc := tkSender(t, env, "bob")

	ntRefused(t, tkProjectsGet(t, sc), wire.ReasonNotFound)
	ntRefused(t, tkProjectsGet(t, rc), wire.ReasonNotFound)

	p1, p2 := tkBox("PROJECTSONE"), tkBox("PROJECTSTWO")
	ok := tkOK(t, tkProjectsPut(t, rc, p1))
	if ok.PacketID != "" || ok.StoredAt != wire.FormatTime(clock.Now()) {
		t.Fatalf("ticket-ok of a projects put: packetId %q, storedAt %q", ok.PacketID, ok.StoredAt)
	}
	for who, ctl := range map[string]*testkit.Control{"the sender": sc, "the receiver": rc} {
		if got := tkProjects(t, ctl); string(got) != string(p1) {
			t.Fatalf("%s gets a box of %d bytes, not the one put", who, len(got))
		}
	}
	tkOK(t, tkProjectsPut(t, rc, p2))
	if got := tkProjects(t, sc); string(got) != string(p2) {
		t.Fatalf("after a second put the box has %d bytes, not the newest", len(got))
	}
	ntRefused(t, tkProjectsGet(t, bsc), wire.ReasonNotFound)
	if n := env.Tickets.Records(); n != 0 {
		t.Fatalf("a project box counted as %d packets", n)
	}
}

// --- who may call what ---

// TestOnlyAReceiverDeviceMayListGetAckResultAndPutProjects is item GI: the receiver's frames need the role
// `ticket-inbox` on the calling device; the sender's frames (put, state, projects-get) need only a member account.
func TestOnlyAReceiverDeviceMayListGetAckResultAndPutProjects(t *testing.T) {
	env := testkit.StartServer(t, tkOpts("alice"))
	rcv, rc := tkReceiver(t, env, "alice")
	snd, sc := tkSender(t, env, "alice")
	nd, nc := ntDeviceRoles(t, env, "alice", []string{wire.RoleNotes})
	data := sealedClipBytes(t, 100)
	tkStored(t, tkPut(t, snd, tkA, tkBox("WHOBOXA0001"), data)) // a sender needs no role

	for _, c := range []struct {
		name string
		d    *testkit.Device
		ctl  *testkit.Control
	}{{"a device with no ticket role", snd, sc}, {"a notes device", nd, nc}} {
		ntRefused(t, tkListAns(t, c.ctl, 0), wire.ReasonNotPermitted)
		ntRefused(t, tkAck(t, c.ctl, tkA), wire.ReasonNotPermitted)
		ntRefused(t, tkResult(t, c.ctl, tkA, tkBox("NOTALLOWED")), wire.ReasonNotPermitted)
		ntRefused(t, tkProjectsPut(t, c.ctl, tkBox("NOTALLOWED")), wire.ReasonNotPermitted)
		td, _, other := tkGet(t, c.d, tkA)
		if td != nil {
			t.Fatalf("%s fetched a packet", c.name)
		}
		ntRefused(t, other, wire.ReasonNotPermitted)

		// the sender's frames are open to it
		if got := tkStages(tkStates(t, c.ctl, tkA)); !slices.Equal(got, []string{"A=stored"}) {
			t.Fatalf("%s asked for a state: %v", c.name, got)
		}
		ntRefused(t, tkProjectsGet(t, c.ctl), wire.ReasonNotFound) // not-found, not not-permitted
	}
	tkStored(t, tkPut(t, nd, tkB, tkBox("WHOBOXB0001"), data))

	// the refused frames changed nothing
	if got := tkStages(tkStates(t, sc, tkA, tkB)); !slices.Equal(got, []string{"A=stored", "B=stored"}) {
		t.Fatalf("stages after the refusals: %v", got)
	}
	if td, raw, _ := tkGet(t, rcv, tkA); td == nil || !bytes.Equal(raw, data) {
		t.Fatal("the receiver cannot fetch the packet the refusals left")
	}
	ntRefused(t, tkProjectsGet(t, sc), wire.ReasonNotFound)
	if got := tkQueueIDs(tkList(t, rc, 0)); !slices.Equal(got, []string{"A", "B"}) {
		t.Fatalf("the receiver's listing: %v", got)
	}
}

// TestAGuestIsRefusedEveryTicketFrame is item GK: a guest may not do anything with tickets, even from a device that
// declared `ticket-inbox`.
func TestAGuestIsRefusedEveryTicketFrame(t *testing.T) {
	env := testkit.StartServer(t, tkOpts("alice"))
	if _, _, err := env.Ops.AddAccountKind("visitor", testkit.TestPassword, "guest"); err != nil {
		t.Fatal(err)
	}
	vd, vc := ntDeviceRoles(t, env, "visitor", []string{wire.RoleTicketInbox})
	ntRefused(t, tkListAns(t, vc, 0), wire.ReasonNotPermitted)
	ntRefused(t, tkAck(t, vc, tkA), wire.ReasonNotPermitted)
	ntRefused(t, tkResult(t, vc, tkA, tkBox("GUESTBOX")), wire.ReasonNotPermitted)
	ntRefused(t, tkAskStates(t, vc, tkA), wire.ReasonNotPermitted)
	ntRefused(t, tkProjectsPut(t, vc, tkBox("GUESTBOX")), wire.ReasonNotPermitted)
	ntRefused(t, tkProjectsGet(t, vc), wire.ReasonNotPermitted)
	tkRefusedPut(t, vd, tkA, 10, tkBox("GUESTBOX"), wire.ReasonNotPermitted)
	if td, _, other := tkGet(t, vd, tkA); td != nil {
		t.Fatal("a guest fetched a packet")
	} else {
		ntRefused(t, other, wire.ReasonNotPermitted)
	}
	if n := env.Tickets.Records(); n != 0 {
		t.Fatalf("a guest's frames stored %d records", n)
	}
	if _, err := os.Stat(filepath.Join(env.DataDir, tickets.Dir)); !os.IsNotExist(err) {
		t.Fatalf("a guest's frames created the store folder: %v", err)
	}
}

// --- expiry ---

// TestPacketsAndTheirRecordsExpireAtTheRetention is item GK: packets of every stage, their bytes and their records
// go once the retention after `storedAt` has passed; an acknowledged id is not a duplicate any more afterwards.
func TestPacketsAndTheirRecordsExpireAtTheRetention(t *testing.T) {
	clock := newClock()
	o := tkOpts("alice")
	o.Now = clock.Now
	o.TicketRetention = 2 * time.Hour
	env := testkit.StartServer(t, o)
	rcv, rc := tkReceiver(t, env, "alice")
	snd, sc := tkSender(t, env, "alice")
	box := tkBox("EXPIREBOX0001")
	for _, id := range []string{tkA, tkB, tkC} {
		tkStored(t, tkPut(t, snd, id, box, sealedClipBytes(t, 100)))
	}
	tkOK(t, tkAck(t, rc, tkB))
	tkOK(t, tkResult(t, rc, tkC, tkBox("EXPIREVERDICT")))
	// the streams of the account are closed first: a clock that jumps expires every keepalive window
	rc.Close()
	sc.Close()

	clock.Add(2*time.Hour - time.Second)
	env.Engine.Sweep(clock.Now())
	if n := env.Tickets.Records(); n != 3 {
		t.Fatalf("a second before the retention the store holds %d records, want 3", n)
	}
	clock.Add(2 * time.Second)
	env.Engine.Sweep(clock.Now())
	if n := env.Tickets.Records(); n != 0 {
		t.Fatalf("a second after the retention the store holds %d records", n)
	}
	if bin, part, rec := tkFiles(env); bin+part+rec != 0 {
		t.Fatalf("after the expiry the store folder holds %d sealed files, %d unfinished puts, %d records", bin, part, rec)
	}
	expired := false
	for _, l := range env.Log.Lines() {
		if strings.Contains(l, "\ttickets-expired\t") && strings.Contains(l, "count=3") {
			expired = true
		}
	}
	if !expired {
		t.Fatal("no tickets-expired line with count=3 was logged")
	}

	// what expired is gone for every frame, and the acknowledged id may be put again
	rc2, err := rcv.OnlineQuietly()
	if err != nil {
		t.Fatal(err)
	}
	if td, _, other := tkGet(t, rcv, tkA); td != nil {
		t.Fatal("an expired packet was delivered")
	} else {
		ntRefused(t, other, wire.ReasonNotFound)
	}
	ntRefused(t, tkAck(t, rc2, tkB), wire.ReasonNotFound)
	if s := tkStates(t, rc2, tkA, tkB, tkC); len(s.Records) != 0 {
		t.Fatalf("expired packets still have states: %v", tkStages(s))
	}
	tkStored(t, tkPut(t, snd, tkB, box, sealedClipBytes(t, 100)))
}

// --- erasure ---

const (
	tkAliceTag = "ALICETICKETBOX0001"
	tkBobTag   = "BOBTICKETBOX0001"
)

type tkSeeded struct {
	env  *testkit.Env
	arcv *testkit.Device
	arc  *testkit.Control
	asnd *testkit.Device
}

// tkSeedTwoAccounts starts a server whose alice holds a stored packet (A), an acknowledged one (B), an answered one
// (C) and a project box, and whose bob holds one stored packet and a project box.
func tkSeedTwoAccounts(t *testing.T) tkSeeded {
	t.Helper()
	env := testkit.StartServer(t, tkOpts("alice", "bob"))
	env.AddSecret(tkAliceTag)
	env.AddSecret(tkBobTag)
	arcv, arc := tkReceiver(t, env, "alice")
	asnd, _ := tkSender(t, env, "alice")
	_, brc := tkReceiver(t, env, "bob")
	bsnd, _ := tkSender(t, env, "bob")
	for _, id := range []string{tkA, tkB, tkC} {
		tkStored(t, tkPut(t, asnd, id, tkBox(tkAliceTag), sealedClipBytes(t, 200)))
	}
	tkOK(t, tkAck(t, arc, tkB))
	tkOK(t, tkResult(t, arc, tkC, tkBox(tkAliceTag)))
	tkOK(t, tkProjectsPut(t, arc, tkBox(tkAliceTag)))
	tkStored(t, tkPut(t, bsnd, tkA, tkBox(tkBobTag), sealedClipBytes(t, 300)))
	tkOK(t, tkProjectsPut(t, brc, tkBox(tkBobTag)))
	if bin, _, rec := tkFiles(env); bin != 2 || rec != 6 {
		t.Fatalf("the seeded store holds %d sealed files and %d record files, want 2 and 6", bin, rec)
	}
	return tkSeeded{env: env, arcv: arcv, arc: arc, asnd: asnd}
}

// tkAssertAliceGoneBobKept waits for alice's tickets to be erased - packets, sealed bytes, stage records and the
// project box, in memory and on disk - and checks that bob lost nothing.
func tkAssertAliceGoneBobKept(t *testing.T, env *testkit.Env) {
	t.Helper()
	eventually(t, "alice's tickets to be erased", func() bool {
		return env.Tickets.Records() == 1
	})
	if got := env.Tickets.States("alice", []string{tkA, tkB, tkC}); len(got) != 0 {
		t.Fatalf("alice still has %d states", len(got))
	}
	if got := env.Tickets.List("alice", 0); len(got) != 0 {
		t.Fatalf("alice still lists %d packets", len(got))
	}
	if _, ok := env.Tickets.Projects("alice"); ok {
		t.Fatal("alice's project box is still there")
	}
	// on disk: bob's packet record, its sealed bytes and his project file, and nothing of alice
	if bin, part, rec := tkFiles(env); bin != 1 || part != 0 || rec != 2 {
		t.Fatalf("the store folder holds %d sealed files, %d unfinished puts, %d record files, want 1, 0 and 2", bin, part, rec)
	}
	got := env.Tickets.List("bob", 0)
	if len(got) != 1 || got[0].PacketID != tkA || got[0].Size != 300 || string(got[0].Box) != string(tkBox(tkBobTag)) {
		t.Fatalf("bob's packet changed: %d listed", len(got))
	}
	if box, ok := env.Tickets.Projects("bob"); !ok || string(box) != string(tkBox(tkBobTag)) {
		t.Fatal("bob's project box changed")
	}
}

// TestAnAccountsTicketsAreErasedWithTheAccountAndWhenItBecomesAGuest is items AU and AO and GL: the account's
// packets, bytes, stage records and project box go when the holder deletes the account, when the operator removes
// it, and when the operator makes it a guest - and no other account loses anything.
func TestAnAccountsTicketsAreErasedWithTheAccountAndWhenItBecomesAGuest(t *testing.T) {
	t.Run("the holder deletes the account", func(t *testing.T) {
		s := tkSeedTwoAccounts(t)
		ans, err := s.arc.Request(&wire.AccountDelete{Password: testkit.TestPassword}, 5*time.Second, wire.TypeAccountDeleted, wire.TypeRefused)
		if err != nil || ans.TypeName() != wire.TypeAccountDeleted {
			t.Fatalf("account-delete: %v %s", err, ntDescribe(ans))
		}
		tkAssertAliceGoneBobKept(t, s.env)
	})
	t.Run("the operator removes the account", func(t *testing.T) {
		s := tkSeedTwoAccounts(t)
		if err := s.env.Ops.RemoveAccount("alice"); err != nil {
			t.Fatal(err)
		}
		tkAssertAliceGoneBobKept(t, s.env)
	})
	t.Run("the operator makes the account a guest", func(t *testing.T) {
		s := tkSeedTwoAccounts(t)
		if changed, err := s.env.Ops.SetKind("alice", "guest"); err != nil || !changed {
			t.Fatalf("set kind: changed %v, %v", changed, err)
		}
		tkAssertAliceGoneBobKept(t, s.env)
		// a guest does nothing with tickets, even from the device that declared the role
		gc, err := s.arcv.OnlineQuietly()
		if err != nil {
			t.Fatal(err)
		}
		ntRefused(t, tkListAns(t, gc, 0), wire.ReasonNotPermitted)
		gc.Close()
		// a member again: nothing is listed, and the id that had been acknowledged is not a duplicate any more
		if changed, err := s.env.Ops.SetKind("alice", "member"); err != nil || !changed {
			t.Fatalf("set kind back: changed %v, %v", changed, err)
		}
		mc, err := s.arcv.OnlineQuietly()
		if err != nil {
			t.Fatal(err)
		}
		if q := tkList(t, mc, 0); len(q.Records) != 0 {
			t.Fatalf("the member again lists %d packets", len(q.Records))
		}
		tkStored(t, tkPut(t, s.asnd, tkB, tkBox("AFTERBOX"), sealedClipBytes(t, 50)))
	})
}

// TestAPutThatOutlivesItsAccountIsNotStored is items AU and AO: a put whose bytes finish after the account was
// removed or made a guest is refused (or its stream is closed) and leaves nothing - no record, no bytes.
func TestAPutThatOutlivesItsAccountIsNotStored(t *testing.T) {
	for _, c := range []struct {
		name string
		act  func(*testkit.Env) error
	}{
		{"the account is removed", func(env *testkit.Env) error { return env.Ops.RemoveAccount("alice") }},
		{"the account becomes a guest", func(env *testkit.Env) error { _, err := env.Ops.SetKind("alice", "guest"); return err }},
	} {
		t.Run(c.name, func(t *testing.T) {
			env := testkit.StartServer(t, tkOpts("alice"))
			tkReceiver(t, env, "alice")
			snd, _ := tkSender(t, env, "alice")
			data := sealedClipBytes(t, 500)
			cn, ans := tkPutOpen(t, snd, tkA, int64(len(data)), tkBox("OUTLIVEBOX"))
			defer cn.Close()
			if _, ok := ans.(*wire.TicketReady); !ok {
				t.Fatalf("want ticket-ready, got %s", ntDescribe(ans))
			}
			if err := c.act(env); err != nil {
				t.Fatal(err)
			}
			_, _ = cn.Conn.Write(data) // the server may have closed the stream already
			if last, err := cn.Recv(5 * time.Second); err == nil {
				ntRefused(t, last, wire.ReasonNotPermitted)
			}
			eventually(t, "the unfinished put to leave nothing", func() bool {
				bin, part, rec := tkFiles(env)
				return bin+part+rec == 0
			})
			if n := env.Tickets.Records(); n != 0 {
				t.Fatalf("a put that outlived its account stored %d records", n)
			}
			if p, b := env.Tickets.Held(); p != 0 || b != 0 {
				t.Fatalf("a put that outlived its account holds %d packets, %d bytes", p, b)
			}
		})
	}
}

// --- the log ---

// TestNoPacketIdAndNoBoxOfATicketReachesALogOrTheAuditButTheTagDoes is item GL: every path of the channel that writes a
// line - a put, a refusal, a fetch, a listing, the push, an ack, a verdict, a state, the project box, the erasure and
// the expiry - names a packet by the first 8 hex characters of the SHA-256 of its packetId and never by the packetId,
// a member of a box, or a sealed byte.
func TestNoPacketIdAndNoBoxOfATicketReachesALogOrTheAuditButTheTagDoes(t *testing.T) {
	clock := newClock()
	var audit auditCapture
	o := tkOpts("alice", "bob")
	o.Now = clock.Now
	o.TicketRetention = 2 * time.Hour
	o.Audit = logx.NewAudit(&audit)
	env := testkit.StartServer(t, o)
	if _, _, err := env.Ops.AddAccountKind("visitor", testkit.TestPassword, "guest"); err != nil {
		t.Fatal(err)
	}
	ids := []string{"LEAKPACKETIDAAAA0001", "LEAKPACKETIDBBBB0002", "LEAKPACKETIDCCCC0003", "LEAKPACKETIDDDDD0004"}
	needles := append([]string{"LEAKBOXAAAA0001", "LEAKBOXBBBB0002", "LEAKBOXCCCC0003", "LEAKBOXDDDD0004",
		"LEAKVERDICT0001", "LEAKPROJECTS0001", "LEAKSEALEDBYTES0001"}, ids...)
	for _, s := range needles {
		env.AddSecret(s)
	}
	sealed := bytes.Repeat([]byte("LEAKSEALEDBYTES0001"), 20)

	arcv, arc := tkReceiver(t, env, "alice")
	asnd, asc := tkSender(t, env, "alice")
	tkReceiver(t, env, "bob")
	bsnd, _ := tkSender(t, env, "bob")
	vd, _ := ntDeviceRoles(t, env, "visitor", []string{wire.RoleTicketInbox})

	tkStored(t, tkPut(t, asnd, ids[0], tkBox("LEAKBOXAAAA0001"), sealed)) // ready, stored, the push
	tkStored(t, tkPut(t, asnd, ids[1], tkBox("LEAKBOXBBBB0002"), sealed))
	tkStored(t, tkPut(t, bsnd, ids[2], tkBox("LEAKBOXCCCC0003"), sealed))
	// a guest
	ntRefused(t, tkPut(t, vd, ids[3], tkBox("LEAKBOXDDDD0004"), sealed), wire.ReasonNotPermitted)
	// the boxes go out on the wire
	if q := tkList(t, arc, 0); len(q.Records) != 2 {
		t.Fatalf("the listing has %d records", len(q.Records))
	}
	if td, _, other := tkGet(t, arcv, ids[1]); td == nil {
		t.Fatalf("get: %s", ntDescribe(other))
	}
	tkOK(t, tkAck(t, arc, ids[0]))
	ntRefused(t, tkPut(t, asnd, ids[0], tkBox("LEAKBOXAAAA0001"), sealed), wire.ReasonDuplicate)
	tkOK(t, tkResult(t, arc, ids[1], tkBox("LEAKVERDICT0001")))
	tkStates(t, asc, ids[0], ids[1])
	tkOK(t, tkProjectsPut(t, arc, tkBox("LEAKPROJECTS0001")))
	tkProjects(t, asc)
	if err := env.Ops.RemoveAccount("bob"); err != nil { // the erasure
		t.Fatal(err)
	}
	tkStored(t, tkPut(t, asnd, ids[3], tkBox("LEAKBOXDDDD0004"), sealed))
	arc.Close() // the streams are closed before the clock jumps
	asc.Close()
	clock.Add(3 * time.Hour)
	env.Engine.Sweep(clock.Now()) // the expiry

	// the run was not vacuous: every path wrote its line
	for _, event := range []string{"ticket-put-ready", "ticket-stored", "ticket-put-refused", "ticket-arrived-pushed", "ticket-listed",
		"ticket-get", "ticket-acknowledged", "ticket-answered", "ticket-states", "ticket-projects-stored", "tickets-erased", "tickets-expired"} {
		if ntLogCount(env, event) == 0 {
			t.Fatalf("no %s line was logged", event)
		}
	}
	env.Log.AssertNone(t, needles...)
	for _, l := range env.Log.Lines() {
		if strings.Contains(l, `"ct"`) || strings.Contains(l, `"keys"`) {
			t.Fatal("a log line carries a member of a box")
		}
	}
	text := audit.String()
	if !strings.Contains(text, "OP=ticket.put") {
		t.Fatal("no ticket.put audit event was written")
	}
	for _, s := range needles {
		if strings.Contains(text, s) {
			t.Fatal("the audit log carries a packetId, a box member or a sealed byte")
		}
	}
	// the tag is what names a packet
	for i, id := range ids {
		tag := tkTagOf(id)
		found := false
		for _, l := range env.Log.Lines() {
			if strings.Contains(l, tag) {
				found = true
				break
			}
		}
		if !found {
			t.Fatalf("no log line names packet %d by its tag", i)
		}
	}
}
