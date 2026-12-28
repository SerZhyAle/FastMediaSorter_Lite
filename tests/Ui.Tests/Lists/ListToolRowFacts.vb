Option Strict On

Imports System.Threading.Tasks
Imports System.Windows.Automation
Imports System.Windows.Automation.Peers
Imports System.Windows.Controls
Imports Sza.UiKit.Controls
Imports Sza.UiKit.Lists
Imports Xunit

<Trait("Kind", "UiKit")>
<Collection("UiSerial")>
Public NotInheritable Class ListToolRowFacts

    <Fact>
    Public Sub Filter_debounces_without_reload_escape_restores_and_nomatch_sets_state()
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost()
                Dim data = ListFixtures.Rows(30)
                Dim ran As New List(Of String)()
                Dim session As New FixtureSession()
                Dim spec = ListFixtures.Operations(data, ran)
                Dim list As New KitList(spec, session, Nothing, host)
                Dim win = ListTestHost.Show(list, 900, 400)
                Try
                    ListTestHost.WaitFor(list.RefreshAsync(), win.Dispatcher)
                    Assert.Equal(30, list.Core.LoadedCount)

                    list.ToolRow.SetFilterTextForTest("фото 12")
                    ListTestHost.WaitFor(Task.Delay(220), win.Dispatcher)

                    Assert.Equal(30, list.Core.LoadedCount)
                    Assert.True(list.Core.MatchedCount >= 1 AndAlso list.Core.MatchedCount < 30)
                    Assert.Contains(list.Core.Rows, Function(r) r.Key = "op00011")

                    list.ToolRow.SetFilterTextForTest("нет-такого-совпадения")
                    ListTestHost.WaitFor(Task.Delay(220), win.Dispatcher)
                    Assert.Equal(ListLoadState.NoMatch, list.Core.State)
                    Assert.Equal(0, list.Core.MatchedCount)

                    list.ToolRow.PressEscapeInFilterForTest()
                    ListTestHost.Pump(win.Dispatcher)
                    Assert.Equal(30, list.Core.MatchedCount)
                    Assert.Equal(ListLoadState.Ready, list.Core.State)
                Finally
                    win.Close()
                End Try
            End Sub)
    End Sub

    <Fact>
    Public Sub Facet_filters_rows_and_saves_choice_to_host()
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost()
                Dim data = ListFixtures.Rows(21)
                Dim ran As New List(Of String)()
                Dim session As New FixtureSession()
                Dim spec = ListFixtures.Grouped(data, ran)
                Dim list As New KitList(spec, session, "facet-ctx", host)
                Dim win = ListTestHost.Show(list, 900, 400)
                Try
                    ListTestHost.WaitFor(list.RefreshAsync(), win.Dispatcher)
                    list.ToolRow.SelectFacetForTest("state", "off")
                    ListTestHost.Pump(win.Dispatcher)

                    Dim expectedOff As Integer = data.Where(Function(r) Not r.Enabled).Count()
                    Assert.Equal(expectedOff, list.Core.MatchedCount)
                    Assert.True(host.ListStates.ContainsKey("facet-ctx|fixture-operations"))
                    Assert.Equal("off", host.ListStates("facet-ctx|fixture-operations").Facets("state"))

                    Dim combo = KitListBox.FindVisualChild(Of ComboBox)(list.ToolRow)
                    Assert.NotNull(combo)
                    combo.IsDropDownOpen = True
                    ListTestHost.Pump(win.Dispatcher)
                    Try
                        Dim expected As String() = {"Все", "Включённые", "Выключенные"}
                        For i As Integer = 0 To expected.Length - 1
                            Dim item = TryCast(combo.ItemContainerGenerator.ContainerFromIndex(i), ComboBoxItem)
                            Assert.NotNull(item)
                            Assert.Equal(expected(i), AutomationProperties.GetName(item))
                            Dim itemPeer = UIElementAutomationPeer.CreatePeerForElement(item)
                            Assert.NotNull(itemPeer)
                            Assert.Equal(expected(i), itemPeer.GetName())
                        Next
                    Finally
                        combo.IsDropDownOpen = False
                        ListTestHost.Pump(win.Dispatcher)
                    End Try
                Finally
                    win.Close()
                End Try
            End Sub)
    End Sub

    <Fact>
    Public Sub Facet_labels_keep_heading_gap_before_dropdowns_and_gutter_between_facets()
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost()
                Dim m = host.Metrics()
                Dim data = ListFixtures.Rows(5)
                Dim ran As New List(Of String)()
                Dim session As New FixtureSession()
                Dim spec = ListFixtures.Grouped(data, ran)
                Dim list As New KitList(spec, session, Nothing, host)
                Dim win = ListTestHost.Show(list, 900, 400)
                Try
                    ListTestHost.WaitFor(list.RefreshAsync(), win.Dispatcher)
                    Dim panel = TryCast(list.ToolRow.Template.FindName("PART_ToolStart", list.ToolRow), StackPanel)
                    Assert.NotNull(panel)

                    Dim labels = panel.Children.OfType(Of TextBlock)().ToArray()
                    Dim combos = panel.Children.OfType(Of ComboBox)().ToArray()
                    Assert.NotEmpty(labels)
                    Assert.Equal(labels.Length, combos.Length)

                    For Each lbl As TextBlock In labels
                        Assert.Equal(m.HeadingGap, lbl.Margin.Right)
                        Assert.True(lbl.Margin.Right > m.ToolbarGap)
                    Next
                    For Each combo As ComboBox In combos
                        Assert.Equal(m.Gutter, combo.Margin.Right)
                        Assert.True(combo.Margin.Right > m.HeadingGap)
                    Next
                Finally
                    win.Close()
                End Try
            End Sub)
    End Sub

End Class
