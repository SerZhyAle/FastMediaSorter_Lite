# Media Exchange Server - exchange-server

<img src="../assets/exchange-mark/png/full-128.png" width="128" height="128" alt="">

The exchange server of the Fast Media Sorter package: accounts, enrolled devices, the directory of
resources and broadcasts, tunnels and the third-party port (contract `DEVICE-EXCHANGE` 1.1, read 2026-10-16, with
`ANYWHERE-ACCESS` 5.5 for the port; specifications 160-164). Developer notes only - the user-facing guide
arrives with ticket 145/179. The reader-facing description is the portal page [Exchange server](https://serzhyale.github.io/FastMediaSorter_mob_v2/docs/media-exchange-portal/exchange-server.html) of the shared "Media exchange between your devices" portal (not published until the Android site publishes it; it describes the contract, not a shipped product). **Nothing here ships in any release package yet** (`INCLUDE_EXCHANGE` is `'false'` in `release.yml`): the contract left `[PROPOSED]` at 1.0 and no joint rung has run (205), and the installers, the Share Manager entry and the firewall opt-in are tickets
141-144.

The wire is `schemaVersion` 2. The superseded `ANYWHERE-ACCESS` 0.10 wire (`schemaVersion` 1: one server
password, `register`/`registered`) is **not** kept alive anywhere: the number 1 appears in the code in exactly
one place, the refusal that recognises it (`wire/codec.go`, held by a source scan). Built since: the
fan-out relay (165), cast routing (166), the disk, log and limit guards of ticket 167, and the vector
generator and the probe (178, T-1 and T-2) - see the implementation records of those tickets.

One Go program, `fms-exchange-server.exe`, windows/amd64 first. It is pure Go with no cgo and a
`GOOS=linux` build that must keep working (a future Linux microservice replaces `internal/deploy`,
never the protocol core).

## Layout

| Path | What it is |
| --- | --- |
| `cmd/fms-exchange-server` | the program: `serve` (console, or `--service` under the SCM), `stop`, `account add/passwd/remove/list`, `device list/revoke`, `set-listen`, `set-endpoint`, `connection-string`, `inspect`, `--version` |
| `cmd/exchange-fakeproducer` | **manual-proof tool, its own module** (enrolls into an account, publishes a share and serves a real SFTP subsystem through the bridge); see `testdata/manual-winscp.md`. Kept for the one thing the probe cannot do - serve a real SFTP subsystem for WinSCP or FileZilla (that needs `pkg/sftp`, which stays out of this module) |
| `cmd/exchange-vectors` | the conformance vector generator (ticket 205 T-1): runs the real server against a scripted client with an injected clock, seeded ids and tokens, and writes `testdata/vectors/frames-v2.json`, `records-v1.json` and `PROVENANCE.txt`. `go run ./cmd/exchange-vectors -out testdata/vectors` writes, `-check` regenerates and compares (one verdict line); `-settings-sealed` prints the separate 1.28 sealed settings-standard rung 2 transcript; `-notes` prints the separate transcripts of the notes sync (`DEVICE-EXCHANGE` 1.13, clear and sealed samples) and the four 1.17 limit vectors of item GB (ticket L0322) to standard output and writes nothing else, never part of `frames-v2.json`. Developer tool, never installed |
| `cmd/exchange-fault-fixture` | the disposable fault-injection server and peer tool (ticket FMSWIN-0691): runs an isolated server on a throw-away data directory with opt-in `FaultHooks`, an enrolled `e2e-v1` peer device, built-in HTTP ADTS AAC / RTSP responders, and a loopback HTTP JSON control API for Android conformance checks. Developer tool, never installed |
| `cmd/exchange-probe` | the self-test client (ticket 205 T-2): `exchange-probe --server host:port --fingerprint SHA256:.. --login x --password-stdin` runs enroll, hello, publish, list, pairing, subscribe, tunnels by resourceId and shareId, relay upload and listen, cast and revoke, leaves the account as it found it and prints one verdict line. Developer and joint-test tool, never installed |
| `internal/wire` | the typed envelopes of `schemaVersion` 2, the codec, the 4-byte length framing (`MaxFrame` 16384 before `welcome`, `MaxFrameAuth` 262144 after), the verbatim records, the nine reasons, the HTTP-opening reader - the only place that builds or parses a wire byte |
| `internal/accounts` | accounts, enrolled devices, token hashes, tombstones (`accounts.json`, `devices.json`) and the in-memory pairing codes |
| `internal/settings` | the application settings standards of `DEVICE-EXCHANGE` 1.12 (items EN to ER, ticket L0296) and 1.28 (section 52, items GY to HC, ticket FMSWIN-0519): one JSON document per account and `appId`, `settings.json`, written at the first accepted save; DEVICE-EXCHANGE 1.31 registers `streamsplayer_a` for `streamsplayer-android`; `formatVersion` 2 sealed standards are opaque to the operator (`fms_web` requires `formatVersion` 2), and all stored standards are erased on account deletion (item AU) and downgrade to guest (item AO) |
| `internal/notes` | the notes of every `member` account, `DEVICE-EXCHANGE` 1.13 (items FG to FM, ticket L0321): one sealed record per note (the server never opens a box), one revision counter per account, `notes.json`, written at the first accepted put, readable by the operator, tombstones purged by the sweep, erased with the account |
| `internal/marks` | the stream marks of every `member` account, `STREAM-MARKS-SYNC` section 8 (ticket FMSWIN-1218): the last sealed record of each device and part, one revision counter per account, `marks.json`, written at the first accepted put, erased with the device or the account. `limits.marksBytesPerAccount` (67108864; 0 stores nothing). The feature `stream-marks` is listed by `serveFeatures` (`DEVICE-EXCHANGE` 1.42) |
| `internal/directory` | the per-account directory: presence, `list`/`changed` with a revision per transaction, resources (on disk without `access`, `shareId`, `publicPort`) and broadcasts (memory only), `directory.json` |
| `internal/tunnel` | the table of pending and bridged tunnels, the per-resource and per-broadcast caps, abort by resource, broadcast or device |
| `internal/admin` | the operator's operations (shared by the running server and the offline commands) and the local admin channel protocol |
| `internal/rendezvous` | the connection layer and the stream state machine (`conn.go`, `stream.go`: three openings on one port, TLS-only envelopes, the role of a stream) and the real `Backend` (`engine*.go`: enroll/hello, control stream, tunnels, the third-party port) |
| `internal/tickets` | the sealed ticket packets of every `member` account, `DEVICE-EXCHANGE` 1.20 items GI to GO and 1.21 items GQ to GS (ticket FMSWIN-0389): the sealed bytes, the box and the stage record of each packet on disk, one projects box per account, the limits, the retention sweep, the erase, the operator metadata; the server never opens a box. Imports no other server package |
| `internal/relay` | the splice (opaque bytes both ways, half-close, idle timeout) and the fan-out ring of ticket 165: one ring per broadcast, a cursor per listener, a 2 s / 8 MiB window, a listener that falls behind skips to a joinable chunk and never stalls the upload |
| `internal/cast` | the table of pending cast offers (ticket 166): memory only, three ids and a deadline, 16 per account, a 60 s answer window |
| `internal/statement` | the operator statement of `DEVICE-EXCHANGE` 7.9 (what the operator of a server can see), as keyed points the administration surface translates |
| `internal/ports` | the TCP port pool of published resources (third-party SFTP clients) |
| `internal/limits` | token buckets per address and class, the Argon2id verification bound, the pre-auth stream pool |
| `internal/logx` | the only logger: sessions are named by 8 hex characters of SHA-256, never by id |
| `internal/password` | the password policy and the Argon2id record (account passwords) |
| `internal/tlsid` | the self-signed identity, pinned by producers, never regenerated |
| `internal/config` | `exchange.json` (no secret in it; `publicEndpoint`, limits, admin SIDs) and the data directory |
| `internal/deploy` | the ONLY OS-specific layer (key-directory ACL, the stop event, the SCM wrapper and the service probe of ticket 144, the data-directory lock, the admin pipe or socket) |
| `internal/testkit` | wire client, scripted devices that enroll and say hello, a producer that serves a real SSH server through the bridge, a started server - used by the tests |

## Build and test

```powershell
.\exchange-server\build.ps1 [-Version 26.10.6.1630] [-OutDir <dir>] [-Linux]   # exe + .sha256, exit 0 / 1 / 2 (2 = no 64-bit Go)
.\scripts\Run-AllTests.ps1 -SkipGo                                               # includes the exchange-go row
.\exchange-server\package-unix.ps1 [-Version ..] [-OutDir <dir>] [-Target linux/amd64,..]   # Linux/macOS .tar.gz + .sha256, exit 0 / 1 / 2
```

Deploy guide (text, unpublished): [DEPLOY_LINUX_MACOS.md](DEPLOY_LINUX_MACOS.md). `package-unix.ps1` (ticket FMSWIN-0903) packs the program for linux and darwin, amd64 and arm64, with
the files of `package/unix/`: `install.sh` (Linux: a systemd service under the system user `fms-exchange`,
data in `/var/lib/fms-exchange` through `FMS_EXCHANGE_DATA_DIR`, the helper `fms-exchange`; macOS: a
LaunchAgent of the signed-in user, data in `~/.config/fms-exchange`), `uninstall.sh` and the user's
`README.txt`. Those files are LF only (`.gitattributes`); the packager refuses a CR byte. No release
step calls it: it is behind the same shipping gate as the rest of the module.

`build.ps1` resolves a **64-bit** Go (the `go` first on PATH can be 32-bit), pins `GOARCH=amd64`,
stamps the exe with the version twice (`-X main.version` and a PE version resource from goversioninfo
v1.4.1, so `scripts\Test-ArtifactVersion.ps1` can judge it), checks the PE machine type and writes the
`.sha256` sidecar. The same stamp builds the same bytes.

Module tests alone:

```powershell
cd exchange-server
$env:GOARCH='amd64'; $env:CGO_ENABLED='0'
go test -count=1 ./...
```

### The race detector

It needs cgo and a C compiler. On Windows install MinGW-w64 (`winget install
BrechtSanders.WinLibs.POSIX.UCRT`); `scripts\Run-AllTests.ps1` finds it (on `PATH` or in the WinGet package
folder) and adds a `-race` step to the `exchange-go` row, and says `race not run (no C compiler)` on a
machine without one - it is never silently absent. By hand:

```powershell
cd exchange-server
$env:GOARCH='amd64'; $env:CGO_ENABLED='1'     # gcc on PATH
go test -race -count=1 ./...
```

### Linux (hand step)

The same suite also runs on Linux, which proves the portability boundary. WSL does:

```sh
export PATH=/tmp/fms-go/go/bin:$PATH            # a Linux Go (go1.26.8) unpacked there
CGO_ENABLED=1 go test -race -count=1 ./...      # copy the module out of the Windows drive first
GOOS=linux go vet ./...
```

The race run found one real race while this was written (a log call read a registration's lease
outside the lock); it is fixed, and the suite passes under `-race` on Linux.

## Running it: console, `stop`, service

```text
fms-exchange-server serve [--config <file>]            console server; Ctrl+C or `stop` ends it cleanly
fms-exchange-server stop  [--config <file>]            asks that console server to stop; does not wait for it
fms-exchange-server serve --service [--config <file>]  only under the Windows service control manager
fms-exchange-server account add <login> [--generate]    an account; the password is read from stdin or made by --generate and printed ONCE
fms-exchange-server account passwd|remove|list ...      change, delete or list accounts (passwd --sign-out revokes every device)
fms-exchange-server account limits <login> [..]         shows or changes one account's limits; shows the memory its full clipboard can take
fms-exchange-server device list <login> | revoke <login> <deviceId>
fms-exchange-server admin status [--json]               remote administration status and settings
fms-exchange-server admin on [--generate] [--allowed <list>] [--lifetime <minutes>]
fms-exchange-server admin off
fms-exchange-server admin passwd [--generate]           sets or generates the administrator password
fms-exchange-server admin set [--allowed <list>] [--lifetime <minutes>] [--web-dir <dir|->] [--origins <list|->] [--origin <o>].. [--remove-origin <o>].. [--ws-max-message <bytes>]
```

**Accounts.** `serve` refuses to start with no account (exit 3, it says how to add one). The `account` and
`device` commands take the data directory's lock when no server holds it and edit the stores directly; when a
server holds it they use the local admin channel instead (a named pipe `\\.\pipe\fms-exchange-admin-<8 hex>` on
Windows - the first 4 bytes of SHA-256 over the lower-cased absolute data directory, pinned by
`TestAdminPipeNameVector` - and a mode-0600 socket `admin.sock` elsewhere; one JSON request per connection,
no secret ever returned; extra Windows SIDs from `admin.manageSids` in `exchange.json`). `exchange.json` holds
no secret: accounts live in `accounts.json` (Argon2id records), devices and revoked-token tombstones in
`devices.json` (SHA-256 of a token only), resource records and revisions in `directory.json` - never `access`,
`shareId`, a broadcast or a pairing code. The settings standards that devices save (`settings` in `features`) live in `settings.json` as plain JSON the operator can read; the server checks only their shape and size (65536 bytes), never their content, and removing an account removes its standards. The notes of an account (`notes` in `features`) live in `notes.json` beside it, see **Notes** below. `set-endpoint <host:port|->` stores `publicEndpoint`, announced in
`welcome` (empty: the server serves and hides `tunnel` and `relay`). A leftover `passwordHash` member of the
superseded design is ignored, logged once as `obsolete` and removed by the next config save.

**Notes** (`DEVICE-EXCHANGE` 1.13 items FG to FM and 1.17 items FW to GB, tickets L0321 and L0322; the clients are CyrFlip S0105 and Android S4572, not part of this repository). The server keeps the notes of every `member` account and syncs them between the account's devices: one sealed record per note, one revision counter per account (the highest revision ever assigned, so a revision never comes back after a purge), the frames `notes_list` / `notes_changes` / `notes_put` / `notes_stored` / `notes_changed` and the refusal `note-conflict` (a put whose `baseRevision` is not the stored revision; the stored record travels as `current`, and a put whose `noteId` no record holds - purged, or never stored - is refused with no `current`, which the client applies as the tombstone case of item FJ). The server never opens a box: it keeps it as compact JSON and hands it back as it is. `notes` is listed in `features` only together with `sealed`; the role `notes` only chooses which devices receive `notes_changed` (the frames are answered for any authenticated `member` device, a guest is refused `not-permitted`); a malformed member still closes the stream with no answer, but a well formed put whose record would not fit one delivered frame (262144 bytes, measured on the `notes_changes` that carries it alone and the `refused` that carries it as `current`, counters at their widest) is refused `capacity` and stores nothing, the stream staying open. The checks run in the contract's order: the guest, the frame members, the conflict, the count, the bytes, the delivery bound. A continuation of a `full` answer carries `full: true` and the last revision; the server keeps no cursor between requests (item FW).

* **`notes.json`** sits in the data directory beside `settings.json`, is written by temp file and rename at the first accepted put (a server that never saw a put has no such file) and is plain JSON the operator can read. Per account it holds the counter, the `notesHorizon` and the records; per record `noteId`, `revision`, `storedAt` (RFC 3339, UTC), `sourceDeviceId`, `deleted` and the box as one opaque JSON object, so its size is what the file shows. A write that fails is answered `unavailable` and leaves memory and file as they were.
* **What the operator sees in the log is counts and revisions only:** `notes-open` (records and accounts at start), `notes-stored` (`put` or `delete`, the revision, how many records the account holds), `notes-changed-pushed` (queued and skipped devices), `notes-tombstones-purged` (a count). A box, a note text or a note id never reaches a log.
* **The count and byte limits** (items FL, FY and FZ) bound what an account may hold: `limits.notesPerAccount` is the records, tombstones included, default 5000, and `limits.notesMaxBytes` is the UTF-8 bytes of the stored boxes, default 268435456 (256 MiB); a negative number is invalid and the config is refused. Both are on the administration wire as well: the own limits object carries `notesPerAccount` and `notesMaxBytes`, the effective limits object `notes` and `notesBytes` (`policy status` / `policy set` / `account limits`, a value that is not a whole number or is negative is answered `bad-limit`), `0` is a value and not "back to the default". A put is refused `limit-reached` only when it would create a record above the count or raise the account's bytes above the byte limit; edits that do not raise and deletes are never refused, and lowering a limit never trims what an account holds, it refuses only the next put that would cross it.
* **The tombstone purge** is part of the server's sweep: a tombstone older than 180 days (counted from its `storedAt`) is removed, the account's `notesHorizon` is raised to the highest revision purged, and `notes.json` is rewritten only when something was purged. A client older than the horizon is answered `full`.

**Tickets** (`DEVICE-EXCHANGE` 1.20 items GI to GO and 1.21 items GQ to GS, ticket FMSWIN-0389; the sender is the Android app, the receiver a Share Manager, neither part of this server). The server holds a sealed ticket packet for the account's receiving PC while it is offline and hands it over on request. `tickets` is listed in `features` only together with `sealed`, and only when the server has its data directory; the role `ticket-inbox` only chooses which devices receive the hint `ticket-arrived {count}` and may call the receiver requests (`ticket-list`, `ticket-get`, `ticket-ack`, `ticket-result`, `ticket-projects-put`), while any `member` device may `ticket-put`, `ticket-state` and `ticket-projects-get`; a guest is refused `not-permitted` first. A put is a request on a data stream: `ticket-put` is answered `ticket-ready`, the sealed bytes follow, and `ticket-stored` closes it; a stream that ends short or idle, or takes longer than the whole put may (30 s plus the size at 64 KiB per second, at most one hour; `Params.TicketPutBase`, `TicketPutRate`, `TicketPutMax`), drops every byte and stores nothing, and a retry of an unacknowledged packet id replaces it. The three control requests `ticket-ack`, `ticket-result` and `ticket-projects-put` are answered `ticket-ok`; `ticket-stored` answers only `ticket-put`. The checks run in the contract's order: the guest, the frame members, the limits, `no-receiver` (no signed-in device of the account declared `ticket-inbox`), `duplicate` (the id was acknowledged or answered already). A box is judged only by its size: at most 98304 bytes (`wire.MaxTicketBoxBytes`, the widest conforming box of items GJ and DH with room for spaces) and one JSON object, never by its content. A state answer, a verdict or a projects box that one frame cannot carry is refused `capacity` (item GS), measured with the box as received.

* **`tickets/`** sits in the data directory, one folder per account (the name is a hash, never the login) holding one record file per packet (the stage record and the box), one `.bin` of sealed bytes while the packet waits, and `projects.json`. A packet is written by temp file and rename at the last byte; the bytes are deleted at the acknowledgement, the record stays until seven days after `storedAt` (the server's own retention, `ticketRetentionSeconds`, 604800; the `ttlSeconds` inside a box is the receiver's). Everything is erased with the account, when the account becomes a guest and at expiry (item GL, the one named exception to item 7.9).
* **The limits** are `limits.ticketBytes` (the sealed size of one packet, default 220200960), `limits.ticketsPerAccount` (packets waiting, default 64) and `limits.ticketBytesPerAccount` (default 1073741824), all in `welcome` and in `policy set`, plus the server-wide `limits.ticketBytesTotal` (default 8 GiB, a put beyond it is `capacity`); a negative size or a retention below 1 refuses the config. The server also bounds the records an account keeps after acknowledgement (1024, and 64 MiB of stored verdicts; beyond them a put is `capacity`), so an acknowledged packet cannot be used to fill the disk for the seven days.
* **What the operator sees:** the status counts the packets waiting and their bytes, and the account's list carries the packet id, the sealed size, `storedAt`, the source device, the stage and the box size - never a box, a file name, a ticket text, a project or a verdict. **The log names a packet only by the first 8 hexadecimal characters of the SHA-256 of its id** (`tickets-open`, `ticket-stored`, `ticket-acknowledged`, `tickets-erased` with counts) and never carries a box.
* **Erasure:** removing an account removes its notes (`account remove`, also offline, and the administration channel), and so does a change of its kind to `guest`; the counter and the horizon go with them.
* **Push:** `notes_changed` is queued for the account's other devices that hold the role `notes` and is never awaited, so a full or closed queue of another device never delays the answer of the put.

**Exit codes.** 0 ok; 1 a runtime failure (for `stop`: nothing is running for that config, or the
platform has no stop request yet); 2 usage (also `serve --service` from a console, and on Linux);
3 a `serve` with no account to serve, or a password the policy refuses; 4 a config or a store that cannot be read or written (for `serve`, 1 also means another server holds the data directory; for `account`/`device`, 1 also means no such account or device, 2 a bad login);
**5 a console `serve` that refused to start because the Media Exchange Server service is running or its
process holds the configured listen port** ("the service wins", 133 section 6.1). A stop request is
delivered with exit 0; the `stop` line in the log is how a caller sees that the server really closed.

**The stop event (Windows).** A console `serve` creates the named event
`Local\FastMediaSorterExchange-Stop-<8 hex>` as soon as its config is validated, waits on it, and on
signal cancels the same context Ctrl+C cancels: registrations close cleanly and the log gets its
`stop` line. `<8 hex>` is the first 4 bytes of SHA-256 over the **lower-cased absolute path of the
resolved config file** (`--config`, else the data-directory rules), lower-case hex; the test
`TestStopEventNameVector` pins one value so another implementation (the Share Manager) can check
itself. `stop` opens the event and sets it; no event means nothing is running (one line on stderr,
exit 1). The event lives exactly as long as the server and is readable by the current user, SYSTEM and
Administrators only. Two consoles on one config share the event, but the second never gets past
the listen. On Linux SIGTERM is the stop request and `stop` itself exits 1 (the Linux build is
phase 5). The service does not use this event: it is stopped through the SCM.

**`serve --service`** runs the same server under `golang.org/x/sys/windows/svc`: StartPending, a
500 ms start grace (a server that dies at once fails the start instead of reporting Running), Running;
Stop and Shutdown cancel the context and the handler waits up to 25 s for the clean shutdown. A server
that ends on its own is reported as a service-specific non-zero exit (its own 1..5, else 10; a stop
that does not finish is 11), so SCM recovery restarts it. From a console it refuses with exit 2.
Session 0 has no console, so what a console run prints (a missing password, a bad config) is appended
to `<data dir>\service.log`, which exists only once there is something to say.

**Refuse beside the service.** `deploy.ServiceRunning()` asks the SCM with the minimal masks
(`SC_MANAGER_CONNECT`, `SERVICE_QUERY_STATUS`: a standard user gets them) about
`FastMediaSorterExchangeServer`; a service that is not registered is `(false, nil)`. A console
`serve` refuses when the service is running or starting, **or** when the service's process listens on
the configured port (a stopping service no longer says Running but still holds it; the owner of the
port comes from the TCP table). A probe that cannot answer (no SCM access) never refuses on its own:
it prints a warning and the listen decides. The probe is `deploy.Probe`, replaceable in tests.
## Conformance evidence (ticket 205)

`scripts/Test-ExchangeConformance.ps1` regenerates the three JSON corpora and checks their provenance,
then builds and probes a fresh server on loopback. The generated files and `PROVENANCE.txt` are vendored
into `tests/Lite.Tests/TestData/exchange-vectors/`; `ExchangeVectorReplayTests` and
`ExchangeRecordReplayTests` run in both modern viewer and Share Manager test assemblies. Missing, changed
or stale vendored transcripts fail. Regenerate at the Go source, then copy all four files together.

The record replay preserves nested unknown members, lists unsupported kinds, reads Drive-wrapped records
without `access`, and enforces the reader's 16 KiB bound. The server bounds the record as delivered (item BS):
`resource-16KiB-exact` (16384 bytes as sent) is refused `capacity`, and `resource-delivered-16KiB-exact` is the
largest accepted record, listed at 16383 bytes while its device is online and at exactly 16384 once it is offline.
`PROPOSAL-2026-10-11-fmsw-vectors.md` records the earlier finding (a case accepted at 16384 and listed at 16475)
with the artifacts in the contract catalog.
No joint rung is claimed: phone/WinSCP or FileZilla runs, Drive parity, relay latency and cross-product cast
remain pending. Developer tools are not installed; the feature gates remain shut.

## Conformance fault fixture (FMSWIN-0691)

The production `fms-exchange-server` leaves `Faults` nil and carries no fault-injection flags. For Android emulator and cross-client acceptance sweeps (`fms-a:S4891`), start the separate disposable fixture tool:

```powershell
pwsh -NoProfile -File .\scripts\Start-ExchangeFaultFixture.ps1
```

It prints one startup JSON object (connection string, fingerprint, generated account and admin passwords, `10.0.2.2` emulator endpoint, peer device id, and built-in media ports) and serves a loopback-only HTTP JSON control plane (`http://127.0.0.1:22023` by default):

* `GET /info`, `GET /devices`, `GET /events`, `POST /events/clear` - inspect connection details, enrolled devices, and protocol/media hits.
* `POST /notes/seed`, `POST /notes/purge`, `POST /notes/vanish`, `POST /faults`, `POST /faults/clear` - seed multi-page notes, purge records raising `notesHorizon`, arm mid-listing faults (`disconnect`, `stalled-empty`, `stalled-repeat`, `hang`, `malformed`, `refused`), or arm put faults (`capacity`, `vanish`, `conflict-malformed-current`).
* `GET /admin/limits`, `POST /admin/limits` - set and read back own `notesPerAccount` and `notesMaxBytes` (including `0`) via a separate real remote-admin TLS client.
* `POST /command/send` - send `valid`, `bad-seal`, `bad-wk`, `wrong-context`, `corrupt-box`, or `pair` (`bad-seal` + `valid`) sealed remote commands from the fixture peer.
* `POST /broadcast/publish`, `POST /broadcast/end` - publish the 4-entry unlabelled HTTPS / sealed HTTP / RTSP / HTTP AAC descriptor pointing at `10.0.2.2` (or custom endpoints) and end it afterwards.
* `GET /files`, `POST /files/send` - the fixture peer also holds the `file-inbox` role: list the files delivered to it (`name`, `size`, sender), or make it send one file to a device (`toDeviceId` or `toDeviceName`, `name`, and `text` or base64 `data`).
* `POST /resources/create`, `GET /resources`, `POST /resources/fault`, `POST /resources/remove` (FMSWIN-0946) - the fixture peer also holds the `resource-producer` role and publishes `sftp-share` resources into the consumer's own account the way the real producer does: the record carries `sealedAccess` (a box to every keyed device of the account, context `access:<resourceId>`, re-sealed within about 250 ms when another keyed device enrols), no clear `access`, plus `hostKeyFingerprint`, `root` and `shareId`. The sealed `access.descriptor` is an `FMSSFTP2:` code (`h`, `p`, `u`, `pw`, SHA256 `fp`, `x` = the public endpoint, `sid` = the share id) and the SFTP behind it is real: a built-in SFTP v3 host over `golang.org/x/crypto/ssh` (no new dependency), confined to a scratch folder, on a loopback listener per resource and through the server tunnel (`open` / `attach`). `create` takes `name`, optional `resourceId`, `rootName` (the first segment of `access.root`, default the name), `root` (a scratch folder you own, it is never deleted; default a new one in the fixture's data directory, removed with the resource), `files` (`path` plus `text`, base64 `data` or a `size` of pattern bytes), `user`, `password` (random when empty), `hosts` (advertised instead of `127.0.0.1`), `direct` (`loopback`, the default; `none`, or `tunnelOnly: true`, an empty host list so the tunnel is the only way; `dead`, a port nobody answers on) and `pin` (adds `protection {scheme: pin-v1}`; the host then answers keyboard-interactive `Resource` / `Password` / `PIN` only and refuses a wrong PIN, at most 5 tries per connection). `fault` takes `resourceId` and any of `hostKey` (`true`: new connections show a rotated host key while the record and code keep the old fingerprint; `false` restores it), `dropAfterBytes` (+ `dropTimes`: a connection ends with a FIN after exactly that many bytes of file data, once per connection; `0` clears) and `unsupported` (republishes with the kind `sftp-share-future`, which the kit lists and cannot open; an unknown `protection.scheme` cannot be used instead, the server itself refuses it with `protection-unsupported`). Every call answers `{ok, resource}` with the resource's view: ids, scratch path, user, password, PIN, hosts, port, code, published and current fingerprint, armed faults, the number of devices it is sealed to and connection counters. `remove` without a `resourceId` removes all.
* `POST /reset`, `POST /shutdown` - restore faults, notes, files, limits, broadcasts, resources, and events cleanly or stop the fixture and remove its temporary directory.

