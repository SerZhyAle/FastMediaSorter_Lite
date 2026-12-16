package main

import (
	"bytes"
	"encoding/json"
	"fmt"
	"strings"
	"time"

	"fms/exchange-server/internal/testkit"
	"fms/exchange-server/internal/wire"
)

// The targeted sealed file-transfer transcripts of DEVICE-EXCHANGE 1.36 (items HT to HZ, FMSWIN-0801).
// Printed by `-files` without altering frames-v2.json or any other adopted corpus.

const (
	filesContractVersion = "1.36"
	fileRetentionSeconds = 604800
)

type fileManifestEntry struct {
	Name     string `json:"name"`
	Size     int    `json:"size"`
	SHA256   string `json:"sha256"`
	MIMEType string `json:"mimeType"`
}

type fileBoxPayload struct {
	FormatVersion    int                 `json:"formatVersion"`
	TransferID       string              `json:"transferId"`
	CreatedAtEpochMs int64               `json:"createdAtEpochMs"`
	Files            []fileManifestEntry `json:"files"`
}

type sealedFileInfo struct {
	TransferID   string `json:"transferId"`
	Info         string `json:"info"`
	ClearSize    int    `json:"clearSize"`
	ClearSHA256  string `json:"clearSha256"`
	Segments     int    `json:"segments"`
	SealedSize   int    `json:"sealedSize"`
	SealedSHA256 string `json:"sealedSha256"`
}

type fileNegative struct {
	Name           string `json:"name"`
	Case           string `json:"case"`
	Context        string `json:"context,omitempty"`
	FlipSealedByte *int   `json:"flipSealedByteAt,omitempty"`
	Expect         string `json:"expect"`
}

type filesFile struct {
	Contract        string         `json:"contract"`
	ContractVersion string         `json:"contractVersion"`
	Sections        string         `json:"sections"`
	Producer        string         `json:"producer"`
	Notes           []string       `json:"notes"`
	Transcripts     []*transcript  `json:"transcripts"`
	Sealed          sealedFile     `json:"sealed"`
	Negatives       []fileNegative `json:"negatives"`
}

func filesNotes() []string {
	return []string{
		"Produced by the real exchange server over loopback TLS with seeded id/token sources, e2e-v1.json keys, and an injected clock starting at 2026-10-07T12:00:00Z.",
		"Every server lists `files` in `enrolled.features` and `welcome.features` together with `sealed` (item HT), plus `fileBytes`, `filesPerAccount`, and `fileBytesPerAccount`.",
		"A 0-byte total clear transfer seals as 1 segment (i = 0, last-segment flag 0x01, 0 plaintext bytes), producing a 16-byte GCM tag (item HU).",
		"Negatives verify that a box moved to another transferId or context fails authentication and a flipped sealed byte fails opening without ack.",
	}
}

func generateFilesTranscript() (data []byte, err error) {
	defer func() {
		if r := recover(); r != nil {
			if f, ok := r.(genFailure); ok {
				err = f
				return
			}
			panic(r)
		}
	}()
	tr, cases, negatives := scenarioFiles()
	trs := []*transcript{tr, scenarioFilesZeroByte(), scenarioFilesPaging(), scenarioFilesLimits(), scenarioFilesExpiry()}
	doc := filesFile{
		Contract: contractID, ContractVersion: filesContractVersion,
		Sections: "6.1, 7.2, 7.4, 7.9, 7.10, 27, 60, items HT to HZ", Producer: producerName,
		Notes: filesNotes(), Transcripts: trs, Negatives: negatives,
		Sealed: sealedFile{
			Section: "27 (item DH); file-transfer context is file:<transferId> and segment key info is `fmsx-e2e-v1 file` (item HU)",
			Keys:    "e2e-v1.json: private keys for devices named in cases",
			Cases:   cases,
		},
	}
	for _, n := range []string{"phone", "tablet"} {
		doc.Sealed.Devices = append(doc.Sealed.Devices, sealedDevice{Name: n, E2EKey: *e2eDevices[n].Key()})
	}
	data, err = render(doc)
	if err == nil {
		err = closeErr
	}
	return data, err
}

type fileRun struct {
	r     *rig
	tr    *transcript
	cases []sealedCase

	phone, tablet       party
	phoneTok, tabletTok string
	pc, rc              *sess
}

