package main

import (
	"bytes"
	"crypto/sha256"
	"embed"
	"encoding/hex"
	"encoding/json"
	"fmt"
	"time"

	"fms/exchange-server/internal/accounts"
	"fms/exchange-server/internal/testkit"
	"fms/exchange-server/internal/wire"
)

// The ticket transcripts of DEVICE-EXCHANGE 1.21 (ticket FMSWIN-0389, items GI to GO and GQ to GS, README section 45): the
// sealed ticket channel. They are printed by `-tickets` and are NOT part of frames-v2.json: that file is the adopted 1.1
// corpus and keeps its bytes, exactly as the settings, the notes, the schedule and the command transcripts do. Every server
// here advertises `sealed` AND `tickets` (rigOpts.sealed, rigOpts.tickets); no older scenario turns the store on.
//
// A transcript has one server and one life, so the cases that need another limit, another capacity or another clock are
// transcripts of their own: `tickets` (the whole round trip and the refusals), `tickets-paging` (`more`), `tickets-limits`
// (the limits and the server-wide capacity), `tickets-capacity` (an answer or a verdict a frame cannot carry) and
// `tickets-expiry` (the retention). The server never opens a box (item DQ). The one packet that is carried end to end is the
// catalog fixture vectors/ticket-packet-v1/ticket-vector-s0045-a, embedded as five byte-for-byte copies and checked by
// SHA-256; its box is item GJ's and its bytes are sealed under the info `fmsx-e2e-v1 ticket` (sealer.go). The boxes of the
// frames the server refuses before it stores anything, and of the packets of the paging, limits, capacity and expiry
// transcripts, are padding boxes: no device ever reads them.

// ticketsContractVersion is the version whose items this file carries: items GI to GO (1.20) and GQ to GS (1.21).
const ticketsContractVersion = "1.21"

const (
	ticketFixtureID  = "ticket-vector-s0045-a"
	ticketFixtureDir = "testdata/ticket-packet-v1/ticket-vector-s0045-a/"

	// The other packets of the main transcript: 1 to 64 characters of [A-Za-z0-9_-] (item FC).
	ticketExpiredID = "ticket-example-expired"
	ticketStoredID  = "ticket-example-stored"
	ticketAbsentID  = "ticket-example-absent"

	// ticketExpiredVerdict is the clear payload of the verdict of item GQ, character for character as the contract prints it
	// for a packet created 2026-11-16 00:00 UTC with `ttlSeconds` 604800 and opened 2026-11-23 01:00 UTC.
	ticketExpiredVerdict = `{"error":"PacketExpired","detail":"The lifetime ended 2026-11-23T00:00:00Z; the packet was opened 2026-11-23T01:00:00Z."}`

	// ticketRetentionSeconds is the server's own retention of item GK: 604800 seconds after `storedAt`.
	ticketRetentionSeconds = 604800
)

//go:embed testdata/ticket-packet-v1/ticket-vector-s0045-a/*
var ticketFixtureFS embed.FS

// ticketFixtureSums are the SHA-256 of the five files of the catalog fixture (vectors/ticket-packet-v1/PROVENANCE.txt). A
// copy that differs by one byte stops the generator.
var ticketFixtureSums = []struct{ Name, SHA256 string }{
	{"manifest.json", "d24baab4374df3606f2afe0ec0403f5dec31d0b28ef5080a1c69da5f3f3d9d76"},
	{"text.md", "2048e993cd9168c8d4ec87eab0fd985c0cca3a95850c7c6eb4d7c1328ffcea9e"},
	{"voice-note.m4a", "5f3f0a4be9e9eb7e6fbb753f61ea050c26418bcbe887f04140fdc57faee61ff2"},
	{"screenshot-01.png", "12fbc866f242cd5e66ed836c07a17b0ff21d73ac33d0d84015be54d145a61172"},
	{"app-log.txt", "9825475a4a3a6e80628967f3b9ac8211c708e53d877be67ee308416360f86346"},
}

func sumHex(b []byte) string {
	s := sha256.Sum256(b)
	return hex.EncodeToString(s[:])
}

// ticketFile is one entry of a packet's manifest as item GJ's box names it, and as the fixture's manifest.json writes it.
type ticketFile struct {
	Name     string `json:"name"`
	Size     int    `json:"size"`
	SHA256   string `json:"sha256"`
	MIMEType string `json:"mimeType"`
	Role     string `json:"role"`
}

// ticketBoxPayload is the clear payload of a packet's box (item GJ), the members in the contract's order.
type ticketBoxPayload struct {
	FormatVersion    int          `json:"formatVersion"`
	PacketID         string       `json:"packetId"`
	CreatedAtEpochMs int64        `json:"createdAtEpochMs"`
	TTLSeconds       int64        `json:"ttlSeconds"`
	Files            []ticketFile `json:"files"`
	ManifestSize     int          `json:"manifestSize"`
	ManifestSHA256   string       `json:"manifestSha256"`
}

// sealedTicket is what a replayer needs of a sealed packet: the clear bytes (the payload files in the order of `files`, then
// manifest.json) and what the sealed bytes - the raw step of the transcript - must come to.
type sealedTicket struct {
	PacketID     string `json:"packetId"`
	Fixture      string `json:"fixture,omitempty"`
	Info         string `json:"info"`
	ClearSize    int    `json:"clearSize"`
	ClearSHA256  string `json:"clearSha256"`
	Segments     int    `json:"segments"`
	SealedSize   int    `json:"sealedSize"`
	SealedSHA256 string `json:"sealedSha256"`
}

// ticketNegative is a change the receiver must refuse to open (item GO).
type ticketNegative struct {
	Name           string `json:"name"`
	Case           string `json:"case"`
	Context        string `json:"context,omitempty"`
	FlipSealedByte *int   `json:"flipSealedByteAt,omitempty"`
	Expect         string `json:"expect"`
}

type ticketFixtureFileView struct {
	Name   string `json:"name"`
	Size   int    `json:"size"`
	SHA256 string `json:"sha256"`
}

type ticketFixtureView struct {
	Source   string                  `json:"source"`
	PacketID string                  `json:"packetId"`
	Files    []ticketFixtureFileView `json:"files"`
	Note     string                  `json:"note"`
}

// ticketsFile is what `-tickets` prints.
type ticketsFile struct {
	Contract        string            `json:"contract"`
	ContractVersion string            `json:"contractVersion"`
	Sections        string            `json:"sections"`
	Producer        string            `json:"producer"`
	Notes           []string          `json:"notes"`
	Fixture         ticketFixtureView `json:"fixture"`
	Transcripts     []*transcript     `json:"transcripts"`
	Sealed          sealedFile        `json:"sealed"`
	Negatives       []ticketNegative  `json:"negatives"`
}

