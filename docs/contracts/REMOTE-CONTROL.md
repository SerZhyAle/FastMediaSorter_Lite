# Pointer - `REMOTE-CONTROL`

| | |
| --- | --- |
| **Id** | `REMOTE-CONTROL` |
| **Version** | **2026-11-26, FMSWIN-0415 catch-up (slices S5 and S7):** every registry row of this product named here is at the catalog's current version. `REMOTE-CONTROL` 0.9 - exchange server row reads `0.9`: read 0.6 -> 0.9; relay conforms to rules 2 3 4 13 and case R9 (FMSWIN-0373, Go tests are release evidence); 0.7 to 0.9 bind targets and controllers only. Nothing open. Viewer and Share Manager rows reads `0.9`: read 0.8 -> 0.9; the Wear OS reading of WINDOW.md obliges nothing, the External control window stands (FMSWIN-0387, built, untested). Nothing open. Earlier reading (as written before 2026-11-26): 0.8, read on 2026-11-24 (FMSWIN-0387) for both targets; the exchange-server relay stays at 0.6 (FMSWIN-0373), since 0.7 and 0.8 change only the target's interface. Full conformance is recorded by the release and two-device checks. |
| **Home** | `remote-control/README.md` in the shared contracts catalog |
| **Role here** | **relay** in the exchange server (`exchange-server/`, `DEVICE-EXCHANGE` 1.18 items GC to GF, the remote schedule relay with `schedule` read as `command`) and **target** in both Windows programs, the mainline viewer `FastMediaSorter_LITE.exe` and the Share Manager `FastMediaSorterCompanion.exe` (owner decision 2026-11-20: both). The net48 x86 viewer implements nothing of it. A controller is not a role of this product |

## What this repository must do to stay conformant

- **The server keeps nothing and opens nothing (relay, `DEVICE-EXCHANGE` 1.18 items GC, GD, GF).** It lists the
  feature `command` in `welcome.features` only together with `sealed`, checks a request in the order guest, frame
  members, device of the account, `command-v1`, presence, answers with the clear reasons `not-permitted`,
  `unavailable` and `unsupported` only, forwards the sealed box unchanged with `fromDeviceId` added, and logs
  `requestId` only as the first 8 hex characters of its SHA-256. The shipping gate of the server stays as the ticket
  records it.
- **The switch is off by default and `command-v1` is declared only while it is on (rules 1, 8).** Discovery:
  opt-in (`discovery: opt-in`): the capability is declared at an `enroll` made while listening is on, and a device
  that never turns it on is complete.
- **Grants, consent and the on-device log (rules 8 to 11, 13).** Per controller and per risk class, never one
  global grant; a `confirm: device` verb is confirmed on the target; every request, answered or refused, leaves one
  line in the target's own log (values redacted); the refusals and their status/exit pairs are rule 13's table.
- **Once, in order, not late (rule 12).** The ring is on disk, written before a verb runs, kept until `issuedAt`
  plus `ttl` plus 300 s; a replayed request is answered from the ring and never run twice.
- **The manifests carry the `remote` member with `confirm` (APP-COMMANDS, rule 7).** One table per program
  (`src/AppCommands/ViewerCommandTable.vb`, `src/AppCommands/ShareManagerCommandTable.vb`); a verb is remote only
  where its row says so, and `path` options, `--json` and `--result` are never remote arguments.
- **Test-only verbs (rule 17).** `conformance read` and `conformance confirm` exist only in a test build.
- **The External control window (rule 18, `WINDOW.md`).** One shared window for both programs
  (`src/ExternalControl/`): sections T1 to T5 in the order and words of `WINDOW.md` section 6, T3 rows only for the
  classes in which the program has a remote verb, the consent window topmost and shown without activation with
  Decline as the default and mirrored in T2. Settings keeps one group External control with the switch and the
  window's entry, nothing else of remote control. Cases W1 to W7 and R12 are owed by hand in both programs
  (FMSWIN-0387).

Conformance evidence is tracked in FMSWIN-0373: `go test -count=1 ./...` from `exchange-server/`,
`pwsh -NoProfile -File tools\Test-ExchangeConformance.ps1`, `pwsh -NoProfile -File tools\Run-AllTests.ps1`, and
cases R1a/R1b, R2 to R10a/R10b and R12 to R13 against a server that lists `command`. R11 belongs to the controller.
