package rendezvous_test

import (
	"bytes"
	"crypto/tls"
	"errors"
	"net"
	"os"
	"path/filepath"
	"strings"
	"sync"
	"sync/atomic"
	"testing"
	"time"

	"fms/exchange-server/internal/accounts"
	"fms/exchange-server/internal/admin"
	"fms/exchange-server/internal/directory"
	"fms/exchange-server/internal/notes"
	"fms/exchange-server/internal/settings"
	"fms/exchange-server/internal/testkit"
	"fms/exchange-server/internal/wire"
)

func TestAccountRemovalRefusesFailedWritesAndRecoversAfterRestart(t *testing.T) {
	for _, fault := range []string{
		"intent", "directory", "settings", "notes", "devices", "grants", "invitations", "commit",
	} {
		t.Run(fault, func(t *testing.T) {
			var armed atomic.Bool
			opt := noAccounts(func(o *testkit.Options) {
				o.Logins = []string{"keeper"}
				o.Settings, o.Notes = true, true
				o.AccountsWriteTemp = func(path string, data []byte, mode os.FileMode) error {
					file := filepath.Base(path)
					isIntent := bytes.Contains(data, []byte(`"pendingRemovals"`))
					blocked := file == accounts.AccountsFile+".tmp" &&
						((fault == "intent" && isIntent) || (fault == "commit" && !isIntent))
					blocked = blocked || file == fault+".json.tmp"
					if armed.Load() && blocked {
						return errors.New("injected account deletion write failure")
					}
					return os.WriteFile(path, data, mode)
				}
			})
			env := testkit.StartServer(t, opt)
			invitation := mustInvite(t, env, accounts.KindMember)
			holder := env.NewDevice("alice")
			reply, err := holder.Register(invitation, "", "alice", testkit.TestPassword)
			if _, ok := reply.(*wire.Enrolled); err != nil || !ok {
				t.Fatalf("register: %T, %v", reply, err)
			}
			sibling := env.NewDevice("alice")
			mustEnroll(t, sibling)
			producer := startProducer(t, env, "alice")
			resourceID, _, reply, err := producer.PublishShare(false, nil)
			if _, ok := reply.(*wire.Published); err != nil || !ok {
				t.Fatalf("publish: %T, %v", reply, err)
			}
			if _, _, err := env.Ops.AddAccountKind("guest1", testkit.TestPassword, accounts.KindGuest); err != nil {
				t.Fatal(err)
			}
			if err := env.Accounts.AddGrant("alice", resourceID, accounts.GrantResource, "guest1"); err != nil {
				t.Fatal(err)
			}
			if err := env.Dir.Flush(); err != nil {
				t.Fatal(err)
			}
			if _, err := env.Settings.Save("alice", "fms-windows", 1, stdPayload); err != nil {
				t.Fatal(err)
			}
			if _, err := env.Notes.Put("alice", holder.ID, wire.NewID(), 0, true, nil, 0); err != nil {
				t.Fatal(err)
			}

			var obstacle string
			switch fault {
			case "directory", "settings", "notes":
				obstacle = filepath.Join(env.DataDir, fault+".json.tmp")
				if err := os.Mkdir(obstacle, 0o700); err != nil {
					t.Fatal(err)
				}
			}
			armed.Store(true)
			reply, err = holder.Control().Request(&wire.AccountDelete{Password: testkit.TestPassword}, 5*time.Second, wire.TypeAccountDeleted, wire.TypeRefused)
			if err != nil {
				t.Fatal(err)
			}
			refusedWith(t, reply, wire.ReasonUnavailable)
			if removalLogHas(env, "account-deleted") || removalLogHas(env, "account-removed") ||
				!removalLogHas(env, "account-delete-failed") {
				t.Fatalf("misleading deletion log: %v", env.Log.Lines())
			}
			reopened, err := accounts.Open(accounts.Options{Dir: env.DataDir, Params: testkit.Cheap()})
			if err != nil {
				t.Fatal(err)
			}
			if fault == "intent" {
				if !reopened.VerifyPassword("alice", testkit.TestPassword) ||
					len(reopened.PendingRemovals()) != 0 || env.Settings.Count() != 1 || env.Notes.Count() != 1 {
					t.Fatal("failed intent changed the account or its dependent stores")
				}
				return
			}
			if pending := reopened.PendingRemovals(); len(pending) != 1 || pending[0] != "alice" {
				t.Fatalf("pending on disk: %v", pending)
			}
			if reopened.VerifyPassword("alice", testkit.TestPassword) {
				t.Fatal("pending credentials were accepted by the reopened store")
			}
			if _, state := reopened.Hello(sibling.ID, sibling.Token); state != accounts.HelloBad {
				t.Fatalf("pending device token was accepted: %v", state)
			}
			if _, err := env.Ops.AddAccount("alice", testkit.TestPassword); !errors.Is(err, accounts.ErrExists) {
				t.Fatalf("pending login was not reserved: %v", err)
			}
			if obstacle != "" {
				if err := os.Remove(obstacle); err != nil {
					t.Fatal(err)
				}
			}
			env.Stop()
			opt.DataDir = env.DataDir
			opt.AccountsWriteTemp = nil
			restarted := testkit.StartServer(t, opt)
			if restarted.Accounts.Exists("alice") || !restarted.Accounts.Exists("keeper") ||
				len(restarted.Accounts.PendingRemovals()) != 0 || restarted.Settings.Count() != 0 || restarted.Notes.Count() != 0 {
				t.Fatal("restart did not finish the pending deletion")
			}
			assertAccountErasedOnDisk(t, restarted.DataDir, "alice",
				accounts.AccountsFile, accounts.DevicesFile, accounts.GrantsFile, accounts.InvitationsFile,
				directory.File, settings.File, notes.File)
			if _, err := restarted.Ops.AddAccount("alice", testkit.TestPassword); err != nil {
				t.Fatalf("recovered login could not be reused: %v", err)
			}
		})
	}
}