func ticketsNotes() []string {
	return []string{
		"The transcripts were produced by the real exchange server (engine, directory, accounts, ticket store) over TLS on loopback, with seeded id and token sources, the fixed device keys of e2e-v1.json and an injected clock that starts at 2026-10-07T12:00:00Z and moves only in `tickets-expiry`. The bytes are a function of the code and nothing else. It is a separate file: frames-v2.json is the adopted 1.1 corpus and does not change.",
		"A step is one frame as it crossed the stream above TLS: `json` is the body, `hex` is the whole frame (the 4-byte big-endian length, then the body). A step with `hex`, a `note` and no `json` is a raw byte run - the sealed bytes after `ticket-ready` or after the members of `ticket-data` - recorded as the sealed-clipboard transcripts record theirs; `closed` is a stream the server closed with nothing more to say. A step with only a `note` (empty `stream` and `direction`) is not a frame: it says what the script did between two frames - in `tickets-expiry`, that the injected clock moved and the store was swept - and a replayer has nothing to send or expect for it.",
		"The five transcripts are separate because a transcript has one server and one life: `tickets` (every frame, the stages and the refusals of a guest, the limit, the missing receiver and the duplicate), `tickets-paging` (a `ticket-queue` that cannot hold every record, `more`), `tickets-limits` (a small `ticketBytes`, `ticketsPerAccount` and server-wide capacity), `tickets-capacity` (a verdict and a `ticket-states` answer a frame cannot carry) and `tickets-expiry` (the retention).",
		"Every server lists `tickets` in `enrolled.features` together with `sealed` (item GI). The receiver is a device that declared the role `ticket-inbox` (the e2e-v1 `tablet` plays the PC), the sender a device that declared none (the `phone`); a `guest` account has no queue. A put and a fetch are on data streams (`hello`, then the frame, as item BW's clipboard); everything else is on the control stream, where a request awaits its one answer (item EF).",
		"The order of the server's checks of a put is item GK's: a `guest` account (`not-permitted`), the frame, the limits (`limit-reached`, and `capacity` for the server-wide bound), then `no-receiver`, then `duplicate`. In `tickets` a guest asking for more than any account may is refused `not-permitted`, an oversized put with no receiver `limit-reached`, a put within the limits with no receiver `no-receiver`, and a put of an acknowledged packet `duplicate`; in `tickets-limits` the limit and the capacity are met in the same order. A refusal stores nothing and the server closes the data stream after it.",
		"The packet carried end to end is the catalog fixture vectors/ticket-packet-v1/ticket-vector-s0045-a: its five files are embedded as byte-for-byte copies and checked by SHA-256 (`fixture`). The box is item GJ's (context `ticket:<packetId>`, addressed to the receiver, the clear payload `formatVersion`, `packetId`, `createdAtEpochMs`, `ttlSeconds`, `files`, `manifestSize`, `manifestSha256`); the clear bytes are the payload files in the order of `files`, then manifest.json, sealed in segments of 65536 under the value key of the info `fmsx-e2e-v1 ticket` (item DN's mechanism); the sealed size is the clear size plus 16 bytes per segment. `tickets/packet` is the packet the receiver fetches; `tickets/packet-first-attempt` is the first sealing of the same files, which a retry replaced.",
		"A short stream is answered `refused` with `unavailable` and drops everything it carried, so that a retry starts clean (item GK says only \"answers `refused`\"; the reason is this server's choice). A put for a `packetId` that is stored and not yet acknowledged replaces it: the retry has another sealing of the same packet, so the bytes the receiver fetches are the retry's, and `ticket-arrived` still counts one packet.",
		"`ticket-list` carries `since`, read by this server as the number of the oldest stored packets the receiver has already skipped: `since` 0 lists from the oldest, `since` 1 from the second. `ticket-queue.more` is true when the frame could not hold every record from there. A packet that was acknowledged is not listed any more.",
		"A refused packet is acknowledged before it is answered (item GQ): `ticket-example-expired` is a packet whose own lifetime elapsed before the receiver opened its box; the receiver sends `ticket-ack`, then `ticket-result` with the verdict of item GQ (the payload is the contract's example, character for character). The stage goes `stored`, `received`, `answered`, and a later put of the same `packetId` is `duplicate`. The clear payload of the verdict of the fixture, and of the projects box, are specimens of the members item GK names: the server never reads them, and their values are illustrative.",
		"`ticket-states` answers in the order of the request, once per id the server holds, `box` only for `answered`; an id the server does not hold is absent and a repeated id is answered once (item GR). An answer above 262144 bytes is not sent: the answer is `refused` with `capacity` and the sender asks again with fewer ids (item GS). A verdict whose `ticket-states` frame alone would be above 262144 bytes is refused `capacity` and nothing is stored: `tickets-capacity` makes it with a `ticket-result` frame that fits by 8 bytes and a `ticket-states` frame that does not. The `ticket-projects` frame is 4 bytes shorter than the `ticket-projects-put` that carries the same box, so a projects box can never be refused `capacity` by a frame that was accepted; no vector shows it.",
		"The padding boxes of `tickets-paging` (88000 bytes, the size of a box that item GJ's largest clear payload comes to), of `tickets-capacity` and of the packets of `tickets-limits` and `tickets-expiry` are `{\"ct\":\"...\"}` objects: the server never opens, checks or changes a box (item DH), so the listings, the limits and the stages are the same for any object of that size.",
		"`tickets-expiry` moves the injected clock and sweeps the store by calling its sweep directly: the vector server's own sweep interval is one hour, so no timer fires during a transcript. A packet is held at 604799 seconds after `storedAt` and gone at 604800 (item GK), the stage records and the verdicts with it; a later `ticket-get` is `not-found`, a `ticket-state` has no record and the packetId may be put again. A replay against another server makes its own sweep run at that moment.",
		"Not in this file, because a transcript has one server and one life: a frame with a missing or mistyped member (the server closes the stream and sends no answer, item EO), the frames while the feature is off or `sealed` is not listed, a put whose account is removed or made a guest while it runs, and the log lines (a `packetId` named by the first 8 hex characters of its SHA-256). They are tests of the server (internal/rendezvous, internal/tickets, internal/wire).",
	}
}

func ticketsSealedNotes() []string {
	return []string{
		"Every box here was sealed by the generator (cmd/exchange-vectors/sealer.go) over the fixed keys of the shared vector file e2e-v1.json, with the ephemeral keys, the content keys and the nonces drawn from seeded sources. The exchange server did not make, open or check any of them (item DH): it stored and delivered them.",
		"A `device` names a device of e2e-v1.json (`devices[].name`): that file holds its private key. A replaying product opens the `box` as a recipient of `to` with that key and the `context` given here (built from the `packetId`, never read from the box), trusting the key of `from` for the sender; the result must be the `payload`. The box of a packet is addressed to the receiver, the verdict to the sender device alone, the projects box to every device of the entry that holds `e2e-v1`.",
		"A `ticket` member names what the sealed bytes of a packet are: the clear bytes have `clearSize` and `clearSha256`, are cut into `segments` of 65536 and sealed under the value key of `info` (HKDF-SHA256 of the box's content key, empty salt), the nonce of a segment being its index and its last flag as for a clipboard value (item DN); the raw bytes of the transcript step after `ticket-ready` (and after `ticket-data`) are those bytes, `sealedSize` and `sealedSha256` their length and hash. The clear bytes of the fixture are the payload files in the order of `files`, then manifest.json, as the five files of vectors/ticket-packet-v1/ticket-vector-s0045-a.",
		"`deviceId` is the id this transcript's server knew the device by: the `to` of the box's `keys` entries and the `from` of the box. Each transcript has its own server, and only `tickets` carries boxes that open.",
		"`negatives` lists changes a receiver must refuse: a box opened under the context of another packet, as a verdict or as a projects box, a verdict opened under the context of another packet, and one changed byte of the sealed packet (which one segment's tag fails, so the receiver discards the packet and places nothing). The generator checked that every one of them fails.",
	}
}

