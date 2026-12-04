Option Strict On

Imports System.Windows.Input
Imports Sza.UiKit.Controls
Imports Sza.UiKit.Lists
Imports Xunit

<Trait("Kind", "UiKit")>
<Collection("UiSerial")>
Public NotInheritable Class MarksFacts

    <Fact>
    Public Sub MarkMode_insert_marks_and_advances_survives_refresh_sort_and_invert()
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost()
                Dim data = ListFixtures.Rows(10)
                Dim spec = ListFixtures.Operations(data, New List(Of String)())
                spec.MarkMode = True
                spec.DefaultSort = Nothing
                Dim list As New KitList(spec, New FixtureSession(), Nothing, host)
                Dim win = ListTestHost.Show(list, 800, 400)
                Try
                    ListTestHost.WaitFor(list.RefreshAsync(), win.Dispatcher)
                    list.Selection.[Select]({"op00001"})

                    list.TriggerKeyForTest(Key.Insert)
                    Assert.Equal({"op00001"}, list.Selection.MarkedKeys)
                    Assert.Equal("op00002", list.Selection.CursorKey)
                    Assert.Equal({"op00001"}, list.Context().SelectedKeys)

                    ' Survives refresh and sort
                    ListTestHost.WaitFor(list.RefreshAsync(), win.Dispatcher)
                    Assert.Equal({"op00001"}, list.Selection.MarkedKeys)

                    list.Header.ClickHeaderForTest("name")
                    ListTestHost.Pump(win.Dispatcher)
                    Assert.Equal({"op00001"}, list.Selection.MarkedKeys)

                    ' Invert flips marks
                    list.Selection.Invert()
                    Assert.Equal(9, list.Selection.MarkedKeys.Count)
                    Assert.DoesNotContain("op00001", list.Selection.MarkedKeys)
                Finally
                    win.Close()
                End Try
            End Sub)
    End Sub

    <Fact>
    Public Sub ActiveList_tracks_single_active_pane_per_window()
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost()
                Dim specA = ListFixtures.Operations(ListFixtures.Rows(5), New List(Of String)())
                Dim specB = ListFixtures.Operations(ListFixtures.Rows(5), New List(Of String)())
                Dim listA As New KitList(specA, New FixtureSession(), Nothing, host)
                Dim listB As New KitList(specB, New FixtureSession(), Nothing, host)
                Dim split As New KitSplit With {.First = listA, .Second = listB}
                Dim win = ListTestHost.ShowElement(split, 900, 400)
                Try
                    Dim activeTracker = ActiveList.Of(win)
                    Dim activatedB As Integer = 0
                    AddHandler listB.Activated, Sub(s, e) activatedB += 1

                    listA.Activate()
                    Assert.Same(listA, activeTracker.Current)
                    Assert.True(listA.IsActive)

                    listB.Activate()
                    Assert.Same(listB, activeTracker.Current)
                    Assert.True(listB.IsActive)
                    Assert.False(listA.IsActive)
                    Assert.Equal(1, activatedB)
                Finally
                    win.Close()
                End Try
            End Sub)
    End Sub

End Class
