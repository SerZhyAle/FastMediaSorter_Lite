Option Strict On

Imports System.Drawing
Imports System.IO
Imports System.Runtime.InteropServices
Imports System.Windows.Forms
Imports Fms.UiKit.Host
Imports Fms.UiKit.Model

Friend NotInheritable Class KitHostProgram

    Private Sub New()
    End Sub

    Friend Shared Function CreateHost() As KitHost
        Return New ManagerKitHost()
    End Function

    Friend Shared Function CreateCatalog(host As KitHost) As KitCatalog
        Return ManagerUiCatalog.Catalog(ManagerPageContext.Current)
    End Function

End Class

Friend NotInheritable Class ManagerKitHost
    Inherits KitHost

    Private ReadOnly _fallbackParts As IInstalledParts = New FallbackInstalledParts()

    Public Overrides ReadOnly Property Profile As KitProfile
        Get
            Return KitProfile.Compact
        End Get
    End Property

    Public Overrides ReadOnly Property Parts As IInstalledParts
        Get
            Dim live As IInstalledParts = ManagerPageContext.Current.Parts
            If live IsNot Nothing Then Return live
            Return _fallbackParts
        End Get
    End Property

    Public Overrides Function OpenAsset(logicalName As String) As Stream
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

    Private NotInheritable Class FallbackInstalledParts
        Implements IInstalledParts

        Public ReadOnly Property SetId As String Implements IInstalledParts.SetId
            Get
                Return "live"
            End Get
        End Property

        Public Function Has(partId As String) As Boolean Implements IInstalledParts.Has
            Select Case If(partId, "")
                Case "sharing" : Return InstallComponentSelection.Current.Sharing AndAlso WorkerProcess.IsAvailable()
                Case "scheduling" : Return InstallComponentSelection.Current.Scheduling
                Case "exchange-server" : Return InstallComponentSelection.Current.ExchangeServer AndAlso ExchangeProcess.IsAvailable()
                Case "remote-admin" : Return ExchangeRemoteAdminFeatures.IsEnabled()
                Case Else : Return False
            End Select
        End Function
    End Class

End Class
