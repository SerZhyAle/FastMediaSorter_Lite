Option Strict On

Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Text
Imports System.Threading
Imports System.Threading.Tasks
Imports FastMediaSorterCompanion
Imports FastMediaSorterCompanion.AppCommands
Imports Sza.AppCommandsKit
Imports Xunit

''' <summary>
''' The account verbs of the command line (ticket FMSWIN-0746): <c>exchange sign-in</c> and <c>exchange sign-out</c> against
''' ExchangeStubAccount, a real TLS server on loopback. What is held here: the certificate is vouched for before the password
''' leaves, another account is left only on <c>--replace</c>, a registration goes by an invitation string, and the secret, the
''' login and the server appear in no answer and no log.
''' </summary>
<Collection("Exchange device host")>
Public Class ExchangeAccountCommandTests

    Private Const OtherPrint As String = "SHA256:AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA"

    Private Shared Function Parse(ParamArray words As String()) As AppParsedCommand
        Dim result As AppCommandParseResult = ParseWithKit(words)
        Assert.True(result.IsParsed, "refused: " & String.Join(" ", words))
        Return result.Parsed
    End Function

    Private Shared Function ParseWithKit(words As String()) As AppCommandParseResult
        Return AppCommandParser.Parse(ShareManagerCommandTable.BuildForParse(), words, AppCommandsProtocol.FmsParseOptions)
    End Function

    Private Shared Function FileWith(rig As ExchangeDeviceAgentTests.Rig, name As String, text As String) As String
        Dim folder As String = rig.Folder & "-cli"
        Directory.CreateDirectory(folder)
        Dim path As String = IO.Path.Combine(folder, name)
        File.WriteAllText(path, text, New UTF8Encoding(False))
        Return path
    End Function

    Private Shared Sub Forget(rig As ExchangeDeviceAgentTests.Rig)
        If Directory.Exists(rig.Folder & "-cli") Then Directory.Delete(rig.Folder & "-cli", True)
    End Sub

    Private Shared Function Run(agent As ExchangeDeviceAgent, ParamArray words As String()) As Task(Of AppCommandResponse)
        Return ShareManagerAccountCli.SignInAsync(agent, Parse(New String() {"exchange", "sign-in"}.Concat(words).ToArray()), "", "r1", AddressOf FirstContact)
    End Function

    ''' <summary>The handshake the running manager makes. The rig's counting transport has no unpinned handshake.</summary>
    Private Shared Function FirstContact(server As String, ct As CancellationToken) As Task(Of ExchangeCertificateInfo)
        Dim address As ExchangeServerAddress = Nothing
        Assert.True(ExchangeServerAddress.TryParse(server, address))
        Return ExchangeTlsTransport.ProbeAsync(address.Host, address.Port, ct)
    End Function

    Private Shared Function Said(response As AppCommandResponse) As String
        Return AppCommandsProtocol.WriteResponseLine(response)
    End Function

    <Fact>
    Public Async Function A_password_from_a_file_signs_the_device_in_and_is_nowhere_afterwards() As Task
        Using acc As New ExchangeStubAccount()
            Using rig As New ExchangeDeviceAgentTests.Rig()
                Using agent As ExchangeDeviceAgent = rig.NewAgent()
                    Try
                        Dim secret As String = FileWith(rig, "pass.txt", ExchangeStubAccount.Password & vbCrLf)
                        Dim answer As AppCommandResponse = Await Run(agent, "--server", acc.Address, "--login", ExchangeStubAccount.Login,
                            "--secret-file", secret, "--fingerprint", acc.Fingerprint, "--device-name", "LAB-1")
                        Assert.Equal(AppExitCode.Done, answer.ExitCode)
                        Assert.Equal("signed-in", AppCommandsProtocol.GetString(answer.Data, "outcome"))
                        Assert.Equal({ExchangeStubAccount.Password}, acc.EnrollPasswordsSeen().ToArray())
                        Assert.Equal({"LAB-1"}, acc.EnrollNamesSeen().ToArray())
                        Assert.True(agent.GetStatus().Configured)
                        Assert.True(agent.Publisher Is Nothing OrElse Not agent.Publisher.Settings.PublishShares, "a command published the shared folders")
                        For Each text As String In {Said(answer), rig.Everything()}
                            Assert.DoesNotContain(ExchangeStubAccount.Password, text)
                        Next
                        Assert.DoesNotContain(acc.Address, Said(answer))
                        Assert.Contains(ExchangeStubAccount.Login, ShareManagerAccountCli.NoticeOf(answer, agent.GetStatus()))

                        ' The same again has nothing to do and contacts nobody.
                        Assert.True(Await ExchangeStubAccount.WaitUntilAsync(Function() ShareManagerAccountCli.IsSignedIn(agent.GetStatus())))
                        Dim attempts As Integer = rig.Transport.Attempts
                        Dim again As AppCommandResponse = Await Run(agent, "--server", acc.Address, "--login", ExchangeStubAccount.Login, "--secret-file", secret)
                        Assert.Equal("already", AppCommandsProtocol.GetString(again.Data, "outcome"))
                        Assert.Equal(attempts, rig.Transport.Attempts)
                        Assert.Equal("", ShareManagerAccountCli.NoticeOf(again, agent.GetStatus()))
                    Finally
                        Forget(rig)
                    End Try
                End Using
            End Using
        End Using
    End Function

    <Theory>
    <InlineData("")>
    <InlineData(OtherPrint)>
    Public Async Function A_certificate_nobody_vouched_for_stops_before_the_password(named As String) As Task
        Using acc As New ExchangeStubAccount()
            Using rig As New ExchangeDeviceAgentTests.Rig()
                Using agent As ExchangeDeviceAgent = rig.NewAgent()
                    Try
                        Dim words As New List(Of String) From {"--server", acc.Address, "--login", ExchangeStubAccount.Login,
                            "--secret-file", FileWith(rig, "pass.txt", ExchangeStubAccount.Password)}
                        If named.Length > 0 Then words.AddRange({"--fingerprint", named})
                        Dim answer As AppCommandResponse = Await Run(agent, words.ToArray())
                        Assert.Equal(AppExitCode.Usage, answer.ExitCode)
                        Assert.Equal(AppCommandReason.UntrustedCert, answer.Reason)
                        Assert.Contains("--fingerprint", answer.Message)
                        Assert.Equal("untrusted", AppCommandsProtocol.GetString(answer.Data, "outcome"))
                        Assert.Equal(acc.Fingerprint, AppCommandsProtocol.GetString(answer.Data, "fingerprint"))
                        Assert.Empty(acc.EnrollPasswordsSeen())
                        Assert.False(agent.GetStatus().Configured)
                    Finally
                        Forget(rig)
                    End Try
                End Using
            End Using
        End Using
    End Function

    <Fact>
    Public Async Function An_invitation_string_registers_a_new_account_and_its_password_meets_the_rule() As Task
        Using acc As New ExchangeStubAccount()
            Using rig As New ExchangeDeviceAgentTests.Rig()
                Using agent As ExchangeDeviceAgent = rig.NewAgent()
                    Try
                        Dim failure As ExchangeConnectionStringResult = Nothing
                        Dim line As String = ExchangeConnectionString.Format(
                            ExchangeConnectionString.Build(acc.Address, acc.Fingerprint, "Test", "", ExchangeStubAccount.Invitation).Value, failure)
                        Dim invitation As String = FileWith(rig, "invitation.txt", line & vbLf)

                        Dim weak As AppCommandResponse = Await Run(agent, "--connection-file", invitation, "--login", "carol",
                                                                "--secret-file", FileWith(rig, "weak.txt", "short"))
                        Assert.Equal(AppExitCode.Usage, weak.ExitCode)
                        Assert.Empty(acc.RegisterPasswordsSeen())

                        Dim nameless As AppCommandResponse = Await Run(agent, "--connection-file", invitation, "--secret-file", FileWith(rig, "p.txt", "Brand-New-Secret-7"))
                        Assert.Equal(AppExitCode.Usage, nameless.ExitCode)
                        Assert.Contains("--login", nameless.Message)

                        Dim answer As AppCommandResponse = Await Run(agent, "--connection-file", invitation, "--login", "carol",
                                                                  "--secret-file", FileWith(rig, "p.txt", "Brand-New-Secret-7"))
                        Assert.Equal(AppExitCode.Done, answer.ExitCode)
                        Assert.Equal("registered", AppCommandsProtocol.GetString(answer.Data, "outcome"))
                        Assert.Equal({"carol"}, acc.RegisteredLogins().ToArray())
                        For Each text As String In {Said(answer), String.Join(vbLf, rig.Log)}
                            Assert.DoesNotContain("Brand-New-Secret-7", text)
                            Assert.DoesNotContain(ExchangeStubAccount.Invitation, text)
                        Next
                    Finally
                        Forget(rig)
                    End Try
                End Using
            End Using
        End Using
    End Function

    <Fact>
    Public Async Function Another_account_is_left_only_on_replace_and_sign_out_ends_it() As Task
        Using acc As New ExchangeStubAccount()
            acc.ExtraLogins.Add("bob")
            Using rig As New ExchangeDeviceAgentTests.Rig()
                Using agent As ExchangeDeviceAgent = rig.NewAgent()
                    Try
                        Dim secret As String = FileWith(rig, "pass.txt", ExchangeStubAccount.Password)
                        Dim first As AppCommandResponse = Await Run(agent, "--server", acc.Address, "--login", "alice", "--secret-file", secret, "--fingerprint", acc.Fingerprint)
                        Assert.Equal(AppExitCode.Done, first.ExitCode)

                        Dim refused As AppCommandResponse = Await Run(agent, "--server", acc.Address, "--login", "bob", "--secret-file", secret, "--fingerprint", acc.Fingerprint)
                        Assert.Equal(AppExitCode.Usage, refused.ExitCode)
                        Assert.Contains("--replace", refused.Message)
                        Assert.DoesNotContain("alice", Said(refused))
                        Assert.Equal("alice", agent.GetStatus().Login)

                        Dim moved As AppCommandResponse = Await Run(agent, "--server", acc.Address, "--login", "bob", "--secret-file", secret, "--fingerprint", acc.Fingerprint, "--replace")
                        Assert.Equal(AppExitCode.Done, moved.ExitCode)
                        Assert.Equal("bob", agent.GetStatus().Login)

                        Dim left As AppCommandResponse = Await ShareManagerAccountCli.SignOutAsync(agent, Parse("exchange", "sign-out", "--yes"), "r2")
                        Assert.Equal("signed-out", AppCommandsProtocol.GetString(left.Data, "outcome"))
                        Assert.False(agent.GetStatus().Configured)
                        Dim nothingLeft As AppCommandResponse = Await ShareManagerAccountCli.SignOutAsync(agent, Parse("exchange", "sign-out", "--yes"), "r3")
                        Assert.Equal(AppExitCode.Done, nothingLeft.ExitCode)
                        Assert.Equal("none", AppCommandsProtocol.GetString(nothingLeft.Data, "outcome"))
                    Finally
                        Forget(rig)
                    End Try
                End Using
            End Using
        End Using
    End Function

    <Fact>
    Public Async Function What_the_server_refused_and_what_never_answered_are_different_exits() As Task
        Using rig As New ExchangeDeviceAgentTests.Rig()
            Using agent As ExchangeDeviceAgent = rig.NewAgent()
                Try
                    Dim secret As String = FileWith(rig, "wrong.txt", "Not-The-Password-1")
                    Dim gone As String
                    Using acc As New ExchangeStubAccount()
                        gone = acc.Address
                        Dim wrong As AppCommandResponse = Await Run(agent, "--server", acc.Address, "--login", "alice", "--secret-file", secret, "--fingerprint", acc.Fingerprint)
                        Assert.Equal(AppExitCode.Failed, wrong.ExitCode)
                        Assert.Equal(AppCommandReason.[Error], wrong.Reason)
                        Assert.DoesNotContain("Not-The-Password-1", Said(wrong))
                    End Using
                    Dim silent As AppCommandResponse = Await Run(agent, "--server", gone, "--login", "alice", "--secret-file", secret)
                    Assert.Equal(AppCommandReason.Network, silent.Reason)
                    Dim noFile As AppCommandResponse = Await Run(agent, "--server", gone, "--login", "alice", "--secret-file", secret & ".missing")
                    Assert.Equal(AppCommandReason.TargetMissing, noFile.Reason)
                    Dim shut As AppCommandResponse = Await Run(Nothing, "--server", gone, "--login", "alice", "--secret-file", secret)
                    Assert.Equal(AppCommandReason.NotRunning, shut.Reason)
                Finally
                    Forget(rig)
                End Try
            End Using
        End Using
    End Function

    <Fact>
    Public Sub A_missing_answer_is_refused_before_anything_starts_and_the_verbs_are_local_only()
        Dim refusal As AppCommandRefusal = Nothing
        Assert.False(ShareManagerAccountCli.ValidateArguments(Parse("exchange", "sign-in", "--server", "host:1", "--secret-file", "C:\p.txt"), refusal))
        Assert.Equal("--login", refusal.OffendingWord)
        Assert.False(ShareManagerAccountCli.ValidateArguments(Parse("exchange", "sign-in", "--server", "host:1", "--login", "a", "--secret-file", "C:\p.txt", "--fingerprint", "abc"), refusal))
        Assert.Equal("--fingerprint", refusal.OffendingWord)
        Assert.True(ShareManagerAccountCli.ValidateArguments(Parse("exchange", "sign-in", "--connection-file", "C:\c.txt", "--secret-file", "C:\p.txt"), refusal))
        Assert.NotNull(ParseWithKit({"exchange", "sign-in", "--secret-file", "C:\p.txt"}).Refusal)
        Assert.NotNull(ParseWithKit({"exchange", "sign-out"}).Refusal)
        For Each verb As String In {ShareManagerAccountCli.SignInVerb, ShareManagerAccountCli.SignOutVerb}
            Dim spec As AppManifestCommand = ShareManagerCommandTable.Build().Find(verb)
            Assert.True(spec.Remote Is Nothing, verb & " is remote: REMOTE-CONTROL rule 7 forbids it")
            Assert.Equal(AppCommandRisk.LeavesMachine, spec.Risk)
            Assert.Equal(verb = ShareManagerAccountCli.SignInVerb, KitCommandTestSupport.OptionOf(spec, "invitation-word-file") IsNot Nothing)
        Next
        Assert.False(ShareManagerAccountCli.ValidateArguments(
            Parse("exchange", "sign-in", "--server", "host:1", "--login", "a", "--secret-file", "C:\p.txt", "--code", "--invitation-word-file", "C:\w.txt"),
            refusal))
        Assert.Equal("--invitation-word-file", refusal.OffendingWord)
    End Sub

    <Fact>
    Public Async Function Shared_invitation_word_file_registers_with_server_or_plain_string_and_enforces_rules() As Task
        Using acc As New ExchangeStubAccount()
            acc.SharedInvitationPassword = "Club-Shared-Word-42"
            Using rig As New ExchangeDeviceAgentTests.Rig()
                Using agent As ExchangeDeviceAgent = rig.NewAgent()
                    Try
                        Dim wordFile As String = FileWith(rig, "word.txt", "Club-Shared-Word-42" & vbLf)
                        Dim passFile As String = FileWith(rig, "pass.txt", "Brand-New-Secret-7" & vbLf)
                        Dim weakFile As String = FileWith(rig, "weak.txt", "short")
                        Dim emptyFile As String = FileWith(rig, "empty.txt", "")

                        Dim weak As AppCommandResponse = Await Run(agent, "--server", acc.Address, "--login", "carol",
                            "--secret-file", weakFile, "--invitation-word-file", wordFile, "--fingerprint", acc.Fingerprint)
                        Assert.Equal(AppExitCode.Usage, weak.ExitCode)
                        Assert.Empty(acc.RegisterPasswordsSeen())

                        Dim missingWord As AppCommandResponse = Await Run(agent, "--server", acc.Address, "--login", "carol",
                            "--secret-file", passFile, "--invitation-word-file", wordFile & ".missing", "--fingerprint", acc.Fingerprint)
                        Assert.Equal(AppCommandReason.TargetMissing, missingWord.Reason)

                        Dim emptyWord As AppCommandResponse = Await Run(agent, "--server", acc.Address, "--login", "carol",
                            "--secret-file", passFile, "--invitation-word-file", emptyFile, "--fingerprint", acc.Fingerprint)
                        Assert.Equal(AppCommandReason.TargetMissing, emptyWord.Reason)

                        Dim failure As ExchangeConnectionStringResult = Nothing
                        Dim invLine As String = ExchangeConnectionString.Format(
                            ExchangeConnectionString.Build(acc.Address, acc.Fingerprint, "Club", "carol", ExchangeStubAccount.Invitation).Value, failure)
                        Dim invFile As String = FileWith(rig, "inv.fmsexch", invLine)
                        Dim both As AppCommandResponse = Await Run(agent, "--connection-file", invFile, "--login", "carol",
                            "--secret-file", passFile, "--invitation-word-file", wordFile)
                        Assert.Equal(AppExitCode.Usage, both.ExitCode)
                        Assert.Contains("--invitation-word-file", both.Message)

                        acc.RefuseNextRegister("invitation-invalid")
                        Dim wrongWord As AppCommandResponse = Await Run(agent, "--server", acc.Address, "--login", "carol",
                            "--secret-file", passFile, "--invitation-word-file", wordFile, "--fingerprint", acc.Fingerprint)
                        Assert.Equal(AppExitCode.Failed, wrongWord.ExitCode)
                        Assert.Equal(AppCommandReason.[Error], wrongWord.Reason)
                        Assert.Equal(ExchangeDeviceText.TableText(ConnectionDiagnosisMessages.InvitationInvalid), wrongWord.Message)

                        acc.RefuseNextRegister("rate-limited")
                        Dim rateLimited As AppCommandResponse = Await Run(agent, "--server", acc.Address, "--login", "carol",
                            "--secret-file", passFile, "--invitation-word-file", wordFile, "--fingerprint", acc.Fingerprint)
                        Assert.Equal(AppExitCode.Failed, rateLimited.ExitCode)
                        Assert.Equal(ExchangeDeviceText.TableText(ConnectionDiagnosisMessages.RateLimited), rateLimited.Message)

                        Dim plainLine As String = ExchangeConnectionString.Format(
                            ExchangeConnectionString.Build(acc.Address, acc.Fingerprint, "Club", "").Value, failure)
                        Dim plainFile As String = FileWith(rig, "plain.fmsexch", plainLine)
                        Dim answer As AppCommandResponse = Await Run(agent, "--connection-file", plainFile, "--login", "carol",
                            "--secret-file", passFile, "--invitation-word-file", wordFile)
                        Assert.Equal(AppExitCode.Done, answer.ExitCode)
                        Assert.Equal("registered", AppCommandsProtocol.GetString(answer.Data, "outcome"))
                        Assert.Equal({"carol"}, acc.RegisteredLogins().ToArray())
                        For Each text As String In {Said(answer), rig.Everything()}
                            Assert.DoesNotContain("Brand-New-Secret-7", text)
                            Assert.DoesNotContain("Club-Shared-Word-42", text)
                        Next
                    Finally
                        Forget(rig)
                    End Try
                End Using
            End Using
        End Using
    End Function

    <Fact>
    Public Async Function Connection_file_refusal_returns_the_specific_input_sentence() As Task
        Using rig As New ExchangeDeviceAgentTests.Rig()
            Using agent As ExchangeDeviceAgent = rig.NewAgent()
                Try
                    Dim passFile As String = FileWith(rig, "pass.txt", ExchangeStubAccount.Password)
                    Dim shareCode As String = FileWith(rig, "share.txt", "FMSSFTP1:x=127.0.0.1:22")
                    Dim urlFile As String = FileWith(rig, "url.txt", "https://media.example.org/#abc")
                    Dim garbageFile As String = FileWith(rig, "bad.txt", "not a server at all")
                    Dim newerFile As String = FileWith(rig, "newer.txt", "FMSEXCH2:x=media.example.org:443")
                    Dim damagedFile As String = FileWith(rig, "damaged.txt", "FMSEXCH1:x=media.example.org:443&i=bad")

                    Dim cases As Tuple(Of String, String)() = {
                        Tuple.Create(shareCode, ExchangeJoinText.InputRefusal(ExchangeConnectionStringReason.NotAString, ExchangeConnectionStringReason.LooksShareCode)),
                        Tuple.Create(urlFile, ExchangeJoinText.InputRefusal(ExchangeConnectionStringReason.NotAString, ExchangeConnectionStringReason.LooksUrl)),
                        Tuple.Create(garbageFile, ExchangeJoinText.InputRefusal(ExchangeConnectionStringReason.NotAString, "")),
                        Tuple.Create(newerFile, ExchangeJoinText.InputRefusal(ExchangeConnectionStringReason.NewerMajor, "")),
                        Tuple.Create(damagedFile, ExchangeJoinText.InputRefusal(ExchangeConnectionStringReason.BadInv, ""))
                    }
                    For Each entry As Tuple(Of String, String) In cases
                        Dim answer As AppCommandResponse = Await Run(agent, "--connection-file", entry.Item1, "--secret-file", passFile)
                        Assert.Equal(AppExitCode.Usage, answer.ExitCode)
                        Assert.Equal(AppCommandReason.BadArgument, answer.Reason)
                        Assert.Equal(entry.Item2, answer.Message)
                    Next
                Finally
                    Forget(rig)
                End Try
            End Using
        End Using
    End Function

    <Fact>
    Public Async Function Exchange_devices_lists_devices_without_network_calls_and_reports_when_stream_is_down() As Task
        Dim noAccount As AppCommandResponse = ShareManagerAccountCli.Devices(Nothing, "d0", offered:=True, configuredOnDisk:=False)
        Assert.Equal(AppExitCode.NotReady, noAccount.ExitCode)
        Assert.Equal(AppCommandReason.TargetMissing, noAccount.Reason)

        Using acc As New ExchangeStubAccount()
            acc.ListEnrolledDevices = True
            acc.Devices.Add("{""deviceId"":""PH-1"",""deviceName"":""Phone-1"",""product"":""fms-android"",""presence"":""online"",""lastSeen"":""2026-12-12T04:00:00Z""}")
            acc.Devices.Add("{""deviceId"":""TAB-2"",""deviceName"":""Tablet-2"",""product"":""fms-android"",""presence"":""offline"",""lastSeen"":""2026-12-11T22:00:00Z""}")
            Using rig As New ExchangeDeviceAgentTests.Rig()
                Using agent As ExchangeDeviceAgent = rig.NewAgent()
                    Try
                        Dim secret As String = FileWith(rig, "pass.txt", ExchangeStubAccount.Password)
                        Dim signedIn As AppCommandResponse = Await Run(agent, "--server", acc.Address, "--login", ExchangeStubAccount.Login,
                                                                    "--secret-file", secret, "--fingerprint", acc.Fingerprint, "--device-name", "LAB-PC")
                        Assert.Equal(AppExitCode.Done, signedIn.ExitCode)
                        Assert.True(Await ExchangeStubAccount.WaitUntilAsync(Function() agent.GetStatus().State = ExchangeAgentState.Online AndAlso
                                                                                        agent.GetFullDirectory().Devices.Count = 3))

                        Dim attemptsBefore As Integer = rig.Transport.Attempts
                        Dim listCountBefore As Integer = acc.CountOf("list")
                        Dim answer As AppCommandResponse = ShareManagerAccountCli.Devices(agent, "d1")
                        Assert.Equal(AppExitCode.Done, answer.ExitCode)
                        Assert.Equal(attemptsBefore, rig.Transport.Attempts)
                        Assert.Equal(listCountBefore, acc.CountOf("list"))
                        Assert.True(AppCommandsProtocol.GetBool(answer.Data, "streamOnline", False))
                        Assert.Equal(ShareManagerCommandTable.ExchangeOnline, AppCommandsProtocol.GetString(answer.Data, "state"))
                        Dim rows As IReadOnlyList(Of AppJsonValue) = answer.Data.Find("devices").Items
                        Assert.Equal(3, rows.Count)
                        Dim first As AppJsonValue = rows(0)
                        Assert.True(AppCommandsProtocol.GetBool(first, "thisDevice", False))
                        Assert.Equal("LAB-PC", AppCommandsProtocol.GetString(first, "name"))
                        Dim second As AppJsonValue = rows(1)
                        Assert.Equal("PH-1", AppCommandsProtocol.GetString(second, "deviceId"))
                        Assert.Equal("fms-android", AppCommandsProtocol.GetString(second, "product"))
                        Assert.True(AppCommandsProtocol.GetBool(second, "online", False))
                        Assert.Equal("2026-12-12T04:00:00Z", AppCommandsProtocol.GetString(second, "lastSeen"))
                        Assert.False(AppCommandsProtocol.GetBool(second, "thisDevice", True))
                        Assert.Contains("Phone-1 - Fast Media Sorter & Organizer for Android (PH-1)", answer.Message)
                        Assert.Contains("Tablet-2 - Fast Media Sorter & Organizer for Android (TAB-2)", answer.Message)
                        For Each text As String In {Said(answer)}
                            Assert.DoesNotContain(acc.Address, text)
                            Assert.DoesNotContain(ExchangeStubAccount.Login, text)
                            Assert.DoesNotContain(ExchangeStubAccount.Password, text)
                        Next

                        acc.RefuseNextHello("rate-limited")
                        acc.DropAll()
                        Assert.True(Await ExchangeStubAccount.WaitUntilAsync(Function() agent.GetStatus().State <> ExchangeAgentState.Online))
                        Dim down As AppCommandResponse = ShareManagerAccountCli.Devices(agent, "d2")
                        Assert.Equal(AppExitCode.Network, down.ExitCode)
                        Assert.Equal(AppCommandReason.Network, down.Reason)
                        Assert.False(AppCommandsProtocol.GetBool(down.Data, "streamOnline", True))
                    Finally
                        Forget(rig)
                    End Try
                End Using
            End Using
        End Using
    End Function

    <Fact>
    Public Async Function Exchange_device_remove_revokes_other_device_and_refuses_self_or_ambiguous_name() As Task
        Using acc As New ExchangeStubAccount()
            acc.ListEnrolledDevices = True
            acc.Devices.Add("{""deviceId"":""DEV-A"",""deviceName"":""Phone-A"",""product"":""fms-android"",""presence"":""online""}")
            acc.Devices.Add("{""deviceId"":""DEV-B"",""deviceName"":""DupName"",""product"":""fms-android"",""presence"":""online""}")
            acc.Devices.Add("{""deviceId"":""DEV-C"",""deviceName"":""DupName"",""product"":""fms-windows"",""presence"":""offline""}")
            Using rig As New ExchangeDeviceAgentTests.Rig()
                Using agent As ExchangeDeviceAgent = rig.NewAgent()
                    Try
                        Dim secret As String = FileWith(rig, "pass.txt", ExchangeStubAccount.Password)
                        Dim signedIn As AppCommandResponse = Await Run(agent, "--server", acc.Address, "--login", ExchangeStubAccount.Login,
                                                                    "--secret-file", secret, "--fingerprint", acc.Fingerprint, "--device-name", "THIS-PC")
                        Assert.Equal(AppExitCode.Done, signedIn.ExitCode)
                        Assert.True(Await ExchangeStubAccount.WaitUntilAsync(Function() agent.GetStatus().State = ExchangeAgentState.Online AndAlso
                                                                                        agent.GetFullDirectory().Devices.Count = 4))
                        Dim ownId As String = agent.GetStatus().DeviceId

                        Dim selfById As AppCommandResponse = Await ShareManagerAccountCli.DeviceRemoveAsync(
                            agent, Parse("exchange", "device-remove", "--device", ownId, "--yes"), "r-self-id")
                        Assert.Equal(AppExitCode.Usage, selfById.ExitCode)
                        Assert.Contains("exchange sign-out", selfById.Message)
                        Assert.Empty(acc.RevokedDevices())

                        Dim selfByName As AppCommandResponse = Await ShareManagerAccountCli.DeviceRemoveAsync(
                            agent, Parse("exchange", "device-remove", "--device", "THIS-PC", "--yes"), "r-self-name")
                        Assert.Equal(AppExitCode.Usage, selfByName.ExitCode)
                        Assert.Contains("exchange sign-out", selfByName.Message)
                        Assert.Empty(acc.RevokedDevices())

                        Dim ambiguous As AppCommandResponse = Await ShareManagerAccountCli.DeviceRemoveAsync(
                            agent, Parse("exchange", "device-remove", "--device", "DupName", "--yes"), "r-dup")
                        Assert.Equal(AppExitCode.Usage, ambiguous.ExitCode)
                        Assert.Contains("DupName - Fast Media Sorter & Organizer for Android (DEV-B)", ambiguous.Message)
                        Assert.Contains("DupName - " & ProductNames.Full & " (DEV-C)", ambiguous.Message)
                        Assert.Empty(acc.RevokedDevices())

                        Dim missing As AppCommandResponse = Await ShareManagerAccountCli.DeviceRemoveAsync(
                            agent, Parse("exchange", "device-remove", "--device", "NoSuchDevice", "--yes"), "r-missing")
                        Assert.Equal(AppExitCode.NotReady, missing.ExitCode)
                        Assert.Equal(AppCommandReason.TargetMissing, missing.Reason)

                        Dim byName As AppCommandResponse = Await ShareManagerAccountCli.DeviceRemoveAsync(
                            agent, Parse("exchange", "device-remove", "--device", "Phone-A", "--yes"), "r-ok-1")
                        Assert.Equal(AppExitCode.Done, byName.ExitCode)
                        Assert.Equal(ShareManagerCommandTable.AccountDeviceRemoved, AppCommandsProtocol.GetString(byName.Data, "outcome"))
                        Assert.Equal("DEV-A", AppCommandsProtocol.GetString(byName.Data, "deviceId"))
                        Assert.True(Await ExchangeStubAccount.WaitUntilAsync(Function() acc.RevokedDevices().Contains("DEV-A")))
                        Assert.False(String.IsNullOrEmpty(ShareManagerAccountCli.NoticeOf(byName, agent.GetStatus())))

                        Dim byId As AppCommandResponse = Await ShareManagerAccountCli.DeviceRemoveAsync(
                            agent, Parse("exchange", "device-remove", "--device", "DEV-B", "--yes"), "r-ok-2")
                        Assert.Equal(AppExitCode.Done, byId.ExitCode)
                        Assert.True(Await ExchangeStubAccount.WaitUntilAsync(Function() acc.RevokedDevices().Contains("DEV-B")))
                    Finally
                        Forget(rig)
                    End Try
                End Using
            End Using
        End Using
    End Function

    <Fact>
    Public Async Function Exchange_password_change_checks_policy_before_sending_and_warns_about_other_devices() As Task
        Using acc As New ExchangeStubAccount()
            Using rig As New ExchangeDeviceAgentTests.Rig()
                Using agent As ExchangeDeviceAgent = rig.NewAgent()
                    Try
                        Dim oldFile As String = FileWith(rig, "old.txt", ExchangeStubAccount.Password & vbLf)
                        Dim weakFile As String = FileWith(rig, "weak.txt", "short")
                        Dim newFile As String = FileWith(rig, "new.txt", "Stronger-Password-2026" & vbLf)
                        Dim wrongOldFile As String = FileWith(rig, "wrong-old.txt", "Wrong-Old-Password-1")

                        Dim signedIn As AppCommandResponse = Await Run(agent, "--server", acc.Address, "--login", ExchangeStubAccount.Login,
                                                                    "--secret-file", oldFile, "--fingerprint", acc.Fingerprint)
                        Assert.Equal(AppExitCode.Done, signedIn.ExitCode)
                        Assert.True(Await ExchangeStubAccount.WaitUntilAsync(Function() agent.GetStatus().State = ExchangeAgentState.Online))

                        Dim framesBeforeWeak As Integer = acc.CountOf("password-change")
                        Dim weak As AppCommandResponse = Await ShareManagerAccountCli.PasswordChangeAsync(
                            agent, Parse("exchange", "password-change", "--secret-file", oldFile, "--new-secret-file", weakFile, "--yes"), "", "pc1")
                        Assert.Equal(AppExitCode.Usage, weak.ExitCode)
                        Assert.Equal(framesBeforeWeak, acc.CountOf("password-change"))

                        Dim wrongOld As AppCommandResponse = Await ShareManagerAccountCli.PasswordChangeAsync(
                            agent, Parse("exchange", "password-change", "--secret-file", wrongOldFile, "--new-secret-file", newFile, "--yes"), "", "pc2")
                        Assert.Equal(AppExitCode.Failed, wrongOld.ExitCode)
                        Assert.Equal(AppCommandReason.[Error], wrongOld.Reason)

                        Dim changed As AppCommandResponse = Await ShareManagerAccountCli.PasswordChangeAsync(
                            agent, Parse("exchange", "password-change", "--secret-file", oldFile, "--new-secret-file", newFile, "--yes"), "", "pc3")
                        Assert.Equal(AppExitCode.Done, changed.ExitCode)
                        Assert.Equal(ShareManagerCommandTable.AccountPasswordChanged, AppCommandsProtocol.GetString(changed.Data, "outcome"))
                        Assert.True(AppCommandsProtocol.GetBool(changed.Data, "otherDevicesSignInAgain", False))
                        Assert.Equal(ExchangePasswordChangeText.Success(), changed.Message)
                        Assert.Equal(changed.Message, ShareManagerAccountCli.NoticeOf(changed, agent.GetStatus()))
                        For Each text As String In {Said(changed), rig.Everything()}
                            Assert.DoesNotContain(ExchangeStubAccount.Password, text)
                            Assert.DoesNotContain("Stronger-Password-2026", text)
                        Next
                    Finally
                        Forget(rig)
                    End Try
                End Using
            End Using
        End Using
    End Function

    <Fact>
    Public Async Function Exchange_account_delete_clears_local_state_only_after_server_confirmation() As Task
        Using acc As New ExchangeStubAccount()
            Using rig As New ExchangeDeviceAgentTests.Rig()
                Using agent As ExchangeDeviceAgent = rig.NewAgent()
                    Try
                        Dim passFile As String = FileWith(rig, "pass.txt", ExchangeStubAccount.Password)
                        Dim wrongFile As String = FileWith(rig, "wrong.txt", "Wrong-Password-1")
                        Dim signedIn As AppCommandResponse = Await Run(agent, "--server", acc.Address, "--login", ExchangeStubAccount.Login,
                                                                    "--secret-file", passFile, "--fingerprint", acc.Fingerprint)
                        Assert.Equal(AppExitCode.Done, signedIn.ExitCode)
                        Assert.True(Await ExchangeStubAccount.WaitUntilAsync(Function() agent.GetStatus().State = ExchangeAgentState.Online))

                        Dim wrong As AppCommandResponse = Await ShareManagerAccountCli.AccountDeleteAsync(
                            agent, Parse("exchange", "account-delete", "--secret-file", wrongFile, "--yes"), "", "ad1")
                        Assert.Equal(AppExitCode.Failed, wrong.ExitCode)
                        Assert.True(agent.GetStatus().Configured)

                        Dim deleted As AppCommandResponse = Await ShareManagerAccountCli.AccountDeleteAsync(
                            agent, Parse("exchange", "account-delete", "--secret-file", passFile, "--yes"), "", "ad2")
                        Assert.Equal(AppExitCode.Done, deleted.ExitCode)
                        Assert.Equal(ShareManagerCommandTable.AccountDeleted, AppCommandsProtocol.GetString(deleted.Data, "outcome"))
                        Assert.True(AppCommandsProtocol.GetBool(deleted.Data, "localCleared", False))
                        Assert.False(agent.GetStatus().Configured)
                        Assert.Equal(deleted.Message, ShareManagerAccountCli.NoticeOf(deleted, agent.GetStatus()))
                        For Each text As String In {Said(deleted), rig.Everything()}
                            Assert.DoesNotContain(ExchangeStubAccount.Password, text)
                        Next
                    Finally
                        Forget(rig)
                    End Try
                End Using
            End Using
        End Using
    End Function

    <Fact>
    Public Async Function Exchange_pairing_code_writes_secret_to_file_only_and_signs_in_a_second_device() As Task
        Using acc As New ExchangeStubAccount()
            Using rig As New ExchangeDeviceAgentTests.Rig()
                Using agent1 As ExchangeDeviceAgent = rig.NewAgent()
                    Try
                        Dim passFile As String = FileWith(rig, "pass.txt", ExchangeStubAccount.Password)
                        Dim signedIn As AppCommandResponse = Await Run(agent1, "--server", acc.Address, "--login", ExchangeStubAccount.Login,
                                                                    "--secret-file", passFile, "--fingerprint", acc.Fingerprint)
                        Assert.Equal(AppExitCode.Done, signedIn.ExitCode)
                        Assert.True(Await ExchangeStubAccount.WaitUntilAsync(Function() agent1.GetStatus().State = ExchangeAgentState.Online))

                        Dim missingFolderOut As String = Path.Combine(rig.Folder & "-cli", "missing-dir", "code.txt")
                        Dim missingDir As AppCommandResponse = Await ShareManagerAccountCli.PairingCodeAsync(
                            agent1, Parse("exchange", "pairing-code", "--out", missingFolderOut), "", "pc0")
                        Assert.Equal(AppExitCode.NotReady, missingDir.ExitCode)
                        Assert.Equal(AppCommandReason.TargetMissing, missingDir.Reason)
                        Assert.Equal(0, acc.CountOf("pairing-request"))

                        Dim existingOut As String = FileWith(rig, "existing.txt", "keep-me")
                        Dim existsRefusal As AppCommandResponse = Await ShareManagerAccountCli.PairingCodeAsync(
                            agent1, Parse("exchange", "pairing-code", "--out", existingOut), "", "pc1")
                        Assert.Equal(AppExitCode.NotReady, existsRefusal.ExitCode)
                        Assert.Equal(AppCommandReason.Exists, existsRefusal.Reason)
                        Assert.Equal("keep-me", File.ReadAllText(existingOut))
                        Assert.Equal(0, acc.CountOf("pairing-request"))

                        Dim codeOut As String = Path.Combine(rig.Folder & "-cli", "pairing-code.txt")
                        Dim created As AppCommandResponse = Await ShareManagerAccountCli.PairingCodeAsync(
                            agent1, Parse("exchange", "pairing-code", "--out", codeOut), "", "pc2")
                        Assert.Equal(AppExitCode.Done, created.ExitCode)
                        Assert.Equal(ShareManagerCommandTable.AccountPairingCodeWritten, AppCommandsProtocol.GetString(created.Data, "outcome"))
                        Assert.Equal("2099-01-01T00:10:00Z", AppCommandsProtocol.GetString(created.Data, "expiresAt"))
                        Assert.Equal(ExchangeStubAccount.PairingCode, File.ReadAllText(codeOut).Trim())
                        Dim notice As String = ShareManagerAccountCli.NoticeOf(created, agent1.GetStatus())
                        Assert.False(String.IsNullOrEmpty(notice))
                        For Each text As String In {Said(created), notice, rig.Everything()}
                            Assert.DoesNotContain(ExchangeStubAccount.PairingCode, text)
                        Next

                        Dim overwritten As AppCommandResponse = Await ShareManagerAccountCli.PairingCodeAsync(
                            agent1, Parse("exchange", "pairing-code", "--out", existingOut, "--overwrite"), "", "pc3")
                        Assert.Equal(AppExitCode.Done, overwritten.ExitCode)
                        Assert.Equal(ExchangeStubAccount.PairingCode, File.ReadAllText(existingOut).Trim())

                        Using rig2 As New ExchangeDeviceAgentTests.Rig()
                            Using agent2 As ExchangeDeviceAgent = rig2.NewAgent()
                                Dim secondSignIn As AppCommandResponse = Await Run(
                                    agent2, "--server", acc.Address, "--login", ExchangeStubAccount.Login,
                                    "--code", "--secret-file", codeOut, "--fingerprint", acc.Fingerprint, "--device-name", "SECOND-PC")
                                Assert.Equal(AppExitCode.Done, secondSignIn.ExitCode)
                                Assert.Equal(ShareManagerCommandTable.AccountSignedIn, AppCommandsProtocol.GetString(secondSignIn.Data, "outcome"))
                                Assert.True(agent2.GetStatus().Configured)
                            End Using
                        End Using
                    Finally
                        Forget(rig)
                    End Try
                End Using
            End Using
        End Using
    End Function

    <Fact>
    Public Sub New_account_page_verbs_are_local_only_and_require_their_options()
        Dim manifest As AppCommandManifest = ShareManagerCommandTable.Build()
        Dim refusal As AppCommandRefusal = Nothing
        refusal = ParseWithKit({"exchange", "device-remove", "--device", "Phone-1"}).Refusal
        Assert.NotNull(refusal)
        Assert.Equal("--yes", refusal.OffendingWord)
        refusal = ParseWithKit({"exchange", "password-change", "--secret-file", "C:\o.txt", "--new-secret-file", "C:\n.txt"}).Refusal
        Assert.NotNull(refusal)
        Assert.Equal("--yes", refusal.OffendingWord)
        refusal = ParseWithKit({"exchange", "account-delete", "--secret-file", "C:\p.txt"}).Refusal
        Assert.NotNull(refusal)
        Assert.Equal("--yes", refusal.OffendingWord)
        Assert.False(ShareManagerAccountCli.ValidateArguments(Parse("exchange", "pairing-code", "--out", " "), refusal))
        Assert.Equal("--out", refusal.OffendingWord)
        Dim devSpec As AppManifestCommand = manifest.Find(ShareManagerAccountCli.DevicesVerb)
        Assert.True(devSpec.Remote Is Nothing)
        Assert.Equal(AppCommandRisk.ReadsUserData, devSpec.Risk)
        Assert.Equal("refuse", devSpec.ColdStart)
        For Each verb As String In {ShareManagerAccountCli.DeviceRemoveVerb, ShareManagerAccountCli.PasswordChangeVerb,
                                    ShareManagerAccountCli.AccountDeleteVerb, ShareManagerAccountCli.PairingCodeVerb,
                                    ShareManagerAccountCli.LinkVerb, ShareManagerAccountCli.ModeVerb}
            Dim spec As AppManifestCommand = manifest.Find(verb)
            Assert.True(spec.Remote Is Nothing, verb & " must stay local-only")
            Assert.Equal(AppCommandRisk.LeavesMachine, spec.Risk)
            Assert.Equal("start", spec.ColdStart)
        Next
    End Sub

    <Fact>
    Public Async Function Sign_in_accepts_secret_stdin_and_rejects_blank_or_combined() As Task
        Using acc As New ExchangeStubAccount()
            Using rig As New ExchangeDeviceAgentTests.Rig()
                Using agent As ExchangeDeviceAgent = rig.NewAgent()
                    Dim blank As AppCommandResponse = Await ShareManagerAccountCli.SignInAsync(
                        agent, Parse("exchange", "sign-in", "--server", acc.Address, "--login", ExchangeStubAccount.Login, "--secret-stdin"),
                        "", "stdin-blank", AddressOf FirstContact, readStdin:=Function() "  " & vbLf)
                    Assert.Equal(AppExitCode.Usage, blank.ExitCode)
                    Assert.Equal(AppCommandReason.BadArgument, blank.Reason)

                    Dim ok As AppCommandResponse = Await ShareManagerAccountCli.SignInAsync(
                        agent, Parse("exchange", "sign-in", "--server", acc.Address, "--login", ExchangeStubAccount.Login,
                                     "--secret-stdin", "--fingerprint", acc.Fingerprint),
                        "", "stdin-ok", AddressOf FirstContact, readStdin:=Function() ExchangeStubAccount.Password & vbCrLf)
                    Assert.Equal(AppExitCode.Done, ok.ExitCode)
                    Assert.Equal("signed-in", AppCommandsProtocol.GetString(ok.Data, "outcome"))
                    Assert.DoesNotContain(ExchangeStubAccount.Password, Said(ok))
                    Assert.NotNull(ParseWithKit({"exchange", "sign-in", "--server", acc.Address, "--login", "alice",
                                                            "--secret-file", "p.txt", "--secret-stdin"}).Refusal)
                End Using
            End Using
        End Using
    End Function

    <Fact>
    Public Async Function Exchange_link_and_mode_enforce_safety_bounds_and_never_leak_secret() As Task
        Dim tmpDir As String = Path.Combine(Path.GetTempPath(), "fmswin-1320-sm-" & Guid.NewGuid().ToString("N"))
        Directory.CreateDirectory(tmpDir)
        Try
            Dim missingParent As String = Path.Combine(tmpDir, "missing-dir", "link.fmslink")
            Dim outMissing As AppCommandResponse = Await ShareManagerAccountCli.LinkAsync(
                Nothing, Parse("exchange", "link", "--out", missingParent), tmpDir, "l1")
            Assert.Equal(AppExitCode.NotReady, outMissing.ExitCode)
            Assert.Equal(AppCommandReason.TargetMissing, outMissing.Reason)

            Dim existing As String = Path.Combine(tmpDir, "existing.fmslink")
            File.WriteAllText(existing, "keep")
            Dim outExists As AppCommandResponse = Await ShareManagerAccountCli.LinkAsync(
                Nothing, Parse("exchange", "link", "--out", existing), tmpDir, "l2")
            Assert.Equal(AppExitCode.NotReady, outExists.ExitCode)
            Assert.Equal(AppCommandReason.Exists, outExists.Reason)
            Assert.Equal("keep", File.ReadAllText(existing))

            Dim fromMissing As AppCommandResponse = Await ShareManagerAccountCli.LinkAsync(
                Nothing, Parse("exchange", "link", "--from", Path.Combine(tmpDir, "missing.fmslink")), tmpDir, "l3")
            Assert.Equal(AppExitCode.NotReady, fromMissing.ExitCode)
            Assert.Equal(AppCommandReason.TargetMissing, fromMissing.Reason)

            Dim expiredPath As String = Path.Combine(tmpDir, "expired.fmslink")
            Dim lid As String = ExchangeCircleCrypto.EncodeBase64Url(New Byte(ExchangeCircleConstants.LinkIdBytes - 1) {})
            Dim ik As String = ExchangeCircleCrypto.EncodeBase64Url(New Byte(ExchangeCircleConstants.HashBytes - 1) {})
            Dim inviterId As String = ExchangeIds.NewId()
            Using secret As ExchangeCircleSecretHolder = ExchangeCircleSecretHolder.FromBytes(New Byte(ExchangeCircleConstants.LinkSecretBytes - 1) {})
                Dim linkVal As New ExchangeLinkStringValue(
                    ExchangeLinkTransport.Server, "127.0.0.1:443", OtherPrint,
                    "alice", "ABCD2345", lid, secret, inviterId, ik, DateTimeOffset.UtcNow.ToUnixTimeSeconds() - 60)
                Dim fmtErr As ExchangeLinkStringResult = Nothing
                Dim formatted As String = ExchangeLinkString.Format(linkVal, fmtErr)
                Assert.NotNull(formatted)
                File.WriteAllText(expiredPath, formatted)
            End Using
            Dim fromExpired As AppCommandResponse = Await ShareManagerAccountCli.LinkAsync(
                Nothing, Parse("exchange", "link", "--from", expiredPath), tmpDir, "l4")
            Assert.Equal(AppExitCode.Usage, fromExpired.ExitCode)
            Assert.Equal(AppCommandReason.BadArgument, fromExpired.Reason)

            Dim strictTarget As String = Path.Combine(tmpDir, "strict.fmslink")
            Dim writeRefusal As ExchangeLinkStringResult = Nothing
            Using secret As ExchangeCircleSecretHolder = ExchangeCircleSecretHolder.FromBytes(New Byte(ExchangeCircleConstants.LinkSecretBytes - 1) {})
                Dim freshVal As New ExchangeLinkStringValue(
                    ExchangeLinkTransport.Server, "127.0.0.1:443", OtherPrint,
                    "alice", "ABCD2345", lid, secret, inviterId, ik, DateTimeOffset.UtcNow.ToUnixTimeSeconds() + 600)
                Assert.True(ExchangeLinkString.TryWriteFileStrict(strictTarget, freshVal, False, writeRefusal))
                Assert.False(ExchangeLinkString.TryWriteFileStrict(strictTarget, freshVal, False, writeRefusal))
                Assert.Equal(ExchangeLinkStringReason.FileExists, writeRefusal.Reason)
                Assert.False(ExchangeLinkString.TryWriteFileStrict(missingParent, freshVal, True, writeRefusal))
                Assert.Equal(ExchangeLinkStringReason.ParentMissing, writeRefusal.Reason)
            End Using
            Assert.Equal(8, ExchangeCircleCrypto.LogTag(lid).Length)

            Dim refusal As AppCommandRefusal = Nothing
            Assert.False(ShareManagerAccountCli.ValidateArguments(Parse("exchange", "mode", "personal"), refusal))
            Assert.Equal("--yes", refusal.OffendingWord)
            Assert.True(ShareManagerAccountCli.ValidateArguments(Parse("exchange", "mode", "strict"), refusal))

            Dim mem As New ExchangeDeviceAgentTests.MemoryPort()
            Dim store As New ExchangeRegistryAccessModeStore(ExchangeCommandProgram.ShareManager, mem)
            Dim personal As AppCommandResponse = ShareManagerAccountCli.Mode(Parse("exchange", "mode", "personal", "--yes"), "m1", store)
            Assert.Equal(AppExitCode.Done, personal.ExitCode)
            Assert.Equal("personal", AppCommandsProtocol.GetString(personal.Data, "mode"))
            Assert.True(AppCommandsProtocol.GetBool(personal.Data, "changed", False))
            Assert.False(String.IsNullOrEmpty(ShareManagerAccountCli.NoticeOf(personal, Nothing)))

            Dim same As AppCommandResponse = ShareManagerAccountCli.Mode(Parse("exchange", "mode", "personal", "--yes"), "m2", store)
            Assert.False(AppCommandsProtocol.GetBool(same.Data, "changed", True))
            Assert.Equal("", ShareManagerAccountCli.NoticeOf(same, Nothing))

            Dim backStrict As AppCommandResponse = ShareManagerAccountCli.Mode(Parse("exchange", "mode", "strict"), "m3", store)
            Assert.Equal("strict", AppCommandsProtocol.GetString(backStrict.Data, "mode"))
            Assert.True(AppCommandsProtocol.GetBool(backStrict.Data, "changed", False))
            Assert.Equal(RemoteControlAccessMode.Strict, store.Mode)
        Finally
            Try
                Directory.Delete(tmpDir, True)
            Catch
            End Try
        End Try
    End Function

    <Fact>
    Public Sub Exchange_devices_data_adds_linked_flag_without_leaking_secrets()
        Dim status As New ExchangeDeviceStatus(True, ExchangeAgentState.Online, "SELF-1", Array.Empty(Of String)(), "", "", "", "", ExchangeCertificateKind.CaSigned, "")
        Dim devices As ExchangeDeviceRecord() = {
            New ExchangeDeviceRecord("{}", "SELF-1", "PC-1", "fms-windows", "1.0", "windows", Array.Empty(Of String)(), "online", ""),
            New ExchangeDeviceRecord("{}", "PH-1", "Phone-1", "fms-android", "1.0", "android", Array.Empty(Of String)(), "online", "")
        }
        Dim data As AppJsonValue = ShareManagerAccountCli.DevicesData(status, devices)
        Dim rows As IReadOnlyList(Of AppJsonValue) = data.Find("devices").Items
        Assert.Equal(2, rows.Count)
        For Each row As AppJsonValue In rows
            Assert.False(AppCommandsProtocol.GetBool(row, "linked", True))
            Assert.Null(row.Find("circleEpoch"))
            Assert.Null(row.Find("circleSecret"))
            Assert.Null(row.Find("deviceToken"))
        Next
        Dim text As String = ShareManagerAccountCli.FormatDevicesMessage(rows.Count, data)
        Assert.Contains("PC-1 - " & ProductNames.Full & " (SELF-1)", text)
        Assert.Contains("Phone-1 - Fast Media Sorter & Organizer for Android (PH-1)", text)
        Assert.Equal("Phone (Work) - Fast Media Sorter & Organizer for Android",
                     ShareManagerAccountCli.FormatDeviceWithProgram("Phone (Work)", "fms-android"))
        Assert.Equal("Custom - custom-slug",
                     ShareManagerAccountCli.FormatDeviceWithProgram("Custom", "custom-slug"))
        Assert.Equal("Fast Media Sorter & Organizer for Android",
                     ShareManagerAccountCli.FormatDeviceWithProgram("fms-android", "fms-android"))
    End Sub

End Class
