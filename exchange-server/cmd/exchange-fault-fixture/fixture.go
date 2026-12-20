package main

import (
	"crypto/rand"
	"crypto/tls"
	"crypto/x509"
	"encoding/base64"
	"encoding/json"
	"errors"
	"fmt"
	"net"
	"os"
	"path/filepath"
	"strconv"
	"strings"
	"time"

	"fms/exchange-server/internal/accounts"
	"fms/exchange-server/internal/admin"
	"fms/exchange-server/internal/config"
	"fms/exchange-server/internal/connstr"
	"fms/exchange-server/internal/directory"
	"fms/exchange-server/internal/files"
	"fms/exchange-server/internal/limits"
	"fms/exchange-server/internal/logx"
	"fms/exchange-server/internal/notes"
	"fms/exchange-server/internal/password"
	"fms/exchange-server/internal/rendezvous"
	"fms/exchange-server/internal/settings"
	"fms/exchange-server/internal/tickets"
	"fms/exchange-server/internal/tlsid"
	"fms/exchange-server/internal/wire"
)

// FixtureConfig configures a disposable exchange fault-injection server.
type FixtureConfig struct {
	Listen         string
	PublicEndpoint string
	EmulatorHost   string
	Login          string
	Password       string
	AdminPassword  string
	DataDir        string
	KeepDir        bool
	ServerVersion  string
}

// DeviceSummary describes one enrolled device returned by GET /devices.
type DeviceSummary struct {
	DeviceID     string   `json:"deviceId"`
	Name         string   `json:"deviceName"`
	Product      string   `json:"product"`
	Roles        []string `json:"roles,omitempty"`
	Capabilities []string `json:"capabilities,omitempty"`
	E2EKey       string   `json:"e2eKey,omitempty"`
	Online       bool     `json:"online"`
	SignedOut    bool     `json:"signedOut,omitempty"`
	IsPeer       bool     `json:"isPeer,omitempty"`
}

// FixtureInfo describes the running fixture endpoints and credentials for client/emulator connection.
type FixtureInfo struct {
	Login            string   `json:"login"`
	Password         string   `json:"password"`
	AdminPassword    string   `json:"adminPassword"`
	ListenAddr       string   `json:"listenAddr"`
	LocalDialAddr    string   `json:"localDialAddr"`
	PublicEndpoint   string   `json:"publicEndpoint"`
	EmulatorEndpoint string   `json:"emulatorEndpoint"`
	EmulatorHost     string   `json:"emulatorHost"`
	Fingerprint      string   `json:"fingerprint"`
	ConnectionString string   `json:"connectionString"`
	MediaHTTPPort    int      `json:"mediaHttpPort"`
	MediaRTSPPort    int      `json:"mediaRtspPort"`
	PeerDeviceID     string   `json:"peerDeviceId"`
	PeerE2EKey       string   `json:"peerE2eKey"`
	DataDir          string   `json:"dataDir"`
	ControlAddr      string   `json:"controlAddr,omitempty"`
	Features         []string `json:"features"`
}

// Fixture owns a running disposable exchange server, media server, peer device, and fault controller.
type Fixture struct {
	cfg              FixtureConfig
	dataDir          string
	cleanupDir       bool
	listenAddr       string
	localDialAddr    string
	publicEndpoint   string
	emulatorEndpoint string
	emulatorHost     string
	login            string
	password         string
	adminPass        string
	fingerprint      string
	controlAddr      string

	Accounts *accounts.Store
	Dir      *directory.Dir
	Notes    *notes.Store
	Ops      *admin.Ops
	Engine   *rendezvous.Engine
	Server   *rendezvous.Server
	Faults   *FaultController
	Media    *MediaServer
	Peer     *PeerClient
	Producer *Producer // the peer's sftp-share resources (producer.go)
	files    *files.Store
	logger   *logx.Logger
}

func randomSecret() (string, error) {
	var b [18]byte
	if _, err := rand.Read(b[:]); err != nil {
		return "", err
	}
	return "Fx9" + base64.RawURLEncoding.EncodeToString(b[:]), nil
}

