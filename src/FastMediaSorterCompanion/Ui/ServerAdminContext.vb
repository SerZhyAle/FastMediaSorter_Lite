Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks
Imports Sza.UiKit.Model

''' <summary>The server state W3 shows, read on a pool thread by Refresh and cached: no lambda of a W3 declaration
''' starts a process or a network call (KIT_API 2.9 rule 3). FMSWIN-0393 stage 15-B.</summary>
Friend NotInheritable Class ServerAdminContext
    Private Shared ReadOnly s_shared As New Lazy(Of ServerAdminContext)(AddressOf CreateLive, LazyThreadSafetyMode.ExecutionAndPublication)

    Private ReadOnly _gate As New Object()
    Private ReadOnly _subscribers As New List(Of Action)()
    Private ReadOnly _results As New Dictionary(Of String, ServerActionResult)(StringComparer.Ordinal)
    ''' <summary>The server state each page's last result was recorded in (see DropStaleFailures).</summary>
    Private ReadOnly _resultKinds As New Dictionary(Of String, ExchangeRunKind)(StringComparer.Ordinal)
    Private ReadOnly _readSnapshot As Func(Of CancellationToken, Task(Of ExchangeSnapshot))
    Private ReadOnly _loadAccounts As Func(Of CancellationToken, Task(Of ExchangeAccountsView))
    Private ReadOnly _loadDevices As Func(Of String, CancellationToken, Task(Of IReadOnlyList(Of ExchangeDeviceListRow)))
    Private ReadOnly _loadInvitations As Func(Of CancellationToken, Task(Of ExchangeAccountsView))
    Private ReadOnly _loadAudit As Func(Of CancellationToken, Task(Of ExchangeAdminAuditView))
    Private ReadOnly _localInstalledOverride As Boolean?

    Private _snapshot As ExchangeSnapshot
    Private _model As ExchangeGroupModel
    Private _accountsView As ExchangeAccountsView
    Private _auditView As ExchangeAdminAuditView
    Private _auditLoaded As Boolean
    Private _auditFailed As Boolean
    Private _visibilityResult As ServerActionResult

    Friend Sub New(settings As ExchangeSettings, snapshot As ExchangeSnapshot,
                   Optional readSnapshot As Func(Of CancellationToken, Task(Of ExchangeSnapshot)) = Nothing,
                   Optional loadAccounts As Func(Of CancellationToken, Task(Of ExchangeAccountsView)) = Nothing,
                   Optional loadDevices As Func(Of String, CancellationToken, Task(Of IReadOnlyList(Of ExchangeDeviceListRow))) = Nothing,
                   Optional loadInvitations As Func(Of CancellationToken, Task(Of ExchangeAccountsView)) = Nothing,
                   Optional loadAudit As Func(Of CancellationToken, Task(Of ExchangeAdminAuditView)) = Nothing,
                   Optional localInstalledOverride As Boolean? = Nothing,
                   Optional persistSettings As Boolean = True)
        Me.Settings = If(settings, New ExchangeSettings())
        _snapshot = If(snapshot, New ExchangeSnapshot())
        _model = ExchangeGroupModel.Build(_snapshot)
        Me.Run = New ExchangeRunController(Me.Settings)
        AddHandler Me.Run.ConsoleExited, AddressOf OnConsoleExited
        Me.Host = New ExchangeHostSettings()
        Me.Network = New ExchangeNetworkSettings(Me.Settings)
        Me.RemoteAdmin = New ExchangeRemoteAdminSettings()
        Me.PersistSettings = persistSettings
        _readSnapshot = readSnapshot
        _loadAccounts = loadAccounts
        _loadDevices = loadDevices
        _loadInvitations = loadInvitations
        _loadAudit = loadAudit
        _localInstalledOverride = localInstalledOverride
        SyncBaselines(_snapshot, _model)
    End Sub

    Private Shared Function CreateLive() As ServerAdminContext
        Dim settings As New ExchangeSettings()
        settings.Load()
        ' Probe-free read on construction (KIT_API 2.9 rule 3): RefreshAsync runs ExchangeSnapshot.Read() off the UI thread.
        Dim snap As ExchangeSnapshot = ExchangeSnapshot.ReadCheap()
        Return New ServerAdminContext(settings, snap)
    End Function

    ''' <summary>The one live context of the process, made on first use.</summary>
    Friend Shared ReadOnly Property [Shared] As ServerAdminContext
        Get
            Return s_shared.Value
        End Get
    End Property

    Friend ReadOnly Property Settings As ExchangeSettings
    Friend ReadOnly Property Run As ExchangeRunController
    Friend ReadOnly Property Host As ExchangeHostSettings
    Friend ReadOnly Property Network As ExchangeNetworkSettings
    Friend ReadOnly Property RemoteAdmin As ExchangeRemoteAdminSettings

    ''' <summary>False in fixtures so M17 WriteThenRead never writes to the user's real registry hive.</summary>
    Friend Property PersistSettings As Boolean = True

    ''' <summary>Seeded view for fixtures (no network / pipe calls).</summary>
    Friend Property InitialAccountsView As ExchangeAccountsView
        Get
            Return _accountsView
        End Get
        Set(value As ExchangeAccountsView)
            _accountsView = value
            If value IsNot Nothing AndAlso value.Audit IsNot Nothing Then
                _auditView = value.Audit
                _auditLoaded = True
            End If
        End Set
    End Property

    ''' <summary>Fixture overrides for log file existence checks.</summary>
    Friend Property ManagementLogExists As Func(Of Boolean)
    Friend Property AuditLogExists As Func(Of Boolean)

    ''' <summary>Fixture override: keeps the audit group initially open for the `expanded` capture state.</summary>
    Friend Property AuditInitiallyOpen As Boolean

    ''' <summary>Fixture override: initial draft values for `pending` / `invalid` scenes.</summary>
    Friend Property PendingLogDaysOverride As Integer?
    Friend Property InvalidRangeOverride As NumberRange?

    ''' <summary>The three things W3 asks the Share Manager's main window to do. Assigned by MainWindow.ServerWindow.vb;
    ''' Nothing in fixtures - commands check IsNot Nothing.</summary>
    Friend Property ShowDiagnosis As Func(Of IntPtr, ConnectionDiagnosisContext, Task)
    Friend Property AddResource As Func(Of Task)
    Friend Property ReplayWelcome As Func(Of Task)

    ''' <summary>The account the devices page is narrowed to; "" = every account.</summary>
    Friend Property DevicesAccountFilter As String = ""

    ''' <summary>Known external host from the Share Manager status (used for endpoint suggestion without external lookup).</summary>
    Friend Property ExternalHostHint As Func(Of String)
    Friend Property LookupOutsideHost As Func(Of CancellationToken, Task(Of String))

    ''' <summary>Test hook of ManagerFixture only; never set by product code.</summary>
    Friend Shared Property ForceRemoteAdminForFixture As Boolean

    Friend ReadOnly Property Snapshot As ExchangeSnapshot
        Get
            Return _snapshot
        End Get
    End Property

    Friend ReadOnly Property Model As ExchangeGroupModel
        Get
            Return _model
        End Get
    End Property

    Friend ReadOnly Property LocalInstalled As Boolean
        Get
            If _localInstalledOverride.HasValue Then Return _localInstalledOverride.Value
            Return ExchangeProcess.IsAvailable()
        End Get
    End Property

    Friend ReadOnly Property RemoteAdminOpen As Boolean
        Get
            Return ExchangeRemoteAdminFeatures.IsEnabled() OrElse ForceRemoteAdminForFixture
        End Get
    End Property

    Friend ReadOnly Property AccountsView As ExchangeAccountsView
        Get
            Return _accountsView
        End Get
    End Property

    Friend ReadOnly Property SharedInvitationOn As Boolean
        Get
            Return ExchangeInvitationOps.SharedIsOn(_snapshot?.Report, _accountsView)
        End Get
    End Property

    Friend ReadOnly Property SharedInvitationKind As String
        Get
            If _accountsView IsNot Nothing AndAlso _accountsView.SharedInvitation IsNot Nothing AndAlso
               Not String.IsNullOrEmpty(_accountsView.SharedInvitation.Kind) Then
                Return _accountsView.SharedInvitation.Kind
            End If
            Return "member"
        End Get
    End Property

    Friend ReadOnly Property AuditSessions As IReadOnlyList(Of ExchangeAdminSession)
        Get
            If _auditView Is Nothing OrElse _auditView.ActiveSessions Is Nothing Then Return Array.Empty(Of ExchangeAdminSession)()
            Return _auditView.ActiveSessions
        End Get
    End Property

    Friend ReadOnly Property AuditEvents As IReadOnlyList(Of ExchangeAdminAuditRecord)
        Get
            If _auditView Is Nothing OrElse _auditView.Records Is Nothing Then Return Array.Empty(Of ExchangeAdminAuditRecord)()
            Return _auditView.Records
        End Get
    End Property

    Friend ReadOnly Property AuditLoaded As Boolean
        Get
            Return _auditLoaded
        End Get
    End Property

    Friend ReadOnly Property AuditFailed As Boolean
        Get
            Return _auditFailed
        End Get
    End Property

    Friend Property VisibilityResult As ServerActionResult
        Get
            Return _visibilityResult
        End Get
        Set(value As ServerActionResult)
            _visibilityResult = value
            NotifyChanged()
        End Set
    End Property

    Friend Function IsServerRunning() As Boolean
        Dim k As ExchangeRunKind = _model.Kind
        Return k = ExchangeRunKind.RunningConsole OrElse k = ExchangeRunKind.ServiceRunning OrElse k = ExchangeRunKind.ServiceStarting
    End Function

    Friend Function CanOpenManagementLog() As Boolean
        If ManagementLogExists IsNot Nothing Then Return ManagementLogExists.Invoke()
        Try
            Dim dir As String = ExchangeProcess.DataDir()
            If String.IsNullOrEmpty(dir) Then Return False
            Return IO.File.Exists(ManagementLogAccess.ServerLogPath(dir, DateTimeOffset.UtcNow))
        Catch
            Return False
        End Try
    End Function

    Friend Function CanOpenAuditLog() As Boolean
        If AuditLogExists IsNot Nothing Then Return AuditLogExists.Invoke()
        Try
            Dim dir As String = ExchangeProcess.DataDir()
            If String.IsNullOrEmpty(dir) Then Return False
            Return IO.File.Exists(ManagementLogAccess.ServerAuditLogPath(dir, DateTimeOffset.UtcNow))
        Catch
            Return False
        End Try
    End Function

    ''' <summary>Reads ExchangeSnapshot.Read() on a pool thread, rebuilds Model, takes draft baselines and raises Changed.</summary>
    Friend Async Function RefreshAsync(ct As CancellationToken) As Task
        Dim snap As ExchangeSnapshot
        If _readSnapshot IsNot Nothing Then
            snap = Await _readSnapshot(ct)
        Else
            snap = Await Task.Run(Function() ExchangeSnapshot.Read(), ct)
        End If
        If snap Is Nothing Then Return
        Dim m As ExchangeGroupModel = ExchangeGroupModel.Build(snap)
        _snapshot = snap
        _model = m
        DropStaleFailures(m.Kind)
        SyncBaselines(snap, m)
        NotifyChanged()
    End Function

    ''' <summary>A refused action's red line (for example "not started, a service is already running") describes
    ''' the state the action was tried in, and nothing else cleared it: it sat under a green "running" line for as
    ''' long as the window stayed open. When a
    ''' refresh finds the server in another state than the one the failure was recorded in, the line is no news and
    ''' goes. A success line is kept (it confirms what the person just did), and a failure in an unchanged state is
    ''' kept too (the server is still not running).</summary>
    Private Sub DropStaleFailures(kind As ExchangeRunKind)
        SyncLock _gate
            For Each pageId As String In _results.Keys.ToList()
                Dim r As ServerActionResult = _results(pageId)
                Dim recorded As ExchangeRunKind
                If r IsNot Nothing AndAlso Not r.Ok AndAlso _resultKinds.TryGetValue(pageId, recorded) AndAlso recorded <> kind Then
                    _results.Remove(pageId)
                    _resultKinds.Remove(pageId)
                End If
            Next
        End SyncLock
    End Sub

    ''' <summary>Loads accounts off the UI thread; throws when the server is Broken / unreachable so ListPage shows its failed state.</summary>
    Friend Async Function LoadAccountsRowsAsync(ct As CancellationToken) As Task(Of IReadOnlyList(Of ExchangeAccountRow))
        If _loadAccounts IsNot Nothing Then
            Dim v As ExchangeAccountsView = Await _loadAccounts(ct)
            _accountsView = v
            If v Is Nothing OrElse Not v.Reached Then Throw New InvalidOperationException(ExchangeServerPageState.ReasonText(2))
            Return ExchangeServerRows.Accounts(v, Settings.KeepAccountPasswords, Function(login) False)
        End If
        Dim view As ExchangeAccountsView = Await ExchangeAccountsView.ReadAsync("", ct).ConfigureAwait(False)
        _accountsView = view
        If view Is Nothing OrElse Not view.Reached Then Throw New InvalidOperationException(ExchangeServerPageState.ReasonText(2))
        Return ExchangeServerRows.Accounts(view, Settings.KeepAccountPasswords)
    End Function

    ''' <summary>Loads unified devices/resources/broadcasts/clipboard rows off the UI thread.</summary>
    Friend Async Function LoadDevicesRowsAsync(ct As CancellationToken) As Task(Of IReadOnlyList(Of ExchangeDeviceListRow))
        If _loadDevices IsNot Nothing Then
            Return Await _loadDevices(DevicesAccountFilter, ct)
        End If
        If ExchangeServerPageState.Situation(_model) = ServerSituation.Broken Then
            Throw New InvalidOperationException(ExchangeServerPageState.ReasonText(2))
        End If
        Return Await ExchangeServerRows.ReadAllDevicesAsync(DevicesAccountFilter, ct).ConfigureAwait(False)
    End Function

    ''' <summary>Loads invitations and shared-invitation state off the UI thread.</summary>
    Friend Async Function LoadInvitationsRowsAsync(ct As CancellationToken) As Task(Of IReadOnlyList(Of ExchangeInvitationRow))
        If _loadInvitations IsNot Nothing Then
            Dim v As ExchangeAccountsView = Await _loadInvitations(ct)
            _accountsView = v
            If v Is Nothing OrElse Not v.Reached Then Throw New InvalidOperationException(ExchangeServerPageState.ReasonText(2))
            Return ExchangeServerRows.Invitations(v)
        End If
        Dim view As ExchangeAccountsView = Await ExchangeAccountsView.ReadAsync("", ct).ConfigureAwait(False)
        _accountsView = view
        If view Is Nothing OrElse Not view.Reached Then Throw New InvalidOperationException(ExchangeServerPageState.ReasonText(2))
        Return ExchangeServerRows.Invitations(view)
    End Function

    ''' <summary>Loads active admin sessions and the 100-event audit ring buffer on explicit request or group open.</summary>
    Friend Async Function LoadAuditAsync(ct As CancellationToken) As Task
        Try
            If _loadAudit IsNot Nothing Then
                _auditView = Await _loadAudit(ct)
                _auditLoaded = True
                _auditFailed = (_auditView Is Nothing)
                NotifyChanged()
                Return
            End If
            Dim reply As ExchangeAdminReply = Await ExchangeAdmin.ListAdminAuditAsync(ct).ConfigureAwait(False)
            If reply.Ok Then
                _auditView = ExchangeAdminParser.Audit(reply.DataJson)
                _auditLoaded = True
                _auditFailed = False
            Else
                _auditFailed = True
            End If
        Catch ex As Exception
            AppFileLogger.LogException("Exchange: loading admin audit", ex)
            _auditFailed = True
        End Try
        NotifyChanged()
    End Function

    Friend Function SuggestEndpoint(port As Integer) As String
        Dim ext As String = If(ExternalHostHint IsNot Nothing, ExternalHostHint.Invoke(), "")
        Dim lan As String = ""
        Try
            lan = NetworkInfo.LocalIPv4()
        Catch
        End Try
        Return ExchangeNetworkSettings.SuggestEndpoint(ext, lan, port)
    End Function

    Friend Function SuggestHomeEndpoint(port As Integer) As String
        Dim lan As String = ""
        Try
            lan = NetworkInfo.LocalIPv4()
        Catch
        End Try
        Return ExchangeNetworkSettings.SuggestEndpoint("", lan, port)
    End Function

    Friend Async Function SuggestOutsideEndpointAsync(port As Integer, ct As CancellationToken) As Task(Of String)
        Dim ext As String = If(ExternalHostHint IsNot Nothing, ExternalHostHint.Invoke(), "")
        Dim fromHint As String = ExchangeNetworkSettings.SuggestEndpoint(ext, "", port)
        If fromHint.Length > 0 Then Return fromHint
        Dim lookedUp As String = If(LookupOutsideHost IsNot Nothing,
                                    Await LookupOutsideHost.Invoke(ct).ConfigureAwait(False),
                                    Await ExchangeVisibilityCheck.LookupOutsideHostAsync(ct).ConfigureAwait(False))
        Return ExchangeNetworkSettings.SuggestEndpoint(lookedUp, "", port)
    End Function

    Friend Sub SaveSettingsIfLive()
        If Not PersistSettings Then Return
        Try
            Settings.Save()
        Catch ex As Exception
            AppFileLogger.LogException("Exchange: save settings", ex)
        End Try
    End Sub

    Friend Sub SetKeepPasswords(value As Boolean)
        If PersistSettings Then
            ExchangeAccountOps.SetKeepPasswords(value, Settings)
        Else
            Settings.KeepAccountPasswords = value
        End If
        NotifyChanged()
    End Sub

    ''' <summary>Raised after RefreshAsync and on ExchangeRunController.ConsoleExited. Subscribe returns the detach.</summary>
    Friend Function Subscribe(onChange As Action) As IDisposable
        If onChange Is Nothing Then Return NoOpDisposable.Instance
        SyncLock _gate
            _subscribers.Add(onChange)
        End SyncLock
        Return New UnsubscribeToken(Me, onChange)
    End Function

    ''' <summary>ExchangeServerPageState.Row mapped to the kit: Enabled -> Ready, Disabled -> Restricted(Reason),
    ''' Hidden -> Absent (the row is then also excluded by VisibleWhen = IsShown(rowId)).</summary>
    Friend Function Row(rowId As String) As Availability
        Dim r As RowAvailability = ExchangeServerPageState.Row(rowId, _snapshot, _model)
        Select Case r.Gate
            Case RowGate.Enabled : Return Availability.Ready
            Case RowGate.Disabled : Return Availability.Restricted(r.Reason)
            Case Else : Return Availability.Absent
        End Select
    End Function

    Friend Function IsShown(rowId As String) As Boolean
        Return ExchangeServerPageState.Row(rowId, _snapshot, _model).Gate <> RowGate.Hidden
    End Function

    Friend Function LastResult(pageId As String) As ServerActionResult
        SyncLock _gate
            Dim r As ServerActionResult = Nothing
            If pageId IsNot Nothing AndAlso _results.TryGetValue(pageId, r) AndAlso r IsNot Nothing Then Return r
            Return New ServerActionResult("", True)
        End SyncLock
    End Function

    Friend Sub SetResult(pageId As String, result As ServerActionResult)
        If String.IsNullOrEmpty(pageId) Then Return
        SyncLock _gate
            _results(pageId) = If(result, New ServerActionResult("", True))
            _resultKinds(pageId) = _model.Kind
        End SyncLock
        NotifyChanged()
    End Sub

    Private Sub SyncBaselines(snap As ExchangeSnapshot, m As ExchangeGroupModel)
        If snap IsNot Nothing AndAlso snap.Report IsNot Nothing AndAlso snap.Report.Answered Then
            Host.TakeBaseline(snap.Report)
            RemoteAdmin.TakeBaseline(snap.Report)
        End If
        Network.TakeBaseline(m, snap?.Report)
    End Sub

    Private Sub OnConsoleExited(sender As Object, e As EventArgs)
        NotifyChanged()
    End Sub

    Private Sub NotifyChanged()
        Dim copy As Action()
        SyncLock _gate
            copy = _subscribers.ToArray()
        End SyncLock
        For Each a As Action In copy
            Try
                a.Invoke()
            Catch
            End Try
        Next
    End Sub

    Private Sub RemoveSubscriber(onChange As Action)
        SyncLock _gate
            _subscribers.Remove(onChange)
        End SyncLock
    End Sub

    Private NotInheritable Class NoOpDisposable
        Implements IDisposable
        Friend Shared ReadOnly Instance As New NoOpDisposable()
        Public Sub Dispose() Implements IDisposable.Dispose
        End Sub
    End Class

    Private NotInheritable Class UnsubscribeToken
        Implements IDisposable
        Private _owner As ServerAdminContext
        Private _cb As Action
        Friend Sub New(owner As ServerAdminContext, cb As Action)
            _owner = owner
            _cb = cb
        End Sub
        Public Sub Dispose() Implements IDisposable.Dispose
            Dim o As ServerAdminContext = Interlocked.Exchange(_owner, Nothing)
            Dim c As Action = Interlocked.Exchange(_cb, Nothing)
            If o IsNot Nothing AndAlso c IsNot Nothing Then o.RemoveSubscriber(c)
        End Sub
    End Class
End Class
