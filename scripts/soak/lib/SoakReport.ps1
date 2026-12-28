<#
.SYNOPSIS
    Offline report parser, analyzer, and formatter for fms-soak-run/v1 directories (FMSWIN-1027).

.DESCRIPTION
    Compatible with Windows PowerShell 5.1 and PowerShell 7. Zero repository imports,
    so packaging (FMSWIN-1028) can bundle scripts/soak/ directly into a standalone ZIP.

    Consumes run-directory artifacts produced by Invoke-PortableSoak.ps1 (fms-soak-run/v1):
      - run-meta.json
      - run-summary.json (optional or unfinalized after runner crash)
      - corpus-manifest.json (optional)
      - samples.jsonl, operations.jsonl, events.jsonl (opened with FileShare.ReadWrite;
        truncated/malformed trailing lines are counted and skipped safely)

    Produces:
      - soak-report.md   (human-readable diagnostic report with explicit units and gaps)
      - soak-report.json (machine-readable fms-soak-report/v1 summary for comparison)

    Internal diagnostic schema: fms-soak-report/v1 (not a cross-product contract).
#>

Set-StrictMode -Version Latest

if (-not (Get-Command Get-SoakProp -ErrorAction SilentlyContinue)) {
    . (Join-Path $PSScriptRoot 'SoakCore.ps1')
}

$script:SoakReportSchemaVersion = 'fms-soak-report/v1'
$script:SoakReportGeneratorStamp = '26.12.21'

function ConvertTo-SoakReportSafeText {
    param([AllowNull()][string]$Text)
    if ($null -eq $Text -or $Text.Length -eq 0) { return '' }
    $t = ConvertTo-SoakScrubbedText -Text $Text
    # Redact Windows user directory names from other machines (e.g. C:\Users\Alice\ -> C:\Users\<USER>\).
    $t = [regex]::Replace(
        $t,
        '(?i)\b([A-Z]:\\Users\\)(?!<USER>(?:\\|$))([^\\/:*?"<>|\r\n]+)',
        '$1<USER>'
    )
    # Redact bearer / authorization / pwd / pass tokens that might appear in raw error text.
    $t = [regex]::Replace(
        $t,
        '(?i)\b(Bearer\s+)([A-Za-z0-9\-._~+/]+=*)',
        '$1<hidden>'
    )
    $t = [regex]::Replace(
        $t,
        '(?i)\b(Authorization\s*:\s*)([^\r\n,;]+)',
        '$1<hidden>'
    )
    $t = [regex]::Replace(
        $t,
        '(?i)\b(pwd|pass|api[-_]?secret)(\s*["'']?\s*[=:]\s*["'']?)([^\s"'',;}]+)',
        '$1$2<hidden>'
    )
    return $t
}

function ConvertTo-SoakReportSafePath {
    param([AllowNull()][string]$Path)
    if ([string]::IsNullOrWhiteSpace($Path)) { return $null }
    return (ConvertTo-SoakReportSafeText -Text $Path)
}

function Write-SoakTextAtomic {
    param(
        [Parameter(Mandatory = $true)][string]$Path,
        [Parameter(Mandatory = $true)][string]$Content
    )
    $dir = [System.IO.Path]::GetDirectoryName($Path)
    if (-not [string]::IsNullOrEmpty($dir) -and -not [System.IO.Directory]::Exists($dir)) {
        [void][System.IO.Directory]::CreateDirectory($dir)
    }
    $scrubbed = ConvertTo-SoakReportSafeText -Text $Content
    $tmp = "$Path.tmp.$([guid]::NewGuid().ToString('N').Substring(0, 8))"
    $fs = New-Object System.IO.FileStream($tmp, [System.IO.FileMode]::CreateNew, [System.IO.FileAccess]::Write, [System.IO.FileShare]::None)
    try {
        $bytes = $script:SoakUtf8NoBom.GetBytes($scrubbed)
        $fs.Write($bytes, 0, $bytes.Length)
        $fs.Flush($true)
    } finally {
        $fs.Dispose()
    }
    try {
        if ([System.IO.File]::Exists($Path)) {
            [System.IO.File]::Replace($tmp, $Path, $null)
        } else {
            [System.IO.File]::Move($tmp, $Path)
        }
    } catch {
        try {
            if ([System.IO.File]::Exists($Path)) { [System.IO.File]::Delete($Path) }
            [System.IO.File]::Move($tmp, $Path)
        } catch {
            try { if ([System.IO.File]::Exists($tmp)) { [System.IO.File]::Delete($tmp) } } catch { }
            throw
        }
    }
}

function Read-SoakJsonFileSafe {
    param([Parameter(Mandatory = $true)][string]$Path)
    if (-not [System.IO.File]::Exists($Path)) {
        return [pscustomobject]@{
            Present = $false
            Valid   = $false
            Data    = $null
            Error   = $null
        }
    }
    try {
        $fs = [System.IO.File]::Open($Path, [System.IO.FileMode]::Open, [System.IO.FileAccess]::Read, [System.IO.FileShare]::ReadWrite)
        $sr = New-Object System.IO.StreamReader($fs, $script:SoakUtf8NoBom)
        try {
            $raw = $sr.ReadToEnd()
        } finally {
            $sr.Dispose()
            $fs.Dispose()
        }
        $clean = $raw.Trim([char]0xFEFF, [char]0x20, [char]0x09, [char]0x0D, [char]0x0A)
        if ([string]::IsNullOrWhiteSpace($clean)) {
            return [pscustomobject]@{ Present = $true; Valid = $false; Data = $null; Error = 'empty_json_file' }
        }
        $obj = $clean | ConvertFrom-Json -ErrorAction Stop
        return [pscustomobject]@{ Present = $true; Valid = $true; Data = $obj; Error = $null }
    } catch {
        return [pscustomobject]@{
            Present = $true
            Valid   = $false
            Data    = $null
            Error   = ConvertTo-SoakReportSafeText -Text $_.Exception.Message
        }
    }
}

function Read-SoakJsonlFileSafe {
    param([Parameter(Mandatory = $true)][string]$Path)
    $records = New-Object System.Collections.Generic.List[object]
    $badLines = New-Object System.Collections.Generic.List[int]
    if (-not [System.IO.File]::Exists($Path)) {
        return [pscustomobject]@{
            Present        = $false
            Records        = @()
            TotalLines     = 0
            MalformedCount = 0
            MalformedLines = @()
        }
    }
    $lineNo = 0
    $malformed = 0
    $fs = [System.IO.File]::Open($Path, [System.IO.FileMode]::Open, [System.IO.FileAccess]::Read, [System.IO.FileShare]::ReadWrite)
    $sr = New-Object System.IO.StreamReader($fs, $script:SoakUtf8NoBom)
    try {
        while (-not $sr.EndOfStream) {
            $line = $sr.ReadLine()
            $lineNo++
            if ([string]::IsNullOrWhiteSpace($line)) { continue }
            $clean = $line.Trim([char]0xFEFF, [char]0x20, [char]0x09)
            try {
                $obj = $clean | ConvertFrom-Json -ErrorAction Stop
                if ($null -ne $obj) { [void]$records.Add($obj) }
            } catch {
                $malformed++
                if ($badLines.Count -lt 20) { [void]$badLines.Add($lineNo) }
            }
        }
    } finally {
        $sr.Dispose()
        $fs.Dispose()
    }
    return [pscustomobject]@{
        Present        = $true
        Records        = @($records.ToArray())
        TotalLines     = $lineNo
        MalformedCount = $malformed
        MalformedLines = @($badLines.ToArray())
    }
}

function Read-SoakRunDirectory {
    param([Parameter(Mandatory = $true)][string]$RunDir)
    if ([string]::IsNullOrWhiteSpace($RunDir) -or -not [System.IO.Directory]::Exists($RunDir)) {
        throw "Run directory not found: $(ConvertTo-SoakReportSafePath $RunDir)"
    }
    $fullRunDir = [System.IO.Path]::GetFullPath($RunDir)
    $meta = Read-SoakJsonFileSafe -Path (Join-Path $fullRunDir 'run-meta.json')
    $summary = Read-SoakJsonFileSafe -Path (Join-Path $fullRunDir 'run-summary.json')
    $corpus = Read-SoakJsonFileSafe -Path (Join-Path $fullRunDir 'corpus-manifest.json')
    $samples = Read-SoakJsonlFileSafe -Path (Join-Path $fullRunDir 'samples.jsonl')
    $operations = Read-SoakJsonlFileSafe -Path (Join-Path $fullRunDir 'operations.jsonl')
    $events = Read-SoakJsonlFileSafe -Path (Join-Path $fullRunDir 'events.jsonl')

    if (-not $meta.Present -and -not $summary.Present -and -not $samples.Present -and -not $operations.Present -and -not $events.Present) {
        throw "Directory does not contain fms-soak-run/v1 artifacts: $(ConvertTo-SoakReportSafePath $fullRunDir)"
    }

    return [pscustomobject]@{
        RunDir     = $fullRunDir
        Meta       = $meta
        Summary    = $summary
        Corpus     = $corpus
        Samples    = $samples
        Operations = $operations
        Events     = $events
    }
}

function Format-SoakDurationHms {
    param([AllowNull()]$Seconds)
    if ($null -eq $Seconds) { return 'unavailable' }
    $s = [double]$Seconds
    if ($s -lt 0.0) { $s = 0.0 }
    $ts = [TimeSpan]::FromSeconds($s)
    $totalHours = [int][Math]::Floor($ts.TotalHours)
    return ('{0:D2}:{1:D2}:{2:D2}' -f $totalHours, $ts.Minutes, $ts.Seconds)
}

function Format-SoakExitCodeHex {
    param([AllowNull()]$ExitCode)
    if ($null -eq $ExitCode) { return $null }
    try {
        $i = [int]$ExitCode
        if ($i -eq 0) { return '0x00000000' }
        $bytes = [BitConverter]::GetBytes($i)
        $u = [BitConverter]::ToUInt32($bytes, 0)
        return ('0x{0:X8}' -f $u)
    } catch {
        return $null
    }
}

function Get-SoakPercentileValue {
    param(
        [double[]]$SortedValues,
        [double]$Percentile
    )
    if ($null -eq $SortedValues -or $SortedValues.Count -eq 0) { return $null }
    if ($SortedValues.Count -eq 1) { return [double]$SortedValues[0] }
    $pos = ($SortedValues.Count - 1) * ($Percentile / 100.0)
    $lo = [int][Math]::Floor($pos)
    $hi = [int][Math]::Ceiling($pos)
    if ($lo -eq $hi) { return [double]$SortedValues[$lo] }
    $frac = $pos - $lo
    return ([double]$SortedValues[$lo] + ($frac * ([double]$SortedValues[$hi] - [double]$SortedValues[$lo])))
}

