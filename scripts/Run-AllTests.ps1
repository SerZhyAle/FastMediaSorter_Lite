<#
.SYNOPSIS
    Runs the automated test suites for all three programs of Fast Media Sorter & Sharing
    package and ends in one CHECK-VERDICT line.

    1. Viewer (net48 + net10)       -> tests/Lite.Tests        (dotnet test / xUnit)
    2. Share Manager (net10)        -> tests/Companion.Tests   (dotnet test / xUnit)
    2b. Malformed images (net10)    -> tests/Integration/MagickMalformedProbes.ps1 (specification 270: crafted BigTIFF/ICC/
                                       over-budget files through the mainline's Magick.NET entry points, each in
                                       its own bounded child process; reads the Debug build the viewer suite made)
    2c. File Engine Kit (net48 + net8 + net10) -> tests/FileEngineKit.Tests (dotnet test / xUnit)
    3. SFTP worker (Go)             -> the fms_companion repository (go test ./...)
    3b. Exchange server (Go)        -> exchange-server\ of this repository: its unit suite (and the
                                       manual-proof tool's module) with a 64-bit Go (the module runs
                                       once: under -race with a C compiler, plain without one), plus a
                                       GOOS=linux go vet (no Windows assumption outside the
                                       deployment layer)
    3c. Exchange conformance        -> scripts/Test-ExchangeConformance.ps1 (the generated vectors byte for byte
                                       against the generator, and exchange-probe against a server started
                                       from the binary this repository builds; loopback only)
    4. Check placement             -> scripts/Test-CheckPlacement.ps1 (the registry vs its runners)
    4b. FileDO CLI helper           -> scripts/Test-FileDoCli.ps1 (scripts/lib/FileDoCli.ps1 live + native fallback)
    4c. Release visual gate         -> tests/Integration/ReleaseVisualGate.ps1 (offline gate wiring self-test)

    5. Documentation registry       -> scripts/Test-DocRegistry.ps1 (coverage, links, style, facts)
    5b. Product naming              -> scripts/Test-ProductNaming.ps1 (no old name form without a written reason)
    5c. UI standard source scan     -> scripts/Test-UiStandard.ps1 (KIT_API 8.5 W2/W3/W8 over UI declarations and Canvas bodies)
    5d. UI kit theme keys           -> scripts/Test-KitThemeKeys.ps1 (every Theme.* key against KitPalette roles)
    5e. UI kit colour literals      -> scripts/Test-KitColourLiterals.ps1 (no colour literal in the kit
                                       sources outside the reviewed allow-list, FMSWIN-0628)
    5f. UI kit package consumption  -> scripts/Test-UiKitConsumption.ps1 (the program consumes Sza.UiKit as the
                                       versioned package from the local feed, no source reference, no fork)
    6. Published site quality       -> scripts/Test-SiteQuality.ps1 (DOC-EXTERNAL-QUALITY rules 1-7
                                       over every page the sitemap announces)
    6b. Site addresses held outside -> scripts/Test-SiteAddresses.ps1 (every address the programs, listings and
                                       READMEs hold resolves against the page set; offline)
    6c. Third-party origins         -> scripts/Test-SiteOrigins.ps1 (every outside host a published page contacts is declared,
                                       named on the privacy page and in each trust locale; offline)
    6d. Positioning and typed facts -> scripts/Test-SitePositioning.ps1 (the four components in the source's order on every declared
                                       surface, the availability matrix against the packaging files, the component in development, the
                                       editions, the language count and the platform floor; offline)
    6e. Help corpus drift           -> scripts/Build-ContextHelp.ps1 -Check (docs/help equals a fresh generation, byte for byte), with its
                                       fixtures tests/Integration/ContextHelpDriftFixtures.ps1
    6f. Store listing builder       -> tests/Integration/ListingBuilderFixtures.ps1 (21-word search-term cap, BOM export dialect)
    6g. Product picture renditions  -> scripts/Build-ProductIdentity.ps1 -Check (every rendition and the identity manifest equal a
                                       fresh generation from the master, byte for byte; PRODUCT-IDENTITY 0.1)

    These are UNIT/logic suites - fast, no network, no phone. Five live suites are opt-in:
    -Integration sends GetStatus to a RUNNING worker and validates the answer (read-only - it
    never starts a worker or touches its data), -OcrScenes drives the built mainline viewer
    over the OCR overlay scenes - minutes, a window on screen, the OCR settings borrowed and put
    back - -HtmlScenes opens a local .html in the built mainline viewer with the optional HTML
    viewer off and on (a window on screen, a real WebView2 browser process, the viewer settings
    key exported, borrowed and restored byte for byte), -AppCommandScenes drives the built viewer
    and Share Manager through their command line only (APP-COMMANDS conformance cases, a window on
    screen, the one setting AllowAppCommands borrowed and put back), and -DynAudit runs the dynamic-audit
    campaign of specification 209 (self-test, control run, measured scenes against an isolated
    profile; hours, injected input), so none of them is ever part of a default run.

    Every suite runs whatever the one before it returned, and the summary names all of them with its duration.

    Order (FMSWIN-1620): the cheap script gates first, one after another; then three lanes at the same time -
    .NET (the test projects, the malformed images and the context-help gate, which loads the DLLs those
    builds write), Go, and the slow script gates - each a child run of this script whose log is printed when
    it ends; then the opt-in live suites. The lanes run one after another instead with -Serial, or when less
    than 12 GB of memory is free (no run takes half the host).

    UI form checks are NOT part of this run (owner decision 2026-11-13). A test that judges how a form or
    control looks or behaves on screen - layout, scale factors, clicks, keys, focus, painted pixels - carries
    the xUnit traits Kind=UiForm and Form=<type>, and both .NET suites run with --filter "Kind!=UiForm".
    The UI kit suite also runs without Kind=UiLayout and Kind=UiTiming.
    They run per change instead, only for the forms a change creates or edits:
    the per-change script scripts/Test-UiForms with -Forms <type>[,<type>..]. -UiAll brings every one of them back into this run.