// StartFixture stands up a disposable exchange server, media responders, and an enrolled peer device.
func StartFixture(cfg FixtureConfig) (*Fixture, error) {
	if cfg.Listen == "" {
		cfg.Listen = "0.0.0.0:22022"
	}
	if cfg.EmulatorHost == "" {
		cfg.EmulatorHost = "10.0.2.2"
	}
	if cfg.Login == "" {
		cfg.Login = "fixture"
	}
	login, ok := accounts.NormalizeLogin(cfg.Login)
	if !ok {
		return nil, fmt.Errorf("invalid login %q", cfg.Login)
	}
	if cfg.Password == "" {
		sec, err := randomSecret()
		if err != nil {
			return nil, err
		}
		cfg.Password = sec
	}
	if cfg.AdminPassword == "" {
		sec, err := randomSecret()
		if err != nil {
			return nil, err
		}
		cfg.AdminPassword = sec
	}
	if cfg.ServerVersion == "" {
		cfg.ServerVersion = "fixture-1.0"
	}

	dataDir := cfg.DataDir
	cleanupDir := false
	if dataDir == "" {
		dir, err := os.MkdirTemp("", "fms-exchange-fault-fixture-*")
		if err != nil {
			return nil, err
		}
		dataDir = dir
		cleanupDir = !cfg.KeepDir
	} else if err := os.MkdirAll(dataDir, 0o700); err != nil {
		return nil, err
	}

	cleanupOnErr := true
	defer func() {
		if cleanupOnErr && cleanupDir {
			_ = os.RemoveAll(dataDir)
		}
	}()

	ln, err := net.Listen("tcp", cfg.Listen)
	if err != nil {
		return nil, fmt.Errorf("listen %s: %w", cfg.Listen, err)
	}
	tcpAddr := ln.Addr().(*net.TCPAddr)
	dialHost := tcpAddr.IP.String()
	if tcpAddr.IP == nil || tcpAddr.IP.IsUnspecified() {
		dialHost = "127.0.0.1"
	}
	localDialAddr := net.JoinHostPort(dialHost, strconv.Itoa(tcpAddr.Port))
	emulatorEndpoint := net.JoinHostPort(cfg.EmulatorHost, strconv.Itoa(tcpAddr.Port))
	publicEndpoint := cfg.PublicEndpoint
	if publicEndpoint == "" {
		publicEndpoint = emulatorEndpoint
	}

	id, err := tlsid.LoadOrCreate(filepath.Join(dataDir, "tls", "cert.pem"), filepath.Join(dataDir, "tls", "key.pem"), nil)
	if err != nil {
		_ = ln.Close()
		return nil, err
	}

	p := rendezvous.DefaultParams()
	p.UnavailableDelay = 40 * time.Millisecond
	p.SweepInterval = 100 * time.Millisecond
	policy := p.Policy()

	cheap := password.Params{Time: 1, Memory: 8, Threads: 1, KeyLen: 32}
	acctStore, err := accounts.Open(accounts.Options{
		Dir:               dataDir,
		Params:            cheap,
		DevicesPerAccount: p.DevicesPerAccount,
		CodesPerAccount:   p.CodesPerAccount,
		PaceInterval:      -1,
		Policy:            &policy,
	})
	if err != nil {
		_ = ln.Close()
		return nil, err
	}
	if !acctStore.Exists(login) {
		if _, err := acctStore.AddAccount(login, cfg.Password); err != nil {
			_ = ln.Close()
			return nil, err
		}
	}

	dirStore := directory.New(directory.Options{
		Dir:  dataDir,
		Caps: directory.Caps{ResourcesPerAccount: p.ResourcesPerAccount, BroadcastsPerAccount: p.BroadcastsPerAccount, BroadcastsPerDevice: p.BroadcastsPerDevice},
	})
	var infos []directory.DeviceInfo
	for _, d := range acctStore.AllDevices() {
		infos = append(infos, directory.DeviceInfo{
			ID: d.ID, Account: d.Account, Name: d.Name, Product: d.Product,
			ProductVersion: d.ProductVersion, Platform: d.Platform, Roles: d.Roles,
			Capabilities: d.Capabilities, Receiver: d.Receiver, E2EKey: d.E2EKey,
		})
	}
	if err := dirStore.Load(infos); err != nil {
		_ = ln.Close()
		return nil, err
	}
	stdStore, err := settings.Open(dataDir, nil)
	if err != nil {
		_ = ln.Close()
		return nil, err
	}
	noteStore, err := notes.Open(dataDir, nil)
	if err != nil {
		_ = ln.Close()
		return nil, err
	}
	ticketStore, err := tickets.Open(dataDir, nil, tickets.Options{})
	if err != nil {
		_ = ln.Close()
		return nil, err
	}

	fileStore, err := files.Open(dataDir, nil, files.Options{TotalBytes: files.DefaultTotalBytes})
	if err != nil {
		_ = ln.Close()
		return nil, err
	}

	limCfg := limits.DefaultConfig()
	for i := range limCfg.Rates {
		limCfg.Rates[i] = limits.Rate{PerMinute: 6000, Burst: 200}
	}
	limiter := limits.NewLimiter(limCfg, nil)
	loginLimiter := limits.NewLimiter(limCfg, nil)
	verifier := limits.NewVerifier(nil, 8, 2*time.Second)

	logsDir := filepath.Join(dataDir, "logs")
	_ = os.MkdirAll(logsDir, 0o700)
	logger, err := logx.OpenDaily(logsDir, 4<<20, 3, nil)
	if err != nil {
		_ = ln.Close()
		return nil, err
	}

	adminHash, err := password.HashWith(cfg.AdminPassword, cheap)
	if err != nil {
		_ = ln.Close()
		logger.Close()
		return nil, err
	}
	adminCfg := config.Admin{
		On:                     true,
		PasswordRecord:         adminHash,
		SessionLifetimeMinutes: 60,
		PasswordFloor:          4,
	}

	faults := NewFaultController(noteStore)
	relayHandler := rendezvous.NewRelay(rendezvous.RelayConfig{
		Dir:                 dirStore,
		Log:                 logger,
		Limiter:             limiter,
		MaxUploadBitsPerSec: -1,
	})
	eng := rendezvous.NewEngine(rendezvous.EngineConfig{
		Params:         p,
		Accounts:       acctStore,
		Dir:            dirStore,
		Verifier:       verifier,
		Limiter:        limiter,
		LoginLimiter:   loginLimiter,
		Log:            logger,
		PublicEndpoint: publicEndpoint,
		ServerVersion:  cfg.ServerVersion,
		Features:       rendezvous.Features{Cast: true, Sealed: true, Schedule: false, Command: true},
		Relay:          relayHandler,
		Settings:       stdStore,
		Notes:          noteStore,
		Tickets:        ticketStore,
		Files:          fileStore,
		Faults:         faults,
	})
	srv := rendezvous.New(rendezvous.Config{
		Params:          p,
		TLS:             &tls.Config{Certificates: []tls.Certificate{id.Cert}, MinVersion: tls.VersionTLS12},
		Limiter:         limiter,
		PreAuth:         limits.NewPreAuth(64),
		Backend:         eng,
		Log:             logger,
		AdminConfig:     adminCfg,
		PublicEndpoint:  publicEndpoint,
		LeafFingerprint: id.Fingerprint,
		Ops:             eng.Ops(),
		Verifier:        verifier,
		AdminPacer:      acctStore.Pacer(),
	})
	go func() { _ = srv.Serve(ln) }()

	mediaBindHost := tcpAddr.IP.String()
	if mediaBindHost == "" {
		mediaBindHost = "0.0.0.0"
	}
	media, err := StartMediaServer(mediaBindHost, faults.Record)
	if err != nil {
		srv.Close()
		logger.Close()
		return nil, err
	}

	peerKeyOf := func(deviceID string) string {
		if d, ok := acctStore.Device(login, deviceID); ok && d.E2EKey != nil {
			return d.E2EKey.KEM
		}
		return ""
	}
	peer, err := ConnectPeer(localDialAddr, id.Fingerprint, login, cfg.Password, filepath.Join(dataDir, "peer-inbox"), peerKeyOf, faults)
	if err != nil {
		media.Close()
		srv.Close()
		logger.Close()
		return nil, err
	}

	cleanupOnErr = false
	return &Fixture{
		cfg:              cfg,
		dataDir:          dataDir,
		cleanupDir:       cleanupDir,
		listenAddr:       ln.Addr().String(),
		localDialAddr:    localDialAddr,
		publicEndpoint:   publicEndpoint,
		emulatorEndpoint: emulatorEndpoint,
		emulatorHost:     cfg.EmulatorHost,
		login:            login,
		password:         cfg.Password,
		adminPass:        cfg.AdminPassword,
		fingerprint:      id.Fingerprint,
		Accounts:         acctStore,
		Dir:              dirStore,
		Notes:            noteStore,
		Ops:              eng.Ops(),
		Engine:           eng,
		Server:           srv,
		Faults:           faults,
		Media:            media,
		Peer:             peer,
		Producer:         newFixtureProducer(peer, faults, filepath.Join(dataDir, "producer"), publicEndpoint, acctStore, login),
		files:            fileStore,
		logger:           logger,
	}, nil
}

