#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Collections.Generic
Imports System.Globalization
Imports System.IO
Imports System.Linq
Imports System.Text
Imports System.Text.Json
Imports System.Threading
Imports System.Threading.Tasks
Imports Xunit
Imports K = fmsl.ExchangeAdminKit
Imports Tx = fmsl.ExchangeTranscriptStep

' ----------------------------------------------------------------------------------------------------------------------
' Ticket FMSWIN-0739 (DEVICE-EXCHANGE 1.11 items DZ/EC and 1.12 items EV/EY): client replay of the extended
' administration corpus through the REAL ExchangeRemoteAdminSession and ExchangeAdminWire over LockStepStream.
'
' Complements ExchangeAdminReplayTests (which stays pinned to frames-v2.json for admin-native and admin-websocket):
'   - parses and replays item EY's two additive step kinds: client-close (direction: "client->server", closed: true)
'     and server-silence (direction: "server->client", silenceMs: <n>);
'   - refuses to replay any transcript carrying an unknown step kind (item EY COULD NOT VERIFY rule);
'   - replays TLS probe (client-close with zero bytes), tls-required, sliding idle window + server silence + lapse,
'     client close after auth, and all ten REMOTE-ADMIN reply codes (bad-request for uncarried and unknown ops,
'     no-account, exists, bad-login, weak-password, bad-kind, bad-limit, capacity, not-found, internal);
'   - replays an external generated admin-ey-v1.json corpus file when FMS_ADMIN_EY_CORPUS is set or placed beside
'     TestData/exchange-vectors/admin-ey-v1.json (skipped cleanly until filed at release).
' ----------------------------------------------------------------------------------------------------------------------

Friend NotInheritable Class AdminEyCorpusFactAttribute
    Inherits FactAttribute

    Friend Const EnvVariable As String = "FMS_ADMIN_EY_CORPUS"
    Friend Const FileName As String = "admin-ey-v1.json"

    Public Sub New()
        If LocatePath() Is Nothing Then
            Skip = "generated admin-ey corpus not present (run go run ./cmd/exchange-vectors -admin-ey and set " & EnvVariable & "); not a pass"
        End If
    End Sub

    Friend Shared Function LocatePath() As String
        Dim explicitPath As String = Environment.GetEnvironmentVariable(EnvVariable)
        If Not String.IsNullOrWhiteSpace(explicitPath) AndAlso File.Exists(explicitPath) Then Return explicitPath
        Dim localDir As String = Path.GetDirectoryName(ExchangeVectorCorpus.TranscriptPath())
        If Not String.IsNullOrEmpty(localDir) Then
            Dim sibling As String = Path.Combine(localDir, FileName)
            If File.Exists(sibling) Then Return sibling
        End If
        Return Nothing
    End Function

End Class

