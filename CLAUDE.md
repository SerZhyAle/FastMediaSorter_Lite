# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

> **Cross-project contracts live outside this repository.** The shared contract store is `P:\Contracts`, and **this line is the only place in this repository that names its location** - everywhere else cites a contract by its **id** and a rule or section number (`OCR-OVERLAY rule 8`, `FMSCFG rule 5`, `WORKER-IPC section 6`), never by path and never by drive letter, because whoever clones this repository has no `P:`. Its `README.md` is the index; `_meta/RULES.md` is the law, `_meta/VERSIONING.md` the compatibility rules, `_meta/REGISTRY.md` the live map of who implements what at which version. Nothing here ever keeps a **copy** of a contract: [docs/contracts/](docs/contracts/README.md) holds one short pointer per contract this product touches, and a disagreement between this repository and a contract is an amendment to write in the catalog or a dated exception to record in its registry - never a local edit.

## Project Overview

**Fast Media Sorter & Sharing for Windows** is a Windows Forms media and file manager with local sharing, scheduled file operations and a Media Exchange Server as optional parts (wording: [docs/guides/POSITIONING.md](docs/guides/POSITIONING.md) - cite it, never restate it). The viewer ships as **two exes in one folder** built from **one source tree**: the **.NET 10 x64 mainline** (`FastMediaSorter_LITE.exe`) and a **net48 x86 fallback** (`FastMediaSorter_x86.exe`) for Windows 7/8.1 and 32-bit Windows. Read "Two builds, one source tree" below before touching anything build- or media-related.

## Layout of the agent instructions

This file is the core **every request of every agent carries** - keep it small; detail goes to `.claude/rules/*.md`. A rule file **loads automatically** when a session first reads or edits a file matching its `paths:`. Read it yourself when you have not touched such a file yet (planning, briefing a sub-agent, Codex, which does not auto-load `.claude/rules`).

| Rule file | Read before |
| --- | --- |
| [two-builds](.claude/rules/two-builds.md) | editing a runtime seam, a project file, shared libraries |
| [naming-and-positioning](.claude/rules/naming-and-positioning.md) | writing a visible product name, a listing or a README line |
| [canon-overlay](.claude/rules/canon-overlay.md) | release channels, the release package plan (`RELEASE_QUEUE.md`, `RELEASE_READY.md`, `RELEASE_QUEUE_DONE.md`), site layout, the server/elevation gate |
| [build-release](.claude/rules/build-release.md) | build flags, checks and test runners, prerequisites, versioning, release CI, installer, winget, MSIX |
| [viewer-mainform](.claude/rules/viewer-mainform.md) | the viewer window: partials, single instance, hotkeys, zoom, perspective bars, file I/O |
| [viewer-chrome-dialogs](.claude/rules/viewer-chrome-dialogs.md) | opening any window, status/toast news, the floating chrome |
| [imaging-icons-archives](.claude/rules/imaging-icons-archives.md) | decoding/encoding images, glyphs, archive browsing, editor |
| [resources-secure](.claude/rules/resources-secure.md) | SFTP/SMB resources, remote slots, `.fd-sec` containers |
| [settings-window](.claude/rules/settings-window.md) | the Settings window, send-logs allow-list |
| [ocr-translate](.claude/rules/ocr-translate.md) | OCR pipeline, overlay fit, translators, cache keys |
| [share-companion](.claude/rules/share-companion.md) | Share Manager, Go worker, exchange server, editions, scheduled operations |
| [localization](.claude/rules/localization.md) | any new or changed UI string, RTL, script fonts |
| [documents](.claude/rules/documents.md) | PDF and EPUB readers, the HTML host boundary, the doc-html-translate route |
| [text-reader](.claude/rules/text-reader.md) | text encodings, paging, atomic save, drafts, Markdown |
| [exchange-client](.claude/rules/exchange-client.md) | the exchange client: gates, wire table, trust, sealed boxes, device keys, Drive channel |
| [file-manager](.claude/rules/file-manager.md) | the file manager mode of the Grid panel |
| [live-streams](.claude/rules/live-streams.md) | live receiver and producer, reconnect and drift, stream catalogue |
| [theming-help](.claude/rules/theming-help.md) | application theme, context help pages and their generator |

## Working rules (measured from agent transcripts, [numbers](tools/agent-cost/README.md))

