package main

import (
	"context"
	"crypto/tls"
	"errors"
	"fmt"
	"io"
	"net"
	"os"
	"path/filepath"
	"time"

	"fms/exchange-server/internal/accounts"
	"fms/exchange-server/internal/admin"
	"fms/exchange-server/internal/circle"
	"fms/exchange-server/internal/config"
	"fms/exchange-server/internal/deploy"
	"fms/exchange-server/internal/directory"
	"fms/exchange-server/internal/files"
	"fms/exchange-server/internal/limits"
	"fms/exchange-server/internal/logx"
	"fms/exchange-server/internal/marks"
	"fms/exchange-server/internal/notes"
	"fms/exchange-server/internal/ports"
	"fms/exchange-server/internal/rendezvous"
	"fms/exchange-server/internal/settings"
	"fms/exchange-server/internal/tickets"
	"fms/exchange-server/internal/tlsid"
)

// Both hosts use this seam; tests verify their lifetime without changing the machine's power state.
var holdHostAwake = deploy.KeepAwake

// runServe runs the exchange server until ctx ends. With --service it hands the process to the
// Windows service control manager instead and runs the same server under it.
func runServe(ctx context.Context, cmd command, stdout, stderr io.Writer) int {
	if cmd.service {
		return runServeAsService(cmd, stderr)
	}
	return serveCore(ctx, cmd, true, stdout, stderr)
}

// runServeAsService is `serve --service`: refused from a console (and off Windows), otherwise the
// server runs under svc.Run. Session 0 has no console, so what a console run would print goes to
// <data dir>\logs\service.log, written only when there is something to say.
func runServeAsService(cmd command, stderr io.Writer) int {
	in, err := deploy.InWindowsService()
	if err != nil {
		printf(stderr, "cannot tell whether this is a service: %v\n", err)
		return exitFailure
	}
	if !in {
		if !deploy.ServiceSupported {
			printf(stderr, "--service is only available on Windows; run `fms-exchange-server serve` for a console server\n")
		} else {
			printf(stderr, "--service must be started by the Windows Service Control Manager, not from a console; "+
				"run `fms-exchange-server serve` for a console server\n")
		}
		return exitUsage
	}
	paths := config.Resolve(cmd.config, os.Getenv)
	sl := &serviceLog{path: paths.ServiceLog}
	err = deploy.RunService(func(ctx context.Context) int {
		return serveCore(ctx, cmd, false, io.Discard, sl)
	}, sl.logf)
	if err != nil {
		printf(stderr, "%v\n", err)
		sl.logf("%v", err)
		return exitFailure
	}
	return exitOK
}

// serviceLog appends lines to service.log, best effort: a failure to log never changes an outcome.
// The file is created on the first line, never before.
type serviceLog struct{ path string }

func (l *serviceLog) Write(p []byte) (int, error) {
	// The installer helper creates logs\ with its ACL (ticket 182 L-1); a console run or a hand-made
	// directory gets one here, best effort. An existing directory is never touched.
	_ = os.MkdirAll(filepath.Dir(l.path), 0o700)
	f, err := os.OpenFile(l.path, os.O_CREATE|os.O_WRONLY|os.O_APPEND, 0o600)
	if err != nil {
		return len(p), nil
	}
	defer f.Close()
	_, _ = f.WriteString(time.Now().UTC().Format(time.RFC3339) + " ")
	_, _ = f.Write(p)
	return len(p), nil
}

func (l *serviceLog) logf(format string, a ...any) {
	_, _ = l.Write([]byte(fmt.Sprintf(format, a...) + "\n"))
}

// noAccountMessage is what a serve that has no account says: the old "never password-less" is now
// "never accountless" (ticket 161 Q161-1), and the operator is told how to add one.
const noAccountMessage = "no account exists, so there is nobody the server could serve. Add one first: " +
	"fms-exchange-server account add <login> --generate\n"

// openTickets opens the store of the sealed ticket packets (DEVICE-EXCHANGE 1.21, ticket FMSWIN-0389) of a data
// directory with the deployment's retention and server-wide byte bound. The server and the offline account commands
// open it the same way, so a removal made offline erases the packets as one made by the running server does.
func openTickets(dir string, l config.Limits) (*tickets.Store, error) {
	return tickets.Open(dir, nil, tickets.Options{
		Retention:  time.Duration(l.TicketRetentionSeconds) * time.Second,
		TotalBytes: l.TicketBytesTotal})
}

