#If Not NETFRAMEWORK Or EXCHANGEKIT_CORE Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Globalization
Imports System.Text
Imports System.Text.Json
Imports System.Text.RegularExpressions
Imports System.Threading
Imports System.Threading.Tasks

' FMSWIN-0803. REMOTE-CONTROL 0.25 rule 30, the CONTROLLER side of `device ask` and `device ask-cancel`: a short question
' with two to four answers put on another device of the account, and the pressed answer read back.
'
'   - One question is one shared `question-id` and one `command-request` per device, each with its own requestId; the
'     payload is the ordinary sealed one of rule 5 (RemoteControlController), so no wire or carrier changes here.
'   - The wait of one device is rule 30's budget: `timeout-seconds` plus 90 seconds over the server, `ttlSeconds` plus 900
'     plus `timeout-seconds` over Drive - bounded by the caller's own cap (APP-COMMANDS rule 8 for a local CLI wrapper).
'   - Fan-out: the first `answered` wins; every other device that may still show the question is sent `device ask-cancel`.
'     A device that is unreachable ends at once; when every device is unreachable the ask ends without waiting.
'   - A fallback answer on no reply is the caller's, never forged as a tap here (rule 30, controller fallback).
'
' No window, no registry, no sentence: the folder is linked into the Share Manager, the viewer and the tests. The question
' and its answers are data for the verb and never for a log (rule 11).

''' <summary>The closed words a phone question ends in, per device and for the whole ask.</summary>
Friend NotInheritable Class PhoneQuestionOutcomes

    Private Sub New()
    End Sub

    Friend Const Answered As String = "answered"
    Friend Const NoReply As String = "no-reply"
    Friend Const Withdrawn As String = "withdrawn"
    Friend Const Unreachable As String = "unreachable"
    Friend Const Failed As String = "failed"

    ''' <summary>The controller's own verdict for one device: no answer within the wait. Reported as <see cref="NoReply"/>
    ''' (or <see cref="Withdrawn"/> when the caller stopped the ask) and withdrawn from the device.</summary>
    Friend Const Timeout As String = "timeout"

End Class

''' <summary>One question of rule 30 and the reading of one device's answer.</summary>
Friend NotInheritable Class RemoteControlPhoneQuestion

    Friend Const AskVerb As String = "device ask"
    Friend Const CancelVerb As String = "device ask-cancel"
    Friend Const DefaultSeconds As Integer = 300
    Friend Const MinimumSeconds As Integer = 10
    Friend Const MaximumSeconds As Integer = 3600
    Friend Const MaxQuestionChars As Integer = 200
    Friend Const MaxOptionChars As Integer = 40
    Friend Const MinOptions As Integer = 2
    Friend Const MaxOptions As Integer = 4

    ''' <summary>How long one withdrawal waits for the device's `{"cancelled": ..}`; over Drive the packet is written and the
    ''' answer usually comes later than this.</summary>
    Friend Const WithdrawWaitMs As Integer = 30000

    Friend ReadOnly Id As String
    Friend ReadOnly Question As String
    Friend ReadOnly Options As IReadOnlyList(Of String)
    Friend ReadOnly TimeoutSeconds As Integer

    Private Sub New(id As String, question As String, options As IReadOnlyList(Of String), timeoutSeconds As Integer)
        Me.Id = id
        Me.Question = question
        Me.Options = options
        Me.TimeoutSeconds = timeoutSeconds
    End Sub

    ''' <summary>The question when every argument keeps rule 30, else Nothing and the name of the first argument that does not
    ''' (`question-id`, `question`, `options`, `timeout-seconds`).</summary>
    Friend Shared Function TryCreate(id As String, question As String, options As IEnumerable(Of String), timeoutSeconds As Integer,
                                     ByRef created As RemoteControlPhoneQuestion) As String
        created = Nothing
        If Not ValidId(id) Then Return "question-id"
        If Not ValidText(question, MaxQuestionChars) Then Return "question"
        Dim list As New List(Of String)()
        Dim seen As New HashSet(Of String)(StringComparer.Ordinal)
        If options IsNot Nothing Then
            For Each item As String In options
                If Not ValidText(item, MaxOptionChars) OrElse Not seen.Add(item) Then Return "options"
                list.Add(item)
            Next
        End If
        If list.Count < MinOptions OrElse list.Count > MaxOptions Then Return "options"
        If timeoutSeconds < MinimumSeconds OrElse timeoutSeconds > MaximumSeconds Then Return "timeout-seconds"
        created = New RemoteControlPhoneQuestion(id, question, list.AsReadOnly(), timeoutSeconds)
        Return Nothing
    End Function

    ''' <summary>Rule 30: 1 to 64 ASCII characters of A-Z, a-z, 0-9, _ and -.</summary>
    Friend Shared Function ValidId(id As String) As Boolean
        Return id IsNot Nothing AndAlso Regex.IsMatch(id, "\A[A-Za-z0-9_-]{1,64}\z")
    End Function

    ''' <summary>Plain text of 1 to <paramref name="limit"/> characters (Unicode scalar values), not blank, no control character.</summary>
    Friend Shared Function ValidText(value As String, limit As Integer) As Boolean
        If String.IsNullOrWhiteSpace(value) Then Return False
