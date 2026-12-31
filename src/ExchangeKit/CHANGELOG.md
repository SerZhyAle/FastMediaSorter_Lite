# Sza.ExchangeKit changelog

## 26.1230.2059

- `RemoteControlPeerCopyStatusResult` reads the optional `currentFiles[]` member of a peer copy status page (`FMSWIN-1607`): `CurrentFiles` lists every file in transfer with `Path`, `BytesDone` and `BytesTotal`; `ReportsCurrentFiles` is False for an executor that omits the member, and the reader then falls back to `CurrentFile`.
- The member is an additive `REMOTE-CONTROL` proposal dated 2026-12-30, not yet accepted; the packages declare `DEVICE-EXCHANGE` 1.64 (item `KF` is a permitted wording only, no code, shape or vector change) and `REMOTE-CONTROL` 0.45. The outer package pins `Sza.ExchangeKit.Core` `[26.1230.2059]`.
- Both packages passed ApiCompat against `26.1230.1334`, the strict pack gate and the catalog vector replay (`DEVICE-EXCHANGE` 1.64: 469, `ANYWHERE-ACCESS` 1.1: 22, `REMOTE-CONTROL` 0.45: 103).

| Package | SHA-256 |
| --- | --- |
| `Sza.ExchangeKit.Core.26.1230.2059.nupkg` | `74574ed515b530bbd359470d7451ad0485c92562152796e19d4b458193330198` |
| `Sza.ExchangeKit.26.1230.2059.nupkg` | `ed5db5260dc88a04372072598e5ee845073d6f45c3eccaa6f32ab000f0234ab4` |

## 26.1230.1334

- Implements `DEVICE-EXCHANGE` 1.63 (section 82, items `KC` to `KE`) / `REMOTE-CONTROL` 0.45 (`C21` to `C23`, `R54` to `R56`, `FMSWIN-1592`):
  - Rule 1 (fresh identity on explicit re-join after removal/Undo/Unlink/`device-revoked`): retires `(deviceId, e2eKey, deviceToken)` via `ExchangeAccountStore.RetireDeviceId` / `ExchangeEntryStore.RememberRetiredDeviceId` and mints a fresh `(deviceId, e2eKey)` on explicit re-join while preserving password-change `signed-out`, first-time strict-mode link, and active Drive keys. Adds `ForceFreshDeviceId` on enroll requests and non-breaking `ExchangeConnectFlow.RunAsync`/`RunClassifiedAsync` overloads.
  - Rule 2 (safe strict-`localEpoch` tag-verified healing and OOB inviter lift): adds optional local-only `PendingEvictionDeviceIds` on `ExchangeCircleState` (non-breaking 10-param `TryCreate` overload, omitted from `circle-state.dat` when empty, set during concurrent tie-breaker adoption and cleared on follow-up rotation commit), `ExchangeCircleRotation.EvaluateDirectoryHeal`, `ExchangeCircleRotationProcessor.RefreshTrustedMembersAndHeal`, `LiftRemovedAndTrustMember`, `ExchangeSealedRecipients.AllowRejoined`, and `ExchangeControlSession.NotifyCircleMemberHealed`.
  - Rule 2 silent local handover (`C23`/`R56`): prioritizes `error: "removed"` over `not-ahead`, stops `ExchangeCircleLocalRepairPacer` permanently for that circle on `error: "removed"` (`StoppedForRemoved` / `IsStoppedForRemoved`), retires local identity, and surfaces `ShowRelinkNote`.
- Replays `vectors/circle-v1/08-rejoin-after-removal.json` (`C21`, `C22`, `C23`) and declares `DEVICE-EXCHANGE` 1.63 and `REMOTE-CONTROL` 0.45.
- Both packages passed ApiCompat against `26.1230.1050`, strict pack gate, and catalog vector replay (`DEVICE-EXCHANGE` 1.63: 469, `ANYWHERE-ACCESS` 1.1: 22, `REMOTE-CONTROL` 0.45: 103).

| Local package in `dist/nuget/` | SHA-256 |
| --- | --- |
| `Sza.ExchangeKit.Core.26.1230.1334.nupkg` | `6aea1021ea2b422ff28495d222d4df7b4b891208ad66b31d2c01e3f242ca53a6` |
| `Sza.ExchangeKit.26.1230.1334.nupkg` | `abc63c450770622fe90a1354e4a08fecee51c853072616d8ed6921a34a62e189` |

## 26.1230.1050

- Vendors a new `fms-share-worker.exe` (SHA-256 `a610c5e68077d1c54f4457d8b557d0bda4d92c41efb6ba0aecb69ffb9cd643d1`, `fms_companion:S0009`, `FMSWIN-1562`): the worker now applies the modified time a client sends over SFTP (`SETSTAT` with `ACMODTIME`), also while the file is still open, and keeps it across the rename from a temporary name. Earlier workers answered success and ignored it, so every uploaded file carried the time of the copy. The served root's read-only and blocked-path rules apply to the date as to any other write. No change on the pipe.
- `Sza.ExchangeKit.Core` carries the source changes made since `26.1230.354`:
  - the follow-up circle rotation after a concurrent removal stops while this device is behind (`FMSWIN-1559`);
  - same-PC join matches an existing entry by key pin and plans join, replace or keep, and can ask whether any handover pipe listens (`FMSWIN-1580`);
  - a stored list of known circle members for the added-device notice (`FMSWIN-1563`), and connection diagnosis wording per IP family (`FMSWIN-1567`). Both are internal to the hosts in this repository.
