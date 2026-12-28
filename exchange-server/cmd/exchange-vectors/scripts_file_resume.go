package main

import (
	"bytes"
	"encoding/binary"
	"fmt"

	"fms/exchange-server/internal/wire"
)

// Rung-2 server transcript vectors for DEVICE-EXCHANGE 1.45 (FILE-TRANSFER-RESUME-2026-12-27.md,
// items JC to JF; ticket FMSWIN-1371). Printed by `-file-resume` without altering frames-v2.json
// or any other adopted corpus.

const fileResumeContractVersion = "1.45"

type fileResumeCase struct {
	Name            string `json:"name"`
	Stream          string `json:"stream"`
	StoredSize      int64  `json:"storedSealedSize"`
	RequestedOffset *int64 `json:"requestedOffset,omitempty"`
	ServedOffset    *int64 `json:"servedOffset,omitempty"`
	OffsetEmitted   bool   `json:"offsetEmitted,omitempty"`
	RawBytesLength  int    `json:"rawBytesLength,omitempty"`
	RawBytesSHA256  string `json:"rawBytesSha256,omitempty"`
	Expect          string `json:"expect"`
}

type fileResumeFile struct {
	Contract        string           `json:"contract"`
	ContractVersion string           `json:"contractVersion"`
	Sections        string           `json:"sections"`
	Rung            int              `json:"rung"`
	Producer        string           `json:"producer"`
	Commit          string           `json:"commit"`
	Notes           []string         `json:"notes"`
	Cases           []fileResumeCase `json:"cases"`
	Transcripts     []*transcript    `json:"transcripts"`
}

func fileResumeNotes() []string {
	return []string{
		"Produced by the real exchange server over TLS on loopback with an injected clock, seeded id/token sources, and e2e-v1.json keys. Separate from frames-v2.json so that no adopted corpus moves.",
		"The server advertises `file-resume` in `enrolled.features` and `welcome.features` only together with `files` and `sealed` (item JC).",
		"Sealed segment stride is 65552 bytes (65536 clear bytes + 16-byte AES-256-GCM tag). Valid non-zero offsets are exact multiples of 65552 strictly less than total sealed size.",
		"Omitting `offset` in `file-get` serves from 0 and omits `offset` in `file-data` (byte-for-byte parity with 1.36). Explicit `offset: 0` emits `\"offset\":0` in `file-data`.",
		"Raw sealed slice bytes are verified in the generator against the uploaded blob, recorded in full as hex in the transcript steps, and summarized in `cases[]` by byte length and SHA-256.",
		"Negative, fractional, wrong-type, or null `offset` fails envelope decoding and closes the stream silently per section 7.1.",
	}
}

func rawEnvelopeFrame(body string) []byte {
	frame := make([]byte, 4+len(body))
	binary.BigEndian.PutUint32(frame, uint32(len(body)))
	copy(frame[4:], body)
	return frame
}

func generateFileResumeTranscript(commit string) (data []byte, err error) {
	defer func() {
		if r := recover(); r != nil {
			if f, ok := r.(genFailure); ok {
				err = f
				return
			}
			panic(r)
		}
	}()
	closeErr = nil
	if commit == "" {
		commit = "not recorded"
	}
	tr, cases := scenarioFileResume()
	doc := fileResumeFile{
		Contract:        contractID,
		ContractVersion: fileResumeContractVersion,
		Sections:        "6.1, 7.1, 7.2, 7.4, 7.10, 27, 69, items JC to JF",
		Rung:            2,
		Producer:        producerName,
		Commit:          commit,
		Notes:           fileResumeNotes(),
		Cases:           cases,
		Transcripts:     []*transcript{tr},
	}
	data, err = render(doc)
	if err == nil {
		err = closeErr
	}
	return data, err
}

