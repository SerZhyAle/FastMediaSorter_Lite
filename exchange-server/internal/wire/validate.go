package wire

import (
	"bytes"
	"encoding/json"
	"errors"
	"fmt"
	"unicode"
	"unicode/utf8"
)

// Bounds on a value a frame may carry. They are checked by Decode so a handler never sees a member
// it would have to bound itself; a violation closes the stream like any malformed frame (161).
const (
	maxLogin       = 256 // far above the 64 an account may have: a longer one is simply unknown
	maxPassword    = 1024
	maxCode        = 64
	maxToken       = 128
	maxDeviceName  = 64
	maxProduct     = 32
	maxPlatform    = 32
	maxVersion     = 64
	maxContentType = 128
	maxTunnelID    = 64
	maxRoles       = 8

	// A broadcast's `verifiers` (item BF, item DV). A broadcaster holds one credential pair for its own devices,
	// one per guest grant and one per outward link, so the list is as long as those three together; 64 is far
	// above any real broadcast (a frame of 64 entries is about 9 KiB of the 256 KiB an authenticated frame
	// may carry) and bounds three costs: the memory kept per broadcast, the user lookup of a listen request
	// (a scan, not a hash) and the number of salts a hostile broadcaster can make the relay remember. A
	// verifier user is a Basic user-id (no ':'), a generated name in practice. The salt and hash lengths are
	// exact (verifiers.go), so there is no free-form blob to store.
	maxVerifiers    = 64
	maxVerifierUser = 64
)

// KnownRoles are the device roles of DEVICE-EXCHANGE 6.1 - the four of the first edition, `clipboard`
// (item BV: a device that sends or receives clipboard values declares it, and the directory tells the
// other devices of the account which of them take part) and `notes` (1.13 item FI: a device that takes part
// in the notes sync declares it); an enroll keeps only these. The server never refuses a clipboard or notes
// envelope for a missing role: the role is information, not a gate. `ticket-inbox` (1.21 item GI: a device that
// receives sealed ticket packets) is the exception: it is a gate for the receiver's frames and for the
// existence of a receiver (`no-receiver`).
var KnownRoles = []string{"resource-producer", "resource-consumer", "broadcaster", "receiver", "clipboard", "notes", RoleTicketInbox, RoleFileInbox, RoleStreamMarks}

// validate on Head is the default: an envelope with no required member.
func (h *Head) validate() error { return nil }

// textOK is item AM: a text member holds valid UTF-8 and no control character, the C1 range included.
func textOK(s string, max int) bool {
	if len(s) > max || !utf8.ValidString(s) {
		return false
	}
	for _, r := range s {
		if unicode.IsControl(r) {
			return false
		}
	}
	return true
}

func required(name, s string, max int) error {
	if s == "" {
		return fmt.Errorf("%s is required", name)
	}
	if !textOK(s, max) {
		return fmt.Errorf("%s is out of bounds", name)
	}
	return nil
}

func (e *Enroll) validate() error {
	if err := required("login", e.Login, maxLogin); err != nil {
		return err
	}
	switch {
	case e.Password != "" && e.PairingCode != "":
		return errors.New("a password and a pairing code together")
	case e.Password == "" && e.PairingCode == "":
		return errors.New("a password or a pairing code is required")
	case len(e.Password) > maxPassword || !utf8.ValidString(e.Password):
		return errors.New("password is out of bounds")
	case len(e.PairingCode) > maxCode:
		return errors.New("pairingCode is out of bounds")
	}
	if !ValidID(e.DeviceID) {
		return errors.New("deviceId is not an id")
	}
	if err := required("deviceName", e.DeviceName, maxDeviceName); err != nil {
		return err
	}
	if err := required("product", e.Product, maxProduct); err != nil {
		return err
	}
	if !textOK(e.ProductVersion, maxVersion) || !textOK(e.Platform, maxPlatform) {
		return errors.New("productVersion or platform is out of bounds")
	}
	if len(e.Capabilities) > maxRoles {
		return errors.New("too many capabilities")
	}
	for _, capability := range e.Capabilities {
		if !textOK(capability, 32) {
			return errors.New("a capability is out of bounds")
		}
	}
	if HasCapability(e.Capabilities, CapabilityCircle) && !HasCapability(e.Capabilities, E2ECapability) {
		return errors.New("circle-v1 requires e2e-v1")
	}
	if len(e.Roles) > maxRoles {
		return errors.New("too many roles")
	}
	for _, r := range e.Roles {
		if !textOK(r, 32) {
			return errors.New("a role is out of bounds")
		}
	}
	if e.E2EKey != nil {
		if err := e.E2EKey.Validate(); err != nil {
			return err
		}
	}
	// "receiver":null is a member that says nothing: it is absent, never a malformed block.
	if t := bytes.TrimSpace(e.Receiver); string(t) == "null" {
		e.Receiver = nil
	}
	if len(e.Receiver) > 0 {
		if err := CheckReceiver(e.Receiver); err != nil {
			return err
		}
	}
	if t := bytes.TrimSpace(e.Circle); string(t) == "null" {
		e.Circle = nil
	}
	if len(e.Circle) > 0 {
		if err := CheckCircleRecord(e.Circle); err != nil {
			return err
		}
	}
	return nil
}

