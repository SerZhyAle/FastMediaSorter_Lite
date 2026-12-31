<#
.SYNOPSIS
  Lays kit windows out without showing them, over the scene matrix, and reports layout faults F1 - F13.
  Contract of the switches and of the verdict line: KIT_API.md section 7.4 (ticket FMSWIN-0393).
.EXAMPLE
  pwsh -NoProfile -File .\scripts\Test-UiLayout.ps1 -Window settings -Page video -Languages ru,ar -Scales 175
#>
[CmdletBinding()]
param(
    [string[]]$Window,
    [switch]$All,
    [string[]]$Page,
    [string[]]$Dialog,
    [string[]]$Languages,
    [string[]]$Scales,          # digits; a comma list after -File arrives as one string (correction C9)
    [string[]]$Sets,
    [string[]]$States,
    [string[]]$Themes,
    [Alias('Profile')][ValidateSet('compact', 'ordinary', 'both')][string]$UiProfile = 'compact',
    [switch]$Extended,
    [switch]$NoBuild,
    [int]$MaxLines = 40
)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
. (Join-Path $PSScriptRoot 'lib\Verdict.ps1')
. (Join-Path $PSScriptRoot 'lib\FileDoCli.ps1')
. (Join-Path $PSScriptRoot 'lib\UiCapture.ps1')
trap { Write-Host "  $($_.Exception.Message)"; Exit-Verdict 'Test-UiLayout' 2 'the script itself failed' }

$Window = Split-UiList $Window
$scaleList = @(Split-UiList $Scales | ForEach-Object {
        if ($_ -notmatch '^\d{2,3}$') { throw "-Scales takes whole percents, got '$_'" }
        [int]$_ })

$programs = Get-UiWindowPrograms
# external-control is declared by both programs, so neither program list carries it.
$known = @($programs.viewer + $programs.manager + $programs.fixture + 'external-control')
if (-not $All -and -not $Window) { throw 'name a window with -Window or pass -All' }
$wanted = if ($All) { $known | Where-Object { $_ -notin 'hotkeys', 'kit-fixture' } } else { $Window }
$unknown = @($wanted | Where-Object { $_ -notin $known })
if ($unknown) { throw "unknown window id: $($unknown -join ', ')" }

$scope = if ($All) { 'all windows' } else { $wanted -join ', ' }
Write-Subject 'Test-UiLayout' "$scope; $(Get-TreeLabel $root)"
if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) { Exit-Verdict 'Test-UiLayout' 2 'dotnet is not on PATH' }
$proj = Join-Path $root 'tests\Ui.Tests\Ui.Tests.vbproj'
if (-not (Test-FileDoPath -Path $proj -PathType Leaf)) { Exit-Verdict 'Test-UiLayout' 2 'tests\Ui.Tests\Ui.Tests.vbproj is absent' }

$work = Join-Path $env:TEMP 'fms-tests'
[void](New-FileDoDirectory -Path $work)
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
$faultFile = Join-Path $work "ui-layout-$stamp.faults.txt"
$summaryFile = Join-Path $work "ui-layout-$stamp.summary.jsonl"
$request = Join-Path $work "ui-layout-$stamp.request.json"
$requestJson = [ordered]@{
    pages = @(Split-UiList $Page); dialogs = @(Split-UiList $Dialog); languages = @(Split-UiList $Languages)
    scales = @($scaleList); sets = @(Split-UiList $Sets); states = @(Split-UiList $States)
    themes = @(Split-UiList $Themes); profile = $UiProfile
    extended = [bool]$Extended; faultFile = $faultFile; summaryFile = $summaryFile
} | ConvertTo-Json
[void](Write-FileDoText -Path $request -Text $requestJson -Replace -Encoding 'utf-8')

$broken = @()
$failed = $false
$built = [bool]$NoBuild
foreach ($program in $programs.Keys) {
    $ids = @($wanted | Where-Object { $_ -in $programs[$program] })
    if (-not $ids) { continue }
    $filter = 'Kind=UiLayout&FullyQualifiedName~LayoutWalk&(' + (($ids | ForEach-Object { "Window=$_" }) -join '|') + ')'
    $log = Join-Path $work "ui-layout-$stamp.$program.log"
    $hostExit = $null
    $text = Invoke-UiTestHost -ProjectPath $proj -Filter $filter -Variable 'FMS_UI_PROBE_REQUEST' `
        -RequestPath $request -LogPath $log -NoBuild:$built -ExitCode ([ref]$hostExit)
    $built = $true
    if ($text -match 'test run (?:was )?aborted|test host process crashed|process terminated\.') {
        $broken += "the layout run of $program aborted: $log"
    }
    elseif ($text -match 'No test matches the given testcase filter') {
        $broken += "no layout theory matched $filter"
    }
    elseif ($hostExit -eq 1 -and $text -match '(?m)^Failed!.*Total:\s*[1-9]\d*') {
        $failed = $true
    }
    elseif ($hostExit -ne 0 -or $text -notmatch '(?m)^Passed!.*Total:\s*[1-9]\d*') {
        $broken += "the layout run of $program did not finish (exit $hostExit): $log"
    }
}

$rows = @(if (Test-FileDoPath -Path $summaryFile -PathType Leaf) { Read-FileDoLines -Path $summaryFile | Where-Object { $_.Trim() } | ForEach-Object { $_ | ConvertFrom-Json } })
$faults = @(if (Test-FileDoPath -Path $faultFile -PathType Leaf) { Read-FileDoLines -Path $faultFile })
$scenes = ($rows | Measure-Object scenes -Sum).Sum
$faultScenes = ($rows | Measure-Object faultScenes -Sum).Sum
$windows = @($rows | ForEach-Object window | Sort-Object -Unique).Count
$pages = @($rows | Where-Object { $_.scenes -gt 0 }).Count
$faults | Select-Object -First $MaxLines | ForEach-Object { Write-Host "  $_" }
if ($faults.Count -gt $MaxLines) { Write-Host "  .. and $($faults.Count - $MaxLines) more: $faultFile" }
$skipped = Get-UiNotApplicableReport $rows
$skipped.Lines | Select-Object -First $MaxLines | ForEach-Object { Write-Host "  $_" }
if ($skipped.Lines.Count -gt $MaxLines) {
    Write-Host "  .. and $($skipped.Lines.Count - $MaxLines) more not applicable: $summaryFile"
}
$tail = ''
if ($skipped.Scenes) { $tail += ", $($skipped.Scenes) scenes not applicable" }
if ($skipped.Entries -eq 1) { $tail += ', 1 entry with no scene' }
elseif ($skipped.Entries) { $tail += ", $($skipped.Entries) entries with no scene" }

if ($broken) { Exit-Verdict 'Test-UiLayout' 2 ($broken -join '; ') }
if ($failed -and -not $faults.Count) { Exit-Verdict 'Test-UiLayout' 2 "test failures without a layout fault report: $work\ui-layout-$stamp.*.log" }
if (-not $rows) { Exit-Verdict 'Test-UiLayout' 2 'no page was laid out' }
if (-not $scenes) { Exit-NotApplicable 'Test-UiLayout' 'no requested scene exists for these windows in the requested sets and states' }
$w = if ($windows -eq 1) { '1 window' } else { "$windows windows" }
$p = if ($pages -eq 1) { '1 page' } else { "$pages pages" }
if ($faults.Count) { Exit-Verdict 'Test-UiLayout' 1 "$($faults.Count) faults in $faultScenes of $scenes scenes$tail" }
Exit-Verdict 'Test-UiLayout' 0 "$w, $p, $scenes scenes$tail"