func scenarioFileResume() (*transcript, []fileResumeCase) {
	f := newFileRun("file-resume", nil, 0)
	defer mustClose(f.r)
	f.enrollSender("sender")
	f.enrollReceiver("receiver")

	// Verify both enrolled.features and welcome.features advertise file-resume alongside files and sealed.
	hs := f.r.hello(f.tr, "welcome-check", "welcome lists sealed, files, and file-resume", f.tablet.ID, f.tabletTok)
	hs.close()

	// 3-segment transfer matching file-resume-v1/00-transfer-fixture.json clear/sealed sizes (132096 -> 132144).
	clear3 := make([]byte, 132096)
	for i := range clear3 {
		clear3[i] = byte((i*37 + 13) & 0xff)
	}
	tid3 := f.r.newID()
	box3, _, sealed3 := f.sealTransfer("three-segment", tid3, []struct{ Name, Mime string; Data []byte }{
		{"fixture.bin", "application/octet-stream", clear3},
	})
	if len(sealed3) != 132144 {
		failf("three-segment sealed len %d, want 132144", len(sealed3))
	}
	f.put("put-3seg", "sender uploads 3-segment sealed transfer (132144 bytes)", tid3, f.tablet.ID, box3, sealed3)
	_ = f.rc.expect(wire.TypeFileArrived).(*wire.FileArrived)

	// 1-segment transfer matching exact-size refusal (65536 clear -> 65552 sealed).
	clear1 := make([]byte, 65536)
	for i := range clear1 {
		clear1[i] = byte((i*19 + 5) & 0xff)
	}
	tid1 := f.r.newID()
	box1, _, sealed1 := f.sealTransfer("one-segment", tid1, []struct{ Name, Mime string; Data []byte }{
		{"one.bin", "application/octet-stream", clear1},
	})
	if len(sealed1) != wire.SealedSegmentSize {
		failf("one-segment sealed len %d, want %d", len(sealed1), wire.SealedSegmentSize)
	}
	f.put("put-1seg", "sender uploads 1-segment sealed transfer (65552 bytes)", tid1, f.tablet.ID, box1, sealed1)
	_ = f.rc.expect(wire.TypeFileArrived).(*wire.FileArrived)

	var cases []fileResumeCase

	fetchOK := func(name, stream, purpose, tid string, stored []byte, reqOff *int64) {
		gs := f.r.hello(f.tr, stream, purpose, f.tablet.ID, f.tabletTok)
		gs.send(&wire.FileGet{TransferID: tid, Offset: reqOff})
		fd := gs.expect(wire.TypeFileData).(*wire.FileData)
		var eff int64
		if reqOff != nil {
			eff = *reqOff
			if fd.Offset == nil || *fd.Offset != eff {
				failf("%s: file-data offset=%v want %d", name, fd.Offset, eff)
			}
		} else if fd.Offset != nil {
			failf("%s: omitted offset echoed offset=%d", name, *fd.Offset)
		}
		if fd.Size != int64(len(stored)) {
			failf("%s: file-data size=%d want %d", name, fd.Size, len(stored))
		}
		want := stored[eff:]
		gs.stopRecording()
		got := gs.readRaw("raw sealed slice bytes", len(want))
		gs.startRecording()
		gs.expectClosed()
		if !bytes.Equal(got, want) {
			failf("%s: raw bytes differ from stored[%d:]", name, eff)
		}
		f.tr.note(fmt.Sprintf("%s: served %d raw bytes (sha256 %s) from offset %d of %d", name, len(got), sumHex(got), eff, len(stored)))
		cases = append(cases, fileResumeCase{
			Name: name, Stream: stream, StoredSize: int64(len(stored)),
			RequestedOffset: reqOff, ServedOffset: fd.Offset, OffsetEmitted: fd.Offset != nil,
			RawBytesLength: len(got), RawBytesSHA256: sumHex(got), Expect: "file-data",
		})
	}

	refuseCase := func(name, stream, purpose, tid string, storedSize int64, reqOff int64, want wire.Reason) {
		gs := f.r.hello(f.tr, stream, purpose, f.tablet.ID, f.tabletTok)
		off := reqOff
		gs.send(&wire.FileGet{TransferID: tid, Offset: &off})
		gs.expectRefused(want)
		gs.expectClosed()
		cases = append(cases, fileResumeCase{
			Name: name, Stream: stream, StoredSize: storedSize,
			RequestedOffset: &off, Expect: "refused:" + string(want),
		})
	}

	fetchOK("offset-omitted-parity", "get-omitted", "omitted offset serves full blob without offset member (1.36 parity)", tid3, sealed3, nil)
	fetchOK("offset-zero-explicit", "get-zero", "explicit offset 0 serves full blob and echoes offset:0", tid3, sealed3, int64Ptr(0))
	fetchOK("resume-segment-1", "get-seg1", "resume at sealed border 65552 (segment index 1)", tid3, sealed3, int64Ptr(wire.SealedSegmentSize))
	fetchOK("resume-segment-2-last", "get-seg2", "resume at sealed border 131104 (final segment index 2)", tid3, sealed3, int64Ptr(2*wire.SealedSegmentSize))

	refuseCase("offset-clear-border-65536", "get-bad-65536", "clear-byte border 65536 is refused invalid-payload", tid3, int64(len(sealed3)), 65536, wire.ReasonInvalidPayload)
	refuseCase("offset-one-byte", "get-bad-1", "offset 1 is refused invalid-payload", tid3, int64(len(sealed3)), 1, wire.ReasonInvalidPayload)
	refuseCase("offset-past-end", "get-past-end", "border offset 196656 past 132144 is refused invalid-payload", tid3, int64(len(sealed3)), 3*wire.SealedSegmentSize, wire.ReasonInvalidPayload)
	refuseCase("offset-equal-to-size", "get-equal-size", "border offset 65552 equal to 65552-byte transfer is refused invalid-payload", tid1, int64(len(sealed1)), wire.SealedSegmentSize, wire.ReasonInvalidPayload)

	missingID := f.r.newID()
	refuseCase("check-order-not-found-before-invalid-payload", "get-missing-bad-off", "not-found is checked before invalid-payload", missingID, 0, 1, wire.ReasonNotFound)

	// Negative offset invalid envelope closes stream silently per section 7.1.
	gs := f.r.hello(f.tr, "get-negative", "negative offset closes stream silently per section 7.1", f.tablet.ID, f.tabletTok)
	negBody := fmt.Sprintf(`{"schemaVersion":2,"type":"file-get","transferId":%q,"offset":-65552}`, tid3)
	gs.sendFrameBeforeClose(rawEnvelopeFrame(negBody))
	gs.expectClosed()
	negOff := int64(-wire.SealedSegmentSize)
	cases = append(cases, fileResumeCase{
		Name: "negative-offset-invalid-envelope", Stream: "get-negative", StoredSize: int64(len(sealed3)),
		RequestedOffset: &negOff, Expect: "close",
	})

	return f.tr, cases
}
