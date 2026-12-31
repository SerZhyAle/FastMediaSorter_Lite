Option Strict On

Imports System.IO
Imports System.Text.RegularExpressions
Imports FastMediaSorterCompanion
Imports Xunit

''' <summary>
''' Ticket FMSWIN-0372: the Share Manager said "sharing works" while the Windows Firewall dropped the
''' port, because the elevated rule writers deleted the shared rule NAME (and with it the Windows
''' service's rule) before adding their own. These facts hold the pure verdict of the port self-check
''' and the shape of the three rule writers; the live read and the elevated scripts are hand-run
''' (criterion 8 of the ticket).
''' </summary>
Public Class SharePortCheckTests

    Private Const Worker As String = "C:\ProgramData\FastMediaSorterCompanion\bin\fms-share-worker.exe"
    Private Const UserWorker As String = "C:\Users\u\AppData\Local\Programs\FastMediaSorter_LITE\companion\fms-share-worker.exe"

    Private Shared Function Policy(active As Integer, ParamArray rules As FirewallRuleFacts()) As FirewallPolicyFacts
        Dim p As New FirewallPolicyFacts With {.ActiveProfiles = active}
        For Each mask As Integer In {1, 2, 4}
            p.Profiles.Add(New FirewallProfileFacts With {.Mask = mask, .Enabled = True, .DefaultInboundAllow = False, .BlockAllInbound = False})
        Next
        p.Rules.AddRange(rules)
        Return p
    End Function

    Private Shared Function Rule(program As String, allow As Boolean, Optional profiles As Integer = &H7FFFFFFF,
                                 Optional ports As String = "*", Optional protocol As Integer = 6) As FirewallRuleFacts
        Return New FirewallRuleFacts With {.Name = "r", .Program = program, .Enabled = True, .Inbound = True, .Allow = allow,
            .Profiles = profiles, .Protocol = protocol, .LocalPorts = ports, .RemoteAddresses = "*", .ServiceName = ""}
    End Function

    <Fact>
    Public Sub A_rule_for_another_copy_of_the_worker_does_not_open_the_service_port()
        ' The workstation of 2026-11-20: a rule for the per-user copy only, the service runs the staged one.
        Dim p As FirewallPolicyFacts = Policy(2, Rule(UserWorker, allow:=True))
        Assert.Equal(PortVerdict.Blocked, SharePortCheck.Judge(p, Worker, 11924, "FastMediaSorterCompanionSFTP"))
    End Sub

    <Fact>
    Public Sub An_allow_rule_for_the_listening_program_opens_the_port()
        Dim p As FirewallPolicyFacts = Policy(2, Rule(Worker, allow:=True))
        Assert.Equal(PortVerdict.Open, SharePortCheck.Judge(p, Worker, 11924, ""))
    End Sub

    <Fact>
    Public Sub A_block_rule_wins_over_an_allow_rule()
        Dim p As FirewallPolicyFacts = Policy(2, Rule(Worker, allow:=True), Rule(Worker, allow:=False))
        Assert.Equal(PortVerdict.Blocked, SharePortCheck.Judge(p, Worker, 11924, ""))
    End Sub

    <Fact>
    Public Sub An_app_container_rule_with_no_program_does_not_open_the_port()
        ' The workstation of 2026-11-20: "Microsoft Store", "Teams", "Xbox" .. read "any program, any
        ' port" through the policy object, and they carry an owner SID - they cover app containers only.
        Dim store As FirewallRuleFacts = Rule("", allow:=True)
        store.Owner = "S-1-5-21-1-2-3-1002"
        Assert.Equal(PortVerdict.Blocked, SharePortCheck.Judge(Policy(2, store), Worker, 11924, ""))
        Dim packaged As FirewallRuleFacts = Rule("", allow:=True)
        packaged.PackageId = "S-1-15-2-1"
        Assert.Equal(PortVerdict.Blocked, SharePortCheck.Judge(Policy(2, packaged), Worker, 11924, ""))
    End Sub

    <Fact>
    Public Sub A_rule_limited_to_remote_source_ports_does_not_open_the_port()
        ' 192.168.1.112, 2026-11-20: rule "42092" allows any program on any local port, but only from
        ' remote port 42092; the phone connects from an ephemeral port, so the port stays shut.
        Dim narrowed As FirewallRuleFacts = Rule("", allow:=True)
        narrowed.RemotePorts = "42092"
        Assert.Equal(PortVerdict.Blocked, SharePortCheck.Judge(Policy(4, narrowed), Worker, 11924, ""))
        narrowed.RemotePorts = "*"
        Assert.Equal(PortVerdict.Open, SharePortCheck.Judge(Policy(4, narrowed), Worker, 11924, ""))
    End Sub

    <Fact>
    Public Sub A_rule_for_a_profile_that_is_not_active_does_not_count()
        ' The Windows prompt writes Public-only rules; the network here is Private.
        Dim p As FirewallPolicyFacts = Policy(2, Rule(Worker, allow:=True, profiles:=4))
        Assert.Equal(PortVerdict.Blocked, SharePortCheck.Judge(p, Worker, 11924, ""))
    End Sub

    <Fact>
    Public Sub Ports_protocol_and_profile_switches_are_read()
        Assert.Equal(PortVerdict.Open, SharePortCheck.Judge(Policy(2, Rule(Worker, True, ports:="22,11000-12000")), Worker, 11924, ""))
        Assert.Equal(PortVerdict.Blocked, SharePortCheck.Judge(Policy(2, Rule(Worker, True, ports:="22,11925")), Worker, 11924, ""))
        Assert.Equal(PortVerdict.Blocked, SharePortCheck.Judge(Policy(2, Rule(Worker, True, protocol:=17)), Worker, 11924, ""))
        Assert.Equal(PortVerdict.Open, SharePortCheck.Judge(Policy(2, Rule("", True, ports:="11924")), Worker, 11924, ""))

        Dim off As FirewallPolicyFacts = Policy(2)
        off.Profiles(1) = New FirewallProfileFacts With {.Mask = 2, .Enabled = False}
        Assert.Equal(PortVerdict.Open, SharePortCheck.Judge(off, Worker, 11924, ""))

        Dim shields As FirewallPolicyFacts = Policy(2, Rule(Worker, True))
        shields.Profiles(1) = New FirewallProfileFacts With {.Mask = 2, .Enabled = True, .BlockAllInbound = True}
        Assert.Equal(PortVerdict.Blocked, SharePortCheck.Judge(shields, Worker, 11924, ""))
    End Sub

    <Fact>
    Public Sub Any_blocking_active_profile_blocks_and_what_cannot_be_read_is_unknown()
        Assert.Equal(PortVerdict.Blocked, SharePortCheck.Judge(Policy(3, Rule(Worker, True, profiles:=2)), Worker, 11924, ""))
        Assert.Equal(PortVerdict.Unknown, SharePortCheck.Judge(Nothing, Worker, 11924, ""))
        Assert.Equal(PortVerdict.Unknown, SharePortCheck.Judge(Policy(0, Rule(Worker, True)), Worker, 11924, ""))
        Dim gp As FirewallPolicyFacts = Policy(2, Rule(Worker, True))
        gp.LocalPolicyModifyState = 1
        Assert.Equal(PortVerdict.Unknown, SharePortCheck.Judge(gp, Worker, 11924, ""))
        gp.LocalPolicyModifyState = 2
        Assert.Equal(PortVerdict.Blocked, SharePortCheck.Judge(gp, Worker, 11924, ""))
    End Sub

    <Fact>
    Public Sub The_service_program_is_the_first_token_of_its_command_line()
        Assert.Equal(Worker, SharePortCheck.ProgramOfCommandLine("""" & Worker & """ --service --config x"))
        Assert.Equal("C:\a\w.exe", SharePortCheck.ProgramOfCommandLine("C:\a\w.exe --service"))
        Assert.Equal("", SharePortCheck.ProgramOfCommandLine(""))
    End Sub

    <Fact>
    Public Sub No_answer_is_reported_for_a_port_that_was_never_checked()
        SharePortCheck.Invalidate()
        Assert.Equal(PortVerdict.NotChecked, SharePortCheck.VerdictFor(11924))
    End Sub

    <Theory>
    <InlineData("enable-share-server.ps1")>
    <InlineData("install-share-service.ps1")>
    <InlineData("FastMediaSorter.iss")>
    <InlineData("FastMediaSorterServer.iss")>
    Public Sub No_sharing_rule_writer_deletes_by_the_rule_name_alone(file As String)
        Dim text As String = IO.File.ReadAllText(Path.Combine(ExchangeTestSupport.RepoRoot(), "publishing", "installer", file))
        ' A delete must name a program: the rule name is shared by the per-user and the service copy.
        Assert.DoesNotMatch("(?m)delete rule name=(\\?""[^""]*\\?""|\$\w+)\s*(\||'|,|\r?$)", text)
        Assert.Contains("delete rule name=all program=", text)
    End Sub

    <Fact>
    Public Sub JudgeFirewallPrepared_Requires_ProgramScoped_Unrestricted_Rule()
        Assert.Equal(PortVerdict.Open, SharePortCheck.JudgeFirewallPrepared(Policy(2, Rule(Worker, allow:=True, ports:="*")), Worker))
        ' Narrowed local port does not satisfy program-scoped preparedness.
        Assert.Equal(PortVerdict.Blocked, SharePortCheck.JudgeFirewallPrepared(Policy(2, Rule(Worker, allow:=True, ports:="11924")), Worker))
        ' Narrowed remote port does not satisfy program-scoped preparedness.
        Dim remoteNarrowed As FirewallRuleFacts = Rule(Worker, allow:=True, ports:="*")
        remoteNarrowed.RemotePorts = "42092"
        Assert.Equal(PortVerdict.Blocked, SharePortCheck.JudgeFirewallPrepared(Policy(2, remoteNarrowed), Worker))
        ' Rule for another worker copy does not satisfy preparedness.
        Assert.Equal(PortVerdict.Blocked, SharePortCheck.JudgeFirewallPrepared(Policy(2, Rule(UserWorker, allow:=True, ports:="*")), Worker))
        ' App-container owner/package rules do not satisfy desktop worker preparedness.
        Dim owned As FirewallRuleFacts = Rule("", allow:=True, ports:="*")
        owned.Owner = "S-1-5-21-1-2-3-1002"
        Assert.Equal(PortVerdict.Blocked, SharePortCheck.JudgeFirewallPrepared(Policy(2, owned), Worker))
        Dim packaged As FirewallRuleFacts = Rule("", allow:=True, ports:="*")
        packaged.PackageId = "S-1-15-2-1"
        Assert.Equal(PortVerdict.Blocked, SharePortCheck.JudgeFirewallPrepared(Policy(2, packaged), Worker))
        ' Block overrides allow.
        Assert.Equal(PortVerdict.Blocked, SharePortCheck.JudgeFirewallPrepared(Policy(2, Rule(Worker, allow:=True), Rule(Worker, allow:=False)), Worker))
        ' Missing active profile or group-policy override yields Unknown.
        Assert.Equal(PortVerdict.Unknown, SharePortCheck.JudgeFirewallPrepared(Policy(0, Rule(Worker, allow:=True)), Worker))
        Dim missingProfile As FirewallPolicyFacts = Policy(2, Rule(Worker, allow:=True))
        missingProfile.Profiles.RemoveAll(Function(pr) pr.Mask = 2)
        Assert.Equal(PortVerdict.Unknown, SharePortCheck.JudgeFirewallPrepared(missingProfile, Worker))
        Dim gp As FirewallPolicyFacts = Policy(2, Rule(Worker, allow:=True))
        gp.LocalPolicyModifyState = 1
        Assert.Equal(PortVerdict.Unknown, SharePortCheck.JudgeFirewallPrepared(gp, Worker))
    End Sub

    <Fact>
    Public Sub RuleAppliesForPreparedProgram_Checks_Program_And_Ports()
        Assert.True(SharePortCheck.RuleAppliesForPreparedProgram(Rule(Worker, allow:=True, ports:="*"), 2, Worker, ""))
        Assert.False(SharePortCheck.RuleAppliesForPreparedProgram(Rule(Worker, allow:=True, ports:="2222"), 2, Worker, ""))
        Assert.False(SharePortCheck.RuleAppliesForPreparedProgram(Rule(UserWorker, allow:=True, ports:="*"), 2, Worker, ""))
    End Sub

    <Fact>
    Public Sub ResolveFirewallPrepared_Honors_Live_Policy_And_Fallback_Marker()
        Assert.True(SharePortCheck.ResolveFirewallPrepared(PortVerdict.Blocked, False, isPackaged:=True, isServiceHost:=False))
        Assert.True(SharePortCheck.ResolveFirewallPrepared(PortVerdict.Blocked, False, isPackaged:=False, isServiceHost:=True))
        Assert.True(SharePortCheck.ResolveFirewallPrepared(PortVerdict.Open, False, isPackaged:=False, isServiceHost:=False))
        ' Live Blocked overrides any stale marker so relay fallback triggers without UAC.
        Assert.False(SharePortCheck.ResolveFirewallPrepared(PortVerdict.Blocked, True, isPackaged:=False, isServiceHost:=False))
        ' Unknown/NotChecked falls back to the prepared marker.
        Assert.True(SharePortCheck.ResolveFirewallPrepared(PortVerdict.Unknown, True, isPackaged:=False, isServiceHost:=False))
        Assert.False(SharePortCheck.ResolveFirewallPrepared(PortVerdict.Unknown, False, isPackaged:=False, isServiceHost:=False))
        Assert.True(SharePortCheck.ResolveFirewallPrepared(PortVerdict.NotChecked, True, isPackaged:=False, isServiceHost:=False))
    End Sub

    <Fact>
    Public Sub HasExplicitBlockRule_Detects_Cancel_Block_Rules_For_Concrete_Worker_Only()
        ' TCP block rule for this worker copy.
        Assert.True(SharePortCheck.HasExplicitBlockRule(Policy(2, Rule(UserWorker, allow:=False, protocol:=6)), UserWorker))
        ' UDP block rule for this worker copy (Windows creates both TCP and UDP on Cancel).
        Assert.True(SharePortCheck.HasExplicitBlockRule(Policy(4, Rule(UserWorker, allow:=False, protocol:=17)), UserWorker))
        ' Allow-only, wildcard block, other program block, inactive profile, and app-container rules do not match.
        Assert.False(SharePortCheck.HasExplicitBlockRule(Policy(2, Rule(UserWorker, allow:=True, protocol:=6)), UserWorker))
        Assert.False(SharePortCheck.HasExplicitBlockRule(Policy(2, Rule("", allow:=False, protocol:=6)), UserWorker))
        Assert.False(SharePortCheck.HasExplicitBlockRule(Policy(2, Rule("*", allow:=False, protocol:=6)), UserWorker))
        Assert.False(SharePortCheck.HasExplicitBlockRule(Policy(2, Rule(Worker, allow:=False, protocol:=6)), UserWorker))
        Assert.False(SharePortCheck.HasExplicitBlockRule(Policy(2, Rule(UserWorker, allow:=False, profiles:=4, protocol:=6)), UserWorker))
        Dim appContainer As FirewallRuleFacts = Rule(UserWorker, allow:=False, protocol:=6)
        appContainer.Owner = "S-1-5-21-1-2-3-1002"
        Assert.False(SharePortCheck.HasExplicitBlockRule(Policy(2, appContainer), UserWorker))
    End Sub

End Class
