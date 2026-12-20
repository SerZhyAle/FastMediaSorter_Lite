#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Text
Imports System.Text.Json
Imports System.Threading
Imports System.Threading.Tasks
Imports Xunit

''' <summary>
''' FMSWIN-0803 (REMOTE-CONTROL 0.25 rule 30, the controller side): the argument bounds of `device ask`, the sealed payload
''' shape the Android target reads, the wait budgets of both carriers, the reading of each answer shape, and the multi-device
''' fan-out - the first answer wins and every other device is withdrawn, all-unreachable ends at once, the caller's stop and
''' the caller's cap withdraw the question. A scripted carrier stands in for the server and Drive transports.
''' </summary>
Public Class RemoteControlPhoneQuestionTests

    Private Shared Function Phone(id As String, Optional transport As RemoteControlTransportKind = RemoteControlTransportKind.Server,
                                  Optional kem As String = "kem") As RemoteControlTargetDevice
        Return New RemoteControlTargetDevice(id, "Phone " & id, "FastMediaSorter", transport, True, String.Empty, kem)
    End Function

    Private Shared Function Question(Optional id As String = "q-1", Optional timeoutSeconds As Integer = 300) As RemoteControlPhoneQuestion
        Dim created As RemoteControlPhoneQuestion = Nothing
        Assert.Null(RemoteControlPhoneQuestion.TryCreate(id, "Which view?", {"grid", "list"}, timeoutSeconds, created))
        Return created
    End Function

    <Fact>
    Public Sub TryCreate_names_the_first_argument_outside_rule_30()
        Dim created As RemoteControlPhoneQuestion = Nothing
        Assert.Equal("question-id", RemoteControlPhoneQuestion.TryCreate("q 1", "Go?", {"a", "b"}, 300, created))
        Assert.Equal("question-id", RemoteControlPhoneQuestion.TryCreate(New String("q"c, 65), "Go?", {"a", "b"}, 300, created))
        Assert.Equal("question", RemoteControlPhoneQuestion.TryCreate("q", "  ", {"a", "b"}, 300, created))
        Assert.Equal("question", RemoteControlPhoneQuestion.TryCreate("q", New String("x"c, 201), {"a", "b"}, 300, created))
        Assert.Equal("question", RemoteControlPhoneQuestion.TryCreate("q", "Go?" & vbLf & "now", {"a", "b"}, 300, created))
        Assert.Equal("options", RemoteControlPhoneQuestion.TryCreate("q", "Go?", {"a"}, 300, created))
        Assert.Equal("options", RemoteControlPhoneQuestion.TryCreate("q", "Go?", {"a", "b", "c", "d", "e"}, 300, created))
        Assert.Equal("options", RemoteControlPhoneQuestion.TryCreate("q", "Go?", {"a", "a"}, 300, created))
        Assert.Equal("options", RemoteControlPhoneQuestion.TryCreate("q", "Go?", {"a", New String("b"c, 41)}, 300, created))
        Assert.Equal("timeout-seconds", RemoteControlPhoneQuestion.TryCreate("q", "Go?", {"a", "b"}, 9, created))
        Assert.Equal("timeout-seconds", RemoteControlPhoneQuestion.TryCreate("q", "Go?", {"a", "b"}, 3601, created))
        Assert.Null(created)
        Assert.Null(RemoteControlPhoneQuestion.TryCreate("Q_9-x", New String("x"c, 200), {"a", "b", "c", "d"}, 10, created))
        Assert.NotNull(created)
    End Sub

    <Fact>
    Public Sub The_payload_carries_rule_30_args_with_the_options_array()
        Dim ask As RemoteControlAsk = Question().ToAsk(Phone("p1"), New DateTimeOffset(2026, 12, 17, 10, 0, 0, TimeSpan.Zero))
        Assert.Equal("device ask", ask.Verb)
        Dim clear As Byte() = RemoteControlRequestJson.Serialize(ask.Request)
        Using doc As JsonDocument = JsonDocument.Parse(clear)
            Dim root As JsonElement = doc.RootElement
            Assert.Equal("device ask", root.GetProperty("verb").GetString())
            Dim args As JsonElement = root.GetProperty("args")
            Assert.Equal("q-1", args.GetProperty("question-id").GetString())
            Assert.Equal("Which view?", args.GetProperty("question").GetString())
            Dim options As JsonElement = args.GetProperty("options")
            Assert.Equal(JsonValueKind.Array, options.ValueKind)
            Assert.Equal(2, options.GetArrayLength())
            Assert.Equal("list", options(1).GetString())
            Assert.Equal(300, args.GetProperty("timeout-seconds").GetInt32())
        End Using
    End Sub

    <Fact>
    Public Sub The_wait_follows_rule_30_per_transport()
        Assert.Equal(390000, RemoteControlPhoneQuestion.WaitMs(RemoteControlTransportKind.Server, 120, 300))
        Assert.Equal(1320000, RemoteControlPhoneQuestion.WaitMs(RemoteControlTransportKind.Drive, 120, 300))
    End Sub

    <Fact>
    Public Async Function The_first_answer_wins_and_the_other_device_is_withdrawn() As Task
        Dim carrier As New PhoneCarrier()
        carrier.Script("a") = PhoneScript.Answer(1, 50)
        carrier.Script("b") = PhoneScript.Hang
        Dim result As PhoneQuestionResult = Await RemoteControlPhoneAsk.AskAsync(Question(), {Phone("a"), Phone("b")},
                                                                                Function(device) carrier, 0, CancellationToken.None)
        Assert.Equal(PhoneQuestionOutcomes.Answered, result.Outcome)
        Assert.Equal("list", result.Answer)
        Assert.Equal(1, result.Index.Value)
        Assert.Equal("a", result.AnsweredBy.DeviceId)
        Await result.Withdrawals
        Assert.Equal({"b"}, carrier.CancelledOn())
        Assert.Equal(PhoneQuestionOutcomes.Withdrawn, result.Targets(1).Outcome)
        Assert.Equal("q-1", carrier.CancelledIds()(0))
    End Function

    <Fact>
    Public Async Function Every_device_unreachable_ends_without_waiting() As Task
        Dim carrier As New PhoneCarrier()
        carrier.Script("a") = PhoneScript.Clear("unavailable")
        carrier.Script("b") = PhoneScript.Clear("unsupported")
        Dim started As DateTime = DateTime.UtcNow
        Dim result As PhoneQuestionResult = Await RemoteControlPhoneAsk.AskAsync(Question(), {Phone("a"), Phone("b"), Phone("c", kem:=String.Empty)},
                                                                                Function(device) carrier, 0, CancellationToken.None)
        Assert.Equal(PhoneQuestionOutcomes.Unreachable, result.Outcome)
        Assert.True((DateTime.UtcNow - started).TotalSeconds < 5)
        Await result.Withdrawals
        Assert.Empty(carrier.CancelledOn())
        Assert.Equal(2, carrier.Asked)
    End Function

    <Fact>
    Public Async Function No_reply_of_the_device_is_no_reply_and_nothing_is_withdrawn() As Task
        Dim carrier As New PhoneCarrier()
        carrier.Script("a") = PhoneScript.NoReply
        carrier.Script("b") = PhoneScript.Clear("unavailable")
        Dim result As PhoneQuestionResult = Await RemoteControlPhoneAsk.AskAsync(Question(), {Phone("a"), Phone("b")},
                                                                                Function(device) carrier, 0, CancellationToken.None)
        Assert.Equal(PhoneQuestionOutcomes.NoReply, result.Outcome)
        Assert.Null(result.Answer)
        Await result.Withdrawals
        Assert.Empty(carrier.CancelledOn())
    End Function

    <Fact>
    Public Async Function The_caller_stop_withdraws_the_question() As Task
        Dim carrier As New PhoneCarrier()
        carrier.Script("a") = PhoneScript.Hang
        Using stopper As New CancellationTokenSource(100)
            Dim result As PhoneQuestionResult = Await RemoteControlPhoneAsk.AskAsync(Question(), {Phone("a")},
                                                                                    Function(device) carrier, 0, stopper.Token)
            Assert.Equal(PhoneQuestionOutcomes.Withdrawn, result.Outcome)
            Await result.Withdrawals
        End Using
        Assert.Equal({"a"}, carrier.CancelledOn())
    End Function

    <Fact>
    Public Async Function The_caller_cap_ends_in_no_reply_and_withdraws() As Task
        Dim carrier As New PhoneCarrier()
        carrier.Script("a") = PhoneScript.Hang
        Dim result As PhoneQuestionResult = Await RemoteControlPhoneAsk.AskAsync(Question(), {Phone("a", RemoteControlTransportKind.Drive)},
                                                                                Function(device) carrier, 100, CancellationToken.None)
        Assert.Equal(PhoneQuestionOutcomes.NoReply, result.Outcome)
        Assert.Equal(PhoneQuestionOutcomes.NoReply, result.Targets(0).Outcome)
        Await result.Withdrawals
        Assert.Equal({"a"}, carrier.CancelledOn())
    End Function

    <Fact>
    Public Async Function An_answer_that_does_not_match_the_options_is_failed() As Task
        Dim carrier As New PhoneCarrier()
        carrier.Script("a") = PhoneScript.Answer(1, 0, "grid")
        Dim result As PhoneQuestionResult = Await RemoteControlPhoneAsk.AskAsync(Question(), {Phone("a")},
                                                                                Function(device) carrier, 0, CancellationToken.None)
        Assert.Equal(PhoneQuestionOutcomes.Failed, result.Outcome)
    End Function

    <Fact>
    Public Async Function An_older_target_without_the_verb_is_unreachable() As Task
        Dim carrier As New PhoneCarrier()
        carrier.Script("a") = PhoneScript.Sealed(RemoteControlAnswer.Create(RemoteControlStatus.Refused, 10, "unknown-verb", Nothing, Nothing))
        Dim result As PhoneQuestionResult = Await RemoteControlPhoneAsk.AskAsync(Question(), {Phone("a")},
                                                                                Function(device) carrier, 0, CancellationToken.None)
        Assert.Equal(PhoneQuestionOutcomes.Unreachable, result.Outcome)
    End Function

    ''' <summary>What one scripted device does with `device ask`.</summary>
    Private NotInheritable Class PhoneScript
        Public Kind As String
        Public Reply As RemoteControlCarrierReply
        Public Index As Integer
        Public DelayMs As Integer
        Public Label As String

        Public Shared ReadOnly Property Hang As PhoneScript
            Get
                Return New PhoneScript With {.Kind = "hang"}
            End Get
        End Property

        Public Shared ReadOnly Property NoReply As PhoneScript
            Get
                Return New PhoneScript With {.Kind = "no-reply"}
            End Get
        End Property

        Public Shared Function Answer(index As Integer, delayMs As Integer, Optional label As String = Nothing) As PhoneScript
            Return New PhoneScript With {.Kind = "answer", .Index = index, .DelayMs = delayMs, .Label = label}
        End Function

        Public Shared Function Clear(reason As String) As PhoneScript
            Return New PhoneScript With {.Kind = "reply", .Reply = RemoteControlCarrierReply.Clear(reason)}
        End Function

        Public Shared Function Sealed(answer As RemoteControlAnswer) As PhoneScript
            Return New PhoneScript With {.Kind = "reply", .Reply = RemoteControlCarrierReply.Sealed(answer)}
        End Function
    End Class

    ''' <summary>A carrier that reads the clear payload, plays each device's script for `device ask` and answers
    ''' `device ask-cancel` with `{"cancelled": true}`, recording on which device and for which question.</summary>
    Private NotInheritable Class PhoneCarrier
        Implements IRemoteCommandCarrier

        Public ReadOnly Script As New Dictionary(Of String, PhoneScript)(StringComparer.Ordinal)
        Private ReadOnly _gate As New Object()
        Private ReadOnly _cancelledOn As New List(Of String)()
        Private ReadOnly _cancelledIds As New List(Of String)()
        Private _asked As Integer

        Public ReadOnly Property Asked As Integer
            Get
                SyncLock _gate
                    Return _asked
                End SyncLock
            End Get
        End Property

        Public Function CancelledOn() As String()
            SyncLock _gate
                Return _cancelledOn.ToArray()
            End SyncLock
        End Function

        Public Function CancelledIds() As String()
            SyncLock _gate
                Return _cancelledIds.ToArray()
            End SyncLock
        End Function

        Public Async Function AskAsync(target As RemoteControlTargetDevice, requestId As String, clear As Byte(), ttlSeconds As Integer,
                                       ct As CancellationToken) As Task(Of RemoteControlCarrierReply) Implements IRemoteCommandCarrier.AskAsync
            Dim verb As String
            Dim questionId As String
            Using doc As JsonDocument = JsonDocument.Parse(Encoding.UTF8.GetString(clear))
                verb = doc.RootElement.GetProperty("verb").GetString()
                questionId = doc.RootElement.GetProperty("args").GetProperty("question-id").GetString()
            End Using
            If verb = "device ask-cancel" Then
                SyncLock _gate
                    _cancelledOn.Add(target.DeviceId)
                    _cancelledIds.Add(questionId)
                End SyncLock
                Return RemoteControlCarrierReply.Sealed(RemoteControlAnswer.Done("{""cancelled"":true}"))
            End If

            SyncLock _gate
                _asked += 1
            End SyncLock
            Dim play As PhoneScript = Script(target.DeviceId)
            Select Case play.Kind
                Case "hang"
                    Try
                        Await Task.Delay(Timeout.Infinite, ct)
                    Catch ex As OperationCanceledException
                    End Try
                    Return RemoteControlCarrierReply.NoAnswer
                Case "no-reply"
                    Return RemoteControlCarrierReply.Sealed(RemoteControlAnswer.Create(RemoteControlStatus.Failed, 2, "no-reply", Nothing,
                        "{""questionId"":""" & questionId & """,""outcome"":""no-reply""}"))
                Case "answer"
                    If play.DelayMs > 0 Then Await Task.Delay(play.DelayMs, ct)
                    Dim label As String = If(play.Label, If(play.Index = 0, "grid", "list"))
                    Return RemoteControlCarrierReply.Sealed(RemoteControlAnswer.Create(RemoteControlStatus.Done, 0, Nothing, Nothing,
                        "{""questionId"":""" & questionId & """,""outcome"":""answered"",""answer"":""" & label & """,""index"":" &
                        play.Index.ToString(System.Globalization.CultureInfo.InvariantCulture) & ",""answeredAt"":""2026-12-17T10:00:00Z""}"))
                Case Else
                    Return play.Reply
            End Select
        End Function
    End Class

End Class
#End If