func TestAccountRemovalSendsSuccessAfterCommitOrRecordsDeliveryFailure(t *testing.T) {
	for _, dropClient := range []bool{false, true} {
		name := "reply"
		if dropClient {
			name = "disconnected"
		}
		t.Run(name, func(t *testing.T) {
			var armed atomic.Bool
			atCommit, finish := make(chan struct{}), make(chan struct{})
			unblock := sync.OnceFunc(func() { close(finish) })
			opt := noAccounts(func(o *testkit.Options) {
				o.Logins = []string{"alice", "keeper"}
				o.AccountsWriteTemp = func(path string, data []byte, mode os.FileMode) error {
					if filepath.Base(path) == accounts.AccountsFile+".tmp" &&
						!bytes.Contains(data, []byte(`"pendingRemovals"`)) && armed.CompareAndSwap(true, false) {
						close(atCommit)
						<-finish
					}
					return os.WriteFile(path, data, mode)
				}
			})
			env := testkit.StartServer(t, opt)
			defer unblock()
			holder, sibling := env.NewDevice("alice"), env.NewDevice("alice")
			mustEnroll(t, holder)
			mustEnroll(t, sibling)
			armed.Store(true)
			ctl := holder.Control()
			if err := ctl.Send(&wire.AccountDelete{Password: testkit.TestPassword}); err != nil {
				t.Fatal(err)
			}
			waitRemovalSignal(t, atCommit, "final store write")
			waitRemovalSignal(t, sibling.Control().Closed(), "sibling stream close")
			if reply, err := ctl.Await(50*time.Millisecond, wire.TypeAccountDeleted, wire.TypeRefused); err == nil ||
				!strings.Contains(err.Error(), "within") {
				t.Fatalf("request stream ended or answered before commit: %T, %v", reply, err)
			}
			concurrent := make(chan admin.Response, 1)
			go func() {
				concurrent <- env.Ops.Handle(admin.Request{
					Op: admin.OpAccountPasswd, Login: "alice", Password: testkit.TestPassword,
				})
			}()
			select {
			case <-concurrent:
				t.Fatal("concurrent account request crossed the final store write")
			case <-time.After(50 * time.Millisecond):
			}
			if dropClient {
				conn := ctl.Conn.Conn.(*tls.Conn).NetConn().(*net.TCPConn)
				if err := conn.SetLinger(0); err != nil {
					t.Fatal(err)
				}
				if err := conn.Close(); err != nil {
					t.Fatal(err)
				}
				waitRemovalSignal(t, ctl.Closed(), "requesting client reset")
			}
			unblock()
			select {
			case response := <-concurrent:
				if response.OK || response.Code != admin.CodeNoAccount {
					t.Fatalf("password reset crossed deletion: %+v", response)
				}
			case <-time.After(3 * time.Second):
				t.Fatal("concurrent account request did not finish")
			}
			if dropClient {
				deadline := time.Now().Add(3 * time.Second)
				for !removalLogHas(env, "account-delete-response-failed") && time.Now().Before(deadline) {
					time.Sleep(time.Millisecond)
				}
				if !removalLogHas(env, "account-delete-response-failed") || removalLogHas(env, "account-deleted") {
					t.Fatalf("unexpected delivery log: %v", env.Log.Lines())
				}
			} else {
				reply, err := ctl.Await(3*time.Second, wire.TypeAccountDeleted, wire.TypeRefused)
				if _, ok := reply.(*wire.AccountDeleted); err != nil || !ok {
					t.Fatalf("reply after commit: %T, %v", reply, err)
				}
				waitRemovalSignal(t, ctl.Closed(), "requesting stream close")
			}
			assertAccountErasedOnDisk(t, env.DataDir, "alice", accounts.AccountsFile, accounts.DevicesFile, directory.File)
			if _, err := env.Ops.AddAccount("alice", testkit.TestPassword); err != nil {
				t.Fatalf("completed login could not be reused: %v", err)
			}
		})
	}
}

func waitRemovalSignal(t *testing.T, ch <-chan struct{}, description string) {
	t.Helper()
	select {
	case <-ch:
	case <-time.After(3 * time.Second):
		t.Fatalf("timed out waiting for %s", description)
	}
}

func removalLogHas(env *testkit.Env, event string) bool {
	for _, line := range env.Log.Lines() {
		if strings.Contains(line, "\t"+event+"\t") {
			return true
		}
	}
	return false
}

func assertAccountErasedOnDisk(t *testing.T, dataDir, login string, files ...string) {
	t.Helper()
	for _, file := range files {
		data, err := os.ReadFile(filepath.Join(dataDir, file))
		if err != nil {
			t.Fatal(err)
		}
		if bytes.Contains(data, []byte(`"`+login+`"`)) || bytes.Contains(data, []byte(`"pendingRemovals"`)) {
			t.Fatalf("%s still contains the removed account", file)
		}
	}
}
