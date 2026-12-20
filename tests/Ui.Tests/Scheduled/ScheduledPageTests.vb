Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.IO
Imports System.Linq
Imports FastMediaSorterCompanion
Imports Sza.UiKit.Model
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

            Dim deleteDestination = list.Details.Invoke(deleteRow).Single().Rows.Single(Function(r) r.Id = "detailDestination")
            Dim copyDestination = list.Details.Invoke(copyRow).Single().Rows.Single(Function(r) r.Id = "detailDestination")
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

End Class
