Option Strict On

Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Text
Imports Xunit
Imports fmsl.AppCommands
Imports fmsl.Streams
Imports Sza.AppCommandsKit

''' <summary>
''' Ticket L0320, contract APP-COMMANDS 0.1 section 4: the cases C1 to C13, one fact (or, for C10, one fact per
''' cold-start mode) each, for the viewer. Every fact is the decision half of its case - what the library, the
''' command table and the client's own text promise, held without a window or a second process. The process half
''' (two real processes, a real window count) is <c>tests/Integration/AppCommandScenes.ps1</c>; C5 and C9 are
''' manual rungs by the contract itself and their pure halves are here.
''' </summary>
Public Class AppCommandsConformanceTests

    Private Shared Function Manifest() As AppCommandManifest
        Return ViewerCommandTable.Build()
    End Function

    Private Shared Function Decide(request As AppCommandRequest, manifest As AppCommandManifest,
                                   restrictedAllowed As Boolean, busy As Boolean, receiverElevated As Boolean) As AppDispatchDecision
        Dim dispatcher As New AppCommandDispatcher(manifest, AppCommandsProtocol.CreateDispatchOptions(restrictedAllowed, busy, receiverElevated))
        Dim caller As New AppCallerInfo(processId:=AppCommandsProtocol.GetCallerPid(request),
                                        isElevated:=AppCommandsProtocol.GetCallerElevated(request))
        Return dispatcher.Evaluate(AppCommandRequestContext.FromRequest(request, caller))
    End Function

    Private Shared Function Client() As String
        Return TextOf("src", "AppCommands", "ViewerCommandClient.vb")
    End Function

    Private Shared ReadOnly BuildSpellings As String() = {"--build-stream-catalog", "-build-stream-catalog", "/build-stream-catalog",
                                                          "--build-catalog", "-build-catalog", "/build-catalog"}
    Private Shared ReadOnly CheckSpellings As String() = {"--check-stream-catalog", "-check-stream-catalog", "/check-stream-catalog",
                                                          "--check-catalog", "-check-catalog", "/check-catalog"}

    ' --- C1 ------------------------------------------------------------------------------------------

    <Fact>
    Public Sub C1_commands_json_is_the_manifest_of_the_table_and_starts_no_window()
        Dim m As AppCommandManifest = Manifest()
        Dim spec As AppManifestCommand = m.Find("commands")
        Assert.Equal(AppColdStart.Oneshot, spec.ColdStart)
        Assert.Equal(AppCommandRisk.Safe, spec.Risk)
        ' What is printed is the table's own text, and the document in the repository is the same text.
        Dim jsonText As String = m.ToJson(AppManifestWriteOptions.Default)
        Assert.True(String.Equals(jsonText, TextOf("docs", "cli-commands.json"), StringComparison.Ordinal),
                    "docs/cli-commands.json differs from what commands --json prints")
        ' The shape the catalog's schema asks for (the schema file itself is the catalog's; the members are held here).
        Dim root As AppJsonValue = Nothing
        Assert.True(AppJson.TryParse(jsonText, root))
        Assert.Equal(1, AppCommandsProtocol.GetInt(root, "schemaVersion", 0))
        For Each member As String In {"schemaVersion", "product", "exe", "cliVersion", "commands"}
            Assert.NotNull(root.Find(member))
        Next
        ' No window: the verb is answered before any delivery, any mutex and any form.
        Dim text As String = Client()
        Dim block As String = Slice(text, "Case ""commands""", "Case ""version""")
        Assert.True(block.Length > 0, "the commands case is not in the client")
        Assert.Contains("ToJson(AppManifestWriteOptions.Default)", block)
        Assert.Contains("Return True", block)
        Assert.DoesNotContain("Main_Form", block)
        Assert.True(text.IndexOf("Case ""commands""", StringComparison.Ordinal) < text.IndexOf("Deliver(request)", StringComparison.Ordinal))
    End Sub

    ' --- C2 ------------------------------------------------------------------------------------------

    <Fact>
    Public Sub C2_version_is_done_and_status_without_a_viewer_is_exit_11_not_running()
        Dim m As AppCommandManifest = Manifest()
        Assert.Equal(AppColdStart.Oneshot, m.Find("version").ColdStart)
        Assert.Equal(AppColdStart.Refuse, m.Find("status").ColdStart)
        Dim done As AppCommandResponse = AppCommandsProtocol.DoneResponse("r", "26.11.14.0001")
        Assert.Equal(AppExitCode.Done, done.ExitCode)
        Assert.Equal(AppCommandStatus.Done, done.Status)
        Dim none As AppCommandResponse = AppCommandsProtocol.ReasonResponse("r", AppCommandReason.NotRunning, "not running")
        Assert.Equal(11, none.ExitCode)
        Assert.Equal(AppCommandReason.NotRunning, none.Reason)
        ' The client: version answers itself with the product version; a refuse verb with nobody running answers not-running.
        Dim text As String = Client()
        Dim version As String = Slice(text, "Case ""version""", "Case ""stream-catalog build""")
        Assert.Contains("ProductVersion", version)
        Assert.Contains("AppCommandsProtocol.DoneResponse(", version)
        Dim noTarget As String = Slice(text, "Case Delivery.NoTarget", "Case Delivery.OlderCopy")
        Assert.Contains("AppCommandReason.NotRunning", noTarget)
    End Sub

    ' --- C3 ------------------------------------------------------------------------------------------

    <Fact>
    Public Sub C3_the_first_instance_takes_every_verb_and_the_caller_leaves_after_the_answer()
        Dim m As AppCommandManifest = Manifest()
        For Each spec As AppManifestCommand In m.Commands
            If AnsweredByTheCaller.Contains(spec.Name) Then Continue For
            Dim decision As AppDispatchDecision = Decide(Req(spec.Name, args:=ValidArgs(spec)), m, True, False, False)
            Assert.True(decision.IsAllowed, spec.Name & " was refused: " & If(decision.Refusal Is Nothing, "", decision.Refusal.Reason))
            Assert.Equal(spec.Name, decision.Parsed.Command.Name)
        Next
        ' The caller waits for the reply file named by its own request id, prints the answer and ends.
        Dim text As String = Client()
        Assert.Contains("CommandFiles.ReplyPathFor(ViewerCommandTable.ReplyFolder, requestId)", text)
        Dim tail As String = Slice(text, "Dim response As AppCommandResponse = WaitForReply(", "End Function")
        Assert.Contains("Emit(", tail)
        Assert.Contains("Return True", tail)
        Assert.DoesNotContain("TryBringUpViewer", tail)
        Dim id As String = Guid.NewGuid().ToString("D")
        Assert.Equal(id, AppCommandsProtocol.DoneResponse(id, "m").RequestId)
    End Sub

    ' --- C4 ------------------------------------------------------------------------------------------

    <Fact>
    Public Sub C4_a_refused_request_runs_nothing_and_a_following_status_is_still_taken()
        Dim m As AppCommandManifest = Manifest()
        Dim chunk As New String("a"c, 30000)
        Dim refused As AppDispatchDecision() = {
            Decide(Req("frobnicate"), m, True, False, False),
            Decide(Req("status", args:={"--frob"}), m, True, False, False),
            Decide(Req("status", args:={chunk, chunk, chunk}), m, True, False, False)}
        For Each d As AppDispatchDecision In refused
            Assert.Null(d.Parsed)
            Assert.Equal(AppExitCode.Usage, AppCommandsProtocol.FmsReasonTable.Resolve(d.Refusal.Reason).ExitCode)
        Next
        Assert.Equal(AppCommandReason.UnknownVerb, refused(0).Refusal.Reason)
        Assert.Equal(AppCommandReason.BadArgument, refused(1).Refusal.Reason)
        Assert.Equal(AppCommandReason.TooLarge, refused(2).Refusal.Reason)
        Dim after As AppDispatchDecision = Decide(Req("status"), m, True, False, False)
        Assert.True(after.IsAllowed)
        Assert.Equal("status", after.Parsed.Command.Name)
        ' The client prints the refusal and ends before it asks any instance.
        Dim text As String = Client()
        Dim refusal As String = Slice(text, "If refusal IsNot Nothing Then", "End If")
        Assert.Contains("Return True", refusal)
        Assert.True(text.IndexOf("If refusal IsNot Nothing Then", StringComparison.Ordinal) < text.IndexOf("Deliver(request)", StringComparison.Ordinal))
    End Sub

    ' --- C5 (manual rung: a first instance that pumps no messages; the bound and the mapping are facts) ---

    <Fact>
    Public Sub C5_a_receiver_that_never_answers_is_given_up_inside_the_delivery_bound_as_exit_2()
        Assert.Equal(1000, CommandBounds.DeliveryMs)
        Assert.Equal(AppExitCode.NotProven, AppCommandsProtocol.FmsReasonTable.Resolve(AppCommandReason.Timeout).ExitCode)
        Assert.Equal(AppExitCode.NotReady, AppCommandsProtocol.FmsReasonTable.Resolve(AppCommandReason.Busy).ExitCode)
        Dim text As String = Client()
        Dim deliver As String = Slice(text, "Private Function Deliver(", "Private Function SendOnce(")
        Assert.Contains("CommandBounds.DeliveryMs - CInt(watch.ElapsedMilliseconds)", deliver)
        Assert.Contains("If remaining <= 0 Then Exit Do", deliver)
        Assert.Contains("SendOnce(handle, payload, remaining)", deliver)
        Dim sendOnce As String = Slice(text, "Private Function SendOnce(", "Private Sub ForwardLegacyShow(")
        Assert.Contains("SMTO_ABORTIFHUNG", sendOnce)
        Assert.Contains("timeoutMs", sendOnce)
        Dim noAnswer As String = Slice(text, "Case Delivery.NoAnswer", "End Select")
        Assert.Contains("AppCommandReason.Timeout", noAnswer)
    End Sub

    ' --- C6 ------------------------------------------------------------------------------------------

    <Fact>
    Public Sub C6_a_modal_window_answers_busy_11_to_every_verb_that_reaches_the_first_instance()
        Dim m As AppCommandManifest = Manifest()
        For Each spec As AppManifestCommand In m.Commands
            If AnsweredByTheCaller.Contains(spec.Name) Then Continue For
            Dim decision As AppDispatchDecision = Decide(Req(spec.Name, args:=ValidArgs(spec)), m, True, True, False)
            Assert.False(decision.IsAllowed)
            Assert.Equal(AppCommandReason.Busy, decision.Refusal.Reason)
            Assert.Equal(AppExitCode.NotReady, AppCommandsProtocol.FmsReasonTable.Resolve(decision.Refusal.Reason).ExitCode)
            Assert.Equal(AppCommandStatus.Busy, AppCommandsProtocol.FmsReasonTable.Resolve(decision.Refusal.Reason).AnswerStatus)
            Assert.Null(decision.Parsed)
        Next
        ' The receiver's rule: a window of its own, the welcome wizard or a disabled form is busy.
        Dim receiver As String = TextOf("src", "Main_Form.AppCommands.vb")
        Dim busy As String = Slice(receiver, "Private Function AppCommandBusy()", "End Function")
        Assert.True(busy.Length > 0, "AppCommandBusy is not in the receiver")
        Assert.Contains("f.Modal", busy)
        Assert.Contains("welcome_Open", busy)
        Assert.Contains("Not Enabled", busy)
    End Sub

    <Fact>
    Public Sub C6_status_reports_not_ready_and_busy_11_when_modal_window_blocks_commands()
        Dim readyAnswer As AppCommandResponse = ViewerCommandTable.BuildStatusResponse(
            "req-ready", "26.12.25.1231", 1234, "FastMediaSorter_LITE.exe",
            busy:=False, acceptsRestrictedCommands:=True, listening:=False,
            readyMessage:="ready", busyMessage:="busy")
        Assert.Equal(AppExitCode.Done, readyAnswer.ExitCode)
        Assert.Equal(AppCommandStatus.Done, readyAnswer.Status)
        Assert.Null(readyAnswer.Reason)
        Assert.NotNull(readyAnswer.Data)
        Assert.True(AppCommandsProtocol.GetBool(readyAnswer.Data, "ready", False))

        Dim busyAnswer As AppCommandResponse = ViewerCommandTable.BuildStatusResponse(
            "req-busy", "26.12.25.1231", 1234, "FastMediaSorter_LITE.exe",
            busy:=True, acceptsRestrictedCommands:=True, listening:=False,
            readyMessage:="ready", busyMessage:="busy")
        Assert.Equal(AppExitCode.NotReady, busyAnswer.ExitCode)
        Assert.Equal(AppCommandStatus.Busy, busyAnswer.Status)
        Assert.Equal(AppCommandReason.Busy, busyAnswer.Reason)
        Assert.NotNull(busyAnswer.Data)
        Assert.False(AppCommandsProtocol.GetBool(busyAnswer.Data, "ready", True))

        Dim roundTrip As AppCommandResponse = Nothing
        Assert.True(AppCommandsProtocol.TryReadResponse(AppCommandsProtocol.WriteResponseLine(busyAnswer), roundTrip))
        Assert.Equal(AppExitCode.NotReady, roundTrip.ExitCode)
        Assert.Equal(AppCommandStatus.Busy, roundTrip.Status)
        Assert.Equal(AppCommandReason.Busy, roundTrip.Reason)
        Assert.False(AppCommandsProtocol.GetBool(roundTrip.Data, "ready", True))

        Dim receiver As String = TextOf("src", "Main_Form.AppCommands.vb")
        Dim statusCase As String = Slice(receiver, "Case ""status""", "Case ""show""")
        Assert.Contains("ViewerCommandTable.BuildStatusResponse(", statusCase)
        Assert.Contains("AppCommandBusy()", statusCase)
        Assert.DoesNotContain("data.Add(""ready"", True)", statusCase)

        Dim lifecycle As String = TextOf("src", "Main_Form.Lifecycle.vb")
        Assert.Contains("DismissAutoWelcomeForIncomingFile()", lifecycle)

        Dim welcome As String = TextOf("src", "Main_Form.Welcome.vb")
        Assert.Contains("ShowWelcomeInternal(autoLaunched:=True)", welcome)
        Assert.Contains("New CancellationTokenSource()", welcome)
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
        Dim wait As String = Slice(text, "Dim replyMs As Integer", "exitCode = Emit(")
        Assert.Contains("AppCommandsProtocol.CompletionMs(parsed.Command)", wait)
        Assert.Contains("If response Is Nothing Then", wait)
        Assert.Contains("AppCommandReason.Timeout", wait)
        Dim waitFunction As String = Slice(text, "Private Function WaitForReply(", "Private Function Emit(")
        Assert.Contains("While watch.ElapsedMilliseconds < completionMs", waitFunction)
        Assert.Contains("Return Nothing", waitFunction)
    End Sub

    ' --- C8 ------------------------------------------------------------------------------------------

    <Fact>
    Public Sub C8_with_the_setting_off_every_class_but_safe_is_exit_12_switch_off_and_the_safe_verbs_work()
        Dim m As AppCommandManifest = Manifest()
        Dim restricted As Integer = 0
        For Each spec As AppManifestCommand In m.Commands
            ' Item C: a verb the caller's own process does is not held by the setting, whatever risk it declares.
            If spec.IsNeverForwarded Then Assert.True(AppCommandsProtocol.IsAdmittedByRisk(spec, False, False), spec.Name)
            If AnsweredByTheCaller.Contains(spec.Name) Then Continue For
            Dim off As AppDispatchDecision = Decide(Req(spec.Name, args:=ValidArgs(spec)), m, False, False, False)
            Dim on_ As AppDispatchDecision = Decide(Req(spec.Name, args:=ValidArgs(spec)), m, True, False, False)
            Assert.True(on_.IsAllowed)
            If String.Equals(spec.Risk, AppCommandRisk.Safe, StringComparison.Ordinal) Then
                Assert.True(off.IsAllowed)
            Else
                restricted += 1
                Assert.Equal(AppCommandReason.SwitchOff, off.Refusal.Reason)
                Assert.Equal(AppExitCode.Permission, AppCommandsProtocol.FmsReasonTable.Resolve(off.Refusal.Reason).ExitCode)
                Assert.Equal(AppCommandStatus.Refused, AppCommandsProtocol.FmsReasonTable.Resolve(off.Refusal.Reason).AnswerStatus)
            End If
        Next
        Assert.True(restricted > 0, "the viewer declares no verb above safe")
        ' The sentence names the setting, in the program's language and in the generated document.
        Assert.Contains("SettingLabel()", Slice(TextOf("src", "AppCommands", "AppCommandsText.vb"), "Case AppCommandReason.SwitchOff", "Case AppCommandReason.Busy"))
        Assert.Contains(ViewerCommandTable.SettingLabelEnglish, TextOf("docs", "CLI.md"))
    End Sub

    ' --- C9 (manual rung: another user or session, a real elevated copy; the refusal and the folder are facts) ---

    <Fact>
    Public Sub C9_an_elevated_first_instance_refuses_a_caller_that_is_not_and_replies_only_into_the_users_folder()
        Dim m As AppCommandManifest = Manifest()
        Dim ordinary As AppDispatchDecision = Decide(Req("status"), m, True, False, True)
        Assert.Equal(AppCommandReason.Elevation, ordinary.Refusal.Reason)
        Assert.Equal(AppExitCode.Permission, AppCommandsProtocol.FmsReasonTable.Resolve(ordinary.Refusal.Reason).ExitCode)
        Assert.True(Decide(Req("status", callerElevated:=True), m, True, False, True).IsAllowed)
        Assert.True(Decide(Req("status", callerElevated:=True), m, True, False, False).IsAllowed)
        ' A reply goes nowhere but the user's own temporary folder, named by the request id.
        Dim folder As String = CommandFiles.ReplyDirectory(ViewerCommandTable.ReplyFolder)
        Assert.StartsWith(Path.GetFullPath(CommandFiles.AccountTempPath()), Path.GetFullPath(folder), StringComparison.OrdinalIgnoreCase)
        Dim elsewhere As AppCommandRequest = Req("status")
        elsewhere.ReplyPath = Path.Combine(Path.GetPathRoot(Path.GetTempPath()), "other-place", elsewhere.RequestId & ".reply.json")
        Assert.False(CommandFiles.IsValidReplyPath(ViewerCommandTable.ReplyFolder, elsewhere))
        Dim own As AppCommandRequest = Req("status")
        own.ReplyPath = CommandFiles.ReplyPathFor(ViewerCommandTable.ReplyFolder, own.RequestId)
        Assert.True(CommandFiles.IsValidReplyPath(ViewerCommandTable.ReplyFolder, own))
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
        Assert.Equal({"show", "open", "phone-code receive", "settings open",
                      "exchange sign-in", "exchange sign-out", "exchange open-files", "exchange device-remove", "exchange link", "exchange mode",
                      "setup allow-commands", "setup listen", "setup grant", "setup revoke",
                      "page open"}, VerbsOf(AppColdStart.Start))
        For Each spec As AppManifestCommand In Manifest().Commands
            If spec.ColdStart = AppColdStart.Start Then Assert.True(spec.EffectiveTimeoutMs >= CommandBounds.ColdStartMs, spec.Name & " has no room for a start")
        Next
        ' 0.4 item AC: the process that took the command stays a second process. It starts the viewer beside itself, sends
        ' it the request and leaves with the answer; it never goes on to the mutex and the window.
        Dim run As String = Slice(Client(), "Dim mayStart As Boolean", "End Function")
        Assert.Contains("ColdStartHandOff.StartDetached(Environment.ProcessPath", run)
        Assert.True(run.IndexOf("TryBringUpViewer(", StringComparison.Ordinal) < run.IndexOf("Deliver(request)", StringComparison.Ordinal))
        Assert.DoesNotContain("Return False", run)
        ' The viewer it starts says when it can take the request, and ends when another one holds the claim.
        Dim entry As String = TextOf("src", "Application_Events.vb")
        Dim announceAt As Integer = entry.IndexOf("ColdStartHandOff.Announce(", StringComparison.Ordinal)
        Assert.True(announceAt > 0 AndAlso announceAt < entry.IndexOf("Sza.ActivationKit.SingleInstanceLock.TryAcquire(Main_Form.app_Mutex_Name,", StringComparison.Ordinal), "the viewer takes the claim before it announces itself")
        Assert.Contains("ColdStartHandOff.Withdraw()", entry)
        Assert.Contains("ColdStartHandOff.AnnounceListening()", TextOf("src", "Main_Form.Lifecycle.vb"))
    End Sub

    <Fact>
    Public Sub C10_oneshot_verbs_are_decided_before_the_mutex_and_leave_nothing_behind()
        Assert.Equal({"commands", "version", "quit", "stream-catalog build", "stream-catalog check",
                      "exchange status", "resource list", "page status",
                      "sort destinations", "sort set", "sort history",
                      "picture info", "picture crop", "picture resize", "picture sheet", "picture compare",
                      "antivirus status", "antivirus add", "antivirus remove"}, VerbsOf(AppColdStart.Oneshot))
        Dim entry As String = TextOf("src", "Application_Events.vb")
        Dim callAt As Integer = entry.IndexOf("ViewerCommandClient.TryRun(", StringComparison.Ordinal)
        Dim mutexAt As Integer = entry.IndexOf("Sza.ActivationKit.SingleInstanceLock.TryAcquire(Main_Form.app_Mutex_Name,", StringComparison.Ordinal)
        Assert.True(callAt > 0 AndAlso mutexAt > callAt, "the commands are decided after the mutex is taken")
        Dim noTarget As String = Slice(Client(), "Case Delivery.NoTarget", "Case Delivery.OlderCopy")
        Dim oneshot As String = Slice(noTarget, "Case AppColdStart.Oneshot", "Case Else")
        Assert.Contains("Return True", oneshot)
        Assert.DoesNotContain("StartDetached", oneshot)
        ' A stream-catalog verb runs in the calling process and never touches a window.
        Dim catalog As String = Slice(Client(), "Private Function RunStreamCatalog(", "Private Function SafeFullPath(")
        Assert.DoesNotContain("Main_Form", catalog.Replace("Main_Form.COPYDATASTRUCT", String.Empty))
    End Sub

    <Fact>
    Public Sub C10_refuse_verbs_with_nothing_running_are_exit_11()
        ' FMSWIN-0625: the device verbs refuse on a cold start too (REMOTE-CONTROL 0.11: they are answered by the
        ' running viewer, never by starting it); FMSWIN-0630 adds `device screenshot` and `device exec` (0.12 rules 26 and 27).
        Dim refuse As String() = VerbsOf(AppColdStart.Refuse)
        Assert.Equal({"status", "file current", "file next", "file previous", "file first", "file last", "file goto",
                      "slideshow start", "slideshow stop", "screenshot window", "exchange devices", "setup status",
                      "device status", "device volume-get", "device volume-set", "device media-control",
                      "device lock", "device screen-off", "device keep-awake", "device brightness-set",
                      "device notify", "device ring", "device screenshot", "device sleep", "device hibernate",
                      "device power-cancel", "device restart", "device shutdown", "device exec"}, refuse)
        Dim noTarget As String = Slice(Client(), "Case Delivery.NoTarget", "Case Delivery.OlderCopy")
        Dim outerElseAt As Integer = noTarget.LastIndexOf("Case Else", StringComparison.Ordinal)
        Assert.True(outerElseAt >= 0)
        Dim otherwise As String = noTarget.Substring(outerElseAt)
        Assert.Contains("AppCommandReason.NotRunning", otherwise)
        Assert.Equal(AppExitCode.NotReady, AppCommandsProtocol.FmsReasonTable.Resolve(AppCommandReason.NotRunning).ExitCode)
        ' Every declared mode is one of the three the contract names.
        Assert.Equal(Manifest().Commands.Count, VerbsOf(AppColdStart.Start).Length + VerbsOf(AppColdStart.Oneshot).Length + refuse.Length)
    End Sub

    ' --- C11 -----------------------------------------------------------------------------------------

    <Fact>
    Public Sub C11_result_appears_whole_and_out_is_written_only_where_named_and_kept_without_overwrite()
        Dim dir As String = ScratchFolder()
        Try
            Dim target As String = Path.Combine(dir, "r.json")
            Dim data As AppJsonValue = AppCommandsProtocol.JsonObj()
            data.Add("pid", AppJsonValue.Number(7L))
            CommandFiles.WriteResult(target, data)
            Dim value As AppJsonValue = Nothing
            Assert.True(AppJson.TryParse(File.ReadAllText(target), value), "the result file is not whole JSON")
            Assert.Equal(7, AppCommandsProtocol.GetInt(value, "pid", 0))
            Assert.Single(Directory.GetFiles(dir))
            ' --out: an existing file survives without --overwrite, and nothing but the named file appears.
            Dim named As String = Path.Combine(dir, "o.bin")
            File.WriteAllText(named, "keep")
            Assert.False(CommandFiles.TryWriteOut(named, Encoding.ASCII.GetBytes("new"), False))
            Assert.Equal("keep", File.ReadAllText(named))
            Dim fresh As String = Path.Combine(dir, "fresh.bin")
            Assert.True(CommandFiles.TryWriteOut(fresh, Encoding.ASCII.GetBytes("new"), False))
            Assert.Equal("new", File.ReadAllText(fresh))
            Assert.Equal(3, Directory.GetFiles(dir).Length)
            Assert.True(CommandFiles.TryWriteOut(named, Encoding.ASCII.GetBytes("over"), True))
            Assert.Equal("over", File.ReadAllText(named))
        Finally
            Directory.Delete(dir, True)
        End Try
        ' A failed command writes no result file unless it carries diagnostic data (e.g. untrusted fingerprint).
        Assert.Contains("If(response.ExitCode = AppExitCode.Done OrElse response.Data IsNot Nothing, request.ResultPath, Nothing)", Client())
    End Sub

    ' --- C12 -----------------------------------------------------------------------------------------

    <Fact>
    Public Sub C12_a_secret_given_through_a_file_is_in_no_log_line_and_no_data()
        Dim dir As String = ScratchFolder()
        Try
            Dim marker As String = "S3CRET-" & Guid.NewGuid().ToString("N")
            Dim codeFile As String = Path.Combine(dir, "code.txt")
            File.WriteAllText(codeFile, marker & vbLf)
            Dim secret As String = Nothing
            Assert.True(CommandFiles.TryReadSecret(codeFile, secret))
            Assert.Equal(marker, secret)
            ' The request carries the path, never the secret; its log line carries an option name and a count.
            Dim request As AppCommandRequest = Req("phone-code receive", args:={"--secret-file", codeFile})
            Dim reply As AppCommandResponse = AppCommandsProtocol.DoneResponse(request.RequestId, "shown")
            Dim line As String = AppCommandsProtocol.DescribeForLog(request, reply)
            Assert.DoesNotContain(marker, line)
            Assert.DoesNotContain(codeFile, line)
            Assert.Contains("--secret-file", line)
            Assert.DoesNotContain(marker, AppCommandsProtocol.WriteRequestLine(request))
            Assert.DoesNotContain(marker, AppCommandsProtocol.WriteResponseLine(reply))
        Finally
            Directory.Delete(dir, True)
        End Try
        ' The receiver hands the code to the queued dialog action only: no log call, no reply member takes it.
        Dim receiver As String = TextOf("src", "Main_Form.AppCommands.vb")
        For Each text As String In receiver.Split(ControlChars.Lf)
            If text.IndexOf("secret", StringComparison.OrdinalIgnoreCase) < 0 Then Continue For
            If text.TrimStart().StartsWith("'", StringComparison.Ordinal) Then Continue For
            If text.IndexOf("secret-file", StringComparison.OrdinalIgnoreCase) >= 0 Then Continue For
            Assert.DoesNotContain("AppFileLogger", text)
            Assert.DoesNotContain("data.Add", text)
            Assert.DoesNotContain("CommandResponse.", text)
            Assert.DoesNotContain("AppCommandResponse.", text)
            Assert.DoesNotContain("AppCommandsProtocol.", text)
        Next
    End Sub

    ' --- C13 -----------------------------------------------------------------------------------------

    <Fact>
    Public Sub C13_every_shipped_spelling_behaves_as_its_verb()
        Dim m As AppCommandManifest = Manifest()
        Dim build As AppManifestCommand = m.Find("stream-catalog build")
        Dim check As AppManifestCommand = m.Find("stream-catalog check")
        Dim buildAliases As String() = build.Aliases.Select(Function(a) a.Spelling).ToArray()
        Dim checkAliases As String() = check.Aliases.Select(Function(a) a.Spelling).ToArray()
        ' The six switch spellings of each stream-catalog verb are the very words the entry still treats as the switch,
        ' and each is an alias of its own verb only.
        For Each spelling As String In BuildSpellings
            Assert.True(StreamCatalogCli.IsCatalogCommandLine({spelling}), spelling & " is not a catalog switch any more")
            Assert.Contains(spelling, buildAliases)
            Assert.False(checkAliases.Contains(spelling), spelling & " is also an alias of check")
        Next
        For Each spelling As String In CheckSpellings
            Assert.True(StreamCatalogCli.IsCatalogCommandLine({spelling}), spelling & " is not a catalog switch any more")
            Assert.Contains(spelling, checkAliases)
            Assert.False(buildAliases.Contains(spelling), spelling & " is also an alias of build")
        Next
        ' The launch spellings stay ordinary launches (never a command), so they keep their transport and their behaviour.
        For Each spelling As String In {"::fms-show-window::", "-NoBack", "::fms-phone-code::abc", "::fms-phone-code-file::C:\x\code.txt"}
            Assert.False(ViewerCommandTable.IsCommandLine({spelling}), spelling & " became a command")
        Next
        Assert.False(ViewerCommandTable.IsCommandLine(New String() {}))
        ' ... and each reads the same as its verb: the verb hands the one entry exactly the old text.
        Dim noBack As Boolean
        Assert.Equal("C:\a b\c.jpg", OpenTargets.SplitLegacyArgument(OpenTargets.ToLegacyArgument("C:\a b\c.jpg", True), noBack))
        Assert.True(noBack)
        Assert.Equal(OpenTargetClass.Internal, OpenTargets.Classify("::fms-phone-code::abc"))
        Assert.Equal(OpenTargetClass.Internal, OpenTargets.Classify("::fms-phone-code-file::C:\x\code.txt"))
        Assert.Equal({"", "::fms-show-window::"}, m.Find("show").Aliases.Select(Function(a) a.Spelling).ToArray())
        Assert.Equal({"<path>", "-NoBack <path>", "<path> -NoBack"}, m.Find("open").Aliases.Select(Function(a) a.Spelling).ToArray())
        Assert.Equal({"::fms-phone-code::", "::fms-phone-code-file::"}, m.Find("phone-code receive").Aliases.Select(Function(a) a.Spelling).ToArray())
    End Sub

    <Fact>
    Public Sub C13_every_spelling_that_starts_the_program_itself_says_it_returns_no_answer()
        ' 0.4 item AC.1: an alias with no such mark promises an exit code, which only the waiting client gives.
        For Each spec As AppManifestCommand In Manifest().Commands
            If spec.ColdStart <> AppColdStart.Start Then Continue For
            For Each al As AppManifestAlias In spec.Aliases
                Assert.True((al.AsObject OrElse al.HasQualifiers) AndAlso Not al.Answers,
                            spec.Name & ": '" & al.Spelling & "' claims an answer")
            Next
        Next
    End Sub

    ' --- C21 (0.4 item AA) ---------------------------------------------------------------------------

    <Fact>
    Public Sub C21_the_plain_start_is_a_legacy_alias_of_show_with_no_answer()
        Dim show As AppManifestCommand = Manifest().Find("show")
        Dim plain As AppManifestAlias = show.Aliases.FirstOrDefault(Function(a) a.Spelling = "")
        Assert.NotNull(plain)
        Assert.True(plain.AsObject OrElse plain.HasQualifiers)
        Assert.True(plain.Legacy)
        Assert.False(plain.Answers)
        Assert.Contains("A start with no arguments", show.Summary)
        Assert.Equal({"show"}, Manifest().Commands.Where(Function(c) c.Aliases.Any(Function(a) a.Spelling = "")).Select(Function(c) c.Name).ToArray())
        ' It is not a command line, so it is sorted as it always was and keeps what it shipped.
        Assert.False(ViewerCommandTable.IsCommandLine(New String() {}))
    End Sub

    <Fact>
    Public Sub C06_cli_invocations_bypass_vb_single_instance_interception()
        ' Process argument extraction drops index 0 (executable path) and preserves the rest.
        Assert.Empty(SingleInstanceProtocol.ExtractCommandLineArgs(Nothing))
        Assert.Empty(SingleInstanceProtocol.ExtractCommandLineArgs(New String() {}))
        Assert.Empty(SingleInstanceProtocol.ExtractCommandLineArgs({"FastMediaSorter_LITE.exe"}))
        Assert.Equal({"status", "--json"}, SingleInstanceProtocol.ExtractCommandLineArgs({"FastMediaSorter_LITE.exe", "status", "--json"}))

        ' VB single-instance mode is enabled only for non-elevated, single-window, non-CLI launches.
        Assert.True(SingleInstanceProtocol.ShouldUseVbSingleInstance(False, False, False))
        Assert.False(SingleInstanceProtocol.ShouldUseVbSingleInstance(True, False, False))
        Assert.False(SingleInstanceProtocol.ShouldUseVbSingleInstance(False, True, False))
        Assert.False(SingleInstanceProtocol.ShouldUseVbSingleInstance(False, False, True))
        Assert.False(SingleInstanceProtocol.ShouldUseVbSingleInstance(True, True, True))

        ' ApplicationModel must disable IsSingleInstance for CLI commands before Run() forwards to StartupNextInstance.
        Dim model As String = TextOf("src", "ApplicationModel.vb")
        Assert.Contains("SingleInstanceProtocol.ExtractCommandLineArgs(", model)
        Assert.Contains("Streams.StreamCatalogCli.IsCatalogCommandLine(", model)
        Assert.Contains("AppCommands.ViewerCommandTable.IsCommandLine(", model)
        Assert.Contains("SingleInstanceProtocol.ShouldUseVbSingleInstance(", model)
        Dim net10Block As String = Slice(model, "#If Not NETFRAMEWORK Then", "#End If")
        Assert.Contains("AppCommands.ViewerCommandTable.IsCommandLine(", net10Block)
    End Sub

End Class