Public Class ExchangeAdminEyReplayTests

    Private Shared ReadOnly AllTenReplyCodes As String() = {
        "bad-request", "no-account", "exists", "bad-login", "weak-password",
        "not-found", "capacity", "bad-kind", "bad-limit", "internal"}

    Private Shared Function FrameHex(json As String) As String
        Return Convert.ToHexString(Tx.FrameOf(json)).ToLowerInvariant()
    End Function

    Private Shared Function StepJsonFrame(stream As String, direction As String, json As String) As String
        Return "{""stream"":""" & stream & """,""direction"":""" & direction & """,""json"":" & JsonSerializer.Serialize(json) & ",""hex"":""" & FrameHex(json) & """}"
    End Function

    Private Shared Function StepClosed(stream As String, direction As String) As String
        Return "{""stream"":""" & stream & """,""direction"":""" & direction & """,""closed"":true}"
    End Function

    Private Shared Function StepSilence(stream As String, silenceMs As Integer) As String
        Return "{""stream"":""" & stream & """,""direction"":""server->client"",""silenceMs"":" & silenceMs.ToString(CultureInfo.InvariantCulture) & "}"
    End Function

    Private Shared Function BuildEyDocumentJson() As String
        Dim tok As String = K.Token
        Dim steps As New List(Of String) From {
            StepClosed("admin-probe", "client->server"),
            StepJsonFrame("admin-tls-required", "client->server", K.AuthJson(K.SecretPassword)),
            StepJsonFrame("admin-tls-required", "server->client", K.RefusedJson("tls-required")),
            StepClosed("admin-tls-required", "server->client"),
            StepJsonFrame("admin-sliding-and-silence", "client->server", K.AuthJson(K.SecretPassword)),
            StepJsonFrame("admin-sliding-and-silence", "server->client", K.AuthOkJson(tok, 900)),
            StepJsonFrame("admin-sliding-and-silence", "client->server", K.RequestJson(tok, 1, ExchangeAdminWire.OpStatus)),
            StepJsonFrame("admin-sliding-and-silence", "server->client", K.ReplyJson(1, "{""accounts"":1}")),
            StepSilence("admin-sliding-and-silence", 250),
            StepJsonFrame("admin-sliding-and-silence", "client->server", K.RequestJson(tok, 2, ExchangeAdminWire.OpStatus)),
            StepJsonFrame("admin-sliding-and-silence", "server->client", K.RefusedJson("bad-credentials")),
            StepClosed("admin-sliding-and-silence", "server->client"),
            StepJsonFrame("admin-silent-signin", "client->server", K.AuthJson(K.SecretPassword)),
            StepSilence("admin-silent-signin", 20000),
            StepClosed("admin-silent-signin", "client->server"),
            StepJsonFrame("admin-client-close", "client->server", K.AuthJson(K.SecretPassword)),
            StepJsonFrame("admin-client-close", "server->client", K.AuthOkJson(tok, 900)),
            StepClosed("admin-client-close", "client->server")
        }

        ' All ten REMOTE-ADMIN reply codes (plus both uncarried and unknown op for bad-request).
        steps.Add(StepJsonFrame("admin-reply-codes", "client->server", K.AuthJson(K.SecretPassword)))
        steps.Add(StepJsonFrame("admin-reply-codes", "server->client", K.AuthOkJson(tok, 900)))
        Dim codeOps As Tuple(Of Long, String, String)() = {
            Tuple.Create(1L, "host.settings", "bad-request"),
            Tuple.Create(2L, "no.such.op", "bad-request"),
            Tuple.Create(3L, ExchangeAdminWire.OpDeviceList, "no-account"),
            Tuple.Create(4L, ExchangeAdminWire.OpAccountAdd, "exists"),
            Tuple.Create(5L, ExchangeAdminWire.OpAccountAdd, "bad-login"),
            Tuple.Create(6L, ExchangeAdminWire.OpAccountAdd, "weak-password"),
            Tuple.Create(7L, ExchangeAdminWire.OpAccountKind, "bad-kind"),
            Tuple.Create(8L, ExchangeAdminWire.OpAccountLimits, "bad-limit"),
            Tuple.Create(9L, ExchangeAdminWire.OpDevicePairingCode, "capacity"),
            Tuple.Create(10L, ExchangeAdminWire.OpDeviceRevoke, "not-found"),
            Tuple.Create(11L, ExchangeAdminWire.OpPolicySet, "internal")}
        For Each item As Tuple(Of Long, String, String) In codeOps
            steps.Add(StepJsonFrame("admin-reply-codes", "client->server", K.RequestJson(tok, item.Item1, item.Item2)))
            steps.Add(StepJsonFrame("admin-reply-codes", "server->client", K.FailedJson(item.Item1, item.Item3)))
        Next
        steps.Add(StepJsonFrame("admin-reply-codes", "client->server", K.ByeJson))
        steps.Add(StepClosed("admin-reply-codes", "server->client"))

        Return "{""contract"":""DEVICE-EXCHANGE"",""contractVersion"":""1.12"",""transcripts"":[{""name"":""admin-ey"",""description"":""EY replay fixture"",""streams"":[" &
               "{""id"":""admin-probe"",""transport"":""tls"",""purpose"":""probe""}," &
               "{""id"":""admin-tls-required"",""transport"":""plain"",""purpose"":""tls-required""}," &
               "{""id"":""admin-sliding-and-silence"",""transport"":""tls"",""purpose"":""sliding and silence""}," &
               "{""id"":""admin-silent-signin"",""transport"":""tls"",""purpose"":""silent sign-in""}," &
               "{""id"":""admin-client-close"",""transport"":""tls"",""purpose"":""client close""}," &
               "{""id"":""admin-reply-codes"",""transport"":""tls"",""purpose"":""all ten reply codes""}" &
               "],""steps"":[" & String.Join(",", steps) & "]}]}"
    End Function

    <Fact>
    Public Sub Parser_recognizes_client_close_and_server_silence_steps_and_marks_unknown_steps()
        Dim doc As ExchangeTranscriptFile = ExchangeTranscriptFile.ParseAdminDocument(Encoding.UTF8.GetBytes(BuildEyDocumentJson()))
        Dim tr As ExchangeTranscript = doc.Transcript("admin-ey")

        Dim probe As ExchangeTranscriptStream = tr.StreamNamed("admin-probe")
        Assert.Equal("Q", probe.Shape())
        Assert.Equal(ExchangeStepKind.ClientClose, probe.Steps(0).Kind)
        Assert.False(probe.HasUnknownSteps())

        Dim sliding As ExchangeTranscriptStream = tr.StreamNamed("admin-sliding-and-silence")
        Assert.Contains(sliding.Steps, Function(s) s.Kind = ExchangeStepKind.ServerSilence AndAlso s.SilenceMs = 250)
        Assert.Equal("CSCSWCSX", sliding.Shape())

        ' Item EY: a transcript containing an unknown step kind is never silently passed.
        Dim unknownDocJson As String = "{""transcripts"":[{""name"":""admin-future"",""streams"":[{""id"":""s1"",""transport"":""tls"",""purpose"":""future""}]," &
                                       """steps"":[{""stream"":""s1"",""direction"":""server->client"",""futureMagic"":true}]}]}"
        Dim unknownDoc As ExchangeTranscriptFile = ExchangeTranscriptFile.ParseAdminDocument(Encoding.UTF8.GetBytes(unknownDocJson))
        Dim futureStream As ExchangeTranscriptStream = unknownDoc.Transcript("admin-future").StreamNamed("s1")
        Assert.True(futureStream.HasUnknownSteps())
        Assert.Equal("?", futureStream.Shape())
        Dim ex As NotSupportedException = Assert.Throws(Of NotSupportedException)(Function() futureStream.LockStep())
        Assert.Contains("COULD NOT VERIFY", ex.Message)
    End Sub

    <Fact>
    Public Sub Client_close_step_requires_client_disposal_and_fails_verify_when_left_open()
        Dim doc As ExchangeTranscriptFile = ExchangeTranscriptFile.ParseAdminDocument(Encoding.UTF8.GetBytes(BuildEyDocumentJson()))
        Dim probeStream As ExchangeTranscriptStream = doc.Transcript("admin-ey").StreamNamed("admin-probe")

        Dim unclosed As LockStepStream = probeStream.LockStep()
        Assert.Equal(1, unclosed.Unconsumed().Count)
        Assert.Equal(ExchangeStepKind.ClientClose, unclosed.Unconsumed()(0).Kind)
        unclosed.Dispose()
        Assert.True(unclosed.ClientClosed)
        unclosed.Verify()
    End Sub

    <Fact>
    Public Async Function Replay_admin_tls_required_maps_to_Refused_TlsRequired() As Task
        Dim doc As ExchangeTranscriptFile = ExchangeTranscriptFile.ParseAdminDocument(Encoding.UTF8.GetBytes(BuildEyDocumentJson()))
        Dim stream As ExchangeTranscriptStream = doc.Transcript("admin-ey").StreamNamed("admin-tls-required")
        Using lock As LockStepStream = stream.LockStep()
            Using rig As New ExchangeAdminRig()
                rig.Plain(lock)
                Dim signIn As ExchangeRemoteAdminSignIn = Await K.Within(rig.SignInAsync(K.Password()), "tls-required sign-in")
                Assert.Equal(ExchangeRemoteAdminSignInKind.Refused, signIn.Kind)
                Assert.Equal(ExchangeRefusal.TlsRequired, signIn.Refusal)
                Assert.False(rig.Session.IsLive)
                Assert.True(lock.ClientClosed)
                lock.Verify()
                rig.Scripted.Verify()
            End Using
        End Using
    End Function

    <Fact>
    Public Async Function Replay_admin_sliding_and_silence_handles_server_silence_then_lapse() As Task
        Dim doc As ExchangeTranscriptFile = ExchangeTranscriptFile.ParseAdminDocument(Encoding.UTF8.GetBytes(BuildEyDocumentJson()))
        Dim stream As ExchangeTranscriptStream = doc.Transcript("admin-ey").StreamNamed("admin-sliding-and-silence")
        Using lock As LockStepStream = stream.LockStep()
            Using rig As New ExchangeAdminRig()
                rig.Plain(lock)
                Dim signIn As ExchangeRemoteAdminSignIn = Await K.Within(rig.SignInAsync(K.Password()), "sliding sign-in")
                Assert.Equal(ExchangeRemoteAdminSignInKind.SignedIn, signIn.Kind)

                Using first As ExchangeRemoteAdminOutcome = Await rig.CallOpAsync(ExchangeAdminWire.OpStatus, K.StatusMembers)
                    Assert.Equal(ExchangeRemoteAdminOutcomeKind.Done, first.Kind)
                    Assert.True(first.HasData)
                End Using

                ' After the server-silence step, the next request receives refused{bad-credentials} -> Lapsed.
                Using lapsed As ExchangeRemoteAdminOutcome = Await rig.CallOpAsync(ExchangeAdminWire.OpStatus, K.StatusMembers)
                    Assert.Equal(ExchangeRemoteAdminOutcomeKind.Lapsed, lapsed.Kind)
                    Assert.Equal("refused-bad-credentials", lapsed.Detail)
                End Using
                Assert.False(rig.Session.IsLive)
                Assert.True(lock.ClientClosed)
                lock.Verify()
                rig.Scripted.Verify()
            End Using
        End Using
    End Function

    <Fact>
    Public Async Function Replay_admin_silent_signin_waits_for_sign_in_bound_then_closes_cleanly() As Task
        Dim doc As ExchangeTranscriptFile = ExchangeTranscriptFile.ParseAdminDocument(Encoding.UTF8.GetBytes(BuildEyDocumentJson()))
        Dim stream As ExchangeTranscriptStream = doc.Transcript("admin-ey").StreamNamed("admin-silent-signin")
        Using lock As LockStepStream = stream.LockStep()
            Using rig As New ExchangeAdminRig()
                rig.Plain(lock)
                Dim signInTask As Task(Of ExchangeRemoteAdminSignIn) = rig.SignInAsync(K.Password())
                Await K.UntilAsync(Function() rig.Time.PendingCount(ExchangeRemoteAdminSession.SignInBound) > 0, "sign-in bound armed")
                Assert.Equal(1, rig.Time.Fire(ExchangeRemoteAdminSession.SignInBound))
                Dim signIn As ExchangeRemoteAdminSignIn = Await K.Within(signInTask, "silent sign-in timeout")
                Assert.Equal(ExchangeRemoteAdminSignInKind.Unreachable, signIn.Kind)
                Assert.Equal(ExchangeRemoteAdminUnreachableReason.Timeout, signIn.Reason)
                Assert.False(rig.Session.IsLive)
                Assert.True(lock.ClientClosed)
                lock.Verify()
                rig.Scripted.Verify()
            End Using
        End Using
    End Function

    <Fact>
    Public Async Function Replay_admin_client_close_after_auth_satisfies_client_close_step_on_dispose() As Task
        Dim doc As ExchangeTranscriptFile = ExchangeTranscriptFile.ParseAdminDocument(Encoding.UTF8.GetBytes(BuildEyDocumentJson()))
        Dim stream As ExchangeTranscriptStream = doc.Transcript("admin-ey").StreamNamed("admin-client-close")
        Using lock As LockStepStream = stream.LockStep()
            Using rig As New ExchangeAdminRig()
                rig.Plain(lock)
                Dim signIn As ExchangeRemoteAdminSignIn = Await K.Within(rig.SignInAsync(K.Password()), "client-close sign-in")
                Assert.Equal(ExchangeRemoteAdminSignInKind.SignedIn, signIn.Kind)
                Assert.True(rig.Session.IsLive)
                rig.Session.Dispose()
                Assert.False(rig.Session.IsLive)
                Assert.True(lock.ClientClosed)
                lock.Verify()
                rig.Scripted.Verify()
            End Using
        End Using
    End Function

    <Fact>
    Public Async Function Replay_admin_reply_codes_covers_all_ten_contract_codes_without_leaking_error_text() As Task
        Dim doc As ExchangeTranscriptFile = ExchangeTranscriptFile.ParseAdminDocument(Encoding.UTF8.GetBytes(BuildEyDocumentJson()))
        Dim stream As ExchangeTranscriptStream = doc.Transcript("admin-ey").StreamNamed("admin-reply-codes")
        Dim seenCodes As New HashSet(Of String)(StringComparer.Ordinal)

        Dim allSteps As List(Of ExchangeTranscriptStep) = stream.Replayable()
        Dim carriedSteps As New List(Of ExchangeTranscriptStep)()
        Dim nextReqId As Long = 1
        Dim iStep As Integer = 0
        While iStep < allSteps.Count
            If allSteps(iStep).Kind = ExchangeStepKind.ClientFrame AndAlso allSteps(iStep).FrameType() = "admin-request" Then
                Dim reqOp As String
                Using reqDoc As JsonDocument = JsonDocument.Parse(allSteps(iStep).Json)
                    reqOp = reqDoc.RootElement.GetProperty("op").GetString()
                End Using
                If Not ExchangeAdminWire.IsCarried(reqOp) Then
                    Dim uncarriedOp As String = reqOp
                    Using rig As New ExchangeAdminRig()
                        Await Assert.ThrowsAsync(Of ArgumentException)(
                            Function() rig.CallOpAsync(uncarriedOp, Function(tok As String, id As Long) New ExchangeEnvelope(ExchangeAdminWire.TypeRequest).SetNumber("id", id).SetText("token", tok).SetText("op", uncarriedOp)))
                    End Using
                    Dim replyEnv As ExchangeEnvelope = ExchangeEnvelopeCodec.Decode(Encoding.UTF8.GetBytes(allSteps(iStep + 1).Json))
                    Dim parsedReply As ExchangeAdminWireReply = ExchangeAdminWire.ReadReply(replyEnv, Nothing)
                    Assert.Equal(ExchangeAdminWireReplyKind.Failed, parsedReply.Kind)
                    Assert.DoesNotContain("free text", parsedReply.Detail)
                    seenCodes.Add(parsedReply.Code)
                    iStep += 2
                    Continue While
                End If
                Dim renumberedReq As String = System.Text.RegularExpressions.Regex.Replace(allSteps(iStep).Json, """id"":\d+", """id"":" & nextReqId.ToString(CultureInfo.InvariantCulture))
                Dim renumberedRep As String = System.Text.RegularExpressions.Regex.Replace(allSteps(iStep + 1).Json, """id"":\d+", """id"":" & nextReqId.ToString(CultureInfo.InvariantCulture))
                carriedSteps.Add(New ExchangeTranscriptStep(stream.Name, allSteps(iStep).Number, allSteps(iStep).Kind, allSteps(iStep).Direction, renumberedReq, Tx.FrameOf(renumberedReq), allSteps(iStep).Note))
                carriedSteps.Add(New ExchangeTranscriptStep(stream.Name, allSteps(iStep + 1).Number, allSteps(iStep + 1).Kind, allSteps(iStep + 1).Direction, renumberedRep, Tx.FrameOf(renumberedRep), allSteps(iStep + 1).Note))
                nextReqId += 1
                iStep += 2
                Continue While
            End If
            carriedSteps.Add(allSteps(iStep))
            iStep += 1
        End While
        Dim carriedStream As New ExchangeTranscriptStream(stream.Name, stream.Transport, stream.Purpose, carriedSteps)

        Using lock As LockStepStream = carriedStream.LockStep()
            Using rig As New ExchangeAdminRig()
                rig.Plain(lock)
                Dim signIn As ExchangeRemoteAdminSignIn = Await K.Within(rig.SignInAsync(K.Password()), "reply-codes sign-in")
                Assert.Equal(ExchangeRemoteAdminSignInKind.SignedIn, signIn.Kind)

                Dim steps As List(Of ExchangeTranscriptStep) = carriedStream.Replayable()
                For i As Integer = 0 To steps.Count - 1
                    If steps(i).Kind <> ExchangeStepKind.ClientFrame OrElse steps(i).FrameType() <> "admin-request" Then Continue For
                    Dim opName As String
                    Dim wantCode As String
                    Using reqDoc As JsonDocument = JsonDocument.Parse(steps(i).Json)
                        opName = reqDoc.RootElement.GetProperty("op").GetString()
                    End Using
                    Using repDoc As JsonDocument = JsonDocument.Parse(steps(i + 1).Json)
                        Assert.False(repDoc.RootElement.GetProperty("ok").GetBoolean())
                        wantCode = repDoc.RootElement.GetProperty("code").GetString()
                    End Using
                    Dim capturedOp As String = opName
                    Dim builder As Func(Of String, Long, ExchangeEnvelope) =
                        Function(tok As String, id As Long) New ExchangeEnvelope(ExchangeAdminWire.TypeRequest).SetNumber("id", id).SetText("token", tok).SetText("op", capturedOp)
                    Using outcome As ExchangeRemoteAdminOutcome = Await rig.CallOpAsync(capturedOp, builder)
                        Assert.Equal(ExchangeRemoteAdminOutcomeKind.Failed, outcome.Kind)
                        Assert.Equal(wantCode, outcome.Code)
                        Assert.DoesNotContain("free text", outcome.Detail)
                        seenCodes.Add(outcome.Code)
                    End Using
                Next

                Await K.WithinTask(rig.Session.EndAsync(), "reply-codes end")
                Assert.True(lock.ClientClosed)
                lock.Verify()
                rig.Scripted.Verify()
            End Using
        End Using

        For Each code As String In AllTenReplyCodes
            Assert.Contains(code, seenCodes)
        Next
    End Function

    <AdminEyCorpusFact>
    Public Async Function Generated_admin_ey_corpus_parses_and_replays_live_streams_with_zero_unknown_steps() As Task
        Dim path As String = AdminEyCorpusFactAttribute.LocatePath()
        Assert.NotNull(path)
        Dim doc As ExchangeTranscriptFile = ExchangeTranscriptFile.ParseAdminDocument(File.ReadAllBytes(path))
        Dim tr As ExchangeTranscript = doc.Transcript("admin-ey")
        For Each name As String In New String() {
            "admin-probe", "admin-oversize", "admin-tls-required",
            "admin-sliding-and-silence", "admin-lapse-on-bye",
            "admin-client-close", "admin-reply-codes"}
            Dim s As ExchangeTranscriptStream = tr.StreamNamed(name)
            Assert.False(s.HasUnknownSteps(), "stream " & name & " contained an unknown step kind")
        Next
        Assert.Contains(tr.StreamNamed("admin-probe").Steps, Function(s) s.Kind = ExchangeStepKind.ClientClose)
        Assert.Contains(tr.StreamNamed("admin-client-close").Steps, Function(s) s.Kind = ExchangeStepKind.ClientClose)
        Assert.Contains(tr.StreamNamed("admin-sliding-and-silence").Steps, Function(s) s.Kind = ExchangeStepKind.ServerSilence AndAlso s.SilenceMs > 0)

        ' Live client replay of generated admin-tls-required and admin-client-close streams.
        Dim tlsStream As ExchangeTranscriptStream = tr.StreamNamed("admin-tls-required")
        Dim tlsPassword As Char()
        Using pwDoc As JsonDocument = JsonDocument.Parse(tlsStream.ClientSteps()(0).Json)
            tlsPassword = pwDoc.RootElement.GetProperty("password").GetString().ToCharArray()
        End Using
        Using lock As LockStepStream = tlsStream.LockStep()
            Using rig As New ExchangeAdminRig()
                rig.Plain(lock)
                Dim signIn As ExchangeRemoteAdminSignIn = Await K.Within(rig.SignInAsync(tlsPassword), "generated admin-tls-required")
                Assert.Equal(ExchangeRemoteAdminSignInKind.Refused, signIn.Kind)
                Assert.Equal(ExchangeRefusal.TlsRequired, signIn.Refusal)
                lock.Verify()
                rig.Scripted.Verify()
            End Using
        End Using

        Dim closeStream As ExchangeTranscriptStream = tr.StreamNamed("admin-client-close")
        Dim closePassword As Char()
        Using pwDoc As JsonDocument = JsonDocument.Parse(closeStream.ClientSteps()(0).Json)
            closePassword = pwDoc.RootElement.GetProperty("password").GetString().ToCharArray()
        End Using
        Using lock As LockStepStream = closeStream.LockStep()
            Using rig As New ExchangeAdminRig()
                rig.Plain(lock)
                Dim signIn As ExchangeRemoteAdminSignIn = Await K.Within(rig.SignInAsync(closePassword), "generated admin-client-close")
                Assert.Equal(ExchangeRemoteAdminSignInKind.SignedIn, signIn.Kind)
                rig.Session.Dispose()
                lock.Verify()
                rig.Scripted.Verify()
            End Using
        End Using
    End Function

End Class
#End If
