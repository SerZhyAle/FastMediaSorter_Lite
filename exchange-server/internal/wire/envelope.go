package wire

import (
	"encoding/json"
	"fmt"
	"strconv"
	"strings"
)

// Envelope types of DEVICE-EXCHANGE 7.2-7.8, in the order of ticket 161 section 4.
const (
	TypeEnroll                = "enroll"
	TypeEnrolled              = "enrolled"
	TypeHello                 = "hello"
	TypeWelcome               = "welcome"
	TypeRefused               = "refused"
	TypeKeepalive             = "keepalive"
	TypeBye                   = "bye"
	TypeSessionReplaced       = "session-replaced"
	TypeList                  = "list"
	TypeDirectory             = "directory"
	TypeSubscribe             = "subscribe"
	TypeChanged               = "changed"
	TypePublish               = "publish"
	TypePublished             = "published"
	TypeUnpublish             = "unpublish"
	TypeBroadcastStart        = "broadcast-start"
	TypeBroadcastStarted      = "broadcast-started"
	TypeBroadcastUpdate       = "broadcast-update"
	TypeBroadcastEnd          = "broadcast-end"
	TypeBroadcastKeyframeHint = "broadcast-keyframe-hint"
	TypeBroadcastListeners    = "broadcast-listeners"
	// FeatureRelayListenerCount is the `welcome.features` and `enrolled.features` entry of DEVICE-EXCHANGE 1.58 item KA.
	FeatureRelayListenerCount = "relay-listener-count"
	TypePairingRequest        = "pairing-request"
	TypePairingCode           = "pairing-code"
	TypeRevoke                = "revoke"
	TypeConnect               = "connect"
	TypeConnected             = "connected"
	TypeOpen                  = "open"
	TypeAttach                = "attach"
	TypeUpload                = "upload"
	TypeUploadAccepted        = "upload-accepted"
	TypeCast                  = "cast"
	TypeCastOffer             = "cast-offer"
	TypeCastAnswer            = "cast-answer"
	TypeCastResult            = "cast-result"
	TypeCastStop              = "cast-stop"
	TypeClipboardPut          = "clipboard-put"
	TypeClipboardReady        = "clipboard-ready"
	TypeClipboardStored       = "clipboard-stored"
	TypeClipboardInfo         = "clipboard-info"
	TypeClipboardState        = "clipboard-state"
	TypeClipboardGet          = "clipboard-get"
	TypeClipboardValue        = "clipboard-value"
	TypeClipboardEmpty        = "clipboard-empty"
	TypeRegister              = "register"
	TypePasswordChange        = "password-change"
	TypePasswordChanged       = "password-changed"
	TypeAccountDelete         = "account-delete"
	TypeAccountDeleted        = "account-deleted"
	TypeAdminAuth             = "admin-auth"
	TypeAdminAuthOK           = "admin-auth-ok"
	TypeAdminRequest          = "admin-request"
	TypeAdminReply            = "admin-reply"
)

// Head is the first two members of every envelope. It is embedded first in every typed envelope, so
// the encoder writes schemaVersion and type before the members of the table, in struct order: the
// byte-stable member order rule of ticket 161 rule 8.
//
// Head also carries the String and GoString of every envelope: a typed value handed to a formatter
// by mistake prints its type and nothing else, because enroll holds a password, enrolled and hello
// a token, and directory a resource's `access`.
type Head struct {
	SchemaVersion int    `json:"schemaVersion"`
	Type          string `json:"type"`
}

// String never prints a member.
func (h Head) String() string { return "wire." + h.Type }

// GoString never prints a member.
func (h Head) GoString() string { return "wire." + h.Type }

// Envelope is any typed envelope. Build one with its struct literal or a constructor; Encode fixes
// its Head, so a caller never writes the schema version or the type by hand.
type Envelope interface {
	// TypeName is the `type` the envelope is encoded with.
	TypeName() string
	head() *Head
	// validate checks the required members; Decode calls it.
	validate() error
}

func (h *Head) head() *Head { return h }

// Unknown is an envelope of a type this wire does not define. A reader ignores it (7.1); Raw is the
// whole body, kept so a relay of an unknown type is possible without understanding it.
type Unknown struct {
	Head
	Raw json.RawMessage `json:"-"`
}

