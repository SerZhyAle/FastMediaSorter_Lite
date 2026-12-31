#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Text
Imports System.Text.Json
Imports Xunit
Imports fmsl.AppCommands
Imports Sza.AppCommandsKit

''' <summary>
''' FMSWIN-0373 P6 and P7: the catalogue a program's remote binding reads (REMOTE-CONTROL 0.6 rules 6, 7 and 13) built from the real
''' command tables, the answer to a remote <c>commands</c> request, and the cases that hang on them - R4 (a verb that is in the
''' manifest but not remote is unknown-verb, and <c>commands</c> asked remotely lists neither it nor a verb that is in no manifest),
''' R5 (an unknown args member is bad-argument), R12 (nothing a remote request may name changes the switch, a grant or a setting)
''' and R13 (a shipping build lists neither conformance verb). Pure: no window, no registry, no file.
''' FMSWIN-0625 adds the Windows `device *` verbs of REMOTE-CONTROL 0.11 rule 19 to both real tables, their risk classes (rule 21)
''' and the rule 9 grant of the `device-power` class (R2's leg on a real verb: safe alone is not-permitted, the class granted always runs).
''' FMSWIN-0630 adds REMOTE-CONTROL 0.12: the program's own normal verbs marked remote (rule 6 - the viewer's window verbs, the
''' Share Manager's `schedule open`), `device screenshot` of `reads-user-data` (rule 26) and `device exec` of `runs-code`
''' (rule 27), `open`'s `target` as the rule 6 path-as-data case and `--target-file` in the local-only set.
''' </summary>
Public Class RemoteVerbCatalogueTests

    Private Shared ReadOnly ViewerFirstSlice As String() = {"commands", "version", "status", "show", "quit"}
    ''' <summary>The Share Manager's remote verbs before the device rows, in manifest order.</summary>
    Private Shared ReadOnly ManagerBeforeDevice As String() = {
        "commands", "version", "status", "show", "quit", "share add", "share remove", "schedule open",
        "broadcast open", "broadcast list", "broadcast stop", "share list",
        "share peer-copy-start", "share peer-copy-status", "share peer-copy-cancel",
        "schedule list", "exchange status",
        "file send", "schedule add", "schedule remove", "schedule run", "schedule history"}

    ''' <summary>The viewer's own window verbs marked remote by FMSWIN-0630 (0.12 rule 6), in manifest order: `open` (the
    ''' rule 6 path-as-data case), the six file moves and the two slideshow verbs.</summary>
    Private Shared ReadOnly ViewerNormalVerbs As String() = {"open", "file current", "file next", "file previous", "file first", "file last", "file goto", "slideshow start", "slideshow stop"}
    Private Shared ReadOnly ViewerExchangeVerbs As String() = {"exchange status", "resource list"}

    ''' <summary>The 17 Windows `device *` verbs of REMOTE-CONTROL rules 19, 26 and 27: no `flashlight`, no `dnd-set` (rule 20).</summary>
    Private Shared ReadOnly WindowsDeviceVerbs As String() = DeviceVerbRows.Verbs

    ''' <summary>The verbs of the risk class `device-power` (rule 21): they open the countdown of rule 22 on the target.</summary>
    Private Shared ReadOnly DevicePowerVerbs As String() = {"device lock", "device screen-off", "device sleep", "device hibernate", "device restart", "device shutdown"}

    Private Shared Function Judged(catalogue As IRemoteControlVerbCatalogue, verb As String, Optional args As String = "{}") As RemoteControlDecision
        Return RemoteControlJudge.Judge(RemoteControlTestKit.Ticked(),
                                        RemoteControlTestKit.Inbound(RemoteControlTestKit.Json(verb, args)),
                                        RemoteControlTestKit.Now0, catalogue, Nothing, False)
    End Function

    Private Shared Function EntriesOf(answer As RemoteControlAnswer) As List(Of JsonElement)
        Dim list As New List(Of JsonElement)()
        Using doc As JsonDocument = JsonDocument.Parse(answer.DataJson)
            For Each entry As JsonElement In doc.RootElement.GetProperty("commands").EnumerateArray()
                list.Add(entry.Clone())
            Next
        End Using
        Return list
    End Function

    Private Shared Function ArgNamesOf(entry As JsonElement) As List(Of String)
        Dim names As New List(Of String)()
        For Each arg As JsonElement In entry.GetProperty("args").EnumerateArray()
            names.Add(arg.GetProperty("name").GetString())
        Next
        Return names
    End Function

    ' ---------------------------------------------------------------------------------------------
    ' The catalogue of each real table
    ' ---------------------------------------------------------------------------------------------

    <Fact>
    Public Sub The_viewer_catalogue_holds_the_first_slice_and_the_device_verbs_with_their_class_and_confirm()
        Dim manifest As AppCommandManifest = ViewerCommandTable.Build()
        Dim catalogue As RemoteControlVerbCatalogue = RemoteVerbCatalogue.Build(manifest)
        Assert.Equal(ViewerFirstSlice.Length + ViewerNormalVerbs.Length + ViewerExchangeVerbs.Length + WindowsDeviceVerbs.Length, catalogue.Count)
        For Each name As String In ViewerFirstSlice
            Dim info As RemoteControlVerbInfo = catalogue.TryGet(name)
            Assert.NotNull(info)
            Assert.Equal(RemoteControlRisk.Safe, info.Risk)
            Assert.Equal(RemoteControlConfirm.Grant, info.Confirm)
        Next
        For Each name As String In ViewerNormalVerbs
            Dim info As RemoteControlVerbInfo = catalogue.TryGet(name)
            Assert.NotNull(info)
            Assert.Equal(RemoteControlConfirm.Grant, info.Confirm)
            ' `file current` answers the path of the person's shown file: reads-user-data. Every other window verb is safe
            ' (0.12 rule 6; the class definitions turn on what reaches the response).
            Dim expected As RemoteControlRisk = If(String.Equals(name, "file current", StringComparison.Ordinal),
                                                   RemoteControlRisk.ReadsUserData, RemoteControlRisk.Safe)
            Assert.Equal(expected, info.Risk)
        Next
        For Each name As String In ViewerExchangeVerbs
            Dim info As RemoteControlVerbInfo = catalogue.TryGet(name)
            Assert.NotNull(info)
            Assert.Equal(RemoteControlConfirm.Grant, info.Confirm)
            Dim expected As RemoteControlRisk = If(String.Equals(name, "resource list", StringComparison.Ordinal),
                                                   RemoteControlRisk.ReadsUserData, RemoteControlRisk.Safe)
            Assert.Equal(expected, info.Risk)
        Next
        AssertDeviceVerbs(catalogue)
        Assert.Empty(RemoteVerbCatalogue.Violations(manifest))
    End Sub

    <Fact>
    Public Sub The_share_manager_catalogue_holds_the_first_slice_and_the_device_verbs_with_their_class_and_confirm()
        Dim manifest As AppCommandManifest = ShareManagerCommandTable.Build()
        Dim catalogue As RemoteControlVerbCatalogue = RemoteVerbCatalogue.Build(manifest)
        Assert.Equal(ManagerBeforeDevice.Length + WindowsDeviceVerbs.Length, catalogue.Count)
        For Each name As String In ManagerBeforeDevice
            Dim spec As AppManifestCommand = manifest.Find(name)
            Dim info As RemoteControlVerbInfo = catalogue.TryGet(name)
            Assert.NotNull(info)
            Dim expectedRisk As RemoteControlRisk
            Assert.True(RemoteControlRisks.TryParse(spec.Risk, expectedRisk))
            Assert.Equal(expectedRisk, info.Risk)
            Dim expectedConfirm As RemoteControlConfirm = If(String.Equals(spec.Remote.Confirm, "device", StringComparison.Ordinal),
                                                             RemoteControlConfirm.Device, RemoteControlConfirm.Grant)
            Assert.Equal(expectedConfirm, info.Confirm)
        Next
        AssertDeviceVerbs(catalogue)
        Assert.Empty(RemoteVerbCatalogue.Violations(manifest))
    End Sub

    ''' <summary>FMSWIN-0914: a remote `file send` names the receiver and the file; waiting stays on the local command line, so
    ''' a request never holds the target's one-at-a-time queue until a delivery.</summary>
    <Fact>
    Public Sub A_remote_file_send_takes_the_device_and_the_file_and_never_waits()
        Dim manifest As AppCommandManifest = ShareManagerCommandTable.Build()
        Dim info As RemoteControlVerbInfo = RemoteVerbCatalogue.Build(manifest).TryGet("file send")
        Assert.Equal(RemoteControlRisk.LeavesMachine, info.Risk)
        Assert.Equal(RemoteControlConfirm.Grant, info.Confirm)
        Assert.Equal({"device", "file"}, info.ArgNames.OrderBy(Function(n) n, StringComparer.Ordinal).ToArray())
        Dim entry As AppManifestCommand = RemoteVerbCatalogue.RemoteEntry(manifest.Find("file send"))
        Assert.Equal({"device", "file"}, entry.Args.Select(Function(a) a.Name).ToArray())
        Assert.Equal("file send --device <name-or-id> --file <path> [--file <path>..]", entry.Synopsis)
    End Sub

    ''' <summary>FMSWIN-0630 (0.12 rule 6): `open`'s `target` is the path-as-data case, admitted by its explicit RemoteData
    ''' marker - and `--target-file`, which names a file of the target, never reaches a remote request.</summary>
    <Fact>
    Public Sub The_viewer_open_offers_its_target_as_remote_data_and_never_target_file()
        Dim catalogue As RemoteControlVerbCatalogue = RemoteVerbCatalogue.Build(ViewerCommandTable.Build())
        Dim [open] As RemoteControlVerbInfo = catalogue.TryGet("open")
        Assert.NotNull([open])
        Assert.Equal(RemoteControlRisk.Safe, [open].Risk)
        Assert.Equal({"target", "no-back"}, [open].ArgNames.ToArray())
        Assert.False([open].AllowsArg("target-file"))
        Assert.False([open].AllowsArg("file"))
        Assert.False([open].AllowsArg("start-file"))
        Assert.False([open].AllowsArg("json"))
        Assert.DoesNotContain("target-file", RemoteVerbCatalogue.RemoteEntry(ViewerCommandTable.Build().Find("open")).Synopsis)
        Assert.DoesNotContain("file", RemoteVerbCatalogue.RemoteEntry(ViewerCommandTable.Build().Find("open")).Synopsis)
        Dim scheduleOpen As RemoteControlVerbInfo = RemoteVerbCatalogue.Build(ShareManagerCommandTable.Build()).TryGet("schedule open")
        Assert.NotNull(scheduleOpen)
        Assert.Equal({"folder"}, scheduleOpen.ArgNames.ToArray())
    End Sub

    ''' <summary>FMSWIN-0625 (REMOTE-CONTROL 0.11 rules 19 and 21) and FMSWIN-0630 (0.12 rules 26 and 27): every `device *`
    ''' verb of the shared table builder is remote with <c>confirm: grant</c>; the six power verbs are of the class
    ''' `device-power`, `device screenshot` is `reads-user-data`, `device exec` is `runs-code`, every other one `safe`.</summary>
    Private Shared Sub AssertDeviceVerbs(catalogue As RemoteControlVerbCatalogue)
        For Each name As String In WindowsDeviceVerbs
            Dim info As RemoteControlVerbInfo = catalogue.TryGet(name)
            Assert.NotNull(info)
            Assert.Equal(RemoteControlConfirm.Grant, info.Confirm)
            Dim expected As RemoteControlRisk
            Select Case name
                Case "device screenshot" : expected = RemoteControlRisk.ReadsUserData
                Case "device exec" : expected = RemoteControlRisk.RunsCode
                Case Else : expected = If(Array.IndexOf(DevicePowerVerbs, name) >= 0,
                                          RemoteControlRisk.DevicePower, RemoteControlRisk.Safe)
            End Select
            Assert.Equal(expected, info.Risk)
        Next
        ' Rule 26: the screenshot offers no arg; rule 27: exec offers --command and --timeout.
        Assert.Equal({}, catalogue.TryGet("device screenshot").ArgNames.ToArray())
        Assert.Equal({"command", "timeout"}, catalogue.TryGet("device exec").ArgNames.ToArray())
        ' Rule 20: a verb the Windows platform cannot run is not in the manifest at all.
        For Each omitted As String In New String() {"device flashlight", "device dnd-set"}
            Assert.Null(catalogue.TryGet(omitted))
        Next
    End Sub

    <Fact>
    Public Sub The_option_names_are_the_args_of_the_entry_without_the_two_local_output_options()
        Dim viewer As RemoteControlVerbCatalogue = RemoteVerbCatalogue.Build(ViewerCommandTable.Build())
        Assert.Empty(viewer.TryGet("status").ArgNames)
        Assert.Equal({"lang"}, viewer.TryGet("commands").ArgNames.ToArray())
        Assert.False(viewer.TryGet("commands").AllowsArg("developer"))
        Assert.Empty(viewer.TryGet("version").ArgNames)
        Assert.Empty(viewer.TryGet("quit").ArgNames)
        Assert.False(viewer.TryGet("quit").AllowsArg("stop-jobs"))
        Dim manager As RemoteControlVerbCatalogue = RemoteVerbCatalogue.Build(ShareManagerCommandTable.Build())
        Assert.Empty(manager.TryGet("broadcast open").ArgNames)
        Assert.False(manager.TryGet("broadcast open").AllowsArg("path"))
        Assert.False(manager.TryGet("status").AllowsArg("result"))
        Assert.False(manager.TryGet("status").AllowsArg("json"))
    End Sub

    ' ---------------------------------------------------------------------------------------------
    ' The answer to a remote commands request
    ' ---------------------------------------------------------------------------------------------

    <Fact>
    Public Sub The_remote_commands_answer_lists_exactly_the_remote_entries_of_each_program()
        Dim expectedViewer As String() = ViewerFirstSlice.Concat(ViewerNormalVerbs).Concat(ViewerExchangeVerbs).Concat(WindowsDeviceVerbs).ToArray()
        Dim expectedManager As String() = ManagerBeforeDevice.Concat(WindowsDeviceVerbs).ToArray()
        For Each pair As KeyValuePair(Of AppCommandManifest, String()) In New Dictionary(Of AppCommandManifest, String())() From {
                {ViewerCommandTable.Build(), expectedViewer}, {ShareManagerCommandTable.Build(), expectedManager}}
            Dim answer As RemoteControlAnswer = RemoteVerbCatalogue.CommandsAnswer(pair.Key)
            Assert.Equal(RemoteControlStatus.Done, answer.Status)
            Assert.Equal(0, answer.ExitCode)
            Assert.False(answer.Truncated)
            Dim names As New List(Of String)()
            For Each entry As JsonElement In EntriesOf(answer)
                Dim entryName As String = entry.GetProperty("name").GetString()
                names.Add(entryName)
                Dim spec As AppManifestCommand = pair.Key.Find(entryName)
                Assert.Equal(spec.Remote.Confirm, entry.GetProperty("remote").GetProperty("confirm").GetString())
                ' The version that added the member, which a later minor of the command set does not move.
                Assert.Equal(spec.Remote.Since,
                             entry.GetProperty("remote").GetProperty("since").GetString())
            Next
            Assert.Equal(pair.Value, names.ToArray())
            Using doc As JsonDocument = JsonDocument.Parse(answer.DataJson)
                Assert.Equal(pair.Key.Exe, doc.RootElement.GetProperty("exe").GetString())
                Assert.Equal(pair.Key.CliVersion, doc.RootElement.GetProperty("cliVersion").GetString())
            End Using
        Next
    End Sub

    <Fact>
    Public Sub The_remote_commands_answer_fits_the_payload_bound_whole()
        For Each manifest As AppCommandManifest In New AppCommandManifest() {ViewerCommandTable.Build(), ShareManagerCommandTable.Build()}
            Dim clear As String = RemoteVerbCatalogue.CommandsAnswer(manifest).ToClearJson("req-1")
            Assert.True(Encoding.UTF8.GetByteCount(clear) < RemoteControlLimits.PayloadMaxBytes)
            Using doc As JsonDocument = JsonDocument.Parse(clear)
                Dim ignored As JsonElement = Nothing
                Assert.True(doc.RootElement.TryGetProperty("data", ignored))
                Assert.False(doc.RootElement.TryGetProperty("truncated", ignored))
            End Using
        Next
    End Sub

    <Fact>
    Public Sub The_remote_commands_answer_offers_no_local_output_option_and_leaves_the_table_unchanged()
        Dim manifest As AppCommandManifest = ViewerCommandTable.Build()
        Dim answer As RemoteControlAnswer = RemoteVerbCatalogue.CommandsAnswer(manifest)
        For Each entry As JsonElement In EntriesOf(answer)
            Dim names As List(Of String) = ArgNamesOf(entry)
            Assert.DoesNotContain("json", names)
            Assert.DoesNotContain("result", names)
            Dim synopsis As String = entry.GetProperty("synopsis").GetString()
            Assert.DoesNotContain("--json", synopsis)
            Assert.DoesNotContain("--result", synopsis)
        Next
        ' The offered options are what the judge accepts: a remote quit offers no stop-jobs (a remote request never ends running
        ' file operations) and a remote broadcast open offers no path (the controller never names a path of the target).
        For Each entry As JsonElement In EntriesOf(answer)
            Dim entryName As String = entry.GetProperty("name").GetString()
            If entryName = "quit" OrElse entryName = "broadcast open" Then Assert.Empty(ArgNamesOf(entry))
        Next
        ' The table itself still describes the local command line in full.
        Assert.Equal(2, manifest.Find("status").Args.Count)
        Assert.Equal("status [--json] [--result <path>]", manifest.Find("status").Synopsis)
    End Sub

    <Fact>
    Public Sub R4_the_remote_commands_answer_lists_no_verb_that_is_in_the_manifest_but_not_remote()
        For Each manifest As AppCommandManifest In New AppCommandManifest() {ViewerCommandTable.Build(), ShareManagerCommandTable.Build()}
            Dim listed As New HashSet(Of String)(StringComparer.Ordinal)
            For Each entry As JsonElement In EntriesOf(RemoteVerbCatalogue.CommandsAnswer(manifest))
                listed.Add(entry.GetProperty("name").GetString())
            Next
            For Each spec As AppManifestCommand In manifest.Commands
                Assert.Equal(spec.Remote IsNot Nothing, listed.Contains(spec.Name))
            Next
        Next
    End Sub

    ' ---------------------------------------------------------------------------------------------
    ' FMSWIN-0625: the `device *` verbs of rule 19 and the `device-power` class of rule 21
    ' ---------------------------------------------------------------------------------------------

    Private Shared Function JudgedAs(settings As RemoteControlSettings, verb As String, Optional args As String = "{}") As RemoteControlDecision
        Return RemoteControlJudge.Judge(settings,
                                        RemoteControlTestKit.Inbound(RemoteControlTestKit.Json(verb, args)),
                                        RemoteControlTestKit.Now0,
                                        RemoteVerbCatalogue.Build(ViewerCommandTable.Build()), Nothing, False)
    End Function

    <Fact>
    Public Sub A_power_verb_is_not_permitted_to_a_controller_granted_safe_alone_and_decides_by_the_class_grant()
        ' Rule 21: a newly ticked controller has safe and nothing else, so the `device-power` class starts at No access (R2's power leg).
        Dim tickedSafeOnly As RemoteControlSettings = RemoteControlTestKit.Ticked()
        Dim refused As RemoteControlDecision = JudgedAs(tickedSafeOnly, "device lock")
        Assert.Equal(RemoteControlDecisionKind.Refuse, refused.Kind)
        Assert.Same(RemoteControlRefusal.NotPermitted, refused.Refusal)

        ' Granted with consent always the verb runs unconfirmed: no power verb is confirm: device (rule 21), the countdown of
        ' rule 22 stands instead and opens on the target after this decision.
        Dim grant As RemoteControlGrant = tickedSafeOnly.Controller(RemoteTestKitEntry(), RemoteControlTestKit.ControllerId)
        Dim grantedAlways As RemoteControlSettings = tickedSafeOnly.WithController(RemoteTestKitEntry(),
            grant.WithClass(RemoteControlRisk.DevicePower, RemoteControlConsent.Always))
        Assert.Equal(RemoteControlDecisionKind.Run, JudgedAs(grantedAlways, "device lock").Kind)

        ' Consent ask (the default of every class but safe): the person confirms on the target first.
        Dim grantedAsk As RemoteControlSettings = tickedSafeOnly.WithController(RemoteTestKitEntry(),
            grant.WithClass(RemoteControlRisk.DevicePower, RemoteControlConsent.Ask))
        Assert.Equal(RemoteControlDecisionKind.NeedConsent, JudgedAs(grantedAsk, "device lock").Kind)

        ' A safe device verb runs on the safe grant alone, exactly as status does.
        Assert.Equal(RemoteControlDecisionKind.Run, JudgedAs(tickedSafeOnly, "device status").Kind)
    End Sub

    <Fact>
    Public Sub A_runs_code_verb_is_not_permitted_to_a_controller_granted_safe_alone_and_decides_by_the_class_grant()
        ' FMSWIN-0630, rule 27: the sixth class starts at No access for every controller (rule 9's safe-only default).
        Dim tickedSafeOnly As RemoteControlSettings = RemoteControlTestKit.Ticked()
        Dim refused As RemoteControlDecision = JudgedAs(tickedSafeOnly, "device exec")
        Assert.Equal(RemoteControlDecisionKind.Refuse, refused.Kind)
        Assert.Same(RemoteControlRefusal.NotPermitted, refused.Refusal)

        ' Granted with consent ask (the default of every class but safe) the person confirms on the target first; with
        ' consent always it runs unconfirmed: no verb of the class is confirm: device (rule 27).
        Dim grant As RemoteControlGrant = tickedSafeOnly.Controller(RemoteTestKitEntry(), RemoteControlTestKit.ControllerId)
        Dim grantedAsk As RemoteControlSettings = tickedSafeOnly.WithController(RemoteTestKitEntry(),
            grant.WithClass(RemoteControlRisk.RunsCode, RemoteControlConsent.Ask))
        Assert.Equal(RemoteControlDecisionKind.NeedConsent, JudgedAs(grantedAsk, "device exec").Kind)
        Dim grantedAlways As RemoteControlSettings = tickedSafeOnly.WithController(RemoteTestKitEntry(),
            grant.WithClass(RemoteControlRisk.RunsCode, RemoteControlConsent.Always))
        Assert.Equal(RemoteControlDecisionKind.Run, JudgedAs(grantedAlways, "device exec").Kind)

        ' Rule 26: the screenshot is reads-user-data and decides by that class's grant, not runs-code.
        Assert.Same(RemoteControlRefusal.NotPermitted, JudgedAs(tickedSafeOnly, "device screenshot").Refusal)
        Dim grantedReads As RemoteControlSettings = tickedSafeOnly.WithController(RemoteTestKitEntry(),
            grant.WithClass(RemoteControlRisk.ReadsUserData, RemoteControlConsent.Always))
        Assert.Equal(RemoteControlDecisionKind.Run, JudgedAs(grantedReads, "device screenshot").Kind)
    End Sub

    Private Shared Function RemoteTestKitEntry() As String
        Return RemoteControlTestKit.KitEntryId
    End Function

    <Fact>
    Public Sub The_device_verb_rows_carry_the_contract_args_and_returns_of_rule_19()
        For Each manifest As AppCommandManifest In New AppCommandManifest() {ViewerCommandTable.Build(), ShareManagerCommandTable.Build()}
            ' Rule 19's arg shapes: volume-set takes exactly one of level, delta and mute; the power verbs take --delay-seconds
            ' (rule 22); power-cancel answers the cancelled key of rule 20's table; the risk classes are rule 21's.
            Dim volumeSet As AppManifestCommand = manifest.Find("device volume-set")
            Assert.Single(volumeSet.OneOf)
            Assert.Equal(New String() {"level", "delta", "mute"}, volumeSet.OneOf(0))
            Assert.Equal(AppCommandRisk.DevicePower, manifest.Find("device sleep").Risk)
            Assert.Equal({"delay-seconds"}, ArgNamesOf(manifest.Find("device sleep")))
            Assert.Equal({"delay-seconds"}, ArgNamesOf(manifest.Find("device restart")))
            Assert.Equal({"returns"}, ReturnNamesOf(manifest.Find("device restart")))
            Assert.Equal({"delay-seconds"}, ArgNamesOf(manifest.Find("device shutdown")))
            Assert.Equal(AppCommandRisk.Safe, manifest.Find("device power-cancel").Risk)
            Assert.Equal({"cancelled"}, ReturnNamesOf(manifest.Find("device power-cancel")))
            Assert.Equal({"action"}, ArgNamesOf(manifest.Find("device media-control")))
            ' The pins of the status answer (the assumption of FMSWIN-0625, judged on this product's own read).
            Assert.Equal({"onBattery", "batteryPercent", "charging", "uptimeSeconds", "idleSeconds", "screenOn", "locked",
                          "volumePercent", "muted", "keepAwake"}, ReturnNamesOf(manifest.Find("device status")))
            ' FMSWIN-0630: the two 0.12 rows (rules 26 and 27) - the screenshot answers the path alone, exec answers the
            ' command's exit and its combined output.
            Assert.Equal({"path"}, ReturnNamesOf(manifest.Find("device screenshot")))
            Assert.Equal({"command", "timeout"}, ArgNamesOf(manifest.Find("device exec")))
            Assert.Equal({"exit", "output"}, ReturnNamesOf(manifest.Find("device exec")))
            Dim execTimeout As Integer = 0
            Assert.True(manifest.Find("device exec").Args(1).DefaultValue.TryGetInt32(execTimeout))
            Assert.Equal(120, execTimeout)
        Next
    End Sub

    <Theory>
    <InlineData("by-itself")>
    <InlineData("after-sign-in")>
    Public Sub Remote_commands_answer_attaches_remote_returns_only_on_device_restart_without_mutating_source(token As String)
        Dim manifest As AppCommandManifest = ShareManagerCommandTable.Build()
        Dim answer As RemoteControlAnswer = RemoteVerbCatalogue.CommandsAnswer(manifest, token)
        Using doc As JsonDocument = JsonDocument.Parse(answer.DataJson)
            Dim restartEntry As JsonElement = Nothing
            Dim shutdownEntry As JsonElement = Nothing
            For Each entry As JsonElement In doc.RootElement.GetProperty("commands").EnumerateArray()
                Dim n As String = entry.GetProperty("name").GetString()
                If n = "device restart" Then restartEntry = entry
                If n = "device shutdown" Then shutdownEntry = entry
            Next
            Assert.Equal(JsonValueKind.Object, restartEntry.ValueKind)
            Assert.Equal(token, restartEntry.GetProperty("remote").GetProperty("returns").GetString())
            Assert.Equal("returns", restartEntry.GetProperty("returns")(0).GetProperty("name").GetString())
            Dim ignored As JsonElement = Nothing
            Assert.False(shutdownEntry.GetProperty("remote").TryGetProperty("returns", ignored))
        End Using
        Assert.True(String.IsNullOrEmpty(manifest.Find("device restart").Remote.Returns))
        Dim staticAnswer As RemoteControlAnswer = RemoteVerbCatalogue.CommandsAnswer(manifest)
        Using doc As JsonDocument = JsonDocument.Parse(staticAnswer.DataJson)
            For Each entry As JsonElement In doc.RootElement.GetProperty("commands").EnumerateArray()
                If entry.GetProperty("name").GetString() = "device restart" Then
                    Dim ignored As JsonElement = Nothing
                    Assert.False(entry.GetProperty("remote").TryGetProperty("returns", ignored))
                End If
            Next
        End Using
    End Sub

    Private Shared Function ArgNamesOf(spec As AppManifestCommand) As String()
        Dim names As New List(Of String)()
        For Each arg As AppManifestArg In spec.Args
            If AppCommandsProtocol.IsLocalOnly(arg) Then Continue For
            names.Add(arg.Name)
        Next
        Return names.ToArray()
    End Function

    Private Shared Function ReturnNamesOf(spec As AppManifestCommand) As String()
        Dim names As New List(Of String)()
        For Each ret As AppManifestReturn In spec.Returns
            names.Add(ret.Name)
        Next
        Return names.ToArray()
    End Function

    ' ---------------------------------------------------------------------------------------------
    ' R4, R5, R12 through the real judge
    ' ---------------------------------------------------------------------------------------------

    <Fact>
    Public Sub R4_a_manifest_verb_that_is_not_remote_and_a_verb_in_no_manifest_are_both_unknown_verb()
        For Each manifest As AppCommandManifest In New AppCommandManifest() {ViewerCommandTable.Build(), ShareManagerCommandTable.Build()}
            Dim catalogue As IRemoteControlVerbCatalogue = RemoteVerbCatalogue.Build(manifest)
            For Each spec As AppManifestCommand In manifest.Commands
                Dim decision As RemoteControlDecision = Judged(catalogue, spec.Name)
                If spec.Remote Is Nothing Then
                    Assert.Equal(RemoteControlDecisionKind.Refuse, decision.Kind)
                    Assert.Same(RemoteControlRefusal.UnknownVerb, decision.Refusal)
                ElseIf String.Equals(spec.Risk, AppCommandRisk.Safe, StringComparison.Ordinal) Then
                    Assert.Equal(RemoteControlDecisionKind.Run, decision.Kind)
                Else
                    ' FMSWIN-0625 rule 21 and FMSWIN-0630 rule 27: a class other than safe is granted to no controller by
                    ' default (rule 9's safe-only default); the grant test above covers the granted path.
                    Assert.Equal(RemoteControlDecisionKind.Refuse, decision.Kind)
                    Assert.Same(RemoteControlRefusal.NotPermitted, decision.Refusal)
                End If
            Next
            Dim absent As RemoteControlDecision = Judged(catalogue, "no-such-verb")
            Assert.Same(RemoteControlRefusal.UnknownVerb, absent.Refusal)
        Next
    End Sub

    <Fact>
    Public Sub R5_an_args_member_the_entry_does_not_have_is_bad_argument_and_the_local_output_options_are_not_args()
        Dim catalogue As IRemoteControlVerbCatalogue = RemoteVerbCatalogue.Build(ViewerCommandTable.Build())
        Assert.Same(RemoteControlRefusal.BadArgument, Judged(catalogue, "status", "{""x"":1}").Refusal)
        Assert.Same(RemoteControlRefusal.BadArgument, Judged(catalogue, "status", "{""json"":true}").Refusal)
        Assert.Same(RemoteControlRefusal.BadArgument, Judged(catalogue, "status", "{""result"":""C:\\x.json""}").Refusal)
        Assert.Same(RemoteControlRefusal.BadArgument, Judged(catalogue, "commands", "{""json"":true}").Refusal)
        Assert.Same(RemoteControlRefusal.BadArgument, Judged(catalogue, "quit", "{""stop-jobs"":true}").Refusal)
        Assert.Equal(RemoteControlDecisionKind.Run, Judged(catalogue, "quit", "{}").Kind)
        Assert.Same(RemoteControlRefusal.BadArgument, Judged(catalogue, "quit", "{""stop"":true}").Refusal)
        ' FMSWIN-0630 (0.12): --target-file names a file of the target and is never an arg of a remote request (R5);
        ' `open`'s `target` is the rule 6 path-as-data case and runs.
        Assert.Same(RemoteControlRefusal.BadArgument, Judged(catalogue, "open", "{""target-file"":""C:\\x.txt""}").Refusal)
        Assert.Equal(RemoteControlDecisionKind.Run, Judged(catalogue, "open", "{""target"":""C:\\pictures""}").Kind)
    End Sub

    <Fact>
    Public Sub R12_no_remote_verb_can_name_the_switch_a_grant_or_the_setting_of_rule_13()
        ' The shipping tables carry no verb that changes the switch (rule 8), a grant (rule 9) or the setting of APP-COMMANDS rule 13: the
        ' setting is changed only in the settings window. So no remote verb or option may be spelled like one, and every remote verb is
        ' one of the first slice or of the rule 19 device namespace (the exact sets are pinned above).
        Dim forbidden As String() = {"listen", "switch", "grant", "allow", "consent", "setting", "enable", "disable"}
        For Each manifest As AppCommandManifest In New AppCommandManifest() {ViewerCommandTable.Build(), ShareManagerCommandTable.Build()}
            For Each spec As AppManifestCommand In RemoteVerbCatalogue.RemoteEntries(manifest)
                For Each word As String In forbidden
                    Assert.DoesNotContain(word, spec.Name.ToLowerInvariant())
                    For Each arg As AppManifestArg In spec.Args
                        ' `device keep-awake --enabled` is rule 19's own arg (the OS keep-awake hold of the table), not the
                        ' listening switch of rule 8; the contract fixes the name.
                        If DeviceVerbRows.IsDeviceVerb(spec.Name) AndAlso String.Equals(arg.Name, "enabled", StringComparison.Ordinal) Then Continue For
                        Assert.DoesNotContain(word, arg.Name.ToLowerInvariant())
                    Next
                Next
            Next
        Next
    End Sub

    ' ---------------------------------------------------------------------------------------------
    ' The filter is fail-closed
    ' ---------------------------------------------------------------------------------------------

    Private Shared Function Entry(name As String, remote As AppManifestRemote, Optional risk As String = "safe") As AppManifestCommand
        Return New AppManifestCommand With {.Name = name, .Summary = "s", .Synopsis = name, .ColdStart = "oneshot", .Since = "1.0", .Risk = risk, .Remote = remote}
    End Function

    Private Shared Function ManifestOf(ParamArray specs As AppManifestCommand()) As AppCommandManifest
        Dim m As New AppCommandManifest With {.Product = "p", .Exe = "p.exe", .CliVersion = "1.0"}
        m.Commands.AddRange(specs)
        Return m
    End Function

    <Fact>
    Public Sub An_entry_with_a_bad_confirm_class_credential_or_no_readable_answer_is_left_out_and_named()
        Dim badConfirm As AppManifestCommand = Entry("bad-confirm", New AppManifestRemote With {.Confirm = "sometimes"})
        Dim badRisk As AppManifestCommand = Entry("bad-risk", AppManifestRemote.Grant("1.0"), "harmless")
        Dim secret As AppManifestCommand = Entry("takes-secret", AppManifestRemote.Grant("1.0"))
        secret.Args.Add(New AppManifestArg With {.Name = "pin", .Kind = "string", .Sensitive = True})
        Dim interactive As AppManifestCommand = Entry("asks-a-person", AppManifestRemote.Grant("1.0"))
        interactive.Interactive = True
        Dim good As AppManifestCommand = Entry("good", AppManifestRemote.Grant("1.0"))
        Dim manifest As AppCommandManifest = ManifestOf(badConfirm, badRisk, secret, interactive, good, Entry("local-only", Nothing))

        Dim catalogue As RemoteControlVerbCatalogue = RemoteVerbCatalogue.Build(manifest)
        Assert.Equal(1, catalogue.Count)
        Assert.NotNull(catalogue.TryGet("good"))
        For Each name As String In New String() {"bad-confirm", "bad-risk", "takes-secret", "asks-a-person", "local-only"}
            Assert.Null(catalogue.TryGet(name))
        Next
        Dim problems As List(Of String) = RemoteVerbCatalogue.Violations(manifest)
        Assert.Equal(4, problems.Count)
        Assert.Contains("bad-confirm", problems(0))
        Assert.Contains("bad-risk", problems(1))
        Assert.Contains("takes-secret", problems(2))
        Assert.Contains("asks-a-person", problems(3))
        Assert.Equal(New String() {"good"}, RemoteNamesOf(RemoteVerbCatalogue.RemoteEntries(manifest)))
        Using doc As JsonDocument = JsonDocument.Parse(RemoteVerbCatalogue.CommandsDataJson(manifest))
            Assert.Equal(1, doc.RootElement.GetProperty("commands").GetArrayLength())
        End Using
    End Sub

    Private Shared Function RemoteNamesOf(specs As List(Of AppManifestCommand)) As String()
        Dim names As New List(Of String)()
        For Each spec As AppManifestCommand In specs
            names.Add(spec.Name)
        Next
        Return names.ToArray()
    End Function

    <Fact>
    Public Sub An_interactive_entry_that_returns_a_readable_answer_is_admitted_and_a_device_confirm_is_kept()
        Dim readable As AppManifestCommand = Entry("asks-and-answers", AppManifestRemote.Device("1.0"), "writes-user-data")
        readable.Interactive = True
        readable.Returns.Add(New AppManifestReturn With {.Name = "answer", .Kind = "string"})
        Dim manifest As AppCommandManifest = ManifestOf(readable)
        Dim info As RemoteControlVerbInfo = RemoteVerbCatalogue.Build(manifest).TryGet("asks-and-answers")
        Assert.NotNull(info)
        Assert.Equal(RemoteControlConfirm.Device, info.Confirm)
        Assert.Equal(RemoteControlRisk.WritesUserData, info.Risk)
        Assert.Empty(RemoteVerbCatalogue.Violations(manifest))
    End Sub

    <Fact>
    Public Sub A_verb_declared_twice_keeps_the_first_entry_and_names_the_second()
        Dim manifest As AppCommandManifest = ManifestOf(Entry("dup", AppManifestRemote.Grant("1.0")), Entry("dup", AppManifestRemote.Device("1.0")))
        Assert.Equal(RemoteControlConfirm.Grant, RemoteVerbCatalogue.Build(manifest).TryGet("dup").Confirm)
        Dim problems As List(Of String) = RemoteVerbCatalogue.Violations(manifest)
        Assert.Single(problems)
        Assert.Contains("declared twice", problems(0))
        ' No manifest at all is an empty catalogue, never a failure.
        Assert.Null(RemoteVerbCatalogue.Build(Nothing).TryGet("dup"))
    End Sub

    ' ---------------------------------------------------------------------------------------------
    ' R13: a shipping build lists neither conformance verb, a conformance build lists both
    ' ---------------------------------------------------------------------------------------------

    <Fact>
    Public Sub R13_the_catalogue_and_the_remote_commands_answer_of_this_build_match_the_constant()
        For Each manifest As AppCommandManifest In New AppCommandManifest() {ViewerCommandTable.Build(), ShareManagerCommandTable.Build()}
            Dim catalogue As RemoteControlVerbCatalogue = RemoteVerbCatalogue.Build(manifest)
            Dim data As String = RemoteVerbCatalogue.CommandsDataJson(manifest)