- Both packages declare `DEVICE-EXCHANGE` 1.62. The outer package pins `Sza.ExchangeKit.Core` `[26.1230.1050]`.
- `Test-ExchangeKitWorkerProtection.ps1` sends a date over real SFTP and reads it back; the worker of `26.1229.2123` fails that check.
- Both packages passed ApiCompat (Core against `26.1230.354`, outer against `26.1229.2123`), the strict pack gate and the catalog vector replay (`DEVICE-EXCHANGE` 1.62: 452, `ANYWHERE-ACCESS` 1.1: 22, `REMOTE-CONTROL` 0.43: 86).

| Local package in `dist/nuget/` | SHA-256 |
| --- | --- |
| `Sza.ExchangeKit.Core.26.1230.1050.nupkg` | `84da2a1bf54b82d3c7192f1ebd74a01f62ac5811d2f7bd17711e3ba7bc9609e0` |
| `Sza.ExchangeKit.26.1230.1050.nupkg` | `376cc39de80bed6abc40991622f7435ffee2fdfcf21ae7e4ebe732d0e615399b` |

## Core 26.1230.0354

- Fixes four same-PC local circle handover gaps in `src/Exchange/ExchangeCircleLocalHandover.vb` (`FMSWIN-1524`, reported in `streams-win:STRWIN-0758`) with pipe name, frames, caller check, and time limits unchanged:
  - `ExchangeCircleLocalHandoverServer.HandleLocalJoin` now refuses devices listed in `circleState.RemovedDeviceIds` with `removed` for ordinary local joins too (not only repair requests), before loading own key or pinning.
  - `ExchangeCircleLocalHandoverClient.VerifyAndCommitLocalJoin` rejects empty `ownDeviceId` alongside the existing `reply.Scope` mismatch check before pinning or persisting circle state.
  - Adds `ExchangeCircleLocalHandoverClient.TryValidateEnrollInfo` (validating endpoint, canonical fingerprint or empty, login via `ExchangeConnectionString.Build`, and pairing code via `ExchangeLinkString.IsValidPairingCode`), enforces strict string JSON typing for `fingerprint`, and catches `InvalidOperationException` on lone UTF-16 surrogates as `Malformed` in `RequestEnrollInfoAsync`.
  - `ExchangeCircleLocalHandoverServer.AcceptLoopAsync` retries `CreateInstance(False)` with bounded exponential backoff (`50 ms` to `1000 ms`, max `25` retries) on `IOException`, logs retry/recovery/stop transitions, and exposes `Friend AcceptLoopStopped` when the accept loop exits.
- Outer `Sza.ExchangeKit` remains at `26.1229.2123` (matching `FMSWIN-1479`/`FMSWIN-1480`). `streams-win` can pin `Sza.ExchangeKit.Core` `[26.1230.354]` and drop its two host checks.

| Local package in `dist/nuget/` | SHA-256 |
| --- | --- |
| `Sza.ExchangeKit.Core.26.1230.354.nupkg` | `40a5f5542f2e8d8a3e3e419138b7764f72ea0bb12d04bb24aea104907c83df7a` |

## 26.1229.2123

- Hardens direct peer-to-peer SFTP copy (`FMSWIN-1504` umbrella audit remediation, `REMOTE-CONTROL` 0.38 rule 38, `DEVICE-EXCHANGE` 1.54 item `JU`, `SHARE-SESSION` 1.4 rules 6-10):
  - Rejects drive-relative/colon (`C:version.dll`, ADS), trailing dot/space, and dot-only segments (`...`, `.. `, `. `) in `RemoteControlPeerCopyValidation.IsValidItemName` and `IsValidRelativePath` (plus Windows reserved device names in Share Manager local confinement).
  - Status poll failures (`timeout`, `unavailable`, `not-found`, `busy`, or failed subsequent pages in `CollectStatusAsync`) now classify as `SurfaceError` rather than `FallbackToRelayed`, preserving partial progress so controllers never launch duplicate relayed copies beside a running job.
  - Adds status-bound Move verification overloads (`FilterDeletableItems` / `DeleteVerifiedSourceItemsAsync` taking `status` and `expectedJobId`) requiring a complete terminal status matching `jobId` with no `failures[]` entry or conflicting `verified: false` record for the item (existing overloads preserved for binary compatibility; `FilterDeletableItems` now also excludes items with conflicting unverified records).
  - Updates `ExchangeCommandTarget.OnDirectoryChanged` to refresh `_latestChannel` so active `ExchangeCommandPermissionWatch` instances observe trusted-key changes after an exchange-session reconnect.
- Outer package pins `Sza.ExchangeKit.Core` `[26.1229.2123]`. Both packages passed ApiCompat against `26.1229.2000`, strict pack gates, and catalog vector replay (`DEVICE-EXCHANGE` 1.58: 452, `ANYWHERE-ACCESS` 1.1: 22, `REMOTE-CONTROL` 0.41: 86).

