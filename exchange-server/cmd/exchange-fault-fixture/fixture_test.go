package main

import (
	"bufio"
	"bytes"
	"crypto/tls"
	"crypto/x509"
	"encoding/json"
	"errors"
	"fmt"
	"io"
	"net"
	"net/http"
	"net/http/httptest"
	"slices"
	"strings"
	"testing"
	"time"

	"fms/exchange-server/internal/admin"
	"fms/exchange-server/internal/tlsid"
	"fms/exchange-server/internal/wire"
)

type testHarness struct {
	fix  *Fixture
	ctrl *httptest.Server
	info FixtureInfo
}

func startTestHarness(t *testing.T) *testHarness {
	t.Helper()
	fix, err := StartFixture(FixtureConfig{
		Listen:       "127.0.0.1:0",
		EmulatorHost: "127.0.0.1",
		Login:        "fixture",
	})
	if err != nil {
		t.Fatal(err)
	}
	ctrl := httptest.NewServer(NewControlHandler(fix, nil))
	fix.controlAddr = strings.TrimPrefix(ctrl.URL, "http://")
	t.Cleanup(func() {
		ctrl.Close()
		fix.Close()
	})
	return &testHarness{fix: fix, ctrl: ctrl, info: fix.Info()}
}

func (h *testHarness) postJSON(t *testing.T, path string, body any, dst any) int {
	t.Helper()
	var r io.Reader
	if body != nil {
		b, err := json.Marshal(body)
		if err != nil {
			t.Fatal(err)
		}
		r = bytes.NewReader(b)
	}
	resp, err := http.Post(h.ctrl.URL+path, "application/json", r)
	if err != nil {
		t.Fatal(err)
	}
	defer func() { _ = resp.Body.Close() }()
	if dst != nil {
		if err := json.NewDecoder(resp.Body).Decode(dst); err != nil {
			t.Fatal(err)
		}
	}
	return resp.StatusCode
}

func (h *testHarness) getJSON(t *testing.T, path string, dst any) int {
	t.Helper()
	resp, err := http.Get(h.ctrl.URL + path)
	if err != nil {
		t.Fatal(err)
	}
	defer func() { _ = resp.Body.Close() }()
	if dst != nil {
		if err := json.NewDecoder(resp.Body).Decode(dst); err != nil {
			t.Fatal(err)
		}
	}
	return resp.StatusCode
}

type simClient struct {
	conn net.Conn
	fr   *wire.FrameReader
	fw   *wire.FrameWriter
	id   string
	key  *DeviceKey
}

func enrollSimDevice(t *testing.T, h *testHarness, caps []string, roles []string) *simClient {
	t.Helper()
	key, err := GenerateDeviceKey()
	if err != nil {
		t.Fatal(err)
	}
	devID := wire.NewID()
	cfg := &tls.Config{
		InsecureSkipVerify: true,
		MinVersion:         tls.VersionTLS12,
		VerifyPeerCertificate: func(raw [][]byte, _ [][]*x509.Certificate) error {
			if len(raw) == 0 || tlsid.Fingerprint(raw[0]) != h.info.Fingerprint {
				return errors.New("pin mismatch")
			}
			return nil
		},
	}
	conn, err := (&tls.Dialer{NetDialer: &net.Dialer{Timeout: 5 * time.Second}, Config: cfg}).Dial("tcp", h.info.LocalDialAddr)
	if err != nil {
		t.Fatal(err)
	}
	t.Cleanup(func() { _ = conn.Close() })
	fr := wire.NewFrameReader(conn, wire.MaxFrame)
	fw := wire.NewFrameWriter(conn, wire.MaxFrame)
	if err := fw.Write(&wire.Enroll{
		Login: h.info.Login, Password: h.info.Password, DeviceID: devID,
		DeviceName: "Android Sim", Product: "fms-android", Roles: roles,
		Capabilities: caps, KeepaliveSeconds: 30, E2EKey: key.WireKey(),
	}); err != nil {
		t.Fatal(err)
	}
	env, err := fr.Read()
	if err != nil {
		t.Fatal(err)
	}
	if env.TypeName() != wire.TypeEnrolled {
		t.Fatalf("expected enrolled, got %+v", env)
	}
	fr.SetLimit(wire.MaxFrameAuth)
	fw.SetLimit(wire.MaxFrameAuth)
	if err := fw.Write(&wire.Keepalive{}); err != nil {
		t.Fatal(err)
	}
	_ = conn.SetReadDeadline(time.Now().Add(5 * time.Second))
	ka, err := fr.Read()
	_ = conn.SetReadDeadline(time.Time{})
	if err != nil || ka.TypeName() != wire.TypeKeepalive {
		t.Fatalf("control handshake failed: %v %+v", err, ka)
	}
	return &simClient{conn: conn, fr: fr, fw: fw, id: devID, key: key}
}

