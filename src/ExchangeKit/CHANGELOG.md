# Sza.ExchangeKit changelog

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