func ticketFixtureDocument(spec ticketSpec) ticketFixtureView {
	v := ticketFixtureView{
		Source:   "vectors/ticket-packet-v1/" + ticketFixtureID + "/",
		PacketID: spec.ID,
		Note:     "five byte-for-byte copies of the catalog fixture, pinned by SHA-256; the clear bytes of the packet are the files below in this order, then manifest.json",
	}
	for _, f := range spec.Files {
		v.Files = append(v.Files, ticketFixtureFileView{Name: f.Name, Size: len(f.Data), SHA256: sumHex(f.Data)})
	}
	v.Files = append(v.Files, ticketFixtureFileView{Name: "manifest.json", Size: len(spec.Manifest), SHA256: sumHex(spec.Manifest)})
	return v
}

func ticketsDocument(trs []*transcript, cases []sealedCase, negatives []ticketNegative) ticketsFile {
	f := ticketsFile{
		Contract: contractID, ContractVersion: ticketsContractVersion, Sections: "5.3, 6.1, 7.2, 7.4, 7.9, 7.10, 27, 45, items GI to GO, GQ to GS", Producer: producerName,
		Notes: ticketsNotes(), Fixture: ticketFixtureDocument(ticketFixtureSpec()), Transcripts: trs, Negatives: negatives,
		Sealed: sealedFile{
			Section: "27 (item DH); the contexts of a ticket are ticket:<packetId>, ticket-result:<packetId> and ticket-projects (item GJ)",
			Keys:    "e2e-v1.json (DEVICE-EXCHANGE vectors, 27 items DF to DP): the private key of every device named here",
			Notes:   ticketsSealedNotes(),
			Cases:   cases,
		},
	}
	for _, n := range []string{"phone", "tablet"} {
		f.Sealed.Devices = append(f.Sealed.Devices, sealedDevice{Name: n, E2EKey: *e2eDevices[n].Key()})
	}
	return f
}

// generateTicketTranscript runs the ticket scenarios of DEVICE-EXCHANGE 1.21 (ticket FMSWIN-0389, items GI to GO and GQ to
// GS) and renders the file: the transcripts, the boxes they carry and the negatives. Like the settings, the notes, the
// schedule and the command transcripts it is separate from the adopted 1.1 corpus: generate never runs it, so frames-v2.json
// and the other hashed files keep their bytes.
func generateTicketTranscript() (data []byte, err error) {
	defer func() {
		if r := recover(); r != nil {
			if f, ok := r.(genFailure); ok {
				err = f
				return
			}
			panic(r)
		}
	}()
	tr, cases, negatives := scenarioTickets()
	trs := []*transcript{tr, scenarioTicketsPaging(), scenarioTicketsLimits(), scenarioTicketsStatesCapacity(), scenarioTicketsExpiry()}
	data, err = render(ticketsDocument(trs, cases, negatives))
	if err == nil {
		err = closeErr
	}
	return data, err
}

// --- the packet ---

type ticketFileSpec struct {
	Name, MIME, Role string
	Data             []byte
}

// ticketSpec is a packet before it is sealed: its files in order, its manifest.json bytes and the members of its box.
type ticketSpec struct {
	ID        string
	CreatedMs int64
	TTL       int64
	Files     []ticketFileSpec
	Manifest  []byte
	Fixture   string // the catalog fixture the packet is a copy of, "" for a packet of the generator's own
}

// build returns the clear bytes (the payload files in order, then manifest.json) and the clear payload of the box (item GJ).
func (s ticketSpec) build() (clear, payload []byte) {
	p := ticketBoxPayload{FormatVersion: 1, PacketID: s.ID, CreatedAtEpochMs: s.CreatedMs, TTLSeconds: s.TTL}
	for _, f := range s.Files {
		clear = append(clear, f.Data...)
		p.Files = append(p.Files, ticketFile{Name: f.Name, Size: len(f.Data), SHA256: sumHex(f.Data), MIMEType: f.MIME, Role: f.Role})
	}
	clear = append(clear, s.Manifest...)
	p.ManifestSize, p.ManifestSHA256 = len(s.Manifest), sumHex(s.Manifest)
	raw, err := json.Marshal(p)
	if err != nil {
		failf("packet %s: %v", s.ID, err)
	}
	if len(raw) > 65536 {
		failf("packet %s: the box payload is %d bytes, item GJ allows 65536", s.ID, len(raw))
	}
	return clear, raw
}

// ticketFixtureSpec reads the catalog fixture out of the embedded copies and fails unless every file is the catalog's.
func ticketFixtureSpec() ticketSpec {
	read := func(name string) []byte {
		b, err := ticketFixtureFS.ReadFile(ticketFixtureDir + name)
		if err != nil {
			failf("the ticket fixture: %v", err)
		}
		return b
	}
	for _, f := range ticketFixtureSums {
		if got := sumHex(read(f.Name)); got != f.SHA256 {
			failf("the ticket fixture %s: SHA-256 %s, the catalog's file is %s", f.Name, got, f.SHA256)
		}
	}
	manifest := read("manifest.json")
	var m struct {
		PacketID         string       `json:"packetId"`
		CreatedAtEpochMs int64        `json:"createdAtEpochMs"`
		TTLSeconds       int64        `json:"ttlSeconds"`
		Files            []ticketFile `json:"files"`
	}
	if err := json.Unmarshal(manifest, &m); err != nil {
		failf("the ticket fixture manifest: %v", err)
	}
	if m.PacketID != ticketFixtureID || len(m.Files) == 0 {
		failf("the ticket fixture manifest names %q with %d files", m.PacketID, len(m.Files))
	}
	spec := ticketSpec{ID: m.PacketID, CreatedMs: m.CreatedAtEpochMs, TTL: m.TTLSeconds, Manifest: manifest, Fixture: ticketFixtureID}
	for _, f := range m.Files {
		data := read(f.Name)
		if len(data) != f.Size || sumHex(data) != f.SHA256 {
			failf("the ticket fixture file %s is not what its manifest says", f.Name)
		}
		spec.Files = append(spec.Files, ticketFileSpec{Name: f.Name, MIME: f.MIMEType, Role: f.Role, Data: data})
	}
	return spec
}

// syntheticTicket is a small packet of the generator's own, for the cases that need a second and a third packet beside the
// fixture. Its manifest.json is a specimen.
func syntheticTicket(id string, createdMs int64, text string) ticketSpec {
	manifest := []byte(fmt.Sprintf("{\"schemaVersion\":2,\"payloadKind\":\"TICKET\",\"packetId\":%q,\"fileNames\":[\"text.md\"],\"ttlSeconds\":604800,\"text\":%q}\n", id, text))
	return ticketSpec{ID: id, CreatedMs: createdMs, TTL: 604800, Manifest: manifest,
		Files: []ticketFileSpec{{Name: "text.md", MIME: "text/markdown", Role: "text", Data: []byte(text)}}}
}

// ticketPacket is a packet as it goes on the wire: its box and its sealed bytes, with what the receiver opens them to.
type ticketPacket struct {
	ID      string
	Box     json.RawMessage
	Sealed  []byte
	Clear   []byte
	Payload []byte
	CK      []byte
}

// rawPacket is a packet nobody opens: a padding box and n bytes standing for the sealed bytes.
func rawPacket(id string, box json.RawMessage, n int, fill byte) *ticketPacket {
	return &ticketPacket{ID: id, Box: box, Sealed: bytes.Repeat([]byte{fill}, n)}
}