func (c *simClient) readNonHint(t *testing.T) wire.Envelope {
	t.Helper()
	_ = c.conn.SetReadDeadline(time.Now().Add(5 * time.Second))
	defer func() { _ = c.conn.SetReadDeadline(time.Time{}) }()
	for {
		env, err := c.fr.Read()
		if err != nil {
			t.Fatalf("read failed: %v", err)
		}
		if env.TypeName() == wire.TypeNotesChanged || env.TypeName() == wire.TypeChanged {
			continue
		}
		return env
	}
}

func TestItem1NotesFullPagingAfterPurgeAndInterruptions(t *testing.T) {
	h := startTestHarness(t)
	phone := enrollSimDevice(t, h, []string{wire.E2ECapability}, []string{wire.RoleNotes})

	var seedResp struct {
		OK            bool         `json:"ok"`
		NotesRevision int64        `json:"notesRevision"`
		Stored        []SeededNote `json:"stored"`
	}
	code := h.postJSON(t, "/notes/seed", map[string]any{"count": 4, "title": "Paged"}, &seedResp)
	if code != http.StatusOK || !seedResp.OK || len(seedResp.Stored) != 4 {
		t.Fatalf("seed failed: code=%d %+v", code, seedResp)
	}

	var purgeResp struct {
		OK            bool  `json:"ok"`
		Removed       int   `json:"removed"`
		NotesRevision int64 `json:"notesRevision"`
		NotesHorizon  int64 `json:"notesHorizon"`
	}
	code = h.postJSON(t, "/notes/purge", map[string]any{
		"noteIds":      []string{seedResp.Stored[3].NoteID},
		"raiseHorizon": true,
	}, &purgeResp)
	if code != http.StatusOK || purgeResp.Removed != 1 || purgeResp.NotesHorizon != 5 {
		t.Fatalf("purge failed: code=%d %+v", code, purgeResp)
	}

	// Arm page cap = 1 + one-shot stalled-empty on page 2.
	h.postJSON(t, "/faults", FaultState{
		NotesList: NotesListFaultConfig{MaxPerPage: 1, Mode: "stalled-empty", OnPage: 2, Remaining: 1},
	}, nil)

	zero := int64(0)
	if err := phone.fw.Write(&wire.NotesList{Since: &zero}); err != nil {
		t.Fatal(err)
	}
	ch1 := phone.readNonHint(t).(*wire.NotesChanges)
	if !ch1.Full || !ch1.More || len(ch1.Records) != 1 || ch1.Records[0].Revision != 1 || ch1.NotesHorizon != 5 {
		t.Fatalf("unexpected page 1: %+v", ch1)
	}

	// Continuation with full:true triggers stalled-empty on call 2.
	since := ch1.Records[0].Revision
	if err := phone.fw.Write(&wire.NotesList{Since: &since, Full: true}); err != nil {
		t.Fatal(err)
	}
	stalled := phone.readNonHint(t).(*wire.NotesChanges)
	if !stalled.More || len(stalled.Records) != 0 {
		t.Fatalf("expected stalled-empty on page 2, got %+v", stalled)
	}

	// Resume cleanly from revision 1 to completion across pages 2 and 3.
	var revs []int64
	revs = append(revs, ch1.Records[0].Revision)
	for {
		if err := phone.fw.Write(&wire.NotesList{Since: &since, Full: true}); err != nil {
			t.Fatal(err)
		}
		pg := phone.readNonHint(t).(*wire.NotesChanges)
		if !pg.Full || len(pg.Records) != 1 {
			t.Fatalf("unexpected continuation page: %+v", pg)
		}
		revs = append(revs, pg.Records[0].Revision)
		since = pg.Records[0].Revision
		if !pg.More {
			break
		}
	}
	if !slices.Equal(revs, []int64{1, 2, 3}) {
		t.Fatalf("expected revisions [1 2 3], got %v", revs)
	}

	// Also verify disconnect fault closes the stream cleanly.
	h.postJSON(t, "/faults", FaultState{
		NotesList: NotesListFaultConfig{MaxPerPage: 1, Mode: "disconnect", OnPage: 1, Remaining: 1},
	}, nil)
	if err := phone.fw.Write(&wire.NotesList{Since: &zero}); err != nil {
		t.Fatal(err)
	}
	_ = phone.conn.SetReadDeadline(time.Now().Add(3 * time.Second))
	if _, err := phone.fr.Read(); err == nil {
		t.Fatal("expected stream close on disconnect fault")
	}
}

