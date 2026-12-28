<#
.SYNOPSIS
    FMSWIN-1215: the kit's text copy lands while a clipboard listener in another process reads at once.
.DESCRIPTION
    Compiles the current src/UiKit/Dialogs/KitClipboard.vb alone, then runs it against the real Win32 clipboard of a
    private window station, so the owner's clipboard is never read or written. A second process watches that
    station's clipboard and asks for the text the moment it changes. Exit 0 pass, 1 fail, 2 could not verify.
#>
param(
    [ValidateSet('run', 'listener')][string]$Role = 'run',
    [string]$Station = '',
    [string]$Ready = '',
    [string]$Report = '',
    # The other case: a program holds the clipboard for the whole wait, and the copy must say why it failed.
    [switch]$Held,
    # Exercise TrySetTextAsync on a worker thread (FMSWIN-1439) instead of synchronous TrySetText.
    [switch]$Async
)
$ErrorActionPreference = 'Stop'

Add-Type -TypeDefinition @'
using System; using System.IO; using System.Reflection; using System.Runtime.InteropServices; using System.Text; using System.Threading;
public static class ClipLab {
    [DllImport("user32.dll", CharSet=CharSet.Unicode, SetLastError=true)] static extern IntPtr CreateWindowStationW(string n, uint f, uint a, IntPtr s);
    [DllImport("user32.dll", CharSet=CharSet.Unicode, SetLastError=true)] static extern IntPtr OpenWindowStationW(string n, bool i, uint a);
    [DllImport("user32.dll", SetLastError=true)] static extern bool SetProcessWindowStation(IntPtr h);
    [DllImport("user32.dll", CharSet=CharSet.Unicode, SetLastError=true)] static extern bool GetUserObjectInformationW(IntPtr h, int i, StringBuilder b, int len, out int need);
    [DllImport("user32.dll", CharSet=CharSet.Unicode, SetLastError=true)] static extern IntPtr CreateDesktopW(string n, IntPtr d, IntPtr m, uint f, uint a, IntPtr s);
    [DllImport("user32.dll", CharSet=CharSet.Unicode, SetLastError=true)] static extern IntPtr OpenDesktopW(string n, uint f, bool i, uint a);
    [DllImport("user32.dll", SetLastError=true)] static extern bool SetThreadDesktop(IntPtr h);
    [DllImport("user32.dll", CharSet=CharSet.Unicode, SetLastError=true)] static extern IntPtr CreateWindowExW(uint e, string c, string n, uint s, int x, int y, int w, int h, IntPtr p, IntPtr m, IntPtr i, IntPtr l);
    [DllImport("user32.dll")] static extern bool OpenClipboard(IntPtr h);
    [DllImport("user32.dll")] static extern bool CloseClipboard();
    [DllImport("user32.dll")] static extern IntPtr GetClipboardData(uint f);
    [DllImport("kernel32.dll")] static extern IntPtr GlobalLock(IntPtr h);
    [DllImport("kernel32.dll")] static extern bool GlobalUnlock(IntPtr h);
    [DllImport("user32.dll")] static extern uint GetClipboardSequenceNumber();

    const uint AllAccess = 0x10000000;
    static Exception Fail(string what) { return new InvalidOperationException(what + " failed, error " + Marshal.GetLastWin32Error()); }

    public static string CreateStation() {
        IntPtr station = CreateWindowStationW(null, 0, AllAccess, IntPtr.Zero);
        if (station == IntPtr.Zero) throw Fail("CreateWindowStation");
        var name = new StringBuilder(256); int need;
        if (!GetUserObjectInformationW(station, 2, name, 512, out need)) throw Fail("GetUserObjectInformation");
        if (!SetProcessWindowStation(station)) throw Fail("SetProcessWindowStation");
        if (CreateDesktopW("kitclip", IntPtr.Zero, IntPtr.Zero, 0, AllAccess, IntPtr.Zero) == IntPtr.Zero) throw Fail("CreateDesktop");
        return name.ToString();
    }

    static void Join(string name) {
        IntPtr station = OpenWindowStationW(name, false, AllAccess);
        if (station == IntPtr.Zero || !SetProcessWindowStation(station)) throw Fail("join window station");
    }