// TypeName is the type that was read.
func (u *Unknown) TypeName() string { return u.Type }
func (u *Unknown) validate() error  { return nil }

// --- opening a stream (7.2) ---

// Enroll is sent once per device with the login and either the password or a pairing code.
type Enroll struct {
	Head
	Login            string          `json:"login"`
	Password         string          `json:"password,omitempty"`
	PairingCode      string          `json:"pairingCode,omitempty"`
	DeviceID         string          `json:"deviceId"`
	DeviceName       string          `json:"deviceName"`
	Product          string          `json:"product"`
	ProductVersion   string          `json:"productVersion,omitempty"`
	Platform         string          `json:"platform,omitempty"`
	Roles            []string        `json:"roles,omitempty"`
	Capabilities     []string        `json:"capabilities,omitempty"`
	Receiver         json.RawMessage `json:"receiver,omitempty"`
	KeepaliveSeconds int             `json:"keepaliveSeconds,omitempty"`
	E2EKey           *E2EKey         `json:"e2eKey,omitempty"` // DEVICE-EXCHANGE 27 item DF
	Circle           json.RawMessage `json:"circle,omitempty"` // DEVICE-EXCHANGE 1.43 item IT
}

// TypeName is "enroll".
func (*Enroll) TypeName() string { return TypeEnroll }

// WelcomeBody is the members `welcome` and `enrolled` share (7.2).
type WelcomeBody struct {
	Account             string   `json:"account"`
	AccountKind         string   `json:"accountKind"`
	PublicEndpoint      string   `json:"publicEndpoint"`
	KeepaliveSeconds    int      `json:"keepaliveSeconds"`
	Features            []string `json:"features"`
	ServerVersion       string   `json:"serverVersion"`
	FileBytes             *int64   `json:"fileBytes,omitempty"`
	FilesPerAccount       *int     `json:"filesPerAccount,omitempty"`
	FileBytesPerAccount   *int64   `json:"fileBytesPerAccount,omitempty"`
	CircleBoxesPerAccount *int     `json:"circleBoxesPerAccount,omitempty"`
	CircleBytesPerAccount *int64   `json:"circleBytesPerAccount,omitempty"`
}

// Enrolled answers an `enroll`: the device token, once, and every member of `welcome`.
type Enrolled struct {
	Head
	DeviceToken string `json:"deviceToken"`
	WelcomeBody
}

// TypeName is "enrolled".
func (*Enrolled) TypeName() string { return TypeEnrolled }

// Hello opens every later stream of an enrolled device.
type Hello struct {
	Head
	DeviceID         string `json:"deviceId"`
	DeviceToken      string `json:"deviceToken"`
	ProductVersion   string `json:"productVersion,omitempty"`
	KeepaliveSeconds int    `json:"keepaliveSeconds,omitempty"`
}

// TypeName is "hello".
func (*Hello) TypeName() string { return TypeHello }

// Welcome answers a `hello`.
type Welcome struct {
	Head
	WelcomeBody
}

// TypeName is "welcome".
func (*Welcome) TypeName() string { return TypeWelcome }

// Refused is built only by Refuse. Current is the stored record of a `note-conflict` (DEVICE-EXCHANGE 1.13
// item FJ), box included; every other refusal, and a conflict with no record left to show, omits it, so the
// bytes of every refusal that predates 1.13 are unchanged.
type Refused struct {
	Head
	Reason  string      `json:"reason"`
	Current *NoteRecord `json:"current,omitempty"`
}

// TypeName is "refused".
func (*Refused) TypeName() string { return TypeRefused }

// --- the control stream (7.3, 7.4) ---

// Keepalive is sent by a device and echoed by the server.
type Keepalive struct{ Head }

// TypeName is "keepalive".
func (*Keepalive) TypeName() string { return TypeKeepalive }

// Bye is a device going offline on purpose; it is not answered. OfflineReason says why, for the server to put
// on the device record it pushes (item DC).
type Bye struct {
	Head
	OfflineReason string `json:"offlineReason,omitempty"`
}

// OfflineReasonTimeLimit is the one value of item DC in v1: a platform limit paused the device's sharing.
const OfflineReasonTimeLimit = "time-limit"

// TypeName is "bye".
func (*Bye) TypeName() string { return TypeBye }

