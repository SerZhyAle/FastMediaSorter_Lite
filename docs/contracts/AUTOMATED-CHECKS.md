# Pointer - `CHECK-VERDICT`, `CHECK-BASELINE`, `CHECK-PLACEMENT` and `BUILD-EVIDENCE`

| | |
| --- | --- |
| **Ids** | `CHECK-VERDICT`, `CHECK-BASELINE`, `CHECK-PLACEMENT`, `BUILD-EVIDENCE` |
| **Version** | **2026-11-26, FMSWIN-0415 catch-up (slice S1):** every registry row of this product named here is at the catalog's current version. `CHECK-VERDICT` 0.15 - row `0.15`: read 0.14 -> 0.15; item E (bare or parenthesized run/skipped tokens) obliges nothing: Invoke-Tests writes run=N skipped=M in parentheses and no reader here depends on the form. Nothing open. `CHECK-BASELINE` 0.12 - row reads `0.12`, unchanged since 2026-11-15. `CHECK-PLACEMENT` 0.11 - row `0.11`: no log entry since 0.11; named gaps re-read: Build-LibWebpDecoder, CollectHostState and Invoke-Tests have records, placement check PASS (87 records, exit 0), per-change none declared. Nothing open. `BUILD-EVIDENCE` 0.12 - row `partial 0.12`: read 0.11 -> 0.12; item D (disclosed UI-flow repeat) obliges nothing, no end-to-end flow retry here; rule 1 banners hold, Build-LibWebpDecoder -Check is on the helper. **FMSWIN-0417 (2026-11-26):** the rule 8 binding is written into the tag workflow (below); the row stays `partial 0.12` until a tag run has passed that step. Earlier reading (as written before 2026-11-26): read on 2026-11-15 (L0323 catch-up) at `CHECK-VERDICT` 0.14, `CHECK-PLACEMENT` 0.11 and `BUILD-EVIDENCE` 0.11 (`CHECK-BASELINE` has no registry row of this product, no role, and stays as read, 0.11); `CHECK-VERDICT` conforms in substance, `CHECK-PLACEMENT` and `BUILD-EVIDENCE` are partial on one script: `tools/Build-LibWebpDecoder.ps1 -Check` prints a verdict without `tools/lib/Verdict.ps1` and has no placement record, plus the CI half of `BUILD-EVIDENCE` rule 8 (ticket L0331, dated 2026-11-15 in the registry). Earlier reading: 0.13 / 0.11 / 0.11 / 0.10, draft (read 2026-10-20, specification 244; read at 0.12 on 2026-10-07: 0.12 adds the verdict word `NOT APPLICABLE`, `CHECK-BASELINE` 0.11 puts metric bounds out of scope, the other two are unchanged since the 2026-10-02 reading). 0.13 (2026-10-17, additive, plus a clarification of 2026-10-18) gives a test verdict line that reports counts the grammar `run=N skipped=M` and says a zero-test input is no pass unless it is `NOT APPLICABLE`; `CHECK-BASELINE`, `CHECK-PLACEMENT` and `BUILD-EVIDENCE` did not move. Owner: FastMediaSorter Android |
| **Home** | `automated-checks/README.md` in the shared contracts catalog |
| **Role here** | `CHECK-VERDICT`, `CHECK-PLACEMENT`, `BUILD-EVIDENCE`: producer and consumer - every check script under `tools/` and `tests/Integration/`, the runner `tools/Run-AllTests.ps1`, the release preflight in `tools/Release.ps1`, and `build.ps1`. `CHECK-BASELINE`: no role - no accepted debt exists |

## What this repository does to stay conformant

- **One vocabulary, one helper.** A check dot-sources `tools/lib/Verdict.ps1`: exit `0` pass, `1` a defect,
  `2` could not verify, and one last line `<ScriptName>: PASS | FAIL | COULD NOT VERIFY (..)` on the failure
  path as well. A step the caller switched off (`-SkipGo`, `-SkipTests`) is named as skipped and never counted
  as passed; in the release preflight a skipped step makes the verdict `COULD NOT VERIFY`, so the tag push
  refuses it. No check emits `3`; the reserved `4` is read as `2` by the runners.
- **`NOT APPLICABLE` (0.12) is not produced anywhere here, and the readers know it** - no check has a "work
  switched off by the caller" path of its own; the aggregators count a switched-off step as skipped, which
  0.12 item A keeps. Since 2026-10-07 (specification 183) `Invoke-ChildCheck` matches the word (true only with
  exit 0), `Test-AllNotApplicable` and `Get-AggregateCode` rank it below PASS and count such a child with the
  skipped, `Run-AllTests` and `Release.ps1` use them (a not-applicable preflight step reads like a skipped one,
  so the tag still refuses it), and a producer prints it with `Exit-NotApplicable`;
  `tests/Integration/VerdictHelper.ps1` is the fixture.
