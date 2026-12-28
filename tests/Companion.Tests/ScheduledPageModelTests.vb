Option Strict On

Imports System.Collections.Generic
Imports FastMediaSorterCompanion
Imports Xunit

''' <summary>
''' Slice 14-A1 of the scheduled operations page (ticket FMSWIN-0393, specification 14-sm-scheduled): the page model - rows,
''' command policy, failure endpoint, landing and the two moved texts. Pure over their arguments: no form, no engine, no
''' registry. Expected texts are read back through the same Localization keys, so no fact depends on the UI language.
''' </summary>
Public Class ScheduledPageModelTests

    Private Shared ReadOnly Morning As New DateTime(2026, 11, 26, 9, 0, 0, DateTimeKind.Unspecified)

    Private Shared Function Op(id As String, Optional action As ScheduledAction = ScheduledAction.Copy,
                               Optional enabled As Boolean = True, Optional nextRun As DateTime? = Nothing) As ScheduledOperation
        Dim result As New ScheduledOperation With {.Id = id, .Name = "op-" & id, .Action = action, .Enabled = enabled}
        result.Source.Path = "C:\src-" & id
        result.Destination.Path = "D:\dst-" & id
        result.Record.NextRunAt = nextRun
        Return result
    End Function

    Private Shared Function Rows(paused As Boolean, featureOn As Boolean, ParamArray states As ScheduledOperationState()) As IReadOnlyList(Of ScheduledListRow)
        Return ScheduledListRows.Build(states, paused, featureOn, Morning)
    End Function

    Private Shared Function Plain(op As ScheduledOperation) As ScheduledOperationState
        Return New ScheduledOperationState(op, False, False)
    End Function

    Private Shared Function One(op As ScheduledOperation, Optional running As Boolean = False, Optional queued As Boolean = False) As ScheduledListRow
        Return Rows(False, True, New ScheduledOperationState(op, running, queued))(0)
    End Function

    Private Shared Function Cmd(command As ScheduledPageCommand, selected As ScheduledListRow, rows As IReadOnlyList(Of ScheduledListRow),
                                Optional engineExists As Boolean = True, Optional paused As Boolean = False) As ScheduledCommandState
        Return ScheduledCommandPolicy.[For](command, selected, rows, engineExists, paused)
    End Function

    ' --- the command policy (one fact per row of the policy table) ----------------------------------------------------

    <Fact, Trait("Kind", "Unit")>
    Public Sub Every_command_answers_the_engine_reason_while_the_engine_is_missing()
        Dim reason As String = Localization.TF("Механизм выполнения не запущен. Закройте программу {0} и откройте её снова.", ScheduledKitHost.Current.ProductName)
        Dim selected As ScheduledListRow = One(Op("a"))
        Dim listed As IReadOnlyList(Of ScheduledListRow) = New List(Of ScheduledListRow) From {selected}
        For Each command As ScheduledPageCommand In [Enum].GetValues(GetType(ScheduledPageCommand))
            Dim state As ScheduledCommandState = Cmd(command, selected, listed, engineExists:=False)
            Assert.False(state.Enabled)
            Assert.Equal(reason, state.Reason)
        Next
    End Sub

    <Fact, Trait("Kind", "Unit")>
    Public Sub Edit_needs_a_selection_and_a_readable_definition()
        Dim noRows As IReadOnlyList(Of ScheduledListRow) = New List(Of ScheduledListRow)()
        Dim none As ScheduledCommandState = Cmd(ScheduledPageCommand.Edit, Nothing, noRows)
        Assert.False(none.Enabled)
        Assert.Equal("", none.Reason)

        Dim broken As ScheduledOperation = Op("b")
        broken.Halt = ScheduledHalt.InvalidDefinition
        Dim blocked As ScheduledCommandState = Cmd(ScheduledPageCommand.Edit, One(broken), noRows)
        Assert.False(blocked.Enabled)
        Assert.Equal(ScheduledText.IssueText(New ScheduledIssue(ScheduledIssueCode.DefinitionUnreadable)), blocked.Reason)

        Dim walled As ScheduledOperation = Op("w")
        walled.Halt = ScheduledHalt.Wall
        Assert.True(Cmd(ScheduledPageCommand.Edit, One(walled), noRows).Enabled)
        Assert.True(Cmd(ScheduledPageCommand.Edit, One(Op("ok")), noRows).Enabled)
    End Sub

    <Fact, Trait("Kind", "Unit")>
    Public Sub Run_now_is_refused_while_the_operation_runs_or_waits_but_not_while_paused()
        Dim noRows As IReadOnlyList(Of ScheduledListRow) = New List(Of ScheduledListRow)()
        Dim reason As String = Localization.T("Эта операция уже выполняется или ждёт очереди.")
        Dim running As ScheduledCommandState = Cmd(ScheduledPageCommand.RunNow, One(Op("r"), running:=True), noRows)
        Assert.False(running.Enabled)
        Assert.Equal(reason, running.Reason)
        Dim queued As ScheduledCommandState = Cmd(ScheduledPageCommand.RunNow, One(Op("q"), queued:=True), noRows)
        Assert.False(queued.Enabled)
        Assert.Equal(reason, queued.Reason)
        Assert.False(Cmd(ScheduledPageCommand.RunNow, Nothing, noRows).Enabled)
        Dim idle As ScheduledCommandState = Cmd(ScheduledPageCommand.RunNow, One(Op("i")), noRows, paused:=True)
        Assert.True(idle.Enabled)
        Assert.Equal("", idle.Reason)
    End Sub

    <Fact, Trait("Kind", "Unit")>
    Public Sub Run_all_answers_paused_first_then_nothing_enabled()
        Dim enabledRows As IReadOnlyList(Of ScheduledListRow) = Rows(False, True, Plain(Op("a")))
        Dim disabledRows As IReadOnlyList(Of ScheduledListRow) = Rows(False, True, Plain(Op("b", enabled:=False)))

        Dim pausedState As ScheduledCommandState = Cmd(ScheduledPageCommand.RunAll, Nothing, enabledRows, paused:=True)
        Assert.False(pausedState.Enabled)
        Assert.Equal(Localization.T("Расписание приостановлено: сначала возобновите его."), pausedState.Reason)

        Dim nothingState As ScheduledCommandState = Cmd(ScheduledPageCommand.RunAll, Nothing, disabledRows)
        Assert.False(nothingState.Enabled)
        Assert.Equal(Localization.T("Нет включённых операций."), nothingState.Reason)

        Dim emptyState As ScheduledCommandState = Cmd(ScheduledPageCommand.RunAll, Nothing, New List(Of ScheduledListRow)())
        Assert.False(emptyState.Enabled)
        Assert.Equal(Localization.T("Нет включённых операций."), emptyState.Reason)

        Dim ok As ScheduledCommandState = Cmd(ScheduledPageCommand.RunAll, Nothing, enabledRows)
        Assert.True(ok.Enabled)
        Assert.Equal("", ok.Reason)
    End Sub

    <Fact, Trait("Kind", "Unit")>
    Public Sub Export_needs_at_least_one_operation()
        Dim none As ScheduledCommandState = Cmd(ScheduledPageCommand.Export, Nothing, New List(Of ScheduledListRow)())
        Assert.False(none.Enabled)
        Assert.Equal(Localization.T("Нет операций для экспорта."), none.Reason)
        Assert.True(Cmd(ScheduledPageCommand.Export, Nothing, Rows(False, True, Plain(Op("a", enabled:=False)))).Enabled)
    End Sub

    <Fact, Trait("Kind", "Unit")>
    Public Sub New_import_and_delete_need_only_the_engine_and_delete_a_selection()
        Dim noRows As IReadOnlyList(Of ScheduledListRow) = New List(Of ScheduledListRow)()
        Assert.True(Cmd(ScheduledPageCommand.[New], Nothing, noRows).Enabled)
        Assert.True(Cmd(ScheduledPageCommand.Import, Nothing, noRows).Enabled)
        Assert.True(Cmd(ScheduledPageCommand.[New], Nothing, noRows, paused:=True).Enabled)
        Assert.False(Cmd(ScheduledPageCommand.Delete, Nothing, noRows).Enabled)
        Assert.True(Cmd(ScheduledPageCommand.Delete, One(Op("d", enabled:=False)), noRows).Enabled)
        Assert.True(Cmd(ScheduledPageCommand.Delete, One(Op("r"), running:=True), noRows).Enabled)
    End Sub

    ' --- the rows ------------------------------------------------------------------------------------------------------

    <Fact, Trait("Kind", "Unit")>
    Public Sub A_paused_schedule_shows_a_dash_in_every_next_cell()
        Dim slot As DateTime = Morning.AddHours(3)
        Dim built As IReadOnlyList(Of ScheduledListRow) = Rows(True, True, Plain(Op("a", nextRun:=slot)), Plain(Op("b", nextRun:=slot)))
        Assert.Equal(2, built.Count)
        For Each row As ScheduledListRow In built
            Assert.Equal("-", row.NextText)
            Assert.False(row.NextAt.HasValue)
        Next
        Assert.Null(ScheduledListRows.NextOfAll(built))
    End Sub

    <Fact, Trait("Kind", "Unit")>
    Public Sub A_switched_off_schedule_shows_a_dash_and_a_running_one_shows_the_slot()
        Dim slot As DateTime = Morning.AddHours(3)
        Dim switchedOff As IReadOnlyList(Of ScheduledListRow) = Rows(False, False, Plain(Op("a", nextRun:=slot)))
        Assert.Equal("-", switchedOff(0).NextText)
        Dim live As IReadOnlyList(Of ScheduledListRow) = Rows(False, True, Plain(Op("a", nextRun:=slot)))
        Assert.Equal(slot, live(0).NextAt.Value)
        Assert.Equal(ScheduledText.WhenText(slot, Morning), live(0).NextText)
        Assert.Same(live(0), ScheduledListRows.NextOfAll(live))
    End Sub

    <Fact, Trait("Kind", "Unit")>
    Public Sub A_row_carries_the_name_without_the_prefix_and_the_short_action()
        Dim skipped As ScheduledOperation = Op("s", ScheduledAction.Backup)
        skipped.Record.SkippedSinceSuccess = True
        Dim row As ScheduledListRow = One(skipped)
        Assert.Equal("op-s", row.NameText)
        Assert.DoesNotContain("! ", row.NameText, StringComparison.Ordinal)
        Assert.True(row.Skipped)
        Assert.Equal(Localization.T("Резервная копия"), row.ActionText)
        Assert.Equal("s", row.Id)
        Assert.Equal(ScheduledText.ShortLocation(skipped.Source), row.SourceText)
        Assert.Equal(ScheduledText.ShortLocation(skipped.Destination), row.DestinationText)

        Dim delete As ScheduledListRow = One(Op("x", ScheduledAction.Delete))
        Assert.Equal("", delete.DestinationText)
        Assert.False(delete.Skipped)
    End Sub

    <Fact, Trait("Kind", "Unit")>
    Public Sub The_last_cell_is_toned_by_run_state_halt_and_outcome()
        Assert.Equal(ScheduledRowTone.Running, One(Op("a"), running:=True).LastTone)
        Assert.Equal(ScheduledRowTone.Normal, One(Op("b"), queued:=True).LastTone)
        Assert.Equal(ScheduledRowTone.Normal, One(Op("c")).LastTone)
        Dim walled As ScheduledOperation = Op("d")
        walled.Halt = ScheduledHalt.Wall
        Assert.Equal(ScheduledRowTone.Error, One(walled).LastTone)
        Dim failed As ScheduledOperation = Op("e")
        failed.Record.LastOutcome = ScheduledRunOutcome.Failed
        Assert.Equal(ScheduledRowTone.Error, One(failed).LastTone)
        Dim skipped As ScheduledOperation = Op("f")
        skipped.Record.LastOutcome = ScheduledRunOutcome.Skipped
        Assert.Equal(ScheduledRowTone.Warning, One(skipped).LastTone)
    End Sub

    <Fact, Trait("Kind", "Unit")>
    Public Sub The_next_of_all_is_the_soonest_enabled_slot()
        Dim built As IReadOnlyList(Of ScheduledListRow) = Rows(False, True,
            Plain(Op("late", nextRun:=Morning.AddHours(5))),
            Plain(Op("early", nextRun:=Morning.AddHours(2))),
            Plain(Op("off", enabled:=False, nextRun:=Morning.AddHours(1))))
        Assert.Equal("early", ScheduledListRows.NextOfAll(built).Id)
        Assert.Null(ScheduledListRows.NextOfAll(New List(Of ScheduledListRow)()))
    End Sub

    <Fact, Trait("Kind", "Unit")>
    Public Sub The_status_line_and_the_head_summary_count_the_rows()
        Dim failed As ScheduledOperation = Op("f", nextRun:=Morning.AddHours(4))
        failed.Record.LastOutcome = ScheduledRunOutcome.Failed
        Dim built As IReadOnlyList(Of ScheduledListRow) = Rows(False, True,
            New ScheduledOperationState(Op("run", nextRun:=Morning.AddHours(2)), True, False),
            Plain(failed), Plain(Op("off", enabled:=False)))
        Dim nextText As String = ScheduledListRows.NextOfAll(built).NextText
        Assert.Equal(Localization.TF("Операций: {0} - включено: {1} - выполняется: {2} - с ошибкой: {3} - следующая: {4}", 3, 2, 1, 1, nextText),
                     ScheduledListRows.StatusLine(built))
        Assert.Equal(Localization.TF("{0} - операций: {1} - следующая: {2}", Localization.T("включено"), 3, nextText),
                     ScheduledListRows.HeadSummary(True, True, False, built))
        Assert.Equal(Localization.TF("{0} - операций нет", Localization.T("не запущено")),
                     ScheduledListRows.HeadSummary(False, True, False, New List(Of ScheduledListRow)()))
        Assert.StartsWith(Localization.T("выключено"), ScheduledListRows.HeadSummary(True, False, False, built), StringComparison.Ordinal)
        Assert.StartsWith(Localization.T("приостановлено"), ScheduledListRows.HeadSummary(True, True, True, built), StringComparison.Ordinal)
    End Sub

    <Fact, Trait("Kind", "Unit")>
    Public Sub The_head_is_an_alarm_for_each_of_its_five_causes_and_quiet_otherwise()
        Dim enabledRows As IReadOnlyList(Of ScheduledListRow) = Rows(False, True, Plain(Op("a")))
        Dim noRows As IReadOnlyList(Of ScheduledListRow) = New List(Of ScheduledListRow)()
        Assert.False(ScheduledListRows.HeadIsAlarm(True, True, False, False, True, enabledRows))
        Assert.True(ScheduledListRows.HeadIsAlarm(False, True, False, False, True, enabledRows))
        Assert.True(ScheduledListRows.HeadIsAlarm(True, False, False, False, True, enabledRows))
        Assert.True(ScheduledListRows.HeadIsAlarm(True, True, True, False, True, enabledRows))
        Assert.True(ScheduledListRows.HeadIsAlarm(True, True, False, True, True, enabledRows))
        Assert.True(ScheduledListRows.HeadIsAlarm(True, True, False, False, False, enabledRows))
        ' Autostart off is an alarm only while at least one operation is enabled.
        Assert.False(ScheduledListRows.HeadIsAlarm(True, True, False, False, False, noRows))
        Assert.False(ScheduledListRows.HeadIsAlarm(True, True, False, False, False, Rows(False, True, Plain(Op("b", enabled:=False)))))
    End Sub

    ' --- the texts ---------------------------------------------------------------------------------------------------------

    <Fact, Trait("Kind", "Unit")>
    Public Sub The_short_action_name_shortens_only_fill_and_backup()
        Assert.Equal(Localization.T("Заполнение места"), ScheduledText.ShortActionName(ScheduledAction.FillFreeSpace))
        Assert.Equal(Localization.T("Резервная копия"), ScheduledText.ShortActionName(ScheduledAction.Backup))
        For Each action As ScheduledAction In {ScheduledAction.Copy, ScheduledAction.Move, ScheduledAction.Delete, ScheduledAction.Archive}
            Assert.Equal(ScheduledText.ActionName(action), ScheduledText.ShortActionName(action))
        Next
        Assert.Equal(6, [Enum].GetValues(GetType(ScheduledAction)).Length)
    End Sub

    <Fact, Trait("Kind", "Unit")>
    Public Sub The_feature_state_text_names_both_states()
        Assert.Equal(Localization.T("Расписание на этом компьютере включено."), ScheduledText.FeatureStateText(True))
        Assert.Equal(Localization.T("Расписание на этом компьютере выключено."), ScheduledText.FeatureStateText(False))
        Assert.NotEqual(ScheduledText.FeatureStateText(True), ScheduledText.FeatureStateText(False))
    End Sub

    ' --- the failure endpoint -----------------------------------------------------------------------------------------

    Private Shared Function Found(host As String, port As Integer) As Func(Of String, ResourceDescriptor)
        Return Function(id As String) If(id = "known", New ResourceDescriptor With {.Id = id, .Host = host, .Port = port}, Nothing)
    End Function

    Private Shared Function ResourceOp() As ScheduledOperation
        Dim result As ScheduledOperation = Op("net")
        result.Source.Path = "C:\local"
        result.Destination.Kind = ScheduledLocationKind.Resource
        result.Destination.ResourceId = "known"
        Return result
    End Function

    <Fact, Trait("Kind", "Unit")>
    Public Sub An_sftp_side_with_a_host_is_the_endpoint_of_a_wall_a_failure_or_a_refusal()
        For Each outcome As ScheduledRunOutcome In {ScheduledRunOutcome.Wall, ScheduledRunOutcome.Failed, ScheduledRunOutcome.Refused}
            Dim host As String = "stale"
            Dim port As Integer = 99
            Dim failure As New ScheduledFailureInfo("net", "op-net", outcome, "")
            Assert.True(ScheduledFailureEndpoint.TryFind(failure, ResourceOp(), Found("nas.example", 2222), host, port))
            Assert.Equal("nas.example", host)
            Assert.Equal(2222, port)
        Next
    End Sub

    <Fact, Trait("Kind", "Unit")>
    Public Sub No_endpoint_for_a_path_side_a_good_outcome_or_a_resource_without_a_host()
        Dim host As String = "stale"
        Dim port As Integer = 99
        Dim wall As New ScheduledFailureInfo("net", "op-net", ScheduledRunOutcome.Wall, "")
        Assert.False(ScheduledFailureEndpoint.TryFind(wall, Op("local"), Found("nas.example", 22), host, port))
        Assert.Equal("", host)
        Assert.Equal(0, port)

        Dim ok As New ScheduledFailureInfo("net", "op-net", ScheduledRunOutcome.Ok, "")
        Assert.False(ScheduledFailureEndpoint.TryFind(ok, ResourceOp(), Found("nas.example", 22), host, port))
        Assert.Equal("", host)
        Assert.False(ScheduledFailureEndpoint.TryFind(New ScheduledFailureInfo("net", "op-net", ScheduledRunOutcome.Cancelled, ""),
                                                      ResourceOp(), Found("nas.example", 22), host, port))

        Assert.False(ScheduledFailureEndpoint.TryFind(wall, ResourceOp(), Found("  ", 22), host, port))
        Assert.False(ScheduledFailureEndpoint.TryFind(wall, ResourceOp(), Function(id As String) CType(Nothing, ResourceDescriptor), host, port))
        Assert.False(ScheduledFailureEndpoint.TryFind(Nothing, ResourceOp(), Found("nas.example", 22), host, port))
        Assert.False(ScheduledFailureEndpoint.TryFind(wall, Nothing, Found("nas.example", 22), host, port))
    End Sub

    ''' <summary>FMSWIN-0773: the name such a resource is kept under is not an address, so the diagnosis asks about its exchange server.</summary>
    <Fact, Trait("Kind", "Unit")>
    Public Sub A_resource_with_no_direct_address_is_diagnosed_at_its_exchange_server()
        Dim host As String = "stale"
        Dim port As Integer = 99
        Dim wall As New ScheduledFailureInfo("net", "op-net", ScheduledRunOutcome.Wall, "")
        Dim away As Func(Of String, ResourceDescriptor) =
            Function(id As String) New ResourceDescriptor With {.Id = id, .Host = "192.168.1.23", .Port = 2022, .NoDirectAddress = True}
        Dim server As ExchangeServerAddress = Nothing
        Assert.True(ExchangeServerAddress.TryParse("exchange.example.net:22022", server))
        Assert.True(ScheduledFailureEndpoint.TryFind(wall, ResourceOp(), away, host, port, Function(d As ResourceDescriptor) server))
        Assert.Equal("exchange.example.net", host)
        Assert.Equal(22022, port)

        Assert.False(ScheduledFailureEndpoint.TryFind(wall, ResourceOp(), away, host, port, Function(d As ResourceDescriptor) CType(Nothing, ExchangeServerAddress)))
        Assert.Equal("", host)
        Assert.Equal(0, port)
    End Sub

    <Fact, Trait("Kind", "Unit")>
    Public Sub Last_result_includes_delete_verdict_from_history_and_ignores_non_delete_verdicts()
        Dim delOp As ScheduledOperation = Op("del", ScheduledAction.Delete)
        delOp.Record.LastOutcome = ScheduledRunOutcome.Ok
        delOp.Record.LastFileCount = 4

        Dim archOp As ScheduledOperation = Op("arch", ScheduledAction.Archive)
        archOp.DeleteOriginalsAfterVerify = True
        archOp.Record.LastOutcome = ScheduledRunOutcome.Ok
        archOp.Record.LastFileCount = 3

        Dim backupOp As ScheduledOperation = Op("bak", ScheduledAction.Backup)
        backupOp.Record.LastOutcome = ScheduledRunOutcome.Ok
        backupOp.Record.LastFileCount = 1

        Dim entries As New List(Of JournalEntry) From {
            New JournalEntry With {.OperationId = "del", .Kind = "run", .Code = "ok", .Verdict = "recycle"},
            New JournalEntry With {.OperationId = "del", .Kind = "run", .Code = "ok", .Verdict = "permanent:NoBinOnNetwork"},
            New JournalEntry With {.OperationId = "arch", .Kind = "run", .Code = "ok", .Verdict = "recycle"},
            New JournalEntry With {.OperationId = "bak", .Kind = "run", .Code = "ok", .Verdict = "backup:gen=1"}
        }
        Dim verdicts As Dictionary(Of String, String) = ScheduledHistoryRows.LastOkVerdicts(entries)
        Dim built As IReadOnlyList(Of ScheduledListRow) = ScheduledListRows.Build(
            New ScheduledOperationState() {Plain(delOp), Plain(archOp), Plain(backupOp)},
            paused:=False, featureOn:=True, now:=Morning, lastVerdicts:=verdicts)

        Assert.Equal(Localization.TF("Выполнено: {0}", ScheduledText.FileCountText(4)) & " (" & Localization.T("в Корзину") & ")", built(0).LastText)
        Assert.Equal(Localization.TF("Выполнено: {0}", ScheduledText.FileCountText(3)) & " (" & Localization.T("в Корзину") & ")", built(1).LastText)
        Assert.Equal(Localization.TF("Выполнено: {0}", ScheduledText.FileCountText(1)), built(2).LastText)
    End Sub

    <Fact, Trait("Kind", "Unit")>
    Public Sub Clock_and_date_time_helpers_always_zero_pad_hours()
        Dim fiveAm As New DateTime(2026, 12, 22, 5, 0, 0)
        Dim fourThirty As New DateTime(2026, 12, 22, 4, 30, 5)
        Dim nextDayFiveAm As New DateTime(2026, 12, 23, 5, 0, 0)

        Assert.Equal("05:00", ScheduledText.ClockTimeText(fiveAm))
        Assert.Equal("04:30", ScheduledText.ClockTimeText(fourThirty))
        Assert.EndsWith(" 05:00", ScheduledText.ShortDateTimeText(fiveAm), StringComparison.Ordinal)
        Assert.EndsWith(" 04:30", ScheduledText.ShortDateTimeText(fourThirty), StringComparison.Ordinal)
        Assert.EndsWith(" 04:30:05", ScheduledText.FullDateTimeText(fourThirty), StringComparison.Ordinal)
        Assert.Equal(Localization.LtrValue("05:00"), ScheduledText.WhenText(fiveAm, fiveAm))
        Assert.EndsWith(" 05:00", Localization.PlainValue(ScheduledText.WhenText(nextDayFiveAm, fiveAm)), StringComparison.Ordinal)
    End Sub

    <Fact, Trait("Kind", "Unit")>
    Public Sub Unreadable_files_are_reported_in_status_line_head_summary_alarm_and_warning_text()
        Dim built As IReadOnlyList(Of ScheduledListRow) = Rows(False, True, Plain(Op("a", nextRun:=Morning.AddHours(2))))
        Dim baseStatus As String = ScheduledListRows.StatusLine(built, 0)
        Dim warnedStatus As String = ScheduledListRows.StatusLine(built, 2)
        Assert.Equal(ScheduledListRows.StatusLine(built), baseStatus)
        Assert.Equal(Localization.TF("{0} - пропущено повреждённых: {1}", baseStatus, 2), warnedStatus)

        Dim baseHead As String = ScheduledListRows.HeadSummary(True, True, False, built, 0)
        Dim warnedHead As String = ScheduledListRows.HeadSummary(True, True, False, built, 1)
        Assert.Equal(Localization.TF("{0} - пропущено повреждённых: {1}", baseHead, 1), warnedHead)

        Assert.False(ScheduledListRows.HeadIsAlarm(True, True, False, False, True, built, 0))
        Assert.True(ScheduledListRows.HeadIsAlarm(True, True, False, False, True, built, 1))

        Assert.Equal("", ScheduledText.UnreadableFilesText(Array.Empty(Of String)()))
        Assert.Equal(
            Localization.TF("Не удалось прочитать файл операции {0} - он пропущен, остальные операции работают. Исправьте или удалите повреждённый файл в папке списка.",
                            Localization.LtrValue("bad1.json")),
            ScheduledText.UnreadableFilesText(New String() {"bad1.json"}))
        Assert.Equal(
            Localization.TF("Не удалось прочитать файлы операций ({0}): {1} - они пропущены, остальные операции работают. Исправьте или удалите повреждённые файлы в папке списка.",
                            2, Localization.LtrValue("bad1.json") & ", " & Localization.LtrValue("bad2.json")),
            ScheduledText.UnreadableFilesText(New String() {"bad1.json", "bad2.json"}))
        Dim fourFiles As String() = {"a.json", "b.json", "c.json", "d.json"}
        Dim expectedShown As String = Localization.TF("{0} и ещё {1}",
                                                      String.Join(", ", New String() {Localization.LtrValue("a.json"), Localization.LtrValue("b.json"), Localization.LtrValue("c.json")}),
                                                      1)
        Assert.Equal(
            Localization.TF("Не удалось прочитать файлы операций ({0}): {1} - они пропущены, остальные операции работают. Исправьте или удалите повреждённые файлы в папке списка.",
                            4, expectedShown),
            ScheduledText.UnreadableFilesText(fourFiles))
    End Sub

End Class
