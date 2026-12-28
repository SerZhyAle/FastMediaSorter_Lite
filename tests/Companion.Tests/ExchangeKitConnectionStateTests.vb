Option Strict On

Imports System.Collections.Concurrent
Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks
Imports Microsoft.Win32
Imports Xunit

''' <summary>FMSWIN-1211: public read-only connection state and change event on ExchangeKitClient (DEVICE-EXCHANGE 1.41 item IK).</summary>
<Collection("Exchange device host")>
Public Class ExchangeKitConnectionStateTests
    Implements IDisposable

    Private ReadOnly _savedHost As IExchangeHost
    Private ReadOnly _regPath As String
    Private ReadOnly _secretsDir As String

    Public Sub New()
        _savedHost = ExchangeHost.Current
        Dim token As String = Guid.NewGuid().ToString("N")
        _regPath = "Software\SZA\FastMediaSorter_KitStateTest_" & token
        _secretsDir = Path.Combine(Path.GetTempPath(), "fmswin-1211-" & token)
        Directory.CreateDirectory(_secretsDir)
    End Sub

    Public Sub Dispose() Implements IDisposable.Dispose
        ExchangeHost.Current = _savedHost
        Try
            Registry.CurrentUser.DeleteSubKeyTree(_regPath, throwOnMissingSubKey:=False)
        Catch ex As Exception When TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is IOException OrElse TypeOf ex Is Security.SecurityException
        End Try
        Try
            If Directory.Exists(_secretsDir) Then Directory.Delete(_secretsDir, True)
        Catch ex As IOException
        End Try
    End Sub

    Private Function CreateClient() As ExchangeKitClient
        Return New ExchangeKitClient(New ExchangeKitHost With {
            .Product = "kit-state-test",
            .Roles = New String() {"resource-consumer"},
            .RegistryKeyPath = _regPath,
            .SecretsDirectory = _secretsDir
        })
    End Function

    <Fact>
    Public Sub GetConnectionState_is_dormant_for_missing_or_idle_entries()
        Dim client As ExchangeKitClient = CreateClient()

        Dim missing As ExchangeKitConnectionStatus = client.GetConnectionState("")
        Assert.Equal("", missing.EntryId)
        Assert.Equal(ExchangeKitConnectionState.NotConfigured, missing.State)
        Assert.Equal("", missing.ReasonCode)

        Dim idle As ExchangeKitConnectionStatus = client.GetConnectionState("entry-idle")
        Assert.Equal("entry-idle", idle.EntryId)
        Assert.Equal(ExchangeKitConnectionState.Stopped, idle.State)
        Assert.Equal("", idle.ReasonCode)
        Assert.Equal("Stopped", idle.ToString())
    End Sub

    <Fact>
    Public Sub Record_and_clear_deduplicate_and_emit_reason_only_changes()
        Dim client As ExchangeKitClient = CreateClient()
        Dim seen As New List(Of String)
        AddHandler client.ConnectionStateChanged, Sub(sender, e) seen.Add(e.Status.EntryId & "=" & e.Status.ToString())

        Dim replaced As New ExchangeAgentStateInfo(True, ExchangeAgentState.Reconnecting, Array.Empty(Of String)(), "dev1", "PC", "session-replaced")
        client.RecordConnectionState("e1", replaced)
        client.RecordConnectionState("e1", replaced) ' duplicate suppressed
        client.RecordConnectionState("e1", New ExchangeAgentStateInfo(True, ExchangeAgentState.Reconnecting, Array.Empty(Of String)(), "dev1", "PC", "lost"))
        client.ClearConnectionState("e1")
        client.ClearConnectionState("e1") ' already cleared

        Assert.Equal({
            "e1=Reconnecting:session-replaced",
            "e1=Reconnecting:lost",
            "e1=Stopped"
        }, seen.ToArray())
        Assert.Equal(ExchangeKitConnectionState.Stopped, client.GetConnectionState("e1").State)
        Assert.Equal("", client.GetConnectionState("e1").ReasonCode)
    End Sub

    <Fact>
    Public Async Function Client_observes_session_replaced_and_clears_when_session_closes() As Task
        Using acc As New ExchangeStubAccount()
            Dim client As ExchangeKitClient = CreateClient()
            Dim events As New ConcurrentQueue(Of ExchangeKitConnectionStatus)
            AddHandler client.ConnectionStateChanged, Sub(sender, e) events.Enqueue(e.Status)

            Dim signedIn As ExchangeKitSignInResult = Await client.SignInAsync(
                ExchangeKitSignInInput.FromText(acc.Address),
                ExchangeStubAccount.Login,
                ExchangeStubAccount.Password,
                "TEST-PC",
                confirmTrust:=Function(server, fp) String.Equals(fp, acc.Fingerprint, StringComparison.Ordinal))
            Assert.Equal(ExchangeKitSignInOutcome.Added, signedIn.Outcome)
            Dim entryId As String = signedIn.EntryId

            Using listener As ExchangeKitCommandListener = Await client.StartListeningAsync(entryId, New ExchangeKitListenerOptions(), 5000)
                Assert.True(Await ExchangeStubAccount.WaitUntilAsync(
                    Function() client.GetConnectionState(entryId).State = ExchangeKitConnectionState.Online, 10))
                Assert.Equal("", client.GetConnectionState(entryId).ReasonCode)

                Await acc.PushAsync(ExchangeMessages.Simple(ExchangeEnvelopeTypes.SessionReplaced))

                Assert.True(Await ExchangeStubAccount.WaitUntilAsync(
                    Function()
                        Dim st As ExchangeKitConnectionStatus = client.GetConnectionState(entryId)
                        Return st.State = ExchangeKitConnectionState.Reconnecting AndAlso
                               String.Equals(st.ReasonCode, "session-replaced", StringComparison.Ordinal)
                    End Function, 10))
                Assert.Contains(events.ToArray(), Function(st)
                                                      Return String.Equals(st.EntryId, entryId, StringComparison.Ordinal) AndAlso
                                                             st.State = ExchangeKitConnectionState.Reconnecting AndAlso
                                                             String.Equals(st.ReasonCode, "session-replaced", StringComparison.Ordinal)
                                                  End Function)
            End Using

            Assert.True(Await ExchangeStubAccount.WaitUntilAsync(
                Function()
                    Dim st As ExchangeKitConnectionStatus = client.GetConnectionState(entryId)
                    Return st.State = ExchangeKitConnectionState.Stopped AndAlso st.ReasonCode.Length = 0
                End Function, 10))
            Assert.Contains(events.ToArray(), Function(st)
                                                  Return String.Equals(st.EntryId, entryId, StringComparison.Ordinal) AndAlso
                                                         st.State = ExchangeKitConnectionState.Stopped AndAlso
                                                         st.ReasonCode.Length = 0
                                              End Function)
        End Using
    End Function

    <Fact>
    Public Async Function Session_replaced_clears_automatically_on_reconnect() As Task
        Using acc As New ExchangeStubAccount()
            Dim port As New ExchangeDeviceAgentTests.MemoryPort()
            Dim store As New ExchangeEntryStore(port, _secretsDir, New ExchangeDeviceAgentTests.XorCipher())
            Dim ports As New ExchangeConsumerPorts With {.Entries = store, .MachineName = Function() "OFFICE-PC", .ProductVersion = "26.12.24.1"}
            Dim joined As ExchangeConsumerEnrollResult = Await ExchangeConsumer.EnrollAsync(
                New ExchangeConsumerEnrollRequest With {
                    .Server = acc.Address,
                    .Login = ExchangeStubAccount.Login,
                    .Password = ExchangeStubAccount.Password,
                    .TrustedFingerprint = acc.Fingerprint,
                    .ServerName = "Test NAS"
                }, ports, CancellationToken.None)
            Assert.Equal(ExchangeConsumerEnrollOutcome.Enrolled, joined.Outcome)

            Dim events As New ConcurrentQueue(Of String)
            Dim session As New ExchangeEntrySession(joined.Entry, ports, Sub(options)
                                                                             options.SlowBackoff = Function(attempt) TimeSpan.FromMilliseconds(50)
                                                                             options.Backoff = Function(attempt) TimeSpan.FromMilliseconds(20)
                                                                         End Sub)
            AddHandler session.ConnectionStateChanged, Sub(sender, info) events.Enqueue(info.State.ToString() & ":" & info.LastReason)

            Using session.Lease()
                Assert.True(Await ExchangeStubAccount.WaitUntilAsync(
                    Function() events.Contains("Online:"), 10))

                Await acc.PushAsync(ExchangeMessages.Simple(ExchangeEnvelopeTypes.SessionReplaced))

                Assert.True(Await ExchangeStubAccount.WaitUntilAsync(
                    Function()
                        Dim snapshot As String() = events.ToArray()
                        Dim replacedAt As Integer = Array.IndexOf(snapshot, "Reconnecting:session-replaced")
                        If replacedAt < 0 Then Return False
                        For i As Integer = replacedAt + 1 To snapshot.Length - 1
                            If snapshot(i) = "Online:" Then Return True
                        Next
                        Return False
                    End Function, 10))
            End Using
            session.Dispose()
            Assert.True(Await ExchangeStubAccount.WaitUntilAsync(Function() events.Contains("Stopped:"), 10))
        End Using
    End Function

    <Fact>
    Public Async Function Terminal_state_survives_session_close_and_clears_on_sign_out() As Task
        Using acc As New ExchangeStubAccount()
            Dim client As ExchangeKitClient = CreateClient()
            Dim signedIn As ExchangeKitSignInResult = Await client.SignInAsync(
                ExchangeKitSignInInput.FromText(acc.Address),
                ExchangeStubAccount.Login,
                ExchangeStubAccount.Password,
                "TEST-PC",
                confirmTrust:=Function(server, fp) String.Equals(fp, acc.Fingerprint, StringComparison.Ordinal))
            Assert.Equal(ExchangeKitSignInOutcome.Added, signedIn.Outcome)
            Dim entryId As String = signedIn.EntryId

            acc.ChangePasswordFromElsewhere("New-Password-12345")

            Await Assert.ThrowsAsync(Of ExchangeKitSignInRequiredException)(
                Function() client.ListDevicesAsync(entryId, 5000))

            Dim afterError As ExchangeKitConnectionStatus = client.GetConnectionState(entryId)
            Assert.Equal(ExchangeKitConnectionState.SignInAgain, afterError.State)
            Assert.Equal("bad-credentials", afterError.ReasonCode)

            Await client.SignOutAsync(entryId, 2000)

            Dim afterSignOut As ExchangeKitConnectionStatus = client.GetConnectionState(entryId)
            Assert.Equal(ExchangeKitConnectionState.Stopped, afterSignOut.State)
            Assert.Equal("", afterSignOut.ReasonCode)
        End Using
    End Function

End Class
