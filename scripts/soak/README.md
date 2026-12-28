# Portable Viewer Soak Runner (`fms-soak-run/v1`)

Internal diagnostic tool for FMSWIN-1024 (runner built by FMSWIN-1026; offline report generator
built by FMSWIN-1027). It is self-contained under `scripts/soak/`, runs under both Windows
PowerShell 5.1 and PowerShell 7 without a repository checkout or external helpers, and does not
build a ZIP archive (packaging belongs to FMSWIN-1028).

> **Not a cross-product contract.** `fms-soak-run/v1` is a local internal diagnostic interface
> shared only by the soak runner, its report generator, and its packaging wrapper inside this
> repository.

## Safety and isolation rules

- **Refuses already running viewers:** before launching anything, the runner checks for both
  `FastMediaSorter_LITE` and `FastMediaSorter_x86` and exits `2` (`state: "refused"`) if either is
  running.
- **No input injection:** all activity uses documented `safe` viewer CLI verbs (`version`,
  `status`, `open`, `file next`, `file previous`, `file first`, `file last`, `file goto`, `quit`).
  No keyboard or mouse events are injected, and `AllowAppCommands` is not required.
- **Disposable corpus only:** synthetic images (PNG, JPEG, BMP) and a PCM WAV tone are generated
  under `<RunDir>\corpus` with a `.fms-soak-corpus.json` marker. The runner refuses to overwrite or
  delete any unmarked folder or personal user directory. Optional `-IncludeVideo` generates a short
  MP4 when `ffmpeg` is on `PATH`, or records `status: "unavailable"` in `corpus-manifest.json`.
- **Viewer profile isolation:** the runner itself never reads, writes, or deletes registry settings
  or real user media. Because the viewer writes its own recent/last-folder preferences to the active
  Windows profile, run soak tests inside an isolated Windows account or stage VM.
- **Privacy scrubbing on write:** profile paths, user name, computer name, and secret-shaped
  `key=value` / `key: value` strings are scrubbed (`<USER>`, `<HOST>`, `<hidden>`) before any file
  is written. `system.hostTag` stores a short SHA-256 prefix of the hostname so repeated runs on the
  same machine correlate without storing the real hostname.

## Usage

From Windows PowerShell 5.1 (`powershell.exe`) or PowerShell 7 (`pwsh`):

```powershell
# Default 1-hour run (120 s active / 60 s idle cycles, 5 s sampling)
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\soak\Invoke-PortableSoak.ps1 `
    -ViewerExe C:\soak\app\FastMediaSorter_LITE.exe `
    -RunDir C:\soak\runs\run-01

# Short smoke run (for an isolated stage VM)
pwsh -NoProfile -File .\scripts\soak\Invoke-PortableSoak.ps1 `
    -ViewerExe .\bin\Release\FastMediaSorter_LITE.exe `
    -DurationSeconds 30 -SampleIntervalSeconds 2 -ActivePeriodSeconds 15 -IdlePeriodSeconds 10
```

Optional switches:
- `-NoBack` passes `-NoBack` to the initial viewer launch (off by default so normal background
  preloading and watching stay active during soak).
- `-ViewerLoadSampleSeconds <5..86400>` enables the viewer's built-in `FMS_LOAD_SAMPLE_SECONDS`
  logging into `current.log` for the child process only (off by default).
- `-IncludeVideo` requests a synthetic MP4 via `ffmpeg` if available on `PATH`.
- `-CleanupCorpus` removes `<RunDir>\corpus` at exit (only if `.fms-soak-corpus.json` is present).
- `-MaxOperations <n>` / `-MaxSamples <n>` cap execution for deterministic short runs (`0` = none).

## Graceful stop and interruption

- Press `Ctrl+C` or create `<RunDir>\stop.request` from another console/script.
- The runner records `interrupted`, takes a final sample if the tracked process is alive, sends CLI
  `quit`, waits for exit, falls back to `CloseMainWindow()`, and only calls `Kill()` on the exact
  tracked handle after verifying `StartTime` still matches (preventing PID-reuse accidents).
- All JSONL writers flush immediately on every record (and hold `FileShare.Read`, so live readers
  of an in-progress run directory should open JSONL files with `FileShare.ReadWrite`), and
  `run-summary.json` is written atomically via temporary file + replace, so partial evidence remains
  valid after interruption or crash.

## Exit codes

- `0` (`PASS`): completed full planned duration cleanly with zero failed operations, zero
  unexpected exits, zero unresponsive events, and clean stop.
- `1` (`FAIL`): ran and observed at least one failed operation, viewer exit, unresponsive event,
  forced stop, or PID mismatch.
- `2` (`COULD NOT VERIFY`): preflight refused (viewer already running, missing exe, non-interactive
  session, corpus error), interrupted before completion, or runner error.

## Stable run-directory interface (`fms-soak-run/v1`)