#If REMOTE_CONFORMANCE_BUILD Then
            Dim read As RemoteControlVerbInfo = catalogue.TryGet(RemoteConformanceVerbs.ReadVerb)
            Dim confirm As RemoteControlVerbInfo = catalogue.TryGet(RemoteConformanceVerbs.ConfirmVerb)
            Assert.NotNull(read)
            Assert.NotNull(confirm)
            Assert.Equal(RemoteControlRisk.ReadsUserData, read.Risk)
            Assert.Equal(RemoteControlConfirm.Grant, read.Confirm)
            Assert.Equal(RemoteControlRisk.Safe, confirm.Risk)
            Assert.Equal(RemoteControlConfirm.Device, confirm.Confirm)
            Assert.Contains(RemoteConformanceVerbs.ReadVerb, data)
            Assert.Contains(RemoteConformanceVerbs.ConfirmVerb, data)
            Assert.Empty(RemoteVerbCatalogue.Violations(manifest))
            ' Rule 17: the read verb answers done with the one constant, the confirm verb done with no data.
            Assert.Equal("{""sample"":""conformance""}", RemoteConformanceVerbs.ReadAnswer().DataJson)
            Assert.Equal(RemoteControlStatus.Done, RemoteConformanceVerbs.ReadAnswer().Status)
            Assert.Null(RemoteConformanceVerbs.ConfirmAnswer().DataJson)
            Assert.Equal(RemoteControlStatus.Done, RemoteConformanceVerbs.ConfirmAnswer().Status)
            Dim answer As RemoteControlAnswer = Nothing
            Assert.True(RemoteConformanceVerbs.TryAnswer(RemoteConformanceVerbs.ReadVerb, answer))
            Assert.Equal("{""sample"":""conformance""}", answer.DataJson)
            Assert.False(RemoteConformanceVerbs.TryAnswer("status", answer))
            Assert.Null(answer)
            ' The judge: a controller ticked for safe only is refused the reading verb, and the device-confirm verb always asks (R2, R3).
            Assert.Same(RemoteControlRefusal.NotPermitted, Judged(catalogue, RemoteConformanceVerbs.ReadVerb).Refusal)
            Assert.Equal(RemoteControlDecisionKind.NeedConsent, Judged(catalogue, RemoteConformanceVerbs.ConfirmVerb).Kind)
