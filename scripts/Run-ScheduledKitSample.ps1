<#
.SYNOPSIS
    Runs the scheduled kit sample host against a disposable temp store (FMSWIN-0944).

.DESCRIPTION
    Packs Sza.ExchangeKit and Sza.ScheduledKit into the local feed, builds tests/ScheduledKit.SampleHost (which
    references only the Sza.ScheduledKit package) and runs it: a stub host, one operation in a temp store, its listing
    and the list window rendered offscreen. A second run drives the five schedule verbs through the public members
    (add and the backup run need an installed FileDO). It starts two sessions, checks a missed slot and shared pause, forwards
    a run request, verifies a real copy and history entry, then hands over the host election. The temp store and the
    build output are removed.

.NOTES
    Exit codes: 0 - the listing, window, execution and handover checks pass; 1 - a step failed; 2 - could not verify
    (dotnet or the Sza.UiKit package the scheduled kit depends on is missing).
#>
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent

$uiKitVersion = ([xml][IO.File]::ReadAllText((Join-Path $root 'src\ScheduledKit\Sza.ScheduledKit.vbproj'))).SelectNodes(
    "//PackageReference[@Include='Sza.UiKit']") | ForEach-Object Version | Select-Object -First 1
if (-not (Get-Command dotnet -ErrorAction SilentlyContinue) -or
    -not (Test-Path -LiteralPath (Join-Path $root "dist\nuget\Sza.UiKit.$uiKitVersion.nupkg"))) {
    Write-Host "Run-ScheduledKitSample: COULD NOT VERIFY (dotnet or dist\nuget\Sza.UiKit.$uiKitVersion.nupkg is missing)"
    exit 2
}

foreach ($pack in 'Pack-ExchangeKit.ps1', 'Pack-ScheduledKit.ps1') {
    & (Join-Path $PSHOME 'pwsh.exe') -NoProfile -File (Join-Path $PSScriptRoot $pack)
    if ($LASTEXITCODE -ne 0) { Write-Host "Run-ScheduledKitSample: FAIL ($pack)"; exit 1 }
}

$work = Join-Path $root ("temp\scheduled-kit-sample-" + [guid]::NewGuid().ToString('N').Substring(0, 8))
New-Item -ItemType Directory -Force $work | Out-Null
$code = 1
try {
    $out = Join-Path $work 'sample'
    & dotnet build (Join-Path $root 'tests\ScheduledKit.SampleHost\ScheduledKit.SampleHost.vbproj') -c Release -o $out --nologo -v q
    if ($LASTEXITCODE -ne 0) { throw 'dotnet build of the sample failed' }

    & (Join-Path $out 'ScheduledKit.SampleHost.exe') $work
    if ($LASTEXITCODE -ne 0) { throw "the sample run failed (exit $LASTEXITCODE)" }
    # FMSWIN-0964: the public schedule verbs over a store of their own.
    & (Join-Path $out 'ScheduledKit.SampleHost.exe') (Join-Path $work 'commands') '--commands'
    if ($LASTEXITCODE -ne 0) { throw "the command surface run failed (exit $LASTEXITCODE)" }
    $code = 0
} catch {
    Write-Host "Run-ScheduledKitSample: $($_.Exception.Message)"
} finally {
    if (Test-Path -LiteralPath $work) { Remove-Item -LiteralPath $work -Recurse -Force -Confirm:$false }
}

Write-Host "Run-ScheduledKitSample: $(if ($code -eq 0) { 'PASS' } else { 'FAIL' })"
exit $code
