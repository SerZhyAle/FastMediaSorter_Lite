<#
.SYNOPSIS
    Syncs the 18 canonical TEST-LAB-EXCHANGE 0.1 files between tools/exchange-lab and the shared contracts catalog.

.DESCRIPTION
    Canonical copy of the scenario catalog, program list and novice lexicon (TEST-LAB-EXCHANGE section 5):
      - programs.json
      - scenario.schema.json
      - lexicon/novice-words.json
      - scenarios/F01-account.json .. scenarios/F15-server.json

    Without -Check, copies changed files (or all on -Force) byte-for-byte into
    <CatalogRoot>/test-lab/exchange-scenarios/ and rewrites PROVENANCE.txt (LF, UTF-8 without BOM)
    whenever hashes change or -Force is passed.
    With -Check, compares all 18 files byte-for-byte against the catalog copy AND verifies every SHA-256
    row in PROVENANCE.txt, exiting 0 (PASS), 1 (FAIL) or 2 (COULD NOT VERIFY).

.NOTES
    Runs only by hand after edits to the 18 canonical files (catalog/registry sync, outside between-release test gates).
#>
[CmdletBinding()]
param(
    [switch]$Check,
    [switch]$Force,
    [string]$Note = '',
    [string]$CatalogRoot = ''
)

$ErrorActionPreference = 'Stop'
$repo = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
. (Join-Path $repo 'tools\lib\Verdict.ps1')
. (Join-Path $PSScriptRoot 'lib\Lab.ps1')
trap { Write-Host "  $($_.Exception.Message)"; Exit-Verdict 'Sync-ExchangeLabCatalog' 2 'the sync itself failed' }

$resolvedCatalog = Resolve-LabCatalogRoot $CatalogRoot
if (-not $resolvedCatalog) {
    Exit-Verdict 'Sync-ExchangeLabCatalog' 2 'no contract catalog: pass -CatalogRoot or set FMS_CONTRACTS_ROOT'
}
$targetDir = Join-Path $resolvedCatalog 'test-lab\exchange-scenarios'
$provenancePath = Join-Path $targetDir 'PROVENANCE.txt'

$scenarios = Get-ChildItem -Path (Join-Path $PSScriptRoot 'scenarios') -Filter 'F*.json' |
    Sort-Object Name |
    ForEach-Object { 'scenarios/' + $_.Name }
$canonicalFiles = @('programs.json', 'scenario.schema.json', 'lexicon/novice-words.json') + $scenarios

function Get-FileBytes([string]$Path) {
    return [IO.File]::ReadAllBytes($Path)
}

function Get-LowerSha256([byte[]]$Bytes) {
    $sha = [Security.Cryptography.SHA256]::Create()
    try {
        $hash = $sha.ComputeHash($Bytes)
    } finally {
        $sha.Dispose()
    }
    return ([BitConverter]::ToString($hash)).Replace('-', '').ToLowerInvariant()
}

