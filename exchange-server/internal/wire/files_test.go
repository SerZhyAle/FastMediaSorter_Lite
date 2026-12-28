package wire

import (
	"encoding/json"
	"strings"
	"testing"
)

func fileSamples() []struct {
	name string
	e    Envelope
	json string
} {
	head := func(typ string) string { return `{"schemaVersion":2,"type":"` + typ + `"` }
	id := `"transferId":"` + idA + `"`
	at := "2026-12-14T00:00:00Z"
	return []struct {
		name string
		e    Envelope
		json string
	}{
		{"file-put", &FilePut{TransferID: idA, TargetDeviceID: idB, Size: 1234, Box: json.RawMessage(sampleBox)},
			head("file-put") + `,` + id + `,"targetDeviceId":"` + idB + `","size":1234,"box":` + sampleBox + `}`},
		{"file-ready", &FileReady{}, head("file-ready") + `}`},
		{"file-stored", &FileStored{TransferID: idA, StoredAt: at},
			head("file-stored") + `,` + id + `,"storedAt":"` + at + `"}`},
		{"file-arrived", &FileArrived{Count: 2}, head("file-arrived") + `,"count":2}`},
		{"file-arrived-zero", &FileArrived{}, head("file-arrived") + `,"count":0}`},
		{"file-status-delivered", &FileStatus{TransferID: idA, Stage: FileStageDelivered, At: at},
			head("file-status") + `,` + id + `,"stage":"delivered","at":"` + at + `"}`},
		{"file-status-cancelled", &FileStatus{TransferID: idA, Stage: FileStageCancelled, At: at},
			head("file-status") + `,` + id + `,"stage":"cancelled","at":"` + at + `"}`},
		{"file-list", &FileList{Since: int64p(0)}, head("file-list") + `,"since":0}`},
		{"file-queue", &FileQueue{More: true, Records: []FileQueueRecord{{TransferID: idA, Size: 1234,
			StoredAt: at, SourceDeviceID: idC, Box: json.RawMessage(sampleBox)}}},
			head("file-queue") + `,"records":[{` + id + `,"size":1234,"storedAt":"` + at + `","sourceDeviceId":"` +
				idC + `","box":` + sampleBox + `}],"more":true}`},
		{"file-queue-empty", &FileQueue{}, head("file-queue") + `,"records":[],"more":false}`},
		{"file-outgoing", &FileOutgoing{Since: int64p(1)}, head("file-outgoing") + `,"since":1}`},
		{"file-outgoing-list", &FileOutgoingList{More: false, Records: []FileOutgoingRecord{{TransferID: idA, TargetDeviceID: idB, Size: 1234,
			StoredAt: at, Stage: FileStageStored, Box: json.RawMessage(sampleBox)}}},
			head("file-outgoing-list") + `,"records":[{` + id + `,"targetDeviceId":"` + idB + `","size":1234,"storedAt":"` + at +
				`","stage":"stored","box":` + sampleBox + `}],"more":false}`},
		{"file-outgoing-list-empty", &FileOutgoingList{}, head("file-outgoing-list") + `,"records":[],"more":false}`},
		{"file-get", &FileGet{TransferID: idA}, head("file-get") + `,` + id + `}`},
		{"file-get-offset-zero", &FileGet{TransferID: idA, Offset: int64p(0)}, head("file-get") + `,` + id + `,"offset":0}`},
		{"file-get-offset", &FileGet{TransferID: idA, Offset: int64p(SealedSegmentSize)}, head("file-get") + `,` + id + `,"offset":65552}`},
		{"file-data", &FileData{TransferID: idA, Size: 1234, Box: json.RawMessage(sampleBox)},
			head("file-data") + `,` + id + `,"size":1234,"box":` + sampleBox + `}`},
		{"file-data-offset-zero", &FileData{TransferID: idA, Size: 1234, Offset: int64p(0), Box: json.RawMessage(sampleBox)},
			head("file-data") + `,` + id + `,"size":1234,"offset":0,"box":` + sampleBox + `}`},
		{"file-data-offset", &FileData{TransferID: idA, Size: 132144, Offset: int64p(SealedSegmentSize), Box: json.RawMessage(sampleBox)},
			head("file-data") + `,` + id + `,"size":132144,"offset":65552,"box":` + sampleBox + `}`},
		{"file-ack", &FileAck{TransferID: idA}, head("file-ack") + `,` + id + `}`},
		{"file-cancel", &FileCancel{TransferID: idA}, head("file-cancel") + `,` + id + `}`},
		{"file-ok", &FileOK{TransferID: idA, StoredAt: at}, head("file-ok") + `,` + id + `,"storedAt":"` + at + `"}`},
		{"file-state", &FileState{TransferIDs: []string{idA, idB}},
			head("file-state") + `,"transferIds":["` + idA + `","` + idB + `"]}`},
		{"file-states", &FileStates{Records: []FileStateRecord{{TransferID: idA, Stage: FileStageStored, At: at},
			{TransferID: idB, Stage: FileStageDelivered, At: at}}},
			head("file-states") + `,"records":[{` + id + `,"stage":"stored","at":"` + at + `"},{"transferId":"` + idB + `","stage":"delivered","at":"` + at + `"}]}`},
		{"file-states-empty", &FileStates{}, head("file-states") + `,"records":[]}`},
	}
}

