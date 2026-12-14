#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Threading
Imports System.Threading.Tasks
Imports Xunit

''' <summary>
''' FMSWIN-0625 Phase 5 (REMOTE-CONTROL 0.11 rules 13, 14, 22 and 24 to 25, the controller side): the pure core of the ask -
''' the C1 listing with its transport choice, the wait budgets of both carriers, the refusal rows of DEVICE-EXCHANGE 1.18
''' item GE, the `commands` cache keyed per deviceId + cliVersion, the request payload the target's parser reads back, and
''' the send flow over a scripted carrier, whose `timeout` verdict (failed, exit 2 - the outcome is not proven) is the one
''' verdict that is the controller's own. The transports that seal and carry (the server control stream, the Drive packet
''' queue) are compiled here with the core and are exercised by the release suites; nothing here opens a window or a socket.
''' </summary>
Public Class RemoteControlControllerTests

    Private Shared ReadOnly Now0 As New DateTimeOffset(2026, 12, 4, 12, 0, 0, TimeSpan.Zero)

    ' -------------------------------------------------------------------------------------------
    ' C1: the listing and the transport choice (rules 14 and 25)
    ' -------------------------------------------------------------------------------------------

    <Fact>
    Public Sub The_listing_takes_the_command_v1_devices_and_the_server_reaches_first()
        Dim server As RemoteControlTargetFact() = {
            New RemoteControlTargetFact("srv-a", "PC", "fms-windows", True, "", True, "KEM-A"),
            New RemoteControlTargetFact("srv-b", "Phone", "fms-android", False, "2026-12-04T11:00:00Z", False, "KEM-B")
        }
        Dim drive As RemoteControlTargetFact() = {
            New RemoteControlTargetFact("srv-a", "PC", "fms-windows", False, "", True, "KEM-A"),
            New RemoteControlTargetFact("gd-c", "Tablet", "fms-android", False, "", True, "KEM-C"),
            New RemoteControlTargetFact("gd-d", "Watch", "watch", False, "", False, "KEM-D")
        }

        Dim listed As IReadOnlyList(Of RemoteControlTargetDevice) = RemoteControlControllerDevices.List(server, drive)

        ' A device both directories list is reached over the server (rule 25: `transport-server` when both parties hold one);
        ' a device only the Drive directory lists is `transport-via-gd`; a device that declares no `command-v1` is not listed.
        Assert.Equal(2, listed.Count)
        Assert.Equal("srv-a", listed(0).DeviceId)
        Assert.Equal(RemoteControlTransportKind.Server, listed(0).Transport)
        Assert.True(listed(0).IsOnline)
        Assert.True(listed(0).CanSeal)
        Assert.Equal("gd-c", listed(1).DeviceId)
        Assert.Equal(RemoteControlTransportKind.Drive, listed(1).Transport)
        Assert.Equal("Tablet", listed(1).DeviceName)
        Assert.Equal("fms-android", listed(1).ProgramName)
    End Sub

    <Fact>
    Public Sub A_device_without_a_key_is_listed_and_never_asked()
        Dim facts As RemoteControlTargetFact() = {New RemoteControlTargetFact("keyless", "PC", "fms-windows", True, "", True, "")}
        Dim listed As IReadOnlyList(Of RemoteControlTargetDevice) = RemoteControlControllerDevices.List(facts, Nothing)

        ' Item GD: the controller shows a keyless device e2e-missing and seals nothing to it.
        Assert.Equal(1, listed.Count)
        Assert.False(listed(0).CanSeal)
        Assert.Equal(RemoteControlTransportKind.Server, listed(0).Transport)

        ' And the send refuses it before anything is carried.
        Dim carrier As New ScriptedCarrier With {.Reply = RemoteControlCarrierReply.NoAnswer}
        Dim ask As New RemoteControlAsk(listed(0), "device status", New RemoteControlArg() {}, "r1", Now0, 120, 0, False, 0)
        Dim outcome As RemoteControlSendOutcome = RemoteControlController.SendAsync(carrier, ask, 1000, Now0, CancellationToken.None).GetAwaiter().GetResult()
        Assert.Equal(0, carrier.Asked)
        Assert.Equal(RemoteControlStatus.Refused, outcome.Answer.Status)
        Assert.Equal(12, outcome.Answer.ExitCode)
        Assert.Equal(RemoteControlRefusalRow.NotPermitted, outcome.Row)
    End Sub

    <Fact>
    Public Sub The_viewer_holds_no_drive_channel_and_lists_the_server_devices_alone()
        Dim drive As RemoteControlTargetFact() = {New RemoteControlTargetFact("gd-c", "Tablet", "fms-android", False, "", True, "KEM-C")}
        Dim listed As IReadOnlyList(Of RemoteControlTargetDevice) = RemoteControlControllerDevices.List(Nothing, drive)

        Assert.Equal(1, listed.Count)
        Assert.Equal(RemoteControlTransportKind.Drive, listed(0).Transport)
    End Sub

    ' -------------------------------------------------------------------------------------------
    ' The wait budgets of rules 13, 22 and 24
    ' -------------------------------------------------------------------------------------------

    <Fact>
    Public Sub An_ordinary_verb_waits_its_timeout_plus_60_seconds_over_the_server()
        ' Rule 13: verb.timeoutMs (default 30 seconds, at most 600) plus 60 seconds of possible confirmation.
        Assert.Equal(90000, RemoteControlWaits.ServerWaitMs(30000, False, 0))
        Assert.Equal(90000, RemoteControlWaits.ServerWaitMs(0, False, 0))
        Assert.Equal(660000, RemoteControlWaits.ServerWaitMs(600000, False, 0))
        Assert.Equal(660000, RemoteControlWaits.ServerWaitMs(999999, False, 0))
    End Sub

    <Fact>
    Public Sub A_power_verb_waits_effectiveWait_plus_60_plus_30_seconds_and_never_more_than_690()
        ' Rule 22: effectiveWait = max(15, delaySeconds), the countdown is its last 15 seconds; the controller's wait budget is
        ' effectiveWait + 60 + 30 seconds (at most 690 seconds over the exchange server).
        Assert.Equal(15, RemoteControlWaits.EffectiveWaitSeconds(0))
        Assert.Equal(15, RemoteControlWaits.EffectiveWaitSeconds(5))
        Assert.Equal(120, RemoteControlWaits.EffectiveWaitSeconds(120))
        Assert.Equal(600, RemoteControlWaits.EffectiveWaitSeconds(700))
        Assert.Equal(105000, RemoteControlWaits.ServerWaitMs(0, True, 15))
        Assert.Equal(210000, RemoteControlWaits.ServerWaitMs(0, True, 120))
        Assert.Equal(690000, RemoteControlWaits.ServerWaitMs(0, True, 600))
        Assert.Equal(690000, RemoteControlWaits.ServerWaitMs(0, True, 900))
    End Sub

    <Fact>
    Public Sub Over_drive_the_wait_is_the_ttl_plus_900_seconds_and_a_power_verb_adds_its_effectiveWait()
        ' Rule 24: the controller's own timeout is widened for Drive to ttlSeconds plus 900 seconds (plus effectiveWait of rule
        ' 22 for a `device-power` verb).
        Assert.Equal((120 + 900) * 1000, RemoteControlWaits.DriveWaitMs(120, False, 0))
        Assert.Equal((RemoteControlLimits.TtlDefaultSeconds + 900) * 1000, RemoteControlWaits.DriveWaitMs(0, False, 0))
        Assert.Equal((600 + 900) * 1000, RemoteControlWaits.DriveWaitMs(9999, False, 0))
        Assert.Equal((120 + 900 + 15) * 1000, RemoteControlWaits.DriveWaitMs(120, True, 0))
        Assert.Equal((120 + 900 + 300) * 1000, RemoteControlWaits.DriveWaitMs(120, True, 300))
        ' The wait follows the transport (rules 13 and 24).
        Assert.Equal(90000, RemoteControlWaits.WaitMs(RemoteControlTransportKind.Server, 30000, 120, False, 0))
        Assert.Equal((120 + 900) * 1000, RemoteControlWaits.WaitMs(RemoteControlTransportKind.Drive, 30000, 120, False, 0))
    End Sub

    ' -------------------------------------------------------------------------------------------
    ' The refusal rows of rule 13 / DEVICE-EXCHANGE 1.18 item GE
    ' -------------------------------------------------------------------------------------------

    <Theory>
    <InlineData("unavailable", RemoteControlRefusalRow.Unavailable)>
    <InlineData("unsupported", RemoteControlRefusalRow.Unsupported)>
    <InlineData("not-permitted", RemoteControlRefusalRow.GuestNotPermitted)>
    <InlineData("capacity", RemoteControlRefusalRow.None)>
    <InlineData("", RemoteControlRefusalRow.None)>
    Public Sub A_clear_reason_of_the_server_maps_to_its_row_and_a_guest_is_not_the_sealed_row(reason As String, expected As RemoteControlRefusalRow)
        Assert.Equal(expected, RemoteControlRefusalRows.RowOfClear(reason))
    End Sub

    <Theory>
    <InlineData("not-permitted", RemoteControlStatus.Refused, 12, RemoteControlRefusalRow.NotPermitted)>
    <InlineData("declined", RemoteControlStatus.Refused, 16, RemoteControlRefusalRow.Declined)>
    <InlineData("expired", RemoteControlStatus.Refused, 2, RemoteControlRefusalRow.Expired)>
    Public Sub A_sealed_reason_of_the_target_maps_to_its_row(reason As String, status As RemoteControlStatus, exitCode As Integer, expected As RemoteControlRefusalRow)
        Dim answer As RemoteControlAnswer = RemoteControlAnswer.Create(status, exitCode, reason, "a message for the log", Nothing)
        Assert.Equal(expected, RemoteControlRefusalRows.RowOfAnswer(answer))
    End Sub

    <Fact>
    Public Sub The_tokens_of_app_commands_and_the_verbs_own_answer_have_no_row_yet()
        ' Item GE: unknown-verb, bad-argument, schema, busy and the rest are shown with the generic refusal of 7.10 and the
        ' answer's status; power-cancelled is rule 22's own answer and has an outcome word but no item GE row.
        For Each reason As String In New String() {"unknown-verb", "bad-argument", "schema", "busy", "too-large", "power-cancelled", "no-such-thing"}
            Dim answer As RemoteControlAnswer = RemoteControlAnswer.Create(RemoteControlStatus.Refused, 10, reason, "a message for the log", Nothing)
            Assert.Equal(RemoteControlRefusalRow.None, RemoteControlRefusalRows.RowOfAnswer(answer))
        Next
        Assert.Equal(RemoteControlRefusalRow.None, RemoteControlRefusalRows.RowOfAnswer(Nothing))
        Assert.Equal(RemoteControlRefusalRow.None, RemoteControlRefusalRows.RowOfAnswer(RemoteControlAnswer.Done(Nothing)))
    End Sub

    <Fact>
    Public Sub The_controllers_own_timeout_verdict_is_failed_exit_2_and_carries_the_timeout_row()
        Dim answer As RemoteControlAnswer = RemoteControlTimeoutAnswer.Create()
        Assert.Equal(RemoteControlStatus.Failed, answer.Status)
        Assert.Equal(2, answer.ExitCode)
        Assert.Equal("timeout", answer.Reason)
        Assert.Equal(RemoteControlRefusalRow.Timeout, RemoteControlRefusalRows.RowOfAnswer(answer))
    End Sub

    ' -------------------------------------------------------------------------------------------
    ' The `commands` cache, per deviceId + cliVersion (rule 14)
    ' -------------------------------------------------------------------------------------------

    <Fact>
    Public Sub The_commands_answer_parses_into_the_offered_verbs_of_c2()
        Dim data As String = "{""schemaVersion"":1,""product"":""Fast Media Sorter & Sharing for Windows"",""exe"":""FastMediaSorter_LITE.exe"",""cliVersion"":""1.5"",""commands"":[{""name"":""device status"",""summary"":""Show the state of this device"",""risk"":""safe"",""timeoutMs"":5000,""remote"":{""confirm"":""grant""},""args"":[{""name"":""json"",""kind"":""bool""}]},{""name"":""device sleep"",""summary"":""Put this device to sleep"",""risk"":""device-power"",""timeoutMs"":5000,""remote"":{""confirm"":""grant"",""since"":""1.5""},""args"":[{""name"":""--delay-seconds"",""kind"":""int""}]}]}"
        Dim manifest As RemoteControlOfferedManifest = RemoteControlOfferedManifest.Parse(data)

        Assert.NotNull(manifest)
        Assert.Equal("1.5", manifest.CliVersion)
        Assert.Equal(2, manifest.Verbs.Count)
        Assert.Equal("device status", manifest.Verbs(0).Name)
        Assert.Equal(RemoteControlRisk.Safe, manifest.Verbs(0).Risk)
        Assert.Equal(RemoteControlConfirm.Grant, manifest.Verbs(0).Confirm)
        Assert.Equal(5000, manifest.Verbs(0).TimeoutMs)
        Assert.Equal("device sleep", manifest.Verbs(1).Name)
        Assert.Equal(RemoteControlRisk.DevicePower, manifest.Verbs(1).Risk)
        Assert.Equal(RemoteControlConfirm.Grant, manifest.Verbs(1).Confirm)
        Assert.Equal(1, manifest.Verbs(1).ArgNames.Count)
        Assert.Equal("--delay-seconds", manifest.Verbs(1).ArgNames(0))

        ' Anything that is not the manifest shape is Nothing, never a guess.
        Assert.Null(RemoteControlOfferedManifest.Parse(Nothing))
        Assert.Null(RemoteControlOfferedManifest.Parse("[]"))
        Assert.Null(RemoteControlOfferedManifest.Parse("{""cliVersion"":""1.5""}"))
        Assert.Null(RemoteControlOfferedManifest.Parse("{""commands"":[{""summary"":""no name""}]}"))
    End Sub

    <Fact>
    Public Sub Offered_manifest_reads_remote_returns_on_device_restart_without_colliding_with_top_level_returns()
        Dim data As String =
            "{""cliVersion"":""1.14"",""commands"":[" &
            "{""name"":""device restart"",""summary"":""Restart"",""risk"":""device-power"",""timeoutMs"":600000," &
            """returns"":[{""name"":""returns"",""kind"":""string"",""description"":""desc""}]," &
            """remote"":{""confirm"":""grant"",""since"":""1.6"",""returns"":""after-sign-in""}}," &
            "{""name"":""device shutdown"",""summary"":""Shut down"",""risk"":""device-power"",""timeoutMs"":600000," &
            """remote"":{""confirm"":""grant"",""since"":""1.6""}}]}"
        Dim manifest As RemoteControlOfferedManifest = RemoteControlOfferedManifest.Parse(data)
        Assert.NotNull(manifest)
        Assert.Equal(2, manifest.Verbs.Count)
        Assert.Equal("after-sign-in", manifest.Verbs(0).RemoteReturns)
        Assert.Equal(String.Empty, manifest.Verbs(1).RemoteReturns)

        Dim byItselfData As String =
            "{""cliVersion"":""1.14"",""commands"":[{""name"":""device restart"",""risk"":""device-power"",""remote"":{""confirm"":""grant"",""returns"":""by-itself""}}]}"
        Dim byItselfManifest As RemoteControlOfferedManifest = RemoteControlOfferedManifest.Parse(byItselfData)
        Assert.Equal("by-itself", byItselfManifest.Verbs(0).RemoteReturns)
    End Sub

    <Fact>
    Public Sub An_unknown_confirm_reads_as_device_the_safer_display()
        ' Rule 7: `grant` or `device`; a value this reader does not know reads as `device` - the target decides anyway.
        Dim data As String = "{""cliVersion"":""1.5"",""commands"":[{""name"":""go"",""risk"":""safe"",""remote"":{""confirm"":""?""}},{""name"":""run"",""risk"":""safe""}]}"
        Dim manifest As RemoteControlOfferedManifest = RemoteControlOfferedManifest.Parse(data)
        Assert.Equal(RemoteControlConfirm.Device, manifest.Verbs(0).Confirm)
        Assert.Equal(RemoteControlConfirm.Device, manifest.Verbs(1).Confirm)
        ' An unknown risk reads as safe, and an absent timeoutMs as 0 (the default of rule 13 applies at the wait).
        Assert.Equal(RemoteControlRisk.Safe, manifest.Verbs(0).Risk)
        Assert.Equal(0, manifest.Verbs(0).TimeoutMs)
    End Sub

    <Fact>
    Public Sub The_cache_holds_one_answer_per_device_and_cli_version()
        Dim cache As New RemoteControlCommandsCache()
        Dim manifestA As RemoteControlOfferedManifest = RemoteControlOfferedManifest.Parse("{""cliVersion"":""1.5"",""commands"":[{""name"":""go"",""risk"":""safe"",""remote"":{""confirm"":""grant""}}]}")
        Dim manifestB As RemoteControlOfferedManifest = RemoteControlOfferedManifest.Parse("{""cliVersion"":""1.6"",""commands"":[{""name"":""go"",""risk"":""safe"",""remote"":{""confirm"":""grant""}}]}")

        Dim stored As RemoteControlOfferedManifest = Nothing
        Assert.False(cache.TryGet("dev-a", "1.5", stored))

        cache.Store("dev-a", "1.5", manifestA)
        cache.Store("dev-a", "1.6", manifestB)
        Assert.True(cache.TryGet("dev-a", "1.5", stored))
        Assert.Equal("1.5", stored.CliVersion)
        Assert.True(cache.TryGet("dev-a", "1.6", stored))
        Assert.Equal("1.6", stored.CliVersion)
        ' The key is the pair: another device at the same cliVersion is asked again.
        Assert.False(cache.TryGet("dev-b", "1.5", stored))
        Assert.Equal(2, cache.Count)

        cache.Forget("dev-a")
        Assert.Equal(0, cache.Count)
        Assert.False(cache.TryGet("dev-a", "1.5", stored))

        ' A bad answer is never cached.
        cache.Store("dev-a", "1.5", Nothing)
        Assert.Equal(0, cache.Count)
    End Sub

    ' -------------------------------------------------------------------------------------------
    ' The request payload (rule 5) and the C3 record
    ' -------------------------------------------------------------------------------------------

    <Fact>
    Public Sub The_payload_the_controller_writes_is_the_payload_the_target_parses()
        Dim args As RemoteControlArg() = {New RemoteControlArg("level", "42"), New RemoteControlArg("mute", "true"), New RemoteControlArg("note", """a text""")}
        Dim request As New RemoteControlRequest("device volume-set", Now0, 300, args)
        Dim clear As Byte() = RemoteControlRequestJson.Serialize(request)
        Assert.True(clear.Length <= RemoteControlLimits.PayloadMaxBytes)

        Dim parsed As RemoteControlParseOutcome = RemoteControlRequestParser.Parse(clear)
        Array.Clear(clear, 0, clear.Length)

        Assert.True(parsed.IsOk)
        Assert.Equal("device volume-set", parsed.Request.Verb)
        Assert.Equal(Now0, parsed.Request.IssuedAt)
        Assert.Equal(300, parsed.Request.TtlSeconds)
        Assert.Equal(3, parsed.Request.Args.Count)
        Assert.Equal("level", parsed.Request.Args(0).Name)
        Assert.Equal("42", parsed.Request.Args(0).RawJson)
        Assert.Equal("true", parsed.Request.Args(1).RawJson)
        Assert.Equal("""a text""", parsed.Request.Args(2).RawJson)
    End Sub

    <Theory>
    <InlineData("done", "", RemoteControlStatus.Done, "done")>
    <InlineData("accepted", "", RemoteControlStatus.Accepted, "accepted")>
    <InlineData("busy", "busy", RemoteControlStatus.Busy, "busy")>
    <InlineData("failed", "", RemoteControlStatus.Failed, "failed")>
    <InlineData("refused", "not-permitted", RemoteControlStatus.Refused, "not-permitted")>
    <InlineData("refused", "declined", RemoteControlStatus.Refused, "declined")>
    <InlineData("refused", "expired", RemoteControlStatus.Refused, "expired")>
    <InlineData("refused", "power-cancelled", RemoteControlStatus.Refused, "power-cancelled")>
    <InlineData("refused", "too-large", RemoteControlStatus.Refused, "not-permitted")>
    Public Sub The_c3_outcome_token_is_the_word_of_the_answer(dummy As String, reason As String, status As RemoteControlStatus, expected As String)
        Dim answer As RemoteControlAnswer = If(reason.Length = 0,
            RemoteControlAnswer.Create(status, 0, Nothing, Nothing, Nothing),
            RemoteControlAnswer.Create(status, 10, reason, "a message for the log", Nothing))
        Assert.Equal(expected, RemoteControlSentCommand.TokenOf(answer))
    End Sub

    ' -------------------------------------------------------------------------------------------
    ' The send flow over a scripted carrier (rules 13, 14, 22 and 24)
    ' -------------------------------------------------------------------------------------------

    Private Shared Function AskOf(target As RemoteControlTargetDevice, verb As String) As RemoteControlAsk
        Return New RemoteControlAsk(target, verb, New RemoteControlArg() {}, "req-1", Now0, 120, 30000, False, 0)
    End Function

    Private Shared Function Reachable() As RemoteControlTargetDevice
        Return New RemoteControlTargetDevice("dev-a", "PC", "fms-windows", RemoteControlTransportKind.Server, True, "", "KEM-A")
    End Function

    <Fact>
    Public Async Sub A_sealed_answer_comes_back_with_its_row_and_its_c3_record()
        Dim answer As RemoteControlAnswer = RemoteControlAnswer.FromRefusal(RemoteControlRefusal.Declined)
        Dim carrier As New ScriptedCarrier With {.Reply = RemoteControlCarrierReply.Sealed(answer)}
        Dim later As DateTimeOffset = Now0.AddSeconds(5)

        Dim outcome As RemoteControlSendOutcome = Await RemoteControlController.SendAsync(carrier, AskOf(Reachable(), "device status"), 1000, later, CancellationToken.None)

        ' The carrier was asked once, and the refusal is shown with its item GE row - never the answer's message.
        Assert.Equal(1, carrier.Asked)
        Assert.Equal(RemoteControlStatus.Refused, outcome.Answer.Status)
        Assert.Equal(RemoteControlRefusalRow.Declined, outcome.Row)
        ' The C3 record: the target's name, the verb, the outcome token, in the line shape of T5.
        Assert.Equal(later, outcome.Sent.Time)
        Assert.Equal("dev-a", outcome.Sent.TargetDeviceId)
        Assert.Equal("PC", outcome.Sent.TargetDeviceName)
        Assert.Equal("device status", outcome.Sent.Verb)
        Assert.Equal("declined", outcome.Sent.OutcomeToken)
        Assert.False(outcome.Sent.TimedOut)
    End Sub

    <Fact>
    Public Async Sub A_wait_that_passes_with_no_answer_is_the_controllers_own_timeout_verdict()
        Dim carrier As New ScriptedCarrier With {.NeverAnswers = True}
        Dim later As DateTimeOffset = Now0.AddSeconds(690)

        ' The core cancels the carrier when the budget passes and reports `timeout` (rules 13 and 22): failed, exit 2, the
        ' outcome not proven - also when the connection closed during a power action without a command-result.
        Dim outcome As RemoteControlSendOutcome = Await RemoteControlController.SendAsync(carrier, AskOf(Reachable(), "device shutdown"), 100, later, CancellationToken.None)

        Assert.Equal(1, carrier.Asked)
        Assert.Equal(RemoteControlStatus.Failed, outcome.Answer.Status)
        Assert.Equal(2, outcome.Answer.ExitCode)
        Assert.Equal("timeout", outcome.Answer.Reason)
        Assert.Equal(RemoteControlRefusalRow.Timeout, outcome.Row)
        Assert.Equal("timeout", outcome.Sent.OutcomeToken)
        Assert.True(outcome.Sent.TimedOut)

        ' A carrier that gives up without an answer is the same verdict (a stream that closed, a box that did not open).
        Dim gone As New ScriptedCarrier With {.Reply = RemoteControlCarrierReply.NoAnswer}
        outcome = Await RemoteControlController.SendAsync(gone, AskOf(Reachable(), "device shutdown"), 1000, later, CancellationToken.None)
        Assert.Equal(RemoteControlStatus.Failed, outcome.Answer.Status)
        Assert.Equal(RemoteControlRefusalRow.Timeout, outcome.Row)
    End Sub

    <Fact>
    Public Async Sub A_clear_reason_of_the_server_shows_its_row_and_never_a_message()
        Dim carrier As New ScriptedCarrier With {.Reply = RemoteControlCarrierReply.Clear("unavailable")}
        Dim outcome As RemoteControlSendOutcome = Await RemoteControlController.SendAsync(carrier, AskOf(Reachable(), "device status"), 1000, Now0, CancellationToken.None)

        Assert.Equal(RemoteControlRefusalRow.Unavailable, outcome.Row)
        Assert.Equal("failed", outcome.Sent.OutcomeToken)
        Assert.False(outcome.Sent.TimedOut)

        ' A guest account: the clear `not-permitted` is item CZ's guest row, not item GE's sealed one.
        carrier = New ScriptedCarrier With {.Reply = RemoteControlCarrierReply.Clear("not-permitted")}
        outcome = Await RemoteControlController.SendAsync(carrier, AskOf(Reachable(), "device status"), 1000, Now0, CancellationToken.None)
        Assert.Equal(RemoteControlRefusalRow.GuestNotPermitted, outcome.Row)
        Assert.Equal("not-permitted", outcome.Sent.OutcomeToken)

        ' An unknown clear reason stays with the generic refusal (7.10) - row None.
        carrier = New ScriptedCarrier With {.Reply = RemoteControlCarrierReply.Clear("capacity")}
        outcome = Await RemoteControlController.SendAsync(carrier, AskOf(Reachable(), "device status"), 1000, Now0, CancellationToken.None)
        Assert.Equal(RemoteControlRefusalRow.None, outcome.Row)
    End Sub

    <Fact>
    Public Async Sub A_done_answer_of_a_power_verb_keeps_the_word_of_its_status()
        Dim carrier As New ScriptedCarrier With {.Reply = RemoteControlCarrierReply.Sealed(RemoteControlAnswer.Done(Nothing))}
        Dim ask As New RemoteControlAsk(Reachable(), "device power-cancel", New RemoteControlArg() {}, "req-2", Now0, 120, 30000, False, 0)
        Dim outcome As RemoteControlSendOutcome = Await RemoteControlController.SendAsync(carrier, ask, 1000, Now0, CancellationToken.None)

        Assert.Equal(RemoteControlStatus.Done, outcome.Answer.Status)
        Assert.Equal(RemoteControlRefusalRow.None, outcome.Row)
        Assert.Equal("done", outcome.Sent.OutcomeToken)
    End Sub

    <Fact>
    Public Sub Offered_manifest_parses_020_titles_access_arg_metadata_and_caches_by_lang()
        Const json As String = "{""product"":""FastMediaSorter"",""exe"":""FastMediaSorter_LITE.exe"",""cliVersion"":""1.10"",""commands"":[" &
            "{""name"":""commands"",""risk"":""safe"",""remote"":{""confirm"":""grant"",""since"":""1.2"",""title"":""Показать список команд"",""access"":""always""},""args"":[{""name"":""lang"",""kind"":""string"",""required"":false,""title"":""Язык""}]}," &
            "{""name"":""device media-control"",""risk"":""safe"",""remote"":{""confirm"":""grant"",""since"":""1.5"",""access"":""ask""},""args"":[{""name"":""action"",""kind"":""enum"",""required"":true,""title"":""Действие"",""values"":[""previous"",""play-pause""],""default"":""play-pause""}]}," &
            "{""name"":""device lock"",""risk"":""device-power"",""remote"":{""confirm"":""grant"",""since"":""1.5"",""access"":""no-access""}}" &
            "]}"
        Dim parsed As RemoteControlOfferedManifest = RemoteControlOfferedManifest.Parse(json)
        Assert.NotNull(parsed)
        Assert.Equal("FastMediaSorter", parsed.Product)
        Assert.Equal("1.10", parsed.CliVersion)
        Assert.True(parsed.SupportsLang)
        Assert.Equal(3, parsed.Verbs.Count)
        Assert.Equal("Показать список команд", parsed.Verbs(0).RemoteTitle)
        Assert.Equal("always", parsed.Verbs(0).RemoteAccess)
        Assert.True(parsed.Verbs(0).IsAllowedHere)
        Assert.Equal("ask", parsed.Verbs(1).RemoteAccess)
        Assert.Equal("enum", parsed.Verbs(1).Args(0).Kind)
        Assert.True(parsed.Verbs(1).Args(0).Required)
        Assert.Equal("play-pause", parsed.Verbs(1).Args(0).DefaultValue)
        Assert.Equal({"previous", "play-pause"}, parsed.Verbs(1).Args(0).Values.ToArray())
        Assert.Equal("no-access", parsed.Verbs(2).RemoteAccess)
        Assert.False(parsed.Verbs(2).IsAllowedHere)

        Dim cache As New RemoteControlCommandsCache()
        cache.Store("dev-a", "1.10", "ru", parsed)
        Dim hitRu As RemoteControlOfferedManifest = Nothing
        Dim hitUk As RemoteControlOfferedManifest = Nothing
        Assert.True(cache.TryGet("dev-a", "1.10", "RU", hitRu))
        Assert.False(cache.TryGet("dev-a", "1.10", "uk", hitUk))
    End Sub

    ''' <summary>A carrier that answers what it was told to, counts its asks and can hold one open forever.</summary>
    Private NotInheritable Class ScriptedCarrier
        Implements IRemoteCommandCarrier

        Public Property Reply As RemoteControlCarrierReply
        Public Property NeverAnswers As Boolean
        Public Asked As Integer

        Public Async Function AskAsync(target As RemoteControlTargetDevice, requestId As String, clear As Byte(), ttlSeconds As Integer,
                                       ct As CancellationToken) As Task(Of RemoteControlCarrierReply) Implements IRemoteCommandCarrier.AskAsync
            Asked += 1
            If NeverAnswers Then
                Try
                    Await Task.Delay(Timeout.Infinite, ct)
                Catch ex As OperationCanceledException
                End Try
                Return RemoteControlCarrierReply.NoAnswer
            End If
            Return If(Reply, RemoteControlCarrierReply.NoAnswer)
        End Function

    End Class

End Class
#End If