// ticketFrameLen is the length of the body an envelope encodes to, computed with the codec itself.
func ticketFrameLen(e wire.Envelope) int {
	body, err := wire.Encode(e)
	if err != nil {
		failf("encode %s: %v", e.TypeName(), err)
	}
	return len(body)
}

// --- the scenario's rig ---

type ticketRun struct {
	r     *rig
	tr    *transcript
	cases []sealedCase

	phone, tablet       party // the sender and the receiver
	phoneTok, tabletTok string
	pc, rc              *sess // their control streams
}

// newTicketRun starts a server that lists `sealed` and `tickets`. params changes the limits, total is the server-wide byte
// bound of the store (0: its default).
func newTicketRun(name string, params func(*rendezvousParams), total int64) *ticketRun {
	r := newRig(name, rigOpts{sealed: true, tickets: true, ticketTotal: total, logins: []string{account}, params: params})
	return &ticketRun{r: r, tr: r.newTranscript(name, "")}
}

// enrollDevice enrolls a keyed device and checks that the server lists `sealed` and `tickets`. The stream comes back
// authenticated, its role not yet fixed.
func (t *ticketRun) enrollDevice(id, name, product string, rl []string, dev e2eDevice, purpose string) (*sess, party, string) {
	s := t.r.open(t.tr, id, "tls", purpose)
	p := party{Dev: dev, ID: t.r.newID()}
	s.send(&wire.Enroll{Login: account, Password: testkit.TestPassword, DeviceID: p.ID, DeviceName: name, Product: product,
		ProductVersion: "1.0.0", Platform: "vector", Roles: rl, Capabilities: []string{wire.E2ECapability}, KeepaliveSeconds: 30,
		E2EKey: dev.Key()})
	en := s.expect(wire.TypeEnrolled).(*wire.Enrolled)
	if !hasString(en.Features, wire.FeatureSealed) || !hasString(en.Features, wire.FeatureTickets) {
		failf("%s: the server lists %v, want sealed and tickets", id, en.Features)
	}
	s.auth()
	return s, p, en.DeviceToken
}

// enrollSender enrolls the phone, which declares no ticket role, and fixes its stream as a control stream.
func (t *ticketRun) enrollSender(id string) {
	s, p, tok := t.enrollDevice(id, "Vector phone", "fms-android", roles("resource-consumer"), e2eDevices["phone"],
		"the sender: enroll with the account's password, declaring the capability e2e-v1 and the device key (item DF); no ticket role (item GI)")
	t.tr.note("`enrolled.features` lists `tickets` together with `sealed` (item GI): the sender may use the ticket frames; it declares no role and needs `e2e-v1` only")
	t.pc, t.phone, t.phoneTok = s, p, tok
	t.r.control(s, p.ID)
}

// enrollReceiver enrolls the PC, which declares the role `ticket-inbox`, and fixes its stream as a control stream.
func (t *ticketRun) enrollReceiver(id string) {
	s, p, tok := t.enrollDevice(id, "Vector PC", "fms-windows", roles("resource-consumer", wire.RoleTicketInbox), e2eDevices["tablet"],
		"the receiver: enroll with the account's password, declaring the role ticket-inbox (item GI), the capability e2e-v1 and the device key (item DF)")
	t.tr.note("the receiver declares the role `ticket-inbox`: it is a gate - the receiver's frames and the existence of a receiver at all (`no-receiver`) depend on it")
	t.rc, t.tablet, t.tabletTok = s, p, tok
	t.r.control(s, p.ID)
}

// seal makes one box for the transcript and records it with its clear payload.
func (t *ticketRun) seal(name, context string, from party, to []party, payload string) (json.RawMessage, []byte) {
	box, ck := sealBox(t.tr.Name+"/"+name, from, to, context, payload)
	c := sealedCase{Name: t.tr.Name + "/" + name, Transcript: t.tr.Name, Context: context, From: from.view(),
		Payload: json.RawMessage(payload), Box: box}
	for _, p := range to {
		c.To = append(c.To, p.view())
	}
	t.cases = append(t.cases, c)
	return box, ck
}

// sealPacket seals a packet from the sender for the receiver: item GJ's box with the context `ticket:<packetId>`, and the
// bytes in segments of 65536 under the info `fmsx-e2e-v1 ticket`.
func (t *ticketRun) sealPacket(name string, spec ticketSpec) *ticketPacket {
	clear, payload := spec.build()
	box, ck := t.seal(name, "ticket:"+spec.ID, t.phone, []party{t.tablet}, string(payload))
	sealed := sealSegments(ck, ticketInfo, clear)
	segments := (len(clear) + clipSegment - 1) / clipSegment
	if len(sealed) != len(clear)+16*segments {
		failf("packet %s: %d sealed bytes for %d clear bytes in %d segments", spec.ID, len(sealed), len(clear), segments)
	}
	t.cases[len(t.cases)-1].Ticket = &sealedTicket{PacketID: spec.ID, Fixture: spec.Fixture, Info: ticketInfo,
		ClearSize: len(clear), ClearSHA256: sumHex(clear), Segments: segments, SealedSize: len(sealed), SealedSHA256: sumHex(sealed)}
	return &ticketPacket{ID: spec.ID, Box: box, Sealed: sealed, Clear: clear, Payload: payload, CK: ck}
}

// openAsReceiver is the receiver's side of a fetch: the box opens with the receiver's key under the packet's context, every
// segment opens, and the clear bytes are the packet's.
func (t *ticketRun) openAsReceiver(p *ticketPacket, box json.RawMessage, got []byte) {
	payload, ck, err := openBox(box, t.tablet.ID, t.tablet.Dev.private(), t.phone.Dev.KEM, "ticket:"+p.ID)
	if err != nil {
		failf("the receiver cannot open the box of %s: %v", p.ID, err)
	}
	if !bytes.Equal(payload, p.Payload) {
		failf("the box of %s opens to another payload", p.ID)
	}
	clear, err := openSegments(ck, ticketInfo, got)
	if err != nil {
		failf("the receiver cannot open the bytes of %s: %v", p.ID, err)
	}
	if !bytes.Equal(clear, p.Clear) {
		failf("the bytes of %s open to other clear bytes", p.ID)
	}
}

// --- the scripted steps ---

// putOn runs a complete put on a data stream that has said hello: ticket-put, ticket-ready, the sealed bytes raw,
// ticket-stored and the server's close. The hint to the receiver is read by the caller.
func (t *ticketRun) putOn(s *sess, p *ticketPacket, storedNote string) {
	s.send(&wire.TicketPut{PacketID: p.ID, Size: int64(len(p.Sealed)), Box: p.Box})
	s.expect(wire.TypeTicketReady)
	s.stopRecording()
	s.sendRaw(fmt.Sprintf("exactly the %d sealed bytes follow ticket-ready: raw, no frames and no chunk headers", len(p.Sealed)), p.Sealed)
	s.startRecording()
	st := s.expect(wire.TypeTicketStored).(*wire.TicketStored)
	if st.PacketID != p.ID || st.StoredAt != wire.FormatTime(t.r.clock.Now()) {
		failf("ticket-stored: %+v", st)
	}
	if storedNote != "" {
		t.tr.note(storedNote)
	}
	s.expectClosed()
}

// put opens the sender's data stream and runs a complete put.
func (t *ticketRun) put(stream, purpose string, p *ticketPacket, storedNote string) {
	t.putOn(t.r.hello(t.tr, stream, purpose, t.phone.ID, t.phoneTok), p, storedNote)
}

