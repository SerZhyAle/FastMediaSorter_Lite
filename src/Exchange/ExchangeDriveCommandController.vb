#If Not NETFRAMEWORK Or EXCHANGEKIT_CORE Then
Option Strict On

Imports System.Collections.Generic
Imports System.Threading
Imports System.Threading.Tasks

' FMSWIN-0625 P5. REMOTE-CONTROL 0.11 rules 14, 23 and 24, the CONTROLLER half over the DEVICE-EXCHANGE 1.30 Drive command
' carrier (items HH to HJ of DRIVE-COMMAND-2026-12-04): the transport that writes one sealed COMMAND_REQUEST packet and hands
' back the answer out of the COMMAND_RESULT packet. The target half of the same carrier is ExchangeDriveCommandChannel.vb; this
' file reuses its writer (ExchangeDriveQueue.SendCommandRequestAsync, written in P4) and its trust rule.
'
'   - The box of item HH carries the ask: context `command:<requestId>`, addressed to the one target device and no other, sealed
'     to the `e2eKey` of the target's own Drive device record (item HI - a record without one is never a recipient, the pure core
'     refuses it before this file). The request id is the packet id, in the share id form, chosen by the controller.
'   - The answer waits for the target's polling and this device's own (item CQ): the service's poller owns the rhythm, this class
'     owns the pending asks, and REMOTE-CONTROL rule 24's widened wait (ttlSeconds plus 900 seconds) is the pure core's - nothing
'     here retries, resends or wakes anything (item HK: a device that does not poll holds no command path).
'   - The result box is opened with the context `command-result:<requestId>` and the key trusted for its sender (item DG on the
'     Drive record's `e2eKey`, exactly as the target half pins it: first sight in the process's ONE sealed-trust store, a changed
'     key never opens). A box that does not open ends the wait (the controller's time-out verdict), and the packet is deleted all
'     the same (item HJ: a COMMAND_RESULT is deleted by its controller on receipt, as a REPLY is).
'   - A result packet nobody waits for is left to its expiry (item CR's sweep): it is not this controller's to delete.
'
' No window, no registry, no viewer-only or Share-Manager-only symbol: the folder is linked into both programs and the tests. A
' log line carries no token, key, id or argument. Only the Share Manager signs into Drive; the viewer never builds this class.

