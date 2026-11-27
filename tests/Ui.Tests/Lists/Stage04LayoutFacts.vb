Option Strict On

Imports System.Windows
Imports System.Windows.Automation
Imports System.Windows.Controls
Imports System.Windows.Controls.Primitives
Imports System.Windows.Media
Imports Fms.UiKit.Controls
Imports Fms.UiKit.Dialogs
Imports Fms.UiKit.Host
Imports Fms.UiKit.Lists
Imports Fms.UiKit.Model
Imports Fms.UiKit.Shell
Imports Xunit

<Trait("Kind", "UiKit")>
<Collection("UiSerial")>
Public NotInheritable Class Stage04LayoutFacts

    <Fact>
    Public Sub Catalog_resolves_every_stage_04_page_and_dialog_scene()
        Dim cat = FixtureCatalog.Catalog()
        Assert.Equal(FixtureCatalog.ProgramId, cat.ProgramId)
        Dim win = Assert.Single(cat.Windows)
        Assert.Equal(FixtureCatalog.WindowId, win.Id)

        Dim tree = win.Tree.Invoke()
        Dim pageIds As New HashSet(Of String)(StringComparer.Ordinal)
        For Each sec In tree.Sections
            For Each entry In sec.Entries
                pageIds.Add(entry.Id)
            Next
        Next

        For Each expectedPage As String In {"list-operations", "list-views", "list-editable", "list-files", "body-controls", "notices"}
            Assert.Contains(expectedPage, pageIds)
        Next

        Dim dialogIds As New HashSet(Of String)(cat.Dialogs.Select(Function(d) d.Id), StringComparer.Ordinal)
        For Each expectedDialog As String In {
            "fixture-delete-files", "fixture-notice", "fixture-copy", "fixture-copy-report",
            "fixture-secret", "fixture-rename", "fixture-pick-folder", "fixture-pick-device",
            "fixture-wizard", "fixture-handover"}
            Assert.Contains(expectedDialog, dialogIds)
        Next
    End Sub

    <Fact>
    Public Sub List_operations_and_all_fixture_dialogs_lay_out_cleanly_across_scales()
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost()
                Dim prevMask = HandOverView.MaskSecrets
                HandOverView.MaskSecrets = True
                Try
                    For Each factor As Double In {1.0, 1.75, 2.25}
                        host.SetMetrics(KitMetrics.ForProfile(KitProfile.Compact, factor))
                        Dim m = host.Metrics()

                        ' Check list-operations page layout
                        Dim pageSpec = ListPageFixtures.OperationsPage()
                        Dim node As New PageNode("list-operations", "Операции", "app.schedule") With {
                            .Purpose = "Операции",
                            .Content = Function() pageSpec
                        }
                        Dim body = ListPageBody.Create(node, pageSpec, Nothing, host)
                        Dim win As New Window With {
                            .Width = 960 * factor,
                            .Height = 600 * factor,
                            .Left = -20000,
                            .Top = -20000,
                            .ShowActivated = False,
                            .ShowInTaskbar = False,
                            .Content = body.Root
                        }
                        win.Show()
                        Try
                            ListTestHost.WaitFor(body.RefreshInPlace(), win.Dispatcher)
                            win.UpdateLayout()
                            ListTestHost.Pump(win.Dispatcher)

                            Dim listEl = KitListBox.FindVisualChild(Of KitList)(body.Root)
                            Assert.NotNull(listEl)
                            Assert.True(listEl.ActualHeight > 0)

                            ' No visible horizontal scroll bar in list
                            Dim sv = KitListBox.FindVisualChild(Of ScrollViewer)(listEl)
                            If sv IsNot Nothing Then
                                Assert.NotEqual(Visibility.Visible, sv.ComputedHorizontalScrollBarVisibility)
                            End If

                            ' Every visible command button meets TargetMin and has an automation name
                            For Each btn As KitCommandButton In FindAll(Of KitCommandButton)(body.Root)
                                If btn.Visibility <> Visibility.Visible Then Continue For
                                Assert.True(btn.ActualHeight >= m.TargetMin - 1.0,
                                            $"Button '{btn.Command.Id}' height {btn.ActualHeight} < TargetMin {m.TargetMin} at scale {factor}")
                                Assert.False(String.IsNullOrWhiteSpace(AutomationProperties.GetName(btn)),
                                             $"Button '{btn.Command.Id}' has no automation name.")
                            Next
                        Finally
                            win.Close()
                        End Try

                        ' Check all 10 fixture dialogs answer bar inside window and unclipped
                        For Each scene As DialogScene In Stage04Fixture.Dialogs()
                            Dim spec = scene.Build.Invoke("default")
                            Dim dlg = KitDialogs.Build(spec, host)
                            dlg.Left = -20000
                            dlg.Top = -20000
                            dlg.ShowActivated = False
                            dlg.Show()
                            Try
                                dlg.UpdateLayout()
                                ListTestHost.Pump(dlg.Dispatcher)

                                Dim bar = dlg.Bar
                                Assert.NotNull(bar)
                                Assert.True(bar.ActualWidth > 0, $"Dialog {scene.Id} AnswerBar width is 0 at scale {factor}")
                                Assert.True(bar.ActualHeight > 0, $"Dialog {scene.Id} AnswerBar height is 0 at scale {factor}")
                                Dim barOrigin = bar.TranslatePoint(New Point(0, 0), dlg)
                                Assert.True(barOrigin.Y + bar.ActualHeight <= dlg.ActualHeight + 2.0,
                                            $"Dialog {scene.Id} AnswerBar extends past window bottom at scale {factor}")

                                For Each ans In bar.Answers
                                    Dim ansBtn = bar.ButtonFor(ans.Id)
                                    Assert.NotNull(ansBtn)
                                    Assert.True(ansBtn.ActualWidth > 0, $"Dialog {scene.Id} answer '{ans.Id}' clipped to 0 width")
                                    Dim pt = ansBtn.TranslatePoint(New Point(ansBtn.ActualWidth, 0), bar)
                                    Assert.True(pt.X <= bar.ActualWidth + 2.0,
                                                $"Dialog {scene.Id} answer '{ans.Id}' overflows AnswerBar at scale {factor}")
                                Next
                            Finally
                                If dlg.IsLoaded Then dlg.Close()
                            End Try
                        Next
                    Next
                Finally
                    HandOverView.MaskSecrets = prevMask
                    host.SetMetrics(KitMetrics.ForProfile(KitProfile.Compact, 1.0))
                End Try
            End Sub)
    End Sub

    Private Shared Function FindAll(Of T As DependencyObject)(root As DependencyObject) As List(Of T)
        Dim list As New List(Of T)()
        If root Is Nothing Then Return list
        Dim q As New Queue(Of DependencyObject)()
        q.Enqueue(root)
        While q.Count > 0
            Dim cur = q.Dequeue()
            Dim n = VisualTreeHelper.GetChildrenCount(cur)
            For i As Integer = 0 To n - 1
                Dim ch = VisualTreeHelper.GetChild(cur, i)
                Dim typed = TryCast(ch, T)
                If typed IsNot Nothing Then list.Add(typed)
                q.Enqueue(ch)
            Next
        End While
        Return list
    End Function

End Class