.PARAMETER Only
    Run only these suites, by the ids the verdict line names (`-Only viewer,site`). The verdict line starts
    with PARTIAL and says how many of the default suites ran: a partial run is never a full PASS. An unknown id
    answers COULD NOT VERIFY and lists the known ones. Naming a live suite switches it on.

.PARAMETER Serial
    Run the lanes one after another in this process.

.PARAMETER LaneResult
    Internal: a lane child writes its rows to this file and prints no summary.

.PARAMETER Integration
    Also run tests/Integration/WorkerRoundTrip.ps1 (needs a running worker - start the Share
    Manager first; without one the suite is COULD NOT VERIFY, not a pass).

.PARAMETER OcrScenes
    Also run tests/Integration/OcrOverlayScenes.ps1 (needs a built bin\Release viewer and no
    viewer running; about 45 s per scene).

.PARAMETER HtmlScenes
    Also run tests/Integration/HtmlViewerScenes.ps1 (specification 275, work package W10: needs a
    built bin\Release viewer with the HTML payload, an unlocked desktop, an installed WebView2 Runtime
    and no viewer running; scenes S1-S9, about three minutes). Without any of them the suite is
    COULD NOT VERIFY.

.PARAMETER AppCommandScenes
    Also run tests/Integration/AppCommandScenes.ps1 (ticket L0320, APP-COMMANDS 0.1 section 4: the live
    half of the conformance cases C1-C13 - needs built bin\Release programs, an interactive desktop and
    no viewer or Share Manager running; the net48 scene needs the x86 exe beside them). Without any of
    them the suite is COULD NOT VERIFY. The decision half of every case is a unit fact in the viewer
    and Share Manager suites and runs by default.

.PARAMETER DynAudit
    Also run scripts/dynaudit/DynAudit.ps1 (specification 209: the dynamic-audit campaign -
    self-test, control run, then the measured scenes of the catalog against an isolated
    profile). It drives a real interactive session of the built viewer (injected keys,
    clipboard, storms), so without -Confirm quiet-session and a quiet machine it answers
    COULD NOT VERIFY, never a pass - an opt-in hand-run switch, never a default run.

.PARAMETER UiAll
    Also run every UI form check (Kind=UiForm) inside the viewer and Share Manager suites. Only on the
    owner's explicit request; the release and the default run leave them out.

.PARAMETER SkipGo
    Skip the Go worker suite. It is reported as SKIPPED, never as passed.

.PARAMETER SkipExchangeGo
    Skip the exchange server's Go suite and its conformance check (vectors and probe). Each is reported
    as SKIPPED, never as passed. Without a
    64-bit Go the suite is COULD NOT VERIFY (exit 2), also never a pass.

.PARAMETER WorkerRepo
    The fms_companion checkout. Default: FMS_WORKER_REPO, else the fms_companion folder beside
    this repository.

.OUTPUTS
    Exit codes (CHECK-VERDICT):
      0 - every suite that ran passed (a suite switched off with -SkipGo is named as skipped);
      1 - a suite ran and failed;
      2 - could not verify: a suite could not run (missing project, dotnet, go.exe, worker
          repository, live worker, built viewer) and nothing ran and failed.
    The last line is `Run-AllTests: PASS (11 passed, skipped: worker-go, 1 test skipped (share-manager 1))`
    or the FAIL / COULD NOT VERIFY form naming the suites that decided it. A skipped STEP is named
    after `skipped:`; a skipped TEST is counted separately, because `dotnet test` and `go test` exit 0
    over a skip (CHECK-VERDICT rule 13) - the .NET suites by their `Skipped:` figure, the two Go suites
    by their `--- SKIP:` lines (they run with -v for it; a skipped subtest counts as a test). A suite that
    answers NOT APPLICABLE is counted with the skipped, never the passed (rule 14, section 10 item A).

.EXAMPLE
    .\scripts\Run-AllTests.ps1
    .\scripts\Run-AllTests.ps1 -Integration -SkipGo
    .\scripts\Run-AllTests.ps1 -Only share-manager
#>
param(
    [switch]$Integration,
    [switch]$OcrScenes,
    [switch]$HtmlScenes,
    [switch]$AppCommandScenes,
    [switch]$DynAudit,
    [switch]$UiAll,
    [switch]$SkipGo,
    [switch]$SkipExchangeGo,
    [string]$WorkerRepo = '',
    [string[]]$Only = @(),
    [switch]$Serial,
    [string]$LaneResult = ''
)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
. (Join-Path $PSScriptRoot 'lib\Verdict.ps1')
. (Join-Path $PSScriptRoot 'lib\FileDoCli.ps1')

# An unexpected terminating error in the runner itself must not surface as exit 1, which reads as
# "a suite failed".
trap {
    Write-Host "  $($_.Exception.Message)"
    Exit-Verdict 'Run-AllTests' 2 'the runner itself failed'
}

