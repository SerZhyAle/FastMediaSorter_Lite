#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports FastMediaSorterCompanion
Imports Xunit

Namespace Companion.Tests

    ''' <summary>The cause of a halted operation or an unfinished run on the wire and on screen
    ''' (DEVICE-EXCHANGE 1.50 item JJ, FMSWIN-1440).</summary>
    Public Class ScheduledRemoteReasonTests

        <Theory>
        <InlineData("source-unreachable|D:\private", "source-unreachable")>
        <InlineData("source-offline|nas", "source-unreachable")>
        <InlineData("source-denied|D:\private", "source-denied")>
        <InlineData("destination-drive-unavailable|E:\", "destination-unreachable")>
        <InlineData("destination-denied", "destination-denied")>
        <InlineData("source-pin-locked|nas", "pin-required")>
        <InlineData("destination-no-credential|nas", "permission-required")>
        <InlineData("source-signed-out", "permission-required")>
        <InlineData("destination-drive-full|E:\", "disk-full")>
        <InlineData("resource-removed", "resource-removed")>
        <InlineData("issue-name|D:\private", "invalid-definition")>
        <InlineData("some-new-code|D:\private", "")>
        <InlineData("", "")>
        Public Sub RecordedDetail_BecomesAWireToken_WithoutItsArgument(detail As String, expected As String)
            Assert.Equal(expected, ScheduledRemoteDispatcher.ReasonToken(detail))
        End Sub

        <Fact>
        Public Sub HistoryAnswer_KeepsKnownReason_AndDropsUnknownOne()
            Dim json As String = "{""v"":1,""outcome"":""ok"",""runs"":[" &
                                 "{""outcome"":""failed"",""reason"":""disk-full""}," &
                                 "{""outcome"":""failed"",""reason"":""meteor-strike""}," &
                                 "{""outcome"":""ok""}]}"
            Dim reply As RemoteScheduleReply = Nothing

            Assert.True(RemoteSchedulePayload.TryParseAnswer("history", json, "dev", "req", reply))

            Assert.Equal("disk-full", reply.Runs(0).Reason)
            Assert.Equal(String.Empty, reply.Runs(1).Reason)
            Assert.Equal(String.Empty, reply.Runs(2).Reason)
        End Sub

        <Fact>
        Public Sub ListAnswer_ReadsHaltReason_AndAnOlderPeerHasNone()
            Dim json As String = "{""v"":1,""outcome"":""ok"",""operations"":[" &
                                 "{""operationId"":""a"",""state"":{""halt"":""stopped"",""haltReason"":""pin-required""}}," &
                                 "{""operationId"":""b"",""state"":{""halt"":""stopped""}}]}"
            Dim reply As RemoteScheduleReply = Nothing

            Assert.True(RemoteSchedulePayload.TryParseAnswer("list", json, "dev", "req", reply))

            Assert.Equal("pin-required", reply.Operations(0).State.HaltReason)
            Assert.Equal(String.Empty, reply.Operations(1).State.HaltReason)
        End Sub

        <Fact>
        Public Sub EveryToken_HasASentence_AndAnUnknownOneHasNone()
            For Each token As String In New String() {
                "source-missing", "source-unreachable", "source-denied", "destination-missing",
                "destination-unreachable", "destination-denied", "resource-removed", "pin-required",
                "permission-required", "disk-full", "invalid-definition"}
                Assert.NotEqual(String.Empty, ScheduledRemoteText.DescribeReason(token))
            Next
            Assert.Equal(String.Empty, ScheduledRemoteText.DescribeReason("meteor-strike"))
        End Sub

        <Fact>
        Public Sub HaltedState_WithAnUnknownToken_ReadsAsStoppedWithoutShowingIt()
            Dim unknown As New RemoteScheduleState With {.Halt = "stopped", .HaltReason = "meteor-strike"}
            Dim bare As New RemoteScheduleState With {.Halt = "stopped"}

            Assert.Equal(ScheduledRemoteText.DescribeLastRun(bare), ScheduledRemoteText.DescribeLastRun(unknown))
            Assert.DoesNotContain("meteor-strike", ScheduledRemoteText.DescribeLastRun(unknown))
        End Sub

    End Class
End Namespace
#End If
