<#
.SYNOPSIS
    Opens a local .html file in the REAL mainline viewer, with the optional HTML viewer off and
    then on, and judges what the Runtime did about it (specification 275, work package W10).

.DESCRIPTION
    The unit tests of the HTML viewer never meet a real WebView2 Runtime, a real window or the real
    life cycle of a user-data folder; only this does. Each scene reads facts from outside the viewer
    process - the folder tree under %LOCALAPPDATA%\SZA\FastMediaSorter\documents\webview, the process
    table, the modules loaded by the viewer, the accessibility tree of its window - and says PASS,
    FAIL or COULD NOT VERIFY with the reason:

      S1  feature OFF (the default): the fixture opens as the source preview, no user-data folder
          is created, no msedgewebview2.exe is a descendant of the viewer, WebView2Loader.dll is
          never loaded (AC-1: "initializes no HTML runtime").
      S2  feature ON, online pages OFF: the fixture opens in the HTML view - an owned
          documents\webview\local\<guid> folder appears (and none under online\), an
          msedgewebview2.exe descendant of the viewer runs on exactly that folder, and the HTML
          view's document panel (an owned window named 'Просмотр HTML-страницы') is on screen.
      S3  after the viewer closes: every folder the run created is gone. The code promises two
          routes (HtmlRuntimeService): deleted when the browser process exits with no controller
          left, else swept by the NEXT launch (BeginLaunchSweep from Main_Form_Shown, whether or not
          the viewer is switched on; this scene relaunches with the HTML view). It accepts either
          and says which one happened; a folder that survives both is a FAIL.
      S4  a second fixture with a remote <img> and a <script> is forwarded into the running viewer
          (single instance): the page still opens in the HTML view. Nothing sniffs the network.
      S5  offline egress (H07, AC-4): a page whose 29 probe URLs (images, CSS, @import, fonts, frames,
          objects, media, prefetch/preconnect, form, ping, a meta refresh and a <base>) point at a loopback
          listener owned by this script or at host names made up for the run is opened with the online
          pages OFF. The listener must record nothing. The same pages opened unrestricted in headless Edge
          are the positive control - without them a silent listener proves nothing, and the scene says
          COULD NOT VERIFY. The Windows DNS cache is read as well when its self-test shows it can see a
          resolved probe name (Chromium's own resolver usually bypasses it, and then it is "not judged").
      S6  the defect S3 found: a profile folder a killed viewer left behind is swept by the next launch
          even though the HTML viewer is switched OFF.
      S7  paging and file release (H09 form half, H12): with IncludeDocumentInNavigation lent on, a posted
          Space and the rows' Previous/Next file items (the document panel does not carry them, 280
          section 4) page between .html files; the shown page and the
          css/image it links can be opened exclusively and renamed (nothing holds them); a posted Delete
          (ConfirmDelete never, no Recycle Bin: lent) removes the shown page and the next one comes up in
          the HTML view. Keys are WM_KEYDOWN/WM_KEYUP posted to the viewer's own window; items go through
          UI Automation. Nothing is typed or clicked, so nothing can land in another application.
      S8  document panel zoom on the real Runtime (H10): Zoom in, the zoom value item (reset), Zoom out,
          read from the page heading's rectangle in the accessibility tree.
      S9  panel find on the real Runtime (H10): pressing the find item opens the panel's in-place
          editor (a real text box laid over the item), the term is typed through the Value pattern and
          confirmed by an Enter posted to that box - three matches far apart, Enter steps x4 and wraps,
          Shift+Enter goes back; read from the scroll position of the heading. The match-count readout
          carries its text in the accessible name ('Совпадения: 1 из 3'), so it is reported, not judged.
      S10 keys typed while the PAGE has the focus (H09 page half, AC-5): focus enters the page through UI
          Automation (the page's document element), the document panel's context readout must switch to the
          document; keys are posted to the page's Chrome_WidgetWin_1 window (Chromium's keyboard window;
          the Chrome_RenderWidgetHostHWND child can hold the focus but drops posted keys). End must scroll
          the page (the positive control that a posted key reaches it); N, B, Space, 1 and Delete must
          leave the shown file, its folder and slot 1 untouched; Escape must return to the file keys,
          after which a canvas Space pages to the next file. A posted Escape does not always take effect
          (4 of 11 runs on 2026-10-29) although the other keys always do: then the visible return action
          is used and the scene answers COULD NOT VERIFY, leaving Escape to a real keyboard.
      S11 move and copy against an open page (H12): Shift + top-row 2 copies the page into slot 2 (Shift is
          lent to the viewer's input queue for that one posted key) and advances; 1 moves the next page
          into slot 1, another page comes up in the HTML view, and the linked stylesheet stays put.
      S12 print, browser hand-off, source (H14): Print opens the browser's own print dialog (a Chromium
          Cancel button that was not there before) and Cancel closes it with the page still shown; Open in
          browser starts the resolved https browser on the page (a top-level window of another process
          takes the page's unique title - that browser tab stays open); Show source leaves the HTML view
          and the document panel goes with it.
    The document panel and the rows are addressed through Invoke-ViewerItem: items are found by their
    localized accessible names in the viewer's own windows (the main window, the panel, the rows, the
    menu popups) and pressed through the Invoke pattern, or by a click posted to the item's own window
    at the centre of its accessible rectangle - nothing is typed or clicked anywhere else. The panels
    never fade during the run: the 'keep visible for all' setting (ChromePinned) is lent on, because an
    unpinned panel would fade on its own countdown between two commands hours apart. An item collapsed
    into the panel's '»' overflow is reached by opening the overflow first; the panel itself is found
    by its window title (the reader's accessible name), not by a toolbar control type - there is no
    toolbar any more (specification 280).

    NOT covered, and said so: the mouse, IME and dead keys, Ctrl chords typed in the page, the .html
    association pointing back to the app, light/dark/high contrast, DPI as a judged row, RTL/CJK, a second
    monitor, a screen reader and touch (H17), a machine without the Runtime.

    A screenshot of the viewer's window rectangle per scene is kept in WorkDir as evidence for a person;
    it is not judged, and it is a screen grab, so it can show whatever else sits over that rectangle -
    keep WorkDir out of anything shared.

    The viewer is a COPY: pass -ExePath of a build made in a scratch folder
    (dotnet build src\Modern\FastMediaSorter.Modern.vbproj -c Debug -o <dir>), or leave it out to use
    bin\Release\FastMediaSorter_LITE.exe. The viewer writes its settings and state into the owner's
    registry key HKCU\Software\VB and VBA Program Settings\SZA\FastMediaSorter, so that key is
    exported first, the HTML preferences are lent for the run, and the key is deleted and imported
    back last; a second export is compared byte for byte with the first. The history limit is lent as
    0 so the run leaves no reading history behind. Fixtures live in WorkDir, never in the repository.

    Never part of a default run, never part of -Integration: it opens windows and starts a browser
    (owner decision, as for OcrOverlayScenes). Run it by hand or with scripts\Run-AllTests.ps1
    -HtmlScenes.

.PARAMETER ExePath
    The mainline viewer to drive. Default: bin\Release\FastMediaSorter_LITE.exe.

.PARAMETER WorkDir
    Fixtures, screenshots and the settings export. Default: %TEMP%\fms-html-scenes.

.PARAMETER SettleSeconds
    How long a scene waits after the window shows the file before it reads the facts.

.PARAMETER StartTimeoutSeconds
    How long a cold Runtime may take to start before the scene gives up.

.PARAMETER Only
    Scene ids to run, e.g. -Only S5,S7 (default: all). S1-S4 are one chain and run together when any of
    them is named.

.OUTPUTS
    Exit codes (CHECK-VERDICT): 0 = every scene passed. 1 = a scene failed. 2 = could not verify: no
    interactive (unlocked) desktop, no WebView2 Runtime, a viewer already running (its settings and
    the single-instance mutex would win), no viewer exe or none with the HTML payload, the settings
    key could not be saved, a scene could not run, or the key was not restored byte for byte.
    The last line is the verdict, `HtmlViewerScenes: <WORD> (..)`.
#>
[CmdletBinding()]
param(
    [string]$ExePath = '',
    [string]$WorkDir = (Join-Path $env:TEMP 'fms-html-scenes'),
    [int]$SettleSeconds = 8,
    [int]$StartTimeoutSeconds = 45,
    [string[]]$Only = @()
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

                       # ..\Integration -> ..\tests -> the repository root
$repoRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$callerPwd = (Get-Location).ProviderPath
$ExePath = if ($ExePath) { [IO.Path]::GetFullPath($ExePath, $callerPwd) } else { Join-Path $repoRoot 'bin\Release\FastMediaSorter_LITE.exe' }
$WorkDir = [IO.Path]::GetFullPath($WorkDir, $callerPwd)
. (Join-Path $repoRoot 'scripts\lib\Verdict.ps1')
. (Join-Path $repoRoot 'scripts\lib\FileDoCli.ps1')
. (Join-Path $repoRoot 'scripts\lib\ViewerLog.ps1')
$check = 'HtmlViewerScenes'
$allScenes = 'S1', 'S2', 'S3', 'S4', 'S5', 'S6', 'S7', 'S8', 'S9', 'S10', 'S11', 'S12'
# -Only S5,S7 runs just those; S1-S4 are one chain (S4 needs the viewer S2 left, S3 the folders S2 made).
# (`pwsh -File x.ps1 -Only S5,S6` hands over ONE string "S5,S6", so it is split here)
$Only = @($Only | ForEach-Object { $_ -split ',' } | Where-Object { $_ })
function Want([string]$Id) { return ($Only.Count -eq 0) -or ($Only -contains $Id) }

# An unexpected terminating error before the run starts must not surface as exit 1 (a failed check).
trap {
    Write-Host "  $($_.Exception.Message)"
    Exit-Verdict $check 2 'the harness itself failed'
}

Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public class FmsRect { public int Left, Top, Right, Bottom; }
public static class FmsHtmlScenesNative {
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    [DllImport("user32.dll", SetLastError = true)] static extern IntPtr OpenInputDesktop(uint flags, bool inherit, uint access);
    [DllImport("user32.dll")] static extern bool CloseDesktop(IntPtr desktop);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr window, out RECT rect);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr window);
    [DllImport("user32.dll")] static extern bool PostMessageW(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] static extern uint MapVirtualKeyW(uint code, uint mapType);
    public static void DpiAware() { SetProcessDPIAware(); }
    // A key as a posted WM_KEYDOWN/WM_KEYUP pair to ONE window: it can never land in another application
    // (SendKeys and AppActivate can), and the form's own key handling sees it like a typed key.
    public static void PostKey(IntPtr window, int vk) {
        uint scan = MapVirtualKeyW((uint)vk, 0);
        IntPtr down = (IntPtr)(long)(1u | (scan << 16));
        IntPtr up = (IntPtr)(long)(1u | (scan << 16) | (1u << 30) | (1u << 31));
        PostMessageW(window, 0x0100, (IntPtr)vk, down);
        PostMessageW(window, 0x0101, (IntPtr)vk, up);
    }
    // The input desktop is "Default" only while the workstation is unlocked and a user is at it.
    public static bool InputDesktopIsUsable() {
        IntPtr d = OpenInputDesktop(0, false, 0x0100);   // DESKTOP_SWITCHDESKTOP
        if (d == IntPtr.Zero) return false;
        CloseDesktop(d);
        return true;
    }
    public static FmsRect WindowRect(IntPtr window) {
        RECT r;
        if (window == IntPtr.Zero || IsIconic(window) || !GetWindowRect(window, out r)) return null;
        return new FmsRect { Left = r.Left, Top = r.Top, Right = r.Right, Bottom = r.Bottom };
    }

    // --- S10-S12: the page's own windows, the focus inside them, Shift held for one posted key -------
    delegate bool EnumProc(IntPtr window, IntPtr data);
    [StructLayout(LayoutKind.Sequential)] struct GUITHREADINFO {
        public int cbSize, flags;
        public IntPtr hwndActive, hwndFocus, hwndCapture, hwndMenuOwner, hwndMoveSize, hwndCaret;
        public RECT rcCaret;
    }
    [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr parent, EnumProc callback, IntPtr data);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc callback, IntPtr data);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassNameW(IntPtr window, System.Text.StringBuilder name, int size);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowTextW(IntPtr window, System.Text.StringBuilder text, int size);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window, out uint pid);
    [DllImport("user32.dll")] static extern bool GetGUIThreadInfo(uint thread, ref GUITHREADINFO info);
    [DllImport("user32.dll")] static extern bool AttachThreadInput(uint attach, uint to, bool on);
    [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
    [DllImport("user32.dll")] static extern bool GetKeyboardState(byte[] state);
    [DllImport("user32.dll")] static extern bool SetKeyboardState(byte[] state);
    [DllImport("user32.dll")] static extern bool PeekMessageW(out MSG msg, IntPtr window, uint min, uint max, uint remove);
    [StructLayout(LayoutKind.Sequential)] struct MSG { public IntPtr hwnd; public uint message; public IntPtr wParam, lParam; public uint time; public int x, y; }

    static string ClassOf(IntPtr w) { var b = new System.Text.StringBuilder(256); GetClassNameW(w, b, b.Capacity); return b.ToString(); }
    static string TextOf(IntPtr w) { var b = new System.Text.StringBuilder(512); GetWindowTextW(w, b, b.Capacity); return b.ToString(); }
    public static int PidOf(IntPtr w) { uint pid; GetWindowThreadProcessId(w, out pid); return (int)pid; }

    // Every child window of $parent, cross-process ones included: "hwnd|class|pid".
    public static string[] ChildWindows(IntPtr parent) {
        var list = new System.Collections.Generic.List<string>();
        EnumChildWindows(parent, (w, d) => { list.Add(((long)w).ToString() + "|" + ClassOf(w) + "|" + PidOf(w)); return true; }, IntPtr.Zero);
        return list.ToArray();
    }
    // Visible top-level windows: "hwnd|class|pid|title".
    public static string[] TopLevelWindows() {
        var list = new System.Collections.Generic.List<string>();
        EnumWindows((w, d) => { if (IsWindowVisible(w)) list.Add(((long)w).ToString() + "|" + ClassOf(w) + "|" + PidOf(w) + "|" + TextOf(w)); return true; }, IntPtr.Zero);
        return list.ToArray();
    }
    // The window that holds the keyboard focus on the GUI thread that owns $window (zero when none).
    public static IntPtr FocusOf(IntPtr window) {
        uint pid;
        uint thread = GetWindowThreadProcessId(window, out pid);
        var info = new GUITHREADINFO();
        info.cbSize = Marshal.SizeOf(typeof(GUITHREADINFO));
        if (thread == 0 || !GetGUIThreadInfo(thread, ref info)) return IntPtr.Zero;
        return info.hwndFocus;
    }
    public static string Describe(IntPtr w) { return w == IntPtr.Zero ? "(none)" : ClassOf(w) + " of pid " + PidOf(w); }
    // A posted key with Shift down for the receiving thread: a posted message carries no modifier state, and
    // the receiver reads Shift through GetKeyState, so the key state is lent for the time the key takes to be
    // handled - by attaching to the receiver's input queue, as ControlSend tools do - and then put back.
    public static bool PostShiftedKey(IntPtr window, int vk, int holdMs) {
        MSG m; PeekMessageW(out m, IntPtr.Zero, 0, 0, 0);   // this thread needs a message queue to attach
        uint pid;
        uint target = GetWindowThreadProcessId(window, out pid);
        uint self = GetCurrentThreadId();
        if (target == 0 || !AttachThreadInput(self, target, true)) return false;
        try {
            byte[] state = new byte[256];
            if (!GetKeyboardState(state)) return false;
            byte[] saved = (byte[])state.Clone();
            state[0x10] |= 0x80; state[0xA0] |= 0x80;
            SetKeyboardState(state);
            try {
                PostKey(window, vk);
                System.Threading.Thread.Sleep(holdMs);
            } finally { SetKeyboardState(saved); }
            return true;
        } finally { AttachThreadInput(self, target, false); }
    }
    [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
    [DllImport("user32.dll")] static extern bool ScreenToClient(IntPtr window, ref POINT point);
    // A left click posted to ONE window at a screen point (no cursor move, no input to anything else).
    public static void PostClick(IntPtr window, int screenX, int screenY) {
        POINT p; p.X = screenX; p.Y = screenY;
        ScreenToClient(window, ref p);
        IntPtr at = (IntPtr)(long)((p.X & 0xFFFF) | ((p.Y & 0xFFFF) << 16));
        PostMessageW(window, 0x0201, (IntPtr)1, at);   // WM_LBUTTONDOWN, MK_LBUTTON
        PostMessageW(window, 0x0202, IntPtr.Zero, at);  // WM_LBUTTONUP
    }
}
'@
[FmsHtmlScenesNative]::DpiAware()
Add-Type -TypeDefinition @'
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
// A loopback TCP listener that accepts on its own thread and reads each connection's first request line on a
// thread of its own, so a connection Chromium opens and drops at once is still recorded as it happens.
public sealed class FmsProbeListener : IDisposable {
    readonly TcpListener listener;
    readonly ConcurrentQueue<string> seen = new ConcurrentQueue<string>();
    volatile bool stopping;
    public int Port { get { return ((IPEndPoint)listener.LocalEndpoint).Port; } }
    public FmsProbeListener() {
        listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        new Thread(AcceptLoop) { IsBackground = true }.Start();
    }
    void AcceptLoop() {
        while (!stopping) {
            try {
                TcpClient client = listener.AcceptTcpClient();
                new Thread(() => Handle(client)) { IsBackground = true }.Start();
            } catch { if (stopping) return; }
        }
    }
    void Handle(TcpClient client) {
        string line = "(connected, sent no request)";
        try {
            client.ReceiveTimeout = 1500;
            byte[] buffer = new byte[512];
            int n = client.GetStream().Read(buffer, 0, buffer.Length);
            if (n > 0) line = Encoding.ASCII.GetString(buffer, 0, n).Split('\n')[0].Trim();
        } catch { }
        seen.Enqueue(line);
        try { client.Close(); } catch { }
    }
    public string[] Drain() {
        List<string> list = new List<string>();
        string s;
        while (seen.TryDequeue(out s)) list.Add(s);
        return list.ToArray();
    }
    public void Dispose() { stopping = true; try { listener.Stop(); } catch { } }
}
'@

$edgeClient = '{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}'
$regKey     = 'HKCU\Software\VB and VBA Program Settings\SZA\FastMediaSorter'
$regPath    = 'HKCU:\Software\VB and VBA Program Settings\SZA\FastMediaSorter'
$localApp   = [Environment]::GetFolderPath('LocalApplicationData')
$udfRoot    = Join-Path $localApp 'SZA\FastMediaSorter\documents\webview'
$exeDir     = Split-Path -Parent $ExePath

# The document panel's window title (the reader's accessible name) and its '»' overflow item. The
# scene drives the Russian UI the owner's language key selects; another language cannot be driven by name.
$panelName         = 'Просмотр HTML-страницы'
$panelOverflowName = 'Ещё - кнопки, не поместившиеся в строку.'   # as ChromeSurface.vb names the '»' item (the old text said "в строке")

# --- could-not-verify gates: nothing is touched before all of them hold ---------------------

Write-Subject $check "$ExePath, fixtures and evidence in $WorkDir"

if (-not [Environment]::UserInteractive -or -not [FmsHtmlScenesNative]::InputDesktopIsUsable()) {
    Exit-Verdict $check 2 'no interactive desktop (a service session or a locked workstation)'
}
if (-not (Test-FileDoPath -Path $ExePath)) {
    Exit-Verdict $check 2 "no viewer at $ExePath - build one first (see -ExePath)"
}
if ((Split-Path -Leaf $ExePath) -ne 'FastMediaSorter_LITE.exe') {
    Exit-Verdict $check 2 'only the mainline FastMediaSorter_LITE.exe has an HTML viewer; the net48 x86 exe is out of scope'
}
if (-not (Test-FileDoPath -Path (Join-Path $exeDir 'webview2\win-x64\WebView2Loader.dll'))) {
    Exit-Verdict $check 2 "no webview2\win-x64\WebView2Loader.dll beside $ExePath - a build without the HTML viewer payload"
}
$runtimeVersion = ''
foreach ($hive in 'HKLM:\SOFTWARE\WOW6432Node', 'HKLM:\SOFTWARE', 'HKCU:\SOFTWARE') {
    $key = "$hive\Microsoft\EdgeUpdate\Clients\$edgeClient"
    $pv = try { Get-FileDoRegistryValue -Key $key -Name 'pv' } catch { $null }
    if ($pv) { $runtimeVersion = [string]$pv; break }
}
if (-not $runtimeVersion) {
    Exit-Verdict $check 2 'no Microsoft Edge WebView2 Runtime is registered (EdgeUpdate client key has no pv)'
}
if ((Test-FileDoProcessRunning -Name 'FastMediaSorter_LITE') -or (Test-FileDoProcessRunning -Name 'FastMediaSorter_x86')) {
    Exit-Verdict $check 2 'a viewer is already running - stop it first, or its settings and the single-instance mutex win'
}
if (Test-FileDoProcessRunning -Name 'FastMediaSorterCompanion') {
    Write-Host 'Note: the Share Manager is running; it shares the settings hive and could write to it during the run.'
}

New-FileDoDirectory -Path $WorkDir | Out-Null
$exeVersion = (Get-Item -LiteralPath $ExePath).VersionInfo.FileVersion # Native: PE FileVersion metadata not in Get-FileDoInfo
Write-Host "Runtime $runtimeVersion; viewer $exeVersion"

# --- fixtures ------------------------------------------------------------------------------

$fixtureA = Join-Path $WorkDir 'fixtures\a\scene-a.html'
$fixtureB = Join-Path $WorkDir 'fixtures\b\scene-b.html'
New-FileDoDirectory -Path (Split-Path -Parent $fixtureA), (Split-Path -Parent $fixtureB) | Out-Null
$markerA = 'FMS-HTML-FIXTURE-275 rendered heading'
$markerB = 'FMS-HTML-FIXTURE-275-B remote image and script'
[void](Write-FileDoText -Path $fixtureA -Text @"
<!DOCTYPE html>
<html lang="en"><head><meta charset="utf-8"><title>FMS HTML scene A</title>
<style>body{font:30px "Segoe UI",sans-serif;background:#fff3c4;color:#1a1a1a;margin:48px}h1{color:#0a4d8c}</style></head>
<body><h1>$markerA</h1>
<p>Read as a styled page, not as markup: the HTML view is on.</p></body></html>
"@ -Replace)
[void](Write-FileDoText -Path $fixtureB -Text @'
<!DOCTYPE html>
<html lang="en"><head><meta charset="utf-8"><title>FMS HTML scene B</title>
<style>body{font:30px "Segoe UI",sans-serif;background:#d9f2d9;color:#1a1a1a;margin:48px}h1{color:#14532d}</style></head>
<body><h1>FMS-HTML-FIXTURE-275-B remote image and script</h1>
<p>An image from https://example.invalid and a script sit in this page.</p>
<img src="https://example.invalid/x.png" alt="remote image" width="64" height="64">
<script>document.title = 'SCRIPT-RAN';</script></body></html>
'@ -Replace)

# --- helpers -------------------------------------------------------------------------------

function Wait-Until([scriptblock]$Condition, [int]$TimeoutSeconds, [int]$StepMs = 300) {
    $deadline = [DateTime]::UtcNow.AddSeconds($TimeoutSeconds)
    while ([DateTime]::UtcNow -lt $deadline) {
        if (& $Condition) { return $true }
        Start-Sleep -Milliseconds $StepMs # Native: sub-second UI settle / poll loop
    }
    return [bool](& $Condition)
}

# The owned user-data folders: GUID-named children of local\ and online\ (HtmlRuntimeService.OwnedChildren).
function Get-OwnedUdfs([string]$Profile) {
    $dir = Join-Path $udfRoot $Profile
    if (-not (Test-FileDoPath -Path $dir)) { return @() }
    return @(Get-FileDoDirectories -Path $dir -Depth 1 |
        Where-Object { $_.name -match '^[0-9a-f]{32}$' } | ForEach-Object { $_.fullPath })
}

# msedgewebview2.exe processes whose parent chain reaches the viewer. Other applications run their own
# (Windows search does), so a bare process-name test would prove nothing about this viewer.
function Get-WebViewDescendants([int]$RootPid) {
    return @(Get-FileDoProcessDescendants -RootPid $RootPid -Name 'msedgewebview2.exe' | ForEach-Object {
        [pscustomobject]@{ ProcessId = [int]$_.pid; Name = [string]$_.name }
    })
}

function Get-UserDataDir($Process) {
    if (-not $Process.CommandLine) { return '' }
    $m = [regex]::Match($Process.CommandLine, '--user-data-dir=(?:"([^"]+)"|(\S+))')
    if (-not $m.Success) { return '' }
    $v = if ($m.Groups[1].Success) { $m.Groups[1].Value } else { $m.Groups[2].Value }
    $v = $v.TrimEnd('\')
    # WebView2 keeps its profile in <user-data folder>\EBWebView and passes THAT to the browser process;
    # the owned folder is the one above it.
    if ((Split-Path -Leaf $v) -ieq 'EBWebView') { $v = Split-Path -Parent $v }
    return $v
}

# What the viewer recorded as the file it last showed (written when the window closes, so it can only be
# read after Stop-Viewer): the proof, in any build, that it took the fixture from its command line.
function Get-LastShownFile {
    $item = try { Get-FileDoRegistryValue -Key $regPath -Name 'LastPlayedFile' } catch { $null }
    return [string]$item
}

function Update-Viewer($Process) {
    $Process.Refresh()
    return (-not $Process.HasExited)
}

function Get-WindowHandle($Process) {
    $Process.Refresh()
    if ($Process.HasExited) { return [IntPtr]::Zero }
    return $Process.MainWindowHandle
}

# The HTML view's document panel (specification 280): an owned top-level window of the viewer whose
# title is the panel's accessible name ('Просмотр HTML-страницы'); the old ToolStrip caption strip is
# gone. $null when no visible window of $Process carries that title (the panel not built, released,
# or hidden). Owned windows never show in the parent's own UI Automation tree, so they are found by
# their top-level window instead.
function Get-DocumentPanelHandle($Process) {
    foreach ($t in [FmsHtmlScenesNative]::TopLevelWindows()) {
        $p = $t -split '\|', 4
        if ([int]$p[2] -ne $Process.Id) { continue }
        if ($p[3] -eq $script:panelName) { return [IntPtr][long]$p[0] }
    }
    return [IntPtr]::Zero
}

function Find-DocumentPanel($Process) {
    if ((Get-DocumentPanelHandle $Process) -ne [IntPtr]::Zero) { return $script:panelName }
    return $null
}

# The viewer's own windows: the main window and every visible top-level window of its process (the
# document panel, the rows, the window commands, the menu popups), as handle + UI Automation root
# pairs. Every item search runs over all of them: UI Automation does not walk owned forms from the
# parent window.
function Get-ViewerRoots($Process) {
    $roots = @()
    $w = Get-WindowHandle $Process
    if ($w -ne [IntPtr]::Zero) {
        try { $roots += [pscustomobject]@{ Handle = $w; Element = [System.Windows.Automation.AutomationElement]::FromHandle($w) } } catch { }
    }
    foreach ($t in [FmsHtmlScenesNative]::TopLevelWindows()) {
        $p = $t -split '\|', 4
        if ([int]$p[2] -ne $Process.Id) { continue }
        $h = [IntPtr][long]$p[0]
        if ($h -eq $w) { continue }
        try { $roots += [pscustomobject]@{ Handle = $h; Element = [System.Windows.Automation.AutomationElement]::FromHandle($h) } } catch { }
    }
    return $roots
}

# Informational: whether a fact is rendered anywhere in the viewer's own windows - the page in the
# main window, a readout item on the panel or a row. Same shape as Test-RenderedText, but it walks
# the owned windows as well (the panel's context readout and match count live on the panel).
function Test-ViewerText($Process, [string]$Text) {
    foreach ($root in @(Get-ViewerRoots $Process)) {
        try {
            $condition = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty, $Text)
            if ($null -ne $root.Element.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $condition)) { return $true }
        } catch { }
    }
    return $false
}

# A panel or row item pressed the way a screen reader would: through UI Automation, by localized
# accessible name. The Invoke pattern when UI Automation offers one (the items expose their
# default action through accessibility), else a left click posted to the item's own window (the
# surface control the accessibility tree names; the main window only when the element carries no
# window) at the centre of its accessible rectangle. Nothing is typed or clicked anywhere else
# and no cursor moves; the click can never leave that one window.
function Invoke-Element([System.Windows.Automation.AutomationElement]$Element, [IntPtr]$Window) {
    $pattern = $null
    if ($Element.TryGetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern, [ref]$pattern)) {
        $pattern.Invoke()
        return $true
    }
    $r = $Element.Current.BoundingRectangle
    $target = [IntPtr]$Element.Current.NativeWindowHandle
    if ($target -eq [IntPtr]::Zero) { $target = $Window }
    if (-not $r.IsEmpty -and $target -ne [IntPtr]::Zero) {
        [FmsHtmlScenesNative]::PostClick($target, [int]($r.Left + $r.Width / 2), [int]($r.Top + $r.Height / 2))
        return $true
    }
    return $false
}

# Presses the item $Name (a document-panel item, a row item such as Previous / Next file, or an
# entry of an open menu) in any window of the viewer. A narrow panel keeps its late items in its
# '»' overflow menu: when the item is not visible, the overflow is opened first and the popup
# windows are searched. $false when the item could not be invoked anywhere.
function Invoke-ViewerItem($Process, [string]$Name) {
    $roots = @(Get-ViewerRoots $Process)
    foreach ($root in $roots) {
        $e = Find-ByName $root.Handle $Name
        if ($null -ne $e) { if (Invoke-Element $e $root.Handle) { return $true } }
    }
    foreach ($root in $roots) {
        $more = Find-ByName $root.Handle $script:panelOverflowName
        if ($null -eq $more) { continue }
        if (-not (Invoke-Element $more $root.Handle)) { break }
        Start-Sleep -Milliseconds 800 # Native: sub-second UI settle / poll loop
        foreach ($opened in @(Get-ViewerRoots $Process)) {
            $e = Find-ByName $opened.Handle $Name
            if ($null -ne $e) { if (Invoke-Element $e $opened.Handle) { return $true } }
        }
        # It is not in the overflow either: close the menu again, with an Escape posted to the viewer's
        # own window (the menu's key handling lives there, and an open menu consumes the key).
        [FmsHtmlScenesNative]::PostKey((Get-WindowHandle $Process), 0x1B); Start-Sleep -Milliseconds 400 # Native: sub-second UI settle / poll loop
        break
    }
    # A failed press says what the items are actually named, so a hand-run can see what moved.
    try {
        foreach ($root in $roots) {
            if ("$($root.Element.Current.Name)" -ne $script:panelName) { continue }
            $kids = @($root.Element.FindAll([System.Windows.Automation.TreeScope]::Descendants, [System.Windows.Automation.Condition]::TrueCondition) |
                ForEach-Object { "'$($_.Current.Name)'$(if ($_.Current.IsOffscreen) { ' (offscreen)' })" })
            Write-Host "  panel items: $($kids -join ', ')"
            # What kind of elements those are, so an empty name can be told from a missing provider.
            $shape = @($root.Element.FindAll([System.Windows.Automation.TreeScope]::Descendants, [System.Windows.Automation.Condition]::TrueCondition) |
                ForEach-Object { $c = $_.Current; "$($c.ControlType.ProgrammaticName) class='$($c.ClassName)' fw='$($c.FrameworkId)' hwnd=$($c.NativeWindowHandle) rect=$($c.BoundingRectangle)" })
            Write-Host "  panel element shape: $($shape -join ' | ')"
        }
    } catch { Write-Host "  panel item dump failed: $($_.Exception.Message)" }
    return $false
}

# Informational: whether the page's own heading is in the accessibility tree (a rendered page, not markup).
function Test-RenderedText([IntPtr]$Window, [string]$Text) {
    if ($Window -eq [IntPtr]::Zero) { return $false }
    try {
        $root = [System.Windows.Automation.AutomationElement]::FromHandle($Window)
        $condition = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty, $Text)
        return ($null -ne $root.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $condition))
    } catch { return $false }
}

function Save-WindowShot([IntPtr]$Window, [string]$Name) {
    $path = Join-Path $WorkDir $Name
    $r = [FmsHtmlScenesNative]::WindowRect($Window)
    if ($null -eq $r) { return '(no window to capture)' }
    $w = $r.Right - $r.Left; $h = $r.Bottom - $r.Top
    if ($w -le 0 -or $h -le 0) { return '(empty window rectangle)' }
    $bmp = New-Object System.Drawing.Bitmap $w, $h
    try {
        $g = [System.Drawing.Graphics]::FromImage($bmp)
        try { $g.CopyFromScreen($r.Left, $r.Top, 0, 0, $bmp.Size) } finally { $g.Dispose() }
        $bmp.Save($path, [System.Drawing.Imaging.ImageFormat]::Png)
    } finally { $bmp.Dispose() }
    return $path
}

function Get-LoadedModuleNames($Process) {
    try { return @($Process.Modules | ForEach-Object { $_.ModuleName }) } catch { return $null }
}

function Start-Viewer([string]$File) {
    return Start-Process -FilePath $ExePath -ArgumentList "`"$File`"" -WorkingDirectory $exeDir -PassThru # Native: interactive GUI viewer Process handle
}

# CloseMainWindow then wait; Kill is the last resort and is reported, never silent.
function Stop-Viewer($Process) {
    if ($null -eq $Process) { return 'not started' }
    $Process.Refresh()
    if ($Process.HasExited) { return 'had already exited' }
    [void]$Process.CloseMainWindow()
    if ($Process.WaitForExit(20000)) { return 'closed by CloseMainWindow' }
    try { $null = Stop-FileDoProcess -ProcessId $Process.Id -Force -Tree } catch { }
    [void]$Process.WaitForExit(5000)
    return 'KILLED after 20 s: the window did not close'
}

function Get-LogSize { return (Get-ViewerLogSnapshot -Directory $exeDir) }

# The lines the viewer appended to the newest viewer-*.log (or legacy current.log) since $From that mention the HTML viewer or a fault.
function Get-LogEvidence($From) {
    try {
        $text = Read-ViewerLogNewText -Snapshot $From
        if (-not $text) { return @() }
        return @($text -split "\r?\n" | Where-Object { $_ -match 'webview|html (view|runtime|host)|exception|unhandled' } | Select-Object -First 12)
    } catch { return @() }
}

$scenes = New-Object System.Collections.Generic.List[object]
function Add-Scene([string]$Id, [string]$Result, [string]$Reason) {
    $scenes.Add([pscustomobject]@{ Id = $Id; Result = $Result; Reason = $Reason })
    Write-Host ("{0,-3} {1,-16} {2}" -f $Id, $Result, $Reason)
}

# --- settings: export, lend, restore ------------------------------------------------------

$keyExisted = Test-Path -LiteralPath $regPath # Native: registry provider (HKCU:)
$regBackup  = Join-Path $WorkDir 'settings-before.reg'
$regAfter   = Join-Path $WorkDir 'settings-after.reg'
if ($keyExisted) {
    & reg.exe export $regKey $regBackup /y 2>&1 | Out-Null
    if ($LASTEXITCODE -ne 0 -or -not (Test-FileDoPath -Path $regBackup) -or (Get-FileDoInfo -Path $regBackup).sizeBytes -eq 0) {
        Exit-Verdict $check 2 'the settings key could not be exported - refusing to run a viewer against an unsaved key'
    }
}
$restoreIdentical = $null   # $true / $false once the key has been put back and compared

# Lent values are not put back one by one: the whole key goes back from the export (finally block).
function Lend-Setting([string]$Name, [string]$Value) {
    if (-not (Test-Path -LiteralPath $regPath)) { New-Item -Path $regPath -Force | Out-Null } # Native: registry provider (HKCU:)
    Set-ItemProperty -LiteralPath $regPath -Name $Name -Value $Value
}

# Same-moment facts of a running viewer, shared by S1, S2 and S4.
function Read-Facts($Process) {
    $alive = Update-Viewer $Process
    $window = Get-WindowHandle $Process
    $webview = @(Get-WebViewDescendants $Process.Id)
    $modules = if ($alive) { Get-LoadedModuleNames $Process } else { $null }
    [pscustomobject]@{
        Alive    = $alive
        Window   = $window
        Title    = if ($alive) { $Process.MainWindowTitle } else { '' }
        WebViews = $webview
        Udfs     = @($webview | ForEach-Object { Get-UserDataDir $_ } | Where-Object { $_ } | Sort-Object -Unique)
        Loader   = if ($null -eq $modules) { $null } else { [bool]($modules -contains 'WebView2Loader.dll') }
        Panel    = Find-DocumentPanel $Process
    }
}

# --- helpers of the scenes S5-S9: each starts a viewer of its own on its own fixtures -----------

$extra = New-Object System.Collections.Generic.List[string]   # owned folders S5-S9 saw appear (swept in finally)

function Find-ByName([IntPtr]$Window, [string]$Name) {
    if ($Window -eq [IntPtr]::Zero) { return $null }
    try {
        $root = [System.Windows.Automation.AutomationElement]::FromHandle($Window)
        $c = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty, $Name)
        return $root.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $c)
    } catch { return $null }
}

# The find editor: pressing the panel's find item ('Поиск на странице') opens the real in-place
# editor - a text control laid over the item whose accessible name is the item's caption. Returns
# the editor's UI Automation element (it carries the Value pattern, and its NativeWindowHandle is
# where the Enter of the search is posted), $null when the editor does not come up.
function Open-FindBox($Process) {
    if (-not (Invoke-ViewerItem $Process 'Поиск на странице')) { return $null }
    $deadline = [DateTime]::UtcNow.AddSeconds(3)
    while ([DateTime]::UtcNow -lt $deadline) {
        foreach ($root in @(Get-ViewerRoots $Process)) {
            try {
                $c = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty, 'Поиск на странице')
                foreach ($e in $root.Element.FindAll([System.Windows.Automation.TreeScope]::Descendants, $c)) {
                    $vp = $null
                    if ($e.TryGetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern, [ref]$vp)) { return $e }
                }
            } catch { }
        }
        Start-Sleep -Milliseconds 200 # Native: sub-second UI settle / poll loop
    }
    return $null
}

# Informational: the panel's match-count readout, whose accessible name is 'Совпадения: <count text>'
# (item caption followed by the formatted count). '' when no such item is on screen.
function Get-MatchCount($Process) {
    foreach ($root in @(Get-ViewerRoots $Process)) {
        try {
            foreach ($e in $root.Element.FindAll([System.Windows.Automation.TreeScope]::Descendants, [System.Windows.Automation.Condition]::TrueCondition)) {
                if ($e.Current.Name -like 'Совпадения*') { return $e.Current.Name }
            }
        } catch { }
    }
    return ''
}

# The viewer on one fixture, HTML view on and online pages off (the caller lends the settings); returns once
# the document panel is up and the page's heading $Marker is in the accessibility tree.
function Open-HtmlScene([string]$File, [string]$Marker) {
    $baseline = @(Get-OwnedUdfs 'local') + @(Get-OwnedUdfs 'online')
    $v = Start-Viewer $File
    $ok = Wait-Until {
        if (-not (Update-Viewer $v)) { return $true }
        $w = Get-WindowHandle $v
        if ($w -eq [IntPtr]::Zero) { return $false }
        ($null -ne (Find-DocumentPanel $v)) -and (Test-RenderedText $w $Marker)
    } $StartTimeoutSeconds 1000
    foreach ($u in (@(Get-OwnedUdfs 'local') + @(Get-OwnedUdfs 'online'))) {
        if ($baseline -notcontains $u -and -not $extra.Contains($u)) { $extra.Add($u) }
    }
    $alive = Update-Viewer $v
    if ($ok -and $alive) { $null = Wait-FileDoDuration '2s' }
    return [pscustomobject]@{ Process = $v; Ready = ([bool]$ok -and $alive) }
}

function Wait-Marker($Process, [string]$Marker, [int]$Seconds = 20) {
    return Wait-Until { (Update-Viewer $Process) -and (Test-RenderedText (Get-WindowHandle $Process) $Marker) } $Seconds 500
}

function Get-HeadingRect([IntPtr]$Window, [string]$Marker) {
    $e = Find-ByName $Window $Marker
    if ($null -eq $e) { return $null }
    try { return $e.Current.BoundingRectangle } catch { return $null }
}

# What the loopback listener recorded since the last call: the first request line of each connection, or
# "(connected, sent no request)". It waits first - a connection that stays silent is written down only once
# its read times out (1.5 s).
function Receive-Probes($Listener, $Into) {
    $null = Wait-FileDoDuration '2000ms'
    foreach ($line in $Listener.Drain()) { $Into.Add($line) }
}

# Probe host names this run made up and the Windows DNS client cache saw (an unreadable cache reads as none:
# the self-test in S5 then fails to see its own resolved name and the DNS half is reported as not judged).
function Get-ProbeDns([string]$Guid) {
    try {
        return @(Get-DnsClientCache -ErrorAction Stop | Where-Object { $_.Entry -like "*fms275-$Guid-*" } |
            ForEach-Object { $_.Entry } | Sort-Object -Unique)
    } catch { return @() }
}

$created = New-Object System.Collections.Generic.List[string]   # owned folders this run saw appear
$harnessError = $null
$viewer = $null
$rootExistedBefore = $null
try {
    $runBase = @('S1', 'S2', 'S3', 'S4' | Where-Object { Want $_ }).Count -gt 0
    if ($runBase) {
    # ----- S1: feature off ---------------------------------------------------------------
    Lend-Setting 'HtmlViewerEnabled' '0'
    Lend-Setting 'HtmlOnlinePagesEnabled' '0'
    Lend-Setting 'HtmlHistoryLimit' '0'
    $rootExistedBefore = Test-FileDoPath -Path $udfRoot
    $baseline = @(Get-OwnedUdfs 'local') + @(Get-OwnedUdfs 'online')

    $logFrom = Get-LogSize
    $viewer = Start-Viewer $fixtureA
    $shown = Wait-Until { (Update-Viewer $viewer) -and (Get-WindowHandle $viewer) -ne [IntPtr]::Zero } $StartTimeoutSeconds
    if ($shown) { if ($SettleSeconds -gt 0) { $null = Wait-FileDoDuration "$($SettleSeconds)s" } }
    $f = Read-Facts $viewer
    $shot = if ($f.Alive) { Save-WindowShot $f.Window 's1-feature-off.png' } else { '(viewer gone)' }
    $now = @(Get-OwnedUdfs 'local') + @(Get-OwnedUdfs 'online')
    $newUdfs = @($now | Where-Object { $baseline -notcontains $_ })
    Write-Host ("  S1 facts: msedgewebview2 descendants {0}, loader loaded {1}, document panel '{2}', new owned folders {3}, shot {4}" -f
        $f.WebViews.Count, $f.Loader, $f.Panel, $newUdfs.Count, $shot)
    $s1Close = Stop-Viewer $viewer
    $viewer = $null
    Write-Host "  S1 viewer: $s1Close"
    foreach ($l in (Get-LogEvidence $logFrom)) { Write-Host "  log: $l" }
    $lastShown = Get-LastShownFile
    $why = @()
    if (-not $shown -or -not $f.Alive) {
        Add-Scene 'S1' 'COULD NOT VERIFY' 'the viewer showed no window, or exited before it could be read'
    } elseif ($lastShown -ne $fixtureA) {
        Add-Scene 'S1' 'COULD NOT VERIFY' "the viewer did not record the fixture as its last shown file (LastPlayedFile = '$lastShown'; closing: $s1Close)"
    } else {
        if ($newUdfs.Count -gt 0) { $why += "a user-data folder was created: $($newUdfs -join ', ')" }
        if ((Test-FileDoPath -Path $udfRoot) -and -not $rootExistedBefore) { $why += 'documents\webview was created' }
        if ($f.WebViews.Count -gt 0) { $why += "$($f.WebViews.Count) msedgewebview2.exe descendant(s) of the viewer" }
        if ($f.Loader -eq $true) { $why += 'WebView2Loader.dll is loaded in the viewer' }
        if ($null -ne $f.Panel) { $why += "the document panel '$($f.Panel)' is on screen" }
        if ($why.Count -eq 0) {
            $loaderText = if ($null -eq $f.Loader) { 'module list unreadable' } else { 'WebView2Loader.dll not loaded' }
            Add-Scene 'S1' 'PASS' "feature off: the fixture was the file shown (LastPlayedFile), no user-data folder, no msedgewebview2 child, $loaderText, no HTML document panel"
        } else { Add-Scene 'S1' 'FAIL' ($why -join '; ') }
    }
    $null = Wait-FileDoDuration '2s'

    # ----- S2: feature on, online off --------------------------------------------------------
    Lend-Setting 'HtmlViewerEnabled' '1'
    Lend-Setting 'HtmlOnlinePagesEnabled' '0'
    # The panels stay up for the whole run ('keep visible for all'): the scene addresses the panel's
    # items and the rows' from outside, hours may pass between two commands, and an unpinned panel
    # fades on its own countdown - the reveal cycle is ModernChromeScenes' scene and the owner's.
    Lend-Setting 'ChromePinned' '1'
    $baseline = @(Get-OwnedUdfs 'local') + @(Get-OwnedUdfs 'online')
    $logFrom = Get-LogSize
    $viewer = Start-Viewer $fixtureA
    $ready = Wait-Until {
        if (-not (Update-Viewer $viewer)) { return $true }
        $w = Get-WindowHandle $viewer
        if ($w -eq [IntPtr]::Zero) { return $false }
        $fresh = @(Get-OwnedUdfs 'local' | Where-Object { $baseline -notcontains $_ })
        if ($fresh.Count -eq 0) { return $false }
        $kids = @(Get-WebViewDescendants $viewer.Id | ForEach-Object { Get-UserDataDir $_ })
        return ($kids -contains $fresh[0].TrimEnd('\')) -and ($null -ne (Find-DocumentPanel $viewer)) -and (Test-RenderedText $w $markerA)
    } $StartTimeoutSeconds 1000
    if ($ready -and (Update-Viewer $viewer)) { if ($SettleSeconds -gt 0) { $null = Wait-FileDoDuration "$($SettleSeconds)s" } }
    $f = Read-Facts $viewer
    $shot = if ($f.Alive) { Save-WindowShot $f.Window 's2-feature-on.png' } else { '(viewer gone)' }
    $freshLocal = @(Get-OwnedUdfs 'local' | Where-Object { $baseline -notcontains $_ })
    $freshOnline = @(Get-OwnedUdfs 'online' | Where-Object { $baseline -notcontains $_ })
    foreach ($u in $freshLocal + $freshOnline) { if (-not $created.Contains($u)) { $created.Add($u) } }
    $rendered = if ($f.Alive) { Test-RenderedText $f.Window $markerA } else { $false }
    Write-Host ("  S2 facts: title '{0}', new local folders {1}, new online folders {2}, msedgewebview2 descendants {3} on [{4}], document panel '{5}', loader loaded {6}, heading in UIA tree {7}, shot {8}" -f
        $f.Title, ($freshLocal -join ','), $freshOnline.Count, $f.WebViews.Count, ($f.Udfs -join ','), $f.Panel, $f.Loader, $rendered, $shot)
    foreach ($l in (Get-LogEvidence $logFrom)) { Write-Host "  log: $l" }
    $s2Ok = $false
    if (-not $f.Alive) {
        Add-Scene 'S2' 'FAIL' 'the viewer exited while opening the fixture with the HTML viewer on'
    } else {
        $why = @()
        if ($freshLocal.Count -eq 0) { $why += 'no owned user-data folder appeared under documents\webview\local' }
        elseif ($freshLocal.Count -gt 1) { $why += "$($freshLocal.Count) owned local folders for one document" }
        if ($freshOnline.Count -gt 0) { $why += 'a folder appeared under online\ with online pages off' }
        if ($f.WebViews.Count -eq 0) { $why += 'no msedgewebview2.exe descendant of the viewer' }
        elseif ($freshLocal.Count -ge 1 -and ($f.Udfs -notcontains $freshLocal[0].TrimEnd('\'))) { $why += "no msedgewebview2.exe runs on the owned folder (they run on: $($f.Udfs -join ', '))" }
        if ($null -eq $f.Panel) { $why += 'the document panel is not on screen (the source preview, or a failed open)' }
        if (-not $rendered) { $why += "the page's own heading is not in the window's accessibility tree (not rendered, or an error page)" }
        if ($why.Count -eq 0) {
            $s2Ok = $true
            Add-Scene 'S2' 'PASS' ("feature on: owned folder local\{0}, {1} msedgewebview2.exe descendant(s) on it, document panel '{2}', the page's heading rendered in the window" -f (Split-Path -Leaf $freshLocal[0]), $f.WebViews.Count, $f.Panel)
        } else { Add-Scene 'S2' 'FAIL' ($why -join '; ') }
    }

    # ----- S4: a page with a remote image and a script, forwarded into the running viewer ---------
    if (-not $s2Ok) {
        Add-Scene 'S4' 'COULD NOT VERIFY' 'S2 did not leave a running viewer showing the HTML view'
    } else {
        $logFrom = Get-LogSize
        Start-Process -FilePath $ExePath -ArgumentList "`"$fixtureB`"" -WorkingDirectory $exeDir -Wait # Native: interactive GUI viewer Process handle
        $titleOk = Wait-Until { (Update-Viewer $viewer) -and (Test-RenderedText (Get-WindowHandle $viewer) $markerB) } 30
        if ($titleOk) { if ($SettleSeconds -gt 0) { $null = Wait-FileDoDuration "$($SettleSeconds)s" } }
        $f = Read-Facts $viewer
        $shot = if ($f.Alive) { Save-WindowShot $f.Window 's4-remote-image-and-script.png' } else { '(viewer gone)' }
        foreach ($u in (@(Get-OwnedUdfs 'local') + @(Get-OwnedUdfs 'online'))) {
            if ($baseline -notcontains $u -and -not $created.Contains($u)) { $created.Add($u) }
        }
        $onlineNow = @(Get-OwnedUdfs 'online' | Where-Object { $baseline -notcontains $_ })
        Write-Host ("  S4 facts: title '{0}', msedgewebview2 descendants {1}, document panel '{2}', online folders {3}, shot {4}" -f
            $f.Title, $f.WebViews.Count, $f.Panel, $onlineNow.Count, $shot)
        foreach ($l in (Get-LogEvidence $logFrom)) { Write-Host "  log: $l" }
        $why = @()
        if (-not $f.Alive) { $why += 'the viewer exited' }
        else {
            if (-not $titleOk) { $why += "the forwarded fixture's heading never appeared in the window (not shown in 30 s)" }
            if ($null -eq $f.Panel) { $why += 'the document panel is not on screen' }
            if ($f.WebViews.Count -eq 0) { $why += 'no msedgewebview2.exe descendant of the viewer' }
            if ($onlineNow.Count -gt 0) { $why += 'an online profile folder appeared' }
        }
        if ($why.Count -eq 0) { Add-Scene 'S4' 'PASS' "page with a remote <img> and a <script> opened in the HTML view ('$($f.Title)'), viewer alive" }
        else { Add-Scene 'S4' 'FAIL' ($why -join '; ') }
    }

    # ----- S3: the viewer closes, the owned folders must go ---------------------------------------
    $closeResult = Stop-Viewer $viewer
    $viewer = $null
    Write-Host "  viewer closed: $closeResult"
    $created = @($created)
    if ($created.Count -eq 0) {
        Add-Scene 'S3' 'COULD NOT VERIFY' 'S2 created no owned folder, so there is nothing to see removed'
    } else {
        $goneAtExit = Wait-Until { @($created | Where-Object { Test-FileDoPath -Path $_ }).Count -eq 0 } 25 500
        if ($goneAtExit) {
            Add-Scene 'S3' 'PASS' "$($created.Count) owned folder(s) removed once the viewer closed (route: deleted at browser-process exit); viewer $closeResult"
        } else {
            $left = @($created | Where-Object { Test-FileDoPath -Path $_ })
            $strays = @(Get-FileDoProcessDetails -Name 'msedgewebview2.exe' |
                Where-Object { $u = Get-UserDataDir $_; $u -and ($created -contains $u) })
            $leftBytes = [long](($left | ForEach-Object {
                (Get-FileDoFiles -Path $_ -FullWalk | Measure-Object sizeBytes -Sum).Sum
            } | Measure-Object -Sum).Sum)
            Write-Host ("  S3: {0} folder(s) ({1:N0} bytes) still there 25 s after the viewer closed; msedgewebview2 still on them: {2}. Trying the second route: a new launch sweeps." -f $left.Count, $leftBytes, $strays.Count)
            $baselineNow = @(Get-OwnedUdfs 'local')
            $viewer = Start-Viewer $fixtureA
            $swept = Wait-Until {
                if (-not (Update-Viewer $viewer)) { return $true }
                (@($left | Where-Object { Test-FileDoPath -Path $_ }).Count -eq 0)
            } $StartTimeoutSeconds 1000
            $stillThere = @($left | Where-Object { Test-FileDoPath -Path $_ })
            foreach ($u in (Get-OwnedUdfs 'local')) { if ($baselineNow -notcontains $u -and $created -notcontains $u) { $created += $u } }
            Write-Host "  S3 sweep launch: viewer $(Stop-Viewer $viewer)"
            $viewer = $null
            if ($stillThere.Count -eq 0) {
                Add-Scene 'S3' 'PASS' "$($left.Count) owned folder(s) ($('{0:N0}' -f $leftBytes) bytes) survived the exit, no browser process left on them, and were swept by the next launch that opened the HTML view (route: sweep on next start)"
            } else {
                Add-Scene 'S3' 'FAIL' "owned folder(s) survived both the exit and the next launch's sweep: $($stillThere -join ', ')"
            }
        }
    }
    }   # $runBase

    # The scenes below start from a clean slate: the viewer settings they depend on are lent again, each
    # scene has a viewer of its own and closes it before the next one.
    function Lend-HtmlOn {
        Lend-Setting 'HtmlViewerEnabled' '1'
        Lend-Setting 'HtmlOnlinePagesEnabled' '0'
        Lend-Setting 'HtmlHistoryLimit' '0'
        Lend-Setting 'HtmlZoom' '100'
        Lend-Setting 'HtmlFindCase' '0'
        Lend-Setting 'HtmlFindWholeWord' '0'
        # The document panel and the rows stay up the whole run: the scene drives their items from
        # outside, and an unpinned panel fades on its own countdown between two commands (S2's note).
        Lend-Setting 'ChromePinned' '1'
    }
    # (the scenes below name the reader's panel through $panelName; no old strip variable remains)

    # ----- S5: offline egress (H07, AC-4) -----------------------------------------------------------
    # A page whose every resource points at a loopback listener this script owns, or at a host name made
    # up for this run, is opened with the online pages OFF. Nothing may reach the listener, and no probe
    # name may reach the Windows DNS cache. The same page, opened unrestricted in headless Edge, is the
    # positive control: without it a silent listener proves nothing.
    if (Want 'S5') {
        $listener = New-Object FmsProbeListener
        $s5Viewer = $null
        try {
            $port = $listener.Port
            $probeDir = Join-Path $WorkDir 'fixtures\d'
            New-FileDoDirectory -Path $probeDir | Out-Null
            $markerD = 'FMS-HTML-EGRESS-275 offline probe page'
            $markerD2 = 'FMS-HTML-EGRESS-275 refresh probe page'
            $templateD = @'
<!DOCTYPE html><html lang="en"><head><meta charset="utf-8"><title>FMS egress probe</title>
<link rel="stylesheet" href="http://127.0.0.1:@PORT@/css-link">
<link rel="stylesheet" href="http://fms275-@GUID@-csshost.example.invalid/a.css">
<link rel="icon" href="http://127.0.0.1:@PORT@/icon">
<link rel="prefetch" href="http://127.0.0.1:@PORT@/prefetch">
<link rel="preload" as="image" href="http://127.0.0.1:@PORT@/preload">
<link rel="preconnect" href="http://fms275-@GUID@-preconnect.example.invalid">
<link rel="dns-prefetch" href="//fms275-@GUID@-dnsprefetch.example.invalid">
<style>
@import url("http://127.0.0.1:@PORT@/css-import");
@font-face{font-family:probe;src:url("http://127.0.0.1:@PORT@/font")}
body{font:30px probe,"Segoe UI",sans-serif;background:#e6e0ff url("http://127.0.0.1:@PORT@/css-bg");margin:48px;cursor:url("http://127.0.0.1:@PORT@/cursor"),auto}
li{list-style-image:url("http://127.0.0.1:@PORT@/list-image")}
</style></head>
<body background="http://127.0.0.1:@PORT@/body-bg">
<h1>FMS-HTML-EGRESS-275 offline probe page</h1>
<ul><li>item</li></ul>
<img src="http://127.0.0.1:@PORT@/img" width="32" height="32" alt="a">
<img src="http://fms275-@GUID@-imghost.example.invalid/x.png" width="32" height="32" alt="b">
<img srcset="http://127.0.0.1:@PORT@/srcset 1x" alt="c">
<picture><source srcset="http://127.0.0.1:@PORT@/picture"><img alt="d"></picture>
<video poster="http://127.0.0.1:@PORT@/poster" src="http://127.0.0.1:@PORT@/video"></video>
<audio src="http://127.0.0.1:@PORT@/audio"></audio>
<iframe src="http://127.0.0.1:@PORT@/iframe"></iframe>
<iframe src="http://fms275-@GUID@-iframehost.example.invalid/"></iframe>
<object data="http://127.0.0.1:@PORT@/object"></object>
<embed src="http://127.0.0.1:@PORT@/embed">
<svg width="32" height="32"><image href="http://127.0.0.1:@PORT@/svg-image" width="32" height="32"/></svg>
<input type="image" src="http://127.0.0.1:@PORT@/input-image">
<form action="http://127.0.0.1:@PORT@/form" method="post"><input name="q"></form>
<a href="http://127.0.0.1:@PORT@/anchor" ping="http://127.0.0.1:@PORT@/ping">link</a>
</body></html>
'@
            $templateD2 = @'
<!DOCTYPE html><html lang="en"><head><meta charset="utf-8"><title>FMS refresh probe</title>
<meta http-equiv="refresh" content="0;url=http://127.0.0.1:@PORT@/refresh">
<base href="http://fms275-@GUID@-basehost.example.invalid/dir/"></head>
<body><h1>FMS-HTML-EGRESS-275 refresh probe page</h1>
<img src="relative.png" width="32" height="32" alt="relative to the base">
<a href="relative.html">relative link</a></body></html>
'@
            function New-ProbeFile([string]$Name, [string]$Template, [string]$Guid) {
                $path = Join-Path $probeDir $Name
                [void](Write-FileDoText -Path $path -Text $Template.Replace('@PORT@', "$port").Replace('@GUID@', $Guid) -Replace)
                return $path
            }
            $guidControl = [guid]::NewGuid().ToString('N').Substring(0, 12)
            $guidSubject = [guid]::NewGuid().ToString('N').Substring(0, 12)
            $controlD = New-ProbeFile 'control-egress.html' $templateD $guidControl
            $controlD2 = New-ProbeFile 'control-refresh.html' $templateD2 $guidControl
            $subjectD = New-ProbeFile 'egress.html' $templateD $guidSubject
            $subjectD2 = New-ProbeFile 'refresh.html' $templateD2 $guidSubject

            # the instruments: the listener must see a connection, the DNS cache must see a name made up here
            $instrument = New-Object System.Collections.Generic.List[string]
            $self = New-Object System.Net.Sockets.TcpClient
            $self.Connect([System.Net.IPAddress]::Loopback, $port)
            $selfBytes = [Text.Encoding]::ASCII.GetBytes("GET /instrument HTTP/1.1`r`n`r`n")
            $self.GetStream().Write($selfBytes, 0, $selfBytes.Length)
            $self.Close()
            Start-Sleep -Milliseconds 300 # Native: sub-second UI settle / poll loop
            Receive-Probes $listener $instrument
            [void](Resolve-FileDoDns -HostName "fms275-$guidControl-instrument.example.invalid")
            $dnsSeesQueries = @(@(Get-ProbeDns $guidControl) | Where-Object { $_ -like '*instrument*' }).Count -gt 0

            # positive control: the same pages, unrestricted, in headless Edge
            $edge = @('C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe', 'C:\Program Files\Microsoft\Edge\Application\msedge.exe') |
                Where-Object { Test-FileDoPath -Path $_ } | Select-Object -First 1
            $controlHits = New-Object System.Collections.Generic.List[string]
            $controlRefreshHits = New-Object System.Collections.Generic.List[string]
            if ($edge) {
                foreach ($run in @(@($controlD, $controlHits), @($controlD2, $controlRefreshHits))) {
                    $profileDir = Join-Path $WorkDir ('edge-control-' + [guid]::NewGuid().ToString('N').Substring(0, 8))
                    $url = 'file:///' + $run[0].Replace('\', '/')
                    $p = Start-Process -FilePath $edge -PassThru -WindowStyle Hidden -RedirectStandardOutput (Join-Path $WorkDir 'edge-control-dom.txt') -ArgumentList @( # Native: headless Edge Process handle
                        '--headless=new', '--disable-gpu', '--no-first-run', '--no-default-browser-check', "--user-data-dir=`"$profileDir`"", '--virtual-time-budget=8000', '--dump-dom', "`"$url`"")
                    if (-not $p.WaitForExit(40000)) { try { $null = Stop-FileDoProcess -ProcessId $p.Id -Force -Tree } catch { } }
                    Start-Sleep -Milliseconds 500 # Native: sub-second UI settle / poll loop
                    Receive-Probes $listener $run[1]
                    Get-FileDoProcessDetails -Name 'msedge.exe' |
                        Where-Object { $_.commandLine -like "*$profileDir*" } | ForEach-Object { try { $null = Stop-FileDoProcess -ProcessId $_.pid -Force } catch { } }
                }
            }
            $controlDnsNames = @(Get-ProbeDns $guidControl | Where-Object { $_ -notlike '*instrument*' })
            Write-Host ("  S5 instruments: listener saw the self-test {0}; DNS cache sees a resolved probe name {1}; unrestricted Edge control reached the listener {2}x (page) and {3}x (refresh/base), {4} probe host name(s) in the DNS cache" -f
                ($instrument.Count -gt 0), $dnsSeesQueries, $controlHits.Count, $controlRefreshHits.Count, $controlDnsNames.Count)
            $controlAll = @($controlHits) + @($controlRefreshHits)
            $controlRequests = @($controlAll | Where-Object { $_ -match '^(GET|POST|HEAD|OPTIONS|CONNECT) ' } | ForEach-Object { ($_ -split ' ')[1] } | Sort-Object -Unique)
            Write-Host ("  S5 control: {0} distinct path(s) asked for with a request line, {1} bare connection(s): {2}" -f
                $controlRequests.Count, @($controlAll | Where-Object { $_ -notmatch '^(GET|POST|HEAD|OPTIONS|CONNECT) ' }).Count, ($controlRequests -join ' '))

            # the subject: the viewer, HTML view on, online pages off
            Lend-HtmlOn
            $subjectHits = New-Object System.Collections.Generic.List[string]
            $o = Open-HtmlScene $subjectD $markerD
            $s5Viewer = $o.Process
            if ($o.Ready) { if ($SettleSeconds -gt 0) { $null = Wait-FileDoDuration "$($SettleSeconds)s" } }
            Receive-Probes $listener $subjectHits
            $pageRendered = $o.Ready -and (Test-RenderedText (Get-WindowHandle $s5Viewer) $markerD)
            $shot = if ($o.Ready) { Save-WindowShot (Get-WindowHandle $s5Viewer) 's5-egress-page.png' } else { '(viewer not ready)' }
            $ids = @($s5Viewer.Id) + @(Get-WebViewDescendants $s5Viewer.Id | ForEach-Object { [int]$_.ProcessId })
            $remotes = @(Get-FileDoPorts -Protocol tcp | Where-Object { $ids -contains $_.pid } |
                Where-Object { $_.RemoteAddress -notin '127.0.0.1', '::1', '0.0.0.0', '::' } |
                ForEach-Object { "$($_.RemoteAddress):$($_.RemotePort)" } | Sort-Object -Unique)
            # the refresh/base page, forwarded into the running viewer
            $refreshHits = New-Object System.Collections.Generic.List[string]
            $refreshShown = $false
            if ($pageRendered) {
                Start-Process -FilePath $ExePath -ArgumentList "`"$subjectD2`"" -WorkingDirectory $exeDir -Wait # Native: interactive GUI viewer Process handle
                $refreshShown = Wait-Marker $s5Viewer $markerD2 30
                if ($refreshShown) { if ($SettleSeconds -gt 0) { $null = Wait-FileDoDuration "$($SettleSeconds)s" } }
                Receive-Probes $listener $refreshHits
            }
            $subjectDns = @(Get-ProbeDns $guidSubject)
            Write-Host ("  S5 subject: page rendered {0}, requests at the listener {1}, probe host names in the DNS cache {2}, refresh/base page shown {3} with {4} request(s), shot {5}" -f
                $pageRendered, $subjectHits.Count, $subjectDns.Count, $refreshShown, $refreshHits.Count, $shot)
            Write-Host ("  S5 informational: remote TCP peers of the viewer and its browser processes: " + $(if ($remotes.Count -eq 0) { 'none' } else { $remotes -join ', ' }))
            Write-Host "  S5 viewer: $(Stop-Viewer $s5Viewer)"
            $s5Viewer = $null

            if (-not $pageRendered) {
                Add-Scene 'S5' 'COULD NOT VERIFY' 'the probe page did not render in the HTML view, so nothing was asked of the network by it'
            } elseif ($subjectHits.Count -gt 0 -or $refreshHits.Count -gt 0 -or ($dnsSeesQueries -and $controlDnsNames.Count -gt 0 -and $subjectDns.Count -gt 0)) {
                $why = @()
                if ($subjectHits.Count -gt 0) { $why += "$($subjectHits.Count) request(s) reached the loopback listener from the page: $((@($subjectHits | Select-Object -First 6)) -join ' | ')" }
                if ($refreshHits.Count -gt 0) { $why += "$($refreshHits.Count) request(s) reached the listener from the refresh/base page: $((@($refreshHits | Select-Object -First 4)) -join ' | ')" }
                if ($subjectDns.Count -gt 0 -and $dnsSeesQueries -and $controlDnsNames.Count -gt 0) { $why += "probe host name(s) in the DNS cache: $($subjectDns -join ', ')" }
                Add-Scene 'S5' 'FAIL' ($why -join '; ')
            } elseif (-not $edge -or $controlHits.Count -eq 0) {
                Add-Scene 'S5' 'COULD NOT VERIFY' 'the listener stayed silent, but the unrestricted control did not reach it either (no Edge, or Edge blocked the loopback probes), so the silence proves nothing'
            } elseif ($instrument.Count -eq 0) {
                Add-Scene 'S5' 'COULD NOT VERIFY' 'the listener did not register its own self-test connection'
            } else {
                $dnsNote = if ($dnsSeesQueries -and $controlDnsNames.Count -gt 0) { 'no probe host name reached the Windows DNS cache (the control did)' }
                           elseif ($dnsSeesQueries) { 'DNS cache not judged: the unrestricted control left no probe host name in it (its resolver does not use the Windows cache)' }
                           else { 'DNS cache not judged: it does not show a resolved probe name' }
                $probeCount = ([regex]::Matches($templateD, '@PORT@|@GUID@')).Count
                Add-Scene 'S5' 'PASS' ("offline: the page ({0} probe URLs) and the refresh/base page reached the loopback listener 0 times where the unrestricted control reached it {1}x and {2}x; {3}" -f $probeCount, $controlHits.Count, $controlRefreshHits.Count, $dnsNote)
            }
        } finally {
            if ($null -ne $s5Viewer) { Write-Host "  S5 viewer (cleanup): $(Stop-Viewer $s5Viewer)" }
            $listener.Dispose()
        }
        $null = Wait-FileDoDuration '2s'
    }

    # ----- S6: a leftover profile is swept although the viewer is switched OFF -----------------------
    # The defect S3 found: the sweep of a previous run's profile folders ran only when an HTML page was next
    # opened with the viewer on. Now it runs from the first window on every launch.
    if (Want 'S6') {
        Lend-HtmlOn
        $o = Open-HtmlScene $fixtureA $markerA
        $s6Viewer = $o.Process
        $leftover = @($extra | Where-Object { Test-FileDoPath -Path $_ })
        if (-not $o.Ready -or $leftover.Count -eq 0) {
            Write-Host "  S6 viewer: $(Stop-Viewer $s6Viewer)"
            Add-Scene 'S6' 'COULD NOT VERIFY' 'the HTML view did not come up, so there is no owned folder to leave behind'
        } else {
            try { $null = Stop-FileDoProcess -ProcessId $s6Viewer.Id -Force -Tree } catch { }
            [void]$s6Viewer.WaitForExit(10000)
            # the browser processes follow their host; the folder stays
            $browsersGone = Wait-Until { @(Get-FileDoProcessDetails -Name 'msedgewebview2.exe' |
                Where-Object { $u = Get-UserDataDir $_; $u -and ($leftover -contains $u) }).Count -eq 0 } 25 500
            $stillThere = @($leftover | Where-Object { Test-FileDoPath -Path $_ })
            Write-Host ("  S6: viewer killed; browser processes gone {0}; {1} owned folder(s) left behind" -f $browsersGone, $stillThere.Count)
            if (-not $browsersGone -or $stillThere.Count -eq 0) {
                Add-Scene 'S6' 'COULD NOT VERIFY' 'the killed viewer left no owned folder that no browser process held, so the sweep has nothing to show'
            } else {
                Lend-Setting 'HtmlViewerEnabled' '0'
                $s6Viewer = Start-Viewer $fixtureA
                $swept = Wait-Until { (-not (Update-Viewer $s6Viewer)) -or (@($stillThere | Where-Object { Test-FileDoPath -Path $_ }).Count -eq 0) } 30 500
                $survivors = @($stillThere | Where-Object { Test-FileDoPath -Path $_ })
                $loaderLoaded = $false
                if (Update-Viewer $s6Viewer) {
                    $mods = Get-LoadedModuleNames $s6Viewer
                    $loaderLoaded = ($null -ne $mods) -and [bool]($mods -contains 'WebView2Loader.dll')
                }
                Write-Host "  S6 viewer: $(Stop-Viewer $s6Viewer)"
                if ($survivors.Count -eq 0) {
                    Add-Scene 'S6' 'PASS' ("{0} owned folder(s) left behind by a killed viewer were swept by the next launch with the HTML viewer switched OFF (WebView2Loader.dll loaded: {1})" -f $stillThere.Count, $loaderLoaded)
                } else {
                    Add-Scene 'S6' 'FAIL' "owned folder(s) survived a launch with the HTML viewer off: $($survivors -join ', ')"
                }
            }
        }
        $null = Wait-FileDoDuration '2s'
    }

    # ----- S7: paging, files released, delete from the page (H09 form half, H12) ---------------------
    # Keys are posted to the viewer's own window, never typed. While the page has no focus the existing key
    # map applies (HtmlViewOwnsInput); the files of an open page - and the resources it links - are not held.
    if (Want 'S7') {
        Lend-HtmlOn
        Lend-Setting 'ConfirmDelete' 'never'
        Lend-Setting 'DeleteToRecycleBin' '0'
        Lend-Setting 'IncludeDocumentInNavigation' '1'   # off by default: documents are then not paged to
        $eDir = Join-Path $WorkDir 'fixtures\e'
        # the page's own resources sit in a subfolder: next to it they would be pages of the folder (a picture
        # is a file to page to), and Delete would land on them
        New-FileDoDirectory -Path (Join-Path $eDir 'res') | Out-Null
        $pic = New-Object System.Drawing.Bitmap 16, 16
        try { $pic.Save((Join-Path $eDir 'res\e2-pic.png'), [System.Drawing.Imaging.ImageFormat]::Png) } finally { $pic.Dispose() }
        [void](Write-FileDoText -Path (Join-Path $eDir 'res\e2-style.css') -Text 'h1{color:#7a1f1f}' -Replace)
        foreach ($n in 1, 2, 3) {
            $extraHead = if ($n -eq 2) { '<link rel="stylesheet" href="res/e2-style.css">' } else { '' }
            $extraBody = if ($n -eq 2) { '<img src="res/e2-pic.png" width="16" height="16" alt="pic">' } else { '' }
            [void](Write-FileDoText -Path (Join-Path $eDir "e$n.html") -Text "<!DOCTYPE html><html><head><meta charset=`"utf-8`"><title>E$n</title>$extraHead</head><body><h1>FMS-HTML-PAGE-E$n marker</h1><p>page $n of 3</p>$extraBody</body></html>" -Replace)
        }
        $e1 = Join-Path $eDir 'e1.html'; $e2 = Join-Path $eDir 'e2.html'
        $o = Open-HtmlScene $e1 'FMS-HTML-PAGE-E1 marker'
        $s7Viewer = $o.Process
        try {
            if (-not $o.Ready) {
                Add-Scene 'S7' 'COULD NOT VERIFY' 'the first page did not come up in the HTML view'
            } else {
                $w = Get-WindowHandle $s7Viewer
                $why = @(); $facts = @()
                $panel = Find-DocumentPanel $s7Viewer
                if ($panel -ne $panelName) { $why = @("the document panel is named '$panel', not '$panelName': the scene drives the Russian UI"); }
                else {
                    # 1. Space on the canvas (the page has no focus): next file
                    [FmsHtmlScenesNative]::PostKey($w, 0x20)
                    $toE2 = Wait-Marker $s7Viewer 'FMS-HTML-PAGE-E2 marker' 20
                    $facts += "Space -> E2: $toE2"
                    if (-not $toE2) { $why += 'a posted Space did not page to the next page' }
                    # 2. the rows' previous/next file items (the panel does not carry them, 280 section 4;
                    #    UI Automation, no focus needed)
                    $prevOk = Invoke-ViewerItem $s7Viewer 'Предыдущий файл'
                    $backE1 = $prevOk -and (Wait-Marker $s7Viewer 'FMS-HTML-PAGE-E1 marker' 20)
                    $facts += "row Previous -> E1: $backE1"
                    if (-not $backE1) { $why += "the rows' Previous item did not return to the first page" }
                    $nextOk = Invoke-ViewerItem $s7Viewer 'Следующий файл'
                    $againE2 = $nextOk -and (Wait-Marker $s7Viewer 'FMS-HTML-PAGE-E2 marker' 20)
                    $facts += "row Next -> E2: $againE2"
                    if (-not $againE2) { $why += "the rows' Next item did not page to the second page" }
                    $null = Wait-FileDoDuration '2s'
                    # 3. the shown page and the resources it links are not held open
                    if ($againE2) {
                        foreach ($leaf in 'e2.html', 'res\e2-style.css', 'res\e2-pic.png') {
                            $path = Join-Path $eDir $leaf
                            $held = $null
                            try {
                                $fs = [IO.File]::Open($path, 'Open', 'ReadWrite', 'None'); $fs.Dispose() # Native: deliberate exclusive file-lock probe
                                $moved = "$path.moved"
                                Move-FileDoItem -Source $path -Destination $moved -Permanent
                                Move-FileDoItem -Source $moved -Destination $path -Permanent
                                $held = $false
                            } catch { $held = $true; $why += "$leaf is held by the open page: $($_.Exception.Message)" }
                            $facts += "$leaf exclusive open and rename: $(-not $held)"
                        }
                    }
                    # 4. Delete on the canvas: the file goes, the viewer shows another page and stays in the HTML view
                    if ($againE2 -and $why.Count -eq 0) {
                        [FmsHtmlScenesNative]::PostKey($w, 0x2E)
                        $gone = Wait-Until { -not (Test-FileDoPath -Path $e2) } 15 300
                        $logFrom = Get-LogSize
                        $other = $gone -and ((Wait-Marker $s7Viewer 'FMS-HTML-PAGE-E3 marker' 40) -or (Wait-Marker $s7Viewer 'FMS-HTML-PAGE-E1 marker' 5))
                        $stillHtml = (Update-Viewer $s7Viewer) -and ($null -ne (Find-DocumentPanel $s7Viewer))
                        if (-not $other -or -not $stillHtml) {
                            Write-Host ("  S7 after the delete: title '{0}', viewer alive {1}, owned folders now {2}" -f $s7Viewer.MainWindowTitle, (Update-Viewer $s7Viewer), (@(Get-OwnedUdfs 'local').Count))
                            foreach ($l in (Get-LogEvidence $logFrom)) { Write-Host "  log: $l" }
                            $activeLog = Resolve-ViewerLogPath -Directory $exeDir
                            if (Test-FileDoPath -Path $activeLog) { Read-FileDoLines -Path $activeLog -Tail 25 | ForEach-Object { Write-Host "  logtail: $_" } }
                        }
                        $facts += "Delete -> e2.html gone: $gone; another page shown: $other; HTML view still up: $stillHtml"
                        if (-not $gone) { $why += 'a posted Delete did not remove the shown page' }
                        elseif (-not $other) { $why += 'after the delete no other page was shown' }
                        elseif (-not $stillHtml) { $why += 'the viewer left the HTML view or exited after the delete' }
                    }
                }
                $shot = if (Update-Viewer $s7Viewer) { Save-WindowShot (Get-WindowHandle $s7Viewer) 's7-after-delete.png' } else { '(viewer gone)' }
                Write-Host ("  S7 facts: " + ($facts -join '; ') + "; shot $shot")
                if ($why.Count -eq 0) { Add-Scene 'S7' 'PASS' ('canvas keys and the rows page between html files, the shown page and its css/image are not held open, Delete removed the shown page and the next one came up: ' + ($facts -join '; ')) }
                else { Add-Scene 'S7' 'FAIL' ($why -join '; ') }
            }
        } finally {
            Write-Host "  S7 viewer: $(Stop-Viewer $s7Viewer)"
        }
        $null = Wait-FileDoDuration '2s'
    }

    # ----- S8 / S9: zoom and find through the toolbar, on the real Runtime (H10) -----------------------
    # Observed from outside: the page's own heading is in the accessibility tree, and its rectangle moves
    # with the zoom (S8) and with the scroll a find step makes (S9). The match counter is read when UI
    # Automation exposes its text.
    if ((Want 'S8') -or (Want 'S9')) {
        Lend-HtmlOn
        $fDir = Join-Path $WorkDir 'fixtures\f'
        New-FileDoDirectory -Path $fDir | Out-Null
        $fFile = Join-Path $fDir 'find.html'
        $fMarker = 'FMS-HTML-FIND-275 heading'
        [void](Write-FileDoText -Path $fFile -Text @"
<!DOCTYPE html><html><head><meta charset="utf-8"><title>FMS find</title><style>body{font:28px "Segoe UI",sans-serif;margin:40px}</style></head>
<body><h1>$fMarker</h1><p>needle one near the top</p>
<div style="height:2600px">spacer</div><p>NEEDLE two far down</p>
<div style="height:2600px">spacer</div><p>needle three further down</p><div style="height:900px">end</div></body></html>
"@ -Replace)
        $o = Open-HtmlScene $fFile $fMarker
        $s8Viewer = $o.Process
        try {
            $w = if ($o.Ready) { Get-WindowHandle $s8Viewer } else { [IntPtr]::Zero }
            $panel = if ($o.Ready) { Find-DocumentPanel $s8Viewer } else { $null }
            if (-not $o.Ready) {
                foreach ($id in 'S8', 'S9') { if (Want $id) { Add-Scene $id 'COULD NOT VERIFY' 'the find fixture did not come up in the HTML view' } }
            } elseif ($panel -ne $panelName) {
                foreach ($id in 'S8', 'S9') { if (Want $id) { Add-Scene $id 'COULD NOT VERIFY' "the document panel is named '$panel', not '$panelName': the scene drives the Russian UI" } }
            } else {
                $h0 = Get-HeadingRect $w $fMarker
                if (Want 'S8') {
                    $facts = @(); $why = @(); $pressed = @()
                    $pressed += [bool](Invoke-ViewerItem $s8Viewer 'Увеличить'); $null = Wait-FileDoDuration '1500ms'
                    $hIn = Get-HeadingRect $w $fMarker
                    $pressed += [bool](Invoke-ViewerItem $s8Viewer 'Сбросить масштаб'); $null = Wait-FileDoDuration '1500ms'
                    $hReset = Get-HeadingRect $w $fMarker
                    $pressed += [bool](Invoke-ViewerItem $s8Viewer 'Уменьшить'); $null = Wait-FileDoDuration '1500ms'
                    $hOut = Get-HeadingRect $w $fMarker
                    $pressed += [bool](Invoke-ViewerItem $s8Viewer 'Сбросить масштаб'); $null = Wait-FileDoDuration '1000ms'
                    if ($pressed -contains $false) { $why += "a zoom item could not be pressed through UI Automation (pressed: $($pressed -join ', '))" }
                    elseif ($null -eq $h0 -or $null -eq $hIn -or $null -eq $hReset -or $null -eq $hOut) { $why += 'the heading rectangle could not be read through UI Automation' }
                    else {
                        $facts += ("heading height 100 %: {0:N0}, Zoom in: {1:N0}, Reset: {2:N0}, Zoom out: {3:N0}" -f $h0.Height, $hIn.Height, $hReset.Height, $hOut.Height)
                        if ($hIn.Height -le $h0.Height + 2) { $why += 'Zoom in did not enlarge the page' }
                        if ([Math]::Abs($hReset.Height - $h0.Height) -gt 2) { $why += 'the zoom value item (Reset) did not return the page to 100 %' }
                        if ($hOut.Height -ge $h0.Height - 2) { $why += 'Zoom out did not shrink the page' }
                    }
                    Write-Host ("  S8 facts: " + ($facts -join '; '))
                    if ($why.Count -eq 0 -and $facts.Count -gt 0) { Add-Scene 'S8' 'PASS' ('document panel zoom on the real Runtime: ' + ($facts -join '; ')) }
                    elseif ($why.Count -gt 0 -and $facts.Count -eq 0) { Add-Scene 'S8' 'COULD NOT VERIFY' ($why -join '; ') }
                    else { Add-Scene 'S8' 'FAIL' ($why -join '; ') }
                }
                if (Want 'S9') {
                    $facts = @(); $why = @()
                    # the find: the panel item opens the real in-place editor (a text box laid over the item);
                    # the term is set through the Value pattern and confirmed by an Enter posted to that box
                    $query = Open-FindBox $s8Viewer
                    $queryValue = $null
                    if ($null -ne $query) {
                        $queryHwnd = [IntPtr]$query.Current.NativeWindowHandle
                        if ($queryHwnd -eq [IntPtr]::Zero -or -not $query.TryGetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern, [ref]$queryValue)) { $query = $null }
                    }
                    $pressed = @()
                    $counterName = Get-MatchCount $s8Viewer
                    if ($counterName.Length -gt 0) { Write-Host "  S9 counter item: '$counterName'" }
                    else { Write-Host '  S9 counter item: not found on the panel' }
                    if ($null -eq $query) { $why += 'the find editor box is not reachable through UI Automation' }
                    elseif ($null -eq $h0) { $why += 'the heading rectangle could not be read' }
                    else {
                        $queryValue.SetValue('needle')
                        Start-Sleep -Milliseconds 300 # Native: sub-second UI settle / poll loop
                        [FmsHtmlScenesNative]::PostKey($queryHwnd, 0x0D); $null = Wait-FileDoDuration '1500ms'    # Enter on a new term starts the find: match 1
                        $t1 = (Get-HeadingRect $w $fMarker).Top
                        [FmsHtmlScenesNative]::PostKey($queryHwnd, 0x0D); $null = Wait-FileDoDuration '1500ms'    # the same term: match 2, far below
                        $t2 = (Get-HeadingRect $w $fMarker).Top
                        [FmsHtmlScenesNative]::PostKey($queryHwnd, 0x0D); $null = Wait-FileDoDuration '1500ms'    # match 3, further down
                        $t3 = (Get-HeadingRect $w $fMarker).Top
                        [FmsHtmlScenesNative]::PostKey($queryHwnd, 0x0D); $null = Wait-FileDoDuration '1500ms'    # wraps to match 1
                        $t4 = (Get-HeadingRect $w $fMarker).Top
                        $pressed += [bool]([FmsHtmlScenesNative]::PostShiftedKey($queryHwnd, 0x0D, 1500))     # Shift+Enter: back to match 3
                        $t5 = (Get-HeadingRect $w $fMarker).Top
                        $facts += ("heading top: start {0:N0}, match 1 {1:N0}, match 2 {2:N0}, match 3 {3:N0}, wrap {4:N0}, previous {5:N0}" -f $h0.Top, $t1, $t2, $t3, $t4, $t5)
                        if ($t2 -ge $t1 - 300) { $why += 'Next did not scroll to the second match' }
                        if ($t3 -ge $t2 - 300) { $why += 'Next did not scroll to the third match' }
                        if ([Math]::Abs($t4 - $t1) -gt 100) { $why += 'Next after the last match did not wrap to the first' }
                        if ([Math]::Abs($t5 - $t3) -gt 100) { $why += 'Previous after the wrap did not go to the last match' }
                    }
                    Write-Host ("  S9 facts: " + ($facts -join '; '))
                    if ($why.Count -eq 0) { Add-Scene 'S9' 'PASS' ('find through the panel editor on the real Runtime (3 matches, case-insensitive, wraps both ways): ' + ($facts -join '; ') + '; the counter item is reported, not judged (see the counter line)') }
                    elseif ($null -eq $query -or $pressed -contains $false) { Add-Scene 'S9' 'COULD NOT VERIFY' ($why -join '; ') }
                    else { Add-Scene 'S9' 'FAIL' ($why -join '; ') }
                }
            }
        } finally {
            Write-Host "  S8/S9 viewer: $(Stop-Viewer $s8Viewer)"
        }
    }

    # ----- helpers of S10-S12 --------------------------------------------------------------------------
    $docContext  = 'Документ: клавиши работают с текстом'   # the panel's context readout (UpdateHtmlViewContext)
    $fileContext = 'Просмотр: клавиши сортируют файлы'

    # The page's own windows inside the viewer: child windows that belong to a msedgewebview2 descendant.
    function Get-PageWindows($Process) {
        $w = Get-WindowHandle $Process
        if ($w -eq [IntPtr]::Zero) { return @() }
        $pids = @(Get-WebViewDescendants $Process.Id | ForEach-Object { [int]$_.ProcessId })
        return @([FmsHtmlScenesNative]::ChildWindows($w) | ForEach-Object {
            $p = $_ -split '\|'
            [pscustomobject]@{ Handle = [IntPtr][long]$p[0]; Class = $p[1]; Pid = [int]$p[2] }
        } | Where-Object { $pids -contains $_.Pid })
    }

    # Puts the keyboard focus into the page the way a user does - first through UI Automation (the page's
    # document element), then by a click posted to the page's own window - and returns the window the posted
    # keys go to: the focus window of the page's GUI thread. Nothing is typed into any other application.
    function Enter-Page($Process, [string]$Marker) {
        $result = [pscustomobject]@{ Entered = $false; Route = ''; Target = [IntPtr]::Zero; Note = '' }
        $w = Get-WindowHandle $Process
        $pages = @(Get-PageWindows $Process)
        if ($pages.Count -eq 0) { $result.Note = 'no page window of a msedgewebview2 descendant inside the viewer'; return $result }
        $result.Note = 'page windows: ' + (($pages | ForEach-Object { $_.Class } | Sort-Object -Unique) -join ', ')
        try {
            $root = [System.Windows.Automation.AutomationElement]::FromHandle($w)
            $c = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::Document)
            $doc = $root.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $c)
            if ($null -ne $doc) { $doc.SetFocus(); $result.Route = 'UI Automation focus on the page document' }
        } catch { $result.Note += "; UIA SetFocus: $($_.Exception.Message)" }
        $result.Entered = Wait-Until { Test-ViewerText $Process $docContext } 5 300
        if (-not $result.Entered) {
            $rect = Get-HeadingRect $w $Marker
            $widget = @($pages | Where-Object { $_.Class -eq 'Chrome_RenderWidgetHostHWND' }) + @($pages)
            if ($null -ne $rect -and $widget.Count -gt 0) {
                [FmsHtmlScenesNative]::PostClick($widget[0].Handle, [int]($rect.Left + 20), [int]($rect.Top + $rect.Height / 2))
                $result.Route = 'a click posted to the page window'
                $result.Entered = Wait-Until { Test-ViewerText $Process $docContext } 5 300
            }
        }
        $focus = [FmsHtmlScenesNative]::FocusOf($pages[0].Handle)
        $pagePids = @($pages | ForEach-Object { $_.Pid })
        # Chromium takes keyboard messages on its Chrome_WidgetWin_1 window; Chrome_RenderWidgetHostHWND is the
        # legacy accessibility child that can hold the Win32 focus after a UI Automation SetFocus, and a key
        # posted to it is dropped (2026-10-29: End did not scroll). So the focus window counts only by its process.
        $focusPid = if ($focus -ne [IntPtr]::Zero) { [FmsHtmlScenesNative]::PidOf($focus) } else { -1 }
        $keyWindows = @($pages | Where-Object { $_.Class -eq 'Chrome_WidgetWin_1' -and $_.Pid -eq $focusPid }) +
                 @($pages | Where-Object { $_.Class -eq 'Chrome_WidgetWin_1' })
        if ($keyWindows.Count -gt 0) { $result.Target = $keyWindows[0].Handle }
        elseif ($focus -ne [IntPtr]::Zero -and ($pagePids -contains $focusPid)) { $result.Target = $focus }
        $result.Note += "; focus window $([FmsHtmlScenesNative]::Describe($focus)); keys go to $([FmsHtmlScenesNative]::Describe($result.Target))"
        return $result
    }


    function New-Page([string]$Path, [string]$Title, [string]$Marker, [string]$Extra = '') {
        [void](Write-FileDoText -Path $Path -Text "<!DOCTYPE html><html><head><meta charset=`"utf-8`"><title>$Title</title><style>body{font:28px `"Segoe UI`",sans-serif;margin:40px}</style></head><body><h1>$Marker</h1><p>$Title</p>$Extra</body></html>" -Replace)
    }

    # ----- S10: keys typed while the PAGE has the focus (H09 page half, AC-5) ------------------------------
    # Section 11.2: inside the document B/N/digits/Delete keep their document meaning and never sort or delete;
    # Escape leaves the document and the canvas keys work again. The keys are posted to the page's own focus
    # window (never typed); End scrolling the page is the positive control that a posted key reaches the page.
    if (Want 'S10') {
        Lend-HtmlOn
        $gDir = Join-Path $WorkDir 'fixtures\g'
        $gSlot = Join-Path $WorkDir 'fixtures\g-slot1'
        foreach ($d in $gDir, $gSlot) { if (Test-FileDoPath -Path $d) { Remove-FileDoItem -Path $d -Permanent } }
        New-FileDoDirectory -Path $gDir, $gSlot | Out-Null
        Lend-Setting 'ConfirmDelete' 'never'
        Lend-Setting 'DeleteToRecycleBin' '0'
        Lend-Setting 'IncludeDocumentInNavigation' '1'
        Lend-Setting 'MoveOn1' $gSlot
        $g1 = Join-Path $gDir 'g1.html'; $g2 = Join-Path $gDir 'g2.html'
        New-Page $g1 'FMS G1' 'FMS-HTML-PAGE-G1 marker' '<div style="height:5000px">tall</div><p>bottom of g1</p>'
        New-Page $g2 'FMS G2' 'FMS-HTML-PAGE-G2 marker'
        $o = Open-HtmlScene $g1 'FMS-HTML-PAGE-G1 marker'
        $s10Viewer = $o.Process
        try {
            if (-not $o.Ready) { Add-Scene 'S10' 'COULD NOT VERIFY' 'the first page did not come up in the HTML view' }
            else {
                $w = Get-WindowHandle $s10Viewer
                $facts = @(); $why = @(); $escapeUnproven = $false
                $startsOnCanvas = Test-ViewerText $s10Viewer $fileContext
                $facts += "opens with canvas keys: $startsOnCanvas"
                $enter = Enter-Page $s10Viewer 'FMS-HTML-PAGE-G1 marker'
                Write-Host "  S10 enter: route '$($enter.Route)', entered $($enter.Entered); $($enter.Note)"
                if (-not $enter.Entered -or $enter.Target -eq [IntPtr]::Zero) {
                    Add-Scene 'S10' 'COULD NOT VERIFY' "the page could not be given the keyboard focus ($($enter.Note))"
                } else {
                    $facts += "focus entered the page by $($enter.Route)"
                    $t0 = (Get-HeadingRect $w 'FMS-HTML-PAGE-G1 marker').Top
                    [FmsHtmlScenesNative]::PostKey($enter.Target, 0x23); $null = Wait-FileDoDuration '1500ms'   # End
                    $hEnd = Get-HeadingRect $w 'FMS-HTML-PAGE-G1 marker'
                    $tEnd = if ($null -ne $hEnd) { $hEnd.Top } else { [double]::NegativeInfinity }
                    $scrolled = $tEnd -lt $t0 - 1000
                    $facts += ("End inside the page scrolled it: {0} (heading top {1:N0} -> {2:N0})" -f $scrolled, $t0, $tEnd)
                    if (-not $scrolled) {
                        Add-Scene 'S10' 'COULD NOT VERIFY' ("a key posted to the page's focus window did not reach the page (End did not scroll: {0:N0} -> {1:N0}), so the silence of the other keys would prove nothing" -f $t0, $tEnd)
                    } else {
                        [FmsHtmlScenesNative]::PostKey($enter.Target, 0x24); Start-Sleep -Milliseconds 800 # Native: sub-second UI settle / poll loop     # Home
                        foreach ($k in @(@{ Vk = 0x4E; Name = 'N' }, @{ Vk = 0x42; Name = 'B' }, @{ Vk = 0x20; Name = 'Space' }, @{ Vk = 0x31; Name = '1' }, @{ Vk = 0x2E; Name = 'Delete' })) {
                            [FmsHtmlScenesNative]::PostKey($enter.Target, $k.Vk)
                            $null = Wait-FileDoDuration '1500ms'
                            $still = (Update-Viewer $s10Viewer) -and (Test-RenderedText (Get-WindowHandle $s10Viewer) 'FMS-HTML-PAGE-G1 marker') -and -not (Test-RenderedText (Get-WindowHandle $s10Viewer) 'FMS-HTML-PAGE-G2 marker')
                            $kept = (Test-FileDoPath -Path $g1) -and (@(@(Get-FileDoFiles -Path $gSlot -Depth 1 -FullWalk) + @(Get-FileDoDirectories -Path $gSlot)).Count -eq 0)
                            $facts += "$($k.Name) in the page: same page $still, file in place and slot empty $kept"
                            if (-not $still) { $why += "$($k.Name) typed in the page changed the shown file" }
                            if (-not $kept) { $why += "$($k.Name) typed in the page moved or deleted the file" }
                        }
                        $stillDoc = Test-ViewerText $s10Viewer $docContext
                        $focusBeforeEscape = [FmsHtmlScenesNative]::Describe([FmsHtmlScenesNative]::FocusOf($enter.Target))
                        [FmsHtmlScenesNative]::PostKey($enter.Target, 0x1B)                                  # Escape
                        $left = Wait-Until { Test-ViewerText $s10Viewer $fileContext } 5 300
                        $leftRoute = 'readout read at once'
                        if (-not $left) {
                            # The context readout lives on the pinned document panel, so it cannot hide with a strip;
                            # a miss is a real miss and the panel's state goes into the note.
                            $leftRoute = "re-read failed; focus before Escape $focusBeforeEscape, after it $([FmsHtmlScenesNative]::Describe([FmsHtmlScenesNative]::FocusOf($enter.Target))); document readout still shown $(Test-ViewerText $s10Viewer $docContext)"
                        }
                        $facts += "document context held through the keys $stillDoc; Escape returned to the file keys $left ($leftRoute)"
                        if (-not $left) {
                            # A posted Escape took effect in 4 of 11 runs on 2026-10-29 while the other posted keys
                            # always reached the page, so a miss is not judged a defect from posted input: the visible
                            # return action is used instead and Escape is left to a real keyboard (hand check).
                            $escapeUnproven = $true
                            $returned = [bool](Invoke-ViewerItem $s10Viewer 'Вернуться к файлам')
                            $left = $returned -and (Wait-Until { Test-ViewerText $s10Viewer $fileContext } 5 300)
                            $facts += "the visible return action ('Вернуться к файлам', pressed $returned) returned to the file keys $left"
                            if (-not $left) { $why += 'neither Escape nor the visible return action returned to the file keys' }
                        }
                        if ($left) {
                            [FmsHtmlScenesNative]::PostKey((Get-WindowHandle $s10Viewer), 0x20)               # Space on the canvas
                            $paged = Wait-Marker $s10Viewer 'FMS-HTML-PAGE-G2 marker' 20
                            $facts += "Space on the canvas after Escape paged to the next file: $paged"
                            if (-not $paged) { $why += 'after Escape a canvas Space did not page to the next file' }
                        }
                    }
                    $shot = if (Update-Viewer $s10Viewer) { Save-WindowShot (Get-WindowHandle $s10Viewer) 's10-page-keys.png' } else { '(viewer gone)' }
                    Write-Host ("  S10 facts: " + ($facts -join '; ') + "; shot $shot")
                    if (-not ($scenes | Where-Object { $_.Id -eq 'S10' })) {
                        if ($why.Count -gt 0) { Add-Scene 'S10' 'FAIL' ($why -join '; ') }
                        elseif ($escapeUnproven) { Add-Scene 'S10' 'COULD NOT VERIFY' ('keys typed in the page stayed in the page, but a posted Escape did not take effect this run, so its return to the file keys is left to a real keyboard: ' + ($facts -join '; ')) }
                        else { Add-Scene 'S10' 'PASS' ('keys typed in the page stay in the page: ' + ($facts -join '; ')) }
                    }
                }
            }
        } finally {
            Write-Host "  S10 viewer: $(Stop-Viewer $s10Viewer)"
        }
        $null = Wait-FileDoDuration '2s'
    }

    # ----- S11: move and copy into folder slots against an open page (H12) --------------------------------
    # The digit moves the shown page into its slot, Shift + a top-row digit copies it (the copy advances to
    # the next file by default); the resources the page links stay where they are, and the HTML view stays up.
    if (Want 'S11') {
        Lend-HtmlOn
        $hDir = Join-Path $WorkDir 'fixtures\h'
        $hMove = Join-Path $WorkDir 'fixtures\h-slot1-move'
        $hCopy = Join-Path $WorkDir 'fixtures\h-slot2-copy'
        foreach ($d in $hDir, $hMove, $hCopy) { if (Test-FileDoPath -Path $d) { Remove-FileDoItem -Path $d -Permanent } }
        New-FileDoDirectory -Path (Join-Path $hDir 'res'), $hMove, $hCopy | Out-Null
        [void](Write-FileDoText -Path (Join-Path $hDir 'res\h.css') -Text 'h1{color:#7a1f1f}' -Replace)
        Lend-Setting 'IncludeDocumentInNavigation' '1'
        Lend-Setting 'AdvanceAfterCopy' '1'
        Lend-Setting 'MoveOn1' $hMove
        Lend-Setting 'MoveOn2' $hCopy
        foreach ($n in 1, 2, 3) { New-Page (Join-Path $hDir "h$n.html") "FMS H$n" "FMS-HTML-PAGE-H$n marker" '<link rel="stylesheet" href="res/h.css">' }
        $h1 = Join-Path $hDir 'h1.html'; $h2 = Join-Path $hDir 'h2.html'
        $o = Open-HtmlScene $h1 'FMS-HTML-PAGE-H1 marker'
        $s11Viewer = $o.Process
        try {
            if (-not $o.Ready) { Add-Scene 'S11' 'COULD NOT VERIFY' 'the first page did not come up in the HTML view' }
            else {
                $w = Get-WindowHandle $s11Viewer
                $facts = @(); $why = @()
                # 1. Shift+2: copy h1 into slot 2, h1 stays, the view advances to h2
                $shifted = [FmsHtmlScenesNative]::PostShiftedKey($w, 0x32, 1500)
                $copied = Wait-Until { Test-FileDoPath -Path (Join-Path $hCopy 'h1.html') } 15 300
                $advanced = Wait-Marker $s11Viewer 'FMS-HTML-PAGE-H2 marker' 20
                $sameBytes = $copied -and ((Get-FileDoSha256 -Path (Join-Path $hCopy 'h1.html')) -eq (Get-FileDoSha256 -Path $h1))
                $facts += "Shift+2 (Shift lent: $shifted): copy in slot 2 $copied, identical $sameBytes, original kept $(Test-FileDoPath -Path $h1), advanced to H2 $advanced"
                if (-not $shifted) { Add-Scene 'S11' 'COULD NOT VERIFY' 'Shift could not be held for the posted key (the viewer input queue could not be attached)' }
                else {
                    if (-not $copied -or -not $sameBytes) { $why += 'Shift+2 did not copy the shown page into slot 2' }
                    if (-not (Test-FileDoPath -Path $h1)) { $why += 'Shift+2 removed the original (a move, not a copy)' }
                    if (-not $advanced) { $why += 'the copy did not advance to the next page (AdvanceAfterCopy lent on)' }
                    # 2. 1: move h2 into slot 1, h2 leaves the folder, another page comes up in the HTML view
                    if ($advanced) {
                        $null = Wait-FileDoDuration '1s'
                        [FmsHtmlScenesNative]::PostKey((Get-WindowHandle $s11Viewer), 0x31)
                        $moved = Wait-Until { (Test-FileDoPath -Path (Join-Path $hMove 'h2.html')) -and -not (Test-FileDoPath -Path $h2) } 20 300
                        $next = $moved -and ((Wait-Marker $s11Viewer 'FMS-HTML-PAGE-H3 marker' 20) -or (Wait-Marker $s11Viewer 'FMS-HTML-PAGE-H1 marker' 5))
                        $stillHtml = (Update-Viewer $s11Viewer) -and ($null -ne (Find-DocumentPanel $s11Viewer))
                        $facts += "1: h2.html moved into slot 1 $moved, another page shown $next, HTML view up $stillHtml"
                        if (-not $moved) { $why += 'the digit 1 did not move the shown page into slot 1' }
                        elseif (-not $next) { $why += 'after the move no other page was shown' }
                        elseif (-not $stillHtml) { $why += 'the viewer left the HTML view or exited after the move' }
                    }
                    $cssKept = (Test-FileDoPath -Path (Join-Path $hDir 'res\h.css')) -and -not (Test-FileDoPath -Path (Join-Path $hMove 'res'))
                    $facts += "linked stylesheet left in place $cssKept"
                    if (-not $cssKept) { $why += 'the linked stylesheet moved with the page' }
                    $shot = if (Update-Viewer $s11Viewer) { Save-WindowShot (Get-WindowHandle $s11Viewer) 's11-after-move.png' } else { '(viewer gone)' }
                    Write-Host ("  S11 facts: " + ($facts -join '; ') + "; shot $shot")
                    if ($why.Count -eq 0) { Add-Scene 'S11' 'PASS' ('copy and move into folder slots against an open page: ' + ($facts -join '; ')) }
                    else { Add-Scene 'S11' 'FAIL' ($why -join '; ') }
                }
            }
        } finally {
            Write-Host "  S11 viewer: $(Stop-Viewer $s11Viewer)"
        }
        $null = Wait-FileDoDuration '2s'
    }

    # ----- S12: print, browser hand-off and source (H14) ------------------------------------------------
    # Print opens the browser print dialog over the page and Cancel closes it with nothing printed; Open in
    # browser starts the resolved browser on the page (a tab of the default browser stays open - it is the
    # proof); Show source turns the page into the read-only text preview of the same file.
    if (Want 'S12') {
        Lend-HtmlOn
        $iDir = Join-Path $WorkDir 'fixtures\i'
        if (Test-FileDoPath -Path $iDir) { Remove-FileDoItem -Path $iDir -Permanent }
        New-FileDoDirectory -Path $iDir | Out-Null
        $iTitle = 'FMS-H14-' + [guid]::NewGuid().ToString('N').Substring(0, 8)
        $i1 = Join-Path $iDir 'i1.html'
        New-Page $i1 $iTitle 'FMS-HTML-PAGE-I1 marker'
        $o = Open-HtmlScene $i1 'FMS-HTML-PAGE-I1 marker'
        $s12Viewer = $o.Process
        try {
            if (-not $o.Ready) { Add-Scene 'S12' 'COULD NOT VERIFY' 'the page did not come up in the HTML view' }
            else {
                $w = Get-WindowHandle $s12Viewer
                $facts = @(); $why = @(); $unknown = @()
                # 1. print: a Cancel button appears (in the viewer's tree or a new window of the page's processes)
                $pagePids = @(Get-WebViewDescendants $s12Viewer.Id | ForEach-Object { [int]$_.ProcessId }) + @($s12Viewer.Id)
                $before = @([FmsHtmlScenesNative]::TopLevelWindows())
                $cancelNames = 'Отмена', 'Cancel'
                $findCancel = {
                    $roots = @([System.Windows.Automation.AutomationElement]::FromHandle((Get-WindowHandle $s12Viewer)))
                    foreach ($t in [FmsHtmlScenesNative]::TopLevelWindows()) {
                        $p = $t -split '\|', 4
                        if ($before -notcontains $t -and ($pagePids -contains [int]$p[2])) { try { $roots += [System.Windows.Automation.AutomationElement]::FromHandle([IntPtr][long]$p[0]) } catch { } }
                    }
                    foreach ($r in $roots) {
                        foreach ($n in $cancelNames) {
                            $c = New-Object System.Windows.Automation.AndCondition(
                                (New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty, $n)),
                                (New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::Button)),
                                (New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::FrameworkIdProperty, 'Chrome')))   # the browser's dialog, not a WinForms button
                            $e = $r.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $c)
                            if ($null -ne $e) { return $e }
                        }
                    }
                    return $null
                }
                $cancelBefore = $null -ne (& $findCancel)
                $printOk = Invoke-ViewerItem $s12Viewer 'Печать'
                $cancel = $null
                [void](Wait-Until { $script:cancelHit = & $findCancel; $null -ne $script:cancelHit } 15 700)
                $cancel = $script:cancelHit
                $newWindows = @([FmsHtmlScenesNative]::TopLevelWindows() | Where-Object { $before -notcontains $_ })
                Write-Host ("  S12 print: panel item pressed $printOk; Cancel button found $($null -ne $cancel); new top-level windows: " + ($(if ($newWindows.Count) { $newWindows -join ' || ' } else { 'none' })))
                $printShot = Save-WindowShot (Get-WindowHandle $s12Viewer) 's12-print-dialog.png'
                if ($cancelBefore) { $unknown += 'a browser Cancel button was already on screen before Print, so its appearance proves nothing' }
                elseif ($null -eq $cancel) { $unknown += 'no print dialog with a Cancel button could be found after Print (UI Automation)' }
                else {
                    $cancelName = try { $cancel.Current.Name } catch { '?' }
                    $pat = $null
                    $closed = $false
                    if ($cancel.TryGetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern, [ref]$pat)) {
                        $pat.Invoke()
                        $closed = Wait-Until { $null -eq (& $findCancel) } 10 500
                    }
                    if (Update-Viewer $s12Viewer) { [FmsHtmlScenesNative]::PostKey((Get-WindowHandle $s12Viewer), 0x10); Start-Sleep -Milliseconds 600 } # Native: sub-second UI settle / poll loop
                    $stillHtml = (Update-Viewer $s12Viewer) -and ($null -ne (Find-DocumentPanel $s12Viewer)) -and (Test-RenderedText (Get-WindowHandle $s12Viewer) 'FMS-HTML-PAGE-I1 marker')
                    $facts += "Print opened the print dialog (the browser's own Cancel button '$cancelName' appeared, none before), Cancel closed it $closed, page still shown $stillHtml (shot $printShot)"
                    if (-not $closed) { $why += 'Cancel did not close the print dialog' }
                    if (-not $stillHtml) { $why += 'the page was gone after the print dialog' }
                }
                # 2. browser hand-off: a top-level window of another process takes the page's title
                $browserExe = ''
                try {
                    $choice = [string](Get-FileDoRegistryValue -Key 'HKCU:\Software\Microsoft\Windows\Shell\Associations\UrlAssociations\https\UserChoice' -Name 'ProgId')
                    $browserExe = $choice
                } catch { }
                $invoked = Invoke-ViewerItem $s12Viewer 'Открыть в браузере'
                $hit = $null
                [void](Wait-Until {
                    $script:browserHit = @([FmsHtmlScenesNative]::TopLevelWindows() | Where-Object { ($_ -split '\|', 4)[3] -like "*$iTitle*" -and [int](($_ -split '\|', 4)[2]) -ne $s12Viewer.Id }) | Select-Object -First 1
                    $null -ne $script:browserHit } 20 700)
                $hit = $script:browserHit
                if (-not $invoked) { $unknown += 'the Open in browser button could not be pressed through UI Automation' }
                elseif ($null -eq $hit) { $unknown += "no browser window took the page title '$iTitle' within 20 s after Open in browser (https handler $browserExe)" }
                else {
                    $hp = $hit -split '\|', 4
                    $proc = Get-Process -Id ([int]$hp[2]) -ErrorAction SilentlyContinue # Native: single-PID lookup for ProcessName (browser hand-off check)
                    $facts += "Open in browser: '$($hp[3])' in $(if ($proc) { $proc.ProcessName } else { 'pid ' + $hp[2] }) (https handler $browserExe; the tab stays open)"
                }
                # 3. source: the document panel goes (the window's pin is on for the run - a hidden panel is
                #    not a gone one), the same file stays on screen as text
                $sourceOk = Invoke-ViewerItem $s12Viewer 'Исходный текст'
                $gone = $sourceOk -and (Wait-Until {
                    if (-not (Update-Viewer $s12Viewer)) { return $false }
                    ($null -eq (Find-DocumentPanel $s12Viewer)) -and -not (Test-RenderedText (Get-WindowHandle $s12Viewer) 'FMS-HTML-PAGE-I1 marker') } 15 500)
                $null = Wait-FileDoDuration '1s'
                $alive = Update-Viewer $s12Viewer
                $srcShot = if ($alive) { Save-WindowShot (Get-WindowHandle $s12Viewer) 's12-source.png' } else { '(viewer gone)' }
                $title = if ($alive) { $s12Viewer.MainWindowTitle } else { '' }
                $facts += "Show source (panel item pressed $sourceOk): document panel and rendered page gone $gone, viewer alive $alive, window title '$title' (shot $srcShot)"
                if (-not $sourceOk) { $unknown += 'the Show source item could not be pressed through UI Automation' }
                elseif (-not $gone -or -not $alive) { $why += 'Show source did not leave the HTML view for the text preview' }
                Write-Host ("  S12 facts: " + ($facts -join '; '))
                if ($why.Count -gt 0) { Add-Scene 'S12' 'FAIL' ($why -join '; ') }
                elseif ($unknown.Count -gt 0) { Add-Scene 'S12' 'COULD NOT VERIFY' (($unknown + $facts) -join '; ') }
                else { Add-Scene 'S12' 'PASS' ('print, browser hand-off and source: ' + ($facts -join '; ')) }
            }
        } finally {
            Write-Host "  S12 viewer: $(Stop-Viewer $s12Viewer)"
        }
    }
}
catch {
    $harnessError = "$($_.Exception.Message) at line $($_.InvocationInfo.ScriptLineNumber)"
}
finally {
    if ($null -ne $viewer) { Write-Host "  viewer (cleanup): $(Stop-Viewer $viewer)" }
    Get-FileDoProcesses -Name 'FastMediaSorter_LITE' |
        Where-Object { $_.path -eq $ExePath } | ForEach-Object { try { $null = Stop-FileDoProcess -ProcessId $_.pid -Force } catch { } }
    $null = Wait-FileDoDuration '2s'

    # Folders this run made and the viewer left behind: removed by exact path, GUID-named children of
    # the owned parents only. An empty documents\webview tree this run created goes too.
    foreach ($u in (@($created) + @($extra))) {
        $parent = Split-Path -Parent $u
        $isOwned = ($parent -eq (Join-Path $udfRoot 'local') -or $parent -eq (Join-Path $udfRoot 'online')) -and
            ((Split-Path -Leaf $u) -match '^[0-9a-f]{32}$')
        if ($isOwned -and (Test-FileDoPath -Path $u)) { Remove-FileDoItem -Path $u -Permanent -IgnoreErrors }
    }
    if ($null -ne $rootExistedBefore -and -not $rootExistedBefore) {
        foreach ($d in (Join-Path $udfRoot 'local'), (Join-Path $udfRoot 'online'), $udfRoot, (Split-Path -Parent $udfRoot)) {
            if ((Test-FileDoPath -Path $d) -and @(@(Get-FileDoFiles -Path $d -Depth 1 -FullWalk) + @(Get-FileDoDirectories -Path $d)).Count -eq 0) {
                Remove-FileDoItem -Path $d -Permanent -IgnoreErrors
            }
        }
    }

    # The whole key goes back: delete (so a value the viewer added goes too), import, export again, compare.
    if ($keyExisted) {
        & reg.exe delete $regKey /f 2>&1 | Out-Null
        & reg.exe import $regBackup 2>&1 | Out-Null
        if ($LASTEXITCODE -ne 0) { Write-Host "  The settings import FAILED - the export is at $regBackup" }
        & reg.exe export $regKey $regAfter /y 2>&1 | Out-Null
        if ((Test-FileDoPath -Path $regAfter) -and (Test-FileDoPath -Path $regBackup)) {
            $restoreIdentical = ((Get-FileDoSha256 -Path $regAfter) -eq (Get-FileDoSha256 -Path $regBackup))
        } else { $restoreIdentical = $false }
    } else {
        & reg.exe delete $regKey /f 2>&1 | Out-Null
        $restoreIdentical = -not (Test-Path -LiteralPath $regPath) # Native: registry provider (HKCU:)
    }
    Write-Host ("Settings restored; the re-export is {0} the export taken before the run." -f $(if ($restoreIdentical) { 'byte-identical to' } else { 'DIFFERENT from' }))
}

