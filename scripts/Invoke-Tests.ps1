<#
.SYNOPSIS
    Inner-loop compile check and filtered test run with a bounded digest and a kept log.

.DESCRIPTION
    Runs ONE project (a build or one test suite), writes the full output to
    %TEMP%\fms-tests\<name>-<stamp>.log and prints only what a person or an agent needs:
    each compile error once (file, line, code, message), each failing test with its first
    message line, the totals, the elapsed time and the log path. Grep the log for more; do not
    re-run to see more.

    The engineering fast tier checks placement, documentation, contract pointers and scheduled kit neutrality;
    the release fast tier runs the offline visual-gate regression;
    the ui fast tier checks the UI standard source scan (KIT_API 8.5 W2/W3/W8) and kit theme resource keys without compiling;
    the filedo area runs the release-tier FileDO CLI helper self-test (live FileDO + native fallback, > 5 s; release or explicit owner run).
    Other areas without a measured fast check report COULD NOT VERIFY. Full builds and suites are release or explicit-owner runs.

.PARAMETER Fast
    Run only the measured check for -Area, without a build or test suite.

.PARAMETER Area
    The affected area. Measured <= 5 s fast checks exist for 'engineering', 'ui', and 'release'; 'filedo' runs the release-tier self-test (> 5 s).

.PARAMETER Build
    modern    src\Modern\FastMediaSorter.Modern.vbproj  (the net10 x64 mainline, Debug)
    companion src\FastMediaSorterCompanion\FastMediaSorterCompanion.vbproj
    uikit     src\UiKit\Sza.UiKit.vbproj

.PARAMETER Suite
    lite       tests\Lite.Tests\Lite.Tests.vbproj       (multi-targeted net48 + net10)
    companion  tests\Companion.Tests\Companion.Tests.vbproj
    ui         tests\Ui.Tests\Ui.Tests.vbproj           (net10 WPF kit facts and scans)

.PARAMETER Filter
    One or more test-name fragments separated by '|' (matched with FullyQualifiedName~).

.PARAMETER Trait
    One or more xUnit traits as name=value separated by '|' (passed to dotnet test as written; joined with -Filter by '&').

.PARAMETER Tfm
    net10 (default), net48 or both - the viewer suite only; the Companion suite has one target.

.PARAMETER UiAll
    Also include UI form checks (Kind=UiForm) for -Suite lite or -Suite companion. By default both
    suites exclude Kind=UiForm (matching scripts\Run-AllTests.ps1 and .claude\rules\build-release.md);
    an explicit -Trait naming Kind=UiForm or Form= also opts them in.

.EXAMPLE
    pwsh -NoProfile -File scripts\Invoke-Tests.ps1 -Build modern
    pwsh -NoProfile -File scripts\Invoke-Tests.ps1 -Suite lite -Filter OcrOverlayFit
    pwsh -NoProfile -File scripts\Invoke-Tests.ps1 -Suite lite -Tfm both

.NOTES
    Exit codes: 0 passed, 1 a compile error or a failing test, 2 could not verify (no dotnet, a
    missing project, a run that executed no test, an unexpected error of this script, or output that
    matched nothing this script understands).

    The last line is the verdict (CHECK-VERDICT, scripts\lib\Verdict.ps1) and, for a test suite, carries the
    canonical counts per target: `Invoke-Tests: PASS (lite net10.0-windows ok run=7 skipped=0)`. run is the
    tests executed (passed plus failed), skipped the tests not run; a run with run=0 is never a pass.
#>
[CmdletBinding()]
param(
    [ValidateSet('modern', 'companion', 'uikit')][string]$Build,
    [ValidateSet('lite', 'companion', 'ui')][string]$Suite,
    [string]$Filter = '',
    [string]$Trait = '',
    [ValidateSet('net10', 'net48', 'both')][string]$Tfm = 'net10',
    [switch]$NoRestore,
    [switch]$UiAll,
    [int]$MaxLines = 40,
    [switch]$Fast,
    [string]$Area = ''
)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
. (Join-Path $PSScriptRoot 'lib\Verdict.ps1')
. (Join-Path $PSScriptRoot 'lib\FileDoCli.ps1')

# An unexpected terminating error in this script must not surface as a stack trace and exit 1 with no verdict
# line (CHECK-VERDICT rule 11): nothing was proved, so it is COULD NOT VERIFY.
trap {
    Write-Host "  $($_.Exception.Message)"
    Exit-Verdict 'Invoke-Tests' 2 'the script itself failed'
}

function Stop-Run([int]$code, [string]$detail) {
    Exit-Verdict 'Invoke-Tests' $code $detail
}