**Shell**
- The **Bash tool has no `dotnet`, `go`, `gofmt` or `python`**: run builds, tests, Go and Python through the **PowerShell tool**; Bash is for git and small text filters.
- Never type a PowerShell cmdlet or a `.ps1` as a Bash command (from Bash: `pwsh -NoProfile -File x.ps1`); `find` without `-maxdepth` is refused - use Glob or Grep.
- No `sleep` / `Start-Sleep` poll loops: use `run_in_background`, or Monitor to wait on a condition.
- No long inline scripts with nested quotes: Write the script into the scratchpad, then run the file.
- Test projects are `.vbproj`, never `.csproj` (`tests\Lite.Tests\Lite.Tests.vbproj`, `tests\Companion.Tests\Companion.Tests.vbproj`).
- `Remove-Item` takes exact paths from a list, never a computed glob.

**Reading**
- A file over 500 lines is windowed by a hook: **Grep the symbol, then Read an `offset`/`limit` window**; do not re-read unchanged hot files (`Table_Form.ModernLayout.vb`, `Main_Form.*.vb`).
- **Never read a ledger whole** (`docs/specifications/README.md` is ~150 KB): `pwsh -NoProfile -File tools\Get-Spec.ps1 -Next | -Id 231 | -Find text | -Open`.
- Never Read again a file already in context (this one, a loaded rule file).
- Write raw output (logs) to the scratchpad and Grep it.

**Delegating**
- A sub-agent already has this file: never brief it to "read CLAUDE.md"; name the area rule file instead.
- Use the project agents in `.claude/agents/` (`implementer`, `auditor`: Sonnet, turn-capped) or pass `model` explicitly - an unpinned agent inherits the session model.
- **One slice per agent, about 80 turns**; for unfinished work start a fresh agent with a written handoff.
- Auto-compaction fires at 300k tokens (`CLAUDE_CODE_AUTO_COMPACT_WINDOW` in `.claude/settings.json`): `/compact` at a ticket boundary, `/clear` when switching tickets.

## Naming, canon and localization - the short form

Full text is in the rule files; these lines are too expensive to learn from a hook.

- **Naming** ([PRODUCT_NAMING.md](docs/guides/PRODUCT_NAMING.md), constants in `src/ProductNames.vb`, gate `tools/Test-ProductNaming.ps1`): no `Lite` in visible text; `&` is part of the name and is escaped per medium; the name is not translated. **Frozen anchors, only the visible name moves**: exe `FastMediaSorter_LITE.exe`, mutex `FastMediaSorterSingleInstanceMutex`, registry `SZA\FastMediaSorter`, ProgIDs `FastMediaSorter.*`, installer `AppId` / `UninstallDisplayName` / `DefaultDirName` / `OutputBaseFilename`, winget `PackageIdentifier` / `PackageName` / `Moniker` (no `AppsAndFeaturesEntries`), Store `Identity` and manifest `DisplayName`.
- **Positioning** ([POSITIONING.md](docs/guides/POSITIONING.md)): `tools/Test-SitePositioning.ps1` holds the language count and the Windows floor - change them in `tools/site-facts.json` in the same edit.
- **Canon**: the universal rules are the `sza` plugin (`github.com/SerZhyAle/sza-unified-rules`, start at `rules/INVARIANTS.md`; stamp `.sza-canon.json`). This repo is Overlay A and **references** the canon, never mirrors it. Local deltas: one source tree / two toolchains, site pages use the **full screen width** (no `max-width` caps, `tools/Test-SiteQuality.ps1` rule 8), server/elevation features ship **OFF** behind `ServerFeatures.IsEnabled()`, no hooks are registered in this repo.
- **Localization** (13 languages): the key **is** the Russian source string, `Localization.T("Удалить")`; a value goes through `TF("... {0} ...", v)`, never concatenation; **never a smart double quote** (U+201C/U+201D) in a literal - use `«..»` or `「..」`; RTL is `RightToLeft = Yes` only, never `RightToLeftLayout`; a new string needs all 13 columns and green `LocalizationParityTests` / `LocalizationCoverageTests`; the x86 fallback ships RU+EN only.

## Two builds, one source tree - read before editing a seam