// Info returns the running fixture's metadata and connection string.
func (f *Fixture) Info() FixtureInfo {
	csStr := ""
	if c, err := connstr.New(f.publicEndpoint, f.fingerprint, "Fixture Exchange", f.login); err == nil {
		if s, err := c.String(); err == nil {
			csStr = s
		}
	}
	return FixtureInfo{
		Login:            f.login,
		Password:         f.password,
		AdminPassword:    f.adminPass,
		ListenAddr:       f.listenAddr,
		LocalDialAddr:    f.localDialAddr,
		PublicEndpoint:   f.publicEndpoint,
		EmulatorEndpoint: f.emulatorEndpoint,
		EmulatorHost:     f.emulatorHost,
		Fingerprint:      f.fingerprint,
		ConnectionString: csStr,
		MediaHTTPPort:    f.Media.HTTPPort(),
		MediaRTSPPort:    f.Media.RTSPPort(),
		PeerDeviceID:     f.Peer.DeviceID,
		PeerE2EKey:       f.Peer.Key.KEM,
		DataDir:          f.dataDir,
		ControlAddr:      f.controlAddr,
		Features:         []string{"directory", "tunnel", "relay", "cast", "pairing", "clipboard", "sealed", "settings", "settings-sealed", "notes", "command", "tickets", "files"},
	}
}

