package rendezvous

import (
	"math"
	"testing"
	"time"
)

// TestTheTicketPutWindowIsTheBasePlusTheSizeAtTheFloorRateUnderTheCap is audit finding S3 of ticket FMSWIN-0389: the
// whole time a put may take is TicketPutBase plus size over TicketPutRate, at most TicketPutMax, and no deadline at
// all when the cap is 0 or less. The defaults leave the default packet size (210 MiB) room under the cap.
func TestTheTicketPutWindowIsTheBasePlusTheSizeAtTheFloorRateUnderTheCap(t *testing.T) {
	p := DefaultParams()
	if p.TicketPutBase != 30*time.Second || p.TicketPutRate != 64<<10 || p.TicketPutMax != time.Hour {
		t.Fatalf("defaults: base %v, rate %d, cap %v", p.TicketPutBase, p.TicketPutRate, p.TicketPutMax)
	}
	cases := []struct {
		name string
		size int64
		want time.Duration
	}{
		{"one byte", 1, 30 * time.Second},
		{"64 KiB is one second more", 64 << 10, 31 * time.Second},
		{"64 MiB", 64 << 20, 30*time.Second + 1024*time.Second},
		{"the default ticketBytes fits under the cap", 220200960, 30*time.Second + 3360*time.Second},
		{"a size above the cap", 1 << 40, time.Hour},
		{"the largest size cannot overflow", math.MaxInt64, time.Hour},
	}
	for _, c := range cases {
		if got := p.ticketPutWindow(c.size); got != c.want {
			t.Errorf("%s: window %v, want %v", c.name, got, c.want)
		}
	}

	noRate := p
	noRate.TicketPutRate = 0
	if got := noRate.ticketPutWindow(1 << 30); got != 30*time.Second {
		t.Errorf("without a rate the window is the base: %v", got)
	}
	bigBase := p
	bigBase.TicketPutBase = 2 * time.Hour
	if got := bigBase.ticketPutWindow(1); got != time.Hour {
		t.Errorf("a base above the cap: %v", got)
	}
	for _, capDur := range []time.Duration{0, -time.Second} {
		off := p
		off.TicketPutMax = capDur
		if got := off.ticketPutWindow(1 << 30); got != 0 {
			t.Errorf("a cap of %v sets no deadline, got %v", capDur, got)
		}
	}
	if got := (Params{}).ticketPutWindow(10); got != 0 {
		t.Errorf("zero Params set no deadline, got %v", got)
	}
}