#Else
            Assert.Null(catalogue.TryGet("conformance read"))
            Assert.Null(catalogue.TryGet("conformance confirm"))
            Assert.DoesNotContain("conformance read", data)
            Assert.DoesNotContain("conformance confirm", data)
            Assert.Same(RemoteControlRefusal.UnknownVerb, Judged(catalogue, "conformance read").Refusal)
            Assert.Same(RemoteControlRefusal.UnknownVerb, Judged(catalogue, "conformance confirm").Refusal)
#End If
        Next
    End Sub

    <Fact>
    Public Sub Commands_offers_lang_option_and_localized_remote_metadata_within_payload_bound()
        For Each manifest As AppCommandManifest In New AppCommandManifest() {ViewerCommandTable.Build(), ShareManagerCommandTable.Build()}
            Dim commandsSpec As AppManifestCommand = manifest.Find("commands")
            Assert.NotNull(commandsSpec)
            Assert.NotNull(commandsSpec.FindOption("lang"))
            Assert.Equal(New String() {"lang"}, ArgNamesOf(EntriesOf(RemoteVerbCatalogue.CommandsAnswer(manifest)).First(
                Function(e) String.Equals(e.GetProperty("name").GetString(), "commands", StringComparison.Ordinal))))

            Dim answerUk As RemoteControlAnswer = RemoteVerbCatalogue.CommandsAnswer(
                manifest,
                langTag:="uk",
                titleOf:=AddressOf ExternalControlWords.TargetVerbTitle,
                argTitleOf:=AddressOf ExternalControlWords.TargetArgTitle,
                accessOf:=Function(verbName) If(String.Equals(verbName, "device lock", StringComparison.Ordinal), "ask", "always"))

            Assert.True(Encoding.UTF8.GetByteCount(answerUk.ToClearJson("req-lang-uk")) < RemoteControlLimits.PayloadMaxBytes)

            Dim entries As List(Of JsonElement) = EntriesOf(answerUk)
            For Each entry As JsonElement In entries
                Dim remoteEl As JsonElement = entry.GetProperty("remote")
                Dim titleEl As JsonElement = Nothing
                Assert.True(remoteEl.TryGetProperty("title", titleEl), "missing remote.title for " & entry.GetProperty("name").GetString())
                Dim title As String = titleEl.GetString()
                Assert.False(String.IsNullOrWhiteSpace(title))
                Assert.True(title.Length <= 40, "title too long: " & title)
                Assert.DoesNotContain("--", title)

                Dim accessEl As JsonElement = Nothing
                Assert.True(remoteEl.TryGetProperty("access", accessEl))
                Dim expectedAccess As String = If(String.Equals(entry.GetProperty("name").GetString(), "device lock", StringComparison.Ordinal), "ask", "always")
                Assert.Equal(expectedAccess, accessEl.GetString())

                Dim argsEl As JsonElement = Nothing
                If entry.TryGetProperty("args", argsEl) Then
                    For Each arg As JsonElement In argsEl.EnumerateArray()
                        Dim argTitleEl As JsonElement = Nothing
                        Assert.True(arg.TryGetProperty("title", argTitleEl), "missing arg.title for " & entry.GetProperty("name").GetString() & "." & arg.GetProperty("name").GetString())
                        Assert.False(String.IsNullOrWhiteSpace(argTitleEl.GetString()))
                        Assert.DoesNotContain("--", argTitleEl.GetString())
                    Next
                End If
            Next

            ' Unknown language tag falls back cleanly to English.
            Dim answerFallback As RemoteControlAnswer = RemoteVerbCatalogue.CommandsAnswer(
                manifest,
                langTag:="xx-unknown",
                titleOf:=AddressOf ExternalControlWords.TargetVerbTitle,
                argTitleOf:=AddressOf ExternalControlWords.TargetArgTitle)
            Dim statusFallback As JsonElement = EntriesOf(answerFallback).First(Function(e) e.GetProperty("name").GetString() = "status")
            Assert.Equal("Check status", statusFallback.GetProperty("remote").GetProperty("title").GetString())
        Next
    End Sub

End Class
#End If