// SessionReplaced is sent best-effort by the server on a superseded control stream before closing
// it (DEVICE-EXCHANGE 1.41 section 65 item IJ). Carries no members beyond Head.
type SessionReplaced struct{ Head }

// TypeName is "session-replaced".
func (*SessionReplaced) TypeName() string { return TypeSessionReplaced }

// List asks for the directory.
type List struct{ Head }

// TypeName is "list".
func (*List) TypeName() string { return TypeList }

// Directory answers a `list`: every record of the account (section 6 records, verbatim).
type Directory struct {
	Head
	Revision   int64             `json:"revision"`
	Devices    []json.RawMessage `json:"devices"`
	Resources  []json.RawMessage `json:"resources"`
	Broadcasts []json.RawMessage `json:"broadcasts"`
	// Grants are what a member account gave to guests (20 item BD, 27 item DJ): no secret, and the guest's
	// devices. The member is absent from the body of an account that gave nothing.
	Grants []json.RawMessage `json:"grants,omitempty"`
}

// TypeName is "directory".
func (*Directory) TypeName() string { return TypeDirectory }

// Subscribe asks for `changed` pushes from now on; it is not answered.
type Subscribe struct{ Head }

// TypeName is "subscribe".
func (*Subscribe) TypeName() string { return TypeSubscribe }

// Upserts are the records a `changed` adds or replaces.
type Upserts struct {
	Devices    []json.RawMessage `json:"devices"`
	Resources  []json.RawMessage `json:"resources"`
	Broadcasts []json.RawMessage `json:"broadcasts"`
	Grants     []json.RawMessage `json:"grants,omitempty"` // a member account's grants, added or changed (item DJ)
}

// Removals are the ids a `changed` takes out.
type Removals struct {
	DeviceIDs    []string `json:"deviceIds"`
	ResourceIDs  []string `json:"resourceIds"`
	BroadcastIDs []string `json:"broadcastIds"`
	GrantIDs     []string `json:"grantIds,omitempty"` // a member account's grants, taken back
}

// Changed is pushed to a subscriber: one per directory transaction, each with its own revision.
type Changed struct {
	Head
	Revision int64    `json:"revision"`
	Upserts  Upserts  `json:"upserts"`
	Removals Removals `json:"removals"`
}

// TypeName is "changed".
func (*Changed) TypeName() string { return TypeChanged }

// Publish offers a resource record (a section 6.2 record; `publicPort` is the 5.5 request).
type Publish struct {
	Head
	Resource json.RawMessage `json:"resource"`
}

// TypeName is "publish".
func (*Publish) TypeName() string { return TypePublish }

// Published answers a `publish` with the granted third-party port, when one was asked for.
type Published struct {
	Head
	ResourceID string `json:"resourceId"`
	PublicPort *int   `json:"publicPort,omitempty"`
}

// TypeName is "published".
func (*Published) TypeName() string { return TypePublished }

// Unpublish takes a resource out of the directory; it is not answered.
type Unpublish struct {
	Head
	ResourceID string `json:"resourceId"`
}

// TypeName is "unpublish".
func (*Unpublish) TypeName() string { return TypeUnpublish }

// BroadcastStart announces a live broadcast (a section 6.3 record) and its listener cap. Verifiers (item BF,
// item DV; verifiers.go) are the credential pairs the relay checks a listener against: absent, no pair to check;
// empty, the relay checks nobody; otherwise checked. ListenersFull (item IF) says the producer's own share of the
// cap leaves no room: absent is false.
type BroadcastStart struct {
	Head
	Broadcast     json.RawMessage     `json:"broadcast"`
	MaxListeners  *int                `json:"maxListeners,omitempty"`
	Verifiers     *[]ListenerVerifier `json:"verifiers,omitempty"`
	KeyframeHint  *bool               `json:"keyframeHint,omitempty"`
	ListenersFull *bool               `json:"listenersFull,omitempty"`
	ListenerCount *bool               `json:"listenerCount,omitempty"`
}

// TypeName is "broadcast-start".
func (*BroadcastStart) TypeName() string { return TypeBroadcastStart }

// BroadcastStarted answers a `broadcast-start`.
type BroadcastStarted struct {
	Head
	BroadcastID string `json:"broadcastId"`
}

// TypeName is "broadcast-started".
func (*BroadcastStarted) TypeName() string { return TypeBroadcastStarted }

