#If Not NETFRAMEWORK Or EXCHANGEKIT_CORE Then
Option Strict On

Imports System.Collections.Generic
Imports System.Threading
Imports System.Threading.Tasks

' FMSWIN-0625 P4. REMOTE-CONTROL 0.11 over the DEVICE-EXCHANGE 1.30 Drive command carrier (items HH to HJ of DRIVE-COMMAND-2026-12-04):
' the TARGET half of the Drive channel. An <see cref="IExchangeCommandChannel"/> over the packet queue lets <see cref="ExchangeCommandTarget"/>
' (the judge, the ring, the consent, the sealed answer) run UNCHANGED over Drive exactly as it does over the exchange server's control stream.
'
'   - The packets are item HH's (the queue writes them, ExchangeDriveQueue.SendCommandRequestAsync / SendCommandResultAsync): a
'     COMMAND_REQUEST is payload-less and carries one manifest member `command` - the sealed box of item DH, context command:<requestId>,
'     addressed to the one target device; a COMMAND_RESULT carries `inReplyTo` and one member `result`, context command-result:<requestId>.
'   - THE BOX IS THE ONLY AUTHORITY (item HH). The target takes the controller from the box's `from` and the key it trusts for that device -
'     never from the manifest, whose `senderDeviceId` and `targetDeviceName` are addressing and display only. The request envelope this file
'     builds therefore hands the target the request id and the box alone: no clear `fromDeviceId` at all, so a lying manifest cannot even be
'     compared against the box, and the answer is sealed to the box's sender.
'   - Trust on first use is item DG's, on the Drive device record's `e2eKey` (item HI): the first sight of a device that declares `e2e-v1`
'     pins its key in the process's ONE sealed-trust store, under this device's id as the scope - the same store, the same scope, the same
'     rule the exchange entry uses. A later record whose key differs never opens (key-changed, sealed nothing).
'   - A CLEAR COMMAND IS NEVER ACCEPTED (item HH, REMOTE-CONTROL rule 23): a `command` member that is not a box the target can open is
'     refused `sealed-failed` by the target, logged in the person's log, nothing runs - and the packet is left to its expiry, never deleted
'     by this target.
'   - Item HJ: the target deletes a COMMAND_REQUEST once it has written its answer (a refusal is an answer); any device with the channel on
'     deletes a command packet past its expiry (the poll's generic sweep, ExchangeDriveQueue.PollAsync).
'
' No window, no registry, no viewer-only or Share-Manager-only symbol: the folder is linked into both programs and into the tests.