func TestTheFileNamesAreTheOnesOfTheContract(t *testing.T) {
	for _, p := range [][2]string{
		{TypeFilePut, "file-put"}, {TypeFileReady, "file-ready"}, {TypeFileStored, "file-stored"},
		{TypeFileArrived, "file-arrived"}, {TypeFileStatus, "file-status"},
		{TypeFileList, "file-list"}, {TypeFileQueue, "file-queue"},
		{TypeFileOutgoing, "file-outgoing"}, {TypeFileOutgoingList, "file-outgoing-list"},
		{TypeFileGet, "file-get"}, {TypeFileData, "file-data"},
		{TypeFileAck, "file-ack"}, {TypeFileCancel, "file-cancel"}, {TypeFileOK, "file-ok"},
		{TypeFileState, "file-state"}, {TypeFileStates, "file-states"},
		{FeatureFiles, "files"}, {FeatureFileResume, "file-resume"}, {RoleFileInbox, "file-inbox"},
		{FileStageStored, "stored"}, {FileStageDelivered, "delivered"}, {FileStageCancelled, "cancelled"},
	} {
		if p[0] != p[1] {
			t.Errorf("got %q, want %q", p[0], p[1])
		}
	}
	known := false
	for _, r := range KnownRoles {
		known = known || r == RoleFileInbox
	}
	if !known {
		t.Error("enroll would drop role `file-inbox`")
	}
	for _, s := range fileSamples() {
		body, err := Encode(s.e)
		if err != nil {
			t.Fatalf("%s encode: %v", s.name, err)
		}
		if string(body) != s.json {
			t.Errorf("%s:\n got  %s\n want %s", s.name, body, s.json)
		}
		if _, err := Decode(body); err != nil {
			t.Errorf("%s decode: %v", s.name, err)
		}
	}
}

func TestFileFramesValidationNegatives(t *testing.T) {
	badIDs := []string{"", "short", strings.Repeat("A", 21) + "B", "not-valid-base64url!!"}
	for _, bad := range badIDs {
		if err := (&FilePut{TransferID: bad, TargetDeviceID: idB, Size: 1, Box: json.RawMessage(sampleBox)}).validate(); err == nil {
			t.Errorf("FilePut accepted bad transferId %q", bad)
		}
		if err := (&FileGet{TransferID: bad}).validate(); err == nil {
			t.Errorf("FileGet accepted bad transferId %q", bad)
		}
	}
	if err := (&FilePut{TransferID: idA, TargetDeviceID: idB, Size: 0, Box: json.RawMessage(sampleBox)}).validate(); err == nil {
		t.Error("FilePut accepted size 0")
	}
	if err := (&FilePut{TransferID: idA, TargetDeviceID: idB, Size: 16, Box: json.RawMessage(`[]`)}).validate(); err == nil {
		t.Error("FilePut accepted non-object box")
	}
	if err := (&FileList{}).validate(); err == nil {
		t.Error("FileList accepted nil since")
	}
	if err := (&FileOutgoing{}).validate(); err == nil {
		t.Error("FileOutgoing accepted nil since")
	}
	tooMany := make([]string, MaxFileStateIDs+1)
	for i := range tooMany {
		tooMany[i] = idA
	}
	if err := (&FileState{TransferIDs: tooMany}).validate(); err == nil {
		t.Error("FileState accepted >64 ids")
	}
	if err := (&FileStatus{TransferID: idA, Stage: FileStageStored, At: "2026-12-14T00:00:00Z"}).validate(); err == nil {
		t.Error("FileStatus accepted non-terminal stage stored")
	}
	if SealedSegmentSize != 65552 {
		t.Errorf("SealedSegmentSize = %d, want 65552", SealedSegmentSize)
	}
}

