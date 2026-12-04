Option Strict On

Imports Sza.UiKit.Controls
Imports Sza.UiKit.Model
Imports Xunit

<Trait("Kind", "UiKit")>
<Collection("UiSerial")>
Public NotInheritable Class UserColumnsFacts

    <Fact>
    Public Sub User_columns_resize_stores_units_autofit_wide_scrollbar_and_reset_clears()
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost(dark:=True, factor:=1.0)
                Dim data = ListFixtures.Rows(15)
                Dim spec = ListFixtures.Operations(data, New List(Of String)())
                spec.Sizing = ColumnSizing.User
                Dim list As New KitList(spec, New FixtureSession(), "user-cols", host)
                Dim win = ListTestHost.Show(list, 800, 400)
                Try
                    ListTestHost.WaitFor(list.RefreshAsync(), win.Dispatcher)
                    win.UpdateLayout()

                    ' With no stored widths, sum equals viewport
                    Dim vp As Double = list.EffectiveViewportWidth()
                    Dim checkW As Double = host.Metrics().StateColumnWidth
                    Dim initialSum As Double = list.ColumnWidths.Where(Function(c) Not c.Left).Sum(Function(c) c.Width)
                    Assert.True(Math.Abs((initialSum + checkW) - vp) <= 2.0)

                    ' Drag divider by +40 px stores width in units
                    Dim beforeName As Double = list.ColumnWidths(0).Width
                    list.HeaderDragController.ResizeByPixels("name", 40.0)
                    ListTestHost.Pump(win.Dispatcher)
                    Assert.NotNull(list.StateStore.State.Widths)
                    Assert.True(Math.Abs(list.StateStore.State.Widths("name") - (beforeName + 40.0)) <= 1.5)

                    ' Double click fits content in view
                    list.HeaderDragController.AutoFitColumn("name")
                    ListTestHost.Pump(win.Dispatcher)
                    Assert.True(list.StateStore.State.Widths("name") >= 140.0)

                    ' Wide 2x widths enable horizontal scrollbar
                    list.ApplyProbeState("columns:wide")
                    ListTestHost.Pump(win.Dispatcher)
                    win.UpdateLayout()
                    Assert.True(list.HasVisibleHorizontalScrollBar())

                    ' Reorder and Reset clears Order and Widths
                    list.HeaderDragController.ReorderColumn("source", 0)
                    Assert.NotNull(list.StateStore.State.Order)
                    list.StateStore.Reset()
                    ListTestHost.Pump(win.Dispatcher)
                    Assert.Null(list.StateStore.State.Order)
                    Assert.Null(list.StateStore.State.Widths)
                Finally
                    win.Close()
                End Try
            End Sub)
    End Sub

End Class
