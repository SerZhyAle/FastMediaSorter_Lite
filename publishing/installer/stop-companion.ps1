# Best-effort stop and restart helper for the Android-Share background processes so
# Setup/Uninstall can replace or remove their files: the tray-resident Companion app
# (FastMediaSorterCompanion.exe) AND its headless SFTP worker (fms-share-worker.exe).
#
# Neither can be closed by Inno's AppMutex check or the Restart Manager: the Companion
# is an ApplicationContext tray app that autostarts at logon (--tray) and does NOT exit
# on a window-close - it just returns to the tray - so a Restart Manager shutdown
# request leaves it running, holding its own exe (and keeping the worker alive). The
# worker is a windowless background process RM cannot message either. A file-replacing
# install/uninstall therefore has to terminate them here - this runs from
# PrepareToInstall (before the Restart Manager's "Closing applications" step) and from
# the uninstaller. The viewer itself is deliberately left to Inno's AppMutex, which closes it
# gracefully so it still saves its settings on exit.
#
# In the Server edition the worker is owned by the Windows SCM, not by the tray app.
# There, force-killing the process is the wrong move twice over: the configured
# recovery action restarts it right back (so the file is still locked when Setup
# copies), and the abrupt exit skips the clean release of the SFTP listener and the
# UPnP mapping. So the service is stopped through the SCM FIRST, with a bounded wait,
# and only what survives is killed.
#
# A service that is STILL running afterwards - a per-user, non-elevated Setup cannot
# stop it - is left entirely alone (ticket 054 H-04): its binary lives under
# %ProgramData%\FastMediaSorterCompanion\bin, not in the folder being replaced, so the
# install does not need it down. Sending it StopServer over the pipe used to switch the
# always-on share off until the next reboot, while the service itself kept "running".
#
# The optional Media Exchange Server (fms-exchange-server.exe, specification 133, ticket 141) is
# stopped too, under two rules that make it safe to share this one mechanism (never an
# AppMutex): only a copy that RUNS FROM <AppDir>\exchange\ - with no installation known it is
# left alone, because killing by name could take down another installation's server - and never
# the process of a Windows service. The Server edition's service (FastMediaSorterExchangeServer)
# is stopped by its own helper verb or by the next repair, not killed here: the configured
# recovery action would restart it at once and the abrupt exit skips its clean shutdown.
#
# Action 'stop' (default) records running Share Manager sessions when -RecordPath is
# given, then stops the background processes. Never throws and always exits 0.
# Action 'restart' (FMSWIN-1535) reads -RecordPath and starts Share Manager (--tray)
# back in each recorded user session (directly only for the same non-elevated session,
# otherwise via a temporary interactive Task Scheduler task that is deleted immediately).
# Action 'close-viewer' (FMSWIN-1594) asks an idle viewer to close; exit 3 = a viewer stayed
# open, so a silent Setup must stop before it replaces only a part of the files.
param(
    # The installation whose files are about to be replaced or removed. When it is known
    # - passed by Setup, or this copy runs from inside it, as the uninstaller's does -
    # only processes started from THAT folder are stopped: another account's sharing,
    # from another installation, is none of this Setup's business (ticket 054 H-26).
    # Unknown, it falls back to stopping every copy by name, as it always did.
    [string]$AppDir,
    [ValidateSet('stop', 'restart', 'close-viewer', 'close-viewer-in-session', 'diagnose-locks')]
    [string]$Action = 'stop',
    [string]$RecordPath = '',
    [string]$LogPath = '',
    [switch]$SkipCurrentSession,
    [int]$WaitTimeoutMs = 5000,
    [int]$TargetPid = 0
)

