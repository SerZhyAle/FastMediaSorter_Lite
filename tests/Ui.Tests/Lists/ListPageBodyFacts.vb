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

    <Fact>
    Public Sub Subscribe_notice_reloads_list_in_place_and_disposes_on_close()
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost()
                Dim notice As Action = Nothing
                Dim disposed As Integer = 0
                ' A private copy of the fixture data: the list reads it on every Load, so the fact
                ' mutates it and the change notice must bring the new row in without a manual refresh.
                Dim data As New List(Of FixtureOperation)(ListPageFixtures.Data)
                Dim content As New ListPage With {
                    .List = ListFixtures.Operations(data, New List(Of String)()),
                    .Subscribe = Function(changed)
                                     notice = changed
                                     Return New TestSubscription(Sub() disposed += 1)
                                 End Function}
                Dim page As New PageNode("ops-subscribe", "Operations", "nav.list") With {.Content = Function() content}
                Dim body = DirectCast(ListPageBody.Create(page, content, New FixtureSession(), host), ListPageBody)
                Dim win = ListTestHost.ShowElement(body.Root, 900, 600)
                Try
                    ListTestHost.WaitFor(body.List.RefreshAsync(), win.Dispatcher)
                    Assert.NotNull(notice)
                    Dim before As Integer = body.List.Core.MatchedCount
                    data.Add(New FixtureOperation With {
                        .Id = "op99999", .Name = "Поздняя операция", .Action = "Копировать",
                        .Source = "D:\Фото\Новая", .LastResult = "Готово", .Enabled = True})
                    notice()
                    Dim deadline As DateTime = DateTime.UtcNow.AddSeconds(5)
                    Do While body.List.Core.MatchedCount = before AndAlso DateTime.UtcNow < deadline
                        ListTestHost.Pump(win.Dispatcher)
                    Loop
                    Assert.Equal(before + 1, body.List.Core.MatchedCount)
                Finally
                    body.Close()
                    win.Close()
                End Try
                Assert.Equal(1, disposed)
            End Sub)
    End Sub

    ''' <summary>A head line above the list (the Share Manager's "disks shared: N, open: M") reads the source the list
    ''' loads. It used to be re-read BEFORE the list reload and never after the first load, so it showed the previous
    ''' answer: "1 disk, none open" beside a row that said Open.</summary>
    <Fact>
    Public Sub Rows_above_the_list_are_read_again_after_every_load()
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost()
                Dim notice As Action = Nothing
                Dim body As ListPageBody = Nothing
                Dim headSeen As String = ""
                Dim data As New List(Of FixtureOperation)(ListPageFixtures.Data)
                Dim head As New SettingGroup("head", "") With {
                    .Collapsible = False,
                    .Rows = New SettingBase() {
                        New StateSetting("head.state", "Head") With {
                            .Text = Function()
                                        headSeen = If(body Is Nothing, "-", body.List.Core.MatchedCount.ToString())
                                        Return headSeen
                                    End Function,
                            .Tone = Function() Tone.Neutral}}}
                Dim content As New ListPage With {
                    .List = ListFixtures.Operations(data, New List(Of String)()),
                    .Above = New SettingGroup() {head},
                    .Subscribe = Function(changed)
                                     notice = changed
                                     Return New TestSubscription(Sub()
                                                                 End Sub)
                                 End Function}
                Dim page As New PageNode("ops-above", "Operations", "nav.list") With {.Content = Function() content}
                body = DirectCast(ListPageBody.Create(page, content, New FixtureSession(), host), ListPageBody)
                Dim win = ListTestHost.ShowElement(body.Root, 900, 600)
                Try
                    ListTestHost.WaitFor(body.List.RefreshAsync(), win.Dispatcher)
                    Dim before As Integer = body.List.Core.MatchedCount
                    Dim deadline As DateTime = DateTime.UtcNow.AddSeconds(5)
                    Do While headSeen <> before.ToString() AndAlso DateTime.UtcNow < deadline
                        ListTestHost.Pump(win.Dispatcher)
                    Loop
                    Assert.Equal(before.ToString(), headSeen)

                    data.Add(New FixtureOperation With {
                        .Id = "op99998", .Name = "Поздняя операция", .Action = "Копировать",
                        .Source = "D:\Фото\Новая", .LastResult = "Готово", .Enabled = True})
                    notice()
                    deadline = DateTime.UtcNow.AddSeconds(5)
                    Do While headSeen <> (before + 1).ToString() AndAlso DateTime.UtcNow < deadline
                        ListTestHost.Pump(win.Dispatcher)
                    Loop
                    Assert.Equal((before + 1).ToString(), headSeen)
                Finally
                    body.Close()
                    win.Close()
                End Try
            End Sub)
    End Sub

    <Fact>
    Public Sub Page_without_subscription_keeps_working()
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost()
                Dim content = ListPageFixtures.OperationsPage()
                Dim page As New PageNode("ops-plain", "Operations", "nav.list") With {.Content = Function() content}
                Dim body = DirectCast(ListPageBody.Create(page, content, New FixtureSession(), host), ListPageBody)
                Dim win = ListTestHost.ShowElement(body.Root, 900, 600)
                Try
                    ListTestHost.WaitFor(body.List.RefreshAsync(), win.Dispatcher)
                    Assert.True(body.List.Core.MatchedCount > 0)
                Finally
                    body.Close()
                    win.Close()
                End Try
            End Sub)
    End Sub

    Private NotInheritable Class TestSubscription
        Implements IDisposable

        Private ReadOnly _onDispose As Action

        Friend Sub New(onDispose As Action)
            _onDispose = onDispose
        End Sub

        Public Sub Dispose() Implements IDisposable.Dispose
            _onDispose()
        End Sub
    End Class

End Class