// putRefused opens a data stream of a device and sends a put the server refuses: the answer is `refused` with the reason and
// the server closes the stream; nothing is stored.
func (t *ticketRun) putRefused(stream, purpose, devID, token string, put *wire.TicketPut, reason wire.Reason, note string) {
	s := t.r.hello(t.tr, stream, purpose, devID, token)
	s.send(put)
	s.expectRefused(reason)
	t.tr.note(note)
	s.expectClosed()
}

// refusePut is putRefused for the sender.
func (t *ticketRun) refusePut(stream, purpose, packetID string, size int64, box json.RawMessage, reason wire.Reason, note string) {
	t.putRefused(stream, purpose, t.phone.ID, t.phoneTok, &wire.TicketPut{PacketID: packetID, Size: size, Box: box}, reason, note)
}

// arrived reads the hint the server queued for the receiver after a stored put.
func (t *ticketRun) arrived(want int, note string) {
	a := t.rc.expect(wire.TypeTicketArrived).(*wire.TicketArrived)
	if a.Count != want {
		failf("ticket-arrived: count %d, want %d", a.Count, want)
	}
	if note != "" {
		t.tr.note(note)
	}
}

func (t *ticketRun) list(since int64, note string) *wire.TicketQueue {
	t.rc.send(&wire.TicketList{Since: int64Ptr(since)})
	q := t.rc.expect(wire.TypeTicketQueue).(*wire.TicketQueue)
	if note != "" {
		t.tr.note(note)
	}
	return q
}

// wantQueue requires the records of a ticket-queue, oldest first, as the packets the sender put.
func (t *ticketRun) wantQueue(what string, q *wire.TicketQueue, more bool, want ...*ticketPacket) {
	if q.More != more || len(q.Records) != len(want) {
		failf("%s: %d records, more %v; want %d, more %v", what, len(q.Records), q.More, len(want), more)
	}
	for i, rec := range q.Records {
		w := want[i]
		if rec.PacketID != w.ID || rec.Size != int64(len(w.Sealed)) || rec.SourceDeviceID != t.phone.ID ||
			rec.StoredAt != wire.FormatTime(instant) || !sameJSON(rec.Box, w.Box) {
			failf("%s: record %d is %s of %d bytes from %s stored %s", what, i, rec.PacketID, rec.Size, rec.SourceDeviceID, rec.StoredAt)
		}
	}
}

func (t *ticketRun) wantOK(what string, ok *wire.TicketOK, id string) {
	if ok.PacketID != id || ok.StoredAt != wire.FormatTime(t.r.clock.Now()) {
		failf("%s: ticket-ok %+v", what, ok)
	}
}

func (t *ticketRun) ack(id, note string) {
	t.rc.send(&wire.TicketAck{PacketID: id})
	t.wantOK("ticket-ack of "+id, t.rc.expect(wire.TypeTicketOK).(*wire.TicketOK), id)
	if note != "" {
		t.tr.note(note)
	}
}

func (t *ticketRun) result(id string, box json.RawMessage, note string) {
	t.rc.send(&wire.TicketResult{PacketID: id, Box: box})
	t.wantOK("ticket-result of "+id, t.rc.expect(wire.TypeTicketOK).(*wire.TicketOK), id)
	if note != "" {
		t.tr.note(note)
	}
}

func (t *ticketRun) states(ids []string, note string) *wire.TicketStates {
	t.pc.send(&wire.TicketState{PacketIDs: ids})
	st := t.pc.expect(wire.TypeTicketStates).(*wire.TicketStates)
	if note != "" {
		t.tr.note(note)
	}
	return st
}

type wantStage struct {
	ID    string
	Stage string
	Box   json.RawMessage
}

// wantStages requires the records of a ticket-states, in order: the stage, and the verdict box for `answered` only.
func (t *ticketRun) wantStages(what string, st *wire.TicketStates, want ...wantStage) {
	if len(st.Records) != len(want) {
		failf("%s: %d records, want %d", what, len(st.Records), len(want))
	}
	for i, rec := range st.Records {
		w := want[i]
		if rec.PacketID != w.ID || rec.Stage != w.Stage || (len(rec.Box) == 0) != (len(w.Box) == 0) ||
			(len(w.Box) != 0 && !sameJSON(rec.Box, w.Box)) {
			failf("%s: record %d is %s %s", what, i, rec.PacketID, rec.Stage)
		}
	}
}

// --- the transcripts ---