func newFileRun(name string, params func(*rendezvousParams), total int64) *fileRun {
	r := newRig(name, rigOpts{sealed: true, files: true, fileTotal: total, logins: []string{account}, params: params})
	return &fileRun{r: r, tr: r.newTranscript(name, "")}
}

func (f *fileRun) enrollDevice(id, name, product string, rl []string, dev e2eDevice, purpose string) (*sess, party, string) {
	s := f.r.open(f.tr, id, "tls", purpose)
	p := party{Dev: dev, ID: f.r.newID()}
	s.send(&wire.Enroll{
		Login: account, Password: testkit.TestPassword, DeviceID: p.ID, DeviceName: name,
		Product: product, ProductVersion: "1.0.0", Platform: "vector", Roles: rl,
		Capabilities: []string{wire.E2ECapability}, KeepaliveSeconds: 30, E2EKey: dev.Key(),
	})
	en := s.expect(wire.TypeEnrolled).(*wire.Enrolled)
	if !hasString(en.Features, wire.FeatureSealed) || !hasString(en.Features, wire.FeatureFiles) {
		failf("%s: server features %v, want sealed and files", id, en.Features)
	}
	s.auth()
	return s, p, en.DeviceToken
}

func (f *fileRun) enrollSender(id string) {
	s, p, tok := f.enrollDevice(id, "Vector PC", "fms-windows", roles("resource-consumer"), e2eDevices["phone"],
		"the sender enrolls with e2e-v1 and key")
	f.pc, f.phone, f.phoneTok = s, p, tok
	f.r.control(s, p.ID)
}

func (f *fileRun) enrollReceiver(id string) {
	s, p, tok := f.enrollDevice(id, "Vector Phone", "fms-android", roles("resource-consumer", wire.RoleFileInbox), e2eDevices["tablet"],
		"the receiver enrolls declaring role file-inbox and e2e-v1")
	f.rc, f.tablet, f.tabletTok = s, p, tok
	f.r.control(s, p.ID)
}

func (f *fileRun) sealTransfer(name, transferID string, entries []struct{ Name, Mime string; Data []byte }) (json.RawMessage, []byte, []byte) {
	var clear []byte
	payload := fileBoxPayload{FormatVersion: 1, TransferID: transferID, CreatedAtEpochMs: f.r.clock.Now().UnixMilli()}
	for _, e := range entries {
		clear = append(clear, e.Data...)
		payload.Files = append(payload.Files, fileManifestEntry{
			Name: e.Name, Size: len(e.Data), SHA256: sumHex(e.Data), MIMEType: e.Mime,
		})
	}
	rawPayload, err := json.Marshal(payload)
	if err != nil {
		failf("file payload: %v", err)
	}
	ctx := "file:" + transferID
	box, ck := sealBox(f.tr.Name+"/"+name, f.phone, []party{f.tablet, f.phone}, ctx, string(rawPayload))
	sealed := sealSegments(ck, fileInfo, clear)
	f.cases = append(f.cases, sealedCase{
		Name: f.tr.Name + "/" + name, Transcript: f.tr.Name, Context: ctx,
		From: f.phone.view(), To: []sealedParty{f.tablet.view(), f.phone.view()},
		Payload: json.RawMessage(rawPayload), Box: box,
	})
	return box, ck, sealed
}

func (f *fileRun) put(stream, purpose, transferID, targetID string, box json.RawMessage, sealed []byte) {
	s := f.r.hello(f.tr, stream, purpose, f.phone.ID, f.phoneTok)
	s.send(&wire.FilePut{TransferID: transferID, TargetDeviceID: targetID, Size: int64(len(sealed)), Box: box})
	s.expect(wire.TypeFileReady)
	s.stopRecording()
	s.sendRaw("sealed file segments", sealed)
	s.startRecording()
	st := s.expect(wire.TypeFileStored).(*wire.FileStored)
	if st.TransferID != transferID {
		failf("file-stored mismatch: %+v", st)
	}
	s.expectClosed()
}

