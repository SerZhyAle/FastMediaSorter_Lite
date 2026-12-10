// Command exchange-fault-fixture starts a disposable Media Exchange Server with opt-in fault
// injection, a live peer device, built-in HTTP ADTS + RTSP media endpoints, and a loopback HTTP
// JSON control plane for Android conformance testing (ticket FMSWIN-0691). Developer tool only;
// never installed or shipped.
package main

import (
	"bufio"
	"context"
	"encoding/json"
	"errors"
	"flag"
	"fmt"
	"io"
	"net"
	"net/http"
	"os"
	"os/signal"
	"path/filepath"
	"strings"
	"syscall"
	"time"
)

func main() {
	os.Exit(run(os.Args[1:], os.Stdin, os.Stdout, os.Stderr))
}

func validateLoopbackControlAddr(addr string) error {
	host, _, err := net.SplitHostPort(addr)
	if err != nil {
		return err
	}
	if strings.EqualFold(host, "localhost") {
		return nil
	}
	ip := net.ParseIP(strings.Trim(host, "[]"))
	if ip == nil || !ip.IsLoopback() {
		return fmt.Errorf("--control %q must bind a loopback address (127.0.0.1, ::1, or localhost)", addr)
	}
	return nil
}

func run(args []string, stdin io.Reader, stdout, stderr io.Writer) int {
	fs := flag.NewFlagSet("exchange-fault-fixture", flag.ContinueOnError)
	fs.SetOutput(stderr)
	listen := fs.String("listen", "0.0.0.0:22022", "exchange server TLS listen host:port")
	publicEndpoint := fs.String("public-endpoint", "", "public endpoint advertised in welcome (default <emulator-host>:<port>)")
	emulatorHost := fs.String("emulator-host", "10.0.2.2", "host reachable from Android emulator for broadcast descriptors and default public endpoint")
	controlAddr := fs.String("control", "127.0.0.1:22023", "loopback HTTP control plane host:port")
	login := fs.String("login", "fixture", "disposable account login")
	password := fs.String("password", "", "disposable account password (default generated)")
	pwStdin := fs.Bool("password-stdin", false, "read account password from first line of stdin")
	adminPassword := fs.String("admin-password", "", "remote admin password (default generated)")
	dataDir := fs.String("data-dir", "", "data directory (default disposable temp folder removed on exit)")
	keepDir := fs.Bool("keep-dir", false, "keep temp data directory after shutdown")
	readyFile := fs.String("ready-file", "", "optional path to write startup info JSON atomically")

	if err := fs.Parse(args); err != nil {
		return 2
	}
	if err := validateLoopbackControlAddr(*controlAddr); err != nil {
		fmt.Fprintf(stderr, "exchange-fault-fixture: %v\n", err)
		return 2
	}

	pw := *password
	if *pwStdin {
		line, _ := bufio.NewReader(stdin).ReadString('\n')
		pw = strings.TrimPrefix(strings.TrimRight(line, "\r\n"), "\ufeff")
		if pw == "" {
			fmt.Fprintln(stderr, "exchange-fault-fixture: --password-stdin had no line")
			return 2
		}
	}

	ctrlLn, err := net.Listen("tcp", *controlAddr)
	if err != nil {
		fmt.Fprintf(stderr, "exchange-fault-fixture: control listen %s: %v\n", *controlAddr, err)
		return 1
	}

	fix, err := StartFixture(FixtureConfig{
		Listen:         *listen,
		PublicEndpoint: *publicEndpoint,
		EmulatorHost:   *emulatorHost,
		Login:          *login,
		Password:       pw,
		AdminPassword:  *adminPassword,
		DataDir:        *dataDir,
		KeepDir:        *keepDir,
	})
	if err != nil {
		_ = ctrlLn.Close()
		fmt.Fprintf(stderr, "exchange-fault-fixture: start failed: %v\n", err)
		return 1
	}
	fix.controlAddr = ctrlLn.Addr().String()

	ctx, stop := signal.NotifyContext(context.Background(), os.Interrupt, syscall.SIGTERM)
	defer stop()

	ctrlSrv := &http.Server{
		Handler:           NewControlHandler(fix, stop),
		ReadHeaderTimeout: 5 * time.Second,
	}
	ctrlDone := make(chan error, 1)
	go func() { ctrlDone <- ctrlSrv.Serve(ctrlLn) }()

	infoBytes, err := json.Marshal(fix.Info())
	if err != nil {
		fmt.Fprintf(stderr, "exchange-fault-fixture: encode info: %v\n", err)
		_ = ctrlSrv.Close()
		fix.Close()
		return 1
	}
	if *readyFile != "" {
		if err := os.MkdirAll(filepath.Dir(*readyFile), 0o755); err != nil {
			fmt.Fprintf(stderr, "exchange-fault-fixture: ready-file dir: %v\n", err)
			_ = ctrlSrv.Close()
			fix.Close()
			return 1
		}
		tmp := *readyFile + ".tmp"
		if err := os.WriteFile(tmp, append(append([]byte(nil), infoBytes...), '\n'), 0o600); err != nil {
			fmt.Fprintf(stderr, "exchange-fault-fixture: write ready-file: %v\n", err)
			_ = ctrlSrv.Close()
			fix.Close()
			return 1
		}
		if err := os.Rename(tmp, *readyFile); err != nil {
			_ = os.Remove(tmp)
			fmt.Fprintf(stderr, "exchange-fault-fixture: rename ready-file: %v\n", err)
			_ = ctrlSrv.Close()
			fix.Close()
			return 1
		}
	}
	fmt.Fprintf(stdout, "%s\n", infoBytes)

	select {
	case <-ctx.Done():
	case err := <-ctrlDone:
		if err != nil && !errors.Is(err, http.ErrServerClosed) {
			fmt.Fprintf(stderr, "exchange-fault-fixture: control server error: %v\n", err)
			fix.Close()
			return 1
		}
	}

	shutCtx, cancel := context.WithTimeout(context.Background(), 3*time.Second)
	_ = ctrlSrv.Shutdown(shutCtx)
	cancel()
	fix.Close()
	return 0
}
