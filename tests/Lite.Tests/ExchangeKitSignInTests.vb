#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.IO
Imports System.Linq
Imports System.Reflection
Imports System.Text.Json
Imports System.Threading
Imports System.Threading.Tasks
Imports Microsoft.Win32
Imports Xunit

''' <summary>
''' FMSWIN-1295: public CLI sign-in, pairing-code enrollment, account registration, password-policy,
''' pre-auth fingerprint refusal, and entry metadata surface on Sza.ExchangeKit.
''' </summary>
<Collection("Exchange device host")>
Public NotInheritable Class ExchangeKitSignInTests
    Implements IDisposable

    Private Const AltFp As String = "SHA256:AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA"
    Private Const InvitationId As String = "AAAAAAAAAAAAAAAAAAAAAA"

    Private ReadOnly _savedHost As IExchangeHost
    Private ReadOnly _regPath As String
    Private ReadOnly _secretsDir As String

    Public Sub New()
        _savedHost = ExchangeHost.Current
        Dim token As String = Guid.NewGuid().ToString("N")
        _regPath = "Software\SZA\FastMediaSorter_KitSignInTest_" & token
        _secretsDir = Path.Combine(Path.GetTempPath(), "fmswin-1295-" & token)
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

    Private Function CreateClient(Optional canRegister As Boolean = True) As ExchangeKitClient
        Return New ExchangeKitClient(New ExchangeKitHost With {
            .Product = "kit-signin-test",
            .Roles = New String() {"resource-consumer"},
            .RegistryKeyPath = _regPath,
            .SecretsDirectory = _secretsDir,
            .CanRegister = canRegister
        })
    End Function

    Private NotInheritable Class PlatformValidTransport
        Implements IExchangeTransport

        Private ReadOnly _serverFingerprint As String
        Public ConnectCalls As Integer
        Public BytesWritten As Integer

        Public Sub New(serverFingerprint As String)
            _serverFingerprint = serverFingerprint
        End Sub

        Public Function ConnectAsync(host As String, port As Integer, pin As String, ct As CancellationToken) As Task(Of ExchangeTlsConnection) Implements IExchangeTransport.ConnectAsync
            Interlocked.Increment(ConnectCalls)
            Dim verdict As ExchangeTrustVerdict = ExchangeTrust.Evaluate(platformAccepted:=True, fingerprint:=_serverFingerprint, pin:=pin)
            If verdict = ExchangeTrustVerdict.PinMismatch Then
                Return Task.FromException(Of ExchangeTlsConnection)(
                    New ExchangeConnectException(ExchangeConnectFailure.PinMismatch, _serverFingerprint, "pin mismatch"))
            End If
            Dim s As New CountingStream(Sub() Interlocked.Increment(BytesWritten))
            Return Task.FromResult(New ExchangeTlsConnection(s, _serverFingerprint, verdict))
        End Function
    End Class

    Private NotInheritable Class CountingStream
        Inherits MemoryStream

        Private ReadOnly _onWrite As Action

        Public Sub New(onWrite As Action)
            _onWrite = onWrite
        End Sub

        Public Overrides Sub Write(buffer() As Byte, offset As Integer, count As Integer)
            If count > 0 Then _onWrite()
            MyBase.Write(buffer, offset, count)
        End Sub

        Public Overrides Function WriteAsync(buffer As ReadOnlyMemory(Of Byte), Optional cancellationToken As CancellationToken = Nothing) As ValueTask
            If buffer.Length > 0 Then _onWrite()
            Return MyBase.WriteAsync(buffer, cancellationToken)
        End Function
    End Class

    <Fact>
    Public Sub SignInInput_ExposesLoginFingerprintAndHasInvitation()
        Dim fp As String = "SHA256:AAECAwQFBgcICQoLDA0ODxAREhMUFRYXGBkaGxwdHh8"
        Dim text As String = "FMSEXCH1:x=Exchange.Example.org%3A22022&fp=" & ExchangeConnectionString.Escape(fp) &
                             "&n=Home+NAS&u=Alice&i=" & InvitationId
        Dim input As ExchangeKitSignInInput = ExchangeKitSignInInput.FromText(text)
        Assert.True(input.IsUsable)
        Assert.Equal("exchange.example.org:22022", input.Server)
        Assert.Equal("Home NAS", input.ServerName)
        Assert.Equal("alice", input.Login)
        Assert.True(input.HasFingerprint)
        Assert.Equal(fp, input.Fingerprint)
        Assert.True(input.HasInvitation)
        Assert.DoesNotContain(InvitationId, input.ToString(), StringComparison.Ordinal)
        Assert.DoesNotContain("alice", input.ToString(), StringComparison.OrdinalIgnoreCase)
        Assert.DoesNotContain(fp, input.ToString(), StringComparison.Ordinal)

        Dim addr As ExchangeKitSignInInput = ExchangeKitSignInInput.FromText("127.0.0.1:22022")
        Assert.True(addr.IsUsable)
        Assert.Equal("", addr.Login)
        Assert.Equal("", addr.Fingerprint)
        Assert.False(addr.HasFingerprint)
        Assert.False(addr.HasInvitation)

        Dim refused As ExchangeKitSignInInput = ExchangeKitSignInInput.FromText("not a string")
        Assert.False(refused.IsUsable)
        Assert.Equal("", refused.Login)
        Assert.Equal("", refused.Fingerprint)
        Assert.False(refused.HasInvitation)
    End Sub

    <Fact>
    Public Sub SignInInput_Validators_AcceptValidAndRejectInvalidAddressesAndFingerprints()
        Assert.True(ExchangeKitSignInInput.IsValidServerAddress("exchange.example.org:22022"))
        Assert.True(ExchangeKitSignInInput.IsValidServerAddress("127.0.0.1:443"))
        Assert.True(ExchangeKitSignInInput.IsValidServerAddress("[2001:db8::7]:22022"))
        Assert.True(ExchangeKitSignInInput.IsValidServerAddress("  Exchange.Example.org:22022  "))
        Assert.False(ExchangeKitSignInInput.IsValidServerAddress(""))
        Assert.False(ExchangeKitSignInInput.IsValidServerAddress(Nothing))
        Assert.False(ExchangeKitSignInInput.IsValidServerAddress("exchange.example.org"))
        Assert.False(ExchangeKitSignInInput.IsValidServerAddress("exchange.example.org:0"))
        Assert.False(ExchangeKitSignInInput.IsValidServerAddress("exchange.example.org:65536"))
        Assert.False(ExchangeKitSignInInput.IsValidServerAddress("999.0.0.1:22022"))

        Dim fp As String = "SHA256:AAECAwQFBgcICQoLDA0ODxAREhMUFRYXGBkaGxwdHh8"
        Assert.True(ExchangeKitSignInInput.IsValidFingerprint(fp))
        Assert.True(ExchangeKitSignInInput.IsValidFingerprint("  " & fp & "  "))
        Assert.True(ExchangeKitSignInInput.IsValidFingerprint(ExchangeTrust.FingerprintOf(New Byte() {1, 2, 3})))
        Assert.False(ExchangeKitSignInInput.IsValidFingerprint(""))
        Assert.False(ExchangeKitSignInInput.IsValidFingerprint(Nothing))
        Assert.False(ExchangeKitSignInInput.IsValidFingerprint("SHA256:short"))
        Assert.False(ExchangeKitSignInInput.IsValidFingerprint("MD5:" & New String("A"c, 43)))
        ' Last base64 character 'B' has non-zero trailing bits (non-canonical)
        Assert.False(ExchangeKitSignInInput.IsValidFingerprint("SHA256:" & New String("A"c, 42) & "B"))
        Assert.False(ExchangeKitSignInInput.IsValidFingerprint("SHA256:" & New String("!"c, 43)))
    End Sub

    <Fact>
    Public Sub SignInInput_FromServer_And_WithFingerprint_PinAndPreserveFields()
        Dim fp As String = "SHA256:AAECAwQFBgcICQoLDA0ODxAREhMUFRYXGBkaGxwdHh8"

        Dim plain As ExchangeKitSignInInput = ExchangeKitSignInInput.FromServer("Exchange.Example.org:22022")
        Assert.True(plain.IsUsable)
        Assert.Equal("exchange.example.org:22022", plain.Server)
        Assert.False(plain.HasFingerprint)
        Assert.Equal("", plain.Fingerprint)

        Dim pinned As ExchangeKitSignInInput = ExchangeKitSignInInput.FromServer("127.0.0.1:22022", fp)
        Assert.True(pinned.IsUsable)
        Assert.True(pinned.HasFingerprint)
        Assert.Equal(fp, pinned.Fingerprint)

        Assert.Equal(ExchangeKitInputRefusal.Empty, ExchangeKitSignInInput.FromServer("   ").Refusal)
        Assert.Equal(ExchangeConnectionStringReason.BadX, ExchangeKitSignInInput.FromServer("no-port").ReasonToken)
        Assert.Equal(ExchangeConnectionStringReason.BadFingerprint, ExchangeKitSignInInput.FromServer("127.0.0.1:22022", "bad").ReasonToken)

        Dim unpinnedText As String = "FMSEXCH1:x=exchange.example.org%3A22022&n=Office+Server&u=Bob&i=" & InvitationId
        Dim original As ExchangeKitSignInInput = ExchangeKitSignInInput.FromText(unpinnedText)
        Dim withPin As ExchangeKitSignInInput = original.WithFingerprint(fp)
        Assert.True(withPin.IsUsable)
        Assert.Equal("exchange.example.org:22022", withPin.Server)
        Assert.Equal("Office Server", withPin.ServerName)
        Assert.Equal("bob", withPin.Login)
        Assert.True(withPin.HasInvitation)
        Assert.True(withPin.HasFingerprint)
        Assert.Equal(fp, withPin.Fingerprint)
        ' Original stays immutable
        Assert.False(original.HasFingerprint)
        Assert.Equal("", original.Fingerprint)

        ' Idempotent on matching existing pin
        Assert.Same(withPin, withPin.WithFingerprint(fp))
        ' Refuses conflicting existing pin
        Dim conflict As ExchangeKitSignInInput = withPin.WithFingerprint(AltFp)
        Assert.False(conflict.IsUsable)
        Assert.Equal(ExchangeConnectionStringReason.BadFingerprint, conflict.ReasonToken)
        ' Refuses invalid/empty fingerprint
        Assert.Equal(ExchangeConnectionStringReason.BadFingerprint, original.WithFingerprint("").ReasonToken)
        Assert.Equal(ExchangeConnectionStringReason.BadFingerprint, original.WithFingerprint("invalid").ReasonToken)
        ' Keeps refused input refused
        Dim bad As ExchangeKitSignInInput = ExchangeKitSignInInput.FromText("junk")
        Assert.Same(bad, bad.WithFingerprint(fp))
    End Sub

    <Fact>
    Public Sub SignInInput_PasswordPolicy_MatchesServerVectors()
        Assert.Equal(ExchangeKitPasswordIssue.TooShort, ExchangeKitSignInInput.CheckRegistrationPassword("Aa1234567"))
        Assert.Equal(ExchangeKitPasswordIssue.MissingUppercase, ExchangeKitSignInInput.CheckRegistrationPassword("abcdefgh12"))
        Assert.Equal(ExchangeKitPasswordIssue.MissingLowercase, ExchangeKitSignInInput.CheckRegistrationPassword("ABCDEFGH12"))
        Assert.Equal(ExchangeKitPasswordIssue.MissingDigit, ExchangeKitSignInInput.CheckRegistrationPassword("Abcdefghij"))
        Assert.Equal(ExchangeKitPasswordIssue.None, ExchangeKitSignInInput.CheckRegistrationPassword("Abcdefgh12"))
        Assert.False(ExchangeKitSignInInput.IsValidRegistrationPassword("Aa123456" & Char.ConvertFromUtf32(&H1F600)))
        Assert.True(ExchangeKitSignInInput.IsValidRegistrationPassword("Aa1234567" & Char.ConvertFromUtf32(&H1F600)))

        Dim root As New DirectoryInfo(AppContext.BaseDirectory)
        While root IsNot Nothing AndAlso Not File.Exists(Path.Combine(root.FullName, "FastMediaSorter.sln"))
            root = root.Parent
        End While
        Assert.NotNull(root)
        Dim vectorsPath As String = Path.Combine(root.FullName, "exchange-server", "internal", "password", "testdata", "password-policy.json")
        Using doc As JsonDocument = JsonDocument.Parse(File.ReadAllText(vectorsPath))
            For Each row As JsonElement In doc.RootElement.EnumerateArray()
                Dim pw As String = row.GetProperty("password").GetString()
                Assert.Equal(row.GetProperty("accept").GetBoolean(), ExchangeKitSignInInput.IsValidRegistrationPassword(pw))
            Next
        End Using
    End Sub

    <Fact>
    Public Async Function Entry_ExposesNormalizedServerAndLogin_AfterSignIn() As Task
        Using srv As New ExchangeStubTlsServer(Async Function(c)
                                                   Dim frame As ExchangeEnvelope = Await c.ReadAsync()
                                                   If frame IsNot Nothing AndAlso frame.Is("enroll") Then
                                                       Await c.WriteAsync(New ExchangeEnvelope("enrolled").SetText("deviceToken", ExchangeWireTestKit.TokenOf("E"c)))
                                                       c.Authenticated()
                                                   End If
                                               End Function)
            Dim client As ExchangeKitClient = CreateClient()
            Dim input As ExchangeKitSignInInput = ExchangeKitSignInInput.FromServer(srv.Address, srv.Fingerprint)
            Dim res As ExchangeKitSignInResult = Await client.SignInAsync(input, "Alice", "CorrectHorse1!", "TEST-PC")
            Assert.Equal(ExchangeKitSignInOutcome.Added, res.Outcome)

            Dim entry As ExchangeKitEntry = client.ListEntries().Single()
            Assert.Equal(res.EntryId, entry.EntryId)
            Assert.Equal(srv.Address, entry.Server)
            Assert.Equal("Alice", entry.Login)
            Assert.Equal(srv.Address, entry.ServerLabel)
            Assert.False(String.IsNullOrEmpty(entry.DeviceId))
            Assert.Equal("TEST-PC", entry.DeviceName)
            Assert.False(entry.NeedsSignIn)
        End Using
    End Function

    <Fact>
    Public Async Function SignInWithPairingCode_SendsPairingCodeAndStoresEntry() As Task
        Dim seenLogin As String = Nothing
        Dim seenPassword As String = Nothing
        Dim seenCode As String = Nothing
        Using srv As New ExchangeStubTlsServer(Async Function(c)
                                                   Dim frame As ExchangeEnvelope = Await c.ReadAsync()
                                                   If frame IsNot Nothing AndAlso frame.Is("enroll") Then
                                                       seenLogin = frame.Text("login")
                                                       seenPassword = frame.Text("password")
                                                       seenCode = frame.Text("pairingCode")
                                                       Await c.WriteAsync(New ExchangeEnvelope("enrolled").SetText("deviceToken", ExchangeWireTestKit.TokenOf("P"c)))
                                                       c.Authenticated()
                                                   End If
                                               End Function)
            Dim client As ExchangeKitClient = CreateClient()
            Dim input As ExchangeKitSignInInput = ExchangeKitSignInInput.FromServer(srv.Address, srv.Fingerprint)
            Dim res As ExchangeKitSignInResult = Await client.SignInWithPairingCodeAsync(input, "alice", "abcd2345", "TEST-PC")
            Assert.Equal(ExchangeKitSignInOutcome.Added, res.Outcome)
            Assert.Equal("alice", seenLogin)
            Assert.Equal("", seenPassword)
            Assert.Equal("ABCD2345", seenCode)

            Dim entry As ExchangeKitEntry = client.ListEntries().Single()
            Assert.Equal(srv.Address, entry.Server)
            Assert.Equal("alice", entry.Login)
        End Using
    End Function

    <Fact>
    Public Async Function RegisterAsync_WithInvitationString_And_WithSharedWord_SendsRegisterAndStoresEntry() As Task
        Dim lastInv As String = Nothing
        Dim lastShared As String = Nothing
        Dim lastLogin As String = Nothing
        Dim receivedFrames As Integer = 0

        Using srv As New ExchangeStubTlsServer(Async Function(c)
                                                   Dim frame As ExchangeEnvelope = Await c.ReadAsync()
                                                   If frame IsNot Nothing AndAlso frame.Is("register") Then
                                                       Interlocked.Increment(receivedFrames)
                                                       lastLogin = frame.Text("login")
                                                       lastInv = frame.Text("invitation")
                                                       lastShared = frame.Text("invitationPassword")
                                                       Await c.WriteAsync(New ExchangeEnvelope("enrolled").SetText("deviceToken", ExchangeWireTestKit.TokenOf("R"c)))
                                                       c.Authenticated()
                                                   End If
                                               End Function)
            Dim client As ExchangeKitClient = CreateClient()

            ' 1. Connection-string invitation pinned via WithFingerprint
            Dim invText As String = "FMSEXCH1:x=" & ExchangeConnectionString.Escape(srv.Address) & "&i=" & InvitationId
            Dim invInput As ExchangeKitSignInInput = ExchangeKitSignInInput.FromText(invText).WithFingerprint(srv.Fingerprint)
            Assert.True(invInput.IsUsable)
            Assert.True(invInput.HasInvitation)
            Dim r1 As ExchangeKitSignInResult = Await client.RegisterAsync(invInput, "carol", "StrongPass123", "TEST-PC")
            Assert.Equal(ExchangeKitSignInOutcome.Added, r1.Outcome)
            Assert.Equal("carol", lastLogin)
            Assert.Equal(InvitationId, lastInv)
            Assert.Equal("", lastShared)

            ' 2. Shared invitation word with FromServer
            Dim wordInput As ExchangeKitSignInInput = ExchangeKitSignInInput.FromServer(srv.Address, srv.Fingerprint)
            Dim r2 As ExchangeKitSignInResult = Await client.RegisterAsync(wordInput, "dave", "StrongPass123", "TEST-PC", sharedInvitationWord:="shared-secret-word")
            Assert.Equal(ExchangeKitSignInOutcome.Added, r2.Outcome)
            Assert.Equal("dave", lastLogin)
            Assert.Equal("", lastInv)
            Assert.Equal("shared-secret-word", lastShared)

            Dim entries = client.ListEntries()
            Assert.Equal(2, entries.Count)
            Assert.Contains(entries, Function(e) e.Server = srv.Address AndAlso e.Login = "carol")
            Assert.Contains(entries, Function(e) e.Server = srv.Address AndAlso e.Login = "dave")

            ' 3. Both invitation and shared word -> InputRefused with no frame sent
            Dim framesBefore As Integer = Volatile.Read(receivedFrames)
            Dim bothRefused As ExchangeKitSignInResult = Await client.RegisterAsync(invInput, "eve", "StrongPass123", "TEST-PC", sharedInvitationWord:="word")
            Assert.Equal(ExchangeKitSignInOutcome.InputRefused, bothRefused.Outcome)
            ' 4. Neither invitation nor shared word -> InputRefused with no frame sent
            Dim neitherRefused As ExchangeKitSignInResult = Await client.RegisterAsync(wordInput, "eve", "StrongPass123", "TEST-PC")
            Assert.Equal(ExchangeKitSignInOutcome.InputRefused, neitherRefused.Outcome)
            Assert.Equal(framesBefore, Volatile.Read(receivedFrames))

            ' 5. Host opting out via CanRegister = False refuses with zero frames sent
            Dim optOutClient As ExchangeKitClient = CreateClient(canRegister:=False)
            Dim optOutRes As ExchangeKitSignInResult = Await optOutClient.RegisterAsync(wordInput, "frank", "StrongPass123", "TEST-PC", sharedInvitationWord:="word")
            Assert.Equal(ExchangeKitSignInOutcome.JoinFailed, optOutRes.Outcome)
            Assert.Equal(ExchangeKitJoinFailure.BadInput, optOutRes.Failure)
            Assert.Equal(framesBefore, Volatile.Read(receivedFrames))
        End Using
    End Function

    <Fact>
    Public Async Function PreAuthFingerprintRefusal_ReportsSeenFingerprint_WithoutSendingCredentials() As Task
        Dim receivedFrames As Integer = 0
        Using srv As New ExchangeStubTlsServer(Async Function(c)
                                                   Await c.ReadAsync()
                                                   Interlocked.Increment(receivedFrames)
                                               End Function)
            Dim client As ExchangeKitClient = CreateClient()

            ' Wrong pin via FromServer on SignInAsync
            Dim wrongPin As ExchangeKitSignInInput = ExchangeKitSignInInput.FromServer(srv.Address, AltFp)
            Dim rSign As ExchangeKitSignInResult = Await client.SignInAsync(wrongPin, "alice", "StrongPass123", "TEST-PC")
            Assert.Equal(ExchangeKitSignInOutcome.PinMismatch, rSign.Outcome)
            Assert.Equal(AltFp, rSign.ExpectedFingerprint)
            Assert.Equal(srv.Fingerprint, rSign.SeenFingerprint)

            ' Wrong pin via WithFingerprint on RegisterAsync
            Dim wrongReg As ExchangeKitSignInInput = ExchangeKitSignInInput.FromText("FMSEXCH1:x=" & ExchangeConnectionString.Escape(srv.Address) & "&i=" & InvitationId).WithFingerprint(AltFp)
            Dim rReg As ExchangeKitSignInResult = Await client.RegisterAsync(wrongReg, "alice", "StrongPass123", "TEST-PC")
            Assert.Equal(ExchangeKitSignInOutcome.PinMismatch, rReg.Outcome)
            Assert.Equal(AltFp, rReg.ExpectedFingerprint)
            Assert.Equal(srv.Fingerprint, rReg.SeenFingerprint)

            ' Unpinned untrusted server with confirmTrust = Nothing
            Dim unpinned As ExchangeKitSignInInput = ExchangeKitSignInInput.FromServer(srv.Address)
            Dim rDeclined1 As ExchangeKitSignInResult = Await client.SignInAsync(unpinned, "alice", "StrongPass123", "TEST-PC")
            Assert.Equal(ExchangeKitSignInOutcome.TrustDeclined, rDeclined1.Outcome)
            Assert.Equal(srv.Fingerprint, rDeclined1.SeenFingerprint)

            ' Unpinned untrusted server with confirmTrust returning False
            Dim rDeclined2 As ExchangeKitSignInResult = Await client.SignInAsync(unpinned, "alice", "StrongPass123", "TEST-PC", confirmTrust:=Function(s, fp) False)
            Assert.Equal(ExchangeKitSignInOutcome.TrustDeclined, rDeclined2.Outcome)
            Assert.Equal(srv.Fingerprint, rDeclined2.SeenFingerprint)

            Assert.Equal(0, Volatile.Read(receivedFrames))

            ' Platform-valid certificate with wrong explicit pin must STILL refuse before writing any byte
            Dim serverFp As String = ExchangeTrust.FingerprintOf(New Byte() {9, 8, 7, 6})
            Dim fakeTransport As New PlatformValidTransport(serverFp)
            client.SetTransportForTest(fakeTransport)
            Dim rPlatMismatch As ExchangeKitSignInResult = Await client.SignInAsync(ExchangeKitSignInInput.FromServer("127.0.0.1:22022", AltFp), "alice", "StrongPass123", "TEST-PC")
            Assert.Equal(ExchangeKitSignInOutcome.PinMismatch, rPlatMismatch.Outcome)
            Assert.Equal(AltFp, rPlatMismatch.ExpectedFingerprint)
            Assert.Equal(serverFp, rPlatMismatch.SeenFingerprint)
            Assert.Equal(1, Volatile.Read(fakeTransport.ConnectCalls))
            Assert.Equal(0, Volatile.Read(fakeTransport.BytesWritten))
        End Using
    End Function

    <Fact>
    Public Sub PublicApi_PreservesExistingBinarySignatures()
        Dim clientType As Type = GetType(ExchangeKitClient)
        Dim signInMethod As MethodInfo = clientType.GetMethod("SignInAsync", BindingFlags.Public Or BindingFlags.Instance)
        Assert.NotNull(signInMethod)
        Dim parameters As Type() = signInMethod.GetParameters().Select(Function(p) p.ParameterType).ToArray()
        Assert.Equal(New Type() {
            GetType(ExchangeKitSignInInput),
            GetType(String),
            GetType(String),
            GetType(String),
            GetType(Func(Of String, String, Boolean)),
            GetType(CancellationToken)
        }, parameters)

        Assert.NotNull(clientType.GetMethod("SignInWithPairingCodeAsync", BindingFlags.Public Or BindingFlags.Instance))
        Assert.NotNull(clientType.GetMethod("RegisterAsync", BindingFlags.Public Or BindingFlags.Instance))
        Assert.NotNull(GetType(ExchangeKitEntry).GetProperty("Server", BindingFlags.Public Or BindingFlags.Instance))
        Assert.NotNull(GetType(ExchangeKitEntry).GetProperty("Login", BindingFlags.Public Or BindingFlags.Instance))
        Assert.True((New ExchangeKitHost()).CanRegister)
    End Sub

End Class
#End If