func TestFileResumeOffsetGrammarAndFeatureCoupling(t *testing.T) {
	// Valid file-get with absent, zero, and positive integer offset.
	for _, tc := range []struct {
		name string
		raw  string
		want *int64
	}{
		{"absent", `{"schemaVersion":2,"type":"file-get","transferId":"` + idA + `"}`, nil},
		{"zero", `{"schemaVersion":2,"type":"file-get","transferId":"` + idA + `","offset":0}`, int64p(0)},
		{"segment-border", `{"schemaVersion":2,"type":"file-get","transferId":"` + idA + `","offset":65552}`, int64p(65552)},
	} {
		e, err := Decode([]byte(tc.raw))
		if err != nil {
			t.Fatalf("%s: decode failed: %v", tc.name, err)
		}
		fg := e.(*FileGet)
		if (fg.Offset == nil) != (tc.want == nil) || (tc.want != nil && *fg.Offset != *tc.want) {
			t.Fatalf("%s: offset=%v want=%v", tc.name, fg.Offset, tc.want)
		}
	}

	// Invalid offset JSON values must fail Decode (7.1 stream close).
	for _, bad := range []struct {
		name string
		val  string
	}{
		{"negative", `-65552`},
		{"minus-one", `-1`},
		{"fractional", `1.5`},
		{"fractional-zero", `65552.0`},
		{"exponent", `1e2`},
		{"string", `"65552"`},
		{"bool-true", `true`},
		{"bool-false", `false`},
		{"null", `null`},
		{"array", `[]`},
		{"object", `{}`},
		{"overflow", `99999999999999999999999`},
		{"leading-zero", `01`},
	} {
		raw := `{"schemaVersion":2,"type":"file-get","transferId":"` + idA + `","offset":` + bad.val + `}`
		if _, err := Decode([]byte(raw)); err == nil {
			t.Errorf("FileGet Decode accepted invalid offset %s (%s)", bad.name, bad.val)
		}
	}

	// Direct struct validation negatives.
	if err := (&FileGet{TransferID: idA, Offset: int64p(-1)}).validate(); err == nil {
		t.Error("FileGet accepted negative offset")
	}
	if err := (&FileData{TransferID: idA, Size: 65552, Offset: int64p(-1), Box: json.RawMessage(sampleBox)}).validate(); err == nil {
		t.Error("FileData accepted negative offset")
	}
	if err := (&FileData{TransferID: idA, Size: 65552, Offset: int64p(65552), Box: json.RawMessage(sampleBox)}).validate(); err == nil {
		t.Error("FileData accepted offset == size")
	}
	if err := (&FileData{TransferID: idA, Size: 65552, Offset: int64p(131104), Box: json.RawMessage(sampleBox)}).validate(); err == nil {
		t.Error("FileData accepted offset > size")
	}
	if err := (&FileData{TransferID: idA, Size: 65552, Offset: int64p(0), Box: json.RawMessage(sampleBox)}).validate(); err != nil {
		t.Errorf("FileData rejected offset 0: %v", err)
	}

	// WelcomeBody feature coupling: file-resume requires both files and sealed.
	for _, tc := range []struct {
		name     string
		features []string
		wantOK   bool
	}{
		{"alone", []string{FeatureFileResume}, false},
		{"files-only", []string{FeatureFiles, FeatureFileResume}, false},
		{"sealed-only", []string{FeatureSealed, FeatureFileResume}, false},
		{"files-and-sealed", []string{FeatureSealed, FeatureFiles, FeatureFileResume}, true},
		{"no-resume", []string{FeatureSealed, FeatureFiles}, true},
	} {
		w := &Welcome{WelcomeBody: WelcomeBody{Features: tc.features}}
		err := w.validate()
		if (err == nil) != tc.wantOK {
			t.Errorf("Welcome features %v (%s): err=%v wantOK=%v", tc.features, tc.name, err, tc.wantOK)
		}
	}
}
