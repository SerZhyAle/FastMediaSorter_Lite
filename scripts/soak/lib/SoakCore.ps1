<#
.SYNOPSIS
    Core self-contained library for the portable viewer soak-test runner (FMSWIN-1026).

.DESCRIPTION
    Compatible with Windows PowerShell 5.1 and PowerShell 7. Zero repository imports,
    so packaging (FMSWIN-1028) can bundle scripts/soak/ directly into a standalone ZIP.

    Provides:
      - Privacy scrubbing (profile paths, username, hostname, secret-shaped tokens)
      - Unique run id generation and correlation host tag (hashed hostname)
      - Atomic JSON writes and immediately-flushed JSONL append writers
      - Optional Win32 helpers (GetGuiResources, GlobalMemoryStatusEx)
      - Exact process metric sampling with explicit JSON null + unavailable field list
      - PID + StartTime identity guard (prevents PID-reuse misattribution or wrong kills)
      - Existing-viewer refusal (checks both FastMediaSorter_LITE and FastMediaSorter_x86)
      - Active/idle phase scheduling, deterministic CLI operation planning, health tracker
      - Injectable Invoke-SoakLoop engine for offline lifecycle/interruption testing

    Internal diagnostic schema: fms-soak-run/v1 (not a cross-product contract).
#>

Set-StrictMode -Version Latest

$script:SoakSchemaVersion = 'fms-soak-run/v1'
$script:SoakRunnerStamp = '26.12.21'
$script:SoakViewerProcessNames = @('FastMediaSorter_LITE', 'FastMediaSorter_x86')
$script:SoakUtf8NoBom = New-Object System.Text.UTF8Encoding($false)
$script:SoakNativeInitTried = $false
$script:SoakNativeAvailable = $false

function Get-SoakProp {
    param($Object, [string]$Name, $Default = $null)
    if ($null -eq $Object) { return $Default }
    if ($Object -is [System.Collections.IDictionary]) {
        if ($Object.Contains($Name)) { return $Object[$Name] }
        return $Default
    }
    $p = $Object.PSObject.Properties[$Name]
    if ($null -ne $p) { return $p.Value }
    return $Default
}

function ConvertTo-SoakScrubbedText {
    param([AllowNull()][string]$Text)
    if ($null -eq $Text -or $Text.Length -eq 0) { return '' }
    $t = $Text

    # Replace most-specific environment paths first, case-insensitively.
    $pairs = @(
        @([string]$env:TEMP,         '<USER>\Temp'),
        @([string]$env:TMP,          '<USER>\Temp'),
        @([string]$env:LOCALAPPDATA, '<USER>'),
        @([string]$env:APPDATA,      '<USER>'),
        @([string]$env:USERPROFILE,  '<USER>')
    )
    foreach ($pair in $pairs) {
        $src = $pair[0]
        if (-not [string]::IsNullOrEmpty($src)) {
            $t = [regex]::Replace($t, [regex]::Escape($src), $pair[1], [System.Text.RegularExpressions.RegexOptions]::IgnoreCase)
        }
    }

    # Replace bare username and computer name only on identifier boundaries so JSON keys
    # and unrelated English words (for example "userObjects") are never corrupted.
    $userName = [string]$env:USERNAME
    if (-not [string]::IsNullOrEmpty($userName) -and $userName.Length -ge 2) {
        $pattern = '(?<![A-Za-z0-9_])' + [regex]::Escape($userName) + '(?![A-Za-z0-9_])'
        $t = [regex]::Replace($t, $pattern, '<USER>', [System.Text.RegularExpressions.RegexOptions]::IgnoreCase)
    }

    $compName = [string]$env:COMPUTERNAME
    if (-not [string]::IsNullOrEmpty($compName) -and $compName.Length -ge 2) {
        $pattern = '(?<![A-Za-z0-9_])' + [regex]::Escape($compName) + '(?![A-Za-z0-9_])'
        $t = [regex]::Replace($t, $pattern, '<HOST>', [System.Text.RegularExpressions.RegexOptions]::IgnoreCase)
    }

    # Redact credential-shaped key=value / key: value pairs without touching bare prose words.
    $t = [regex]::Replace(
        $t,
        '(?i)\b(password|passwd|token|apikey|api_key|secret)(\s*["'']?\s*[=:]\s*["'']?)([^\s"'',;}]+)',
        '$1$2<hidden>'
    )
    return $t
}

function ConvertTo-SoakSafePath {
    param([AllowNull()][string]$Path)
    if ([string]::IsNullOrEmpty($Path)) { return $null }
    return (ConvertTo-SoakScrubbedText $Path)
}

function Resolve-SoakFullPath {
    param(
        [Parameter(Mandatory = $true)][string]$Path,
        [Parameter(Mandatory = $true)][string]$BasePath
    )
    if ([System.IO.Path]::IsPathRooted($Path)) {
        return [System.IO.Path]::GetFullPath($Path)
    }
    return [System.IO.Path]::GetFullPath((Join-Path $BasePath $Path))
}

function New-SoakRunId {
    param([DateTime]$UtcNow = [DateTime]::UtcNow)
    $stamp = $UtcNow.ToUniversalTime().ToString('yyyyMMddTHHmmssZ', [Globalization.CultureInfo]::InvariantCulture)
    $suffix = [guid]::NewGuid().ToString('N').Substring(0, 8)
    return "soak-$stamp-$suffix"
}

function Get-SoakHostTag {
    param([string]$HostName = [string]$env:COMPUTERNAME)
    if ([string]::IsNullOrEmpty($HostName)) { return 'host-unknown' }
    $sha = [System.Security.Cryptography.SHA256]::Create()
    try {
        $bytes = $script:SoakUtf8NoBom.GetBytes($HostName.ToUpperInvariant())
        $hash = $sha.ComputeHash($bytes)
        $hex = ([BitConverter]::ToString($hash)).Replace('-', '').ToLowerInvariant().Substring(0, 12)
        return "host-$hex"
    } finally {
        $sha.Dispose()
    }
}

function Get-SoakFileSha256 {
    param([Parameter(Mandatory = $true)][string]$Path)
    if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) { return $null }
    $sha = [System.Security.Cryptography.SHA256]::Create()
    $fs = [System.IO.File]::Open($Path, [System.IO.FileMode]::Open, [System.IO.FileAccess]::Read, [System.IO.FileShare]::ReadWrite)
    try {
        $hash = $sha.ComputeHash($fs)
        return ([BitConverter]::ToString($hash)).Replace('-', '').ToLowerInvariant()
    } finally {
        $fs.Dispose()
        $sha.Dispose()
    }
}

function Write-SoakJsonAtomic {
    param(
        [Parameter(Mandatory = $true)][string]$Path,
        [Parameter(Mandatory = $true)]$Object,
        [int]$Depth = 8
    )
    $dir = [System.IO.Path]::GetDirectoryName($Path)
    if (-not [string]::IsNullOrEmpty($dir) -and -not [System.IO.Directory]::Exists($dir)) {
        [void][System.IO.Directory]::CreateDirectory($dir)
    }
    $rawJson = $Object | ConvertTo-Json -Depth $Depth
    $scrubbed = ConvertTo-SoakScrubbedText $rawJson
    $tmp = "$Path.tmp.$([guid]::NewGuid().ToString('N').Substring(0, 8))"
    $fs = New-Object System.IO.FileStream($tmp, [System.IO.FileMode]::CreateNew, [System.IO.FileAccess]::Write, [System.IO.FileShare]::None)
    try {
        $bytes = $script:SoakUtf8NoBom.GetBytes($scrubbed + [Environment]::NewLine)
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
        # Fallback if Replace fails on a filesystem without atomic replace semantics.
        try {
            if ([System.IO.File]::Exists($Path)) { [System.IO.File]::Delete($Path) }
            [System.IO.File]::Move($tmp, $Path)
        } catch {
            try { if ([System.IO.File]::Exists($tmp)) { [System.IO.File]::Delete($tmp) } } catch { }
            throw
        }
    }
}