#If NETFRAMEWORK Then
        Dim count As Integer = 0
        Dim i As Integer = 0
        While i < value.Length
            Dim cp As Integer
            If Char.IsHighSurrogate(value, i) Then
                If i + 1 >= value.Length OrElse Not Char.IsLowSurrogate(value, i + 1) Then Return False
                cp = Char.ConvertToUtf32(value, i)
                i += 2
            ElseIf Char.IsLowSurrogate(value, i) Then
                Return False
            Else
                cp = AscW(value(i))
                i += 1
            End If
            If cp = &HFFFD OrElse Char.IsControl(Char.ConvertFromUtf32(cp), 0) Then Return False
            count += 1
            If count > limit Then Return False
        End While
        Return True
#Else
        Dim count As Integer = 0
        For Each character As Rune In value.EnumerateRunes()
            If character = Rune.ReplacementChar OrElse Rune.IsControl(character) Then Return False
            count += 1
            If count > limit Then Return False
        Next
        Return True
#End If
    End Function

    ''' <summary>Rule 30's wait for one device: over the server `timeout-seconds` + 90 s, over Drive `ttlSeconds` + 900 s +
    ''' `timeout-seconds`.</summary>
    Friend Shared Function WaitMs(transport As RemoteControlTransportKind, ttlSeconds As Integer, timeoutSeconds As Integer) As Integer
        If transport = RemoteControlTransportKind.Drive Then Return (ttlSeconds + 900 + timeoutSeconds) * 1000
        Return (timeoutSeconds + 90) * 1000
    End Function

    Friend Function ToAsk(device As RemoteControlTargetDevice, now As DateTimeOffset) As RemoteControlAsk
        Dim args As RemoteControlArg() = {
            IdArg(Id),
            New RemoteControlArg("question", JsonOf(Sub(writer) writer.WriteStringValue(Question))),
            New RemoteControlArg("options", JsonOf(Sub(writer)
                                                       writer.WriteStartArray()
                                                       For Each label As String In Options
                                                           writer.WriteStringValue(label)
                                                       Next
                                                       writer.WriteEndArray()
                                                   End Sub)),
            New RemoteControlArg("timeout-seconds", TimeoutSeconds.ToString(CultureInfo.InvariantCulture))}
        Return New RemoteControlAsk(device, AskVerb, args, ExchangeIds.NewId(), now,
                                    RemoteControlLimits.TtlDefaultSeconds, 0, False, 0)
    End Function

    Friend Shared Function ToCancel(device As RemoteControlTargetDevice, id As String, now As DateTimeOffset) As RemoteControlAsk
        Return New RemoteControlAsk(device, CancelVerb, {IdArg(id)}, ExchangeIds.NewId(), now,
                                    RemoteControlLimits.TtlDefaultSeconds, 0, False, 0)
    End Function

    Private Shared Function IdArg(id As String) As RemoteControlArg
        Return New RemoteControlArg("question-id", JsonOf(Sub(writer) writer.WriteStringValue(id)))
    End Function

    ''' <summary>One JSON value written without reflection (the raw value of a <see cref="RemoteControlArg"/>).</summary>
    Private Shared Function JsonOf(write As Action(Of Utf8JsonWriter)) As String
        Using buffer As New System.IO.MemoryStream()
            Using writer As New Utf8JsonWriter(buffer)
                write.Invoke(writer)
            End Using
            Return Encoding.UTF8.GetString(buffer.ToArray())
        End Using
    End Function

    ''' <summary>What one device's answer means (rule 30): only the exact shapes of `answered`, `no-reply` and `withdrawn`
    ''' count; the server's clear reasons, a sealed not-permitted and an older target's unknown-verb are `unreachable`; the
    ''' controller's own time-out is `timeout`; everything else is `failed`.</summary>
    Friend Function ReadAnswer(reply As RemoteControlSendOutcome) As PhoneQuestionAnswer
        If reply Is Nothing OrElse reply.Answer Is Nothing Then Return New PhoneQuestionAnswer(PhoneQuestionOutcomes.Failed)
        Dim answer As RemoteControlAnswer = reply.Answer
        Select Case reply.Row
            Case RemoteControlRefusalRow.Unavailable, RemoteControlRefusalRow.Unsupported,
                 RemoteControlRefusalRow.GuestNotPermitted, RemoteControlRefusalRow.NotPermitted
                Return New PhoneQuestionAnswer(PhoneQuestionOutcomes.Unreachable)
            Case RemoteControlRefusalRow.Timeout
                Return New PhoneQuestionAnswer(PhoneQuestionOutcomes.Timeout)
        End Select
        If String.Equals(answer.Reason, "unknown-verb", StringComparison.Ordinal) Then Return New PhoneQuestionAnswer(PhoneQuestionOutcomes.Unreachable)
        If String.IsNullOrEmpty(answer.DataJson) Then Return New PhoneQuestionAnswer(PhoneQuestionOutcomes.Failed)

        Try
            Using doc As JsonDocument = JsonDocument.Parse(answer.DataJson)
                Dim data As JsonElement = doc.RootElement
                If Not String.Equals(Text(data, "questionId"), Id, StringComparison.Ordinal) Then Return New PhoneQuestionAnswer(PhoneQuestionOutcomes.Failed)
                Select Case Text(data, "outcome")
                    Case PhoneQuestionOutcomes.NoReply
                        If answer.Status = RemoteControlStatus.Failed AndAlso answer.ExitCode = 2 AndAlso
                           String.Equals(answer.Reason, "no-reply", StringComparison.Ordinal) Then
                            Return New PhoneQuestionAnswer(PhoneQuestionOutcomes.NoReply)
                        End If
                    Case PhoneQuestionOutcomes.Withdrawn
                        If answer.Status = RemoteControlStatus.Refused AndAlso answer.ExitCode = 16 AndAlso
                           String.Equals(answer.Reason, "ask-withdrawn", StringComparison.Ordinal) Then
                            Return New PhoneQuestionAnswer(PhoneQuestionOutcomes.Withdrawn)
                        End If
                    Case PhoneQuestionOutcomes.Answered
                        Dim indexValue As JsonElement
                        Dim index As Integer
                        Dim answeredAt As JsonElement
                        Dim timestamp As DateTimeOffset
                        If answer.Status = RemoteControlStatus.Done AndAlso answer.ExitCode = 0 AndAlso
                           data.TryGetProperty("index", indexValue) AndAlso indexValue.ValueKind = JsonValueKind.Number AndAlso
                           indexValue.TryGetInt32(index) AndAlso index >= 0 AndAlso index < Options.Count AndAlso
                           String.Equals(Options(index), Text(data, "answer"), StringComparison.Ordinal) AndAlso
                           data.TryGetProperty("answeredAt", answeredAt) AndAlso answeredAt.ValueKind = JsonValueKind.String AndAlso
                           answeredAt.TryGetDateTimeOffset(timestamp) AndAlso timestamp.Offset = TimeSpan.Zero Then
                            Return New PhoneQuestionAnswer(PhoneQuestionOutcomes.Answered, Options(index), index)
                        End If
                End Select
            End Using
        Catch ex As JsonException
        End Try
        Return New PhoneQuestionAnswer(PhoneQuestionOutcomes.Failed)
    End Function

    Private Shared Function Text(data As JsonElement, key As String) As String
        Dim value As JsonElement
        If data.ValueKind <> JsonValueKind.Object OrElse Not data.TryGetProperty(key, value) OrElse
           value.ValueKind <> JsonValueKind.String Then Return Nothing
        Return value.GetString()
    End Function

    ''' <summary>Asks one device and reads its answer. <paramref name="capMs"/> above 0 bounds rule 30's wait (the caller's own
    ''' limit); a cancelled <paramref name="ct"/> ends the wait with `timeout` after the carrier stopped sending. Never throws.</summary>
    Friend Async Function SendAsync(target As RemoteControlTargetDevice, carrier As IRemoteCommandCarrier, capMs As Integer,
                                    ct As CancellationToken) As Task(Of PhoneQuestionAnswer)
        If target Is Nothing OrElse carrier Is Nothing OrElse Not target.CanSeal Then Return New PhoneQuestionAnswer(PhoneQuestionOutcomes.Unreachable)
        Dim ask As RemoteControlAsk = ToAsk(target, DateTimeOffset.UtcNow)
        Dim waitBudget As Integer = WaitMs(target.Transport, ask.TtlSeconds, TimeoutSeconds)
        If capMs > 0 Then waitBudget = Math.Min(waitBudget, capMs)
        Try
            Dim reply As RemoteControlSendOutcome = Await RemoteControlController.SendAsync(
                carrier, ask, waitBudget, ask.IssuedAt, ct, drainOnCancellation:=True).ConfigureAwait(False)
            Dim read As PhoneQuestionAnswer = ReadAnswer(reply)
            read.Reply = reply
            Return read
        Catch ex As OperationCanceledException When ct.IsCancellationRequested
            Return New PhoneQuestionAnswer(PhoneQuestionOutcomes.Timeout)
        Catch ex As Exception When Not (TypeOf ex Is OutOfMemoryException OrElse TypeOf ex Is StackOverflowException OrElse TypeOf ex Is AccessViolationException)
            Return New PhoneQuestionAnswer(PhoneQuestionOutcomes.Failed)
        End Try
    End Function

    ''' <summary>Sends `device ask-cancel` for <paramref name="id"/> to one device: True only when the device answered
    ''' `done` with `{"cancelled": true}`. Never throws.</summary>
    Friend Shared Async Function WithdrawAsync(target As RemoteControlTargetDevice, carrier As IRemoteCommandCarrier, id As String,
                                               waitMs As Integer, ct As CancellationToken) As Task(Of Boolean)
        If target Is Nothing OrElse carrier Is Nothing OrElse Not target.CanSeal OrElse Not ValidId(id) Then Return False
        Try
            Dim now As DateTimeOffset = DateTimeOffset.UtcNow
            Dim reply As RemoteControlSendOutcome = Await RemoteControlController.SendAsync(carrier, ToCancel(target, id, now),
                waitMs, now, ct, drainOnCancellation:=True).ConfigureAwait(False)
            If reply Is Nothing OrElse reply.Answer Is Nothing OrElse reply.Answer.Status <> RemoteControlStatus.Done OrElse
               String.IsNullOrEmpty(reply.Answer.DataJson) Then Return False
            Using doc As JsonDocument = JsonDocument.Parse(reply.Answer.DataJson)
                Dim value As JsonElement
                Return doc.RootElement.ValueKind = JsonValueKind.Object AndAlso
                       doc.RootElement.TryGetProperty("cancelled", value) AndAlso value.ValueKind = JsonValueKind.True
            End Using
        Catch ex As Exception When Not (TypeOf ex Is OutOfMemoryException OrElse TypeOf ex Is StackOverflowException OrElse TypeOf ex Is AccessViolationException)
            Return False
        End Try
    End Function

    Public Overrides Function ToString() As String
        Return NameOf(RemoteControlPhoneQuestion)
    End Function

