package main

import (
	"crypto/sha256"
	"encoding/binary"
	"encoding/hex"
	"encoding/json"
	"errors"
	"fmt"
	"io"
	"io/fs"
	"net"
	"os"
	"path/filepath"
	"strings"
	"time"

	"fms/exchange-server/internal/wire"
)

// This file is the fixture peer's side of targeted sealed file delivery (DEVICE-EXCHANGE items HT to HZ): it takes
// what other devices send to it (role `file-inbox`) and sends a file to a named device.

const (
	fileValueInfo   = "fmsx-e2e-v1 file"
	fileSegment     = 64 * 1024
	fileTagLen      = 16
	fileIOTimeout   = 30 * time.Second
	filePayloadMax  = 64 * 1024
	fileReplyWindow = 5 * time.Second
)

// PeerFile is one file the peer received and placed in its inbox folder.
type PeerFile struct {
	Name         string `json:"name"`
	Size         int64  `json:"size"`
	FromDeviceID string `json:"fromDeviceId"`
	TransferID   string `json:"transferId"`
}

// PeerSendResult reports one stored transfer sent by the peer.
type PeerSendResult struct {
	TransferID string `json:"transferId"`
	ToDeviceID string `json:"toDeviceId"`
	Size       int64  `json:"size"`
	StoredAt   string `json:"storedAt"`
}

type fileManifestEntry struct {
	Name     string `json:"name"`
	Size     int64  `json:"size"`
	SHA256   string `json:"sha256"`
	MIMEType string `json:"mimeType"`
}

type fileManifest struct {
	FormatVersion    int                 `json:"formatVersion"`
	TransferID       string              `json:"transferId"`
	CreatedAtEpochMs int64               `json:"createdAtEpochMs"`
	Files            []fileManifestEntry `json:"files"`
}

func fileNonce(i uint64, last bool) []byte {
	n := make([]byte, 12)
	binary.BigEndian.PutUint64(n[3:], i)
	if last {
		n[11] = 1
	}
	return n
}

func sealedSizeFor(clear int64) int64 {
	if clear == 0 {
		return fileTagLen
	}
	return clear + fileTagLen*((clear+fileSegment-1)/fileSegment)
}

// sealFileSegments seals the clear bytes in item HU segments under the file value key of ck.
func sealFileSegments(ck, clear []byte) ([]byte, error) {
	g, err := newAEAD(hkdfExpand(hkdfExtract(nil, ck), []byte(fileValueInfo), 32))
	if err != nil {
		return nil, err
	}
	var out []byte
	for i, off := uint64(0), 0; ; i++ {
		end := off + fileSegment
		last := end >= len(clear)
		if last {
			end = len(clear)
		}
		out = g.Seal(out, fileNonce(i, last), clear[off:end], nil)
		off = end
		if last {
			return out, nil
		}
	}
}

func openFileSegments(ck, sealed []byte) ([]byte, error) {
	g, err := newAEAD(hkdfExpand(hkdfExtract(nil, ck), []byte(fileValueInfo), 32))
	if err != nil {
		return nil, err
	}
	var out []byte
	for i, off := uint64(0), 0; ; i++ {
		if off >= len(sealed) {
			return nil, errors.New("the last segment is missing")
		}
		end := off + fileSegment + fileTagLen
		last := end >= len(sealed)
		if last {
			end = len(sealed)
		}
		seg, err := g.Open(nil, fileNonce(i, last), sealed[off:end], nil)
		if err != nil {
			return nil, fmt.Errorf("bad segment tag: %w", err)
		}
		out = append(out, seg...)
		off = end
		if last {
			return out, nil
		}
	}
}

// safeFileName turns a manifest name into a file name that stays inside the inbox folder.
func safeFileName(name string) string {
	cleaned := strings.Map(func(r rune) rune {
		if r < 0x20 || r == 0x7f || strings.ContainsRune(`<>:"/\|?*`, r) {
			return '_'
		}
		return r
	}, strings.TrimSpace(name))
	cleaned = strings.TrimRight(cleaned, ". ")
	if cleaned == "" {
		return "file"
	}
	stem, _, _ := strings.Cut(strings.ToUpper(cleaned), ".")
	switch stem {
	case "CON", "PRN", "AUX", "NUL", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
		"LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9":
		return "_" + cleaned
	}
	return cleaned
}