function Resolve-AppRoot {
    param(
        [string]$Dir,
        [string]$ScriptRoot
    )
    $resolved = $Dir
    if (-not $resolved -and $ScriptRoot) {
        foreach ($marker in @('FastMediaSorterCompanion.exe', 'FastMediaSorter_LITE.exe')) {
            if (Test-Path -LiteralPath (Join-Path $ScriptRoot $marker)) { $resolved = $ScriptRoot; break }
        }
    }
    if (-not $resolved) { return $null }
    try { return [System.IO.Path]::GetFullPath($resolved).TrimEnd('\') + '\' } catch { return $null }
}

function Test-PathUnderAppRoot {
    param(
        [string]$Path,
        [string]$AppRoot
    )
    if (-not $AppRoot) { return $true }
    if (-not $Path) { return $false }
    try {
        $full = [System.IO.Path]::GetFullPath($Path)
        return $full.StartsWith($AppRoot, [System.StringComparison]::OrdinalIgnoreCase)
    } catch {
        return $Path.StartsWith($AppRoot, [System.StringComparison]::OrdinalIgnoreCase)
    }
}

function Get-CurrentSessionId {
    try { return [int](Get-Process -Id $PID).SessionId } catch { return 0 }
}

function Get-CurrentIdentityInfo {
    $sid = ''
    $name = ''
    try {
        $identity = [Security.Principal.WindowsIdentity]::GetCurrent()
        if ($identity) {
            if ($identity.User) { $sid = [string]$identity.User.Value }
            $name = [string]$identity.Name
        }
    } catch { }
    return [pscustomobject]@{
        Sid  = $sid
        Name = $name
    }
}

function Test-IsElevated {
    try {
        $principal = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
        return [bool]$principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
    } catch {
        return $false
    }
}

function Get-MatchingProcesses {
    param(
        [string]$ExeName,
        [string]$AppRoot
    )
    $results = New-Object System.Collections.Generic.List[object]
    $currentSession = Get-CurrentSessionId
    $currentIdentity = Get-CurrentIdentityInfo
    $cimWorked = $false
    try {
        $cimProcs = @(Get-CimInstance -ClassName Win32_Process -Filter "Name='$ExeName'" -ErrorAction Stop)
        $cimWorked = $true
        foreach ($proc in $cimProcs) {
            $procPath = [string]$proc.ExecutablePath
            if (-not (Test-PathUnderAppRoot -Path $procPath -AppRoot $AppRoot)) { continue }
            $userSid = ''
            $userName = ''
            try {
                $sidResult = Invoke-CimMethod -InputObject $proc -MethodName GetOwnerSid -ErrorAction Stop
                if ($sidResult -and $sidResult.ReturnValue -eq 0 -and $sidResult.Sid) {
                    $userSid = [string]$sidResult.Sid
                }
            } catch { }
            try {
                $ownerResult = Invoke-CimMethod -InputObject $proc -MethodName GetOwner -ErrorAction Stop
                if ($ownerResult -and $ownerResult.ReturnValue -eq 0 -and $ownerResult.User) {
                    if ($ownerResult.Domain) {
                        $userName = "$($ownerResult.Domain)\$($ownerResult.User)"
                    } else {
                        $userName = [string]$ownerResult.User
                    }
                }
            } catch { }
            if ((-not $userSid) -and ([int]$proc.SessionId -eq $currentSession)) {
                $userSid = $currentIdentity.Sid
            }
            if ((-not $userName) -and ([int]$proc.SessionId -eq $currentSession)) {
                $userName = $currentIdentity.Name
            }
            $results.Add([pscustomobject]@{
                Pid       = [int]$proc.ProcessId
                SessionId = [int]$proc.SessionId
                Path      = $procPath
                UserSid   = $userSid
                UserName  = $userName
            })
        }
    } catch {
        $cimWorked = $false
    }

    if (-not $cimWorked) {
        $procBase = [System.IO.Path]::GetFileNameWithoutExtension($ExeName)
        $procs = @(Get-Process -Name $procBase -ErrorAction SilentlyContinue)
        foreach ($proc in $procs) {
            $procPath = ''
            try { $procPath = [string]$proc.Path } catch { $procPath = '' }
            if (-not (Test-PathUnderAppRoot -Path $procPath -AppRoot $AppRoot)) { continue }
            $userSid = ''
            $userName = ''
            if ([int]$proc.SessionId -eq $currentSession) {
                $userSid = $currentIdentity.Sid
                $userName = $currentIdentity.Name
            }
            $results.Add([pscustomobject]@{
                Pid       = [int]$proc.Id
                SessionId = [int]$proc.SessionId
                Path      = $procPath
                UserSid   = $userSid
                UserName  = $userName
            })
        }
    }

    return @($results.ToArray())
}

function Select-CompanionSessionRecords {
    param(
        [object[]]$Processes
    )
    $seen = @{}
    $records = New-Object System.Collections.Generic.List[object]
    foreach ($p in @($Processes)) {
        if ($null -eq $p) { continue }
        $sidPart = ''
        if ($p.UserSid) { $sidPart = ([string]$p.UserSid).ToUpperInvariant() }
        elseif ($p.UserName) { $sidPart = ([string]$p.UserName).ToUpperInvariant() }
        $key = "$([int]$p.SessionId)|$sidPart"
        if ($seen.ContainsKey($key)) { continue }
        $seen[$key] = $true
        $records.Add([pscustomobject]@{
            sessionId = [int]$p.SessionId
            userSid   = [string]$p.UserSid
            userName  = [string]$p.UserName
            pid       = [int]$p.Pid
            path      = [string]$p.Path
        })
    }
    return @($records.ToArray())
}

function Write-CompanionSessionRecord {
    param(
        [string]$Path,
        [string]$AppDir,
        [object[]]$Sessions,
        [bool]$ServiceWasRunning = $false
    )
    if (-not $Path) { return $false }
    $items = @($Sessions | Where-Object { $_ -ne $null })
    if ($items.Count -eq 0 -and -not $ServiceWasRunning) {
        try {
            if (Test-Path -LiteralPath $Path) {
                Remove-Item -LiteralPath $Path -Force -ErrorAction SilentlyContinue
            }
        } catch { }
        return $false
    }
    try {
        $parent = [System.IO.Path]::GetDirectoryName($Path)
        if ($parent -and -not (Test-Path -LiteralPath $parent)) {
            [void](New-Item -ItemType Directory -Path $parent -Force -ErrorAction Stop)
        }
        $payload = [pscustomobject]@{
            schemaVersion     = 1
            appDir            = [string]$AppDir
            capturedAt        = [DateTime]::UtcNow.ToString('o')
            serviceWasRunning = [bool]$ServiceWasRunning
            sessions          = @($items)
        }
        $json = $payload | ConvertTo-Json -Depth 4
        $utf8NoBom = New-Object System.Text.UTF8Encoding($false)
        [System.IO.File]::WriteAllText($Path, $json, $utf8NoBom)
        return $true
    } catch {
        return $false
    }
}

function Read-CompanionRecordPayload {
    param(
        [string]$Path
    )
    $empty = [pscustomobject]@{
        ServiceWasRunning = $false
        Sessions          = @()
    }
    if (-not $Path -or -not (Test-Path -LiteralPath $Path)) { return $empty }
    try {
        $raw = [System.IO.File]::ReadAllText($Path, [System.Text.Encoding]::UTF8)
        if ([string]::IsNullOrWhiteSpace($raw)) { return $empty }
        $obj = $raw | ConvertFrom-Json -ErrorAction Stop
        if ($null -eq $obj) { return $empty }
        $svcRunning = $false
        if ($obj.PSObject.Properties['serviceWasRunning']) {
            $svcRunning = [bool]$obj.serviceWasRunning
        }
        $sessions = @()
        if ($null -ne $obj.sessions) {
            $sessions = @($obj.sessions | Where-Object { $_ -ne $null })
        }
        return [pscustomobject]@{
            ServiceWasRunning = $svcRunning
            Sessions          = $sessions
        }
    } catch {
        return $empty
    }
}

function Read-CompanionSessionRecord {
    param(
        [string]$Path
    )
    $payload = Read-CompanionRecordPayload -Path $Path
    return @($payload.Sessions)
}

function Write-CompanionLogFile {
    param(
        [string]$Path,
        [string[]]$Lines
    )
    if (-not $Path) { return }
    try {
        $parent = [System.IO.Path]::GetDirectoryName($Path)
        if ($parent -and -not (Test-Path -LiteralPath $parent)) {
            [void](New-Item -ItemType Directory -Path $parent -Force -ErrorAction Stop)
        }
        $cleanLines = @($Lines | Where-Object { $null -ne $_ })
        $text = if ($cleanLines.Count -gt 0) { ($cleanLines -join "`r`n") + "`r`n" } else { '' }
        $utf8Bom = New-Object System.Text.UTF8Encoding($true)
        [System.IO.File]::WriteAllText($Path, $text, $utf8Bom)
    } catch { }
}

function Format-TargetLabel {
    param(
        [int]$SessionId,
        [string]$UserName,
        [string]$UserSid
    )
    $who = if ($UserName) { $UserName } elseif ($UserSid) { $UserSid } else { 'unknown user' }
    return "session $SessionId ($who)"
}

function Resolve-CompanionRestartMethod {
    param(
        [int]$TargetSessionId,
        [int]$CurrentSessionId,
        [string]$TargetUserSid,
        [string]$CurrentUserSid,
        [bool]$IsElevated
    )
    $sameSession = ($TargetSessionId -eq $CurrentSessionId)
    $sameUser = (-not $TargetUserSid) -or (-not $CurrentUserSid) -or [string]::Equals($TargetUserSid, $CurrentUserSid, [System.StringComparison]::OrdinalIgnoreCase)
    if ($sameSession -and (-not $IsElevated) -and $sameUser) {
        return 'direct'
    }
    return 'scheduled-task'
}

function Wait-CompanionInSession {
    param(
        [string]$AppRoot,
        [int]$SessionId,
        [int]$TimeoutMs,
        [scriptblock]$GetProcessesFn
    )
    $limitMs = if ($TimeoutMs -lt 0) { 0 } else { $TimeoutMs }
    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    while ($true) {
        $procs = @(& $GetProcessesFn)
        foreach ($p in $procs) {
            if ($null -ne $p -and [int]$p.SessionId -eq $SessionId) {
                return $p
            }
        }
        if ($sw.ElapsedMilliseconds -ge $limitMs) { break }
        Start-Sleep -Milliseconds 200
    }
    return $null
}

function Start-CompanionDirect {
    param(
        [string]$ExePath,
        [string]$WorkingDir,
        [string]$AppRoot,
        [int]$TargetSessionId,
        [int]$WaitTimeoutMs,
        [scriptblock]$GetProcessesFn
    )
    try {
        $proc = Start-Process -FilePath $ExePath -ArgumentList '--tray' -WorkingDirectory $WorkingDir -PassThru -ErrorAction Stop
        $matched = Wait-CompanionInSession -AppRoot $AppRoot -SessionId $TargetSessionId -TimeoutMs $WaitTimeoutMs -GetProcessesFn $GetProcessesFn
        if ($null -ne $matched) {
            return [pscustomobject]@{
                Started = $true
                Pid     = [int]$matched.Pid
                Method  = 'direct'
                Error   = ''
            }
        }
        if ($proc -and -not $proc.HasExited -and ([int]$proc.SessionId -eq $TargetSessionId)) {
            return [pscustomobject]@{
                Started = $true
                Pid     = [int]$proc.Id
                Method  = 'direct'
                Error   = ''
            }
        }
        $detail = if ($proc -and $proc.HasExited) { "process exited immediately (code $($proc.ExitCode))" } else { "process did not appear in session $TargetSessionId within $WaitTimeoutMs ms" }
        return [pscustomobject]@{
            Started = $false
            Pid     = 0
            Method  = 'direct'
            Error   = $detail
        }
    } catch {
        return [pscustomobject]@{
            Started = $false
            Pid     = 0
            Method  = 'direct'
            Error   = $_.Exception.Message
        }
    }
}

function Start-CompanionViaScheduledTask {
    param(
        [string]$ExePath,
        [string]$WorkingDir,
        [string]$AppRoot,
        [int]$TargetSessionId,
        [string]$UserSid,
        [string]$UserName,
        [int]$WaitTimeoutMs,
        [scriptblock]$GetProcessesFn
    )
    $candidates = New-Object System.Collections.Generic.List[string]
    foreach ($c in @($UserSid, $UserName)) {
        if (-not [string]::IsNullOrWhiteSpace($c) -and -not $candidates.Contains($c)) {
            $candidates.Add($c)
        }
    }
    if ($candidates.Count -eq 0) {
        return [pscustomobject]@{
            Started        = $false
            Pid            = 0
            Method         = 'scheduled-task'
            Principal      = ''
            LastTaskResult = ''
            Error          = 'target user identity is unknown'
        }
    }

    $taskService = $null
    $folder = $null
    $registered = $null
    $taskName = 'FMS-Restart-ShareManager-' + [Guid]::NewGuid().ToString('N').Substring(0, 12)
    $usedPrincipal = ''
    $lastError = ''
    $lastHex = ''
    $started = $false
    $startedPid = 0
    $created = $false

    try {
        $taskService = New-Object -ComObject Schedule.Service
        $taskService.Connect()
        $folder = $taskService.GetFolder('\')
        $td = $taskService.NewTask(0)
        $td.RegistrationInfo.Description = 'Restart Fast Media Sorter Share Manager in the user session after update'
        $td.Principal.LogonType = 3
        $td.Principal.RunLevel = 0
        $td.Settings.Enabled = $true
        $td.Settings.Hidden = $true
        $td.Settings.AllowDemandStart = $true
        $td.Settings.DisallowStartIfOnBatteries = $false
        $td.Settings.StopIfGoingOnBatteries = $false
        $td.Settings.ExecutionTimeLimit = 'PT0S'
        $td.Settings.MultipleInstances = 0

        $action = $td.Actions.Create(0)
        $action.Path = '"' + $ExePath + '"'
        $action.Arguments = '--tray'
        $action.WorkingDirectory = $WorkingDir

        foreach ($cand in $candidates) {
            try {
                $td.Principal.UserId = $cand
                $registered = $folder.RegisterTaskDefinition($taskName, $td, 6, $cand, $null, 3, $null)
                $usedPrincipal = $cand
                $created = $true
                break
            } catch {
                $lastError = $_.Exception.Message
            }
        }

        if (-not $created -or $null -eq $registered) {
            if (-not $lastError) { $lastError = 'failed to register temporary task' }
            return [pscustomobject]@{
                Started        = $false
                Pid            = 0
                Method         = 'scheduled-task'
                Principal      = $usedPrincipal
                LastTaskResult = ''
                Error          = $lastError
            }
        }

        try {
            [void]$registered.Run($null)
        } catch {
            $lastError = $_.Exception.Message
        }

        $matched = Wait-CompanionInSession -AppRoot $AppRoot -SessionId $TargetSessionId -TimeoutMs $WaitTimeoutMs -GetProcessesFn $GetProcessesFn
        if ($null -ne $matched) {
            $started = $true
            $startedPid = [int]$matched.Pid
            $lastError = ''
        } else {
            try {
                $res = [int64]$registered.LastTaskResult
                $lastHex = '0x' + ($res -band 0xFFFFFFFFL).ToString('X8')
            } catch { }
            $otherProcs = @(& $GetProcessesFn | Where-Object { $_ -ne $null -and [int]$_.SessionId -ne $TargetSessionId })
            if ($otherProcs.Count -gt 0) {
                $otherSession = [int]$otherProcs[0].SessionId
                $lastError = "started in session $otherSession instead of session $TargetSessionId"
            } elseif (-not $lastError) {
                $lastError = "did not appear in session $TargetSessionId within $WaitTimeoutMs ms"
            }
            if ($lastHex) {
                $lastError = "$lastError (task result $lastHex)"
            }
        }
    } catch {
        $lastError = $_.Exception.Message
    } finally {
        if ($created -and $null -ne $folder) {
            try { $folder.DeleteTask($taskName, 0) } catch { }
        }
        foreach ($comObj in @($registered, $folder, $taskService)) {
            if ($null -ne $comObj) {
                try { [void][System.Runtime.InteropServices.Marshal]::ReleaseComObject($comObj) } catch { }
            }
        }
    }

    return [pscustomobject]@{
        Started        = $started
        Pid            = $startedPid
        Method         = 'scheduled-task'
        Principal      = $usedPrincipal
        LastTaskResult = $lastHex
        Error          = $lastError
    }
}

function Initialize-FmsRestartManagerType {
    if ('FmsRestartManagerNative' -as [type]) { return $true }
    try {
        Add-Type -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

public static class FmsRestartManagerNative {
    [StructLayout(LayoutKind.Sequential)]
    private struct RM_UNIQUE_PROCESS {
        public int dwProcessId;
        public System.Runtime.InteropServices.ComTypes.FILETIME ProcessStartTime;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct RM_PROCESS_INFO {
        public RM_UNIQUE_PROCESS Process;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
        public string strAppName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)]
        public string strServiceShortName;
        public int ApplicationType;
        public uint AppStatus;
        public uint TSSessionId;
        [MarshalAs(UnmanagedType.Bool)]
        public bool bRestartable;
    }

    [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)]
    private static extern int RmStartSession(out uint pSessionHandle, int dwSessionFlags, string strSessionKey);

    [DllImport("rstrtmgr.dll")]
    private static extern int RmEndSession(uint pSessionHandle);

    [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)]
    private static extern int RmRegisterResources(uint pSessionHandle, uint nFiles, string[] rgsFilenames,
        uint nApplications, [In] RM_UNIQUE_PROCESS[] rgApplications, uint nServices, string[] rgsServiceNames);

    [DllImport("rstrtmgr.dll")]
    private static extern int RmGetList(uint dwSessionHandle, out uint pnProcInfoNeeded,
        ref uint pnProcInfo, [In, Out] RM_PROCESS_INFO[] rgAffectedApps, ref uint lpdwRebootReasons);

    public static int[] GetLockingPids(string[] files) {
        if (files == null || files.Length == 0) return new int[0];
        uint handle = 0;
        string key = Guid.NewGuid().ToString("N");
        int rc = RmStartSession(out handle, 0, key);
        if (rc != 0) return new int[0];
        try {
            rc = RmRegisterResources(handle, (uint)files.Length, files, 0, null, 0, null);
            if (rc != 0) return new int[0];
            uint needed = 0;
            uint count = 0;
            uint reasons = 0;
            rc = RmGetList(handle, out needed, ref count, null, ref reasons);
            if (rc == 234 && needed > 0) {
                RM_PROCESS_INFO[] infos = new RM_PROCESS_INFO[needed];
                count = needed;
                rc = RmGetList(handle, out needed, ref count, infos, ref reasons);
                if (rc == 0) {
                    List<int> pids = new List<int>((int)count);
                    for (int i = 0; i < count; i++) {
                        pids.Add(infos[i].Process.dwProcessId);
                    }
                    return pids.ToArray();
                }
            }
            return new int[0];
        } finally {
            RmEndSession(handle);
        }
    }
}
'@ -ErrorAction Stop | Out-Null
        return $true
    } catch {
        return $false
    }
}

