#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Text
Imports System.Threading
Imports System.Threading.Tasks

Partial Friend NotInheritable Class ExchangeDeviceAgent

    Private ReadOnly _scheduleRing As New ScheduledRemoteRing()
    Private ReadOnly _scheduleGate As New SemaphoreSlim(1, 1)
    Private ReadOnly _scheduleLifetime As New CancellationTokenSource()
    Private ReadOnly _scheduleRequester As New ExchangeScheduleRequester()
    Private _scheduleDispatcher As ScheduledRemoteDispatcher

    Private Sub DisposeScheduleRequests()
        Try : _scheduleLifetime.Cancel() : Catch : End Try
        _scheduleRequester.CancelAll()
    End Sub

    Private Shared Function ResolveScheduleRequesterName(session As ExchangeControlSession, deviceId As String) As String
        If session Is Nothing OrElse String.IsNullOrEmpty(deviceId) Then Return String.Empty
        Try
            If Not session.Model.HasSnapshot Then Return String.Empty
            For Each record As ExchangeDeviceRecord In session.Model.Snapshot().Devices
                If record IsNot Nothing AndAlso String.Equals(record.DeviceId, deviceId, StringComparison.Ordinal) Then
                    Return If(record.DeviceName, String.Empty)
                End If
            Next
        Catch
        End Try
        Return String.Empty
    End Function

    Private Async Function ReceiveScheduleRequestAsync(session As ExchangeControlSession, message As ExchangeEnvelope) As Task
        If session Is Nothing OrElse message Is Nothing Then Return
        Dim requestId As String = message.Text("requestId")
        Dim boxJson As String = message.Record("box")
        If String.IsNullOrEmpty(requestId) OrElse String.IsNullOrEmpty(boxJson) Then
            Return
        End If

        Dim ct As CancellationToken = _scheduleLifetime.Token
        Dim entered As Boolean = False
        Try
            Await _scheduleGate.WaitAsync(ct).ConfigureAwait(False)
            entered = True

            Dim box As ExchangeSealedBox = Nothing
            If Not ExchangeSealedBox.TryParse(boxJson, box) Then
                Return
            End If

            Dim ownDeviceId As String = ""
            If session.Sealed IsNot Nothing Then
                ownDeviceId = session.Sealed.OwnDeviceId
            End If
            If String.IsNullOrEmpty(ownDeviceId) Then Return

            Using ownKey As ExchangeDeviceKey = KeyStore().TryLoad(ownDeviceId)
                If ownKey Is Nothing Then Return

                Dim trustedKeyForFrom As Func(Of String, String) = Function(devId As String) As String
                    SyncLock _gate
                        If session.Sealed IsNot Nothing Then
                            Return session.Sealed.TrustedKeyOf(devId)
                        End If
                    End SyncLock
                    Return ""
                End Function

                Dim openResult As ExchangeSealedOpenResult = ExchangeSealedBoxes.Open(box, ownDeviceId, ownKey,
                                                                                  ExchangeSealedContext.Schedule(requestId),
                                                                                  trustedKeyForFrom)
                If Not openResult.Succeeded OrElse openResult.Payload Is Nothing Then
                    _ports.Log.Invoke("Exchange agent: remote schedule box dropped (sealed-failed)")
                    Return
                End If

                ' Item FQ: requester identity comes strictly from the authenticated sealed box (box.FromDeviceId), never clear fromDeviceId.
                Dim requesterId As String = box.FromDeviceId
                If String.IsNullOrEmpty(requesterId) Then
                    openResult.Wipe()
                    Return
                End If

                ' Idempotency ring check (item FT): repeated request with same requestId returns cached answer box.
                Dim cachedResultBox As String = Nothing
                If _scheduleRing.TryGet(requesterId, requestId, cachedResultBox) Then
                    openResult.Wipe()
                    Dim cachedEnv As New ExchangeEnvelope(ExchangeEnvelopeTypes.ScheduleResult)
                    cachedEnv.SetText("toDeviceId", requesterId).SetText("requestId", requestId).SetRecord("box", cachedResultBox)
                    Await session.SendAsync(cachedEnv, ct).ConfigureAwait(False)
                    Return
                End If

                Dim clearRequestJson As String = Encoding.UTF8.GetString(openResult.Payload)
                openResult.Wipe()

                If _scheduleDispatcher Is Nothing Then
                    Dim installed As Boolean = ScheduledHost.IsOffered()
                    _scheduleDispatcher = New ScheduledRemoteDispatcher(If(installed, ScheduledHost.Engine, Nothing),
                        ownDeviceId, installed, _ports.ScheduleConsentPrompt)
                End If

                Dim requesterName As String = ResolveScheduleRequesterName(session, requesterId)
                Dim clearAnswerJson As String = Await _scheduleDispatcher.ExecuteAsync(
                    requesterId, requesterName, requestId, clearRequestJson, ct).ConfigureAwait(False)
                Dim answerBytes As Byte() = Encoding.UTF8.GetBytes(clearAnswerJson)

                ' Seal answer box with context schedule-result:<requestId> addressed to requesterId.
                Dim recipient As New ExchangeSealedRecipient(requesterId, box.FromKey)
                Dim sealResult As ExchangeSealResult = ExchangeSealedBoxes.Seal(answerBytes,
                                                                            ExchangeSealedContext.ScheduleResult(requestId),
                                                                            ownDeviceId,
                                                                            ownKey,
                                                                            New ExchangeSealedRecipient() {recipient})
                If Not sealResult.Succeeded OrElse sealResult.Box Is Nothing Then
                    Return
                End If

                Dim resultBoxJson As String = sealResult.Box.ToJson()
                _scheduleRing.Record(requesterId, requestId, resultBoxJson)

                Dim resultEnv As ExchangeEnvelope = ExchangeMessages.ScheduleResult(requesterId, requestId, resultBoxJson)
                Await session.SendAsync(resultEnv, ct).ConfigureAwait(False)
            End Using
        Catch ex As OperationCanceledException
            Return
        Catch ex As ObjectDisposedException
            Return
        Finally
            If entered Then
                Try : _scheduleGate.Release() : Catch : End Try
            End If
        End Try
    End Function

    Private Sub HandleScheduleResult(session As ExchangeControlSession, message As ExchangeEnvelope)
        If session Is Nothing OrElse message Is Nothing Then Return
        _scheduleRequester.HandleResult(session, Function()
                                                     Dim ownId As String = If(session.Sealed Is Nothing, String.Empty, session.Sealed.OwnDeviceId)
                                                     If String.IsNullOrEmpty(ownId) Then Return Nothing
                                                     Return KeyStore().TryLoad(ownId)
                                                 End Function, message, _ports.Log)
    End Sub

    Private Async Function SendScheduleRequestCoreAsync(targetDeviceId As String,
                                                        verb As String,
                                                        clearRequestJson As String,
                                                        ct As CancellationToken,
                                                        Optional requestId As String = "",
                                                        Optional timeoutMs As Integer = 0) As Task(Of RemoteScheduleReply)
        Dim session As ExchangeControlSession
        SyncLock _gate
            session = _session
        End SyncLock
        Return Await _scheduleRequester.SendAsync(
            session,
            Function()
                If session Is Nothing OrElse session.Sealed Is Nothing OrElse String.IsNullOrEmpty(session.Sealed.OwnDeviceId) Then Return Nothing
                Return KeyStore().TryLoad(session.Sealed.OwnDeviceId)
            End Function,
            targetDeviceId, verb, clearRequestJson, ct, requestId, timeoutMs, _ports.Log).ConfigureAwait(False)
    End Function

    Friend Function SendSchedulePlacesAsync(targetDeviceId As String,
                                            ct As CancellationToken,
                                            Optional requestId As String = "",
                                            Optional timeoutMs As Integer = 0) As Task(Of RemoteScheduleReply)
        Return SendScheduleRequestCoreAsync(targetDeviceId, "places", RemoteSchedulePayload.BuildPlaces(), ct, requestId, timeoutMs)
    End Function

    Friend Function SendScheduleListAsync(targetDeviceId As String,
                                          ct As CancellationToken,
                                          Optional requestId As String = "",
                                          Optional timeoutMs As Integer = 0) As Task(Of RemoteScheduleReply)
        Return SendScheduleRequestCoreAsync(targetDeviceId, "list", RemoteSchedulePayload.BuildList(), ct, requestId, timeoutMs)
    End Function

    Friend Function SendScheduleSaveAsync(targetDeviceId As String,
                                          operationId As String,
                                          definition As RemoteScheduleDefinition,
                                          ct As CancellationToken,
                                          Optional requestId As String = "",
                                          Optional timeoutMs As Integer = 0) As Task(Of RemoteScheduleReply)
        Return SendScheduleRequestCoreAsync(targetDeviceId, "save", RemoteSchedulePayload.BuildSave(operationId, definition), ct, requestId, timeoutMs)
    End Function

    Friend Function SendScheduleSaveRawAsync(targetDeviceId As String,
                                             operationId As String,
                                             rawDefinitionJson As String,
                                             ct As CancellationToken,
                                             Optional requestId As String = "",
                                             Optional timeoutMs As Integer = 0) As Task(Of RemoteScheduleReply)
        Dim clearJson As String = String.Empty
        If Not RemoteSchedulePayload.BuildSaveFromRawDefinition(operationId, rawDefinitionJson, clearJson) Then
            Dim reqId As String = If(String.IsNullOrWhiteSpace(requestId), ExchangeIds.NewId(), requestId.Trim())
            Return Task.FromResult(RemoteScheduleReply.Failure(RemoteScheduleReplyKind.ProtocolError, reqId, If(targetDeviceId, String.Empty), "invalid-payload", "definition"))
        End If
        Return SendScheduleRequestCoreAsync(targetDeviceId, "save", clearJson, ct, requestId, timeoutMs)
    End Function

    Friend Function SendScheduleDeleteAsync(targetDeviceId As String,
                                            operationId As String,
                                            ct As CancellationToken,
                                            Optional requestId As String = "",
                                            Optional timeoutMs As Integer = 0) As Task(Of RemoteScheduleReply)
        Return SendScheduleRequestCoreAsync(targetDeviceId, "delete", RemoteSchedulePayload.BuildDelete(operationId), ct, requestId, timeoutMs)
    End Function

    Friend Function SendScheduleRunAsync(targetDeviceId As String,
                                         operationId As String,
                                         ct As CancellationToken,
                                         Optional requestId As String = "",
                                         Optional timeoutMs As Integer = 0) As Task(Of RemoteScheduleReply)
        Return SendScheduleRequestCoreAsync(targetDeviceId, "run", RemoteSchedulePayload.BuildRun(operationId), ct, requestId, timeoutMs)
    End Function

    Friend Function SendScheduleHistoryAsync(targetDeviceId As String,
                                             operationId As String,
                                             limit As Integer?,
                                             ct As CancellationToken,
                                             Optional requestId As String = "",
                                             Optional timeoutMs As Integer = 0) As Task(Of RemoteScheduleReply)
        Return SendScheduleRequestCoreAsync(targetDeviceId, "history", RemoteSchedulePayload.BuildHistory(operationId, limit), ct, requestId, timeoutMs)
    End Function

End Class
#End If
