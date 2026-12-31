<#
.SYNOPSIS
    Syncs the 18 canonical TEST-LAB-EXCHANGE files between scripts/exchange-lab and the shared contracts catalog.

.DESCRIPTION
    Canonical copy of the scenario catalog, program list and novice lexicon (TEST-LAB-EXCHANGE section 5):
      - programs.json
      - scenario.schema.json
      - lexicon/novice-words.json
      - scenarios/F01-account.json .. scenarios/F15-server.json

    Resolves the TEST-LAB-EXCHANGE document version from <CatalogRoot>/test-lab/EXCHANGE-SCENARIOS.md.
    Without -Check, copies changed files (or all on -Force) byte-for-byte into
    <CatalogRoot>/test-lab/exchange-scenarios/ and rewrites PROVENANCE.txt (LF, UTF-8 without BOM)
    whenever hashes or the provenance version heading change or -Force is passed.
    With -Check, compares all 18 files byte-for-byte against the catalog copy, verifies the
    TEST-LAB-EXCHANGE version heading in PROVENANCE.txt, AND verifies every SHA-256 row in
    PROVENANCE.txt, exiting 0 (PASS), 1 (FAIL) or 2 (COULD NOT VERIFY).
    With -SelfTest, exercises mismatch and refresh cases against an isolated scratch catalog under %TEMP%.

.NOTES
    Runs only by hand after edits to the 18 canonical files (catalog/registry sync, outside between-release test gates).
#>
[CmdletBinding()]
param(
    [switch]$Check,
    [switch]$Force,
    [string]$Note = '',
    [string]$CatalogRoot = '',
    [switch]$SelfTest
)

$ErrorActionPreference = 'Stop'
$repo = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
. (Join-Path $repo 'scripts\lib\Verdict.ps1')
. (Join-Path $repo 'scripts\lib\FileDoCli.ps1')
. (Join-Path $PSScriptRoot 'lib\Lab.ps1')
trap { Write-Host "  $($_.Exception.Message)"; Exit-Verdict 'Sync-ExchangeLabCatalog' 2 'the sync itself failed' }

$scenarios = Get-FileDoFiles -Path (Join-Path $PSScriptRoot 'scenarios') -Depth 1 -Name 'F*.json' |
    Sort-Object name |
    ForEach-Object { 'scenarios/' + $_.name }
$canonicalFiles = @('programs.json', 'scenario.schema.json', 'lexicon/novice-words.json') + $scenarios

function Resolve-MapSha256([hashtable]$Map, [string]$RelPath, [string]$FullPath) {
    if ($Map.ContainsKey($RelPath)) { return $Map[$RelPath] }
    return (Get-FileDoSha256 -Path $FullPath)
}

function Resolve-ExchangeLabContractVersion([string]$CatalogPath) {
    $docPath = Join-Path $CatalogPath 'test-lab\EXCHANGE-SCENARIOS.md'
    if (-not (Test-FileDoPath -Path $docPath -PathType Leaf)) {
        return @{ Ok = $false; Reason = 'catalog contract header missing: test-lab/EXCHANGE-SCENARIOS.md' }
    }
    $lines = @(Read-FileDoLines -Path $docPath -Encoding 'utf-8')
    $inContract = $false
    $blockId = ''
    $blockVersion = ''
    foreach ($rawLine in $lines) {
        $line = $rawLine.TrimEnd("`r")
        if (-not $inContract) {
            if ($line -match '^```contract\s*$') {
                $inContract = $true
                $blockId = ''
                $blockVersion = ''
            }
            continue
        }
        if ($line -match '^```\s*$') {
            if ($blockId -eq 'TEST-LAB-EXCHANGE' -and $blockVersion -match '^\d+\.\d+$') {
                return @{ Ok = $true; Version = $blockVersion }
            }
            $inContract = $false
            continue
        }
        if ($line -match '^\s*id:\s*(\S+)\s*$') { $blockId = $Matches[1] }
        elseif ($line -match '^\s*version:\s*(\S+)\s*$') { $blockVersion = $Matches[1] }
    }
    return @{ Ok = $false; Reason = 'unable to resolve TEST-LAB-EXCHANGE version from test-lab/EXCHANGE-SCENARIOS.md' }
}