// Devices returns all enrolled devices on the fixture account.
func (f *Fixture) Devices() []DeviceSummary {
	devs := f.Accounts.Devices(f.login)
	out := make([]DeviceSummary, 0, len(devs))
	for _, d := range devs {
		kem := ""
		if d.E2EKey != nil {
			kem = d.E2EKey.KEM
		}
		out = append(out, DeviceSummary{
			DeviceID:     d.ID,
			Name:         d.Name,
			Product:      d.Product,
			Roles:        d.Roles,
			Capabilities: d.Capabilities,
			E2EKey:       kem,
			Online:       f.Dir.DeviceOnline(f.login, d.ID),
			SignedOut:    d.SignedOutAt != "",
			IsPeer:       d.ID == f.Peer.DeviceID,
		})
	}
	return out
}

// FindCommandTarget returns the recipient for an explicit deviceId, or the first non-peer online/enrolled device with command-v1 and e2e-v1.
func (f *Fixture) FindCommandTarget(deviceID string) (Recipient, error) {
	for _, d := range f.Devices() {
		if deviceID != "" {
			if d.DeviceID != deviceID {
				continue
			}
			if d.E2EKey == "" {
				return Recipient{}, fmt.Errorf("device %s has no e2eKey", deviceID)
			}
			return Recipient{DeviceID: d.DeviceID, KEM: d.E2EKey}, nil
		}
		if d.IsPeer || d.E2EKey == "" || d.SignedOut {
			continue
		}
		if wire.HasCapability(d.Capabilities, wire.CapabilityCommand) {
			return Recipient{DeviceID: d.DeviceID, KEM: d.E2EKey}, nil
		}
	}
	if deviceID != "" {
		return Recipient{}, fmt.Errorf("device %s not found", deviceID)
	}
	return Recipient{}, errors.New("no non-peer command-v1 device with e2eKey is enrolled")
}

