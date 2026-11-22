Option Strict On

Imports System.Threading
Imports System.Threading.Tasks
Imports FastMediaSorterCompanion.AppCommands

' FMSWIN-0373 P5 (REMOTE-CONTROL 0.6): the tray context as the host of the remote command runner (Core/RemoteCommandRunner.vb). A request from another
' device of the account is decided by the command target; what runs here is only its verb - through ExecuteAppCommandAsync, the executor the local
' command line uses, on the UI thread - and the quit that follows the answer. The registration is made before the device agent starts and ends with
' the context; the runner and the question window read the host at the moment of a request.
Partial Friend NotInheritable Class TrayContext
    Implements IRemoteCommandHost

    ''' <summary>The UI thread's context, captured once the first control exists (the menu); Nothing makes every remote verb answer not-running.</summary>
    Private _uiContext As SynchronizationContext

    Private Sub RegisterRemoteCommandHost()
        _uiContext = SynchronizationContext.Current
        RemoteCommandHosts.Register(Me)
    End Sub

    Private Sub UnregisterRemoteCommandHost()
        RemoteCommandHosts.Unregister(Me)
    End Sub

    Private Sub PostToUi(action As Action) Implements IRemoteCommandHost.PostToUi
        Dim context As SynchronizationContext = _uiContext
        If context Is Nothing OrElse _disposed Then Return
        context.Post(Sub(state As Object)
                         If _disposed Then Return
                         action.Invoke()
                     End Sub, Nothing)
    End Sub

    Private Function IsElevated() As Boolean Implements IRemoteCommandHost.IsElevated
        Return SingleInstanceProtocol.IsProcessElevated()
    End Function

    Private Function ExecuteRemoteAsync(request As CommandRequest, parsed As ParsedCommand) As Task(Of CommandResponse) Implements IRemoteCommandHost.ExecuteAsync
        Dim done As New TaskCompletionSource(Of CommandResponse)(TaskCreationOptions.RunContinuationsAsynchronously)
        Dim context As SynchronizationContext = _uiContext
        If context Is Nothing OrElse _disposed Then
            done.SetResult(CommandResponse.ForReason(request.RequestId, CommandReasons.NotRunning, String.Empty))
            Return done.Task
        End If
        context.Post(
            Async Sub(state As Object)
                Try
                    If _disposed Then
                        done.TrySetResult(CommandResponse.ForReason(request.RequestId, CommandReasons.NotRunning, String.Empty))
                    ElseIf AppCommandBusy() AndAlso Not ShareManagerCommandTable.IgnoresBusy(request.Command) Then
                        done.TrySetResult(CommandResponse.ForReason(request.RequestId, CommandReasons.Busy, String.Empty))
                    Else
                        done.TrySetResult(Await ExecuteAppCommandAsync(request, parsed))
                    End If
                Catch ex As Exception
                    AppFileLogger.LogException("Remote command", ex)
                    done.TrySetResult(CommandResponse.ForReason(request.RequestId, CommandReasons.OperationFailed, String.Empty))
                End Try
            End Sub, Nothing)
        Return done.Task
    End Function

    Private Sub ScheduleRemoteQuit() Implements IRemoteCommandHost.ScheduleQuit
        PostToUi(AddressOf ExitApplication)
    End Sub

End Class