| Local package in `dist/nuget/` | SHA-256 |
| --- | --- |
| `Sza.ExchangeKit.Core.26.1229.2123.nupkg` | `ed8f6432c82af3386d42243ab03e58cfbed5ba78256b4955914f9b62d9be7480` |
| `Sza.ExchangeKit.26.1229.2123.nupkg` | `adcfc14e8a3a7a8c0fe202f61d2f8754a979f0356f0afa605e28696577c7cf58` |

## 26.1229.2000

- Completes `DEVICE-EXCHANGE` 1.57 section 79 items `JW` to `JZ` (`C17` to `C20`) and `REMOTE-CONTROL` 0.41 (`R50` to `R53`) across the shared kit and Windows hosts (`FMSWIN-1544`, consolidating `FMSWIN-1532`/`1533`/`1543`):
  - `UndoLocalJoinAsync` checks `CheckFallenOut` while behind and revokes without rotating, emitting `circle-box-put`, or bumping the epoch (`JX`, `C19`, `R52`).
  - Added additive `Rotated` on `ExchangeCircleLocalUndoResult` and `ExchangeKitCircleRotationResult` (defaulting to `outcome = Ok` on `Friend Sub New` for binary/source compatibility), propagated through `UndoLocalCircleJoinAsync`, behind revoke-only `RemoveCircleMemberAsync` calls, and Viewer CLI `exchange device-remove`.
  - Carries `FMSWIN-1533` (`JY` / `C18` / `R51` directory-confirmed highest-epoch multi-pipe local handover selection) and `FMSWIN-1543` (`JZ` / `C20` / `R53` client-side `InOwnCircleWithoutCapability` and returning `circle-v1` re-declaration), with all three sections of `07-behind-and-handover.json` (`behind.cases`, `handover.orders`, `olderBuildEnroll`) replayed in `Test-ExchangeKitVectors.ps1`.
- Both packages declare `DEVICE-EXCHANGE` 1.58 (current catalog version; additive MINOR item `KA` `broadcast-listeners` is not asked by the kit yet and nothing is owed until a producer asks) and `REMOTE-CONTROL` 0.41; outer pins `Sza.ExchangeKit.Core` `[26.1229.2000]`. Strict pack gates, packaged vector replay, and `26.1229.1650` -> `26.1229.2000` sample swap passed.

| Local package in `dist/nuget/` | SHA-256 |
| --- | --- |
| `Sza.ExchangeKit.Core.26.1229.2000.nupkg` | `9c60c91d428f70c558ff81fc44ae174e9fad06a1edfdae514185ba94c251957c` |
| `Sza.ExchangeKit.26.1229.2000.nupkg` | `68fa2dbafb272439c36195accb0a6896e490ca8507acdb9c522776cfadd2013a` |

## 26.1229.1650

The kit detects a higher epoch even when peers still verify each other at the old epoch. It offers relinking and refuses to issue a fresh invitation while behind (DEVICE-EXCHANGE 1.57 JW/JX, FMSWIN-1545, FMSWIN-1546). Both packages declare REMOTE-CONTROL 0.41. The outer package pins Core [26.1229.1650]. FMSWIN-1547 verified all six behind cases in vector 07 and the binary swap from 26.1229.1005. Sibling handover selection is tracked in FMSWIN-1533.

| Local package in `dist/nuget/` | SHA-256 |
| --- | --- |
| `Sza.ExchangeKit.Core.26.1229.1650.nupkg` | `325871dc2d86de7505bb9341ed6383096575ee0d44596a340584650ad81299d2` |
| `Sza.ExchangeKit.26.1229.1650.nupkg` | `389737361aec60031905d977ccfa295fa62943f901f7d62d56068cfd0851a17d` |

## 26.1229.1005

- Implements `DEVICE-EXCHANGE` 1.54 section 77 item `JU`, `REMOTE-CONTROL` 0.38 section 2.19 rule 38 (`R46`-`R49`), `SHARE-SESSION` 1.4 rule 10, and `APP-COMMANDS` 0.17 section 21 item `AQ` (`canon:CANONR-1437`, `FMSWIN-1504` / `FMSWIN-1512`..`1514`): direct peer-to-peer SFTP copy commanded by a third device.
- `Sza.ExchangeKit.Core` `26.1229.1005` (multi-targeted `net48;net8.0-windows;net10.0-windows`): adds remote-only string-array argument descriptors and strict parsing, the 13 `RemoteControlPeerCopyReasons` tokens and 3 verb constants, additive `ItemKind` on `RemoteControlOfferedArg` (preserving the 6-parameter constructor for binary compatibility), out-of-band queue bypass (`share peer-copy-status` / `share peer-copy-cancel`) and live `ExchangeCommandPermissionWatch` / `IRemoteControlContextAwareRunner` seam in `ExchangeCommandTarget`, and the typed `RemoteControlPeerCopyClient` / `RemoteControlPeerCopyMoveHelper` helper for `filedo:FILEDO-1929`.
- `Sza.ExchangeKit` `26.1229.1005` (pinning `Sza.ExchangeKit.Core` `[26.1229.1005]`): adds public peer-copy facade (`ExchangeKitPeerCopy.vb`) and `ExchangeKitCommandArg.ItemKind`, paired with Share Manager `cliVersion` `1.37` (`share peer-copy-start`, `share peer-copy-status`, `share peer-copy-cancel`), 13-language T3/argument titles, bounded `SharePeerCopyJobs` wiring, and `R46`-`R49` conformance tests.
- Backward-compatible additive minor; zero exchange-server changes, zero `schemaVersion` changes, and zero section 7.10 refusal changes.

