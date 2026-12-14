#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Diagnostics
Imports System.Linq
Imports System.Threading.Tasks
Imports Sza.UiKit.Model

''' <summary>Slice 23-J: the rules and the runners of the file commands. A rule returns Nothing when the command may
''' run, else the reason the disabled command shows; a runner never ends without a visible effect or a said reason.</summary>
Partial Friend NotInheritable Class FilePanelController

    Private _clipboard As ManagerSelectionClipboard
    Private _commandStarting As Boolean
    Private _statusIsRefusal As Boolean

    ''' <summary>What the panel's clipboard holds - the way and the count; empty while nothing is held.</summary>
    Friend ReadOnly Property ClipboardSummary As String
        Get
            If _clipboard Is Nothing Then Return ""
            Return Localization.TF("{0}: {1}",
                If(_clipboard.IsCut, Localization.T("Переместить"), Localization.T("Копировать")), _clipboard.Entries.Count)
        End Get
    End Property

    ' ---- rules ----

    Friend Shared Function NotHereText() As String
        Return Localization.T("Недоступно в этом окне")
    End Function

    Private Shared Function NothingSelectedText() As String
        Return Localization.T("Ничего не выбрано")
    End Function

    Private Shared Function BusyText() As String
        Return Localization.T("Идёт операция - дождитесь или нажмите Esc")
    End Function

    Private Shared Function PermissionOrLinkText(entries As IReadOnlyList(Of ManagerEntry)) As String
        Return ManagerCommandPlanner.ReasonText(If(entries.Any(Function(entry) entry.IsLink),
                                                   ManagerFailure.LinkOrRoot, ManagerFailure.Permission))
    End Function

    Private Function BatchBusy() As Boolean
        Return _host IsNot Nothing AndAlso _host.BatchBusy()
    End Function

    Friend ReadOnly Property IsBatchBusy As Boolean
        Get
            Return BatchBusy()
        End Get
    End Property

    Private Function IsBusyFor(pane As PaneModel) As Boolean
        Return _commandStarting OrElse BatchBusy() OrElse pane.IsListingBusy
    End Function

    Friend Function Allows(pane As PaneModel, kind As ManagerCommandKind) As Boolean
        Return pane IsNot Nothing AndAlso Allows(pane, kind, pane.SelectedEntries())
    End Function

    ''' <summary>The one capability projection (ManagerCommandPlanner.Allows) over what the pane knows now. An unknown or
    ''' refusing place allows nothing.</summary>
    Friend Function Allows(pane As PaneModel, kind As ManagerCommandKind, entries As IReadOnlyList(Of ManagerEntry)) As Boolean
        If pane Is Nothing OrElse Not pane.IsManagerMode OrElse pane.CurrentLocation Is Nothing Then Return False
        If IsBusyFor(pane) Then Return False
        Try
            Dim policy As ProviderCapabilities = pane.CurrentPolicy()
            Return policy IsNot Nothing AndAlso ManagerPolicyProjection.Allows(kind, policy, entries, pane.CurrentLocation)
        Catch ex As Exception
            ' A policy that cannot be projected (changed or locked resource) refuses.
            Return False
        End Try
    End Function

    Friend Function PlaceRefusal(pane As PaneModel) As String
        If pane Is Nothing OrElse Not pane.IsManagerMode Then Return Localization.T("Доступно в местах, а не в списке просмотра")
        If pane.CurrentLocation Is Nothing Then Return Localization.T("Это место недоступно")
        Return Nothing
    End Function

    Friend Function KindRefusal(pane As PaneModel, kind As ManagerCommandKind,
                                Optional exactlyOne As Boolean = False) As String
        Dim place As String = PlaceRefusal(pane)
        If place IsNot Nothing Then Return place
        Dim entries As List(Of ManagerEntry) = pane.SelectedEntries()
        If entries.Count = 0 AndAlso kind <> ManagerCommandKind.CreateDirectory Then Return NothingSelectedText()
        If IsBusyFor(pane) Then Return BusyText()
        If exactlyOne AndAlso entries.Count > 1 Then Return Localization.T("Выберите один объект")
        If Allows(pane, kind, entries) Then Return Nothing
        Return PermissionOrLinkText(entries)
    End Function

    Friend Shared Function OpenRefusal(context As CommandContext) As String
        Dim count As Integer = If(context?.SelectedKeys Is Nothing, 0, context.SelectedKeys.Count)
        If count = 0 Then Return NothingSelectedText()
        If count > 1 Then Return Localization.T("Выберите один объект")
        Return Nothing
    End Function

    Friend Function PasteRefusal(pane As PaneModel) As String
        Dim place As String = PlaceRefusal(pane)
        If place IsNot Nothing Then Return place
        If _clipboard Is Nothing Then Return Localization.T("Буфер пуст")
        If IsBusyFor(pane) Then Return BusyText()
        If Not pane.DestinationWritable() Then Return ManagerCommandPlanner.ReasonText(ManagerFailure.Permission)
        Return Nothing
    End Function

    ''' <summary>Triage delete is the viewer queue's own command and stays enabled: an empty selection is said when it
    ''' runs.</summary>
    Friend Function DeleteRefusal(pane As PaneModel) As String
        If pane IsNot Nothing AndAlso Not pane.IsManagerMode Then Return Nothing
        Return KindRefusal(pane, ManagerCommandKind.Delete)
    End Function

    Friend Function UndoRefusal() As String
        If _commandStarting OrElse BatchBusy() Then Return BusyText()
        If _host Is Nothing OrElse Not _host.UndoAvailable() Then Return Localization.T("Нечего отменять")
        Return Nothing
    End Function

    Private Function HostRefusal() As String
        Return If(_host Is Nothing, NotHereText(), Nothing)
    End Function

    ''' <summary>Move or copy into a chosen folder.</summary>
    Friend Function ToFolderRefusal(pane As PaneModel, kind As ManagerCommandKind) As String
        Return If(KindRefusal(pane, kind), HostRefusal())
    End Function

    Friend Function NewFolderRefusal(pane As PaneModel) As String
        Return If(KindRefusal(pane, ManagerCommandKind.CreateDirectory), HostRefusal())
    End Function

    ''' <summary>A ZIP reads the selection, so it is admitted as a copy of it.</summary>
    Friend Function ZipRefusal(pane As PaneModel) As String
        Return If(KindRefusal(pane, ManagerCommandKind.Copy), HostRefusal())
    End Function

    Friend Function ExtractRefusal(pane As PaneModel) As String
        Dim place As String = PlaceRefusal(pane)
        If place IsNot Nothing Then Return place
        Dim entries As List(Of ManagerEntry) = pane.SelectedEntries()
        If entries.Count = 0 Then Return NothingSelectedText()
        If IsBusyFor(pane) Then Return BusyText()
        Dim archive As String = ManagerArchiveRules.ExtractRefusal(entries)
        If archive IsNot Nothing Then Return archive
        If ManagerArchiveRules.Allowed(True, Allows(pane, ManagerCommandKind.Copy, entries), entries, pane.DestinationWritable()) Then Return Nothing
        Return PermissionOrLinkText(entries)
    End Function

    Private Function OnePlaceEntryRefusal(pane As PaneModel) As String
        Dim place As String = PlaceRefusal(pane)
        If place IsNot Nothing Then Return place
        Dim count As Integer = pane.SelectedEntries().Count
        If count = 0 Then Return NothingSelectedText()
        If count > 1 Then Return Localization.T("Выберите один объект")
        Return Nothing
    End Function

    Friend Function RevealRefusal(pane As PaneModel) As String
        Dim refusal As String = OnePlaceEntryRefusal(pane)
        If refusal IsNot Nothing Then Return refusal
        If pane.CurrentLocation.Place.IsRemotePosix Then Return ManagerCommandPlanner.ReasonText(ManagerFailure.Permission)
        Return Nothing
    End Function

    Friend Function PropertiesRefusal(pane As PaneModel) As String
        Return OnePlaceEntryRefusal(pane)
    End Function

    Friend Function CompareCandidates(pane As PaneModel) As List(Of PhotoCompareCandidate)
        Dim candidates As New List(Of PhotoCompareCandidate)()
        If pane Is Nothing Then Return candidates
        If pane.IsManagerMode Then
            Dim location As ManagerLocation = pane.CurrentLocation
            Dim isLocalPlace As Boolean = location IsNot Nothing AndAlso location.Place IsNot Nothing AndAlso
                                          location.Place.Kind = ResourceKind.Local AndAlso
                                          String.IsNullOrEmpty(location.Place.ExchangeEntryId)
            For Each entry As ManagerEntry In pane.SelectedEntries()
                candidates.Add(New PhotoCompareCandidate(entry.DiskPath, entry.IsDirectory, entry.IsLink, isLocalPlace))
            Next
            Return candidates
        End If
        Dim isTriageLocal As Boolean = pane.TriageIsLocalDisk
        For Each row As PanelFileRow In pane.SelectedTriageRows()
            candidates.Add(New PhotoCompareCandidate(row.Path, row.IsDirectory, row.IsLink, isTriageLocal))
        Next
        Return candidates
    End Function

    Friend Function CompareRefusal(pane As PaneModel) As String
        If pane Is Nothing Then Return PhotoComparePolicy.RefusalText(PhotoCompareEligibility.WrongCount)
        If IsBusyFor(pane) Then Return BusyText()
        Dim refusal As String = PhotoComparePolicy.RefusalText(PhotoComparePolicy.Evaluate(CompareCandidates(pane)))
        If refusal IsNot Nothing Then Return refusal
        Return HostRefusal()
    End Function

    Friend Sub RunCompare(pane As PaneModel, session As IPageSession)
        Dim refusal As String = CompareRefusal(pane)
        If refusal IsNot Nothing Then
            Refuse(refusal)
            Return
        End If
        Dim candidates As List(Of PhotoCompareCandidate) = CompareCandidates(pane)
        If candidates.Count <> 2 Then
            Refuse(PhotoComparePolicy.RefusalText(PhotoCompareEligibility.WrongCount))
            Return
        End If
        _host?.ShowPhotoCompare(OwnerOf(session), candidates(0).Path, candidates(1).Path)
    End Sub

    Friend Function SelectAllRefusal(pane As PaneModel) As String
        If pane IsNot Nothing AndAlso pane.VisibleRows().Count > 0 Then Return Nothing
        If pane IsNot Nothing AndAlso pane.ListModel.Rows.Count > 0 Then Return Localization.T("Нет файлов по фильтру")
        Return If(pane IsNot Nothing AndAlso pane.IsManagerMode, Localization.T("Папка пуста"), Localization.T("Список просмотра пуст"))
    End Function

    ''' <summary>The parents «Переместить в» and «Копировать в» work in both modes and need a selection only.</summary>
    Friend Function SlotParentRefusal(pane As PaneModel) As String
        If pane Is Nothing Then Return NothingSelectedText()
        Dim count As Integer = If(pane.IsManagerMode, pane.SelectedEntries().Count, pane.SelectedTriagePaths().Count)
        Return If(count = 0, NothingSelectedText(), Nothing)
    End Function

    ' ---- invocation and status ----

    ''' <summary>Runs a command by id the way a key does: a disabled one puts its reason into the status line.</summary>
    Friend Async Function InvokeAsync(commandId As String, Optional pane As PaneModel = Nothing) As Task
        Dim target As PaneModel = If(pane, _activePane)
        Dim command As KitCommand = FindCommand(Commands(target), commandId)
        If command Is Nothing Then Return
        Dim context As CommandContext = ActiveContext()
        If command.CanRun IsNot Nothing AndAlso Not command.CanRun.Invoke(context) Then
            Refuse(command.DisabledReason?.Invoke(context))
            Return
        End If
        Await command.Run.Invoke(context)
    End Function

    ''' <summary>A running batch keeps the window, its mode and the viewer's file where they are: True after saying so.</summary>
    Friend Function RefusedByBatch() As Boolean
        If _host Is Nothing OrElse Not _host.BatchIsRunning Then Return False
        Refuse(BusyText())
        Return True
    End Function

    ''' <summary>What the window asks before the person closes it.</summary>
    Friend Function MayClose() As Boolean
        Return Not RefusedByBatch()
    End Function

    ''' <summary>A refusal stays in the status line until the selection changes.</summary>
    Friend Sub Refuse(text As String)
        If String.IsNullOrEmpty(text) Then Return
        SetStatus(text, Tone.Warning)
        _statusIsRefusal = True
        ' A running operation covers the notice, so the refusal is said in its detail until the next progress.
        _runSink?.Report(FilePanelStatus.FractionOf(Me), text)
    End Sub

    Private Sub ShowHostMessage()
        If _host Is Nothing Then Return
        Dim message As NotifyMessage = _host.StatusMessageNow
        If Not String.IsNullOrEmpty(message.Text) Then
            SetStatus(message.Text, ToneOf(message.Level))
            _statusIsRefusal = True
        End If
    End Sub

    Private Shared Function OwnerOf(session As IPageSession) As IntPtr
        Return If(session Is Nothing, IntPtr.Zero, session.OwnerHandle)
    End Function

    ''' <summary>One command is captured at a time; the flag disables the rest until it is handed over.</summary>
    Private Async Function GuardedAsync(label As String, body As Func(Of Task)) As Task
        If _commandStarting Then
            Refuse(BusyText())
            Return
        End If
        _commandStarting = True
        RaiseStateChanged()
        Try
            Await body.Invoke()
        Catch ex As OperationCanceledException
        Catch ex As Exception
            AppFileLogger.LogException(label, ex)
            If Not _disposed Then SetStatus(FailureText.Describe(ex), Tone.Danger)
        Finally
            _commandStarting = False
            RaiseStateChanged()
        End Try
    End Function

    ''' <summary>The one door. It owns the request from here on and disposes it even when it refuses. Returns the
    ''' refusal text, Nothing when the run started.</summary>
    Private Async Function SendAsync(request As ManagerCommandRequest, session As IPageSession,
                                     Optional archive As ManagerArchiveOptions = Nothing) As Task(Of String)
        Dim kind As ManagerCommandKind = request.Kind
        Dim started As Boolean = Await _host.StartManagerCommandAsync(OwnerOf(session), request, archive)
        If started Then
            If Not _disposed Then
                ClearStatus()
                TrackRun(If(archive Is Nothing, RunCaption(kind),
                            If(archive.Extract, Localization.T("Распаковать здесь"), Localization.T("Создать ZIP"))))
            End If
            Return Nothing
        End If
        Dim said As String = _host.StatusLineText
        Return If(String.IsNullOrEmpty(said), Nothing, said)
    End Function

    ''' <summary>Captures both endpoints and hands one request to the queue. A command that asked first passes the
    ''' facts it took before its dialog opened.</summary>
    Private Async Function TransferAsync(pane As PaneModel, kind As ManagerCommandKind,
                                         entries As IReadOnlyList(Of ManagerEntry), destinationLocation As ManagerLocation,
                                         leaf As String, session As IPageSession,
                                         Optional facts As CommandFacts = Nothing,
                                         Optional archive As ManagerArchiveOptions = Nothing) As Task(Of String)
        If _host Is Nothing Then Return NotHereText()
        Dim location As ManagerLocation = If(facts Is Nothing, pane.CurrentLocation, facts.Location)
        Dim generation As Integer = If(facts Is Nothing, pane.Generation, facts.Generation)
        Dim problem As String = Nothing
        Await GuardedAsync("FilePanel manager command",
            Async Function() As Task
                If location.Place.NeedsConnection OrElse (destinationLocation IsNot Nothing AndAlso destinationLocation.Place.NeedsConnection) Then
                    SetStatus(ManagerListingText.PreparingFilesStatus(0), Tone.Neutral)
                End If
                Dim source As ManagerEndpointLease = Nothing
                Dim destination As ManagerEndpointLease = Nothing
                Try
                    source = Await pane.CaptureEndpointAsync(location)
                    If destinationLocation IsNot Nothing Then destination = Await pane.CaptureEndpointAsync(destinationLocation)
                    If _disposed OrElse Not pane.IsManagerMode Then Return
                    Dim request As ManagerCommandRequest = ManagerCommandLauncher.BuildRequest(
                        kind, location, generation, entries, source, destination,
                        If(destinationLocation Is Nothing, "", destinationLocation.DirectoryPath), leaf, Preferences())
                    source = Nothing
                    destination = Nothing
                    problem = Await SendAsync(request, session, archive)
                Finally
                    source?.Dispose()
                    destination?.Dispose()
                End Try
            End Function)
        Return problem
    End Function

    ' ---- runners ----

    ''' <summary>Copy or cut into the panel's own selection clipboard; it is never exported to the shell.</summary>
    Friend Async Function CaptureSelectionAsync(pane As PaneModel, cut As Boolean) As Task
        Dim refusal As String = KindRefusal(pane, If(cut, ManagerCommandKind.Move, ManagerCommandKind.Copy))
        If refusal IsNot Nothing Then
            Refuse(refusal)
            Return
        End If
        Dim location As ManagerLocation = pane.CurrentLocation
        Dim generation As Integer = pane.Generation
        Dim entries As List(Of ManagerEntry) = pane.SelectedEntries()
        Await GuardedAsync("FilePanel selection capture",
            Async Function() As Task
                Dim source As ManagerEndpointLease = Nothing
                Try
                    source = Await pane.CaptureEndpointAsync(location)
                    If _disposed OrElse Not pane.IsManagerMode Then Return
                    _clipboard?.Dispose()
                    _clipboard = New ManagerSelectionClipboard(location, generation, entries, source, cut)
                    source = Nothing
                    For Each shown As PaneModel In New PaneModel() {_paneA, _paneB}
                        shown.UpdateStatusText(shown.SelectedCount)
                    Next
                    SetStatus(ClipboardSummary, Tone.Neutral)
                Finally
                    source?.Dispose()
                End Try
            End Function)
    End Function

    Friend Async Function PasteAsync(pane As PaneModel, session As IPageSession) As Task
        Dim refusal As String = PasteRefusal(pane)
        If refusal IsNot Nothing Then
            Refuse(refusal)
            Return
        End If
        Dim clipboard As ManagerSelectionClipboard = _clipboard
        Dim location As ManagerLocation = pane.CurrentLocation
        Await GuardedAsync("FilePanel paste",
            Async Function() As Task
                Dim destination As ManagerEndpointLease = Nothing
                Try
                    destination = Await pane.CaptureEndpointAsync(location)
                    If _disposed OrElse Not pane.IsManagerMode OrElse clipboard IsNot _clipboard Then Return
                    Dim request As ManagerCommandRequest = clipboard.Paste(destination, location.DirectoryPath,
                                                                           Preferences().NameCollisionPolicy)
                    destination = Nothing
                    Refuse(Await SendAsync(request, session))
                Finally
                    destination?.Dispose()
                End Try
            End Function)
    End Function

    ''' <summary>Manager mode hands one request to the queue; triage hands the paths to the viewer's batch queue, which
    ''' has no permanent delete of its own.</summary>
    Friend Async Function DeleteAsync(pane As PaneModel, permanent As Boolean, session As IPageSession) As Task
        If Not pane.IsManagerMode Then
            Dim paths As List(Of String) = pane.SelectedTriagePaths()
            If paths.Count = 0 Then
                Refuse(NothingSelectedText())
                Return
            End If
            Await StartTriageBatchAsync(paths, BatchIntent.Delete, 0, session)
            Return
        End If
        Dim kind As ManagerCommandKind = If(permanent, ManagerCommandKind.DeletePermanently, ManagerCommandKind.Delete)
        Dim refusal As String = KindRefusal(pane, kind)
        If refusal IsNot Nothing Then
            Refuse(refusal)
            Return
        End If
        Refuse(Await TransferAsync(pane, kind, pane.SelectedEntries(), Nothing, "", session))
    End Function

    Private Async Function StartTriageBatchAsync(paths As IReadOnlyList(Of String), intent As BatchIntent, slot As Integer,
                                                 session As IPageSession) As Task
        If _host Is Nothing Then
            Refuse(NotHereText())
            Return
        End If
        ClearStatus()
        Await GuardedAsync("FilePanel batch",
            Async Function() As Task
                Dim started As Boolean = Await _host.StartBatchAsync(OwnerOf(session), paths, intent, slot)
                If _disposed Then Return
                If started Then
                    TrackRun(RunCaption(intent))
                ElseIf _host.BatchIsRunning Then
                    Refuse(BusyText())
                Else
                    ShowHostMessage()
                End If
            End Function)
    End Function

    ''' <summary>Move or copy of the selection into slot folder <paramref name="slot"/> (1..10, 10 is the key 0).</summary>
    Friend Async Function RunSlotAsync(pane As PaneModel, slot As Integer, copy As Boolean, session As IPageSession) As Task
        If pane Is Nothing OrElse _host Is Nothing Then Return
        Dim refusal As String = SlotParentRefusal(pane)
        If refusal IsNot Nothing Then
            Refuse(refusal)
            Return
        End If
        If Not pane.IsManagerMode Then
            Await StartTriageBatchAsync(pane.SelectedTriagePaths(), If(copy, BatchIntent.CopyToSlot, BatchIntent.MoveToSlot), slot, session)
            Return
        End If
        Dim kind As ManagerCommandKind = If(copy, ManagerCommandKind.Copy, ManagerCommandKind.Move)
        refusal = KindRefusal(pane, kind)
        If refusal IsNot Nothing Then
            Refuse(refusal)
            Return
        End If
        Dim resolved As ManagerAddressResult = ManagerAddress.Resolve(_host.SlotDestination(slot), _resources)
        If resolved.Kind <> ManagerAddressKind.Ok Then
            Refuse(Localization.T("Папка назначения недоступна"))
            Return
        End If
        Refuse(Await TransferAsync(pane, kind, pane.SelectedEntries(), resolved.Location, "", session))
    End Function

    ''' <summary>A digit key: a top-row or numeric-pad digit moves, Shift with a top-row digit copies. False when the key
    ''' is no slot key.</summary>
    Friend Async Function HandleSlotKeyAsync(pane As PaneModel, virtualKey As Integer, shift As Boolean,
                                             session As IPageSession) As Task(Of Boolean)
        Dim topRow As Boolean = False
        Dim slot As Integer = PanelKeys.SlotFromVirtualKey(virtualKey, topRow)
        If slot < 1 Then Return False
        Await RunSlotAsync(pane, slot, shift AndAlso topRow, session)
        Return True
    End Function

    ''' <summary>The cell editor's commit: Nothing when the rename was handed over, else the problem to show.</summary>
    Friend Async Function RenameAsync(pane As PaneModel, rowKey As String, newName As String) As Task(Of String)
        Dim entry As ManagerEntry = pane.EntryOf(rowKey)
        If entry Is Nothing OrElse pane.CurrentLocation Is Nothing Then Return ManagerCommandPlanner.ReasonText(ManagerFailure.SourceChanged)
        If String.Equals(entry.Name, newName, StringComparison.Ordinal) Then Return Nothing
        If IsBusyFor(pane) Then Return BusyText()
        If Not Allows(pane, ManagerCommandKind.Rename, New ManagerEntry() {entry}) Then Return PermissionOrLinkText(New ManagerEntry() {entry})
        If Not ManagerCommandPlanner.ValidLeaf(pane.CurrentLocation.Place.Kind, newName) Then Return ManagerCommandPlanner.ReasonText(ManagerFailure.InvalidName)
        Return Await TransferAsync(pane, ManagerCommandKind.Rename, New ManagerEntry() {entry}, Nothing, newName, _session)
    End Function

    Friend Async Function ExtractAsync(pane As PaneModel, session As IPageSession) As Task
        Dim refusal As String = ExtractRefusal(pane)
        If refusal IsNot Nothing Then
            Refuse(refusal)
            Return
        End If
        Dim location As ManagerLocation = pane.CurrentLocation
        Dim generation As Integer = pane.Generation
        Dim entries As List(Of ManagerEntry) = pane.SelectedEntries()
        Await GuardedAsync("FilePanel extract",
            Async Function() As Task
                Dim source As ManagerEndpointLease = Nothing
                Dim destination As ManagerEndpointLease = Nothing
                Try
                    source = Await pane.CaptureEndpointAsync(location)
                    destination = Await pane.CaptureEndpointAsync(location)
                    If _disposed OrElse Not pane.IsManagerMode Then Return
                    Dim prefs As ModernViewerPreferences = Preferences()
                    Dim request As New ManagerCommandRequest(ManagerCommandKind.Copy, location, generation, entries, source, destination,
                                                             location.DirectoryPath, "", prefs.NameCollisionPolicy,
                                                             prefs.ConfirmDelete, prefs.DeleteToRecycleBin)
                    source = Nothing
                    destination = Nothing
                    Refuse(Await SendAsync(request, session, New ManagerArchiveOptions With {.Extract = True}))
                Finally
                    source?.Dispose()
                    destination?.Dispose()
                End Try
            End Function)
    End Function

    ''' <summary>A local file opens the viewer's file details; a folder or a remote file shows what the provider says.</summary>
    Friend Async Function PropertiesAsync(pane As PaneModel, session As IPageSession) As Task
        Dim refusal As String = PropertiesRefusal(pane)
        If refusal IsNot Nothing Then
            Refuse(refusal)
            Return
        End If
        Dim entry As ManagerEntry = pane.SelectedEntries()(0)
        Dim location As ManagerLocation = pane.CurrentLocation
        If Not entry.IsDirectory AndAlso Not location.Place.IsRemotePosix Then
            _host?.ShowLocalProperties(OwnerOf(session), entry.DiskPath)
            Return
        End If
        Dim dialog As QuestionDialog = Nothing
        Await GuardedAsync("FilePanel properties",
            Async Function() As Task
                Using lease As ManagerEndpointLease = Await pane.CaptureEndpointAsync(location)
                    Dim metadata As ResourceEntry = Await Task.Run(Function() ManagerTreePlan.RequireEntry(lease, entry.ProviderPath))
                    dialog = FilePanelCommands.PropertiesDialog(entry.Name, metadata.FullPath,
                                                                If(metadata.IsDirectory, -1L, metadata.Length),
                                                                metadata.LastWriteUtc.ToLocalTime())
                End Using
            End Function)
        If dialog IsNot Nothing AndAlso session IsNot Nothing AndAlso Not _disposed Then Await session.ShowAsync(dialog)
    End Function

    Friend Sub Reveal(pane As PaneModel)
        Dim refusal As String = RevealRefusal(pane)
        If refusal IsNot Nothing Then
            Refuse(refusal)
            Return
        End If
        Dim entry As ManagerEntry = pane.SelectedEntries()(0)
        Try
            Process.Start(New ProcessStartInfo("explorer.exe") With {.UseShellExecute = True,
                .Arguments = "/select,""" & entry.ProviderPath & """"})
        Catch ex As Exception
            AppFileLogger.LogException("FilePanel reveal", ex)
            SetStatus(FailureText.Describe(ex), Tone.Danger)
        End Try
    End Sub

    Friend Sub UndoLast()
        Dim refusal As String = UndoRefusal()
        If refusal IsNot Nothing Then
            Refuse(refusal)
            Return
        End If
        ClearStatus()
        _host.Undo()
        If _host.BatchIsRunning Then
            TrackRun(Localization.T("Отменить"))
        Else
            ShowHostMessage()
        End If
        RaiseStateChanged()
    End Sub

    Friend Sub OpenSettings()
        _host?.OpenSettings(FileSettingsTarget.FileManager)
    End Sub


    Private Sub DisposeClipboard()
        Try
            _clipboard?.Dispose()
        Catch ex As Exception
            AppFileLogger.LogException("FilePanel clipboard release", ex)
        End Try
        _clipboard = Nothing
    End Sub

End Class

''' <summary>Slice 23-J: what the commands read from one pane.</summary>
Partial Friend NotInheritable Class PaneModel

    Private _selectedKeys As IReadOnlyList(Of String) = Array.Empty(Of String)()
    Private _selectAll As Action
    Private _beginRename As Action(Of String)
    Private _syncSelection As Action
    Private _clearSelection As Action

    Friend ReadOnly Property Controller As FilePanelController
        Get
            Return _controller
        End Get
    End Property

    Friend Sub BindList(selectAll As Action, beginRename As Action(Of String))
        _selectAll = selectAll
        _beginRename = beginRename
    End Sub

    ''' <summary>sync: read the selection off the list again after its rows changed; clear: drop it.</summary>
    Friend Sub BindSelection(sync As Action, clear As Action)
        _syncSelection = sync
        _clearSelection = clear
    End Sub

    Friend Sub ClearSelection()
        _clearSelection?.Invoke()
    End Sub

    Friend Sub SetSelection(keys As IReadOnlyList(Of String))
        _selectedKeys = If(keys Is Nothing, DirectCast(Array.Empty(Of String)(), IReadOnlyList(Of String)), keys.ToArray())
    End Sub

    Friend Sub SelectAll()
        _selectAll?.Invoke()
    End Sub

    ''' <summary>Drops the column sort: the rows come back in the order the viewer (or the listing) gave them.</summary>
    Friend Sub ShowViewingOrder()
        _listModel.SetSort(PanelSortColumn.None, False)
        If _refreshListAsync IsNot Nothing Then
            Dim unused = _refreshListAsync.Invoke()
        End If
    End Sub

    ''' <summary>Nothing when the typed name may be used: unchanged, or a valid leaf for the place.</summary>
    Friend Function CheckName(currentName As String, typed As String) As String
        If String.Equals(currentName, typed, StringComparison.Ordinal) Then Return Nothing
        Dim location As ManagerLocation = _nav.Current
        If Not _isManagerMode OrElse location Is Nothing Then Return _controller.PlaceRefusal(Me)
        If ManagerCommandPlanner.ValidLeaf(location.Place.Kind, typed) Then Return Nothing
        Return ManagerCommandPlanner.ReasonText(ManagerFailure.InvalidName)
    End Function

    ''' <summary>False when no list is bound to edit in.</summary>
    Friend Function BeginRename(rowKey As String) As Boolean
        If _beginRename Is Nothing OrElse String.IsNullOrEmpty(rowKey) Then Return False
        _beginRename.Invoke(rowKey)
        Return True
    End Function

    Friend Function EntryOf(rowKey As String) As ManagerEntry
        Dim entry As ManagerEntry = Nothing
        If Not _isManagerMode OrElse rowKey Is Nothing OrElse Not _entryByIdentity.TryGetValue(rowKey, entry) Then Return Nothing
        Return entry
    End Function

    Friend Function SelectedEntries() As List(Of ManagerEntry)
        Return _selectedKeys.Select(Function(key) EntryOf(key)).Where(Function(entry) entry IsNot Nothing).ToList()
    End Function

    Friend Function SingleSelectedKey() As String
        Return _selectedKeys.FirstOrDefault(Function(key) EntryOf(key) IsNot Nothing)
    End Function

    Friend Function SelectedTriagePaths() As List(Of String)
        If _isManagerMode Then Return New List(Of String)()
        Return _selectedKeys.Select(Function(key) _listModel.Find(key)).Where(Function(row) row IsNot Nothing).
            Select(Function(row) row.Path).ToList()
    End Function

    Friend Function SelectedTriageRows() As List(Of PanelFileRow)
        If _isManagerMode Then Return New List(Of PanelFileRow)()
        Return _selectedKeys.Select(Function(key) _listModel.Find(key)).Where(Function(row) row IsNot Nothing).ToList()
    End Function

    Friend ReadOnly Property Generation As Integer
        Get
            Return If(_browser Is Nothing, 0, _browser.Generation)
        End Get
    End Property

    ''' <summary>The projected capabilities of the current place, Nothing while it is unknown. Throws when the projection
    ''' refuses the resource.</summary>
    Friend Function CurrentPolicy() As ProviderCapabilities
        Dim location As ManagerLocation = _nav.Current
        If location Is Nothing OrElse _browser Is Nothing Then Return Nothing
        Dim caps As ProviderCapabilities = _browser.KnownCapabilities(location.Place)
        If caps Is Nothing OrElse Not location.Place.NeedsConnection Then Return caps
        ' A resource locked, made read-only or removed since the window opened counts at once.
        Return ManagerPolicyProjection.Project(location.Place, caps, _controller.LoadResourcesForOpener(), _controller.ExchangeAdapter,
                                               _browser.ConnectedDescriptor(location.Place), False)
    End Function

    Friend Function DestinationWritable() As Boolean
        Try
            Dim policy As ProviderCapabilities = CurrentPolicy()
            Return policy IsNot Nothing AndAlso policy.CanWrite
        Catch ex As Exception
            Return False
        End Try
    End Function

    Friend Function CaptureEndpointAsync(location As ManagerLocation) As Task(Of ManagerEndpointLease)
        EnsureBrowser()
        _controller.PrimeCredential(location.Place)
        Return ManagerEndpointCapture.CaptureAsync(location.Place, _browser, AddressOf _controller.LoadResourcesForOpener,
                                                   _controller.ExchangeAdapter)
    End Function

End Class
#End If
