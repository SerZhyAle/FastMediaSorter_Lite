Option Strict On

Imports System.Collections.Generic
Imports FastMediaSorterCompanion
Imports FastMediaSorterCompanion.AppCommands
Imports Sza.AppCommandsKit
Imports Xunit

''' <summary>
''' The Share Manager's command line (ticket L0316, APP-COMMANDS 0.1 rules 2, 7, 9, 10, 13): the table of verbs, the strict parse
''' every verb goes through, the spellings the program shipped before the table (they stay ordinary launches and keep their
''' payloads), the mapping of a verb onto the launch plan and onto the payload an older manager still understands, the gate by
''' risk class and the clipboard verbs' outcome tokens and exit codes. Pure: no window, no mutex, no second process - the
''' two-process round trips are a hand check of the release.
''' </summary>
<Collection(UiLanguageCollection.Name)>
Public Class ShareManagerCommandsTests

    Private Shared Function Plan(ParamArray args As String()) As LaunchPlan
        Return LaunchArguments.Classify(args)
    End Function

    Private Shared Function ParseOk(ParamArray words As String()) As AppParsedCommand
        Dim parsed As AppParsedCommand = Nothing
        Dim refusal As AppCommandRefusal = KitCommandTestSupport.ParseWords(words, ShareManagerCommandTable.Build(), parsed)
        Assert.True(refusal Is Nothing, "refused: " & If(refusal Is Nothing, "", AppCommandsProtocol.MapParseDetail(refusal)))
        Return parsed
    End Function

    ''' <summary>The payload an older manager is sent for a verb, the folder resolved against a fixed working directory.</summary>
    Private Shared Function LegacyOf(ParamArray words As String()) As String
        Dim parsed As AppParsedCommand = ParseOk(words)
        Dim badToken As String = Nothing
        Dim folder As String = LaunchArguments.TargetOf(parsed, "C:\Work", badToken)
        Assert.Null(badToken)
        Return LaunchArguments.LegacyForwardOf(parsed, folder)
    End Function

    Private Shared Function Req(command As String, Optional origin As String = "cli", Optional callerElevated As Boolean = False,
                                Optional schema As Integer = 1, Optional args As String() = Nothing) As AppCommandRequest
        Return KitCommandTestSupport.NewRequest(command, origin, callerElevated, schema, args)
    End Function

    Private Shared Function Decide(request As AppCommandRequest, restrictedAllowed As Boolean, Optional busy As Boolean = False,
                                   Optional receiverElevated As Boolean = False) As KitCommandTestSupport.DispatchOutcome
        Return KitCommandTestSupport.Decide(request, restrictedAllowed, busy, receiverElevated)
    End Function

    ' --- the table ---------------------------------------------------------------------------------------

    <Fact>
    Public Sub The_table_holds_the_thirty_six_verbs_and_names_this_program()
        Dim m As AppCommandManifest = ShareManagerCommandTable.Build()
        Assert.Equal("FastMediaSorterCompanion.exe", m.Exe)
        ' 1.4 made the first-slice verbs remote (FMSWIN-0373 P6); 1.5 added show --page (FMSWIN-0393 30-A);
        ' 1.6 added the 15 Windows `device *` verbs of REMOTE-CONTROL 0.11 rule 19 (FMSWIN-0625);
        ' 1.7 made `schedule open` remote and added `device screenshot` and `device exec` (FMSWIN-0630, REMOTE-CONTROL 0.12);
        ' 1.8 gave a cold canonical verb an answer and listed the plain start as an alias of `show` (FMSWIN-0720,
        ' APP-COMMANDS 0.4 items AA and AC); 1.9 added `exchange sign-in` and `exchange sign-out` (FMSWIN-0746);
        ' 1.10 added the five local `setup` verbs (FMSWIN-0747).
        ' 1.11 added remote exchange verbs including `share remove`, `broadcast list`, `broadcast stop` (FMSWIN-0726);
        ' 1.12 added `--invitation-word-file` to `exchange sign-in` (FMSWIN-0752);
        ' 1.13 added the five exchange account page verbs (FMSWIN-0753);
        ' 1.14 added `setup ticket-receive` and `ticketReceive` in `setup status` (FMSWIN-0754);
        ' 1.15 added `--transport server|drive` and Drive support in `setup *` (FMSWIN-0760);
        ' 1.16 added `--verb <name>` to `setup grant` and per-command `verbs` + `mixed` in `setup status` (FMSWIN-0775);
        ' 1.17 added `commands --lang` and `remote.title` / `arg.title` metadata (FMSWIN-0776);
        ' 1.18 added `--stop-sharing` and `foldersOpen` / `sharingStopped` returns to `quit` (FMSWIN-0808);
        ' 1.19 added remote `share add` visibility returns (`folder`, `shared`, `writable`, `published`, `visibility`).
        ' 1.20 added `source`, `destination`, `startTime` and `intervalMinutes` to `schedule list` entries (FMSWIN-0829);
        ' 1.21 added REMOTE-CONTROL 0.23 rule 29 fields (`connected`, `server`, `since`, `functions`) to `exchange status` (FMSWIN-0805);
        ' 1.22 added `file send`, `file queue`, and `file cancel` for targeted sealed file transfers (FMSWIN-0801);
        ' 1.23 added `listeners` and `uploadBytesPerSecond` to live entries of `broadcast list` (FMSWIN-0883);
        ' 1.24 added the six local `schedule remote-*` requester verbs (FMSWIN-0887);
        ' 1.25 added `exchange ask` and `exchange ask-cancel`, a question with ready answers on another device (FMSWIN-0803).
        ' 1.26 made `file send` remote (FMSWIN-0914); 1.27 added the local `file received-folder` (FMSWIN-0922);
        ' 1.28 added `--exclude-dir` and `--exclude-file` to `schedule add` and `excludeDirs`/`excludeFiles` to `schedule list` (FMSWIN-0971).
        ' 1.29 added `setup server-features`, `setup lan-only` and `setup lan-viewers` (FMSWIN-1102).
        ' 1.30 added local `disk list` (FMSWIN-1158).
        ' 1.31 added local `exchange link` and `exchange mode` plus APP-COMMANDS 0.15 `untrusted-cert`/`--secret-stdin` (FMSWIN-1320).
        ' 1.32 added `elevated` in `setup grant` and `setup status` (FMSWIN-1321).
        ' 1.33 adds `product` to `setup status`, `exchange ask`, and `exchange ask-cancel` device rows (FMSWIN-1386).
        ' 1.34 adds `offered-screen` to `show --page` (FMSWIN-1438).
        ' 1.35 added the halt reason to the remote schedule rows and run history (FMSWIN-1440).
        ' 1.36 added the local `antivirus status`, `antivirus add` and `antivirus remove` (FMSWIN-1474).
        ' 1.37 added remote-only `share peer-copy-start`, `share peer-copy-status` and `share peer-copy-cancel` (FMSWIN-1514).
        Assert.Equal("1.38", ShareManagerCommandTable.CliVersion)
        Dim names As New List(Of String)()
        For Each c As AppManifestCommand In m.Commands
            names.Add(c.Name)
        Next
        Assert.Equal(New String() {"commands", "version", "status", "show", "quit", "start", "share add", "share remove", "resource add",
                                   "schedule open", "broadcast open", "broadcast list", "broadcast stop", "clipboard send", "clipboard get",
                                   "share list", "share peer-copy-start", "share peer-copy-status", "share peer-copy-cancel",
                                   "disk list", "schedule list", "exchange status", "exchange devices", "exchange sign-in", "exchange sign-out",
                                   "exchange device-remove", "exchange password-change", "exchange account-delete", "exchange pairing-code",
                                   "exchange link", "exchange mode",
                                   "file send", "file queue", "file cancel", "file received-folder", "exchange ask", "exchange ask-cancel",
                                   "setup allow-commands", "setup listen", "setup grant", "setup revoke", "setup ticket-receive",
                                   "setup server-features", "setup lan-only", "setup lan-viewers", "setup status",
                                   "schedule add", "schedule remove", "schedule run", "schedule history",
                                   "schedule remote-places", "schedule remote-list", "schedule remote-save",
                                   "schedule remote-delete", "schedule remote-run", "schedule remote-history",
                                   "antivirus status", "antivirus add", "antivirus remove",
                                   "device status", "device volume-get", "device volume-set", "device media-control",
                                   "device lock", "device screen-off", "device keep-awake", "device brightness-set",
                                   "device notify", "device ring", "device screenshot", "device sleep", "device hibernate",
                                   "device power-cancel", "device restart", "device shutdown", "device exec"}, names.ToArray())
    End Sub

    <Theory>
    <InlineData("show", "start")>
    <InlineData("start", "start")>
    <InlineData("share add", "start")>
    <InlineData("share remove", "start")>
    <InlineData("resource add", "start")>
    <InlineData("schedule open", "start")>
    <InlineData("broadcast open", "start")>
    <InlineData("broadcast list", "start")>
    <InlineData("broadcast stop", "start")>
    <InlineData("clipboard send", "oneshot")>
    <InlineData("clipboard get", "oneshot")>
    <InlineData("status", "refuse")>
    <InlineData("quit", "oneshot")>
    <InlineData("commands", "oneshot")>
    <InlineData("version", "oneshot")>
    <InlineData("share list", "refuse")>
    <InlineData("share peer-copy-start", "refuse")>
    <InlineData("share peer-copy-status", "refuse")>
    <InlineData("share peer-copy-cancel", "refuse")>
    <InlineData("disk list", "refuse")>
    <InlineData("schedule list", "oneshot")>
    <InlineData("exchange status", "oneshot")>
    <InlineData("exchange devices", "refuse")>
    <InlineData("exchange sign-in", "start")>
    <InlineData("exchange sign-out", "start")>
    <InlineData("exchange device-remove", "start")>
    <InlineData("exchange password-change", "start")>
    <InlineData("exchange account-delete", "start")>
    <InlineData("exchange pairing-code", "start")>
    <InlineData("exchange link", "start")>
    <InlineData("exchange mode", "start")>
    <InlineData("file send", "refuse")>
    <InlineData("file queue", "refuse")>
    <InlineData("file cancel", "refuse")>
    <InlineData("file received-folder", "oneshot")>
    <InlineData("exchange ask", "refuse")>
    <InlineData("exchange ask-cancel", "refuse")>
    <InlineData("setup allow-commands", "start")>
    <InlineData("setup listen", "start")>
    <InlineData("setup grant", "start")>
    <InlineData("setup revoke", "start")>
    <InlineData("setup ticket-receive", "start")>
    <InlineData("setup server-features", "start")>
    <InlineData("setup lan-only", "start")>
    <InlineData("setup lan-viewers", "start")>
    <InlineData("setup status", "refuse")>
    <InlineData("schedule add", "start")>
    <InlineData("schedule remove", "start")>
    <InlineData("schedule run", "start")>
    <InlineData("schedule history", "oneshot")>
    <InlineData("schedule remote-places", "refuse")>
    <InlineData("schedule remote-list", "refuse")>
    <InlineData("schedule remote-save", "refuse")>
    <InlineData("schedule remote-delete", "refuse")>
    <InlineData("schedule remote-run", "refuse")>
    <InlineData("schedule remote-history", "refuse")>
    <InlineData("antivirus status", "oneshot")>
    <InlineData("antivirus add", "oneshot")>
    <InlineData("antivirus remove", "oneshot")>
    Public Sub Cold_start_of_each_verb_is_the_route_the_old_launch_took(verb As String, coldStart As String)
        Assert.Equal(coldStart, ShareManagerCommandTable.Build().Find(verb).ColdStart)
    End Sub

    <Fact>
    Public Sub Only_the_non_safe_verbs_are_gated_by_the_setting()
        Dim restricted As New List(Of String)()
        For Each c As AppManifestCommand In ShareManagerCommandTable.Build().Commands
            ' A never-forwarded verb (`antivirus add` and `remove`) runs with the caller's own token, not through the setting.
            If c.Risk <> AppCommandRisk.Safe AndAlso Not String.Equals(c.Forward, AppCommandForward.Never, StringComparison.Ordinal) Then restricted.Add(c.Name & ":" & c.Risk)
        Next
        Assert.Equal(New String() {"share add:leaves-machine", "share remove:leaves-machine", "clipboard send:leaves-machine", "clipboard get:writes-user-data",
                                   "share list:reads-user-data", "share peer-copy-start:writes-user-data", "disk list:reads-user-data", "schedule list:reads-user-data", "exchange devices:reads-user-data",
                                   "exchange sign-in:leaves-machine", "exchange sign-out:leaves-machine",
                                   "exchange device-remove:leaves-machine", "exchange password-change:leaves-machine",
                                   "exchange account-delete:leaves-machine", "exchange pairing-code:leaves-machine",
                                   "exchange link:leaves-machine", "exchange mode:leaves-machine",
                                   "file send:leaves-machine", "file queue:reads-user-data", "file cancel:leaves-machine",
                                   "file received-folder:reads-user-data",
                                   "exchange ask:leaves-machine", "exchange ask-cancel:leaves-machine",
                                   "setup status:reads-user-data",
                                   "schedule add:writes-user-data", "schedule remove:writes-user-data",
                                   "schedule run:writes-user-data", "schedule history:reads-user-data",
                                   "schedule remote-places:reads-user-data", "schedule remote-list:reads-user-data",
                                   "schedule remote-save:leaves-machine", "schedule remote-delete:leaves-machine",
                                   "schedule remote-run:leaves-machine", "schedule remote-history:reads-user-data",
                                   "device lock:device-power", "device screen-off:device-power",
                                   "device screenshot:reads-user-data", "device sleep:device-power",
                                   "device hibernate:device-power", "device restart:device-power", "device shutdown:device-power",
                                   "device exec:runs-code"},
                     restricted.ToArray())
    End Sub

    <Fact>
    Public Sub The_antivirus_verbs_are_local_oneshot_rows_that_refuse_before_Defender_is_touched()
        ' APP-COMMANDS section 22 (FMSWIN-1474): the viewer's three rows. Both refusals below return before the engine runs.
        Dim m As AppCommandManifest = ShareManagerCommandTable.Build()
        For Each pair As String() In {New String() {"antivirus status", AppCommandRisk.Safe},
                                      New String() {"antivirus add", AppCommandRisk.WritesUserData},
                                      New String() {"antivirus remove", AppCommandRisk.WritesUserData}}
            Dim spec As AppManifestCommand = m.Find(pair(0))
            Assert.True(String.Equals(spec.Forward, AppCommandForward.Never, StringComparison.Ordinal), pair(0) & " can be forwarded")
            Assert.Null(spec.Remote)
            Assert.Equal(pair(1), spec.Risk)
            Assert.True(AppCommandsProtocol.IsAdmittedByRisk(spec, False, False), pair(0) & " is held by the setting")
        Next
        Dim unconfirmed As AppCommandResponse = AntivirusCommands.RunKit("antivirus add", False, "id", "C:\Nowhere", True)
        Assert.Equal(AppExitCode.Usage, unconfirmed.ExitCode)
        Assert.Equal(AppCommandReason.BadArgument, unconfirmed.Reason)
        For Each verb As String In {"antivirus add", "antivirus remove"}
            Dim refused As AppCommandResponse = AntivirusCommands.RunKit(verb, True, "id", "C:\Nowhere", False)
            Assert.Equal(AppExitCode.Permission, refused.ExitCode)
            Assert.Equal(AppCommandReason.NeedsPerson, refused.Reason)
        Next
    End Sub

    ' --- rule 2: every spelling the program shipped stays an ordinary launch ------------------------------

    <Theory>
    <InlineData("--tray")>
    <InlineData("/tray")>
    <InlineData("--TRAY")>
    Public Sub The_logon_autostart_is_silent_and_forwards_nothing(arg As String)
        Dim p As LaunchPlan = Plan(arg)
        Assert.True(p.SilentTray)
        Assert.False(p.WindowRequested)
        Assert.Equal("", p.ForwardPayload())
    End Sub

    <Fact>
    Public Sub An_empty_command_line_opens_the_window_on_both_cold_and_warm_starts()
        ' A bare manual start always asks for the window (cold and warm).
        Dim p As LaunchPlan = Plan()
        Assert.True(p.NoArguments)
        Assert.False(p.SilentTray)
        Assert.True(p.WindowRequested)
        Assert.Null(p.Folder)
        Assert.Equal(Program.ShowWindowCommand, p.ForwardPayload())
    End Sub

    <Fact>
    Public Sub A_packaged_startup_task_launch_stays_silently_in_the_tray()
        Dim p As LaunchPlan = LaunchArguments.Classify(New String() {}, isStartupTask:=True)
        Assert.True(p.NoArguments)
        Assert.True(p.SilentTray)
        Assert.False(p.WindowRequested)
        Assert.Null(p.Folder)
        Assert.Equal("", p.ForwardPayload())
    End Sub

    <Fact>
    Public Sub An_explicit_plain_start_marker_is_not_treated_as_a_folder()
        Dim p As LaunchPlan = Plan(Program.PlainStartCommand)
        Assert.False(p.NoArguments)
        Assert.False(p.SilentTray)
        Assert.False(p.WindowRequested)
        Assert.Null(p.Folder)
        Assert.Equal(Program.PlainStartCommand, p.ForwardPayload())
    End Sub

    <Theory>
    <InlineData("--show")>
    <InlineData("/show")>
    <InlineData("::fms-show-window::")>
    Public Sub Every_show_window_spelling_asks_for_the_window(arg As String)
        Dim p As LaunchPlan = Plan(arg)
        Assert.True(p.WindowRequested)
        Assert.Equal(Program.ShowWindowCommand, p.ForwardPayload())
    End Sub

    <Fact>
    Public Sub The_plain_start_marker_is_read_by_a_receiver_as_a_plain_start()
        Assert.Equal(CompanionCommandKind.PlainStart, CompanionCommand.Parse("::fms-plain-start::").Kind)
        Assert.Equal(CompanionCommandKind.ShowWindow, CompanionCommand.Parse("::fms-show-window::").Kind)
    End Sub

    <Fact>
    Public Sub A_bare_folder_is_proposed_for_sharing()
        Dim p As LaunchPlan = Plan("D:\Data")
        Assert.Equal("D:\Data", p.Folder)
        Assert.False(p.WindowRequested)
        Assert.Equal("D:\Data", p.ForwardPayload())
    End Sub

    <Theory>
    <InlineData("--add-resource")>
    <InlineData("/add-resource")>
    <InlineData("::fms-add-resource::")>
    Public Sub Every_add_resource_spelling_opens_the_guided_add(arg As String)
        Dim p As LaunchPlan = Plan(arg)
        Assert.True(p.AddResourceRequested)
        Assert.False(p.AddResourceCameraRequested)
        Assert.True(p.WindowRequested)
        Assert.Equal(Program.AddResourceCommand, p.ForwardPayload())
    End Sub

    <Theory>
    <InlineData("--add-resource-camera")>
    <InlineData("/add-resource-camera")>
    <InlineData("::fms-add-resource-camera::")>
    Public Sub Every_camera_spelling_opens_the_guided_add_with_the_camera(arg As String)
        Dim p As LaunchPlan = Plan(arg)
        Assert.True(p.AddResourceCameraRequested)
        Assert.True(p.WindowRequested)
        Assert.Equal(Program.AddResourceCameraCommand, p.ForwardPayload())
    End Sub

    <Fact>
    Public Sub The_schedule_marker_with_a_folder_keeps_its_payload()
        Dim p As LaunchPlan = Plan("::fms-schedule::D:\Data")
        Assert.True(p.WindowRequested)
        Assert.Equal("::fms-schedule::D:\Data", p.SchedulePayload)
        Assert.Null(p.Folder)
        Assert.Equal("::fms-schedule::D:\Data", p.ForwardPayload())
    End Sub

    <Fact>
    Public Sub The_schedule_marker_alone_opens_the_page_and_an_invalid_folder_only_shows_the_window()
        Dim bare As LaunchPlan = Plan("::fms-schedule::")
        Assert.Equal("::fms-schedule::", bare.SchedulePayload)
        Dim invalid As LaunchPlan = Plan("::fms-schedule::..\up")
        Assert.True(invalid.WindowRequested)
        Assert.Equal("", invalid.SchedulePayload)
        Assert.Equal(Program.ShowWindowCommand, invalid.ForwardPayload())
    End Sub

    <Fact>
    Public Sub The_broadcast_marker_opens_the_window_and_is_never_taken_for_a_folder_to_share()
        ' L0316: a cold start used to take the marker for a bare folder (it has no leading dash) and never opened the window.
        Dim p As LaunchPlan = Plan("::fms-broadcast::D:\Media\clip.mp4")
        Assert.True(p.WindowRequested)
        Assert.Null(p.Folder)
        Assert.Equal("::fms-broadcast::D:\Media\clip.mp4", p.BroadcastPayload)
        Assert.Equal("::fms-broadcast::D:\Media\clip.mp4", p.ForwardPayload())
        Dim invalid As LaunchPlan = Plan("::fms-broadcast::relative\path")
        Assert.True(invalid.WindowRequested)
        Assert.Null(invalid.Folder)
        Assert.Equal("", invalid.BroadcastPayload)
        Assert.Equal(Program.ShowWindowCommand, invalid.ForwardPayload())
    End Sub

    <Theory>
    <InlineData("--clipboard-send")>
    <InlineData("/clipboard-send")>
    <InlineData("--CLIPBOARD-SEND")>
    <InlineData("::fms-clipboard-send::")>
    Public Sub Every_clipboard_send_spelling_is_the_send_shortcut(arg As String)
        Dim p As LaunchPlan = Plan(arg)
        Assert.True(p.ClipboardSendRequested)
        Assert.False(p.ClipboardGetRequested)
        Assert.False(p.WindowRequested)
        Assert.Equal(Program.ClipboardSendCommand, p.ForwardPayload())
    End Sub

    <Theory>
    <InlineData("--clipboard-get")>
    <InlineData("/clipboard-get")>
    <InlineData("::fms-clipboard-get::")>
    Public Sub Every_clipboard_get_spelling_is_the_get_shortcut(arg As String)
        Dim p As LaunchPlan = Plan(arg)
        Assert.True(p.ClipboardGetRequested)
        Assert.False(p.ClipboardSendRequested)
        Assert.Equal(Program.ClipboardGetCommand, p.ForwardPayload())
    End Sub

    <Fact>
    Public Sub Both_clipboard_switches_at_once_send_because_that_cannot_lose_data()
        Assert.Equal(Program.ClipboardSendCommand, Plan("--clipboard-get", "--clipboard-send").ForwardPayload())
    End Sub

    ' --- a command line is a command only when its first word is reserved (APP-COMMANDS 0.2 item A.1) ------------

    <Fact>
    Public Sub A_reserved_first_word_is_a_command_and_the_disk_is_never_probed()
        Assert.True(ShareManagerCommandTable.IsCommandLine(New String() {"status"}))
        Assert.True(ShareManagerCommandTable.IsCommandLine(New String() {"STATUS"}))
        Assert.True(ShareManagerCommandTable.IsCommandLine(New String() {"share", "add", "D:\x"}))
        ' A folder called "status" does not make the verb a path: the answer takes no file-system input.
        Assert.Equal(1, GetType(ShareManagerCommandTable).GetMethod("IsCommandLine", System.Reflection.BindingFlags.NonPublic Or System.Reflection.BindingFlags.Public Or System.Reflection.BindingFlags.Static).GetParameters().Length)
        ' A first word no verb or alias begins is not a command: a bare folder name keeps being proposed for sharing.
        Assert.False(ShareManagerCommandTable.IsCommandLine(New String() {"holiday"}))
    End Sub

    <Theory>
    <InlineData("--tray")>
    <InlineData("/show")>
    <InlineData("::fms-show-window::")>
    <InlineData("--clipboard-send")>
    <InlineData("D:\Data")>
    <InlineData("\\server\share")>
    Public Sub No_shipped_spelling_is_a_command(arg As String)
        Assert.False(ShareManagerCommandTable.IsCommandLine(New String() {arg}))
    End Sub

    <Fact>
    Public Sub An_empty_command_line_is_not_a_command()
        Assert.False(ShareManagerCommandTable.IsCommandLine(New String() {}))
        Assert.False(ShareManagerCommandTable.IsCommandLine(Nothing))
    End Sub

    ' --- a verb reaches the same plan, and the same payload an older manager still understands ------------

    <Fact>
    Public Sub Each_verb_has_the_payload_of_the_spelling_it_replaces()
        Assert.Equal(Program.ShowWindowCommand, LegacyOf("show"))
        Assert.Equal(Program.PlainStartCommand, LegacyOf("start"))
        Assert.Equal("", LegacyOf("start", "--silent"))
        Assert.Equal("D:\Data", LegacyOf("share", "add", "D:\Data"))
        Assert.Equal(Program.AddResourceCommand, LegacyOf("resource", "add"))
        Assert.Equal(Program.AddResourceCameraCommand, LegacyOf("resource", "add", "--camera"))
        Assert.Equal("::fms-schedule::", LegacyOf("schedule", "open"))
        Assert.Equal("::fms-schedule::D:\Data", LegacyOf("schedule", "open", "--folder", "D:\Data"))
        Assert.Equal(Program.ShowWindowCommand, LegacyOf("broadcast", "open"))
        Assert.Equal("::fms-broadcast::D:\Media", LegacyOf("broadcast", "open", "--path", "D:\Media"))
        Assert.Equal(Program.ClipboardSendCommand, LegacyOf("clipboard", "send"))
        Assert.Equal(Program.ClipboardGetCommand, LegacyOf("clipboard", "get"))
    End Sub

    <Fact>
    Public Sub A_verb_with_no_old_spelling_forwards_nothing_to_an_older_manager()
        Assert.Equal("", LegacyOf("status"))
        Assert.Equal("", LegacyOf("quit"))
        Assert.Equal("", LegacyOf("version"))
        Assert.Equal("", LegacyOf("commands"))
    End Sub

    <Fact>
    Public Sub A_verb_sets_the_same_plan_fields_the_spelling_sets()
        Dim silent As LaunchPlan = LaunchArguments.FromCommand(ParseOk("start", "--silent"), "")
        Assert.True(silent.SilentTray)
        Dim camera As LaunchPlan = LaunchArguments.FromCommand(ParseOk("resource", "add", "--camera"), "")
        Assert.True(camera.AddResourceCameraRequested)
        Assert.True(camera.WindowRequested)
        Dim share As LaunchPlan = LaunchArguments.FromCommand(ParseOk("share", "add", "D:\Data"), "D:\Data")
        Assert.Equal("D:\Data", share.Folder)
        Assert.False(share.WindowRequested)
        Dim send As LaunchPlan = LaunchArguments.FromCommand(ParseOk("clipboard", "send"), "")
        Assert.True(send.ClipboardSendRequested)
        Assert.True(send.ClipboardRequested)
    End Sub

    ' --- a folder or path a command carries ---------------------------------------------------------------

    <Fact>
    Public Sub A_relative_folder_is_read_against_the_working_directory_of_the_sender()
        Assert.Equal("D:\Work\Photos", LaunchArguments.ResolveFolder("Photos", "D:\Work"))
        Assert.Equal("D:\x", LaunchArguments.ResolveFolder("D:\x\", "C:\"))
        Assert.Equal("\\server\share\dir", LaunchArguments.ResolveFolder("\\server\share\dir", ""))
    End Sub

    <Theory>
    <InlineData("")>
    <InlineData("D:\a*")>
    <InlineData("D:\a|b")>
    <InlineData("\\.\pipe\x")>
    <InlineData("D:\up\..\x")>
    Public Sub An_unacceptable_folder_is_refused(raw As String)
        Assert.Equal("", LaunchArguments.ResolveFolder(raw, "D:\Work"))
    End Sub

    <Fact>
    Public Sub A_relative_folder_without_a_usable_working_directory_is_refused()
        Assert.Equal("", LaunchArguments.ResolveFolder("Photos", ""))
        Assert.Equal("", LaunchArguments.ResolveFolder("Photos", "relative\dir"))
    End Sub

    <Fact>
    Public Sub A_bad_folder_names_the_option_the_person_typed_wrong()
        Dim bad As String = Nothing
        Assert.Equal("", LaunchArguments.TargetOf(ParseOk("share", "add", "D:\a*"), "D:\Work", bad))
        Assert.Equal("folder", bad)
        Assert.Equal("", LaunchArguments.TargetOf(ParseOk("schedule", "open", "--folder", "rel"), "", bad))
        Assert.Equal("--folder", bad)
        Assert.Equal("", LaunchArguments.TargetOf(ParseOk("broadcast", "open", "--path", "D:\up\..\x"), "D:\Work", bad))
        Assert.Equal("--path", bad)
    End Sub

    <Fact>
    Public Sub A_parent_step_in_a_relative_folder_is_the_senders_own_and_is_resolved_before_the_check()
        ' "..\Photos" typed in D:\Work means D:\Photos, as in any shell; an ABSOLUTE path that still carries ".." is refused.
        Dim bad As String = Nothing
        Assert.Equal("D:\Photos", LaunchArguments.TargetOf(ParseOk("share", "add", "..\Photos"), "D:\Work", bad))
        Assert.Null(bad)
    End Sub

    <Fact>
    Public Sub An_optional_folder_that_was_not_given_is_no_fault()
        Dim bad As String = "x"
        Assert.Equal("", LaunchArguments.TargetOf(ParseOk("schedule", "open"), "D:\Work", bad))
        Assert.Null(bad)
        Assert.Equal("", LaunchArguments.TargetOf(ParseOk("broadcast", "open"), "D:\Work", bad))
        Assert.Null(bad)
        Assert.Equal("", LaunchArguments.TargetOf(ParseOk("status"), "D:\Work", bad))
        Assert.Null(bad)
    End Sub

    ' --- the proposal verdict -----------------------------------------------------------------------------

    <Fact>
    Public Sub The_proposal_token_says_which_of_four_things_became_of_the_folder()
        Assert.Equal("queued", ShareManagerCommandTable.ProposalToken(True, False, False))
        Assert.Equal("duplicate", ShareManagerCommandTable.ProposalToken(False, True, False))
        Assert.Equal("already-shared", ShareManagerCommandTable.ProposalToken(False, False, True))
        Assert.Equal("full", ShareManagerCommandTable.ProposalToken(False, False, False))
        Assert.Equal("already-shared", ShareManagerCommandTable.ProposalToken(True, True, True))
    End Sub

    <Fact>
    Public Sub Every_proposal_token_has_a_sentence()
        For Each token As String In {ShareManagerCommandTable.ProposalQueued, ShareManagerCommandTable.ProposalDuplicate,
                                     ShareManagerCommandTable.ProposalAlreadyShared, ShareManagerCommandTable.ProposalFull}
            Assert.False(String.IsNullOrWhiteSpace(ShareManagerCommandText.ForProposal(token)))
        Next
    End Sub

    ' --- rules 10, 12, 13: the decision of the running manager --------------------------------------------

    <Theory>
    <InlineData("status")>
    <InlineData("show")>
    <InlineData("quit")>
    <InlineData("start")>
    <InlineData("resource add")>
    <InlineData("schedule open")>
    <InlineData("broadcast open")>
    <InlineData("exchange status")>
    Public Sub A_safe_verb_runs_with_the_setting_off(verb As String)
        Dim d As KitCommandTestSupport.DispatchOutcome = Decide(Req(verb), restrictedAllowed:=False)
        Assert.Null(d.RefusalReason)
        Assert.NotNull(d.Parsed)
    End Sub

    <Theory>
    <InlineData("share add", "D:\Data")>
    <InlineData("clipboard send", Nothing)>
    <InlineData("clipboard get", Nothing)>
    <InlineData("share list", Nothing)>
    <InlineData("schedule list", Nothing)>
    <InlineData("schedule remove", "op-1")>
    <InlineData("schedule run", "--all")>
    <InlineData("schedule history", Nothing)>
    <InlineData("exchange devices", Nothing)>
    <InlineData("exchange sign-out", "--yes")>
    Public Sub A_gated_verb_from_a_command_line_is_refused_with_the_setting_off(verb As String, arg As String)
        Dim args As String() = If(arg Is Nothing, Nothing, New String() {arg})
        Dim d As KitCommandTestSupport.DispatchOutcome = Decide(Req(verb, args:=args), restrictedAllowed:=False)
        Assert.Equal(AppCommandReason.SwitchOff, d.RefusalReason)
        Assert.Equal(AppExitCode.Permission, KitCommandTestSupport.ExitOf(d.RefusalReason))
        Assert.Null(d.Parsed)
    End Sub

    <Theory>
    <InlineData("share add", "D:\Data")>
    <InlineData("clipboard send", Nothing)>
    <InlineData("clipboard get", Nothing)>
    <InlineData("share list", Nothing)>
    <InlineData("schedule list", Nothing)>
    <InlineData("schedule remove", "op-1")>
    <InlineData("schedule run", "--all")>
    <InlineData("schedule history", Nothing)>
    <InlineData("exchange devices", Nothing)>
    Public Sub A_gated_verb_runs_with_the_setting_on(verb As String, arg As String)
        Dim args As String() = If(arg Is Nothing, Nothing, New String() {arg})
        Assert.Null(Decide(Req(verb, args:=args), restrictedAllowed:=True).RefusalReason)
        ' No sibling exemption exists (APP-COMMANDS 0.2 item T.1: a window message cannot prove its sender,
        ' so a receiver reads every request as `cli` and the gate never looks at the origin) - a line that
        ' claims "sibling" is gated like any other; ShareManagerCommandsConformanceTests pins the parsing half.
        Assert.Equal(AppCommandReason.SwitchOff, Decide(Req(verb, origin:="sibling", args:=args), restrictedAllowed:=False).RefusalReason)
    End Sub

    <Fact>
    Public Sub An_unknown_verb_a_newer_schema_a_missing_folder_and_an_elevation_gap_are_refused_with_their_reason()
        Assert.Equal(AppCommandReason.UnknownVerb, Decide(Req("share frobnicate"), True).RefusalReason)
        Assert.Equal(AppCommandReason.Schema, Decide(Req("show", schema:=2), True).RefusalReason)
        ' A required positional that is missing is the parser's refusal, before the gate is looked at.
        Dim missing As KitCommandTestSupport.DispatchOutcome = Decide(Req("share add"), restrictedAllowed:=False)
        Assert.NotNull(missing.Refusal)
        Assert.Equal(AppCommandReason.BadArgument, missing.RefusalReason)
        Assert.Equal(AppCommandReason.Elevation, Decide(Req("show"), True, receiverElevated:=True).RefusalReason)
        Assert.Null(Decide(Req("show", callerElevated:=True), True, receiverElevated:=True).RefusalReason)
    End Sub

    <Fact>
    Public Sub Busy_is_answered_busy_except_for_the_verbs_that_ignore_it()
        Assert.Equal(AppCommandReason.Busy, Decide(Req("show"), True, busy:=True).RefusalReason)
        Assert.Equal(AppCommandReason.Busy, Decide(Req("quit"), True, busy:=True).RefusalReason)
        Assert.Equal(AppCommandReason.Busy, Decide(Req("clipboard send"), True, busy:=True).RefusalReason)
        Assert.True(ShareManagerCommandTable.IgnoresBusy("status"))
        Assert.True(ShareManagerCommandTable.IgnoresBusy("share add"))
        ' The observe verbs (ticket L0319, L0345) only read, so a question that is open does not hide their answer.
        Assert.True(ShareManagerCommandTable.IgnoresBusy("share list"))
        Assert.True(ShareManagerCommandTable.IgnoresBusy("share peer-copy-status"))
        Assert.True(ShareManagerCommandTable.IgnoresBusy("share peer-copy-cancel"))
        Assert.False(ShareManagerCommandTable.IgnoresBusy("share peer-copy-start"))
        Assert.True(ShareManagerCommandTable.IgnoresBusy("disk list"))
        Assert.True(ShareManagerCommandTable.IgnoresBusy("broadcast list"))
        Assert.True(ShareManagerCommandTable.IgnoresBusy("schedule list"))
        Assert.True(ShareManagerCommandTable.IgnoresBusy("schedule history"))
        Assert.True(ShareManagerCommandTable.IgnoresBusy("exchange status"))
        Assert.True(ShareManagerCommandTable.IgnoresBusy("exchange devices"))
        Assert.True(ShareManagerCommandTable.IgnoresBusy("setup status"))
        Assert.False(ShareManagerCommandTable.IgnoresBusy("exchange device-remove"))
        Assert.False(ShareManagerCommandTable.IgnoresBusy("exchange password-change"))
        Assert.False(ShareManagerCommandTable.IgnoresBusy("exchange account-delete"))
        Assert.False(ShareManagerCommandTable.IgnoresBusy("exchange pairing-code"))
        Assert.False(ShareManagerCommandTable.IgnoresBusy("setup grant"))
        Assert.False(ShareManagerCommandTable.IgnoresBusy("setup ticket-receive"))
        Assert.False(ShareManagerCommandTable.IgnoresBusy("show"))
        Assert.False(ShareManagerCommandTable.IgnoresBusy("quit"))
        Assert.False(ShareManagerCommandTable.IgnoresBusy("clipboard get"))
        Assert.False(ShareManagerCommandTable.IgnoresBusy("schedule add"))
        Assert.False(ShareManagerCommandTable.IgnoresBusy("schedule remove"))
        Assert.False(ShareManagerCommandTable.IgnoresBusy("schedule run"))
    End Sub

    <Fact>
    Public Sub The_log_line_of_a_command_carries_no_folder()
        Dim request As AppCommandRequest = Req("share add", args:=New String() {"D:\Private\Photos"})
        Dim line As String = AppCommandsProtocol.DescribeForLog(request, AppCommandsProtocol.DoneResponse(request.RequestId, "x"))
        Assert.DoesNotContain("Private", line, StringComparison.Ordinal)
        Assert.DoesNotContain("D:\", line, StringComparison.Ordinal)
        Assert.Contains("share add", line, StringComparison.Ordinal)
    End Sub

    ' --- an older manager does not know the command tag --------------------------------------------------

    <Fact>
    Public Sub An_older_manager_reads_the_command_tag_as_not_ours_and_answers_zero()
        Assert.Equal(SenderGeneration.Unknown, ActivationSender.Classify(New IntPtr(ShareManagerCommandClient.Tag)))
        ' The program's own wake is still tagged as before, and the pre-tag generation is untouched.
        Assert.Equal(SenderGeneration.Tagged, ActivationSender.Classify(New IntPtr(CopyDataTransport.CompanionTag)))
        Assert.Equal(SenderGeneration.LegacyUntagged, ActivationSender.Classify(IntPtr.Zero))
    End Sub

    ' --- the clipboard verbs' outcome ---------------------------------------------------------------------

    <Theory>
    <InlineData("Sent", "sent", 0)>
    <InlineData("SentViaDrive", "sent", 0)>
    <InlineData("ReceivedValue", "received", 0)>
    <InlineData("ReceivedFile", "received", 0)>
    <InlineData("ReceivedValueViaDrive", "received", 0)>
    <InlineData("ReceivedFileViaDrive", "received", 0)>
    <InlineData("NothingToSend", "empty", 11)>
    <InlineData("ServerEmpty", "empty", 11)>
    <InlineData("EmptyViaDrive", "empty", 11)>
    <InlineData("JoinedLater", "empty", 11)>
    <InlineData("NoServer", "no-account", 11)>
    <InlineData("NotOffered", "no-account", 11)>
    <InlineData("DriveSignedOut", "no-account", 11)>
    <InlineData("OperationUnderWay", "busy", 11)>
    <InlineData("ClipboardBusy", "busy", 11)>
    <InlineData("TooLarge", "too-large", 13)>
    <InlineData("OverServerLimit", "too-large", 13)>
    <InlineData("OverDriveLimit", "too-large", 13)>
    <InlineData("DriveFull", "no-room", 13)>
    <InlineData("DriveDailyLimit", "no-room", 13)>
    <InlineData("DriveOffline", "no-answer", 15)>
    <InlineData("DriveUnavailable", "no-answer", 15)>
    <InlineData("Cancelled", "cancelled", 1)>
    <InlineData("PlaceFailed", "failed", 1)>
    <InlineData("SaveFailed", "failed", 1)>
    <InlineData("Incomplete", "failed", 1)>
    <InlineData("SealedFailed", "failed", 1)>
    Public Sub Each_result_line_has_one_token_and_one_exit_code(codeName As String, token As String, exitCode As Integer)
        ' The enum is Friend, so the case names it by member name and the public method exposes no internal type.
        Dim code As ClipboardLineCode = DirectCast([Enum].Parse(GetType(ClipboardLineCode), codeName), ClipboardLineCode)
        Dim outcome As ShareManagerClipboardOutcome = ShareManagerClipboardOutcome.OfLine(New ClipboardLine(code), 5L)
        Assert.Equal(token, outcome.Token)
        Assert.Equal(exitCode, outcome.ExitCode)
        Assert.True(AppExitCode.IsKnown(outcome.ExitCode))
        Assert.False(String.IsNullOrWhiteSpace(outcome.Text))
    End Sub

    <Fact>
    Public Sub Every_result_line_code_maps_to_a_token_of_the_closed_set_and_a_known_exit_code()
        ' A new ClipboardLineCode member without a row lands on "failed" (exit 1) rather than on a token nobody documented.
        Dim closed As String() = {"sent", "received", "empty", "no-account", "busy", "too-large", "no-room", "no-answer", "cancelled", "failed"}
        For Each value As Object In [Enum].GetValues(GetType(ClipboardLineCode))
            Dim outcome As ShareManagerClipboardOutcome = ShareManagerClipboardOutcome.OfLine(New ClipboardLine(DirectCast(value, ClipboardLineCode)), 1L)
            Assert.True(Array.IndexOf(closed, outcome.Token) >= 0, value.ToString() & " -> " & outcome.Token)
            Assert.True(AppExitCode.IsKnown(outcome.ExitCode))
        Next
    End Sub

    <Fact>
    Public Sub An_unreachable_server_is_no_answer_and_another_failure_is_failed()
        Dim unreachable As ShareManagerClipboardOutcome = ShareManagerClipboardOutcome.OfLine(
            New ClipboardLine(ClipboardLineCode.Failure, "srv", ConnectionDiagnosisMessages.UnreachableServer.Code), 0L)
        Assert.Equal("no-answer", unreachable.Token)
        Assert.Equal(AppExitCode.Network, unreachable.ExitCode)
        Dim unanswered As ShareManagerClipboardOutcome = ShareManagerClipboardOutcome.OfLine(
            New ClipboardLine(ClipboardLineCode.Failure, "srv", ConnectionDiagnosisMessages.Unanswered.Code), 0L)
        Assert.Equal("no-answer", unanswered.Token)
        Dim tls As ShareManagerClipboardOutcome = ShareManagerClipboardOutcome.OfLine(
            New ClipboardLine(ClipboardLineCode.Failure, "srv", ConnectionDiagnosisMessages.TlsFailed.Code), 0L)
        Assert.Equal("failed", tls.Token)
        Assert.Equal(AppExitCode.Failed, tls.ExitCode)
    End Sub

    <Fact>
    Public Sub The_byte_count_rides_only_with_a_success()
        Assert.Equal(5L, ShareManagerClipboardOutcome.OfLine(New ClipboardLine(ClipboardLineCode.Sent), 5L).Bytes)
        Assert.Equal(7L, ShareManagerClipboardOutcome.OfLine(New ClipboardLine(ClipboardLineCode.ReceivedValue), 7L).Bytes)
        Assert.Equal(0L, ShareManagerClipboardOutcome.OfLine(New ClipboardLine(ClipboardLineCode.NothingToSend), 5L).Bytes)
        Assert.Equal(0L, ShareManagerClipboardOutcome.OfLine(New ClipboardLine(ClipboardLineCode.TooLarge), 5L).Bytes)
        Assert.Equal(0L, ShareManagerClipboardOutcome.OfLine(New ClipboardLine(ClipboardLineCode.Sent), -3L).Bytes)
    End Sub

    <Fact>
    Public Sub A_send_to_several_servers_is_done_when_one_stored_it()
        Dim lines As New List(Of ClipboardLine) From {New ClipboardLine(ClipboardLineCode.NoServer), New ClipboardLine(ClipboardLineCode.Sent, "b")}
        Dim outcome As ShareManagerClipboardOutcome = ShareManagerClipboardOutcome.Of(New ClipboardRunResult(lines, True), 12L)
        Assert.Equal("sent", outcome.Token)
        Assert.Equal(AppExitCode.Done, outcome.ExitCode)
        Assert.Equal(12L, outcome.Bytes)
    End Sub

    <Fact>
    Public Sub A_run_that_stored_nothing_is_judged_by_its_first_line()
        Dim lines As New List(Of ClipboardLine) From {New ClipboardLine(ClipboardLineCode.TooLarge)}
        Dim outcome As ShareManagerClipboardOutcome = ShareManagerClipboardOutcome.Of(New ClipboardRunResult(lines, False), 12L)
        Assert.Equal("too-large", outcome.Token)
        Assert.Equal(AppExitCode.Resources, outcome.ExitCode)
        Dim none As ShareManagerClipboardOutcome = ShareManagerClipboardOutcome.Of(New ClipboardRunResult(New List(Of ClipboardLine)(), False), 0L)
        Assert.Equal("failed", none.Token)
        Assert.Equal(AppExitCode.Failed, none.ExitCode)
        Assert.Equal("failed", ShareManagerClipboardOutcome.Of(Nothing, 0L).Token)
    End Sub

    <Fact>
    Public Sub A_success_answers_done_with_the_token_and_the_byte_count_that_survive_a_round_trip()
        Dim outcome As ShareManagerClipboardOutcome = ShareManagerClipboardOutcome.OfLine(New ClipboardLine(ClipboardLineCode.Sent), 5L)
        Dim response As Sza.AppCommandsKit.AppCommandResponse = outcome.ToResponse("id-1", outcome.Text)
        Assert.Equal(AppCommandStatus.Done, response.Status)
        Assert.Equal(AppExitCode.Done, response.ExitCode)
        Dim back As Sza.AppCommandsKit.AppCommandResponse = Nothing
        Assert.True(AppCommandsProtocol.TryReadResponse(AppCommandsProtocol.WriteResponseLine(response), back))
        Assert.Equal("sent", AppCommandsProtocol.GetString(back.Data, "outcome"))
        Assert.Equal(5, AppCommandsProtocol.GetInt(back.Data, "bytes", -1))
    End Sub

    <Fact>
    Public Sub Nothing_to_move_is_busy_with_exit_11_and_every_other_failure_keeps_its_token()
        Dim empty As Sza.AppCommandsKit.AppCommandResponse = ShareManagerClipboardOutcome.OfLine(New ClipboardLine(ClipboardLineCode.ServerEmpty), 0L).ToResponse("id-2", "m")
        Assert.Equal(AppCommandStatus.Busy, empty.Status)
        Assert.Equal(AppExitCode.NotReady, empty.ExitCode)
        Assert.Equal(AppCommandReason.Busy, empty.Reason)
        Assert.Equal("empty", AppCommandsProtocol.GetString(empty.Data, "outcome"))
        Dim large As Sza.AppCommandsKit.AppCommandResponse = ShareManagerClipboardOutcome.OfLine(New ClipboardLine(ClipboardLineCode.TooLarge), 0L).ToResponse("id-3", "m")
        Assert.Equal(AppCommandStatus.Failed, large.Status)
        Assert.Equal(AppExitCode.Resources, large.ExitCode)
        Assert.Null(large.Reason)
        Assert.Equal("too-large", AppCommandsProtocol.GetString(large.Data, "outcome"))
    End Sub

    ' --- the words ------------------------------------------------------------------------------------------

    <Fact>
    Public Sub The_not_running_sentence_names_the_share_manager_and_not_the_viewer()
        Dim text As String = ShareManagerCommandText.ForReason(AppCommandReason.NotRunning)
        Assert.Contains(ProductNames.ShareManager, text, StringComparison.Ordinal)
    End Sub

    <Fact>
    Public Sub The_alias_objects_say_what_a_spelling_implies_which_give_no_answer_and_only_the_plain_start_is_legacy()
        ' APP-COMMANDS 0.2 item E; 0.4 item AA makes the plain start the one spelling marked legacy.
        Dim m As AppCommandManifest = ShareManagerCommandTable.Build()
        Assert.Equal(New String() {"--silent"}, KitCommandTestSupport.AliasOf(m.Find("start"), "--tray").Implies)
        Assert.Equal(New String() {"--camera"}, KitCommandTestSupport.AliasOf(m.Find("resource add"), "--add-resource-camera").Implies)
        Assert.False(KitCommandTestSupport.AliasOf(m.Find("clipboard get"), "::fms-clipboard-get::").Answers)
        Assert.False(KitCommandTestSupport.AliasOf(m.Find("show"), "--show").Answers)
        Assert.True(KitCommandTestSupport.AliasOf(m.Find("show"), "").Legacy)
        For Each spec As AppManifestCommand In m.Commands
            Assert.Equal(String.Equals(spec.Name, "show", StringComparison.Ordinal), KitCommandTestSupport.HasLegacyAlias(spec))
        Next
        Dim json As String = KitCommandTestSupport.ManifestLine(m.Find("start"))
        Assert.Contains("{""spelling"":""--tray"",""implies"":[""--silent""],""answers"":false}", json)
    End Sub

    ' --- 10-G2: show --page, quit, broadcast open ------------------------------------------------------------

    <Fact>
    Public Sub Show_page_enum_matches_ShareLanding_PageIds_and_rejects_unknown_page_with_exit_10()
        Dim m As AppCommandManifest = ShareManagerCommandTable.Build()
        Dim showSpec As AppManifestCommand = m.Find("show")
        Dim pageArg As AppManifestArg = showSpec.Args.FirstOrDefault(Function(a) a.Name = "page")
        Assert.NotNull(pageArg)
        Assert.Equal("enum", pageArg.Kind)
        Assert.False(pageArg.Required)
        Assert.Equal(ShareLanding.PageIds, pageArg.Values)
        Assert.True(showSpec.ExitCodes.Exists(Function(e) e.Code = 10))

        Dim parsed As AppParsedCommand = ParseOk("show", "--page", "scheduled")
        Assert.Equal("scheduled", parsed.Value("page"))
        Dim plan As LaunchPlan = LaunchArguments.FromCommand(parsed, "")
        Assert.True(plan.WindowRequested)
        Assert.Equal("scheduled", plan.PageId)

        Dim offeredParsed As AppParsedCommand = ParseOk("show", "--page", "offered-screen")
        Assert.Equal("offered-screen", offeredParsed.Value("page"))
        Dim offeredPlan As LaunchPlan = LaunchArguments.FromCommand(offeredParsed, "")
        Assert.True(offeredPlan.WindowRequested)
        Assert.Equal("offered-screen", offeredPlan.PageId)

        Dim badParsed As AppParsedCommand = Nothing
        Dim refusal As AppCommandRefusal = KitCommandTestSupport.ParseWords({"show", "--page", "nonsense"}, m, badParsed)
        Assert.NotNull(refusal)
        Assert.Equal(AppCommandReason.BadArgument, refusal.Reason)
        Assert.Equal(10, AppCommandsProtocol.ReasonResponse("req-1", refusal.Reason, "bad").ExitCode)
    End Sub

    <Fact>
    Public Sub CheckInstalledForPage_returns_target_missing_exit_11_when_component_is_absent()
        Dim noScheduling As New LandingFacts()
        noScheduling.Installed.Add(ShareLanding.PartSharing)
        Dim refused As Sza.AppCommandsKit.AppCommandResponse = ShareManagerScheduleCli.CheckInstalledForPage("r1", "scheduled", noScheduling)
        Assert.NotNull(refused)
        Assert.Equal(AppCommandReason.TargetMissing, refused.Reason)
        Assert.Equal(11, refused.ExitCode)

        Dim refusedJump As Sza.AppCommandsKit.AppCommandResponse = ShareManagerScheduleCli.CheckInstalledForPage("r2", "jump-scheduled", noScheduling)
        Assert.NotNull(refusedJump)
        Assert.Equal(AppCommandReason.TargetMissing, refusedJump.Reason)

        Assert.Null(ShareManagerScheduleCli.CheckInstalledForPage("r3", "overview", noScheduling))
        Assert.Null(ShareManagerScheduleCli.CheckInstalledForPage("r4", "folders", noScheduling))
        Assert.Null(ShareManagerScheduleCli.CheckInstalledForPage("r5", "offered-screen", noScheduling))

        Dim noSharing As New LandingFacts()
        noSharing.Installed.Add(ShareLanding.PartScheduling)
        Dim refusedOffered As Sza.AppCommandsKit.AppCommandResponse = ShareManagerScheduleCli.CheckInstalledForPage("r6", "offered-screen", noSharing)
        Assert.NotNull(refusedOffered)
        Assert.Equal(AppCommandReason.TargetMissing, refusedOffered.Reason)
        Assert.Equal(11, refusedOffered.ExitCode)
    End Sub

    <Fact>
    Public Sub Quit_and_broadcast_open_summaries_reflect_10_G2_behaviour()
        Dim m As AppCommandManifest = ShareManagerCommandTable.Build()
        Assert.Contains("without the question", m.Find("quit").Summary, StringComparison.Ordinal)
        Assert.Contains("broadcasts page", m.Find("broadcast open").Summary, StringComparison.Ordinal)
    End Sub

    <Fact>
    Public Sub Quit_accepts_stop_sharing_and_exit_text_distinguishes_running_and_stopped_worker()
        Dim m As AppCommandManifest = ShareManagerCommandTable.Build()
        Dim quitSpec As AppManifestCommand = m.Find("quit")
        Dim stopArg As AppManifestArg = KitCommandTestSupport.OptionOf(quitSpec, "stop-sharing")
        Assert.NotNull(stopArg)
        Assert.Equal("bool", stopArg.Kind)
        Assert.False(stopArg.Required)
        Assert.Equal({"foldersOpen", "sharingStopped"}, quitSpec.Returns.ConvertAll(Function(r) r.Name).ToArray())

        Dim parsed As AppParsedCommand = ParseOk("quit", "--stop-sharing")
        Assert.True(parsed.Flag("stop-sharing"))

        Dim saved As String = Localization.CurrentCode
        Try
            Localization.CurrentCode = "ru"
            Assert.Contains("открыты", ShareManagerCommandText.Closed(foldersOpen:=True))
            Assert.Contains("закрыты", ShareManagerCommandText.Closed(foldersOpen:=False))
            Assert.Equal(ShareManagerCommandText.Closed(False), ShareManagerCommandText.Closed())

            Localization.CurrentCode = "en"
            Assert.Contains("stayed open", ShareManagerCommandText.Closed(foldersOpen:=True))
            Assert.Contains("closed", ShareManagerCommandText.Closed(foldersOpen:=False))
        Finally
            Localization.CurrentCode = saved
        End Try
    End Sub

End Class
