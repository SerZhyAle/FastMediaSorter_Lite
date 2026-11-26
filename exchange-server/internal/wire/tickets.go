package wire

import (
	"encoding/json"
	"errors"
)

// This file is the ticket channel of DEVICE-EXCHANGE 1.20 and 1.21 (items GI to GO and GQ to GS): a sealed ticket
// packet waits on the server for a receiving PC. A sender puts the sealed bytes on a data stream (`ticket-put`,
// answered `ticket-ready` and, after exactly `size` raw bytes, `ticket-stored`); a receiver lists, fetches (a data
// stream again), acknowledges and answers with a verdict on its control stream; the sender asks for the stage of
// its packets and for the receiver's project list. The server never opens a box (item DQ): every `box` below is
// carried as the bytes it came with and is checked only to be one JSON object.
const (
	TypeTicketPut         = "ticket-put"
	TypeTicketReady       = "ticket-ready"
	TypeTicketStored      = "ticket-stored"
	TypeTicketArrived     = "ticket-arrived"
	TypeTicketList        = "ticket-list"
	TypeTicketQueue       = "ticket-queue"
	TypeTicketGet         = "ticket-get"
	TypeTicketData        = "ticket-data"
	TypeTicketAck         = "ticket-ack"
	TypeTicketResult      = "ticket-result"
	TypeTicketState       = "ticket-state"
	TypeTicketStates      = "ticket-states"
	TypeTicketProjectsPut = "ticket-projects-put"
	TypeTicketProjectsGet = "ticket-projects-get"
	TypeTicketProjects    = "ticket-projects"
	TypeTicketOK          = "ticket-ok"

	// FeatureTickets is the `welcome`/`enrolled` feature of item GI: listed only together with FeatureSealed
	// and only when the server holds the ticket store.
	FeatureTickets = "tickets"
	// RoleTicketInbox is the device role of item GI: a device that receives ticket packets declares it at
	// enroll. Unlike the notes role it is a gate - the receiver's frames and the existence of a receiver at
	// all (`no-receiver`) depend on it.
	RoleTicketInbox = "ticket-inbox"

	// The stages of a packet as the server tells them (item GK, `ticket-states`).
	TicketStageStored   = "stored"
	TicketStageReceived = "received"
	TicketStageAnswered = "answered"

	// MaxTicketStateIDs is the bound of item GK on the `packetIds` of one `ticket-state`.
	MaxTicketStateIDs = 64
	// MaxPacketID is the longest packetId of item FC's grammar.
	MaxPacketID = 64
	// MaxTicketBoxBytes is the longest box the server stores with a packet (ticket FMSWIN-0389, audit finding S1). Item
	// GJ bounds the clear payload of a packet's box to 65536 bytes and item DH a box to 40 recipients, so the box as
	// written is, at its widest and with no white space: `{"v":1,` 7 + `"from":"<22>",` 32 + `"fromKey":"<87>",` 100 +
	// `"n":"<16>",` 23 + `"ct":"<87403>",` 87411 (65536 bytes and the 16-byte tag, base64url without padding) +
	// `"keys":[` 8 + 40 entries of 199 (`{"to":"<22>","enc":"<87>","wk":"<64>"}`) and 39 commas 7999 + `]}` 2, which is
	// 95582 bytes. The ceiling is 96 KiB (98304): 2722 bytes of room for the white space of a sender that pretty-prints,
	// and far under the frame (MaxFrameAuth). A box above it cannot come from a conforming sender; the server refuses
	// it `limit-reached` before a byte of the packet flows, so the box a packet carries (kept in memory and on disk
	// until the retention ends, whatever the stage) is bounded, and the records of an account with it.
	MaxTicketBoxBytes = 96 * 1024
)

// ValidPacketID reports whether s is a packetId: 1 to 64 characters of [A-Za-z0-9_-] (item FC; a UUID without
// dashes, which item GJ names first, is inside that grammar). It is strict because the id is the key of the
// packet and part of the context of its boxes.
func ValidPacketID(s string) bool {
	if len(s) < 1 || len(s) > MaxPacketID {
		return false
	}
	for i := 0; i < len(s); i++ {
		c := s[i]
		switch {
		case c >= 'a' && c <= 'z', c >= 'A' && c <= 'Z', c >= '0' && c <= '9', c == '_', c == '-':
		default:
			return false
		}
	}
	return true
}

// CheckTicketBox is the whole of what the server asks of a ticket box: it is one JSON object. Nothing inside
// it is looked at (item DQ).
func CheckTicketBox(raw json.RawMessage) error {
	if len(raw) == 0 || raw[0] != '{' {
		return errors.New("a ticket box is one JSON object")
	}
	if !json.Valid(raw) {
		return errors.New("a ticket box is not valid JSON")
	}
	return nil
}

// TicketPut opens a put on a data stream (item GK): the packet, the exact number of sealed bytes that follow
// `ticket-ready`, and the box.
type TicketPut struct {
	Head
	PacketID string          `json:"packetId"`
	Size     int64           `json:"size"`
	Box      json.RawMessage `json:"box"`
}

// TypeName is "ticket-put".
func (*TicketPut) TypeName() string { return TypeTicketPut }

