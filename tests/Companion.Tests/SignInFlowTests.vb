Option Strict On

Imports System.Net
Imports System.Security
Imports System.Threading
Imports System.Threading.Tasks
Imports FastMediaSorterCompanion
Imports Xunit

''' <summary>Part 13-A1 of ticket FMSWIN-0393 (child FMSWIN-0402): the decisions of the exchange sign-in live in
''' <see cref="AccountSignInFlow"/>, a plain class with no control. Nothing here opens a window or touches the network: the
''' certificate fetch is a stub, and no password, pairing code or fingerprint of a real server appears in any assertion text.</summary>
<Trait("Kind", "Unit")>
Public Class SignInFlowTests

    Private Shared ReadOnly Pin As String = "SHA256:" & New String("A"c, 43)

    Private Shared Function Connection(Optional invitation As Boolean = False, Optional pin As Boolean = True, Optional login As String = "alice") As String
        Dim built As ExchangeConnectionStringResult = ExchangeConnectionString.Build("exchange.example:443", If(pin, SignInFlowTests.Pin, ""), "Test", login,
            If(invitation, ExchangeStubAccount.Invitation, ""))
        Assert.True(built.Succeeded, built.Reason)
        Dim failure As ExchangeConnectionStringResult = Nothing
        Return ExchangeConnectionString.Format(built.Value, failure)
    End Function

    Private NotInheritable Class Probes
        Public Calls As Integer
        Public ReadOnly Info As ExchangeCertificateInfo
        Public ReadOnly Failure As ExchangeConnectException

        Public Sub New(info As ExchangeCertificateInfo, Optional failure As ExchangeConnectException = Nothing)
            Me.Info = info
            Me.Failure = failure
        End Sub

        Public Function Fetch(server As String, ct As CancellationToken) As Task(Of ExchangeCertificateInfo)
            Interlocked.Increment(Calls)
            If Failure IsNot Nothing Then Throw Failure
            Return Task.FromResult(Info)
        End Function
    End Class

    Private Shared Function FlowWith(probes As Probes, Optional held As ExchangeDeviceStatus = Nothing) As AccountSignInFlow
        Return New AccountSignInFlow(Nothing, held, AddressOf probes.Fetch)
    End Function

    Private Shared Function Held(server As String, login As String, Optional configured As Boolean = True) As ExchangeDeviceStatus
        Return New ExchangeDeviceStatus(configured, ExchangeAgentState.Online, "", New List(Of String)(), "dev", "pc", login, server,
                                        ExchangeCertificateKind.Pinned, "")
    End Function

    Private Shared Function Secure(text As String) As SecureString
        Return New NetworkCredential(String.Empty, text).SecurePassword
    End Function

    ' ---------------------------------------------------------------- the string

    <Fact>
    Public Sub An_invitation_string_sets_register_and_keeps_the_code()
        Dim flow As New AccountSignInFlow(Nothing, Nothing)
        Dim input As ExchangeConnectInput = flow.ReadString(Connection(invitation:=True))
        Assert.NotNull(input)
        Assert.True(flow.Register)
        Assert.Equal(ExchangeStubAccount.Invitation, flow.InvitationCode)
    End Sub

    <Theory>
    <InlineData("")>
    <InlineData("invalid")>
    <InlineData("plain")>
    Public Sub Replacing_an_invitation_leaves_the_register_mode_and_forgets_the_code(replacement As String)
        Dim flow As New AccountSignInFlow(Nothing, Nothing)
        flow.ReadString(Connection(invitation:=True))
        Assert.True(flow.Register)
        flow.ReadString(If(replacement = "plain", Connection(), replacement))
        Assert.False(flow.Register)
        Assert.Equal("", flow.InvitationCode)
    End Sub

    <Fact>
    Public Sub An_empty_text_reads_as_nothing_and_a_refused_one_says_so()
        Dim flow As New AccountSignInFlow(Nothing, Nothing)
        Assert.Null(flow.ReadString("   "))
        Dim refused As ExchangeConnectInput = flow.ReadString("invalid")
        Assert.Equal(ExchangeConnectInputKind.Refused, refused.Kind)
    End Sub

    <Fact>
    Public Sub A_string_with_a_fingerprint_pins_it_and_is_trusted_without_a_fetch()
        Dim probes As New Probes(New ExchangeCertificateInfo("SHA256:" & New String("B"c, 43), True))
        Dim flow As AccountSignInFlow = FlowWith(probes)
        flow.ReadString(Connection())
        Assert.Equal(Pin, flow.PinnedFromString)
        Assert.NotNull(flow.Probe)
        Assert.Equal(Pin, flow.Probe.Fingerprint)
        Assert.True(flow.Trusted)
        Assert.False(flow.NeedsTrust())
        Dim refusal As String = flow.ProbeAsync("exchange.example:443", CancellationToken.None).GetAwaiter().GetResult()
        Assert.Null(refusal)
        Assert.Equal(0, probes.Calls)
    End Sub

    <Fact>
    Public Sub A_string_without_a_fingerprint_waits_for_a_probe_and_the_persons_trust()
        Dim leaf As New ExchangeCertificateInfo("SHA256:" & New String("C"c, 43), False)
        Dim probes As New Probes(leaf)
        Dim flow As AccountSignInFlow = FlowWith(probes)
        flow.ReadString(Connection(pin:=False))
        Assert.Equal("", flow.PinnedFromString)
        Assert.Null(flow.Probe)
        Assert.Null(flow.ProbeAsync("exchange.example:443", CancellationToken.None).GetAwaiter().GetResult())
        Assert.Same(leaf, flow.Probe)
        Assert.True(flow.NeedsTrust())
        Assert.False(flow.Trusted)
        flow.TrustTicked(True)
        Assert.True(flow.Trusted)
        flow.TrustTicked(False)
        Assert.False(flow.Trusted)
    End Sub

    <Fact>
    Public Sub A_platform_valid_probe_is_trusted_at_once()
        Dim probes As New Probes(New ExchangeCertificateInfo("SHA256:" & New String("D"c, 43), True))
        Dim flow As AccountSignInFlow = FlowWith(probes)
        Assert.Null(flow.ProbeAsync("exchange.example:443", CancellationToken.None).GetAwaiter().GetResult())
        Assert.True(flow.Trusted)
        Assert.False(flow.NeedsTrust())
    End Sub

    <Fact>
    Public Sub Replacing_a_pinned_string_with_an_unpinned_one_requires_new_trust()
        Dim flow As New AccountSignInFlow(Nothing, Nothing)
        flow.ReadString(Connection())
        Assert.True(flow.Trusted)
        flow.ReadString(Connection(pin:=False))
        Assert.False(flow.Trusted)
        Assert.Null(flow.Probe)
        Assert.Equal("", flow.PinnedFromString)
    End Sub

    <Fact>
    Public Sub ForgetProbe_clears_the_probe_the_pin_and_the_trust()
        Dim flow As New AccountSignInFlow(Nothing, Nothing)
        flow.ReadString(Connection())
        flow.ForgetProbe()
        Assert.Null(flow.Probe)
        Assert.False(flow.Trusted)
        Assert.Equal("", flow.PinnedFromString)
    End Sub

    <Fact>
    Public Sub Observe_forgets_the_probe_only_when_the_server_or_the_string_changed()
        Dim leaf As New ExchangeCertificateInfo("SHA256:" & New String("C"c, 43), False)
        Dim flow As AccountSignInFlow = FlowWith(New Probes(leaf))
        flow.Observe("a:1", "")
        flow.ProbeAsync("a:1", CancellationToken.None).GetAwaiter().GetResult()
        flow.Observe("a:1", "")
        Assert.NotNull(flow.Probe)
        flow.Observe("a:2", "")
        Assert.Null(flow.Probe)
    End Sub

    ' ---------------------------------------------------------------- hints

    <Fact>
    Public Sub The_string_login_hint_refreshes_the_previous_hint_and_keeps_the_persons_typing()
        Dim flow As New AccountSignInFlow(Nothing, Nothing)
        flow.SeedLoginHint("previous-account")
        Dim alice As ExchangeConnectInput = flow.ReadString(Connection(login:="alice"))
        Dim bob As ExchangeConnectInput = flow.ReadString(Connection(login:="bob"))
        Dim carol As ExchangeConnectInput = flow.ReadString(Connection(login:="carol"))
        ' the preset login counts as an applied hint, so the first string replaces it, and so does the next one
        Assert.Equal("alice", flow.LoginFor("previous-account", alice))
        Assert.Equal("bob", flow.LoginFor("alice", bob))
        ' the person typed their own: a later hint never overwrites it
        Assert.Equal("my-choice", flow.LoginFor("my-choice", carol))
        Assert.Equal("typed", flow.LoginFor("typed", Nothing))
    End Sub

    <Fact>
    Public Sub An_empty_login_box_takes_the_hint_and_an_empty_server_box_takes_the_endpoint()
        Dim flow As New AccountSignInFlow(Nothing, Nothing)
        Dim input As ExchangeConnectInput = flow.ReadString(Connection(login:="alice"))
        Assert.Equal("alice", flow.LoginFor("", input))
        Assert.Equal("exchange.example:443", flow.ServerFor("", input))
        Assert.Equal("typed.example:1", flow.ServerFor(" typed.example:1 ", input))
        Assert.Equal("", flow.ServerFor("", Nothing))
    End Sub

    ' ---------------------------------------------------------------- the held account

    <Theory>
    <InlineData("host.example:443", "alice", False)>
    <InlineData("HOST.example:443", "ALICE", False)>
    <InlineData("other.example:443", "alice", True)>
    <InlineData("host.example:443", "bob", True)>
    Public Sub ReplacesHeld_is_false_for_the_same_server_and_login_and_true_for_either_different(server As String, login As String, expected As Boolean)
        Dim flow As AccountSignInFlow = FlowWith(New Probes(Nothing), Held("host.example:443", "alice"))
        Assert.Equal(expected, flow.ReplacesHeld(server, login))
    End Sub

    <Fact>
    Public Sub Nothing_is_replaced_when_the_device_holds_no_account()
        Assert.False(FlowWith(New Probes(Nothing), Held("host.example:443", "alice", configured:=False)).ReplacesHeld("x:1", "y"))
        Assert.False(FlowWith(New Probes(Nothing)).ReplacesHeld("x:1", "y"))
    End Sub

    <Fact>
    Public Sub The_replace_note_names_both_servers_and_the_login()
        Dim flow As AccountSignInFlow = FlowWith(New Probes(Nothing), Held("host.example:443", "alice"))
        Dim note As String = flow.ReplaceNote("new.example:443", "bob")
        Assert.Contains("host.example:443", note)
        Assert.Contains("alice", note)
        Assert.Contains("new.example:443", note)
    End Sub

    ' ---------------------------------------------------------------- failures and the diagnosis

    <Fact>
    Public Sub A_failed_probe_returns_the_table_text_and_remembers_the_row_and_the_server()
        Dim failure As New ExchangeConnectException(ExchangeConnectFailure.TimedOut, "", "timed out")
        Dim probes As New Probes(Nothing, failure)
        Dim flow As AccountSignInFlow = FlowWith(probes)
        Dim text As String = flow.ProbeAsync(" slow.example:443 ", CancellationToken.None).GetAwaiter().GetResult()
        Assert.False(String.IsNullOrEmpty(text))
        Assert.Equal(ExchangeDeviceText.TableText(ConnectionDiagnosisMessages.Unanswered), text)
        Assert.Same(ConnectionDiagnosisMessages.Unanswered, flow.LastDiagnosisMessage)
        Assert.Equal("slow.example:443", flow.LastServer)
        Assert.Null(flow.Probe)
    End Sub

    <Fact>
    Public Sub An_unparseable_server_is_refused_before_anything_is_fetched()
        Dim probes As New Probes(New ExchangeCertificateInfo(Pin, True))
        Dim flow As AccountSignInFlow = FlowWith(probes)
        Dim text As String = flow.ProbeAsync("no-port", CancellationToken.None).GetAwaiter().GetResult()
        Assert.False(String.IsNullOrEmpty(text))
        Assert.Equal(0, probes.Calls)
    End Sub

    <Theory>
    <InlineData("host.example:8443", "host.example", 8443)>
    <InlineData("host.example", "host.example", 443)>
    <InlineData("host.example:abc", "host.example", 0)>
    Public Sub DiagnosisContext_splits_host_and_port_as_the_old_window_did(server As String, host As String, port As Integer)
        Dim flow As New AccountSignInFlow(Nothing, Nothing)
        Dim context As ConnectionDiagnosisContext = flow.DiagnosisContext(server)
        Assert.Equal(host, context.Host)
        Assert.Equal(port, context.Port)
        Assert.Equal(ConnectionDiagnosisTarget.Server, context.Target)
        Assert.Same(ConnectionDiagnosisMessages.UnreachableServer, context.InitialMessage)
    End Sub

    ''' <summary>A bracketed IPv6 literal is cut at its first colon, exactly as :670-676 of the old window did (host "[", the empty
    ''' piece after it is the port, which fails to parse and leaves 0). Pinned as it is: a move changes no behaviour; the repair is
    ''' a separate decision.</summary>
    <Fact>
    Public Sub DiagnosisContext_cuts_a_bracketed_ipv6_literal_as_the_old_window_did()
        Dim context As ConnectionDiagnosisContext = New AccountSignInFlow(Nothing, Nothing).DiagnosisContext("[::1]:9000")
        Assert.Equal("[", context.Host)
        Assert.Equal(0, context.Port)
    End Sub

    <Fact>
    Public Sub DiagnosisContext_reads_the_server_of_the_last_failure_and_its_message()
        Dim probes As New Probes(Nothing, New ExchangeConnectException(ExchangeConnectFailure.TlsFailed, "", "handshake"))
        Dim flow As AccountSignInFlow = FlowWith(probes)
        flow.ProbeAsync("tls.example:8443", CancellationToken.None).GetAwaiter().GetResult()
        Dim context As ConnectionDiagnosisContext = flow.DiagnosisContext()
        Assert.Equal("tls.example", context.Host)
        Assert.Equal(8443, context.Port)
        Assert.Same(ConnectionDiagnosisMessages.TlsFailed, context.InitialMessage)
    End Sub

    <Theory>
    <InlineData("TimedOut", "unanswered")>
    <InlineData("Unanswered", "unanswered")>
    <InlineData("TlsFailed", "tls-failed")>
    <InlineData("Network", "unreachable-server")>
    Public Sub ConnectFailureRow_never_reads_a_timeout_as_the_cast_row(failureName As String, code As String)
        Dim failure As ExchangeConnectFailure = DirectCast([Enum].Parse(GetType(ExchangeConnectFailure), failureName), ExchangeConnectFailure)
        Dim row As ConnectionDiagnosisMessage = AccountSignInFlow.ConnectFailureRow(failure)
        Assert.Equal(code, row.Code)
        Assert.NotEqual(ConnectionDiagnosisMessages.Timeout.Code, row.Code)
    End Sub

    ' ---------------------------------------------------------------- the order of the sign-in

    <Fact>
    Public Sub A_sign_in_with_no_probe_stops_at_the_trust_before_any_secret_is_read()
        Dim leaf As New ExchangeCertificateInfo("SHA256:" & New String("C"c, 43), False)
        Dim probes As New Probes(leaf)
        Dim flow As AccountSignInFlow = FlowWith(probes)
        Dim outcome As AccountSignInFlow.Outcome = flow.SignInAsync("exchange.example:443", "alice", "password", Secure("Not-A-Real-Secret-1"),
                                                                    "PC", False, False, False, CancellationToken.None).GetAwaiter().GetResult()
        Assert.False(outcome.Succeeded)
        Assert.True(outcome.NeedsTrust)
        Assert.Equal(AccountSignInFlow.Field.Trust, outcome.At)
        Assert.Equal(1, probes.Calls)
        Assert.DoesNotContain("Not-A-Real-Secret-1", outcome.Refusal)
        Assert.True(flow.NeedsTrust())
    End Sub

    <Fact>
    Public Sub An_untrusted_probe_that_was_already_shown_refuses_without_asking_for_trust_again()
        Dim leaf As New ExchangeCertificateInfo("SHA256:" & New String("C"c, 43), False)
        Dim flow As AccountSignInFlow = FlowWith(New Probes(leaf))
        flow.ProbeAsync("exchange.example:443", CancellationToken.None).GetAwaiter().GetResult()
        Dim outcome As AccountSignInFlow.Outcome = flow.SignInAsync("exchange.example:443", "alice", "password", Secure("Not-A-Real-Secret-1"),
                                                                    "PC", False, False, False, CancellationToken.None).GetAwaiter().GetResult()
        Assert.False(outcome.Succeeded)
        Assert.False(outcome.NeedsTrust)
        Assert.Equal(AccountSignInFlow.Field.Trust, outcome.At)
    End Sub

    <Theory>
    <InlineData("no-port", "alice", "x", "Server")>
    <InlineData("exchange.example:443", " ", "x", "None")>
    <InlineData("exchange.example:443", "alice", "", "None")>
    Public Sub A_sign_in_with_unusable_input_is_refused_before_any_contact(server As String, login As String, secret As String, atName As String)
        Dim probes As New Probes(New ExchangeCertificateInfo(Pin, True))
        Dim flow As AccountSignInFlow = FlowWith(probes)
        Dim outcome As AccountSignInFlow.Outcome = flow.SignInAsync(server, login, "password", Secure(secret), "PC", False, False, False,
                                                                    CancellationToken.None).GetAwaiter().GetResult()
        Assert.False(outcome.Succeeded)
        Assert.Equal(atName, outcome.At.ToString())
        Assert.Equal(0, probes.Calls)
    End Sub

    ' ---------------------------------------------------------------- shared invitation word (FMSWIN-0752)

    <Fact>
    Public Sub Invitation_word_mode_without_a_word_refuses_before_any_probe()
        Dim probes As New Probes(New ExchangeCertificateInfo(Pin, True))
        Dim flow As AccountSignInFlow = FlowWith(probes)
        Dim outcome As AccountSignInFlow.Outcome = flow.SignInAsync(
            "exchange.example:443", "alice", AccountSignInFlow.ModeInvitationWord, Secure("Brand-New-Secret-7"),
            "PC", False, False, False, CancellationToken.None, Nothing).GetAwaiter().GetResult()
        Assert.False(outcome.Succeeded)
        Assert.Equal(AccountSignInFlow.Field.InvitationWord, outcome.At)
        Assert.Equal(0, probes.Calls)
    End Sub

    <Fact>
    Public Sub Invitation_word_cannot_combine_with_an_invitation_string_or_pairing_code()
        Dim probes As New Probes(New ExchangeCertificateInfo(Pin, True))
        Dim flow As AccountSignInFlow = FlowWith(probes)
        flow.ReadString(Connection(invitation:=True))
        Dim withString As AccountSignInFlow.Outcome = flow.SignInAsync(
            "exchange.example:443", "alice", AccountSignInFlow.ModeInvitationWord, Secure("Brand-New-Secret-7"),
            "PC", False, False, False, CancellationToken.None, Secure("Club-Word-1")).GetAwaiter().GetResult()
        Assert.False(withString.Succeeded)
        Assert.Equal(AccountSignInFlow.Field.InvitationWord, withString.At)
        Assert.Equal(0, probes.Calls)

        flow.ReadString("")
        Dim withCode As AccountSignInFlow.Outcome = flow.SignInAsync(
            "exchange.example:443", "alice", AccountSignInFlow.ModeCode, Secure("1234-5678"),
            "PC", False, False, False, CancellationToken.None, Secure("Club-Word-1")).GetAwaiter().GetResult()
        Assert.False(withCode.Succeeded)
        Assert.Equal(AccountSignInFlow.Field.InvitationWord, withCode.At)
        Assert.Equal(0, probes.Calls)
    End Sub

    <Fact>
    Public Sub Invitation_word_mode_stops_at_trust_before_secrets_leave()
        Dim leaf As New ExchangeCertificateInfo("SHA256:" & New String("C"c, 43), False)
        Dim probes As New Probes(leaf)
        Dim flow As AccountSignInFlow = FlowWith(probes)
        Dim outcome As AccountSignInFlow.Outcome = flow.SignInAsync(
            "exchange.example:443", "alice", AccountSignInFlow.ModeInvitationWord, Secure("Brand-New-Secret-7"),
            "PC", False, False, False, CancellationToken.None, Secure("Club-Word-1")).GetAwaiter().GetResult()
        Assert.False(outcome.Succeeded)
        Assert.True(outcome.NeedsTrust)
        Assert.Equal(AccountSignInFlow.Field.Trust, outcome.At)
        Assert.Equal(1, probes.Calls)
        Assert.DoesNotContain("Club-Word-1", outcome.Refusal)
    End Sub

    <Fact>
    Public Async Function Invitation_word_registers_and_maps_invalid_and_rate_limited_refusals() As Task
        Using acc As New ExchangeStubAccount()
            acc.SharedInvitationPassword = "Club-Shared-Word-42"
            Using rig As New ExchangeDeviceAgentTests.Rig()
                Using agent As ExchangeDeviceAgent = rig.NewAgent()
                    Dim flow As New AccountSignInFlow(agent, agent.GetStatus())
                    flow.ReadString(Connection(pin:=False))
                    ' Trust the stub server leaf
                    Dim probes As New ExchangeCertificateInfo(acc.Fingerprint, False)
                    Dim trustFlow As New AccountSignInFlow(agent, agent.GetStatus(),
                                                           Function(s, c) Task.FromResult(probes))
                    Assert.Null(Await trustFlow.ProbeAsync(acc.Address, CancellationToken.None))
                    trustFlow.TrustTicked(True)

                    acc.RefuseNextRegister("invitation-invalid")
                    Dim invalidOutcome As AccountSignInFlow.Outcome = Await trustFlow.SignInAsync(
                        acc.Address, "carol", AccountSignInFlow.ModeInvitationWord, Secure("Brand-New-Secret-7"),
                        "PC", False, False, False, CancellationToken.None, Secure("Wrong-Word"))
                    Assert.False(invalidOutcome.Succeeded)
                    Assert.Equal(AccountSignInFlow.Field.InvitationWord, invalidOutcome.At)
                    Assert.Equal(ExchangeDeviceText.TableText(ConnectionDiagnosisMessages.InvitationInvalid), invalidOutcome.Refusal)

                    For i As Integer = 1 To 3
                        acc.RefuseNextRegister("rate-limited")
                        Dim rateOutcome As AccountSignInFlow.Outcome = Await trustFlow.SignInAsync(
                            acc.Address, "carol", AccountSignInFlow.ModeInvitationWord, Secure("Brand-New-Secret-7"),
                            "PC", False, False, False, CancellationToken.None, Secure("Wrong-Word"))
                        Assert.False(rateOutcome.Succeeded)
                        Assert.Equal(ExchangeDeviceText.TableText(ConnectionDiagnosisMessages.RateLimited), rateOutcome.Refusal)
                    Next

                    Dim ok As AccountSignInFlow.Outcome = Await trustFlow.SignInAsync(
                        acc.Address, "carol", AccountSignInFlow.ModeInvitationWord, Secure("Brand-New-Secret-7"),
                        "PC", False, False, False, CancellationToken.None, Secure("Club-Shared-Word-42"))
                    Assert.True(ok.Succeeded)
                    Assert.Equal({"carol"}, acc.RegisteredLogins().ToArray())
                    Dim logs As String = rig.Everything()
                    Assert.DoesNotContain("Brand-New-Secret-7", logs)
                    Assert.DoesNotContain("Club-Shared-Word-42", logs)
                End Using
            End Using
        End Using
    End Function

    <Fact>
    Public Async Function First_contact_connection_string_fingerprint_mismatch_names_the_invitation_certificate() As Task
        Using acc As New ExchangeStubAccount()
            Using rig As New ExchangeDeviceAgentTests.Rig()
                Using agent As ExchangeDeviceAgent = rig.NewAgent()
                    Dim named As String = "SHA256:" & New String("A"c, 43)
                    Assert.NotEqual(acc.Fingerprint, named)
                    Dim built As ExchangeConnectionStringResult = ExchangeConnectionString.Build(acc.Address, named, "Test", "alice", "")
                    Assert.True(built.Succeeded, built.Reason)
                    Dim refusal As ExchangeConnectionStringResult = Nothing
                    Dim connString As String = ExchangeConnectionString.Format(built.Value, refusal)
                    Assert.NotNull(connString)
                    Dim flow As New AccountSignInFlow(agent, agent.GetStatus())
                    flow.ReadString(connString)
                    Dim outcome As AccountSignInFlow.Outcome = Await flow.SignInAsync(
                        acc.Address, "alice", AccountSignInFlow.ModePassword, Secure("Not-A-Real-Secret-1"),
                        "PC", False, False, False, CancellationToken.None)
                    Assert.False(outcome.Succeeded)
                    Assert.False(outcome.NeedsTrust)
                    Assert.Equal(AccountSignInFlow.Field.ConnectionString, outcome.At)
                    Assert.StartsWith(ExchangeDeviceText.TableText(ConnectionDiagnosisMessages.CertificateNotNamed), outcome.Refusal)
                    Assert.Contains(named, outcome.Refusal)
                    Assert.Contains(acc.Fingerprint, outcome.Refusal)
                    Assert.Same(ConnectionDiagnosisMessages.CertificateNotNamed, flow.DiagnosisContext().InitialMessage)
                End Using
            End Using
        End Using
    End Function

    <Fact>
    Public Sub The_flow_source_names_no_window_type_and_logs_no_secret()
        For Each line As String In IO.File.ReadAllText(SourcePath()).Split(ChrW(10))
            If line.TrimStart().StartsWith("'", StringComparison.Ordinal) Then Continue For
            Assert.DoesNotContain("System.Windows", line)
            If line.Contains("AppFileLogger") Then
                Assert.DoesNotContain("plain", line)
                Assert.DoesNotContain("secret", line, StringComparison.OrdinalIgnoreCase)
                Assert.DoesNotContain("Password", line, StringComparison.OrdinalIgnoreCase)
            End If
        Next
    End Sub

    Private Shared Function SourcePath() As String
        Dim dir As New IO.DirectoryInfo(AppContext.BaseDirectory)
        While dir IsNot Nothing
            Dim candidate As String = IO.Path.Combine(dir.FullName, "src", "FastMediaSorterCompanion", "Core", "AccountSignInFlow.vb")
            If IO.File.Exists(candidate) Then Return candidate
            dir = dir.Parent
        End While
        Throw New IO.FileNotFoundException("AccountSignInFlow.vb was not found above the test binary.")
    End Function

End Class