if ($Fast) {
    if ($Build -or $Suite -or $Filter -or $Trait -or $NoRestore -or $UiAll -or $Tfm -ne 'net10' -or $Area -notin 'engineering', 'ui', 'filedo', 'release') {
        Stop-Run 2 'fast checks require -Area engineering, -Area ui, -Area filedo, or -Area release alone; other areas have no measured fast check'
    }
    if ($Area -eq 'ui') {
        Write-Subject 'Invoke-Tests' "fast ui standard source scan (W2/W3/W8), kit theme resource keys, kit colour literals and kit package consumption; $(Get-TreeLabel $root)"
        $checks = @(
            Invoke-ChildCheck (Join-Path $PSScriptRoot 'Test-UiStandard.ps1')
            Invoke-ChildCheck (Join-Path $PSScriptRoot 'Test-KitThemeKeys.ps1')
            Invoke-ChildCheck (Join-Path $PSScriptRoot 'Test-KitColourLiterals.ps1')
            Invoke-ChildCheck (Join-Path $PSScriptRoot 'Test-UiKitConsumption.ps1')
        )
    } elseif ($Area -eq 'filedo') {
        Write-Subject 'Invoke-Tests' "release-tier FileDO CLI helper self-test (live + native fallback, > 5 s); $(Get-TreeLabel $root)"
        $checks = @(
            Invoke-ChildCheck (Join-Path $PSScriptRoot 'Test-FileDoCli.ps1')
        )
    } elseif ($Area -eq 'release') {
        Write-Subject 'Invoke-Tests' "fast offline release visual-gate regression; $(Get-TreeLabel $root)"
        $checks = @(
            Invoke-ChildCheck (Join-Path $root 'tests\Integration\ReleaseVisualGate.ps1')
        )
    } else {
        Write-Subject 'Invoke-Tests' "fast engineering placement, documentation, contract pointers and scheduled kit neutrality; $(Get-TreeLabel $root)"
        $checks = @(
            Invoke-ChildCheck (Join-Path $PSScriptRoot 'Test-CheckPlacement.ps1')
            Invoke-ChildCheck (Join-Path $PSScriptRoot 'Test-DocRegistry.ps1')
            Invoke-ChildCheck (Join-Path $PSScriptRoot 'Test-ContractPointers.ps1')
            Invoke-ChildCheck (Join-Path $PSScriptRoot 'Test-ScheduledKitNeutral.ps1')
        )
    }
    $code = if (@($checks | Where-Object { $_.Code -eq 1 }).Count) { 1 } elseif (@($checks | Where-Object { $_.Code -ne 0 }).Count) { 2 } else { 0 }
    Stop-Run $code (($checks | ForEach-Object { $_.Verdict }) -join '; ')
}
if ($Area) { Stop-Run 2 '-Area requires -Fast' }
if ($Trait -and -not $Suite) { Stop-Run 2 '-Trait requires -Suite' }
if ($UiAll -and -not $Suite) { Stop-Run 2 '-UiAll requires -Suite' }
if ($Trait) {
    foreach ($el in ($Trait -split '\|')) {
        $trimmed = $el.Trim()
        if ($trimmed -and $trimmed -notmatch '^[A-Za-z]+=[A-Za-z0-9_.]+$') {
            Stop-Run 2 "-Trait element '$trimmed' is not name=value"
        }
    }
}

if (-not $Build -and -not $Suite) {
    Stop-Run 2 'pass -Build modern|companion|uikit or -Suite lite|companion|ui'
}

$projects = @{
    'build:modern'    = 'src\Modern\FastMediaSorter.Modern.vbproj'
    'build:companion' = 'src\FastMediaSorterCompanion\FastMediaSorterCompanion.vbproj'
    'build:uikit'     = 'src\UiKit\Sza.UiKit.vbproj'
    'test:lite'       = 'tests\Lite.Tests\Lite.Tests.vbproj'
    'test:companion'  = 'tests\Companion.Tests\Companion.Tests.vbproj'
    'test:ui'         = 'tests\Ui.Tests\Ui.Tests.vbproj'
}
$kind = if ($Build) { 'build' } else { 'test' }
$name = if ($Build) { $Build } else { $Suite }
$proj = Join-Path $root $projects["${kind}:${name}"]
# BUILD-EVIDENCE rule 1: say what this run judges before it judges it.
$uiNote = if ($kind -eq 'test' -and $name -in 'lite', 'companion') {
    if ($UiAll) { '; UI form checks included (-UiAll)' }
    elseif ($Trait -match '(^|\|)\s*(Kind=UiForm|Form=)') { '; UI form checks included (explicit -Trait)' }
    else { '; UI form checks excluded (Kind!=UiForm)' }
} else { '' }
Write-Subject 'Invoke-Tests' "$kind $name ($($projects["${kind}:${name}"]))$uiNote; $(Get-TreeLabel $root)"