if (-not $WorkerRepo) { $WorkerRepo = $env:FMS_WORKER_REPO }
if (-not $WorkerRepo) { $WorkerRepo = Join-Path (Split-Path $root -Parent) 'fms_companion' }

# Every suite id and the lane it runs in. A suite added below goes here too.
$lanes = [ordered]@{
    cheap  = @('input-freshness', 'server-share-payload', 'installer-stage-filter', 'listing-builder', 'placement',
               'release-visual-gate', 'documentation', 'ui-standard', 'kit-theme-keys', 'kit-colour-literals',
               'uikit-consumption', 'site-addresses', 'site-origins', 'product-identity')
    dotnet = @('viewer', 'share-manager', 'ui-kit', 'fileengine-kit', 'malformed-images', 'context-help')
    go     = @('worker-go', 'exchange-go', 'exchange-conformance')
    script = @('feature-gates-fixture', 'installer-component-parity', 'filedo-cli', 'naming', 'site',
               'site-positioning', 'context-help-drift', 'context-help-drift-fixtures')
    live   = @()
}
$defaultIds = @($lanes.Values | ForEach-Object { $_ })
$liveSwitched = @()
if ($Integration) { $liveSwitched += 'share-identity', 'share-helper-logic', 'worker-ipc' }
if ($OcrScenes)   { $liveSwitched += 'ocr-scenes' }
if ($HtmlScenes)  { $liveSwitched += 'html-scenes' }
if ($AppCommandScenes) { $liveSwitched += 'app-command-scenes' }
if ($DynAudit)     { $liveSwitched += 'dynaudit' }
$liveIds = @('share-identity', 'share-helper-logic', 'worker-ipc', 'ocr-scenes', 'html-scenes', 'app-command-scenes', 'dynaudit')

# `pwsh -File` hands `-Only a,b` over as one string.
$Only = @($Only | ForEach-Object { $_ -split ',' } | ForEach-Object { $_.Trim() } | Where-Object { $_ })
$unknownIds = @($Only | Where-Object { $_ -notin $defaultIds -and $_ -notin $liveIds })
if ($unknownIds.Count) {
    Exit-Verdict 'Run-AllTests' 2 "unknown suite $($unknownIds -join ', '); known: $(($defaultIds + $liveIds) -join ', ')"
}
$selected = if ($Only.Count) { $Only } else { $defaultIds + $liveSwitched }
$lanes.live = @($liveIds | Where-Object { $_ -in $selected })
$uiNote = if ($UiAll) { 'UI form checks included' } else { 'UI form checks left out (they run per change)' }
if (-not $LaneResult) {
    $partialNote = if ($Only.Count) { 'PARTIAL run; ' } else { '' }
    Write-Subject 'Run-AllTests' "$partialNote$($selected -join ', '); $uiNote; $(Get-TreeLabel $root)"
}
$total = [Diagnostics.Stopwatch]::StartNew()

# One row per suite. Code: 0 / 1 / 2, or $null for a suite the caller switched off. SkippedTests is the
# number of tests a .NET suite skipped (CHECK-VERDICT rule 13: the verdict line carries it); NotApplicable
# is a script suite that answered NOT APPLICABLE (exit 0, counted with the skipped, never the passed).
$results = [System.Collections.Generic.List[object]]::new()

function Add-Result([string]$id, [string]$name, $code, [string]$detail, [int]$skippedTests = 0, [bool]$notApplicable = $false) {
    $seconds = if ($null -eq $code) { $null } else { [Math]::Round($script:suiteWatch.Elapsed.TotalSeconds, 1) }
    $results.Add([pscustomobject]@{ Id = $id; Suite = $name; Code = $code; Detail = $detail; SkippedTests = $skippedTests; NotApplicable = $notApplicable; Seconds = $seconds })
}

# Whether the suite belongs to the pass being run; starts its clock when it does.
$script:active = @()
$script:suiteWatch = [Diagnostics.Stopwatch]::StartNew()
function Test-Suite([string]$id) {
    if ($id -notin $script:active) { return $false }
    $script:suiteWatch.Restart()
    return $true
}