func (e *Hello) validate() error {
	if !ValidID(e.DeviceID) {
		return errors.New("deviceId is not an id")
	}
	if err := required("deviceToken", e.DeviceToken, maxToken); err != nil {
		return err
	}
	if !textOK(e.ProductVersion, maxVersion) {
		return errors.New("productVersion is out of bounds")
	}
	return nil
}

func (w *WelcomeBody) validate() error {
	if HasCapability(w.Features, FeatureCircle) && !HasCapability(w.Features, FeatureSealed) {
		return errors.New("feature circle requires feature sealed")
	}
	if HasCapability(w.Features, FeatureFileResume) && (!HasCapability(w.Features, FeatureFiles) || !HasCapability(w.Features, FeatureSealed)) {
		return errors.New("feature file-resume requires features files and sealed")
	}
	if w.CircleBoxesPerAccount != nil && *w.CircleBoxesPerAccount < 0 {
		return errors.New("circleBoxesPerAccount must be 0 or more")
	}
	if w.CircleBytesPerAccount != nil && *w.CircleBytesPerAccount < 0 {
		return errors.New("circleBytesPerAccount must be 0 or more")
	}
	return nil
}

func (e *Enrolled) validate() error {
	if err := required("deviceToken", e.DeviceToken, maxToken); err != nil {
		return err
	}
	return e.WelcomeBody.validate()
}

func (e *Welcome) validate() error { return e.WelcomeBody.validate() }

func (e *Refused) validate() error {
	if err := required("reason", e.Reason, 64); err != nil {
		return err
	}
	if e.Current != nil {
		return e.Current.Validate()
	}
	return nil
}

func (e *Publish) validate() error {
	if len(e.Resource) == 0 || e.Resource[0] != '{' {
		return errors.New("resource is required")
	}
	return nil
}

func (e *Unpublish) validate() error { return required("resourceId", e.ResourceID, maxTunnelID) }

func (e *BroadcastStart) validate() error {
	if len(e.Broadcast) == 0 || e.Broadcast[0] != '{' {
		return errors.New("broadcast is required")
	}
	return checkVerifiers(e.Verifiers)
}

func (e *BroadcastUpdate) validate() error {
	if len(e.Broadcast) == 0 || e.Broadcast[0] != '{' {
		return errors.New("broadcast is required")
	}
	return checkVerifiers(e.Verifiers)
}

// checkVerifiers holds the bounds of a `verifiers` member: at most maxVerifiers entries, each with a
// user of 1..maxVerifierUser characters and no ':', a 16-byte base64url salt and a 32-byte base64url hash, no
// user twice. An absent member (nil) and an empty list are both valid; the error never names a value.
func checkVerifiers(v *[]ListenerVerifier) error {
	if v == nil {
		return nil
	}
	if len(*v) > maxVerifiers {
		return errors.New("too many verifiers")
	}
	if _, err := ParseVerifiers(*v); err != nil {
		return errors.New("a verifier is out of bounds")
	}
	return nil
}

func (e *BroadcastEnd) validate() error { return required("broadcastId", e.BroadcastID, maxTunnelID) }

func (e *BroadcastKeyframeHint) validate() error {
	return required("broadcastId", e.BroadcastID, maxTunnelID)
}

func (e *BroadcastListeners) validate() error {
	if err := required("broadcastId", e.BroadcastID, maxTunnelID); err != nil {
		return err
	}
	if e.RelayListeners < 0 {
		return errors.New("relayListeners must be 0 or more")
	}
	return nil
}

func (e *BroadcastStarted) validate() error {
	return required("broadcastId", e.BroadcastID, maxTunnelID)
}

func (e *Published) validate() error { return required("resourceId", e.ResourceID, maxTunnelID) }