- **The 0.13 count grammar is adopted by one writer (read 2026-10-20, since 2026-10-21 specification 252).** A test
  verdict line that reports counts writes `run=N skipped=M` (run is what executed, skipped is what did not pass;
  non-negative integers), and an aggregator that counts checks, not tests, keeps rule 14's form (the 2026-10-18
  clarification). `Invoke-Tests.ps1` writes the tokens per target (`Invoke-Tests: PASS (companion ok run=14
  skipped=0)`), and a run with `run=0` is `COULD NOT VERIFY`, never a pass. `Run-AllTests.ps1` counts its child
  checks (`(4 passed)`) and keeps rule 14's form, as that clarification says; its `N tests skipped (id n)` tail is
  not bound by the tokens (registry row closed 2026-10-30, ticket 252).
  A child check that exits `0` and prints no verdict line is read as `COULD NOT VERIFY` by `Invoke-ChildCheck`
  (section 6), and `Invoke-Tests.ps1` ends as `COULD NOT VERIFY` on an unexpected error of its own.
- **Placement is declared, and held both ways.** `tools/check-placement.jsonl` carries the one
  `per-change runner: none` declaration (0.11 rule 8) and a record per check (classes `agent-closure`,
  `release`, `build`, `hand-run`; 42 records on 2026-10-07); `tools/Test-CheckPlacement.ps1` - run by every `Run-AllTests` - fails a check
  a runner runs without a record, a record whose runner does not run it, and a script that mentions the
  verdict vocabulary with no record. There is no per-change runner (no hook, no CI test job); the closest is
  `Run-AllTests`, which `CLAUDE.md` makes the step before "done". The detector is textual, so a check that
  does not use the helper would escape it - which is why `tools/Test-WindowsStoreConformance.ps1` was
  rewritten on the helper on 2026-10-07 (specification 183) and now has its record (class `build`, runner
  `publishing/msix/build-msix.ps1`).
- **Evidence about the artifact, not the source.** A check prints `<ScriptName>: subject = ..` first.
  `tools/Test-ArtifactVersion.ps1` reads the version resource of the built exes - in `build.ps1`
  before anything is deployed, and in the release preflight on the staged package and both `setup.exe` files
  against the tag - and, with `-Msix`, the Identity Version of the packed MSIX (`build-msix.ps1`). The numeric
  parts are compared, never the file-version string (`0108` is read as `108`), a comma-joined `-Path` is split,
  and a missing file or a malformed stamp is exit 2. It was **restored on 2026-10-07**: the script that stood
  there from 2026-10-03 compared the string, printed no verdict line and could not take the preflight's list.
  `-Run` (since 2026-11-26, FMSWIN-0417) is the smoke run: it starts each program with `version --json` and
  judges the answer - exit code 0, a `done` status and a version equal to the tag; a program that does not start,
  hangs past the timeout or answers something else is a failure, and `-Run` on an MSIX package is exit 2.
  `tests/Integration/ArtifactVersion.ps1` is the fixture self-test (real executables with a stamp whose `HHmm`
  is below 1000, programs that print a fixed answer, MSIX-shaped archives). Both generated artifacts have a check
  mode against their source - the site (`Build-SitePages.ps1 -Check`) and the glyph import
  (`Sync-IconGlyphs.ps1 -Check`) - run before every tag.
- **The rebuilt artifact (`BUILD-EVIDENCE` rule 8, binding 1: a smoke run in the publishing job).** The tag workflow
  checks out the tag, proves `HEAD` is its commit, rebuilds, and then - as its last step before publication - runs
  `Test-ArtifactVersion.ps1` over the staged programs, the Server edition's Share Manager and both `setup.exe`
  files, and `-Run` over the .NET 10 programs. A failure publishes nothing. What this does not prove: no test suite
  runs in that job, and the x86 fallback and the two installers are read, not executed.
  `tools/Release.ps1` refuses `-Push` on a dirty tree, so the tag carries the files the preflight judged.
- **Not held, recorded in the registry:** `BUILD-EVIDENCE` rules 4-6 need execution telemetry and none
  exists, so no run-time figure is stated in prose; rule 8 is written (above) and has not yet been executed by a
  tag run. Rule 2.13 holds for the .NET suites since 2026-10-07 - the `Skipped:` figure of each `dotnet test` summary rides on the `Run-AllTests` line -
  and, since the same day (specification 183), for the two Go suites too: both run with `-v` and count their
  `--- SKIP:` lines (`PASS (11 passed, 33 tests skipped (viewer 28, share-manager 1, worker-go 4))`). The
  registry exception for the Go suites is closed.
- **`CHECK-BASELINE`.** No baseline file, no frozen finding class. The product-naming allow-list is a reasoned
  exemption list that the check itself fails when it goes stale; it is not accepted debt and falls under
  neither of the contract's two shapes.