// BroadcastUpdate replaces a live broadcast record and, when present, its listener cap (item M) and its
// listener verifiers (item BF, item DV): absent leaves the held list unchanged, present - an empty list
// included - replaces it wholesale. keyframeHint, when present, replaces the broadcaster's relay hint opt-in.
// keyframeHint, when present, replaces the broadcaster's relay hint opt-in. listenerCount, when present,
// replaces the broadcaster's relay listener count opt-in (item KA); absent leaves it unchanged.
// listenersFull (item IF) is decided by the latest message: an update that omits it sets false, unlike keyframeHint.
type BroadcastUpdate struct {
	Head
	Broadcast     json.RawMessage     `json:"broadcast"`
	MaxListeners  *int                `json:"maxListeners,omitempty"`
	Verifiers     *[]ListenerVerifier `json:"verifiers,omitempty"`
	KeyframeHint  *bool               `json:"keyframeHint,omitempty"`
	ListenersFull *bool               `json:"listenersFull,omitempty"`
	ListenerCount *bool               `json:"listenerCount,omitempty"`
}

// TypeName is "broadcast-update".
func (*BroadcastUpdate) TypeName() string { return TypeBroadcastUpdate }

// BroadcastEnd ends a live broadcast; it is not answered.
type BroadcastEnd struct {
	Head
	BroadcastID string `json:"broadcastId"`
}

// TypeName is "broadcast-end".
func (*BroadcastEnd) TypeName() string { return TypeBroadcastEnd }

// BroadcastKeyframeHint tells the broadcaster's control stream that a relay listener was admitted
// (DEVICE-EXCHANGE item HR, LIVE-BROADCAST item AC): carries broadcastId only.
type BroadcastKeyframeHint struct {
	Head
	BroadcastID string `json:"broadcastId"`
}

// TypeName is "broadcast-keyframe-hint".
func (*BroadcastKeyframeHint) TypeName() string { return TypeBroadcastKeyframeHint }

// BroadcastListeners reports the active relay listener count to the broadcaster's control stream
// (DEVICE-EXCHANGE 1.58 section 80 item KA). RelayListeners excludes brokered tunnels.
type BroadcastListeners struct {
	Head
	BroadcastID    string `json:"broadcastId"`
	RelayListeners int    `json:"relayListeners"`
}

// TypeName is "broadcast-listeners".
func (*BroadcastListeners) TypeName() string { return TypeBroadcastListeners }

// PairingRequest asks for a one-time pairing code.
type PairingRequest struct{ Head }

// TypeName is "pairing-request".
func (*PairingRequest) TypeName() string { return TypePairingRequest }

// PairingCode answers a `pairing-request`.
type PairingCode struct {
	Head
	Code      string `json:"code"`
	ExpiresAt string `json:"expiresAt"`
}

// TypeName is "pairing-code".
func (*PairingCode) TypeName() string { return TypePairingCode }

// Revoke kills another device's token (or this device's own); it is not answered.
type Revoke struct {
	Head
	DeviceID string `json:"deviceId"`
}

// TypeName is "revoke".
func (*Revoke) TypeName() string { return TypeRevoke }

// --- tunnels (7.5) ---

// Connect opens a tunnel: exactly one of the three ids, `scheme` only with a broadcast.
type Connect struct {
	Head
	ResourceID  string `json:"resourceId,omitempty"`
	ShareID     string `json:"shareId,omitempty"`
	BroadcastID string `json:"broadcastId,omitempty"`
	Scheme      string `json:"scheme,omitempty"`
}

// TypeName is "connect".
func (*Connect) TypeName() string { return TypeConnect }

// Connected is the last envelope a consumer's stream carries before the bridge: after it the bytes
// are the tunnelled service's.
type Connected struct{ Head }

// TypeName is "connected".
func (*Connected) TypeName() string { return TypeConnected }

// Open is sent to a producer on its control stream: a tunnel waits for an `attach`.
type Open struct {
	Head
	TunnelID    string `json:"tunnelId"`
	ResourceID  string `json:"resourceId,omitempty"`
	ShareID     string `json:"shareId,omitempty"`
	GrantID     string `json:"grantId,omitempty"`
	BroadcastID string `json:"broadcastId,omitempty"`
	Scheme      string `json:"scheme,omitempty"`
}

// TypeName is "open".
func (*Open) TypeName() string { return TypeOpen }

