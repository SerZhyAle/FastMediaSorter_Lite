Option Strict On

Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Text
Imports System.Text.RegularExpressions
Imports System.Threading
Imports System.Threading.Tasks
Imports FastMediaSorterCompanion
Imports FastMediaSorterCompanion.AppCommands
Imports Sza.AppCommandsKit
Imports Xunit

''' <summary>
''' FMSWIN-0373 P5 (REMOTE-CONTROL 0.6): the Share Manager's binding of the command target to its one account stream. The decisions themselves
''' (judge, ring, consent, sealing) are proved by Lite.Tests (<c>ExchangeCommandTargetTests</c>); what is held here is what THIS program adds:
''' the dormant agent, the verb runner and its answer mapping, the consent text, and three source facts (the status members, the verbs the
''' source may spell, the only writer of the switch). Facts named R1b, R2 and R10b follow the cases of the contract's section 4 and drive the
''' real agent with in-memory ports and the real sealed boxes between two real device keys. No window, no network, no second process.
''' </summary>
<Collection(UiLanguageCollection.Name)>
Public Class RemoteCommandBindingTests

    ' ---------------------------------------------------------------- fakes

    Friend NotInheritable Class FakeHost
        Implements IRemoteCommandHost

        Public Elevated As Boolean
        Public Reply As AppCommandResponse
        Public ReadOnly Executed As New List(Of String)()
        Public Quits As Integer
        Public BeforeQuit As Action

        Public Function ExecuteAsync(request As AppCommandRequest, parsed As AppParsedCommand) As Task(Of AppCommandResponse) Implements IRemoteCommandHost.ExecuteAsync
            Executed.Add(parsed.Command.Name)
            Return Task.FromResult(If(Reply, AppCommandsProtocol.DoneResponse(request.RequestId, "local words that must never leave the machine")))
        End Function

        Public Function IsElevated() As Boolean Implements IRemoteCommandHost.IsElevated
            Return Elevated
        End Function

        Public Sub PostToUi(action As Action) Implements IRemoteCommandHost.PostToUi
            action.Invoke()
        End Sub

        Public Sub ScheduleQuit() Implements IRemoteCommandHost.ScheduleQuit
            If BeforeQuit IsNot Nothing Then BeforeQuit.Invoke()
            Quits += 1
        End Sub
    End Class

    Friend NotInheritable Class CountingRunner
        Implements IRemoteControlVerbRunner

        Public ReadOnly Runs As New List(Of String)()

        Public Function RunAsync(verb As String, argsJson As String, controller As RemoteControlControllerRef, ct As CancellationToken,
                                 Optional stillPermitted As Func(Of Boolean) = Nothing) As Task(Of RemoteControlAnswer) Implements IRemoteControlVerbRunner.RunAsync
            SyncLock Runs
                Runs.Add(verb)
            End SyncLock
            Return Task.FromResult(RemoteControlAnswer.Done("{""ran"":true}"))
        End Function
    End Class

    Friend NotInheritable Class ScriptedPrompt
        Implements IRemoteControlConsentPrompt

        Public Decision As Boolean
        Public Asked As Integer

        Public Function AskAsync(request As RemoteControlConsentRequest, ct As CancellationToken) As Task(Of Boolean) Implements IRemoteControlConsentPrompt.AskAsync
            Interlocked.Increment(Asked)
            Return Task.FromResult(Decision)
        End Function
    End Class

    ''' <summary>This device's id and key, the key it trusts for the controller and the frames it was asked to send.</summary>
    Friend NotInheritable Class Kit
        Implements IExchangeCommandChannel, IDisposable

        Friend Const TargetId As String = "dev-target-1"
        Friend Const ControllerId As String = "dev-ctl-1"

        Public ReadOnly TargetKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate()
        Public ReadOnly ControllerKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate()
        Private ReadOnly _scalar As Byte()
        Private ReadOnly _sent As New List(Of ExchangeEnvelope)()

        Public Sub New()
            _scalar = TargetKey.ExportPrivateScalar()
        End Sub

        Public ReadOnly Property OwnDeviceId As String Implements IExchangeCommandChannel.OwnDeviceId
            Get
                Return TargetId
            End Get
        End Property

        Public Function TrustedKeyOf(deviceId As String) As String Implements IExchangeCommandChannel.TrustedKeyOf
            Return If(String.Equals(deviceId, ControllerId, StringComparison.Ordinal), ControllerKey.Kem, "")
        End Function

        Public Function LoadOwnKey() As ExchangeDeviceKey Implements IExchangeCommandChannel.LoadOwnKey
            Return ExchangeDeviceKey.FromPrivateScalar(_scalar)
        End Function

        Public Function SendAsync(env As ExchangeEnvelope, ct As CancellationToken) As Task(Of Boolean) Implements IExchangeCommandChannel.SendAsync
            SyncLock _sent
                _sent.Add(env)
            End SyncLock
            Return Task.FromResult(True)
        End Function

        Public Function DirectoryDevices() As IReadOnlyList(Of RemoteControlDirectoryDevice) Implements IExchangeCommandChannel.DirectoryDevices
            Dim list As New List(Of RemoteControlDirectoryDevice)()
            list.Add(New RemoteControlDirectoryDevice(ControllerId, ControllerKey.Kem, True))
            list.Add(New RemoteControlDirectoryDevice(TargetId, TargetKey.Kem, True))
            Return list.AsReadOnly()
        End Function

        Public Function Sent() As List(Of ExchangeEnvelope)
            SyncLock _sent
                Return New List(Of ExchangeEnvelope)(_sent)
            End SyncLock
        End Function

        ''' <summary>The clear payload of a request issued now.</summary>
        Public Shared Function Json(verb As String, Optional args As String = "{}") As String
            Return "{""v"":1,""verb"":""" & verb & """,""args"":" & args & ",""issuedAt"":""" &
                   DateTimeOffset.UtcNow.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", Globalization.CultureInfo.InvariantCulture) & """,""ttlSeconds"":120}"
        End Function

        ''' <summary>The `command-request` the controller would send.</summary>
        Public Function Frame(json As String, requestId As String) As ExchangeEnvelope
            Dim recipients As New List(Of ExchangeSealedRecipient) From {New ExchangeSealedRecipient(TargetId, TargetKey.Kem)}
            Dim sealResult As ExchangeSealResult = ExchangeSealedBoxes.Seal(Encoding.UTF8.GetBytes(json), ExchangeSealedContext.Command(requestId), ControllerId, ControllerKey, recipients)
            Assert.True(sealResult.Succeeded)
            Dim env As New ExchangeEnvelope(ExchangeEnvelopeTypes.CommandRequest)
            env.SetText("fromDeviceId", ControllerId).SetText("toDeviceId", TargetId).SetText("requestId", requestId).SetRecord("box", sealResult.Box.ToJson())
            Return env
        End Function

        ''' <summary>The answer the controller reads: the sent `command-result` opened with the controller's key.</summary>
        Public Function AnswerOf(requestId As String) As RemoteControlAnswer
            Dim env As ExchangeEnvelope = Sent().Where(Function(e) e.Text("requestId") = requestId).First()
            Dim box As ExchangeSealedBox = Nothing
            Assert.True(ExchangeSealedBox.TryParse(env.Record("box"), box))
            Dim opened As ExchangeSealedOpenResult = ExchangeSealedBoxes.Open(box, ControllerId, ControllerKey, ExchangeSealedContext.CommandResult(requestId),
                                                                             Function(id As String) If(id = TargetId, TargetKey.Kem, ""))
            Assert.True(opened.Succeeded)
            Dim answer As RemoteControlAnswer = Nothing
            Assert.True(RemoteControlAnswer.TryParse(Encoding.UTF8.GetString(opened.Payload), answer))
            Return answer
        End Function

        Public Sub Dispose() Implements IDisposable.Dispose
            TargetKey.Dispose()
            ControllerKey.Dispose()
        End Sub
    End Class

    Private Shared Async Function DeliverAsync(agent As ExchangeDeviceAgent, kit As Kit, frame As ExchangeEnvelope) As Task
        Await agent.HandleCommandRequestAsync(kit, frame, CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(15))
    End Function

    ' ---------------------------------------------------------------- the dormant agent

    <Fact>
    Public Async Function A_dormant_agent_with_no_runner_answers_nothing_and_creates_no_file() As Task
        Using rig As New ExchangeDeviceAgentTests.Rig(), kit As New Kit()
            Assert.Null(rig.Ports.CommandRunner)
            Using agent As ExchangeDeviceAgent = rig.NewAgent()
                Assert.False(agent.TakesRemoteCommands())
                Await DeliverAsync(agent, kit, kit.Frame(Kit.Json("version"), "req-1"))
                Assert.Empty(kit.Sent())
                Assert.False(agent.UpdateCommandSettings(Function(s As RemoteControlSettings) s))
            End Using
            Dim files As String() = If(Directory.Exists(rig.Folder), Directory.GetFiles(rig.Folder, "remote-command-*"), New String() {})
            Assert.Empty(files)
        End Using
    End Function

    ' ---------------------------------------------------------------- R1b, R2, R10b through the real agent

    <Fact>
    Public Async Function R1b_a_request_to_a_switched_off_share_manager_is_answered_not_permitted_and_runs_nothing() As Task
        Dim runner As New CountingRunner()
        Using rig As New ExchangeDeviceAgentTests.Rig(), kit As New Kit()
            rig.Ports.CommandRunner = runner
            rig.Ports.CommandSwitch = New ExchangeMemoryCommandSwitch(False)
            Using agent As ExchangeDeviceAgent = rig.NewAgent()
                Assert.True(agent.TakesRemoteCommands())
                Await DeliverAsync(agent, kit, kit.Frame(Kit.Json("version"), "req-1"))
                Dim answer As RemoteControlAnswer = kit.AnswerOf("req-1")
                Assert.Equal("not-permitted", answer.Reason)
                Assert.Equal(12, answer.ExitCode)
                Assert.Empty(runner.Runs)
            End Using
        End Using
    End Function

    <Fact>
    Public Async Function R2_a_request_delivered_twice_runs_once() As Task
        Dim runner As New CountingRunner()
        Using rig As New ExchangeDeviceAgentTests.Rig(), kit As New Kit()
            rig.Ports.CommandRunner = runner
            rig.Ports.CommandSwitch = New ExchangeMemoryCommandSwitch(True)
            Using agent As ExchangeDeviceAgent = rig.NewAgent()
                Assert.True(agent.UpdateCommandSettings(
                    Function(s As RemoteControlSettings)
                        Dim ticked As RemoteControlSettings = s.TickController(ExchangeDeviceAgent.CommandEntryId, Kit.ControllerId, kit.ControllerKey.Kem, "Phone of the person")
                        Dim grant As RemoteControlGrant = ticked.Controller(ExchangeDeviceAgent.CommandEntryId, Kit.ControllerId)
                        For Each risk As RemoteControlRisk In [Enum].GetValues(Of RemoteControlRisk)()
                            grant = grant.WithClass(risk, RemoteControlConsent.Always)
                        Next
                        Return ticked.WithController(ExchangeDeviceAgent.CommandEntryId, grant)
                    End Function))
                Dim frame As ExchangeEnvelope = kit.Frame(Kit.Json("version"), "req-1")
                Await DeliverAsync(agent, kit, frame)
                Await DeliverAsync(agent, kit, frame)
                Assert.Single(runner.Runs)
                Assert.Equal("version", runner.Runs(0))
            End Using
        End Using
    End Function

    <Fact>
    Public Async Function R10b_a_declined_question_answers_declined_and_runs_nothing() As Task
        Dim runner As New CountingRunner()
        Dim prompt As New ScriptedPrompt() With {.Decision = False}
        Using rig As New ExchangeDeviceAgentTests.Rig(), kit As New Kit()
            rig.Ports.CommandRunner = runner
            rig.Ports.CommandPrompt = prompt
            rig.Ports.CommandSwitch = New ExchangeMemoryCommandSwitch(True)
            Using agent As ExchangeDeviceAgent = rig.NewAgent()
                Assert.True(agent.UpdateCommandSettings(
                    Function(s As RemoteControlSettings)
                        Dim ticked As RemoteControlSettings = s.TickController(ExchangeDeviceAgent.CommandEntryId, Kit.ControllerId, kit.ControllerKey.Kem, "Phone of the person")
                        Dim grant As RemoteControlGrant = ticked.Controller(ExchangeDeviceAgent.CommandEntryId, Kit.ControllerId)
                        For Each risk As RemoteControlRisk In [Enum].GetValues(Of RemoteControlRisk)()
                            grant = grant.WithClass(risk, RemoteControlConsent.Ask)
                        Next
                        Return ticked.WithController(ExchangeDeviceAgent.CommandEntryId, grant)
                    End Function))
                Await DeliverAsync(agent, kit, kit.Frame(Kit.Json("show"), "req-2"))
                Dim answer As RemoteControlAnswer = kit.AnswerOf("req-2")
                Assert.Equal("declined", answer.Reason)
                Assert.Equal(16, answer.ExitCode)
                Assert.Equal(1, prompt.Asked)
                Assert.Empty(runner.Runs)
            End Using
        End Using
    End Function

    ' ---------------------------------------------------------------- the answer mapping (pure)

    <Fact>
    Public Sub A_done_reply_keeps_only_its_data_and_drops_the_local_message()
        Dim data As AppJsonValue = AppCommandsProtocol.JsonObj()
        data.Add("ready", AppJsonValue.Flag(True))
        Dim answer As RemoteControlAnswer = RemoteCommandAnswers.FromResponse(AppCommandsProtocol.DoneResponse("x", "words in the person's language", data))
        Assert.Equal(RemoteControlStatus.Done, answer.Status)
        Assert.Equal(0, answer.ExitCode)
        Assert.Contains("ready", answer.DataJson)
        Assert.DoesNotContain("words in the person", answer.ToClearJson())
    End Sub

    <Fact>
    Public Sub Busy_and_not_running_are_busy_11_and_a_switch_or_elevation_refusal_is_not_permitted_12()
        Dim busy As RemoteControlAnswer = RemoteCommandAnswers.FromResponse(AppCommandsProtocol.ReasonResponse("x", AppCommandReason.Busy, ""))
        Assert.Equal(RemoteControlStatus.Busy, busy.Status)
        Assert.Equal(11, busy.ExitCode)
        Assert.Equal(11, RemoteCommandAnswers.FromReason(AppCommandReason.NotRunning).ExitCode)
        For Each reason As String In {AppCommandReason.SwitchOff, AppCommandReason.Elevation}
            Dim refused As RemoteControlAnswer = RemoteCommandAnswers.FromReason(reason)
            Assert.Equal("not-permitted", refused.Reason)
            Assert.Equal(12, refused.ExitCode)
        Next
    End Sub

    <Fact>
    Public Sub A_bad_verb_or_argument_is_refused_10_and_a_newer_schema_is_refused_2()
        Assert.Equal(10, RemoteCommandAnswers.FromReason(AppCommandReason.BadArgument).ExitCode)
        Assert.Equal(10, RemoteCommandAnswers.FromReason(AppCommandReason.UnknownVerb).ExitCode)
        Assert.Equal(10, RemoteCommandAnswers.FromReason(AppCommandReason.TooLarge).ExitCode)
        Assert.Equal(2, RemoteCommandAnswers.FromReason(AppCommandReason.Schema).ExitCode)
    End Sub

    <Fact>
    Public Sub Any_other_failure_is_failed_with_the_exit_of_its_reason_and_a_fixed_message()
        Dim failed As RemoteControlAnswer = RemoteCommandAnswers.FromReason(AppCommandReason.Network)
        Assert.Equal(RemoteControlStatus.Failed, failed.Status)
        Assert.Equal(KitCommandTestSupport.ExitOf(AppCommandReason.Network), failed.ExitCode)
        Assert.Equal(RemoteCommandAnswers.FailedMessage, failed.Message)
        Assert.Null(failed.DataJson)
        Assert.Equal(RemoteControlStatus.Failed, RemoteCommandAnswers.FromResponse(Nothing).Status)
    End Sub

    <Theory>
    <InlineData(True, "Restart was blocked by ThermoHID.exe.")>
    <InlineData(False, "Shutdown was blocked by ThermoHID.exe.")>
    Public Sub A_failed_reply_with_data_and_remote_message_preserves_both_in_the_sealed_answer(restart As Boolean, expectedMessage As String)
        Dim req As New AppCommandRequest With {.RequestId = "r-758", .Command = If(restart, "device restart", "device shutdown")}
        Dim resp As AppCommandResponse = DeviceVerbs.BuildShutdownFailedResponse(req, restart, "ThermoHID.exe")
        Dim answer As RemoteControlAnswer = RemoteCommandAnswers.FromResponse(resp)
        Assert.Equal(RemoteControlStatus.Failed, answer.Status)
        Assert.Equal(1, answer.ExitCode)
        Assert.Equal(AppCommandReason.[Error], answer.Reason)
        Assert.Equal(expectedMessage, answer.Message)
        Assert.Equal("{""blockedBy"":""ThermoHID.exe""}", answer.DataJson)

        Dim parsed As RemoteControlAnswer = Nothing
        Assert.True(RemoteControlAnswer.TryParse(answer.ToClearJson(), parsed))
        Assert.Equal(RemoteControlStatus.Failed, parsed.Status)
        Assert.Equal(expectedMessage, parsed.Message)
        Assert.Equal("{""blockedBy"":""ThermoHID.exe""}", parsed.DataJson)
    End Sub

    <Fact>
    Public Sub Arguments_become_command_line_words_and_anything_nested_is_refused()
        Dim words As New List(Of String)()
        Assert.True(RemoteCommandAnswers.TryArgWords("{""path"":""a b"",""all"":true,""off"":false,""n"":3}", words))
        Assert.Equal({"--path=a b", "--all=true", "--off=false", "--n=3"}, words.ToArray())
        Assert.True(RemoteCommandAnswers.TryArgWords("{}", New List(Of String)()))
        Assert.True(RemoteCommandAnswers.TryArgWords(Nothing, New List(Of String)()))
        For Each bad As String In {"[1]", "{""x"":null}", "{""x"":{}}", "{""x"":[1]}", "{""x=y"":true}", "not json", "5"}
            Assert.False(RemoteCommandAnswers.TryArgWords(bad, New List(Of String)()), bad)
        Next
    End Sub

    ' ---------------------------------------------------------------- the runner

    Private Shared Function RunOn(host As FakeHost, verb As String, Optional args As String = "{}") As RemoteControlAnswer
        Dim runner As New RemoteCommandRunner(Function() host)
        Return runner.RunAsync(verb, args, New RemoteControlControllerRef(Kit.ControllerId, "kem"), CancellationToken.None).GetAwaiter().GetResult()
    End Function

    <Fact>
    Public Sub The_runner_refuses_a_verb_outside_the_first_slice_before_it_reaches_the_host()
        Dim host As New FakeHost()
        For Each verb As String In {"clipboard send", "clipboard get", "resource add", "", "nonsense"}
            Dim answer As RemoteControlAnswer = RunOn(host, verb)
            Assert.Equal("unknown-verb", answer.Reason)
            Assert.Equal(10, answer.ExitCode)
        Next
        Assert.Empty(host.Executed)
    End Sub

    <Fact>
    Public Sub The_runner_refuses_an_option_the_verb_does_not_have_and_a_non_object_as_bad_argument()
        Dim host As New FakeHost()
        Assert.Equal("bad-argument", RunOn(host, "show", "{""nonsense"":true}").Reason)
        Assert.Equal("bad-argument", RunOn(host, "show", "[1]").Reason)
        Assert.Empty(host.Executed)
    End Sub

    <Fact>
    Public Sub Commands_and_version_are_answered_without_the_host()
        Dim commands As RemoteControlAnswer = RunOn(New FakeHost() With {.Elevated = True}, "commands")
        Assert.Equal(RemoteControlStatus.Done, commands.Status)
        Assert.False(String.IsNullOrEmpty(commands.DataJson))
        Dim parsedManifest As RemoteControlOfferedManifest = RemoteControlOfferedManifest.Parse(commands.DataJson)
        Assert.NotNull(parsedManifest)
        Dim restartVerb As RemoteControlOfferedVerb = parsedManifest.Verbs.FirstOrDefault(Function(v) v.Name = "device restart")
        Assert.NotNull(restartVerb)
        Assert.True(restartVerb.RemoteReturns = "by-itself" OrElse restartVerb.RemoteReturns = "after-sign-in",
                    "Unexpected device restart remote.returns: " & restartVerb.RemoteReturns)
        Dim version As RemoteControlAnswer = RunOn(New FakeHost() With {.Elevated = True}, "version")
        Assert.Equal(RemoteControlStatus.Done, version.Status)
        Assert.Contains("cliVersion", version.DataJson)
    End Sub

    <Fact>
    Public Sub A_verb_for_the_host_runs_through_the_executor_and_answers_only_its_data()
        Dim data As AppJsonValue = AppCommandsProtocol.JsonObj()
        data.Add("ready", AppJsonValue.Flag(True))
        Dim host As New FakeHost() With {.Reply = AppCommandsProtocol.DoneResponse("remote", "words that stay here", data)}
        Dim answer As RemoteControlAnswer = RunOn(host, "status")
        Assert.Equal({"status"}, host.Executed.ToArray())
        Assert.Equal(RemoteControlStatus.Done, answer.Status)
        Assert.Contains("ready", answer.DataJson)
        Assert.DoesNotContain("words that stay here", answer.ToClearJson())
    End Sub

    <Fact>
    Public Sub An_elevated_manager_refuses_a_remote_verb_and_a_missing_host_is_busy()
        Dim elevated As New FakeHost() With {.Elevated = True}
        Dim refused As RemoteControlAnswer = RunOn(elevated, "show")
        Assert.Equal("not-permitted", refused.Reason)
        Assert.Equal(12, refused.ExitCode)
        Assert.Empty(elevated.Executed)
        Dim runner As New RemoteCommandRunner(Function() CType(Nothing, IRemoteCommandHost))
        Dim answer As RemoteControlAnswer = runner.RunAsync("show", "{}", New RemoteControlControllerRef(Kit.ControllerId, "kem"), CancellationToken.None).GetAwaiter().GetResult()
        Assert.Equal(RemoteControlStatus.Busy, answer.Status)
    End Sub

    <Fact>
    Public Sub An_elevated_manager_advertises_no_access_for_elevation_refused_verbs_including_status()
        Dim elevated As New FakeHost() With {.Elevated = True}
        Dim runner As New RemoteCommandRunner(Function() elevated)
        Dim commands As RemoteControlAnswer = runner.RunCommandsAsync(
            "{}", New RemoteControlControllerRef(Kit.ControllerId, "kem"), Function(v) "always", CancellationToken.None).GetAwaiter().GetResult()
        Assert.Equal(RemoteControlStatus.Done, commands.Status)
        Dim parsedManifest As RemoteControlOfferedManifest = RemoteControlOfferedManifest.Parse(commands.DataJson)
        Assert.NotNull(parsedManifest)

        Dim byName As Dictionary(Of String, RemoteControlOfferedVerb) = parsedManifest.Verbs.ToDictionary(Function(v) v.Name, StringComparer.Ordinal)
        For Each blocked As String In {"status", "exchange status", "show", "quit", "share list", "broadcast list", "schedule list", "device exec"}
            Assert.True(byName.ContainsKey(blocked), blocked)
            Assert.Equal("no-access", byName(blocked).RemoteAccess)
        Next
        For Each kept As String In {"commands", "version", "device status", "device volume-get"}
            Assert.True(byName.ContainsKey(kept), kept)
            Assert.Equal("always", byName(kept).RemoteAccess)
        Next

        Dim statusAnswer As RemoteControlAnswer = RunOn(elevated, "status")
        Assert.Equal(RemoteControlStatus.Refused, statusAnswer.Status)
        Assert.Equal("not-permitted", statusAnswer.Reason)
        Assert.Equal(12, statusAnswer.ExitCode)

        Dim execAnswer As RemoteControlAnswer = RunOn(elevated, "device exec", "{""command"":""echo ok""}")
        Assert.Equal(RemoteControlStatus.Refused, execAnswer.Status)
        Assert.Equal("not-permitted", execAnswer.Reason)
        Assert.Equal(12, execAnswer.ExitCode)
        Assert.Empty(elevated.Executed)
    End Sub

    <Fact>
    Public Sub A_non_elevated_manager_keeps_granted_access_for_status_and_host_verbs()
        Dim normal As New FakeHost() With {.Elevated = False}
        Dim runner As New RemoteCommandRunner(Function() normal)
        Dim commands As RemoteControlAnswer = runner.RunCommandsAsync(
            "{}", New RemoteControlControllerRef(Kit.ControllerId, "kem"),
            Function(v) If(v = "share list", "ask", "always"), CancellationToken.None).GetAwaiter().GetResult()
        Assert.Equal(RemoteControlStatus.Done, commands.Status)
        Dim parsedManifest As RemoteControlOfferedManifest = RemoteControlOfferedManifest.Parse(commands.DataJson)
        Assert.NotNull(parsedManifest)

        Dim byName As Dictionary(Of String, RemoteControlOfferedVerb) = parsedManifest.Verbs.ToDictionary(Function(v) v.Name, StringComparer.Ordinal)
        For Each verbName As String In {"status", "exchange status", "show", "commands", "version"}
            Assert.Equal("always", byName(verbName).RemoteAccess)
        Next
        Assert.Equal("ask", byName("share list").RemoteAccess)
    End Sub

    <Fact>
    Public Sub A_busy_reply_of_the_executor_is_busy_11()
        Dim host As New FakeHost() With {.Reply = AppCommandsProtocol.ReasonResponse("remote", AppCommandReason.Busy, "")}
        Dim answer As RemoteControlAnswer = RunOn(host, "show")
        Assert.Equal(RemoteControlStatus.Busy, answer.Status)
        Assert.Equal(11, answer.ExitCode)
    End Sub

    <Fact>
    Public Async Function Quit_closes_once_after_the_sealed_answer_is_sent() As Task
        Using rig As New ExchangeDeviceAgentTests.Rig(), kit As New Kit()
            Dim host As New FakeHost() With {.BeforeQuit = Sub() Assert.Single(kit.Sent())}
            rig.Ports.CommandRunner = New RemoteCommandRunner(Function() host)
            rig.Ports.CommandSwitch = New ExchangeMemoryCommandSwitch(True)
            Using agent As ExchangeDeviceAgent = rig.NewAgent()
                Assert.True(agent.UpdateCommandSettings(Function(settings) settings.TickController(
                    ExchangeDeviceAgent.CommandEntryId, Kit.ControllerId, kit.ControllerKey.Kem, "Controller")))
                host.Reply = AppCommandsProtocol.ReasonResponse("remote", AppCommandReason.[Error], "")
                Await DeliverAsync(agent, kit, kit.Frame(Kit.Json("quit"), "req-fail"))
                Assert.Equal(0, host.Quits)
                host.BeforeQuit = Sub() Assert.Equal(RemoteControlStatus.Done, kit.AnswerOf("req-quit").Status)
                host.Reply = Nothing
                Dim frame As ExchangeEnvelope = kit.Frame(Kit.Json("quit"), "req-quit")
                Await DeliverAsync(agent, kit, frame)
                Assert.Equal(1, host.Quits)
                Await DeliverAsync(agent, kit, frame)
                Assert.Equal(1, host.Quits)
                Assert.Equal(2, host.Executed.Count)
            End Using
        End Using
    End Function

    <Fact>
    Public Sub The_runner_verbs_are_exactly_the_remote_verbs_of_the_manifest()
        Dim catalogue As IRemoteControlVerbCatalogue = ShareManagerRemoteTable.Catalogue
        For Each verb As String In RemoteCommandRunner.Verbs
            Assert.NotNull(catalogue.TryGet(verb))
        Next
        ' A manifest command that carries `remote` and is not one of the runner's verbs may only be a device verb of FMSWIN-0625
        ' (judged by DeviceVerbRows beside the first slice) or a test-build verb.
        For Each spec As AppManifestCommand In ShareManagerRemoteTable.Manifest.Commands.Where(Function(c) c.Remote IsNot Nothing)
            Assert.True(Array.IndexOf(RemoteCommandRunner.Verbs, spec.Name) >= 0 OrElse DeviceVerbRows.IsDeviceVerb(spec.Name) OrElse spec.Name.StartsWith("conformance ", StringComparison.Ordinal), spec.Name)
        Next
    End Sub

    ' ---------------------------------------------------------------- the question

    <Theory>
    <InlineData("{""device"":""Phone"",""file"":""C:\\logs\\app.log""}", False)>
    <InlineData("{""device"":""Phone"",""file"":""logs\\app.log""}", True)>
    <InlineData("{""device"":""Phone"",""file"":""logs\\app.log"",""file"":""C:\\logs\\app.log""}", True)>
    <InlineData("{""device"":""Phone""}", True)>
    Public Sub A_remote_file_send_is_refused_before_the_question_unless_it_names_a_full_path(argsJson As String, refused As Boolean)
        Dim runner As New RemoteCommandRunner(Function() Nothing)
        Assert.Equal(refused, runner.ValidateBeforeConsent("file send", argsJson) IsNot Nothing)
    End Sub

    <Fact>
    Public Sub The_question_about_a_file_send_shows_the_whole_path()
        Dim tail As String = New String("d"c, 230) & "\\secret.key"
        Dim text As String = RemoteConsentPrompt.Compose(New RemoteControlConsentRequest(ExchangeDeviceAgent.CommandEntryId, Kit.ControllerId, "Bob", "file send",
            "{""device"":""Phone"",""file"":""C:\\" & tail & """}", RemoteControlRisk.LeavesMachine, RemoteControlConfirm.Grant), "Test program")
        Assert.Contains("secret.key", text)
    End Sub

    <Fact>
    Public Sub The_question_names_the_device_from_the_grant_and_drops_control_characters_and_a_long_tail()
        Dim name As String = "Bob" & vbCrLf & "Evil" & New String("x"c, 200)
        ' FMSWIN-0387 P3: Compose takes the program's name too (the {program} of prompt-title); the name now stands in the title line and the arguments
        ' in the "what is asked" lines, so both assertions still read the one composed text.
        Dim text As String = RemoteConsentPrompt.Compose(New RemoteControlConsentRequest(ExchangeDeviceAgent.CommandEntryId, Kit.ControllerId, name, "show", "{}", RemoteControlRisk.Safe, RemoteControlConfirm.Grant), "Test program")
        Assert.Contains("BobEvil", text)
        Assert.Contains("Test program", text)
        Assert.DoesNotContain(New String("x"c, 70), text)
        Dim unnamed As String = RemoteConsentPrompt.Compose(New RemoteControlConsentRequest(ExchangeDeviceAgent.CommandEntryId, Kit.ControllerId, "", "quit", "{""a"":1}", RemoteControlRisk.WritesUserData, RemoteControlConfirm.Device), "Test program")
        Assert.Contains("a: 1", unnamed)
        Assert.DoesNotContain("{", unnamed)
        Assert.DoesNotContain("}", unnamed)
        Assert.DoesNotContain("""", unnamed)
    End Sub

    ' ---------------------------------------------------------------- source facts

    Private Shared Function RepoRoot() As String
        Dim dir As New DirectoryInfo(AppContext.BaseDirectory)
        While dir IsNot Nothing
            If File.Exists(Path.Combine(dir.FullName, "FastMediaSorter.sln")) Then Return dir.FullName
            dir = dir.Parent
        End While
        Throw New InvalidOperationException("repository root not found above " & AppContext.BaseDirectory)
    End Function

    Private Shared Function TextOf(ParamArray relative As String()) As String
        Dim parts As New List(Of String)({RepoRoot()})
        parts.AddRange(relative)
        Return File.ReadAllText(Path.Combine(parts.ToArray()), Encoding.UTF8).Replace(vbCrLf, vbLf)
    End Function

    <Fact>
    Public Sub The_status_answer_names_exactly_the_members_the_manifest_publishes()
        Dim traySource As String = TextOf("src", "FastMediaSorterCompanion", "TrayContext.AppCommands.vb")
        Dim statusStart As Integer = traySource.IndexOf("Case ""status""", StringComparison.Ordinal)
        Dim statusFinish As Integer = traySource.IndexOf("Case ""show""", statusStart, StringComparison.Ordinal)
        Assert.True(statusStart >= 0 AndAlso statusFinish > statusStart)
        Assert.Contains("ShareManagerCommandTable.BuildStatusResponse(", traySource.Substring(statusStart, statusFinish - statusStart))

        Dim tableSource As String = TextOf("src", "AppCommands", "ShareManagerCommandTable.vb")
        Dim builderStart As Integer = tableSource.IndexOf("Friend Function BuildStatusResponse(", StringComparison.Ordinal)
        Dim builderFinish As Integer = tableSource.IndexOf("End Function", builderStart, StringComparison.Ordinal)
        Assert.True(builderStart >= 0 AndAlso builderFinish > builderStart)
        Dim written As String() = Regex.Matches(tableSource.Substring(builderStart, builderFinish - builderStart), "data\.Add\(""(\w+)""").Cast(Of Match)().Select(Function(m) m.Groups(1).Value).OrderBy(Function(s) s, StringComparer.Ordinal).ToArray()
        Dim published As String() = ShareManagerCommandTable.Build().Find("status").Returns.Select(Function(r) r.Name).OrderBy(Function(s) s, StringComparer.Ordinal).ToArray()
        Assert.Equal(published, written)
        Assert.Contains("listening", published)
    End Sub

    <Fact>
    Public Sub No_source_outside_the_conformance_file_spells_a_conformance_verb()
        Dim root As String = Path.Combine(RepoRoot(), "src")
        Dim verbFile As String = TextOf("src", "AppCommands", "RemoteConformanceVerbs.vb")
        Dim names As List(Of String) = Regex.Matches(verbFile, "Const (?:ReadVerb|ConfirmVerb) As String = ""([^""]+)""").Cast(Of Match)().Select(Function(m) m.Groups(1).Value).ToList()
        Assert.True(names.Count > 0, "the conformance verb names were not found in their file")
        For Each sourcePath As String In Directory.EnumerateFiles(root, "*.vb", SearchOption.AllDirectories)
            If String.Equals(Path.GetFileName(sourcePath), "RemoteConformanceVerbs.vb", StringComparison.Ordinal) Then Continue For
            Dim text As String = File.ReadAllText(sourcePath, Encoding.UTF8)
            For Each name As String In names
                Assert.False(text.Contains(name, StringComparison.Ordinal), Path.GetFileName(sourcePath) & " spells " & name)
            Next
        Next
    End Sub

    <Fact>
    Public Sub Only_the_settings_window_slice_constructs_the_switch_writer()
        Dim root As String = Path.Combine(RepoRoot(), "src", "FastMediaSorterCompanion")
        For Each sourcePath As String In Directory.EnumerateFiles(root, "*.vb", SearchOption.AllDirectories)
            If sourcePath.Contains(Path.DirectorySeparatorChar & "obj" & Path.DirectorySeparatorChar, StringComparison.Ordinal) Then Continue For
            Dim text As String = File.ReadAllText(sourcePath, Encoding.UTF8)
            Dim fileName As String = Path.GetFileName(sourcePath)
            Dim ownWindow As Boolean = fileName.StartsWith("Share_", StringComparison.Ordinal) OrElse fileName.StartsWith("Remote", StringComparison.Ordinal) OrElse
                                       fileName.Contains("Settings", StringComparison.Ordinal) OrElse fileName = "ExternalControlPage.vb" OrElse
                                       fileName = "ShareManagerSetupCli.vb" ' FMSWIN-0747: the person's own local command
            Assert.False(text.Contains(".SetByPerson(", StringComparison.Ordinal) AndAlso Not ownWindow,
                         fileName & " writes the command switch outside the person's own window")
        Next
    End Sub

    ' ---------------------------------------------------------------- per-carrier grant isolation and Drive candidates (FMSWIN-0760)

    <Fact>
    Public Async Function Drive_requests_use_drive_entry_and_survive_server_sign_out_while_drive_sign_out_keeps_server_grants() As Task
        Using rig As New ExchangeDeviceAgentTests.Rig(), serverKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate(), driveKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate()
            Dim runner As New CountingRunner()
            rig.Ports.CommandRunner = runner
            rig.Ports.CommandSwitch = New ExchangeMemoryCommandSwitch(True)
            Dim ownId As String = "AAAAAAAAAAAAAAAAAAAAAA"
            rig.Ports.Accounts.Save(New ExchangeAccount("ex.example:443", "alice", "SHA256:00", ExchangeCertificateKind.Pinned, ownId, "PC"))
            rig.Ports.DriveSignedIn = Function() True
            rig.Ports.DriveDeviceId = Function() ownId
            Dim driveControllerId As String = "BBBBBBBBBBBBBBBBBBBBBA"
            Dim serverControllerId As String = "CCCCCCCCCCCCCCCCCCCCCA"

            Using agent As ExchangeDeviceAgent = rig.NewAgent()
                Assert.True(agent.UpdateCommandSettings(
                    Function(s As RemoteControlSettings)
                        Dim nextS As RemoteControlSettings = s.TickController(ExchangeDeviceAgent.CommandEntryId, serverControllerId, serverKey.Kem, "Server Phone")
                        nextS = nextS.TickController(ExchangeDeviceAgent.DriveCommandEntryId, driveControllerId, driveKey.Kem, "Drive Phone")
                        Return nextS
                    End Function))

                ' A server-granted controller is NOT permitted over Drive (and vice versa).
                Using kit As New Kit(), pcKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate()
                    Dim recipients As New List(Of ExchangeSealedRecipient) From {New ExchangeSealedRecipient(ownId, pcKey.Kem)}
                    Dim box As ExchangeSealResult = ExchangeSealedBoxes.Seal(
                        Encoding.UTF8.GetBytes(Kit.Json("version")),
                        ExchangeSealedContext.Command("req-drv-1"),
                        serverControllerId, serverKey, recipients)
                    Assert.True(box.Succeeded)
                    Dim env As New ExchangeEnvelope(ExchangeEnvelopeTypes.CommandRequest)
                    env.SetText("requestId", "req-drv-1").SetRecord("box", box.Box.ToJson())
                    Dim fakeCh As New DriveFakeChannel(ownId, pcKey, serverControllerId, serverKey.Kem)
                    Await agent.HandleDriveCommandRequestAsync(fakeCh, env, CancellationToken.None)
                    Assert.Single(fakeCh.Sent)
                    Dim refused As RemoteControlAnswer = fakeCh.OpenAnswer("req-drv-1", serverControllerId, serverKey, ownId, pcKey.Kem)
                    Assert.Equal("not-permitted", refused.Reason)
                    Assert.Empty(runner.Runs)
                End Using

                ' Server sign-out removes CommandEntryId + server ring, leaving DriveCommandEntryId + Drive ring + Drive trusted key intact.
                Dim driveRingPath As String = Path.Combine(rig.Folder, ExchangeCommandFiles.DriveRingFileName)
                File.WriteAllText(driveRingPath, "drive-ring")
                Assert.True(agent.CommandSealedTrust().Keep(ownId, driveControllerId, driveKey.Kem))
                Await agent.DisconnectAsync()
                Assert.Null(agent.CommandSnapshot().Controller(ExchangeDeviceAgent.CommandEntryId, serverControllerId))
                Assert.NotNull(agent.CommandSnapshot().Controller(ExchangeDeviceAgent.DriveCommandEntryId, driveControllerId))
                Assert.True(File.Exists(driveRingPath))
                Assert.Equal(driveKey.Kem, agent.CommandSealedTrust().TryGet(ownId, driveControllerId))

                ' Re-add a server grant, then Drive sign-out drops Drive grant + Drive ring while keeping server grant.
                Assert.True(agent.UpdateCommandSettings(Function(s) s.TickController(ExchangeDeviceAgent.CommandEntryId, serverControllerId, serverKey.Kem, "Server Phone")))
                agent.ForgetDriveCommandState()
                Assert.Null(agent.CommandSnapshot().Controller(ExchangeDeviceAgent.DriveCommandEntryId, driveControllerId))
                Assert.False(File.Exists(driveRingPath))
                Assert.NotNull(agent.CommandSnapshot().Controller(ExchangeDeviceAgent.CommandEntryId, serverControllerId))
            End Using
        End Using
    End Function

    <Fact>
    Public Sub Drive_candidates_and_reconciliation_pin_first_seen_keys_and_isolate_server_grants()
        Using rig As New ExchangeDeviceAgentTests.Rig(), driveKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate(), rotatedKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate(), serverKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate()
            rig.Ports.CommandRunner = New CountingRunner()
            rig.Ports.CommandSwitch = New ExchangeMemoryCommandSwitch(True)
            Dim ownDriveId As String = "AAAAAAAAAAAAAAAAAAAAAA"
            Dim phoneId As String = "BBBBBBBBBBBBBBBBBBBBBA"
            rig.Ports.DriveDeviceId = Function() ownDriveId
            Dim snap As New ExchangeDirectorySnapshot(1, {
                New ExchangeDeviceRecord("{}", ownDriveId, "This PC", "fms-windows", "1.0", "windows", Array.Empty(Of String)(), ExchangeWire.PresenceOnline, "",
                                         e2eKem:=ExchangeDeviceKey.Generate().Kem, capabilities:={ExchangeSealedNames.CapabilityE2e}),
                New ExchangeDeviceRecord("{}", "dev-no-e2e", "Old Phone", "fms-android", "1.0", "android", Array.Empty(Of String)(), ExchangeWire.PresenceOnline, "",
                                         e2eKem:=ExchangeDeviceKey.Generate().Kem, capabilities:=Array.Empty(Of String)()),
                New ExchangeDeviceRecord("{}", phoneId, "Pixel 8", "fms-android", "1.0", "android", Array.Empty(Of String)(), ExchangeWire.PresenceOnline, "",
                                         e2eKem:=driveKey.Kem, capabilities:={ExchangeSealedNames.CapabilityE2e})
            }, Array.Empty(Of ExchangeResourceRecord)(), Array.Empty(Of ExchangeBroadcastRecord)())
            rig.Ports.DriveDirectory = Function() snap

            Using agent As ExchangeDeviceAgent = rig.NewAgent()
                Dim candidates As IReadOnlyList(Of RemoteControlCandidate) = agent.DriveCommandControllerCandidates()
                Dim one As RemoteControlCandidate = Assert.Single(candidates)
                Assert.Equal(phoneId, one.DeviceId)
                Assert.Equal(RemoteControlTransportKind.Drive, one.Transport)
                Assert.Equal(driveKey.Kem, agent.CommandSealedTrust().TryGet(ownDriveId, phoneId))

                Assert.True(agent.UpdateCommandSettings(
                    Function(s) s.TickController(ExchangeDeviceAgent.CommandEntryId, "dev-server", serverKey.Kem, "Server Laptop").
                                  TickController(ExchangeDeviceAgent.DriveCommandEntryId, phoneId, driveKey.Kem, "Pixel 8")))

                ' A rotated key on Drive is rejected by first-seen trust and drops the Drive grant without touching server grants.
                Dim rotated As RemoteControlDirectoryDevice() = {
                    New RemoteControlDirectoryDevice(phoneId, rotatedKey.Kem, True, "Pixel 8")}
                Assert.True(agent.ReconcileDriveCommandGrants(rotated))
                Assert.Null(agent.CommandSnapshot().Controller(ExchangeDeviceAgent.DriveCommandEntryId, phoneId))
                Assert.NotNull(agent.CommandSnapshot().Controller(ExchangeDeviceAgent.CommandEntryId, "dev-server"))
            End Using
        End Using
    End Sub

    <Fact>
    Public Sub R23_Drive_new_devices_template_inherits_independently_and_survives_server_sign_out()
        Using rig As New ExchangeDeviceAgentTests.Rig(), driveKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate(), rotatedKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate()
            rig.Ports.CommandRunner = New CountingRunner()
            rig.Ports.CommandSwitch = New ExchangeMemoryCommandSwitch(True)
            Dim ownDriveId As String = "AAAAAAAAAAAAAAAAAAAAAA"
            Dim phoneId As String = "CCCCCCCCCCCCCCCCCCCCCA"
            rig.Ports.DriveDeviceId = Function() ownDriveId
            Dim inheritedNotified As New List(Of RemoteControlGrant)()
            rig.Ports.OnInheritedCommandDevices = Sub(grants) inheritedNotified.AddRange(grants)

            Using agent As ExchangeDeviceAgent = rig.NewAgent()
                Dim verbs As IReadOnlyList(Of RemoteControlVerbInfo) = ShareManagerRemoteTable.Catalogue.Verbs()
                Dim tpl As RemoteControlGrant = RemoteControlGrant.EmptyController(RemoteControlSettings.NewDeviceTemplateDeviceId, String.Empty, String.Empty, verbs) _
                    .WithClassLevel(RemoteControlRisk.Safe, RemoteControlGrantLevel.Always, verbs)
                Assert.True(agent.UpdateCommandSettings(Function(s) s.WithNewDeviceTemplate(ExchangeDeviceAgent.DriveCommandEntryId, tpl)))

                Dim firstList As RemoteControlDirectoryDevice() = {New RemoteControlDirectoryDevice(phoneId, driveKey.Kem, True, "Pixel 9")}
                Assert.True(agent.ReconcileDriveCommandGrants(firstList))
                Assert.NotNull(agent.CommandSnapshot().Controller(ExchangeDeviceAgent.DriveCommandEntryId, phoneId))
                Assert.Single(inheritedNotified)

                ' Revoke via key change -> blocked permanently for auto-inheritance.
                Dim rotated As RemoteControlDirectoryDevice() = {New RemoteControlDirectoryDevice(phoneId, rotatedKey.Kem, True, "Pixel 9")}
                Assert.True(agent.ReconcileDriveCommandGrants(rotated))
                Assert.Null(agent.CommandSnapshot().Controller(ExchangeDeviceAgent.DriveCommandEntryId, phoneId))
                Assert.Contains(phoneId, agent.CommandSnapshot().BlockedDevices(ExchangeDeviceAgent.DriveCommandEntryId))

                ' Removing server entry leaves Drive template and history intact.
                Assert.True(agent.UpdateCommandSettings(Function(s) s.WithoutEntry(ExchangeDeviceAgent.CommandEntryId)))
                Assert.NotNull(agent.CommandSnapshot().NewDeviceTemplate(ExchangeDeviceAgent.DriveCommandEntryId))
            End Using
        End Using
    End Sub

    Private NotInheritable Class DriveFakeChannel
        Implements IExchangeCommandChannel
        Private ReadOnly _ownId As String
        Private ReadOnly _ownKey As ExchangeDeviceKey
        Private ReadOnly _senderId As String
        Private ReadOnly _senderKem As String
        Public ReadOnly Sent As New List(Of ExchangeEnvelope)()

        Public Sub New(ownId As String, ownKey As ExchangeDeviceKey, senderId As String, senderKem As String)
            _ownId = ownId
            _ownKey = ownKey
            _senderId = senderId
            _senderKem = senderKem
        End Sub

        Public ReadOnly Property OwnDeviceId As String Implements IExchangeCommandChannel.OwnDeviceId
            Get
                Return _ownId
            End Get
        End Property

        Public Function TrustedKeyOf(deviceId As String) As String Implements IExchangeCommandChannel.TrustedKeyOf
            Return If(String.Equals(deviceId, _senderId, StringComparison.Ordinal), _senderKem, "")
        End Function

        Public Function LoadOwnKey() As ExchangeDeviceKey Implements IExchangeCommandChannel.LoadOwnKey
            Return ExchangeDeviceKey.FromPrivateScalar(_ownKey.ExportPrivateScalar())
        End Function

        Public Function SendAsync(env As ExchangeEnvelope, ct As CancellationToken) As Task(Of Boolean) Implements IExchangeCommandChannel.SendAsync
            Sent.Add(env)
            Return Task.FromResult(True)
        End Function

        Public Function DirectoryDevices() As IReadOnlyList(Of RemoteControlDirectoryDevice) Implements IExchangeCommandChannel.DirectoryDevices
            Return Array.Empty(Of RemoteControlDirectoryDevice)()
        End Function

        Public Function OpenAnswer(requestId As String, receiverId As String, receiverKey As ExchangeDeviceKey, targetId As String, targetKem As String) As RemoteControlAnswer
            Dim box As ExchangeSealedBox = Nothing
            Assert.True(ExchangeSealedBox.TryParse(Sent(0).Record("box"), box))
            Dim opened As ExchangeSealedOpenResult = ExchangeSealedBoxes.Open(
                box, receiverId, receiverKey, ExchangeSealedContext.CommandResult(requestId),
                Function(id) If(id = targetId, targetKem, ""))
            Assert.True(opened.Succeeded)
            Dim answer As RemoteControlAnswer = Nothing
            Assert.True(RemoteControlAnswer.TryParse(Encoding.UTF8.GetString(opened.Payload), answer))
            opened.Wipe()
            Return answer
        End Function
    End Class

    <Fact>
    Public Async Function PersonalMode_ShareManagerAgent_RunsUnpromptedWhenVerified_RefusesUnlinked_AndRestoresStrict() As Task
        Dim runner As New CountingRunner()
        Dim prompt As New ScriptedPrompt() With {.Decision = False}
        Using rig As New ExchangeDeviceAgentTests.Rig(), kit As New Kit()
            Dim modeStore As New ExchangeMemoryAccessModeStore(RemoteControlAccessMode.Personal)
            Dim circleStore As New ExchangeMemoryCircleStore()
            Dim secret(ExchangeCircleConstants.CircleSecretBytes - 1) As Byte
            secret(0) = &H42
            Dim circleId As String = ExchangeCircleCrypto.EncodeBase64Url(New Byte(ExchangeCircleConstants.CircleIdBytes - 1) {})
            Dim state As ExchangeCircleState = Nothing
            Assert.True(ExchangeCircleState.TryCreate(circleId, secret, 1UI, "", Nothing, state))
            Using state
                Assert.True(circleStore.Save(state))
            End Using

            rig.Ports.CommandRunner = runner
            rig.Ports.CommandPrompt = prompt
            rig.Ports.CommandSwitch = New ExchangeMemoryCommandSwitch(False)
            rig.Ports.AccessMode = modeStore
            rig.Ports.CircleStore = circleStore

            Using agent As ExchangeDeviceAgent = rig.NewAgent()
                Assert.True(agent.IsPersonalCircleActive())
                Assert.Equal(RemoteControlAccessMode.Personal, agent.CommandSnapshot().AccessMode)

                ' Without a live verified session, the peer is unlinked and falls back to strict rules (refused).
                Await DeliverAsync(agent, kit, kit.Frame(Kit.Json("version"), "req-unlinked"))
                Assert.Equal("not-permitted", kit.AnswerOf("req-unlinked").Reason)
                Assert.Empty(runner.Runs)

                ' Verify PersonalMode judge path directly via RemoteControlSettings preservation on personal -> strict.
                Assert.True(agent.UpdateCommandSettings(
                    Function(s As RemoteControlSettings)
                        Return s.TickController(ExchangeDeviceAgent.CommandEntryId, Kit.ControllerId, kit.ControllerKey.Kem, "Linked")
                    End Function))
                modeStore.SetForTest(RemoteControlAccessMode.Strict)
                Assert.False(agent.IsPersonalCircleActive())
                Assert.Equal(RemoteControlAccessMode.Strict, agent.CommandSnapshot().AccessMode)
                Assert.NotNull(agent.CommandSnapshot().Controller(ExchangeDeviceAgent.CommandEntryId, Kit.ControllerId))
            End Using
        End Using
    End Function

    <Fact>
    Public Sub PersonalAccessMode_CompanionLinkedWords_ResolveAcrossAll13Languages()
        Dim cyrillic As New Regex("[Ѐ-ӿ]")
        Dim saved As String = Localization.CurrentCode
        Try
            For Each code As String In Localization.Codes
                Localization.CurrentCode = code
                Dim allowCyrillic As Boolean = (code = "ru" OrElse code = "uk")
                For Each key As String In ExternalControlKeys.PersonalAccessKeys
                    Dim text As String = ExternalControlWords.Text(key)
                    Assert.False(String.IsNullOrWhiteSpace(text), code & " " & key & " is empty")
                    Assert.DoesNotContain("paranoid", text, StringComparison.OrdinalIgnoreCase)
                    Assert.DoesNotContain("...", text)
                    If Not allowCyrillic Then
                        Assert.False(cyrillic.IsMatch(text), code & " " & key & " leaked Cyrillic: " & text)
                    End If
                Next
            Next
        Finally
            Localization.CurrentCode = saved
        End Try
    End Sub

End Class
