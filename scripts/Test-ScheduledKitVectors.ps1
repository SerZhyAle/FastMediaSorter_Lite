<#
.SYNOPSIS
    Runs live catalog vectors against the compiled Sza.ScheduledKit assembly (FMSWIN-1394).

.DESCRIPTION
    Loads Sza.ScheduledKit.dll (from -PackagePath, -AssemblyPath, or src/ScheduledKit/bin) via
    in-memory bytes so the source file or package extraction directory is never locked, verifies
    both declared contract versions against <CatalogRoot>/_meta/REGISTRY.md and each contract header
    block, and replays:
      - CLI-EVENT-STREAM 0.28:
          * cli-event-stream/vectors/sample-v1.jsonl (full stream, rule 4 partial line, rule 11/15
            Judge verdicts, BackupCommandLine.Verdict/TryParseVerdict round-trip);
          * cli-event-stream/vectors/backup-retention-v1.jsonl (full stream, rule 4 partial line,
            Judge/Classify verdicts, dated Verdict/TryParseVerdict round-trip);
          * cli-event-stream/vectors/job-run-v1.jsonl (additive runId/origin/secondsLeft ignored
            cleanly under rule 6, rule 4 partial line, Judge/Classify verdicts);
          * cli-event-stream/vectors/backup-retention-suffix-v1.jsonl (membership, order, select,
            next-name keep-days/non-set-auto, and partial-cleanup mapped from FileDO's
            .filedo-partial/.prior.filedo-partial suffix to BackupRemoteSet.PartialSuffix .fms-part).
            FileDO producer-only rows (non-set-auto-sealed-keep-zip, non-set-explicit-file, and
            stem-limit) are reported outside Sza.ScheduledKit scope.
      - SCHEDULED-OPERATIONS 0.5: reported as NO_VECTORS (no published catalog vectors exist; not
        added as a passed entry to -OutFile).

    Optionally writes a schemaVersion 1 JSON report (-OutFile) for
    tools/harness/libraries/pack-gate.ps1 (-VectorResults).

.NOTES
    Exit codes (CHECK-VERDICT):
      0 - PASS (all executed vectors matched and both catalog versions agreed);
      1 - FAIL (a vector case failed or a contract version drifted);
      2 - COULD NOT VERIFY (missing catalog/vectors, missing Sza.ScheduledKit assembly, or error).
#>
[CmdletBinding()]
param(
    [string]$Root = '',
    [string]$CatalogRoot = '',
    [string]$AssemblyPath = '',
    [string]$PackagePath = '',
    [string]$OutFile = ''
)

$ErrorActionPreference = 'Stop'
if (-not $Root) { $Root = Split-Path $PSScriptRoot -Parent }
. (Join-Path $PSScriptRoot 'lib\Verdict.ps1')
. (Join-Path $PSScriptRoot 'lib\FileDoCli.ps1')

trap {
    Write-Host "  $($_.Exception.Message) (at line $($_.InvocationInfo.ScriptLineNumber))"
    Exit-Verdict 'Test-ScheduledKitVectors' 2 'the vector runner could not complete'
}

$Root = [IO.Path]::GetFullPath($Root)
Write-Subject 'Test-ScheduledKitVectors' "Sza.ScheduledKit live catalog vectors; $(Get-TreeLabel $Root)"

$effectiveCatalog = if ($CatalogRoot) { $CatalogRoot } else { [string]$env:SZA_CONTRACTS_ROOT }
if (-not $effectiveCatalog) {
    Exit-Verdict 'Test-ScheduledKitVectors' 2 'pass -CatalogRoot or set SZA_CONTRACTS_ROOT to locate the contracts catalog'
}
$catFull = [IO.Path]::GetFullPath($effectiveCatalog)
$metaReg = Join-Path $catFull '_meta\REGISTRY.md'
if (-not (Test-FileDoPath -Path $metaReg -PathType Leaf)) {
    Exit-Verdict 'Test-ScheduledKitVectors' 2 "catalog registry not found: $metaReg"
}

