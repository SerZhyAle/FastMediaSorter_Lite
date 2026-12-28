<#
.SYNOPSIS
    Closes the proof 092 owes: replaying a secure container's video for "Repeat" must keep
    the LibVLC art-cache watch, so no cover is re-extracted to disk.

.DESCRIPTION
    SPECIFICATION_SECURE_COVER_RE_EXTRACTED_ON_REPEAT_REOPEN.md section 3 asked for a run
    "with a sealed MKV or MP4 that carries a cover" and 068 section 8 recorded that no
    harness existed for it. This is that harness. It drives the built modern viewer on
    screen - the art extraction happens inside LibVLC's demuxer the moment an input opens,
    so a unit test cannot see it - and judges by numbers:

    Scene A (sensitivity): the same video UNSEALED, cover and artist/album metadata on it,
    played by the viewer. LibVLC must extract the cover into its art cache. If it does not,
    the environment is wrong and any "empty" result about the sealed scene is worthless,
    so the run answers COULD NOT VERIFY, never PASS.

    Scene B (the ticket): the same video sealed into a .fd-sec container, started with
    Repeat ON. The viewer asks for the password, the video plays (the G-04 watch scrubs the
    first extraction), the harness opens the video's right-click menu and invokes
    "Повторять", which turns Repeat OFF. That is the toggle that reopens the media through
    RestartCurrentVideoPreservingPosition - the exact call site the ticket fixed -
    because ":input-repeat" is baked into the media when it is played and cannot be
    changed on a running one (TransportRules.RepeatToggleNeedsReopen, UX-413). Turning
    Repeat ON reopens nothing, so a run that started with Repeat off and switched it on
    would reach neither the fixed line nor any cover, and would "pass" for nothing. The
    harness then checks the art roots: the cover must NOT come back. A final "next file"
    navigation checks the last scrub left nothing behind either.

    Where the cache is: VlcArtCache.ArtRoots - "<exe dir>\portable\art" when a portable
    directory sits beside the executable, otherwise %APPDATA%\vlc\art. The harness creates
    the portable directory beside the built exe, so LibVLC's cache - and its config - go to
    a tree the run owns and the real %APPDATA%\vlc is only watched, never written. That
    watch is also an assertion: after every scene the user's own VLC tree must be unchanged.

    The viewer's registry settings are snapshotted and put back whole; the harness refuses
    to run while any viewer instance is alive, for the same reason OcrOverlayScenes refuses.

    The seal itself is built by a throwaway console project the harness writes into the
    work directory, compiling the same src/Secure sources - and the same test-only
    FdSecTestContainer.Pack writer - that Lite.Tests compiles. It exists only in this work
    directory: no shipped path can reach it (026 section 13 keeps the writer out of src on
    purpose).

.PARAMETER WorkDir
    Where scenes, the seal tool and the transcripts go. Default: %TEMP%\fms-sec-art-scenes.
    Kept after the run either way - it is the run's evidence.

.PARAMETER Ffmpeg
    Full path to ffmpeg.exe. Default: searched on PATH, then the Virtual Desktop bundled
    copy, then the winget ffmpeg packages.

.OUTPUTS
    Exit codes (CHECK-VERDICT): 0 = the sealed scene stayed clean and the sensitivity scene
    proved extraction works. 1 = a cover reached an art root (the defect the ticket is
    about), or a scene's assertion failed outright. 2 = could not verify: a missing exe or
    tool, a viewer already running, the password dialog or the video menu never came up.
    The last line is the verdict, `SecureRepeatArtScenes: <WORD> (..)`. Run it by hand.
