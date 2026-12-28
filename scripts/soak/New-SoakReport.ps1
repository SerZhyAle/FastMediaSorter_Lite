<#
.SYNOPSIS
    Offline report generator for portable viewer soak-test runs (FMSWIN-1027, for FMSWIN-1024).

.DESCRIPTION
    Consumes a fms-soak-run/v1 run directory produced by Invoke-PortableSoak.ps1 and writes
    soak-report.md (human-readable Markdown) and soak-report.json (machine-readable
    fms-soak-report/v1 summary) into -OutDir (defaulting to -RunDir).

    - Compatible with Windows PowerShell 5.1 and PowerShell 7.
    - Self-contained: zero repository dependencies (ready for standalone packaging).
    - Safe on partial, interrupted, crashed, or incomplete runs (tolerates missing
      run-summary.json, unfinalized state="running", and truncated trailing JSONL lines).
    - Never claims unmeasured pass/fail thresholds or a successful full run on partial data.
    - Scrubs private paths, usernames, hostnames, and credential-shaped strings.
    - Supports optional -BaselineReport <path-to-soak-report.json> for run-to-run comparison.

    Exit codes:
      0  Report artifacts written cleanly (default even when the analyzed soak run failed or was interrupted).
      1  -FailOnRunFailure was set and the analyzed soak run had assessment status 'fail'.
      2  Missing or invalid -RunDir / -BaselineReport, or report generation failed.

    Ends with one verdict line:
      New-SoakReport: PASS|FAIL|COULD NOT VERIFY (<detail>)
#>
[CmdletBinding()]
param(
    [string]$RunDir = '',
    [string]$OutDir = '',
    [string]$BaselineReport = '',
    [switch]$FailOnRunFailure
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

. (Join-Path $PSScriptRoot 'lib\SoakCore.ps1')
. (Join-Path $PSScriptRoot 'lib\SoakReport.ps1')

function Write-SoakReportVerdict {
    param([int]$Code, [string]$Detail)
    $word = switch ($Code) {
        0 { 'PASS' }
        1 { 'FAIL' }
        default { 'COULD NOT VERIFY' }
    }
    $safeDetail = ConvertTo-SoakReportSafeText -Text $Detail
    Write-Host "New-SoakReport: $word ($safeDetail)"
}

try {
    if ([string]::IsNullOrWhiteSpace($RunDir)) {
        Write-SoakReportVerdict 2 'RunDir parameter is required'
        exit 2
    }

    $basePath = (Get-Location).ProviderPath
    $resolvedRunDir = Resolve-SoakFullPath -Path $RunDir -BasePath $basePath
    if ([string]::IsNullOrWhiteSpace($OutDir)) {
        $resolvedOutDir = $resolvedRunDir
    } else {
        $resolvedOutDir = Resolve-SoakFullPath -Path $OutDir -BasePath $basePath
    }

    $resolvedBaseline = ''
    if (-not [string]::IsNullOrWhiteSpace($BaselineReport)) {
        $resolvedBaseline = Resolve-SoakFullPath -Path $BaselineReport -BasePath $basePath
    }

    $rawRun = Read-SoakRunDirectory -RunDir $resolvedRunDir
    $report = Build-SoakReportModel -RawRun $rawRun -BaselineReportPath $resolvedBaseline
    $written = Write-SoakReportArtifacts -Report $report -OutDir $resolvedOutDir

    $a = $report.assessment
    $cov = $report.coverage
    $ops = $report.operations
    $detail = "runId=$($report.run.runId) status=$($a.status) complete=$($a.complete) elapsed=$($cov.elapsedSeconds)s samples=$($cov.sampling.sampleCount) ops=$($ops.ok)/$($ops.total) md=$(ConvertTo-SoakReportSafePath $written.MdPath) json=$(ConvertTo-SoakReportSafePath $written.JsonPath)"

    if ($FailOnRunFailure -and $a.status -eq 'fail') {
        Write-SoakReportVerdict 1 $detail
        exit 1
    }

    Write-SoakReportVerdict 0 $detail
    exit 0
} catch {
    Write-SoakReportVerdict 2 $_.Exception.Message
    exit 2
}
