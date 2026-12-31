Option Strict On

Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Text
Imports System.Threading
Imports System.Threading.Tasks
Imports Xunit
Imports fmsl.AppCommands
Imports Sza.AppCommandsKit

''' <summary>
''' Ticket L0315, contract APP-COMMANDS 0.1: the pure profile library the viewer's command line stands on -
''' the strict parser (rules 1 and 3), the frozen spellings that stay ordinary launches (rule 2), the first
''' instance's decision (rules 7, 10, 12, 13), the request and response lines (rule 7), the files (rules 5,
''' 9, 14), the log redaction (rule 16) and the generated documents (rules 18 and 20). The window and the
''' second process are hand checks of the release (their WM_COPYDATA leg needs two real processes).
''' </summary>
Public Class AppCommandsTests

    Private Shared Function RepoRoot() As String
        Dim dir As New DirectoryInfo(AppContext.BaseDirectory)
        While dir IsNot Nothing
            If File.Exists(Path.Combine(dir.FullName, "FastMediaSorter.sln")) Then Return dir.FullName
            dir = dir.Parent
        End While
        Throw New InvalidOperationException("repository root not found above " & AppContext.BaseDirectory)
    End Function

    Private Shared Function Manifest() As AppCommandManifest
        Return ViewerCommandTable.Build()
    End Function

    Private Shared Function Parse(ParamArray args As String()) As AppCommandRefusal
        Dim result As AppCommandParseResult = AppCommandParser.Parse(Manifest(), args, AppCommandsProtocol.FmsParseOptions)
        If result.IsRefused Then Return result.Refusal
        Return Nothing
    End Function

    Private Shared Function ParseOk(ParamArray args As String()) As AppParsedCommand
        Dim result As AppCommandParseResult = AppCommandParser.Parse(Manifest(), args, AppCommandsProtocol.FmsParseOptions)
        Assert.True(result.IsParsed, "refused: " & If(result.Refusal Is Nothing, "", AppCommandsProtocol.MapParseDetail(result.Refusal)))
        Return result.Parsed
    End Function

    Private Shared Function WithTestVerb(risk As String) As AppCommandManifest
        Dim m As AppCommandManifest = Manifest()
        m.Commands.Add(New AppManifestCommand With {.Name = "test-read", .Summary = "test", .Synopsis = "test-read", .Risk = risk,
                                                    .ColdStart = AppColdStart.Refuse, .Since = "1.0"})
        Return m
    End Function

    Private Shared Function Req(command As String, Optional origin As String = "cli", Optional callerElevated As Boolean = False,
                                Optional schema As Integer = 1, Optional args As String() = Nothing) As AppCommandRequest
        Dim argList As List(Of String) = If(args Is Nothing, New List(Of String)(), New List(Of String)(args))
        Return New AppCommandRequest With {
            .SchemaVersion = schema,
            .Command = command,
            .Origin = origin,
            .RequestId = Guid.NewGuid().ToString("D"),
            .Args = argList,
            .Extra = AppCommandsProtocol.CreateRequestExtra(0, callerElevated)
        }
    End Function

    Private Shared Function Decide(request As AppCommandRequest, manifest As AppCommandManifest,
                                   restrictedAllowed As Boolean, busy As Boolean, receiverElevated As Boolean) As AppDispatchDecision
        Dim dispatcher As New AppCommandDispatcher(manifest, AppCommandsProtocol.CreateDispatchOptions(restrictedAllowed, busy, receiverElevated))
        Dim caller As New AppCallerInfo(processId:=AppCommandsProtocol.GetCallerPid(request),
                                        isElevated:=AppCommandsProtocol.GetCallerElevated(request))
        Return dispatcher.Evaluate(AppCommandRequestContext.FromRequest(request, caller))
    End Function

    ''' <summary>The shortest argument list the parser accepts for a verb: its required options and values.</summary>
    Private Shared Function ValidArgsOf(spec As AppManifestCommand) As String()
        Dim result As New List(Of String)()
        ' Item R.4: the first member of each oneOf group stands in for the group.
        Dim chosen As New HashSet(Of String)(StringComparer.Ordinal)
        For Each g As IReadOnlyList(Of String) In spec.OneOf
            chosen.Add(g(0))
        Next
        For Each a As AppManifestArg In spec.Args
            If Not a.Required AndAlso Not chosen.Contains(a.Name) Then Continue For
            Dim sample As String = If(String.Equals(a.Kind, AppArgumentKind.Int, StringComparison.Ordinal), "1", "x")
            If a.Values IsNot Nothing AndAlso a.Values.Count > 0 Then sample = a.Values(0)
            If a.Positional Then
                result.Add(sample)
            Else
                result.Add("--" & a.Name)
                If Not String.Equals(a.Kind, AppArgumentKind.Bool, StringComparison.Ordinal) Then result.Add(sample)
            End If
        Next
        Return result.ToArray()
    End Function

    ' --- rules 18 and 20: one table, two generated documents ---------------------------------------

    Private Shared Function Normalized(path As String) As String
        Return File.ReadAllText(path, Encoding.UTF8).Replace(vbCrLf, vbLf)
    End Function

    <Fact>
    Public Sub Docs_cli_commands_json_equals_the_table_in_code()
        Dim onDisk As String = Normalized(Path.Combine(RepoRoot(), "docs", "cli-commands.json"))
        Assert.True(String.Equals(Manifest().ToJson(AppManifestWriteOptions.Default), onDisk, StringComparison.Ordinal),
                    "docs/cli-commands.json is stale: run pwsh -NoProfile -File scripts/Build-CliDocs.ps1")
    End Sub

    <Fact>
    Public Sub Docs_CLI_md_equals_the_table_in_code()
        ' L0316: the file holds the viewer's document, then the Share Manager's section - both from their tables.
        Dim onDisk As String = Normalized(Path.Combine(RepoRoot(), "docs", "CLI.md"))
        Assert.True(String.Equals(CliDocument.Markdown(), onDisk, StringComparison.Ordinal),
                    "docs/CLI.md is stale: run pwsh -NoProfile -File scripts/Build-CliDocs.ps1")
    End Sub

    <Fact>
    Public Sub Docs_share_manager_json_equals_the_table_in_code()
        Dim onDisk As String = Normalized(Path.Combine(RepoRoot(), "docs", "cli-commands.share-manager.json"))
        Assert.True(String.Equals(ShareManagerCommandTable.Build().ToJson(AppManifestWriteOptions.Default), onDisk, StringComparison.Ordinal),
                    "docs/cli-commands.share-manager.json is stale: run pwsh -NoProfile -File scripts/Build-CliDocs.ps1")
    End Sub

    <Fact>
    Public Sub The_viewer_document_inside_CLI_md_is_unchanged_by_the_second_section()
        ' The viewer's own document stays the first part of the file, byte for byte.
        Dim onDisk As String = Normalized(Path.Combine(RepoRoot(), "docs", "CLI.md"))
        Assert.StartsWith(ViewerCommandTable.ToMarkdown(), onDisk, StringComparison.Ordinal)
    End Sub

    <Fact>
    Public Sub The_comparison_fails_on_a_changed_table()
        ' The negative control of the two facts above: a one-word change must be seen.
        Dim m As AppCommandManifest = Manifest()
        m.Commands(0).Summary &= " changed"
        Dim onDisk As String = Normalized(Path.Combine(RepoRoot(), "docs", "cli-commands.json"))
        Assert.False(String.Equals(m.ToJson(AppManifestWriteOptions.Default), onDisk, StringComparison.Ordinal))
    End Sub

    <Fact>
    Public Sub The_manifest_is_valid_json_with_every_verb_and_rule_18_fields()
        Dim root As AppJsonValue = Nothing
        Assert.True(AppJson.TryParse(Manifest().ToJson(AppManifestWriteOptions.Default), root))
        Assert.Equal(1, AppCommandsProtocol.GetInt(root, "schemaVersion", 0))
        Assert.Equal("FastMediaSorter_LITE.exe", AppCommandsProtocol.GetString(root, "exe"))
        Dim commandsValue As AppJsonValue = AppCommandsProtocol.GetArray(root, "commands")
        Assert.NotNull(commandsValue)
        Dim names As New List(Of String)()
        For Each o As AppJsonValue In commandsValue.Items
            Dim name As String = AppCommandsProtocol.GetString(o, "name")
            names.Add(name)
            For Each field As String In {"name", "aliases", "summary", "synopsis", "args", "returns", "risk", "coldStart",
                                         "wait", "timeoutMs", "interactive", "idempotent", "exitCodes", "examples", "since"}
                Assert.NotNull(o.Find(field))
            Next
            Assert.Contains(AppCommandsProtocol.GetString(o, "coldStart"), {AppColdStart.Start, AppColdStart.Oneshot, AppColdStart.Refuse})
            Assert.InRange(AppCommandsProtocol.GetInt(o, "timeoutMs", 0), 1, CommandBounds.MaxCompletionMs)
            Dim expectedRisk As String = If(name.StartsWith("phone-code", StringComparison.Ordinal) OrElse
                                            name.StartsWith("stream-catalog", StringComparison.Ordinal) OrElse
                                            name = "picture crop" OrElse name = "picture resize" OrElse
                                            name = "picture sheet" OrElse name = "picture compare",
                                            AppCommandRisk.WritesUserData, AppCommandRisk.Safe)
            ' L0318 / FMSWIN-0726 / FMSWIN-0802: reading what the window, resource list or picture files hold is reads-user-data.
            If name = "file current" OrElse name = "screenshot window" OrElse
               name = "resource list" OrElse name = "picture info" Then expectedRisk = AppCommandRisk.ReadsUserData
            ' FMSWIN-0625: the six Windows power verbs carry REMOTE-CONTROL 0.11 rule 21's class.
            If name = "device lock" OrElse name = "device screen-off" OrElse
               name = "device sleep" OrElse name = "device hibernate" OrElse
               name = "device restart" OrElse name = "device shutdown" Then expectedRisk = AppCommandRisk.DevicePower
            ' FMSWIN-0630: REMOTE-CONTROL 0.12 rules 26 and 27 add `device screenshot` (reads-user-data) and `device exec` (runs-code).
            If name = "device screenshot" Then expectedRisk = AppCommandRisk.ReadsUserData
            If name = "device exec" Then expectedRisk = AppCommandRisk.RunsCode
            ' FMSWIN-0876 / FMSWIN-1233 / FMSWIN-1320: local exchange account, linking, mode, setup status and sort verbs.
            If name = "exchange sign-in" OrElse name = "exchange sign-out" OrElse
               name = "exchange device-remove" OrElse name = "exchange link" OrElse
               name = "exchange mode" Then expectedRisk = AppCommandRisk.LeavesMachine
            If name = "exchange devices" OrElse name = "setup status" OrElse
               name = "sort destinations" OrElse name = "sort history" Then expectedRisk = AppCommandRisk.ReadsUserData
            If name = "sort set" Then expectedRisk = AppCommandRisk.WritesUserData
            If name = "antivirus add" OrElse name = "antivirus remove" Then expectedRisk = AppCommandRisk.WritesUserData
            Assert.Equal(expectedRisk, AppCommandsProtocol.GetString(o, "risk"))
        Next
        Assert.Equal({"commands", "version", "status", "show", "quit", "open", "phone-code receive",
                      "stream-catalog build", "stream-catalog check",
                      "file current", "file next", "file previous", "file first", "file last", "file goto",
                      "slideshow start", "slideshow stop", "screenshot window", "settings open",
                      "exchange status", "resource list",
                      "exchange sign-in", "exchange sign-out", "exchange devices", "exchange open-files", "exchange device-remove", "exchange link", "exchange mode",
                      "setup allow-commands", "setup listen", "setup grant", "setup revoke", "setup status",
                      "page status", "page open",
                      "sort destinations", "sort set", "sort history",
                      "picture info", "picture crop", "picture resize", "picture sheet", "picture compare",
                      "antivirus status", "antivirus add", "antivirus remove",
                      "device status", "device volume-get", "device volume-set", "device media-control",
                      "device lock", "device screen-off", "device keep-awake", "device brightness-set",
                      "device notify", "device ring", "device screenshot", "device sleep", "device hibernate",
                      "device power-cancel", "device restart", "device shutdown", "device exec"}, names.ToArray())
    End Sub

    <Fact>
    Public Sub Show_carries_the_frozen_aliases()
        Dim show As AppManifestCommand = Manifest().Find("show")
        Assert.Equal({"", "::fms-show-window::"}, show.Aliases.Select(Function(a) a.Spelling).ToArray())
        Dim pageArg As AppManifestArg = show.Args.Single(Function(a) a.Name = "page")
        Assert.Equal({"external-control"}, pageArg.Values.ToArray())
        Dim parsedPage As AppParsedCommand = ParseOk("show", "--page", "external-control")
        Assert.Equal("show", parsedPage.Command.Name)
        Assert.Equal("external-control", parsedPage.Value("page"))
    End Sub

    ' --- rule 2: every old spelling stays an ordinary launch -----------------------------------------

    <Fact>
    Public Sub An_empty_command_line_is_not_a_command()
        Assert.False(ViewerCommandTable.IsCommandLine(New String() {}))
    End Sub

    <Fact>
    Public Sub The_show_window_token_is_not_a_command()
        Assert.False(ViewerCommandTable.IsCommandLine({"::fms-show-window::"}))
    End Sub

    <Fact>
    Public Sub The_NoBack_flag_with_a_path_is_not_a_command()
        Assert.False(ViewerCommandTable.IsCommandLine({"-NoBack", "C:\photos\a.jpg"}))
    End Sub

    <Fact>
    Public Sub A_drive_path_is_not_a_command()
        Assert.False(ViewerCommandTable.IsCommandLine({"C:\photos\a.jpg"}))
    End Sub

    <Fact>
    Public Sub A_network_path_is_not_a_command()
        Assert.False(ViewerCommandTable.IsCommandLine({"\\server\share\a.png"}))
    End Sub

    <Fact>
    Public Sub A_relative_file_name_with_an_extension_is_not_a_command()
        Assert.False(ViewerCommandTable.IsCommandLine({"a.jpg"}))
        Assert.False(ViewerCommandTable.IsCommandLine({".jpg"}))
    End Sub

    <Fact>
    Public Sub A_path_split_over_several_arguments_is_not_a_command()
        Assert.False(ViewerCommandTable.IsCommandLine({"C:\My", "Photos\a.jpg"}))
    End Sub

    <Fact>
    Public Sub A_reserved_first_word_wins_over_a_file_of_the_same_name_and_the_disk_is_never_probed()
        ' APP-COMMANDS 0.2 item A.1: a file called "status" in the working folder does not turn the verb into a path,
        ' because the answer takes no file-system input at all (the signature has no probe to ask).
        Assert.Equal(1, GetType(ViewerCommandTable).GetMethod("IsCommandLine", System.Reflection.BindingFlags.NonPublic Or System.Reflection.BindingFlags.Public Or System.Reflection.BindingFlags.Static).GetParameters().Length)
        Assert.True(ViewerCommandTable.IsCommandLine({"status"}))
        Assert.True(ViewerCommandTable.IsCommandLine({"STATUS"}))
        Assert.True(ViewerCommandTable.IsCommandLine({"file", "current"}))
        ' A first word no verb or alias begins is not a command: it stays the path it always was.
        Assert.False(ViewerCommandTable.IsCommandLine({"holiday"}))
        Assert.False(ViewerCommandTable.IsCommandLine({"no-such-word"}))
    End Sub

    <Fact>
    Public Sub The_reserved_first_words_are_the_verb_starts_and_nothing_else()
        Dim m As AppCommandManifest = Manifest()
        For Each word As String In {"commands", "version", "status", "show", "quit", "open", "phone-code", "stream-catalog", "file", "slideshow", "screenshot", "settings", "exchange", "resource"}
            Assert.True(m.IsReservedFirstWord(word), word)
        Next
        For Each word As String In {"photo", "current", "window", "a.jpg", "-NoBack", ""}
            Assert.False(m.IsReservedFirstWord(word), word)
        Next
    End Sub

    ' --- rules 1 and 3: the strict parser ------------------------------------------------------------

    <Fact>
    Public Sub An_unknown_verb_is_exit_10()
        Dim r As AppCommandRefusal = Parse("frobnicate")
        Assert.Equal(AppCommandReason.UnknownVerb, r.Reason)
        Assert.Equal("frobnicate", AppCommandsProtocol.NormalizeOffendingWord(r))
        Assert.Equal(AppExitCode.Usage, AppCommandsProtocol.FmsReasonTable.Resolve(r.Reason).ExitCode)
    End Sub

    <Fact>
    Public Sub An_unknown_option_is_exit_10()
        Dim r As AppCommandRefusal = Parse("status", "--frob")
        Assert.Equal(AppCommandReason.BadArgument, r.Reason)
        Assert.Equal(AppCommandsProtocol.DetailUnknownOption, AppCommandsProtocol.MapParseDetail(r))
        Assert.Equal(AppExitCode.Usage, AppCommandsProtocol.FmsReasonTable.Resolve(r.Reason).ExitCode)
    End Sub

    <Fact>
    Public Sub A_single_dash_switch_is_exit_10()
        Assert.Equal(AppCommandsProtocol.DetailUnknownOption, AppCommandsProtocol.MapParseDetail(Parse("status", "-json")))
        Assert.Equal(AppCommandsProtocol.DetailUnknownOption, AppCommandsProtocol.MapParseDetail(Parse("status", "/json")))
    End Sub

    <Fact>
    Public Sub A_bad_bool_value_is_exit_10()
        Assert.Equal(AppCommandsProtocol.DetailBadValue, AppCommandsProtocol.MapParseDetail(Parse("status", "--json=maybe")))
    End Sub

    <Fact>
    Public Sub A_missing_option_value_is_exit_10()
        Assert.Equal(AppCommandsProtocol.DetailMissingValue, AppCommandsProtocol.MapParseDetail(Parse("status", "--result")))
        Assert.Equal(AppCommandsProtocol.DetailMissingValue, AppCommandsProtocol.MapParseDetail(Parse("status", "--result", "--json")))
    End Sub

    <Fact>
    Public Sub An_extra_value_is_exit_10()
        Dim r As AppCommandRefusal = Parse("quit", "now")
        Assert.Equal(AppCommandsProtocol.DetailExtraValue, AppCommandsProtocol.MapParseDetail(r))
        Assert.Equal(AppExitCode.Usage, AppCommandsProtocol.FmsReasonTable.Resolve(r.Reason).ExitCode)
    End Sub

    <Fact>
    Public Sub An_argument_over_32_KiB_is_too_large()
        Dim r As AppCommandRefusal = Parse("status", "--result", New String("a"c, CommandBounds.MaxArgumentBytes + 1))
        Assert.Equal(AppCommandReason.TooLarge, r.Reason)
        Assert.Equal(AppExitCode.Usage, AppCommandsProtocol.FmsReasonTable.Resolve(r.Reason).ExitCode)
    End Sub

    <Fact>
    Public Sub A_request_over_64_KiB_is_too_large()
        Dim chunk As New String("a"c, 30000)
        Dim r As AppCommandRefusal = Parse("status", chunk, chunk, chunk)
        Assert.Equal(AppCommandReason.TooLarge, r.Reason)
        Assert.Equal(AppCommandsProtocol.DetailRequestTooLarge, AppCommandsProtocol.MapParseDetail(r))
    End Sub

    <Fact>
    Public Sub Verbs_and_options_ignore_case_values_do_not()
        Dim p As AppParsedCommand = ParseOk("STATUS", "--JSON", "--Result=C:\Out\R.json")
        Assert.Equal("status", p.Command.Name)
        Assert.True(p.Flag("json"))
        Assert.Equal("C:\Out\R.json", p.Value("result"))
    End Sub

    <Fact>
    Public Sub An_option_value_may_follow_as_the_next_argument()
        Assert.Equal("out.json", ParseOk("status", "--result", "out.json").Value("result"))
    End Sub

    <Fact>
    Public Sub Every_base_verb_parses_bare()
        For Each verb As String In {"commands", "version", "status", "show", "quit"}
            Assert.Equal(verb, ParseOk(verb).Command.Name)
        Next
    End Sub

    ' --- rules 7, 10, 12, 13: the first instance decides before anything runs ------------------------

    <Fact>
    Public Sub A_refused_request_carries_nothing_to_run()
        Dim d As AppDispatchDecision = Decide(Req("status", args:={"--frob"}), Manifest(), True, False, False)
        Assert.Equal(AppCommandReason.BadArgument, d.Refusal.Reason)
        Assert.Null(d.Parsed)
        Dim u As AppDispatchDecision = Decide(Req("frobnicate"), Manifest(), True, False, False)
        Assert.Equal(AppCommandReason.UnknownVerb, u.Refusal.Reason)
        Assert.Null(u.Parsed)
    End Sub

    <Fact>
    Public Sub A_restricted_verb_is_switch_off_while_the_setting_is_off()
        Dim d As AppDispatchDecision = Decide(Req("test-read"), WithTestVerb(AppCommandRisk.ReadsUserData), False, False, False)
        Assert.Equal(AppCommandReason.SwitchOff, d.Refusal.Reason)
        Assert.Equal(AppExitCode.Permission, AppCommandsProtocol.FmsReasonTable.Resolve(d.Refusal.Reason).ExitCode)
        Assert.Equal(AppCommandStatus.Refused, AppCommandsProtocol.FmsReasonTable.Resolve(d.Refusal.Reason).AnswerStatus)
    End Sub

    <Fact>
    Public Sub A_restricted_verb_runs_once_the_setting_is_on()
        Dim d As AppDispatchDecision = Decide(Req("test-read"), WithTestVerb(AppCommandRisk.WritesUserData), True, False, False)
        Assert.True(d.IsAllowed)
        Assert.NotNull(d.Parsed)
    End Sub

    <Fact>
    Public Sub A_claimed_sibling_origin_never_lifts_the_setting()
        ' Item T.1: a window message cannot prove its sender, so the origin on the line is read and dropped. The line is
        ' parsed the way the receiver parses it: whatever origin it claims, the request is a command line request.
        For Each risk As String In {AppCommandRisk.ReadsUserData, AppCommandRisk.WritesUserData, AppCommandRisk.LeavesMachine}
            Dim line As String = AppCommandsProtocol.WriteRequestLine(Req("test-read", origin:="sibling"))
            Assert.Contains("sibling", line)
            Dim parsed As AppCommandRequest = Nothing
            Assert.True(AppCommandsProtocol.TryReadRequest(line, parsed))
            Assert.Equal(CommandOrigin.Cli, parsed.Origin)
            Dim d As AppDispatchDecision = Decide(parsed, WithTestVerb(risk), False, False, False)
            Assert.Equal(AppCommandReason.SwitchOff, d.Refusal.Reason)
            Assert.Equal(AppCommandReason.SwitchOff, Decide(Req("test-read", origin:="sibling"), WithTestVerb(risk), False, False, False).Refusal.Reason)
        Next
    End Sub

    <Fact>
    Public Sub A_claimed_sibling_origin_does_not_lift_the_setting_for_the_real_restricted_verbs()
        Dim m As AppCommandManifest = Manifest()
        Dim checkedRestricted As Integer = 0
        For Each spec As AppManifestCommand In m.Commands
            If String.Equals(spec.Risk, AppCommandRisk.Safe, StringComparison.Ordinal) Then Continue For
            If spec.IsNeverForwarded Then Continue For
            If spec.HasLegacyAlias Then Continue For
            checkedRestricted += 1
            Dim request As AppCommandRequest = Req(spec.Name, origin:="sibling", args:=ValidArgsOf(spec))
            Assert.Equal(AppCommandReason.SwitchOff, Decide(request, m, False, False, False).Refusal.Reason)
        Next
        Assert.True(checkedRestricted >= 2, "file current and screenshot window are restricted verbs with no legacy alias")
    End Sub

    <Fact>
    Public Sub Legacy_lifts_only_the_setting_and_only_for_a_verb_with_a_legacy_alias()
        Dim m As AppCommandManifest = Manifest()
        Dim receive As AppManifestCommand = m.Find("phone-code receive")
        Assert.True(receive.HasLegacyAlias)
        Dim legacyRequest As AppCommandRequest = Req("phone-code receive", args:={"--secret-file", "C:\t\c.txt"})
        legacyRequest.Legacy = True
        Assert.True(Decide(legacyRequest, m, False, False, False).IsAllowed)
        ' It lifts rule 13 only: the parser, elevation and busy all still apply.
        Dim noArgs As AppCommandRequest = Req("phone-code receive")
        noArgs.Legacy = True
        Assert.Equal(AppCommandReason.BadArgument, Decide(noArgs, m, False, False, False).Refusal.Reason)
        Assert.Equal(AppCommandReason.Elevation, Decide(legacyRequest, m, False, False, True).Refusal.Reason)
        Assert.Equal(AppCommandReason.Busy, Decide(legacyRequest, m, False, True, False).Refusal.Reason)
        ' A verb with no legacy alias takes no lift from the member.
        Dim shot As AppManifestCommand = m.Find("screenshot window")
        Assert.False(shot.HasLegacyAlias)
        Dim claim As AppCommandRequest = Req("screenshot window", args:=ValidArgsOf(shot))
        claim.Legacy = True
        Assert.Equal(AppCommandReason.SwitchOff, Decide(claim, m, False, False, False).Refusal.Reason)
        ' The member rides the line only when true, and a line without it reads false.
        Dim plain As AppCommandRequest = Nothing
        Assert.True(AppCommandsProtocol.TryReadRequest(AppCommandsProtocol.WriteRequestLine(Req("status")), plain))
        Assert.False(plain.Legacy)
        Assert.DoesNotContain("legacy", AppCommandsProtocol.WriteRequestLine(Req("status")))
        Dim carried As AppCommandRequest = Nothing
        Assert.True(AppCommandsProtocol.TryReadRequest(AppCommandsProtocol.WriteRequestLine(legacyRequest), carried))
        Assert.True(carried.Legacy)
    End Sub

    <Fact>
    Public Sub A_safe_verb_is_never_gated()
        Dim d As AppDispatchDecision = Decide(Req("status"), Manifest(), False, False, False)
        Assert.True(d.IsAllowed)
    End Sub

    <Fact>
    Public Sub A_busy_window_answers_busy_11()
        Dim d As AppDispatchDecision = Decide(Req("show"), Manifest(), False, True, False)
        Assert.Equal(AppCommandReason.Busy, d.Refusal.Reason)
        Assert.Equal(AppExitCode.NotReady, AppCommandsProtocol.FmsReasonTable.Resolve(d.Refusal.Reason).ExitCode)
        Assert.Equal(AppCommandStatus.Busy, AppCommandsProtocol.FmsReasonTable.Resolve(d.Refusal.Reason).AnswerStatus)
    End Sub

    <Fact>
    Public Sub A_newer_schema_is_refused_with_exit_2()
        Dim d As AppDispatchDecision = Decide(Req("status", schema:=2), Manifest(), True, False, False)
        Assert.Equal(AppCommandReason.Schema, d.Refusal.Reason)
        Assert.Equal(AppExitCode.NotProven, AppCommandsProtocol.FmsReasonTable.Resolve(d.Refusal.Reason).ExitCode)
    End Sub

    <Fact>
    Public Sub An_elevated_receiver_refuses_a_caller_that_is_not()
        Dim d As AppDispatchDecision = Decide(Req("quit"), Manifest(), True, False, True)
        Assert.Equal(AppCommandReason.Elevation, d.Refusal.Reason)
        Assert.Equal(AppExitCode.Permission, AppCommandsProtocol.FmsReasonTable.Resolve(d.Refusal.Reason).ExitCode)
        Assert.True(Decide(Req("quit", callerElevated:=True), Manifest(), True, False, True).IsAllowed)
    End Sub

    <Fact>
    Public Sub Every_reason_token_has_its_rule_12_status_and_exit()
        Dim expected As New Dictionary(Of String, Tuple(Of String, Integer)) From {
            {"unknown-verb", Tuple.Create("refused", 10)}, {"bad-argument", Tuple.Create("refused", 10)},
            {"too-large", Tuple.Create("refused", 10)}, {"schema", Tuple.Create("refused", 2)},
            {"switch-off", Tuple.Create("refused", 12)}, {"elevation", Tuple.Create("refused", 12)},
            {"busy", Tuple.Create("busy", 11)}, {"not-running", Tuple.Create("refused", 11)},
            {"target-missing", Tuple.Create("failed", 11)}, {"timeout", Tuple.Create("failed", 2)},
            {"cancelled", Tuple.Create("failed", 16)},
            {"error", Tuple.Create("failed", 1)}, {"no-space", Tuple.Create("failed", 13)},
            {"io-error", Tuple.Create("failed", 14)}, {"network", Tuple.Create("failed", 15)},
            {"response-too-large", Tuple.Create("failed", 1)}, {"exists", Tuple.Create("failed", 11)},
            {"untrusted-cert", Tuple.Create("refused", 10)}, {"needs-person", Tuple.Create("refused", 12)}}
        Assert.Equal(expected.Count, CommandReasons.All.Length)
        For Each reason As String In CommandReasons.All
            Dim entry As AppReasonRow = AppCommandsProtocol.FmsReasonTable.Resolve(reason)
            Assert.Equal(expected(reason).Item1, entry.AnswerStatus)
            Assert.Equal(expected(reason).Item2, entry.ExitCode)
        Next
    End Sub

    ' --- APP-COMMANDS 0.2 items I.3, L, M, N.1 ------------------------------------------------------

    <Fact>
    Public Sub An_answer_belongs_to_a_request_only_by_its_own_non_empty_request_id()
        Dim id As String = Guid.NewGuid().ToString("D")
        Assert.True(AppCommandsProtocol.IsAnswerTo(AppCommandsProtocol.DoneResponse(id, "ok"), id))
        Assert.True(AppCommandsProtocol.IsAnswerTo(AppCommandsProtocol.DoneResponse(id.ToUpperInvariant(), "ok"), id))
        Assert.False(AppCommandsProtocol.IsAnswerTo(AppCommandsProtocol.DoneResponse(String.Empty, "x"), id))
        Assert.False(AppCommandsProtocol.IsAnswerTo(AppCommandsProtocol.DoneResponse(Nothing, "x"), id))
        Assert.False(AppCommandsProtocol.IsAnswerTo(AppCommandsProtocol.DoneResponse(Guid.NewGuid().ToString("D"), "x"), id))
        ' Both callers read an answer that is not theirs as unreadable (exit 2) and never take its code.
        Dim client As String = SourceText("src", "AppCommands", "ViewerCommandClient.vb")
        Assert.Contains("AppCommandsProtocol.IsAnswerTo(response, requestId)", client)
        Assert.Contains("AppCommandReason.Schema, AppCommandsText.ForReason(AppCommandReason.Schema)", client)
    End Sub

    <Fact>
    Public Sub A_response_line_over_64_KiB_fails_with_response_too_large_and_keeps_the_request_id()
        Dim id As String = Guid.NewGuid().ToString("D")
        Dim small As AppCommandResponse = AppCommandsProtocol.DoneResponse(id, "ok")
        Assert.Equal(AppCommandsProtocol.WriteResponseLine(small), AppCommandsProtocol.WriteBoundedResponseLine(small, "too large"))
        Dim data As AppJsonValue = AppCommandsProtocol.JsonObj()
        data.Add("blob", AppJsonValue.Text(New String("x"c, CommandBounds.MaxResponseBytes)))
        Dim big As AppCommandResponse = AppCommandsProtocol.DoneResponse(id, "ok", data)
        Dim line As String = AppCommandsProtocol.WriteBoundedResponseLine(big, "too large")
        Assert.True(Encoding.UTF8.GetByteCount(line) <= CommandBounds.MaxResponseBytes)
        Dim back As AppCommandResponse = Nothing
        Assert.True(AppCommandsProtocol.TryReadResponse(line, back))
        Assert.Equal(id, back.RequestId)
        Assert.Equal(AppCommandStatus.Failed, back.Status)
        Assert.Equal(AppCommandReason.ResponseTooLarge, back.Reason)
        Assert.Equal(AppExitCode.Failed, back.ExitCode)
        Assert.Null(back.Data)
        ' The one place a reply is finished writes through the bound, in both programs.
        Assert.Contains("WriteBoundedResponseLine(", SourceText("src", "Main_Form.AppCommands.vb"))
        Assert.Contains("WriteBoundedResponseLine(", SourceText("src", "FastMediaSorterCompanion", "TrayContext.AppCommands.vb"))
    End Sub

    <Fact>
    Public Sub A_line_that_cannot_be_read_is_answered_only_into_the_own_reply_file()
        Dim reply As String = CommandFiles.ReplyPathFor(ViewerCommandTable.ReplyFolder, Guid.NewGuid().ToString("D"))
        Dim noId As AppJsonValue = AppCommandsProtocol.JsonObj()
        noId.Add("schemaVersion", AppJsonValue.Number(1L))
        noId.Add("command", AppJsonValue.Text("status"))
        noId.Add("replyPath", AppJsonValue.Text(reply))
        Dim replyOut As String = Nothing
        Dim reason As String = Nothing
        Assert.True(AppCommandsProtocol.TryAnswerUnreadable(AppCommandsProtocol.ToJsonLine(noId), ViewerCommandTable.ReplyFolder, replyOut, reason))
        Assert.Equal(reply, replyOut)
        Assert.Equal(AppCommandReason.BadArgument, reason)
        ' Over the bound of rule 3: too-large.
        Dim fat As AppJsonValue = AppCommandsProtocol.JsonObj()
        fat.Add("replyPath", AppJsonValue.Text(reply))
        fat.Add("padding", AppJsonValue.Text(New String("x"c, CommandBounds.MaxRequestBytes)))
        Assert.True(AppCommandsProtocol.TryAnswerUnreadable(AppCommandsProtocol.ToJsonLine(fat), ViewerCommandTable.ReplyFolder, replyOut, reason))
        Assert.Equal(AppCommandReason.TooLarge, reason)
        ' No answer: not JSON, no reply path, a path outside the reply folder, a name that is not a GUID, another program's folder.
        Assert.False(AppCommandsProtocol.TryAnswerUnreadable("not json", ViewerCommandTable.ReplyFolder, replyOut, reason))
        Assert.False(AppCommandsProtocol.TryAnswerUnreadable("{""command"":""status""}", ViewerCommandTable.ReplyFolder, replyOut, reason))
        Dim outside As AppJsonValue = AppCommandsProtocol.JsonObj()
        outside.Add("replyPath", AppJsonValue.Text("C:\Windows\Temp\" & Guid.NewGuid().ToString("D") & ".reply.json"))
        Assert.False(AppCommandsProtocol.TryAnswerUnreadable(AppCommandsProtocol.ToJsonLine(outside), ViewerCommandTable.ReplyFolder, replyOut, reason))
        Dim named As AppJsonValue = AppCommandsProtocol.JsonObj()
        named.Add("replyPath", AppJsonValue.Text(CommandFiles.ReplyDirectory(ViewerCommandTable.ReplyFolder) & "\a-name.reply.json"))
        Assert.False(AppCommandsProtocol.TryAnswerUnreadable(AppCommandsProtocol.ToJsonLine(named), ViewerCommandTable.ReplyFolder, replyOut, reason))
        Assert.False(AppCommandsProtocol.TryAnswerUnreadable(AppCommandsProtocol.ToJsonLine(noId), ShareManagerCommandTable.ReplyFolder, replyOut, reason))
        ' Both receivers answer such a line with an empty request id.
        Assert.Contains("TryAnswerUnreadable(", SourceText("src", "Main_Form.AppCommands.vb"))
        Assert.Contains("TryAnswerUnreadable(", SourceText("src", "FastMediaSorterCompanion", "TrayContext.vb"))
    End Sub

    <Fact>
    Public Sub Quit_takes_stop_jobs_as_a_bool_option_and_the_busy_refusal_names_it()
        Dim quit As AppManifestCommand = Manifest().Find("quit")
        Dim stopJobs As AppManifestArg = quit.FindOption("stop-jobs")
        Assert.NotNull(stopJobs)
        Assert.Equal(AppArgumentKind.Bool, stopJobs.Kind)
        Dim result As AppCommandParseResult = AppCommandParser.Parse(Manifest(), {"quit", "--stop-jobs"}, AppCommandsProtocol.FmsParseOptions)
        Assert.True(result.IsParsed)
        Assert.True(result.Parsed.Flag("stop-jobs"))
        Dim handler As String = SourceText("src", "Main_Form.AppCommands.vb")
        Assert.Contains("parsed.Flag(""stop-jobs"")", handler)
        Assert.Contains("AppCommandsText.QuitWhileJobsRun()", handler)
        Assert.Contains("CancelBatch()", handler)
        Assert.Contains("--stop-jobs", SourceText("src", "AppCommands", "AppCommandsText.vb"))
    End Sub

    ' --- rule 7: the lines ---------------------------------------------------------------------------

    <Fact>
    Public Sub A_request_line_round_trips_and_has_no_line_break()
        Dim r As AppCommandRequest = Req("status", args:={"--result", "C:\out\""x"".json"})
        r.WorkingDir = "C:\work"
        r.ReplyPath = "C:\temp\x.reply.json"
        r.Extra = AppCommandsProtocol.CreateRequestExtra(4242, False)
        Dim line As String = AppCommandsProtocol.WriteRequestLine(r)
        Assert.DoesNotContain(vbLf, line)
        Assert.DoesNotContain(vbCr, line)
        Dim back As AppCommandRequest = Nothing
        Assert.True(AppCommandsProtocol.TryReadRequest(line, back))
        Assert.Equal("status", back.Command)
        Assert.Equal({"--result", "C:\out\""x"".json"}, back.Args.ToArray())
        Assert.Equal(r.RequestId, back.RequestId)
        Assert.Equal(4242, AppCommandsProtocol.GetCallerPid(back))
        Assert.Equal("C:\temp\x.reply.json", back.ReplyPath)
    End Sub

    <Fact>
    Public Sub A_malformed_request_is_not_a_request()
        Dim r As AppCommandRequest = Nothing
        Assert.False(AppCommandsProtocol.TryReadRequest("{""schemaVersion"":1", r))
        Assert.False(AppCommandsProtocol.TryReadRequest("{""schemaVersion"":1,""command"":""status""}", r))
        Assert.False(AppCommandsProtocol.TryReadRequest("[1,2]", r))
        Assert.False(AppCommandsProtocol.TryReadRequest(New String("["c, 100) & New String("]"c, 100), r))
    End Sub

    <Fact>
    Public Sub A_response_line_round_trips_and_omits_reason_on_done()
        Dim data As AppJsonValue = AppCommandsProtocol.JsonObj()
        data.Add("ready", AppJsonValue.Flag(True))
        Dim done As AppCommandResponse = AppCommandsProtocol.DoneResponse("id-1", "Ready.", data)
        done.Reason = AppCommandReason.Busy
        Dim line As String = AppCommandsProtocol.WriteResponseLine(done)
        Assert.DoesNotContain("""reason""", line)
        Dim back As AppCommandResponse = Nothing
        Assert.True(AppCommandsProtocol.TryReadResponse(line, back))
        Assert.Equal(AppCommandStatus.Done, back.Status)
        Assert.True(AppCommandsProtocol.GetBool(back.Data, "ready", False))
    End Sub

    <Fact>
    Public Sub An_exit_code_outside_the_vocabulary_reads_as_failure()
        Dim back As AppCommandResponse = Nothing
        Assert.True(AppCommandsProtocol.TryReadResponse("{""schemaVersion"":1,""requestId"":""x"",""status"":""failed"",""exitCode"":99}", back))
        Assert.Equal(AppExitCode.Failed, back.ExitCode)
    End Sub

    <Fact>
    Public Sub App_commands_0_6_recognizes_container_exit_band_20_to_24_and_optional_command_verdict()
        For Each code As Integer In {0, 1, 2, 10, 11, 12, 13, 14, 15, 16, 20, 21, 22, 23, 24}
            Assert.True(AppExitCode.IsKnown(code), code.ToString())
        Next
        For Each code As Integer In {3, 9, 17, 19, 25, 99}
            Assert.False(AppExitCode.IsKnown(code), code.ToString())
        Next

        Assert.Equal("Done", AppCommandVerdict.From(AppCommandStatus.Done, AppExitCode.Done))
        Assert.Equal("Done", AppCommandVerdict.From(AppCommandStatus.Accepted, AppExitCode.Done))
        Assert.Equal("Failed", AppCommandVerdict.From(AppCommandStatus.Failed, AppExitCode.Failed))
        Assert.Equal("Failed", AppCommandVerdict.From(AppCommandStatus.Failed, AppExitCode.ContainerCredentialOrTamper))
        Assert.Equal("Failed", AppCommandVerdict.From(AppCommandStatus.Failed, AppExitCode.ContainerDamaged))
        Assert.Equal("Not proven", AppCommandVerdict.From(AppCommandStatus.Failed, AppExitCode.NotProven))
        Assert.Equal("Not proven", AppCommandVerdict.From(AppCommandStatus.Failed, AppExitCode.Usage))
        Assert.Equal("Not proven", AppCommandVerdict.From(AppCommandStatus.Failed, AppExitCode.Network))
        Assert.Equal("Not proven", AppCommandVerdict.From(AppCommandStatus.Failed, AppExitCode.ContainerUnsupported))
        Assert.Equal("Not proven", AppCommandVerdict.From(AppCommandStatus.Failed, AppExitCode.ContainerTransportUnavailable))
        Assert.Equal("Not proven", AppCommandVerdict.From(AppCommandStatus.Failed, AppExitCode.ContainerBusy))
        Assert.Equal("Not proven", AppCommandVerdict.From(AppCommandStatus.Refused, AppExitCode.Usage))
        Assert.Equal("Not proven", AppCommandVerdict.From(AppCommandStatus.Busy, AppExitCode.NotReady))
        Assert.Equal("Stopped", AppCommandVerdict.From(AppCommandStatus.Failed, AppExitCode.Stopped))

        Dim resp As AppCommandResponse = AppCommandsProtocol.DoneResponse("id-06", "Ready.", command:="status")
        Dim line As String = AppCommandsProtocol.WriteResponseLine(resp)
        Assert.Contains("""command"":""status""", line)
        Assert.Contains("""verdict"":""Done""", line)
        Dim parsed As AppCommandResponse = Nothing
        Assert.True(AppCommandsProtocol.TryReadResponse(line, parsed))
        Assert.Equal("status", parsed.Command)
        Assert.Equal("Done", parsed.Verdict)

        Dim withoutCmd As AppCommandResponse = AppCommandsProtocol.ReasonResponse("id-06b", AppCommandReason.BadArgument, "Bad.")
        Dim noCmdLine As String = AppCommandsProtocol.WriteResponseLine(withoutCmd)
        Assert.DoesNotContain("""command""", noCmdLine)
        Assert.Contains("""verdict"":""Not proven""", noCmdLine)

        Dim data As AppJsonValue = AppCommandsProtocol.JsonObj()
        data.Add("blob", AppJsonValue.Text(New String("x"c, CommandBounds.MaxResponseBytes)))
        Dim big As AppCommandResponse = AppCommandsProtocol.DoneResponse("id-06c", "ok", data, command:="share list")
        Dim boundedLine As String = AppCommandsProtocol.WriteBoundedResponseLine(big, "too large")
        Assert.Contains("""command"":""share list""", boundedLine)
        Assert.Contains("""verdict"":""Failed""", boundedLine)

        Dim containerResp As AppCommandResponse = Nothing
        Assert.True(AppCommandsProtocol.TryReadResponse("{""schemaVersion"":1,""requestId"":""c"",""command"":""fdsec"",""status"":""failed"",""verdict"":""Not proven"",""exitCode"":22}", containerResp))
        Assert.Equal(22, containerResp.ExitCode)
        Assert.Equal("fdsec", containerResp.Command)
        Assert.Equal("Not proven", containerResp.Verdict)
    End Sub

    ' --- files: the reply folder, rule 9, rule 14, rule 5 --------------------------------------------

    <Fact>
    Public Sub A_reply_path_is_accepted_only_in_the_reply_folder_and_named_by_the_id()
        Dim id As String = Guid.NewGuid().ToString("D")
        Dim good As New AppCommandRequest With {.RequestId = id, .ReplyPath = CommandFiles.ReplyPathFor(ViewerCommandTable.ReplyFolder, id)}
        Assert.True(CommandFiles.IsValidReplyPath(ViewerCommandTable.ReplyFolder, good))
        Dim elsewhere As New AppCommandRequest With {.RequestId = id, .ReplyPath = "C:\Windows\" & id & ".reply.json"}
        Assert.False(CommandFiles.IsValidReplyPath(ViewerCommandTable.ReplyFolder, elsewhere))
        Dim climbing As New AppCommandRequest With {.RequestId = id,
            .ReplyPath = Path.Combine(CommandFiles.ReplyDirectory(ViewerCommandTable.ReplyFolder), "..", id & ".reply.json")}
        Assert.False(CommandFiles.IsValidReplyPath(ViewerCommandTable.ReplyFolder, climbing))
        Dim notGuid As New AppCommandRequest With {.RequestId = "..\evil", .ReplyPath = CommandFiles.ReplyPathFor(ViewerCommandTable.ReplyFolder, "..\evil")}
        Assert.False(CommandFiles.IsValidReplyPath(ViewerCommandTable.ReplyFolder, notGuid))
    End Sub

    ' FMSWIN-1124: a caller with a redirected TEMP must name the folder the running copy expects.

    <Fact>
    Public Sub The_reply_folder_follows_the_account_and_not_the_process_temporary_folder()
        Assert.Equal("C:\acc\tmp", AppReplyFile.ChooseTempPath("C:\acc\tmp", "C:\acc\temp", "D:\redirected"))
        Assert.Equal("C:\acc\temp", AppReplyFile.ChooseTempPath(Nothing, "C:\acc\temp", "D:\redirected"))
        Assert.Equal("D:\redirected", AppReplyFile.ChooseTempPath("", "%NOWHERE%\temp", "D:\redirected"))
        Assert.Equal(Path.Combine(CommandFiles.AccountTempPath(), ViewerCommandTable.ReplyFolder),
                     CommandFiles.ReplyDirectory(ViewerCommandTable.ReplyFolder))
    End Sub

    <Fact>
    Public Sub A_reply_path_under_the_receivers_own_temporary_folder_is_still_accepted()
        Dim id As String = Guid.NewGuid().ToString("D")
        Dim older As New AppCommandRequest With {.RequestId = id,
            .ReplyPath = Path.Combine(Path.GetTempPath(), ViewerCommandTable.ReplyFolder, id & ".reply.json")}
        Assert.True(CommandFiles.IsValidReplyPath(ViewerCommandTable.ReplyFolder, older))
        Assert.True(CommandFiles.IsValidReplyFile(ViewerCommandTable.ReplyFolder, older.ReplyPath))
        Assert.False(CommandFiles.IsValidReplyPath(ShareManagerCommandTable.ReplyFolder, older))
    End Sub

    Private Shared Function ScratchFolder() As String
        Dim dir As String = Path.Combine(Path.GetTempPath(), "fms-appcommands-tests", Guid.NewGuid().ToString("N"))
        Directory.CreateDirectory(dir)
        Return dir
    End Function

    <Fact>
    Public Sub A_result_file_is_written_whole_and_replaced_whole()
        Dim dir As String = ScratchFolder()
        Try
            Dim target As String = Path.Combine(dir, "r.json")
            Dim data As AppJsonValue = AppCommandsProtocol.JsonObj()
            data.Add("pid", AppJsonValue.Number(7L))
            CommandFiles.WriteResult(target, data)
            Assert.Equal("{""pid"": 7}" & vbLf, File.ReadAllText(target).Replace(vbLf & "  ", "").Replace(vbLf & "}", "}"))
            Assert.Equal(New UTF8Encoding(False).GetBytes("{" & vbLf & "  ""pid"": 7" & vbLf & "}" & vbLf), File.ReadAllBytes(target))
            CommandFiles.WriteResult(target, DirectCast(Nothing, AppJsonValue))
            Assert.Equal("{}" & vbLf, File.ReadAllText(target))
            Assert.Equal(New UTF8Encoding(False).GetBytes("{}" & vbLf), File.ReadAllBytes(target))
            Assert.Single(Directory.GetFiles(dir))
        Finally
            Directory.Delete(dir, True)
        End Try
    End Sub

    <Fact>
    Public Sub WriteWhole_RetriesTransientLockAndLeavesNoTemp()
        Dim dir As String = ScratchFolder()
        Try
            Dim target As String = Path.Combine(dir, "r.json")
            Dim first As Byte() = New UTF8Encoding(False).GetBytes("{""n"":1}" & vbLf)
            Dim second As Byte() = New UTF8Encoding(False).GetBytes("{""n"":2}" & vbLf)
            CommandFiles.WriteWhole(target, first)

            Dim locked As New ManualResetEventSlim(False)
            Dim startedWrite As New ManualResetEventSlim(False)
            Dim holder As New Thread(
                Sub()
                    Using fs As New FileStream(target, FileMode.Open, FileAccess.Read, FileShare.Read)
                        locked.Set()
                        startedWrite.Wait(5000)
                        Thread.Sleep(120)
                    End Using
                End Sub) With {.IsBackground = True}
            holder.Start()
            Assert.True(locked.Wait(10000))
            startedWrite.Set()

            CommandFiles.WriteWhole(target, second)
            Assert.True(holder.Join(5000))

            Assert.Equal(second, File.ReadAllBytes(target))
            Assert.Empty(Directory.GetFiles(dir, "*.tmp"))
        Finally
            Directory.Delete(dir, True)
        End Try
    End Sub

    <Fact>
    Public Sub WriteWhole_OnPersistentLockThrowsKeepsOldBytesAndLeaksNoTemp()
        Dim dir As String = ScratchFolder()
        Try
            Dim target As String = Path.Combine(dir, "r.json")
            Dim original As Byte() = New UTF8Encoding(False).GetBytes("{""n"":1}" & vbLf)
            Dim updated As Byte() = New UTF8Encoding(False).GetBytes("{""n"":2}" & vbLf)
            CommandFiles.WriteWhole(target, original)

            Using holder As New FileStream(target, FileMode.Open, FileAccess.Read, FileShare.Read)
                Dim ex As Exception = Xunit.Record.Exception(Sub() CommandFiles.WriteWhole(target, updated))
                Assert.NotNull(ex)
                Assert.True(TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException)
            End Using

            Assert.Equal(original, File.ReadAllBytes(target))
            Assert.Empty(Directory.GetFiles(dir, "*.tmp"))
        Finally
            Directory.Delete(dir, True)
        End Try
    End Sub

    <Fact>
    Public Sub An_out_file_is_kept_without_overwrite()
        Dim dir As String = ScratchFolder()
        Try
            Dim target As String = Path.Combine(dir, "o.bin")
            File.WriteAllText(target, "keep")
            Assert.False(CommandFiles.TryWriteOut(target, Encoding.ASCII.GetBytes("new"), False))
            Assert.Equal("keep", File.ReadAllText(target))
            Assert.True(CommandFiles.TryWriteOut(target, Encoding.ASCII.GetBytes("new"), True))
            Assert.Equal("new", File.ReadAllText(target))
        Finally
            Directory.Delete(dir, True)
        End Try
    End Sub

    <Fact>
    Public Sub An_out_file_never_creates_a_missing_folder()
        ' CAPTURE-OUTPUT 0.8 section 5: a caller-named path is used exactly as given and its folder is never created.
        Dim dir As String = ScratchFolder()
        Try
            Dim missing As String = Path.Combine(dir, "not-there")
            Dim target As String = Path.Combine(missing, "o.png")
            Assert.Throws(Of DirectoryNotFoundException)(Sub() CommandFiles.TryWriteOut(target, Encoding.ASCII.GetBytes("new"), True))
            Assert.False(Directory.Exists(missing), "the out folder was created")
            Assert.Empty(Directory.GetFileSystemEntries(dir))
            ' The reply and --result files keep their own rule: those folders are the product's and are created.
            Dim result As String = Path.Combine(dir, "made", "r.json")
            CommandFiles.WriteResult(result, DirectCast(Nothing, AppJsonValue))
            Assert.True(File.Exists(result))
        Finally
            Directory.Delete(dir, True)
        End Try
        ' The receiver refuses before it captures anything, with the named reason, and has a catch for the late race.
        Dim drive As String = SourceText("src", "Main_Form.AppCommandsDrive.vb")
        Assert.Contains("Not Directory.Exists(outFolder)", drive)
        Assert.Contains("Catch ex As DirectoryNotFoundException", drive)
    End Sub

    <Fact>
    Public Sub A_secret_file_is_read_without_its_line_end_and_bounded()
        Dim dir As String = ScratchFolder()
        Try
            Dim target As String = Path.Combine(dir, "s.txt")
            File.WriteAllText(target, "p@ss wörd" & vbCrLf, New UTF8Encoding(False))
            Dim secret As String = Nothing
            Assert.True(CommandFiles.TryReadSecret(target, secret))
            Assert.Equal("p@ss wörd", secret)
            File.WriteAllText(target, New String("x"c, CommandBounds.MaxSecretBytes + 1))
            Assert.False(CommandFiles.TryReadSecret(target, secret))
            Assert.False(CommandFiles.TryReadSecret(Path.Combine(dir, "missing.txt"), secret))
        Finally
            Directory.Delete(dir, True)
        End Try
    End Sub

    ' --- rule 16: the log names the verb, never a value ----------------------------------------------

    <Fact>
    Public Sub The_log_line_keeps_option_names_and_drops_every_value()
        Dim r As AppCommandRequest = Req("status", args:={"--result", "C:\Users\secret-name\r.json", "--secret-file=C:\keys\k.txt", "--json"})
        r.Extra = AppCommandsProtocol.CreateRequestExtra(99, False)
        Dim line As String = AppCommandsProtocol.DescribeForLog(r, AppCommandsProtocol.DoneResponse(r.RequestId, "ok"))
        Assert.Contains("App command: status", line)
        Assert.Contains("origin=cli", line)
        Assert.Contains("caller=99", line)
        Assert.Contains("outcome=done", line)
        Assert.Contains("--result", line)
        Assert.Contains("--secret-file", line)
        Assert.DoesNotContain("secret-name", line)
        Assert.DoesNotContain("keys", line)
        Assert.Contains("values=2 redacted", line)
    End Sub

    ' --- ticket L0317: open, phone-code receive, stream-catalog build / check ----------------------------

    <Fact>
    Public Sub Open_takes_one_target_and_the_switch_on_either_side()
        Dim plain As AppParsedCommand = ParseOk("open", "D:\Photos\2026")
        Assert.Equal("open", plain.Command.Name)
        Assert.Equal("D:\Photos\2026", plain.Values.Single())
        Assert.False(plain.Flag("no-back"))
        Assert.True(ParseOk("open", "D:\Photos\2026", "--no-back").Flag("no-back"))
        Dim before As AppParsedCommand = ParseOk("open", "--no-back", "D:\Photos\2026")
        Assert.True(before.Flag("no-back"))
        Assert.Equal("D:\Photos\2026", before.Values.Single())
        Assert.Equal("open", ParseOk("OPEN", "x.jpg").Command.Name)
        Assert.Equal("\\nas\media\clip.mp4", ParseOk("open", "\\nas\media\clip.mp4").Values.Single())
        Assert.Equal("smb://nas/media", ParseOk("open", "smb://nas/media").Values.Single())
    End Sub

    <Fact>
    Public Sub Open_without_a_target_or_with_two_is_exit_10()
        Dim missing As AppCommandRefusal = Parse("open")
        Assert.Equal(AppCommandsProtocol.DetailMissingArgument, AppCommandsProtocol.MapParseDetail(missing))
        Assert.Equal("target", AppCommandsProtocol.NormalizeOffendingWord(missing))
        Assert.Equal(AppExitCode.Usage, AppCommandsProtocol.FmsReasonTable.Resolve(missing.Reason).ExitCode)
        Assert.Equal(AppCommandsProtocol.DetailExtraValue, AppCommandsProtocol.MapParseDetail(Parse("open", "a.jpg", "b.jpg")))
        Assert.Equal(AppCommandsProtocol.DetailUnknownOption, AppCommandsProtocol.MapParseDetail(Parse("open", "a.jpg", "--frob")))
    End Sub

    <Fact>
    Public Sub Open_takes_the_target_or_target_file_and_never_both()
        ' APP-COMMANDS 0.2 items H.2 and R.4.
        Dim fromFile As AppParsedCommand = ParseOk("open", "--target-file", "C:\temp\address.txt")
        Assert.Empty(fromFile.Values)
        Assert.Equal("C:\temp\address.txt", fromFile.Value("target-file"))
        Dim both As AppCommandRefusal = Parse("open", "smb://nas/media", "--target-file", "C:\temp\address.txt")
        Assert.Equal(AppCommandsProtocol.DetailExtraValue, AppCommandsProtocol.MapParseDetail(both))
        Assert.Equal(AppExitCode.Usage, AppCommandsProtocol.FmsReasonTable.Resolve(both.Reason).ExitCode)
    End Sub

    <Fact>
    Public Sub Open_keeps_repeated_selected_files_in_order_and_resolves_the_requested_start()
        Dim parsed As AppParsedCommand = ParseOk("open", "--file", "a.jpg", "--file", "sub\b.jpg", "--start-file", "sub\b.jpg")
        Dim resolved As String() = Nothing
        Dim startIndex As Integer
        Assert.True(OpenTargets.TryResolveExplicitFiles("C:\work", New List(Of String)(parsed.Options("file")), parsed.Value("start-file"), resolved, startIndex))
        Assert.Equal(New String() {"C:\work\a.jpg", "C:\work\sub\b.jpg"}, resolved)
        Assert.Equal(1, startIndex)

        Dim mismatch As AppParsedCommand = ParseOk("open", "--file", "a.jpg", "--start-file", "b.jpg")
        Assert.False(OpenTargets.TryResolveExplicitFiles("C:\work", New List(Of String)(mismatch.Options("file")), mismatch.Value("start-file"), resolved, startIndex))
        Assert.Null(resolved)
        Assert.Equal(-1, startIndex)

        ' Cross-folder list defaults to index 0 when start-file is omitted, and rejects blank start-file or non-path entries.
        Assert.True(OpenTargets.TryResolveExplicitFiles("C:\work", New String() {"C:\dir1\a.jpg", "D:\dir2\b.jpg", "C:\dir1\c.jpg"}, Nothing, resolved, startIndex))
        Assert.Equal(New String() {"C:\dir1\a.jpg", "D:\dir2\b.jpg", "C:\dir1\c.jpg"}, resolved)
        Assert.Equal(0, startIndex)
        Assert.False(OpenTargets.TryResolveExplicitFiles("C:\work", New String() {"a.jpg"}, "   ", resolved, startIndex))
        Assert.False(OpenTargets.TryResolveExplicitFiles("C:\work", New String() {"::fms-phone-code::abc"}, Nothing, resolved, startIndex))
        Assert.False(OpenTargets.TryResolveExplicitFiles("C:\work", New String() {"sftp://nas/a.jpg"}, Nothing, resolved, startIndex))
        Assert.False(OpenTargets.TryResolveExplicitFiles("C:\work", New String() {"share.fmscfg"}, Nothing, resolved, startIndex))
    End Sub

    <Fact>
    Public Sub Open_refuses_mixing_an_explicit_file_list_with_a_single_target()
        Dim mixed As AppCommandRefusal = Parse("open", "a.jpg", "--file", "b.jpg")
        Assert.Equal(AppCommandsProtocol.DetailExtraValue, AppCommandsProtocol.MapParseDetail(mixed))
        Assert.Equal(AppExitCode.Usage, AppCommandsProtocol.FmsReasonTable.Resolve(mixed.Reason).ExitCode)
        Dim targetFileAndList As AppCommandRefusal = Parse("open", "--target-file", "target.txt", "--file", "b.jpg")
        Assert.Equal(AppCommandsProtocol.DetailExtraValue, AppCommandsProtocol.MapParseDetail(targetFileAndList))
    End Sub

    <Fact>
    Public Sub The_manifest_marks_the_open_target_sensitive_and_names_the_oneOf_group()
        Dim open As AppManifestCommand = Manifest().Find("open")
        Dim wrapper As New AppCommandManifest With {.Commands = New List(Of AppManifestCommand) From {open}}
        Dim json As String = AppCommandsProtocol.ToJsonLine(wrapper.ToJsonValue(AppManifestWriteOptions.Default).Find("commands").Items(0))
        Assert.Contains("""sensitive"":true", json)
        Assert.Contains("""oneOf"":[[""target"",""target-file"",""file""]]", json)
        Assert.Contains("--target-file", open.Synopsis)
        Assert.Contains("--file", open.Synopsis)
    End Sub

    <Fact>
    Public Sub A_target_read_from_a_file_takes_the_place_of_the_option_and_never_reaches_the_log()
        Dim original As AppParsedCommand = ParseOk("open", "--target-file", "C:\temp\address.txt", "--no-back")
        Dim inlined As AppParsedCommand = AppCommandsProtocol.InlineFileValue(original, "target-file", "smb://user:secret@nas/media")
        Assert.NotSame(original, inlined)
        Assert.True(original.Options.ContainsKey("target-file"))
        Assert.Empty(original.Values)
        Assert.Equal(New String() {"--target-file", "C:\temp\address.txt", "--no-back"}, original.ArgumentsAfterVerb.ToArray())
        Assert.False(inlined.Options.ContainsKey("target-file"))
        Assert.Equal("smb://user:secret@nas/media", inlined.Values.Single())
        Assert.Equal(New String() {"--no-back", "--", "smb://user:secret@nas/media"}, inlined.ArgumentsAfterVerb.ToArray())
        ' The first instance parses the rewritten request to the same command.
        Dim lineArgs As New List(Of String) From {"open"}
        lineArgs.AddRange(inlined.ArgumentsAfterVerb)
        Dim againResult As AppCommandParseResult = AppCommandParser.Parse(Manifest(), lineArgs.ToArray(), AppCommandsProtocol.FmsParseOptions)
        Assert.True(againResult.IsParsed)
        Assert.Equal("smb://user:secret@nas/media", againResult.Parsed.Values.Single())
        Assert.True(againResult.Parsed.Flag("no-back"))
        Dim line As String = AppCommandsProtocol.DescribeForLog(Req("open", args:=inlined.ArgumentsAfterVerb.ToArray()),
                                                                AppCommandsProtocol.DoneResponse(Guid.NewGuid().ToString("D"), "done"))
        Assert.DoesNotContain("secret", line)
        Assert.DoesNotContain("nas", line)
    End Sub

    <Fact>
    Public Sub The_inline_form_of_target_file_is_removed_too()
        Dim original As AppParsedCommand = ParseOk("open", "--target-file=C:\temp\address.txt")
        Dim inlined As AppParsedCommand = AppCommandsProtocol.InlineFileValue(original, "target-file", "D:\Photos")
        Assert.NotSame(original, inlined)
        Assert.True(original.Options.ContainsKey("target-file"))
        Assert.Equal(New String() {"--target-file=C:\temp\address.txt"}, original.ArgumentsAfterVerb.ToArray())
        Assert.Equal(New String() {"--", "D:\Photos"}, inlined.ArgumentsAfterVerb.ToArray())
        Assert.False(inlined.Options.ContainsKey("target-file"))
    End Sub

    <Fact>
    Public Sub The_first_instance_answers_a_request_that_still_carries_target_file_as_a_bad_argument()
        ' The sender reads the file; a request that arrives with the option and no target has none (source check).
        Dim receiver As String = SourceText("src", "Main_Form.AppCommands.vb")
        Assert.Contains("If(parsed.Values.Count > 0, parsed.Values(0), String.Empty)", receiver)
        Dim client As String = SourceText("src", "AppCommands", "ViewerCommandClient.vb")
        Assert.Contains("parsed = AppCommandsProtocol.InlineFileValue(parsed, ""target-file""", client)
    End Sub

    <Fact>
    Public Sub The_old_spellings_of_open_are_not_commands_and_read_the_same()
        Assert.False(ViewerCommandTable.IsCommandLine({"C:\a\b.jpg"}))
        Assert.False(ViewerCommandTable.IsCommandLine({"-NoBack", "C:\a\b.jpg"}))
        Assert.False(ViewerCommandTable.IsCommandLine({"C:\a\b.jpg", "-NoBack"}))
        Assert.False(ViewerCommandTable.IsCommandLine({"-noback"}))
        Assert.Equal({"<path>", "-NoBack <path>", "<path> -NoBack"}, Manifest().Find("open").Aliases.Select(Function(a) a.Spelling).ToArray())
        Dim noBack As Boolean
        Assert.Equal("C:\a b\c.jpg", OpenTargets.SplitLegacyArgument("-NoBack C:\a b\c.jpg", noBack))
        Assert.True(noBack)
        Assert.Equal("C:\a b\c.jpg", OpenTargets.SplitLegacyArgument("C:\a b\c.jpg -noback", noBack))
        Assert.True(noBack)
        Assert.Equal("C:\a b\c.jpg", OpenTargets.SplitLegacyArgument("C:\a b\c.jpg", noBack))
        Assert.False(noBack)
        ' What the verb hands the one entry is exactly what a bare launch of the same spelling handed it.
        Assert.Equal("C:\a b\c.jpg", OpenTargets.ToLegacyArgument("C:\a b\c.jpg", False))
        Assert.Equal("C:\a b\c.jpg -NoBack", OpenTargets.ToLegacyArgument("C:\a b\c.jpg", True))
        Assert.Equal("C:\a b\c.jpg", OpenTargets.SplitLegacyArgument(OpenTargets.ToLegacyArgument("C:\a b\c.jpg", True), noBack))
        Assert.True(noBack)
    End Sub

    <Fact>
    Public Sub An_open_target_is_told_apart_before_the_disk_is_touched()
        Assert.Equal(OpenTargetClass.Internal, OpenTargets.Classify("::fms-phone-code::abc"))
        Assert.Equal(OpenTargetClass.Internal, OpenTargets.Classify("::fms-show-window::"))
        Assert.Equal(OpenTargetClass.Address, OpenTargets.Classify("sftp://u@host:22/p"))
        Assert.Equal(OpenTargetClass.Address, OpenTargets.Classify("gd://account/folder"))
        Assert.Equal(OpenTargetClass.Address, OpenTargets.Classify("https://host/a.mp4"))
        Assert.Equal(OpenTargetClass.Document, OpenTargets.Classify("D:\x\a.fmscfg"))
        Assert.Equal(OpenTargetClass.Document, OpenTargets.Classify("a.FMSEXCH"))
        Assert.Equal(OpenTargetClass.Document, OpenTargets.Classify("D:\x\live.fmsbcast"))
        Assert.Equal(OpenTargetClass.Path, OpenTargets.Classify("D:\x\a.jpg"))
        Assert.Equal(OpenTargetClass.Path, OpenTargets.Classify("C:\folder"))
        Assert.Equal(OpenTargetClass.Path, OpenTargets.Classify("C://folder"))
        Assert.Equal(OpenTargetClass.Path, OpenTargets.Classify("\\nas\share\x.png"))
        Assert.Equal(OpenTargetClass.Empty, OpenTargets.Classify(""))
        Assert.Equal(OpenTargetClass.Empty, OpenTargets.Classify("   "))
    End Sub

    <Fact>
    Public Sub A_relative_open_target_is_the_callers_not_the_viewers()
        Assert.Equal("C:\work\pics\a.jpg", OpenTargets.ResolveAgainst("C:\work", "pics\a.jpg"))
        Assert.Equal("D:\x\a.jpg", OpenTargets.ResolveAgainst("C:\work", "D:\x\a.jpg"))
        Assert.Equal("sftp://u@h/p", OpenTargets.ResolveAgainst("C:\work", "sftp://u@h/p"))
        Assert.Null(OpenTargets.ResolveAgainst("C:\work", ""))
        Assert.Null(OpenTargets.ResolveAgainst("C:\work", "   "))
    End Sub

    <Fact>
    Public Sub Open_target_validation_rejects_oversized_and_invalid_paths_and_accepts_valid_shapes()
        ' Oversized single segment (including 20,000-char repro from FMSWIN-1240) and invalid Windows path characters.
        Assert.Null(OpenTargets.ResolveAgainst("C:\work", New String("x"c, 20000)))
        Assert.Null(OpenTargets.ResolveAgainst("C:\work", New String("x"c, OpenTargets.MaxPathSegmentChars + 1)))
        For Each bad As String In {"bad<name>.png", "bad>name.png", "bad|name.png", "bad?name.png",
                                   "bad*name.png", "bad""name.png", "dir\a:b.png", "bad" & ControlChars.Tab & "name.png"}
            Assert.Null(OpenTargets.ResolveAgainst("C:\work", bad))
        Next
        Dim tooLongPath As String = "C:\" & String.Join("\", Enumerable.Repeat(New String("a"c, 100), 330)) & "\file.png"
        Assert.True(tooLongPath.Length > OpenTargets.MaxPathChars)
        Assert.Null(OpenTargets.ResolveAgainst("C:\work", tooLongPath))

        Dim resolved As String() = Nothing
        Dim startIndex As Integer
        Assert.False(OpenTargets.TryResolveExplicitFiles("C:\work", New String() {New String("x"c, 20000)}, Nothing, resolved, startIndex))

        ' Boundary valid segment, UNC, extended-length prefixes, and URIs carrying query/colon characters.
        Assert.Equal("C:\work\" & New String("x"c, OpenTargets.MaxPathSegmentChars),
                     OpenTargets.ResolveAgainst("C:\work", New String("x"c, OpenTargets.MaxPathSegmentChars)))
        Assert.Equal("\\nas\share\a.png", OpenTargets.ResolveAgainst("C:\work", "\\nas\share\a.png"))
        Assert.Equal("\\?\C:\a\b.png", OpenTargets.ResolveAgainst("C:\work", "\\?\C:\a\b.png"))
        Assert.Equal("\\?\UNC\nas\share\a.png", OpenTargets.ResolveAgainst("C:\work", "\\?\UNC\nas\share\a.png"))
        Assert.Equal("sftp://user:pass@nas:22/dir?k=v", OpenTargets.ResolveAgainst("C:\work", "sftp://user:pass@nas:22/dir?k=v"))
        Assert.Equal("https://host/a.mp4?x=1", OpenTargets.ResolveAgainst("C:\work", "https://host/a.mp4?x=1"))
#If Not NETFRAMEWORK Then
        Dim longValid As String = "C:\" & String.Join("\", Enumerable.Repeat(New String("a"c, 100), 4)) & "\file.png"
        Assert.True(longValid.Length > 260)
        Assert.Equal(longValid, OpenTargets.ResolveAgainst("C:\work", longValid))
#End If
    End Sub

    <Fact>
    Public Sub Invalid_probe_and_oversized_payload_map_to_usage_exit_10()
        Dim receiver As String = SourceText("src", "Main_Form.AppCommands.vb")
        Assert.Contains("ElseIf probe IsNot Nothing AndAlso probe.Invalid Then", receiver)
        Assert.Contains("AppCommandReason.BadArgument", receiver)
        Dim client As String = SourceText("src", "AppCommands", "ViewerCommandClient.vb")
        Assert.Contains("If(refusal = PayloadRefusal.TooLarge, Delivery.TooLarge, Delivery.NoAnswer)", client)
        Assert.Contains("Case Delivery.TooLarge", client)
        Assert.Contains("AppCommandReason.TooLarge", client)
    End Sub

    <Fact>
    Public Sub Open_is_safe_starts_the_viewer_and_is_never_gated()
        Dim m As AppCommandManifest = Manifest()
        Dim spec As AppManifestCommand = m.Find("open")
        Assert.Equal(AppCommandRisk.Safe, spec.Risk)
        Assert.Equal(AppColdStart.Start, spec.ColdStart)
        Assert.True(spec.Idempotent)
        Assert.True(AppCommandsProtocol.IsAdmittedByRisk(spec, False, False))
        Dim d As AppDispatchDecision = Decide(Req("open", args:={"C:\x"}), m, False, False, False)
        Assert.True(d.IsAllowed)
        Assert.Equal("C:\x", d.Parsed.Values.Single())
        Dim busy As AppDispatchDecision = Decide(Req("open", args:={"C:\x"}), m, False, True, False)
        Assert.Equal(AppCommandReason.Busy, busy.Refusal.Reason)
    End Sub

    <Fact>
    Public Sub Settings_open_takes_a_page_and_an_optional_row()
        ' FMSWIN-0393 30-B2: the deep link of the Settings window, new in 1.4; it starts the viewer and is never gated.
        Dim parsed As AppParsedCommand = ParseOk("settings", "open", "ocr", "--row", "engine")
        Assert.Equal("settings open", parsed.Command.Name)
        Assert.Equal("ocr", parsed.Values.Single())
        Assert.Equal("engine", parsed.Value("row"))
        Assert.False(ParseOk("settings", "open", "general").Has("row"))
        Assert.Equal(AppCommandsProtocol.DetailMissingArgument, AppCommandsProtocol.MapParseDetail(Parse("settings", "open")))
        Assert.Equal(AppCommandReason.UnknownVerb, Parse("settings").Reason)
        Dim spec As AppManifestCommand = parsed.Command
        Assert.Equal(AppCommandRisk.Safe, spec.Risk)
        Assert.Equal(AppColdStart.Start, spec.ColdStart)
        Assert.Equal("1.4", spec.Since)
        Assert.True(spec.Idempotent)
        Assert.Null(spec.Remote)
        Assert.NotNull(spec.FindOption("json"))
        Assert.Equal({"node"}, spec.Returns.Select(Function(r) r.Name).ToArray())
        Assert.True(AppCommandsProtocol.IsAdmittedByRisk(spec, False, False))
        Dim m As AppCommandManifest = Manifest()
        Dim d As AppDispatchDecision = Decide(Req("settings open", args:={"ocr"}), m, False, False, False)
        Assert.True(d.IsAllowed)
        Dim busy As AppDispatchDecision = Decide(Req("settings open", args:={"ocr"}), m, False, True, False)
        Assert.Equal(AppCommandReason.Busy, busy.Refusal.Reason)
    End Sub

    <Fact>
    Public Sub Phone_code_receive_reads_a_file_and_is_gated_only_from_a_command_line()
        Dim parsed As AppParsedCommand = ParseOk("phone-code", "receive", "--secret-file", "C:\t\code.txt")
        Assert.Equal("phone-code receive", parsed.Command.Name)
        Assert.Equal("C:\t\code.txt", parsed.Value("secret-file"))
        Assert.Equal(AppCommandsProtocol.DetailMissingArgument, AppCommandsProtocol.MapParseDetail(Parse("phone-code", "receive")))
        Assert.Equal("--secret-file", AppCommandsProtocol.NormalizeOffendingWord(Parse("phone-code", "receive")))
        Assert.Equal(AppCommandReason.UnknownVerb, Parse("phone-code").Reason)
        Dim spec As AppManifestCommand = parsed.Command
        Assert.Equal(AppCommandRisk.WritesUserData, spec.Risk)
        Assert.Equal(AppColdStart.Start, spec.ColdStart)
        Assert.False(spec.Idempotent)
        Assert.Equal({"::fms-phone-code::", "::fms-phone-code-file::"}, spec.Aliases.Select(Function(a) a.Spelling).ToArray())
        Dim m As AppCommandManifest = Manifest()
        Dim cli As AppDispatchDecision = Decide(Req("phone-code receive", args:={"--secret-file", "C:\t\c.txt"}), m, False, False, False)
        Assert.Equal(AppCommandReason.SwitchOff, cli.Refusal.Reason)
        Assert.Equal(AppExitCode.Permission, AppCommandsProtocol.FmsReasonTable.Resolve(cli.Refusal.Reason).ExitCode)
        ' The Share Manager's relay uses the shipped window-message spellings, never a claimed origin: a line that says
        ' "sibling" is held like any other, and the setting on admits a command line.
        Assert.Equal(AppCommandReason.SwitchOff, Decide(Req("phone-code receive", "sibling", args:={"--secret-file", "C:\t\c.txt"}),
                                                        m, False, False, False).Refusal.Reason)
        Assert.True(Decide(Req("phone-code receive", args:={"--secret-file", "C:\t\c.txt"}),
                           m, True, False, False).IsAllowed)
        ' The path of a code file is a value: the log keeps the option name and drops it.
        Dim line As String = AppCommandsProtocol.DescribeForLog(Req("phone-code receive", args:={"--secret-file", "C:\private\code.txt"}),
                                                                AppCommandsProtocol.DoneResponse("x", "ok"))
        Assert.Contains("--secret-file", line)
        Assert.DoesNotContain("private", line)
    End Sub

    <Fact>
    Public Sub Stream_catalog_build_and_check_parse_with_their_options()
        Dim build As AppParsedCommand = ParseOk("stream-catalog", "build", "D:\lists", "--out", "D:\z.zip", "--overwrite", "--force")
        Assert.Equal("stream-catalog build", build.Command.Name)
        Assert.Equal("D:\lists", build.Values.Single())
        Assert.Equal("D:\z.zip", build.Value("out"))
        Assert.True(build.Flag("overwrite"))
        Assert.True(build.Flag("force"))
        Dim bare As AppParsedCommand = ParseOk("stream-catalog", "build", "a.m3u")
        Assert.False(bare.Flag("overwrite"))
        Assert.False(bare.Flag("force"))
        Assert.Null(bare.Value("out"))
        Dim check As AppParsedCommand = ParseOk("STREAM-CATALOG", "Check", "D:\z.zip")
        Assert.Equal("stream-catalog check", check.Command.Name)
        Assert.Equal("D:\z.zip", check.Values.Single())
        Assert.Equal(AppCommandsProtocol.DetailMissingArgument, AppCommandsProtocol.MapParseDetail(Parse("stream-catalog", "build")))
        Assert.Equal(AppCommandsProtocol.DetailMissingArgument, AppCommandsProtocol.MapParseDetail(Parse("stream-catalog", "check")))
        Assert.Equal(AppCommandReason.UnknownVerb, Parse("stream-catalog").Reason)
        Assert.Equal(AppCommandReason.UnknownVerb, Parse("stream-catalog", "frob", "x").Reason)
        Assert.Equal(AppCommandsProtocol.DetailExtraValue, AppCommandsProtocol.MapParseDetail(Parse("stream-catalog", "build", "a.m3u", "b.m3u")))
        Assert.Equal(AppCommandsProtocol.DetailUnknownOption, AppCommandsProtocol.MapParseDetail(Parse("stream-catalog", "check", "z.zip", "--out", "x")))
    End Sub

    <Fact>
    Public Sub Stream_catalog_verbs_are_never_forwarded_developer_writers()
        ' APP-COMMANDS 0.3 items C, D and Z: the calling program does them itself, so the setting does not hold them.
        Dim m As AppCommandManifest = Manifest()
        For Each name As String In {"stream-catalog build", "stream-catalog check"}
            Dim spec As AppManifestCommand = m.Find(name)
            Assert.Equal(AppColdStart.Oneshot, spec.ColdStart)
            Assert.Equal(AppCommandRisk.WritesUserData, spec.Risk)
            Assert.True(spec.IsNeverForwarded)
            Assert.True(spec.IsForDeveloper)
            Assert.True(AppCommandsProtocol.IsAdmittedByRisk(spec, False, False))
            Assert.DoesNotContain(spec.ExitCodes, Function(e) e.Code = AppExitCode.Permission)
            Assert.Contains("-report.txt", spec.Summary)
            Assert.Equal(6, spec.Aliases.Count)
        Next
        Assert.Equal(ViewerCommandTable.StreamCatalogBuildSpellings, m.Find("stream-catalog build").Aliases.Select(Function(a) a.Spelling).ToArray())
        Assert.Equal(ViewerCommandTable.StreamCatalogCheckSpellings, m.Find("stream-catalog check").Aliases.Select(Function(a) a.Spelling).ToArray())
    End Sub

    <Fact>
    Public Sub C16_a_developer_verb_is_listed_on_request_documented_apart_and_always_in_json()
        Dim m As AppCommandManifest = Manifest()
        Assert.DoesNotContain("stream-catalog", AppCommandsProtocol.ToReadableList(m))
        Assert.Contains("stream-catalog build", AppCommandsProtocol.ToReadableList(m, includeDeveloper:=True))
        Assert.Contains("stream-catalog build", m.ToJson(AppManifestWriteOptions.Default))
        Dim checkWrapper As New AppCommandManifest With {.Commands = New List(Of AppManifestCommand) From {m.Find("stream-catalog check")}}
        Assert.Contains("""audience"":""developer""", AppCommandsProtocol.ToJsonLine(checkWrapper.ToJsonValue(AppManifestWriteOptions.Default).Find("commands").Items(0)))
        Dim openWrapper As New AppCommandManifest With {.Commands = New List(Of AppManifestCommand) From {m.Find("open")}}
        Assert.DoesNotContain("""audience""", AppCommandsProtocol.ToJsonLine(openWrapper.ToJsonValue(AppManifestWriteOptions.Default).Find("commands").Items(0)))
        Assert.NotNull(m.Find("commands").FindOption("developer"))

        Dim document As String = ViewerCommandTable.ToMarkdown()
        Dim developerAt As Integer = document.IndexOf("## Developer commands", StringComparison.Ordinal)
        Assert.True(developerAt > 0, "the developer verbs need their own section")
        Assert.DoesNotContain("stream-catalog build", document.Substring(0, developerAt))
        Assert.Contains("### stream-catalog build", document.Substring(developerAt))
    End Sub

    <Fact>
    Public Sub C20_a_request_taken_after_the_delivery_bound_is_not_run()
        ' Item Y.1: the issue time travels with the request; a request without one is an older sender's and runs.
        Dim request As AppCommandRequest = Req("status")
        request.Extra = AppCommandsProtocol.CreateRequestExtra(0, False, 50000L)
        Assert.False(AppCommandsProtocol.IsPastDelivery(request, 50000L + CommandBounds.DeliveryMs))
        Assert.True(AppCommandsProtocol.IsPastDelivery(request, 50001L + CommandBounds.DeliveryMs))
        Dim read As AppCommandRequest = Nothing
        Assert.True(AppCommandsProtocol.TryReadRequest(AppCommandsProtocol.WriteRequestLine(request), read))
        Assert.Equal(50000L, AppCommandsProtocol.GetIssuedAtMs(read))
        Assert.False(AppCommandsProtocol.IsPastDelivery(Req("status"), Long.MaxValue))
        Assert.NotEqual(0, CommandBounds.LateAnswer)
        Assert.NotEqual(1, CommandBounds.LateAnswer)

        ' Both receivers ask before they take the request, and both senders stamp it and read the answer as none.
        For Each receiver As String() In {New String() {"src", "Main_Form.AppCommands.vb"},
                                          New String() {"src", "FastMediaSorterCompanion", "TrayContext.vb"}}
            Dim source As String = SourceText(receiver)
            Assert.Contains("IsPastDelivery(request", source)
            Assert.Contains("CommandBounds.LateAnswer", source)
        Next
        Dim viewerSender As String = SourceText("src", "AppCommands", "ViewerCommandClient.vb")
        Assert.Contains("AppCommandsProtocol.MonotonicMs()", viewerSender)
        Assert.Contains("AppCommandsProtocol.CreateRequestExtra(", viewerSender)
        Assert.Contains("If answer = CommandBounds.LateAnswer Then Return Delivery.NoAnswer", viewerSender)
        Dim managerSender As String = SourceText("src", "FastMediaSorterCompanion", "ShareManagerCommandClient.vb")
        Assert.Contains("AppCommandsProtocol.MonotonicMs()", managerSender)
        Assert.Contains("AppCommandsProtocol.CreateRequestExtra(", managerSender)
        Assert.Contains("If answer = CommandBounds.LateAnswer Then Return Delivery.NoAnswer", managerSender)
    End Sub

    <Fact>
    Public Sub A_verb_that_returns_data_offers_json_and_result()
        Dim m As AppCommandManifest = Manifest()
        For Each name As String In {"open", "stream-catalog build", "stream-catalog check",
                                    "file current", "file next", "file previous", "file first", "file last", "file goto",
                                    "slideshow start", "screenshot window", "page status", "page open"}
            Assert.NotNull(m.Find(name).FindOption("json"))
            Assert.NotNull(m.Find(name).FindOption("result"))
            Assert.True(m.Find(name).Returns.Count > 0, name)
        Next
        Assert.Equal(0, m.Find("phone-code receive").Returns.Count)
        Assert.Equal(0, m.Find("slideshow stop").Returns.Count)
    End Sub

    <Fact>
    Public Sub Every_exit_code_a_verb_lists_is_in_the_table_of_rule_11_once()
        For Each spec As AppManifestCommand In Manifest().Commands
            Dim seen As New HashSet(Of Integer)()
            For Each e As AppManifestExitCode In spec.ExitCodes
                Assert.True(AppExitCode.IsKnown(e.Code), spec.Name & " lists " & e.Code)
                Assert.True(seen.Add(e.Code), spec.Name & " lists " & e.Code & " twice")
            Next
            Assert.True(seen.Contains(AppExitCode.Done), spec.Name & " has no success code")
        Next
    End Sub

    ' --- L0318: the nine drive-and-observe verbs ---------------------------------------------------------

    Private Shared ReadOnly DriveVerbs As String() = {"file current", "file next", "file previous", "file first", "file last", "file goto",
                                                      "slideshow start", "slideshow stop", "screenshot window"}

    Private Shared Function SourceText(ParamArray relative As String()) As String
        Dim parts As New List(Of String)({RepoRoot()})
        parts.AddRange(relative)
        Return Normalized(Path.Combine(parts.ToArray()))
    End Function

    <Fact>
    Public Sub The_nine_drive_verbs_are_new_in_1_1_and_refuse_a_cold_start()
        Dim m As AppCommandManifest = Manifest()
        ' 1.2 made the first-slice verbs remote (FMSWIN-0373 P6), 1.3 added `commands --developer` (FMSWIN-0421),
        ' 1.4 added `settings open` (FMSWIN-0393 30-B2), 1.5 added the 15 `device *` verbs (FMSWIN-0625) and
        ' 1.6 marked the viewer's own window verbs remote (FMSWIN-0630), 1.7 the cold-start alias marks (FMSWIN-0720),
        ' 1.8 added exchange verbs (FMSWIN-0726), 1.9 added `page status` and `page open` (FMSWIN-0766),
        ' and 1.10 added `commands --lang` (FMSWIN-0776), 1.11 added `show --page external-control` (FMSWIN-0778),
        ' and 1.12 added the five headless `picture *` verbs (FMSWIN-0802),
        ' and 1.13 added REMOTE-CONTROL 0.23 rule 29 fields to `exchange status` (FMSWIN-0805);
        ' 1.14 adds local viewer `exchange sign-in`/`sign-out` and `setup` verbs (FMSWIN-0876);
        ' 1.15 adds local viewer `sort destinations`, `sort set` and `sort history` (FMSWIN-1233);
        ' 1.16 adds optional `--code` to `exchange sign-in` (FMSWIN-1272);
        ' 1.17 adds personal-mode CLI verbs and APP-COMMANDS 0.15 `untrusted-cert` / `--secret-stdin` (FMSWIN-1320);
        ' 1.18 adds `elevated` in `setup grant` and `setup status` (FMSWIN-1379);
        ' 1.19 adds `product` to `setup status` device rows (FMSWIN-1386);
        ' 1.20 adds local viewer `exchange open-files` (FMSWIN-1452);
        ' the drive verbs still say they are new in 1.1.
        Assert.Equal("1.21", ViewerCommandTable.CliVersion)
        For Each name As String In DriveVerbs
            Dim spec As AppManifestCommand = m.Find(name)
            Assert.NotNull(spec)
            Assert.Equal("1.1", spec.Since)
            Assert.Equal(AppColdStart.Refuse, spec.ColdStart)
            Assert.Equal(AppCommandWait.Done, spec.Wait)
            Assert.False(spec.Interactive)
        Next
        ' The bounds of the draft: 2 s for the answer that reads, 5 s for a move, 10 s for a picture.
        Assert.Equal(2000, m.Find("file current").EffectiveTimeoutMs)
        Assert.Equal(5000, m.Find("file next").EffectiveTimeoutMs)
        Assert.Equal(5000, m.Find("slideshow start").EffectiveTimeoutMs)
        Assert.Equal(10000, m.Find("screenshot window").EffectiveTimeoutMs)
    End Sub

    <Fact>
    Public Sub Only_file_current_and_screenshot_window_are_held_by_the_setting()
        Dim m As AppCommandManifest = Manifest()
        For Each name As String In DriveVerbs
            Dim restricted As Boolean = name = "file current" OrElse name = "screenshot window"
            Assert.Equal(If(restricted, AppCommandRisk.ReadsUserData, AppCommandRisk.Safe), m.Find(name).Risk)
            Dim args As String() = If(name = "file goto", {"--number", "3"}, If(name = "screenshot window", {"--out", "C:\t\w.png"}, New String() {}))
            Dim verb As String = name
            Dim off As AppDispatchDecision = Decide(Req(verb, args:=args), m, False, False, False)
            If restricted Then
                Assert.Equal(AppCommandReason.SwitchOff, off.Refusal.Reason)
                Assert.Equal(AppExitCode.Permission, AppCommandsProtocol.FmsReasonTable.Resolve(off.Refusal.Reason).ExitCode)
                Assert.True(Decide(Req(verb, args:=args), m, True, False, False).IsAllowed)
            Else
                Assert.True(off.IsAllowed)
            End If
        Next
    End Sub

    <Fact>
    Public Sub The_drive_verbs_parse_with_their_options_and_refuse_a_bad_one_as_exit_10()
        Assert.Equal("file current", ParseOk("file", "current").Command.Name)
        Assert.Equal("40", ParseOk("file", "goto", "--number", "40").Value("number"))
        Assert.Equal(AppCommandsProtocol.DetailMissingArgument, AppCommandsProtocol.MapParseDetail(Parse("file", "goto")))
        Assert.Equal("--number", AppCommandsProtocol.NormalizeOffendingWord(Parse("file", "goto")))
        Assert.Equal(AppCommandsProtocol.DetailBadValue, AppCommandsProtocol.MapParseDetail(Parse("file", "goto", "--number", "forty")))
        Assert.Equal(AppCommandsProtocol.DetailUnknownOption, AppCommandsProtocol.MapParseDetail(Parse("file", "next", "--number", "2")))
        Assert.Equal(AppCommandReason.UnknownVerb, Parse("file").Reason)
        Assert.Equal(AppCommandReason.UnknownVerb, Parse("file", "frob").Reason)
        Assert.Equal(AppCommandReason.UnknownVerb, Parse("slideshow").Reason)
        Dim start As AppParsedCommand = ParseOk("slideshow", "start", "--random", "--interval-ms", "8000")
        Assert.True(start.Flag("random"))
        Assert.Equal("8000", start.Value("interval-ms"))
        Assert.False(ParseOk("slideshow", "start").Flag("random"))
        Assert.True(Not ParseOk("slideshow", "start").Has("interval-ms"))
        Assert.Equal(AppCommandsProtocol.DetailBadValue, AppCommandsProtocol.MapParseDetail(Parse("slideshow", "start", "--interval-ms", "soon")))
        Assert.Equal("slideshow stop", ParseOk("slideshow", "stop").Command.Name)
        Dim shot As AppParsedCommand = ParseOk("screenshot", "window", "--out", "C:\t\w.png", "--overwrite")
        Assert.Equal("C:\t\w.png", shot.Value("out"))
        Assert.True(shot.Flag("overwrite"))
        Assert.Equal(AppCommandsProtocol.DetailMissingArgument, AppCommandsProtocol.MapParseDetail(Parse("screenshot", "window")))
        Assert.Equal("--out", AppCommandsProtocol.NormalizeOffendingWord(Parse("screenshot", "window")))
        Assert.Equal(AppCommandReason.UnknownVerb, Parse("screenshot").Reason)
    End Sub

    <Fact>
    Public Sub Every_drive_verb_lists_the_exit_codes_the_draft_names()
        Dim m As AppCommandManifest = Manifest()
        Dim goto_ As List(Of Integer) = m.Find("file goto").ExitCodes.Select(Function(e) e.Code).ToList()
        Assert.Contains(10, goto_)
        Assert.Contains(11, goto_)
        Dim shot As List(Of Integer) = m.Find("screenshot window").ExitCodes.Select(Function(e) e.Code).ToList()
        For Each code As Integer In {0, 10, 11, 12, 13}
            Assert.Contains(code, shot)
        Next
        Assert.Contains(10, m.Find("slideshow start").ExitCodes.Select(Function(e) e.Code).ToList())
        Assert.Contains(12, m.Find("file current").ExitCodes.Select(Function(e) e.Code).ToList())
    End Sub

    ' --- the listing arithmetic ---------------------------------------------------------------------------

    <Fact>
    Public Sub File_next_then_file_previous_returns_to_the_same_place()
        For current As Integer = 0 To 3
            Dim forward As NavigationPlan = ViewerNavigation.Plan(NavigationMove.StepForward, current, 5, 0, True)
            Assert.Equal(NavigationOutcome.Move, forward.Outcome)
            Assert.Equal(current + 1, forward.Target)
            Dim back As NavigationPlan = ViewerNavigation.Plan(NavigationMove.StepBack, forward.Target, 5, 0, True)
            Assert.Equal(NavigationOutcome.Move, back.Outcome)
            Assert.Equal(current, back.Target)
        Next
    End Sub

    <Fact>
    Public Sub File_last_then_file_next_stays_on_the_last_file()
        Dim toLast As NavigationPlan = ViewerNavigation.Plan(NavigationMove.ToLast, 1, 5, 0, True)
        Assert.Equal(NavigationOutcome.Move, toLast.Outcome)
        Assert.Equal(4, toLast.Target)
        Dim next_ As NavigationPlan = ViewerNavigation.Plan(NavigationMove.StepForward, 4, 5, 0, True)
        Assert.Equal(NavigationOutcome.Stay, next_.Outcome)
        Assert.Equal(4, next_.Target)
        ' ... and the first file has no previous either.
        Dim prev As NavigationPlan = ViewerNavigation.Plan(NavigationMove.StepBack, 0, 5, 0, True)
        Assert.Equal(NavigationOutcome.Stay, prev.Outcome)
        Assert.Equal(0, prev.Target)
        ' Already on the last file, "last" has nothing to move.
        Assert.Equal(NavigationOutcome.Stay, ViewerNavigation.Plan(NavigationMove.ToLast, 4, 5, 0, True).Outcome)
        Assert.Equal(NavigationOutcome.Stay, ViewerNavigation.Plan(NavigationMove.ToFirst, 0, 5, 0, True).Outcome)
    End Sub

    <Fact>
    Public Sub File_goto_zero_and_count_plus_one_are_outside_the_listing()
        For Each number As Integer In {0, 6, -1, Integer.MinValue, Integer.MaxValue}
            Assert.Equal(NavigationOutcome.OutOfRange, ViewerNavigation.Plan(NavigationMove.ToNumber, 2, 5, number, True).Outcome)
        Next
        Dim one As NavigationPlan = ViewerNavigation.Plan(NavigationMove.ToNumber, 2, 5, 1, True)
        Assert.Equal(NavigationOutcome.Move, one.Outcome)
        Assert.Equal(0, one.Target)
        Dim five As NavigationPlan = ViewerNavigation.Plan(NavigationMove.ToNumber, 2, 5, 5, True)
        Assert.Equal(NavigationOutcome.Move, five.Outcome)
        Assert.Equal(4, five.Target)
        Dim same As NavigationPlan = ViewerNavigation.Plan(NavigationMove.ToNumber, 2, 5, 3, True)
        Assert.Equal(NavigationOutcome.Stay, same.Outcome)
        Assert.Equal(2, same.Target)
    End Sub

    <Fact>
    Public Sub An_empty_listing_or_a_place_outside_it_shows_nothing()
        For Each move As NavigationMove In [Enum].GetValues(GetType(NavigationMove))
            Assert.Equal(NavigationOutcome.NothingShown, ViewerNavigation.Plan(move, 0, 0, 1, True).Outcome)
            Assert.Equal(NavigationOutcome.NothingShown, ViewerNavigation.Plan(move, -1, 5, 1, True).Outcome)
            Assert.Equal(NavigationOutcome.NothingShown, ViewerNavigation.Plan(move, 5, 5, 1, True).Outcome)
        Next
    End Sub

    <Fact>
    Public Sub A_listing_that_is_not_read_yet_hands_the_step_to_the_windows_own_key_path()
        ' After an external open the window holds only the one file; its first flip lists the folder.
        Dim forward As NavigationPlan = ViewerNavigation.Plan(NavigationMove.StepForward, 0, 1, 0, False)
        Assert.Equal(NavigationOutcome.Move, forward.Outcome)
        Assert.Equal(-1, forward.Target)
        Dim back As NavigationPlan = ViewerNavigation.Plan(NavigationMove.StepBack, 0, 1, 0, False)
        Assert.Equal(NavigationOutcome.Move, back.Outcome)
        Assert.Equal(-1, back.Target)
        ' Absolute places are judged against the list in memory, as the Home, End and jump keys judge them.
        Assert.Equal(NavigationOutcome.Stay, ViewerNavigation.Plan(NavigationMove.ToLast, 0, 1, 0, False).Outcome)
        Assert.Equal(NavigationOutcome.OutOfRange, ViewerNavigation.Plan(NavigationMove.ToNumber, 0, 1, 2, False).Outcome)
    End Sub

    <Fact>
    Public Sub Each_move_verb_names_one_move_and_file_current_names_none()
        Dim move As NavigationMove
        Assert.True(ViewerNavigation.TryMoveOfVerb("file next", move))
        Assert.Equal(NavigationMove.StepForward, move)
        Assert.True(ViewerNavigation.TryMoveOfVerb("file previous", move))
        Assert.Equal(NavigationMove.StepBack, move)
        Assert.True(ViewerNavigation.TryMoveOfVerb("file first", move))
        Assert.Equal(NavigationMove.ToFirst, move)
        Assert.True(ViewerNavigation.TryMoveOfVerb("file last", move))
        Assert.Equal(NavigationMove.ToLast, move)
        Assert.True(ViewerNavigation.TryMoveOfVerb("file goto", move))
        Assert.Equal(NavigationMove.ToNumber, move)
        Assert.False(ViewerNavigation.TryMoveOfVerb("file current", move))
        Assert.False(ViewerNavigation.TryMoveOfVerb("slideshow start", move))
    End Sub

    ' --- the slideshow pause -----------------------------------------------------------------------------

    <Fact>
    Public Sub The_slideshow_pause_is_bounded_like_the_saved_setting()
        Assert.Equal(1000, ViewerNavigation.MinSlideshowIntervalMs)
        Assert.Equal(120000, ViewerNavigation.MaxSlideshowIntervalMs)
        Assert.True(ViewerNavigation.IsSlideshowIntervalInRange(1000))
        Assert.True(ViewerNavigation.IsSlideshowIntervalInRange(8000))
        Assert.True(ViewerNavigation.IsSlideshowIntervalInRange(120000))
        For Each bad As Integer In {999, 0, -1000, 120001, Integer.MaxValue, Integer.MinValue}
            Assert.False(ViewerNavigation.IsSlideshowIntervalInRange(bad), bad.ToString())
        Next
        ' The settings reader keeps the saved value between the same two numbers: the command may ask for no more.
        Dim lifecycle As String = SourceText("src", "Main_Form.Lifecycle.vb")
        Assert.Contains("Slideshow_Base_Interval_Ms, 1000, 120000)", lifecycle)
    End Sub

    ' --- the screenshot target ---------------------------------------------------------------------------

    <Fact>
    Public Sub An_automatic_screenshot_name_is_the_local_second_with_a_number_while_taken()
        Dim when_ As New DateTime(2026, 11, 14, 9, 5, 7)
        Assert.Equal("screenshot_261114_090507.png", ViewerNavigation.ScreenshotName(when_, Nothing))
        Dim taken As New HashSet(Of String)({"screenshot_261114_090507.png"}, StringComparer.OrdinalIgnoreCase)
        Assert.Equal("screenshot_261114_090507 (2).png", ViewerNavigation.ScreenshotName(when_, Function(n As String) taken.Contains(n)))
        taken.Add("screenshot_261114_090507 (2).png")
        Assert.Equal("screenshot_261114_090507 (3).png", ViewerNavigation.ScreenshotName(when_, Function(n As String) taken.Contains(n)))
    End Sub

    <Fact>
    Public Sub A_path_the_program_gives_is_used_exactly_as_given()
        Dim when_ As New DateTime(2026, 11, 14, 9, 5, 7)
        Dim never As Func(Of String, Boolean) = Function(p As String) False
        Dim always As Func(Of String, Boolean) = Function(p As String) True
        Assert.Equal("C:\work\shot.png", ViewerNavigation.ResolveScreenshotTarget("shot.png", "C:\work", when_, never, never))
        Assert.Equal("C:\out\a b (1).png", ViewerNavigation.ResolveScreenshotTarget("C:\out\a b (1).png", "C:\work", when_, never, never))
        Assert.Equal("C:\out\x.PNG", ViewerNavigation.ResolveScreenshotTarget("C:\out\x.PNG", "C:\work", when_, never, always))
        ' An existing file is not renumbered: the caller refuses it, or replaces it under --overwrite.
        Assert.Equal("C:\work\shot.png", ViewerNavigation.ResolveScreenshotTarget("shot.png", "C:\work", when_, never, always))
        Assert.Equal("C:\work\sub\shot.png", ViewerNavigation.ResolveScreenshotTarget("sub\shot.png", "C:\work", when_, never, never))
        Assert.Null(ViewerNavigation.ResolveScreenshotTarget("", "C:\work", when_, never, never))
        Assert.Null(ViewerNavigation.ResolveScreenshotTarget("https://example.test/a.png", "C:\work", when_, never, never))
    End Sub

    <Fact>
    Public Sub A_folder_as_target_gets_the_automatic_name_inside_it()
        Dim when_ As New DateTime(2026, 11, 14, 9, 5, 7)
        Dim never As Func(Of String, Boolean) = Function(p As String) False
        Dim isFolder As Func(Of String, Boolean) = Function(p As String) String.Equals(p, "C:\shots", StringComparison.OrdinalIgnoreCase)
        Assert.Equal("C:\shots\screenshot_261114_090507.png", ViewerNavigation.ResolveScreenshotTarget("C:\shots", "C:\work", when_, isFolder, never))
        Assert.Equal("C:\shots\screenshot_261114_090507.png", ViewerNavigation.ResolveScreenshotTarget("C:\shots\", "C:\work", when_, never, never))
        Assert.Equal("C:\work\new\screenshot_261114_090507.png", ViewerNavigation.ResolveScreenshotTarget("new\", "C:\work", when_, never, never))
        Dim taken As Func(Of String, Boolean) = Function(p As String) p = "C:\shots\screenshot_261114_090507.png"
        Assert.Equal("C:\shots\screenshot_261114_090507 (2).png", ViewerNavigation.ResolveScreenshotTarget("C:\shots\", "C:\work", when_, never, taken))
        Assert.Equal("D:\screenshot_261114_090507.png", ViewerNavigation.ResolveScreenshotTarget("D:\", "C:\work", when_, never, never))
    End Sub

    <Fact>
    Public Sub A_full_disk_is_told_by_the_error_code_not_the_message()
        Assert.True(ViewerNavigation.IsDiskFullHResult(&H80070070))
        Assert.True(ViewerNavigation.IsDiskFullHResult(&H80070027))
        Assert.False(ViewerNavigation.IsDiskFullHResult(&H80070020))
        Assert.False(ViewerNavigation.IsDiskFullHResult(&H80070005))
        Assert.False(ViewerNavigation.IsDiskFullHResult(0))
    End Sub

    ' --- the PNG time chunk --------------------------------------------------------------------------------

    Private Shared Function PngChunk(type As String, data As Byte()) As Byte()
        Dim chunk As New List(Of Byte)()
        chunk.AddRange(New Byte() {CByte((data.Length >> 24) And &HFF), CByte((data.Length >> 16) And &HFF),
                                   CByte((data.Length >> 8) And &HFF), CByte(data.Length And &HFF)})
        Dim body As New List(Of Byte)(Encoding.ASCII.GetBytes(type))
        body.AddRange(data)
        chunk.AddRange(body)
        Dim crc As UInteger = PngTimeChunk.Crc32(body.ToArray(), 0, body.Count)
        chunk.AddRange(New Byte() {CByte((crc >> 24) And &HFFUI), CByte((crc >> 16) And &HFFUI), CByte((crc >> 8) And &HFFUI), CByte(crc And &HFFUI)})
        Return chunk.ToArray()
    End Function

    ''' <summary>A 1 x 1 grey PNG built from chunks: signature, IHDR, IDAT, IEND.</summary>
    Private Shared Function TinyPng() As Byte()
        Dim png As New List(Of Byte)(New Byte() {&H89, &H50, &H4E, &H47, &HD, &HA, &H1A, &HA})
        png.AddRange(PngChunk("IHDR", New Byte() {0, 0, 0, 1, 0, 0, 0, 1, 8, 0, 0, 0, 0}))
        png.AddRange(PngChunk("IDAT", New Byte() {&H78, &H9C, &H63, &H60, 0, 0, 0, 2, 0, 1}))
        png.AddRange(PngChunk("IEND", New Byte() {}))
        Return png.ToArray()
    End Function

    <Fact>
    Public Sub The_crc_of_a_png_chunk_matches_the_check_value_of_the_algorithm()
        ' The standard CRC-32 check value of "123456789".
        Dim bytes As Byte() = Encoding.ASCII.GetBytes("123456789")
        Assert.Equal(&HCBF43926UI, PngTimeChunk.Crc32(bytes, 0, bytes.Length))
        ' The IEND chunk of every PNG ends in AE 42 60 82.
        Dim iend As Byte() = PngChunk("IEND", New Byte() {})
        Assert.Equal({0, 0, 0, 0, &H49, &H45, &H4E, &H44, &HAE, &H42, &H60, &H82}, iend.Select(Function(b) CInt(b)).ToArray())
    End Sub

    <Fact>
    Public Sub The_time_chunk_goes_right_after_the_header_with_the_local_second_and_a_valid_crc()
        Dim original As Byte() = TinyPng()
        Dim at As New DateTime(2026, 11, 14, 9, 5, 7)
        Dim withTime As Byte() = PngTimeChunk.Insert(original, at)
        Assert.Equal(original.Length + 19, withTime.Length)
        ' signature (8) and IHDR (25) unchanged, then the 19 bytes of the chunk, then the rest as it was.
        For i As Integer = 0 To 32
            Assert.Equal(CInt(original(i)), CInt(withTime(i)))
        Next
        For i As Integer = 33 To original.Length - 1
            Assert.Equal(CInt(original(i)), CInt(withTime(i + 19)))
        Next
        Assert.Equal({0, 0, 0, 7, &H74, &H49, &H4D, &H45, &H7, &HEA, 11, 14, 9, 5, 7},
                     withTime.Skip(33).Take(15).Select(Function(b) CInt(b)).ToArray())
        Dim crc As UInteger = PngTimeChunk.Crc32(withTime, 37, 11)
        Assert.Equal({CInt((crc >> 24) And &HFFUI), CInt((crc >> 16) And &HFFUI), CInt((crc >> 8) And &HFFUI), CInt(crc And &HFFUI)},
                     withTime.Skip(48).Take(4).Select(Function(b) CInt(b)).ToArray())
        Dim read As DateTime
        Assert.True(PngTimeChunk.TryRead(withTime, read))
        Assert.Equal(at, read)
    End Sub

    <Fact>
    Public Sub A_png_that_has_a_time_chunk_or_a_file_that_is_no_png_is_left_alone()
        Dim once As Byte() = PngTimeChunk.Insert(TinyPng(), New DateTime(2026, 11, 14, 9, 5, 7))
        Dim twice As Byte() = PngTimeChunk.Insert(once, New DateTime(2030, 1, 1, 0, 0, 0))
        Assert.Equal(once.Length, twice.Length)
        Dim read As DateTime
        Assert.True(PngTimeChunk.TryRead(twice, read))
        Assert.Equal(New DateTime(2026, 11, 14, 9, 5, 7), read)
        Dim junk As Byte() = Encoding.ASCII.GetBytes("this is not a png file at all, not even close")
        Assert.True(Object.ReferenceEquals(junk, PngTimeChunk.Insert(junk, DateTime.Now)))
        Assert.False(PngTimeChunk.TryRead(junk, read))
        Assert.False(PngTimeChunk.TryRead(TinyPng(), read))
        Assert.False(PngTimeChunk.TryRead(Nothing, read))
    End Sub

    <Fact>
    Public Sub A_png_with_the_time_chunk_still_decodes()
        Using bmp As New System.Drawing.Bitmap(3, 2)
            Using stream As New MemoryStream()
                bmp.Save(stream, System.Drawing.Imaging.ImageFormat.Png)
                Dim withTime As Byte() = PngTimeChunk.Insert(stream.ToArray(), New DateTime(2026, 11, 14, 9, 5, 7))
                Dim read As DateTime
                Assert.True(PngTimeChunk.TryRead(withTime, read))
                Using decoded As System.Drawing.Image = System.Drawing.Image.FromStream(New MemoryStream(withTime))
                    Assert.Equal(3, decoded.Width)
                    Assert.Equal(2, decoded.Height)
                End Using
            End Using
        End Using
    End Sub

    ' --- the window side: one implementation, no second one ---------------------------------------------

    <Fact>
    Public Sub Every_drive_verb_has_a_case_in_the_dispatch_and_calls_the_one_existing_implementation()
        Dim dispatch As String = SourceText("src", "Main_Form.AppCommands.vb")
        For Each name As String In DriveVerbs
            Assert.Contains("""" & name & """", dispatch)
        Next
        Dim drive As String = SourceText("src", "Main_Form.AppCommandsDrive.vb")
        For Each call_ As String In {"ReadShowMediaFile(Mode_Next, bypass_Throttle:=True)", "ReadShowMediaFile(Mode_Prev, bypass_Throttle:=True)",
                                     "JumpTo(plan.Target", "SetSlideShow(False, pause)",
                                     "SetRandomSlideShow(False, pause)", "SlideShowStop()", "ManualNavigationStopsShow()"}
            Assert.Contains(call_, drive)
        Next
        ' A command never writes the list position or the saved pause itself.
        Assert.False(System.Text.RegularExpressions.Regex.IsMatch(drive, "current_File_Index\s*[+\-]?=(?!=)"), "the index is moved by the pipeline only")
        Assert.DoesNotContain("Slideshow_Base_Interval_Ms", drive)
        Assert.DoesNotContain("SaveSetting", drive)
    End Sub

    <Fact>
    Public Sub Cli_file_step_verbs_bypass_repeat_throttle_without_weakening_modal_busy_guards()
        ' FMSWIN-1061: modal dialogs still refuse `file next` and `file previous` with exit 11 (Busy).
        Dim m As AppCommandManifest = Manifest()
        For Each verb As String In {"file next", "file previous"}
            Assert.False(ViewerCommandTable.IgnoresBusy(verb), verb)
            Dim decision As AppDispatchDecision = Decide(Req(verb), m, restrictedAllowed:=True, busy:=True, receiverElevated:=False)
            Assert.Equal(AppCommandReason.Busy, decision.Refusal.Reason)
            Assert.Equal(AppExitCode.NotReady, AppCommandsProtocol.ReasonResponse("r", decision.Refusal.Reason, "busy").ExitCode)
        Next
        Dim commands As String = SourceText("src", "Main_Form.AppCommands.vb")
        Assert.Contains("If welcome_Open Then Return True", commands)
        Assert.Contains("If Not Enabled OrElse Not IsWindowEnabled(Handle) Then Return True", commands)
        Assert.Contains("If f IsNot Me AndAlso Not f.IsDisposed AndAlso f.Modal Then Return True", commands)
        Dim drive As String = SourceText("src", "Main_Form.AppCommandsDrive.vb")
        Assert.Contains("If AppDriveBlocked() Then Return DriveBusyAnswer(request.RequestId)", drive)
        Assert.Contains("If media_Generation = generation Then Return DriveBusyAnswer(requestId)", drive)
        Assert.Contains("ReadShowMediaFile(Mode_Next, bypass_Throttle:=True)", drive)
        Assert.Contains("ReadShowMediaFile(Mode_Prev, bypass_Throttle:=True)", drive)
        Dim loading As String = SourceText("src", "Main_Form.MediaLoading.vb")
        Assert.Contains("Optional bypass_Throttle As Boolean = False", loading)
        Assert.Contains("NavigationRules.ShouldApplyThrottle(read_Mode_Type, bypass_Throttle)", loading)
    End Sub

    <Fact>
    Public Sub The_slideshow_entry_points_take_a_pause_for_one_run_and_never_save_it()
        Dim show As String = SourceText("src", "Main_Form.Slideshow.vb")
        Assert.Contains("Optional interval_Override_Ms As Integer = 0", show)
        Assert.False(System.Text.RegularExpressions.Regex.IsMatch(show, "Slideshow_Base_Interval_Ms\s*=(?!=)"), "the saved pause is written by the settings window only")
    End Sub

    <Fact>
    Public Sub The_window_picture_is_drawn_by_PrintWindow_with_full_content_and_stamped_with_the_local_second()
        Dim drive As String = SourceText("src", "Main_Form.AppCommandsDrive.vb")
        Assert.Contains("CapturePwRenderFullContent As UInteger = 2UI", drive)
        Assert.Contains("CapturePrintWindow(Handle, hdc, CapturePwRenderFullContent)", drive)
        Assert.Contains("PngTimeChunk.Insert(png, captured)", drive)
        Assert.Contains("CommandFiles.TryWriteOut(target, png, overwrite)", drive)
        Assert.Contains("Dim captured As DateTime = DateTime.Now", drive)
    End Sub

End Class
