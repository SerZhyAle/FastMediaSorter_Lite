Option Strict On

Imports System.Collections.Generic
Imports System.Runtime.InteropServices
Imports System.Windows.Forms
Imports FastMediaSorterCompanion.AppCommands

' The running manager's side of APP-COMMANDS (ticket L0316; rules 7, 10, 12, 13, 16): a request arrives as WM_COPYDATA with
' the "FMSC" tag, is answered 1 at once (taken - see TrayContext.MessageWindow), decided here by the SAME strict parser a
' cold start uses, run on the UI thread, and answered by writing the response line into the reply file the request names -
' only ever inside the user's own %TEMP% reply folder of this program.
'
' Every verb that opens or does something the frozen spellings already did goes the way those spellings go (the same marker,
' the same landing), so a verb and its old alias can never drift apart; what is new here is only the decision before it and
' the answer after it. A verb that opens a window answers once the window is there: a command that started the manager must
' not answer before the person can see what it asked for (APP-COMMANDS 0.4).
Partial Friend NotInheritable Class TrayContext

    ''' <summary>The last sharing state the tray learnt (<see cref="RefreshTrayState"/>); what "status" reports as <c>sharing</c>.</summary>
    Private _sharingNow As Boolean

    ''' <summary>Busy (rule 10): the manager is closing, a WinForms modal form is open, a WPF modal
    ''' dialog/window is active on the UI thread (including ownerless <c>KitDialogs</c> / <c>ManagerBox</c>
    ''' dialogs such as folder proposals), or a visible window's native handle is disabled by a modal
    ''' child (such as a Win32 file/folder picker). A modeless window does not make the manager busy.</summary>
    Private Function AppCommandBusy() As Boolean
        If _disposed Then Return True
        For Each f As Form In Application.OpenForms
            If Not f.IsDisposed AndAlso (f.Modal OrElse (f.IsHandleCreated AndAlso Not IsWindowEnabled(f.Handle))) Then Return True
        Next
        Return IsWpfModalBusy()
    End Function

    ''' <summary>Checks WPF modal state on the UI thread: <see cref="System.Windows.Interop.ComponentDispatcher.IsThreadModal"/>
    ''' detects every <c>Window.ShowDialog()</c> (owned and ownerless, including <c>KitDialogs.Show</c>,
    ''' <c>KitDialogs.ShowAsync</c>, <c>ManagerBox</c> and <c>KitApp.OpenModal</c>), while the disabled-HWND sweep
    ''' catches native Win32 modal dialogs (e.g. <c>OpenFileDialog</c>) owned by a visible WPF window.</summary>
    Friend Shared Function IsWpfModalBusy() As Boolean
        Return IsWpfModalBusy(
            Function() System.Windows.Interop.ComponentDispatcher.IsThreadModal,
            AddressOf EnumerateVisibleWpfWindowHandles,
            AddressOf IsWindowEnabled)
    End Function

    Friend Shared Function IsWpfModalBusy(isThreadModal As Func(Of Boolean),
                                          visibleWindowHandles As Func(Of IEnumerable(Of IntPtr)),
                                          isHandleEnabled As Func(Of IntPtr, Boolean)) As Boolean
        If isThreadModal IsNot Nothing AndAlso isThreadModal.Invoke() Then Return True
        If visibleWindowHandles Is Nothing OrElse isHandleEnabled Is Nothing Then Return False
        Dim windowHandles As IEnumerable(Of IntPtr) = visibleWindowHandles.Invoke()
        If windowHandles Is Nothing Then Return False
        For Each hwnd As IntPtr In windowHandles
            If hwnd <> IntPtr.Zero AndAlso Not isHandleEnabled.Invoke(hwnd) Then Return True
        Next
        Return False
    End Function

    Private Shared Function EnumerateVisibleWpfWindowHandles() As IEnumerable(Of IntPtr)
        Dim wpfApp As System.Windows.Application = System.Windows.Application.Current
        If wpfApp Is Nothing OrElse Not wpfApp.Dispatcher.CheckAccess() Then Return Array.Empty(Of IntPtr)()
        Dim result As New List(Of IntPtr)()
        For Each obj As Object In wpfApp.Windows
            Dim w As System.Windows.Window = TryCast(obj, System.Windows.Window)
            If w Is Nothing OrElse Not w.Dispatcher.CheckAccess() OrElse Not w.IsVisible Then Continue For
            Dim hwnd As IntPtr = New System.Windows.Interop.WindowInteropHelper(w).Handle
            If hwnd <> IntPtr.Zero Then result.Add(hwnd)
        Next
        Return result
    End Function

    <DllImport("user32.dll", ExactSpelling:=True)>
    Private Shared Function IsWindowEnabled(hWnd As IntPtr) As <MarshalAs(UnmanagedType.Bool)> Boolean
    End Function

    Private Async Sub RunAppCommand(request As CommandRequest)
        If _disposed Then Return
        Dim response As CommandResponse
        Try
            Dim manifest As CommandManifest = ShareManagerCommandTable.Build()
            Dim busy As Boolean = AppCommandBusy() AndAlso Not ShareManagerCommandTable.IgnoresBusy(request.Command)
            Dim decision As DispatchDecision = CommandDispatch.Decide(request, manifest, AppCommandsSetting.IsAllowed(),
                                                                      busy, SingleInstanceProtocol.IsProcessElevated())
            If decision.RefusalReason IsNot Nothing Then
                Dim message As String = If(decision.Refusal IsNot Nothing, ShareManagerCommandText.ForRefusal(decision.Refusal),
                                           ShareManagerCommandText.ForReason(decision.RefusalReason))
                response = CommandResponse.ForReason(request.RequestId, decision.RefusalReason, message)
            Else
                response = Await ExecuteAppCommandAsync(request, decision.Parsed)
            End If
        Catch ex As Exception
            AppFileLogger.LogException("App command", ex)
            response = CommandResponse.ForReason(request.RequestId, CommandReasons.OperationFailed,
                                                 ShareManagerCommandText.ForReason(CommandReasons.OperationFailed))
        End Try

        If String.IsNullOrEmpty(response.Command) AndAlso request IsNot Nothing Then response.Command = request.Command
        AppFileLogger.WriteLine(CommandDispatch.DescribeForLog(request, response))
        Try
            CommandFiles.WriteWholeText(request.ReplyPath,
                response.ToBoundedLine(ShareManagerCommandText.ForReason(CommandReasons.ResponseTooLarge)) & ControlChars.Lf)
        Catch ex As Exception
            AppFileLogger.LogException("App command: writing the reply", ex)
        End Try
        If DeviceVerbRows.IsDeviceVerb(request.Command) Then DeviceVerbs.AfterAnswer()
        ' The answer is on disk before the manager goes: the sender is waiting for it.
        If String.Equals(request.Command, "quit", StringComparison.Ordinal) AndAlso response.ExitCode = CommandExit.Done Then
            StopLiveThenExit()
        End If
    End Sub

    Private Async Function ExecuteAppCommandAsync(request As CommandRequest, parsed As ParsedCommand) As Task(Of CommandResponse)
        Dim badToken As String = Nothing
        Dim target As String = LaunchArguments.TargetOf(parsed, request.WorkingDir, badToken)
        If badToken IsNot Nothing Then
            Return CommandResponse.ForReason(request.RequestId, CommandReasons.BadArgument, ShareManagerCommandText.BadValue(badToken))
        End If
        Dim unavailable As CommandResponse = ShareManagerScheduleCli.CheckInstalled(request.RequestId, parsed)
        If unavailable IsNot Nothing Then Return unavailable
        Select Case parsed.Spec.Name
            Case "status"
                ' FMSWIN-1158: why sharing is off - the kind and the port, never the error text (status is class safe).
                Dim failure As ShareManagerObserve.StartFailure = If(_sharingNow, ShareManagerObserve.StartFailureOf(Nothing),
                                                                     Await ShareManagerObserve.ReadStartFailureAsync())
                Return ShareManagerCommandTable.BuildStatusResponse(
                    request.RequestId,
                    Application.ProductVersion,
                    Environment.ProcessId,
                    IO.Path.GetFileName(If(Environment.ProcessPath, ShareManagerCommandTable.ExeName)),
                    AppCommandBusy(),
                    WorkerProcess.IsAvailable(),
                    _sharingNow,
                    failure.Kind,
                    failure.Port,
                    AppCommandsSetting.IsAllowed(),
                    ShareManagerObserve.IsRemoteListeningEffective(),
                    ShareManagerCommandText.Ready(Application.ProductVersion),
                    ShareManagerCommandText.ForReason(CommandReasons.Busy))

            Case "show"
                Dim page As String = parsed.Value("page")
                If Not String.IsNullOrEmpty(page) Then
                    Dim pageReq As New LandingRequest(LandingIntent.Page, LandingSource.Verb) With {.PageId = page}
                    If NeedsWorkerStatusForLanding(pageReq) AndAlso ManagerSnapshotService.Instance.LastWorkerStatus Is Nothing Then
                        Await ManagerSnapshotService.Instance.EnsureWorkerStatusAsync(Threading.CancellationToken.None)
                    End If
                    Dim landing As Landing = ShareLanding.Resolve(pageReq, LandingFactsNow())
                    If landing.Window = LandingWindow.None Then
                        Dim refusalText As String = If(landing.Answer = LandingAnswer.NotInstalled,
                                                       Localization.T("Компонент недоступен. Проверьте установку приложения."),
                                                       Localization.T("Эта страница сейчас недоступна."))
                        Return CommandResponse.ForReason(request.RequestId, CommandReasons.TargetMissing, refusalText)
                    End If
                    ApplyLanding(landing)
                    Return CommandResponse.Done(request.RequestId, ShareManagerCommandText.WindowShown())
                End If
                Await LandMarkerAsync(Program.ShowWindowCommand)
                Return CommandResponse.Done(request.RequestId, ShareManagerCommandText.WindowShown())

            Case "start"
                ' The startup option decides, exactly as for a launch with nothing attached; --silent shows nothing at all.
                If Not parsed.Flag("silent") Then OnPayloadReceived(CompanionCommand.Parse(Program.PlainStartCommand))
                Return CommandResponse.Done(request.RequestId, ShareManagerCommandText.Ready(Application.ProductVersion))

            Case "quit"
                Dim stopSharing As Boolean = parsed.Flag("stop-sharing")
                Dim runningBefore As Boolean = Await IsWorkerServingNowAsync()
                Dim sharingStopped As Boolean = False
                Dim foldersOpen As Boolean = runningBefore
                If stopSharing AndAlso runningBefore Then
                    sharingStopped = Await StopSharingForExitAsync()
                    foldersOpen = Not sharingStopped
                End If
                Dim quitData As New JsonObject()
                quitData.Add("foldersOpen", foldersOpen)
                quitData.Add("sharingStopped", sharingStopped)
                Return CommandResponse.Done(request.RequestId, ShareManagerCommandText.Closed(foldersOpen), quitData)

            Case "share add"
                Return OfferFolder(request, target)

            Case "share remove"
                Return Await ShareManagerObserve.ShareRemoveResponseAsync(request.RequestId, If(parsed.Positionals.Count > 0, parsed.Positionals(0), String.Empty))

            Case "broadcast list"
                Return Await ShareManagerObserve.BroadcastListResponseAsync(request.RequestId)

            Case "broadcast stop"
                Return Await ShareManagerObserve.BroadcastStopResponseAsync(request.RequestId, If(parsed.Positionals.Count > 0, parsed.Positionals(0), String.Empty))

            Case "resource add"
                Await LandMarkerAsync(If(parsed.Flag("camera"), Program.AddResourceCameraCommand, Program.AddResourceCommand))
                Return CommandResponse.Done(request.RequestId, ShareManagerCommandText.WindowShown())

            Case "schedule open"
                Await LandMarkerAsync(CompanionCommand.ScheduleCommandPrefix & target)
                Return CommandResponse.Done(request.RequestId, ShareManagerCommandText.WindowShown())

            Case "broadcast open"
                Dim bcReq As LandingRequest = If(target.Length > 0,
                    New LandingRequest(LandingIntent.BroadcastPath, LandingSource.Verb) With {.Path = target},
                    New LandingRequest(LandingIntent.Broadcasts, LandingSource.Verb))
                If ManagerSnapshotService.Instance.LastWorkerStatus Is Nothing Then
                    Await ManagerSnapshotService.Instance.EnsureWorkerStatusAsync(Threading.CancellationToken.None)
                End If
                ApplyLanding(ShareLanding.Resolve(bcReq, LandingFactsNow()))
                Return CommandResponse.Done(request.RequestId, ShareManagerCommandText.WindowShown())

            Case "clipboard send", "clipboard get"
                Dim result As ClipboardRunResult = Await _clipboard.RunAsync(String.Equals(parsed.Spec.Name, "clipboard send", StringComparison.Ordinal))
                Dim outcome As ShareManagerClipboardOutcome = ShareManagerClipboardOutcome.Of(result, _clipboard.LastBytes)
                Return outcome.ToResponse(request.RequestId, outcome.Text)

            Case "share list"
                Return Await ShareManagerObserve.ShareListResponseAsync(request.RequestId)

            Case "disk list"
                Return Await ShareManagerObserve.DiskListResponseAsync(request.RequestId)

            Case "schedule list"
                Return ShareManagerObserve.ScheduleListResponse(request.RequestId)

            Case "file received-folder"
                Return ShareManagerObserve.ReceivedFolderResponse(request.RequestId)

            Case "schedule add"
                Return ShareManagerScheduleCli.ScheduleAdd(ScheduledHost.Engine, parsed, request.WorkingDir, request.RequestId)

            Case "schedule remove"
                Return ShareManagerScheduleCli.ScheduleRemove(ScheduledHost.Engine, parsed, request.RequestId)

            Case "schedule run"
                Return Await ShareManagerScheduleCli.ScheduleRunAsync(ScheduledHost.Engine, parsed, request.RequestId)

            Case "schedule history"
                Return ShareManagerScheduleCli.ScheduleHistoryResponse(request.RequestId, parsed)

            Case ShareManagerRemoteScheduleCli.PlacesVerb, ShareManagerRemoteScheduleCli.ListVerb,
                 ShareManagerRemoteScheduleCli.SaveVerb, ShareManagerRemoteScheduleCli.DeleteVerb,
                 ShareManagerRemoteScheduleCli.RunVerb, ShareManagerRemoteScheduleCli.HistoryVerb
                Return Await ShareManagerRemoteScheduleCli.ExecuteAsync(parsed, request.WorkingDir, request.RequestId,
                                                                        ExchangeDeviceHost.Current, Threading.CancellationToken.None)

            Case "exchange status"
                Return ShareManagerObserve.ExchangeStatusResponse(request.RequestId, _proposals.OutstandingCount)

            Case ShareManagerAccountCli.SignInVerb, ShareManagerAccountCli.SignOutVerb
                ' FMSWIN-0746: the agent is the one the sign-in window uses, created at the first sign-in. Another program
                ' changed the account, so the person is told.
                Dim agent As ExchangeDeviceAgent = ExchangeDeviceHost.GetOrCreate()
                Dim answer As CommandResponse = Await If(String.Equals(parsed.Spec.Name, ShareManagerAccountCli.SignInVerb, StringComparison.Ordinal),
                    ShareManagerAccountCli.SignInAsync(agent, parsed, request.WorkingDir, request.RequestId),
                    ShareManagerAccountCli.SignOutAsync(agent, parsed, request.RequestId))
                Dim accountNotice As String = ShareManagerAccountCli.NoticeOf(answer, agent?.GetStatus())
                If accountNotice.Length > 0 AndAlso Not _disposed Then ShowTrayNotice(accountNotice)
                If ShareManagerAccountCli.ShouldRefreshShell(answer) AndAlso Not _disposed Then Await RefreshOpenShellAfterAccountChangeAsync()
                Return answer

            Case ShareManagerAccountCli.DevicesVerb, ShareManagerAccountCli.DeviceRemoveVerb,
                 ShareManagerAccountCli.PasswordChangeVerb, ShareManagerAccountCli.AccountDeleteVerb,
                 ShareManagerAccountCli.PairingCodeVerb
                ' FMSWIN-0753: read or act on the running agent without creating one when none is configured.
                Dim offered As Boolean = ExchangeFeatures.IsEnabled()
                Dim currentAgent As ExchangeDeviceAgent = ExchangeDeviceHost.Current
                Dim configuredOnDisk As Boolean = offered AndAlso ExchangeAccountStore.CreateDefault().IsConfigured()
                Dim accountAnswer As CommandResponse
                Select Case parsed.Spec.Name
                    Case ShareManagerAccountCli.DevicesVerb
                        accountAnswer = ShareManagerAccountCli.Devices(currentAgent, request.RequestId, offered, configuredOnDisk)
                    Case ShareManagerAccountCli.DeviceRemoveVerb
                        accountAnswer = Await ShareManagerAccountCli.DeviceRemoveAsync(currentAgent, parsed, request.RequestId, offered, configuredOnDisk)
                    Case ShareManagerAccountCli.PasswordChangeVerb
                        accountAnswer = Await ShareManagerAccountCli.PasswordChangeAsync(currentAgent, parsed, request.WorkingDir, request.RequestId, offered, configuredOnDisk)
                    Case ShareManagerAccountCli.AccountDeleteVerb
                        accountAnswer = Await ShareManagerAccountCli.AccountDeleteAsync(currentAgent, parsed, request.WorkingDir, request.RequestId, offered, configuredOnDisk)
                    Case Else
                        accountAnswer = Await ShareManagerAccountCli.PairingCodeAsync(currentAgent, parsed, request.WorkingDir, request.RequestId, offered, configuredOnDisk)
                End Select
                Dim accountNotice As String = ShareManagerAccountCli.NoticeOf(accountAnswer, currentAgent?.GetStatus())
                If accountNotice.Length > 0 AndAlso Not _disposed Then ShowTrayNotice(accountNotice)
                If ShareManagerAccountCli.ShouldRefreshShell(accountAnswer) AndAlso Not _disposed Then Await RefreshOpenShellAfterAccountChangeAsync()
                Return accountAnswer

            Case ShareManagerAccountCli.LinkVerb
                ' FMSWIN-1320 (REMOTE-CONTROL 0.29 rule 36, P24): local-only link create (--out) or join (--from).
                Dim linkOffered As Boolean = ExchangeFeatures.IsEnabled()
                Dim linkAgent As ExchangeDeviceAgent = If(parsed.Has("from"), ExchangeDeviceHost.GetOrCreate(), ExchangeDeviceHost.Current)
                Dim linkConfigured As Boolean = linkOffered AndAlso ExchangeAccountStore.CreateDefault().IsConfigured()
                Dim linkAnswer As CommandResponse = Await ShareManagerAccountCli.LinkAsync(
                    linkAgent, parsed, request.WorkingDir, request.RequestId, ExchangeAccessModes.ShareManager, linkOffered, linkConfigured)
                Dim linkNotice As String = ShareManagerAccountCli.NoticeOf(linkAnswer, linkAgent?.GetStatus())
                If linkNotice.Length > 0 AndAlso Not _disposed Then ShowTrayNotice(linkNotice)
                If ShareManagerAccountCli.ShouldRefreshShell(linkAnswer) AndAlso Not _disposed Then Await RefreshOpenShellAfterAccountChangeAsync()
                Return linkAnswer

            Case ShareManagerAccountCli.ModeVerb
                ' FMSWIN-1320 (REMOTE-CONTROL 0.29 rule 36, P24): local-only target mode switch with notice + T5 person log.
                Dim modeAnswer As CommandResponse = ShareManagerAccountCli.Mode(parsed, request.RequestId, ExchangeAccessModes.ShareManager)
                If ShareManagerSetupCli.Changed(modeAnswer) Then
                    Try
                        Dim personLog As New ExchangeCommandLogFile(ExchangeCredentialStore.CreateDefault().FolderPath)
                        personLog.Append(ShareManagerSetupCli.PersonLogLine(parsed, request.CallerPid, Environment.MachineName, DateTimeOffset.Now))
                    Catch ex As Exception When TypeOf ex Is IO.IOException OrElse TypeOf ex Is UnauthorizedAccessException
                        AppFileLogger.LogException("App command: the person's log", ex)
                    End Try
                    If Not _disposed Then ShowTrayNotice(modeAnswer.Message)
                    If ShareManagerAccountCli.ShouldRefreshShell(modeAnswer) AndAlso Not _disposed Then Await RefreshOpenShellAfterAccountChangeAsync()
                End If
                Return modeAnswer

            Case ShareManagerFileCli.SendVerb, ShareManagerFileCli.QueueVerb, ShareManagerFileCli.CancelVerb
                Return Await ShareManagerFileCli.ExecuteAsync(parsed, request.WorkingDir, request.RequestId,
                                                              ExchangeDeviceHost.Current, Threading.CancellationToken.None)
            Case ShareManagerAskCli.AskVerb, ShareManagerAskCli.CancelVerb
                Return Await ShareManagerAskCli.ExecuteAsync(parsed, request.WorkingDir, request.RequestId)

            Case ShareManagerSetupCli.AllowVerb, ShareManagerSetupCli.ListenVerb, ShareManagerSetupCli.GrantVerb,
                 ShareManagerSetupCli.RevokeVerb, ShareManagerSetupCli.TicketReceiveVerb, ShareManagerSetupCli.StatusVerb,
                 ShareManagerSetupSwitchesCli.ServerFeaturesVerb, ShareManagerSetupSwitchesCli.LanOnlyVerb, ShareManagerSetupSwitchesCli.LanViewersVerb
                ' FMSWIN-0747 / FMSWIN-0754: the agent is only read, never created, except when Google Drive is signed in without an agent yet.
                If ExchangeDeviceHost.Current Is Nothing AndAlso DriveChannelHosts.IsSignedInNow() Then
                    ExchangeDeviceHost.DriveSignInChanged()
                End If
                Dim setupAnswer As CommandResponse = Await ShareManagerSetupCli.RunAsync(parsed, request.RequestId, ExchangeDeviceHost.Current,
                                                                                        ExchangeCommandSwitches.ShareManager,
                                                                                        ExchangeTicketReceive.Settings, request.WorkingDir,
                                                                                        elevated:=SingleInstanceProtocol.IsProcessElevated())
                If ShareManagerSetupCli.Changed(setupAnswer) Then
                    Try
                        Dim personLog As New ExchangeCommandLogFile(ExchangeCredentialStore.CreateDefault().FolderPath)
                        personLog.Append(ShareManagerSetupCli.PersonLogLine(parsed, request.CallerPid, Environment.MachineName, DateTimeOffset.Now))
                    Catch ex As Exception When TypeOf ex Is IO.IOException OrElse TypeOf ex Is UnauthorizedAccessException
                        ' The change stands and the program's own log has its line; only the person's list misses it.
                        AppFileLogger.LogException("App command: the person's log", ex)
                    End Try
                    If Not _disposed Then ShowTrayNotice(setupAnswer.Message)
                    If ShareManagerSetupCli.ShouldRefreshShell(parsed.Spec.Name, setupAnswer) AndAlso Not _disposed Then
                        ' The same follow-up as the window's own switches: the open pages rebuild; server-features also asks waiting folder proposals.
                        Await RefreshOpenShellAfterAccountChangeAsync()
                        If parsed.Spec.Name = ShareManagerSetupSwitchesCli.ServerFeaturesVerb AndAlso ServerFeatures.IsEnabled() AndAlso Not _disposed Then
                            OnServerFeaturesEnabledFromShell()
                        End If
                    End If
                End If
                Return setupAnswer

            Case Else
                ' FMSWIN-0625 (REMOTE-CONTROL 0.11 rule 19): a `device *` verb runs through the shared runner; the local
                ' command line names the program itself as the asker of a power title.
                If DeviceVerbRows.IsDeviceVerb(parsed.Spec.Name) Then
                    Return Await DeviceVerbs.RunAsync(parsed, request.RequestId, ProductNames.ShareManager, Threading.CancellationToken.None)
                End If
                Return CommandResponse.ForReason(request.RequestId, CommandReasons.UnknownVerb, ShareManagerCommandText.ForReason(CommandReasons.UnknownVerb))
        End Select
    End Function

    Private Async Function RefreshOpenShellAfterAccountChangeAsync() As Task
        Await ManagerSnapshotService.Instance.RefreshLocalAsync(Threading.CancellationToken.None)
        If _disposed Then Return
        ManagerPageContext.NotifyLivePartsChanged()
        KitHost.Current.ReportPartsChanged()
    End Function

    ''' <summary>The landing of a shipped window marker, awaited.</summary>
    Private Function LandMarkerAsync(marker As String) As Task
        Return LandNowAsync(ShareLanding.FromCompanionCommand(CompanionCommand.Parse(marker), LandingSource.Marker))
    End Function

    ''' <summary><c>share add</c>: the folder only ever becomes a PROPOSAL the person answers in the manager (queue of 32, the
    ''' same 10-second de-duplication as a folder handed over by the viewer); nothing is shared by the command. The answer is
    ''' "accepted" and says which of the four things became of it.</summary>
    Private Function OfferFolder(request As CommandRequest, folder As String) As CommandResponse
        Dim command As CompanionCommand = CompanionCommand.Parse(folder)
        If command.Kind <> CompanionCommandKind.ShareFolder Then
            Return CommandResponse.ForReason(request.RequestId, CommandReasons.BadArgument, ShareManagerCommandText.BadValue("folder"))
        End If
        If ProtectedFolders.ForThisMachine().Covers(command.Folder) Then
            Return CommandResponse.ForReason(request.RequestId, CommandReasons.BadArgument, ShareManagerCommandText.ProtectedFolder())
        End If
        Dim verdict As ProposalVerdict = _proposals.Offer(command.Folder, AddressOf IsAlreadyShared)
        AppFileLogger.WriteLine("Companion: folder proposal " & verdict.ToString())
        Dim token As String = ShareManagerCommandTable.ProposalToken(verdict = ProposalVerdict.Queued,
                                                                      verdict = ProposalVerdict.Duplicate,
                                                                      verdict = ProposalVerdict.AlreadyShared)
        If verdict = ProposalVerdict.Full Then
            Return CommandResponse.ForReason(request.RequestId, CommandReasons.Busy, ShareManagerCommandText.ForProposal(token))
        End If
        ' The one place a staged folder is put to the person (or, when it is already shared, shown).
        OnPayloadReceived(command)
        Dim data As New JsonObject()
        data.Add("proposal", token)
        ' "accepted" (the verb's wait): the proposal is taken, the person's answer is theirs to give; exit 0.
        Return New CommandResponse With {.RequestId = request.RequestId, .Status = CommandStatus.Accepted,
                                         .ExitCode = CommandExit.Done, .Message = ShareManagerCommandText.ForProposal(token), .Data = data}
    End Function

End Class
