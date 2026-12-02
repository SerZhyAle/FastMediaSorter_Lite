Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

''' <summary>Where the old settings windows show a page the new windows do not declare yet (ticket FMSWIN-0466). The
''' page ids are those of <see cref="ShareLanding"/>; the old windows group some of them differently.</summary>
Friend Module OldWindowRoutes

    ''' <param name="pageId">A <see cref="ShareLanding"/> page id, or "" for the exchange server's window.</param>
    ''' <returns>The old window, its page, and the group or the row to reveal there ("" = the page alone).</returns>
    Friend Function SettingsFor(pageId As String) As (Destination As SettingsDestination, Page As String, Group As String, Row As String)
        Select Case If(pageId, "")
            Case "exchange-publishing"
                Return (SettingsDestination.Manager, "exchange-account", "publishing", "")
            Case "exchange-clipboard"
                Return (SettingsDestination.Manager, "exchange-account", "clipboard", "")
            Case "external-control"
                Return (SettingsDestination.Manager, "exchange-account", "external-control", "")
            Case "remote-exchange"
                Return (SettingsDestination.RemoteExchange, "remote-exchange", "", "")
            Case "exchange-network"
                Return (SettingsDestination.ExchangeServer, "exchange", "", "exchangeServiceTitle")
            Case "exchange-remote-admin"
                Return (SettingsDestination.ExchangeServer, "exchange", "remote-admin", "")
            Case "", "exchange", "exchange-accounts", "exchange-devices", "exchange-invitations"
                Return (SettingsDestination.ExchangeServer, "exchange", "", "")
            Case Else
                Return (SettingsRoutes.Destination(pageId), pageId, "", "")
        End Select
    End Function

End Module
