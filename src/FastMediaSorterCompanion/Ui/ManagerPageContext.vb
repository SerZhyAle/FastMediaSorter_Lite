Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Diagnostics
Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks
Imports Sza.UiKit.Host
Imports Sza.UiKit.Model

''' <summary>What Share Manager declarations may touch.</summary>
Friend NotInheritable Class ManagerPageContext

    ''' <summary>The scheduled windows' context of the library (FMSWIN-0943, FMSWIN-0927 P3): built with this context and
    ''' filled with the Share Manager's live hooks; a fixture overrides its readers as before.</summary>
    Friend ReadOnly Property Scheduled As ScheduledUiContext

    Friend Sub New()
        Scheduled = New ScheduledUiContext With {
            .ReadIsFixture = Function() IsFixture,
            .ReadIsPackaged = Function() IsPackaged,
            .ReadTurnOnAutostart = Function() TurnOnAutostart,
            .HostWindowCommand = AddressOf OpenShareManagerCommand,
            .RunConnectionDiagnosis = AddressOf RunConnectionDiagnosisAsync,
            .ReadRemoteAccount = AddressOf ScheduledRemoteAccountNow,
            .ReadRemoteSender = AddressOf ScheduledRemoteSenderNow,
            .ReadLiveDriveDirectory = AddressOf DriveChannelHosts.ListedDirectory,
            .OpenWindow = Function(owner, spec, pageId) KitWindows.Open(owner, spec, pageId),
            .HostSettingName = Function(name) "Share_" & name,
            .ServiceProgramFolder = ShareManagerScheduledHost.ServiceProgramFolder}
    End Sub

    Friend Property Engine As ScheduledEngine
        Get
            Return Scheduled.Engine
        End Get
        Set(value As ScheduledEngine)
            Scheduled.Engine = value
        End Set
    End Property

    Friend Property AutostartEnabled As Func(Of Boolean)
        Get
            Return Scheduled.AutostartEnabled
        End Get
        Set(value As Func(Of Boolean))
            Scheduled.AutostartEnabled = value
        End Set
    End Property

    Friend Property FeatureEnabled As Func(Of Boolean)
        Get
            Return Scheduled.FeatureEnabled
        End Get
        Set(value As Func(Of Boolean))
            Scheduled.FeatureEnabled = value
        End Set
    End Property

    Friend Property SetFeatureEnabled As Action(Of Boolean)
        Get
            Return Scheduled.SetFeatureEnabled
        End Get
        Set(value As Action(Of Boolean))
            Scheduled.SetFeatureEnabled = value
        End Set
    End Property

    ''' <summary>The tray's own way to the Share Manager's main window, which honours the switch of that window
    ''' (ticket FMSWIN-0466); Nothing without a tray. Was <c>ScheduledPage.OpenShareManager</c> before FMSWIN-0943.</summary>
    Friend Shared Property OpenShareManager As Action

    ''' <summary>The Share Manager's button in the header of the scheduled page: its main window.</summary>
    Private Shared Function OpenShareManagerCommand() As KitCommand
        Return New KitCommand("managerSchedOpenShare", Localization.T("Открыть менеджер общего доступа"),
            Function(c)
                If OpenShareManager IsNot Nothing Then
                    OpenShareManager.Invoke()
                Else
                    c.Session?.OpenWindow("share-main", "overview")
                End If
                Return Task.CompletedTask
            End Function) With {.Glyph = "nav.open-external"}
    End Function

    ''' <summary>The exchange account as the remote-schedule requester of the library needs it (FMSWIN-0887 rules).</summary>
    Private Function ScheduledRemoteAccountNow() As ScheduledRemoteAccount
        ' The reads happen in the old order and stop where the old checks stopped: no account read behind a shut gate,
        ' no directory read without an online control stream.
        If Not ExchangeGateOpen Then Return New ScheduledRemoteAccount()
        Dim status As ExchangeDeviceStatus = AccountStatus()
        Dim account As New ScheduledRemoteAccount With {
            .GateOpen = True,
            .Configured = status IsNot Nothing AndAlso status.Configured,
            .Online = status IsNot Nothing AndAlso status.State = ExchangeAgentState.Online,
            .OwnDeviceId = If(status Is Nothing, String.Empty, If(status.DeviceId, String.Empty))}
        If account.Configured AndAlso account.Online Then account.Devices = AccountDevices()
        Return account
    End Function

    Private Function ScheduledRemoteSenderNow() As IScheduledRemoteSender
        Dim current As ExchangeDeviceAgent = Agent()
        Return If(current Is Nothing, Nothing, New AgentScheduleSender(current))
    End Function

    ''' <summary>The exchange device agent as the library's remote-schedule sender.</summary>
    Private NotInheritable Class AgentScheduleSender
        Implements IScheduledRemoteSender

        Private ReadOnly _agent As ExchangeDeviceAgent

        Friend Sub New(agent As ExchangeDeviceAgent)
            _agent = agent
        End Sub

        Public Function SendSchedulePlacesAsync(targetDeviceId As String, ct As CancellationToken) As Task(Of RemoteScheduleReply) Implements IScheduledRemoteSender.SendSchedulePlacesAsync
            Return _agent.SendSchedulePlacesAsync(targetDeviceId, ct)
        End Function

        Public Function SendScheduleListAsync(targetDeviceId As String, ct As CancellationToken) As Task(Of RemoteScheduleReply) Implements IScheduledRemoteSender.SendScheduleListAsync
            Return _agent.SendScheduleListAsync(targetDeviceId, ct)
        End Function

        Public Function SendScheduleSaveAsync(targetDeviceId As String, operationId As String, definition As RemoteScheduleDefinition, ct As CancellationToken) As Task(Of RemoteScheduleReply) Implements IScheduledRemoteSender.SendScheduleSaveAsync
            Return _agent.SendScheduleSaveAsync(targetDeviceId, operationId, definition, ct)
        End Function

        Public Function SendScheduleDeleteAsync(targetDeviceId As String, operationId As String, ct As CancellationToken) As Task(Of RemoteScheduleReply) Implements IScheduledRemoteSender.SendScheduleDeleteAsync
            Return _agent.SendScheduleDeleteAsync(targetDeviceId, operationId, ct)
        End Function

        Public Function SendScheduleRunAsync(targetDeviceId As String, operationId As String, ct As CancellationToken) As Task(Of RemoteScheduleReply) Implements IScheduledRemoteSender.SendScheduleRunAsync
            Return _agent.SendScheduleRunAsync(targetDeviceId, operationId, ct)
        End Function

        Public Function SendScheduleHistoryAsync(targetDeviceId As String, operationId As String, limit As Integer?, ct As CancellationToken) As Task(Of RemoteScheduleReply) Implements IScheduledRemoteSender.SendScheduleHistoryAsync
            Return _agent.SendScheduleHistoryAsync(targetDeviceId, operationId, limit, ct)
        End Function
    End Class

    Friend Property Session As IPageSession
    Friend Property Snapshot As ManagerSnapshotService
    Friend Property Parts As IInstalledParts
    Friend Property LastPageId As String
    Friend Property WriteFirstStepsDismissed As Action(Of Boolean)
    Friend Property ExchangeServerGateOpen As Func(Of Boolean)
    ''' <summary>Cached server state for W3 «Сервер обмена» (FMSWIN-0393 stage 15-B).</summary>
    Friend Property Server As ServerAdminContext
    ''' <summary>Personal-mode offered drives and folders manager (FMSWIN-1317, P10a).</summary>
    Friend Property OfferedFolders As PersonalOfferedManager
    ''' <summary>Fixture/live remote-admin context for `remote-exchange`; Nothing in live mode until the page opens (dormant while gate is shut).</summary>
    Friend Property RemoteExchange As RemoteExchangeContext

    ''' <summary>The readers behind <see cref="ServerFeaturesOn"/> and <see cref="WorkerAvailable"/>. A context
    ''' without them (a fixture) reads both as false and never looks at the machine.</summary>
    Friend Property ReadServerFeatures As Func(Of Boolean)
    Friend Property ReadWorkerAvailable As Func(Of Boolean)

    ''' <summary>Tells the open windows that the parts changed. A context without it (a fixture) tells nobody.</summary>
    Friend Property RaisePartsChanged As Action

    Private Shared s_partsRevision As Integer
    Private _partsRevision As Integer = Volatile.Read(s_partsRevision)
    Private _serverFeaturesOn As Boolean?
    Private _workerAvailable As Boolean?
    Private _readFor As ManagerSnapshot

    ''' <summary>The opt-in gate of the server features, read once per refresh.</summary>
    Friend ReadOnly Property ServerFeaturesOn As Boolean
        Get
            DropReadsAfterRefresh()
            If Not _serverFeaturesOn.HasValue Then _serverFeaturesOn = ReadNow(ReadServerFeatures)
            Return _serverFeaturesOn.Value
        End Get
    End Property

    ''' <summary>Whether the share worker payload is present, read once per refresh.</summary>
    Friend ReadOnly Property WorkerAvailable As Boolean
        Get
            DropReadsAfterRefresh()
            If Not _workerAvailable.HasValue Then _workerAvailable = ReadNow(ReadWorkerAvailable)
            Return _workerAvailable.Value
        End Get
    End Property

    ''' <summary>Signals every open <see cref="ManagerPageContext"/> to drop cached gate reads and reload live switch
    ''' snapshots on the next tree rebuild (ticket FMSWIN-1175).</summary>
    Friend Shared Sub NotifyLivePartsChanged()
        Interlocked.Increment(s_partsRevision)
    End Sub

    ''' <summary>Called after the server features were switched: the gates and the installed parts are read again,
    ''' then the open windows rebuild (KIT_API 3.2).</summary>
    Friend Sub ReportPartsChanged()
        NotifyLivePartsChanged()
        SyncLiveRevision()
        _serverFeaturesOn = ReadNow(ReadServerFeatures)
        _workerAvailable = ReadNow(ReadWorkerAvailable)
        Dim installed As ManagerInstalledParts = TryCast(Parts, ManagerInstalledParts)
        If installed IsNot Nothing Then installed.Reload()
        RaisePartsChanged?.Invoke()
    End Sub

    ''' <summary>Applies any process-wide parts or setup-switch revision bump once per context (zero I/O when unchanged).</summary>
    Friend Sub SyncLiveRevision()
        Dim rev As Integer = Volatile.Read(s_partsRevision)
        If _partsRevision = rev Then Return
        _partsRevision = rev
        _serverFeaturesOn = Nothing
        _workerAvailable = Nothing
        If IsFixture Then Return
        Dim installed As ManagerInstalledParts = TryCast(Parts, ManagerInstalledParts)
        If installed IsNot Nothing Then installed.Reload()
        If ReadServerFeatures Is Nothing AndAlso ReadWorkerAvailable Is Nothing Then Return
        Startup.Reload()
        NetworkBaseline = NetworkPolicyBaseline.Read(LastStatus)
        NetworkServiceHost = ServerFeatures.IsSystemServiceHost()
        CanWithdrawServer = ServerFeatures.CanWithdraw()
    End Sub

    ''' <summary>A new snapshot object or parts revision marks a refresh.</summary>
    Private Sub DropReadsAfterRefresh()
        SyncLiveRevision()
        Dim current As ManagerSnapshot = Snapshot?.Current
        If current Is _readFor Then Return
        _readFor = current
        _serverFeaturesOn = Nothing
        _workerAvailable = Nothing
    End Sub

    Private Shared Function ReadNow(reader As Func(Of Boolean)) As Boolean
        Return reader IsNot Nothing AndAlso reader.Invoke()
    End Function

    Private Shared s_parts As IInstalledParts
    Private Shared s_session As IPageSession
    ' PublicationOnly: a detection that threw is tried again on the next read, not remembered.
    Private Shared ReadOnly s_ownParts As New Lazy(Of ManagerInstalledParts)(
        Function() New ManagerInstalledParts(Function() "", AddressOf ManagerInstalledParts.FileDoInstalled),
        LazyThreadSafetyMode.PublicationOnly)

    ''' <summary>The opener of share-main records what Current hands out (Current itself holds no state).</summary>
    Friend Shared Sub UseShell(parts As IInstalledParts, session As IPageSession)
        s_parts = parts
        s_session = session
    End Sub

    ''' <summary>The installed set without a context: the one the shell recorded, else the set the process keeps.
    ''' The kit asks often, so a read of this builds no context; the kept set is detected when first needed, again
    ''' when a context is built and on <see cref="ReportPartsChanged"/>.</summary>
    Friend Shared ReadOnly Property LiveParts As IInstalledParts
        Get
            If s_parts IsNot Nothing Then Return s_parts
            Return s_ownParts.Value
        End Get
    End Property

    ''' <summary>The session the shell recorded, without a context: Nothing before share-main opens.</summary>
    Friend Shared ReadOnly Property LiveSession As IPageSession
        Get
            Return s_session
        End Get
    End Property

    ''' <summary>The live context, built on each read (it holds no state of its own).</summary>
    Friend Shared ReadOnly Property Current As ManagerPageContext
        Get
            Dim ctx As ManagerPageContext = CreateLive()
            ctx.Startup.Reload()
            ctx.NetworkBaseline = NetworkPolicyBaseline.Read(ctx.LastStatus)
            ctx.OpenedWithPort = NetworkStateText.LivePort(ctx.LastStatus)
            ctx.NetworkServiceHost = ServerFeatures.IsSystemServiceHost()
            ctx.CanWithdrawServer = ServerFeatures.CanWithdraw()
            ctx.HostingProbe = HostingProbe.TakeLocal(ctx.LastStatus)
            Return ctx
        End Get
    End Property

    ''' <summary>A live context without the page snapshots (startup, network baseline, service host, hosting probe):
    ''' enough to ask which pages share-main declares, which reads node ids only (FMSWIN-0493).</summary>
    Friend Shared ReadOnly Property ForPageLookup As ManagerPageContext
        Get
            Return CreateLive()
        End Get
    End Property

    Private Shared Function CreateLive() As ManagerPageContext
            Dim engine As ScheduledEngine = ScheduledHost.Engine
            ' Before the shell records its set, a new context sees the parts as they are now.
            If s_parts Is Nothing AndAlso s_ownParts.IsValueCreated Then s_ownParts.Value.Reload()
            Dim parts As IInstalledParts = LiveParts
            Dim ctx As New ManagerPageContext With {
                .Engine = engine,
                .FeatureEnabled = Function() engine.FeatureEnabled,
                .SetFeatureEnabled = Sub(value) engine.FeatureEnabled = value,
                .Session = s_session,
                .Snapshot = ManagerSnapshotService.Instance,
                .Parts = parts,
                .LastPageId = ReadLastPageId(),
                .WriteFirstStepsDismissed = AddressOf ShareSettings.WriteFirstStepsDismissed,
                .ExchangeServerGateOpen = AddressOf ExchangeFirstRunModel.GateOpen,
                .Server = ServerAdminContext.Shared,
                .OfferedFolders = PersonalOfferedManager.Current,
                .ReadServerFeatures = AddressOf ServerFeatures.IsEnabled,
                .ReadWorkerAvailable = AddressOf WorkerProcess.IsAvailable,
                .ReadWorkerStatus = Function(ct) ManagerSnapshotService.Instance.EnsureWorkerStatusAsync(ct),
                .RefreshWorkerStatus = Function(ct) ManagerSnapshotService.Instance.RefreshWorkerStatusAsync(ct),
                .ReadCanManageService = AddressOf ServiceControl.CanManage,
                .ReadBlockedDiskState = Function() Not ServiceControl.IsServiceInstalled() AndAlso DiskSharing.HasBlockedDiskState(ServiceControl.ActiveDataDir()),
                .RaisePartsChanged = Sub() KitHost.Current.ReportPartsChanged(),
                .Folders = s_liveFolders.Value,
                .PhoneCode = s_livePhoneCode.Value,
                .PhoneCheck = s_livePhoneCheck.Value,
                .Intake = s_liveIntake.Value,
                .Internet = s_liveInternet.Value,
                .Probe = s_liveProbe.Value,
                .Firewall = s_liveFirewall.Value,
                .Disks = s_liveDisks.Value,
                .DiskCommands = s_liveDiskCommands.Value,
                .RefreshPhone = AddressOf RefreshPhoneLiveAsync,
                .RefreshInternet = AddressOf RefreshInternetLiveAsync,
                .MountedDrivesLoader = AddressOf MountedDrives.List,
                .FreeDriveLetters = AddressOf DiskDriveLetters.FreeLetters,
                .OpenRouterGuideAction = AddressOf OpenRouterGuideLive,
                .OpenAccessPortalAction = AddressOf OpenAccessPortalLive
            }
            Return ctx
    End Function

    ' ---- settings pages: startup, network, hosting, help (ticket FMSWIN-0401, slices 12-B..12-E) ----------------

    Private _turnOnAutostart As KitCommand

    Friend ReadOnly Property Startup As New StartupSnapshot()
    Friend Property IsFixture As Boolean
    Friend Property IsPackagedOverride As Boolean?
    Friend Property NetworkBaseline As New NetworkPolicyBaseline(0, ShareSettings.SuggestedFixedPort, ShareSettings.DefaultMaxConnections, False)
    Friend Property OpenedWithPort As Integer
    Friend Property NetworkServiceHost As Boolean
    Friend Property NetworkDraftValues As DraftValues
    Friend Property NetworkPortBroken As Boolean
    Friend Property CanWithdrawServer As Boolean = True
    Friend Property HostingProbe As HostingProbe
    Friend Property HostingProbeBusy As Boolean

    Friend ReadOnly Property TurnOnAutostart As KitCommand
        Get
            If _turnOnAutostart Is Nothing Then _turnOnAutostart = StartupPage.TurnOnAutostartCommand(Me)
            Return _turnOnAutostart
        End Get
    End Property

    Friend ReadOnly Property IsPackaged As Boolean
        Get
            If IsPackagedOverride.HasValue Then Return IsPackagedOverride.Value
            If IsFixture Then
                Return Parts IsNot Nothing AndAlso String.Equals(Parts.SetId, "store", StringComparison.Ordinal)
            End If
            Return AutostartManager.IsPackaged()
        End Get
    End Property

    Friend Function HasPart(partId As String) As Boolean
        Return Parts IsNot Nothing AndAlso Parts.Has(partId)
    End Function

    Friend Function NetworkPortLine() As String
        If NetworkPortBroken Then
            Dim port As Integer = If(NetworkBaseline IsNot Nothing AndAlso NetworkBaseline.ShownPort > 0,
                                     NetworkBaseline.ShownPort,
                                     ShareSettings.SuggestedFixedPort)
            Return ShareText.PortBusyText(port)
        End If
        Return NetworkStateText.PortLine(LastStatus, NetworkBaseline, OpenedWithPort)
    End Function

    Friend Async Function RefreshNetworkAsync(ct As CancellationToken) As Task
        If IsFixture AndAlso ReadWorkerStatus Is Nothing Then Return
        Await EnsureWorkerStatusAsync(ct)
        If IsFixture Then Return
        Await Task.Run(
            Sub()
                NetworkBaseline = NetworkPolicyBaseline.Read(LastStatus)
                NetworkServiceHost = ServerFeatures.IsSystemServiceHost()
                If OpenedWithPort = 0 Then OpenedWithPort = NetworkStateText.LivePort(LastStatus)
            End Sub, ct)
    End Function

    ' ---- the folders, phone, internet and disks pages (structure sm-folders sections 1-5) -----------------------

    Private Shared ReadOnly s_liveFolders As New Lazy(Of FolderPageSource)(AddressOf FolderPageSource.Live)
    Private Shared ReadOnly s_livePhoneCode As New Lazy(Of PhoneCodeBuilder)(Function() New PhoneCodeBuilder())
    Private Shared ReadOnly s_livePhoneCheck As New Lazy(Of PhoneCodeAccessCheck)(Function() New PhoneCodeAccessCheck(Function() True, Nothing))
    Private Shared ReadOnly s_liveIntake As New Lazy(Of PhoneIntakeFlow)(Function() New PhoneIntakeFlow(AddressOf ViewerLauncher.ExePath))
    Private Shared ReadOnly s_liveInternet As New Lazy(Of InternetAccessModel)(Function() New InternetAccessModel())
    Private Shared ReadOnly s_liveProbe As New Lazy(Of InternetProbe)(Function() New InternetProbe())
    Private Shared ReadOnly s_liveFirewall As New Lazy(Of FirewallRepair)(Function() New FirewallRepair())
    Private Shared ReadOnly s_liveDisks As New Lazy(Of DiskListSource)(Function() New DiskListSource())
    Private Shared ReadOnly s_liveDiskCommands As New Lazy(Of DiskCommands)(Function() New DiskCommands(s_liveDisks.Value))

    Private _folders As FolderPageSource
    Private _phoneCode As PhoneCodeBuilder
    Private _phoneCheck As PhoneCodeAccessCheck
    Private _intake As PhoneIntakeFlow
    Private _internet As InternetAccessModel
    Private _probe As InternetProbe
    Private _firewall As FirewallRepair
    Private _disks As DiskListSource
    Private _diskCommands As DiskCommands
    Private _publishingPage As Boolean?
    Private _broadcasts As BroadcastsPageModel
    Private _liveSources As LiveSourceCatalog
    Private _live As LiveBroadcastPageModel

    ''' <summary>The shared folders as the page knows them. A context without a source (a fixture that does not set
    ''' one) gets an empty one that never looks at the machine.</summary>
    Friend Property Folders As FolderPageSource
        Get
            If _folders Is Nothing Then _folders = New FolderPageSource()
            Return _folders
        End Get
        Set(value As FolderPageSource)
            _folders = value
        End Set
    End Property

    Private _loadedWorkerStatus As WorkerStatus

    ''' <summary>Reads the worker status on demand when <see cref="LastStatus"/> is Nothing (fixture seam).</summary>
    Friend Property ReadWorkerStatus As Func(Of CancellationToken, Task(Of WorkerStatus))
    ''' <summary>Refreshes the worker status directly when retrying disk sharing (fixture seam).</summary>
    Friend Property RefreshWorkerStatus As Func(Of CancellationToken, Task(Of WorkerStatus))
    ''' <summary>True when the elevated service helper can repair disk state (fixture seam).</summary>
    Friend Property ReadCanManageService As Func(Of Boolean)
    ''' <summary>True when disk state folders on disk are blocked by another mode's ACL (fixture seam).</summary>
    Friend Property ReadBlockedDiskState As Func(Of Boolean)

    Friend ReadOnly Property LastStatus As WorkerStatus
        Get
            If Folders.Status IsNot Nothing Then Return Folders.Status
            If _loadedWorkerStatus IsNot Nothing Then Return _loadedWorkerStatus
            If Snapshot IsNot Nothing AndAlso Snapshot.LastWorkerStatus IsNot Nothing Then Return Snapshot.LastWorkerStatus
            Return If(IsFixture, Nothing, ManagerSnapshotService.Instance.LastWorkerStatus)
        End Get
    End Property

    ''' <summary>Stores a freshly read worker status across all cached slots read by <see cref="LastStatus"/>.</summary>
    Friend Sub ApplyWorkerStatus(loaded As WorkerStatus)
        If loaded Is Nothing Then Return
        _loadedWorkerStatus = loaded
        If Folders IsNot Nothing AndAlso Folders.Status IsNot Nothing Then
            Folders.Status = loaded
        End If
        If Not IsFixture Then
            ManagerSnapshotService.Instance.NoteWorkerStatus(loaded)
        End If
    End Sub

    ''' <summary>Forces a fresh worker status read for disk sharing retries and repair.</summary>
    Friend Async Function RefreshDiskStatusAsync(ct As CancellationToken) As Task(Of WorkerStatus)
        If Not ServerFeaturesOn OrElse Not WorkerAvailable Then Return LastStatus
        Dim reader As Func(Of CancellationToken, Task(Of WorkerStatus)) = If(RefreshWorkerStatus, ReadWorkerStatus)
        If reader Is Nothing Then Return LastStatus
        Dim loaded As WorkerStatus = Await reader.Invoke(ct)
        ApplyWorkerStatus(loaded)
        Return LastStatus
    End Function

    ''' <summary>True when disk sharing is down due to inaccessible state folders and the one-button
    ''' repair helper is available.</summary>
    Friend Function CanRepairDiskState() As Boolean
        If Not ServerFeaturesOn OrElse Not WorkerAvailable OrElse DiskSharingSupported() Then Return False
        Dim blocked As Boolean = DiskSharing.IsStateAccessFailure(LastStatus) OrElse
                                 (ReadBlockedDiskState IsNot Nothing AndAlso ReadBlockedDiskState.Invoke())
        Return blocked AndAlso ReadCanManageService IsNot Nothing AndAlso ReadCanManageService.Invoke()
    End Function

    ''' <summary>Ensures <see cref="LastStatus"/> is populated when sharing is enabled and the worker payload is present,
    ''' so a page opened directly without visiting «folders» sees live worker capabilities and state.</summary>
    Friend Async Function EnsureWorkerStatusAsync(ct As CancellationToken) As Task(Of WorkerStatus)
        Dim existing As WorkerStatus = LastStatus
        If existing IsNot Nothing Then Return existing
        If Not ServerFeaturesOn OrElse Not WorkerAvailable Then Return Nothing
        If ReadWorkerStatus Is Nothing Then Return Nothing
        Dim loaded As WorkerStatus = Await ReadWorkerStatus.Invoke(ct)
        If loaded IsNot Nothing Then _loadedWorkerStatus = loaded
        Return LastStatus
    End Function

    ''' <summary>Fixture seam overriding <see cref="BroadcastsOffered"/>.</summary>
    Friend Property ReadBroadcastsOffered As Func(Of Boolean)
    ''' <summary>Fixture seam overriding <see cref="LiveOffered"/>.</summary>
    Friend Property ReadLiveOffered As Func(Of Boolean)
    ''' <summary>Fixture seam overriding <see cref="BroadcastCreateRequest.LanOnlyDefault"/>.</summary>
    Friend Property BroadcastLanOnlyDefault As Func(Of Boolean)
    ''' <summary>Fixture seam overriding <see cref="BroadcastCreateFlow.RunAsync"/>.</summary>
    Friend Property BroadcastCreateRunAsync As Func(Of BroadcastCreateRequest, WorkerStatus, CancellationToken, Task(Of BroadcastCreateOutcome))
    ''' <summary>Fixture seam for pending/invalid draft state on the live page.</summary>
    Friend Property LiveDraftValues As DraftValues
    ''' <summary>The single air_toggle KitCommand shared by the live page, the chip and the overview row (16-D1).</summary>
    Friend Property LiveAirToggle As KitCommand

    ''' <summary>One broadcasts list model per context, seeded from the cached status without touching the worker.</summary>
    Friend Property Broadcasts As BroadcastsPageModel
        Get
            If _broadcasts Is Nothing Then _broadcasts = New BroadcastsPageModel(LastStatus)
            Return _broadcasts
        End Get
        Set(value As BroadcastsPageModel)
            _broadcasts = value
        End Set
    End Property

    ''' <summary>Whether the StreamsPlayer broadcasts page is offered (spec 16-B).</summary>
    Friend Function BroadcastsOffered() As Boolean
        If ReadBroadcastsOffered IsNot Nothing Then Return ReadBroadcastsOffered.Invoke()
        Dim st As WorkerStatus = If(_broadcasts IsNot Nothing AndAlso _broadcasts.Status IsNot Nothing, _broadcasts.Status, LastStatus)
        Return BroadcastPage.ShouldOffer(st)
    End Function

    ''' <summary>Whether the live broadcast page is offered (spec 16-D1).</summary>
    Friend Function LiveOffered() As Boolean
        If ReadLiveOffered IsNot Nothing Then Return ReadLiveOffered.Invoke()
        Return LiveBroadcastHost.Offered()
    End Function

    ''' <summary>One live device catalog per context; reads nothing at construction (spec 16-D1).</summary>
    Friend Property LiveSources As LiveSourceCatalog
        Get
            If _liveSources Is Nothing Then _liveSources = New LiveSourceCatalog()
            Return _liveSources
        End Get
        Set(value As LiveSourceCatalog)
            _liveSources = value
        End Set
    End Property

    ''' <summary>One live broadcast page model per context (spec 16-D1).</summary>
    Friend Property Live As LiveBroadcastPageModel
        Get
            If _live Is Nothing Then
                _live = New LiveBroadcastPageModel(LiveSessionState.Current, LiveOnAirState.Current, LiveSources)
            End If
            Return _live
        End Get
        Set(value As LiveBroadcastPageModel)
            _live = value
        End Set
    End Property

    ''' <summary>Subscribes the live page on the WPF dispatcher so background controller/tick notifications arrive safely.</summary>
    Friend Function SubscribeLive(changed As Action) As IDisposable
        If changed Is Nothing Then Return Nothing
        Dim dispatcher As System.Windows.Threading.Dispatcher = System.Windows.Threading.Dispatcher.CurrentDispatcher
        Dim post As Action = Sub() dispatcher.BeginInvoke(changed)
        Dim liveSub As IDisposable = Live.Subscribe(post)
        If IsFixture Then Return liveSub
        Dim accSub As IDisposable = SubscribeAccount(Sub()
                                                         ReconcileLiveCast()
                                                         changed()
                                                     End Sub)
        Return New CombinedSubscription(liveSub, accSub)
    End Function

    Private Sub ReconcileLiveCast()
        Try
            LiveCastFlow.ReconcileWithDirectory(AccountDirectory(), LiveSessionState.Current.OnAirBroadcastId)
        Catch ex As Exception When Not TypeOf ex Is OutOfMemoryException
            AppFileLogger.LogException("Live cast directory reconcile", ex)
        End Try
    End Sub

    Friend Property PhoneCode As PhoneCodeBuilder
        Get
            If _phoneCode Is Nothing Then _phoneCode = New PhoneCodeBuilder()
            Return _phoneCode
        End Get
        Set(value As PhoneCodeBuilder)
            _phoneCode = value
        End Set
    End Property

    Friend Property PhoneCheck As PhoneCodeAccessCheck
        Get
            If _phoneCheck Is Nothing Then _phoneCheck = New PhoneCodeAccessCheck(Function() True, Nothing) With {.FinishedOverride = True}
            Return _phoneCheck
        End Get
        Set(value As PhoneCodeAccessCheck)
            _phoneCheck = value
        End Set
    End Property

    Friend Property Intake As PhoneIntakeFlow
        Get
            If _intake Is Nothing Then _intake = New PhoneIntakeFlow(Function() "")
            Return _intake
        End Get
        Set(value As PhoneIntakeFlow)
            _intake = value
        End Set
    End Property

    Friend Property PhoneIntakeInitiallyOpen As Boolean

    Friend Property RefreshPhone As Func(Of ManagerPageContext, CancellationToken, Task)

    Friend Function RefreshPhoneAsync(ct As CancellationToken) As Task
        If RefreshPhone IsNot Nothing Then Return RefreshPhone(Me, ct)
        Return Task.CompletedTask
    End Function

    Friend Property Internet As InternetAccessModel
        Get
            If _internet Is Nothing Then
                _internet = New InternetAccessModel(
                    Function() Task.FromResult(Of WorkerStatus)(Nothing),
                    Function(port) PortVerdict.NotChecked,
                    Function() "",
                    Function() "",
                    Function() New RouterIdentity(),
                    Function(ms, ct) Task.CompletedTask)
            End If
            Return _internet
        End Get
        Set(value As InternetAccessModel)
            _internet = value
        End Set
    End Property

    Friend Property Probe As InternetProbe
        Get
            If _probe Is Nothing Then _probe = New InternetProbe(Function(h, p) Task.FromResult(SftpProbe.ProbeResult.BadInput), Function() DateTime.Now)
            Return _probe
        End Get
        Set(value As InternetProbe)
            _probe = value
        End Set
    End Property

    Friend Property Firewall As FirewallRepair
        Get
            If _firewall Is Nothing Then _firewall = New FirewallRepair(Function() False, Nothing, Nothing, Nothing)
            Return _firewall
        End Get
        Set(value As FirewallRepair)
            _firewall = value
        End Set
    End Property

    Friend Property RefreshInternet As Func(Of ManagerPageContext, CancellationToken, Task)

    Friend Function RefreshInternetAsync(ct As CancellationToken) As Task
        If RefreshInternet IsNot Nothing Then Return RefreshInternet(Me, ct)
        Return Task.CompletedTask
    End Function

    Friend Property Disks As DiskListSource
        Get
            If _disks Is Nothing Then
                _disks = New DiskListSource(Function() Task.FromResult(New WorkerResponse With {.Ok = True, .SchemaVersion = 2, .Disks = New List(Of SharedDisk)()}), Sub(d)
                                                                                                                                                                   End Sub)
            End If
            Return _disks
        End Get
        Set(value As DiskListSource)
            _disks = value
        End Set
    End Property

    Friend Property DiskCommands As DiskCommands
        Get
            If _diskCommands Is Nothing Then _diskCommands = New DiskCommands(Disks, Function() Task.CompletedTask)
            Return _diskCommands
        End Get
        Set(value As DiskCommands)
            _diskCommands = value
        End Set
    End Property

    Friend Property MountedDrivesLoader As Func(Of IReadOnlyList(Of MountedDrive)) = Function() Array.Empty(Of MountedDrive)()
    Friend Property FreeDriveLetters As Func(Of IEnumerable(Of String)) = Function() Array.Empty(Of String)()
    Friend Property OpenRouterGuideAction As Func(Of ManagerPageContext, Boolean)
    Friend Property OpenAccessPortalAction As Func(Of Boolean)

    Friend Function DiskSharingSupported(Optional capability As String = "disk-sharing") As Boolean
        Return DiskSharing.Supported(LastStatus, capability)
    End Function

    Friend Function CopyPlain(text As String) As Boolean
        Return CameraScan.CopyPlainText(text)
    End Function

    Friend Function CopySecret(text As String) As Boolean
        If String.IsNullOrEmpty(text) Then Return False
        Return SecureClipboard.SetSecret(text)
    End Function

    Friend Sub ShowQrZoom(owner As IntPtr, image As QrCodeImage, baseName As String)
        CameraScan.ShowQrZoom(owner, image, baseName)
    End Sub

    Friend Function SaveCodeFileAsync(session As IPageSession, code As PhoneCode) As Task
        If session Is Nothing OrElse code Is Nothing Then Return Task.CompletedTask
        Dim dlg As New Microsoft.Win32.SaveFileDialog With {
            .Filter = "FMS config (*.fmscfg)|*.fmscfg",
            .FileName = "FastMediaSorter.fmscfg"}
        Dim picked As Boolean? = dlg.ShowDialog()
        If Not picked.GetValueOrDefault() OrElse String.IsNullOrEmpty(dlg.FileName) Then Return Task.CompletedTask
        Dim text As String = PhoneCodeFiles.Save(code, dlg.FileName)
        Dim ok As Boolean = String.Equals(text, Localization.T("Файл сохранён."), StringComparison.Ordinal)
        session.Notify(text, If(ok, Tone.Ok, Tone.Danger))
        Return Task.CompletedTask
    End Function

    Friend Async Function PickIntakeFileAsync(session As IPageSession) As Task
        If session Is Nothing Then Return
        Dim dlg As New Microsoft.Win32.OpenFileDialog With {
            .Title = Localization.T("Код телефона"),
            .Filter = Localization.T("Файлы настроек и изображений QR (*.fmscfg;*.json;*.txt;*.png;*.jpg;*.jpeg;*.bmp;*.webp)|*.fmscfg;*.json;*.txt;*.png;*.jpg;*.jpeg;*.bmp;*.webp|Файлы настроек (*.fmscfg;*.json;*.txt)|*.fmscfg;*.json;*.txt|Изображения с QR-кодом (*.png;*.jpg;*.jpeg;*.bmp;*.webp)|*.png;*.jpg;*.jpeg;*.bmp;*.webp|Все файлы (*.*)|*.*"),
            .CheckFileExists = True}
        Dim picked As Boolean? = dlg.ShowDialog()
        If Not picked.GetValueOrDefault() OrElse String.IsNullOrEmpty(dlg.FileName) Then Return
        Intake.SetPending(Intake.FromFile(dlg.FileName))
        Await session.RefreshAsync()
    End Function

    ''' <summary>The add-resource landing of the new window: the add dialog over «folders», under the rule of the
    ''' page's own «Добавить..». With the gate shut or no worker the page says why, and nothing is asked.</summary>
    Friend Async Function OpenAddResourceAsync(session As IPageSession) As Task
        If session Is Nothing OrElse Not ServerFeaturesOn OrElse Not WorkerAvailable Then Return
        ' A landing can arrive before the page's first load has read the status.
        If Folders.Status Is Nothing Then Await Folders.Load(session.Cancel)
        If Not CanChangeFolders Then
            Dim line As FolderLine = FolderStateLine()
            session.Notify(line.Text, line.Tone)
            Return
        End If
        Await ResourceParamsDialog.OpenAsync(session, Me, Nothing, ResourceParamsMode.Add)
    End Function

    ''' <summary>The camera landing of the new window: scan, then hand the code to the viewer at once, as the old
    ''' window's wake did. No server gate - reading a phone code needs no server feature.</summary>
    ''' <param name="scan">The camera window (<c>CameraScan.Show</c>); Nothing back = closed without a code.</param>
    Friend Async Function ScanPhoneCodeAsync(session As IPageSession, scan As Func(Of IntPtr, String)) As Task
        If session Is Nothing OrElse scan Is Nothing Then Return
        Dim text As String = scan(session.OwnerHandle)
        If text Is Nothing Then Return
        Intake.SetPending(Intake.FromText(text))
        If Intake.HasPending Then
            Dim outcome As IntakeOutcome = Await Intake.SendPendingAsync()
            session.Notify(outcome.Text, PhonePage.ToneOf(outcome.Tone))
        Else
            session.Notify(Intake.StateText, PhonePage.ToneOf(Intake.StateTone))
        End If
        Await session.RefreshAsync()
    End Function

    Friend Function OpenRouterGuide() As Boolean
        If OpenRouterGuideAction IsNot Nothing Then Return OpenRouterGuideAction.Invoke(Me)
        Return False
    End Function

    Friend Function OpenAccessPortal() As Boolean
        If OpenAccessPortalAction IsNot Nothing Then Return OpenAccessPortalAction.Invoke()
        Return False
    End Function

    Private Shared Function RefreshPhoneLiveAsync(ctx As ManagerPageContext, ct As CancellationToken) As Task
        Return RefreshPhoneCoreAsync(ctx, Function() CameraCaptureSource.EnumerateCameras().Count > 0, ct)
    End Function

    ''' <summary>Refreshes camera availability, loads folder status if not yet loaded, and runs the phone access check.</summary>
    Friend Shared Async Function RefreshPhoneCoreAsync(ctx As ManagerPageContext,
                                                       hasCamera As Func(Of Boolean),
                                                       ct As CancellationToken) As Task
        If ctx Is Nothing Then Return
        If hasCamera IsNot Nothing Then
            ctx.Intake.CameraAvailable = Await Task.Run(hasCamera, ct)
        End If
        ' A direct visit to «phone» can arrive before «folders» or Add-resource loaded the status.
        If ctx.ServerFeaturesOn AndAlso ctx.WorkerAvailable AndAlso ctx.Folders.Status Is Nothing Then
            Await ctx.Folders.Load(ct)
        End If
        Await ctx.PhoneCheck.RunAsync(ctx.Folders.Rows, ctx.LastStatus, ct)
    End Function

    Private Shared Function RefreshInternetLiveAsync(ctx As ManagerPageContext, ct As CancellationToken) As Task
        Return ctx.Internet.RefreshAsync(ctx.LastStatus, ct)
    End Function

    Private Shared Function OpenRouterGuideLive(ctx As ManagerPageContext) As Boolean
        Dim m As InternetAccessModel = ctx.Internet
        Dim searchUrl As String = If(m.Router IsNot Nothing, RouterInfo.SearchUrl(m.Router), "")
        Return ShareGuide.OpenPortForwardGuide(NetworkInfo.DefaultGatewayUrl(), m.ListenPort, m.LanAddress(), m.ListenPort, m.RouterModel, searchUrl)
    End Function

    Private Shared Function OpenAccessPortalLive() As Boolean
        NetworkInfo.OpenInBrowser(ShareLinks.ExchangePortalUrl("home-network"))
        Return True
    End Function

    ''' <summary>The session the questions and refreshes of a call without one go through.</summary>
    Private ReadOnly Property PageSession As IPageSession
        Get
            Return If(Session, s_session)
        End Get
    End Property

    Friend ReadOnly Property ServerRuns As Boolean
        Get
            Dim status As WorkerStatus = Folders.Status
            Return status IsNot Nothing AndAlso status.Running
        End Get
    End Property

    ''' <summary>True when the worker serves a root another program owns: such a root keeps the server running.</summary>
    Friend ReadOnly Property HasExternalRoots As Boolean
        Get
            Dim roots As List(Of ShareFolder) = Folders.Status?.Roots
            Return roots IsNot Nothing AndAlso roots.Any(Function(r) r IsNot Nothing AndAlso Not r.IsFmsOwned)
        End Get
    End Property

    ''' <summary>True when the Windows service hosts sharing (read with the last load).</summary>
    Friend ReadOnly Property IsServiceHost As Boolean
        Get
            Return Folders.ServiceHost
        End Get
    End Property

    ''' <summary>The served set may be changed: the worker answered, so the set is known, and no step is under way.
    ''' An apply made from an unknown set would drop the folders the worker already serves.</summary>
    Friend ReadOnly Property CanChangeFolders As Boolean
        Get
            Return WorkerAvailable AndAlso Folders.Status IsNot Nothing AndAlso Not Folders.Busy
        End Get
    End Property

    ''' <summary>The disks list's load: ensures the worker status is known before reading the disk list, refreshes the
    ''' status on retry when disk sharing was unavailable or the list load failed, and requests a page/rail refresh
    ''' when capabilities, error text, or header state changed during the load.</summary>
    Friend Async Function LoadDisksAsync(ct As CancellationToken) As Task(Of IReadOnlyList(Of SharedDisk))
        Dim beforeSupported As Boolean = DiskSharingSupported()
        Dim beforeAutostart As Boolean = DiskSharingSupported("disk-autostart")
        Dim beforeHead As String = DiskText.HeadText(LastStatus, Disks).Text
        Dim beforeError As String = If(LastStatus?.DiskSharingError, "")
        Dim statusReadNow As Boolean = False
        If LastStatus Is Nothing Then
            statusReadNow = (Await EnsureWorkerStatusAsync(ct)) IsNot Nothing
        End If
        Dim rows As IReadOnlyList(Of SharedDisk) = Nothing
        Dim loadFailed As Boolean = False
        Dim loadException As Exception = Nothing
        Try
            rows = Await Disks.Load(ct)
        Catch ex As OperationCanceledException
            Throw
        Catch ex As Exception
            loadFailed = True
            loadException = ex
        End Try
        If Not ct.IsCancellationRequested AndAlso ((Not beforeSupported AndAlso Not statusReadNow) OrElse loadFailed) Then
            Try
                Await RefreshDiskStatusAsync(ct)
            Catch
            End Try
        End If
        Dim afterSupported As Boolean = DiskSharingSupported()
        Dim afterAutostart As Boolean = DiskSharingSupported("disk-autostart")
        Dim afterHead As String = DiskText.HeadText(LastStatus, Disks).Text
        Dim afterError As String = If(LastStatus?.DiskSharingError, "")
        If beforeSupported <> afterSupported OrElse
           beforeAutostart <> afterAutostart OrElse
           Not String.Equals(beforeHead, afterHead, StringComparison.Ordinal) OrElse
           Not String.Equals(beforeError, afterError, StringComparison.Ordinal) Then
            RefreshLater()
        End If
        If loadFailed Then
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(loadException).Throw()
        End If
        Return rows
    End Function

    ''' <summary>The list's load: the page's head rows are drawn before the load ends, so a load that changed what
    ''' they say asks for one more refresh. Also runs the once-per-process served-folder grant offer (slice 11-H).</summary>
    Friend Async Function LoadFoldersAsync(ct As CancellationToken) As Task(Of IReadOnlyList(Of FolderRow))
        Dim before As String = Folders.HeadSignature()
        Dim beforeBroadcasts As Boolean = BroadcastsOffered()
        Dim beforeDisks As Boolean = DiskSharingSupported()
        Dim rows As IReadOnlyList(Of FolderRow) = Await Folders.Load(ct)
        If PageSession IsNot Nothing AndAlso IsServiceHost AndAlso Folders.OfferGrant IsNot Nothing Then
            Dim offerHint As String = Await Folders.OfferGrant.Invoke(rows, PageSession)
            If Not String.IsNullOrEmpty(offerHint) Then PageSession.Notify(offerHint, Tone.Warning)
        End If
        If Not String.Equals(before, Folders.HeadSignature(), StringComparison.Ordinal) OrElse
           beforeBroadcasts <> BroadcastsOffered() OrElse
           beforeDisks <> DiskSharingSupported() Then
            RefreshLater()
        End If
        Return rows
    End Function

    Private Sub RefreshLater()
        ScheduleRefreshLater(Function() PageSession, SynchronizationContext.Current)
    End Sub

    ' Posted twice so the refresh starts after the list took the rows of the load that asked for it; falls back to the
    ' WPF dispatcher when the continuation resumed without a SynchronizationContext (e.g. WinForms-hosted TrayContext).
    Friend Shared Sub ScheduleRefreshLater(resolveSession As Func(Of IPageSession),
                                           sync As SynchronizationContext,
                                           Optional fallbackPost As Action(Of Action) = Nothing)
        If resolveSession Is Nothing Then Return
        Dim invokeRefresh As Action = Sub()
                                          Dim target As IPageSession = resolveSession.Invoke()
                                          If target IsNot Nothing Then
                                              Dim unused As Task = target.RefreshAsync()
                                          End If
                                      End Sub
        If sync IsNot Nothing Then
            sync.Post(Sub(first As Object)
                          sync.Post(Sub(second As Object) invokeRefresh(), Nothing)
                      End Sub, Nothing)
            Return
        End If
        If fallbackPost IsNot Nothing Then
            fallbackPost.Invoke(invokeRefresh)
            Return
        End If
        Dim disp As System.Windows.Threading.Dispatcher = System.Windows.Application.Current?.Dispatcher
        If disp Is Nothing OrElse disp.HasShutdownStarted OrElse disp.HasShutdownFinished Then Return
        disp.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background,
                         New Action(Sub()
                                        disp.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, invokeRefresh)
                                    End Sub))
    End Sub

    ''' <summary>The head row «Раздача»: the first case that matches wins (structure sm-folders 1.3).</summary>
    Friend Function FolderStateLine() As FolderLine
        Dim source As FolderPageSource = Folders
        If Not WorkerAvailable Then Return New FolderLine(ShareText.ServerEnableUnavailable(), Tone.Danger)
        If Not source.StatusRead Then Return New FolderLine(ShareServing.WaitText(), Tone.Neutral)
        Dim status As WorkerStatus = source.Status
        If status Is Nothing Then
            Dim why As String = If(source.Failure.Length > 0, source.Failure, Localization.T("Не удалось связаться с компаньоном."))
            Return New FolderLine(why, Tone.Danger)
        End If
        If Not status.Running Then
            If Not source.AnyServed AndAlso Not HasExternalRoots Then
                Return New FolderLine(Localization.T("Сначала добавьте папку и отметьте её галочкой."), Tone.Neutral)
            End If
            Return New FolderLine(Localization.T("Раздача выключена"), Tone.Neutral)
        End If
        Select Case source.Verdict
            Case PortVerdict.Blocked : Return New FolderLine(ShareText.PortBlockedLine(status.ListenPort, IsExchangeSharingLive()), Tone.Danger)
            Case PortVerdict.Unknown : Return New FolderLine(ShareText.PortUnverifiedLine(status.ListenPort), Tone.Warning)
            Case PortVerdict.NotListening : Return New FolderLine(ShareText.PortNotAcceptingLine(status.ListenPort), Tone.Danger)
        End Select
        If source.PortProblem.Length > 0 Then Return New FolderLine(source.PortProblem, Tone.Danger)
        Dim served As Integer = source.Rows.Where(Function(r) r.Served).Count()
        ' Green only for a port that was checked and found open.
        Return New FolderLine(Localization.TF("Раздача работает - папок: {0}", served),
                              If(source.Verdict = PortVerdict.Open, Tone.Ok, Tone.Neutral))
    End Function

    ''' <summary>The list's check box. Unticking the last served folder of a running server asks first; a refusal
    ''' leaves the box as it was.</summary>
    Friend Sub SetServedFromList(row As FolderRow, served As Boolean)
        Dim unused As Task = SetServedAsync(row, served)
    End Sub

    Private Async Function SetServedAsync(row As FolderRow, served As Boolean) As Task
        If row Is Nothing OrElse row.Served = served OrElse Not CanChangeFolders OrElse Folders.Commands Is Nothing Then Return
        Dim shell As IPageSession = PageSession
        Dim asks As Boolean = Not served AndAlso shell IsNot Nothing AndAlso
                              FolderServeRules.WillStopServer(Folders.Rows, row.HostPath, ServerRuns, HasExternalRoots)
        If asks Then
            Await Task.Yield()   ' the list finishes its own click before a window opens over it
            Dim answer As DialogOutcome = Await shell.ShowAsync(FoldersPage.UntickLastQuestion(row))
            If answer Is Nothing OrElse Not answer.IsAffirmative OrElse Not CanChangeFolders Then Return
        Else
            row.Served = served  ' the box shows the new value while the step runs; the next load tells what is stored
        End If
        Await RunFolderStepAsync(shell, ShareServing.ApplyingText(),
                                 Function() Folders.Commands.SetServedAsync(row.HostPath, served))
    End Function

    ''' <summary>The head switch «Общий доступ включён».</summary>
    Friend Sub ToggleServingFromPage(value As Boolean)
        Dim unused As Task = ToggleServingAsync(value)
    End Sub

    Private Async Function ToggleServingAsync(value As Boolean) As Task
        If value = ServerRuns OrElse Folders.Busy OrElse Folders.Toggle Is Nothing Then Return
        Await RunFolderStepAsync(PageSession, ShareServing.WaitText(),
                                 Async Function()
                                     Dim outcome As ServeOutcome = Await Folders.Toggle.Invoke()
                                     Return New FolderCommandResult With {.Done = True, .Outcome = outcome}
                                 End Function)
    End Function

    ''' <summary>The command «Убрать» after its question.</summary>
    Friend Async Function RemoveFolderAsync(session As IPageSession, row As FolderRow) As Task
        If row Is Nothing OrElse Not CanChangeFolders OrElse Folders.Commands Is Nothing Then Return
        Await RunFolderStepAsync(session, ShareServing.ApplyingText(),
                                 Function() Folders.Commands.RemoveAsync(row.HostPath))
    End Function

    ' One folder step at a time: shown in the status line, then its outcome and a refresh.
    Private Async Function RunFolderStepAsync(session As IPageSession, caption As String,
                                              work As Func(Of Task(Of FolderCommandResult))) As Task
        If Folders.Busy Then Return
        Dim result As FolderCommandResult = Nothing
        Dim failed As Boolean = False
        Folders.Busy = True
        Try
            If session Is Nothing Then
                result = Await work()
            Else
                Await session.RunInStatusAsync(caption, Async Function(sink, ct)
                                                            result = Await work()
                                                        End Function)
            End If
        Catch ex As Exception
            Trace.WriteLine("Folder step failed: " & ex.GetType().Name)
            failed = True
        Finally
            Folders.Busy = False
        End Try
        Await ShowFolderResultAsync(session, result, failed)
    End Function

    ''' <summary>Takes the worker's answer of a folder command, says what there is to say and refreshes the page.</summary>
    Friend Async Function ShowFolderResultAsync(session As IPageSession, result As FolderCommandResult,
                                                Optional failed As Boolean = False) As Task
        Dim outcome As ServeOutcome = result?.Outcome
        Folders.Note(outcome)
        If session Is Nothing Then Return
        If failed OrElse (result IsNot Nothing AndAlso result.ApplyFailed) Then
            session.Notify(Localization.T("Не удалось связаться с компаньоном."), Tone.Danger)
        ElseIf result IsNot Nothing AndAlso result.Refusal.Length > 0 Then
            session.Notify(result.Refusal, Tone.Danger)
        ElseIf outcome IsNot Nothing AndAlso outcome.Hint.Length > 0 Then
            session.Notify(outcome.Hint, If(outcome.Refused.Length > 0, Tone.Danger, Tone.Neutral))
        End If
        Await session.RefreshAsync()
    End Function

    ''' <summary>Re-reads the list and selects the folder's row.</summary>
    Friend Async Function SelectFolderAsync(session As IPageSession, path As String) As Task
        If session Is Nothing OrElse String.IsNullOrEmpty(path) Then Return
        Await session.RefreshAsync()
        session.Navigate("folders", path.ToUpperInvariant())
    End Function

    ''' <summary>The parameters the add editor starts with: the stored ones of the folder, else those of a new
    ''' folder (the all-files profile).</summary>
    Friend Function DefaultParamsFor(path As String) As ShareRootParams
        Dim folder As String = FolderPageSource.Normalize(path)
        Dim stored As ShareRootParams = Nothing
        If folder.Length > 0 AndAlso Folders.StoredParams IsNot Nothing Then stored = Folders.StoredParams.Invoke(folder)
        Dim result As ShareRootParams = If(stored Is Nothing, New ShareRootParams(), stored.Clone())
        If result.IsDefault() Then result.Profile = "all_files"
        Return result
    End Function

    ''' <summary>«Доступ извне..» is drawn where the publishing page is declared.</summary>
    Friend Function PublishingAvailability() As Availability
        Return If(PublishingPageDeclared(), Availability.Ready, Availability.Absent)
    End Function

    Friend Function OpenOutsideAccessAsync(session As IPageSession, row As FolderRow) As Task
        If session Is Nothing OrElse Not PublishingPageDeclared() Then Return Task.CompletedTask
        If row IsNot Nothing Then
            Dim shareName As String = If(String.IsNullOrEmpty(row.Name), FolderText.DisplayName(row.HostPath), row.Name)
            Publishing.RequestOutsideFolder(shareName)
        End If
        session.Navigate("exchange-publishing", "outside")
        Return Task.CompletedTask
    End Function

    Private Function PublishingPageDeclared() As Boolean
        If Not _publishingPage.HasValue Then _publishingPage = ManagerUiCatalog.HasShareMainPage(Me, "exchange-publishing")
        Return _publishingPage.Value
    End Function

    Friend Function OpenInExplorerAsync(path As String) As Task
        Folders.OpenFolder?.Invoke(path)
        Return Task.CompletedTask
    End Function

    ''' <summary>The details row «Дать доступ службе..»: runs the access preflight with kit D1 dialogs (slice 11-H).</summary>
    Friend Function GrantServiceAccessCommand(row As FolderRow) As KitCommand
        Return New KitCommand("folders.det.grant.run", Localization.T("Дать доступ службе.."),
            Async Function(c)
                If Folders.GrantAccess Is Nothing OrElse Not CanChangeFolders Then Return
                Dim line As String = Await Folders.GrantAccess.Invoke(row, If(c.Session, PageSession))
                If c.Session Is Nothing Then Return
                If Not String.IsNullOrEmpty(line) Then c.Session.Notify(line, Tone.Warning)
                Await c.Session.RefreshAsync()
            End Function) With {
            .Elevated = True,
            .CanRun = Function(c) CanChangeFolders}
    End Function

    ''' <summary>The page's own change events: a finished serve step and the status tick.</summary>
    Friend Function OnFoldersChanged(changed As Action) As IDisposable
        Return Folders.Subscribe?.Invoke(changed)
    End Function

    ''' <summary>Copies the first non-empty seed record into <paramref name="target"/> when <paramref name="target"/>
    ''' is empty, leaving the seed keys untouched (STRUCTURE_SM.md 3.0, coverage repair G-10).</summary>
    Friend Shared Sub SeedContextOnce(target As String, ParamArray seeds As String())
        SeedContextOnce(target,
                        Function(key) GetSetting(App_name, Second_App_Name, key, String.Empty),
                        Sub(key, value) SaveSetting(App_name, Second_App_Name, key, value),
                        seeds)
    End Sub

    ''' <summary>Pure testable overload of <see cref="SeedContextOnce(String, String())"/>.</summary>
    Friend Shared Sub SeedContextOnce(target As String, read As Func(Of String, String),
                                      write As Action(Of String, String), ParamArray seeds As String())
        If String.IsNullOrEmpty(target) OrElse read Is Nothing OrElse write Is Nothing OrElse seeds Is Nothing Then Return
        If Not String.IsNullOrEmpty(read(target)) Then Return
        For Each seed As String In seeds
            If String.IsNullOrEmpty(seed) Then Continue For
            Dim value As String = read(seed)
            If Not String.IsNullOrEmpty(value) Then
                write(target, value)
                Return
            End If
        Next
    End Sub

    ''' <summary>The page share-main was last on, or "", without a context.</summary>
    Friend Shared Function ReadLastPageId() As String
        Try
            Dim host As KitHost = KitHost.Current
            If host Is Nothing Then Return ""
            Dim state As NavState = host.LoadNavState(SettingsRoutes.ContextKey(SettingsDestination.Manager))
            Return If(state IsNot Nothing AndAlso Not String.IsNullOrEmpty(state.LastPageId), state.LastPageId, "")
        Catch
            Return ""
        End Try
    End Function

