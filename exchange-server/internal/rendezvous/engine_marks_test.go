package rendezvous_test

import (
	"encoding/json"
	"os"
	"reflect"
	"slices"
	"testing"
	"time"

	"fms/exchange-server/internal/marks"
	"fms/exchange-server/internal/testkit"
	"fms/exchange-server/internal/wire"
)

// Ticket FMSWIN-1218: STREAM-MARKS-SYNC section 8. testdata/sza-stream-marks-v1 is the contract's vector file,
// copied byte for byte with its PROVENANCE.

type mkStep struct {
	Name   string         `json:"name"`
	Now    int64          `json:"now"`
	From   string         `json:"from"`
	Send   map[string]any `json:"send"`
	Answer map[string]any `json:"answer"`
	Closed bool           `json:"closed"`
	Told   struct {
		Devices []string       `json:"devices"`
		Frame   map[string]any `json:"frame"`
	} `json:"told"`
}

type mkVectors struct {
	Limit int64    `json:"marksBytesPerAccount"`
	Page  int      `json:"recordsPerAnswer"`
	Steps []mkStep `json:"steps"`
}

func mkOpts(clock *fakeClock, limit int64) testkit.Options {
	o := looseOpts("alice", "visitor")
	o.Sealed, o.Marks, o.StreamMarks = true, true, true
	o.Now = clock.Now
	p := testkit.TestParams()
	p.MarksMaxBytes = limit
	o.Params = &p
	return o
}

// mkAsMap is an envelope as the vectors write it: decoded JSON.
func mkAsMap(t *testing.T, e wire.Envelope) map[string]any {
	t.Helper()
	b, err := wire.Encode(e)
	if err != nil {
		t.Fatal(err)
	}
	var m map[string]any
	if err := json.Unmarshal(b, &m); err != nil {
		t.Fatal(err)
	}
	return m
}

func mkDevice(t *testing.T, env *testkit.Env, login string, roles ...string) (*testkit.Device, *testkit.Control) {
	t.Helper()
	return ntDeviceRoles(t, env, login, roles)
}

func mkRequest(t *testing.T, ctl *testkit.Control, raw string) wire.Envelope {
	t.Helper()
	if err := ctl.Conn.SendRaw(testkit.RawFrame(raw)); err != nil {
		t.Fatal(err)
	}
	ans, err := ctl.Await(3*time.Second, wire.TypeMarksStored, wire.TypeMarksChanges, wire.TypeRefused)
	if err != nil {
		t.Fatal(err)
	}
	return ans
}

func TestStreamMarksServerVectors(t *testing.T) {
	data, err := os.ReadFile("testdata/sza-stream-marks-v1/server.json")
	if err != nil {
		t.Fatal(err)
	}
	var v mkVectors
	if err := json.Unmarshal(data, &v); err != nil {
		t.Fatal(err)
	}
	clock := &fakeClock{t: time.UnixMilli(v.Steps[0].Now).UTC()}
	o := mkOpts(clock, v.Limit)
	o.MarksPageRecords = v.Page
	env := testkit.StartServer(t, o)

	devices := map[string]*testkit.Device{}
	controls := map[string]*testkit.Control{}
	for _, name := range []string{"phone", "pc", "watch"} {
		devices[name], controls[name] = mkDevice(t, env, "alice", wire.RoleStreamMarks)
	}
	devices["clipboard"], controls["clipboard"] = mkDevice(t, env, "alice", "clipboard")
	devices["guest"], controls["guest"] = mkDevice(t, env, "visitor", wire.RoleStreamMarks)
	if _, err := env.Ops.SetKind("visitor", "guest"); err != nil {
		t.Fatal(err)
	}

	for _, s := range v.Steps {
		clock.Add(time.UnixMilli(s.Now).Sub(clock.Now()))
		ctl := controls[s.From]
		raw, err := json.Marshal(s.Send)
		if err != nil {
			t.Fatal(err)
		}
		if s.Closed {
			if err := ctl.Conn.SendRaw(testkit.RawFrame(string(raw))); err != nil {
				t.Fatal(err)
			}
			select {
			case <-ctl.Closed():
			case <-time.After(3 * time.Second):
				t.Fatalf("%s: the stream must be closed", s.Name)
			}
			if ans, err := ctl.Await(0, wire.TypeRefused, wire.TypeMarksStored, wire.TypeMarksChanges); err == nil {
				t.Fatalf("%s: closed with no answer, got %s", s.Name, ans.TypeName())
			}
			if controls[s.From], err = devices[s.From].OnlineQuietly(); err != nil {
				t.Fatal(err)
			}
			continue
		}
		got := mkAsMap(t, mkRequest(t, ctl, string(raw)))
		if records, ok := s.Answer["records"].([]any); ok {
			for _, r := range records {
				rec := r.(map[string]any)
				if d := devices[rec["deviceId"].(string)]; d != nil {
					rec["deviceId"] = d.ID
				}
			}
		}
		if !reflect.DeepEqual(got, s.Answer) {
			t.Fatalf("%s: answer\n got %v\nwant %v", s.Name, got, s.Answer)
		}
		for name, other := range controls {
			wait := 30 * time.Millisecond
			told := slices.Contains(s.Told.Devices, name)
			if told {
				wait = 3 * time.Second
			}
			frame, err := other.Await(wait, wire.TypeMarksChanged)
			if told != (err == nil) {
				t.Fatalf("%s: %s told=%v, want %v", s.Name, name, err == nil, told)
			}
			if told && !reflect.DeepEqual(mkAsMap(t, frame), s.Told.Frame) {
				t.Fatalf("%s: %s got another frame", s.Name, name)
			}
		}
	}
}

