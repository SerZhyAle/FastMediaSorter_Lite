#If Not NETFRAMEWORK Or EXCHANGEKIT_CORE Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Threading
Imports System.Threading.Tasks

' FMSWIN-0625 P5. REMOTE-CONTROL 0.11 rule 14, the CONTROLLER half over the exchange server (DEVICE-EXCHANGE 1.18 items GC
' to GE): the transport that seals one request to the device it chose and hands back the answer. The target half of the same
' wire is ExchangeCommandTarget.vb, and the two read the same rows: `command-request` (toDeviceId, requestId, box) and
' `command-result` (fromDeviceId, requestId, box OR reason - never both).
'
'   - The box of item DH carries the ask: context `command:<requestId>`, addressed to the one target and no other, sealed
'     with this device's own key to the key the directory lists for the target (item GD: a controller seals only to a device
'     it lists with `command-v1` and a key - a device without a key is never asked, the pure core refuses it before this file).
'   - The answer comes in two hops (item GC): the server forwards the target's sealed box with `fromDeviceId` (the target), or
'     answers in clear itself with `reason` and no box - `not-permitted` (a guest account), `unavailable` (not a device of the
'     account or offline), `unsupported` (no `command-v1`). A result is matched by requestId AND fromDeviceId; a result for a
'     request this controller is not waiting for is dropped with no answer (item GC).
'   - The answer box is opened with the context `command-result:<requestId>` and the key trusted for its sender (item DG); a
'     box that does not open ends the wait (item GD: the controller's time-out) and the pure core reports its own `timeout`
'     verdict - no second ask is made from here.
'   - Nothing is retried here and nothing is queued: the server keeps nothing (item GC), and the core owns the wait budget.
'
' No window, no registry, no viewer-only or Share-Manager-only symbol: the folder is linked into both programs and the tests.
' A log line carries no token, key, id or fingerprint.

