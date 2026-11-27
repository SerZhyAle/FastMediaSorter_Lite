Imports System.Windows
Imports System.Windows.Automation
Imports System.Windows.Controls
Imports Fms.UiKit.Host

Namespace Lists

    Friend NotInheritable Class ColumnChooser
        Private Sub New()
        End Sub

        ''' <summary>The menu items of the chooser: one check item per column in declared order (a Required
        ''' column checked and disabled), a separator, IKitStrings.Reset.</summary>
        Friend Shared Function Items(source As IListSource, store As ListStateStore,
                                     strings As IKitStrings) As IReadOnlyList(Of Control)
            If source Is Nothing Then Throw New ArgumentNullException(NameOf(source))
            If store Is Nothing Then Throw New ArgumentNullException(NameOf(store))

            Dim visibleSet As New HashSet(Of String)(store.VisibleColumns(), StringComparer.Ordinal)
            Dim result As New List(Of Control)(source.Columns.Count + 2)

            For Each col As ColumnInfo In source.Columns
                Dim capturedCol As ColumnInfo = col
                Dim item As New MenuItem With {
                    .Header = col.Header,
                    .IsCheckable = True,
                    .IsChecked = col.Required OrElse visibleSet.Contains(col.Id),
                    .IsEnabled = Not col.Required
                }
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
            For Each ctrl As Control In Items(source, store, strings)
                menu.Items.Add(ctrl)
            Next
            Return menu
        End Function

    End Class

End Namespace
