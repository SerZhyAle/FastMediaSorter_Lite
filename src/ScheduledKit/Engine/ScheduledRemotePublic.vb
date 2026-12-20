#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Text
Imports System.Threading
Imports System.Threading.Tasks
Imports Sza.UiKit.Model

' FMSWIN-0968: the transport-neutral public seams of the remote schedule (DEVICE-EXCHANGE schedule-v1), so a host
' that carries its own exchange client drives both sides through the kit instead of copying them. The wire shape of
' the payloads does not change: the kit builds and parses them; the host only moves clear JSON in a sealed box.

''' <summary>A place this device offers to a remote requester (the `places` verb).</summary>
Public NotInheritable Class ScheduledRemotePlace

    Public ReadOnly Property ResourceId As String
    Public ReadOnly Property Name As String
    Public ReadOnly Property [ReadOnly] As Boolean

    Public Sub New(resourceId As String, name As String, [readOnly] As Boolean)
        Me.ResourceId = If(resourceId, String.Empty)
        Me.Name = If(name, String.Empty)
        Me.ReadOnly = [readOnly]
    End Sub

End Class

''' <summary>Another device of the account as the remote schedule dialog lists it.</summary>
Public NotInheritable Class ScheduledRemoteDevice

    Public ReadOnly Property DeviceId As String
    Public ReadOnly Property DeviceName As String
    Public ReadOnly Property Online As Boolean
    ''' <summary>The device record declares the `schedule-v1` capability.</summary>
    Public ReadOnly Property SupportsSchedule As Boolean

    Public Sub New(deviceId As String, deviceName As String, online As Boolean, supportsSchedule As Boolean)
        Me.DeviceId = If(deviceId, String.Empty)
        Me.DeviceName = If(deviceName, String.Empty)
        Me.Online = online
        Me.SupportsSchedule = supportsSchedule
    End Sub

End Class

''' <summary>What the host's transport brought back: the clear answer JSON, or a clear reason
''' (`unavailable`, `unsupported`, `e2e-missing`, `key-changed`, `timeout`, `invalid-payload`).</summary>
Public NotInheritable Class ScheduledRemoteSendResult

    Public ReadOnly Property AnswerJson As String
    Public ReadOnly Property Reason As String

    Private Sub New(answerJson As String, reason As String)
        Me.AnswerJson = answerJson
        Me.Reason = reason
    End Sub

    Public ReadOnly Property Answered As Boolean
        Get
            Return AnswerJson IsNot Nothing
        End Get
    End Property

    Public Shared Function Answer(clearAnswerJson As String) As ScheduledRemoteSendResult
        Return New ScheduledRemoteSendResult(If(clearAnswerJson, String.Empty), Nothing)
    End Function

    Public Shared Function Failed(reason As String) As ScheduledRemoteSendResult
        Return New ScheduledRemoteSendResult(Nothing, If(String.IsNullOrWhiteSpace(reason), "unavailable", reason.Trim()))
    End Function

End Class

''' <summary>The host's transport: seal the clear payload into a schedule:&lt;requestId&gt; box for the device, send it,
''' and return the opened clear answer or a reason. The kit bounds each request with its own 90 s timeout.</summary>
Public Interface IScheduledRemotePayloadSender
    Function SendAsync(targetDeviceId As String, requestId As String, clearPayloadJson As String,
                       ct As CancellationToken) As Task(Of ScheduledRemoteSendResult)
End Interface

''' <summary>The public entries of the remote schedule for a host with its own exchange client.</summary>
Public NotInheritable Class ScheduledRemoteSchedule

    Private Sub New()
    End Sub

    ''' <summary>Opens the remote schedule dialog (device choice, list, editor, run, history, delete, result) on a page
    ''' session of the host. <paramref name="connected"/> is the host's control stream state.</summary>
    Public Shared Function OpenAsync(session As IPageSession, ownDeviceId As String,
                                     devices As IReadOnlyList(Of ScheduledRemoteDevice),
                                     sender As IScheduledRemotePayloadSender,
                                     Optional connected As Boolean = True) As Task
        If session Is Nothing Then Return Task.CompletedTask
        Dim records As New List(Of ExchangeDeviceRecord)()
        For Each d As ScheduledRemoteDevice In If(devices, Array.Empty(Of ScheduledRemoteDevice)())
            Dim record As ExchangeDeviceRecord = ScheduledRemotePayloadBridge.ToRecord(d)
            If record IsNot Nothing Then records.Add(record)
        Next
        Dim account As New ScheduledRemoteAccount With {
            .GateOpen = True,
            .Configured = True,
            .Online = connected AndAlso sender IsNot Nothing,
            .OwnDeviceId = If(ownDeviceId, String.Empty),
            .Devices = records.AsReadOnly()}
        Dim bridge As IScheduledRemoteSender = If(sender Is Nothing, Nothing, New ScheduledRemotePayloadBridge(sender))
        Dim context As New ScheduledUiContext With {
            .ReadRemoteAccount = Function() account,
            .ReadRemoteSender = Function() bridge}
        Return context.OpenRemoteScheduleAsync(session)
    End Function

