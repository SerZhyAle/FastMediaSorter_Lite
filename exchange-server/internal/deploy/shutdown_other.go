//go:build !windows

package deploy

// RequestLateShutdownOrder is a Windows session-shutdown priority hint; no-op elsewhere.
func RequestLateShutdownOrder() error { return nil }