func (e *PairingCode) validate() error { return required("code", e.Code, maxCode) }

func (e *Revoke) validate() error { return required("deviceId", e.DeviceID, maxTunnelID) }

// validate holds the rule of 164 rule 1 and 7.5: exactly one id, `scheme` with a broadcast and only
// with a broadcast. The ids are NOT checked for their form: a malformed id is answered `unavailable`
// like an unknown one, after the same delay, never by a closed stream that would tell them apart.
func (e *Connect) validate() error {
	n := 0
	for _, id := range []string{e.ResourceID, e.ShareID, e.BroadcastID} {
		if id != "" {
			n++
			if !textOK(id, maxTunnelID) {
				return errors.New("an id is out of bounds")
			}
		}
	}
	if n != 1 {
		return errors.New("connect needs exactly one id")
	}
	if e.BroadcastID != "" {
		if e.Scheme != "http" && e.Scheme != "rtsp" {
			return errors.New("a broadcast connect needs scheme http or rtsp")
		}
	} else if e.Scheme != "" {
		return errors.New("scheme belongs to a broadcast connect")
	}
	return nil
}

func (e *Open) validate() error {
	if err := required("tunnelId", e.TunnelID, maxTunnelID); err != nil {
		return err
	}
	return nil
}

func (e *Attach) validate() error { return required("tunnelId", e.TunnelID, maxTunnelID) }

func (e *Upload) validate() error {
	if err := required("broadcastId", e.BroadcastID, maxTunnelID); err != nil {
		return err
	}
	if err := required("contentType", e.ContentType, maxContentType); err != nil {
		return err
	}
	// The content type is copied into a response header and nothing else (ticket 165 rule 1).
	if !ValidContentType(e.ContentType) {
		return errors.New("contentType is not a media type")
	}
	return nil
}

func (e *Cast) validate() error {
	if err := required("broadcastId", e.BroadcastID, maxTunnelID); err != nil {
		return err
	}
	return required("receiverDeviceId", e.ReceiverDeviceID, maxTunnelID)
}

func (e *CastOffer) validate() error {
	if len(e.Broadcast) == 0 || e.Broadcast[0] != '{' {
		return errors.New("broadcast is required")
	}
	return required("fromDeviceId", e.FromDeviceID, maxTunnelID)
}

func (e *CastAnswer) validate() error { return required("broadcastId", e.BroadcastID, maxTunnelID) }

func (e *CastResult) validate() error {
	if err := required("broadcastId", e.BroadcastID, maxTunnelID); err != nil {
		return err
	}
	return required("receiverDeviceId", e.ReceiverDeviceID, maxTunnelID)
}

func (e *CastStop) validate() error {
	if err := required("broadcastId", e.BroadcastID, maxTunnelID); err != nil {
		return err
	}
	return required("receiverDeviceId", e.ReceiverDeviceID, maxTunnelID)
}

func (e *Register) validate() error {
	// The contract's names are `invitation` and `invitationPassword` (item AQ); the first spellings of this
	// server, `invitationCode` and `sharedPassword`, are read as well. The frame keeps the names it came
	// with (so it encodes back to the same bytes) and the engine reads Code and Shared. The same member
	// under both names is a malformed frame, like an invitation and a password together.
	if e.Invitation != "" && e.InvitationCode != "" {
		return errors.New("invitation given twice")
	}
	if e.InvitationPassword != "" && e.SharedPassword != "" {
		return errors.New("invitationPassword given twice")
	}
	if err := required("login", e.Login, maxLogin); err != nil {
		return err
	}
	code, shared := e.Code(), e.Shared()
	switch {
	case code != "" && shared != "":
		return errors.New("an invitation and an invitationPassword together")
	case code == "" && shared == "":
		return errors.New("an invitation or an invitationPassword is required")
	case code != "" && !ValidID(code):
		return errors.New("invitation is not 22 characters of 16 bytes")
	case len(shared) > maxPassword || !utf8.ValidString(shared):
		return errors.New("invitationPassword is out of bounds")
	}
	if len(e.Password) == 0 || len(e.Password) > maxPassword || !utf8.ValidString(e.Password) {
		return errors.New("password is out of bounds")
	}
	if !ValidID(e.DeviceID) {
		return errors.New("deviceId is not an id")
	}
	if err := required("deviceName", e.DeviceName, maxDeviceName); err != nil {
		return err
	}
	if err := required("product", e.Product, maxProduct); err != nil {
		return err
	}
	if !textOK(e.ProductVersion, maxVersion) || !textOK(e.Platform, maxPlatform) {
		return errors.New("productVersion or platform is out of bounds")
	}
	if len(e.Capabilities) > maxRoles {
		return errors.New("too many capabilities")
	}
	for _, capability := range e.Capabilities {
		if !textOK(capability, 32) {
			return errors.New("a capability is out of bounds")
		}
	}
	if HasCapability(e.Capabilities, CapabilityCircle) && !HasCapability(e.Capabilities, E2ECapability) {
		return errors.New("circle-v1 requires e2e-v1")
	}
	if len(e.Roles) > maxRoles {
		return errors.New("too many roles")
	}
	for _, r := range e.Roles {
		if !textOK(r, 32) {
			return errors.New("a role is out of bounds")
		}
	}
	if e.E2EKey != nil {
		if err := e.E2EKey.Validate(); err != nil {
			return err
		}
	}
	if t := bytes.TrimSpace(e.Receiver); string(t) == "null" {
		e.Receiver = nil
	}
	// the same bounds as on enroll: the block becomes the device record's `receiver`
	if len(e.Receiver) > 0 {
		if err := CheckReceiver(e.Receiver); err != nil {
			return err
		}
	}
	if t := bytes.TrimSpace(e.Circle); string(t) == "null" {
		e.Circle = nil
	}
	if len(e.Circle) > 0 {
		if err := CheckCircleRecord(e.Circle); err != nil {
			return err
		}
	}
	return nil
}