```text
<RunDir>/
  run-meta.json          # Atomic JSON written before launch, updated with trackedProcess after launch
  corpus-manifest.json   # Atomic JSON describing the generated disposable corpus
  samples.jsonl          # Durable flushed JSONL: one process-health sample per line
  operations.jsonl       # Durable flushed JSONL: one CLI operation per line
  events.jsonl           # Durable flushed JSONL: lifecycle and anomaly transitions
  run-summary.json       # Atomic JSON written at start (state="running") and finalized on exit
  corpus/                # Disposable synthetic media with .fms-soak-corpus.json marker
```

### `run-meta.json`

- `schema`: `"fms-soak-run/v1"`
- `runId`: unique identifier `"soak-<yyyyMMddTHHmmssZ>-<8hex>"`
- `createdUtc`: ISO-8601 UTC timestamp
- `runnerStamp`: date stamp of the runner (`"26.12.21"`)
- `viewer`: `{ exeName, exePathRedacted, exeSha256, version, cliVersion, productVersion, fileVersion, architecture }`
- `config`: exact run parameters (`durationSeconds`, `sampleIntervalSeconds`, `activePeriodSeconds`,
  `idlePeriodSeconds`, `operationPauseMs`, `commandTimeoutSeconds`, `openTimeoutSeconds`,
  `quitTimeoutSeconds`, `unresponsiveAfterFailures`, `stopWhenUnresponsiveAfter`, `noBack`,
  `includeVideo`, `viewerLoadSampleSeconds`, `corpusFileCount`, `seed`, `largeWidth`, `largeHeight`,
  `maxOperations`, `maxSamples`)
- `system`: `{ osVersion, osCaption, osBuild, is64BitOs, is64BitProcess, processorCount, totalPhysicalMemoryBytes, powerShellVersion, powerShellEdition, hostTag, isInteractive, culture }`
- `trackedProcess`: `null` before launch (or when refused), then `{ pid, startTimeUtc, processName, sessionId, launchMode }`
- `privacy`: `{ scrubbed, note }`
- `isolationNotice`: plain reminder about viewer profile writes

### `samples.jsonl`

One compact UTF-8 (no BOM) JSON object per line. Unreadable or not-yet-computable metrics are ALWAYS
JSON `null` and named in `unavailable` (never coerced to `0` or `-1`).

| Field | Type / unit | Meaning |
| --- | --- | --- |
| `seq` | int | 1-based sample sequence number |
| `timestampUtc` | string | ISO-8601 UTC wall time |
| `elapsedSeconds` | double (s) | monotonic seconds since run start |
| `phase` | string | `starting`, `active`, `idle`, or `stopping` |
| `pid` | int \| null | tracked process id |
| `processAlive` | bool | whether the tracked process was alive |
| `exitCode` | int \| null | OS exit code once exited |
| `responding` | bool \| null | WinForms UI responsiveness (`Process.Responding`) |
| `windowHandlePresent` | bool \| null | whether `MainWindowHandle` is non-zero |
| `cpuTotalSeconds` | double \| null (s) | cumulative user+kernel CPU time |
| `cpuDeltaSeconds` | double \| null (s) | CPU delta since prior sample (`null` on first sample or negative jump) |
| `cpuPercentMachine` | double \| null (%) | `100 * cpuDeltaSeconds / (wallDeltaSeconds * processorCount)` |
| `wallDeltaSeconds` | double \| null (s) | elapsed wall seconds since prior sample |
| `privateBytes` | int64 \| null (bytes) | `PrivateMemorySize64` |
| `workingSetBytes` | int64 \| null (bytes) | `WorkingSet64` |
| `peakWorkingSetBytes` | int64 \| null (bytes) | `PeakWorkingSet64` |
| `pagedMemoryBytes` | int64 \| null (bytes) | `PagedMemorySize64` |
| `handleCount` | int \| null | OS handle count |
| `threadCount` | int \| null | OS thread count |
| `gdiObjects` | int \| null | Win32 `GetGuiResources(GR_GDIOBJECTS)` |
| `userObjects` | int \| null | Win32 `GetGuiResources(GR_USEROBJECTS)` |
| `statusProbeOk` | bool \| null | idle/startup CLI `status` result (`null` when not probed this tick) |
| `statusProbeLatencyMs` | double \| null (ms) | wall time of that `status` probe |
| `unavailable` | string[] | field names unavailable on this tick |

### `operations.jsonl`

One compact JSON object per CLI call (`status`, `open_folder`, `open_file`, `file_next`,
`file_previous`, `file_first`, `file_last`, `file_goto`, `quit`). Paths in `target` and `args` are
relative to `<RunDir>\corpus` (`"set-a"`, `"set-a/a-001.png"`, `"index:3"`).

Fields: `seq`, `timestampUtc`, `elapsedSeconds`, `phase`, `operation`, `target`, `args`,
`durationMs`, `timedOut`, `exitCode`, `ok`, `jsonStatus`, `reportedPid`, `reportedReady`,
`reportedCount`, `reportedIndex`, `reportedKind`, `error`.

### `events.jsonl`

Fields: `seq`, `timestampUtc`, `elapsedSeconds`, `type`, `severity` (`info` | `warn` | `error`),
`detail`, `data`.

