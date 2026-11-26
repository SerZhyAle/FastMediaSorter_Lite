package main

import (
	"bytes"
	"encoding/hex"
	"encoding/json"
	"fmt"
	"strings"
	"sync"
	"testing"
	"time"

	"fms/exchange-server/internal/accounts"
	"fms/exchange-server/internal/wire"
)

// The ticket transcripts belong to DEVICE-EXCHANGE 1.21 (ticket FMSWIN-0389, items GI to GO and GQ to GS): a separate file
// that generate never writes, so frames-v2.json keeps its bytes. They are handed to other implementations as vectors, so
// their bytes must be a function of the code alone, and the file must name every case the contract's conformance list asks
// of the first server. These tests read what generateTicketTranscript renders; they start no server of their own.

var (
	ticketGenOnce  sync.Once
	ticketGenBytes []byte
	ticketGenErr   error
)

// ticketTranscriptBytes runs the generator once for the whole test binary; the determinism test runs it a second time.
func ticketTranscriptBytes(t *testing.T) []byte {
	t.Helper()
	ticketGenOnce.Do(func() { ticketGenBytes, ticketGenErr = generateTicketTranscript() })
	if ticketGenErr != nil {
		t.Fatalf("the ticket generator failed: %v", ticketGenErr)
	}
	return ticketGenBytes
}

// The ticket transcript is handed to other implementations as vectors: its bytes are a function of the code alone (no map
// order, clock, random number or machine speed reaches the file).
func TestTicketTranscriptIsDeterministic(t *testing.T) {
	first := ticketTranscriptBytes(t)
	second, err := generateTicketTranscript()
	if err != nil {
		t.Fatal(err)
	}
	if len(first) == 0 {
		t.Fatal("the ticket transcript is empty")
	}
	if !bytes.Equal(first, second) {
		t.Error("the ticket transcript differs between two runs: a generated vector must be a function of the code alone")
	}
}

// --- reading the file ---

type ticketDocStep struct {
	Stream    string `json:"stream"`
	Direction string `json:"direction"`
	JSON      string `json:"json"`
	Hex       string `json:"hex"`
	Note      string `json:"note"`
	Closed    bool   `json:"closed"`
}

type ticketDocTranscript struct {
	Name  string          `json:"name"`
	Steps []ticketDocStep `json:"steps"`
}

type ticketDocFile struct {
	Contract        string                `json:"contract"`
	ContractVersion string                `json:"contractVersion"`
	Fixture         ticketFixtureView     `json:"fixture"`
	Transcripts     []ticketDocTranscript `json:"transcripts"`
	Sealed          sealedFile            `json:"sealed"`
	Negatives       []ticketNegative      `json:"negatives"`
}

func loadTicketDoc(t *testing.T) ticketDocFile {
	t.Helper()
	var doc ticketDocFile
	if err := json.Unmarshal(ticketTranscriptBytes(t), &doc); err != nil {
		t.Fatal(err)
	}
	return doc
}

// ticketEvent is one step as a test reads it: a frame decoded through the codec, a raw byte run, a close, or a note that
// stands for something the script did between two frames.
type ticketEvent struct {
	Index  int
	Stream string
	Dir    string
	Kind   string // the frame's type, or "raw", "closed", "note"
	Env    wire.Envelope
	Raw    []byte
	Step   ticketDocStep
}

// ticketEvents decodes every frame of a transcript through the codec and requires that its `hex` is the frame of its `json`
// and that the frame re-encodes to the same bytes, as the other transcript tests do.
func ticketEvents(t *testing.T, tr ticketDocTranscript) []ticketEvent {
	t.Helper()
	evs := make([]ticketEvent, 0, len(tr.Steps))
	for i, st := range tr.Steps {
		ev := ticketEvent{Index: i, Stream: st.Stream, Dir: st.Direction, Step: st}
		switch {
		case st.JSON != "":
			raw, err := hex.DecodeString(st.Hex)
			if err != nil || len(raw) < 4 || string(raw[4:]) != st.JSON {
				t.Fatalf("%s step %d: the hex is not the frame of the json", tr.Name, i)
			}
			e, err := wire.NewFrameReader(bytes.NewReader(raw), wire.MaxFrameAuth).Read()
			if err != nil {
				t.Fatalf("%s step %d: %v", tr.Name, i, err)
			}
			if again, err := wire.Frame(e); err != nil || !bytes.Equal(again, raw) {
				t.Errorf("%s step %d: re-encoding the decoded %s changes the bytes", tr.Name, i, e.TypeName())
			}
			ev.Kind, ev.Env = e.TypeName(), e
		case st.Closed:
			ev.Kind = "closed"
		case st.Hex != "":
			raw, err := hex.DecodeString(st.Hex)
			if err != nil {
				t.Fatalf("%s step %d: %v", tr.Name, i, err)
			}
			ev.Kind, ev.Raw = "raw", raw
		default:
			ev.Kind = "note"
		}
		evs = append(evs, ev)
	}
	return evs
}

// ticketKinds is the kinds of one stream's steps, in order, joined by a space.
func ticketKinds(evs []ticketEvent, stream string) string {
	var k []string
	for _, e := range evs {
		if e.Stream == stream {
			k = append(k, e.Kind)
		}
	}
	return strings.Join(k, " ")
}