''' <summary>The Drive carrier: the controller's <see cref="IRemoteCommandCarrier"/> over the packet queue. One instance for the
''' signed-in Share Manager; the service's poller feeds it through <see cref="OnUpdated"/>, and several asks may wait at once.</summary>
Friend NotInheritable Class ExchangeDriveCommandController
    Implements IRemoteCommandCarrier, IDisposable

    Private NotInheritable Class Pending
        Public ReadOnly TargetDeviceId As String
        Public ReadOnly Done As New TaskCompletionSource(Of RemoteControlCarrierReply)(TaskCreationOptions.RunContinuationsAsynchronously)

        Public Sub New(targetDeviceId As String)
            Me.TargetDeviceId = targetDeviceId
        End Sub
    End Class

    Private ReadOnly _queue As ExchangeDriveQueue
    Private ReadOnly _ownDeviceId As String
    Private ReadOnly _loadOwnKey As Func(Of ExchangeDeviceKey)
    ''' <summary>The process's store of first-seen keys (item DG), resolved once at the first ask - the same one store the target
    ''' half and the exchange entry use, so a key pinned over one carrier is trusted over the other.</summary>
    Private ReadOnly _trustFactory As Func(Of IExchangeSealedTrustStore)
    Private ReadOnly _log As Action(Of String)
    Private ReadOnly _gate As New Object()
    ' requestId -> the waiting ask; touched under _gate
    Private ReadOnly _pending As New Dictionary(Of String, Pending)(StringComparer.Ordinal)
    ' the devices of the account as the last Drive directory listed them (item HI); Nothing until the first update
    Private _devices As IReadOnlyList(Of RemoteControlDirectoryDevice)
    Private _trust As IExchangeSealedTrustStore
    Private _disposed As Boolean

    Public Sub New(queue As ExchangeDriveQueue, ownDeviceId As String, loadOwnKey As Func(Of ExchangeDeviceKey),
                   trust As Func(Of IExchangeSealedTrustStore), Optional log As Action(Of String) = Nothing)
        If queue Is Nothing Then Throw New ArgumentNullException(NameOf(queue))
        If Not ExchangeIds.IsValidId(ownDeviceId) Then Throw New ArgumentException("the device id is not in the id form", NameOf(ownDeviceId))
        If loadOwnKey Is Nothing Then Throw New ArgumentNullException(NameOf(loadOwnKey))
        If trust Is Nothing Then Throw New ArgumentNullException(NameOf(trust))
        _queue = queue
        _ownDeviceId = ownDeviceId
        _loadOwnKey = loadOwnKey
        _trustFactory = trust
        _log = If(log, Sub(line As String) Return)
    End Sub

    Private Sub Log(line As String)
        _log.Invoke(line)
    End Sub

    Private Function Trust() As IExchangeSealedTrustStore
        SyncLock _gate
            If _trust Is Nothing Then _trust = _trustFactory.Invoke()
            Return _trust
        End SyncLock
    End Function

    ''' <summary>One ask (item HH): the sealed COMMAND_REQUEST packet is written payload-less - its manifest, holding the
    ''' `command` member, is the commit marker - and the answer completes the waiting task when the poller brings it. The wait
    ''' budget is the core's (rule 24); a packet that cannot be written ends with <see cref="RemoteControlCarrierReply.NoAnswer"/>.</summary>
    Public Async Function AskAsync(target As RemoteControlTargetDevice, requestId As String, clear As Byte(), ttlSeconds As Integer,
                                    ct As CancellationToken) As Task(Of RemoteControlCarrierReply) Implements IRemoteCommandCarrier.AskAsync
        If target Is Nothing Then Throw New ArgumentNullException(NameOf(target))
        If clear Is Nothing Then Throw New ArgumentNullException(NameOf(clear))
        If Not ExchangeDrivePackets.IsValidPacketId(requestId) Then Throw New ArgumentException("the request id is the packet id (item HH)", NameOf(requestId))

        Dim pending As New Pending(target.DeviceId)
        SyncLock _gate
            If _disposed Then Return RemoteControlCarrierReply.NoAnswer
            _pending(requestId) = pending
        End SyncLock
        Try
            Using registration As CancellationTokenRegistration = ct.Register(Sub()
                                                                                  Dim waiting As Pending = Take(requestId)
                                                                                  If waiting IsNot Nothing Then waiting.Done.TrySetResult(RemoteControlCarrierReply.NoAnswer)
                                                                              End Sub)
                Dim devices As IReadOnlyList(Of RemoteControlDirectoryDevice) = CurrentDevices()
                Dim ownKey As ExchangeDeviceKey = _loadOwnKey.Invoke()
                If ownKey Is Nothing Then
                    Log("Drive command was not sent (no device key)")
                    Return RemoteControlCarrierReply.NoAnswer
                End If
                Using ownKey
                    Dim kem As String = KemOfDevices(target.DeviceId, devices)
                    If kem.Length = 0 Then
                        Log("Drive command was not sent (the target lists no key)")
                        Return RemoteControlCarrierReply.NoAnswer
                    End If
                    Dim recipients As IReadOnlyList(Of ExchangeSealedRecipient) = New List(Of ExchangeSealedRecipient) From {New ExchangeSealedRecipient(target.DeviceId, kem)}
                    Dim sealedBox As ExchangeSealResult = ExchangeSealedBoxes.Seal(clear, ExchangeSealedContext.Command(requestId), _ownDeviceId, ownKey, recipients)
                    If Not sealedBox.Succeeded OrElse sealedBox.Box Is Nothing Then
                        Log("Drive command was not sent (the box could not be sealed)")
                        Return RemoteControlCarrierReply.NoAnswer
                    End If
                    Dim sent As ExchangeDriveSendResult
                    Try
                        sent = Await _queue.SendCommandRequestAsync(requestId, sealedBox.Box.ToJson(), target.DeviceId, target.DeviceName, ct, ttlSeconds).ConfigureAwait(False)
                    Catch ex As ExchangeDriveException
                        Log("Drive command was not sent (" & ex.Failure.ToString() & ")")
                        Return RemoteControlCarrierReply.NoAnswer
                    End Try
                    If Not sent.Succeeded Then
                        Log("Drive command was not sent (" & sent.Outcome.ToString() & ")")
                        Return RemoteControlCarrierReply.NoAnswer
                    End If
                End Using
                Return Await pending.Done.Task.ConfigureAwait(False)
            End Using
        Finally
            SyncLock _gate
                Dim current As Pending = Nothing
                If _pending.TryGetValue(requestId, current) AndAlso Object.ReferenceEquals(current, pending) Then _pending.Remove(requestId)
            End SyncLock
        End Try
    End Function

    ''' <summary>The service's Updated event: keeps the last Drive directory (item HI, the target keys) and completes the asks
    ''' whose COMMAND_RESULT packets arrived. One pass at a time is not needed here - a poll is already one pass. Returns at once.</summary>
    Public Sub OnUpdated(update As ExchangeDriveUpdate)
        If update Is Nothing OrElse update.Poll Is Nothing Then Return
        Dim devices As IReadOnlyList(Of RemoteControlDirectoryDevice) = ExchangeDriveCommandTargetHost.DevicesOf(update)
        If devices IsNot Nothing Then
            SyncLock _gate
                _devices = devices
            End SyncLock
        End If
        For Each packet As ExchangeDrivePacket In _queue.CommandResultsForThisDevice(update.Poll)
            Dim requestId As String = packet.Manifest.InReplyTo
            If requestId.Length = 0 Then Continue For
            Dim pending As Pending = Nothing
            SyncLock _gate
                If _disposed OrElse Not _pending.TryGetValue(requestId, pending) Then Continue For
            End SyncLock
            Try
                pending.Done.TrySetResult(AnswerOf(packet, pending))
            Catch ex As ExchangeDriveException When ex.Failure <> ExchangeDriveFailure.SignedOut
                ' Drive could not be reached: the packet is tried again by a later poll (item CQ owns the back-off)
                Continue For
            End Try
            ' item HJ: the controller deletes a COMMAND_RESULT on receipt, as a REPLY is - opened or not
            DeleteAsync(packet)
        Next
    End Sub

    ''' <summary>Deletes one received result packet (item HJ). A Drive failure is swallowed: the next poll's sweep (item CR)
    ''' deletes the packet, and the answer is already handed over.</summary>
    Private Async Function DeleteAsync(packet As ExchangeDrivePacket) As Task
        Try
            Await _queue.DeletePacketAsync(packet, CancellationToken.None).ConfigureAwait(False)
        Catch ex As ExchangeDriveException
        End Try
    End Function

    ''' <summary>The answer out of the result packet: the box opened with the context `command-result:&lt;requestId&gt;`, the sender
    ''' the ask named, the key trusted for it on the Drive record's `e2eKey` (items DG and HI). A box that does not open - another
    ''' key, another request id, another sender - ends the wait with no answer (the controller's time-out verdict, rule 24).</summary>
    Private Function AnswerOf(packet As ExchangeDrivePacket, pending As Pending) As RemoteControlCarrierReply
        Dim requestId As String = packet.Manifest.InReplyTo
        Dim boxJson As String = If(packet.Manifest.ResultJson, String.Empty)
        Dim box As ExchangeSealedBox = Nothing
        If boxJson.Length = 0 OrElse Not ExchangeSealedBox.TryParse(boxJson, box) Then Return RemoteControlCarrierReply.NoAnswer
        If Not String.Equals(box.FromDeviceId, pending.TargetDeviceId, StringComparison.Ordinal) Then Return RemoteControlCarrierReply.NoAnswer
        Dim trustedKey As String = TrustedKeyOf(box.FromDeviceId)
        Using ownKey As ExchangeDeviceKey = _loadOwnKey.Invoke()
            If ownKey Is Nothing Then Return RemoteControlCarrierReply.NoAnswer
            Dim opened As ExchangeSealedOpenResult = ExchangeSealedBoxes.Open(box, _ownDeviceId, ownKey, ExchangeSealedContext.CommandResult(requestId),
                                                                              Function(deviceId As String) trustedKey)
            Dim clear As Byte() = Nothing
            If opened.Succeeded AndAlso opened.Payload IsNot Nothing Then
                clear = opened.Payload
                opened.Payload = Nothing
            End If
            opened.Wipe()
            If clear Is Nothing Then
                Log("Drive command answer could not be opened")
                Return RemoteControlCarrierReply.NoAnswer
            End If
            Try
                Dim answer As RemoteControlAnswer = Nothing
                If RemoteControlAnswer.TryParse(System.Text.Encoding.UTF8.GetString(clear), answer) AndAlso answer IsNot Nothing Then
                    Return RemoteControlCarrierReply.Sealed(answer)
                End If
                Return RemoteControlCarrierReply.NoAnswer
            Finally
                Array.Clear(clear, 0, clear.Length)
            End Try
        End Using
    End Function

    ''' <summary>The key trusted for a device (item DG on the Drive record's `e2eKey`, item HI): the key pinned at its first
    ''' sight, else the key of a device that declares `e2e-v1`, pinned now - the same rule and the same one store as the target
    ''' half (ExchangeDriveCommandChannel.TrustedKeyOf). "" for none: the box then fails to open and the wait ends.</summary>
    Private Function TrustedKeyOf(deviceId As String) As String
        If String.IsNullOrEmpty(deviceId) OrElse String.Equals(deviceId, _ownDeviceId, StringComparison.Ordinal) Then Return ""
        Dim kept As String = Trust().TryGet(_ownDeviceId, deviceId)
        If kept.Length > 0 Then Return kept
        Dim kem As String = KemOfDevices(deviceId, CurrentDevices())
        If kem.Length = 0 Then Return ""
        Trust().Keep(_ownDeviceId, deviceId, kem)
        Return kem
    End Function

    Private Function CurrentDevices() As IReadOnlyList(Of RemoteControlDirectoryDevice)
        SyncLock _gate
            Return _devices
        End SyncLock
    End Function

    ''' <summary>The `kem` a listed device's Drive record carries, of a device that declares `e2e-v1` (item HI); "" when the
    ''' directory has not been read, the device is not in it, or it carries no key.</summary>
    Private Shared Function KemOfDevices(deviceId As String, devices As IReadOnlyList(Of RemoteControlDirectoryDevice)) As String
        If devices Is Nothing Then Return ""
        For Each device As RemoteControlDirectoryDevice In devices
            If Not String.Equals(device.DeviceId, deviceId, StringComparison.Ordinal) Then Continue For
            If device.HoldsE2e AndAlso device.KeyId.Length > 0 Then Return device.KeyId
            Return ""
        Next
        Return ""
    End Function

    Private Function Take(requestId As String) As Pending
        SyncLock _gate
            Dim pending As Pending = Nothing
            If _pending.TryGetValue(requestId, pending) Then _pending.Remove(requestId)
            Return pending
        End SyncLock
    End Function

    ''' <summary>The C1 facts of the Drive directory (rule 14, item HI): one <see cref="RemoteControlTargetFact"/> per device
    ''' record the Drive directory holds - `command-v1` read from the record exactly as from the server's (REMOTE-CONTROL rule 1).
    ''' Nothing while the directory has not been read; the pure core (RemoteControlControllerDevices.List) does the rest.</summary>
    Friend Shared Function TargetFactsOf(update As ExchangeDriveUpdate) As IReadOnlyList(Of RemoteControlTargetFact)
        Dim snapshot As ExchangeDirectorySnapshot = If(update Is Nothing OrElse update.Snapshot Is Nothing, Nothing, update.Snapshot.Snapshot)
        If snapshot Is Nothing OrElse snapshot.Revision = 0 Then Return Nothing
        Dim facts As New List(Of RemoteControlTargetFact)()
        For Each record As ExchangeDeviceRecord In snapshot.Devices
            If record Is Nothing Then Continue For
            facts.Add(New RemoteControlTargetFact(record.DeviceId, record.DeviceName, record.Product, record.IsOnline, record.LastSeen,
                                                   record.HasCapability(ExchangeCommandDeclaration.Capability), record.E2eKem))
        Next
        Return facts.AsReadOnly()
    End Function

    ''' <summary>Drops every waiting ask (sign-out deletes the records right after; an answer in flight is a write).</summary>
    Public Sub Dispose() Implements IDisposable.Dispose
        Dim waiting As New List(Of Pending)()
        SyncLock _gate
            _disposed = True
            waiting.AddRange(_pending.Values)
            _pending.Clear()
        End SyncLock
        For Each pending As Pending In waiting
            pending.Done.TrySetResult(RemoteControlCarrierReply.NoAnswer)
        Next
    End Sub

    Public Overrides Function ToString() As String
        Return NameOf(ExchangeDriveCommandController)
    End Function

End Class
#End If