$expectedContracts = [ordered]@{
    'SCHEDULED-OPERATIONS' = @{ version = '0.5';  folder = 'scheduled-operations'; publishesVectors = $false }
    'CLI-EVENT-STREAM'     = @{ version = '0.28'; folder = 'cli-event-stream';     publishesVectors = $true }
}

foreach ($cid in $expectedContracts.Keys) {
    $spec = $expectedContracts[$cid]
    $readmePath = Join-Path $catFull "$($spec.folder)\README.md"
    if (-not (Test-FileDoPath -Path $readmePath -PathType Leaf)) {
        Exit-Verdict 'Test-ScheduledKitVectors' 2 "catalog contract document not found: $readmePath"
    }
    $readmeText = Read-FileDoText -Path $readmePath -Encoding 'utf-8'
    $catVersion = ''
    foreach ($block in [regex]::Matches($readmeText, '(?ms)^```contract\r?\n(.*?)^```')) {
        $kv = @{}
        foreach ($row in ($block.Groups[1].Value -split "`r?`n")) {
            if ($row -match '^\s*([a-z]+)\s*:\s*(.+?)\s*$') { $kv[$Matches[1]] = $Matches[2] }
        }
        if ($kv.ContainsKey('id') -and $kv['id'] -ceq $cid) {
            $catVersion = if ($kv.ContainsKey('version')) { [string]$kv['version'] } else { '' }
            break
        }
    }
    if (-not $catVersion) {
        Exit-Verdict 'Test-ScheduledKitVectors' 2 "$cid header block missing in $readmePath"
    }
    if ($catVersion -cne $spec.version) {
        Exit-Verdict 'Test-ScheduledKitVectors' 1 "catalog $cid version is '$catVersion', runner expects '$($spec.version)'"
    }
}

$sampleVec = Join-Path $catFull 'cli-event-stream\vectors\sample-v1.jsonl'
$retentionVec = Join-Path $catFull 'cli-event-stream\vectors\backup-retention-v1.jsonl'
$jobRunVec = Join-Path $catFull 'cli-event-stream\vectors\job-run-v1.jsonl'
$suffixVec = Join-Path $catFull 'cli-event-stream\vectors\backup-retention-suffix-v1.jsonl'
foreach ($reqFile in @($sampleVec, $retentionVec, $jobRunVec, $suffixVec)) {
    if (-not (Test-FileDoPath -Path $reqFile -PathType Leaf)) {
        Exit-Verdict 'Test-ScheduledKitVectors' 2 "catalog vector file not found: $reqFile"
    }
}

