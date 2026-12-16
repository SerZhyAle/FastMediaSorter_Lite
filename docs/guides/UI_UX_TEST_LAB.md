# UI/UX test lab

> The lab's one command is `scripts/Run-UiTestLab.ps1` (ticket `FMSWIN-0654`). It turns the accepted UI standard into a
> repeatable review bench: every round captures the built program's windows over the reference matrix and rebuilds a
> gallery page from them, so a finding is judged against the current build, a fix is proved by a refreshed window, and
> the coverage list is one file. The owner's order: the viewer first, then all functionality - the Share Manager
> windows join the same lab with `-Program manager`, further windows join by the recipe in [Extending the lab](#extending-the-lab).

## The round

```powershell
pwsh -NoProfile -File .\scripts\Run-UiTestLab.ps1                       # the viewer step: every viewer target of the matrix
pwsh -NoProfile -File .\scripts\Run-UiTestLab.ps1 -Window settings,ask   # refresh chosen windows after a fix
pwsh -NoProfile -File .\scripts\Run-UiTestLab.ps1 -Program manager      # the Share Manager windows of the same manifest
pwsh -NoProfile -File .\scripts\Run-UiTestLab.ps1 -Program all          # the whole manifest, both programs
pwsh -NoProfile -File .\scripts\Run-UiTestLab.ps1 -Plan                 # resolve and list the round, capture nothing
```

The loop a round sits in:

1. **Run** the round (viewer step by default; `-Window` after a fix touches only the changed windows - a re-capture replaces its picture in place).
2. **Review** `temp\ui-lab\index.html`: the gallery groups every capture by window and inventory family, names its language, theme, scale and exe build, and marks absent scenes as missing.
3. **File** each finding as its own ticket (`spec-draft`), the same way the acceptance sitting did ([UI_STANDARD_ACCEPTANCE](UI_STANDARD_ACCEPTANCE.md)).
4. **Fix** it, then run the window's own gates: `scripts\Test-UiLayout.ps1 -Window <id>` for the mechanical walk (per change, never in the release).
5. **Refresh** with `-Window <id>` and re-review. The next full round re-baselines everything.

## Prerequisites

| Need | Why |
| --- | --- |
| `bin\Release` built (`.\build.ps1`), or `FMS_UI_CAPTURE_PRODUCT_DIR` pointing at a built folder | every capture starts the real program |
| unlocked interactive desktop | the capture shows real windows and takes the foreground |
| no running copy of the program | the single-instance mutex would forward to it (the round refuses) |
| a monitor at each matrix scale (100 % and 175 % today) | the window is moved to a monitor of the asked scale, never re-scaled by a program switch |
| a disposable capture profile (`fmscap*` account or Windows Sandbox), or `FMS_UI_CAPTURE_OWN_PROFILE=1` in the owner's account | captures write the program's language and theme into the settings hive; the owner's values are snapshotted and put back only with that opt-in (KIT_API 7.7, FMSWIN-0486) |
| the capture host: the first round builds `tests\Ui.Tests`; a `-NoBuild` round needs `scripts\Pack-UiKit.ps1` run once beforehand (FMSWIN-0576) | the host is the `dotnet test` process that drives and grabs the windows |

## What a round covers

Targets and matrix come from one source: [scripts/ui-standard-gallery.json](../../scripts/ui-standard-gallery.json) - it names
every target (window, entry, kind, state), the scene matrix (themes, scales, languages, set, profile), the inventory rows
each target shows, and the `notCaptured` entries that record what cannot be captured and why (a mutating route, a
machine-bound state, live High Contrast). The runner filters that manifest to the program's windows and hands it to the
capture runner's `-Manifest` mode (contract `KIT_API` 7.7, the kit's public design, ticket `FMSWIN-0393`);
a target with no command of its own is reached through the product routes of `tests\Ui.Tests\Capture\ProductRoutes.vb`,
which press only controls the program itself offers, and end at a dialog the round cancels).

The viewer step today: the `settings` window (its pages and the dialogs reached from them), the `ask` dialogs, the
`hotkeys` page, the `files` window, the `editor` window, and the `viewer` floating-chrome surface. The manager step:
`share-main`, `scheduled-manager`, `scheduled-history`, `exchange-server`. The row-by-row picture map of both steps is
the acceptance guide's Part A ([UI_STANDARD_ACCEPTANCE](UI_STANDARD_ACCEPTANCE.md)).

## Tools beside the gallery

- `scripts\Test-UiLayout.ps1 -Window <id>` - the mechanical layout walk of one window; run per change (`.claude/rules/build-release.md`).
- `scripts\Invoke-UiLayoutMatrix.ps1 -All -Ledger <file>` - the full language x scale x profile walk with a resumable ledger.
- `scripts\Measure-UiGallery.ps1` - read-only pixel studies over gallery pictures (side-by-side crops, colour counts, ink extents).
- `scripts\Measure-FileLaunch.ps1 -Exe <viewer>[, <viewer>] -File <media>[, <media>]` - the time from the start of a built viewer to
  the first picture or video on screen; two viewers run in turn, so a change of the machine's load hits both alike. It needs a
  desktop with no viewer running.
- Change control of an accepted control form stays in [UI_STANDARD_ACCEPTANCE](UI_STANDARD_ACCEPTANCE.md); the lab shows
  the current build, it does not amend the standard.

## Workspace and records

`temp\ui-lab\` holds the lab and nothing here is committed:

| Path | Content |
| --- | --- |
| `captures\*.png` + `*.json` | the pictures (eight-field name: window, entry, state, set, language, theme, scale, profile) and their sidecars (verified language and theme, exe build) |
| `index.html` | the gallery page, rebuilt at the end of every round |
| `lab-manifest.json` | the round's filtered target list - what the capture runner was actually given |
| `runs.jsonl` | one JSON line per round: time, program, windows, target and group counts, capture and gallery exit codes |

`Capture-UiWindow.ps1` also reports each accepted product capture's process ID, target, window AutomationId,
observed display scale and profile restoration result. With the own-profile opt-in, the capture host reads back
the saved values after the program exits before reporting success.

The runner is a hand-run check ([scripts/check-placement.jsonl](../../scripts/check-placement.jsonl), FMSWIN-0654): no default
or release test run starts it, and nothing above runs between releases on its own.

## Extending the lab

A window joins the lab in three pieces, and `Run-UiTestLab.ps1 -Plan` lists the result before anything is captured:

1. a non-mutating route to it - a command line the program already answers, or a `ProductRoute` in
   `tests\Ui.Tests\Capture\ProductRoutes.vb` (landing plus automation IDs; a route ends at something the round can cancel);
2. a target row in `scripts/ui-standard-gallery.json` naming the window, entry, kind, state and the inventory rows it shows;
3. when no picture can be taken without mutating owner state or machine settings, a `notCaptured` entry with the reason -
   the lab says what it does not show instead of showing a stand-in quietly.
