Option Strict On

Imports System.Drawing
Imports System.IO
Imports System.Windows.Forms
Imports Microsoft.Win32

''' <summary>
''' The Share Manager's window icon and notification-area ink variants (PRODUCT-IDENTITY rules 23 and 25).
''' </summary>
Public Module ShareIcons

    ''' <summary>The manifest resource name of the product ICO in this assembly (FastMediaSorterCompanion.vbproj).</summary>
    Friend Const ProductIconResource As String = "product-icon.ico"

    ''' <summary>A fresh product Icon for a window; Form.Icon takes its small icon from the same file. The Icon owns
    ''' its handle, so <paramref name="hIcon"/> is always Zero; pair the call with <see cref="FreeIcon"/>.</summary>
    Public Function CreateIcon(ByRef hIcon As IntPtr) As Icon
        hIcon = IntPtr.Zero
        Return LoadIcon(ProductIconResource, SystemInformation.IconSize)
    End Function

    ''' <summary>Resource name for one taskbar ink and tray state (structure/sm-shell.md 7.3, spec 10-F).</summary>
    Friend Function TrayIconResource(lightTaskbar As Boolean, state As TrayState) As String
        Dim ink As String = If(lightTaskbar, "dark", "light")
        Select Case state
            Case TrayState.Sharing
                Return "share-tray-sharing-" & ink & ".ico"
            Case TrayState.OnAir
                Return "share-tray-onair-" & ink & ".ico"
            Case Else
                Return "share-tray-" & ink & ".ico"
        End Select
    End Function

    ''' <summary>The product Icon at the notification area's size. NotifyIcon hands the icon's handle to the shell as
    ''' it is, so the file's small frame is chosen here rather than a large one the shell would shrink.</summary>
    Friend Function CreateTrayIcon(lightTaskbar As Boolean) As Icon
        Return CreateTrayIcon(lightTaskbar, TrayState.Idle)
    End Function

    ''' <summary>State-aware tray icon; falls back to the idle icon of the same ink when the state file is not embedded.</summary>
    Friend Function CreateTrayIcon(lightTaskbar As Boolean, state As TrayState) As Icon
        Dim primary As String = TrayIconResource(lightTaskbar, state)
        Using stream As Stream = CompanionAssets.OpenBundledAsset(primary)
            If stream IsNot Nothing Then Return New Icon(stream, SystemInformation.SmallIconSize)
        End Using
        Dim fallback As String = TrayIconResource(lightTaskbar, TrayState.Idle)
        Return LoadIcon(fallback, SystemInformation.SmallIconSize)
    End Function

    Friend Function IsLightTaskbar() As Boolean
        If SystemInformation.HighContrast Then Return SystemColors.Window.GetBrightness() >= 0.5F
        Try
            Using key As RegistryKey = Registry.CurrentUser.OpenSubKey("Software\Microsoft\Windows\CurrentVersion\Themes\Personalize")
                Dim value As Object = If(key Is Nothing, Nothing, key.GetValue("SystemUsesLightTheme"))
                Return TypeOf value Is Integer AndAlso DirectCast(value, Integer) = 1
            End Using
        Catch ex As Exception When TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is IOException OrElse
                                   TypeOf ex Is System.Security.SecurityException
            AppFileLogger.LogException("Share Manager taskbar theme", ex)
            Return False
        End Try
    End Function

    Private Function LoadIcon(resource As String, size As Size) As Icon
        Using stream As Stream = CompanionAssets.OpenBundledAsset(resource)
            If stream IsNot Nothing Then Return New Icon(stream, size)
        End Using
        ' A build without the resource still shows the product picture: the exe's own icon (app.exe-ico).
        Return Icon.ExtractAssociatedIcon(Application.ExecutablePath)
    End Function

    ''' <summary>Disposes an Icon made here. <paramref name="hIcon"/> is kept for the call sites and is always Zero.</summary>
    Public Sub FreeIcon(icon As Icon, hIcon As IntPtr)
        Try
            If icon IsNot Nothing Then icon.Dispose()
        Catch
        End Try
    End Sub

End Module
