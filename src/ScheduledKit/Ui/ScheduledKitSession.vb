Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows.Forms
Imports Microsoft.Win32
Imports Sza.UiKit.Model
Imports Sza.UiKit.Shell

' FMSWIN-0944 (FMSWIN-0927 D6): the public door of the package for a host that is not a friend assembly. The library's
' own types stay Friend (the Share Manager reaches them through InternalsVisibleTo); a second host installs its
' IScheduledKitHost, opens a session over a store folder, lists it and puts the two window specs into its own kit catalog.
' Construction is dormant. Hosting and the live window state begin only at Start.

''' <summary>One stored operation as a host sees it in a listing.</summary>
Public NotInheritable Class ScheduledOperationSummary
    Friend Sub New(id As String, name As String, enabled As Boolean)
        Me.Id = id
        Me.Name = name
        Me.Enabled = enabled
    End Sub

    Public ReadOnly Property Id As String
    ''' <summary>The name the list window shows.</summary>
    Public ReadOnly Property Name As String
    Public ReadOnly Property Enabled As Boolean
End Class

''' <summary>One scheduled-operation store and its optional running engine. Install the host with its product id
''' first. Serialize lifetime calls on the host's UI thread, close the windows before disposing, and dispatch host
''' callbacks asynchronously. A disposed session cannot be restarted.</summary>
Partial Public NotInheritable Class ScheduledKitSession
    Implements IDisposable

    Private ReadOnly _store As ScheduledStore
    Private ReadOnly _engine As ScheduledEngine
    Private ReadOnly _journal As ScheduledJournal
    Private ReadOnly _context As ScheduledUiContext
    Private _started As Boolean
    Private _disposed As Boolean
    Private ReadOnly _trayGate As New Object()
    Private _trayVersion As Long
    Private _reportedTrayVersion As Long
    Private _lastTrayState As Integer = -1

    Private _refusedOff As Boolean

    ''' <param name="storeFolder">The store to read; Nothing or empty = the shared store of SCHEDULED-OPERATIONS.</param>
    ''' <param name="hostMode">App for a program in the person's session; Service for the person's own Windows service
    ''' (SCHEDULED-OPERATIONS rule 31, FMSWIN-0953).</param>
    Public Sub New(Optional storeFolder As String = Nothing, Optional hostMode As ScheduledHostMode = ScheduledHostMode.App)
        Dim selectedFolder As String = If(String.IsNullOrEmpty(storeFolder), ScheduledStore.DefaultFolder(), storeFolder)
        Dim folder As String = Path.TrimEndingDirectorySeparator(Path.GetFullPath(selectedFolder))
        Dim packaged As Boolean = ScheduledStoreFiles.IsPackagedProcess()
        If ScheduledStoreFiles.IsRefusedForPackaged(folder, packaged) Then
            Throw New ArgumentException("A packaged program must use a scheduled operations folder outside the profile AppData folder.", NameOf(storeFolder))
        End If
        _store = New ScheduledStore(folder)
        Dim journal As New ScheduledJournal(folder)
        _journal = journal
        Dim services As ScheduledServices = ScheduledServices.ForProduct(journal)
        If hostMode = ScheduledHostMode.Service Then
            services.LocateFileDo = AddressOf FileDoLocator.FindForService
            services.IsDriveSignedIn = Function() False
            services.SendToBin = Function(targetPath) ScheduledServices.SendToBinViaFileDo(
                targetPath, services.LocateFileDo, Function(p) RecycleBinIo.SendToBinWithoutUi(p, DateTime.UtcNow))
        End If
        services.BackupPassword = Function(id) _store.BackupCredentials.Read(id)
        services.BackupRunFolder = Function() ScheduledStoreFiles.BackupRunFolder(folder)
        services.NotifyError = AddressOf NotifyError
        _engine = New ScheduledEngine(_store, journal, services)
        _engine.HostMode = hostMode
        _context = New ScheduledUiContext With {
            .Engine = _engine,
            .AutostartEnabled = Function() ScheduledKitHost.Current.AutostartEnabled,
            .ReadIsPackaged = Function() packaged,
            .ReadScheduledSnapshot = AddressOf Snapshot,
            .ReadSchedulePaused = Function() Paused,
            .OpenWindow = Function(owner, spec, pageId) KitApp.OpenWindow(
                spec, If(owner Is Nothing, IntPtr.Zero, owner.Handle), pageId)}
    End Sub

    ''' <summary>Starts the election, store polling, timers and missed-run handling. True means the session
    ''' started (possibly as a non-host). False means the host's scheduled component is off. Safe to repeat.</summary>
    Public Function Start() As Boolean
        ObjectDisposedException.ThrowIf(_disposed, Me)
        If _started Then Return True
        If Not ScheduledKitHost.Current.FeatureOffered("scheduled") Then
            ' Rule 36: a service whose program's switch is off takes no part and stops.
            _refusedOff = True
            Return False
        End If
        _refusedOff = False
        If ScheduledElection.Product = "Sza.ScheduledKit" Then
            Throw New InvalidOperationException("Install the scheduled kit host with its product id before starting.")
        End If
        Volatile.Write(_started, True)
        AddHandler _engine.Changed, AddressOf OnEngineChanged
        AddHandler _engine.ServiceStopRequested, AddressOf OnServiceStopRequested
        Try
            _engine.Start()
            If HostMode = ScheduledHostMode.App Then
                AddHandler SystemEvents.PowerModeChanged, AddressOf OnPowerModeChanged
                AddHandler SystemEvents.TimeChanged, AddressOf OnTimeChanged
            End If
        Catch
            Dispose()
            Throw
        End Try
        Return True
    End Function

    Public ReadOnly Property IsStarted As Boolean
        Get
            Return Volatile.Read(_started) AndAlso Not Volatile.Read(_disposed)
        End Get
    End Property

    Public ReadOnly Property IsHosting As Boolean
        Get
            Return IsStarted AndAlso _engine.IsHosting
        End Get
    End Property

    ''' <summary>Stable product id of the elected host, or empty when no notice is available.</summary>
    Public ReadOnly Property HostProduct As String
        Get
            Return If(IsStarted, _engine.HostProduct, String.Empty)
        End Get
    End Property

    ''' <summary>App or service, as constructed.</summary>
    Public ReadOnly Property HostMode As ScheduledHostMode
        Get
            Return _engine.HostMode
        End Get
    End Property

    ''' <summary>Rule 33 / S1: true while the list runs in a service and this program stays out of the election; the host
    ''' shows "your list runs in <see cref="ServiceHostProduct"/>'s service".</summary>
    Public ReadOnly Property HostedByService As Boolean
        Get
            Return IsStarted AndAlso Not _engine.IsHosting AndAlso _engine.ServiceHostProduct.Length > 0
        End Get
    End Property

    ''' <summary>The product id of the service that runs the list, or empty (rule 33).</summary>
    Public ReadOnly Property ServiceHostProduct As String
        Get
            Return If(IsStarted, _engine.ServiceHostProduct, String.Empty)
        End Get
    End Property

    ''' <summary>Rules 36 and 37: why a service-mode session's service should stop; None while it keeps running.
    ''' ComponentOff also when <see cref="Start"/> refused because the program's switch is off.</summary>
    Public ReadOnly Property ServiceStopReason As ScheduledServiceStopReason
        Get
            If _engine.HostMode <> ScheduledHostMode.Service Then Return ScheduledServiceStopReason.None
            If _refusedOff Then Return ScheduledServiceStopReason.ComponentOff
            Return _engine.ServiceStopReason
        End Get
    End Property

    ''' <summary>Raised once, on whatever thread, when a service-mode session finds its service should stop
    ''' (<see cref="ServiceStopReason"/>). The service stops with no failure, so the system does not restart it.</summary>
    Public Event ServiceStopRequested As EventHandler

    ''' <summary>Rule 37: the orderly stop a service calls on stop and pre-shutdown (rule 16). Arms nothing more, lets a
    ''' running run end within <paramref name="grace"/> (default 20 seconds), then cancels what still runs and closes
    ''' host.json last. The session is disposed afterwards.</summary>
    Public Async Function StopOrderlyAsync(Optional grace As TimeSpan? = Nothing) As Task
        If Volatile.Read(_disposed) Then Return
        If Volatile.Read(_started) Then
            Await _engine.StopOrderlyAsync(If(grace, TimeSpan.FromSeconds(20))).ConfigureAwait(False)
        End If
        Dispose()
    End Function

    Private Sub OnServiceStopRequested(sender As Object, e As EventArgs)
        RaiseEvent ServiceStopRequested(Me, EventArgs.Empty)
    End Sub

    Public ReadOnly Property IsWaitingForHost As Boolean
        Get
            Return IsStarted AndAlso _engine.IsWaitingForHost AndAlso Not _engine.StoreTooNew
        End Get
    End Property

    Public ReadOnly Property HostUnavailable As Boolean
        Get
            Return IsStarted AndAlso (_engine.HostUnavailable OrElse _engine.StoreTooNew)
        End Get
    End Property

    ''' <summary>The shared pause; a dormant session reads it without acquiring the election.</summary>
    Public ReadOnly Property Paused As Boolean
        Get
            If Volatile.Read(_disposed) OrElse Not ScheduledKitHost.Current.FeatureOffered("scheduled") Then Return False
            Return If(IsStarted, _engine.Paused, _store.ReadPaused())
        End Get
    End Property

    ''' <summary>The engine's machine switch (<c>Scheduled_FeatureEnabled</c>), kept in the host's settings hive.
    ''' A host with its own scheduled-worker switch should keep this aligned on start and inside
    ''' <see cref="WriteFeatureEnabled"/>, and bind <see cref="ReadFeatureEnabled"/> / <see cref="WriteFeatureEnabled"/>
    ''' so the manager window reflects the host's active state even when the operation list is empty.</summary>
    Public Property FeatureEnabled As Boolean
        Get
            ObjectDisposedException.ThrowIf(_disposed, Me)
            Return _engine.FeatureEnabled
        End Get
        Set(value As Boolean)
            ObjectDisposedException.ThrowIf(_disposed, Me)
            _engine.FeatureEnabled = value
        End Set
    End Property

    ''' <summary>Optional reader for the master switch shown by the manager window (<c>managerSchedFeature</c>,
    ''' head summary, alarm state and service row). Set together with <see cref="WriteFeatureEnabled"/> so a host
    ''' with its own worker switch stays aligned when the list is empty and <c>FollowList</c> writes
    ''' <c>Scheduled_FeatureEnabled=0</c>. When Nothing, reads <see cref="FeatureEnabled"/>.</summary>
    Public Property ReadFeatureEnabled As Func(Of Boolean)
        Get
            Return _context.FeatureEnabled
        End Get
        Set(value As Func(Of Boolean))
            _context.FeatureEnabled = value
        End Set
    End Property

    ''' <summary>Optional writer invoked when the user toggles <c>managerSchedFeature</c>. Set together with
    ''' <see cref="ReadFeatureEnabled"/>; keep <see cref="FeatureEnabled"/> aligned inside it when operations may
    ''' stay loaded. When Nothing, writes <see cref="FeatureEnabled"/>.</summary>
    Public Property WriteFeatureEnabled As Action(Of Boolean)
        Get
            Return _context.SetFeatureEnabled
        End Get
        Set(value As Action(Of Boolean))
            _context.SetFeatureEnabled = value
        End Set
    End Property

    ''' <summary>Changes the shared pause from a running session, even when another process hosts the store.</summary>
    Public Function TrySetPaused(value As Boolean) As Boolean
        Return IsStarted AndAlso _engine.TrySetPaused(value)
    End Function

    ''' <summary>Requests one operation, including while paused. A non-host forwards the request to the elected host.</summary>
    Public Function RunNow(operationId As String) As TriggerOutcome
        If Not IsStarted OrElse String.IsNullOrEmpty(operationId) Then Return TriggerOutcome.NothingToRun
        Return _engine.RunNow(operationId)
    End Function

    ''' <summary>Requests all enabled operations. Refused while paused.</summary>
    Public Function RunAllNow() As TriggerOutcome
        If Not IsStarted Then Return TriggerOutcome.NothingToRun
        Return _engine.RunAllNow()
    End Function

    ''' <summary>Rechecks the due slots after resume or a clock or time-zone change. System events call this
    ''' automatically; a host may also call it from its own wake handling.</summary>
    Public Sub Wake()
        If Not IsStarted Then Return
        TimeZoneInfo.ClearCachedData()
        _engine.Wake()
    End Sub

    Public ReadOnly Property TrayState As ScheduledTrayState
        Get
            If Not IsStarted Then Return ScheduledTrayState.Idle
            If _engine.Snapshot().Any(Function(item) item.IsRunning OrElse item.IsQueued) Then Return ScheduledTrayState.Running
            If _engine.Paused Then Return ScheduledTrayState.Paused
            If _engine.LastFailure IsNot Nothing Then Return ScheduledTrayState.Failed
            Return ScheduledTrayState.Idle
        End Get
    End Property

    ''' <summary>Every readable operation of the store, oldest first.</summary>
    Public Function ListOperations() As IReadOnlyList(Of ScheduledOperationSummary)
        ObjectDisposedException.ThrowIf(_disposed, Me)
        Return Snapshot().
            Select(Function(item) New ScheduledOperationSummary(item.Operation.Id, item.Operation.DisplayName(), item.Operation.Enabled)).
            ToList().AsReadOnly()
    End Function

    ''' <summary>The answering side of the remote schedule over this store (FMSWIN-0968): the host opens the schedule box
    ''' with its own exchange client and passes the clear payload to <see cref="ScheduledRemoteDispatcher.AnswerAsync"/>.
    ''' <paramref name="places"/> Nothing = the product's resource registry; an empty list offers no places.</summary>
    Public Function CreateRemoteDispatcher(localDeviceId As String, consentPrompt As IScheduledRemoteConsentPrompt,
                                           Optional places As Func(Of IReadOnlyList(Of ScheduledRemotePlace)) = Nothing) As ScheduledRemoteDispatcher
        ObjectDisposedException.ThrowIf(_disposed, Me)
        Dim offered As Boolean = ScheduledKitHost.Current.FeatureOffered("scheduled")
        Return New ScheduledRemoteDispatcher(If(offered, _engine, Nothing), localDeviceId, offered, consentPrompt) With {
            .PlacesSource = places}
    End Function

    ''' <summary>The list window «Операции по расписанию» over this store, for the host's kit catalog.</summary>
    Public Function ManagerWindow() As WindowSpec
        EnsureOffered()
        Return ScheduledWindowSpecs.Manager(_context)
    End Function

    ''' <summary>The journal window over this store, for the host's kit catalog.</summary>
    Public Function JournalWindow() As WindowSpec
        EnsureOffered()
        Return ScheduledWindowSpecs.Journal(_context)
    End Function

    ''' <summary>Opens the D5 "New scheduled operation" editor dialog pre-filled with <paramref name="folder"/>,
    ''' shows the password-not-stored notice if needed, and refreshes the list session (FMSWIN-0986).</summary>
    Public Function EditNewOperationAsync(session As IPageSession, Optional folder As String = "") As Task
        EnsureOffered()
        Return _context.EditOperationAsync(session, Nothing, If(folder, ""))
    End Function

    ''' <summary>The canonical spelling of a folder path, or "" when it is not acceptable (FMSWIN-0986). A relative path
    ''' is resolved against <paramref name="workingDir"/> when <paramref name="workingDir"/> is fully qualified, matching
    ''' the Share Manager's command-line resolution.</summary>
    Public Shared Function CanonicalFolder(raw As String, Optional workingDir As String = Nothing) As String
        If String.IsNullOrWhiteSpace(raw) Then Return ""
        Dim candidate As String = raw.Trim()
        Try
            If Not Path.IsPathFullyQualified(candidate) AndAlso Not String.IsNullOrWhiteSpace(workingDir) AndAlso
               Path.IsPathFullyQualified(workingDir) Then
                candidate = Path.GetFullPath(candidate, workingDir)
            End If
        Catch ex As Exception When TypeOf ex Is ArgumentException OrElse TypeOf ex Is NotSupportedException OrElse
                                   TypeOf ex Is PathTooLongException
            Return ""
        End Try
        Return ScheduledPaths.CanonicalFolder(candidate)
    End Function

    Private Function Snapshot() As IReadOnlyList(Of ScheduledOperationState)
        If Volatile.Read(_disposed) OrElse Not ScheduledKitHost.Current.FeatureOffered("scheduled") Then Return Array.Empty(Of ScheduledOperationState)()
        If IsStarted Then Return _engine.Snapshot()
        Return _store.LoadAll().Select(Function(op) New ScheduledOperationState(op, False, False)).ToList()
    End Function

    Private Sub EnsureOffered()
        ObjectDisposedException.ThrowIf(_disposed, Me)
        If Not ScheduledKitHost.Current.FeatureOffered("scheduled") Then Throw New InvalidOperationException("Scheduled operations are off.")
    End Sub

    Private Sub OnPowerModeChanged(sender As Object, e As PowerModeChangedEventArgs)
        If e.Mode = PowerModes.Resume Then OnTimeChanged(sender, EventArgs.Empty)
    End Sub

    Private Sub OnTimeChanged(sender As Object, e As EventArgs)
        Try
            Wake()
        Catch ex As Exception
            AppFileLogger.LogException("Scheduled operations: wake", ex)
        End Try
    End Sub

    Private Sub OnEngineChanged(sender As Object, e As EventArgs)
        Dim version As Long = Interlocked.Increment(_trayVersion)
        If IsStarted Then ReportTrayState(version, TrayState)
    End Sub

    Private Sub ReportTrayState(version As Long, state As ScheduledTrayState)
        SyncLock _trayGate
            ' A worker's earlier snapshot may arrive after a later one, including the final idle notification.
            If version <= _reportedTrayVersion Then Return
            _reportedTrayVersion = version
            If _lastTrayState = CInt(state) Then Return
            _lastTrayState = CInt(state)
            Try
                If HostMode = ScheduledHostMode.Service Then
                    AppFileLogger.WriteLine("Scheduled service: tray state " & state.ToString())
                Else
                    ScheduledKitHost.Current.TrayStateChanged(state)
                End If
            Catch ex As Exception
                AppFileLogger.LogException("Scheduled operations: tray state", ex)
            End Try
        End SyncLock
    End Sub

    Private Sub NotifyError(op As ScheduledOperation, result As ScheduledRunResult)
        If Not IsStarted Then Return
        If HostMode = ScheduledHostMode.Service Then
            AppFileLogger.WriteLine("Scheduled service: run " & result.Outcome.ToString())
            Return
        End If
        Dim failure As New ScheduledFailureInfo(op.Id, op.DisplayName(), result.Outcome, op.Record.LastError)
        Dim text As String = ScheduledText.FailureHint(failure)
        If text.Length > 0 Then ScheduledKitHost.Current.NotifyError(ScheduledKitHost.Current.ProductName, text)
    End Sub

    ''' <summary>Stops timers and cancels runs, waits for pending run and journal writes, then releases the store.
    ''' The host must dispose before turning the component off or exiting.</summary>
    Public Sub Dispose() Implements IDisposable.Dispose
        If _disposed Then Return
        Volatile.Write(_disposed, True)
        Try
            If _started Then
                RemoveHandler _engine.Changed, AddressOf OnEngineChanged
                RemoveHandler _engine.ServiceStopRequested, AddressOf OnServiceStopRequested
                If HostMode = ScheduledHostMode.App Then
                    Try
                        RemoveHandler SystemEvents.PowerModeChanged, AddressOf OnPowerModeChanged
                    Finally
                        RemoveHandler SystemEvents.TimeChanged, AddressOf OnTimeChanged
                    End Try
                End If
            End If
        Finally
            _engine.Dispose()
            _engine.WhenIdleAsync().GetAwaiter().GetResult()
            If _started Then ReportTrayState(Interlocked.Increment(_trayVersion), ScheduledTrayState.Idle)
        End Try
    End Sub

End Class