// scenarioTickets is the round trip of the sealed ticket channel (DEVICE-EXCHANGE 1.21, items GI to GO and GQ to GS) on one
// server with the default limits: the refusals in the order of item GK, a short stream, a put, a retry that replaces it,
// the hint, the listing, a fetch of the catalog fixture, the acknowledgement and the stage `received`, the verdict and the
// stage `answered`, a packet refused as expired, the states, the projects, and the sealing negatives. It returns the
// transcript, the boxes it carries and the negatives.
func scenarioTickets() (*transcript, []sealedCase, []ticketNegative) {
	t := newTicketRun("tickets", nil, 0)
	defer mustClose(t.r)
	r, tr := t.r, t.tr
	tr.Description = "The sealed ticket channel (DEVICE-EXCHANGE 1.21, items GI to GO and GQ to GS) on a server that lists `sealed` and `tickets`: " +
		"a sender puts the sealed bytes of a packet on a data stream (ticket-put, ticket-ready, the bytes, ticket-stored) and the server hints the " +
		"receiving PC (ticket-arrived); the PC lists, fetches on a data stream, acknowledges and answers with a verdict; the sender asks for the stage " +
		"of its packets and for the PC's project list. The server never opens a box and answers each refusal in the order of item GK. The packet " +
		"carried end to end is the catalog fixture ticket-vector-s0045-a."
	tooLarge := accounts.DefaultTicketBytes + 1

	// --- the sender, and the refusals that need no receiver ---
	t.enrollSender("phone-control")

	if _, _, err := r.env.Ops.AddAccountKind("visitor", testkit.TestPassword, "guest"); err != nil {
		failf("guest account: %v", err)
	}
	g, gDev, gTok := r.enroll(tr, "guest-enroll", "visitor", "Vector guest", "fms-web", roles("resource-consumer"), "")
	g.close()
	t.putRefused("guest-put", "a guest's data stream: ticket-put, refused before anything else is looked at (item GK, check 1)", gDev, gTok,
		&wire.TicketPut{PacketID: "ticket-guest", Size: tooLarge, Box: unreadBox}, wire.ReasonNotPermitted,
		"a `guest` account has no ticket queue (item AO): `not-permitted`, although the declared size is also above every limit - the guest is the first check")

	t.refusePut("put-too-large", "the sender's data stream: a put above ticketBytes while the entry has no receiver (item GK, check 3)",
		"ticket-too-large", tooLarge, unreadBox, wire.ReasonLimitReached,
		"`limit-reached` for a size above `ticketBytes`: the limits come before `no-receiver`, and nothing was sent after the frame")
	t.refusePut("put-no-receiver", "the sender's data stream: a put within the limits while the entry has no device that declared ticket-inbox (item GK, check 4)",
		"ticket-no-receiver", 64, unreadBox, wire.ReasonNoReceiver,
		"`no-receiver`: no device of the entry declared the role `ticket-inbox`; the server closes the stream and stores nothing")

	// --- the receiver, and the packets ---
	t.enrollReceiver("pc-control")

	fixture := ticketFixtureSpec()
	first := t.sealPacket("packet-first-attempt", fixture)
	packet := t.sealPacket("packet", fixture)
	expiredAt := time.Date(2026, 11, 16, 0, 0, 0, 0, time.UTC).UnixMilli()
	expired := t.sealPacket("packet-expired", syntheticTicket(ticketExpiredID, expiredAt, "A packet whose lifetime had ended before the receiver opened it."))
	waiting := t.sealPacket("packet-stored", syntheticTicket(ticketStoredID, instant.UnixMilli(), "A packet that waits for the receiver."))

	// --- a short stream ---
	half := len(first.Sealed) / 2
	sp := r.hello(tr, "put-short", "the sender's data stream: a put whose bytes stop before the declared size", t.phone.ID, t.phoneTok)
	sp.send(&wire.TicketPut{PacketID: first.ID, Size: int64(len(first.Sealed)), Box: first.Box})
	sp.expect(wire.TypeTicketReady)
	sp.stopRecording()
	sp.sendRaw(fmt.Sprintf("only %d of the %d declared bytes, then the sender closes its writing side", half, len(first.Sealed)), first.Sealed[:half])
	sp.halfClose()
	sp.startRecording()
	sp.expectRefused(wire.ReasonUnavailable)
	tr.note("a stream that ends short drops everything it carried and is answered `refused`; the server holds nothing of the packet")
	sp.expectClosed()
	if n, _ := r.env.Tickets.Held(); n != 0 {
		failf("a short stream left %d packets", n)
	}

	// --- a put, a retry that replaces it, two more packets; the hint after each ---
	t.put("put-first", "the sender's data stream: ticket-put, the sealed bytes raw, ticket-stored", first,
		"`ticket-stored` carries the packetId and the server's `storedAt`; it answers a put and nothing else")
	t.arrived(1, "`ticket-arrived` is queued to every online device that declared `ticket-inbox`, with the number of packets no receiver has acknowledged; it is a hint and is not answered")
	t.put("put-retry", "the sender's data stream: the retry of the same packetId, with another sealing of the same packet", packet,
		"a put for a packetId that is stored and not yet acknowledged replaces it: no `duplicate`, a new `storedAt` and the new bytes")
	t.arrived(1, "the retry replaced the first attempt: one packet waits, `count` 1 and not 2")
	if n, b := r.env.Tickets.Held(); n != 1 || b != int64(len(packet.Sealed)) {
		failf("the retry left %d packets of %d bytes", n, b)
	}
	t.put("put-expired-example", "the sender's data stream: a second packet", expired, "")
	t.arrived(2, "")
	t.put("put-stored-example", "the sender's data stream: a third packet", waiting, "")
	t.arrived(3, "")

	// --- the listing ---
	t.wantQueue("the listing", t.list(0, "`ticket-queue` lists the stored packets oldest first, each with `packetId`, `size`, `storedAt`, `sourceDeviceId` and `box`; `more` is always written"),
		false, packet, expired, waiting)
	t.wantQueue("the listing from 1", t.list(1, "`since` skips the oldest packets of the listing: from 1 the first packet is not listed"), false, expired, waiting)

	// --- a fetch of the fixture ---
	get := r.hello(tr, "get-packet", "the receiver's data stream: ticket-get", t.tablet.ID, t.tabletTok)
	get.send(&wire.TicketGet{PacketID: packet.ID})
	td := get.expect(wire.TypeTicketData).(*wire.TicketData)
	if td.PacketID != packet.ID || td.Size != int64(len(packet.Sealed)) || !sameJSON(td.Box, packet.Box) {
		failf("ticket-data: %s of %d bytes", td.PacketID, td.Size)
	}
	tr.note("`ticket-data` carries the packetId, the size and the box, then exactly `size` raw bytes follow")
	get.stopRecording()
	got := get.readRaw(fmt.Sprintf("exactly the %d sealed bytes follow the members; the server closes the stream after them", len(packet.Sealed)), len(packet.Sealed))
	if !bytes.Equal(got, packet.Sealed) {
		failf("the sealed bytes came back changed")
	}
	get.expectClosed()
	t.openAsReceiver(packet, td.Box, got)

	miss := r.hello(tr, "get-absent", "the receiver's data stream: ticket-get of a packet the server does not hold", t.tablet.ID, t.tabletTok)
	miss.send(&wire.TicketGet{PacketID: ticketAbsentID})
	miss.expectRefused(wire.ReasonNotFound)
	tr.note("`not-found` for a packet the server holds no bytes of (never stored, expired or acknowledged)")
	miss.expectClosed()

	// --- the acknowledgement, the stage received, the verdict, the stage answered ---
	t.ack(packet.ID, "`ticket-ack` is answered `ticket-ok` with the packetId and a time; the sealed bytes are deleted at once")
	t.wantStages("the stage after the acknowledgement", t.states([]string{packet.ID}, "the stage is `received`, with no box"),
		wantStage{ID: packet.ID, Stage: wire.TicketStageReceived})
	filedPayload := fmt.Sprintf(`{"packetId":%q,"tickets":["fms-a-0012"],"verdict":"filed","at":"2026-10-07T12:00:05Z"}`, packet.ID)
	filed, _ := t.seal("verdict", "ticket-result:"+packet.ID, t.tablet, []party{t.phone}, filedPayload)
	t.result(packet.ID, filed, "`ticket-result` carries the verdict box, sealed to the sender device alone; `ticket-ok` answers it and the stage becomes `answered`")

	// --- a packet refused as expired: ack first, then the verdict (item GQ), then a put of the same packetId is a duplicate ---
	t.ack(expired.ID, "the receiver opened the box, found the lifetime elapsed on its own clock and fetched no byte; it acknowledges the packet before it answers (item GQ)")
	t.wantStages("the expired packet after the acknowledgement", t.states([]string{expired.ID}, ""),
		wantStage{ID: expired.ID, Stage: wire.TicketStageReceived})
	expiredVerdict, _ := t.seal("verdict-expired", "ticket-result:"+expired.ID, t.tablet, []party{t.phone}, ticketExpiredVerdict)
	t.result(expired.ID, expiredVerdict, "the verdict of item GQ: `PacketExpired`, final for this packetId")
	t.refusePut("put-duplicate", "the sender's data stream: a put of a packet a receiver acknowledged (item GK, check 5)",
		expired.ID, int64(len(expired.Sealed)), expired.Box, wire.ReasonDuplicate,
		"`duplicate`: a receiver acknowledged the packet already; the limits and the receiver were fine, and `duplicate` is the last check")

	// --- the states, in the order of the request ---
	ids := []string{waiting.ID, packet.ID, ticketAbsentID, expired.ID, packet.ID}
	t.wantStages("the states", t.states(ids, "`records` follow the request: stored, answered with its box, (the absent id has no record), answered, (the repeated id is answered once at its first place)"),
		wantStage{ID: waiting.ID, Stage: wire.TicketStageStored},
		wantStage{ID: packet.ID, Stage: wire.TicketStageAnswered, Box: filed},
		wantStage{ID: expired.ID, Stage: wire.TicketStageAnswered, Box: expiredVerdict})
	t.wantQueue("the listing after the acknowledgements", t.list(0, "an acknowledged packet is not listed any more: only the packet that waits is"), false, waiting)

	// --- the projects ---
	t.pc.send(&wire.TicketProjectsGet{})
	t.pc.expectRefused(wire.ReasonNotFound)
	tr.note("`not-found` while the receiver has published no list: a sender then keeps a free-text project field")
	projectsPayload := `{"projects":[{"id":"fms-a","name":"Fast Media Sorter A"},{"id":"fms-b","name":"Fast Media Sorter B"}]}`
	projects, _ := t.seal("projects", "ticket-projects", t.tablet, []party{t.phone, t.tablet}, projectsPayload)
	t.rc.send(&wire.TicketProjectsPut{Box: projects})
	t.wantOK("ticket-projects-put", t.rc.expect(wire.TypeTicketOK).(*wire.TicketOK), "")
	tr.note("`ticket-ok` answers the put of the projects box with a time and no packetId")
	t.pc.send(&wire.TicketProjectsGet{})
	pj := t.pc.expect(wire.TypeTicketProjects).(*wire.TicketProjects)
	if !sameJSON(pj.Box, projects) {
		failf("ticket-projects: the box came back changed")
	}
	tr.note("the sender gets the newest box as the server kept it")

	// --- the sealing negatives (item GO): what the generator proved does not open ---
	mustOpen := func(what string, box json.RawMessage, to, from party, context, payload string) {
		got, _, err := openBox(box, to.ID, to.Dev.private(), from.Dev.KEM, context)
		if err != nil || string(got) != payload {
			failf("%s does not open under %s: %v", what, context, err)
		}
	}
	mustNotOpen := func(what string, box json.RawMessage, to, from party, context string) {
		if _, _, err := openBox(box, to.ID, to.Dev.private(), from.Dev.KEM, context); err == nil {
			failf("%s opened under %s", what, context)
		}
	}
	mustOpen("the verdict", filed, t.phone, t.tablet, "ticket-result:"+packet.ID, filedPayload)
	mustOpen("the expired verdict", expiredVerdict, t.phone, t.tablet, "ticket-result:"+expired.ID, ticketExpiredVerdict)
	mustOpen("the projects box", projects, t.phone, t.tablet, "ticket-projects", projectsPayload)
	mustOpen("the projects box for the receiver", projects, t.tablet, t.tablet, "ticket-projects", projectsPayload)
	otherPacket := "ticket-vector-s0045-b"
	mustNotOpen("the packet's box in another packet", packet.Box, t.tablet, t.phone, "ticket:"+otherPacket)
	mustNotOpen("the packet's box as a verdict", packet.Box, t.tablet, t.phone, "ticket-result:"+packet.ID)
	mustNotOpen("the verdict in another packet", filed, t.phone, t.tablet, "ticket-result:"+expired.ID)
	mustNotOpen("the projects box as a packet", projects, t.phone, t.tablet, "ticket:"+packet.ID)
	flip := 100
	changed := append([]byte(nil), packet.Sealed...)
	changed[flip] ^= 1
	if _, err := openSegments(packet.CK, ticketInfo, changed); err == nil {
		failf("a changed byte of the sealed packet opened")
	}
	negatives := []ticketNegative{
		{Name: "box-in-another-packet", Case: tr.Name + "/packet", Context: "ticket:" + otherPacket,
			Expect: "the box does not open: the context carries the packetId of another packet"},
		{Name: "box-as-a-verdict", Case: tr.Name + "/packet", Context: "ticket-result:" + packet.ID,
			Expect: "the box does not open: the context is the verdict's, not the packet's"},
		{Name: "verdict-in-another-packet", Case: tr.Name + "/verdict", Context: "ticket-result:" + expired.ID,
			Expect: "the box does not open: a verdict cannot be moved to the packetId of another packet"},
		{Name: "projects-box-as-a-packet", Case: tr.Name + "/projects", Context: "ticket:" + packet.ID,
			Expect: "the box does not open: the context is the projects list's, not a packet's"},
		{Name: "one-changed-byte", Case: tr.Name + "/packet", FlipSealedByte: &flip,
			Expect: "the segment does not open (bad tag); the receiver discards the packet, places nothing and answers a ticket-result carrying a refusal name of item FC"},
	}
	return tr, t.cases, negatives
}

