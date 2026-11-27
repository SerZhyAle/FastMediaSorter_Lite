Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Threading
Imports System.Threading.Tasks

''' <summary>The port, the connection cap and the LAN-only switch as they are in force (ticket FMSWIN-0401, slice 12-A2;
''' structure/sm-settings 8.3.1). The caller holds the one it showed and passes it to <see cref="NetworkPolicyApply.RunAsync"/>.</summary>
Friend NotInheritable Class NetworkPolicyBaseline

    ''' <summary>The port the worker serves on or will bind next, or 0 when none was ever handed out.</summary>
    Friend ReadOnly Property PortInForce As Integer
    ''' <summary>What the port field shows: <see cref="PortInForce"/>, else the suggestion.</summary>
    Friend ReadOnly Property ShownPort As Integer
    Friend ReadOnly Property MaxConnections As Integer
    Friend ReadOnly Property LanOnly As Boolean

    Friend Sub New(portInForce As Integer, shownPort As Integer, maxConnections As Integer, lanOnly As Boolean)
        Me.PortInForce = portInForce
        Me.ShownPort = shownPort
        Me.MaxConnections = maxConnections
        Me.LanOnly = lanOnly
    End Sub

    ''' <summary>Reads the baseline from the worker status and the stored settings (<c>ShareSettings.Load</c>).</summary>
    Friend Shared Function Read(status As WorkerStatus) As NetworkPolicyBaseline
        Dim shown As Integer = ShareController.EffectivePort(status)
        Dim inForce As Integer = shown
        If shown < ShareSettings.MinFixedPort OrElse shown > ShareSettings.MaxFixedPort Then
            shown = ShareSettings.SuggestedFixedPort
            inForce = 0
        End If
        Dim s As New ShareSettings()
        s.Load()
        Return New NetworkPolicyBaseline(inForce, shown, s.MaxConnections, s.LanOnly)
    End Function

End Class

''' <summary>What the person asks for: the three values of the network policy.</summary>
Friend NotInheritable Class NetworkPolicyDraft
    Friend Property Port As Integer
    Friend Property MaxConnections As Integer
    Friend Property LanOnly As Boolean
End Class

Friend Enum NetworkApplyResult
    Applied
    Declined
    SaveFailed
    PushRefused
    NotServed
End Enum

Friend NotInheritable Class NetworkApplyOutcome
    Friend ReadOnly Property Result As NetworkApplyResult
    ''' <summary>The last worker status the run read (the status passed in when it read none).</summary>
    Friend ReadOnly Property Status As WorkerStatus

    Friend Sub New(result As NetworkApplyResult, status As WorkerStatus)
        Me.Result = result
        Me.Status = status
    End Sub
End Class

''' <summary>The two questions the apply may ask; the window answers them with its own boxes.</summary>
Friend Interface INetworkPolicyQuestions
    ''' <summary>Changing a port that phones are paired to (D1 network-port).</summary>
    Function ConfirmPortChangeAsync(oldPort As Integer, newPort As Integer, serviceHost As Boolean) As Task(Of Boolean)
    ''' <summary>Turning LAN-only on while a share is live (D1 network-lan-only).</summary>
    Function ConfirmLanOnlyAsync() As Task(Of Boolean)
End Interface

