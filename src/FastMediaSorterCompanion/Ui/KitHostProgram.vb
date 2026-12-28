Option Strict On

Imports System.Drawing
Imports System.IO
Imports System.Runtime.InteropServices
Imports System.Windows.Forms
Imports Sza.UiKit.Glyphs
Imports Sza.UiKit.Host
Imports Sza.UiKit.Model

Friend NotInheritable Class KitHostProgram

    Private Sub New()
    End Sub

    Friend Shared Function CreateHost() As KitHost
        Return New ManagerKitHost()
    End Function

    Friend Shared Function CreateCatalog(host As KitHost) As KitCatalog
        Return ManagerUiCatalog.Catalog(ManagerPageContext.Current)
    End Function

    Friend Shared Sub ReportDispatcherFault(ex As Exception)
        ' Share Manager keeps tray UI faults log-only, matching Program.OnThreadException.
    End Sub

End Class

Friend NotInheritable Class ManagerKitHost
    Inherits KitHost

    Public Overrides ReadOnly Property Profile As KitProfile
        Get
            Return KitProfile.Compact
        End Get
    End Property

    Public Overrides ReadOnly Property Parts As IInstalledParts
        Get
            Return ManagerPageContext.LiveParts
        End Get
    End Property

    Public Overrides Function OpenAsset(logicalName As String) As Stream
        If String.Equals(logicalName, "glyphs/exchange-mark.svg", StringComparison.Ordinal) Then
            logicalName = "exchange-mark/svg/exchange-mark-mono.svg"
        ElseIf logicalName IsNot Nothing AndAlso
               logicalName.StartsWith("glyphs/", StringComparison.Ordinal) AndAlso
               logicalName.EndsWith(".svg", StringComparison.Ordinal) Then
            Dim glyphId As String = logicalName.Substring("glyphs/".Length, logicalName.Length - "glyphs/".Length - ".svg".Length)
            If KitGlyphPack.Default.Contains(glyphId) Then
                Return Nothing
            End If
        End If
        Return CompanionAssets.OpenBundledAsset(logicalName)
    End Function

    Public Overrides Sub PrepareDialog(dialogHwnd As IntPtr, ownerHwnd As IntPtr)
        Try
            If dialogHwnd = IntPtr.Zero Then Return
            If ownerHwnd <> IntPtr.Zero AndAlso (GetWindowLongPtr(ownerHwnd, -20).ToInt64() And &H8L) <> 0L Then
                SetWindowPos(dialogHwnd, New IntPtr(-1), 0, 0, 0, 0, &H13UI)
                Return
            End If
            If ownerHwnd = IntPtr.Zero Then
                Dim area As Rectangle = Screen.FromPoint(Cursor.Position).WorkingArea
                Dim r As RECT
                If GetWindowRect(dialogHwnd, r) Then
                    Dim w As Integer = r.Right - r.Left
                    Dim h As Integer = r.Bottom - r.Top
                    SetWindowPos(dialogHwnd, New IntPtr(-1),
                                 area.Left + (area.Width - w) \ 2,
                                 area.Top + (area.Height - h) \ 2,
                                 0, 0, &H11UI)
                End If
            End If
        Catch ex As Exception
            AppFileLogger.LogException("KitHost prepare dialog", ex)
        End Try
    End Sub

    Protected Overrides Function InterfaceFactor() As Double
        Return CDbl(DpiLayout.UserScale())
    End Function

    Protected Overrides Function ReadStoredText(name As String) As String
        Dim raw As String = GetSetting(App_name, Second_App_Name, name, String.Empty)
        Return If(String.IsNullOrEmpty(raw), Nothing, raw)
    End Function

    Protected Overrides Sub WriteStoredText(name As String, value As String)
        SaveSetting(App_name, Second_App_Name, name, If(value, String.Empty))
    End Sub

    <StructLayout(LayoutKind.Sequential)>
    Private Structure RECT
        Public Left As Integer
        Public Top As Integer
        Public Right As Integer
        Public Bottom As Integer
    End Structure

    <DllImport("user32.dll", EntryPoint:="GetWindowLongPtrW", SetLastError:=True)>
    Private Shared Function GetWindowLongPtr(hWnd As IntPtr, index As Integer) As IntPtr
    End Function

    <DllImport("user32.dll", SetLastError:=True)>
    Private Shared Function GetWindowRect(hWnd As IntPtr, ByRef r As RECT) As Boolean
    End Function

    <DllImport("user32.dll", SetLastError:=True)>
    Private Shared Function SetWindowPos(hWnd As IntPtr, after As IntPtr,
                                         x As Integer, y As Integer, cx As Integer, cy As Integer,
                                         flags As UInteger) As Boolean
    End Function

End Class