func (e *PasswordChange) validate() error {
	if len(e.OldPassword) == 0 || len(e.OldPassword) > maxPassword || !utf8.ValidString(e.OldPassword) {
		return errors.New("oldPassword is out of bounds")
	}
	if len(e.NewPassword) == 0 || len(e.NewPassword) > maxPassword || !utf8.ValidString(e.NewPassword) {
		return errors.New("newPassword is out of bounds")
	}
	return nil
}

func (e *PasswordChanged) validate() error {
	if !ValidToken(e.DeviceToken) {
		return errors.New("deviceToken is not a token")
	}
	return nil
}

func (e *AccountDelete) validate() error {
	if len(e.Password) == 0 || len(e.Password) > maxPassword || !utf8.ValidString(e.Password) {
		return errors.New("password is out of bounds")
	}
	return nil
}

func (e *AccountDeleted) validate() error { return nil }

func (e *AdminAuth) validate() error {
	if len(e.Password) == 0 || len(e.Password) > maxPassword || !utf8.ValidString(e.Password) {
		return errors.New("password is out of bounds")
	}
	return nil
}

func (e *AdminAuthOK) validate() error {
	if !ValidToken(e.Token) {
		return errors.New("token is not a token")
	}
	if e.ExpiresSeconds <= 0 {
		return errors.New("expiresSeconds must be positive")
	}
	return nil
}

func (e *AdminRequest) validate() error {
	if e.Op == "" {
		return errors.New("admin-request requires op")
	}
	return nil
}

func (e *AdminReply) validate() error {
	return nil
}

// --- the clipboard (section 22) ---

// Bounds of item BW: a name is at most 255 bytes of UTF-8, a mimeType at most 127 in the
// type/subtype form. A clipboard-put that breaks any of these is an invalid envelope and closes
// the stream (7.1) - the same treatment as every member outside its bounds (item AN).
const (
	maxClipName = 255
	maxMimeType = 127
)

// ClipKinds are the kinds of one clipboard value (item BU, and 27 item DN for the fourth). The server
// accepts `sealed` on any stream: whether to offer it is the `sealed` feature of `welcome`, which the
// sender checks before it puts one.
var ClipKinds = []string{"text", "image", "file", ClipKindSealed}

// ValidClipName reports whether s is a name a clipboard value may carry: at most 255 bytes of
// UTF-8, no slash, no backslash, no control character, never "." or "..".
func ValidClipName(s string) bool {
	if s == "" || len(s) > maxClipName || !utf8.ValidString(s) || s == "." || s == ".." {
		return false
	}
	for i := 0; i < len(s); i++ {
		if c := s[i]; c < 0x20 || c == 0x7f || c == '/' || c == '\\' {
			return false
		}
	}
	return true
}