// Attach is a producer's data stream naming the tunnel it serves.
type Attach struct {
	Head
	TunnelID string `json:"tunnelId"`
}

// TypeName is "attach".
func (*Attach) TypeName() string { return TypeAttach }

// --- the relay (7.6) ---

// Upload starts a broadcaster's chunk stream.
type Upload struct {
	Head
	BroadcastID string `json:"broadcastId"`
	ContentType string `json:"contentType"`
}

// TypeName is "upload".
func (*Upload) TypeName() string { return TypeUpload }

// UploadAccepted answers an `upload`; chunks follow.
type UploadAccepted struct{ Head }

// TypeName is "upload-accepted".
func (*UploadAccepted) TypeName() string { return TypeUploadAccepted }

// --- cast (7.8) ---

// Cast asks the server to offer a broadcast to one named receiver of the same account.
type Cast struct {
	Head
	BroadcastID      string `json:"broadcastId"`
	ReceiverDeviceID string `json:"receiverDeviceId"`
}

// TypeName is "cast".
func (*Cast) TypeName() string { return TypeCast }

// CastOffer is forwarded to the receiver; it carries the broadcast record and never `access`.
type CastOffer struct {
	Head
	Broadcast    json.RawMessage `json:"broadcast"`
	FromDeviceID string          `json:"fromDeviceId"`
}

// TypeName is "cast-offer".
func (*CastOffer) TypeName() string { return TypeCastOffer }

// CastAnswer is the receiver's reply to an offer.
type CastAnswer struct {
	Head
	BroadcastID string `json:"broadcastId"`
	Accepted    bool   `json:"accepted"`
	Reason      string `json:"reason,omitempty"`
}

// TypeName is "cast-answer".
func (*CastAnswer) TypeName() string { return TypeCastAnswer }

// CastResult is forwarded to the caster.
type CastResult struct {
	Head
	BroadcastID      string `json:"broadcastId"`
	ReceiverDeviceID string `json:"receiverDeviceId"`
	Accepted         bool   `json:"accepted"`
	Reason           string `json:"reason,omitempty"`
}

// TypeName is "cast-result".
func (*CastResult) TypeName() string { return TypeCastResult }

// CastStop stops a cast; it is forwarded as is.
type CastStop struct {
	Head
	BroadcastID      string `json:"broadcastId"`
	ReceiverDeviceID string `json:"receiverDeviceId"`
}

// TypeName is "cast-stop".
func (*CastStop) TypeName() string { return TypeCastStop }

// --- the clipboard (section 22) ---

// ClipboardPut opens a clipboard upload on a data stream (22 item BW): the kind, the exact size of
// the raw bytes that follow `clipboard-ready`, and, for an image or a file, their media type and
// name. The kind `sealed` (27 item DN) carries no media type or name: Size is the sealed bytes and
// Sealed the box that opens them - one opaque JSON object the server stores and delivers, never reads.
type ClipboardPut struct {
	Head
	Kind     string          `json:"kind"`
	Size     int64           `json:"size"`
	MimeType string          `json:"mimeType,omitempty"`
	Name     string          `json:"name,omitempty"`
	Sealed   json.RawMessage `json:"sealed,omitempty"`
}

// TypeName is "clipboard-put".
func (*ClipboardPut) TypeName() string { return TypeClipboardPut }

// ClipboardReady answers a `clipboard-put` that the server will take; exactly Size raw bytes follow.
type ClipboardReady struct{ Head }

// TypeName is "clipboard-ready".
func (*ClipboardReady) TypeName() string { return TypeClipboardReady }

// ClipboardStored answers a finished upload: the value replaced the slot at its last byte (22
// items BW and BX).
type ClipboardStored struct {
	Head
	ClipID   string `json:"clipId"`
	SHA256   string `json:"sha256"`
	StoredAt string `json:"storedAt"`
}

// TypeName is "clipboard-stored".
func (*ClipboardStored) TypeName() string { return TypeClipboardStored }

// ClipboardInfo asks what is on the account's clipboard, on the control stream (22 item BY).
type ClipboardInfo struct{ Head }

// TypeName is "clipboard-info".
func (*ClipboardInfo) TypeName() string { return TypeClipboardInfo }

