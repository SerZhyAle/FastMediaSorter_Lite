Option Strict On

Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Text
Imports FastMediaSorterCompanion
Imports FastMediaSorterCompanion.AppCommands
Imports Sza.AppCommandsKit
Imports Xunit

''' <summary>
''' Ticket L0320, contract APP-COMMANDS 0.1 section 4: the cases C1 to C13, one fact (or, for C10, one fact per cold-start
''' mode) each, for the Share Manager. Every fact is the decision half of its case - what the shared library, the program's
''' command table and the client's own text promise, held without a window or a second process. The process half (two real
''' processes, a real window and tray count) is <c>tests/Integration/AppCommandScenes.ps1</c>; C5 and C9 are manual rungs by the
''' contract itself and their pure halves are here.
''' </summary>
Public Class ShareManagerCommandsConformanceTests

    Private Shared Function Manifest() As AppCommandManifest
        Return ShareManagerCommandTable.Build()
    End Function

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

    Private Shared Function Client() As String
        Return TextOf("src", "FastMediaSorterCompanion", "ShareManagerCommandClient.vb")
    End Function

    ''' <summary>The part of a source text from the first occurrence of the start marker up to the first occurrence of the end
    ''' marker after it (to the end when that is not found); empty when the start marker is not there.</summary>
    Private Shared Function Slice(text As String, startMarker As String, endMarker As String) As String
        Dim at As Integer = text.IndexOf(startMarker, StringComparison.Ordinal)
        If at < 0 Then Return String.Empty
        Dim stop_ As Integer = text.IndexOf(endMarker, at + startMarker.Length, StringComparison.Ordinal)
        If stop_ < 0 Then stop_ = text.Length
        Return text.Substring(at, stop_ - at)
    End Function

    Private Shared Function ScratchFolder() As String
        Dim dir As String = Path.Combine(Path.GetTempPath(), "fms-appcommands-conformance", Guid.NewGuid().ToString("N"))
        Directory.CreateDirectory(dir)
        Return dir
    End Function

    Private Shared Function Req(command As String, Optional origin As String = "cli", Optional callerElevated As Boolean = False,
                                Optional args As IEnumerable(Of String) = Nothing) As AppCommandRequest
        Return KitCommandTestSupport.NewRequest(command, origin, callerElevated, args:=args)
    End Function

    ''' <summary>The shortest argument list the parser accepts for a verb.</summary>
    Private Shared Function ValidArgs(spec As AppManifestCommand) As List(Of String)
        Dim result As New List(Of String)()
        ' Item R.4: the first member of each oneOf group stands in for the group.
        Dim chosen As New HashSet(Of String)(StringComparer.Ordinal)
        For Each g As String() In spec.OneOf
            chosen.Add(g(0))
        Next
        For Each a As AppManifestArg In spec.Args
            If Not a.Required AndAlso Not chosen.Contains(a.Name) Then Continue For
            Dim sample As String = If(String.Equals(a.Kind, "int", StringComparison.Ordinal), "1", "x")
            If a.Values IsNot Nothing AndAlso a.Values.Count > 0 Then sample = a.Values(0)
            If a.Positional Then
                result.Add(sample)
            Else
                result.Add("--" & a.Name)
                If Not String.Equals(a.Kind, "bool", StringComparison.Ordinal) Then result.Add(sample)
            End If
        Next
        Return result
    End Function

    Private Shared Function Decide(spec As AppManifestCommand, restrictedAllowed As Boolean, busy As Boolean) As KitCommandTestSupport.DispatchOutcome
        Return KitCommandTestSupport.Decide(Req(spec.Name, args:=ValidArgs(spec)), restrictedAllowed, busy, False)
    End Function

    Private Shared Function CallerAnswers(name As String) As Boolean
        ' The `antivirus *` verbs (APP-COMMANDS section 22, FMSWIN-1474) are never forwarded: no window, no setting, no manager.
        Return String.Equals(name, "commands", StringComparison.Ordinal) OrElse String.Equals(name, "version", StringComparison.Ordinal) OrElse
               name.StartsWith("antivirus ", StringComparison.Ordinal)
    End Function

    ' --- C1 ------------------------------------------------------------------------------------------

    <Fact>
    Public Sub C1_commands_json_is_the_manifest_of_the_table_and_starts_no_window()
        Dim m As AppCommandManifest = Manifest()
        Dim spec As AppManifestCommand = m.Find("commands")
        Assert.Equal("oneshot", spec.ColdStart)
        Assert.Equal(AppCommandRisk.Safe, spec.Risk)
        Assert.True(String.Equals(m.ToJson(AppManifestWriteOptions.Default), TextOf("docs", "cli-commands.share-manager.json"), StringComparison.Ordinal),
                    "docs/cli-commands.share-manager.json differs from what commands --json prints")
        Dim root As AppJsonValue = Nothing
        Assert.True(AppJson.TryParse(m.ToJson(AppManifestWriteOptions.Default), root))
        Assert.Equal(1, AppCommandsProtocol.GetInt(root, "schemaVersion", 0))
        Assert.Equal("FastMediaSorterCompanion.exe", root.TextOf("exe"))
        For Each member As String In {"schemaVersion", "product", "exe", "cliVersion", "commands"}
            Assert.True(root.Find(member) IsNot Nothing, "the manifest lacks " & member)
        Next
        ' No window, no tray, no mutex: the verb is answered before any delivery, and the whole decision is taken before the mutex.
        Dim text As String = Client()
        Dim block As String = Slice(text, "Case ""commands""", "Case ""version""")
        Assert.True(block.Length > 0, "the commands case is not in the client")
        Assert.Contains("ToJson(AppManifestWriteOptions.Default)", block)
        Assert.Contains("Return True", block)
        Assert.DoesNotContain("TrayContext", block)
        Assert.DoesNotContain("Mutex", block)
        Assert.True(text.IndexOf("Case ""commands""", StringComparison.Ordinal) < text.IndexOf("Deliver(request)", StringComparison.Ordinal))
        Dim program As String = TextOf("src", "FastMediaSorterCompanion", "Program.vb")
        Dim callAt As Integer = program.IndexOf("ShareManagerCommandClient.TryRun(", StringComparison.Ordinal)
        Dim mutexAt As Integer = program.IndexOf("Sza.ActivationKit.SingleInstanceLock.TryAcquire(MutexName,", StringComparison.Ordinal)
        Assert.True(callAt > 0 AndAlso mutexAt > callAt, "the command line is decided after the manager's mutex is taken")
    End Sub

    ' --- C2 ------------------------------------------------------------------------------------------

    <Fact>
    Public Sub C2_version_is_done_and_status_without_a_manager_is_exit_11_not_running()
        Dim m As AppCommandManifest = Manifest()
        Assert.Equal("oneshot", m.Find("version").ColdStart)
        Assert.Equal("refuse", m.Find("status").ColdStart)
        Dim done As AppCommandResponse = AppCommandsProtocol.DoneResponse("r", "26.11.14.0001")
        Assert.Equal(AppExitCode.Done, done.ExitCode)
        Dim none As AppCommandResponse = AppCommandsProtocol.ReasonResponse("r", AppCommandReason.NotRunning, "not running")
        Assert.Equal(11, none.ExitCode)
        Assert.Equal(AppCommandReason.NotRunning, none.Reason)
        Dim text As String = Client()
        Assert.Contains("ProductVersion", Slice(text, "Case ""version""", "End Select"))
        Dim cold As String = Slice(text, "Private Function ColdStart(", "Private Function RunClipboardAlone(")
        Dim refuse As String = Slice(cold, "Case Else" & vbLf & "                Return Emit(", "End Select")
        Assert.Contains("AppCommandReason.NotRunning", refuse)
        ' The sentence names this program, not the viewer.
        Assert.Contains(ProductNames.ShareManager, ShareManagerCommandText.ForReason(AppCommandReason.NotRunning))
    End Sub

    ' --- C3 ------------------------------------------------------------------------------------------

    <Fact>
    Public Sub C3_the_manager_takes_every_verb_and_the_caller_leaves_after_the_answer()
        For Each spec As AppManifestCommand In Manifest().Commands
            If CallerAnswers(spec.Name) Then Continue For
            Dim decision As KitCommandTestSupport.DispatchOutcome = Decide(spec, True, False)
            Assert.True(decision.RefusalReason Is Nothing, spec.Name & " was refused: " & decision.RefusalReason)
            Assert.Equal(spec.Name, decision.Parsed.Command.Name)
        Next
        ' A verb the person answers in a window says so: share add is answered once the proposal is shown.
        Assert.Equal("accepted", Manifest().Find("share add").Wait)
        Dim text As String = Client()
        Assert.Contains("CommandFiles.ReplyPathFor(ShareManagerCommandTable.ReplyFolder, requestId)", text)
        Dim tail As String = Slice(text, "Dim response As AppCommandResponse = WaitForReply(", "End Function")
        Assert.Contains("Emit(", tail)
        Assert.Contains("Return True", tail)
        Dim id As String = Guid.NewGuid().ToString("D")
        Assert.Equal(id, AppCommandsProtocol.DoneResponse(id, "m").RequestId)
    End Sub

    ' --- C4 ------------------------------------------------------------------------------------------

    <Fact>
    Public Sub C4_a_refused_request_runs_nothing_and_a_following_status_is_still_taken()
        Dim m As AppCommandManifest = Manifest()
        Dim chunk As New String("a"c, 30000)
        Dim refused As KitCommandTestSupport.DispatchOutcome() = {
            KitCommandTestSupport.Decide(Req("frobnicate"), True, False, False),
            KitCommandTestSupport.Decide(Req("status", args:={"--frob"}), True, False, False),
            KitCommandTestSupport.Decide(Req("status", args:={chunk, chunk, chunk}), True, False, False)}
        For Each d As KitCommandTestSupport.DispatchOutcome In refused
            Assert.Null(d.Parsed)
            Assert.Equal(AppExitCode.Usage, KitCommandTestSupport.ExitOf(d.RefusalReason))
        Next
        Assert.Equal(AppCommandReason.UnknownVerb, refused(0).RefusalReason)
        Assert.Equal(AppCommandReason.BadArgument, refused(1).RefusalReason)
        Assert.Equal(AppCommandReason.TooLarge, refused(2).RefusalReason)
        Dim after As KitCommandTestSupport.DispatchOutcome = KitCommandTestSupport.Decide(Req("status"), True, False, False)
        Assert.Null(after.RefusalReason)
        Assert.Equal("status", after.Parsed.Command.Name)
        Dim text As String = Client()
        Dim refusal As String = Slice(text, "If refusal IsNot Nothing Then", "End If")
        Assert.Contains("Return True", refusal)
        Assert.True(text.IndexOf("If refusal IsNot Nothing Then", StringComparison.Ordinal) < text.IndexOf("Deliver(request)", StringComparison.Ordinal))
    End Sub

    ' --- C5 (manual rung: a manager that pumps no messages; the bound and the mapping are facts) -------

    <Fact>
    Public Sub C5_a_manager_that_never_answers_is_given_up_inside_the_delivery_bound_as_exit_2()
        Assert.Equal(1000, CommandBounds.DeliveryMs)
        Assert.Equal(AppExitCode.NotProven, KitCommandTestSupport.ExitOf(AppCommandReason.Timeout))
        Assert.Equal(AppExitCode.NotReady, KitCommandTestSupport.ExitOf(AppCommandReason.Busy))
        Dim text As String = Client()
        Dim deliver As String = Slice(text, "Private Function Deliver(", "Private Function SendOnce(")
        Assert.Contains("CommandBounds.DeliveryMs - CInt(watch.ElapsedMilliseconds)", deliver)
        Assert.Contains("If remaining <= 0 Then Exit Do", deliver)
        Assert.Contains("SendOnce(hwnd, payload, remaining)", deliver)
        Dim sendOnce As String = Slice(text, "Private Function SendOnce(", "Private Function WaitForReply(")
        Assert.Contains("SMTO_ABORTIFHUNG", sendOnce)
        Assert.Contains("timeoutMs", sendOnce)
        Dim noAnswer As String = Slice(text, "Case Delivery.NoAnswer", "End Select")
        Assert.Contains("AppCommandReason.Timeout", noAnswer)
    End Sub

    ' --- C6 ------------------------------------------------------------------------------------------

    <Fact>
    Public Sub C6_a_modal_window_answers_busy_11_except_to_the_verbs_that_only_read_or_queue()
        Dim ignoring As Integer = 0
        For Each spec As AppManifestCommand In Manifest().Commands
            If CallerAnswers(spec.Name) Then Continue For
            If ShareManagerCommandTable.IgnoresBusy(spec.Name) Then
                ignoring += 1
                Continue For
            End If
            Dim decision As KitCommandTestSupport.DispatchOutcome = Decide(spec, True, True)
            Assert.Equal(AppCommandReason.Busy, decision.RefusalReason)
            Assert.Equal(AppExitCode.NotReady, KitCommandTestSupport.ExitOf(decision.RefusalReason))
            Assert.Equal(AppCommandStatus.Busy, KitCommandTestSupport.StatusOf(decision.RefusalReason))
            Assert.Null(decision.Parsed)
        Next
        Assert.True(ignoring > 0, "no verb ignores busy any more: the table of that exception is empty")
        Dim tray As String = TextOf("src", "FastMediaSorterCompanion", "TrayContext.AppCommands.vb")
        Dim busy As String = Slice(tray, "Private Function AppCommandBusy()", "End Function")
        Assert.True(busy.Length > 0, "AppCommandBusy is not in the tray context")
        Assert.Contains("f.Modal", busy)
        Assert.Contains("IsWpfModalBusy()", busy)
        Assert.Contains("ComponentDispatcher.IsThreadModal", tray)
        Assert.Contains("IsWindowEnabled", tray)
        Assert.Contains("AppCommandBusy() AndAlso Not ShareManagerCommandTable.IgnoresBusy(request.Command)", tray)
    End Sub

    <Fact>
    Public Sub C6_wpf_modal_busy_helper_detects_thread_modal_and_disabled_owner_handles()
        Assert.False(TrayContext.IsWpfModalBusy(Function() False, Function() Array.Empty(Of IntPtr)(), Function(h) True))
        Assert.False(TrayContext.IsWpfModalBusy(Function() False, Function() New IntPtr() {New IntPtr(101), New IntPtr(102)}, Function(h) True))
        Assert.True(TrayContext.IsWpfModalBusy(Function() True, Function() Array.Empty(Of IntPtr)(), Function(h) True))
        Assert.True(TrayContext.IsWpfModalBusy(Function() False, Function() New IntPtr() {New IntPtr(101), New IntPtr(202)}, Function(h) h <> New IntPtr(202)))
        Assert.False(TrayContext.IsWpfModalBusy(Function() False, Function() New IntPtr() {IntPtr.Zero}, Function(h) False))
        Assert.False(TrayContext.IsWpfModalBusy())
    End Sub

    <Fact>
    Public Sub C6_status_reports_not_ready_and_busy_11_when_modal_window_blocks_commands()
        Dim readyAnswer As AppCommandResponse = ShareManagerCommandTable.BuildStatusResponse(
            "req-ready", "26.12.25.2139", 4321, "FastMediaSorterCompanion.exe",
            busy:=False, workerAvailable:=True, sharing:=True,
            lastStartErrorKind:="", lastStartErrorPort:=0,
            acceptsRestrictedCommands:=True, listening:=False,
            readyMessage:="ready", busyMessage:="busy")
        Assert.Equal(AppExitCode.Done, readyAnswer.ExitCode)
        Assert.Equal(AppCommandStatus.Done, readyAnswer.Status)
        Assert.Null(readyAnswer.Reason)
        Assert.Equal("ready", readyAnswer.Message)
        Assert.NotNull(readyAnswer.Data)
        Assert.Equal("26.12.25.2139", AppCommandsProtocol.GetString(readyAnswer.Data, "version"))
        Assert.Equal(4321, AppCommandsProtocol.GetInt(readyAnswer.Data, "pid", 0))
        Assert.Equal("FastMediaSorterCompanion.exe", AppCommandsProtocol.GetString(readyAnswer.Data, "exe"))
        Assert.True(AppCommandsProtocol.GetBool(readyAnswer.Data, "ready", False))
        Assert.True(AppCommandsProtocol.GetBool(readyAnswer.Data, "workerAvailable", False))
        Assert.True(AppCommandsProtocol.GetBool(readyAnswer.Data, "sharing", False))
        Assert.Equal("", AppCommandsProtocol.GetString(readyAnswer.Data, "lastStartErrorKind"))
        Assert.Equal(0, AppCommandsProtocol.GetInt(readyAnswer.Data, "lastStartErrorPort", -1))
        Assert.True(AppCommandsProtocol.GetBool(readyAnswer.Data, "acceptsRestrictedCommands", False))
        Assert.False(AppCommandsProtocol.GetBool(readyAnswer.Data, "listening", True))

        Dim busyAnswer As AppCommandResponse = ShareManagerCommandTable.BuildStatusResponse(
            "req-busy", "26.12.25.2139", 4321, "FastMediaSorterCompanion.exe",
            busy:=True, workerAvailable:=True, sharing:=False,
            lastStartErrorKind:="in-use", lastStartErrorPort:=2222,
            acceptsRestrictedCommands:=False, listening:=True,
            readyMessage:="ready", busyMessage:="busy")
        Assert.Equal(AppExitCode.NotReady, busyAnswer.ExitCode)
        Assert.Equal(AppCommandStatus.Busy, busyAnswer.Status)
        Assert.Equal(AppCommandReason.Busy, busyAnswer.Reason)
        Assert.Equal("busy", busyAnswer.Message)
        Assert.NotNull(busyAnswer.Data)
        Assert.False(AppCommandsProtocol.GetBool(busyAnswer.Data, "ready", True))
        Assert.False(AppCommandsProtocol.GetBool(busyAnswer.Data, "sharing", True))
        Assert.Equal("in-use", AppCommandsProtocol.GetString(busyAnswer.Data, "lastStartErrorKind"))
        Assert.Equal(2222, AppCommandsProtocol.GetInt(busyAnswer.Data, "lastStartErrorPort", 0))
        Assert.False(AppCommandsProtocol.GetBool(busyAnswer.Data, "acceptsRestrictedCommands", True))
        Assert.True(AppCommandsProtocol.GetBool(busyAnswer.Data, "listening", False))

        Dim roundTrip As AppCommandResponse = Nothing
        Assert.True(AppCommandsProtocol.TryReadResponse(AppCommandsProtocol.WriteResponseLine(busyAnswer), roundTrip))
        Assert.Equal(AppExitCode.NotReady, roundTrip.ExitCode)
        Assert.Equal(AppCommandStatus.Busy, roundTrip.Status)
        Assert.Equal(AppCommandReason.Busy, roundTrip.Reason)
        Assert.False(AppCommandsProtocol.GetBool(roundTrip.Data, "ready", True))
        Assert.Equal("in-use", AppCommandsProtocol.GetString(roundTrip.Data, "lastStartErrorKind"))
        Assert.Equal(2222, AppCommandsProtocol.GetInt(roundTrip.Data, "lastStartErrorPort", 0))

        Dim normalized As AppCommandResponse = ShareManagerCommandTable.BuildStatusResponse(
            "req-norm", "26.12.25.2139", 4321, "FastMediaSorterCompanion.exe",
            busy:=False, workerAvailable:=False, sharing:=False,
            lastStartErrorKind:=Nothing, lastStartErrorPort:=-5,
            acceptsRestrictedCommands:=False, listening:=False,
            readyMessage:="ready", busyMessage:="busy")
        Assert.Equal("", AppCommandsProtocol.GetString(normalized.Data, "lastStartErrorKind"))
        Assert.Equal(0, AppCommandsProtocol.GetInt(normalized.Data, "lastStartErrorPort", -1))

        Dim tray As String = TextOf("src", "FastMediaSorterCompanion", "TrayContext.AppCommands.vb")
        Dim statusCase As String = Slice(tray, "Case ""status""", "Case ""show""")
        Assert.Contains("ShareManagerCommandTable.BuildStatusResponse(", statusCase)
        Assert.Contains("AppCommandBusy()", statusCase)
        Assert.DoesNotContain("data.Add(""ready"", True)", statusCase)
    End Sub

    ' --- C7 ------------------------------------------------------------------------------------------

    <Fact>
    Public Sub C7_a_verb_past_its_timeout_is_exit_2_timeout_and_never_done()
        Dim late As AppCommandResponse = AppCommandsProtocol.ReasonResponse("r", AppCommandReason.Timeout, "no answer")
        Assert.Equal(AppExitCode.NotProven, late.ExitCode)
        Assert.Equal(AppCommandStatus.Failed, late.Status)
        Assert.Equal(AppCommandReason.Timeout, late.Reason)
        For Each spec As AppManifestCommand In Manifest().Commands
            Assert.InRange(AppCommandsProtocol.CompletionMs(spec), 1, CommandBounds.MaxCompletionMs)
            Assert.Equal(Math.Min(spec.EffectiveTimeoutMs, CommandBounds.MaxCompletionMs), AppCommandsProtocol.CompletionMs(spec))
        Next
        Dim text As String = Client()
        Dim waitBound As String = Slice(text, "Dim waitBoundMs As Long", "Dim deadlineMs As Long")
        Assert.Contains("AppCommandsProtocol.CompletionMs(parsed.Command)", waitBound)
        Dim wait As String = Slice(text, "Dim replyMs As Integer", "exitCode = Emit(")
        Assert.Contains("WaitForReply(request.ReplyPath, replyMs, requestId)", wait)
        Assert.Contains("If response Is Nothing Then", wait)
        Assert.Contains("AppCommandReason.Timeout", wait)
        Dim waitFunction As String = Slice(text, "Private Function WaitForReply(", "Private Function Emit(")
        Assert.Contains("While watch.ElapsedMilliseconds < completionMs", waitFunction)
        Assert.Contains("Return Nothing", waitFunction)
    End Sub

    ' --- C8 ------------------------------------------------------------------------------------------

    <Fact>
    Public Sub C8_with_the_setting_off_every_class_but_safe_is_exit_12_switch_off_and_the_safe_verbs_work()
        Dim restricted As Integer = 0
        For Each spec As AppManifestCommand In Manifest().Commands
            If CallerAnswers(spec.Name) Then Continue For
            Dim off As KitCommandTestSupport.DispatchOutcome = Decide(spec, False, False)
            Assert.Null(Decide(spec, True, False).RefusalReason)
            If String.Equals(spec.Risk, AppCommandRisk.Safe, StringComparison.Ordinal) Then
                Assert.Null(off.RefusalReason)
            Else
                restricted += 1
                Assert.Equal(AppCommandReason.SwitchOff, off.RefusalReason)
                Assert.Equal(AppExitCode.Permission, KitCommandTestSupport.ExitOf(off.RefusalReason))
                Assert.Equal(AppCommandStatus.Refused, KitCommandTestSupport.StatusOf(off.RefusalReason))
                ' A claimed origin is not a credential (APP-COMMANDS item T.1): a line that says "sibling" is read like any
                ' other and held by the setting, and so is a line that claims legacy for a verb with no legacy alias (item F.2).
                Dim claimed As AppCommandRequest = Nothing
                Assert.True(AppCommandsProtocol.TryReadRequest(AppCommandsProtocol.WriteRequestLine(Req(spec.Name, "sibling", args:=ValidArgs(spec))), claimed))
                Assert.Equal(AppCommandReason.SwitchOff, KitCommandTestSupport.Decide(claimed, False, False, False).RefusalReason)
                Assert.False(KitCommandTestSupport.HasLegacyAlias(spec))
                claimed.Legacy = True
                Assert.Equal(AppCommandReason.SwitchOff, KitCommandTestSupport.Decide(claimed, False, False, False).RefusalReason)
            End If
        Next
        ' FMSWIN-0625 + FMSWIN-0630: the 17 device verbs add six `device-power`, `device screenshot` (reads-user-data)
        ' and `device exec` (runs-code); the other nine are Safe and work with the setting off.
        ' FMSWIN-0746: the two account verbs are leaves-machine. FMSWIN-0747: `setup status` reads-user-data; the four
        ' other setup verbs are safe, since one of them is how a person turns this setting on without a window.
        ' Subsequent additions (`share remove`, `share peer-copy-start`, `disk list`, account/circle management, file transfer, `exchange ask*`, and schedule verbs)
        ' bring the gated set to 42; exact membership is pinned by ShareManagerCommandsTests.Only_the_non_safe_verbs_are_gated_by_the_setting.
        Assert.Equal(42, restricted)
        ' Once in the client, before any cold start can get round it; the manager decides again for what reaches it.
        Dim text As String = Client()
        Dim gate As Integer = text.IndexOf("AppCommandsProtocol.IsAdmittedByRisk(parsed.Command, False, AppCommandsSetting.IsAllowed())", StringComparison.Ordinal)
        Assert.True(gate > 0 AndAlso gate < text.IndexOf("Deliver(request)", StringComparison.Ordinal), "the client does not apply rule 13 before it delivers")
        ' The sentence names the setting, in the program's language and in the generated document.
        Assert.Contains(AppCommandsText.SettingLabel(), ShareManagerCommandText.ForReason(AppCommandReason.SwitchOff))
        Assert.Contains(ShareManagerCommandTable.SettingLabelEnglish, TextOf("docs", "CLI.md"))
    End Sub

    ' --- C9 (manual rung: another user or session, a real elevated copy; the refusal and the folder are facts) ---

    <Fact>
    Public Sub C9_an_elevated_manager_refuses_a_caller_that_is_not_and_replies_only_into_the_users_folder()
        Dim m As AppCommandManifest = Manifest()
        Dim ordinary As KitCommandTestSupport.DispatchOutcome = KitCommandTestSupport.Decide(Req("status"), True, False, True)
        Assert.Equal(AppCommandReason.Elevation, ordinary.RefusalReason)
        Assert.Equal(AppExitCode.Permission, KitCommandTestSupport.ExitOf(ordinary.RefusalReason))
        Assert.Null(KitCommandTestSupport.Decide(Req("status", callerElevated:=True), True, False, True).RefusalReason)
        Assert.Null(KitCommandTestSupport.Decide(Req("status", callerElevated:=True), True, False, False).RefusalReason)
        Dim folder As String = CommandFiles.ReplyDirectory(ShareManagerCommandTable.ReplyFolder)
        Assert.True(Path.GetFullPath(folder).StartsWith(Path.GetFullPath(CommandFiles.AccountTempPath()), StringComparison.OrdinalIgnoreCase),
                    "the reply folder is not under the user's temporary folder")
        Dim elsewhere As AppCommandRequest = Req("status")
        elsewhere.ReplyPath = Path.Combine(Path.GetPathRoot(Path.GetTempPath()), "other-place", elsewhere.RequestId & ".reply.json")
        Assert.False(CommandFiles.IsValidReplyPath(ShareManagerCommandTable.ReplyFolder, elsewhere))
        Dim own As AppCommandRequest = Req("status")
        own.ReplyPath = CommandFiles.ReplyPathFor(ShareManagerCommandTable.ReplyFolder, own.RequestId)
        Assert.True(CommandFiles.IsValidReplyPath(ShareManagerCommandTable.ReplyFolder, own))
    End Sub

    ' --- C10: one fact per declared coldStart mode ---------------------------------------------------

    Private Shared Function VerbsOf(mode As String) As String()
        Dim names As New List(Of String)()
        For Each spec As AppManifestCommand In Manifest().Commands
            If String.Equals(spec.ColdStart, mode, StringComparison.Ordinal) Then names.Add(spec.Name)
        Next
        Return names.ToArray()
    End Function

    <Fact>
    Public Sub C10_start_verbs_bring_up_a_first_instance_that_runs_them()
        Dim verbs As String() = VerbsOf("start")
        Assert.Equal({"show", "start", "share add", "share remove", "resource add", "schedule open", "broadcast open",
                      "broadcast list", "broadcast stop",
                      "exchange sign-in", "exchange sign-out",
                      "exchange device-remove", "exchange password-change", "exchange account-delete", "exchange pairing-code",
                      "exchange link", "exchange mode",
                      "setup allow-commands", "setup listen", "setup grant", "setup revoke", "setup ticket-receive",
                      "setup server-features", "setup lan-only", "setup lan-viewers",
                      "schedule add", "schedule remove", "schedule run"}, verbs)
        ' One bound covers the start of the program, the wait for it and the command (0.4 item AC.3).
        For Each name As String In verbs
            Assert.True(Manifest().Find(name).TimeoutMs >= CommandBounds.ColdStartMs, name & " has no room for a cold start")
        Next
        Dim handOff As String = Slice(Client(), "Dim mayStart As Boolean", "End Function")
        ' The manager is started in the tray as a process of its own and the request goes to it. This process never
        ' becomes the manager, so the caller gets an answer (item AC.1).
        Assert.Contains("ColdStartHandOff.StartDetached(Environment.ProcessPath, Program.TrayFlag", handOff)
        Dim bringUpAt As Integer = handOff.IndexOf("TryBringUpManager(", StringComparison.Ordinal)
        Dim deliverAt As Integer = handOff.IndexOf("Deliver(request)", StringComparison.Ordinal)
        Assert.True(bringUpAt > 0 AndAlso deliverAt > bringUpAt, "the request is delivered before a manager is brought up")
        Assert.DoesNotContain("Return False", handOff)
        ' The started manager says it is coming up before it takes the claim, takes that back when it is not the first,
        ' and says when it listens.
        Dim program As String = TextOf("src", "FastMediaSorterCompanion", "Program.vb")
        Dim announceAt As Integer = program.IndexOf("ColdStartHandOff.Announce(MutexName)", StringComparison.Ordinal)
        Dim mutexAt As Integer = program.IndexOf("Sza.ActivationKit.SingleInstanceLock.TryAcquire(MutexName,", StringComparison.Ordinal)
        Assert.True(announceAt > 0 AndAlso mutexAt > announceAt, "the start is not announced before the mutex is taken")
        Assert.Contains("ColdStartHandOff.Withdraw()", program)
        Assert.Contains("ColdStartHandOff.AnnounceListening()", TextOf("src", "FastMediaSorterCompanion", "TrayContext.vb"))
    End Sub

    <Fact>
    Public Sub C10_oneshot_verbs_answer_in_their_own_process_and_start_no_tray_and_hold_no_manager_mutex()
        Assert.Equal({"commands", "version", "quit", "clipboard send", "clipboard get", "schedule list", "exchange status", "file received-folder", "schedule history",
                      "antivirus status", "antivirus add", "antivirus remove"}, VerbsOf("oneshot"))
        Dim cold As String = Slice(Client(), "Private Function ColdStart(", "Private Function RunClipboardAlone(")
        Dim oneshot As String = Slice(cold, "Case ""oneshot""", "Case Else" & vbLf & "                Return Emit(")
        Assert.True(oneshot.Length > 0, "the oneshot branch is not in the client")
        Assert.Contains("Return Emit(", oneshot)
        Assert.DoesNotContain("TrayContext", oneshot)
        Assert.DoesNotContain("Application.Run", oneshot)
        Assert.DoesNotContain("New Mutex", oneshot)
        Assert.DoesNotContain("StartDetached", oneshot)
        ' What the branch returns is the exit code of this process.
        Dim nothingRunning As String = Slice(Client(), "Case Delivery.NoTarget", "Case Delivery.OlderCopy")
        Assert.Contains("exitCode = ColdStart(", nothingRunning)
        Assert.Contains("Return True", nothingRunning)
        ' The list and history verbs answer from the files: nothing starts, nothing runs.
        Assert.Contains("ShareManagerObserve.ScheduleListResponse(request.RequestId)", oneshot)
        Assert.Contains("ShareManagerScheduleCli.ScheduleHistoryResponse(request.RequestId, parsed)", oneshot)
        Assert.Contains("ShareManagerObserve.ExchangeStatusResponse(request.RequestId, 0)", oneshot)
        Assert.Contains("ShareManagerObserve.ReceivedFolderResponse(request.RequestId)", oneshot)
        ' The decision is taken before the manager's own mutex exists.
        Dim program As String = TextOf("src", "FastMediaSorterCompanion", "Program.vb")
        Dim callAt As Integer = program.IndexOf("ShareManagerCommandClient.TryRun(", StringComparison.Ordinal)
        Assert.True(callAt > 0 AndAlso callAt < program.IndexOf("Sza.ActivationKit.SingleInstanceLock.TryAcquire(MutexName,", StringComparison.Ordinal))
    End Sub

    <Fact>
    Public Sub C10_refuse_verbs_with_nothing_running_are_exit_11()
        ' FMSWIN-0625 + FMSWIN-0630: the 17 device verbs refuse on a cold start too (REMOTE-CONTROL 0.11/0.12: they are
        ' answered by the running tray, never by starting the program).
        Dim refuse As String() = VerbsOf("refuse")
        Assert.Equal({"status", "share list", "share peer-copy-start", "share peer-copy-status", "share peer-copy-cancel", "disk list", "exchange devices",
                      "file send", "file queue", "file cancel",
                      "exchange ask", "exchange ask-cancel",
                      "setup status",
                      "schedule remote-places", "schedule remote-list", "schedule remote-save",
                      "schedule remote-delete", "schedule remote-run", "schedule remote-history",
                      "device status", "device volume-get", "device volume-set", "device media-control",
                      "device lock", "device screen-off", "device keep-awake", "device brightness-set",
                      "device notify", "device ring", "device screenshot", "device sleep", "device hibernate",
                      "device power-cancel", "device restart", "device shutdown", "device exec"}, refuse)
        Dim cold As String = Slice(Client(), "Private Function ColdStart(", "Private Function RunClipboardAlone(")
        Dim otherwise As String = Slice(cold, "Case Else" & vbLf & "                Return Emit(", "End Select")
        Assert.Contains("AppCommandReason.NotRunning", otherwise)
        Assert.Equal(AppExitCode.NotReady, KitCommandTestSupport.ExitOf(AppCommandReason.NotRunning))
        Assert.Equal(Manifest().Commands.Count, VerbsOf("start").Length + VerbsOf("oneshot").Length + refuse.Length)
    End Sub

    ' --- C11 -----------------------------------------------------------------------------------------

    <Fact>
    Public Sub C11_result_appears_whole_and_no_verb_writes_a_file_it_was_not_told_to()
        Dim dir As String = ScratchFolder()
        Try
            Dim target As String = Path.Combine(dir, "r.json")
            Dim data As AppJsonValue = AppCommandsProtocol.JsonObj()
            data.Add("outcome", AppJsonValue.Text("sent"))
            data.Add("bytes", AppJsonValue.Number(5L))
            CommandFiles.WriteResult(target, data)
            Dim value As AppJsonValue = Nothing
            Assert.True(AppJson.TryParse(File.ReadAllText(target), value), "the result file is not whole JSON")
            Assert.Equal("sent", value.TextOf("outcome"))
            Assert.Single(Directory.GetFiles(dir))
            ' A second run replaces it whole, leaving no half-written sibling behind.
            CommandFiles.WriteResult(target, Nothing)
            Assert.Equal("{}" & vbLf, File.ReadAllText(target))
            Assert.Single(Directory.GetFiles(dir))
        Finally
            Directory.Delete(dir, True)
        End Try
        ' Only exchange pairing-code and exchange link declare --out in the Share Manager (FMSWIN-0753, FMSWIN-1320).
        For Each spec As AppManifestCommand In Manifest().Commands
            Dim expectsOut As Boolean = spec.Name = ShareManagerAccountCli.PairingCodeVerb OrElse
                                        spec.Name = ShareManagerAccountCli.LinkVerb
            Assert.Equal(expectsOut, KitCommandTestSupport.OptionOf(spec, "out") IsNot Nothing)
        Next
        ' The observe, clipboard, account and schedule verbs offer --result; the client hands it over with the answer's data.
        For Each name As String In {"status", "clipboard send", "clipboard get", "share list", "disk list", "schedule list", "exchange status",
                                    "exchange devices", "exchange sign-in", "exchange sign-out",
                                    "exchange device-remove", "exchange password-change", "exchange account-delete", "exchange pairing-code",
                                    "exchange link", "exchange mode",
                                    "setup allow-commands", "setup listen", "setup grant", "setup revoke", "setup ticket-receive", "setup status",
                                    "setup server-features", "setup lan-only", "setup lan-viewers",
                                    "schedule add", "schedule remove", "schedule run", "schedule history"}
            Assert.True(KitCommandTestSupport.OptionOf(Manifest().Find(name), "result") IsNot Nothing, name & " has no --result")
        Next
    End Sub

    ' --- C12 -----------------------------------------------------------------------------------------

    <Fact>
    Public Sub C12_what_the_clipboard_carries_is_in_no_log_line_and_no_data()
        For Each spec As AppManifestCommand In Manifest().Commands
            ' FMSWIN-0746 / FMSWIN-0753: the account verbs take secrets from files and never in the command line (rule 5).
            Dim expectsSecretFile As Boolean = spec.Name = ShareManagerAccountCli.SignInVerb OrElse
                                               spec.Name = ShareManagerAccountCli.PasswordChangeVerb OrElse
                                               spec.Name = ShareManagerAccountCli.AccountDeleteVerb
            Assert.Equal(expectsSecretFile, KitCommandTestSupport.OptionOf(spec, "secret-file") IsNot Nothing)
            Assert.Equal(spec.Name = ShareManagerAccountCli.PasswordChangeVerb, KitCommandTestSupport.OptionOf(spec, "new-secret-file") IsNot Nothing)
            For Each secretName As String In {"password", "pin", "token", "secret"}
                Assert.True(KitCommandTestSupport.OptionOf(spec, secretName) Is Nothing, spec.Name & " declares --" & secretName)
            Next
        Next
        ' The clipboard is the only secret this program moves; the answer says what happened and how many bytes, never what.
        Dim outcome As ShareManagerClipboardOutcome = ShareManagerClipboardOutcome.OfLine(New ClipboardLine(ClipboardLineCode.ReceivedValue), 11L)
        Dim data As Sza.AppCommandsKit.AppJsonValue = outcome.ToData()
        Assert.Equal(2, data.Members.Count)
        Assert.Equal("received", AppCommandsProtocol.GetString(data, "outcome"))
        Assert.True(data.Find("bytes") IsNot Nothing)
        Assert.Equal(11, AppCommandsProtocol.GetInt(data, "bytes", -1))
        Dim request As AppCommandRequest = Req("clipboard get", args:={"--result", "D:\Private\answer.json"})
        Dim response As Sza.AppCommandsKit.AppCommandResponse = outcome.ToResponse(request.RequestId, outcome.Text)
        Dim line As String = AppCommandsProtocol.DescribeForLog(request, response)
        Assert.DoesNotContain("Private", line)
        Assert.DoesNotContain("answer.json", line)
        Assert.Contains("clipboard get", line)
        Assert.Contains("--result", line)
        Assert.DoesNotContain("D:\Private", AppCommandsProtocol.WriteResponseLine(response))
    End Sub

    ' --- C13 -----------------------------------------------------------------------------------------

    ''' <summary>One shipped spelling: it is an alias of exactly the named verb, it is no command (it keeps its old transport), and
    ''' the old launch it names asks for exactly what the verb forwards to an older manager.</summary>
    Private Shared Sub SpellingBehavesAsItsVerb(alias_ As String, launchArgument As String, ParamArray verbWords As String())
        Dim m As AppCommandManifest = Manifest()
        Dim verb As String = String.Join(" ", verbWords.Where(Function(w) Not w.StartsWith("-", StringComparison.Ordinal) AndAlso
                                                                      w.IndexOf(":"c) < 0 AndAlso w.IndexOf("\"c) < 0).ToArray())
        Dim owners As New List(Of String)()
        For Each spec As AppManifestCommand In m.Commands
            If KitCommandTestSupport.HasAlias(spec, alias_) Then owners.Add(spec.Name)
        Next
        Assert.Equal(1, owners.Count)
        Assert.Equal(verb, owners(0))
        Dim args As String() = If(launchArgument.Length = 0, New String() {}, New String() {launchArgument})
        If args.Length > 0 Then
            Assert.False(ShareManagerCommandTable.IsCommandLine(args), launchArgument & " became a command")
        End If
        Dim parsed As AppParsedCommand = Nothing
        Assert.True(KitCommandTestSupport.ParseWords(verbWords, m, parsed) Is Nothing, "the verb words do not parse: " & String.Join(" ", verbWords))
        Dim badToken As String = Nothing
        Dim folder As String = LaunchArguments.TargetOf(parsed, "C:\Work", badToken)
        Assert.Null(badToken)
        Assert.Equal(LaunchArguments.LegacyForwardOf(parsed, folder), LaunchArguments.Classify(args).ForwardPayload())
    End Sub

    <Fact>
    Public Sub C13_every_shipped_spelling_behaves_as_its_verb()
        SpellingBehavesAsItsVerb("", "", "show")
        SpellingBehavesAsItsVerb("--tray", "--tray", "start", "--silent")
        SpellingBehavesAsItsVerb("/tray", "/tray", "start", "--silent")
        SpellingBehavesAsItsVerb("--show", "--show", "show")
        SpellingBehavesAsItsVerb("/show", "/show", "show")
        SpellingBehavesAsItsVerb("::fms-show-window::", "::fms-show-window::", "show")
        SpellingBehavesAsItsVerb("<folder>", "D:\Data", "share", "add", "D:\Data")
        SpellingBehavesAsItsVerb("--add-resource", "--add-resource", "resource", "add")
        SpellingBehavesAsItsVerb("/add-resource", "/add-resource", "resource", "add")
        SpellingBehavesAsItsVerb("::fms-add-resource::", "::fms-add-resource::", "resource", "add")
        SpellingBehavesAsItsVerb("--add-resource-camera", "--add-resource-camera", "resource", "add", "--camera")
        SpellingBehavesAsItsVerb("/add-resource-camera", "/add-resource-camera", "resource", "add", "--camera")
        SpellingBehavesAsItsVerb("::fms-add-resource-camera::", "::fms-add-resource-camera::", "resource", "add", "--camera")
        SpellingBehavesAsItsVerb("::fms-schedule::", "::fms-schedule::", "schedule", "open")
        SpellingBehavesAsItsVerb("::fms-schedule::<folder>", "::fms-schedule::D:\Data", "schedule", "open", "--folder", "D:\Data")
        SpellingBehavesAsItsVerb("::fms-broadcast::<path>", "::fms-broadcast::D:\Media", "broadcast", "open", "--path", "D:\Media")
        SpellingBehavesAsItsVerb("--clipboard-send", "--clipboard-send", "clipboard", "send")
        SpellingBehavesAsItsVerb("/clipboard-send", "/clipboard-send", "clipboard", "send")
        SpellingBehavesAsItsVerb("::fms-clipboard-send::", "::fms-clipboard-send::", "clipboard", "send")
        SpellingBehavesAsItsVerb("--clipboard-get", "--clipboard-get", "clipboard", "get")
        SpellingBehavesAsItsVerb("/clipboard-get", "/clipboard-get", "clipboard", "get")
        SpellingBehavesAsItsVerb("::fms-clipboard-get::", "::fms-clipboard-get::", "clipboard", "get")
        ' The plain-start marker a second launch forwards is the payload of the verb start.
        Assert.Equal("::fms-plain-start::", Program.PlainStartCommand)
        Assert.True(KitCommandTestSupport.HasAlias(Manifest().Find("start"), Program.PlainStartCommand))
    End Sub

    <Fact>
    Public Sub C13_every_spelling_that_starts_the_program_itself_says_it_returns_no_answer()
        For Each spec As AppManifestCommand In Manifest().Commands
            If Not String.Equals(spec.ColdStart, "start", StringComparison.Ordinal) Then Continue For
            For Each info As AppManifestAlias In spec.Aliases
                Dim spelling As String = info.Spelling
                Assert.True(info.AsObject, spec.Name & ": '" & spelling & "' says nothing about an answer")
                Assert.False(info.Answers, spec.Name & ": '" & spelling & "' claims an answer")
            Next
        Next
    End Sub

    ' --- C21 -----------------------------------------------------------------------------------------

    <Fact>
    Public Sub C21_the_plain_start_is_a_legacy_alias_of_show_with_no_answer()
        Dim show As AppManifestCommand = Manifest().Find("show")
        Assert.True(KitCommandTestSupport.HasAlias(show, ""), "the plain start is not an alias of show")
        Dim plain As AppManifestAlias = KitCommandTestSupport.AliasOf(show, "")
        Assert.True(plain.Legacy)
        Assert.False(plain.Answers)
        Assert.Contains("A start with no arguments is this verb", show.Summary, StringComparison.Ordinal)
        ' With a manager already running, the same start brings its window forward.
        Assert.Equal(Program.ShowWindowCommand, LaunchArguments.Classify(New String() {}).ForwardPayload())
    End Sub

End Class
