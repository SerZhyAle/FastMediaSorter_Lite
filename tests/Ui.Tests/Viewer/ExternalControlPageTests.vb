Option Strict On

Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks
Imports fmsl
Imports Sza.UiKit.Model
Imports Ui.Tests.Fixtures
Imports Xunit

''' <summary>FMSWIN-0479 / 20-E2: External control page groups, switch, pending requests, controllers and log list.</summary>
<Trait("Kind", "UiModel")>
Public NotInheritable Class ExternalControlPageTests

    <Fact>
    Public Async Function Page_declares_two_groups_and_log_list_and_opens_controllers_when_turned_on() As Task
        Dim fx As New ViewerFixture()
        Dim port As New InMemoryExchangeSettingsPort("0")
        Dim pending As New ExternalControlPendingList()
        Dim answered As Boolean? = Nothing
        pending.Add("Phone asks Viewer", "show", "Safe", Sub(ok) answered = ok)

        Dim ports As New ExternalControlPorts With {
            .Switch = New ExchangeRegistryCommandSwitch(ExchangeCommandProgram.Viewer, port),
            .Entries = Function() Array.Empty(Of ExternalControlEntry)(),
            .Verbs = Function() New RemoteControlVerbInfo() {
                New RemoteControlVerbInfo("status", RemoteControlRisk.Safe, RemoteControlConfirm.Grant, Array.Empty(Of String)())},
            .VerbSummary = AddressOf RemoteConsentPrompt.VerbWords,
            .ReadLog = Function(n) New String() {
                RemoteControlLogWriter.Describe(New RemoteControlLogEntry(
                    New DateTimeOffset(2026, 11, 28, 10, 0, 0, TimeSpan.Zero),
                    "Phone", "dev-1", True, "status", "safe", Array.Empty(Of String)(), 0, 0, "done", Nothing, 0)),
                RemoteControlLogWriter.Describe(New RemoteControlLogEntry(
                    New DateTimeOffset(2026, 11, 28, 10, 5, 0, TimeSpan.Zero),
                    "Phone", "dev-1", True, "show", "safe", Array.Empty(Of String)(), 0, 0, "declined", Nothing, Nothing))},
            .Pending = pending}

        Dim page = ExternalControlPage.Build(fx.Context(), ports)
        Assert.Equal({"ec-device", "ec-controllers", "ec-recent"}, page.Groups.Select(Function(g) g.Id).ToArray())

        Dim deviceGroup = page.Groups(0)
        Dim controllersGroup = page.Groups(1)
        Assert.Null(controllersGroup.OpenWhen.Invoke())

        Dim swRow = Assert.IsType(Of BoolSetting)(deviceGroup.Rows.Single(Function(r) r.Id = "external_control_switch"))
        Assert.False(swRow.Read.Invoke())
        swRow.Write.Invoke(True)
        Assert.True(swRow.Read.Invoke())
        Assert.Equal(CType(True, Boolean?), controllersGroup.OpenWhen.Invoke())

        Dim reqRows = deviceGroup.DynamicRows.Invoke()
        Assert.Single(reqRows)
        Dim reqAction = Assert.IsType(Of ActionSetting)(reqRows(0))
        Assert.Equal(2, reqAction.Commands.Length)
        Await reqAction.Commands(0).Run.Invoke(New CommandContext(Array.Empty(Of String)(), Array.Empty(Of Object)(), New DummySession()))
        Assert.Equal(CType(True, Boolean?), answered)

        Dim logRow = Assert.IsType(Of ListSetting)(page.Groups(2).Rows.Single(Function(r) r.Id = "ec-log-list"))
        Dim logList = Assert.IsType(Of ListSpec(Of ExternalControlLogRow))(logRow.List)
        Assert.Equal("externalControlLog", logList.Id)
        Assert.Equal({"time", "device", "request", "result"}, logList.Columns.Select(Function(c) c.Id).ToArray())
        Dim logRows = Await logList.Load.Invoke(CancellationToken.None)
        Assert.Equal(2, logRows.Count)
        Assert.Equal("show", logRows(0).Line.Verb)
    End Function

    <Fact>
    Public Sub Always_question_defaults_to_cancel()
        Dim q = ExternalControlPage.AlwaysQuestion("Phone")
        Assert.Equal("dlg-ec-always", q.Id)
        Assert.True(q.Answers.Single(Function(a) a.Id = "cancel").IsDefault)
        Assert.False(q.Answers.Single(Function(a) a.Id = "always").IsDefault)
    End Sub

    Private NotInheritable Class DummySession
        Implements IPageSession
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
        Public Sub Notify(text As String, Optional tone As Tone = Tone.Neutral) Implements IPageSession.Notify
        End Sub
        Public Function RefreshAsync() As Task Implements IPageSession.RefreshAsync
            Return Task.CompletedTask
        End Function
        Public Function ShowAsync(dialog As DialogSpec) As Task(Of DialogOutcome) Implements IPageSession.ShowAsync
            Return Task.FromResult(New DialogOutcome("cancel", AnswerRole.Cancel, False, Nothing, Nothing))
        End Function
        Public Function RunAsync(progress As ProgressDialog) As Task(Of DialogOutcome) Implements IPageSession.RunAsync
            Return Task.FromResult(New DialogOutcome("cancel", AnswerRole.Cancel, False, Nothing, Nothing))
        End Function
        Public Sub Navigate(pageId As String, Optional rowId As String = Nothing) Implements IPageSession.Navigate
        End Sub
        Public Sub OpenWindow(windowId As String, Optional pageId As String = Nothing) Implements IPageSession.OpenWindow
        End Sub
        Public Sub CloseWindow(Optional result As Object = Nothing) Implements IPageSession.CloseWindow
        End Sub
        Public Function RunInStatusAsync(caption As String, work As Func(Of IProgressSink, CancellationToken, Task)) As Task Implements IPageSession.RunInStatusAsync
            Return Task.CompletedTask
        End Function
        Public Sub SetTitleDetail(detail As String) Implements IPageSession.SetTitleDetail
        End Sub

        Public Sub SetStatus(text As String, Optional tone As Tone = Tone.Neutral) Implements IPageSession.SetStatus
        End Sub
    End Class

End Class