| | **Mainline** | **Fallback** |
|---|---|---|
| Exe | `FastMediaSorter_LITE.exe` (frozen anchor) | `FastMediaSorter_x86.exe` |
| Project | [src/Modern/FastMediaSorter.Modern.vbproj](src/Modern/FastMediaSorter.Modern.vbproj) (SDK-style) | [src/FastMediaSorter.vbproj](src/FastMediaSorter.vbproj) (old-style) |
| Target / build | `net10.0-windows` x64, `dotnet publish` | net48 `PlatformTarget=x86`, `msbuild` |
| Runs on | Windows 10 1607+ / 11 / Server 2016+ | Windows 7/8.1 and 32-bit Windows |
| Video / images | LibVLC only / Magick.NET | IE WebBrowser + LibVLC fallback / WIC + libwebp |

Rules - do not "fix" these away (reasons, compatibility pins and detail: [two-builds](.claude/rules/two-builds.md)):
- **Clarify ambiguity first (owner decision):** When a request does not clearly identify the target screen, runtime, or expected outcome, ask a concise clarifying question before changing code; do not infer the target from similarly named legacy/shared UI.
- **Maintenance policy (owner decision):** .NET 10 x64 is the active development target. Do not add features, UI refinements, or intentional behavior changes to the net48 x86 fallback; touch it only to fix an actual bug that is found. When a shared-source change is mainline-only, preserve net48 behavior with a `#If NETFRAMEWORK` seam.
- **Shared Windows UI (owner decision):** the modern viewer/settings are the reference for the `WINDOWS-UI`, `APP-SETTINGS` and `APP-STYLE` contracts ([APP-UX pointer](docs/contracts/APP-UX.md)).
- **One app, not two**: one folder, one mutex, one registry hive. [Application_Events.vb](src/Application_Events.vb) searches **both** process names; searching one cancels a launch silently.
- **A NEW `.vb` file is added to the net48 project BY HAND** (`<Compile Include>`, with `<DependentUpon>` for a `Main_Form.*.vb` partial) in the same commit; the modern project picks it up by itself.
- **`NETFRAMEWORK` is defined by hand** in both configurations of the net48 project - never delete that line.
- **Never delete a `#If NETFRAMEWORK` seam to "simplify"**, never move a divergence into per-project file lists, and never "unify" the per-bitness library folders.
- **The x86 build keeps OCR and translation; only Share is cut** (owner decision). There is no `FEATURE_FULL` constant.
- **Modern-only pins** (DPI mode and font, `UseNls`, the Tesseract search path, the JSON facade) each prevent a visible regression.

## Build & Run

Release-channel artifacts live under **`publishing/`**, other automation in `tools/` ([layout](docs/guides/REPOSITORY_LAYOUT.md), [docs index](docs/README.md)). **Project identity**: `RootNamespace = fmsl`, startup object `fmsl.My.MyApplication`; `AssemblyName` is the exe name of each viewer project. Everything else about building: [build-release](.claude/rules/build-release.md). **`msbuild` alone never produces the mainline exe.**

### "Сборка" vs "Релиз" - two distinct flows (see [BUILD_AND_RELEASE.md](docs/guides/BUILD_AND_RELEASE.md))

- **Сборка / build** = LOCAL only, when explicitly requested: `.\build.ps1` deploys both viewer exes and packages the offline installer (skippable with `-SkipInstaller`). A build does not authorize a commit or push and never creates a tag.
- **Релиз / release** = GitHub build + winget + Microsoft Store: `.\tools\Release.ps1 -Push` (runs the free local preflight first and pushes the `vYY.M.D.HHmm` tag only on a bare `Release-Preflight: PASS`; a step skipped with `-SkipTests`/`-SkipLocalCheck` makes it COULD NOT VERIFY, so those switches serve a quicker dry run and never ship a tag). The release `workflow` ([.github/workflows/release.yml](.github/workflows/release.yml)) is triggered **ONLY by pushing a `v*` tag** - that tag push is the single billable operation.
- <!-- canon-ok: INVARIANTS 4 says never trigger a release unasked; this line is the repo-specific mapping of that to the two Russian trigger words the owner actually types, which the canon cannot know. --> **When the user asks for a "сборка"/"build"/"собери", run the LOCAL flow only and do NOT create or push a tag.** A tag (= paid GitHub run) requires an explicit "релиз"/"release" instruction. `tools/Release.ps1` defaults to a dry-run (no push) for safety; it pushes only with `-Push`.

An explicitly requested full local build (all three programs, into `bin\Release`, then `dist\FastMediaSorter-<version>-windows-x64-setup.exe`; needs Inno Setup 6):
```powershell
.\build.ps1
```

## Code Style & Constraints