func TestItem2NoteVanishBetweenPullAndPut(t *testing.T) {
	h := startTestHarness(t)
	phone := enrollSimDevice(t, h, []string{wire.E2ECapability}, []string{wire.RoleNotes})

	var seedResp struct {
		Stored []SeededNote `json:"stored"`
	}
	h.postJSON(t, "/notes/seed", map[string]any{"count": 1}, &seedResp)
	targetID := seedResp.Stored[0].NoteID
	rev := seedResp.Stored[0].Revision

	// Arm one-shot vanish fault so record disappears right when client puts an edit.
	h.postJSON(t, "/faults", FaultState{
		NotesPut: NotesPutFaultConfig{Mode: "vanish", NoteID: targetID, Remaining: 1},
	}, nil)

	box, err := SealBox(phone.id, phone.key, []Recipient{{DeviceID: phone.id, KEM: phone.key.KEM}}, "note:"+targetID, []byte(`{"text":"edited"}`))
	if err != nil {
		t.Fatal(err)
	}
	if err := phone.fw.Write(&wire.NotesPut{NoteID: targetID, BaseRevision: &rev, Sealed: box}); err != nil {
		t.Fatal(err)
	}
	ref := phone.readNonHint(t).(*wire.Refused)
	if ref.Reason != string(wire.ReasonNoteConflict) || ref.Current != nil {
		t.Fatalf("expected note-conflict without current, got %+v", ref)
	}
}

func TestItem3NoteCapacityRefusal(t *testing.T) {
	h := startTestHarness(t)
	phone := enrollSimDevice(t, h, []string{wire.E2ECapability}, []string{wire.RoleNotes})

	h.postJSON(t, "/faults", FaultState{
		NotesPut: NotesPutFaultConfig{Mode: "capacity", Remaining: 1},
	}, nil)

	const nid = "00000000-0000-4000-8000-000000000103"
	box, err := SealBox(phone.id, phone.key, []Recipient{{DeviceID: phone.id, KEM: phone.key.KEM}}, "note:"+nid, []byte(`{"text":"big"}`))
	if err != nil {
		t.Fatal(err)
	}
	zero := int64(0)
	if err := phone.fw.Write(&wire.NotesPut{NoteID: nid, BaseRevision: &zero, Sealed: box}); err != nil {
		t.Fatal(err)
	}
	ref := phone.readNonHint(t).(*wire.Refused)
	if ref.Reason != string(wire.ReasonCapacity) {
		t.Fatalf("expected capacity refusal, got %+v", ref)
	}

	// Stream stays open and second put succeeds normally.
	if err := phone.fw.Write(&wire.NotesPut{NoteID: nid, BaseRevision: &zero, Sealed: box}); err != nil {
		t.Fatal(err)
	}
	st := phone.readNonHint(t).(*wire.NotesStored)
	if st.NoteID != nid || st.Revision != 1 {
		t.Fatalf("expected stored rev 1, got %+v", st)
	}
}

