Option Strict On

Imports System.Collections.Concurrent
Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks
Imports Microsoft.Win32
Imports Xunit

''' <summary>FMSWIN-1284: public session-hold API (HoldConnectionAsync / ExchangeKitConnectionHold) on ExchangeKitClient.</summary>
<Collection("Exchange device host")>
Public Class ExchangeKitConnectionHoldTests
    Implements IDisposable

    Private ReadOnly _savedHost As IExchangeHost
    Private ReadOnly _regPath As String
    Private ReadOnly _secretsDir As String

    Public Sub New()
        _savedHost = ExchangeHost.Current
        Dim token As String = Guid.NewGuid().ToString("N")
        _regPath = "Software\SZA\FastMediaSorter_KitHoldTest_" & token
        _secretsDir = Path.Combine(Path.GetTempPath(), "fmswin-1284-" & token)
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
            .Product = "kit-hold-test",
            .Roles = New String() {"resource-consumer", "file-inbox"},
            .RegistryKeyPath = _regPath,
            .SecretsDirectory = _secretsDir
        })
    End Function

    Private Shared Async Function SignInStubAsync(client As ExchangeKitClient, acc As ExchangeStubAccount) As Task(Of String)
        Dim signedIn As ExchangeKitSignInResult = Await client.SignInAsync(
            ExchangeKitSignInInput.FromText(acc.Address),
            ExchangeStubAccount.Login,
            ExchangeStubAccount.Password,
            "TEST-PC",
            confirmTrust:=Function(server, fp) String.Equals(fp, acc.Fingerprint, StringComparison.Ordinal))
        Assert.Equal(ExchangeKitSignInOutcome.Added, signedIn.Outcome)
        Return signedIn.EntryId
    End Function

    <Fact>
    Public Async Function HoldConnection_keeps_entry_online_without_declaring_command_v1_and_closes_cleanly() As Task
        Using acc As New ExchangeStubAccount() With {
            .Features = {"directory", "tunnel", "pairing", "files", "sealed"},
            .ListEnrolledDevices = True
        }
            Dim client As ExchangeKitClient = CreateClient()
            Dim entryId As String = Await SignInStubAsync(client, acc)
            Dim byesAfterSignIn As Integer = acc.CountOf("bye")

            Dim hold As ExchangeKitConnectionHold = Await client.HoldConnectionAsync(entryId)
            Assert.Equal(entryId, hold.EntryId)
            Assert.True(hold.IsHeld)
            Assert.True(Await ExchangeStubAccount.WaitUntilAsync(
                Function() client.GetConnectionState(entryId).State = ExchangeKitConnectionState.Online, 10))
            Assert.Equal(1, acc.LiveConnections())
            Assert.Equal(1, acc.CountOf("hello"))
            Assert.Equal(byesAfterSignIn, acc.CountOf("bye"))
            Assert.Equal(0, acc.CountOf("pairing-request"))
            Dim caps As List(Of String) = acc.EnrollCapabilitiesSeen()
            Assert.Single(caps)
            Assert.DoesNotContain("command-v1", caps(0), StringComparison.Ordinal)
            Assert.Empty(client.ListPublished(entryId))

            hold.Dispose()
            hold.Dispose()
            Await hold.StopAsync()
            Assert.False(hold.IsHeld)
            Assert.True(Await ExchangeStubAccount.WaitUntilAsync(
                Function() client.GetConnectionState(entryId).State = ExchangeKitConnectionState.Stopped, 10))
            Assert.True(Await ExchangeStubAccount.WaitUntilAsync(
                Function() acc.LiveConnections() = 0 AndAlso acc.CountOf("bye") = byesAfterSignIn + 1, 10))
        End Using
    End Function

    <Fact>
    Public Async Function HoldConnection_shares_stream_with_ListDevices_and_ReceiveFiles_and_surfaces_events() As Task
        Using acc As New ExchangeStubAccount() With {
            .Features = {"directory", "tunnel", "pairing", "files", "sealed"},
            .ListEnrolledDevices = True
        }
            Dim client As ExchangeKitClient = CreateClient()
            Dim arriving As New ConcurrentQueue(Of String)()
            Dim states As New ConcurrentQueue(Of ExchangeKitConnectionStatus)()
            AddHandler client.FilesArriving, Sub(sender, e) arriving.Enqueue(e.EntryId)
            AddHandler client.ConnectionStateChanged, Sub(sender, e) states.Enqueue(e.Status)

            Dim entryId As String = Await SignInStubAsync(client, acc)
            Dim byesAfterSignIn As Integer = acc.CountOf("bye")
            Dim receiveDir As String = Path.Combine(_secretsDir, "received")

            Using hold As ExchangeKitConnectionHold = Await client.HoldConnectionAsync(entryId)
                Assert.True(Await ExchangeStubAccount.WaitUntilAsync(
                    Function() client.GetConnectionState(entryId).State = ExchangeKitConnectionState.Online, 10))

                Dim devices As IReadOnlyList(Of ExchangeKitDevice) = Await client.ListDevicesAsync(entryId, 5000)
                Assert.Contains(devices, Function(d) d.IsThisDevice)
                Assert.Equal(1, acc.CountOf("hello"))
                Assert.Equal(byesAfterSignIn, acc.CountOf("bye"))

                Dim received As ExchangeKitReceiveResult = Await client.ReceiveFilesAsync(entryId, receiveDir, 5000)
                Assert.Equal(ExchangeKitReceiveOutcome.Done, received.Outcome)
                Assert.Equal(1, acc.CountOf("file-list"))
                Assert.Equal(1, acc.CountOf("hello"))
                Assert.Equal(byesAfterSignIn, acc.CountOf("bye"))

                Await acc.PushAsync(New ExchangeEnvelope(ExchangeEnvelopeTypes.FileArrived).SetNumber("count", 1))
                Assert.True(Await ExchangeStubAccount.WaitUntilAsync(
                    Function() arriving.ToArray().Contains(entryId, StringComparer.Ordinal), 10))

                Await acc.PushAsync(ExchangeMessages.Simple(ExchangeEnvelopeTypes.SessionReplaced))
                Assert.True(Await ExchangeStubAccount.WaitUntilAsync(
                    Function()
                        Dim st As ExchangeKitConnectionStatus = client.GetConnectionState(entryId)
                        Return st.State = ExchangeKitConnectionState.Reconnecting AndAlso
                               String.Equals(st.ReasonCode, "session-replaced", StringComparison.Ordinal)
                    End Function, 10))
                Assert.Contains(states.ToArray(), Function(st)
                                                      Return String.Equals(st.EntryId, entryId, StringComparison.Ordinal) AndAlso
                                                             st.State = ExchangeKitConnectionState.Reconnecting AndAlso
                                                             String.Equals(st.ReasonCode, "session-replaced", StringComparison.Ordinal)
                                                  End Function)

                Await hold.StopAsync()
            End Using

            Assert.True(Await ExchangeStubAccount.WaitUntilAsync(
                Function() client.GetConnectionState(entryId).State = ExchangeKitConnectionState.Stopped, 10))
            Assert.True(Await ExchangeStubAccount.WaitUntilAsync(
                Function() acc.LiveConnections() = 0 AndAlso acc.CountOf("bye") >= byesAfterSignIn, 10))
        End Using
    End Function

    <Fact>
    Public Async Function Multiple_holds_and_listener_share_session_and_close_only_on_last_lease() As Task
        Using acc As New ExchangeStubAccount() With {
            .Features = {"directory", "tunnel", "pairing", "files", "sealed"},
            .ListEnrolledDevices = True
        }
            Dim client As ExchangeKitClient = CreateClient()
            Dim entryId As String = Await SignInStubAsync(client, acc)
            Dim byesAfterSignIn As Integer = acc.CountOf("bye")

            Dim hold1 As ExchangeKitConnectionHold = Await client.HoldConnectionAsync(entryId)
            Dim hold2 As ExchangeKitConnectionHold = Await client.HoldConnectionAsync(entryId)
            Assert.True(Await ExchangeStubAccount.WaitUntilAsync(
                Function() client.GetConnectionState(entryId).State = ExchangeKitConnectionState.Online, 10))
            Assert.Equal(1, acc.CountOf("hello"))

            hold1.Dispose()
            Assert.False(hold1.IsHeld)
            Assert.True(hold2.IsHeld)
            Assert.Equal(byesAfterSignIn, acc.CountOf("bye"))
            Assert.Equal(1, acc.LiveConnections())
            Assert.Equal(ExchangeKitConnectionState.Online, client.GetConnectionState(entryId).State)

            Dim listener As ExchangeKitCommandListener = Await client.StartListeningAsync(entryId, New ExchangeKitListenerOptions(), 5000)
            Assert.True(listener.IsDeclared)
            Assert.Contains("command-v1", acc.EnrollCapabilitiesSeen().Last(), StringComparison.Ordinal)

            Await listener.StopAsync()
            Assert.Equal(byesAfterSignIn, acc.CountOf("bye"))
            Assert.Equal(1, acc.LiveConnections())
            Assert.Equal(ExchangeKitConnectionState.Online, client.GetConnectionState(entryId).State)
            Assert.DoesNotContain("command-v1", acc.EnrollCapabilitiesSeen().Last(), StringComparison.Ordinal)

            Await hold2.DisposeAsync()
            Assert.True(Await ExchangeStubAccount.WaitUntilAsync(
                Function() client.GetConnectionState(entryId).State = ExchangeKitConnectionState.Stopped, 10))
            Assert.True(Await ExchangeStubAccount.WaitUntilAsync(
                Function() acc.LiveConnections() = 0 AndAlso acc.CountOf("bye") = byesAfterSignIn + 1, 10))
        End Using
    End Function

    <Fact>
    Public Async Function HoldConnection_validates_arguments_and_releases_on_sign_out() As Task
        Using acc As New ExchangeStubAccount() With {
            .Features = {"directory", "tunnel", "pairing", "files", "sealed"},
            .ListEnrolledDevices = True
        }
            Dim client As ExchangeKitClient = CreateClient()
            Await Assert.ThrowsAsync(Of ArgumentException)(
                Function() client.HoldConnectionAsync("no-such-entry"))

            Dim entryId As String = Await SignInStubAsync(client, acc)
            Using cancelled As New CancellationTokenSource()
                cancelled.Cancel()
                Await Assert.ThrowsAnyAsync(Of OperationCanceledException)(
                    Function() client.HoldConnectionAsync(entryId, cancelled.Token))
            End Using
            Assert.Equal(0, acc.CountOf("hello"))

            Dim hold As ExchangeKitConnectionHold = Await client.HoldConnectionAsync(entryId)
            Assert.True(Await ExchangeStubAccount.WaitUntilAsync(
                Function() client.GetConnectionState(entryId).State = ExchangeKitConnectionState.Online, 10))

            Await client.SignOutAsync(entryId, 5000)
            Assert.False(hold.IsHeld)
            Assert.True(Await ExchangeStubAccount.WaitUntilAsync(
                Function() acc.LiveConnections() = 0 AndAlso client.GetConnectionState(entryId).State = ExchangeKitConnectionState.Stopped, 10))
            hold.Dispose()
        End Using
    End Function

End Class