''' <summary>The server carrier of one live <see cref="ExchangeControlSession"/>: the controller's <see cref="IRemoteCommandCarrier"/>
''' over the control stream. One instance per entry (the viewer) or per account (the Share Manager), built beside the session's
''' target hooks; several asks may be in flight at once (item GC: these frames are not an answered request of item EF).</summary>
Friend NotInheritable Class ExchangeSessionCommandCarrier
    Implements IRemoteCommandCarrier, IDisposable

    Private NotInheritable Class Pending
        Public ReadOnly Target As RemoteControlTargetDevice
        Public ReadOnly Done As New TaskCompletionSource(Of RemoteControlCarrierReply)(TaskCreationOptions.RunContinuationsAsynchronously)

        Public Sub New(target As RemoteControlTargetDevice)
            Me.Target = target
        End Sub
    End Class

    Private ReadOnly _session As ExchangeControlSession
    Private ReadOnly _ownKey As Func(Of ExchangeDeviceKey)
    Private ReadOnly _log As Action(Of String)
    Private ReadOnly _gate As New Object()
    ' (requestId, targetDeviceId) -> the waiting ask; touched under _gate
    Private ReadOnly _pending As New Dictionary(Of String, Pending)(StringComparer.Ordinal)
    Private _disposed As Boolean

    ''' <param name="ownKey">Loads this device's key for one use; Nothing takes <c>session.ConnectionOptions.OwnKey</c>.</param>
    Public Sub New(session As ExchangeControlSession, Optional ownKey As Func(Of ExchangeDeviceKey) = Nothing, Optional log As Action(Of String) = Nothing)
        If session Is Nothing Then Throw New ArgumentNullException(NameOf(session))
        _session = session
        _ownKey = ownKey
        _log = If(log, Sub(line As String) Return)
    End Sub

    ''' <summary>The exchange client's log: a line of words, never a token, key, id or argument.</summary>
    Private Sub Log(line As String)
        _log.Invoke(line)
    End Sub

    Private Function LoadOwnKey() As ExchangeDeviceKey
        Dim loader As Func(Of ExchangeDeviceKey) = _ownKey
        If loader Is Nothing AndAlso _session.ConnectionOptions IsNot Nothing Then loader = _session.ConnectionOptions.OwnKey
        If loader Is Nothing Then Return Nothing
        Return loader.Invoke()
    End Function

    ''' <summary>One ask (item GC): the sealed `command-request` leaves on the control stream and the answer completes the
    ''' waiting task when it arrives. No answer is manufactured here: a request that cannot be sent ends with
    ''' <see cref="RemoteControlCarrierReply.NoAnswer"/> and the core's `timeout` verdict says what happened.</summary>
    Public Async Function AskAsync(target As RemoteControlTargetDevice, requestId As String, clear As Byte(), ttlSeconds As Integer,
                                    ct As CancellationToken) As Task(Of RemoteControlCarrierReply) Implements IRemoteCommandCarrier.AskAsync
        If target Is Nothing Then Throw New ArgumentNullException(NameOf(target))
        If clear Is Nothing Then Throw New ArgumentNullException(NameOf(clear))
        If Not ExchangeCommandTarget.IsValidRequestId(requestId) Then Throw New ArgumentException("the request id is not in the id form", NameOf(requestId))

        Dim pending As New Pending(target)
        Dim key As String = KeyOf(requestId, target.DeviceId)
        SyncLock _gate
            If _disposed Then Return RemoteControlCarrierReply.NoAnswer
            _pending(key) = pending
        End SyncLock
        Try
            Using registration As CancellationTokenRegistration = ct.Register(Sub()
                                                                                  Dim waiting As Pending = Take(key)
                                                                                  If waiting IsNot Nothing Then waiting.Done.TrySetResult(RemoteControlCarrierReply.NoAnswer)
                                                                              End Sub)
                Dim reply As RemoteControlCarrierReply = Await AskCoreAsync(pending, target, requestId, clear, ct).ConfigureAwait(False)
                If reply Is Nothing Then Return RemoteControlCarrierReply.NoAnswer
                Return reply
            End Using
        Finally
            SyncLock _gate
                Dim current As Pending = Nothing
                If _pending.TryGetValue(key, current) AndAlso Object.ReferenceEquals(current, pending) Then _pending.Remove(key)
            End SyncLock
        End Try
    End Function

    Private Async Function AskCoreAsync(pending As Pending, target As RemoteControlTargetDevice, requestId As String,
                                        clear As Byte(), ct As CancellationToken) As Task(Of RemoteControlCarrierReply)
        Dim ownDeviceId As String = _session.Sealed.OwnDeviceId
        Using ownKey As ExchangeDeviceKey = LoadOwnKey()
            If ownKey Is Nothing Then
                Log("Remote command was not sent (no device key)")
                Return Nothing
            End If
            Dim kem As String = KemOf(target.DeviceId)
            If kem.Length = 0 Then
                Log("Remote command was not sent (the target lists no key)")
                Return Nothing
            End If
            Dim recipients As IReadOnlyList(Of ExchangeSealedRecipient) = New List(Of ExchangeSealedRecipient) From {New ExchangeSealedRecipient(target.DeviceId, kem)}
            Dim sealedBox As ExchangeSealResult = ExchangeSealedBoxes.Seal(clear, ExchangeSealedContext.Command(requestId), ownDeviceId, ownKey, recipients)
            If Not sealedBox.Succeeded OrElse sealedBox.Box Is Nothing Then
                Log("Remote command was not sent (the box could not be sealed)")
                Return Nothing
            End If
            Dim sent As Boolean = Await _session.SendAsync(ExchangeMessages.CommandRequest(target.DeviceId, requestId, sealedBox.Box.ToJson()), ct).ConfigureAwait(False)
            If Not sent Then
                Log("Remote command was not sent (no stream)")
                Return Nothing
            End If
        End Using
        Return Await pending.Done.Task.ConfigureAwait(False)
    End Function

    ''' <summary>A `command-result` the session received: the sealed answer of a target, or a clear reason of the server (item
    ''' GC: exactly one of box and reason). True when the frame matched an ask of this carrier; a result nothing waits for is
    ''' dropped with no answer (item GC) and returns False. Never throws into the session's reader.</summary>
    Public Function HandleResult(message As ExchangeEnvelope) As Boolean
        If message Is Nothing OrElse Not message.Is(ExchangeEnvelopeTypes.CommandResult) Then Return False
        Try
            Dim requestId As String = If(message.Text("requestId"), String.Empty)
            Dim fromDeviceId As String = If(message.Text("fromDeviceId"), String.Empty)
            If requestId.Length = 0 Then Return False
            Dim pending As Pending = Nothing
            SyncLock _gate
                If Not _pending.TryGetValue(KeyOf(requestId, fromDeviceId), pending) Then Return False
            End SyncLock

            Dim reason As String = message.Text("reason")
            If Not String.IsNullOrEmpty(reason) Then
                pending.Done.TrySetResult(RemoteControlCarrierReply.Clear(reason))
                Return True
            End If

            Dim boxJson As String = If(message.Record("box"), String.Empty)
            If boxJson.Length = 0 Then
                pending.Done.TrySetResult(RemoteControlCarrierReply.NoAnswer)
                Return True
            End If
            Dim answer As RemoteControlAnswer = OpenAnswer(boxJson, requestId, pending.Target.DeviceId)
            If answer Is Nothing Then
                ' item GD: a box that does not open ends the wait - the core's `timeout` verdict, no second ask
                pending.Done.TrySetResult(RemoteControlCarrierReply.NoAnswer)
                Return True
            End If
            pending.Done.TrySetResult(RemoteControlCarrierReply.Sealed(answer))
            Return True
        Catch ex As Exception When Not (TypeOf ex Is OutOfMemoryException OrElse TypeOf ex Is StackOverflowException OrElse TypeOf ex Is AccessViolationException)
            Log("Remote command answer could not be read")
            Return False
        End Try
    End Function

    ''' <summary>The answer out of the target's box, or Nothing when it does not open for this device, this request and the key
    ''' trusted for its sender (items DG and GD).</summary>
    Private Function OpenAnswer(boxJson As String, requestId As String, targetDeviceId As String) As RemoteControlAnswer
        Dim box As ExchangeSealedBox = Nothing
        If Not ExchangeSealedBox.TryParse(boxJson, box) Then Return Nothing
        Dim trustedKey As String = _session.Sealed.ManualTrustedKeyOf(targetDeviceId)
        Using ownKey As ExchangeDeviceKey = LoadOwnKey()
            If ownKey Is Nothing Then Return Nothing
            Dim opened As ExchangeSealedOpenResult = ExchangeSealedBoxes.Open(box, _session.Sealed.OwnDeviceId, ownKey,
                                                                              ExchangeSealedContext.CommandResult(requestId),
                                                                              Function(deviceId As String) trustedKey)
            Dim clear As Byte() = Nothing
            If opened.Succeeded AndAlso opened.Payload IsNot Nothing Then
                clear = opened.Payload
                opened.Payload = Nothing
            End If
            opened.Wipe()
            If clear Is Nothing Then Return Nothing
            Try
                Dim answer As RemoteControlAnswer = Nothing
                If RemoteControlAnswer.TryParse(EncodingText(clear), answer) Then Return answer
                Return Nothing
            Finally
                Array.Clear(clear, 0, clear.Length)
            End Try
        End Using
    End Function

    Private Shared Function EncodingText(bytes As Byte()) As String
        Return System.Text.Encoding.UTF8.GetString(bytes)
    End Function

    ''' <summary>The `kem` the directory lists for the target (item DF): the key the controller seals the request to.</summary>
    Private Function KemOf(deviceId As String) As String
        For Each device As ExchangeSealedDevice In _session.Sealed.Devices()
            If String.Equals(device.DeviceId, deviceId, StringComparison.Ordinal) Then Return device.Kem
        Next
        Return String.Empty
    End Function

    Private Shared Function KeyOf(requestId As String, targetDeviceId As String) As String
        Return If(requestId, String.Empty) & vbLf & If(targetDeviceId, String.Empty)
    End Function

    Private Function Take(key As String) As Pending
        SyncLock _gate
            Dim pending As Pending = Nothing
            If _pending.TryGetValue(key, pending) Then _pending.Remove(key)
            Return pending
        End SyncLock
    End Function

    ''' <summary>The C1 facts of the server directory (rule 14): one <see cref="RemoteControlTargetFact"/> per device record the
    ''' session's mirrored directory holds - `command-v1` and the `e2eKey` read as the record carries them (items AG and DF).
    ''' Nothing while the directory has not been read; the pure core (RemoteControlControllerDevices.List) does the rest.</summary>
    Friend Shared Function TargetFactsOf(session As ExchangeControlSession) As IReadOnlyList(Of RemoteControlTargetFact)
        If session Is Nothing OrElse Not session.Model.HasSnapshot Then Return Nothing
        Dim snapshot As ExchangeDirectorySnapshot = session.Model.Snapshot()
        If snapshot Is Nothing Then Return Nothing
        Dim facts As New List(Of RemoteControlTargetFact)()
        For Each record As ExchangeDeviceRecord In snapshot.Devices
            If record Is Nothing Then Continue For
            facts.Add(New RemoteControlTargetFact(record.DeviceId, record.DeviceName, record.Product, record.IsOnline, record.LastSeen,
                                                   record.HasCapability(ExchangeCommandDeclaration.Capability), record.E2eKem))
        Next
        Return facts.AsReadOnly()
    End Function

    ''' <summary>Drops every waiting ask of this entry (an answer that arrives later is dropped with no answer, item GC).</summary>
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
        Return NameOf(ExchangeSessionCommandCarrier)
    End Function

