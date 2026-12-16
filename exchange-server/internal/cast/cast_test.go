package cast

import (
	"errors"
	"fmt"
	"testing"
	"time"
)

type clock struct{ t time.Time }

func (c *clock) Now() time.Time          { return c.t }
func (c *clock) Advance(d time.Duration) { c.t = c.t.Add(d) }

func newClock() *clock { return &clock{t: time.Date(2026, 10, 7, 12, 0, 0, 0, time.UTC)} }

func TestAnOfferIsAnsweredOnceAndOnlyBeforeItsTime(t *testing.T) {
	c := newClock()
	tb := New(c.Now, 60*time.Second, 16)
	if err := tb.Add("alice", "b1", "rcv", "cst"); err != nil {
		t.Fatal(err)
	}
	if got := tb.Answer("b1", "rcv"); len(got) != 1 || got[0].Caster != "cst" || got[0].Account != "alice" {
		t.Fatalf("%+v", got)
	}
	if got := tb.Answer("b1", "rcv"); len(got) != 0 {
		t.Fatal("an offer is answered once")
	}
	if tb.Len() != 0 {
		t.Fatal("the table is empty after the answer")
	}
	// a late answer is dropped, and Expire reports the timeout
	_ = tb.Add("alice", "b1", "rcv", "cst")
	c.Advance(61 * time.Second)
	if got := tb.Answer("b1", "rcv"); len(got) != 0 {
		t.Fatalf("a late answer must be dropped: %+v", got)
	}
	if dead := tb.Expire(); len(dead) != 1 || dead[0].Receiver != "rcv" {
		t.Fatalf("%+v", dead)
	}
	if tb.Len() != 0 {
		t.Fatal("empty after expiry")
	}
}

func TestTheTimeoutIsExactlyTheWorkingDefault(t *testing.T) {
	c := newClock()
	tb := New(c.Now, 0, 0)
	if tb.Timeout() != 60*time.Second {
		t.Fatalf("%v", tb.Timeout())
	}
	_ = tb.Add("a", "b", "r", "c")
	c.Advance(59 * time.Second)
	if len(tb.Expire()) != 0 {
		t.Fatal("not yet")
	}
	c.Advance(time.Second)
	if len(tb.Expire()) != 1 {
		t.Fatal("at 60 s")
	}
}

func TestAtMostSixteenPerAccountThenCapacityAndAnotherAccountIsUntouched(t *testing.T) {
	c := newClock()
	tb := New(c.Now, time.Minute, 0)
	for i := 0; i < 16; i++ {
		if err := tb.Add("alice", "b", string(rune('a'+i)), "c"); err != nil {
			t.Fatalf("%d: %v", i, err)
		}
	}
	if err := tb.Add("alice", "b", "zz", "c"); !errors.Is(err, ErrCapacity) {
		t.Fatalf("%v", err)
	}
	if err := tb.Add("bobby", "b2", "x", "y"); err != nil {
		t.Fatalf("another account is not charged: %v", err)
	}
	// the same key again replaces, it does not count twice, and it restarts the timeout
	c.Advance(30 * time.Second)
	if err := tb.Add("alice", "b", "a", "c"); err != nil {
		t.Fatalf("a repeated offer: %v", err)
	}
	c.Advance(40 * time.Second)
	// 15 untouched offers and bobby's expire at 60 s; the repeated one restarted at 30 s and lives until 90 s
	if dead := tb.Expire(); len(dead) != 16 {
		t.Fatalf("%d expired", len(dead))
	}
	if tb.Len() != 1 {
		t.Fatalf("the restarted offer remains: %d", tb.Len())
	}
	if err := tb.Add("alice", "b", "zz", "c"); err != nil {
		t.Fatalf("a freed slot is usable: %v", err)
	}
}