#>
[CmdletBinding()]
param(
    [string]$WorkDir = (Join-Path $env:TEMP 'fms-sec-art-scenes'),
    [string]$Ffmpeg = '',
    [string]$ExePath = '',
    [string]$SealToolExe = '',
    [switch]$PrepareOnly,
    [switch]$UsePreparedScenes
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes

Add-Type -Namespace FmsHarness -Name Native -MemberDefinition @'
[System.Runtime.InteropServices.DllImport("user32.dll")]
public static extern bool SetForegroundWindow(System.IntPtr hWnd);
[System.Runtime.InteropServices.DllImport("user32.dll")]
public static extern void mouse_event(uint dwFlags, uint dx, uint dy, uint dwData, System.UIntPtr dwExtraInfo);
[System.Runtime.InteropServices.DllImport("user32.dll")]
public static extern bool SetProcessDPIAware();
[System.Runtime.InteropServices.DllImport("user32.dll")]
public static extern bool SetWindowPos(System.IntPtr hWnd, System.IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);
[System.Runtime.InteropServices.DllImport("user32.dll")]
public static extern bool ShowWindow(System.IntPtr hWnd, int nCmdShow);
[System.Runtime.InteropServices.DllImport("user32.dll")]
public static extern bool PostMessage(System.IntPtr hWnd, uint msg, System.IntPtr wParam, System.IntPtr lParam);
[System.Runtime.InteropServices.DllImport("user32.dll")]
public static extern System.IntPtr GetForegroundWindow();
[System.Runtime.InteropServices.DllImport("user32.dll")]
public static extern uint GetWindowThreadProcessId(System.IntPtr hWnd, out uint processId);
'@

# UIA hands out PHYSICAL screen coordinates; a DPI-unaware PowerShell would scale every
# cursor move and blit into its own virtualised space, and every click would land beside
# the element it aimed at. Take physical pixels before anything else draws.
[FmsHarness.Native]::SetProcessDPIAware() | Out-Null

                       # ..\Integration -> ..\tests -> the repository root
$repoRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$callerPwd = (Get-Location).ProviderPath
$WorkDir  = [IO.Path]::GetFullPath($WorkDir, $callerPwd)
$exe      = if ($ExePath) { [IO.Path]::GetFullPath($ExePath, $callerPwd) } else { Join-Path $repoRoot 'bin\Release\FastMediaSorter_LITE.exe' }
if ($SealToolExe) { $SealToolExe = [IO.Path]::GetFullPath($SealToolExe, $callerPwd) }
$regPath  = 'HKCU:\Software\VB and VBA Program Settings\SZA\FastMediaSorter'

. (Join-Path $repoRoot 'scripts\lib\Verdict.ps1')
. (Join-Path $repoRoot 'scripts\lib\FileDoCli.ps1')
. (Join-Path $repoRoot 'scripts\lib\ViewerLog.ps1')

# An unexpected terminating error must not surface as exit 1, which reads as a failed check.
# The finally blocks below still run first.
trap {
    Write-Host "  $($_.Exception.Message)"
    Exit-Verdict 'SecureRepeatArtScenes' 2 'the harness itself failed'
}

# The strings the UI will show, taken from the shipped tables (Localization.Menus.vb,
# Localization.Secure.vb) rather than guessed. This machine runs Russian; the sets cover
# every language the viewer ships, so the script survives a language change.
$repeatItemNames = @('Повторять', 'Repeat', 'Повторювати', 'Wiederholen', 'Ripeti', 'Repetir',
                     'Répéter', 'تكرار', 'दोहराएँ', 'পুনরাবৃত্তি', 'دہرائیں', '循环')
# "Повтор выключен" - the status line after the toggle turns Repeat OFF
$repeatOffNames  = @('Повтор выключен', 'Repeat off', 'Повтор вимкнено', 'Wiederholung aus',
                     'Ripetizione disattivata', 'Repetición desactivada', 'Répétition désactivée',
                     'Repetição desligada', 'التكرار متوقف', 'दोहराव बंद', 'পুনরাবৃত্তি বন্ধ',
                     'دہرانا بند', '循环已关闭')

$credential = 'fms092-ArtProbe'          # SendKeys-safe: letters, digits, hyphen
$artist     = 'FMS092 Artist'
$album      = 'Repeat Cover Probe'

# --- tools --------------------------------------------------------------------

function Find-Ffmpeg {
    if ($Ffmpeg -and (Test-FileDoPath -Path $Ffmpeg)) { return $Ffmpeg }
    $onPath = Get-Command ffmpeg.exe -ErrorAction SilentlyContinue
    if ($onPath) { return $onPath.Source }
    foreach ($known in @('C:\Program Files\Virtual Desktop Streamer\ffmpeg.exe')) {
        if (Test-FileDoPath -Path $known) { return $known }
    }
    $packages = Join-Path $env:LOCALAPPDATA 'Microsoft\WinGet\Packages'
    if (Test-FileDoPath -Path $packages) {
        $hit = Get-FileDoDirectories -Path $packages |
               Where-Object { $_.name -match '^(Gyan|yt-dlp)\.FFmpeg' } |
               ForEach-Object { Get-FileDoFiles -Path $_.fullPath -Name ffmpeg.exe } |
               Select-Object -First 1
        if ($hit) { return $hit.fullPath }
    }
    return ''
}

function Find-Dotnet {
    $onPath = Get-Command dotnet.exe -ErrorAction SilentlyContinue
    if ($onPath) { return $onPath.Source }
    if (Test-FileDoPath -Path 'C:\Program Files\dotnet\dotnet.exe') { return 'C:\Program Files\dotnet\dotnet.exe' }
    return ''
}

# --- art roots ----------------------------------------------------------------
# VlcArtCache.ArtRoots, mirrored for the assertions: both places LibVLC may write, plus
# the two parent trees that get listed before and after every scene.

$exeDir      = Split-Path -Parent $exe
$portableDir = Join-Path $exeDir 'portable'
$appdataVlc  = Join-Path $env:APPDATA 'vlc'

function Get-TreeListing([string]$Root) {
    if (-not (Test-FileDoPath -Path $Root)) { return @() }
    # FileDO reports 7-digit tick precision in ISO-8601 modTime (live and fallback).
    Get-FileDoFiles -Path $Root -ExcludeHidden |
        ForEach-Object { '{0}|{1}|{2}' -f $_.path.Replace('/', '\'), $_.sizeBytes, [DateTimeOffset]::Parse($_.modTime, [Globalization.CultureInfo]::InvariantCulture).UtcTicks }
}

# --- the viewer is mine alone -------------------------------------------------

if ($PrepareOnly) {
    $ffmpeg = Find-Ffmpeg
    if (-not $ffmpeg) { Exit-Verdict 'SecureRepeatArtScenes' 2 'no ffmpeg.exe found - pass -Ffmpeg' }
    $dotnet = ''
    if ($SealToolExe) {
        if (-not (Test-FileDoPath -Path $SealToolExe -PathType Leaf)) {
            Exit-Verdict 'SecureRepeatArtScenes' 2 "seal tool exe not found: $SealToolExe"
        }
    } else {
        $dotnet = Find-Dotnet
        if (-not $dotnet) { Exit-Verdict 'SecureRepeatArtScenes' 2 'no dotnet SDK found - the seal tool needs one' }
    }
    Write-Subject 'SecureRepeatArtScenes' "prepare scenes only in $WorkDir (ffmpeg $ffmpeg)"
}

if (-not $PrepareOnly) {
    if (-not (Test-FileDoPath -Path $exe)) {
        Exit-Verdict 'SecureRepeatArtScenes' 2 "no modern viewer at $exe - run build.ps1 first"
    }
    if (-not $UsePreparedScenes) {
        $ffmpeg = Find-Ffmpeg
        if (-not $ffmpeg) { Exit-Verdict 'SecureRepeatArtScenes' 2 'no ffmpeg.exe found - pass -Ffmpeg' }
        if ($SealToolExe) {
            if (-not (Test-FileDoPath -Path $SealToolExe -PathType Leaf)) {
                Exit-Verdict 'SecureRepeatArtScenes' 2 "seal tool exe not found: $SealToolExe"
            }
            $dotnet = ''
        } else {
            $dotnet = Find-Dotnet
            if (-not $dotnet) { Exit-Verdict 'SecureRepeatArtScenes' 2 'no dotnet SDK found - the seal tool needs one' }
        }
    } else {
        $ffmpeg = ''
        $dotnet = ''
    }

    # A locked workstation runs LogonUI in the user's session: the screen then shows the lock
    # screen, the mouse cannot reach any window and a frame sample is a picture of the lock
    # screen's wallpaper - every step after this would be theatre (it was: a "moving picture"
    # on a locked machine was the desktop wallpaper, not the video). Say so up front.
    $mySession = (Get-Process -Id $PID).SessionId # Native: SessionId not exposed by Get-FileDoProcesses
    if (@(Get-FileDoProcessDetails -Name 'LogonUI' | Where-Object { $_.sessionId -eq $mySession }).Count -gt 0) {
        Exit-Verdict 'SecureRepeatArtScenes' 2 'the workstation is locked (LogonUI is running in this session) - unlock it and leave the desktop alone while the scenes run'
    }

    $running = @(@(Get-FileDoProcesses -Name 'FastMediaSorter_LITE') + @(Get-FileDoProcesses -Name 'FastMediaSorter_x86'))
    if ($running.Count -gt 0) {
        Exit-Verdict 'SecureRepeatArtScenes' 2 'a viewer is already running - stop it first, or its settings and environment win'
    }
    try {
        $probe = [System.Threading.Mutex]::OpenExisting('FastMediaSorterSingleInstanceMutex')
        $probe.Dispose()
        Exit-Verdict 'SecureRepeatArtScenes' 2 'the viewer single-instance mutex exists while no process matches - a foreign or elevated instance is alive'
    } catch [System.Threading.WaitHandleCannotBeOpenedException] {
        # nothing holds it - the run owns the viewer
    }

    $exeVersion = (Get-Item -LiteralPath $exe).VersionInfo.FileVersion # Native: PE FileVersion metadata not in Get-FileDoInfo
    Write-Subject 'SecureRepeatArtScenes' "$exe ($exeVersion), $(if ($UsePreparedScenes) { 'prepared scenes' } else { "ffmpeg $ffmpeg" }), scenes in $WorkDir"
}

# --- scenes -------------------------------------------------------------------

$scenesDir = Join-Path $WorkDir 'scenes'
$plainMp4  = Join-Path $scenesDir 'cover-video.mp4'
$coverJpg  = Join-Path $scenesDir 'cover.jpg'
$sealedDir = Join-Path $WorkDir 'sealed'
$sealedFd  = Join-Path $sealedDir 'video.fd-sec'

function New-Scenes {
    New-FileDoDirectory -Path $scenesDir | Out-Null

    # The cover: unmistakable on purpose, so a leaked art.jpg is recognisable as THIS run's.
    $bmp = New-Object System.Drawing.Bitmap 480, 480
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.Clear([System.Drawing.Color]::FromArgb(126, 24, 96))
    $g.FillEllipse([System.Drawing.Brushes]::Gold, 90, 90, 300, 300)
    $g.TextRenderingHint = [System.Drawing.Text.TextRenderingHint]::AntiAliasGridFit
    $font = New-Object System.Drawing.Font 'Arial', 40, ([System.Drawing.FontStyle]::Bold)
    $g.DrawString('092', $font, [System.Drawing.Brushes]::Black, 170, 200)
    $g.Dispose(); $font.Dispose()
    $bmp.Save($coverJpg, [System.Drawing.Imaging.ImageFormat]::Jpeg)
    $bmp.Dispose()

    # A minute of picture, so nothing "ends" while the harness is still driving. The
    # artist and album are the sealed names LibVLC would turn into directory names.
    & $ffmpeg -y -hide_banner -loglevel error `
        -f lavfi -i 'testsrc2=duration=60:size=320x240:rate=8' `
        -c:v libx264 -preset ultrafast -crf 34 -pix_fmt yuv420p `
        -metadata "artist=$artist" -metadata "album=$album" `
        $plainMp4
    if ($LASTEXITCODE -ne 0) {
        # no libx264 in this ffmpeg - the built-in mpeg4 encoder plays just as well here
        & $ffmpeg -y -hide_banner -loglevel error `
            -f lavfi -i 'testsrc2=duration=60:size=320x240:rate=8' `
            -c:v mpeg4 -q:v 6 `
            -metadata "artist=$artist" -metadata "album=$album" `
            $plainMp4
        if ($LASTEXITCODE -ne 0) { throw "ffmpeg failed building the video (exit $LASTEXITCODE)" }
    }

    & $ffmpeg -y -hide_banner -loglevel error `
        -i $plainMp4 -i $coverJpg `
        -map 0:v -map 1:v -c copy -c:v:1 mjpeg -disposition:v:1 attached_pic `
        -metadata "artist=$artist" -metadata "album=$album" `
        $plainMp4.Replace('.mp4', '.cover.mp4')
    if ($LASTEXITCODE -ne 0) { throw "ffmpeg failed attaching the cover (exit $LASTEXITCODE)" }
    Move-FileDoItem -Source ($plainMp4.Replace('.mp4', '.cover.mp4')) -Destination $plainMp4 -Replace -Permanent
}

# --- the seal tool -------------------------------------------------------------

$sealToolDir = Join-Path $WorkDir 'seal-tool'

function New-SealTool {
    New-FileDoDirectory -Path $sealToolDir | Out-Null
    Copy-FileDoItem -Source (Join-Path $repoRoot 'tests\Lite.Tests\FdSecTestContainer.vb') -Destination $sealToolDir -Replace -Permanent

    # The same sources Lite.Tests links for src/Secure, by absolute path: the tool is
    # written into the work directory and compiles the repo's own bytes.
    $secure = Join-Path $repoRoot 'src\Secure'
    $compile = (@('FdSecOutcome.vb', 'FdSecPrimitives.vb', 'FdSecKdf.vb', 'FdSecHead.vb') |
        ForEach-Object { "    <Compile Include=""$(Join-Path $secure $_)"" />" }) -join "`r`n"

    @"
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net10.0-windows</TargetFramework>
    <EnableDefaultCompileItems>false</EnableDefaultCompileItems>
    <RootNamespace>fmsl</RootNamespace>
    <OptionExplicit>On</OptionExplicit>
    <OptionStrict>On</OptionStrict>
    <OptionInfer>On</OptionInfer>
    <OptionCompare>Binary</OptionCompare>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="BouncyCastle.Cryptography" Version="2.6.2" />
$compile
    <Compile Include="FdSecTestContainer.vb" />
    <Compile Include="Program.vb" />
  </ItemGroup>
</Project>
"@ | ForEach-Object { [void](Write-FileDoText -Path (Join-Path $sealToolDir 'SealTool.vbproj') -Text $_ -Replace) }

    @"
Option Strict On

Module Program
    ' args: <content> <sealed name> <credential> <output>
    Sub Main(args As String())
        Dim content = IO.File.ReadAllBytes(args(0))
        ' The SHIPPED V1 profile, not the suite's fast one: the viewer opens with
        ' OrV1(Nothing) - always V1, the format records no profile - so the credential
        ' wrap only opens over a V1 seal. It costs one 64 MiB Argon2id here and one in
        ' the viewer; the session key cache absorbs every later open.
        Dim packed = FdSecTestContainer.Pack(content, args(1), args(2), FdSecProfile.V1)
        IO.File.WriteAllBytes(args(3), packed)
    End Sub
End Module
"@ | ForEach-Object { [void](Write-FileDoText -Path (Join-Path $sealToolDir 'Program.vb') -Text $_ -Replace) }
}

function Invoke-Seal {
    New-FileDoDirectory -Path $sealedDir | Out-Null
    if ($SealToolExe) {
        & $SealToolExe $plainMp4 'cover-video.mp4' $credential $sealedFd
    } else {
        $env:DOTNET_ROOT = Split-Path -Parent $dotnet
        & $dotnet run --project $sealToolDir -c Release -- $plainMp4 'cover-video.mp4' $credential $sealedFd
    }
    if ($LASTEXITCODE -ne 0) { throw "the seal tool failed (exit $LASTEXITCODE)" }
    if (-not (Test-FileDoPath -Path $sealedFd) -or (Get-FileDoInfo -Path $sealedFd).sizeBytes -lt 1KB) {
        throw 'the sealed container came out empty'
    }
}

# --- driving the viewer --------------------------------------------------------

function Wait-True([int]$Seconds, [scriptblock]$Condition) {
    $deadline = (Get-Date).AddSeconds($Seconds)
    while ((Get-Date) -lt $deadline) {
        if (& $Condition) { return $true }
        Start-Sleep -Milliseconds 250 # Native: sub-second UI settle / playback loop
    }
    return $false
}

function Get-PidWindows([int]$ProcId) {
    $pids = @($ProcId)
    $procs = @(@(Get-FileDoProcesses -Name 'FastMediaSorter_LITE') + @(Get-FileDoProcesses -Name 'FastMediaSorter_x86'))
    if ($procs.Count -gt 0) { $pids += ($procs | ForEach-Object { [int]$_.pid }) }
    $pids = $pids | Select-Object -Unique

    $allWins = @([System.Windows.Automation.AutomationElement]::RootElement.FindAll(
        [System.Windows.Automation.TreeScope]::Children,
        (New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::Window))) | ForEach-Object { $_ })
    return @($allWins | Where-Object { $pids -contains $_.Current.ProcessId })
}

function Get-MainWindow([int]$ProcId) {
    $cond = New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::AutomationIdProperty, 'Main_Form')
    $main = [System.Windows.Automation.AutomationElement]::RootElement.FindFirst(
        [System.Windows.Automation.TreeScope]::Children, $cond)
    if ($main) { return $main }

    $wins = @(Get-PidWindows $ProcId)
    $main = $wins | Where-Object { $_.Current.AutomationId -eq 'Main_Form' -or $_.Current.Name -match 'Fast Media Sorter' } | Select-Object -First 1
    if ($main) { return $main }
    return ($wins | Where-Object { $_.Current.BoundingRectangle.Width -gt 200 -and $_.Current.BoundingRectangle.Height -gt 200 } |
        Sort-Object { $_.Current.BoundingRectangle.Width * $_.Current.BoundingRectangle.Height } -Descending |
        Select-Object -First 1)
}

function Find-PasswordField([int]$ProcId) {
    foreach ($w in (Get-PidWindows $ProcId)) {
        $cond = New-Object System.Windows.Automation.AndCondition(
            (New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::AutomationIdProperty, 'secure_Password')),
            (New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::Edit)))
        $field = $w.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $cond)
        if ($field) { return @{ Window = $w; Field = $field } }
    }
    return $null
}

