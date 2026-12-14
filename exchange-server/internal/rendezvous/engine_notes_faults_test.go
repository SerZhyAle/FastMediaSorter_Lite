package rendezvous_test

import (
	"crypto/tls"
	"encoding/binary"
	"encoding/json"
	"io"
	"net"
	"path/filepath"
	"sync"
	"testing"
	"time"

	"fms/exchange-server/internal/accounts"
	"fms/exchange-server/internal/directory"
	"fms/exchange-server/internal/limits"
	"fms/exchange-server/internal/logx"
	"fms/exchange-server/internal/notes"
	"fms/exchange-server/internal/rendezvous"
	"fms/exchange-server/internal/testkit"
	"fms/exchange-server/internal/tlsid"
	"fms/exchange-server/internal/wire"
)

type stubNotesFaultHooks struct {
	mu      sync.Mutex
	pageCap int
	onList  func(cs *rendezvous.ControlStream, sess *rendezvous.Session, req *wire.NotesList, page []wire.NoteRecord, more, full bool, revision, horizon int64) (bool, bool)
	onPut   func(cs *rendezvous.ControlStream, sess *rendezvous.Session, req *wire.NotesPut) (bool, bool)
}

func (s *stubNotesFaultHooks) NotesListPageCap(string) int {
	s.mu.Lock()
	defer s.mu.Unlock()
	return s.pageCap
}

func (s *stubNotesFaultHooks) BeforeNotesList(cs *rendezvous.ControlStream, sess *rendezvous.Session, req *wire.NotesList, page []wire.NoteRecord, more, full bool, revision, horizon int64) (bool, bool) {
	s.mu.Lock()
	fn := s.onList
	s.mu.Unlock()
	if fn != nil {
		return fn(cs, sess, req, page, more, full, revision, horizon)
	}
	return false, true
}

func (s *stubNotesFaultHooks) BeforeNotesPut(cs *rendezvous.ControlStream, sess *rendezvous.Session, req *wire.NotesPut) (bool, bool) {
	s.mu.Lock()
	fn := s.onPut
	s.mu.Unlock()
	if fn != nil {
		return fn(cs, sess, req)
	}
	return false, true
}

type faultServerEnv struct {
	addr        string
	fingerprint string
	notes       *notes.Store
	hooks       *stubNotesFaultHooks
}

func startFaultNotesServer(t *testing.T, hooks *stubNotesFaultHooks) *faultServerEnv {
	t.Helper()
	dir := t.TempDir()
	id, err := tlsid.LoadOrCreate(filepath.Join(dir, "tls", "cert.pem"), filepath.Join(dir, "tls", "key.pem"), nil)
	if err != nil {
		t.Fatal(err)
	}
	p := testkit.TestParams()
	policy := p.Policy()
	acctStore, err := accounts.Open(accounts.Options{
		Dir: dir, Params: testkit.Cheap(), DevicesPerAccount: p.DevicesPerAccount,
		CodesPerAccount: p.CodesPerAccount, PaceInterval: -1, Policy: &policy,
	})
	if err != nil {
		t.Fatal(err)
	}
	if _, err := acctStore.AddAccount("alice", testkit.TestPassword); err != nil {
		t.Fatal(err)
	}
	dirStore := directory.New(directory.Options{
		Dir:  dir,
		Caps: directory.Caps{ResourcesPerAccount: p.ResourcesPerAccount, BroadcastsPerAccount: p.BroadcastsPerAccount, BroadcastsPerDevice: p.BroadcastsPerDevice},
	})
	noteStore, err := notes.Open(dir, nil)
	if err != nil {
		t.Fatal(err)
	}
	lim := limits.NewLimiter(*loose(), nil)
	loginLim := limits.NewLimiter(*loose(), nil)
	verifier := limits.NewVerifier(nil, 2, 2*time.Second)
	logger := logx.NewCapture()
	var faults rendezvous.FaultHooks
	if hooks != nil {
		faults = hooks
	}
	eng := rendezvous.NewEngine(rendezvous.EngineConfig{
		Params: p, Accounts: acctStore, Dir: dirStore, Verifier: verifier,
		Limiter: lim, LoginLimiter: loginLim, Log: logger.Logger,
		Features: rendezvous.Features{Sealed: true},
		Notes:    noteStore, Faults: faults,
	})
	ln, err := net.Listen("tcp", "127.0.0.1:0")
	if err != nil {
		t.Fatal(err)
	}
	srv := rendezvous.New(rendezvous.Config{
		Params: p, TLS: &tls.Config{Certificates: []tls.Certificate{id.Cert}, MinVersion: tls.VersionTLS12},
		Limiter: lim, PreAuth: limits.NewPreAuth(16), Backend: eng, Log: logger.Logger,
		LeafFingerprint: id.Fingerprint, Ops: eng.Ops(), Verifier: verifier, AdminPacer: acctStore.Pacer(),
	})
	go func() { _ = srv.Serve(ln) }()
	t.Cleanup(srv.Close)
	return &faultServerEnv{addr: ln.Addr().String(), fingerprint: id.Fingerprint, notes: noteStore, hooks: hooks}
}

