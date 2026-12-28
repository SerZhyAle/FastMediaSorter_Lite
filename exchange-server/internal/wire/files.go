package wire

import (
	"bytes"
	"encoding/json"
	"errors"
	"strings"
)

// This file is the targeted sealed file-transfer channel of DEVICE-EXCHANGE 1.36 (items HT to HZ, FMSWIN-0801):
// a sender uploads sealed file bytes on a data stream (`file-put` -> `file-ready` -> `file-stored`) addressed to a
// specific enrolled device with the `file-inbox` role; the receiver lists (`file-list`), fetches (`file-get`), and
// acknowledges (`file-ack`), which deletes the sealed bytes immediately and pushes `file-status` to the sender; the
// sender may query (`file-outgoing`, `file-state`) and cancel (`file-cancel`). The server never opens a box (item DQ):
// every `box` below is kept byte-for-byte as one JSON object.
const (
	TypeFilePut          = "file-put"
	TypeFileReady        = "file-ready"
	TypeFileStored       = "file-stored"
	TypeFileArrived      = "file-arrived"
	TypeFileStatus       = "file-status"
	TypeFileList         = "file-list"
	TypeFileQueue        = "file-queue"
	TypeFileOutgoing     = "file-outgoing"
	TypeFileOutgoingList = "file-outgoing-list"
	TypeFileGet          = "file-get"
	TypeFileData         = "file-data"
	TypeFileAck          = "file-ack"
	TypeFileCancel       = "file-cancel"
	TypeFileOK           = "file-ok"
	TypeFileState        = "file-state"
	TypeFileStates       = "file-states"

	// FeatureFiles is the `welcome`/`enrolled` feature of item HT: listed only together with FeatureSealed
	// and only when the server holds the file store.
	FeatureFiles = "files"
	// FeatureFileResume is the `welcome`/`enrolled` feature of DEVICE-EXCHANGE 1.45 item JC: listed only
	// together with FeatureFiles and FeatureSealed when `file-get` supports segment-aligned `offset` resume.
	FeatureFileResume = "file-resume"
	// SealedSegmentSize is the fixed sealed segment stride of item HU / item JC: 65536 clear bytes plus a
	// 16-byte AES-256-GCM tag.
	SealedSegmentSize = 65536 + 16
	// RoleFileInbox is the device role of item HT: a device that receives sealed file transfers declares it at
	// enroll. It is a gate for receiver frames and for target eligibility (`no-receiver`).
	RoleFileInbox = "file-inbox"

	// The stages of a file transfer as the server reports them (items HT, HU, HV).
	FileStageStored    = "stored"
	FileStageDelivered = "delivered"
	FileStageCancelled = "cancelled"

	// MaxFileStateIDs is the bound of item HV on `transferIds` in one `file-state`.
	MaxFileStateIDs = 64
	// MaxFileBoxBytes is the longest `box` a `file-put` may carry (96 KiB, matching ticket-put; item HU).
	MaxFileBoxBytes = 96 * 1024
)

// CheckFileBox reports whether raw is one valid JSON object. Nothing inside it is read (item DQ).
func CheckFileBox(raw json.RawMessage) error {
	if len(raw) == 0 || raw[0] != '{' {
		return errors.New("a file box is one JSON object")
	}
	if !json.Valid(raw) {
		return errors.New("a file box is not valid JSON")
	}
	return nil
}

// FilePut opens a put on a data stream (item HV).
type FilePut struct {
	Head
	TransferID     string          `json:"transferId"`
	TargetDeviceID string          `json:"targetDeviceId"`
	Size           int64           `json:"size"`
	Box            json.RawMessage `json:"box"`
}

func (*FilePut) TypeName() string { return TypeFilePut }

// FileReady answers a `file-put` that passed preflight; exactly Size raw bytes follow.
type FileReady struct{ Head }

func (*FileReady) TypeName() string { return TypeFileReady }

// FileStored answers a committed put (item HV).
type FileStored struct {
	Head
	TransferID string `json:"transferId"`
	StoredAt   string `json:"storedAt"`
}

func (*FileStored) TypeName() string { return TypeFileStored }

// FileArrived is the unsolicited arrival hint pushed to a target device (item HV).
type FileArrived struct {
	Head
	Count int `json:"count"`
}

func (*FileArrived) TypeName() string { return TypeFileArrived }

// FileStatus is the unsolicited terminal transition push sent to the sender (item HV).
type FileStatus struct {
	Head
	TransferID string `json:"transferId"`
	Stage      string `json:"stage"`
	At         string `json:"at"`
}

func (*FileStatus) TypeName() string { return TypeFileStatus }

// FileList asks for stored incoming transfers addressed to the caller (item HV).
type FileList struct {
	Head
	Since *int64 `json:"since"`
}

func (*FileList) TypeName() string { return TypeFileList }