End Class

''' <summary>The session hooks of a controller entry: routes a `command-result` to its <see cref="ExchangeSessionCommandCarrier"/>
''' and leaves every other frame to the hooks the entry already has (<paramref name="inner"/>) - the target half of the same
''' wire (ExchangeCommandHooks) composes with this one.</summary>
Friend NotInheritable Class ExchangeCommandControllerHooks
    Implements IExchangeSessionHooks

    Private ReadOnly _carrier As ExchangeSessionCommandCarrier
    Private ReadOnly _inner As IExchangeSessionHooks

    Public Sub New(carrier As ExchangeSessionCommandCarrier, Optional inner As IExchangeSessionHooks = Nothing)
        If carrier Is Nothing Then Throw New ArgumentNullException(NameOf(carrier))
        _carrier = carrier
        _inner = inner
    End Sub

    Public Function OnWelcomeAsync(session As ExchangeControlSession, ct As CancellationToken) As Task Implements IExchangeSessionHooks.OnWelcomeAsync
        If _inner Is Nothing Then Return Task.CompletedTask
        Return _inner.OnWelcomeAsync(session, ct)
    End Function

    Public Sub OnMessage(session As ExchangeControlSession, message As ExchangeEnvelope) Implements IExchangeSessionHooks.OnMessage
        If message IsNot Nothing AndAlso message.Is(ExchangeEnvelopeTypes.CommandResult) Then
            _carrier.HandleResult(message)
            Return
        End If
        If _inner IsNot Nothing Then _inner.OnMessage(session, message)
    End Sub

    Public Overrides Function ToString() As String
        Return NameOf(ExchangeCommandControllerHooks)
    End Function

End Class
#End If
