Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System
Imports System.Threading
Imports System.Threading.Tasks
Imports FastMediaSorterCompanion
Imports Xunit

''' <summary>Slice 12-A2 of ticket FMSWIN-0401: the network policy apply without a window. Every fact runs over a scratch
''' settings hive and a status whose server is stopped (or a pushed answer given by the test), so no worker is started.
''' Uses <see cref="ScratchHive"/> and mutates <c>CompanionGlobals.SettingsAppNameOverride</c>, so it stays serialized in
''' <see cref="ScheduledCollection"/> (FMSWIN-1021).</summary>
<Collection(ScheduledCollection.Name)>
Public Class NetworkPolicyApplyTests

    Private NotInheritable Class FakeQuestions
        Implements INetworkPolicyQuestions

        Friend PortAnswer As Boolean = True
        Friend LanAnswer As Boolean = True
        Friend PortAsked As Integer
        Friend LanAsked As Integer
        Friend LastOld As Integer
        Friend LastNew As Integer

        Public Function ConfirmPortChangeAsync(oldPort As Integer, newPort As Integer, serviceHost As Boolean) As Task(Of Boolean) _
            Implements INetworkPolicyQuestions.ConfirmPortChangeAsync
            PortAsked += 1
            LastOld = oldPort
            LastNew = newPort
            Return Task.FromResult(PortAnswer)
        End Function

        Public Function ConfirmLanOnlyAsync() As Task(Of Boolean) Implements INetworkPolicyQuestions.ConfirmLanOnlyAsync
            LanAsked += 1
            Return Task.FromResult(LanAnswer)
        End Function
    End Class

    Private Shared Function Stopped() As WorkerStatus
        Return New WorkerStatus With {.Running = False}
    End Function

    Private Shared Function Refused() As Task(Of WorkerResponse)
        Return Task.FromResult(CType(Nothing, WorkerResponse))
    End Function

    Private Shared Function Draft(port As Integer, conns As Integer, lan As Boolean) As NetworkPolicyDraft
        Return New NetworkPolicyDraft With {.Port = port, .MaxConnections = conns, .LanOnly = lan}
    End Function

    Private Shared Function Saved() As ShareSettings
        Dim s As New ShareSettings()
        s.Load()
        Return s
    End Function

    <Fact>
    Public Sub Baseline_WithNoRecordedPort_ShowsTheSuggestion()
        Using hive As New ScratchHive()
            Dim b As NetworkPolicyBaseline = NetworkPolicyBaseline.Read(Nothing)
            Assert.Equal(0, b.PortInForce)
            Assert.Equal(ShareSettings.SuggestedFixedPort, b.ShownPort)
            Assert.Equal(ShareSettings.DefaultMaxConnections, b.MaxConnections)
            Assert.False(b.LanOnly)
        End Using
    End Sub

    <Fact>
    Public Sub Baseline_WithAWorkerPort_IsThatPort()
        Using hive As New ScratchHive()
            Dim b As NetworkPolicyBaseline = NetworkPolicyBaseline.Read(New WorkerStatus With {.Running = True, .ListenPort = 2345})
            Assert.Equal(2345, b.PortInForce)
            Assert.Equal(2345, b.ShownPort)
        End Using
    End Sub

    <Fact>
    Public Async Function Applied_ForAPortOnAStoppedServer_SavesAndAsksNothing() As Task
        Using hive As New ScratchHive()
            Dim q As New FakeQuestions()
            Dim b As New NetworkPolicyBaseline(0, ShareSettings.SuggestedFixedPort, ShareSettings.DefaultMaxConnections, False)
            Dim raised As Integer = 0
            Dim handler As EventHandler = Sub(s As Object, e As EventArgs) Interlocked.Increment(raised)
            AddHandler SettingsChangedNotice.Raised, handler
            Try
                Dim outcome As NetworkApplyOutcome = Await NetworkPolicyApply.RunAsync(
                    Draft(2400, ShareSettings.DefaultMaxConnections, False), b, Stopped(), q, CancellationToken.None,
                    Function() Refused())
                Assert.Equal(NetworkApplyResult.Applied, outcome.Result)
            Finally
                RemoveHandler SettingsChangedNotice.Raised, handler
            End Try
            Assert.Equal(0, q.PortAsked)
            Assert.Equal(0, q.LanAsked)
            Assert.Equal(2400, Saved().ListenPort)
            Assert.True(raised >= 1)
        End Using
    End Function

    <Fact>
    Public Async Function Declined_AtThePortQuestion_SavesNothing() As Task
        Using hive As New ScratchHive()
            Dim q As New FakeQuestions() With {.PortAnswer = False}
            Dim b As New NetworkPolicyBaseline(2222, 2222, ShareSettings.DefaultMaxConnections, False)
            Dim outcome As NetworkApplyOutcome = Await NetworkPolicyApply.RunAsync(
                Draft(2300, ShareSettings.DefaultMaxConnections, False), b, Stopped(), q, CancellationToken.None,
                Function() Refused())
            Assert.Equal(NetworkApplyResult.Declined, outcome.Result)
            Assert.Equal(1, q.PortAsked)
            Assert.Equal(2222, q.LastOld)
            Assert.Equal(2300, q.LastNew)
            Assert.Equal(ShareSettings.UnsetPort, Saved().ListenPort)
        End Using
    End Function

    <Fact>
    Public Async Function TheCapAndTheSwitch_NeverStoreANumberTypedButNotApplied() As Task
        Using hive As New ScratchHive()
            Dim q As New FakeQuestions()
            Dim b As New NetworkPolicyBaseline(2222, 2222, ShareSettings.DefaultMaxConnections, False)
            ' The port field may hold a pending 2300; the cap run carries the port in force instead.
            Dim outcome As NetworkApplyOutcome = Await NetworkPolicyApply.RunAsync(
                Draft(2222, 3, False), b, Stopped(), q, CancellationToken.None, Function() Refused())
            Assert.Equal(NetworkApplyResult.PushRefused, outcome.Result)
            Assert.Equal(0, q.PortAsked)
            Assert.Equal(3, Saved().MaxConnections)
            Assert.Equal(ShareSettings.UnsetPort, Saved().ListenPort)
        End Using
    End Function

    <Fact>
    Public Async Function PushRefused_ForTheLanOnlySwitch_AfterTheValuesWereSaved() As Task
        Using hive As New ScratchHive()
            Dim q As New FakeQuestions()
            Dim b As New NetworkPolicyBaseline(0, ShareSettings.SuggestedFixedPort, ShareSettings.DefaultMaxConnections, False)
            Dim outcome As NetworkApplyOutcome = Await NetworkPolicyApply.RunAsync(
                Draft(ShareSettings.SuggestedFixedPort, ShareSettings.DefaultMaxConnections, True), b, Stopped(), q,
                CancellationToken.None, Function() Refused())
            Assert.Equal(NetworkApplyResult.PushRefused, outcome.Result)
            Assert.Equal(0, q.LanAsked)
            Assert.True(Saved().LanOnly)
        End Using
    End Function

    <Fact>
    Public Async Function PushRefused_WhenTheWorkerSaysNoOrTheCallThrows() As Task
        Using hive As New ScratchHive()
            Dim b As New NetworkPolicyBaseline(0, ShareSettings.SuggestedFixedPort, ShareSettings.DefaultMaxConnections, False)
            Dim no As NetworkApplyOutcome = Await NetworkPolicyApply.RunAsync(
                Draft(ShareSettings.SuggestedFixedPort, 5, False), b, Stopped(), New FakeQuestions(), CancellationToken.None,
                Function() Task.FromResult(New WorkerResponse With {.Ok = False}))
            Assert.Equal(NetworkApplyResult.PushRefused, no.Result)
            Dim boom As NetworkApplyOutcome = Await NetworkPolicyApply.RunAsync(
                Draft(ShareSettings.SuggestedFixedPort, 6, False), b, Stopped(), New FakeQuestions(), CancellationToken.None,
                Function() Task.FromException(Of WorkerResponse)(New InvalidOperationException("no pipe")))
            Assert.Equal(NetworkApplyResult.PushRefused, boom.Result)
            Assert.Equal(6, Saved().MaxConnections)
        End Using
    End Function

    <Fact>
    Public Async Function Applied_WhenTheWorkerAcceptsThePush() As Task
        Using hive As New ScratchHive()
            Dim b As New NetworkPolicyBaseline(0, ShareSettings.SuggestedFixedPort, ShareSettings.DefaultMaxConnections, False)
            Dim outcome As NetworkApplyOutcome = Await NetworkPolicyApply.RunAsync(
                Draft(ShareSettings.SuggestedFixedPort, 7, False), b, Stopped(), New FakeQuestions(), CancellationToken.None,
                Function() Task.FromResult(New WorkerResponse With {.Ok = True}))
            Assert.Equal(NetworkApplyResult.Applied, outcome.Result)
            Assert.Equal(7, Saved().MaxConnections)
        End Using
    End Function

    <Fact>
    Public Async Function SaveFailed_WhenTheHiveCannotBeWritten() As Task
        Using hive As New ScratchHive()
            Dim kept As String = CompanionGlobals.SettingsAppNameOverride
            Dim b As New NetworkPolicyBaseline(0, ShareSettings.SuggestedFixedPort, ShareSettings.DefaultMaxConnections, False)
            Try
                ' An empty application name is refused by the registry settings API on load and on save.
                CompanionGlobals.SettingsAppNameOverride = ""
                Dim outcome As NetworkApplyOutcome = Await NetworkPolicyApply.RunAsync(
                    Draft(2400, ShareSettings.DefaultMaxConnections, False), b, Stopped(), New FakeQuestions(),
                    CancellationToken.None, Function() Refused())
                Assert.Equal(NetworkApplyResult.SaveFailed, outcome.Result)
            Finally
                CompanionGlobals.SettingsAppNameOverride = kept
            End Try
        End Using
    End Function

    ' NotServed is not exercised here: a running status makes the run "live", and on a machine where the Windows service
    ' is registered the wait would poll the real worker pipe and restart the real service. It is a RELEASE item.

    <Fact>
    Public Sub LiveServerRunning_IsTheStatusRunningFlag()
        Assert.False(NetworkPolicyApply.LiveServerRunning(Nothing))
        Assert.False(NetworkPolicyApply.LiveServerRunning(Stopped()))
        Assert.True(NetworkPolicyApply.LiveServerRunning(New WorkerStatus With {.Running = True}))
    End Sub

    <Fact>
    Public Sub LivePort_IsZeroUnlessRunning()
        Assert.Equal(0, NetworkStateText.LivePort(Nothing))
        Assert.Equal(0, NetworkStateText.LivePort(New WorkerStatus With {.Running = False, .ListenPort = 2222}))
        Assert.Equal(2222, NetworkStateText.LivePort(New WorkerStatus With {.Running = True, .ListenPort = 2222}))
    End Sub

    <Fact>
    Public Sub PortLine_IsTheReexportHintOnlyWhenTheLivePortMoved()
        Dim running As New WorkerStatus With {.Running = True, .ListenPort = 2300}
        Dim b As New NetworkPolicyBaseline(2222, 2222, ShareSettings.DefaultMaxConnections, False)
        Using hive As New ScratchHive()
            Assert.Equal(ShareText.PortReexportHint(), NetworkStateText.PortLine(running, b, 2222))
            Assert.Equal("", NetworkStateText.PortLine(running, b, 2300))
            Assert.Equal("", NetworkStateText.PortLine(Stopped(), b, 2222))
        End Using
    End Sub

    <Fact>
    Public Sub ResultOf_MapsAppliedToAppliedAndEveryOtherResultToRefused()
        Using hive As New ScratchHive()
            Assert.Same(Sza.UiKit.Model.DraftResult.Applied,
                        NetworkPage.ResultOf(New NetworkApplyOutcome(NetworkApplyResult.Applied, Stopped())))
            Assert.NotSame(Sza.UiKit.Model.DraftResult.Applied,
                           NetworkPage.ResultOf(New NetworkApplyOutcome(NetworkApplyResult.Declined, Stopped())))
            Assert.NotSame(Sza.UiKit.Model.DraftResult.Applied,
                           NetworkPage.ResultOf(New NetworkApplyOutcome(NetworkApplyResult.SaveFailed, Stopped())))
            Assert.NotSame(Sza.UiKit.Model.DraftResult.Applied,
                           NetworkPage.ResultOf(New NetworkApplyOutcome(NetworkApplyResult.PushRefused, Stopped())))
            Assert.NotSame(Sza.UiKit.Model.DraftResult.Applied,
                           NetworkPage.ResultOf(New NetworkApplyOutcome(NetworkApplyResult.NotServed, Stopped())))
        End Using
    End Sub

    Private Shared Sub SetDraftPending(d As Sza.UiKit.Model.DraftValues, rowId As String, value As Object)
        GetType(Sza.UiKit.Model.DraftValues).
            GetMethod("SetPending", System.Reflection.BindingFlags.Instance Or System.Reflection.BindingFlags.NonPublic).
            Invoke(d, New Object() {rowId, value})
    End Sub

    Private Shared Sub RevertDraft(d As Sza.UiKit.Model.DraftValues)
        GetType(Sza.UiKit.Model.DraftValues).
            GetMethod("Revert", System.Reflection.BindingFlags.Instance Or System.Reflection.BindingFlags.NonPublic).
            Invoke(d, Nothing)
    End Sub

    <Fact>
    Public Sub PendingLine_MatchesTheChangedRowsAndBaseline()
        Dim running As New WorkerStatus With {.Running = True, .ListenPort = 2222}
        Dim folders As New FolderPageSource With {.Status = running, .StatusRead = True}
        Dim ctx As New ManagerPageContext With {
            .Folders = folders,
            .NetworkBaseline = New NetworkPolicyBaseline(2222, 2222, 10, False),
            .NetworkServiceHost = False
        }
        Dim d As New Sza.UiKit.Model.DraftValues()

        Assert.Equal("", NetworkPage.PendingLine(ctx, d))

        ' Port change with a port in force: S4 + S30
        SetDraftPending(d, "numPort", 2300)
        Dim portPending As String = NetworkPage.PendingLine(ctx, d)
        Assert.Contains("2300", portPending)
        Assert.Contains(".fmscfg", portPending)

        ' Service host adds S31
        ctx.NetworkServiceHost = True
        Assert.Contains(Localization.T("Раздачу ведёт служба Windows: при перезапуске Windows может запросить подтверждение администратора."),
                        NetworkPage.PendingLine(ctx, d))
        ctx.NetworkServiceHost = False

        ' LAN-only turned on with a live server: S5 + S35
        RevertDraft(d)
        SetDraftPending(d, "chkLanOnly", True)
        Dim lanPending As String = NetworkPage.PendingLine(ctx, d)
        Assert.Contains(Localization.T("Изменения сети ещё не применены - нажмите «Применить»."), lanPending)
        Assert.Contains("UPnP/NAT-PMP", lanPending)

        ' Connection cap change only: S5
        RevertDraft(d)
        SetDraftPending(d, "numMaxConns", 16)
        Assert.Equal(Localization.T("Изменения сети ещё не применены - нажмите «Применить»."), NetworkPage.PendingLine(ctx, d))
    End Sub

End Class
