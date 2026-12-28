package config

import (
	"os"
	"path/filepath"
	"strings"
	"testing"
)

func TestCircleLimitsDefaultsRoundTripAndRefusal(t *testing.T) {
	if DefaultCircleBoxesPerAccount != 32 || DefaultCircleBytesPerAccount != 4194304 {
		t.Fatalf("unexpected circle defaults: boxes=%d bytes=%d", DefaultCircleBoxesPerAccount, DefaultCircleBytesPerAccount)
	}
	c := Default()
	if c.Limits.CircleBoxesPerAccount != 32 || c.Limits.CircleBytesPerAccount != 4194304 {
		t.Fatalf("Default() missing circle defaults: %+v", c.Limits)
	}
	if err := c.Validate(); err != nil {
		t.Fatalf("defaults failed Validate: %v", err)
	}

	p := filepath.Join(t.TempDir(), FileName)
	if _, err := LoadOrInit(p); err != nil {
		t.Fatal(err)
	}
	raw, err := os.ReadFile(p)
	if err != nil {
		t.Fatal(err)
	}
	if !strings.Contains(string(raw), `"circleBoxesPerAccount": 32`) || !strings.Contains(string(raw), `"circleBytesPerAccount": 4194304`) {
		t.Fatalf("first-run config missing circle limits:\n%s", raw)
	}

	// Zero disables new puts and must validate cleanly.
	if err := os.WriteFile(p, []byte(`{"limits":{"circleBoxesPerAccount":0,"circleBytesPerAccount":0}}`), 0o600); err != nil {
		t.Fatal(err)
	}
	zeroCfg, err := Load(p)
	if err != nil {
		t.Fatal(err)
	}
	if zeroCfg.Limits.CircleBoxesPerAccount != 0 || zeroCfg.Limits.CircleBytesPerAccount != 0 {
		t.Fatalf("zero values not preserved: %+v", zeroCfg.Limits)
	}
	if err := zeroCfg.Validate(); err != nil {
		t.Fatalf("zero circle limits refused: %v", err)
	}

	// Negative values must be rejected.
	for name, mutate := range map[string]func(*Config){
		"circleBoxesPerAccount": func(c *Config) { c.Limits.CircleBoxesPerAccount = -1 },
		"circleBytesPerAccount": func(c *Config) { c.Limits.CircleBytesPerAccount = -1 },
	} {
		bad := Default()
		mutate(&bad)
		if err := bad.Validate(); err == nil || !strings.Contains(err.Error(), "circle") {
			t.Errorf("%s: expected circle limit refusal, got %v", name, err)
		}
	}
}