func scenarioFiles() (*transcript, []sealedCase, []fileNegative) {
	f := newFileRun("files", nil, 0)
	defer mustClose(f.r)
	f.enrollSender("sender")
	f.enrollReceiver("receiver")

	tid1 := f.r.newID()
	entries := []struct{ Name, Mime string; Data []byte }{
		{"photo.jpg", "image/jpeg", []byte("jpeg-bytes-for-vector")},
		{"note.txt", "text/plain", []byte("hello from windows")},
	}
	box1, ck1, sealed1 := f.sealTransfer("multi-file", tid1, entries)
	f.put("put-1", "sender uploads 2-file sealed transfer", tid1, f.tablet.ID, box1, sealed1)
	_ = f.rc.expect(wire.TypeFileArrived).(*wire.FileArrived)

	f.rc.send(&wire.FileList{Since: int64Ptr(0)})
	q := f.rc.expect(wire.TypeFileQueue).(*wire.FileQueue)
	if len(q.Records) != 1 || q.Records[0].TransferID != tid1 {
		failf("file-queue unexpected: %+v", q)
	}

	gs := f.r.hello(f.tr, "get-1", "receiver fetches sealed bytes", f.tablet.ID, f.tabletTok)
	gs.send(&wire.FileGet{TransferID: tid1})
	fd := gs.expect(wire.TypeFileData).(*wire.FileData)
	gs.stopRecording()
	got := gs.readRaw("raw sealed segments", int(fd.Size))
	gs.startRecording()
	gs.expectClosed()
	if !bytes.Equal(got, sealed1) {
		failf("fetched bytes differ from uploaded")
	}

	f.rc.send(&wire.FileAck{TransferID: tid1})
	_ = f.rc.expect(wire.TypeFileOK).(*wire.FileOK)
	stPush := f.pc.expect(wire.TypeFileStatus).(*wire.FileStatus)
	if stPush.TransferID != tid1 || stPush.Stage != wire.FileStageDelivered {
		failf("file-status mismatch: %+v", stPush)
	}

	// Second transfer: outgoing + state + cancel.
	tid2 := f.r.newID()
	box2, _, sealed2 := f.sealTransfer("to-cancel", tid2, []struct{ Name, Mime string; Data []byte }{
		{"clip.png", "image/png", []byte("png-sample")},
	})
	f.put("put-2", "sender uploads transfer to cancel", tid2, f.tablet.ID, box2, sealed2)
	_ = f.rc.expect(wire.TypeFileArrived).(*wire.FileArrived)

	f.pc.send(&wire.FileOutgoing{Since: int64Ptr(0)})
	_ = f.pc.expect(wire.TypeFileOutgoingList).(*wire.FileOutgoingList)

	f.pc.send(&wire.FileState{TransferIDs: []string{tid1, tid2}})
	_ = f.pc.expect(wire.TypeFileStates).(*wire.FileStates)

	f.pc.send(&wire.FileCancel{TransferID: tid2})
	_ = f.pc.expect(wire.TypeFileOK).(*wire.FileOK)
	_ = f.pc.expect(wire.TypeFileStatus).(*wire.FileStatus)

	// Negative checks verified in generator.
	if _, _, err := openBox(box1, f.tablet.ID, f.tablet.Dev.private(), f.phone.Dev.KEM, "file:"+tid2); err == nil {
		failf("box opened under wrong transferId")
	}
	if _, _, err := openBox(box1, f.tablet.ID, f.tablet.Dev.private(), f.phone.Dev.KEM, "ticket:"+tid1); err == nil {
		failf("box opened under ticket context")
	}
	tampered := append([]byte(nil), sealed1...)
	tampered[0] ^= 0x01
	if _, err := openSegments(ck1, fileInfo, tampered); err == nil {
		failf("tampered segment opened")
	}
	idx := 0
	negatives := []fileNegative{
		{Name: "wrong-transfer-id", Case: "files/multi-file", Context: "file:" + tid2, Expect: "sealed-failed"},
		{Name: "wrong-context-kind", Case: "files/multi-file", Context: "ticket:" + tid1, Expect: "sealed-failed"},
		{Name: "tampered-segment-byte", Case: "files/multi-file", FlipSealedByte: &idx, Expect: "sealed-failed"},
	}
	return f.tr, f.cases, negatives
}