- **VB.NET Strict Mode** in every module: `Option Explicit On`, `Option Strict On`, `Option Compare Binary` (case-sensitive), `Option Infer On`.
- `.Designer.vb` files are auto-generated - don't edit them. `Main_Form` is one class across many `Main_Form.*.vb` partials: put a change in the file matching its concern and watch for name collisions.
- A fixed set of VB warnings are errors (`WarningsAsErrors`, identical in both viewer projects).
- **Hotkeys drive most features** (detail: [viewer-mainform](.claude/rules/viewer-mainform.md)). `0..9` move, `Shift` + a top-row digit copies; every single-file entry point passes a `RecipientActionKind` to `Main_Form.ExecuteRecipientAction`. Never add a read of `Is_Copying_not_Moving`. Video track and zoom keys are modern-only.
- **UI Threading**: image/video loading runs on background threads - marshal UI updates with `Invoke()`/`BeginInvoke()`; LibVLC playback is asynchronous.
- **File Locking**: `LoadImageWithStream()` keeps its MemoryStream open so Windows releases the file handle, and it is disposed explicitly when the image is no longer needed - critical for fast move/delete.

## Testing & Validation

### Between-release checks

```powershell
pwsh -NoProfile -File .\tools\Invoke-Tests.ps1 -Fast -Area engineering
```

Between releases only recorded checks of at most 5 seconds and a direct check of the change run (canon `TESTING_AND_QA` section 2). Other areas have no measured fast selector; COULD NOT VERIFY is not a pass. Record each deferred build or test as a RELEASE audit item naming its command and report "not built, not tested until the release". The owner can request a slower run.

**UI form checks never run in the release** (owner decision; tests tagged `Kind=UiForm` / `Form=<type>`): run them only for forms a change creates or edits, `tools/Test-UiForms.ps1 -Forms <type>` on an unlocked desktop.

**Release and explicitly requested runs** (details: [build-release](.claude/rules/build-release.md)):

```powershell
pwsh -NoProfile -File .\tools\Run-AllTests.ps1            # unit suites
pwsh -NoProfile -File .\tools\Run-AllTests.ps1 -Integration -SkipGo
pwsh -NoProfile -File .\tools\Invoke-Tests.ps1 -Suite lite -Filter OcrOverlayFit   # -Filter a|b for several; -Tfm net48|both; -Suite companion
pwsh -NoProfile -File .\tools\Invoke-Tests.ps1 -Build modern                      # modern | companion
```

Exit 0 = pass, 1 = failed, 2 = could not verify. A new check that reports a verdict needs its record in [tools/check-placement.jsonl](tools/check-placement.jsonl) in the same commit. A media change that touches a seam is exercised in **both** exes.

## Git & PR Workflow

- **Never use git to undo, restore, hide or replace local work** - no `reset`, `restore`, `checkout`, `clean`, `stash`, `switch`, `revert`, `rebase`, no overwriting a file with `git show` output. Several agents work in this tree at once and most work is uncommitted. Take an edit back by editing it back; keep a scratchpad copy first. Full rule: [AGENTS.md](AGENTS.md) "Preserve Local Work". The deny list cannot see `git -C <path> ..`, scripts or IDE buttons. Tree snapshots are in `refs/backup/autosnap/*`.
- A VB.NET agent: [.github/agents/vb-net-profy.agent.md](.github/agents/vb-net-profy.agent.md). Prefer small, targeted commits; preserve existing UI behavior unless asked.

## Common Development Tasks

- **A new file operation** goes in [FileManager.vb](src/FileManager.vb), called from the `Main_Form` handler; test with real files in a temp folder.
- **Driving or testing the running programs**: use their command line ([docs/CLI.md](docs/CLI.md); `FastMediaSorter_LITE.exe commands --json`, `FastMediaSorterCompanion.exe commands --json`; contract `APP-COMMANDS`); do not simulate keys or clicks where a command exists. A new verb is a row in `src/AppCommands/`, then `tools/Build-CliDocs.ps1`.
- **A new media format**: add the extension to `Image_File_Extensions` or `video_File_Extensions` in Main_Form.vb and test **both** exes; a new image format goes behind the `IImageDecoder` seam ([src/Imaging/](src/Imaging)). Dispose `Image`/`Bitmap` and `MemoryStream`.

Developed on Windows 11; settings and state live in the registry hive `SZA\FastMediaSorter`, shared by both exes.