''' <summary>The Drive command channel of ONE request: an <see cref="IExchangeCommandChannel"/> whose way out writes the sealed
''' COMMAND_RESULT packet (item HH). <see cref="AnswerWritten"/> tells the host the answer landed, so it deletes the request folder
''' (item HJ); a request refused without an answer (`sealed-failed`) is never deleted by this target.</summary>
Friend NotInheritable Class ExchangeDriveCommandChannel
    Implements IExchangeCommandChannel

    Private ReadOnly _queue As ExchangeDriveQueue
    Private ReadOnly _ownDeviceId As String
    Private ReadOnly _loadOwnKey As Func(Of ExchangeDeviceKey)
    Private ReadOnly _trust As IExchangeSealedTrustStore
    ''' <summary>The devices of the account as the last Drive directory listed them (item HI); Nothing while it has not been read - a
    ''' reconcile against nothing drops every controller, and a name lookup against nothing keeps the grant's name.</summary>
    Private ReadOnly _devices As IReadOnlyList(Of RemoteControlDirectoryDevice)
    Private ReadOnly _log As Action(Of String)
    Private _answerWritten As Boolean

    ''' <param name="loadOwnKey">This device's key for ONE use, or Nothing when it holds none (a keyless device opens no box).</param>
    ''' <param name="trust">The process's store of first-seen keys (item DG); the scope is this device's id.</param>
    ''' <param name="devices">The account's devices as the last Drive directory listed them, or Nothing while it has not been read.</param>
    Public Sub New(queue As ExchangeDriveQueue, ownDeviceId As String, loadOwnKey As Func(Of ExchangeDeviceKey), trust As IExchangeSealedTrustStore,
                   devices As IReadOnlyList(Of RemoteControlDirectoryDevice), Optional log As Action(Of String) = Nothing)
        If queue Is Nothing Then Throw New ArgumentNullException(NameOf(queue))
        If Not ExchangeIds.IsValidId(ownDeviceId) Then Throw New ArgumentException("the device id is not in the id form", NameOf(ownDeviceId))
        If loadOwnKey Is Nothing Then Throw New ArgumentNullException(NameOf(loadOwnKey))
        If trust Is Nothing Then Throw New ArgumentNullException(NameOf(trust))
        _queue = queue
        _ownDeviceId = ownDeviceId
        _loadOwnKey = loadOwnKey
        _trust = trust
        _devices = devices
        _log = If(log, Sub(line As String) Return)
    End Sub

    ''' <summary>True once this channel wrote the COMMAND_RESULT packet: the request folder may be deleted (item HJ). A refusal is an
    ''' answer; `sealed-failed` is not.</summary>
    Public ReadOnly Property AnswerWritten As Boolean
        Get
            Return _answerWritten
        End Get
    End Property

    Public ReadOnly Property OwnDeviceId As String Implements IExchangeCommandChannel.OwnDeviceId
        Get
            Return _ownDeviceId
        End Get
    End Property

    ''' <summary>The key trusted for a controller (item DG on the Drive record's `e2eKey`, item HI): the key pinned at its first sight, else
    ''' the key of a device that declares `e2e-v1`, pinned now - a pin that cannot be written is trusted for this attempt and tried again at
    ''' the next sight. "" for none: the box then fails to open (`sealed-failed`), which is exactly what a keyless or unknown sender deserves.</summary>
    Public Function TrustedKeyOf(deviceId As String) As String Implements IExchangeCommandChannel.TrustedKeyOf
        If String.IsNullOrEmpty(deviceId) OrElse String.Equals(deviceId, _ownDeviceId, StringComparison.Ordinal) Then Return ""
        Dim kept As String = _trust.TryGet(_ownDeviceId, deviceId)
        If kept.Length > 0 Then Return kept
        Dim kem As String = KemOfDevices(deviceId)
        If kem.Length = 0 Then Return ""
        ' a pin that cannot be written is trusted for this attempt and tried again at the next sight
        _trust.Keep(_ownDeviceId, deviceId, kem)
        Return kem
    End Function

    ''' <summary>The `kem` a listed device's Drive record carries, of a device that declares `e2e-v1` (item HI); "" when the directory has not
    ''' been read, the device is not in it, it declares nothing or carries no key.</summary>
    Private Function KemOfDevices(deviceId As String) As String
        If _devices Is Nothing Then Return ""
        For Each device As RemoteControlDirectoryDevice In _devices
            If Not String.Equals(device.DeviceId, deviceId, StringComparison.Ordinal) Then Continue For
            If device.HoldsE2e AndAlso device.KeyId.Length > 0 Then Return device.KeyId
            Return ""
        Next
        Return ""
    End Function

    Public Function LoadOwnKey() As ExchangeDeviceKey Implements IExchangeCommandChannel.LoadOwnKey
        Return _loadOwnKey.Invoke()
    End Function

    ''' <summary>The way out: the target's sealed `command-result` envelope becomes the COMMAND_RESULT packet, addressed to the controller
    ''' the box named (item HH - never the request manifest's sender). True when the packet landed.</summary>
    Public Async Function SendAsync(env As ExchangeEnvelope, ct As CancellationToken) As Task(Of Boolean) Implements IExchangeCommandChannel.SendAsync
        If env Is Nothing OrElse Not env.Is(ExchangeEnvelopeTypes.CommandResult) Then
            _log.Invoke("Drive command channel: the answer was not a command result")
            Return False
        End If
        Dim requestId As String = env.Text("requestId")
        Dim controllerId As String = env.Text("toDeviceId")
        Dim boxJson As String = env.Record("box")
        If requestId.Length = 0 OrElse controllerId.Length = 0 OrElse boxJson.Length = 0 Then
            _log.Invoke("Drive command channel: the answer was not usable")
            Return False
        End If
        Try
            Dim sent As ExchangeDriveSendResult = Await _queue.SendCommandResultAsync(requestId, boxJson, controllerId, DeviceNameOf(controllerId), ct).ConfigureAwait(False)
            If sent.Succeeded Then
                _answerWritten = True
                Return True
            End If
            _log.Invoke("Drive command channel: the answer packet could not be written (" & sent.Outcome.ToString() & ")")
            Return False
        Catch ex As ExchangeDriveException
            _log.Invoke("Drive command channel: the answer packet could not be written (" & ex.Failure.ToString() & ")")
            Return False
        End Try
    End Function

    ''' <summary>The display name of the controller, from the directory as it was last read; the manifest name is the target's to show, and
    ''' the packet's own `targetDeviceName` is display only, so "" harms nothing but the row's caption.</summary>
    Private Function DeviceNameOf(deviceId As String) As String
        If _devices Is Nothing Then Return ""
        For Each device As RemoteControlDirectoryDevice In _devices
            If String.Equals(device.DeviceId, deviceId, StringComparison.Ordinal) Then Return device.DeviceName
        Next
        Return ""
    End Function

    Public Function DirectoryDevices() As IReadOnlyList(Of RemoteControlDirectoryDevice) Implements IExchangeCommandChannel.DirectoryDevices
        Return _devices
    End Function

    Public Overrides Function ToString() As String
        Return NameOf(ExchangeDriveCommandChannel)
    End Function

End Class

''' <summary>The target half of the Drive command carrier: feeds the COMMAND_REQUEST packets of one poll to an
''' <see cref="ExchangeCommandTarget"/> through a fresh <see cref="ExchangeDriveCommandChannel"/> per request, and deletes a request folder
''' once its answer landed (item HJ) - a request refused without an answer (`sealed-failed`, or no runner wired) stays for its expiry (item HH).
''' Built like the Drive request producer (Core/DriveRequestProducer.vb of the Share Manager): <see cref="OnUpdated"/> starts one pass at a
''' time on a background task, the service's own poller owns the rhythm, and <see cref="StopAsync"/> waits for a pass in flight (sign-out
''' deletes records right after).</summary>
Friend NotInheritable Class ExchangeDriveCommandTargetHost
    Implements IDisposable

    Private ReadOnly _queue As ExchangeDriveQueue
    Private ReadOnly _ownDeviceId As String
    Private ReadOnly _loadOwnKey As Func(Of ExchangeDeviceKey)
    ''' <summary>The process's store of first-seen keys (item DG), resolved once at the first request - the account agent may not exist
    ''' when the host is built, and the one store this process keeps is what a key pinned over one carrier is trusted over the other.</summary>
    Private ReadOnly _trustFactory As Func(Of IExchangeSealedTrustStore)
    Private ReadOnly _handle As Func(Of ExchangeDriveCommandChannel, ExchangeEnvelope, CancellationToken, Task)
    Private ReadOnly _log As Action(Of String)
    Private ReadOnly _gate As New Object()
    ' request ids this session handled (answered or refused once); touched under _gate
    Private ReadOnly _answered As New HashSet(Of String)(StringComparer.Ordinal)
    Private ReadOnly _cts As New CancellationTokenSource()
    Private _trust As IExchangeSealedTrustStore
    Private _running As Task = Task.CompletedTask
    Private _busy As Boolean
    Private _stopped As Boolean

    Public Sub New(queue As ExchangeDriveQueue, ownDeviceId As String, loadOwnKey As Func(Of ExchangeDeviceKey), trust As Func(Of IExchangeSealedTrustStore),
                   handle As Func(Of ExchangeDriveCommandChannel, ExchangeEnvelope, CancellationToken, Task), Optional log As Action(Of String) = Nothing)
        If queue Is Nothing Then Throw New ArgumentNullException(NameOf(queue))
        If Not ExchangeIds.IsValidId(ownDeviceId) Then Throw New ArgumentException("the device id is not in the id form", NameOf(ownDeviceId))
        If loadOwnKey Is Nothing Then Throw New ArgumentNullException(NameOf(loadOwnKey))
        If trust Is Nothing Then Throw New ArgumentNullException(NameOf(trust))
        If handle Is Nothing Then Throw New ArgumentNullException(NameOf(handle))
        _queue = queue
        _ownDeviceId = ownDeviceId
        _loadOwnKey = loadOwnKey
        _trustFactory = trust
        _handle = handle
        _log = If(log, Sub(line As String) Return)
    End Sub

    ''' <summary>The one trust store of this host, resolved at first use: the account agent may not exist when the host is built.</summary>
    Private Function Trust() As IExchangeSealedTrustStore
        SyncLock _gate
            If _trust Is Nothing Then _trust = _trustFactory.Invoke()
            Return _trust
        End SyncLock
    End Function

    ''' <summary>The service's Updated event: starts a pass over the poll unless one runs. Returns at once.</summary>
    Public Sub OnUpdated(update As ExchangeDriveUpdate)
        If update Is Nothing OrElse update.Poll Is Nothing Then Return
        If _queue.CommandsForThisDevice(update.Poll).Count = 0 Then Return
        SyncLock _gate
            If _stopped OrElse _busy Then Return
            _busy = True
            Dim token As CancellationToken = _cts.Token
            Dim poll As ExchangeDriveQueuePoll = update.Poll
            Dim devices As IReadOnlyList(Of RemoteControlDirectoryDevice) = DevicesOf(update)
            _running = Task.Run(Async Function() As Task
                                    Try
                                        Await AnswerAsync(poll, devices, token).ConfigureAwait(False)
                                    Catch ex As OperationCanceledException
                                    Catch ex As Exception When Not (TypeOf ex Is OutOfMemoryException OrElse TypeOf ex Is StackOverflowException OrElse TypeOf ex Is AccessViolationException)
                                        _log.Invoke("Drive channel: answering a command failed (" & ex.GetType().Name & ")")
                                    Finally
                                        SyncLock _gate
                                            _busy = False
                                        End SyncLock
                                    End Try
                                End Function)
        End SyncLock
    End Sub

    ''' <summary>The devices of the account as the last Drive directory listed them (item HI), for the channel's first-sight trust and the
    ''' controller names. Nothing while the directory has not been read: a reconcile or a name lookup against nothing keeps what stands.</summary>
    Friend Shared Function DevicesOf(update As ExchangeDriveUpdate) As IReadOnlyList(Of RemoteControlDirectoryDevice)
        Dim snapshot As ExchangeDirectorySnapshot = If(update Is Nothing OrElse update.Snapshot Is Nothing, Nothing, update.Snapshot.Snapshot)
        If snapshot Is Nothing OrElse snapshot.Revision = 0 Then Return Nothing
        Dim list As New List(Of RemoteControlDirectoryDevice)()
        For Each record As ExchangeDeviceRecord In snapshot.Devices
            list.Add(New RemoteControlDirectoryDevice(record.DeviceId, record.E2eKem, record.HasCapability(ExchangeSealedNames.CapabilityE2e), record.DeviceName))
        Next
        Return list
    End Function

    ''' <summary>Handles every COMMAND_REQUEST of <paramref name="poll"/> addressed to this PC that this session has not handled. Returns how
    ''' many were handled (answered or refused once); a Drive failure leaves its packets for a later poll. Public for the tests;
    ''' <see cref="OnUpdated"/> is the only other caller.</summary>
    Public Async Function AnswerAsync(poll As ExchangeDriveQueuePoll, devices As IReadOnlyList(Of RemoteControlDirectoryDevice), ct As CancellationToken) As Task(Of Integer)
        Dim handled As Integer = 0
        For Each packet As ExchangeDrivePacket In _queue.CommandsForThisDevice(poll)
            ct.ThrowIfCancellationRequested()
            Dim skip As Boolean
            SyncLock _gate
                skip = _stopped OrElse _answered.Contains(packet.PacketId)
            End SyncLock
            If skip Then Continue For
            Try
                Await AnswerOneAsync(packet, devices, ct).ConfigureAwait(False)
            Catch ex As ExchangeDriveException When ex.Failure <> ExchangeDriveFailure.SignedOut
                ' Drive could not be reached: the packet is tried again by a later poll (item CQ owns the back-off)
                Continue For
            End Try
            Remember(packet.PacketId)
            handled += 1
        Next
        Return handled
    End Function

    ''' <summary>One request: the box is the only authority (item HH), so the envelope carries the request id (the packet's own id) and the
    ''' box alone - no clear `fromDeviceId`, which would only invite a comparison the contract forbids. A request whose answer landed is
    ''' deleted (item HJ: a refusal is an answer); one that did not (sealed-failed, nothing wired to run) is left to its expiry (item HH).</summary>
    Private Async Function AnswerOneAsync(packet As ExchangeDrivePacket, devices As IReadOnlyList(Of RemoteControlDirectoryDevice), ct As CancellationToken) As Task
        Dim env As New ExchangeEnvelope(ExchangeEnvelopeTypes.CommandRequest)
        env.SetText("requestId", packet.PacketId).SetRecord("box", packet.Manifest.CommandJson)
        Dim channel As New ExchangeDriveCommandChannel(_queue, _ownDeviceId, _loadOwnKey, Trust(), devices, _log)
        Await _handle.Invoke(channel, env, ct).ConfigureAwait(False)
        If Not channel.AnswerWritten Then Return
        Try
            Await _queue.DeletePacketAsync(packet, ct).ConfigureAwait(False)
        Catch ex As ExchangeDriveException When ex.Failure <> ExchangeDriveFailure.SignedOut
            ' answered in full; the request expires on its own (item CR)
        End Try
    End Function

    Private Sub Remember(packetId As String)
        SyncLock _gate
            _answered.Add(packetId)
        End SyncLock
    End Sub

    ''' <summary>Ends the host and waits for a pass in flight (sign-out deletes this PC's records right after; an answer in flight is a write).</summary>
    Public Async Function StopAsync() As Task
        Dim running As Task
        SyncLock _gate
            _stopped = True
            running = _running
        End SyncLock
        Try
            _cts.Cancel()
        Catch ex As ObjectDisposedException
        End Try
        Try
            Await Task.WhenAny(running, Task.Delay(5000)).ConfigureAwait(False)
        Catch ex As OperationCanceledException
        End Try
    End Function

    Public Sub Dispose() Implements IDisposable.Dispose
        Try
            StopAsync().GetAwaiter().GetResult()
        Catch ex As Exception When TypeOf ex Is OperationCanceledException OrElse TypeOf ex Is ObjectDisposedException
        End Try
        _cts.Dispose()
    End Sub

    Public Overrides Function ToString() As String
        Return NameOf(ExchangeDriveCommandTargetHost)
    End Function

End Class
#End If