func TestEntriesDieWithEitherStreamAndWithTheBroadcast(t *testing.T) {
	c := newClock()
	tb := New(c.Now, time.Minute, 0)
	_ = tb.Add("alice", "b1", "r1", "c1")
	_ = tb.Add("alice", "b1", "r2", "c1")
	_ = tb.Add("alice", "b2", "r1", "c2")
	_ = tb.Add("alice", "b3", "r3", "c3")

	// the caster c1 goes: its offers are dropped, nobody is told
	if got := tb.DropDevice("c1"); len(got) != 0 {
		t.Fatalf("a dropped caster leaves nothing to report: %+v", got)
	}
	if tb.Len() != 2 {
		t.Fatalf("%d", tb.Len())
	}
	// the receiver r1 goes: the offer made to it is returned, so its caster can be told
	if got := tb.DropDevice("r1"); len(got) != 1 || got[0].Caster != "c2" {
		t.Fatalf("%+v", got)
	}
	// the broadcast ends
	tb.DropBroadcast("b3")
	if tb.Len() != 0 {
		t.Fatalf("%d left", tb.Len())
	}
}

func TestAnAnswerGoesToEveryCasterThatOfferedThatBroadcastToThatReceiver(t *testing.T) {
	c := newClock()
	tb := New(c.Now, time.Minute, 0)
	_ = tb.Add("alice", "b1", "r1", "c1")
	_ = tb.Add("alice", "b1", "r1", "c2")
	_ = tb.Add("alice", "b1", "r2", "c1")
	got := tb.Answer("b1", "r1")
	if len(got) != 2 || got[0].Caster != "c1" || got[1].Caster != "c2" {
		t.Fatalf("%+v", got)
	}
	if tb.Len() != 1 {
		t.Fatal("the offer to another receiver stays")
	}
}

func TestAcceptedOfferIsRetainedForReceiverStopAndFreesPendingSlot(t *testing.T) {
	c := newClock()
	tb := New(c.Now, time.Minute, 0)
	_ = tb.Add("alice", "b1", "r1", "phone")
	got := tb.AnswerResult("alice", "b1", "r1", true)
	if len(got) != 1 || got[0].Caster != "phone" {
		t.Fatalf("%+v", got)
	}
	if tb.Len() != 0 || tb.ActiveLen() != 1 {
		t.Fatalf("pending=%d active=%d", tb.Len(), tb.ActiveLen())
	}
	// wrong account sees nothing and cannot clear alice's entry
	if casters := tb.StopReceiver("bobby", "b1", "r1"); len(casters) != 0 {
		t.Fatalf("cross-account stop must return nothing: %+v", casters)
	}
	if tb.ActiveLen() != 1 {
		t.Fatalf("cross-account stop must not drop entry: active=%d", tb.ActiveLen())
	}
	// receiver stop returns active caster once and removes it
	casters := tb.StopReceiver("alice", "b1", "r1")
	if len(casters) != 1 || casters[0] != "phone" {
		t.Fatalf("%+v", casters)
	}
	if tb.ActiveLen() != 0 {
		t.Fatalf("active=%d", tb.ActiveLen())
	}
	if again := tb.StopReceiver("alice", "b1", "r1"); len(again) != 0 {
		t.Fatalf("second stop must return nothing: %+v", again)
	}
}

func TestDeclinedAnswerDoesNotActivateAndClearsOwnPriorActive(t *testing.T) {
	c := newClock()
	tb := New(c.Now, time.Minute, 0)
	_ = tb.Add("alice", "b1", "r1", "c1")
	_ = tb.Add("alice", "b1", "r1", "c2")
	_ = tb.AnswerResult("alice", "b1", "r1", true)
	if tb.ActiveLen() != 2 {
		t.Fatalf("active=%d", tb.ActiveLen())
	}
	// c2 re-offers and is declined: only c2's active entry is cleared; c1 stays active
	_ = tb.Add("alice", "b1", "r1", "c2")
	_ = tb.AnswerResult("alice", "b1", "r1", false)
	casters := tb.StopReceiver("alice", "b1", "r1")
	if len(casters) != 1 || casters[0] != "c1" {
		t.Fatalf("want [c1], got %+v", casters)
	}
	// a fresh declined offer leaves ActiveLen at 0
	_ = tb.Add("alice", "b2", "r2", "c3")
	_ = tb.AnswerResult("alice", "b2", "r2", false)
	if tb.ActiveLen() != 0 {
		t.Fatalf("declined offer must not activate: active=%d", tb.ActiveLen())
	}
}

