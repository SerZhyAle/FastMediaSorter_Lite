#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Reflection
Imports System.Threading
Imports System.Threading.Tasks
Imports Xunit

Namespace Companion.Tests

    ''' <summary>FMSWIN-0968: a host outside this repository reaches both sides of the remote schedule.</summary>
    Public Class ScheduledRemotePublicSeamTests

        <Fact>
        Public Sub HostPath_TypesArePublic()
            For Each t As Type In New Type() {
                GetType(ScheduledRemoteDispatcher), GetType(ScheduledRemoteRing), GetType(ScheduledRemoteConsentRequest),
                GetType(IScheduledRemoteConsentPrompt), GetType(ScheduledRemotePlace), GetType(ScheduledRemoteDevice),
                GetType(ScheduledRemoteSendResult), GetType(IScheduledRemotePayloadSender), GetType(ScheduledRemoteSchedule)}
                Assert.True(t.IsPublic, t.Name)
            Next
            Assert.NotNull(GetType(ScheduledKitSession).GetMethod("CreateRemoteDispatcher", BindingFlags.Public Or BindingFlags.Instance))
            Assert.NotNull(GetType(ScheduledRemoteDispatcher).GetMethod("AnswerAsync", BindingFlags.Public Or BindingFlags.Instance))
            Assert.NotNull(GetType(ScheduledRemoteDispatcher).GetProperty("PlacesSource", BindingFlags.Public Or BindingFlags.Instance))
            Assert.NotNull(GetType(ScheduledRemoteDispatcher).GetProperty("ConsentPrompt", BindingFlags.Public Or BindingFlags.Instance))
            Assert.NotNull(GetType(ScheduledRemoteSchedule).GetMethod("OpenAsync", BindingFlags.Public Or BindingFlags.Static))
        End Sub

        <Fact>
        Public Async Function Dispatcher_PlacesFromHostAndRingRepeats() As Task
            Dim d As New ScheduledRemoteDispatcher(Nothing, "own-1", True) With {
                .PlacesSource = Function() New ScheduledRemotePlace() {New ScheduledRemotePlace("r1", "Photos", True)}}
            Dim answer As String = Await d.AnswerAsync("peer-1", "Peer", "req-1", "{""v"":1,""verb"":""places""}")
            Assert.Contains("""resourceId"":""r1""", answer)
            Assert.Contains("""readOnly"":true", answer)
            Dim again As String = Await d.AnswerAsync("peer-1", "Peer", "req-1", "{}")
            Assert.Equal(answer, again)
        End Function

        Private NotInheritable Class FakeSender
            Implements IScheduledRemotePayloadSender
            Public LastPayload As String
            Public Reply As ScheduledRemoteSendResult
            Public Function SendAsync(targetDeviceId As String, requestId As String, clearPayloadJson As String,
                                      ct As CancellationToken) As Task(Of ScheduledRemoteSendResult) Implements IScheduledRemotePayloadSender.SendAsync
                LastPayload = clearPayloadJson
                Return Task.FromResult(Reply)
            End Function
        End Class

        <Fact>
        Public Async Function Bridge_ReasonMapsToFailure() As Task
            Dim sender As New FakeSender With {.Reply = ScheduledRemoteSendResult.Failed("key-changed")}
            Dim bridge As New ScheduledRemotePayloadBridge(sender)
            Dim reply = Await bridge.SendScheduleListAsync("dev-2", CancellationToken.None)
            Assert.False(reply.Succeeded)
            Assert.Equal(RemoteScheduleReplyKind.TargetKeyChanged, reply.Kind)
            Assert.Equal(RemoteSchedulePayload.BuildList(), sender.LastPayload)
        End Function

        <Fact>
        Public Async Function Bridge_AnswerFromDispatcherParses() As Task
            Dim d As New ScheduledRemoteDispatcher(Nothing, "dev-2", True) With {
                .PlacesSource = Function() New ScheduledRemotePlace() {New ScheduledRemotePlace("r1", "Photos", False)}}
            Dim sender As New FakeSender()
            Dim bridge As New ScheduledRemotePayloadBridge(sender)
            sender.Reply = ScheduledRemoteSendResult.Answer(Await d.AnswerAsync("dev-1", "", "x", RemoteSchedulePayload.BuildPlaces()))
            Dim reply = Await bridge.SendSchedulePlacesAsync("dev-2", CancellationToken.None)
            Assert.True(reply.Succeeded)
            Assert.Single(reply.Places)
        End Function

    End Class

End Namespace
#End If