function Get-SoakNumericLatencyStats {
    param([double[]]$Values = @())
    if ($null -eq $Values -or $Values.Count -eq 0) {
        return [ordered]@{
            count  = 0
            minMs  = $null
            meanMs = $null
            p50Ms  = $null
            p95Ms  = $null
            maxMs  = $null
            unit   = 'ms'
        }
    }
    $sorted = [double[]]($Values | Sort-Object)
    $sum = 0.0
    foreach ($v in $sorted) { $sum += [double]$v }
    return [ordered]@{
        count  = $sorted.Count
        minMs  = [Math]::Round([double]$sorted[0], 2)
        meanMs = [Math]::Round(($sum / $sorted.Count), 2)
        p50Ms  = [Math]::Round((Get-SoakPercentileValue -SortedValues $sorted -Percentile 50.0), 2)
        p95Ms  = [Math]::Round((Get-SoakPercentileValue -SortedValues $sorted -Percentile 95.0), 2)
        maxMs  = [Math]::Round([double]$sorted[$sorted.Count - 1], 2)
        unit   = 'ms'
    }
}

function Get-SoakLinearSlopePerHour {
    param(
        [double[]]$ElapsedSeconds,
        [double[]]$Values
    )
    if ($null -eq $ElapsedSeconds -or $null -eq $Values) { return $null }
    if ($ElapsedSeconds.Count -lt 2 -or $ElapsedSeconds.Count -ne $Values.Count) { return $null }

    $n = $ElapsedSeconds.Count
    $sumX = 0.0
    $sumY = 0.0
    for ($i = 0; $i -lt $n; $i++) {
        $sumX += ($ElapsedSeconds[$i] / 3600.0)
        $sumY += $Values[$i]
    }
    $meanX = $sumX / $n
    $meanY = $sumY / $n

    $num = 0.0
    $den = 0.0
    for ($i = 0; $i -lt $n; $i++) {
        $dx = ($ElapsedSeconds[$i] / 3600.0) - $meanX
        $dy = $Values[$i] - $meanY
        $num += ($dx * $dy)
        $den += ($dx * $dx)
    }
    if ($den -le 1e-12) { return $null }
    return ($num / $den)
}

function Get-SoakMetricSummary {
    param(
        [Parameter(Mandatory = $true)][AllowEmptyCollection()][object[]]$AliveSamples,
        [Parameter(Mandatory = $true)][string]$Field,
        [Parameter(Mandatory = $true)][string]$Unit,
        [Parameter(Mandatory = $true)][string]$DisplayUnit,
        [double]$Divisor = 1.0,
        [int]$RawDecimals = 2,
        [int]$DisplayDecimals = 2
    )
    $validPoints = New-Object System.Collections.Generic.List[object]
    $steadyPoints = New-Object System.Collections.Generic.List[object]
    $missing = 0

    foreach ($s in $AliveSamples) {
        $rawVal = Get-SoakProp $s $Field $null
        $el = Get-SoakProp $s 'elapsedSeconds' $null
        if ($null -eq $rawVal -or $null -eq $el) {
            $missing++
            continue
        }
        $pt = [pscustomobject]@{
            Val     = [double]$rawVal
            Elapsed = [double]$el
            Ts      = [string](Get-SoakProp $s 'timestampUtc' '')
            Phase   = [string](Get-SoakProp $s 'phase' '')
        }
        [void]$validPoints.Add($pt)
        if ($pt.Phase -eq 'active' -or $pt.Phase -eq 'idle') {
            [void]$steadyPoints.Add($pt)
        }
    }

    $validCount = $validPoints.Count
    $insufficient = ($validCount -lt 2)

    if ($validCount -eq 0) {
        return [ordered]@{
            field               = $Field
            unit                = $Unit
            displayUnit         = $DisplayUnit
            divisor             = $Divisor
            validCount          = 0
            missingCount        = $missing
            insufficientData    = $true
            min                 = $null
            max                 = $null
            maxAtElapsedSeconds = $null
            maxAtTimestampUtc   = $null
            mean                = $null
            first               = $null
            last                = $null
            netChange           = $null
            slopePerHour        = $null
            minDisplay          = $null
            maxDisplay          = $null
            meanDisplay         = $null
            firstDisplay        = $null
            lastDisplay         = $null
            netChangeDisplay    = $null
            slopeDisplayPerHour = $null
            steadyState         = [ordered]@{
                validCount          = 0
                insufficientData    = $true
                first               = $null
                last                = $null
                netChange           = $null
                slopePerHour        = $null
                firstDisplay        = $null
                lastDisplay         = $null
                netChangeDisplay    = $null
                slopeDisplayPerHour = $null
            }
        }
    }

    $minPt = $validPoints[0]
    $maxPt = $validPoints[0]
    $sum = 0.0
    $xArr = New-Object double[] $validCount
    $yArr = New-Object double[] $validCount
    for ($i = 0; $i -lt $validCount; $i++) {
        $p = $validPoints[$i]
        $sum += $p.Val
        if ($p.Val -lt $minPt.Val) { $minPt = $p }
        if ($p.Val -gt $maxPt.Val) { $maxPt = $p }
        $xArr[$i] = $p.Elapsed
        $yArr[$i] = $p.Val
    }

    $firstVal = $validPoints[0].Val
    $lastVal = $validPoints[$validCount - 1].Val
    $meanVal = $sum / $validCount
    $netVal = if ($validCount -ge 2) { $lastVal - $firstVal } else { $null }
    $slopeVal = Get-SoakLinearSlopePerHour -ElapsedSeconds $xArr -Values $yArr

    # Steady-state (active + idle phases only, excluding starting warmup and stopping).
    $stCount = $steadyPoints.Count
    $stInsufficient = ($stCount -lt 2)
    $stFirst = if ($stCount -ge 1) { $steadyPoints[0].Val } else { $null }
    $stLast = if ($stCount -ge 1) { $steadyPoints[$stCount - 1].Val } else { $null }
    $stNet = if ($stCount -ge 2) { $stLast - $stFirst } else { $null }
    $stSlope = $null
    if ($stCount -ge 2) {
        $sx = New-Object double[] $stCount
        $sy = New-Object double[] $stCount
        for ($i = 0; $i -lt $stCount; $i++) {
            $sx[$i] = $steadyPoints[$i].Elapsed
            $sy[$i] = $steadyPoints[$i].Val
        }
        $stSlope = Get-SoakLinearSlopePerHour -ElapsedSeconds $sx -Values $sy
    }

    return [ordered]@{
        field               = $Field
        unit                = $Unit
        displayUnit         = $DisplayUnit
        divisor             = $Divisor
        validCount          = $validCount
        missingCount        = $missing
        insufficientData    = $insufficient
        min                 = [Math]::Round($minPt.Val, $RawDecimals)
        max                 = [Math]::Round($maxPt.Val, $RawDecimals)
        maxAtElapsedSeconds = [Math]::Round($maxPt.Elapsed, 3)
        maxAtTimestampUtc   = $maxPt.Ts
        mean                = [Math]::Round($meanVal, $RawDecimals)
        first               = [Math]::Round($firstVal, $RawDecimals)
        last                = [Math]::Round($lastVal, $RawDecimals)
        netChange           = $(if ($null -ne $netVal) { [Math]::Round($netVal, $RawDecimals) } else { $null })
        slopePerHour        = $(if ($null -ne $slopeVal) { [Math]::Round($slopeVal, $RawDecimals) } else { $null })
        minDisplay          = [Math]::Round(($minPt.Val / $Divisor), $DisplayDecimals)
        maxDisplay          = [Math]::Round(($maxPt.Val / $Divisor), $DisplayDecimals)
        meanDisplay         = [Math]::Round(($meanVal / $Divisor), $DisplayDecimals)
        firstDisplay        = [Math]::Round(($firstVal / $Divisor), $DisplayDecimals)
        lastDisplay         = [Math]::Round(($lastVal / $Divisor), $DisplayDecimals)
        netChangeDisplay    = $(if ($null -ne $netVal) { [Math]::Round(($netVal / $Divisor), $DisplayDecimals) } else { $null })
        slopeDisplayPerHour = $(if ($null -ne $slopeVal) { [Math]::Round(($slopeVal / $Divisor), $DisplayDecimals) } else { $null })
        steadyState         = [ordered]@{
            validCount          = $stCount
            insufficientData    = $stInsufficient
            first               = $(if ($null -ne $stFirst) { [Math]::Round($stFirst, $RawDecimals) } else { $null })
            last                = $(if ($null -ne $stLast) { [Math]::Round($stLast, $RawDecimals) } else { $null })
            netChange           = $(if ($null -ne $stNet) { [Math]::Round($stNet, $RawDecimals) } else { $null })
            slopePerHour        = $(if ($null -ne $stSlope) { [Math]::Round($stSlope, $RawDecimals) } else { $null })
            firstDisplay        = $(if ($null -ne $stFirst) { [Math]::Round(($stFirst / $Divisor), $DisplayDecimals) } else { $null })
            lastDisplay         = $(if ($null -ne $stLast) { [Math]::Round(($stLast / $Divisor), $DisplayDecimals) } else { $null })
            netChangeDisplay    = $(if ($null -ne $stNet) { [Math]::Round(($stNet / $Divisor), $DisplayDecimals) } else { $null })
            slopeDisplayPerHour = $(if ($null -ne $stSlope) { [Math]::Round(($stSlope / $Divisor), $DisplayDecimals) } else { $null })
        }
    }
}