func TestItem4AdminNotesLimitsPreservationIncludingZero(t *testing.T) {
	h := startTestHarness(t)

	var view admin.AccountView
	code := h.postJSON(t, "/admin/limits", map[string]any{
		"notesPerAccount": 0,
		"notesMaxBytes":   4096,
	}, &view)
	if code != http.StatusOK || view.Limits == nil || view.Limits.NotesPerAccount == nil || *view.Limits.NotesPerAccount != 0 || *view.Limits.NotesMaxBytes != 4096 {
		t.Fatalf("set limits failed: code=%d %+v", code, view)
	}

	// Simulate another admin client saving visible limits while preserving own notes limits.
	_, err := h.fix.AdminClientLimitsSet(&wire.AdminLimits{
		DevicesPerAccount: view.Limits.DevicesPerAccount,
		NotesPerAccount:   view.Limits.NotesPerAccount,
		NotesMaxBytes:     view.Limits.NotesMaxBytes,
	})
	if err != nil {
		t.Fatal(err)
	}

	var readBack admin.AccountView
	h.getJSON(t, "/admin/limits", &readBack)
	if readBack.Limits == nil || readBack.Limits.NotesPerAccount == nil || *readBack.Limits.NotesPerAccount != 0 || *readBack.Limits.NotesMaxBytes != 4096 {
		t.Fatalf("readBack lost zero/bytes limits: %+v", readBack.Limits)
	}
	if readBack.Effective.Notes != 0 || readBack.Effective.NotesBytes != 4096 {
		t.Fatalf("unexpected effective limits: %+v", readBack.Effective)
	}
}

func TestItem5RemoteCommandBadSealAndValidPair(t *testing.T) {
	h := startTestHarness(t)
	target := enrollSimDevice(t, h, []string{wire.E2ECapability, wire.CapabilityCommand}, []string{"receiver"})

	// Simulated Android target responder: attempts OpenBox and answers valid commands.
	errCh := make(chan error, 1)
	go func() {
		for i := 0; i < 2; i++ {
			var req *wire.CommandRequest
			_ = target.conn.SetReadDeadline(time.Now().Add(5 * time.Second))
			for {
				reqEnv, err := target.fr.Read()
				if err != nil {
					_ = target.conn.SetReadDeadline(time.Time{})
					errCh <- err
					return
				}
				if reqEnv.TypeName() == wire.TypeNotesChanged || reqEnv.TypeName() == wire.TypeChanged {
					continue
				}
				var ok bool
				req, ok = reqEnv.(*wire.CommandRequest)
				if !ok {
					_ = target.conn.SetReadDeadline(time.Time{})
					errCh <- fmt.Errorf("expected command-request, got %+v", reqEnv)
					return
				}
				break
			}
			_ = target.conn.SetReadDeadline(time.Time{})
			plain, openErr := OpenBox(req.Box, target.id, target.key.Priv, h.info.PeerE2EKey, "command:"+req.RequestID)
			var ansPayload []byte
			if openErr != nil {
				ansPayload = []byte(`{"v":1,"status":"refused","exit":1,"reason":"sealed-failed"}`)
			} else if len(plain) > 0 {
				ansPayload = []byte(`{"v":1,"status":"done","exit":0,"data":{"ok":true}}`)
			}
			ansBox, err := SealBox(target.id, target.key, []Recipient{{DeviceID: h.info.PeerDeviceID, KEM: h.info.PeerE2EKey}}, "command-result:"+req.RequestID, ansPayload)
			if err != nil {
				errCh <- err
				return
			}
			if err := target.fw.Write(&wire.CommandResult{
				ToDeviceID: req.FromDeviceID,
				RequestID:  req.RequestID,
				Box:        ansBox,
			}); err != nil {
				errCh <- err
				return
			}
		}
		errCh <- nil
	}()

	var pairResp struct {
		OK      bool              `json:"ok"`
		BadSeal CommandSendResult `json:"badSeal"`
		Valid   CommandSendResult `json:"valid"`
	}
	code := h.postJSON(t, "/command/send", map[string]any{
		"toDeviceId": target.id,
		"mode":       "pair",
	}, &pairResp)
	if err := <-errCh; err != nil {
		t.Fatal(err)
	}
	if code != http.StatusOK || !pairResp.OK {
		t.Fatalf("pair send failed: code=%d %+v", code, pairResp)
	}
	if !strings.Contains(string(pairResp.BadSeal.OpenedPayload), "sealed-failed") {
		t.Fatalf("expected sealed-failed on badSeal, got %s", pairResp.BadSeal.OpenedPayload)
	}
	if !strings.Contains(string(pairResp.Valid.OpenedPayload), `"status":"done"`) {
		t.Fatalf("expected done on valid command, got %s", pairResp.Valid.OpenedPayload)
	}
}