// ticketControlKinds is ticketKinds of a control stream without its opening (enroll, enrolled and the two keepalives).
func ticketControlKinds(evs []ticketEvent, stream string) string {
	return strings.TrimPrefix(ticketKinds(evs, stream), "enroll enrolled keepalive keepalive ")
}

// ticketFramesOf is the frames of a stream that are a T, in order.
func ticketFramesOf[T any](evs []ticketEvent, stream string) []T {
	var out []T
	for _, e := range evs {
		if e.Stream != stream || e.Env == nil {
			continue
		}
		if v, ok := e.Env.(T); ok {
			out = append(out, v)
		}
	}
	return out
}

// ticketStepsOf is the events of a stream of one kind, in order.
func ticketStepsOf(evs []ticketEvent, stream, kind string) []ticketEvent {
	var out []ticketEvent
	for _, e := range evs {
		if e.Stream == stream && e.Kind == kind {
			out = append(out, e)
		}
	}
	return out
}

// ticketFirst is the first frame of a stream that is a T.
func ticketFirst[T any](t *testing.T, evs []ticketEvent, stream string) T {
	t.Helper()
	all := ticketFramesOf[T](evs, stream)
	if len(all) == 0 {
		var zero T
		t.Fatalf("no %T on the stream %s", zero, stream)
	}
	return all[0]
}

// ticketRawRun is the one raw byte run of a stream.
func ticketRawRun(t *testing.T, evs []ticketEvent, stream string) ticketEvent {
	t.Helper()
	runs := ticketStepsOf(evs, stream, "raw")
	if len(runs) != 1 {
		t.Fatalf("the stream %s has %d raw byte runs, want 1", stream, len(runs))
	}
	return runs[0]
}

// ticketRefusal is the reason of the one refusal of a stream and the step it stands at.
func ticketRefusal(t *testing.T, evs []ticketEvent, stream string) (reason string, step int) {
	t.Helper()
	for _, e := range evs {
		if r, ok := e.Env.(*wire.Refused); ok && e.Stream == stream {
			return r.Reason, e.Index
		}
	}
	t.Fatalf("no refusal on the stream %s", stream)
	return "", 0
}

// ticketArrivedCounts is the `count` of every ticket-arrived a stream received, in order.
func ticketArrivedCounts(evs []ticketEvent, stream string) []int {
	var out []int
	for _, a := range ticketFramesOf[*wire.TicketArrived](evs, stream) {
		out = append(out, a.Count)
	}
	return out
}

// ticketStages is "packetId:stage" of every record of a ticket-states, in order.
func ticketStages(st *wire.TicketStates) []string {
	out := []string{}
	for _, r := range st.Records {
		out = append(out, r.PacketID+":"+r.Stage)
	}
	return out
}

// ticketQueueIDs is the packetId of every record of a ticket-queue, in order.
func ticketQueueIDs(q *wire.TicketQueue) []string {
	out := []string{}
	for _, r := range q.Records {
		out = append(out, r.PacketID)
	}
	return out
}

func requireSame(t *testing.T, what string, got, want any) {
	t.Helper()
	if fmt.Sprint(got) != fmt.Sprint(want) {
		t.Errorf("%s:\n got  %v\n want %v", what, got, want)
	}
}

// --- the cases ---

