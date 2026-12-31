#If Not NETFRAMEWORK Then
Option Strict On
Option Explicit On

Imports System.IO
Imports System.Runtime.InteropServices
Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows.Forms
Imports fmsl.AppCommands
Imports Sza.AppCommandsKit

' The first instance's side of APP-COMMANDS (rules 7, 10, 12, 13, 16): a request arrives as WM_COPYDATA
' with the "FMSC" tag, is answered 1 at once (taken), decided with the same strict parser a cold start
' uses, run on the UI thread, and answered by writing the response line into the reply file the
' request names - only ever inside the user's own %TEMP%\FastMediaSorter-commands folder.
'
' A verb answers in one of two ways. Most return their response at once. A verb that waits for the
' window (open) or must answer before a dialog blocks this call (open of a document, phone-code
' receive) returns Nothing and writes the reply itself, once, through the callback it was given.
Partial Public Class Main_Form

    ''' <summary>Called first for every WM_COPYDATA; True when it was a command request (handled here).</summary>
    Private Function HandleAppCommandCopyData(ByRef m As Message) As Boolean
        Dim cds As COPYDATASTRUCT
        Try
            cds = Marshal.PtrToStructure(Of COPYDATASTRUCT)(m.LParam)
        Catch ex As Exception
            Return False
        End Try
        If cds.dwData <> ViewerCommandClient.Tag_Pointer Then Return False

        Dim text As String = Nothing
        If Not SingleInstanceProtocol.TryDecodePayload(cds.cbData, cds.lpData, text) Then
            AppFileLogger.WriteLine("App command: a request with invalid or excessive data - ignored")
            Return True
        End If
        Dim request As AppCommandRequest = Nothing
        If Not AppCommandsProtocol.TryReadRequest(text, request) Then
            ' Item I.3: a line that cannot be read as a request is answered `refused` with an empty requestId into the reply
            ' file it names (only the one folder of this profile); a line that names none gets nothing.
            Dim unreadablePath As String = Nothing
            Dim unreadableReason As String = Nothing
            If AppCommandsProtocol.TryAnswerUnreadable(text, ViewerCommandTable.ReplyFolder, unreadablePath, unreadableReason) Then
                AppFileLogger.WriteLine("App command: a request line that could not be read - refused")
                m.Result = New IntPtr(1)
                BeginInvoke(New Action(Sub() AnswerUnreadableAppCommand(unreadablePath, unreadableReason)))
            Else
                AppFileLogger.WriteLine("App command: a request that is not a request line - ignored")
            End If
            Return True
        End If
        If Not CommandFiles.IsValidReplyPath(ViewerCommandTable.ReplyFolder, request) Then
            ' Never write a file where a request says: only the one folder of this profile.
            AppFileLogger.WriteLine("App command: a request with a reply path outside the reply folder - ignored")
            Return True
        End If

        If AppCommandsProtocol.IsPastDelivery(request, AppCommandsProtocol.MonotonicMs()) Then
            ' Item Y.1: this thread was busy past the delivery bound, so the sender has given up: the command is not run.
            AppFileLogger.WriteLine("App command: a request taken after the delivery bound - not run")
            m.Result = New IntPtr(CommandBounds.LateAnswer)
            Return True
        End If

        ' Answer at once and act after (the sender counts a delivery only on 1, rule 8).
        m.Result = New IntPtr(1)
        Dim taken As AppCommandRequest = request
        BeginInvoke(New Action(Sub() RunAppCommand(taken)))
        Return True
    End Function

    ''' <summary>The answer to a line that could not be read (item I.3): `refused`, requestId `""`, the reason's own sentence.</summary>
    Private Sub AnswerUnreadableAppCommand(replyPath As String, reason As String)
        Try
            Dim response As AppCommandResponse = AppCommandsProtocol.ReasonResponse(String.Empty, reason, AppCommandsText.ForReason(reason))
            CommandFiles.WriteReplyLine(replyPath, AppCommandsProtocol.WriteResponseLine(response))
        Catch ex As Exception
            AppFileLogger.LogException("App command: writing the answer to an unreadable line", ex)
        End Try
    End Sub

    ''' <summary>Busy (rule 10): a modal window is open, the welcome wizard is up, or the window is going.
    ''' A modal kit window is not in Application.OpenForms and leaves Enabled alone: it disables the
    ''' window handle.</summary>
    Private Function AppCommandBusy() As Boolean
        If IsDisposed OrElse Disposing OrElse Not IsHandleCreated Then Return True
        If welcome_Open Then Return True
        If Not Enabled OrElse Not IsWindowEnabled(Handle) Then Return True
        For Each f As Form In Application.OpenForms
            If f IsNot Me AndAlso Not f.IsDisposed AndAlso f.Modal Then Return True
        Next
        Return False
    End Function

    <DllImport("user32.dll")>
    Private Shared Function IsWindowEnabled(hWnd As IntPtr) As <MarshalAs(UnmanagedType.Bool)> Boolean
    End Function

    Private Sub RunAppCommand(request As AppCommandRequest)
        Dim response As AppCommandResponse
        Dim closeAfter As Boolean = False
        Try
            Dim manifest As AppCommandManifest = ViewerCommandTable.Build()
            Dim busy As Boolean = AppCommandBusy() AndAlso Not ViewerCommandTable.IgnoresBusy(request.Command)
            Dim dispatcher As New AppCommandDispatcher(
                manifest,
                AppCommandsProtocol.CreateDispatchOptions(AppCommandsSetting.IsAllowed(), busy, SingleInstanceProtocol.IsProcessElevated()))
            Dim caller As New AppCallerInfo(processId:=AppCommandsProtocol.GetCallerPid(request),
                                            isElevated:=AppCommandsProtocol.GetCallerElevated(request))
            Dim decision As AppDispatchDecision = dispatcher.Evaluate(AppCommandRequestContext.FromRequest(request, caller))
            If Not decision.IsAllowed Then
                Dim refusal As AppDispatchRefusal = decision.Refusal
                Dim reason As String = If(refusal Is Nothing, AppCommandReason.Busy, refusal.Reason)
                Dim message As String = If(refusal IsNot Nothing AndAlso refusal.ParseRefusal IsNot Nothing,
                                           AppCommandsText.ForRefusal(refusal.ParseRefusal),
                                           AppCommandsText.ForReason(reason))
                response = AppCommandsProtocol.ReasonResponse(request.RequestId, reason, message)
            Else
                response = ExecuteAppCommand(request, decision.Parsed, closeAfter,
                                             Sub(late As AppCommandResponse) FinishAppCommand(request, late))
            End If
        Catch ex As Exception
            AppFileLogger.LogException("App command", ex)
            response = AppCommandsProtocol.ReasonResponse(request.RequestId, AppCommandReason.[Error],
                                                          AppCommandsText.ForReason(AppCommandReason.[Error]))
        End Try

        ' Nothing: the verb answers later, once, by itself.
        If response Is Nothing Then Return
        If closeAfter Then response = CloseForQuit(response)
        FinishAppCommand(request, response)
    End Sub

    ''' <summary>
    ''' quit closes first and answers after (FMSWIN-0596): a close step can refuse - an owned window that keeps its
    ''' draft, an edited text, a fault in the closing handler - and the reply must not say "closed" for a window that
    ''' stays. A close handed to the file-operation drain counts as done: --stop-jobs consented to it.
    ''' </summary>
    Private Function CloseForQuit(done As AppCommandResponse) As AppCommandResponse
        Try
            Close()
        Catch ex As Exception
            AppFileLogger.LogException("App command: quit", ex)
        End Try
        If is_Form_Closed OrElse IsDisposed OrElse IsCloseDrainActive() Then Return done
        AppFileLogger.WriteLine("App command: quit - the close was refused, the window stays open")
        Return AppCommandsProtocol.ReasonResponse(done.RequestId, AppCommandReason.[Error], Localization.T("Команда не выполнена."))
    End Function

    ''' <summary>The one place a reply is logged (verb, origin, caller, outcome - never a value, rule 16) and written.</summary>
    Private Sub FinishAppCommand(request As AppCommandRequest, response As AppCommandResponse)
        If String.IsNullOrEmpty(response.Command) AndAlso request IsNot Nothing Then response.Command = request.Command
        AppFileLogger.WriteLine(AppCommandsProtocol.DescribeForLog(request, response))
        Try
            CommandFiles.WriteReplyLine(request.ReplyPath,
                AppCommandsProtocol.WriteBoundedResponseLine(response, AppCommandsText.ForReason(AppCommandReason.ResponseTooLarge)))
        Catch ex As Exception
            AppFileLogger.LogException("App command: writing the reply", ex)
        End Try
    End Sub

    Private Function ExecuteAppCommand(request As AppCommandRequest, parsed As AppParsedCommand, ByRef closeAfter As Boolean,
                                       finish As Action(Of AppCommandResponse)) As AppCommandResponse
        ' FMSWIN-0625 (REMOTE-CONTROL 0.11 rules 19 to 22): the `device *` verbs run off the window thread - a power verb
        ' waits out its cancellable countdown, and no OS action needs the window - so the verb answers later, once,
        ' through the callback, the way `open` does.
        If DeviceVerbRows.IsDeviceVerb(parsed.Command.Name) Then
            RunDeviceVerbAsync(request, parsed, finish)
            Return Nothing
        End If
        Select Case parsed.Command.Name
            Case "status"
                Return ViewerCommandTable.BuildStatusResponse(
                    request.RequestId,
                    Application.ProductVersion,
                    Environment.ProcessId,
                    IO.Path.GetFileName(If(Environment.ProcessPath, ViewerCommandTable.ExeName)),
                    AppCommandBusy(),
                    AppCommandsSetting.IsAllowed(),
                    RemoteControlListening(),
                    Localization.TF("Приложение {0} {1} запущено и готово.", ProductNames.Compact, Application.ProductVersion),
                    AppCommandsText.ForReason(AppCommandReason.Busy))
            Case "show"
                Dim page As String = parsed.Value("page")
                If String.Equals(page, "external-control", StringComparison.Ordinal) Then
                    OpenExternalControl(openedFromSwitchOn:=False)
                    Return AppCommandsProtocol.DoneResponse(request.RequestId, Localization.T("Окно показано."))
                End If
                RestoreMainWindow()
                Return AppCommandsProtocol.DoneResponse(request.RequestId, Localization.T("Окно показано."))
            Case "quit"
                If (file_Op_Queue IsNot Nothing AndAlso file_Op_Queue.PendingCount > 0) OrElse BatchIsRunning Then
                    ' Closing now would ask about the unfinished operations: a dialog no command may depend on (rule 4).
                    ' APP-COMMANDS 0.2 item N.1: the refusal says what runs; --stop-jobs is the consent - the batch is told to
                    ' start nothing further (the same call the window's own close makes) and the close drains the one in flight.
                    If Not parsed.Flag("stop-jobs") Then
                        Return AppCommandsProtocol.ReasonResponse(request.RequestId, AppCommandReason.Busy, AppCommandsText.QuitWhileJobsRun())
                    End If
                    CancelBatch()
                End If
                closeAfter = True
                Return AppCommandsProtocol.DoneResponse(request.RequestId, Localization.T("Приложение закрыто."))
            Case "open"
                Return ExecuteOpen(request, parsed, finish)
            Case "phone-code receive"
                Return StartPhoneCodeReceive(request.RequestId, OpenTargets.ResolveAgainst(request.WorkingDir, parsed.Value("secret-file")))
            Case "file current", "file next", "file previous", "file first", "file last", "file goto"
                Return ExecuteFileVerb(request, parsed, finish)
            Case "slideshow start", "slideshow stop"
                Return ExecuteSlideshow(request, parsed)
            Case "screenshot window"
                Return ExecuteScreenshot(request, parsed)
            Case "settings open"
                Return ExecuteSettingsOpen(request.RequestId, parsed.Values(0), parsed.Value("row"))
            Case "exchange status"
                Return ViewerExchangeObserve.ExchangeStatusResponse(request.RequestId, running:=True, receivingBroadcast:=IsLiveBroadcastRunning())
            Case ViewerExchangeAccountCli.SignInVerb, ViewerExchangeAccountCli.SignOutVerb,
                 ViewerExchangeAccountCli.DevicesVerb, ViewerExchangeAccountCli.DeviceRemoveVerb,
                 ViewerExchangeAccountCli.LinkVerb, ViewerExchangeAccountCli.ModeVerb,
                 ViewerSetupCli.AllowVerb, ViewerSetupCli.ListenVerb, ViewerSetupCli.GrantVerb,
                 ViewerSetupCli.RevokeVerb, ViewerSetupCli.StatusVerb
                RunViewerExchangeCommandAsync(request, parsed, finish)
                Return Nothing
            Case "exchange open-files"
                RunOpenPeerFilesCommandAsync(request, parsed, finish)
                Return Nothing
            Case "resource list"
                Return ViewerExchangeObserve.ResourceListResponse(request.RequestId)
            Case ViewerSortCommands.DestinationsVerb
                Dim slots(9) As String
                For slot As Integer = 1 To 10
                    slots(slot - 1) = If(Hardkeys_to_move_mediafile(slot), String.Empty)
                Next
                Return ViewerSortCommands.DestinationsResponse(request.RequestId, slots)
            Case ViewerSortCommands.SetVerb
                Return ExecuteSortSet(request, parsed)
            Case ViewerSortCommands.HistoryVerb
                Return ViewerSortCommands.HistoryResponse(request.RequestId, parsed, useLiveStore:=True)
            Case "page status"
                Return ViewerPageCommands.BuildPageStatusResponse(
                    request.RequestId, GetModernPreferences().HtmlViewerEnabled, HtmlRuntimeService.PlatformOutcome(),
                    Function() HtmlRuntimeService.Detect().Status)
            Case "page open"
                Return ExecutePageOpen(request, parsed, finish)
            Case Else
                Return AppCommandsProtocol.ReasonResponse(request.RequestId, AppCommandReason.UnknownVerb, AppCommandsText.ForReason(AppCommandReason.UnknownVerb))
        End Select
    End Function

    Private Function ExecuteSortSet(request As AppCommandRequest, parsed As AppParsedCommand) As AppCommandResponse
        Dim refusal As AppCommandRefusal = Nothing
        If Not ViewerSortCommands.ValidateArguments(parsed, request.WorkingDir, refusal) Then
            Return AppCommandsProtocol.ReasonResponse(request.RequestId, refusal.Reason, AppCommandsText.ForRefusal(refusal))
        End If

        Dim slot As Integer
        Dim keyDigit As String = String.Empty
        ViewerSortCommands.TryParseSlotKey(parsed.Value("slot"), slot, keyDigit)

        Dim targetPath As String = String.Empty
        If Not parsed.Flag("clear") Then
            ViewerSortCommands.TryResolveTargetPath(request.WorkingDir, parsed.Value("path"), targetPath)
        End If

        Dim previous As String = RecipientSlotStore.Normalize(Hardkeys_to_move_mediafile(slot))
        Dim normalizedTarget As String = RecipientSlotStore.Normalize(targetPath)
        Dim changed As Boolean = Not String.Equals(previous, normalizedTarget, StringComparison.Ordinal)

        RecipientSlotStore.Store(slot, normalizedTarget, Sub() SaveSettingsNow())
        If changed Then
            RefreshSlotHealth(normalizedTarget, Nothing)
            If Is_Show_Recipients_Overlay Then ApplyRecipientsOverlay()
        End If

        Return ViewerSortCommands.SetSlotResponse(request.RequestId, slot, normalizedTarget, changed)
    End Function

    ''' <summary>Runs the viewer's local-only exchange account and setup verbs asynchronously so network/directory
    ''' waits do not stall the UI thread, replying once through <paramref name="finish"/>.</summary>
    Private Async Sub RunViewerExchangeCommandAsync(request As AppCommandRequest, parsed As AppParsedCommand, finish As Action(Of AppCommandResponse))
        Dim response As AppCommandResponse = Nothing
        Dim callerPid As Integer = AppCommandsProtocol.GetCallerPid(request)
        Try
            Select Case parsed.Command.Name
                Case ViewerExchangeAccountCli.SignInVerb
                    response = Await ViewerExchangeAccountCli.SignInAsync(parsed, request.WorkingDir, request.RequestId).ConfigureAwait(True)
                    If Not IsDisposed AndAlso Not Disposing AndAlso ViewerExchangeAccountCli.Changed(response) Then
                        ExchangeViewerCommands.Current()?.Reconcile()
                        ApplyResourceChanges(Array.Empty(Of String)())
                        ShowAppCommandNotice(response.Message)
                    End If
                Case ViewerExchangeAccountCli.SignOutVerb
                    Dim store As ExchangeEntryStore = ExchangeEntryStore.CreateDefault()
                    response = Await ViewerExchangeAccountCli.SignOutAsync(
                        parsed, request.RequestId, store,
                        AddressOf ViewerExchangeAccountCli.RevokeLiveSessionAsync,
                        Sub(entry As ExchangeEntry)
                            ExchangeViewerHub.Current()?.Forget(entry.Id)
                            ResourcePinMemory.ForgetEntry(entry.Id)
                        End Sub).ConfigureAwait(True)
                    If Not IsDisposed AndAlso Not Disposing AndAlso ViewerExchangeAccountCli.Changed(response) Then
                        ExchangeViewerCommands.Current()?.Reconcile()
                        ApplyResourceChanges(Array.Empty(Of String)())
                        ShowAppCommandNotice(response.Message)
                    End If
                Case ViewerExchangeAccountCli.DevicesVerb
                    response = ViewerExchangeAccountCli.Devices(request.RequestId)
                Case ViewerExchangeAccountCli.DeviceRemoveVerb
                    response = Await ViewerExchangeAccountCli.DeviceRemoveAsync(
                        parsed, request.RequestId,
                        removeCircleMember:=Function(entryId, devId, ct) ViewerCircleRuntime.Current.RemoveCircleMemberAsync(entryId, devId, ct)).ConfigureAwait(True)
                    If Not IsDisposed AndAlso Not Disposing AndAlso ViewerExchangeAccountCli.Changed(response) Then
                        ExchangeViewerCommands.Current()?.Reconcile()
                        ApplyResourceChanges(Array.Empty(Of String)())
                        ShowAppCommandNotice(response.Message)
                    End If
                Case ViewerExchangeAccountCli.LinkVerb
                    response = Await ViewerExchangeAccountCli.LinkAsync(
                        parsed, request.WorkingDir, request.RequestId, ExchangeAccessModes.Viewer,
                        createLinkInvite:=Async Function(entryId, ct)
                                              Dim session As ViewerLinkInviteSession = Await ViewerCircleRuntime.Current.CreateLinkInviteAsync(entryId, ct).ConfigureAwait(False)
                                              Return New ViewerExchangeAccountCli.ViewerLinkInviteHandle(session.LinkValue, session.LinkId, session.ExpiresAtUnix, session)
                                          End Function,
                        joinByLinkInputWithName:=Function(inp, devName, trust, ct) ViewerCircleRuntime.Current.JoinByLinkInputAsync(inp, trust, ct, devName)).ConfigureAwait(True)
                    If Not IsDisposed AndAlso Not Disposing Then
                        If ViewerExchangeAccountCli.Changed(response) Then
                            ExchangeViewerCommands.Current()?.Reconcile()
                            ApplyResourceChanges(Array.Empty(Of String)())
                            ShowAppCommandNotice(response.Message)
                        ElseIf response IsNot Nothing AndAlso response.ExitCode = AppExitCode.Done AndAlso response.Data IsNot Nothing AndAlso
                               String.Equals(AppCommandsProtocol.GetString(response.Data, "outcome"), ViewerCommandTable.AccountLinkWritten, StringComparison.Ordinal) Then
                            ShowAppCommandNotice(Localization.T("Другая программа создала одноразовую ссылку для добавления устройства."))
                        End If
                    End If
                Case ViewerExchangeAccountCli.ModeVerb
                    response = ViewerExchangeAccountCli.SetMode(parsed, request.RequestId, ExchangeAccessModes.Viewer)
                    If ViewerExchangeAccountCli.Changed(response) Then ViewerCircleRuntime.Current.RememberModeChosenByPerson(ExchangeAccessModes.Viewer.Mode)
                    If Not IsDisposed AndAlso Not Disposing AndAlso ViewerExchangeAccountCli.Changed(response) Then
                        ViewerSetupCli.AppendPersonLog(parsed, callerPid, ExchangeEntryStore.CreateDefault())
                        ExchangeViewerCommands.Current()?.Reconcile()
                        ShowAppCommandNotice(response.Message)
                    End If
                Case Else
                    response = Await ViewerSetupCli.RunAsync(
                        parsed, request.RequestId, ExchangeViewerCommands.Current(), ExchangeCommandSwitches.Viewer,
                        elevated:=SingleInstanceProtocol.IsProcessElevated()).ConfigureAwait(True)
                    If Not IsDisposed AndAlso Not Disposing AndAlso ViewerSetupCli.Changed(response) Then
                        ViewerSetupCli.AppendPersonLog(parsed, callerPid, ExchangeEntryStore.CreateDefault())
                        ShowAppCommandNotice(response.Message)
                    End If
            End Select
        Catch ex As Exception
            AppFileLogger.LogException("App command: exchange/setup", ex)
            response = AppCommandsProtocol.ReasonResponse(request.RequestId, AppCommandReason.[Error],
                                                          AppCommandsText.ForReason(AppCommandReason.[Error]))
        End Try
        If response Is Nothing Then
            response = AppCommandsProtocol.ReasonResponse(request.RequestId, AppCommandReason.[Error],
                                                          AppCommandsText.ForReason(AppCommandReason.[Error]))
        End If
        finish?.Invoke(response)
    End Sub

    ''' <summary><c>exchange open-files</c> (FMSWIN-1452): the same road as "Open files" of the devices page. The
    ''' command is answered as soon as the device is looked up, before the first window waits for the person.</summary>
    Private Async Sub RunOpenPeerFilesCommandAsync(request As AppCommandRequest, parsed As AppParsedCommand, finish As Action(Of AppCommandResponse))
        Dim answered As Boolean = False
        Dim answer As Action(Of AppCommandResponse) =
            Sub(response As AppCommandResponse)
                If answered Then Return
                answered = True
                finish?.Invoke(response)
            End Sub
        Try
            Dim device As String = parsed.Value("device")
            RestoreMainWindow()
            KitWindows.EnsureApp()
            Await ViewerPeerFilesDialog.RunAsync(
                String.Empty, device, Handle,
                Function(spec) Task.FromResult(Sza.UiKit.Dialogs.KitDialogs.Show(Handle, spec)),
                Sub() RestoreMainWindow(),
                CancellationToken.None,
                requestedName:=device,
                resolved:=Sub(found As Boolean)
                              answer(If(found,
                                        AppCommandsProtocol.DoneResponse(request.RequestId, Localization.T("Окно показано.")),
                                        AppCommandsProtocol.ReasonResponse(request.RequestId, AppCommandReason.TargetMissing,
                                                                           Localization.TF("Устройство «{0}» не найдено в учётной записи обмена.",
                                                                                           Localization.LtrValue(device)))))
                          End Sub)
        Catch ex As Exception
            AppFileLogger.LogException("App command: exchange open-files", ex)
        Finally
            answer(AppCommandsProtocol.ReasonResponse(request.RequestId, AppCommandReason.[Error],
                                                      AppCommandsText.ForReason(AppCommandReason.[Error])))
        End Try
    End Sub

    Private Sub ShowAppCommandNotice(message As String)
        If String.IsNullOrEmpty(message) OrElse IsDisposed OrElse Disposing Then Return
        Try
            Notify(message, NotifyLevel.Info)
            If IsHandleCreated AndAlso Visible Then
                KitWindows.EnsureApp()
                Dim captured As String = message
                Sza.UiKit.Dialogs.KitNotices.Show(
                    New Sza.UiKit.Model.NoticeSpec("app-command-setup", Sza.UiKit.Model.NoticeKind.Toast, Function() captured) With {
                        .OwnerHandle = Handle,
                        .Timeout = TimeSpan.FromSeconds(10)})
            End If
        Catch ex As Exception
            AppFileLogger.LogException("App command: screen notice", ex)
        End Try
    End Sub

    ''' <summary>The `device *` verbs on the local command line: the shared runner (src\AppCommands\DeviceVerbs.vb) on a
    ''' worker thread, the reply written once through <paramref name="finish"/> (the same callback the late verbs use;
    ''' Nothing writes no reply, the same way ExecuteAppCommand without a finish writes none).</summary>
    Private Sub RunDeviceVerbAsync(request As AppCommandRequest, parsed As AppParsedCommand, finish As Action(Of AppCommandResponse))
        Dim writer As Action(Of AppCommandResponse) = If(finish, Sub(response) Return)
        Task.Run(
            Async Function()
                Dim response As AppCommandResponse = Nothing
                Try
                    response = Await DeviceVerbs.RunAsync(parsed, request.RequestId, ProductNames.Compact, CancellationToken.None).ConfigureAwait(False)
                Catch ex As Exception
                    AppFileLogger.LogException("App command: a device verb", ex)
                    response = AppCommandsProtocol.ReasonResponse(request.RequestId, AppCommandReason.[Error],
                                                                  AppCommandsText.ForReason(AppCommandReason.[Error]))
                End Try
                Try
                    writer.Invoke(response)
                Catch ex As Exception
                    AppFileLogger.LogException("App command: answering a device verb", ex)
                End Try
                DeviceVerbs.AfterAnswer()
            End Function)
    End Sub

    ' ---------------------------------------------------------------------------------------------
    ' settings open (FMSWIN-0393, 30-B1): the command line's door to one page of the Settings window.
    ' The id is resolved before anything opens, so an unknown or an absent page is an answer, not a
    ' silent landing on the first page.
    ' ---------------------------------------------------------------------------------------------
    Private Function ExecuteSettingsOpen(requestId As String, node As String, row As String) As AppCommandResponse
        If String.Equals(node, "external-control", StringComparison.OrdinalIgnoreCase) OrElse
           String.Equals(node, "resources/external-control", StringComparison.OrdinalIgnoreCase) Then
            OpenExternalControl(openedFromSwitchOn:=False)
            Dim ecData As AppJsonValue = AppCommandsProtocol.JsonObj()
            ecData.Add("node", AppJsonValue.Text("external-control"))
            Return AppCommandsProtocol.DoneResponse(requestId, Localization.T("Окно показано."), ecData)
        End If
        Dim spec As Sza.UiKit.Model.WindowSpec = ViewerUiCatalog.Settings(SettingsContext())
        Dim parts As Sza.UiKit.Host.IInstalledParts = KitHost.Current.Parts
        Dim catalog As Sza.UiKit.Model.KitCatalog = KitHostProgram.CreateCatalog(KitHost.Current)
        Dim link As DeepLinkTarget = KitDeepLink.Resolve(catalog, node, parts, windowId:=SettingsWindow.Id)
        If link.Outcome = DeepLinkOutcome.Absent Then
            Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.BadArgument,
                Localization.T("Компонент недоступен. Проверьте установку приложения."))
        End If
        Dim resolved As KitSettingsTarget = SettingsRoute.ResolveKitTarget(spec, parts, node, row)
        If resolved Is Nothing Then
            Dim ids As AppJsonValue = AppCommandsProtocol.JsonObj()
            ids.Add("nodes", AppJsonValue.Text(String.Join(" ", SettingsRoute.AcceptedNodeIds(spec, parts))))
            Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.BadArgument,
                Localization.TF("Недопустимое значение параметра «{0}».", "node"), ids)
        End If
        OpenSettings(resolved.PageId, resolved.RowId)
        Dim data As AppJsonValue = AppCommandsProtocol.JsonObj()
        data.Add("node", AppJsonValue.Text(resolved.PageId))
        Return AppCommandsProtocol.DoneResponse(requestId, Localization.T("Окно показано."), data)
    End Function

    ' ---------------------------------------------------------------------------------------------
    ' open (L0317): the bare launch as a verb. The entry is the one the window message has always used
    ' (External_message -> ProcessArgument -> the open coordinator); only the answer is new.
    ' ---------------------------------------------------------------------------------------------

    ''' <summary>One open the command is waiting on: answered once, when the window shows the target (or fails to).</summary>
    Private NotInheritable Class AppOpenWatch
        Friend ReadOnly Target As String
        Friend ReadOnly Finish As Action(Of AppCommandResponse)
        Friend ReadOnly RequestId As String
        Friend ReadOnly DeadlineMs As Long
        Friend ReadOnly SelectedFiles As String()
        Friend Replied As Boolean
        Friend Poll As System.Windows.Forms.Timer

        Friend Sub New(requestId As String, target As String, finish As Action(Of AppCommandResponse), deadlineMs As Long,
                       selectedFiles As String())
            Me.RequestId = requestId
            Me.Target = target
            Me.Finish = finish
            Me.DeadlineMs = deadlineMs
            Me.SelectedFiles = selectedFiles
        End Sub
    End Class

    ''' <summary>The watch the next accepted explicit open belongs to; set around the one synchronous call that starts it.</summary>
    Private app_Open_Watch As AppOpenWatch

    ''' <summary>What the filesystem said about the argument the coordinator last applied (OpenHost.Apply).</summary>
    Private app_Last_Probe As ArgumentProbe

    ''' <summary>The receiver bound for a landing open: the manifest's completion bound less the sender's margin.</summary>
    Private Const AppOpenMarginMs As Integer = 5000

    Private Function ExecuteOpen(request As AppCommandRequest, parsed As AppParsedCommand, finish As Action(Of AppCommandResponse)) As AppCommandResponse
        ' A request that carries --target-file instead of the target was not read by its sender (item H.2: the sender
        ' reads the file); the first instance never reads a file a request names, so it has no target.
        Dim target As String = If(parsed.Values.Count > 0, parsed.Values(0), String.Empty)
        Dim selectedFiles As String() = Nothing
        Dim selectedArgs As IReadOnlyList(Of String) = Nothing
        If parsed.Options.TryGetValue("file", selectedArgs) Then
            Dim startIndex As Integer
            If Not OpenTargets.TryResolveExplicitFiles(request.WorkingDir, New List(Of String)(selectedArgs), parsed.Value("start-file"), selectedFiles, startIndex) Then
                Return AppCommandsProtocol.ReasonResponse(request.RequestId, AppCommandReason.BadArgument,
                    AppCommandsText.ForRefusal(AppCommandRefusal.ForHost(AppCommandReason.BadArgument,
                        AppCommandsProtocol.DetailBadValue,
                        If(parsed.Value("start-file") Is Nothing, "--file", "--start-file"), parsed.Command, AppExitCode.Usage)))
            End If
            For Each selectedPath As String In selectedFiles
                If IO.Directory.Exists(selectedPath) Then
                    Return AppCommandsProtocol.ReasonResponse(request.RequestId, AppCommandReason.BadArgument,
                        AppCommandsText.ForRefusal(AppCommandRefusal.ForHost(AppCommandReason.BadArgument,
                            AppCommandsProtocol.DetailBadValue, "--file", parsed.Command, AppExitCode.Usage)))
                End If
                If Not IO.File.Exists(selectedPath) Then
                    Return AppCommandsProtocol.ReasonResponse(request.RequestId, AppCommandReason.TargetMissing,
                        Localization.T("Файл или папка не найдены."))
                End If
                Dim extension As String = IO.Path.GetExtension(selectedPath).ToLowerInvariant()
                If Not Image_File_Extensions.Contains(extension) AndAlso Not video_File_Extensions.Contains(extension) Then
                    Return AppCommandsProtocol.ReasonResponse(request.RequestId, AppCommandReason.BadArgument,
                        AppCommandsText.ForRefusal(AppCommandRefusal.ForHost(AppCommandReason.BadArgument,
                            AppCommandsProtocol.DetailBadValue, "--file", parsed.Command, AppExitCode.Usage)))
                End If
            Next
            target = selectedFiles(startIndex)
        ElseIf parsed.Options.ContainsKey("start-file") Then
            Return AppCommandsProtocol.ReasonResponse(request.RequestId, AppCommandReason.BadArgument,
                AppCommandsText.ForRefusal(AppCommandRefusal.ForHost(AppCommandReason.BadArgument,
                    AppCommandsProtocol.DetailBadValue, "--start-file", parsed.Command, AppExitCode.Usage)))
        End If
        Dim targetClass As OpenTargetClass = OpenTargets.Classify(target)
        Dim resolved As String = OpenTargets.ResolveAgainst(request.WorkingDir, target)
        If targetClass = OpenTargetClass.Internal OrElse targetClass = OpenTargetClass.Empty OrElse resolved Is Nothing Then
            ' An internal ::name:: token would reach the phone-code door without the gate of that verb.
            Return AppCommandsProtocol.ReasonResponse(request.RequestId, AppCommandReason.BadArgument,
                AppCommandsText.ForRefusal(AppCommandRefusal.ForHost(AppCommandReason.BadArgument,
                                                                     AppCommandsProtocol.DetailBadValue, "target", parsed.Command, AppExitCode.Usage)))
        End If
        Dim argument As String = OpenTargets.ToLegacyArgument(resolved, parsed.Flag("no-back"))

        If targetClass <> OpenTargetClass.Path Then
            ' A connect or confirmation dialog may open and it blocks the call that shows it, so the answer is
            ' written first: "handed over". Nothing is changed until the person confirms.
            Dim data As AppJsonValue = AppCommandsProtocol.JsonObj()
            data.Add("kind", AppJsonValue.Text(OpenTargets.KindResource))
            BeginInvoke(New Action(Sub() External_message(argument)))
            Return AppCommandsProtocol.DoneResponse(request.RequestId, Localization.T("Передано в окно, которое читает этот документ или адрес."), data)
        End If

        Dim watch As New AppOpenWatch(request.RequestId, resolved, finish,
                                      MonotonicClock.NowMs() + AppCommandsProtocol.CompletionMs(ViewerCommandTable.Build().Find("open")) - AppOpenMarginMs,
                                      selectedFiles)
        app_Open_Watch = watch
        Try
            External_message(argument)
        Catch
            app_Open_Watch = Nothing
            Throw
        End Try
        If app_Open_Watch Is watch Then
            ' Nothing took the watch: the open did not start (an unsaved text asked first and was declined).
            app_Open_Watch = Nothing
            ReplyOpen(watch, AppCommandsProtocol.ReasonResponse(watch.RequestId, AppCommandReason.Cancelled,
                Localization.T("Открытие отменено или заменено другим действием.")))
        End If
        Return Nothing
    End Function

    ''' <summary>Called by ProcessArgumentAsync with the task of the open it just accepted.</summary>
    Private Sub NoteAppOpenTask(task As Task(Of OpenOutcome))
        Dim watch As AppOpenWatch = app_Open_Watch
        If watch Is Nothing Then Return
        app_Open_Watch = Nothing
        task.ContinueWith(
            Sub(t As Task(Of OpenOutcome))
                Try
                    BeginInvoke(New Action(Sub() AppOpenLanded(watch, t)))
                Catch ex As Exception
                    ' The window is gone: nobody is left to answer.
                End Try
            End Sub, TaskScheduler.Default)
    End Sub

    Private Sub ReplyOpen(watch As AppOpenWatch, response As AppCommandResponse)
        If watch.Replied Then Return
        watch.Replied = True
        If watch.Poll IsNot Nothing Then
            watch.Poll.Stop()
            watch.Poll.Dispose()
            watch.Poll = Nothing
        End If
        watch.Finish(response)
    End Sub

    Private Sub AppOpenLanded(watch As AppOpenWatch, task As Task(Of OpenOutcome))
        If watch.Replied Then Return
        Try
            If task.IsFaulted OrElse task.IsCanceled Then
                ReplyOpen(watch, New AppCommandResponse With {.SchemaVersion = AppCommandLines.SchemaVersion, .RequestId = watch.RequestId,
                                                              .Status = AppCommandStatus.Failed, .ExitCode = AppExitCode.Failed,
                                                              .Message = Localization.T("Команда не выполнена.")})
                Return
            End If
            Select Case task.Result
                Case OpenOutcome.Applied
                    AppOpenFacts(watch)
                Case OpenOutcome.Unavailable
                    ReplyOpen(watch, NetworkAnswer(watch.RequestId))
                Case Else
                    ReplyOpen(watch, AppCommandsProtocol.ReasonResponse(watch.RequestId, AppCommandReason.Cancelled,
                        Localization.T("Открытие отменено или заменено другим действием.")))
            End Select
        Catch ex As Exception
            AppFileLogger.LogException("App command: open landing", ex)
            ReplyOpen(watch, New AppCommandResponse With {.SchemaVersion = AppCommandLines.SchemaVersion, .RequestId = watch.RequestId,
                                                          .Status = AppCommandStatus.Failed, .ExitCode = AppExitCode.Failed,
                                                          .Message = Localization.T("Команда не выполнена.")})
        End Try
    End Sub

    Private Shared Function NetworkAnswer(requestId As String) As AppCommandResponse
        Return New AppCommandResponse With {.SchemaVersion = AppCommandLines.SchemaVersion, .RequestId = requestId,
                                            .Status = AppCommandStatus.Failed, .ExitCode = AppExitCode.Network,
                                            .Message = Localization.T("Сетевой ресурс не ответил.")}
    End Function

    ''' <summary>The window committed the open: say what it turned out to be, once the listing is in.</summary>
    Private Sub AppOpenFacts(watch As AppOpenWatch)
        Dim probe As ArgumentProbe = app_Last_Probe
        If probe Is Nothing OrElse (Not probe.Exists AndAlso Not probe.IsDirectory) Then
            If probe IsNot Nothing AndAlso probe.Denied Then
                ' Locked by a writer: the existing watcher opens it when it unlocks, so this is not a failure and not proof.
                ReplyOpen(watch, AppCommandsProtocol.ReasonResponse(watch.RequestId, AppCommandReason.Timeout,
                    Localization.T("Файл занят, откроется сам, когда освободится.")))
            ElseIf probe IsNot Nothing AndAlso probe.Invalid Then
                ReplyOpen(watch, AppCommandsProtocol.ReasonResponse(watch.RequestId, AppCommandReason.BadArgument,
                    AppCommandsText.ForRefusal(AppCommandRefusal.ForHost(AppCommandReason.BadArgument,
                                                                         AppCommandsProtocol.DetailBadValue, "target", Nothing, AppExitCode.Usage))))
            ElseIf probe IsNot Nothing AndAlso probe.Missing Then
                ReplyOpen(watch, AppCommandsProtocol.ReasonResponse(watch.RequestId, AppCommandReason.TargetMissing,
                    Localization.T("Файл или папка не найдены.")))
            Else
                ReplyOpen(watch, NetworkAnswer(watch.RequestId))
            End If
            Return
        End If
        If watch.SelectedFiles IsNot Nothing AndAlso Not String.Equals(Current_Image_Path, watch.Target, StringComparison.OrdinalIgnoreCase) Then
            ReplyOpen(watch, AppCommandsProtocol.ReasonResponse(watch.RequestId, AppCommandReason.Cancelled,
                Localization.T("Открытие отменено или заменено другим действием.")))
            Return
        End If

        If Not IsFolderScanRunning() Then
            InstallExplicitOpenFiles(watch)
            ReplyOpenFacts(watch, probe)
            Return
        End If
        ' A slow listing (a share that is waking up): look again until it lands or the bound runs out.
        watch.Poll = New System.Windows.Forms.Timer With {.Interval = 100}
        AddHandler watch.Poll.Tick,
            Sub()
                If watch.Replied Then Return
                If Not IsFolderScanRunning() Then
                    InstallExplicitOpenFiles(watch)
                    ReplyOpenFacts(watch, probe)
                ElseIf MonotonicClock.NowMs() >= watch.DeadlineMs Then
                    ReplyOpen(watch, AppCommandsProtocol.ReasonResponse(watch.RequestId, AppCommandReason.Timeout,
                        AppCommandsText.ForReason(AppCommandReason.Timeout)))
                End If
            End Sub
        watch.Poll.Start()
    End Sub

    Private Sub InstallExplicitOpenFiles(watch As AppOpenWatch)
        If watch.SelectedFiles Is Nothing Then Return
        InstallExplicitFileList(watch.SelectedFiles, watch.Target)
    End Sub

    Private Sub ReplyOpenFacts(watch As AppOpenWatch, probe As ArgumentProbe)
        Dim kind As String
        If probe.IsDirectory Then
            kind = OpenTargets.KindFolder
        ElseIf ArchiveEntryFilter.IsArchivePath(watch.Target) Then
            kind = OpenTargets.KindArchive
        Else
            kind = KindWord(MediaKindClassifier.KindOf(watch.Target))
        End If
        Dim data As AppJsonValue = AppCommandsProtocol.JsonObj()
        data.Add("kind", AppJsonValue.Text(kind))
        data.Add("count", AppJsonValue.Number(CLng(total_File_Count)))
        ReplyOpen(watch, AppCommandsProtocol.DoneResponse(watch.RequestId, Localization.T("Открыто."), data))
    End Sub

    Private Shared Function KindWord(kind As MediaKind) As String
        Select Case kind
            Case MediaKind.Image : Return OpenTargets.KindImage
            Case MediaKind.Video : Return OpenTargets.KindVideo
            Case MediaKind.Audio : Return OpenTargets.KindAudio
            Case MediaKind.Document, MediaKind.Book : Return OpenTargets.KindDocument
            Case MediaKind.Container : Return OpenTargets.KindArchive
            Case Else : Return OpenTargets.KindOther
        End Select
    End Function

    ' ---------------------------------------------------------------------------------------------
    ' phone-code receive (L0317): the verb behind ::fms-phone-code:: and ::fms-phone-code-file::.
    ' ---------------------------------------------------------------------------------------------

    ''' <summary>
    ''' Reads the file the caller named (rule 5: UTF-8, one line end dropped, at most 32 KB - a QR picture goes to the
    ''' panel's own bounded reader), then queues the import dialog and answers BEFORE it opens: the dialog is modal
    ''' and blocks the call that shows it. The code is held only by the queued action, never written or logged.
    ''' </summary>
    Private Function StartPhoneCodeReceive(requestId As String, path As String) As AppCommandResponse
        Dim badFile As AppCommandResponse = AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.BadArgument,
            AppCommandsText.ForRefusal(AppCommandRefusal.ForHost(AppCommandReason.BadArgument,
                                                                 AppCommandsProtocol.DetailBadValue, "--secret-file", Nothing, AppExitCode.Usage)))
        If String.IsNullOrEmpty(path) Then Return badFile
        If Not File.Exists(path) Then
            Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.TargetMissing, Localization.T("Файл или папка не найдены."))
        End If
        If PhoneConnectionIntake.IsImageFile(path) Then
            BeginInvoke(New Action(Sub()
                                       RestoreMainWindow()
                                       OpenPhoneConnectionCodeFile(path)
                                   End Sub))
        Else
            Dim secret As String = Nothing
            If Not CommandFiles.TryReadSecret(path, secret) OrElse String.IsNullOrWhiteSpace(secret) Then Return badFile
            BeginInvoke(New Action(Sub()
                                       RestoreMainWindow()
                                       OpenPhoneConnectionCode(secret)
                                   End Sub))
        End If
        Return AppCommandsProtocol.DoneResponse(requestId, Localization.T("Окно импорта показано."))
    End Function

    ' ---------------------------------------------------------------------------------------------
    ' page open --in <folder> (OCR-INVOCATION 1.3 Part 2 section 4): show a finished converter
    ' result in the viewer without modifying the folder or losing navigation back to the prior file.
    ' ---------------------------------------------------------------------------------------------
    Private Function ExecutePageOpen(request As AppCommandRequest, parsed As AppParsedCommand,
                                     finish As Action(Of AppCommandResponse)) As AppCommandResponse
        Dim folderPath As String = Nothing
        If Not ViewerPageCommands.ResolveFolderArgument(request.WorkingDir, parsed.Value("in"), folderPath) Then
            Return AppCommandsProtocol.ReasonResponse(request.RequestId, AppCommandReason.BadArgument,
                AppCommandsText.ForRefusal(AppCommandRefusal.ForHost(AppCommandReason.BadArgument,
                                                                     AppCommandsProtocol.DetailBadValue, "--in", parsed.Command, AppExitCode.Usage)))
        End If
        Dim availabilityRefusal As AppCommandResponse = ViewerPageCommands.RefusalForAvailability(
            request.RequestId, GetModernPreferences().HtmlViewerEnabled, HtmlRuntimeService.PlatformOutcome(),
            Function() HtmlRuntimeService.Detect().Status)
        If availabilityRefusal IsNot Nothing Then Return availabilityRefusal

        Dim previousFile As String = ""
        If document_Result_View IsNot Nothing AndAlso document_Result_View.IsExternal Then
            previousFile = document_Result_View.PreviousFilePath
        ElseIf document_Result_View IsNot Nothing Then
            previousFile = document_Result_View.SourcePath
        ElseIf Not is_Stream_On_Screen Then
            previousFile = If(Current_File_Name, "")
        End If

        RunPageOpenAsync(request.RequestId, folderPath, previousFile, finish)
        Return Nothing
    End Function

    Private Async Sub RunPageOpenAsync(requestId As String, folderPath As String, previousFile As String,
                                         finish As Action(Of AppCommandResponse))
        Dim replied As Boolean = False
        Dim replyOnce As Action(Of AppCommandResponse) =
            Sub(response As AppCommandResponse)
                If replied Then Return
                replied = True
                finish?.Invoke(response)
            End Sub
        Try
            Dim result As DocHtmlResult = Await Task.Run(Function() DocHtmlResultReader.ReadStandaloneOutputDirectory(folderPath)).ConfigureAwait(True)
            If IsDisposed OrElse Disposing Then Return
            Dim resultRefusal As AppCommandResponse = ViewerPageCommands.RefusalForResult(requestId, result)
            If resultRefusal IsNot Nothing Then
                Dim detail As String = DocHtmlResultReader.LogDetail(result)
                If detail.Length > 0 Then AppFileLogger.WriteLine("App command page open refused: " & detail)
                replyOnce(resultRefusal)
                Return
            End If
            Dim availabilityRefusal As AppCommandResponse = ViewerPageCommands.RefusalForAvailability(
                requestId, GetModernPreferences().HtmlViewerEnabled, HtmlRuntimeService.PlatformOutcome(),
                Function() HtmlRuntimeService.Detect().Status)
            If availabilityRefusal IsNot Nothing Then
                replyOnce(availabilityRefusal)
                Return
            End If

            Dim view As New DocumentResultView With {
                .SourcePath = result.SourcePath,
                .FileName = ViewerPageCommands.DisplayNameForResult(result),
                .JobRoot = "",
                .EntryPath = result.EntryPath,
                .PagePath = If(String.IsNullOrEmpty(result.PagePath), result.EntryPath, result.PagePath),
                .ResultFolder = result.OutputDirectory,
                .IsExternal = True,
                .PreviousFilePath = previousFile
            }
            RestoreMainWindow()
            Dim shown = Await ShowDocumentResultInViewerCoreAsync(view, interactiveOnEmpty:=False)
            If IsDisposed OrElse Disposing Then Return
            If shown.Shown Then
                replyOnce(ViewerPageCommands.PageOpenDoneResponse(requestId))
            Else
                replyOnce(ViewerPageCommands.RefusalForOutcome(requestId, shown.Outcome))
            End If
        Catch ex As Exception
            AppFileLogger.LogException("App command: page open", ex)
            replyOnce(AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.[Error],
                                                         AppCommandsText.ForReason(AppCommandReason.[Error])))
        End Try
    End Sub

End Class
#End If
