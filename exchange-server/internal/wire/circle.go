package wire

import (
	"bytes"
	"encoding/json"
	"errors"
	"strconv"
)

// Personal access circle (DEVICE-EXCHANGE 1.43 section 67, items IS, IT, IV, IW;
// PERSONAL-ACCESS-CIRCLE-2026-12-26.md sections 2, 3, and 7).
//
// The server stores and relays circle records and boxes opaquely: it never opens a box,
// never validates an HMAC tag (it does not hold circleSecret), and adds zero section 7.10
// refusal reasons.
const (
	// FeatureCircle is the `welcome.features` and `enrolled.features` entry of item IS.
	// It is listed ONLY together with FeatureSealed (item DP).
	FeatureCircle = "circle"

	// CapabilityCircle is the device capability of item IS.
	// Only a device declaring E2ECapability (`e2e-v1`) may declare it.
	CapabilityCircle = "circle-v1"

	// CircleRecordVersion is the only `v` of a device record `circle` member (item IT).
	CircleRecordVersion = 1

	// MaxCircleRecordBytes is the maximum serialized JSON size of a device record `circle` member (item IT).
	MaxCircleRecordBytes = 256

	// MaxCircleClearBytes is the maximum UTF-8 clear payload size inside a circle HPKE Auth box (item IV).
	MaxCircleClearBytes = 65536

	// MaxCircleBoxBytes is the maximum serialized wire JSON size of a circle `box` (96 KiB, item IV).
	MaxCircleBoxBytes = 98304

	// MaxCircleSecretRecipients is the maximum recipients in a `secret` box (item DH, item IV).
	MaxCircleSecretRecipients = 40

	// Circle box kinds (item IV).
	CircleBoxKindJoin   = "join"
	CircleBoxKindSecret = "secret"

	// Circle SAS abort reasons (PERSONAL-ACCESS-CIRCLE-2026-12-26.md section 5.1 and 7.2).
	CircleSASAbortMismatch = "mismatch"
	CircleSASAbortDeclined = "declined"
	CircleSASAbortExpired  = "expired"

	// Circle control-stream envelope types (item IV, section 7.2).
	TypeCircleRecordPut   = "circle-record-put"
	TypeCircleJoinRequest = "circle-join-request"
	TypeCircleSASStart    = "circle-sas-start"
	TypeCircleSASAccept   = "circle-sas-accept"
	TypeCircleSASReveal   = "circle-sas-reveal"
	TypeCircleSASAbort    = "circle-sas-abort"
	TypeCircleBoxPut      = "circle-box-put"
	TypeCircleBoxArrived  = "circle-box-arrived"
	TypeCircleBoxList     = "circle-box-list"
	TypeCircleBoxQueue    = "circle-box-queue"
	TypeCircleBoxAck      = "circle-box-ack"
	TypeCircleOK          = "circle-ok"
)

// ValidBase64URL16 reports whether s is exactly 22 chars of strict unpadded base64url decoding to 16 bytes.
func ValidBase64URL16(s string) bool { return ValidID(s) }

// ValidBase64URL32 reports whether s is exactly 43 chars of strict unpadded base64url decoding to 32 bytes.
func ValidBase64URL32(s string) bool { return ValidToken(s) }

// ValidCircleEpochString parses a canonical decimal uint32 epoch in 1..4294967295 with no leading zeros.
func ValidCircleEpochString(s string) (uint32, bool) {
	if len(s) == 0 || len(s) > 10 {
		return 0, false
	}
	if s[0] < '1' || s[0] > '9' {
		return 0, false
	}
	for i := 1; i < len(s); i++ {
		if s[i] < '0' || s[i] > '9' {
			return 0, false
		}
	}
	n, err := strconv.ParseUint(s, 10, 32)
	if err != nil || n == 0 {
		return 0, false
	}
	return uint32(n), true
}

// CheckCircleBox checks that raw is one valid JSON object. Nothing inside it is read (item DQ).
// Box byte-size ceiling enforcement is done separately by CheckCircleBoxSize so handlers can answer
// `refused {reason: "limit-reached"}` rather than closing the stream during Decode.
func CheckCircleBox(raw json.RawMessage) error {
	trimmed := bytes.TrimSpace(raw)
	if len(trimmed) == 0 || trimmed[0] != '{' {
		return errors.New("a circle box is one JSON object")
	}
	if !json.Valid(trimmed) {
		return errors.New("a circle box is not valid JSON")
	}
	return nil
}

