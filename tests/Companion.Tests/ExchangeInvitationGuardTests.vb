Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks
Imports FastMediaSorterCompanion
Imports Sza.UiKit.Model
Imports Xunit

''' <summary>Guards FMSWIN-0833: refusing invitation creation when no address for other devices is set.</summary>
<Collection(UiLanguageCollection.Name)>
Public NotInheritable Class ExchangeInvitationGuardTests

    Private NotInheritable Class RecordingPageSession
        Implements IPageSession

        Private ReadOnly _answerId As String
        Private ReadOnly _answerRole As AnswerRole

        Friend Sub New(Optional answerId As String = "cancel", Optional answerRole As AnswerRole = AnswerRole.Cancel)
            _answerId = answerId
            _answerRole = answerRole
        End Sub

        Friend ReadOnly ShownDialogs As New List(Of DialogSpec)()
        Friend ReadOnly Navigations As New List(Of (PageId As String, RowId As String))()
        Friend Property RefreshCalls As Integer

        Public ReadOnly Property OwnerHandle As IntPtr Implements IPageSession.OwnerHandle
            Get
                Return IntPtr.Zero
            End Get
        End Property

        Public ReadOnly Property Cancel As CancellationToken Implements IPageSession.Cancel
            Get
                Return CancellationToken.None
            End Get
        End Property

        Public Function RefreshAsync() As Task Implements IPageSession.RefreshAsync
            RefreshCalls += 1
            Return Task.CompletedTask
        End Function

        Public Sub Notify(text As String, Optional tone As Tone = Tone.Neutral) Implements IPageSession.Notify
        End Sub

        Public Sub Navigate(pageId As String, Optional rowId As String = Nothing) Implements IPageSession.Navigate
            Navigations.Add((pageId, rowId))
        End Sub

        Public Sub OpenWindow(windowId As String, Optional pageId As String = Nothing) Implements IPageSession.OpenWindow
        End Sub

        Public Function ShowAsync(dialog As DialogSpec) As Task(Of DialogOutcome) Implements IPageSession.ShowAsync
            ShownDialogs.Add(dialog)
            Return Task.FromResult(New DialogOutcome(_answerId, _answerRole, False, Nothing, Nothing))
        End Function

        Public Function RunAsync(job As ProgressDialog) As Task(Of DialogOutcome) Implements IPageSession.RunAsync
            Return Task.FromResult(Of DialogOutcome)(Nothing)
        End Function

        Public Sub CloseWindow(Optional result As Object = Nothing) Implements IPageSession.CloseWindow
        End Sub

        Public Function RunInStatusAsync(caption As String, work As Func(Of IProgressSink, CancellationToken, Task)) As Task Implements IPageSession.RunInStatusAsync
            Return Task.CompletedTask
        End Function

        Public Sub SetTitleDetail(text As String) Implements IPageSession.SetTitleDetail
        End Sub

        Public Sub SetStatus(text As String, Optional tone As Tone = Tone.Neutral) Implements IPageSession.SetStatus
        End Sub
    End Class

    Private Shared Function ContextWithEndpoint(endpoint As String) As ServerAdminContext
        Dim snap As New ExchangeSnapshot With {
            .Report = New ExchangeProcess.InspectReport With {
                .Answered = True,
                .Accounts = 1,
                .CertPresent = True,
                .PublicEndpoint = endpoint
            }
        }
        Return New ServerAdminContext(New ExchangeSettings(), snap, persistSettings:=False)
    End Function

    <Theory>
    <InlineData(Nothing, False)>
    <InlineData("", False)>
    <InlineData("   ", False)>
    <InlineData("203.0.113.5:22022", True)>
    Public Sub HasPublicEndpoint_rejects_empty_and_accepts_set_endpoint(endpoint As String, expected As Boolean)
        Assert.Equal(expected, ExchangeInvitationOps.HasPublicEndpoint(endpoint))
    End Sub

    <Fact>
    Public Async Function CreateAsync_refuses_and_creates_nothing_when_server_has_no_public_endpoint() As Task
        Dim createCalled As Boolean = False
        Dim report As New ExchangeProcess.InspectReport With {.Answered = True, .Accounts = 1, .PublicEndpoint = ""}
        Dim res As InvitationCreated = Await ExchangeInvitationOps.CreateAsync(
            "member",
            CancellationToken.None,
            inspectReport:=Function() report,
            createInvitation:=Function(k, ct)
                                  createCalled = True
                                  Return Task.FromResult(New ExchangeAdminReply With {.Ok = True, .DataJson = "{""code"":""ABCD-EFGH""}"})
                              End Function,
            buildConnectionString:=Function(code) New ExchangeProcess.ConnectionStringResult With {
                                       .Outcome = ExchangeProcess.ConnectionStringOutcome.Made,
                                       .Text = "FMSEXCH1:example"})

        Assert.False(createCalled)
        Assert.True(res.MissingAddress)
        Assert.False(res.Result.Ok)
        Assert.Equal(ExchangeAdminText.InvitationNeedsAddress(), res.Result.Text)
        Assert.Equal("", res.Code)
        Assert.Equal("", res.ConnectionString)
    End Function

    <Fact>
    Public Async Function CreateAsync_builds_connection_string_when_server_has_public_endpoint() As Task
        Dim createCalled As Boolean = False
        Dim report As New ExchangeProcess.InspectReport With {.Answered = True, .Accounts = 1, .PublicEndpoint = "203.0.113.5:22022"}
        Dim res As InvitationCreated = Await ExchangeInvitationOps.CreateAsync(
            "member",
            CancellationToken.None,
            inspectReport:=Function() report,
            createInvitation:=Function(k, ct)
                                  createCalled = True
                                  Return Task.FromResult(New ExchangeAdminReply With {.Ok = True, .DataJson = "{""code"":""ABCD-EFGH""}"})
                              End Function,
            buildConnectionString:=Function(code) New ExchangeProcess.ConnectionStringResult With {
                                       .Outcome = ExchangeProcess.ConnectionStringOutcome.Made,
                                       .Text = "FMSEXCH1:host=203.0.113.5:22022&inv=" & code})

        Assert.True(createCalled)
        Assert.False(res.MissingAddress)
        Assert.True(res.Result.Ok)
        Assert.Equal("ABCD-EFGH", res.Code)
        Assert.Equal("FMSEXCH1:host=203.0.113.5:22022&inv=ABCD-EFGH", res.ConnectionString)
    End Function

    <Fact>
    Public Async Function Page_create_without_address_refuses_and_offers_network_page_without_creating() As Task
        Dim s As ServerAdminContext = ContextWithEndpoint("")
        Dim session As New RecordingPageSession(InvitationDialogs.OpenNetworkAnswerId, AnswerRole.Affirmative)
        Dim ctx As New CommandContext(Nothing, Nothing, session)
        Dim askCalled As Boolean = False
        Dim createCalled As Boolean = False
        Dim showCalled As Boolean = False

        Await ExchangeInvitationsPage.RunCreateCommandAsync(
            ctx,
            s,
            askKind:=Function(h)
                         askCalled = True
                         Return "member"
                     End Function,
            createInvitation:=Function(k, ct)
                                  createCalled = True
                                  Return Task.FromResult(New InvitationCreated(New ServerActionResult("", True)))
                              End Function,
            showCreated:=Sub(h, c) showCalled = True)

        Assert.False(askCalled)
        Assert.False(createCalled)
        Assert.False(showCalled)
        Assert.False(s.LastResult(ExchangeInvitationsPage.PageId).Ok)
        Assert.Equal(ExchangeAdminText.InvitationNeedsAddress(), s.LastResult(ExchangeInvitationsPage.PageId).Text)

        Dim dlg As QuestionDialog = Assert.IsType(Of QuestionDialog)(Assert.Single(session.ShownDialogs))
        Assert.Equal(InvitationDialogs.NoAddressId, dlg.Id)
        Assert.Contains(dlg.Answers, Function(a) a.Id = InvitationDialogs.OpenNetworkAnswerId AndAlso a.Role = AnswerRole.Affirmative)
        Assert.Equal(("exchange-network", "exchange.ports.endpoint.suggest"), Assert.Single(session.Navigations))
    End Function

    <Fact>
    Public Async Function Page_create_without_address_cancel_does_not_navigate_or_create() As Task
        Dim s As ServerAdminContext = ContextWithEndpoint("")
        Dim session As New RecordingPageSession("cancel", AnswerRole.Cancel)
        Dim ctx As New CommandContext(Nothing, Nothing, session)
        Dim createCalled As Boolean = False

        Await ExchangeInvitationsPage.RunCreateCommandAsync(
            ctx,
            s,
            askKind:=Function(h) "member",
            createInvitation:=Function(k, ct)
                                  createCalled = True
                                  Return Task.FromResult(New InvitationCreated(New ServerActionResult("", True)))
                              End Function,
            showCreated:=Sub(h, c)
                         End Sub)

        Assert.False(createCalled)
        Assert.Single(session.ShownDialogs)
        Assert.Empty(session.Navigations)
    End Function

    <Fact>
    Public Async Function Page_create_with_address_creates_and_shows_connection_string() As Task
        Dim s As ServerAdminContext = ContextWithEndpoint("203.0.113.5:22022")
        Dim session As New RecordingPageSession()
        Dim ctx As New CommandContext(Nothing, Nothing, session)
        Dim shown As InvitationCreated = Nothing

        Await ExchangeInvitationsPage.RunCreateCommandAsync(
            ctx,
            s,
            askKind:=Function(h) "member",
            createInvitation:=Function(k, ct) Task.FromResult(New InvitationCreated(
                                  New ServerActionResult(Localization.T("Приглашение успешно создано."), True),
                                  "ABCD-EFGH",
                                  "FMSEXCH1:host=203.0.113.5:22022&inv=ABCD-EFGH",
                                  "Member",
                                  k)),
            showCreated:=Sub(h, c) shown = c)

        Assert.Empty(session.ShownDialogs)
        Assert.NotNull(shown)
        Assert.Equal("FMSEXCH1:host=203.0.113.5:22022&inv=ABCD-EFGH", shown.ConnectionString)
        Assert.True(s.LastResult(ExchangeInvitationsPage.PageId).Ok)
        Assert.Equal(1, session.RefreshCalls)
    End Function

    <Fact>
    Public Async Function Page_create_with_stale_baseline_falls_back_to_no_address_offer_when_create_reports_missing_address() As Task
        Dim s As ServerAdminContext = ContextWithEndpoint("203.0.113.5:22022")
        Dim session As New RecordingPageSession(InvitationDialogs.OpenNetworkAnswerId, AnswerRole.Affirmative)
        Dim ctx As New CommandContext(Nothing, Nothing, session)
        Dim showCalled As Boolean = False

        Await ExchangeInvitationsPage.RunCreateCommandAsync(
            ctx,
            s,
            askKind:=Function(h) "member",
            createInvitation:=Function(k, ct) Task.FromResult(New InvitationCreated(
                                  New ServerActionResult(ExchangeAdminText.InvitationNeedsAddress(), False),
                                  kind:=k,
                                  missingAddress:=True)),
            showCreated:=Sub(h, c) showCalled = True)

        Assert.False(showCalled)
        Dim dlg As QuestionDialog = Assert.IsType(Of QuestionDialog)(Assert.Single(session.ShownDialogs))
        Assert.Equal(InvitationDialogs.NoAddressId, dlg.Id)
        Assert.Equal(("exchange-network", "exchange.ports.endpoint.suggest"), Assert.Single(session.Navigations))
    End Function

End Class