// writeFree writes data under name, or "name (n)" when taken, and never over an existing file.
func writeFree(dir, name string, data []byte) (string, error) {
	if err := os.MkdirAll(dir, 0o700); err != nil {
		return "", err
	}
	ext := filepath.Ext(name)
	stem := strings.TrimSuffix(name, ext)
	for n := 1; n <= 9999; n++ {
		candidate := name
		if n > 1 {
			candidate = fmt.Sprintf("%s (%d)%s", stem, n, ext)
		}
		f, err := os.OpenFile(filepath.Join(dir, candidate), os.O_CREATE|os.O_EXCL|os.O_WRONLY, 0o600)
		if errors.Is(err, fs.ErrExist) {
			continue
		}
		if err != nil {
			return "", err
		}
		_, werr := f.Write(data)
		cerr := f.Close()
		return candidate, errors.Join(werr, cerr)
	}
	return "", errors.New("no free file name in the inbox")
}

// dataStream opens one more authenticated stream of the peer (hello with its device token).
func (p *PeerClient) dataStream() (net.Conn, *wire.FrameReader, *wire.FrameWriter, error) {
	conn, err := p.dial()
	if err != nil {
		return nil, nil, nil, err
	}
	_ = conn.SetDeadline(time.Now().Add(fileIOTimeout))
	fr := wire.NewFrameReader(conn, wire.MaxFrame)
	fw := wire.NewFrameWriter(conn, wire.MaxFrame)
	if err := fw.Write(&wire.Hello{DeviceID: p.DeviceID, DeviceToken: p.token, ProductVersion: "1.0.0"}); err != nil {
		_ = conn.Close()
		return nil, nil, nil, err
	}
	env, err := fr.Read()
	if err != nil {
		_ = conn.Close()
		return nil, nil, nil, err
	}
	if _, ok := env.(*wire.Welcome); !ok {
		_ = conn.Close()
		return nil, nil, nil, fmt.Errorf("peer: expected welcome, got %+v", env)
	}
	fr.SetLimit(wire.MaxFrameAuth)
	fw.SetLimit(wire.MaxFrameAuth)
	return conn, fr, fw, nil
}

func refusedError(op string, env wire.Envelope) error {
	if r, ok := env.(*wire.Refused); ok {
		return &fileRefusal{Op: op, Reason: r.Reason}
	}
	return fmt.Errorf("peer: %s: unexpected %s", op, env.TypeName())
}

type fileRefusal struct{ Op, Reason string }

func (e *fileRefusal) Error() string { return "peer: " + e.Op + " refused: " + e.Reason }

// SendFile seals one file for target and stores it on the server with file-put.
func (p *PeerClient) SendFile(target Recipient, name string, data []byte) (PeerSendResult, error) {
	var none PeerSendResult
	if name == "" || name != safeFileName(name) || len(name) > 255 {
		return none, fmt.Errorf("%q is not a plain file name", name)
	}
	tid := wire.NewID()
	sum := sha256.Sum256(data)
	payload, err := json.Marshal(fileManifest{
		FormatVersion: 1, TransferID: tid, CreatedAtEpochMs: time.Now().UnixMilli(),
		Files: []fileManifestEntry{{Name: name, Size: int64(len(data)), SHA256: hex.EncodeToString(sum[:]), MIMEType: "application/octet-stream"}},
	})
	if err != nil {
		return none, err
	}
	box, ck, err := sealBoxWithKey(p.DeviceID, p.Key, []Recipient{target}, "file:"+tid, payload)
	if err != nil {
		return none, err
	}
	sealed, err := sealFileSegments(ck, data)
	if err != nil {
		return none, err
	}
	conn, fr, fw, err := p.dataStream()
	if err != nil {
		return none, err
	}
	defer func() { _ = conn.Close() }()
	if err := fw.Write(&wire.FilePut{TransferID: tid, TargetDeviceID: target.DeviceID, Size: int64(len(sealed)), Box: box}); err != nil {
		return none, err
	}
	env, err := fr.Read()
	if err != nil {
		return none, err
	}
	if _, ok := env.(*wire.FileReady); !ok {
		return none, refusedError("file-put", env)
	}
	if _, err := conn.Write(sealed); err != nil {
		return none, err
	}
	env, err = fr.Read()
	if err != nil {
		return none, err
	}
	stored, ok := env.(*wire.FileStored)
	if !ok {
		return none, refusedError("file-put", env)
	}
	p.record(Event{Kind: "file-sent", DeviceID: target.DeviceID, RequestID: tid})
	return PeerSendResult{TransferID: tid, ToDeviceID: target.DeviceID, Size: int64(len(data)), StoredAt: stored.StoredAt}, nil
}

func (p *PeerClient) record(ev Event) {
	if p.events != nil {
		p.events.Record(ev)
	}
}

// inboxLoop takes the files announced by `file-arrived` until the control stream ends.
func (p *PeerClient) inboxLoop() {
	defer close(p.inboxDone)
	for {
		select {
		case <-p.done:
			return
		case <-p.arrived:
			if err := p.receivePass(); err != nil {
				p.record(Event{Kind: "file-receive-failed", Status: err.Error()})
			}
		}
	}
}

