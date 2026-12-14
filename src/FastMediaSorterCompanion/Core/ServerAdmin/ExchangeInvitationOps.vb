Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Security
Imports System.Threading
Imports System.Threading.Tasks

''' <summary>What invitation hand-over shows: the code and the connection string with it. FMSWIN-0393 stage 15-A3a.</summary>
Friend NotInheritable Class InvitationCreated
    Friend Sub New(result As ServerActionResult, Optional code As String = "", Optional connectionString As String = "",
                   Optional kindText As String = "", Optional kind As String = "member",
                   Optional missingAddress As Boolean = False)
        Me.Result = result
        Me.Code = If(code, "")
        Me.ConnectionString = If(connectionString, "")
        Me.KindText = If(kindText, "")
        Me.Kind = If(kind, "member")
        Me.MissingAddress = missingAddress
    End Sub
    Friend ReadOnly Property Result As ServerActionResult
    Friend ReadOnly Property Code As String
    Friend ReadOnly Property ConnectionString As String
    Friend ReadOnly Property KindText As String
    Friend ReadOnly Property Kind As String
    Friend ReadOnly Property MissingAddress As Boolean
End Class

''' <summary>Create, withdraw and shared-invitation operations without dialogs. FMSWIN-0393 stage 15-A3a.</summary>
Friend NotInheritable Class ExchangeInvitationOps
    Private Sub New()
    End Sub

    Friend Shared Function HasPublicEndpoint(endpoint As String) As Boolean
        Return Not String.IsNullOrWhiteSpace(endpoint)
    End Function

    Friend Shared Async Function CreateAsync(kind As String, ct As CancellationToken,
                                             Optional inspectReport As Func(Of ExchangeProcess.InspectReport) = Nothing,
                                             Optional createInvitation As Func(Of String, CancellationToken, Task(Of ExchangeAdminReply)) = Nothing,
                                             Optional buildConnectionString As Func(Of String, ExchangeProcess.ConnectionStringResult) = Nothing) As Task(Of InvitationCreated)
        Dim effectiveKind As String = If(String.IsNullOrEmpty(kind), "member", kind)
        Dim report As ExchangeProcess.InspectReport = If(inspectReport IsNot Nothing,
                                                         inspectReport(),
                                                         If(ExchangeProcess.IsAvailable(), ExchangeProcess.Inspect(), Nothing))
        If report IsNot Nothing AndAlso report.Answered AndAlso Not HasPublicEndpoint(report.PublicEndpoint) Then
            Return New InvitationCreated(New ServerActionResult(ExchangeAdminText.InvitationNeedsAddress(), False),
                                         kind:=effectiveKind, missingAddress:=True)
        End If
        Dim reply As ExchangeAdminReply = Await If(createInvitation IsNot Nothing,
                                                   createInvitation(effectiveKind, ct),
                                                   ExchangeAdmin.CreateInvitationAsync(effectiveKind, ct))
        If Not reply.Ok Then
            Return New InvitationCreated(New ServerActionResult(ExchangeAdminText.Failure(reply.Code), False), kind:=effectiveKind)
        End If
        Dim created As ExchangeAdminInvitationCreated = ExchangeAdminParser.InvitationCreated(reply.DataJson)
        If created Is Nothing OrElse created.Code.Length = 0 Then
            Return New InvitationCreated(New ServerActionResult(ExchangeAdminText.Failure(ExchangeAdminCodes.Internal), False), kind:=effectiveKind)
        End If
        Dim connStrResult As ExchangeProcess.ConnectionStringResult = Await Task.Run(
            Function() If(buildConnectionString IsNot Nothing,
                          buildConnectionString(created.Code),
                          ExchangeProcess.ConnectionString("", "", created.Code)), ct)
        Dim connStrText As String = If(connStrResult IsNot Nothing AndAlso connStrResult.Outcome = ExchangeProcess.ConnectionStringOutcome.Made,
                                       connStrResult.Text, "")
        Return New InvitationCreated(
            New ServerActionResult(Localization.T("Приглашение успешно создано."), True),
            created.Code,
            connStrText,
            ExchangeServerRows.KindCaption(effectiveKind),
            effectiveKind)
    End Function

    Friend Shared Async Function WithdrawAsync(hash As String, ct As CancellationToken) As Task(Of ServerActionResult)
        Dim reply As ExchangeAdminReply = Await ExchangeAdmin.WithdrawInvitationAsync(hash, ct)
        Return New ServerActionResult(If(reply.Ok, Localization.T("Приглашение отозвано."), ExchangeAdminText.Failure(reply.Code)), reply.Ok)
    End Function

    Friend Shared Async Function SetSharedAsync(kind As String, password As SecureString, ct As CancellationToken) As Task(Of AccountOpResult)
        Dim effectiveKind As String = If(String.IsNullOrEmpty(kind), "member", kind)
        Dim generated As Boolean = (password Is Nothing)
        Dim secret As String = If(generated, ExchangePasswordPolicy.Generate(), ExchangeAccountOps.ToPlain(password))
        Dim generatedCopy As SecureString = Nothing
        Try
            Dim reply As ExchangeAdminReply = Await ExchangeAdmin.SetSharedInvitationAsync(secret, effectiveKind, True, ct)
            If Not reply.Ok Then
                Return New AccountOpResult(New ServerActionResult(ExchangeAdminText.Failure(reply.Code), False))
            End If
            If generated Then generatedCopy = ExchangeAccountOps.ToSecure(secret)
            Return New AccountOpResult(New ServerActionResult(Localization.T("Общий пароль приглашения сохранён и активирован."), True), generatedCopy)
        Finally
            secret = Nothing
        End Try
    End Function

    Friend Shared Async Function DisableSharedAsync(ct As CancellationToken) As Task(Of ServerActionResult)
        Dim reply As ExchangeAdminReply = Await ExchangeAdmin.SetSharedInvitationAsync("", "", False, ct)
        Return New ServerActionResult(If(reply.Ok, Localization.T("Общий пароль приглашения отключён."), ExchangeAdminText.Failure(reply.Code)), reply.Ok)
    End Function

    Friend Shared Function SharedIsOn(report As ExchangeProcess.InspectReport, Optional view As ExchangeAccountsView = Nothing) As Boolean
        If view IsNot Nothing AndAlso view.SharedInvitation IsNot Nothing Then Return view.SharedInvitation.Enabled
        Return False
    End Function
End Class
