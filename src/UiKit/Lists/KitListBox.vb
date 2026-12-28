Imports System.Collections.Specialized
Imports System.ComponentModel
Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows
Imports System.Windows.Automation
Imports System.Windows.Automation.Peers
Imports System.Windows.Automation.Provider
Imports System.Windows.Controls
Imports System.Windows.Controls.Primitives
Imports System.Windows.Documents
Imports System.Windows.Input
Imports System.Windows.Media
Imports Sza.UiKit.Glyphs
Imports Sza.UiKit.Host
Imports Sza.UiKit.Model
Imports Sza.UiKit.Probe

Namespace Lists

    Friend NotInheritable Class ListLayoutSnapshot
        ''' <summary>The picture edge of a tile whose spec declares none; the cell adds the caption and the air.</summary>
        Friend Const DefaultTileEdge As Integer = 96

        Friend VisibleColumns As IReadOnlyList(Of ColumnInfo) = Array.Empty(Of ColumnInfo)()
        Friend Widths As ColumnResult() = Array.Empty(Of ColumnResult)()
        Friend HasCheckColumn As Boolean
        Friend CheckColumnWidth As Double
        Friend CheckCaption As String = ""
        Friend RowHeight As Double = 20.0
        Friend BaseRowHeight As Double = 20.0
        Friend CellPadX As Double = 6.0
        Friend GlyphSide As Double = 16.0
        Friend RowRule As Boolean
        Friend IsActiveList As Boolean = True
        Friend Host As IKitHost
        Friend OnToggleCheck As Action(Of KitRow, Boolean)
        Friend OnToggleGroupCheck As Action(Of KitRow, Boolean)
        Friend OnToggleGroupExpand As Action(Of KitRow)
        Friend OnCellEditRequest As Action(Of KitRow, String)
        Friend ActiveEditKey As String
        Friend ActiveEditColumnId As String
        Friend ActiveEditorElement As UIElement
        Friend Presentation As ListPresentation = ListPresentation.Details
        Friend Factor As Double = 1.0
        Friend Source As IListSource

        ''' <summary>Number of text lines a row occupies across the visible columns (1 for group rows, 2 when a visible
        ''' Secondary column holds both text and secondary text, otherwise at least each column's MaxLines).</summary>
        Friend Shared Function RowLinesFor(row As KitRow, visibleColumns As IReadOnlyList(Of ColumnInfo)) As Integer
            If row Is Nothing OrElse row.IsGroup OrElse row.Cells Is Nothing OrElse visibleColumns Is Nothing Then Return 1
            Dim lines As Integer = 1
            For i As Integer = 0 To visibleColumns.Count - 1
                Dim c As ColumnInfo = visibleColumns(i)
                If c Is Nothing Then Continue For
                Dim colLines As Integer = Math.Max(1, c.MaxLines)
                If c.HasSecondary Then
                    Dim cell As KitCell = row.Cell(c.Id)
                    If cell IsNot Nothing AndAlso Not String.IsNullOrEmpty(cell.Secondary) Then
                        Dim needed As Integer = If(String.IsNullOrEmpty(cell.Text), 1, 2)
                        If needed > colLines Then colLines = needed
                    End If
                End If
                If colLines > lines Then lines = colLines
            Next
            Return lines
        End Function

        ''' <summary>Rendered height of one row: per-row in Details mode, uniform RowHeight otherwise.</summary>
        Friend Function RowHeightFor(row As KitRow) As Double
            If Presentation <> ListPresentation.Details OrElse row Is Nothing Then
                Return Math.Max(1.0, RowHeight)
            End If
            Return Math.Max(1.0, Math.Max(1.0, BaseRowHeight) * RowLinesFor(row, VisibleColumns))
        End Function
    End Class

    Friend NotInheritable Class KitListBoxItem
        Inherits ListBoxItem

        Public Shared ReadOnly IsGroupRowProperty As DependencyProperty =
            DependencyProperty.Register(NameOf(IsGroupRow), GetType(Boolean), GetType(KitListBoxItem),
                                        New FrameworkPropertyMetadata(False))

        Public Shared ReadOnly ShowRowRuleProperty As DependencyProperty =
            DependencyProperty.Register(NameOf(ShowRowRule), GetType(Boolean), GetType(KitListBoxItem),
                                        New FrameworkPropertyMetadata(False))

        Public Shared ReadOnly IsListFocusedProperty As DependencyProperty =
            DependencyProperty.Register(NameOf(IsListFocused), GetType(Boolean), GetType(KitListBoxItem),
                                        New FrameworkPropertyMetadata(True))

        Public Shared ReadOnly IsMarkedRowProperty As DependencyProperty =
            DependencyProperty.Register(NameOf(IsMarkedRow), GetType(Boolean), GetType(KitListBoxItem),
                                        New FrameworkPropertyMetadata(False))

        ''' <summary>True on every element of a selected row: inherited down the row's tree, so the keyed row styles
        ''' follow the selection with a property trigger (FMSWIN-0643, FMSWIN-0649). A FindAncestor binding to the row
        ''' reports a binding error for an element measured or recycled outside a row (layout fault F10).</summary>
        Public Shared ReadOnly InSelectedRowProperty As DependencyProperty =
            DependencyProperty.RegisterAttached("InSelectedRow", GetType(Boolean), GetType(KitListBoxItem),
                                                New FrameworkPropertyMetadata(False, FrameworkPropertyMetadataOptions.Inherits))

        Public Shared Function GetInSelectedRow(element As DependencyObject) As Boolean
            Return CBool(element.GetValue(InSelectedRowProperty))
        End Function

        Public Shared Sub SetInSelectedRow(element As DependencyObject, value As Boolean)
            element.SetValue(InSelectedRowProperty, value)
        End Sub

        Public Sub New()
            SetInSelectedRow(Me, False)          ' a row inside a selected row keeps its own state
        End Sub

        Protected Overrides Sub OnSelected(e As RoutedEventArgs)
            SetInSelectedRow(Me, True)
            MyBase.OnSelected(e)
        End Sub

        Protected Overrides Sub OnUnselected(e As RoutedEventArgs)
            SetInSelectedRow(Me, False)
            MyBase.OnUnselected(e)
        End Sub

        Public Property IsGroupRow As Boolean
            Get
                Return CBool(GetValue(IsGroupRowProperty))
            End Get
            Set(value As Boolean)
                SetValue(IsGroupRowProperty, value)
            End Set
        End Property

        Public Property ShowRowRule As Boolean
            Get
                Return CBool(GetValue(ShowRowRuleProperty))
            End Get
            Set(value As Boolean)
                SetValue(ShowRowRuleProperty, value)
            End Set
        End Property

        Public Property IsListFocused As Boolean
            Get
                Return CBool(GetValue(IsListFocusedProperty))
            End Get
            Set(value As Boolean)
                SetValue(IsListFocusedProperty, value)
            End Set
        End Property

        Public Property IsMarkedRow As Boolean
            Get
                Return CBool(GetValue(IsMarkedRowProperty))
            End Get
            Set(value As Boolean)
                SetValue(IsMarkedRowProperty, value)
            End Set
        End Property

        Friend Property GroupToggleAction As Action(Of KitRow)

        ''' <summary>The layout check holds a one-line row to Metric.RowHeight; a taller row or a tile has no token.</summary>
        Friend Sub ApplySizeToken(snap As ListLayoutSnapshot, Optional row As KitRow = Nothing)
            Dim metrics = snap?.Host?.Metrics()
            Dim rowH As Double = If(snap IsNot Nothing,
                                    If(snap.Presentation = ListPresentation.Details AndAlso row IsNot Nothing,
                                       snap.RowHeightFor(row),
                                       snap.RowHeight),
                                    0.0)
            Dim oneLine As Boolean = snap IsNot Nothing AndAlso snap.Presentation <> ListPresentation.Tiles AndAlso
                (metrics Is Nothing OrElse Math.Abs(rowH - metrics.RowHeight) < 0.5)
            ProbeHint.SetSizeToken(Me, If(oneLine, "RowHeight", ""))
        End Sub

        Protected Overrides Function OnCreateAutomationPeer() As AutomationPeer
            Return New KitListBoxItemPeer(Me)
        End Function

        Private NotInheritable Class KitListBoxItemPeer
            Inherits FrameworkElementAutomationPeer
            Implements IExpandCollapseProvider

            Private ReadOnly _item As KitListBoxItem

            Public Sub New(owner As KitListBoxItem)
                MyBase.New(owner)
                _item = owner
            End Sub

            Protected Overrides Function GetAutomationControlTypeCore() As AutomationControlType
                Return If(_item.IsGroupRow, AutomationControlType.Group, AutomationControlType.ListItem)
            End Function

            Public Overrides Function GetPattern(patternInterface As PatternInterface) As Object
                If patternInterface = PatternInterface.ExpandCollapse AndAlso _item.IsGroupRow Then
                    Return Me
                End If
                Return MyBase.GetPattern(patternInterface)
            End Function

            Public ReadOnly Property ExpandCollapseState As ExpandCollapseState Implements IExpandCollapseProvider.ExpandCollapseState
                Get
                    Dim r = TryCast(_item.DataContext, KitRow)
                    If r Is Nothing OrElse Not r.IsGroup Then Return ExpandCollapseState.LeafNode
                    Return If(r.IsCollapsed, ExpandCollapseState.Collapsed, ExpandCollapseState.Expanded)
                End Get
            End Property

            Public Sub Expand() Implements IExpandCollapseProvider.Expand
                Dim r = TryCast(_item.DataContext, KitRow)
                If r IsNot Nothing AndAlso r.IsGroup AndAlso r.IsCollapsed Then
                    _item.GroupToggleAction?.Invoke(r)
                End If
            End Sub

            Public Sub Collapse() Implements IExpandCollapseProvider.Collapse
                Dim r = TryCast(_item.DataContext, KitRow)
                If r IsNot Nothing AndAlso r.IsGroup AndAlso Not r.IsCollapsed Then
                    _item.GroupToggleAction?.Invoke(r)
                End If
            End Sub
        End Class

    End Class

    Friend NotInheritable Class KitRowPresenter
        Inherits Panel

        Public Shared ReadOnly RowProperty As DependencyProperty =
            DependencyProperty.Register(NameOf(Row), GetType(KitRow), GetType(KitRowPresenter),
                                        New FrameworkPropertyMetadata(Nothing, AddressOf OnRowChanged))

        Public Shared ReadOnly LayoutProperty As DependencyProperty =
            DependencyProperty.Register(NameOf(Layout), GetType(ListLayoutSnapshot), GetType(KitRowPresenter),
                                        New FrameworkPropertyMetadata(Nothing, AddressOf OnLayoutChanged))

        Public Shared ReadOnly LayoutRevisionProperty As DependencyProperty =
            DependencyProperty.Register(NameOf(LayoutRevision), GetType(Integer), GetType(KitRowPresenter),
                                        New FrameworkPropertyMetadata(0, AddressOf OnLayoutChanged))

        Private _subscribedRow As KitRow
        Private ReadOnly _subscribedCells As New List(Of KitCell)()
        Private _tileImageCts As CancellationTokenSource

        Public Property Row As KitRow
            Get
                Return TryCast(GetValue(RowProperty), KitRow)
            End Get
            Set(value As KitRow)
                SetValue(RowProperty, value)
            End Set
        End Property

        Public Property Layout As ListLayoutSnapshot
            Get
                Return TryCast(GetValue(LayoutProperty), ListLayoutSnapshot)
            End Get
            Set(value As ListLayoutSnapshot)
                SetValue(LayoutProperty, value)
            End Set
        End Property

        Public Property LayoutRevision As Integer
            Get
                Return CInt(GetValue(LayoutRevisionProperty))
            End Get
            Set(value As Integer)
                SetValue(LayoutRevisionProperty, value)
            End Set
        End Property

        Friend Sub New()
            AddHandler Unloaded, AddressOf OnPresenterUnloaded
            AddHandler Loaded, AddressOf OnPresenterLoaded
        End Sub

        ' The direction the cells were drawn for: a row built before it joined its list redraws once it is loaded
        ' into a list of the other direction (FMSWIN-0594).
        Private _builtRightToLeft As Boolean

        Private Sub OnPresenterLoaded(sender As Object, e As RoutedEventArgs)
            If _builtRightToLeft <> (FlowDirection = FlowDirection.RightToLeft) Then RebuildChildren()
        End Sub

        Private Sub OnPresenterUnloaded(sender As Object, e As RoutedEventArgs)
            CancelTileImage()
            UnsubscribeRow()
        End Sub

        Private Sub CancelTileImage()
            If _tileImageCts IsNot Nothing Then
                Try
                    _tileImageCts.Cancel()
                    _tileImageCts.Dispose()
                Catch
                End Try
                _tileImageCts = Nothing
            End If
        End Sub

        Private Shared Sub OnRowChanged(d As DependencyObject, e As DependencyPropertyChangedEventArgs)
            Dim p = TryCast(d, KitRowPresenter)
            If p Is Nothing Then Return
            p.UnsubscribeRow()
            p.SubscribeRow(TryCast(e.NewValue, KitRow))
            p.RebuildChildren()
        End Sub

        Private Shared Sub OnLayoutChanged(d As DependencyObject, e As DependencyPropertyChangedEventArgs)
            Dim p = TryCast(d, KitRowPresenter)
            If p Is Nothing Then Return
            p.RebuildChildren()
        End Sub

        Private Sub SubscribeRow(r As KitRow)
            _subscribedRow = r
            If r Is Nothing Then Return
            AddHandler r.PropertyChanged, AddressOf OnRowPropertyChanged
            If r.Cells IsNot Nothing Then
                For Each cell As KitCell In r.Cells
                    If cell IsNot Nothing Then
                        AddHandler cell.PropertyChanged, AddressOf OnCellPropertyChanged
                        _subscribedCells.Add(cell)
                    End If
                Next
            End If
        End Sub

        Private Sub UnsubscribeRow()
            If _subscribedRow IsNot Nothing Then
                RemoveHandler _subscribedRow.PropertyChanged, AddressOf OnRowPropertyChanged
                _subscribedRow = Nothing
            End If
            For Each cell As KitCell In _subscribedCells
                RemoveHandler cell.PropertyChanged, AddressOf OnCellPropertyChanged
            Next
            _subscribedCells.Clear()
        End Sub

        Private Sub OnRowPropertyChanged(sender As Object, e As PropertyChangedEventArgs)
            If String.Equals(e.PropertyName, NameOf(KitRow.Cells), StringComparison.Ordinal) Then
                Dim r = _subscribedRow
                UnsubscribeRow()
                SubscribeRow(r)
                SyncContainerHeight(r, Layout)
            End If
            RebuildChildren()
        End Sub

        Private Sub OnCellPropertyChanged(sender As Object, e As PropertyChangedEventArgs)
            RebuildChildren()
        End Sub

        Friend Sub RebuildChildren()
            CancelTileImage()
            ' Detach any active editor cleanly from our visual tree before clearing.
            Dim snap = Layout
            If snap IsNot Nothing AndAlso snap.ActiveEditorElement IsNot Nothing Then
                If Children.Contains(snap.ActiveEditorElement) Then
                    Children.Remove(snap.ActiveEditorElement)
                End If
            End If
            Children.Clear()
            _builtRightToLeft = FlowDirection = FlowDirection.RightToLeft

            Dim r = Row
            If r Is Nothing OrElse snap Is Nothing Then Return
            RefreshRowToolTip(r, snap)

            If r.IsGroup Then
                Children.Add(BuildGroupElement(r, snap))
                InvalidateMeasure()
                Return
            End If

            If snap.Presentation = ListPresentation.Tiles Then
                Children.Add(BuildTileElement(r, snap))
                InvalidateMeasure()
                Return
            End If

            If snap.Presentation = ListPresentation.Compact Then
                Dim firstCol = snap.VisibleColumns.FirstOrDefault()
                If firstCol IsNot Nothing Then
                    Dim cell = r.Cell(firstCol.Id)
                    Children.Add(BuildDataCell(r, firstCol, cell, 240.0 * snap.Factor, snap))
                End If
                InvalidateMeasure()
                Return
            End If

            If snap.HasCheckColumn Then
                Children.Add(BuildCheckCell(r, snap))
            End If

            Dim cols = snap.VisibleColumns
            Dim widths = snap.Widths
            Dim count As Integer = Math.Min(cols.Count, widths.Length)
            For i As Integer = 0 To count - 1
                Dim col = cols(i)
                Dim widthInfo = widths(i)
                If widthInfo.Left OrElse widthInfo.Width <= 0 Then Continue For
                Dim cell = r.Cell(col.Id)
                Dim isEditing As Boolean = snap.ActiveEditorElement IsNot Nothing AndAlso
                    String.Equals(snap.ActiveEditKey, r.Key, StringComparison.Ordinal) AndAlso
                    String.Equals(snap.ActiveEditColumnId, col.Id, StringComparison.Ordinal)
                If isEditing Then
                    Dim parentPanel = TryCast(VisualTreeHelper.GetParent(snap.ActiveEditorElement), Panel)
                    If parentPanel IsNot Nothing AndAlso Not Object.ReferenceEquals(parentPanel, Me) Then
                        parentPanel.Children.Remove(snap.ActiveEditorElement)
                    End If
                    Children.Add(snap.ActiveEditorElement)
                Else
                    Children.Add(BuildDataCell(r, col, cell, widthInfo.Width, snap))
                End If
            Next
            InvalidateMeasure()
        End Sub

        ''' <summary>The whole text of one cell that may be cut: its value and its second line. Empty when nothing of
        ''' it can be cut - an empty cell, or a wrapping column with no second line (APP-BEHAVIOUR rule 2, 0.16).</summary>
        Friend Shared Function WholeCellText(column As ColumnInfo, cell As KitCell) As String
            If cell Is Nothing Then Return ""
            Dim lines As New List(Of String)()
            If column.Trim <> ColumnTrim.Wrap AndAlso Not String.IsNullOrEmpty(cell.Text) Then lines.Add(cell.Text)
            If Not String.IsNullOrEmpty(cell.Secondary) Then lines.Add(cell.Secondary)
            Return String.Join(vbLf, lines)
        End Function

        ''' <summary>The same for a whole row, one cell per line. Nothing for a group row and for a row with nothing
        ''' to cut.</summary>
        Friend Shared Function WholeRowText(row As KitRow, columns As IEnumerable(Of ColumnInfo)) As String
            If row.IsGroup Then Return Nothing
            Dim text As String = String.Join(vbLf, columns.Select(Function(c) WholeCellText(c, row.Cell(c.Id))).
                                                           Where(Function(t) t.Length > 0))
            Return If(text.Length = 0, Nothing, text)
        End Function

        ''' <summary>The tooltip of a list item: what its row can cut in the presentation on screen.</summary>
        Friend Shared Function RowToolTipOf(row As KitRow, snap As ListLayoutSnapshot) As String
            If snap Is Nothing OrElse row.IsGroup Then Return Nothing
            If snap.Presentation = ListPresentation.Tiles Then
                Return If(snap.Source?.TileCaptionOf(row), row.Cells.FirstOrDefault()?.Text)
            End If
            Return WholeRowText(row, snap.VisibleColumns)
        End Function

        Private Function FindOwningItem() As KitListBoxItem
            Dim node As DependencyObject = VisualTreeHelper.GetParent(Me)
            While node IsNot Nothing AndAlso Not TypeOf node Is KitListBoxItem
                node = VisualTreeHelper.GetParent(node)
            End While
            Return TryCast(node, KitListBoxItem)
        End Function

        Private Sub SyncContainerHeight(r As KitRow, snap As ListLayoutSnapshot)
            If snap Is Nothing OrElse r Is Nothing OrElse snap.Presentation <> ListPresentation.Details Then Return
            Dim item = FindOwningItem()
            If item Is Nothing Then Return
            Dim targetH As Double = snap.RowHeightFor(r)
            If Double.IsNaN(item.Height) OrElse Math.Abs(item.Height - targetH) > 0.001 Then
                item.Height = targetH
            End If
            item.ApplySizeToken(snap, r)
        End Sub

        ' The row's tooltip sits on the list item, the element that holds the keyboard focus.
        Private Sub RefreshRowToolTip(r As KitRow, snap As ListLayoutSnapshot)
            Dim item = FindOwningItem()
            If item IsNot Nothing Then item.ToolTip = RowToolTipOf(r, snap)
        End Sub

        Private Function BuildTileElement(r As KitRow, snap As ListLayoutSnapshot) As FrameworkElement
            Dim tileEdge As Integer = If(snap.Source Is Nothing, ListLayoutSnapshot.DefaultTileEdge, snap.Source.TileEdge)
            Dim edge As Double = tileEdge * Math.Max(0.5, snap.Factor)
            Dim panel As New StackPanel With {
                .Orientation = Orientation.Vertical,
                .HorizontalAlignment = HorizontalAlignment.Center,
                .VerticalAlignment = VerticalAlignment.Center,
                .Margin = New Thickness(snap.CellPadX)
            }

            Dim imageBox As New Grid With {
                .Width = edge,
                .Height = edge,
                .HorizontalAlignment = HorizontalAlignment.Center
            }
            Dim fallbackGlyph As String = If(r.Cells.FirstOrDefault(Function(c) Not String.IsNullOrEmpty(c.Glyph))?.Glyph, "content.document")
            Dim gl As New KitGlyph With {
                .GlyphId = fallbackGlyph,
                .Side = Math.Min(edge * 0.5, 32.0 * Math.Max(0.5, snap.Factor)),
                .HorizontalAlignment = HorizontalAlignment.Center,
                .VerticalAlignment = VerticalAlignment.Center
            }
            gl.SetResourceReference(FrameworkElement.StyleProperty, "Kit.TilePlaceholderGlyph")
            ProbeHint.SetAllow(gl, ProbeAllow.Decorative)
            imageBox.Children.Add(gl)

            Dim img As New Image With {
                .Width = edge,
                .Height = edge,
                .Stretch = Stretch.Uniform,
                .Visibility = Visibility.Collapsed
            }
            imageBox.Children.Add(img)
            panel.Children.Add(imageBox)

            Dim caption As String = If(snap.Source?.TileCaptionOf(r), If(r.Cells.FirstOrDefault()?.Text, r.Key))
            Dim captionTb As New TextBlock With {
                .Text = caption,
                .TextWrapping = TextWrapping.Wrap,
                .TextTrimming = TextTrimming.CharacterEllipsis,
                .TextAlignment = TextAlignment.Center,
                .MaxHeight = snap.RowHeight * 2.0,
                .Margin = New Thickness(0, 4.0 * Math.Max(0.5, snap.Factor), 0, 0)
            }
            ApplyToneForeground(captionTb, r.Tone, r.IsMarked)
            panel.Children.Add(captionTb)

            If snap.Source IsNot Nothing Then
                Dim cts As New CancellationTokenSource()
                _tileImageCts = cts
                Dim dpiPx As Integer = Math.Max(16, CInt(Math.Round(edge * VisualTreeHelper.GetDpi(Me).DpiScaleX)))
                Dim unused = LoadTileImageAsync(snap.Source, r, dpiPx, cts.Token, img, gl)
            End If

            Return panel
        End Function

        Private Async Function LoadTileImageAsync(source As IListSource, r As KitRow, sizePx As Integer,
                                                  cancel As CancellationToken, img As Image, gl As KitGlyph) As Task
            Try
                Dim loaded = Await source.ImageAsync(r, sizePx, cancel)
                If cancel.IsCancellationRequested OrElse loaded Is Nothing Then Return
                img.Source = loaded
                img.Visibility = Visibility.Visible
                gl.Visibility = Visibility.Collapsed
            Catch ex As OperationCanceledException
            Catch
            End Try
        End Function

        Private Function BuildGroupElement(r As KitRow, snap As ListLayoutSnapshot) As FrameworkElement
            Dim groupPanel As New DockPanel With {
                .LastChildFill = True,
                .VerticalAlignment = VerticalAlignment.Center,
                .Margin = New Thickness(snap.CellPadX, 0, snap.CellPadX, 0)
            }

            Dim expander As New Button With {
                .Focusable = False,
                .Background = Brushes.Transparent,
                .BorderThickness = New Thickness(0),
                .Padding = New Thickness(0),
                .VerticalAlignment = VerticalAlignment.Center,
                .Margin = New Thickness(0, 0, snap.CellPadX, 0)
            }
            expander.SetResourceReference(FrameworkElement.MinWidthProperty, "Metric.TargetMin")
            expander.SetResourceReference(FrameworkElement.MinHeightProperty, "Metric.TargetMin")
            Dim triGlyph As New TextBlock With {
                .Text = If(r.IsCollapsed, ChrW(&H25B8), ChrW(&H25BE)),
                .HorizontalAlignment = HorizontalAlignment.Center,
                .VerticalAlignment = VerticalAlignment.Center
            }
            triGlyph.SetResourceReference(TextBlock.ForegroundProperty, "Theme.TextPrimary")
            expander.Content = triGlyph
            AddHandler expander.Click, Sub(s, e)
                                           e.Handled = True
                                           snap.OnToggleGroupExpand?.Invoke(r)
                                       End Sub
            DockPanel.SetDock(expander, Dock.Left)
            groupPanel.Children.Add(expander)

            If snap.HasCheckColumn Then
                Dim cb As New CheckBox With {
                    .IsThreeState = True,
                    .IsChecked = r.IsChecked,
                    .Focusable = False,
                    .VerticalAlignment = VerticalAlignment.Center,
                    .Margin = New Thickness(0, 0, snap.CellPadX, 0)
                }
                cb.SetResourceReference(FrameworkElement.StyleProperty, "Kit.CheckBox")
                Dim onGroupToggle As RoutedEventHandler = Sub(s, e)
                                                              e.Handled = True
                                                              Dim nextVal As Boolean = Not r.IsChecked.GetValueOrDefault(False)
                                                              snap.OnToggleGroupCheck?.Invoke(r, nextVal)
                                                          End Sub
                AddHandler cb.Checked, onGroupToggle
                AddHandler cb.Unchecked, onGroupToggle
                AddHandler cb.Indeterminate, onGroupToggle
                AddHandler cb.Click, Sub(s, e) e.Handled = True
                DockPanel.SetDock(cb, Dock.Left)
                groupPanel.Children.Add(cb)
            End If

            Dim countText As New TextBlock With {
                .Text = r.GroupCount.ToString(Globalization.CultureInfo.CurrentCulture),
                .VerticalAlignment = VerticalAlignment.Center,
                .Margin = New Thickness(snap.CellPadX, 0, 0, 0)
            }
            countText.SetResourceReference(TextBlock.ForegroundProperty, "Theme.BandMuted")
            Typography.SetNumeralAlignment(countText, FontNumeralAlignment.Tabular)
            DockPanel.SetDock(countText, Dock.Right)
            groupPanel.Children.Add(countText)

            Dim captionText As New TextBlock With {
                .Text = If(r.GroupCaption, ""),
                .FontWeight = FontWeights.SemiBold,
                .VerticalAlignment = VerticalAlignment.Center,
                .TextTrimming = TextTrimming.CharacterEllipsis
            }
            captionText.SetResourceReference(TextBlock.ForegroundProperty, "Theme.TextPrimary")
            groupPanel.Children.Add(captionText)
            Return groupPanel
        End Function

        Private Function BuildCheckCell(r As KitRow, snap As ListLayoutSnapshot) As FrameworkElement
            Dim host As New Grid With {
                .VerticalAlignment = VerticalAlignment.Stretch,
                .HorizontalAlignment = HorizontalAlignment.Stretch
            }
            Dim cb As New CheckBox With {
                .IsChecked = r.IsChecked.GetValueOrDefault(False),
                .Focusable = False,
                .HorizontalAlignment = HorizontalAlignment.Center,
                .VerticalAlignment = VerticalAlignment.Center
            }
            cb.SetResourceReference(FrameworkElement.StyleProperty, "Kit.CheckBox")
            If Not String.IsNullOrEmpty(snap.CheckCaption) Then
                AutomationProperties.SetName(cb, snap.CheckCaption)
            End If
            Dim onRowToggle As RoutedEventHandler = Sub(s, e)
                                                        e.Handled = True
                                                        snap.OnToggleCheck?.Invoke(r, cb.IsChecked.GetValueOrDefault(False))
                                                    End Sub
            AddHandler cb.Checked, onRowToggle
            AddHandler cb.Unchecked, onRowToggle
            AddHandler cb.Click, Sub(s, e) e.Handled = True
            host.Children.Add(cb)
            Return host
        End Function

        Private Function BuildDataCell(r As KitRow, col As ColumnInfo, cell As KitCell, colWidth As Double,
                                       snap As ListLayoutSnapshot) As FrameworkElement
            Dim container As New Grid With {
                .VerticalAlignment = VerticalAlignment.Center,
                .Margin = New Thickness(snap.CellPadX, 0, snap.CellPadX, 0)
            }
            If col.Trim <> ColumnTrim.Wrap Then
                ProbeHint.SetAllow(container, ProbeAllow.Trim)
            End If

            Dim textVal As String = If(cell?.Text, "")
            Dim secondaryVal As String = cell?.Secondary
            Dim glyphId As String = cell?.Glyph
            Dim isLtr As Boolean = If(cell?.IsLtr, False)
            Dim tone As Tone = If(cell?.Tone, r.Tone)

            Dim hAlign As HorizontalAlignment = HorizontalAlignment.Left
            Select Case col.Align
                Case ColumnAlign.End : hAlign = HorizontalAlignment.Right
                Case ColumnAlign.Center : hAlign = HorizontalAlignment.Center
            End Select

            Dim hasGlyph As Boolean = Not String.IsNullOrEmpty(glyphId)
            If hasGlyph Then
                container.ColumnDefinitions.Add(New ColumnDefinition With {.Width = GridLength.Auto})
                container.ColumnDefinitions.Add(New ColumnDefinition With {.Width = New GridLength(1, GridUnitType.Star)})
                Dim gl As New KitGlyph With {
                    .GlyphId = glyphId,
                    .Side = snap.GlyphSide,
                    .VerticalAlignment = VerticalAlignment.Center,
                    .Margin = If(String.IsNullOrEmpty(textVal) AndAlso String.IsNullOrEmpty(secondaryVal),
                                 New Thickness(0), New Thickness(0, 0, snap.CellPadX / 2.0, 0))
                }
                ApplyToneInk(gl, tone, r.IsMarked)
                ProbeHint.SetAllow(gl, ProbeAllow.Decorative)
                Grid.SetColumn(gl, 0)
                container.Children.Add(gl)
            End If

            Dim textHost As Panel = New StackPanel With {
                .Orientation = Orientation.Vertical,
                .VerticalAlignment = VerticalAlignment.Center,
                .HorizontalAlignment = If(col.Align = ColumnAlign.Start, HorizontalAlignment.Stretch, hAlign)
            }
            If hasGlyph Then Grid.SetColumn(textHost, 1)

            Dim displayPrimary As String = textVal
            If col.Trim = ColumnTrim.Middle AndAlso Not String.IsNullOrEmpty(textVal) Then
                Dim availableWidth As Double = colWidth - snap.CellPadX * 2.0
                If hasGlyph Then availableWidth -= (snap.GlyphSide + snap.CellPadX / 2.0)
                If availableWidth > 0.0 Then
                    Dim typeface As New Typeface(TextElement.GetFontFamily(Me),
                                                 TextElement.GetFontStyle(Me),
                                                 TextElement.GetFontWeight(Me),
                                                 TextElement.GetFontStretch(Me))
                    Dim fontSize As Double = TextElement.GetFontSize(Me)
                    Dim pixelsPerDip As Double = VisualTreeHelper.GetDpi(Me).PixelsPerDip
                    Dim formattingMode As TextFormattingMode = TextOptions.GetTextFormattingMode(Me)
                    Dim effectiveFlow As FlowDirection = If(isLtr, FlowDirection.LeftToRight, FlowDirection)
                    displayPrimary = TrimMiddleToWidth(textVal, availableWidth, typeface, fontSize, pixelsPerDip,
                                                       effectiveFlow, formattingMode,
                                                       Globalization.CultureInfo.CurrentUICulture)
                End If
            End If

            ' A cell value with no right-to-left letter, or a marked value in a sentence, keeps its own order in a
            ' right-to-left list (FMSWIN-0594); the row is in its list here, so its direction is the list's.
            Dim rightToLeft As Boolean = FlowDirection = FlowDirection.RightToLeft
            Dim primaryTb As New TextBlock With {
                .VerticalAlignment = VerticalAlignment.Center,
                .HorizontalAlignment = If(col.Align = ColumnAlign.Start, HorizontalAlignment.Stretch, hAlign),
                .TextTrimming = If(col.Trim = ColumnTrim.Wrap, TextTrimming.None, TextTrimming.CharacterEllipsis),
                .TextWrapping = If(col.Trim = ColumnTrim.Wrap, TextWrapping.Wrap, TextWrapping.NoWrap)
            }
            KitBidi.DrawLine(primaryTb, displayPrimary, rightToLeft AndAlso Not isLtr)
            If isLtr Then
                primaryTb.FlowDirection = FlowDirection.LeftToRight
                If rightToLeft AndAlso col.Align = ColumnAlign.Start Then
                    primaryTb.TextAlignment = TextAlignment.Right
                ElseIf col.Align = ColumnAlign.Center Then
                    primaryTb.TextAlignment = TextAlignment.Center
                End If
            End If
            If col.Align = ColumnAlign.End Then Typography.SetNumeralAlignment(primaryTb, FontNumeralAlignment.Tabular)
            ApplyToneForeground(primaryTb, tone, r.IsMarked)
            ' APP-BEHAVIOUR rule 2 (0.16): a cell that may be cut keeps its whole value in its tooltip.
            Dim whole As String = WholeCellText(col, cell)
            If whole.Length > 0 Then container.ToolTip = whole
            If Not String.IsNullOrEmpty(textVal) AndAlso hasGlyph AndAlso String.IsNullOrEmpty(displayPrimary) Then
                AutomationProperties.SetName(container, textVal)
            End If
            If hasGlyph AndAlso String.IsNullOrEmpty(textVal) Then
                ' Glyph-only cell: expose column text or header for automation (F9).
                AutomationProperties.SetName(container, If(cell?.Text, col.Header))
            ElseIf Not String.IsNullOrEmpty(textVal) Then
                textHost.Children.Add(primaryTb)
            End If

            If Not String.IsNullOrEmpty(secondaryVal) Then
                Dim secTb As New TextBlock With {
                    .VerticalAlignment = VerticalAlignment.Center,
                    .HorizontalAlignment = If(col.Align = ColumnAlign.Start, HorizontalAlignment.Stretch, hAlign),
                    .TextTrimming = TextTrimming.CharacterEllipsis,
                    .TextWrapping = TextWrapping.NoWrap
                }
                KitBidi.DrawLine(secTb, secondaryVal, rightToLeft AndAlso Not isLtr)
                If isLtr Then
                    secTb.FlowDirection = FlowDirection.LeftToRight
                    If rightToLeft AndAlso col.Align = ColumnAlign.Start Then
                        secTb.TextAlignment = TextAlignment.Right
                    ElseIf col.Align = ColumnAlign.Center Then
                        secTb.TextAlignment = TextAlignment.Center
                    End If
                End If
                secTb.SetResourceReference(FrameworkElement.StyleProperty, "Kit.RowText.Muted")
                textHost.Children.Add(secTb)
            End If

            If textHost.Children.Count > 0 Then container.Children.Add(textHost)
            Return container
        End Function

        Private Shared Sub ApplyToneForeground(tb As TextBlock, tone As Tone, isMarked As Boolean)
            ' The keyed row-text styles: on a selected row the trigger binds Foreground to the
            ' ancestor KitListBoxItem.Foreground so the text follows the row's own selection ink
            ' (FMSWIN-0649) instead of failing the APP-STYLE section 10 4.5:1 floor on selection fills.
            If isMarked Then
                tb.SetResourceReference(FrameworkElement.StyleProperty, "Kit.RowText.Marked")
                Return
            End If
            Select Case tone
                Case Tone.Ok : tb.SetResourceReference(FrameworkElement.StyleProperty, "Kit.RowText.Ok")
                Case Tone.Info : tb.SetResourceReference(FrameworkElement.StyleProperty, "Kit.RowText.Info")
                Case Tone.Warning : tb.SetResourceReference(FrameworkElement.StyleProperty, "Kit.RowText.Warning")
                Case Tone.Danger : tb.SetResourceReference(FrameworkElement.StyleProperty, "Kit.RowText.Danger")
                Case Else
                    ' Leave unset so TextElement.Foreground inherits SelectionInk when selected!
            End Select
        End Sub

        Private Shared Sub ApplyToneInk(glyph As KitGlyph, tone As Tone, isMarked As Boolean)
            If isMarked Then
                glyph.SetResourceReference(FrameworkElement.StyleProperty, "Kit.ToneGlyph.Marked")
                Return
            End If
            ' The keyed tone-glyph styles: on a selected row the trigger clears the ink so the glyph
            ' follows the row's own selection ink (FMSWIN-0643) - the tone itself reads under the
            ' ICON-RENDER rule 3 glyph floor on the selection fills.
            Select Case tone
                Case Tone.Ok : glyph.SetResourceReference(FrameworkElement.StyleProperty, "Kit.ToneGlyph.Ok")
                Case Tone.Info : glyph.SetResourceReference(FrameworkElement.StyleProperty, "Kit.ToneGlyph.Info")
                Case Tone.Warning : glyph.SetResourceReference(FrameworkElement.StyleProperty, "Kit.ToneGlyph.Warning")
                Case Tone.Danger : glyph.SetResourceReference(FrameworkElement.StyleProperty, "Kit.ToneGlyph.Danger")
            End Select
        End Sub

        Friend Shared Function TrimMiddleToWidth(text As String, maxWidth As Double, typeface As Typeface,
                                                 fontSize As Double, pixelsPerDip As Double,
                                                 Optional flowDirection As FlowDirection = FlowDirection.LeftToRight,
                                                 Optional formattingMode As TextFormattingMode = TextFormattingMode.Display,
                                                 Optional culture As Globalization.CultureInfo = Nothing) As String
            If String.IsNullOrEmpty(text) OrElse maxWidth <= 0.0 OrElse fontSize <= 0.0 OrElse typeface Is Nothing Then Return If(text, "")
            Dim ci As Globalization.CultureInfo = If(culture, Globalization.CultureInfo.CurrentUICulture)
            Dim ppd As Double = If(pixelsPerDip > 0.0, pixelsPerDip, 1.0)
            Dim measure As Func(Of String, Double) =
                Function(s As String) As Double
                    Dim ft As New FormattedText(s, ci, flowDirection, typeface, fontSize, Brushes.Transparent,
                                                DirectCast(Nothing, NumberSubstitution), formattingMode, ppd)
                    Return ft.WidthIncludingTrailingWhitespace
                End Function

            If measure(text) <= maxWidth Then Return text
            If text.Length <= 5 Then Return text

            Dim lo As Integer = 5
            Dim hi As Integer = text.Length - 1
            Dim best As String = TrimMiddleText(text, lo)
            While lo <= hi
                Dim mid As Integer = lo + (hi - lo) \ 2
                Dim candidate As String = TrimMiddleText(text, mid)
                If measure(candidate) <= maxWidth Then
                    best = candidate
                    lo = mid + 1
                Else
                    hi = mid - 1
                End If
            End While
            Return best
        End Function

        Friend Shared Function TrimMiddleText(text As String, maxChars As Integer) As String
            If String.IsNullOrEmpty(text) OrElse maxChars < 5 OrElse text.Length <= maxChars Then Return text
            Dim arrowIdx As Integer = text.IndexOf(" -> ", StringComparison.Ordinal)
            If arrowIdx > 0 Then
                Dim leftPart As String = text.Substring(0, arrowIdx).TrimEnd()
                Dim rightPart As String = text.Substring(arrowIdx + 4).TrimStart()
                If leftPart.Length > 0 AndAlso rightPart.Length > 0 Then
                    Const sep As String = " -> "
                    Dim avail As Integer = maxChars - sep.Length
                    If avail >= 10 Then
                        Dim leftBudget As Integer
                        Dim rightBudget As Integer
                        If rightPart.Length <= avail \ 2 Then
                            rightBudget = rightPart.Length
                            leftBudget = avail - rightBudget
                        ElseIf leftPart.Length <= avail \ 2 Then
                            leftBudget = leftPart.Length
                            rightBudget = avail - leftBudget
                        Else
                            leftBudget = avail \ 2
                            rightBudget = avail - leftBudget
                        End If
                        Return TrimMiddleSingle(leftPart, leftBudget) & sep & TrimMiddleSingle(rightPart, rightBudget)
                    End If
                End If
            End If
            Return TrimMiddleSingle(text, maxChars)
        End Function

        Private Shared Function TrimMiddleSingle(text As String, maxChars As Integer) As String
            If String.IsNullOrEmpty(text) OrElse maxChars < 5 OrElse text.Length <= maxChars Then Return text
            Dim urlRootLen As Integer = UrlRootLength(text)
            If urlRootLen > 0 Then Return TrimMiddleUrl(text, urlRootLen, maxChars)
            Dim pathTrimmed As String = TryTrimMiddlePath(text, maxChars)
            If pathTrimmed IsNot Nothing Then Return pathTrimmed
            Dim keep As Integer = maxChars - 2
            Dim head As Integer = keep \ 2
            Dim tail As Integer = keep - head
            Return text.Substring(0, head) & ".." & text.Substring(text.Length - tail, tail)
        End Function

        ''' <summary>Length of "scheme://host[:port]/" (without the slash when the URL has none); 0 when the text is not a URL.</summary>
        Private Shared Function UrlRootLength(text As String) As Integer
            Dim schemeEnd As Integer = text.IndexOf("://", StringComparison.Ordinal)
            ' One letter before "://" is a drive, not a scheme.
            If schemeEnd < 2 OrElse Not Char.IsLetter(text(0)) Then Return 0
            For i As Integer = 1 To schemeEnd - 1
                If Not (Char.IsLetterOrDigit(text(i)) OrElse "+-.".IndexOf(text(i)) >= 0) Then Return 0
            Next
            Dim authorityEnd As Integer = text.IndexOfAny(New Char() {"/"c, "?"c, "#"c}, schemeEnd + 3)
            If authorityEnd < 0 Then Return text.Length
            Return If(text(authorityEnd) = "/"c, authorityEnd + 1, authorityEnd)
        End Function

        ''' <summary>
        ''' Keeps "scheme://host[:port]" and drops text after it. When the budget cannot hold the root,
        ''' the URL is cut at the end, so the host is never spliced.
        ''' </summary>
        Private Shared Function TrimMiddleUrl(text As String, rootLen As Integer, maxChars As Integer) As String
            Dim prefix As String = text.Substring(0, rootLen)
            Dim rest As String = text.Substring(rootLen)
            ' A slash inside the query or fragment is not a path separator.
            Dim pathEnd As Integer = rest.IndexOfAny(New Char() {"?"c, "#"c})
            If pathEnd < 0 Then pathEnd = rest.Length
            Dim lastSlash As Integer = If(pathEnd >= 2, rest.LastIndexOf("/"c, pathEnd - 2), -1)
            Dim lead As String = If(lastSlash >= 0, "../", "")
            Dim leaf As String = rest.Substring(lastSlash + 1)

            Dim room As Integer = maxChars - prefix.Length - lead.Length
            If lead.Length > 0 AndAlso leaf.Length <= room Then Return prefix & lead & leaf
            If room >= 5 AndAlso leaf.Length > room Then
                Dim keepLeaf As Integer = room - 2
                Dim head As Integer = keepLeaf \ 2
                Dim tail As Integer = keepLeaf - head
                Return prefix & lead & leaf.Substring(0, head) & ".." & leaf.Substring(leaf.Length - tail, tail)
            End If
            Return text.Substring(0, maxChars - 2) & ".."
        End Function

        Private Shared Function TryTrimMiddlePath(text As String, maxChars As Integer) As String
            Dim sepIdx As Integer = Math.Max(text.LastIndexOf("\"c), text.LastIndexOf("/"c))
            If sepIdx <= 0 OrElse sepIdx >= text.Length - 1 Then Return Nothing
            Dim sepChar As Char = text(sepIdx)

            Dim rootLen As Integer = 0
            If text.Length >= 3 AndAlso Char.IsLetter(text(0)) AndAlso text(1) = ":"c AndAlso (text(2) = "\"c OrElse text(2) = "/"c) Then
                rootLen = 3
            ElseIf text.StartsWith("\\", StringComparison.Ordinal) Then
                Dim s1 As Integer = text.IndexOf("\"c, 2)
                If s1 > 2 Then
                    Dim s2 As Integer = text.IndexOf("\"c, s1 + 1)
                    If s2 > s1 Then rootLen = s2 + 1 Else rootLen = s1 + 1
                End If
            ElseIf text(0) = "/"c Then
                rootLen = 1
            Else
                Dim firstSep As Integer = text.IndexOf(sepChar)
                If firstSep > 0 AndAlso firstSep < sepIdx Then rootLen = firstSep + 1
            End If

            If rootLen <= 0 OrElse rootLen > sepIdx Then Return Nothing

            Dim prefix As String = text.Substring(0, rootLen)
            Dim leafWithSep As String = text.Substring(sepIdx)
            Dim compact As String = prefix & ".." & leafWithSep
            If compact.Length <= maxChars Then Return compact

            Dim leaf As String = text.Substring(sepIdx + 1)
            Dim leafRoom As Integer = maxChars - prefix.Length - 3
            If leafRoom >= 5 Then
                Dim keepLeaf As Integer = leafRoom - 2
                Dim lHead As Integer = keepLeaf \ 2
                Dim lTail As Integer = keepLeaf - lHead
                Return prefix & ".." & sepChar & leaf.Substring(0, lHead) & ".." & leaf.Substring(leaf.Length - lTail, lTail)
            End If
            Return Nothing
        End Function

        Protected Overrides Function MeasureOverride(availableSize As Size) As Size
            Dim snap = Layout
            Dim r = Row
            If snap Is Nothing OrElse r Is Nothing Then Return New Size(0, 0)

            If snap.Presentation = ListPresentation.Tiles OrElse snap.Presentation = ListPresentation.Compact Then
                If InternalChildren.Count > 0 Then
                    InternalChildren(0).Measure(availableSize)
                    Return New Size(If(Double.IsInfinity(availableSize.Width), InternalChildren(0).DesiredSize.Width, availableSize.Width),
                                    If(Double.IsInfinity(availableSize.Height), InternalChildren(0).DesiredSize.Height, availableSize.Height))
                End If
                Return New Size(0, 0)
            End If

            Dim rowH As Double = Math.Max(1.0, snap.RowHeightFor(r))
            If r.IsGroup Then
                If InternalChildren.Count > 0 Then
                    InternalChildren(0).Measure(New Size(availableSize.Width, rowH))
                End If
                Dim totalW As Double = ComputeTotalWidth(snap)
                Return New Size(If(Double.IsInfinity(availableSize.Width), totalW, Math.Max(totalW, availableSize.Width)), rowH)
            End If

            Dim childIdx As Integer = 0
            Dim x As Double = 0.0
            If snap.HasCheckColumn AndAlso childIdx < InternalChildren.Count Then
                InternalChildren(childIdx).Measure(New Size(snap.CheckColumnWidth, rowH))
                x += snap.CheckColumnWidth
                childIdx += 1
            End If
            For i As Integer = 0 To snap.Widths.Length - 1
                Dim w = snap.Widths(i)
                If w.Left OrElse w.Width <= 0 Then Continue For
                If childIdx >= InternalChildren.Count Then Exit For
                InternalChildren(childIdx).Measure(New Size(w.Width, rowH))
                x += w.Width
                childIdx += 1
            Next
            Return New Size(x, rowH)
        End Function

        Protected Overrides Function ArrangeOverride(finalSize As Size) As Size
            Dim snap = Layout
            Dim r = Row
            If snap Is Nothing OrElse r Is Nothing Then Return finalSize

            If snap.Presentation = ListPresentation.Tiles OrElse snap.Presentation = ListPresentation.Compact Then
                If InternalChildren.Count > 0 Then
                    InternalChildren(0).Arrange(New Rect(0, 0, finalSize.Width, finalSize.Height))
                End If
                Return finalSize
            End If

            Dim h As Double = finalSize.Height
            If r.IsGroup Then
                If InternalChildren.Count > 0 Then
                    InternalChildren(0).Arrange(New Rect(0, 0, finalSize.Width, h))
                End If
                Return finalSize
            End If

            Dim childIdx As Integer = 0
            Dim x As Double = 0.0
            If snap.HasCheckColumn AndAlso childIdx < InternalChildren.Count Then
                InternalChildren(childIdx).Arrange(New Rect(x, 0, snap.CheckColumnWidth, h))
                x += snap.CheckColumnWidth
                childIdx += 1
            End If
            For i As Integer = 0 To snap.Widths.Length - 1
                Dim w = snap.Widths(i)
                If w.Left OrElse w.Width <= 0 Then Continue For
                If childIdx >= InternalChildren.Count Then Exit For
                InternalChildren(childIdx).Arrange(New Rect(x, 0, w.Width, h))
                x += w.Width
                childIdx += 1
            Next
            Return finalSize
        End Function

        Private Shared Function ComputeTotalWidth(snap As ListLayoutSnapshot) As Double
            Dim total As Double = If(snap.HasCheckColumn, snap.CheckColumnWidth, 0.0)
            For i As Integer = 0 To snap.Widths.Length - 1
                If Not snap.Widths(i).Left Then total += snap.Widths(i).Width
            Next
            Return total
        End Function

    End Class

    ''' <summary>Virtualizing ListBox over KitRow with recycling, pixel scrolling and alternating rows.</summary>
    Friend NotInheritable Class KitListBox
        Inherits ListBox

        Public Shared ReadOnly LayoutProperty As DependencyProperty =
            DependencyProperty.Register(NameOf(Layout), GetType(ListLayoutSnapshot), GetType(KitListBox),
                                        New FrameworkPropertyMetadata(Nothing))

        Public Shared ReadOnly LayoutRevisionProperty As DependencyProperty =
            DependencyProperty.Register(NameOf(LayoutRevision), GetType(Integer), GetType(KitListBox),
                                        New FrameworkPropertyMetadata(0))

        Friend Property Layout As ListLayoutSnapshot
            Get
                Return TryCast(GetValue(LayoutProperty), ListLayoutSnapshot)
            End Get
            Set(value As ListLayoutSnapshot)
                SetValue(LayoutProperty, value)
            End Set
        End Property

        Friend Property LayoutRevision As Integer
            Get
                Return CInt(GetValue(LayoutRevisionProperty))
            End Get
            Set(value As Integer)
                SetValue(LayoutRevisionProperty, value)
            End Set
        End Property

        Friend Property IsListFocusedVisual As Boolean = True
        Friend Event ContainerPrepared As Action(Of KitRow)
        Friend Event ContainerCleared As Action(Of KitRow)

        Friend Sub New()
            AlternationCount = 2
            HorizontalContentAlignment = HorizontalAlignment.Stretch
            VerticalContentAlignment = VerticalAlignment.Stretch
            BorderThickness = New Thickness(0)
            Padding = New Thickness(0)
            SetResourceReference(StyleProperty, "Kit.ListBoxStyle")
            SetResourceReference(ItemContainerStyleProperty, "Kit.ListRowStyle")
            VirtualizingPanel.SetIsVirtualizing(Me, True)
            VirtualizingPanel.SetVirtualizationMode(Me, VirtualizationMode.Recycling)
            VirtualizingPanel.SetScrollUnit(Me, ScrollUnit.Pixel)
            VirtualizingPanel.SetCacheLength(Me, New VirtualizationCacheLength(1, 1))
            VirtualizingPanel.SetCacheLengthUnit(Me, VirtualizationCacheLengthUnit.Page)
            ScrollViewer.SetCanContentScroll(Me, True)
            ScrollViewer.SetHorizontalScrollBarVisibility(Me, ScrollBarVisibility.Disabled)
            ScrollViewer.SetVerticalScrollBarVisibility(Me, ScrollBarVisibility.Auto)
            AddHandler IsKeyboardFocusWithinChanged, AddressOf OnListKeyboardFocusWithinChanged
        End Sub

        Protected Overrides Sub OnSelectionChanged(e As SelectionChangedEventArgs)
            MyBase.OnSelectionChanged(e)
            DismissOpenToolTips()
        End Sub

        Protected Overrides Sub OnPreviewKeyDown(e As KeyEventArgs)
            DismissOpenToolTips()
            MyBase.OnPreviewKeyDown(e)
        End Sub

        Private Sub OnListKeyboardFocusWithinChanged(sender As Object, e As DependencyPropertyChangedEventArgs)
            DismissOpenToolTips()
        End Sub

        Friend Sub DismissOpenToolTips()
            DismissOpenToolTipsFor(Me)
        End Sub

        ''' <summary>Closes any open WPF ToolTip whose PlacementTarget belongs to <paramref name="scope"/> so hover
        ''' tooltips do not stay floating over rows after selection or focus changes (FMSWIN-1067).</summary>
        Friend Shared Sub DismissOpenToolTipsFor(scope As DependencyObject)
            If scope Is Nothing Then Return
            For Each obj As Object In PresentationSource.CurrentSources
                Dim source As PresentationSource = TryCast(obj, PresentationSource)
                Dim root As Visual = source?.RootVisual
                If root Is Nothing OrElse Not Object.ReferenceEquals(root.Dispatcher, scope.Dispatcher) Then Continue For
                Dim tip As ToolTip = If(TryCast(root, ToolTip), FindVisualChild(Of ToolTip)(root))
                If tip Is Nothing OrElse Not tip.IsOpen Then Continue For
                Dim target As DependencyObject = TryCast(tip.PlacementTarget, DependencyObject)
                If target IsNot Nothing AndAlso IsSameOrDescendant(target, scope) Then
                    tip.IsOpen = False
                End If
            Next
        End Sub

        Private Shared Function IsSameOrDescendant(node As DependencyObject, ancestor As DependencyObject) As Boolean
            Dim cur As DependencyObject = node
            While cur IsNot Nothing
                If Object.ReferenceEquals(cur, ancestor) Then Return True
                Dim visualParent As DependencyObject = Nothing
                If TypeOf cur Is Visual OrElse TypeOf cur Is Media3D.Visual3D Then
                    visualParent = VisualTreeHelper.GetParent(cur)
                End If
                cur = If(visualParent, LogicalTreeHelper.GetParent(cur))
            End While
            Return False
        End Function

        Protected Overrides Function GetContainerForItemOverride() As DependencyObject
            Return New KitListBoxItem()
        End Function

        Protected Overrides Function IsItemItsOwnContainerOverride(item As Object) As Boolean
            Return TypeOf item Is KitListBoxItem
        End Function

        Protected Overrides Sub PrepareContainerForItemOverride(element As DependencyObject, item As Object)
            MyBase.PrepareContainerForItemOverride(element, item)
            Dim container = TryCast(element, KitListBoxItem)
            Dim row = TryCast(item, KitRow)
            If container Is Nothing OrElse row Is Nothing Then Return
            Dim snap = Layout
            container.IsGroupRow = row.IsGroup
            container.ShowRowRule = If(snap?.RowRule, False)
            container.IsListFocused = IsListFocusedVisual
            container.IsMarkedRow = row.IsMarked
            container.GroupToggleAction = snap?.OnToggleGroupExpand
            If snap IsNot Nothing Then
                If snap.Presentation = ListPresentation.Tiles Then
                    container.Height = Double.NaN
                ElseIf snap.Presentation = ListPresentation.Details Then
                    container.Height = snap.RowHeightFor(row)
                Else
                    container.Height = snap.RowHeight
                End If
            End If
            container.ApplySizeToken(snap, row)
            Dim name As String
            If row.IsGroup Then
                name = If(row.GroupCaption, "") & " (" & row.GroupCount.ToString(Globalization.CultureInfo.CurrentCulture) & ")"
            Else
                name = If(row.Cells.FirstOrDefault()?.Text, row.Key)
            End If
            AutomationProperties.SetName(container, name)
            AutomationProperties.SetAutomationId(container, row.Key)
            ' APP-BEHAVIOUR rule 2 (0.16): cut user data is reachable without a pointer. The focused row answers
            ' Ctrl+Shift+F10, the Windows key of a tooltip, and stays quiet while the keyboard only moves over rows.
            container.ToolTip = KitRowPresenter.RowToolTipOf(row, snap)
            ToolTipService.SetShowsToolTipOnKeyboardFocus(container, False)
            RaiseEvent ContainerPrepared(row)
        End Sub

        Protected Overrides Sub ClearContainerForItemOverride(element As DependencyObject, item As Object)
            Dim row = TryCast(item, KitRow)
            If row IsNot Nothing Then RaiseEvent ContainerCleared(row)
            MyBase.ClearContainerForItemOverride(element, item)
        End Sub

        Friend Sub RefreshContainerStates()
            Dim snap = Layout
            For i As Integer = 0 To Items.Count - 1
                Dim container = TryCast(ItemContainerGenerator.ContainerFromIndex(i), KitListBoxItem)
                If container Is Nothing Then Continue For
                Dim row = TryCast(Items(i), KitRow)
                container.IsListFocused = IsListFocusedVisual
                If snap IsNot Nothing Then
                    If snap.Presentation = ListPresentation.Tiles Then
                        container.Height = Double.NaN
                    ElseIf snap.Presentation = ListPresentation.Details AndAlso row IsNot Nothing Then
                        container.Height = snap.RowHeightFor(row)
                    Else
                        container.Height = snap.RowHeight
                    End If
                    container.ShowRowRule = snap.RowRule AndAlso snap.Presentation = ListPresentation.Details
                    container.ApplySizeToken(snap, row)
                End If
                If row IsNot Nothing Then
                    container.IsMarkedRow = row.IsMarked
                    container.IsGroupRow = row.IsGroup
                End If
            Next
        End Sub

        Friend Sub ApplyPresentation(presentation As ListPresentation, factor As Double, rowHeight As Double)
            Dim f As Double = Math.Max(0.5, factor)
            If Layout IsNot Nothing Then
                Layout.Presentation = presentation
                Layout.Factor = f
            End If
            If presentation = ListPresentation.Details Then
                Dim factory As New FrameworkElementFactory(GetType(VirtualizingStackPanel))
                factory.SetValue(VirtualizingPanel.IsVirtualizingProperty, True)
                factory.SetValue(VirtualizingPanel.VirtualizationModeProperty, VirtualizationMode.Recycling)
                ItemsPanel = New ItemsPanelTemplate(factory)
                ScrollViewer.SetHorizontalScrollBarVisibility(Me, ScrollBarVisibility.Disabled)
                ScrollViewer.SetVerticalScrollBarVisibility(Me, ScrollBarVisibility.Auto)
            ElseIf presentation = ListPresentation.Compact Then
                Dim factory As New FrameworkElementFactory(GetType(KitTilePanel))
                factory.SetValue(KitTilePanel.ModeProperty, ListPresentation.Compact)
                factory.SetValue(KitTilePanel.CellWidthProperty, Math.Min(320.0 * f, 240.0 * f))
                factory.SetValue(KitTilePanel.CellHeightProperty, Math.Max(16.0, rowHeight))
                ItemsPanel = New ItemsPanelTemplate(factory)
                ScrollViewer.SetHorizontalScrollBarVisibility(Me, ScrollBarVisibility.Auto)
                ScrollViewer.SetVerticalScrollBarVisibility(Me, ScrollBarVisibility.Disabled)
            Else
                Dim factory As New FrameworkElementFactory(GetType(KitTilePanel))
                factory.SetValue(KitTilePanel.ModeProperty, ListPresentation.Tiles)
                Dim tileEdge As Integer = If(Layout?.Source Is Nothing, ListLayoutSnapshot.DefaultTileEdge, Layout.Source.TileEdge)
                factory.SetValue(KitTilePanel.CellWidthProperty, (tileEdge + 24.0) * f)
                factory.SetValue(KitTilePanel.CellHeightProperty, (tileEdge + 40.0) * f)
                ItemsPanel = New ItemsPanelTemplate(factory)
                ScrollViewer.SetHorizontalScrollBarVisibility(Me, ScrollBarVisibility.Disabled)
                ScrollViewer.SetVerticalScrollBarVisibility(Me, ScrollBarVisibility.Auto)
            End If
            LayoutRevision += 1
            RefreshContainerStates()
        End Sub

        Friend Function CountRealizedContainers() As Integer
            Dim count As Integer = 0
            For i As Integer = 0 To Items.Count - 1
                If ItemContainerGenerator.ContainerFromIndex(i) IsNot Nothing Then count += 1
            Next
            Return count
        End Function

        Friend Function FindScrollViewer() As ScrollViewer
            Return FindVisualChild(Of ScrollViewer)(Me)
        End Function

        Friend Shared Function FindVisualChild(Of T As DependencyObject)(root As DependencyObject) As T
            If root Is Nothing Then Return Nothing
            Dim count As Integer = VisualTreeHelper.GetChildrenCount(root)
            For i As Integer = 0 To count - 1
                Dim child = VisualTreeHelper.GetChild(root, i)
                Dim typed = TryCast(child, T)
                If typed IsNot Nothing Then Return typed
                Dim nested = FindVisualChild(Of T)(child)
                If nested IsNot Nothing Then Return nested
            Next
            Return Nothing
        End Function

    End Class

End Namespace
