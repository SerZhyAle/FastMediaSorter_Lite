Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Linq
Imports System.Threading.Tasks
Imports FastMediaSorterCompanion
Imports Sza.UiKit.Model
Imports Sza.UiKit.Probe
Imports Xunit

''' <summary>Pure model facts for slices 10-C and 10-D (<see cref="OverviewPage"/>, <see cref="FirstStepsGroup"/>).</summary>
<Collection("UiSerial")>
Public Class OverviewPageTests

    <Fact>
    Public Sub Attention_omits_NotChecked_lines_and_orders_failures_worst_first()
        Using SceneLanguage.Apply("ru")
            Dim ctx As ManagerPageContext = ManagerFixture.Context("all-failing", "sharing-exchange")
            Dim page As SettingsPage = OverviewPage.Build(ctx)
            Dim attention As SettingGroup = page.Groups.Single(Function(g) g.Id = "attention")
            Dim rows As SettingBase() = attention.DynamicRows.Invoke()

            Assert.NotEmpty(rows)
            Assert.All(rows, Sub(r) Assert.StartsWith("attention.", r.Id, StringComparison.Ordinal))
            Assert.Equal("attention.firewall", rows(0).Id)
            Assert.Equal("attention.internet", rows(1).Id)
            Assert.Equal("attention.account", rows(2).Id)
            Assert.Equal("attention.local-exchange-server", rows(3).Id)
            Assert.Equal("attention.schedule-paused", rows(4).Id)

            Dim notCheckedCtx As ManagerPageContext = ManagerFixture.Context("not-checked", "sharing-exchange")
            Dim notCheckedPage As SettingsPage = OverviewPage.Build(notCheckedCtx)
            Dim notCheckedAttention As SettingGroup = notCheckedPage.Groups.Single(Function(g) g.Id = "attention")
            Assert.Empty(notCheckedAttention.DynamicRows.Invoke())
        End Using
    End Sub

    <Fact>
    Public Sub ChecksSummary_covers_all_four_combinations()
        Using SceneLanguage.Apply("ru")
            Dim okLine As New DiagnosticLine With {.Verdict = DiagnosticVerdict.Works, .Check = DiagnosticCheck.Autostart}
            Dim failLine As New DiagnosticLine With {.Verdict = DiagnosticVerdict.Fails, .Check = DiagnosticCheck.Firewall}
            Dim failLine2 As New DiagnosticLine With {.Verdict = DiagnosticVerdict.Fails, .Check = DiagnosticCheck.Account}
            Dim unkLine As New DiagnosticLine With {.Verdict = DiagnosticVerdict.NotChecked, .Check = DiagnosticCheck.Internet}

            Dim allOk = MakeSnap({okLine})
            Dim oneFail = MakeSnap({okLine, failLine})
            Dim multiFail = MakeSnap({okLine, failLine, failLine2})
            Dim someUnk = MakeSnap({okLine, unkLine})
            Dim bothOne = MakeSnap({okLine, failLine, unkLine})
            Dim bothMany = MakeSnap({okLine, failLine, failLine2, unkLine})

            Assert.Equal(Localization.TF("{0} в порядке", 1), OverviewPage.ChecksSummary(allOk))
            Assert.Equal(Localization.TF("{0} в порядке · {1} требует внимания", 1, 1), OverviewPage.ChecksSummary(oneFail))
            Assert.Equal(Localization.TF("{0} в порядке · {1} требуют внимания", 1, 2), OverviewPage.ChecksSummary(multiFail))
            Assert.Equal(Localization.TF("{0} в порядке · не проверено: {1}", 1, 1), OverviewPage.ChecksSummary(someUnk))
            Assert.Equal(Localization.TF("{0} в порядке · {1} требует внимания · не проверено: {2}", 1, 1, 1), OverviewPage.ChecksSummary(bothOne))
            Assert.Equal(Localization.TF("{0} в порядке · {1} требуют внимания · не проверено: {2}", 1, 2, 1), OverviewPage.ChecksSummary(bothMany))
        End Using
    End Sub

    <Fact>
    Public Sub Checks_group_stays_collapsed_omits_per_row_timestamp_and_unifies_exchange_caption()
        Using SceneLanguage.Apply("ru")
            Dim ctx As ManagerPageContext = ManagerFixture.Context("all-failing", "sharing-exchange")
            Dim page As SettingsPage = OverviewPage.Build(ctx)

            Dim checks As SettingGroup = page.Groups.Single(Function(g) g.Id = "checks")
            Assert.False(checks.InitiallyOpen)
            Assert.Null(checks.OpenWhen)
            For Each r As StateSetting In checks.DynamicRows.Invoke().Cast(Of StateSetting)()
                Assert.DoesNotContain("проверено в", r.Text.Invoke(), StringComparison.Ordinal)
            Next

            Dim state As SettingGroup = page.Groups.Single(Function(g) g.Id = "state")
            Dim serverRow As StateSetting = DirectCast(state.DynamicRows.Invoke().Single(Function(r) r.Id = "state.exchange-server"), StateSetting)
            Assert.Equal(Localization.T("Сервер обмена"), serverRow.Caption)
        End Using
    End Sub

    <Fact>
    Public Sub ShellStatus_returns_host_background_line_even_before_first_snapshot()
        Using SceneLanguage.Apply("ru")
            Dim userCtx As ManagerPageContext = ManagerFixture.Context("default", "sharing")
            userCtx.Snapshot = ManagerSnapshotService.ForTests(ManagerSnapshot.Empty)
            userCtx.NetworkServiceHost = False
            Assert.Equal(OverviewState.BackgroundHostLine(False), ShellStatus.Current(userCtx).Text)

            Dim svcCtx As ManagerPageContext = ManagerFixture.Context("default", "server")
            svcCtx.Snapshot = ManagerSnapshotService.ForTests(ManagerSnapshot.Empty)
            svcCtx.NetworkServiceHost = True
            Assert.Equal(OverviewState.BackgroundHostLine(True), ShellStatus.Current(svcCtx).Text)
        End Using
    End Sub

    <Fact>
    Public Sub GroupOrder_returns_all_three_orders_of_structure_4_2()
        Using SceneLanguage.Apply("ru")
            Dim freshCtx = ManagerFixture.Context("fresh", "sharing")
            Assert.Equal({"first-steps", "state", "attention", "checks", "counters"}, OverviewPage.GroupOrder(freshCtx))

            Dim halfCtx = ManagerFixture.Context("half", "sharing")
            Assert.Equal({"state", "attention", "first-steps", "checks", "counters"}, OverviewPage.GroupOrder(halfCtx))

            Dim completeCtx = ManagerFixture.Context("complete", "sharing")
            Assert.Equal({"state", "attention", "checks", "counters", "first-steps"}, OverviewPage.GroupOrder(completeCtx))

            Dim dismissedCtx = ManagerFixture.Context("dismissed", "sharing")
            Assert.Equal({"state", "attention", "checks", "counters", "first-steps"}, OverviewPage.GroupOrder(dismissedCtx))
        End Using
    End Sub

    <Theory>
    <InlineData("sharing", 6, 5)>
    <InlineData("scheduling-only", 2, 2)>
    <InlineData("sharing-exchange", 7, 5)>
    <InlineData("store", 5, 4)>
    <InlineData("server", 6, 5)>
    Public Sub FirstSteps_visible_row_counts_and_required_counts_match_set(setId As String, expectedVisible As Integer, expectedRequired As Integer)
        Using SceneLanguage.Apply("ru")
            Dim ctx As ManagerPageContext = ManagerFixture.Context("fresh", setId)
            ctx.ExchangeServerGateOpen = Function() True
            Dim group As SettingGroup = FirstStepsGroup.Build(ctx)

            Dim visible As Integer = group.Rows.Count(Function(r) r.VisibleWhen Is Nothing OrElse r.VisibleWhen.Invoke())
            Assert.Equal(expectedVisible, visible)

            Dim expectedDone As Integer = If(String.Equals(setId, "store", StringComparison.Ordinal), 1, 0)
            Dim summary As String = group.Summary.Invoke()
            Assert.Equal(Localization.TF("Сделано: {0} из {1}", expectedDone, expectedRequired), summary)
        End Using
    End Sub

    <Fact>
    Public Async Function FirstSteps_hide_writes_through_seam_without_touching_registry() As Task
        Using SceneLanguage.Apply("ru")
            Dim written As Boolean? = Nothing
            Dim ctx As ManagerPageContext = ManagerFixture.Context("half", "sharing")
            ctx.WriteFirstStepsDismissed = Sub(v) written = v
            Dim group As SettingGroup = FirstStepsGroup.Build(ctx)
            Dim hideCmd As KitCommand = group.HeaderCommands.Single(Function(c) c.Id = "first-steps-hide")
            Dim session As New FixtureSession()

            Await hideCmd.Run.Invoke(New CommandContext(Array.Empty(Of String)(), Array.Empty(Of Object)(), session))

            Assert.True(written.HasValue AndAlso written.Value)
            Assert.NotEmpty(session.Notices)
        End Using
    End Function

    <Fact>
    Public Sub FirstSteps_hides_server_features_enable_action_when_done()
        Using SceneLanguage.Apply("ru")
            Dim offCtx As ManagerPageContext = ManagerFixture.Context("fresh", "sharing")
            Dim offGroup As SettingGroup = FirstStepsGroup.Build(offCtx)
            Dim offStep As StepSetting = DirectCast(offGroup.Rows.Single(Function(r) r.Id = "step.server-features"), StepSetting)
            Assert.NotNull(offStep.Command.Visible)
            Assert.True(offStep.Command.Visible.Invoke())

            Dim onCtx As ManagerPageContext = ManagerFixture.Context("complete", "sharing")
            Dim onGroup As SettingGroup = FirstStepsGroup.Build(onCtx)
            Dim onStep As StepSetting = DirectCast(onGroup.Rows.Single(Function(r) r.Id = "step.server-features"), StepSetting)
            Assert.NotNull(onStep.Command.Visible)
            Assert.False(onStep.Command.Visible.Invoke())
        End Using
    End Sub

    <Fact>
    Public Sub FirstSteps_unknown_worker_fact_is_never_complete()
        Using SceneLanguage.Apply("ru")
            Dim ctx As ManagerPageContext = ManagerFixture.Context("not-checked", "sharing")
            Dim state As FirstStepsState = FirstStepsModel.StateFor(AddressOf ctx.Parts.Has, ctx.Snapshot.Current.Steps)
            Assert.False(state.Complete)
        End Using
    End Sub

    Private Shared Function MakeSnap(lines As DiagnosticLine()) As ManagerSnapshot
        Return New ManagerSnapshot(
            New DateTime(2026, 11, 25, 14, 2, 0),
            Nothing,
            lines,
            New Dictionary(Of String, SnapshotPart)(StringComparer.Ordinal),
            New SharingCounters(),
            New StepFacts(),
            "",
            TrayState.Idle,
            lines.Count(Function(l) l.Verdict = DiagnosticVerdict.Fails),
            OverviewMark.Working,
            False,
            0,
            False,
            "",
            New ScheduledHeadFact(),
            False,
            False,
            ExchangeRunKind.Unreadable,
            lines.Where(Function(l) l.Verdict = DiagnosticVerdict.Fails).ToList())
    End Function

End Class