$dotnet = (Get-Command dotnet -ErrorAction SilentlyContinue).Source
if (-not $dotnet -and (Test-FileDoPath -Path 'C:\Program Files\dotnet\dotnet.exe' -PathType Leaf)) { $dotnet = 'C:\Program Files\dotnet\dotnet.exe' }
if (-not $dotnet) { Stop-Run 2 'dotnet not found on PATH' }
if (-not (Test-FileDoPath -Path $proj -PathType Leaf)) { Stop-Run 2 "project missing: $proj" }

$logDir = Join-Path ([IO.Path]::GetTempPath()) 'fms-tests'
[void](New-FileDoDirectory -Path $logDir)
foreach ($oldLog in @(Get-FileDoFiles -Path $logDir -Name '*.log' -Depth 1 -Sort mtime -Descending | Select-Object -Skip 25)) {
    Remove-FileDoItem -Path $oldLog.fullPath -Permanent -IgnoreErrors
}

# Target frameworks to run: only the multi-targeted viewer suite has a choice.
$tfms = @($null)
if ($kind -eq 'test' -and $name -eq 'lite') {
    $tfms = switch ($Tfm) { 'net10' { @('net10.0-windows') } 'net48' { @('net48') } default { @('net10.0-windows', 'net48') } }
}
if ($kind -eq 'test' -and $name -eq 'ui' -and $Tfm -ne 'net10') { Stop-Run 2 '-Suite ui runs on net10 only' }

