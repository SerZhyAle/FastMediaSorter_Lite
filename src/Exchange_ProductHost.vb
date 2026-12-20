#If Not NETFRAMEWORK Then
Option Strict On

' FMSWIN-0900: the product side of the exchange host seam. The kit (Sza.ExchangeKit) cannot name this program's
' logger, language or installer record, so each program of Fast Media Sorter & Sharing for Windows installs this
' host at startup (viewer: MyApplication_Startup, Share Manager: Program.Main).

''' <summary>Fast Media Sorter & Sharing for Windows: the kit's default host plus the product-bound members.</summary>
Friend NotInheritable Class FmsWinProductExchangeHost
    Inherits FmsWinExchangeHost

    ''' <summary>Installs this host as <see cref="ExchangeHost.Current"/>.</summary>
    Public Shared Sub Install()
        ExchangeHost.Current = New FmsWinProductExchangeHost()
    End Sub

    Public Overrides Sub Log(line As String)
        AppFileLogger.WriteLine(line)
    End Sub

    Public Overrides ReadOnly Property UiLanguage As String
        Get
            Return Localization.CurrentCode
        End Get
    End Property

    Public Overrides Function ExchangeServerSelected(installDirectory As String) As Boolean
        If installDirectory Is Nothing Then Return InstallComponentSelection.Current.ExchangeServer
        Return InstallComponentSelection.Read(installDirectory).ExchangeServer
    End Function
End Class
#End If
