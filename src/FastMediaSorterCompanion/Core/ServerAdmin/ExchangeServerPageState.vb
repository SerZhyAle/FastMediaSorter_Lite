Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic

''' <summary>What a W3 row does in the current server situation: drawn and enabled, drawn and disabled with a reason, or
''' not drawn. Pure: the kit side maps it to Availability (Enabled -> Ready, Disabled -> Restricted(Reason), Hidden ->
''' VisibleWhen False), the old form maps it to Visible / Enabled. FMSWIN-0393 stage 15-A1.</summary>
Friend Enum RowGate
    Enabled = 0
    Disabled = 1
    Hidden = 2
End Enum

Friend Structure RowAvailability
    Public ReadOnly Gate As RowGate
    ''' <summary>"" unless Gate = Disabled; one of R1-R7 or a row's own reason.</summary>
    Public ReadOnly Reason As String

    Public Sub New(gate As RowGate, reason As String)
        Me.Gate = gate
        Me.Reason = If(reason, "")
    End Sub

    Public Shared ReadOnly Property Enabled As New RowAvailability(RowGate.Enabled, "")
    Public Shared ReadOnly Property Hidden As New RowAvailability(RowGate.Hidden, "")

    Public Shared Function Disabled(reason As String) As RowAvailability
        Return New RowAvailability(RowGate.Disabled, reason)
    End Function
End Structure

''' <summary>The four codes of structure/sm-server.md 1.3, plus Running (the console copy serves).</summary>
Friend Enum ServerSituation
    ''' <summary>Stopped or NotConfigured (code o).</summary>
    Off = 0
    ''' <summary>Unreadable (code b).</summary>
    Broken = 1
    ''' <summary>A service is registered (code r).</summary>
    Restricted = 2
    ''' <summary>RunningConsole (every row "on").</summary>
    Running = 3
End Enum

''' <summary>The States column of structure/sm-server.md for the rows and commands of W3. FMSWIN-0393 stage 15-A1.</summary>
Friend NotInheritable Class ExchangeServerPageState
    Private Sub New()
    End Sub

    ' Cell per situation, in the order o, b, r: "on", "hid" or a reason number 1-7 (= "off Rn"). Running is "on" for
    ' every row unless the row's own rule in Row says otherwise.
    Private Shared ReadOnly Table As New Dictionary(Of String, String())(StringComparer.Ordinal) From {
        {"exchange.server.state", {"on", "on", "on"}},
        {"exchange.server.reach", {"hid", "hid", "on"}},
        {"exchange.server.wins", {"hid", "hid", "on"}},
        {"exchange.server.portal", {"on", "on", "on"}},
        {"exchange.server.setup", {"on", "2", "hid"}},
        {"exchange.server.keep", {"on", "on", "1"}},
        {"exchange.server.awake", {"on", "2", "on"}},
        {"exchange.server.logdays", {"on", "2", "on"}},
        {"exchange.server.maxacc", {"on", "2", "on"}},
        {"exchange.server.connstring", {"on", "2", "on"}},
        {"exchange.host.apply", {"on", "2", "on"}},
        {"exchange.ports.check", {"3", "2", "on"}},
        {"exchange.ports.diagnose", {"3", "2", "on"}},
        {"exchange.cert.fingerprint", {"on", "2", "on"}},
        {"exchange.cert.renew", {"on", "2", "4"}},
        {"exchange.cert.import", {"on", "2", "4"}},
        {"exchange.cert.replace", {"on", "2", "4"}},
        {"exchange.cert.service-note", {"hid", "hid", "on"}},
        {"exchange.service.fw", {"on", "2", "on"}},
        {"exchange.accounts.add", {"on", "2", "on"}},
        {"exchange.accounts.reset", {"on", "2", "on"}},
        {"exchange.audit.sessions", {"3", "2", "on"}},
        {"exchange.audit.events", {"3", "2", "on"}},
        {"exchange.devices.revoke", {"3", "2", "on"}},
        {"exchange.devices.unpublish", {"3", "2", "on"}},
        {"exchange.devices.stopbroadcast", {"3", "on", "on"}},
        {"exchange.devices.clearclip", {"3", "on", "on"}},
        {"exchange.devices.joinlocal", {"3", "2", "on"}},
        {"exchange.reg.shared", {"on", "2", "on"}},
        {"exchange.reg.shared.set", {"on", "2", "on"}},
        {"exchange.inv.create", {"on", "2", "on"}},
        {"exchange.radmin.enabled", {"on", "2", "on"}},
        {"exchange.radmin.password", {"on", "2", "on"}},
        {"exchange.radmin.password.generate", {"on", "2", "on"}},
        {"exchange.radmin.allowed", {"on", "2", "on"}},
        {"exchange.radmin.lifetime", {"on", "2", "on"}},
        {"exchange.radmin.url", {"on", "2", "on"}},
        {"exchange.radmin.fp", {"on", "2", "on"}},
        {"exchange.radmin.open", {"on", "2", "on"}},
        {"exchange.radmin.copy", {"on", "2", "on"}},
        {"exchange.radmin.qr", {"on", "2", "on"}}
    }

    Friend Shared Function Situation(m As ExchangeGroupModel) As ServerSituation
        If m Is Nothing Then Return ServerSituation.Off
        Select Case m.Kind
            Case ExchangeRunKind.Unreadable : Return ServerSituation.Broken
            Case ExchangeRunKind.RunningConsole : Return ServerSituation.Running
            Case ExchangeRunKind.ServiceStopped, ExchangeRunKind.ServiceStarting,
                 ExchangeRunKind.ServiceRunning, ExchangeRunKind.ServiceStopping
                Return ServerSituation.Restricted
            Case Else : Return ServerSituation.Off
        End Select
    End Function

    ''' <summary>R1 .. R7 of structure/sm-server.md 1.3, by number (1-7). R4 is ExchangeAdminText.CertificateServiceNote(),
    ''' R5 is ExchangeConnectionStringText.NoEndpoint(); the other five are the rows N1-N5 of this slice.</summary>
    Friend Shared Function ReasonText(reasonNumber As Integer) As String
        Select Case reasonNumber
            Case 1 : Return Localization.T("Пока служба зарегистрирована, она главная: сервером управляет служба.")
            Case 2 : Return Localization.T("Программа сервера не отвечает на запрос. Проверьте, что она на месте и не заблокирована.")
            Case 3 : Return Localization.T("Сервер не запущен: действие выполнится на запущенном сервере.")
            Case 4 : Return ExchangeAdminText.CertificateServiceNote()
            Case 5 : Return ExchangeConnectionStringText.NoEndpoint()
            Case 6 : Return Localization.T("Сервер ещё не создал сертификат: он появляется при первом запуске.")
            Case 7 : Return Localization.T("Сначала создайте учётную запись: сервер без неё не запускается.")
            Case Else : Return ""
        End Select
    End Function

    ''' <summary>The States column of structure/sm-server.md 2.1, 3.1-3.3, 4.2, 5.2, 6.1, 6.2, 7.1 and 7.2 for one row or
    ''' command id. An id the tables do not list returns Enabled. snap.Report Nothing (the probe-free pass) = the state of
    ''' the last model, never Broken.</summary>
    Friend Shared Function Row(rowId As String, snap As ExchangeSnapshot, model As ExchangeGroupModel) As RowAvailability
        If model Is Nothing Then model = New ExchangeGroupModel() With {.Kind = ExchangeRunKind.Stopped}
        Dim sit As ServerSituation = Situation(model)
        If sit = ServerSituation.Broken AndAlso snap IsNot Nothing AndAlso snap.Report Is Nothing Then sit = ServerSituation.Off
        Dim notConfigured As Boolean = model.Kind = ExchangeRunKind.NotConfigured

        ' The rows whose own enabled / visible cell adds to the States cell.
        Select Case rowId
            Case "exchange.run"
                Select Case sit
                    Case ServerSituation.Broken : Return Disabled(2)
                    Case ServerSituation.Restricted : Return Disabled(1)
                    Case ServerSituation.Off : Return If(notConfigured, Disabled(7), RowAvailability.Enabled)
                    Case Else : Return RowAvailability.Enabled
                End Select
            Case "exchange.server.setup"
                ' Visible only while no account exists (NotConfigured).
                If sit = ServerSituation.Running OrElse (sit = ServerSituation.Off AndAlso Not notConfigured) Then Return RowAvailability.Hidden
            Case "exchange.server.connstring"
                If sit = ServerSituation.Broken Then Return Disabled(2)
                If Not model.ShowFingerprint Then Return RowAvailability.Hidden
                If String.IsNullOrEmpty(model.PublicEndpoint) Then Return Disabled(5)
                Return RowAvailability.Enabled
            Case "exchange.cert.fingerprint", "exchange.cert.renew"
                If sit = ServerSituation.Broken Then Return Disabled(2)
                If rowId = "exchange.cert.renew" AndAlso sit = ServerSituation.Restricted Then Return Disabled(4)
                If Not model.ShowFingerprint Then Return Disabled(6)
        End Select

        If sit = ServerSituation.Running Then
            Select Case rowId
                Case "exchange.server.wins", "exchange.cert.service-note" : Return RowAvailability.Hidden
                Case Else : Return RowAvailability.Enabled
            End Select
        End If

        Dim cells As String() = Nothing
        If rowId Is Nothing OrElse Not Table.TryGetValue(rowId, cells) Then Return RowAvailability.Enabled
        Dim cell As String = cells(If(sit = ServerSituation.Off, 0, If(sit = ServerSituation.Broken, 1, 2)))
        Select Case cell
            Case "on" : Return RowAvailability.Enabled
            Case "hid" : Return RowAvailability.Hidden
            Case Else : Return Disabled(Integer.Parse(cell, Globalization.CultureInfo.InvariantCulture))
        End Select
    End Function

    Private Shared Function Disabled(reasonNumber As Integer) As RowAvailability
        Return RowAvailability.Disabled(ReasonText(reasonNumber))
    End Function
End Class