func TestItem6MixedUnlabelledBroadcastDescriptorAndMedia(t *testing.T) {
	h := startTestHarness(t)
	viewer := enrollSimDevice(t, h, []string{wire.E2ECapability}, []string{"resource-consumer"})

	var pubResp struct {
		OK          bool              `json:"ok"`
		BroadcastID string            `json:"broadcastId"`
		Endpoints   []json.RawMessage `json:"endpoints"`
	}
	code := h.postJSON(t, "/broadcast/publish", map[string]any{}, &pubResp)
	if code != http.StatusOK || !pubResp.OK || len(pubResp.Endpoints) != 4 {
		t.Fatalf("publish failed: code=%d %+v", code, pubResp)
	}

	if err := viewer.fw.Write(&wire.List{}); err != nil {
		t.Fatal(err)
	}
	dir := viewer.readNonHint(t).(*wire.Directory)
	if len(dir.Broadcasts) != 1 {
		t.Fatalf("expected 1 broadcast, got %d", len(dir.Broadcasts))
	}
	var parsed struct {
		BroadcastID string `json:"broadcastId"`
		Descriptor  struct {
			Endpoints []struct {
				Transport string          `json:"transport"`
				URL       string          `json:"url"`
				Seal      json.RawMessage `json:"seal"`
			} `json:"endpoints"`
		} `json:"descriptor"`
	}
	if err := json.Unmarshal(dir.Broadcasts[0], &parsed); err != nil {
		t.Fatal(err)
	}
	eps := parsed.Descriptor.Endpoints
	if len(eps) != 4 ||
		!strings.HasPrefix(eps[0].URL, "https://") || eps[0].Transport != "" ||
		!strings.HasPrefix(eps[1].URL, "http://") || len(eps[1].Seal) == 0 ||
		!strings.HasPrefix(eps[2].URL, "rtsp://") || eps[2].Transport != "" ||
		!strings.HasSuffix(eps[3].URL, "/fixture.aac") || eps[3].Transport != "" {
		t.Fatalf("unexpected mixed descriptor endpoints: %+v", eps)
	}

	// Probe RTSP responder (returns 503).
	rtspConn, err := net.DialTimeout("tcp", fmt.Sprintf("127.0.0.1:%d", h.info.MediaRTSPPort), 2*time.Second)
	if err != nil {
		t.Fatal(err)
	}
	_, _ = rtspConn.Write([]byte("DESCRIBE " + eps[2].URL + " RTSP/1.0\r\nCSeq: 7\r\n\r\n"))
	line, _ := bufio.NewReader(rtspConn).ReadString('\n')
	_ = rtspConn.Close()
	if !strings.Contains(line, "503") {
		t.Fatalf("expected RTSP 503, got %q", line)
	}

	// Probe HTTP AAC stream (starts with ADTS syncword 0xFF 0xF1).
	resp, err := http.Get(eps[3].URL)
	if err != nil {
		t.Fatal(err)
	}
	buf := make([]byte, 2)
	_, err = io.ReadFull(resp.Body, buf)
	_ = resp.Body.Close()
	if err != nil || buf[0] != 0xFF || buf[1] != 0xF1 {
		t.Fatalf("expected ADTS syncword FF F1, got %x err=%v", buf, err)
	}

	var evResp struct {
		Events []Event `json:"events"`
	}
	h.getJSON(t, "/events", &evResp)
	var gotRTSP, gotHTTP, gotTrap bool
	for _, ev := range evResp.Events {
		switch ev.Kind {
		case "media-rtsp-hit":
			gotRTSP = true
		case "media-http-hit":
			gotHTTP = true
		case "media-trap-hit":
			gotTrap = true
		}
	}
	if !gotRTSP || !gotHTTP || gotTrap {
		t.Fatalf("unexpected media hits rtsp=%v http=%v trap=%v", gotRTSP, gotHTTP, gotTrap)
	}

	h.postJSON(t, "/broadcast/end", map[string]any{"broadcastId": pubResp.BroadcastID}, nil)
}

