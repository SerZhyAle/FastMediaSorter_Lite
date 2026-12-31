# Sza.ScheduledKit changelog

## Unreleased

- `ScheduledServiceRegistration.StageImage` and `NeedsRefresh` automatically stage and verify shared `.NET 10` runtime hosts (`app\` dependencies from `deps.json`, root native DLLs, and `dotnet\` runtime tree) while leaving non-shared-runtime hosts unchanged.
- Remote schedules say why (DEVICE-EXCHANGE 1.50 item JJ): the answering side sends `state.haltReason` and `runs[].reason` when it knows the cause, and the remote list and history dialogs name it in the interface language. A token this build does not know is ignored.
- No public type changed.

## 26.1228.1406

- The package no longer depends on `Magick.NET-Q8-x64`, `ZXing.Net`, `ZXing.Net.Bindings.Windows.Compatibility` or `Sza.ClipboardGuard`. They served a QR and clipboard intake that no scheduled operation used and that was never public; it is now compiled by the Share Manager, its only user. A host that needs image work references an image library itself.
- `ZXing.Net` and `Sza.ClipboardGuard` still arrive through `Sza.ExchangeKit` and `Sza.UiKit`; Magick.NET and its native library do not arrive at all.
- No public type changed and no scheduled operation behaves differently.

## 0.9.0

- Bumped past `0.8.3` so the next pack cannot overwrite the shipped `0.8.3` package with moved dependencies:
  - Added dependency `Sza.FileEngineKit` (`0.1.1`).
  - Updated dependency `Sza.ExchangeKit` from `0.8.0` to `0.11.0`.
  - Updated dependency `Sza.UiKit` from `0.19.0` to `0.19.2`.
- First-run wording: the editor's resource button reads `Сетевой ресурс..` (`Network resource..`), the manager shows the folder of the shared list, and `О расписании` no longer repeats the running-program limit that the autostart row states.
- The Windows password prompt of the elevated helper shows its caption and message in the host's UI language (two new strings in all 13 languages); they were English literals.
- A stopped service whose logon was refused for its password (System log event 7038) is reported as `CannotLogOn`, so the page offers to update the password; before, the state depended on an exit code the system does not keep.
- A remote `save` on a schedule with a side answered as `local` changes only `name`, `enabled`, `at` and `intervalMinutes` (DEVICE-EXCHANGE 1.39 item IG, made unconditional by 1.40 item II): a carried `source` or `destination` is refused `not-found` and any other member `unsupported`, and nothing changes.

## 0.8.3

- An incomplete backup (`backup-incomplete`) is reported as incomplete with the number of items left out, and each left-out item (held open, changed while packed, or a name ending in a dot or a space) is listed in the history, the mutation journal and `schedule history` (new `leftOut` member). Older history lines stay readable.

## 0.8.0

- Packed the `"Обзор.."` -> `"Browse.."` row (all 13 languages) already in `ScheduledKitStrings.Shared.vb`, fixing the operation editor folder picker buttons.
- Updated the `"Запуск"` row (all 13 languages) used by the journal Trigger column header and detail row from `"Startup"` to `"Trigger"` (`"Auslöser"`, `"Attivazione"`, `"Activación"`, `"Déclencheur"`, `"Gatilho"`, `"سبب التشغيل"`, `"ट्रिगर"`, `"ট্রিগার"`, `"ٹریگر"`, `"触发方式"`, Ukrainian `"Запуск"`).
- Added `ScheduledKitSession.FeatureEnabled`, `ReadFeatureEnabled`, and `WriteFeatureEnabled` so a host with its own scheduled-worker switch can keep `managerSchedFeature` (and the head summary, alarm state, and service row) aligned even when the operation list is empty and `ScheduledSettings.FollowList` sets `Scheduled_FeatureEnabled` to `"0"`. Hosts that bind `ReadFeatureEnabled`/`WriteFeatureEnabled` should keep `FeatureEnabled` aligned on start and inside `WriteFeatureEnabled`. `ScheduledSettings.FollowList` itself is unchanged for existing Share Manager behavior.

## 0.5.0

- The Windows-service host of `SCHEDULED-OPERATIONS` group J (rule 31 at 0.3). Store and election: `service.json`, the `yield` hand-over and the service mode of the engine.
- `ScheduledServiceRuntime.Run` hosts the store as the person's own service (stop and pre-shutdown, no window in session 0).
- `ScheduledServiceRegistration`: `Register`, `Remove`, `UpdatePassword`, `RefreshImage`, `QueryStatus`. A host installs itself with its product id, routes `--scheduled-service` to the runtime and the helper switches to `TryRunElevated` before any window or single-instance step, and calls `RefreshImage` on a normal start. Before `Register` it explains that the service gets the account's full rights.
- The editor offers the `\\server\share` path of a mapped drive letter when an operation is saved while a service is registered for the store. Nothing changes without the person's answer; three new strings in all 13 languages.

## 0.4.0

- The schedule verbs are public on `ScheduledKitSession`, so a host that is not a friend assembly answers `schedule list / history / add / remove / run` as the Share Manager does (`APP-COMMANDS`): `ReadScheduleList` and `ReadScheduleHistory` work on a session that was never started; `AddBackup`, `RemoveOperation`, `RunScheduledAsync` and `RunAllScheduledAsync` need a started one, hosting or not.
- Each answer carries `Reason` (the verb's reason token, empty on success), `Message` in the host's language, `BadToken` for a refused option value, and `Members()` with the verb's own data member names. A host words `BadToken` itself and maps `Reason` to its exit code.
- The Share Manager runs the same implementation; the eleven message rows of the verbs moved into the library's string table.

## 0.3.0

- `IScheduledKitHost.ResourceRegistryApplication` and `ResourceRegistrySection` name the VB settings hive of the resource registry the SFTP/SMB sides come from: the resource list, and beside it the `ResourceSecrets` section of the credential handles. `DefaultScheduledKitHost` answers `SettingsApplication` and `SettingsSection`, so a host that overrides only the settings pair reads and writes where it did before.
- The engine's own switches (feature on, pause, missed runs, delete to the Recycle Bin) stay under `SettingsApplication` / `SettingsSection` and never move to the resource registry hive.
- A host whose resource pair differs from its settings pair reads another program's registry and does not own it. The library then writes nothing there: loading the list repairs a damaged or duplicated list in memory only, and a list or credential write is refused. The one write left is the pin-changed mark of a run whose stored PIN was refused.
- A host that implements `IScheduledKitHost` directly, rather than deriving from `DefaultScheduledKitHost`, must add the two members.
- Fixed: every read and write of the person's VB settings through `ScheduledRegistry` (engine switches, the resource list, the credential handles) threw `ArgumentNullException` before reaching the registry, because the handle of `RegOpenCurrentUser` was marshalled in as well as out. Its parameter is now out-only.

## 0.2.0

- The words that called the program "the manager" or "Share Manager" now name the host (`IScheduledKitHost.ProductName`, the process name when the host gives none) in all 13 languages.
- `ScheduledKitHost.Install(host, productId)` registers the host's stable identity for election and store change marks.
- `ScheduledKitSession.Start()` starts the shared-store election, polling, timers and missed-run recovery when the host offers scheduling. Constructing the session still leaves the engine dormant. Its manager and journal windows use the running engine after start.
- The session resolves its store path once, refuses AppData stores in a packaged process, reads backup credentials from its own store, and keeps backup helper event and stop files in a separate temporary folder keyed to that store.
- Hosts can read `IsHosting`, `IsWaitingForHost`, `HostProduct`, `HostUnavailable`, `Paused` and `TrayState`, call `TrySetPaused`, `RunNow`, `RunAllNow` and `Wake`, and receive `TrayStateChanged` and `NotifyError` through the host seam. Clock and power changes also wake the engine.
- Install the host once before creating sessions. Keep a session alive while scheduling is offered; start and dispose it on the host's lifecycle thread. Close its windows and dispose it before exiting or turning scheduling off, then create a fresh session if the component is enabled again. Disposal cancels and drains runs before releasing the election. Host callbacks can arrive on worker threads and must dispatch UI changes asynchronously, returning without calling back into the session.
- The package-only sample exercises shared pause, run requests, a real copy, journal output and election handover using an isolated store (`scripts/Run-ScheduledKitSample.ps1`). The sample executable also has a `--quick` mode for the immediate start, copy and disposal path without the poll intervals.

## 0.1.0

First version of the package (FMSWIN-0941 .. FMSWIN-0944). Below 1.0 the public surface may still change.

- `IScheduledKitHost`, `DefaultScheduledKitHost` and `ScheduledKitHost.Install`: everything the host program decides
  (log, language, settings store, name, help, tray state, error notices, offered features, FileDO places, autostart,
  exchange side).
- `ScheduledKitSession`: a view over one `SCHEDULED-OPERATIONS` store - `ListOperations` and the `WindowSpec` of the
  list and journal windows for the host's `Sza.UiKit` catalog. A session runs nothing.
- The engine, the windows and dialogs and the 13-language words of scheduled file operations are inside; their types
  are internal. Running operations from a second host has no public entry yet.
- Depends on `Sza.UiKit` 0.15.0, `Sza.ExchangeKit`, SSH.NET, ZXing.Net and Magick.NET.