End Class

''' <summary>Turns the typed requests of the dialog into clear payloads for a host transport and parses its answers.</summary>
Friend NotInheritable Class ScheduledRemotePayloadBridge
    Implements IScheduledRemoteSender

    Private ReadOnly _sender As IScheduledRemotePayloadSender

    Friend Property TimeoutMilliseconds As Integer = ExchangeWire.ScheduleRequesterTimeoutSeconds * 1000

    Friend Sub New(sender As IScheduledRemotePayloadSender)
        _sender = sender
    End Sub

    Friend Shared Function ToRecord(device As ScheduledRemoteDevice) As ExchangeDeviceRecord
        If device Is Nothing OrElse String.IsNullOrEmpty(device.DeviceId) Then Return Nothing
        Dim caps As IReadOnlyList(Of String) = If(device.SupportsSchedule,
                                                  New String() {ExchangeWire.CapabilitySchedule},
                                                  Array.Empty(Of String)())
        Return New ExchangeDeviceRecord(String.Empty, device.DeviceId, device.DeviceName, String.Empty, String.Empty, String.Empty,
                                        Array.Empty(Of String)(),
                                        If(device.Online, ExchangeWire.PresenceOnline, ExchangeWire.PresenceOffline),
                                        String.Empty, caps)
    End Function

    Friend Shared Function KindOfReason(reason As String) As RemoteScheduleReplyKind
        Select Case reason
            Case "timeout" : Return RemoteScheduleReplyKind.Timeout
            Case "unsupported" : Return RemoteScheduleReplyKind.TargetUnsupported
            Case "e2e-missing" : Return RemoteScheduleReplyKind.TargetE2eMissing
            Case "key-changed" : Return RemoteScheduleReplyKind.TargetKeyChanged
            Case "invalid-payload" : Return RemoteScheduleReplyKind.ProtocolError
            Case "unavailable" : Return RemoteScheduleReplyKind.Offline
            Case Else : Return RemoteScheduleReplyKind.RefusedByServer
        End Select
    End Function

    Friend Async Function SendVerbAsync(targetDeviceId As String, verb As String, clearPayloadJson As String,
                                        ct As CancellationToken) As Task(Of RemoteScheduleReply)
        Dim target As String = If(targetDeviceId, String.Empty)
        Dim reqId As String = ExchangeIds.NewId()
        If String.IsNullOrEmpty(target) Then
            Return RemoteScheduleReply.Failure(RemoteScheduleReplyKind.RefusedByServer, reqId, target, "unavailable")
        End If
        If clearPayloadJson Is Nothing Then
            Return RemoteScheduleReply.Failure(RemoteScheduleReplyKind.ProtocolError, reqId, target, "invalid-payload")
        End If
        If Encoding.UTF8.GetByteCount(clearPayloadJson) > ExchangeWire.MaxSchedulePayloadBytes Then
            Return RemoteScheduleReply.Failure(RemoteScheduleReplyKind.PayloadTooLarge, reqId, target, "invalid-payload")
        End If

        Dim result As ScheduledRemoteSendResult
        Using timeoutCts As CancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(ct)
            Try
                Dim sending As Task(Of ScheduledRemoteSendResult) = _sender.SendAsync(target, reqId, clearPayloadJson, timeoutCts.Token)
                If sending Is Nothing Then
                    Return RemoteScheduleReply.Failure(RemoteScheduleReplyKind.Offline, reqId, target, "unavailable")
                End If
                Dim delay As Task = Task.Delay(Math.Max(1, TimeoutMilliseconds), timeoutCts.Token)
                Dim first As Task = Await Task.WhenAny(sending, delay).ConfigureAwait(False)
                If Not Object.ReferenceEquals(first, sending) Then
                    timeoutCts.Cancel()
                    Return RemoteScheduleReply.Failure(RemoteScheduleReplyKind.Timeout, reqId, target, "timeout")
                End If
                timeoutCts.Cancel()
                result = Await sending.ConfigureAwait(False)
            Catch ex As OperationCanceledException
                Return RemoteScheduleReply.Failure(RemoteScheduleReplyKind.Timeout, reqId, target, "timeout")
            Catch
                Return RemoteScheduleReply.Failure(RemoteScheduleReplyKind.Offline, reqId, target, "unavailable")
            End Try
        End Using

        If result Is Nothing Then
            Return RemoteScheduleReply.Failure(RemoteScheduleReplyKind.Offline, reqId, target, "unavailable")
        End If
        If Not result.Answered Then
            Return RemoteScheduleReply.Failure(KindOfReason(result.Reason), reqId, target, result.Reason)
        End If
        Dim reply As RemoteScheduleReply = Nothing
        If RemoteSchedulePayload.TryParseAnswer(verb, result.AnswerJson, target, reqId, reply) AndAlso reply IsNot Nothing Then
            Return reply
        End If
        Return RemoteScheduleReply.Failure(RemoteScheduleReplyKind.ProtocolError, reqId, target, "invalid-payload")
    End Function

    Public Function SendSchedulePlacesAsync(targetDeviceId As String, ct As CancellationToken) As Task(Of RemoteScheduleReply) Implements IScheduledRemoteSender.SendSchedulePlacesAsync
        Return SendVerbAsync(targetDeviceId, "places", RemoteSchedulePayload.BuildPlaces(), ct)
    End Function

    Public Function SendScheduleListAsync(targetDeviceId As String, ct As CancellationToken) As Task(Of RemoteScheduleReply) Implements IScheduledRemoteSender.SendScheduleListAsync
        Return SendVerbAsync(targetDeviceId, "list", RemoteSchedulePayload.BuildList(), ct)
    End Function

    Public Function SendScheduleSaveAsync(targetDeviceId As String, operationId As String, definition As RemoteScheduleDefinition, ct As CancellationToken) As Task(Of RemoteScheduleReply) Implements IScheduledRemoteSender.SendScheduleSaveAsync
        Return SendVerbAsync(targetDeviceId, "save", RemoteSchedulePayload.BuildSave(operationId, definition), ct)
    End Function

    Public Function SendScheduleDeleteAsync(targetDeviceId As String, operationId As String, ct As CancellationToken) As Task(Of RemoteScheduleReply) Implements IScheduledRemoteSender.SendScheduleDeleteAsync
        Return SendVerbAsync(targetDeviceId, "delete", RemoteSchedulePayload.BuildDelete(operationId), ct)
    End Function

    Public Function SendScheduleRunAsync(targetDeviceId As String, operationId As String, ct As CancellationToken) As Task(Of RemoteScheduleReply) Implements IScheduledRemoteSender.SendScheduleRunAsync
        Return SendVerbAsync(targetDeviceId, "run", RemoteSchedulePayload.BuildRun(operationId), ct)
    End Function

    Public Function SendScheduleHistoryAsync(targetDeviceId As String, operationId As String, limit As Integer?, ct As CancellationToken) As Task(Of RemoteScheduleReply) Implements IScheduledRemoteSender.SendScheduleHistoryAsync
        Return SendVerbAsync(targetDeviceId, "history", RemoteSchedulePayload.BuildHistory(operationId, limit), ct)
    End Function

End Class
#End If