// FileQueueRecord is one incoming transfer in `file-queue` (item HV).
type FileQueueRecord struct {
	TransferID     string          `json:"transferId"`
	Size           int64           `json:"size"`
	StoredAt       string          `json:"storedAt"`
	SourceDeviceID string          `json:"sourceDeviceId"`
	Box            json.RawMessage `json:"box"`
}

// FileQueue answers `file-list`, oldest first.
type FileQueue struct {
	Head
	Records []FileQueueRecord `json:"records"`
	More    bool              `json:"more"`
}

func (*FileQueue) TypeName() string { return TypeFileQueue }

// FileOutgoing asks for retained outgoing transfers sent by the caller (item HV).
type FileOutgoing struct {
	Head
	Since *int64 `json:"since"`
}

func (*FileOutgoing) TypeName() string { return TypeFileOutgoing }

// FileOutgoingRecord is one outgoing transfer in `file-outgoing-list` (item HV).
type FileOutgoingRecord struct {
	TransferID     string          `json:"transferId"`
	TargetDeviceID string          `json:"targetDeviceId"`
	Size           int64           `json:"size"`
	StoredAt       string          `json:"storedAt"`
	Stage          string          `json:"stage"`
	Box            json.RawMessage `json:"box"`
}

// FileOutgoingList answers `file-outgoing`, oldest first.
type FileOutgoingList struct {
	Head
	Records []FileOutgoingRecord `json:"records"`
	More    bool                 `json:"more"`
}

func (*FileOutgoingList) TypeName() string { return TypeFileOutgoingList }

// FileGet fetches the sealed bytes of one transfer on a data stream (item HV, 1.45 item JC).
type FileGet struct {
	Head
	TransferID string `json:"transferId"`
	Offset     *int64 `json:"offset,omitempty"`
}

func (*FileGet) TypeName() string { return TypeFileGet }

func isNonNegJSONInt(raw []byte) bool {
	if len(raw) == 0 {
		return false
	}
	for _, b := range raw {
		if b < '0' || b > '9' {
			return false
		}
	}
	return true
}

// UnmarshalJSON rejects explicit null, fractional, exponential, negative, or non-numeric `offset`
// values before encoding/json can coerce null into an absent pointer (DEVICE-EXCHANGE 1.45 item JC).
func (e *FileGet) UnmarshalJSON(data []byte) error {
	var raw map[string]json.RawMessage
	if err := json.Unmarshal(data, &raw); err != nil {
		return err
	}
	for k, v := range raw {
		if strings.EqualFold(k, "offset") {
			if !isNonNegJSONInt(bytes.TrimSpace(v)) {
				return errors.New("offset must be a non-negative integer")
			}
		}
	}
	type alias FileGet
	var a alias
	if err := json.Unmarshal(data, &a); err != nil {
		return err
	}
	*e = FileGet(a)
	return nil
}

// FileData answers `file-get`: the total sealed size, optional served offset, and box, followed immediately
// by Size - effectiveOffset raw bytes (item HV, 1.45 item JC).
type FileData struct {
	Head
	TransferID string          `json:"transferId"`
	Size       int64           `json:"size"`
	Offset     *int64          `json:"offset,omitempty"`
	Box        json.RawMessage `json:"box"`
}

func (*FileData) TypeName() string { return TypeFileData }

// FileAck confirms the receiver wrote and verified all files (item HV).
type FileAck struct {
	Head
	TransferID string `json:"transferId"`
}

func (*FileAck) TypeName() string { return TypeFileAck }

// FileCancel cancels a stored transfer from its sender (item HV).
type FileCancel struct {
	Head
	TransferID string `json:"transferId"`
}

func (*FileCancel) TypeName() string { return TypeFileCancel }

// FileOK answers `file-ack` and `file-cancel` (item HV).
type FileOK struct {
	Head
	TransferID string `json:"transferId"`
	StoredAt   string `json:"storedAt"`
}

func (*FileOK) TypeName() string { return TypeFileOK }

// FileState queries stages for up to 64 sender transfers (item HV).
type FileState struct {
	Head
	TransferIDs []string `json:"transferIds"`
}

func (*FileState) TypeName() string { return TypeFileState }

// FileStateRecord is one entry in `file-states` (item HV).
type FileStateRecord struct {
	TransferID string `json:"transferId"`
	Stage      string `json:"stage"`
	At         string `json:"at"`
}

// FileStates answers `file-state`.
type FileStates struct {
	Head
	Records []FileStateRecord `json:"records"`
}

func (*FileStates) TypeName() string { return TypeFileStates }

// --- validation ---

func validFileStage(stage string) bool {
	switch stage {
	case FileStageStored, FileStageDelivered, FileStageCancelled:
		return true
	}
	return false
}

