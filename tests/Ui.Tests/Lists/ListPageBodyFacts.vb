Option Strict On

Imports System.Windows
Imports Fms.UiKit.Host
Imports Fms.UiKit.Lists
Imports Fms.UiKit.Model
Imports Xunit

<Trait("Kind", "UiKit")>
<Collection("UiSerial")>
Public NotInheritable Class ListPageBodyFacts

    <Theory>
    <InlineData(600, 400)>
    <InlineData(1400, 900)>
    Public Sub List_fills_remaining_height_without_blank_tail(width As Double, height As Double)
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost()
                Dim page As New PageNode("ops", "Operations", "nav.list") With {.Content = Function() ListPageFixtures.OperationsPage()}
                Dim body = DirectCast(ListPageBody.Create(page, ListPageFixtures.OperationsPage(), New FixtureSession(), host), ListPageBody)
                Dim win = ListTestHost.ShowElement(body.Root, width, height)
                Try
                    ListTestHost.WaitFor(body.List.RefreshAsync(), win.Dispatcher)
                    win.UpdateLayout()

                    Dim listBottom As Double = body.List.TransformToAncestor(body.Root).Transform(New Point(0, body.List.ActualHeight)).Y
                    Dim paneHeight As Double = If(body.ActiveDetailsPane IsNot Nothing, body.ActiveDetailsPane.ActualHeight, 0.0)
                    Assert.True(Math.Abs((body.Root.ActualHeight - paneHeight) - listBottom) <= 2.0,
                                $"listBottom={listBottom}, bodyH={body.Root.ActualHeight}, paneH={paneHeight}")
                Finally
                    body.Close()
                    win.Close()
                End Try
            End Sub)
    End Sub

    <Fact>
    Public Sub Beside_details_pane_is_320_wide_at_1400_and_reveal_and_selection_count_work()
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost()
                Dim content = ListPageFixtures.OperationsPage()
                content.List.DetailsPlace = DetailsPlace.Beside
                Dim page As New PageNode("ops-beside", "Operations", "nav.list") With {.Content = Function() content}
                Dim body = DirectCast(ListPageBody.Create(page, content, New FixtureSession(), host), ListPageBody)
                Dim win = ListTestHost.ShowElement(body.Root, 1400, 900)
                Try
                    ListTestHost.WaitFor(body.List.RefreshAsync(), win.Dispatcher)
                    win.UpdateLayout()

                    Assert.NotNull(body.ActiveDetailsPane)
                    Assert.True(Math.Abs(body.ActiveDetailsPane.ActualWidth - host.Metrics().DetailsBesideWidth) <= 1.5,
                                $"Beside width={body.ActiveDetailsPane.ActualWidth}")

                    Assert.True(body.Reveal("op00042"))
                    ListTestHost.Pump(win.Dispatcher)
                    Assert.Equal({"op00042"}, body.List.Selection.Keys)
                    Assert.Equal(host.Strings.SelectedCount(1, 100), body.ActiveSelectionCountText)
                Finally
                    body.Close()
                    win.Close()
                End Try
            End Sub)
    End Sub

    <Fact>
    Public Sub TwoViewPage_restores_view_from_PageState()
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost()
                Dim content = ListPageFixtures.TwoViewPage()
                Dim page As New PageNode("two-views", "Two Views", "nav.list") With {.Content = Function() content}
                Dim body = DirectCast(ListPageBody.Create(page, content, New FixtureSession(), host), ListPageBody)
                Dim win = ListTestHost.ShowElement(body.Root, 900, 500)
                Try
                    body.RestoreState(New PageState With {.View = "grouped"})
                    ListTestHost.WaitFor(body.List.RefreshAsync(), win.Dispatcher)

                    Assert.Equal("grouped", body.ActiveViewId)
                    Assert.Equal("grouped", body.CaptureState().View)
                    Assert.True(body.List.Source.IsGrouped)
                Finally
                    body.Close()
                    win.Close()
                End Try
            End Sub)
    End Sub

    <Fact>
    Public Sub ApplyProbeState_opens_known_view_and_rejects_unknown_id()
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost()
                Dim content = ListPageFixtures.TwoViewPage()
                Dim page As New PageNode("two-views-probe", "Two Views", "nav.list") With {.Content = Function() content}
                Dim body = DirectCast(ListPageBody.Create(page, content, New FixtureSession(), host), ListPageBody)
                Dim win = ListTestHost.ShowElement(body.Root, 900, 500)
                Try
                    Assert.False(body.ApplyProbeState("view:no-such-view"))
                    Assert.True(body.ApplyProbeState("view:grouped"))
                    Assert.Equal("grouped", body.ActiveViewId)
                    Assert.True(body.ApplyProbeState("default"))
                Finally
                    body.Close()
                    win.Close()
                End Try
            End Sub)
    End Sub

End Class
