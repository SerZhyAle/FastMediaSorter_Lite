//go:build windows

package deploy

import (
	"fmt"
	"unsafe"

	"golang.org/x/sys/windows"
)

// SessionShutdownLevel places a user-session console exchange server inside the last
// Windows application shutdown range (0x100..0x1FF), below the Share Manager (0x180),
// so it stays alive while the Share Manager reports a shutdown verdict (FMSWIN-0758).
const SessionShutdownLevel uint32 = 0x140

var (
	kernel32Shutdown             = windows.NewLazySystemDLL("kernel32.dll")
	setProcessShutdownParameters = kernel32Shutdown.NewProc("SetProcessShutdownParameters")
	getProcessShutdownParameters = kernel32Shutdown.NewProc("GetProcessShutdownParameters")
)

// RequestLateShutdownOrder asks Windows to close this process after ordinary apps and
// after the Share Manager during user-session shutdown.
func RequestLateShutdownOrder() error {
	r1, _, err := setProcessShutdownParameters.Call(uintptr(SessionShutdownLevel), 0)
	if r1 == 0 {
		return fmt.Errorf("SetProcessShutdownParameters(0x%x): %w", SessionShutdownLevel, err)
	}
	return nil
}

// CurrentShutdownOrder reads the current process shutdown level and flags from Windows.
func CurrentShutdownOrder() (uint32, uint32, error) {
	var level, flags uint32
	r1, _, err := getProcessShutdownParameters.Call(
		uintptr(unsafe.Pointer(&level)),
		uintptr(unsafe.Pointer(&flags)),
	)
	if r1 == 0 {
		return 0, 0, fmt.Errorf("GetProcessShutdownParameters: %w", err)
	}
	return level, flags, nil
}
