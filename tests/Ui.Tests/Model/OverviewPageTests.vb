Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Linq
Imports System.Threading.Tasks
Imports FastMediaSorterCompanion
Imports Fms.UiKit.Model
Imports Fms.UiKit.Probe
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
            Dim unkLine As New DiagnosticLine With {.Verdict = DiagnosticVerdict.NotChecked, .Check = DiagnosticCheck.Internet}

            Dim allOk = MakeSnap({okLine})
            Dim someFail = MakeSnap({okLine, failLine})
            Dim someUnk = MakeSnap({okLine, unkLine})
            Dim both = MakeSnap({okLine, failLine, unkLine})

            Assert.Equal(Localization.TF("Проверок: {0} · всё работает", 1), OverviewPage.ChecksSummary(allOk))
            Assert.Equal(Localization.TF("Проверок: {0} · не работает: {1}", 2, 1), OverviewPage.ChecksSummary(someFail))
            Assert.Equal(Localization.TF("Проверок: {0} · не проверено: {1}", 2, 1), OverviewPage.ChecksSummary(someUnk))
            Assert.Equal(Localization.TF("Проверок: {0} · не работает: {1} · не проверено: {2}", 3, 1, 1), OverviewPage.ChecksSummary(both))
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
