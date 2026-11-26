package config

import (
	"os"
	"path/filepath"
	"strings"
	"testing"
)

// TestTicketLimitsDefaultsRoundTripAndRefusal is ticket FMSWIN-0389 (DEVICE-EXCHANGE 1.20 items GI and GL): the five
// ticket members of limits are deployment defaults read at start. The defaults are the contract's numbers (the first
// three) and the server's own (the total and the retention), an absent member keeps its default, 0 is a size as
// written, the members survive a save, a negative size is refused and a retention below one second is refused.
func TestTicketLimitsDefaultsRoundTripAndRefusal(t *testing.T) {
	if DefaultTicketBytes != 220200960 || DefaultTicketsPerAccount != 64 || DefaultTicketBytesPerAccount != 1073741824 {
		t.Fatalf("the defaults of item GI are 220200960, 64 and 1073741824; the constants are %d, %d and %d",
			DefaultTicketBytes, DefaultTicketsPerAccount, DefaultTicketBytesPerAccount)
	}
	if DefaultTicketBytesTotal != 8<<30 || DefaultTicketRetentionSeconds != 604800 {
		t.Fatalf("the server's own defaults are 8 GiB and seven days; the constants are %d and %d",
			DefaultTicketBytesTotal, DefaultTicketRetentionSeconds)
	}
	c := Default()
	l := c.Limits
	if l.TicketBytes != DefaultTicketBytes || l.TicketsPerAccount != DefaultTicketsPerAccount ||
		l.TicketBytesPerAccount != DefaultTicketBytesPerAccount || l.TicketBytesTotal != DefaultTicketBytesTotal ||
		l.TicketRetentionSeconds != DefaultTicketRetentionSeconds {
		t.Fatalf("Default() does not carry the ticket defaults: %+v", l)
	}
	if err := c.Validate(); err != nil {
		t.Fatalf("the defaults do not validate: %v", err)
	}

	dir := t.TempDir()
	p := filepath.Join(dir, FileName)

	// the first-run file names every member with its default
	if _, err := LoadOrInit(p); err != nil {
		t.Fatal(err)
	}
	raw, err := os.ReadFile(p)
	if err != nil {
		t.Fatal(err)
	}
	for _, want := range []string{`"ticketBytes": 220200960`, `"ticketsPerAccount": 64`, `"ticketBytesPerAccount": 1073741824`,
		`"ticketBytesTotal": 8589934592`, `"ticketRetentionSeconds": 604800`} {
		if !strings.Contains(string(raw), want) {
			t.Errorf("the first-run file does not carry %s", want)
		}
	}

	// a file is laid over the defaults: an absent member keeps its default, a number is read as written, 0 stays 0
	for name, tc := range map[string]struct {
		file      string
		packets   int
		total     int64
		retention int
	}{
		"no limits at all":  {`{"listen":":9999"}`, DefaultTicketsPerAccount, DefaultTicketBytesTotal, DefaultTicketRetentionSeconds},
		"limits without it": {`{"limits":{"maxAccounts":3}}`, DefaultTicketsPerAccount, DefaultTicketBytesTotal, DefaultTicketRetentionSeconds},
		"zero sizes":        {`{"limits":{"ticketsPerAccount":0,"ticketBytesTotal":0}}`, 0, 0, DefaultTicketRetentionSeconds},
		"numbers":           {`{"limits":{"ticketsPerAccount":3,"ticketBytesTotal":1048576,"ticketRetentionSeconds":60}}`, 3, 1048576, 60},
	} {
		if err := os.WriteFile(p, []byte(tc.file), 0o600); err != nil {
			t.Fatal(err)
		}
		got, err := Load(p)
		if err != nil {
			t.Errorf("%s: %v", name, err)
			continue
		}
		if got.Limits.TicketsPerAccount != tc.packets || got.Limits.TicketBytesTotal != tc.total || got.Limits.TicketRetentionSeconds != tc.retention {
			t.Errorf("%s: packets %d, total %d, retention %d; want %d, %d, %d", name,
				got.Limits.TicketsPerAccount, got.Limits.TicketBytesTotal, got.Limits.TicketRetentionSeconds, tc.packets, tc.total, tc.retention)
		}
		if err := got.Validate(); err != nil {
			t.Errorf("%s: refused: %v", name, err)
		}
	}

	// save and load give the numbers back
	c.Limits.TicketBytes = 1000
	c.Limits.TicketBytesPerAccount = 2000
	c.Limits.TicketRetentionSeconds = 3600
	if err := Save(p, c); err != nil {
		t.Fatal(err)
	}
	back, err := Load(p)
	if err != nil || back.Limits.TicketBytes != 1000 || back.Limits.TicketBytesPerAccount != 2000 || back.Limits.TicketRetentionSeconds != 3600 {
		t.Fatalf("round trip: %v, %+v", err, back.Limits)
	}

	// a negative size and a retention below one second are refused, whether set in memory or read from a file
	for name, mutate := range map[string]func(*Config){
		"ticketBytes":            func(c *Config) { c.Limits.TicketBytes = -1 },
		"ticketsPerAccount":      func(c *Config) { c.Limits.TicketsPerAccount = -1 },
		"ticketBytesPerAccount":  func(c *Config) { c.Limits.TicketBytesPerAccount = -1 },
		"ticketBytesTotal":       func(c *Config) { c.Limits.TicketBytesTotal = -1 },
		"ticketRetentionSeconds": func(c *Config) { c.Limits.TicketRetentionSeconds = 0 },
	} {
		bad := Default()
		mutate(&bad)
		if err := bad.Validate(); err == nil || !strings.Contains(err.Error(), "limits.ticket") {
			t.Errorf("%s: %v, want a refusal naming the ticket limits", name, err)
		}
	}
	if err := os.WriteFile(p, []byte(`{"limits":{"ticketBytesTotal":-3}}`), 0o600); err != nil {
		t.Fatal(err)
	}
	neg, err := Load(p) // Load does not validate
	if err != nil || neg.Limits.TicketBytesTotal != -3 {
		t.Fatalf("Load of a negative: %v, ticketBytesTotal %d", err, neg.Limits.TicketBytesTotal)
	}
	if err := neg.Validate(); err == nil {
		t.Error("a negative ticketBytesTotal read from the file is accepted")
	}
}