function New-SoakJsonlWriter {
    param([Parameter(Mandatory = $true)][string]$Path)
    $dir = [System.IO.Path]::GetDirectoryName($Path)
    if (-not [string]::IsNullOrEmpty($dir) -and -not [System.IO.Directory]::Exists($dir)) {
        [void][System.IO.Directory]::CreateDirectory($dir)
    }
    $fs = New-Object System.IO.FileStream($Path, [System.IO.FileMode]::Append, [System.IO.FileAccess]::Write, [System.IO.FileShare]::Read)
    $sw = New-Object System.IO.StreamWriter($fs, $script:SoakUtf8NoBom)
    $sw.AutoFlush = $true
    return [pscustomobject]@{
        Path   = $Path
        Stream = $fs
        Writer = $sw
        Count  = 0
        Closed = $false
    }
}

function Write-SoakJsonlRecord {
    param(
        [Parameter(Mandatory = $true)]$WriterHandle,
        [Parameter(Mandatory = $true)]$Record,
        [int]$Depth = 6
    )
    if ($null -eq $WriterHandle -or $WriterHandle.Closed) { return }
    $json = $Record | ConvertTo-Json -Compress -Depth $Depth
    $scrubbed = ConvertTo-SoakScrubbedText $json
    $WriterHandle.Writer.WriteLine($scrubbed)
    $WriterHandle.Writer.Flush()
    try { $WriterHandle.Stream.Flush($true) } catch { }
    $WriterHandle.Count++
}

function Close-SoakJsonlWriter {
    param($WriterHandle)
    if ($null -eq $WriterHandle -or $WriterHandle.Closed) { return }
    $WriterHandle.Closed = $true
    try { $WriterHandle.Writer.Flush() } catch { }
    try { $WriterHandle.Stream.Flush($true) } catch { }
    try { $WriterHandle.Writer.Dispose() } catch { }
    try { $WriterHandle.Stream.Dispose() } catch { }
}

function Initialize-SoakNative {
    if ($script:SoakNativeInitTried) { return $script:SoakNativeAvailable }
    $script:SoakNativeInitTried = $true
    if ('FmsSoak.Native' -as [type]) {
        $script:SoakNativeAvailable = $true
        return $true
    }
    $code = @'
using System;
using System.Runtime.InteropServices;

namespace FmsSoak
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    public class MemoryStatusEx
    {
        public uint dwLength;
        public uint dwMemoryLoad;
        public ulong ullTotalPhys;
        public ulong ullAvailPhys;
        public ulong ullTotalPageFile;
        public ulong ullAvailPageFile;
        public ulong ullTotalVirtual;
        public ulong ullAvailVirtual;
        public ulong ullAvailExtendedVirtual;

        public MemoryStatusEx()
        {
            dwLength = (uint)Marshal.SizeOf(typeof(MemoryStatusEx));
        }
    }

    public static class Native
    {
        public const uint PROCESS_QUERY_INFORMATION = 0x0400;
        public const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;
        public const uint GR_GDIOBJECTS = 0;
        public const uint GR_USEROBJECTS = 1;

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern IntPtr OpenProcess(uint dwDesiredAccess, bool bInheritHandle, int dwProcessId);

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool CloseHandle(IntPtr hObject);

        [DllImport("user32.dll", SetLastError = true)]
        static extern uint GetGuiResources(IntPtr hProcess, uint uiFlags);

        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        static extern bool GlobalMemoryStatusEx([In, Out] MemoryStatusEx lpBuffer);

        public static int GetGuiObjectCount(int pid, uint kind)
        {
            IntPtr h = OpenProcess(PROCESS_QUERY_INFORMATION, false, pid);
            if (h == IntPtr.Zero) h = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
            if (h == IntPtr.Zero) return -1;
            try
            {
                uint count = GetGuiResources(h, kind);
                if (count == uint.MaxValue) return -1;
                if (count == 0 && Marshal.GetLastWin32Error() != 0) return -1;
                return (int)count;
            }
            finally
            {
                CloseHandle(h);
            }
        }

        public static long GetTotalPhysicalMemoryBytes()
        {
            try
            {
                MemoryStatusEx status = new MemoryStatusEx();
                if (GlobalMemoryStatusEx(status)) return (long)status.ullTotalPhys;
            }
            catch { }
            return -1;
        }
    }
}
'@
    try {
        Add-Type -TypeDefinition $code -Language CSharp -ErrorAction Stop
        $script:SoakNativeAvailable = $true
    } catch {
        $script:SoakNativeAvailable = $false
    }
    return $script:SoakNativeAvailable
}

function Get-SoakGuiCounts {
    param([int]$ProcessId)
    $result = [ordered]@{ gdiObjects = $null; userObjects = $null }
    if (-not (Initialize-SoakNative)) { return $result }
    try {
        $g = [FmsSoak.Native]::GetGuiObjectCount($ProcessId, [FmsSoak.Native]::GR_GDIOBJECTS)
        if ($g -ge 0) { $result.gdiObjects = [int]$g }
    } catch { }
    try {
        $u = [FmsSoak.Native]::GetGuiObjectCount($ProcessId, [FmsSoak.Native]::GR_USEROBJECTS)
        if ($u -ge 0) { $result.userObjects = [int]$u }
    } catch { }
    return $result
}

function Get-SoakSystemMetadata {
    param([switch]$SkipNativeMemory)
    $totalRam = $null
    if (-not $SkipNativeMemory -and (Initialize-SoakNative)) {
        try {
            $bytes = [FmsSoak.Native]::GetTotalPhysicalMemoryBytes()
            if ($bytes -gt 0) { $totalRam = [int64]$bytes }
        } catch { }
    }

    $osCaption = $null
    $osBuild = $null
    try {
        $cv = Get-ItemProperty -LiteralPath 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion' -ErrorAction Stop
        $prod = Get-SoakProp $cv 'ProductName' $null
        $disp = Get-SoakProp $cv 'DisplayVersion' $null
        $build = Get-SoakProp $cv 'CurrentBuild' $null
        $ubr = Get-SoakProp $cv 'UBR' $null
        if ($prod) {
            $osCaption = if ($disp) { "$prod ($disp)" } else { [string]$prod }
        }
        if ($build) {
            $osBuild = if ($null -ne $ubr) { "$build.$ubr" } else { [string]$build }
        }
    } catch { }

    $shellEdition = $null
    if ($PSVersionTable.ContainsKey('PSEdition')) {
        $shellEdition = [string]$PSVersionTable.PSEdition
    } else {
        $shellEdition = 'Desktop'
    }

    return [ordered]@{
        osVersion                = [string][Environment]::OSVersion.VersionString
        osCaption                = $osCaption
        osBuild                  = $osBuild
        is64BitOs                = [bool][Environment]::Is64BitOperatingSystem
        is64BitProcess           = [bool][Environment]::Is64BitProcess
        processorCount           = [int][Environment]::ProcessorCount
        totalPhysicalMemoryBytes = $totalRam
        powerShellVersion        = [string]$PSVersionTable.PSVersion.ToString()
        powerShellEdition        = $shellEdition
        hostTag                  = Get-SoakHostTag
        isInteractive            = [bool][Environment]::UserInteractive
        culture                  = [string][Globalization.CultureInfo]::CurrentCulture.Name
    }
}

