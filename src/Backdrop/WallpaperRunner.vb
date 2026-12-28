#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System
Imports System.Diagnostics
Imports System.Threading
Imports System.Windows.Forms

''' <summary>
''' Entry point for wallpaper CLI switches inside FastMediaSorter_LITE.exe, intercepted in
''' Application_Events.vb before FastMediaSorterSingleInstanceMutex so the viewer and wallpaper
''' host run concurrently. Mainline only.
''' </summary>
Friend NotInheritable Class WallpaperRunner

    Private Sub New()
    End Sub

    Friend Shared Function TryHandleCommandLine(args As String(), ByRef exitCode As Integer) As Boolean
        Dim cmd As WallpaperCliCommand = WallpaperCli.ParseCommand(args)
        If cmd = WallpaperCliCommand.None Then
            exitCode = 0
            Return False
        End If

        exitCode = 0
        Try
            AppFileLogger.Initialize()
            Localization.LoadFromSettings()
            ThemeService.Initialize()
            ButtonGlyphs.AssetOpener = AddressOf RuntimeBootstrap.OpenBundledAsset

            Select Case cmd
                Case WallpaperCliCommand.RunHost
                    exitCode = RunHostLoop()
                Case WallpaperCliCommand.Install
                    exitCode = RunInstall()
                Case WallpaperCliCommand.Uninstall
                    exitCode = RunUninstall()
                Case WallpaperCliCommand.StopHost
                    exitCode = RunStop()
                Case WallpaperCliCommand.Settings
                    exitCode = RunSettingsDialog()
            End Select
        Catch ex As Exception
            AppFileLogger.LogException("Wallpaper CLI failed: " & cmd.ToString(), ex)
            exitCode = 1
        End Try
        Return True
    End Function

    Private Shared Function RunHostLoop() As Integer
        Dim wallpaperMutex As Sza.ActivationKit.SingleInstanceLock = Nothing
        Try
            Dim lockResult As Sza.ActivationKit.SingleInstanceLockResult =
                Sza.ActivationKit.SingleInstanceLock.TryAcquire(WallpaperCli.WallpaperMutexName, TimeSpan.Zero, wallpaperMutex)
            If lockResult <> Sza.ActivationKit.SingleInstanceLockResult.Acquired Then
                WallpaperAutostart.SignalReload()
                Return 0
            End If
            Using host As New WallpaperHostForm()
                Application.Run(host)
            End Using
            Return 0
        Finally
            If wallpaperMutex IsNot Nothing Then
                wallpaperMutex.Dispose()
            End If
        End Try
    End Function

    Private Shared Function RunInstall() As Integer
        Dim exePath As String = WallpaperAutostart.CurrentExePath()
        Dim settings As WallpaperSettings = WallpaperSettings.Load()
        settings.Autostart = True
        settings.Save()
        If Not String.IsNullOrWhiteSpace(exePath) Then
            WallpaperAutostart.Enable(exePath)
        End If

        If WallpaperAutostart.IsHostRunning() Then
            WallpaperAutostart.SignalReload()
            Return 0
        End If

        If Not String.IsNullOrWhiteSpace(exePath) Then
            Dim psi As New ProcessStartInfo(exePath) With {
                .UseShellExecute = False,
                .CreateNoWindow = True
            }
            psi.ArgumentList.Add(WallpaperCli.FlagWallpaper)
            Using proc As Process = Process.Start(psi)
                ' Detached wallpaper host owns its own lifetime via FastMediaSorterWallpaperMutex.
            End Using
        End If
        Return 0
    End Function

    Private Shared Function RunUninstall() As Integer
        Dim settings As WallpaperSettings = WallpaperSettings.Load()
        settings.Autostart = False
        settings.Save()
        WallpaperAutostart.Disable()
        Dim stopped As Boolean = WallpaperAutostart.SignalStop()
        WallpaperDesktopHost.RefreshDesktopWallpaper()
        Return If(stopped, 0, 1)
    End Function

    Private Shared Function RunStop() As Integer
        Dim stopped As Boolean = WallpaperAutostart.SignalStop()
        WallpaperDesktopHost.RefreshDesktopWallpaper()
        Return If(stopped, 0, 1)
    End Function

    Private Shared Function RunSettingsDialog() As Integer
        Using dialog As New WallpaperSettingsForm()
            Application.Run(dialog)
        End Using
        Return 0
    End Function

End Class
#End If