// TicketReady answers a `ticket-put` that the server will take; exactly Size raw bytes follow.
type TicketReady struct{ Head }

// TypeName is "ticket-ready".
func (*TicketReady) TypeName() string { return TypeTicketReady }

// TicketStored answers a finished put and nothing else (item GK): the server holds `size` bytes.
type TicketStored struct {
	Head
	PacketID string `json:"packetId"`
	StoredAt string `json:"storedAt"`
}

// TypeName is "ticket-stored".
func (*TicketStored) TypeName() string { return TypeTicketStored }

// TicketArrived is the unsolicited hint to a receiver (items GK and GR): Count is the number of packets the
// server holds for the entry that no receiver has acknowledged, at the moment it sends the frame. It is always
// written, also when it is 0.
type TicketArrived struct {
	Head
	Count int `json:"count"`
}

// TypeName is "ticket-arrived".
func (*TicketArrived) TypeName() string { return TypeTicketArrived }

// TicketList asks for the stored packets of the account (item GK). Since is a pointer so that an absent member
// closes the stream (item AN) instead of reading as 0.
type TicketList struct {
	Head
	Since *int64 `json:"since"`
}

// TypeName is "ticket-list".
func (*TicketList) TypeName() string { return TypeTicketList }

// TicketRecord is one stored packet of a `ticket-queue`.
type TicketRecord struct {
	PacketID       string          `json:"packetId"`
	Size           int64           `json:"size"`
	StoredAt       string          `json:"storedAt"`
	SourceDeviceID string          `json:"sourceDeviceId"`
	Box            json.RawMessage `json:"box"`
}

// TicketQueue answers a `ticket-list`: the records oldest first. More is always written.
type TicketQueue struct {
	Head
	Records []TicketRecord `json:"records"`
	More    bool           `json:"more"`
}

// TypeName is "ticket-queue".
func (*TicketQueue) TypeName() string { return TypeTicketQueue }

// TicketGet asks for the sealed bytes of one packet on a data stream (item GK).
type TicketGet struct {
	Head
	PacketID string `json:"packetId"`
}

// TypeName is "ticket-get".
func (*TicketGet) TypeName() string { return TypeTicketGet }

// TicketData answers a `ticket-get`: the packet's size and box, then exactly Size raw bytes.
type TicketData struct {
	Head
	PacketID string          `json:"packetId"`
	Size     int64           `json:"size"`
	Box      json.RawMessage `json:"box"`
}

// TypeName is "ticket-data".
func (*TicketData) TypeName() string { return TypeTicketData }

// TicketAck tells the server that the receiver has no further use for the sealed bytes (items GK and GQ).
type TicketAck struct {
	Head
	PacketID string `json:"packetId"`
}

// TypeName is "ticket-ack".
func (*TicketAck) TypeName() string { return TypeTicketAck }

// TicketResult carries the verdict box of a packet (item GK), addressed to the sender device alone.
type TicketResult struct {
	Head
	PacketID string          `json:"packetId"`
	Box      json.RawMessage `json:"box"`
}

// TypeName is "ticket-result".
func (*TicketResult) TypeName() string { return TypeTicketResult }

// TicketState asks for the stage of up to 64 packets (item GK).
type TicketState struct {
	Head
	PacketIDs []string `json:"packetIds"`
}

// TypeName is "ticket-state".
func (*TicketState) TypeName() string { return TypeTicketState }

// TicketStateRecord is one packet of a `ticket-states` (item GR): the stage and, only for `answered`, the
// verdict box as the server received it.
type TicketStateRecord struct {
	PacketID string          `json:"packetId"`
	Stage    string          `json:"stage"`
	Box      json.RawMessage `json:"box,omitempty"`
}

// TicketStates answers a `ticket-state`: Records in the order of the request, one per id the server holds, `[]`
// and never null when it holds none of them.
type TicketStates struct {
	Head
	Records []TicketStateRecord `json:"records"`
}

// TypeName is "ticket-states".
func (*TicketStates) TypeName() string { return TypeTicketStates }

// TicketProjectsPut stores the newest project-list box of the entry (item GK).
type TicketProjectsPut struct {
	Head
	Box json.RawMessage `json:"box"`
}

// TypeName is "ticket-projects-put".
func (*TicketProjectsPut) TypeName() string { return TypeTicketProjectsPut }

// TicketProjectsGet asks for the newest project-list box.
type TicketProjectsGet struct{ Head }

// TypeName is "ticket-projects-get".
func (*TicketProjectsGet) TypeName() string { return TypeTicketProjectsGet }

// TicketProjects answers a `ticket-projects-get` with the box.
type TicketProjects struct {
	Head
	Box json.RawMessage `json:"box"`
}

// TypeName is "ticket-projects".
func (*TicketProjects) TypeName() string { return TypeTicketProjects }

// TicketOK answers `ticket-ack`, `ticket-result` and `ticket-projects-put` (item GK; `ticket-stored` is the data
// stream's answer to a put and nothing else). PacketID is written for the first two only.
type TicketOK struct {
	Head
	PacketID string `json:"packetId,omitempty"`
	StoredAt string `json:"storedAt"`
}