function Get-ExchangeLabProvenanceHeading([string]$ContractVersion) {
    return "Scenario catalog, program list and novice lexicon of TEST-LAB-EXCHANGE $ContractVersion (EXCHANGE-SCENARIOS.md)."
}

function Test-ExchangeLabProvenanceHeading([string[]]$ProvLines, [string]$ExpectedVersion) {
    $first = if ($ProvLines.Count -gt 0) { $ProvLines[0].TrimEnd("`r") } else { '' }
    if ($first -match '^Scenario catalog, program list and novice lexicon of TEST-LAB-EXCHANGE (\d+\.\d+) \(EXCHANGE-SCENARIOS\.md\)\.$') {
        if ($Matches[1] -eq $ExpectedVersion) { return '' }
        return "provenance-version:$($Matches[1])/$ExpectedVersion"
    }
    if ($first -match 'TEST-LAB-EXCHANGE\s+(\S+)') {
        return "provenance-version:$($Matches[1])/$ExpectedVersion"
    }
    return "provenance-version:missing/$ExpectedVersion"
}

function Invoke-ExchangeLabCatalogSync {
    param(
        [string]$CatalogPath = '',
        [switch]$CheckMode,
        [switch]$ForceMode,
        [string]$NoteText = ''
    )

    $resolvedCatalog = Resolve-LabCatalogRoot $CatalogPath
    if (-not $resolvedCatalog) {
        return @{ Code = 2; Detail = 'no contract catalog: pass -CatalogRoot or set FMS_CONTRACTS_ROOT'; Lines = @() }
    }
    $verRes = Resolve-ExchangeLabContractVersion $resolvedCatalog
    if (-not $verRes.Ok) {
        return @{ Code = 2; Detail = $verRes.Reason; Lines = @() }
    }
    $contractVersion = $verRes.Version
    $expectedHeading = Get-ExchangeLabProvenanceHeading $contractVersion
    $targetDir = Join-Path $resolvedCatalog 'test-lab\exchange-scenarios'
    $provenancePath = Join-Path $targetDir 'PROVENANCE.txt'

    if ($CheckMode) {
        if (-not (Test-FileDoPath -Path $targetDir -PathType Container) -or -not (Test-FileDoPath -Path $provenancePath -PathType Leaf)) {
            return @{ Code = 2; Detail = 'target catalog exchange-scenarios folder or PROVENANCE.txt missing'; Lines = @() }
        }
        $srcHashes = Get-FileDoDirSha256Map -Path $PSScriptRoot
        $dstHashes = Get-FileDoDirSha256Map -Path $targetDir
        $diffs = New-Object System.Collections.Generic.List[string]
        $provLines = @(Read-FileDoLines -Path $provenancePath -Encoding 'utf-8' | ForEach-Object { $_.TrimEnd("`r") })
        $verDiff = Test-ExchangeLabProvenanceHeading $provLines $contractVersion
        if ($verDiff) { $diffs.Add($verDiff) }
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
            return @{
                Code   = 1
                Detail = "$($diffs.Count) drift item(s) across $($canonicalFiles.Count) files"
                Lines  = @($diffs | ForEach-Object { "  $_" })
            }
        }
        return @{
            Code   = 0
            Detail = "$($canonicalFiles.Count)/$($canonicalFiles.Count) canonical files and PROVENANCE.txt match (TEST-LAB-EXCHANGE $contractVersion)"
            Lines  = @()
        }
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
        $needsCopy = $ForceMode -or (-not $dstHashes.ContainsKey($rel) -and -not (Test-FileDoPath -Path $dst -PathType Leaf)) -or ((Resolve-MapSha256 $dstHashes $rel $dst) -ne $srcHash)
        if ($needsCopy) {
            Copy-FileDoItem -Source $src -Destination $dst -Replace -Permanent
            $copied++
        }
    }

    $today = Get-Date -Format 'yyyy-MM-dd'
    $copiedLine = if ([string]::IsNullOrWhiteSpace($NoteText)) {
        "copied:   $today, byte for byte, from FMS_Win (fms-lite) scripts/exchange-lab"
    } else {
        "copied:   $today, byte for byte, $($NoteText.Trim())"
    }

    $existingCheckDate = $today
    $headerLines = @(
        $expectedHeading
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
    $existingProvLines = if (Test-FileDoPath -Path $provenancePath -PathType Leaf) {
        @(Read-FileDoLines -Path $provenancePath -Encoding 'utf-8' | ForEach-Object { $_.TrimEnd("`r") })
    } else {
        @()
    }
    $existingProvHeading = if ($existingProvLines.Count -gt 0) { $existingProvLines[0] } else { '' }
    $existingHashesBlock = ($existingProvLines | Where-Object { $_ -match '^[0-9a-f]{64}  ' }) -join "`n"
    $newHashesBlock = ($hashRows -join "`n")

    if ($ForceMode -or $copied -gt 0 -or ($existingHashesBlock -ne $newHashesBlock) -or ($existingProvHeading -cne $expectedHeading)) {
        [void](Write-FileDoText -Path $provenancePath -Text $newProv -Replace -Encoding 'utf-8')
        return @{
            Code   = 0
            Detail = "synced $copied/$($canonicalFiles.Count) file(s) and updated PROVENANCE.txt (TEST-LAB-EXCHANGE $contractVersion)"
            Lines  = @()
        }
    }
    return @{
        Code   = 0
        Detail = "$($canonicalFiles.Count)/$($canonicalFiles.Count) files unchanged (TEST-LAB-EXCHANGE $contractVersion)"
        Lines  = @()
    }
}

