<#
.SYNOPSIS
    Fixture self-test of scripts/Test-LocalDocRegistry.ps1: the check passes a sound local corpus and fails each
    kind of defect for its own reason.

.DESCRIPTION
    Writes throw-away corpora under %TEMP% (a root with PLAN and its registry) and runs the
    check against each as a child process with -Root. Nothing in the repository is read or written. About ten
    child processes; run it after a change to the check.

    Ends in the shared one-line verdict (CHECK-VERDICT).
#>
[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$RepoRoot = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
. (Join-Path $RepoRoot 'scripts\lib\Verdict.ps1')
. (Join-Path $RepoRoot 'scripts\lib\FileDoCli.ps1')
trap { Write-Host "  $($_.Exception.Message)"; Exit-Verdict 'LocalDocRegistry' 2 'the self-test could not run' }
Write-Subject 'LocalDocRegistry' 'scripts/Test-LocalDocRegistry.ps1 against throw-away local corpora'

$Check = Join-Path $RepoRoot 'scripts\Test-LocalDocRegistry.ps1'
$selfRes = if (Test-FileDoCliOption -Name 'query processes' -Option '--pid') { Invoke-FileDoJson -Operation 'query processes' -Arguments @('query', 'processes', '--pid', [string]$PID) -AllowExitCodes @(0) } else { $null }
$pwsh = if ($selfRes -and $selfRes.Ok -and $selfRes.Json.data -and $selfRes.Json.data.PSObject.Properties['processes'] -and @($selfRes.Json.data.processes).Count -gt 0 -and @($selfRes.Json.data.processes)[0].path) { [string](@($selfRes.Json.data.processes)[0].path) } else { (Get-Process -Id $PID).Path }
$work = Join-Path ([IO.Path]::GetTempPath()) ("fms-local-doc-registry-" + [guid]::NewGuid().ToString('N'))

$record = '{"path":"index.md","topic":"Index","area":"engineering","triggers":["change"],"role":"source"}'
$tickets = '{"path":"T-*.md","topic":"Tickets","area":"engineering","triggers":["change"],"role":"source"}'
$archive = '{"path":"DONE/**","topic":"Archive","area":"engineering","triggers":["close"],"role":"source","frozen":true}'
$sound = [ordered]@{
    'PLAN/DOCUMENT_REGISTRY.jsonl' = "$record`n$tickets`n$archive`n"
    'PLAN/index.md'                = "# Index`n`n[ticket](T-1.md#goals) and [old](DONE/old.md) and ``[code](nowhere.md)```n"
    'PLAN/T-1.md'                  = "# T-1`n`n## Goals`n"
    'PLAN/DONE/old.md'             = "# Old`n`n[gone](moved-away.md)`n"
}

$failures = [Collections.Generic.List[string]]::new()
$cases = 0
# One corpus: the sound one with these files replaced or added ($null removes a file).
function Expect([string]$name, [int]$code, [string]$message, [hashtable]$changes = @{}) {
    $script:cases++
    $root = Join-Path $work "case$script:cases"
    $files = [ordered]@{}
    foreach ($key in $sound.Keys) { $files[$key] = $sound[$key] }
    foreach ($key in $changes.Keys) { $files[$key] = $changes[$key] }
    [void](New-FileDoDirectory -Path $root)
    foreach ($key in $files.Keys) {
        if ($null -eq $files[$key]) { continue }
        $path = Join-Path $root $key
        [void](Write-FileDoText -Path $path -Text $files[$key] -Replace)
    }
    $out = @(& $pwsh -NoProfile -File $Check -Root $root 2>&1 | ForEach-Object { "$_" })
    $got = $LASTEXITCODE
    $text = $out -join "`n"
    if ($got -eq $code -and $text.Contains($message)) { Write-Host "  ok    $name" -ForegroundColor Green }
    else { Write-Host "  WRONG $name (wanted exit $code '$message', got exit $got)" -ForegroundColor Red; $out | ForEach-Object { Write-Host "        $_" }; $failures.Add($name) }
}

try {
    Expect 'a sound corpus passes; a broken link inside the frozen archive and one inside code are not judged' 0 '3 documents'
    Expect 'an undeclared document fails' 1 'undeclared document: stray.md' @{ 'PLAN/stray.md' = "# Stray`n" }
    Expect 'a declared file that is gone fails' 1 'declared file missing: index.md' @{ 'PLAN/index.md' = $null }
    Expect 'a broken link in an active document fails' 1 'T-1.md: missing target: nope.md' @{ 'PLAN/T-1.md' = "# T-1`n`n## Goals`n[x](nope.md)`n" }
    Expect 'a broken link into the archive fails' 1 'missing target: DONE/gone.md' @{ 'PLAN/T-1.md' = "# T-1`n`n## Goals`n[x](DONE/gone.md)`n" }
    Expect 'a missing anchor fails' 1 'missing anchor: T-1.md#goals' @{ 'PLAN/T-1.md' = "# T-1`n" }
    Expect 'a missing image in a mockup page fails' 1 'missing target: shot.png' @{ 'PLAN/T-1.md' = "# T-1`n`n## Goals`n<img src=`"shot.png`">`n" }
    Expect 'a file named by the tracked registry fails' 1 'the tracked registry names a local file' @{ 'dev/DOCUMENT_REGISTRY.jsonl' = "{`"path`":`"PLAN/T-1.md`"}`n" }
    Expect 'a corpus with no registry fails' 1 'has no registry' @{ 'PLAN/DOCUMENT_REGISTRY.jsonl' = $null }
    Expect 'a checkout with no corpus is could-not-verify' 2 'no local corpus' @{ 'PLAN/DOCUMENT_REGISTRY.jsonl' = $null; 'PLAN/index.md' = $null; 'PLAN/T-1.md' = $null; 'PLAN/DONE/old.md' = $null }
} finally {
    Remove-FileDoItem -Path $work -Permanent -IgnoreErrors
}

if ($failures.Count -gt 0) {
    Exit-Verdict 'LocalDocRegistry' 1 "$($failures.Count) case(s) wrong: $($failures -join '; ')"
}
Exit-Verdict 'LocalDocRegistry' 0 "the check passes a sound corpus and fails each defect for its own reason; run=$cases skipped=0"