#Region "Exchange account (stage 13)"
    ' The members the five exchange account pages read (ticket FMSWIN-0402, specification 13-sm-account, slice 13-D).
    ' Every machine read of those pages goes through one of these members, so a fixture replaces the read by a delegate and
    ' the facts never touch the agent, the account store or the Drive host. Nothing set means the live program: the agent of
    ' ExchangeDeviceHost, the client gate of ExchangeFeatures and the process's Drive host.

    ''' <summary>The live clipboard block: one per process, like the coordinator it listens to. A model per context would leave
    ''' its handlers on that coordinator each time a window opens, and the context has no end of its own.</summary>
    Private Shared ReadOnly s_liveClipboard As New Lazy(Of ClipboardPageModel)(Function() New ClipboardPageModel())

    Private ReadOnly _accountGate As New Object()
    Private ReadOnly _accountSubscriptions As New List(Of AccountSubscription)()
    Private _publishing As ExchangePublishingPageModel
    Private _clipboard As ClipboardPageModel
    Private _drive As DrivePageModel
    Private _ticketSettings As TicketReceiveSettings

    ''' <summary>Replaces <c>ExchangeDeviceHost.Current</c>; Nothing = the host.</summary>
    Friend Property ReadAccountAgent As Func(Of ExchangeDeviceAgent)
    ''' <summary>Replaces <c>ExchangeDeviceHost.GetOrCreate</c>; Nothing = the host.</summary>
    Friend Property CreateAccountAgent As Func(Of ExchangeDeviceAgent)
    ''' <summary>Replaces the agent's <c>GetStatus</c>; a reader that answers Nothing stands for no agent. Nothing = the agent.</summary>
    Friend Property ReadAccountStatus As Func(Of ExchangeDeviceStatus)
    ''' <summary>Replaces the agent's <c>GetFullDirectory().Devices</c>; Nothing = the agent.</summary>
    Friend Property ReadAccountDevices As Func(Of IReadOnlyList(Of ExchangeDeviceRecord))
    ''' <summary>Replaces the agent's <c>GetFullDirectory()</c>; Nothing = the agent.</summary>
    Friend Property ReadAccountDirectory As Func(Of ExchangeDirectorySnapshot)
    ''' <summary>Replaces <c>ExchangeFeatures.IsEnabled</c>; Nothing = the gate.</summary>
    Friend Property ReadExchangeGate As Func(Of Boolean)
    ''' <summary>Replaces <c>ExchangeFeatures.ComponentInstalled</c>; Nothing = the probe of the program folder.</summary>
    Friend Property ReadLocalServerInstalled As Func(Of Boolean)
    ''' <summary>The host the Drive model reads; Nothing = <c>DriveChannelHosts.Current</c>.</summary>
    Friend Property ReadDriveHost As Func(Of DriveChannelHost)
    ''' <summary>Builds the publishing model on its first read; Nothing = live model over <see cref="Agent"/>.</summary>
    Friend Property CreatePublishingModel As Func(Of ExchangePublishingPageModel)
    ''' <summary>Builds the clipboard block on its first read; Nothing = the process's one block.</summary>
    Friend Property CreateClipboardModel As Func(Of ClipboardPageModel)
    ''' <summary>Builds the Drive model on its first read; Nothing = live model over <see cref="DriveHost"/>.</summary>
    Friend Property CreateDriveModel As Func(Of DrivePageModel)
    ''' <summary>Replaces <c>ClipboardCoordinator.AnyAccount</c>; Nothing = live coordinator.</summary>
    Friend Property ReadClipboardAnyAccount As Func(Of Boolean)
    ''' <summary>Replaces <c>ClipboardCoordinator.BlockTitle</c>; Nothing = live coordinator.</summary>
    Friend Property ReadClipboardBlockTitle As Func(Of String)
    ''' <summary>Replaces <c>ClipboardCoordinator.DriveIsOn</c>; Nothing = live coordinator.</summary>
    Friend Property ReadClipboardDriveIsOn As Func(Of Boolean)
    ''' <summary>Replaces <c>ClipboardCoordinator.ActionText</c>; Nothing = live coordinator.</summary>
    Friend Property ReadClipboardActionText As Func(Of Boolean, String)
    ''' <summary>Replaces <c>ClipboardSettings.StoredFolder</c>; Nothing = registry setting.</summary>
    Friend Property ReadClipboardFolder As Func(Of String)
    ''' <summary>Replaces <c>ClipboardSettings.SaveReceivedFolder</c>; Nothing = registry setting.</summary>
    Friend Property WriteClipboardFolder As Action(Of String)
    ''' <summary>Replaces <c>ClipboardShortcuts.CreateOnDesktop</c>; Nothing = desktop shortcuts.</summary>
    Friend Property CreateClipboardShortcuts As Func(Of String, String, String, ClipboardShortcutsResult)
    ''' <summary>Replaces <c>ExchangeTicketReceive.Settings</c>; Nothing = process-wide store.</summary>
    Friend Property ReadTicketSettings As Func(Of TicketReceiveSettings)
    ''' <summary>Replaces <c>ExternalControlLauncher.PagePorts</c>; Nothing = live launcher ports.</summary>
    Friend Property ReadExternalControlPorts As Func(Of ExternalControlPorts)
    ''' <summary>FMSWIN-1319: replaces <c>ExchangeDeviceAgent.GetMyDevicesSnapshot</c> in fixtures.</summary>
    Friend Property ReadMyDevicesSnapshot As Func(Of ManagerMyDevicesSnapshot)
    ''' <summary>FMSWIN-1319: replaces <c>ExchangeAccessModes.ShareManager</c> in fixtures.</summary>
    Friend Property AccessModeStore As IExchangeAccessModeStore
    ''' <summary>FMSWIN-1319: optional hook for opening the single-act link-screen dialog.</summary>
    Friend OpenLinkScreenAction As Func(Of IPageSession, Task)
    ''' <summary>FMSWIN-1319: optional hook for opening offered-screen.</summary>
    Friend OpenOfferedFoldersAction As Action(Of IPageSession)
    ''' <summary>FMSWIN-1319: optional hook for opening a linked peer's offered files.</summary>
    Friend OpenPeerFilesAction As Func(Of ManagerMyDeviceItem, IPageSession, Task)
    ''' <summary>FMSWIN-1319: optional hook for opening C2 External control for a peer.</summary>
    Friend OpenPeerControlAction As Action(Of String)
    ''' <summary>FMSWIN-1319: optional hook for one-act circle member removal (revoke + secret rotation).</summary>
    Friend RemoveCircleMemberAction As Func(Of String, IPageSession, Task)
    Friend RemoveComputerMembersAction As Func(Of IReadOnlyList(Of String), IPageSession, Task)
    Friend CleanLongOfflineUnlinkedAction As Func(Of IReadOnlyList(Of String), IPageSession, Task)
    ''' <summary>FMSWIN-1508: optional hook for switching Share Manager to the viewer's account.</summary>
    Friend SwitchToViewerAccountAction As Func(Of IPageSession, Task)
    ''' <summary>FMSWIN-1540: fixture seams for coordinated sign-out across programs on this PC.</summary>
    Friend ReadHasSamePcViewerEntries As Func(Of Boolean)
    Friend SignOutSamePcViewerAction As Func(Of CancellationToken, Task(Of Boolean))
    Friend DisconnectAccountAction As Func(Of Task)
    ''' <summary>Fixture seam overriding whether Google Drive is signed in for External control availability.</summary>
    Friend Property ReadDriveCommandConfigured As Func(Of Boolean)
    ''' <summary>Replaces <c>ExchangeDeviceHost.DriveSignInChanged</c>; Nothing = live host notification.</summary>
    Friend Property NotifyDriveSignInChanged As Action
    ''' <summary>Replaces <c>ContextHelp.Open</c> for the Drive page; Nothing = local help.</summary>
    Friend Property OpenDriveHelpAction As Action(Of String)
    ''' <summary>Replaces <c>ShareController.GetStatusAsync</c> for link export; Nothing = the worker.</summary>
    Friend Property ReadLinkWorkerStatus As Func(Of Task(Of WorkerStatus))
    ''' <summary>Replaces <c>ExchangeAdmin.ListInvitationsAsync</c> for guest invitations; Nothing = the local server.</summary>
    Friend Property ReadGuestInvitations As Func(Of CancellationToken, Task(Of IReadOnlyList(Of ExchangeAdminInvitation)))
    ''' <summary>Replaces <c>AccountWindows.SaveLinkFile</c>; Nothing = the system save dialog.</summary>
    Friend Property SaveLinkFile As Func(Of IPageSession, String, String, Task(Of String))
    ''' <summary>Replaces <c>AccountWindows.ShowGuestInvitation</c>; Nothing = the invitation dialog.</summary>
    Friend Property ShowGuestInvitation As Func(Of IPageSession, String, Task)

    ''' <summary>The agent, or Nothing while none was started (the dormant state). Never creates one.</summary>
    Friend Function Agent() As ExchangeDeviceAgent
        Dim current As ExchangeDeviceAgent = If(ReadAccountAgent IsNot Nothing, ReadAccountAgent.Invoke(), ExchangeDeviceHost.Current)
        RehookAccount(current)
        Return current
    End Function

    ''' <summary>The agent, created the first time someone signs in; Nothing while the client gate is shut.</summary>
    Friend Function AgentOrCreate() As ExchangeDeviceAgent
        Dim current As ExchangeDeviceAgent = If(CreateAccountAgent IsNot Nothing, CreateAccountAgent.Invoke(), ExchangeDeviceHost.GetOrCreate())
        RehookAccount(current)
        Return current
    End Function

    ''' <summary>The agent's status, or Nothing without an agent (nothing configured).</summary>
    Friend Function AccountStatus() As ExchangeDeviceStatus
        If ReadAccountStatus IsNot Nothing Then Return ReadAccountStatus.Invoke()
        Dim current As ExchangeDeviceAgent = Agent()
        Return If(current Is Nothing, Nothing, current.GetStatus())
    End Function

    ''' <summary>The account's devices with this device among them; empty without an agent or a control stream, never Nothing.</summary>
    Friend Function AccountDevices() As IReadOnlyList(Of ExchangeDeviceRecord)
        Dim devices As IReadOnlyList(Of ExchangeDeviceRecord)
        If ReadAccountDevices IsNot Nothing Then
            devices = ReadAccountDevices.Invoke()
        Else
            Dim current As ExchangeDeviceAgent = Agent()
            devices = If(current Is Nothing, Nothing, current.GetFullDirectory().Devices)
        End If
        If devices Is Nothing Then Return Array.Empty(Of ExchangeDeviceRecord)()
        Return devices
    End Function

    ''' <summary>Which rows of the account group exist now, from the status and the client gate.</summary>
    Friend Function AccountModel() As ExchangeAccountGroupModel
        Return ExchangeAccountGroupModel.Build(AccountStatus(), ExchangeGateOpen)
    End Function

    ''' <summary>The client gate of the exchange.</summary>
    Friend ReadOnly Property ExchangeGateOpen As Boolean
        Get
            Return If(ReadExchangeGate IsNot Nothing, ReadExchangeGate.Invoke(), ExchangeFeatures.IsEnabled())
        End Get
    End Property

    ''' <summary>True when live exchange sharing is active (client gate open, agent online, publishing on).</summary>
    Friend Function IsExchangeSharingLive() As Boolean
        If Not ExchangeGateOpen Then Return False
        Dim status As ExchangeDeviceStatus = AccountStatus()
        If status Is Nothing OrElse Not status.Configured OrElse status.State <> ExchangeAgentState.Online Then Return False
        Return Publishing.PublishShares()
    End Function

    ''' <summary>True when the Media Exchange Server component is installed with this program.</summary>
    Friend ReadOnly Property LocalServerInstalled As Boolean
        Get
            Return If(ReadLocalServerInstalled IsNot Nothing, ReadLocalServerInstalled.Invoke(), ExchangeFeatures.ComponentInstalled())
        End Get
    End Property

    ''' <summary>The agent's change notices (its status and its directory), raised on the agent's threads and delivered on the
    ''' dispatcher of the subscribing page. An agent started later (a sign-in, a Drive sign-in, the tray's start) is hooked
    ''' the next time this context reads the agent. Disposing the result removes the handlers.</summary>
    Friend Function SubscribeAccount(changed As Action) As IDisposable
        If changed Is Nothing Then Return Nothing
        Dim dispatcher As System.Windows.Threading.Dispatcher = System.Windows.Threading.Dispatcher.CurrentDispatcher
        Dim subscription As New AccountSubscription(Me, Sub() dispatcher.BeginInvoke(changed))
        SyncLock _accountGate
            _accountSubscriptions.Add(subscription)
        End SyncLock
        subscription.Hook(If(ReadAccountAgent IsNot Nothing, ReadAccountAgent.Invoke(), ExchangeDeviceHost.Current))
        Return subscription
    End Function

    ''' <summary>True while an account act runs (sign-in, revoke, leave, password change): the page turns the other acts off.
    ''' Held for the page's lifetime only, never stored.</summary>
    Friend Property AccountBusy As Boolean

    ''' <summary>The sign-in of the last D2 dialog, kept for the trust question that may follow it.</summary>
    Friend Property LastSignIn As AccountSignInFlow

    ''' <summary>Opens a web address in the person's browser.</summary>
    Friend Function OpenBrowser(url As String) As Boolean
        Return NetworkInfo.OpenInBrowser(url)
    End Function

    ''' <summary>The local account to join as; Nothing = cancelled.</summary>
    Friend Async Function PickLocalAccountAsync(session As IPageSession, logins As IReadOnlyList(Of String)) As Task(Of String)
        If session Is Nothing Then Return ServerSetupDialogs.Admin.PickLocalAccount(IntPtr.Zero, logins)
        Dim outcome As DialogOutcome = Await session.ShowAsync(LocalAccountPickerDialog.Build(logins))
        Return If(outcome IsNot Nothing AndAlso outcome.IsAffirmative, outcome.Picked, Nothing)
    End Function

    ''' <summary>The connection string of a file the person picks; Nothing = cancelled or refused (the session is told).</summary>
    Friend Function ReadConnectionFileAsync(session As IPageSession) As Task(Of String)
        Return Task.FromResult(AccountWindows.ReadConnectionFile(session))
    End Function

    ''' <summary>The connection diagnosis of a failed sign-in.</summary>
    Friend Function RunConnectionDiagnosisAsync(session As IPageSession, context As ConnectionDiagnosisContext) As Task
        Return AccountWindows.RunDiagnosisAsync(session.OwnerHandle, context)
    End Function

    ''' <summary>The account's full directory snapshot (devices, resources, broadcasts); empty without an agent.</summary>
    Friend Function AccountDirectory() As ExchangeDirectorySnapshot
        Dim snapshot As ExchangeDirectorySnapshot
        If ReadAccountDirectory IsNot Nothing Then
            snapshot = ReadAccountDirectory.Invoke()
        Else
            Dim current As ExchangeDeviceAgent = Agent()
            snapshot = If(current Is Nothing, Nothing, current.GetFullDirectory())
        End If
        Return If(snapshot, ExchangeDirectorySnapshot.Empty)
    End Function

    ''' <summary>The worker status used to build a link's .fmscfg export; Nothing when the worker cannot be reached.</summary>
    Friend Async Function LinkWorkerStatusAsync() As Task(Of WorkerStatus)
        If ReadLinkWorkerStatus IsNot Nothing Then Return Await ReadLinkWorkerStatus.Invoke()
        Try
            Return Await ShareController.GetStatusAsync()
        Catch ex As Exception When Not TypeOf ex Is OperationCanceledException
            AppFileLogger.LogException("Publishing page: reading worker status for link export", ex)
            Return Nothing
        End Try
    End Function

    ''' <summary>Guest invitations created on the local exchange server; throws <see cref="ExchangeAdminUnavailableException"/>
    ''' when the local server does not answer.</summary>
    Friend Async Function ListGuestInvitationsAsync(ct As CancellationToken) As Task(Of IReadOnlyList(Of ExchangeAdminInvitation))
        If ReadGuestInvitations IsNot Nothing Then Return Await ReadGuestInvitations.Invoke(ct)
        Dim rep As ExchangeAdminReply = Await ExchangeAdmin.ListInvitationsAsync(ct)
        If Not rep.Ok Then Throw New ExchangeAdminUnavailableException()
        Return ExchangeAdminParser.Invitations(rep.DataJson).
            Where(Function(i) String.Equals(i.Kind, "guest", StringComparison.OrdinalIgnoreCase)).ToList()
    End Function

    ''' <summary>Saves a link's .fmscfg JSON through the system save dialog; Nothing = cancelled.</summary>
    Friend Function SaveLinkFileAsync(session As IPageSession, fileName As String, content As String) As Task(Of String)
        If SaveLinkFile IsNot Nothing Then Return SaveLinkFile.Invoke(session, fileName, content)
        Dim owner As IntPtr = If(session Is Nothing, IntPtr.Zero, session.OwnerHandle)
        Return Task.FromResult(AccountWindows.SaveLinkFile(owner, fileName, content))
    End Function

    ''' <summary>Shows a newly created guest invitation code once over the session's owner window (D8 from stage 15-G2).</summary>
    Friend Function ShowGuestInvitationAsync(session As IPageSession, code As String) As Task
        If ShowGuestInvitation IsNot Nothing Then Return ShowGuestInvitation.Invoke(session, code)
        Dim created As New InvitationCreated(New ServerActionResult("", True), code, "", ExchangeServerRows.KindCaption(InvitationDialogs.KindGuest), InvitationDialogs.KindGuest)
        If session IsNot Nothing Then Return session.ShowAsync(InvitationDialogs.Created(created))
        ServerSetupDialogs.Admin.ShowInvitationCreated(IntPtr.Zero, created)
        Return Task.CompletedTask
    End Function

    ''' <summary>Subscribes the publishing page to both the publisher and the account's status/directory changes, delivered on
    ''' the subscribing page's dispatcher.</summary>
    Friend Function SubscribePublishing(changed As Action) As IDisposable
        If changed Is Nothing Then Return Nothing
        Dim dispatcher As System.Windows.Threading.Dispatcher = System.Windows.Threading.Dispatcher.CurrentDispatcher
        Dim pubSub As IDisposable = Publishing.Subscribe(Sub() dispatcher.BeginInvoke(changed))
        Dim accSub As IDisposable = SubscribeAccount(changed)
        Return New CombinedSubscription(pubSub, accSub)
    End Function

    ''' <summary>The publishing state and acts (N-2), created on first read; it reads the agent through <see cref="Agent"/>.</summary>
    Friend ReadOnly Property Publishing As ExchangePublishingPageModel
        Get
            If _publishing Is Nothing Then
                _publishing = If(CreatePublishingModel IsNot Nothing, CreatePublishingModel.Invoke(),
                                 New ExchangePublishingPageModel(AddressOf Agent, AddressOf CopyPlain))
            End If
            Return _publishing
        End Get
    End Property

    ''' <summary>The server clipboard block (N-4), created on first read.</summary>
    Friend ReadOnly Property Clipboard As ClipboardPageModel
        Get
            If _clipboard Is Nothing Then
                _clipboard = If(CreateClipboardModel IsNot Nothing, CreateClipboardModel.Invoke(), s_liveClipboard.Value)
            End If
            Return _clipboard
        End Get
    End Property

    ''' <summary>Whether any account (exchange server or Google Drive) offers the clipboard page.</summary>
    Friend Function ClipboardAnyAccount() As Boolean
        Return If(ReadClipboardAnyAccount IsNot Nothing, ReadClipboardAnyAccount.Invoke(), ClipboardCoordinator.AnyAccount())
    End Function

    ''' <summary>The clipboard destination line for the currently configured channels.</summary>
    Friend Function ClipboardBlockTitle() As String
        Return If(ReadClipboardBlockTitle IsNot Nothing, ReadClipboardBlockTitle.Invoke(), ClipboardCoordinator.BlockTitle())
    End Function

    ''' <summary>Whether the Google Drive path is active for the clipboard.</summary>
    Friend Function ClipboardDriveIsOn() As Boolean
        Return If(ReadClipboardDriveIsOn IsNot Nothing, ReadClipboardDriveIsOn.Invoke(), ClipboardCoordinator.DriveIsOn())
    End Function

    ''' <summary>The send or get button caption for the active clipboard channels.</summary>
    Friend Function ClipboardActionText(isSend As Boolean) As String
        Return If(ReadClipboardActionText IsNot Nothing, ReadClipboardActionText.Invoke(isSend), ClipboardCoordinator.ActionText(isSend))
    End Function

    ''' <summary>The configured folder for received clipboard files, or empty for Downloads.</summary>
    Friend Function ReadClipboardReceivedFolder() As String
        Return If(ReadClipboardFolder IsNot Nothing, ReadClipboardFolder.Invoke(), ClipboardSettings.StoredFolder())
    End Function

    ''' <summary>Stores the folder for received clipboard files.</summary>
    Friend Sub WriteClipboardReceivedFolder(value As String)
        If WriteClipboardFolder IsNot Nothing Then
            WriteClipboardFolder.Invoke(value)
        Else
            ClipboardSettings.SaveReceivedFolder(value)
        End If
    End Sub

    ''' <summary>Creates the send/get clipboard desktop shortcuts.</summary>
    Friend Function CreateDesktopClipboardShortcuts(sendText As String, getText As String) As ClipboardShortcutsResult
        If CreateClipboardShortcuts IsNot Nothing Then
            Return CreateClipboardShortcuts.Invoke(sendText, getText, ProductNames.ShareManager)
        End If
        Return ClipboardShortcuts.CreateOnDesktop(sendText, getText, ProductNames.ShareManager)
    End Function

    ''' <summary>The ticket-receiving settings store (live process-wide store, or fixture in-memory store).</summary>
    Friend ReadOnly Property TicketSettings As TicketReceiveSettings
        Get
            If _ticketSettings Is Nothing Then
                _ticketSettings = If(ReadTicketSettings IsNot Nothing, ReadTicketSettings.Invoke(), ExchangeTicketReceive.Settings)
            End If
            Return _ticketSettings
        End Get
    End Property

    ''' <summary>Subscribes the clipboard page to the clipboard block and (live) Drive host changes, delivered on the
    ''' subscribing page's dispatcher.</summary>
    Friend Function SubscribeClipboard(changed As Action) As IDisposable
        If changed Is Nothing Then Return Nothing
        Dim dispatcher As System.Windows.Threading.Dispatcher = System.Windows.Threading.Dispatcher.CurrentDispatcher
        Dim post As Action = Sub() dispatcher.BeginInvoke(changed)
        Dim clipSub As IDisposable = Clipboard.Subscribe(post)
        If IsFixture Then Return clipSub
        Dim driveSub As IDisposable = DriveChannelHosts.SubscribeChanged(Sub(s, e) post())
        Return New CombinedSubscription(clipSub, driveSub)
    End Function

    ''' <summary>The external-control ports of the Share Manager (or fixture ports).</summary>
    Friend Function ExternalControlPorts() As ExternalControlPorts
        Return If(ReadExternalControlPorts IsNot Nothing, ReadExternalControlPorts.Invoke(), ExternalControlLauncher.PagePorts())
    End Function

    ''' <summary>Optional hook for opening the standalone External control window (no-op in fixtures when unset).</summary>
    Friend OpenExternalControlAction As Action(Of Boolean)

    ''' <summary>Opens the standalone External control kit window (FMSWIN-0778, WINDOW.md section 3).</summary>
    Friend Sub OpenExternalControl(openedFromSwitchOn As Boolean)
        If OpenExternalControlAction IsNot Nothing Then
            OpenExternalControlAction.Invoke(openedFromSwitchOn)
            Return
        End If
        If IsFixture Then Return
        If openedFromSwitchOn Then ExternalControlLauncher.MarkOpenedFromSwitchOn()
        Dim targetRow As String = If(openedFromSwitchOn, ExternalControlKeys.T3, Nothing)
        KitWindows.Open(Nothing, ManagerUiCatalog.ExternalControl(Me), ExternalControlPage.WindowId, targetRow)
    End Sub

    ''' <summary>Optional hook for opening the dedicated My devices page (no-op in fixtures when unset).</summary>
    Friend OpenMyDevicesAction As Action

    ''' <summary>FMSWIN-1488: opens the dedicated "My devices" page in share-main; needs no account.</summary>
    Friend Sub OpenMyDevices()
        If OpenMyDevicesAction IsNot Nothing Then
            OpenMyDevicesAction.Invoke()
            Return
        End If
        If IsFixture Then Return
        If Session IsNot Nothing Then
            Session.Navigate(ExternalControlElementIds.MyDevices, Nothing)
            Return
        End If
        KitWindows.Open(Nothing, ManagerUiCatalog.ShareMain(Me), ExternalControlElementIds.MyDevices, Nothing)
    End Sub

    ''' <summary>FMSWIN-1456: removes a record that is not linked from the account (the circle secret rotates where this
    ''' device is in a circle). The question is asked by the command before this runs.</summary>
    Friend Async Function RemoveAccountDeviceAsync(deviceId As String, session As IPageSession, Optional deviceName As String = Nothing) As Task
        If RemoveCircleMemberAction IsNot Nothing Then
            Await RemoveCircleMemberAction.Invoke(deviceId, session)
            If session IsNot Nothing AndAlso Not String.IsNullOrWhiteSpace(deviceName) Then
                session.Notify(ExternalControlDialogs.RemovedMyDeviceNotice(deviceName), Tone.Ok)
            End If
            Return
        End If
        If IsFixture OrElse String.IsNullOrEmpty(deviceId) Then Return
        Dim current As ExchangeDeviceAgent = Agent()
        If current Is Nothing Then
            session?.Notify(ExchangeDeviceText.NoConnectionForAction(), Tone.Warning)
            Return
        End If
        Dim res As ExchangeDeviceRemoveResult = Await current.RemoveDeviceWithCircleRotationAsync(deviceId, If(session Is Nothing, CancellationToken.None, session.Cancel))
        If res.Succeeded Then
            If session IsNot Nothing Then
                Await session.RefreshAsync()
                If Not String.IsNullOrWhiteSpace(deviceName) Then
                    session.Notify(ExternalControlDialogs.RemovedMyDeviceNotice(deviceName), Tone.Ok)
                End If
            End If
        Else
            session?.Notify(ExchangeDeviceText.NoConnectionForAction(), Tone.Warning)
            If session IsNot Nothing Then Await session.RefreshAsync()
        End If
    End Function

    ''' <summary>Batch-removes long-offline unlinked records with at most one circle rotation. Confirmation happens before this runs.</summary>
    Friend Async Function CleanLongOfflineUnlinkedAsync(deviceIds As IReadOnlyList(Of String), session As IPageSession) As Task
        Dim ids As IReadOnlyList(Of String) = If(deviceIds, Array.Empty(Of String)())
        If ids.Count = 0 Then Return
        If CleanLongOfflineUnlinkedAction IsNot Nothing Then
            Await CleanLongOfflineUnlinkedAction.Invoke(ids, session)
            session?.Notify(ExternalControlDialogs.CleanedOldUnlinkedNotice(ids.Count), Tone.Ok)
            Return
        End If
        If IsFixture Then Return
        Dim current As ExchangeDeviceAgent = Agent()
        If current Is Nothing Then
            session?.Notify(ExchangeDeviceText.NoConnectionForAction(), Tone.Warning)
            Return
        End If
        Dim removed As Integer = Await current.RemoveLongOfflineUnlinkedAsync(ids, If(session Is Nothing, CancellationToken.None, session.Cancel))
        If removed > 0 Then
            If session IsNot Nothing Then
                Await session.RefreshAsync()
                session.Notify(ExternalControlDialogs.CleanedOldUnlinkedNotice(removed), Tone.Ok)
            End If
        Else
            session?.Notify(ExchangeDeviceText.NoConnectionForAction(), Tone.Warning)
            If session IsNot Nothing Then Await session.RefreshAsync()
        End If
    End Function

    ''' <summary>True when External control is available: exchange gate open and either an exchange server account or Google Drive is signed in.</summary>
    Friend Function ExternalControlAvailable() As Boolean
        If Not ExchangeGateOpen Then Return False
        If If(AccountStatus()?.Configured, False) Then Return True
        If ReadDriveCommandConfigured IsNot Nothing Then Return ReadDriveCommandConfigured.Invoke()
        If IsFixture Then
            Dim s As DriveChannelState = Drive.State
            Return s = DriveChannelState.SignedIn OrElse s = DriveChannelState.Unavailable
        End If
        Return DriveChannelHosts.IsSignedInNow()
    End Function

    ' --- FMSWIN-1319: personal access mode & "My devices" helpers --------------------------------------------

    Private _fixtureAccessMode As IExchangeAccessModeStore

    Friend Function AccessMode() As IExchangeAccessModeStore
        If AccessModeStore IsNot Nothing Then Return AccessModeStore
        If IsFixture Then
            If _fixtureAccessMode Is Nothing Then
                _fixtureAccessMode = New ExchangeRegistryAccessModeStore(ExchangeCommandProgram.ShareManager, New FixtureAccessModeMemoryPort())
            End If
            Return _fixtureAccessMode
        End If
        Return ExchangeAccessModes.ShareManager
    End Function

    Friend Function MyDevicesSnapshot() As ManagerMyDevicesSnapshot
        If ReadMyDevicesSnapshot IsNot Nothing Then Return ReadMyDevicesSnapshot.Invoke()
        If IsFixture Then Return ManagerMyDevicesSnapshot.Empty
        Dim current As ExchangeDeviceAgent = Agent()
        If current Is Nothing Then
            Dim modeNow As RemoteControlAccessMode = AccessMode().Mode
            Return New ManagerMyDevicesSnapshot(False, False, modeNow, False, False, False,
                                                Array.Empty(Of ManagerMyDeviceItem)(), Array.Empty(Of ManagerMyDeviceItem)(), String.Empty)
        End If
        Return current.GetMyDevicesSnapshot()
    End Function

    Friend Async Function OpenLinkScreenAsync(session As IPageSession) As Task
        If OpenLinkScreenAction IsNot Nothing Then
            Await OpenLinkScreenAction.Invoke(session)
            Return
        End If
        If IsFixture OrElse session Is Nothing Then Return
        Dim snap As ManagerMyDevicesSnapshot = MyDevicesSnapshot()
        Dim isBehind As Boolean = snap.IsFallenOut
        Dim isLinked As Boolean = snap.IsCircleActive AndAlso Not isBehind
        Dim actions As New ManagerLinkScreenActions(Me)
        If isLinked Then
            Await ManagerLinkDeviceDialog.RunAddDeviceFlowAsync(actions, session, session.OwnerHandle, session.Cancel)
            Return
        End If
        Dim outcome As DialogOutcome = Await session.ShowAsync(ManagerLinkDeviceDialog.CreateDialog(actions, ownerHandle:=session.OwnerHandle, joinOnly:=isBehind))
        If outcome IsNot Nothing AndAlso outcome.IsAffirmative Then
            Await session.RefreshAsync()
            Await ShowLinkDoneAsync(session)
        End If
    End Function

    ''' <summary>FMSWIN-1489 / FMSWIN-1539: "Done" after a successful link; optionally offers to open this computer's
    ''' drives and hands one linked computer to the viewer.</summary>
    Friend Async Function ShowLinkDoneAsync(session As IPageSession) As Task
        If session Is Nothing Then Return
        Dim computers As IReadOnlyList(Of LinkedComputer(Of ManagerMyDeviceItem)) = MyDevicesSection.OtherComputers(Me)
        Dim offerOwnDrives As Boolean = OfferedFolders IsNot Nothing AndAlso OfferedFolders.ShouldOfferOwnDrivesAfterLink()
        Dim explainFirewall As Boolean = False
        If offerOwnDrives AndAlso Not IsFixture Then
            explainFirewall = Await Task.Run(Function() Not ServerFeatures.IsFirewallPrepared())
        End If
        Dim done As DialogOutcome = Await session.ShowAsync(LinkScreenDialogs.Done(MyDevicesSection.OwnName(Me), computers, offerOwnDrives:=offerOwnDrives, explainFirewallPrompt:=explainFirewall))
        If done Is Nothing Then Return
        If String.Equals(done.AnswerId, LinkScreenDialogs.OpenOwnDrivesAnswer, StringComparison.Ordinal) Then
            If OfferedFolders IsNot Nothing Then
                Dim res As PersonalOfferedEditResult = Await OfferedFolders.AcceptOwnDrivesOfferAsync()
                If Not res.Ok AndAlso res.ErrorText.Length > 0 Then session.Notify(res.ErrorText, Tone.Warning)
            End If
            Await session.RefreshAsync()
            Return
        End If
        If String.Equals(done.AnswerId, LinkScreenDialogs.NotNowAnswer, StringComparison.Ordinal) Then
            If OfferedFolders IsNot Nothing Then
                Dim res As PersonalOfferedEditResult = Await OfferedFolders.DeclineOwnDrivesOfferAsync()
                If Not res.Ok AndAlso res.ErrorText.Length > 0 Then session.Notify(res.ErrorText, Tone.Warning)
            End If
            Await session.RefreshAsync()
            Return
        End If
        If String.Equals(done.AnswerId, LinkScreenDialogs.OpenFilesAnswer, StringComparison.Ordinal) OrElse (Not offerOwnDrives AndAlso done.IsAffirmative) Then
            Dim currentComputers As IReadOnlyList(Of LinkedComputer(Of ManagerMyDeviceItem)) = MyDevicesSection.OtherComputers(Me)
            Dim chosen As LinkedComputer(Of ManagerMyDeviceItem) = Await LinkScreenDialogs.ChooseComputerAsync(currentComputers, Function(spec) session.ShowAsync(spec))
            If chosen IsNot Nothing Then
                Await OpenPeerFilesAsync(chosen.StorageMember, session)
            ElseIf offerOwnDrives Then
                session.Navigate(ExternalControlElementIds.MyDevices, Nothing)
            End If
        End If
    End Function

    Friend Sub OpenOfferedFolders(session As IPageSession)
        If OpenOfferedFoldersAction IsNot Nothing Then
            OpenOfferedFoldersAction.Invoke(session)
            Return
        End If
        If IsFixture Then Return
        KitWindows.Open(Nothing, ManagerUiCatalog.OfferedFolders(Me), OfferedFoldersPage.WindowId, Nothing)
    End Sub

    Friend Async Function OpenPeerFilesAsync(member As ManagerMyDeviceItem, session As IPageSession) As Task
        If OpenPeerFilesAction IsNot Nothing Then
            Await OpenPeerFilesAction.Invoke(member, session)
            Return
        End If
        If IsFixture Then Return
        If Not ViewerLauncher.LaunchPeerFiles(member?.DeviceId) Then
            session?.Notify(Localization.TF("{0} не найден рядом.", ProductNames.ShortLegacy), Tone.Warning)
        End If
        Await Task.CompletedTask
    End Function

    Friend Sub OpenPeerControl(deviceId As String)
        If OpenPeerControlAction IsNot Nothing Then
            OpenPeerControlAction.Invoke(deviceId)
            Return
        End If
        If IsFixture Then Return
        ExternalControlLauncher.SelectDeviceForControl(deviceId)
        OpenExternalControl(False)
    End Sub

    Friend Async Function RemoveCircleMemberAsync(deviceId As String, session As IPageSession, Optional deviceName As String = Nothing) As Task
        If RemoveCircleMemberAction IsNot Nothing Then
            Await RemoveCircleMemberAction.Invoke(deviceId, session)
            If session IsNot Nothing AndAlso Not String.IsNullOrWhiteSpace(deviceName) Then
                session.Notify(ExternalControlDialogs.RemovedMyDeviceNotice(deviceName), Tone.Ok)
            End If
            Return
        End If
        If IsFixture OrElse String.IsNullOrEmpty(deviceId) Then Return
        Dim current As ExchangeDeviceAgent = Agent()
        If current Is Nothing Then
            session?.Notify(ExchangeDeviceText.NoConnectionForAction(), Tone.Warning)
            Return
        End If
        Dim res As ExchangeKitCircleRotationResult = Await current.RemoveCircleMemberAsync(deviceId, If(session Is Nothing, CancellationToken.None, session.Cancel))
        If res.Succeeded Then
            If session IsNot Nothing Then
                Await session.RefreshAsync()
                If Not String.IsNullOrWhiteSpace(deviceName) Then
                    session.Notify(ExternalControlDialogs.RemovedMyDeviceNotice(deviceName), Tone.Ok)
                End If
            End If
        Else
            session?.Notify(ExchangeDeviceText.NoConnectionForAction(), Tone.Warning)
            If session IsNot Nothing Then Await session.RefreshAsync()
        End If
    End Function

    ''' <summary>FMSWIN-1595: removes every program record of one computer in one batch (at most one circle rotation).</summary>
    Friend Async Function RemoveComputerMembersAsync(deviceIds As IReadOnlyList(Of String), session As IPageSession, Optional computerName As String = Nothing) As Task
        Dim ids As String() = If(deviceIds, Array.Empty(Of String)()).
            Where(Function(id) Not String.IsNullOrEmpty(id)).
            Distinct(StringComparer.Ordinal).
            ToArray()
        If ids.Length = 0 Then Return
        If RemoveComputerMembersAction IsNot Nothing Then
            Await RemoveComputerMembersAction.Invoke(ids, session)
            If session IsNot Nothing AndAlso Not String.IsNullOrWhiteSpace(computerName) Then
                session.Notify(ExternalControlDialogs.RemovedMyDeviceNotice(computerName), Tone.Ok)
            End If
            Return
        End If
        If RemoveCircleMemberAction IsNot Nothing Then
            For Each id As String In ids
                Await RemoveCircleMemberAction.Invoke(id, session)
            Next
            If session IsNot Nothing AndAlso Not String.IsNullOrWhiteSpace(computerName) Then
                session.Notify(ExternalControlDialogs.RemovedMyDeviceNotice(computerName), Tone.Ok)
            End If
            Return
        End If
        If IsFixture Then Return
        Dim current As ExchangeDeviceAgent = Agent()
        If current Is Nothing Then
            session?.Notify(ExchangeDeviceText.NoConnectionForAction(), Tone.Warning)
            Return
        End If
        Dim removed As Integer = Await current.RemoveCircleMembersAsync(ids, If(session Is Nothing, CancellationToken.None, session.Cancel))
        If removed > 0 Then
            If session IsNot Nothing Then
                Await session.RefreshAsync()
                If Not String.IsNullOrWhiteSpace(computerName) Then
                    session.Notify(ExternalControlDialogs.RemovedMyDeviceNotice(computerName), Tone.Ok)
                End If
            End If
        Else
            session?.Notify(ExchangeDeviceText.NoConnectionForAction(), Tone.Warning)
            If session IsNot Nothing Then Await session.RefreshAsync()
        End If
    End Function

    Friend Async Function SwitchToViewerAccountAsync(session As IPageSession) As Task
        If SwitchToViewerAccountAction IsNot Nothing Then
            Await SwitchToViewerAccountAction.Invoke(session)
            Return
        End If
        If IsFixture Then Return
        Dim current As ExchangeDeviceAgent = Agent()
        If current Is Nothing Then
            session?.Notify(ExchangeDeviceText.NoConnectionForAction(), Tone.Warning)
            Return
        End If
        Dim ct As CancellationToken = If(session Is Nothing, CancellationToken.None, session.Cancel)
        Dim switched As Boolean = Await current.SwitchToViewerAccountAsync(ct)
        If switched Then
            If session IsNot Nothing Then
                Await session.RefreshAsync()
                session.Notify(ExternalControlWords.TextF(ExternalControlKeys.NoticeSamePcJoined, ProductNames.ShareManager), Tone.Ok)
            End If
        Else
            session?.Notify(ExchangeDeviceText.NoConnectionForAction(), Tone.Warning)
            If session IsNot Nothing Then Await session.RefreshAsync()
        End If
    End Function

    ''' <summary>FMSWIN-1540: dormant read indicating whether the viewer on this PC holds any exchange entries.</summary>
    Friend Function HasSamePcViewerEntries() As Boolean
        If ReadHasSamePcViewerEntries IsNot Nothing Then Return ReadHasSamePcViewerEntries.Invoke()
        If IsFixture Then Return False
        Return ExchangeEntryStore.CreateDefault().Count() > 0
    End Function

    ''' <summary>FMSWIN-1540: removes all viewer exchange entries on this PC and notifies any running viewer silently.</summary>
    Friend Async Function SignOutSamePcViewerAsync(ct As CancellationToken) As Task(Of Boolean)
        If SignOutSamePcViewerAction IsNot Nothing Then
            Return Await SignOutSamePcViewerAction.Invoke(ct)
        End If
        If IsFixture Then Return False
        Dim removedAny As Boolean = False
        Try
            Dim entries As ExchangeEntryStore = ExchangeEntryStore.CreateDefault()
            Dim existing As List(Of ExchangeEntry) = entries.Load()
            For Each entry As ExchangeEntry In existing
                If entry Is Nothing Then Continue For
                If entries.Remove(entry.Id) Then removedAny = True
            Next
        Catch ex As Exception
            AppFileLogger.LogException("Manager sign-out same-PC viewer entries", ex)
        End Try
        Dim notified As Boolean = False
        Try
            notified = Await Task.Run(Function() PhoneCodeRelay.TrySendSilentToRunningViewer(ShareActivationPolicy.CircleSignOutCommand), ct).ConfigureAwait(False)
        Catch ex As OperationCanceledException
            Return removedAny
        Catch ex As Exception
            AppFileLogger.LogException("Manager sign-out same-PC viewer notify", ex)
        End Try
        Return removedAny OrElse notified
    End Function

    Friend Function SubscribeCircle(changed As Action) As IDisposable
        If changed Is Nothing OrElse IsFixture Then Return Nothing
        Dim current As ExchangeDeviceAgent = Agent()
        If current Is Nothing Then Return Nothing
        Dim handler As EventHandler = Sub(s, e) changed()
        AddHandler current.CircleStateChanged, handler
        Return New CircleSubDisposable(Sub() RemoveHandler current.CircleStateChanged, handler)
    End Function

    Friend Function SubscribeAccessMode(changed As Action) As IDisposable
        If changed Is Nothing Then Return Nothing
        Dim store As IExchangeAccessModeStore = AccessMode()
        If store Is Nothing Then Return Nothing
        Dim handler As EventHandler = Sub(s, e) changed()
        AddHandler store.Changed, handler
        Return New CircleSubDisposable(Sub() RemoveHandler store.Changed, handler)
    End Function

    ''' <summary>FMSWIN-1493: notifies Overview and My devices when personal offered-folder state changes.</summary>
    Friend Function SubscribeOfferedFolders(changed As Action) As IDisposable
        If changed Is Nothing OrElse OfferedFolders Is Nothing Then Return Nothing
        Dim model As PersonalOfferedManager = OfferedFolders
        Dim handler As EventHandler = Sub(s, e) changed()
        AddHandler model.Changed, handler
        Return New CircleSubDisposable(Sub() RemoveHandler model.Changed, handler)
    End Function

    Private NotInheritable Class CircleSubDisposable
        Implements IDisposable
        Private _undo As Action
        Friend Sub New(undo As Action)
            _undo = undo
        End Sub
        Public Sub Dispose() Implements IDisposable.Dispose
            Interlocked.Exchange(_undo, Nothing)?.Invoke()
        End Sub
    End Class

    Private NotInheritable Class FixtureAccessModeMemoryPort
        Implements IExchangeSettingsPort
        Private ReadOnly _values As New Dictionary(Of String, String)(StringComparer.Ordinal)
        Public Function GetValue(name As String) As String Implements IExchangeSettingsPort.GetValue
            Dim v As String = ""
            _values.TryGetValue(If(name, ""), v)
            Return If(v, "")
        End Function
        Public Sub SetValue(name As String, value As String) Implements IExchangeSettingsPort.SetValue
            _values(If(name, "")) = If(value, "")
        End Sub
        Public Sub DeleteValue(name As String) Implements IExchangeSettingsPort.DeleteValue
            _values.Remove(If(name, ""))
        End Sub
    End Class

    ''' <summary>The Google Drive page state (N-14), created on first read; building it creates no host.</summary>
    Friend ReadOnly Property Drive As DrivePageModel
        Get
            If _drive Is Nothing Then
                _drive = If(CreateDriveModel IsNot Nothing, CreateDriveModel.Invoke(), New DrivePageModel(AddressOf DriveHost))
            End If
            Return _drive
        End Get
    End Property

    ''' <summary>Subscribes the Google Drive page to the host's change notices on the page's dispatcher and lowers
    ''' the queue poller on close.</summary>
    Friend Function SubscribeDrive(changed As Action) As IDisposable
        If changed Is Nothing Then Return Nothing
        Dim dispatcher As System.Windows.Threading.Dispatcher = System.Windows.Threading.Dispatcher.CurrentDispatcher
        Dim post As Action = Sub() dispatcher.BeginInvoke(changed)
        Dim driveSub As IDisposable = Drive.Subscribe(post)
        Return New CallbackOnDispose(driveSub, Sub()
                                                   If Not IsFixture AndAlso DriveChannelHosts.IsCreated() Then
                                                       Drive.SetActive(False)
                                                   End If
                                               End Sub)
    End Function

    ''' <summary>Notifies the exchange device host that the Google Drive sign-in state changed.</summary>
    Friend Sub DriveSignInChanged()
        If NotifyDriveSignInChanged IsNot Nothing Then
            NotifyDriveSignInChanged.Invoke()
        ElseIf Not IsFixture Then
            ExchangeDeviceHost.DriveSignInChanged()
        End If
    End Sub

    ''' <summary>Opens the Google Drive context help section in the current UI language.</summary>
    Friend Sub OpenDriveHelp(helpId As String)
        If OpenDriveHelpAction IsNot Nothing Then
            OpenDriveHelpAction.Invoke(helpId)
        Else
            ContextHelp.Open(helpId, Localization.CurrentCode)
        End If
    End Sub

    Private Function DriveHost() As DriveChannelHost
        Return If(ReadDriveHost IsNot Nothing, ReadDriveHost.Invoke(), DriveChannelHosts.Current())
    End Function

    Private Sub RehookAccount(current As ExchangeDeviceAgent)
        Dim open As AccountSubscription()
        SyncLock _accountGate
            If _accountSubscriptions.Count = 0 Then Return
            open = _accountSubscriptions.ToArray()
        End SyncLock
        For Each subscription As AccountSubscription In open
            subscription.Hook(current)
        Next
    End Sub

    Private Sub ReleaseAccount(subscription As AccountSubscription)
        SyncLock _accountGate
            _accountSubscriptions.Remove(subscription)
        End SyncLock
    End Sub

    Private NotInheritable Class AccountSubscription
        Implements IDisposable

        Private ReadOnly _owner As ManagerPageContext
        Private ReadOnly _notify As Action
        Private ReadOnly _gate As New Object()
        Private _agent As ExchangeDeviceAgent
        Private _disposed As Boolean

        Friend Sub New(owner As ManagerPageContext, notify As Action)
            _owner = owner
            _notify = notify
        End Sub

        ''' <summary>Moves the handlers to <paramref name="agent"/> when it is not the agent already hooked.</summary>
        Friend Sub Hook(agent As ExchangeDeviceAgent)
            SyncLock _gate
                If _disposed OrElse Object.ReferenceEquals(agent, _agent) Then Return
                UnhookLocked()
                _agent = agent
                If agent IsNot Nothing Then
                    AddHandler agent.StatusChanged, AddressOf OnAgentChanged
                    AddHandler agent.DirectoryChanged, AddressOf OnAgentChanged
                End If
            End SyncLock
        End Sub

        Private Sub UnhookLocked()
            If _agent Is Nothing Then Return
            RemoveHandler _agent.StatusChanged, AddressOf OnAgentChanged
            RemoveHandler _agent.DirectoryChanged, AddressOf OnAgentChanged
            _agent = Nothing
        End Sub

        Private Sub OnAgentChanged(sender As Object, e As EventArgs)
            If Volatile.Read(_disposed) Then Return
            _notify.Invoke()
        End Sub

        Public Sub Dispose() Implements IDisposable.Dispose
            SyncLock _gate
                If _disposed Then Return
                Volatile.Write(_disposed, True)
                UnhookLocked()
            End SyncLock
            _owner.ReleaseAccount(Me)
        End Sub
    End Class

    Private NotInheritable Class CombinedSubscription
        Implements IDisposable

        Private ReadOnly _first As IDisposable
        Private ReadOnly _second As IDisposable

        Friend Sub New(first As IDisposable, second As IDisposable)
            _first = first
            _second = second
        End Sub

        Public Sub Dispose() Implements IDisposable.Dispose
            _first?.Dispose()
            _second?.Dispose()
        End Sub
    End Class

    Private NotInheritable Class CallbackOnDispose
        Implements IDisposable

        Private _inner As IDisposable
        Private _onDispose As Action

        Friend Sub New(inner As IDisposable, onDispose As Action)
            _inner = inner
            _onDispose = onDispose
        End Sub

        Public Sub Dispose() Implements IDisposable.Dispose
            Interlocked.Exchange(_inner, Nothing)?.Dispose()
            Interlocked.Exchange(_onDispose, Nothing)?.Invoke()
        End Sub
    End Class
#End Region
End Class

''' <summary>The words and the tone of the folders page's state row.</summary>
Friend Structure FolderLine
    Friend Sub New(text As String, tone As Tone)
        Me.Text = text
        Me.Tone = tone
    End Sub

    Friend ReadOnly Property Text As String
    Friend ReadOnly Property Tone As Tone
End Structure

''' <summary>What the folders page knows between two loads and how it reaches the machine. The program has one for
''' the process (<see cref="Live"/>); a fixture brings its own, with delegates over fixture data. Every delegate may
''' be Nothing: the step it stands for is then not taken.</summary>
Friend NotInheritable Class FolderPageSource

    ' --- the last reading ----------------------------------------------------

    Friend Property Rows As IReadOnlyList(Of FolderRow) = Array.Empty(Of FolderRow)()
    ''' <summary>False until the worker was asked once.</summary>
    Friend Property StatusRead As Boolean
    ''' <summary>The worker's status (Nothing = not asked yet, or no usable answer).</summary>
    Friend Property Status As WorkerStatus
    ''' <summary>Why there is no status ("" = the general sentence).</summary>
    Friend Property Failure As String = ""
    ''' <summary>The port check of a running server.</summary>
    Friend Property Verdict As PortVerdict = PortVerdict.NotChecked
    ''' <summary>The worker's own port problem ("" = none).</summary>
    Friend Property PortProblem As String = ""
    Friend Property ServiceHost As Boolean
    ''' <summary>The host paths of rows whose folder was not found.</summary>
    Friend Property Missing As ICollection(Of String)
    ''' <summary>A folder step is under way.</summary>
    Friend Property Busy As Boolean

    ' --- how it reaches the machine ------------------------------------------

    ''' <summary>Takes a new reading into the members above and answers the rows; Nothing = the rows stay.</summary>
    Friend Property Reload As Func(Of CancellationToken, Task(Of IReadOnlyList(Of FolderRow)))
    Friend Property Commands As FolderCommands
    Friend Property Toggle As Func(Of Task(Of ServeOutcome))
    Friend Property StoredParams As Func(Of String, ShareRootParams)
    Friend Property OpenFolder As Action(Of String)
    ''' <summary>Grants the service access to one folder through the kit D1s; answers the line to show ("" = nothing to say).</summary>
    Friend Property GrantAccess As Func(Of FolderRow, IPageSession, Task(Of String))
    ''' <summary>Once-per-process served-folder grant offer (slice 11-H); answers the line to show.</summary>
    Friend Property OfferGrant As Func(Of IReadOnlyList(Of FolderRow), IPageSession, Task(Of String))
    Friend Property Subscribe As Func(Of Action, IDisposable)

    Friend Async Function Load(ct As CancellationToken) As Task(Of IReadOnlyList(Of FolderRow))
        If Reload IsNot Nothing Then
            Rows = Await Reload.Invoke(ct)
            StatusRead = True
        End If
        Return Rows
    End Function

    ''' <summary>The row of a list key (the host path, case ignored); Nothing = none.</summary>
    Friend Function Row(key As String) As FolderRow
        Return Rows.FirstOrDefault(Function(r) String.Equals(r.HostPath, key, StringComparison.OrdinalIgnoreCase))
    End Function

    Friend ReadOnly Property AnyServed As Boolean
        Get
            Return Rows.Any(Function(r) r.Served)
        End Get
    End Property

    Friend ReadOnly Property ServedCount As Integer
        Get
            Return Rows.Where(Function(r) r.Served).Count()
        End Get
    End Property

    ''' <summary>True when the folder is already in the list, served or not.</summary>
    Friend Function Contains(path As String) As Boolean
        Dim folder As String = Normalize(path)
        Return folder.Length > 0 AndAlso
               Rows.Any(Function(r) String.Equals(Normalize(r.HostPath), folder, StringComparison.OrdinalIgnoreCase))
    End Function

    ''' <summary>The row's folder was there at the last reading.</summary>
    Friend Function FolderFound(key As String) As Boolean
        Dim found As FolderRow = Row(key)
        If found Is Nothing Then Return False
        Return Missing Is Nothing OrElse Not Missing.Contains(found.HostPath)
    End Function

    ''' <summary>A typed or picked path as the list keeps it: no blanks, quotes or closing backslash (a drive root
    ''' keeps its own).</summary>
    Friend Shared Function Normalize(path As String) As String
        Dim text As String = If(path, "").Trim().Trim(""""c).Trim()
        If text.Length > 3 Then text = text.TrimEnd("\"c)
        Return text
    End Function

    ''' <summary>Takes the status a folder step ended with.</summary>
    Friend Sub Note(outcome As ServeOutcome)
        If outcome?.Status Is Nothing Then Return
        Status = outcome.Status
        StatusRead = True
    End Sub

    ''' <summary>Everything the head rows say, as one value to compare two readings by.</summary>
    Friend Function HeadSignature() As String
        Dim status As WorkerStatus = Me.Status
        Return String.Join("|", StatusRead, status IsNot Nothing, status IsNot Nothing AndAlso status.Running,
                           If(status Is Nothing, 0, status.ListenPort), CInt(Verdict), Failure, PortProblem,
                           Rows.Where(Function(r) r.Served).Count())
    End Function

    ' --- the program's source --------------------------------------------------

    Friend Shared Function Live() As FolderPageSource
        Dim source As New FolderPageSource With {
            .Commands = New FolderCommands(AddressOf AskAccessAsync),
            .Toggle = Function() ShareServing.Current.ToggleAsync(AddressOf AskAccessAsync),
            .StoredParams = AddressOf ShareRootParamsStore.GetFor,
            .OpenFolder = AddressOf ShowInExplorer,
            .GrantAccess = AddressOf GrantRootAsync,
            .OfferGrant = AddressOf OfferServedGrantAsync,
            .Subscribe = AddressOf SubscribeLive}
        source.Reload = Function(ct) ReadLiveAsync(source, ct)
        Return source
    End Function

    Private Shared Function AskAccessAsync(question As FolderAccessQuestion) As Task(Of Boolean)
        Return FolderAccessDialogs.AskerFor(ManagerPageContext.LiveSession).Invoke(question)
    End Function

    Private Shared Async Function ReadLiveAsync(source As FolderPageSource,
                                                ct As CancellationToken) As Task(Of IReadOnlyList(Of FolderRow))
        Dim status As WorkerStatus
        If source.StatusRead Then
            status = Await ShareController.GetStatusAsync()
        Else
            ' The first reading starts the worker and matches what it enforces, as the old window did on entry.
            status = Await ShareController.EnsureRunningReconciledAsync()
        End If
        ct.ThrowIfCancellationRequested()
        Dim serviceHost As Boolean = Await Task.Run(Function() ServerFeatures.IsSystemServiceHost(), ct)
        Dim failure As String = ""
        Dim problem As String = ""
        Dim verdict As PortVerdict = PortVerdict.NotChecked
        If status Is Nothing Then
            failure = Await Task.Run(Function() UnreachableText(serviceHost), ct)
        Else
            ' The folder commands build the served list from this status; a step under way brings its own.
            If Not source.Busy Then ShareServing.Current.LastStatus = status
            ManagerSnapshotService.Instance.NoteWorkerStatus(status)
            verdict = Await Task.Run(Function() VerdictOf(status), ct)
            problem = Await Task.Run(Function() ShareController.PortWarning(status), ct)
        End If
        ct.ThrowIfCancellationRequested()
        Dim rows As IReadOnlyList(Of FolderRow) = Await New FolderListSource(Function() status?.Roots).Load(ct)
        Dim missing As ICollection(Of String) = Await Task.Run(Function() MissingAmong(rows), ct)
        source.Status = status
        source.ServiceHost = serviceHost
        source.Failure = failure
        source.PortProblem = problem
        source.Verdict = verdict
        source.Missing = missing
        Return rows
    End Function

    Private Shared Function UnreachableText(serviceHost As Boolean) As String
        Dim refusal As String = ShareController.RefusalMessage()
        If refusal.Length > 0 Then Return refusal
        If serviceHost Then Return HostingText.ServiceStateLine(ServiceControl.QueryState())
        Return ""
    End Function

    Private Shared Function VerdictOf(status As WorkerStatus) As PortVerdict
        If Not status.Running Then Return PortVerdict.NotChecked
        Dim verdict As PortVerdict = SharePortCheck.VerdictFor(status.ListenPort)
        If verdict <> PortVerdict.NotChecked Then Return verdict
        SharePortCheck.Run(status.ListenPort)
        Return SharePortCheck.VerdictFor(status.ListenPort)
    End Function

    Private Shared Function MissingAmong(rows As IReadOnlyList(Of FolderRow)) As ICollection(Of String)
        Dim result As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        For Each r As FolderRow In rows
            If Not IO.Directory.Exists(r.HostPath) Then result.Add(r.HostPath)
        Next
        Return result
    End Function

    Private Shared Sub ShowInExplorer(path As String)
        Try
            System.Diagnostics.Process.Start(New ProcessStartInfo("explorer.exe", $"""{path}""") With {.UseShellExecute = True})
        Catch ex As Exception
            Trace.WriteLine("Explorer did not start: " & ex.GetType().Name)
        End Try
    End Sub

    Private Shared Async Function GrantRootAsync(row As FolderRow, session As IPageSession) As Task(Of String)
        Dim line As String = ""
        Dim preflight As New FolderAccessPreflight(Sub(text) line = text, Nothing)
        Dim folder As New ShareFolder With {.hostPath = row.HostPath,
                                            .readOnly = Not ShareRootParamsStore.GetFor(row.HostPath).IsWritable()}
        Await preflight.EnsureServiceAccessAsync(New List(Of ShareFolder) From {folder}, FolderAccessDialogs.AskerFor(session))
        Return If(String.Equals(line, HostingText.GrantWorkingHint(), StringComparison.Ordinal), "", line)
    End Function

    Private Shared Async Function OfferServedGrantAsync(rows As IReadOnlyList(Of FolderRow),
                                                        session As IPageSession) As Task(Of String)
        If rows Is Nothing OrElse rows.Count = 0 OrElse session Is Nothing Then Return ""
        Dim blocked As Integer = rows.Where(Function(r) r.Served AndAlso r.ServiceBlocked).Count()
        If blocked = 0 Then Return ""
        Dim served As List(Of ShareFolder) = rows.Where(Function(r) r.Served).
            Select(Function(r) New ShareFolder With {
                .hostPath = r.HostPath,
                .readOnly = Not ShareRootParamsStore.GetFor(r.HostPath).IsWritable()}).ToList()
        Dim line As String = ""
        Dim preflight As New FolderAccessPreflight(Sub(text) line = text, Nothing)
        Await preflight.OfferGrantForServedFoldersAsync(served, blocked, FolderAccessDialogs.AskerFor(session))
        Return If(String.Equals(line, HostingText.GrantWorkingHint(), StringComparison.Ordinal), "", line)
    End Function

    Private Shared Function SubscribeLive(changed As Action) As IDisposable
        Return ManagerSnapshotService.Instance.Subscribe(changed)
    End Function

End Class