func openFiles(dir string, l config.Limits) (*files.Store, error) {
	return files.Open(dir, nil, files.Options{
		Retention:  time.Duration(l.FileRetentionSeconds) * time.Second,
		TotalBytes: l.FileBytesTotal})
}

func openCircle(dir string) (*circle.Store, error) {
	return circle.Open(dir, nil, circle.Options{})
}

// serveCore is the server itself. console is true for a console run: only then does it refuse to
// start beside the service (133 section 6.1) and listen for the stop event. It refuses to start
// with no account (Q161-1), never regenerates a TLS identity, and holds the data directory's lock for
// its whole life, so a second server (or an offline `account` command) cannot edit the stores under it.
func serveCore(ctx context.Context, cmd command, console bool, stdout, stderr io.Writer) int {
	paths := config.Resolve(cmd.config, os.Getenv)
	cfg, err := config.LoadOrInit(paths.Config)
	if err != nil {
		printf(stderr, "cannot read the config %s: %v\n", paths.Config, err)
		return exitConfig
	}
	// ValidateIn names the data directory itself, so the web directory is checked against it (WEB-BINDING
	// page-served-by-the-server: never the data or TLS directory, never a directory that holds the private key)
	// whatever way cfg was read: a server that would publish its own key does not start.
	if err := cfg.ValidateIn(paths); err != nil {
		printf(stderr, "the config is not valid: %v\n", err)
		return exitConfig
	}
	if console {
		reason, probeErr := deploy.CheckBesideService(deploy.Probe, cfg.Listen)
		if reason != "" {
			printf(stderr, "not starting: %s\n", reason)
			return exitService
		}
		if probeErr != nil {
			printf(stderr, "warning: cannot tell whether the service is running (%v); continuing\n", probeErr)
		}
	}

	release, err := deploy.LockDir(paths.Dir)
	if err != nil {
		if errors.Is(err, deploy.ErrLocked) {
			printf(stderr, "not starting: another server already holds %s\n", paths.Dir)
		} else {
			printf(stderr, "cannot lock the data directory %s: %v\n", paths.Dir, err)
		}
		return exitFailure
	}
	defer release()

	policy := policyOf(cfg.Limits)
	store, err := accounts.Open(accounts.Options{Dir: paths.Dir, DevicesPerAccount: cfg.Limits.DevicesPerAccount,
		CodesPerAccount: cfg.Limits.CodesPerAccount, Policy: &policy})
	if err != nil {
		printf(stderr, "cannot open the accounts: %v\n", err)
		return exitConfig
	}
	if !store.HasAccounts() {
		printf(stderr, "%s", noAccountMessage)
		return exitPolicy
	}
	// the application settings standards (DEVICE-EXCHANGE 1.12, ticket L0296): on disk beside the accounts
	standards, err := settings.Open(paths.Dir, nil)
	if err != nil {
		printf(stderr, "cannot open the settings standards: %v\n", err)
		return exitConfig
	}
	// the notes of every account (DEVICE-EXCHANGE notes sync, ticket L0321): notes.json beside the settings,
	// created at the first accepted put, so opening it in a fresh data directory writes nothing
	noteStore, err := notes.Open(paths.Dir, nil)
	if err != nil {
		printf(stderr, "cannot open the notes: %v\n", err)
		return exitConfig
	}
	// the stream marks (STREAM-MARKS-SYNC section 8): marks.json, created at the first accepted put. The feature
	// is listed by serveFeatures (DEVICE-EXCHANGE 1.42 items IM to IQ).
	markStore, err := marks.Open(paths.Dir, nil)
	if err != nil {
		printf(stderr, "cannot open the stream marks: %v\n", err)
		return exitConfig
	}
	// the sealed ticket packets (DEVICE-EXCHANGE 1.21, ticket FMSWIN-0389): <data dir>/tickets, created at the first
	// accepted put, so opening it in a fresh data directory writes nothing. Opened exactly where the notes are, so
	// the feature is listed in the same cases (the engine lists `tickets` only together with `sealed`).
	ticketStore, err := openTickets(paths.Dir, cfg.Limits)
	if err != nil {
		printf(stderr, "cannot open the tickets: %v\n", err)
		return exitConfig
	}
	fileStore, err := openFiles(paths.Dir, cfg.Limits)
	if err != nil {
		printf(stderr, "cannot open the file transfers: %v\n", err)
		return exitConfig
	}
	circleStore, err := openCircle(paths.Dir)
	if err != nil {
		printf(stderr, "cannot open the circle box store: %v\n", err)
		return exitConfig
	}

	if console {
		// Keep a user-session console server alive past ordinary apps and past the Share Manager
		// (0x140 < 0x180 < 0x280) so remote restart/shutdown answers still flush (FMSWIN-0758).
		_ = deploy.RequestLateShutdownOrder()
		// Created here so a stop that arrives while the identity is still being loaded is honoured:
		// the context is already cancelled when the select below is reached.
		var stopErr error
		var cancel context.CancelFunc
		ctx, cancel, stopErr = deploy.NotifyStop(ctx, paths.Config)
		defer cancel()
		if stopErr != nil {
			printf(stderr, "warning: `fms-exchange-server stop` will not reach this server (%v); Ctrl+C still works\n", stopErr)
		}
	}

	certPath, keyPath := paths.Cert, paths.Key
	var id *tlsid.Identity
	if cfg.TLS.CertFile != "" {
		id, err = tlsid.Load(cfg.TLS.CertFile, cfg.TLS.KeyFile)
	} else {
		id, err = tlsid.LoadOrCreate(certPath, keyPath, deploy.ProtectDir)
	}
	if err != nil {
		printf(stderr, "TLS identity: %v\n", err)
		return exitFailure
	}

	_ = os.MkdirAll(paths.LogsDir, 0o700) // see serviceLog.Write: the helper normally made it already
	logger, err := logx.OpenDaily(paths.LogsDir, cfg.Log.MaxBytes, cfg.Log.RetentionDays, nil)
	if err != nil {
		printf(stderr, "cannot open the daily log in %s: %v\n", paths.LogsDir, err)
		return exitConfig
	}
	defer logger.Close()
	audit, err := logx.OpenAuditDaily(paths.LogsDir, cfg.Log.MaxBytes, cfg.Log.RetentionDays, nil)
	if err != nil {
		printf(stderr, "cannot open the operational audit: %v\n", err)
		return exitConfig
	}
	defer audit.Close()
	logger.SetBanner(version)
	audit.SetProduct("fms-exchange-server/" + version)
	logger.State("start", logx.Text("version", version))
	startLoadSampler(ctx, logger)
	// counts only: how many notes the store holds and for how many accounts, never a note member
	logger.Info("notes-open", logx.Int("records", noteStore.Count()), logx.Int("accounts", noteStore.Accounts()))
	// counts only: the records of every stage, the stored packets and the bytes they hold; never a packetId
	heldPackets, heldBytes := ticketStore.Held()
	logger.Info("tickets-open", logx.Int("records", ticketStore.Records()), logx.Int("stored", heldPackets), logx.Int("bytes", int(heldBytes)))
	heldFiles, heldFileBytes := fileStore.Held()
	logger.Info("files-open", logx.Int("records", fileStore.Records()), logx.Int("stored", heldFiles), logx.Int("bytes", int(heldFileBytes)))
	heldCircle, heldCircleBytes := circleStore.Held()
	logger.Info("circle-open", logx.Int("stored", heldCircle), logx.Int("bytes", int(heldCircleBytes)))
	if cfg.ObsoletePasswordHash {
		logger.Warn("obsolete", logx.Text("member", "the server-wide credential of the superseded design is ignored; it is removed when the config is next saved"))
	}

	// the directory: the enrolled devices (all offline), the resource records of those that remain
	var infos []directory.DeviceInfo
	for _, d := range store.AllDevices() {
		infos = append(infos, directory.DeviceInfo{ID: d.ID, Account: d.Account, Name: d.Name, Product: d.Product,
			ProductVersion: d.ProductVersion, Platform: d.Platform, Roles: d.Roles, Capabilities: d.Capabilities, Receiver: d.Receiver, E2EKey: d.E2EKey, Circle: d.Circle})
	}
	l := cfg.Limits
	dir := directory.New(directory.Options{Dir: paths.Dir,
		Caps: directory.Caps{ResourcesPerAccount: l.ResourcesPerAccount, BroadcastsPerAccount: l.BroadcastsPerAccount, BroadcastsPerDevice: l.BroadcastsPerDevice}})
	if err := dir.Load(infos); err != nil {
		printf(stderr, "cannot open the directory: %v\n", err)
		return exitConfig
	}

	host, _, _ := net.SplitHostPort(cfg.Listen)
	lo, hi, _ := config.ParsePortRange(cfg.PortRange)
	pool := ports.NewPool(lo, hi, host, nil, nil)

	rate := func(r config.Rate) limits.Rate { return limits.Rate{PerMinute: r.PerMinute, Burst: r.Burst} }
	lc := limits.Config{MaxAddrs: 4096}
	lc.Rates[limits.Connection] = rate(l.Connection)
	lc.Rates[limits.UnknownID] = rate(l.UnknownID)
	lc.Rates[limits.FailedAuth] = rate(l.FailedAuth)
	lc.Rates[limits.AttachMiss] = rate(l.AttachMiss)
	llc := limits.Config{MaxAddrs: 4096}
	llc.Rates[limits.FailedEnroll] = rate(l.FailedEnroll)
	llc.Rates[limits.FailedHello] = rate(l.FailedHello)
	llc.Rates[limits.PairingRequest] = rate(l.PairingRequest)
	llc.Rates[limits.BroadcastStart] = rate(l.BroadcastStart)
	llc.Rates[limits.Cast] = rate(l.Cast)
	limiter, loginLimiter := limits.NewLimiter(lc, nil), limits.NewLimiter(llc, nil)

	params := rendezvous.DefaultParams()
	params.KeepaliveDefault, params.KeepaliveMin = cfg.Keepalive.DefaultSeconds, cfg.Keepalive.MinSeconds
	params.KeepaliveMax, params.WindowMultiplier = cfg.Keepalive.MaxSeconds, cfg.Keepalive.WindowMultiplier
	params.TunnelCap, params.MaxConns = l.TunnelsPerResource, l.MaxConnections
	params.DevicesPerAccount, params.ResourcesPerAccount = l.DevicesPerAccount, l.ResourcesPerAccount
	params.BroadcastsPerAccount, params.BroadcastsPerDevice, params.CodesPerAccount = l.BroadcastsPerAccount, l.BroadcastsPerDevice, l.CodesPerAccount
	params.CastPerAccount = l.CastPendingPerAccount
	params.MaxAccounts, params.ClipboardBytes = l.MaxAccounts, l.ClipboardBytes
	params.NotesPerAccount, params.NotesMaxBytes = l.NotesPerAccount, l.NotesMaxBytes
	params.MarksMaxBytes = l.MarksBytesPerAccount
	params.TicketBytes, params.TicketsPerAccount, params.TicketBytesPerAccount = l.TicketBytes, l.TicketsPerAccount, l.TicketBytesPerAccount
	params.FileBytes, params.FilesPerAccount, params.FileBytesPerAccount = l.FileBytes, l.FilesPerAccount, l.FileBytesPerAccount
	params.CircleBoxesPerAccount, params.CircleBytesPerAccount = l.CircleBoxesPerAccount, l.CircleBytesPerAccount

	// the relay of ticket 165: it shares the engine's per-address limiter and the directory
	relayHandler := rendezvous.NewRelay(rendezvous.RelayConfig{Dir: dir, Log: logger, Limiter: limiter,
		MaxUploadBitsPerSec: int64(l.RelayUploadMbit) * 1_000_000,
		ListenersPerBcast:   l.RelayListenersPerBcast, ListenersTotal: l.RelayListenersTotal})
	engine := rendezvous.NewEngine(rendezvous.EngineConfig{
		Params: params, Accounts: store, Dir: dir, Pool: pool,
		Verifier: limits.NewVerifier(nil, l.VerifierConcurrency, 2*time.Second),
		Limiter:  limiter, LoginLimiter: loginLimiter, Log: logger, Audit: audit,
		PublicEndpoint: cfg.PublicEndpoint, ServerVersion: version,
		Features: serveFeatures(), Relay: relayHandler, Settings: standards, Notes: noteStore, Marks: markStore, Tickets: ticketStore, Files: fileStore, Circle: circleStore,
	})
	if err := engine.Ops().ResumeAccountRemovals(); err != nil {
		printf(stderr, "cannot finish account removal: %v\n", err)
		return exitConfig
	}
	if !store.HasAccounts() {
		printf(stderr, "%s", noAccountMessage)
		return exitPolicy
	}
	srv := rendezvous.New(rendezvous.Config{
		Params:          params,
		TLS:             &tls.Config{Certificates: []tls.Certificate{id.Cert}, MinVersion: tls.VersionTLS12},
		Limiter:         limiter,
		PreAuth:         limits.NewPreAuth(l.PreAuthSlots),
		Backend:         engine,
		Log:             logger,
		AdminConfig:     cfg.Admin,
		PublicEndpoint:  cfg.PublicEndpoint,
		LeafFingerprint: id.Fingerprint,
		Ops:             engine.Ops(),
		Verifier:        engine.Verifier(),
		AdminPacer:      store.Pacer(),
		WebDir:          cfg.WebDir,

		WebSocketMaxMessage: cfg.Limits.WebSocketMessage(),
	})

	ln, err := net.Listen("tcp", cfg.Listen)
	if err != nil {
		printf(stderr, "cannot listen on %s: %v\n", cfg.Listen, err)
		logger.Error("listen-failed", logx.Text("listen", cfg.Listen))
		return exitFailure
	}
	releaseAwake, awake, awakeErr := holdHostAwake(cfg.KeepAwake)
	defer releaseAwake()
	engine.Ops().KeepAwakeActive = awake
	engine.Ops().ReadHostSettings = func() (bool, int) {
		configMu.Lock()
		defer configMu.Unlock()
		current, err := config.Load(paths.Config)
		if err != nil {
			return cfg.KeepAwake, cfg.Log.RetentionDays
		}
		return current.KeepAwake, current.Log.RetentionDays
	}
	engine.Ops().SaveHostSettings = func(on bool, days int) error {
		configMu.Lock()
		defer configMu.Unlock()
		current, err := config.Load(paths.Config)
		if err != nil {
			return err
		}
		current.KeepAwake, current.Log.RetentionDays = on, days
		if err := current.Validate(); err != nil {
			return err
		}
		return config.Save(paths.Config, current)
	}
	engine.Ops().SaveLimits = saveLimitsTo(paths.Config)
	if awakeErr != nil {
		logger.Warn("keep-awake-failed", logx.Text("error", awakeErr.Error()))
	}

	// the local admin channel: how the Share Manager and the account commands reach a running server
	adminLn, err := deploy.ListenAdmin(paths.Dir, cfg.Admin.ManageSIDs)
	if err != nil {
		printf(stderr, "warning: the admin channel is not available (%v); accounts can only be changed with the server stopped\n", err)
		logger.Warn("admin-channel-unavailable", logx.Text("error", err.Error()))
	} else {
		go admin.Serve(adminLn, engine.Ops(), logger)
		defer adminLn.Close()
	}

	printf(stdout, "fms-exchange-server %s\n", version)
	printf(stdout, "listening on %s\n", ln.Addr())
	printf(stdout, "port range %s\n", cfg.PortRange)
	if cfg.PublicEndpoint != "" {
		printf(stdout, "public endpoint %s\n", cfg.PublicEndpoint)
	} else {
		printf(stdout, "public endpoint not set: tunnels and the relay are hidden from clients until it is (fms-exchange-server set-endpoint)\n")
	}
	printf(stdout, "tls fingerprint %s\n", id.Fingerprint)
	logger.State("listening", logx.Text("addr", ln.Addr().String()), logx.Text("fingerprint", id.Fingerprint))

	done := make(chan error, 1)
	go func() { done <- srv.Serve(ln) }()
	select {
	case <-ctx.Done():
		srv.Close()
		<-done
		logger.State("stop")
		return exitOK
	case err := <-done:
		if err != nil {
			printf(stderr, "serve: %v\n", err)
			logger.Error("serve-failed", logx.Text("error", err.Error()))
			return exitFailure
		}
		return exitOK
	}
}

func serveFeatures() rendezvous.Features {
	return rendezvous.Features{Cast: true, Sealed: true, Schedule: true, Command: true, StreamMarks: true, RelayListenerCount: true}
}
