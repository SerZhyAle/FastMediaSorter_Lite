Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Globalization
Imports Fms.UiKit.Model
Imports Xunit

<Collection("UiSerial")>
Public Class WindowTimingFacts

    Public Shared Function PageRows() As IEnumerable(Of Object())
        Dim rows As New List(Of Object())()
        Using SceneLanguage.Apply("ru")
            For Each program As String In {Catalogs.Viewer, Catalogs.Manager}
                Dim cat = Catalogs.Build(program, "default")
                For Each win As WindowSpec In cat.Windows
                    If win Is Nothing OrElse win.Tree Is Nothing Then Continue For
                    Dim tree = win.Tree.Invoke()
                    For Each p As PageNode In ModelWalk.Pages(tree)
                        If p IsNot Nothing AndAlso Not String.IsNullOrEmpty(p.Id) Then
                            rows.Add(New Object() {win.Id, p.Id})
                        End If
                    Next
                Next
            Next
        End Using
        If rows.Count = 0 Then
            rows.Add(New Object() {"-", "-"})
        End If
        Return rows
    End Function

    Public Shared Function DialogRows() As IEnumerable(Of Object())
        Dim rows As New List(Of Object())()
        Using SceneLanguage.Apply("ru")
            For Each program As String In {Catalogs.Viewer, Catalogs.Manager}
                Dim cat = Catalogs.Build(program, "default")
                For Each d As DialogScene In cat.Dialogs
                    If d IsNot Nothing AndAlso Not String.IsNullOrEmpty(d.Id) Then
                        rows.Add(New Object() {d.WindowId, d.Id})
                    End If
                Next
            Next
        End Using
        If rows.Count = 0 Then
            rows.Add(New Object() {"-", "-"})
        End If
        Return rows
    End Function

    <StaTheory> <MemberData(NameOf(PageRows))> <Trait("Kind", "UiTiming")>
    Public Sub FirstVisitIsInBudget(windowId As String, pageId As String)
        If String.Equals(windowId, "-", StringComparison.Ordinal) Then Return
        Sta.Run(
            Sub()
                Assert.True(TimingHarness.DesktopDraws(), "could not verify: no desktop that draws")
                Dim samples = TimingHarness.FirstVisits(windowId, pageId, Global.fmsl.UiTimingStats.MinimumSamples)
                Dim res = Global.fmsl.UiTimingStats.Judge(Global.fmsl.UiTimingKind.PageFirst, samples)
                Assert.True(res.Verdict = Global.fmsl.UiTimingStatsVerdict.Pass,
                            String.Format(CultureInfo.InvariantCulture,
                                "{0}/{1} first visit {2}: p95={3:0.0} ms, max={4:0.0} ms, budget={5} ms, over={6}, count={7}",
                                windowId, pageId, Global.fmsl.UiTimingStats.VerdictName(res.Verdict),
                                res.P95Ms, res.MaxMs, res.BudgetMs, res.OverBudgetSamples.Count, res.Count))
            End Sub)
    End Sub

    <StaTheory> <MemberData(NameOf(PageRows))> <Trait("Kind", "UiTiming")>
    Public Sub RepeatVisitIsInBudget(windowId As String, pageId As String)
        If String.Equals(windowId, "-", StringComparison.Ordinal) Then Return
        Sta.Run(
            Sub()
                Assert.True(TimingHarness.DesktopDraws(), "could not verify: no desktop that draws")
                Dim samples = TimingHarness.RepeatVisits(windowId, pageId, Global.fmsl.UiTimingStats.MinimumSamples)
                If samples.Count = 0 Then Return ' single-page window has no repeat navigation target
                Dim res = Global.fmsl.UiTimingStats.Judge(Global.fmsl.UiTimingKind.PageRepeat, samples)
                Assert.True(res.Verdict = Global.fmsl.UiTimingStatsVerdict.Pass,
                            String.Format(CultureInfo.InvariantCulture,
                                "{0}/{1} repeat visit {2}: p95={3:0.0} ms, max={4:0.0} ms, budget={5} ms, over={6}, count={7}",
                                windowId, pageId, Global.fmsl.UiTimingStats.VerdictName(res.Verdict),
                                res.P95Ms, res.MaxMs, res.BudgetMs, res.OverBudgetSamples.Count, res.Count))
            End Sub)
    End Sub

    <StaTheory> <MemberData(NameOf(DialogRows))> <Trait("Kind", "UiTiming")>
    Public Sub DialogIsInBudget(windowId As String, dialogId As String)
        If String.Equals(windowId, "-", StringComparison.Ordinal) Then Return
        Sta.Run(
            Sub()
                Assert.True(TimingHarness.DesktopDraws(), "could not verify: no desktop that draws")
                Dim samples = TimingHarness.DialogOpens(windowId, dialogId, Global.fmsl.UiTimingStats.MinimumSamples)
                Dim res = Global.fmsl.UiTimingStats.Judge(Global.fmsl.UiTimingKind.Dialog, samples)
                Assert.True(res.Verdict = Global.fmsl.UiTimingStatsVerdict.Pass,
                            String.Format(CultureInfo.InvariantCulture,
                                "{0}/{1} dialog open {2}: p95={3:0.0} ms, max={4:0.0} ms, budget={5} ms, over={6}, count={7}",
                                windowId, dialogId, Global.fmsl.UiTimingStats.VerdictName(res.Verdict),
                                res.P95Ms, res.MaxMs, res.BudgetMs, res.OverBudgetSamples.Count, res.Count))
            End Sub)
    End Sub

End Class