// ValidClipMimeType reports whether s is a media type in the type/subtype form, at most 127 bytes
// of printable ASCII with exactly one slash and no empty side.
func ValidClipMimeType(s string) bool {
	if s == "" || len(s) > maxMimeType {
		return false
	}
	slash := -1
	for i := 0; i < len(s); i++ {
		c := s[i]
		switch {
		case c == '/':
			if slash >= 0 {
				return false
			}
			slash = i
		case c < '!' || c > '~':
			return false // space and control characters are not a media type
		}
	}
	return slash > 0 && slash < len(s)-1
}

// checkSealedMember is the rule of item DN for the box of a clipboard value: only a `sealed` value
// carries one, and a `sealed` value carries nothing else describing its content.
func checkSealedMember(kind string, sealed json.RawMessage, mimeType, name string) error {
	if kind != ClipKindSealed {
		if len(sealed) > 0 {
			return errors.New("only a sealed value carries a box")
		}
		return nil
	}
	if mimeType != "" || name != "" {
		return errors.New("a sealed value carries no mimeType and no name")
	}
	if err := CheckBox(sealed); err != nil {
		return errors.New("a sealed value needs a box")
	}
	return nil
}

func (e *ClipboardPut) validate() error {
	if err := checkSealedMember(e.Kind, e.Sealed, e.MimeType, e.Name); err != nil {
		return err
	}
	switch e.Kind {
	case ClipKindSealed:
		// size and the box are the whole of it; checked above and below
	case "text":
		if e.MimeType != "" {
			return errors.New("a text carries no mimeType")
		}
		if e.Name != "" {
			return errors.New("a text carries no name")
		}
	case "image":
		if !ValidClipMimeType(e.MimeType) {
			return errors.New("an image needs a mimeType")
		}
		if e.Name != "" && !ValidClipName(e.Name) {
			return errors.New("name is out of bounds")
		}
	case "file":
		if !ValidClipMimeType(e.MimeType) {
			return errors.New("a file needs a mimeType")
		}
		if !ValidClipName(e.Name) {
			return errors.New("a file needs a name")
		}
	default:
		return errors.New("kind is text, image, file or sealed")
	}
	if e.Size < 1 {
		return errors.New("size is at least 1")
	}
	return nil
}

func (e *ClipboardStored) validate() error {
	if !ValidID(e.ClipID) {
		return errors.New("clipId is not an id")
	}
	if !ValidSHA256(e.SHA256) {
		return errors.New("sha256 is not a SHA-256")
	}
	if _, err := ParseTime(e.StoredAt); err != nil {
		return errors.New("storedAt is not a time")
	}
	return nil
}

func (e *ClipboardGet) validate() error {
	if e.ClipID != "" && !ValidID(e.ClipID) {
		return errors.New("clipId is not an id")
	}
	return nil
}

func bodyValidate(v *ClipboardValueBody) error {
	if v.ClipID != "" && !ValidID(v.ClipID) {
		return errors.New("clipId is not an id")
	}
	if v.Size < 0 {
		return errors.New("size is out of bounds")
	}
	if v.SHA256 != "" && !ValidSHA256(v.SHA256) {
		return errors.New("sha256 is not a SHA-256")
	}
	if v.StoredAt != "" {
		if _, err := ParseTime(v.StoredAt); err != nil {
			return errors.New("storedAt is not a time")
		}
	}
	if !textOK(v.SourceDeviceID, maxTunnelID) || !textOK(v.SourceDeviceName, maxDeviceName) {
		return errors.New("a source device member is out of bounds")
	}
	if err := checkSealedMember(v.Kind, v.Sealed, v.MimeType, v.Name); err != nil {
		return err
	}
	switch v.Kind {
	case ClipKindSealed:
		// the box was checked above
	case "":
		if v.MimeType != "" || v.Name != "" {
			return errors.New("metadata without a kind")
		}
	case "text":
		if v.MimeType != "" || v.Name != "" {
			return errors.New("a text carries no mimeType and no name")
		}
	case "image":
		if !ValidClipMimeType(v.MimeType) {
			return errors.New("an image needs a mimeType")
		}
		if v.Name != "" && !ValidClipName(v.Name) {
			return errors.New("name is out of bounds")
		}
	case "file":
		if !ValidClipMimeType(v.MimeType) {
			return errors.New("a file needs a mimeType")
		}
		if !ValidClipName(v.Name) {
			return errors.New("a file needs a name")
		}
	default:
		return errors.New("kind is text, image, file or sealed")
	}
	return nil
}

func (e *ClipboardState) validate() error {
	if e.Value == nil {
		return nil
	}
	return bodyValidate(e.Value)
}

func (e *ClipboardValue) validate() error { return bodyValidate(&e.ClipboardValueBody) }
