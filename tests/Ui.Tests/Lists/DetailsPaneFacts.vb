Option Strict On

Imports System.Windows
Imports System.Windows.Controls
Imports System.Windows.Media
Imports Sza.UiKit.Controls
Imports Sza.UiKit.Lists
Imports Xunit

<Trait("Kind", "UiKit")>
<Collection("UiSerial")>
Public NotInheritable Class DetailsPaneFacts

    <Fact>
    Public Sub Nothing_selected_shows_muted_line_with_placeholder_height()
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost()
                Dim spec = ListFixtures.Operations(ListFixtures.Rows(5), New List(Of String)())
                Dim list As New KitList(spec, New FixtureSession(), Nothing, host)
                Dim pane As New DetailsPane(list, New FixtureSession(), host) With {
                    .VerticalAlignment = VerticalAlignment.Top
                }
                Dim win = ListTestHost.ShowElement(pane, 600, 300)
                Try
                    win.UpdateLayout()
                    Dim tb = Assert.IsType(Of TextBlock)(pane.Content)
                    Assert.Equal(host.Strings.NothingSelected, tb.Text)
                    Assert.True(Math.Abs(pane.ActualHeight - host.Metrics().PlaceholderHeight) <= 1.5,
                                $"Pane height={pane.ActualHeight}, expected={host.Metrics().PlaceholderHeight}")
                Finally
                    win.Close()
                End Try
            End Sub)
    End Sub

    <Fact>
    Public Sub Single_and_multi_selection_show_dropped_columns_and_bulk_commands()
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost()
                Dim data = ListFixtures.Rows(10)
                Dim spec = ListFixtures.Operations(data, New List(Of String)())
                Dim session As New FixtureSession()
                Dim list As New KitList(spec, session, Nothing, host)
                Dim pane As New DetailsPane(list, session, host)
                Dim container As New DockPanel()
                DockPanel.SetDock(pane, Dock.Bottom)
                container.Children.Add(pane)
                container.Children.Add(list)
                Dim win = ListTestHost.ShowElement(container, 360, 400)
                Try
                    ListTestHost.WaitFor(list.RefreshAsync(), win.Dispatcher)
                    win.UpdateLayout()

                    list.Selection.[Select]({"op00001"})
                    pane.Refresh()
                    ListTestHost.Pump(win.Dispatcher)
                    win.UpdateLayout()

                    Dim allTexts = CollectText(pane)
                    Assert.Contains(allTexts, Function(t) t.Contains("Источник"))

                    list.Selection.[Select]({"op00001", "op00002"})
                    pane.Refresh()
                    ListTestHost.Pump(win.Dispatcher)
                    win.UpdateLayout()

                    Dim bar = KitListBox.FindVisualChild(Of KitCommandBar)(pane)
                    Assert.NotNull(bar)
                    Dim ids = bar.Commands.Select(Function(c) c.Id).ToArray()
                    Assert.Contains("run", ids)
                    Assert.Contains("delete", ids)
                    Assert.DoesNotContain("edit", ids)
                Finally
                    win.Close()
                End Try
            End Sub)
    End Sub

    Private Shared Function CollectText(root As DependencyObject) As List(Of String)
        Dim list As New List(Of String)()
        WalkText(root, list)
        Return list
    End Function

    Private Shared Sub WalkText(node As DependencyObject, output As List(Of String))
        If node Is Nothing Then Return
        Dim tb = TryCast(node, TextBlock)
        If tb IsNot Nothing AndAlso Not String.IsNullOrEmpty(tb.Text) Then output.Add(tb.Text)
        Dim box = TryCast(node, TextBox)
        If box IsNot Nothing AndAlso Not String.IsNullOrEmpty(box.Text) Then output.Add(box.Text)
        Dim count As Integer = VisualTreeHelper.GetChildrenCount(node)
        For i As Integer = 0 To count - 1
            WalkText(VisualTreeHelper.GetChild(node, i), output)
        Next
    End Sub

End Class
