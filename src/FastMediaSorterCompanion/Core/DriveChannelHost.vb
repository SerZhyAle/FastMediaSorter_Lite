Option Strict On

Imports System.Collections.Generic
Imports System.IO
Imports System.Net.Http
Imports System.Threading

''' <summary>Where the Google Drive channel stands, for the sign-in page's one state line.</summary>
Friend Enum DriveChannelState
    ''' <summary>This build has no OAuth client (no id/secret): the channel is absent and the page says so calmly.</summary>
    NotConfigured
    ''' <summary>No stored sign-in, or Google no longer honours the stored one.</summary>
    SignedOut
    ''' <summary>The browser consent is open and the host waits for it.</summary>
    SigningIn
    ''' <summary>A sign-in is stored; the last round (if any) reached Drive.</summary>
    SignedIn
    ''' <summary>Signed in, but the last round failed in a way that may pass (network, a limit): see <see cref="DriveChannelHost.LastFailure"/>.</summary>
    Unavailable
    ''' <summary>The sign-out is running: records deleted, token revoked, file removed.</summary>
    SigningOut
End Enum

''' <summary>
''' The Share Manager's one owner of the Google Drive channel (specification 203 section 5.9, ticket T-UI-1): it holds the single
''' <see cref="ExchangeDriveService"/> of the process, runs the sign-in and the sign-out, and tells the page what it needs to
''' say - a state, the last failure kind, the last outcome. It produces no user text (<see cref="DriveChannelText"/> does).
'''
''' Rules held here:
'''   * Nothing touches the network or the disk because a page was opened or the application started: the service is built
'''     only when a sign-in is stored (<see cref="StartIfSignedIn"/>) or when the person signs in; with no stored token the
'''     poller never starts. The token store, the id file and the HTTP client are only constructed - none of them creates a
'''     file or a request by itself.
'''   * The device id is resolved (and, on a PC with none, created) only on an explicit sign-in or with a stored sign-in
'''     (<see cref="DriveDeviceId"/>): one id, the remote-server account's when there is one.
'''   * Without an OAuth client the state is <see cref="DriveChannelState.NotConfigured"/> and nothing else breaks; the client
'''     id and secret are never read into a message, a log line or a field this class exposes.
'''   * Events arrive on whatever thread raised them (a poller thread, the sign-in's continuation): the page marshals.
'''   * No exception text leaves this class: failures are kinds (<see cref="ExchangeDriveFailure"/>, <see cref="ExchangeDriveSignInOutcome"/>).
''' </summary>
Friend NotInheritable Class DriveChannelHost
    Implements IDisposable

    Private ReadOnly _http As HttpClient
    Private ReadOnly _store As ExchangeDriveTokenStore
    Private ReadOnly _config As ExchangeDriveClientConfig
    Private ReadOnly _ids As DriveDeviceId
    Private ReadOnly _deviceName As String
    Private ReadOnly _openBrowser As Func(Of String, Boolean)
    Private ReadOnly _landing As Func(Of String)
    Private ReadOnly _createService As Func(Of String, String, ExchangeDriveService)
    Private ReadOnly _createPublisher As Func(Of ExchangeDriveService, String, IDriveChannelPublisher)
    Private ReadOnly _createProducer As Func(Of ExchangeDriveService, IDriveChannelPublisher, DriveRequestProducer)
    ''' <summary>FMSWIN-0625 P4: builds the target half of the Drive command carrier for a service (DEVICE-EXCHANGE 1.30 items HH to HJ).
    ''' Nothing: no command of the queue is answered (the packets stay for their expiry).</summary>
    Private ReadOnly _createCommandTarget As Func(Of ExchangeDriveService, String, ExchangeDriveCommandTargetHost)
    ''' <summary>FMSWIN-0625 P6: builds the CONTROLLER half of the Drive command carrier for a service (REMOTE-CONTROL 0.11 rule 23,
    ''' the Share Manager's own asks to other devices over the packet queue). Nothing: no ask is carried over Drive (the runtime's
    ''' ask then ends in the controller's own timeout verdict).</summary>
    Private ReadOnly _createCommandController As Func(Of ExchangeDriveService, String, ExchangeDriveCommandController)
    Private ReadOnly _onSignedOut As Action
    Private ReadOnly _lock As New Object()

    Private _service As ExchangeDriveService
    Private _publisher As IDriveChannelPublisher
    Private _producer As DriveRequestProducer
    Private _commandTarget As ExchangeDriveCommandTargetHost
    ''' <summary>FMSWIN-0625 P6: the controller half of the Drive command carrier of the running service, and the C1 facts of its
    ''' last Drive directory (item HI). Guarded by <c>_lock</c>.</summary>
    Private _commandController As ExchangeDriveCommandController
    Private _commandFacts As IReadOnlyList(Of RemoteControlTargetFact)
    Private _deviceId As String = ""
    Private _resolvedDeviceName As String = ""
    Private _signingIn As Boolean
    Private _signingOut As Boolean
    Private _disposed As Boolean
    Private ReadOnly _oneActionGate As New Object()
    Private _consent As CancellationTokenSource
    Private _cancelRequested As Boolean
    Private _outcome As ExchangeDriveSignInOutcome?
    Private _outcomeCancelled As Boolean
    Private _signOutResult As ExchangeDriveSignOutResult
    Private _queueView As DriveQueueView
    ''' <summary>Folders deleted from the queue that a round in flight may still list: gone from the first round that does not.</summary>
    Private ReadOnly _deletedPackets As New HashSet(Of String)(StringComparer.Ordinal)

    ''' <summary>Raised when the state, the failure, the outcome or the device id changed. May be raised on any thread.</summary>
    Public Event Changed As EventHandler

    ''' <param name="http">The shared client of the channel.</param>
    ''' <param name="store">The DPAPI token store.</param>
    ''' <param name="config">The OAuth client (environment first, then the build's metadata).</param>
    ''' <param name="ids">The device id of this PC.</param>
    ''' <param name="deviceName">The name other devices see (the machine name).</param>
    ''' <param name="openBrowser">Opens the consent URL in the system browser; False when it could not.</param>
    ''' <param name="landing">The page the browser shows after the redirect.</param>
    ''' <param name="createService">Builds the service for an id and a name. Nothing: <see cref="ExchangeDriveService.Create"/> on the real stack.</param>
    ''' <param name="createPublisher">Builds what lists this PC's device and folders on Drive while the service runs (203 section 5.11).
    ''' Nothing: nothing is listed (a test of the sign-in alone).</param>
    ''' <param name="createProducer">Builds what answers the REQUEST packets for the listed folders (ticket 269 P3.1). Nothing, or
    ''' no publisher: no request is answered.</param>
    ''' <param name="createCommandTarget">FMSWIN-0625: builds what answers the COMMAND_REQUEST packets of the queue through the account's
    ''' command target. Nothing: no remote command over Drive is answered.</param>
    Public Sub New(http As HttpClient, store As ExchangeDriveTokenStore, config As ExchangeDriveClientConfig, ids As DriveDeviceId, deviceName As String,
                   openBrowser As Func(Of String, Boolean), landing As Func(Of String),
                   Optional createService As Func(Of String, String, ExchangeDriveService) = Nothing,
                   Optional createPublisher As Func(Of ExchangeDriveService, String, IDriveChannelPublisher) = Nothing,
                   Optional createProducer As Func(Of ExchangeDriveService, IDriveChannelPublisher, DriveRequestProducer) = Nothing,
                   Optional createCommandTarget As Func(Of ExchangeDriveService, String, ExchangeDriveCommandTargetHost) = Nothing,
                   Optional createCommandController As Func(Of ExchangeDriveService, String, ExchangeDriveCommandController) = Nothing,
                   Optional onSignedOut As Action = Nothing)
        If http Is Nothing Then Throw New ArgumentNullException(NameOf(http))
        If store Is Nothing Then Throw New ArgumentNullException(NameOf(store))
        If config Is Nothing Then Throw New ArgumentNullException(NameOf(config))
        If ids Is Nothing Then Throw New ArgumentNullException(NameOf(ids))
        _http = http
        _store = store
        _config = config
        _ids = ids
        _deviceName = If(deviceName, "")
        _openBrowser = If(openBrowser, Function(url As String) False)
        _landing = If(landing, Function() "")
        _createService = If(createService, Function(id As String, name As String) ExchangeDriveService.Create(_http, _store, _config, id, name))
        _createPublisher = createPublisher
        _createProducer = createProducer
        _createCommandTarget = createCommandTarget
        _createCommandController = createCommandController
        _onSignedOut = onSignedOut
    End Sub

    ''' <summary>The channel on the real stack: the shared HTTP client, the per-user token folder, the build's OAuth client, the
    ''' machine name and the system browser. FMSWIN-0625: the Drive command carrier's target half is wired here - the account agent's
    ''' command target (lazily, at packet time), the process's key store and sealed-trust store, the machine's own key.</summary>
    Public Shared Function CreateDefault() As DriveChannelHost
        Dim defaultName As String = ExchangeDeviceAgent.DefaultDeviceName(Environment.MachineName)
        Return New DriveChannelHost(ExchangeDriveClient.CreateHttpClient(), ExchangeDriveTokenStore.CreateDefault(), ExchangeDriveClientConfig.Resolve(),
                                    DriveDeviceId.CreateDefault(), defaultName,
                                    Function(url As String) NetworkInfo.OpenInBrowser(url), Function() DriveChannelText.LandingPage(),
                                    Nothing, Function(service As ExchangeDriveService, id As String) DriveChannelPublisher.CreateFor(service, id, defaultName),
                                    Function(service As ExchangeDriveService, publisher As IDriveChannelPublisher) New DriveRequestProducer(service.Packets, AddressOf publisher.ServedRoot),
                                    Function(service As ExchangeDriveService, id As String) New ExchangeDriveCommandTargetHost(
                                        service.Packets, id,
                                        Function() CommandKeyStore().TryLoad(id),
                                        AddressOf CommandTrustStore,
                                        AddressOf CommandHandle,
                                        Sub(line As String) AppFileLogger.WriteLine(line)),
                                    Function(service As ExchangeDriveService, id As String) New ExchangeDriveCommandController(
                                        service.Packets, id,
                                        Function() CommandKeyStore().TryLoad(id),
                                        AddressOf CommandTrustStore,
                                        Sub(line As String) AppFileLogger.WriteLine(line)),
                                    AddressOf ForgetDriveCommandStateDefault)
    End Function

    Private Shared Sub ForgetDriveCommandStateDefault()
        Dim agent As ExchangeDeviceAgent = ExchangeDeviceHost.Current
        If agent IsNot Nothing Then
            agent.ForgetDriveCommandState()
            Return
        End If
        Dim folder As String = ExchangeCredentialStore.DefaultDirectory()
        Try
            Dim store As New ExchangeCommandSettingsStore(folder)
            If File.Exists(store.FilePath) Then
                Dim remaining As RemoteControlSettings = store.Load().WithoutEntry(ExchangeDeviceAgent.DriveCommandEntryId)
                If remaining.HasAnyPersistedData() Then
                    store.Save(remaining)
                Else
                    File.Delete(store.FilePath)
                End If
            End If
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
        End Try
        Try
            Dim ringPath As String = Path.Combine(folder, ExchangeCommandFiles.DriveRingFileName)
            If File.Exists(ringPath) Then File.Delete(ringPath)
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
        End Try
    End Sub

    ' ------------------------------------------------------------------------------------------ FMSWIN-0625: the Drive command carrier's target half

    ''' <summary>The process's ONE device key store - the account agent's own (the same store the enrollment uses, so the key files have
    ''' one creator), or a fresh store over the same folder when no agent was started (the gate shut): nothing competes with it.</summary>
    Friend Shared Function CommandKeyStore() As IExchangeDeviceKeyStore
        Dim agent As ExchangeDeviceAgent = ExchangeDeviceHost.Current
        If agent IsNot Nothing Then Return agent.CommandDeviceKeys()
        Return New ExchangeDeviceKeyStore(ExchangeCredentialStore.DefaultDirectory(), Nothing)
    End Function

    ''' <summary>The process's ONE store of first-seen keys (spec 234 item DG) - the account agent's own, so a key kept over the exchange
    ''' server is the key trusted over Drive and back; or a fresh store over the same folder when no agent was started.</summary>
    Friend Shared Function CommandTrustStore() As IExchangeSealedTrustStore
        Dim agent As ExchangeDeviceAgent = ExchangeDeviceHost.Current
        If agent IsNot Nothing Then Return agent.CommandSealedTrust()
        Return New ExchangeSealedTrustStore(ExchangeCredentialStore.DefaultDirectory())
    End Function

    ''' <summary>One COMMAND_REQUEST of the Drive queue, handed to the account agent's command target (the judge, the ring, the consent and
    ''' the sealed answer are the target's; the channel is the Drive way out). With no agent, or one wired to no verb runner, nothing answers
    ''' and the packet stays for its expiry - exactly what a target that cannot run anything should say.</summary>
    Friend Shared Async Function CommandHandle(channel As ExchangeDriveCommandChannel, message As ExchangeEnvelope, ct As CancellationToken) As Task
        Dim agent As ExchangeDeviceAgent = ExchangeDeviceHost.Current
        If agent Is Nothing OrElse Not agent.TakesRemoteCommands() Then Return
        Await agent.HandleDriveCommandRequestAsync(channel, message, ct).ConfigureAwait(False)
    End Function

    ' ------------------------------------------------------------------------------------------ reading

    ''' <summary>False in a build with no OAuth client; the page then disables "Sign in" and says why.</summary>
    Public ReadOnly Property IsConfigured As Boolean
        Get
            Return _config.IsConfigured
        End Get
    End Property

    Public ReadOnly Property State As DriveChannelState
        Get
            Dim service As ExchangeDriveService
            SyncLock _lock
                If _signingOut Then Return DriveChannelState.SigningOut
                If _signingIn Then Return DriveChannelState.SigningIn
                service = _service
            End SyncLock
            If Not _config.IsConfigured Then Return DriveChannelState.NotConfigured
            If service Is Nothing Then Return If(HasStoredSignIn(), DriveChannelState.SignedIn, DriveChannelState.SignedOut)
            Select Case service.State
                Case ExchangeDriveServiceState.SignedOut : Return DriveChannelState.SignedOut
                Case ExchangeDriveServiceState.Unavailable : Return DriveChannelState.Unavailable
                Case Else : Return DriveChannelState.SignedIn
            End Select
        End Get
    End Property

    ''' <summary>The kind of the last failed round (None after a good one). <see cref="ExchangeDriveFailure.SignedOut"/> in the
    ''' <see cref="DriveChannelState.SignedOut"/> state means the sign-in was lost (revoked or expired), not "never signed in".</summary>
    Public ReadOnly Property LastFailure As ExchangeDriveFailure
        Get
            Dim service As ExchangeDriveService
            SyncLock _lock
                service = _service
            End SyncLock
            Return If(service Is Nothing, ExchangeDriveFailure.None, service.LastFailure)
        End Get
    End Property

    ''' <summary>True once a Drive round has answered for the running service (specification L0308 section 2.5). A stored sign-in
    ''' alone proves nothing: until a round answers, the page says the connection is being checked, not that it works.</summary>
    Public ReadOnly Property HasReachedDrive As Boolean
        Get
            Dim service As ExchangeDriveService
            SyncLock _lock
                service = _service
            End SyncLock
            Return service IsNot Nothing AndAlso service.Latest IsNot Nothing
        End Get
    End Property

    ''' <summary>How the last sign-in attempt of this session ended, or Nothing before any.</summary>
    Public ReadOnly Property LastOutcome As ExchangeDriveSignInOutcome?
        Get
            SyncLock _lock
                Return _outcome
            End SyncLock
        End Get
    End Property

    ''' <summary>True when the last attempt ended because the person cancelled it (the wait itself reports a time-out).</summary>
    Public ReadOnly Property LastOutcomeWasCancelled As Boolean
        Get
            SyncLock _lock
                Return _outcomeCancelled
            End SyncLock
        End Get
    End Property

    ''' <summary>What the last sign-out removed and confirmed, or Nothing.</summary>
    Public ReadOnly Property LastSignOut As ExchangeDriveSignOutResult
        Get
            SyncLock _lock
                Return _signOutResult
            End SyncLock
        End Get
    End Property

    ''' <summary>The device id in use, or "" until a sign-in resolved one (this property reads and creates nothing).</summary>
    Public ReadOnly Property DeviceId As String
        Get
            SyncLock _lock
                Return _deviceId
            End SyncLock
        End Get
    End Property

    Public ReadOnly Property DeviceName As String
        Get
            SyncLock _lock
                If _resolvedDeviceName.Length > 0 Then Return _resolvedDeviceName
            End SyncLock
            Return _deviceName
        End Get
    End Property

    ''' <summary>The service, or Nothing before a sign-in is stored. The queue and the consumers of 228-231 read it from here.</summary>
    Public ReadOnly Property Service As ExchangeDriveService
        Get
            SyncLock _lock
                Return _service
            End SyncLock
        End Get
    End Property

    ''' <summary>What the account's other devices list on Drive as of the last good round (this PC's own records are not in it), or an
    ''' empty snapshot: not signed in, or no round has answered yet. A pure read.</summary>
    Public ReadOnly Property ListedDirectory As ExchangeDirectorySnapshot
        Get
            Dim service As ExchangeDriveService
            SyncLock _lock
                service = _service
            End SyncLock
            Dim latest As ExchangeDriveUpdate = If(service Is Nothing, Nothing, service.Latest)
            If latest Is Nothing OrElse latest.Snapshot Is Nothing Then Return ExchangeDirectorySnapshot.Empty
            Return latest.Snapshot.Snapshot
        End Get
    End Property

    ''' <summary>The queue as of the last good round, less what this program deleted since (item CS), or Nothing: not signed in, or no
    ''' round has answered yet. A pure read: the poller's thread built it.</summary>
    Public ReadOnly Property QueueView As DriveQueueView
        Get
            SyncLock _lock
                Return _queueView
            End SyncLock
        End Get
    End Property

    ''' <summary>FMSWIN-0625 P6 (REMOTE-CONTROL 0.11 rule 23, WINDOW.md C2): the CONTROLLER half of the Drive command carrier of the
    ''' running service - the carrier the Share Manager's External control window sends its own asks through when no exchange server
    ''' reaches the device. Nothing while no service polls (signed out, or the gate shut): an ask then ends in the controller's own
    ''' timeout verdict, the outcome not proven.</summary>
    Public ReadOnly Property CommandCarrier As IRemoteCommandCarrier
        Get
            SyncLock _lock
                Return _commandController
            End SyncLock
        End Get
    End Property

    ''' <summary>FMSWIN-0625 P6 (WINDOW.md C1, DEVICE-EXCHANGE 1.30 item HI): the C1 facts of the last Drive directory the polling
    ''' service read - every device record of the account's Drive folder, this PC's own included for the caller to exclude. Nothing
    ''' until the first update of a polling service arrived; a pure read.</summary>
    Public ReadOnly Property CommandFacts As IReadOnlyList(Of RemoteControlTargetFact)
        Get
            SyncLock _lock
                Return _commandFacts
            End SyncLock
        End Get
    End Property

    ''' <summary>The person deleted a packet from the queue screen (item CS). What went wrong, or None; a packet already gone is None.
    ''' Throws <see cref="OperationCanceledException"/> when <paramref name="cancellation"/> ends it.</summary>
    Public Async Function DeleteQueuedPacketAsync(packet As ExchangeDrivePacket, cancellation As CancellationToken) As Task(Of ExchangeDriveFailure)
        If packet Is Nothing Then Throw New ArgumentNullException(NameOf(packet))
        Dim service As ExchangeDriveService
        SyncLock _lock
            service = _service
        End SyncLock
        If service Is Nothing Then Return ExchangeDriveFailure.SignedOut
        Try
            Await service.Packets.DeletePacketAsync(packet, cancellation).ConfigureAwait(False)
        Catch ex As ExchangeDriveException
            Return ex.Failure
        End Try
        SyncLock _lock
            _deletedPackets.Add(packet.FolderId)
            If _queueView IsNot Nothing Then
                _queueView = New DriveQueueView(_queueView.Rows.Where(Function(r) Not String.Equals(r.Packet.FolderId, packet.FolderId, StringComparison.Ordinal)).ToList(),
                                                _queueView.InProgress, _queueView.Unreadable)
            End If
        End SyncLock
        service.PollSoon()
        RaiseChanged()
        Return ExchangeDriveFailure.None
    End Function

    Private Sub RememberQueue(service As ExchangeDriveService, update As ExchangeDriveUpdate)
        If service Is Nothing OrElse update Is Nothing OrElse update.Poll Is Nothing Then Return
        Dim packets As List(Of ExchangeDrivePacket)
        SyncLock _lock
            If Not Object.ReferenceEquals(service, _service) Then Return
            _deletedPackets.IntersectWith(update.Poll.Packets.Select(Function(p) p.FolderId))
            packets = update.Poll.Packets.Where(Function(p) Not _deletedPackets.Contains(p.FolderId)).ToList()
        End SyncLock
        ' outside the lock: the handled set may read its file on the first call
        Dim view As DriveQueueView = DriveQueueScreen.Build(packets, update.Poll.InProgress, update.Poll.Skipped, AddressOf service.Packets.WasTaken)
        SyncLock _lock
            If Object.ReferenceEquals(service, _service) Then _queueView = view
        End SyncLock
    End Sub

    Private Function HasStoredSignIn() As Boolean
        If Not _config.IsConfigured Then Return False
        Dim token As String = ""
        Return _store.TryLoad(_config.ClientId, token)
    End Function

    ' ------------------------------------------------------------------------------------------ starting

    ''' <summary>The application's start: with a stored sign-in the service is built and the poller started; without one it does
    ''' nothing at all (no request, no file). A second call changes nothing.</summary>
    Public Sub StartIfSignedIn()
        SyncLock _lock
            If _disposed OrElse _service IsNot Nothing OrElse _signingIn OrElse _signingOut Then Return
        End SyncLock
        If Not HasStoredSignIn() Then Return
        Try
            Dim id As String = _ids.Resolve()
            If id.Length = 0 Then Return
            BuildService(id, True)
        Catch ex As Exception When Not IsFatal(ex)
            ' the application's start must never fail because of the Drive channel: the page then shows the stored sign-in as it is
            Return
        End Try
        RaiseChanged()
    End Sub

    ''' <summary>The service for one clipboard action: the one that runs, else - in a process that never started the channel, a desktop
    ''' shortcut's run - one built and NOT started: no poller, nothing listed, no request answered. Nothing without a usable stored
    ''' sign-in, or while a sign-in or a sign-out runs.</summary>
    Public Function ServiceForOneAction() As ExchangeDriveService
        SyncLock _oneActionGate
            SyncLock _lock
                If _disposed OrElse _signingIn OrElse _signingOut Then Return Nothing
                If _service IsNot Nothing Then Return _service
            End SyncLock
            If Not HasStoredSignIn() Then Return Nothing
            Try
                Dim id As String = _ids.Resolve()
                If id.Length = 0 Then Return Nothing
                BuildService(id, False)
            Catch ex As Exception When Not IsFatal(ex)
                Return Nothing
            End Try
            Return Service
        End SyncLock
    End Function

    ''' <summary>A screen that waits for something raises the poller to its 10 s rhythm; a no-op while there is no service.</summary>
    Public Sub SetActive(active As Boolean)
        Dim service As ExchangeDriveService
        SyncLock _lock
            service = _service
        End SyncLock
        If service IsNot Nothing Then service.SetActive(active)
    End Sub

    Private Sub BuildService(id As String, start As Boolean)
        Dim fresh As ExchangeDriveService = _createService(id, _deviceName)
        ' only a service that polls lists this PC; the sign-out path builds one without starting it and must write nothing
        Dim freshPublisher As IDriveChannelPublisher = If(start AndAlso _createPublisher IsNot Nothing, _createPublisher(fresh, id), Nothing)
        ' only a PC that lists folders answers requests for them (item CO)
        Dim freshProducer As DriveRequestProducer = If(freshPublisher IsNot Nothing AndAlso _createProducer IsNot Nothing, _createProducer(fresh, freshPublisher), Nothing)
        ' FMSWIN-0625: only a service that polls answers the queue's commands (items HH to HJ)
        Dim freshCommandTarget As ExchangeDriveCommandTargetHost = If(start AndAlso _createCommandTarget IsNot Nothing, _createCommandTarget(fresh, id), Nothing)
        ' FMSWIN-0625 P6: only a service that polls carries this program's own asks over Drive (REMOTE-CONTROL rule 23)
        Dim freshCommandController As ExchangeDriveCommandController = If(start AndAlso _createCommandController IsNot Nothing, _createCommandController(fresh, id), Nothing)
        Dim old As ExchangeDriveService = Nothing
        Dim oldPublisher As IDriveChannelPublisher = Nothing
        Dim oldProducer As DriveRequestProducer = Nothing
        Dim oldCommandTarget As ExchangeDriveCommandTargetHost = Nothing
        Dim oldCommandController As ExchangeDriveCommandController = Nothing
        Dim kept As Boolean
        SyncLock _lock
            ' a consent that completed at the very moment the host was disposed must not start a poller nobody will stop
            kept = Not _disposed
            If kept Then
                old = _service
                oldPublisher = _publisher
                oldProducer = _producer
                oldCommandTarget = _commandTarget
                oldCommandController = _commandController
                _service = fresh
                _publisher = freshPublisher
                _producer = freshProducer
                _commandTarget = freshCommandTarget
                _commandController = freshCommandController
                _commandFacts = Nothing
                _deviceId = id
                _resolvedDeviceName = ""
                _queueView = Nothing
                _deletedPackets.Clear()
            End If
        End SyncLock
        If Not kept Then
            If freshCommandController IsNot Nothing Then freshCommandController.Dispose()
            If freshCommandTarget IsNot Nothing Then freshCommandTarget.Dispose()
            If freshProducer IsNot Nothing Then freshProducer.Dispose()
            If freshPublisher IsNot Nothing Then freshPublisher.Dispose()
            fresh.Dispose()
            Return
        End If
        If oldCommandTarget IsNot Nothing Then oldCommandTarget.Dispose()
        If oldCommandController IsNot Nothing Then oldCommandController.Dispose()
        If oldProducer IsNot Nothing Then oldProducer.Dispose()
        If oldPublisher IsNot Nothing Then oldPublisher.Dispose()
        If old IsNot Nothing Then Detach(old)
        AddHandler fresh.StateChanged, AddressOf OnServiceChanged
        AddHandler fresh.Updated, AddressOf OnServiceUpdated
        AddHandler fresh.OwnDeviceNameChanged, AddressOf OnServiceOwnDeviceNameChanged
        If start Then
            fresh.Start()
            If freshPublisher IsNot Nothing Then freshPublisher.Start()
        End If
    End Sub

    Private Sub Detach(service As ExchangeDriveService)
        RemoveHandler service.StateChanged, AddressOf OnServiceChanged
        RemoveHandler service.Updated, AddressOf OnServiceUpdated
        RemoveHandler service.OwnDeviceNameChanged, AddressOf OnServiceOwnDeviceNameChanged
        service.Dispose()
    End Sub

    ''' <summary>Ends what lists this PC on Drive and waits for a write in flight. Sign-out calls it before it deletes the records.</summary>
    Private Async Function StopPublisherAsync() As Task
        Dim publisher As IDriveChannelPublisher
        Dim producer As DriveRequestProducer
        Dim commandTarget As ExchangeDriveCommandTargetHost
        SyncLock _lock
            publisher = _publisher
            producer = _producer
            commandTarget = _commandTarget
        End SyncLock
        ' a reply in flight is a write too, and so is a command answer
        If commandTarget IsNot Nothing Then Await commandTarget.StopAsync().ConfigureAwait(False)
        If producer IsNot Nothing Then Await producer.StopAsync().ConfigureAwait(False)
        If publisher IsNot Nothing Then Await publisher.StopAsync().ConfigureAwait(False)
    End Function

    Private Sub OnServiceChanged(sender As Object, e As EventArgs)
        RaiseChanged()
    End Sub

    Private Sub OnServiceOwnDeviceNameChanged(sender As Object, resolvedName As String)
        If String.IsNullOrEmpty(resolvedName) Then Return
        Dim changed As Boolean
        SyncLock _lock
            If Not Object.ReferenceEquals(sender, _service) Then Return
            If Not String.Equals(_resolvedDeviceName, resolvedName, StringComparison.Ordinal) Then
                _resolvedDeviceName = resolvedName
                changed = True
            End If
        End SyncLock
        If changed Then RaiseChanged()
    End Sub

    Private Sub OnServiceUpdated(sender As Object, e As ExchangeDriveUpdate)
        Dim producer As DriveRequestProducer
        Dim commandTarget As ExchangeDriveCommandTargetHost
        Dim commandController As ExchangeDriveCommandController
        SyncLock _lock
            producer = _producer
            commandTarget = _commandTarget
            commandController = _commandController
        End SyncLock
        If producer IsNot Nothing Then producer.OnUpdated(e)
        If commandTarget IsNot Nothing Then commandTarget.OnUpdated(e)
        If commandController IsNot Nothing Then commandController.OnUpdated(e)
        Dim driveDevices As IReadOnlyList(Of RemoteControlDirectoryDevice) = ExchangeDriveCommandTargetHost.DevicesOf(e)
        If driveDevices IsNot Nothing Then
            Try
                ExchangeDeviceHost.Current?.ReconcileDriveCommandGrants(driveDevices)
            Catch ex As Exception When TypeOf ex Is ObjectDisposedException OrElse TypeOf ex Is InvalidOperationException OrElse TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
                AppFileLogger.WriteLine("Drive channel: reconciling remote command grants failed (" & ex.GetType().Name & ")")
            End Try
        End If
        ' FMSWIN-0625 P6 (WINDOW.md C1, DEVICE-EXCHANGE 1.30 item HI): the C1 facts of the last Drive directory - the controller
        ' half reads them when the window lists the devices the Share Manager can ask.
        Dim facts As IReadOnlyList(Of RemoteControlTargetFact) = ExchangeDriveCommandController.TargetFactsOf(e)
        If facts IsNot Nothing Then
            SyncLock _lock
                _commandFacts = facts
            End SyncLock
        End If
        RememberQueue(TryCast(sender, ExchangeDriveService), e)
        RaiseChanged()
    End Sub

    Private Sub RaiseChanged()
        Try
            RaiseEvent Changed(Me, EventArgs.Empty)
        Catch ex As Exception When TypeOf ex Is ObjectDisposedException OrElse TypeOf ex Is InvalidOperationException
            ' a window that is closing: nothing to tell
        End Try
    End Sub

    ' ------------------------------------------------------------------------------------------ sign in

    ''' <summary>The consent flow: the device id is resolved first (so a disk that cannot keep it is reported before the person is
    ''' sent to a browser), then the system browser is opened and the loopback redirect awaited. On success the service is built
    ''' and started. Nothing when a sign-in or a sign-out is already running.</summary>
    Public Async Function SignInAsync() As Task(Of ExchangeDriveSignInOutcome?)
        If Not _config.IsConfigured Then Return ExchangeDriveSignInOutcome.NotConfigured
        Dim source As New CancellationTokenSource()
        SyncLock _lock
            If _disposed OrElse _signingIn OrElse _signingOut Then
                source.Dispose()
                Return Nothing
            End If
            _signingIn = True
            _cancelRequested = False
            _consent = source
            _outcome = Nothing
            _outcomeCancelled = False
            _signOutResult = Nothing
        End SyncLock
        RaiseChanged()

        Dim outcome As ExchangeDriveSignInOutcome = ExchangeDriveSignInOutcome.TokenRefused
        Dim cancelled As Boolean = False
        Try
            Dim id As String = _ids.Resolve()
            If id.Length = 0 Then
                outcome = ExchangeDriveSignInOutcome.StorageFailed
            Else
                Dim session As New ExchangeDriveSession(_http, _store, _config)
                outcome = Await session.SignInAsync(_openBrowser, SafeLanding(), ExchangeDriveSession.DefaultConsentWaitSeconds, source.Token).ConfigureAwait(False)
                If outcome = ExchangeDriveSignInOutcome.Signed Then BuildService(id, True)
            End If
        Catch ex As Exception When TypeOf ex Is HttpRequestException OrElse TypeOf ex Is IOException OrElse TypeOf ex Is TaskCanceledException
            outcome = ExchangeDriveSignInOutcome.Offline
        Catch ex As Exception When Not IsFatal(ex)
            ' anything else (a DPAPI or JSON surprise, a closed listener): a plain "could not complete" - an async Sub on the page
            ' would turn an escaping exception into a crash of the Share Manager, and the person would see no reason either way
            outcome = ExchangeDriveSignInOutcome.TokenRefused
        Finally
            SyncLock _lock
                cancelled = _cancelRequested
                _signingIn = False
                _consent = Nothing
                _outcome = outcome
                _outcomeCancelled = cancelled AndAlso outcome = ExchangeDriveSignInOutcome.TimedOut
            End SyncLock
            source.Dispose()
            RaiseChanged()
        End Try
        Return outcome
    End Function

    ''' <summary>The exceptions no handler may swallow: the process is in trouble, not the Drive channel.</summary>
    Private Shared Function IsFatal(ex As Exception) As Boolean
        Return TypeOf ex Is OutOfMemoryException OrElse TypeOf ex Is StackOverflowException OrElse TypeOf ex Is AccessViolationException
    End Function

    Private Function SafeLanding() As String
        Try
            Return If(_landing(), "")
        Catch ex As InvalidOperationException
            Return ""
        End Try
    End Function

    ''' <summary>Stops the wait for the browser; the sign-in then ends as a cancelled one. A no-op when none is running.</summary>
    Public Sub CancelSignIn()
        Dim source As CancellationTokenSource
        SyncLock _lock
            If Not _signingIn Then Return
            _cancelRequested = True
            source = _consent
        End SyncLock
        Try
            If source IsNot Nothing Then source.Cancel()
        Catch ex As ObjectDisposedException
            ' the wait ended just now
        End Try
    End Sub

    ' ------------------------------------------------------------------------------------------ sign out

    ''' <summary>Specification 203 criterion 4: stops the poller, deletes this PC's own records while the token still works, revokes
    ''' the token at Google and removes the stored file - the file is removed even when Drive or Google cannot be reached; the
    ''' result says what was confirmed. Nothing when a sign-in or a sign-out is already running.</summary>
    Public Async Function SignOutAsync() As Task(Of ExchangeDriveSignOutResult)
        Dim service As ExchangeDriveService
        SyncLock _lock
            If _disposed OrElse _signingIn OrElse _signingOut Then Return Nothing
            _signingOut = True
            _outcome = Nothing
            _outcomeCancelled = False
            service = _service
        End SyncLock
        RaiseChanged()

        Dim result As ExchangeDriveSignOutResult = Nothing
        Try
            ' nothing may write a record behind the deletion that follows
            Await StopPublisherAsync().ConfigureAwait(False)
            If service Is Nothing AndAlso HasStoredSignIn() Then
                Dim id As String = _ids.Resolve()
                If id.Length > 0 Then
                    BuildService(id, False)
                    SyncLock _lock
                        service = _service
                    End SyncLock
                End If
            End If
            If service Is Nothing Then
                ' nothing to delete or revoke on a PC that is not signed in; a stale file is still removed
                _store.Delete()
                result = New ExchangeDriveSignOutResult(True, 0, True)
            Else
                Try
                    result = Await service.SignOutAsync(CancellationToken.None).ConfigureAwait(False)
                Catch ex As Exception When Not IsFatal(ex)
                    ' Drive or Google could not be reached, or something unexpected broke: the person asked to leave, so the
                    ' file goes anyway and the result says nothing was confirmed
                    Try
                        _store.Delete()
                    Catch inner As Exception When Not IsFatal(inner)
                    End Try
                    result = New ExchangeDriveSignOutResult(False, 0, False)
                End Try
            End If
        Catch outer As Exception When Not IsFatal(outer)
            ' the service could not even be built (a disk or DPAPI surprise): same promise - the file goes, nothing is confirmed,
            ' and no exception text reaches the page (an async Sub would otherwise end the Share Manager)
            Try
                _store.Delete()
            Catch cleanup As Exception When Not IsFatal(cleanup)
            End Try
            result = New ExchangeDriveSignOutResult(False, 0, False)
        Finally
            Dim old As ExchangeDriveService
            Dim oldPublisher As IDriveChannelPublisher
            Dim oldProducer As DriveRequestProducer
            Dim oldCommandTarget As ExchangeDriveCommandTargetHost
            Dim oldCommandController As ExchangeDriveCommandController
            SyncLock _lock
                old = _service
                oldPublisher = _publisher
                oldProducer = _producer
                oldCommandTarget = _commandTarget
                oldCommandController = _commandController
                _service = Nothing
                _publisher = Nothing
                _producer = Nothing
                _commandTarget = Nothing
                _commandController = Nothing
                _commandFacts = Nothing
                _resolvedDeviceName = ""
                _signingOut = False
                _signOutResult = result
            End SyncLock
            If oldCommandTarget IsNot Nothing Then oldCommandTarget.Dispose()
            If oldCommandController IsNot Nothing Then oldCommandController.Dispose()
            If oldProducer IsNot Nothing Then oldProducer.Dispose()
            If oldPublisher IsNot Nothing Then oldPublisher.Dispose()
            If old IsNot Nothing Then Detach(old)
            If _onSignedOut IsNot Nothing Then
                Try
                    _onSignedOut.Invoke()
                Catch ex As Exception When Not IsFatal(ex)
                End Try
            End If
            RaiseChanged()
        End Try
        Return result
    End Function

    ' ------------------------------------------------------------------------------------------ end

    ''' <summary>Cancels a consent in progress and stops the poller. The sign-in stays: the next start picks it up.</summary>
    Public Sub Dispose() Implements IDisposable.Dispose
        Dim service As ExchangeDriveService
        Dim publisher As IDriveChannelPublisher
        Dim producer As DriveRequestProducer
        Dim commandTarget As ExchangeDriveCommandTargetHost
        Dim source As CancellationTokenSource
        SyncLock _lock
            If _disposed Then Return
            _disposed = True
            service = _service
            publisher = _publisher
            producer = _producer
            commandTarget = _commandTarget
            _service = Nothing
            _publisher = Nothing
            _producer = Nothing
            _commandTarget = Nothing
            _resolvedDeviceName = ""
            source = _consent
        End SyncLock
        Try
            If source IsNot Nothing Then source.Cancel()
        Catch ex As ObjectDisposedException
        End Try
        If commandTarget IsNot Nothing Then commandTarget.Dispose()
        If producer IsNot Nothing Then producer.Dispose()
        If publisher IsNot Nothing Then publisher.Dispose()
        If service IsNot Nothing Then Detach(service)
    End Sub

End Class

''' <summary>
''' The process's one <see cref="DriveChannelHost"/>, created on first use and released at exit - the same shape as
''' <see cref="ExchangeDeviceHost"/>. Creating it only constructs objects: no request, no file.
''' </summary>
Friend NotInheritable Class DriveChannelHosts

    Private Shared ReadOnly Gate As New Object()
    Private Shared _current As DriveChannelHost
    ' Ticket 269 P2.3: whoever wants to hear the listing move (the device agent's long poll) subscribes HERE, not on the host, so asking to
    ' listen never creates the host and a host created later is heard too. Guarded by Gate.
    Private Shared ReadOnly _listeners As New List(Of EventHandler)

    Private Sub New()
    End Sub

    Public Shared Function Current() As DriveChannelHost
        SyncLock Gate
            If _current Is Nothing Then
                _current = DriveChannelHost.CreateDefault()
                AddHandler _current.Changed, AddressOf RelayChanged
            End If
            Return _current
        End SyncLock
    End Function

    ''' <summary>Calls <paramref name="handler"/> whenever the process's Drive host reports a change (any thread). Subscribing creates no host
    ''' and starts nothing; the result ends the subscription.</summary>
    Friend Shared Function SubscribeChanged(handler As EventHandler) As IDisposable
        If handler Is Nothing Then Throw New ArgumentNullException(NameOf(handler))
        SyncLock Gate
            _listeners.Add(handler)
        End SyncLock
        Return New ChangedSubscription(handler)
    End Function

    Private Shared Sub RelayChanged(sender As Object, e As EventArgs)
        Dim copy As EventHandler()
        SyncLock Gate
            copy = _listeners.ToArray()
        End SyncLock
        For Each listener As EventHandler In copy
            Try
                listener.Invoke(sender, e)
            Catch ex As Exception When TypeOf ex Is ObjectDisposedException OrElse TypeOf ex Is InvalidOperationException
                ' a listener that is going away: the others still hear it
            End Try
        Next
    End Sub

    Private NotInheritable Class ChangedSubscription
        Implements IDisposable

        Private _handler As EventHandler

        Public Sub New(handler As EventHandler)
            _handler = handler
        End Sub

        Public Sub Dispose() Implements IDisposable.Dispose
            Dim handler As EventHandler = Interlocked.Exchange(_handler, Nothing)
            If handler Is Nothing Then Return
            SyncLock DriveChannelHosts.Gate
                DriveChannelHosts._listeners.Remove(handler)
            End SyncLock
        End Sub
    End Class

    ''' <summary>The application's start: with a stored sign-in the poller starts, otherwise nothing happens.</summary>
    Public Shared Sub StartIfSignedIn()
        ' not signed in (no token file) and no host yet: not even the host is built - the start of a PC that never used the
        ' channel creates nothing and asks for nothing
        SyncLock Gate
            If _current Is Nothing AndAlso Not TokenPresent() Then Return
        End SyncLock
        Current().StartIfSignedIn()
    End Sub

    ''' <summary>Whether a token file of the channel exists for this user - a plain existence check, nothing is read or created.
    ''' Replaceable so a test does not look at the real profile.</summary>
    Friend Shared TokenPresent As Func(Of Boolean) = Function() ExchangeDriveTokenStore.CreateDefault().Exists()

    ''' <summary>The application's exit: the poller is cancelled, the sign-in stays. A host never created is not created here.</summary>
    Public Shared Sub Release()
        Dim host As DriveChannelHost
        SyncLock Gate
            host = _current
            _current = Nothing
            If host IsNot Nothing Then RemoveHandler host.Changed, AddressOf RelayChanged
        End SyncLock
        If host IsNot Nothing Then host.Dispose()
    End Sub

    ''' <summary>The Drive listing for the directory the viewer reads (203 section 5.11). Asking creates nothing: no host yet, or no
    ''' sign-in, is an empty snapshot.</summary>
    Public Shared Function ListedDirectory() As ExchangeDirectorySnapshot
        Dim host As DriveChannelHost
        SyncLock Gate
            host = _current
        End SyncLock
        Return If(host Is Nothing, ExchangeDirectorySnapshot.Empty, host.ListedDirectory)
    End Function

    ''' <summary>Ticket 269 P3.2: the requester's view of the packet queue, or Nothing while there is no host or no service (not signed
    ''' in). Asking creates nothing.</summary>
    Public Shared Function RequestPort() As IDriveRequestPort
        Dim host As DriveChannelHost
        SyncLock Gate
            host = _current
        End SyncLock
        Dim service As ExchangeDriveService = If(host Is Nothing, Nothing, host.Service)
        Return If(service Is Nothing, Nothing, New DriveQueueRequestPort(service.Packets))
    End Function

    ''' <summary>Whether the process's host exists. Asking creates nothing (a diagnostic and test seam).</summary>
    Friend Shared Function IsCreated() As Boolean
        SyncLock Gate
            Return _current IsNot Nothing
        End SyncLock
    End Function

    ''' <summary>Whether Google Drive is signed in now (no host created when dormant).</summary>
    Friend Shared Function IsSignedInNow() As Boolean
        Dim host As DriveChannelHost
        SyncLock Gate
            host = _current
        End SyncLock
        If host IsNot Nothing Then
            Dim st As DriveChannelState = host.State
            Return st = DriveChannelState.SignedIn OrElse st = DriveChannelState.Unavailable
        End If
        Return TokenPresent.Invoke()
    End Function

    ''' <summary>Whether the Google Drive channel is currently connected/ready (no host created when dormant).</summary>
    Friend Shared Function IsActiveNow() As Boolean
        Dim host As DriveChannelHost
        SyncLock Gate
            host = _current
        End SyncLock
        If host IsNot Nothing Then Return host.State = DriveChannelState.SignedIn
        Return TokenPresent.Invoke()
    End Function

    ''' <summary>The current Google Drive device id if the host is loaded, else empty (no host created).</summary>
    Friend Shared Function DeviceIdNow() As String
        Dim host As DriveChannelHost
        SyncLock Gate
            host = _current
        End SyncLock
        Return If(host Is Nothing, "", host.DeviceId)
    End Function

    ''' <summary>Test seam: replaces the process's host (the previous one is disposed). Nothing restores the default except
    ''' <see cref="Release"/>.</summary>
    Friend Shared Sub Use(host As DriveChannelHost)
        Dim old As DriveChannelHost
        SyncLock Gate
            old = _current
            _current = host
            If old IsNot Nothing Then RemoveHandler old.Changed, AddressOf RelayChanged
            If host IsNot Nothing Then AddHandler host.Changed, AddressOf RelayChanged
        End SyncLock
        If old IsNot Nothing AndAlso Not Object.ReferenceEquals(old, host) Then old.Dispose()
    End Sub

End Class
