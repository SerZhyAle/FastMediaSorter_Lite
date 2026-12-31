#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.IO
Imports System.Threading
Imports System.Threading.Tasks

' FMSWIN-0373 P5 (REMOTE-CONTROL 0.6). The Share Manager's binding of the command target to its ONE account stream. The decisions are the
' target's (ExchangeCommandTarget: the judge, the ring, the consent, the sealed answer); what is here is how THIS host holds it:
'
'   * DORMANT. With no runner in the ports (a test that hands in nothing, a build that never wires one) the agent creates no target, reads no
'     file and answers no `command-request`. With a runner the target is created LAZILY - by the first request that arrives (a request that
'     reaches a switched-off Share Manager is answered `not-permitted` by the target itself, case R1b), by a change of the directory while
'     the switch is on, or by the person's own act in the settings window. Constructing it reads and writes nothing; nothing here starts a stream.
'   * ONE STREAM. The agent is already the session hooks of its control stream, so a `command-request` is routed from OnMessage (one line
'     beside the schedule case) and the answer is sealed and sent on the same stream. No lease is involved: the stream is the agent's own.
'   * REAL STORAGE beside the device token, key and kept keys: the folder of ports.Credentials (the same folder the account's other exchange files
'     use, ExchangeCredentialStore.FolderPath). The grants file never carries the switch; the switch is the program's own IExchangeCommandSwitch.
'   * The declaration of `command-v1` (IsCommandDeclarationDue / RefreshDeclarationAsync) is ExchangeDeviceAgent.CommandDeclaration.vb and
'     is not repeated here.
'
' The surface for the Settings window (slice P8) is the "settings surface" block at the end: a snapshot, the one writer of the grants, the
' person's log, and the account's controllers that can be ticked. Nothing in it writes the switch.