    static void OnDesktop(Action body) {
        Exception failure = null;
        var thread = new Thread(() => {
            try {
                IntPtr desktop = OpenDesktopW("kitclip", 0, false, AllAccess);
                if (desktop == IntPtr.Zero || !SetThreadDesktop(desktop)) throw Fail("join desktop");
                body();
            } catch (Exception ex) { failure = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
        if (!thread.Join(8000)) throw new TimeoutException("the clipboard thread did not return");
        if (failure != null) throw failure;
    }

    // Writes "<length of the text read>" per change; the first read that sees the whole text ends the wait.
    public static void Listen(string station, string ready, string report) {
        Join(station);
        OnDesktop(() => {
            IntPtr window = CreateWindowExW(0, "STATIC", null, 0, 0, 0, 0, 0, new IntPtr(-3), IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
            if (window == IntPtr.Zero) throw Fail("listener window");
            uint before = GetClipboardSequenceNumber();
            File.WriteAllText(ready, "ready");
            {
                // Spins instead of waiting for WM_CLIPBOARDUPDATE: the earliest a listener can possibly ask.
                var clock = System.Diagnostics.Stopwatch.StartNew();
                while (GetClipboardSequenceNumber() == before) { if (clock.ElapsedMilliseconds > 6000) return; }
                for (int i = 0; i < 100; i++) {
                    if (!OpenClipboard(window)) { Thread.Sleep(5); continue; }
                    int length = -1;
                    try {
                        IntPtr handle = GetClipboardData(13);
                        if (handle != IntPtr.Zero) {
                            IntPtr locked = GlobalLock(handle);
                            if (locked != IntPtr.Zero) { length = Marshal.PtrToStringUni(locked).Length; GlobalUnlock(handle); }
                        }
                    } finally { CloseClipboard(); }
                    if (length > 0) { File.WriteAllText(report, length.ToString()); return; }
                    break;
                }
            }
        });
    }

    // Opens the clipboard on a thread of its own and keeps it until the process ends.
    public static void Hold() {
        var held = new ManualResetEventSlim(false);
        var thread = new Thread(() => {
            SetThreadDesktop(OpenDesktopW("kitclip", 0, false, AllAccess));
            IntPtr window = CreateWindowExW(0, "STATIC", null, 0, 0, 0, 0, 0, new IntPtr(-3), IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
            if (OpenClipboard(window)) held.Set();
            Thread.Sleep(Timeout.Infinite);
        });
        thread.IsBackground = true;
        thread.Start();
        if (!held.Wait(2000)) throw new InvalidOperationException("could not hold the clipboard");
    }

    public static string Copy(MethodInfo method, string text) {
        string outcome = null;
        OnDesktop(() => {
            var args = new object[] { text, false, null };
            var ok = (bool)method.Invoke(null, args);
            outcome = ok ? "" : "False: " + args[2];
        });
        return outcome;
    }

    public static string CopyAsync(Type kitType, MethodInfo asyncMethod, string text) {
        string outcome = null;
        OnDesktop(() => {
            int callerThread = Thread.CurrentThread.ManagedThreadId;
            int workerThread = callerThread;
            var placerProp = kitType.GetProperty("Placer", BindingFlags.NonPublic | BindingFlags.Static);
            if (placerProp == null) throw new InvalidOperationException("KitClipboard.Placer missing");
            var placeMethod = kitType.GetMethod("Place", BindingFlags.NonPublic | BindingFlags.Static);
            if (placeMethod == null) throw new InvalidOperationException("KitClipboard.Place missing");
            Func<string, bool, string> spy = (t, secret) => {
                workerThread = Thread.CurrentThread.ManagedThreadId;
                return (string)placeMethod.Invoke(null, new object[] { t, secret });
            };
            placerProp.SetValue(null, spy);
            try {
                var task = (System.Threading.Tasks.Task)asyncMethod.Invoke(null, new object[] { text, false });
                if (!task.Wait(8000)) throw new TimeoutException("TrySetTextAsync did not complete");
                object result = task.GetType().GetProperty("Result").GetValue(task);
                bool ok = (bool)result.GetType().GetField("Succeeded", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(result);
                string failure = (string)result.GetType().GetField("Failure", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(result);
                if (workerThread == callerThread) throw new InvalidOperationException("TrySetTextAsync ran Place on the calling thread");
                outcome = ok ? "" : "False: " + failure;
            } finally {
                placerProp.SetValue(null, null);
            }
        });
        return outcome;
    }
}
'@

if ($Role -eq 'listener') {
    [ClipLab]::Listen($Station, $Ready, $Report)
    exit 0
}

$root = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
$work = Join-Path ([IO.Path]::GetTempPath()) "kit-clipboard-$PID"
. (Join-Path $root 'scripts\lib\FileDoCli.ps1')
$listener = $null
try {
    New-FileDoDirectory -Path $work | Out-Null
    $sdk = (Get-FileDoDirectories -Path "$env:ProgramFiles\dotnet\sdk" |
        Where-Object { Test-FileDoPath -Path "$($_.fullPath)\Roslyn\bincore\vbc.dll" -PathType Leaf } |
        Sort-Object { [version](($_.name -split '-')[0]) } | Select-Object -Last 1).fullPath
    $packs = foreach ($pack in 'Microsoft.NETCore.App.Ref', 'Microsoft.WindowsDesktop.App.Ref') {
        (Get-FileDoDirectories -Path "$env:ProgramFiles\dotnet\packs\$pack" -Name '10.*' |
            Sort-Object { [version]$_.name } | Select-Object -Last 1).fullPath + '\ref\net10.0'
    }
    $twice = 'WindowsBase.dll', 'System.Drawing.dll', 'Microsoft.VisualBasic.dll'
    $refs = @(Get-FileDoFiles -Path $packs[0] -Name '*.dll' -Depth 1 | Where-Object { $twice -notcontains $_.name }) + @(Get-FileDoFiles -Path $packs[1] -Name '*.dll' -Depth 1)
    $kitProjXml = [xml](Read-FileDoText -Path (Join-Path $root 'src\UiKit\Sza.UiKit.vbproj'))
    $guardRef = @($kitProjXml.SelectNodes("//PackageReference[@Include='Sza.ClipboardGuard']")) | Select-Object -First 1
    if (-not $guardRef -or -not $guardRef.Version) { 'KitClipboardListener: COULD NOT VERIFY - Sza.ClipboardGuard pin missing in Sza.UiKit.vbproj'; exit 2 }
    $guardVer = [string]$guardRef.Version
    $guardVerNorm = (@($guardVer.Split('.') | ForEach-Object { if ($_ -match '^\d+$') { [long]$_ } else { $_ } }) -join '.')
    $guardVersions = @($guardVer, $guardVerNorm) | Select-Object -Unique
    $guardDllCandidates = [System.Collections.Generic.List[string]]::new()
    foreach ($gv in $guardVersions) {
        $guardDllCandidates.Add((Join-Path $root "packages\Sza.ClipboardGuard.$gv\lib\net10.0-windows7.0\Sza.ClipboardGuard.dll"))
    }
    $gpOut = & dotnet nuget locals global-packages -l 2>$null
    if ($LASTEXITCODE -eq 0) {
        foreach ($line in $gpOut) {
            if ($line -is [string] -and $line.StartsWith('global-packages:', [StringComparison]::Ordinal)) {
                $gpRoot = $line.Substring('global-packages:'.Length).Trim()
                foreach ($gv in $guardVersions) {
                    $guardDllCandidates.Add((Join-Path $gpRoot "sza.clipboardguard\$($gv.ToLowerInvariant())\lib\net10.0-windows7.0\Sza.ClipboardGuard.dll"))
                }
            }
        }
    }
    $workGuardDll = Join-Path $work 'Sza.ClipboardGuard.dll'
    $foundGuardDll = $guardDllCandidates | Where-Object { Test-FileDoPath -Path $_ -PathType Leaf } | Select-Object -First 1
    if ($foundGuardDll) {
        Copy-FileDoItem -Source $foundGuardDll -Destination $workGuardDll -Replace -Permanent
    } else {
        $nupkg = @($guardVersions | ForEach-Object { Join-Path $root "packages\clipboardguard\Sza.ClipboardGuard.$_.nupkg" } |
            Where-Object { Test-FileDoPath -Path $_ -PathType Leaf }) | Select-Object -First 1
        if (-not $nupkg) { "KitClipboardListener: COULD NOT VERIFY - Sza.ClipboardGuard $guardVer assembly not found"; exit 2 }
        Expand-FileDoArchiveEntry -ArchivePath $nupkg -EntryPath 'lib/net10.0-windows7.0/Sza.ClipboardGuard.dll' -Destination $workGuardDll -Replace
    }
    $dll = Join-Path $work 'KitClipboardUnderTest.dll'
    $lines = @('-nologo', '-target:library', "-out:`"$dll`"", '-nostdlib', "-sdkpath:`"$($packs[0])`"", '-vbruntime-',
        '-optionstrict+', '-rootnamespace:Sza.UiKit', '-imports:Microsoft.VisualBasic,System,System.Collections.Generic') +
        @($refs | ForEach-Object { "-r:`"$($_.fullPath)`"" }) + "-r:`"$workGuardDll`"" + "`"$root\src\UiKit\Dialogs\KitClipboard.vb`""
    [void](Write-FileDoText -Path "$work\vbc.rsp" -Text (($lines -join "`r`n") + "`r`n") -Replace)
    $compiled = & dotnet "$sdk\Roslyn\bincore\vbc.dll" "@$work\vbc.rsp"
    if ($LASTEXITCODE -ne 0) { $compiled; 'KitClipboardListener: COULD NOT VERIFY - compile failed'; exit 2 }

    [void][Reflection.Assembly]::LoadFrom($workGuardDll)
    $type = [Reflection.Assembly]::LoadFrom($dll).GetType('Sza.UiKit.Dialogs.KitClipboard', $true)
    $flags = [Reflection.BindingFlags]'NonPublic,Static'
    $method = $type.GetMethods($flags) | Where-Object { $_.Name -eq 'TrySetText' -and $_.GetParameters().Count -eq 3 }
    $asyncMethod = $type.GetMethod('TrySetTextAsync', $flags)

    $station = [ClipLab]::CreateStation()
    if ($Held) {
        [ClipLab]::Hold()
        $outcome = if ($Async) { [ClipLab]::CopyAsync($type, $asyncMethod, 'text') } else { [ClipLab]::Copy($method, 'text') }
        if ($outcome -notlike 'False: another program held the clipboard*') { "KitClipboardListener: FAIL - held clipboard gave '$outcome'"; exit 1 }
        "KitClipboardListener: PASS - $outcome"
        exit 0
    }
    $ready = "$work\ready"; $report = "$work\report"
    $listener = Start-Process pwsh -PassThru -WindowStyle Hidden -ArgumentList '-NoProfile', '-File', "`"$PSCommandPath`"",
        '-Role', 'listener', '-Station', $station, '-Ready', "`"$ready`"", '-Report', "`"$report`"" # Native: requires Process handle for WaitForExit(3000) / Kill
    [void](Wait-FileDoPath -Path $ready -Condition 'exists' -Timeout '5s')
    if (-not (Test-FileDoPath -Path $ready -PathType Leaf)) { 'KitClipboardListener: COULD NOT VERIFY - the listener did not start'; exit 2 }

    $text = (1..10000 | ForEach-Object { "line $_" }) -join "`r`n"
    $clock = [Diagnostics.Stopwatch]::StartNew()
    $outcome = if ($Async) { [ClipLab]::CopyAsync($type, $asyncMethod, $text) } else { [ClipLab]::Copy($method, $text) }
    $took = $clock.ElapsedMilliseconds
    if (-not $listener.WaitForExit(3000)) { "KitClipboardListener: FAIL - the listener read nothing; copy: '$outcome'"; exit 1 }
    $read = if (Test-FileDoPath -Path $report -PathType Leaf) { [int](Read-FileDoText -Path $report) } else { -1 }
    if ($outcome -ne '' -or $read -ne $text.Length) {
        "KitClipboardListener: FAIL - copy: '$outcome', listener read $read of $($text.Length) characters"; exit 1
    }
    "KitClipboardListener: PASS - copy landed in $took ms, the listener read $read characters"
    exit 0
}
catch {
    "KitClipboardListener: COULD NOT VERIFY - $($_.Exception.Message)"
    exit 2
}
finally {
    if ($listener -and -not $listener.HasExited) {
        try { [void](Stop-FileDoProcess -ProcessId $listener.Id -Tree -Force -Wait '3s') } catch { $listener.Kill($true) }
    }
}
