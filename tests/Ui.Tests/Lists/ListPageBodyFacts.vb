Option Strict On

Imports System.Windows
Imports Sza.UiKit.Host
Imports Sza.UiKit.Lists
Imports Sza.UiKit.Model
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

    ''' <summary>FMSWIN-1080: ListPageBody raises IPageBody.StateChanged on the dispatcher after the initial load
    ''' and after a Subscribe reload, both with and without Above groups, and after AboveRows refreshes.</summary>
    <Theory>
    <InlineData(False)>
    <InlineData(True)>
    Public Sub StateChanged_fires_after_initial_load_and_subscribe_reload(withAbove As Boolean)
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost()
                Dim notice As Action = Nothing
                Dim body As ListPageBody = Nothing
                Dim stateChanges As Integer = 0
                Dim headSeen As String = ""
                Dim headAtStateChanged As String = ""
                Dim initialGate As New TaskCompletionSource(Of IReadOnlyList(Of FixtureOperation))(TaskCreationOptions.RunContinuationsAsynchronously)
                Dim loadCount As Integer = 0
                Dim data As New List(Of FixtureOperation)(ListPageFixtures.Data)
                Dim spec As New ListSpec(Of FixtureOperation)(
                    "fixture-state-changed-" & withAbove.ToString(),
                    Function(row) row.Id,
                    Function(cancel)
                        Dim current As Integer = System.Threading.Interlocked.Increment(loadCount)
                        If current = 1 Then Return initialGate.Task
                        Return Task.FromResult(Of IReadOnlyList(Of FixtureOperation))(data.ToArray())
                    End Function)
                spec.Columns = {
                    New ListColumn(Of FixtureOperation)("name", "Название", Function(row) row.Name) With {
                        .Required = True, .MinWidth = 140, .Weight = 2}}
                Dim aboveGroups As SettingGroup() = Nothing
                If withAbove Then
                    Dim head As New SettingGroup("head", "") With {
                        .Collapsible = False,
                        .Rows = New SettingBase() {
                            New StateSetting("head.state", "Head") With {
                                .Text = Function()
                                            headSeen = If(body Is Nothing, "-", body.List.Core.MatchedCount.ToString())
                                            Return headSeen
                                        End Function,
                                .Tone = Function() Tone.Neutral}}}
                    aboveGroups = New SettingGroup() {head}
                End If
                Dim content As New ListPage With {
                    .List = spec,
                    .Above = aboveGroups,
                    .Subscribe = Function(changed)
                                     notice = changed
                                     Return New TestSubscription(Sub()
                                                                 End Sub)
                                 End Function}
                Dim page As New PageNode("ops-state-" & withAbove.ToString(), "Operations", "nav.list") With {.Content = Function() content}
                body = DirectCast(ListPageBody.Create(page, content, New FixtureSession(), host), ListPageBody)
                Dim stateChangedHandler As EventHandler =
                    Sub(s, e)
                        stateChanges += 1
                        headAtStateChanged = headSeen
                    End Sub
                AddHandler body.StateChanged, stateChangedHandler
                Dim win = ListTestHost.ShowElement(body.Root, 900, 600)
                Try
                    Assert.NotNull(notice)
                    initialGate.TrySetResult(data.ToArray())
                    PumpUntil(win.Dispatcher, Function() stateChanges >= 1, 5)
                    Dim expectedInitial As Integer = data.Count
                    Assert.Equal(expectedInitial, body.List.Core.MatchedCount)
                    Assert.True(stateChanges >= 1, "StateChanged did not fire after initial load")
                    If withAbove Then
                        Assert.Equal(expectedInitial.ToString(), headAtStateChanged)
                    End If

                    Dim beforeReload As Integer = stateChanges
                    data.Add(New FixtureOperation With {
                        .Id = "op99995", .Name = "Поздняя операция", .Action = "Копировать",
                        .Source = "D:\Фото\Новая", .LastResult = "Готово", .Enabled = True})
                    notice()
                    PumpUntil(win.Dispatcher, Function() stateChanges > beforeReload, 5)
                    Assert.Equal(expectedInitial + 1, body.List.Core.MatchedCount)
                    Assert.True(stateChanges > beforeReload, "StateChanged did not fire after Subscribe reload")
                    If withAbove Then
                        Assert.Equal((expectedInitial + 1).ToString(), headAtStateChanged)
                    End If
                Finally
                    RemoveHandler body.StateChanged, stateChangedHandler
                    body.Close()
                    win.Close()
                End Try
            End Sub)
    End Sub

    ''' <summary>FMSWIN-0571: the page's own Refresh runs on a refresh and the list loads what it left behind,
    ''' RefreshEvery ticks while the page is the open one, and a change notice re-reads without a live read.</summary>
    <Fact>
    Public Sub Page_refresh_and_interval_run_while_the_page_is_open()
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost()
                Dim data As New List(Of FixtureOperation)(ListPageFixtures.Data)
                Dim notice As Action = Nothing
                Dim liveReads As Integer = 0
                Dim content As New ListPage With {
                    .List = ListFixtures.Operations(data, New List(Of String)()),
                    .Refresh = Function(token)
                                   liveReads += 1
                                   If liveReads = 1 Then
                                       data.Add(New FixtureOperation With {
                                           .Id = "op99997", .Name = "Поздняя операция", .Action = "Копировать",
                                           .Source = "D:\Фото\Новая", .LastResult = "Готово", .Enabled = True})
                                   End If
                                   Return Task.CompletedTask
                               End Function,
                    .RefreshEvery = TimeSpan.FromMilliseconds(50),
                    .Subscribe = Function(changed)
                                     notice = changed
                                     Return New TestSubscription(Sub()
                                                                 End Sub)
                                 End Function}
                Dim page As New PageNode("ops-live", "Operations", "nav.list") With {.Content = Function() content}
                Dim body = DirectCast(ListPageBody.Create(page, content, New FixtureSession(), host), ListPageBody)
                Dim live = DirectCast(body, Sza.UiKit.Rows.IPageBody)
                Dim win = ListTestHost.ShowElement(body.Root, 900, 600)
                Try
                    ListTestHost.WaitFor(body.List.RefreshAsync(), win.Dispatcher)
                    Dim before As Integer = ListPageFixtures.Data.Count

                    ListTestHost.WaitFor(live.RefreshInPlace(), win.Dispatcher)
                    Assert.True(liveReads >= 1)
                    Assert.Equal(before + 1, body.List.Core.MatchedCount)

                    ' the interval ticks on its own
                    Dim seen As Integer = liveReads
                    PumpUntil(win.Dispatcher, Function() liveReads >= seen + 2, 3)
                    Assert.True(liveReads >= seen + 2, "RefreshEvery did not tick")

                    ' a page that is not the open one neither ticks nor reads
                    live.SetActive(False)
                    seen = liveReads
                    ListTestHost.WaitFor(live.RefreshInPlace(), win.Dispatcher)
                    PumpUntil(win.Dispatcher, Function() False, 0.3)
                    Assert.Equal(seen, liveReads)
                    live.SetActive(True)
                    PumpUntil(win.Dispatcher, Function() liveReads > seen, 3)
                    Assert.True(liveReads > seen)

                    live.Close()
                    seen = liveReads
                    notice()
                    PumpUntil(win.Dispatcher, Function() False, 0.3)
                    Assert.Equal(seen, liveReads)
                Finally
                    body.Close()
                    win.Close()
                End Try
            End Sub)
    End Sub

    ''' <summary>A change notice only re-reads: a Refresh that raises its own change would loop.</summary>
    <Fact>
    Public Sub Subscribe_notice_does_not_start_a_live_read()
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost()
                Dim data As New List(Of FixtureOperation)(ListPageFixtures.Data)
                Dim notice As Action = Nothing
                Dim liveReads As Integer = 0
                Dim content As New ListPage With {
                    .List = ListFixtures.Operations(data, New List(Of String)()),
                    .Refresh = Function(token)
                                   liveReads += 1
                                   Return Task.CompletedTask
                               End Function,
                    .Subscribe = Function(changed)
                                     notice = changed
                                     Return New TestSubscription(Sub()
                                                                 End Sub)
                                 End Function}
                Dim page As New PageNode("ops-notice", "Operations", "nav.list") With {.Content = Function() content}
                Dim body = DirectCast(ListPageBody.Create(page, content, New FixtureSession(), host), ListPageBody)
                Dim win = ListTestHost.ShowElement(body.Root, 900, 600)
                Try
                    ListTestHost.WaitFor(body.List.RefreshAsync(), win.Dispatcher)
                    data.Add(New FixtureOperation With {
                        .Id = "op99996", .Name = "Поздняя операция", .Action = "Копировать",
                        .Source = "D:\Фото\Новая", .LastResult = "Готово", .Enabled = True})
                    notice()
                    PumpUntil(win.Dispatcher, Function() body.List.Core.MatchedCount > ListPageFixtures.Data.Count, 3)
                    Assert.Equal(ListPageFixtures.Data.Count + 1, body.List.Core.MatchedCount)
                    Assert.Equal(0, liveReads)
                Finally
                    body.Close()
                    win.Close()
                End Try
            End Sub)
    End Sub

    Private Shared Sub PumpUntil(dispatcher As System.Windows.Threading.Dispatcher, done As Func(Of Boolean), seconds As Double)
        Dim deadline As DateTime = DateTime.UtcNow.AddSeconds(seconds)
        Do While Not done() AndAlso DateTime.UtcNow < deadline
            ListTestHost.Pump(dispatcher)
            System.Threading.Thread.Sleep(5)
        Loop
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
