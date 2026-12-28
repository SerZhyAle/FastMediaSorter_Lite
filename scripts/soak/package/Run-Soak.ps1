<#
.SYNOPSIS
    Top-level entry point for the offline portable soak-test package.
.DESCRIPTION
    Runs the portable viewer soak runner against the bundled FastMediaSorter_LITE.exe
    and always generates soak-report.md and soak-report.json afterward (including on
    interruption or failure, whenever run evidence exists).
    Compatible with Windows PowerShell 5.1 and PowerShell 7.
#>
[CmdletBinding()]
param(
    [ValidateRange(0, 604800)]
    [int]$DurationSeconds = 0,

    [ValidateRange(0.0, 168.0)]
    [double]$DurationHours = 0.0,

    [ValidateRange(1, 3600)]
    [int]$SampleIntervalSeconds = 5,

    [ValidateRange(5, 86400)]
    [int]$ActivePeriodSeconds = 120,

    [ValidateRange(0, 86400)]
    [int]$IdlePeriodSeconds = 60,

    [string]$RunDir = '',

    [string]$RunsRoot = '',

    [string]$BaselineReport = '',

    [switch]$IncludeVideo,

    [switch]$NoBack,

    [ValidateRange(0, 86400)]
    [int]$ViewerLoadSampleSeconds = 0,

    [switch]$CleanupCorpus
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$packageRoot = $PSScriptRoot
$viewerExe = Join-Path $packageRoot 'app\FastMediaSorter_LITE.exe'
$runnerScript = Join-Path $packageRoot 'soak\Invoke-PortableSoak.ps1'
$reportScript = Join-Path $packageRoot 'soak\New-SoakReport.ps1'

foreach ($required in @($viewerExe, $runnerScript, $reportScript)) {
    if (-not (Test-Path -LiteralPath $required -PathType Leaf)) {
        Write-Error ("Missing required package file: {0}. Extract the complete ZIP archive before running." -f $required)
        exit 2
    }
}

$effectiveDuration = $DurationSeconds
if ($effectiveDuration -le 0) {
    if ($DurationHours -gt 0.0) {
        $effectiveDuration = [int][Math]::Round($DurationHours * 3600.0)
    } else {
        $effectiveDuration = 3600
    }
}
if ($effectiveDuration -lt 10) {
    $effectiveDuration = 10
}

if ([string]::IsNullOrWhiteSpace($RunDir)) {
    $baseRuns = if ([string]::IsNullOrWhiteSpace($RunsRoot)) { Join-Path $packageRoot 'runs' } else { $RunsRoot }
    if (-not (Test-Path -LiteralPath $baseRuns)) {
        [void](New-Item -ItemType Directory -Path $baseRuns -Force)
    }
    $stamp = (Get-Date).ToUniversalTime().ToString('yyyyMMdd-HHmmss')
    $RunDir = Join-Path $baseRuns ("soak-{0}" -f $stamp)
}

Write-Host ("Starting portable soak test (duration={0}s, runDir={1})" -f $effectiveDuration, $RunDir)
Write-Host ("To stop gracefully early: press Ctrl+C or create {0}" -f (Join-Path $RunDir 'stop.request'))

$runnerArgs = @{
    ViewerExe             = $viewerExe
    RunDir                = $RunDir
    DurationSeconds       = $effectiveDuration
    SampleIntervalSeconds = $SampleIntervalSeconds
    ActivePeriodSeconds   = $ActivePeriodSeconds
    IdlePeriodSeconds     = $IdlePeriodSeconds
}
if ($IncludeVideo) { $runnerArgs['IncludeVideo'] = $true }
if ($NoBack) { $runnerArgs['NoBack'] = $true }
if ($ViewerLoadSampleSeconds -gt 0) { $runnerArgs['ViewerLoadSampleSeconds'] = $ViewerLoadSampleSeconds }
if ($CleanupCorpus) { $runnerArgs['CleanupCorpus'] = $true }

$runnerExit = 2
try {
    & $runnerScript @runnerArgs
    if ($null -ne $LASTEXITCODE) {
        $runnerExit = [int]$LASTEXITCODE
    } else {
        $runnerExit = 0
    }
} finally {
    $hasEvidence = (Test-Path -LiteralPath (Join-Path $RunDir 'run-meta.json')) -or
                   (Test-Path -LiteralPath (Join-Path $RunDir 'samples.jsonl')) -or
                   (Test-Path -LiteralPath (Join-Path $RunDir 'run-summary.json'))
    if ($hasEvidence) {
        Write-Host ''
        Write-Host 'Generating offline soak report..'
        $reportArgs = @{
            RunDir = $RunDir
            OutDir = $RunDir
        }
        if (-not [string]::IsNullOrWhiteSpace($BaselineReport)) {
            $reportArgs['BaselineReport'] = $BaselineReport
        }
        try {
            & $reportScript @reportArgs
            $mdPath = Join-Path $RunDir 'soak-report.md'
            $jsonPath = Join-Path $RunDir 'soak-report.json'
            if (Test-Path -LiteralPath $mdPath) {
                Write-Host ("Report (Markdown): {0}" -f $mdPath)
            }
            if (Test-Path -LiteralPath $jsonPath) {
                Write-Host ("Report (JSON):     {0}" -f $jsonPath)
            }
            Write-Host 'Privacy reminder: review soak-report.md and soak-report.json before sharing outside your machine.'
        } catch {
            Write-Warning ("Report generation failed: {0}" -f $_.Exception.Message)
        }
    } else {
        Write-Host ("No run evidence found in {0}; skipping report generation." -f $RunDir)
    }
}

exit $runnerExit
