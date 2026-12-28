#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows.Input
Imports Sza.UiKit.Model
Imports Sza.UiKit.Shell

''' <summary>Slice 23-L: the running operation, its last report, and what the window status line and the recipient
''' legend read. A run started here lives in the kit's status operation, so both panes stay usable.</summary>
Partial Friend NotInheritable Class FilePanelController

    ''' <summary>The recipients or their state may have changed.</summary>
    Friend Event LegendChanged As EventHandler

    Private _operation As BatchProgressEventArgs
    Private _operationIsArchive As Boolean
    Private _preparingFiles As Boolean
    Private _stopping As Boolean
    Private _lastReport As BatchReport
    Private _runEnded As TaskCompletionSource(Of Boolean)
    Private _runSink As IProgressSink
    Private _cancelCommand As KitCommand
    Private _reportCommand As KitCommand
    Private _probeSlots As PanelSlot()
    Private Const GoneFlushMs As Long = 300
    Private ReadOnly _gonePaths As New List(Of String)()
    Private _goneFlushedAt As Long
    Private _runPane As PaneModel

    ''' <summary>Shift as the keyboard holds it when a chip is clicked.</summary>
    Friend Property ShiftHeld As Func(Of Boolean) = Function() (Keyboard.Modifiers And ModifierKeys.Shift) = ModifierKeys.Shift

    Friend ReadOnly Property Operation As BatchProgressEventArgs
        Get
            Return _operation
        End Get
    End Property

    Friend ReadOnly Property OperationIsArchive As Boolean
        Get
            Return _operationIsArchive
        End Get
    End Property

    Friend ReadOnly Property IsStopping As Boolean
        Get
            Return _stopping
        End Get
    End Property

    Friend ReadOnly Property LastReport As BatchReport
        Get
            Return _lastReport
        End Get
    End Property

    Friend ReadOnly Property HasUncleanReport As Boolean
        Get
            Return _lastReport IsNot Nothing AndAlso Not _lastReport.IsClean
        End Get
    End Property

    Friend Sub ClearLastReport()
        _lastReport = Nothing
    End Sub

    Friend ReadOnly Property OverrideText As String
        Get
            Return _statusOverrideText
        End Get
    End Property

    Friend ReadOnly Property OverrideTone As Tone
        Get
            Return _statusOverrideTone
        End Get
    End Property

    ''' <summary>What the said line offers to do; Nothing for plain text.</summary>
    Friend ReadOnly Property OverrideCommand As KitCommand
        Get
            Return _statusOverrideCommand
        End Get
    End Property

    ' One instance each: the status band rebuilds its buttons only when the command object changes.
    Friend ReadOnly Property CancelCommand As KitCommand
        Get
            If _cancelCommand Is Nothing Then
                _cancelCommand = New KitCommand("files.cancel", Localization.T("Отмена"),
                    Function(context)
                        CancelOperation()
                        Return Task.CompletedTask
                    End Function)
            End If
            Return _cancelCommand
        End Get
    End Property

    Friend ReadOnly Property ReportCommand As KitCommand
        Get
            If _reportCommand Is Nothing Then
                _reportCommand = New KitCommand("files.report", Localization.T("Подробности"),
                    Function(context)
                        ShowLastReport()
                        Return Task.CompletedTask
                    End Function)
            End If
            Return _reportCommand
        End Get
    End Property

    Friend Function SlotOf(slot As Integer) As PanelSlot
        If _probeSlots IsNot Nothing Then Return _probeSlots(slot - 1)
        If _host Is Nothing Then
            Return New PanelSlot((slot Mod FilePanelLegend.SlotCount).ToString(Globalization.CultureInfo.InvariantCulture), "", "", Nothing)
        End If
        Return New PanelSlot(_host.SlotKeyLabel(slot), _host.SlotDestination(slot), _host.SlotCaption(slot), _host.SlotVerdictOf(slot))
    End Function

    Friend Sub EditRecipients()
        _host?.OpenSettings(FileSettingsTarget.Recipients)
        RaiseLegendChanged()
    End Sub

    Friend Sub RaiseLegendChanged()
        RaiseEvent LegendChanged(Me, EventArgs.Empty)
    End Sub

    ''' <summary>The file in hand is finished and the rest is not started; Esc and both cancel buttons come
    ''' here.</summary>
    Friend Sub CancelOperation()
        If _host Is Nothing OrElse (_operation Is Nothing AndAlso Not _host.BatchIsRunning) Then Return
        _stopping = True
        ReportToRun()
        _host.CancelBatch()
        RepaintStatus()
        RaiseStateChanged()
    End Sub

    Friend Sub ShowLastReport()
        If _host Is Nothing OrElse _lastReport Is Nothing Then Return
        _host.ShowBatchReport(OwnerOf(_session), _lastReport)
    End Sub

    ''' <summary>Makes the status band read the declared line again.</summary>
    Private Sub RepaintStatus()
        _session?.Notify("")
    End Sub

    ''' <summary>The window's own line ends in the active pane's counts, and the kit reads it only when told. What was
    ''' said stays: it is part of the declared line.</summary>
    Friend Sub PaneCountsChanged(pane As PaneModel)
        If Object.ReferenceEquals(pane, _activePane) Then RepaintStatus()
    End Sub

    ''' <summary>Puts a started run into the kit's status operation; the call does not wait for the run.</summary>
    Private Sub TrackRun(caption As String)
        If _disposed OrElse _session Is Nothing OrElse _host Is Nothing Then Return
        If _runEnded IsNot Nothing OrElse Not _host.BatchIsRunning Then Return
        Dim ended As New TaskCompletionSource(Of Boolean)()
        _runEnded = ended
        _runPane = _activePane
        _stopping = False
        _lastReport = Nothing
        Dim unused As Task = RunTrackedAsync(_session, caption, ended)
    End Sub

    Private Async Function RunTrackedAsync(session As IPageSession, caption As String,
                                           ended As TaskCompletionSource(Of Boolean)) As Task
        Try
            Await session.RunInStatusAsync(caption,
                Async Function(sink As IProgressSink, ct As CancellationToken) As Task
                    If Not Object.ReferenceEquals(_runEnded, ended) Then Return
                    _runSink = sink
                    ReportToRun()
                    ' The operation's own cancel button cancels the token; so does a closing window, which leaves
                    ' the batch running.
                    Using ct.Register(Sub()
                                          If Not session.Cancel.IsCancellationRequested Then CancelOperation()
                                      End Sub)
                        Await ended.Task
                    End Using
                End Function)
        Catch ex As OperationCanceledException
        Catch ex As Exception
            AppFileLogger.LogException("FilePanel batch status", ex)
        Finally
            ' A status operation that failed must not keep the next run from being shown.
            If Object.ReferenceEquals(_runEnded, ended) Then EndRun()
        End Try
    End Function

    Private Sub ReportToRun()
        If _runSink Is Nothing Then Return
        _runSink.Report(FilePanelStatus.FractionOf(Me), FilePanelStatus.OperationText(Me))
    End Sub

    Private Sub EndRun()
        Dim ended As TaskCompletionSource(Of Boolean) = _runEnded
        _runEnded = Nothing
        _runSink = Nothing
        ended?.TrySetResult(True)
    End Sub

    Private Sub ClearOperation()
        _operation = Nothing
        _operationIsArchive = False
        _stopping = False
    End Sub

    Private Sub ShowProgress(progress As BatchProgressEventArgs, archive As Boolean)
        Dim first As Boolean = _operation Is Nothing
        _operation = progress
        _operationIsArchive = archive
        _lastReport = Nothing
        If _runSink IsNot Nothing Then
            ReportToRun()
        Else
            RepaintStatus()
        End If
        If first Then RaiseStateChanged()
    End Sub

    Private Sub OnHostBatchProgress(sender As Object, e As BatchProgressEventArgs)
        If _disposed OrElse e Is Nothing Then Return
        FlushGoneWhenDue()
        ShowProgress(e, archive:=False)
    End Sub

    ''' <summary>An archive is read before its batch starts; Nothing ends that reading.</summary>
    Private Sub OnHostArchiveProgress(sender As Object, e As BatchProgressEventArgs)
        If _disposed Then Return
        If e IsNot Nothing Then
            ShowProgress(e, archive:=True)
            Return
        End If
        If Not _operationIsArchive Then Return
        ClearOperation()
        If _host Is Nothing OrElse Not _host.BatchIsRunning Then EndRun()
        RepaintStatus()
        RaiseStateChanged()
    End Sub

    ''' <summary>File list capture before a copy/move/delete starts; Nothing ends preparation.</summary>
    Private Sub OnHostPrepareProgress(sender As Object, e As BatchProgressEventArgs)
        If _disposed Then Return
        If e IsNot Nothing Then
            _preparingFiles = True
            _lastReport = Nothing
            Dim text As String = If(e.Total > 0,
                                    ManagerListingText.VerifyingFilesStatus(e.Index, e.Total),
                                    ManagerListingText.PreparingFilesStatus(e.Index))
            SetStatus(text, Tone.Neutral)
            Return
        End If
        If Not _preparingFiles Then Return
        _preparingFiles = False
        ClearStatus()
    End Sub

    ''' <summary>The triage rows follow the run: a file that has left its folder leaves the list now, not when the
    ''' run ends. A fast run is taken off in steps, so a long list is not rebuilt for every file.</summary>
    Private Sub OnHostBatchItemDone(sender As Object, e As BatchItemEventArgs)
        If _disposed Then Return
        Dim result As BatchItemResult = e?.Result
        If result Is Nothing OrElse result.State <> BatchItemState.Done OrElse result.Op Is Nothing Then Return
        Select Case result.Op.Kind
            Case FileOpKind.Move, FileOpKind.RecycleDelete, FileOpKind.Delete
                _gonePaths.Add(result.Op.Source)
                FlushGoneWhenDue()
        End Select
    End Sub

    Private Sub FlushGoneWhenDue()
        If Environment.TickCount64 - _goneFlushedAt >= GoneFlushMs Then FlushGone()
    End Sub

    Private Sub FlushGone()
        If _gonePaths.Count = 0 Then Return
        Dim gone As String() = _gonePaths.ToArray()
        _gonePaths.Clear()
        _goneFlushedAt = Environment.TickCount64
        For Each pane As PaneModel In New PaneModel() {_paneA, _paneB}
            Dim unused = pane.DropRowsAsync(gone)
        Next
    End Sub

    Private Sub OnHostBatchCompleted(sender As Object, e As BatchFinishedEventArgs)
        If _disposed Then Return
        Dim started As PaneModel = If(_runPane, _activePane)
        _runPane = Nothing
        ClearOperation()
        ClearStatus()
        _lastReport = e?.Report
        FlushGone()
        ' What was copied is done with.
        If _lastReport IsNot Nothing AndAlso _lastReport.Kind = BatchRunKind.Copy Then started?.ClearSelection()
        ' After an undo the files came back, so each pane reads its source again; so does a place that changed during
        ' the run. The selection is kept.
        Dim undone As Boolean = _lastReport IsNot Nothing AndAlso _lastReport.Kind = BatchRunKind.Undo
        For Each pane As PaneModel In New PaneModel() {_paneA, _paneB}
            Dim changed As Boolean = pane.RereadPending AndAlso pane.IsManagerMode
            pane.RereadPending = False
            If undone OrElse changed Then
                Dim unused = pane.ReReadAsync()
            End If
        Next
        RefreshPaneStatusLines()
        RaiseLegendChanged()
        RaiseStateChanged()
        RepaintStatus()
        EndRun()
    End Sub

    Private Shared Function RunCaption(kind As ManagerCommandKind) As String
        Select Case kind
            Case ManagerCommandKind.Copy : Return Localization.T("Копировать")
            Case ManagerCommandKind.Move : Return Localization.T("Переместить")
            Case ManagerCommandKind.Rename : Return Localization.T("Переименовать")
            Case ManagerCommandKind.CreateDirectory : Return Localization.T("Новая папка")
            Case Else : Return Localization.T("Удалить")
        End Select
    End Function

    Private Shared Function RunCaption(intent As BatchIntent) As String
        Select Case intent
            Case BatchIntent.CopyToSlot : Return Localization.T("Копировать")
            Case BatchIntent.MoveToSlot : Return Localization.T("Переместить")
            Case Else : Return Localization.T("Удалить")
        End Select
    End Function

    ''' <summary>The state a probe scene shows; every other scene starts clean and reads the host.</summary>
    Private Sub ApplyProbeOperation(state As String)
        ClearOperation()
        _lastReport = Nothing
        _probeSlots = FilePanelLegend.ProbeSlots(state)
        Select Case If(state, "")
            Case "operation", "busy"
                _operation = New BatchProgressEventArgs(2, 5, "IMG_0002.jpg", 3120450L, 15000000L)
                If String.Equals(state, "busy", StringComparison.Ordinal) Then SetStatus(BusyText(), Tone.Warning)
            Case "report"
                Dim report As New BatchReport With {.Kind = BatchRunKind.Move}
                report.Results.Add(New BatchItemResult With {.Path = "D:\Photos\2026\IMG_0001.jpg", .State = BatchItemState.Done})
                report.Results.Add(New BatchItemResult With {.Path = "D:\Photos\2026\IMG_0002.jpg", .State = BatchItemState.Failed,
                                                             .Detail = Localization.T("Папка назначения недоступна")})
                _lastReport = report
        End Select
        RefreshPaneStatusLines()
        RaiseLegendChanged()
        RepaintStatus()
    End Sub

End Class
#End If
