<#
.SYNOPSIS
    Portable viewer soak-test runner (FMSWIN-1026, for FMSWIN-1024).

.DESCRIPTION
    Exercises repeated real media opens and navigation against FastMediaSorter_LITE.exe
    using a disposable synthetic corpus and the viewer's existing safe CLI commands
    (version, status, open, file next/previous/first/last/goto, quit).

    - Compatible with Windows PowerShell 5.1 and PowerShell 7.
    - Self-contained: zero repository dependencies (ready for standalone packaging).
    - Refuses any already running viewer (FastMediaSorter_LITE or FastMediaSorter_x86).
    - Does not inject keyboard or mouse input.
    - Does not read, modify, or delete real user media or settings.
    - Tracks the exact launched process (PID + StartTime) and stops only that process.
    - Writes durable flushed JSONL samples/operations/events and atomic JSON metadata/summary
      under the run directory (schema fms-soak-run/v1; see README.md).
    - Supports graceful interruption via Ctrl+C or creating <RunDir>\stop.request.

    Exit codes:
      0  Completed full duration cleanly with zero failures, exits, or unresponsive events.
      1  Ran and observed operation failure, viewer exit, unresponsiveness, or PID mismatch.
      2  Refused (viewer running, missing exe, non-interactive), interrupted early, or runner error.

    Ends with one verdict line:
      Invoke-PortableSoak: PASS|FAIL|COULD NOT VERIFY (<detail>)