## 26.1229.0839

- Implements `DEVICE-EXCHANGE` 1.55 section 78 item `JV` (`canon:CANONR-1438` / `FMSWIN-1505`) optional non-secret `drive` metadata on `sftp-share` resource records (`letter`, `volumeLabel`, `driveType`, `freeBytes`, `totalBytes`).
- `Sza.ExchangeKit.Core` `26.1229.0839`: adds `ExchangeResourceDrive` (canonical `"A"`..`"Z"` letter normalization, trimmed/control-stripped 64-char `volumeLabel` with surrogate-safe clipping, closed 6-token `driveType` enum degrading unknown values to `"other"`, non-negative int64 bounds with clamping, lone-surrogate safety, `NonSpaceEquals`, `SpaceChangeThreshold`, and 300 s `ShouldRepublishSpaceOnly` hysteresis), adds `ExchangeResourceRecord.Drive` / `IsDrive`, reads `drive` in `ExchangeRecordReader.TryReadResource` (kept by `WithoutSecrets`), and adds optional `drive` to `ExchangeResourceRecordBuilder.TryBuild` (omitted for single shared folders and legacy callers).
- `Sza.ExchangeKit` `26.1229.0839` (pinning `Sza.ExchangeKit.Core` `[26.1229.839]`): exposes public `ExchangeKitResourceDrive`, `ExchangeKitResource.Drive` / `IsDrive`, and `ExchangeKitPublishRequest.Drive`, forwarding drive metadata through both initial publish and reconnect/recipient-set republishes while keeping sealed-only access.
- Both packages declare `DEVICE-EXCHANGE` 1.55 and `REMOTE-CONTROL` 0.38; backward-compatible additive MINOR with no `schemaVersion` or section 7.10 reason changes.

## Core 26.1229.0154

- `Sza.ExchangeKit.Core` `26.1229.0154`: `ExchangeCircleRecord.TryRead` now returns `False` without throwing on lone UTF-16 surrogate escapes and rejects `v != 1`, `epoch < 1`, and non-canonical or wrong-length base64url `id`/`tag`; `ExchangeCircleBoxes` payload parsers (`TryParseJoinPayload`, `TryParseSecretPayload`) return `False` without throwing on lone surrogates; `ExchangeCircleCrypto.TryComputeBoxHash` enforces `box.Version = ExchangeSealedBox.CurrentVersion` (`1`) (`FMSWIN-1480`).
- Confirmed against `DEVICE-EXCHANGE` section 67: `"proof": null` is rejected for all join methods (`watch`/`local` must omit `proof`) and `issuedAt` rejects non-`Z` UTC offsets.
- Public API and friend entries (including the four Streams_Player ones) are unchanged; outer `Sza.ExchangeKit` stays at `26.1228.1943` pinning Core `[26.1228.1943]`.

## Core 26.1229.0141

- `Sza.ExchangeKit.Core` `26.1229.0141`: `ExchangeSealedBox.TryRead` and `ExchangeSealedBox.TryParse` now return `False` without throwing on strings containing lone UTF-16 surrogates, and reject boxes with an empty `from` or any key entry with an empty `to` (`FMSWIN-1479`).
- Public API and friend entries (including the four Streams_Player ones) are unchanged; outer `Sza.ExchangeKit` stays at `26.1228.1943` pinning Core `[26.1228.1943]`.
- The package declares `DEVICE-EXCHANGE` 1.52 and `REMOTE-CONTROL` 0.36, the current catalog versions; no wire shape changes.

## Core 26.1229.0042

- `Sza.ExchangeKit.Core` `26.1229.0042`: `QrCodeMatrix` now encodes QR versions 1..40 (was 1..20) at L/M/Q/H, up to 2953 bytes at Low. Output for payloads that fit versions 1..20 is identical (`FMSWIN-1471`).
- **`QrCodeMatrix.MaxVersion` is a public constant and changes from 20 to 40.** Consumers compile its value in: rebuild against this version to see 40.
- Friend entries, including the four Streams_Player ones, are unchanged. Outer `Sza.ExchangeKit` is not repacked and stays at `26.1228.1943`, pinning Core `[26.1228.1943]`; a host that uses both keeps that pair.
- The package declares `DEVICE-EXCHANGE` 1.52 and `REMOTE-CONTROL` 0.36, the current catalog versions; this ticket changes no wire shape.

## 26.1228.1943

- `Sza.ExchangeKit.Core` `26.1228.1943` grants staged `InternalsVisibleTo` access to `StreamsPlayer.Core`, `StreamsPlayer`, `StreamsPlayer.Core.Tests` and `StreamsPlayer.Exchange.Tests` on all three TFMs, keeping every earlier friend entry and the public API (`FMSWIN-1436`).
- Repacked matching outer `Sza.ExchangeKit` `26.1228.1943` pinning `Sza.ExchangeKit.Core` `[26.1228.1943]`; updated the `tests/ExchangeKit.SampleHost` pin.
- Both packages declare `DEVICE-EXCHANGE` 1.50, the current catalog version. The optional `haltReason` and `reason` members of item `JJ` are accepted and ignored by the remote schedule requester; they are not exposed yet. Both also declare `REMOTE-CONTROL` 0.34, a clarification with no wire change.
- Both packages carry the current `src/Exchange` source. Packages `26.1227.1815`, `26.1228.1112` and `26.1228.1204` remain immutable.