function Invoke-DotnetTest([string]$id, [string]$name, [string]$proj, [string]$extraFilter = '') {
    if (-not (Test-Suite $id)) { return }
    Write-Host "`n=== $name ($proj) ===" -ForegroundColor Cyan
    if (-not (Test-FileDoPath -Path $proj -PathType Leaf)) { Add-Result $id $name 2 'project not found'; return }
    if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) { Add-Result $id $name 2 'dotnet not found'; return }
    $prevEap = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'   # dotnet writes warnings to stderr; they are output here
    try {
        # UI form checks run per change (the per-change UI form script), not here, unless -UiAll asks for them.
        $filterParts = @()
        if (-not $UiAll) { $filterParts += 'Kind!=UiForm' }
        if ($extraFilter) { $filterParts += $extraFilter }
        $filterArgs = if ($filterParts.Count -gt 0) { @('--filter', ($filterParts -join '&')) } else { @() }
        $log = @(& dotnet test $proj -v minimal --nologo @filterArgs 2>&1 | ForEach-Object { $t = "$_"; Write-Host $t; $t })
        $exit = $LASTEXITCODE
    } finally {
        $ErrorActionPreference = $prevEap
    }

    # A multi-targeted project (Lite.Tests runs under BOTH net48 and net10) prints one
    # result line PER framework. Summarize every one of them - taking just the first
    # would silently drop a whole runtime's numbers from the summary.
    $lines = @($log | Select-String -Pattern 'Passed!|Failed!')
    $detail = "exit $exit"
    $skippedTests = 0
    if ($lines.Count -gt 0) {
        $parts = foreach ($l in $lines) {
            $text = $l.ToString()
            $counts = if ($text -match '(Failed:\s*\d+,\s*Passed:\s*\d+,\s*Skipped:\s*\d+,\s*Total:\s*\d+)') { $Matches[1] } else { $text.Trim() }
            if ($text -match 'Skipped:\s*(\d+)') { $skippedTests += [int]$Matches[1] }
            $tfm = if ($text -match '\(([^)]+)\)\s*$') { $Matches[1] } else { '' }
            if ($tfm) { "[$tfm] $counts" } else { $counts }
        }
        $detail = ($parts -join '  |  ')
    }
    if ($exit -ne 0) { Add-Result $id $name 1 $detail $skippedTests; return }
    # Exit 0 with no result line means no test ran - nothing was inspected.
    if ($lines.Count -eq 0) { Add-Result $id $name 2 'dotnet test reported no test run'; return }
    Add-Result $id $name 0 $detail $skippedTests
}

function Invoke-ScriptSuite([string]$id, [string]$name, [string]$script, [string[]]$arguments = @()) {
    if (-not (Test-Suite $id)) { return }
    Write-Host "`n=== $name ($script) ===" -ForegroundColor Cyan
    $r = Invoke-ChildCheck $script $arguments
    Add-Result $id $name $r.Code $r.Verdict 0 $r.NotApplicable
}

# A stale kit package would be tested in place of its sources: stop before any suite (FMSWIN-1617).
# A lane child trusts its parent's answer, and a selection that builds nothing does not need one.
if (-not $LaneResult -and @($selected | Where-Object { $_ -in $lanes.dotnet }).Count) {
    $fresh = Invoke-ChildCheck (Join-Path $PSScriptRoot 'Test-InputFreshness.ps1')
    if ($fresh.Code -ne 0) { Exit-Verdict 'Run-AllTests' $fresh.Code $fresh.Verdict }
}

