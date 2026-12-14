Imports System.Windows
Imports System.Windows.Controls
Imports System.Windows.Input
Imports Sza.UiKit.Controls
Imports Sza.UiKit.Host
Imports Sza.UiKit.Model

Namespace Lists

    ''' <summary>Divider resize, double-click auto-fit, and header drag reorder for ColumnSizing.User.</summary>
    Friend NotInheritable Class HeaderDrag

        Private ReadOnly _list As KitList
        Private ReadOnly _header As ListHeader
        Private _draggingResize As Boolean
        Private _resizeColumnId As String
        Private _resizeStartX As Double
        Private _resizeStartWidth As Double
        Private _reorderColumnId As String
        Private _reorderStartPoint As Point

        Friend Sub New(list As KitList, header As ListHeader)
            If list Is Nothing Then Throw New ArgumentNullException(NameOf(list))
            If header Is Nothing Then Throw New ArgumentNullException(NameOf(header))
            _list = list
            _header = header
            _header.AttachCellDragHook = AddressOf AttachCell
        End Sub

        ''' <summary>Resizes a column by deltaPixels and stores the resulting width in logical units (pixels / M).</summary>
        Friend Sub ResizeByPixels(columnId As String, deltaPixels As Double)
            If _list.Spec.Sizing <> ColumnSizing.User Then Return
            Dim col = _list.VisibleColumns.FirstOrDefault(Function(c) String.Equals(c.Id, columnId, StringComparison.Ordinal))
            If col Is Nothing Then Return
            Dim idx As Integer = -1
            For i As Integer = 0 To _list.VisibleColumns.Count - 1
                If String.Equals(_list.VisibleColumns(i).Id, columnId, StringComparison.Ordinal) Then
                    idx = i
                    Exit For
                End If
            Next
            Dim factor As Double = Math.Max(0.5, If(_list.Host?.Metrics()?.Factor, 1.0))
            Dim curPx As Double = If(idx >= 0 AndAlso idx < _list.ColumnWidths.Length, _list.ColumnWidths(idx).Width, col.MinWidth * factor)
            Dim nextPx As Double = Math.Max(_list.HeaderMinPixels(col, factor), curPx + deltaPixels)
            Dim units As Double = nextPx / factor
            _list.StateStore.SetWidth(columnId, units)
        End Sub

        ''' <summary>Double-click fit: sizes the column to its content in view and stores units.</summary>
        Friend Sub AutoFitColumn(columnId As String)
            If _list.Spec.Sizing <> ColumnSizing.User Then Return
            Dim col = _list.VisibleColumns.FirstOrDefault(Function(c) String.Equals(c.Id, columnId, StringComparison.Ordinal))
            If col Is Nothing Then Return
            Dim factor As Double = Math.Max(0.5, If(_list.Host?.Metrics()?.Factor, 1.0))
            Dim contentPx As Double = _list.EstimateColumnContentPixels(col, factor)
            _list.StateStore.SetWidth(columnId, Math.Max(_list.HeaderMinPixels(col, factor), contentPx) / factor)
        End Sub

        ''' <summary>Reorders visible columns by moving columnId to targetIndex.</summary>
        Friend Sub ReorderColumn(columnId As String, targetIndex As Integer)
            If _list.Spec.Sizing <> ColumnSizing.User Then Return
            Dim order = _list.StateStore.VisibleColumns().ToList()
            Dim curIdx As Integer = order.FindIndex(Function(id) String.Equals(id, columnId, StringComparison.Ordinal))
            If curIdx < 0 Then Return
            Dim clamped As Integer = Math.Max(0, Math.Min(order.Count - 1, targetIndex))
            If curIdx = clamped Then Return
            order.RemoveAt(curIdx)
            order.Insert(clamped, columnId)
            _list.StateStore.SetOrder(order)
        End Sub

        Private Sub AttachCell(header As ListHeader, btn As Button, col As ColumnInfo, divider As Border)
            If _list.Spec.Sizing <> ColumnSizing.User Then Return

            divider.Cursor = Cursors.SizeWE
            AddHandler divider.MouseLeftButtonDown,
                Sub(s, e)
                    If e.ClickCount = 2 Then
                        e.Handled = True
                        AutoFitColumn(col.Id)
                        Return
                    End If
                    _draggingResize = True
                    _resizeColumnId = col.Id
                    _resizeStartX = e.GetPosition(_header).X
                    Dim idx As Integer = _list.VisibleColumns.ToList().FindIndex(Function(c) String.Equals(c.Id, col.Id, StringComparison.Ordinal))
                    _resizeStartWidth = If(idx >= 0 AndAlso idx < _list.ColumnWidths.Length, _list.ColumnWidths(idx).Width, col.MinWidth)
                    divider.CaptureMouse()
                    e.Handled = True
                End Sub

            AddHandler divider.MouseMove,
                Sub(s, e)
                    If Not _draggingResize OrElse Not String.Equals(_resizeColumnId, col.Id, StringComparison.Ordinal) Then Return
                    Dim delta As Double = e.GetPosition(_header).X - _resizeStartX
                    Dim factor As Double = Math.Max(0.5, If(_list.Host?.Metrics()?.Factor, 1.0))
                    Dim nextPx As Double = Math.Max(_list.HeaderMinPixels(col, factor), _resizeStartWidth + delta)
                    ' Live apply only; the state is written once on mouse up.
                    _list.StateStore.SetWidth(col.Id, nextPx / factor, persist:=False)
                    e.Handled = True
                End Sub

            AddHandler divider.MouseLeftButtonUp,
                Sub(s, e)
                    If Not _draggingResize Then Return
                    _draggingResize = False
                    divider.ReleaseMouseCapture()
                    _list.StateStore.Flush()
                    e.Handled = True
                End Sub

            AddHandler btn.PreviewMouseLeftButtonDown,
                Sub(s, e)
                    _reorderColumnId = col.Id
                    _reorderStartPoint = e.GetPosition(_header)
                End Sub

            AddHandler btn.PreviewMouseLeftButtonUp,
                Sub(s, e)
                    If String.IsNullOrEmpty(_reorderColumnId) Then Return
                    Dim endPt = e.GetPosition(_header)
                    If Math.Abs(endPt.X - _reorderStartPoint.X) > 20.0 Then
                        Dim targetIdx As Integer = FindColumnIndexAtX(endPt.X)
                        If targetIdx >= 0 Then ReorderColumn(_reorderColumnId, targetIdx)
                    End If
                    _reorderColumnId = Nothing
                End Sub
        End Sub

        Private Function FindColumnIndexAtX(x As Double) As Integer
            Dim cursor As Double = If(_list.Source.HasCheckColumn, _list.LayoutSnapshot.CheckColumnWidth, 0.0)
            For i As Integer = 0 To _list.ColumnWidths.Length - 1
                If _list.ColumnWidths(i).Left Then Continue For
                cursor += _list.ColumnWidths(i).Width
                If x <= cursor Then Return i
            Next
            Return Math.Max(0, _list.VisibleColumns.Count - 1)
        End Function

    End Class

End Namespace
