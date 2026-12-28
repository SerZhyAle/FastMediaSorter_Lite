#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System
Imports System.Diagnostics
Imports System.Threading
Imports Microsoft.Win32

''' <summary>
''' Per-user HKCU Run autostart management and named-event IPC for the live wallpaper host.
''' Every registry helper accepts an optional subkey/value name so unit tests operate on a
''' temporary HKCU key and never modify the real Run key.
''' </summary>
Friend NotInheritable Class WallpaperAutostart

    Private Sub New()
    End Sub

    Friend Const StopWaitTimeoutMs As Integer = 3000

    Friend Shared Function CurrentExePath() As String
        Dim processPath As String = Environment.ProcessPath
        If Not String.IsNullOrWhiteSpace(processPath) Then Return processPath
        Try
            Using proc As Process = Process.GetCurrentProcess()
                If proc.MainModule IsNot Nothing AndAlso Not String.IsNullOrWhiteSpace(proc.MainModule.FileName) Then
                    Return proc.MainModule.FileName
                End If
            End Using
        Catch
        End Try
        Return String.Empty
    End Function

    Friend Shared Function IsEnabled(Optional subKeyPath As String = WallpaperCli.RunRegistrySubKeyPath,
                                     Optional valueName As String = WallpaperCli.RunRegistryValueName) As Boolean
        If String.IsNullOrWhiteSpace(subKeyPath) OrElse String.IsNullOrWhiteSpace(valueName) Then Return False
        Using key As RegistryKey = Registry.CurrentUser.OpenSubKey(subKeyPath, False)
            If key Is Nothing Then Return False
            Dim raw As String = TryCast(key.GetValue(valueName), String)
            Return Not String.IsNullOrWhiteSpace(raw)
        End Using
    End Function

    Friend Shared Function Enable(exePath As String,
                                  Optional subKeyPath As String = WallpaperCli.RunRegistrySubKeyPath,
                                  Optional valueName As String = WallpaperCli.RunRegistryValueName) As String
        If String.IsNullOrWhiteSpace(subKeyPath) Then Throw New ArgumentException("Registry subkey path must not be empty.", NameOf(subKeyPath))
        If String.IsNullOrWhiteSpace(valueName) Then Throw New ArgumentException("Registry value name must not be empty.", NameOf(valueName))
        Dim command As String = WallpaperCli.BuildAutostartCommand(exePath)
        Using key As RegistryKey = Registry.CurrentUser.CreateSubKey(subKeyPath)
            If key Is Nothing Then Throw New InvalidOperationException("Unable to open or create HKCU\" & subKeyPath)
            key.SetValue(valueName, command, RegistryValueKind.String)
        End Using
        Return command
    End Function

    Friend Shared Sub Disable(Optional subKeyPath As String = WallpaperCli.RunRegistrySubKeyPath,
                              Optional valueName As String = WallpaperCli.RunRegistryValueName)
        If String.IsNullOrWhiteSpace(subKeyPath) OrElse String.IsNullOrWhiteSpace(valueName) Then Return
        Using key As RegistryKey = Registry.CurrentUser.OpenSubKey(subKeyPath, True)
            If key Is Nothing Then Return
            key.DeleteValue(valueName, False)
        End Using
    End Sub

    Friend Shared Sub SyncFromSettings(settings As WallpaperSettings,
                                       exePath As String,
                                       Optional subKeyPath As String = WallpaperCli.RunRegistrySubKeyPath,
                                       Optional valueName As String = WallpaperCli.RunRegistryValueName)
        If settings Is Nothing Then Return
        If settings.Autostart Then
            If Not String.IsNullOrWhiteSpace(exePath) Then Enable(exePath, subKeyPath, valueName)
        Else
            Disable(subKeyPath, valueName)
        End If
    End Sub

    Friend Shared Function IsHostRunning() As Boolean
        Dim existing As Mutex = Nothing
        Try
            If Mutex.TryOpenExisting(WallpaperCli.WallpaperMutexName, existing) Then
                Return True
            End If
            Return False
        Catch ex As UnauthorizedAccessException
            Return True
        Catch
            Return False
        Finally
            If existing IsNot Nothing Then existing.Dispose()
        End Try
    End Function

    ''' <summary>Returns the wallpaper CLI flag for the viewer About button:
    ''' <see cref="WallpaperCli.FlagSettings"/> when the host is active, otherwise
    ''' <see cref="WallpaperCli.FlagInstall"/>.</summary>
    Friend Shared Function AboutButtonFlag(hostRunning As Boolean) As String
        Return If(hostRunning, WallpaperCli.FlagSettings, WallpaperCli.FlagInstall)
    End Function

    ''' <summary>Starts the current executable with a known wallpaper CLI flag without blocking
    ''' the caller. Returns False for an unknown/empty flag or when the executable path cannot
    ''' be resolved.</summary>
    Friend Shared Function StartCli(flag As String) As Boolean
        If String.IsNullOrWhiteSpace(flag) Then Return False
        If WallpaperCli.ParseCommand(New String() {flag}) = WallpaperCliCommand.None Then Return False
        Dim exePath As String = CurrentExePath()
        If String.IsNullOrWhiteSpace(exePath) Then Return False
        Dim psi As New ProcessStartInfo(exePath) With {
            .UseShellExecute = False,
            .CreateNoWindow = True
        }
        psi.ArgumentList.Add(flag.Trim())
        Using proc As Process = Process.Start(psi)
            Return proc IsNot Nothing
        End Using
    End Function

    Friend Shared Sub SignalReload()
        Dim reloadEvent As EventWaitHandle = Nothing
        Try
            If EventWaitHandle.TryOpenExisting(WallpaperCli.WallpaperReloadEventName, reloadEvent) Then
                reloadEvent.Set()
            End If
        Catch
        Finally
            If reloadEvent IsNot Nothing Then reloadEvent.Dispose()
        End Try
    End Sub

    ''' <summary>Signals the running host to shut down cleanly and waits up to <paramref name="timeoutMs"/>
    ''' for its mutex to be released. Returns True when no host remains running.</summary>
    Friend Shared Function SignalStop(Optional timeoutMs As Integer = StopWaitTimeoutMs) As Boolean
        Dim stopEvent As EventWaitHandle = Nothing
        Try
            If EventWaitHandle.TryOpenExisting(WallpaperCli.WallpaperStopEventName, stopEvent) Then
                stopEvent.Set()
            End If
        Catch
        Finally
            If stopEvent IsNot Nothing Then stopEvent.Dispose()
        End Try

        Dim hostMutex As Mutex = Nothing
        Try
            If Not Mutex.TryOpenExisting(WallpaperCli.WallpaperMutexName, hostMutex) Then Return True
            Dim acquired As Boolean = False
            Try
                acquired = hostMutex.WaitOne(Math.Max(0, timeoutMs))
                Return acquired
            Catch ex As AbandonedMutexException
                acquired = True
                Return True
            Finally
                If acquired Then
                    Try
                        hostMutex.ReleaseMutex()
                    Catch
                    End Try
                End If
            End Try
        Catch ex As UnauthorizedAccessException
            Return False
        Catch
            Return False
        Finally
            If hostMutex IsNot Nothing Then hostMutex.Dispose()
        End Try
    End Function

End Class
#End If