function Find-VlcSupportPrompt([int]$ProcId) {
    # "Поддержка VLC ещё не установлена..." - the runtime-offer dialog. Its presence means
    # the playback this scene is about could never have started; say so instead of
    # driving a dead UI.
    $cond = New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::NameProperty,
        'Поддержка VLC ещё не установлена. Скачать и установить её сейчас?')
    foreach ($w in (Get-PidWindows $ProcId)) {
        $hit = $w.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $cond)
        if ($hit) { return $true }
    }
    return $false
}

# --- never type or click into somebody else's window ---------------------------------
# The harness shares the desktop with whoever is working on it. Input that goes "to
# whatever has the focus" or "to the point under the cursor" can land in an editor or a
# terminal that is not the viewer, so every such step first proves the viewer owns the
# target and refuses (COULD NOT VERIFY) when it does not.

function Get-ViewerPidSet {
    @((@(Get-FileDoProcesses -Name 'FastMediaSorter_LITE') + @(Get-FileDoProcesses -Name 'FastMediaSorter_x86')) | ForEach-Object { [int]$_.pid })
}

function Test-ViewerOwnsPoint([int]$X, [int]$Y) {
    try {
        $element = [System.Windows.Automation.AutomationElement]::FromPoint((New-Object System.Windows.Point($X, $Y)))
        return ((Get-ViewerPidSet) -contains $element.Current.ProcessId)
    } catch {
        return $false
    }
}