function Build-SoakComparisonBlock {
    param(
        [Parameter(Mandatory = $true)]$CurrentReport,
        [Parameter(Mandatory = $true)][string]$BaselinePath
    )
    $parsed = Read-SoakJsonFileSafe -Path $BaselinePath
    if (-not $parsed.Present) {
        throw "Baseline report not found: $(ConvertTo-SoakReportSafePath $BaselinePath)"
    }
    if (-not $parsed.Valid) {
        throw "Baseline report is invalid JSON: $($parsed.Error)"
    }
    $base = $parsed.Data
    $bSchema = Get-SoakProp $base 'schema' $null
    if ($bSchema -ne $script:SoakReportSchemaVersion) {
        throw "Unsupported baseline report schema '$bSchema' (expected '$script:SoakReportSchemaVersion')."
    }

    $bRun = Get-SoakProp $base 'run' $null
    $bViewer = Get-SoakProp $base 'viewer' $null
    $bSys = Get-SoakProp $base 'system' $null
    $bCfg = Get-SoakProp $base 'config' $null
    $bAssess = Get-SoakProp $base 'assessment' $null
    $bCov = Get-SoakProp $base 'coverage' $null
    $bOps = Get-SoakProp $base 'operations' $null
    $bRes = Get-SoakProp $base 'resources' $null

    $diffs = New-Object System.Collections.Generic.List[string]
    $curArch = Get-SoakProp $CurrentReport.viewer 'architecture' $null
    $baseArch = Get-SoakProp $bViewer 'architecture' $null
    if ($curArch -ne $baseArch) { [void]$diffs.Add("viewer.architecture: baseline=$baseArch vs current=$curArch") }

    $curHost = Get-SoakProp $CurrentReport.system 'hostTag' $null
    $baseHost = Get-SoakProp $bSys 'hostTag' $null
    if ($curHost -ne $baseHost) { [void]$diffs.Add("system.hostTag: baseline=$baseHost vs current=$curHost (different host)") }

    if ($null -ne $CurrentReport.config -and $null -ne $bCfg) {
        foreach ($key in @('durationSeconds', 'sampleIntervalSeconds', 'activePeriodSeconds', 'idlePeriodSeconds', 'operationPauseMs', 'noBack', 'includeVideo', 'corpusFileCount', 'seed')) {
            $cv = Get-SoakProp $CurrentReport.config $key $null
            $bv = Get-SoakProp $bCfg $key $null
            if ([string]$cv -ne [string]$bv) {
                [void]$diffs.Add("config.${key}: baseline=$bv vs current=$cv")
            }
        }
    } elseif ($null -eq $CurrentReport.config -or $null -eq $bCfg) {
        [void]$diffs.Add('config unavailable on one or both runs')
    }

    function Get-Delta($cur, $prev, [int]$dec = 2) {
        if ($null -eq $cur -or $null -eq $prev) { return $null }
        return [Math]::Round(([double]$cur - [double]$prev), $dec)
    }

    $cPriv = Get-SoakProp $CurrentReport.resources 'privateBytes' $null
    $bPriv = Get-SoakProp $bRes 'privateBytes' $null
    $cWs = Get-SoakProp $CurrentReport.resources 'workingSetBytes' $null
    $bWs = Get-SoakProp $bRes 'workingSetBytes' $null
    $cHnd = Get-SoakProp $CurrentReport.resources 'handleCount' $null
    $bHnd = Get-SoakProp $bRes 'handleCount' $null
    $cGdi = Get-SoakProp $CurrentReport.resources 'gdiObjects' $null
    $bGdi = Get-SoakProp $bRes 'gdiObjects' $null
    $cCpu = Get-SoakProp $CurrentReport.resources 'cpuPercentMachine' $null
    $bCpu = Get-SoakProp $bRes 'cpuPercentMachine' $null

    $cOverallOps = Get-SoakProp $CurrentReport.operations 'overallLatency' $null
    $bOverallOps = Get-SoakProp $bOps 'overallLatency' $null

    return [ordered]@{
        baselinePathRedacted       = ConvertTo-SoakReportSafePath -Path $BaselinePath
        baselineRunId              = Get-SoakProp $bRun 'runId' $null
        baselineViewerVersion      = Get-SoakProp $bViewer 'version' $null
        baselineViewerSha256       = Get-SoakProp $bViewer 'exeSha256' $null
        baselineStatus             = Get-SoakProp $bAssess 'status' $null
        baselineElapsedSeconds     = Get-SoakProp $bCov 'elapsedSeconds' $null
        baselineOperationsTotal    = Get-SoakProp $bOps 'total' $null
        baselineOperationsFailed   = Get-SoakProp $bOps 'failed' $null
        baselineOpP95Ms            = Get-SoakProp $bOverallOps 'p95Ms' $null
        baselinePrivateMaxMiB      = Get-SoakProp $bPriv 'maxDisplay' $null
        baselinePrivateSlopeMiBPerH = Get-SoakProp (Get-SoakProp $bPriv 'steadyState' $null) 'slopeDisplayPerHour' $null
        baselineWorkingSetMaxMiB   = Get-SoakProp $bWs 'maxDisplay' $null
        baselineHandleMax          = Get-SoakProp $bHnd 'max' $null
        baselineGdiMax             = Get-SoakProp $bGdi 'max' $null
        baselineCpuMeanPercent     = Get-SoakProp $bCpu 'mean' $null
        configDifferences          = @($diffs.ToArray())
        deltas                     = [ordered]@{
            elapsedSeconds              = Get-Delta $CurrentReport.coverage.elapsedSeconds (Get-SoakProp $bCov 'elapsedSeconds' $null) 3
            operationsTotal             = Get-Delta $CurrentReport.operations.total (Get-SoakProp $bOps 'total' $null) 0
            operationsFailed            = Get-Delta $CurrentReport.operations.failed (Get-SoakProp $bOps 'failed' $null) 0
            opP95Ms                     = Get-Delta (Get-SoakProp $cOverallOps 'p95Ms' $null) (Get-SoakProp $bOverallOps 'p95Ms' $null) 2
            privateMaxMiB               = Get-Delta (Get-SoakProp $cPriv 'maxDisplay' $null) (Get-SoakProp $bPriv 'maxDisplay' $null) 2
            privateSteadySlopeMiBPerHour = Get-Delta (Get-SoakProp (Get-SoakProp $cPriv 'steadyState' $null) 'slopeDisplayPerHour' $null) (Get-SoakProp (Get-SoakProp $bPriv 'steadyState' $null) 'slopeDisplayPerHour' $null) 2
            workingSetMaxMiB            = Get-Delta (Get-SoakProp $cWs 'maxDisplay' $null) (Get-SoakProp $bWs 'maxDisplay' $null) 2
            handleMax                   = Get-Delta (Get-SoakProp $cHnd 'max' $null) (Get-SoakProp $bHnd 'max' $null) 0
            gdiMax                      = Get-Delta (Get-SoakProp $cGdi 'max' $null) (Get-SoakProp $bGdi 'max' $null) 0
            cpuMeanPercent              = Get-Delta (Get-SoakProp $cCpu 'mean' $null) (Get-SoakProp $bCpu 'mean' $null) 2
        }
    }
}

