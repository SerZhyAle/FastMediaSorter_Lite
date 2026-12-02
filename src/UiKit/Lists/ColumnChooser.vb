Imports System.Windows
Imports System.Windows.Automation
Imports System.Windows.Controls
Imports Fms.UiKit.Controls
Imports Fms.UiKit.Host
Imports Fms.UiKit.Model

Namespace Lists

    Friend NotInheritable Class ColumnChooser
        Private Sub New()
        End Sub

        ''' <summary>The menu items of the chooser: one check item per column in declared order (a Required
        ''' column checked and disabled), a separator, IKitStrings.Reset. A check item shows its mark while it is
        ''' on.</summary>
        Friend Shared Function Items(source As IListSource, store As ListStateStore, strings As IKitStrings,
                                     Optional host As IKitHost = Nothing) As IReadOnlyList(Of Control)
            If source Is Nothing Then Throw New ArgumentNullException(NameOf(source))
            If store Is Nothing Then Throw New ArgumentNullException(NameOf(store))

            Dim visibleSet As New HashSet(Of String)(store.VisibleColumns(), StringComparer.Ordinal)
            Dim result As New List(Of Control)(source.Columns.Count + 2)

            For Each col As ColumnInfo In source.Columns
                Dim capturedCol As ColumnInfo = col
                Dim item As New MenuItem With {
                    .IsCheckable = True,
                    .IsChecked = col.Required OrElse visibleSet.Contains(col.Id),
                    .IsEnabled = Not col.Required
                }
                SetMarkedHeader(item, col.Header, host)
                item.SetResourceReference(FrameworkElement.StyleProperty, "Kit.CommandMenuItem")
                AutomationProperties.SetAutomationId(item, "col:" & col.Id)
                AutomationProperties.SetName(item, col.Header)
                AddHandler item.Click,
                    Sub(sender, args)
                        args.Handled = True
                        store.SetVisible(capturedCol.Id, item.IsChecked)
                    End Sub
                result.Add(item)
            Next

            Dim divider As New Separator()
            divider.SetResourceReference(FrameworkElement.StyleProperty, "Kit.CommandMenuSeparator")
            result.Add(divider)

            Dim spec = source.Spec
            Dim unsortedCaption As String = spec?.UnsortedCaption
            If Not String.IsNullOrEmpty(unsortedCaption) Then
                Dim unsorted As New MenuItem With {
                    .IsCheckable = True,
                    .IsChecked = String.IsNullOrEmpty(store.State.SortColumn)
                }
                SetMarkedHeader(unsorted, unsortedCaption, host)
                unsorted.SetResourceReference(FrameworkElement.StyleProperty, "Kit.CommandMenuItem")
                AutomationProperties.SetAutomationId(unsorted, "columns-unsorted")
                AutomationProperties.SetName(unsorted, unsortedCaption)
                AddHandler unsorted.Click,
                    Sub(sender, args)
                        args.Handled = True
                        store.SetSort(Nothing, False)
                        spec.Unsorted?.Invoke()
                    End Sub
                result.Add(unsorted)
            End If

            Dim resetCaption As String = If(strings?.Reset, "Reset")
            Dim resetItem As New MenuItem With {.Header = resetCaption}
            resetItem.SetResourceReference(FrameworkElement.StyleProperty, "Kit.CommandMenuItem")
            AutomationProperties.SetAutomationId(resetItem, "columns-reset")
            AutomationProperties.SetName(resetItem, resetCaption)
            AddHandler resetItem.Click,
                Sub(sender, args)
                    args.Handled = True
                    store.Reset()
                End Sub
            result.Add(resetItem)

            Return result
        End Function

        Friend Shared Function BuildMenu(source As IListSource, store As ListStateStore,
                                         strings As IKitStrings, host As IKitHost) As ContextMenu
            Dim menu As New ContextMenu With {
                .FlowDirection = If(If(host?.IsRightToLeft, False), FlowDirection.RightToLeft, FlowDirection.LeftToRight)
            }
            menu.SetResourceReference(FrameworkElement.StyleProperty, "Kit.CommandMenu")
            For Each ctrl As Control In Items(source, store, strings, host)
                menu.Items.Add(ctrl)
            Next
            Return menu
        End Function

        ' The menu item template draws the header only, so the mark is part of it; hidden, it keeps its place and the
        ' captions stay in one column.
        Private Shared Sub SetMarkedHeader(item As MenuItem, caption As String, host As IKitHost)
            Dim mark As FrameworkElement = KitCommandButton.CommandIcon(
                New KitCommand("column-mark", caption, Nothing) With {.Glyph = "action.confirm"}, host)
            Dim header As New DockPanel With {.LastChildFill = True}
            KitMenus.AddLeading(header, mark)
            header.Children.Add(New TextBlock With {.Text = caption, .VerticalAlignment = VerticalAlignment.Center})
            item.Header = header
            If mark Is Nothing Then Return
            Dim show As RoutedEventHandler =
                Sub(sender, args) mark.Visibility = If(item.IsChecked, Visibility.Visible, Visibility.Hidden)
            AddHandler item.Checked, show
            AddHandler item.Unchecked, show
            show.Invoke(item, Nothing)
        End Sub

    End Class

End Namespace
