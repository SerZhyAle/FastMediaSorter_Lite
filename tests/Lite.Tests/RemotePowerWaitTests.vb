#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Linq
Imports System.Text
Imports System.Threading
Imports System.Threading.Tasks
Imports Xunit

''' <summary>The pending power action is one state of the process, so the classes that use it never run at the same time.</summary>
<CollectionDefinition("Remote power pending", DisableParallelization:=True)>
Public Class RemotePowerPendingCollection
End Class

''' <summary>A program whose power verb waits the way the real one does - a standing countdown, the three ways to stop it, the
''' permissions asked again at the end - without a window, a clock or a call to Windows.</summary>
Friend NotInheritable Class WaitingPowerRunner
    Implements IRemoteControlVerbRunner, IRemoteControlAfterAnswer

    ''' <summary>The verbs that really ran, in order.</summary>
    Public ReadOnly Ran As New List(Of String)()
    Public ReadOnly Finished As New List(Of String)()

    ''' <summary>One release lets one countdown end with nobody stopping it.</summary>
    Public ReadOnly TimeIsOver As New SemaphoreSlim(0)

    Public Property AnswersAccepted As Boolean

    Public Async Function RunAsync(verb As String, argsJson As String, controller As RemoteControlControllerRef, ct As CancellationToken,
                                   Optional stillPermitted As Func(Of Boolean) = Nothing) As Task(Of RemoteControlAnswer) Implements IRemoteControlVerbRunner.RunAsync
        Select Case verb
            Case "device power-cancel"
                Return RemoteControlAnswer.Done("{""cancelled"":" & If(RemotePowerPending.Cancel(), "true", "false") & "}")
            Case "device lock"
                Assert.True(RemotePowerPending.TryBegin(verb, "lock", controller.DeviceName, RemoteControlTestKit.Now0), "two countdowns at once")
                Try
                    While RemotePowerPending.Standing AndAlso Not Await TimeIsOver.WaitAsync(10, ct)
                    End While
                    If Not RemotePowerPending.Standing Then Return RemoteControlAnswer.FromRefusal(RemoteControlRefusal.PowerCancelled)
                Finally
                    RemotePowerPending.Completed()
                End Try
                If Not stillPermitted.Invoke() Then Return RemoteControlAnswer.FromRefusal(RemoteControlRefusal.NotPermitted)
        End Select
        Note(Ran, verb)
        Return If(AnswersAccepted, RemoteControlAnswer.Accepted(), RemoteControlAnswer.Done("{}"))
    End Function

    Public Sub AfterAnswer(verb As String) Implements IRemoteControlAfterAnswer.AfterAnswer
        Note(Finished, verb)
    End Sub

    Private Shared Sub Note(list As List(Of String), verb As String)
        SyncLock list
            list.Add(verb)
        End SyncLock
    End Sub

End Class

''' <summary>
''' FMSWIN-0748 (REMOTE-CONTROL rules 12 and 22, case R15a and R15d): a power action that another device asked for waits at least 15
''' seconds, and all that time it can be stopped - also by a second device whose request would otherwise wait in the queue behind
''' it - and it does not run when the permission was taken back meanwhile. Found in the exchange lab: `device lock` ran at once.
''' </summary>
<Collection("Remote power pending")>
Public Class RemotePowerWaitTests

    Private Const SecondId As String = "dev-second-9"
    Private Shared ReadOnly Patience As TimeSpan = TimeSpan.FromSeconds(15)

    ''' <summary>A target with the power verbs, one controller that may lock and a second one with the default `safe` alone.</summary>
    Private NotInheritable Class PowerRig
        Implements IDisposable

        Public ReadOnly Rig As New CommandRig()
        Public ReadOnly Runner As New WaitingPowerRunner()
        Public ReadOnly SecondKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate()

        Public Sub New()
            RemotePowerPending.Completed()
            Rig.Ports.Runner = Runner
            Rig.Ports.Catalogue = New RemoteControlVerbCatalogue(New RemoteControlVerbInfo() {
                New RemoteControlVerbInfo("status", RemoteControlRisk.Safe, RemoteControlConfirm.Grant, Nothing),
                New RemoteControlVerbInfo("device power-cancel", RemoteControlRisk.Safe, RemoteControlConfirm.Grant, Nothing),
                New RemoteControlVerbInfo("device lock", RemoteControlRisk.DevicePower, RemoteControlConfirm.Grant, Nothing)})
            Rig.Grant(RemoteControlRisk.DevicePower, RemoteControlConsent.Always)
            Rig.Channel.Trust(SecondId, SecondKey.Kem)
            Assert.True(Rig.Target.UpdateSettings(Function(s) s.TickController(RemoteControlTestKit.KitEntryId, SecondId, SecondKey.Kem, "Second")))
        End Sub

        Public Function Ask(verb As String, requestId As String) As Task
            Return Rig.Target.HandleRequestAsync(Rig.Channel, Rig.Frame(RemoteControlTestKit.Json(verb), requestId), CancellationToken.None).WaitAsync(Patience)
        End Function

        Public Function AskFromSecond(verb As String, requestId As String) As Task
            Return Rig.Target.HandleRequestAsync(Rig.Channel, SecondFrame(verb, requestId), CancellationToken.None).WaitAsync(Patience)
        End Function

        Private Function SecondFrame(verb As String, requestId As String) As ExchangeEnvelope
            Return Rig.Frame(RemoteControlTestKit.Json(verb), requestId, sender:=SecondKey, senderId:=SecondId, clearFrom:=SecondId)
        End Function

        ''' <summary>The answer the second device reads, as the JSON text of its clear payload.</summary>
        Public Function SecondAnswer(requestId As String) As String
            Dim env As ExchangeEnvelope = Rig.Channel.Sent().Single(Function(e) e.Text("requestId") = requestId)
            Dim box As ExchangeSealedBox = Nothing
            Assert.True(ExchangeSealedBox.TryParse(env.Record("box"), box))
            Dim opened As ExchangeSealedOpenResult = ExchangeSealedBoxes.Open(box, SecondId, SecondKey, ExchangeSealedContext.CommandResult(requestId),
                                                                             Function(id As String) If(id = CommandRig.TargetId, Rig.TargetKey.Kem, ""))
            Assert.True(opened.Succeeded)
            Return Encoding.UTF8.GetString(opened.Payload)
        End Function

        Public Async Function UntilStandingAsync() As Task
            For i As Integer = 1 To 1500
                If RemotePowerPending.Standing Then Return
                Await Task.Delay(10)
            Next
            Assert.Fail("no countdown stood")
        End Function

        Public Sub Dispose() Implements IDisposable.Dispose
            Rig.Dispose()
            SecondKey.Dispose()
            RemotePowerPending.Completed()
        End Sub

    End Class

    ' ------------------------------------------------------------------ the queue of the target

    <Fact>
    Public Async Function R15a_A_cancel_of_a_second_device_with_safe_alone_stops_the_waiting_action() As Task
        Using p As New PowerRig()
            Dim locking As Task = p.Ask("device lock", "req-lock")
            Await p.UntilStandingAsync()
            Await p.AskFromSecond("device power-cancel", "req-cancel")
            Await locking
            Assert.Contains("""cancelled"":true", p.SecondAnswer("req-cancel"))
            Assert.Equal("power-cancelled", p.Rig.AnswerOf("req-lock").Reason)
            Assert.Equal(16, p.Rig.AnswerOf("req-lock").ExitCode)
            Assert.DoesNotContain("device lock", p.Runner.Ran)
        End Using
    End Function

    <Fact>
    Public Async Function R15a_A_cancel_that_already_waited_behind_the_question_stops_the_action_the_question_allowed() As Task
        Using p As New PowerRig()
            p.Rig.Grant(RemoteControlRisk.DevicePower, RemoteControlConsent.Ask)
            p.Rig.Prompt.Gate = New TaskCompletionSource(Of Boolean)(TaskCreationOptions.RunContinuationsAsynchronously)
            Dim locking As Task = p.Ask("device lock", "req-lock")
            Await p.Rig.Prompt.AskedSignal.Task.WaitAsync(Patience)
            Dim cancelling As Task = p.Ask("device power-cancel", "req-cancel")
            p.Rig.Prompt.Gate.SetResult(True)
            Await Task.WhenAll(locking, cancelling)
            Assert.Contains("true", p.Rig.AnswerOf("req-cancel").DataJson)
            Assert.Equal("power-cancelled", p.Rig.AnswerOf("req-lock").Reason)
            Assert.Empty(p.Runner.Ran)
        End Using
    End Function

    <Fact>
    Public Async Function R15a_A_cancel_with_nothing_standing_says_so_and_its_repeat_does_not_stop_a_later_action() As Task
        Using p As New PowerRig()
            Dim frame As ExchangeEnvelope = p.Rig.Frame(RemoteControlTestKit.Json("device power-cancel"), "req-old")
            Await p.Rig.SendAsync(frame)
            Assert.Contains("false", p.Rig.AnswerOf("req-old").DataJson)

            Dim locking As Task = p.Ask("device lock", "req-lock")
            Await p.UntilStandingAsync()
            Await p.Rig.SendAsync(frame)
            Assert.Equal(2, p.Rig.Answers("req-old"))
            Assert.Contains("false", p.Rig.AnswerOf("req-old", 1).DataJson)
            Assert.True(RemotePowerPending.Standing, "a captured cancel sent again stopped a later action")
            p.Runner.TimeIsOver.Release()
            Await locking
            Assert.Equal(New String() {"device lock"}, p.Runner.Ran.ToArray())
        End Using
    End Function

    <Fact>
    Public Async Function R15a_A_device_that_is_not_ticked_cancels_nothing() As Task
        Using p As New PowerRig()
            Assert.True(p.Rig.Target.UpdateSettings(Function(s) s.WithoutController(RemoteControlTestKit.KitEntryId, SecondId)))
            Dim locking As Task = p.Ask("device lock", "req-lock")
            Await p.UntilStandingAsync()
            Await p.AskFromSecond("device power-cancel", "req-cancel")
            Assert.Contains("not-permitted", p.SecondAnswer("req-cancel"))
            Assert.True(RemotePowerPending.Standing)
            p.Runner.TimeIsOver.Release()
            Await locking
            Assert.Equal(RemoteControlStatus.Done, p.Rig.AnswerOf("req-lock").Status)
        End Using
    End Function

    <Fact>
    Public Async Function Every_other_request_waits_for_its_turn_and_a_second_power_action_gets_a_countdown_of_its_own() As Task
        Using p As New PowerRig()
            Dim first As Task = p.Ask("device lock", "req-1")
            Await p.UntilStandingAsync()
            Dim twice As Task = p.Ask("device lock", "req-1")      ' the same request again while it waits
            Dim second As Task = p.Ask("device lock", "req-2")
            Dim status As Task = p.Ask("status", "req-3")
            Await Task.Delay(200)
            Assert.Empty(p.Rig.Channel.Sent())

            Assert.True(RemotePowerPending.Cancel(RemotePowerCancelReason.NoticeButton))
            Await Task.WhenAll(first, twice)
            Assert.Equal("power-cancelled", p.Rig.AnswerOf("req-1", 0).Reason)
            Assert.Equal("power-cancelled", p.Rig.AnswerOf("req-1", 1).Reason)

            Await p.UntilStandingAsync()
            p.Runner.TimeIsOver.Release()
            Await Task.WhenAll(second, status)
            Assert.Equal(RemoteControlStatus.Done, p.Rig.AnswerOf("req-2").Status)
            Assert.Equal(New String() {"device lock", "status"}, p.Runner.Ran.ToArray())
        End Using
    End Function

    <Theory>
    <InlineData("revoked")>
    <InlineData("class")>
    <InlineData("switch")>
    <InlineData("key")>
    Public Async Function R15a_A_permission_taken_back_during_the_wait_means_nothing_runs(how As String) As Task
        Using p As New PowerRig()
            Dim locking As Task = p.Ask("device lock", "req-lock")
            Await p.UntilStandingAsync()
            Select Case how
                Case "revoked" : p.Rig.Target.UpdateSettings(Function(s) s.WithoutController(RemoteControlTestKit.KitEntryId, CommandRig.ControllerId))
                Case "class" : p.Rig.Target.UpdateSettings(Function(s) s.WithController(RemoteControlTestKit.KitEntryId, s.Controller(RemoteControlTestKit.KitEntryId, CommandRig.ControllerId).WithClassLevel(RemoteControlRisk.DevicePower, RemoteControlGrantLevel.NoAccess, DirectCast(p.Rig.Ports.Catalogue, RemoteControlVerbCatalogue).Verbs())))
                Case "switch" : p.Rig.CommandSwitch.SetForTest(False)
                Case "key" : p.Rig.Channel.Distrust(CommandRig.ControllerId)
            End Select
            p.Runner.TimeIsOver.Release()
            Await locking
            Assert.Equal("not-permitted", p.Rig.AnswerOf("req-lock").Reason)
            Assert.Equal(12, p.Rig.AnswerOf("req-lock").ExitCode)
            Assert.Empty(p.Runner.Ran)
            Assert.Contains("outcome=refused/not-permitted", p.Rig.LogLines().Single())
        End Using
    End Function

    <Fact>
    Public Async Function R15c_What_follows_an_accepted_answer_begins_after_it_was_sent() As Task
        Using p As New PowerRig()
            p.Runner.AnswersAccepted = True
            p.Runner.TimeIsOver.Release()
            Await p.Ask("device lock", "req-lock")
            Assert.Equal(RemoteControlStatus.Accepted, p.Rig.AnswerOf("req-lock").Status)
            Assert.Equal(New String() {"device lock"}, p.Runner.Finished.ToArray())
        End Using
    End Function

End Class
#End If
