# Exchange lab

Cross-device scenarios for every function of the exchange server (`DEVICE-EXCHANGE` and its family: `REMOTE-CONTROL`,
`CLIPBOARD-GUARD`, `LIVE-BROADCAST`, `ANYWHERE-ACCESS` and the rest), run on real PCs, a phone, a watch, emulators and a
browser, and judged by the laziest non-technical person who was told to use the whole program family. Ticket:
FMSWIN-0724 (the umbrella; its children carry each product's changes).

The lab only reads and drives: it changes no product, no wire format and no contract. What it finds becomes a ticket in
the project that owns the finding, or a proposal in the contract catalog.

## The nodes, by role

Addresses, logins and secrets never enter this folder or any tracked file. They live in the **local node map**,
`<lab>\nodes.json`, where `<lab>` is `-LabRoot`, else `FMS_EXCHANGE_LAB`, else `%LOCALAPPDATA%\SZA\ExchangeLab`.
[nodes.example.json](nodes.example.json) is the shape with placeholders; [nodes.schema.json](nodes.schema.json) the
schema. Secrets are files under `<lab>\secrets\`, named by the map and passed to tools on stdin.

| Node | Role |
| --- | --- |
| MARK | the development PC: builds, the disposable spare server, the emulators, the browser, the orchestrating session |
| W25 | the test host: the live exchange server, also a Windows client and a target |
| SZAMEDIA | a PC on the home network with the released build: the novice's "other computer"; its existing shares and folders are read-only to the lab |
| phone, watch | the physical Android phone and Wear OS watch, with the `.debug` builds beside the Play builds |
| avd-phone, avd-watch | emulator twins of the phone and watch, taken through device leases |
| browser | FMS_Web in a lab Chrome profile |

Accounts are `lab-*` only (`lab-main`, `lab-guest`, `lab-spare`). The owner's own account and devices are never
touched; a throwaway device made by a run is removed by the same run.

## Two control layers

- **Inner: the exchange itself.** The FMS_Web agent client (`agent-client/cli.js`: `enroll`, `status`, `targets`,
  `commands`, `run`, `mcp`) joins the lab account as a device of its own and drives every other device through its
  remote verbs and the `device *` verbs of `REMOTE-CONTROL` section 2.10. Every run therefore also exercises remote
  control. The lab runs it with `LOCALAPPDATA` set to `<lab>\agent-home`, so its identity never mixes with another.
- **Outer: independent of the exchange.** adb for Android (install, UI dump, screen capture, network switching), RDP by
  the owner for the bootstrap, SSH by key on W25 and SZAMEDIA ([Grant-LabSshKey.ps1](Grant-LabSshKey.ps1)), PowerShell and the
  browser's DevTools on MARK. It installs, upgrades, collects logs and recovers when the exchange itself is broken.

What cannot come through the exchange, by design (`REMOTE-CONTROL` rule 8), is the bootstrap of a node: install, join the
lab account, allow control. On a Windows node the outer layer does it by the Share Manager's and viewer's own local commands
([Invoke-LabWindowsNode.ps1](Invoke-LabWindowsNode.ps1), FMSWIN-0747, FMSWIN-0876); on the other nodes it is a person's hand.
[BOOTSTRAP.md](BOOTSTRAP.md) is the one-page memo.

## Files

| File | What it is |
| --- | --- |
| [programs.json](programs.json) | the programs of the family: platform, package, where their strings live, how each is controlled |
| [nodes.schema.json](nodes.schema.json), [nodes.example.json](nodes.example.json) | the node map's schema and its placeholder example |
| [scenario.schema.json](scenario.schema.json), `scenarios/F01..F15-*.json` | the scenario catalog, one file per function area |
| [lexicon/novice-words.json](lexicon/novice-words.json) | the words that frighten the novice, in 13 languages (hard and soft tiers) |
| [Test-ExchangeLab.ps1](Test-ExchangeLab.ps1) | the catalog check: schemas, references, every area covered, every cited contract item real, coverage counts |
| [Test-NoviceWords.ps1](Test-NoviceWords.ps1) | the lexicon: self-test, static census of string tables, live scan of a captured screen |
| [Test-ControlWindowWords.ps1](Test-ControlWindowWords.ps1) | the External control window speaks with the same words in every program: the word tables of REMOTE-CONTROL `WINDOW.md` section 6 against each program's string tables, by the roles in `programs.json` (`window`) |
| [Read-ControlWindow.ps1](Read-ControlWindow.ps1) | universal External control window reader (`lib/ControlWindowReader.ps1`, REMOTE-CONTROL cases W16-W17, `WINDOW.md` section 3), zero per-program branches: reads Windows UIA `AutomationId`, Android/Wear OS `uiautomator` `resource-id` and Web DOM `data-key`, validates structure and words, and compares readings (`-Compare`, `-SelfTest`) |
| [New-LabContent.ps1](New-LabContent.ps1) | the test content from a seed, with a SHA-256 manifest; `-Verify` checks a received copy |
| [Invoke-LabSmoke.ps1](Invoke-LabSmoke.ps1) | "the lab is alive": asks every expected External-control target of the lab account for its status, observes non-target `adb` nodes (such as the FastMediaSorter watch) through `adb`, and offers `-SelfTest` for offline fixture checks |
| [Invoke-LabWindowsNode.ps1](Invoke-LabWindowsNode.ps1) | a Windows node over SSH: `-SelfTest` (offline fixture check, under 1 s), `-Action Status`, `Install` (User or Server edition: preserves Server ARP components/tasks, refuses if User edition key exists, restarts remembered Share Manager `--tray` and viewer desktop sessions, prints before/after versions, service states and process start times), `Prepare` (the two switches and the sign-in for Share Manager and viewer via `-Program Auto|Both|ShareManager|Viewer`), `Grant`, `Command` |
| [Invoke-LabSpareServer.ps1](Invoke-LabSpareServer.ps1) | the disposable exchange server on the orchestrator (`<lab>\spare`, loopback only, an SSH tunnel to the lab PCs): registrations, deletions and resets run there, never on the live server; `-Action Start`, `Status`, `Server`, `Stop`, `Erase` |
| [Invoke-LabFaultFixture.ps1](Invoke-LabFaultFixture.ps1) | the disposable exchange fault fixture on the orchestrator (`<lab>\fault-fixture`, loopback exchange + HTTP control plane, optional SSH tunnel and `adb reverse`): arms directory push drops and reads last sent/dropped revisions for F2-02; `-Action Start`, `Status`, `DropPush`, `PushState`, `Reset`, `Stop` |
| [Invoke-LabDriveProbe.ps1](Invoke-LabDriveProbe.ps1) | `drive.appdata` only. `SelfTest` uses loopback. `CleanQueue` removes the probe's marked folders and packets sent by the lab device IDs in the private node map. It lists preserved folders. Live writes require an exact lab target. See [Drive setup and account limits](BOOTSTRAP.md#4-drive-scenarios-only-f13). |
| [Invoke-LabLinkShaper.ps1](Invoke-LabLinkShaper.ps1) | the loopback HTTP/CONNECT link shaper (`lib/link-shaper.mjs`) for F13-04 and F13-08: `-Action SelfTest`, `Start`, `Status`, `Arm`, `Stats`, `Events`, `Reset`, `Stop` |
| [Test-LabAccount.ps1](Test-LabAccount.ps1) | area F1 with a Windows PC as the invited device, on the disposable server: invitation, refusals, bad strings, password change, removal, deletion, a second account; `-Grant` puts the PC back into the lab account |
| [Test-LabReplay.ps1](Test-LabReplay.ps1) | F7-11 on a live target: doubled, late, early, moved and wrongly sealed requests (`lib/crafted-box.mjs`) never run; `-Restart` closes and starts the target in between |
| [Test-LabScheduleReplay.ps1](Test-LabScheduleReplay.ps1) | F8-03 sealed `schedule-request` replay with a chosen fixed `requestId`, envelope save/replay (`lib/schedule-box.mjs`), `-Restart`, ad-hoc `-Send`, and offline `-SelfTest` |
| [Grant-LabSshKey.ps1](Grant-LabSshKey.ps1) | run once by the owner, elevated, on W25: lets the orchestrator in by SSH key |
| `lib/` | shared helpers: lab root, node map, run folders, contract item index |

## The scenario catalog

One file per area F1..F15 (account and devices, directory, resources, clipboard, broadcasts, cast, remote control,
remote schedule, administration, notes, tickets, settings standard, Drive channel, sealing, the server itself; the table
is in the umbrella spec section 3.2). A scenario is the novice's **wish** first, then the **steps** each program
performs, each step marked `via`: `novice` (what the person does by hand), `remote` (through the inner layer), `outer`
(adb, SSH, RDP) or `observer` (a reading that changes nothing). Each scenario names:

- `worlds` - where the server lives for the novice: `a` invited to a server someone else runs, `c` no server (the
  Drive channel), `b` a server at home;
- `measures` - actions, screens, questions, technical words, waiting, delay, bytes, battery, failure wording;
- `failures` - the failure cases and what each must look like to the person;
- `proves` - the contract items it proves, as `CONTRACT:item` (`DEVICE-EXCHANGE:BZ`, `REMOTE-CONTROL:R10a`);
- `gaps` - what a product or contract lacks today for the scenario to run as written, `<project>: <gap>`; each becomes a
  child ticket.

`Test-ExchangeLab.ps1 -ShowUnproved` lists the contract items no scenario proves yet; `-ListItems` prints the item
index; `-MatrixOut <file>` writes the scenario-by-item matrix.

## Content

`New-LabContent.ps1 -Seed <n> -Profile small|full [-Out <dir>]` writes every kind into its own folder and a
`manifest.json` (path, kind, bytes, SHA-256, deterministic). The same seed gives the same bytes; the small profile takes
a few seconds, the full one makes the large cases (a 2 GiB + 1 byte file, 3000-file folders, longer video). Bounds come
from the contracts: the relay chunk payload of item U, the clipboard limit the lab sets on its spare account, the notes
clear-payload bound of item FH. A receiver checks its copy with
`New-LabContent.ps1 -Verify <received folder> -Manifest <manifest.json>`.

## Running

A lab run is the owner's standing named run: it starts on the owner's word, may build the `.debug` and local builds it
needs and runs as long as a scenario takes. One orchestrating session runs one scenario at a time; emulators and the
phone are leased (`sza:device-lease`). Every step writes its record into `<lab>\runs\<stamp>-<name>\` the moment it
happens, so a stopped run leaves its evidence.

1. Bootstrap the nodes ([BOOTSTRAP.md](BOOTSTRAP.md)) and fill `<lab>\nodes.json`.
2. `pwsh -NoProfile -File scripts\exchange-lab\Invoke-LabSmoke.ps1 -Enroll` - the agent joins the lab account and every
   node answers its status.
3. `New-LabContent.ps1` on MARK; the scenario copies what it needs onto the nodes through the outer layer.
4. Run the scenarios of one area; record the measures; capture each screen and run
   `Test-NoviceWords.ps1 -Live <dump> -Language <code>` on it.

## Guard rails

- Only `lab-*` accounts; never the owner's account, never the owner's devices.
- On every Windows node the lab writes only inside its lab folder and its own shares; existing shares and folders are
  read-only.
- Listening and elevation features stay off by default; the lab turns them on explicitly on lab nodes only.
- Screenshots and dumps may show owner data: they stay in `<lab>\runs\` and are never published.
- No run triggers a release, a tag, a store upload or a winget change.
- Before a clipboard step on a Windows node, `query session` there: an active remote desktop session usually shares its
  clipboard with the owner's PC, and `clipboard send` would send what the owner copied. Read back that the lab's own value is in
  the clipboard before the send, and never chain the send to a step that was not checked. A clipboard taken over by a
  session is COULD NOT VERIFY; take an emulator as the sender.
- The real phone and watch come first when the owner has handed them over. An emulator is taken only for what the real
  device must not or cannot do (a disposable account, erasing the program, the owner's own account in the way), and the
  report names that reason.
- A script for a node is copied as a file and started with `-File`. Never put `-EncodedCommand` on an ssh line: Microsoft
  Defender reports it as a severe threat and blocks the start, and the owner gets the alarm.

## Checks

| Command | Time | Verdict |
| --- | --- | --- |
| `Test-ExchangeLab.ps1` | about 1 s | catalog consistency and coverage |
| `Sync-ExchangeLabCatalog.ps1` | under 1 s (`-Check`) / ~2 s (`-SelfTest`) | syncs the 18 canonical files and `PROVENANCE.txt` to the contracts catalog using the version resolved from `test-lab/EXCHANGE-SCENARIOS.md` (`-Check` verifies 18/18 byte, provenance version heading, and SHA-256 parity; `-SelfTest` exercises mismatch and refresh on a scratch catalog) |
| `Test-NoviceWords.ps1 -SelfTest` | under 1 s | the lexicon against built-in samples |
| `Test-NoviceWords.ps1 -Static -Out <dir>` | about 45 s (every repository's string tables) | census; the baseline lives with the umbrella ticket's evidence |
| `Test-ControlWindowWords.ps1` | about 8 s (every repository's string tables) | which fixed words of the External control window are missing or differ, per program; `-Program <id,..>` for some, `-Out <file>` for JSON |
| `Read-ControlWindow.ps1 -SelfTest` | about 1 s | universal External control window reader across Windows UIA, Android/Wear OS XML, Web DOM, cross-program `-Compare`, negative defect checks and zero-branch guard |
| `New-LabContent.ps1 -Profile small` | about 3 s | content generated |
| `Invoke-LabSmoke.ps1` | under 1 s (`-SelfTest`), network-bound live | expected target selection (`-SelfTest`) and "the lab is alive" (live) |
| `Invoke-LabWindowsNode.ps1 -SelfTest` | under 1 s | offline fixture checks for Server/User install planning, ARP component/task forwarding, User-edition refusal, desktop session restore and before/after reporting |
| `Test-LabScheduleReplay.ps1 -SelfTest` | about 1 s | offline sealed `schedule-request` fixed `requestId`, pre/post-restart replay ring and script guards |

All follow the exit codes of `CHECK-VERDICT`: 0 PASS, 1 FAIL, 2 COULD NOT VERIFY.
