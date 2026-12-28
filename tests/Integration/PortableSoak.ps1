<#
.SYNOPSIS
    Offline focused tests for the portable viewer soak-test runner (FMSWIN-1026).

.DESCRIPTION
    Tests lifecycle, exact PID/StartTime tracking, CPU deltas, explicit null/unavailable
    sampling, PID mismatch safety, unexpected exits, unresponsiveness/recovery transitions,
    durable incremental JSONL flushing, interruption (stop.request and pipeline exception),
    forced stop fallback, already-running viewer refusal, synthetic corpus determinism and
    safety guards, privacy scrubbing, missing-exe CLI exit 2, and Windows PowerShell 5.1
    syntax compatibility.

    Runs completely offline without launching any viewer window.
    Last line: PortableSoak: PASS|FAIL|COULD NOT VERIFY (...) (contract CHECK-VERDICT).
#>
[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$repoRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$check = 'PortableSoak'
. (Join-Path $repoRoot 'scripts\lib\Verdict.ps1')
. (Join-Path $repoRoot 'scripts\lib\FileDoCli.ps1')

trap {
    Write-Host "  $($_.Exception.Message)"
    Exit-Verdict $check 2 'the test harness itself failed'
}

$soakDir = Join-Path $repoRoot 'scripts\soak'
$corePath = Join-Path $soakDir 'lib\SoakCore.ps1'
$corpusPath = Join-Path $soakDir 'lib\SoakCorpus.ps1'
$runnerPath = Join-Path $soakDir 'Invoke-PortableSoak.ps1'

Write-Subject $check "scripts/soak/* offline lifecycle, sampling, corpus and interruption tests; $(Get-TreeLabel $repoRoot)"

foreach ($req in @($corePath, $corpusPath, $runnerPath)) {
    if (-not (Test-FileDoPath -Path $req -PathType Leaf)) {
        Exit-Verdict $check 2 "missing file: $req"
    }
}

. $corePath
. $corpusPath

$tempRoot = Join-Path ([IO.Path]::GetTempPath()) ('fms-soak-tests-' + [guid]::NewGuid().ToString('N').Substring(0, 8))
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

function Read-Jsonl {
    param([string]$Path)
    if (-not (Test-FileDoPath -Path $Path -PathType Leaf)) { return @() }
    $items = New-Object System.Collections.Generic.List[object]
    # Shared ReadWrite stream reader: reads JSONL mid-run while writer holds handle.
    $fs = [IO.File]::Open($Path, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::ReadWrite)
    $sr = New-Object IO.StreamReader($fs, [Text.UTF8Encoding]::new($false))
    try {
        while (-not $sr.EndOfStream) {
            $l = $sr.ReadLine()
            if (-not [string]::IsNullOrWhiteSpace($l)) {
                $items.Add(($l | ConvertFrom-Json -ErrorAction Stop))
            }
        }
    } finally {
        $sr.Dispose()
        $fs.Dispose()
    }
    return @($items.ToArray())
}

function New-MockClock {
    return [pscustomobject]@{
        Elapsed = 0.0
        Utc     = [DateTime]::new(2026, 12, 21, 10, 0, 0, [DateTimeKind]::Utc)
    }
}

function New-TestConfig {
    param(
        [double]$DurationSeconds = 12,
        [double]$SampleIntervalSeconds = 2,
        [double]$ActivePeriodSeconds = 6,
        [double]$IdlePeriodSeconds = 6,
        [int]$OperationPauseMs = 1000,
        [int]$UnresponsiveAfterFailures = 2,
        [int]$StopWhenUnresponsiveAfter = 0,
        [int]$MaxSamples = 0,
        [int]$MaxOperations = 0
    )
    return [ordered]@{
        durationSeconds           = $DurationSeconds
        sampleIntervalSeconds     = $SampleIntervalSeconds
        activePeriodSeconds       = $ActivePeriodSeconds
        idlePeriodSeconds         = $IdlePeriodSeconds
        operationPauseMs          = $OperationPauseMs
        commandTimeoutSeconds     = 5
        openTimeoutSeconds        = 10
        quitTimeoutSeconds        = 3
        unresponsiveAfterFailures = $UnresponsiveAfterFailures
        stopWhenUnresponsiveAfter = $StopWhenUnresponsiveAfter
        noBack                    = $false
        includeVideo              = $false
        viewerLoadSampleSeconds   = 0
        corpusFileCount           = 6
        seed                      = 1026
        largeWidth                = 128
        largeHeight               = 96
        maxOperations             = $MaxOperations
        maxSamples                = $MaxSamples
    }
}

function New-TestRunFiles {
    param([string]$CaseName, $Config)
    $dir = Join-Path $tempRoot $CaseName
    $runId = New-SoakRunId
    $viewerMeta = [ordered]@{
        exeName         = 'FastMediaSorter_LITE.exe'
        exePathRedacted = '<USER>\app\FastMediaSorter_LITE.exe'
        exeSha256       = 'deadbeef'
        version         = '26.12.20.0434'
        cliVersion      = '1.14'
        productVersion  = '26.12.20.0434'
        fileVersion     = '26.12.20.0434'
        architecture    = 'x64'
    }
    $sysMeta = [ordered]@{
        osVersion                = 'Microsoft Windows NT 10.0.26100.0'
        osCaption                = 'Windows 11'
        osBuild                  = '26100.1'
        is64BitOs                = $true
        is64BitProcess           = $true
        processorCount           = 4
        totalPhysicalMemoryBytes = 17179869184
        powerShellVersion        = $PSVersionTable.PSVersion.ToString()
        powerShellEdition        = 'Core'
        hostTag                  = Get-SoakHostTag -HostName 'TEST-MACHINE'
        isInteractive            = $true
        culture                  = 'en-US'
    }
    $rf = Initialize-SoakRunDirectory -RunDir $dir -RunId $runId -ViewerMeta $viewerMeta -Config $Config -SystemMeta $sysMeta
    return [pscustomobject]@{ Dir = $dir; RunId = $runId; Files = $rf }
}

try {
    # 1. PowerShell syntax + portability checks
    Invoke-Case 'syntax_and_ps51_compat_tokens' {
        foreach ($p in @($corePath, $corpusPath, $runnerPath)) {
            $tokens = $null
            $errs = $null
            [void][System.Management.Automation.Language.Parser]::ParseFile($p, [ref]$tokens, [ref]$errs)
            Assert-True ($errs.Count -eq 0) "Parse errors in $p`: $($errs | Out-String)"
            $raw = Read-FileDoText -Path $p -MaxBytes '8MB'
            Assert-True ($raw -notmatch '\.ArgumentList\b') "Avoid ProcessStartInfo.ArgumentList for PS 5.1 in $p"
            Assert-True ($raw -notmatch 'Path\]::GetFullPath\([^,)]+,') "Avoid 2-arg Path.GetFullPath for PS 5.1 in $p"
            Assert-True ($raw -notmatch 'scripts\\lib\\(Verdict|FileDoCli)\.ps1') "Soak script must stay repo-independent: $p"
        }
        $ps51 = Get-Command powershell.exe -ErrorAction SilentlyContinue
        if ($ps51) {
            $parseCmd = "& { `$e=@(); foreach (`$f in @('$($corePath.Replace("'","''"))','$($corpusPath.Replace("'","''"))','$($runnerPath.Replace("'","''"))')) { `$t=`$null; `$pe=`$null; [void][System.Management.Automation.Language.Parser]::ParseFile(`$f,[ref]`$t,[ref]`$pe); if (`$pe.Count) { `$e += `$f } }; if (`$e.Count) { exit 1 } }"
            & $ps51.Source -NoProfile -Command $parseCmd
            Assert-True ($LASTEXITCODE -eq 0) 'Windows PowerShell 5.1 parser rejected a soak script'
        }
    }

    # 2. Scrubbing, runId uniqueness, hostTag correlation, command-line quoting
    Invoke-Case 'metadata_scrubbing_and_quoting' {
        $id1 = New-SoakRunId
        $id2 = New-SoakRunId
        Assert-True ($id1 -ne $id2) 'Run IDs must be unique'
        Assert-True ($id1 -match '^soak-\d{8}T\d{6}Z-[0-9a-f]{8}$') "Unexpected runId format: $id1"

        $h1 = Get-SoakHostTag -HostName 'DEMO-BOX'
        $h2 = Get-SoakHostTag -HostName 'demo-box'
        $h3 = Get-SoakHostTag -HostName 'OTHER-BOX'
        Assert-True ($h1 -eq $h2 -and $h1 -ne $h3 -and $h1 -notmatch 'DEMO') 'hostTag must correlate without exposing name'

        $sample = "path=$($env:USERPROFILE)\SecretDir\file.jpg user=$($env:USERNAME) host=$($env:COMPUTERNAME) token=abc123 password=xyz userObjects=42"
        $scrubbed = ConvertTo-SoakScrubbedText $sample
        if ($env:USERPROFILE) { Assert-True (-not $scrubbed.Contains($env:USERPROFILE)) 'USERPROFILE leaked' }
        if ($env:COMPUTERNAME -and $env:COMPUTERNAME.Length -ge 2) { Assert-True ($scrubbed -notmatch "(?<![A-Za-z0-9_])$([regex]::Escape($env:COMPUTERNAME))(?![A-Za-z0-9_])") 'COMPUTERNAME leaked' }
        Assert-True ($scrubbed -match 'token=<hidden>') 'token not redacted'
        Assert-True ($scrubbed -match 'password=<hidden>') 'password not redacted'
        Assert-True ($scrubbed -match 'userObjects=42') 'userObjects key was corrupted'

        $q = Format-SoakCommandLineArg 'C:\My Folder\a"b\'
        Assert-True ($q -eq '"C:\My Folder\a\"b\\"') "Unexpected quoting: $q"
    }

    # 3. Synthetic corpus determinism and safety guards
    Invoke-Case 'corpus_determinism_and_safety' {
        $cDir1 = Join-Path $tempRoot 'corpus-1'
        $cDir2 = Join-Path $tempRoot 'corpus-2'
        $c1 = New-SoakCorpus -CorpusDir (Join-Path $cDir1 'corpus') -RunDir $cDir1 -FileCount 6 -Seed 42 -LargeWidth 128 -LargeHeight 96
        $c2 = New-SoakCorpus -CorpusDir (Join-Path $cDir2 'corpus') -RunDir $cDir2 -FileCount 6 -Seed 42 -LargeWidth 128 -LargeHeight 96
        Assert-True ($c1.Manifest.fileCount -eq 8) "Expected 8 files (6 + large + wav), got $($c1.Manifest.fileCount)"
        Assert-True ($c1.Manifest.totalBytes -eq $c2.Manifest.totalBytes) 'Same seed must produce identical corpus byte size'
        for ($i = 0; $i -lt $c1.Manifest.files.Count; $i++) {
            Assert-True ($c1.Manifest.files[$i].sha256 -eq $c2.Manifest.files[$i].sha256) "SHA mismatch for $($c1.Manifest.files[$i].relativePath)"
        }
        Assert-True (Test-FileDoPath -Path (Join-Path $c1.CorpusDir '.fms-soak-corpus.json') -PathType Leaf) 'Corpus marker missing'

        # Unmarked non-empty folder must be refused by both New-SoakCorpus and Remove-SoakCorpus.
        $unmarked = Join-Path $tempRoot 'unmarked-user-dir'
        [void](New-FileDoDirectory -Path $unmarked)
        [void](Write-FileDoText -Path (Join-Path $unmarked 'keep.txt') -Text 'important' -Replace)
        $refusedCreate = $false
        try { $null = New-SoakCorpus -CorpusDir $unmarked -RunDir $cDir1 -FileCount 4 } catch { $refusedCreate = $true }
        Assert-True $refusedCreate 'New-SoakCorpus must refuse unmarked non-empty folder'
        $refusedDelete = $false
        try { $null = Remove-SoakCorpus -CorpusDir $unmarked } catch { $refusedDelete = $true }
        Assert-True $refusedDelete 'Remove-SoakCorpus must refuse unmarked folder'
        Assert-True (Test-FileDoPath -Path (Join-Path $unmarked 'keep.txt') -PathType Leaf) 'Unmarked file must remain untouched'

        Assert-True (Remove-SoakCorpus -CorpusDir $c1.CorpusDir) 'Marked corpus should be removable'
        Assert-True (-not (Test-FileDoPath -Path $c1.CorpusDir)) 'Marked corpus should be gone after removal'
    }

    # 4. Happy-path active + idle lifecycle, CPU deltas, durable mid-run flush
    Invoke-Case 'lifecycle_active_idle_cpu_delta_and_durable_flush' {
        $cfg = New-TestConfig -DurationSeconds 10 -SampleIntervalSeconds 2 -ActivePeriodSeconds 5 -IdlePeriodSeconds 5 -OperationPauseMs 1000
        $ctx = New-TestRunFiles -CaseName 'happy' -Config $cfg
        $clock = New-MockClock
        $script:cpu = 1.0
        $script:seenMidRunSample = $false
        $script:seenMidRunOp = $false
        $script:opsSeen = New-Object System.Collections.Generic.List[string]
        $script:stopped = $false
        $corpusPlan = [ordered]@{ folders = @('set-a', 'set-b', 'large'); files = @('set-a/a-001.png', 'set-b/b-001.jpg') }

        $backend = [pscustomobject]@{
            GetUtcNow         = { $clock.Utc.AddSeconds($clock.Elapsed) }
            GetElapsedSeconds = { $clock.Elapsed }
            SleepMs           = { param([int]$ms) $clock.Elapsed += ($ms / 1000.0) }
            TestStopRequested = { $false }
            StartViewer       = { param([string]$f) [ordered]@{ pid = 4242; startTimeUtc = '2026-12-21T10:00:00.0000000Z'; processName = 'FastMediaSorter_LITE'; sessionId = 1 } }
            InvokeCli         = {
                param([string]$op, $target, [string[]]$cliArgs, [int]$timeout)
                $script:opsSeen.Add($op)
                if ($op -eq 'status') {
                    return [ordered]@{ ok = $true; timedOut = $false; exitCode = 0; durationMs = 12.5; jsonStatus = 'done'; reportedPid = 4242; reportedReady = $true; reportedVersion = '26.12.20.0434'; error = $null }
                }
                if ($op -eq 'quit') {
                    return [ordered]@{ ok = $true; timedOut = $false; exitCode = 0; durationMs = 20.0; jsonStatus = 'done'; error = $null }
                }
                return [ordered]@{ ok = $true; timedOut = $false; exitCode = 0; durationMs = 30.0; jsonStatus = 'done'; reportedCount = 6; reportedIndex = 2; reportedKind = 'image'; error = $null }
            }
            ReadProcess       = {
                param($t)
                $script:cpu += 0.4
                return [ordered]@{
                    pid = 4242; processAlive = $true; pidMismatch = $false; startTimeUtc = '2026-12-21T10:00:00.0000000Z'; exitCode = $null
                    responding = $true; windowHandlePresent = $true; cpuTotalSeconds = $script:cpu
                    privateBytes = 104857600L; workingSetBytes = 157286400L; peakWorkingSetBytes = 160000000L; pagedMemoryBytes = 104857600L
                    handleCount = 410; threadCount = 14; gdiObjects = 85; userObjects = 42
                }
            }
            StopProcess       = {
                param($t, [int]$to)
                $script:stopped = $true
                return [ordered]@{ clean = $true; method = 'cli_quit'; exitCode = 0 }
            }
        }

        $afterRec = {
            param([string]$kind, $rec)
            if ($kind -eq 'sample' -and $rec.seq -eq 2) {
                $live = @(Read-Jsonl $ctx.Files.SamplesPath)
                $script:seenMidRunSample = ($live.Count -ge 2)
            }
            if ($kind -eq 'operation' -and $rec.seq -eq 2) {
                $liveOps = @(Read-Jsonl $ctx.Files.OperationsPath)
                $script:seenMidRunOp = ($liveOps.Count -ge 2)
            }
        }

        $res = Invoke-SoakLoop -RunDir $ctx.Dir -RunFiles $ctx.Files -RunId $ctx.RunId -Config $cfg -CorpusPlan $corpusPlan -ViewerVersion '26.12.20.0434' -Backend $backend -AfterRecord $afterRec
        Assert-True ($res.ExitCode -eq 0) "Expected exit 0, got $($res.ExitCode) state=$($res.State)"
        Assert-True ($res.Summary.complete -eq $true -and $res.Summary.state -eq 'completed') 'Expected completed summary'
        Assert-True $script:stopped 'StopProcess was not called'
        Assert-True $script:seenMidRunSample 'samples.jsonl was not flushed incrementally mid-run'
        Assert-True $script:seenMidRunOp 'operations.jsonl was not flushed incrementally mid-run'

        $samples = @(Read-Jsonl $ctx.Files.SamplesPath)
        Assert-True ($samples.Count -ge 4) "Expected >= 4 samples, got $($samples.Count)"
        Assert-True ($null -eq $samples[0].cpuDeltaSeconds -and ($samples[0].unavailable -contains 'cpuDeltaSeconds')) 'First sample must mark cpuDeltaSeconds unavailable'
        Assert-True ($samples[1].cpuDeltaSeconds -gt 0 -and $samples[1].cpuPercentMachine -gt 0) 'Second sample must compute CPU delta and %'
        Assert-True (@($samples | Where-Object { $_.phase -eq 'active' }).Count -ge 1) 'Expected active-phase sample'
        Assert-True (@($samples | Where-Object { $_.phase -eq 'idle' }).Count -ge 1) 'Expected idle-phase sample'

        $events = @(Read-Jsonl $ctx.Files.EventsPath)
        Assert-True (@($events | Where-Object { $_.type -eq 'phase_changed' }).Count -ge 2) 'Expected phase_changed transitions'
        Assert-True ($script:opsSeen -contains 'open_folder' -and $script:opsSeen -contains 'file_next' -and $script:opsSeen -contains 'quit') 'Expected open_folder, file_next, quit'
    }

    # 5. Unavailable metrics stay JSON null (never coerced to 0 or -1)
    Invoke-Case 'unavailable_metrics_are_null_not_zero' {
        $reading = [ordered]@{
            pid = 999; processAlive = $true; pidMismatch = $false; exitCode = $null
            responding = $null; windowHandlePresent = $true; cpuTotalSeconds = $null
            privateBytes = $null; workingSetBytes = 50000000L; peakWorkingSetBytes = $null; pagedMemoryBytes = $null
            handleCount = 120; threadCount = $null; gdiObjects = $null; userObjects = $null
        }
        $out = ConvertTo-SoakSampleRecord -Seq 2 -UtcNow ([DateTime]::UtcNow) -ElapsedSeconds 5.0 -Phase 'active' -Reading $reading -ProcessorCount 4 -PreviousState ([ordered]@{ cpuTotalSeconds = 1.0; elapsedSeconds = 3.0 })
        $r = $out.Record
        Assert-True ($null -eq $r.cpuTotalSeconds -and $null -eq $r.cpuDeltaSeconds -and $null -eq $r.privateBytes -and $null -eq $r.gdiObjects -and $null -eq $r.responding) 'Unavailable values must be null'
        Assert-True ($r.workingSetBytes -eq 50000000L -and $r.handleCount -eq 120) 'Readable values must remain intact'
        foreach ($field in @('responding', 'cpuTotalSeconds', 'cpuDeltaSeconds', 'privateBytes', 'threadCount', 'gdiObjects', 'userObjects')) {
            Assert-True ($r.unavailable -contains $field) "unavailable missing $field"
        }
    }

    # 6. PID mismatch aborts safely and never stops foreign PID
    Invoke-Case 'pid_mismatch_stops_safely_without_touching_foreign_pid' {
        $cfg = New-TestConfig -DurationSeconds 10 -SampleIntervalSeconds 2
        $ctx = New-TestRunFiles -CaseName 'pidmismatch' -Config $cfg
        $clock = New-MockClock
        $script:quitCalled = $false
        $corpusPlan = [ordered]@{ folders = @('set-a'); files = @('set-a/a-001.png') }
        $backend = [pscustomobject]@{
            GetUtcNow         = { $clock.Utc.AddSeconds($clock.Elapsed) }
            GetElapsedSeconds = { $clock.Elapsed }
            SleepMs           = { param([int]$ms) $clock.Elapsed += ($ms / 1000.0) }
            TestStopRequested = { $false }
            StartViewer       = { param([string]$f) [ordered]@{ pid = 1111; startTimeUtc = '2026-12-21T10:00:00.0000000Z'; processName = 'FastMediaSorter_LITE'; sessionId = 1 } }
            InvokeCli         = {
                param([string]$op, $target, [string[]]$cliArgs, [int]$timeout)
                if ($op -eq 'quit') { $script:quitCalled = $true }
                return [ordered]@{ ok = $true; timedOut = $false; exitCode = 0; durationMs = 5.0; jsonStatus = 'done'; reportedPid = 9999; reportedReady = $true; error = $null }
            }
            ReadProcess       = {
                param($t)
                return [ordered]@{ pid = 1111; processAlive = $true; pidMismatch = $false; exitCode = $null; responding = $true; windowHandlePresent = $true; cpuTotalSeconds = 0.1; privateBytes = 1000L; workingSetBytes = 2000L; peakWorkingSetBytes = 2000L; pagedMemoryBytes = 1000L; handleCount = 10; threadCount = 2; gdiObjects = 5; userObjects = 5 }
            }
            StopProcess       = { param($t, [int]$to) throw 'StopProcess must not run on PID mismatch' }
        }
        $res = Invoke-SoakLoop -RunDir $ctx.Dir -RunFiles $ctx.Files -RunId $ctx.RunId -Config $cfg -CorpusPlan $corpusPlan -ViewerVersion '26.12.20.0434' -Backend $backend
        Assert-True ($res.ExitCode -eq 1 -and $res.Summary.state -eq 'failed' -and $res.Summary.stopReason -eq 'pid_mismatch') "Unexpected mismatch result: $($res.State) / $($res.Summary.stopReason)"
        Assert-True (-not $script:quitCalled) 'Must not send quit to foreign viewer instance'
        $events = @(Read-Jsonl $ctx.Files.EventsPath)
        Assert-True (@($events | Where-Object { $_.type -eq 'pid_mismatch' }).Count -ge 1) 'Missing pid_mismatch event'
    }

    # 7. Unexpected viewer exit retains partial evidence
    Invoke-Case 'viewer_exit_detected_and_partial_retained' {
        $cfg = New-TestConfig -DurationSeconds 20 -SampleIntervalSeconds 2 -ActivePeriodSeconds 20 -IdlePeriodSeconds 0 -OperationPauseMs 1000
        $ctx = New-TestRunFiles -CaseName 'exit' -Config $cfg
        $clock = New-MockClock
        $script:alive = $true
        $script:calls = 0
        $corpusPlan = [ordered]@{ folders = @('set-a'); files = @('set-a/a-001.png') }
        $backend = [pscustomobject]@{
            GetUtcNow         = { $clock.Utc.AddSeconds($clock.Elapsed) }
            GetElapsedSeconds = { $clock.Elapsed }
            SleepMs           = { param([int]$ms) $clock.Elapsed += ($ms / 1000.0) }
            TestStopRequested = { $false }
            StartViewer       = { param([string]$f) [ordered]@{ pid = 2222; startTimeUtc = '2026-12-21T10:00:00.0000000Z'; processName = 'FastMediaSorter_LITE'; sessionId = 1 } }
            InvokeCli         = {
                param([string]$op, $target, [string[]]$cliArgs, [int]$timeout)
                $script:calls++
                if ($script:calls -ge 3) { $script:alive = $false; return [ordered]@{ ok = $false; timedOut = $false; exitCode = 11; durationMs = 5.0; error = 'cli_exit_11' } }
                return [ordered]@{ ok = $true; timedOut = $false; exitCode = 0; durationMs = 5.0; jsonStatus = 'done'; reportedPid = 2222; reportedReady = $true; reportedCount = 4; error = $null }
            }
            ReadProcess       = {
                param($t)
                if (-not $script:alive) {
                    return [ordered]@{ pid = 2222; processAlive = $false; pidMismatch = $false; exitCode = -1073741819; responding = $null; windowHandlePresent = $null; cpuTotalSeconds = $null; privateBytes = $null; workingSetBytes = $null; peakWorkingSetBytes = $null; pagedMemoryBytes = $null; handleCount = $null; threadCount = $null; gdiObjects = $null; userObjects = $null }
                }
                return [ordered]@{ pid = 2222; processAlive = $true; pidMismatch = $false; exitCode = $null; responding = $true; windowHandlePresent = $true; cpuTotalSeconds = 0.5; privateBytes = 1000L; workingSetBytes = 2000L; peakWorkingSetBytes = 2000L; pagedMemoryBytes = 1000L; handleCount = 10; threadCount = 2; gdiObjects = 5; userObjects = 5 }
            }
            StopProcess       = { param($t, [int]$to) [ordered]@{ clean = $true; method = 'already_exited'; exitCode = -1073741819 } }
        }
        $res = Invoke-SoakLoop -RunDir $ctx.Dir -RunFiles $ctx.Files -RunId $ctx.RunId -Config $cfg -CorpusPlan $corpusPlan -ViewerVersion '26.12.20.0434' -Backend $backend
        Assert-True ($res.ExitCode -eq 1 -and $res.Summary.state -eq 'viewer_exited' -and $res.Summary.complete -eq $false) 'Expected viewer_exited incomplete'
        Assert-True ($res.Summary.viewerExitCode -eq -1073741819 -and $res.Summary.counts.viewerExits -eq 1) 'Expected captured crash exitCode'
        Assert-True (@(Read-Jsonl $ctx.Files.SamplesPath).Count -ge 2) 'Partial samples must be retained'
    }

    # 8. Unresponsiveness detection and recovery
    Invoke-Case 'unresponsive_detection_and_recovery' {
        $cfg = New-TestConfig -DurationSeconds 14 -SampleIntervalSeconds 2 -ActivePeriodSeconds 0 -IdlePeriodSeconds 14 -UnresponsiveAfterFailures 2 -StopWhenUnresponsiveAfter 0
        $ctx = New-TestRunFiles -CaseName 'unresp' -Config $cfg
        $clock = New-MockClock
        $script:tick = 0
        $corpusPlan = [ordered]@{ folders = @('set-a'); files = @('set-a/a-001.png') }
        $backend = [pscustomobject]@{
            GetUtcNow         = { $clock.Utc.AddSeconds($clock.Elapsed) }
            GetElapsedSeconds = { $clock.Elapsed }
            SleepMs           = { param([int]$ms) $clock.Elapsed += ($ms / 1000.0) }
            TestStopRequested = { $false }
            StartViewer       = { param([string]$f) [ordered]@{ pid = 3333; startTimeUtc = '2026-12-21T10:00:00.0000000Z'; processName = 'FastMediaSorter_LITE'; sessionId = 1 } }
            InvokeCli         = {
                param([string]$op, $target, [string[]]$cliArgs, [int]$timeout)
                if ($op -eq 'status' -and ($script:tick -eq 2 -or $script:tick -eq 3)) {
                    return [ordered]@{ ok = $false; timedOut = $true; exitCode = $null; durationMs = 5000.0; error = 'timeout_after_5s' }
                }
                return [ordered]@{ ok = $true; timedOut = $false; exitCode = 0; durationMs = 10.0; jsonStatus = 'done'; reportedPid = 3333; reportedReady = $true; error = $null }
            }
            ReadProcess       = {
                param($t)
                $script:tick++
                $resp = -not ($script:tick -eq 2 -or $script:tick -eq 3)
                return [ordered]@{ pid = 3333; processAlive = $true; pidMismatch = $false; exitCode = $null; responding = $resp; windowHandlePresent = $true; cpuTotalSeconds = ($script:tick * 0.2); privateBytes = 1000L; workingSetBytes = 2000L; peakWorkingSetBytes = 2000L; pagedMemoryBytes = 1000L; handleCount = 10; threadCount = 2; gdiObjects = 5; userObjects = 5 }
            }
            StopProcess       = { param($t, [int]$to) [ordered]@{ clean = $true; method = 'cli_quit'; exitCode = 0 } }
        }
        $res = Invoke-SoakLoop -RunDir $ctx.Dir -RunFiles $ctx.Files -RunId $ctx.RunId -Config $cfg -CorpusPlan $corpusPlan -ViewerVersion '26.12.20.0434' -Backend $backend
        $events = @(Read-Jsonl $ctx.Files.EventsPath)
        Assert-True (@($events | Where-Object { $_.type -eq 'unresponsive_detected' }).Count -eq 1) 'Expected unresponsive_detected'
        Assert-True (@($events | Where-Object { $_.type -eq 'unresponsive_recovered' }).Count -eq 1) 'Expected unresponsive_recovered'
        Assert-True ($res.Summary.counts.unresponsiveEvents -eq 1 -and $res.ExitCode -eq 1) 'Expected exit 1 after unresponsive event'
    }

    # 9. Interruption via stop.request retains partial evidence and stops cleanly
    Invoke-Case 'interruption_stop_request_and_exception' {
        $cfg = New-TestConfig -DurationSeconds 60 -SampleIntervalSeconds 2 -ActivePeriodSeconds 30 -IdlePeriodSeconds 30 -OperationPauseMs 1000
        $ctx = New-TestRunFiles -CaseName 'stopreq' -Config $cfg
        $clock = New-MockClock
        $script:reqStop = $false
        $script:quitCalled = $false
        $corpusPlan = [ordered]@{ folders = @('set-a'); files = @('set-a/a-001.png') }
        $backend = [pscustomobject]@{
            GetUtcNow         = { $clock.Utc.AddSeconds($clock.Elapsed) }
            GetElapsedSeconds = { $clock.Elapsed }
            SleepMs           = { param([int]$ms) $clock.Elapsed += ($ms / 1000.0) }
            TestStopRequested = { $script:reqStop }
            StartViewer       = { param([string]$f) [ordered]@{ pid = 4444; startTimeUtc = '2026-12-21T10:00:00.0000000Z'; processName = 'FastMediaSorter_LITE'; sessionId = 1 } }
            InvokeCli         = {
                param([string]$op, $target, [string[]]$cliArgs, [int]$timeout)
                if ($op -eq 'quit') { $script:quitCalled = $true }
                if ($op -eq 'file_next') { $script:reqStop = $true }
                return [ordered]@{ ok = $true; timedOut = $false; exitCode = 0; durationMs = 5.0; jsonStatus = 'done'; reportedPid = 4444; reportedReady = $true; reportedCount = 4; error = $null }
            }
            ReadProcess       = {
                param($t)
                return [ordered]@{ pid = 4444; processAlive = $true; pidMismatch = $false; exitCode = $null; responding = $true; windowHandlePresent = $true; cpuTotalSeconds = 0.5; privateBytes = 1000L; workingSetBytes = 2000L; peakWorkingSetBytes = 2000L; pagedMemoryBytes = 1000L; handleCount = 10; threadCount = 2; gdiObjects = 5; userObjects = 5 }
            }
            StopProcess       = { param($t, [int]$to) [ordered]@{ clean = $true; method = 'cli_quit'; exitCode = 0 } }
        }
        $res = Invoke-SoakLoop -RunDir $ctx.Dir -RunFiles $ctx.Files -RunId $ctx.RunId -Config $cfg -CorpusPlan $corpusPlan -ViewerVersion '26.12.20.0434' -Backend $backend
        Assert-True ($res.ExitCode -eq 2 -and $res.Summary.state -eq 'interrupted' -and $res.Summary.interrupted -eq $true -and $res.Summary.complete -eq $false) 'Expected interrupted incomplete exit 2'
        Assert-True $script:quitCalled 'Expected graceful CLI quit on stop.request'
        Assert-True (@(Read-Jsonl $ctx.Files.SamplesPath).Count -ge 1) 'Partial samples must survive interruption'

        # Forced-stop + exception interruption
        $ctx2 = New-TestRunFiles -CaseName 'except' -Config $cfg
        $clock2 = New-MockClock
        $backend2 = [pscustomobject]@{
            GetUtcNow         = { $clock2.Utc.AddSeconds($clock2.Elapsed) }
            GetElapsedSeconds = { $clock2.Elapsed }
            SleepMs           = { param([int]$ms) $clock2.Elapsed += ($ms / 1000.0) }
            TestStopRequested = { $false }
            StartViewer       = { param([string]$f) [ordered]@{ pid = 5555; startTimeUtc = '2026-12-21T10:00:00.0000000Z'; processName = 'FastMediaSorter_LITE'; sessionId = 1 } }
            InvokeCli         = {
                param([string]$op, $target, [string[]]$cliArgs, [int]$timeout)
                if ($op -eq 'open_folder') { throw [System.OperationCanceledException]::new('ctrl-c simulation') }
                return [ordered]@{ ok = $true; timedOut = $false; exitCode = 0; durationMs = 5.0; jsonStatus = 'done'; reportedPid = 5555; reportedReady = $true; error = $null }
            }
            ReadProcess       = {
                param($t)
                return [ordered]@{ pid = 5555; processAlive = $true; pidMismatch = $false; exitCode = $null; responding = $true; windowHandlePresent = $true; cpuTotalSeconds = 0.5; privateBytes = 1000L; workingSetBytes = 2000L; peakWorkingSetBytes = 2000L; pagedMemoryBytes = 1000L; handleCount = 10; threadCount = 2; gdiObjects = 5; userObjects = 5 }
            }
            StopProcess       = { param($t, [int]$to) [ordered]@{ clean = $false; method = 'forced_kill'; exitCode = -1 } }
        }
        $res2 = Invoke-SoakLoop -RunDir $ctx2.Dir -RunFiles $ctx2.Files -RunId $ctx2.RunId -Config $cfg -CorpusPlan $corpusPlan -ViewerVersion '26.12.20.0434' -Backend $backend2
        Assert-True ($res2.ExitCode -eq 2 -and $res2.Summary.state -eq 'interrupted' -and $res2.Summary.cleanStop -eq $false) 'Expected interrupted + cleanStop=false on forced kill'
        $ev2 = @(Read-Jsonl $ctx2.Files.EventsPath)
        Assert-True (@($ev2 | Where-Object { $_.type -eq 'stop_forced' }).Count -eq 1) 'Expected stop_forced event'
    }

    # 10. Real CLI refusal when viewer binary is missing (no window launched)
    Invoke-Case 'cli_refuses_missing_viewer_exe' {
        $missingExe = Join-Path $tempRoot 'does-not-exist\FastMediaSorter_LITE.exe'
        $runDir = Join-Path $tempRoot 'refused-missing'
        $selfRes = if (Test-FileDoCliOption -Name 'query processes' -Option '--pid') { Invoke-FileDoJson -Operation 'query processes' -Arguments @('query', 'processes', '--pid', [string]$PID) -AllowExitCodes @(0) } else { $null }
        $pwsh = if ($selfRes -and $selfRes.Ok -and $selfRes.Json.data -and $selfRes.Json.data.PSObject.Properties['processes'] -and @($selfRes.Json.data.processes).Count -gt 0 -and @($selfRes.Json.data.processes)[0].path) { [string](@($selfRes.Json.data.processes)[0].path) } else { (Get-Process -Id $PID).Path }
        $out = @(& $pwsh -NoProfile -File $runnerPath -ViewerExe $missingExe -RunDir $runDir -DurationSeconds 5 2>&1 | ForEach-Object { "$_" })
        $code = $LASTEXITCODE
        Assert-True ($code -eq 2) "Expected exit 2 for missing viewer exe, got $code ($($out -join ' | '))"
        Assert-True (($out -join "`n") -match 'Invoke-PortableSoak: COULD NOT VERIFY') 'Missing verdict line'
        $summaryPath = Join-Path $runDir 'run-summary.json'
        Assert-True (Test-FileDoPath -Path $summaryPath -PathType Leaf) 'Expected refused run-summary.json'
        $sum = Read-FileDoText -Path $summaryPath -MaxBytes '8MB' | ConvertFrom-Json
        Assert-True ($sum.state -eq 'refused' -and $sum.complete -eq $false -and $sum.stopReason -eq 'viewer_exe_missing') 'Unexpected refused summary'
    }

    # 11. Already-running viewer refusal check using a harmless current-process name
    Invoke-Case 'existing_viewer_check_detects_running_process' {
        $selfRes = if (Test-FileDoCliOption -Name 'query processes' -Option '--pid') { Invoke-FileDoJson -Operation 'query processes' -Arguments @('query', 'processes', '--pid', [string]$PID) -AllowExitCodes @(0) } else { $null }
        $selfName = if ($selfRes -and $selfRes.Ok -and $selfRes.Json.data -and $selfRes.Json.data.PSObject.Properties['processes'] -and @($selfRes.Json.data.processes).Count -gt 0 -and @($selfRes.Json.data.processes)[0].name) { [IO.Path]::GetFileNameWithoutExtension([string](@($selfRes.Json.data.processes)[0].name)) } else { (Get-Process -Id $PID).ProcessName }
        $hits = @(Get-SoakExistingViewers -ProcessNames @($selfName))
        Assert-True ($hits.Count -ge 1) "Expected Get-SoakExistingViewers to detect $selfName"
        $none = @(Get-SoakExistingViewers -ProcessNames @('__fms_no_such_viewer_1026__'))
        Assert-True ($none.Count -eq 0) 'Expected zero hits for absent process name'
    }

    # 12. Localized non-ASCII (Ukrainian) CLI error text survives JSONL capture and report rendering as UTF-8 (FMSWIN-1056)
    Invoke-Case 'non_ascii_ukrainian_cli_error_survives_utf8_roundtrip' {
        $runnerSrc = Read-FileDoText -Path $runnerPath -MaxBytes '8MB'
        Assert-True ($runnerSrc -match 'StandardOutputEncoding\s*=\s*\$script:SoakUtf8NoBom') 'Invoke-PortableSoak.ps1 must set StandardOutputEncoding to UTF-8'
        Assert-True ($runnerSrc -match 'StandardErrorEncoding\s*=\s*\$script:SoakUtf8NoBom') 'Invoke-PortableSoak.ps1 must set StandardErrorEncoding to UTF-8'

        $ukMsg = ([char]0x041D + [char]0x0435 + [char]0x043C + [char]0x0430 + [char]0x0454 + ' ' +
                  [char]0x0432 + [char]0x0456 + [char]0x0434 + [char]0x043F + [char]0x043E + [char]0x0432 + [char]0x0456 + [char]0x0434 + [char]0x0456 + ' ' +
                  [char]0x0437 + [char]0x0430 + ' ' +
                  [char]0x0432 + [char]0x0456 + [char]0x0434 + [char]0x0432 + [char]0x0435 + [char]0x0434 + [char]0x0435 + [char]0x043D + [char]0x0438 + [char]0x0439 + ' ' +
                  [char]0x0447 + [char]0x0430 + [char]0x0441 + '.')
        $expectedErr = "cli_exit_2: $ukMsg"
        $cfg = New-TestConfig -DurationSeconds 6 -SampleIntervalSeconds 2
        $ctx = New-TestRunFiles -CaseName 'utf8err' -Config $cfg
        $clock = New-MockClock
        $corpusPlan = [ordered]@{ folders = @('set-a'); files = @('set-a/a-001.png') }
        $script:utf8FailedOnce = $false
        $backend = [pscustomobject]@{
            GetUtcNow         = { $clock.Utc.AddSeconds($clock.Elapsed) }
            GetElapsedSeconds = { $clock.Elapsed }
            SleepMs           = { param([int]$ms) $clock.Elapsed += ($ms / 1000.0) }
            TestStopRequested = { $false }
            StartViewer       = { param([string]$f) return [ordered]@{ pid = 5151; startTimeUtc = '2026-12-21T21:18:55.0000000Z'; processName = 'FastMediaSorter_LITE'; sessionId = 1 } }
            InvokeCli         = {
                param([string]$op, [string]$t, [string[]]$a, [int]$to)
                $clock.Elapsed += 0.5
                if ($op -eq 'status') {
                    if ($script:utf8FailedOnce) {
                        return [ordered]@{ ok = $true; timedOut = $false; exitCode = 0; durationMs = 10.0; jsonStatus = 'done'; reportedPid = 5151; reportedReady = $true; reportedVersion = '26.12.20.0434'; error = $null }
                    }
                    $script:utf8FailedOnce = $true
                    return [ordered]@{ ok = $false; timedOut = $false; exitCode = 2; durationMs = 5000.0; jsonStatus = 'failed'; reportedPid = $null; reportedReady = $null; error = $expectedErr }
                }
                if ($op -eq 'quit') {
                    return [ordered]@{ ok = $true; timedOut = $false; exitCode = 0; durationMs = 15.0; jsonStatus = 'done'; error = $null }
                }
                return [ordered]@{ ok = $true; timedOut = $false; exitCode = 0; durationMs = 20.0; jsonStatus = 'done'; reportedCount = 1; reportedIndex = 0; reportedKind = 'image'; error = $null }
            }
            ReadProcess       = {
                param($t)
                return [ordered]@{
                    pid = 5151; processAlive = $true; pidMismatch = $false; startTimeUtc = '2026-12-21T21:18:55.0000000Z'; exitCode = $null
                    responding = $true; windowHandlePresent = $true; cpuTotalSeconds = 0.5
                    privateBytes = 50000000L; workingSetBytes = 60000000L; peakWorkingSetBytes = 65000000L; pagedMemoryBytes = 50000000L
                    handleCount = 200; threadCount = 8; gdiObjects = 40; userObjects = 20
                }
            }
            StopProcess       = { param($t, [int]$to) return [ordered]@{ clean = $true; method = 'cli_quit'; exitCode = 0 } }
        }

        $res = Invoke-SoakLoop -RunDir $ctx.Dir -RunFiles $ctx.Files -RunId $ctx.RunId -Config $cfg -CorpusPlan $corpusPlan -ViewerVersion '26.12.20.0434' -Backend $backend
        Assert-True ($res.ExitCode -eq 1) "Expected exit 1 on failed operation, got $($res.ExitCode)"

        $rawOps = Read-FileDoText -Path $ctx.Files.OperationsPath -MaxBytes '8MB'
        Assert-True ($rawOps.Contains($expectedErr)) "operations.jsonl did not preserve UTF-8 Ukrainian error text"
        $ops = @(Read-Jsonl $ctx.Files.OperationsPath)
        $failedOp = @($ops | Where-Object { $_.exitCode -eq 2 }) | Select-Object -First 1
        Assert-True ($null -ne $failedOp -and $failedOp.error -eq $expectedErr) "Parsed operations.jsonl error mismatch: $($failedOp.error)"

        $reportLib = Join-Path $soakDir 'lib\SoakReport.ps1'
        . $reportLib
        $rawRun = Read-SoakRunDirectory -RunDir $ctx.Dir
        $model = Build-SoakReportModel -RawRun $rawRun
        $reportOut = Write-SoakReportArtifacts -Report $model -OutDir $ctx.Dir
        $mdText = Read-FileDoText -Path $reportOut.MdPath -MaxBytes '8MB'
        Assert-True ($mdText.Contains($expectedErr)) 'soak-report.md did not preserve UTF-8 Ukrainian error text'
        $jsonText = Read-FileDoText -Path $reportOut.JsonPath -MaxBytes '8MB'
        Assert-True ($jsonText.Contains($expectedErr)) 'soak-report.json did not preserve UTF-8 Ukrainian error text'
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