# Every suite in one place; a pass runs those of them that $script:active names, in this order.
function Invoke-Suites {
Invoke-ScriptSuite 'input-freshness' 'Input freshness fixtures (FMSWIN-1617)' (Join-Path $PSScriptRoot 'Test-InputFreshness.ps1') @('-SelfTest')

# --- 1 & 2: .NET suites -------------------------------------------------------
# The viewer suite is multi-targeted: the same linked sources are tested under BOTH
# shipped runtimes (net48 = FastMediaSorter_x86.exe, net10 = the x64 mainline).
Invoke-DotnetTest 'viewer'        'Viewer (net48 + net10)' (Join-Path $root 'tests\Lite.Tests\Lite.Tests.vbproj')
Invoke-DotnetTest 'share-manager' 'Share Manager (net10)'  (Join-Path $root 'tests\Companion.Tests\Companion.Tests.vbproj')
Invoke-DotnetTest 'ui-kit'        'UI kit (net10)'         (Join-Path $root 'tests\Ui.Tests\Ui.Tests.vbproj') 'Kind!=UiLayout&Kind!=UiTiming'
Invoke-DotnetTest 'fileengine-kit' 'File Engine Kit (net48 + net8 + net10)' (Join-Path $root 'tests\FileEngineKit.Tests\FileEngineKit.Tests.vbproj')

# --- 2b: malformed images through the real decoder (specification 270 section 5) ---------
# Loads the Lite.Tests build the viewer suite just made; each crafted file runs in its own child process,
# so a hang or a native fault is a FAIL of this suite, never the end of the run.
Invoke-ScriptSuite 'malformed-images' 'Malformed images (Magick.NET, bounded children)' (Join-Path $root 'tests\Integration\MagickMalformedProbes.ps1')

# CHECK-VERDICT rule 13 for the Go suites: plain `go test` prints a pass over a skipped test, so both suites run
# with -v and every `--- SKIP:` line (a test or a subtest) is counted. -v adds two kinds of line nobody reads
# on a green run - `=== RUN` and `--- PASS` - and they are the ones left out of the echo, so the console reads as
# it did before; the log handed to the counters is whole.
$goVerboseNoise = '^\s*(=== (RUN|PAUSE|CONT|NAME)\b|--- PASS:)'
function Get-GoSkippedTestCount([string[]]$log) {
    return @($log | Select-String -Pattern '^\s*--- SKIP:').Count
}

# --- 3: Go worker suite -------------------------------------------------------
if (-not (Test-Suite 'worker-go')) {
} elseif ($SkipGo) {
    Add-Result 'worker-go' 'SFTP worker (Go)' $null 'skipped by -SkipGo'
} else {
    Write-Host "`n=== SFTP worker (Go) ($WorkerRepo) ===" -ForegroundColor Cyan
    $go = (Get-Command go -ErrorAction SilentlyContinue).Source
    if (-not $go) { $go = Join-Path $env:ProgramFiles 'Go\bin\go.exe' }
    if (-not (Test-FileDoPath -Path $WorkerRepo -PathType Container)) {
        Add-Result 'worker-go' 'SFTP worker (Go)' 2 "repository not found ($WorkerRepo; pass -WorkerRepo or set FMS_WORKER_REPO)"
    } elseif (-not (Test-FileDoPath -Path $go -PathType Leaf)) {
        Add-Result 'worker-go' 'SFTP worker (Go)' 2 'go.exe not found'
    } else {
        Push-Location $WorkerRepo
        $prevEap = $ErrorActionPreference
        $ErrorActionPreference = 'Continue'
        try {
            $log = @(& $go test -v './...' 2>&1 | ForEach-Object { $t = "$_"; if ($t -notmatch $goVerboseNoise) { Write-Host $t }; $t })
            $exit = $LASTEXITCODE
        } finally {
            $ErrorActionPreference = $prevEap
            Pop-Location
        }
        $okCount   = @($log | Select-String -Pattern '^ok\s').Count
        $failCount = @($log | Select-String -Pattern '^(FAIL|--- FAIL)').Count
        $noTest    = @($log | Select-String -Pattern 'no test files').Count
        $skippedGo = Get-GoSkippedTestCount $log
        $detail = "$okCount pkg ok, $failCount fail, $noTest pkg without tests"
        if ($skippedGo) { $detail += ", $skippedGo $(if ($skippedGo -eq 1) { 'test' } else { 'tests' }) skipped" }
        $code = if ($exit -ne 0) { 1 } elseif ($okCount -eq 0) { 2 } else { 0 }
        if ($code -eq 2) { $detail = "go test reported no package tested; $detail" }
        Add-Result 'worker-go' 'SFTP worker (Go)' $code $detail $skippedGo
    }
}

# --- 3b: the exchange server's Go suite (specification 133, ticket 135) --------
# Its module lives in THIS repository. A 64-bit Go is resolved explicitly: the `go` first on PATH
# can be the 32-bit toolchain, and the suite must run (and the amd64 binary build) the way the
# shipped exe does. No Go is "could not verify", never a pass.
function Resolve-Go64 {
    $candidates = @()
    foreach ($base in @($env:ProgramW6432, $env:ProgramFiles)) {
        if ($base) {
            $p = Join-Path $base 'Go\bin\go.exe'
            if (Test-FileDoPath -Path $p -PathType Leaf) { $candidates += $p }
        }
    }
    foreach ($c in @(Get-Command go -All -ErrorAction SilentlyContinue)) { $candidates += $c.Source }
    foreach ($c in ($candidates | Select-Object -Unique)) {
        $arch = $null
        try { $arch = (& $c env GOHOSTARCH 2>$null) } catch { }
        if ($arch -eq 'amd64') { return $c }
    }
    return $null
}

# Run one go command in a directory with temporary environment variables; returns exit and output.
function Invoke-GoStep([string]$go, [string]$dir, [hashtable]$envVars, [string[]]$goArgs) {
    $saved = @{}
    foreach ($k in $envVars.Keys) { $saved[$k] = [Environment]::GetEnvironmentVariable($k, 'Process'); [Environment]::SetEnvironmentVariable($k, $envVars[$k], 'Process') }
    Push-Location $dir
    $prevEap = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        $log = @(& $go @goArgs 2>&1 | ForEach-Object { $t = "$_"; if ($t -notmatch $goVerboseNoise) { Write-Host $t }; $t })
        return [pscustomobject]@{ Exit = $LASTEXITCODE; Log = $log }
    } finally {
        $ErrorActionPreference = $prevEap
        Pop-Location
        foreach ($k in $saved.Keys) { [Environment]::SetEnvironmentVariable($k, $saved[$k], 'Process') }
    }
}

