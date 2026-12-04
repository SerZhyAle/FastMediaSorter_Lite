Option Strict On

Imports System.Windows
Imports System.Windows.Automation
Imports System.Windows.Controls
Imports System.Windows.Media
Imports Sza.UiKit.Controls
Imports Sza.UiKit.Lists
Imports Xunit

<Trait("Kind", "UiKit")>
<Collection("UiSerial")>
Public NotInheritable Class ListHeaderFacts

    <Fact>
    Public Sub Two_clicks_on_name_header_sort_descending_and_keep_selection()
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost()
                Dim data = ListFixtures.Rows(10)
                Dim ran As New List(Of String)()
                Dim session As New FixtureSession()
                Dim spec = ListFixtures.Operations(data, ran)
                spec.DefaultSort = Nothing
                Dim list As New KitList(spec, session, "hdr-ctx", host)
                Dim win = ListTestHost.Show(list, 900, 400)
                Try
                    ListTestHost.WaitFor(list.RefreshAsync(), win.Dispatcher)
                    list.Selection.[Select]({"op00004"})

                    list.Header.ClickHeaderForTest("name")
                    ListTestHost.Pump(win.Dispatcher)
                    Assert.False(list.StateStore.State.SortDescending)
                    Assert.Equal("ascending", AutomationProperties.GetItemStatus(list.Header.FindHeaderButton("name")))

                    list.Header.ClickHeaderForTest("name")
                    ListTestHost.Pump(win.Dispatcher)
                    Assert.True(list.StateStore.State.SortDescending)
                    Assert.Equal("descending", AutomationProperties.GetItemStatus(list.Header.FindHeaderButton("name")))
                    Assert.Equal({"op00004"}, list.Selection.Keys)
                    Assert.True(String.Compare(list.Core.Rows(0).Cell("name").Text,
                                               list.Core.Rows(list.Core.Rows.Count - 1).Cell("name").Text,
                                               StringComparison.CurrentCultureIgnoreCase) >= 0)
                Finally
                    win.Close()
                End Try
            End Sub)
    End Sub

    <Fact>
    Public Sub Chooser_items_match_columns_and_hiding_column_redistributes_to_viewport()
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost()
                Dim data = ListFixtures.Rows(10)
                Dim ran As New List(Of String)()
                Dim session As New FixtureSession()
                Dim spec = ListFixtures.Operations(data, ran)
                Dim list As New KitList(spec, session, Nothing, host)
                Dim win = ListTestHost.Show(list, 900, 400)
                Try
                    ListTestHost.WaitFor(list.RefreshAsync(), win.Dispatcher)

                    Dim items = ColumnChooser.Items(list.Source, list.StateStore, host.Strings)
                    Assert.Equal(7, items.Count) ' 5 columns + separator + Reset
                    Dim first = Assert.IsType(Of MenuItem)(items(0))
                    Assert.True(first.IsChecked)
                    Assert.False(first.IsEnabled)
                    Assert.IsType(Of Separator)(items(5))
                    Dim resetItem = Assert.IsType(Of MenuItem)(items(6))
                    Assert.Equal(host.Strings.Reset, CStr(resetItem.Header))

                    list.StateStore.SetVisible("source", False)
                    ListTestHost.Pump(win.Dispatcher)
                    win.UpdateLayout()

                    Assert.DoesNotContain(list.VisibleColumns, Function(c) c.Id = "source")
                    Dim vp As Double = list.EffectiveViewportWidth()
                    Dim checkW As Double = host.Metrics().StateColumnWidth
                    Dim sumCols As Double = list.ColumnWidths.Where(Function(c) Not c.Left).Sum(Function(c) c.Width)
                    Assert.True(Math.Abs((sumCols + checkW) - vp) <= 1.5,
                                $"sumCols({sumCols}) + check({checkW}) <> vp({vp})")
                Finally
                    win.Close()
                End Try
            End Sub)
    End Sub

    <Fact>
    Public Sub Column_chooser_marks_the_columns_that_are_on()
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost()
                Dim ran As New List(Of String)()
                Dim spec = ListFixtures.Operations(ListFixtures.Rows(3), ran)
                Dim list As New KitList(spec, New FixtureSession(), Nothing, host)
                Dim win = ListTestHost.Show(list, 900, 400)
                Try
                    ListTestHost.WaitFor(list.RefreshAsync(), win.Dispatcher)
                    list.StateStore.SetVisible("source", False)

                    Dim menu = ColumnChooser.BuildMenu(list.Source, list.StateStore, host.Strings, host)
                    Dim columns = menu.Items.OfType(Of MenuItem)().Where(Function(i) i.IsCheckable).ToList()
                    Assert.Equal(5, columns.Count)
                    For Each item In columns
                        Assert.Equal(If(item.IsChecked, Visibility.Visible, Visibility.Hidden), MarkOf(item).Visibility)
                    Next
                    Dim hidden = columns.Single(Function(i) AutomationProperties.GetAutomationId(i) = "col:source")
                    Assert.Equal(Visibility.Hidden, MarkOf(hidden).Visibility)
                    hidden.IsChecked = True
                    Assert.Equal(Visibility.Visible, MarkOf(hidden).Visibility)
                    Assert.Equal(Visibility.Visible, MarkOf(columns(0)).Visibility)
                Finally
                    win.Close()
                End Try
            End Sub)
    End Sub

    <Theory>
    <InlineData(False)>
    <InlineData(True)>
    Public Sub Column_chooser_aligns_checked_and_reset_items_on_one_caption_column(rtl As Boolean)
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost()
                host.IsRightToLeft = rtl
                Dim ran As New List(Of String)()
                Dim spec = ListFixtures.Operations(ListFixtures.Rows(3), ran)
                Dim list As New KitList(spec, New FixtureSession(), Nothing, host)
                Dim win = ListTestHost.Show(list, 900, 400)
                Try
                    ListTestHost.WaitFor(list.RefreshAsync(), win.Dispatcher)
                    list.StateStore.SetVisible("source", False)

                    Dim menu = ColumnChooser.BuildMenu(list.Source, list.StateStore, host.Strings, host)
                    menu.PlacementTarget = list
                    menu.Placement = Primitives.PlacementMode.Bottom
                    menu.IsOpen = True
                    Try
                        ListTestHost.Pump(win.Dispatcher)
                        menu.UpdateLayout()

                        Dim items = menu.Items.OfType(Of MenuItem)().ToList()
                        Assert.True(items.Count >= 2)
                        Dim starts = items.Select(Function(mi) CaptionStartX(mi, menu)).ToArray()
                        Dim expected As Double = starts(0)
                        Assert.True(expected > host.Metrics().Glyph, $"expected glyph gutter > {host.Metrics().Glyph}, got {expected}")
                        For Each x As Double In starts
                            Assert.True(Math.Abs(x - expected) <= 0.5, $"caption start {x} misaligned with {expected} (rtl={rtl})")
                        Next
                    Finally
                        menu.IsOpen = False
                    End Try
                Finally
                    win.Close()
                End Try
            End Sub)
    End Sub

    ''' <summary>The check mark that leads the caption in a chooser row.</summary>
    Private Shared Function MarkOf(item As MenuItem) As FrameworkElement
        Dim mark = Assert.IsAssignableFrom(Of FrameworkElement)(item.Icon)
        Assert.Equal("KitGlyph", mark.GetType().Name)
        Return mark
    End Function

    Private Shared Function CaptionStartX(item As MenuItem, menu As ContextMenu) As Double
        Dim access = Descendants(Of AccessText)(item).FirstOrDefault()
        Dim caption As FrameworkElement = If(DirectCast(access, FrameworkElement), Descendants(Of TextBlock)(item).First())
        Return caption.TransformToAncestor(menu).Transform(New Point(0, 0)).X
    End Function

    Private Shared Iterator Function Descendants(Of T As DependencyObject)(root As DependencyObject) As IEnumerable(Of T)
        For index As Integer = 0 To VisualTreeHelper.GetChildrenCount(root) - 1
            Dim child = VisualTreeHelper.GetChild(root, index)
            Dim match = TryCast(child, T)
            If match IsNot Nothing Then Yield match
            For Each nested As T In Descendants(Of T)(child)
                Yield nested
            Next
        Next
    End Function

End Class