## Settled behaviour worth knowing before changing it

The exchange server advertises command delivery alongside sealed exchanges. It forwards encrypted
requests and answers between online devices of the same account. The receiving app makes all
permission and confirmation decisions. The server keeps no command queue and records no command
contents. See REMOTE-CONTROL 0.6 and DEVICE-EXCHANGE 1.18 items GC to GF.

* **Account deletion is confirmed after erasure** (DEVICE-EXCHANGE item AU). The server closes the other
  account streams and sends `account-deleted` on the requesting control stream after it has erased the
  account's credentials, directory entries, pairing codes, used invitations, grants, clipboard, notes and
  application settings. The operator's `account remove` uses the same erasure. The server answers
  `refused {reason:"unavailable"}` if a write fails. Once it records the deletion, the account cannot sign
  in or be registered again until erasure completes. The operator can retry `account remove` while the
  server is running. Startup resumes any pending deletions before opening listeners. If startup reports a
  write error, restore write access to the reported store and start the server again. The operator's logs
  follow their configured retention period.
* **One answer for unknown, ended, foreign, offline and full.** `refused {reason:"unavailable"}` after a fixed minimum
  delay measured from the connect. `TestUnavailableIsOneAnswerForUnknownEndedForeignOfflineAndFull` compares the bytes and the timing.