function Build-SoakReportModel {
    param(
        [Parameter(Mandatory = $true)]$RawRun,
        [string]$BaselineReportPath = '',
        [DateTime]$GeneratedUtc = [DateTime]::UtcNow
    )

    $metaObj = $RawRun.Meta.Data
    $sumObj = $RawRun.Summary.Data
    $corpObj = $RawRun.Corpus.Data
    $samples = @($RawRun.Samples.Records | Sort-Object { [int](Get-SoakProp $_ 'seq' 0) })
    $ops = @($RawRun.Operations.Records | Sort-Object { [int](Get-SoakProp $_ 'seq' 0) })
    $events = @($RawRun.Events.Records | Sort-Object { [int](Get-SoakProp $_ 'seq' 0) })

    $warnings = New-Object System.Collections.Generic.List[string]
    if (-not $RawRun.Meta.Present) {
        [void]$warnings.Add('run-meta.json is missing; build version, host tag, and run parameters could not be fully verified.')
    } elseif (-not $RawRun.Meta.Valid) {
        [void]$warnings.Add("run-meta.json could not be parsed ($($RawRun.Meta.Error)).")
    }
    if (-not $RawRun.Corpus.Present) {
        [void]$warnings.Add('corpus-manifest.json is absent (expected if run was refused before corpus creation or interrupted early).')
    } elseif (-not $RawRun.Corpus.Valid) {
        [void]$warnings.Add("corpus-manifest.json could not be parsed ($($RawRun.Corpus.Error)).")
    }
    if ($RawRun.Samples.MalformedCount -gt 0) {
        [void]$warnings.Add("samples.jsonl had $($RawRun.Samples.MalformedCount) malformed/truncated line(s) (lines: $($RawRun.Samples.MalformedLines -join ', ')); those lines were skipped.")
    }
    if ($RawRun.Operations.MalformedCount -gt 0) {
        [void]$warnings.Add("operations.jsonl had $($RawRun.Operations.MalformedCount) malformed/truncated line(s) (lines: $($RawRun.Operations.MalformedLines -join ', ')); those lines were skipped.")
    }
    if ($RawRun.Events.MalformedCount -gt 0) {
        [void]$warnings.Add("events.jsonl had $($RawRun.Events.MalformedCount) malformed/truncated line(s) (lines: $($RawRun.Events.MalformedLines -join ', ')); those lines were skipped.")
    }

    # Extract core metadata with safe fallbacks.
    $runId = Get-SoakProp $metaObj 'runId' (Get-SoakProp $sumObj 'runId' 'unknown')
    $createdUtc = Get-SoakProp $metaObj 'createdUtc' $null
    $runnerStamp = Get-SoakProp $metaObj 'runnerStamp' $null
    $viewerObj = Get-SoakProp $metaObj 'viewer' $null
    $configObj = Get-SoakProp $metaObj 'config' $null
    $sysObj = Get-SoakProp $metaObj 'system' $null
    $trackedObj = Get-SoakProp $metaObj 'trackedProcess' $null

    $viewerVersion = Get-SoakProp $viewerObj 'version' (Get-SoakProp $sumObj 'viewerVersion' $null)
    $viewerBlock = [ordered]@{
        exeName         = Get-SoakProp $viewerObj 'exeName' $null
        exePathRedacted = ConvertTo-SoakReportSafePath -Path (Get-SoakProp $viewerObj 'exePathRedacted' $null)
        exeSha256       = Get-SoakProp $viewerObj 'exeSha256' $null
        version         = $viewerVersion
        cliVersion      = Get-SoakProp $viewerObj 'cliVersion' $null
        productVersion  = Get-SoakProp $viewerObj 'productVersion' $null
        fileVersion     = Get-SoakProp $viewerObj 'fileVersion' $null
        architecture    = Get-SoakProp $viewerObj 'architecture' $null
    }

    $totalMemBytes = Get-SoakProp $sysObj 'totalPhysicalMemoryBytes' $null
    $totalMemGiB = if ($null -ne $totalMemBytes) { [Math]::Round(([double]$totalMemBytes / 1073741824.0), 2) } else { $null }
    $systemBlock = [ordered]@{
        hostTag                  = Get-SoakProp $sysObj 'hostTag' $null
        osCaption                = ConvertTo-SoakReportSafeText -Text (Get-SoakProp $sysObj 'osCaption' $null)
        osBuild                  = Get-SoakProp $sysObj 'osBuild' $null
        osVersion                = Get-SoakProp $sysObj 'osVersion' $null
        is64BitOs                = Get-SoakProp $sysObj 'is64BitOs' $null
        is64BitProcess           = Get-SoakProp $sysObj 'is64BitProcess' $null
        processorCount           = Get-SoakProp $sysObj 'processorCount' $null
        totalPhysicalMemoryBytes = $totalMemBytes
        totalPhysicalMemoryGiB   = $totalMemGiB
        powerShellVersion        = Get-SoakProp $sysObj 'powerShellVersion' $null
        powerShellEdition        = Get-SoakProp $sysObj 'powerShellEdition' $null
        culture                  = Get-SoakProp $sysObj 'culture' $null
        isInteractive            = Get-SoakProp $sysObj 'isInteractive' $null
    }

    $corpusVideo = Get-SoakProp $corpObj 'video' $null
    $rawCorpusFolders = if ($corpObj) { Get-SoakProp $corpObj 'folders' $null } else { $null }
    $corpusBlock = [ordered]@{
        present     = $RawRun.Corpus.Valid
        fileCount   = Get-SoakProp $corpObj 'fileCount' $null
        totalBytes  = Get-SoakProp $corpObj 'totalBytes' $null
        folders     = @($(if ($null -ne $rawCorpusFolders) { @($rawCorpusFolders) } else { @() }))
        videoStatus = Get-SoakProp $corpusVideo 'status' $null
        videoReason = ConvertTo-SoakReportSafeText -Text (Get-SoakProp $corpusVideo 'reason' $null)
    }

    # Reconstruct timing and summary state.
    $sumState = Get-SoakProp $sumObj 'state' $null
    $reconstructed = $false
    if (-not $RawRun.Summary.Present -or -not $RawRun.Summary.Valid) {
        $reconstructed = $true
        $effectiveState = 'incomplete_missing_summary'
        $stopReason = if ($RawRun.Summary.Present) { 'summary_corrupt' } else { 'summary_missing' }
        $complete = $false
        $interrupted = $true
        $cleanStop = $false
        [void]$warnings.Add('run-summary.json is missing or corrupt; summary metrics were reconstructed from partial JSONL streams.')
    } elseif ($sumState -eq 'running') {
        $reconstructed = $true
        $effectiveState = 'incomplete_unfinalized'
        $stopReason = 'runner_terminated_before_summary'
        $complete = $false
        $interrupted = $true
        $cleanStop = $false
        [void]$warnings.Add('run-summary.json still has state="running" (runner exited or was killed before finalizing); treating run as incomplete partial data.')
    } else {
        $effectiveState = [string]$sumState
        $stopReason = Get-SoakProp $sumObj 'stopReason' $null
        $complete = [bool](Get-SoakProp $sumObj 'complete' $false)
        $interrupted = [bool](Get-SoakProp $sumObj 'interrupted' $false)
        $cleanStop = [bool](Get-SoakProp $sumObj 'cleanStop' $false)
    }

    $plannedDuration = Get-SoakProp $sumObj 'plannedDurationSeconds' (Get-SoakProp $configObj 'durationSeconds' $null)
    $maxObservedElapsed = 0.0
    foreach ($rec in $samples) {
        $e = Get-SoakProp $rec 'elapsedSeconds' $null
        if ($null -ne $e -and [double]$e -gt $maxObservedElapsed) { $maxObservedElapsed = [double]$e }
    }
    foreach ($rec in $ops) {
        $e = Get-SoakProp $rec 'elapsedSeconds' $null
        if ($null -ne $e -and [double]$e -gt $maxObservedElapsed) { $maxObservedElapsed = [double]$e }
    }
    foreach ($rec in $events) {
        $e = Get-SoakProp $rec 'elapsedSeconds' $null
        if ($null -ne $e -and [double]$e -gt $maxObservedElapsed) { $maxObservedElapsed = [double]$e }
    }

    $elapsedSeconds = if (-not $reconstructed -and $null -ne (Get-SoakProp $sumObj 'elapsedSeconds' $null)) {
        [double](Get-SoakProp $sumObj 'elapsedSeconds' 0.0)
    } else {
        [Math]::Round($maxObservedElapsed, 3)
    }

    $startedUtc = Get-SoakProp $sumObj 'startedUtc' $createdUtc
    if (-not $startedUtc -and $events.Count -gt 0) { $startedUtc = Get-SoakProp $events[0] 'timestampUtc' $null }
    $endedUtc = if (-not $reconstructed) { Get-SoakProp $sumObj 'endedUtc' $null } else { $null }
    if (-not $endedUtc) {
        $lastTs = $null
        if ($events.Count -gt 0) { $lastTs = Get-SoakProp $events[$events.Count - 1] 'timestampUtc' $null }
        elseif ($samples.Count -gt 0) { $lastTs = Get-SoakProp $samples[$samples.Count - 1] 'timestampUtc' $null }
        elseif ($ops.Count -gt 0) { $lastTs = Get-SoakProp $ops[$ops.Count - 1] 'timestampUtc' $null }
        $endedUtc = $lastTs
    }

    $coveragePercent = $null
    if ($null -ne $plannedDuration -and [double]$plannedDuration -gt 0.0) {
        $pct = (100.0 * $elapsedSeconds) / [double]$plannedDuration
        if ($pct -gt 100.0) { $pct = 100.0 }
        $coveragePercent = [Math]::Round($pct, 2)
    }

    # Sampling coverage, gaps, and unavailable counts.
    $sampleIntervalCfg = Get-SoakProp $configObj 'sampleIntervalSeconds' $null
    $gapThreshold = $null
    if ($null -ne $sampleIntervalCfg -and [double]$sampleIntervalCfg -gt 0.0) {
        $gapThreshold = [Math]::Round([Math]::Max(2.0 * [double]$sampleIntervalCfg, [double]$sampleIntervalCfg + 2.0), 3)
    }

    $aliveSamples = New-Object System.Collections.Generic.List[object]
    $exitedSamples = 0
    $phaseSampleCounts = [ordered]@{ starting = 0; active = 0; idle = 0; stopping = 0; other = 0 }
    $unavailableCounts = [ordered]@{
        responding          = 0
        windowHandlePresent = 0
        cpuTotalSeconds     = 0
        cpuDeltaSeconds     = 0
        cpuPercentMachine   = 0
        wallDeltaSeconds    = 0
        privateBytes        = 0
        workingSetBytes     = 0
        peakWorkingSetBytes = 0
        pagedMemoryBytes    = 0
        handleCount         = 0
        threadCount         = 0
        gdiObjects          = 0
        userObjects         = 0
    }
    $samplesWithAnyUnavailable = 0
    $statusProbeLatencies = New-Object System.Collections.Generic.List[double]
    $statusProbeOkCount = 0
    $statusProbeFailCount = 0

    foreach ($s in $samples) {
        $ph = [string](Get-SoakProp $s 'phase' 'other')
        if ($phaseSampleCounts.Contains($ph)) { $phaseSampleCounts[$ph]++ } else { $phaseSampleCounts['other']++ }

        $alive = [bool](Get-SoakProp $s 'processAlive' $false)
        if ($alive) { [void]$aliveSamples.Add($s) } else { $exitedSamples++ }

        $rawUnavail = Get-SoakProp $s 'unavailable' $null
        $unavailList = @(if ($null -ne $rawUnavail) { @($rawUnavail) } else { @() })
        $sampleHadUnavail = ($unavailList.Count -gt 0)
        if ($sampleHadUnavail) { $samplesWithAnyUnavailable++ }
        foreach ($field in @($unavailableCounts.Keys)) {
            $val = Get-SoakProp $s $field $null
            if ($null -eq $val -or ($unavailList -contains $field)) {
                $unavailableCounts[$field]++
            }
        }

        $spOk = Get-SoakProp $s 'statusProbeOk' $null
        if ($null -ne $spOk) {
            if ([bool]$spOk) { $statusProbeOkCount++ } else { $statusProbeFailCount++ }
            $spMs = Get-SoakProp $s 'statusProbeLatencyMs' $null
            if ($null -ne $spMs) { [void]$statusProbeLatencies.Add([double]$spMs) }
        }
    }

    $intervals = New-Object System.Collections.Generic.List[double]
    $gaps = New-Object System.Collections.Generic.List[object]
    $totalGapCount = 0
    for ($i = 1; $i -lt $samples.Count; $i++) {
        $prevS = $samples[$i - 1]
        $currS = $samples[$i]
        $ePrev = Get-SoakProp $prevS 'elapsedSeconds' $null
        $eCurr = Get-SoakProp $currS 'elapsedSeconds' $null
        if ($null -eq $ePrev -or $null -eq $eCurr) { continue }
        $dt = [double]$eCurr - [double]$ePrev
        if ($dt -lt 0.0) { $dt = 0.0 }
        [void]$intervals.Add($dt)
        if ($null -ne $gapThreshold -and $dt -gt $gapThreshold) {
            $totalGapCount++
            if ($gaps.Count -lt 50) {
                $missed = if ([double]$sampleIntervalCfg -gt 0.0) { [Math]::Max(1, [int][Math]::Floor(($dt / [double]$sampleIntervalCfg) - 0.5)) } else { $null }
                [void]$gaps.Add([ordered]@{
                    fromSeq             = Get-SoakProp $prevS 'seq' $null
                    toSeq               = Get-SoakProp $currS 'seq' $null
                    fromTimestampUtc    = Get-SoakProp $prevS 'timestampUtc' $null
                    toTimestampUtc      = Get-SoakProp $currS 'timestampUtc' $null
                    fromElapsedSeconds  = [Math]::Round([double]$ePrev, 3)
                    toElapsedSeconds    = [Math]::Round([double]$eCurr, 3)
                    gapSeconds          = [Math]::Round($dt, 3)
                    missedApproxSamples = $missed
                })
            }
        }
    }

    $intervalSummary = [ordered]@{
        minGapSeconds    = $null
        medianGapSeconds = $null
        meanGapSeconds   = $null
        maxGapSeconds    = $null
    }
    if ($intervals.Count -gt 0) {
        $sortedIntervals = [double[]]($intervals.ToArray() | Sort-Object)
        $iSum = 0.0
        foreach ($x in $sortedIntervals) { $iSum += $x }
        $intervalSummary.minGapSeconds = [Math]::Round($sortedIntervals[0], 3)
        $intervalSummary.medianGapSeconds = [Math]::Round((Get-SoakPercentileValue -SortedValues $sortedIntervals -Percentile 50.0), 3)
        $intervalSummary.meanGapSeconds = [Math]::Round(($iSum / $sortedIntervals.Count), 3)
        $intervalSummary.maxGapSeconds = [Math]::Round($sortedIntervals[$sortedIntervals.Count - 1], 3)
    }

    $expectedSampleCount = $null
    if ($null -ne $sampleIntervalCfg -and [double]$sampleIntervalCfg -gt 0.0 -and $elapsedSeconds -gt 0.0) {
        $expectedSampleCount = [int][Math]::Floor($elapsedSeconds / [double]$sampleIntervalCfg) + 1
    }

    if ($totalGapCount -gt 0) {
        [void]$warnings.Add("Detected $totalGapCount sample gap(s) exceeding ${gapThreshold}s (max observed interval: $($intervalSummary.maxGapSeconds)s).")
    }

    # Operations breakdown.
    $opsTotal = $ops.Count
    $opsOk = 0
    $opsFailed = 0
    $opsTimedOut = 0
    $allOpLatencies = New-Object System.Collections.Generic.List[double]
    $opsByTypeMap = [ordered]@{}
    $opsByPhaseMap = [ordered]@{}
    foreach ($phName in @('starting', 'active', 'idle', 'stopping')) {
        $opsByPhaseMap[$phName] = [ordered]@{ count = 0; ok = 0; failed = 0; timedOut = 0 }
    }

    $errorGroupMap = [ordered]@{}
    function Add-SoakErrorObservation {
        param([string]$Message, [string]$Source, $ElapsedSec)
        $clean = ConvertTo-SoakReportSafeText -Text $Message
        if ([string]::IsNullOrWhiteSpace($clean)) { return }
        if (-not $errorGroupMap.Contains($clean)) {
            $errorGroupMap[$clean] = [ordered]@{
                error               = $clean
                count               = 0
                sources             = New-Object System.Collections.Generic.List[string]
                firstElapsedSeconds = $ElapsedSec
                lastElapsedSeconds  = $ElapsedSec
            }
        }
        $entry = $errorGroupMap[$clean]
        $entry.count++
        if (-not ($entry.sources -contains $Source)) { [void]$entry.sources.Add($Source) }
        if ($null -ne $ElapsedSec) {
            if ($null -eq $entry.firstElapsedSeconds -or [double]$ElapsedSec -lt [double]$entry.firstElapsedSeconds) { $entry.firstElapsedSeconds = $ElapsedSec }
            if ($null -eq $entry.lastElapsedSeconds -or [double]$ElapsedSec -gt [double]$entry.lastElapsedSeconds) { $entry.lastElapsedSeconds = $ElapsedSec }
        }
    }

    foreach ($op in $ops) {
        $opName = [string](Get-SoakProp $op 'operation' 'unknown')
        $opPhase = [string](Get-SoakProp $op 'phase' 'other')
        $isOk = [bool](Get-SoakProp $op 'ok' $false)
        $isTimeout = [bool](Get-SoakProp $op 'timedOut' $false)
        $durMs = Get-SoakProp $op 'durationMs' $null
        $opElapsed = Get-SoakProp $op 'elapsedSeconds' $null

        if ($isOk) { $opsOk++ } else { $opsFailed++ }
        if ($isTimeout) { $opsTimedOut++ }
        if ($null -ne $durMs) { [void]$allOpLatencies.Add([double]$durMs) }

        if (-not $opsByTypeMap.Contains($opName)) {
            $opsByTypeMap[$opName] = [pscustomobject]@{
                Operation = $opName
                Count     = 0
                Ok        = 0
                Failed    = 0
                TimedOut  = 0
                Latencies = New-Object System.Collections.Generic.List[double]
            }
        }
        $tBucket = $opsByTypeMap[$opName]
        $tBucket.Count++
        if ($isOk) { $tBucket.Ok++ } else { $tBucket.Failed++ }
        if ($isTimeout) { $tBucket.TimedOut++ }
        if ($null -ne $durMs) { [void]$tBucket.Latencies.Add([double]$durMs) }

        if (-not $opsByPhaseMap.Contains($opPhase)) {
            $opsByPhaseMap[$opPhase] = [ordered]@{ count = 0; ok = 0; failed = 0; timedOut = 0 }
        }
        $pBucket = $opsByPhaseMap[$opPhase]
        $pBucket.count++
        if ($isOk) { $pBucket.ok++ } else { $pBucket.failed++ }
        if ($isTimeout) { $pBucket.timedOut++ }

        if (-not $isOk) {
            $errText = Get-SoakProp $op 'error' $null
            if ([string]::IsNullOrWhiteSpace($errText)) {
                $ec = Get-SoakProp $op 'exitCode' $null
                $errText = if ($isTimeout) { "${opName}: timeout" } elseif ($null -ne $ec) { "${opName}: cli_exit_$ec" } else { "${opName}: failed" }
            } else {
                $errText = "${opName}: $errText"
            }
            Add-SoakErrorObservation -Message $errText -Source 'operation' -ElapsedSec $opElapsed
        }
    }

    $opsByTypeOut = New-Object System.Collections.Generic.List[object]
    foreach ($k in @($opsByTypeMap.Keys)) {
        $b = $opsByTypeMap[$k]
        $lat = Get-SoakNumericLatencyStats -Values ($b.Latencies.ToArray())
        $failRate = if ($b.Count -gt 0) { [Math]::Round((100.0 * $b.Failed) / $b.Count, 2) } else { $null }
        [void]$opsByTypeOut.Add([ordered]@{
            operation          = $b.Operation
            count              = $b.Count
            ok                 = $b.Ok
            failed             = $b.Failed
            timedOut           = $b.TimedOut
            failureRatePercent = $failRate
            minMs              = $lat.minMs
            meanMs             = $lat.meanMs
            p50Ms              = $lat.p50Ms
            p95Ms              = $lat.p95Ms
            maxMs              = $lat.maxMs
            unit               = 'ms'
        })
    }

    $overallLat = Get-SoakNumericLatencyStats -Values ($allOpLatencies.ToArray())
    $spLat = Get-SoakNumericLatencyStats -Values ($statusProbeLatencies.ToArray())
    $overallFailRate = if ($opsTotal -gt 0) { [Math]::Round((100.0 * $opsFailed) / $opsTotal, 2) } else { $null }
    $throughputPerMin = if ($opsTotal -gt 0 -and $elapsedSeconds -gt 0.0) { [Math]::Round(($opsTotal * 60.0) / $elapsedSeconds, 2) } else { $null }

    # Events, crashes, timeouts, unresponsiveness.
    $viewerExitsFromEvents = 0
    $viewerExitCode = Get-SoakProp $sumObj 'viewerExitCode' $null
    $pidMismatchCount = 0
    $unresponsiveDetectedCount = 0
    $unresponsiveRecoveredCount = 0
    $forcedStopsCount = 0
    $runnerErrorCount = 0
    $criticalTimeline = New-Object System.Collections.Generic.List[object]
    $criticalTypes = @(
        'refused', 'viewer_launched', 'viewer_ready', 'unresponsive_detected',
        'unresponsive_recovered', 'pid_mismatch', 'viewer_exited', 'interrupted',
        'stop_forced', 'runner_error', 'run_finished'
    )

    foreach ($ev in $events) {
        $evType = [string](Get-SoakProp $ev 'type' '')
        $evSev = [string](Get-SoakProp $ev 'severity' 'info')
        $evDetail = ConvertTo-SoakReportSafeText -Text ([string](Get-SoakProp $ev 'detail' ''))
        $evElapsed = Get-SoakProp $ev 'elapsedSeconds' $null
        $evData = Get-SoakProp $ev 'data' $null

        switch ($evType) {
            'viewer_exited' {
                $viewerExitsFromEvents++
                if ($null -eq $viewerExitCode) { $viewerExitCode = Get-SoakProp $evData 'exitCode' $null }
                Add-SoakErrorObservation -Message $evDetail -Source 'event' -ElapsedSec $evElapsed
            }
            'pid_mismatch' {
                $pidMismatchCount++
                Add-SoakErrorObservation -Message $evDetail -Source 'event' -ElapsedSec $evElapsed
            }
            'unresponsive_detected' {
                $unresponsiveDetectedCount++
                Add-SoakErrorObservation -Message $evDetail -Source 'event' -ElapsedSec $evElapsed
            }
            'unresponsive_recovered' { $unresponsiveRecoveredCount++ }
            'stop_forced' {
                $forcedStopsCount++
                Add-SoakErrorObservation -Message $evDetail -Source 'event' -ElapsedSec $evElapsed
            }
            'runner_error' {
                $runnerErrorCount++
                Add-SoakErrorObservation -Message $evDetail -Source 'event' -ElapsedSec $evElapsed
            }
            'refused' {
                Add-SoakErrorObservation -Message $evDetail -Source 'event' -ElapsedSec $evElapsed
            }
        }

        if (($criticalTypes -contains $evType) -or $evSev -eq 'error') {
            if ($criticalTimeline.Count -lt 100) {
                [void]$criticalTimeline.Add([ordered]@{
                    seq            = Get-SoakProp $ev 'seq' $null
                    timestampUtc   = Get-SoakProp $ev 'timestampUtc' $null
                    elapsedSeconds = $evElapsed
                    type           = $evType
                    severity       = $evSev
                    detail         = $evDetail
                })
            }
        }
    }

    if ($null -eq $viewerExitCode) {
        foreach ($s in $samples) {
            $ec = Get-SoakProp $s 'exitCode' $null
            if ($null -ne $ec) { $viewerExitCode = $ec }
        }
    }

    $sumCounts = Get-SoakProp $sumObj 'counts' $null
    $sumViewerExits = [int](Get-SoakProp $sumCounts 'viewerExits' 0)
    $viewerExitsCount = [Math]::Max($viewerExitsFromEvents, $sumViewerExits)
    $sumUnresp = [int](Get-SoakProp $sumCounts 'unresponsiveEvents' 0)
    $unresponsiveEventsCount = [Math]::Max($unresponsiveDetectedCount, $sumUnresp)

    $rawSumErrors = Get-SoakProp $sumObj 'errors' $null
    $sumErrors = @(if ($null -ne $rawSumErrors) { @($rawSumErrors) } else { @() })
    foreach ($se in $sumErrors) {
        Add-SoakErrorObservation -Message ([string]$se) -Source 'summary' -ElapsedSec $null
    }

    $errorGroupsOut = New-Object System.Collections.Generic.List[object]
    foreach ($ek in @($errorGroupMap.Keys)) {
        $eg = $errorGroupMap[$ek]
        [void]$errorGroupsOut.Add([ordered]@{
            error               = $eg.error
            count               = $eg.count
            sources             = @($eg.sources.ToArray())
            firstElapsedSeconds = $eg.firstElapsedSeconds
            lastElapsedSeconds  = $eg.lastElapsedSeconds
        })
    }

    # Resource peaks and trends (alive samples only).
    $aliveArr = @($aliveSamples.ToArray())
    $resourcesBlock = [ordered]@{
        aliveSampleCount    = $aliveArr.Count
        privateBytes        = Get-SoakMetricSummary -AliveSamples $aliveArr -Field 'privateBytes'        -Unit 'bytes'   -DisplayUnit 'MiB'     -Divisor 1048576.0 -RawDecimals 0 -DisplayDecimals 2
        workingSetBytes     = Get-SoakMetricSummary -AliveSamples $aliveArr -Field 'workingSetBytes'     -Unit 'bytes'   -DisplayUnit 'MiB'     -Divisor 1048576.0 -RawDecimals 0 -DisplayDecimals 2
        peakWorkingSetBytes = Get-SoakMetricSummary -AliveSamples $aliveArr -Field 'peakWorkingSetBytes' -Unit 'bytes'   -DisplayUnit 'MiB'     -Divisor 1048576.0 -RawDecimals 0 -DisplayDecimals 2
        pagedMemoryBytes    = Get-SoakMetricSummary -AliveSamples $aliveArr -Field 'pagedMemoryBytes'    -Unit 'bytes'   -DisplayUnit 'MiB'     -Divisor 1048576.0 -RawDecimals 0 -DisplayDecimals 2
        handleCount         = Get-SoakMetricSummary -AliveSamples $aliveArr -Field 'handleCount'         -Unit 'handles' -DisplayUnit 'handles' -Divisor 1.0       -RawDecimals 1 -DisplayDecimals 1
        threadCount         = Get-SoakMetricSummary -AliveSamples $aliveArr -Field 'threadCount'         -Unit 'threads' -DisplayUnit 'threads' -Divisor 1.0       -RawDecimals 1 -DisplayDecimals 1
        gdiObjects          = Get-SoakMetricSummary -AliveSamples $aliveArr -Field 'gdiObjects'          -Unit 'objects' -DisplayUnit 'objects' -Divisor 1.0       -RawDecimals 1 -DisplayDecimals 1
        userObjects         = Get-SoakMetricSummary -AliveSamples $aliveArr -Field 'userObjects'         -Unit 'objects' -DisplayUnit 'objects' -Divisor 1.0       -RawDecimals 1 -DisplayDecimals 1
        cpuPercentMachine   = Get-SoakMetricSummary -AliveSamples $aliveArr -Field 'cpuPercentMachine'   -Unit '%'       -DisplayUnit '%'       -Divisor 1.0       -RawDecimals 2 -DisplayDecimals 2
        cpuTotalSeconds     = Get-SoakMetricSummary -AliveSamples $aliveArr -Field 'cpuTotalSeconds'     -Unit 's'       -DisplayUnit 's'       -Divisor 1.0       -RawDecimals 3 -DisplayDecimals 3
    }

    # Explicit completeness, sufficiency, and non-overclaiming assessment.
    $insufficientReasons = New-Object System.Collections.Generic.List[string]
    if (-not $RawRun.Meta.Valid) { [void]$insufficientReasons.Add('missing_or_invalid_run_meta') }
    if ($samples.Count -lt 2) { [void]$insufficientReasons.Add('fewer_than_2_samples') }
    if ($aliveArr.Count -lt 2) { [void]$insufficientReasons.Add('fewer_than_2_alive_samples') }
    if ($opsTotal -eq 0) { [void]$insufficientReasons.Add('zero_operations_recorded') }

    $hasFailure = (
        $viewerExitsCount -gt 0 -or
        $pidMismatchCount -gt 0 -or
        $unresponsiveEventsCount -gt 0 -or
        $opsFailed -gt 0 -or
        $runnerErrorCount -gt 0 -or
        ($effectiveState -in @('viewer_exited', 'unresponsive_stopped', 'failed')) -or
        (-not $reconstructed -and $effectiveState -ne 'refused' -and -not $cleanStop)
    )

    $assessmentStatus = 'completed_no_observed_failures'
    $dataSufficiency = 'sufficient'
    if ($effectiveState -eq 'refused') {
        $assessmentStatus = 'refused'
        $dataSufficiency = 'insufficient'
    } elseif ($hasFailure) {
        $assessmentStatus = 'fail'
        $dataSufficiency = if ($samples.Count -lt 2 -or $opsTotal -eq 0) { 'insufficient' } elseif (-not $complete) { 'partial' } else { 'sufficient' }
    } elseif ($samples.Count -lt 2 -or $aliveArr.Count -lt 2 -or $opsTotal -eq 0 -or -not $RawRun.Meta.Valid) {
        $assessmentStatus = 'insufficient_data'
        $dataSufficiency = 'insufficient'
    } elseif (-not $complete -or $interrupted -or $reconstructed) {
        $assessmentStatus = 'incomplete'
        $dataSufficiency = 'partial'
    }

    if ($assessmentStatus -eq 'insufficient_data') {
        [void]$warnings.Add("Insufficient data for trend analysis ($($insufficientReasons -join ', ')).")
    } elseif ($assessmentStatus -eq 'incomplete') {
        [void]$warnings.Add("Run did not complete its planned duration (state=$effectiveState, stopReason=$stopReason); partial evidence only.")
    }

    if ($complete -and $elapsedSeconds -lt 300.0) {
        [void]$warnings.Add("Elapsed duration was ${elapsedSeconds}s (< 300s); treat as a short smoke run rather than multi-hour endurance proof.")
    }

    $fullPlannedCompleted = ($complete -and -not $interrupted -and -not $reconstructed -and $assessmentStatus -eq 'completed_no_observed_failures')

    $notes = New-Object System.Collections.Generic.List[string]
    [void]$notes.Add('No unmeasured pass/fail resource or latency thresholds are claimed; inspect peaks, steady-state slopes, gaps, and baseline deltas directly.')
    if (-not $fullPlannedCompleted) {
        [void]$notes.Add('This run is NOT a successful full run; partial or failed evidence is reported without claiming stability.')
    }
    if ($null -eq $resourcesBlock.gdiObjects.max -or $null -eq $resourcesBlock.userObjects.max) {
        [void]$notes.Add('GDI/USER object counts were unavailable on all samples and are reported as unavailable/null rather than zero.')
    }

    $report = [ordered]@{
        schema         = $script:SoakReportSchemaVersion
        generatedUtc   = $GeneratedUtc.ToUniversalTime().ToString('o', [Globalization.CultureInfo]::InvariantCulture)
        generatorStamp = $script:SoakReportGeneratorStamp
        run            = [ordered]@{
            runId               = $runId
            runDirRedacted      = ConvertTo-SoakReportSafePath -Path $RawRun.RunDir
            createdUtc          = $createdUtc
            startedUtc          = $startedUtc
            endedUtc            = $endedUtc
            runnerStamp         = $runnerStamp
            trackedPid          = Get-SoakProp $trackedObj 'pid' $null
            trackedProcessName  = Get-SoakProp $trackedObj 'processName' $null
            trackedStartTimeUtc = Get-SoakProp $trackedObj 'startTimeUtc' $null
            launchMode          = Get-SoakProp $trackedObj 'launchMode' $null
        }
        viewer         = $viewerBlock
        system         = $systemBlock
        config         = $configObj
        corpus         = $corpusBlock
        assessment     = [ordered]@{
            status                  = $assessmentStatus
            complete                = $complete
            fullPlannedRunCompleted = $fullPlannedCompleted
            dataSufficiency         = $dataSufficiency
            insufficientReasons     = @($insufficientReasons.ToArray())
            effectiveState          = $effectiveState
            stopReason              = $stopReason
            interrupted             = $interrupted
            cleanStop               = $cleanStop
            reconstructedSummary    = $reconstructed
            thresholdsEvaluated     = $false
            claimPolicy             = 'No unmeasured pass/fail resource or latency thresholds are claimed. Compare repeated runs using the run, viewer, config, and resource slope fields.'
            warnings                = @($warnings.ToArray())
            notes                   = @($notes.ToArray())
        }
        coverage       = [ordered]@{
            plannedDurationSeconds = $plannedDuration
            elapsedSeconds         = $elapsedSeconds
            elapsedFormatted       = Format-SoakDurationHms -Seconds $elapsedSeconds
            coveragePercent        = $coveragePercent
            phaseSampleCounts      = $phaseSampleCounts
            sampling               = [ordered]@{
                sampleCount                     = $samples.Count
                aliveSampleCount                = $aliveArr.Count
                exitedSampleCount               = $exitedSamples
                expectedSampleCount             = $expectedSampleCount
                sampleIntervalConfiguredSeconds = $sampleIntervalCfg
                gapThresholdSeconds             = $gapThreshold
                observedIntervals               = $intervalSummary
                gapCount                        = $totalGapCount
                gaps                            = @($gaps.ToArray())
                samplesWithAnyUnavailable       = $samplesWithAnyUnavailable
                unavailableFieldCounts          = $unavailableCounts
            }
            malformedLines         = [ordered]@{
                samples    = $RawRun.Samples.MalformedCount
                operations = $RawRun.Operations.MalformedCount
                events     = $RawRun.Events.MalformedCount
            }
        }
        operations     = [ordered]@{
            total                  = $opsTotal
            ok                     = $opsOk
            failed                 = $opsFailed
            timedOut               = $opsTimedOut
            failureRatePercent     = $overallFailRate
            throughputOpsPerMinute = $throughputPerMin
            overallLatency         = $overallLat
            byType                 = @($opsByTypeOut.ToArray())
            byPhase                = $opsByPhaseMap
            statusProbe            = [ordered]@{
                count   = ($statusProbeOkCount + $statusProbeFailCount)
                ok      = $statusProbeOkCount
                failed  = $statusProbeFailCount
                latency = $spLat
            }
        }
        failures       = [ordered]@{
            viewerExits               = $viewerExitsCount
            viewerExitCode            = $viewerExitCode
            viewerExitCodeHex         = Format-SoakExitCodeHex -ExitCode $viewerExitCode
            pidMismatchCount          = $pidMismatchCount
            unresponsiveEvents        = $unresponsiveEventsCount
            unresponsiveRecoveredCount = $unresponsiveRecoveredCount
            forcedStops               = $forcedStopsCount
            runnerErrors              = $runnerErrorCount
            summaryErrorCount         = $sumErrors.Count
            errorGroups               = @($errorGroupsOut.ToArray())
            criticalTimeline          = @($criticalTimeline.ToArray())
        }
        resources      = $resourcesBlock
        comparison     = $null
    }

    if (-not [string]::IsNullOrWhiteSpace($BaselineReportPath)) {
        $report.comparison = Build-SoakComparisonBlock -CurrentReport $report -BaselinePath $BaselineReportPath
    }

    return $report
}

