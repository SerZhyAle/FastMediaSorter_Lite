# FMSWIN-0389_exchange-ticket-channel-server-and-receiver

**Status:** In Progress
**Status note:** Plan written 2026-11-23 against DEVICE-EXCHANGE 1.21; blocker fms-a:S4857 Verified.
**Created:** 2026-11-23
**Complexity:** hard - confirmed 2026-11-23, with durable server state, an authenticated receiver, new settings and cross-product replay

## 0. Owner request (verbatim)

From the canon session (sza-unified-rules), on the portfolio owner's order of 2026-11-23 ("Принять" to the fold of PROPOSAL-2026-11-21-ticket-packet-channel.md, then "а как это произойдёт без тикетов" about the debts the round left).

Task: build the exchange-server half and the receiver half of the sealed ticket channel, DEVICE-EXCHANGE 1.20, items GI to GO. The text is `P:\Contracts\device-exchange\TICKET-CHANNEL-2026-11-23.md` and section 44 of the README beside it. Read first `P:\Contracts\device-exchange\IMPLEMENTER_PROMPT_fmsw_ticket_channel.md`, the hand-off FastMediaSorter Android wrote for this ticket (fms-a:S4806 is the phone's sender). Where that prompt and the amendment differ, the amendment wins: the three control-stream requests `ticket-ack`, `ticket-result` and `ticket-projects-put` are answered `ticket-ok` (the prompt and the proposal used `ticket-stored`, which answers `ticket-put` only); the server's retention is its own, seven days from `storedAt` (the box's `ttlSeconds` is the receiver's); `no-receiver` and `duplicate` are new reasons of 7.10; the role `ticket-inbox` is entered in 6.1.

1. The server (`exchange-server/`): the feature `tickets` listed with `sealed` in `welcome.features` and `enrolled`; the limits `ticketBytes` (default 220200960), `ticketsPerAccount` (64), `ticketBytesPerAccount` (1073741824); the frames of item GK - `ticket-put`/`ticket-ready`/`ticket-stored` on a data stream, `ticket-arrived`, `ticket-list`/`ticket-queue`, `ticket-get`/`ticket-data`, `ticket-ack`, `ticket-result`, `ticket-state`/`ticket-states`, `ticket-projects-put`/`ticket-projects-get`/`ticket-projects`, and `ticket-ok`; the order of the checks (a guest account, the frame members, the limits, `no-receiver`, `duplicate`); sealed bytes, boxes and stage records on disk, erased with the account, when the account becomes a guest and at expiry (item GL, the one named exception to 7.9); a log line names a packet by the first 8 hex characters of the SHA-256 of its id and never carries a box. The server never opens, checks or alters a box.
2. The receiver (a device of the account): declares the role `ticket-inbox` with `e2e-v1` at `enroll`; lists on connect and on an interval (the hint is never relied on); fetches, opens the box, opens every segment, checks every size and SHA-256 and the manifest's before placing anything, and discards a packet on any difference with a `ticket-result` carrying a refusal name of items FC and FD; deposits `new/<packetId>/`, payload files first and `manifest.json` last, so the canon's listener files it; acknowledges; returns the verdict from `done/<packetId>/result.json` or `failed/<packetId>/reason.json` sealed to the sender; publishes `projects.json` as `ticket-projects-put` when it changes. It never files a ticket itself and never executes anything in a packet.
3. Vectors: generate the corpus with `exchange-vectors` and offer it in the catalog under `P:\Contracts\device-exchange\proposed-vectors\ticket-channel-2026-11-21\` (the put, the list, the fetch, the acknowledgement, the verdict, the refusals, and one packet of `vectors/ticket-packet-v1/` carried end to end), never written by hand. The phone replays them before its first send.

Nothing is claimed by the catalog before this is built, and no wire code is written before the amendment has been read. Do not wait for the phone: build against the amendment and the vectors, and replay with FastMediaSorter Android before a release. Record the 1.20 adoption in this product's `DEVICE-EXCHANGE` registry row with exactly what is built and what is not. The canon's own follow-up (a pointer sentence in `INBOX-PACKET.md`) waits for this ticket.

Source of truth: `P:\Contracts\device-exchange\TICKET-CHANNEL-2026-11-23.md`, `PROPOSAL-2026-11-21-ticket-packet-channel.md` (its Decision lists the six corrections).


## 1. Problem

A ticket filed on a phone cannot reach the owner's Windows inbox through the exchange account. Add a sealed channel that holds the ticket while the PC is offline, verifies it on receipt and hands it to the existing inbox listener. The sender can read delivery status and the listener's verdict. Operators can see queue metadata without gaining access to ticket content.

## 2. Done criteria

- Replay the GI to GO server cases with the generated corpus. Observe the two-feature gate, advertised limits, refusal order, short-stream cleanup, retry replacement, paging, fetch, and the three control replies of type `ticket-ok`. Observe expiry from server storage time and erasure on account removal or conversion to guest.
- With receiving enabled for a signed-in entry, deliver the catalog packet byte for byte to an isolated inbox. Observe list on connect and on the interval with no hint, payload files before the manifest, acknowledgement after deposit and the existing listener filing the ticket. With receiving off or either feature absent, observe zero ticket requests.
- Repeat with a changed segment, a box from another packet or context, a bad file or manifest digest, and an elapsed valid lifetime. Observe zero deposit and a sealed refusal where a trusted sender can receive one. Compare both listener verdict shapes with item FD and observe that changed project bytes reach the sender.
- Inspect operator output and server logs after the same run. The operator view reports the count and GL metadata. Packet references in logs are eight SHA-256 hex characters. Box contents, file names, ticket text, projects and verdicts stay private.
- Generate and offer the GO corpus from the implementation with the catalog's packet fixture. Replay the generated frames with the Android sender before release. Confirm the contract pointer and product registry row state the exact adoption and evidence.

## 3. Approach

### 3.1 Scope

Complex rung. New durable queue state, network messages and an operator setting each exceed the primitive rung. The shared boundary is DEVICE-EXCHANGE 1.20 section 44, items GI to GO, with items FC and FD for the packet and inbox. The catalog published 1.20 and its dated log. The owner must settle the clarification below in the catalog before boundary code or vectors use those semantics.

The server stores opaque sealed bytes and controls retention, limits and account lifecycle. The Windows receiver owns opt-in, authentication, validation, deposit and sealed replies. Conformance covers both roles. Android sender implementation, GP page connection limits, listener changes and the Drive and folder routes are outside this ticket. Android is needed for release replay only.

### 3.2 Open questions

None open. The contract gap found at the first pass (an elapsed packet had no refusal name, `ticket-arrived` and `ticket-states` had no member names, a state answer could exceed item T) was filed as `PROPOSAL-2026-11-23-ticket-channel-wire-clarifications.md` and accepted on 2026-11-23 as DEVICE-EXCHANGE 1.21, items GQ to GS (README section 45): `PacketExpired`, judged once on the receiver's clock before any byte is fetched; `ticket-ack` before every refusal verdict; `count` and `records`; `refused {reason:"capacity"}` for a state answer, a verdict or a projects box that a frame cannot carry. The blocker `fms-a:S4857` is Verified. The boundary is therefore DEVICE-EXCHANGE 1.21 (sections 44 and 45), and the catalog amendment exists before any boundary code (CONTRACTS section 4).

### 3.3 Owner inputs (Approval gate)

- **Related tickets:** contract clarification `fms-a:S4857`. Android sender replay belongs to release evidence.

Blocker: fms-a:S4857

The request correlation is `Blocker: fms-a:FMSWIN-0389`. FMSWIN-0389 identifies the dependent Windows ticket.

### Assumed (unattended, 2026-11-23)

- Put the receive toggle and inbox folder together in the Share Manager's Exchange account settings. The alternative was the local server administration window, which handles a different role and is absent for remote-only accounts. The hand-off requires receiving to be off by default, and the existing account page owns client setup (owner may overrule). [Microsoft app settings guidelines](https://learn.microsoft.com/en-us/windows/apps/design/app-settings/guidelines-for-app-settings)
- The PC declares the role `ticket-inbox` at `enroll` only while receiving is on and an inbox root is set, and a change of the switch re-enrolls through the existing enroll path. The alternative was declaring the role whenever the code exists; rejected because `ExchangeProductionRoleFacts` holds that a role declared and not served is a broken promise, and a sender would put packets for a PC that never lists them (owner may overrule).
- The receiver lists on connect and every 60 seconds, and reads `projects.json`, `done/` and `failed/` on the same tick (a content hash decides whether `projects.json` changed). The alternative was a `FileSystemWatcher`; rejected because a watcher misses events on network drives and across sleep, and a 60 s tick is cheap next to a phone-to-PC delivery (owner may overrule).
- The receiver keeps a small per-entry state file (packets acknowledged and not yet answered, the hash of the last published `projects.json`) under the Share Manager's local data folder, and stops waiting for a verdict at the server's retention, seven days after the acknowledgement. The alternative was memory only; rejected because the Share Manager restarts with the session and a verdict would be lost (owner may overrule).
- The server's ticket store follows the notes store: it exists when the server has its data directory and `sealed` is on, and `tickets` is listed only then. `capacity` is a server-wide bound on stored ticket bytes (config `ticketBytesTotal`, default 8 GiB) plus the per-account limits; the retention is config `ticketRetentionSeconds`, default 604800. The alternative for `capacity` was a free-disk probe; rejected because it needs a per-OS syscall that the portability guard of the module forbids (owner may overrule).

## 4. Plan

**Parallel:** P1-P3 (server, vectors) and P4 (receiver) consume nothing from each other; both consume only the catalog text of 1.21.

### 4.1 Coverage inventory

| Line of the order / contract | Phase |
| --- | --- |
| GI feature `tickets` with `sealed` in `welcome.features` and `enrolled`; role `ticket-inbox` in the known roles; limits `ticketBytes` / `ticketsPerAccount` / `ticketBytesPerAccount` in `welcome` with defaults; guest refused `not-permitted` | P1, P2 |
| GJ contexts, opaque box, sealed size; nothing in the clear but id, sizes, storedAt, source, stage | P1 (server side), P4 (open/seal) |
| GK put/ready/stored on a data stream, short stream drops everything, retry replaces; hint `ticket-arrived {count}`; list/queue with `since` and `more`; get/data; ack, result, projects-put answered `ticket-ok`; state/states `records`; projects get; check order guest, members, limits, no-receiver, duplicate; retention 7 days from storedAt | P1, P2 |
| GL disk content and erasure (account deleted, account made guest, expiry); log names a packet by 8 hex of SHA-256; operator view count and metadata only | P1, P2 |
| GM receiver: role at enroll, list on connect and interval, fetch, open box and segments, check sizes and digests before placing, discard on difference, deposit `new/<packetId>/` payload first and manifest last, ack, verdict from done/failed sealed to the sender, projects put on change; never files or executes | P4 |
| GN reasons `no-receiver`, `duplicate`; the three rows | P2 (server reasons), P4 (rows shown by the receiver where a reason reaches it) |
| GO conformance cases; vectors under `proposed-vectors/ticket-channel-2026-11-21/` with one packet of `vectors/ticket-packet-v1/` end to end | P2 (tests), P3 (generator) |
| GQ `PacketExpired` judged on opening the box before any fetch; ack before every refusal verdict | P4 |
| GR `count`, `records` in request order, repeated id once, absent id omitted | P1, P2 |
| GS `capacity` for an oversized state answer, verdict or projects box, measured with the box as received | P2 |
| Receiving off by default; operator setting names the inbox root | P4 |
| Registry row, pointer file, server README, networking guide, ship-together surfaces | P5 |
| Android replay, real-device acceptance | out-of-scope: release evidence and the Manual list below |
| Android sender, GP page limits, the listener, Drive and folder routes | out-of-scope: section 3.1 |

### 4.2 Phases (produces / consumes)

- **P1 server wire and store** - produces `exchange-server/internal/wire/tickets.go` (frame types, constants, validation, reasons `no-receiver` / `duplicate`, role, feature) and `exchange-server/internal/tickets/` (the on-disk store: sealed bytes, box, stage record, projects box, limits, retention sweep, erase, operator metadata) with unit tests. Consumes the catalog only. Static check: the files exist and declare `TypeTicketPut`, `FeatureTickets`, `RoleTicketInbox`, `tickets.Store`.
- **P2 server engine** - produces `exchange-server/internal/rendezvous/engine_tickets.go` and its wiring (control dispatch, data stream put/get, hint, welcome features and limits, erasure on account deletion and conversion to guest, operator view, config members) with engine tests. Consumes P1. Static check: `grep` finds `case *wire.TicketList` in the control dispatch and the feature in the welcome list.
- **P3 vectors** - produces `exchange-server/cmd/exchange-vectors/scripts_tickets.go` and a `-tickets` switch that prints the transcript, sealing the catalog packet `ticket-vector-s0045-a`. Consumes P1, P2. Static check: the switch is declared in `main.go`. Generating and offering the corpus is a release item.
- **P4 receiver** - produces the open/check/deposit core in `src/Exchange/` (pure, unit-tested in `tests/Companion.Tests/`), the agent partial `src/FastMediaSorterCompanion/Core/ExchangeDeviceAgent.Tickets.vb`, the switch and the inbox root on the client account settings page, and the localized strings in 13 languages. Consumes the catalog only. Static check: the files exist; the setting defaults to off.
- **P5 documentation** - the pointer `docs/contracts/DEVICE-EXCHANGE.md`, the product row of the registry, `exchange-server/README.md`, the networking guide, CHANGELOG and the help text. Consumes P1-P4.

### Documentation context

On implementation, revalidate the DEVICE-EXCHANGE pointer, exchange-server README and networking guide. Check the ship-together surfaces for the account setting and operator view and record the actual adoption in the product's DEVICE-EXCHANGE registry row. This pass updates the ticket and files the catalog proposal. Adoption, product documentation and the release surfaces await implementation.

## Last Audit

**Date:** 26-11-23 16:38 | **Mode:** static | **Outcome:** Broken
**Counts:** PASS 1 | WARN 0 | FAIL 2 | MANUAL 1 | UNCHECKABLE 0 | EXEMPT 1 | RELEASE 4

### Action items

1. PASS: inspected the DEVICE-EXCHANGE catalog header, dated 1.20 log and section 44. Expected accepted GI to GO amendment | actual 1.20, accepted 2026-11-23.
2. FAIL: PowerShell comparison of GK and FC, exit 0 for the inspection. Expected one FC reason for elapsed `ttlSeconds` | actual GK requires a reason, FC lists 26 reasons, zero for expiry. The amendment gate is blocked by `fms-a:S4857`.
3. FAIL: the same inspection extracted the two GK clauses, exit 0. Expected member names for the hint count and state reply collection | actual the clauses describe the values without naming those members. Item T caps the reply and GK gives no oversized batch behavior.
4. EXEMPT: no source was edited at the contract gate. The repository profile has no compile command.
5. RELEASE: from `exchange-server/`, run `go test -count=1 ./...` with the GI to GO server tests after implementation.
6. RELEASE: from the root, run `dotnet test tests/Companion.Tests/Companion.Tests.vbproj` with the isolated Windows inbox receiver tests after implementation.
7. RELEASE: from `exchange-server/`, run `go run ./cmd/exchange-vectors -out ../temp/FMSWIN-0389/vectors` after adding the ticket cases to the generator. Use the catalog packet fixture and verify the generated corpus before offering it to the catalog.
8. RELEASE: run the package build and complete the release preflight through `pwsh -NoProfile -File tools/Release.ps1` at the release.

### Manual / on-target

- [ ] Before release, replay the generated corpus with an Android sender, the Windows receiver and an isolated canon inbox. Observe byte-identical deposit, the returned filing verdict, and zero deposits for the expiry and tampering cases.