// scenarioTicketsPaging is a ticket-queue that cannot hold every stored packet: the records come oldest first and
// `more` is true until the cursor has passed the last one.
func scenarioTicketsPaging() *transcript {
	t := newTicketRun("tickets-paging", nil, 0)
	defer mustClose(t.r)
	tr := t.tr
	tr.Description = "A `ticket-queue` is one frame of at most 262144 bytes (item T): the server lists the longest run of records from the cursor that " +
		"still fits and sets `more`. Three packets with boxes of 88000 bytes are stored; the first listing holds two of them, the second, from `since` 2, the third."
	t.enrollSender("phone-control")
	t.enrollReceiver("pc-control")

	var all []*ticketPacket
	for i, id := range []string{"page-1", "page-2", "page-3"} {
		p := rawPacket(id, padBox(88000, id), 16, byte('a'+i))
		all = append(all, p)
		t.put("put-"+id, "the sender's data stream: a packet with a padding box of 88000 bytes", p, "")
		t.arrived(i+1, "")
	}
	t.wantQueue("the first page", t.list(0, "two records fit the frame and the third does not: `more` is true"), true, all[0], all[1])
	t.wantQueue("the second page", t.list(2, "`since` 2 skips the two listed packets: the last record, and `more` false"), false, all[2])
	return tr
}

// scenarioTicketsLimits is the limits of item GI and the server-wide capacity, in the order of item GK: a put above
// `ticketBytes`, above `ticketsPerAccount` and above the server's own bound, and a put that fits again once a packet is
// acknowledged.
func scenarioTicketsLimits() *transcript {
	t := newTicketRun("tickets-limits", func(p *rendezvousParams) {
		p.TicketBytes, p.TicketsPerAccount, p.TicketBytesPerAccount = 2048, 3, 4096
	}, 2500)
	defer mustClose(t.r)
	tr := t.tr
	tr.Description = "The limits of item GI on a server configured with `ticketBytes` 2048, `ticketsPerAccount` 3, `ticketBytesPerAccount` 4096 and a " +
		"server-wide bound of 2500 bytes: a put above `ticketBytes` or when the account holds 3 packets is `limit-reached`, a put that would take the " +
		"stored bytes of every account above 2500 is `capacity`, the limits are checked first, and only packets no receiver acknowledged count."
	t.enrollSender("phone-control")
	t.enrollReceiver("pc-control")
	phoneBox := unreadBox

	t.refusePut("put-over-size", "the sender's data stream: a put of 2049 bytes, above ticketBytes", "limit-big", 2049, phoneBox, wire.ReasonLimitReached,
		"`limit-reached`: 2049 is above `ticketBytes` 2048; nothing was sent after the frame")
	t.put("put-a", "the sender's data stream: a packet of 1000 bytes", rawPacket("limit-a", phoneBox, 1000, 'a'), "")
	t.arrived(1, "")
	t.put("put-b", "the sender's data stream: a packet of 1000 bytes", rawPacket("limit-b", phoneBox, 1000, 'b'), "")
	t.arrived(2, "")
	t.refusePut("put-over-capacity", "the sender's data stream: a put of 600 bytes while the server holds 2000 of its 2500", "limit-c", 600, phoneBox, wire.ReasonCapacity,
		"`capacity`: the account is within its limits (2 of 3 packets, 2600 of 4096 bytes), but the bytes of every account together would pass 2500")
	t.put("put-c", "the sender's data stream: the same packetId with 500 bytes, which the server can hold", rawPacket("limit-c", phoneBox, 500, 'c'), "the refused packet left nothing behind: the same packetId is accepted when it fits")
	t.arrived(3, "")
	t.refusePut("put-over-count", "the sender's data stream: a fourth packet while the account holds 3", "limit-d", 1, phoneBox, wire.ReasonLimitReached,
		"`limit-reached`: the account holds 3 unacknowledged packets; the server's bound (2501 of 2500) would also refuse, and the account's limit is checked first")
	t.ack("limit-a", "the receiver acknowledges a packet: its bytes are deleted and it no longer counts against any limit")
	t.put("put-d", "the sender's data stream: the same put as before", rawPacket("limit-d", phoneBox, 1, 'd'), "")
	t.arrived(3, "`count` is 3: limit-b, limit-c and limit-d are unacknowledged, limit-a is not")
	if n, b := t.r.env.Tickets.Held(); n != 3 || b != 1501 {
		failf("the store holds %d packets of %d bytes, want 3 of 1501", n, b)
	}
	return tr
}