// ClipboardValueBody are the members `clipboard-state`'s `value` and `clipboard-value` share (22
// items BU and BY): what the server set, then the sender's metadata. The server never looks inside
// a value; the kind is metadata.
type ClipboardValueBody struct {
	ClipID           string          `json:"clipId,omitempty"`
	Size             int64           `json:"size,omitempty"`
	SHA256           string          `json:"sha256,omitempty"`
	StoredAt         string          `json:"storedAt,omitempty"`
	SourceDeviceID   string          `json:"sourceDeviceId,omitempty"`
	SourceDeviceName string          `json:"sourceDeviceName,omitempty"`
	Kind             string          `json:"kind,omitempty"`
	MimeType         string          `json:"mimeType,omitempty"`
	Name             string          `json:"name,omitempty"`
	Sealed           json.RawMessage `json:"sealed,omitempty"` // the box of a `sealed` value (27 item DN), verbatim
}

// ClipboardState answers a `clipboard-info`: the one value, or no `value` when it is empty. A
// guest's clipboard is answered empty (22 item BY).
type ClipboardState struct {
	Head
	Value *ClipboardValueBody `json:"value,omitempty"`
}

// TypeName is "clipboard-state".
func (*ClipboardState) TypeName() string { return TypeClipboardState }

// ClipboardGet asks for the value on a data stream, optionally naming the clipId a client saw
// before (22 item BY). The answer is `clipboard-value` with the raw bytes after it,
// `clipboard-empty`, or `refused`.
type ClipboardGet struct {
	Head
	ClipID string `json:"clipId,omitempty"`
}

// TypeName is "clipboard-get".
func (*ClipboardGet) TypeName() string { return TypeClipboardGet }

// ClipboardValue answers a `clipboard-get`: the members of `clipboard-state`'s value, then exactly
// Size raw bytes, then the server closes the stream.
type ClipboardValue struct {
	Head
	ClipboardValueBody
}

// TypeName is "clipboard-value".
func (*ClipboardValue) TypeName() string { return TypeClipboardValue }

// ClipboardEmpty answers a `clipboard-get` on an empty clipboard; the server closes the stream.
type ClipboardEmpty struct{ Head }

// TypeName is "clipboard-empty".
func (*ClipboardEmpty) TypeName() string { return TypeClipboardEmpty }

// --- ticket 224 account lifecycle: registration, passwords, deletion ---

// Register is the account and its first device in one exchange, by invitation (DEVICE-EXCHANGE 19 item AQ):
// exactly one of `invitation` (a one-time invitation, 22 characters that decode to 16 bytes) or
// `invitationPassword` (the shared invitation password), then the login and password chosen and every
// device member of `enroll`. Those are the contract's names, and the names a client sends and the
// generated transcripts use (Invitation, InvitationPassword). This server first spelled the two members
// `invitationCode` and `sharedPassword` (the S4214 fold; InvitationCode, SharedPassword) and keeps
// reading them, so a client built to either reading registers. A frame decodes to the names it carries
// and encodes back to the same bytes; the engine reads the invitation through Code and the shared
// password through Shared, which look at both spellings.
type Register struct {
	Head
	InvitationCode     string          `json:"invitationCode,omitempty"`     // the first spelling of Invitation
	SharedPassword     string          `json:"sharedPassword,omitempty"`     // the first spelling of InvitationPassword
	Invitation         string          `json:"invitation,omitempty"`         // DEVICE-EXCHANGE item AQ
	InvitationPassword string          `json:"invitationPassword,omitempty"` // DEVICE-EXCHANGE item AQ
	Login              string          `json:"login"`
	Password           string          `json:"password"`
	DeviceID           string          `json:"deviceId"`
	DeviceName         string          `json:"deviceName"`
	Product            string          `json:"product"`
	ProductVersion     string          `json:"productVersion,omitempty"`
	Platform           string          `json:"platform,omitempty"`
	Roles              []string        `json:"roles,omitempty"`
	Capabilities       []string        `json:"capabilities,omitempty"`
	Receiver           json.RawMessage `json:"receiver,omitempty"`
	KeepaliveSeconds   int             `json:"keepaliveSeconds,omitempty"`
	E2EKey             *E2EKey         `json:"e2eKey,omitempty"` // DEVICE-EXCHANGE 27 item DF
	Circle             json.RawMessage `json:"circle,omitempty"` // DEVICE-EXCHANGE 1.43 item IT
}