End Class

''' <summary>One device's answer as read by <see cref="RemoteControlPhoneQuestion.ReadAnswer"/>.</summary>
Friend NotInheritable Class PhoneQuestionAnswer

    Friend ReadOnly Outcome As String
    Friend ReadOnly Answer As String
    Friend ReadOnly Index As Integer?

    Friend Sub New(outcome As String, Optional answer As String = Nothing, Optional index As Integer? = Nothing)
        Me.Outcome = outcome
        Me.Answer = answer
        Me.Index = index
    End Sub

    Public Overrides Function ToString() As String
        Return NameOf(PhoneQuestionAnswer)
    End Function

    ''' <summary>The device's whole reply, for a window that words a refusal as it words any other verb's; Nothing when
    ''' nothing was sent or read.</summary>
    Friend Property Reply As RemoteControlSendOutcome

End Class

''' <summary>How one asked device ended: answered, no-reply, withdrawn, unreachable or failed.</summary>
Friend NotInheritable Class PhoneQuestionTarget

    Friend ReadOnly DeviceId As String
    Friend ReadOnly DeviceName As String
    Friend ReadOnly Product As String
    Friend ReadOnly Outcome As String

    ''' <summary>The device's whole reply; Nothing when nothing was sent or its wait was stopped.</summary>
    Friend ReadOnly Reply As RemoteControlSendOutcome

    Friend Sub New(deviceId As String, deviceName As String, outcome As String, Optional reply As RemoteControlSendOutcome = Nothing,
                   Optional product As String = "")
        Me.Reply = reply
        Me.DeviceId = If(deviceId, String.Empty)
        Me.DeviceName = If(deviceName, String.Empty)
        Me.Product = If(product, String.Empty)
        Me.Outcome = outcome
    End Sub

    Public Overrides Function ToString() As String
        Return NameOf(PhoneQuestionTarget)
    End Function

End Class

''' <summary>The end of one fan-out ask (rule 30).</summary>
Friend NotInheritable Class PhoneQuestionResult

    ''' <summary>answered, no-reply, withdrawn, unreachable or failed.</summary>
    Friend ReadOnly Outcome As String

    ''' <summary>The pressed answer and its index; Nothing unless <see cref="Outcome"/> is answered.</summary>
    Friend ReadOnly Answer As String
    Friend ReadOnly Index As Integer?

    ''' <summary>The device that answered; Nothing unless <see cref="Outcome"/> is answered.</summary>
    Friend ReadOnly AnsweredBy As RemoteControlTargetDevice

    Friend ReadOnly Targets As IReadOnlyList(Of PhoneQuestionTarget)

    ''' <summary>The withdrawals sent to every other device that may still show the question; completes when they ended and
    ''' never faults. The answer does not wait for it.</summary>
    Friend ReadOnly Withdrawals As Task

    Friend Sub New(outcome As String, answer As String, index As Integer?, answeredBy As RemoteControlTargetDevice,
                   targets As IReadOnlyList(Of PhoneQuestionTarget), withdrawals As Task)
        Me.Outcome = outcome
        Me.Answer = answer
        Me.Index = index
        Me.AnsweredBy = answeredBy
        Me.Targets = targets
        Me.Withdrawals = If(withdrawals, Task.CompletedTask)
    End Sub

    Public Overrides Function ToString() As String
        Return NameOf(PhoneQuestionResult)
    End Function

End Class

''' <summary>Rule 30's multi-device fan-out: one shared question-id, one request per device, the first `answered` wins and
''' every device that may still show the question gets `device ask-cancel`.</summary>
Friend NotInheritable Class RemoteControlPhoneAsk

    Private Sub New()
    End Sub

    ''' <param name="carrierOf">The carrier that reaches a device (server first, Drive for a Drive-only device); Nothing or a
    ''' Nothing answer makes that device unreachable at once.</param>
    ''' <param name="capMs">The caller's bound on every device's wait; 0 keeps rule 30's budgets.</param>
    ''' <param name="ct">The caller withdraws the question by cancelling: the result is then `withdrawn` unless an answer
    ''' came first.</param>
    Friend Shared Async Function AskAsync(question As RemoteControlPhoneQuestion, targets As IEnumerable(Of RemoteControlTargetDevice),
                                          carrierOf As Func(Of RemoteControlTargetDevice, IRemoteCommandCarrier), capMs As Integer,
                                          ct As CancellationToken) As Task(Of PhoneQuestionResult)
        If question Is Nothing Then Throw New ArgumentNullException(NameOf(question))
        Dim devices As New List(Of RemoteControlTargetDevice)()
        If targets IsNot Nothing Then
            Dim seen As New HashSet(Of String)(StringComparer.Ordinal)
            For Each device As RemoteControlTargetDevice In targets
                If device IsNot Nothing AndAlso seen.Add(device.DeviceId) Then devices.Add(device)
            Next
        End If

        Dim count As Integer = devices.Count
        Dim outcomes(count - 1) As String
        Dim carriers(count - 1) As IRemoteCommandCarrier
        Dim stopped(count - 1) As Boolean
        Dim replies(count - 1) As RemoteControlSendOutcome
        Dim winner As Integer = -1
        Dim winning As PhoneQuestionAnswer = Nothing

        Using stopAll As CancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(ct)
            Dim running As New Dictionary(Of Task(Of PhoneQuestionAnswer), Integer)()
            For i As Integer = 0 To count - 1
                Dim carrier As IRemoteCommandCarrier = Nothing
                If carrierOf IsNot Nothing AndAlso devices(i).CanSeal Then carrier = carrierOf.Invoke(devices(i))
                If carrier Is Nothing Then
                    outcomes(i) = PhoneQuestionOutcomes.Unreachable
                    Continue For
                End If
                carriers(i) = carrier
                running.Add(question.SendAsync(devices(i), carrier, capMs, stopAll.Token), i)
            Next

            While running.Count > 0
                Dim finished As Task(Of PhoneQuestionAnswer) = Await Task.WhenAny(Of PhoneQuestionAnswer)(
                    New List(Of Task(Of PhoneQuestionAnswer))(running.Keys)).ConfigureAwait(False)
                Dim index As Integer = running(finished)
                running.Remove(finished)
                Dim answer As PhoneQuestionAnswer = Await finished.ConfigureAwait(False)
                outcomes(index) = answer.Outcome
                replies(index) = answer.Reply
                If String.Equals(answer.Outcome, PhoneQuestionOutcomes.Answered, StringComparison.Ordinal) Then
                    winner = index
                    winning = answer
                    Exit While
                End If
            End While

            If running.Count > 0 Then
                ' the first answer counts: stop waiting for the rest; each carrier stops sending before it is withdrawn
                stopAll.Cancel()
                For Each pair As KeyValuePair(Of Task(Of PhoneQuestionAnswer), Integer) In running
                    stopped(pair.Value) = True
                    outcomes(pair.Value) = PhoneQuestionOutcomes.Withdrawn
                Next
                Try
                    Await Task.WhenAll(New List(Of Task(Of PhoneQuestionAnswer))(running.Keys)).ConfigureAwait(False)
                Catch ex As Exception When Not (TypeOf ex Is OutOfMemoryException OrElse TypeOf ex Is StackOverflowException OrElse TypeOf ex Is AccessViolationException)
                End Try
            End If
        End Using

        Dim callerStopped As Boolean = winner < 0 AndAlso ct.IsCancellationRequested
        Dim pending As New List(Of Integer)()
        Dim listed As New List(Of PhoneQuestionTarget)(count)
        For i As Integer = 0 To count - 1
            Dim outcome As String = outcomes(i)
            If stopped(i) OrElse String.Equals(outcome, PhoneQuestionOutcomes.Timeout, StringComparison.Ordinal) Then
                ' the device may still show the question: withdraw it there
                pending.Add(i)
                If Not stopped(i) Then outcome = If(callerStopped, PhoneQuestionOutcomes.Withdrawn, PhoneQuestionOutcomes.NoReply)
            End If
            listed.Add(New PhoneQuestionTarget(devices(i).DeviceId, devices(i).DeviceName, outcome, replies(i), devices(i).ProgramName))
        Next

        Dim withdrawals As Task = WithdrawAllAsync(question.Id, devices, carriers, pending)
        If winner >= 0 Then
            Return New PhoneQuestionResult(PhoneQuestionOutcomes.Answered, winning.Answer, winning.Index, devices(winner), listed.AsReadOnly(), withdrawals)
        End If
        Return New PhoneQuestionResult(Overall(outcomes, callerStopped), Nothing, Nothing, Nothing, listed.AsReadOnly(), withdrawals)
    End Function

    ''' <summary>The whole ask with no answer: the caller's stop is `withdrawn`; else any device with no reply (or the
    ''' controller's own time-out) makes it `no-reply`; else a device that withdrew it, a failure, and last `unreachable`
    ''' (also when no device was named).</summary>
    Private Shared Function Overall(outcomes As String(), callerStopped As Boolean) As String
        If callerStopped Then Return PhoneQuestionOutcomes.Withdrawn
        If Has(outcomes, PhoneQuestionOutcomes.NoReply) OrElse Has(outcomes, PhoneQuestionOutcomes.Timeout) Then Return PhoneQuestionOutcomes.NoReply
        If Has(outcomes, PhoneQuestionOutcomes.Withdrawn) Then Return PhoneQuestionOutcomes.Withdrawn
        If Has(outcomes, PhoneQuestionOutcomes.Failed) Then Return PhoneQuestionOutcomes.Failed
        Return PhoneQuestionOutcomes.Unreachable
    End Function

    Private Shared Function Has(outcomes As String(), word As String) As Boolean
        For Each outcome As String In outcomes
            If String.Equals(outcome, word, StringComparison.Ordinal) Then Return True
        Next
        Return False
    End Function

    ''' <summary>`device ask-cancel` to each pending device at once, independent of the caller's token (the withdrawal must
    ''' leave also when the caller stopped). Never faults.</summary>
    Private Shared Async Function WithdrawAllAsync(id As String, devices As IReadOnlyList(Of RemoteControlTargetDevice),
                                                   carriers As IRemoteCommandCarrier(), pending As IReadOnlyList(Of Integer)) As Task
        If pending.Count = 0 Then Return
        Dim sends As New List(Of Task(Of Boolean))(pending.Count)
        For Each i As Integer In pending
            sends.Add(RemoteControlPhoneQuestion.WithdrawAsync(devices(i), carriers(i), id, RemoteControlPhoneQuestion.WithdrawWaitMs, CancellationToken.None))
        Next
        Try
            Await Task.WhenAll(sends).ConfigureAwait(False)
        Catch ex As Exception When Not (TypeOf ex Is OutOfMemoryException OrElse TypeOf ex Is StackOverflowException OrElse TypeOf ex Is AccessViolationException)
        End Try
    End Function

End Class
#End If