function Test-ViewerForeground {
    $hwnd = [FmsHarness.Native]::GetForegroundWindow()
    $owner = [uint32]0
    [FmsHarness.Native]::GetWindowThreadProcessId($hwnd, [ref]$owner) | Out-Null
    return ((Get-ViewerPidSet) -contains [int]$owner)
}

function Submit-Password($Dialog, [string]$Credential) {
    # The dialog does not necessarily hold the desktop foreground when it opens (the
    # foreground lock lets a background process show a modal that never activates), so
    # SendKeys alone can type into whoever IS foreground. ValuePattern needs no keyboard
    # and no focus; the OK button is invoked by id the same way.
    [FmsHarness.Native]::SetForegroundWindow($Dialog.Window.Current.NativeWindowHandle) | Out-Null
    Start-Sleep -Milliseconds 250 # Native: sub-second UI settle / playback loop
    $pattern = $null
    if ($Dialog.Field.TryGetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern, [ref]$pattern)) {
        $pattern.SetValue($Credential)
    } else {
        if (-not (Test-ViewerForeground)) { throw 'the password field has no ValuePattern and the viewer does not hold the foreground - refusing to type the credential into another window' }
        $Dialog.Field.SetFocus()
        Start-Sleep -Milliseconds 200 # Native: sub-second UI settle / playback loop
        [System.Windows.Forms.SendKeys]::SendWait($Credential)
    }
    Start-Sleep -Milliseconds 250 # Native: sub-second UI settle / playback loop
    try {
        $held = $Dialog.Field.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value
        if ($held -ne $Credential) { Write-Host "  note: the field reads back $($held.Length) chars" }
    } catch {
        Write-Host '  note: the field value is not readable back (masked)'
    }
    $btnCond = New-Object System.Windows.Automation.AndCondition(
        (New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::AutomationIdProperty, 'secure_Ok')),
        (New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::Button)))
    $btn = $Dialog.Window.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $btnCond)
    $invoke = $null
    if ($btn -and $btn.TryGetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern, [ref]$invoke)) {
        $invoke.Invoke()
    } else {
        if (-not (Test-ViewerForeground)) { throw 'the OK button cannot be invoked and the viewer does not hold the foreground - refusing to press Enter into another window' }
        [System.Windows.Forms.SendKeys]::SendWait('{ENTER}')
    }
}

function Get-DialogWarning($Dialog) {
    try {
        $cond = New-Object System.Windows.Automation.PropertyCondition(
            [System.Windows.Automation.AutomationElement]::AutomationIdProperty, 'secure_Warning')
        $label = $Dialog.Window.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $cond)
        if ($label) { return $label.Current.Name }
    } catch { }
    return ''
}

