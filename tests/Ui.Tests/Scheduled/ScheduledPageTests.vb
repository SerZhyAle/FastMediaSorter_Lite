Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Windows.Interop
Imports FastMediaSorterCompanion
Imports Sza.UiKit.Controls
Imports Sza.UiKit.Lists
Imports Sza.UiKit.Model
Imports Sza.UiKit.Rows
Imports Sza.UiKit.Shell
Imports Ui.Tests.Fixtures
Imports Ui.Tests.Rows
Imports Xunit

''' <summary>Model facts of the page scheduled of W2 (ticket FMSWIN-0403, specification 14-sm-scheduled, slice 14-B).</summary>
<Collection("UiSerial")>
<Trait("Kind", "UiModel")>
Public Class ScheduledPageTests

    Private Shared Function HeadOf(ctx As ManagerPageContext) As SettingGroup
        Return ScheduledPage.Build(ctx.Scheduled).Above.Single(Function(g) g.Id = "operations")
    End Function

    Private Shared Function ListOf(ctx As ManagerPageContext) As ListSpec(Of ScheduledListRow)
        Return DirectCast(ScheduledPage.Build(ctx.Scheduled).List, ListSpec(Of ScheduledListRow))
    End Function

    Private Shared Function NoSelection() As CommandContext
        Return New CommandContext(Array.Empty(Of String)(), Array.Empty(Of Object)(), Nothing)
    End Function

    <Fact>
    Public Sub Head_group_is_closed_on_a_quiet_machine()
        Using SceneLanguage.Apply("ru")
            Dim ctx As ManagerPageContext = ManagerFixture.Context("default", "sharing")
            Assert.Equal(7, ctx.Scheduled.LastRows.Count)
            Assert.False(HeadOf(ctx).InitiallyOpen)
            Assert.False(HeadOf(ctx).ShowRowCount)
            Assert.Null(HeadOf(ctx).OpenWhen.Invoke())
        End Using
    End Sub

    <Theory>
    <InlineData("broken", "")>
    <InlineData("off", "")>
    <InlineData("default", "paused")>
    <InlineData("failed", "")>
    <InlineData("default", "autostart-off")>
    Public Sub Head_group_opens_by_itself_on_each_alarm(state As String, tweak As String)
        Using SceneLanguage.Apply("ru")
            Dim ctx As ManagerPageContext = ManagerFixture.Context(state, "sharing")
            If tweak = "paused" Then ctx.Scheduled.ReadSchedulePaused = Function() True
            If tweak = "autostart-off" Then ctx.AutostartEnabled = Function() False
            Assert.True(HeadOf(ctx).OpenWhen.Invoke())
        End Using
    End Sub

    <Fact>
    Public Sub Autostart_is_no_alarm_in_the_store_package()
        Using SceneLanguage.Apply("ru")
            Dim ctx As ManagerPageContext = ManagerFixture.Context("default", "store")
            Assert.True(ctx.IsPackaged)
            Assert.False(ctx.Scheduled.ScheduleAutostartOn())
            Assert.Null(HeadOf(ctx).OpenWhen.Invoke())
            Dim autostart As StateSetting = DirectCast(HeadOf(ctx).Rows.Single(Function(r) r.Id = "managerSchedAutostart"), StateSetting)
            Assert.Equal(Localization.T("Автозапуском управляет Windows (пакет из Store)."), autostart.Text.Invoke())
            Assert.Equal(Tone.Neutral, autostart.Tone.Invoke())
        End Using
    End Sub

    <Fact>
    Public Sub Run_all_is_disabled_with_its_reason_while_paused()
        Using SceneLanguage.Apply("ru")
            Dim ctx As ManagerPageContext = ManagerFixture.Context("all-failing", "sharing")
            Assert.True(ctx.Scheduled.SchedulePaused())
            Dim runAll As KitCommand = ListOf(ctx).Commands.Single(Function(c) c.Id = "managerSchedRunAll")
            Assert.False(runAll.CanRun.Invoke(NoSelection()))
            Assert.Equal(Localization.T("Расписание приостановлено: сначала возобновите его."), runAll.DisabledReason.Invoke(NoSelection()))
            Assert.NotNull(runAll.Confirm)

            Dim quiet As ManagerPageContext = ManagerFixture.Context("default", "sharing")
            Dim quietRunAll As KitCommand = ListOf(quiet).Commands.Single(Function(c) c.Id = "managerSchedRunAll")
            Assert.True(quietRunAll.CanRun.Invoke(NoSelection()))
        End Using
    End Sub

    <Fact>
    Public Sub Run_now_is_disabled_for_the_running_row()
        Using SceneLanguage.Apply("ru")
            Dim ctx As ManagerPageContext = ManagerFixture.Context("default", "sharing")
            Dim running As ScheduledListRow = ctx.Scheduled.LastRows.Single(Function(r) r.Id = ManagerScheduled.RunningId)
            Dim runNow As KitCommand = ListOf(ctx).Commands.Single(Function(c) c.Id = "managerSchedRunNow")
            Dim context As New CommandContext({running.Id}, {CObj(running)}, Nothing)
            Assert.False(runNow.CanRun.Invoke(context))
            Assert.Equal(Localization.T("Эта операция уже выполняется или ждёт очереди."), runNow.DisabledReason.Invoke(context))
        End Using
    End Sub

    <Fact>
    Public Sub Next_source_and_destination_columns_are_off_by_default()
        Using SceneLanguage.Apply("ru")
            Dim columns = ListOf(ManagerFixture.Context("default", "sharing")).Columns
            For Each id As String In {"next", "source", "destination"}
                Assert.False(columns.Single(Function(c) c.Id = id).DefaultVisible, id)
            Next
            For Each id As String In {"name", "action", "where", "schedule", "last"}
                Assert.True(columns.Single(Function(c) c.Id = id).DefaultVisible, id)
            Next
            Dim nameCol = columns.Single(Function(c) c.Id = "name")
            Dim whereCol = columns.Single(Function(c) c.Id = "where")
            Dim lastCol = columns.Single(Function(c) c.Id = "last")
            Assert.True(lastCol.Weight > nameCol.Weight)
            Assert.True(lastCol.MinWidth >= 220)
            Assert.Equal(ColumnTrim.Middle, whereCol.Trim)
        End Using
    End Sub

    <Fact>
    Public Sub Details_hide_the_destination_for_a_delete_row()
        Using SceneLanguage.Apply("ru")
            Dim ctx As ManagerPageContext = ManagerFixture.Context("default", "sharing")
            Dim list As ListSpec(Of ScheduledListRow) = ListOf(ctx)
            Dim deleteRow As ScheduledListRow = ctx.Scheduled.LastRows.Single(Function(r) r.Id = ManagerScheduled.DeleteId)
            Dim copyRow As ScheduledListRow = ctx.Scheduled.LastRows.Single(Function(r) r.Id = ManagerScheduled.CopyId)

            Dim copyGroup As SettingGroup = list.Details.Invoke(copyRow).Single()
            Assert.False(copyGroup.ShowRowCount)
            Assert.Equal(Localization.T("Подробности"), copyGroup.Caption)
            Assert.NotEqual(copyRow.NameText, copyGroup.Caption)
            Dim deleteDestination = list.Details.Invoke(deleteRow).Single().Rows.Single(Function(r) r.Id = "detailDestination")
            Dim copyDestination = copyGroup.Rows.Single(Function(r) r.Id = "detailDestination")
            Assert.False(deleteDestination.VisibleWhen.Invoke())
            Assert.True(copyDestination.VisibleWhen.Invoke())
        End Using
    End Sub

    <Fact>
    Public Sub Broken_engine_gives_the_page_its_broken_state_and_no_rows()
        Using SceneLanguage.Apply("ru")
            Dim ctx As ManagerPageContext = ManagerFixture.Context("broken", "sharing")
            Dim page As ListPage = ScheduledPage.Build(ctx.Scheduled)
            Assert.Equal(PartState.Broken, page.State.Invoke().State)
            Assert.Empty(ctx.Scheduled.LastRows)
            Dim create As KitCommand = DirectCast(page.List, ListSpec(Of ScheduledListRow)).Commands.Single(Function(c) c.Id = "managerSchedNew")
            Assert.False(create.CanRun.Invoke(NoSelection()))
        End Using
    End Sub

    <Fact>
    Public Sub Window_is_one_page_with_the_journal_and_the_manager_as_header_buttons()
        Using SceneLanguage.Apply("ru")
            Dim ctx As ManagerPageContext = ManagerFixture.Context("default", "sharing")
            Dim spec As WindowSpec = ManagerUiCatalog.ScheduledManager(ctx)
            Assert.Equal(WindowKind.SinglePage, spec.Kind)
            Assert.Equal("scheduled", spec.FirstPage)
            Dim entries = spec.Tree.Invoke().Sections.SelectMany(Function(s) s.Entries).ToList()
            Assert.Equal({"scheduled"}, entries.Select(Function(e) e.Id).ToArray())
            Assert.Equal({"managerSchedJournal", "managerSchedOpenShare"},
                         ScheduledPage.Build(ctx.Scheduled).Commands.Select(Function(c) c.Id).ToArray())
            Dim journal As WindowSpec = ManagerUiCatalog.ScheduledJournal(ctx)
            Assert.Equal("scheduled-history", journal.FirstPage)
            Assert.True(ManagerUiCatalog.HasWindow(journal.Id))
        End Using
    End Sub

    <Fact>
    Public Sub Scheduled_entry_points_do_not_gate_on_KitSwitch()
        Dim scheduledWindowPath As String = RepoRoot.Combine("src", "ScheduledKit", "Ui", "ScheduledWindow.vb")
        Dim scheduledWindowSource As String = File.ReadAllText(scheduledWindowPath)
        Assert.DoesNotContain("KitSwitch", scheduledWindowSource)
        Assert.DoesNotContain("ShowLegacy", scheduledWindowSource)

        Dim trayPath As String = RepoRoot.Combine("src", "FastMediaSorterCompanion", "TrayContext.vb")
        Dim traySource As String = File.ReadAllText(trayPath)
        Dim startIdx As Integer = traySource.IndexOf("Private Sub ShowScheduledOperations", StringComparison.Ordinal)
        Assert.True(startIdx >= 0, "ShowScheduledOperations not found in TrayContext.vb")
        Dim endIdx As Integer = traySource.IndexOf("End Sub", startIdx, StringComparison.Ordinal)
        Assert.True(endIdx > startIdx, "End Sub for ShowScheduledOperations not found")
        Dim body As String = traySource.Substring(startIdx, endIdx - startIdx)
        Assert.DoesNotContain("KitSwitch", body)
        Assert.DoesNotContain("OpenScheduledManager", body)
        Assert.Contains("ScheduledWindow.Open", body)
    End Sub

    <Fact>
    Public Sub Status_line_clears_running_count_after_engine_changed_without_manual_refresh()
        Dim tempDir As String = Path.Combine(Path.GetTempPath(), "fmswin-1049-" & Guid.NewGuid().ToString("N"))
        Directory.CreateDirectory(tempDir)
        Try
            Sta.Run(
                Sub()
                    Using SceneLanguage.Apply("ru")
                        Using engine As New ScheduledEngine(New ScheduledStore(tempDir), New ScheduledJournal(tempDir), New ScheduledServices())
                            Dim ctx As ManagerPageContext = ManagerFixture.Context("default", "sharing")
                            Dim initialStates As IReadOnlyList(Of ScheduledOperationState) = ctx.Scheduled.ReadScheduledSnapshot.Invoke()
                            Dim completedStates As IReadOnlyList(Of ScheduledOperationState) =
                                initialStates.Select(Function(s) New ScheduledOperationState(s.Operation, False, False)).ToList()
                            Dim isCompleted As Boolean = False
                            ctx.Engine = engine
                            ctx.Scheduled.ReadScheduledSnapshot = Function() If(isCompleted, completedStates, initialStates)
                            ctx.Scheduled.ReadSchedulePaused = Function() False

                            Dim host As New ShellFixtureHost()
                            Dim spec As WindowSpec = ScheduledWindowSpecs.Manager(ctx.Scheduled)
                            KitApp.EnsureForTest(host, New KitCatalog("test-sched-status", New WindowSpec() {spec}, Array.Empty(Of DialogScene)()))
                            Dim win As New KitWindow(spec, host) With {.Left = -32000, .ShowInTaskbar = False, .ShowActivated = False}
                            Try
                                Dim ignoredHandle As IntPtr = New WindowInteropHelper(win).EnsureHandle()
                                Dim deadline As DateTime = DateTime.UtcNow.AddSeconds(5)
                                Do While (win.StatusBandControl.Text Is Nothing OrElse Not win.StatusBandControl.Text.Contains("выполняется: 1", StringComparison.Ordinal)) AndAlso DateTime.UtcNow < deadline
                                    Sta.PumpDispatcher()
                                Loop
                                Assert.Contains("выполняется: 1", win.StatusBandControl.Text)

                                isCompleted = True
                                Assert.True(engine.TrySetPaused(True))

                                deadline = DateTime.UtcNow.AddSeconds(5)
                                Do While (win.StatusBandControl.Text Is Nothing OrElse Not win.StatusBandControl.Text.Contains("выполняется: 0", StringComparison.Ordinal)) AndAlso DateTime.UtcNow < deadline
                                    Sta.PumpDispatcher()
                                Loop
                                Assert.Contains("выполняется: 0", win.StatusBandControl.Text)
                                Assert.DoesNotContain("выполняется: 1", win.StatusBandControl.Text)
                                Assert.Equal(ScheduledListRows.StatusLine(ctx.Scheduled.LastRows), win.StatusBandControl.Text)
                            Finally
                                win.Close()
                            End Try
                        End Using
                    End Using
                End Sub)
        Finally
            If Directory.Exists(tempDir) Then Directory.Delete(tempDir, True)
        End Try
    End Sub

    <Fact>
    Public Sub Head_group_stays_collapsed_when_saving_new_operation_after_user_collapse()
        Dim tempDir As String = Path.Combine(Path.GetTempPath(), "fmswin-1084-" & Guid.NewGuid().ToString("N"))
        Dim sourceDir As String = Path.Combine(tempDir, "src")
        Dim destDir As String = Path.Combine(tempDir, "dst")
        Directory.CreateDirectory(sourceDir)
        Directory.CreateDirectory(destDir)
        Try
            Sta.Run(
                Sub()
                    Using SceneLanguage.Apply("ru")
                        Using engine As New ScheduledEngine(New ScheduledStore(tempDir), New ScheduledJournal(tempDir), New ScheduledServices())
                            Dim firstOp As New ScheduledOperation With {
                                .Name = "First operation",
                                .Enabled = True,
                                .Action = ScheduledAction.Copy,
                                .Source = New ScheduledLocation With {.Kind = ScheduledLocationKind.Path, .Path = sourceDir},
                                .Destination = New ScheduledLocation With {.Kind = ScheduledLocationKind.Path, .Path = destDir},
                                .IntervalMinutes = 60,
                                .Conditions = New ScheduledConditions With {.TypeMask = ScheduledTypeMask.AllFiles}
                            }
                            Assert.Empty(engine.Upsert(firstOp))

                            Dim ctx As ManagerPageContext = ManagerFixture.Context("default", "sharing")
                            ctx.Engine = engine
                            ctx.AutostartEnabled = Function() False
                            ctx.Scheduled.ReadScheduledSnapshot = Function() engine.Snapshot()

                            Dim host As ShellFixtureHost = ListTestHost.EnsureHost()
                            Dim pageNode As PageNode = ScheduledPage.Node(ctx.Scheduled)
                            Dim content As ListPage = ScheduledPage.Build(ctx.Scheduled)
                            Dim body = DirectCast(ListPageBody.Create(pageNode, content, New FakeSession(), host), ListPageBody)
                            Dim win = ListTestHost.ShowElement(body.Root, 900, 600)
                            Try
                                ListTestHost.WaitFor(body.List.RefreshAsync(), win.Dispatcher)
                                ListTestHost.Pump(win.Dispatcher)

                                Dim headRows As KitRows = RowBench.Descendants(Of KitRows)(body.Root).Single()
                                Dim headModel As GroupModel = headRows.Stack.FindGroup("operations")
                                Assert.NotNull(headModel)
                                Assert.True(ScheduledPage.HeadIsAlarm(ctx.Scheduled))
                                Assert.True(headModel.IsOpen)

                                headModel.IsOpen = False
                                Assert.False(headModel.IsOpen)

                                Dim secondOp As New ScheduledOperation With {
                                    .Name = "Second operation",
                                    .Enabled = True,
                                    .Action = ScheduledAction.Copy,
                                    .Source = New ScheduledLocation With {.Kind = ScheduledLocationKind.Path, .Path = sourceDir},
                                    .Destination = New ScheduledLocation With {.Kind = ScheduledLocationKind.Path, .Path = destDir},
                                    .IntervalMinutes = 120,
                                    .Conditions = New ScheduledConditions With {.TypeMask = ScheduledTypeMask.AllFiles}
                                }
                                Assert.Empty(engine.Upsert(secondOp))
                                ListTestHost.WaitFor(body.RefreshInPlace(), win.Dispatcher)
                                ListTestHost.WaitFor(body.List.RefreshAsync(), win.Dispatcher)
                                ListTestHost.Pump(win.Dispatcher)

                                Assert.True(ScheduledPage.HeadIsAlarm(ctx.Scheduled))
                                Assert.False(headModel.IsOpen)
                            Finally
                                body.Close()
                                win.Close()
                            End Try
                        End Using
                    End Using
                End Sub)
        Finally
            If Directory.Exists(tempDir) Then Directory.Delete(tempDir, True)
        End Try
    End Sub

    <Fact>
    Public Sub Unreadable_operation_file_opens_head_group_and_shows_warning_in_page_and_status_line()
        Dim tempDir As String = Path.Combine(Path.GetTempPath(), "fmswin-1242-" & Guid.NewGuid().ToString("N"))
        Dim sourceDir As String = Path.Combine(tempDir, "src")
        Dim destDir As String = Path.Combine(tempDir, "dst")
        Directory.CreateDirectory(sourceDir)
        Directory.CreateDirectory(destDir)
        Dim badFile As String = Path.Combine(tempDir, "11111111-2222-3333-4444-555555555555.json")
        Try
            Using SceneLanguage.Apply("en")
                Using engine As New ScheduledEngine(New ScheduledStore(tempDir), New ScheduledJournal(tempDir), New ScheduledServices())
                    Dim validOp As New ScheduledOperation With {
                        .Id = "aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee",
                        .Name = "EC08ValidOp",
                        .Enabled = True,
                        .Action = ScheduledAction.Copy,
                        .Source = New ScheduledLocation With {.Kind = ScheduledLocationKind.Path, .Path = sourceDir},
                        .Destination = New ScheduledLocation With {.Kind = ScheduledLocationKind.Path, .Path = destDir},
                        .IntervalMinutes = 60,
                        .Conditions = New ScheduledConditions With {.TypeMask = ScheduledTypeMask.AllFiles}
                    }
                    Assert.Equal(ScheduledSaveOutcome.Saved, engine.StoreInstance.SaveDefinition(validOp))
                    File.WriteAllText(badFile, "{ truncated")

                    engine.Start()
                    Assert.Single(engine.Snapshot())
                    Assert.True(File.Exists(badFile))

                    Dim ctx As ManagerPageContext = ManagerFixture.Context("default", "sharing")
                    ctx.Engine = engine
                    ctx.AutostartEnabled = Function() True
                    ctx.Scheduled.ReadScheduledSnapshot = Function() engine.Snapshot()
                    ctx.Scheduled.ReadLastFailure = Function() Nothing
                    ctx.Scheduled.ReadSchedulePaused = Function() False

                    Assert.True(ScheduledPage.HeadIsAlarm(ctx.Scheduled))
                    Assert.True(HeadOf(ctx).OpenWhen.Invoke())

                    Dim unreadableRow As StateSetting = DirectCast(HeadOf(ctx).Rows.Single(Function(r) r.Id = "managerSchedUnreadable"), StateSetting)
                    Assert.True(unreadableRow.VisibleWhen.Invoke())
                    Assert.Equal(Tone.Warning, unreadableRow.Tone.Invoke())
                    Assert.Equal(PartState.Broken, unreadableRow.State.Invoke().State)
                    Dim warningText As String = unreadableRow.Text.Invoke()
                    Assert.Contains("11111111-2222-3333-4444-555555555555.json", warningText, StringComparison.Ordinal)
                    Assert.Contains("skipped", warningText, StringComparison.Ordinal)

                    Dim node As PageNode = ScheduledPage.Node(ctx.Scheduled)
                    Assert.Equal("!", node.Badge.Invoke())
                    Assert.Equal(Tone.Warning, node.BadgeTone.Invoke())

                    Dim status As StatusLine = ScheduledWindowSpecs.Manager(ctx.Scheduled).StatusLine.Invoke()
                    Assert.Equal(Tone.Warning, status.Tone)
                    Assert.Contains("unreadable skipped: 1", status.Text, StringComparison.Ordinal)

                    File.Delete(badFile)
                    engine.PollStore()

                    Assert.False(unreadableRow.VisibleWhen.Invoke())
                    Assert.False(ScheduledPage.HeadIsAlarm(ctx.Scheduled))
                    Assert.Equal("", node.Badge.Invoke())
                    Dim clearedStatus As StatusLine = ScheduledWindowSpecs.Manager(ctx.Scheduled).StatusLine.Invoke()
                    Assert.Equal(Tone.Neutral, clearedStatus.Tone)
                    Assert.DoesNotContain("unreadable skipped", clearedStatus.Text, StringComparison.Ordinal)
                End Using
            End Using
        Finally
            If Directory.Exists(tempDir) Then Directory.Delete(tempDir, True)
        End Try
    End Sub

End Class
