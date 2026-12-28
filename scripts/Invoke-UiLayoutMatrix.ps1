<#
.SYNOPSIS
  Walks the layout matrix of the kit windows one window and one language per process, so a stalled or crashed
  test host costs one cell and an interrupted walk resumes where it stopped.
.DESCRIPTION
  Each cell is one run of scripts\Test-UiLayout.ps1 -NoBuild. Nothing is built here: build tests\Ui.Tests first
  (scripts\Invoke-Tests.ps1 -Suite ui -Trait Kind=UiScan builds it). The ledger holds one JSON line per finished
  cell with the build it judged (the newest write time of the four assemblies under test); a cell that already
  has a PASS or FAIL line for the same build and the same axes is skipped unless -Again is given. The full
  output of a cell is kept beside the ledger in cells\.
.EXAMPLE
  pwsh -NoProfile -File .\scripts\Invoke-UiLayoutMatrix.ps1 -Window files -Scales 100,175 -Ledger temp\FMSWIN-0486\matrix\ledger.jsonl
.NOTES
  Exit codes (CHECK-VERDICT): 0 every cell passed or does not apply, 1 a cell found layout faults, 2 a cell
  could not be verified (or nothing was walked).
#>
[CmdletBinding()]
param(
    [string[]]$Window,
    [switch]$All,
    [string[]]$Languages = @('en', 'ru', 'uk', 'de', 'it', 'es', 'fr', 'pt', 'ar', 'hi', 'bn', 'ur', 'zh'),
    [string[]]$Scales = @('100', '150', '175', '200', '225'),
    [string[]]$Themes = @('light', 'dark'),
    [Alias('Profile')][ValidateSet('compact', 'ordinary', 'both')][string]$UiProfile = 'both',
    [Parameter(Mandatory)][string]$Ledger,
    [switch]$Again
)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
. (Join-Path $PSScriptRoot 'lib\Verdict.ps1')
. (Join-Path $PSScriptRoot 'lib\FileDoCli.ps1')
. (Join-Path $PSScriptRoot 'lib\UiCapture.ps1')
trap { Write-Host "  $($_.Exception.Message)"; Exit-Verdict 'Invoke-UiLayoutMatrix' 2 'the script itself failed' }

$programs = Get-UiWindowPrograms
$windows = @(if ($All) { @($programs.viewer + $programs.manager) | Where-Object { $_ -notin 'hotkeys' } } else { Split-UiList $Window })
if (-not $windows) { throw 'name a window with -Window or pass -All' }
$languageList = @(Split-UiList $Languages)
$scaleList = (Split-UiList $Scales) -join ','
$themeList = (Split-UiList $Themes) -join ','

$bin = Join-Path $root 'tests\Ui.Tests\bin\Debug'
$assemblies = @(Get-FileDoFiles -Path $bin -Sort mtime -Descending |
        Where-Object { $_.name -in 'Ui.Tests.dll', 'Sza.UiKit.dll', 'FastMediaSorter_LITE.dll', 'FastMediaSorterCompanion.dll' })
if (-not $assemblies) { Exit-Verdict 'Invoke-UiLayoutMatrix' 2 'tests\Ui.Tests is not built' }
$build = [DateTimeOffset]::Parse([string]$assemblies[0].modTime, [Globalization.CultureInfo]::InvariantCulture, [Globalization.DateTimeStyles]::RoundtripKind).UtcDateTime.ToString('yyyyMMdd-HHmmss')

$ledgerPath = [IO.Path]::GetFullPath($Ledger, $root)
$cells = Join-Path (Split-Path $ledgerPath -Parent) 'cells'
[void](New-FileDoDirectory -Path $cells)
$done = @{}
if (Test-FileDoPath -Path $ledgerPath -PathType Leaf) {
    foreach ($line in (Read-FileDoLines -Path $ledgerPath)) {
        if (-not $line.Trim()) { continue }
        $row = $line | ConvertFrom-Json
        if ($row.exit -in 0, 1) { $done[$row.key] = $row.exit }
    }
}

Write-Subject 'Invoke-UiLayoutMatrix' "$($windows -join ', '); $($languageList.Count) languages; scales $scaleList; themes $themeList; profile $UiProfile; build $build; $(Get-TreeLabel $root)"
$passed = 0; $failed = 0; $broken = 0; $skipped = 0
foreach ($id in $windows) {
    foreach ($language in $languageList) {
        $key = "$build|$id|$language|$scaleList|$themeList|$UiProfile"
        if (-not $Again -and $done.ContainsKey($key)) {
            $skipped++
            if ($done[$key] -eq 1) { $failed++ } else { $passed++ }
            continue
        }
        $watch = [Diagnostics.Stopwatch]::StartNew()
        $output = @(& pwsh -NoProfile -File (Join-Path $PSScriptRoot 'Test-UiLayout.ps1') -Window $id -Languages $language `
                -Scales $scaleList -Themes $themeList -UiProfile $UiProfile -MaxLines 2000 -NoBuild 2>&1 | ForEach-Object { "$_" })
        $code = $LASTEXITCODE
        $watch.Stop()
        $log = Join-Path $cells "$build-$id-$language-$UiProfile-$([guid]::NewGuid().ToString('N')).log"
        [void](Write-FileDoText -Path $log -Text $(if ($output.Count -gt 0) { ($output -join [Environment]::NewLine) + [Environment]::NewLine } else { '' }) -Replace)
        $verdict = @($output | Where-Object { $_ -match '^Test-UiLayout: (PASS|FAIL|COULD NOT VERIFY|NOT APPLICABLE)' }) | Select-Object -Last 1
        if (-not $verdict) { $code = 2; $verdict = 'no verdict line' }
        elseif ($code -notin 0, 1) { $code = 2 }
        [void](Add-FileDoDataRecord -Path $ledgerPath -Record ([ordered]@{
            key = $key; build = $build; window = $id; language = $language; scales = $scaleList; themes = $themeList
            profile = $UiProfile; exit = $code; verdict = $verdict; seconds = [int]$watch.Elapsed.TotalSeconds
            log = [IO.Path]::GetRelativePath($root, $log); at = (Get-Date -Format 'yyyy-MM-dd HH:mm:ss')
        }))
        if ($code -eq 0) { $passed++ } elseif ($code -eq 1) { $failed++ } else { $broken++ }
        Write-Host ("  {0} {1} ({2} s) {3}" -f $id, $language, [int]$watch.Elapsed.TotalSeconds, $verdict)
    }
}

$total = $passed + $failed + $broken
$detail = "$total cells: $passed passed, $failed with faults, $broken not verified, $skipped taken from the ledger"
if ($broken) { Exit-Verdict 'Invoke-UiLayoutMatrix' 2 $detail }
if ($failed) { Exit-Verdict 'Invoke-UiLayoutMatrix' 1 $detail }
if (-not $total) { Exit-Verdict 'Invoke-UiLayoutMatrix' 2 'nothing was walked' }
Exit-Verdict 'Invoke-UiLayoutMatrix' 0 $detail