function Show-ViewerLogTail {
    $log = Resolve-ViewerLogPath -Directory $exeDir
    if (Test-FileDoPath -Path $log) {
        Write-Host '  viewer log tail:'
        Read-FileDoLines -Path $log -Tail 6 | ForEach-Object { Write-Host "    $_" }
    }
}

function Save-Screenshot([System.Windows.Automation.AutomationElement]$Scope, [string]$Name) {
    # eyes on the driven state: the run keeps a frame per step in the work directory
    try {
        $r = $Scope.Current.BoundingRectangle
        $bmp = New-Object System.Drawing.Bitmap ([int]$r.Width), ([int]$r.Height)
        $g = [System.Drawing.Graphics]::FromImage($bmp)
        $g.CopyFromScreen([int]$r.X, [int]$r.Y, 0, 0, $bmp.Size)
        $g.Dispose()
        $bmp.Save((Join-Path $WorkDir $Name), [System.Drawing.Imaging.ImageFormat]::Png)
        $bmp.Dispose()
        Write-Host "  frame kept: $Name"
    } catch {
        Write-Host "  screenshot failed: $($_.Exception.Message)"
    }
}

function Get-ClockText([int]$ProcId) {
    # "00:05 / 01:00" in the transport bar, when the chrome exposes it to UIA at all
    $win = Get-MainWindow $ProcId
    if (-not $win) { return '' }
    $condPane = New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
        [System.Windows.Automation.ControlType]::Pane)
    foreach ($pane in @($win.FindAll([System.Windows.Automation.TreeScope]::Descendants, $condPane) | ForEach-Object { $_ })) {
        if ($pane.Current.Name -match '^\d\d:\d\d / \d\d:\d\d$') { return $pane.Current.Name }
    }
    return ''
}

function Get-FrameSignature([System.Windows.Automation.AutomationElement]$Scope) {
    # The middle of the window as a 32x32 grey grid. The edges are left out on purpose: the
    # floating chrome fades in and out there and would look like motion.
    $r = $Scope.Current.BoundingRectangle
    $w = [int]($r.Width / 2)
    $h = [int]($r.Height / 2)
    if ($w -lt 64 -or $h -lt 64) { return $null }
    # Only what the viewer itself is showing counts: with another window on top the screen
    # changes for reasons that have nothing to do with the video.
    if (-not (Test-ViewerOwnsPoint ([int]($r.X + $r.Width / 2)) ([int]($r.Y + $r.Height / 2)))) { return $null }
    $full = New-Object System.Drawing.Bitmap $w, $h
    $g = [System.Drawing.Graphics]::FromImage($full)
    $g.CopyFromScreen([int]($r.X + $r.Width / 4), [int]($r.Y + $r.Height / 4), 0, 0, $full.Size)
    $g.Dispose()
    $small = New-Object System.Drawing.Bitmap 32, 32
    $g2 = [System.Drawing.Graphics]::FromImage($small)
    $g2.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBilinear
    $g2.DrawImage($full, 0, 0, 32, 32)
    $g2.Dispose()
    $full.Dispose()
    $grid = New-Object 'int[]' 1024
    for ($yy = 0; $yy -lt 32; $yy++) {
        for ($xx = 0; $xx -lt 32; $xx++) {
            $px = $small.GetPixel($xx, $yy)
            $grid[$yy * 32 + $xx] = [int](($px.R + $px.G + $px.B) / 3)
        }
    }
    $small.Dispose()
    return ,$grid
}

function Wait-PlaybackMoving([int]$ProcId, [int]$Seconds) {
    # A one-line proof that playback is advancing, or '' when nothing moved within the time.
    $firstClock = ''
    $firstGrid = $null
    $deadline = (Get-Date).AddSeconds($Seconds)
    while ((Get-Date) -lt $deadline) {
        $clock = Get-ClockText $ProcId
        if ($clock) {
            if (-not $firstClock) { $firstClock = $clock }
            elseif ($clock -ne $firstClock) { return "clock $firstClock -> $clock" }
        }
        $win = Get-MainWindow $ProcId
        if ($win) {
            $grid = Get-FrameSignature $win
            if ($null -ne $grid) {
                if ($null -eq $firstGrid) {
                    $firstGrid = $grid
                } else {
                    $sum = 0
                    for ($i = 0; $i -lt 1024; $i++) { $sum += [Math]::Abs($grid[$i] - $firstGrid[$i]) }
                    $mean = $sum / 1024.0
                    if ($mean -ge 1.0) { return ('picture changed (mean grey difference {0:N1} of 255)' -f $mean) }
                }
            }
        }
        Start-Sleep -Milliseconds 400 # Native: sub-second UI settle / playback loop
    }
    return ''
}

function Find-TextByName([System.Windows.Automation.AutomationElement]$Scope, [string[]]$Names) {
    foreach ($n in $Names) {
        $cond = New-Object System.Windows.Automation.PropertyCondition(
            [System.Windows.Automation.AutomationElement]::NameProperty, $n)
        $hit = $Scope.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $cond)
        if ($hit) { return $n }
    }
    return ''
}

