Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Diagnostics
Imports System.IO
Imports System.Linq
Imports System.Security
Imports System.Threading
Imports System.Threading.Tasks
Imports Sza.UiKit.Model

' The members the window W2 «Операции по расписанию» reads (ticket FMSWIN-0403, specification 14-sm-scheduled, slice 14-B).
'
' Every machine read of the page goes through one of these members, so a fixture replaces the read by a delegate and the
' facts never touch the registry or the engine's timers: the snapshot (with its running flags), the pause switch, the last
' failure and the clock. Nothing set means the live engine.
Partial Friend NotInheritable Class ManagerPageContext

    Private _scheduledRows As IReadOnlyList(Of ScheduledListRow)
    Private _scheduledLoadFailed As Boolean

    ''' <summary>Replaces <c>Engine.Snapshot()</c>; Nothing = the engine.</summary>
    Friend Property ReadScheduledSnapshot As Func(Of IReadOnlyList(Of ScheduledOperationState))
    ''' <summary>Replaces <c>Engine.Paused</c>; Nothing = the engine.</summary>
    Friend Property ReadSchedulePaused As Func(Of Boolean)
    ''' <summary>Replaces the write of <c>Engine.Paused</c>; Nothing = the engine.</summary>
    Friend Property WriteSchedulePaused As Action(Of Boolean)
    ''' <summary>Replaces <c>Engine.LastFailure</c>; Nothing = the engine.</summary>
    Friend Property ReadLastFailure As Func(Of ScheduledFailureInfo)
    ''' <summary>The clock the next-run texts are composed with; Nothing = <c>DateTime.Now</c>.</summary>
    Friend Property ScheduledClock As Func(Of DateTime)
    ''' <summary>Set by D5 save when saving the backup password failed; <see cref="EditOperationAsync"/> shows D3 after D5 closes.</summary>
    Friend Property PasswordStoreFailedFor As String
    ''' <summary>Replaces <c>DefaultVolumeProbe</c> in D5 notes; Nothing = live probe.</summary>
    Friend Property ReadVolumeProbe As Func(Of IVolumeProbe)
    ''' <summary>Replaces <c>Engine.StoreInstance.BackupCredentials.Has</c>; Nothing = live store.</summary>
    Friend Property ReadBackupHasPassword As Func(Of String, Boolean)
    ''' <summary>Replaces <c>ScheduledDriveRegistry.IsSignedIn</c>; Nothing = live registry.</summary>
    Friend Property ReadDriveSignedIn As Func(Of Boolean)
    ''' <summary>Replaces <c>ScheduledResourceRegistry.Offered</c>; Nothing = live registry.</summary>
    Friend Property ReadOfferedResources As Func(Of IReadOnlyList(Of ResourceDescriptor))
    ''' <summary>Replaces <c>DriveChannelHosts.ListedDirectory</c>; Nothing = live host.</summary>
    Friend Property ReadDriveDirectory As Func(Of ExchangeDirectorySnapshot)
    ''' <summary>Replaces <c>ScheduledSaveService.Save</c> in D5; Nothing = live save service.</summary>
    Friend Property RunScheduledSave As Func(Of ScheduledOperationDraft, ScheduledOperation, SecureString, ScheduledSaveResult)
    ''' <summary>Replaces <c>ScheduledPreviewService.RunAsync</c> in D5; Nothing = live preview service.</summary>
    Friend Property RunScheduledPreview As Func(Of ScheduledOperationDraft, ScheduledOperation, CancellationToken, Task(Of ScheduledPreviewOutcome))
    ''' <summary>Replaces <c>ScheduledTransfer.Export</c>; Nothing = live transfer.</summary>
    Friend Property RunScheduledExport As Func(Of String, Boolean)
    ''' <summary>Replaces <c>ScheduledTransfer.Import</c>; Nothing = live transfer.</summary>
    Friend Property RunScheduledImport As Func(Of String, ScheduledImportResult)
    ''' <summary>Replaces <c>ScheduledFileDialogs.AskExportPath</c>; Nothing = stock save dialog.</summary>
    Friend Property PickExportPath As Func(Of IntPtr, String)
    ''' <summary>Replaces <c>ScheduledFileDialogs.AskImportPath</c>; Nothing = stock open dialog.</summary>
    Friend Property PickImportPath As Func(Of IntPtr, String)
    ''' <summary>Replaces <c>ScheduledBackupCopies.Scan</c>; Nothing = live destination scan.</summary>
    Friend Property ReadBackupCopies As Func(Of ScheduledOperation, ScheduledBackupScanResult)
    ''' <summary>Replaces <c>ScheduledBackupRestoreValidator.ValidateAll</c>; Nothing = live validation.</summary>
    Friend Property ValidateBackupRestoreHook As Func(Of ScheduledOperation, ScheduledBackupCopy, String, BackupRestoreValidationResult)
    ''' <summary>Replaces <c>ScheduledBackupRestoreRunner.RunAsync</c>; Nothing = live FileDO restore.</summary>
    Friend Property RunBackupRestoreHook As Func(Of ScheduledOperation, ScheduledBackupCopy, String, Action(Of Integer, Double?, String), CancellationToken, Task(Of BackupRestoreRunResult))
    ''' <summary>Replaces Explorer launch for the restored folder; Nothing = open in Explorer.</summary>
    Friend Property OpenRestoredFolderHook As Func(Of String, IPageSession, Task)

    ''' <summary>The rows of the last load of the list; the first read loads them from the in-memory snapshot.</summary>
    Friend ReadOnly Property LastRows As IReadOnlyList(Of ScheduledListRow)
        Get
            If _scheduledRows Is Nothing Then LoadScheduledRows()
            Return _scheduledRows
        End Get
    End Property

    ''' <summary>True when the last load of the list threw; the page then shows its Broken state.</summary>
    Friend ReadOnly Property LastLoadFailed As Boolean
        Get
            Return _scheduledLoadFailed
        End Get
    End Property

    Friend Function ScheduleFeatureOn() As Boolean
        If Engine Is Nothing Then Return False
        If FeatureEnabled IsNot Nothing Then Return FeatureEnabled.Invoke()
        Return Engine.FeatureEnabled
    End Function

    Friend Sub SetScheduleFeature(value As Boolean)
        If Engine Is Nothing Then Return
        If SetFeatureEnabled IsNot Nothing Then
            SetFeatureEnabled.Invoke(value)
        Else
            Engine.FeatureEnabled = value
        End If
    End Sub

    Friend Function SchedulePaused() As Boolean
        If Engine Is Nothing Then Return False
        If ReadSchedulePaused IsNot Nothing Then Return ReadSchedulePaused.Invoke()
        Return Engine.Paused
    End Function

    Friend Sub SetSchedulePaused(value As Boolean)
        If Engine Is Nothing Then Return
        If WriteSchedulePaused IsNot Nothing Then
            WriteSchedulePaused.Invoke(value)
        Else
            Engine.Paused = value
        End If
    End Sub

    Friend Function ScheduleLastFailure() As ScheduledFailureInfo
        If Engine Is Nothing Then Return Nothing
        If ReadLastFailure IsNot Nothing Then Return ReadLastFailure.Invoke()
        Return Engine.LastFailure
    End Function

    ''' <summary>The persisted autostart switch (<c>Share_AutostartEnabled</c>), through the context's reader when one is set.</summary>
    Friend Function ScheduleAutostartOn() As Boolean
        If AutostartEnabled IsNot Nothing Then Return AutostartEnabled.Invoke()
        Return ScheduledAutostartState.Read()
    End Function

    Friend Function ScheduledNow() As DateTime
        Return If(ScheduledClock IsNot Nothing, ScheduledClock.Invoke(), DateTime.Now)
    End Function

    ''' <summary>Builds the rows from the engine's in-memory snapshot and keeps them in <see cref="LastRows"/>. A failure is
    ''' logged and leaves an empty list with <see cref="LastLoadFailed"/> set; it is never shown as text.</summary>
    Friend Function LoadScheduledRows() As IReadOnlyList(Of ScheduledListRow)
        Dim rows As IReadOnlyList(Of ScheduledListRow) = Array.Empty(Of ScheduledListRow)()
        Dim failed As Boolean = False
        If Engine IsNot Nothing Then
            Try
                Dim snapshot As IReadOnlyList(Of ScheduledOperationState) =
                    If(ReadScheduledSnapshot IsNot Nothing, ReadScheduledSnapshot.Invoke(), Engine.Snapshot())
                rows = ScheduledListRows.Build(snapshot, SchedulePaused(), ScheduleFeatureOn(), ScheduledNow())
            Catch ex As Exception
                AppFileLogger.LogException("Scheduled operations: reading the list", ex)
                failed = True
                rows = Array.Empty(Of ScheduledListRow)()
            End Try
        End If
        _scheduledRows = rows
        _scheduledLoadFailed = failed
        Return rows
    End Function

    ''' <summary>The Load of the list <c>managerSchedList</c>: the snapshot is in memory, so the rows are built at once.</summary>
    Friend Function LoadScheduledRowsAsync(ct As CancellationToken) As Task(Of IReadOnlyList(Of ScheduledListRow))
        ct.ThrowIfCancellationRequested()
        Return Task.FromResult(LoadScheduledRows())
    End Function

    ''' <summary>The engine's change notice, raised on any thread, delivered on the dispatcher of the subscribing page.
    ''' Disposing the result removes the handler.</summary>
    Friend Function OnScheduledChanged(changed As Action) As IDisposable
        Dim engine As ScheduledEngine = Me.Engine
        If engine Is Nothing OrElse changed Is Nothing Then Return Nothing
        Dim dispatcher As System.Windows.Threading.Dispatcher = System.Windows.Threading.Dispatcher.CurrentDispatcher
        Dim handler As EventHandler = Sub(sender, e) dispatcher.BeginInvoke(changed)
        AddHandler engine.Changed, handler
        Return New ScheduledSubscription(Sub() RemoveHandler engine.Changed, handler)
    End Function

    Friend Function CreateVolumeProbe() As IVolumeProbe
        If ReadVolumeProbe IsNot Nothing Then Return ReadVolumeProbe.Invoke()
        If Engine IsNot Nothing Then Return New DefaultVolumeProbe(Engine)
        Return New EmptyVolumeProbe()
    End Function

    Friend Function BackupHasPassword(operationId As String) As Boolean
        If ReadBackupHasPassword IsNot Nothing Then Return ReadBackupHasPassword.Invoke(operationId)
        If Engine Is Nothing OrElse String.IsNullOrEmpty(operationId) Then Return False
        Return Engine.StoreInstance.BackupCredentials.Has(operationId)
    End Function

    Friend Function DriveSignedIn() As Boolean
        If ReadDriveSignedIn IsNot Nothing Then Return ReadDriveSignedIn.Invoke()
        Return ScheduledDriveRegistry.IsSignedIn()
    End Function

    Friend Function OfferedResources() As IReadOnlyList(Of ResourceDescriptor)
        If ReadOfferedResources IsNot Nothing Then
            Dim list As IReadOnlyList(Of ResourceDescriptor) = ReadOfferedResources.Invoke()
            Return If(list, Array.Empty(Of ResourceDescriptor)())
        End If
        Return ScheduledResourceRegistry.Offered()
    End Function

    Friend Function DriveDirectory() As ExchangeDirectorySnapshot
        If ReadDriveDirectory IsNot Nothing Then
            Dim snap As ExchangeDirectorySnapshot = ReadDriveDirectory.Invoke()
            Return If(snap, ExchangeDirectorySnapshot.Empty)
        End If
        Return DriveChannelHosts.ListedDirectory()
    End Function

    Friend Function SaveOperation(draft As ScheduledOperationDraft, basis As ScheduledOperation,
                                  password As SecureString) As ScheduledSaveResult
        If RunScheduledSave IsNot Nothing Then Return RunScheduledSave.Invoke(draft, basis, password)
        Return ScheduledSaveService.Save(draft, basis, password, Engine)
    End Function

    Friend Function RunPreviewAsync(draft As ScheduledOperationDraft, basis As ScheduledOperation,
                                    ct As CancellationToken) As Task(Of ScheduledPreviewOutcome)
        If RunScheduledPreview IsNot Nothing Then Return RunScheduledPreview.Invoke(draft, basis, ct)
        Return ScheduledPreviewService.RunAsync(draft, basis, Engine, ct)
    End Function

    Friend Function ExportOperations(path As String) As Boolean
        If RunScheduledExport IsNot Nothing Then Return RunScheduledExport.Invoke(path)
        If Engine Is Nothing Then Return False
        Return ScheduledTransfer.Export(path, Engine.StoreInstance)
    End Function

    Friend Function ImportOperations(path As String) As ScheduledImportResult
        If RunScheduledImport IsNot Nothing Then Return RunScheduledImport.Invoke(path)
        If Engine Is Nothing Then Return ScheduledImportResult.Unreadable()
        Return ScheduledTransfer.Import(path, Engine.StoreInstance, Engine)
    End Function

    Friend Function AskExportPath(owner As IntPtr) As String
        If PickExportPath IsNot Nothing Then Return If(PickExportPath.Invoke(owner), "")
        Return ScheduledFileDialogs.AskExportPath(owner)
    End Function

    Friend Function AskImportPath(owner As IntPtr) As String
        If PickImportPath IsNot Nothing Then Return If(PickImportPath.Invoke(owner), "")
        Return ScheduledFileDialogs.AskImportPath(owner)
    End Function

    Friend Function FindScheduledOperationState(operationId As String) As ScheduledOperationState
        If String.IsNullOrEmpty(operationId) Then Return Nothing
        Dim listed As ScheduledListRow = LastRows.FirstOrDefault(
            Function(r) String.Equals(r.Id, operationId, StringComparison.Ordinal))
        If listed IsNot Nothing Then Return listed.State
        If Engine IsNot Nothing Then
            Dim op As ScheduledOperation = Engine.TryGet(operationId)
            If op IsNot Nothing Then Return New ScheduledOperationState(op, False, False)
        End If
        Return Nothing
    End Function

    Friend Function ScanBackupCopies(op As ScheduledOperation) As ScheduledBackupScanResult
        If ReadBackupCopies IsNot Nothing Then
            Dim scan As ScheduledBackupScanResult = ReadBackupCopies.Invoke(op)
            Return If(scan, New ScheduledBackupScanResult())
        End If
        Return ScheduledBackupCopies.Scan(op)
    End Function

    Friend Function ValidateBackupRestore(op As ScheduledOperation, copy As ScheduledBackupCopy,
                                          rawTarget As String) As BackupRestoreValidationResult
        If ValidateBackupRestoreHook IsNot Nothing Then
            Return ValidateBackupRestoreHook.Invoke(op, copy, rawTarget)
        End If
        Return ScheduledBackupRestoreValidator.ValidateAll(
            op, copy, rawTarget, CreateVolumeProbe().FileDoPresent(), ProtectedFolders.ForThisMachine())
    End Function

    Friend Function RunBackupRestoreAsync(op As ScheduledOperation, copy As ScheduledBackupCopy, targetFolder As String,
                                          onProgress As Action(Of Integer, Double?, String),
                                          ct As CancellationToken) As Task(Of BackupRestoreRunResult)
        If RunBackupRestoreHook IsNot Nothing Then
            Return RunBackupRestoreHook.Invoke(op, copy, targetFolder, onProgress, ct)
        End If
        Return ScheduledBackupRestoreRunner.RunAsync(op, copy, targetFolder, onProgress, ct)
    End Function

    Friend Async Function OpenRestoredFolderAsync(folderPath As String, session As IPageSession) As Task
        If OpenRestoredFolderHook IsNot Nothing Then
            Await OpenRestoredFolderHook.Invoke(folderPath, session)
            Return
        End If
        If String.IsNullOrWhiteSpace(folderPath) Then
            session?.Notify(Localization.T("Путь не найден"), Tone.Warning)
            Return
        End If
        Dim exists As Boolean = Await Task.Run(Function() Directory.Exists(folderPath))
        If Not exists Then
            session?.Notify(Localization.T("Путь не найден"), Tone.Warning)
            Return
        End If
        Process.Start(New ProcessStartInfo("explorer.exe", $"""{folderPath}""") With {.UseShellExecute = True})
    End Function

    ''' <summary>Opens the guided backup restore picker, then runs FileDO restore with progress and completion report.</summary>
    Friend Async Function RestoreBackupAsync(session As IPageSession, op As ScheduledOperation,
                                             Optional preferredArtifactPath As String = "") As Task
        If session Is Nothing OrElse op Is Nothing Then Return
        Dim scan As ScheduledBackupScanResult = Await Task.Run(Function() ScanBackupCopies(op))
        Dim chosenCopy As ScheduledBackupCopy = Nothing
        Dim chosenTarget As String = ""
        Dim picker As EditorDialog = ScheduledBackupRestoreDialog.BuildPicker(
            Me, op, scan, preferredArtifactPath, "",
            Sub(copy, target)
                chosenCopy = copy
                chosenTarget = target
            End Sub)
        Dim outcome As DialogOutcome = Await session.ShowAsync(picker)
        If outcome Is Nothing OrElse Not outcome.IsAffirmative Then Return
        If chosenCopy Is Nothing OrElse String.IsNullOrEmpty(chosenTarget) Then Return
        Await session.RunAsync(ScheduledBackupRestoreDialog.BuildProgress(Me, op, chosenCopy, chosenTarget))
    End Function

    ''' <summary>Opens D5 «Операция по расписанию» (slices 14-D..14-F). A new operation when <paramref name="operationId"/>
    ''' is empty. Shows D3 <c>scheduled-password-not-stored</c> after D5 closes if the credential write failed.</summary>
    Friend Async Function EditOperationAsync(session As IPageSession, operationId As String, folder As String,
                                             Optional initialAction As ScheduledAction = ScheduledAction.Copy) As Task
        If session Is Nothing OrElse (Engine Is Nothing AndAlso RunScheduledSave Is Nothing) Then Return
        Dim operation As ScheduledOperation = Nothing
        If Not String.IsNullOrEmpty(operationId) AndAlso Engine IsNot Nothing Then
            operation = Engine.TryGet(operationId)
            If operation Is Nothing Then
                Await session.RefreshAsync()
                Return
            End If
        End If
        PasswordStoreFailedFor = Nothing
        Await session.ShowAsync(ScheduledOperationEditor.Build(Me, operation, If(folder, ""), initialAction:=initialAction))
        If Not String.IsNullOrEmpty(PasswordStoreFailedFor) Then
            PasswordStoreFailedFor = Nothing
            Await session.ShowAsync(ScheduledOutcomeDialogs.PasswordNotStored())
        End If
        Await session.RefreshAsync()
    End Function

    ' ---- page scheduled-history (slice 14-C) ---------------------------------------------------------------------

    Private ReadOnly _historyGate As New Object()
    Private _history As IReadOnlyList(Of JournalEntry) = Array.Empty(Of JournalEntry)()
    Private _historyKeys As New Dictionary(Of JournalEntry, String)()
    Private _historyFailed As Boolean

    ''' <summary>Replaces the read of the journal file; a reader that answers Nothing stands for an unreadable file.
    ''' Nothing = the engine's journal.</summary>
    Friend Property ReadHistory As Func(Of IReadOnlyList(Of JournalEntry))

    ''' <summary>The entries of the last load, newest first; never Nothing (a command reads its Count before the first load).</summary>
    Friend ReadOnly Property LastHistory As IReadOnlyList(Of JournalEntry)
        Get
            SyncLock _historyGate
                Return _history
            End SyncLock
        End Get
    End Property

    ''' <summary>True when the last load found a journal file it could not read.</summary>
    Friend ReadOnly Property HistoryReadFailed As Boolean
        Get
            SyncLock _historyGate
                Return _historyFailed
            End SyncLock
        End Get
    End Property

    ''' <summary>The newest journal entries (a file read: never on the UI thread). No engine is an empty, readable journal.</summary>
    Friend Function TryReadHistory(ByRef entries As IReadOnlyList(Of JournalEntry)) As Boolean
        entries = Array.Empty(Of JournalEntry)()
        Dim engine As ScheduledEngine = Me.Engine
        If engine Is Nothing Then Return True
        If ReadHistory IsNot Nothing Then
            Dim read As IReadOnlyList(Of JournalEntry) = ReadHistory.Invoke()
            If read Is Nothing Then Return False
            entries = read
            Return True
        End If
        Dim list As List(Of JournalEntry) = Nothing
        Dim ok As Boolean = engine.Journal.TryReadRecent(list)
        entries = If(list, New List(Of JournalEntry)())
        Return ok
    End Function

    ''' <summary>Reads the journal and keeps the entries, their row keys and the read verdict for the page.</summary>
    Friend Function LoadHistory() As IReadOnlyList(Of JournalEntry)
        Dim entries As IReadOnlyList(Of JournalEntry) = Nothing
        Dim ok As Boolean = TryReadHistory(entries)
        Dim keys As Dictionary(Of JournalEntry, String) = ScheduledHistoryRows.Keys(entries)
        SyncLock _historyGate
            _history = entries
            _historyKeys = keys
            _historyFailed = Not ok
        End SyncLock
        Return entries
    End Function

    ''' <summary>The Load of the list lvSchedHistory: the journal is read off the UI thread.</summary>
    Friend Function LoadHistoryAsync(ct As CancellationToken) As Task(Of IReadOnlyList(Of JournalEntry))
        Return Task.Run(Function() LoadHistory(), ct)
    End Function

    ''' <summary>The stable row key of an entry of the last load (<see cref="ScheduledHistoryRows.Keys"/>).</summary>
    Friend Function HistoryKey(entry As JournalEntry) As String
        Dim key As String = Nothing
        SyncLock _historyGate
            If entry IsNot Nothing AndAlso _historyKeys.TryGetValue(entry, key) Then Return key
        End SyncLock
        Return ScheduledHistoryRows.KeyText(entry)
    End Function

    ''' <summary>«Очистить журнал»: the history file only; the mutation journal of reconciliation is never touched.
    ''' ClearHistory logs its own failure, and the refresh after it shows what is left.</summary>
    Friend Function ClearHistoryAsync() As Task
        Dim engine As ScheduledEngine = Me.Engine
        If engine Is Nothing Then Return Task.CompletedTask
        Return Task.Run(Sub() engine.Journal.ClearHistory())
    End Function

    Private NotInheritable Class EmptyVolumeProbe
        Implements IVolumeProbe

        Public Function FillVolume(path As String) As FillVolumeInfo Implements IVolumeProbe.FillVolume
            Return New FillVolumeInfo()
        End Function

        Public Function FileDoPresent() As Boolean Implements IVolumeProbe.FileDoPresent
            Return True
        End Function

        Public Function DeleteVerdict(location As ScheduledLocation) As String Implements IVolumeProbe.DeleteVerdict
            Return ""
        End Function
    End Class

    Private NotInheritable Class ScheduledSubscription
        Implements IDisposable

        Private _remove As Action

        Friend Sub New(remove As Action)
            _remove = remove
        End Sub

        Public Sub Dispose() Implements IDisposable.Dispose
            Dim remove As Action = Interlocked.Exchange(_remove, Nothing)
            remove?.Invoke()
        End Sub
    End Class

End Class