# --- verdict ---------------------------------------------------------------------------------

$scenes = @($scenes | Sort-Object { [int]$_.Id.Substring(1) })   # S4 runs before S3 (it needs the viewer S2 left running)
Write-Host ''
Write-Host 'Scene           Result'
foreach ($s in $scenes) { Write-Host ("{0,-3} {1,-16} {2}" -f $s.Id, $s.Result, $s.Reason) }
$summary = ($scenes | ForEach-Object { "$($_.Id) $($_.Result)" }) -join ', '

if ($null -ne $harnessError) { Exit-Verdict $check 2 "the harness failed mid-run: $harnessError; $summary" }
if (-not $restoreIdentical) { Exit-Verdict $check 2 "the settings key was not restored byte for byte (export kept in $WorkDir); $summary" }
$expected = @($allScenes | Where-Object { Want $_ })
$missing = @($expected | Where-Object { $id = $_; -not @($scenes | Where-Object { $_.Id -eq $id }) })
if ($missing.Count -gt 0) { Exit-Verdict $check 2 "scene(s) never reached: $($missing -join ', '); $summary" }
$codes = @($scenes | ForEach-Object { switch ($_.Result) { 'PASS' { 0 } 'FAIL' { 1 } default { 2 } } })
$code = Get-AggregateCode $codes
Exit-Verdict $check $code $summary
