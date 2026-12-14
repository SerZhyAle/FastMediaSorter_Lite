//go:build windows

package deploy

import "testing"

func TestRequestLateShutdownOrder(t *testing.T) {
	beforeLevel, _, err := CurrentShutdownOrder()
	if err != nil {
		t.Fatalf("CurrentShutdownOrder before: %v", err)
	}
	t.Cleanup(func() {
		if beforeLevel >= 0x100 && beforeLevel <= 0x1FF {
			_, _, _ = setProcessShutdownParameters.Call(uintptr(beforeLevel), 0)
		}
	})

	if err := RequestLateShutdownOrder(); err != nil {
		t.Fatalf("RequestLateShutdownOrder: %v", err)
	}

	afterLevel, _, err := CurrentShutdownOrder()
	if err != nil {
		t.Fatalf("CurrentShutdownOrder after: %v", err)
	}
	if afterLevel != SessionShutdownLevel {
		t.Fatalf("shutdown level = 0x%x, want 0x%x", afterLevel, SessionShutdownLevel)
	}
	if afterLevel < 0x100 || afterLevel > 0x1FF {
		t.Fatalf("shutdown level 0x%x outside last application range 0x100..0x1FF", afterLevel)
	}
	if afterLevel >= 0x180 {
		t.Fatalf("console exchange server level 0x%x must sit below Share Manager level 0x180", afterLevel)
	}
}