if (-not (Test-Suite 'exchange-go')) {
} elseif ($SkipExchangeGo) {
    Add-Result 'exchange-go' 'Exchange server (Go)' $null 'skipped by -SkipExchangeGo'
} else {
    $exchangeDir = Join-Path $root 'exchange-server'
    Write-Host "`n=== Exchange server (Go) ($exchangeDir) ===" -ForegroundColor Cyan
    $go64 = Resolve-Go64
    if (-not (Test-FileDoPath -Path (Join-Path $exchangeDir 'go.mod') -PathType Leaf)) {
        Add-Result 'exchange-go' 'Exchange server (Go)' 2 'exchange-server\go.mod not found'
    } elseif (-not $go64) {
        Add-Result 'exchange-go' 'Exchange server (Go)' 2 'no 64-bit go.exe found'
    } else {
        $amd64 = @{ GOARCH = 'amd64'; CGO_ENABLED = '0'; GOFLAGS = '' }
        $steps = @(
            @{ Name = 'module';       Dir = $exchangeDir;                                  Env = $amd64;                                   Args = @('test', '-v', '-count=1', './...') },
            @{ Name = 'manual proof'; Dir = (Join-Path $exchangeDir 'cmd\exchange-fakeproducer'); Env = $amd64;                            Args = @('test', '-v', '-count=1', './...') },
            @{ Name = 'linux vet';    Dir = $exchangeDir;                                  Env = @{ GOOS = 'linux'; GOARCH = 'amd64'; CGO_ENABLED = '0'; GOFLAGS = '' }; Args = @('vet', './...') }
        )
        # The race detector needs cgo and a C compiler (MinGW-w64: `winget install BrechtSanders.WinLibs.POSIX.UCRT`).
        # With one the module's only test run is the race run; without one it runs plain and the detail line says
        # so - never silently absent. Both builds select the same packages and test files (FMSWIN-1628: no
        # race or cgo build constraint in the module), so a second, plain run would add nothing.
        $gccDir = $null
        $gccCmd = Get-Command gcc -ErrorAction SilentlyContinue
        if ($gccCmd) { $gccDir = Split-Path $gccCmd.Source } else {
            $pkgRoot = Join-Path $env:LOCALAPPDATA 'Microsoft\WinGet\Packages'
            if (Test-FileDoPath -Path $pkgRoot -PathType Container) {
                $found = Get-FileDoFiles -Path $pkgRoot -Name 'gcc.exe' -Limit 1 | Select-Object -First 1
                if ($found) { $gccDir = Split-Path -Parent $found.fullPath }
            }
        }
        $raceNote = 'race not run (no C compiler)'
        if ($gccDir) {
            $raceNote = 'race ok'
            $steps[0] = @{ Name = 'race'; Dir = $exchangeDir; Env = @{ GOARCH = 'amd64'; CGO_ENABLED = '1'; GOFLAGS = ''; PATH = "$gccDir;$($env:PATH)" }; Args = @('test', '-race', '-v', '-count=1', './...') }
        }
        $okCount = 0; $failCount = 0; $skippedGo = 0; $worst = 0; $parts = @()
        foreach ($s in $steps) {
            Write-Host "--- $($s.Name)" -ForegroundColor DarkCyan
            $r = Invoke-GoStep $go64 $s.Dir $s.Env $s.Args
            $ok   = @($r.Log | Select-String -Pattern '^ok\s').Count
            $fail = @($r.Log | Select-String -Pattern '^(FAIL|--- FAIL)').Count
            if ($s.Args[0] -eq 'test') { $okCount += $ok; $failCount += $fail; $skippedGo += (Get-GoSkippedTestCount $r.Log) }
            if ($r.Exit -ne 0) { $worst = 1; $parts += "$($s.Name) failed" }
            elseif ($s.Args[0] -eq 'test' -and $ok -eq 0) { if ($worst -eq 0) { $worst = 2 }; $parts += "$($s.Name): no package tested" }
        }
        $detail = "$okCount pkg ok, $failCount fail" + $(if ($skippedGo) { ", $skippedGo $(if ($skippedGo -eq 1) { 'test' } else { 'tests' }) skipped" } else { '' }) +
                  $(if ($parts.Count) { '; ' + ($parts -join '; ') } else { "; linux vet ok; $raceNote" })
        Add-Result 'exchange-go' 'Exchange server (Go)' $worst $detail $skippedGo
    }
}

# --- 3c: the exchange conformance evidence (ticket 205) -------------------------
# The vectors the generator produces and the probe against a server built from this module. It runs
# its own 64-bit Go resolution and answers COULD NOT VERIFY without one; -SkipExchangeGo switches it
# off with the suite it belongs to.
if ($SkipExchangeGo) {
    if (Test-Suite 'exchange-conformance') { Add-Result 'exchange-conformance' 'Exchange conformance' $null 'skipped by -SkipExchangeGo' }
} else {
    Invoke-ScriptSuite 'exchange-conformance' 'Exchange conformance (vectors, probe)' (Join-Path $root 'scripts\Test-ExchangeConformance.ps1')
}

# --- 4: the placement registry against its runners ----------------------------
Invoke-ScriptSuite 'feature-gates-fixture' 'Feature gate fixtures (206)' (Join-Path $root 'scripts\Test-FeatureGatesFixture.ps1')
Invoke-ScriptSuite 'server-share-payload' 'Server sharing payload parity fixture (L0307)' (Join-Path $root 'tests\Integration\ServerSharePayload.ps1')
Invoke-ScriptSuite 'installer-stage-filter' 'Installer stage filter fixture (L0307)' (Join-Path $root 'tests\Integration\InstallerStageFilter.ps1')
Invoke-ScriptSuite 'installer-component-parity' 'Installer component parity: User and Server setups against the component map, staged payloads and ISCC (L0307)' (Join-Path $root 'tests\Integration\InstallerComponentParity.ps1')
Invoke-ScriptSuite 'listing-builder' 'Store listing builder fixtures: search-term word cap and BOM export round trip (L0331)' (Join-Path $root 'tests\Integration\ListingBuilderFixtures.ps1')

Invoke-ScriptSuite 'filedo-cli' 'FileDO CLI helper self-test (FMSWIN-0865)' (Join-Path $root 'scripts\Test-FileDoCli.ps1')
Invoke-ScriptSuite 'placement' 'Check placement' (Join-Path $root 'scripts\Test-CheckPlacement.ps1')
Invoke-ScriptSuite 'release-visual-gate' 'Release visual gate offline regression (FMSWIN-1019)' (Join-Path $root 'tests\Integration\ReleaseVisualGate.ps1')

Invoke-ScriptSuite 'documentation' 'Documentation registry' (Join-Path $root 'scripts\Test-DocRegistry.ps1')
Invoke-ScriptSuite 'naming' 'Product naming' (Join-Path $root 'scripts\Test-ProductNaming.ps1')
Invoke-ScriptSuite 'ui-standard' 'UI standard source scan (W2/W3/W8, FMSWIN-0536)' (Join-Path $root 'scripts\Test-UiStandard.ps1')
Invoke-ScriptSuite 'kit-theme-keys' 'UI kit theme resource keys (FMSWIN-0609)' (Join-Path $root 'scripts\Test-KitThemeKeys.ps1')
Invoke-ScriptSuite 'kit-colour-literals' 'UI kit colour literals (FMSWIN-0628)' (Join-Path $root 'scripts\Test-KitColourLiterals.ps1')
Invoke-ScriptSuite 'uikit-consumption' 'UI kit package consumption (FMSWIN-0577)' (Join-Path $root 'scripts\Test-UiKitConsumption.ps1')

