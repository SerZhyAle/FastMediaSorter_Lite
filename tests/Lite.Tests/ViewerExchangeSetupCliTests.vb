#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.IO
Imports System.Threading
Imports System.Threading.Tasks
Imports fmsl.AppCommands
Imports Sza.AppCommandsKit
Imports Xunit

''' <summary>
''' Unit and stub-server tests for the viewer's local-only exchange account and setup commands (ticket FMSWIN-0876).
''' Covers <see cref="ViewerCommandTable"/> declarations, <see cref="ViewerExchangeAccountCli"/>, and <see cref="ViewerSetupCli"/>.
''' </summary>
Public NotInheritable Class ViewerExchangeSetupCliTests

    Private NotInheritable Class MemSettings
        Implements IExchangeSettingsPort

        Private ReadOnly _values As New Dictionary(Of String, String)(StringComparer.Ordinal)

        Public Function GetValue(name As String) As String Implements IExchangeSettingsPort.GetValue
            Dim v As String = Nothing
            Return If(_values.TryGetValue(name, v), v, String.Empty)
        End Function

        Public Sub SetValue(name As String, value As String) Implements IExchangeSettingsPort.SetValue
            _values(name) = value
        End Sub

        Public Sub DeleteValue(name As String) Implements IExchangeSettingsPort.DeleteValue
            _values.Remove(name)
        End Sub
    End Class

    Private Shared Function Manifest() As AppCommandManifest
        Return ViewerCommandTable.Build()
    End Function

    Private Shared Function ParseValid(ParamArray args As String()) As AppParsedCommand
        Dim result As AppCommandParseResult = AppCommandParser.Parse(Manifest(), args, AppCommandsProtocol.FmsParseOptions)
        Assert.True(result.IsParsed)
        Assert.NotNull(result.Parsed)
        Return result.Parsed
    End Function

    <Fact>
    Public Sub Manifest_DeclaresSevenLocalAccountAndSetupVerbsInVersion114()
        Dim manifest As AppCommandManifest = ViewerExchangeSetupCliTests.Manifest()
        Assert.Equal("1.21", manifest.CliVersion)
        Assert.Equal("1.14", ViewerCommandTable.AccountSetupSince)
        Assert.Equal("1.17", ViewerCommandTable.PersonalModeSince)

        Assert.NotNull(manifest.Find("exchange sign-in").FindOption("code"))
        Assert.NotNull(manifest.Find("exchange sign-in").FindOption("secret-stdin"))

        Dim verbs As String() = {
            "exchange sign-in", "exchange sign-out",
            "setup allow-commands", "setup listen", "setup grant", "setup revoke", "setup status"
        }
        For Each name As String In verbs
            Dim spec As AppManifestCommand = manifest.Find(name)
            Assert.NotNull(spec)
            Assert.Equal("1.14", spec.Since)
            Assert.Null(spec.Remote)
        Next

        For Each name As String In {"exchange devices", "exchange device-remove", "exchange link", "exchange mode"}
            Dim spec As AppManifestCommand = manifest.Find(name)
            Assert.NotNull(spec)
            Assert.Equal("1.17", spec.Since)
            Assert.Null(spec.Remote)
        Next

        Dim setupGrant As AppManifestCommand = manifest.Find("setup grant")
        Dim classArg As AppManifestArg = Nothing
        Dim verbArg As AppManifestArg = Nothing
        For Each a As AppManifestArg In setupGrant.Args
            If a.Name = "class" Then classArg = a
            If a.Name = "verb" Then verbArg = a
        Next
        Assert.NotNull(classArg)
        Assert.NotNull(verbArg)
        Assert.Contains("safe", classArg.Values)
        Assert.Contains("status", verbArg.Values)
    End Sub

    <Fact>
    Public Sub ViewerCommandTable_IgnoresBusyIncludesSetupStatusOnly()
        Assert.True(ViewerCommandTable.IgnoresBusy("setup status"))
        Assert.False(ViewerCommandTable.IgnoresBusy("setup listen"))
        Assert.False(ViewerCommandTable.IgnoresBusy("setup grant"))
        Assert.False(ViewerCommandTable.IgnoresBusy("exchange sign-in"))
        Assert.False(ViewerCommandTable.IgnoresBusy("exchange sign-out"))
    End Sub

    <Fact>
    Public Sub AccountCli_ValidateArguments_EnforcesServerLoginFingerprintAndYes()
        Dim missingLogin As AppParsedCommand = ParseValid("exchange", "sign-in", "--server", "127.0.0.1:443", "--secret-file", "p.txt")
        Dim refusal As AppCommandRefusal = Nothing
        Assert.False(ViewerExchangeAccountCli.ValidateArguments(missingLogin, refusal))
        Assert.Equal("--login", AppCommandsProtocol.NormalizeOffendingWord(refusal))

        Dim badServer As AppParsedCommand = ParseValid("exchange", "sign-in", "--server", "not-a-host", "--login", "alice", "--secret-file", "p.txt")
        Assert.False(ViewerExchangeAccountCli.ValidateArguments(badServer, refusal))
        Assert.Equal("--server", AppCommandsProtocol.NormalizeOffendingWord(refusal))

        Dim badFp As AppParsedCommand = ParseValid("exchange", "sign-in", "--server", "127.0.0.1:443", "--login", "alice", "--secret-file", "p.txt", "--fingerprint", "bad")
        Assert.False(ViewerExchangeAccountCli.ValidateArguments(badFp, refusal))
        Assert.Equal("--fingerprint", AppCommandsProtocol.NormalizeOffendingWord(refusal))

        Dim signOutLoginWithoutServer As AppParsedCommand = ParseValid("exchange", "sign-out", "--login", "alice", "--yes")
        Assert.False(ViewerExchangeAccountCli.ValidateArguments(signOutLoginWithoutServer, refusal))
        Assert.Equal("--server", AppCommandsProtocol.NormalizeOffendingWord(refusal))

        Dim validSignIn As AppParsedCommand = ParseValid("exchange", "sign-in", "--server", "127.0.0.1:443", "--login", "alice", "--secret-file", "p.txt")
        Assert.True(ViewerExchangeAccountCli.ValidateArguments(validSignIn, refusal))
        Assert.Null(refusal)

        Dim codeWithWord As AppParsedCommand = ParseValid("exchange", "sign-in", "--server", "127.0.0.1:443", "--login", "alice",
                                                       "--secret-file", "c.txt", "--code", "--invitation-word-file", "w.txt")
        Assert.False(ViewerExchangeAccountCli.ValidateArguments(codeWithWord, refusal))
        Assert.Equal("--invitation-word-file", AppCommandsProtocol.NormalizeOffendingWord(refusal))

        Dim validCodeSignIn As AppParsedCommand = ParseValid("exchange", "sign-in", "--server", "127.0.0.1:443", "--login", "alice",
                                                          "--secret-file", "c.txt", "--code")
        Assert.True(ViewerExchangeAccountCli.ValidateArguments(validCodeSignIn, refusal))
        Assert.Null(refusal)
    End Sub

    <Fact>
    Public Async Function SignInAsync_ReturnsTargetMissingWhenSecretFileMissing() As Task
        Dim tmpDir As String = Path.Combine(Path.GetTempPath(), "fmswin-0876-" & Guid.NewGuid().ToString("N"))
        Directory.CreateDirectory(tmpDir)
        Try
            Dim parsed As AppParsedCommand = ParseValid("exchange", "sign-in", "--server", "127.0.0.1:443", "--login", "alice", "--secret-file", "missing.txt")
            Dim ports As New ExchangeConsumerPorts With {
                .Entries = New ExchangeEntryStore(New MemSettings(), Path.Combine(tmpDir, "entries")),
                .Transport = ExchangeTlsTransport.Instance
            }
            Dim response As AppCommandResponse = Await ViewerExchangeAccountCli.SignInAsync(parsed, tmpDir, "req-1", ports, offered:=True)
            Assert.Equal(AppExitCode.NotReady, response.ExitCode)
            Assert.Equal(AppCommandReason.TargetMissing, response.Reason)
            Assert.False(ViewerExchangeAccountCli.Changed(response))
        Finally
            Try
                Directory.Delete(tmpDir, True)
            Catch
            End Try
        End Try
    End Function

    <Fact>
    Public Async Function SignInAsync_UntrustedCertificateRefusesWithoutSendingPassword() As Task
        Dim tmpDir As String = Path.Combine(Path.GetTempPath(), "fmswin-0876-" & Guid.NewGuid().ToString("N"))
        Directory.CreateDirectory(tmpDir)
        Dim secretPath As String = Path.Combine(tmpDir, "secret.txt")
        File.WriteAllText(secretPath, "CorrectHorseBattery1!")
        Dim receivedFrames As Integer = 0
        Try
            Using srv As New ExchangeStubTlsServer(Async Function(c)
                                                       Await c.ReadAsync()
                                                       Interlocked.Increment(receivedFrames)
                                                   End Function)
                Dim parsed As AppParsedCommand = ParseValid("exchange", "sign-in", "--server", srv.Address, "--login", "alice", "--secret-file", secretPath)
                Dim ports As New ExchangeConsumerPorts With {
                    .Entries = New ExchangeEntryStore(New MemSettings(), Path.Combine(tmpDir, "entries")),
                    .Transport = ExchangeTlsTransport.Instance
                }
                Dim response As AppCommandResponse = Await ViewerExchangeAccountCli.SignInAsync(parsed, tmpDir, "req-2", ports, offered:=True)
                Assert.Equal(AppExitCode.Usage, response.ExitCode)
                Assert.Equal(AppCommandReason.UntrustedCert, response.Reason)
                Assert.NotNull(response.Data)
                Assert.Equal(ViewerCommandTable.AccountUntrusted, AppCommandsProtocol.GetString(response.Data, "outcome"))
                Assert.Equal(srv.Fingerprint, AppCommandsProtocol.GetString(response.Data, "fingerprint"))
                Assert.Equal(0, Volatile.Read(receivedFrames))
                Assert.False(ViewerExchangeAccountCli.Changed(response))
            End Using
        Finally
            Try
                Directory.Delete(tmpDir, True)
            Catch
            End Try
        End Try
    End Function

    <Fact>
    Public Async Function SignInAsync_ValidPinnedEnrollStoresEntryAndRepeatsAlreadyWithoutReplace() As Task
        Dim tmpDir As String = Path.Combine(Path.GetTempPath(), "fmswin-0876-" & Guid.NewGuid().ToString("N"))
        Directory.CreateDirectory(tmpDir)
        Dim secretPath As String = Path.Combine(tmpDir, "secret.txt")
        File.WriteAllText(secretPath, "CorrectHorseBattery1!")
        Dim settings As New MemSettings()
        Dim entriesDir As String = Path.Combine(tmpDir, "entries")
        Try
            Using srv As New ExchangeStubTlsServer(Async Function(c)
                                                       Dim frame As ExchangeEnvelope = Await c.ReadAsync()
                                                       If frame IsNot Nothing AndAlso frame.Is("enroll") Then
                                                           Await c.WriteAsync(New ExchangeEnvelope("enrolled").SetText("deviceToken", ExchangeWireTestKit.TokenOf("T"c)))
                                                           c.Authenticated()
                                                       End If
                                                   End Function)
                Dim ports As New ExchangeConsumerPorts With {
                    .Entries = New ExchangeEntryStore(settings, entriesDir),
                    .Transport = ExchangeTlsTransport.Instance,
                    .MachineName = Function() "STAGE-VM",
                    .ProductVersion = "1.0.0"
                }
                Dim parsed As AppParsedCommand = ParseValid("exchange", "sign-in", "--server", srv.Address, "--login", "alice",
                                                         "--secret-file", secretPath, "--fingerprint", srv.Fingerprint)
                Dim first As AppCommandResponse = Await ViewerExchangeAccountCli.SignInAsync(parsed, tmpDir, "req-3a", ports, offered:=True)
                Assert.Equal(AppExitCode.Done, first.ExitCode)
                Assert.NotNull(first.Data)
                Assert.Equal(ViewerCommandTable.AccountSignedIn, AppCommandsProtocol.GetString(first.Data, "outcome"))
                Assert.True(ViewerExchangeAccountCli.Changed(first))
                Assert.Single(ports.Entries.Load())

                Dim second As AppCommandResponse = Await ViewerExchangeAccountCli.SignInAsync(parsed, tmpDir, "req-3b", ports, offered:=True)
                Assert.Equal(AppExitCode.Done, second.ExitCode)
                Assert.NotNull(second.Data)
                Assert.Equal(ViewerCommandTable.AccountAlready, AppCommandsProtocol.GetString(second.Data, "outcome"))
                Assert.False(ViewerExchangeAccountCli.Changed(second))
            End Using
        Finally
            Try
                Directory.Delete(tmpDir, True)
            Catch
            End Try
        End Try
    End Function

    <Fact>
    Public Async Function SignInAsync_OneTimeCodeEnrollsWithoutPasswordAndNeverLeaksCode() As Task
        Dim tmpDir As String = Path.Combine(Path.GetTempPath(), "fmswin-1272-" & Guid.NewGuid().ToString("N"))
        Directory.CreateDirectory(tmpDir)
        Dim codePath As String = Path.Combine(tmpDir, "code.txt")
        File.WriteAllText(codePath, "  abcd2345" & vbLf)
        Dim settings As New MemSettings()
        Dim entriesDir As String = Path.Combine(tmpDir, "entries")
        Dim logs As New List(Of String)()
        Dim enrollCount As Integer = 0
        Dim seenLogin As String = Nothing
        Dim seenPassword As String = Nothing
        Dim seenCode As String = Nothing
        Try
            Using srv As New ExchangeStubTlsServer(Async Function(c)
                                                       Dim frame As ExchangeEnvelope = Await c.ReadAsync()
                                                       If frame IsNot Nothing AndAlso frame.Is("enroll") Then
                                                           Interlocked.Increment(enrollCount)
                                                           seenLogin = frame.Text("login")
                                                           seenPassword = frame.Text("password")
                                                           seenCode = frame.Text("pairingCode")
                                                           Await c.WriteAsync(New ExchangeEnvelope("enrolled").SetText("deviceToken", ExchangeWireTestKit.TokenOf("C"c)))
                                                           c.Authenticated()
                                                       End If
                                                   End Function)
                Dim ports As New ExchangeConsumerPorts With {
                    .Entries = New ExchangeEntryStore(settings, entriesDir),
                    .Transport = ExchangeTlsTransport.Instance,
                    .MachineName = Function() "STAGE-VM",
                    .ProductVersion = "1.0.0",
                    .Log = Sub(line) logs.Add(line)
                }
                Dim parsed As AppParsedCommand = ParseValid("exchange", "sign-in", "--server", srv.Address, "--login", "alice",
                                                         "--secret-file", codePath, "--code", "--fingerprint", srv.Fingerprint)
                Dim first As AppCommandResponse = Await ViewerExchangeAccountCli.SignInAsync(parsed, tmpDir, "req-code-1", ports, offered:=True)
                Assert.Equal(AppExitCode.Done, first.ExitCode)
                Assert.NotNull(first.Data)
                Assert.Equal(ViewerCommandTable.AccountSignedIn, AppCommandsProtocol.GetString(first.Data, "outcome"))
                Assert.True(ViewerExchangeAccountCli.Changed(first))
                Assert.Equal(1, Volatile.Read(enrollCount))
                Assert.Equal("alice", seenLogin)
                Assert.Equal(String.Empty, seenPassword)
                Assert.Equal("ABCD2345", seenCode)
                Assert.Single(ports.Entries.Load())

                Dim combined As String = AppCommandsProtocol.WriteResponseLine(first) & vbLf & String.Join(vbLf, logs)
                Assert.DoesNotContain("abcd2345", combined, StringComparison.OrdinalIgnoreCase)

                Dim second As AppCommandResponse = Await ViewerExchangeAccountCli.SignInAsync(parsed, tmpDir, "req-code-2", ports, offered:=True)
                Assert.Equal(AppExitCode.Done, second.ExitCode)
                Assert.Equal(ViewerCommandTable.AccountAlready, AppCommandsProtocol.GetString(second.Data, "outcome"))
                Assert.Equal(1, Volatile.Read(enrollCount))
            End Using
        Finally
            Try
                Directory.Delete(tmpDir, True)
            Catch
            End Try
        End Try
    End Function

    <Fact>
    Public Async Function SignInAsync_ExpiredOrUsedOneTimeCodeReturnsPlainSentenceAndStoresNothing() As Task
        Dim tmpDir As String = Path.Combine(Path.GetTempPath(), "fmswin-1272-" & Guid.NewGuid().ToString("N"))
        Directory.CreateDirectory(tmpDir)
        Dim codePath As String = Path.Combine(tmpDir, "code.txt")
        File.WriteAllText(codePath, "EXPD9999" & vbLf)
        Try
            Using srv As New ExchangeStubTlsServer(Async Function(c)
                                                       Dim frame As ExchangeEnvelope = Await c.ReadAsync()
                                                       If frame IsNot Nothing AndAlso frame.Is("enroll") Then
                                                           Await c.WriteAsync(New ExchangeEnvelope("refused").SetText("reason", "bad-credentials"))
                                                       End If
                                                   End Function)
                Dim ports As New ExchangeConsumerPorts With {
                    .Entries = New ExchangeEntryStore(New MemSettings(), Path.Combine(tmpDir, "entries")),
                    .Transport = ExchangeTlsTransport.Instance,
                    .MachineName = Function() "STAGE-VM",
                    .ProductVersion = "1.0.0"
                }
                Dim parsed As AppParsedCommand = ParseValid("exchange", "sign-in", "--server", srv.Address, "--login", "alice",
                                                         "--secret-file", codePath, "--code", "--fingerprint", srv.Fingerprint)
                Dim response As AppCommandResponse = Await ViewerExchangeAccountCli.SignInAsync(parsed, tmpDir, "req-code-exp", ports, offered:=True)
                Assert.Equal(AppExitCode.Failed, response.ExitCode)
                Assert.Equal(AppCommandReason.[Error], response.Reason)
                Assert.False(ViewerExchangeAccountCli.Changed(response))
                Assert.Empty(ports.Entries.Load())
                Assert.DoesNotContain("EXPD9999", AppCommandsProtocol.WriteResponseLine(response), StringComparison.OrdinalIgnoreCase)

                Dim expected As String = ExchangeEntryText.TableText(ConnectionDiagnosisMessages.BadCredentialsCode)
                Dim passwordSentence As String = ExchangeEntryText.TableText(ConnectionDiagnosisMessages.BadCredentials)
                Assert.Equal(expected, response.Message)
                Assert.NotEqual(passwordSentence, response.Message)
            End Using
        Finally
            Try
                Directory.Delete(tmpDir, True)
            Catch
            End Try
        End Try
    End Function

    <Fact>
    Public Async Function SignInAsync_CodeRejectsInvitationStringAndBlankSecretFile() As Task
        Dim tmpDir As String = Path.Combine(Path.GetTempPath(), "fmswin-1272-" & Guid.NewGuid().ToString("N"))
        Directory.CreateDirectory(tmpDir)
        Dim codePath As String = Path.Combine(tmpDir, "code.txt")
        Dim blankPath As String = Path.Combine(tmpDir, "blank.txt")
        Dim invPath As String = Path.Combine(tmpDir, "inv.fmsexch")
        File.WriteAllText(codePath, "ABCD2345" & vbLf)
        File.WriteAllText(blankPath, "   " & vbLf)
        Dim dummyFp As String = "SHA256:AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA"
        Dim built As ExchangeConnectionStringResult = ExchangeConnectionString.Build("127.0.0.1:443", dummyFp, "Test", "alice", "INVITATIONCODE1234567A")
        Assert.True(built.Succeeded)
        Dim fmtFailure As ExchangeConnectionStringResult = Nothing
        File.WriteAllText(invPath, ExchangeConnectionString.Format(built.Value, fmtFailure) & vbLf)
        Try
            Dim ports As New ExchangeConsumerPorts With {
                .Entries = New ExchangeEntryStore(New MemSettings(), Path.Combine(tmpDir, "entries")),
                .Transport = ExchangeTlsTransport.Instance
            }

            Dim withInv As AppParsedCommand = ParseValid("exchange", "sign-in", "--connection-file", invPath, "--secret-file", codePath, "--code")
            Dim invResp As AppCommandResponse = Await ViewerExchangeAccountCli.SignInAsync(withInv, tmpDir, "req-code-inv", ports, offered:=True)
            Assert.Equal(AppExitCode.Usage, invResp.ExitCode)
            Assert.Equal(AppCommandReason.BadArgument, invResp.Reason)
            Assert.Contains("--code", invResp.Message)

            Dim withBlank As AppParsedCommand = ParseValid("exchange", "sign-in", "--server", "127.0.0.1:443", "--login", "alice",
                                                        "--secret-file", blankPath, "--code")
            Dim blankResp As AppCommandResponse = Await ViewerExchangeAccountCli.SignInAsync(withBlank, tmpDir, "req-code-blank", ports, offered:=True)
            Assert.Equal(AppExitCode.NotReady, blankResp.ExitCode)
            Assert.Equal(AppCommandReason.TargetMissing, blankResp.Reason)
        Finally
            Try
                Directory.Delete(tmpDir, True)
            Catch
            End Try
        End Try
    End Function

    <Fact>
    Public Async Function SignOutAsync_EmptyStoreReturnsNoneAndPopulatedStoreRemovesEntry() As Task
        Dim tmpDir As String = Path.Combine(Path.GetTempPath(), "fmswin-0876-" & Guid.NewGuid().ToString("N"))
        Directory.CreateDirectory(tmpDir)
        Dim store As New ExchangeEntryStore(New MemSettings(), Path.Combine(tmpDir, "entries"))
        Try
            Dim parsed As AppParsedCommand = ParseValid("exchange", "sign-out", "--yes")
            Dim emptyResp As AppCommandResponse = Await ViewerExchangeAccountCli.SignOutAsync(parsed, "req-4a", store, offered:=True)
            Assert.Equal(AppExitCode.Done, emptyResp.ExitCode)
            Assert.Equal(ViewerCommandTable.AccountNone, AppCommandsProtocol.GetString(emptyResp.Data, "outcome"))
            Assert.False(ViewerExchangeAccountCli.Changed(emptyResp))

            Dim entry As New ExchangeEntry(ExchangeEntryStore.NewEntryId(), "127.0.0.1:22022", "alice", String.Empty,
                                           ExchangeCertificateKind.CaSigned, ExchangeIds.NewId(), "STAGE-VM (viewer)", String.Empty, False)
            Assert.True(store.Upsert(entry))
            Assert.Single(store.Load())

            Dim revokeCalled As Integer = 0
            Dim removedResp As AppCommandResponse = Await ViewerExchangeAccountCli.SignOutAsync(
                parsed, "req-4b", store,
                Function(e, ct)
                    Interlocked.Increment(revokeCalled)
                    Return Task.FromResult(True)
                End Function,
                offered:=True)
            Assert.Equal(AppExitCode.Done, removedResp.ExitCode)
            Assert.Equal(ViewerCommandTable.AccountSignedOut, AppCommandsProtocol.GetString(removedResp.Data, "outcome"))
            Assert.True(ViewerExchangeAccountCli.Changed(removedResp))
            Assert.Equal(1, revokeCalled)
            Assert.Empty(store.Load())
        Finally
            Try
                Directory.Delete(tmpDir, True)
            Catch
            End Try
        End Try
    End Function

    <Fact>
    Public Sub SetupCli_ValidateArguments_EnforcesYesConsentAndRejectsRemoteExecShell()
        Dim refusal As AppCommandRefusal = Nothing

        Dim allowOnNoYes As AppParsedCommand = ParseValid("setup", "allow-commands", "on")
        Assert.False(ViewerSetupCli.ValidateArguments(allowOnNoYes, refusal))
        Assert.Equal("--yes", AppCommandsProtocol.NormalizeOffendingWord(refusal))

        Dim allowOffNoYes As AppParsedCommand = ParseValid("setup", "allow-commands", "off")
        Assert.True(ViewerSetupCli.ValidateArguments(allowOffNoYes, refusal))

        Dim listenOnNoYes As AppParsedCommand = ParseValid("setup", "listen", "on")
        Assert.False(ViewerSetupCli.ValidateArguments(listenOnNoYes, refusal))
        Assert.Equal("--yes", AppCommandsProtocol.NormalizeOffendingWord(refusal))

        Dim statusParsed As AppParsedCommand = ParseValid("setup", "status")
        Assert.False(ViewerSetupCli.ValidateArguments(statusParsed, refusal, fromRemoteShell:=True))
        Assert.Equal(AppCommandReason.UnknownVerb, refusal.Reason)

        Dim manifest As AppCommandManifest = ViewerExchangeSetupCliTests.Manifest()
        Dim customCat As New RemoteControlVerbCatalogue(New RemoteControlVerbInfo() {
            New RemoteControlVerbInfo("conformance confirm", RemoteControlRisk.Safe, RemoteControlConfirm.Device, Nothing)
        })
        Dim opts As New Dictionary(Of String, IReadOnlyList(Of String))(StringComparer.OrdinalIgnoreCase) From {
            {"verb", New List(Of String) From {"conformance confirm"}},
            {"consent", New List(Of String) From {"always"}},
            {"yes", New List(Of String) From {"true"}}
        }
        Dim grantDeviceAlways As AppParsedCommand = AppHostFirstWordResult.Matched(
            manifest.Find("setup grant"), Array.Empty(Of String)(), opts,
            New List(Of String) From {"dev-1"}, False, False).Parsed

        Assert.False(ViewerSetupCli.ValidateArguments(grantDeviceAlways, refusal, fromRemoteShell:=False, catalogue:=customCat))
        Assert.Equal("--consent", AppCommandsProtocol.NormalizeOffendingWord(refusal))
    End Sub

    <Fact>
    Public Sub SetupCli_AllowCommandsStatusAndPersonLogLine_BehaveAndRedact()
        Dim flag As Boolean = False
        Dim read As Func(Of Boolean) = Function() flag
        Dim write As Action(Of Boolean) = Sub(v) flag = v

        Dim onCmd As AppParsedCommand = ParseValid("setup", "allow-commands", "on", "--yes")
        Dim r1 As AppCommandResponse = ViewerSetupCli.AllowCommands(onCmd, "req-5a", read, write)
        Assert.Equal(AppExitCode.Done, r1.ExitCode)
        Assert.True(flag)
        Assert.True(ViewerSetupCli.Changed(r1))

        Dim r2 As AppCommandResponse = ViewerSetupCli.AllowCommands(onCmd, "req-5b", read, write)
        Assert.Equal(AppExitCode.Done, r2.ExitCode)
        Assert.False(ViewerSetupCli.Changed(r2))

        Dim statusResp As AppCommandResponse = ViewerSetupCli.Status("req-5c", Nothing, True, False)
        Assert.Equal(AppExitCode.Done, statusResp.ExitCode)
        Assert.NotNull(statusResp.Data)
        Assert.NotNull(statusResp.Data.Find("allowCommands"))
        Assert.NotNull(statusResp.Data.Find("listening"))
        Assert.NotNull(statusResp.Data.Find("devices"))
        Assert.Null(statusResp.Data.Find("server"))
        Assert.Null(statusResp.Data.Find("login"))

        ' FMSWIN-1379: an elevated viewer says so.
        Assert.False(AppCommandsProtocol.GetBool(statusResp.Data, "elevated", True))
        Assert.DoesNotContain(ExternalControlWords.ElevationWarning(), statusResp.Message)
        Dim elevatedResp As AppCommandResponse = ViewerSetupCli.Status("req-5d", Nothing, True, False, elevated:=True)
        Assert.True(AppCommandsProtocol.GetBool(elevatedResp.Data, "elevated", False))
        Assert.Contains(ExternalControlWords.ElevationWarning(), elevatedResp.Message)

        Dim grantParsed As AppParsedCommand = ParseValid("setup", "grant", "dev-1", "--class", "safe", "--consent", "ask", "--yes")
        Dim line As String = ViewerSetupCli.PersonLogLine(grantParsed, 4242, "STAGE-VM", New DateTimeOffset(2026, 12, 16, 12, 0, 0, TimeSpan.Zero))
        Assert.Contains("pid 4242", line)
        Assert.Contains("consent", line)
        Assert.DoesNotContain("dev-1", line)
    End Sub

    <Fact>
    Public Sub PersonalModeVerbs_ValidateLocalOnlyRemoteShellAndYes()
        Dim refusal As AppCommandRefusal = Nothing
        Assert.True(ViewerCommandTable.IgnoresBusy("exchange devices"))
        Assert.False(ViewerCommandTable.IgnoresBusy("exchange link"))
        Assert.False(ViewerCommandTable.IgnoresBusy("exchange mode"))

        Dim personalNoYes As AppParsedCommand = ParseValid("exchange", "mode", "personal")
        Assert.False(ViewerExchangeAccountCli.ValidateArguments(personalNoYes, refusal))
        Assert.Equal("--yes", AppCommandsProtocol.NormalizeOffendingWord(refusal))

        Dim strictNoYes As AppParsedCommand = ParseValid("exchange", "mode", "strict")
        Assert.True(ViewerExchangeAccountCli.ValidateArguments(strictNoYes, refusal))

        For Each verbArgs As String() In {
            New String() {"exchange", "link", "--out", "C:\link.fmslink"},
            New String() {"exchange", "device-remove", "--device", "dev-1", "--yes"},
            New String() {"exchange", "mode", "personal", "--yes"}}
            Dim cmd As AppParsedCommand = ParseValid(verbArgs)
            Assert.False(ViewerExchangeAccountCli.ValidateArguments(cmd, refusal, fromRemoteShell:=True))
            Assert.Equal(AppCommandReason.UnknownVerb, refusal.Reason)
        Next

        Dim bothSecrets As AppCommandParseResult = AppCommandParser.Parse(
            Manifest(), {"exchange", "sign-in", "--server", "127.0.0.1:443", "--login", "alice", "--secret-file", "p.txt", "--secret-stdin"},
            AppCommandsProtocol.FmsParseOptions)
        Assert.True(bothSecrets.IsRefused)
    End Sub

    <Fact>
    Public Sub Mode_TogglesStoredAccessModeAndReportsChanged()
        Dim mem As New MemSettings()
        Dim store As New ExchangeRegistryAccessModeStore(ExchangeCommandProgram.Viewer, mem)
        Assert.Equal(RemoteControlAccessMode.Strict, store.Mode)

        Dim toPersonal As AppCommandResponse = ViewerExchangeAccountCli.SetMode(ParseValid("exchange", "mode", "personal", "--yes"), "m1", store)
        Assert.Equal(AppExitCode.Done, toPersonal.ExitCode)
        Assert.Equal("personal", AppCommandsProtocol.GetString(toPersonal.Data, "mode"))
        Assert.True(AppCommandsProtocol.GetBool(toPersonal.Data, "changed", False))
        Assert.Equal(RemoteControlAccessMode.Personal, store.Mode)
        Assert.True(ViewerExchangeAccountCli.Changed(toPersonal))

        Dim again As AppCommandResponse = ViewerExchangeAccountCli.SetMode(ParseValid("exchange", "mode", "personal", "--yes"), "m2", store)
        Assert.Equal(AppExitCode.Done, again.ExitCode)
        Assert.False(AppCommandsProtocol.GetBool(again.Data, "changed", True))
        Assert.False(ViewerExchangeAccountCli.Changed(again))

        Dim toStrict As AppCommandResponse = ViewerExchangeAccountCli.SetMode(ParseValid("exchange", "mode", "strict"), "m3", store)
        Assert.Equal(AppExitCode.Done, toStrict.ExitCode)
        Assert.Equal("strict", AppCommandsProtocol.GetString(toStrict.Data, "mode"))
        Assert.True(AppCommandsProtocol.GetBool(toStrict.Data, "changed", False))
        Assert.Equal(RemoteControlAccessMode.Strict, store.Mode)
    End Sub

    <Fact>
    Public Async Function LinkAsync_AndSignInStdin_HandleMissingExistsExpiredAndEmptyStdin() As Task
        Dim tmpDir As String = Path.Combine(Path.GetTempPath(), "fmswin-1320-v-" & Guid.NewGuid().ToString("N"))
        Directory.CreateDirectory(tmpDir)
        Try
            Dim missingParent As String = Path.Combine(tmpDir, "no-such-dir", "link.fmslink")
            Dim outMissing As AppCommandResponse = Await ViewerExchangeAccountCli.LinkAsync(
                ParseValid("exchange", "link", "--out", missingParent), tmpDir, "l1", offered:=True)
            Assert.Equal(AppExitCode.NotReady, outMissing.ExitCode)
            Assert.Equal(AppCommandReason.TargetMissing, outMissing.Reason)

            Dim existing As String = Path.Combine(tmpDir, "exists.fmslink")
            File.WriteAllText(existing, "keep")
            Dim outExists As AppCommandResponse = Await ViewerExchangeAccountCli.LinkAsync(
                ParseValid("exchange", "link", "--out", existing), tmpDir, "l2", offered:=True)
            Assert.Equal(AppExitCode.NotReady, outExists.ExitCode)
            Assert.Equal(AppCommandReason.Exists, outExists.Reason)
            Assert.Equal("keep", File.ReadAllText(existing))

            Dim fromMissing As AppCommandResponse = Await ViewerExchangeAccountCli.LinkAsync(
                ParseValid("exchange", "link", "--from", Path.Combine(tmpDir, "missing.fmslink")), tmpDir, "l3", offered:=True)
            Assert.Equal(AppExitCode.NotReady, fromMissing.ExitCode)
            Assert.Equal(AppCommandReason.TargetMissing, fromMissing.Reason)

            Dim expiredPath As String = Path.Combine(tmpDir, "expired.fmslink")
            Dim lid As String = ExchangeCircleCrypto.EncodeBase64Url(New Byte(ExchangeCircleConstants.LinkIdBytes - 1) {})
            Dim ik As String = ExchangeCircleCrypto.EncodeBase64Url(New Byte(ExchangeCircleConstants.HashBytes - 1) {})
            Using secret As ExchangeCircleSecretHolder = ExchangeCircleSecretHolder.FromBytes(New Byte(ExchangeCircleConstants.LinkSecretBytes - 1) {})
                Dim linkVal As New ExchangeLinkStringValue(
                    ExchangeLinkTransport.Server, "127.0.0.1:443", "SHA256:AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA",
                    "alice", "ABCD2345", lid, secret, ExchangeIds.NewId(), ik, DateTimeOffset.UtcNow.ToUnixTimeSeconds() - 60)
                Dim fmtErr As ExchangeLinkStringResult = Nothing
                Dim formatted As String = ExchangeLinkString.Format(linkVal, fmtErr)
                Assert.NotNull(formatted)
                File.WriteAllText(expiredPath, formatted)
            End Using
            Dim fromExpired As AppCommandResponse = Await ViewerExchangeAccountCli.LinkAsync(
                ParseValid("exchange", "link", "--from", expiredPath), tmpDir, "l4", offered:=True)
            Assert.Equal(AppExitCode.Usage, fromExpired.ExitCode)
            Assert.Equal(AppCommandReason.BadArgument, fromExpired.Reason)

            Dim ports As New ExchangeConsumerPorts With {
                .Entries = New ExchangeEntryStore(New MemSettings(), Path.Combine(tmpDir, "entries")),
                .Transport = ExchangeTlsTransport.Instance
            }
            Dim emptyStdin As AppCommandResponse = Await ViewerExchangeAccountCli.SignInAsync(
                ParseValid("exchange", "sign-in", "--server", "127.0.0.1:443", "--login", "alice", "--secret-stdin"),
                tmpDir, "s1", ports, offered:=True, readStdin:=Function() "   ")
            Assert.Equal(AppExitCode.Usage, emptyStdin.ExitCode)
            Assert.Equal(AppCommandReason.BadArgument, emptyStdin.Reason)

            ' FMSWIN-1386 (DN-3): human-readable viewer device listings include the program display name.
            Dim devRows As AppJsonValue = AppCommandsProtocol.JsonArr()
            Dim dev1 As AppJsonValue = AppCommandsProtocol.JsonObj()
            dev1.Add("deviceId", AppJsonValue.Text("D1"))
            dev1.Add("name", AppJsonValue.Text("Phone (Work)"))
            dev1.Add("product", AppJsonValue.Text("fms-android"))
            devRows.Add(dev1)
            Dim dev2 As AppJsonValue = AppCommandsProtocol.JsonObj()
            dev2.Add("deviceId", AppJsonValue.Text("D2"))
            dev2.Add("name", AppJsonValue.Text("PC-1"))
            dev2.Add("product", AppJsonValue.Text("fms-windows"))
            devRows.Add(dev2)
            Dim devData As AppJsonValue = AppCommandsProtocol.JsonObj()
            devData.Add("devices", devRows)
            Dim msg As String = ViewerExchangeAccountCli.FormatDevicesMessage(2, devData)
            Assert.Contains("Phone (Work) - Fast Media Sorter & Organizer for Android (D1)", msg)
            Assert.Contains("PC-1 - " & ProductNames.Full & " (D2)", msg)
            Dim amb As String = ViewerExchangeAccountCli.FormatDeviceCandidates(New ExchangeDeviceRecord() {
                New ExchangeDeviceRecord("{}", "D1", "Dup", "fms-android", "1.0", "android", Array.Empty(Of String)(), "online", ""),
                New ExchangeDeviceRecord("{}", "D2", "Dup", "fms-windows", "1.0", "windows", Array.Empty(Of String)(), "offline", "")
            })
            Assert.Contains("Dup - Fast Media Sorter & Organizer for Android (D1)", amb)
            Assert.Contains("Dup - " & ProductNames.Full & " (D2)", amb)

            ' FMSWIN-1297 (DN-4): exchange link --from forwards --device-name verbatim and passes "" when omitted.
            Dim validLinkPath As String = Path.Combine(tmpDir, "valid.fmslink")
            Using validSecret As ExchangeCircleSecretHolder = ExchangeCircleSecretHolder.FromBytes(New Byte(ExchangeCircleConstants.LinkSecretBytes - 1) {})
                Dim validVal As New ExchangeLinkStringValue(
                    ExchangeLinkTransport.Server, "127.0.0.1:443", "SHA256:AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA",
                    "alice", "ABCD2345", lid, validSecret, ExchangeIds.NewId(), ik, DateTimeOffset.UtcNow.ToUnixTimeSeconds() + 300)
                Dim validErr As ExchangeLinkStringResult = Nothing
                Dim validFormatted As String = ExchangeLinkString.Format(validVal, validErr)
                Assert.NotNull(validFormatted)
                File.WriteAllText(validLinkPath, validFormatted)
            End Using
            Dim capturedNames As New List(Of String)()
            Dim linkStore As New ExchangeRegistryAccessModeStore(ExchangeCommandProgram.Viewer, New MemSettings())
            Dim namedResp As AppCommandResponse = Await ViewerExchangeAccountCli.LinkAsync(
                ParseValid("exchange", "link", "--from", validLinkPath, "--device-name", "  My Viewer  "),
                tmpDir, "l5", modeStore:=linkStore, offered:=True,
                joinByLinkInputWithName:=Function(inp, devName, trust, ct)
                                             capturedNames.Add(devName)
                                             Return Task.FromResult(New ExchangeKitCircleJoinResult(ExchangeKitCircleOutcome.Ok, "e1", "d1", "c1", 1UI))
                                         End Function)
            Assert.Equal(AppExitCode.Done, namedResp.ExitCode)
            Dim defaultResp As AppCommandResponse = Await ViewerExchangeAccountCli.LinkAsync(
                ParseValid("exchange", "link", "--from", validLinkPath),
                tmpDir, "l6", modeStore:=linkStore, offered:=True,
                joinByLinkInputWithName:=Function(inp, devName, trust, ct)
                                             capturedNames.Add(devName)
                                             Return Task.FromResult(New ExchangeKitCircleJoinResult(ExchangeKitCircleOutcome.Ok, "e1", "d1", "c1", 1UI))
                                         End Function)
            Assert.Equal(AppExitCode.Done, defaultResp.ExitCode)
            Assert.Equal(New String() {"My Viewer", ""}, capturedNames.ToArray())
        Finally
            Try
                Directory.Delete(tmpDir, True)
            Catch
            End Try
        End Try
    End Function

End Class
#End If