func enrollNotesClient(t *testing.T, env *faultServerEnv) *testkit.Conn {
	t.Helper()
	c, err := testkit.DialTLS(env.addr, env.fingerprint)
	if err != nil {
		t.Fatal(err)
	}
	t.Cleanup(func() { _ = c.Close() })
	if err := c.Send(&wire.Enroll{
		Login: "alice", Password: testkit.TestPassword, DeviceID: wire.NewID(),
		DeviceName: "test", Product: "fms-android", Roles: []string{wire.RoleNotes},
		Capabilities: []string{wire.E2ECapability}, KeepaliveSeconds: 30,
		E2EKey: &wire.E2EKey{V: 1, KEM: "BMHBNOi24fTvs6FVK82lwF9b1Kmd1yjW_czRpmXYba0FIgE5tdQz6-ECIg4o1ZsDxuymoQC3aCvBDvmY6UO4iZw"},
	}); err != nil {
		t.Fatal(err)
	}
	reply, err := c.Recv(3 * time.Second)
	if err != nil {
		t.Fatal(err)
	}
	if reply.TypeName() != wire.TypeEnrolled {
		t.Fatalf("expected enrolled, got %+v", reply)
	}
	c.Authenticated()
	return c
}

func TestFaultHooksNilPreservesNormalNotesBehavior(t *testing.T) {
	env := startFaultNotesServer(t, nil)
	c := enrollNotesClient(t, env)
	zero := int64(0)
	if err := c.Send(&wire.NotesPut{NoteID: ntA, BaseRevision: &zero, Sealed: ntBox("normal")}); err != nil {
		t.Fatal(err)
	}
	ans, err := c.Recv(3 * time.Second)
	if err != nil || ans.TypeName() != wire.TypeNotesStored {
		t.Fatalf("put: %v %+v", err, ans)
	}
	if err := c.Send(&wire.NotesList{Since: &zero}); err != nil {
		t.Fatal(err)
	}
	ans, err = c.Recv(3 * time.Second)
	if err != nil {
		t.Fatal(err)
	}
	ch := ans.(*wire.NotesChanges)
	if len(ch.Records) != 1 || ch.More || ch.Full {
		t.Fatalf("unexpected changes: %+v", ch)
	}
}

