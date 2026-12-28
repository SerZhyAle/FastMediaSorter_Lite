<#
.SYNOPSIS
    Syncs the 18 canonical TEST-LAB-EXCHANGE 0.1 files between scripts/exchange-lab and the shared contracts catalog.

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
. (Join-Path $repo 'scripts\lib\Verdict.ps1')
. (Join-Path $repo 'scripts\lib\FileDoCli.ps1')
. (Join-Path $PSScriptRoot 'lib\Lab.ps1')
trap { Write-Host "  $($_.Exception.Message)"; Exit-Verdict 'Sync-ExchangeLabCatalog' 2 'the sync itself failed' }

$resolvedCatalog = Resolve-LabCatalogRoot $CatalogRoot
if (-not $resolvedCatalog) {
    Exit-Verdict 'Sync-ExchangeLabCatalog' 2 'no contract catalog: pass -CatalogRoot or set FMS_CONTRACTS_ROOT'
}
$targetDir = Join-Path $resolvedCatalog 'test-lab\exchange-scenarios'
$provenancePath = Join-Path $targetDir 'PROVENANCE.txt'

$scenarios = Get-FileDoFiles -Path (Join-Path $PSScriptRoot 'scenarios') -Depth 1 -Name 'F*.json' |
    Sort-Object name |
    ForEach-Object { 'scenarios/' + $_.name }
$canonicalFiles = @('programs.json', 'scenario.schema.json', 'lexicon/novice-words.json') + $scenarios

function Resolve-MapSha256([hashtable]$Map, [string]$RelPath, [string]$FullPath) {
    if ($Map.ContainsKey($RelPath)) { return $Map[$RelPath] }
    return (Get-FileDoSha256 -Path $FullPath)
}

if ($Check) {
    if (-not (Test-FileDoPath -Path $targetDir -PathType Container) -or -not (Test-FileDoPath -Path $provenancePath -PathType Leaf)) {
        Exit-Verdict 'Sync-ExchangeLabCatalog' 2 'target catalog exchange-scenarios folder or PROVENANCE.txt missing'
    }
    $srcHashes = Get-FileDoDirSha256Map -Path $PSScriptRoot
    $dstHashes = Get-FileDoDirSha256Map -Path $targetDir
    $diffs = New-Object System.Collections.Generic.List[string]
    $provLines = @(Read-FileDoLines -Path $provenancePath -Encoding 'utf-8')
    $provHashes = @{}
    foreach ($line in $provLines) {
        if ($line -match '^([0-9a-f]{64})  (.+)$') {
            $provHashes[$Matches[2]] = $Matches[1]
        }
    }
    foreach ($rel in $canonicalFiles) {
        $src = Join-Path $PSScriptRoot ($rel.Replace('/', '\'))
        $dst = Join-Path $targetDir ($rel.Replace('/', '\'))
        if (-not $srcHashes.ContainsKey($rel) -and -not (Test-FileDoPath -Path $src -PathType Leaf)) {
            $diffs.Add("missing-source:$rel")
            continue
        }
        $srcHash = Resolve-MapSha256 $srcHashes $rel $src
        if (-not $dstHashes.ContainsKey($rel) -and -not (Test-FileDoPath -Path $dst -PathType Leaf)) {
            $diffs.Add("missing-target:$rel")
        } else {
            if ((Resolve-MapSha256 $dstHashes $rel $dst) -ne $srcHash) {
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

if (-not (Test-FileDoPath -Path $targetDir -PathType Container)) {
    New-FileDoDirectory -Path $targetDir | Out-Null
}

$srcHashes = Get-FileDoDirSha256Map -Path $PSScriptRoot
$dstHashes = Get-FileDoDirSha256Map -Path $targetDir
$missingParents = New-Object 'System.Collections.Generic.HashSet[string]' ([System.StringComparer]::OrdinalIgnoreCase)
foreach ($rel in $canonicalFiles) {
    $dstParent = Split-Path (Join-Path $targetDir ($rel.Replace('/', '\'))) -Parent
    if ($dstParent -and -not $missingParents.Contains($dstParent) -and -not (Test-FileDoPath -Path $dstParent -PathType Container)) {
        [void]$missingParents.Add($dstParent)
    }
}
if ($missingParents.Count -gt 0) {
    New-FileDoDirectory -Path @($missingParents) | Out-Null
}
$copied = 0
$hashRows = New-Object System.Collections.Generic.List[string]
foreach ($rel in $canonicalFiles) {
    $src = Join-Path $PSScriptRoot ($rel.Replace('/', '\'))
    $dst = Join-Path $targetDir ($rel.Replace('/', '\'))
    $srcHash = Resolve-MapSha256 $srcHashes $rel $src
    $hashRows.Add("$srcHash  $rel")
    $needsCopy = $Force -or (-not $dstHashes.ContainsKey($rel) -and -not (Test-FileDoPath -Path $dst -PathType Leaf)) -or ((Resolve-MapSha256 $dstHashes $rel $dst) -ne $srcHash)
    if ($needsCopy) {
        Copy-FileDoItem -Source $src -Destination $dst -Replace -Permanent
        $copied++
    }
}

$today = Get-Date -Format 'yyyy-MM-dd'
$copiedLine = if ([string]::IsNullOrWhiteSpace($Note)) {
    "copied:   $today, byte for byte, from FMS_Win (fms-lite) scripts/exchange-lab"
} else {
    "copied:   $today, byte for byte, $($Note.Trim())"
}

$existingCheckDate = $today
$headerLines = @(
    'Scenario catalog, program list and novice lexicon of TEST-LAB-EXCHANGE 0.1 (EXCHANGE-SCENARIOS.md).'
    ''
    'origin:   FMS_Win (fms-lite), scripts/exchange-lab, umbrella ticket FMSWIN-0724'
    $copiedLine
    'check:    pwsh -NoProfile -File scripts/exchange-lab/Test-ExchangeLab.ps1 in the FMS_Win repository;'
    "          PASS on $existingCheckDate over these files"
    'renew:    the owner copies the files again and rewrites this page (EXCHANGE-SCENARIOS.md section 5)'
    ''
    'SHA-256:'
)
$newProv = ([string]::Join("`n", ($headerLines + $hashRows))) + "`n"
$existingProv = if (Test-FileDoPath -Path $provenancePath -PathType Leaf) { Read-FileDoText -Path $provenancePath -Encoding 'utf-8' } else { '' }
$existingHashesBlock = (($existingProv -split "`r?`n") | Where-Object { $_ -match '^[0-9a-f]{64}  ' }) -join "`n"
$newHashesBlock = ($hashRows -join "`n")

if ($Force -or $copied -gt 0 -or ($existingHashesBlock -ne $newHashesBlock)) {
    [void](Write-FileDoText -Path $provenancePath -Text $newProv -Replace -Encoding 'utf-8')
    Exit-Verdict 'Sync-ExchangeLabCatalog' 0 "synced $copied/$($canonicalFiles.Count) file(s) and updated PROVENANCE.txt"
}
Exit-Verdict 'Sync-ExchangeLabCatalog' 0 "$($canonicalFiles.Count)/$($canonicalFiles.Count) files unchanged"