// TypeName is "register".
func (*Register) TypeName() string { return TypeRegister }

// Code is the one-time invitation the frame carries, under either spelling ("" when it carries none).
// validate refuses a frame that carries it under both.
func (e *Register) Code() string {
	if e.Invitation != "" {
		return e.Invitation
	}
	return e.InvitationCode
}

// Shared is the shared invitation password the frame carries, under either spelling ("" when it carries
// none). validate refuses a frame that carries it under both.
func (e *Register) Shared() string {
	if e.InvitationPassword != "" {
		return e.InvitationPassword
	}
	return e.SharedPassword
}

// PasswordChange changes an account's password from an authenticated control stream (ticket 224).
type PasswordChange struct {
	Head
	OldPassword string `json:"oldPassword"`
	NewPassword string `json:"newPassword"`
	KeepDevices bool   `json:"keepDevices,omitempty"`
}

// TypeName is "password-change".
func (*PasswordChange) TypeName() string { return TypePasswordChange }

// PasswordChanged answers a successful password change, providing a fresh device token for this device (ticket 224).
type PasswordChanged struct {
	Head
	DeviceToken string `json:"deviceToken"`
}

// TypeName is "password-changed".
func (*PasswordChanged) TypeName() string { return TypePasswordChanged }

// AccountDelete deletes the caller's account, confirmed by the current password (ticket 224).
type AccountDelete struct {
	Head
	Password string `json:"password"`
}

// TypeName is "account-delete".
func (*AccountDelete) TypeName() string { return TypeAccountDelete }

// AccountDeleted answers a successful account deletion right before streams close (ticket 224).
type AccountDeleted struct {
	Head
}

// TypeName is "account-deleted".
func (*AccountDeleted) TypeName() string { return TypeAccountDeleted }

// --- ticket 245 remote administration (DEVICE-EXCHANGE 1.4, REMOTE-ADMIN.md) ---

// AdminLimits holds the own-limits object of an account in an admin request (ticket 245, REMOTE-ADMIN.md).
// Its notes members are items FY and FZ of DEVICE-EXCHANGE 1.17 (ticket L0322): a value that is not a
// whole number is answered bad-limit by the operation, so a fraction must not fail the decode of the
// frame - it is kept in notesBad and the carriage answers it, the stream stays open.
type AdminLimits struct {
	DevicesPerAccount    *int   `json:"devicesPerAccount,omitempty"`
	ResourcesPerAccount  *int   `json:"resourcesPerAccount,omitempty"`
	BroadcastsPerAccount *int   `json:"broadcastsPerAccount,omitempty"`
	BroadcastsPerDevice  *int   `json:"broadcastsPerDevice,omitempty"`
	ClipboardMaxBytes    *int64 `json:"clipboardMaxBytes,omitempty"`
	NotesPerAccount      *int   `json:"notesPerAccount,omitempty"`
	NotesMaxBytes        *int64 `json:"notesMaxBytes,omitempty"`
	MarksBytesPerAccount *int64 `json:"marksBytesPerAccount,omitempty"`

	// notesBad holds the error of a notes member that is not a whole number within the range the
	// server accepts. It never marshals.
	notesBad error
}

// NotesLimitBad reports the notes member that is not a whole number within the range the server accepts,
// when the limits object carries one (item FY answers bad-limit for it).
func (l *AdminLimits) NotesLimitBad() error { return l.notesBad }