function Invoke-One([string]$framework) {
    $label = if ($framework) { "$name $framework" } else { $name }
    $stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
    $log = Join-Path $logDir ("{0}-{1}.log" -f ($label -replace '[^\w\.-]+', '-'), $stamp)

    $a = [System.Collections.Generic.List[string]]::new()
    if ($kind -eq 'build') { $a.Add('build'); $a.Add($proj); $a.Add('-c'); $a.Add('Debug') }
    else { $a.Add('test'); $a.Add($proj) }
    if ($framework) { $a.Add('-f'); $a.Add($framework) }
    $a.Add('--nologo'); $a.Add('-v'); $a.Add('q'); $a.Add('-p:NuGetAudit=false')
    if ($NoRestore) { $a.Add('--no-restore') }
    if ($kind -eq 'test') {
        $filterClauses = [System.Collections.Generic.List[string]]::new()
        $explicitUiForm = ($Trait -match '(^|\|)\s*(Kind=UiForm|Form=)')
        if ($name -in 'lite', 'companion' -and -not $UiAll -and -not $explicitUiForm) {
            $filterClauses.Add('Kind!=UiForm')
        }
        if ($Filter) {
            $nameFilter = ($Filter -split '\|' | Where-Object { $_.Trim() } | ForEach-Object { 'FullyQualifiedName~' + $_.Trim() }) -join '|'
            if ($nameFilter) { $filterClauses.Add("($nameFilter)") }
        }
        if ($Trait) {
            $traitFilter = (@($Trait -split '\|' | Where-Object { $_.Trim() } | ForEach-Object { $_.Trim() })) -join '|'
            if ($traitFilter) { $filterClauses.Add("($traitFilter)") }
        }
        if ($filterClauses.Count -gt 0) {
            $a.Add('--filter'); $a.Add(($filterClauses -join '&'))
        }
    }

    $sw = [Diagnostics.Stopwatch]::StartNew()
    $lines = @(& $dotnet @a 2>&1 | ForEach-Object { $_.ToString() })
    $exit = $LASTEXITCODE
    $sw.Stop()
    [void](Write-FileDoText -Path $log -Text $(if ($lines.Count -gt 0) { ($lines -join [Environment]::NewLine) + [Environment]::NewLine } else { '' }) -Replace)

    # compile / restore errors, once each
    $seen = [System.Collections.Generic.HashSet[string]]::new()
    $errors = [System.Collections.Generic.List[string]]::new()
    foreach ($l in $lines) {
        $m = [regex]::Match($l, '^(?<file>.+?)\((?<line>\d+),\d+\): error (?<code>[A-Z]+\d+): (?<msg>.+?)(?: \[[^\]]+\])?\s*$')
        if (-not $m.Success) {
            $m = [regex]::Match($l, '^(?<pre>.*?)(?<file>MSBUILD|[^\s:]+)\s*: error (?<code>[A-Z]+\d+): (?<msg>.+?)(?: \[[^\]]+\])?\s*$')
            if (-not $m.Success) { continue }
        }
        $file = $m.Groups['file'].Value.Replace($root + '\', '')
        $where = if ($m.Groups['line'].Success) { "$file($($m.Groups['line'].Value))" } else { $file }
        $row = "$where $($m.Groups['code'].Value) $($m.Groups['msg'].Value)"
        if ($seen.Add($row)) { $errors.Add($row) }
    }

    # failing tests: "  Failed Namespace.Class.Method [n ms]" then "Error Message:" and its first line
    $failed = [System.Collections.Generic.List[string]]::new()
    for ($i = 0; $i -lt $lines.Count; $i++) {
        $m = [regex]::Match($lines[$i], '^\s*Failed\s+(?<t>[\w\.\+`<>\[\], ]+?)(?:\s+\[[^\]]*\])?\s*$')
        if (-not $m.Success) { continue }
        $msg = ''
        for ($j = $i + 1; $j -lt [Math]::Min($i + 12, $lines.Count); $j++) {
            if ($lines[$j] -match 'Error Message') {
                for ($k = $j + 1; $k -lt [Math]::Min($j + 6, $lines.Count); $k++) {
                    if ($lines[$k].Trim()) { $msg = $lines[$k].Trim(); break }
                }
                break
            }
        }
        if ($msg.Length -gt 200) { $msg = $msg.Substring(0, 200) }
        $failed.Add("$($m.Groups['t'].Value) :: $msg")
    }

    # `Skipped!` is the line of a run in which every test skipped: it is a totals line too, and it carries run=0.
    $totals = @($lines | Where-Object { $_ -match '^(Passed|Failed|Skipped)!\s+-\s+Failed:' } | ForEach-Object { $_.Trim() })
    # CHECK-VERDICT rule 13: read the runner's own counts. run = executed (passed + failed), skipped = not run.
    $run = 0; $skipped = 0
    foreach ($t in $totals) {
        $c = [regex]::Match($t, 'Failed:\s*(?<f>\d+),\s*Passed:\s*(?<p>\d+),\s*Skipped:\s*(?<s>\d+)')
        if ($c.Success) {
            $run += [int]$c.Groups['p'].Value + [int]$c.Groups['f'].Value
            $skipped += [int]$c.Groups['s'].Value
        }
    }
    $locked = @($lines | Where-Object { $_ -match 'being used by another process|Could not copy' } | Select-Object -First 1)
    $buildOk = [bool]($lines | Where-Object { $_ -match 'Build succeeded|0 Error\(s\)' } | Select-Object -First 1)

    Write-Host "== $label  ($([Math]::Round($sw.Elapsed.TotalSeconds, 1)) s)  log: $log"
    $shown = 0
    foreach ($e in $errors) { if ($shown -ge $MaxLines) { Write-Host "  .. $($errors.Count - $shown) more compile errors in the log"; break }; Write-Host "  ERROR $e"; $shown++ }
    $shown = 0
    foreach ($f in $failed) { if ($shown -ge $MaxLines) { Write-Host "  .. $($failed.Count - $shown) more failing tests in the log"; break }; Write-Host "  FAIL  $f"; $shown++ }
    foreach ($t in $totals) { Write-Host "  $t" }
    if ($locked) { Write-Host '  HINT  a running exe holds a file: close FastMediaSorter_LITE / FastMediaSorter_x86 / FastMediaSorterCompanion and rerun' }

    $verdict = 'ok'
    if ($exit -ne 0) {
        $verdict = if ($errors.Count -or $failed.Count -or ($totals | Where-Object { $_ -like 'Failed!*' })) { 'failed' } else { 'unverified' }
    } elseif ($kind -eq 'test' -and (-not $totals.Count -or $run -eq 0)) {
        $verdict = 'unverified'   # exit 0 with no totals or no executed test: the filter matched none, or every test skipped
    } elseif ($kind -eq 'build' -and -not $buildOk -and -not $errors.Count) {
        $verdict = 'ok'
    }
    if ($verdict -eq 'unverified' -and $exit -ne 0) {
        Write-Host '  last lines of the log:'
        $lines | Select-Object -Last 8 | ForEach-Object { Write-Host "    $_" }
    }
    return [pscustomobject]@{ Label = $label; Verdict = $verdict; Errors = $errors.Count; Failed = $failed.Count; Log = $log
                              Counts = $(if ($kind -eq 'test') { " run=$run skipped=$skipped" } else { '' }) }
}

$results = foreach ($t in $tfms) { Invoke-One $t }

$bad = @($results | Where-Object { $_.Verdict -eq 'failed' })
$unv = @($results | Where-Object { $_.Verdict -eq 'unverified' })
$summary = ($results | ForEach-Object { "$($_.Label) $($_.Verdict)$($_.Counts)" }) -join '; '
if ($bad.Count) { Exit-Verdict 'Invoke-Tests' 1 $summary }
if ($unv.Count) { Exit-Verdict 'Invoke-Tests' 2 "$summary; a filter that matches no test, or a run in which no test executed, is this too" }
Exit-Verdict 'Invoke-Tests' 0 $summary