Partial Friend NotInheritable Class ExchangeDeviceAgent

    ''' <summary>The entry id of the Share Manager's one account in its grants file and in the judge (the viewer has one per exchange entry).</summary>
    Friend Const CommandEntryId As String = "share-manager"
    ''' <summary>The independent carrier entry id for Google Drive controllers in the grants store (REMOTE-CONTROL 0.18 rule 9).</summary>
    Friend Const DriveCommandEntryId As String = "share-manager-drive"

    ''' <summary>The command target of this agent, Nothing until something needs it. Guarded by <c>_gate</c>.</summary>
    Private _commandTarget As ExchangeCommandTarget
    ''' <summary>The independent Drive command target of this agent, Nothing until a Drive request arrives. Guarded by <c>_gate</c>.</summary>
    Private _driveCommandTarget As ExchangeCommandTarget
    Private ReadOnly _commandSettingsGate As New Object()

    ''' <summary>FMSWIN-0625: the controller carrier of the agent's live session and the session it was made for (a result is matched
    ''' by requestId inside the carrier that sent). Guarded by <c>_gate</c>.</summary>
    Private _commandCarrier As ExchangeSessionCommandCarrier
    Private _commandCarrierSession As ExchangeControlSession
    ''' <summary>FMSWIN-1514: lazy peer-copy job coordinator and publisher unshare subscription. Guarded by <c>_gate</c>.</summary>
    Private _peerCopyJobs As SharePeerCopyJobs
    Private _peerCopyHostAdapter As IRemotePeerCopyHost
    Private _hookedPeerCopyPublisher As ExchangePublisher

    ''' <summary>True when the program wired a verb runner: only then does the agent take part in remote commands at all.</summary>
    Friend Function TakesRemoteCommands() As Boolean
        Return _ports.CommandRunner IsNot Nothing
    End Function

    Friend Function CommandFolder() As String
        Return _ports.Credentials.FolderPath
    End Function

    ''' <summary>The target, created on first use; Nothing when no runner is wired or the agent is disposed. Creating it reads and writes nothing.</summary>
    Private Function EnsureCommandTarget() As ExchangeCommandTarget
        If _ports.CommandRunner Is Nothing Then Return Nothing
        SyncLock _gate
            If _disposed Then Return Nothing
            If _commandTarget Is Nothing Then _commandTarget = CreateCommandTarget()
            Return _commandTarget
        End SyncLock
    End Function

    Private Function CreateCommandTarget() As ExchangeCommandTarget
        Dim folder As String = CommandFolder()
        Dim ports As New ExchangeCommandPorts With {
            .Store = New ExchangeCommandSettingsStore(folder),
            .Ring = New RemoteControlRing(New ExchangeCommandRingFile(folder)),
            .PersonLog = New ExchangeCommandLogFile(folder),
            .Catalogue = ShareManagerRemoteTable.Catalogue,
            .Switch = If(_ports.CommandSwitch, ExchangeCommandSwitches.Off),
            .AccessMode = If(_ports.AccessMode, ExchangeAccessModes.StrictOnly),
            .IsPersonalCircleMember = Function(devId) IsVerifiedCircleMember(devId),
            .EvaluatePersonalCircleMember = Function(devId, expectedKeyId) EvaluateCircleMemberPermission(devId, expectedKeyId),
            .Runner = _ports.CommandRunner,
            .Prompt = _ports.CommandPrompt,
            .Log = _ports.Log,
            .SettingsGate = _commandSettingsGate,
            .OnInheritedDevices = Sub(grants) NotifyInheritedCommandDevices(grants, markOnboarding:=True)}
        Return New ExchangeCommandTarget(CommandEntryId, ports)
    End Function

    Private Function EnsureDriveCommandTarget() As ExchangeCommandTarget
        If _ports.CommandRunner Is Nothing Then Return Nothing
        SyncLock _gate
            If _disposed Then Return Nothing
            If _driveCommandTarget Is Nothing Then _driveCommandTarget = CreateDriveCommandTarget()
            Return _driveCommandTarget
        End SyncLock
    End Function

    Private Function CreateDriveCommandTarget() As ExchangeCommandTarget
        Dim folder As String = CommandFolder()
        Dim ports As New ExchangeCommandPorts With {
            .Store = New ExchangeCommandSettingsStore(folder),
            .Ring = New RemoteControlRing(New ExchangeCommandRingFile(folder, fileName:=ExchangeCommandFiles.DriveRingFileName)),
            .PersonLog = New ExchangeCommandLogFile(folder),
            .Catalogue = ShareManagerRemoteTable.Catalogue,
            .Switch = If(_ports.CommandSwitch, ExchangeCommandSwitches.Off),
            .AccessMode = If(_ports.AccessMode, ExchangeAccessModes.StrictOnly),
            .IsPersonalCircleMember = Function(devId) IsVerifiedDriveCircleMember(devId),
            .Runner = _ports.CommandRunner,
            .Prompt = _ports.CommandPrompt,
            .Log = _ports.Log,
            .SettingsGate = _commandSettingsGate,
            .OnInheritedDevices = Sub(grants) NotifyInheritedCommandDevices(grants, markOnboarding:=False)}
        Return New ExchangeCommandTarget(DriveCommandEntryId, ports)
    End Function

    Private Function ExistingCommandTarget() As ExchangeCommandTarget
        SyncLock _gate
            Return _commandTarget
        End SyncLock
    End Function

    Private Function ExistingDriveCommandTarget() As ExchangeCommandTarget
        SyncLock _gate
            Return _driveCommandTarget
        End SyncLock
    End Function

    ''' <summary>FMSWIN-0625 (DEVICE-EXCHANGE 1.30 item HI): the process's ONE device key store - the same store the enrollment uses, so
    ''' the Drive publisher's preparation of the Drive device id's e2e key and every load of it share one creator and one cache with the
    ''' agent. Guarded by nothing: constructing a store reads and writes nothing.</summary>
    Friend Function CommandDeviceKeys() As IExchangeDeviceKeyStore
        Return KeyStore()
    End Function

    ''' <summary>FMSWIN-0625: the process's ONE store of first-seen keys (spec 234 item DG) - the Drive command channel pins the `e2eKey`
    ''' of Drive device records in it too, under this device's id as the scope, exactly as the exchange entry does, so a key kept over one
    ''' carrier is the key trusted over the other.</summary>
    Friend Function CommandSealedTrust() As IExchangeSealedTrustStore
        Return TrustStore()
    End Function

    ''' <summary>FMSWIN-0625 (WINDOW.md C1/C2, REMOTE-CONTROL rule 14): the controller carrier of the agent's ONE live stream - made when
    ''' the session is known and replaced when the stream reconnects (a result is matched by requestId inside the carrier that sent, so
    ''' one live carrier per session; the old one's waits end with no answer, the core's own timeout verdict). Nothing while no session
    ''' runs: an ask then ends in the controller's timeout verdict, the outcome not proven.</summary>
    Friend Function CommandCarrier() As ExchangeSessionCommandCarrier
        Dim session As ExchangeControlSession
        Dim old As ExchangeSessionCommandCarrier = Nothing
        SyncLock _gate
            If _disposed Then Return Nothing
            session = _session
            If session Is Nothing Then Return Nothing
            If _commandCarrier IsNot Nothing AndAlso Object.ReferenceEquals(_commandCarrierSession, session) Then Return _commandCarrier
            old = _commandCarrier
            _commandCarrier = New ExchangeSessionCommandCarrier(session)
            _commandCarrierSession = session
        End SyncLock
        If old IsNot Nothing Then old.Dispose()
        SyncLock _gate
            Return _commandCarrier
        End SyncLock
    End Function

    ''' <summary>FMSWIN-0625 (WINDOW.md C1, REMOTE-CONTROL rule 14): the C1 facts of the agent's account directory - the devices that
    ''' declare `command-v1` with the key the record lists (items AG and DF), this device included for the caller to exclude. Nothing
    ''' while no session runs or the directory has not been read; the pure core (RemoteControlControllerDevices.List) does the rest.</summary>
    Friend Function CommandTargetFacts() As IReadOnlyList(Of RemoteControlTargetFact)
        Dim session As ExchangeControlSession
        SyncLock _gate
            session = _session
        End SyncLock
        Return ExchangeSessionCommandCarrier.TargetFactsOf(session)
    End Function

    ''' <summary>OnMessage: a `command-request` of the stream. Queued by the target, which answers on its own task and never throws into the reader.</summary>
    Private Sub RouteCommandRequest(session As ExchangeControlSession, message As ExchangeEnvelope)
        If session Is Nothing Then Return
        Dim pending As Task = HandleCommandRequestAsync(New ExchangeSessionCommandChannel(session), message, CancellationToken.None)
    End Sub

    ''' <summary>The routing decision with the channel handed in (a test passes a memory channel; production passes the session's). With no
    ''' runner wired nothing answers and the task is already complete. The task ends when the request has been handled.</summary>
    Friend Function HandleCommandRequestAsync(channel As IExchangeCommandChannel, message As ExchangeEnvelope, ct As CancellationToken) As Task
        If channel Is Nothing OrElse message Is Nothing Then Return Task.CompletedTask
        Dim target As ExchangeCommandTarget = EnsureCommandTarget()
        If target Is Nothing Then Return Task.CompletedTask
        Return target.HandleRequestAsync(channel, message, ct)
    End Function

    ''' <summary>Handles one incoming Drive `COMMAND_REQUEST` against the isolated Drive carrier grant scope (<see cref="DriveCommandEntryId"/>).</summary>
    Friend Function HandleDriveCommandRequestAsync(channel As IExchangeCommandChannel, message As ExchangeEnvelope, ct As CancellationToken) As Task
        If channel Is Nothing OrElse message Is Nothing Then Return Task.CompletedTask
        Dim target As ExchangeCommandTarget = EnsureDriveCommandTarget()
        If target Is Nothing Then Return Task.CompletedTask
        Return target.HandleRequestAsync(channel, message, ct)
    End Function

    ''' <summary>The directory moved (rule 9): a controller that left the account, lost `e2e-v1` or changed its key drops out of the grants. With the
    ''' switch off and no target yet nothing is created for a feature nobody uses; a target that exists keeps reconciling.</summary>
    Private Sub ReconcileCommandGrants(session As ExchangeControlSession)
        If session Is Nothing OrElse _ports.CommandRunner Is Nothing Then Return
        Dim target As ExchangeCommandTarget = ExistingCommandTarget()
        If target Is Nothing Then
            Dim commandSwitch As IExchangeCommandSwitch = _ports.CommandSwitch
            If commandSwitch Is Nothing OrElse Not commandSwitch.IsOn Then Return
            target = EnsureCommandTarget()
            If target Is Nothing Then Return
        End If
        Try
            target.OnDirectoryChanged(session)
            ReconcileCommandOnboarding(target)
        Catch ex As Exception When TypeOf ex Is ObjectDisposedException OrElse TypeOf ex Is InvalidOperationException OrElse TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            _ports.Log.Invoke("Exchange agent: the remote command grants could not follow the directory: " & ex.GetType().Name)
        End Try
    End Sub

    Private Sub NotifyInheritedCommandDevices(grants As IReadOnlyList(Of RemoteControlGrant), markOnboarding As Boolean)
        If grants Is Nothing OrElse grants.Count = 0 Then Return
        If markOnboarding Then
            Dim folder As String = CommandFolder()
            If Not String.IsNullOrEmpty(folder) Then
                Dim ids As New List(Of String)(grants.Count)
                For Each g As RemoteControlGrant In grants
                    If g IsNot Nothing AndAlso Not String.IsNullOrEmpty(g.DeviceId) Then ids.Add(g.DeviceId)
                Next
                ExternalControlFirstSignIn.MarkSeen(New ExternalControlOnboardingFile(folder), ids)
            End If
        End If
        _ports.OnInheritedCommandDevices?.Invoke(grants)
    End Sub

    Private Sub ReconcileCommandOnboarding(target As ExchangeCommandTarget)
        Dim folder As String = CommandFolder()
        If String.IsNullOrEmpty(folder) OrElse target Is Nothing Then Return
        Dim switchOn As Boolean = _ports.CommandSwitch IsNot Nothing AndAlso _ports.CommandSwitch.IsOn
        Dim candidates As IReadOnlyList(Of RemoteControlCandidate) = CommandControllerCandidates()
        Dim controllers As New List(Of ExternalControlController)(candidates.Count)
        For Each d As RemoteControlCandidate In candidates
            controllers.Add(New ExternalControlController(d.DeviceId, d.KeyId, d.DeviceName, d.IsOnline, d.LastSeen, d.Program, declaresCommand:=d.DeclaresCommand))
        Next
        Dim newlyJoined As IReadOnlyList(Of ExternalControlController) = ExternalControlFirstSignIn.ProcessDirectorySnapshot(
            New ExternalControlOnboardingFile(folder),
            switchOn,
            target.Snapshot(),
            AddressOf target.UpdateSettings,
            CommandEntryId,
            controllers)
        If newlyJoined.Count > 0 Then
            _ports.OnNewCommandDevices?.Invoke(newlyJoined)
        End If
    End Sub

    Private Sub DisposeCommandTarget()
        DisposeAllCommandTargets()
    End Sub

    Private Sub DisposeServerCommandTarget()
        Dim target As ExchangeCommandTarget
        Dim carrier As ExchangeSessionCommandCarrier
        SyncLock _gate
            target = _commandTarget
            _commandTarget = Nothing
            carrier = _commandCarrier
            _commandCarrier = Nothing
            _commandCarrierSession = Nothing
        End SyncLock
        If target IsNot Nothing Then
            Try : target.Dispose() : Catch : End Try
        End If
        If carrier IsNot Nothing Then
            ' FMSWIN-0625: the controller's waiting asks end with no answer (the core's timeout verdict says what happened)
            Try : carrier.Dispose() : Catch : End Try
        End If
    End Sub

    Private Sub DisposeDriveCommandTarget()
        Dim driveTarget As ExchangeCommandTarget
        SyncLock _gate
            driveTarget = _driveCommandTarget
            _driveCommandTarget = Nothing
        End SyncLock
        If driveTarget IsNot Nothing Then
            Try : driveTarget.Dispose() : Catch : End Try
        End If
    End Sub

    Private Sub DisposeAllCommandTargets()
        DisposeServerCommandTarget()
        DisposeDriveCommandTarget()
    End Sub

    ''' <summary>The exchange account was left: server-carrier grants and the server ring go with it, while Drive-carrier grants
    ''' (<see cref="DriveCommandEntryId"/>) and the Drive ring stay intact. The person's own log stays.</summary>
    Private Sub ForgetCommandFiles()
        DisposePeerCopyJobs()
        DisposeServerCommandTarget()
        RemoveGrantEntry(CommandEntryId)
        Dim folder As String = CommandFolder()
        Try
            Dim ringPath As String = System.IO.Path.Combine(folder, ExchangeCommandFiles.RingFileName)
            If File.Exists(ringPath) Then File.Delete(ringPath)
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            _ports.Log.Invoke("Exchange agent: a remote command file could not be removed: " & ex.GetType().Name)
        End Try
        ExternalControlOnboardingFile.DeleteIfExists(folder)
    End Sub

    ''' <summary>Google Drive was signed out: Drive-carrier grants (<see cref="DriveCommandEntryId"/>) and the Drive ring are dropped,
    ''' while exchange-server grants and the server ring stay intact.</summary>
    Friend Sub ForgetDriveCommandState()
        DisposeDriveCommandTarget()
        RemoveGrantEntry(DriveCommandEntryId)
        Dim folder As String = CommandFolder()
        Try
            Dim ringPath As String = System.IO.Path.Combine(folder, ExchangeCommandFiles.DriveRingFileName)
            If File.Exists(ringPath) Then File.Delete(ringPath)
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            _ports.Log.Invoke("Exchange agent: a Drive command file could not be removed: " & ex.GetType().Name)
        End Try
    End Sub

    Private Sub RemoveGrantEntry(entryId As String)
        Dim folder As String = CommandFolder()
        If String.IsNullOrWhiteSpace(folder) Then Return
        SyncLock _commandSettingsGate
            Try
                Dim store As New ExchangeCommandSettingsStore(folder)
                If Not File.Exists(store.FilePath) Then Return
                Dim remaining As RemoteControlSettings = store.Load().WithoutEntry(entryId)
                If remaining.HasAnyPersistedData() Then
                    store.Save(remaining)
                Else
                    File.Delete(store.FilePath)
                End If
            Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
                _ports.Log.Invoke("Exchange agent: a remote command file could not be removed: " & ex.GetType().Name)
            End Try
        End SyncLock
    End Sub

    ' ---- the settings surface (slice P8) ---------------------------------------------------------------------

    ''' <summary>The grants as stored, with the switch as it stands now. Reads the file; creates no target, no folder and no file.</summary>
    Friend Function CommandSnapshot() As RemoteControlSettings
        Dim target As ExchangeCommandTarget = ExistingCommandTarget()
        If target IsNot Nothing Then Return target.Snapshot()
        Dim driveTarget As ExchangeCommandTarget = ExistingDriveCommandTarget()
        If driveTarget IsNot Nothing Then Return driveTarget.Snapshot()
        Dim commandSwitch As IExchangeCommandSwitch = If(_ports.CommandSwitch, ExchangeCommandSwitches.Off)
        Dim modeStore As IExchangeAccessModeStore = If(_ports.AccessMode, ExchangeAccessModes.StrictOnly)
        SyncLock _commandSettingsGate
            Return New ExchangeCommandSettingsStore(CommandFolder()).Load().
                MigrateForCatalogue(ShareManagerRemoteTable.Catalogue.Verbs()).
                WithListening(commandSwitch.IsOn).
                WithAccessMode(modeStore.Mode)
        End SyncLock
    End Function

    ''' <summary>The ONE writer of the grants (a tick, a class, a consent): load, change and save in one step under the target's lock, so the
    ''' window and a reconcile never overwrite each other. False when no runner is wired or the file could not be written. Never touches the switch.</summary>
    Friend Function UpdateCommandSettings(change As Func(Of RemoteControlSettings, RemoteControlSettings)) As Boolean
        If change Is Nothing Then Throw New ArgumentNullException(NameOf(change))
        Dim target As ExchangeCommandTarget = EnsureCommandTarget()
        If target IsNot Nothing Then Return target.UpdateSettings(change)
        Dim driveTarget As ExchangeCommandTarget = EnsureDriveCommandTarget()
        If driveTarget Is Nothing Then Return False
        Return driveTarget.UpdateSettings(change)
    End Function

    ''' <summary>The last lines of the person's log of rule 11, oldest first. A pure read: nothing is created.</summary>
    Friend Function CommandLogLines(count As Integer) As IReadOnlyList(Of String)
        If count <= 0 Then Return Array.Empty(Of String)()
        Return New ExchangeCommandLogFile(CommandFolder()).Tail(count)
    End Function

    ''' <summary>The devices of the account the person may tick as controllers: they hold `e2e-v1` and a trusted key (state Ready), this device
    ''' excluded, each with the name the directory lists. Empty while no stream runs or the directory has not been read.</summary>
    Friend Function CommandControllerCandidates() As IReadOnlyList(Of RemoteControlCandidate)
        Dim session As ExchangeControlSession
        SyncLock _gate
            session = _session
        End SyncLock
        Dim list As New List(Of RemoteControlCandidate)()
        If session Is Nothing OrElse Not session.Model.HasSnapshot Then Return list.AsReadOnly()
        Dim names As New Dictionary(Of String, ExchangeDeviceRecord)(StringComparer.Ordinal)
        For Each record As ExchangeDeviceRecord In session.Model.Snapshot().Devices
            names(record.DeviceId) = record
        Next
        Dim ownId As String = session.Sealed.OwnDeviceId
        For Each device As ExchangeSealedDevice In session.Sealed.Devices()
            If device.State <> ExchangeSealState.Ready OrElse String.Equals(device.DeviceId, ownId, StringComparison.Ordinal) Then Continue For
            Dim record As ExchangeDeviceRecord = Nothing
            names.TryGetValue(device.DeviceId, record)
            list.Add(New RemoteControlCandidate(device.DeviceId, device.Kem, If(record Is Nothing, "", record.DeviceName), record IsNot Nothing AndAlso record.IsOnline,
                                                If(record Is Nothing, "", record.LastSeen), If(record Is Nothing, "", record.Product), RemoteControlTransportKind.Server,
                                                record IsNot Nothing AndAlso record.HasCapability(ExchangeCommandDeclaration.Capability)))
        Next
        Return list.AsReadOnly()
    End Function

    ''' <summary>Drive-discovered controller candidates (`fmsx-device-&lt;deviceId&gt;.json` with `e2eKey` + `e2e-v1`, excluding this PC,
    ''' with first-seen key trust per DEVICE-EXCHANGE item DG; REMOTE-CONTROL 0.18 rule 9).</summary>
    Friend Function DriveCommandControllerCandidates() As IReadOnlyList(Of RemoteControlCandidate)
        Dim list As New List(Of RemoteControlCandidate)()
        Dim snapshot As ExchangeDirectorySnapshot = If(_ports.DriveDirectory Is Nothing, Nothing, _ports.DriveDirectory.Invoke())
        If snapshot Is Nothing OrElse snapshot.Revision = 0 Then Return list.AsReadOnly()
        Dim ownDriveId As String = If(_ports.DriveDeviceId Is Nothing, String.Empty, _ports.DriveDeviceId.Invoke())
        If String.IsNullOrEmpty(ownDriveId) Then Return list.AsReadOnly()
        Dim trust As IExchangeSealedTrustStore = TrustStore()
        For Each record As ExchangeDeviceRecord In snapshot.Devices
            If record Is Nothing OrElse String.IsNullOrEmpty(record.DeviceId) Then Continue For
            If String.Equals(record.DeviceId, ownDriveId, StringComparison.Ordinal) Then Continue For
            If Not record.HasCapability(ExchangeSealedNames.CapabilityE2e) OrElse String.IsNullOrWhiteSpace(record.E2eKem) Then Continue For
            Dim kept As String = trust.TryGet(ownDriveId, record.DeviceId)
            If kept.Length = 0 Then
                trust.Keep(ownDriveId, record.DeviceId, record.E2eKem)
                kept = record.E2eKem
            ElseIf Not String.Equals(kept, record.E2eKem, StringComparison.Ordinal) Then
                Continue For
            End If
            list.Add(New RemoteControlCandidate(record.DeviceId, kept, record.DeviceName, record.IsOnline,
                                                record.LastSeen, record.Product, RemoteControlTransportKind.Drive,
                                                record.HasCapability(ExchangeCommandDeclaration.Capability)))
        Next
        Return list.AsReadOnly()
    End Function

    ''' <summary>Reconciles Drive controller grants (<see cref="DriveCommandEntryId"/>) against the latest Drive directory snapshot
    ''' without touching exchange-server grants (<see cref="CommandEntryId"/>).</summary>
    Friend Function ReconcileDriveCommandGrants(devices As IReadOnlyList(Of RemoteControlDirectoryDevice)) As Boolean
        If devices Is Nothing OrElse _ports.CommandRunner Is Nothing Then Return False
        Dim snap As RemoteControlSettings = CommandSnapshot()
        Dim switchOn As Boolean = _ports.CommandSwitch IsNot Nothing AndAlso _ports.CommandSwitch.IsOn
        Dim hasActiveTarget As Boolean = ExistingDriveCommandTarget() IsNot Nothing OrElse
                                         switchOn OrElse
                                         snap.Controllers(DriveCommandEntryId).Count > 0 OrElse
                                         snap.NewDeviceTemplate(DriveCommandEntryId) IsNot Nothing OrElse
                                         snap.KnownDevices(DriveCommandEntryId).Count > 0 OrElse
                                         snap.BlockedDevices(DriveCommandEntryId).Count > 0
        If Not hasActiveTarget Then Return False
        Dim ownDriveId As String = If(_ports.DriveDeviceId Is Nothing, String.Empty, _ports.DriveDeviceId.Invoke())
        Dim trust As IExchangeSealedTrustStore = TrustStore()
        Dim checked As New List(Of RemoteControlDirectoryDevice)(devices.Count)
        For Each device As RemoteControlDirectoryDevice In devices
            If device Is Nothing OrElse String.IsNullOrEmpty(device.DeviceId) Then Continue For
            If Not String.IsNullOrEmpty(ownDriveId) AndAlso String.Equals(device.DeviceId, ownDriveId, StringComparison.Ordinal) Then Continue For
            Dim holds As Boolean = device.HoldsE2e AndAlso Not String.IsNullOrWhiteSpace(device.KeyId)
            If holds AndAlso Not String.IsNullOrEmpty(ownDriveId) Then
                Dim kept As String = trust.TryGet(ownDriveId, device.DeviceId)
                If kept.Length > 0 AndAlso Not String.Equals(kept, device.KeyId, StringComparison.Ordinal) Then
                    holds = False
                End If
            End If
            checked.Add(New RemoteControlDirectoryDevice(device.DeviceId, device.KeyId, holds, device.DeviceName))
        Next
        Dim catVerbs As IReadOnlyList(Of RemoteControlVerbInfo) = ShareManagerRemoteTable.Catalogue.Verbs()
        Dim inherited As IReadOnlyList(Of RemoteControlGrant) = Nothing
        Dim saved As Boolean = UpdateCommandSettings(
            Function(settings)
                Dim currentInherited As IReadOnlyList(Of RemoteControlGrant) = Nothing
                Dim nextSettings As RemoteControlSettings = settings.Reconcile(
                    DriveCommandEntryId, checked, catVerbs, ownDriveId, currentInherited, allowInheritance:=switchOn)
                inherited = currentInherited
                Return nextSettings
            End Function)
        If saved AndAlso inherited IsNot Nothing AndAlso inherited.Count > 0 Then
            Dim logFile As New ExchangeCommandLogFile(CommandFolder())
            For Each grant As RemoteControlGrant In inherited
                Dim summaryToken As String = ExchangeCommandTarget.SummarizeInheritedGrant(grant, catVerbs)
                Try
                    RemoteControlLogWriter.Write(logFile, RemoteControlLogWriter.InheritedFromNewDevices(DateTimeOffset.UtcNow, grant.DeviceName, grant.DeviceId, summaryToken))
                Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
                    _ports.Log.Invoke("Remote command log line could not be written")
                End Try
                _ports.Log.Invoke("Remote command grants inherited from new-devices template for " & ExchangeIds.ForLog(grant.DeviceId))
            Next
            NotifyInheritedCommandDevices(inherited, markOnboarding:=False)
        End If
        Return saved
    End Function

    ' ---- direct peer-copy wiring (FMSWIN-1514, REMOTE-CONTROL 0.38 rule 38, DEVICE-EXCHANGE 1.54 item JU) ------

    Private NotInheritable Class AgentPeerCopyHostAdapter
        Implements IRemotePeerCopyHost

        Private ReadOnly _agent As ExchangeDeviceAgent

        Friend Sub New(agent As ExchangeDeviceAgent)
            _agent = agent
        End Sub

        Public ReadOnly Property Jobs As SharePeerCopyJobs Implements IRemotePeerCopyHost.Jobs
            Get
                Return _agent.EnsurePeerCopyJobs()
            End Get
        End Property

        Public ReadOnly Property AllowPush As Boolean Implements IRemotePeerCopyHost.AllowPush
            Get
                Return If(_agent._ports.PeerCopyJobsOptions Is Nothing, True, _agent._ports.PeerCopyJobsOptions.AllowPush)
            End Get
        End Property

        Public Function CreateLocalCatalog() As ISharePeerCopyLocalRootCatalog Implements IRemotePeerCopyHost.CreateLocalCatalog
            Return _agent.CreatePeerCopyLocalCatalog()
        End Function

        Public Function CreatePeerDirectoryContext(ByRef ownedKey As ExchangeDeviceKey) As SharePeerCopyPeerDirectoryContext Implements IRemotePeerCopyHost.CreatePeerDirectoryContext
            Return _agent.CreatePeerCopyDirectoryContext(ownedKey)
        End Function
    End Class

    Friend Function PeerCopyHost() As IRemotePeerCopyHost
        SyncLock _gate
            If _disposed Then Return Nothing
            If _peerCopyHostAdapter Is Nothing Then _peerCopyHostAdapter = New AgentPeerCopyHostAdapter(Me)
            Return _peerCopyHostAdapter
        End SyncLock
    End Function

    Friend Function EnsurePeerCopyJobs() As SharePeerCopyJobs
        HookPeerCopyPublisher()
        SyncLock _gate
            If _disposed Then Return Nothing
            If _peerCopyJobs Is Nothing Then _peerCopyJobs = New SharePeerCopyJobs(_ports.PeerCopyJobsOptions)
            Return _peerCopyJobs
        End SyncLock
    End Function

    Private Sub HookPeerCopyPublisher()
        Dim pub As ExchangePublisher = Publisher
        If pub Is Nothing Then Return
        SyncLock _gate
            If _disposed OrElse Object.ReferenceEquals(_hookedPeerCopyPublisher, pub) Then Return
            If _hookedPeerCopyPublisher IsNot Nothing Then
                RemoveHandler _hookedPeerCopyPublisher.ResourceUnpublished, AddressOf OnPeerCopyResourceUnpublished
                RemoveHandler _hookedPeerCopyPublisher.AllResourcesUnpublished, AddressOf OnPeerCopyAllResourcesUnpublished
            End If
            _hookedPeerCopyPublisher = pub
            AddHandler pub.ResourceUnpublished, AddressOf OnPeerCopyResourceUnpublished
            AddHandler pub.AllResourcesUnpublished, AddressOf OnPeerCopyAllResourcesUnpublished
        End SyncLock
    End Sub

    Private Sub UnhookPeerCopyPublisher()
        Dim pub As ExchangePublisher
        SyncLock _gate
            pub = _hookedPeerCopyPublisher
            _hookedPeerCopyPublisher = Nothing
        End SyncLock
        If pub IsNot Nothing Then
            RemoveHandler pub.ResourceUnpublished, AddressOf OnPeerCopyResourceUnpublished
            RemoveHandler pub.AllResourcesUnpublished, AddressOf OnPeerCopyAllResourcesUnpublished
        End If
    End Sub

    Private Sub OnPeerCopyResourceUnpublished(resourceId As String)
        NotifyPeerCopyLocalRootUnshared(resourceId)
    End Sub

    Private Sub OnPeerCopyAllResourcesUnpublished()
        NotifyPeerCopyLocalRootsChanged(Array.Empty(Of String)())
    End Sub

    Friend Sub NotifyPeerCopyLocalRootUnshared(resourceId As String)
        Dim jobs As SharePeerCopyJobs
        SyncLock _gate
            jobs = _peerCopyJobs
        End SyncLock
        If jobs IsNot Nothing Then jobs.NotifyLocalRootUnshared(resourceId)
    End Sub

    Friend Sub NotifyPeerCopyLocalRootsChanged(activeResourceIds As IEnumerable(Of String))
        Dim jobs As SharePeerCopyJobs
        SyncLock _gate
            jobs = _peerCopyJobs
        End SyncLock
        If jobs IsNot Nothing Then jobs.NotifyLocalRootsChanged(activeResourceIds)
    End Sub

    Friend Sub NotifyPeerCopyServedFoldersChanged(servedRoots As IReadOnlyList(Of ShareFolder))
        Dim jobs As SharePeerCopyJobs
        SyncLock _gate
            jobs = _peerCopyJobs
        End SyncLock
        If jobs Is Nothing Then Return
        Dim pub As ExchangePublisher = Publisher
        Dim devId As String = _ports.Accounts.Load()?.DeviceId
        If pub Is Nothing OrElse String.IsNullOrEmpty(devId) Then
            jobs.NotifyLocalRootsChanged(Array.Empty(Of String)())
            Return
        End If
        Dim state As ExchangeProducerState = pub.ProducerStore.Load(devId)
        If state Is Nothing OrElse state.Entries Is Nothing OrElse servedRoots Is Nothing Then
            jobs.NotifyLocalRootsChanged(Array.Empty(Of String)())
            Return
        End If
        Dim servedNames As New HashSet(Of String)(StringComparer.Ordinal)
        For Each f As ShareFolder In servedRoots
            If f IsNot Nothing AndAlso f.IsFmsOwned AndAlso Not String.IsNullOrEmpty(f.name) Then
                servedNames.Add(f.name)
            End If
        Next
        Dim activeIds As New List(Of String)()
        For Each pair As KeyValuePair(Of String, ExchangeProducerEntry) In state.Entries
            If servedNames.Contains(pair.Key) AndAlso pair.Value IsNot Nothing AndAlso Not String.IsNullOrEmpty(pair.Value.ResourceId) Then
                activeIds.Add(pair.Value.ResourceId)
            End If
        Next
        jobs.NotifyLocalRootsChanged(activeIds)
        jobs.RevalidateActiveJobs()
    End Sub

    Private Sub DisposePeerCopyJobs()
        UnhookPeerCopyPublisher()
        Dim jobs As SharePeerCopyJobs
        SyncLock _gate
            jobs = _peerCopyJobs
            _peerCopyJobs = Nothing
            _peerCopyHostAdapter = Nothing
        End SyncLock
        If jobs IsNot Nothing Then
            Try : jobs.Dispose() : Catch : End Try
        End If
    End Sub

    Private Function CreatePeerCopyLocalCatalog() As ISharePeerCopyLocalRootCatalog
        Dim pub As ExchangePublisher = Publisher
        Dim devId As String = _ports.Accounts.Load()?.DeviceId
        Dim rootsReader As Func(Of IReadOnlyList(Of ShareFolder)) = _ports.GetLocalWorkerRoots
        Return New SharePeerCopyLocalRootCatalog(
            Function() If(pub Is Nothing OrElse String.IsNullOrEmpty(devId), Nothing, pub.ProducerStore.Load(devId)),
            Function() If(rootsReader Is Nothing, Nothing, rootsReader.Invoke()))
    End Function

    Private Function CreatePeerCopyDirectoryContext(ByRef ownedKey As ExchangeDeviceKey) As SharePeerCopyPeerDirectoryContext
        ownedKey = Nothing
        Dim session As ExchangeControlSession
        SyncLock _gate
            session = _session
        End SyncLock
        If session Is Nothing OrElse Not session.Model.HasSnapshot Then Return Nothing
        Dim account As ExchangeAccount = _ports.Accounts.Load()
        If account Is Nothing OrElse String.IsNullOrEmpty(account.DeviceId) Then Return Nothing
        Dim loadedKey As ExchangeDeviceKey = KeyStore().TryLoad(account.DeviceId)
        If loadedKey Is Nothing Then Return Nothing
        ownedKey = loadedKey
        Dim snapshot As ExchangeDirectorySnapshot = session.Model.Snapshot()
        Dim mode As RemoteControlAccessMode = If(_ports.AccessMode Is Nothing, RemoteControlAccessMode.Strict, _ports.AccessMode.Mode)
        Dim pinStore As New SharePeerCopyPinStore(CommandFolder())
        Return New SharePeerCopyPeerDirectoryContext(
            CommandEntryId, snapshot, session.Sealed, TrustStore(), loadedKey, mode = RemoteControlAccessMode.Personal, pinStore)
    End Function

End Class

''' <summary>A device of the account the person may tick as a controller (<see cref="ExchangeDeviceAgent.CommandControllerCandidates"/>). To tick it:
''' <c>settings.TickController(ExchangeDeviceAgent.CommandEntryId, DeviceId, KeyId, DeviceName)</c> through <c>UpdateCommandSettings</c>.</summary>
Friend NotInheritable Class RemoteControlCandidate

    Public ReadOnly Property DeviceId As String
    ''' <summary>The key the account trusts for the device (its `kem`): a grant is valid only while it equals the trusted key.</summary>
    Public ReadOnly Property KeyId As String
    Public ReadOnly Property DeviceName As String
    Public ReadOnly Property IsOnline As Boolean
    ''' <summary>FMSWIN-0387 P1 (WINDOW.md T3): the directory's `lastSeen` (an RFC 3339 text), "" when it has none; shown only while offline.</summary>
    Public ReadOnly Property LastSeen As String
    ''' <summary>FMSWIN-0387 P1: the directory record's `product`, "" when the record has none.</summary>
    Public ReadOnly Property Program As String
    Public ReadOnly Property Transport As RemoteControlTransportKind
    Public ReadOnly Property DeclaresCommand As Boolean

    Public Sub New(deviceId As String, keyId As String, deviceName As String, isOnline As Boolean, Optional lastSeen As String = "", Optional program As String = "",
                   Optional transport As RemoteControlTransportKind = RemoteControlTransportKind.Server, Optional declaresCommand As Boolean = True)
        Me.DeviceId = If(deviceId, "")
        Me.KeyId = If(keyId, "")
        Me.DeviceName = If(deviceName, "")
        Me.IsOnline = isOnline
        Me.LastSeen = If(lastSeen, "")
        Me.Program = If(program, "")
        Me.Transport = transport
        Me.DeclaresCommand = declaresCommand
    End Sub

    Public Overrides Function ToString() As String
        Return NameOf(RemoteControlCandidate)
    End Function

End Class
#End If
