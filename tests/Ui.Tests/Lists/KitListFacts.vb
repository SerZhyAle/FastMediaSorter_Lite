Option Strict On

Imports System.Reflection
Imports System.Threading.Tasks
Imports System.Windows
Imports System.Windows.Automation.Peers
Imports System.Windows.Automation.Provider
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

    <Fact>
    Public Sub ColumnTrim_Middle_TrimMiddleToWidth_keeps_full_path_that_fits_and_trims_when_wider()
        Dim typeface As New System.Windows.Media.Typeface(
            SystemFonts.MessageFontFamily,
            FontStyles.Normal,
            FontWeights.Normal,
            FontStretches.Normal)
        Const fontSize As Double = 12.0
        Dim culture As System.Globalization.CultureInfo = System.Globalization.CultureInfo.InvariantCulture
        Dim path As String = "C:\Users\alice\Pictures\2026\Summer\Vacation\Photos\Inbox\file.jpg"

        Dim measure As Func(Of String, Double, Double) =
            Function(text As String, ppd As Double) As Double
                Dim ft As New System.Windows.Media.FormattedText(
                    text, culture, FlowDirection.LeftToRight, typeface, fontSize,
                    System.Windows.Media.Brushes.Transparent,
                    DirectCast(Nothing, System.Windows.Media.NumberSubstitution),
                    System.Windows.Media.TextFormattingMode.Display, ppd)
                Return ft.WidthIncludingTrailingWhitespace
            End Function

        Dim exactWidth As Double = measure(path, 1.0)
        ' Ensure the case genuinely exposes the old width / 7.0 early-trim bug:
        ' the path has more characters than Floor((exactWidth + 4) / 7.0) yet fits in pixels.
        Assert.True(path.Length > CInt(Math.Floor((exactWidth + 4.0) / 7.0)),
                    $"Expected path length ({path.Length}) to exceed old width/7 heuristic for width {exactWidth + 4.0:0.0}.")

        Dim untouched As String = KitRowPresenter.TrimMiddleToWidth(
            path, exactWidth + 4.0, typeface, fontSize, 1.0,
            FlowDirection.LeftToRight, System.Windows.Media.TextFormattingMode.Display, culture)
        Assert.Equal(path, untouched)

        Dim tightWidth As Double = exactWidth * 0.65
        Dim trimmed As String = KitRowPresenter.TrimMiddleToWidth(
            path, tightWidth, typeface, fontSize, 1.0,
            FlowDirection.LeftToRight, System.Windows.Media.TextFormattingMode.Display, culture)
        Assert.NotEqual(path, trimmed)
        Assert.Contains("..", trimmed)
        Assert.True(measure(trimmed, 1.0) <= tightWidth + 0.5,
                    $"Expected trimmed text '{trimmed}' to fit within {tightWidth:0.0}, measured {measure(trimmed, 1.0):0.0}.")

        ' High DPI (150%): keeps full path when available width fits measured width at 1.5 pixelsPerDip
        Dim exactWidthHiDpi As Double = measure(path, 1.5)
        Dim untouchedHiDpi As String = KitRowPresenter.TrimMiddleToWidth(
            path, exactWidthHiDpi + 4.0, typeface, fontSize, 1.5,
            FlowDirection.LeftToRight, System.Windows.Media.TextFormattingMode.Display, culture)
        Assert.Equal(path, untouchedHiDpi)
    End Sub

    <Theory>
    <InlineData("http://127.0.0.1:19999/unreachable-catalog.mp3", 40, "http://127.0.0.1:19999/unreach..alog.mp3")>
    <InlineData("https://example.org/music/2026/summer/track.mp3", 34, "https://example.org/../track.mp3")>
    <InlineData("https://example.org/a/b/play?next=/x/y/z", 36, "https://example.org/../play?../x/y/z")>
    <InlineData("http://127.0.0.1:19999/unreachable-catalog.mp3", 20, "http://127.0.0.1:1..")>
    Public Sub TrimMiddleText_keeps_url_scheme_and_host(url As String, maxChars As Integer, expected As String)
        Assert.Equal(expected, KitRowPresenter.TrimMiddleText(url, maxChars))
    End Sub

    <Fact>
    Public Sub ColumnTrim_Middle_column_shows_full_path_when_roomy_and_preserves_tooltip()
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost()
                Dim fullPath As String = "C:\Media\Photos\2026\Summer\Raw -> D:\Archive\Photos\2026\Raw"
                Dim items As IReadOnlyList(Of String) = New String() {fullPath}
                Dim spec As New ListSpec(Of String)(
                    "middle-trim-roomy",
                    Function(s) s,
                    Function(ct) Task.FromResult(items)) With {
                    .Columns = New ListColumn(Of String)() {
                        New ListColumn(Of String)("where", "Path", Function(s) s) With {
                            .Required = True,
                            .Weight = 1,
                            .MinWidth = 360,
                            .Trim = ColumnTrim.Middle,
                            .LtrValue = True
                        }
                    }
                }
                Dim list As New KitList(spec, New FixtureSession(), Nothing, host)
                Dim win = ListTestHost.Show(list, 640, 240)
                Try
                    ListTestHost.WaitFor(list.RefreshAsync(), win.Dispatcher)
                    ListTestHost.Pump(win.Dispatcher)
                    win.UpdateLayout()

                    Dim presenters = ProbeStage.FindAllVisuals(Of KitRowPresenter)(list)
                    Assert.NotEmpty(presenters)
                    Dim pathBlock = ProbeStage.FindAllVisuals(Of TextBlock)(presenters(0)).
                        Single(Function(tb) Not String.IsNullOrEmpty(tb.Text))
                    Assert.Equal(fullPath, pathBlock.Text)
                    Dim cellContainer = ProbeStage.FindAllVisuals(Of Grid)(presenters(0)).
                        FirstOrDefault(Function(g) TypeOf g.ToolTip Is String)
                    Assert.NotNull(cellContainer)
                    Assert.Equal(fullPath, CStr(cellContainer.ToolTip))
                Finally
                    win.Close()
                End Try
            End Sub)
    End Sub

    <Fact>
    Public Sub KitListBox_DismissOpenToolTipsFor_closes_open_tooltip_targeting_list_descendant()
        Sta.Run(
            Sub()
                Dim listBox As New KitListBox()
                Dim item As New KitListBoxItem()
                listBox.Items.Add(item)
                Dim win As New Window With {.Width = 320, .Height = 200, .Content = listBox, .ShowInTaskbar = False}
                win.Show()
                Try
                    win.UpdateLayout()
                    Dim tip As New ToolTip With {.Content = "Manual", .PlacementTarget = item, .IsOpen = True}
                    ListTestHost.Pump(win.Dispatcher)
                    Assert.True(tip.IsOpen)

                    KitListBox.DismissOpenToolTipsFor(listBox)
                    ListTestHost.Pump(win.Dispatcher)
                    Assert.False(tip.IsOpen)
                Finally
                    win.Close()
                End Try
            End Sub)
    End Sub

    Private NotInheritable Class MixedSecondaryRow
        Friend Id As String
        Friend Title As String
        Friend SubText As String
    End Class

    <Fact>
    Public Sub Details_mixed_secondary_rows_size_each_container_to_its_actual_lines()
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost()
                Dim baseH As Double = host.Metrics().RowHeight
                Dim data As New List(Of MixedSecondaryRow) From {
                    New MixedSecondaryRow With {.Id = "r1", .Title = "Single null", .SubText = Nothing},
                    New MixedSecondaryRow With {.Id = "r2", .Title = "Single empty", .SubText = ""},
                    New MixedSecondaryRow With {.Id = "r3", .Title = "Two lines", .SubText = "Secondary text"},
                    New MixedSecondaryRow With {.Id = "r4", .Title = "", .SubText = "Only secondary"}
                }
                Dim spec As New ListSpec(Of MixedSecondaryRow)(
                    "mixed-secondary-rows",
                    Function(r) r.Id,
                    Function(ct) Task.FromResult(Of IReadOnlyList(Of MixedSecondaryRow))(data.ToArray())) With {
                    .Filter = False,
                    .DefaultSort = Nothing,
                    .Columns = New ListColumn(Of MixedSecondaryRow)() {
                        New ListColumn(Of MixedSecondaryRow)("id", "ID", Function(r) r.Id) With {
                            .Required = True,
                            .MinWidth = 60,
                            .Weight = 0
                        },
                        New ListColumn(Of MixedSecondaryRow)("title", "Title", Function(r) r.Title) With {
                            .MinWidth = 200,
                            .Weight = 1,
                            .Secondary = Function(r) r.SubText
                        }
                    }
                }
                Dim list As New KitList(spec, New FixtureSession(), Nothing, host) With {
                    .MaxRows = 4,
                    .VerticalAlignment = VerticalAlignment.Top
                }
                Dim win = ListTestHost.Show(list, 640, 400)
                Try
                    ListTestHost.WaitFor(list.RefreshAsync(), win.Dispatcher)
                    ListTestHost.Pump(win.Dispatcher)
                    win.UpdateLayout()

                    Dim inner = list.GetInnerControlForInternalUse()
                    Dim expectedHeights As Double() = {baseH, baseH, baseH * 2.0, baseH}
                    Dim expectedSingle As Boolean() = {True, True, False, True}
                    For i As Integer = 0 To expectedHeights.Length - 1
                        Dim item = TryCast(inner.ItemContainerGenerator.ContainerFromIndex(i), KitListBoxItem)
                        Assert.NotNull(item)
                        Assert.True(Math.Abs(item.ActualHeight - expectedHeights(i)) <= 0.5,
                                    $"Row {i} ActualHeight={item.ActualHeight}, expected={expectedHeights(i)}")
                        Assert.True(Math.Abs(list.RowHeightFor(list.Core.Rows(i)) - expectedHeights(i)) <= 0.5)
                        If expectedSingle(i) Then
                            Assert.Equal("RowHeight", ProbeHint.GetSizeToken(item))
                        Else
                            Assert.True(String.IsNullOrEmpty(ProbeHint.GetSizeToken(item)))
                        End If
                    Next

                    Dim expectedListH As Double = list.ProbeHeaderHeight + (5.0 * baseH) + (2.0 * host.Metrics().Border)
                    Assert.True(Math.Abs(list.ActualHeight - expectedListH) <= 2.0,
                                $"List ActualHeight={list.ActualHeight}, expected={expectedListH} (not 8*baseH)")

                    ' Hiding the secondary column collapses r3 back to single-line height; showing restores two lines.
                    list.SetColumnVisible("title", False)
                    ListTestHost.Pump(win.Dispatcher)
                    win.UpdateLayout()
                    Dim r3Hidden = TryCast(inner.ItemContainerGenerator.ContainerFromIndex(2), KitListBoxItem)
                    Assert.NotNull(r3Hidden)
                    Assert.True(Math.Abs(r3Hidden.ActualHeight - baseH) <= 0.5,
                                $"Row 2 with hidden secondary column ActualHeight={r3Hidden.ActualHeight}, expected={baseH}")

                    list.SetColumnVisible("title", True)
                    ListTestHost.Pump(win.Dispatcher)
                    win.UpdateLayout()
                    Dim r3Shown = TryCast(inner.ItemContainerGenerator.ContainerFromIndex(2), KitListBoxItem)
                    Assert.NotNull(r3Shown)
                    Assert.True(Math.Abs(r3Shown.ActualHeight - (baseH * 2.0)) <= 0.5,
                                $"Row 2 with restored secondary column ActualHeight={r3Shown.ActualHeight}, expected={baseH * 2.0}")
                Finally
                    win.Close()
                End Try
            End Sub)
    End Sub

    <Fact>
    Public Sub Details_mixed_secondary_rows_update_height_on_refresh_and_keep_compact_uniform()
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost()
                Dim baseH As Double = host.Metrics().RowHeight
                Dim data As New List(Of MixedSecondaryRow) From {
                    New MixedSecondaryRow With {.Id = "r1", .Title = "First", .SubText = Nothing},
                    New MixedSecondaryRow With {.Id = "r2", .Title = "Second", .SubText = "Sub"}
                }
                Dim spec As New ListSpec(Of MixedSecondaryRow)(
                    "mixed-secondary-refresh",
                    Function(r) r.Id,
                    Function(ct) Task.FromResult(Of IReadOnlyList(Of MixedSecondaryRow))(data.ToArray())) With {
                    .Filter = False,
                    .DefaultSort = Nothing,
                    .Presentations = ListPresentation.Details Or ListPresentation.Compact,
                    .Columns = New ListColumn(Of MixedSecondaryRow)() {
                        New ListColumn(Of MixedSecondaryRow)("title", "Title", Function(r) r.Title) With {
                            .Required = True,
                            .MinWidth = 200,
                            .Weight = 1,
                            .Secondary = Function(r) r.SubText
                        }
                    }
                }
                Dim list As New KitList(spec, New FixtureSession(), Nothing, host)
                Dim win = ListTestHost.Show(list, 640, 300)
                Try
                    ListTestHost.WaitFor(list.RefreshAsync(), win.Dispatcher)
                    ListTestHost.Pump(win.Dispatcher)
                    win.UpdateLayout()

                    Dim inner = list.GetInnerControlForInternalUse()
                    Assert.True(Math.Abs(DirectCast(inner.ItemContainerGenerator.ContainerFromIndex(0), KitListBoxItem).ActualHeight - baseH) <= 0.5)
                    Assert.True(Math.Abs(DirectCast(inner.ItemContainerGenerator.ContainerFromIndex(1), KitListBoxItem).ActualHeight - (baseH * 2.0)) <= 0.5)

                    ' Swap which row carries secondary text and refresh in place.
                    data(0).SubText = "Added secondary"
                    data(1).SubText = Nothing
                    ListTestHost.WaitFor(list.RefreshAsync(), win.Dispatcher)
                    ListTestHost.Pump(win.Dispatcher)
                    win.UpdateLayout()

                    Assert.True(Math.Abs(DirectCast(inner.ItemContainerGenerator.ContainerFromIndex(0), KitListBoxItem).ActualHeight - (baseH * 2.0)) <= 0.5)
                    Assert.True(Math.Abs(DirectCast(inner.ItemContainerGenerator.ContainerFromIndex(1), KitListBoxItem).ActualHeight - baseH) <= 0.5)

                    ' Compact presentation uses uniform KitTilePanel cell height = EffectiveRowHeight().
                    list.StateStore.SetPresentation(ListPresentation.Compact)
                    ListTestHost.Pump(win.Dispatcher)
                    win.UpdateLayout()

                    Dim uniformH As Double = list.EffectiveRowHeight()
                    Assert.True(Math.Abs(uniformH - (baseH * 2.0)) <= 0.5)
                    Assert.True(Math.Abs(DirectCast(inner.ItemContainerGenerator.ContainerFromIndex(0), KitListBoxItem).ActualHeight - uniformH) <= 0.5)
                    Assert.True(Math.Abs(DirectCast(inner.ItemContainerGenerator.ContainerFromIndex(1), KitListBoxItem).ActualHeight - uniformH) <= 0.5)
                Finally
                    win.Close()
                End Try
            End Sub)
    End Sub

    Private Shared Sub InvokeCheckBoxClick(cb As CheckBox)
        Dim onClick = GetType(CheckBox).GetMethod("OnClick", BindingFlags.Instance Or BindingFlags.NonPublic)
        Assert.NotNull(onClick)
        onClick.Invoke(cb, Nothing)
    End Sub

    Private Shared Function FindRowCheckBox(list As KitList, key As String) As CheckBox
        Dim inner = list.GetInnerControlForInternalUse()
        For i As Integer = 0 To list.Core.Rows.Count - 1
            If Not String.Equals(list.Core.Rows(i).Key, key, StringComparison.Ordinal) Then Continue For
            Dim item = TryCast(inner.ItemContainerGenerator.ContainerFromIndex(i), KitListBoxItem)
            Assert.NotNull(item)
            Dim presenter = ProbeStage.FindAllVisuals(Of KitRowPresenter)(item).Single()
            Return ProbeStage.FindAllVisuals(Of CheckBox)(presenter).Single()
        Next
        Throw New InvalidOperationException("Row check box not found for key: " & key)
    End Function

    <Fact>
    Public Sub Row_check_box_responds_to_uia_toggle_and_click_once_and_ignores_fill_refresh()
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost()
                Dim data As New List(Of FixtureOperation) From {
                    New FixtureOperation With {.Id = "r1", .Name = "One", .Action = "A", .Source = "S1", .LastResult = "Ok", .Enabled = False},
                    New FixtureOperation With {.Id = "r2", .Name = "Two", .Action = "A", .Source = "S2", .LastResult = "Ok", .Enabled = True}
                }
                Dim calls As New List(Of String)()
                Dim spec = ListFixtures.Operations(data, New List(Of String)())
                spec.DefaultSort = Nothing
                spec.SetChecked = Sub(row, value)
                                      row.Enabled = value
                                      calls.Add(row.Id & "=" & value.ToString())
                                  End Sub
                Dim list As New KitList(spec, New FixtureSession(), Nothing, host)
                Dim win = ListTestHost.Show(list, 640, 300)
                Try
                    ListTestHost.WaitFor(list.RefreshAsync(), win.Dispatcher)
                    ListTestHost.Pump(win.Dispatcher)
                    win.UpdateLayout()
                    Assert.Empty(calls)

                    Dim cb = FindRowCheckBox(list, "r1")
                    Dim toggle = DirectCast(New CheckBoxAutomationPeer(cb).GetPattern(PatternInterface.Toggle), IToggleProvider)
                    Assert.NotNull(toggle)
                    toggle.Toggle()
                    ListTestHost.Pump(win.Dispatcher)
                    win.UpdateLayout()
                    Assert.Equal({"r1=True"}, calls)
                    Assert.True(data(0).Enabled)

                    ListTestHost.WaitFor(list.RefreshAsync(), win.Dispatcher)
                    ListTestHost.Pump(win.Dispatcher)
                    win.UpdateLayout()
                    Assert.Equal({"r1=True"}, calls)

                    cb = FindRowCheckBox(list, "r1")
                    InvokeCheckBoxClick(cb)
                    ListTestHost.Pump(win.Dispatcher)
                    win.UpdateLayout()
                    Assert.Equal({"r1=True", "r1=False"}, calls)
                    Assert.False(data(0).Enabled)
                Finally
                    win.Close()
                End Try
            End Sub)
    End Sub

    <Fact>
    Public Sub Group_check_box_responds_to_uia_toggle_and_click_once_in_all_three_states()
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost()
                Dim data As New List(Of FixtureOperation) From {
                    New FixtureOperation With {.Id = "o1", .Name = "Off 1", .Action = "off", .Source = "S", .LastResult = "Ok", .Enabled = False},
                    New FixtureOperation With {.Id = "o2", .Name = "Off 2", .Action = "off", .Source = "S", .LastResult = "Ok", .Enabled = False},
                    New FixtureOperation With {.Id = "n1", .Name = "On 1", .Action = "on", .Source = "S", .LastResult = "Ok", .Enabled = True},
                    New FixtureOperation With {.Id = "n2", .Name = "On 2", .Action = "on", .Source = "S", .LastResult = "Ok", .Enabled = True},
                    New FixtureOperation With {.Id = "m1", .Name = "Mix 1", .Action = "mix", .Source = "S", .LastResult = "Ok", .Enabled = True},
                    New FixtureOperation With {.Id = "m2", .Name = "Mix 2", .Action = "mix", .Source = "S", .LastResult = "Ok", .Enabled = False}
                }
                Dim calls As New List(Of String)()
                Dim spec = ListFixtures.Grouped(data, New List(Of String)())
                spec.DefaultSort = Nothing
                spec.SetChecked = Sub(row, value)
                                      row.Enabled = value
                                      calls.Add(row.Id & "=" & value.ToString())
                                  End Sub
                Dim list As New KitList(spec, New FixtureSession(), Nothing, host)
                Dim win = ListTestHost.Show(list, 640, 500)
                Try
                    ListTestHost.WaitFor(list.RefreshAsync(), win.Dispatcher)
                    ListTestHost.Pump(win.Dispatcher)
                    win.UpdateLayout()
                    Assert.Empty(calls)

                    ' Unchecked group -> True
                    Dim offToggle = DirectCast(New CheckBoxAutomationPeer(FindRowCheckBox(list, "group:off")).GetPattern(PatternInterface.Toggle), IToggleProvider)
                    Assert.NotNull(offToggle)
                    offToggle.Toggle()
                    ListTestHost.Pump(win.Dispatcher)
                    win.UpdateLayout()
                    Assert.Equal({"o1=True", "o2=True"}, calls)

                    ' Checked group (True -> Indeterminate in WPF) -> False
                    calls.Clear()
                    Dim onToggle = DirectCast(New CheckBoxAutomationPeer(FindRowCheckBox(list, "group:on")).GetPattern(PatternInterface.Toggle), IToggleProvider)
                    Assert.NotNull(onToggle)
                    onToggle.Toggle()
                    ListTestHost.Pump(win.Dispatcher)
                    win.UpdateLayout()
                    Assert.Equal({"n1=False", "n2=False"}, calls)

                    ' Mixed group (Indeterminate -> Unchecked in WPF) -> True
                    calls.Clear()
                    Dim mixToggle = DirectCast(New CheckBoxAutomationPeer(FindRowCheckBox(list, "group:mix")).GetPattern(PatternInterface.Toggle), IToggleProvider)
                    Assert.NotNull(mixToggle)
                    mixToggle.Toggle()
                    ListTestHost.Pump(win.Dispatcher)
                    win.UpdateLayout()
                    Assert.Equal({"m1=True", "m2=True"}, calls)

                    ' Refresh triggers zero calls
                    calls.Clear()
                    ListTestHost.WaitFor(list.RefreshAsync(), win.Dispatcher)
                    ListTestHost.Pump(win.Dispatcher)
                    win.UpdateLayout()
                    Assert.Empty(calls)

                    ' Mouse click calls SetChecked once per row, not twice
                    InvokeCheckBoxClick(FindRowCheckBox(list, "group:on"))
                    ListTestHost.Pump(win.Dispatcher)
                    win.UpdateLayout()
                    Assert.Equal({"n1=True", "n2=True"}, calls)
                Finally
                    win.Close()
                End Try
            End Sub)
    End Sub

End Class
