Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Diagnostics
Imports System.IO
Imports System.Linq
Imports System.Runtime.InteropServices
Imports System.Security
Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows.Forms
Imports Sza.UiKit.Dialogs
Imports Sza.UiKit.Host
Imports Sza.UiKit.Model
Imports Sza.UiKit.Shell

' The members the window W2 «Операции по расписанию» reads (ticket FMSWIN-0403, specification 14-sm-scheduled, slice 14-B).
'
' Every machine read of the page goes through one of these members, so a fixture replaces the read by a delegate and the
' facts never touch the registry or the engine's timers: the snapshot (with its running flags), the pause switch, the last
' failure and the clock. Nothing set means the live engine.
'
' FMSWIN-0943 (FMSWIN-0927 P3): this was a partial of the Share Manager's page context; it is now the library's scheduled UI
' context. The host program builds one, fills the host hooks below with its live behaviour (the Share Manager does it in
' its page context's constructor) and hands it to the pages, the editor, the dialogs and the window specs.
''' <summary>The service-mode actions of the scheduled page.</summary>
Friend Enum ScheduledServiceAction
    Register
    UpdatePassword
    Remove
End Enum

Friend NotInheritable Class ScheduledUiContext

    ' ---- host hooks: what only the host program knows ------------------------------------------------------------

    ''' <summary>The live engine; Nothing when the host runs none.</summary>
    Friend Property Engine As ScheduledEngine
    ''' <summary>The persisted autostart switch; Nothing = <see cref="ScheduledAutostartState.Read"/>.</summary>
    Friend Property AutostartEnabled As Func(Of Boolean)
    ''' <summary>The feature switch; Nothing = the engine's.</summary>
    Friend Property FeatureEnabled As Func(Of Boolean)
    Friend Property SetFeatureEnabled As Action(Of Boolean)
    ''' <summary>True for a fixture context (no machine reads); Nothing = false.</summary>
    Friend Property ReadIsFixture As Func(Of Boolean)
    ''' <summary>True when the host runs as a store package whose autostart Windows manages; Nothing = false.</summary>
    Friend Property ReadIsPackaged As Func(Of Boolean)
    ''' <summary>The host's «turn on autostart» command for the autostart row; Nothing = no command.</summary>
    Friend Property ReadTurnOnAutostart As Func(Of KitCommand)
    ''' <summary>The host's own button in the page header (the Share Manager: open its main window); Nothing = none.</summary>
    Friend Property HostWindowCommand As Func(Of KitCommand)
    ''' <summary>The host's connection diagnosis for a failed resource side; Nothing = the door is inert.</summary>
    Friend Property RunConnectionDiagnosis As Func(Of IPageSession, ConnectionDiagnosisContext, Task)
    ''' <summary>The exchange account as the remote-schedule requester needs it; Nothing = no account.</summary>
    Friend Property ReadRemoteAccount As Func(Of ScheduledRemoteAccount)
    ''' <summary>The live sender of remote-schedule requests; Nothing (or a Nothing answer) = offline.</summary>
    Friend Property ReadRemoteSender As Func(Of IScheduledRemoteSender)
    ''' <summary>The live Drive directory; Nothing = empty.</summary>
    Friend Property ReadLiveDriveDirectory As Func(Of ExchangeDirectorySnapshot)
    ''' <summary>Opens a window spec through the host's kit adapter (placement, help and theme are the host's).</summary>
    Friend Property OpenWindow As Func(Of IWin32Window, WindowSpec, String, KitWindow)
    ''' <summary>Maps a neutral setting name of the library (window placement and context keys) to the host's own name;
    ''' Nothing = the name itself.</summary>
    Friend Property HostSettingName As Func(Of String, String)

    ''' <summary>The live context of the host, built on each read, for the window door; installed by the host.</summary>
    Friend Shared Property Live As Func(Of ScheduledUiContext)

    Friend ReadOnly Property IsFixture As Boolean
        Get
            Return ReadIsFixture IsNot Nothing AndAlso ReadIsFixture.Invoke()
        End Get
    End Property

    Friend ReadOnly Property IsPackaged As Boolean
        Get
            Return ReadIsPackaged IsNot Nothing AndAlso ReadIsPackaged.Invoke()
        End Get
    End Property

    Friend ReadOnly Property TurnOnAutostart As KitCommand
        Get
            Return If(ReadTurnOnAutostart Is Nothing, Nothing, ReadTurnOnAutostart.Invoke())
        End Get
    End Property

    Friend Function RunConnectionDiagnosisAsync(session As IPageSession, context As ConnectionDiagnosisContext) As Task
        If RunConnectionDiagnosis Is Nothing Then Return Task.CompletedTask
        Return RunConnectionDiagnosis.Invoke(session, context)
    End Function

    Friend Function SettingName(name As String) As String
        If HostSettingName Is Nothing Then Return name
        Return HostSettingName.Invoke(name)
    End Function

    ' ---- the page's reads ----------------------------------------------------------------------------------------

    Private _scheduledRows As IReadOnlyList(Of ScheduledListRow)
    Private _scheduledLoadFailed As Boolean
    Private _lastVerdicts As IReadOnlyDictionary(Of String, String)
    Private _statusDispatcher As System.Windows.Threading.Dispatcher

    ''' <summary>Replaces <c>Engine.Snapshot()</c>; Nothing = the engine.</summary>
    Friend Property ReadScheduledSnapshot As Func(Of IReadOnlyList(Of ScheduledOperationState))
    ''' <summary>Replaces <c>Engine.Paused</c>; Nothing = the engine.</summary>
    Friend Property ReadSchedulePaused As Func(Of Boolean)
    ''' <summary>Replaces the write of <c>Engine.Paused</c>; Nothing = the engine.</summary>
    Friend Property WriteSchedulePaused As Action(Of Boolean)
    ''' <summary>Replaces <c>Engine.LastFailure</c>; Nothing = the engine.</summary>
    Friend Property ReadLastFailure As Func(Of ScheduledFailureInfo)
    ''' <summary>Replaces <c>Engine.UnreadableFiles</c>; Nothing = the engine.</summary>
    Friend Property ReadUnreadableFiles As Func(Of IReadOnlyList(Of String))
    ''' <summary>The clock the next-run texts are composed with; Nothing = <c>DateTime.Now</c>.</summary>
    Friend Property ScheduledClock As Func(Of DateTime)
    ''' <summary>Set by D5 save when saving the backup password failed; <see cref="EditOperationAsync"/> shows D3 after D5 closes.</summary>
    Friend Property PasswordStoreFailedFor As String
    ''' <summary>Replaces <c>DefaultVolumeProbe</c> in D5 notes; Nothing = live probe.</summary>
    Friend Property ReadVolumeProbe As Func(Of IVolumeProbe)
    ''' <summary>Replaces the question whether FileDO runs backup sets (FMSWIN-1208); Nothing = live FileDO.</summary>
    Friend Property ReadFileDoHasBackupSet As Func(Of Boolean)
    ''' <summary>Replaces <c>filedo backup set list</c>; its Nothing answer = the list could not be read. Nothing = live FileDO.</summary>
    Friend Property ReadBackupSets As Func(Of IReadOnlyList(Of String))

    Friend Function FileDoHasBackupSet() As Boolean
        If ReadFileDoHasBackupSet IsNot Nothing Then Return ReadFileDoHasBackupSet.Invoke()
        Return LiveBackupSetExe().Length > 0
    End Function

    Friend Function BackupSetNames() As IReadOnlyList(Of String)
        If ReadBackupSets IsNot Nothing Then Return ReadBackupSets.Invoke()
        Dim exe As String = LiveBackupSetExe()
        Return If(exe.Length = 0, Nothing, FileDoBackupProbe.ListBackupSets(exe))
    End Function

    ''' <summary>The first FileDO that runs backup sets, or "". No process is started without an engine or in a fixture.</summary>
    Private Function LiveBackupSetExe() As String
        If Engine Is Nothing OrElse IsFixture Then Return ""
        For Each candidate As String In New ScheduledServices().FileDoCandidates()
            If FileDoBackupProbe.HasBackupSet(candidate) Then Return candidate
        Next
        Return ""
    End Function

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
    ''' <summary>Remote-schedule requester seams for UI model tests (FMSWIN-0887).</summary>
    Friend Property RunRemoteSchedulePlaces As Func(Of String, CancellationToken, Task(Of RemoteScheduleReply))
    Friend Property RunRemoteScheduleList As Func(Of String, CancellationToken, Task(Of RemoteScheduleReply))
    Friend Property RunRemoteScheduleSave As Func(Of String, String, RemoteScheduleDefinition, CancellationToken, Task(Of RemoteScheduleReply))
    Friend Property RunRemoteScheduleDelete As Func(Of String, String, CancellationToken, Task(Of RemoteScheduleReply))
    Friend Property RunRemoteScheduleRun As Func(Of String, String, CancellationToken, Task(Of RemoteScheduleReply))
    Friend Property RunRemoteScheduleHistory As Func(Of String, String, Integer?, CancellationToken, Task(Of RemoteScheduleReply))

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

    Friend Function ScheduleUnreadableFiles() As IReadOnlyList(Of String)
        If ReadUnreadableFiles IsNot Nothing Then
            Dim listed As IReadOnlyList(Of String) = ReadUnreadableFiles.Invoke()
            Return If(listed, Array.Empty(Of String)())
        End If
        If Engine Is Nothing Then Return Array.Empty(Of String)()
        Return Engine.UnreadableFiles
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
    Friend Function LoadScheduledRows(Optional lastVerdicts As IReadOnlyDictionary(Of String, String) = Nothing) As IReadOnlyList(Of ScheduledListRow)
        Dim rows As IReadOnlyList(Of ScheduledListRow) = Array.Empty(Of ScheduledListRow)()
        Dim failed As Boolean = False
        If Engine IsNot Nothing Then
            Try
                Dim snapshot As IReadOnlyList(Of ScheduledOperationState) =
                    If(ReadScheduledSnapshot IsNot Nothing, ReadScheduledSnapshot.Invoke(), Engine.Snapshot())
                Dim verdicts As IReadOnlyDictionary(Of String, String) = If(lastVerdicts, _lastVerdicts)
                rows = ScheduledListRows.Build(snapshot, SchedulePaused(), ScheduleFeatureOn(), ScheduledNow(), verdicts)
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

    ''' <summary>The Load of the list <c>managerSchedList</c>: reads recent journal verdicts off the UI thread and builds the rows.</summary>
    Friend Async Function LoadScheduledRowsAsync(ct As CancellationToken) As Task(Of IReadOnlyList(Of ScheduledListRow))
        ct.ThrowIfCancellationRequested()
        Dim verdicts As IReadOnlyDictionary(Of String, String) = Nothing
        If Engine IsNot Nothing Then
            If ReadHistory IsNot Nothing Then
                Dim entries As IReadOnlyList(Of JournalEntry) = Nothing
                If TryReadHistory(entries) AndAlso entries IsNot Nothing AndAlso entries.Count > 0 Then
                    verdicts = ScheduledHistoryRows.LastOkVerdicts(entries)
                End If
            ElseIf Not IsFixture Then
                verdicts = Await Task.Run(
                    Function()
                        Dim entries As IReadOnlyList(Of JournalEntry) = Nothing
                        If TryReadHistory(entries) AndAlso entries IsNot Nothing AndAlso entries.Count > 0 Then
                            Return CType(ScheduledHistoryRows.LastOkVerdicts(entries), IReadOnlyDictionary(Of String, String))
                        End If
                        Return Nothing
                    End Function, ct)
            End If
            _lastVerdicts = verdicts
        End If
        ct.ThrowIfCancellationRequested()
        Dim rows As IReadOnlyList(Of ScheduledListRow) = LoadScheduledRows(verdicts)
        NotifyManagerStatusLine()
        Return rows
    End Function

    ''' <summary>The engine's change notice, raised on any thread, delivered on the dispatcher of the subscribing page.
    ''' Disposing the result removes the handler.</summary>
    Friend Function OnScheduledChanged(changed As Action) As IDisposable
        Dim engine As ScheduledEngine = Me.Engine
        If engine Is Nothing OrElse changed Is Nothing Then Return Nothing
        Dim dispatcher As System.Windows.Threading.Dispatcher = System.Windows.Threading.Dispatcher.CurrentDispatcher
        System.Threading.Volatile.Write(_statusDispatcher, dispatcher)
        Dim handler As EventHandler = Sub(sender, e) dispatcher.BeginInvoke(changed)
        AddHandler engine.Changed, handler
        Return New ScheduledSubscription(Sub() RemoveHandler engine.Changed, handler)
    End Function

    ''' <summary>Keeps the bottom status line of any open <c>scheduled-manager</c> window in sync after a list reload
    ''' (including <see cref="OnScheduledChanged"/> reloads, because <c>ListPageBody</c> does not raise <c>StateChanged</c>
    ''' when a list reload finishes).</summary>
    Private Sub NotifyManagerStatusLine()
        Dim dispatcher As System.Windows.Threading.Dispatcher = System.Threading.Volatile.Read(_statusDispatcher)
        If dispatcher Is Nothing Then dispatcher = System.Windows.Application.Current?.Dispatcher
        If dispatcher Is Nothing OrElse dispatcher.HasShutdownStarted OrElse dispatcher.HasShutdownFinished Then Return
        dispatcher.BeginInvoke(
            System.Windows.Threading.DispatcherPriority.Normal,
            New Action(AddressOf RefreshOpenManagerStatusLines))
    End Sub

    Private Shared Sub RefreshOpenManagerStatusLines()
        For Each window As KitWindow In KitApp.OpenWindows
            If window Is Nothing OrElse window.Spec Is Nothing Then Continue For
            If Not String.Equals(window.Spec.Id, ScheduledWindowSpecs.ManagerWindowId, StringComparison.Ordinal) Then Continue For
            Dim targetDispatcher As System.Windows.Threading.Dispatcher = window.Dispatcher
            If targetDispatcher Is Nothing OrElse targetDispatcher.HasShutdownStarted OrElse targetDispatcher.HasShutdownFinished Then Continue For
            If targetDispatcher.CheckAccess() Then
                window.RefreshStatus()
            Else
                targetDispatcher.BeginInvoke(New Action(AddressOf window.RefreshStatus))
            End If
        Next
    End Sub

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
        If ReadLiveDriveDirectory IsNot Nothing Then Return If(ReadLiveDriveDirectory.Invoke(), ExchangeDirectorySnapshot.Empty)
        Return ExchangeDirectorySnapshot.Empty
    End Function

    Friend Function SaveOperation(draft As ScheduledOperationDraft, basis As ScheduledOperation,
                                  password As SecureString) As ScheduledSaveResult
        If RunScheduledSave IsNot Nothing Then Return RunScheduledSave.Invoke(draft, basis, password)
        Return ScheduledSaveService.Save(draft, basis, password, Engine)
    End Function

    ' ---- service mode (FMSWIN-0931) --------------------------------------------------------------------------------

    ''' <summary>The host's folder under LocalAppData\SZA for the service image; Nothing = the host offers no service
    ''' mode and the page shows no row.</summary>
    Friend Property ServiceProgramFolder As String
    ''' <summary>Replaces the live status read; Nothing = the system's service manager.</summary>
    Friend Property ReadServiceInfo As Func(Of ScheduledServiceInfo)
    Friend Property ServiceBusy As Boolean

    Private _serviceInfo As ScheduledServiceInfo
    Private _serviceInfoAt As Long

    ''' <summary>The status, read at most every two seconds: one page refresh asks for it many times. A fixture never
    ''' asks the system.</summary>
    Friend Function ServiceInfo() As ScheduledServiceInfo
        If ReadServiceInfo IsNot Nothing Then Return ReadServiceInfo.Invoke()
        If _serviceInfo IsNot Nothing AndAlso Environment.TickCount64 - _serviceInfoAt < 2000 Then Return _serviceInfo
        If IsFixture Then
            _serviceInfo = New ScheduledServiceInfo(ScheduledServicePageState.Gone, ScheduledServicePageState.Gone, "", 0)
        Else
            Try
                _serviceInfo = ScheduledServiceRegistration.QueryStatus(ServiceStoreFolder())
            Catch ex As Exception
                ScheduledKitHost.Current.Log("Scheduled service: the status could not be read (" & ex.GetType().Name & ")")
                _serviceInfo = New ScheduledServiceInfo(ScheduledServicePageState.Unknown, ScheduledServicePageState.Unknown, "", 0)
            End Try
        End If
        _serviceInfoAt = Environment.TickCount64
        Return _serviceInfo
    End Function

    Friend Sub ForgetServiceInfo()
        _serviceInfo = Nothing
    End Sub

    Private Function ServiceStoreFolder() As String
        Return Engine?.StoreInstance.FolderPath
    End Function

    ''' <summary>One management call of the person's own action. Call outside the UI thread.</summary>
    Friend Function RunServiceAction(action As ScheduledServiceAction) As ScheduledServiceResult
        Select Case action
            Case ScheduledServiceAction.Register
                Return ScheduledServiceRegistration.Register(ServiceProgramFolder, ServiceStoreFolder())
            Case ScheduledServiceAction.UpdatePassword
                Return ScheduledServiceRegistration.UpdatePassword(ServiceProgramFolder, ServiceStoreFolder())
            Case Else
                Return ScheduledServiceRegistration.Remove(ServiceProgramFolder, ServiceStoreFolder())
        End Select
    End Function

    ' ---- the editor's network-path offer (FMSWIN-0956) -------------------------------------------------------------

    ''' <summary>Replaces the read of the store's service.json; Nothing = the engine's store.</summary>
    Friend Property ReadServiceRegistered As Func(Of Boolean)
    ''' <summary>Replaces <c>ScheduledUncOffer.UniversalPath</c>; Nothing = the live drive mapping.</summary>
    Friend Property ReadUniversalPath As Func(Of String, String)
    ''' <summary>Replaces the offer dialog; True = take the network paths. Nothing = the kit's question.</summary>
    Friend Property AnswerUncOffer As Func(Of QuestionDialog, Boolean)

    <DllImport("user32.dll")>
    Private Shared Function GetActiveWindow() As IntPtr
    End Function

    ''' <summary>True while service.json of the store names a registered service.</summary>
    Friend Function ServiceRegistered() As Boolean
        If ReadServiceRegistered IsNot Nothing Then Return ReadServiceRegistered.Invoke()
        If Engine Is Nothing Then Return False
        Dim record As ScheduledServiceRecord = ScheduledServiceRecord.TryRead(Engine.StoreInstance.FolderPath)
        Return record IsNot Nothing AndAlso record.NamesService
    End Function

    Friend Function UniversalPath(path As String) As String
        If ReadUniversalPath IsNot Nothing Then Return ReadUniversalPath.Invoke(path)
        Return ScheduledUncOffer.UniversalPath(path)
    End Function

    ''' <summary>Asks over the window that is active on the calling UI thread: the editor the person pressed Save in.</summary>
    Friend Function AskUncReplacement(question As QuestionDialog) As Boolean
        If AnswerUncOffer IsNot Nothing Then Return AnswerUncOffer.Invoke(question)
        Dim outcome As DialogOutcome = KitDialogs.Show(GetActiveWindow(), question)
        Return outcome IsNot Nothing AndAlso
            String.Equals(outcome.AnswerId, ScheduledUncOffer.ReplaceAnswer, StringComparison.Ordinal)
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

    ' ---- remote schedule requester (FMSWIN-0887) -----------------------------------------------------------------

    Friend Function RemoteScheduleDevices() As IReadOnlyList(Of ExchangeDeviceRecord)
        Dim account As ScheduledRemoteAccount = RemoteAccount()
        Dim ownId As String = If(account.OwnDeviceId, String.Empty)
        Dim result As New List(Of ExchangeDeviceRecord)()
        For Each d As ExchangeDeviceRecord In If(account.Devices, Array.Empty(Of ExchangeDeviceRecord)())
            If d Is Nothing OrElse String.IsNullOrEmpty(d.DeviceId) Then Continue For
            If Not String.IsNullOrEmpty(ownId) AndAlso String.Equals(d.DeviceId, ownId, StringComparison.Ordinal) Then Continue For
            result.Add(d)
        Next
        result.Sort(Function(a, b)
                        If a.IsOnline <> b.IsOnline Then Return If(a.IsOnline, -1, 1)
                        Return String.Compare(a.DeviceName, b.DeviceName, StringComparison.CurrentCultureIgnoreCase)
                    End Function)
        Return result.AsReadOnly()
    End Function

    Private Function RemoteAccount() As ScheduledRemoteAccount
        Dim account As ScheduledRemoteAccount = If(ReadRemoteAccount Is Nothing, Nothing, ReadRemoteAccount.Invoke())
        Return If(account, New ScheduledRemoteAccount())
    End Function

    Friend Function CanOpenRemoteSchedule(ByRef disabledReason As String) As Boolean
        disabledReason = Nothing
        Dim account As ScheduledRemoteAccount = RemoteAccount()
        If Not account.GateOpen OrElse Not account.Configured Then
            disabledReason = Localization.T("Войдите в учётную запись обмена, чтобы управлять расписанием на другом устройстве.")
            Return False
        End If
        If Not account.Online Then
            disabledReason = Localization.T("Поток управления с сервером не подключён.")
            Return False
        End If
        If RemoteScheduleDevices().Count = 0 Then
            disabledReason = Localization.T("В учётной записи пока нет других устройств.")
            Return False
        End If
        Return True
    End Function

    Private Function RemoteSender() As IScheduledRemoteSender
        Return If(ReadRemoteSender Is Nothing, Nothing, ReadRemoteSender.Invoke())
    End Function

    Private Shared Function Offline(targetDeviceId As String) As Task(Of RemoteScheduleReply)
        Return Task.FromResult(RemoteScheduleReply.Failure(RemoteScheduleReplyKind.Offline, "", targetDeviceId, "unavailable"))
    End Function

    Friend Function SendRemoteSchedulePlacesAsync(targetDeviceId As String, ct As CancellationToken) As Task(Of RemoteScheduleReply)
        If RunRemoteSchedulePlaces IsNot Nothing Then Return RunRemoteSchedulePlaces.Invoke(targetDeviceId, ct)
        Dim current As IScheduledRemoteSender = RemoteSender()
        If current Is Nothing Then Return Offline(targetDeviceId)
        Return current.SendSchedulePlacesAsync(targetDeviceId, ct)
    End Function

    Friend Function SendRemoteScheduleListAsync(targetDeviceId As String, ct As CancellationToken) As Task(Of RemoteScheduleReply)
        If RunRemoteScheduleList IsNot Nothing Then Return RunRemoteScheduleList.Invoke(targetDeviceId, ct)
        Dim current As IScheduledRemoteSender = RemoteSender()
        If current Is Nothing Then Return Offline(targetDeviceId)
        Return current.SendScheduleListAsync(targetDeviceId, ct)
    End Function

    Friend Function SendRemoteScheduleSaveAsync(targetDeviceId As String, operationId As String,
                                                definition As RemoteScheduleDefinition, ct As CancellationToken) As Task(Of RemoteScheduleReply)
        If RunRemoteScheduleSave IsNot Nothing Then Return RunRemoteScheduleSave.Invoke(targetDeviceId, operationId, definition, ct)
        Dim current As IScheduledRemoteSender = RemoteSender()
        If current Is Nothing Then Return Offline(targetDeviceId)
        Return current.SendScheduleSaveAsync(targetDeviceId, operationId, definition, ct)
    End Function

    Friend Function SendRemoteScheduleDeleteAsync(targetDeviceId As String, operationId As String, ct As CancellationToken) As Task(Of RemoteScheduleReply)
        If RunRemoteScheduleDelete IsNot Nothing Then Return RunRemoteScheduleDelete.Invoke(targetDeviceId, operationId, ct)
        Dim current As IScheduledRemoteSender = RemoteSender()
        If current Is Nothing Then Return Offline(targetDeviceId)
        Return current.SendScheduleDeleteAsync(targetDeviceId, operationId, ct)
    End Function

    Friend Function SendRemoteScheduleRunAsync(targetDeviceId As String, operationId As String, ct As CancellationToken) As Task(Of RemoteScheduleReply)
        If RunRemoteScheduleRun IsNot Nothing Then Return RunRemoteScheduleRun.Invoke(targetDeviceId, operationId, ct)
        Dim current As IScheduledRemoteSender = RemoteSender()
        If current Is Nothing Then Return Offline(targetDeviceId)
        Return current.SendScheduleRunAsync(targetDeviceId, operationId, ct)
    End Function

    Friend Function SendRemoteScheduleHistoryAsync(targetDeviceId As String, operationId As String,
                                                   limit As Integer?, ct As CancellationToken) As Task(Of RemoteScheduleReply)
        If RunRemoteScheduleHistory IsNot Nothing Then Return RunRemoteScheduleHistory.Invoke(targetDeviceId, operationId, limit, ct)
        Dim current As IScheduledRemoteSender = RemoteSender()
        If current Is Nothing Then Return Offline(targetDeviceId)
        Return current.SendScheduleHistoryAsync(targetDeviceId, operationId, limit, ct)
    End Function

    Friend Async Function OpenRemoteScheduleAsync(session As IPageSession) As Task
        If session Is Nothing Then Return
        Dim why As String = Nothing
        If Not CanOpenRemoteSchedule(why) Then
            Await session.ShowAsync(ScheduledRemoteDialog.BuildResultDialog(
                Localization.T("Расписание на другом устройстве"), why, Tone.Warning))
            Return
        End If

        Dim devices As IReadOnlyList(Of ExchangeDeviceRecord) = RemoteScheduleDevices()
        Dim chosen As ExchangeDeviceRecord = Nothing
        Dim picker As EditorDialog = ScheduledRemoteDialog.BuildDevicePicker(devices, Sub(d) chosen = d)
        Dim pickOutcome As DialogOutcome = Await session.ShowAsync(picker)
        If pickOutcome Is Nothing OrElse Not pickOutcome.IsAffirmative OrElse chosen Is Nothing Then Return

        Dim ct As CancellationToken = session.Cancel
        Dim listReply As RemoteScheduleReply = Await SendRemoteScheduleListAsync(chosen.DeviceId, ct)
        If Not listReply.Succeeded Then
            Await session.ShowAsync(ScheduledRemoteDialog.BuildResultDialog(
                Localization.T("Расписание на другом устройстве"),
                ScheduledRemoteText.DescribeReplyFailure(listReply), Tone.Warning))
            Return
        End If

        Dim placesReply As RemoteScheduleReply = Await SendRemoteSchedulePlacesAsync(chosen.DeviceId, ct)
        If Not placesReply.Succeeded Then
            Await session.ShowAsync(ScheduledRemoteDialog.BuildResultDialog(
                Localization.T("Расписание на другом устройстве"),
                ScheduledRemoteText.DescribeReplyFailure(placesReply), Tone.Warning))
            Return
        End If

        Dim currentOps As IReadOnlyList(Of RemoteScheduleOperation) = listReply.Operations
        Dim currentTruncated As Boolean = listReply.Truncated
        Dim places As IReadOnlyList(Of RemoteSchedulePlace) = placesReply.Places

        While True
            Dim actionTaken As Boolean = False
            Dim opsDialog As EditorDialog = ScheduledRemoteDialog.BuildOperationsDialog(
                chosen, places, currentOps, currentTruncated,
                onCreate:=Async Function(editorSession)
                              If places.Count = 0 Then
                                  Dim targetName As String = ScheduledRemoteDialog.DeviceLabel(chosen)
                                  Await session.ShowAsync(ScheduledRemoteDialog.BuildResultDialog(
                                      Localization.T("Расписание на другом устройстве"),
                                      Localization.TF("На устройстве {0} нет доступных мест для расписания.", targetName), Tone.Warning))
                                  Return
                              End If
                              Dim savedOk As Boolean = False
                              Dim ed As EditorDialog = ScheduledRemoteDialog.BuildOperationEditor(
                                  chosen, places, Nothing,
                                  Async Function(opId, def, saveCt)
                                      Dim r As RemoteScheduleReply = Await SendRemoteScheduleSaveAsync(chosen.DeviceId, opId, def, saveCt)
                                      If r.Succeeded Then savedOk = True
                                      Return r
                                  End Function)
                              Await session.ShowAsync(ed)
                              If savedOk Then
                                  actionTaken = True
                                  Dim refreshed As RemoteScheduleReply = Await SendRemoteScheduleListAsync(chosen.DeviceId, ct)
                                  If refreshed.Succeeded Then
                                      currentOps = refreshed.Operations
                                      currentTruncated = refreshed.Truncated
                                  End If
                              End If
                          End Function,
                onRun:=Async Function(op)
                           Dim runReply As RemoteScheduleReply = Await SendRemoteScheduleRunAsync(chosen.DeviceId, op.OperationId, ct)
                           Dim targetName As String = ScheduledRemoteDialog.DeviceLabel(chosen)
                           If runReply.Succeeded Then
                               Dim msg As String = If(runReply.Started,
                                                      Localization.TF("Запуск запрошен на устройстве {0}.", targetName),
                                                      Localization.TF("На устройстве {0} эта операция уже выполняется.", targetName))
                               session.Notify(msg, Tone.Ok)
                           Else
                               Await session.ShowAsync(ScheduledRemoteDialog.BuildResultDialog(
                                   Localization.T("Расписание на другом устройстве"),
                                   ScheduledRemoteText.DescribeReplyFailure(runReply), Tone.Warning))
                           End If
                       End Function,
                onHistory:=Async Function(op)
                               Dim histReply As RemoteScheduleReply = Await SendRemoteScheduleHistoryAsync(chosen.DeviceId, op.OperationId, 20, ct)
                               If Not histReply.Succeeded Then
                                   Await session.ShowAsync(ScheduledRemoteDialog.BuildResultDialog(
                                       Localization.T("История"),
                                       ScheduledRemoteText.DescribeReplyFailure(histReply), Tone.Warning))
                               Else
                                   Await session.ShowAsync(ScheduledRemoteDialog.BuildHistoryDialog(chosen, op, places, histReply.Runs))
                               End If
                           End Function,
                onDelete:=Async Function(op)
                              Dim targetName As String = ScheduledRemoteDialog.DeviceLabel(chosen)
                              Dim opTitle As String = ScheduledRemoteText.DescribeOperationTitle(op, places)
                              Dim q As DialogOutcome = Await session.ShowAsync(ScheduledRemoteDialog.BuildDeleteQuestion(targetName, opTitle))
                              If q Is Nothing OrElse Not q.IsAffirmative Then Return
                              Dim delReply As RemoteScheduleReply = Await SendRemoteScheduleDeleteAsync(chosen.DeviceId, op.OperationId, ct)
                              If delReply.Succeeded Then
                                  actionTaken = True
                                  session.Notify(Localization.TF("Операция удалена на устройстве {0}.", targetName), Tone.Ok)
                                  Dim refreshed As RemoteScheduleReply = Await SendRemoteScheduleListAsync(chosen.DeviceId, ct)
                                  If refreshed.Succeeded Then
                                      currentOps = refreshed.Operations
                                      currentTruncated = refreshed.Truncated
                                  End If
                              Else
                                  Await session.ShowAsync(ScheduledRemoteDialog.BuildResultDialog(
                                      Localization.T("Расписание на другом устройстве"),
                                      ScheduledRemoteText.DescribeReplyFailure(delReply), Tone.Warning))
                              End If
                          End Function)
            Dim listOutcome As DialogOutcome = Await session.ShowAsync(opsDialog)
            If Not actionTaken OrElse listOutcome Is Nothing OrElse Not listOutcome.IsAffirmative Then Exit While
        End While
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

''' <summary>The exchange account as the remote-schedule requester sees it (FMSWIN-0943): filled by the host.</summary>
Friend NotInheritable Class ScheduledRemoteAccount
    ''' <summary>The exchange client gate of the host is open.</summary>
    Friend Property GateOpen As Boolean
    ''' <summary>An account is configured on this device.</summary>
    Friend Property Configured As Boolean
    ''' <summary>The control stream with the server is online.</summary>
    Friend Property Online As Boolean
    Friend Property OwnDeviceId As String = ""
    Friend Property Devices As IReadOnlyList(Of ExchangeDeviceRecord) = Array.Empty(Of ExchangeDeviceRecord)()
End Class

''' <summary>The host's sender of remote-schedule requests (the Share Manager: its exchange device agent).</summary>
Friend Interface IScheduledRemoteSender
    Function SendSchedulePlacesAsync(targetDeviceId As String, ct As CancellationToken) As Task(Of RemoteScheduleReply)
    Function SendScheduleListAsync(targetDeviceId As String, ct As CancellationToken) As Task(Of RemoteScheduleReply)
    Function SendScheduleSaveAsync(targetDeviceId As String, operationId As String, definition As RemoteScheduleDefinition, ct As CancellationToken) As Task(Of RemoteScheduleReply)
    Function SendScheduleDeleteAsync(targetDeviceId As String, operationId As String, ct As CancellationToken) As Task(Of RemoteScheduleReply)
    Function SendScheduleRunAsync(targetDeviceId As String, operationId As String, ct As CancellationToken) As Task(Of RemoteScheduleReply)
    Function SendScheduleHistoryAsync(targetDeviceId As String, operationId As String, limit As Integer?, ct As CancellationToken) As Task(Of RemoteScheduleReply)
End Interface