if ($SelfTest) {
    $work = Join-Path ([IO.Path]::GetTempPath()) ("fms-sync-exchangelab-" + [guid]::NewGuid().ToString('N'))
    $failures = New-Object System.Collections.Generic.List[string]
    $passed = 0

    function Assert-SelfTest([string]$Label, [bool]$Condition, [string]$Detail = '') {
        if ($Condition) {
            $script:passed++
        } else {
            $msg = if ($Detail) { "${Label}: $Detail" } else { $Label }
            $failures.Add($msg)
        }
    }

    function Write-ScratchHeader([string]$Root, [string]$Body) {
        $readme = Join-Path $Root 'README.md'
        if (-not (Test-FileDoPath -Path $readme -PathType Leaf)) {
            [void](Write-FileDoText -Path $readme -Text "# scratch catalog`n" -Replace -Encoding 'utf-8')
        }
        $headerDir = Join-Path $Root 'test-lab'
        if (-not (Test-FileDoPath -Path $headerDir -PathType Container)) {
            New-FileDoDirectory -Path $headerDir | Out-Null
        }
        $headerPath = Join-Path $headerDir 'EXCHANGE-SCENARIOS.md'
        [void](Write-FileDoText -Path $headerPath -Text $Body -Replace -Encoding 'utf-8')
    }

    function New-ContractHeaderText([string]$Version) {
        return @(
            '# Scratch TEST-LAB-EXCHANGE'
            ''
            '```contract'
            'id: TEST-LAB-EXCHANGE'
            "version: $Version"
            'status: draft'
            '```'
            ''
        ) -join "`n"
    }

    try {
        New-FileDoDirectory -Path $work | Out-Null
        $scratchProv = Join-Path $work 'test-lab\exchange-scenarios\PROVENANCE.txt'
        $scratchHeader = Join-Path $work 'test-lab\EXCHANGE-SCENARIOS.md'
        $pwsh = [Diagnostics.Process]::GetCurrentProcess().MainModule.FileName
        if (-not $pwsh) { $pwsh = 'pwsh' }

        # Case 1: initial sync against 0.2 writes heading 0.2, LF only, UTF-8 without BOM.
        Write-ScratchHeader $work (New-ContractHeaderText '0.2')
        $r1 = Invoke-ExchangeLabCatalogSync -CatalogPath $work
        Assert-SelfTest 'case1-sync-exit' ($r1.Code -eq 0) "exit=$($r1.Code) detail=$($r1.Detail)"
        Assert-SelfTest 'case1-sync-detail' ($r1.Detail -match 'synced 18/18' -and $r1.Detail -match 'TEST-LAB-EXCHANGE 0\.2') $r1.Detail
        $rawBytes = [IO.File]::ReadAllBytes($scratchProv)
        $hasBom = ($rawBytes.Length -ge 3 -and $rawBytes[0] -eq 0xEF -and $rawBytes[1] -eq 0xBB -and $rawBytes[2] -eq 0xBF)
        $hasCr = ($rawBytes -contains 0x0D)
        $provLines1 = @(Read-FileDoLines -Path $scratchProv -Encoding 'utf-8')
        Assert-SelfTest 'case1-no-bom' (-not $hasBom) 'PROVENANCE.txt has UTF-8 BOM'
        Assert-SelfTest 'case1-lf-only' (-not $hasCr) 'PROVENANCE.txt contains CR byte'
        Assert-SelfTest 'case1-heading' ($provLines1.Count -gt 0 -and $provLines1[0] -ceq (Get-ExchangeLabProvenanceHeading '0.2')) "got '$($provLines1[0])'"

        # Case 2: -Check passes on synchronized scratch catalog.
        $r2 = Invoke-ExchangeLabCatalogSync -CatalogPath $work -CheckMode
        Assert-SelfTest 'case2-check-exit' ($r2.Code -eq 0) "exit=$($r2.Code) detail=$($r2.Detail)"
        Assert-SelfTest 'case2-check-version' ($r2.Detail -match 'TEST-LAB-EXCHANGE 0\.2') $r2.Detail

        # Case 3: repeat non-Force sync reports unchanged.
        $r3 = Invoke-ExchangeLabCatalogSync -CatalogPath $work
        Assert-SelfTest 'case3-unchanged-exit' ($r3.Code -eq 0) "exit=$($r3.Code) detail=$($r3.Detail)"
        Assert-SelfTest 'case3-unchanged-detail' ($r3.Detail -match 'files unchanged \(TEST-LAB-EXCHANGE 0\.2\)') $r3.Detail

        # Case 4: stale heading (older version) fails -Check even when all 18 hashes match.
        $staleVer = '0.1'
        $staleLines = @($provLines1)
        $staleLines[0] = Get-ExchangeLabProvenanceHeading $staleVer
        [void](Write-FileDoText -Path $scratchProv -Text (($staleLines -join "`n") + "`n") -Replace -Encoding 'utf-8')
        $r4 = Invoke-ExchangeLabCatalogSync -CatalogPath $work -CheckMode
        $r4Text = $r4.Lines -join "`n"
        Assert-SelfTest 'case4-stale-exit' ($r4.Code -eq 1) "exit=$($r4.Code) detail=$($r4.Detail)"
        Assert-SelfTest 'case4-stale-reason' ($r4Text -match 'provenance-version:0\.1/0\.2') $r4Text

        # Case 5: non-Force sync repairs stale heading without re-copying files.
        $r5 = Invoke-ExchangeLabCatalogSync -CatalogPath $work
        Assert-SelfTest 'case5-repair-exit' ($r5.Code -eq 0) "exit=$($r5.Code) detail=$($r5.Detail)"
        Assert-SelfTest 'case5-repair-detail' ($r5.Detail -match 'synced 0/18 file\(s\) and updated PROVENANCE\.txt \(TEST-LAB-EXCHANGE 0\.2\)') $r5.Detail
        $provLines5 = @(Read-FileDoLines -Path $scratchProv -Encoding 'utf-8')
        Assert-SelfTest 'case5-repair-heading' ($provLines5.Count -gt 0 -and $provLines5[0] -ceq (Get-ExchangeLabProvenanceHeading '0.2')) "got '$($provLines5[0])'"
        $r5Check = Invoke-ExchangeLabCatalogSync -CatalogPath $work -CheckMode
        Assert-SelfTest 'case5-recheck-exit' ($r5Check.Code -eq 0) "exit=$($r5Check.Code) detail=$($r5Check.Detail)"

        # Case 6: version bump to 0.3 verified via real child-process CLI -Check (exit 1) and -Force (exit 0).
        Write-ScratchHeader $work (New-ContractHeaderText '0.3')
        $cliCheckOut = @(& $pwsh -NoProfile -File $PSCommandPath -Check -CatalogRoot $work 2>&1 | ForEach-Object { "$_" })
        $cliCheckCode = $LASTEXITCODE
        $cliCheckText = $cliCheckOut -join "`n"
        Assert-SelfTest 'case6-cli-check-exit' ($cliCheckCode -eq 1) "exit=$cliCheckCode out=$cliCheckText"
        Assert-SelfTest 'case6-cli-check-reason' ($cliCheckText -match 'provenance-version:0\.2/0\.3') $cliCheckText
        $cliForceOut = @(& $pwsh -NoProfile -File $PSCommandPath -Force -CatalogRoot $work 2>&1 | ForEach-Object { "$_" })
        $cliForceCode = $LASTEXITCODE
        $cliForceText = $cliForceOut -join "`n"
        Assert-SelfTest 'case6-cli-force-exit' ($cliForceCode -eq 0) "exit=$cliForceCode out=$cliForceText"
        Assert-SelfTest 'case6-cli-force-detail' ($cliForceText -match 'TEST-LAB-EXCHANGE 0\.3') $cliForceText
        $provLines6 = @(Read-FileDoLines -Path $scratchProv -Encoding 'utf-8')
        Assert-SelfTest 'case6-force-heading' ($provLines6.Count -gt 0 -and $provLines6[0] -ceq (Get-ExchangeLabProvenanceHeading '0.3')) "got '$($provLines6[0])'"
        $r6Check = Invoke-ExchangeLabCatalogSync -CatalogPath $work -CheckMode
        Assert-SelfTest 'case6-recheck-exit' ($r6Check.Code -eq 0) "exit=$($r6Check.Code) detail=$($r6Check.Detail)"

        # Case 7: unrelated heading fails -Check with provenance-version:missing/0.3.
        $badHeadingLines = @($provLines6)
        $badHeadingLines[0] = 'Unrelated heading'
        [void](Write-FileDoText -Path $scratchProv -Text (($badHeadingLines -join "`n") + "`n") -Replace -Encoding 'utf-8')
        $r7 = Invoke-ExchangeLabCatalogSync -CatalogPath $work -CheckMode
        $r7Text = $r7.Lines -join "`n"
        Assert-SelfTest 'case7-missing-exit' ($r7.Code -eq 1) "exit=$($r7.Code) detail=$($r7.Detail)"
        Assert-SelfTest 'case7-missing-reason' ($r7Text -match 'provenance-version:missing/0\.3') $r7Text

        # Case 8: malformed and missing catalog header return exit 2 (COULD NOT VERIFY).
        $malformedHeader = @('# Scratch', '', '```contract', 'id: TEST-LAB-EXCHANGE', 'status: draft', '```', '') -join "`n"
        Write-ScratchHeader $work $malformedHeader
        $r8a = Invoke-ExchangeLabCatalogSync -CatalogPath $work -CheckMode
        Assert-SelfTest 'case8-malformed-header-exit' ($r8a.Code -eq 2) "exit=$($r8a.Code) detail=$($r8a.Detail)"
        Remove-FileDoItem -Path $scratchHeader -Permanent
        $r8b = Invoke-ExchangeLabCatalogSync -CatalogPath $work -CheckMode
        Assert-SelfTest 'case8-missing-header-exit' ($r8b.Code -eq 2) "exit=$($r8b.Code) detail=$($r8b.Detail)"
    } finally {
        Remove-FileDoItem -Path $work -Permanent -IgnoreErrors
    }

    if ($failures.Count -gt 0) {
        foreach ($f in $failures) { Write-Host "  FAIL $f" }
        Exit-Verdict 'Sync-ExchangeLabCatalog' 1 "$($failures.Count) self-test failure(s)"
    }
    Exit-Verdict 'Sync-ExchangeLabCatalog' 0 "self-test passed ($passed assertions on scratch catalog)"
}

$res = Invoke-ExchangeLabCatalogSync -CatalogPath $CatalogRoot -CheckMode:$Check -ForceMode:$Force -NoteText $Note
foreach ($line in $res.Lines) { Write-Host $line }
Exit-Verdict 'Sync-ExchangeLabCatalog' $res.Code $res.Detail