Invoke-ScriptSuite 'site' 'Published site quality' (Join-Path $root 'scripts\Test-SiteQuality.ps1')
Invoke-ScriptSuite 'site-addresses' 'Site addresses held outside the site' (Join-Path $root 'scripts\Test-SiteAddresses.ps1')
Invoke-ScriptSuite 'site-origins' 'Third-party origins of the site' (Join-Path $root 'scripts\Test-SiteOrigins.ps1')
Invoke-ScriptSuite 'site-positioning' 'Positioning source and typed facts of the site' (Join-Path $root 'scripts\Test-SitePositioning.ps1')
Invoke-ScriptSuite 'context-help' 'In-app context help (F1, ?)' (Join-Path $root 'scripts\Test-ContextHelp.ps1')
Invoke-ScriptSuite 'context-help-drift' 'Help corpus equals a fresh generation (DOC-INTERNAL 0.12 W, L0331)' (Join-Path $root 'scripts\Build-ContextHelp.ps1') @('-Check')
Invoke-ScriptSuite 'context-help-drift-fixtures' 'Help drift check fixtures (L0331)' (Join-Path $root 'tests\Integration\ContextHelpDriftFixtures.ps1')
Invoke-ScriptSuite 'product-identity' 'Windows picture renditions and their family catalog hash (PRODUCT-IDENTITY section 3.3)' (Join-Path $root 'scripts\Build-ProductIdentity.ps1') @('-Check')

# --- optional live suites (switched on by their switch or by -Only) -------------
    Invoke-ScriptSuite 'share-identity' 'Share identity migration' (Join-Path $root 'tests\Integration\ShareIdentityMigration.ps1')
    Invoke-ScriptSuite 'share-helper-logic' 'Share helper ledger and lock logic' (Join-Path $root 'tests\Integration\ShareServiceHelperLogic.ps1')
    Invoke-ScriptSuite 'worker-ipc'     'Live IPC round-trip'      (Join-Path $root 'tests\Integration\WorkerRoundTrip.ps1')
    Invoke-ScriptSuite 'ocr-scenes' 'OCR overlay scenes' (Join-Path $root 'tests\Integration\OcrOverlayScenes.ps1')
    Invoke-ScriptSuite 'html-scenes' 'HTML viewer scenes' (Join-Path $root 'tests\Integration\HtmlViewerScenes.ps1')
    Invoke-ScriptSuite 'app-command-scenes' 'APP-COMMANDS conformance scenes (live)' (Join-Path $root 'tests\Integration\AppCommandScenes.ps1')
    Invoke-ScriptSuite 'dynaudit' 'Dynamic audit campaign' (Join-Path $root 'scripts\dynaudit\DynAudit.ps1')
}

# Runs the three lanes at the same time, each as a child of this script, and adds their rows.
function Invoke-Lanes([string[]]$names) {
    $dir = Join-Path ([IO.Path]::GetTempPath()) ('fms-run-all-' + [guid]::NewGuid().ToString('N').Substring(0, 8))
    [void][IO.Directory]::CreateDirectory($dir)
    $pwsh = (Get-Process -Id $PID).Path # native: in-memory self-process path for current PID
    $running = [System.Collections.Generic.List[object]]::new()
    try {
        foreach ($name in $names) {
            $ids = @($lanes[$name] | Where-Object { $_ -in $selected })
            $lane = @{ Name = $name; Ids = $ids; Log = Join-Path $dir "$name.log"; Err = Join-Path $dir "$name.err"; Result = Join-Path $dir "$name.json" }
            $childArgs = @('-NoProfile', '-File', "`"$PSCommandPath`"", '-Only', ($ids -join ','), '-LaneResult', "`"$($lane.Result)`"", '-WorkerRepo', "`"$($WorkerRepo.TrimEnd('\'))`"")
            if ($UiAll)          { $childArgs += '-UiAll' }
            if ($SkipGo)         { $childArgs += '-SkipGo' }
            if ($SkipExchangeGo) { $childArgs += '-SkipExchangeGo' }
            Write-Host "`n>>> lane $name started: $($ids -join ', ')" -ForegroundColor Cyan
            $lane.Watch = [Diagnostics.Stopwatch]::StartNew()
            $lane.Process = Start-Process -FilePath $pwsh -ArgumentList $childArgs -NoNewWindow -PassThru -RedirectStandardOutput $lane.Log -RedirectStandardError $lane.Err # native: concurrent child with redirected output
            $running.Add($lane)
        }
        while ($running.Count) {
            foreach ($lane in @($running)) {
                if (-not $lane.Process.WaitForExit(500)) { continue }
                [void]$running.Remove($lane)
                Write-Host "`n>>> lane $($lane.Name) ended after $([Math]::Round($lane.Watch.Elapsed.TotalSeconds, 1)) s" -ForegroundColor Cyan
                foreach ($file in $lane.Log, $lane.Err) {
                    if ([IO.File]::Exists($file)) { Get-Content -LiteralPath $file | ForEach-Object { Write-Host $_ } } # native: streamed echo of a child log
                }
                $rows = @()
                if ([IO.File]::Exists($lane.Result)) { $rows = @(Get-Content -LiteralPath $lane.Result -Raw | ConvertFrom-Json) } # native: own temp file
                foreach ($row in $rows) { $results.Add($row) }
                foreach ($id in $lane.Ids) {
                    if ($id -notin @($rows | ForEach-Object Id)) {
                        $results.Add([pscustomobject]@{ Id = $id; Suite = $id; Code = 2; Detail = "lane $($lane.Name) ended without a result for it"; SkippedTests = 0; NotApplicable = $false; Seconds = $null })
                    }
                }
            }
        }
    } finally {
        foreach ($lane in $running) { try { $lane.Process.Kill($true) } catch { } }
        try { [IO.Directory]::Delete($dir, $true) } catch { } # native: own temp folder
    }
}

