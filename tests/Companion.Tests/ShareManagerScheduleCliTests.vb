Option Strict On
Option Explicit On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Threading.Tasks
Imports FastMediaSorterCompanion
Imports FastMediaSorterCompanion.AppCommands
Imports Xunit
Imports Sza.AppCommandsKit

''' <summary>
''' Ticket L0345: <c>schedule add</c>, <c>schedule remove</c>, <c>schedule run</c> and <c>schedule history</c> -
''' parser rules, upsert idempotence, editor-parity refusals, non-destructive remove, single/all/wait execution
''' and journal projection.
''' </summary>
<Collection(ScheduledCollection.Name)>
Public Class ShareManagerScheduleCliTests

    Private Shared Function ParseKit(words As String(), ByRef parsed As AppParsedCommand) As AppCommandRefusal
        Dim result As AppCommandParseResult = AppCommandParser.Parse(
            ShareManagerCommandTable.BuildForParse(), words, AppCommandsProtocol.FmsParseOptions)
        parsed = result.Parsed
        Return result.Refusal
    End Function

    Private Shared ReadOnly FixedZone As TimeZoneInfo = TimeZoneInfo.CreateCustomTimeZone("fms-sched-cli-test", TimeSpan.FromHours(1), "fms-sched-cli-test", "fms-sched-cli-test")

    Private NotInheritable Class Kit
        Implements IDisposable

        Friend ReadOnly Tree As New ScratchTree()
        Friend ReadOnly Hive As New ScratchHive()
        Friend ReadOnly Clock As ManualClock
        Friend ReadOnly Timers As New RecordingTimers()
        Friend ReadOnly Store As ScheduledStore
        Friend ReadOnly Journal As ScheduledJournal
        Friend ReadOnly Services As ScheduledServices
        Friend ReadOnly Engine As ScheduledEngine
        Friend Property FileDoExe As String
        Friend Property FileDoSupportsGenerations As Boolean = True
        Friend Property FileDoSupportsDatedRetention As Boolean = True
        Friend Property FileDoSupportsSkipLinks As Boolean = True
        Friend Property FileDoSupportsExcludes As Boolean = True

        Friend Sub New(start As DateTime)
            Clock = New ManualClock(start)
            Dim folder As String = Tree.Dir("state")
            FileDoExe = Tree.Write("tools\filedo.exe", "stub")
            Store = New ScheduledStore(folder)
            Journal = New ScheduledJournal(folder)
            Services = New ScheduledServices With {
                .Clock = AddressOf Clock.Read,
                .TimeZone = Function() FixedZone,
                .Protection = ProtectedFolders.ForThisMachine(),
                .LocateFileDo = Function() FileDoExe,
                .FileDoHasBackupGenerations = Function(exe) FileDoSupportsGenerations,
                .FileDoHasBackupDatedRetention = Function(exe) FileDoSupportsDatedRetention,
                .FileDoHasBackupSkipLinks = Function(exe) FileDoSupportsSkipLinks,
                .FileDoHasBackupExcludes = Function(exe) FileDoSupportsExcludes,
                .BackupRunFolder = Function() Tree.Dir("backup-runs")}
            Engine = New ScheduledEngine(Store, Journal, Services, Timers) With {.CatchUpDelay = TimeSpan.Zero}
        End Sub

        Public Sub Dispose() Implements IDisposable.Dispose
            Engine.Dispose()
            Hive.Dispose()
            Tree.Dispose()
        End Sub
    End Class

    Private Shared Function ParseOk(ParamArray words As String()) As AppParsedCommand
        Dim parsed As AppParsedCommand = Nothing
        Dim refusal As AppCommandRefusal = ParseKit(words, parsed)
        Assert.True(refusal Is Nothing, "refused: " & If(refusal Is Nothing, "", AppCommandsProtocol.MapParseDetail(refusal).ToString() & " " & refusal.OffendingWord))
        Return parsed
    End Function

    Private Shared Function ParseFail(ParamArray words As String()) As AppCommandRefusal
        Dim parsed As AppParsedCommand = Nothing
        Dim refusal As AppCommandRefusal = ParseKit(words, parsed)
        Assert.NotNull(refusal)
        Return refusal
    End Function

    Private Shared Function RoundTrip(resp As AppCommandResponse) As AppCommandResponse
        Dim back As AppCommandResponse = Nothing
        Assert.True(AppCommandsProtocol.TryReadResponse(AppCommandsProtocol.WriteResponseLine(resp), back))
        Return back
    End Function

    ' --- schedule add --------------------------------------------------------------------------------------

    <Fact>
    Public Sub Schedule_add_creates_daily_backup_at_1300_and_schedule_list_shows_it()
        Using kit As New Kit(New DateTime(2026, 11, 17, 10, 0, 0))
            kit.Engine.Start()
            Dim src As String = kit.Tree.Dir("src", "ProjA")
            Dim dst As String = kit.Tree.Dir("dst", "Backups")

            Dim parsed As AppParsedCommand = ParseOk("schedule", "add", "--action", "backup", "--source", src, "--destination", dst, "--daily", "13:00", "--keep", "14", "--name", "ProjA")
            Dim response As AppCommandResponse = ShareManagerScheduleCli.ScheduleAdd(kit.Engine, parsed, kit.Tree.Root, "req-1")

            Assert.Equal(AppCommandStatus.Done, response.Status)
            Assert.Equal(AppExitCode.Done, response.ExitCode)
            Assert.NotNull(response.Data)
            Dim id As String = AppCommandsProtocol.GetString(response.Data, "id")
            Assert.False(String.IsNullOrEmpty(id))
            Assert.True(AppCommandsProtocol.GetBool(response.Data, "created", False))
            Assert.Equal("2026-11-17T13:00:00+01:00", AppCommandsProtocol.GetString(response.Data, "nextRun"))

            Dim op As ScheduledOperation = kit.Engine.TryGet(id)
            Assert.NotNull(op)
            Assert.True(op.Enabled)
            Assert.Equal(ScheduledAction.Backup, op.Action)
            Assert.Equal(13 * 60, op.AnchorMinutes)
            Assert.Equal(ScheduleMath.MinutesPerDay, op.IntervalMinutes)
            Assert.Equal(14, op.BackupKeepCount)
            Assert.Equal("ProjA", op.Name)

            Dim listed As AppJsonValue = ShareManagerObserve.ScheduleListData(kit.Store.LoadAll(), kit.Clock.Now, FixedZone)
            Dim rows As IReadOnlyList(Of AppJsonValue) = listed.Find("operations").Items
            Assert.Single(rows)
            Dim row As AppJsonValue = rows(0)
            Assert.Equal(id, AppCommandsProtocol.GetString(row, "id"))
            Assert.Equal("backup", AppCommandsProtocol.GetString(row, "action"))
            Assert.Equal("2026-11-17T13:00:00+01:00", AppCommandsProtocol.GetString(row, "nextRun"))
        End Using
    End Sub

    <Fact>
    Public Sub Schedule_add_twice_with_same_action_source_and_destination_updates_existing_id()
        Using kit As New Kit(New DateTime(2026, 11, 17, 10, 0, 0))
            kit.Engine.Start()
            Dim src As String = kit.Tree.Dir("src", "ProjA")
            Dim dst As String = kit.Tree.Dir("dst", "Backups")

            Dim first As AppCommandResponse = ShareManagerScheduleCli.ScheduleAdd(
                kit.Engine, ParseOk("schedule", "add", "--action", "backup", "--source", src, "--destination", dst, "--daily", "13:00"),
                kit.Tree.Root, "req-1")
            Dim firstId As String = AppCommandsProtocol.GetString(first.Data, "id")
            Assert.True(AppCommandsProtocol.GetBool(first.Data, "created", False))

            ' Trailing slash and different casing still match the same identity.
            Dim second As AppCommandResponse = ShareManagerScheduleCli.ScheduleAdd(
                kit.Engine, ParseOk("schedule", "add", "--action", "backup", "--source", src.ToUpperInvariant() & "\", "--destination", dst & "\", "--daily", "14:30", "--keep", "30"),
                kit.Tree.Root, "req-2")
            Assert.Equal(AppExitCode.Done, second.ExitCode)
            Assert.Equal(firstId, AppCommandsProtocol.GetString(second.Data, "id"))
            Assert.False(AppCommandsProtocol.GetBool(second.Data, "created", True))
            Assert.Single(kit.Engine.Snapshot())
            Assert.Equal(14 * 60 + 30, kit.Engine.TryGet(firstId).AnchorMinutes)
            Assert.Equal(30, kit.Engine.TryGet(firstId).BackupKeepCount)
        End Using
    End Sub

    <Fact>
    Public Sub Schedule_add_refuses_editor_invalid_definitions_and_bad_filedo_with_exit_10()
        Using kit As New Kit(New DateTime(2026, 11, 17, 10, 0, 0))
            kit.Engine.Start()
            Dim src As String = kit.Tree.Dir("src", "ProjA")
            Dim inside As String = kit.Tree.Dir("src", "ProjA", "sub")
            Dim dst As String = kit.Tree.Dir("dst", "Backups")

            ' Missing required options -> parser exit 10
            Assert.Equal(AppCommandReason.BadArgument, ParseFail("schedule", "add", "--action", "backup").Reason)

            ' Unsupported action -> parser exit 10
            Assert.Equal(AppCommandReason.BadArgument, ParseFail("schedule", "add", "--action", "copy", "--source", src, "--destination", dst, "--daily", "13:00").Reason)

            ' Destination inside source -> editor refusal exit 10
            Dim insideResp As AppCommandResponse = ShareManagerScheduleCli.ScheduleAdd(
                kit.Engine, ParseOk("schedule", "add", "--action", "backup", "--source", src, "--destination", inside, "--daily", "13:00"),
                kit.Tree.Root, "req-inside")
            Assert.Equal(AppExitCode.Usage, insideResp.ExitCode)
            Assert.Equal(AppCommandReason.BadArgument, insideResp.Reason)
            Assert.Empty(kit.Engine.Snapshot())

            ' Keep count out of 1..999 -> exit 10
            Dim keepZero As AppCommandResponse = ShareManagerScheduleCli.ScheduleAdd(
                kit.Engine, ParseOk("schedule", "add", "--action", "backup", "--source", src, "--destination", dst, "--daily", "13:00", "--keep", "0"),
                kit.Tree.Root, "req-keep0")
            Assert.Equal(AppExitCode.Usage, keepZero.ExitCode)
            Dim keepOver As AppCommandResponse = ShareManagerScheduleCli.ScheduleAdd(
                kit.Engine, ParseOk("schedule", "add", "--action", "backup", "--source", src, "--destination", dst, "--daily", "13:00", "--keep", "1000"),
                kit.Tree.Root, "req-keep1000")
            Assert.Equal(AppExitCode.Usage, keepOver.ExitCode)

            ' Bad --daily time -> exit 10
            Dim badTime As AppCommandResponse = ShareManagerScheduleCli.ScheduleAdd(
                kit.Engine, ParseOk("schedule", "add", "--action", "backup", "--source", src, "--destination", dst, "--daily", "25:00"),
                kit.Tree.Root, "req-time")
            Assert.Equal(AppExitCode.Usage, badTime.ExitCode)

            ' FileDO without numbered generation support -> exit 10, nothing saved
            kit.FileDoSupportsGenerations = False
            Dim noGen As AppCommandResponse = ShareManagerScheduleCli.ScheduleAdd(
                kit.Engine, ParseOk("schedule", "add", "--action", "backup", "--source", src, "--destination", dst, "--daily", "13:00"),
                kit.Tree.Root, "req-nogen")
            Assert.Equal(AppExitCode.Usage, noGen.ExitCode)
            Assert.Contains("FileDO", noGen.Message)
            Assert.Empty(kit.Engine.Snapshot())

            ' Missing FileDO -> exit 10, nothing saved
            kit.FileDoExe = ""
            Dim noExe As AppCommandResponse = ShareManagerScheduleCli.ScheduleAdd(
                kit.Engine, ParseOk("schedule", "add", "--action", "backup", "--source", src, "--destination", dst, "--daily", "13:00"),
                kit.Tree.Root, "req-noexe")
            Assert.Equal(AppExitCode.Usage, noExe.ExitCode)
            Assert.Empty(kit.Engine.Snapshot())
        End Using
    End Sub

    <Fact>
    Public Sub Schedule_add_refuses_missing_source_or_destination_without_saving()
        Using kit As New Kit(New DateTime(2026, 11, 17, 10, 0, 0))
            kit.Engine.Start()
            Dim src As String = kit.Tree.Dir("src", "ProjA")
            Dim dst As String = kit.Tree.Dir("dst", "Backups")
            Dim missingSrc As String = Path.Combine(kit.Tree.Root, "no-such-src")
            Dim missingDst As String = Path.Combine(kit.Tree.Root, "no-such-dst")

            Dim badSrc As AppCommandResponse = ShareManagerScheduleCli.ScheduleAdd(
                kit.Engine, ParseOk("schedule", "add", "--action", "backup", "--source", missingSrc, "--destination", dst, "--daily", "13:00"),
                kit.Tree.Root, "req-nosrc")
            Assert.Equal(AppExitCode.NotReady, badSrc.ExitCode)
            Assert.Equal(AppCommandReason.TargetMissing, badSrc.Reason)
            Assert.Contains(missingSrc, badSrc.Message)
            Assert.Empty(kit.Engine.Snapshot())

            Dim badDst As AppCommandResponse = ShareManagerScheduleCli.ScheduleAdd(
                kit.Engine, ParseOk("schedule", "add", "--action", "backup", "--source", src, "--destination", missingDst, "--daily", "13:00"),
                kit.Tree.Root, "req-nodst")
            Assert.Equal(AppExitCode.NotReady, badDst.ExitCode)
            Assert.Equal(AppCommandReason.TargetMissing, badDst.Reason)
            Assert.Contains(missingDst, badDst.Message)
            Assert.Empty(kit.Engine.Snapshot())
        End Using
    End Sub

    ' --- schedule remove -----------------------------------------------------------------------------------

    <Fact>
    Public Sub Schedule_remove_deletes_definition_only_and_keeps_backup_files()
        Using kit As New Kit(New DateTime(2026, 11, 17, 10, 0, 0))
            kit.Engine.Start()
            Dim src As String = kit.Tree.Dir("src", "ProjA")
            Dim dst As String = kit.Tree.Dir("dst", "Backups")
            Dim backupZip As String = kit.Tree.Write("dst\Backups\ProjA_001.zip", "archive-bytes")

            Dim added As AppCommandResponse = ShareManagerScheduleCli.ScheduleAdd(
                kit.Engine, ParseOk("schedule", "add", "--action", "backup", "--source", src, "--destination", dst, "--daily", "13:00", "--name", "ProjA"),
                kit.Tree.Root, "req-add")
            Dim id As String = AppCommandsProtocol.GetString(added.Data, "id")

            Dim removed As AppCommandResponse = ShareManagerScheduleCli.ScheduleRemove(kit.Engine, ParseOk("schedule", "remove", "ProjA"), "req-rm")
            Assert.Equal(AppExitCode.Done, removed.ExitCode)
            Assert.Equal(id, AppCommandsProtocol.GetString(removed.Data, "id"))
            Assert.True(AppCommandsProtocol.GetBool(removed.Data, "removed", False))
            Assert.Empty(kit.Engine.Snapshot())
            Assert.Null(kit.Store.TryLoad(id))
            Assert.True(File.Exists(backupZip))

            Dim second As AppCommandResponse = ShareManagerScheduleCli.ScheduleRemove(kit.Engine, ParseOk("schedule", "remove", id), "req-rm2")
            Assert.Equal(AppExitCode.NotReady, second.ExitCode)
            Assert.Equal(AppCommandReason.TargetMissing, second.Reason)
        End Using
    End Sub

    <Fact>
    Public Sub Schedule_remove_refuses_ambiguous_name_with_exit_10()
        Using kit As New Kit(New DateTime(2026, 11, 17, 10, 0, 0))
            kit.Engine.Start()
            Dim dst As String = kit.Tree.Dir("dst", "Backups")
            ShareManagerScheduleCli.ScheduleAdd(kit.Engine, ParseOk("schedule", "add", "--action", "backup", "--source", kit.Tree.Dir("src", "A"), "--destination", dst, "--daily", "13:00", "--name", "Same"), kit.Tree.Root, "1")
            ShareManagerScheduleCli.ScheduleAdd(kit.Engine, ParseOk("schedule", "add", "--action", "backup", "--source", kit.Tree.Dir("src", "B"), "--destination", dst, "--daily", "13:00", "--name", "Same"), kit.Tree.Root, "2")

            Dim resp As AppCommandResponse = ShareManagerScheduleCli.ScheduleRemove(kit.Engine, ParseOk("schedule", "remove", "Same"), "req-amb")
            Assert.Equal(AppExitCode.Usage, resp.ExitCode)
            Assert.Equal(AppCommandReason.BadArgument, resp.Reason)
            Assert.Equal(2, kit.Engine.Snapshot().Count)
        End Using
    End Sub

    ' --- schedule run --------------------------------------------------------------------------------------

    <Fact>
    Public Sub Schedule_run_requires_target_or_all_and_never_both()
        Assert.Equal(AppCommandReason.BadArgument, ParseFail("schedule", "run").Reason)
        Assert.Equal(AppCommandReason.BadArgument, ParseFail("schedule", "run", "op1", "--all").Reason)
    End Sub

    <Fact>
    Public Async Function Schedule_run_queues_at_once_or_waits_for_outcome() As Task
        Using kit As New Kit(New DateTime(2026, 11, 17, 10, 0, 0))
            kit.Services.LaunchFill = Function(launch, ct) As FillLaunchOutcome
                                          Dim eventsPath As String = launch.Arguments(launch.Arguments.IndexOf("--events") + 1)
                                          File.WriteAllText(eventsPath, "{""schemaVersion"":1,""kind"":""result"",""data"":{""verdict"":""Done"",""numbers"":{""generation"":3,""retiredGeneration"":1,""keepCount"":7,""files"":12,""bytes"":4096}}}" & vbLf)
                                          Return New FillLaunchOutcome With {.Started = True, .ExitCode = 0}
                                      End Function
            kit.Engine.Start()
            Dim src As String = kit.Tree.Dir("src", "ProjA")
            Dim dst As String = kit.Tree.Dir("dst", "Backups")
            ShareManagerScheduleCli.ScheduleAdd(kit.Engine, ParseOk("schedule", "add", "--action", "backup", "--source", src, "--destination", dst, "--daily", "13:00", "--name", "ProjA"), kit.Tree.Root, "add")

            ' Wait mode returns the run's outcome (0 on Passed)
            Dim waited As AppCommandResponse = RoundTrip(Await ShareManagerScheduleCli.ScheduleRunAsync(kit.Engine, ParseOk("schedule", "run", "ProjA", "--wait"), "run-w"))
            Assert.Equal(AppCommandStatus.Done, waited.Status)
            Assert.Equal(AppExitCode.Done, waited.ExitCode)
            Assert.True(AppCommandsProtocol.GetBool(waited.Data, "completed", False))
            Assert.Equal(1, AppCommandsProtocol.GetInt(waited.Data, "succeeded", 0))
            Assert.Equal(0, AppCommandsProtocol.GetInt(waited.Data, "failed", -1))
            Assert.Equal("ok", AppCommandsProtocol.GetString(waited.Data, "outcome"))

            ' Non-wait mode queues and answers accepted immediately
            Dim queued As AppCommandResponse = RoundTrip(Await ShareManagerScheduleCli.ScheduleRunAsync(kit.Engine, ParseOk("schedule", "run", "--all"), "run-q"))
            Assert.Equal(AppCommandStatus.Accepted, queued.Status)
            Assert.Equal(AppExitCode.Done, queued.ExitCode)
            Assert.Equal(1, AppCommandsProtocol.GetInt(queued.Data, "queued", 0))
            Assert.False(AppCommandsProtocol.GetBool(queued.Data, "completed", True))
            Assert.Equal("queued", AppCommandsProtocol.GetString(queued.Data, "outcome"))
            Await kit.Engine.WhenIdleAsync()
        End Using
    End Function

    <Fact>
    Public Async Function Schedule_run_wait_propagates_failure_exit_code_and_handles_paused_or_missing() As Task
        Using kit As New Kit(New DateTime(2026, 11, 17, 10, 0, 0))
            kit.Services.LaunchFill = Function(launch, ct) As FillLaunchOutcome
                                          Dim eventsPath As String = launch.Arguments(launch.Arguments.IndexOf("--events") + 1)
                                          File.WriteAllText(eventsPath, "{""schemaVersion"":1,""kind"":""result"",""data"":{""verdict"":""Not proven"",""reasons"":[""disk-full""]}}" & vbLf)
                                          Return New FillLaunchOutcome With {.Started = True, .ExitCode = 13}
                                      End Function
            kit.Engine.Start()
            Dim src As String = kit.Tree.Dir("src", "ProjA")
            Dim dst As String = kit.Tree.Dir("dst", "Backups")
            ShareManagerScheduleCli.ScheduleAdd(kit.Engine, ParseOk("schedule", "add", "--action", "backup", "--source", src, "--destination", dst, "--daily", "13:00", "--name", "ProjA"), kit.Tree.Root, "add")

            Dim fullResp As AppCommandResponse = RoundTrip(Await ShareManagerScheduleCli.ScheduleRunAsync(kit.Engine, ParseOk("schedule", "run", "--all", "--wait"), "run-fail"))
            Assert.Equal(AppExitCode.Resources, fullResp.ExitCode)
            Assert.Equal(AppCommandReason.NoSpace, fullResp.Reason)
            Assert.Equal(1, AppCommandsProtocol.GetInt(fullResp.Data, "failed", 0))

            kit.Engine.Paused = True
            Dim pausedResp As AppCommandResponse = Await ShareManagerScheduleCli.ScheduleRunAsync(kit.Engine, ParseOk("schedule", "run", "--all"), "run-paused")
            Assert.Equal(AppExitCode.NotReady, pausedResp.ExitCode)
            Assert.Equal(AppCommandReason.Busy, pausedResp.Reason)

            Dim missingResp As AppCommandResponse = Await ShareManagerScheduleCli.ScheduleRunAsync(kit.Engine, ParseOk("schedule", "run", "NoSuchOp"), "run-missing")
            Assert.Equal(AppExitCode.NotReady, missingResp.ExitCode)
            Assert.Equal(AppCommandReason.TargetMissing, missingResp.Reason)
        End Using
    End Function

    ' --- schedule history ----------------------------------------------------------------------------------

    <Fact>
    Public Sub Schedule_history_prints_runs_generations_and_filters_by_operation_and_last()
        Using kit As New Kit(New DateTime(2026, 11, 17, 13, 0, 0))
            kit.Journal.Append(New JournalEntry With {
                .Timestamp = New DateTime(2026, 11, 16, 13, 0, 0),
                .Kind = "run", .Code = "ok", .OperationId = "id-a", .OperationName = "ProjA",
                .Trigger = "schedule", .Count = 10, .Bytes = 2048, .DurationMs = 500,
                .Verdict = "backup:gen=8;retired=1;keep=7;files=10;bytes=2048;exit=0", .Detail = ""})
            kit.Journal.Append(New JournalEntry With {
                .Timestamp = New DateTime(2026, 11, 17, 13, 0, 0),
                .Kind = "run", .Code = "wall", .OperationId = "id-b", .OperationName = "ProjB",
                .Trigger = "runNow", .Count = 0, .Bytes = 0, .DurationMs = 20,
                .Verdict = "", .Detail = "locked|P:\ProjB"})

            Dim allResp As AppCommandResponse = RoundTrip(ShareManagerScheduleCli.ScheduleHistoryResponse(
                kit.Journal, kit.Store, ParseOk("schedule", "history", "--last", "10"), FixedZone, "h-1"))
            Assert.Equal(AppExitCode.Done, allResp.ExitCode)
            Dim rows As IReadOnlyList(Of AppJsonValue) = allResp.Data.Find("entries").Items
            Assert.Equal(2, rows.Count)
            ' Newest first
            Dim firstRow As AppJsonValue = rows(0)
            Assert.Equal("2026-11-17T13:00:00+01:00", AppCommandsProtocol.GetString(firstRow, "time"))
            Assert.Equal("ProjB", AppCommandsProtocol.GetString(firstRow, "operation"))
            Assert.Equal("runNow", AppCommandsProtocol.GetString(firstRow, "trigger"))
            Assert.Equal("wall", AppCommandsProtocol.GetString(firstRow, "outcome"))
            Assert.Equal("locked|P:\ProjB", AppCommandsProtocol.GetString(firstRow, "detail"))

            Dim secondRow As AppJsonValue = rows(1)
            Assert.Equal("ProjA", AppCommandsProtocol.GetString(secondRow, "operation"))
            Assert.Equal(8, AppCommandsProtocol.GetInt(secondRow, "generation", -1))
            Assert.Equal(1, AppCommandsProtocol.GetInt(secondRow, "retiredGeneration", -1))
            Assert.Contains("files=10 | bytes=2048", allResp.Message)
            Assert.Contains("gen=8 retired=1", allResp.Message)

            Dim filtered As AppCommandResponse = ShareManagerScheduleCli.ScheduleHistoryResponse(
                kit.Journal, kit.Store, ParseOk("schedule", "history", "--operation", "ProjA", "--last", "1"), FixedZone, "h-2")
            Dim fRows As IReadOnlyList(Of AppJsonValue) = filtered.Data.Find("entries").Items
            Assert.Single(fRows)
            Assert.Equal("ProjA", AppCommandsProtocol.GetString(fRows(0), "operation"))
            Assert.Contains("files=10 | bytes=2048", filtered.Message)

            Dim badLast As AppCommandResponse = ShareManagerScheduleCli.ScheduleHistoryResponse(
                kit.Journal, kit.Store, ParseOk("schedule", "history", "--last", "0"), FixedZone, "h-3")
            Assert.Equal(AppExitCode.Usage, badLast.ExitCode)
            Assert.Equal(AppCommandReason.BadArgument, badLast.Reason)
        End Using
    End Sub

    <Fact>
    Public Sub Schedule_add_dated_retention_and_skip_links_updates_store_list_and_validates_conflicts()
        Using kit As New Kit(New DateTime(2026, 11, 17, 10, 0, 0))
            kit.Engine.Start()
            Dim src As String = kit.Tree.Dir("src", "FileDo")
            Dim dst As String = kit.Tree.Dir("dst", "Backups")

            ' --keep and --keep-days together, or --keep-monthly without --keep-days -> exit 10
            Dim bothResp As AppCommandResponse = ShareManagerScheduleCli.ScheduleAdd(
                kit.Engine, ParseOk("schedule", "add", "--action", "backup", "--source", src, "--destination", dst, "--daily", "13:00", "--keep", "7", "--keep-days", "7"),
                kit.Tree.Root, "req-both")
            Assert.Equal(AppExitCode.Usage, bothResp.ExitCode)

            Dim monthlyOnly As AppCommandResponse = ShareManagerScheduleCli.ScheduleAdd(
                kit.Engine, ParseOk("schedule", "add", "--action", "backup", "--source", src, "--destination", dst, "--daily", "13:00", "--keep-monthly"),
                kit.Tree.Root, "req-monthly")
            Assert.Equal(AppExitCode.Usage, monthlyOnly.ExitCode)

            ' FileDO lacking dated retention or skip-links -> exit 10 without saving, naming the specific missing capability
            kit.FileDoSupportsDatedRetention = False
            Dim noDated As AppCommandResponse = ShareManagerScheduleCli.ScheduleAdd(
                kit.Engine, ParseOk("schedule", "add", "--action", "backup", "--source", src, "--destination", dst, "--daily", "13:00", "--keep-days", "7", "--keep-monthly"),
                kit.Tree.Root, "req-nodated")
            Assert.Equal(AppExitCode.Usage, noDated.ExitCode)
            Assert.StartsWith(ScheduledText.DescribeDetail(FileDoBackupProbe.UnsupportedDatedCode), noDated.Message)
            Assert.Contains(kit.FileDoExe, noDated.Message)
            Assert.NotEqual(ScheduledText.DescribeDetail(FileDoBackupProbe.UnsupportedGenerationsCode), noDated.Message)
            Assert.Empty(kit.Engine.Snapshot())
            kit.FileDoSupportsDatedRetention = True

            kit.FileDoSupportsSkipLinks = False
            Dim noSkip As AppCommandResponse = ShareManagerScheduleCli.ScheduleAdd(
                kit.Engine, ParseOk("schedule", "add", "--action", "backup", "--source", src, "--destination", dst, "--daily", "13:00", "--keep-days", "7", "--skip-links"),
                kit.Tree.Root, "req-noskip")
            Assert.Equal(AppExitCode.Usage, noSkip.ExitCode)
            Assert.StartsWith(ScheduledText.DescribeDetail(FileDoBackupProbe.UnsupportedSkipLinksCode), noSkip.Message)
            Assert.Contains(kit.FileDoExe, noSkip.Message)
            Assert.NotEqual(ScheduledText.DescribeDetail(FileDoBackupProbe.UnsupportedGenerationsCode), noSkip.Message)
            kit.FileDoSupportsSkipLinks = True

            Dim okResp As AppCommandResponse = ShareManagerScheduleCli.ScheduleAdd(
                kit.Engine, ParseOk("schedule", "add", "--action", "backup", "--source", src, "--destination", dst, "--daily", "13:00", "--keep-days", "7", "--keep-monthly", "--skip-links", "--name", "FileDo"),
                kit.Tree.Root, "req-ok")
            Assert.Equal(AppExitCode.Done, okResp.ExitCode)
            Dim op As ScheduledOperation = kit.Engine.TryGet(AppCommandsProtocol.GetString(okResp.Data, "id"))
            Assert.Equal(BackupRetentionMode.Dated, op.BackupRetention)
            Assert.Equal(7, op.BackupKeepDays)
            Assert.True(op.BackupKeepMonthly)
            Assert.True(op.BackupSkipLinks)

            Dim listed As AppJsonValue = ShareManagerObserve.ScheduleListData(kit.Store.LoadAll(), kit.Clock.Now, FixedZone)
            Dim rows As IReadOnlyList(Of AppJsonValue) = listed.Find("operations").Items
            Dim row As AppJsonValue = rows(0)
            Assert.Equal("keep-days+keep-monthly", AppCommandsProtocol.GetString(row, "retention"))
            Assert.Equal(7, AppCommandsProtocol.GetInt(row, "keepDays", 0))
            Assert.True(AppCommandsProtocol.GetBool(row, "keepMonthly", False))
            Assert.True(AppCommandsProtocol.GetBool(row, "skipLinks", False))
        End Using
    End Sub

    <Fact>
    Public Sub Schedule_history_includes_dated_retention_numbers_and_skipped_links()
        Using kit As New Kit(New DateTime(2026, 11, 17, 13, 0, 0))
            kit.Journal.Append(New JournalEntry With {
                .Timestamp = New DateTime(2026, 11, 17, 13, 0, 0),
                .Kind = "run", .Code = "ok", .OperationId = "id-d", .OperationName = "FileDo",
                .Trigger = "schedule", .Count = 42, .Bytes = 1048576, .DurationMs = 900,
                .Verdict = "backup:mode=dated;retiredCount=2;keptCount=10;keepDays=7;monthlyKept=3;files=42;bytes=1048576;skippedLinks=1;exit=0",
                .Detail = ""})
            Dim resp As AppCommandResponse = RoundTrip(ShareManagerScheduleCli.ScheduleHistoryResponse(
                kit.Journal, kit.Store, ParseOk("schedule", "history", "--last", "5"), FixedZone, "hd-1"))
            Assert.Equal(AppExitCode.Done, resp.ExitCode)
            Dim rows As IReadOnlyList(Of AppJsonValue) = resp.Data.Find("entries").Items
            Dim row As AppJsonValue = rows(0)
            Assert.Equal(2, AppCommandsProtocol.GetInt(row, "retiredCount", -1))
            Assert.Equal(10, AppCommandsProtocol.GetInt(row, "keptCount", -1))
            Assert.Equal(7, AppCommandsProtocol.GetInt(row, "keepDays", -1))
            Assert.Equal(3, AppCommandsProtocol.GetInt(row, "monthlyKept", -1))
            Assert.Equal(1, AppCommandsProtocol.GetInt(row, "skippedLinks", -1))
            Assert.Contains("keepDays=7 kept=10 retired=2 monthly=3", resp.Message)
            Assert.Contains("skippedLinks=1", resp.Message)
        End Using
    End Sub

    <Fact>
    Public Sub Schedule_add_and_list_round_trip_backup_excludes_and_refuse_invalid_same_as_editor_save()
        Using kit As New Kit(New DateTime(2026, 12, 19, 10, 0, 0))
            Dim src As String = kit.Tree.Dir("src", "Proj")
            Dim dst As String = kit.Tree.Dir("dst", "Backups")

            ' Invalid exclude value refused with exit 10 by CLI and the same reason by editor-equivalent save.
            Dim badParsed As AppParsedCommand = ParseOk("schedule", "add", "--action", "backup", "--source", src, "--destination", dst, "--daily", "13:00", "--exclude-dir", "bad\path")
            Dim badToken As String = Nothing
            Assert.False(ShareManagerScheduleCli.ValidateClientArguments(badParsed, kit.Tree.Root, badToken))
            Assert.Equal("--exclude-dir", badToken)

            Dim badCli As AppCommandResponse = ShareManagerScheduleCli.ScheduleAdd(kit.Engine, badParsed, kit.Tree.Root, "req-baddir")
            Assert.Equal(AppExitCode.Usage, badCli.ExitCode)
            Assert.Equal(AppCommandReason.BadArgument, badCli.Reason)

            Dim draft As New ScheduledOperationDraft With {
                .Action = ScheduledAction.Backup,
                .Source = New ScheduledLocation With {.Kind = ScheduledLocationKind.Path, .Path = src, .Recursive = True},
                .Destination = New ScheduledLocation With {.Kind = ScheduledLocationKind.Path, .Path = dst},
                .AnchorMinutes = 13 * 60,
                .IntervalMinutes = ScheduleMath.MinutesPerDay,
                .ExcludeDirs = "bad\path"}
            Dim editorSave As ScheduledSaveResult = ScheduledSaveService.Save(draft, Nothing, Nothing, kit.Engine)
            Assert.False(editorSave.Saved)
            Assert.Contains(editorSave.Issues, Function(i) i.Code = ScheduledIssueCode.BackupExcludeInvalid)
            Assert.Equal(ScheduledText.IssueText(editorSave.Issues(0)), badCli.Message)

            ' FileDO without backup exclude support -> exit 10 without saving, naming excludes specifically.
            kit.FileDoSupportsExcludes = False
            Dim unsup As AppCommandResponse = ShareManagerScheduleCli.ScheduleAdd(
                kit.Engine, ParseOk("schedule", "add", "--action", "backup", "--source", src, "--destination", dst, "--daily", "13:00", "--exclude-dir", "obj", "--exclude-file", "*.tmp"),
                kit.Tree.Root, "req-unsup")
            Assert.Equal(AppExitCode.Usage, unsup.ExitCode)
            Assert.StartsWith(ScheduledText.DescribeDetail(FileDoBackupProbe.UnsupportedExcludesCode), unsup.Message)
            Assert.Contains(kit.FileDoExe, unsup.Message)
            Assert.NotEqual(ScheduledText.DescribeDetail(FileDoBackupProbe.UnsupportedGenerationsCode), unsup.Message)
            Assert.Empty(kit.Engine.Snapshot())
            kit.FileDoSupportsExcludes = True

            ' Valid repeatable excludes -> exit 0 and visible in schedule list.
            Dim okResp As AppCommandResponse = ShareManagerScheduleCli.ScheduleAdd(
                kit.Engine, ParseOk("schedule", "add", "--action", "backup", "--source", src, "--destination", dst, "--daily", "13:00", "--exclude-dir", "obj", "--exclude-dir", "bin", "--exclude-file", "*.tmp"),
                kit.Tree.Root, "req-ok")
            Assert.Equal(AppExitCode.Done, okResp.ExitCode)
            Dim op As ScheduledOperation = kit.Engine.TryGet(AppCommandsProtocol.GetString(okResp.Data, "id"))
            Assert.Equal("obj;bin", op.BackupExcludeDirs)
            Assert.Equal("*.tmp", op.BackupExcludeFiles)

            Dim listed As AppJsonValue = ShareManagerObserve.ScheduleListData(kit.Store.LoadAll(), kit.Clock.Now, FixedZone)
            Dim rows As IReadOnlyList(Of AppJsonValue) = listed.Find("operations").Items
            Dim row As AppJsonValue = rows(0)
            Assert.Equal("obj;bin", AppCommandsProtocol.GetString(row, "excludeDirs"))
            Assert.Equal("*.tmp", AppCommandsProtocol.GetString(row, "excludeFiles"))

            ' Updating without --exclude-dir/--exclude-file keeps them; empty value clears.
            Dim keepResp As AppCommandResponse = ShareManagerScheduleCli.ScheduleAdd(
                kit.Engine, ParseOk("schedule", "add", "--action", "backup", "--source", src, "--destination", dst, "--daily", "14:00"),
                kit.Tree.Root, "req-keep")
            Assert.Equal(AppExitCode.Done, keepResp.ExitCode)
            Assert.Equal("obj;bin", kit.Engine.TryGet(op.Id).BackupExcludeDirs)

            Dim clearResp As AppCommandResponse = ShareManagerScheduleCli.ScheduleAdd(
                kit.Engine, ParseOk("schedule", "add", "--action", "backup", "--source", src, "--destination", dst, "--daily", "14:00", "--exclude-dir", "", "--exclude-file", ""),
                kit.Tree.Root, "req-clear")
            Assert.Equal(AppExitCode.Done, clearResp.ExitCode)
            Assert.Equal("", kit.Engine.TryGet(op.Id).BackupExcludeDirs)
            Assert.Equal("", kit.Engine.TryGet(op.Id).BackupExcludeFiles)
        End Using
    End Sub

    <Fact>
    Public Sub Schedule_add_falls_back_past_stale_filedo_candidate_when_newer_supports_excludes()
        Using kit As New Kit(New DateTime(2026, 12, 22, 10, 0, 0))
            Dim src As String = kit.Tree.Dir("src", "Claude")
            Dim dst As String = kit.Tree.Dir("dst", "Backups")
            Dim staleBundled As String = kit.Tree.Write("bundled\filedo.exe", "old")
            Dim newerInstalled As String = kit.Tree.Write("installed\filedo.exe", "new")

            kit.Services.LocateFileDoCandidates = Function() New String() {staleBundled, newerInstalled}
            kit.Services.FileDoHasBackupDatedRetention = Function(exe) True
            kit.Services.FileDoHasBackupSkipLinks = Function(exe) True
            kit.Services.FileDoHasBackupExcludes = Function(exe) String.Equals(exe, newerInstalled, StringComparison.OrdinalIgnoreCase)

            Dim resp As AppCommandResponse = ShareManagerScheduleCli.ScheduleAdd(
                kit.Engine,
                ParseOk("schedule", "add", "--action", "backup", "--source", src, "--destination", dst, "--daily", "14:20", "--keep-days", "7", "--keep-monthly", "--skip-links", "--exclude-dir", "backups;cache", "--exclude-file", ".credentials.json"),
                kit.Tree.Root, "req-fallback")
            Assert.Equal(AppExitCode.Done, resp.ExitCode)
            Dim saved As ScheduledOperation = kit.Engine.TryGet(AppCommandsProtocol.GetString(resp.Data, "id"))
            Assert.Equal("backups;cache", saved.BackupExcludeDirs)
            Assert.Equal(".credentials.json", saved.BackupExcludeFiles)
        End Using
    End Sub

End Class
