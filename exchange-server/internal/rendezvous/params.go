package rendezvous

import (
	"time"

	"fms/exchange-server/internal/accounts"
)

// Params are the protocol's numbers: working defaults until rung 2 freezes them (DEVICE-EXCHANGE
// 1.4 and item L).
type Params struct {
	KeepaliveDefault  int // seconds, used when a device proposes none
	KeepaliveMin      int
	KeepaliveMax      int
	WindowMultiplier  int           // missed intervals that take a device offline
	TunnelCap         int           // simultaneous tunnels per resource (item L)
	PendingWindow     time.Duration // a tunnel waits this long for its attach (item L)
	UnavailableDelay  time.Duration // fixed minimum before an `unavailable` answer, from the connect (item L)
	IdleTimeout       time.Duration // a bridge with no byte either way is closed (item L)
	PeekTimeout       time.Duration // for the first byte, outside TLS and inside it
	HandshakeTimeout  time.Duration
	FirstFrameTimeout time.Duration // for the first envelope (closes if silent), and after `welcome`/`enrolled` before a silent authenticated stream becomes the control stream
	MaxConns          int
	SweepInterval     time.Duration
	// Directory caps (ticket 163, working numbers until rung 2).
	DevicesPerAccount    int
	ResourcesPerAccount  int
	BroadcastsPerAccount int
	BroadcastsPerDevice  int
	CodesPerAccount      int           // outstanding pairing codes (ticket 162 rule 6)
	CodeLifetime         time.Duration // a pairing code lives this long
	TombstoneLifetime    time.Duration // a revoked token's hash is kept this long (item I)
	MaxAccounts          int           // maximum registered accounts (ticket 224 rule 4)
	CastTimeout          time.Duration // a receiver has this long to answer a cast-offer (item R)
	CastPerAccount       int           // pending cast offers per account (ticket 166 rule 6)
	// ClipboardBytes is the clipboard limit a new account starts with (item AS of 19, item BZ of 22).
	ClipboardBytes int64
	// ClipboardIdle is how long a clipboard upload may deliver no byte before it is closed and
	// dropped (22 item BW: 60 seconds).
	ClipboardIdle time.Duration
	// ClipboardProbe is how long the server looks for bytes beyond a put's declared size after the
	// last one arrived (22 item BW: a stream that carries more is dropped). A sender that closes
	// its side is seen at once; one that keeps it open costs this window.
	ClipboardProbe time.Duration
	// NotesPerAccount is the count of note records (tombstones included) a new account may hold (DEVICE-EXCHANGE
	// 1.13 item FL, ticket L0321); the policy carries it as Defaults.Notes. 0 is accounts.DefaultNotesPerAccount.
	NotesPerAccount int
	NotesMaxBytes   int64
	// MarksMaxBytes is limits.marksBytesPerAccount (STREAM-MARKS-SYNC rule 36); 0 switches the store off.
	MarksMaxBytes int64
	// The ticket channel's limits (DEVICE-EXCHANGE 1.21 item GI): the policy carries them as Defaults.TicketBytes,
	// .TicketsPerAccount and .TicketBytesPerAccount. A 0 is a value that refuses every put.
	TicketBytes           int64
	TicketsPerAccount     int
	TicketBytesPerAccount int64
	// The whole time a ticket put may take (ticket FMSWIN-0389, audit finding S3). ClipboardIdle is re-armed by every
	// byte, so a sender that trickles would hold its reservation, and the server-wide capacity, for ever. A put of size
	// sealed bytes may take TicketPutBase plus size over TicketPutRate (a floor of the transfer rate, bytes per second),
	// from `ticket-ready` to the last byte, and never more than TicketPutMax; a put that takes longer is dropped like a
	// short stream. A TicketPutMax of 0 or less sets no total deadline (the idle window alone applies).
	TicketPutBase time.Duration
	TicketPutRate int64
	TicketPutMax  time.Duration
	// Targeted sealed file transfers (DEVICE-EXCHANGE 1.36 item HT, FMSWIN-0801).
	FileBytes           int64
	FilesPerAccount     int
	FileBytesPerAccount int64
	FilePutBase         time.Duration
	FilePutRate         int64
	FilePutMax          time.Duration
	// Personal access circle box queue (DEVICE-EXCHANGE 1.43 item IV).
	CircleBoxesPerAccount int
	CircleBytesPerAccount int64
}