// FindFileTarget returns the one non-peer, signed-in device named by deviceID, or else by its exact name.
func (f *Fixture) FindFileTarget(deviceID, deviceName string) (Recipient, error) {
	if deviceID == "" && deviceName == "" {
		return Recipient{}, errors.New("toDeviceId or toDeviceName is required")
	}
	var found []DeviceSummary
	for _, d := range f.Devices() {
		if d.IsPeer || d.SignedOut {
			continue
		}
		if (deviceID != "" && d.DeviceID == deviceID) || (deviceID == "" && d.Name == deviceName) {
			found = append(found, d)
		}
	}
	switch {
	case len(found) == 0:
		return Recipient{}, fmt.Errorf("device %s%s not found", deviceID, deviceName)
	case len(found) > 1:
		return Recipient{}, fmt.Errorf("%d devices are named %q: use toDeviceId", len(found), deviceName)
	case found[0].E2EKey == "":
		return Recipient{}, fmt.Errorf("device %s has no e2eKey", found[0].DeviceID)
	}
	return Recipient{DeviceID: found[0].DeviceID, KEM: found[0].E2EKey}, nil
}

// E2ERecipients returns every non-signed-out device on the account that holds an e2eKey.
func (f *Fixture) E2ERecipients() []Recipient {
	var out []Recipient
	for _, d := range f.Devices() {
		if d.SignedOut || d.E2EKey == "" {
			continue
		}
		out = append(out, Recipient{DeviceID: d.DeviceID, KEM: d.E2EKey})
	}
	return out
}

// DefaultMixedEndpoints builds the 4-entry item-6 broadcast endpoint list targeting host (default emulatorHost).
func (f *Fixture) DefaultMixedEndpoints(host string) []json.RawMessage {
	if host == "" {
		host = f.emulatorHost
	}
	httpAuthority := net.JoinHostPort(host, strconv.Itoa(f.Media.HTTPPort()))
	rtspAuthority := net.JoinHostPort(host, strconv.Itoa(f.Media.RTSPPort()))
	entries := []any{
		map[string]any{"url": "https://" + httpAuthority + "/trap-https"},
		map[string]any{"url": "http://" + httpAuthority + "/trap-sealed", "seal": map[string]any{"v": 1}},
		map[string]any{"url": "rtsp://" + rtspAuthority + "/fixture"},
		map[string]any{"url": "http://" + httpAuthority + "/fixture.aac"},
	}
	out := make([]json.RawMessage, 0, len(entries))
	for _, e := range entries {
		b, _ := json.Marshal(e)
		out = append(out, json.RawMessage(b))
	}
	return out
}

func (f *Fixture) dialAdmin() (net.Conn, *wire.FrameReader, *wire.FrameWriter, string, error) {
	cfg := &tls.Config{
		InsecureSkipVerify: true, // Pin checked below against the fixture leaf fingerprint.
		MinVersion:         tls.VersionTLS12,
		VerifyPeerCertificate: func(raw [][]byte, _ [][]*x509.Certificate) error {
			if len(raw) == 0 || tlsid.Fingerprint(raw[0]) != f.fingerprint {
				return errors.New("admin: server certificate mismatch")
			}
			return nil
		},
	}
	conn, err := (&tls.Dialer{NetDialer: &net.Dialer{Timeout: 5 * time.Second}, Config: cfg}).Dial("tcp", f.localDialAddr)
	if err != nil {
		return nil, nil, nil, "", err
	}
	fr := wire.NewFrameReader(conn, wire.MaxFrame)
	fw := wire.NewFrameWriter(conn, wire.MaxFrame)
	if err := fw.Write(&wire.AdminAuth{Password: f.adminPass}); err != nil {
		_ = conn.Close()
		return nil, nil, nil, "", err
	}
	_ = conn.SetReadDeadline(time.Now().Add(5 * time.Second))
	env, err := fr.Read()
	_ = conn.SetReadDeadline(time.Time{})
	if err != nil {
		_ = conn.Close()
		return nil, nil, nil, "", err
	}
	ok, valid := env.(*wire.AdminAuthOK)
	if !valid {
		_ = conn.Close()
		return nil, nil, nil, "", fmt.Errorf("admin-auth failed: %+v", env)
	}
	fr.SetLimit(wire.MaxFrameAuth)
	fw.SetLimit(wire.MaxFrameAuth)
	return conn, fr, fw, ok.Token, nil
}

