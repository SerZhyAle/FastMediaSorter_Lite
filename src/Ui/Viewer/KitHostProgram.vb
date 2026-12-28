#If Not NETFRAMEWORK Then
Option Strict On

Imports System.IO
Imports System.Windows.Forms
Imports Sza.UiKit.Glyphs
Imports Sza.UiKit.Host
Imports Sza.UiKit.Model

Friend NotInheritable Class KitHostProgram

    Private Sub New()
    End Sub

    Friend Shared Function CreateHost() As KitHost
        Return New ViewerKitHost()
    End Function

    Friend Shared Function CreateCatalog(host As KitHost) As KitCatalog
        Return ViewerUiCatalog.Catalog(ViewerPageContext.Current)
    End Function

    Friend Shared Sub ReportDispatcherFault(ex As Exception)
        AppFileLogger.NotifyUiFault(ex)
    End Sub

End Class

Friend NotInheritable Class ViewerKitHost
    Inherits KitHost

    Private ReadOnly _parts As IInstalledParts = New ViewerInstalledParts()

    Public Overrides ReadOnly Property Profile As KitProfile
        Get
            Return KitProfile.Compact
        End Get
    End Property

    Public Overrides ReadOnly Property Parts As IInstalledParts
        Get
            Return _parts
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
        Return RuntimeBootstrap.OpenBundledAsset(logicalName)
    End Function

    Public Overrides Sub PrepareDialog(dialogHwnd As IntPtr, ownerHwnd As IntPtr)
        DialogLayer.PrepareHandle(dialogHwnd, ownerHwnd)
    End Sub

    Protected Overrides Function InterfaceFactor() As Double
        Return CDbl(DialogLayout.CurrentInterfaceFactor())
    End Function

    Public Overrides Sub SavePlacement(placementKey As String, placement As KitPlacement)
        If MaySavePlacement(placementKey) Then MyBase.SavePlacement(placementKey, placement)
    End Sub

    ''' <summary>A second running viewer shares the settings with the first one and does not write over where the
    ''' first one keeps its file panel.</summary>
    Friend Shared Function MaySavePlacement(placementKey As String) As Boolean
        Return Not (String.Equals(placementKey, "PicturePanel", StringComparison.Ordinal) AndAlso
                    MultiWindowPolicy.IsSecondaryInstance())
    End Function

    Protected Overrides Function ReadStoredText(name As String) As String
        Dim raw As String = GetSetting(App_name, Second_App_Name, name, String.Empty)
        Return If(String.IsNullOrEmpty(raw), Nothing, raw)
    End Function

    Protected Overrides Sub WriteStoredText(name As String, value As String)
        SaveSetting(App_name, Second_App_Name, name, If(value, String.Empty))
    End Sub

    Private NotInheritable Class ViewerInstalledParts
        Implements IInstalledParts

        Public ReadOnly Property SetId As String Implements IInstalledParts.SetId
            Get
                Return "live"
            End Get
        End Property

        Public Function Has(partId As String) As Boolean Implements IInstalledParts.Has
            Select Case If(partId, "")
                Case "viewer" : Return True
                Case "sharing" : Return InstallComponentSelection.Current.Sharing
                Case "scheduling" : Return InstallComponentSelection.Current.Scheduling
                Case "exchange-account" : Return ExchangeFeatures.IsEnabled()
                Case "exchange-server" : Return InstallComponentSelection.Current.ExchangeServer
                Case Else : Return False
            End Select
        End Function
    End Class

End Class
#End If