# Load Sza.ScheduledKit.dll in memory so no package extraction or bin file stays locked.
$scratchDir = ''
$dllBytes = $null
$sourceLabel = ''
try {
    if ($PackagePath) {
        $pkgFull = [IO.Path]::GetFullPath($PackagePath)
        if (-not (Test-FileDoPath -Path $pkgFull -PathType Leaf)) {
            Exit-Verdict 'Test-ScheduledKitVectors' 2 "package file not found: $pkgFull"
        }
        $entries = @(Get-FileDoArchiveEntries -Path $pkgFull)
        $dllEntry = @($entries | Where-Object {
            -not $_.isDir -and (([string]$_.path).Replace('\', '/')) -match '^lib/net10\.0-windows[^/]*/Sza\.ScheduledKit\.dll$'
        } | Select-Object -First 1)
        if ($dllEntry.Count -eq 0) {
            Exit-Verdict 'Test-ScheduledKitVectors' 2 "no lib/net10.0-windows*/Sza.ScheduledKit.dll found in $pkgFull"
        }
        $scratchDir = Join-Path $Root ("temp\scheduledkit-vectors-" + [guid]::NewGuid().ToString('N').Substring(0, 8))
        [void](New-FileDoDirectory -Path $scratchDir)
        $extracted = Join-Path $scratchDir 'Sza.ScheduledKit.dll'
        Expand-FileDoArchiveEntry -ArchivePath $pkgFull -EntryPath ([string]$dllEntry[0].path) -Destination $extracted -Replace
        $dllBytes = [IO.File]::ReadAllBytes($extracted)
        $sourceLabel = "$pkgFull!$([string]$dllEntry[0].path)"
    } else {
        $dllPath = ''
        if ($AssemblyPath) {
            $dllPath = [IO.Path]::GetFullPath($AssemblyPath)
        } else {
            foreach ($cand in @(
                (Join-Path $Root 'src\ScheduledKit\bin\Release\net10.0-windows\Sza.ScheduledKit.dll'),
                (Join-Path $Root 'src\ScheduledKit\bin\Debug\net10.0-windows\Sza.ScheduledKit.dll')
            )) {
                if (Test-FileDoPath -Path $cand -PathType Leaf) {
                    $dllPath = $cand
                    break
                }
            }
        }
        if (-not $dllPath -or -not (Test-FileDoPath -Path $dllPath -PathType Leaf)) {
            Exit-Verdict 'Test-ScheduledKitVectors' 2 'built Sza.ScheduledKit.dll not found (pass -PackagePath or -AssemblyPath, or build src/ScheduledKit)'
        }
        $dllBytes = [IO.File]::ReadAllBytes($dllPath)
        $sourceLabel = $dllPath
    }
} finally {
    if ($scratchDir -and (Test-FileDoPath -Path $scratchDir)) {
        Remove-FileDoItem -Path $scratchDir -Permanent -IgnoreErrors
    }
}

$asm = [Reflection.Assembly]::Load($dllBytes)
$bfAnyStatic = [Reflection.BindingFlags]::Public -bor [Reflection.BindingFlags]::NonPublic -bor [Reflection.BindingFlags]::Static
$bfAnyInst = [Reflection.BindingFlags]::Public -bor [Reflection.BindingFlags]::NonPublic -bor [Reflection.BindingFlags]::Instance

function Get-KitType([string]$Name) {
    $t = $asm.GetType($Name, $false)
    if ($null -eq $t) { throw "type '$Name' not found in $sourceLabel" }
    return $t
}

function Get-KitMethod([type]$Type, [string]$Name, [Reflection.BindingFlags]$Flags, [int]$ParamCount = -1) {
    $hits = @($Type.GetMethods($Flags) | Where-Object {
        $_.Name -ceq $Name -and ($ParamCount -lt 0 -or $_.GetParameters().Length -eq $ParamCount)
    })
    if ($hits.Count -ne 1) {
        throw "expected 1 method '$($Type.FullName).$Name' (params=$ParamCount), found $($hits.Count)"
    }
    return $hits[0]
}

function Get-KitProp([object]$Obj, [string]$Name) {
    if ($null -eq $Obj) { throw "cannot read property '$Name' from null object" }
    $p = $Obj.GetType().GetProperty($Name, $bfAnyInst)
    if ($null -eq $p) { throw "property '$Name' not found on $($Obj.GetType().FullName)" }
    return $p.GetValue($Obj)
}

$fillEventsType = Get-KitType 'Sza.ScheduledKit.FillEvents'
$fillJudgementType = Get-KitType 'Sza.ScheduledKit.FillJudgement'
$backupCmdType = Get-KitType 'Sza.ScheduledKit.BackupCommandLine'
$backupEndingType = Get-KitType 'Sza.ScheduledKit.BackupEnding'
$backupRemoteType = Get-KitType 'Sza.ScheduledKit.BackupRemoteSet'
$retentionModeType = Get-KitType 'Sza.ScheduledKit.BackupRetentionMode'
$entryType = Get-KitType 'Sza.ScheduledKit.ResourceEntry'

$mParseEvents = Get-KitMethod $fillEventsType 'Parse' $bfAnyStatic 1
$mJudge = Get-KitMethod $fillEventsType 'Judge' $bfAnyInst 2
$mEventNumber = Get-KitMethod $fillEventsType 'Number' $bfAnyInst 1
$mTryParseDated5 = Get-KitMethod $backupCmdType 'TryParseDatedArchiveStamp' $bfAnyStatic 5
$mDatedName4 = Get-KitMethod $backupCmdType 'DatedArchiveName' $bfAnyStatic 4
$mClassify = Get-KitMethod $backupCmdType 'Classify' $bfAnyStatic 3
$mVerdict2 = Get-KitMethod $backupCmdType 'Verdict' $bfAnyStatic 2
$mVerdict4 = Get-KitMethod $backupCmdType 'Verdict' $bfAnyStatic 4
$mTryParseVerdict10 = Get-KitMethod $backupCmdType 'TryParseVerdict' $bfAnyStatic 10
$mNextFree = Get-KitMethod $backupRemoteType 'NextFreeDatedName' $bfAnyStatic 4
$mSelectDated = Get-KitMethod $backupRemoteType 'SelectDated' $bfAnyStatic 7
$mStalePartials = Get-KitMethod $backupRemoteType 'StaleDatedPartials' $bfAnyStatic 4

$judgePassed = [Enum]::Parse($fillJudgementType, 'Passed')
$judgeNotProven = [Enum]::Parse($fillJudgementType, 'NotProven')
$judgeStopped = [Enum]::Parse($fillJudgementType, 'Stopped')
$endDone = [Enum]::Parse($backupEndingType, 'Done')
$endNotProven = [Enum]::Parse($backupEndingType, 'NotProven')
$modeDated = [Enum]::Parse($retentionModeType, 'Dated')

$listGenType = [Collections.Generic.List[object]].GetGenericTypeDefinition().MakeGenericType($entryType)
$propName = $entryType.GetProperty('Name', $bfAnyInst)
$propFullPath = $entryType.GetProperty('FullPath', $bfAnyInst)
$propIsDir = $entryType.GetProperty('IsDirectory', $bfAnyInst)
$propIsLink = $entryType.GetProperty('IsLink', $bfAnyInst)

function New-EntryList([string[]]$Names) {
    $list = [Activator]::CreateInstance($listGenType)
    foreach ($n in @($Names)) {
        if ([string]::IsNullOrEmpty($n)) { continue }
        $e = [Activator]::CreateInstance($entryType)
        $propName.SetValue($e, $n)
        $propFullPath.SetValue($e, "/$n")
        $propIsDir.SetValue($e, $false)
        $propIsLink.SetValue($e, $false)
        [void]$list.Add($e)
    }
    return , $list
}

function Parse-Stamp([string]$Digits) {
    return [DateTime]::SpecifyKind(
        [DateTime]::ParseExact($Digits, 'yyMMddHHmm', [Globalization.CultureInfo]::InvariantCulture, [Globalization.DateTimeStyles]::None),
        [DateTimeKind]::Unspecified
    )
}

function Read-NormalizedLf([string]$Path) {
    return (Read-FileDoText -Path $Path -Encoding 'utf-8').Replace("`r`n", "`n").Replace("`r", "`n")
}

function Drop-LastNewline([string]$Text) {
    return $Text.TrimEnd("`n")
}

$ran = 0
$failed = 0
$producerOnlyRows = 0
$failures = [Collections.Generic.List[string]]::new()

function Assert-Vec([bool]$Condition, [string]$Label) {
    $script:ran++
    if (-not $Condition) {
        $script:failed++
        $script:failures.Add($Label)
    }
}

# --- 1. sample-v1.jsonl ---
$sampleText = Read-NormalizedLf $sampleVec
$evSample = $mParseEvents.Invoke($null, [object[]]@($sampleText))
Assert-Vec ((-not [bool](Get-KitProp $evSample 'Refused')) -and [bool](Get-KitProp $evSample 'HasResult') -and [string](Get-KitProp $evSample 'Verdict') -ceq 'Done') 'sample-v1: parsed Done result'
Assert-Vec ([long](Get-KitProp $evSample 'DoneBytes') -eq 512L -and [long](Get-KitProp $evSample 'DoneItems') -eq 1L) 'sample-v1: progress totals'
Assert-Vec (
    $mEventNumber.Invoke($evSample, [object[]]@('files')) -eq 3L -and
    $mEventNumber.Invoke($evSample, [object[]]@('bytes')) -eq 1024L -and
    $mEventNumber.Invoke($evSample, [object[]]@('archiveBytes')) -eq 512L -and
    $mEventNumber.Invoke($evSample, [object[]]@('generation')) -eq 1L -and
    $mEventNumber.Invoke($evSample, [object[]]@('keepCount')) -eq 3L -and
    $mEventNumber.Invoke($evSample, [object[]]@('retiredGeneration')) -eq 0L
) 'sample-v1: result numbers'
Assert-Vec (
    $mJudge.Invoke($evSample, [object[]]@([int]0, $false)) -eq $judgePassed -and
    $mJudge.Invoke($evSample, [object[]]@([int]1, $false)) -eq $judgeNotProven -and
    $mJudge.Invoke($evSample, [object[]]@([int]0, $true)) -eq $judgeStopped
) 'sample-v1: Judge exit/stop matrix'
$evSamplePartial = $mParseEvents.Invoke($null, [object[]]@((Drop-LastNewline $sampleText)))
Assert-Vec ((-not [bool](Get-KitProp $evSamplePartial 'HasResult')) -and $mJudge.Invoke($evSamplePartial, [object[]]@([int]0, $false)) -eq $judgeNotProven) 'sample-v1: rule 4 partial final line ignored'
$sampleVerdictText = [string]$mVerdict2.Invoke($null, [object[]]@($evSample, [int]0))
$vpArgs = [object[]]@($sampleVerdictText, $false, $null, $null, $null, $null, $null, $null, $null, $null)
[void]$mTryParseVerdict10.Invoke($null, $vpArgs)
Assert-Vec ((-not [bool]$vpArgs[1]) -and $vpArgs[2] -eq 1L -and $null -eq $vpArgs[3]) 'sample-v1: generation Verdict round-trip'

# --- 2. backup-retention-v1.jsonl ---
$retText = Read-NormalizedLf $retentionVec
$evRet = $mParseEvents.Invoke($null, [object[]]@($retText))
Assert-Vec ((-not [bool](Get-KitProp $evRet 'Refused')) -and [bool](Get-KitProp $evRet 'HasResult') -and [string](Get-KitProp $evRet 'Verdict') -ceq 'Done') 'backup-retention-v1: parsed Done result'
Assert-Vec ([long](Get-KitProp $evRet 'DoneBytes') -eq 512L -and [long](Get-KitProp $evRet 'DoneItems') -eq 1L) 'backup-retention-v1: progress totals'
Assert-Vec (
    $mEventNumber.Invoke($evRet, [object[]]@('archiveBytes')) -eq 524288L -and
    $mEventNumber.Invoke($evRet, [object[]]@('bytes')) -eq 1048576L -and
    $mEventNumber.Invoke($evRet, [object[]]@('files')) -eq 42L -and
    $mEventNumber.Invoke($evRet, [object[]]@('keepDays')) -eq 7L -and
    $mEventNumber.Invoke($evRet, [object[]]@('keptCount')) -eq 10L -and
    $mEventNumber.Invoke($evRet, [object[]]@('monthlyKept')) -eq 3L -and
    $mEventNumber.Invoke($evRet, [object[]]@('retiredCount')) -eq 2L
) 'backup-retention-v1: result numbers'
Assert-Vec (
    $mJudge.Invoke($evRet, [object[]]@([int]0, $false)) -eq $judgePassed -and
    $mJudge.Invoke($evRet, [object[]]@([int]10, $false)) -eq $judgeNotProven -and
    $mClassify.Invoke($null, [object[]]@($evRet, [int]0, $false)) -eq $endDone -and
    $mClassify.Invoke($null, [object[]]@($evRet, [int]10, $false)) -eq $endNotProven
) 'backup-retention-v1: Judge/Classify matrix'
$evRetPartial = $mParseEvents.Invoke($null, [object[]]@((Drop-LastNewline $retText)))
Assert-Vec (-not [bool](Get-KitProp $evRetPartial 'HasResult')) 'backup-retention-v1: rule 4 partial final line ignored'
$retVerdictText = [string]$mVerdict4.Invoke($null, [object[]]@($evRet, [int]0, $modeDated, [int]0))
$rvArgs = [object[]]@($retVerdictText, $false, $null, $null, $null, $null, $null, $null, $null, $null)
[void]$mTryParseVerdict10.Invoke($null, $rvArgs)
Assert-Vec (
    [bool]$rvArgs[1] -and $rvArgs[4] -eq 2L -and $rvArgs[5] -eq 10L -and $rvArgs[6] -eq 7L -and $rvArgs[7] -eq 3L
) 'backup-retention-v1: dated Verdict round-trip'

# --- 3. job-run-v1.jsonl ---
$jobText = Read-NormalizedLf $jobRunVec
$evJob = $mParseEvents.Invoke($null, [object[]]@($jobText))
Assert-Vec ((-not [bool](Get-KitProp $evJob 'Refused')) -and [bool](Get-KitProp $evJob 'HasResult') -and [string](Get-KitProp $evJob 'Verdict') -ceq 'Done') 'job-run-v1: additive runId/origin/secondsLeft tolerated (rule 6)'
Assert-Vec ([long](Get-KitProp $evJob 'DoneBytes') -eq 512L -and [long](Get-KitProp $evJob 'DoneItems') -eq 1L -and (Get-KitProp $evJob 'Numbers').Count -eq 0) 'job-run-v1: progress totals and empty numbers'
Assert-Vec (
    $mJudge.Invoke($evJob, [object[]]@([int]0, $false)) -eq $judgePassed -and
    $mClassify.Invoke($null, [object[]]@($evJob, [int]0, $false)) -eq $endDone
) 'job-run-v1: Judge/Classify Done'
$evJobPartial = $mParseEvents.Invoke($null, [object[]]@((Drop-LastNewline $jobText)))
Assert-Vec (-not [bool](Get-KitProp $evJobPartial 'HasResult')) 'job-run-v1: rule 4 partial final line ignored'

# --- 4. backup-retention-suffix-v1.jsonl ---
$suffixLines = @(Read-FileDoLines -Path $suffixVec)
$rowNo = 0
foreach ($line in $suffixLines) {
    $rowNo++
    if ([string]::IsNullOrWhiteSpace($line)) { continue }
    $row = $line | ConvertFrom-Json
    $caseKind = [string]$row.case
    switch -CaseSensitive ($caseKind) {
        'membership' {
            $parseArgs = [object[]]@([string]$row.name, [string]$row.stem, [string]$row.ext, [DateTime]::MinValue, [int]0)
            $ok = [bool]$mTryParseDated5.Invoke($null, $parseArgs)
            $expMatch = [bool]$row.expected.match
            if (-not $expMatch) {
                Assert-Vec (-not $ok) "suffix[$rowNo] membership reject '$($row.name)'"
            } else {
                $actStamp = ([DateTime]$parseArgs[3]).ToString('yyMMddHHmm', [Globalization.CultureInfo]::InvariantCulture)
                $actSeq = [int]$parseArgs[4]
                $sealed = ([string]$row.ext) -ieq '.fd-sec'
                $rebuilt = [string]$mDatedName4.Invoke($null, [object[]]@([string]$row.stem, [DateTime]$parseArgs[3], $sealed, $actSeq))
                Assert-Vec (
                    $ok -and $actStamp -ceq [string]$row.expected.stamp -and
                    $actSeq -eq [int]$row.expected.seq -and $rebuilt -ieq [string]$row.name
                ) "suffix[$rowNo] membership match '$($row.name)'"
            }
        }
        'order' {
            $entries = New-EntryList ([string[]]@($row.names))
            $sel = $mSelectDated.Invoke($null, [object[]]@($entries, [string]$row.stem, [string]$row.ext, [int]0, $false, [DateTime]::new(2099, 1, 1), ''))
            $retireList = Get-KitProp $sel 'Retire'
            $actOrder = @($retireList | ForEach-Object { [string]$propName.GetValue($_) })
            $expOrder = @($row.expected.ordered | ForEach-Object { [string]$_ })
            Assert-Vec (($actOrder -join '|') -ceq ($expOrder -join '|')) "suffix[$rowNo] order"
        }
        'select' {
            $entries = New-EntryList ([string[]]@($row.names))
            $nowLocal = Parse-Stamp ([string]$row.now)
            $sel = $mSelectDated.Invoke($null, [object[]]@($entries, [string]$row.stem, [string]$row.ext, [int]$row.keepDays, [bool]$row.keepMonthly, $nowLocal, [string]$row.protect))
            $retireList = Get-KitProp $sel 'Retire'
            $actRetire = @($retireList | ForEach-Object { [string]$propName.GetValue($_) } | Sort-Object)
            $expRetire = @($row.expected.retire | ForEach-Object { [string]$_ } | Sort-Object)
            Assert-Vec (
                (($actRetire -join '|') -ceq ($expRetire -join '|')) -and
                [int](Get-KitProp $sel 'MonthlyKept') -eq [int]$row.expected.monthlyKept -and
                [int](Get-KitProp $sel 'KeptCount') -eq [int]$row.expected.keptCount -and
                $retireList.Count -eq [int]$row.expected.retiredCount
            ) "suffix[$rowNo] select"
        }
        'next-name' {
            $mode = [string]$row.mode
            if ($mode -ceq 'keep-days' -or $mode -ceq 'non-set-auto') {
                $sealed = ([string]$row.ext) -ieq '.fd-sec'
                $stamp = Parse-Stamp ([string]$row.stamp)
                if ($row.existing -is [string] -and [string]$row.existing -ceq 'all-1-to-999') {
                    $allNames = [Collections.Generic.List[string]]::new()
                    for ($seq = 1; $seq -le 999; $seq++) {
                        $allNames.Add([string]$mDatedName4.Invoke($null, [object[]]@([string]$row.stem, $stamp, $sealed, $seq)))
                    }
                    $entries = New-EntryList $allNames.ToArray()
                    $picked = [string]$mNextFree.Invoke($null, [object[]]@($entries, [string]$row.stem, $stamp, $sealed))
                    Assert-Vec ($picked -ceq '') "suffix[$rowNo] next-name exhaustion returns empty"
                } else {
                    $existingNames = @($row.existing | ForEach-Object { [string]$_ })
                    $entries = New-EntryList $existingNames
                    if ($row.PSObject.Properties.Name -contains 'raceTaken') {
                        $takenNames = @($row.raceTaken | ForEach-Object { [string]$_ })
                        $entriesAfterRace = New-EntryList ($existingNames + $takenNames)
                        $before = [string]$mNextFree.Invoke($null, [object[]]@($entries, [string]$row.stem, $stamp, $sealed))
                        $after = [string]$mNextFree.Invoke($null, [object[]]@($entriesAfterRace, [string]$row.stem, $stamp, $sealed))
                        Assert-Vec (($takenNames -contains $before) -and $after -ceq [string]$row.expected.target) "suffix[$rowNo] next-name race advances"
                    } else {
                        $picked = [string]$mNextFree.Invoke($null, [object[]]@($entries, [string]$row.stem, $stamp, $sealed))
                        Assert-Vec ($picked -ceq [string]$row.expected.target) "suffix[$rowNo] next-name '$($row.expected.target)'"
                    }
                }
            } else {
                # non-set-auto-sealed-keep-zip and non-set-explicit-file belong to the FileDO producer only.
                $producerOnlyRows++
            }
        }
        'stem-limit' {
            # Producer-side 255-UTF-16-unit stem limit belongs to FileDO only.
            $producerOnlyRows++
        }
        'partial-cleanup' {
            # Map FileDO's local partial suffixes (.prior.filedo-partial / .filedo-partial) to BackupRemoteSet.PartialSuffix (.fms-part).
            $origName = [string]$row.name
            $mappedName = $origName -replace '\.(?:prior\.)?filedo-partial$', '.fms-part'
            $runStamp = Parse-Stamp ([string]$row.runStamp)
            $entries = New-EntryList @($mappedName)
            $ext = [string]$row.ext
            $stale = @($mStalePartials.Invoke($null, [object[]]@($entries, [string]$row.stem, $ext, $runStamp)))
            $cleared = ($stale.Count -gt 0)
            if (-not $cleared -and $ext -ieq '.fd-sec' -and $mappedName -match '\.zip\.fms-part$') {
                # Sealed runs also check intermediate .zip partials in addition to .fd-sec partials.
                $staleZip = @($mStalePartials.Invoke($null, [object[]]@($entries, [string]$row.stem, '.zip', $runStamp)))
                $cleared = ($staleZip.Count -gt 0)
            }
            Assert-Vec ($cleared -eq [bool]$row.expected.clear) "suffix[$rowNo] partial-cleanup '$origName'"
        }
        default {
            Assert-Vec $false "suffix[$rowNo] unexpected case kind '$caseKind'"
        }
    }
}

if ($OutFile) {
    $outFull = [IO.Path]::GetFullPath($OutFile)
    $outParent = Split-Path -Parent $outFull
    if (-not (Test-FileDoPath -Path $outParent -PathType Container)) {
        [void](New-FileDoDirectory -Path $outParent)
    }
    $payload = [ordered]@{
        schemaVersion = 1
        results       = @(
            [ordered]@{
                id      = 'CLI-EVENT-STREAM'
                version = '0.28'
                ran     = $ran
                failed  = $failed
                skipped = 0
            }
        )
    }
    $json = (($payload | ConvertTo-Json -Depth 4) -replace "`r`n", "`n" -replace "`r", "`n") + "`n"
    [void](Write-FileDoText -Path $outFull -Text $json -Encoding 'utf-8' -Replace)
}

Write-Host "  assembly:   $sourceLabel"
Write-Host "  catalog:    $catFull (CLI-EVENT-STREAM 0.28 ran=$ran failed=$failed; producer-only rows outside ScheduledKit scope: $producerOnlyRows)"
Write-Host "  NO_VECTORS: SCHEDULED-OPERATIONS 0.5 (no published catalog vectors)"

if ($failed -gt 0) {
    foreach ($f in ($failures | Select-Object -First 20)) { Write-Host "  FAIL $f" }
    Exit-Verdict 'Test-ScheduledKitVectors' 1 "$failed of $ran CLI-EVENT-STREAM 0.28 vector check(s) failed"
}
if ($ran -lt 1) {
    Exit-Verdict 'Test-ScheduledKitVectors' 2 'zero CLI-EVENT-STREAM vectors executed'
}
Exit-Verdict 'Test-ScheduledKitVectors' 0 "CLI-EVENT-STREAM 0.28 ($ran) passed; NO_VECTORS: SCHEDULED-OPERATIONS 0.5 ($producerOnlyRows producer-only rows outside ScheduledKit scope)"