function Format-SoakMdVal {
    param($Value, [string]$Suffix = '')
    if ($null -eq $Value -or ([string]$Value -eq '')) { return 'unavailable' }
    return "$Value$Suffix"
}

function Format-SoakMdSigned {
    param($Value, [string]$Suffix = '')
    if ($null -eq $Value) { return 'unavailable' }
    $d = [double]$Value
    $sign = if ($d -gt 0.0) { '+' } else { '' }
    return "$sign$d$Suffix"
}

function Format-SoakReportMarkdown {
    param([Parameter(Mandatory = $true)]$Report)

    $sb = New-Object System.Text.StringBuilder
    $a = $Report.assessment
    $r = $Report.run
    $v = $Report.viewer
    $s = $Report.system
    $cov = $Report.coverage
    $ops = $Report.operations
    $fail = $Report.failures
    $res = $Report.resources

    [void]$sb.AppendLine('# Portable Viewer Soak Report')
    [void]$sb.AppendLine('')
    [void]$sb.AppendLine("> Generated: $($Report.generatedUtc) | Schema: $($Report.schema) | Run ID: $($r.runId)")
    [void]$sb.AppendLine('')
    [void]$sb.AppendLine('## 1. Assessment & Completeness')
    [void]$sb.AppendLine('')
    [void]$sb.AppendLine('| Field | Value |')
    [void]$sb.AppendLine('| --- | --- |')
    [void]$sb.AppendLine("| Assessment status | ``$($a.status)`` |")
    [void]$sb.AppendLine("| Full planned run completed | $($a.fullPlannedRunCompleted) (complete=$($a.complete), interrupted=$($a.interrupted), cleanStop=$($a.cleanStop)) |")
    [void]$sb.AppendLine("| Data sufficiency | ``$($a.dataSufficiency)`` |")
    [void]$sb.AppendLine("| Effective state / stop reason | ``$($a.effectiveState)`` / ``$(Format-SoakMdVal $a.stopReason)`` |")
    [void]$sb.AppendLine("| Thresholds evaluated | $($a.thresholdsEvaluated) - $($a.claimPolicy) |")
    [void]$sb.AppendLine('')

    if ($a.warnings.Count -gt 0) {
        [void]$sb.AppendLine('### Data warnings & gaps')
        [void]$sb.AppendLine('')
        foreach ($w in $a.warnings) {
            [void]$sb.AppendLine("- $w")
        }
        [void]$sb.AppendLine('')
    }

    if ($a.notes.Count -gt 0) {
        [void]$sb.AppendLine('### Notes')
        [void]$sb.AppendLine('')
        foreach ($n in $a.notes) {
            [void]$sb.AppendLine("- $n")
        }
        [void]$sb.AppendLine('')
    }

    [void]$sb.AppendLine('## 2. Run, Version & Environment (Comparison Key)')
    [void]$sb.AppendLine('')
    [void]$sb.AppendLine('| Item | Value |')
    [void]$sb.AppendLine('| --- | --- |')
    [void]$sb.AppendLine("| Run ID | $($r.runId) |")
    [void]$sb.AppendLine("| Run directory (redacted) | $(Format-SoakMdVal $r.runDirRedacted) |")
    [void]$sb.AppendLine("| Started / Ended UTC | $(Format-SoakMdVal $r.startedUtc) -> $(Format-SoakMdVal $r.endedUtc) |")
    [void]$sb.AppendLine("| Viewer executable | $(Format-SoakMdVal $v.exeName) ($(Format-SoakMdVal $v.architecture)) |")
    [void]$sb.AppendLine("| Viewer version / CLI version | $(Format-SoakMdVal $v.version) / $(Format-SoakMdVal $v.cliVersion) |")
    [void]$sb.AppendLine("| File / Product version | $(Format-SoakMdVal $v.fileVersion) / $(Format-SoakMdVal $v.productVersion) |")
    [void]$sb.AppendLine("| Viewer SHA-256 | $(Format-SoakMdVal $v.exeSha256) |")
    [void]$sb.AppendLine("| Host tag (hashed) | $(Format-SoakMdVal $s.hostTag) |")
    [void]$sb.AppendLine("| OS / Build | $(Format-SoakMdVal $s.osCaption) / $(Format-SoakMdVal $s.osBuild) |")
    [void]$sb.AppendLine("| CPU cores / Total RAM | $(Format-SoakMdVal $s.processorCount) / $(Format-SoakMdVal $s.totalPhysicalMemoryGiB ' GiB') |")
    [void]$sb.AppendLine("| PowerShell | $(Format-SoakMdVal $s.powerShellVersion) ($(Format-SoakMdVal $s.powerShellEdition)) |")
    [void]$sb.AppendLine("| Corpus | files=$(Format-SoakMdVal $Report.corpus.fileCount), bytes=$(Format-SoakMdVal $Report.corpus.totalBytes), video=$(Format-SoakMdVal $Report.corpus.videoStatus) |")
    [void]$sb.AppendLine('')

    if ($null -ne $Report.config) {
        [void]$sb.AppendLine('### Run parameters')
        [void]$sb.AppendLine('')
        [void]$sb.AppendLine('| Parameter | Value |')
        [void]$sb.AppendLine('| --- | --- |')
        if ($Report.config -is [System.Collections.IDictionary]) {
            foreach ($ck in @($Report.config.Keys)) {
                [void]$sb.AppendLine("| $ck | $($Report.config[$ck]) |")
            }
        } else {
            foreach ($prop in $Report.config.PSObject.Properties) {
                [void]$sb.AppendLine("| $($prop.Name) | $($prop.Value) |")
            }
        }
        [void]$sb.AppendLine('')
    }

    [void]$sb.AppendLine('## 3. Duration & Sampling Coverage')
    [void]$sb.AppendLine('')
    [void]$sb.AppendLine('| Metric | Value |')
    [void]$sb.AppendLine('| --- | --- |')
    [void]$sb.AppendLine("| Planned duration | $(Format-SoakMdVal $cov.plannedDurationSeconds ' s') |")
    [void]$sb.AppendLine("| Observed elapsed | $($cov.elapsedSeconds) s ($($cov.elapsedFormatted)) |")
    [void]$sb.AppendLine("| Duration coverage | $(Format-SoakMdVal $cov.coveragePercent ' %') |")
    [void]$sb.AppendLine("| Samples recorded (alive / exited) | $($cov.sampling.sampleCount) ($($cov.sampling.aliveSampleCount) / $($cov.sampling.exitedSampleCount)) |")
    [void]$sb.AppendLine("| Expected samples (approx) | $(Format-SoakMdVal $cov.sampling.expectedSampleCount) (interval $(Format-SoakMdVal $cov.sampling.sampleIntervalConfiguredSeconds ' s')) |")
    [void]$sb.AppendLine("| Observed sample interval (min / med / mean / max) | $(Format-SoakMdVal $cov.sampling.observedIntervals.minGapSeconds ' s') / $(Format-SoakMdVal $cov.sampling.observedIntervals.medianGapSeconds ' s') / $(Format-SoakMdVal $cov.sampling.observedIntervals.meanGapSeconds ' s') / $(Format-SoakMdVal $cov.sampling.observedIntervals.maxGapSeconds ' s') |")
    [void]$sb.AppendLine("| Sample gaps (> $(Format-SoakMdVal $cov.sampling.gapThresholdSeconds ' s')) | $($cov.sampling.gapCount) |")
    [void]$sb.AppendLine("| Phase sample counts | starting=$($cov.phaseSampleCounts.starting), active=$($cov.phaseSampleCounts.active), idle=$($cov.phaseSampleCounts.idle), stopping=$($cov.phaseSampleCounts.stopping) |")
    [void]$sb.AppendLine("| Malformed JSONL lines skipped | samples=$($cov.malformedLines.samples), operations=$($cov.malformedLines.operations), events=$($cov.malformedLines.events) |")
    [void]$sb.AppendLine('')

    if ($cov.sampling.gaps.Count -gt 0) {
        [void]$sb.AppendLine('### Detected sample gaps')
        [void]$sb.AppendLine('')
        [void]$sb.AppendLine('| Seq range | Elapsed window (s) | Gap (s) | Approx missed samples | Window UTC |')
        [void]$sb.AppendLine('| --- | --- | --- | --- | --- |')
        foreach ($g in $cov.sampling.gaps) {
            [void]$sb.AppendLine("| $($g.fromSeq) -> $($g.toSeq) | $($g.fromElapsedSeconds) -> $($g.toElapsedSeconds) | $($g.gapSeconds) | $(Format-SoakMdVal $g.missedApproxSamples) | $($g.fromTimestampUtc) -> $($g.toTimestampUtc) |")
        }
        [void]$sb.AppendLine('')
    }

    $unavailRows = New-Object System.Collections.Generic.List[string]
    foreach ($uk in @($cov.sampling.unavailableFieldCounts.Keys)) {
        $uCnt = [int]$cov.sampling.unavailableFieldCounts[$uk]
        if ($uCnt -gt 0) {
            [void]$unavailRows.Add("| $uk | $uCnt / $($cov.sampling.sampleCount) |")
        }
    }
    if ($unavailRows.Count -gt 0) {
        [void]$sb.AppendLine('### Unavailable metric counts across samples')
        [void]$sb.AppendLine('')
        [void]$sb.AppendLine('| Metric field | Unavailable samples |')
        [void]$sb.AppendLine('| --- | --- |')
        foreach ($ur in $unavailRows) { [void]$sb.AppendLine($ur) }
        [void]$sb.AppendLine('')
    }

    [void]$sb.AppendLine('## 4. Operations & Latencies')
    [void]$sb.AppendLine('')
    [void]$sb.AppendLine('| Metric | Value |')
    [void]$sb.AppendLine('| --- | --- |')
    [void]$sb.AppendLine("| Total operations | $($ops.total) (ok=$($ops.ok), failed=$($ops.failed), timedOut=$($ops.timedOut)) |")
    [void]$sb.AppendLine("| Failure rate | $(Format-SoakMdVal $ops.failureRatePercent ' %') |")
    [void]$sb.AppendLine("| Overall throughput | $(Format-SoakMdVal $ops.throughputOpsPerMinute ' ops/min') |")
    [void]$sb.AppendLine("| Overall latency (min / p50 / p95 / max) | $(Format-SoakMdVal $ops.overallLatency.minMs ' ms') / $(Format-SoakMdVal $ops.overallLatency.p50Ms ' ms') / $(Format-SoakMdVal $ops.overallLatency.p95Ms ' ms') / $(Format-SoakMdVal $ops.overallLatency.maxMs ' ms') |")
    [void]$sb.AppendLine("| Sample status probes (ok / failed / p95) | $($ops.statusProbe.ok) / $($ops.statusProbe.failed) / $(Format-SoakMdVal $ops.statusProbe.latency.p95Ms ' ms') |")
    [void]$sb.AppendLine('')

    if ($ops.byType.Count -gt 0) {
        [void]$sb.AppendLine('| Operation | Count | OK | Failed | Timed Out | Fail % | Min (ms) | Mean (ms) | P50 (ms) | P95 (ms) | Max (ms) |')
        [void]$sb.AppendLine('| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |')
        foreach ($ot in $ops.byType) {
            [void]$sb.AppendLine("| $($ot.operation) | $($ot.count) | $($ot.ok) | $($ot.failed) | $($ot.timedOut) | $(Format-SoakMdVal $ot.failureRatePercent) | $(Format-SoakMdVal $ot.minMs) | $(Format-SoakMdVal $ot.meanMs) | $(Format-SoakMdVal $ot.p50Ms) | $(Format-SoakMdVal $ot.p95Ms) | $(Format-SoakMdVal $ot.maxMs) |")
        }
        [void]$sb.AppendLine('')
    }

    [void]$sb.AppendLine('## 5. Resource Peaks & Trends (Alive Samples)')
    [void]$sb.AppendLine('')
    if ($res.aliveSampleCount -lt 2) {
        [void]$sb.AppendLine("Insufficient alive samples ($($res.aliveSampleCount)) to compute resource trends or slopes.")
        [void]$sb.AppendLine('')
    }
    [void]$sb.AppendLine('| Metric | Unit | Valid / Missing | Min | Mean | Peak (Max @ Elapsed s) | First -> Last (Net) | Overall Slope (/h) | Steady-State Slope (/h) |')
    [void]$sb.AppendLine('| --- | --- | --- | --- | --- | --- | --- | --- | --- |')
    foreach ($mKey in @('privateBytes', 'workingSetBytes', 'peakWorkingSetBytes', 'pagedMemoryBytes', 'handleCount', 'threadCount', 'gdiObjects', 'userObjects', 'cpuPercentMachine', 'cpuTotalSeconds')) {
        $m = $res[$mKey]
        $u = $m.displayUnit
        $peakCell = if ($null -ne $m.maxDisplay) { "$($m.maxDisplay) $u @ $($m.maxAtElapsedSeconds)s" } else { 'unavailable' }
        $flCell = if ($null -ne $m.firstDisplay -and $null -ne $m.lastDisplay) {
            $netStr = if ($null -ne $m.netChangeDisplay) { Format-SoakMdSigned $m.netChangeDisplay " $u" } else { 'insufficient' }
            "$($m.firstDisplay) -> $($m.lastDisplay) $u ($netStr)"
        } else {
            'unavailable'
        }
        $oSlope = if ($null -ne $m.slopeDisplayPerHour) { Format-SoakMdSigned $m.slopeDisplayPerHour " $u/h" } else { 'insufficient' }
        $sSlope = if ($null -ne $m.steadyState.slopeDisplayPerHour) { Format-SoakMdSigned $m.steadyState.slopeDisplayPerHour " $u/h" } else { 'insufficient' }
        [void]$sb.AppendLine("| $($m.field) | $u | $($m.validCount) / $($m.missingCount) | $(Format-SoakMdVal $m.minDisplay) | $(Format-SoakMdVal $m.meanDisplay) | $peakCell | $flCell | $oSlope | $sSlope |")
    }
    [void]$sb.AppendLine('')

    [void]$sb.AppendLine('## 6. Errors, Timeouts, Unresponsiveness & Crashes')
    [void]$sb.AppendLine('')
    [void]$sb.AppendLine('| Signal | Value |')
    [void]$sb.AppendLine('| --- | --- |')
    $exitStr = if ($null -ne $fail.viewerExitCode) { "$($fail.viewerExitCode) ($($fail.viewerExitCodeHex))" } else { 'none' }
    [void]$sb.AppendLine("| Viewer exits | $($fail.viewerExits) (last exitCode: $exitStr) |")
    [void]$sb.AppendLine("| PID mismatch events | $($fail.pidMismatchCount) |")
    [void]$sb.AppendLine("| Unresponsive events / recoveries | $($fail.unresponsiveEvents) / $($fail.unresponsiveRecoveredCount) |")
    [void]$sb.AppendLine("| Forced stops | $($fail.forcedStops) |")
    [void]$sb.AppendLine("| Runner errors | $($fail.runnerErrors) |")
    [void]$sb.AppendLine('')

    if ($fail.errorGroups.Count -gt 0) {
        [void]$sb.AppendLine('### Grouped errors & failure messages')
        [void]$sb.AppendLine('')
        [void]$sb.AppendLine('| Count | Sources | First -> Last (s) | Message |')
        [void]$sb.AppendLine('| --- | --- | --- | --- |')
        foreach ($eg in $fail.errorGroups) {
            $win = if ($null -ne $eg.firstElapsedSeconds) { "$($eg.firstElapsedSeconds) -> $($eg.lastElapsedSeconds)" } else { 'n/a' }
            $msgSafe = ([string]$eg.error) -replace '\|', '\|'
            [void]$sb.AppendLine("| $($eg.count) | $(($eg.sources -join ', ')) | $win | $msgSafe |")
        }
        [void]$sb.AppendLine('')
    }

    if ($fail.criticalTimeline.Count -gt 0) {
        [void]$sb.AppendLine('### Critical event timeline')
        [void]$sb.AppendLine('')
        [void]$sb.AppendLine('| Seq | Elapsed (s) | Severity | Type | Detail |')
        [void]$sb.AppendLine('| --- | --- | --- | --- | --- |')
        foreach ($ev in $fail.criticalTimeline) {
            $detSafe = ([string]$ev.detail) -replace '\|', '\|'
            [void]$sb.AppendLine("| $($ev.seq) | $($ev.elapsedSeconds) | $($ev.severity) | $($ev.type) | $detSafe |")
        }
        [void]$sb.AppendLine('')
    }

    if ($null -ne $Report.comparison) {
        $cmp = $Report.comparison
        [void]$sb.AppendLine('## 7. Comparison vs Baseline Report')
        [void]$sb.AppendLine('')
        [void]$sb.AppendLine("Baseline: ``$($cmp.baselineRunId)`` (version=$(Format-SoakMdVal $cmp.baselineViewerVersion), status=``$($cmp.baselineStatus)``, file=$(Format-SoakMdVal $cmp.baselinePathRedacted))")
        [void]$sb.AppendLine('')
        if ($cmp.configDifferences.Count -gt 0) {
            [void]$sb.AppendLine('Configuration / environment differences:')
            foreach ($d in $cmp.configDifferences) { [void]$sb.AppendLine("- $d") }
            [void]$sb.AppendLine('')
        }
        [void]$sb.AppendLine('| Metric | Baseline | Current | Delta (Current - Baseline) |')
        [void]$sb.AppendLine('| --- | --- | --- | --- |')
        [void]$sb.AppendLine("| Elapsed (s) | $(Format-SoakMdVal $cmp.baselineElapsedSeconds) | $($cov.elapsedSeconds) | $(Format-SoakMdSigned $cmp.deltas.elapsedSeconds ' s') |")
        [void]$sb.AppendLine("| Total ops | $(Format-SoakMdVal $cmp.baselineOperationsTotal) | $($ops.total) | $(Format-SoakMdSigned $cmp.deltas.operationsTotal) |")
        [void]$sb.AppendLine("| Failed ops | $(Format-SoakMdVal $cmp.baselineOperationsFailed) | $($ops.failed) | $(Format-SoakMdSigned $cmp.deltas.operationsFailed) |")
        [void]$sb.AppendLine("| Op latency p95 (ms) | $(Format-SoakMdVal $cmp.baselineOpP95Ms) | $(Format-SoakMdVal $ops.overallLatency.p95Ms) | $(Format-SoakMdSigned $cmp.deltas.opP95Ms ' ms') |")
        [void]$sb.AppendLine("| Private peak (MiB) | $(Format-SoakMdVal $cmp.baselinePrivateMaxMiB) | $(Format-SoakMdVal $res.privateBytes.maxDisplay) | $(Format-SoakMdSigned $cmp.deltas.privateMaxMiB ' MiB') |")
        [void]$sb.AppendLine("| Private steady slope (MiB/h) | $(Format-SoakMdVal $cmp.baselinePrivateSlopeMiBPerH) | $(Format-SoakMdVal $res.privateBytes.steadyState.slopeDisplayPerHour) | $(Format-SoakMdSigned $cmp.deltas.privateSteadySlopeMiBPerHour ' MiB/h') |")
        [void]$sb.AppendLine("| Working set peak (MiB) | $(Format-SoakMdVal $cmp.baselineWorkingSetMaxMiB) | $(Format-SoakMdVal $res.workingSetBytes.maxDisplay) | $(Format-SoakMdSigned $cmp.deltas.workingSetMaxMiB ' MiB') |")
        [void]$sb.AppendLine("| Handles peak | $(Format-SoakMdVal $cmp.baselineHandleMax) | $(Format-SoakMdVal $res.handleCount.max) | $(Format-SoakMdSigned $cmp.deltas.handleMax) |")
        [void]$sb.AppendLine("| GDI objects peak | $(Format-SoakMdVal $cmp.baselineGdiMax) | $(Format-SoakMdVal $res.gdiObjects.max) | $(Format-SoakMdSigned $cmp.deltas.gdiMax) |")
        [void]$sb.AppendLine("| CPU mean (%) | $(Format-SoakMdVal $cmp.baselineCpuMeanPercent) | $(Format-SoakMdVal $res.cpuPercentMachine.mean) | $(Format-SoakMdSigned $cmp.deltas.cpuMeanPercent ' %') |")
        [void]$sb.AppendLine('')
    }

    [void]$sb.AppendLine('## Privacy & Scope Notice')
    [void]$sb.AppendLine('')
    [void]$sb.AppendLine('- Paths, user names, computer names, and secret-shaped tokens are scrubbed from both report outputs before writing. Review attached logs before sharing externally.')
    [void]$sb.AppendLine('- This offline report is an internal diagnostic artifact (`fms-soak-report/v1`), not a shared cross-product contract.')

    return $sb.ToString()
}

function Write-SoakReportArtifacts {
    param(
        [Parameter(Mandatory = $true)]$Report,
        [Parameter(Mandatory = $true)][string]$OutDir
    )
    if (-not [System.IO.Directory]::Exists($OutDir)) {
        [void][System.IO.Directory]::CreateDirectory($OutDir)
    }
    $fullOut = [System.IO.Path]::GetFullPath($OutDir)
    $jsonPath = Join-Path $fullOut 'soak-report.json'
    $mdPath = Join-Path $fullOut 'soak-report.md'

    $jsonRaw = ($Report | ConvertTo-Json -Depth 10) + [Environment]::NewLine
    Write-SoakTextAtomic -Path $jsonPath -Content $jsonRaw
    $md = Format-SoakReportMarkdown -Report $Report
    Write-SoakTextAtomic -Path $mdPath -Content $md

    return [pscustomobject]@{
        OutDir   = $fullOut
        JsonPath = $jsonPath
        MdPath   = $mdPath
    }
}
