# Fast Media Sorter & Sharing for Windows - Portable Soak Test Guide

This offline ZIP package runs a repeatable, long-duration load test of **Fast Media Sorter & Sharing for Windows** (`app\FastMediaSorter_LITE.exe`) on a standalone Windows 10/11 x64 machine without installing software or needing a repository checkout.

## 1. What is inside this package

- `app\` - portable x64 viewer (`FastMediaSorter_LITE.exe`) and its required native dependencies.
- `soak\` - self-contained PowerShell 5.1 / PowerShell 7 soak runner (`Invoke-PortableSoak.ps1`), synthetic media corpus generator (`lib\SoakCorpus.ps1`), and offline report generator (`New-SoakReport.ps1`).
- `Run-Soak.ps1` / `Run-Soak.cmd` - one-command entry point that runs the soak test and always generates the report afterward (even if stopped early).
- `Compare-SoakRuns.ps1` - helper to compare a new run against a previous `soak-report.json`.
- `package-manifest.json` - records the exact bundled application version, SHA-256, and package build timestamp.

## 2. Safe isolated-session requirements (read first)

- **Use an isolated Windows session:** run this package in a dedicated Windows user account, disposable VM, or clean test machine. The soak runner itself never modifies your personal files or registry settings, but `FastMediaSorter_LITE.exe` writes its own recent/last-folder preferences to the active Windows user profile.
- **Close any running viewer first:** the runner refuses to start (exit code `2`) if `FastMediaSorter_LITE.exe` or `FastMediaSorter_x86.exe` is already running.
- **Never point at personal media:** the runner generates a disposable synthetic media corpus inside `<RunDir>\corpus` and only opens those synthetic files.
- **Keep the session interactive:** Windows must have an active desktop session (not a headless service) so the viewer window can open and render.

## 3. Quick start

1. Extract the entire ZIP archive to a local writable folder (for example, `C:\fms-soak`). Do not run directly from inside the compressed ZIP preview.
2. Open **Windows PowerShell** (`powershell.exe`) or **PowerShell 7** (`pwsh`) in `C:\fms-soak`.
3. Run a short 2-minute sanity check first:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Run-Soak.ps1 -DurationSeconds 120 -SampleIntervalSeconds 2 -ActivePeriodSeconds 40 -IdlePeriodSeconds 20
```

4. Run a multi-hour soak test (for example, 4 hours):

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Run-Soak.ps1 -DurationHours 4
```

You can also run `Run-Soak.cmd -DurationHours 4` from Command Prompt (`cmd.exe`).

## 4. Duration and graceful stop instructions

- Default duration is 1 hour (`-DurationSeconds 3600`). Pass `-DurationHours <n>` (for example `-DurationHours 6`) or `-DurationSeconds <n>` to configure any length.
- **Graceful stop at any time:**
  - Press `Ctrl+C` in the console window, OR
  - Create an empty file named `stop.request` inside the active run folder (for example `New-Item .\runs\soak-20261221-120000\stop.request -ItemType File`).
- On stop or interruption, the runner closes only the exact viewer process it launched, flushes all incremental logs, marks `complete: false`, and `Run-Soak.ps1` still generates `soak-report.md` and `soak-report.json` with all collected evidence.

## 5. Output location

Each run writes a self-contained folder under `runs\soak-<yyyyMMdd-HHmmss>\` (override with `-RunDir` or `-RunsRoot`):

- `soak-report.md` - human-readable diagnostic report (duration, coverage, operation counts and latencies, errors/crashes/unresponsiveness, memory/handle/GDI/USER peaks and steady-state slopes).
- `soak-report.json` - machine-readable summary (`fms-soak-report/v1`) for automated comparison.
- `samples.jsonl`, `operations.jsonl`, `events.jsonl` - raw durable incremental logs.
- `run-meta.json`, `run-summary.json`, `corpus-manifest.json` - run configuration, exact application version, and summary state.

## 6. Rerun and comparison instructions

To compare a new build or fix against a previous baseline run:

1. Keep the same duration and active/idle parameters for apples-to-apples comparison.
2. Pass the earlier `soak-report.json` via `-BaselineReport`:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Run-Soak.ps1 -DurationHours 4 -BaselineReport C:\fms-soak\runs\soak-20261221-100000\soak-report.json
```

Or compare two already-completed runs offline at any time:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Compare-SoakRuns.ps1 -RunDir C:\fms-soak\runs\soak-new -BaselineReport C:\fms-soak\runs\soak-old\soak-report.json
```

## 7. Limitations

- **Synthetic media by default:** generates PNG, JPEG, BMP images and a PCM WAV file using built-in .NET APIs. Passing `-IncludeVideo` also generates a synthetic MP4 only if `ffmpeg` is available on `PATH` (otherwise video is recorded as `unavailable`).
- **No input injection:** exercises the viewer strictly through its documented safe CLI verbs (`open`, `file next/previous/first/last/goto`, `status`, `quit`). It does not simulate mouse clicks or keyboard shortcuts.
- **External metrics:** measures process CPU, private memory, working set, handles, threads, GDI, and USER objects externally via Win32/PowerShell. Pass `-ViewerLoadSampleSeconds 60` if you also want internal viewer load-sampler lines written to the viewer log.
- **x64 Windows 10/11 only:** bundles the mainline .NET 10 x64 viewer; Windows 7/8.1 and 32-bit Windows are not supported by this package.
- **No unmeasured pass thresholds:** the report records observed peaks, deltas, and steady-state slopes with explicit units and marks incomplete or insufficient-data runs clearly rather than inventing arbitrary leak limits.

## 8. Privacy review before sharing results

- Both the runner and the report generator automatically scrub user profile paths (`C:\Users\<name>\`), user names, computer names, and credential-shaped `key=value` strings (`<USER>`, `<HOST>`, `<hidden>`).
- **Before sending results to anyone**, open `soak-report.md` and `soak-report.json` in a text editor and verify that no unexpected machine names, paths, or private notes appear.
- Share `soak-report.md` and `soak-report.json` (and `run-summary.json` / `events.jsonl` if debugging a crash); you do not need to send the `corpus\` folder.