func scenarioFilesZeroByte() *transcript {
	f := newFileRun("files-zero-byte", nil, 0)
	defer mustClose(f.r)
	f.enrollSender("sender")
	f.enrollReceiver("receiver")
	tid := f.r.newID()
	box, ck, sealed := f.sealTransfer("zero-byte", tid, []struct{ Name, Mime string; Data []byte }{
		{"empty.txt", "text/plain", nil},
	})
	if len(sealed) != 16 {
		failf("zero-byte sealed len %d, want 16", len(sealed))
	}
	clear, err := openSegments(ck, fileInfo, sealed)
	if err != nil || len(clear) != 0 {
		failf("zero-byte openSegments failed: len=%d err=%v", len(clear), err)
	}
	f.put("put-zero", "0-byte file seals to 16-byte tag", tid, f.tablet.ID, box, sealed)
	_ = f.rc.expect(wire.TypeFileArrived).(*wire.FileArrived)
	return f.tr
}

func scenarioFilesPaging() *transcript {
	f := newFileRun("files-paging", nil, 0)
	defer mustClose(f.r)
	f.enrollSender("sender")
	f.enrollReceiver("receiver")
	padBox := json.RawMessage(fmt.Sprintf(`{"ct":%q}`, strings.Repeat("a", 88000)))
	for i := 0; i < 4; i++ {
		tid := f.r.newID()
		f.put(fmt.Sprintf("put-%d", i), "padding box transfer", tid, f.tablet.ID, padBox, []byte("0123456789abcdef"))
		_ = f.rc.expect(wire.TypeFileArrived).(*wire.FileArrived)
	}
	f.rc.send(&wire.FileList{Since: int64Ptr(0)})
	q1 := f.rc.expect(wire.TypeFileQueue).(*wire.FileQueue)
	if !q1.More {
		failf("expected more=true on first page")
	}
	f.rc.send(&wire.FileList{Since: int64Ptr(int64(len(q1.Records)))})
	_ = f.rc.expect(wire.TypeFileQueue).(*wire.FileQueue)
	return f.tr
}

func scenarioFilesLimits() *transcript {
	f := newFileRun("files-limits", func(p *rendezvousParams) {
		p.FileBytes = 64
		p.FilesPerAccount = 1
		p.FileBytesPerAccount = 64
	}, 0)
	defer mustClose(f.r)
	f.enrollSender("sender")
	f.enrollReceiver("receiver")
	padBox := json.RawMessage(`{"ct":"AA"}`)
	s := f.r.hello(f.tr, "put-over-filebytes", "exceeds fileBytes", f.phone.ID, f.phoneTok)
	s.send(&wire.FilePut{TransferID: f.r.newID(), TargetDeviceID: f.tablet.ID, Size: 65, Box: padBox})
	s.expectRefused(wire.ReasonLimitReached)
	s.expectClosed()
	return f.tr
}

func scenarioFilesExpiry() *transcript {
	f := newFileRun("files-expiry", nil, 0)
	defer mustClose(f.r)
	f.enrollSender("sender")
	f.enrollReceiver("receiver")
	tid := f.r.newID()
	f.put("put-expire", "stored before retention", tid, f.tablet.ID, json.RawMessage(`{"ct":"AA"}`), []byte("0123456789abcdef"))
	_ = f.rc.expect(wire.TypeFileArrived).(*wire.FileArrived)
	f.r.clock.Add(time.Duration(fileRetentionSeconds)*time.Second - time.Second)
	if n, err := f.r.env.Files.Sweep(); err != nil || n != 0 {
		failf("a sweep 1s before retention removed %d transfers: %v", n, err)
	}
	f.pc.send(&wire.FileState{TransferIDs: []string{tid}})
	st1 := f.pc.expect(wire.TypeFileStates).(*wire.FileStates)
	if len(st1.Records) != 1 {
		failf("transfer should still exist 1s before expiry")
	}
	f.r.clock.Add(time.Second)
	if n, err := f.r.env.Files.Sweep(); err != nil || n != 1 {
		failf("a sweep at retention removed %d transfers: %v", n, err)
	}
	f.pc.send(&wire.FileState{TransferIDs: []string{tid}})
	st2 := f.pc.expect(wire.TypeFileStates).(*wire.FileStates)
	if len(st2.Records) != 0 {
		failf("transfer should expire at retention")
	}
	return f.tr
}