func TestStopCasterAndLifecycleCleanupRemoveActiveCasts(t *testing.T) {
	c := newClock()
	tb := New(c.Now, time.Minute, 0)
	_ = tb.Add("alice", "b1", "r1", "c1")
	_ = tb.Add("alice", "b1", "r1", "c2")
	_ = tb.AnswerResult("alice", "b1", "r1", true)
	_ = tb.Add("alice", "b2", "r2", "c3")
	_ = tb.AnswerResult("alice", "b2", "r2", true)
	_ = tb.Add("alice", "b3", "r3", "c4")
	_ = tb.AnswerResult("alice", "b3", "r3", true)
	_ = tb.Add("alice", "b4", "r4", "c5")
	_ = tb.AnswerResult("alice", "b4", "r4", true)

	// cross-account StopCaster is ignored
	tb.StopCaster("bobby", "b1", "r1", "c1")
	// caster c1 stops: only c2 remains for (b1, r1)
	tb.StopCaster("alice", "b1", "r1", "c1")
	if got := tb.StopReceiver("alice", "b1", "r1"); len(got) != 1 || got[0] != "c2" {
		t.Fatalf("want [c2], got %+v", got)
	}
	// caster disconnect drops active cast
	tb.DropDevice("c3")
	if got := tb.StopReceiver("alice", "b2", "r2"); len(got) != 0 {
		t.Fatalf("dropped caster must be removed: %+v", got)
	}
	// receiver disconnect drops active cast
	tb.DropDevice("r3")
	if got := tb.StopReceiver("alice", "b3", "r3"); len(got) != 0 {
		t.Fatalf("dropped receiver must be removed: %+v", got)
	}
	// broadcast end drops active cast
	tb.DropBroadcast("b4")
	if tb.ActiveLen() != 0 {
		t.Fatalf("active=%d, want 0", tb.ActiveLen())
	}
}

func TestActiveCastsAreBoundedPerAccountByOldestEviction(t *testing.T) {
	c := newClock()
	tb := New(c.Now, time.Minute, 0)
	// seed bobby with one active cast that must not be evicted by alice
	_ = tb.Add("bobby", "bb", "br", "bc")
	_ = tb.AnswerResult("bobby", "bb", "br", true)
	c.Advance(time.Second)

	for i := 0; i < DefaultActivePerAccount+5; i++ {
		bid := fmt.Sprintf("b-%03d", i)
		if err := tb.Add("alice", bid, "r", "c"); err != nil {
			t.Fatalf("%d: %v", i, err)
		}
		_ = tb.AnswerResult("alice", bid, "r", true)
		c.Advance(time.Second)
	}
	// alice capped at DefaultActivePerAccount, bobby still has 1
	if tb.ActiveLen() != DefaultActivePerAccount+1 {
		t.Fatalf("active=%d, want %d", tb.ActiveLen(), DefaultActivePerAccount+1)
	}
	// oldest 5 of alice were evicted
	for i := 0; i < 5; i++ {
		bid := fmt.Sprintf("b-%03d", i)
		if got := tb.StopReceiver("alice", bid, "r"); len(got) != 0 {
			t.Fatalf("oldest entry %s should have been evicted: %+v", bid, got)
		}
	}
	// newest entry of alice and bobby's entry survived
	newest := fmt.Sprintf("b-%03d", DefaultActivePerAccount+4)
	if got := tb.StopReceiver("alice", newest, "r"); len(got) != 1 || got[0] != "c" {
		t.Fatalf("newest entry missing: %+v", got)
	}
	if got := tb.StopReceiver("bobby", "bb", "br"); len(got) != 1 || got[0] != "bc" {
		t.Fatalf("other account must be untouched: %+v", got)
	}
}
