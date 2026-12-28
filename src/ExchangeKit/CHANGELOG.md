# Sza.ExchangeKit changelog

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