function Start-Viewer([string]$File) {
    foreach ($n in 'FastMediaSorter_LITE', 'FastMediaSorter_x86') { Get-FileDoProcesses -Name $n | ForEach-Object { try { $null = Stop-FileDoProcess -ProcessId $_.pid -Force } catch { } } }
    Start-Sleep -Milliseconds 500 # Native: sub-second UI settle / playback loop
    $proc = Start-Process -FilePath $exe -ArgumentList "`"$File`"" -PassThru # Native: interactive GUI viewer Process handle
    $mw = $null
    if (-not (Wait-True 20 {
            $proc.Refresh()
            $mw = Get-MainWindow $proc.Id
            ($proc.HasExited -eq $false) -and ($null -ne $mw)
        })) {
        $proc.Refresh()
        if ($proc.HasExited) { throw "the viewer exited at once (code $($proc.ExitCode))" }
        throw 'the viewer never showed a window'
    }
    $proc.Refresh()
    $mw = Get-MainWindow $proc.Id
    if ($mw) {
        # Restored, shown and TOPMOST (-1): a window that merely asks for the foreground
        # loses to the foreground lock and stays under whatever the user has open, and
        # then every click and every frame sample would be of somebody else's window.
        $hwnd = [IntPtr]$mw.Current.NativeWindowHandle
        [FmsHarness.Native]::ShowWindow($hwnd, 9) | Out-Null                       # SW_RESTORE
        [FmsHarness.Native]::SetWindowPos($hwnd, [IntPtr](-1), 200, 200, 0, 0, 0x0001 -bor 0x0040) | Out-Null   # NOSIZE | SHOWWINDOW
        [FmsHarness.Native]::SetForegroundWindow($hwnd) | Out-Null
    }
    return $proc
}

function Stop-Viewer([System.Diagnostics.Process]$Proc) {
    foreach ($n in 'FastMediaSorter_LITE', 'FastMediaSorter_x86') { Get-FileDoProcesses -Name $n | ForEach-Object { try { $null = Stop-FileDoProcess -ProcessId $_.pid -Force } catch { } } }
    if ($Proc -and -not $Proc.HasExited) { try { $null = Stop-FileDoProcess -ProcessId $Proc.Id -Force } catch { } }
    Wait-True 8 { -not ((Test-FileDoProcessRunning -Name 'FastMediaSorter_LITE') -or (Test-FileDoProcessRunning -Name 'FastMediaSorter_x86')) } | Out-Null
    $null = Wait-FileDoDuration '2s'
}

function Get-ClickTarget([System.Windows.Automation.AutomationElement]$MainWindow) {
    # The video surface sits at Picture_Box_1's place inside panel_Media
    # (Main_Form.VideoPlayer.vb) - aim there when the tree exposes it, at the window
    # centre otherwise.
    foreach ($id in @('panel_Media', 'Picture_Box_1')) {
        $cond = New-Object System.Windows.Automation.PropertyCondition(
            [System.Windows.Automation.AutomationElement]::AutomationIdProperty, $id)
        $hit = $MainWindow.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $cond)
        if ($hit) { return $hit }
    }
    return $MainWindow
}

function Send-ClickAt([int]$X, [int]$Y, [bool]$Right) {
    if (-not (Test-ViewerOwnsPoint $X $Y)) {
        throw "refusing to click at ${X}x${Y}: the element there is not the viewer's (another window is on top of it)"
    }
    [System.Windows.Forms.Cursor]::Position = New-Object System.Drawing.Point($X, $Y)
    Start-Sleep -Milliseconds 150 # Native: sub-second UI settle / playback loop
    $down = 0x0002; $up = 0x0004                 # left
    if ($Right) { $down = 0x0008; $up = 0x0010 } # right
    [FmsHarness.Native]::mouse_event($down, 0, 0, 0, [System.UIntPtr]::Zero)
    Start-Sleep -Milliseconds 60 # Native: sub-second UI settle / playback loop
    [FmsHarness.Native]::mouse_event($up, 0, 0, 0, [System.UIntPtr]::Zero)
}

function Send-Click([System.Windows.Automation.AutomationElement]$Target, [bool]$Right) {
    $r = $Target.Current.BoundingRectangle
    $x = [int]($r.X + $r.Width / 2)
    $y = [int]($r.Y + $r.Height / 2)
    try {
        $under = [System.Windows.Automation.AutomationElement]::FromPoint(
            (New-Object System.Windows.Point($x, $y)))
        Write-Host ("  click at {0}x{1} lands on: {2} / {3}" -f $x, $y, $under.Current.ControlType.ProgrammaticName, $under.Current.Name)
    } catch {
        Write-Host "  click at ${x}x${y} (nothing readable under the cursor)"
    }
    Send-ClickAt $x $y $Right
}

function Show-PidWindows([int]$ProcId) {
    $lines = Get-PidWindows $ProcId | ForEach-Object {
        '{0} | {1} | {2}x{3}' -f $_.Current.Name, $_.Current.ClassName, $_.Current.BoundingRectangle.Width, $_.Current.BoundingRectangle.Height
    }
    Write-Host ("  windows of the viewer: " + ($lines -join ' ;; '))
}

function Invoke-VideoMenuItem([int]$ProcId, [string[]]$Names) {
    # The open strip is a window of the same process and its items are readable, so the
    # item is reached by rect with the mouse, then by InvokePattern - each
    # step checked against the menu actually closing, because a click beside an open
    # strip only dismisses it. Returns when the strip is gone.
    $deliver = {
        param([System.Windows.Automation.AutomationElement[]]$Items, [string[]]$Labels, [int]$Mode)
        # 0 = mouse at the item rectangle, 1 = InvokePattern (no keyboard fallback: keys go
        # to whoever holds the focus, which on a shared desktop need not be the viewer)
        for ($i = 0; $i -lt $Items.Count; $i++) {
            if (-not $Labels[$i] -or ($Names -notcontains $Labels[$i])) { continue }
            if ($Mode -eq 0) {
                $r = $Items[$i].Current.BoundingRectangle
                $x = [int]($r.X + $r.Width / 2)
                $y = [int]($r.Y + $r.Height / 2)
                Write-Host "  clicking item '$($Labels[$i])' at ${x}x${y}"
                Send-ClickAt $x $y $false
            } elseif ($Mode -eq 1) {
                $invoke = $null
                if ($Items[$i].TryGetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern, [ref]$invoke)) {
                    Write-Host "  invoking item '$($Labels[$i])' through UIA"
                    $invoke.Invoke()
                } else {
                    return $false
                }
            }
            return $true
        }
        return $false
    }

    for ($mode = 0; $mode -le 1; $mode++) {
        foreach ($w in (Get-PidWindows $ProcId)) {
            $menuCond = New-Object System.Windows.Automation.PropertyCondition(
                [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
                [System.Windows.Automation.ControlType]::Menu)
            $menus = @($w.FindAll([System.Windows.Automation.TreeScope]::Descendants, $menuCond) | ForEach-Object { $_ })
            foreach ($menu in $menus) {
                $items = @($menu.FindAll([System.Windows.Automation.TreeScope]::Children,
                    [System.Windows.Automation.Condition]::TrueCondition) | ForEach-Object { $_ })
                $labels = @($items | ForEach-Object { $_.Current.Name })
                Write-Host ("  menu: " + ($labels -join ' | '))
                if (& $deliver $items $labels $mode) {
                    Start-Sleep -Milliseconds 500 # Native: sub-second UI settle / playback loop
                    # delivered: the strip must be gone - a click that missed only dismissed it
                    $still = $false
                    foreach ($w2 in (Get-PidWindows $ProcId)) {
                        $hit = $w2.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $menuCond)
                        if ($hit) { $still = $true; break }
                    }
                    if (-not $still) { return $true }
                    Write-Host '  the strip is still up - the delivery did not land'
                }
            }
        }
    }
    return $false
}

# --- registry snapshot ---------------------------------------------------------

$regExisted = Test-Path $regPath # Native: registry provider (HKCU:)
$regSnapshot = @()
if ($regExisted) {
    $p = Get-ItemProperty -Path $regPath
    $regSnapshot = @($p.PSObject.Properties | Where-Object { $_.Name -notmatch '^PS' } |
        ForEach-Object { @{ Name = $_.Name; Value = $_.Value } })
}

function Restore-Registry {
    if (-not $regExisted) {
        if (Test-Path $regPath) { Remove-Item -Path $regPath -Recurse -Force } # Native: registry provider (HKCU:)
        return
    }
    $now = Get-ItemProperty -Path $regPath -ErrorAction SilentlyContinue
    if ($now) {
        $currentNames = @($now.PSObject.Properties | Where-Object { $_.Name -notmatch '^PS' } | ForEach-Object { $_.Name })
        foreach ($n in $currentNames) {
            if (-not ($regSnapshot | Where-Object { $_.Name -eq $n })) {
                Remove-ItemProperty -Path $regPath -Name $n -ErrorAction SilentlyContinue # Native: registry provider (HKCU:)
            }
        }
    }
    foreach ($entry in $regSnapshot) {
        Set-ItemProperty -Path $regPath -Name $entry.Name -Value $entry.Value
    }
}

# --- run -----------------------------------------------------------------------

New-FileDoDirectory -Path $WorkDir | Out-Null
if ($PrepareOnly) {
    if (-not (Test-FileDoPath -Path $plainMp4) -or -not (Test-FileDoPath -Path $coverJpg)) { New-Scenes }
    if (-not $SealToolExe) { New-SealTool }
    Invoke-Seal
    Exit-NotApplicable 'SecureRepeatArtScenes' "prepared scenes in $WorkDir ($plainMp4, $sealedFd)"
}

if ($UsePreparedScenes) {
    if (-not (Test-FileDoPath -Path $plainMp4) -or -not (Test-FileDoPath -Path $sealedFd)) {
        Exit-Verdict 'SecureRepeatArtScenes' 2 "prepared scenes missing in $WorkDir - run with -PrepareOnly first"
    }
} else {
    if (-not (Test-FileDoPath -Path $plainMp4) -or -not (Test-FileDoPath -Path $coverJpg)) { New-Scenes }
    if (-not $SealToolExe) { New-SealTool }
    Invoke-Seal
}

$appdataBefore = Get-TreeListing $appdataVlc
$portableExistedBefore = Test-FileDoPath -Path $portableDir
New-FileDoDirectory -Path $portableDir | Out-Null

# The ticket's scene is "the video was started with Repeat on, the toggle turns it off":
# only that direction reopens the media (":input-repeat" is baked in at Play and cannot be
# lifted from a running media), and the reopen is the call site the ticket fixed. The run
# therefore starts from ON whatever the user's own setting is; the registry snapshot
# puts the user's value back in finally (and removes the hive when it did not exist).
if (-not (Test-Path $regPath)) { New-Item -Path $regPath -Force | Out-Null } # Native: registry provider (HKCU:)
Set-ItemProperty -Path $regPath -Name 'IsVideoLoop' -Value '1'

$logSnap = Get-ViewerLogSnapshot -Directory $exeDir

$viewer = $null
$code = 2
$detail = ''
try {
    # ---- scene A: the unsealed cover-carrying video must produce art --------------
    Write-Host 'Scene A: plain cover-carrying video - extraction must be observed.'
    $viewer = Start-Viewer $plainMp4
    $null = Wait-FileDoDuration '8s'
    $plainArt = @(Get-TreeListing (Join-Path $portableDir 'art'))
    if ($plainArt.Count -eq 0) {
        $plainArt = @(Get-TreeListing (Join-Path $appdataVlc 'art'))
    }
    Stop-Viewer $viewer
    $viewer = $null
    if ($plainArt.Count -eq 0) {
        Exit-Verdict 'SecureRepeatArtScenes' 2 'the plain video produced no art: extraction was not observed, so the sealed scene could not mean anything'
    }
    Write-Host ("  extraction observed: " + ($plainArt -join '; '))

    # back to a clean slate for the sealed scene
    if (Test-FileDoPath -Path (Join-Path $portableDir 'art')) {
        Remove-FileDoItem -Path (Join-Path $portableDir 'art') -Permanent
    }
    $diffA = @(Compare-Object $appdataBefore (Get-TreeListing $appdataVlc))
    if ($diffA.Count -gt 0) {
        $code = 1
        $detail = 'the plain scene wrote outside the portable tree: ' + (($diffA | ForEach-Object { $_.InputObject }) -join '; ')
        throw $detail
    }

    # ---- scene B: the sealed video, Repeat toggled, art must stay away ------------
    # A concurrent build wipes bin\ModernPublish before republishing (build.ps1); a run
    # that starts inside that window finds no libvlc and the viewer offers to install
    # support instead of playing. Detect the missing tree rather than drive a dead UI.
    if (-not (Test-FileDoPath -Path (Join-Path $exeDir 'libvlc\win-x64\libvlc.dll'))) {
        Exit-Verdict 'SecureRepeatArtScenes' 2 "libvlc is missing from $exeDir - a build is rewriting the tree underneath this run; retry when it settles"
    }
    Write-Host 'Scene B: sealed video - password, playback, "Повторять", art must stay empty.'
    $viewer = Start-Viewer $sealedFd

    if (-not (Wait-True 8 { $null -ne (Find-PasswordField $viewer.Id) })) {
        # the auto-prompt only fires on a settled, active window - the placeholder's own
        # click gesture always asks (SecureUnlockCurrent)
        $mw = Get-MainWindow $viewer.Id
        if ($mw) { Send-Click $mw $false }
        if (-not (Wait-True 12 { $null -ne (Find-PasswordField $viewer.Id) })) {
            throw 'the password dialog never appeared'
        }
    }
    $dialog = Find-PasswordField $viewer.Id
    Submit-Password $dialog $credential

    # V1 KDF (64 MiB Argon2id, three passes) then the open - the dialog must go away.
    if (-not (Wait-True 15 { $null -eq (Find-PasswordField $viewer.Id) })) {
        $warning = Get-DialogWarning (Find-PasswordField $viewer.Id)
        Show-ViewerLogTail
        throw "the password dialog stayed up after submit$(if ($warning) { ': ' + $warning })"
    }

    if (-not (Wait-True 8 { $null -ne (Get-MainWindow $viewer.Id) })) {
        throw 'the viewer window is gone after the unlock'
    }
    $mainWindow = Get-MainWindow $viewer.Id
    Save-Screenshot $mainWindow 'b0-after-unlock.png'

    # Playback must be moving: a covered or dead video surface would make every later step
    # theatre. The proof is the transport clock when UIA exposes it, otherwise the picture
    # itself changing (the test video is full motion).
    $moving = Wait-PlaybackMoving $viewer.Id 12
    if (-not $moving) {
        Save-Screenshot $mainWindow 'b0-not-moving.png'
        throw 'playback is not running (neither the clock nor the picture moved) - is something covering or stopping the video?'
    }
    Write-Host "  playback confirmed: $moving"

    $null = Wait-FileDoDuration '3s'   # open, first play, first scrub
    if ($null -ne (Find-PasswordField $viewer.Id)) {
        throw 'the password dialog is back - the credential did not open the container'
    }
    if (Find-VlcSupportPrompt $viewer.Id) {
        throw 'the viewer is offering to install VLC support - the runtime probe failed this session, playback never started'
    }

    $preToggle = @(Get-TreeListing (Join-Path $portableDir 'art'))
    if ($preToggle.Count -ne 0) {
        $code = 1
        $detail = 'art present BEFORE the repeat toggle (the first play path, not the ticket''s): ' + ($preToggle -join '; ')
        throw $detail
    }

    # open the menu, deliver the item, confirm through the status line - the whole cycle
    # up to three times, because a menu click shares the desktop with whatever else is
    # going on and one delivery in three can miss
    $off = ''
    for ($attempt = 1; $attempt -le 3 -and -not $off; $attempt++) {
        [FmsHarness.Native]::SetForegroundWindow($mainWindow.Current.NativeWindowHandle) | Out-Null
        Start-Sleep -Milliseconds 300 # Native: sub-second UI settle / playback loop
        if (Find-VlcSupportPrompt $viewer.Id) {
            throw 'the VLC support offer appeared after playback started - it owns the UI thread, the menu cannot open'
        }
        if ($attempt -gt 1) { Write-Host "  toggle attempt $attempt" }
        Save-Screenshot $mainWindow 'b1-playback.png'
        Send-Click (Get-ClickTarget $mainWindow) $true
        Start-Sleep -Milliseconds 900 # Native: sub-second UI settle / playback loop
        Show-PidWindows $viewer.Id
        Save-Screenshot $mainWindow 'b2-menu.png'

        Invoke-VideoMenuItem $viewer.Id $repeatItemNames | Out-Null

        # the status line may lag the menu closing by a frame - poll rather than snapshot
        for ($i = 0; $i -lt 12 -and -not $off; $i++) {
            Start-Sleep -Milliseconds 250 # Native: sub-second UI settle / playback loop
            $off = Find-TextByName $mainWindow $repeatOffNames
        }
    }
    Save-Screenshot $mainWindow 'b3-after-item-click.png'
    if (-not $off) {
        # what IS on screen, for the run record - the status line may expose under a
        # name this probe does not guess
        $named = @($mainWindow.FindAll([System.Windows.Automation.TreeScope]::Descendants,
            [System.Windows.Automation.Condition]::TrueCondition) | ForEach-Object { $_ } |
            Where-Object { $_.Current.Name } | Select-Object -First 40 |
            ForEach-Object { '{0}:{1}' -f $_.Current.ControlType.ProgrammaticName, $_.Current.Name })
        Write-Host ("  named elements: " + ($named -join ' | '))
        Show-ViewerLogTail
        throw 'could not confirm the repeat toggle ran (no "repeat off" status text) - an empty result would not mean anything'
    }
    Write-Host "  repeat confirmed off: $off (the media was started with Repeat on, so this toggle reopens it)"

    # the reopen the toggle ordered must not have failed: that failure is logged and
    # nothing else (AppFileLogger, Main_Form.VideoMenu.vb)
    $reopenFailure = @(((Read-ViewerLogNewText -Snapshot $logSnap) -split "`r?`n") |
        Where-Object { $_ -match 'reopening the video to apply Repeat failed' })
    if ($reopenFailure.Count -gt 0) {
        $code = 1
        $detail = 'the reopen behind the repeat toggle failed: ' + ($reopenFailure -join '; ')
        throw $detail
    }

    # The reopened media must be playing: a reopen that silently died would leave an empty
    # art cache for the wrong reason. It has to move again.
    $reMoving = Wait-PlaybackMoving $viewer.Id 12
    if (-not $reMoving) {
        Save-Screenshot $mainWindow 'b4-not-moving-after-reopen.png'
        throw 'playback did not resume after the reopen (neither the clock nor the picture moved)'
    }
    Write-Host "  playback resumed after the reopen: $reMoving"

    $null = Wait-FileDoDuration '2s'
    $afterToggle = @(Get-TreeListing (Join-Path $portableDir 'art'))
    if ($afterToggle.Count -ne 0) {
        $code = 1
        $detail = 'the reopened media re-extracted the cover - the leak ticket 092 closes: ' + ($afterToggle -join '; ')
        throw $detail
    }

    # navigate away (wraps to the same file; the credential is remembered for the session).
    # Posted to the viewer's own window, never SendKeys: that would type into whichever
    # program holds the focus.
    $navHwnd = [IntPtr](Get-MainWindow $viewer.Id).Current.NativeWindowHandle
    [FmsHarness.Native]::PostMessage($navHwnd, 0x0100, [IntPtr]0x20, [IntPtr]0x00390001) | Out-Null   # WM_KEYDOWN, VK_SPACE
    [FmsHarness.Native]::PostMessage($navHwnd, 0x0101, [IntPtr]0x20, [IntPtr]0xC0390001) | Out-Null   # WM_KEYUP
    $null = Wait-FileDoDuration '3s'
    if ($null -ne (Find-PasswordField $viewer.Id)) {
        throw 'the password dialog came back on navigation'
    }
    $afterNavigation = @(Get-TreeListing (Join-Path $portableDir 'art'))
    if ($afterNavigation.Count -ne 0) {
        $code = 1
        $detail = 'art appeared after navigating away: ' + ($afterNavigation -join '; ')
        throw $detail
    }

    $diffB = @(Compare-Object $appdataBefore (Get-TreeListing $appdataVlc))
    if ($diffB.Count -gt 0) {
        $code = 1
        $detail = 'the sealed scene wrote outside the portable tree: ' + (($diffB | ForEach-Object { $_.InputObject }) -join '; ')
        throw $detail
    }

    $code = 0
    $detail = 'cover-carrying sealed video: playback, repeat toggle and navigation left the art cache empty (scene A proved extraction works)'
} catch {
    if ($code -ne 1) { $detail = $_.Exception.Message }
    Write-Host "  scene step failed: $detail"
    Write-Host ($_.InvocationInfo.PositionMessage)
    Write-Host ($_.ScriptStackTrace)
    Show-ViewerLogTail
} finally {
    Stop-Viewer $viewer
    Restore-Registry
    if (-not $portableExistedBefore -and (Test-FileDoPath -Path $portableDir)) {
        Remove-FileDoItem -Path $portableDir -Permanent
    }
}

Exit-Verdict 'SecureRepeatArtScenes' $code $detail