func TestResetRestoresCleanDisposableAccount(t *testing.T) {
	h := startTestHarness(t)
	h.postJSON(t, "/faults", FaultState{NotesList: NotesListFaultConfig{MaxPerPage: 1, Mode: "refused"}}, nil)
	h.postJSON(t, "/notes/seed", map[string]any{"count": 2}, nil)
	h.postJSON(t, "/admin/limits", map[string]any{"notesPerAccount": 0}, nil)
	h.postJSON(t, "/broadcast/publish", map[string]any{}, nil)

	var resetResp struct {
		OK bool `json:"ok"`
	}
	if code := h.postJSON(t, "/reset", map[string]any{"revokeDevices": false}, &resetResp); code != http.StatusOK || !resetResp.OK {
		t.Fatalf("reset failed: %d", code)
	}
	var fs FaultState
	h.getJSON(t, "/faults", &fs)
	if fs.NotesList.Mode != "" || fs.NotesList.MaxPerPage != 0 || fs.NotesPut.Mode != "" || fs.DirectoryPush.Mode != "" {
		t.Fatalf("faults not cleared on reset: %+v", fs)
	}
	var notesView struct {
		NotesRevision int64             `json:"notesRevision"`
		Records       []json.RawMessage `json:"records"`
	}
	h.getJSON(t, "/notes", &notesView)
	if notesView.NotesRevision != 0 || len(notesView.Records) != 0 {
		t.Fatalf("notes not erased on reset: %+v", notesView)
	}
	var limView admin.AccountView
	h.getJSON(t, "/admin/limits", &limView)
	if limView.Limits != nil {
		t.Fatalf("own limits not cleared on reset: %+v", limView.Limits)
	}
}

func readChanged(t *testing.T, c *simClient) *wire.Changed {
	t.Helper()
	_ = c.conn.SetReadDeadline(time.Now().Add(5 * time.Second))
	defer func() { _ = c.conn.SetReadDeadline(time.Time{}) }()
	for {
		env, err := c.fr.Read()
		if err != nil {
			t.Fatalf("read changed failed: %v", err)
		}
		if ch, ok := env.(*wire.Changed); ok {
			return ch
		}
	}
}

