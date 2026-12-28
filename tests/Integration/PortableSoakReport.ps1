<#
.SYNOPSIS
    Offline focused fixture tests for the portable viewer soak report generator (FMSWIN-1027).

.DESCRIPTION
    Tests PS 5.1/7 compatibility, complete run metrics & units, sample gaps and explicit
    null/unavailable metrics, interrupted & unfinalized runs with malformed JSONL tails,
    insufficient-data (< 2 samples) and refused runs, crashes (with hex exit code),
    timeouts & unresponsiveness, cross-machine privacy scrubbing, baseline comparison with
    config diffs, and invalid-input CLI exit 2.

    Runs completely offline without launching any viewer window.
    Last line: PortableSoakReport: PASS|FAIL|COULD NOT VERIFY (...) (contract CHECK-VERDICT).
#>
[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$repoRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$check = 'PortableSoakReport'
. (Join-Path $repoRoot 'scripts\lib\Verdict.ps1')
. (Join-Path $repoRoot 'scripts\lib\FileDoCli.ps1')

trap {
    Write-Host "  $($_.Exception.Message)"
    Exit-Verdict $check 2 'the test harness itself failed'
}

$soakDir = Join-Path $repoRoot 'scripts\soak'
$corePath = Join-Path $soakDir 'lib\SoakCore.ps1'
$reportLibPath = Join-Path $soakDir 'lib\SoakReport.ps1'
$reportCliPath = Join-Path $soakDir 'New-SoakReport.ps1'

Write-Subject $check "scripts/soak/* offline report generator, gap/partial/scrubbing/comparison fixtures; $(Get-TreeLabel $repoRoot)"

foreach ($req in @($corePath, $reportLibPath, $reportCliPath)) {
    if (-not (Test-FileDoPath -Path $req -PathType Leaf)) {
        Exit-Verdict $check 2 "missing file: $req"
    }
}

. $corePath
. $reportLibPath

$tempRoot = Join-Path ([IO.Path]::GetTempPath()) ('fms-soak-report-tests-' + [guid]::NewGuid().ToString('N').Substring(0, 8))
[void](New-FileDoDirectory -Path $tempRoot)

$failures = New-Object System.Collections.Generic.List[string]
$passed = 0

function Assert-True {
    param([bool]$Condition, [string]$Message)
    if (-not $Condition) { throw "ASSERT FAILED: $Message" }
}

function Invoke-Case {
    param([string]$Name, [scriptblock]$Body)
    try {
        & $Body
        $script:passed++
        Write-Host "  PASS  $Name"
    } catch {
        $script:failures.Add("${Name}: $($_.Exception.Message)")
        Write-Host "  FAIL  $Name :: $($_.Exception.Message)" -ForegroundColor Red
    }
}

function Write-TestJsonl {
    param([string]$Path, [object[]]$Records, [string]$RawTrailingLine = '')
    $lines = New-Object System.Collections.Generic.List[string]
    foreach ($rec in $Records) {
        [void]$lines.Add(($rec | ConvertTo-Json -Compress -Depth 6))
    }
    if ($RawTrailingLine) { [void]$lines.Add($RawTrailingLine) }
    $content = if ($lines.Count -gt 0) { ($lines -join "`n") + "`n" } else { '' }
    [void](Write-FileDoText -Path $Path -Text $content -Replace)
}

function New-FixtureRunDir {
    param(
        [string]$Name,
        [string]$RunId = 'soak-20261221T100000Z-a1b2c3d4',
        [string]$ViewerVersion = '26.12.20.0434',
        [int]$CorpusFileCount = 12,
        [double]$PlannedDuration = 60,
        [double]$SampleInterval = 5,
        [switch]$SkipMeta,
        [switch]$SkipCorpus
    )
    $dir = Join-Path $tempRoot $Name
    [void](New-FileDoDirectory -Path $dir)

    if (-not $SkipMeta) {
        $meta = [ordered]@{
            schema      = 'fms-soak-run/v1'
            runId       = $RunId
            createdUtc  = '2026-12-21T10:00:00.0000000Z'
            runnerStamp = '26.12.21'
            viewer      = [ordered]@{
                exeName         = 'FastMediaSorter_LITE.exe'
                exePathRedacted = '<USER>\app\FastMediaSorter_LITE.exe'
                exeSha256       = '0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef'
                version         = $ViewerVersion
                cliVersion      = '1.14'
                productVersion  = $ViewerVersion
                fileVersion     = $ViewerVersion
                architecture    = 'x64'
            }
            config      = [ordered]@{
                durationSeconds           = $PlannedDuration
                sampleIntervalSeconds     = $SampleInterval
                activePeriodSeconds       = 30
                idlePeriodSeconds         = 15
                operationPauseMs          = 500
                commandTimeoutSeconds     = 30
                openTimeoutSeconds        = 60
                quitTimeoutSeconds        = 10
                unresponsiveAfterFailures = 3
                stopWhenUnresponsiveAfter = 10
                noBack                    = $false
                includeVideo              = $false
                viewerLoadSampleSeconds   = 0
                corpusFileCount           = $CorpusFileCount
                seed                      = 1026
                largeWidth                = 1920
                largeHeight               = 1080
                maxOperations             = 0
                maxSamples                = 0
            }
            system      = [ordered]@{
                osVersion                = 'Microsoft Windows NT 10.0.26100.0'
                osCaption                = 'Windows 11 Pro (24H2)'
                osBuild                  = '26100.1'
                is64BitOs                = $true
                is64BitProcess           = $true
                processorCount           = 8
                totalPhysicalMemoryBytes = 17179869184L
                powerShellVersion        = '7.4.6'
                powerShellEdition        = 'Core'
                hostTag                  = 'host-0123456789ab'
                isInteractive            = $true
                culture                  = 'en-US'
            }
            trackedProcess = [ordered]@{
                pid          = 4242
                startTimeUtc = '2026-12-21T10:00:00.5000000Z'
                processName  = 'FastMediaSorter_LITE'
                sessionId    = 1
                launchMode   = 'direct'
            }
        }
        Write-SoakJsonAtomic -Path (Join-Path $dir 'run-meta.json') -Object $meta
    }

    if (-not $SkipCorpus) {
        $corpus = [ordered]@{
            schema     = 'fms-soak-corpus/v1'
            seed       = 1026
            createdUtc = '2026-12-21T10:00:00.1000000Z'
            fileCount  = $CorpusFileCount + 2
            totalBytes = 2048000L
            folders    = @('set-a', 'set-b', 'large')
            video      = [ordered]@{ requested = $false; status = 'skipped'; reason = 'not requested'; relativePath = $null }
            files      = @()
        }
        Write-SoakJsonAtomic -Path (Join-Path $dir 'corpus-manifest.json') -Object $corpus
    }

    return $dir
}

function New-SampleRec {
    param(
        [int]$Seq,
        [double]$Elapsed,
        [string]$Phase,
        [bool]$Alive = $true,
        $ExitCode = $null,
        $PrivBytes = 104857600L,
        $WsBytes = 157286400L,
        $Handles = 400,
        $Threads = 14,
        $Gdi = 80,
        $UserObj = 40,
        $CpuPct = 5.0,
        $CpuTot = 1.0,
        $StatusOk = $null,
        $StatusMs = $null,
        [string[]]$Unavailable = @()
    )
    $ts = ([DateTime]::new(2026, 12, 21, 10, 0, 0, [DateTimeKind]::Utc)).AddSeconds($Elapsed).ToString('o')
    return [ordered]@{
        seq                  = $Seq
        timestampUtc         = $ts
        elapsedSeconds       = $Elapsed
        phase                = $Phase
        pid                  = 4242
        processAlive         = $Alive
        exitCode             = $ExitCode
        responding           = $(if ($Alive) { $true } else { $null })
        windowHandlePresent  = $(if ($Alive) { $true } else { $null })
        cpuTotalSeconds      = $CpuTot
        cpuDeltaSeconds      = $(if ($Seq -gt 1 -and $null -ne $CpuTot) { 0.5 } else { $null })
        cpuPercentMachine    = $CpuPct
        wallDeltaSeconds     = $(if ($Seq -gt 1) { 5.0 } else { $null })
        privateBytes         = $PrivBytes
        workingSetBytes      = $WsBytes
        peakWorkingSetBytes  = $WsBytes
        pagedMemoryBytes     = $PrivBytes
        handleCount          = $Handles
        threadCount          = $Threads
        gdiObjects           = $Gdi
        userObjects          = $UserObj
        statusProbeOk        = $StatusOk
        statusProbeLatencyMs = $StatusMs
        unavailable          = $Unavailable
    }
}

try {
    # 1. PowerShell syntax + PS 5.1 portability checks
    Invoke-Case 'syntax_and_ps51_compat_tokens' {
        foreach ($p in @($reportLibPath, $reportCliPath)) {
            $tokens = $null
            $errs = $null
            [void][System.Management.Automation.Language.Parser]::ParseFile($p, [ref]$tokens, [ref]$errs)
            Assert-True ($errs.Count -eq 0) "Parse errors in $p`: $($errs | Out-String)"
            $raw = Read-FileDoText -Path $p -MaxBytes '8MB'
            Assert-True ($raw -notmatch '\.ArgumentList\b') "Avoid ProcessStartInfo.ArgumentList for PS 5.1 in $p"
            Assert-True ($raw -notmatch 'Path\]::GetFullPath\([^,)]+,') "Avoid 2-arg Path.GetFullPath for PS 5.1 in $p"
            Assert-True ($raw -notmatch 'ConvertFrom-Json\s+-AsHashtable') "Avoid -AsHashtable for PS 5.1 in $p"
            Assert-True ($raw -notmatch 'scripts\\lib\\(Verdict|FileDoCli)\.ps1') "Soak script must stay repo-independent: $p"
        }
        $ps51 = Get-Command powershell.exe -ErrorAction SilentlyContinue
        if ($ps51) {
            $parseCmd = "& { `$e=@(); foreach (`$f in @('$($reportLibPath.Replace("'","''"))','$($reportCliPath.Replace("'","''"))')) { `$t=`$null; `$pe=`$null; [void][System.Management.Automation.Language.Parser]::ParseFile(`$f,[ref]`$t,[ref]`$pe); if (`$pe.Count) { `$e += `$f } }; if (`$e.Count) { exit 1 } }"
            & $ps51.Source -NoProfile -Command $parseCmd
            Assert-True ($LASTEXITCODE -eq 0) 'Windows PowerShell 5.1 parser rejected a soak report script'
        }
    }

    # 2. Complete run metrics, units, steady-state slopes, and honest no-threshold policy
    Invoke-Case 'complete_run_report_and_metrics' {
        $dir = New-FixtureRunDir -Name 'complete' -PlannedDuration 60 -SampleInterval 5
        $mib = 1048576L
        # Starting sample jumps 50 -> 100 MiB, then steady-state grows linearly by +10 MiB over 3600s equivalent?
        # Here elapsed 10 -> 40 -> 60 (span 50s): +5 MiB over 50s = +360 MiB/h steady-state slope!
        $samples = @(
            (New-SampleRec -Seq 1 -Elapsed 1.0  -Phase 'starting' -PrivBytes (50 * $mib)  -WsBytes (80 * $mib)  -Handles 200 -Gdi 50 -UserObj 25 -CpuPct $null -CpuTot 0.5 -StatusOk $true -StatusMs 12.0 -Unavailable @('cpuPercentMachine','cpuDeltaSeconds','wallDeltaSeconds'))
            (New-SampleRec -Seq 2 -Elapsed 10.0 -Phase 'active'   -PrivBytes (100 * $mib) -WsBytes (140 * $mib) -Handles 400 -Gdi 80 -UserObj 40 -CpuPct 10.0  -CpuTot 2.0)
            (New-SampleRec -Seq 3 -Elapsed 35.0 -Phase 'idle'     -PrivBytes (102.5 * $mib) -WsBytes (142 * $mib) -Handles 405 -Gdi 82 -UserObj 40 -CpuPct 2.0 -CpuTot 2.5 -StatusOk $true -StatusMs 18.0)
            (New-SampleRec -Seq 4 -Elapsed 60.0 -Phase 'active'   -PrivBytes (105 * $mib) -WsBytes (145 * $mib) -Handles 410 -Gdi 84 -UserObj 41 -CpuPct 12.0  -CpuTot 4.0)
        )
        Write-TestJsonl -Path (Join-Path $dir 'samples.jsonl') -Records $samples

        $ops = @(
            [ordered]@{ seq = 1; timestampUtc = '2026-12-21T10:00:01Z'; elapsedSeconds = 1.0;  phase = 'starting'; operation = 'status';      target = $null; args = @('status','--json'); durationMs = 12.0; timedOut = $false; exitCode = 0; ok = $true; error = $null }
            [ordered]@{ seq = 2; timestampUtc = '2026-12-21T10:00:10Z'; elapsedSeconds = 10.0; phase = 'active';   operation = 'open_folder'; target = 'set-a'; args = @('open','set-a','--json'); durationMs = 120.0; timedOut = $false; exitCode = 0; ok = $true; error = $null }
            [ordered]@{ seq = 3; timestampUtc = '2026-12-21T10:00:20Z'; elapsedSeconds = 20.0; phase = 'active';   operation = 'file_next';   target = $null; args = @('file','next','--json'); durationMs = 20.0; timedOut = $false; exitCode = 0; ok = $true; error = $null }
            [ordered]@{ seq = 4; timestampUtc = '2026-12-21T10:00:30Z'; elapsedSeconds = 30.0; phase = 'active';   operation = 'file_next';   target = $null; args = @('file','next','--json'); durationMs = 40.0; timedOut = $false; exitCode = 0; ok = $true; error = $null }
            [ordered]@{ seq = 5; timestampUtc = '2026-12-21T10:00:60Z'; elapsedSeconds = 60.0; phase = 'stopping'; operation = 'quit';        target = $null; args = @('quit'); durationMs = 25.0; timedOut = $false; exitCode = 0; ok = $true; error = $null }
        )
        Write-TestJsonl -Path (Join-Path $dir 'operations.jsonl') -Records $ops

        $events = @(
            [ordered]@{ seq = 1; timestampUtc = '2026-12-21T10:00:00Z'; elapsedSeconds = 0.0;  type = 'run_created';     severity = 'info'; detail = 'Run initialized' }
            [ordered]@{ seq = 2; timestampUtc = '2026-12-21T10:00:01Z'; elapsedSeconds = 1.0;  type = 'viewer_ready';    severity = 'info'; detail = 'Viewer ready' }
            [ordered]@{ seq = 3; timestampUtc = '2026-12-21T10:01:00Z'; elapsedSeconds = 60.0; type = 'run_finished';    severity = 'info'; detail = 'Run finished' }
        )
        Write-TestJsonl -Path (Join-Path $dir 'events.jsonl') -Records $events

        $summary = [ordered]@{
            schema = 'fms-soak-run/v1'; runId = 'soak-20261221T100000Z-a1b2c3d4'; state = 'completed'; complete = $true; stopReason = 'duration_elapsed'
            startedUtc = '2026-12-21T10:00:00Z'; endedUtc = '2026-12-21T10:01:00Z'; plannedDurationSeconds = 60; elapsedSeconds = 60.0
            counts = [ordered]@{ samples = 4; samplesWithUnavailable = 1; operations = 5; operationsOk = 5; operationsFailed = 0; operationsTimedOut = 0; events = 3; unresponsiveEvents = 0; viewerExits = 0 }
            viewerVersion = '26.12.20.0434'; viewerExitCode = 0; interrupted = $false; cleanStop = $true; errors = @()
        }
        Write-SoakJsonAtomic -Path (Join-Path $dir 'run-summary.json') -Object $summary

        $selfRes = if (Test-FileDoCliOption -Name 'query processes' -Option '--pid') { Invoke-FileDoJson -Operation 'query processes' -Arguments @('query', 'processes', '--pid', [string]$PID) -AllowExitCodes @(0) } else { $null }
        $pwsh = if ($selfRes -and $selfRes.Ok -and $selfRes.Json.data -and $selfRes.Json.data.PSObject.Properties['processes'] -and @($selfRes.Json.data.processes).Count -gt 0 -and @($selfRes.Json.data.processes)[0].path) { [string](@($selfRes.Json.data.processes)[0].path) } else { (Get-Process -Id $PID).Path }
        $out = @(& $pwsh -NoProfile -File $reportCliPath -RunDir $dir 2>&1 | ForEach-Object { "$_" })
        Assert-True ($LASTEXITCODE -eq 0) "Expected exit 0, got $LASTEXITCODE ($($out -join ' | '))"
        Assert-True (($out -join "`n") -match 'New-SoakReport: PASS') 'Missing PASS verdict line'

        $jsonPath = Join-Path $dir 'soak-report.json'
        $mdPath = Join-Path $dir 'soak-report.md'
        Assert-True (Test-FileDoPath -Path $jsonPath -PathType Leaf) 'soak-report.json missing'
        Assert-True (Test-FileDoPath -Path $mdPath -PathType Leaf) 'soak-report.md missing'

        $rep = Read-FileDoText -Path $jsonPath -MaxBytes '8MB' | ConvertFrom-Json
        $md = Read-FileDoText -Path $mdPath -MaxBytes '8MB'
        Assert-True ($rep.schema -eq 'fms-soak-report/v1') 'Unexpected report schema'
        Assert-True ($rep.assessment.status -eq 'completed_no_observed_failures') "Unexpected status: $($rep.assessment.status)"
        Assert-True ($rep.assessment.complete -eq $true -and $rep.assessment.thresholdsEvaluated -eq $false) 'Thresholds must not be claimed'
        Assert-True ($rep.operations.total -eq 5 -and $rep.operations.ok -eq 5 -and $rep.operations.overallLatency.maxMs -eq 120) 'Unexpected op counts/latency'
        Assert-True ($rep.resources.privateBytes.maxDisplay -eq 105 -and $rep.resources.privateBytes.displayUnit -eq 'MiB') 'Unexpected privateBytes peak'
        Assert-True ([Math]::Abs([double]$rep.resources.privateBytes.steadyState.slopeDisplayPerHour - 360.0) -lt 0.5) "Unexpected steady-state slope: $($rep.resources.privateBytes.steadyState.slopeDisplayPerHour)"
        Assert-True ($md -match 'MiB/h' -and $md -match 'Thresholds evaluated \| False' -and $md -match 'short smoke run') 'Markdown missing units or honesty notes'
    }

    # 3. Sample gaps and explicit null/unavailable metrics
    Invoke-Case 'sample_gaps_and_missing_samples' {
        $dir = New-FixtureRunDir -Name 'gaps' -PlannedDuration 40 -SampleInterval 5
        $mib = 1048576L
        $samples = @(
            (New-SampleRec -Seq 1 -Elapsed 0.0  -Phase 'active' -PrivBytes (80 * $mib) -Gdi $null -UserObj $null -Unavailable @('gdiObjects','userObjects','cpuDeltaSeconds','cpuPercentMachine','wallDeltaSeconds'))
            (New-SampleRec -Seq 2 -Elapsed 5.0  -Phase 'active' -PrivBytes $null       -Gdi $null -UserObj $null -Unavailable @('privateBytes','gdiObjects','userObjects'))
            (New-SampleRec -Seq 3 -Elapsed 30.0 -Phase 'active' -PrivBytes (85 * $mib) -Gdi $null -UserObj $null -Unavailable @('gdiObjects','userObjects'))
            (New-SampleRec -Seq 4 -Elapsed 35.0 -Phase 'active' -PrivBytes (86 * $mib) -Gdi $null -UserObj $null -Unavailable @('gdiObjects','userObjects'))
        )
        Write-TestJsonl -Path (Join-Path $dir 'samples.jsonl') -Records $samples
        Write-TestJsonl -Path (Join-Path $dir 'operations.jsonl') -Records @([ordered]@{ seq = 1; elapsedSeconds = 1.0; phase = 'active'; operation = 'open_folder'; durationMs = 20.0; ok = $true; timedOut = $false })
        Write-TestJsonl -Path (Join-Path $dir 'events.jsonl') -Records @([ordered]@{ seq = 1; elapsedSeconds = 0.0; type = 'run_created'; severity = 'info'; detail = 'ok' })
        Write-SoakJsonAtomic -Path (Join-Path $dir 'run-summary.json') -Object ([ordered]@{
            schema = 'fms-soak-run/v1'; runId = 'soak-20261221T100000Z-a1b2c3d4'; state = 'completed'; complete = $true; stopReason = 'duration_elapsed'
            startedUtc = '2026-12-21T10:00:00Z'; endedUtc = '2026-12-21T10:00:40Z'; plannedDurationSeconds = 40; elapsedSeconds = 35.0
            counts = [ordered]@{ samples = 4; samplesWithUnavailable = 4; operations = 1; operationsOk = 1; operationsFailed = 0; operationsTimedOut = 0; events = 1; unresponsiveEvents = 0; viewerExits = 0 }
            viewerVersion = '26.12.20.0434'; viewerExitCode = 0; interrupted = $false; cleanStop = $true; errors = @()
        })

        $raw = Read-SoakRunDirectory -RunDir $dir
        $rep = Build-SoakReportModel -RawRun $raw
        Assert-True ($rep.coverage.sampling.gapCount -eq 1) "Expected 1 gap, got $($rep.coverage.sampling.gapCount)"
        Assert-True ($rep.coverage.sampling.observedIntervals.maxGapSeconds -eq 25) 'Expected 25s max gap'
        Assert-True ($rep.coverage.sampling.gaps[0].fromSeq -eq 2 -and $rep.coverage.sampling.gaps[0].toSeq -eq 3) 'Unexpected gap seq pair'
        Assert-True ($rep.resources.privateBytes.missingCount -eq 1 -and $rep.resources.privateBytes.validCount -eq 3) 'privateBytes missing count wrong'
        Assert-True ($null -eq $rep.resources.gdiObjects.max -and $rep.resources.gdiObjects.missingCount -eq 4 -and $rep.resources.gdiObjects.insufficientData -eq $true) 'gdiObjects must stay null/unavailable'
    }

    # 4. Interrupted partial runs, unfinalized state="running", and truncated trailing JSONL lines
    Invoke-Case 'interrupted_partial_and_corrupt_tail' {
        $dir1 = New-FixtureRunDir -Name 'interrupted' -PlannedDuration 3600 -SampleInterval 5
        $mib = 1048576L
        Write-TestJsonl -Path (Join-Path $dir1 'samples.jsonl') -Records @(
            (New-SampleRec -Seq 1 -Elapsed 2.0 -Phase 'active' -PrivBytes (90 * $mib))
            (New-SampleRec -Seq 2 -Elapsed 7.0 -Phase 'active' -PrivBytes (92 * $mib))
        ) -RawTrailingLine '{"seq":3,"elapsedSeconds":12.0,"truncated":'
        Write-TestJsonl -Path (Join-Path $dir1 'operations.jsonl') -Records @(
            [ordered]@{ seq = 1; elapsedSeconds = 3.0; phase = 'active'; operation = 'open_folder'; durationMs = 55.0; ok = $true; timedOut = $false }
        ) -RawTrailingLine '{"seq":2,"operation":"file_next'
        Write-TestJsonl -Path (Join-Path $dir1 'events.jsonl') -Records @(
            [ordered]@{ seq = 1; timestampUtc = '2026-12-21T10:00:00Z'; elapsedSeconds = 0.0; type = 'run_created'; severity = 'info'; detail = 'init' }
            [ordered]@{ seq = 2; timestampUtc = '2026-12-21T10:00:08Z'; elapsedSeconds = 8.0; type = 'interrupted'; severity = 'warn'; detail = 'Stop requested' }
        )
        Write-SoakJsonAtomic -Path (Join-Path $dir1 'run-summary.json') -Object ([ordered]@{
            schema = 'fms-soak-run/v1'; runId = 'soak-20261221T100000Z-a1b2c3d4'; state = 'interrupted'; complete = $false; stopReason = 'stop_request'
            startedUtc = '2026-12-21T10:00:00Z'; endedUtc = '2026-12-21T10:00:08Z'; plannedDurationSeconds = 3600; elapsedSeconds = 8.0
            counts = [ordered]@{ samples = 2; samplesWithUnavailable = 0; operations = 1; operationsOk = 1; operationsFailed = 0; operationsTimedOut = 0; events = 2; unresponsiveEvents = 0; viewerExits = 0 }
            viewerVersion = '26.12.20.0434'; viewerExitCode = 0; interrupted = $true; cleanStop = $true; errors = @()
        })

        $rep1 = Build-SoakReportModel -RawRun (Read-SoakRunDirectory -RunDir $dir1)
        Assert-True ($rep1.assessment.status -eq 'incomplete' -and $rep1.assessment.complete -eq $false -and $rep1.assessment.fullPlannedRunCompleted -eq $false) 'Interrupted run must stay incomplete'
        Assert-True ($rep1.coverage.malformedLines.samples -eq 1 -and $rep1.coverage.malformedLines.operations -eq 1) 'Malformed trailing lines must be counted'
        Assert-True ($rep1.coverage.sampling.sampleCount -eq 2 -and $rep1.operations.total -eq 1) 'Valid records before corrupt tail must survive'

        # Unfinalized summary (state="running" after abrupt runner termination) & missing corpus manifest
        $dir2 = New-FixtureRunDir -Name 'aborted-running' -PlannedDuration 3600 -SampleInterval 5 -SkipCorpus
        Write-TestJsonl -Path (Join-Path $dir2 'samples.jsonl') -Records @(
            (New-SampleRec -Seq 1 -Elapsed 2.0  -Phase 'active' -PrivBytes (90 * $mib))
            (New-SampleRec -Seq 2 -Elapsed 14.0 -Phase 'active' -PrivBytes (91 * $mib))
        )
        Write-TestJsonl -Path (Join-Path $dir2 'operations.jsonl') -Records @(
            [ordered]@{ seq = 1; elapsedSeconds = 3.0; phase = 'active'; operation = 'open_folder'; durationMs = 40.0; ok = $true; timedOut = $false }
        )
        Write-TestJsonl -Path (Join-Path $dir2 'events.jsonl') -Records @(
            [ordered]@{ seq = 1; timestampUtc = '2026-12-21T10:00:00Z'; elapsedSeconds = 0.0; type = 'run_created'; severity = 'info'; detail = 'init' }
        )
        Write-SoakJsonAtomic -Path (Join-Path $dir2 'run-summary.json') -Object ([ordered]@{
            schema = 'fms-soak-run/v1'; runId = 'soak-20261221T100000Z-a1b2c3d4'; state = 'running'; complete = $false; stopReason = $null
            startedUtc = '2026-12-21T10:00:00Z'; endedUtc = $null; plannedDurationSeconds = 3600; elapsedSeconds = 0.0
            counts = [ordered]@{ samples = 0; samplesWithUnavailable = 0; operations = 0; operationsOk = 0; operationsFailed = 0; operationsTimedOut = 0; events = 0; unresponsiveEvents = 0; viewerExits = 0 }
            viewerVersion = '26.12.20.0434'; viewerExitCode = $null; interrupted = $false; cleanStop = $false; errors = @()
        })

        $rep2 = Build-SoakReportModel -RawRun (Read-SoakRunDirectory -RunDir $dir2)
        Assert-True ($rep2.assessment.reconstructedSummary -eq $true -and $rep2.assessment.effectiveState -eq 'incomplete_unfinalized') 'Unfinalized running state must reconstruct'
        Assert-True ($rep2.assessment.status -eq 'incomplete' -and $rep2.coverage.elapsedSeconds -eq 14.0) "Expected reconstructed elapsed=14, got $($rep2.coverage.elapsedSeconds)"
        Assert-True ($rep2.corpus.present -eq $false) 'Missing corpus manifest must be recorded'
    }

    # 5. Insufficient-data (< 2 samples) and refused runs
    Invoke-Case 'insufficient_data_and_refused_states' {
        $dirIns = New-FixtureRunDir -Name 'insufficient' -PlannedDuration 60 -SampleInterval 5
        Write-TestJsonl -Path (Join-Path $dirIns 'samples.jsonl') -Records @((New-SampleRec -Seq 1 -Elapsed 1.0 -Phase 'starting'))
        Write-TestJsonl -Path (Join-Path $dirIns 'operations.jsonl') -Records @()
        Write-TestJsonl -Path (Join-Path $dirIns 'events.jsonl') -Records @([ordered]@{ seq = 1; elapsedSeconds = 0.0; type = 'run_created'; severity = 'info'; detail = 'init' })
        Write-SoakJsonAtomic -Path (Join-Path $dirIns 'run-summary.json') -Object ([ordered]@{
            schema = 'fms-soak-run/v1'; runId = 'soak-20261221T100000Z-a1b2c3d4'; state = 'completed'; complete = $true; stopReason = 'max_samples_reached'
            startedUtc = '2026-12-21T10:00:00Z'; endedUtc = '2026-12-21T10:00:01Z'; plannedDurationSeconds = 60; elapsedSeconds = 1.0
            counts = [ordered]@{ samples = 1; samplesWithUnavailable = 0; operations = 0; operationsOk = 0; operationsFailed = 0; operationsTimedOut = 0; events = 1; unresponsiveEvents = 0; viewerExits = 0 }
            viewerVersion = '26.12.20.0434'; viewerExitCode = 0; interrupted = $false; cleanStop = $true; errors = @()
        })

        $repIns = Build-SoakReportModel -RawRun (Read-SoakRunDirectory -RunDir $dirIns)
        Assert-True ($repIns.assessment.status -eq 'insufficient_data' -and $repIns.assessment.dataSufficiency -eq 'insufficient') 'Expected insufficient_data'
        Assert-True ($repIns.resources.privateBytes.insufficientData -eq $true -and $null -eq $repIns.resources.privateBytes.slopeDisplayPerHour) 'Slope must be null for < 2 samples'

        $dirRef = New-FixtureRunDir -Name 'refused' -PlannedDuration 60 -SampleInterval 5 -SkipCorpus
        Write-TestJsonl -Path (Join-Path $dirRef 'events.jsonl') -Records @([ordered]@{ seq = 1; elapsedSeconds = 0.0; type = 'refused'; severity = 'error'; detail = 'Viewer already running' })
        Write-SoakJsonAtomic -Path (Join-Path $dirRef 'run-summary.json') -Object ([ordered]@{
            schema = 'fms-soak-run/v1'; runId = 'soak-20261221T100000Z-a1b2c3d4'; state = 'refused'; complete = $false; stopReason = 'viewer_already_running'
            startedUtc = '2026-12-21T10:00:00Z'; endedUtc = '2026-12-21T10:00:00Z'; plannedDurationSeconds = 60; elapsedSeconds = 0.0
            counts = [ordered]@{ samples = 0; samplesWithUnavailable = 0; operations = 0; operationsOk = 0; operationsFailed = 0; operationsTimedOut = 0; events = 1; unresponsiveEvents = 0; viewerExits = 0 }
            viewerVersion = $null; viewerExitCode = $null; interrupted = $false; cleanStop = $true; errors = @('Viewer already running')
        })
        $repRef = Build-SoakReportModel -RawRun (Read-SoakRunDirectory -RunDir $dirRef)
        Assert-True ($repRef.assessment.status -eq 'refused' -and $repRef.assessment.complete -eq $false) 'Expected refused status'
    }

    # 6. Crashes (hex exit code), timeouts, unresponsiveness, and -FailOnRunFailure
    Invoke-Case 'crashes_timeouts_and_unresponsive' {
        $dir = New-FixtureRunDir -Name 'crash' -PlannedDuration 120 -SampleInterval 5
        $samples = @(
            (New-SampleRec -Seq 1 -Elapsed 2.0  -Phase 'active')
            (New-SampleRec -Seq 2 -Elapsed 7.0  -Phase 'active')
            (New-SampleRec -Seq 3 -Elapsed 12.0 -Phase 'active' -Alive $false -ExitCode -1073741819 -PrivBytes $null -WsBytes $null -Handles $null -Threads $null -Gdi $null -UserObj $null -CpuPct $null -CpuTot $null)
        )
        Write-TestJsonl -Path (Join-Path $dir 'samples.jsonl') -Records $samples
        Write-TestJsonl -Path (Join-Path $dir 'operations.jsonl') -Records @(
            [ordered]@{ seq = 1; elapsedSeconds = 3.0;  phase = 'active'; operation = 'open_folder'; durationMs = 45.0;    ok = $true;  timedOut = $false; error = $null }
            [ordered]@{ seq = 2; elapsedSeconds = 11.0; phase = 'active'; operation = 'file_next';   durationMs = 30001.0; ok = $false; timedOut = $true;  error = 'timeout_after_30s' }
        )
        Write-TestJsonl -Path (Join-Path $dir 'events.jsonl') -Records @(
            [ordered]@{ seq = 1; timestampUtc = '2026-12-21T10:00:00Z'; elapsedSeconds = 0.0;  type = 'run_created';            severity = 'info';  detail = 'init' }
            [ordered]@{ seq = 2; timestampUtc = '2026-12-21T10:00:06Z'; elapsedSeconds = 6.0;  type = 'unresponsive_detected';  severity = 'warn';  detail = 'Unresponsive' }
            [ordered]@{ seq = 3; timestampUtc = '2026-12-21T10:00:08Z'; elapsedSeconds = 8.0;  type = 'unresponsive_recovered'; severity = 'info';  detail = 'Recovered' }
            [ordered]@{ seq = 4; timestampUtc = '2026-12-21T10:00:12Z'; elapsedSeconds = 12.0; type = 'viewer_exited';          severity = 'error'; detail = 'Viewer exited unexpectedly (exitCode=-1073741819)'; data = [ordered]@{ exitCode = -1073741819 } }
        )
        Write-SoakJsonAtomic -Path (Join-Path $dir 'run-summary.json') -Object ([ordered]@{
            schema = 'fms-soak-run/v1'; runId = 'soak-20261221T100000Z-a1b2c3d4'; state = 'viewer_exited'; complete = $false; stopReason = 'viewer_exited'
            startedUtc = '2026-12-21T10:00:00Z'; endedUtc = '2026-12-21T10:00:12Z'; plannedDurationSeconds = 120; elapsedSeconds = 12.0
            counts = [ordered]@{ samples = 3; samplesWithUnavailable = 1; operations = 2; operationsOk = 1; operationsFailed = 1; operationsTimedOut = 1; events = 4; unresponsiveEvents = 1; viewerExits = 1 }
            viewerVersion = '26.12.20.0434'; viewerExitCode = -1073741819; interrupted = $false; cleanStop = $true; errors = @('Viewer exited unexpectedly (exitCode=-1073741819).')
        })

        $rawCrash = Read-SoakRunDirectory -RunDir $dir
        $rep = Build-SoakReportModel -RawRun $rawCrash
        $writtenCrash = Write-SoakReportArtifacts -Report $rep -OutDir $dir
        Assert-True (Test-FileDoPath -Path $writtenCrash.JsonPath -PathType Leaf) 'Missing crash soak-report.json'
        Assert-True ($rep.assessment.status -eq 'fail') "Expected status=fail, got $($rep.assessment.status)"
        Assert-True ($rep.failures.viewerExitCodeHex -eq '0xC0000005') "Expected 0xC0000005, got $($rep.failures.viewerExitCodeHex)"
        Assert-True ($rep.operations.timedOut -eq 1 -and $rep.failures.unresponsiveEvents -eq 1 -and $rep.failures.unresponsiveRecoveredCount -eq 1) 'Failure counts mismatch'
        Assert-True ($rep.failures.errorGroups.Count -ge 2 -and $rep.failures.criticalTimeline.Count -ge 3) 'Missing grouped errors or timeline'

        $selfRes = if (Test-FileDoCliOption -Name 'query processes' -Option '--pid') { Invoke-FileDoJson -Operation 'query processes' -Arguments @('query', 'processes', '--pid', [string]$PID) -AllowExitCodes @(0) } else { $null }
        $pwsh = if ($selfRes -and $selfRes.Ok -and $selfRes.Json.data -and $selfRes.Json.data.PSObject.Properties['processes'] -and @($selfRes.Json.data.processes).Count -gt 0 -and @($selfRes.Json.data.processes)[0].path) { [string](@($selfRes.Json.data.processes)[0].path) } else { (Get-Process -Id $PID).Path }
        $outFail = @(& $pwsh -NoProfile -File $reportCliPath -RunDir $dir -FailOnRunFailure 2>&1 | ForEach-Object { "$_" })
        Assert-True ($LASTEXITCODE -eq 1) "Expected exit 1 with -FailOnRunFailure, got $LASTEXITCODE ($($outFail -join ' | '))"
        Assert-True (($outFail -join "`n") -match 'New-SoakReport: FAIL') 'Expected FAIL verdict with -FailOnRunFailure'
    }

    # 7. Cross-machine privacy scrubbing across both MD and JSON outputs
    Invoke-Case 'privacy_scrubbing_and_cross_machine_paths' {
        $dir = New-FixtureRunDir -Name 'privacy' -PlannedDuration 20 -SampleInterval 5
        Write-TestJsonl -Path (Join-Path $dir 'samples.jsonl') -Records @(
            (New-SampleRec -Seq 1 -Elapsed 2.0 -Phase 'active')
            (New-SampleRec -Seq 2 -Elapsed 7.0 -Phase 'active')
        )
        Write-TestJsonl -Path (Join-Path $dir 'operations.jsonl') -Records @(
            [ordered]@{ seq = 1; elapsedSeconds = 3.0; phase = 'active'; operation = 'open_folder'; durationMs = 20.0; ok = $false; timedOut = $false; error = 'Failed opening C:\Users\AliceRemote\Pictures\secret.jpg token=SecretVal123 Bearer TopSecretJwt password=MySecret99' }
        )
        Write-TestJsonl -Path (Join-Path $dir 'events.jsonl') -Records @(
            [ordered]@{ seq = 1; elapsedSeconds = 4.0; type = 'runner_error'; severity = 'error'; detail = "Host $($env:COMPUTERNAME) path $($env:USERPROFILE)\Private\pic.png" }
        )
        Write-SoakJsonAtomic -Path (Join-Path $dir 'run-summary.json') -Object ([ordered]@{
            schema = 'fms-soak-run/v1'; runId = 'soak-20261221T100000Z-a1b2c3d4'; state = 'failed'; complete = $false; stopReason = 'runner_error'
            startedUtc = '2026-12-21T10:00:00Z'; endedUtc = '2026-12-21T10:00:07Z'; plannedDurationSeconds = 20; elapsedSeconds = 7.0
            counts = [ordered]@{ samples = 2; samplesWithUnavailable = 0; operations = 1; operationsOk = 0; operationsFailed = 1; operationsTimedOut = 0; events = 1; unresponsiveEvents = 0; viewerExits = 0 }
            viewerVersion = '26.12.20.0434'; viewerExitCode = $null; interrupted = $false; cleanStop = $true; errors = @('C:\Users\AliceRemote\Desktop\doc.pdf')
        })

        $written = Write-SoakReportArtifacts -Report (Build-SoakReportModel -RawRun (Read-SoakRunDirectory -RunDir $dir)) -OutDir $dir
        $rawJson = Read-FileDoText -Path $written.JsonPath -MaxBytes '8MB'
        $rawMd = Read-FileDoText -Path $written.MdPath -MaxBytes '8MB'
        foreach ($txt in @($rawJson, $rawMd)) {
            Assert-True (-not $txt.Contains('AliceRemote')) 'Cross-machine username AliceRemote leaked'
            Assert-True (-not $txt.Contains('SecretVal123')) 'token leaked'
            Assert-True (-not $txt.Contains('TopSecretJwt')) 'Bearer token leaked'
            Assert-True (-not $txt.Contains('MySecret99')) 'password leaked'
            if ($env:USERPROFILE) { Assert-True (-not $txt.Contains($env:USERPROFILE)) 'USERPROFILE leaked' }
            if ($env:COMPUTERNAME -and $env:COMPUTERNAME.Length -ge 2) {
                Assert-True ($txt -notmatch "(?<![A-Za-z0-9_])$([regex]::Escape($env:COMPUTERNAME))(?![A-Za-z0-9_])") 'COMPUTERNAME leaked'
            }
        }
    }

    # 8. Baseline comparison and configuration diff detection
    Invoke-Case 'baseline_comparison_and_config_diff' {
        $mib = 1048576L
        $dirA = New-FixtureRunDir -Name 'cmp-a' -RunId 'soak-20261221T090000Z-aaaaaaaa' -ViewerVersion '26.12.19.0100' -CorpusFileCount 12 -PlannedDuration 60 -SampleInterval 5
        Write-TestJsonl -Path (Join-Path $dirA 'samples.jsonl') -Records @(
            (New-SampleRec -Seq 1 -Elapsed 2.0  -Phase 'active' -PrivBytes (100 * $mib) -Handles 400 -Gdi 80 -CpuPct 10.0)
            (New-SampleRec -Seq 2 -Elapsed 22.0 -Phase 'active' -PrivBytes (110 * $mib) -Handles 420 -Gdi 90 -CpuPct 12.0)
        )
        Write-TestJsonl -Path (Join-Path $dirA 'operations.jsonl') -Records @(
            [ordered]@{ seq = 1; elapsedSeconds = 5.0; phase = 'active'; operation = 'open_folder'; durationMs = 100.0; ok = $true; timedOut = $false }
        )
        Write-TestJsonl -Path (Join-Path $dirA 'events.jsonl') -Records @([ordered]@{ seq = 1; elapsedSeconds = 0.0; type = 'run_created'; severity = 'info'; detail = 'ok' })
        Write-SoakJsonAtomic -Path (Join-Path $dirA 'run-summary.json') -Object ([ordered]@{
            schema = 'fms-soak-run/v1'; runId = 'soak-20261221T090000Z-aaaaaaaa'; state = 'completed'; complete = $true; stopReason = 'duration_elapsed'
            startedUtc = '2026-12-21T09:00:00Z'; endedUtc = '2026-12-21T09:01:00Z'; plannedDurationSeconds = 60; elapsedSeconds = 60.0
            counts = [ordered]@{ samples = 2; samplesWithUnavailable = 0; operations = 1; operationsOk = 1; operationsFailed = 0; operationsTimedOut = 0; events = 1; unresponsiveEvents = 0; viewerExits = 0 }
            viewerVersion = '26.12.19.0100'; viewerExitCode = 0; interrupted = $false; cleanStop = $true; errors = @()
        })
        $wA = Write-SoakReportArtifacts -Report (Build-SoakReportModel -RawRun (Read-SoakRunDirectory -RunDir $dirA)) -OutDir $dirA

        $dirB = New-FixtureRunDir -Name 'cmp-b' -RunId 'soak-20261221T100000Z-bbbbbbbb' -ViewerVersion '26.12.20.0434' -CorpusFileCount 24 -PlannedDuration 60 -SampleInterval 5
        Write-TestJsonl -Path (Join-Path $dirB 'samples.jsonl') -Records @(
            (New-SampleRec -Seq 1 -Elapsed 2.0  -Phase 'active' -PrivBytes (90 * $mib) -Handles 350 -Gdi 70 -CpuPct 8.0)
            (New-SampleRec -Seq 2 -Elapsed 22.0 -Phase 'active' -PrivBytes (95 * $mib) -Handles 360 -Gdi 72 -CpuPct 9.0)
        )
        Write-TestJsonl -Path (Join-Path $dirB 'operations.jsonl') -Records @(
            [ordered]@{ seq = 1; elapsedSeconds = 5.0; phase = 'active'; operation = 'open_folder'; durationMs = 60.0; ok = $true; timedOut = $false }
        )
        Write-TestJsonl -Path (Join-Path $dirB 'events.jsonl') -Records @([ordered]@{ seq = 1; elapsedSeconds = 0.0; type = 'run_created'; severity = 'info'; detail = 'ok' })
        Write-SoakJsonAtomic -Path (Join-Path $dirB 'run-summary.json') -Object ([ordered]@{
            schema = 'fms-soak-run/v1'; runId = 'soak-20261221T100000Z-bbbbbbbb'; state = 'completed'; complete = $true; stopReason = 'duration_elapsed'
            startedUtc = '2026-12-21T10:00:00Z'; endedUtc = '2026-12-21T10:01:00Z'; plannedDurationSeconds = 60; elapsedSeconds = 60.0
            counts = [ordered]@{ samples = 2; samplesWithUnavailable = 0; operations = 1; operationsOk = 1; operationsFailed = 0; operationsTimedOut = 0; events = 1; unresponsiveEvents = 0; viewerExits = 0 }
            viewerVersion = '26.12.20.0434'; viewerExitCode = 0; interrupted = $false; cleanStop = $true; errors = @()
        })

        $wB = Write-SoakReportArtifacts -Report (Build-SoakReportModel -RawRun (Read-SoakRunDirectory -RunDir $dirB) -BaselineReportPath $wA.JsonPath) -OutDir $dirB
        $repB = Read-FileDoText -Path $wB.JsonPath -MaxBytes '8MB' | ConvertFrom-Json
        $mdB = Read-FileDoText -Path $wB.MdPath -MaxBytes '8MB'
        Assert-True ($repB.comparison.baselineRunId -eq 'soak-20261221T090000Z-aaaaaaaa') 'Baseline runId mismatch'
        Assert-True ($repB.comparison.deltas.privateMaxMiB -eq -15) "Expected privateMaxMiB delta -15, got $($repB.comparison.deltas.privateMaxMiB)"
        Assert-True ($repB.comparison.deltas.opP95Ms -eq -40) "Expected opP95Ms delta -40, got $($repB.comparison.deltas.opP95Ms)"
        Assert-True (@($repB.comparison.configDifferences | Where-Object { $_ -match 'corpusFileCount' }).Count -eq 1) 'Expected corpusFileCount config diff'
        Assert-True ($mdB -match 'Comparison vs Baseline Report' -and $mdB -match 'corpusFileCount') 'Markdown missing comparison table'
    }

    # 9. Invalid or empty RunDir exits 2 with COULD NOT VERIFY
    Invoke-Case 'cli_invalid_rundir_exits_2' {
        $selfRes = if (Test-FileDoCliOption -Name 'query processes' -Option '--pid') { Invoke-FileDoJson -Operation 'query processes' -Arguments @('query', 'processes', '--pid', [string]$PID) -AllowExitCodes @(0) } else { $null }
        $pwsh = if ($selfRes -and $selfRes.Ok -and $selfRes.Json.data -and $selfRes.Json.data.PSObject.Properties['processes'] -and @($selfRes.Json.data.processes).Count -gt 0 -and @($selfRes.Json.data.processes)[0].path) { [string](@($selfRes.Json.data.processes)[0].path) } else { (Get-Process -Id $PID).Path }
        $missingDir = Join-Path $tempRoot 'does-not-exist-dir'
        $out1 = @(& $pwsh -NoProfile -File $reportCliPath -RunDir $missingDir 2>&1 | ForEach-Object { "$_" })
        Assert-True ($LASTEXITCODE -eq 2) "Expected exit 2 for missing RunDir, got $LASTEXITCODE"
        Assert-True (($out1 -join "`n") -match 'New-SoakReport: COULD NOT VERIFY') 'Missing COULD NOT VERIFY verdict'

        $emptyDir = Join-Path $tempRoot 'empty-dir'
        [void](New-FileDoDirectory -Path $emptyDir)
        $threwEmpty = $false
        try { $null = Read-SoakRunDirectory -RunDir $emptyDir } catch { $threwEmpty = $true }
        Assert-True $threwEmpty 'Empty directory without soak artifacts must be rejected'
    }
} finally {
    if (Test-FileDoPath -Path $tempRoot) {
        try { Remove-FileDoItem -Path $tempRoot -Permanent -IgnoreErrors } catch { }
    }
}

if ($failures.Count -gt 0) {
    Exit-Verdict $check 1 "$($failures.Count) failed, $passed passed"
}
Exit-Verdict $check 0 "$passed passed, 0 failed"