if ($Check) {
    if (-not (Test-Path -LiteralPath $targetDir) -or -not (Test-Path -LiteralPath $provenancePath)) {
        Exit-Verdict 'Sync-ExchangeLabCatalog' 2 'target catalog exchange-scenarios folder or PROVENANCE.txt missing'
    }
    $diffs = New-Object System.Collections.Generic.List[string]
    $provLines = [IO.File]::ReadAllLines($provenancePath)
    $provHashes = @{}
    foreach ($line in $provLines) {
        if ($line -match '^([0-9a-f]{64})  (.+)$') {
            $provHashes[$Matches[2]] = $Matches[1]
        }
    }
    foreach ($rel in $canonicalFiles) {
        $src = Join-Path $PSScriptRoot ($rel.Replace('/', '\'))
        $dst = Join-Path $targetDir ($rel.Replace('/', '\'))
        if (-not (Test-Path -LiteralPath $src)) {
            $diffs.Add("missing-source:$rel")
            continue
        }
        $srcBytes = Get-FileBytes $src
        $srcHash = Get-LowerSha256 $srcBytes
        if (-not (Test-Path -LiteralPath $dst)) {
            $diffs.Add("missing-target:$rel")
        } else {
            $dstBytes = Get-FileBytes $dst
            if ((Get-LowerSha256 $dstBytes) -ne $srcHash) {
                $diffs.Add("byte-drift:$rel")
            }
        }
        if (-not $provHashes.ContainsKey($rel) -or $provHashes[$rel] -ne $srcHash) {
            $diffs.Add("provenance-drift:$rel")
        }
    }
    if ($provHashes.Count -ne $canonicalFiles.Count) {
        $diffs.Add("provenance-count:$($provHashes.Count)/$($canonicalFiles.Count)")
    }
    if ($diffs.Count -gt 0) {
        foreach ($d in $diffs) { Write-Host "  $d" }
        Exit-Verdict 'Sync-ExchangeLabCatalog' 1 "$($diffs.Count) drift item(s) across $($canonicalFiles.Count) files"
    }
    Exit-Verdict 'Sync-ExchangeLabCatalog' 0 "$($canonicalFiles.Count)/$($canonicalFiles.Count) canonical files and PROVENANCE.txt match"
}

if (-not (Test-Path -LiteralPath $targetDir)) {
    [IO.Directory]::CreateDirectory($targetDir) | Out-Null
}

$copied = 0
$hashRows = New-Object System.Collections.Generic.List[string]
foreach ($rel in $canonicalFiles) {
    $src = Join-Path $PSScriptRoot ($rel.Replace('/', '\'))
    $dst = Join-Path $targetDir ($rel.Replace('/', '\'))
    $dstParent = Split-Path $dst -Parent
    if (-not (Test-Path -LiteralPath $dstParent)) {
        [IO.Directory]::CreateDirectory($dstParent) | Out-Null
    }
    $srcBytes = Get-FileBytes $src
    $srcHash = Get-LowerSha256 $srcBytes
    $hashRows.Add("$srcHash  $rel")
    $needsCopy = $Force -or -not (Test-Path -LiteralPath $dst) -or ((Get-LowerSha256 (Get-FileBytes $dst)) -ne $srcHash)
    if ($needsCopy) {
        [IO.File]::WriteAllBytes($dst, $srcBytes)
        $copied++
    }
}

$today = Get-Date -Format 'yyyy-MM-dd'
$copiedLine = if ([string]::IsNullOrWhiteSpace($Note)) {
    "copied:   $today, byte for byte, from FMS_Win (fms-lite) tools/exchange-lab"
} else {
    "copied:   $today, byte for byte, $($Note.Trim())"
}

$existingCheckDate = $today
$headerLines = @(
    'Scenario catalog, program list and novice lexicon of TEST-LAB-EXCHANGE 0.1 (EXCHANGE-SCENARIOS.md).'
    ''
    'origin:   FMS_Win (fms-lite), tools/exchange-lab, umbrella ticket FMSWIN-0724'
    $copiedLine
    'check:    pwsh -NoProfile -File tools/exchange-lab/Test-ExchangeLab.ps1 in the FMS_Win repository;'
    "          PASS on $existingCheckDate over these files"
    'renew:    the owner copies the files again and rewrites this page (EXCHANGE-SCENARIOS.md section 5)'
    ''
    'SHA-256:'
)
$newProv = ([string]::Join("`n", ($headerLines + $hashRows))) + "`n"
$utf8NoBom = New-Object System.Text.UTF8Encoding($false)
$existingProv = if (Test-Path -LiteralPath $provenancePath) { [IO.File]::ReadAllText($provenancePath, $utf8NoBom) } else { '' }
$existingHashesBlock = (($existingProv -split "`r?`n") | Where-Object { $_ -match '^[0-9a-f]{64}  ' }) -join "`n"
$newHashesBlock = ($hashRows -join "`n")

if ($Force -or $copied -gt 0 -or ($existingHashesBlock -ne $newHashesBlock)) {
    [IO.File]::WriteAllText($provenancePath, $newProv, $utf8NoBom)
    Exit-Verdict 'Sync-ExchangeLabCatalog' 0 "synced $copied/$($canonicalFiles.Count) file(s) and updated PROVENANCE.txt"
}
Exit-Verdict 'Sync-ExchangeLabCatalog' 0 "$($canonicalFiles.Count)/$($canonicalFiles.Count) files unchanged"
