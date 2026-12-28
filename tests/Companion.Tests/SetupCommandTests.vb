Option Strict On

Imports System.Collections.Generic
Imports System.Linq
Imports System.Threading.Tasks
Imports FastMediaSorterCompanion
Imports FastMediaSorterCompanion.AppCommands
Imports Xunit

''' <summary>
''' The five <c>setup</c> verbs (ticket FMSWIN-0747, canon:CANONR-0402): the two consent switches and the grants of the External
''' control page, set by the person's own command on this computer. What is held here: nothing is widened without <c>--yes</c>, no
''' other device reaches the verbs, one class is granted in one call, and no key, login or server is in an answer.
''' </summary>
<Collection("Exchange device host")>
Public Class SetupCommandTests

    Private Const DeviceId As String = "dev-ctl-1"
    Private Const DeviceName As String = "Phone of the person"
    Private Const Entry As String = ExchangeDeviceAgent.CommandEntryId

    Private Shared Function Parse(ParamArray words As String()) As ParsedCommand
        Dim parsed As ParsedCommand = Nothing
        Dim refusal As ParseRefusal = CommandLineParser.Parse(words, ShareManagerCommandTable.Build(), parsed)
        Assert.True(refusal Is Nothing, "refused: " & If(refusal Is Nothing, "", refusal.Detail & " " & refusal.Token))
        Return parsed
    End Function

    Private Shared Function RefusalOf(fromRemoteShell As Boolean, ParamArray words As String()) As ParseRefusal
        Dim refusal As ParseRefusal = Nothing
        ShareManagerSetupCli.ValidateArguments(Parse(words), refusal, fromRemoteShell)
        Return refusal
    End Function

    Private Shared Function TicketReceiveObject(response As CommandResponse) As JsonObject
        Dim raw As Object = Nothing
        Assert.True(response.Data IsNot Nothing AndAlso response.Data.TryGet("ticketReceive", raw))
        Dim obj As JsonObject = TryCast(raw, JsonObject)
        Assert.NotNull(obj)
        Return obj
    End Function

    Private NotInheritable Class FailingSettingsPort
        Implements IExchangeSettingsPort

        Public Function GetValue(name As String) As String Implements IExchangeSettingsPort.GetValue
            Return ""
        End Function

        Public Sub SetValue(name As String, value As String) Implements IExchangeSettingsPort.SetValue
            Throw New UnauthorizedAccessException("read-only")
        End Sub

        Public Sub DeleteValue(name As String) Implements IExchangeSettingsPort.DeleteValue
            Throw New UnauthorizedAccessException("read-only")
        End Sub
    End Class

    Private Shared Function Devices(kem As String) As IReadOnlyList(Of RemoteControlCandidate)
        Return New List(Of RemoteControlCandidate) From {New RemoteControlCandidate(DeviceId, kem, DeviceName, True)}
    End Function

    Private Shared Function Grant(agent As ExchangeDeviceAgent, kem As String, risk As String, consent As String, Optional id As String = DeviceId) As Task(Of CommandResponse)
        Return ShareManagerSetupCli.GrantAsync(Parse("setup", "grant", id, "--class", risk, "--consent", consent, "--yes"), "r1", agent, Function() Devices(kem))
    End Function

    Private Shared Function HeldBy(agent As ExchangeDeviceAgent) As RemoteControlGrant
        Return agent.CommandSnapshot().Controller(Entry, DeviceId)
    End Function

    ' ---------------------------------------------------------------- who may ask, and what must be said aloud

    <Theory>
    <InlineData("setup allow-commands on")>
    <InlineData("setup listen on")>
    <InlineData("setup ticket-receive on")>
    <InlineData("setup ticket-receive on --folder C:\Inbox")>
    <InlineData("setup server-features on")>
    <InlineData("setup lan-only off")>
    <InlineData("setup lan-viewers on --port 8765")>
    Public Sub Turning_a_switch_on_needs_yes_by_name(line As String)
        Dim refusal As ParseRefusal = RefusalOf(False, line.Split(" "c))
        Assert.NotNull(refusal)
        Assert.Equal(CommandReasons.BadArgument, refusal.Reason)
        Assert.Equal(CommandExit.Usage, CommandReasons.ExitOf(refusal.Reason))
        Assert.Equal("--yes", refusal.Token)
        Assert.Contains("--yes", ShareManagerCommandText.ForRefusal(refusal))
        Assert.Null(RefusalOf(False, (line & " --yes").Split(" "c)))
    End Sub

    <Fact>
    Public Sub A_grant_without_yes_is_refused_by_name()
        Dim parsed As ParsedCommand = Nothing
        Dim refusal As ParseRefusal = CommandLineParser.Parse({"setup", "grant", DeviceId, "--class", "safe", "--consent", "ask"}, ShareManagerCommandTable.Build(), parsed)
        If refusal Is Nothing Then ShareManagerSetupCli.ValidateArguments(parsed, refusal)
        Assert.NotNull(refusal)
        Assert.Equal(CommandExit.Usage, CommandReasons.ExitOf(refusal.Reason))
        Assert.Contains("yes", refusal.Token)
    End Sub

    <Theory>
    <InlineData("setup allow-commands off")>
    <InlineData("setup listen off")>
    <InlineData("setup revoke dev-ctl-1")>
    <InlineData("setup ticket-receive off")>
    <InlineData("setup server-features off")>
    <InlineData("setup lan-only on")>
    <InlineData("setup lan-viewers off")>
    <InlineData("setup status")>
    Public Sub Narrowing_and_reading_need_no_yes(line As String)
        Assert.Null(RefusalOf(False, line.Split(" "c)))
    End Sub

    <Theory>
    <InlineData("setup allow-commands on --yes")>
    <InlineData("setup listen on --yes")>
    <InlineData("setup grant dev-ctl-1 --class runs-code --consent always --yes")>
    <InlineData("setup revoke dev-ctl-1")>
    <InlineData("setup ticket-receive on --folder C:\Inbox --yes")>
    <InlineData("setup ticket-receive off")>
    <InlineData("setup status")>
    Public Sub A_shell_opened_for_another_device_has_no_setup_verb(line As String)
        Dim refusal As ParseRefusal = RefusalOf(True, line.Split(" "c))
        Assert.NotNull(refusal)
        Assert.Equal(CommandReasons.UnknownVerb, refusal.Reason)
    End Sub

    <Theory>
    <InlineData("exchange link --out C:\link.fmslink")>
    <InlineData("exchange device-remove --device dev-ctl-1 --yes")>
    <InlineData("exchange mode personal --yes")>
    Public Sub A_shell_opened_for_another_device_has_no_personal_mode_verb(line As String)
        Dim refusal As ParseRefusal = Nothing
        ShareManagerAccountCli.ValidateArguments(Parse(line.Split(" "c)), refusal, fromRemoteShell:=True)
        Assert.NotNull(refusal)
        Assert.Equal(CommandReasons.UnknownVerb, refusal.Reason)
    End Sub

    <Fact>
    Public Sub No_setup_verb_is_offered_to_another_device_and_all_but_status_work_with_the_setting_off()
        Dim specs As List(Of CommandSpec) = ShareManagerCommandTable.Build().Commands.Where(Function(c) c.Name.StartsWith("setup ", StringComparison.Ordinal)).ToList()
        Assert.Equal(9, specs.Count)
        For Each spec As CommandSpec In specs
            Assert.True(spec.Remote Is Nothing, spec.Name & " is remote")
            Assert.True(ShareManagerSetupCli.IsSetupVerb(spec.Name))
            Assert.Equal(spec.Name <> ShareManagerSetupCli.StatusVerb, CommandDispatch.IsAdmittedByRisk(spec, False, False))
        Next
    End Sub

    <Theory>
    <InlineData("all")>
    <InlineData("everything")>
    Public Sub There_is_no_class_that_means_every_class(name As String)
        Dim parsed As ParsedCommand = Nothing
        Assert.NotNull(CommandLineParser.Parse({"setup", "grant", DeviceId, "--class", name, "--consent", "always", "--yes"}, ShareManagerCommandTable.Build(), parsed))
    End Sub

    ' ---------------------------------------------------------------- the two switches

    <Fact>
    Public Sub Allow_commands_writes_once_and_says_what_was_turned_on()
        Dim value As Boolean = False
        Dim writes As Integer = 0
        Dim read As Func(Of Boolean) = Function() value
        Dim write As Action(Of Boolean) = Sub(v)
                                              value = v
                                              writes += 1
                                          End Sub
        Dim answer As CommandResponse = ShareManagerSetupCli.AllowCommands(Parse("setup", "allow-commands", "on", "--yes"), "r1", read, write)
        Assert.Equal(CommandExit.Done, answer.ExitCode)
        Assert.True(value)
        Assert.True(answer.Data.GetBool("allowCommands", False))
        Assert.True(ShareManagerSetupCli.Changed(answer))
        Assert.Contains(AppCommandsText.SettingLabel(), answer.Message)

        Dim again As CommandResponse = ShareManagerSetupCli.AllowCommands(Parse("setup", "allow-commands", "on", "--yes"), "r2", read, write)
        Assert.Equal(CommandExit.Done, again.ExitCode)
        Assert.False(ShareManagerSetupCli.Changed(again))
        Assert.Equal(1, writes)

        Dim off As CommandResponse = ShareManagerSetupCli.AllowCommands(Parse("setup", "allow-commands", "off"), "r3", read, write)
        Assert.False(value)
        Assert.False(off.Data.GetBool("allowCommands", True))
        Assert.True(ShareManagerSetupCli.Changed(off))
    End Sub

    <Fact>
    Public Sub A_setting_that_does_not_keep_the_value_is_a_failure_not_a_success()
        Dim answer As CommandResponse = ShareManagerSetupCli.AllowCommands(Parse("setup", "allow-commands", "on", "--yes"), "r1", Function() False, Sub(v) Return)
        Assert.Equal(CommandReasons.OperationFailed, answer.Reason)
        Assert.False(ShareManagerSetupCli.Changed(answer))
    End Sub

    <Fact>
    Public Sub Listen_moves_the_share_managers_own_switch_and_nobody_elses()
        Dim port As New ExchangeDeviceAgentTests.MemoryPort()
        Dim manager As New ExchangeRegistryCommandSwitch(ExchangeCommandProgram.ShareManager, port)
        Dim news As Integer = 0
        AddHandler manager.Changed, Sub(sender, e) news += 1
        Dim answer As CommandResponse = ShareManagerSetupCli.Listen(Parse("setup", "listen", "on", "--yes"), "r1", manager)
        Assert.Equal(CommandExit.Done, answer.ExitCode)
        Assert.True(answer.Data.GetBool("listening", False))
        Assert.True(manager.IsOn)
        Assert.Equal(1, news)
        Assert.True(New ExchangeRegistryCommandSwitch(ExchangeCommandProgram.ShareManager, port).IsOn)
        Assert.False(New ExchangeRegistryCommandSwitch(ExchangeCommandProgram.Viewer, port).IsOn)

        Assert.False(ShareManagerSetupCli.Changed(ShareManagerSetupCli.Listen(Parse("setup", "listen", "on", "--yes"), "r2", manager)))
        Assert.True(ShareManagerSetupCli.Changed(ShareManagerSetupCli.Listen(Parse("setup", "listen", "off"), "r3", manager)))
        Assert.False(manager.IsOn)
    End Sub

    ' ---------------------------------------------------------------- the grants

    <Fact>
    Public Async Function A_grant_gives_the_named_class_and_a_second_call_changes_only_its_consent() As Task
        Using rig As New ExchangeDeviceAgentTests.Rig(), key As ExchangeDeviceKey = ExchangeDeviceKey.Generate()
            rig.Ports.CommandRunner = New RemoteCommandBindingTests.CountingRunner()
            Using agent As ExchangeDeviceAgent = rig.NewAgent()
                Dim answer As CommandResponse = Await Grant(agent, key.Kem, "device-power", "ask")
                Assert.Equal(CommandExit.Done, answer.ExitCode)
                Assert.True(ShareManagerSetupCli.Changed(answer))
                Assert.Equal("device-power", answer.Data.GetString("class"))
                Assert.Equal("ask", answer.Data.GetString("consent"))
                Assert.Contains(DeviceName, answer.Message)
                Assert.DoesNotContain(key.Kem, answer.ToLine())
                Dim held As RemoteControlGrant = HeldBy(agent)
                Assert.True(held.IsGranted(RemoteControlRisk.DevicePower))
                Assert.Equal(RemoteControlConsent.Ask, held.ConsentFor(RemoteControlRisk.DevicePower))
                Assert.False(held.IsGranted(RemoteControlRisk.Safe), "single-class grant does not auto-grant safe")
                Assert.False(held.IsGranted(RemoteControlRisk.RunsCode), "a class nobody named was granted")
                Assert.False(held.IsGranted(RemoteControlRisk.ReadsUserData), "a class nobody named was granted")

                Assert.False(ShareManagerSetupCli.Changed(Await Grant(agent, key.Kem, "device-power", "ask")))
                Assert.True(ShareManagerSetupCli.Changed(Await Grant(agent, key.Kem, "device-power", "always")))
                Assert.Equal(RemoteControlConsent.Always, HeldBy(agent).ConsentFor(RemoteControlRisk.DevicePower))
            End Using
        End Using
    End Function

    <Fact>
    Public Async Function A_device_the_account_does_not_list_gets_nothing() As Task
        Using rig As New ExchangeDeviceAgentTests.Rig(), key As ExchangeDeviceKey = ExchangeDeviceKey.Generate()
            rig.Ports.CommandRunner = New RemoteCommandBindingTests.CountingRunner()
            Using agent As ExchangeDeviceAgent = rig.NewAgent()
                Dim answer As CommandResponse = Await Grant(agent, key.Kem, "safe", "always", "dev-stranger")
                Assert.Equal(CommandReasons.TargetMissing, answer.Reason)
                Assert.Empty(agent.CommandSnapshot().Controllers(Entry))

                ' No account at all: said at once, with no wait for a list that will not come.
                Dim line As ParsedCommand = Parse("setup", "grant", DeviceId, "--class", "safe", "--consent", "ask", "--yes")
                Dim unsigned As CommandResponse = Await ShareManagerSetupCli.GrantAsync(line, "r2", agent)
                Assert.Equal(CommandReasons.TargetMissing, unsigned.Reason)
                Dim dormant As CommandResponse = Await ShareManagerSetupCli.GrantAsync(line, "r3", Nothing)
                Assert.Equal(CommandReasons.TargetMissing, dormant.Reason)
            End Using
        End Using
    End Function

    <Fact>
    Public Async Function Revoke_takes_every_class_at_once_and_is_done_when_there_is_nothing_to_take() As Task
        Using rig As New ExchangeDeviceAgentTests.Rig(), key As ExchangeDeviceKey = ExchangeDeviceKey.Generate()
            rig.Ports.CommandRunner = New RemoteCommandBindingTests.CountingRunner()
            Using agent As ExchangeDeviceAgent = rig.NewAgent()
                Await Grant(agent, key.Kem, "safe", "always")
                Await Grant(agent, key.Kem, "runs-code", "ask")
                Dim answer As CommandResponse = ShareManagerSetupCli.Revoke(Parse("setup", "revoke", DeviceId), "r1", agent)
                Assert.True(ShareManagerSetupCli.Changed(answer))
                Assert.Null(HeldBy(agent))
                Dim again As CommandResponse = ShareManagerSetupCli.Revoke(Parse("setup", "revoke", DeviceId), "r2", agent)
                Assert.Equal(CommandExit.Done, again.ExitCode)
                Assert.False(ShareManagerSetupCli.Changed(again))
                Assert.False(ShareManagerSetupCli.Changed(ShareManagerSetupCli.Revoke(Parse("setup", "revoke", DeviceId), "r3", Nothing)))
            End Using
        End Using
    End Function

    <Fact>
    Public Async Function Status_names_devices_and_grants_and_publishes_no_key() As Task
        Using rig As New ExchangeDeviceAgentTests.Rig(), key As ExchangeDeviceKey = ExchangeDeviceKey.Generate()
            rig.Ports.CommandRunner = New RemoteCommandBindingTests.CountingRunner()
            Using agent As ExchangeDeviceAgent = rig.NewAgent()
                Await Grant(agent, key.Kem, "safe", "always")
                Dim answer As CommandResponse = ShareManagerSetupCli.Status("r1", agent, True, False, Devices(key.Kem))
                Dim line As String = answer.ToLine()
                Assert.True(answer.Data.GetBool("allowCommands", False))
                Assert.False(answer.Data.GetBool("listening", True))
                Assert.Contains(DeviceId, line)
                Assert.Contains(DeviceName, line)
                Assert.Contains("""product"":""""", line)
                Assert.Contains("""safe"":""always""", line)
                Assert.DoesNotContain(key.Kem, line)
                ' A device that holds a grant and has left the list is still named, so that it can be revoked.
                Assert.Contains(DeviceId, ShareManagerSetupCli.Status("r2", agent, True, False, New List(Of RemoteControlCandidate)()).ToLine())
                Assert.DoesNotContain(DeviceId, ShareManagerSetupCli.Status("r3", Nothing, False, False).ToLine())
            End Using
        End Using
    End Function

    ' ---------------------------------------------------------------- an elevated program (FMSWIN-1321)

    <Fact>
    Public Async Function Grant_from_an_elevated_program_saves_and_says_what_is_still_refused() As Task
        Using rig As New ExchangeDeviceAgentTests.Rig(), key As ExchangeDeviceKey = ExchangeDeviceKey.Generate()
            rig.Ports.CommandRunner = New RemoteCommandBindingTests.CountingRunner()
            Using agent As ExchangeDeviceAgent = rig.NewAgent()
                Dim answer As CommandResponse = Await ShareManagerSetupCli.GrantAsync(
                    Parse("setup", "grant", DeviceId, "--class", "runs-code", "--consent", "always", "--yes"), "r1", agent,
                    Function() Devices(key.Kem), elevated:=True)
                Assert.Equal(CommandExit.Done, answer.ExitCode)
                Assert.True(answer.Data.GetBool("elevated", False))
                Assert.Contains(ShareManagerSetupCli.ElevationWarning(), answer.Message)
                ' A verb an elevated program still answers carries no warning.
                Dim answered As CommandResponse = Await ShareManagerSetupCli.GrantAsync(
                    Parse("setup", "grant", DeviceId, "--verb", "device status", "--consent", "always", "--yes"), "r2", agent,
                    Function() Devices(key.Kem), elevated:=True)
                Assert.True(answered.Data.GetBool("elevated", False))
                Assert.DoesNotContain(ShareManagerSetupCli.ElevationWarning(), answered.Message)
            End Using
        End Using
    End Function

    <Fact>
    Public Sub Status_says_whether_the_program_is_elevated()
        Dim elevated As CommandResponse = ShareManagerSetupCli.Status("r1", Nothing, True, True, elevated:=True)
        Assert.True(elevated.Data.GetBool("elevated", False))
        Assert.Contains(ShareManagerSetupCli.ElevationWarning(), elevated.Message)
        Dim plain As CommandResponse = ShareManagerSetupCli.Status("r2", Nothing, True, True)
        Assert.False(plain.Data.GetBool("elevated", True))
        Assert.DoesNotContain(ShareManagerSetupCli.ElevationWarning(), plain.Message)
    End Sub

    ' ---------------------------------------------------------------- ticket receiving (FMSWIN-0754)

    <Fact>
    Public Sub Ticket_receive_on_sets_folder_and_switch_once_and_off_keeps_folder()
        Dim port As New ExchangeDeviceAgentTests.MemoryPort()
        Dim existing As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase) From {"D:\Tickets\InboxA", "D:\Tickets\InboxB"}
        Dim settings As New TicketReceiveSettings(port, Function(p) existing.Contains(p))
        Dim news As Integer = 0
        AddHandler settings.Changed, Sub(sender, e) news += 1

        Dim [on] As CommandResponse = ShareManagerSetupCli.TicketReceive(
            Parse("setup", "ticket-receive", "on", "--folder", "D:\Tickets\InboxA", "--yes"), "r1", settings, Nothing)
        Assert.Equal(CommandExit.Done, [on].ExitCode)
        Assert.True([on].Data.GetBool("enabled", False))
        Assert.True([on].Data.GetBool("folderExists", False))
        Assert.False([on].Data.GetBool("roleDeclared", True))
        Assert.True(ShareManagerSetupCli.Changed([on]))
        Assert.Equal(1, news)
        Assert.True(settings.IsEnabled())
        Assert.Equal("D:\Tickets\InboxA", settings.InboxFolder())
        Assert.Contains(Localization.T("Принимать тикеты с телефона"), [on].Message)
        Assert.DoesNotContain("InboxA", [on].ToLine())

        ' Repeating the same state and folder is idempotent and raises no event.
        Dim again As CommandResponse = ShareManagerSetupCli.TicketReceive(
            Parse("setup", "ticket-receive", "on", "--folder", "D:\Tickets\InboxA", "--yes"), "r2", settings, Nothing)
        Assert.Equal(CommandExit.Done, again.ExitCode)
        Assert.False(ShareManagerSetupCli.Changed(again))
        Assert.Equal(1, news)

        ' Changing the folder while already on updates the folder and raises one change.
        Dim moved As CommandResponse = ShareManagerSetupCli.TicketReceive(
            Parse("setup", "ticket-receive", "on", "--folder", "D:\Tickets\InboxB", "--yes"), "r3", settings, Nothing)
        Assert.Equal(CommandExit.Done, moved.ExitCode)
        Assert.True(ShareManagerSetupCli.Changed(moved))
        Assert.Equal("D:\Tickets\InboxB", settings.InboxFolder())
        Assert.Equal(2, news)

        ' Turning off needs no --yes, keeps the configured folder, and narrows cleanly.
        Dim off As CommandResponse = ShareManagerSetupCli.TicketReceive(
            Parse("setup", "ticket-receive", "off"), "r4", settings, Nothing)
        Assert.Equal(CommandExit.Done, off.ExitCode)
        Assert.False(off.Data.GetBool("enabled", True))
        Assert.True(off.Data.GetBool("folderExists", False))
        Assert.True(ShareManagerSetupCli.Changed(off))
        Assert.False(settings.IsEnabled())
        Assert.Equal("D:\Tickets\InboxB", settings.InboxFolder())
        Assert.Equal(3, news)

        ' Turning back on without --folder reuses the stored existing folder.
        Dim resumed As CommandResponse = ShareManagerSetupCli.TicketReceive(
            Parse("setup", "ticket-receive", "on", "--yes"), "r5", settings, Nothing)
        Assert.Equal(CommandExit.Done, resumed.ExitCode)
        Assert.True(resumed.Data.GetBool("enabled", False))
        Assert.True(resumed.Data.GetBool("folderExists", False))
        Assert.True(ShareManagerSetupCli.Changed(resumed))
        Assert.Equal(4, news)
    End Sub

    <Fact>
    Public Sub Ticket_receive_refuses_missing_or_invalid_folder_and_folder_with_off()
        Dim port As New ExchangeDeviceAgentTests.MemoryPort()
        Dim existing As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase) From {"D:\Tickets\Real"}
        Dim settings As New TicketReceiveSettings(port, Function(p) existing.Contains(p))

        ' No configured folder and no --folder: exit 10 naming --folder.
        Dim noFolder As CommandResponse = ShareManagerSetupCli.TicketReceive(
            Parse("setup", "ticket-receive", "on", "--yes"), "r1", settings, Nothing)
        Assert.Equal(CommandReasons.BadArgument, noFolder.Reason)
        Assert.Equal(CommandExit.Usage, noFolder.ExitCode)
        Assert.Contains("--folder", noFolder.Message)
        Assert.Equal(0, port.Writes)

        ' Named folder does not exist: exit 11 target-missing, nothing written.
        Dim missing As CommandResponse = ShareManagerSetupCli.TicketReceive(
            Parse("setup", "ticket-receive", "on", "--folder", "D:\Tickets\Gone", "--yes"), "r2", settings, Nothing)
        Assert.Equal(CommandReasons.TargetMissing, missing.Reason)
        Assert.Equal(CommandExit.NotReady, missing.ExitCode)
        Assert.Equal(0, port.Writes)

        ' Wildcard / malformed path: exit 10 bad-argument before anything runs.
        Dim badPath As ParseRefusal = RefusalOf(False, "setup", "ticket-receive", "on", "--folder", "D:\Tickets\*bad", "--yes")
        Assert.NotNull(badPath)
        Assert.Equal(CommandReasons.BadArgument, badPath.Reason)
        Assert.Equal("--folder", badPath.Token)

        ' --folder is refused with off.
        Dim folderOnOff As ParseRefusal = RefusalOf(False, "setup", "ticket-receive", "off", "--folder", "D:\Tickets\Real")
        Assert.NotNull(folderOnOff)
        Assert.Equal(CommandReasons.BadArgument, folderOnOff.Reason)
        Assert.Equal("--folder", folderOnOff.Token)

        ' Stored folder disappeared on disk: turning on without --folder is target-missing.
        settings.SetInboxFolder("D:\Tickets\Gone")
        Dim goneStored As CommandResponse = ShareManagerSetupCli.TicketReceive(
            Parse("setup", "ticket-receive", "on", "--yes"), "r3", settings, Nothing)
        Assert.Equal(CommandReasons.TargetMissing, goneStored.Reason)
        Assert.False(settings.IsEnabled())
    End Sub

    <Fact>
    Public Sub Ticket_receive_write_failure_is_a_failure_not_a_success()
        Dim settings As New TicketReceiveSettings(New FailingSettingsPort(), Function(p) True)
        Dim answer As CommandResponse = ShareManagerSetupCli.TicketReceive(
            Parse("setup", "ticket-receive", "on", "--folder", "D:\Tickets\Inbox", "--yes"), "r1", settings, Nothing)
        Assert.Equal(CommandReasons.OperationFailed, answer.Reason)
        Assert.False(ShareManagerSetupCli.Changed(answer))
    End Sub

    <Fact>
    Public Sub Status_reports_ticket_receive_state_and_role_declared_without_path()
        Using rig As New ExchangeDeviceAgentTests.Rig()
            Dim ownId As String = ExchangeIds.NewId()
            rig.Ports.Accounts.Save(New ExchangeAccount("ex.example:443", "alice", "SHA256:00", ExchangeCertificateKind.Pinned, ownId, "PC"))
            Dim ticketPort As New ExchangeDeviceAgentTests.MemoryPort()
            Dim existing As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase) From {"D:\SecretInbox\Tickets"}
            Dim settings As New TicketReceiveSettings(ticketPort, Function(p) existing.Contains(p))
            rig.Ports.TicketReceive = settings

            Using agent As ExchangeDeviceAgent = rig.NewAgent()
                Dim before As CommandResponse = ShareManagerSetupCli.Status("r1", agent, True, False, New List(Of RemoteControlCandidate)(), settings)
                Dim beforeState As JsonObject = TicketReceiveObject(before)
                Assert.False(beforeState.GetBool("enabled", True))
                Assert.False(beforeState.GetBool("folderExists", True))
                Assert.False(beforeState.GetBool("roleDeclared", True))

                Dim ignored As Boolean = False
                Assert.True(settings.Apply(True, "D:\SecretInbox\Tickets", ignored))
                Dim stateFile As New TicketAgentState(rig.Folder, ownId)
                stateFile.SetRoleDeclared(True)

                Dim active As CommandResponse = ShareManagerSetupCli.Status("r2", agent, True, True, New List(Of RemoteControlCandidate)(), settings)
                Dim activeState As JsonObject = TicketReceiveObject(active)
                Assert.True(activeState.GetBool("enabled", False))
                Assert.True(activeState.GetBool("folderExists", False))
                Assert.True(activeState.GetBool("roleDeclared", False))
                Assert.DoesNotContain("SecretInbox", active.ToLine())

                ' Missing folder while enabled reports enabled=true, folderExists=false.
                existing.Clear()
                Dim gone As CommandResponse = ShareManagerSetupCli.Status("r3", agent, True, True, New List(Of RemoteControlCandidate)(), settings)
                Dim goneState As JsonObject = TicketReceiveObject(gone)
                Assert.True(goneState.GetBool("enabled", False))
                Assert.False(goneState.GetBool("folderExists", True))
                Assert.True(goneState.GetBool("roleDeclared", False))
            End Using
        End Using
    End Sub

    ' ---------------------------------------------------------------- what the person can read afterwards

    <Fact>
    Public Sub The_persons_log_names_the_verb_and_the_process_and_no_value()
        Dim line As String = ShareManagerSetupCli.PersonLogLine(
            Parse("setup", "grant", DeviceId, "--class", "runs-code", "--consent", "always", "--yes"), 4242, "THISPC", New DateTimeOffset(2026, 12, 11, 10, 0, 0, TimeSpan.Zero))
        Assert.Contains("setup grant", line)
        Assert.Contains("4242", line)
        Assert.Contains("THISPC", line)
        Assert.DoesNotContain(DeviceId, line)
        Assert.DoesNotContain("runs-code", line)
        Assert.DoesNotContain(vbLf, line.TrimEnd())

        Dim ticketLine As String = ShareManagerSetupCli.PersonLogLine(
            Parse("setup", "ticket-receive", "on", "--folder", "D:\PrivateTickets", "--yes"), 5151, "THISPC", New DateTimeOffset(2026, 12, 12, 6, 0, 0, TimeSpan.Zero))
        Assert.Contains("setup ticket-receive", ticketLine)
        Assert.Contains("5151", ticketLine)
        Assert.DoesNotContain("PrivateTickets", ticketLine)
        Assert.DoesNotContain("D:\", ticketLine)
    End Sub

    ' ---------------------------------------------------------------- Google Drive and per-carrier isolation (FMSWIN-0760)

    <Fact>
    Public Async Function Grant_and_status_work_on_drive_only_host_and_disambiguate_by_transport() As Task
        Using rig As New ExchangeDeviceAgentTests.Rig(), serverKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate(), driveKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate()
            rig.Ports.CommandRunner = New RemoteCommandBindingTests.CountingRunner()
            Dim ownDriveId As String = "dev-pc-drive"
            rig.Ports.DriveDeviceId = Function() ownDriveId
            Dim driveSnap As New ExchangeDirectorySnapshot(1, {
                New ExchangeDeviceRecord("{}", ownDriveId, "This PC", "fms-windows", "1.0", "windows", Array.Empty(Of String)(), ExchangeWire.PresenceOnline, "",
                                         e2eKem:=ExchangeDeviceKey.Generate().Kem, capabilities:={ExchangeSealedNames.CapabilityE2e}),
                New ExchangeDeviceRecord("{}", DeviceId, "Phone Drive", "fms-android", "1.0", "android", Array.Empty(Of String)(), ExchangeWire.PresenceOnline, "",
                                         e2eKem:=driveKey.Kem, capabilities:={ExchangeSealedNames.CapabilityE2e})
            }, Array.Empty(Of ExchangeResourceRecord)(), Array.Empty(Of ExchangeBroadcastRecord)())
            rig.Ports.DriveDirectory = Function() driveSnap

            Using agent As ExchangeDeviceAgent = rig.NewAgent()
                ' Drive-only host (no exchange server configured): setup grant succeeds via Drive without --transport.
                Dim driveOnly As CommandResponse = Await ShareManagerSetupCli.GrantAsync(
                    Parse("setup", "grant", DeviceId, "--class", "safe", "--consent", "always", "--yes"),
                    "r-drv", agent, hasDriveSignIn:=Function() True)
                Assert.Equal(CommandExit.Done, driveOnly.ExitCode)
                Assert.Equal("drive", driveOnly.Data.GetString("transport"))
                Assert.NotNull(agent.CommandSnapshot().Controller(ExchangeDeviceAgent.DriveCommandEntryId, DeviceId))
                Assert.Null(agent.CommandSnapshot().Controller(Entry, DeviceId))

                ' --transport server targets only the server entry when both carriers share the same deviceId.
                Dim dualCandidates As New List(Of RemoteControlCandidate) From {
                    New RemoteControlCandidate(DeviceId, serverKey.Kem, "Phone Server", True, "", "fms-android", RemoteControlTransportKind.Server),
                    New RemoteControlCandidate(DeviceId, driveKey.Kem, "Phone Drive", True, "", "fms-android", RemoteControlTransportKind.Drive)
                }
                Dim serverOnly As CommandResponse = Await ShareManagerSetupCli.GrantAsync(
                    Parse("setup", "grant", DeviceId, "--transport", "server", "--class", "reads-user-data", "--consent", "ask", "--yes"),
                    "r-srv", agent, Function() dualCandidates)
                Assert.Equal(CommandExit.Done, serverOnly.ExitCode)
                Assert.Equal("server", serverOnly.Data.GetString("transport"))
                Assert.True(agent.CommandSnapshot().Controller(Entry, DeviceId).IsGranted(RemoteControlRisk.ReadsUserData))

                ' setup status reports both carriers with distinct transport tokens, product, and no key material.
                Dim status As CommandResponse = ShareManagerSetupCli.Status("r-st", agent, True, True, dualCandidates)
                Dim statusLine As String = status.ToLine()
                Assert.Contains("""transport"":""server""", statusLine)
                Assert.Contains("""transport"":""drive""", statusLine)
                Assert.Contains("""product"":""fms-android""", statusLine)
                Assert.DoesNotContain(serverKey.Kem, statusLine)
                Assert.DoesNotContain(driveKey.Kem, statusLine)

                ' setup revoke --transport drive clears only Drive grants and keeps exchange server grants.
                Dim revokeDrive As CommandResponse = ShareManagerSetupCli.Revoke(
                    Parse("setup", "revoke", DeviceId, "--transport", "drive"), "r-rev-d", agent)
                Assert.True(ShareManagerSetupCli.Changed(revokeDrive))
                Assert.Null(agent.CommandSnapshot().Controller(ExchangeDeviceAgent.DriveCommandEntryId, DeviceId))
                Assert.NotNull(agent.CommandSnapshot().Controller(Entry, DeviceId))

                ' setup revoke without --transport clears remaining server grants.
                Dim revokeAll As CommandResponse = ShareManagerSetupCli.Revoke(
                    Parse("setup", "revoke", DeviceId), "r-rev-all", agent)
                Assert.True(ShareManagerSetupCli.Changed(revokeAll))
                Assert.Null(agent.CommandSnapshot().Controller(Entry, DeviceId))
            End Using
        End Using
    End Function

    <Fact>
    Public Sub Account_cli_shell_refresh_triggers_only_on_account_state_transitions()
        For Each outcome As String In {ShareManagerCommandTable.AccountSignedIn, ShareManagerCommandTable.AccountRegistered,
                                       ShareManagerCommandTable.AccountSignedOut, ShareManagerCommandTable.AccountDeleted,
                                       ShareManagerCommandTable.AccountCleanupIncomplete}
            Dim data As New JsonObject()
            data.Add("outcome", outcome)
            Assert.True(ShareManagerAccountCli.ShouldRefreshShell(CommandResponse.Done("r1", "ok", data)), outcome)
        Next
        For Each outcome As String In {ShareManagerCommandTable.AccountAlready, ShareManagerCommandTable.AccountNone, ShareManagerCommandTable.AccountUntrusted}
            Dim data As New JsonObject()
            data.Add("outcome", outcome)
            Assert.False(ShareManagerAccountCli.ShouldRefreshShell(CommandResponse.Done("r2", "ok", data)), outcome)
        Next
        Assert.False(ShareManagerAccountCli.ShouldRefreshShell(CommandResponse.ForReason("r3", CommandReasons.Network, "err")))
    End Sub

    <Fact>
    Public Async Function Grant_verb_grants_single_verb_syncs_base_verbs_and_enforces_one_of_and_confirm_device() As Task
        Dim manifest As CommandManifest = ShareManagerCommandTable.Build()
        Dim bothParsed As ParsedCommand = Nothing
        Assert.NotNull(CommandLineParser.Parse({"setup", "grant", DeviceId, "--class", "safe", "--verb", "share list", "--consent", "ask", "--yes"}, manifest, bothParsed))
        Dim neitherParsed As ParsedCommand = Nothing
        Assert.NotNull(CommandLineParser.Parse({"setup", "grant", DeviceId, "--consent", "ask", "--yes"}, manifest, neitherParsed))

        Dim confirmAlways As ParseRefusal = RefusalOf(False, {"setup", "grant", DeviceId, "--verb", "share add", "--consent", "always", "--yes"})
        Assert.NotNull(confirmAlways)
        Assert.Equal(CommandReasons.BadArgument, confirmAlways.Reason)
        Assert.Equal("--consent", confirmAlways.Token)

        Using rig As New ExchangeDeviceAgentTests.Rig(), key As ExchangeDeviceKey = ExchangeDeviceKey.Generate()
            rig.Ports.CommandRunner = New RemoteCommandBindingTests.CountingRunner()
            Using agent As ExchangeDeviceAgent = rig.NewAgent()
                Dim catVerbs As IReadOnlyList(Of RemoteControlVerbInfo) = ShareManagerRemoteTable.Catalogue.Verbs()
                Dim shareListMeta As RemoteControlVerbInfo = ShareManagerRemoteTable.Catalogue.TryGet("share list")
                Dim scheduleListMeta As RemoteControlVerbInfo = ShareManagerRemoteTable.Catalogue.TryGet("schedule list")
                Dim statusMeta As RemoteControlVerbInfo = ShareManagerRemoteTable.Catalogue.TryGet("status")
                Dim exchangeStatusMeta As RemoteControlVerbInfo = ShareManagerRemoteTable.Catalogue.TryGet("exchange status")
                Dim scheduleOpenMeta As RemoteControlVerbInfo = ShareManagerRemoteTable.Catalogue.TryGet("schedule open")

                Dim r1 As CommandResponse = Await ShareManagerSetupCli.GrantAsync(
                    Parse("setup", "grant", DeviceId, "--verb", "share list", "--consent", "always", "--yes"),
                    "r1", agent, Function() Devices(key.Kem))
                Assert.Equal(CommandExit.Done, r1.ExitCode)
                Assert.True(ShareManagerSetupCli.Changed(r1))
                Assert.Equal("share list", r1.Data.GetString("verb"))

                Dim afterFirst As RemoteControlGrant = HeldBy(agent)
                Assert.Equal(RemoteControlGrantLevel.Always, afterFirst.LevelFor(shareListMeta, catVerbs))
                Assert.Equal(RemoteControlGrantLevel.NoAccess, afterFirst.LevelFor(scheduleListMeta, catVerbs))
                Assert.Equal(RemoteControlGrantLevel.NoAccess, afterFirst.LevelFor(statusMeta, catVerbs))

                Dim repeat As CommandResponse = Await ShareManagerSetupCli.GrantAsync(
                    Parse("setup", "grant", DeviceId, "--verb", "share list", "--consent", "always", "--yes"),
                    "r2", agent, Function() Devices(key.Kem))
                Assert.False(ShareManagerSetupCli.Changed(repeat))

                ' Granting one base verb syncs all four base verbs (row-basics) without widening schedule open.
                Dim r3 As CommandResponse = Await ShareManagerSetupCli.GrantAsync(
                    Parse("setup", "grant", DeviceId, "--verb", "exchange status", "--consent", "ask", "--yes"),
                    "r3", agent, Function() Devices(key.Kem))
                Assert.True(ShareManagerSetupCli.Changed(r3))
                Dim afterBase As RemoteControlGrant = HeldBy(agent)
                Assert.Equal(RemoteControlGrantLevel.Ask, afterBase.LevelFor(statusMeta, catVerbs))
                Assert.Equal(RemoteControlGrantLevel.Ask, afterBase.LevelFor(exchangeStatusMeta, catVerbs))
                Assert.Equal(RemoteControlGrantLevel.NoAccess, afterBase.LevelFor(scheduleOpenMeta, catVerbs))

                Dim statusLine As String = ShareManagerSetupCli.Status("r4", agent, True, True, Devices(key.Kem)).ToLine()
                Assert.Contains("""reads-user-data"":""mixed""", statusLine)
                Assert.Contains("""verbs"":{", statusLine)
                Assert.Contains("""share list"":""always""", statusLine)
                Assert.Contains("""schedule list"":""no-access""", statusLine)
                Assert.Contains("""exchange status"":""ask""", statusLine)
            End Using
        End Using
    End Function

    <Theory>
    <InlineData("setup lan-viewers off --port 8765")>
    <InlineData("setup lan-viewers on --port 80 --yes")>
    <InlineData("setup lan-viewers on --port 70000 --yes")>
    Public Sub A_port_out_of_range_or_given_with_off_is_refused_by_name(line As String)
        Dim refusal As ParseRefusal = RefusalOf(False, line.Split(" "c))
        Assert.Equal("--port", refusal.Token)
    End Sub

    <Fact>
    Public Async Function Server_features_ask_for_the_prompt_once_and_a_declined_one_changes_nothing() As Task
        Dim enabled As Boolean = False
        Dim prompts As Integer = 0
        Dim answer As ServerFeatures.EnableResult = ServerFeatures.EnableResult.Declined
        Dim ports As New SetupSwitchPorts With {
            .SharingInstalled = Function() True,
            .CanEnable = Function() True,
            .FeaturesEnabled = Function() enabled,
            .HostMode = Function() ServerFeatures.ServerHostMode.UserSession,
            .Enable = Function()
                          prompts += 1
                          enabled = answer = ServerFeatures.EnableResult.Enabled
                          Return Task.FromResult(answer)
                      End Function}
        Dim declined As CommandResponse = Await ShareManagerSetupSwitchesCli.ServerFeaturesAsync(True, "r1", ports)
        Assert.Equal(CommandExit.Stopped, declined.ExitCode)
        answer = ServerFeatures.EnableResult.Enabled
        Dim done As CommandResponse = Await ShareManagerSetupSwitchesCli.ServerFeaturesAsync(True, "r2", ports)
        Assert.True(done.Data.GetBool("changed", False))
        Dim again As CommandResponse = Await ShareManagerSetupSwitchesCli.ServerFeaturesAsync(True, "r3", ports)
        Assert.False(again.Data.GetBool("changed", True))
        Assert.Equal(2, prompts)
    End Function

    <Fact>
    Public Async Function Server_features_of_a_service_or_a_package_are_not_turned_off() As Task
        Dim ports As New SetupSwitchPorts With {
            .FeaturesEnabled = Function() True,
            .CanWithdraw = Function() False}
        Dim response As CommandResponse = Await ShareManagerSetupSwitchesCli.ServerFeaturesAsync(False, "r1", ports)
        Assert.Equal(CommandExit.NotReady, response.ExitCode)
    End Function

    <Fact>
    Public Async Function A_refused_network_policy_is_a_failure_and_an_unchanged_one_is_not_applied() As Task
        Dim applied As Integer = 0
        Dim ports As New SetupSwitchPorts With {
            .ReadLanOnly = Function() False,
            .ApplyLanOnly = Function(value)
                                applied += 1
                                Return Task.FromResult(False)
                            End Function}
        Dim same As CommandResponse = Await ShareManagerSetupSwitchesCli.LanOnlyAsync(False, "r1", ports)
        Assert.False(same.Data.GetBool("changed", True))
        Dim refused As CommandResponse = Await ShareManagerSetupSwitchesCli.LanOnlyAsync(True, "r2", ports)
        Assert.Equal(CommandExit.Failed, refused.ExitCode)
        Assert.Equal(1, applied)
    End Function

    <Fact>
    Public Sub Viewers_and_port_are_written_off_air_and_the_port_is_refused_on_air()
        Dim allowed As Boolean = False
        Dim port As Integer = 8000
        Dim onAir As Boolean = True
        Dim ports As New SetupSwitchPorts With {
            .ReadLanViewers = Function() allowed,
            .ReadViewerPort = Function() port,
            .OnAir = Function() onAir,
            .WriteViewerPort = Sub(value) port = value,
            .WriteLanViewers = Function(value)
                                   allowed = value
                                   Return New LiveStartResult With {.Ok = True}
                               End Function}
        Dim busy As CommandResponse = ShareManagerSetupSwitchesCli.LanViewers(True, 8765, "r1", ports)
        Assert.Equal(CommandExit.NotReady, busy.ExitCode)
        Assert.False(allowed)
        onAir = False
        Dim done As CommandResponse = ShareManagerSetupSwitchesCli.LanViewers(True, 8765, "r2", ports)
        Assert.Equal(CommandExit.Done, done.ExitCode)
        Assert.True(allowed)
        Assert.Equal(8765, port)
        Assert.True(done.Data.GetBool("changed", False))
    End Sub

    <Fact>
    Public Sub Setup_cli_shell_refresh_triggers_only_on_changed_share_main_switches()
        Dim changedData As New JsonObject()
        changedData.Add("changed", True)
        Dim unchangedData As New JsonObject()
        unchangedData.Add("changed", False)

        For Each verb As String In {ShareManagerSetupSwitchesCli.ServerFeaturesVerb,
                                    ShareManagerSetupSwitchesCli.LanOnlyVerb,
                                    ShareManagerSetupSwitchesCli.LanViewersVerb,
                                    ShareManagerSetupCli.AllowVerb}
            Assert.True(ShareManagerSetupCli.ShouldRefreshShell(verb, CommandResponse.Done("r1", "ok", changedData)), verb)
            Assert.False(ShareManagerSetupCli.ShouldRefreshShell(verb, CommandResponse.Done("r2", "ok", unchangedData)), verb)
            Assert.False(ShareManagerSetupCli.ShouldRefreshShell(verb, CommandResponse.ForReason("r3", CommandReasons.OperationFailed, "err")), verb)
        Next
        For Each verb As String In {ShareManagerSetupCli.ListenVerb, ShareManagerSetupCli.GrantVerb,
                                    ShareManagerSetupCli.RevokeVerb, ShareManagerSetupCli.TicketReceiveVerb,
                                    ShareManagerSetupCli.StatusVerb}
            Assert.False(ShareManagerSetupCli.ShouldRefreshShell(verb, CommandResponse.Done("r4", "ok", changedData)), verb)
        Next
    End Sub

    <Fact>
    Public Sub Notify_live_parts_changed_rebuilds_open_folders_gate_and_publishing_availability()
        Dim serverOn As Boolean = False
        Dim ctx As New ManagerPageContext With {
            .IsFixture = True,
            .ReadServerFeatures = Function() serverOn,
            .ReadWorkerAvailable = Function() True,
            .ReadExchangeGate = Function() True,
            .ReadAccountStatus = Function() New ExchangeDeviceStatus(True, ExchangeAgentState.Online, "", Array.Empty(Of String)(),
                                                                     "d1", "PC", "user", "https://example.invalid",
                                                                     ExchangeCertificateKind.CaSigned, ""),
            .Parts = New FixedInstalledParts("sharing", "exchange-account")
        }

        Dim beforeTree As Sza.UiKit.Model.NavTree = ManagerUiCatalog.ShareMainTree(ctx)
        Dim foldersBefore As Sza.UiKit.Model.PageNode = FindPage(beforeTree, "folders")
        Dim pubBefore As Sza.UiKit.Model.PageNode = FindPage(beforeTree, "exchange-publishing")
        Assert.IsType(Of Sza.UiKit.Model.SettingsPage)(foldersBefore.Content.Invoke())
        Assert.Equal(Sza.UiKit.Model.PartState.Absent, pubBefore.Availability.Invoke().State)

        serverOn = True
        ManagerPageContext.NotifyLivePartsChanged()

        Dim afterTree As Sza.UiKit.Model.NavTree = ManagerUiCatalog.ShareMainTree(ctx)
        Dim foldersAfter As Sza.UiKit.Model.PageNode = FindPage(afterTree, "folders")
        Dim pubAfter As Sza.UiKit.Model.PageNode = FindPage(afterTree, "exchange-publishing")
        Assert.IsType(Of Sza.UiKit.Model.ListPage)(foldersAfter.Content.Invoke())
        Assert.Equal(Sza.UiKit.Model.PartState.Ready, pubAfter.Availability.Invoke().State)
    End Sub

    Private Shared Function FindPage(tree As Sza.UiKit.Model.NavTree, pageId As String) As Sza.UiKit.Model.PageNode
        For Each section As Sza.UiKit.Model.NavSection In tree.Sections
            For Each entry As Sza.UiKit.Model.NavEntry In section.Entries
                Dim page As Sza.UiKit.Model.PageNode = TryCast(entry, Sza.UiKit.Model.PageNode)
                If page IsNot Nothing AndAlso String.Equals(page.Id, pageId, StringComparison.Ordinal) Then Return page
            Next
        Next
        Throw New Xunit.Sdk.XunitException("Page not found: " & pageId)
    End Function

    Private NotInheritable Class FixedInstalledParts
        Implements Sza.UiKit.Host.IInstalledParts

        Private ReadOnly _ids As HashSet(Of String)

        Friend Sub New(ParamArray ids As String())
            _ids = New HashSet(Of String)(ids, StringComparer.Ordinal)
        End Sub

        Public ReadOnly Property SetId As String Implements Sza.UiKit.Host.IInstalledParts.SetId
            Get
                Return "fixture"
            End Get
        End Property

        Public Function Has(partId As String) As Boolean Implements Sza.UiKit.Host.IInstalledParts.Has
            Return _ids.Contains(partId)
        End Function
    End Class
End Class