// CheckCircleBoxSize checks that raw is one valid JSON object and at most MaxCircleBoxBytes bytes.
func CheckCircleBoxSize(raw json.RawMessage) error {
	if err := CheckCircleBox(raw); err != nil {
		return err
	}
	if len(raw) > MaxCircleBoxBytes {
		return errors.New("a circle box exceeds 98304 bytes")
	}
	return nil
}

// CircleBoxQueueFitsFrame reports whether a single-record `circle-box-queue` frame fits within MaxFrameAuth.
func CircleBoxQueueFitsFrame(rec CircleBoxRecord) bool {
	body, err := Encode(&CircleBoxQueue{Records: []CircleBoxRecord{rec}, More: true})
	return err == nil && len(body) <= MaxFrameAuth
}

func validateCircleBoxMeta(kind, contextRef string, epoch *uint32) error {
	switch kind {
	case CircleBoxKindJoin:
		if epoch != nil {
			return errors.New("join box must omit epoch")
		}
		if !ValidBase64URL16(contextRef) {
			return errors.New("join contextRef must be 22-char base64url")
		}
		return nil
	case CircleBoxKindSecret:
		if epoch == nil || *epoch == 0 {
			return errors.New("secret box requires epoch >= 1")
		}
		parsed, ok := ValidCircleEpochString(contextRef)
		if !ok || parsed != *epoch {
			return errors.New("secret contextRef must match canonical decimal epoch")
		}
		return nil
	default:
		return errors.New("kind must be join or secret")
	}
}

func validateOptionalFromDeviceID(id string) error {
	if id != "" && !ValidID(id) {
		return errors.New("fromDeviceId is not an id")
	}
	return nil
}

// --- envelopes (section 7.2) ---

// CircleRecordPut updates or clears (`circle: null`) the caller's device-record `circle` member.
type CircleRecordPut struct {
	Head
	Circle json.RawMessage `json:"circle"`
}

// TypeName is "circle-record-put".
func (*CircleRecordPut) TypeName() string { return TypeCircleRecordPut }

func (e *CircleRecordPut) validate() error {
	trimmed := bytes.TrimSpace(e.Circle)
	if len(trimmed) == 0 {
		return errors.New("circle member is required")
	}
	if bytes.Equal(trimmed, []byte("null")) {
		return nil
	}
	return CheckCircleRecord(trimmed)
}

// CircleJoinRequest is a stateless live relay carrying a joiner's possession proof to the inviter.
type CircleJoinRequest struct {
	Head
	FromDeviceID string `json:"fromDeviceId,omitempty"`
	ToDeviceID   string `json:"toDeviceId"`
	LinkID       string `json:"linkId"`
	Proof        string `json:"proof"`
}

// TypeName is "circle-join-request".
func (*CircleJoinRequest) TypeName() string { return TypeCircleJoinRequest }

func (e *CircleJoinRequest) validate() error {
	if err := validateOptionalFromDeviceID(e.FromDeviceID); err != nil {
		return err
	}
	if !ValidID(e.ToDeviceID) {
		return errors.New("toDeviceId is not an id")
	}
	if !ValidBase64URL16(e.LinkID) {
		return errors.New("linkId must be 22-char base64url")
	}
	if !ValidBase64URL32(e.Proof) {
		return errors.New("proof must be 43-char base64url")
	}
	return nil
}

// CircleSASStart is a stateless live relay starting a commit-before-reveal SAS session.
type CircleSASStart struct {
	Head
	FromDeviceID string `json:"fromDeviceId,omitempty"`
	ToDeviceID   string `json:"toDeviceId"`
	SessionID    string `json:"sessionId"`
	Commit       string `json:"commit"`
}

// TypeName is "circle-sas-start".
func (*CircleSASStart) TypeName() string { return TypeCircleSASStart }

func (e *CircleSASStart) validate() error {
	if err := validateOptionalFromDeviceID(e.FromDeviceID); err != nil {
		return err
	}
	if !ValidID(e.ToDeviceID) {
		return errors.New("toDeviceId is not an id")
	}
	if !ValidBase64URL16(e.SessionID) {
		return errors.New("sessionId must be 22-char base64url")
	}
	if !ValidBase64URL32(e.Commit) {
		return errors.New("commit must be 43-char base64url")
	}
	return nil
}

