<#
.SYNOPSIS
    Regenerates the Drive-command conformance vectors owed by DEVICE-EXCHANGE 1.30 item HK (DRIVE-COMMAND-2026-12-04, FMSWIN-0625).

.DESCRIPTION
    Writes the vectors/drive-command-v1 corpus: a COMMAND_REQUEST manifest and a COMMAND_RESULT manifest, a sealed
    round trip and an expired request, every file produced by scripts\DriveCommandVectors - a console project that links
    the real sealed-box and packet codecs - never written by hand. The corpus is a proposal the release files beside
    the contract in the shared catalog; nothing in this repository consumes it. Hand-run (scripts/check-placement.jsonl).

    The sealed boxes use fresh randomness, so each run writes new box bytes and new digests; the two pinned device
    scalars keep the round trip replayable by any implementation.

    Exit codes (CHECK-VERDICT): 0 the corpus was written and every self-check passed; 1 the generator failed.
#>
[CmdletBinding()]
param(
    [string]$Out
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
if (-not $Out) { $Out = Join-Path $root 'publishing\vectors\drive-command-v1' }
$Out = [IO.Path]::GetFullPath($Out)

Write-Host "DriveCommandVectors: subject = the drive-command vector corpus; out = $Out"
$log = @(& dotnet run --project (Join-Path $root 'scripts\DriveCommandVectors') -- -Out $Out 2>&1 | ForEach-Object { $t = "$_"; Write-Host $t; $t })
if ($LASTEXITCODE -ne 0) {
    Write-Error "DriveCommandVectors: FAIL (the generator exited with $LASTEXITCODE)" -ErrorAction Continue
    exit 1
}
$verdict = @($log | Where-Object { $_ -match '^DriveCommandVectors: ' } | Select-Object -Last 1)
if (-not $verdict) { $verdict = "DriveCommandVectors: (no verdict line; exit $LASTEXITCODE)" }
Write-Host $verdict
exit 0
