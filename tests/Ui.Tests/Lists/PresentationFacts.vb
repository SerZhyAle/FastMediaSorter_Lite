Option Strict On

Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows.Media
Imports Sza.UiKit.Controls
Imports Sza.UiKit.Model
Imports Xunit

<Trait("Kind", "UiKit")>
<Collection("UiSerial")>
Public NotInheritable Class PresentationFacts

    <Theory>
    <InlineData(ListPresentation.Tiles)>
    <InlineData(ListPresentation.Compact)>
    Public Sub A_change_of_rows_that_are_not_on_screen_leaves_the_tiles_standing(presentation As ListPresentation)
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost()
                Dim data = ListFixtures.Rows(2000)
                Dim spec = ListFixtures.Operations(data, New List(Of String)())
                spec.Presentations = ListPresentation.Details Or ListPresentation.Compact Or ListPresentation.Tiles
                spec.DefaultPresentation = presentation
                spec.DefaultSort = Nothing

                Dim list As New KitList(spec, New FixtureSession(), Nothing, host)
                Dim win = ListTestHost.Show(list, 900, 400)
                Try
                    ListTestHost.WaitFor(list.RefreshAsync(), win.Dispatcher)
                    win.UpdateLayout()

                    ' Far below the view: removed rows, then rows that change places.
                    data.RemoveRange(1500, 20)
                    ListTestHost.WaitFor(list.RefreshAsync(), win.Dispatcher)
                    data.Reverse(1200, 40)
                    ListTestHost.WaitFor(list.RefreshAsync(), win.Dispatcher)
                    ' On screen, so that a child does move and one does go.
                    data.Reverse(0, 6)
                    ListTestHost.WaitFor(list.RefreshAsync(), win.Dispatcher)
                    data.RemoveAt(1)
                    ListTestHost.WaitFor(list.RefreshAsync(), win.Dispatcher)
                    win.UpdateLayout()

                    Assert.True(list.RealizedRowCount() > 0)
                Finally
                    win.Close()
                End Try
            End Sub)
    End Sub

    <Fact>
    Public Sub Tiles_virtualizes_10000_rows_keeps_selection_across_switch_and_loads_images_only_for_visible()
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost()
                Dim data = ListFixtures.Rows(10000)
                Dim imageRequested As New HashSet(Of String)(StringComparer.Ordinal)
                Dim spec = ListFixtures.Operations(data, New List(Of String)())
                spec.Presentations = ListPresentation.Details Or ListPresentation.Compact Or ListPresentation.Tiles
                spec.DefaultPresentation = ListPresentation.Details
                spec.DefaultSort = Nothing
                spec.Image = Function(row, size, cancel)
                                 SyncLock imageRequested
                                     imageRequested.Add(row.Id)
                                 End SyncLock
                                 Return Task.FromResult(Of ImageSource)(Nothing)
                             End Function

                Dim list As New KitList(spec, New FixtureSession(), Nothing, host)
                Dim win = ListTestHost.Show(list, 900, 400)
                Try
                    ListTestHost.WaitFor(list.RefreshAsync(), win.Dispatcher)
                    list.Selection.[Select]({"op00002", "op00004"})
                    ListTestHost.Pump(win.Dispatcher)

                    list.StateStore.SetPresentation(ListPresentation.Tiles)
                    ListTestHost.Pump(win.Dispatcher)
                    win.UpdateLayout()

                    Assert.Equal({"op00002", "op00004"}, list.Selection.Keys)
                    Assert.Equal("op00002", list.Selection.CursorKey)

                    Dim colsInView As Integer = Math.Max(1, CInt(Math.Floor(900.0 / 120.0)))
                    Dim rowsInView As Integer = Math.Max(1, CInt(Math.Ceiling(400.0 / 136.0)))
                    Dim maxRealized As Integer = colsInView * (rowsInView + 3)
                    Dim realized As Integer = list.RealizedRowCount()
                    Assert.True(realized > 0 AndAlso realized <= maxRealized,
                                $"Tiles realized={realized} exceeded cap {maxRealized}")
                    SyncLock imageRequested
                        Assert.True(imageRequested.Count > 0 AndAlso imageRequested.Count <= maxRealized + 10,
                                    $"ImageAsync called for {imageRequested.Count} rows (expected viewport subset)")
                    End SyncLock

                    list.CyclePresentation() ' -> Details
                    ListTestHost.Pump(win.Dispatcher)
                    Assert.Equal(ListPresentation.Details, list.ProbePresentation)
                    Assert.Equal({"op00002", "op00004"}, list.Selection.Keys)
                Finally
                    win.Close()
                End Try
            End Sub)
    End Sub

End Class