// DefaultParams returns the working defaults.
func DefaultParams() Params {
	return Params{
		KeepaliveDefault: 30, KeepaliveMin: 10, KeepaliveMax: 120, WindowMultiplier: 3,
		TunnelCap:         16,
		PendingWindow:     10 * time.Second,
		UnavailableDelay:  250 * time.Millisecond,
		IdleTimeout:       10 * time.Minute,
		PeekTimeout:       5 * time.Second,
		HandshakeTimeout:  15 * time.Second,
		FirstFrameTimeout: 10 * time.Second,
		MaxConns:          1000,
		SweepInterval:     time.Second,

		DevicesPerAccount:    64,
		ResourcesPerAccount:  256,
		BroadcastsPerAccount: 16,
		BroadcastsPerDevice:  4,
		CodesPerAccount:      5,
		CodeLifetime:         10 * time.Minute,
		TombstoneLifetime:    30 * 24 * time.Hour,
		MaxAccounts:          10,
		CastTimeout:          60 * time.Second,
		CastPerAccount:       16,
		ClipboardBytes:       accounts.DefaultClipboardBytes,
		ClipboardIdle:        60 * time.Second,
		ClipboardProbe:       500 * time.Millisecond,
		NotesPerAccount:      accounts.DefaultNotesPerAccount,
		NotesMaxBytes:        accounts.DefaultNotesBytes,
		MarksMaxBytes:        accounts.DefaultMarksBytes,

		TicketBytes:           accounts.DefaultTicketBytes,
		TicketsPerAccount:     accounts.DefaultTicketsPerAccount,
		TicketBytesPerAccount: accounts.DefaultTicketBytesPerAccount,
		// 30 s and a floor of 64 KiB/s: a packet of the default 210 MiB gets 56 minutes and 30 seconds, under the cap.
		TicketPutBase: 30 * time.Second,
		TicketPutRate: 64 << 10,
		TicketPutMax:  time.Hour,

		FileBytes:           accounts.DefaultFileBytes,
		FilesPerAccount:     accounts.DefaultFilesPerAccount,
		FileBytesPerAccount: accounts.DefaultFileBytesPerAccount,
		// 30 s + 64 KiB/s floor, capped at 3 hours so the 512 MiB default finishes comfortably.
		FilePutBase: 30 * time.Second,
		FilePutRate: 64 << 10,
		FilePutMax:  3 * time.Hour,

		CircleBoxesPerAccount: accounts.DefaultCircleBoxesPerAccount,
		CircleBytesPerAccount: accounts.DefaultCircleBytesPerAccount,
	}
}

// filePutWindow bounds total transfer duration from `file-ready` to the last byte.
func (p Params) filePutWindow(size int64) time.Duration {
	if p.FilePutMax <= 0 {
		return 0
	}
	d := p.FilePutBase
	if p.FilePutRate > 0 && size > 0 {
		secs := size / p.FilePutRate
		if secs > int64(p.FilePutMax/time.Second) {
			return p.FilePutMax
		}
		d += time.Duration(secs) * time.Second
	}
	if d > p.FilePutMax {
		d = p.FilePutMax
	}
	return d
}

// ticketPutWindow is the whole time a ticket put of size sealed bytes may take, from `ticket-ready` to its last byte:
// TicketPutBase plus size over TicketPutRate (whole seconds), at most TicketPutMax. It is 0, no total deadline, when
// TicketPutMax is 0 or less.
func (p Params) ticketPutWindow(size int64) time.Duration {
	if p.TicketPutMax <= 0 {
		return 0
	}
	d := p.TicketPutBase
	if p.TicketPutRate > 0 && size > 0 {
		secs := size / p.TicketPutRate
		if secs > int64(p.TicketPutMax/time.Second) {
			return p.TicketPutMax // the size alone passes the cap, and the multiplication below cannot overflow
		}
		d += time.Duration(secs) * time.Second
	}
	if d > p.TicketPutMax {
		d = p.TicketPutMax
	}
	return d
}

// clampKeepalive turns a device's proposal into the interval the server accepts: absent or zero
// means the default, then the bounds apply (7.3).
func (p Params) clampKeepalive(seconds int) time.Duration {
	if seconds <= 0 {
		seconds = p.KeepaliveDefault
	}
	if seconds < p.KeepaliveMin {
		seconds = p.KeepaliveMin
	}
	if seconds > p.KeepaliveMax {
		seconds = p.KeepaliveMax
	}
	return time.Duration(seconds) * time.Second
}

// Policy is what the deployment's numbers say to the accounts store: the cap on accounts and the limits a
// new account starts with (19 item AS). The store's own per-account overrides sit on top of it.
func (p Params) Policy() accounts.Policy {
	return accounts.Policy{MaxAccounts: p.MaxAccounts, Defaults: accounts.Limits{
		Devices: p.DevicesPerAccount, Resources: p.ResourcesPerAccount, Broadcasts: p.BroadcastsPerAccount,
		BroadcastsPerDevice: p.BroadcastsPerDevice, ClipboardBytes: p.ClipboardBytes, Notes: p.NotesPerAccount, NotesBytes: p.NotesMaxBytes, MarksBytes: p.MarksMaxBytes,
		TicketBytes: p.TicketBytes, TicketsPerAccount: p.TicketsPerAccount, TicketBytesPerAccount: p.TicketBytesPerAccount,
		FileBytes: p.FileBytes, FilesPerAccount: p.FilesPerAccount, FileBytesPerAccount: p.FileBytesPerAccount,
		CircleBoxesPerAccount: p.CircleBoxesPerAccount, CircleBytesPerAccount: p.CircleBytesPerAccount,
	}}
}
