Option Strict On

Imports System.Reflection
Imports System.Threading.Tasks
Imports System.Windows
Imports System.Windows.Controls
Imports System.Windows.Input
Imports Sza.UiKit.Controls
Imports Sza.UiKit.Host
Imports Sza.UiKit.Lists
Imports Sza.UiKit.Model
Imports Sza.UiKit.Probe
Imports Xunit

<Trait("Kind", "UiKit")>
<Collection("UiSerial")>
Public NotInheritable Class KitListFacts

    <Fact>
    Public Sub K3_KitList_exposes_no_member_of_type_ListBox()
        Dim t As Type = GetType(KitList)
        Dim flags As BindingFlags = BindingFlags.Public Or BindingFlags.Instance Or BindingFlags.Static
        For Each p As PropertyInfo In t.GetProperties(flags)
            Assert.False(GetType(ListBox).IsAssignableFrom(p.PropertyType), "Exposed ListBox property: " & p.Name)
        Next
        For Each m As MethodInfo In t.GetMethods(flags)
            Assert.False(GetType(ListBox).IsAssignableFrom(m.ReturnType), "Exposed ListBox return: " & m.Name)
        Next
        For Each f As FieldInfo In t.GetFields(flags)
            Assert.False(GetType(ListBox).IsAssignableFrom(f.FieldType), "Exposed ListBox field: " & f.Name)
        Next
    End Sub

    <Fact>
    Public Sub K7_Ten_thousand_rows_realize_only_viewport_containers()
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost()
                Dim data = ListFixtures.Rows(10000)
                Dim ran As New List(Of String)()
                Dim session As New FixtureSession()
                Dim spec = ListFixtures.Operations(data, ran)
                Dim list As New KitList(spec, session, Nothing, host)
                Dim win = ListTestHost.Show(list, 900, 400)
                Try
                    ListTestHost.WaitFor(list.RefreshAsync(), win.Dispatcher)
                    win.UpdateLayout()

                    Assert.Equal(10000, list.Core.Rows.Count)
                    Dim maxExpected As Integer = CInt(Math.Ceiling(3.0 * (400.0 / list.EffectiveRowHeight()))) + 2
                    Dim realized As Integer = list.RealizedRowCount()
                    Assert.True(realized > 0 AndAlso realized <= maxExpected,
                                $"Realized={realized} exceeded cap {maxExpected}")
                Finally
                    win.Close()
                End Try
            End Sub)
    End Sub

    <Fact>
    Public Sub K3_Refresh_keeps_selection_and_scroll_anchor_within_one_pixel()
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost()
                Dim data = ListFixtures.Rows(10000)
                Dim ran As New List(Of String)()
                Dim session As New FixtureSession()
                Dim spec = ListFixtures.Operations(data, ran)
                spec.DefaultSort = Nothing
                Dim list As New KitList(spec, session, Nothing, host)
                Dim win = ListTestHost.Show(list, 900, 400)
                Try
                    ListTestHost.WaitFor(list.RefreshAsync(), win.Dispatcher)
                    list.ScrollTo("op05000")
                    list.Selection.[Select]({"op05000"})
                    ListTestHost.Pump(win.Dispatcher)
                    Dim beforeTop As Double = list.RowTopOffsetInViewport("op05000")

                    data.RemoveAll(Function(r) r.Id = "op04990")
                    ListTestHost.WaitFor(list.RefreshAsync(), win.Dispatcher)
                    Dim afterTop As Double = list.RowTopOffsetInViewport("op05000")

                    Assert.Equal({"op05000"}, list.Selection.Keys)
                    Assert.True(Math.Abs(afterTop - beforeTop) <= 1.0,
                                $"Row top shifted from {beforeTop} to {afterTop}")
                Finally
                    win.Close()
                End Try
            End Sub)
    End Sub

    <Fact>
    Public Sub K3_Removing_selected_row_moves_cursor_to_same_index_and_raises_CursorChanged_once()
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost()
                Dim data = ListFixtures.Rows(10)
                Dim ran As New List(Of String)()
                Dim session As New FixtureSession()
                Dim spec = ListFixtures.Operations(data, ran)
                spec.DefaultSort = Nothing
                Dim list As New KitList(spec, session, Nothing, host)
                Dim win = ListTestHost.Show(list, 900, 400)
                Try
                    ListTestHost.WaitFor(list.RefreshAsync(), win.Dispatcher)
                    list.Selection.[Select]({"op00003"})

                    Dim cursorChanges As Integer = 0
                    AddHandler list.CursorChanged, Sub(s, e) cursorChanges += 1

                    data.RemoveAll(Function(r) r.Id = "op00003")
                    ListTestHost.WaitFor(list.RefreshAsync(), win.Dispatcher)

                    Assert.Equal("op00004", list.Selection.CursorKey)
                    Assert.Equal(1, cursorChanges)
                Finally
                    win.Close()
                End Try
            End Sub)
    End Sub

    <Fact>
    Public Sub K3_Selection_keys_are_in_list_order_and_keys_run_commands()
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost()
                Dim data = ListFixtures.Rows(10)
                Dim ran As New List(Of String)()
                Dim session As New FixtureSession()
                Dim spec = ListFixtures.Operations(data, ran)
                spec.DefaultSort = Nothing
                Dim list As New KitList(spec, session, Nothing, host)
                Dim win = ListTestHost.Show(list, 900, 400)
                Try
                    ListTestHost.WaitFor(list.RefreshAsync(), win.Dispatcher)
                    list.Selection.[Select]({"op00007", "op00002", "op00005"})
                    Assert.Equal({"op00002", "op00005", "op00007"}, list.Selection.Keys)

                    list.Selection.[Select]({"op00002"})
                    list.TriggerKeyForTest(Key.Enter)
                    Assert.Contains("edit:op00002", ran)

                    session.QueueOutcome("cancel")
                    list.TriggerKeyForTest(Key.Delete)
                    Assert.Contains(session.Dialogs, Function(d) d.Id = "fixture-delete")
                Finally
                    win.Close()
                End Try
            End Sub)
    End Sub

    <Theory>
    <InlineData(600)>
    <InlineData(900)>
    <InlineData(1400)>
    Public Sub K3_Column_widths_equal_viewport_with_no_horizontal_scrollbar(width As Double)
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost()
                Dim data = ListFixtures.Rows(20)
                Dim ran As New List(Of String)()
                Dim session As New FixtureSession()
                Dim spec = ListFixtures.Operations(data, ran)
                Dim list As New KitList(spec, session, Nothing, host)
                Dim win = ListTestHost.Show(list, width, 400)
                Try
                    ListTestHost.WaitFor(list.RefreshAsync(), win.Dispatcher)
                    win.UpdateLayout()

                    Dim vp As Double = list.EffectiveViewportWidth()
                    Dim checkW As Double = If(list.Source.HasCheckColumn, host.Metrics().StateColumnWidth, 0.0)
                    Dim sumCols As Double = list.ColumnWidths.Where(Function(c) Not c.Left).Sum(Function(c) c.Width)
                    Assert.True(Math.Abs((sumCols + checkW) - vp) <= 1.5,
                                $"Width={width}: sumCols({sumCols}) + check({checkW}) <> vp({vp})")
                    Assert.False(list.HasVisibleHorizontalScrollBar())
                Finally
                    win.Close()
                End Try
            End Sub)
    End Sub

    <Fact>
    Public Sub K3_MaxRows_fits_row_count_without_blank_tail()
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost()
                Dim data = ListFixtures.Rows(3)
                Dim ran As New List(Of String)()
                Dim session As New FixtureSession()
                Dim spec = ListFixtures.Operations(data, ran)
                spec.Filter = False
                Dim list As New KitList(spec, session, Nothing, host) With {
                    .MaxRows = 5,
                    .VerticalAlignment = VerticalAlignment.Top
                }
                Dim win = ListTestHost.Show(list, 800, 600)
                Try
                    ListTestHost.WaitFor(list.RefreshAsync(), win.Dispatcher)
                    win.UpdateLayout()

                    Dim expected As Double = list.ProbeHeaderHeight + (3 * list.EffectiveRowHeight()) + (2.0 * host.Metrics().Border)
                    Assert.True(Math.Abs(list.ActualHeight - expected) <= 2.0,
                                $"ActualHeight={list.ActualHeight}, expected={expected}")
                Finally
                    win.Close()
                End Try
            End Sub)
    End Sub

    <Fact>
    Public Sub K3_RowAlternate_role_exists_and_keeps_readable_contrast_in_all_themes()
        For Each dark As Boolean In {True, False}
            Dim base = If(dark, HostTypeFacts.DarkBaseColors(), HostTypeFacts.LightBaseColors())
            Dim pal As New KitPalette(dark, False, base)
            Dim alt = pal.ColorOf("RowAlternate")
            Assert.NotEqual(pal.ColorOf("SurfaceRaised"), alt)
            Assert.NotEqual(pal.ColorOf("ControlHover"), alt)
            Assert.NotEqual(pal.ColorOf("SurfaceSelected"), alt)
            Assert.NotEqual(pal.ColorOf("SelectionFill"), alt)
            Assert.True(KitPalette.Contrast(pal.ColorOf("TextPrimary"), alt) >= 4.5)
            Assert.True(KitPalette.Contrast(pal.ColorOf("TextMuted"), alt) >= 4.5)
        Next
    End Sub

    <Fact>
    Public Sub Rtl_list_ltr_start_column_aligns_text_to_visual_right_under_header()
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost()
                host.IsRightToLeft = True
                Dim items As IReadOnlyList(Of String) = New String() {"I:\MOV", "sftp://fms@192.168.1.10:2222/Photos"}
                Dim spec As New ListSpec(Of String)(
                    "rtl-ltr-col",
                    Function(s) s,
                    Function(ct) Task.FromResult(items)) With {
                    .Columns = New ListColumn(Of String)() {
                        New ListColumn(Of String)("path", "Folder", Function(s) s) With {
                            .Required = True,
                            .Weight = 1,
                            .MinWidth = 240,
                            .LtrValue = True
                        }
                    }
                }
                Dim list As New KitList(spec, New FixtureSession(), Nothing, host)
                Assert.Equal(FlowDirection.RightToLeft, list.FlowDirection)
                Dim win = ListTestHost.Show(list, 600, 260)
                Try
                    win.FlowDirection = FlowDirection.RightToLeft
                    ListTestHost.WaitFor(list.RefreshAsync(), win.Dispatcher)
                    ListTestHost.Pump(win.Dispatcher)
                    win.UpdateLayout()

                    Dim presenters = ProbeStage.FindAllVisuals(Of KitRowPresenter)(list)
                    Assert.NotEmpty(presenters)
                    Dim pathBlock = ProbeStage.FindAllVisuals(Of TextBlock)(presenters(0)).
                        Single(Function(tb) String.Equals(tb.Text, "I:\MOV", StringComparison.Ordinal))
                    Assert.Equal(FlowDirection.LeftToRight, pathBlock.FlowDirection)
                    Assert.Equal(TextAlignment.Right, pathBlock.TextAlignment)
                Finally
                    win.Close()
                End Try
            End Sub)
    End Sub

End Class