func (e *FilePut) validate() error {
	if !ValidID(e.TransferID) {
		return errors.New("transferId is not an id")
	}
	if err := required("targetDeviceId", e.TargetDeviceID, maxTunnelID); err != nil {
		return err
	}
	if e.Size < 1 {
		return errors.New("size is at least 1")
	}
	if err := CheckFileBox(e.Box); err != nil {
		return errors.New("a file transfer needs a box")
	}
	return nil
}

func (e *FileStored) validate() error {
	if !ValidID(e.TransferID) {
		return errors.New("transferId is not an id")
	}
	if _, err := ParseTime(e.StoredAt); err != nil {
		return errors.New("storedAt is not a time")
	}
	return nil
}

func (e *FileArrived) validate() error {
	if e.Count < 0 {
		return errors.New("count is at least 0")
	}
	return nil
}

func (e *FileStatus) validate() error {
	if !ValidID(e.TransferID) {
		return errors.New("transferId is not an id")
	}
	if e.Stage != FileStageDelivered && e.Stage != FileStageCancelled {
		return errors.New("stage is delivered or cancelled")
	}
	if _, err := ParseTime(e.At); err != nil {
		return errors.New("at is not a time")
	}
	return nil
}

func (e *FileList) validate() error {
	if e.Since == nil {
		return errors.New("since is required")
	}
	if *e.Since < 0 {
		return errors.New("since is at least 0")
	}
	return nil
}

func (r *FileQueueRecord) validate() error {
	if !ValidID(r.TransferID) {
		return errors.New("transferId is not an id")
	}
	if r.Size < 1 {
		return errors.New("size is at least 1")
	}
	if _, err := ParseTime(r.StoredAt); err != nil {
		return errors.New("storedAt is not a time")
	}
	if err := required("sourceDeviceId", r.SourceDeviceID, maxTunnelID); err != nil {
		return err
	}
	return CheckFileBox(r.Box)
}

func (e *FileQueue) validate() error {
	for i := range e.Records {
		if err := e.Records[i].validate(); err != nil {
			return err
		}
	}
	return nil
}

func (e *FileOutgoing) validate() error {
	if e.Since == nil {
		return errors.New("since is required")
	}
	if *e.Since < 0 {
		return errors.New("since is at least 0")
	}
	return nil
}

func (r *FileOutgoingRecord) validate() error {
	if !ValidID(r.TransferID) {
		return errors.New("transferId is not an id")
	}
	if err := required("targetDeviceId", r.TargetDeviceID, maxTunnelID); err != nil {
		return err
	}
	if r.Size < 1 {
		return errors.New("size is at least 1")
	}
	if _, err := ParseTime(r.StoredAt); err != nil {
		return errors.New("storedAt is not a time")
	}
	if !validFileStage(r.Stage) {
		return errors.New("stage is stored, delivered or cancelled")
	}
	return CheckFileBox(r.Box)
}

func (e *FileOutgoingList) validate() error {
	for i := range e.Records {
		if err := e.Records[i].validate(); err != nil {
			return err
		}
	}
	return nil
}

func (e *FileGet) validate() error {
	if !ValidID(e.TransferID) {
		return errors.New("transferId is not an id")
	}
	if e.Offset != nil && *e.Offset < 0 {
		return errors.New("offset must be 0 or more")
	}
	return nil
}

func (e *FileData) validate() error {
	if !ValidID(e.TransferID) {
		return errors.New("transferId is not an id")
	}
	if e.Size < 1 {
		return errors.New("size is at least 1")
	}
	if e.Offset != nil && (*e.Offset < 0 || *e.Offset >= e.Size) {
		return errors.New("offset must be 0 or more and less than size")
	}
	return CheckFileBox(e.Box)
}

func (e *FileAck) validate() error {
	if !ValidID(e.TransferID) {
		return errors.New("transferId is not an id")
	}
	return nil
}

func (e *FileCancel) validate() error {
	if !ValidID(e.TransferID) {
		return errors.New("transferId is not an id")
	}
	return nil
}

func (e *FileOK) validate() error {
	if !ValidID(e.TransferID) {
		return errors.New("transferId is not an id")
	}
	if _, err := ParseTime(e.StoredAt); err != nil {
		return errors.New("storedAt is not a time")
	}
	return nil
}

func (e *FileState) validate() error {
	if len(e.TransferIDs) < 1 || len(e.TransferIDs) > MaxFileStateIDs {
		return errors.New("transferIds holds 1 to 64 ids")
	}
	for _, id := range e.TransferIDs {
		if !ValidID(id) {
			return errors.New("a transferId is not an id")
		}
	}
	return nil
}

func (e *FileStates) validate() error {
	for _, r := range e.Records {
		if !ValidID(r.TransferID) {
			return errors.New("transferId is not an id")
		}
		if !validFileStage(r.Stage) {
			return errors.New("stage is stored, delivered or cancelled")
		}
		if _, err := ParseTime(r.At); err != nil {
			return errors.New("at is not a time")
		}
	}
	return nil
}