Event types: `run_created`, `refused`, `viewer_launched`, `viewer_ready`, `phase_changed`,
`unresponsive_detected`, `unresponsive_recovered`, `pid_mismatch`, `viewer_exited`, `interrupted`,
`stop_requested`, `stop_completed`, `stop_forced`, `runner_error`, `run_finished`.

### `run-summary.json`

Fields: `schema`, `runId`, `state`, `complete`, `stopReason`, `startedUtc`, `endedUtc`,
`plannedDurationSeconds`, `elapsedSeconds`, `counts` (`samples`, `samplesWithUnavailable`,
`operations`, `operationsOk`, `operationsFailed`, `operationsTimedOut`, `events`,
`unresponsiveEvents`, `viewerExits`), `viewerVersion`, `viewerExitCode`, `interrupted`, `cleanStop`,
`errors`.

States: `running`, `completed`, `interrupted`, `viewer_exited`, `unresponsive_stopped`, `refused`,
`failed`. Only a run that finishes its planned duration or configured `MaxSamples`/`MaxOperations`
cap without early stop, crash, or interruption sets `complete: true`.

## Offline Report Generator (`fms-soak-report/v1`)

`New-SoakReport.ps1` reads any completed, interrupted, crashed, or refused `fms-soak-run/v1` run
directory (opening JSONL streams with `FileShare.ReadWrite`, reconstructing missing or unfinalized
summaries, and skipping truncated trailing JSONL lines) and writes two scrubbed outputs into
`-OutDir` (defaulting to `-RunDir`):

- `soak-report.md` - human-readable Markdown report covering assessment/completeness, version and
  environment comparison key, run parameters, duration and phase/sample coverage, detected sample
  gaps, unavailable metric counts, operation counts and latency percentiles (`min`/`mean`/`p50`/`p95`/`max`
  in `ms`), resource peaks and steady-state slopes with explicit units (`MiB`, `MiB/h`, `handles/h`,
  `objects/h`, `threads/h`, `%`, `s`), crashes (including hex exit codes), timeouts,
  unresponsiveness events, and optional baseline comparison.
- `soak-report.json` - machine-readable `fms-soak-report/v1` summary for repeated-run comparison.

### Report usage

```powershell
# Generate soak-report.md and soak-report.json inside the run directory
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\soak\New-SoakReport.ps1 `
    -RunDir C:\soak\runs\run-01

# Compare a new run against an earlier soak-report.json baseline
pwsh -NoProfile -File .\scripts\soak\New-SoakReport.ps1 `
    -RunDir C:\soak\runs\run-02 `
    -BaselineReport C:\soak\runs\run-01\soak-report.json
```

### Report exit codes and honesty rules

- `0` (`PASS`): report files written cleanly (default even when the analyzed soak run was
  `interrupted`, `insufficient_data`, `refused`, or `fail`).
- `1` (`FAIL`): only when `-FailOnRunFailure` is specified and the analyzed run's assessment status
  is `fail`.
- `2` (`COULD NOT VERIFY`): missing/invalid `-RunDir` or `-BaselineReport`, or write error.
- Assessment statuses: `completed_no_observed_failures`, `incomplete`, `insufficient_data`,
  `refused`, `fail`. The generator never claims unmeasured pass/fail thresholds
  (`thresholdsEvaluated: false`) and never marks a partial or short run as a successful full soak.

## Offline ZIP packaging (`fms-soak-package/v1`, FMSWIN-1028)

`Build-PortableSoakPackage.ps1` bundles an explicitly selected existing portable x64 build
(directory such as `bin\Release` or an existing portable `.zip`) together with `scripts/soak/`,
top-level wrappers (`Run-Soak.ps1`, `Run-Soak.cmd`, `Compare-SoakRuns.ps1`), `START_HERE.md`, and
`package-manifest.json` into a verified offline ZIP archive plus `.sha256` sidecar.

```powershell
# Package from an existing local Release build
pwsh -NoProfile -File .\scripts\soak\Build-PortableSoakPackage.ps1 -AppSource .\bin\Release

# Or repackage from an existing portable release ZIP into a custom folder
pwsh -NoProfile -File .\scripts\soak\Build-PortableSoakPackage.ps1 `
    -AppSource .\dist\FastMediaSorter-26.12.20.1850-windows-x64.zip `
    -OutDir .\dist
```

Packaging guarantees:
- Refuses missing `-AppSource`, missing x64 viewer binaries/dependencies (`FastMediaSorter_LITE.exe`,
  `Magick.Native-Q8-x64.dll`, `pdfium.dll`, `libvlc\win-x64\libvlc.dll`,
  `libvlc\win-x64\libvlccore.dll`, `webview2\win-x64\WebView2Loader.dll`), or missing soak scripts
  with exit code `2`.
- Excludes logs (`*.log`, `*.log.*`), symbols (`*.pdb`, `*.xml`), x86 fallback/Companion files, and
  credential-shaped files (`*.key`, `*.pfx`, `*.pem`, `*.env`, `*secret*`, `*token*`, `*cred*`).
- Records the actual probed application version and SHA-256 in `package-manifest.json` without
  leaking local user paths, writes the ZIP atomically, and re-opens the ZIP to verify every
  required entry and zero excluded entries.