#>
[CmdletBinding()]
param(
    [string]$ViewerExe = '',
    [string]$RunDir = '',
    [double]$DurationSeconds = 3600,
    [double]$SampleIntervalSeconds = 5,
    [double]$ActivePeriodSeconds = 120,
    [double]$IdlePeriodSeconds = 60,
    [int]$OperationPauseMs = 750,
    [int]$CommandTimeoutSeconds = 30,
    [int]$OpenTimeoutSeconds = 60,
    [int]$QuitTimeoutSeconds = 10,
    [int]$UnresponsiveAfterFailures = 3,
    [int]$StopWhenUnresponsiveAfter = 10,
    [int]$CorpusFileCount = 12,
    [int]$Seed = 1026,
    [int]$LargeWidth = 1920,
    [int]$LargeHeight = 1080,
    [switch]$IncludeVideo,
    [switch]$NoBack,
    [int]$ViewerLoadSampleSeconds = 0,
    [int]$MaxOperations = 0,
    [int]$MaxSamples = 0,
    [switch]$CleanupCorpus
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

. (Join-Path $PSScriptRoot 'lib\SoakCore.ps1')
. (Join-Path $PSScriptRoot 'lib\SoakCorpus.ps1')

function Write-SoakVerdict {
    param([int]$Code, [string]$Detail)
    $word = switch ($Code) {
        0 { 'PASS' }
        1 { 'FAIL' }
        default { 'COULD NOT VERIFY' }
    }
    Write-Host "Invoke-PortableSoak: $word ($Detail)"
}

# Resolve defaults without assuming a repository checkout.
$runId = New-SoakRunId
if ([string]::IsNullOrWhiteSpace($RunDir)) {
    $baseRuns = Join-Path (Get-Location).ProviderPath 'soak-runs'
    $RunDir = Join-Path $baseRuns $runId
} else {
    $RunDir = Resolve-SoakFullPath -Path $RunDir -BasePath (Get-Location).ProviderPath
}

if ([string]::IsNullOrWhiteSpace($ViewerExe)) {
    $siblingApp = Join-Path (Split-Path -Parent $PSScriptRoot) 'app\FastMediaSorter_LITE.exe'
    $siblingRoot = Join-Path (Split-Path -Parent $PSScriptRoot) 'FastMediaSorter_LITE.exe'
    $repoBin = Join-Path (Split-Path -Parent (Split-Path -Parent $PSScriptRoot)) 'bin\Release\FastMediaSorter_LITE.exe'
    foreach ($candidate in @($siblingApp, $siblingRoot, $repoBin)) {
        if (Test-Path -LiteralPath $candidate -PathType Leaf) {
            $ViewerExe = $candidate
            break
        }
    }
} elseif (-not [string]::IsNullOrWhiteSpace($ViewerExe)) {
    $ViewerExe = Resolve-SoakFullPath -Path $ViewerExe -BasePath (Get-Location).ProviderPath
}

# Validate configuration bounds.
if ($DurationSeconds -le 0) { Write-SoakVerdict 2 'DurationSeconds must be greater than 0'; exit 2 }
if ($SampleIntervalSeconds -le 0) { Write-SoakVerdict 2 'SampleIntervalSeconds must be greater than 0'; exit 2 }
if ($ActivePeriodSeconds -lt 0 -or $IdlePeriodSeconds -lt 0) { Write-SoakVerdict 2 'Active/Idle periods must be >= 0'; exit 2 }
if ($ActivePeriodSeconds -eq 0 -and $IdlePeriodSeconds -eq 0) { Write-SoakVerdict 2 'At least one of ActivePeriodSeconds or IdlePeriodSeconds must be > 0'; exit 2 }
if ($OperationPauseMs -lt 0) { Write-SoakVerdict 2 'OperationPauseMs must be >= 0'; exit 2 }
if ($CommandTimeoutSeconds -lt 1 -or $OpenTimeoutSeconds -lt 1 -or $QuitTimeoutSeconds -lt 1) { Write-SoakVerdict 2 'Timeouts must be >= 1 second'; exit 2 }
if ($UnresponsiveAfterFailures -lt 1) { Write-SoakVerdict 2 'UnresponsiveAfterFailures must be >= 1'; exit 2 }
if ($StopWhenUnresponsiveAfter -lt 0) { Write-SoakVerdict 2 'StopWhenUnresponsiveAfter must be >= 0'; exit 2 }
if ($ViewerLoadSampleSeconds -ne 0 -and ($ViewerLoadSampleSeconds -lt 5 -or $ViewerLoadSampleSeconds -gt 86400)) {
    Write-SoakVerdict 2 'ViewerLoadSampleSeconds must be 0 (off) or between 5 and 86400'
    exit 2
}

$config = [ordered]@{
    durationSeconds           = [double]$DurationSeconds
    sampleIntervalSeconds     = [double]$SampleIntervalSeconds
    activePeriodSeconds       = [double]$ActivePeriodSeconds
    idlePeriodSeconds         = [double]$IdlePeriodSeconds
    operationPauseMs          = [int]$OperationPauseMs
    commandTimeoutSeconds     = [int]$CommandTimeoutSeconds
    openTimeoutSeconds        = [int]$OpenTimeoutSeconds
    quitTimeoutSeconds        = [int]$QuitTimeoutSeconds
    unresponsiveAfterFailures = [int]$UnresponsiveAfterFailures
    stopWhenUnresponsiveAfter = [int]$StopWhenUnresponsiveAfter
    noBack                    = [bool]$NoBack
    includeVideo              = [bool]$IncludeVideo
    viewerLoadSampleSeconds   = [int]$ViewerLoadSampleSeconds
    corpusFileCount           = [int]$CorpusFileCount
    seed                      = [int]$Seed
    largeWidth                = [int]$LargeWidth
    largeHeight               = [int]$LargeHeight
    maxOperations             = [int]$MaxOperations
    maxSamples                = [int]$MaxSamples
}

$sysMeta = Get-SoakSystemMetadata
$viewerMeta = [ordered]@{
    exeName         = if ($ViewerExe) { [System.IO.Path]::GetFileName($ViewerExe) } else { $null }
    exePathRedacted = ConvertTo-SoakSafePath $ViewerExe
    exeSha256       = $null
    version         = $null
    cliVersion      = $null
    productVersion  = $null
    fileVersion     = $null
    architecture    = if ($sysMeta.is64BitProcess) { 'x64' } else { 'x86' }
}

function Complete-RefusedRun {
    param([string]$Reason, [string]$Detail, $ExtraData = $null)
    $nowUtc = [DateTime]::UtcNow.ToString('o', [Globalization.CultureInfo]::InvariantCulture)
    $runFiles = Initialize-SoakRunDirectory -RunDir $RunDir -RunId $runId -ViewerMeta $viewerMeta -Config $config -SystemMeta $sysMeta
    $evW = New-SoakJsonlWriter -Path $runFiles.EventsPath
    try {
        Write-SoakJsonlRecord -WriterHandle $evW -Record ([ordered]@{
            seq            = 1
            timestampUtc   = $nowUtc
            elapsedSeconds = 0.0
            type           = 'refused'
            severity       = 'error'
            detail         = ConvertTo-SoakScrubbedText $Detail
            data           = $ExtraData
        })
    } finally {
        Close-SoakJsonlWriter -WriterHandle $evW
    }
    $counts = [ordered]@{
        samples                = 0
        samplesWithUnavailable = 0
        operations             = 0
        operationsOk           = 0
        operationsFailed       = 0
        operationsTimedOut     = 0
        events                 = 1
        unresponsiveEvents     = 0
        viewerExits            = 0
    }
    [void](Write-SoakSummary -Path $runFiles.SummaryPath -RunId $runId -State 'refused' -Complete $false -StopReason $Reason -StartedUtc $nowUtc -EndedUtc $nowUtc -PlannedDurationSeconds ([double]$DurationSeconds) -ElapsedSeconds 0.0 -Counts $counts -ViewerVersion $viewerMeta.version -ViewerExitCode $null -Interrupted $false -CleanStop $true -Errors @($Detail))
    $tmpDir = Join-Path $RunDir 'cli-tmp'
    if (Test-Path -LiteralPath $tmpDir) { try { Remove-Item -LiteralPath $tmpDir -Recurse -Force -ErrorAction SilentlyContinue } catch { } }
    Write-SoakVerdict 2 "$Detail (runDir=$(ConvertTo-SoakSafePath $RunDir))"
    exit 2
}

# Preflight refusals before touching any viewer or generating corpus files.
if ([string]::IsNullOrWhiteSpace($ViewerExe) -or -not (Test-Path -LiteralPath $ViewerExe -PathType Leaf)) {
    Complete-RefusedRun -Reason 'viewer_exe_missing' -Detail "Viewer executable not found: $ViewerExe"
}
if (-not [Environment]::UserInteractive) {
    Complete-RefusedRun -Reason 'non_interactive_session' -Detail 'An interactive Windows desktop session is required to run the viewer.'
}
$existingViewers = @(Get-SoakExistingViewers)
if ($existingViewers.Count -gt 0) {
    $names = ($existingViewers | ForEach-Object { "$($_.processName):$($_.pid)" }) -join ', '
    Complete-RefusedRun -Reason 'viewer_already_running' -Detail "Refusing to start while a viewer is already running ($names). Close it first." -ExtraData ([ordered]@{ running = $existingViewers })
}

# Gather binary metadata without opening a window.
try {
    $vi = [System.Diagnostics.FileVersionInfo]::GetVersionInfo($ViewerExe)
    $viewerMeta.productVersion = $vi.ProductVersion
    $viewerMeta.fileVersion = $vi.FileVersion
    $viewerMeta.exeSha256 = Get-SoakFileSha256 -Path $ViewerExe
} catch { }

$cliTmpDir = Join-Path $RunDir 'cli-tmp'
[void][System.IO.Directory]::CreateDirectory($cliTmpDir)
$runFiles = Initialize-SoakRunDirectory -RunDir $RunDir -RunId $runId -ViewerMeta $viewerMeta -Config $config -SystemMeta $sysMeta

function Invoke-RealViewerCli {
    param(
        [string]$Operation,
        [string[]]$CliArgs,
        [int]$TimeoutSeconds,
        [string]$WorkingDirectory = $RunDir
    )
    $sw = [Diagnostics.Stopwatch]::StartNew()
    $exitCode = $null
    $timedOut = $false
    $stdoutText = ''
    $stderrText = ''
    $launchErr = $null
    $proc = $null
    try {
        $psi = New-Object System.Diagnostics.ProcessStartInfo
        $psi.FileName = $ViewerExe
        $psi.Arguments = Join-SoakCommandLine -Arguments $CliArgs
        $psi.WorkingDirectory = $WorkingDirectory
        $psi.UseShellExecute = $false
        $psi.CreateNoWindow = $true
        $psi.RedirectStandardOutput = $true
        $psi.RedirectStandardError = $true
        $psi.StandardOutputEncoding = $script:SoakUtf8NoBom
        $psi.StandardErrorEncoding = $script:SoakUtf8NoBom

        $proc = New-Object System.Diagnostics.Process
        $proc.StartInfo = $psi
        if (-not $proc.Start()) {
            $launchErr = 'process_start_failed'
        } else {
            $outTask = $proc.StandardOutput.ReadToEndAsync()
            $errTask = $proc.StandardError.ReadToEndAsync()
            $finished = $proc.WaitForExit($TimeoutSeconds * 1000)
            if ($finished) {
                $proc.WaitForExit()
                $exitCode = [int]$proc.ExitCode
                try { if ($outTask.Wait(2000)) { $stdoutText = $outTask.Result } } catch { }
                try { if ($errTask.Wait(2000)) { $stderrText = $errTask.Result } } catch { }
            } else {
                $timedOut = $true
                try { $proc.Kill() } catch { }
                try { $null = $proc.WaitForExit(3000) } catch { }
            }
        }
    } catch {
        $launchErr = $_.Exception.Message
    } finally {
        $sw.Stop()
        if ($null -ne $proc) { try { $proc.Dispose() } catch { } }
    }

    $parsed = Parse-SoakViewerJson -Text $stdoutText
    $jsonStatus = Get-SoakProp $parsed 'status' $null
    $dataObj = Get-SoakProp $parsed 'data' $null
    $reportedPid = Get-SoakProp $dataObj 'pid' $null
    $reportedReady = Get-SoakProp $dataObj 'ready' $null
    $reportedCount = Get-SoakProp $dataObj 'count' $null
    $reportedIndex = Get-SoakProp $dataObj 'index' $null
    $reportedKind = Get-SoakProp $dataObj 'kind' $null
    $reportedVersion = Get-SoakProp $dataObj 'version' $null
    $reportedCliVersion = Get-SoakProp $dataObj 'cliVersion' $null

    $ok = $false
    $errMsg = $null
    if ($launchErr) {
        $errMsg = "launch_error: $launchErr"
    } elseif ($timedOut) {
        $errMsg = "timeout_after_${TimeoutSeconds}s"
    } elseif ($exitCode -eq 0) {
        $ok = $true
        if (($Operation -eq 'status' -or $Operation -eq 'version') -and $null -eq $parsed) {
            $ok = $false
            $errMsg = 'json_parse_error'
        }
    } else {
        $errMsg = "cli_exit_$exitCode"
        if (-not [string]::IsNullOrWhiteSpace($stderrText)) {
            $errMsg = "$errMsg`: $($stderrText.Trim())"
        } elseif ($parsed -and (Get-SoakProp $parsed 'message' $null)) {
            $errMsg = "$errMsg`: $(Get-SoakProp $parsed 'message' '')"
        }
    }

    return [ordered]@{
        ok                 = $ok
        timedOut           = $timedOut
        exitCode           = $exitCode
        durationMs         = [Math]::Round($sw.Elapsed.TotalMilliseconds, 2)
        jsonStatus         = $jsonStatus
        reportedPid        = $reportedPid
        reportedReady      = $reportedReady
        reportedCount      = $reportedCount
        reportedIndex      = $reportedIndex
        reportedKind       = $reportedKind
        reportedVersion    = $reportedVersion
        reportedCliVersion = $reportedCliVersion
        error              = $errMsg
    }
}

# Query viewer version via oneshot CLI (starts no window).
$verRes = Invoke-RealViewerCli -Operation 'version' -CliArgs @('version', '--json') -TimeoutSeconds 10
if ($verRes.ok) {
    $viewerMeta.version = $verRes.reportedVersion
    $viewerMeta.cliVersion = $verRes.reportedCliVersion
} elseif (-not [string]::IsNullOrEmpty($viewerMeta.productVersion)) {
    $viewerMeta.version = $viewerMeta.productVersion
}
Write-SoakJsonAtomic -Path $runFiles.MetaPath -Object $runFiles.Meta

# Build disposable synthetic corpus inside the run directory.
$corpusDir = Join-Path $RunDir 'corpus'
$corpus = $null
try {
    $corpus = New-SoakCorpus -CorpusDir $corpusDir -RunDir $RunDir -FileCount $CorpusFileCount -Seed $Seed -LargeWidth $LargeWidth -LargeHeight $LargeHeight -IncludeVideo:$IncludeVideo
} catch {
    Complete-RefusedRun -Reason 'corpus_failed' -Detail "Failed to generate synthetic corpus: $($_.Exception.Message)"
}

$corpusPlan = [ordered]@{
    folders = @($corpus.Folders)
    files   = @($corpus.Files)
}

$stopwatch = [Diagnostics.Stopwatch]::StartNew()
$stopFilePath = Join-Path $RunDir 'stop.request'
$script:launchedProc = $null

$backend = [pscustomobject]@{
    GetUtcNow         = { [DateTime]::UtcNow }
    GetElapsedSeconds = { $stopwatch.Elapsed.TotalSeconds }
    SleepMs           = { param([int]$ms) if ($ms -gt 0) { Start-Sleep -Milliseconds $ms } }
    TestStopRequested = { [System.IO.File]::Exists($stopFilePath) }
    StartViewer       = {
        param([string]$InitialRelFolder)
        $targetPath = Join-Path $corpus.CorpusDir ($InitialRelFolder -replace '/', '\')
        $launchArgs = @($targetPath)
        if ($NoBack) { $launchArgs += '-NoBack' }

        $psi = New-Object System.Diagnostics.ProcessStartInfo
        $psi.FileName = $ViewerExe
        $psi.Arguments = Join-SoakCommandLine -Arguments $launchArgs
        $psi.WorkingDirectory = [System.IO.Path]::GetDirectoryName($ViewerExe)
        $psi.UseShellExecute = $false

        $prevLoadEnv = [Environment]::GetEnvironmentVariable('FMS_LOAD_SAMPLE_SECONDS', 'Process')
        try {
            if ($ViewerLoadSampleSeconds -gt 0) {
                $psi.EnvironmentVariables['FMS_LOAD_SAMPLE_SECONDS'] = [string]$ViewerLoadSampleSeconds
            } else {
                if ($psi.EnvironmentVariables.ContainsKey('FMS_LOAD_SAMPLE_SECONDS')) {
                    $null = $psi.EnvironmentVariables.Remove('FMS_LOAD_SAMPLE_SECONDS')
                }
            }
            $p = New-Object System.Diagnostics.Process
            $p.StartInfo = $psi
            if (-not $p.Start()) {
                $p.Dispose()
                return $null
            }
            # Pin handle immediately so ExitCode stays readable after exit.
            try { $null = $p.Handle } catch { }
            $startUtc = $null
            try { $startUtc = $p.StartTime.ToUniversalTime().ToString('o', [Globalization.CultureInfo]::InvariantCulture) } catch { $startUtc = [DateTime]::UtcNow.ToString('o', [Globalization.CultureInfo]::InvariantCulture) }
            $sessId = $null
            try { $sessId = [int]$p.SessionId } catch { }
            $script:launchedProc = $p
            return [ordered]@{
                pid          = [int]$p.Id
                startTimeUtc = $startUtc
                processName  = [string]$p.ProcessName
                sessionId    = $sessId
            }
        } finally {
            [Environment]::SetEnvironmentVariable('FMS_LOAD_SAMPLE_SECONDS', $prevLoadEnv, 'Process')
        }
    }
    InvokeCli         = {
        param([string]$OpName, [AllowNull()][string]$RelTarget, [string[]]$CliArgs, [int]$TimeoutSeconds)
        $resolvedArgs = New-Object System.Collections.Generic.List[string]
        foreach ($a in $CliArgs) {
            if ($OpName -eq 'open_folder' -or $OpName -eq 'open_file') {
                if ($null -ne $RelTarget -and $a -eq $RelTarget) {
                    $absTarget = Join-Path $corpus.CorpusDir ($RelTarget -replace '/', '\')
                    [void]$resolvedArgs.Add($absTarget)
                    continue
                }
            }
            [void]$resolvedArgs.Add([string]$a)
        }
        return (Invoke-RealViewerCli -Operation $OpName -CliArgs ($resolvedArgs.ToArray()) -TimeoutSeconds $TimeoutSeconds -WorkingDirectory $corpus.CorpusDir)
    }
    ReadProcess       = {
        param($Tracked)
        if ($null -eq $script:launchedProc) {
            return [ordered]@{ pid = [int]$Tracked.pid; processAlive = $false; pidMismatch = $false; exitCode = $null }
        }
        return (Get-SoakProcessReading -Process $script:launchedProc -ExpectedPid ([int]$Tracked.pid) -ExpectedStartTimeUtc ([string]$Tracked.startTimeUtc))
    }
    StopProcess       = {
        param($Tracked, [int]$TimeoutSeconds)
        $p = $script:launchedProc
        if ($null -eq $p) {
            return [ordered]@{ clean = $true; method = 'already_released'; exitCode = $null }
        }
        try {
            $p.Refresh()
            if ($p.HasExited) {
                $ec = $null
                try { $ec = [int]$p.ExitCode } catch { }
                return [ordered]@{ clean = $true; method = 'cli_quit'; exitCode = $ec }
            }

            # Verify StartTime before any window-close or kill signal.
            $actualStart = $null
            try { $actualStart = $p.StartTime.ToUniversalTime() } catch { }
            $expectedStart = $null
            try { $expectedStart = [DateTime]::Parse([string]$Tracked.startTimeUtc, [Globalization.CultureInfo]::InvariantCulture, [Globalization.DateTimeStyles]::RoundtripKind) } catch { }
            if ($null -ne $actualStart -and $null -ne $expectedStart -and [Math]::Abs(($actualStart - $expectedStart).TotalMilliseconds) -gt 5.0) {
                return [ordered]@{ clean = $false; method = 'pid_mismatch_skipped'; exitCode = $null }
            }

            $graceMs = [Math]::Min(5000, [Math]::Max(1000, $TimeoutSeconds * 1000))
            if ($p.WaitForExit($graceMs)) {
                $ec = $null
                try { $ec = [int]$p.ExitCode } catch { }
                return [ordered]@{ clean = $true; method = 'cli_quit'; exitCode = $ec }
            }

            try { $null = $p.CloseMainWindow() } catch { }
            if ($p.WaitForExit(3000)) {
                $ec = $null
                try { $ec = [int]$p.ExitCode } catch { }
                return [ordered]@{ clean = $true; method = 'close_main_window'; exitCode = $ec }
            }

            try { $p.Kill() } catch { }
            $null = $p.WaitForExit(5000)
            $ec = $null
            try { $ec = [int]$p.ExitCode } catch { }
            return [ordered]@{ clean = $false; method = 'forced_kill'; exitCode = $ec }
        } finally {
            try { $p.Dispose() } catch { }
            $script:launchedProc = $null
        }
    }
}

$loopResult = $null
try {
    $loopResult = Invoke-SoakLoop -RunDir $RunDir -RunFiles $runFiles -RunId $runId -Config $config -CorpusPlan $corpusPlan -ViewerVersion $viewerMeta.version -Backend $backend
} finally {
    if ($null -ne $script:launchedProc) {
        try { $script:launchedProc.Dispose() } catch { }
        $script:launchedProc = $null
    }
    if (Test-Path -LiteralPath $cliTmpDir) {
        try { Remove-Item -LiteralPath $cliTmpDir -Recurse -Force -ErrorAction SilentlyContinue } catch { }
    }
    if ($CleanupCorpus -and $null -ne $corpus) {
        try { [void](Remove-SoakCorpus -CorpusDir $corpus.CorpusDir) } catch { }
    }
}

$sum = $loopResult.Summary
$detail = "runId=$runId state=$($loopResult.State) complete=$($sum.complete) elapsed=$($sum.elapsedSeconds)s samples=$($sum.counts.samples) ops=$($sum.counts.operationsOk)/$($sum.counts.operations) unresp=$($sum.counts.unresponsiveEvents) exits=$($sum.counts.viewerExits) runDir=$(ConvertTo-SoakSafePath $RunDir)"
Write-SoakVerdict -Code $loopResult.ExitCode -Detail $detail
exit $loopResult.ExitCode
