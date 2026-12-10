#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Text
Imports Xunit

''' <summary>FMSWIN-0373 P3: the clear payloads of REMOTE-CONTROL 0.6 rule 5 and the status and exit pairs of rule 13.</summary>
Public Class RemoteControlPayloadTests

    <Fact>
    Public Sub ARequest_WithEveryMember_IsParsed_WithItsValuesKeptAsJsonText()
        Dim outcome As RemoteControlParseOutcome = RemoteControlRequestParser.Parse("{""v"":1,""verb"":""go"",""args"":{""target"":""a b"",""n"":3},""issuedAt"":""2026-11-20T12:00:00Z"",""ttlSeconds"":30}")
        Assert.True(outcome.IsOk)
        Assert.Equal("go", outcome.Request.Verb)
        Assert.Equal(30, outcome.Request.TtlSeconds)
        Assert.Equal(RemoteControlTestKit.Now0, outcome.Request.IssuedAt)
        Assert.Equal(New String() {"target", "n"}, outcome.Request.ArgNames)
        Assert.Equal("""a b""", outcome.Request.Args(0).RawJson)
        Assert.Equal("3", outcome.Request.Args(1).RawJson)
    End Sub

    <Fact>
    Public Sub TtlDefaultsTo120_AndArgsMayBeLeftOut()
        Dim outcome As RemoteControlParseOutcome = RemoteControlRequestParser.Parse("{""v"":1,""verb"":""status"",""issuedAt"":""2026-11-20T12:00:00.5Z""}")
        Assert.True(outcome.IsOk)
        Assert.Equal(120, outcome.Request.TtlSeconds)
        Assert.Empty(outcome.Request.Args)
        Assert.Equal(RemoteControlTestKit.Now0.AddMilliseconds(500), outcome.Request.IssuedAt)
    End Sub

    <Fact>
    Public Sub AVersionAboveOne_IsSchema_AndBelowOneIsBadArgument()
        Dim above As RemoteControlParseOutcome = RemoteControlRequestParser.Parse("{""v"":2,""verb"":""status"",""issuedAt"":""2026-11-20T12:00:00Z"",""future"":true}")
        Assert.False(above.IsOk)
        Assert.Same(RemoteControlRefusal.Schema, above.Refusal)
        Assert.Equal(RemoteControlStatus.Refused, above.Refusal.Status)
        Assert.Equal(2, above.Refusal.ExitCode)
        Assert.Same(RemoteControlRefusal.BadArgument, RemoteControlRequestParser.Parse("{""v"":0,""verb"":""status"",""issuedAt"":""2026-11-20T12:00:00Z""}").Refusal)
        Assert.Same(RemoteControlRefusal.BadArgument, RemoteControlRequestParser.Parse("{""verb"":""status"",""issuedAt"":""2026-11-20T12:00:00Z""}").Refusal)
        Assert.Same(RemoteControlRefusal.BadArgument, RemoteControlRequestParser.Parse("{""v"":""1"",""verb"":""status"",""issuedAt"":""2026-11-20T12:00:00Z""}").Refusal)
    End Sub

    <Theory>
    <InlineData("not json")>
    <InlineData("[]")>
    <InlineData("{}")>
    <InlineData("{""v"":1,""issuedAt"":""2026-11-20T12:00:00Z""}")>
    <InlineData("{""v"":1,""verb"":"""",""issuedAt"":""2026-11-20T12:00:00Z""}")>
    <InlineData("{""v"":1,""verb"":5,""issuedAt"":""2026-11-20T12:00:00Z""}")>
    <InlineData("{""v"":1,""verb"":""a\nb"",""issuedAt"":""2026-11-20T12:00:00Z""}")>
    <InlineData("{""v"":1,""verb"":""status""}")>
    <InlineData("{""v"":1,""verb"":""status"",""issuedAt"":""2026-11-20 12:00:00""}")>
    <InlineData("{""v"":1,""verb"":""status"",""issuedAt"":""2026-11-20T12:00:00+02:00""}")>
    <InlineData("{""v"":1,""verb"":""status"",""issuedAt"":""2026-11-20T12:00:00Z"",""ttlSeconds"":9}")>
    <InlineData("{""v"":1,""verb"":""status"",""issuedAt"":""2026-11-20T12:00:00Z"",""ttlSeconds"":601}")>
    <InlineData("{""v"":1,""verb"":""status"",""issuedAt"":""2026-11-20T12:00:00Z"",""ttlSeconds"":""60""}")>
    <InlineData("{""v"":1,""verb"":""status"",""issuedAt"":""2026-11-20T12:00:00Z"",""args"":[]}")>
    <InlineData("{""v"":1,""verb"":""status"",""issuedAt"":""2026-11-20T12:00:00Z"",""args"":{""a"":1,""a"":2}}")>
    <InlineData("{""v"":1,""verb"":""status"",""issuedAt"":""2026-11-20T12:00:00Z"",""verb"":""quit""}")>
    <InlineData("{""v"":1,""verb"":""status"",""issuedAt"":""2026-11-20T12:00:00Z"",""requestId"":""x""}")>
    Public Sub AMalformedRequest_IsBadArgument(json As String)
        Dim outcome As RemoteControlParseOutcome = RemoteControlRequestParser.Parse(json)
        Assert.False(outcome.IsOk)
        Assert.Same(RemoteControlRefusal.BadArgument, outcome.Refusal)
        Assert.Equal(10, outcome.Refusal.ExitCode)
    End Sub

    <Fact>
    Public Sub APayloadOver65536Bytes_IsTooLarge_AndExactlyThatSizeIsNot()
        Dim head As String = "{""v"":1,""verb"":""go"",""issuedAt"":""2026-11-20T12:00:00Z"",""args"":{""target"":"""
        Dim tail As String = """}}"
        Dim filler As String = New String("x"c, RemoteControlLimits.PayloadMaxBytes - Encoding.UTF8.GetByteCount(head & tail))
        Dim exact As String = head & filler & tail
        Assert.Equal(RemoteControlLimits.PayloadMaxBytes, Encoding.UTF8.GetByteCount(exact))
        Assert.True(RemoteControlRequestParser.Parse(exact).IsOk)
        Dim over As RemoteControlParseOutcome = RemoteControlRequestParser.Parse(head & filler & "x" & tail)
        Assert.Same(RemoteControlRefusal.TooLarge, over.Refusal)
        Assert.Equal(10, over.Refusal.ExitCode)
    End Sub

    <Theory>
    <InlineData("not-permitted", "refused", 12)>
    <InlineData("declined", "refused", 16)>
    <InlineData("expired", "refused", 2)>
    <InlineData("unknown-verb", "refused", 10)>
    <InlineData("bad-argument", "refused", 10)>
    <InlineData("too-large", "refused", 10)>
    <InlineData("schema", "refused", 2)>
    <InlineData("busy", "busy", 11)>
    <InlineData("power-cancelled", "refused", 16)>
    Public Sub EveryRefusal_CarriesTheStatusAndExitOfRule13(token As String, status As String, exitCode As Integer)
        Dim refusal As RemoteControlRefusal = RemoteControlRefusal.FromToken(token)
        Assert.NotNull(refusal)
        Assert.Equal(status, RemoteControlStatuses.Token(refusal.Status))
        Assert.Equal(exitCode, refusal.ExitCode)
        Dim json As String = RemoteControlAnswer.FromRefusal(refusal).ToClearJson()
        Assert.StartsWith("{""v"":1,""status"":""" & status & """,""exit"":" & exitCode.ToString(System.Globalization.CultureInfo.InvariantCulture) & ",""reason"":""" & token & """,""message"":""", json)
    End Sub

    <Fact>
    Public Sub TheClosedSetHasExactlyTheTargetsNineRefusals_AndNoneIsTheServersOrTheControllers()
        ' The 0.11 set (FMSWIN-0625, rule 22): the eight of 0.10 and `power-cancelled`, the pair of a person's decline.
        Assert.Equal(9, RemoteControlRefusal.All.Count)
        Assert.NotNull(RemoteControlRefusal.FromToken("power-cancelled"))
        Assert.Null(RemoteControlRefusal.FromToken("unavailable"))
        Assert.Null(RemoteControlRefusal.FromToken("unsupported"))
        Assert.Null(RemoteControlRefusal.FromToken("timeout"))
        Assert.Null(RemoteControlRefusal.FromToken("switch-off"))
    End Sub

    <Fact>
    Public Sub ADoneAnswer_HasNoReasonAndNoMessage_AndCarriesDataAsAnObject()
        Assert.Equal("{""v"":1,""status"":""done"",""exit"":0}", RemoteControlAnswer.Done().ToClearJson())
        Assert.Equal("{""v"":1,""status"":""done"",""exit"":0,""data"":{""sample"":""conformance""}}", RemoteControlAnswer.Done("{ ""sample"" : ""conformance"" }").ToClearJson())
        Assert.Equal("{""v"":1,""status"":""accepted"",""exit"":0}", RemoteControlAnswer.Accepted().ToClearJson())
        ' data that is not one JSON object is dropped, never written
        Assert.Equal("{""v"":1,""status"":""done"",""exit"":0}", RemoteControlAnswer.Done("[1,2]").ToClearJson())
        Assert.Equal("{""v"":1,""status"":""done"",""exit"":0}", RemoteControlAnswer.Done("not json").ToClearJson())
    End Sub

    <Fact>
    Public Sub TheRequestIdIsWrittenOnlyWhenTheCallerAsksForIt()
        Assert.Equal("{""v"":1,""requestId"":""req-1"",""status"":""done"",""exit"":0}", RemoteControlAnswer.Done().ToClearJson("req-1"))
        Assert.DoesNotContain("requestId", RemoteControlAnswer.Done().ToClearJson())
    End Sub

    <Fact>
    Public Sub AFailedAnswer_KeepsTheVerbsReasonAndExit()
        Assert.Equal("{""v"":1,""status"":""failed"",""exit"":15,""reason"":""target-missing"",""message"":""Gone.""}", RemoteControlAnswer.Failed("target-missing", "Gone.", 15).ToClearJson())
    End Sub

    <Fact>
    Public Sub AnAnswerOverTheBound_CutsDataAndSaysTruncated()
        Dim big As String = "{""text"":""" & New String("y"c, 70000) & """}"
        Dim json As String = RemoteControlAnswer.Done(big).ToClearJson()
        Assert.True(Encoding.UTF8.GetByteCount(json) <= RemoteControlLimits.PayloadMaxBytes)
        Assert.Equal("{""v"":1,""status"":""done"",""exit"":0,""truncated"":true}", json)
        Dim read As RemoteControlAnswer = Nothing
        Assert.True(RemoteControlAnswer.TryParse(json, read))
        Assert.True(read.Truncated)
        Assert.Null(read.DataJson)
    End Sub

    ''' <summary>0.12 rule 27 (FMSWIN-0630): a verb that cut its own data to the payload bound (`device exec`'s combined
    ''' output) carries the truncated member with its data.</summary>
    <Fact>
    Public Sub ADoneAnswer_MayCarryItsOwnTruncatedFlag_BesideItsData()
        Dim answer As RemoteControlAnswer = RemoteControlAnswer.Done("{""exit"":0,""output"":""ok""}", True)
        Dim json As String = answer.ToClearJson()
        Assert.Contains("""truncated"":true", json)
        Assert.Contains("""output"":""ok""", json)
        Dim read As RemoteControlAnswer = Nothing
        Assert.True(RemoteControlAnswer.TryParse(json, read))
        Assert.True(read.Truncated)
        Assert.NotNull(read.DataJson)
    End Sub

    <Fact>
    Public Sub AnAnswerRoundTripsThroughItsClearForm()
        Dim original As RemoteControlAnswer = RemoteControlAnswer.Create(RemoteControlStatus.Failed, 14, "io-error", "The drive did not answer.", "{""a"":1}")
        Dim read As RemoteControlAnswer = Nothing
        Assert.True(RemoteControlAnswer.TryParse(original.ToClearJson(), read))
        Assert.Equal(original.ToClearJson(), read.ToClearJson())
        Assert.False(RemoteControlAnswer.TryParse("{""v"":1,""status"":""bogus"",""exit"":0}", read))
        Assert.False(RemoteControlAnswer.TryParse("[]", read))
    End Sub

    <Fact>
    Public Sub TheRiskClassTokens_AreTheOnesOfAppCommandsRule13()
        Assert.Equal("safe", RemoteControlRisks.Token(RemoteControlRisk.Safe))
        Assert.Equal("reads-user-data", RemoteControlRisks.Token(RemoteControlRisk.ReadsUserData))
        Assert.Equal("writes-user-data", RemoteControlRisks.Token(RemoteControlRisk.WritesUserData))
        Assert.Equal("leaves-machine", RemoteControlRisks.Token(RemoteControlRisk.LeavesMachine))
        ' the fifth class of 0.11 rule 21, after leaves-machine
        Assert.Equal("device-power", RemoteControlRisks.Token(RemoteControlRisk.DevicePower))
        ' the sixth class of 0.12 rule 27 (FMSWIN-0630), after device-power
        Assert.Equal("runs-code", RemoteControlRisks.Token(RemoteControlRisk.RunsCode))
        Dim risk As RemoteControlRisk
        Assert.True(RemoteControlRisks.TryParse("writes-user-data", risk))
        Assert.Equal(RemoteControlRisk.WritesUserData, risk)
        Assert.True(RemoteControlRisks.TryParse("device-power", risk))
        Assert.Equal(RemoteControlRisk.DevicePower, risk)
        Assert.True(RemoteControlRisks.TryParse("runs-code", risk))
        Assert.Equal(RemoteControlRisk.RunsCode, risk)
        Assert.Equal(RemoteControlRisk.LeavesMachine, RemoteControlRisks.All(3))
        Assert.Equal(RemoteControlRisk.DevicePower, RemoteControlRisks.All(4))
        Assert.Equal(RemoteControlRisk.RunsCode, RemoteControlRisks.All(5))
        Assert.Equal(RemoteControlConsent.Ask, RemoteControlRisks.DefaultConsent(RemoteControlRisk.DevicePower))
        Assert.Equal(RemoteControlConsent.Ask, RemoteControlRisks.DefaultConsent(RemoteControlRisk.RunsCode))
        Assert.False(RemoteControlRisks.TryParse("Safe", risk))
    End Sub

    ''' <summary>0.12 rule 14 (FMSWIN-0630): the classes a controller asks its own person about before the request leaves -
    ''' the one place both programs' controller pages read (WINDOW.md C2's send-title). A `safe` or `reads-user-data` verb
    ''' sends at once; `runs-code` asks exactly as `writes-user-data`, `leaves-machine` and `device-power` do.</summary>
    <Fact>
    Public Sub TheAskBeforeSendSet_IsSafeAndReadsUserDataThatSendAtOnce_EveryOtherClassAsks()
        Assert.False(RemoteControlRisks.AsksBeforeSend(RemoteControlRisk.Safe))
        Assert.False(RemoteControlRisks.AsksBeforeSend(RemoteControlRisk.ReadsUserData))
        Assert.True(RemoteControlRisks.AsksBeforeSend(RemoteControlRisk.WritesUserData))
        Assert.True(RemoteControlRisks.AsksBeforeSend(RemoteControlRisk.LeavesMachine))
        Assert.True(RemoteControlRisks.AsksBeforeSend(RemoteControlRisk.DevicePower))
        Assert.True(RemoteControlRisks.AsksBeforeSend(RemoteControlRisk.RunsCode))
    End Sub

End Class
#End If
