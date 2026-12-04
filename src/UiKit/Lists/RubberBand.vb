Imports System.Windows
Imports System.Windows.Controls
Imports System.Windows.Documents
Imports System.Windows.Input
Imports System.Windows.Media
Imports Sza.UiKit.Controls

Namespace Lists

    ''' <summary>Rubber-band selection over empty space of a multi-select KitList.</summary>
    Friend NotInheritable Class RubberBand

        Private ReadOnly _list As KitList
        Private ReadOnly _listBox As KitListBox
        Private _dragging As Boolean
        Private _pending As Boolean
        Private _startPoint As Point
        Private _adorner As BandAdorner
        Private _adornerLayer As AdornerLayer
        Private _additive As Boolean

        Friend Sub New(list As KitList, listBox As KitListBox)
            If list Is Nothing Then Throw New ArgumentNullException(NameOf(list))
            If listBox Is Nothing Then Throw New ArgumentNullException(NameOf(listBox))
            _list = list
            _listBox = listBox
            AddHandler _listBox.PreviewMouseLeftButtonDown, AddressOf OnMouseDown
            AddHandler _listBox.PreviewMouseMove, AddressOf OnMouseMove
            AddHandler _listBox.PreviewMouseLeftButtonUp, AddressOf OnMouseUp
        End Sub

        Friend Sub SelectRect(rect As Rect, additive As Boolean)
            Dim hits As New List(Of String)()
            If additive Then hits.AddRange(_list.Selection.Keys)

            For i As Integer = 0 To _list.Core.Rows.Count - 1
                Dim row = _list.Core.Rows(i)
                If row.IsGroup Then Continue For
                Dim container = TryCast(_listBox.ItemContainerGenerator.ContainerFromIndex(i), FrameworkElement)
                If container Is Nothing Then Continue For
                Dim pt = container.TransformToAncestor(_listBox).Transform(New Point(0, 0))
                Dim itemRect As New Rect(pt, New Size(container.ActualWidth, container.ActualHeight))
                If itemRect.IntersectsWith(rect) Then
                    hits.Add(row.Key)
                End If
            Next

            _list.Selection.[Select](hits)
        End Sub

        Private Sub OnMouseDown(sender As Object, e As MouseButtonEventArgs)
            If Not _list.Spec.RubberBand OrElse Not _list.Spec.MultiSelect Then Return
            ' Start rubber band only on empty space (not directly on a row item).
            Dim source = TryCast(e.OriginalSource, DependencyObject)
            If FindAncestorItem(source) IsNot Nothing Then Return
            ' A press on a scroll bar (thumb, track or arrow) belongs to the scroll bar.
            If IsInsideScrollBar(source) Then Return
            _pending = True
            _startPoint = e.GetPosition(_listBox)
            _additive = (Keyboard.Modifiers And ModifierKeys.Control) <> 0
        End Sub

        Private Sub BeginBand()
            _pending = False
            _dragging = True
            _adornerLayer = AdornerLayer.GetAdornerLayer(_listBox)
            If _adornerLayer IsNot Nothing Then
                _adorner = New BandAdorner(_listBox)
                _adornerLayer.Add(_adorner)
            End If
            _listBox.CaptureMouse()
        End Sub

        Private Sub OnMouseMove(sender As Object, e As MouseEventArgs)
            Dim current = e.GetPosition(_listBox)
            If _pending Then
                If e.LeftButton <> MouseButtonState.Pressed Then
                    _pending = False
                    Return
                End If
                ' The band starts only after the system drag threshold, so a plain click selects nothing.
                If Math.Abs(current.X - _startPoint.X) < SystemParameters.MinimumHorizontalDragDistance AndAlso
                   Math.Abs(current.Y - _startPoint.Y) < SystemParameters.MinimumVerticalDragDistance Then Return
                BeginBand()
            End If
            If Not _dragging Then Return
            Dim rect As New Rect(_startPoint, current)
            If _adorner IsNot Nothing Then _adorner.Update(rect)
            SelectRect(rect, _additive)
        End Sub

        Private Sub OnMouseUp(sender As Object, e As MouseButtonEventArgs)
            _pending = False
            If Not _dragging Then Return
            _dragging = False
            _listBox.ReleaseMouseCapture()
            If _adornerLayer IsNot Nothing AndAlso _adorner IsNot Nothing Then
                _adornerLayer.Remove(_adorner)
            End If
            _adorner = Nothing
            _adornerLayer = Nothing
        End Sub

        Private Shared Function IsInsideScrollBar(node As DependencyObject) As Boolean
            Dim cur = node
            While cur IsNot Nothing
                If TypeOf cur Is Primitives.ScrollBar Then Return True
                If TypeOf cur Is KitListBox Then Return False
                cur = If(TypeOf cur Is Visual, VisualTreeHelper.GetParent(cur), LogicalTreeHelper.GetParent(cur))
            End While
            Return False
        End Function

        Private Shared Function FindAncestorItem(node As DependencyObject) As KitListBoxItem
            Dim cur = node
            While cur IsNot Nothing
                Dim item = TryCast(cur, KitListBoxItem)
                If item IsNot Nothing Then Return item
                cur = VisualTreeHelper.GetParent(cur)
            End While
            Return Nothing
        End Function

        Private NotInheritable Class BandAdorner
            Inherits Adorner

            Private _rect As Rect

            Friend Sub New(adornedElement As UIElement)
                MyBase.New(adornedElement)
                IsHitTestVisible = False
            End Sub

            Friend Sub Update(rect As Rect)
                _rect = rect
                InvalidateVisual()
            End Sub

            Protected Overrides Sub OnRender(drawingContext As DrawingContext)
                If _rect.IsEmpty Then Return
                Dim stroke = TryCast(TryFindResource("Theme.SelectionFill"), Brush)
                Dim fill = TryCast(TryFindResource("Theme.SurfaceSelected"), Brush)
                Dim pen As New Pen(If(stroke, Brushes.SteelBlue), 1.0)
                drawingContext.DrawRectangle(fill, pen, _rect)
            End Sub
        End Class

    End Class

End Namespace
