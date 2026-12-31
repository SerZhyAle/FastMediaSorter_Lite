Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Threading
Imports System.Threading.Tasks

''' <summary>
''' One process-wide snapshot service (structure/sm-shell.md 5.3, spec 10-A1). Owns local and full refreshes,
''' active check tracking, worker-status caching (5 s dedup on local ticks) and background polling
''' (10 s while a subscribed window is visible, 30 s while hidden and the server runs, off otherwise).
''' </summary>
Friend NotInheritable Class ManagerSnapshotService
    Implements IDisposable

    Private Shared ReadOnly StatusCacheWindow As TimeSpan = TimeSpan.FromSeconds(5)
    Private Shared ReadOnly VisibleTickInterval As TimeSpan = TimeSpan.FromSeconds(10)
    Private Shared ReadOnly HiddenSharingTickInterval As TimeSpan = TimeSpan.FromSeconds(30)

    Private Shared ReadOnly _instance As New ManagerSnapshotService(isTestDouble:=False)

    Friend Shared ReadOnly Property Instance As ManagerSnapshotService
        Get
            Return _instance
        End Get
    End Property

    Private ReadOnly _gate As New Object()
    Private ReadOnly _isTestDouble As Boolean
    Private ReadOnly _checkingIds As New HashSet(Of String)(StringComparer.Ordinal)
    Private ReadOnly _subscribers As New List(Of Action)()
    Private ReadOnly _timer As System.Threading.Timer

    Private _current As ManagerSnapshot = ManagerSnapshot.Empty
    ''' <summary>The reads behind <see cref="_current"/>, swapped with it; Nothing before the first refresh.</summary>
    Private _currentInputs As ManagerSnapshotInputs
    Private _lastFullRun As DateTime?
    Private _lastWorkerStatus As WorkerStatus
    Private _lastWorkerStatusAt As DateTime?
    Private _workerAnsweredOnce As Boolean
    Private _lastInternetLine As DiagnosticLine
    Private _lastInternetReadAt As DateTime?
    Private _lastLocalServerHasAccount As Boolean?
    ''' <summary>The last full run's FileDO lookup; local ticks do not look and must not erase the answer.</summary>
    Private _lastFileDoPresent As Boolean?
    Private _localRefreshInFlight As Boolean
    Private _localRefreshAgain As Boolean
    Private _localRefreshTask As Task
    Private _fullRunActive As Boolean
    Private _fullRunCts As CancellationTokenSource
    Private _windowVisible As Boolean
    Private _disposed As Boolean

    Friend Event Changed As EventHandler

    Private Sub New(isTestDouble As Boolean, Optional fixedSnapshot As ManagerSnapshot = Nothing)
        _isTestDouble = isTestDouble
        If fixedSnapshot IsNot Nothing Then _current = fixedSnapshot
        If Not isTestDouble Then
            _timer = New System.Threading.Timer(AddressOf OnTimerTick, Nothing, Timeout.Infinite, Timeout.Infinite)
            AddHandler LiveBroadcastHost.StateChanged, AddressOf OnLiveStateChanged
        End If
    End Sub

    ''' <summary>Creates a test service that never reads the machine and always serves <paramref name="snapshot"/>.</summary>
    Friend Shared Function ForTests(snapshot As ManagerSnapshot) As ManagerSnapshotService
        Return New ManagerSnapshotService(isTestDouble:=True, fixedSnapshot:=If(snapshot, ManagerSnapshot.Empty))
    End Function

    Friend ReadOnly Property Current As ManagerSnapshot
        Get
            SyncLock _gate
                Return _current
            End SyncLock
        End Get
    End Property

    Friend ReadOnly Property LastFullRun As DateTime?
        Get
            SyncLock _gate
                Return _lastFullRun
            End SyncLock
        End Get
    End Property

    Friend ReadOnly Property FullRunActive As Boolean
        Get
            SyncLock _gate
                Return _fullRunActive
            End SyncLock
        End Get
    End Property

    Friend ReadOnly Property LastWorkerStatus As WorkerStatus
        Get
            SyncLock _gate
                Return _lastWorkerStatus
            End SyncLock
        End Get
    End Property

    ''' <summary>The legacy overview cards' inputs, made from the same reads as <see cref="Current"/> (kept until 10-J,
    ''' so the old window reads nothing of its own); Nothing before the first refresh. <paramref name="takenFrom"/>
    ''' receives the snapshot those reads belong to, read under the same lock.</summary>
    Friend Function CurrentOverviewInputs(Optional ByRef takenFrom As ManagerSnapshot = Nothing) As OverviewInputs
        SyncLock _gate
            takenFrom = _current
            If _currentInputs Is Nothing Then Return Nothing
            Return _currentInputs.ToOverviewInputs(_current.TakenAt)
        End SyncLock
    End Function

    ''' <summary>True for a check token while that check runs, and for a part id while any check of that part runs.</summary>
    Friend Function IsChecking(id As String) As Boolean
        If String.IsNullOrEmpty(id) Then Return False
        SyncLock _gate
            If _checkingIds.Contains(id) Then Return True
            Select Case id
                Case "sharing"
                    Return _checkingIds.Contains("server-features") OrElse
                           _checkingIds.Contains("worker") OrElse
                           _checkingIds.Contains("listener") OrElse
                           _checkingIds.Contains("firewall") OrElse
                           _checkingIds.Contains("internet")
                Case "scheduling"
                    Return _checkingIds.Contains("schedule-paused") OrElse
                           _checkingIds.Contains("operation-last-run") OrElse
                           _checkingIds.Contains("filedo")
                Case "exchange-account"
                    Return _checkingIds.Contains("account")
                Case "exchange-server"
                    Return _checkingIds.Contains("local-exchange-server")
                Case Else
                    Return False
            End Select
        End SyncLock
    End Function

    Friend Function Subscribe(changedHandler As Action) As IDisposable
        If changedHandler Is Nothing Then Return New Unsubscriber(Me, Nothing)
        SyncLock _gate
            _subscribers.Add(changedHandler)
        End SyncLock
        UpdateTickSchedule()
        Return New Unsubscriber(Me, changedHandler)
    End Function

    Friend Sub SetWindowVisible(visible As Boolean)
        If _isTestDouble Then Return
        SyncLock _gate
            _windowVisible = visible
        End SyncLock
        UpdateTickSchedule()
    End Sub

    ''' <summary>True when a newly observed worker status changes reachability or rail capability flags relative
    ''' to the current snapshot and previously observed status.</summary>
    Friend Shared Function ShouldRefreshSnapshotOnWorkerStatus(current As ManagerSnapshot,
                                                               previousStatus As WorkerStatus,
                                                               nextStatus As WorkerStatus) As Boolean
        If nextStatus Is Nothing Then Return False
        Dim prevBroadcasts As Boolean = If(current IsNot Nothing, current.BroadcastsOffered, False)
        Dim prevDisks As Boolean = DiskSharing.Supported(previousStatus)
        Dim prevReachable As Boolean = current IsNot Nothing AndAlso current.Counters IsNot Nothing AndAlso current.Counters.Reachable
        Dim prevRunning As Boolean = current IsNot Nothing AndAlso current.Counters IsNot Nothing AndAlso current.Counters.Running
        Return (BroadcastPage.ShouldOffer(nextStatus) <> prevBroadcasts) OrElse
               (DiskSharing.Supported(nextStatus) <> prevDisks) OrElse
               (Not prevReachable) OrElse
               (nextStatus.Running <> prevRunning)
    End Function

    ''' <summary>Records a worker status read by another surface (e.g. legacy MainWindow 10 s tick) so local ticks
    ''' reuse it within the 5 s window.</summary>
    Friend Sub NoteWorkerStatus(st As WorkerStatus)
        If _isTestDouble Then Return
        Dim shouldRefreshSnapshot As Boolean = False
        SyncLock _gate
            shouldRefreshSnapshot = ShouldRefreshSnapshotOnWorkerStatus(_current, _lastWorkerStatus, st)
            _lastWorkerStatus = st
            _lastWorkerStatusAt = DateTime.Now
            If st IsNot Nothing Then _workerAnsweredOnce = True
        End SyncLock
        UpdateTickSchedule()
        If shouldRefreshSnapshot Then
            Dim ignored As Task = RefreshLocalAsync(CancellationToken.None)
        End If
    End Sub

    ''' <summary>Local reads only: no network, no internet probe, no local exchange binary inspect. One
    ''' <see cref="ShareController.GetStatusAsync"/> per refresh, skipped when the cached status is younger than 5 s.</summary>
    Friend Function RefreshLocalAsync(ct As CancellationToken) As Task
        If _isTestDouble Then Return Task.CompletedTask
        SyncLock _gate
            If _localRefreshInFlight Then
                _localRefreshAgain = True
                Return Task.CompletedTask
            End If
            _localRefreshInFlight = True
            Dim run As Task = RunLocalLoopAsync(ct)
            If Not run.IsCompleted Then _localRefreshTask = run
            Return run
        End SyncLock
    End Function

    ''' <summary>Ensures a worker status has been read at least once when sharing is installed and enabled.
    ''' Joins any in-flight local refresh instead of returning early while the snapshot is still empty.</summary>
    Friend Async Function EnsureWorkerStatusAsync(ct As CancellationToken) As Task(Of WorkerStatus)
        If _isTestDouble Then Return LastWorkerStatus
        Dim existing As WorkerStatus = LastWorkerStatus
        If existing IsNot Nothing Then Return existing

        Dim sftpInstalled As Boolean = InstallComponentSelection.Current.Sharing AndAlso WorkerProcess.IsAvailable()
        Dim featuresOn As Boolean = ServerFeatures.IsEnabled()
        If Not (sftpInstalled AndAlso featuresOn) Then Return Nothing

        Dim active As Task = StartOrJoinLocalRefresh()
        If active IsNot Nothing Then
            Await active.WaitAsync(ct).ConfigureAwait(False)
        End If
        Return LastWorkerStatus
    End Function

    ''' <summary>Queries the worker directly for a fresh status (bypassing the 5 s local cache)
    ''' so an explicit Retry on a failed page observes the worker's latest probe outcome.</summary>
    Friend Async Function RefreshWorkerStatusAsync(ct As CancellationToken) As Task(Of WorkerStatus)
        If _isTestDouble Then Return LastWorkerStatus
        Dim sftpInstalled As Boolean = InstallComponentSelection.Current.Sharing AndAlso WorkerProcess.IsAvailable()
        Dim featuresOn As Boolean = ServerFeatures.IsEnabled()
        If Not (sftpInstalled AndAlso featuresOn) Then Return Nothing

        Dim st As WorkerStatus = Await ShareController.GetStatusAsync().ConfigureAwait(False)
        ct.ThrowIfCancellationRequested()
        NoteWorkerStatus(st)
        Return st
    End Function

    Private Function StartOrJoinLocalRefresh() As Task
        SyncLock _gate
            If _localRefreshInFlight AndAlso _localRefreshTask IsNot Nothing Then
                Return _localRefreshTask
            End If
            _localRefreshInFlight = True
            Dim run As Task = RunLocalLoopAsync(CancellationToken.None)
            If Not run.IsCompleted Then _localRefreshTask = run
            Return run
        End SyncLock
    End Function

    Private Async Function RunLocalLoopAsync(ct As CancellationToken) As Task
        Try
            Do
                SyncLock _gate
                    _localRefreshAgain = False
                End SyncLock
                If ct.IsCancellationRequested Then Exit Do
                Await RunLocalOnceAsync(ct).ConfigureAwait(False)
            Loop While TakeRefreshAgain() AndAlso Not ct.IsCancellationRequested
        Catch ex As OperationCanceledException
        Catch ex As Exception
            AppFileLogger.LogException("Share Manager snapshot: local refresh", ex)
        Finally
            SyncLock _gate
                _localRefreshInFlight = False
                _localRefreshTask = Nothing
            End SyncLock
            UpdateTickSchedule()
        End Try
    End Function

    ''' <summary>Full check run ("Проверить снова"): fresh worker status (never skipped), local firewall check,
    ''' FileDO lookup, local exchange server inspect and the outside internet probe. Returns False when the run fails or is canceled.</summary>
    Friend Async Function RefreshAllAsync(ct As CancellationToken) As Task(Of Boolean)
        If _isTestDouble Then Return True
        Dim linked As CancellationTokenSource = Nothing
        SyncLock _gate
            If _fullRunActive Then Return False
            _fullRunActive = True
            _fullRunCts = CancellationTokenSource.CreateLinkedTokenSource(ct)
            linked = _fullRunCts
        End SyncLock
        RaiseChanged()

        Dim succeeded As Boolean = False
        Dim token As CancellationToken = linked.Token
        Try
            SetChecking(True, "autostart", "schedule-paused", "operation-last-run", "filedo",
                        "server-features", "worker", "listener", "firewall", "account", "local-exchange-server")
            RaiseChanged()

            Dim st As WorkerStatus = Nothing
            Dim statusAt As DateTime? = Nothing
            Dim sftpInstalled As Boolean = InstallComponentSelection.Current.Sharing AndAlso WorkerProcess.IsAvailable()
            Dim featuresOn As Boolean = ServerFeatures.IsEnabled()
            If sftpInstalled AndAlso featuresOn Then
                Try
                    st = Await ShareController.GetStatusAsync().ConfigureAwait(False)
                    statusAt = DateTime.Now
                    SyncLock _gate
                        _lastWorkerStatus = st
                        _lastWorkerStatusAt = statusAt
                        If st IsNot Nothing Then _workerAnsweredOnce = True
                    End SyncLock
                Catch ex As Exception
                    AppFileLogger.LogException("Share Manager snapshot: full status read", ex)
                End Try
            End If
            token.ThrowIfCancellationRequested()

            If st IsNot Nothing AndAlso st.Running AndAlso st.ListenPort > 0 Then
                Dim port As Integer = st.ListenPort
                If SharePortCheck.VerdictFor(port) = PortVerdict.NotChecked Then
                    Dim lan As String = If(st.Reachability IsNot Nothing, If(st.Reachability.LanAddress, ""), "")
                    Try
                        Await Task.Run(Function() SharePortCheck.Run(port, lan), token).ConfigureAwait(False)
                    Catch ex As OperationCanceledException
                        Throw
                    Catch ex As Exception
                        AppFileLogger.LogException("Share Manager snapshot: full port check", ex)
                    End Try
                End If
            End If
            token.ThrowIfCancellationRequested()

            Dim inputs As ManagerSnapshotInputs = ManagerSnapshotInputs.ReadLocalSnapshot(st, statusAt)
            If inputs.SftpInstalled Then
                Try
                    inputs.FirewallBlockRuleFound = Await Task.Run(Function() SharePortCheck.CheckExplicitBlockRule(), token).ConfigureAwait(False)
                Catch ex As OperationCanceledException
                    Throw
                Catch ex As Exception
                    AppFileLogger.LogException("Share Manager snapshot: full block rule check", ex)
                End Try
            End If
            Dim background = Await ManagerSnapshotInputs.ReadBackgroundAsync(
                inputs.ExchangeServerInstalled, inputs.ScheduledInstalled,
                readFileDo:=True, inspectLocalExchangeServer:=True, ct:=token).ConfigureAwait(False)
            token.ThrowIfCancellationRequested()

            Dim now As DateTime = DateTime.Now
            inputs.ApplyBackground(background, now)
            If background.LocalServerHasAccount.HasValue Then
                SyncLock _gate
                    _lastLocalServerHasAccount = background.LocalServerHasAccount
                End SyncLock
            Else
                SyncLock _gate
                    inputs.LocalServerHasAccount = _lastLocalServerHasAccount
                End SyncLock
            End If

            SetChecking(False, "autostart", "schedule-paused", "operation-last-run", "filedo",
                        "server-features", "worker", "listener", "firewall", "account", "local-exchange-server")

            ' Outside internet probe only inside RefreshAllAsync when an external endpoint exists.
            If inputs.SftpInstalled AndAlso inputs.SftpRunning AndAlso Not inputs.IsCgnat AndAlso
               Not String.IsNullOrEmpty(inputs.ExternalHost) AndAlso inputs.ExternalPort > 0 Then
                SetChecking(True, "internet")
                RaiseChanged()
                Try
                    Dim outcome As SftpProbe.ProbeResult = Await SftpProbe.ProbeAsync(inputs.ExternalHost, inputs.ExternalPort).ConfigureAwait(False)
                    token.ThrowIfCancellationRequested()
                    Dim verdict As DiagnosticVerdict = InternetVerdictFor(outcome)
                    Dim probeTime As DateTime = DateTime.Now
                    Dim line As DiagnosticLine = DiagnosticsModel.InternetLine(verdict, "")
                    line.TakenAt = probeTime
                    SyncLock _gate
                        _lastInternetLine = line
                        _lastInternetReadAt = probeTime
                    End SyncLock
                Catch ex As OperationCanceledException
                    Throw
                Catch ex As Exception
                    AppFileLogger.LogException("Share Manager snapshot: internet probe", ex)
                Finally
                    SetChecking(False, "internet")
                End Try
            End If

            SyncLock _gate
                inputs.InternetLine = _lastInternetLine
                inputs.InternetReadAt = _lastInternetReadAt
                inputs.WorkerAnsweredOnce = _workerAnsweredOnce
                _lastFileDoPresent = inputs.FileDoPresent
            End SyncLock

            Dim completedAt As DateTime = DateTime.Now
            RecordPhoneSeenIfNeeded(inputs)
            Dim snap As ManagerSnapshot = ManagerSnapshotBuilder.Build(inputs, completedAt, completedAt)
            SyncLock _gate
                _current = snap
                _currentInputs = inputs
                _lastFullRun = completedAt
            End SyncLock
            succeeded = True
            RaiseChanged()
        Catch ex As OperationCanceledException
        Catch ex As Exception
            AppFileLogger.LogException("Share Manager snapshot: full refresh", ex)
        Finally
            ClearAllChecking()
            SyncLock _gate
                _fullRunActive = False
                If _fullRunCts Is linked Then _fullRunCts = Nothing
            End SyncLock
            If linked IsNot Nothing Then linked.Dispose()
            RaiseChanged()
            UpdateTickSchedule()
        End Try
        Return succeeded
    End Function

    Friend Function CancelFullRunAsync() As Task
        Dim cts As CancellationTokenSource = Nothing
        SyncLock _gate
            cts = _fullRunCts
        End SyncLock
        If cts IsNot Nothing Then
            Try
                cts.Cancel()
            Catch
            End Try
        End If
        Return Task.CompletedTask
    End Function

    Private Async Function RunLocalOnceAsync(ct As CancellationToken) As Task
        Dim st As WorkerStatus = Nothing
        Dim statusAt As DateTime? = Nothing
        Dim needWorkerRead As Boolean = False

        Dim sftpInstalled As Boolean = InstallComponentSelection.Current.Sharing AndAlso WorkerProcess.IsAvailable()
        Dim featuresOn As Boolean = ServerFeatures.IsEnabled()

        SyncLock _gate
            st = _lastWorkerStatus
            statusAt = _lastWorkerStatusAt
            If sftpInstalled AndAlso featuresOn Then
                needWorkerRead = (Not statusAt.HasValue) OrElse (DateTime.Now - statusAt.Value >= StatusCacheWindow)
            End If
        End SyncLock

        If needWorkerRead Then
            Try
                st = Await ShareController.GetStatusAsync().ConfigureAwait(False)
                statusAt = DateTime.Now
                SyncLock _gate
                    _lastWorkerStatus = st
                    _lastWorkerStatusAt = statusAt
                    If st IsNot Nothing Then _workerAnsweredOnce = True
                End SyncLock
            Catch ex As Exception
                AppFileLogger.LogException("Share Manager snapshot: status read", ex)
            End Try
        End If
        ct.ThrowIfCancellationRequested()

        If sftpInstalled AndAlso featuresOn AndAlso st IsNot Nothing AndAlso st.Running AndAlso st.ListenPort > 0 Then
            Dim port As Integer = st.ListenPort
            If SharePortCheck.VerdictFor(port) = PortVerdict.NotChecked Then
                Dim lan As String = If(st.Reachability IsNot Nothing, If(st.Reachability.LanAddress, ""), "")
                Try
                    Await Task.Run(Function() SharePortCheck.Run(port, lan), ct).ConfigureAwait(False)
                Catch ex As OperationCanceledException
                    Throw
                Catch ex As Exception
                    AppFileLogger.LogException("Share Manager snapshot: local port check", ex)
                End Try
            End If
        End If
        ct.ThrowIfCancellationRequested()

        Dim inputs As ManagerSnapshotInputs = ManagerSnapshotInputs.ReadLocalSnapshot(st, statusAt)
        If inputs.SftpInstalled Then
            Try
                inputs.FirewallBlockRuleFound = Await Task.Run(Function() SharePortCheck.CheckExplicitBlockRule(), ct).ConfigureAwait(False)
            Catch ex As OperationCanceledException
                Throw
            Catch ex As Exception
                AppFileLogger.LogException("Share Manager snapshot: local block rule check", ex)
            End Try
        End If
        Dim background = Await ManagerSnapshotInputs.ReadBackgroundAsync(
            inputs.ExchangeServerInstalled, inputs.ScheduledInstalled,
            readFileDo:=False, inspectLocalExchangeServer:=False, ct:=ct).ConfigureAwait(False)
        ct.ThrowIfCancellationRequested()

        Dim now As DateTime = DateTime.Now
        inputs.ApplyBackground(background, now)

        Dim fullRunAt As DateTime?
        SyncLock _gate
            inputs.InternetLine = _lastInternetLine
            inputs.InternetReadAt = _lastInternetReadAt
            inputs.LocalServerHasAccount = _lastLocalServerHasAccount
            inputs.FileDoPresent = _lastFileDoPresent
            inputs.WorkerAnsweredOnce = _workerAnsweredOnce
            fullRunAt = _lastFullRun
        End SyncLock

        RecordPhoneSeenIfNeeded(inputs)
        Dim snap As ManagerSnapshot = ManagerSnapshotBuilder.Build(inputs, now, fullRunAt)
        SyncLock _gate
            _current = snap
            _currentInputs = inputs
        End SyncLock
        RaiseChanged()
    End Function

    Private Shared Sub RecordPhoneSeenIfNeeded(inputs As ManagerSnapshotInputs)
        If inputs Is Nothing OrElse inputs.PhoneSeenStored Then Return
        If inputs.Counters IsNot Nothing AndAlso inputs.Counters.TotalConnections > 0 Then
            Try
                ShareSettings.WriteFirstStepsPhoneSeen(True)
                inputs.PhoneSeenStored = True
            Catch ex As Exception
                AppFileLogger.LogException("Share Manager snapshot: record phone seen", ex)
            End Try
        End If
    End Sub

    Private Shared Function InternetVerdictFor(outcome As SftpProbe.ProbeResult) As DiagnosticVerdict
        Select Case outcome
            Case SftpProbe.ProbeResult.SshOk : Return DiagnosticVerdict.Works
            Case SftpProbe.ProbeResult.Refused, SftpProbe.ProbeResult.Timeout : Return DiagnosticVerdict.Fails
            Case Else : Return DiagnosticVerdict.NotChecked
        End Select
    End Function

    Private Function TakeRefreshAgain() As Boolean
        SyncLock _gate
            Return _localRefreshAgain
        End SyncLock
    End Function

    Private Sub SetChecking(active As Boolean, ParamArray ids As String())
        SyncLock _gate
            For Each id As String In ids
                If String.IsNullOrEmpty(id) Then Continue For
                If active Then
                    _checkingIds.Add(id)
                Else
                    _checkingIds.Remove(id)
                End If
            Next
        End SyncLock
    End Sub

    Private Sub ClearAllChecking()
        SyncLock _gate
            _checkingIds.Clear()
        End SyncLock
    End Sub

    Private Sub UpdateTickSchedule()
        If _isTestDouble OrElse _timer Is Nothing Then Return
        Dim intervalMs As Integer = Timeout.Infinite
        SyncLock _gate
            If _disposed Then Return
            If _windowVisible AndAlso _subscribers.Count > 0 Then
                intervalMs = CInt(VisibleTickInterval.TotalMilliseconds)
            ElseIf _current.Counters IsNot Nothing AndAlso _current.Counters.Running Then
                ' The server runs (the tray's 30 s poll condition), also while a live broadcast puts the tray on air.
                intervalMs = CInt(HiddenSharingTickInterval.TotalMilliseconds)
            End If
        End SyncLock
        Try
            _timer.Change(intervalMs, intervalMs)
        Catch
        End Try
    End Sub

    Private Sub OnTimerTick(state As Object)
        If _isTestDouble OrElse _disposed Then Return
        Dim t As Task = RefreshLocalAsync(CancellationToken.None)
    End Sub

    Private Sub OnLiveStateChanged()
        If _isTestDouble OrElse _disposed Then Return
        Dim t As Task = RefreshLocalAsync(CancellationToken.None)
    End Sub

    ''' <summary>FMSWIN-1539: called by TrayContext when the host-owned exchange agent changes status, directory, or circle state.</summary>
    Friend Sub NotifyExchangeAgentChanged()
        If _isTestDouble OrElse _disposed Then Return
        Dim t As Task = RefreshLocalAsync(CancellationToken.None)
    End Sub

    Private Sub RaiseChanged()
        Dim snapshot As Action()
        SyncLock _gate
            snapshot = _subscribers.ToArray()
        End SyncLock
        For Each handler As Action In snapshot
            Try
                handler.Invoke()
            Catch ex As Exception
                AppFileLogger.LogException("Share Manager snapshot: subscriber", ex)
            End Try
        Next
        Try
            RaiseEvent Changed(Me, EventArgs.Empty)
        Catch ex As Exception
            AppFileLogger.LogException("Share Manager snapshot: changed event", ex)
        End Try
    End Sub

    Private Sub Unsubscribe(handler As Action)
        If handler Is Nothing Then Return
        SyncLock _gate
            _subscribers.Remove(handler)
        End SyncLock
        UpdateTickSchedule()
    End Sub

    Public Sub Dispose() Implements IDisposable.Dispose
        SyncLock _gate
            If _disposed Then Return
            _disposed = True
        End SyncLock
        If Not _isTestDouble Then
            RemoveHandler LiveBroadcastHost.StateChanged, AddressOf OnLiveStateChanged
        End If
        If _timer IsNot Nothing Then _timer.Dispose()
    End Sub

    Private NotInheritable Class Unsubscriber
        Implements IDisposable

        Private ReadOnly _owner As ManagerSnapshotService
        Private _handler As Action

        Friend Sub New(owner As ManagerSnapshotService, handler As Action)
            _owner = owner
            _handler = handler
        End Sub

        Public Sub Dispose() Implements IDisposable.Dispose
            Dim h As Action = Interlocked.Exchange(_handler, Nothing)
            If h IsNot Nothing Then _owner.Unsubscribe(h)
        End Sub
    End Class

End Class
