Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Net
Imports System.Net.Sockets
Imports System.Runtime.ExceptionServices
Imports System.Threading
Imports System.Threading.Tasks

' FMSWIN-0957: the resource-producer surface for a host that has only Sza.ExchangeKit (DEVICE-EXCHANGE sections 3, 6,
' 7.5, 14.5, 17 and 27; WORKER-IPC 0.20 schema 3). The host starts and configures its own ExchangeKitShareWorker; this
' file seals each folder's access for the account's devices (item DI, never in clear - item DP), publishes the record,
' republishes after every welcome (items G, H, K) and when the recipient set moves (Sealed.Changed), splices incoming
' `open` tunnels to the worker's loopback listener (16 per resource, 5 s dial, close at once on unknown resource or down
' worker), and unpublishes on demand (calling InvalidatePinSessions first for a PIN-protected resource, item AH).
' No user-facing string lives here, and logs carry only 8-hex id tags (ExchangeIds.ForLog), never an access, PIN or password.

''' <summary>How a publish or unpublish call ended.</summary>
Public Enum ExchangeKitPublishOutcome
    ''' <summary>The server accepted the resource record (`published`).</summary>
    Published = 0
    ''' <summary>The device token is missing or no longer accepted: sign in again.</summary>
    SignInAgain = 1
    ''' <summary>No live connection or no answer within the wait.</summary>
    Offline = 2
    ''' <summary>The server does not list `sealed`: nothing is published in clear.</summary>
    UnsupportedByServer = 3
    ''' <summary>This device has no usable key to seal the resource with.</summary>
    MissingOwnKey = 4
    ''' <summary>This device holds a key, and the directory lists no other device of the account (item HQ).</summary>
    NoOtherDevice = 5
    ''' <summary>The share worker is not running, does not serve this folder, or lacks port, login or host-key fingerprint.</summary>
    WorkerNotReady = 6
    ''' <summary>A PIN was requested or set on the folder, and the worker does not report resource-PIN support or a PIN lock on it.</summary>
    PinUnsupportedByWorker = 7
    ''' <summary>The server refused the record; see <see cref="ExchangeKitPublishResult.RefusalReason"/>.</summary>
    Refused = 8
    ''' <summary>The resource is no longer published by this device.</summary>
    Unpublished = 9
End Enum

''' <summary>Current server state of one resource this device is publishing.</summary>
Public Enum ExchangeKitPublishedState
    ''' <summary>The server answered `published` for the latest record.</summary>
    Published = 0
    ''' <summary>Reconnecting or waiting to republish.</summary>
    Pending = 1
    ''' <summary>The last publish attempt was refused by the server.</summary>
    Refused = 2
End Enum

''' <summary>What the host asks the kit to publish from its own share worker.</summary>
Public NotInheritable Class ExchangeKitPublishRequest
    ''' <summary>The root name as configured on the host's <see cref="ExchangeKitShareWorker"/>.</summary>
    Public Property FolderName As String = ""
    ''' <summary>Optional display name shown to the account's other devices; empty uses <see cref="FolderName"/>.</summary>
    Public Property DisplayName As String = ""
    ''' <summary>Optional stable resource id from an earlier publish; empty generates a new id.</summary>
    Public Property ResourceId As String = ""
    ''' <summary>True when the host configured an access PIN on this folder and refuses to publish it unlocked.</summary>
    Public Property RequirePin As Boolean
    ''' <summary>FMSWIN-1505 / DEVICE-EXCHANGE 1.55 item JV: optional non-secret drive metadata for whole drives.
    ''' Leave Nothing for single shared folders.</summary>
    Public Property Drive As ExchangeKitResourceDrive = Nothing
End Class

''' <summary>The result of one publish or unpublish call.</summary>
Public NotInheritable Class ExchangeKitPublishResult
    Public ReadOnly Property Outcome As ExchangeKitPublishOutcome
    ''' <summary>The resource id assigned or targeted, else "".</summary>
    Public ReadOnly Property ResourceId As String
    ''' <summary>The server's wire refusal reason token, else "".</summary>
    Public ReadOnly Property RefusalReason As String

    Friend Sub New(outcome As ExchangeKitPublishOutcome, Optional resourceId As String = "", Optional refusalReason As String = "")
        Me.Outcome = outcome
        Me.ResourceId = If(resourceId, "")
        Me.RefusalReason = If(refusalReason, "")
    End Sub

    Public Overrides Function ToString() As String
        Return "ExchangeKitPublishResult " & Outcome.ToString()
    End Function
End Class

''' <summary>One folder this device currently publishes on an entry.</summary>
Public NotInheritable Class ExchangeKitPublishedResource
    Public ReadOnly Property ResourceId As String
    Public ReadOnly Property FolderName As String
    Public ReadOnly Property DisplayName As String
    Public ReadOnly Property PinProtected As Boolean
    Public ReadOnly Property State As ExchangeKitPublishedState

    Friend Sub New(resourceId As String, folderName As String, displayName As String, pinProtected As Boolean, state As ExchangeKitPublishedState)
        Me.ResourceId = If(resourceId, "")
        Me.FolderName = If(folderName, "")
        Me.DisplayName = If(displayName, "")
        Me.PinProtected = pinProtected
        Me.State = state
    End Sub
End Class

''' <summary>Per-entry resource producer for package hosts.</summary>
Friend NotInheritable Class ExchangeKitPublisher

    Friend Const MaxTunnelsPerResource As Integer = 16
    Friend Const WorkerDialTimeoutMs As Integer = 5000
    Friend Const DefaultPublishTimeoutMs As Integer = 10000
    Friend Shared ReadOnly TunnelIdleTimeout As TimeSpan = ExchangeBridgeOptions.DefaultIdleTimeout

    Private NotInheritable Class EntryRecord
        Public ReadOnly ResourceId As String
        Public ReadOnly FolderName As String
        Public DisplayName As String
        Public Worker As ExchangeKitShareWorker
        Public RequirePin As Boolean
        Public PinProtected As Boolean
        Public ListenPort As Integer
        Public State As ExchangeKitPublishedState
        Public LastRecipientRevision As Long
        Public Drive As ExchangeResourceDrive

        Friend Sub New(resourceId As String, folderName As String, displayName As String, worker As ExchangeKitShareWorker,
                       requirePin As Boolean, pinProtected As Boolean, listenPort As Integer, state As ExchangeKitPublishedState,
                       lastRecipientRevision As Long, Optional drive As ExchangeResourceDrive = Nothing)
            Me.ResourceId = resourceId
            Me.FolderName = folderName
            Me.DisplayName = displayName
            Me.Worker = worker
            Me.RequirePin = requirePin
            Me.PinProtected = pinProtected
            Me.ListenPort = listenPort
            Me.State = state
            Me.LastRecipientRevision = lastRecipientRevision
            Me.Drive = drive
        End Sub
    End Class

    Private ReadOnly _entryId As String
    Private ReadOnly _deviceId As String
    Private ReadOnly _loadOwnKey As Func(Of ExchangeDeviceKey)
    Private ReadOnly _log As Action(Of String)
    Private ReadOnly _nowUtc As Func(Of DateTime)
    Private ReadOnly _dialWorker As Func(Of Integer, CancellationToken, Task(Of Stream))

    Private ReadOnly _stateGate As New Object()
    Private ReadOnly _opGate As New SemaphoreSlim(1, 1)
    Private ReadOnly _resources As New Dictionary(Of String, EntryRecord)(StringComparer.Ordinal)
    Private ReadOnly _tunnels As New Dictionary(Of String, Integer)(StringComparer.Ordinal)
    Private _held As ExchangeKitClient.SessionUse
    Private _session As ExchangeControlSession
    Private _connectionToken As CancellationToken
    Private _hookedSealed As ExchangeSealedRecipients
    Private _republishPending As Integer
    Private _republishRunning As Integer

    Friend Sub New(entryId As String, deviceId As String, loadOwnKey As Func(Of ExchangeDeviceKey), log As Action(Of String),
                   Optional nowUtc As Func(Of DateTime) = Nothing,
                   Optional dialWorker As Func(Of Integer, CancellationToken, Task(Of Stream)) = Nothing)
        _entryId = If(entryId, "")
        _deviceId = If(deviceId, "")
        _loadOwnKey = loadOwnKey
        _log = If(log, Sub(line) Return)
        _nowUtc = If(nowUtc, Function() DateTime.UtcNow)
        _dialWorker = If(dialWorker, AddressOf DialWorkerLoopbackAsync)
    End Sub

    ' ---- pure rules (covered directly by ExchangeKitPublishTests) ------------------------------------------

    ''' <summary>The outcome that stops a publish before any frame goes out, or Nothing when it may proceed.</summary>
    Friend Shared Function Gate(signInAgain As Boolean, online As Boolean, serverSealed As Boolean,
                                hasOwnKey As Boolean, hasRecipients As Boolean, hasOtherDevice As Boolean,
                                workerReady As Boolean, pinUnsupported As Boolean) As ExchangeKitPublishOutcome?
        If signInAgain Then Return ExchangeKitPublishOutcome.SignInAgain
        If Not online Then Return ExchangeKitPublishOutcome.Offline
        If Not serverSealed Then Return ExchangeKitPublishOutcome.UnsupportedByServer
        If Not hasOwnKey Then Return ExchangeKitPublishOutcome.MissingOwnKey
        If Not hasRecipients Then Return If(hasOtherDevice, ExchangeKitPublishOutcome.MissingOwnKey, ExchangeKitPublishOutcome.NoOtherDevice)
        If Not workerReady Then Return ExchangeKitPublishOutcome.WorkerNotReady
        If pinUnsupported Then Return ExchangeKitPublishOutcome.PinUnsupportedByWorker
        Return Nothing
    End Function

    ''' <summary>DEVICE-EXCHANGE section 17 items AG-AH: a PIN-protected folder is published only when the worker
    ''' reports <c>resourcePinSupported</c> and the root reports <c>pinProtected</c>.</summary>
    Friend Shared Function IsPinUnsupported(requirePin As Boolean, status As ExchangeKitWorkerStatus, root As ExchangeKitServedRoot) As Boolean
        If status Is Nothing OrElse root Is Nothing Then Return False
        Return (requirePin OrElse root.PinProtected) AndAlso (Not status.ResourcePinSupported OrElse Not root.PinProtected)
    End Function

    ''' <summary>Builds the 6.2 `access` JSON from the worker status for one FMS-owned root. The host list carries
    ''' the worker's LAN address when reported (or stays empty, item HO: consumers reach it through the tunnel).</summary>
    Friend Shared Function BuildAccess(status As ExchangeKitWorkerStatus, folderName As String,
                                       ByRef accessJson As String, ByRef matchedRoot As ExchangeKitServedRoot) As Boolean
        accessJson = ""
        matchedRoot = Nothing
        If status Is Nothing OrElse String.IsNullOrWhiteSpace(folderName) Then Return False
        If Not status.Running OrElse status.ListenPort < 1 OrElse status.ListenPort > 65535 Then Return False
        If String.IsNullOrEmpty(status.Username) OrElse String.IsNullOrEmpty(status.Password) Then Return False
        If Not ExchangeTrust.IsFingerprint(status.Fingerprint) Then Return False
        If status.Roots Is Nothing Then Return False
        Dim target As ExchangeKitServedRoot = status.Roots.FirstOrDefault(
            Function(r) r IsNot Nothing AndAlso String.Equals(r.Name, folderName, StringComparison.Ordinal))
        If target Is Nothing Then Return False
        If Not String.IsNullOrEmpty(target.Owner) AndAlso Not String.Equals(target.Owner, "fms", StringComparison.Ordinal) Then Return False

        Dim hosts As New List(Of String)()
        If Not String.IsNullOrWhiteSpace(status.LanAddress) Then hosts.Add(status.LanAddress.Trim())
        Dim code As New FmsSftpCode(hosts, status.ListenPort, status.Username, status.Password, status.Fingerprint, "", "", False)
        If Not ExchangeResourceAccess.TryBuild(code, ExchangeResourceAccess.FallbackRoot(target.Name), accessJson) Then Return False
        matchedRoot = target
        Return True
    End Function

    ''' <summary>Seals <paramref name="accessJson"/> and builds the `sftp-share` record with `sealedAccess` and no
    ''' clear `access` (items DI, DP). False when sealing or record building fails. FMSWIN-1338: sets `recycleBin: true`
    ''' only when <paramref name="recycleBin"/> is True (item JI, DEVICE-EXCHANGE 1.49). FMSWIN-1505: emits `drive`
    ''' only when <paramref name="drive"/> is non-Nothing (item JV, DEVICE-EXCHANGE 1.55).</summary>
    Friend Shared Function TryBuildRecord(resourceId As String, deviceId As String, folderName As String, displayName As String,
                                          accessJson As String, pinProtected As Boolean, ownKey As ExchangeDeviceKey,
                                          recipients As IReadOnlyList(Of ExchangeSealedRecipient), updatedAtUtc As DateTime,
                                          ByRef recordJson As String, Optional recycleBin As Boolean = False,
                                          Optional drive As ExchangeResourceDrive = Nothing) As Boolean
        recordJson = ""
        If ownKey Is Nothing OrElse recipients Is Nothing OrElse recipients.Count = 0 Then Return False
        Dim info As ExchangeAccessInfo = Nothing
        If Not ExchangeResourceAccess.TryRead(accessJson, folderName, info) Then Return False
        Dim boxJson As String = ""
        If Not ExchangeSealedAccess.SealAccess(accessJson, resourceId, deviceId, ownKey, recipients, boxJson) Then Return False
        Dim name As String = If(displayName, "").Trim()
        If name.Length = 0 Then name = folderName
        Return ExchangeResourceRecordBuilder.TryBuild(resourceId, deviceId, name, "", "", Nothing, updatedAtUtc, recordJson,
                                                      pinProtected, boxJson, info.Code.Fingerprint, info.Root, recycleBin:=recycleBin, drive:=drive)
    End Function

    ''' <summary>Sends `InvalidatePinSessions` before unpublishing when any target is PIN-protected (item AH).</summary>
    Friend Shared Async Function RunUnpublishStepsAsync(resourceIds As IReadOnlyList(Of String), pinProtectedWorkers As IReadOnlyList(Of ExchangeKitShareWorker),
                                                        invalidatePin As Func(Of ExchangeKitShareWorker, Task),
                                                        sendUnpublish As Func(Of String, CancellationToken, Task(Of Boolean)),
                                                        ct As CancellationToken) As Task(Of Boolean)
        If pinProtectedWorkers IsNot Nothing AndAlso invalidatePin IsNot Nothing Then
            Dim seen As New HashSet(Of ExchangeKitShareWorker)()
            For Each w As ExchangeKitShareWorker In pinProtectedWorkers
                If w Is Nothing OrElse Not seen.Add(w) Then Continue For
                Await invalidatePin.Invoke(w).ConfigureAwait(False)
            Next
        End If
        Dim allSent As Boolean = True
        If resourceIds IsNot Nothing AndAlso sendUnpublish IsNot Nothing Then
            For Each id As String In resourceIds
                If String.IsNullOrEmpty(id) Then Continue For
                If Not Await sendUnpublish.Invoke(id, ct).ConfigureAwait(False) Then allSent = False
            Next
        End If
        Return allSent
    End Function

    ' ---- state and listing ----------------------------------------------------------------------------------

    Friend Function HasPublished() As Boolean
        SyncLock _stateGate
            Return _resources.Count > 0
        End SyncLock
    End Function

    Friend Function ListPublished() As IReadOnlyList(Of ExchangeKitPublishedResource)
        SyncLock _stateGate
            Return _resources.Values.Select(
                Function(r) New ExchangeKitPublishedResource(r.ResourceId, r.FolderName, r.DisplayName, r.PinProtected, r.State)).
                ToList().AsReadOnly()
        End SyncLock
    End Function

    Friend Function ActiveTunnels() As Integer
        SyncLock _stateGate
            Dim total As Integer = 0
            For Each count As Integer In _tunnels.Values
                total += count
            Next
            Return total
        End SyncLock
    End Function

    Friend Function TryGetHeldSession() As ExchangeKitClient.SessionUse
        SyncLock _stateGate
            Return _held
        End SyncLock
    End Function

    Private Function AdoptHeldLocked(candidate As ExchangeKitClient.SessionUse) As ExchangeKitClient.SessionUse
        If _held Is Nothing Then
            _held = candidate
            Return Nothing
        End If
        If Object.ReferenceEquals(_held, candidate) Then Return Nothing
        Return candidate
    End Function

    Private Function ReleaseHeldIfEmptyLocked() As ExchangeKitClient.SessionUse
        If _resources.Count > 0 Then Return Nothing
        Dim old As ExchangeKitClient.SessionUse = _held
        _held = Nothing
        Return old
    End Function

    Private Sub HookSealedLocked(session As ExchangeControlSession)
        If session Is Nothing OrElse Object.ReferenceEquals(_hookedSealed, session.Sealed) Then Return
        If _hookedSealed IsNot Nothing Then RemoveHandler _hookedSealed.Changed, AddressOf OnSealedChanged
        _hookedSealed = session.Sealed
        AddHandler _hookedSealed.Changed, AddressOf OnSealedChanged
    End Sub

    ' ---- publish / unpublish / republish --------------------------------------------------------------------

    Friend Async Function PublishOneAsync(held As ExchangeKitClient.SessionUse, live As ExchangeControlSession,
                                          worker As ExchangeKitShareWorker, request As ExchangeKitPublishRequest,
                                          timeoutMs As Integer, ct As CancellationToken) As Task(Of ExchangeKitPublishResult)
        Dim releaseCandidate As ExchangeKitClient.SessionUse = held
        Dim gateTaken As Boolean = False
        Dim result As ExchangeKitPublishResult = Nothing
        Dim failure As ExceptionDispatchInfo = Nothing
        Try
            Dim workerTimeout As Integer = Math.Min(Math.Max(timeoutMs, 1000), 4000)
            Dim statusAnswer As ExchangeKitWorkerAnswer = Await Task.Run(Function() worker.TryStatus(workerTimeout), ct).ConfigureAwait(False)
            Dim status As ExchangeKitWorkerStatus = If(statusAnswer IsNot Nothing AndAlso statusAnswer.Ok, statusAnswer.Status, Nothing)
            Dim accessJson As String = ""
            Dim matchedRoot As ExchangeKitServedRoot = Nothing
            Dim workerReady As Boolean = BuildAccess(status, request.FolderName, accessJson, matchedRoot)
            Dim pinUnsupported As Boolean = workerReady AndAlso IsPinUnsupported(request.RequirePin, status, matchedRoot)

            Await _opGate.WaitAsync(ct).ConfigureAwait(False)
            gateTaken = True
            Dim signInAgain As Boolean = live IsNot Nothing AndAlso live.State = ExchangeAgentState.SignInAgain
            Dim online As Boolean = live IsNot Nothing AndAlso live.State = ExchangeAgentState.Online AndAlso live.Model.HasSnapshot
            Dim serverSealed As Boolean = online AndAlso live.Sealed.ServerSealed
            Using ownKey As ExchangeDeviceKey = If(online AndAlso _loadOwnKey IsNot Nothing, _loadOwnKey.Invoke(), Nothing)
                Dim hasOwnKey As Boolean = ownKey IsNot Nothing AndAlso online AndAlso live.Sealed.HasOwnKey
                Dim recipients As IReadOnlyList(Of ExchangeSealedRecipient) = If(online, live.Sealed.ManualRecipients(True), Array.Empty(Of ExchangeSealedRecipient)())
                Dim hasRecipients As Boolean = recipients.Count > 0
                Dim hasOtherDevice As Boolean = online AndAlso ExchangeSealedRecipients.HasOtherDevice(live.Sealed)

                Dim stopped As ExchangeKitPublishOutcome? = Gate(signInAgain, online, serverSealed, hasOwnKey, hasRecipients, hasOtherDevice, workerReady, pinUnsupported)
                If stopped.HasValue Then
                    result = New ExchangeKitPublishResult(stopped.Value)
                Else
                    Dim resourceId As String = ResolveResourceId(request)
                    Dim displayName As String = If(request.DisplayName, "").Trim()
                    If displayName.Length = 0 Then displayName = matchedRoot.Name
                    Dim recipientRevision As Long = live.Sealed.Revision
                    Dim recordJson As String = ""
                    Dim recycleBin As Boolean = status.RecycleDeleteSupported AndAlso matchedRoot.RecycleBin
                    Dim drive As ExchangeResourceDrive = If(request.Drive IsNot Nothing, request.Drive.ToCore(), Nothing)
                    If Not TryBuildRecord(resourceId, _deviceId, matchedRoot.Name, displayName, accessJson, matchedRoot.PinProtected,
                                          ownKey, recipients, _nowUtc.Invoke(), recordJson, recycleBin, drive) Then
                        result = New ExchangeKitPublishResult(ExchangeKitPublishOutcome.Refused, resourceId)
                    Else
                        Dim reply As ExchangeEnvelope = Await live.RequestAsync(ExchangeMessages.Publish(recordJson),
                                                                                New String() {ExchangeEnvelopeTypes.Published},
                                                                                Math.Max(timeoutMs, 1000), ct).ConfigureAwait(False)
                        recordJson = ""
                        If reply Is Nothing Then
                            result = New ExchangeKitPublishResult(ExchangeKitPublishOutcome.Offline, resourceId)
                        ElseIf reply.Is(ExchangeEnvelopeTypes.Published) Then
                            SyncLock _stateGate
                                _session = live
                                HookSealedLocked(live)
                                _resources(resourceId) = New EntryRecord(resourceId, matchedRoot.Name, displayName, worker,
                                                                         request.RequirePin, matchedRoot.PinProtected, status.ListenPort,
                                                                         ExchangeKitPublishedState.Published, recipientRevision, drive)
                                releaseCandidate = AdoptHeldLocked(held)
                            End SyncLock
                            _log.Invoke("Exchange kit: published resource " & ExchangeIds.ForLog(resourceId))
                            result = New ExchangeKitPublishResult(ExchangeKitPublishOutcome.Published, resourceId)
                        Else
                            Dim reason As String = If(reply.Text("reason"), "")
                            If reason.Length = 0 Then reason = ExchangeRefusals.WireName(reply.Refusal())
                            _log.Invoke("Exchange kit: publish refused for resource " & ExchangeIds.ForLog(resourceId))
                            result = New ExchangeKitPublishResult(ExchangeKitPublishOutcome.Refused, resourceId, reason)
                        End If
                    End If
                End If
            End Using
        Catch ex As Exception
            failure = ExceptionDispatchInfo.Capture(ex)
        Finally
            If gateTaken Then _opGate.Release()
        End Try
        If releaseCandidate IsNot Nothing Then
            Try
                Await releaseCandidate.CloseAsync().ConfigureAwait(False)
            Catch
            End Try
        End If
        failure?.Throw()
        Return result
    End Function

    Private Function ResolveResourceId(request As ExchangeKitPublishRequest) As String
        If Not String.IsNullOrEmpty(request.ResourceId) Then Return request.ResourceId
        SyncLock _stateGate
            For Each existing As EntryRecord In _resources.Values
                If String.Equals(existing.FolderName, request.FolderName, StringComparison.Ordinal) Then Return existing.ResourceId
            Next
        End SyncLock
        Return ExchangeIds.NewId()
    End Function

    ''' <summary>A record for a resource this process run never announced: only its id is known.</summary>
    Private Shared Function Unannounced(resourceId As String) As EntryRecord
        Return New EntryRecord(resourceId, "", "", Nothing, False, False, 0, ExchangeKitPublishedState.Pending, 0L)
    End Function

    ''' <summary>True when this run announced the resource and has not unpublished it.</summary>
    Friend Function Holds(resourceId As String) As Boolean
        SyncLock _stateGate
            Return _resources.ContainsKey(resourceId)
        End SyncLock
    End Function

    ''' <param name="connected">The stream for an id this run did not announce; Nothing answers Offline for such an id.</param>
    Friend Async Function UnpublishOneAsync(resourceId As String, timeoutMs As Integer, ct As CancellationToken,
                                            Optional connected As ExchangeControlSession = Nothing) As Task(Of ExchangeKitPublishResult)
        Dim releaseHeld As ExchangeKitClient.SessionUse = Nothing
        Dim target As EntryRecord = Nothing
        Dim live As ExchangeControlSession = Nothing
        Await _opGate.WaitAsync(ct).ConfigureAwait(False)
        Dim result As ExchangeKitPublishResult = Nothing
        Dim failure As ExceptionDispatchInfo = Nothing
        Try
            Dim found As Boolean = False
            SyncLock _stateGate
                found = _resources.TryGetValue(resourceId, target)
                If found Then
                    _resources.Remove(resourceId)
                    live = If(_held IsNot Nothing, _held.Session.LiveControlSession(), _session)
                    releaseHeld = ReleaseHeldIfEmptyLocked()
                End If
            End SyncLock
            If Not found Then
                target = Unannounced(resourceId)
                live = connected
            End If
            Dim outcome As ExchangeKitPublishOutcome = Await SendUnpublishBatchAsync({target}, live, timeoutMs, ct).ConfigureAwait(False)
            If outcome = ExchangeKitPublishOutcome.Unpublished Then _log.Invoke("Exchange kit: unpublished resource " & ExchangeIds.ForLog(resourceId))
            result = New ExchangeKitPublishResult(outcome, resourceId)
        Catch ex As Exception
            failure = ExceptionDispatchInfo.Capture(ex)
        Finally
            _opGate.Release()
        End Try
        If releaseHeld IsNot Nothing Then
            Try
                Await releaseHeld.CloseAsync().ConfigureAwait(False)
            Catch
            End Try
        End If
        failure?.Throw()
        Return result
    End Function

    ''' <param name="connected">The stream to send on; Nothing uses the held one.</param>
    ''' <param name="listedIds">Ids the server lists for this device, announced in this run or not.</param>
    Friend Async Function UnpublishAllAsync(timeoutMs As Integer, ct As CancellationToken,
                                            Optional connected As ExchangeControlSession = Nothing,
                                            Optional listedIds As IReadOnlyList(Of String) = Nothing) As Task(Of ExchangeKitPublishResult)
        Dim releaseHeld As ExchangeKitClient.SessionUse = Nothing
        Dim targets As List(Of EntryRecord) = Nothing
        Dim live As ExchangeControlSession = Nothing
        Await _opGate.WaitAsync(ct).ConfigureAwait(False)
        Dim result As ExchangeKitPublishResult = Nothing
        Dim failure As ExceptionDispatchInfo = Nothing
        Try
            SyncLock _stateGate
                Dim all As List(Of EntryRecord) = _resources.Values.ToList()
                If listedIds IsNot Nothing Then
                    all.AddRange(listedIds.Where(Function(id) Not _resources.ContainsKey(id)).Select(Function(id) Unannounced(id)).ToList())
                End If
                If all.Count > 0 Then
                    targets = all
                    live = If(connected, If(_held IsNot Nothing, _held.Session.LiveControlSession(), _session))
                    _resources.Clear()
                End If
                releaseHeld = ReleaseHeldIfEmptyLocked()
            End SyncLock
            If targets Is Nothing Then
                result = New ExchangeKitPublishResult(ExchangeKitPublishOutcome.Unpublished)
            Else
                Dim outcome As ExchangeKitPublishOutcome = Await SendUnpublishBatchAsync(targets, live, timeoutMs, ct).ConfigureAwait(False)
                _log.Invoke("Exchange kit: unpublished " & targets.Count.ToString(Globalization.CultureInfo.InvariantCulture) & " resource(s)")
                result = New ExchangeKitPublishResult(outcome)
            End If
        Catch ex As Exception
            failure = ExceptionDispatchInfo.Capture(ex)
        Finally
            _opGate.Release()
        End Try
        If releaseHeld IsNot Nothing Then
            Try
                Await releaseHeld.CloseAsync().ConfigureAwait(False)
            Catch
            End Try
        End If
        failure?.Throw()
        Return result
    End Function

    Private Async Function SendUnpublishBatchAsync(targets As IReadOnlyList(Of EntryRecord), live As ExchangeControlSession,
                                                   timeoutMs As Integer, ct As CancellationToken) As Task(Of ExchangeKitPublishOutcome)
        Dim pinWorkers As New List(Of ExchangeKitShareWorker)()
        Dim ids As New List(Of String)(targets.Count)
        For Each item As EntryRecord In targets
            ids.Add(item.ResourceId)
            If item.PinProtected AndAlso item.Worker IsNot Nothing Then pinWorkers.Add(item.Worker)
        Next
        Dim workerTimeout As Integer = Math.Min(Math.Max(timeoutMs, 1000), 5000)
        Dim invalidate As Func(Of ExchangeKitShareWorker, Task) =
            Async Function(w)
                Try
                    Await Task.Run(Function() w.InvalidatePinSessions(workerTimeout), ct).ConfigureAwait(False)
                Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is TimeoutException OrElse TypeOf ex Is UnauthorizedAccessException
                    _log.Invoke("Exchange kit: worker PIN invalidation skipped (worker unreachable)")
                End Try
            End Function
        If live Is Nothing Then
            Await RunUnpublishStepsAsync(Array.Empty(Of String)(), pinWorkers, invalidate, Nothing, ct).ConfigureAwait(False)
            Return ExchangeKitPublishOutcome.Offline
        End If
        If live.State = ExchangeAgentState.SignInAgain Then
            Await RunUnpublishStepsAsync(Array.Empty(Of String)(), pinWorkers, invalidate, Nothing, ct).ConfigureAwait(False)
            Return ExchangeKitPublishOutcome.SignInAgain
        End If
        Dim sentAll As Boolean = Await RunUnpublishStepsAsync(
            ids, pinWorkers, invalidate,
            Function(id, token) live.SendAsync(ExchangeMessages.Unpublish(id), token),
            ct).ConfigureAwait(False)
        Return If(sentAll, ExchangeKitPublishOutcome.Unpublished, ExchangeKitPublishOutcome.Offline)
    End Function

    ' ---- welcome and recipient-set republish (items G, H, K, DI) --------------------------------------------

    Friend Async Function OnWelcomeAsync(session As ExchangeControlSession, ct As CancellationToken) As Task
        Dim hasAny As Boolean
        SyncLock _stateGate
            _session = session
            _connectionToken = ct
            HookSealedLocked(session)
            hasAny = _resources.Count > 0
            If hasAny Then
                For Each r As EntryRecord In _resources.Values
                    r.State = ExchangeKitPublishedState.Pending
                    r.LastRecipientRevision = -1L
                Next
            End If
        End SyncLock
        If Not hasAny OrElse session Is Nothing Then Return
        ' On a reconnect of the same session the directory is already known and we republish before `list` (items G, H, K).
        ' On a first welcome the directory has not arrived yet; Sealed.Changed fires after `directory` and runs the republish.
        If session.Sealed.ManualRecipients(True).Count = 0 Then Return
        Await RepublishAllAsync(session, ct).ConfigureAwait(False)
    End Function

    Private Sub OnSealedChanged(sender As Object, e As EventArgs)
        Dim hasAny As Boolean
        SyncLock _stateGate
            hasAny = _resources.Count > 0 AndAlso _session IsNot Nothing
        End SyncLock
        If Not hasAny Then Return
        Volatile.Write(_republishPending, 1)
        If Interlocked.CompareExchange(_republishRunning, 1, 0) <> 0 Then Return
        Dim unused As Task = Task.Run(AddressOf RepublishOnSealedChangedAsync)
    End Sub

    Private Async Function RepublishOnSealedChangedAsync() As Task
        Try
            Do
                Volatile.Write(_republishPending, 0)
                Dim session As ExchangeControlSession
                Dim ct As CancellationToken
                SyncLock _stateGate
                    session = _session
                    ct = _connectionToken
                End SyncLock
                If session Is Nothing OrElse ct.IsCancellationRequested Then Return
                Await RepublishAllAsync(session, ct).ConfigureAwait(False)
            Loop While Volatile.Read(_republishPending) <> 0
        Catch ex As OperationCanceledException
        Catch ex As Exception When Not TypeOf ex Is OutOfMemoryException
            _log.Invoke("Exchange kit: republish failed (" & ex.GetType().Name & ")")
        Finally
            Volatile.Write(_republishRunning, 0)
            If Volatile.Read(_republishPending) <> 0 AndAlso Interlocked.CompareExchange(_republishRunning, 1, 0) = 0 Then
                Dim again As Task = Task.Run(AddressOf RepublishOnSealedChangedAsync)
            End If
        End Try
    End Function

    Friend Async Function RepublishAllAsync(session As ExchangeControlSession, ct As CancellationToken) As Task
        If session Is Nothing Then Return
        Await _opGate.WaitAsync(ct).ConfigureAwait(False)
        Try
            Dim snapshot As List(Of EntryRecord)
            SyncLock _stateGate
                If _resources.Count = 0 Then Return
                snapshot = _resources.Values.ToList()
            End SyncLock
            If Not session.Sealed.ServerSealed OrElse Not session.Sealed.HasOwnKey Then Return
            Dim recipientRevision As Long = session.Sealed.Revision
            Dim recipients As IReadOnlyList(Of ExchangeSealedRecipient) = session.Sealed.ManualRecipients(True)
            If recipients.Count = 0 Then Return

            Using ownKey As ExchangeDeviceKey = If(_loadOwnKey IsNot Nothing, _loadOwnKey.Invoke(), Nothing)
                If ownKey Is Nothing Then Return
                For Each item As EntryRecord In snapshot
                    ct.ThrowIfCancellationRequested()
                    If item.State = ExchangeKitPublishedState.Published AndAlso item.LastRecipientRevision = recipientRevision Then Continue For
                    Dim answer As ExchangeKitWorkerAnswer = Await Task.Run(Function() item.Worker.TryStatus(4000), ct).ConfigureAwait(False)
                    Dim status As ExchangeKitWorkerStatus = If(answer IsNot Nothing AndAlso answer.Ok, answer.Status, Nothing)
                    Dim accessJson As String = ""
                    Dim matchedRoot As ExchangeKitServedRoot = Nothing
                    If Not BuildAccess(status, item.FolderName, accessJson, matchedRoot) OrElse
                       IsPinUnsupported(item.RequirePin, status, matchedRoot) Then
                        SyncLock _stateGate
                            If _resources.ContainsKey(item.ResourceId) Then item.State = ExchangeKitPublishedState.Pending
                        End SyncLock
                        Continue For
                    End If
                    Dim recordJson As String = ""
                    Dim recycleBin As Boolean = status.RecycleDeleteSupported AndAlso matchedRoot.RecycleBin
                    If Not TryBuildRecord(item.ResourceId, _deviceId, matchedRoot.Name, item.DisplayName, accessJson, matchedRoot.PinProtected,
                                          ownKey, recipients, _nowUtc.Invoke(), recordJson, recycleBin, item.Drive) Then
                        SyncLock _stateGate
                            If _resources.ContainsKey(item.ResourceId) Then item.State = ExchangeKitPublishedState.Refused
                        End SyncLock
                        Continue For
                    End If
                    Dim reply As ExchangeEnvelope = Await session.RequestAsync(ExchangeMessages.Publish(recordJson),
                                                                               New String() {ExchangeEnvelopeTypes.Published},
                                                                               DefaultPublishTimeoutMs, ct).ConfigureAwait(False)
                    recordJson = ""
                    SyncLock _stateGate
                        If Not _resources.ContainsKey(item.ResourceId) Then Continue For
                        item.ListenPort = status.ListenPort
                        item.PinProtected = matchedRoot.PinProtected
                        If reply Is Nothing Then
                            item.State = ExchangeKitPublishedState.Pending
                        ElseIf reply.Is(ExchangeEnvelopeTypes.Published) Then
                            item.State = ExchangeKitPublishedState.Published
                            item.LastRecipientRevision = recipientRevision
                            _log.Invoke("Exchange kit: republished resource " & ExchangeIds.ForLog(item.ResourceId))
                        Else
                            item.State = ExchangeKitPublishedState.Refused
                            _log.Invoke("Exchange kit: republish refused for resource " & ExchangeIds.ForLog(item.ResourceId))
                        End If
                    End SyncLock
                Next
            End Using
        Finally
            _opGate.Release()
        End Try
    End Function

    ' ---- `open` tunnel splice (16 per resource, 5 s dial, close at once on unknown/down) --------------------

    Friend Sub HandleOpenMessage(session As ExchangeControlSession, message As ExchangeEnvelope)
        If session Is Nothing OrElse message Is Nothing OrElse Not message.Is(ExchangeEnvelopeTypes.Open) Then Return
        Dim tunnelId As String = message.Text("tunnelId")
        Dim resourceId As String = message.Text("resourceId")
        Dim ct As CancellationToken
        SyncLock _stateGate
            ct = _connectionToken
        End SyncLock
        Dim unused As Task = Task.Run(Function() HandleOpenAsync(session, tunnelId, resourceId, ct))
    End Sub

    Friend Function TryAcquireTunnelSlot(resourceId As String, ByRef listenPort As Integer) As Boolean
        listenPort = 0
        If String.IsNullOrEmpty(resourceId) Then Return False
        SyncLock _stateGate
            Dim item As EntryRecord = Nothing
            If Not _resources.TryGetValue(resourceId, item) Then Return False
            If item.State <> ExchangeKitPublishedState.Published OrElse item.ListenPort <= 0 Then Return False
            Dim active As Integer = 0
            _tunnels.TryGetValue(resourceId, active)
            If active >= MaxTunnelsPerResource Then Return False
            _tunnels(resourceId) = active + 1
            listenPort = item.ListenPort
            Return True
        End SyncLock
    End Function

    Friend Sub ReleaseTunnelSlot(resourceId As String)
        If String.IsNullOrEmpty(resourceId) Then Return
        SyncLock _stateGate
            Dim active As Integer = 0
            If _tunnels.TryGetValue(resourceId, active) Then
                If active <= 1 Then _tunnels.Remove(resourceId) Else _tunnels(resourceId) = active - 1
            End If
        End SyncLock
    End Sub

    Friend Async Function HandleOpenAsync(session As ExchangeControlSession, tunnelId As String, resourceId As String,
                                          ct As CancellationToken) As Task
        If String.IsNullOrEmpty(tunnelId) OrElse session Is Nothing Then Return
        Dim port As Integer = 0
        Dim counted As Boolean = TryAcquireTunnelSlot(resourceId, port)
        Dim workerStream As Stream = Nothing
        Dim attached As ExchangeOpenResult = Nothing
        Try
            If counted AndAlso port > 0 Then
                Using dial As CancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(ct)
                    dial.CancelAfter(WorkerDialTimeoutMs)
                    Try
                        workerStream = Await _dialWorker.Invoke(port, dial.Token).ConfigureAwait(False)
                    Catch ex As Exception When TypeOf ex Is OperationCanceledException OrElse TypeOf ex Is SocketException OrElse TypeOf ex Is IOException
                        workerStream = Nothing
                    End Try
                End Using
            End If
            Dim opts As ExchangeControlOptions = session.ConnectionOptions
            attached = Await ExchangeDataStreams.AttachAsync(opts.Transport, opts.Server, opts.Pin, opts.Credentials, opts.ProductVersion, tunnelId, ct).ConfigureAwait(False)
            If attached Is Nothing OrElse Not attached.IsConnected Then Return
            If workerStream Is Nothing Then
                _log.Invoke("Exchange kit: tunnel " & ExchangeIds.ForLog(tunnelId) & " answered by closing (no resource or no worker)")
                Return
            End If
            Dim result As ExchangeBridgeResult = Await ExchangeBridge.RunAsync(attached.Stream, workerStream,
                                                                               New ExchangeBridgeOptions With {.IdleTimeout = TunnelIdleTimeout}, ct).ConfigureAwait(False)
            _log.Invoke("Exchange kit: tunnel " & ExchangeIds.ForLog(tunnelId) & " ended (" & result.Ended.ToString() & ")")
        Catch ex As Exception When TypeOf ex Is OperationCanceledException OrElse TypeOf ex Is IOException OrElse
                                   TypeOf ex Is ObjectDisposedException OrElse TypeOf ex Is ExchangeWireException
        Finally
            Try : workerStream?.Dispose() : Catch : End Try
            Try : attached?.Dispose() : Catch : End Try
            If counted Then ReleaseTunnelSlot(resourceId)
        End Try
    End Function

    Friend Shared Async Function DialWorkerLoopbackAsync(port As Integer, ct As CancellationToken) As Task(Of Stream)
        Dim client As New TcpClient(AddressFamily.InterNetwork)
        Try
            client.NoDelay = True
            Await client.ConnectAsync(IPAddress.Loopback, port, ct).ConfigureAwait(False)
            Return client.GetStream()
        Catch
            client.Dispose()
            Throw
        End Try
    End Function

    ''' <summary>Test seam: registers a published resource directly so tunnel cap and open-splice tests need no server.</summary>
    Friend Sub SeedPublishedForTest(resourceId As String, folderName As String, listenPort As Integer,
                                    Optional pinProtected As Boolean = False, Optional state As ExchangeKitPublishedState = ExchangeKitPublishedState.Published)
        SyncLock _stateGate
            _resources(resourceId) = New EntryRecord(resourceId, folderName, folderName, Nothing, False, pinProtected, listenPort, state, 0L)
        End SyncLock
    End Sub

End Class

Partial Public NotInheritable Class ExchangeKitClient

    Private ReadOnly _publishers As New Dictionary(Of String, ExchangeKitPublisher)(StringComparer.Ordinal)

    Private Function PublisherFor(entry As ExchangeEntry) As ExchangeKitPublisher
        SyncLock _publishers
            Dim publisher As ExchangeKitPublisher = Nothing
            If Not _publishers.TryGetValue(entry.Id, publisher) Then
                Dim entryId As String = entry.Id
                Dim deviceId As String = entry.DeviceId
                publisher = New ExchangeKitPublisher(entryId, deviceId,
                                                     Function() _ports.Entries.DeviceKeysFor(entryId).TryLoad(deviceId),
                                                     _ports.Log)
                _publishers(entryId) = publisher
            End If
            Return publisher
        End SyncLock
    End Function

    Private Function TryPublisherFor(entryId As String) As ExchangeKitPublisher
        SyncLock _publishers
            Dim publisher As ExchangeKitPublisher = Nothing
            _publishers.TryGetValue(entryId, publisher)
            Return publisher
        End SyncLock
    End Function

    Friend Function OnPublishWelcomeAsync(entryId As String, session As ExchangeControlSession, ct As CancellationToken) As Task
        Dim publisher As ExchangeKitPublisher = TryPublisherFor(entryId)
        If publisher Is Nothing Then Return Task.CompletedTask
        Return publisher.OnWelcomeAsync(session, ct)
    End Function

    Friend Function RepublishForCircleAsync(entryId As String, session As ExchangeControlSession, ct As CancellationToken) As Task
        Dim publisher As ExchangeKitPublisher = TryPublisherFor(entryId)
        If publisher Is Nothing Then Return Task.CompletedTask
        Return publisher.RepublishAllAsync(session, ct)
    End Function

    Friend Sub HandleOpen(entryId As String, session As ExchangeControlSession, message As ExchangeEnvelope)
        Dim publisher As ExchangeKitPublisher = TryPublisherFor(entryId)
        If publisher Is Nothing Then Return
        publisher.HandleOpenMessage(session, message)
    End Sub

    Friend Async Function ReleasePublisherAsync(entryId As String, timeoutMs As Integer, ct As CancellationToken) As Task
        Dim publisher As ExchangeKitPublisher = TryPublisherFor(entryId)
        If publisher Is Nothing Then Return
        Await publisher.UnpublishAllAsync(timeoutMs, ct).ConfigureAwait(False)
        SyncLock _publishers
            _publishers.Remove(entryId)
        End SyncLock
    End Function

    ''' <summary>Publishes one folder served by the host's own <see cref="ExchangeKitShareWorker"/> as a resource of this
    ''' device (DEVICE-EXCHANGE sections 3, 6, 17 and 27). Holds the entry's shared control stream open while any folder is
    ''' published, republishes after every reconnect, and answers incoming tunnel openings.</summary>
    ''' <param name="timeoutMs">The longest the wait for the account's directory and the server's answer takes.</param>
    Public Async Function PublishFolderAsync(entryId As String, worker As ExchangeKitShareWorker, request As ExchangeKitPublishRequest,
                                             timeoutMs As Integer, Optional ct As CancellationToken = Nothing) As Task(Of ExchangeKitPublishResult)
        If worker Is Nothing Then Throw New ArgumentNullException(NameOf(worker))
        If request Is Nothing Then Throw New ArgumentNullException(NameOf(request))
        If String.IsNullOrWhiteSpace(request.FolderName) Then Throw New ArgumentException("FolderName is required", NameOf(request))
        If Not String.IsNullOrEmpty(request.ResourceId) AndAlso Not ExchangeIds.IsValidId(request.ResourceId) Then
            Throw New ArgumentException("ResourceId is not a valid id", NameOf(request))
        End If
        Dim entry As ExchangeEntry = EntryOf(entryId)
        Try
            Dim address As ExchangeServerAddress = Nothing
            CredentialsOf(entry, address)
        Catch ex As ExchangeKitSignInRequiredException
            Return New ExchangeKitPublishResult(ExchangeKitPublishOutcome.SignInAgain)
        End Try

        Dim publisher As ExchangeKitPublisher = PublisherFor(entry)
        Dim held As SessionUse = Await AcquireAsync(entry, ct).ConfigureAwait(False)
        Dim handedOff As Boolean = False
        Dim result As ExchangeKitPublishResult = Nothing
        Dim failure As ExceptionDispatchInfo = Nothing
        Try
            Dim dirFailed As Boolean = False
            Try
                Await DirectoryOfAsync(held.Session, timeoutMs, ct).ConfigureAwait(False)
            Catch ex As ExchangeKitSignInRequiredException
                dirFailed = True
                result = New ExchangeKitPublishResult(ExchangeKitPublishOutcome.SignInAgain)
            End Try
            If Not dirFailed Then
                Dim live As ExchangeControlSession = held.Session.LiveControlSession()
                handedOff = True
                result = Await publisher.PublishOneAsync(held, live, worker, request, timeoutMs, ct).ConfigureAwait(False)
            End If
        Catch ex As Exception
            failure = ExceptionDispatchInfo.Capture(ex)
        End Try
        If Not handedOff Then
            Try
                Await held.CloseAsync().ConfigureAwait(False)
            Catch
            End Try
        End If
        failure?.Throw()
        Return result
    End Function

    ''' <summary>The resources this device currently publishes on <paramref name="entryId"/>. Makes no network call.</summary>
    Public Function ListPublished(entryId As String) As IReadOnlyList(Of ExchangeKitPublishedResource)
        Dim entry As ExchangeEntry = EntryOf(entryId)
        Dim publisher As ExchangeKitPublisher = TryPublisherFor(entry.Id)
        If publisher Is Nothing Then Return Array.Empty(Of ExchangeKitPublishedResource)()
        Return publisher.ListPublished()
    End Function

    ''' <summary>Stops publishing one resource of this device, including one published by an earlier run of the host.
    ''' <c>Unpublished</c> means the frame was sent to the server; <c>Offline</c> or <c>SignInAgain</c> means the server was
    ''' not told, so the host keeps the id and calls again. Sends <c>InvalidatePinSessions</c> to the worker first when a
    ''' resource announced in this run was PIN-protected, and releases the held session with the last resource.</summary>
    ''' <param name="timeoutMs">The longest the wait for a connection takes.</param>
    Public Async Function UnpublishAsync(entryId As String, resourceId As String, timeoutMs As Integer,
                                         Optional ct As CancellationToken = Nothing) As Task(Of ExchangeKitPublishResult)
        If Not ExchangeIds.IsValidId(resourceId) Then Throw New ArgumentException("ResourceId is not a valid id", NameOf(resourceId))
        Dim entry As ExchangeEntry = EntryOf(entryId)
        Dim publisher As ExchangeKitPublisher = PublisherFor(entry)
        If publisher.Holds(resourceId) Then Return Await publisher.UnpublishOneAsync(resourceId, timeoutMs, ct).ConfigureAwait(False)

        Dim link As WithdrawLink = Await ConnectToWithdrawAsync(entry, timeoutMs, ct).ConfigureAwait(False)
        Dim result As ExchangeKitPublishResult = Nothing
        Dim failure As ExceptionDispatchInfo = Nothing
        Try
            If link.Live Is Nothing Then
                result = New ExchangeKitPublishResult(link.Stopped, resourceId)
            Else
                result = Await publisher.UnpublishOneAsync(resourceId, timeoutMs, ct, link.Live).ConfigureAwait(False)
            End If
        Catch ex As Exception
            failure = ExceptionDispatchInfo.Capture(ex)
        End Try
        If link.Held IsNot Nothing Then Await link.Held.CloseAsync().ConfigureAwait(False)
        failure?.Throw()
        Return result
    End Function

    ''' <summary>Stops publishing every resource of this device on <paramref name="entryId"/>, including those the server
    ''' still lists from an earlier run, and releases the held session. <c>Offline</c> or <c>SignInAgain</c> means the
    ''' server was not told about all of them.</summary>
    Public Async Function UnpublishAllAsync(entryId As String, timeoutMs As Integer,
                                            Optional ct As CancellationToken = Nothing) As Task(Of ExchangeKitPublishResult)
        Dim entry As ExchangeEntry = EntryOf(entryId)
        Dim publisher As ExchangeKitPublisher = PublisherFor(entry)

        Dim link As WithdrawLink = Await ConnectToWithdrawAsync(entry, timeoutMs, ct).ConfigureAwait(False)
        Dim result As ExchangeKitPublishResult = Nothing
        Dim failure As ExceptionDispatchInfo = Nothing
        Try
            Dim listed As List(Of String) = Nothing
            If link.Live IsNot Nothing Then
                listed = link.Live.Model.Snapshot().Resources.
                    Where(Function(r) String.Equals(r.DeviceId, entry.DeviceId, StringComparison.Ordinal)).
                    Select(Function(r) r.ResourceId).ToList()
            End If
            result = Await publisher.UnpublishAllAsync(timeoutMs, ct, link.Live, listed).ConfigureAwait(False)
            If link.Live Is Nothing Then result = New ExchangeKitPublishResult(link.Stopped)
        Catch ex As Exception
            failure = ExceptionDispatchInfo.Capture(ex)
        End Try
        If link.Held IsNot Nothing Then Await link.Held.CloseAsync().ConfigureAwait(False)
        failure?.Throw()
        Return result
    End Function

    ''' <summary>A lease on the entry's stream for a withdrawal. <c>Live</c> is Nothing when the server cannot be told,
    ''' and <c>Stopped</c> then says why.</summary>
    Private NotInheritable Class WithdrawLink
        Public Held As SessionUse
        Public Live As ExchangeControlSession
        Public Stopped As ExchangeKitPublishOutcome = ExchangeKitPublishOutcome.Offline
    End Class

    Private Async Function ConnectToWithdrawAsync(entry As ExchangeEntry, timeoutMs As Integer,
                                                  ct As CancellationToken) As Task(Of WithdrawLink)
        Dim link As New WithdrawLink()
        Try
            Dim address As ExchangeServerAddress = Nothing
            CredentialsOf(entry, address)
        Catch ex As ExchangeKitSignInRequiredException
            link.Stopped = ExchangeKitPublishOutcome.SignInAgain
            Return link
        End Try

        link.Held = Await AcquireAsync(entry, ct).ConfigureAwait(False)
        Dim failure As ExceptionDispatchInfo = Nothing
        Try
            Await DirectoryOfAsync(link.Held.Session, timeoutMs, ct).ConfigureAwait(False)
            Dim live As ExchangeControlSession = link.Held.Session.LiveControlSession()
            If live IsNot Nothing AndAlso live.State = ExchangeAgentState.Online AndAlso live.Model.HasSnapshot Then link.Live = live
        Catch ex As ExchangeKitSignInRequiredException
            link.Stopped = ExchangeKitPublishOutcome.SignInAgain
        Catch ex As Exception
            failure = ExceptionDispatchInfo.Capture(ex)
        End Try
        If failure IsNot Nothing Then
            Await link.Held.CloseAsync().ConfigureAwait(False)
            failure.Throw()
        End If
        Return link
    End Function

End Class
