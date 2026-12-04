Imports System.Windows
Imports System.Windows.Automation
Imports System.Windows.Controls
Imports System.Windows.Media
Imports Sza.UiKit.Controls
Imports Sza.UiKit.Host
Imports Sza.UiKit.Model

Namespace Lists

    ''' <summary>Read-only details pane for KitList: single-row summary + hidden/dropped columns + Details groups,
    ''' multi-row bulk bar, or muted empty-selection placeholder (ruling C1).</summary>
    Friend NotInheritable Class DetailsPane
        Inherits ContentControl

        Private ReadOnly _list As KitList
        Private ReadOnly _session As IPageSession
        Private ReadOnly _host As IKitHost

        Friend Sub New(list As KitList, session As IPageSession, host As IKitHost)
            If list Is Nothing Then Throw New ArgumentNullException(NameOf(list))
            _list = list
            _session = session
            _host = host
            Focusable = False
            HorizontalContentAlignment = HorizontalAlignment.Stretch
            VerticalContentAlignment = VerticalAlignment.Top
            SetResourceReference(StyleProperty, "Kit.DetailsPaneStyle")
            AutomationProperties.SetAutomationId(Me, "details-pane")
            AutomationProperties.SetName(Me, If(host?.Strings?.DetailsPane, "Details"))
            Refresh()
        End Sub

        Friend Sub Refresh()
            Dim m = If(_host?.Metrics(), KitMetrics.ForProfile(KitProfile.Compact, 1.0))
            Dim strings = _host?.Strings
            Dim selectedKeys = _list.Selection.Keys

            If selectedKeys.Count = 0 Then
                Dim emptyText As String = If(strings?.NothingSelected, "Nothing selected")
                Dim tb As New TextBlock With {
                    .Text = emptyText,
                    .MinHeight = m.PlaceholderHeight,
                    .VerticalAlignment = VerticalAlignment.Center,
                    .Padding = New Thickness(m.Gutter, 0, m.Gutter, 0),
                    .TextWrapping = TextWrapping.Wrap
                }
                tb.SetResourceReference(TextBlock.ForegroundProperty, "Theme.TextMuted")
                Content = tb
                Return
            End If

            If selectedKeys.Count > 1 Then
                Dim panel As New StackPanel With {
                    .Orientation = Orientation.Vertical,
                    .Margin = New Thickness(m.Gutter, m.Gap, m.Gutter, m.Gap)
                }
                Dim countText As String = If(strings IsNot Nothing, strings.SelectedItems(selectedKeys.Count), selectedKeys.Count.ToString())
                Dim hdr As New TextBlock With {
                    .Text = countText,
                    .FontWeight = FontWeights.SemiBold,
                    .Margin = New Thickness(0, 0, 0, m.Gap)
                }
                hdr.SetResourceReference(TextBlock.ForegroundProperty, "Theme.TextPrimary")
                panel.Children.Add(hdr)

                Dim bulkCommands = If(_list.Spec.Commands, Array.Empty(Of KitCommand)()).
                    Where(Function(c) c IsNot Nothing AndAlso c.NeedsSelection AndAlso Not c.SingleSelection).ToArray()
                If bulkCommands.Length > 0 Then
                    Dim bar As New KitCommandBar(bulkCommands, AddressOf _list.Context) With {
                        .Wraps = True,
                        .Look = CommandLook.Framed
                    }
                    bar.Attach(_list.Runner)
                    panel.Children.Add(bar)
                End If
                Content = panel
                Return
            End If

            Dim onlyKey As String = selectedKeys(0)
            Dim row As KitRow = _list.Core.Rows.FirstOrDefault(Function(r) Not r.IsGroup AndAlso String.Equals(r.Key, onlyKey, StringComparison.Ordinal))
            If row Is Nothing Then
                Content = Nothing
                Return
            End If

            Dim scroller As New ScrollViewer With {
                .HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                .VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                .Focusable = False
            }
            Dim stack As New StackPanel With {
                .Orientation = Orientation.Vertical,
                .Margin = New Thickness(m.Gutter, m.Gap, m.Gutter, m.Gap)
            }

            Dim firstText As String = If(row.Cells.FirstOrDefault()?.Text, row.Key)
            Dim titleTb As New TextBlock With {
                .FontWeight = FontWeights.SemiBold,
                .TextWrapping = TextWrapping.Wrap,
                .Margin = New Thickness(0, 0, 0, m.Gap)
            }
            KitBidi.SetText(titleTb, firstText)
            titleTb.SetResourceReference(TextBlock.ForegroundProperty, "Theme.TextPrimary")
            stack.Children.Add(titleTb)

            ' Render hidden columns and columns dropped by ColumnDistributor (Left = True).
            Dim drawnIds As New HashSet(Of String)(StringComparer.Ordinal)
            Dim visCols = _list.VisibleColumns
            Dim widths = _list.ColumnWidths
            Dim drawnCount As Integer = Math.Min(visCols.Count, widths.Length)
            For i As Integer = 0 To drawnCount - 1
                If Not widths(i).Left AndAlso widths(i).Width > 0 Then
                    drawnIds.Add(visCols(i).Id)
                End If
            Next

            For Each col As ColumnInfo In _list.Source.Columns
                If drawnIds.Contains(col.Id) Then Continue For
                Dim cell = row.Cell(col.Id)
                Dim valText As String = If(cell?.Text, "")
                If String.IsNullOrEmpty(valText) Then Continue For

                Dim pair As New Grid With {.Margin = New Thickness(0, 0, 0, m.GroupGap)}
                pair.ColumnDefinitions.Add(New ColumnDefinition With {.Width = GridLength.Auto, .MaxWidth = m.DetailsBesideWidth * 0.4})
                pair.ColumnDefinitions.Add(New ColumnDefinition With {.Width = New GridLength(1, GridUnitType.Star)})

                Dim labelTb As New TextBlock With {
                    .Text = col.Header,
                    .Margin = New Thickness(0, 0, m.Gap, 0),
                    .TextWrapping = TextWrapping.Wrap,
                    .VerticalAlignment = VerticalAlignment.Top
                }
                labelTb.SetResourceReference(TextBlock.ForegroundProperty, "Theme.TextMuted")
                Grid.SetColumn(labelTb, 0)
                pair.Children.Add(labelTb)

                Dim valueBox As New TextBox With {
                    .Text = valText,
                    .IsReadOnly = True,
                    .BorderThickness = New Thickness(0),
                    .Background = Brushes.Transparent,
                    .TextWrapping = TextWrapping.Wrap,
                    .Padding = New Thickness(0),
                    .MinHeight = m.TargetMin,
                    .VerticalAlignment = VerticalAlignment.Top
                }
                If cell IsNot Nothing AndAlso cell.IsLtr Then valueBox.FlowDirection = FlowDirection.LeftToRight
                valueBox.SetResourceReference(TextBox.ForegroundProperty, "Theme.TextPrimary")
                AutomationProperties.SetName(valueBox, col.Header)
                Grid.SetColumn(valueBox, 1)
                pair.Children.Add(valueBox)

                stack.Children.Add(pair)
            Next

            Dim detailGroups = _list.Source.DetailsOf(row)
            If detailGroups IsNot Nothing AndAlso detailGroups.Length > 0 AndAlso _host IsNot Nothing Then
                Dim rowsCtrl As New KitRows(detailGroups, _session, _host) With {
                    .Margin = New Thickness(0, m.Gap, 0, 0)
                }
                stack.Children.Add(rowsCtrl)
            End If

            scroller.Content = stack
            Content = scroller
        End Sub

    End Class

End Namespace