// CircleSASAccept is a stateless live relay carrying the approver's nonceA.
type CircleSASAccept struct {
	Head
	FromDeviceID string `json:"fromDeviceId,omitempty"`
	ToDeviceID   string `json:"toDeviceId"`
	SessionID    string `json:"sessionId"`
	Nonce        string `json:"nonce"`
}

// TypeName is "circle-sas-accept".
func (*CircleSASAccept) TypeName() string { return TypeCircleSASAccept }

func (e *CircleSASAccept) validate() error {
	if err := validateOptionalFromDeviceID(e.FromDeviceID); err != nil {
		return err
	}
	if !ValidID(e.ToDeviceID) {
		return errors.New("toDeviceId is not an id")
	}
	if !ValidBase64URL16(e.SessionID) {
		return errors.New("sessionId must be 22-char base64url")
	}
	if !ValidBase64URL32(e.Nonce) {
		return errors.New("nonce must be 43-char base64url")
	}
	return nil
}

// CircleSASReveal is a stateless live relay carrying the joiner's revealed nonceB.
type CircleSASReveal struct {
	Head
	FromDeviceID string `json:"fromDeviceId,omitempty"`
	ToDeviceID   string `json:"toDeviceId"`
	SessionID    string `json:"sessionId"`
	Nonce        string `json:"nonce"`
}

// TypeName is "circle-sas-reveal".
func (*CircleSASReveal) TypeName() string { return TypeCircleSASReveal }

func (e *CircleSASReveal) validate() error {
	if err := validateOptionalFromDeviceID(e.FromDeviceID); err != nil {
		return err
	}
	if !ValidID(e.ToDeviceID) {
		return errors.New("toDeviceId is not an id")
	}
	if !ValidBase64URL16(e.SessionID) {
		return errors.New("sessionId must be 22-char base64url")
	}
	if !ValidBase64URL32(e.Nonce) {
		return errors.New("nonce must be 43-char base64url")
	}
	return nil
}

// CircleSASAbort is a stateless live relay aborting a SAS session.
type CircleSASAbort struct {
	Head
	FromDeviceID string `json:"fromDeviceId,omitempty"`
	ToDeviceID   string `json:"toDeviceId"`
	SessionID    string `json:"sessionId"`
	Reason       string `json:"reason"`
}

// TypeName is "circle-sas-abort".
func (*CircleSASAbort) TypeName() string { return TypeCircleSASAbort }

func (e *CircleSASAbort) validate() error {
	if err := validateOptionalFromDeviceID(e.FromDeviceID); err != nil {
		return err
	}
	if !ValidID(e.ToDeviceID) {
		return errors.New("toDeviceId is not an id")
	}
	if !ValidBase64URL16(e.SessionID) {
		return errors.New("sessionId must be 22-char base64url")
	}
	switch e.Reason {
	case CircleSASAbortMismatch, CircleSASAbortDeclined, CircleSASAbortExpired:
		return nil
	default:
		return errors.New("reason must be mismatch, declined or expired")
	}
}

// CircleBoxPut stores an opaque HPKE Auth box for one (`join`) or 1..40 (`secret`) recipients.
type CircleBoxPut struct {
	Head
	BoxID       string          `json:"boxId"`
	Kind        string          `json:"kind"`
	ContextRef  string          `json:"contextRef"`
	Epoch       *uint32         `json:"epoch,omitempty"`
	ToDeviceIDs []string        `json:"toDeviceIds"`
	Box         json.RawMessage `json:"box"`
}

// TypeName is "circle-box-put".
func (*CircleBoxPut) TypeName() string { return TypeCircleBoxPut }

