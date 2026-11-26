Option Strict On

Imports System.Linq
Imports Fms.UiKit.Model
Imports Fms.UiKit.Shell
Imports Ui.Tests.Fixtures
Imports Ui.Tests.ShellTests
Imports Xunit

<Trait("Kind", "UiKit")>
<Collection("UiSerial")>
Public NotInheritable Class ShellSampleFacts

    Private Shared ReadOnly FixedSets As String() = {
        "viewer-only",
        "scheduling-only",
        "sharing",
        "sharing-filedo",
        "exchange-client",
        "server-exchange",
        "store"
    }

    <Fact>
    Public Sub Sample_Navigation_Pair_Alias_Jump_Broken_Search_And_AllSevenSets()
        Sta.Run(
            Sub()
                KitApp.CloseAll()
                ShellSample.Reset()
                Dim host As New ShellFixtureHost()
                PageHost.RegisterBody(GetType(SettingsPage), Function(p, c, s, h) New StubPageBody(p, c))
                Dim cat = ShellSample.Catalog()
                KitApp.EnsureForTest(host, cat)
                Dim w As KitWindow = KitApp.OpenWindow(cat.Windows(0), IntPtr.Zero)
                w.Left = -32000
                Try
                    Assert.Equal("overview", w.CurrentPageId)

                    ' about has 0 groups -> no pair; folders has 3 -> pair present
                    w.Navigate("about")
                    Assert.Null(w.HeaderControl.PairBar)
                    w.Navigate("shares")
                    Assert.Equal("folders", w.CurrentPageId)
                    Assert.NotNull(w.HeaderControl.PairBar)

                    ' Jump to scheduled opens one window and keeps current page marked
                    w.Navigate("overview")
                    Dim schedRow = w.Rail.Rows.First(Function(r) r.Id = "scheduled")
                    w.Rail.Activate(schedRow)
                    Assert.Equal("overview", w.CurrentPageId)
                    Dim schedWin = KitApp.OpenWindows.FirstOrDefault(Function(x) x.Spec.Id = ShellSample.ScheduledId)
                    Assert.NotNull(schedWin)
                    schedWin.Left = -32000

                    w.Rail.Activate(schedRow)
                    Assert.Equal(1, KitApp.OpenWindows.Where(Function(x) x.Spec.Id = ShellSample.ScheduledId).Count())

                    ' Broken state on folders
                    ShellSample.FoldersState = Availability.Broken("Служба не отвечает.", Nothing)
                    w.RebuildRail()
                    Dim brokenRow = w.Rail.Rows.First(Function(r) r.Id = "folders")
                    Assert.Equal("status.error", brokenRow.MarkGlyph)
                    Assert.Equal("Служба не отвечает.", brokenRow.RowToolTip)

                    ' Search for jump keyword
                    w.SearchBoxControl.Text = "расписание"
                    Assert.Contains(w.Rail.Rows, Function(r) r.Kind = RailRowKind.Hit AndAlso r.Hit.Jump IsNot Nothing AndAlso r.Hit.Jump.Id = "scheduled")
                    w.SearchBoxControl.Clear()
                Finally
                    ShellSample.Reset()
                    KitApp.CloseAll()
                End Try

                ' Every drawn row across all seven fixed installed sets has a glyph and no empty heading
                Dim strings As New ShellFixtureStrings()
                For Each setName As String In FixedSets
                    Dim parts = ShellFixtureParts.ForNamedSet(setName)
                    Dim rows = NavRailBuilder.Build(ShellSample.Tree(), parts, strings, cat)
                    Assert.NotEmpty(rows)
                    For i As Integer = 0 To rows.Count - 1
                        If rows(i).Kind = RailRowKind.Heading Then
                            Assert.True(i + 1 < rows.Count AndAlso rows(i + 1).Kind <> RailRowKind.Heading,
                                        $"Orphan heading {rows(i).Id} in set {setName}")
                        Else
                            Assert.False(String.IsNullOrWhiteSpace(rows(i).Glyph),
                                         $"Missing glyph on {rows(i).Id} in set {setName}")
                        End If
                    Next
                Next
            End Sub)
    End Sub

End Class