const mkBox = `{"ct":"kept"}`

func mkPut(part int) string {
	b, _ := json.Marshal(part)
	return ntRaw(wire.TypeMarksPut, `,"part":`+string(b)+`,"sealed":`+mkBox)
}

func mkListed(t *testing.T, ctl *testkit.Control) *wire.MarksChanges {
	t.Helper()
	ans, ok := mkRequest(t, ctl, ntRaw(wire.TypeMarksList, `,"since":0`)).(*wire.MarksChanges)
	if !ok {
		t.Fatal("not a marks_changes")
	}
	return ans
}

func TestStreamMarksSurviveARestartAndAreErasedWithDeviceAndAccount(t *testing.T) {
	clock := newClock()
	env := testkit.StartServer(t, mkOpts(clock, 1<<20))
	phone, c1 := mkDevice(t, env, "alice", wire.RoleStreamMarks)
	pc, c2 := mkDevice(t, env, "alice", wire.RoleStreamMarks)
	mkRequest(t, c1, mkPut(0))
	mkRequest(t, c2, mkPut(3))
	env.Stop()

	again := mkOpts(clock, 1<<20)
	again.DataDir = env.DataDir
	env2 := testkit.StartServer(t, again)
	phone.Rebind(env2)
	ctl, err := phone.OnlineQuietly()
	if err != nil {
		t.Fatal(err)
	}
	got := mkListed(t, ctl)
	if got.MarksRevision != 2 || len(got.Records) != 2 || string(got.Records[0].Sealed) != mkBox {
		t.Fatalf("after a restart: revision %d, %d records", got.MarksRevision, len(got.Records))
	}

	if found, err := env2.Ops.RevokeDevice("alice", pc.ID); err != nil || !found {
		t.Fatalf("revoke: %v %v", found, err)
	}
	if got = mkListed(t, ctl); len(got.Records) != 1 || got.Records[0].DeviceID != phone.ID || got.MarksRevision != 2 {
		t.Fatalf("after a revoke: %d records, revision %d", len(got.Records), got.MarksRevision)
	}
	if err := env2.Ops.RemoveAccount("alice"); err != nil {
		t.Fatal(err)
	}
	store, err := marks.Open(env2.DataDir, nil)
	if err != nil {
		t.Fatal(err)
	}
	if revision, records := store.List("alice", 0); revision != 0 || len(records) != 0 {
		t.Fatalf("after the account: revision %d, %d records", revision, len(records))
	}
}

func TestStreamMarksWithTheLimitZeroStoreNothing(t *testing.T) {
	env := testkit.StartServer(t, mkOpts(newClock(), 0))
	_, ctl := mkDevice(t, env, "alice", wire.RoleStreamMarks)
	ntRefused(t, mkRequest(t, ctl, mkPut(0)), wire.ReasonLimitReached)
	if _, err := os.Stat(env.DataDir + "/" + marks.File); !os.IsNotExist(err) {
		t.Fatalf("a store file was written: %v", err)
	}
	// a delete is never refused for a limit
	if _, ok := mkRequest(t, ctl, ntRaw(wire.TypeMarksPut, `,"part":0,"deleted":true`)).(*wire.MarksStored); !ok {
		t.Fatal("a delete was refused")
	}
}

func TestStreamMarksAreNotListedUntilSwitchedOn(t *testing.T) {
	o := mkOpts(newClock(), 1<<20)
	o.StreamMarks = false
	env := testkit.StartServer(t, o)
	d := env.NewDevice("alice")
	d.Roles = []string{wire.RoleStreamMarks}
	if slices.Contains(mustEnroll(t, d).Features, wire.FeatureStreamMarks) {
		t.Fatal("stream-marks is listed")
	}
	ctl, err := d.OnlineQuietly()
	if err != nil {
		t.Fatal(err)
	}
	if err := ctl.Conn.SendRaw(testkit.RawFrame(mkPut(0))); err != nil {
		t.Fatal(err)
	}
	if ans, err := ctl.Await(100*time.Millisecond, wire.TypeMarksStored, wire.TypeRefused); err == nil {
		t.Fatalf("an unlisted feature answered %s", ans.TypeName())
	}
}