// scenarioTicketsStatesCapacity is item GS: a verdict whose delivering frame cannot carry it is refused `capacity` and
// stored nowhere, and a ticket-states answer above the frame limit is refused `capacity` and asked again with fewer ids.
func scenarioTicketsStatesCapacity() *transcript {
	t := newTicketRun("tickets-capacity", nil, 0)
	defer mustClose(t.r)
	tr := t.tr
	tr.Description = "Item GS on a server with the default limits: a `ticket-result` whose box would make the `ticket-states` frame that delivers it " +
		"alone larger than 262144 bytes is refused `capacity` and stored nowhere; two answered packets whose verdicts fit one frame each but not together make " +
		"`ticket-state` refused `capacity`, and the sender asks again with one id."
	t.enrollSender("phone-control")
	t.enrollReceiver("pc-control")

	a, b := "cap-a", "cap-b"
	for i, id := range []string{a, b} {
		t.put("put-"+id, "the sender's data stream: a small packet", rawPacket(id, unreadBox, 16, byte('a'+i)), "")
		t.arrived(i+1, "")
	}
	t.ack(a, "")
	t.ack(b, "")

	// A ticket-result whose body is 8 bytes under the frame limit: the frame is accepted; the ticket-states frame that carries the same record is
	// 33 bytes longer than the ticket-result and is not.
	base := ticketFrameLen(&wire.TicketResult{PacketID: a, Box: padBox(9, "")})
	big := padBox(9+wire.MaxFrameAuth-8-base, "")
	if n := ticketFrameLen(&wire.TicketResult{PacketID: a, Box: big}); n != wire.MaxFrameAuth-8 {
		failf("the oversized verdict frame is %d bytes, want %d", n, wire.MaxFrameAuth-8)
	}
	if wire.TicketVerdictFits(a, big) {
		failf("the oversized verdict fits its delivering frame")
	}
	t.rc.send(&wire.TicketResult{PacketID: a, Box: big})
	t.rc.expectRefused(wire.ReasonCapacity)
	tr.note("`capacity`: the `ticket-result` frame was accepted (8 bytes under the limit), but a `ticket-states` frame carrying the verdict alone would not fit, so the server stores nothing - it never accepts what it could not deliver")
	t.wantStages("the stage after the refused verdict", t.states([]string{a}, "the stage is still `received`: nothing was stored"),
		wantStage{ID: a, Stage: wire.TicketStageReceived})

	va, vb := padBox(131200, "va"), padBox(131200, "vb")
	t.result(a, va, "a verdict of 131200 bytes fits a frame alone")
	t.result(b, vb, "")
	t.pc.send(&wire.TicketState{PacketIDs: []string{a, b}})
	t.pc.expectRefused(wire.ReasonCapacity)
	tr.note("the two verdicts together are above 262144 bytes: the answer is not sent, the sender's resolves it by asking again with fewer ids and shows no row for it (item GS)")
	t.wantStages("the first half", t.states([]string{a}, "one id: the verdict is answerable alone"),
		wantStage{ID: a, Stage: wire.TicketStageAnswered, Box: va})
	t.wantStages("the second half", t.states([]string{b}, ""), wantStage{ID: b, Stage: wire.TicketStageAnswered, Box: vb})
	return tr
}

// scenarioTicketsExpiry is the retention of item GK: a packet and a stage record are held until 604800 seconds after
// `storedAt` and are gone at that second.
func scenarioTicketsExpiry() *transcript {
	t := newTicketRun("tickets-expiry", nil, 0)
	defer mustClose(t.r)
	r, tr := t.r, t.tr
	tr.Description = "The server's retention (item GK): an unacknowledged packet and the stage record and verdict of an answered one are deleted 604800 " +
		"seconds after `storedAt`. The injected clock moves to one second before and to the second of expiry, and the store is swept by hand."
	t.enrollSender("phone-control")
	t.enrollReceiver("pc-control")

	waiting := rawPacket("expiry-stored", unreadBox, 16, 's')
	answered := rawPacket("expiry-answered", unreadBox, 16, 'a')
	t.put("put-unanswered", "the sender's data stream: a packet that nobody fetches", waiting, "")
	t.arrived(1, "")
	t.put("put-answered", "the sender's data stream: a packet that is acknowledged and answered", answered, "")
	t.arrived(2, "")
	t.ack(answered.ID, "")
	t.result(answered.ID, unreadBox, "")

	// The data streams that are used after the clock has moved say hello before it does.
	get := r.hello(tr, "get-late", "the receiver's data stream, opened before the expiry: ticket-get after it", t.tablet.ID, t.tabletTok)
	late := r.hello(tr, "put-late", "the sender's data stream, opened before the expiry: a put of the answered packetId after it", t.phone.ID, t.phoneTok)

	retention := ticketRetentionSeconds * time.Second
	r.clock.Add(retention - time.Second)
	if n, err := r.env.Tickets.Sweep(); err != nil || n != 0 {
		failf("a sweep one second before the retention removed %d packets: %v", n, err)
	}
	tr.add(step{Note: "the clock is now 604799 seconds after `storedAt` and the store was swept: nothing expired"})
	t.wantStages("the states one second before the retention",
		t.states([]string{waiting.ID, answered.ID}, "both are still held: the stored packet and the answered one with its verdict"),
		wantStage{ID: waiting.ID, Stage: wire.TicketStageStored}, wantStage{ID: answered.ID, Stage: wire.TicketStageAnswered, Box: unreadBox})

	r.clock.Add(time.Second)
	if n, err := r.env.Tickets.Sweep(); err != nil || n != 2 {
		failf("a sweep at the retention removed %d packets: %v", n, err)
	}
	tr.add(step{Note: "the clock is now 604800 seconds after `storedAt` and the store was swept: two packets expired, the stage record and the verdict with them"})
	t.wantStages("the states at the retention", t.states([]string{waiting.ID, answered.ID}, "`records` is `[]`: the server holds neither id any more"))
	t.wantQueue("the listing at the retention", t.list(0, "nothing is listed"), false)
	get.send(&wire.TicketGet{PacketID: waiting.ID})
	get.expectRefused(wire.ReasonNotFound)
	tr.note("`not-found`: the sealed bytes are gone with the packet")
	get.expectClosed()
	t.putOn(late, answered, "the record of the answered packet is gone, so its packetId is not a `duplicate` any more: the put is stored")
	t.arrived(1, "")
	return tr
}
