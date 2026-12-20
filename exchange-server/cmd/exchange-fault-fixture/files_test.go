package main

import (
	"bytes"
	"net/http"
	"os"
	"path/filepath"
	"slices"
	"testing"
	"time"

	"fms/exchange-server/internal/wire"
)

// startFileDevice enrolls one more device with `file-inbox`: the same client code as the peer, its own key and inbox.
func startFileDevice(t *testing.T, h *testHarness) *PeerClient {
	t.Helper()
	keyOf := func(deviceID string) string {
		for _, d := range h.fix.Devices() {
			if d.DeviceID == deviceID {
				return d.E2EKey
			}
		}
		return ""
	}
	dev, err := ConnectPeer(h.info.LocalDialAddr, h.info.Fingerprint, h.info.Login, h.info.Password, t.TempDir(), keyOf, nil)
	if err != nil {
		t.Fatal(err)
	}
	t.Cleanup(dev.Close)
	return dev
}

func waitFiles(t *testing.T, list func() []PeerFile, want int) []PeerFile {
	t.Helper()
	deadline := time.Now().Add(10 * time.Second)
	for {
		got := list()
		if len(got) >= want {
			return got
		}
		if time.Now().After(deadline) {
			t.Fatalf("received %d files, want %d: %+v", len(got), want, got)
		}
		time.Sleep(20 * time.Millisecond)
	}
}

func (h *testHarness) peerFiles(t *testing.T) []PeerFile {
	t.Helper()
	var res struct {
		Files []PeerFile `json:"files"`
	}
	if code := h.getJSON(t, "/files", &res); code != http.StatusOK {
		t.Fatalf("GET /files: %d", code)
	}
	return res.Files
}

func mustRead(t *testing.T, path string) []byte {
	t.Helper()
	b, err := os.ReadFile(path)
	if err != nil {
		t.Fatal(err)
	}
	return b
}

func TestFilesFeatureAndLimits(t *testing.T) {
	h := startTestHarness(t)
	dev := startFileDevice(t, h)
	if !slices.Contains(h.info.Features, wire.FeatureFiles) {
		t.Fatalf("info features lack files: %v", h.info.Features)
	}
	conn, err := dev.dial()
	if err != nil {
		t.Fatal(err)
	}
	defer func() { _ = conn.Close() }()
	if err := wire.NewFrameWriter(conn, wire.MaxFrame).Write(&wire.Hello{DeviceID: dev.DeviceID, DeviceToken: dev.token}); err != nil {
		t.Fatal(err)
	}
	env, err := wire.NewFrameReader(conn, wire.MaxFrame).Read()
	if err != nil {
		t.Fatal(err)
	}
	w, ok := env.(*wire.Welcome)
	if !ok {
		t.Fatalf("expected welcome, got %+v", env)
	}
	if !slices.Contains(w.Features, wire.FeatureFiles) || w.FileBytes == nil || w.FilesPerAccount == nil || w.FileBytesPerAccount == nil {
		t.Fatalf("welcome lacks files or its limits: %+v", w.WelcomeBody)
	}
}

func TestFilesSendToPeer(t *testing.T) {
	h := startTestHarness(t)
	dev := startFileDevice(t, h)
	peer := Recipient{DeviceID: h.info.PeerDeviceID, KEM: h.info.PeerE2EKey}

	big := bytes.Repeat([]byte("0123456789abcdef"), 9000) // more than two segments
	for i, data := range [][]byte{big, big, {}} {
		if _, err := dev.SendFile(peer, []string{"report.bin", "report.bin", "empty.txt"}[i], data); err != nil {
			t.Fatal(err)
		}
		waitFiles(t, func() []PeerFile { return h.peerFiles(t) }, i+1)
	}

	got := h.peerFiles(t)
	if got[0].Name != "report.bin" || got[0].Size != int64(len(big)) || got[0].FromDeviceID != dev.DeviceID {
		t.Fatalf("first file: %+v", got[0])
	}
	if got[1].Name != "report (2).bin" || got[2].Name != "empty.txt" || got[2].Size != 0 {
		t.Fatalf("later files: %+v", got[1:])
	}
	if !bytes.Equal(mustRead(t, filepath.Join(h.fix.Peer.inboxDir, got[0].Name)), big) {
		t.Fatal("received bytes differ")
	}

	if code := h.postJSON(t, "/reset", map[string]any{}, nil); code != http.StatusOK {
		t.Fatalf("reset: %d", code)
	}
	if left := h.peerFiles(t); len(left) != 0 {
		t.Fatalf("reset kept files: %+v", left)
	}
}

func TestFilesPeerSends(t *testing.T) {
	h := startTestHarness(t)
	dev := startFileDevice(t, h)

	var sent PeerSendResult
	body := map[string]any{"toDeviceId": dev.DeviceID, "name": "hello.txt", "text": "hello from the peer"}
	if code := h.postJSON(t, "/files/send", body, &sent); code != http.StatusOK || sent.TransferID == "" {
		t.Fatalf("send: %d %+v", code, sent)
	}
	got := waitFiles(t, dev.ReceivedFiles, 1)
	if got[0].Name != "hello.txt" || got[0].FromDeviceID != h.info.PeerDeviceID {
		t.Fatalf("received: %+v", got[0])
	}
	if s := string(mustRead(t, filepath.Join(dev.inboxDir, got[0].Name))); s != "hello from the peer" {
		t.Fatalf("content %q", s)
	}

	plain := enrollSimDevice(t, h, []string{wire.E2ECapability}, []string{wire.RoleNotes})
	var refused struct {
		Reason string `json:"reason"`
	}
	body["toDeviceId"] = plain.id
	if code := h.postJSON(t, "/files/send", body, &refused); code != http.StatusConflict || refused.Reason != string(wire.ReasonNoReceiver) {
		t.Fatalf("device without file-inbox: %d %+v", code, refused)
	}
	body["toDeviceId"] = "nobody"
	if code := h.postJSON(t, "/files/send", body, nil); code != http.StatusBadRequest {
		t.Fatalf("unknown device: %d", code)
	}
	body["toDeviceId"], body["name"] = dev.DeviceID, "../escape.txt"
	if code := h.postJSON(t, "/files/send", body, nil); code == http.StatusOK {
		t.Fatal("a path was accepted as a file name")
	}
}
