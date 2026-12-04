Option Strict On

Imports System.Threading.Tasks
Imports System.Windows
Imports System.Windows.Input
Imports Sza.UiKit.Controls
Imports Sza.UiKit.Lists
Imports Sza.UiKit.Model
Imports Ui.Tests.Fixtures
Imports Xunit

''' <summary>The drag hooks of a KitList (specification 04, slice 04-M rule 6; KIT_API.md 4.7.8).</summary>
<Trait("Kind", "UiKit")>
<Collection("UiSerial")>
Public NotInheritable Class DragDropFacts

    Private Const Both As DragDropEffects = DragDropEffects.Copy Or DragDropEffects.Move
    Private Const LeftButton As DragDropKeyStates = DragDropKeyStates.LeftMouseButton

    Private Shared Function RowOf(list As KitList, key As String) As KitRow
        Return list.Core.Rows.First(Function(r) Not r.IsGroup AndAlso r.Key = key)
    End Function

    Private Shared Function IdsOf(rows As IReadOnlyList(Of FixtureOperation)) As String
        Return String.Join(",", rows.Select(Function(r) r.Id))
    End Function

    Private Shared Function Times(asked As List(Of String), id As String) As Integer
        Return asked.Where(Function(x) x = id).Count()
    End Function

    Private Shared Function FailingData() As System.Windows.IDataObject
        Throw New InvalidOperationException("Internal detail")
    End Function

    ''' <summary>A list of ten rows op00000..op00009 in data order, with both hooks unless a fact says otherwise.</summary>
    Private Shared Function DragSpec(ran As List(Of String)) As ListSpec(Of FixtureOperation)
        Dim result = ListFixtures.Operations(ListFixtures.Rows(10), ran)
        result.DefaultSort = Nothing
        result.DragOut = Function(rows) New DataObject("fixture", IdsOf(rows))
        result.DropOn = Function(row, data) DropOffer.Refuse
        Return result
    End Function

    <Theory>
    <InlineData(False, False, False)>
    <InlineData(True, False, False)>
    <InlineData(False, True, False)>
    <InlineData(True, True, True)>
    Public Sub Drag_and_drop_is_off_unless_both_hooks_are_declared(withDragOut As Boolean, withDropOn As Boolean, isOn As Boolean)
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost()
                Dim asked As New List(Of String)()
                Dim spec = ListFixtures.Operations(ListFixtures.Rows(5), New List(Of String)())
                spec.DefaultSort = Nothing
                If withDragOut Then spec.DragOut = Function(rows) New DataObject("fixture", IdsOf(rows))
                If withDropOn Then
                    spec.DropOn = Function(row, data)
                                      asked.Add(row.Id)
                                      Return DropOffer.Accept("Копировать сюда", Function() Task.CompletedTask)
                                  End Function
                End If
                Dim list As New KitList(spec, New FixtureSession(), Nothing, host)
                Dim win = ListTestHost.Show(list, 800, 400)
                Try
                    ListTestHost.WaitFor(list.RefreshAsync(), win.Dispatcher)
                    Dim dd = list.DragDropController
                    Dim calls = 0
                    dd.DoDragDropHook = Function(source, data, allowed)
                                            calls += 1
                                            Return DragDropEffects.None
                                        End Function

                    dd.StartDrag({"op00001"})
                    Dim effect = dd.Feedback(RowOf(list, "op00002"), New DataObject("fixture", "x"), LeftButton, Both, New Point(10, 10))

                    Assert.Equal(isOn, dd.IsOn)
                    Assert.Equal(isOn, list.GetInnerControlForInternalUse().AllowDrop)
                    Assert.Equal(If(isOn, 1, 0), calls)
                    Assert.Equal(If(isOn, DragDropEffects.Copy, DragDropEffects.None), effect)
                    Assert.Equal(If(isOn, 1, 0), asked.Count)
                Finally
                    win.Close()
                End Try
            End Sub)
    End Sub

    <Fact>
    Public Sub Drag_hands_the_command_rows_to_DoDragDrop_in_list_order()
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost()
                Dim received As New List(Of String)()
                Dim spec = DragSpec(New List(Of String)())
                spec.DragOut = Function(rows)
                                   received.Add(IdsOf(rows))
                                   Return New DataObject("fixture", IdsOf(rows))
                               End Function
                Dim list As New KitList(spec, New FixtureSession(), Nothing, host)
                Dim win = ListTestHost.Show(list, 800, 400)
                Try
                    ListTestHost.WaitFor(list.RefreshAsync(), win.Dispatcher)
                    Dim dd = list.DragDropController
                    list.Selection.[Select]({"op00004", "op00001", "op00002"})

                    Assert.Equal({"op00001", "op00002", "op00004"}, dd.DragKeysFor("op00002"))
                    Assert.Equal({"op00007"}, dd.DragKeysFor("op00007"))

                    Dim hookSource As DependencyObject = Nothing
                    Dim hookData As System.Windows.IDataObject = Nothing
                    Dim hookAllowed = DragDropEffects.None
                    dd.DoDragDropHook = Function(source, data, allowed)
                                            hookSource = source
                                            hookData = data
                                            hookAllowed = allowed
                                            Return DragDropEffects.Copy
                                        End Function

                    Assert.Equal(DragDropEffects.Copy, dd.StartDrag({"op00004", "op00001"}))
                    Assert.Equal({"op00001,op00004"}, received)
                    Assert.Same(list.GetInnerControlForInternalUse(), hookSource)
                    Assert.Equal("op00001,op00004", CStr(hookData.GetData("fixture")))
                    Assert.Equal(Both, hookAllowed)
                Finally
                    win.Close()
                End Try
            End Sub)
    End Sub

    <Fact>
    Public Sub Failing_or_empty_DragOut_starts_no_drag()
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost()
                Dim spec = DragSpec(New List(Of String)())
                Dim failing = True
                spec.DragOut = Function(rows) If(failing, FailingData(), Nothing)
                Dim list As New KitList(spec, New FixtureSession(), Nothing, host)
                Dim win = ListTestHost.Show(list, 800, 400)
                Try
                    ListTestHost.WaitFor(list.RefreshAsync(), win.Dispatcher)
                    Dim dd = list.DragDropController
                    Dim calls = 0
                    dd.DoDragDropHook = Function(source, data, allowed)
                                            calls += 1
                                            Return DragDropEffects.Copy
                                        End Function

                    Assert.Equal(DragDropEffects.None, dd.StartDrag({"op00001"}))
                    failing = False
                    Assert.Equal(DragDropEffects.None, dd.StartDrag({"op00001"}))
                    Assert.Equal(DragDropEffects.None, dd.StartDrag({"no-such-row"}))
                    Assert.Equal(0, calls)
                Finally
                    win.Close()
                End Try
            End Sub)
    End Sub

    <Fact>
    Public Sub Feedback_draws_the_caption_at_the_pointer_and_asks_DropOn_again_only_on_a_change()
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost()
                Dim asked As New List(Of String)()
                Dim spec = DragSpec(New List(Of String)())
                spec.DropOn = Function(row, data)
                                  asked.Add(row.Id)
                                  Return DropOffer.Accept("Копировать сюда", Function() Task.CompletedTask)
                              End Function
                Dim list As New KitList(spec, New FixtureSession(), Nothing, host)
                Dim win = ListTestHost.Show(list, 800, 400)
                Try
                    ListTestHost.WaitFor(list.RefreshAsync(), win.Dispatcher)
                    Dim dd = list.DragDropController
                    Dim lb = list.GetInnerControlForInternalUse()
                    Dim data As New DataObject("fixture", "x")
                    Dim row1 = RowOf(list, "op00001")

                    Assert.Equal(DragDropEffects.Copy, dd.Feedback(row1, data, LeftButton, Both, New Point(40, 30)))
                    win.UpdateLayout()
                    Assert.Equal("Копировать сюда", dd.CaptionText)
                    Dim bounds = dd.CaptionBounds
                    Assert.True(bounds.Width > 0 AndAlso bounds.Height > 0, $"caption size {bounds}")
                    Assert.True(bounds.Left > 40 AndAlso bounds.Top > 30, $"caption at {bounds}, pointer at 40,30")

                    ' The same row, data and modifiers: DropOn is not asked again.
                    dd.Feedback(row1, data, LeftButton, Both, New Point(41, 31))
                    Assert.Equal(1, Times(asked, "op00001"))

                    ' A modifier key or a new data object asks again; a mouse button does not.
                    dd.Feedback(row1, data, LeftButton Or DragDropKeyStates.ControlKey, Both, New Point(41, 31))
                    Assert.Equal(2, Times(asked, "op00001"))
                    dd.Feedback(row1, data, LeftButton Or DragDropKeyStates.ControlKey Or DragDropKeyStates.RightMouseButton, Both, New Point(41, 31))
                    Assert.Equal(2, Times(asked, "op00001"))
                    dd.Feedback(row1, New DataObject("fixture", "y"), LeftButton, Both, New Point(41, 31))
                    Assert.Equal(3, Times(asked, "op00001"))

                    ' Where the list ends the caption goes to the other side of the pointer.
                    Dim corner As New Point(lb.ActualWidth - 2, lb.ActualHeight - 2)
                    Assert.Equal(DragDropEffects.Copy, dd.Feedback(RowOf(list, "op00002"), data, LeftButton, Both, corner))
                    win.UpdateLayout()
                    bounds = dd.CaptionBounds
                    Assert.True(bounds.Right <= corner.X + 0.5 AndAlso bounds.Bottom <= corner.Y + 0.5,
                                $"caption at {bounds}, pointer at {corner}")
                Finally
                    win.Close()
                End Try
            End Sub)
    End Sub

    <Fact>
    Public Sub Feedback_refuses_no_row_a_refused_offer_a_failing_DropOn_and_a_move_only_source()
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost()
                Dim spec = DragSpec(New List(Of String)())
                spec.DropOn = Function(row, data)
                                  If row.Id = "op00003" Then Return DropOffer.Refuse
                                  If row.Id = "op00006" Then Throw New InvalidOperationException("Internal detail")
                                  Return DropOffer.Accept("Копировать сюда", Function() Task.CompletedTask)
                              End Function
                Dim list As New KitList(spec, New FixtureSession(), Nothing, host)
                Dim win = ListTestHost.Show(list, 800, 400)
                Try
                    ListTestHost.WaitFor(list.RefreshAsync(), win.Dispatcher)
                    Dim dd = list.DragDropController
                    Dim data As New DataObject("fixture", "x")
                    Dim at As New Point(20, 20)

                    Assert.Equal(DragDropEffects.Copy, dd.Feedback(RowOf(list, "op00001"), data, LeftButton, Both, at))
                    Assert.NotNull(dd.CaptionText)

                    Assert.Equal(DragDropEffects.None, dd.Feedback(RowOf(list, "op00003"), data, LeftButton, Both, at))
                    Assert.Null(dd.CaptionText)
                    Assert.Equal(DragDropEffects.None, dd.Feedback(Nothing, data, LeftButton, Both, at))
                    Assert.Equal(DragDropEffects.None, dd.Feedback(RowOf(list, "op00006"), data, LeftButton, Both, at))
                    Assert.Equal(DragDropEffects.None, dd.Feedback(RowOf(list, "op00001"), Nothing, LeftButton, Both, at))
                    Assert.Equal(DragDropEffects.None, dd.Feedback(RowOf(list, "op00001"), data, LeftButton, DragDropEffects.Move, at))
                    Assert.Null(dd.CaptionText)
                    Assert.True(dd.CaptionBounds.IsEmpty)
                Finally
                    win.Close()
                End Try
            End Sub)
    End Sub

    <Fact>
    Public Sub A_drag_from_the_list_takes_no_drop_on_its_own_rows()
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost()
                Dim spec = DragSpec(New List(Of String)())
                spec.DropOn = Function(row, data) DropOffer.Accept("Копировать сюда", Function() Task.CompletedTask)
                Dim list As New KitList(spec, New FixtureSession(), Nothing, host)
                Dim win = ListTestHost.Show(list, 800, 400)
                Try
                    ListTestHost.WaitFor(list.RefreshAsync(), win.Dispatcher)
                    Dim dd = list.DragDropController
                    Dim onDragged = DragDropEffects.Copy
                    Dim onOther = DragDropEffects.None
                    Dim captionDuring As String = Nothing
                    dd.DoDragDropHook = Function(source, data, allowed)
                                            onDragged = dd.Feedback(RowOf(list, "op00001"), data, LeftButton, allowed, New Point(20, 20))
                                            onOther = dd.Feedback(RowOf(list, "op00007"), data, LeftButton, allowed, New Point(20, 20))
                                            captionDuring = dd.CaptionText
                                            Return DragDropEffects.None
                                        End Function

                    dd.StartDrag({"op00001", "op00002"})

                    Assert.Equal(DragDropEffects.None, onDragged)
                    Assert.Equal(DragDropEffects.Copy, onOther)
                    Assert.Equal("Копировать сюда", captionDuring)
                    Assert.Null(dd.CaptionText)
                    Assert.Equal(DragDropEffects.Copy,
                                 dd.Feedback(RowOf(list, "op00001"), New DataObject("fixture", "x"), LeftButton, Both, New Point(20, 20)))
                Finally
                    win.Close()
                End Try
            End Sub)
    End Sub

    <Fact>
    Public Sub A_group_row_neither_drags_nor_takes_a_drop()
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost()
                Dim asked As New List(Of String)()
                Dim spec = ListFixtures.Grouped(ListFixtures.Rows(10), New List(Of String)())
                spec.DefaultSort = Nothing
                spec.DragOut = Function(rows) New DataObject("fixture", IdsOf(rows))
                spec.DropOn = Function(row, data)
                                  asked.Add(row.Id)
                                  Return DropOffer.Accept("Копировать сюда", Function() Task.CompletedTask)
                              End Function
                Dim list As New KitList(spec, New FixtureSession(), Nothing, host)
                Dim win = ListTestHost.Show(list, 800, 400)
                Try
                    ListTestHost.WaitFor(list.RefreshAsync(), win.Dispatcher)
                    Dim dd = list.DragDropController
                    Dim calls = 0
                    dd.DoDragDropHook = Function(source, dragged, allowed)
                                            calls += 1
                                            Return DragDropEffects.None
                                        End Function
                    Dim group = list.Core.Rows.First(Function(r) r.IsGroup)
                    Dim data As New DataObject("fixture", "x")

                    Assert.Equal(DragDropEffects.None, dd.Feedback(group, data, LeftButton, Both, New Point(20, 20)))
                    Assert.Same(DropOffer.Refuse, list.Source.DropOfferOn(group, data))
                    Assert.Null(list.Source.DragDataOf({group}))
                    Assert.Equal(DragDropEffects.None, dd.StartDrag({group.Key}))
                    Assert.Empty(asked)
                    Assert.Equal(0, calls)
                Finally
                    win.Close()
                End Try
            End Sub)
    End Sub

    <Fact>
    Public Sub An_accepted_drop_runs_its_offer_after_the_drop_returns()
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost()
                Dim ran As New List(Of String)()
                Dim spec = DragSpec(ran)
                spec.DropOn = Function(row, data)
                                  If row.Id = "op00003" Then Return DropOffer.Refuse
                                  Return DropOffer.Accept("Копировать сюда",
                                                          Function()
                                                              ran.Add("drop:" & row.Id)
                                                              Return Task.CompletedTask
                                                          End Function)
                              End Function
                Dim list As New KitList(spec, New FixtureSession(), Nothing, host)
                Dim win = ListTestHost.Show(list, 800, 400)
                Try
                    ListTestHost.WaitFor(list.RefreshAsync(), win.Dispatcher)
                    Dim dd = list.DragDropController
                    Dim data As New DataObject("fixture", "x")
                    dd.Feedback(RowOf(list, "op00001"), data, LeftButton, Both, New Point(20, 20))

                    Assert.Equal(DragDropEffects.Copy, dd.AcceptDrop(RowOf(list, "op00001"), data, LeftButton, Both))
                    Assert.Empty(ran)
                    Assert.Null(dd.CaptionText)
                    ListTestHost.Pump(win.Dispatcher)
                    Assert.Equal({"drop:op00001"}, ran)

                    Assert.Equal(DragDropEffects.None, dd.AcceptDrop(RowOf(list, "op00003"), data, LeftButton, Both))
                    Assert.Equal(DragDropEffects.None, dd.AcceptDrop(RowOf(list, "op00004"), data, LeftButton, DragDropEffects.Move))
                    ListTestHost.Pump(win.Dispatcher)
                    Assert.Equal({"drop:op00001"}, ran)
                Finally
                    win.Close()
                End Try
            End Sub)
    End Sub

    <Fact>
    Public Sub A_drop_runs_under_the_busy_and_failure_rules_of_a_command()
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost()
                Dim session As New FixtureSession()
                Dim list As New KitList(DragSpec(New List(Of String)()), session, Nothing, host)
                Dim win = ListTestHost.Show(list, 800, 400)
                Try
                    ListTestHost.WaitFor(list.RefreshAsync(), win.Dispatcher)
                    Dim dd = list.DragDropController
                    Dim probe As New KitCommand(ListDragDrop.DropCommandId, "probe", Function(context) Task.CompletedTask)
                    Dim work As New TaskCompletionSource(Of Boolean)(TaskCreationOptions.RunContinuationsAsynchronously)
                    Dim count = 0
                    Dim slow = DropOffer.Accept("Копировать сюда",
                                                Function()
                                                    count += 1
                                                    Return work.Task
                                                End Function)
                    Dim row1 = RowOf(list, "op00001")
                    Dim row2 = RowOf(list, "op00002")

                    Dim first = dd.RunOfferAsync(slow, row1.Key, row1.Source)
                    Assert.True(list.Runner.IsBusy(probe))
                    ListTestHost.WaitFor(dd.RunOfferAsync(slow, row2.Key, row2.Source), win.Dispatcher)
                    Assert.Equal(1, count)
                    work.SetResult(True)
                    ListTestHost.WaitFor(first, win.Dispatcher)
                    Assert.False(list.Runner.IsBusy(probe))

                    Dim before = session.Notices.Count
                    Dim failing = DropOffer.Accept("Копировать сюда",
                                                   Function() Task.FromException(New InvalidOperationException("Internal detail")))
                    ListTestHost.WaitFor(dd.RunOfferAsync(failing, row1.Key, row1.Source), win.Dispatcher)
                    Assert.Equal(before + 1, session.Notices.Count)
                    Assert.Equal((host.Strings.CommandFailed, Tone.Danger), session.Notices.Last())
                    Assert.False(list.Runner.IsBusy(probe))
                Finally
                    win.Close()
                End Try
            End Sub)
    End Sub

    <Fact>
    Public Sub A_press_on_a_selected_row_keeps_the_selection_until_the_release()
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost()
                Dim list As New KitList(DragSpec(New List(Of String)()), New FixtureSession(), Nothing, host)
                Dim win = ListTestHost.Show(list, 800, 400)
                Try
                    ListTestHost.WaitFor(list.RefreshAsync(), win.Dispatcher)
                    Dim dd = list.DragDropController
                    Dim three = {"op00001", "op00002", "op00003"}
                    list.Selection.[Select](three)

                    Assert.True(dd.Press("op00002", ModifierKeys.None, New Point(10, 10)))
                    Assert.Equal(three, list.Selection.Keys)
                    Assert.Equal("op00002", list.Selection.CursorKey)
                    Assert.Equal(three, dd.DragKeysFor("op00002"))
                    dd.Release()
                    Assert.Equal({"op00002"}, list.Selection.Keys)

                    list.Selection.[Select](three)
                    Assert.False(dd.Press("op00002", ModifierKeys.Control, New Point(10, 10)))
                    Assert.False(dd.Press("op00005", ModifierKeys.None, New Point(10, 10)))
                    dd.Release()
                    Assert.Equal(three, list.Selection.Keys)
                Finally
                    win.Close()
                End Try
            End Sub)
    End Sub

    <Fact>
    Public Sub The_effect_is_copy_for_an_accepted_offer_and_never_move()
        Dim accepted = DropOffer.Accept("Копировать сюда", Function() Task.CompletedTask)
        Assert.Equal(DragDropEffects.Copy, ListDragDrop.EffectOf(accepted, Both))
        Assert.Equal(DragDropEffects.Copy, ListDragDrop.EffectOf(accepted, DragDropEffects.Copy Or DragDropEffects.Link))
        Assert.Equal(DragDropEffects.None, ListDragDrop.EffectOf(accepted, DragDropEffects.Move))
        Assert.Equal(DragDropEffects.None, ListDragDrop.EffectOf(DropOffer.Refuse, DragDropEffects.Copy))
        Assert.Equal(DragDropEffects.None, ListDragDrop.EffectOf(Nothing, DragDropEffects.Copy))
    End Sub

End Class