// AdminClientLimitsGet reads the fixture account's limits over a real remote-admin TLS stream.
func (f *Fixture) AdminClientLimitsGet() (admin.AccountView, error) {
	conn, fr, fw, token, err := f.dialAdmin()
	if err != nil {
		return admin.AccountView{}, err
	}
	defer func() { _ = conn.Close() }()

	if err := fw.Write(&wire.AdminRequest{ID: 1, Token: token, Op: admin.OpAccountList}); err != nil {
		return admin.AccountView{}, err
	}
	_ = conn.SetReadDeadline(time.Now().Add(5 * time.Second))
	env, err := fr.Read()
	_ = conn.SetReadDeadline(time.Time{})
	if err != nil {
		return admin.AccountView{}, err
	}
	rep, ok := env.(*wire.AdminReply)
	if !ok || !rep.OK {
		return admin.AccountView{}, fmt.Errorf("account.list failed: %+v", env)
	}
	var list []admin.AccountView
	if err := json.Unmarshal(rep.Data, &list); err != nil {
		return admin.AccountView{}, err
	}
	for _, a := range list {
		if strings.EqualFold(a.Login, f.login) {
			return a, nil
		}
	}
	return admin.AccountView{}, fmt.Errorf("account %q missing from account.list", f.login)
}

// AdminClientLimitsSet replaces or clears the fixture account's own limits over a real remote-admin TLS stream.
func (f *Fixture) AdminClientLimitsSet(lim *wire.AdminLimits) (admin.AccountView, error) {
	conn, fr, fw, token, err := f.dialAdmin()
	if err != nil {
		return admin.AccountView{}, err
	}
	defer func() { _ = conn.Close() }()

	if err := fw.Write(&wire.AdminRequest{
		ID:     1,
		Token:  token,
		Op:     admin.OpAccountLimits,
		Login:  f.login,
		Limits: lim,
	}); err != nil {
		return admin.AccountView{}, err
	}
	_ = conn.SetReadDeadline(time.Now().Add(5 * time.Second))
	env, err := fr.Read()
	_ = conn.SetReadDeadline(time.Time{})
	if err != nil {
		return admin.AccountView{}, err
	}
	rep, ok := env.(*wire.AdminReply)
	if !ok {
		return admin.AccountView{}, fmt.Errorf("account.limits unexpected reply: %+v", env)
	}
	if !rep.OK {
		return admin.AccountView{}, fmt.Errorf("account.limits refused %s: %s", rep.Code, rep.Error)
	}
	_ = conn.Close()
	return f.AdminClientLimitsGet()
}

// Reset restores faults, notes, files, limits, broadcasts, events, and optionally revokes non-peer devices.
func (f *Fixture) Reset(revokeOtherDevices bool) error {
	f.Faults.ClearState()
	f.Faults.ClearEvents()
	f.Faults.ResetPushStats()
	f.Peer.EndAllBroadcasts()
	f.Producer.RemoveAll()
	if _, err := f.Notes.Erase(f.login); err != nil {
		return err
	}
	if _, err := f.files.Erase(f.login); err != nil {
		return err
	}
	if err := f.Peer.ClearInbox(); err != nil {
		return err
	}
	if _, err := f.AdminClientLimitsSet(nil); err != nil {
		return err
	}
	if revokeOtherDevices {
		for _, d := range f.Accounts.Devices(f.login) {
			if d.ID != f.Peer.DeviceID {
				_, _ = f.Ops.RevokeDevice(f.login, d.ID)
			}
		}
	}
	return nil
}

// Close shuts down the peer, media servers, rendezvous server, logger, and disposable directory.
func (f *Fixture) Close() {
	if f.Producer != nil {
		f.Producer.Close()
	}
	if f.Peer != nil {
		f.Peer.Close()
	}
	if f.Media != nil {
		f.Media.Close()
	}
	if f.Server != nil {
		f.Server.Close()
	}
	if f.logger != nil {
		f.logger.Close()
	}
	if f.cleanupDir {
		_ = os.RemoveAll(f.dataDir)
	}
}
