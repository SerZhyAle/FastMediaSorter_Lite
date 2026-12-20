Option Strict On

Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks
Imports FastMediaSorterCompanion.AppCommands

' FMSWIN-0373 P5 (REMOTE-CONTROL 0.6): the tray context as the host of the remote command runner (Core/RemoteCommandRunner.vb). A request from another
' device of the account is decided by the command target; what runs here is only its verb - through ExecuteAppCommandAsync, the executor the local
' command line uses, on the UI thread - and the quit that follows the answer. The registration is made before the device agent starts and ends with
' the context; the runner and the question window read the host at the moment of a request.
' FMSWIN-0625 (REMOTE-CONTROL 0.11 rules 19 to 22): the tray context also binds the device verbs' host - the Share Manager's own notice surface for
' `device notify` (never the Windows Action Center; the assumption of the ticket) and the rule 22 power guard, shared with the viewer.
Partial Friend NotInheritable Class TrayContext
    Implements IRemoteCommandHost
    Implements IRemoteShareAddHost

    ''' <summary>The UI thread's context, captured once the first control exists (the menu); Nothing makes every remote verb answer not-running.</summary>
    Private _uiContext As SynchronizationContext

    Private _deviceVerbHost As DeviceVerbHost

    Private Sub RegisterRemoteCommandHost()
        _uiContext = SynchronizationContext.Current
        RemoteCommandHosts.Register(Me)
        ' FMSWIN-0630: the received-files folder of `device screenshot` (rule 26), read at the moment the verb runs.
        ' FMSWIN-0758: bind the transient shutdown recovery guard so the Share Manager returns if closed on a vetoed restart.
        ' FMSWIN-0759: report autostart status and register Restart Manager (--tray) before an ARSO restart.
        _deviceVerbHost = New DeviceVerbHost(ProductNames.ShareManager, AddressOf PostToUi,
                                             New CompanionDeviceVerbSurface(), New RemotePowerGuard(AddressOf PostToUi),
                                             AddressOf DeviceVerbs.ReceivedFilesFolder,
                                             AddressOf ShutdownRecoveryGuard.Start,
                                             AddressOf AutostartManager.IsEnabled,
                                             Sub()
                                                 If AutostartManager.IsEnabled() Then DeviceVerbs.TryRegisterApplicationRestart(Program.TrayFlag)
                                             End Sub)
        DeviceVerbHosts.Register(_deviceVerbHost)
        ExchangeDeviceHost.NewCommandDevicesHandler = AddressOf OnNewCommandDevices
    End Sub

    Private Sub UnregisterRemoteCommandHost()
        ExchangeDeviceHost.NewCommandDevicesHandler = Nothing
        DeviceVerbHosts.Unregister(_deviceVerbHost)
        RemoteCommandHosts.Unregister(Me)
    End Sub

    Private Sub OnNewCommandDevices(devices As System.Collections.Generic.IReadOnlyList(Of ExternalControlController))
        If devices Is Nothing OrElse devices.Count = 0 Then Return
        PostToUi(
            Sub()
                Dim agent As ExchangeDeviceAgent = ExchangeDeviceHost.Current
                If agent Is Nothing OrElse _disposed Then Return
                For Each device As ExternalControlController In devices
                    If _disposed Then Return
                    Dim outcome As Sza.UiKit.Model.DialogOutcome = Sza.UiKit.Dialogs.KitDialogs.Show(
                        IntPtr.Zero, ExternalControlDialogs.NewDeviceJoinedQuestion(device.DeviceName))
                    Dim accepted As Boolean = outcome IsNot Nothing AndAlso String.Equals(outcome.AnswerId, "yes", StringComparison.Ordinal)
                    ExternalControlFirstSignIn.ApplyNewDeviceAnswer(accepted, AddressOf agent.UpdateCommandSettings, ExchangeDeviceAgent.CommandEntryId, device)
                Next
            End Sub)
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

    Private Function ExecuteShareAddAsync(request As CommandRequest, folder As String, publishThisFolder As Boolean,
                                        ct As CancellationToken) As Task(Of CommandResponse) Implements IRemoteShareAddHost.ExecuteShareAddAsync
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
                    Else
                        done.TrySetResult(Await ExecuteRemoteShareAddAsync(request, folder, publishThisFolder, ct))
                    End If
                Catch ex As Exception
                    AppFileLogger.LogException("Remote command: share add", ex)
                    done.TrySetResult(CommandResponse.ForReason(request.RequestId, CommandReasons.OperationFailed, String.Empty))
                End Try
            End Sub, Nothing)
        Return done.Task
    End Function

    Private Async Function ExecuteRemoteShareAddAsync(request As CommandRequest, folder As String, publishThisFolder As Boolean,
                                                      ct As CancellationToken) As Task(Of CommandResponse)
        Dim canonical As String = LaunchArguments.ResolveFolder(folder, If(request.WorkingDir, String.Empty))
        If canonical.Length = 0 Then
            Dim invalidResp As CommandResponse = CommandResponse.ForReason(request.RequestId, CommandReasons.BadArgument, ShareManagerCommandText.BadValue("folder"))
            invalidResp.RemoteMessage = RemoteShareAdd.InvalidFolderMessage
            Return invalidResp
        End If
        If ProtectedFolders.ForThisMachine().Covers(canonical) Then
            Dim protectedResp As CommandResponse = CommandResponse.ForReason(request.RequestId, CommandReasons.BadArgument, ShareManagerCommandText.ProtectedFolder())
            protectedResp.RemoteMessage = RemoteShareAdd.ProtectedFolderMessage
            Return protectedResp
        End If
        Dim exists As Boolean = Await Task.Run(Function() Directory.Exists(canonical), ct)
        If Not exists Then
            Dim missingResp As CommandResponse = CommandResponse.ForReason(request.RequestId, CommandReasons.TargetMissing, ShareManagerCommandText.FolderNotFound(canonical))
            missingResp.RemoteMessage = "The requested folder does not exist on this PC."
            Return missingResp
        End If
        If Not ServerFeatures.IsEnabled() OrElse Not WorkerProcess.IsAvailable() Then
            Dim unavailResp As CommandResponse = CommandResponse.ForReason(request.RequestId, CommandReasons.OperationFailed, ShareManagerCommandText.SharingUnavailable())
            unavailResp.RemoteMessage = "Folder sharing is not enabled on this PC."
            Return unavailResp
        End If

        Dim status As WorkerStatus = Await ShareController.GetStatusAsync()
        If status IsNot Nothing Then ShareServing.Current.LastStatus = status
        Dim alreadyServed As Boolean = ShareServing.FmsHostsOf(status).Any(Function(h) String.Equals(h, canonical, StringComparison.OrdinalIgnoreCase))
        If Not alreadyServed Then
            Dim cmd As New FolderCommands(Function(q) Task.FromResult(False))
            Dim added As FolderCommandResult = Await cmd.AddFromProposalAsync(canonical)
            If added Is Nothing OrElse Not added.Done OrElse
               (added.Outcome IsNot Nothing AndAlso
                (added.Outcome.Kind <> ServeOutcomeKind.Applied OrElse Not String.IsNullOrEmpty(added.Outcome.Refused))) Then
                Dim failResp As CommandResponse = CommandResponse.ForReason(request.RequestId, CommandReasons.OperationFailed, ShareManagerCommandText.Failed())
                failResp.RemoteMessage = "Could not share the folder on this PC."
                Return failResp
            End If
        End If

        Dim writable As Boolean = ShareRootParamsStore.GetFor(canonical).IsWritable()
        Dim agent As ExchangeDeviceAgent = ExchangeDeviceHost.Current
        Dim agentStatus As ExchangeDeviceStatus = If(agent Is Nothing, Nothing, agent.GetStatus())
        Dim accountConfigured As Boolean = agentStatus IsNot Nothing AndAlso agentStatus.Configured
        Dim publisher As ExchangePublisher = If(agent Is Nothing, Nothing, agent.Publisher)
        Dim pubSettings As ExchangePublishSettings = If(publisher IsNot Nothing, publisher.Settings, ExchangePublishSettings.CreateDefault())
        If publishThisFolder AndAlso accountConfigured Then pubSettings.AddPublishedFolder(canonical)
        Dim wantsPublish As Boolean = accountConfigured AndAlso (pubSettings.PublishShares() OrElse pubSettings.IsFolderPublished(canonical))
        Dim snapshot As ExchangePublishSnapshot = ExchangePublishSnapshot.Empty
        If publisher IsNot Nothing Then
            If wantsPublish Then Await publisher.ApplyNowAsync(ct)
            snapshot = publisher.Snapshot
        End If

        Dim row As ExchangePublishRow = Nothing
        Dim roots As IReadOnlyList(Of ShareFolder) = ShareServing.Current.LastStatus?.Roots
        If roots IsNot Nothing Then
            Dim cleanedCanonical As String = FolderPaths.Clean(canonical)
            Dim root As ShareFolder = roots.FirstOrDefault(
                Function(r) r IsNot Nothing AndAlso r.IsFmsOwned AndAlso String.Equals(FolderPaths.Clean(If(r.hostPath, "")), cleanedCanonical, StringComparison.OrdinalIgnoreCase))
            If root IsNot Nothing AndAlso Not String.IsNullOrEmpty(root.name) Then
                row = snapshot.RowFor(root.name)
            End If
        End If
        Dim published As Boolean = row IsNot Nothing AndAlso row.State = ExchangePublishState.Published
        Dim agentState As ExchangeAgentState = If(agentStatus IsNot Nothing, agentStatus.State, ExchangeAgentState.Stopped)
        Return RemoteShareAdd.BuildAnswer(request.RequestId, canonical, writable, accountConfigured, wantsPublish,
                                          published, snapshot.Block, agentState, row)
    End Function

End Class

''' <summary>FMSWIN-0625: the Share Manager's side of the device verbs' host - `device notify` in its own kit notice surface,
''' `device ring` as the audible chime. Never the Windows Action Center (the assumption of the ticket).</summary>
Friend NotInheritable Class CompanionDeviceVerbSurface
    Implements IDeviceVerbSurface

    Public Sub Notify(title As String, text As String, sound As Boolean) Implements IDeviceVerbSurface.Notify
        Dim joined As String = title
        If Not String.IsNullOrEmpty(text) Then joined &= Environment.NewLine & text
        KitWindows.EnsureApp()
        Sza.UiKit.Dialogs.KitNotices.Show(New Sza.UiKit.Model.NoticeSpec("device-notify", Sza.UiKit.Model.NoticeKind.Toast,
                                                                         Function() joined) With {.Timeout = TimeSpan.FromSeconds(10)})
        If sound Then System.Media.SystemSounds.Asterisk.Play()
    End Sub

    Public Sub Ring(seconds As Integer, stopIt As Boolean) Implements IDeviceVerbSurface.Ring
        DeviceChime.StopAll()
        If stopIt Then Return
        DeviceChime.Play(TimeSpan.FromSeconds(seconds))
    End Sub

End Class
