#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows.Forms
Imports Sza.UiKit.Model

''' <summary>FMSWIN-1451 / FMSWIN-1502: "Open files" of one or all linked computers - a small folder browser
''' built with Sza.UiKit primitives (breadcrumb, folder list with double-click Enter, Up, bounded Include subfolders,
''' last-place restore/fallback per computer, PIN enrollment, and novice refusals).</summary>
Friend NotInheritable Class ViewerPeerFilesDialog

    Private Sub New()
    End Sub

    Private Const DialogId As String = "peer-files"
    Private Const BreadcrumbRowId As String = "peer-breadcrumb"
    Private Const FolderRowId As String = "peer-folders"
    Private Const LoadingRowId As String = "peer-loading"
    Private Const StatusRowId As String = "peer-status"
    Private Const IncludeSubfoldersRowId As String = "peer-include-subfolders"
    Private Const OtherServerAnswer As String = "other-server"

    Friend Shared Async Function RunAsync(entryId As String,
                                          deviceId As String,
                                          ownerHandle As IntPtr,
                                          show As Func(Of DialogSpec, Task(Of DialogOutcome)),
                                          onOpened As Action,
                                          ct As CancellationToken,
                                          Optional requestedName As String = Nothing,
                                          Optional resolved As Action(Of Boolean) = Nothing) As Task
        Try
            Using peer As ViewerPeerContext = Await ViewerCircleRuntime.Current.ReadPeerFoldersAsync(entryId, deviceId, ct)
                Dim decision As ViewerPeerFolderDecision = peer.Decision
                Dim found As Boolean = peer.EntryId.Length > 0
                resolved?.Invoke(found)
                Dim computerTitle As String = MyDevicesListModel.ComputerName(peer.DeviceName)
                If computerTitle.Length = 0 Then computerTitle = peer.DeviceName
                ' FMSWIN-1452: a caller that named the computer itself gets that name over the reason.
                If Not found AndAlso requestedName IsNot Nothing Then
                    Await show(MessageDialog(requestedName, NotFoundText(requestedName, decision.Reason)))
                    Return
                End If
                If decision.Action = ViewerPeerFolderAction.Explain Then
                    Await show(MessageDialog(computerTitle, ReasonText(decision.Reason)))
                    Return
                End If
                Dim effectiveDeviceId As String = If(String.IsNullOrEmpty(peer.DeviceId), If(deviceId, String.Empty), peer.DeviceId)
                Dim shares As New List(Of RemotePeerBrowserShare)(decision.Rows.Count)
                Dim peerByKey As New Dictionary(Of String, ViewerPeerContext)(StringComparer.Ordinal)
                For Each row As ViewerPeerFolderRow In decision.Rows
                    Dim share As New RemotePeerBrowserShare(computerTitle, peer.EntryId, effectiveDeviceId, row, isMultiComputer:=False)
                    shares.Add(share)
                    peerByKey(share.Key) = peer
                Next
                Await BrowseAndOpenAsync(shares, computerTitle, peerByKey, ownerHandle, show, onOpened, ct, offerOtherServer:=False)
            End Using
        Catch ex As OperationCanceledException
        End Try
    End Function

    ''' <summary>FMSWIN-1460 / FMSWIN-1502: the folders of all linked computers in one browser. True when the person
    ''' asked to sign in to another server instead; FMSWIN-1489: a caller that has just linked this computer does not offer that.</summary>
    Friend Shared Async Function RunLinkedAsync(ownerHandle As IntPtr,
                                                show As Func(Of DialogSpec, Task(Of DialogOutcome)),
                                                onOpened As Action,
                                                ct As CancellationToken,
                                                Optional offerOtherServer As Boolean = True) As Task(Of Boolean)
        Dim peers As New List(Of KeyValuePair(Of String, ViewerPeerContext))()
        Try
            peers = Await ViewerCircleRuntime.Current.ReadLinkedFoldersAsync(ct)
            Dim usablePeers = peers.Where(Function(p) p.Value.Decision.Action <> ViewerPeerFolderAction.Explain AndAlso p.Value.Decision.Rows.Count > 0).ToList()
            Dim title As String = Localization.T("Папки моих компьютеров")
            Dim other As DialogAnswer() = If(offerOtherServer,
                New DialogAnswer() {New DialogAnswer(OtherServerAnswer, Localization.T("Войти на другой сервер.."), AnswerRole.Other)},
                Array.Empty(Of DialogAnswer)())

            If usablePeers.Count = 0 Then
                Dim nothingOffered As New QuestionDialog(DialogId, title,
                        If(offerOtherServer,
                           Localization.T("Сейчас ни один связанный компьютер не отдаёт папки. Включите доступ на том компьютере или войдите на другой сервер."),
                           Localization.T("Сейчас ни один связанный компьютер не отдаёт папки. Включите доступ на том компьютере."))) With {
                    .Answers = other.Concat(New DialogAnswer() {
                        New DialogAnswer("cancel", Localization.T("Закрыть"), AnswerRole.Cancel) With {.IsDefault = True}}).ToArray()}
                Dim answered As DialogOutcome = Await show(nothingOffered)
                Return answered IsNot Nothing AndAlso String.Equals(answered.AnswerId, OtherServerAnswer, StringComparison.Ordinal)
            End If

            Dim multiComputer As Boolean = usablePeers.Count > 1
            Dim shares As New List(Of RemotePeerBrowserShare)()
            Dim peerByKey As New Dictionary(Of String, ViewerPeerContext)(StringComparer.Ordinal)
            For Each pair As KeyValuePair(Of String, ViewerPeerContext) In usablePeers
                Dim peer As ViewerPeerContext = pair.Value
                For Each row As ViewerPeerFolderRow In peer.Decision.Rows
                    Dim share As New RemotePeerBrowserShare(pair.Key, peer.EntryId, peer.DeviceId, row, isMultiComputer:=multiComputer)
                    shares.Add(share)
                    peerByKey(share.Key) = peer
                Next
            Next
            Return Await BrowseAndOpenAsync(shares, title, peerByKey, ownerHandle, show, onOpened, ct, offerOtherServer:=offerOtherServer)
        Catch ex As OperationCanceledException
        Finally
            For Each p In peers
                p.Value.Dispose()
            Next
        End Try
        Return False
    End Function

    Private Shared Async Function BrowseAndOpenAsync(shares As IReadOnlyList(Of RemotePeerBrowserShare),
                                                     title As String,
                                                     peerByKey As Dictionary(Of String, ViewerPeerContext),
                                                     ownerHandle As IntPtr,
                                                     show As Func(Of DialogSpec, Task(Of DialogOutcome)),
                                                     onOpened As Action,
                                                     ct As CancellationToken,
                                                     offerOtherServer As Boolean) As Task(Of Boolean)
        Dim host As New LivePeerBrowseHost(peerByKey, ownerHandle)
        Dim other As DialogAnswer() = If(offerOtherServer,
            New DialogAnswer() {New DialogAnswer(OtherServerAnswer, Localization.T("Войти на другой сервер.."), AnswerRole.Other)},
            Array.Empty(Of DialogAnswer)())

        Using controller As New RemotePeerBrowserController(shares, title, host, ViewerMainWindowDoor.CurrentRemoteFolderFileFilter())
            Await controller.InitializeAsync(ct)

            Dim runBrowseStep As Func(Of CommandContext, String, Func(Of CancellationToken, Task(Of RemotePeerBrowserStepResult)), Task) =
                Async Function(ctx As CommandContext, stepComputer As String, work As Func(Of CancellationToken, Task(Of RemotePeerBrowserStepResult))) As Task
                    Dim session As IPageSession = ctx?.Session
                    Dim outerCt As CancellationToken = If(session IsNot Nothing, session.Cancel, ct)
                    Dim res As RemotePeerBrowserStepResult = RemotePeerBrowserStepResult.Canceled()
                    Using stepScope As RemotePeerBrowserStepScope = controller.BeginStep(stepComputer, outerCt)
                        Dim workTask As Task(Of RemotePeerBrowserStepResult) = work(stepScope.Token)
                        Dim delayTask As Task = Task.Delay(RemoteFolderLoadingRules.IndicatorDelayMs, stepScope.Token)
                        Await Task.WhenAny(workTask, delayTask)
                        If Not workTask.IsCompleted AndAlso Not stepScope.Token.IsCancellationRequested Then
                            If controller.ShowLoadingIndicatorIfCurrent(stepScope.StepId) AndAlso session IsNot Nothing Then
                                Await session.RefreshAsync()
                            End If
                        End If
                        Try
                            res = Await workTask
                        Catch ex As OperationCanceledException
                            res = RemotePeerBrowserStepResult.Canceled()
                        End Try
                    End Using
                    If res.IsRefusal AndAlso res.Notice.Length > 0 Then
                        session?.Notify(res.Notice, Tone.Warning)
                    End If
                    If session IsNot Nothing Then Await session.RefreshAsync()
                End Function

            Dim breadcrumb As New InfoSetting(BreadcrumbRowId, Localization.T("Путь")) With {
                .IsData = True,
                .LtrValue = True,
                .Value = Function() controller.BreadcrumbText()}

            Dim upCmd As New KitCommand(
                "peer-up",
                Localization.T("Вверх"),
                Function(ctx As CommandContext) As Task
                    Return runBrowseStep(ctx, controller.TargetComputerForItem(String.Empty), Function(token) controller.GoUpAsync(token))
                End Function) With {
                .Glyph = "nav.back",
                .Place = CommandPlace.Bar,
                .CanRun = Function(ctx) Not controller.IsBusy AndAlso controller.CanGoUp,
                .DisabledReason = Function(ctx) Localization.T("Вы уже в списке общих папок.")}

            Dim enterCmd As New KitCommand(
                "peer-enter",
                Localization.T("Войти"),
                Function(ctx As CommandContext) As Task
                    Dim selected As RemotePeerBrowserItem = ctx.SelectedRows.OfType(Of RemotePeerBrowserItem)().FirstOrDefault()
                    If selected Is Nothing Then Return Task.CompletedTask
                    Return runBrowseStep(ctx, controller.TargetComputerForItem(selected.Key), Function(token) controller.EnterItemAsync(selected.Key, token))
                End Function) With {
                .Glyph = "nav.forward",
                .Place = CommandPlace.Bar Or CommandPlace.RowMenu,
                .NeedsSelection = True,
                .SingleSelection = True,
                .CanRun = Function(ctx)
                              If controller.IsBusy Then Return False
                              Dim selected As RemotePeerBrowserItem = If(ctx?.SelectedRows, Array.Empty(Of Object)()).OfType(Of RemotePeerBrowserItem)().FirstOrDefault()
                              If selected IsNot Nothing Then
                                  controller.SelectItem(selected.Key)
                                  Return True
                              End If
                              Return False
                          End Function,
                .DisabledReason = Function(ctx) Localization.T("Выберите папку в списке.")}

            Dim cancelReadCmd As New KitCommand(
                "peer-cancel-read",
                Localization.T("Отмена"),
                Function(ctx As CommandContext) As Task
                    controller.CancelActiveStep()
                    Return Task.CompletedTask
                End Function) With {
                .Glyph = "action.cancel",
                .Visible = Function() controller.IsLoadingNoticeVisible,
                .CanRun = Function(ctx) controller.IsBusy}

            Dim listSpec As New ListSpec(Of RemotePeerBrowserItem)(
                "peer-files.browser",
                Function(item) item.Key,
                Function(token As CancellationToken) Task.FromResult(controller.CurrentItems())) With {
                .MultiSelect = False,
                .Filter = False,
                .DefaultCommand = "peer-enter",
                .Commands = New KitCommand() {upCmd, enterCmd},
                .Empty = Function() New EmptyState(controller.EmptyListText()) With {.Glyph = "content.folder"},
                .Columns = New ListColumn(Of RemotePeerBrowserItem)() {
                    New ListColumn(Of RemotePeerBrowserItem)("name", Localization.T("Имя"), Function(item) item.Name) With {
                        .Required = True, .Weight = 3, .MinWidth = 180, .Sortable = False, .LtrValue = True,
                        .Glyph = Function(item) item.Glyph},
                    New ListColumn(Of RemotePeerBrowserItem)("details", Localization.T("Примечание"), Function(item) item.Details) With {
                        .Weight = 2, .MinWidth = 120, .Sortable = False}}}

            Dim folders As New ListSetting(FolderRowId, String.Empty) With {
                .SearchOnlyCaption = True,
                .List = listSpec,
                .MaxRows = 10}

            Dim loadingRow As New StateSetting(LoadingRowId, String.Empty) With {
                .VisibleWhen = Function() controller.IsLoadingNoticeVisible,
                .Tone = Function() Tone.Info,
                .Busy = Function() controller.IsLoadingNoticeVisible,
                .Text = Function() controller.LoadingText(),
                .Command = cancelReadCmd}

            Dim status As New InfoSetting(StatusRowId, String.Empty) With {
                .VisibleWhen = Function() Not controller.IsLoadingNoticeVisible,
                .Value = Function() controller.SummaryText(),
                .Tone = Function() If(controller.LastNoticeIsRefusal, Tone.Warning, Tone.Neutral)}

            Dim includeSubfolders As New BoolSetting(IncludeSubfoldersRowId, Localization.T("Включать подпапки")) With {
                .Description = Localization.TF("До {0} уровней и не более {1} файлов, чтобы не сканировать весь диск целиком.",
                                               RemoteSubfolderPolicy.DefaultMaxDepth,
                                               RemoteSubfolderPolicy.DefaultMaxEntries),
                .Read = Function() controller.IncludeSubfolders}

            Dim group As New SettingGroup("peer-browser", String.Empty) With {
                .Collapsible = False,
                .Flow = GroupFlow.OneColumn,
                .Rows = New SettingBase() {breadcrumb, folders, loadingRow, status, includeSubfolders}}

            Dim draft As New DraftValues()
            Dim dlg As New EditorDialog(DialogId, title, New SettingGroup() {group},
                Function(values As DraftValues, token As CancellationToken) As Task(Of DraftResult)
                    controller.CancelActiveStep()
                    controller.IncludeSubfolders = values.Get(Of Boolean)(IncludeSubfoldersRowId)
                    Return Task.FromResult(DraftResult.Applied)
                End Function) With {
                .Width = DialogWidth.Medium,
                .Resizable = True,
                .Draft = draft,
                .SaveCaption = Localization.T("Открыть"),
                .Answers = other.Concat(New DialogAnswer() {
                    New DialogAnswer("cancel", Localization.T("Отмена"), AnswerRole.Cancel),
                    New DialogAnswer("open", Localization.T("Открыть"), AnswerRole.Affirmative) With {.IsDefault = True}}).ToArray()}

            Dim outcome As DialogOutcome = Await show(dlg)
            If outcome Is Nothing Then Return False
            If String.Equals(outcome.AnswerId, OtherServerAnswer, StringComparison.Ordinal) Then Return True
            If Not outcome.IsAffirmative Then Return False

            Dim targetComputer As String = controller.PendingOpenComputerName()
            Using openCts As CancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(ct)
                Dim loadingId As Integer = ViewerMainWindowDoor.BeginRemoteFolderLoading(targetComputer, Sub() openCts.Cancel())
                Dim openResult As RemotePeerOpenResult
                Try
                    openResult = Await controller.ResolveOpenTargetAsync(openCts.Token)
                Catch ex As OperationCanceledException
                    openResult = RemotePeerOpenResult.Canceled()
                End Try
                If openResult.Cancelled OrElse openCts.IsCancellationRequested Then
                    ViewerMainWindowDoor.EndRemoteFolderLoading(loadingId, restoreStartIfEmpty:=True)
                    Return False
                End If
                If Not openResult.Succeeded OrElse openResult.Target Is Nothing Then
                    ViewerMainWindowDoor.EndRemoteFolderLoading(loadingId, restoreStartIfEmpty:=True)
                    Await show(MessageDialog(openResult.ErrorTitle, openResult.FailureMessage))
                    Return False
                End If

                Dim target As RemotePeerOpenTarget = openResult.Target
                Dim computer As String = target.Share.ComputerName
                ViewerMainWindowDoor.ConnectAndEnterResource(target.Resource, target.StartPath,
                                                             notifyFailure:=Sub(message) ShowOpenFailure(computer, message, show, ct),
                                                             onOpened:=onOpened,
                                                             holdFirstFile:=True,
                                                             includeSubfolders:=target.IncludeSubfolders)
            End Using
            Return False
        End Using
    End Function

    Private NotInheritable Class LivePeerBrowseHost
        Implements IRemotePeerBrowseHost

        Private ReadOnly _peerByKey As Dictionary(Of String, ViewerPeerContext)
        Private ReadOnly _ownerHandle As IntPtr

        Friend Sub New(peerByKey As Dictionary(Of String, ViewerPeerContext), ownerHandle As IntPtr)
            _peerByKey = peerByKey
            _ownerHandle = ownerHandle
        End Sub

        Public Async Function EnsureAttachedAsync(share As RemotePeerBrowserShare, ct As CancellationToken) As Task(Of RemotePeerAttachResult) Implements IRemotePeerBrowseHost.EnsureAttachedAsync
            Dim peer As ViewerPeerContext = Nothing
            If share Is Nothing OrElse Not _peerByKey.TryGetValue(share.Key, peer) Then
                Return RemotePeerAttachResult.Failed(ExchangeResourceText.AttachFailure(ExchangeAttachOutcome.Unusable))
            End If

            Dim existing As ResourceDescriptor = ResourceOrigin.FindByExchangeId(ResourceRegistry.Load(), share.Row.ResourceId, peer.EntryId)
            If existing IsNot Nothing Then
                Return RemotePeerAttachResult.Ok(existing)
            End If

            If Not share.Row.IsAttached Then
                Dim record As ExchangeResourceRecord = peer.RecordOf(share.Row.ResourceId)
                If record Is Nothing Then
                    Return RemotePeerAttachResult.Failed(ExchangeResourceText.AttachFailure(ExchangeAttachOutcome.Unusable))
                End If
                If ExchangeAttach.NeedsPinEnrollment(record) AndAlso peer.SignInCuresMissingAccess Then
                    Return RemotePeerAttachResult.Failed(ExchangeResourceText.AttachFailure(ExchangeAttachOutcome.SignInAgain))
                End If

                Dim failure As ResourceFailure = Nothing
                Dim outcome As ExchangeAttachOutcome
                If record.IsProtected Then
                    Dim key As New ResourceDescriptor With {.ExchangeEntryId = peer.EntryId, .ExchangeResourceId = share.Row.ResourceId}
                    Dim pin As String = ResourcePinMemory.GetPin(key)
                    If pin IsNot Nothing Then
                        outcome = Await peer.Sync.AttachAsync(record, peer.DeviceName, ct, pin, Sub(f) failure = f)
                        If ExchangeSync.ShouldRetryPin(True, outcome, failure) Then
                            ResourcePinMemory.Forget(key)
                            pin = Nothing
                        End If
                    End If
                    If pin Is Nothing Then
                        Dim check As Func(Of String, CancellationToken, Task(Of String)) =
                            Async Function(candidate As String, promptToken As CancellationToken) As Task(Of String)
                                Dim pinFailure As ResourceFailure = Nothing
                                Dim pinOutcome As ExchangeAttachOutcome
                                Using linked As CancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(ct, promptToken)
                                    pinOutcome = Await peer.Sync.AttachAsync(record, peer.DeviceName, linked.Token, candidate,
                                                                             Sub(f) pinFailure = f).ConfigureAwait(False)
                                End Using
                                failure = pinFailure
                                outcome = pinOutcome
                                If pinOutcome = ExchangeAttachOutcome.Attached OrElse pinOutcome = ExchangeAttachOutcome.AlreadyAttached Then
                                    ResourcePinMemory.SetPin(key, candidate)
                                    Return Nothing
                                End If
                                If ExchangeSync.ShouldRetryPin(True, pinOutcome, pinFailure) Then ResourcePinMemory.Forget(key)
                                Return ExchangeResourceText.AttachFailure(True, pinOutcome, pinFailure)
                            End Function
                        If ResourcePinPromptUi.AskWithCheck(New PromptOwner(_ownerHandle), share.Row.Name, check) Is Nothing Then
                            Return RemotePeerAttachResult.Canceled()
                        End If
                    End If
                Else
                    outcome = Await peer.Sync.AttachAsync(record, peer.DeviceName, ct, Nothing, Sub(f) failure = f)
                End If

                If outcome <> ExchangeAttachOutcome.Attached AndAlso outcome <> ExchangeAttachOutcome.AlreadyAttached Then
                    Return RemotePeerAttachResult.Failed(ExchangeResourceText.AttachFailure(record.IsProtected, outcome, failure))
                End If
                ViewerCircleRuntime.Current.NotifyPeerFolderAttached()
                ViewerMainWindowDoor.ApplyResourceChanges(Array.Empty(Of String)())
            End If

            Dim resource As ResourceDescriptor = ResourceOrigin.FindByExchangeId(ResourceRegistry.Load(), share.Row.ResourceId, peer.EntryId)
            If resource Is Nothing Then
                Return RemotePeerAttachResult.Failed(ExchangeResourceText.AttachFailure(ExchangeAttachOutcome.NotStored))
            End If
            Return RemotePeerAttachResult.Ok(resource)
        End Function

        Public Function OpenBrowseConnectionAsync(share As RemotePeerBrowserShare, resource As ResourceDescriptor, ct As CancellationToken) As Task(Of RemotePeerBrowseConnection) Implements IRemotePeerBrowseHost.OpenBrowseConnectionAsync
            Return ViewerMainWindowDoor.ConnectResourceForBrowseAsync(resource, ct)
        End Function

        Public Function ReadLastPlace(entryId As String, deviceId As String) As ViewerPeerLocation Implements IRemotePeerBrowseHost.ReadLastPlace
            Return ViewerPeerLocationStore.TryLoad(entryId, deviceId)
        End Function

        Public Sub SaveLastPlace(entryId As String, deviceId As String, resourceId As String, remotePath As String, includeSubfolders As Boolean) Implements IRemotePeerBrowseHost.SaveLastPlace
            ViewerPeerLocationStore.Save(entryId, deviceId, resourceId, remotePath, includeSubfolders)
        End Sub

    End Class

    Private Shared Function NotFoundText(name As String, reason As ViewerPeerFolderReason) As String
        If Not ViewerCircleRuntime.HasOwnAccount() Then Return Localization.T("Войдите в учётную запись обмена в Share Manager - и здесь появятся папки ваших устройств.")
        If reason = ViewerPeerFolderReason.NoServer Then Return ReasonText(reason)
        Return Localization.TF("Устройство «{0}» не найдено в учётной записи обмена.", Localization.LtrValue(name))
    End Function

    Private Shared Function ReasonText(reason As ViewerPeerFolderReason) As String
        Select Case reason
            Case ViewerPeerFolderReason.NoServer
                Return Localization.T("Нет связи с сервером обмена. Список появится, когда связь восстановится.")
            Case ViewerPeerFolderReason.Offline
                Return ExchangeResourceText.AttachFailure(ExchangeAttachOutcome.NoAccess)
            Case ViewerPeerFolderReason.SharePaused
                Return ExchangeResourceText.SharePaused()
            Case ViewerPeerFolderReason.Unsupported
                Return ExchangeResourceText.AttachFailure(ExchangeAttachOutcome.Unusable)
            Case Else
                Return ExchangeResourceText.NoFolders()
        End Select
    End Function

    ''' <summary>The dialog with no rows: the computer's name over the reason.</summary>
    Friend Shared Function MessageDialog(deviceName As String, message As String) As QuestionDialog
        Return New QuestionDialog(DialogId, deviceName, message) With {
            .Severity = Tone.Warning,
            .Answers = New DialogAnswer() {
                New DialogAnswer("cancel", Localization.T("Закрыть"), AnswerRole.Cancel) With {.IsDefault = True}}}
    End Function

    ''' <summary>FMSWIN-1447: a folder that will not open is answered like every other reason - in the middle of the window,
    ''' under the computer's name. The connect runs on after <see cref="RunAsync"/> has returned.</summary>
    Private Shared Async Sub ShowOpenFailure(deviceName As String,
                                             message As String,
                                             show As Func(Of DialogSpec, Task(Of DialogOutcome)),
                                             ct As CancellationToken)
        Try
            If Not ct.IsCancellationRequested Then Await show(MessageDialog(deviceName, message))
        Catch ex As Exception
            AppFileLogger.LogException("Open files: showing why the folder did not open", ex)
        End Try
    End Sub

    Private NotInheritable Class PromptOwner
        Implements IWin32Window

        Friend Sub New(handle As IntPtr)
            Me.Handle = handle
        End Sub

        Public ReadOnly Property Handle As IntPtr Implements IWin32Window.Handle

    End Class

End Class
#End If