* **Take a token before the expensive step, refund it on success** (`limits.Limiter.Refund`). Taking it
  after would let a parallel wave pass a "has a token" check before the first failure was counted.
* **A handshake that sends no byte is free** (`DEVICE-EXCHANGE` item BQ). A peer that finishes TLS and closes before its
  first byte is a reachability probe, so its `connection` token is given back; one that stays silent until the peek
  window ends, or sends anything, keeps paying.
* **A full clipboard is stated, not bounded in total** (item BZ). One account holds one value and one send in flight in
  memory, each up to its `clipboardBytes`, so `account limits` and `account list` state twice that limit for each
  account with one (a guest and a limit of 0 take nothing). A replaced value stays while a reader still fetches it.
* **The control stream carries envelopes only, for its whole life.** Every tunnel gets its own data
  stream through `open` / `attach`; after `connected` (or at once on a published resource's port) a stream is
  raw bytes. A plain stream is answered only with a refusal (`tls-required`, `version-unsupported`); every
  `enroll`, `hello` and `connect` runs inside TLS (`DEVICE-EXCHANGE` 15 item V). The frame reader reads exactly one frame so nothing behind it is lost.
* **The rate defaults depart from ticket 139 in one number:** `connection` is 120/min with a burst of
  40, not 30/10. One SFTP client opens up to 15 sessions through the exchange, each a connection from
  the same address; a burst of 10 would turn it away. Working defaults until rung 2.
* **Presence is the control stream.** A device is online while its control stream lives and offline after a
  `bye` or three missed keepalive intervals; offline keeps its resources listed without `access`, `shareId` and
  port lease and ENDS its broadcasts, in one transaction with one revision. A second control stream of the
  same device replaces the first and everything carries over. A `bye` may carry `offlineReason`: `time-limit` from
  the device's current stream goes on its record with `presence: offline`, any other value is dropped, and the
  next `online` removes it. The reason lives in memory, so after a restart the device is plain offline.
* **The logger takes typed fields only.** `internal/logx/guard_test.go` fails on `log`, `log/slog`,
  direct writes to the standard streams outside `cmd/`, and an id or a password passed to `logx.Text`.
  Every test that starts a server also checks, at its end, that no secret it handled is in the log.

### set-listen

`fms-exchange-server set-listen [--config <file>] <host:port>` stores the rendezvous listen address (for example `:22022`), validated by the rules `serve` uses, and keeps every other member. A UI changes the port through it instead of editing the JSON. A running server reads the file only at start. `config.Save` rewrites the file in place when the caller may modify it but not add files to its directory (the service directory of ticket 144).

### set-endpoint

`fms-exchange-server set-endpoint [--config <file>] <host:port>` stores the public address announced in `welcome.publicEndpoint` (validated like any address, never loopback or a wildcard); `-` clears it. Like `set-listen`, a running server reads it only at start.

### connection-string

`fms-exchange-server connection-string [--config <file>] [--name <server name>] [--login <login>]` prints, on one line, the **connection string** clients paste into "Add from an exchange server.." (ticket 187, `DEVICE-EXCHANGE` proposal 5.5): `FMSEXCH1:x=<host:port>[&fp=SHA256:..][&n=..][&u=..]`. It is built from the configured `publicEndpoint` and the certificate the server really presents - never from a bind address or a guess - and `fp` is written only when that leaf is not validated by the platform trust store (a CA-signed deployment renews its leaf and writes none). It is not a secret and carries none: no password, token or pairing code. Exit codes: `0` the string on stdout; `2` no public endpoint is set (say to set the address for clients first) or the name or login cannot be carried in a string; `4` the config or the certificate cannot be read (the server never started). The codec is `internal/connstr`; its generated conformance file is `testdata/vectors/connection-string-v1.json` (`go run ./cmd/exchange-vectors -out testdata/vectors`), which the Windows viewer's VB codec replays.

### Remote administration (DEVICE-EXCHANGE 1.4, ticket 245)

The server provides a remote administration surface on both openings:
* The length-prefixed TLS envelope stream (`0x00`) per `REMOTE-ADMIN.md`.
* The WebSocket opening (`/v2/ws`) per `WEB-BINDING.md`.

Administration streams belong to no account and no device: no `welcome`, no presence, no directory record, and not counted in `Online`.

Key guarantees:
* **Off by default**: Configured in the `admin` section of `exchange.json`. When off, `admin-auth` is answered with `refused {reason:"admin-disabled"}`.
* **Per-client-address pacer**: Keyed by the limiter's client key alone (`limits.Key`: the address, an IPv6 client by its /64; not login). At most 1 evaluation per second per address; a third attempt within a slot is refused `rate-limited` immediately.
* **Concurrency bound**: Shares the password verifier capacity cap with other password checks (`refused {reason:"capacity"}`).
* **Session and token**: Successful `admin-auth` replies with `admin-auth-ok {token, expiresSeconds}`. The token lives in memory, bound to its stream, and lapses after inactivity timeout (default 15 minutes) or when the stream closes.
* **Carried operations**: exactly the 18 operations of `WEB-BINDING` operator-administration "Which operations" (`REMOTE-ADMIN`), listed below. The allowlist is `internal/rendezvous/admin_stream.go` (`carriedOps`); any other operation is answered `bad-request`. `invitation.create` on the wire returns `connectionString`.
* Host settings, operating-system matters (service, firewall, port forwarding, certificate/keys) and the remote admin switch itself are never carried over the wire. `grant.add`, `grant.remove` and resource `access` stay uncarried per Rule 9 audit; the visibility operations of the local channel (`broadcast.list`/`.end`, `resource.list`/`.unpublish`, `clipboard.info`/`.erase`, `admin.audit.list`) are not on the remote wire either.
* Conformance vectors are generated by `cmd/exchange-vectors` (`admin-native` and `admin-websocket` transcripts) and verified byte-for-byte with `-check`.

Both transcripts cover every carried operation and the disabled, excluded-address, wrong-password,
rate-limited, verifier-capacity and expired-session cases. The Share Manager offers local settings and
a browser link, copy and QR dialog with the certificate fingerprint and trust warning. Settings changes
apply on the next server start. The link is available only with administration enabled and `webDir`
configured. Cross-product runs with Android and Web remain open; these local checks do not prove them.

### The page and the WebSocket (WEB-BINDING, ticket 244 slice GO-2)

**`webDir`** (`exchange.json`; `admin set --web-dir <dir>` stores it as an absolute path, `-` clears it) is the directory the server
serves at `/` on the TLS port, and nothing else is ever served from the file system.
* **Where it may point.** `Validate` and the start of `serve` (exit 4, "the config is not valid") refuse a `webDir` that is the data
  directory, lies inside it, contains it, is the TLS directory (`<data>/tls`), lies inside or contains it, or contains the private key
  file (`tls.keyFile`, else `<data>/tls/key.pem`). A link is resolved first, so a junction to the data directory is the data directory.
  `admin set` runs the same check before it writes. Tests: `TestWebDirIsKeptOutOfTheDataAndTLSDirectories`,
  `TestWebDirThroughALinkIsTheDirectoryItLeadsTo`, `TestWebDirDoesNotContainTheConfiguredPrivateKey`,
  `TestServeRefusesAWebDirThatIsOrHoldsTheDataDirectory`, `TestAdminSetRefusesWhatTheConfigRefusesAndWritesNothing`.
* **What a request may name** (`internal/rendezvous/static.go`). The raw path is split on `/` first, then each segment is
  percent-decoded **once**; a second `%XX` in the result is refused. Refused: `.` and `..` and every dot component, `\`, `:` (NTFS
  streams, drive letters), `*?<>"|`, control characters, an empty segment, a trailing slash (no listing, ever), a trailing dot or space,
  8.3 short names (`NAME~1`), Windows device names, a component over 255 bytes, a path over 1024 bytes, invalid UTF-8, and the
  reserved first component `v2` in any spelling. The type comes from a **closed table** (html, htm, js, mjs, css, json, map,
  webmanifest, txt, xml, svg, png, jpg, jpeg, gif, webp, avif, ico, wasm, woff, woff2, ttf, otf); an extension that is not in it is a
  404, not `application/octet-stream`. Key and key-store extensions and names (`.key .pem .pfx .p12 .p8 .pk8 .der .jks .keystore
  .ppk`, `id_rsa`, `id_ed25519` and the like) are refused wherever they appear after the first dot, and a file whose first line is a PEM
  `PRIVATE KEY` header is refused whatever it is called.
* **No link is followed.** The root is resolved once; each component is `Lstat`-ed and a symlink, a junction or any other reparse point
  is a 404 even when it points back inside the root; the opened file must be the file that was `Lstat`-ed (`os.SameFile`), regular,
  at most 32 MiB.
* **The answer.** A refusal is a bare `404` with `Content-Length: 0` and no reason; a method other than GET is `405`. A `200`
  carries `Content-Type`, `Content-Length`, `X-Content-Type-Options: nosniff` and `Connection: keep-alive` (or `close`
  when requested) - no CORS header, no cookie, no cache header - and the file is streamed in 32 KiB chunks. A `200`
  static response refunds the TCP accept token from `limits.connectionRate` once per connection (item GP), while
  `404`/`405` misses, `unknownIdRate`, `failedAuthRate` and the pre-authentication slots remain counted.
  Tests: `TestStaticPartsDecodeOnceAndRefuseWhatIsNotAPlainPath`, `TestStaticPolicyIsAClosedTableWithoutKeyMaterial`,
  `TestLooksLikePrivateKeyReadsTheHeadOfAFile`, `TestOpenStatic*` (junction, directory symlink, file symlink, size bound, key by
  content) and, over real TLS, `TestStaticFilesAreServedWithTheFixedHeaders`, `TestStaticRefusalsAreABare404ForEveryFormOfAnEscape`.

**Origins** (`admin.origins`; `admin set --origins <list|->`, `--origin <o>` and `--remove-origin <o>`, repeatable). An `Origin` header
is accepted only when it is `https://` with no path, query, userinfo or wildcard, and its host and **effective** port (443 when
absent) equal the request's `Host` header or one listed entry compared the same way; an IPv6 literal is compared as an address
(`[::1]` = `[0:0:0:0:0:0:0:1]`), a trailing dot is a different name, and the origin is never reflected. A listed entry is
validated when the config is read or written. Tests: `TestClassifyOriginHostAndEffectivePort`,
`TestListedOriginsAreValidatedAndNeverWildcards`.
* **A listed origin is a consumer's, never an operator's.** The administration stream over the WebSocket needs the server's own origin
  (the page it serves) or no `Origin` at all (a native client). A stream opened with an origin that is only listed is closed with no
  answer at all - not `admin-disabled`, not `bad-credentials` - and the audit line says `REFUSED:origin-not-same`. Test:
  `TestOperatorStreamOverTheWebSocketNeedsTheServersOwnOriginOrNone`.

**The message cap** (`limits.webSocketMessageBytes`; `admin set --ws-max-message <bytes>`, 0 = the default) caps one WebSocket message
in both directions; the server closes 1009 above it. Default 1048580 (the largest relay chunk with its length word), accepted
range 262148 to 16777216. `admin status` prints it.

**Every stream kind runs on the WebSocket** (`WEB-BINDING` websocket-binding "Streams", ticket 244 slice GO-3). After the `101` the first
envelope of the socket fixes its kind exactly as on the TLS opening - `hello`, `enroll`, `register`, an outsider `connect` or `admin-auth` -
and the same state machine (`serveStream` in `internal/rendezvous/stream.go`) serves it, so a browser device (`product` `fms-web`, stored and
listed raw) can sign in, enrol, register, use the clipboard and relay through the server. One WebSocket is one stream: a second stream kind
on it closes it (an `admin-auth` after `hello`, a `hello` after `admin-auth`). A device on a control stream is offline as soon as its socket
closes, or after the keepalive window (`keepaliveSeconds` is clamped to 10..120); a clipboard put ends at once on the empty message; an
outsider relay passes the half-close in both directions. The client address of the per-address limits and of the audit line is the TCP peer,
never a forwarded header. A device stream follows the Origin rule above - the server's own origin, no `Origin`, or a listed origin; any other
is a `403` before an envelope is read - and only the administration stream refuses a merely listed origin. Tests: `ws_streams_test.go`.

**The remote wire carries exactly the 18 operations** of the contract and nothing else: `account.add`, `account.passwd`,
`account.remove`, `account.list`, `account.kind`, `account.limits`, `device.list`, `device.revoke`, `device.pairing-code`,
`invitation.create`, `invitation.list`, `invitation.withdraw`, `shared_invitation.status`, `shared_invitation.set`, `policy.status`,
`policy.set`, `grant.list`, `status`. `broadcast.list`, `broadcast.end`, `resource.list`, `resource.unpublish`, `clipboard.info`,
`clipboard.erase` and `admin.audit.list` are answered `bad-request` on the remote stream and stay on the local administration channel
(`internal/admin`, the Share Manager's pipe; `visibility_test.go`). Tests: `TestCarriedOperationsAreExactlyTheEighteenOfTheContract`,
`TestRemoteAdministrationCarriesExactlyTheContractOperations`.

**The broadcast list of the local channel** (`broadcast.list`, `Ops.ListBroadcasts`; ticket 244 slice GO-4) answers the listeners a
broadcast has at that moment: the relay's listeners plus the tunnels of the broadcast, the two that share its `maxListeners`
(`Engine.broadcastListeners`, installed in the directory with `SetListeners` and asked after the directory's lock is released). A broadcast
nobody listens to, an ended one and a server without a relay say `0`. `bitrateEstimateKbps` is absent on purpose: the relay counts the bytes
of a broadcast over its life, not a rate, and a number is not invented. Tests: `TestBroadcastListShowsTheRelayListenersThatAreAttachedNow`,
`TestBroadcastListCountsTunnelsWithTheRelayListenersAndSurvivesAnEnd`, `TestBroadcastListCountsListenersFromTheHostAndZeroWithoutOne`.

**A producer can say "no room"** (DEVICE-EXCHANGE 1.38, item IF; ticket FMSWIN-0933). `broadcast-start` and `broadcast-update` may carry the
boolean `listenersFull`, absent is `false`, and the latest message decides: an update that omits it clears it (unlike `keyframeHint`). While it is
`true` the relay answers a new listener `503` with `Retry-After` at the step of the `maxListeners` check (`Relay.admit`) and `connect` by
`broadcastId` is `refused {reason:"unavailable"}` after the minimum delay; a listener or tunnel already connected is never cut, `HEAD` costs no
slot, and `true` is honoured whatever `maxListeners` says (nothing is refused for the pair). The value lives in the directory with the broadcast
(`Target.ListenersFull`) and is never in a record, a `directory` or `changed` frame or an admin view. The two server vectors are the separate
transcript of `go run ./cmd/exchange-vectors -listeners-full`.

**A protected broadcast is checked at the relay** (DEVICE-EXCHANGE items BF and DV; ticket 263 T-3, server half). `broadcast-start` and
`broadcast-update` may carry an envelope-level `verifiers` array (`user`, `salt` 16 bytes, `hash` 32 bytes of PBKDF2-HMAC-SHA256 at 600000
rounds, both base64url without padding); the directory keeps it in memory with the broadcast and nowhere else - never in a listing, a
`changed` push, an admin view or a log. Absent member: nothing to check on a start, the held list unchanged on an update; `[]` checks nobody;
a non-empty list replaces the held one wholesale. `Relay.Listen` then requires `Authorization: Basic` and answers `401` with
`WWW-Authenticate: Basic realm="fms-broadcast"` for none, an unknown user or a wrong password (an unknown user pays the same single PBKDF2 as
a wrong password, against a random per-process dummy; hashes are compared in constant time). One credentialed check per second per broadcast
and source address, the token taken before any hashing and never refunded; a request without usable credentials is a free challenge; the
relay's own pool of two hashes at a time answers `503 Retry-After: 1` when busy. Bounds in `internal/wire/validate.go`: at most 64 entries,
a user of 1-64 characters without `:` or control characters, no duplicate user. Tests: `internal/wire/verifiers_test.go`,
`internal/directory/verifiers_test.go`, `internal/rendezvous/relay_auth_test.go`, `relay_check_internal_test.go`, and the `verifier` /
`authorization` / `salt` additions to `internal/logx/guard_test.go`.

**The session list and the audit ring are anonymous about the product on the remote path.** `admin-auth` holds only the password,
`admin-request` has no product member, and an operator is no enrolled device that could lend its record's product, so the server cannot
know which program signed in (a member a client adds is ignored, never recorded). Every remote operator is therefore `remote` in
`admin.audit.list` (`clientProduct` of a session and of a record) and in the product slot of the file audit (`[remote @ addr transport]`,
formerly `unknown`); only the local channel - the Share Manager's pipe and the command line - is told apart, by `local`
(`admin.ClientProductLocal` / `ClientProductRemote`, the one place the words live; the Share Manager takes a session whose product is not
`local` for an external administration). The transport of the remote stream (`TLS-stream` or `WebSocket`) is in the file audit line, not
in the ring. Tests: `TestRemoteAdministrationIsAnonymousAboutTheProductInTheRingAndTheFileAudit`,
`TestLocalChannelRecordsLocalInTheRingAndInTheFileAudit`, `TestClientProductWordsAreTheOnesTheShareManagerReads`.

**The administration pace** is keyed like every other limiter, by `limits.Key` (the address; an IPv6 client by its /64), so rotating
addresses inside one /64 is one client. Test: `TestAdminPaceKeysByTheLimitersKey`.