func (p *PeerClient) receivePass() error {
	since := int64(0)
	for {
		ans, err := p.requestSync(&wire.FileList{Since: &since}, fileReplyWindow)
		if err != nil {
			return err
		}
		queue, ok := ans.(*wire.FileQueue)
		if !ok {
			return refusedError("file-list", ans)
		}
		skipped := 0
		for _, r := range queue.Records {
			if err := p.takeTransfer(r); err != nil {
				skipped++
				p.record(Event{Kind: "file-receive-failed", DeviceID: r.SourceDeviceID, RequestID: r.TransferID, Status: err.Error()})
			}
		}
		if !queue.More || skipped == len(queue.Records) {
			return nil
		}
		since += int64(skipped)
	}
}

// takeTransfer opens, fetches, verifies and places one transfer, then acknowledges it. Nothing is placed or
// acknowledged when a check fails (item HX).
func (p *PeerClient) takeTransfer(r wire.FileQueueRecord) error {
	trusted := p.keyOf(r.SourceDeviceID)
	if trusted == "" {
		return errors.New("sender has no key")
	}
	payload, ck, err := openBoxWithKey(r.Box, p.DeviceID, p.Key.Priv, trusted, "file:"+r.TransferID)
	if err != nil {
		return err
	}
	var m fileManifest
	if len(payload) > filePayloadMax {
		return errors.New("manifest too long")
	}
	if err := json.Unmarshal(payload, &m); err != nil {
		return fmt.Errorf("manifest: %w", err)
	}
	if m.FormatVersion != 1 || m.TransferID != r.TransferID || len(m.Files) == 0 {
		return errors.New("manifest does not match the transfer")
	}
	total := int64(0)
	for _, f := range m.Files {
		if f.Size < 0 || f.Size > r.Size {
			return errors.New("manifest size out of range")
		}
		total += f.Size
	}
	if sealedSizeFor(total) != r.Size {
		return errors.New("sealed size does not match the manifest")
	}
	sealed, err := p.fetchSealed(r)
	if err != nil {
		return err
	}
	clear, err := openFileSegments(ck, sealed)
	if err != nil {
		return err
	}
	if int64(len(clear)) != total {
		return errors.New("clear size does not match the manifest")
	}
	off := int64(0)
	for _, f := range m.Files {
		sum := sha256.Sum256(clear[off : off+f.Size])
		if hex.EncodeToString(sum[:]) != f.SHA256 {
			return errors.New("file hash does not match the manifest")
		}
		off += f.Size
	}
	off = 0
	for _, f := range m.Files {
		name, err := writeFree(p.inboxDir, safeFileName(f.Name), clear[off:off+f.Size])
		if err != nil {
			return err
		}
		off += f.Size
		p.mu.Lock()
		p.received = append(p.received, PeerFile{Name: name, Size: f.Size, FromDeviceID: r.SourceDeviceID, TransferID: r.TransferID})
		p.mu.Unlock()
		p.record(Event{Kind: "file-received", DeviceID: r.SourceDeviceID, RequestID: r.TransferID, Status: name})
	}
	ans, err := p.requestSync(&wire.FileAck{TransferID: r.TransferID}, fileReplyWindow)
	if err != nil {
		return err
	}
	if _, ok := ans.(*wire.FileOK); !ok {
		return refusedError("file-ack", ans)
	}
	return nil
}

func (p *PeerClient) fetchSealed(r wire.FileQueueRecord) ([]byte, error) {
	conn, fr, fw, err := p.dataStream()
	if err != nil {
		return nil, err
	}
	defer func() { _ = conn.Close() }()
	if err := fw.Write(&wire.FileGet{TransferID: r.TransferID}); err != nil {
		return nil, err
	}
	env, err := fr.Read()
	if err != nil {
		return nil, err
	}
	data, ok := env.(*wire.FileData)
	if !ok {
		return nil, refusedError("file-get", env)
	}
	if data.Size != r.Size {
		return nil, errors.New("file-data size differs from the queue record")
	}
	sealed := make([]byte, data.Size)
	if _, err := io.ReadFull(conn, sealed); err != nil {
		return nil, err
	}
	return sealed, nil
}

// ReceivedFiles lists what the peer has taken, oldest first.
func (p *PeerClient) ReceivedFiles() []PeerFile {
	p.mu.Lock()
	defer p.mu.Unlock()
	return append([]PeerFile{}, p.received...)
}

// ClearInbox deletes the received files and forgets them.
func (p *PeerClient) ClearInbox() error {
	p.mu.Lock()
	p.received = nil
	p.mu.Unlock()
	return os.RemoveAll(p.inboxDir)
}