''' <summary>Saves the network policy, pushes it to the worker and waits for the new port (structure/sm-settings 8.3.2).
''' No control, no dialog: the questions come in through <see cref="INetworkPolicyQuestions"/>.</summary>
Friend Module NetworkPolicyApply

    Friend Function LiveServerRunning(status As WorkerStatus) As Boolean
        Return status IsNot Nothing AndAlso status.Running
    End Function

    ''' <summary>Runs steps (1)-(7): validate, ask about the port, ask about LAN-only, save, push, wait for the port, accept.
    ''' A cancelled <paramref name="ct"/> ends a wait with <see cref="OperationCanceledException"/>.</summary>
    Friend Function RunAsync(draft As NetworkPolicyDraft, baseline As NetworkPolicyBaseline, status As WorkerStatus,
                             questions As INetworkPolicyQuestions, ct As CancellationToken) As Task(Of NetworkApplyOutcome)
        Return RunAsync(draft, baseline, status, questions, ct, Function() ShareController.PushNetworkPolicyAsync())
    End Function

    ''' <summary>The same run with the push given by the caller - the seam a test uses so that no worker pipe is touched.</summary>
    Friend Async Function RunAsync(draft As NetworkPolicyDraft, baseline As NetworkPolicyBaseline, status As WorkerStatus,
                                   questions As INetworkPolicyQuestions, ct As CancellationToken,
                                   push As Func(Of Task(Of WorkerResponse))) As Task(Of NetworkApplyOutcome)
        Dim poll As New Poll(status)

        ' (1) validate: the rows' ranges are the validation, the clamps are the second line at the write.
        Dim portChanged As Boolean = draft.Port <> baseline.ShownPort

        ' (2) the port question: asked when a port was in force and the draft differs from it.
        If baseline.PortInForce > 0 AndAlso draft.Port <> baseline.PortInForce Then
            Dim serviceHost As Boolean = (ServerFeatures.HostMode() = ServerFeatures.ServerHostMode.SystemService)
            If Not Await questions.ConfirmPortChangeAsync(baseline.PortInForce, draft.Port, serviceHost) Then
                Return New NetworkApplyOutcome(NetworkApplyResult.Declined, poll.Last)
            End If
        End If

        ' (3) the LAN-only question: asked when the draft turns it ON while a share is live.
        If draft.LanOnly AndAlso Not baseline.LanOnly AndAlso LiveServerRunning(status) Then
            If Not Await questions.ConfirmLanOnlyAsync() Then
                Return New NetworkApplyOutcome(NetworkApplyResult.Declined, poll.Last)
            End If
        End If

        ' (4) save: one reload, the values, one write (never a stale full-object write). The port is written only
        ' when it changed - a run for the cap or the switch must not store a number typed but not applied.
        Try
            Dim s As New ShareSettings()
            s.Load()
            If portChanged Then s.ListenPort = ShareSettings.ClampPort(draft.Port)
            s.MaxConnections = ShareSettings.ClampConnections(draft.MaxConnections)
            s.LanOnly = draft.LanOnly
            s.Save()
        Catch ex As Exception
            AppFileLogger.LogException("Share settings: saving port", ex)
            Return New NetworkApplyOutcome(NetworkApplyResult.SaveFailed, poll.Last)
        End Try
        SettingsChangedNotice.Raise()

        ' (5) push: unasked, except that a change of the port alone goes out only to a live server.
        Dim onlyPort As Boolean = portChanged AndAlso draft.MaxConnections = baseline.MaxConnections AndAlso draft.LanOnly = baseline.LanOnly
        Dim live As Boolean = ServerFeatures.IsEnabled() AndAlso LiveServerRunning(status)
        If Not onlyPort OrElse live Then
            Dim reply As WorkerResponse = Nothing
            Try
                reply = Await push()
            Catch ex As Exception
                AppFileLogger.LogException("Share settings: pushing network policy", ex)
                Return New NetworkApplyOutcome(NetworkApplyResult.PushRefused, poll.Last)
            End Try
            If reply Is Nothing Then Return New NetworkApplyOutcome(NetworkApplyResult.PushRefused, poll.Last)
            If Not reply.Ok Then
                SettingsChangedNotice.Raise()
                Return New NetworkApplyOutcome(NetworkApplyResult.PushRefused, poll.Last)
            End If

            ' (6) wait for the port: a changed port on a live server, the service host gets its restart ladder.
            If portChanged AndAlso live Then
                If ServerFeatures.HostMode() = ServerFeatures.ServerHostMode.SystemService Then
                    Await EnsurePortServedAsync(draft.Port, poll, ct)
                Else
                    Await WaitForServedPortAsync(draft.Port, TimeSpan.FromSeconds(5), poll, ct)
                End If
            End If
            SettingsChangedNotice.Raise()
        End If

        ' (7) accept: a port that is not the one served, or a warning that stands, is not an applied port.
        If portChanged Then
            Dim last As WorkerStatus = poll.Last
            If last IsNot Nothing AndAlso last.Running AndAlso last.ListenPort <> draft.Port Then
                Return New NetworkApplyOutcome(NetworkApplyResult.NotServed, last)
            End If
            If LiveServerRunning(last) AndAlso ShareController.PortWarning(last).Length > 0 Then
                Return New NetworkApplyOutcome(NetworkApplyResult.NotServed, last)
            End If
        End If
        Return New NetworkApplyOutcome(NetworkApplyResult.Applied, poll.Last)
    End Function

    ''' <summary>The last status a poll read; an async function cannot take it by reference.</summary>
    Private NotInheritable Class Poll
        Friend Last As WorkerStatus
        Friend Sub New(initial As WorkerStatus)
            Last = initial
        End Sub
    End Class

    ''' <summary>Makes the new port the one being served, without a second step the user has to know
    ''' about. The worker is asked to rebind by the policy push; when it has not come up on the number
    ''' within 10 s, the Windows service is restarted - without UAC where the install granted the
    ''' management user that right, otherwise through the one elevated helper. The verdict is read back
    ''' from the worker each time, never assumed. Only the service host needs this: a user-session
    ''' worker is restarted by the push itself.</summary>
    Private Async Function EnsurePortServedAsync(newPort As Integer, poll As Poll, ct As CancellationToken) As Task
        If ServerFeatures.HostMode() <> ServerFeatures.ServerHostMode.SystemService Then Return
        If Await WaitForServedPortAsync(newPort, TimeSpan.FromSeconds(10), poll, ct) Then
            AppFileLogger.WriteLine("Share settings: port " & newPort.ToString() & " is served")
            Return
        End If
        AppFileLogger.WriteLine("Share settings: port " & newPort.ToString() & " not served after the push - restarting the service")
        ' The sc.exe calls and the UAC wait both block, so they run off the UI thread.
        Dim restarted As Boolean? = Await Task.Run(Function() ServiceControl.TryRestartWithoutElevation(TimeSpan.FromSeconds(30)))
        If restarted.HasValue AndAlso Not restarted.Value Then
            ' No grant on this install (or the service refused): the elevated helper, one UAC prompt.
            Dim outcome As ManageResult = Await Task.Run(Function() ServiceControl.Manage(ManageAction.RestartService))
            If outcome <> ManageResult.Succeeded Then
                AppFileLogger.WriteLine("Share settings: service restart did not happen (" & outcome.ToString() & ")")
            End If
        End If
        If Await WaitForServedPortAsync(newPort, TimeSpan.FromSeconds(20), poll, ct) Then
            AppFileLogger.WriteLine("Share settings: port " & newPort.ToString() & " is served after the restart")
        Else
            AppFileLogger.WriteLine("Share settings: port " & newPort.ToString() & " still not served after the restart")
        End If
    End Function

    ''' <summary>Polls the worker until it reports Running on <paramref name="port"/>, or the time runs out.
    ''' Every poll refreshes the status the port note reads, so the note tells the same story.</summary>
    Private Async Function WaitForServedPortAsync(port As Integer, within As TimeSpan, poll As Poll, ct As CancellationToken) As Task(Of Boolean)
        Dim deadline As DateTime = DateTime.UtcNow.Add(within)
        Do
            Try
                poll.Last = Await ShareController.GetStatusAsync()
            Catch ex As Exception
                AppFileLogger.LogException("Share settings: read the status", ex)
            End Try
            If poll.Last IsNot Nothing AndAlso poll.Last.Running AndAlso poll.Last.ListenPort = port Then Return True
            If DateTime.UtcNow >= deadline Then Return False
            Await Task.Delay(500, ct)
        Loop
    End Function

End Module