// TestTicketTranscriptNamesEveryCase holds the conformance list of items GO and GQ to GS against the file: the five
// transcripts, every frame of the channel read back through the codec, each refusal in the order of item GK's checks, and
// the boxes and bytes of the packets opened with the keys of e2e-v1.json.
func TestTicketTranscriptNamesEveryCase(t *testing.T) {
	doc := loadTicketDoc(t)
	if doc.Contract != contractID || doc.ContractVersion != ticketsContractVersion {
		t.Fatalf("the file names %s %s", doc.Contract, doc.ContractVersion)
	}
	names := []string{"tickets", "tickets-paging", "tickets-limits", "tickets-capacity", "tickets-expiry"}
	if len(doc.Transcripts) != len(names) {
		t.Fatalf("%d transcripts, want %d", len(doc.Transcripts), len(names))
	}
	ev := map[string][]ticketEvent{}
	for i, name := range names {
		if doc.Transcripts[i].Name != name || len(doc.Transcripts[i].Steps) == 0 {
			t.Fatalf("transcript %d is %q with %d steps, want %q", i, doc.Transcripts[i].Name, len(doc.Transcripts[i].Steps), name)
		}
		ev[name] = ticketEvents(t, doc.Transcripts[i])
	}
	tk, paging, limits, capacity, expiry := ev["tickets"], ev["tickets-paging"], ev["tickets-limits"], ev["tickets-capacity"], ev["tickets-expiry"]
	cases := map[string]sealedCase{}
	for _, c := range doc.Sealed.Cases {
		cases[c.Name] = c
	}
	const storedKinds = "hello welcome ticket-put ticket-ready raw ticket-stored closed"
	const refusedKinds = "hello welcome ticket-put refused closed"
	storedAt := wire.FormatTime(instant)

	t.Run("a put and its stored", func(t *testing.T) {
		requireSame(t, "the steps of put-first", ticketKinds(tk, "put-first"), storedKinds)
		put := ticketFirst[*wire.TicketPut](t, tk, "put-first")
		run := ticketRawRun(t, tk, "put-first")
		stored := ticketFirst[*wire.TicketStored](t, tk, "put-first")
		if put.PacketID != ticketFixtureID || put.Size != int64(len(run.Raw)) || run.Dir != c2s {
			t.Errorf("the put of %s declares %d bytes and the sender writes %d (%s)", put.PacketID, put.Size, len(run.Raw), run.Dir)
		}
		if stored.PacketID != ticketFixtureID || stored.StoredAt != storedAt {
			t.Errorf("ticket-stored: %+v", stored)
		}
	})

	t.Run("a short stream", func(t *testing.T) {
		requireSame(t, "the steps of put-short", ticketKinds(tk, "put-short"), "hello welcome ticket-put ticket-ready raw refused closed")
		put := ticketFirst[*wire.TicketPut](t, tk, "put-short")
		run := ticketRawRun(t, tk, "put-short")
		if int64(len(run.Raw)) >= put.Size || len(run.Raw) == 0 {
			t.Errorf("the short stream carries %d of %d declared bytes", len(run.Raw), put.Size)
		}
		if reason, _ := ticketRefusal(t, tk, "put-short"); reason != string(wire.ReasonUnavailable) {
			t.Errorf("a short stream is answered %s, want unavailable", reason)
		}
	})

	t.Run("the refusals in the order of item GK", func(t *testing.T) {
		type refusal struct {
			stream string
			reason wire.Reason
		}
		check := func(evs []ticketEvent, want []refusal) {
			last := -1
			for _, w := range want {
				requireSame(t, "the steps of "+w.stream, ticketKinds(evs, w.stream), refusedKinds)
				reason, step := ticketRefusal(t, evs, w.stream)
				if reason != string(w.reason) {
					t.Errorf("%s is refused %s, want %s", w.stream, reason, w.reason)
				}
				if step <= last {
					t.Errorf("%s stands at step %d, not after the refusal before it (step %d)", w.stream, step, last)
				}
				last = step
			}
		}
		check(tk, []refusal{{"guest-put", wire.ReasonNotPermitted}, {"put-too-large", wire.ReasonLimitReached},
			{"put-no-receiver", wire.ReasonNoReceiver}, {"put-duplicate", wire.ReasonDuplicate}})
		check(limits, []refusal{{"put-over-size", wire.ReasonLimitReached}, {"put-over-capacity", wire.ReasonCapacity},
			{"put-over-count", wire.ReasonLimitReached}})
		// The guest is the first check, although its declared size is above every limit; the limit comes before the missing
		// receiver, and the missing receiver is met while no device has declared the role yet.
		if g := ticketFirst[*wire.TicketPut](t, tk, "guest-put"); g.Size <= accounts.DefaultTicketBytes {
			t.Errorf("the guest's put declares %d bytes: it must be above every limit to show that the guest is checked first", g.Size)
		}
		if p := ticketFirst[*wire.TicketPut](t, tk, "put-no-receiver"); p.Size > accounts.DefaultTicketBytes {
			t.Errorf("the put without a receiver declares %d bytes: it must be within the limits", p.Size)
		}
		_, noReceiverStep := ticketRefusal(t, tk, "put-no-receiver")
		if enrolls := ticketStepsOf(tk, "pc-control", "enroll"); len(enrolls) != 1 || enrolls[0].Index < noReceiverStep {
			t.Errorf("the receiver enrolls before the put that finds none")
		}
		reasons := map[string]bool{}
		for _, evs := range [][]ticketEvent{tk, limits} {
			for _, e := range evs {
				if r, ok := e.Env.(*wire.Refused); ok {
					reasons[r.Reason] = true
				}
			}
		}
		for _, r := range []wire.Reason{wire.ReasonNotPermitted, wire.ReasonLimitReached, wire.ReasonCapacity, wire.ReasonNoReceiver,
			wire.ReasonDuplicate, wire.ReasonUnavailable, wire.ReasonNotFound} {
			if !reasons[string(r)] {
				t.Errorf("the reason %q is not produced by the ticket transcripts", r)
			}
		}
	})

	t.Run("a retry replaces the first attempt", func(t *testing.T) {
		requireSame(t, "the steps of put-retry", ticketKinds(tk, "put-retry"), storedKinds)
		first, retry := ticketRawRun(t, tk, "put-first"), ticketRawRun(t, tk, "put-retry")
		if len(first.Raw) != len(retry.Raw) || bytes.Equal(first.Raw, retry.Raw) {
			t.Errorf("the retry must be another sealing of the same packet: %d and %d bytes, equal %v", len(first.Raw), len(retry.Raw),
				bytes.Equal(first.Raw, retry.Raw))
		}
		if id := ticketFirst[*wire.TicketPut](t, tk, "put-retry").PacketID; id != ticketFixtureID {
			t.Errorf("the retry puts %s", id)
		}
		if s := ticketFirst[*wire.TicketStored](t, tk, "put-retry"); s.PacketID != ticketFixtureID || s.StoredAt != storedAt {
			t.Errorf("the retry is answered %+v", s)
		}
		// the hint after the retry counts one packet, not two
		requireSame(t, "ticket-arrived of tickets", ticketArrivedCounts(tk, "pc-control"), []int{1, 1, 2, 3})
	})

	t.Run("the arrived count of every transcript", func(t *testing.T) {
		requireSame(t, "tickets-paging", ticketArrivedCounts(paging, "pc-control"), []int{1, 2, 3})
		requireSame(t, "tickets-limits", ticketArrivedCounts(limits, "pc-control"), []int{1, 2, 3, 3})
		requireSame(t, "tickets-capacity", ticketArrivedCounts(capacity, "pc-control"), []int{1, 2})
		requireSame(t, "tickets-expiry", ticketArrivedCounts(expiry, "pc-control"), []int{1, 2, 1})
	})

	t.Run("a listing, and a listing with more", func(t *testing.T) {
		// tickets: three, then from 1, then the one packet that waits once the others are acknowledged
		lists := ticketFramesOf[*wire.TicketList](tk, "pc-control")
		queues := ticketFramesOf[*wire.TicketQueue](tk, "pc-control")
		if len(lists) != 3 || len(queues) != 3 {
			t.Fatalf("%d ticket-list and %d ticket-queue in tickets, want 3 and 3", len(lists), len(queues))
		}
		since := []int64{*lists[0].Since, *lists[1].Since, *lists[2].Since}
		requireSame(t, "since in tickets", since, []int64{0, 1, 0})
		requireSame(t, "the first listing", ticketQueueIDs(queues[0]), []string{ticketFixtureID, ticketExpiredID, ticketStoredID})
		requireSame(t, "the listing from 1", ticketQueueIDs(queues[1]), []string{ticketExpiredID, ticketStoredID})
		requireSame(t, "the listing after the acknowledgements", ticketQueueIDs(queues[2]), []string{ticketStoredID})
		for i, q := range queues {
			if q.More {
				t.Errorf("listing %d of tickets says more", i)
			}
		}
		// tickets-paging: a frame that cannot hold the three records of 88000 bytes
		lists = ticketFramesOf[*wire.TicketList](paging, "pc-control")
		queues = ticketFramesOf[*wire.TicketQueue](paging, "pc-control")
		if len(lists) != 2 || len(queues) != 2 {
			t.Fatalf("%d ticket-list and %d ticket-queue in tickets-paging, want 2 and 2", len(lists), len(queues))
		}
		requireSame(t, "since in tickets-paging", []int64{*lists[0].Since, *lists[1].Since}, []int64{0, 2})
		requireSame(t, "the first page", ticketQueueIDs(queues[0]), []string{"page-1", "page-2"})
		requireSame(t, "the second page", ticketQueueIDs(queues[1]), []string{"page-3"})
		if !queues[0].More || queues[1].More {
			t.Errorf("more is %v and %v, want true and false", queues[0].More, queues[1].More)
		}
		for i, e := range ticketStepsOf(paging, "pc-control", "ticket-queue") {
			if len(e.Step.JSON) > wire.MaxFrameAuth {
				t.Errorf("page %d is %d bytes, above the frame limit", i, len(e.Step.JSON))
			}
		}
	})

	t.Run("a fetch", func(t *testing.T) {
		requireSame(t, "the steps of get-packet", ticketKinds(tk, "get-packet"), "hello welcome ticket-get ticket-data raw closed")
		data := ticketFirst[*wire.TicketData](t, tk, "get-packet")
		run := ticketRawRun(t, tk, "get-packet")
		c, ok := cases["tickets/packet"]
		if !ok || c.Ticket == nil {
			t.Fatal("the case tickets/packet is missing")
		}
		if data.PacketID != ticketFixtureID || data.Size != int64(len(run.Raw)) || run.Dir != s2c || !sameJSON(data.Box, c.Box) {
			t.Errorf("ticket-data: %s of %d bytes, %d raw bytes %s", data.PacketID, data.Size, len(run.Raw), run.Dir)
		}
		// the receiver gets the retry's bytes, not the first attempt's
		if !bytes.Equal(run.Raw, ticketRawRun(t, tk, "put-retry").Raw) || bytes.Equal(run.Raw, ticketRawRun(t, tk, "put-first").Raw) {
			t.Error("the fetched bytes are not the bytes of the retry")
		}
		if sumHex(run.Raw) != c.Ticket.SealedSHA256 || len(run.Raw) != c.Ticket.SealedSize {
			t.Errorf("the fetched bytes are %d bytes of %s, the case says %d of %s", len(run.Raw), sumHex(run.Raw), c.Ticket.SealedSize, c.Ticket.SealedSHA256)
		}
		requireSame(t, "the steps of get-absent", ticketKinds(tk, "get-absent"), "hello welcome ticket-get refused closed")
		if reason, _ := ticketRefusal(t, tk, "get-absent"); reason != string(wire.ReasonNotFound) {
			t.Errorf("a fetch of a packet the server does not hold is answered %s, want not-found", reason)
		}
	})

	t.Run("an acknowledgement and a verdict are answered ticket-ok", func(t *testing.T) {
		requireSame(t, "the receiver's control stream", ticketControlKinds(tk, "pc-control"),
			"ticket-arrived ticket-arrived ticket-arrived ticket-arrived ticket-list ticket-queue ticket-list ticket-queue "+
				"ticket-ack ticket-ok ticket-result ticket-ok ticket-ack ticket-ok ticket-result ticket-ok "+
				"ticket-list ticket-queue ticket-projects-put ticket-ok")
		acks := ticketFramesOf[*wire.TicketAck](tk, "pc-control")
		results := ticketFramesOf[*wire.TicketResult](tk, "pc-control")
		oks := ticketFramesOf[*wire.TicketOK](tk, "pc-control")
		if len(acks) != 2 || len(results) != 2 || len(oks) != 5 {
			t.Fatalf("%d acks, %d results, %d ticket-ok", len(acks), len(results), len(oks))
		}
		requireSame(t, "the acknowledged packets", []string{acks[0].PacketID, acks[1].PacketID}, []string{ticketFixtureID, ticketExpiredID})
		requireSame(t, "the answered packets", []string{results[0].PacketID, results[1].PacketID}, []string{ticketFixtureID, ticketExpiredID})
		requireSame(t, "the packetId of each ticket-ok", []string{oks[0].PacketID, oks[1].PacketID, oks[2].PacketID, oks[3].PacketID, oks[4].PacketID},
			[]string{ticketFixtureID, ticketFixtureID, ticketExpiredID, ticketExpiredID, ""})
		for i, ok := range oks {
			if ok.StoredAt != storedAt {
				t.Errorf("ticket-ok %d carries %s", i, ok.StoredAt)
			}
		}
		if !sameJSON(results[0].Box, cases["tickets/verdict"].Box) || !sameJSON(results[1].Box, cases["tickets/verdict-expired"].Box) {
			t.Error("a ticket-result does not carry the box of its case")
		}
	})

	t.Run("the states in the order of the request", func(t *testing.T) {
		requireSame(t, "the sender's control stream", ticketControlKinds(tk, "phone-control"),
			"ticket-state ticket-states ticket-state ticket-states ticket-state ticket-states ticket-projects-get refused ticket-projects-get ticket-projects")
		reqs := ticketFramesOf[*wire.TicketState](tk, "phone-control")
		sts := ticketFramesOf[*wire.TicketStates](tk, "phone-control")
		if len(reqs) != 3 || len(sts) != 3 {
			t.Fatalf("%d ticket-state and %d ticket-states, want 3 and 3", len(reqs), len(sts))
		}
		// stored, answered, absent, answered, and the answered one again: the absent id has no record and the repeated one is answered once
		requireSame(t, "the third request", reqs[2].PacketIDs, []string{ticketStoredID, ticketFixtureID, ticketAbsentID, ticketExpiredID, ticketFixtureID})
		requireSame(t, "the stage after the first acknowledgement", ticketStages(sts[0]), []string{ticketFixtureID + ":received"})
		requireSame(t, "the stage of the expired packet after its acknowledgement", ticketStages(sts[1]), []string{ticketExpiredID + ":received"})
		requireSame(t, "the states", ticketStages(sts[2]),
			[]string{ticketStoredID + ":stored", ticketFixtureID + ":answered", ticketExpiredID + ":answered"})
		for i, r := range sts[2].Records {
			wantBox := r.Stage == wire.TicketStageAnswered
			if (len(r.Box) != 0) != wantBox {
				t.Errorf("record %d (%s) has a box: %v, want %v", i, r.PacketID, len(r.Box) != 0, wantBox)
			}
		}
		if !sameJSON(sts[2].Records[1].Box, cases["tickets/verdict"].Box) || !sameJSON(sts[2].Records[2].Box, cases["tickets/verdict-expired"].Box) {
			t.Error("an answered record does not carry the verdict box of its case")
		}
	})

	t.Run("a ticket-state refused capacity and its retry with fewer ids", func(t *testing.T) {
		requireSame(t, "the sender's control stream", ticketControlKinds(capacity, "phone-control"),
			"ticket-state ticket-states ticket-state refused ticket-state ticket-states ticket-state ticket-states")
		reqs := ticketFramesOf[*wire.TicketState](capacity, "phone-control")
		sts := ticketFramesOf[*wire.TicketStates](capacity, "phone-control")
		if len(reqs) != 4 || len(sts) != 3 {
			t.Fatalf("%d ticket-state and %d ticket-states, want 4 and 3", len(reqs), len(sts))
		}
		requireSame(t, "the requests", [][]string{reqs[0].PacketIDs, reqs[1].PacketIDs, reqs[2].PacketIDs, reqs[3].PacketIDs},
			[][]string{{"cap-a"}, {"cap-a", "cap-b"}, {"cap-a"}, {"cap-b"}})
		if reason, _ := ticketRefusal(t, capacity, "phone-control"); reason != string(wire.ReasonCapacity) {
			t.Errorf("the answer that cannot be sent is refused %s, want capacity", reason)
		}
		requireSame(t, "the stage after the refused verdict", ticketStages(sts[0]), []string{"cap-a:received"})
		requireSame(t, "the first half", ticketStages(sts[1]), []string{"cap-a:answered"})
		requireSame(t, "the second half", ticketStages(sts[2]), []string{"cap-b:answered"})
		if len(sts[1].Records[0].Box)+len(sts[2].Records[0].Box) <= wire.MaxFrameAuth {
			t.Error("the two verdicts fit one frame: the capacity refusal shows nothing")
		}
	})

	t.Run("a ticket-result refused capacity with nothing stored", func(t *testing.T) {
		requireSame(t, "the receiver's control stream", ticketControlKinds(capacity, "pc-control"),
			"ticket-arrived ticket-arrived ticket-ack ticket-ok ticket-ack ticket-ok ticket-result refused ticket-result ticket-ok ticket-result ticket-ok")
		results := ticketStepsOf(capacity, "pc-control", "ticket-result")
		if len(results) != 3 {
			t.Fatalf("%d ticket-result frames, want 3", len(results))
		}
		// the frame itself is accepted, 8 bytes under the limit; the ticket-states frame that would carry it is not
		if n := len(results[0].Step.JSON); n != wire.MaxFrameAuth-8 {
			t.Errorf("the oversized ticket-result is %d bytes, want %d", n, wire.MaxFrameAuth-8)
		}
		if reason, _ := ticketRefusal(t, capacity, "pc-control"); reason != string(wire.ReasonCapacity) {
			t.Errorf("the verdict is refused %s, want capacity", reason)
		}
		// nothing was stored: the stage is still `received` (checked above, in the first answer of the sender's control stream)
		sts := ticketFramesOf[*wire.TicketStates](capacity, "phone-control")
		requireSame(t, "the stage after the refused verdict", ticketStages(sts[0]), []string{"cap-a:received"})
	})

	t.Run("the projects, put and got", func(t *testing.T) {
		puts := ticketFramesOf[*wire.TicketProjectsPut](tk, "pc-control")
		gets := ticketFramesOf[*wire.TicketProjectsGet](tk, "phone-control")
		got := ticketFramesOf[*wire.TicketProjects](tk, "phone-control")
		if len(puts) != 1 || len(gets) != 2 || len(got) != 1 {
			t.Fatalf("%d puts, %d gets, %d answers", len(puts), len(gets), len(got))
		}
		// the first get finds none: refused not-found; the second finds the box that was put
		if reason, _ := ticketRefusal(t, tk, "phone-control"); reason != string(wire.ReasonNotFound) {
			t.Errorf("a get with no box is answered %s, want not-found", reason)
		}
		c, ok := cases["tickets/projects"]
		if !ok {
			t.Fatal("the case tickets/projects is missing")
		}
		if !sameJSON(puts[0].Box, c.Box) || !sameJSON(got[0].Box, c.Box) {
			t.Error("the projects box was changed on its way through the server")
		}
		oks := ticketFramesOf[*wire.TicketOK](tk, "pc-control")
		if last := oks[len(oks)-1]; last.PacketID != "" || last.StoredAt != storedAt {
			t.Errorf("ticket-ok of ticket-projects-put: %+v", last)
		}
		if c.Context != "ticket-projects" || len(c.To) != 2 || c.From.Device != "tablet" || c.To[0].Device != "phone" || c.To[1].Device != "tablet" {
			t.Errorf("the projects box is %q from %s to %v: it is sealed by the receiver to every device of the entry", c.Context, c.From.Device, c.To)
		}
	})

	t.Run("the retention", func(t *testing.T) {
		notes := ticketStepsOf(expiry, "", "note")
		if len(notes) != 2 || !strings.Contains(notes[0].Step.Note, "604799") || !strings.Contains(notes[1].Step.Note, "604800") {
			t.Fatalf("the clock moves are not named: %d note steps", len(notes))
		}
		requireSame(t, "the sender's control stream", ticketControlKinds(expiry, "phone-control"), "ticket-state ticket-states ticket-state ticket-states")
		requireSame(t, "the receiver's control stream", ticketControlKinds(expiry, "pc-control"),
			"ticket-arrived ticket-arrived ticket-ack ticket-ok ticket-result ticket-ok ticket-list ticket-queue ticket-arrived")
		states := ticketStepsOf(expiry, "phone-control", "ticket-states")
		before, after := states[0].Env.(*wire.TicketStates), states[1].Env.(*wire.TicketStates)
		requireSame(t, "the states one second before the retention", ticketStages(before),
			[]string{"expiry-stored:stored", "expiry-answered:answered"})
		if len(after.Records) != 0 || !strings.Contains(states[1].Step.JSON, `"records":[]`) {
			t.Errorf("the states at the retention: %s", states[1].Step.JSON)
		}
		if !(notes[0].Index < states[0].Index && states[0].Index < notes[1].Index && notes[1].Index < states[1].Index) {
			t.Error("the notes of the clock do not stand between the answers they explain")
		}
		queue := ticketFirst[*wire.TicketQueue](t, expiry, "pc-control")
		if len(queue.Records) != 0 || queue.More {
			t.Errorf("the listing at the retention: %d records, more %v", len(queue.Records), queue.More)
		}
		requireSame(t, "the steps of get-late", ticketKinds(expiry, "get-late"), "hello welcome ticket-get refused closed")
		if reason, _ := ticketRefusal(t, expiry, "get-late"); reason != string(wire.ReasonNotFound) {
			t.Errorf("a fetch after the retention is answered %s, want not-found", reason)
		}
		// the record of the answered packet is gone with it, so the same packetId is not a duplicate any more
		requireSame(t, "the steps of put-late", ticketKinds(expiry, "put-late"), storedKinds)
		stored := ticketFirst[*wire.TicketStored](t, expiry, "put-late")
		if stored.PacketID != "expiry-answered" || stored.StoredAt != wire.FormatTime(instant.Add(ticketRetentionSeconds*time.Second)) {
			t.Errorf("the put after the retention: %+v", stored)
		}
	})

	t.Run("the fixture packet end to end", func(t *testing.T) {
		fx := doc.Fixture
		if fx.PacketID != ticketFixtureID || fx.Source != "vectors/ticket-packet-v1/"+ticketFixtureID+"/" {
			t.Fatalf("the fixture is %q from %q", fx.PacketID, fx.Source)
		}
		sums := map[string]string{}
		for _, s := range ticketFixtureSums {
			sums[s.Name] = s.SHA256
		}
		order := []string{"text.md", "voice-note.m4a", "screenshot-01.png", "app-log.txt", "manifest.json"}
		if len(fx.Files) != len(order) {
			t.Fatalf("the fixture lists %d files, want %d", len(fx.Files), len(order))
		}
		for i, f := range fx.Files {
			if f.Name != order[i] || f.SHA256 != sums[f.Name] {
				t.Errorf("fixture file %d is %s %s, want %s %s", i, f.Name, f.SHA256, order[i], sums[order[i]])
			}
		}
		c, ok := cases["tickets/packet"]
		if !ok || c.Ticket == nil {
			t.Fatal("the case tickets/packet is missing")
		}
		if c.Context != "ticket:"+ticketFixtureID || c.Ticket.Info != "fmsx-e2e-v1 ticket" || c.Ticket.Info != ticketInfo || c.Ticket.Fixture != ticketFixtureID {
			t.Errorf("the packet's box is %q, sealed under %q, fixture %q", c.Context, c.Ticket.Info, c.Ticket.Fixture)
		}
		if c.From.Device != "phone" || len(c.To) != 1 || c.To[0].Device != "tablet" {
			t.Fatalf("the packet is from %s to %v: the sender seals it for the receiver", c.From.Device, c.To)
		}
		// the clear payload of the box, item GJ
		var p ticketBoxPayload
		if err := json.Unmarshal(c.Payload, &p); err != nil {
			t.Fatal(err)
		}
		manifest := fx.Files[len(fx.Files)-1]
		if p.FormatVersion != 1 || p.PacketID != ticketFixtureID || p.CreatedAtEpochMs != 1794389400000 || p.TTLSeconds != 604800 ||
			len(p.Files) != 4 || p.ManifestSize != manifest.Size || p.ManifestSHA256 != manifest.SHA256 {
			t.Errorf("the box payload: %+v", p)
		}
		// the receiver opens the box, then every segment of the bytes it fetched
		to := c.To[0]
		_, ck, err := openBox(c.Box, to.DeviceID, e2eDevices[to.Device].private(), e2eDevices[c.From.Device].KEM, c.Context)
		if err != nil {
			t.Fatalf("the receiver cannot open the packet's box: %v", err)
		}
		sealed := ticketRawRun(t, tk, "get-packet").Raw
		clear, err := openSegments(ck, ticketInfo, sealed)
		if err != nil {
			t.Fatalf("the receiver cannot open the fetched bytes: %v", err)
		}
		if _, err := openSegments(ck, clipInfo, sealed); err == nil {
			t.Error("the bytes of a ticket open under the info of a clipboard value")
		}
		segments := (len(clear) + clipSegment - 1) / clipSegment
		if len(clear) != c.Ticket.ClearSize || sumHex(clear) != c.Ticket.ClearSHA256 || segments != c.Ticket.Segments ||
			len(sealed) != c.Ticket.SealedSize || len(sealed) != len(clear)+16*segments {
			t.Errorf("the clear bytes are %d (%d segments) and the sealed bytes %d; the case says %d, %d, %d", len(clear), segments, len(sealed),
				c.Ticket.ClearSize, c.Ticket.Segments, c.Ticket.SealedSize)
		}
		off := 0
		for _, f := range fx.Files {
			if off+f.Size > len(clear) || sumHex(clear[off:off+f.Size]) != sums[f.Name] {
				t.Errorf("the clear bytes of %s are not the catalog's file", f.Name)
				break
			}
			off += f.Size
		}
		if off != len(clear) {
			t.Errorf("the files account for %d of the %d clear bytes", off, len(clear))
		}
	})

	t.Run("the verdict PacketExpired", func(t *testing.T) {
		c, ok := cases["tickets/verdict-expired"]
		if !ok {
			t.Fatal("the case tickets/verdict-expired is missing")
		}
		if c.Context != "ticket-result:"+ticketExpiredID || c.From.Device != "tablet" || len(c.To) != 1 || c.To[0].Device != "phone" {
			t.Errorf("the verdict is %q from %s to %v: it is sealed by the receiver to the sender device alone", c.Context, c.From.Device, c.To)
		}
		if !sameValue(t, c.Payload, []byte(ticketExpiredVerdict)) {
			t.Errorf("the verdict is not the contract's example: %s", c.Payload)
		}
		var v struct {
			Error string `json:"error"`
		}
		if err := json.Unmarshal(c.Payload, &v); err != nil || v.Error != "PacketExpired" {
			t.Errorf("the verdict names %q (%v)", v.Error, err)
		}
		// the acknowledgement comes first, then the verdict, then a put of the same packetId is a duplicate
		var ackAt, resultAt int
		for _, e := range tk {
			switch m := e.Env.(type) {
			case *wire.TicketAck:
				if m.PacketID == ticketExpiredID {
					ackAt = e.Index
				}
			case *wire.TicketResult:
				if m.PacketID == ticketExpiredID {
					resultAt = e.Index
				}
			}
		}
		_, duplicateAt := ticketRefusal(t, tk, "put-duplicate")
		if !(0 < ackAt && ackAt < resultAt && resultAt < duplicateAt) {
			t.Errorf("acknowledgement %d, verdict %d, duplicate %d: the order must be acknowledgement, verdict, duplicate", ackAt, resultAt, duplicateAt)
		}
		if put := ticketFirst[*wire.TicketPut](t, tk, "put-duplicate"); put.PacketID != ticketExpiredID {
			t.Errorf("the duplicate is a put of %s", put.PacketID)
		}
		// no byte of the expired packet was fetched: the only fetch of the transcript is the fixture's
		if gets := ticketStepsOf(tk, "get-packet", "ticket-get"); len(gets) != 1 || gets[0].Env.(*wire.TicketGet).PacketID != ticketFixtureID {
			t.Error("a fetch of the expired packet stands in the transcript")
		}
	})

	t.Run("every box opens under its context", func(t *testing.T) {
		want := []string{"tickets/packet-first-attempt", "tickets/packet", "tickets/packet-expired", "tickets/packet-stored",
			"tickets/verdict", "tickets/verdict-expired", "tickets/projects"}
		if len(doc.Sealed.Cases) != len(want) {
			t.Fatalf("%d boxes, want %d", len(doc.Sealed.Cases), len(want))
		}
		for i, c := range doc.Sealed.Cases {
			if c.Name != want[i] || c.Transcript != "tickets" {
				t.Errorf("box %d is %s of %s, want %s of tickets", i, c.Name, c.Transcript, want[i])
			}
			switch {
			case strings.HasPrefix(c.Name, "tickets/packet"):
				if !strings.HasPrefix(c.Context, "ticket:") || c.Ticket == nil || len(c.To) != 1 {
					t.Errorf("%s: context %q, ticket member %v, %d recipients", c.Name, c.Context, c.Ticket != nil, len(c.To))
				}
			case c.Name == "tickets/projects":
				if c.Ticket != nil || c.Context != "ticket-projects" {
					t.Errorf("%s: context %q", c.Name, c.Context)
				}
			default:
				if c.Ticket != nil || !strings.HasPrefix(c.Context, "ticket-result:") || len(c.To) != 1 {
					t.Errorf("%s: context %q, %d recipients", c.Name, c.Context, len(c.To))
				}
			}
			if c.Ticket != nil && (c.Ticket.Info != ticketInfo || c.Ticket.SealedSize != c.Ticket.ClearSize+16*c.Ticket.Segments) {
				t.Errorf("%s: sealed under %q, %d sealed bytes for %d clear bytes in %d segments", c.Name, c.Ticket.Info, c.Ticket.SealedSize, c.Ticket.ClearSize, c.Ticket.Segments)
			}
			if c.Ticket != nil {
				// the sealed bytes of every packet are a raw run the sender wrote in the transcript
				found := false
				for _, e := range tk {
					if e.Kind == "raw" && e.Dir == c2s && len(e.Raw) == c.Ticket.SealedSize && sumHex(e.Raw) == c.Ticket.SealedSHA256 {
						found = true
					}
				}
				if !found {
					t.Errorf("%s: no raw run of the transcript has its sealed bytes", c.Name)
				}
			}
			for _, to := range c.To {
				payload, _, err := openBox(c.Box, to.DeviceID, e2eDevices[to.Device].private(), e2eDevices[c.From.Device].KEM, c.Context)
				if err != nil || !sameValue(t, payload, c.Payload) {
					t.Errorf("%s as %s: the box does not open to the payload of the file (%v)", c.Name, to.Device, err)
				}
			}
		}
	})

	t.Run("the negatives do not open", func(t *testing.T) {
		want := []string{"box-in-another-packet", "box-as-a-verdict", "verdict-in-another-packet", "projects-box-as-a-packet", "one-changed-byte"}
		if len(doc.Negatives) != len(want) {
			t.Fatalf("%d negatives, want %d", len(doc.Negatives), len(want))
		}
		sealed := ticketRawRun(t, tk, "get-packet").Raw
		for i, n := range doc.Negatives {
			c, ok := cases[n.Case]
			if n.Name != want[i] || !ok || n.Expect == "" {
				t.Errorf("negative %d is %q on %q (case present %v)", i, n.Name, n.Case, ok)
				continue
			}
			if n.FlipSealedByte != nil {
				if n.Case != "tickets/packet" || *n.FlipSealedByte < 0 || *n.FlipSealedByte >= len(sealed) {
					t.Errorf("%s: flips byte %d of %s", n.Name, *n.FlipSealedByte, n.Case)
					continue
				}
				_, ck, err := openBox(c.Box, c.To[0].DeviceID, e2eDevices[c.To[0].Device].private(), e2eDevices[c.From.Device].KEM, c.Context)
				if err != nil {
					t.Fatalf("%s: %v", n.Name, err)
				}
				changed := append([]byte(nil), sealed...)
				changed[*n.FlipSealedByte] ^= 1
				if _, err := openSegments(ck, ticketInfo, changed); err == nil {
					t.Errorf("%s: a changed byte of the sealed packet opened", n.Name)
				}
				continue
			}
			if n.Context == "" || n.Context == c.Context {
				t.Errorf("%s: the context %q is the case's own", n.Name, n.Context)
				continue
			}
			if _, _, err := openBox(c.Box, c.To[0].DeviceID, e2eDevices[c.To[0].Device].private(), e2eDevices[c.From.Device].KEM, n.Context); err == nil {
				t.Errorf("%s: the box of %s opened under %q", n.Name, n.Case, n.Context)
			}
		}
	})
}