## 26.1228.1204

- `Sza.ExchangeKit.Core` `26.1228.1204` grants staged `InternalsVisibleTo` access to `CyrFlip`, `CyrFlip_x86`, `CyrFlip.Tests`, and `CyrFlip.Modern.Tests` across all three TFMs (`net48`, `net8.0-windows`, `net10.0-windows`) so CyrFlip can adopt the shared `Exchange*` protocol, crypto, TLS, trust, sealed-box, device-key, circle, clipboard, and command types while preserving the `Friend` boundary and public API compatibility (`FMSWIN-1437`).
- Repacked matching outer `Sza.ExchangeKit` `26.1228.1204` pinning `Sza.ExchangeKit.Core` `[26.1228.1204]` with all `ExportedType` forwarders preserved, so `Sza.ScheduledKit` consumers coexist cleanly without Core version conflicts (`FMSWIN-1437`); updated `tests/ExchangeKit.SampleHost` pin to `26.1228.1204`.
- Prior packages `Sza.ExchangeKit.Core` `26.1227.1815` and `Sza.ExchangeKit` `26.1228.1112` remain immutable; ApiCompat and sample-consumer binary swap pass against both baselines.

## 26.1228.1112

- First layered `Sza.ExchangeKit` release depending on exact `Sza.ExchangeKit.Core` (`[26.1227.1815]`, `net48;net8.0-windows;net10.0-windows`, WinForms-free, QR-decoder-free, worker-free) with `CoreTypeForwards.vb` + build-time `EmitTypeForwards.targets` (build-only MIT `Mono.Cecil`, excluded from package outputs and `.nuspec`) emitting ECMA-335 `ExportedType` forwarders for all 101 moved public top-level types to preserve exact CLR type identity and binary compatibility (`FMSWIN-1357`).
- Added `scripts/Pack-ExchangeKitCore.ps1` (verifies `lib/net48/`, `lib/net8.0-windows*/`, `lib/net10.0-windows*/`, `LICENSE.txt`, `sza-library.json`, zero WinForms/WPF, zero `ZXing.Net`, zero `fms-share-worker.exe`/`buildTransitive`, strict `pack-gate.ps1` when canon env vars/`-VectorResults`/`-RequireGate` are set, CI-safe fallback otherwise, and `KitPackImmutability.ps1` + `.sha256` + version-scoped cache bust).
- Updated `scripts/Pack-ExchangeKit.ps1` to require packed `Sza.ExchangeKit.Core`, verify its dependency pin in `.nuspec`, reject bundled `Sza.ExchangeKit.Core.dll` inside outer `lib/`, preserve `fms-share-worker.exe` + `.sha256` + `buildTransitive/Sza.ExchangeKit.targets`, and declare live catalog versions (`DEVICE-EXCHANGE` 1.49, `REMOTE-CONTROL` 0.33, `ANYWHERE-ACCESS` 1.1, `BROADCAST-RESOURCE` 1.1, `WORKER-IPC` 0.21, `WORKER-LAUNCH` 1.2).
- Updated `scripts/Test-ExchangeKitVectors.ps1` to load `Sza.ExchangeKit.Core.dll` directly (or paired with outer `Sza.ExchangeKit.nupkg`), align live catalog versions, replay all 8 `DEVICE-EXCHANGE` corpora (`connection-string-v1`, `circle-v1`, `e2e-v1`, `drive-packets-v1`, `records-v1`, `server-records-v1`, `server-frames-v2`, `protection-v1`), `ANYWHERE-ACCESS` (`descriptor-v2`), and `REMOTE-CONTROL` (`circle-v1`), and report `BROADCAST-RESOURCE`, `WORKER-IPC`, and `WORKER-LAUNCH` (plus `REMOTE-CONTROL` command frames note) honestly as `NO_VECTORS`.
- Updated `scripts/Run-ExchangeKitSampleSwap.ps1` for layered binary swap (`Sza.ExchangeKit.dll`, `Sza.ExchangeKit.Core.dll`, `Sza.AtomicFile.dll`, and `.deps.json` registration) against prior releases (`0.15.0` and `26.1227.1621`); updated `tests/ExchangeKit.SampleHost/ExchangeKit.SampleHost.vbproj` pin to `26.1228.1112`.
- Backward compatibility: existing accounts, device tokens, device keys, and TOFU trust pins remain unchanged (re-verified through `tests/Lite.Tests/TestData/exchangekit-compat-fixtures/` from `FMSWIN-1393`, `.NET` SDK package validation, and sample-consumer binary swap).
- Consumer-side `ExchangeKitResource.RecycleBin` (backed by `ExchangeResourceRecord.RecycleBin` and `ExchangeResourceRecordBuilder.TryBuild(..., recycleBin)` in `Sza.ExchangeKit.Core`) implements `DEVICE-EXCHANGE` 1.49 section 73 item `JI` (`FMSWIN-1338`).
- `Sza.ExchangeKit.Core` adds pure-managed MIT `QrCodeMatrix` / `QrErrorCorrectionLevel` (ISO/IEC 18004 Model 2 byte mode, Versions 1..20, ECC L/M/Q/H, quiet-zone and ASCII helpers, zero external dependencies; ported from canon `PQShell.Modern` under `CANONR-1251` / `FMSWIN-1356`). Zero overlap conflict with archived `FMSWIN-1269` (deferred 2026-12-26 under owner licence ruling; `CANONR-1160`): PNG/bitmap adapters and QR decoding stay outside Core.
- `Sza.ExchangeKit.Core` adds `BROADCAST-RESOURCE` 1.1 v1 model and strict validator (`BroadcastResourceStatus`, `BroadcastResourceRead`, `BroadcastAccessPath`, `BroadcastResource`, `BroadcastResourceReader`) using `System.Text.Json` with zero new dependencies (`FMSWIN-1356`). `BROADCAST-RESOURCE 1.1` is declared in `sza-library.json` for both `Sza.ExchangeKit.Core` and `Sza.ExchangeKit` (`FMSWIN-1357`).
- `ExchangeKitPublisher` emits `"recycleBin":true` on published `sftp-share` records only when `Status.RecycleDeleteSupported` and `ExchangeKitServedRoot.RecycleBin` are both `True`, and omits it otherwise (byte-identical for older producers).
- Consumers read absent, `false`, or non-boolean `recycleBin` safely as `False` (keep permanent-delete confirmation wording); `True` means deletes move files to the producer's Recycle Bin and refuse items the bin cannot take.
- Host capability check before serving a drive root (for example `C:\`) or any folder holding a secret store: verify `Status.BlockedPathsSupported` is `True`, and trust `ExchangeKitServedRoot.RecycleBin` only when `Status.RecycleDeleteSupported` is `True`.
- The blocked list belongs to one request (`WORKER-IPC` 0.21 item B): every `SetSharedFolders` call replaces it, and a call without `blockedPaths` leaves nothing blocked. A host that protects paths passes the whole list on every call. `scripts/Test-ExchangeKitWorkerProtection.ps1` proves this and the refusals on the packed worker.

## 0.15.0

- Vendored share worker updated to `fms_companion:S0008` (`WORKER-IPC` 0.21, `payload/companion/fms-share-worker.exe`, SHA-256 `9b7c6f9085c5776037666802973aa0cdef8a787b455b9bca3b9dddfd7e2dc7ca`) with host `blockedPaths` enforcement and Recycle Bin deletion (`FMSWIN-1338`).
- Additive `ExchangeKitShareWorker.SetSharedFolders(folders, blockedPaths, Optional timeoutMs)` overload (`WORKER-IPC` 0.21 item B):
  - Calls without `blockedPaths` (or passing `Nothing`) omit the member and stay byte-identical on the wire. The worker reads an absent member as an empty list, so such a call also clears the list of an earlier one.
  - Passing an empty sequence sends `"blockedPaths":[]`, with the same effect; a relative entry is refused by the worker with `Ok = False` and changes nothing.
- How a host verifies both worker abilities before serving a drive root or wording a delete prompt:
  - Call `EnsureRunning()` or `TryStatus(...)` and read `ExchangeKitWorkerAnswer.Status.BlockedPathsSupported` and `Status.RecycleDeleteSupported`. Both default to `False` when absent (older worker).
  - A host must refuse to serve a drive root (for example `C:\`) or any folder holding a secret store when `Status.BlockedPathsSupported` is `False` (an older worker ignores `blockedPaths`).
  - Read `ExchangeKitServedRoot.RecycleBin` only when `Status.RecycleDeleteSupported` is `True`; when either is `False`, deletes are permanent. Under a root reporting `RecycleBin = True`, files that the Recycle Bin cannot take are refused rather than deleted permanently.
- Consumer-side `ExchangeKitResource` does not yet carry `recycleBin`: `DEVICE-EXCHANGE` 1.47 section 6.2 defines no record member for it (amendment requested before adding the wire member).
- Additive minor release: 0.10.0-0.14.0 hosts compile and bind unchanged.

## 0.14.0

- Default device names follow `DEVICE-EXCHANGE` 1.44 section 68 item `JA` (rules `DN-1`, `DN-2`, `DN-4`, `DN-5`, `FMSWIN-1381`):
  - Added `ExchangeDeviceDescription.DefaultName(host, shortName)` and `DefaultShortNameForProduct(product)` (host-first clipping to 64 characters without splitting a UTF-16 surrogate pair, whitespace collapse, control-char stripping, `"Windows PC"` fallback, and case-insensitive duplicate-suffix prevention).
  - `ExchangeConsumer.DefaultDeviceName` derives the untranslated DN-1 short name from the host's `product` value (`fms-windows` -> `FMS Viewer`, `streamsplayer-windows` -> `STREAMS Player`, `cyrflip-windows` -> `CyrFlip`, `filedo-windows` -> `FileDO`; unknown products keep the normalized host without a bogus suffix).
  - Re-enrolling an existing entry with an empty `deviceName` preserves the stored `entry.DeviceName` (`DN-5`), and explicit user-entered names stay verbatim after trim/strip/clip (`DN-4`).
  - No public surface break; existing hosts compile unchanged.

## 0.13.0

- Mixed-account retained peers keep targeted files, sealed clipboard, and outbound commands in `personal` mode (`DEVICE-EXCHANGE` 1.47 section 71 item `JH`, `REMOTE-CONTROL` 0.32 rule 35 / case `R30`, `FMSWIN-1375`):
  - Pre-`circle-v1` peers pinned before linking stay eligible for `SendFilesAsync`, `ReceiveFilesAsync`, `SendClipboard*Async`, `GetClipboardAsync`, `ListCommandTargetsAsync`, `GetRemoteCommandsAsync`, `RunCommandAsync`, and `command-result` opening; incoming commands from retained peers remain judged under `strict` rules.
  - Post-link, revoked, removed, key-changed, and unverified `circle-v1` non-members are excluded from all three channels; unpinned non-members are marked `E2eMissing` rather than `Ready`, and `ExchangeSessionCommandChannel.TrustedKeyOf` no longer accepts unpinned pre-`circle-v1` peers.
  - `ExchangeKitDevice.CanReceiveFiles` returned by `ListDevicesAsync` now checks the same key eligibility as `SendFilesAsync` so targets refused as `TargetNotEligible` are never advertised.
  - `TrustedKeyOf`, `Recipients` (personal base offering), `circle-*` boxes, tickets, and schedule channels remain strictly circle-member-only.
  - Additive: existing hosts compile unchanged.

## 0.12.0

- `ExchangeKitListenerOptions.StrictListeningOn` (REMOTE-CONTROL rules 8 and 32, FMSWIN-1374): the host's live strict listening switch. While it answers False, stored grants open nothing and only verified Personal circle members are served; other devices are answered `not-permitted`, with no prompt and no replay-ring entry. `command-v1` stays declared while the listener runs.
  - Additive: without it the switch reads True, as in 0.11.0.

## 0.11.0

- Per-entry target access mode (REMOTE-CONTROL 0.29 rules 32 and 35, FMSWIN-1337): `ExchangeKitAccessMode`, `ExchangeKitClient.GetAccessMode(entryId)` and `SetAccessMode(entryId, mode)`. Local only.
  - A new link (creating or joining a circle) stores `Personal`. Without a stored value the mode is `Strict`, which is what 0.10.0 did: its sessions never reached personal mode, linked or not. A host linked under 0.10.0 stays strict until it calls `SetAccessMode`.
  - `Strict` on a linked device judges commands by the stored grants and consent, lists every command target, and seals to every device of the account, as before the link. Stored grants are not touched.
  - `Personal` limits sealed recipients and command targets to verified circle members.
  - Additive: existing hosts compile unchanged.

## 0.10.0

- Personal access circle (`circle-v1`, DEVICE-EXCHANGE 1.43 section 67 items IS-IZ, FMSWIN-1289):
  - Same-machine same-user Windows named pipe handover (`ExchangeCircleLocalHandover.vb`, CurrentUser DACL, peer PID same-user and same-session check, `method: "local"` with `proof` omitted, Undo rotates secret and revokes self).
  - Unified "My devices" read model (`ExchangeKitMyDevice`, `ExchangeKitMyDeviceStatus`, `ListMyDevicesAsync`) distinguishing `ThisDevice`, `LinkedMember`, `UnlinkedAccountDevice` (server-added devices are never listed as linked or sealed to), `UpdateNeeded` (pre-circle-v1 peers), and `KeyChanged`.
  - Host methods: `GetCircleStatus`, `CircleStateChanged`, `EnsureCircleAsync`, `CreateCircleLinkAsync`, `JoinCircleByLinkAsync` (zero password typed), `StartCircleSasApproverAsync`, `StartCircleSasJoinAsync`, `StartLocalHandoverServerAsync`, `JoinCircleLocalAsync`, `UndoLocalCircleJoinAsync`, `RemoveCircleMemberAsync`, `GetCircleSealRecipientsAsync`, and `ChangePasswordAsync(..., keepDevices:=...)`.
  - Circle-member filtering hooks for `sealedAccess`, folder republishing on rotation/pickup, and remote command target/grant evaluation (strict mode preserved unchanged when no circle state is stored).
  - Additive: existing hosts keep working unchanged.
- Public CLI sign-in, pairing-code enrollment, registration, password-policy, and entry metadata API (FMSWIN-1295):
  - `ExchangeKitEntry.Server` and `ExchangeKitEntry.Login`.
  - `ExchangeKitSignInInput`: `Login`, `Fingerprint`, `HasInvitation`, `FromServer`, `WithFingerprint`, `IsValidServerAddress`, `IsValidFingerprint`, `CheckRegistrationPassword`, `IsValidRegistrationPassword`, and `ExchangeKitPasswordIssue`.
  - `ExchangeKitClient`: `SignInWithPairingCodeAsync`, `RegisterAsync` (with `ExchangeKitHost.CanRegister` defaulting to `True`), and guaranteed `SeenFingerprint` reporting on both `PinMismatch` and `TrustDeclined`.
  - Additive: source- and binary-compatible with 0.9.0.

## 0.9.0

- Public session-hold API for signed-in package hosts (`ExchangeKitConnectionHold.vb`, FMSWIN-1284):
  - `ExchangeKitClient.HoldConnectionAsync(entryId, ct)` returns an `ExchangeKitConnectionHold` (`EntryId`, `IsHeld`, `StopAsync`, `DisposeAsync`, `Dispose`) that holds a shared session lease without modifying `_commandSwitch`, declaring `command-v1`, or touching folder publishing.
  - While held, concurrent calls (`ListDevicesAsync`, `ReceiveFilesAsync`, `StartListeningAsync`, `PublishFolderAsync`, etc.) share the same control stream; `FilesArriving` and `ConnectionStateChanged` (including `session-replaced`) fire on it; releasing the last lease sends `bye` and closes the stream cleanly.
  - Additive: existing hosts keep working unchanged.

## 0.8.1

- `UnpublishAsync` withdraws a resource published by an earlier run of the host (FMSWIN-1229): it connects and sends `unpublish` instead of answering `Unpublished` with nothing sent.
- `UnpublishAllAsync` also withdraws the resources the server still lists for this device.
- Both answer `Offline` or `SignInAgain` when the server was not told; the host keeps the id and calls again.

## 0.8.0

- Public, read-only connection state per signed-in entry (`ExchangeKitConnectionState.vb`, FMSWIN-1211, DEVICE-EXCHANGE 1.41 item IK):
  - `ExchangeKitConnectionState` enum (`NotConfigured`, `Connecting`, `Online`, `Reconnecting`, `SignInAgain`, `PinMismatch`, `UpdateNeeded`, `Defect`, `Stopped`), `ExchangeKitConnectionStatus` (`EntryId`, `State`, `ReasonCode`), and `ExchangeKitConnectionStateChangedEventArgs`.
  - `ExchangeKitClient.GetConnectionState(entryId)` (dormant read, no network call) and `ExchangeKitClient.ConnectionStateChanged` event reporting transitions into and out of `session-replaced` and other state or reason changes.
  - Additive: existing hosts keep working unchanged.

## 0.7.0

- Public resource-producer surface for a host's own share worker (`ExchangeKitPublish.vb`, FMSWIN-0957, DEVICE-EXCHANGE sections 3, 6, 7.5, 14.5, 17 and 27):
  - `ExchangeKitClient.PublishFolderAsync`, `ListPublished`, `UnpublishAsync` and `UnpublishAllAsync` with typed outcomes (`ExchangeKitPublishOutcome`, `ExchangeKitPublishResult`, `ExchangeKitPublishedResource`, `ExchangeKitPublishRequest`).
  - Sealed-only `sealedAccess` publication (items DI, DP - never in clear), automatic republish after every `welcome` (items G, H, K) and on recipient-set changes (`Sealed.Changed`), and incoming `open` tunnel splicing to the host worker's loopback listener (16 per resource, 5 s dial).
  - `ExchangeKitShareWorker`: WORKER-IPC 0.20 schema-3 PIN support (`ExchangeKitSharedFolder.AccessPin`, `InvalidatePinSessions`, `ExchangeKitWorkerStatus.ResourcePinSupported` / `LanAddress` / `Roots` with `ExchangeKitServedRoot`).
  - Prebuilt `fms-share-worker.exe` and `.sha256` carried in the package (`tools/fms-share-worker/`, copied beside host output by `buildTransitive/Sza.ExchangeKit.targets`) and resolved by `ExchangeKitShareWorker.PackagedWorkerPath()`.

## 0.6.1

- Drive manifests: `clipKind` is read from and written to the `files` entry (item CP); the top-level member is still
  written for earlier readers.
- A manifest whose `files` disagree with `fileNames` is skipped as `Malformed`.
- The queue skips a version-2 kind written without `schemaVersion` 2, as `ExchangeKitDriveManifest.Decode` does.
- `ExchangeKitDriveStore.AdvanceClock` (in-memory) also moves the record refresh schedule.

## 0.6.0

- `ExchangeKitDriveChannel`: the Drive channel for a host with only the package (DEVICE-EXCHANGE sections 8 and 24) -
  this device's `fmsx-device` record (publish, refresh every ttl/3, stale own records swept on start), the account's
  device records with presence on Drive's clock, FILES packets sent from disk (resumable above 5 MiB, quota check,
  progress, cancellation) and received into a folder (size + SHA-256, no partial file, suffix on clash, a targeted packet
  deleted after receipt), and deleting a waiting packet. Typed outcomes; no token or transport type is public.
- `ExchangeKitDriveStore`: the signed-in Drive (`ExchangeKitClient.GetDriveStore`) or `CreateInMemory()` for a host's
  self-test without Google credentials.
- `ExchangeKitDriveManifest.Decode`: the manifest reader's read/skip verdict and decoded members, for the contract's
  drive-packets-v1 vectors.

## 0.5.0

- `ExchangeKitClient.ReceiveFilesAsync` takes the files sent to this device (DEVICE-EXCHANGE items HT-HZ) into a folder
  the host names: safe and unique names, never over a file, each transfer acknowledged; returns the sender device
  name and the saved paths per transfer (`ExchangeKitReceiveResult`, `ExchangeKitReceivedFiles`).
- Typed outcomes `ExchangeKitReceiveOutcome.SignInAgain` and `UnsupportedByServer` (plus `Offline`, `MissingOwnKey`).
- `ExchangeKitClient.FilesArriving` is raised when the server announces new files while a session is open.

## 0.4.0 and earlier

- Sign-in, devices, resources, file sending, clipboard, remote commands, share worker (FMSWIN-0900 .. FMSWIN-0925).