if ($LaneResult) {
    $script:active = $selected
    Invoke-Suites
    [IO.File]::WriteAllText($LaneResult, (ConvertTo-Json -InputObject @($results) -Depth 3)) # native: own temp file
    exit 0
}

$script:active = @($lanes.cheap | Where-Object { $_ -in $selected })
Invoke-Suites

$heavy = @('dotnet', 'go', 'script' | Where-Object { $name = $_; @($lanes[$name] | Where-Object { $_ -in $selected }).Count })
$parallel = $heavy.Count -gt 0 -and -not $Serial
if ($parallel) {
    $freeGb = (Get-CimInstance Win32_OperatingSystem).FreePhysicalMemory / 1MB # native: free physical memory (KB)
    if ($freeGb -lt 12) {
        Write-Host ("`nOnly {0:N1} GB of memory is free: the lanes run one after another." -f $freeGb) -ForegroundColor Yellow
        $parallel = $false
    }
}
if ($parallel) {
    Invoke-Lanes $heavy
} else {
    foreach ($name in $heavy) {
        $script:active = @($lanes[$name] | Where-Object { $_ -in $selected })
        Invoke-Suites
    }
}
if ($lanes.live.Count) {
    $script:active = $lanes.live
    Invoke-Suites
}

# --- summary ------------------------------------------------------------------
Write-Host "`n================ TEST SUMMARY ================" -ForegroundColor Yellow
$results | Format-Table -AutoSize @(
    @{ L = 'Suite'; E = { $_.Suite } },
    @{ L = 'Result'; E = { if ($null -eq $_.Code) { 'SKIPPED' } elseif ($_.NotApplicable) { Get-NotApplicableWord } else { Get-VerdictWord $_.Code } } },
    @{ L = 'Seconds'; E = { $_.Seconds } },
    @{ L = 'Detail'; E = { $_.Detail } }
) | Out-String | Write-Host

$ran     = @($results | Where-Object { $null -ne $_.Code })
$failed  = @($ran | Where-Object { $_.Code -eq 1 })
$unknown = @($ran | Where-Object { $_.Code -eq 2 })
# A suite that answered NOT APPLICABLE ran with exit 0 but inspected nothing: counted with the skipped.
$passed  = @($ran | Where-Object { $_.Code -eq 0 -and -not $_.NotApplicable })
$skipped = @($results | Where-Object { $null -eq $_.Code -or $_.NotApplicable })
$skippedTests = @($results | Where-Object { $_.SkippedTests -gt 0 })

$parts = @()
if ($Only.Count) {
    $defaultRun = @($results | Where-Object { $_.Id -in $defaultIds }).Count
    $parts += "PARTIAL run, $defaultRun of $($defaultIds.Count) default suites"
}
if ($failed.Count)  { $parts += 'failed: ' + (($failed | ForEach-Object Id) -join ', ') }
if ($unknown.Count) { $parts += 'not verified: ' + (($unknown | ForEach-Object Id) -join ', ') }
$parts += "$($passed.Count) passed"
# Positive evidence for the release preflight (FMSWIN-1627): only a default run whose site suite inspected and passed.
if (-not $Only.Count -and @($passed | Where-Object { $_.Id -eq 'site' }).Count -eq 1) { $parts += 'site-quality covered' }
if ($skipped.Count) { $parts += 'skipped: ' + (($skipped | ForEach-Object { if ($_.NotApplicable) { "$($_.Id) (not applicable)" } else { $_.Id } }) -join ', ') }
# CHECK-VERDICT rule 13: a bare PASS over a skipped test is not a clean verdict, so the count rides on the line.
if ($skippedTests.Count) {
    $skippedSum = ($skippedTests | Measure-Object SkippedTests -Sum).Sum
    $parts += "$skippedSum $(if ($skippedSum -eq 1) { 'test' } else { 'tests' }) skipped ($(($skippedTests | ForEach-Object { "$($_.Id) $($_.SkippedTests)" }) -join ', '))"
}

$parts += "$([Math]::Round($total.Elapsed.TotalSeconds, 1)) s"

$code = Get-AggregateCode @($ran | ForEach-Object Code)
# CHECK-VERDICT 2.14 / 10 A.4: when every suite the run quotes answered NOT APPLICABLE, so does the run.
$word = if ($code -eq 0 -and (Test-AllNotApplicable $ran)) { Get-NotApplicableWord } else { '' }
Exit-Verdict 'Run-AllTests' $code ($parts -join ', ') $word
