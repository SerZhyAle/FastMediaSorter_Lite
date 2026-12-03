#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Text
Imports Xunit

' FMSWIN-0514: the consumer half of LIVE-BROADCAST 1.4 item S (the pending descriptor).
Public Class LivePendingTests

    Private Shared Function Read(json As String) As LiveBroadcastReadResult
        Return LiveBroadcastReader.ReadJsonBytes(Encoding.UTF8.GetBytes(json))
    End Function

    Private Const RelayOnly As String =
        "{""schemaVersion"":1,""url"":""https://relay.example.net/b/abc"",""mode"":""AUDIO_ONLY"",""isLive"":true," &
        """endpoints"":[{""transport"":""RELAY"",""url"":""https://relay.example.net/b/abc"",""mode"":""AUDIO_ONLY""}]"

    Private Const RelayAndTunnel As String =
        "{""schemaVersion"":1,""url"":""https://relay.example.net/b/abc"",""mode"":""AUDIO_ONLY"",""isLive"":true," &
        """endpoints"":[{""transport"":""RELAY"",""url"":""https://relay.example.net/b/abc"",""mode"":""AUDIO_ONLY""}," &
        "{""transport"":""TUNNEL"",""url"":""https://relay.example.net/t/abc"",""inner"":""http://192.0.2.1:8768/live.aac"",""mode"":""AUDIO_ONLY""}]"

    <Fact>
    Public Sub Pending_RelayOnly_Reads_Until()
        Dim r As LiveBroadcastReadResult = Read(RelayOnly & ",""pending"":{""until"":""2026-11-01T18:00:00Z""}}")
        Assert.Equal(LiveReadStatus.Ok, r.Status)
        Assert.True(r.Descriptor.IsPending)
        Assert.Equal(New DateTimeOffset(2026, 11, 1, 18, 0, 0, TimeSpan.Zero), r.Descriptor.PendingUntil.Value)
    End Sub

    <Fact>
    Public Sub Pending_RelayAndTunnel_Reads_Until()
        Dim r As LiveBroadcastReadResult = Read(RelayAndTunnel & ",""pending"":{""until"":""2026-11-01T18:00:00Z""}}")
        Assert.Equal(LiveReadStatus.Ok, r.Status)
        Assert.True(r.Descriptor.IsPending)
        Assert.True(r.Descriptor.PendingUntil.HasValue)
    End Sub

    <Fact>
    Public Sub No_Pending_Reads_As_Before()
        Dim r As LiveBroadcastReadResult = Read(RelayOnly & "}")
        Assert.Equal(LiveReadStatus.Ok, r.Status)
        Assert.False(r.Descriptor.IsPending)
        Assert.False(r.Descriptor.PendingUntil.HasValue)
    End Sub

    <Fact>
    Public Sub Pending_With_Malformed_Until_Is_Pending_Without_A_Deadline()
        Dim r As LiveBroadcastReadResult = Read(RelayOnly & ",""pending"":{""until"":""tomorrow-ish""}}")
        Assert.Equal(LiveReadStatus.Ok, r.Status)
        Assert.True(r.Descriptor.IsPending)
        Assert.False(r.Descriptor.PendingUntil.HasValue)
        Assert.False(LivePendingProbe.IsExpired(r.Descriptor.PendingUntil, DateTimeOffset.UtcNow))
    End Sub

    <Theory>
    <InlineData(404, CInt(LivePendingState.NotStarted))>
    <InlineData(503, CInt(LivePendingState.StartedNoUpload))>
    <InlineData(200, CInt(LivePendingState.Started))>
    <InlineData(401, CInt(LivePendingState.Started))>
    <InlineData(410, CInt(LivePendingState.Unknown))>
    <InlineData(500, CInt(LivePendingState.Unknown))>
    <InlineData(403, CInt(LivePendingState.Unknown))>
    <InlineData(0, CInt(LivePendingState.Unknown))>
    Public Sub Classify_Maps_The_Status_Line(status As Integer, expected As Integer)
        ' The state enum is Friend, so a public test signature carries its integer value (BC30909 otherwise).
        Assert.Equal(CType(expected, LivePendingState), LivePendingProbe.Classify(status))
    End Sub

    <Fact>
    Public Sub Probe_Runs_Only_While_Visible_And_Not_Oftener_Than_30_Seconds()
        Assert.False(LivePendingProbe.MayProbe(False, Nothing, 1000))
        Assert.True(LivePendingProbe.MayProbe(True, Nothing, 1000))
        Assert.False(LivePendingProbe.MayProbe(True, 1000L, 30999))
        Assert.True(LivePendingProbe.MayProbe(True, 1000L, 31000))
    End Sub

    <Fact>
    Public Sub Link_Expires_At_Until()
        Dim until As New DateTimeOffset(2026, 11, 1, 18, 0, 0, TimeSpan.Zero)
        Assert.False(LivePendingProbe.IsExpired(until, until.AddSeconds(-1)))
        Assert.True(LivePendingProbe.IsExpired(until, until))
    End Sub

    <Fact>
    Public Async Function Probe_Of_A_Non_Http_Address_Is_Unknown() As Threading.Tasks.Task
        Dim state As LivePendingState = Await LivePendingProbe.ProbeAsync("ftp://example.net/x", Threading.CancellationToken.None)
        Assert.Equal(LivePendingState.Unknown, state)
    End Function

End Class
#End If