func (e *CircleBoxPut) validate() error {
	if !ValidBase64URL16(e.BoxID) {
		return errors.New("boxId must be 22-char base64url")
	}
	if err := validateCircleBoxMeta(e.Kind, e.ContextRef, e.Epoch); err != nil {
		return err
	}
	if e.Kind == CircleBoxKindJoin {
		if len(e.ToDeviceIDs) != 1 {
			return errors.New("join box requires exactly 1 recipient")
		}
	} else {
		if len(e.ToDeviceIDs) < 1 || len(e.ToDeviceIDs) > MaxCircleSecretRecipients {
			return errors.New("secret box requires 1 to 40 recipients")
		}
	}
	seen := make(map[string]struct{}, len(e.ToDeviceIDs))
	for _, id := range e.ToDeviceIDs {
		if !ValidID(id) {
			return errors.New("recipient deviceId is not an id")
		}
		if _, dup := seen[id]; dup {
			return errors.New("duplicate recipient deviceId")
		}
		seen[id] = struct{}{}
	}
	return CheckCircleBox(e.Box)
}

// CircleBoxArrived is the unsolicited best-effort hint pushed to online recipients.
type CircleBoxArrived struct {
	Head
	Count int `json:"count"`
}

// TypeName is "circle-box-arrived".
func (*CircleBoxArrived) TypeName() string { return TypeCircleBoxArrived }

func (e *CircleBoxArrived) validate() error {
	if e.Count < 0 {
		return errors.New("count is at least 0")
	}
	return nil
}

// CircleBoxList asks for pending circle boxes for the caller starting at 0-based offset `since`.
type CircleBoxList struct {
	Head
	Since *int64 `json:"since"`
}

// TypeName is "circle-box-list".
func (*CircleBoxList) TypeName() string { return TypeCircleBoxList }

func (e *CircleBoxList) validate() error {
	if e.Since == nil || *e.Since < 0 {
		return errors.New("since is required and at least 0")
	}
	return nil
}

// CircleBoxRecord is one queued opaque box entry returned by `circle-box-queue`.
type CircleBoxRecord struct {
	BoxID          string          `json:"boxId"`
	Kind           string          `json:"kind"`
	ContextRef     string          `json:"contextRef"`
	Epoch          *uint32         `json:"epoch,omitempty"`
	StoredAt       string          `json:"storedAt"`
	SourceDeviceID string          `json:"sourceDeviceId"`
	Box            json.RawMessage `json:"box"`
}

func (r *CircleBoxRecord) validate() error {
	if !ValidBase64URL16(r.BoxID) {
		return errors.New("boxId must be 22-char base64url")
	}
	if err := validateCircleBoxMeta(r.Kind, r.ContextRef, r.Epoch); err != nil {
		return err
	}
	if _, err := ParseTime(r.StoredAt); err != nil {
		return errors.New("storedAt is not a time")
	}
	if !ValidID(r.SourceDeviceID) {
		return errors.New("sourceDeviceId is not an id")
	}
	return CheckCircleBox(r.Box)
}

// CircleBoxQueue answers `circle-box-list`, oldest first.
type CircleBoxQueue struct {
	Head
	Records []CircleBoxRecord `json:"records"`
	More    bool              `json:"more"`
}

// TypeName is "circle-box-queue".
func (*CircleBoxQueue) TypeName() string { return TypeCircleBoxQueue }

func (e *CircleBoxQueue) validate() error {
	for i := range e.Records {
		if err := e.Records[i].validate(); err != nil {
			return err
		}
	}
	return nil
}

// CircleBoxAck acknowledges receipt of a queued box for the caller.
type CircleBoxAck struct {
	Head
	BoxID string `json:"boxId"`
}

// TypeName is "circle-box-ack".
func (*CircleBoxAck) TypeName() string { return TypeCircleBoxAck }

func (e *CircleBoxAck) validate() error {
	if !ValidBase64URL16(e.BoxID) {
		return errors.New("boxId must be 22-char base64url")
	}
	return nil
}

// CircleOK answers circle control frames (`circle-record-put`, live relays, `circle-box-put`, `circle-box-ack`).
type CircleOK struct {
	Head
	BoxID    string `json:"boxId,omitempty"`
	StoredAt string `json:"storedAt,omitempty"`
}

// TypeName is "circle-ok".
func (*CircleOK) TypeName() string { return TypeCircleOK }

func (e *CircleOK) validate() error {
	if e.BoxID != "" && !ValidBase64URL16(e.BoxID) {
		return errors.New("boxId must be 22-char base64url")
	}
	if e.StoredAt != "" {
		if e.BoxID == "" {
			return errors.New("storedAt requires boxId")
		}
		if _, err := ParseTime(e.StoredAt); err != nil {
			return errors.New("storedAt is not a time")
		}
	}
	return nil
}