// TypeName is "ticket-ok".
func (*TicketOK) TypeName() string { return TypeTicketOK }

// --- the delivery bound of item GS ---

// TicketStatesFrameLen is the encoded length of a `ticket-states` carrying records, boxes written as they are
// held: what the server measures before it sends or stores (item GS). A frame above MaxFrameAuth is not sent.
func TicketStatesFrameLen(records []TicketStateRecord) (int, error) {
	body, err := Encode(&TicketStates{Records: records})
	return len(body), err
}

// TicketVerdictFits reports whether a `ticket-states` frame carrying the one record of a verdict alone is within
// MaxFrameAuth (item GS: a server never accepts what it could not deliver).
func TicketVerdictFits(packetID string, box json.RawMessage) bool {
	n, err := TicketStatesFrameLen([]TicketStateRecord{{PacketID: packetID, Stage: TicketStageAnswered, Box: box}})
	return err == nil && n <= MaxFrameAuth
}

// TicketProjectsFits reports whether the `ticket-projects` frame that would deliver box is within MaxFrameAuth
// (item GS, the same test for a projects box).
func TicketProjectsFits(box json.RawMessage) bool {
	body, err := Encode(&TicketProjects{Box: box})
	return err == nil && len(body) <= MaxFrameAuth
}

// --- validation ---

func (e *TicketPut) validate() error {
	if !ValidPacketID(e.PacketID) {
		return errors.New("packetId is not a packet id")
	}
	if e.Size < 1 {
		return errors.New("size is at least 1")
	}
	if err := CheckTicketBox(e.Box); err != nil {
		return errors.New("a ticket needs a box")
	}
	return nil
}

func (e *TicketStored) validate() error {
	if !ValidPacketID(e.PacketID) {
		return errors.New("packetId is not a packet id")
	}
	if _, err := ParseTime(e.StoredAt); err != nil {
		return errors.New("storedAt is not a time")
	}
	return nil
}

func (e *TicketArrived) validate() error {
	if e.Count < 0 {
		return errors.New("count is at least 0")
	}
	return nil
}

func (e *TicketList) validate() error {
	if e.Since == nil {
		return errors.New("since is required")
	}
	if *e.Since < 0 {
		return errors.New("since is at least 0")
	}
	return nil
}

func (r *TicketRecord) validate() error {
	if !ValidPacketID(r.PacketID) {
		return errors.New("packetId is not a packet id")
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
	return CheckTicketBox(r.Box)
}

func (e *TicketQueue) validate() error {
	for i := range e.Records {
		if err := e.Records[i].validate(); err != nil {
			return err
		}
	}
	return nil
}

func (e *TicketGet) validate() error {
	if !ValidPacketID(e.PacketID) {
		return errors.New("packetId is not a packet id")
	}
	return nil
}

func (e *TicketData) validate() error {
	if !ValidPacketID(e.PacketID) {
		return errors.New("packetId is not a packet id")
	}
	if e.Size < 1 {
		return errors.New("size is at least 1")
	}
	return CheckTicketBox(e.Box)
}

func (e *TicketAck) validate() error {
	if !ValidPacketID(e.PacketID) {
		return errors.New("packetId is not a packet id")
	}
	return nil
}

func (e *TicketResult) validate() error {
	if !ValidPacketID(e.PacketID) {
		return errors.New("packetId is not a packet id")
	}
	if err := CheckTicketBox(e.Box); err != nil {
		return errors.New("a verdict needs a box")
	}
	return nil
}

func (e *TicketState) validate() error {
	if len(e.PacketIDs) < 1 || len(e.PacketIDs) > MaxTicketStateIDs {
		return errors.New("packetIds holds 1 to 64 ids")
	}
	for _, id := range e.PacketIDs {
		if !ValidPacketID(id) {
			return errors.New("a packetId is not a packet id")
		}
	}
	return nil
}

func (e *TicketStates) validate() error {
	for _, r := range e.Records {
		if !ValidPacketID(r.PacketID) {
			return errors.New("packetId is not a packet id")
		}
		switch r.Stage {
		case TicketStageStored, TicketStageReceived:
			if len(r.Box) != 0 {
				return errors.New("only an answered packet carries a box")
			}
		case TicketStageAnswered:
			if err := CheckTicketBox(r.Box); err != nil {
				return errors.New("an answered packet carries its box")
			}
		default:
			return errors.New("stage is stored, received or answered")
		}
	}
	return nil
}

func (e *TicketProjectsPut) validate() error {
	if err := CheckTicketBox(e.Box); err != nil {
		return errors.New("a projects put needs a box")
	}
	return nil
}

func (e *TicketProjects) validate() error {
	if err := CheckTicketBox(e.Box); err != nil {
		return errors.New("a projects answer needs a box")
	}
	return nil
}

func (e *TicketOK) validate() error {
	if e.PacketID != "" && !ValidPacketID(e.PacketID) {
		return errors.New("packetId is not a packet id")
	}
	if _, err := ParseTime(e.StoredAt); err != nil {
		return errors.New("storedAt is not a time")
	}
	return nil
}