function Initialize-FmsWindowProbeType {
    if ('FmsWindowProbeNative' -as [type]) { return $true }
    try {
        Add-Type -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

public static class FmsWindowProbeNative {
    public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    private const uint GW_OWNER = 4;
    private const uint WM_CLOSE = 0x0010;
    private const int GWL_EXSTYLE = -20;
    private const int WS_EX_NOACTIVATE = 0x08000000;

    [DllImport("user32.dll")]
    public static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

    [DllImport("user32.dll")]
    public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    [DllImport("user32.dll")]
    public static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll")]
    public static extern bool IsWindowEnabled(IntPtr hWnd);

    [DllImport("user32.dll")]
    public static extern IntPtr GetLastActivePopup(IntPtr hWnd);

    [DllImport("user32.dll")]
    public static extern IntPtr GetWindow(IntPtr hWnd, uint uCmd);

    [DllImport("user32.dll")]
    private static extern int GetWindowLongW(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll")]
    public static extern bool PostMessageW(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);

    public static IntPtr GetIdleMainWindow(int pid) {
        IntPtr candidate = IntPtr.Zero;
        List<IntPtr> visibleOwned = new List<IntPtr>();
        EnumWindows(delegate(IntPtr hWnd, IntPtr lParam) {
            uint wpid = 0;
            GetWindowThreadProcessId(hWnd, out wpid);
            if ((int)wpid != pid) return true;
            if (!IsWindowVisible(hWnd)) return true;
            IntPtr owner = GetWindow(hWnd, GW_OWNER);
            if (owner != IntPtr.Zero) {
                // The viewer's toolbar rows, status row and window controls are owned windows too,
                // on screen all the time. They never take focus; a dialog does.
                if ((GetWindowLongW(hWnd, GWL_EXSTYLE) & WS_EX_NOACTIVATE) != 0) return true;
                visibleOwned.Add(hWnd);
                return true;
            }
            if (candidate == IntPtr.Zero) {
                candidate = hWnd;
            }
            return true;
        }, IntPtr.Zero);
        if (candidate == IntPtr.Zero) return IntPtr.Zero;
        if (visibleOwned.Count > 0) return IntPtr.Zero;
        if (!IsWindowEnabled(candidate)) return IntPtr.Zero;
        IntPtr lastPopup = GetLastActivePopup(candidate);
        if (lastPopup != IntPtr.Zero && lastPopup != candidate) return IntPtr.Zero;
        return candidate;
    }

    public static bool PostClose(IntPtr hWnd) {
        if (hWnd == IntPtr.Zero) return false;
        return PostMessageW(hWnd, WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
    }
}
'@ -ErrorAction Stop | Out-Null
        return $true
    } catch {
        return $false
    }
}

function Find-AppLockHolders {
    param(
        [string]$AppDir,
        [string]$AppRoot,
        [string]$LogPath = '',
        [hashtable]$Overrides = @{}
    )
    $logs = New-Object System.Collections.Generic.List[string]
    $resolvedRoot = $AppRoot
    if (-not $resolvedRoot -and $AppDir) {
        $resolvedRoot = Resolve-AppRoot -Dir $AppDir -ScriptRoot ''
    }
    if (-not $resolvedRoot) {
        $logs.Add('Lock holder check skipped: installation folder is unknown.')
        Write-CompanionLogFile -Path $LogPath -Lines $logs.ToArray()
        return [pscustomobject]@{
            ExitCode = 0
            Holders  = @()
            Logs     = @($logs.ToArray())
        }
    }

    $getAllProcsFn = if ($Overrides.ContainsKey('GetAllProcesses')) {
        $Overrides['GetAllProcesses']
    } else {
        {
            $list = New-Object System.Collections.Generic.List[object]
            try {
                foreach ($proc in @(Get-CimInstance -ClassName Win32_Process -ErrorAction Stop)) {
                    $ownerName = ''
                    try {
                        $ownerRes = Invoke-CimMethod -InputObject $proc -MethodName GetOwner -ErrorAction Stop
                        if ($ownerRes -and $ownerRes.ReturnValue -eq 0 -and $ownerRes.User) {
                            $ownerName = if ($ownerRes.Domain) { "$($ownerRes.Domain)\$($ownerRes.User)" } else { [string]$ownerRes.User }
                        }
                    } catch { }
                    $list.Add([pscustomobject]@{
                        Pid       = [int]$proc.ProcessId
                        Name      = [string]$proc.Name
                        SessionId = [int]$proc.SessionId
                        UserName  = $ownerName
                        Path      = [string]$proc.ExecutablePath
                    })
                }
            } catch { }
            return @($list.ToArray())
        }
    }

    $getRmPidsFn = if ($Overrides.ContainsKey('GetRestartManagerPids')) {
        $Overrides['GetRestartManagerPids']
    } else {
        {
            param([string[]]$CandidateFiles)
            if (-not $CandidateFiles -or $CandidateFiles.Count -eq 0) { return @() }
            if (-not (Initialize-FmsRestartManagerType)) { return @() }
            try {
                return @([FmsRestartManagerNative]::GetLockingPids($CandidateFiles))
            } catch {
                return @()
            }
        }
    }

    $holders = New-Object System.Collections.Generic.List[object]
    $seenPids = @{}
    $allProcs = @(& $getAllProcsFn)
    $procByPid = @{}
    foreach ($p in $allProcs) {
        if ($null -eq $p) { continue }
        $procByPid[[int]$p.Pid] = $p
        if (Test-PathUnderAppRoot -Path ([string]$p.Path) -AppRoot $resolvedRoot) {
            $pidVal = [int]$p.Pid
            if (-not $seenPids.ContainsKey($pidVal)) {
                $seenPids[$pidVal] = $true
                $holders.Add($p)
            }
        }
    }

    $rmFiles = New-Object System.Collections.Generic.List[string]
    $rootTrimmed = $resolvedRoot.TrimEnd('\')
    foreach ($sub in @($rootTrimmed, (Join-Path $rootTrimmed 'app'), (Join-Path $rootTrimmed 'companion'))) {
        if (-not (Test-Path -LiteralPath $sub)) { continue }
        try {
            $items = @(Get-ChildItem -LiteralPath $sub -File -ErrorAction SilentlyContinue | Where-Object {
                $_.Extension -in @('.exe', '.dll')
            })
            foreach ($fi in $items) {
                if ($rmFiles.Count -ge 64) { break }
                $rmFiles.Add($fi.FullName)
            }
        } catch { }
        if ($rmFiles.Count -ge 64) { break }
    }

    $rmPids = @(& $getRmPidsFn $rmFiles.ToArray())
    foreach ($rmPid in $rmPids) {
        $pidVal = [int]$rmPid
        if ($pidVal -le 0 -or $seenPids.ContainsKey($pidVal)) { continue }
        $seenPids[$pidVal] = $true
        if ($procByPid.ContainsKey($pidVal)) {
            $holders.Add($procByPid[$pidVal])
        } else {
            $procName = 'unknown'
            $procPath = ''
            $procSess = 0
            try {
                $gp = Get-Process -Id $pidVal -ErrorAction SilentlyContinue
                if ($gp) {
                    $procName = [string]$gp.ProcessName + '.exe'
                    $procSess = [int]$gp.SessionId
                    try { $procPath = [string]$gp.Path } catch { }
                }
            } catch { }
            $holders.Add([pscustomobject]@{
                Pid       = $pidVal
                Name      = $procName
                SessionId = $procSess
                UserName  = ''
                Path      = $procPath
            })
        }
    }

    $displayRoot = $resolvedRoot.TrimEnd('\')
    if ($holders.Count -eq 0) {
        $logs.Add("No processes holding files under $displayRoot were found.")
    } else {
        foreach ($h in $holders) {
            $who = if ($h.UserName) { [string]$h.UserName } else { 'unknown user' }
            $pathText = if ($h.Path) { [string]$h.Path } else { 'unknown path' }
            $logs.Add("Lock holder in ${displayRoot}: $($h.Name) (pid $([int]$h.Pid), session $([int]$h.SessionId), user $who, path $pathText)")
        }
    }
    Write-CompanionLogFile -Path $LogPath -Lines $logs.ToArray()
    return [pscustomobject]@{
        ExitCode = 0
        Holders  = @($holders.ToArray())
        Logs     = @($logs.ToArray())
    }
}

function Get-ViewerProcesses {
    param(
        [string]$AppRoot
    )
    $results = New-Object System.Collections.Generic.List[object]
    $currentSession = Get-CurrentSessionId
    $currentIdentity = Get-CurrentIdentityInfo
    foreach ($exeName in @('FastMediaSorter_LITE.exe', 'FastMediaSorter_x86.exe')) {
        try {
            $cimProcs = @(Get-CimInstance -ClassName Win32_Process -Filter "Name='$exeName'" -ErrorAction Stop)
            foreach ($proc in $cimProcs) {
                $procPath = [string]$proc.ExecutablePath
                if (-not (Test-PathUnderAppRoot -Path $procPath -AppRoot $AppRoot)) { continue }
                $cmdLine = [string]$proc.CommandLine
                if ($exeName -ieq 'FastMediaSorter_LITE.exe' -and $cmdLine -and $cmdLine -match '(?i)(^|\s)--wallpaper(\s|$)') {
                    continue
                }
                $userSid = ''
                $userName = ''
                try {
                    $sidRes = Invoke-CimMethod -InputObject $proc -MethodName GetOwnerSid -ErrorAction Stop
                    if ($sidRes -and $sidRes.ReturnValue -eq 0 -and $sidRes.Sid) { $userSid = [string]$sidRes.Sid }
                } catch { }
                try {
                    $ownRes = Invoke-CimMethod -InputObject $proc -MethodName GetOwner -ErrorAction Stop
                    if ($ownRes -and $ownRes.ReturnValue -eq 0 -and $ownRes.User) {
                        $userName = if ($ownRes.Domain) { "$($ownRes.Domain)\$($ownRes.User)" } else { [string]$ownRes.User }
                    }
                } catch { }
                if ((-not $userSid) -and ([int]$proc.SessionId -eq $currentSession)) { $userSid = $currentIdentity.Sid }
                if ((-not $userName) -and ([int]$proc.SessionId -eq $currentSession)) { $userName = $currentIdentity.Name }
                $results.Add([pscustomobject]@{
                    Pid         = [int]$proc.ProcessId
                    Name        = [string]$proc.Name
                    SessionId   = [int]$proc.SessionId
                    UserSid     = $userSid
                    UserName    = $userName
                    Path        = $procPath
                    CommandLine = $cmdLine
                })
            }
        } catch { }
    }
    return @($results.ToArray())
}

function Close-IdleViewerInProcess {
    param(
        [int]$PidToClose,
        [int]$WaitTimeoutMs
    )
    if ($PidToClose -le 0) {
        return [pscustomobject]@{ Closed = $false; Reason = 'invalid pid' }
    }
    if (-not (Initialize-FmsWindowProbeType)) {
        return [pscustomobject]@{ Closed = $false; Reason = 'window probe unavailable' }
    }
    $hWnd = [FmsWindowProbeNative]::GetIdleMainWindow($PidToClose)
    if ($hWnd -eq [IntPtr]::Zero) {
        return [pscustomobject]@{ Closed = $false; Reason = 'busy or no visible idle main window' }
    }
    if (-not [FmsWindowProbeNative]::PostClose($hWnd)) {
        return [pscustomobject]@{ Closed = $false; Reason = 'WM_CLOSE was not delivered' }
    }
    $limitMs = if ($WaitTimeoutMs -lt 0) { 0 } else { $WaitTimeoutMs }
    try {
        $proc = Get-Process -Id $PidToClose -ErrorAction SilentlyContinue
        if ($null -eq $proc) {
            return [pscustomobject]@{ Closed = $true; Reason = 'exited' }
        }
        if ($proc.WaitForExit($limitMs)) {
            return [pscustomobject]@{ Closed = $true; Reason = 'closed via WM_CLOSE' }
        }
        return [pscustomobject]@{ Closed = $false; Reason = 'did not exit before timeout' }
    } catch {
        return [pscustomobject]@{ Closed = $true; Reason = 'exited' }
    }
}

function Close-ViewerViaScheduledTask {
    param(
        [string]$ScriptPath,
        [string]$AppDir,
        [int]$PidToClose,
        [int]$TargetSessionId,
        [string]$UserSid,
        [string]$UserName,
        [int]$WaitTimeoutMs
    )
    $candidates = New-Object System.Collections.Generic.List[string]
    foreach ($c in @($UserSid, $UserName)) {
        if (-not [string]::IsNullOrWhiteSpace($c) -and -not $candidates.Contains($c)) {
            $candidates.Add($c)
        }
    }
    if ($candidates.Count -eq 0 -or -not $ScriptPath -or -not (Test-Path -LiteralPath $ScriptPath)) {
        return [pscustomobject]@{ Closed = $false; Reason = 'target user identity or helper script unavailable' }
    }

    $taskService = $null
    $folder = $null
    $registered = $null
    $taskName = 'FMS-Close-Viewer-' + [Guid]::NewGuid().ToString('N').Substring(0, 12)
    $created = $false
    $lastError = ''
    $tmpLog = Join-Path ([System.IO.Path]::GetTempPath()) ($taskName + '.log')

    try {
        $taskService = New-Object -ComObject Schedule.Service
        $taskService.Connect()
        $folder = $taskService.GetFolder('\')
        $td = $taskService.NewTask(0)
        $td.RegistrationInfo.Description = 'Gently close idle Fast Media Sorter viewer in user session before silent update'
        $td.Principal.LogonType = 3
        $td.Principal.RunLevel = 0
        $td.Settings.Enabled = $true
        $td.Settings.Hidden = $true
        $td.Settings.AllowDemandStart = $true
        $td.Settings.DisallowStartIfOnBatteries = $false
        $td.Settings.StopIfGoingOnBatteries = $false
        $td.Settings.ExecutionTimeLimit = 'PT1M'
        $td.Settings.MultipleInstances = 0

        $action = $td.Actions.Create(0)
        $action.Path = 'powershell.exe'
        $action.Arguments = '-NoProfile -WindowStyle Hidden -ExecutionPolicy Bypass -File "' + $ScriptPath +
            '" -Action close-viewer-in-session -AppDir "' + $AppDir +
            '" -TargetPid ' + $PidToClose +
            ' -WaitTimeoutMs ' + $WaitTimeoutMs +
            ' -LogPath "' + $tmpLog + '"'

        foreach ($cand in $candidates) {
            try {
                $td.Principal.UserId = $cand
                $registered = $folder.RegisterTaskDefinition($taskName, $td, 6, $cand, $null, 3, $null)
                $created = $true
                break
            } catch {
                $lastError = $_.Exception.Message
            }
        }
        if (-not $created -or $null -eq $registered) {
            return [pscustomobject]@{ Closed = $false; Reason = $(if ($lastError) { $lastError } else { 'failed to register temporary task' }) }
        }
        [void]$registered.Run($null)
        $limitMs = if ($WaitTimeoutMs -lt 0) { 0 } else { $WaitTimeoutMs + 3000 }
        $sw = [System.Diagnostics.Stopwatch]::StartNew()
        while ($sw.ElapsedMilliseconds -lt $limitMs) {
            $stillThere = Get-Process -Id $PidToClose -ErrorAction SilentlyContinue
            if ($null -eq $stillThere) {
                return [pscustomobject]@{ Closed = $true; Reason = 'closed via WM_CLOSE in session ' + $TargetSessionId }
            }
            Start-Sleep -Milliseconds 200
        }
        return [pscustomobject]@{ Closed = $false; Reason = 'did not exit before timeout in session ' + $TargetSessionId }
    } catch {
        return [pscustomobject]@{ Closed = $false; Reason = $_.Exception.Message }
    } finally {
        if ($created -and $null -ne $folder) {
            try { $folder.DeleteTask($taskName, 0) } catch { }
        }
        try {
            if (Test-Path -LiteralPath $tmpLog) { Remove-Item -LiteralPath $tmpLog -Force -ErrorAction SilentlyContinue }
        } catch { }
        foreach ($comObj in @($registered, $folder, $taskService)) {
            if ($null -ne $comObj) {
                try { [void][System.Runtime.InteropServices.Marshal]::ReleaseComObject($comObj) } catch { }
            }
        }
    }
}

function Invoke-CloseIdleViewer {
    param(
        [string]$AppDir,
        [string]$AppRoot,
        [string]$LogPath = '',
        [int]$WaitTimeoutMs = 5000,
        [string]$ScriptPath = '',
        [hashtable]$Overrides = @{}
    )
    $logs = New-Object System.Collections.Generic.List[string]
    $resolvedRoot = $AppRoot
    if (-not $resolvedRoot -and $AppDir) {
        $resolvedRoot = Resolve-AppRoot -Dir $AppDir -ScriptRoot ''
    }
    $getViewersFn = if ($Overrides.ContainsKey('GetViewers')) { $Overrides['GetViewers'] } else { { Get-ViewerProcesses -AppRoot $resolvedRoot } }
    $currentSessionId = if ($Overrides.ContainsKey('CurrentSessionId')) { [int]$Overrides['CurrentSessionId'] } else { Get-CurrentSessionId }
    $closeSameSessionFn = if ($Overrides.ContainsKey('CloseSameSession')) { $Overrides['CloseSameSession'] } else { { param($procPid, $timeoutMs) Close-IdleViewerInProcess -PidToClose $procPid -WaitTimeoutMs $timeoutMs } }
    $closeOtherSessionFn = if ($Overrides.ContainsKey('CloseOtherSession')) {
        $Overrides['CloseOtherSession']
    } else {
        { param($procPid, $sessId, $sid, $user, $timeoutMs) Close-ViewerViaScheduledTask -ScriptPath $ScriptPath -AppDir $AppDir -PidToClose $procPid -TargetSessionId $sessId -UserSid $sid -UserName $user -WaitTimeoutMs $timeoutMs }
    }

    $viewers = @(& $getViewersFn)
    if ($viewers.Count -eq 0) {
        $logs.Add('No running viewer process found before Setup.')
        Write-CompanionLogFile -Path $LogPath -Lines $logs.ToArray()
        return [pscustomobject]@{
            ExitCode = 0
            Closed   = 0
            LeftOpen = 0
            Logs     = @($logs.ToArray())
        }
    }

    $closedCount = 0
    $leftOpenCount = 0
    foreach ($v in $viewers) {
        if ($null -eq $v) { continue }
        $vPid = [int]$v.Pid
        $vSess = [int]$v.SessionId
        $vName = [string]$v.Name
        if ($vSess -eq $currentSessionId) {
            $res = & $closeSameSessionFn $vPid $WaitTimeoutMs
        } else {
            $res = & $closeOtherSessionFn $vPid $vSess ([string]$v.UserSid) ([string]$v.UserName) $WaitTimeoutMs
        }
        if ($res -and [bool]$res.Closed) {
            $closedCount++
            $logs.Add("Closed idle viewer $vName (pid $vPid, session $vSess): $($res.Reason).")
        } else {
            $leftOpenCount++
            $why = if ($res -and $res.Reason) { [string]$res.Reason } else { 'busy or declined close' }
            $logs.Add("Viewer $vName (pid $vPid, session $vSess) remained open ($why).")
        }
    }
    Write-CompanionLogFile -Path $LogPath -Lines $logs.ToArray()
    return [pscustomobject]@{
        ExitCode = $(if ($leftOpenCount -gt 0) { 3 } else { 0 })
        Closed   = $closedCount
        LeftOpen = $leftOpenCount
        Logs     = @($logs.ToArray())
    }
}

function Invoke-CompanionRestart {
    param(
        [string]$AppDir,
        [string]$AppRoot,
        [string]$RecordPath,
        [string]$LogPath,
        [bool]$SkipCurrentSession,
        [int]$WaitTimeoutMs,
        [hashtable]$Overrides = @{}
    )
    $logs = New-Object System.Collections.Generic.List[string]
    $startedCount = 0
    $alreadyCount = 0
    $skippedCount = 0
    $failedCount = 0

    $resolvedRoot = $AppRoot
    if (-not $resolvedRoot -and $AppDir) {
        $resolvedRoot = Resolve-AppRoot -Dir $AppDir -ScriptRoot ''
    }
    $exeDir = if ($AppDir) { $AppDir } elseif ($resolvedRoot) { $resolvedRoot.TrimEnd('\') } else { '' }
    $exePath = if ($exeDir) { Join-Path $exeDir 'FastMediaSorterCompanion.exe' } else { '' }
    $workingDir = if ($exeDir) { $exeDir } else { '' }

    $getProcessesFn = if ($Overrides.ContainsKey('GetProcesses')) { $Overrides['GetProcesses'] } else { { Get-MatchingProcesses -ExeName 'FastMediaSorterCompanion.exe' -AppRoot $resolvedRoot } }
    $startDirectFn = if ($Overrides.ContainsKey('StartDirect')) { $Overrides['StartDirect'] } else { { param($e, $w, $r, $s, $t, $g) Start-CompanionDirect -ExePath $e -WorkingDir $w -AppRoot $r -TargetSessionId $s -WaitTimeoutMs $t -GetProcessesFn $g } }
    $startTaskFn = if ($Overrides.ContainsKey('StartScheduledTask')) { $Overrides['StartScheduledTask'] } else { { param($e, $w, $r, $s, $sid, $u, $t, $g) Start-CompanionViaScheduledTask -ExePath $e -WorkingDir $w -AppRoot $r -TargetSessionId $s -UserSid $sid -UserName $u -WaitTimeoutMs $t -GetProcessesFn $g } }
    $startServiceFn = if ($Overrides.ContainsKey('StartService')) {
        $Overrides['StartService']
    } else {
        {
            $svcName = 'FastMediaSorterCompanionSFTP'
            $svcObj = Get-Service -Name $svcName -ErrorAction SilentlyContinue
            if ($null -eq $svcObj) {
                return [pscustomobject]@{ Started = $false; Detail = 'service not installed' }
            }
            if ($svcObj.Status -eq 'Running') {
                return [pscustomobject]@{ Started = $true; Detail = 'already running' }
            }
            try {
                Start-Service -Name $svcName -ErrorAction Stop
                return [pscustomobject]@{ Started = $true; Detail = 'started' }
            } catch {
                return [pscustomobject]@{ Started = $false; Detail = $_.Exception.Message }
            }
        }
    }
    $currentSessionId = if ($Overrides.ContainsKey('CurrentSessionId')) { [int]$Overrides['CurrentSessionId'] } else { Get-CurrentSessionId }
    $currentIdentity = if ($Overrides.ContainsKey('CurrentIdentity')) { $Overrides['CurrentIdentity'] } else { Get-CurrentIdentityInfo }
    $isElevated = if ($Overrides.ContainsKey('IsElevated')) { [bool]$Overrides['IsElevated'] } else { Test-IsElevated }
    $testExeExistsFn = if ($Overrides.ContainsKey('TestExeExists')) { $Overrides['TestExeExists'] } else { { param($p) [bool]($p -and (Test-Path -LiteralPath $p)) } }

    $record = Read-CompanionRecordPayload -Path $RecordPath
    if ([bool]$record.ServiceWasRunning) {
        if ($isElevated -or $Overrides.ContainsKey('StartService')) {
            $svcRes = & $startServiceFn
            if ($svcRes -and [bool]$svcRes.Started) {
                $logs.Add("Share service FastMediaSorterCompanionSFTP restored ($($svcRes.Detail)).")
            } else {
                $detail = if ($svcRes -and $svcRes.Detail) { [string]$svcRes.Detail } else { 'unknown error' }
                $logs.Add("Share service FastMediaSorterCompanionSFTP could NOT be restored: $detail.")
                $failedCount++
            }
        } else {
            $logs.Add('Share service FastMediaSorterCompanionSFTP was running before Setup, but this process is not elevated to restart it.')
        }
    }

    $sessions = @($record.Sessions)
    if (-not (& $testExeExistsFn $exePath)) {
        $logs.Add("Share Manager was NOT started after Setup: $exePath is not installed.")
        Write-CompanionLogFile -Path $LogPath -Lines $logs.ToArray()
        return [pscustomobject]@{
            ExitCode       = $(if ($failedCount -gt 0) { 1 } else { 0 })
            Started        = 0
            AlreadyRunning = 0
            Skipped        = 0
            Failed         = $failedCount
            Logs           = @($logs.ToArray())
        }
    }

    if ($sessions.Count -eq 0) {
        $logs.Add('Share Manager was not started after Setup: no recorded user sessions were found.')
        Write-CompanionLogFile -Path $LogPath -Lines $logs.ToArray()
        return [pscustomobject]@{
            ExitCode       = $(if ($failedCount -gt 0) { 1 } else { 0 })
            Started        = 0
            AlreadyRunning = 0
            Skipped        = 0
            Failed         = $failedCount
            Logs           = @($logs.ToArray())
        }
    }

    foreach ($entry in $sessions) {
        $targetSession = [int]$entry.sessionId
        $targetSid = [string]$entry.userSid
        $targetUser = [string]$entry.userName
        $label = Format-TargetLabel -SessionId $targetSession -UserName $targetUser -UserSid $targetSid

        if ($SkipCurrentSession -and $targetSession -eq $currentSessionId) {
            $skippedCount++
            $logs.Add("Share Manager restart skipped for ${label}: already launched in the current session.")
            continue
        }

        $runningNow = @(& $getProcessesFn | Where-Object { $_ -ne $null -and [int]$_.SessionId -eq $targetSession })
        if ($runningNow.Count -gt 0) {
            $alreadyCount++
            $logs.Add("Share Manager is already running in $label (pid $([int]$runningNow[0].Pid)).")
            continue
        }

        $method = Resolve-CompanionRestartMethod -TargetSessionId $targetSession -CurrentSessionId $currentSessionId -TargetUserSid $targetSid -CurrentUserSid ([string]$currentIdentity.Sid) -IsElevated $isElevated
        if ($method -eq 'direct') {
            $result = & $startDirectFn $exePath $workingDir $resolvedRoot $targetSession $WaitTimeoutMs $getProcessesFn
        } else {
            $result = & $startTaskFn $exePath $workingDir $resolvedRoot $targetSession $targetSid $targetUser $WaitTimeoutMs $getProcessesFn
        }

        if ($result -and [bool]$result.Started) {
            $startedCount++
            $logs.Add("Share Manager started in $label (pid $([int]$result.Pid), method $($result.Method)).")
        } else {
            $failedCount++
            $errText = if ($result -and $result.Error) { [string]$result.Error } else { 'unknown error' }
            $logs.Add("Share Manager was NOT started in ${label}: $errText")
        }
    }

    $logs.Add("Share Manager restart summary: started=$startedCount, alreadyRunning=$alreadyCount, skipped=$skippedCount, failed=$failedCount.")
    Write-CompanionLogFile -Path $LogPath -Lines $logs.ToArray()
    $exitCode = if ($failedCount -gt 0) { 1 } else { 0 }
    return [pscustomobject]@{
        ExitCode       = $exitCode
        Started        = $startedCount
        AlreadyRunning = $alreadyCount
        Skipped        = $skippedCount
        Failed         = $failedCount
        Logs           = @($logs.ToArray())
    }
}

if ($MyInvocation.InvocationName -ne '.') {
    $ErrorActionPreference = 'SilentlyContinue'
    $appRoot = Resolve-AppRoot -Dir $AppDir -ScriptRoot $PSScriptRoot

    if ($Action -eq 'restart') {
        $restartResult = Invoke-CompanionRestart -AppDir $AppDir -AppRoot $appRoot -RecordPath $RecordPath -LogPath $LogPath -SkipCurrentSession ([bool]$SkipCurrentSession) -WaitTimeoutMs $WaitTimeoutMs
        exit [int]$restartResult.ExitCode
    }
    if ($Action -eq 'diagnose-locks') {
        $diagResult = Find-AppLockHolders -AppDir $AppDir -AppRoot $appRoot -LogPath $LogPath
        exit [int]$diagResult.ExitCode
    }
    if ($Action -eq 'close-viewer') {
        $closeResult = Invoke-CloseIdleViewer -AppDir $AppDir -AppRoot $appRoot -LogPath $LogPath -WaitTimeoutMs $WaitTimeoutMs -ScriptPath $PSCommandPath
        exit [int]$closeResult.ExitCode
    }
    if ($Action -eq 'close-viewer-in-session') {
        $oneRes = Close-IdleViewerInProcess -PidToClose $TargetPid -WaitTimeoutMs $WaitTimeoutMs
        Write-CompanionLogFile -Path $LogPath -Lines @("Viewer pid $TargetPid close result: closed=$($oneRes.Closed), reason=$($oneRes.Reason).")
        exit 0
    }

    $stopLogs = New-Object System.Collections.Generic.List[string]
    $serviceName = "FastMediaSorterCompanionSFTP"
    $isElevated = Test-IsElevated
    $machineBin = $null
    if ($env:ProgramData) { $machineBin = (Join-Path $env:ProgramData 'FastMediaSorterCompanion\bin').TrimEnd('\') + '\' }

    function Get-ProcessPath($proc) {
        try { return $proc.Path } catch { return $null }
    }

    # Started from the installation being replaced? With no installation known, every copy
    # counts (the historical behaviour).
    function Test-FromApp($proc) {
        return Test-PathUnderAppRoot -Path (Get-ProcessPath $proc) -AppRoot $appRoot
    }

    # The service's own worker: its staged copy under %ProgramData%.
    function Test-ServiceWorker($proc) {
        if (-not $machineBin) { return $false }
        $path = Get-ProcessPath $proc
        return ($path -and $path.StartsWith($machineBin, [StringComparison]::OrdinalIgnoreCase))
    }

    # Use Process.Kill() (not Stop-Process) so no confirmation prompt can ever surface
    # under Setup, and wait briefly so the file handle is released before Setup copies.
    function Stop-Quiet([string]$exeName, [bool]$spareServiceWorker) {
        $targets = @(Get-MatchingProcesses -ExeName $exeName -AppRoot $appRoot)
        foreach ($item in $targets) {
            if ($spareServiceWorker -and $machineBin -and $item.Path -and $item.Path.StartsWith($machineBin, [StringComparison]::OrdinalIgnoreCase)) {
                continue
            }
            try {
                $proc = Get-Process -Id ([int]$item.Pid) -ErrorAction SilentlyContinue
                if ($proc) {
                    $proc.Kill()
                    [void]$proc.WaitForExit(3000)
                }
            } catch { }
        }
    }

    # Capture running Share Manager sessions and service state before anything is stopped (FMSWIN-1535, FMSWIN-1594).
    $runningCompanions = @(Get-MatchingProcesses -ExeName 'FastMediaSorterCompanion.exe' -AppRoot $appRoot)
    $sessionRecords = @(Select-CompanionSessionRecords -Processes $runningCompanions)
    $svc = Get-Service -Name $serviceName -ErrorAction SilentlyContinue
    $serviceWasRunning = [bool]($svc -and $svc.Status -ne "Stopped")
    if ($RecordPath) {
        [void](Write-CompanionSessionRecord -Path $RecordPath -AppDir $AppDir -Sessions $sessionRecords -ServiceWasRunning $serviceWasRunning)
    }
    if ($serviceWasRunning) {
        $stopLogs.Add("Share service $serviceName was running before Setup.")
    }
    if ($sessionRecords.Count -gt 0) {
        foreach ($rec in $sessionRecords) {
            $label = Format-TargetLabel -SessionId ([int]$rec.sessionId) -UserName ([string]$rec.userName) -UserSid ([string]$rec.userSid)
            $stopLogs.Add("Share Manager was running before Setup in $label (pid $([int]$rec.pid)).")
        }
    } else {
        $whereText = if ($appRoot) { $appRoot.TrimEnd('\') } else { 'any folder' }
        $stopLogs.Add("No running Share Manager found under $whereText before Setup.")
    }

    # 0. Server edition: stop the Windows service. Skipped silently when it is not
    #    installed, which is the normal User edition case - and skipped when this Setup is
    #    not elevated: the stop is refused then, and waiting 30 s for a stop that was never
    #    going to happen only stalled Setup.
    if ($svc -and $svc.Status -ne "Stopped" -and $isElevated) {
        try {
            Stop-Service -Name $serviceName -Force -ErrorAction SilentlyContinue
            # Bounded: past this the kill below is the fallback, and Setup still proceeds.
            (Get-Service -Name $serviceName).WaitForStatus("Stopped", [TimeSpan]::FromSeconds(30))
        } catch { }
    }
    $serviceStillUp = $false
    $svc = Get-Service -Name $serviceName -ErrorAction SilentlyContinue
    if ($svc -and $svc.Status -ne "Stopped") { $serviceStillUp = $true }

    # 1. Ask the worker to stop over its control pipe first (releases the SFTP server +
    #    UPnP port mapping cleanly) before anything is force-killed. Never while the service
    #    is still up - the pipe is the SERVICE's then - and only when a worker of this
    #    installation is running, since whoever holds the pipe otherwise is not ours.
    $ourWorker = @(Get-MatchingProcesses -ExeName 'fms-share-worker.exe' -AppRoot $appRoot)
    if (-not $serviceStillUp -and $ourWorker.Count -gt 0) {
        try {
            $pipe = New-Object System.IO.Pipes.NamedPipeClientStream(".", "fms-companion", [System.IO.Pipes.PipeDirection]::InOut)
            $pipe.Connect(1000)
            $bytes = [System.Text.Encoding]::UTF8.GetBytes('{"schemaVersion":1,"type":"StopServer"}')
            $pipe.Write($bytes, 0, $bytes.Length)
            $pipe.Flush()
            $pipe.Dispose()
            Start-Sleep -Milliseconds 300
        } catch { }
    }

    # 2. Terminate the tray-resident Companion app (it holds its own exe and would keep
    #    the worker alive / respawn it - RM cannot close it, so force it).
    Stop-Quiet 'FastMediaSorterCompanion.exe' $false

    # 3. Force-kill any worker that survived the graceful stop - except the running
    #    service's own, which holds nothing of the folder being replaced.
    Stop-Quiet 'fms-share-worker.exe' $serviceStillUp
    Start-Sleep -Milliseconds 300

    # 4. The exchange server, when one of THIS installation's own is running (a console instance the
    #    Share Manager started). Never a service instance - see the header.
    $exchangeServiceName = "FastMediaSorterExchangeServer"
    $exchangeServicePid = 0
    $exchangeSvc = Get-CimInstance -ClassName Win32_Service -Filter "Name='$exchangeServiceName'" -ErrorAction SilentlyContinue
    if ($exchangeSvc -and $exchangeSvc.ProcessId) { $exchangeServicePid = [int]$exchangeSvc.ProcessId }
    if ($appRoot) {
        $exchangeRoot = $appRoot + 'exchange\'
        Get-Process -Name "fms-exchange-server" -ErrorAction SilentlyContinue | ForEach-Object {
            if ($exchangeServicePid -ne 0 -and $_.Id -eq $exchangeServicePid) { return }
            $path = Get-ProcessPath $_
            if (-not $path -or -not $path.StartsWith($exchangeRoot, [StringComparison]::OrdinalIgnoreCase)) { return }
            try { $_.Kill(); [void]$_.WaitForExit(3000) } catch { }
        }
    }

    Write-CompanionLogFile -Path $LogPath -Lines $stopLogs.ToArray()
    exit 0
}