func TestDirectoryPushDropAndLastRevisionReported(t *testing.T) {
	h := startTestHarness(t)
	phone := enrollSimDevice(t, h, []string{wire.E2ECapability}, []string{"resource-consumer"})
	player := enrollSimDevice(t, h, []string{wire.E2ECapability}, []string{"resource-consumer"})

	for _, c := range []*simClient{phone, player} {
		if err := c.fw.Write(&wire.Subscribe{}); err != nil {
			t.Fatal(err)
		}
		if err := c.fw.Write(&wire.List{}); err != nil {
			t.Fatal(err)
		}
		if _, ok := c.readNonHint(t).(*wire.Directory); !ok {
			t.Fatalf("expected initial directory snapshot")
		}
	}

	// Normal push updates lastSentRevision and lastSentByDevice for both subscribers.
	var pub1 struct {
		OK          bool   `json:"ok"`
		BroadcastID string `json:"broadcastId"`
	}
	if code := h.postJSON(t, "/broadcast/publish", map[string]any{"title": "Normal"}, &pub1); code != http.StatusOK || !pub1.OK {
		t.Fatalf("publish 1 failed: %d %+v", code, pub1)
	}
	chPhone1 := readChanged(t, phone)
	chPlayer1 := readChanged(t, player)
	if chPhone1.Revision != chPlayer1.Revision {
		t.Fatalf("revisions diverged: phone=%d player=%d", chPhone1.Revision, chPlayer1.Revision)
	}
	var snap1 DirectoryPushSnapshot
	h.getJSON(t, "/directory/push", &snap1)
	if snap1.LastSentRevision != chPhone1.Revision || snap1.LastSentByDevice[phone.id] != chPhone1.Revision {
		t.Fatalf("unexpected push snapshot after normal publish: %+v", snap1)
	}

	// Arm one-shot push drop for phone only: next publish drops for phone, delivers to player, then auto-clears.
	h.postJSON(t, "/faults", FaultState{
		DirectoryPush: DirectoryPushFaultConfig{Mode: "drop", DeviceID: phone.id, Remaining: 1},
	}, nil)
	var pub2 struct {
		OK          bool   `json:"ok"`
		BroadcastID string `json:"broadcastId"`
	}
	if code := h.postJSON(t, "/broadcast/publish", map[string]any{"title": "DroppedForPhone"}, &pub2); code != http.StatusOK || !pub2.OK {
		t.Fatalf("publish 2 failed: %d %+v", code, pub2)
	}
	chPlayer2 := readChanged(t, player)
	droppedRev := chPlayer2.Revision
	if droppedRev != chPhone1.Revision+1 {
		t.Fatalf("expected consecutive revision %d, got %d", chPhone1.Revision+1, droppedRev)
	}
	var snap2 DirectoryPushSnapshot
	h.getJSON(t, "/directory/push", &snap2)
	if snap2.LastSentByDevice[phone.id] != chPhone1.Revision || snap2.LastDroppedByDevice[phone.id] != droppedRev || snap2.LastDroppedRevision != droppedRev {
		t.Fatalf("unexpected push snapshot after single-device drop: %+v", snap2)
	}

	// Next change delivers to phone with a revision gap (droppedRev+1 vs last seen chPhone1.Revision).
	var pub3 struct {
		OK          bool   `json:"ok"`
		BroadcastID string `json:"broadcastId"`
	}
	if code := h.postJSON(t, "/broadcast/publish", map[string]any{"title": "AfterGap"}, &pub3); code != http.StatusOK || !pub3.OK {
		t.Fatalf("publish 3 failed: %d %+v", code, pub3)
	}
	chPhone3 := readChanged(t, phone)
	chPlayer3 := readChanged(t, player)
	if chPhone3.Revision != droppedRev+1 || chPlayer3.Revision != droppedRev+1 {
		t.Fatalf("expected revision %d after gap, got phone=%d player=%d", droppedRev+1, chPhone3.Revision, chPlayer3.Revision)
	}
	if chPhone3.Revision != chPhone1.Revision+2 {
		t.Fatalf("expected gap of 2 from %d, got %d", chPhone1.Revision, chPhone3.Revision)
	}

	// Phone recovers missed broadcast by requesting a full list.
	if err := phone.fw.Write(&wire.List{}); err != nil {
		t.Fatal(err)
	}
	dir := phone.readNonHint(t).(*wire.Directory)
	if len(dir.Broadcasts) != 3 {
		t.Fatalf("expected 3 broadcasts after relist, got %d", len(dir.Broadcasts))
	}

	// Arm one-shot whole-revision drop (empty deviceId): both subscribers miss the same revision, then receive the next.
	h.postJSON(t, "/faults", FaultState{
		DirectoryPush: DirectoryPushFaultConfig{Mode: "drop", Remaining: 1},
	}, nil)
	h.postJSON(t, "/broadcast/end", map[string]any{"broadcastId": pub1.BroadcastID}, nil)
	h.postJSON(t, "/broadcast/end", map[string]any{"broadcastId": pub2.BroadcastID}, nil)

	chPhoneAfterAll := readChanged(t, phone)
	chPlayerAfterAll := readChanged(t, player)
	if chPhoneAfterAll.Revision != chPhone3.Revision+2 || chPlayerAfterAll.Revision != chPlayer3.Revision+2 {
		t.Fatalf("expected both subscribers to skip one whole revision: phone=%d player=%d (prev %d)",
			chPhoneAfterAll.Revision, chPlayerAfterAll.Revision, chPhone3.Revision)
	}
	var snap3 DirectoryPushSnapshot
	h.getJSON(t, "/directory/push", &snap3)
	if snap3.LastDroppedRevision != chPhone3.Revision+1 || snap3.LastSentRevision != chPhoneAfterAll.Revision {
		t.Fatalf("unexpected push snapshot after whole-revision drop: %+v", snap3)
	}

	h.postJSON(t, "/broadcast/end", map[string]any{"broadcastId": pub3.BroadcastID}, nil)
}