function Format-SoakCommandLineArg {
    param([AllowEmptyString()][string]$Arg)
    if ($null -eq $Arg -or $Arg.Length -eq 0) { return '""' }
    if ($Arg -notmatch '[\s"]') { return $Arg }
    $sb = New-Object System.Text.StringBuilder
    [void]$sb.Append('"')
    $backslashes = 0
    for ($i = 0; $i -lt $Arg.Length; $i++) {
        $ch = $Arg[$i]
        if ($ch -eq '\') {
            $backslashes++
        } elseif ($ch -eq '"') {
            [void]$sb.Append(('\' * ($backslashes * 2 + 1)) + '"')
            $backslashes = 0
        } else {
            if ($backslashes -gt 0) { [void]$sb.Append('\' * $backslashes); $backslashes = 0 }
            [void]$sb.Append($ch)
        }
    }
    if ($backslashes -gt 0) { [void]$sb.Append('\' * ($backslashes * 2)) }
    [void]$sb.Append('"')
    return $sb.ToString()
}

function Join-SoakCommandLine {
    param([string[]]$Arguments = @())
    $quoted = foreach ($a in $Arguments) { Format-SoakCommandLineArg ([string]$a) }
    return ($quoted -join ' ')
}

function Get-SoakExistingViewers {
    param([string[]]$ProcessNames = $script:SoakViewerProcessNames)
    $found = New-Object System.Collections.Generic.List[object]
    foreach ($name in $ProcessNames) {
        $procs = @(Get-Process -Name $name -ErrorAction SilentlyContinue)
        foreach ($p in $procs) {
            try {
                $found.Add([ordered]@{
                    pid         = [int]$p.Id
                    processName = [string]$p.ProcessName
                })
            } finally {
                try { $p.Dispose() } catch { }
            }
        }
    }
    return @($found.ToArray())
}

function Test-SoakSafeCorpusPath {
    param(
        [Parameter(Mandatory = $true)][string]$CorpusDir,
        [Parameter(Mandatory = $true)][string]$RunDir
    )
    $fullCorpus = [System.IO.Path]::GetFullPath($CorpusDir).TrimEnd('\', '/')
    $fullRun = [System.IO.Path]::GetFullPath($RunDir).TrimEnd('\', '/')

    # Never allow drive roots or user personal roots.
    $root = [System.IO.Path]::GetPathRoot($fullCorpus).TrimEnd('\', '/')
    if ($fullCorpus -eq $root) { return $false }

    $forbiddenExact = New-Object System.Collections.Generic.List[string]
    foreach ($special in @('Desktop', 'MyDocuments', 'MyPictures', 'MyVideos', 'MyMusic', 'UserProfile')) {
        try {
            $val = [Environment]::GetFolderPath($special)
            if (-not [string]::IsNullOrEmpty($val)) {
                [void]$forbiddenExact.Add([System.IO.Path]::GetFullPath($val).TrimEnd('\', '/'))
            }
        } catch { }
    }
    if (-not [string]::IsNullOrEmpty([string]$env:USERPROFILE)) {
        [void]$forbiddenExact.Add([System.IO.Path]::GetFullPath((Join-Path $env:USERPROFILE 'Downloads')).TrimEnd('\', '/'))
    }
    foreach ($f in $forbiddenExact) {
        if ([string]::Equals($fullCorpus, $f, [StringComparison]::OrdinalIgnoreCase)) { return $false }
    }

    # If inside the run directory, it is always runner-owned.
    if ($fullCorpus.StartsWith($fullRun + '\', [StringComparison]::OrdinalIgnoreCase)) { return $true }

    # Outside the run directory, only allow a path that is empty/non-existent or already carries the marker.
    if (-not [System.IO.Directory]::Exists($fullCorpus)) { return $true }
    $marker = Join-Path $fullCorpus '.fms-soak-corpus.json'
    if ([System.IO.File]::Exists($marker)) { return $true }
    $entries = @(Get-ChildItem -LiteralPath $fullCorpus -Force -ErrorAction SilentlyContinue)
    return ($entries.Count -eq 0)
}

function Get-SoakProcessReading {
    param(
        [Parameter(Mandatory = $true)][System.Diagnostics.Process]$Process,
        [int]$ExpectedPid,
        [string]$ExpectedStartTimeUtc = ''
    )
    $pidMismatch = $false
    $exitCode = $null
    $alive = $false
    $actualStartUtc = $null
    $responding = $null
    $windowPresent = $null
    $cpuTotal = $null
    $priv = $null
    $ws = $null
    $peakWs = $null
    $paged = $null
    $handles = $null
    $threads = $null
    $gdi = $null
    $userObj = $null
    $errors = New-Object System.Collections.Generic.List[string]

    try { $Process.Refresh() } catch { $errors.Add('refresh_failed') }

    try {
        if ($Process.Id -ne $ExpectedPid) { $pidMismatch = $true }
    } catch { }

    try {
        $alive = -not $Process.HasExited
    } catch {
        $alive = $false
        $errors.Add('hasExited_unavailable')
    }

    if (-not $alive) {
        try { $exitCode = [int]$Process.ExitCode } catch { $exitCode = $null }
    }

    try {
        $actualStartUtc = $Process.StartTime.ToUniversalTime().ToString('o', [Globalization.CultureInfo]::InvariantCulture)
        if ($ExpectedStartTimeUtc -and $actualStartUtc -ne $ExpectedStartTimeUtc) {
            # Compare within 1 millisecond tolerance for formatting differences.
            $d1 = [DateTime]::Parse($ExpectedStartTimeUtc, [Globalization.CultureInfo]::InvariantCulture, [Globalization.DateTimeStyles]::RoundtripKind)
            $d2 = [DateTime]::Parse($actualStartUtc, [Globalization.CultureInfo]::InvariantCulture, [Globalization.DateTimeStyles]::RoundtripKind)
            if ([Math]::Abs(($d2 - $d1).TotalMilliseconds) -gt 5.0) {
                $pidMismatch = $true
            }
        }
    } catch {
        $actualStartUtc = $null
    }

    if ($alive -and -not $pidMismatch) {
        try { $responding = [bool]$Process.Responding } catch { $responding = $null }
        try { $windowPresent = ($Process.MainWindowHandle -ne [IntPtr]::Zero) } catch { $windowPresent = $null }
        try { $cpuTotal = [double]$Process.TotalProcessorTime.TotalSeconds } catch { $cpuTotal = $null }
        try { $priv = [int64]$Process.PrivateMemorySize64 } catch { $priv = $null }
        try { $ws = [int64]$Process.WorkingSet64 } catch { $ws = $null }
        try { $peakWs = [int64]$Process.PeakWorkingSet64 } catch { $peakWs = $null }
        try { $paged = [int64]$Process.PagedMemorySize64 } catch { $paged = $null }
        try { $handles = [int]$Process.HandleCount } catch { $handles = $null }
        try { $threads = [int]$Process.Threads.Count } catch { $threads = $null }

        $gui = Get-SoakGuiCounts -ProcessId $ExpectedPid
        $gdi = $gui.gdiObjects
        $userObj = $gui.userObjects
    }

    return [ordered]@{
        pid                 = $ExpectedPid
        processAlive        = $alive
        pidMismatch         = $pidMismatch
        startTimeUtc        = $actualStartUtc
        exitCode            = $exitCode
        responding          = $responding
        windowHandlePresent = $windowPresent
        cpuTotalSeconds     = $cpuTotal
        privateBytes        = $priv
        workingSetBytes     = $ws
        peakWorkingSetBytes = $peakWs
        pagedMemoryBytes    = $paged
        handleCount         = $handles
        threadCount         = $threads
        gdiObjects          = $gdi
        userObjects         = $userObj
        errors              = @($errors.ToArray())
    }
}

function ConvertTo-SoakSampleRecord {
    param(
        [Parameter(Mandatory = $true)][int]$Seq,
        [Parameter(Mandatory = $true)][DateTime]$UtcNow,
        [Parameter(Mandatory = $true)][double]$ElapsedSeconds,
        [Parameter(Mandatory = $true)][string]$Phase,
        [Parameter(Mandatory = $true)]$Reading,
        [int]$ProcessorCount = [Environment]::ProcessorCount,
        $PreviousState = $null,
        $StatusProbeOk = $null,
        $StatusProbeLatencyMs = $null
    )
    $unavailable = New-Object System.Collections.Generic.List[string]
    $alive = [bool](Get-SoakProp $Reading 'processAlive' $false)
    $pidVal = Get-SoakProp $Reading 'pid' $null
    $exitCode = Get-SoakProp $Reading 'exitCode' $null
    $responding = Get-SoakProp $Reading 'responding' $null
    $windowPresent = Get-SoakProp $Reading 'windowHandlePresent' $null
    $cpuTotal = Get-SoakProp $Reading 'cpuTotalSeconds' $null
    $priv = Get-SoakProp $Reading 'privateBytes' $null
    $ws = Get-SoakProp $Reading 'workingSetBytes' $null
    $peakWs = Get-SoakProp $Reading 'peakWorkingSetBytes' $null
    $paged = Get-SoakProp $Reading 'pagedMemoryBytes' $null
    $handles = Get-SoakProp $Reading 'handleCount' $null
    $threads = Get-SoakProp $Reading 'threadCount' $null
    $gdi = Get-SoakProp $Reading 'gdiObjects' $null
    $userObj = Get-SoakProp $Reading 'userObjects' $null

    if ($null -ne $cpuTotal) { $cpuTotal = [Math]::Round([double]$cpuTotal, 6) }
    $cpuDelta = $null
    $cpuPct = $null
    $wallDelta = $null

    $prevCpu = Get-SoakProp $PreviousState 'cpuTotalSeconds' $null
    $prevElapsed = Get-SoakProp $PreviousState 'elapsedSeconds' $null
    if ($alive -and $null -ne $cpuTotal -and $null -ne $prevCpu -and $null -ne $prevElapsed) {
        $wd = $ElapsedSeconds - [double]$prevElapsed
        $cd = [double]$cpuTotal - [double]$prevCpu
        if ($wd -gt 0.0 -and $cd -ge 0.0 -and $ProcessorCount -gt 0) {
            $wallDelta = [Math]::Round($wd, 4)
            $cpuDelta = [Math]::Round($cd, 6)
            $cpuPct = [Math]::Round((100.0 * $cd) / ($wd * $ProcessorCount), 2)
        }
    }

    foreach ($check in @(
        @('responding', $responding),
        @('windowHandlePresent', $windowPresent),
        @('cpuTotalSeconds', $cpuTotal),
        @('cpuDeltaSeconds', $cpuDelta),
        @('cpuPercentMachine', $cpuPct),
        @('wallDeltaSeconds', $wallDelta),
        @('privateBytes', $priv),
        @('workingSetBytes', $ws),
        @('peakWorkingSetBytes', $peakWs),
        @('pagedMemoryBytes', $paged),
        @('handleCount', $handles),
        @('threadCount', $threads),
        @('gdiObjects', $gdi),
        @('userObjects', $userObj)
    )) {
        if ($null -eq $check[1]) {
            [void]$unavailable.Add([string]$check[0])
        }
    }

    $record = [ordered]@{
        seq                  = $Seq
        timestampUtc         = $UtcNow.ToUniversalTime().ToString('o', [Globalization.CultureInfo]::InvariantCulture)
        elapsedSeconds       = [Math]::Round($ElapsedSeconds, 3)
        phase                = $Phase
        pid                  = $pidVal
        processAlive         = $alive
        exitCode             = $exitCode
        responding           = $responding
        windowHandlePresent  = $windowPresent
        cpuTotalSeconds      = $cpuTotal
        cpuDeltaSeconds      = $cpuDelta
        cpuPercentMachine    = $cpuPct
        wallDeltaSeconds     = $wallDelta
        privateBytes         = $priv
        workingSetBytes      = $ws
        peakWorkingSetBytes  = $peakWs
        pagedMemoryBytes     = $paged
        handleCount          = $handles
        threadCount          = $threads
        gdiObjects           = $gdi
        userObjects          = $userObj
        statusProbeOk        = $StatusProbeOk
        statusProbeLatencyMs = $(if ($null -ne $StatusProbeLatencyMs) { [Math]::Round([double]$StatusProbeLatencyMs, 2) } else { $null })
        unavailable          = @($unavailable.ToArray())
    }

    $nextPrev = $PreviousState
    if ($alive -and $null -ne $cpuTotal) {
        $nextPrev = [ordered]@{
            cpuTotalSeconds = [double]$cpuTotal
            elapsedSeconds  = [double]$ElapsedSeconds
        }
    }

    return [pscustomobject]@{
        Record        = $record
        PreviousState = $nextPrev
    }
}

function Get-SoakPhase {
    param(
        [double]$ElapsedSeconds,
        [double]$ActivePeriodSeconds,
        [double]$IdlePeriodSeconds
    )
    if ($IdlePeriodSeconds -le 0.0) { return 'active' }
    if ($ActivePeriodSeconds -le 0.0) { return 'idle' }
    $cycle = $ActivePeriodSeconds + $IdlePeriodSeconds
    $pos = $ElapsedSeconds % $cycle
    if ($pos -lt $ActivePeriodSeconds) { return 'active' }
    return 'idle'
}

function Get-SoakNextOperation {
    param(
        [Parameter(Mandatory = $true)][int]$StepIndex,
        [Parameter(Mandatory = $true)]$CorpusPlan,
        [int]$KnownCount = 0
    )
    $folders = @($CorpusPlan.folders)
    $files = @($CorpusPlan.files)
    $slot = $StepIndex % 10

    switch ($slot) {
        0 {
            $folderIdx = [int][Math]::Floor($StepIndex / 10) % $folders.Count
            $rel = $folders[$folderIdx]
            return [ordered]@{ operation = 'open_folder'; target = [string]$rel; cliArgs = @('open', [string]$rel, '--json'); kind = 'folder' }
        }
        1 { return [ordered]@{ operation = 'file_next'; target = $null; cliArgs = @('file', 'next', '--json'); kind = 'nav' } }
        2 { return [ordered]@{ operation = 'file_next'; target = $null; cliArgs = @('file', 'next', '--json'); kind = 'nav' } }
        3 { return [ordered]@{ operation = 'file_previous'; target = $null; cliArgs = @('file', 'previous', '--json'); kind = 'nav' } }
        4 { return [ordered]@{ operation = 'file_last'; target = $null; cliArgs = @('file', 'last', '--json'); kind = 'nav' } }
        5 { return [ordered]@{ operation = 'file_first'; target = $null; cliArgs = @('file', 'first', '--json'); kind = 'nav' } }
        6 {
            $gotoNum = if ($KnownCount -ge 2) { 1 + (($StepIndex) % $KnownCount) } else { 1 }
            return [ordered]@{ operation = 'file_goto'; target = "index:$gotoNum"; cliArgs = @('file', 'goto', '--number', [string]$gotoNum, '--json'); kind = 'nav' }
        }
        7 { return [ordered]@{ operation = 'status'; target = $null; cliArgs = @('status', '--json'); kind = 'status' } }
        8 {
            $rel = $files[($StepIndex) % $files.Count]
            return [ordered]@{ operation = 'open_file'; target = [string]$rel; cliArgs = @('open', [string]$rel, '--json'); kind = 'file' }
        }
        default {
            return [ordered]@{ operation = 'file_next'; target = $null; cliArgs = @('file', 'next', '--json'); kind = 'nav' }
        }
    }
}

function Update-SoakHealthState {
    param(
        [Parameter(Mandatory = $true)]$State,
        $Responding,
        $StatusProbeOk,
        [int]$Threshold = 3
    )
    $isBad = ($Responding -eq $false) -or ($StatusProbeOk -eq $false)
    $isGood = ($Responding -eq $true -or $null -eq $Responding) -and ($StatusProbeOk -eq $true -or $null -eq $StatusProbeOk) -and ($Responding -eq $true -or $StatusProbeOk -eq $true)
    $transition = $null

    if ($isBad) {
        $State.consecutiveFailures++
        if (-not $State.isUnresponsive -and $State.consecutiveFailures -ge $Threshold) {
            $State.isUnresponsive = $true
            $State.unresponsiveEvents++
            $transition = 'unresponsive_detected'
        }
    } elseif ($isGood) {
        $State.consecutiveFailures = 0
        if ($State.isUnresponsive) {
            $State.isUnresponsive = $false
            $transition = 'unresponsive_recovered'
        }
    }
    return $transition
}

function Initialize-SoakRunDirectory {
    param(
        [Parameter(Mandatory = $true)][string]$RunDir,
        [Parameter(Mandatory = $true)][string]$RunId,
        [Parameter(Mandatory = $true)]$ViewerMeta,
        [Parameter(Mandatory = $true)]$Config,
        [Parameter(Mandatory = $true)]$SystemMeta,
        [DateTime]$UtcNow = [DateTime]::UtcNow
    )
    if (-not [System.IO.Directory]::Exists($RunDir)) {
        [void][System.IO.Directory]::CreateDirectory($RunDir)
    }
    $metaPath = Join-Path $RunDir 'run-meta.json'
    $meta = [ordered]@{
        schema          = $script:SoakSchemaVersion
        runId           = $RunId
        createdUtc      = $UtcNow.ToUniversalTime().ToString('o', [Globalization.CultureInfo]::InvariantCulture)
        runnerStamp     = $script:SoakRunnerStamp
        viewer          = $ViewerMeta
        config          = $Config
        system          = $SystemMeta
        privacy         = [ordered]@{
            scrubbed = $true
            note     = 'Profile paths, user name, computer name, and secret-shaped tokens are redacted on write.'
        }
        trackedProcess  = $null
        isolationNotice = 'Runner does not read, modify or delete user media or settings. Run the viewer inside an isolated Windows account/session because the viewer writes its own recent/last-folder preferences to the active profile.'
    }
    Write-SoakJsonAtomic -Path $metaPath -Object $meta
    return [pscustomobject]@{
        MetaPath       = $metaPath
        SummaryPath    = Join-Path $RunDir 'run-summary.json'
        SamplesPath    = Join-Path $RunDir 'samples.jsonl'
        OperationsPath = Join-Path $RunDir 'operations.jsonl'
        EventsPath     = Join-Path $RunDir 'events.jsonl'
        Meta           = $meta
    }
}

function Write-SoakSummary {
    param(
        [Parameter(Mandatory = $true)][string]$Path,
        [Parameter(Mandatory = $true)][string]$RunId,
        [Parameter(Mandatory = $true)][string]$State,
        [Parameter(Mandatory = $true)][bool]$Complete,
        [AllowNull()][string]$StopReason,
        [Parameter(Mandatory = $true)][string]$StartedUtc,
        [AllowNull()][string]$EndedUtc,
        [Parameter(Mandatory = $true)][double]$PlannedDurationSeconds,
        [Parameter(Mandatory = $true)][double]$ElapsedSeconds,
        [Parameter(Mandatory = $true)]$Counts,
        [AllowNull()][string]$ViewerVersion,
        $ViewerExitCode,
        [Parameter(Mandatory = $true)][bool]$Interrupted,
        [Parameter(Mandatory = $true)][bool]$CleanStop,
        [string[]]$Errors = @()
    )
    $bounded = New-Object System.Collections.Generic.List[string]
    foreach ($e in $Errors) {
        if ($bounded.Count -ge 50) { break }
        if (-not [string]::IsNullOrEmpty($e)) { [void]$bounded.Add((ConvertTo-SoakScrubbedText $e)) }
    }
    $summary = [ordered]@{
        schema                 = $script:SoakSchemaVersion
        runId                  = $RunId
        state                  = $State
        complete               = $Complete
        stopReason             = $StopReason
        startedUtc             = $StartedUtc
        endedUtc               = $EndedUtc
        plannedDurationSeconds = [Math]::Round($PlannedDurationSeconds, 3)
        elapsedSeconds         = [Math]::Round($ElapsedSeconds, 3)
        counts                 = $Counts
        viewerVersion          = $ViewerVersion
        viewerExitCode         = $ViewerExitCode
        interrupted            = $Interrupted
        cleanStop              = $CleanStop
        errors                 = @($bounded.ToArray())
    }
    Write-SoakJsonAtomic -Path $Path -Object $summary
    return $summary
}

function Parse-SoakViewerJson {
    param([AllowNull()][string]$Text)
    if ([string]::IsNullOrWhiteSpace($Text)) { return $null }
    try {
        $clean = $Text.Trim([char]0xFEFF, [char]0x20, [char]0x09, [char]0x0D, [char]0x0A)
        if ([string]::IsNullOrWhiteSpace($clean)) { return $null }
        return ($clean | ConvertFrom-Json -ErrorAction Stop)
    } catch {
        return $null
    }
}

function Invoke-SoakLoop {
    param(
        [Parameter(Mandatory = $true)][string]$RunDir,
        [Parameter(Mandatory = $true)]$RunFiles,
        [Parameter(Mandatory = $true)][string]$RunId,
        [Parameter(Mandatory = $true)]$Config,
        [Parameter(Mandatory = $true)]$CorpusPlan,
        [AllowNull()][string]$ViewerVersion,
        [Parameter(Mandatory = $true)]$Backend,
        [scriptblock]$AfterRecord = $null
    )

    $samplesW = New-SoakJsonlWriter -Path $RunFiles.SamplesPath
    $opsW = New-SoakJsonlWriter -Path $RunFiles.OperationsPath
    $eventsW = New-SoakJsonlWriter -Path $RunFiles.EventsPath

    $startedUtcDate = & $Backend.GetUtcNow
    $startedUtc = $startedUtcDate.ToUniversalTime().ToString('o', [Globalization.CultureInfo]::InvariantCulture)
    $startElapsed = [double](& $Backend.GetElapsedSeconds)

    $counts = [ordered]@{
        samples                = 0
        samplesWithUnavailable = 0
        operations             = 0
        operationsOk           = 0
        operationsFailed       = 0
        operationsTimedOut     = 0
        events                 = 0
        unresponsiveEvents     = 0
        viewerExits            = 0
    }
    $errors = New-Object System.Collections.Generic.List[string]
    $state = 'running'
    $complete = $false
    $stopReason = $null
    $interrupted = $false
    $cleanStop = $true
    $viewerExitCode = $null
    $tracked = $null
    $launched = $false
    $confirmedExited = $false
    $pidMismatchSeen = $false
    $prevSampleState = $null
    $health = [ordered]@{ consecutiveFailures = 0; isUnresponsive = $false; unresponsiveEvents = 0 }
    $knownCount = 0
    $opIndex = 0
    $sampleSeq = 0
    $opSeq = 0
    $eventSeq = 0
    $currentPhase = 'starting'
    $processorCount = [int](Get-SoakProp $RunFiles.Meta.system 'processorCount' ([Environment]::ProcessorCount))

    $emitEvent = {
        param([string]$Type, [string]$Severity, [string]$Detail, $Data = $null)
        $script:evSeqLocal++
        $now = & $Backend.GetUtcNow
        $el = ([double](& $Backend.GetElapsedSeconds)) - $startElapsed
        $rec = [ordered]@{
            seq            = $script:evSeqLocal
            timestampUtc   = $now.ToUniversalTime().ToString('o', [Globalization.CultureInfo]::InvariantCulture)
            elapsedSeconds = [Math]::Round($el, 3)
            type           = $Type
            severity       = $Severity
            detail         = ConvertTo-SoakScrubbedText $Detail
            data           = $Data
        }
        Write-SoakJsonlRecord -WriterHandle $eventsW -Record $rec
        $counts.events = $script:evSeqLocal
    }
    $script:evSeqLocal = 0

    $recordOp = {
        param([string]$OpName, [AllowNull()][string]$Target, [string[]]$CliArgs, $Res, [string]$Phase)
        $opSeqRef.Value++
        $now = & $Backend.GetUtcNow
        $el = ([double](& $Backend.GetElapsedSeconds)) - $startElapsed
        $ok = [bool](Get-SoakProp $Res 'ok' $false)
        $timedOut = [bool](Get-SoakProp $Res 'timedOut' $false)
        $err = Get-SoakProp $Res 'error' $null
        $rec = [ordered]@{
            seq            = $opSeqRef.Value
            timestampUtc   = $now.ToUniversalTime().ToString('o', [Globalization.CultureInfo]::InvariantCulture)
            elapsedSeconds = [Math]::Round($el, 3)
            phase          = $Phase
            operation      = $OpName
            target         = $Target
            args           = @($CliArgs)
            durationMs     = [Math]::Round([double](Get-SoakProp $Res 'durationMs' 0.0), 2)
            timedOut       = $timedOut
            exitCode       = Get-SoakProp $Res 'exitCode' $null
            ok             = $ok
            jsonStatus     = Get-SoakProp $Res 'jsonStatus' $null
            reportedPid    = Get-SoakProp $Res 'reportedPid' $null
            reportedReady  = Get-SoakProp $Res 'reportedReady' $null
            reportedCount  = Get-SoakProp $Res 'reportedCount' $null
            reportedIndex  = Get-SoakProp $Res 'reportedIndex' $null
            reportedKind   = Get-SoakProp $Res 'reportedKind' $null
            error          = $(if ($err) { ConvertTo-SoakScrubbedText ([string]$err) } else { $null })
        }
        Write-SoakJsonlRecord -WriterHandle $opsW -Record $rec
        $counts.operations = $opSeqRef.Value
        if ($ok) { $counts.operationsOk++ } else { $counts.operationsFailed++ }
        if ($timedOut) { $counts.operationsTimedOut++ }
        if ($null -ne $AfterRecord) { & $AfterRecord 'operation' $rec }
    }
    $opSeqRef = [ref]$opSeq
    $sampleSeqRef = [ref]$sampleSeq

    $recordSample = {
        param($Reading, [string]$Phase, $StatusOk = $null, $StatusLatencyMs = $null)
        $sampleSeqRef.Value++
        $now = & $Backend.GetUtcNow
        $el = ([double](& $Backend.GetElapsedSeconds)) - $startElapsed
        $conv = ConvertTo-SoakSampleRecord -Seq $sampleSeqRef.Value -UtcNow $now -ElapsedSeconds $el -Phase $Phase -Reading $Reading -ProcessorCount $processorCount -PreviousState $prevSampleStateRef.Value -StatusProbeOk $StatusOk -StatusProbeLatencyMs $StatusLatencyMs
        $prevSampleStateRef.Value = $conv.PreviousState
        Write-SoakJsonlRecord -WriterHandle $samplesW -Record $conv.Record
        $counts.samples = $sampleSeqRef.Value
        if ($conv.Record.unavailable.Count -gt 0) { $counts.samplesWithUnavailable++ }
        if ($null -ne $AfterRecord) { & $AfterRecord 'sample' $conv.Record }
        return $conv.Record
    }
    $prevSampleStateRef = [ref]$prevSampleState

    # Initial durable running summary before touching the viewer.
    [void](Write-SoakSummary -Path $RunFiles.SummaryPath -RunId $RunId -State 'running' -Complete $false -StopReason $null -StartedUtc $startedUtc -EndedUtc $null -PlannedDurationSeconds ([double]$Config.durationSeconds) -ElapsedSeconds 0.0 -Counts $counts -ViewerVersion $ViewerVersion -ViewerExitCode $null -Interrupted $false -CleanStop $false -Errors @())
    & $emitEvent 'run_created' 'info' "Run initialized ($RunId)" ([ordered]@{ viewerVersion = $ViewerVersion; durationSeconds = $Config.durationSeconds })

    try {
        # Launch the exact tracked viewer process.
        $initialFolder = [string]$CorpusPlan.folders[0]
        $tracked = & $Backend.StartViewer $initialFolder
        if ($null -eq $tracked) {
            $state = 'failed'
            $stopReason = 'launch_failed'
            $errors.Add('Viewer failed to start.')
            & $emitEvent 'runner_error' 'error' 'Viewer failed to start.' $null
            return [pscustomobject]@{ State = $state; ExitCode = 2; Summary = $null }
        }
        $launched = $true
        $RunFiles.Meta.trackedProcess = [ordered]@{
            pid          = [int]$tracked.pid
            startTimeUtc = [string]$tracked.startTimeUtc
            processName  = [string]$tracked.processName
            sessionId    = Get-SoakProp $tracked 'sessionId' $null
            launchMode   = 'direct'
        }
        Write-SoakJsonAtomic -Path $RunFiles.MetaPath -Object $RunFiles.Meta
        & $emitEvent 'viewer_launched' 'info' "Launched tracked viewer pid=$($tracked.pid)" ([ordered]@{ pid = [int]$tracked.pid; startTimeUtc = [string]$tracked.startTimeUtc; initialFolder = $initialFolder })

        # Startup readiness wait (bounded by openTimeoutSeconds).
        $startupDeadline = [double]$Config.openTimeoutSeconds
        $ready = $false
        while ($true) {
            if (& $Backend.TestStopRequested) {
                $interrupted = $true
                $state = 'interrupted'
                $stopReason = 'stop_request'
                & $emitEvent 'interrupted' 'warn' 'Stop requested during startup.' $null
                break
            }

            $reading = & $Backend.ReadProcess $tracked
            if ([bool](Get-SoakProp $reading 'pidMismatch' $false)) {
                $pidMismatchSeen = $true
                $state = 'failed'
                $stopReason = 'pid_mismatch'
                $errors.Add('Tracked PID identity changed (startTimeUtc mismatch).')
                & $emitEvent 'pid_mismatch' 'error' 'Tracked PID identity changed during startup.' $null
                break
            }
            if (-not [bool](Get-SoakProp $reading 'processAlive' $false)) {
                $confirmedExited = $true
                $viewerExitCode = Get-SoakProp $reading 'exitCode' $null
                $counts.viewerExits++
                $state = 'viewer_exited'
                $stopReason = 'viewer_exited_during_startup'
                $errors.Add("Viewer exited during startup (exitCode=$viewerExitCode).")
                [void](& $recordSample $reading 'starting' $false $null)
                & $emitEvent 'viewer_exited' 'error' "Viewer exited during startup (exitCode=$viewerExitCode)." ([ordered]@{ exitCode = $viewerExitCode })
                break
            }

            $statusRes = & $Backend.InvokeCli 'status' $null @('status', '--json') ([int]$Config.commandTimeoutSeconds)
            & $recordOp 'status' $null @('status', '--json') $statusRes 'starting'
            $reportedPid = Get-SoakProp $statusRes 'reportedPid' $null
            if ($null -ne $reportedPid -and [int]$reportedPid -ne [int]$tracked.pid) {
                $pidMismatchSeen = $true
                $state = 'failed'
                $stopReason = 'pid_mismatch'
                $errors.Add("status reported pid=$reportedPid, expected tracked pid=$($tracked.pid).")
                & $emitEvent 'pid_mismatch' 'error' "status reported pid=$reportedPid, expected $($tracked.pid)." ([ordered]@{ reportedPid = [int]$reportedPid; expectedPid = [int]$tracked.pid })
                break
            }

            $statusOk = [bool](Get-SoakProp $statusRes 'ok' $false)
            $statusReady = [bool](Get-SoakProp $statusRes 'reportedReady' $false)
            [void](& $recordSample $reading 'starting' $statusOk (Get-SoakProp $statusRes 'durationMs' $null))

            if ($statusOk -and $statusReady) {
                $ready = $true
                $repVer = Get-SoakProp $statusRes 'reportedVersion' $null
                if ($repVer -and -not $ViewerVersion) { $ViewerVersion = [string]$repVer }
                & $emitEvent 'viewer_ready' 'info' "Viewer ready on pid=$($tracked.pid)" ([ordered]@{ pid = [int]$tracked.pid; version = $ViewerVersion })
                break
            }

            $el = ([double](& $Backend.GetElapsedSeconds)) - $startElapsed
            if ($el -ge $startupDeadline) {
                $state = 'unresponsive_stopped'
                $stopReason = 'startup_timeout'
                $counts.unresponsiveEvents++
                $errors.Add("Viewer did not report ready within $startupDeadline s.")
                & $emitEvent 'unresponsive_detected' 'error' "Viewer startup readiness timed out after $startupDeadline s." $null
                break
            }

            & $Backend.SleepMs 250
        }

        if ($ready) {
            $nextSampleAt = ([double](& $Backend.GetElapsedSeconds)) - $startElapsed + [double]$Config.sampleIntervalSeconds
            $nextOpAt = ([double](& $Backend.GetElapsedSeconds)) - $startElapsed
            $maxSamples = [int](Get-SoakProp $Config 'maxSamples' 0)
            $maxOps = [int](Get-SoakProp $Config 'maxOperations' 0)
            $unrespThreshold = [Math]::Max(1, [int](Get-SoakProp $Config 'unresponsiveAfterFailures' 3))
            $stopUnrespAfter = [int](Get-SoakProp $Config 'stopWhenUnresponsiveAfter' 10)
            $planned = [double]$Config.durationSeconds

            while ($true) {
                if (& $Backend.TestStopRequested) {
                    $interrupted = $true
                    $state = 'interrupted'
                    $stopReason = 'stop_request'
                    & $emitEvent 'interrupted' 'warn' 'Stop requested via stop.request file.' $null
                    break
                }

                $el = ([double](& $Backend.GetElapsedSeconds)) - $startElapsed
                if ($el -ge $planned) {
                    $state = 'completed'
                    $complete = $true
                    $stopReason = 'duration_elapsed'
                    break
                }
                if ($maxSamples -gt 0 -and $counts.samples -ge $maxSamples) {
                    $state = 'completed'
                    $complete = $true
                    $stopReason = 'max_samples_reached'
                    break
                }
                if ($maxOps -gt 0 -and $counts.operations -ge $maxOps) {
                    $state = 'completed'
                    $complete = $true
                    $stopReason = 'max_operations_reached'
                    break
                }

                $phase = Get-SoakPhase -ElapsedSeconds $el -ActivePeriodSeconds ([double]$Config.activePeriodSeconds) -IdlePeriodSeconds ([double]$Config.idlePeriodSeconds)
                if ($phase -ne $currentPhase) {
                    $currentPhase = $phase
                    & $emitEvent 'phase_changed' 'info' "Entered $phase phase" ([ordered]@{ phase = $phase })
                }

                # Periodic process sample (and idle status probe).
                $shouldSample = ($el -ge $nextSampleAt)
                if ($shouldSample) {
                    $reading = & $Backend.ReadProcess $tracked
                    if ([bool](Get-SoakProp $reading 'pidMismatch' $false)) {
                        $pidMismatchSeen = $true
                        $state = 'failed'
                        $stopReason = 'pid_mismatch'
                        $errors.Add('Tracked PID identity changed (startTimeUtc mismatch).')
                        & $emitEvent 'pid_mismatch' 'error' 'Tracked PID identity changed during run.' $null
                        break
                    }
                    if (-not [bool](Get-SoakProp $reading 'processAlive' $false)) {
                        $confirmedExited = $true
                        $viewerExitCode = Get-SoakProp $reading 'exitCode' $null
                        $counts.viewerExits++
                        $state = 'viewer_exited'
                        $stopReason = 'viewer_exited'
                        $errors.Add("Viewer exited unexpectedly (exitCode=$viewerExitCode).")
                        [void](& $recordSample $reading $phase $false $null)
                        & $emitEvent 'viewer_exited' 'error' "Viewer exited unexpectedly (exitCode=$viewerExitCode)." ([ordered]@{ exitCode = $viewerExitCode })
                        break
                    }

                    $probeOk = $null
                    $probeMs = $null
                    if ($phase -eq 'idle') {
                        $sRes = & $Backend.InvokeCli 'status' $null @('status', '--json') ([int]$Config.commandTimeoutSeconds)
                        & $recordOp 'status' $null @('status', '--json') $sRes $phase
                        $repPid = Get-SoakProp $sRes 'reportedPid' $null
                        if ($null -ne $repPid -and [int]$repPid -ne [int]$tracked.pid) {
                            $pidMismatchSeen = $true
                            $state = 'failed'
                            $stopReason = 'pid_mismatch'
                            $errors.Add("status reported pid=$repPid, expected tracked pid=$($tracked.pid).")
                            & $emitEvent 'pid_mismatch' 'error' "status reported pid=$repPid, expected $($tracked.pid)." ([ordered]@{ reportedPid = [int]$repPid; expectedPid = [int]$tracked.pid })
                            break
                        }
                        $probeOk = [bool](Get-SoakProp $sRes 'ok' $false)
                        $probeMs = Get-SoakProp $sRes 'durationMs' $null
                    }

                    [void](& $recordSample $reading $phase $probeOk $probeMs)
                    $trans = Update-SoakHealthState -State $health -Responding (Get-SoakProp $reading 'responding' $null) -StatusProbeOk $probeOk -Threshold $unrespThreshold
                    if ($trans -eq 'unresponsive_detected') {
                        $counts.unresponsiveEvents = $health.unresponsiveEvents
                        & $emitEvent 'unresponsive_detected' 'warn' "Viewer unresponsive for $($health.consecutiveFailures) consecutive checks." ([ordered]@{ consecutiveFailures = $health.consecutiveFailures })
                    } elseif ($trans -eq 'unresponsive_recovered') {
                        & $emitEvent 'unresponsive_recovered' 'info' 'Viewer responsiveness recovered.' $null
                    }
                    if ($stopUnrespAfter -gt 0 -and $health.consecutiveFailures -ge $stopUnrespAfter) {
                        $state = 'unresponsive_stopped'
                        $stopReason = 'unresponsive_threshold_exceeded'
                        $errors.Add("Viewer stayed unresponsive for $($health.consecutiveFailures) consecutive checks.")
                        break
                    }
                    $nextSampleAt = $el + [double]$Config.sampleIntervalSeconds
                    continue
                }

                # Active-phase CLI operation.
                if ($phase -eq 'active' -and $el -ge $nextOpAt) {
                    $plan = Get-SoakNextOperation -StepIndex $opIndex -CorpusPlan $CorpusPlan -KnownCount $knownCount
                    $opIndex++
                    $timeout = if ($plan.kind -eq 'folder' -or $plan.kind -eq 'file') { [int]$Config.openTimeoutSeconds } else { [int]$Config.commandTimeoutSeconds }
                    $opRes = & $Backend.InvokeCli $plan.operation $plan.target @($plan.cliArgs) $timeout
                    & $recordOp $plan.operation $plan.target @($plan.cliArgs) $opRes $phase

                    $repPid = Get-SoakProp $opRes 'reportedPid' $null
                    if ($null -ne $repPid -and [int]$repPid -ne [int]$tracked.pid) {
                        $pidMismatchSeen = $true
                        $state = 'failed'
                        $stopReason = 'pid_mismatch'
                        $errors.Add("operation $($plan.operation) reported pid=$repPid, expected $($tracked.pid).")
                        & $emitEvent 'pid_mismatch' 'error' "operation reported pid=$repPid, expected $($tracked.pid)." ([ordered]@{ reportedPid = [int]$repPid; expectedPid = [int]$tracked.pid })
                        break
                    }

                    $repCount = Get-SoakProp $opRes 'reportedCount' $null
                    if ($null -ne $repCount -and [int]$repCount -gt 0) { $knownCount = [int]$repCount }

                    if ($plan.operation -eq 'status') {
                        $trans = Update-SoakHealthState -State $health -Responding $null -StatusProbeOk ([bool](Get-SoakProp $opRes 'ok' $false)) -Threshold $unrespThreshold
                        if ($trans -eq 'unresponsive_detected') {
                            $counts.unresponsiveEvents = $health.unresponsiveEvents
                            & $emitEvent 'unresponsive_detected' 'warn' "Status probe failed $($health.consecutiveFailures) consecutive times." ([ordered]@{ consecutiveFailures = $health.consecutiveFailures })
                        } elseif ($trans -eq 'unresponsive_recovered') {
                            & $emitEvent 'unresponsive_recovered' 'info' 'Status probe responsiveness recovered.' $null
                        }
                        if ($stopUnrespAfter -gt 0 -and $health.consecutiveFailures -ge $stopUnrespAfter) {
                            $state = 'unresponsive_stopped'
                            $stopReason = 'unresponsive_threshold_exceeded'
                            $errors.Add("Status probe stayed failing for $($health.consecutiveFailures) consecutive checks.")
                            break
                        }
                    }

                    # Immediately detect viewer exit after a failed operation.
                    if (-not [bool](Get-SoakProp $opRes 'ok' $false)) {
                        $postReading = & $Backend.ReadProcess $tracked
                        if (-not [bool](Get-SoakProp $postReading 'processAlive' $false)) {
                            $confirmedExited = $true
                            $viewerExitCode = Get-SoakProp $postReading 'exitCode' $null
                            $counts.viewerExits++
                            $state = 'viewer_exited'
                            $stopReason = 'viewer_exited'
                            $errors.Add("Viewer exited after $($plan.operation) (exitCode=$viewerExitCode).")
                            [void](& $recordSample $postReading $phase $false $null)
                            & $emitEvent 'viewer_exited' 'error' "Viewer exited after $($plan.operation) (exitCode=$viewerExitCode)." ([ordered]@{ exitCode = $viewerExitCode })
                            break
                        }
                    }

                    $pauseSec = ([double]$Config.operationPauseMs) / 1000.0
                    $nextOpAt = ([double](& $Backend.GetElapsedSeconds)) - $startElapsed + $pauseSec
                    continue
                }

                # Sleep bounded slice so stop.request and sample ticks stay responsive.
                $waitSec = $nextSampleAt - $el
                if ($phase -eq 'active' -and ($nextOpAt - $el) -lt $waitSec) { $waitSec = $nextOpAt - $el }
                if (($planned - $el) -lt $waitSec) { $waitSec = $planned - $el }
                $waitMs = [int][Math]::Floor([Math]::Max(0.0, [Math]::Min(0.5, $waitSec)) * 1000.0)
                if ($waitMs -le 0) { $waitMs = 10 }
                & $Backend.SleepMs $waitMs
            }
        }
    } catch [System.Management.Automation.PipelineStoppedException], [System.OperationCanceledException] {
        $interrupted = $true
        if ($state -eq 'running') {
            $state = 'interrupted'
            $stopReason = 'interrupted'
        }
        try { & $emitEvent 'interrupted' 'warn' 'Run interrupted by operator/pipeline stop.' $null } catch { }
    } catch {
        $msg = $_.Exception.Message
        if ($state -eq 'running') {
            $state = 'failed'
            $stopReason = 'runner_error'
        }
        $errors.Add("Runner error: $msg")
        try { & $emitEvent 'runner_error' 'error' "Runner error: $msg" $null } catch { }
    } finally {
        # Safe stop ONLY for the exact launched process we own.
        if ($launched -and -not $confirmedExited -and $null -ne $tracked) {
            try { & $emitEvent 'stop_requested' 'info' "Stopping tracked viewer pid=$($tracked.pid)" ([ordered]@{ pid = [int]$tracked.pid; reason = $stopReason }) } catch { }
            try {
                if (-not $pidMismatchSeen) {
                    $finalReading = & $Backend.ReadProcess $tracked
                    if ([bool](Get-SoakProp $finalReading 'processAlive' $false) -and -not [bool](Get-SoakProp $finalReading 'pidMismatch' $false)) {
                        [void](& $recordSample $finalReading 'stopping' $null $null)
                    } elseif (-not [bool](Get-SoakProp $finalReading 'processAlive' $false)) {
                        $confirmedExited = $true
                        $viewerExitCode = Get-SoakProp $finalReading 'exitCode' $null
                    }
                }
            } catch { }

            if (-not $confirmedExited -and -not $pidMismatchSeen) {
                try {
                    $quitRes = & $Backend.InvokeCli 'quit' $null @('quit') ([int]$Config.quitTimeoutSeconds)
                    & $recordOp 'quit' $null @('quit') $quitRes 'stopping'
                } catch { }

                try {
                    $stopOutcome = & $Backend.StopProcess $tracked ([int]$Config.quitTimeoutSeconds)
                    $stoppedClean = [bool](Get-SoakProp $stopOutcome 'clean' $false)
                    $stopMethod = [string](Get-SoakProp $stopOutcome 'method' 'unknown')
                    $sCode = Get-SoakProp $stopOutcome 'exitCode' $null
                    if ($null -ne $sCode -and $null -eq $viewerExitCode) { $viewerExitCode = $sCode }
                    if ($stoppedClean) {
                        & $emitEvent 'stop_completed' 'info' "Tracked viewer stopped ($stopMethod)." ([ordered]@{ method = $stopMethod; exitCode = $viewerExitCode })
                    } elseif ($stopMethod -eq 'pid_mismatch_skipped') {
                        $cleanStop = $false
                        & $emitEvent 'pid_mismatch' 'error' 'Skipped force-stop because PID identity no longer matched.' $null
                    } else {
                        $cleanStop = $false
                        & $emitEvent 'stop_forced' 'warn' "Tracked viewer required forced stop ($stopMethod)." ([ordered]@{ method = $stopMethod; exitCode = $viewerExitCode })
                    }
                } catch {
                    $cleanStop = $false
                    $errors.Add("Stop error: $($_.Exception.Message)")
                }
            } elseif ($pidMismatchSeen) {
                $cleanStop = $false
            }
        }

        $endedUtcDate = & $Backend.GetUtcNow
        $endedUtc = $endedUtcDate.ToUniversalTime().ToString('o', [Globalization.CultureInfo]::InvariantCulture)
        $finalElapsed = ([double](& $Backend.GetElapsedSeconds)) - $startElapsed
        if ($state -eq 'running') {
            $state = 'interrupted'
            $interrupted = $true
            $stopReason = 'interrupted'
        }
        try {
            & $emitEvent 'run_finished' 'info' "Run finished state=$state complete=$complete" ([ordered]@{ state = $state; complete = $complete; stopReason = $stopReason })
        } catch { }

        $finalSummary = Write-SoakSummary -Path $RunFiles.SummaryPath -RunId $RunId -State $state -Complete $complete -StopReason $stopReason -StartedUtc $startedUtc -EndedUtc $endedUtc -PlannedDurationSeconds ([double]$Config.durationSeconds) -ElapsedSeconds $finalElapsed -Counts $counts -ViewerVersion $ViewerVersion -ViewerExitCode $viewerExitCode -Interrupted $interrupted -CleanStop $cleanStop -Errors $errors.ToArray()

        Close-SoakJsonlWriter -WriterHandle $samplesW
        Close-SoakJsonlWriter -WriterHandle $opsW
        Close-SoakJsonlWriter -WriterHandle $eventsW
    }

    $exitCode = 2
    switch ($state) {
        'completed' {
            if ($counts.operationsFailed -eq 0 -and $counts.viewerExits -eq 0 -and $counts.unresponsiveEvents -eq 0 -and $cleanStop) {
                $exitCode = 0
            } else {
                $exitCode = 1
            }
        }
        'viewer_exited'        { $exitCode = 1 }
        'unresponsive_stopped' { $exitCode = 1 }
        'failed'               { $exitCode = if ($stopReason -eq 'pid_mismatch') { 1 } else { 2 } }
        default                { $exitCode = 2 }
    }

    return [pscustomobject]@{
        State    = $state
        ExitCode = $exitCode
        Summary  = $finalSummary
    }
}
