Imports System.Windows
Imports System.Windows.Automation
Imports System.Windows.Controls
Imports System.Windows.Controls.Primitives
Imports System.Windows.Input
Imports System.Windows.Media
Imports Sza.UiKit.Host
Imports Sza.UiKit.Model
Imports Sza.UiKit.Probe

Namespace Lists

    ''' <summary>Header row for KitList: sorting, column chooser, keyboard navigation, and optional user drag hooks.</summary>
    Friend NotInheritable Class ListHeader
        Inherits Control

        Private ReadOnly _source As IListSource
        Private ReadOnly _store As ListStateStore
        Private ReadOnly _host As IKitHost
        Private ReadOnly _cells As New List(Of HeaderCellSlot)()
        Private _panel As StackPanel
        Private _columns As IReadOnlyList(Of ColumnInfo) = Array.Empty(Of ColumnInfo)()
        Private _widths As ColumnResult() = Array.Empty(Of ColumnResult)()

        Friend Property AttachCellDragHook As Action(Of ListHeader, Button, ColumnInfo, Border)
        Friend Event SortRequested As Action(Of String, Boolean)

        Friend Sub New(source As IListSource, store As ListStateStore, host As IKitHost)
            If source Is Nothing Then Throw New ArgumentNullException(NameOf(source))
            If store Is Nothing Then Throw New ArgumentNullException(NameOf(store))
            _source = source
            _store = store
            _host = host
            Focusable = False
            SetResourceReference(StyleProperty, "Kit.ListHeaderStyle")
            AddHandler PreviewKeyDown, AddressOf OnHeaderPreviewKeyDown
            AddHandler ContextMenuOpening, AddressOf OnHeaderContextMenuOpening
        End Sub

        Friend ReadOnly Property Source As IListSource
            Get
                Return _source
            End Get
        End Property

        Friend ReadOnly Property Store As ListStateStore
            Get
                Return _store
            End Get
        End Property

        Friend ReadOnly Property Host As IKitHost
            Get
                Return _host
            End Get
        End Property

        Friend ReadOnly Property RenderedColumns As IReadOnlyList(Of ColumnInfo)
            Get
                Return _columns
            End Get
        End Property

        Public Overrides Sub OnApplyTemplate()
            MyBase.OnApplyTemplate()
            _panel = TryCast(GetTemplateChild("PART_HeaderPanel"), StackPanel)
            RebuildCells()
        End Sub

        Friend Sub UpdateColumns(columns As IReadOnlyList(Of ColumnInfo), widths As ColumnResult())
            _columns = If(columns, Array.Empty(Of ColumnInfo)())
            _widths = If(widths, Array.Empty(Of ColumnResult)())
            RebuildCells()
        End Sub

        Friend Sub OpenChooser(Optional placementTarget As UIElement = Nothing)
            Dim menu = ColumnChooser.BuildMenu(_source, _store, _host?.Strings, _host)
            menu.PlacementTarget = If(placementTarget, Me)
            menu.Placement = PlacementMode.Bottom
            menu.IsOpen = True
        End Sub

        Friend Sub ClickHeaderForTest(columnId As String)
            Dim slot = _cells.FirstOrDefault(Function(c) String.Equals(c.Column.Id, columnId, StringComparison.Ordinal))
            If slot IsNot Nothing Then
                OnColumnClicked(slot.Column)
            End If
        End Sub

        Friend Function FindHeaderButton(columnId As String) As Button
            Return _cells.FirstOrDefault(Function(c) String.Equals(c.Column.Id, columnId, StringComparison.Ordinal))?.Button
        End Function

        Private Sub RebuildCells()
            If _panel Is Nothing Then Return
            _panel.Children.Clear()
            _cells.Clear()

            Dim m = If(_host?.Metrics(), KitMetrics.ForProfile(KitProfile.Compact, 1.0))
            If _source.HasCheckColumn Then
                Dim checkSpacer As New Border With {
                    .Width = m.StateColumnWidth,
                    .Height = m.ListHeaderHeight,
                    .BorderThickness = New Thickness(0, 0, m.Border, 0)
                }
                checkSpacer.SetResourceReference(Border.BorderBrushProperty, "Theme.BorderDim")
                _panel.Children.Add(checkSpacer)
            End If

            Dim sortCol As String = _store.State.SortColumn
            Dim sortDesc As Boolean = _store.State.SortDescending
            Dim count As Integer = Math.Min(_columns.Count, _widths.Length)

            For i As Integer = 0 To count - 1
                Dim col = _columns(i)
                Dim widthInfo = _widths(i)
                If widthInfo.Left OrElse widthInfo.Width <= 0 Then Continue For

                Dim cellHost As New Grid With {
                    .Width = widthInfo.Width,
                    .Height = m.ListHeaderHeight
                }

                Dim btn As New Button With {
                    .Width = widthInfo.Width,
                    .Height = m.ListHeaderHeight,
                    .HorizontalContentAlignment = HorizontalAlignment.Stretch,
                    .VerticalContentAlignment = VerticalAlignment.Center,
                    .Padding = New Thickness(m.ToolbarPadX, 0, m.ToolbarPadX, 0),
                    .ToolTip = col.Header
                }
                btn.SetResourceReference(StyleProperty, "Kit.ListHeaderCell")
                AutomationProperties.SetAutomationId(btn, "header:" & col.Id)
                AutomationProperties.SetName(btn, col.Header)

                Dim isSorted As Boolean = String.Equals(sortCol, col.Id, StringComparison.Ordinal)
                If isSorted Then
                    AutomationProperties.SetItemStatus(btn, If(sortDesc, "descending", "ascending"))
                Else
                    AutomationProperties.SetItemStatus(btn, "")
                End If

                Dim inner As New DockPanel With {.LastChildFill = True}
                If isSorted Then
                    Dim tri As New TextBlock With {
                        .Text = If(sortDesc, ChrW(&H25BE), ChrW(&H25B4)),
                        .VerticalAlignment = VerticalAlignment.Center,
                        .Margin = New Thickness(m.ToolbarGap, 0, 0, 0)
                    }
                    tri.SetResourceReference(TextBlock.ForegroundProperty, "Theme.TextPrimary")
                    DockPanel.SetDock(tri, Dock.Right)
                    inner.Children.Add(tri)
                End If

                Dim label As New TextBlock With {
                    .Text = col.Header,
                    .VerticalAlignment = VerticalAlignment.Center,
                    .TextTrimming = TextTrimming.CharacterEllipsis,
                    .TextWrapping = TextWrapping.NoWrap,
                    .HorizontalAlignment = If(col.Align = ColumnAlign.End, HorizontalAlignment.Right,
                                              If(col.Align = ColumnAlign.Center, HorizontalAlignment.Center, HorizontalAlignment.Left))
                }
                ProbeHint.SetAllow(label, ProbeAllow.Trim)
                inner.Children.Add(label)
                btn.Content = inner

                Dim capturedCol As ColumnInfo = col
                AddHandler btn.Click,
                    Sub(s, e)
                        e.Handled = True
                        OnColumnClicked(capturedCol)
                    End Sub

                Dim divider As New Border With {
                    .HorizontalAlignment = HorizontalAlignment.Right,
                    .VerticalAlignment = VerticalAlignment.Stretch,
                    .Width = Math.Max(m.Border, If(_source.Spec.Sizing = ColumnSizing.User, 4.0, m.Border)),
                    .Background = Brushes.Transparent,
                    .BorderThickness = New Thickness(0, 0, m.Border, 0),
                    .IsHitTestVisible = (_source.Spec.Sizing = ColumnSizing.User)
                }
                divider.SetResourceReference(Border.BorderBrushProperty, "Theme.BorderDim")

                cellHost.Children.Add(btn)
                cellHost.Children.Add(divider)
                _panel.Children.Add(cellHost)
                _cells.Add(New HeaderCellSlot(col, btn, divider))

                AttachCellDragHook?.Invoke(Me, btn, col, divider)
            Next
        End Sub

        Private Sub OnColumnClicked(col As ColumnInfo)
            If col Is Nothing OrElse Not col.Sortable Then Return
            Dim currentlySorted As Boolean = String.Equals(_store.State.SortColumn, col.Id, StringComparison.Ordinal)
            Dim nextDesc As Boolean = If(currentlySorted, Not _store.State.SortDescending, False)
            _store.SetSort(col.Id, nextDesc)
            RaiseEvent SortRequested(col.Id, nextDesc)
        End Sub

        Private Sub OnHeaderContextMenuOpening(sender As Object, e As ContextMenuEventArgs)
            e.Handled = True
            OpenChooser(Me)
        End Sub

        Private Sub OnHeaderPreviewKeyDown(sender As Object, e As KeyEventArgs)
            Dim k = If(e.Key = Key.System, e.SystemKey, e.Key)
            If (k = Key.Apps) OrElse (k = Key.F10 AndAlso Keyboard.Modifiers = ModifierKeys.Shift) Then
                e.Handled = True
                OpenChooser(TryCast(Keyboard.FocusedElement, UIElement))
                Return
            End If

            If _cells.Count = 0 Then Return
            Dim curIdx As Integer = _cells.FindIndex(Function(c) c.Button.IsKeyboardFocused)
            If curIdx < 0 Then Return

            If k = Key.Left Then
                e.Handled = True
                Dim prevIdx As Integer = Math.Max(0, curIdx - 1)
                _cells(prevIdx).Button.Focus()
            ElseIf k = Key.Right Then
                e.Handled = True
                Dim nextIdx As Integer = Math.Min(_cells.Count - 1, curIdx + 1)
                _cells(nextIdx).Button.Focus()
            End If
        End Sub

        Private NotInheritable Class HeaderCellSlot
            Friend ReadOnly Column As ColumnInfo
            Friend ReadOnly Button As Button
            Friend ReadOnly Divider As Border

            Friend Sub New(column As ColumnInfo, button As Button, divider As Border)
                Me.Column = column
                Me.Button = button
                Me.Divider = divider
            End Sub
        End Class

    End Class

End Namespace
