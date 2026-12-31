#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System
Imports System.Drawing
Imports Microsoft.Win32
Imports Xunit

''' <summary>
''' Unit tests for the Windows live wallpaper host pure helpers (CLI flags, autostart command
''' quoting, Win10/11 23H2 vs Win11 24H2+ WorkerW selection, theme resolution, motion-policy
''' evaluation, occlusion geometry) and HKCU autostart registry helpers using a temporary key.
''' </summary>
Public Class WallpaperHostTests

    <Theory>
    <InlineData("--wallpaper", "RunHost")>
    <InlineData("--WALLPAPER", "RunHost")>
    <InlineData("--wallpaper-install", "Install")>
    <InlineData("--wallpaper-uninstall", "Uninstall")>
    <InlineData("--wallpaper-stop", "StopHost")>
    <InlineData("--wallpaper-settings", "Settings")>
    Public Sub ParseCommand_recognizes_all_wallpaper_flags(flag As String, expectedName As String)
        Dim expected As WallpaperCliCommand = DirectCast([Enum].Parse(GetType(WallpaperCliCommand), expectedName), WallpaperCliCommand)
        Assert.Equal(expected, WallpaperCli.ParseCommand(New String() {flag}))
    End Sub

    <Fact>
    Public Sub Wallpaper_switches_bypass_vb_single_instance_interception()
        ' FMSWIN-1612: without this the running viewer swallows the About button's child process.
        Dim folder As New IO.DirectoryInfo(AppContext.BaseDirectory)
        While folder IsNot Nothing AndAlso Not IO.File.Exists(IO.Path.Combine(folder.FullName, "src", "ApplicationModel.vb"))
            folder = folder.Parent
        End While
        Assert.NotNull(folder)
        Dim model As String = IO.File.ReadAllText(IO.Path.Combine(folder.FullName, "src", "ApplicationModel.vb"))
        Assert.Contains("WallpaperCli.ParseCommand(rawCmdArgs) <> WallpaperCliCommand.None", model)
    End Sub

    <Fact>
    Public Sub ParseCommand_returns_none_for_ordinary_launches_and_other_cli_modes()
        Assert.Equal(WallpaperCliCommand.None, WallpaperCli.ParseCommand(Nothing))
        Assert.Equal(WallpaperCliCommand.None, WallpaperCli.ParseCommand(New String() {}))
        Assert.Equal(WallpaperCliCommand.None, WallpaperCli.ParseCommand(New String() {"C:\Photos\img.jpg"}))
        Assert.Equal(WallpaperCliCommand.None, WallpaperCli.ParseCommand(New String() {"commands", "--json"}))
        Assert.Equal(WallpaperCliCommand.None, WallpaperCli.ParseCommand(New String() {"--build-stream-catalog"}))
        Assert.Equal(WallpaperCliCommand.None, WallpaperCli.ParseCommand(New String() {"--wallpaper-unknown"}))
    End Sub

    <Fact>
    Public Sub ParseCommand_finds_flag_even_with_whitespace_or_preceding_arg()
        Assert.Equal(WallpaperCliCommand.StopHost, WallpaperCli.ParseCommand(New String() {"  ", " --wallpaper-stop "}))
        Assert.Equal(WallpaperCliCommand.Settings, WallpaperCli.ParseCommand(New String() {"--unused", "--wallpaper-settings"}))
    End Sub

    <Fact>
    Public Sub BuildAutostartCommand_quotes_paths_with_spaces_and_strips_existing_quotes()
        Dim cmd1 As String = WallpaperCli.BuildAutostartCommand("C:\Program Files\FastMediaSorter\FastMediaSorter_LITE.exe")
        Assert.Equal("""C:\Program Files\FastMediaSorter\FastMediaSorter_LITE.exe"" --wallpaper", cmd1)

        Dim cmd2 As String = WallpaperCli.BuildAutostartCommand(" ""C:\Apps\FastMediaSorter_LITE.exe"" ")
        Assert.Equal("""C:\Apps\FastMediaSorter_LITE.exe"" --wallpaper", cmd2)

        Assert.Throws(Of ArgumentException)(Function() WallpaperCli.BuildAutostartCommand("   "))
    End Sub

    <Fact>
    Public Sub ChooseWorkerWTarget_handles_win10_23h2_and_win11_24h2_layouts()
        Dim progman As New IntPtr(100)
        Dim defView As New IntPtr(200)
        Dim oldDefViewParent As New IntPtr(300)
        Dim siblingWorkerW As New IntPtr(400)
        Dim progmanChildWorkerW As New IntPtr(500)

        ' Windows 10 / 11 23H2: top-level WorkerW sibling behind SHELLDLL_DefView's parent WorkerW.
        Dim legacy As WorkerWPlacement = WallpaperCli.ChooseWorkerWTarget(progman, defView, oldDefViewParent, siblingWorkerW, IntPtr.Zero)
        Assert.Equal(WorkerWParentMode.ChildWorkerW, legacy.Mode)
        Assert.Equal(siblingWorkerW, legacy.ParentHwnd)
        Assert.Equal(IntPtr.Zero, legacy.InsertAfterHwnd)

        ' Windows 11 24H2+: SHELLDLL_DefView sits directly under Progman; insert behind it.
        Dim raised As WorkerWPlacement = WallpaperCli.ChooseWorkerWTarget(progman, defView, progman, IntPtr.Zero, progmanChildWorkerW)
        Assert.Equal(WorkerWParentMode.ProgmanSibling, raised.Mode)
        Assert.Equal(progman, raised.ParentHwnd)
        Assert.Equal(defView, raised.InsertAfterHwnd)

        ' Fallback when Progman exists without SHELLDLL_DefView or WorkerW.
        Dim progmanOnly As WorkerWPlacement = WallpaperCli.ChooseWorkerWTarget(progman, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero)
        Assert.Equal(WorkerWParentMode.ProgmanSibling, progmanOnly.Mode)
        Assert.Equal(progman, progmanOnly.ParentHwnd)
        Assert.Equal(New IntPtr(1), progmanOnly.InsertAfterHwnd)

        ' Fallback when desktop handles are absent.
        Dim missing As WorkerWPlacement = WallpaperCli.ChooseWorkerWTarget(IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero)
        Assert.Equal(WorkerWParentMode.DesktopBottom, missing.Mode)
        Assert.Equal(IntPtr.Zero, missing.ParentHwnd)
    End Sub

    <Fact>
    Public Sub ResolveIsLightTheme_honors_mode_and_high_contrast()
        Assert.True(WallpaperCli.ResolveIsLightTheme(WallpaperThemeMode.Light, systemUsesLightTheme:=False, highContrast:=False))
        Assert.False(WallpaperCli.ResolveIsLightTheme(WallpaperThemeMode.Dark, systemUsesLightTheme:=True, highContrast:=False))
        Assert.True(WallpaperCli.ResolveIsLightTheme(WallpaperThemeMode.Auto, systemUsesLightTheme:=True, highContrast:=False))
        Assert.False(WallpaperCli.ResolveIsLightTheme(WallpaperThemeMode.Auto, systemUsesLightTheme:=False, highContrast:=False))
        Assert.False(WallpaperCli.ResolveIsLightTheme(WallpaperThemeMode.Auto, systemUsesLightTheme:=True, highContrast:=True))
    End Sub

    <Fact>
    Public Sub EvaluateHostMotion_obeys_rules_9_10_11_and_user_pause()
        ' Rule 10 takes precedence: hidden/locked/cloaked/occluded never draw.
        Assert.Equal(WallpaperMotionAction.PauseUnseen, WallpaperCli.EvaluateHostMotion(False, True, True, False, False, False, True, 10.0R))
        Assert.Equal(WallpaperMotionAction.PauseUnseen, WallpaperCli.EvaluateHostMotion(False, False, False, False, False, False, True, 10.0R))
        Assert.Equal(WallpaperMotionAction.PauseUnseen, WallpaperCli.EvaluateHostMotion(False, False, True, True, False, False, True, 10.0R))
        Assert.Equal(WallpaperMotionAction.PauseUnseen, WallpaperCli.EvaluateHostMotion(False, False, True, False, True, False, True, 10.0R))

        ' Rule 9: system Animation effects off -> settled still frame.
        Assert.Equal(WallpaperMotionAction.ShowStillFrame, WallpaperCli.EvaluateHostMotion(False, False, True, False, False, False, False, 10.0R))

        ' Rule 11 (decorative): Energy Saver freezes (still frame before first draw, hold last after).
        Assert.Equal(WallpaperMotionAction.ShowStillFrame, WallpaperCli.EvaluateHostMotion(False, False, True, False, False, True, True, 0.0R))
        Assert.Equal(WallpaperMotionAction.HoldLastFrame, WallpaperCli.EvaluateHostMotion(False, False, True, False, False, True, True, 5.0R))

        ' User pause behaves like freeze.
        Assert.Equal(WallpaperMotionAction.ShowStillFrame, WallpaperCli.EvaluateHostMotion(True, False, True, False, False, False, True, 0.0R))
        Assert.Equal(WallpaperMotionAction.HoldLastFrame, WallpaperCli.EvaluateHostMotion(True, False, True, False, False, False, True, 5.0R))

        ' Normal active state.
        Assert.Equal(WallpaperMotionAction.Animate, WallpaperCli.EvaluateHostMotion(False, False, True, False, False, False, True, 5.0R))
    End Sub

    <Fact>
    Public Sub Occlusion_helpers_ignore_shell_classes_and_handle_border_tolerance()
        Assert.True(WallpaperCli.IsShellWindowClass("Progman"))
        Assert.True(WallpaperCli.IsShellWindowClass("WorkerW"))
        Assert.True(WallpaperCli.IsShellWindowClass("Shell_TrayWnd"))
        Assert.True(WallpaperCli.IsShellWindowClass(""))
        Assert.False(WallpaperCli.IsShellWindowClass("Chrome_WidgetWin_1"))

        Dim desktop As New Rectangle(0, 0, 1920, 1080)
        Assert.True(WallpaperCli.IsRectCoveringBounds(New Rectangle(0, 0, 1920, 1080), desktop))
        Assert.True(WallpaperCli.IsRectCoveringBounds(New Rectangle(8, 8, 1904, 1064), desktop))
        Assert.False(WallpaperCli.IsRectCoveringBounds(New Rectangle(100, 100, 1280, 720), desktop))
        Assert.False(WallpaperCli.IsRectCoveringBounds(Rectangle.Empty, desktop))
    End Sub

    <Fact>
    Public Sub Autostart_enable_disable_and_sync_round_trip_under_temp_hkcu_key()
        Dim testSubKey As String = "Software\SZA\FastMediaSorter\WallpaperAutostartTest_" & Guid.NewGuid().ToString("N")
        Dim valueName As String = "FastMediaSorterWallpaperTest"
        Try
            Assert.False(WallpaperAutostart.IsEnabled(testSubKey, valueName))

            Dim written As String = WallpaperAutostart.Enable("C:\Tools\FastMediaSorter_LITE.exe", testSubKey, valueName)
            Assert.Equal("""C:\Tools\FastMediaSorter_LITE.exe"" --wallpaper", written)
            Assert.True(WallpaperAutostart.IsEnabled(testSubKey, valueName))

            Dim settings As WallpaperSettings = WallpaperSettings.CreateDefault()
            settings.Autostart = False
            WallpaperAutostart.SyncFromSettings(settings, "C:\Tools\FastMediaSorter_LITE.exe", testSubKey, valueName)
            Assert.False(WallpaperAutostart.IsEnabled(testSubKey, valueName))

            settings.Autostart = True
            WallpaperAutostart.SyncFromSettings(settings, "C:\Other Folder\FastMediaSorter_LITE.exe", testSubKey, valueName)
            Assert.True(WallpaperAutostart.IsEnabled(testSubKey, valueName))

            Using key As RegistryKey = Registry.CurrentUser.OpenSubKey(testSubKey, False)
                Assert.NotNull(key)
                Assert.Equal("""C:\Other Folder\FastMediaSorter_LITE.exe"" --wallpaper", TryCast(key.GetValue(valueName), String))
            End Using

            WallpaperAutostart.Disable(testSubKey, valueName)
            Assert.False(WallpaperAutostart.IsEnabled(testSubKey, valueName))
            ' Calling Disable when already absent is a no-op.
            WallpaperAutostart.Disable(testSubKey, valueName)
        Finally
            Registry.CurrentUser.DeleteSubKeyTree(testSubKey, False)
        End Try
    End Sub

End Class
#End If