func TestFaultHooksPageCapAndFaultInjections(t *testing.T) {
	hooks := &stubNotesFaultHooks{pageCap: 1}
	env := startFaultNotesServer(t, hooks)
	c := enrollNotesClient(t, env)
	zero := int64(0)
	for _, id := range []string{ntA, ntB, ntC} {
		if err := c.Send(&wire.NotesPut{NoteID: id, BaseRevision: &zero, Sealed: ntBox("p")}); err != nil {
			t.Fatal(err)
		}
		if ans, err := c.Recv(3 * time.Second); err != nil || ans.TypeName() != wire.TypeNotesStored {
			t.Fatalf("put %s: %v %+v", id, err, ans)
		}
	}

	// PageCap=1 splits 3 small notes across 3 pages.
	var gotRevs []int64
	since := int64(0)
	for {
		if err := c.Send(&wire.NotesList{Since: &since}); err != nil {
			t.Fatal(err)
		}
		ans, err := c.Recv(3 * time.Second)
		if err != nil {
			t.Fatal(err)
		}
		ch := ans.(*wire.NotesChanges)
		if len(ch.Records) != 1 {
			t.Fatalf("expected 1 record per page, got %d", len(ch.Records))
		}
		gotRevs = append(gotRevs, ch.Records[0].Revision)
		since = ch.Records[0].Revision
		if !ch.More {
			break
		}
	}
	if len(gotRevs) != 3 || gotRevs[0] != 1 || gotRevs[1] != 2 || gotRevs[2] != 3 {
		t.Fatalf("unexpected page revisions: %v", gotRevs)
	}

	// BeforeNotesPut can inject capacity refusal while keeping the stream open and store untouched.
	hooks.mu.Lock()
	hooks.onPut = func(cs *rendezvous.ControlStream, _ *rendezvous.Session, _ *wire.NotesPut) (bool, bool) {
		return true, cs.Send(wire.Refuse(wire.ReasonCapacity)) == nil
	}
	hooks.mu.Unlock()
	if err := c.Send(&wire.NotesPut{NoteID: ntD, BaseRevision: &zero, Sealed: ntBox("cap")}); err != nil {
		t.Fatal(err)
	}
	ans, err := c.Recv(3 * time.Second)
	if err != nil {
		t.Fatal(err)
	}
	ref, ok := ans.(*wire.Refused)
	if !ok || ref.Reason != string(wire.ReasonCapacity) {
		t.Fatalf("expected capacity refusal, got %+v", ans)
	}
	if _, _, count := env.notes.State("alice"); count != 3 {
		t.Fatalf("capacity refusal mutated store count: %d", count)
	}

	// BeforeNotesList: stalled-empty, refused, malformed, disconnect.
	hooks.mu.Lock()
	hooks.onList = func(cs *rendezvous.ControlStream, _ *rendezvous.Session, req *wire.NotesList, _ []wire.NoteRecord, _, full bool, rev, hor int64) (bool, bool) {
		return true, cs.Send(&wire.NotesChanges{NotesRevision: rev, NotesHorizon: hor, Records: []wire.NoteRecord{}, More: true, Full: full}) == nil
	}
	hooks.mu.Unlock()
	if err := c.Send(&wire.NotesList{Since: &zero}); err != nil {
		t.Fatal(err)
	}
	if ans, err := c.Recv(3 * time.Second); err != nil {
		t.Fatal(err)
	} else if ch := ans.(*wire.NotesChanges); !ch.More || len(ch.Records) != 0 {
		t.Fatalf("expected stalled-empty, got %+v", ch)
	}

	hooks.mu.Lock()
	hooks.onList = func(cs *rendezvous.ControlStream, _ *rendezvous.Session, _ *wire.NotesList, _ []wire.NoteRecord, _, _ bool, _, _ int64) (bool, bool) {
		return true, cs.Send(wire.Refuse(wire.ReasonUnavailable)) == nil
	}
	hooks.mu.Unlock()
	if err := c.Send(&wire.NotesList{Since: &zero}); err != nil {
		t.Fatal(err)
	}
	if ans, err := c.Recv(3 * time.Second); err != nil {
		t.Fatal(err)
	} else if ref, ok := ans.(*wire.Refused); !ok || ref.Reason != string(wire.ReasonUnavailable) {
		t.Fatalf("expected unavailable refusal, got %+v", ans)
	}

	hooks.mu.Lock()
	hooks.onList = func(cs *rendezvous.ControlStream, _ *rendezvous.Session, _ *wire.NotesList, _ []wire.NoteRecord, _, _ bool, rev, hor int64) (bool, bool) {
		body, _ := json.Marshal(map[string]any{
			"schemaVersion": wire.SchemaVersion,
			"type":          wire.TypeNotesChanges,
			"notesRevision": rev,
			"notesHorizon":  hor,
			"records":       "malformed",
			"more":          false,
			"full":          true,
		})
		frame := make([]byte, 4+len(body))
		binary.BigEndian.PutUint32(frame, uint32(len(body)))
		copy(frame[4:], body)
		return true, cs.SendFrame(frame) == nil
	}
	hooks.mu.Unlock()
	if err := c.Send(&wire.NotesList{Since: &zero}); err != nil {
		t.Fatal(err)
	}
	if _, err := c.Recv(3 * time.Second); err == nil {
		t.Fatal("expected malformed frame error on client Recv")
	}

	// New connection for disconnect test.
	c2 := enrollNotesClient(t, env)
	hooks.mu.Lock()
	hooks.onList = func(cs *rendezvous.ControlStream, _ *rendezvous.Session, _ *wire.NotesList, _ []wire.NoteRecord, _, _ bool, _, _ int64) (bool, bool) {
		cs.Close()
		return true, false
	}
	hooks.mu.Unlock()
	if err := c2.Send(&wire.NotesList{Since: &zero}); err != nil {
		t.Fatal(err)
	}
	if _, err := c2.Recv(3 * time.Second); err != io.EOF && err == nil {
		t.Fatal("expected stream close on disconnect fault")
	}
}