// UnmarshalJSON decodes the own-limits object. The five ticket-245 members keep the codec's own rule:
// a value of the wrong type is a malformed frame and closes the stream. The two notes members are the
// item FY rule: a number that is not whole (or not within the range) is recorded in notesBad instead,
// so the operation that carries this object can answer bad-limit.
func (l *AdminLimits) UnmarshalJSON(b []byte) error {
	shadow := struct {
		DevicesPerAccount    *int         `json:"devicesPerAccount,omitempty"`
		ResourcesPerAccount  *int         `json:"resourcesPerAccount,omitempty"`
		BroadcastsPerAccount *int         `json:"broadcastsPerAccount,omitempty"`
		BroadcastsPerDevice  *int         `json:"broadcastsPerDevice,omitempty"`
		ClipboardMaxBytes    *int64       `json:"clipboardMaxBytes,omitempty"`
		NotesPerAccount      *json.Number `json:"notesPerAccount,omitempty"`
		NotesMaxBytes        *json.Number `json:"notesMaxBytes,omitempty"`
		MarksBytesPerAccount *int64       `json:"marksBytesPerAccount,omitempty"`
	}{}
	if err := json.Unmarshal(b, &shadow); err != nil {
		return err
	}
	*l = AdminLimits{
		DevicesPerAccount:    shadow.DevicesPerAccount,
		ResourcesPerAccount:  shadow.ResourcesPerAccount,
		BroadcastsPerAccount: shadow.BroadcastsPerAccount,
		BroadcastsPerDevice:  shadow.BroadcastsPerDevice,
		ClipboardMaxBytes:    shadow.ClipboardMaxBytes,
		MarksBytesPerAccount: shadow.MarksBytesPerAccount,
	}
	if shadow.NotesPerAccount != nil {
		// The count is an int in the model; a value the platform's int cannot hold is out of range too.
		if v, err := wholeLimit(*shadow.NotesPerAccount); err != nil || int64(int(v)) != v {
			l.notesBad = fmt.Errorf("notesPerAccount %s is not a whole number the server accepts", *shadow.NotesPerAccount)
		} else {
			n := int(v)
			l.NotesPerAccount = &n
		}
	}
	if shadow.NotesMaxBytes != nil {
		if v, err := wholeLimit(*shadow.NotesMaxBytes); err != nil {
			l.notesBad = fmt.Errorf("notesMaxBytes %s is not a whole number the server accepts", *shadow.NotesMaxBytes)
		} else {
			l.NotesMaxBytes = &v
		}
	}
	return nil
}

// wholeLimit reads a JSON number that item FY wants as a whole number within the range of an int64.
// A zero fraction is accepted (3.0 is the whole number 3); anything else is not.
func wholeLimit(n json.Number) (int64, error) {
	s := string(n)
	intPart := s
	if i := strings.IndexByte(s, '.'); i >= 0 {
		for _, c := range s[i+1:] {
			if c != '0' {
				return 0, strconv.ErrSyntax
			}
		}
		intPart = s[:i]
	}
	return strconv.ParseInt(intPart, 10, 64)
}

// AdminAuth is the first envelope of an administration stream (ticket 245, REMOTE-ADMIN.md).
type AdminAuth struct {
	Head
	Password string `json:"password"`
}

// TypeName is "admin-auth".
func (*AdminAuth) TypeName() string { return TypeAdminAuth }

// AdminAuthOK answers a successful admin-auth (ticket 245, REMOTE-ADMIN.md).
type AdminAuthOK struct {
	Head
	Token          string `json:"token"`
	ExpiresSeconds int    `json:"expiresSeconds"`
}

// TypeName is "admin-auth-ok".
func (*AdminAuthOK) TypeName() string { return TypeAdminAuthOK }

// AdminRequest is one operation over the administration stream (ticket 245, REMOTE-ADMIN.md).
type AdminRequest struct {
	Head
	ID            int64        `json:"id"`
	Token         string       `json:"token,omitempty"`
	Op            string       `json:"op"`
	Login         string       `json:"login,omitempty"`
	Password      string       `json:"password,omitempty"`
	Kind          string       `json:"kind,omitempty"`
	ExpectedLogin string       `json:"expectedLogin,omitempty"`
	MaxAccounts   *int         `json:"maxAccounts,omitempty"`
	CodeHash      string       `json:"codeHash,omitempty"`
	TargetID      string       `json:"targetId,omitempty"`
	GuestAccount  string       `json:"guestAccount,omitempty"`
	DeviceID      string       `json:"deviceId,omitempty"`
	Limits        *AdminLimits `json:"limits,omitempty"`
}

// TypeName is "admin-request".
func (*AdminRequest) TypeName() string { return TypeAdminRequest }

// AdminReply is the answer to one admin-request (ticket 245, REMOTE-ADMIN.md).
type AdminReply struct {
	Head
	ID    int64           `json:"id"`
	OK    bool            `json:"ok"`
	Data  json.RawMessage `json:"data,omitempty"`
	Code  string          `json:"code,omitempty"`
	Error string          `json:"error,omitempty"`
}

// TypeName is "admin-reply".
func (*AdminReply) TypeName() string { return TypeAdminReply }
