Imports System.Collections.Specialized
Imports System.Windows
Imports System.Windows.Controls
Imports System.Windows.Controls.Primitives
Imports System.Windows.Media
Imports Fms.UiKit.Model

Namespace Lists

    ''' <summary>Virtualizing panel for equal-sized Tiles (vertical) and Compact (horizontal column-flow)
    ''' presentations. Realizes only items in view plus one buffer row/column on each side.</summary>
    Friend NotInheritable Class KitTilePanel
        Inherits VirtualizingPanel
        Implements IScrollInfo

        Public Shared ReadOnly ModeProperty As DependencyProperty =
            DependencyProperty.Register(NameOf(Mode), GetType(ListPresentation), GetType(KitTilePanel),
                                        New FrameworkPropertyMetadata(ListPresentation.Tiles, FrameworkPropertyMetadataOptions.AffectsMeasure))

        Public Shared ReadOnly CellWidthProperty As DependencyProperty =
            DependencyProperty.Register(NameOf(CellWidth), GetType(Double), GetType(KitTilePanel),
                                        New FrameworkPropertyMetadata(120.0, FrameworkPropertyMetadataOptions.AffectsMeasure))

        Public Shared ReadOnly CellHeightProperty As DependencyProperty =
            DependencyProperty.Register(NameOf(CellHeight), GetType(Double), GetType(KitTilePanel),
                                        New FrameworkPropertyMetadata(136.0, FrameworkPropertyMetadataOptions.AffectsMeasure))

        Private _extent As New Size(0, 0)
        Private _viewport As New Size(0, 0)
        Private _offset As New Point(0, 0)
        Private _scrollOwner As ScrollViewer

        Public Property Mode As ListPresentation
            Get
                Return CType(GetValue(ModeProperty), ListPresentation)
            End Get
            Set(value As ListPresentation)
                SetValue(ModeProperty, value)
            End Set
        End Property

        Public Property CellWidth As Double
            Get
                Return CDbl(GetValue(CellWidthProperty))
            End Get
            Set(value As Double)
                SetValue(CellWidthProperty, value)
            End Set
        End Property

        Public Property CellHeight As Double
            Get
                Return CDbl(GetValue(CellHeightProperty))
            End Get
            Set(value As Double)
                SetValue(CellHeightProperty, value)
            End Set
        End Property

        Public Property CanVerticallyScroll As Boolean Implements IScrollInfo.CanVerticallyScroll
        Public Property CanHorizontallyScroll As Boolean Implements IScrollInfo.CanHorizontallyScroll

        Public ReadOnly Property ExtentWidth As Double Implements IScrollInfo.ExtentWidth
            Get
                Return _extent.Width
            End Get
        End Property

        Public ReadOnly Property ExtentHeight As Double Implements IScrollInfo.ExtentHeight
            Get
                Return _extent.Height
            End Get
        End Property

        Public ReadOnly Property ViewportWidth As Double Implements IScrollInfo.ViewportWidth
            Get
                Return _viewport.Width
            End Get
        End Property

        Public ReadOnly Property ViewportHeight As Double Implements IScrollInfo.ViewportHeight
            Get
                Return _viewport.Height
            End Get
        End Property

        Public ReadOnly Property HorizontalOffset As Double Implements IScrollInfo.HorizontalOffset
            Get
                Return _offset.X
            End Get
        End Property

        Public ReadOnly Property VerticalOffset As Double Implements IScrollInfo.VerticalOffset
            Get
                Return _offset.Y
            End Get
        End Property

        Public Property ScrollOwner As ScrollViewer Implements IScrollInfo.ScrollOwner
            Get
                Return _scrollOwner
            End Get
            Set(value As ScrollViewer)
                _scrollOwner = value
            End Set
        End Property

        Protected Overrides Sub OnItemsChanged(sender As Object, args As ItemsChangedEventArgs)
            ' A change to a row with no container on screen reports no child, at position -1.
            If args.ItemUICount > 0 Then
                Select Case args.Action
                    Case NotifyCollectionChangedAction.Remove, NotifyCollectionChangedAction.Replace
                        RemoveInternalChildRange(args.Position.Index, args.ItemUICount)
                    Case NotifyCollectionChangedAction.Move
                        RemoveInternalChildRange(args.OldPosition.Index, args.ItemUICount)
                End Select
            End If
            InvalidateMeasure()
        End Sub

        Protected Overrides Function MeasureOverride(availableSize As Size) As Size
            Dim owner As ItemsControl = ItemsControl.GetItemsOwner(Me)
            Dim itemCount As Integer = If(owner IsNot Nothing, owner.Items.Count, 0)
            Dim cw As Double = Math.Max(24.0, CellWidth)
            Dim ch As Double = Math.Max(16.0, CellHeight)

            Dim vpW As Double = If(Double.IsInfinity(availableSize.Width) OrElse availableSize.Width <= 0, Math.Max(cw, _viewport.Width), availableSize.Width)
            Dim vpH As Double = If(Double.IsInfinity(availableSize.Height) OrElse availableSize.Height <= 0, Math.Max(ch, _viewport.Height), availableSize.Height)

            Dim firstIdx As Integer = 0
            Dim lastIdx As Integer = -1

            If Mode = ListPresentation.Compact Then
                Dim rowsPerCol As Integer = Math.Max(1, CInt(Math.Floor(vpH / ch)))
                Dim totalCols As Integer = If(itemCount = 0, 0, CInt(Math.Ceiling(itemCount / CDbl(rowsPerCol))))
                UpdateScrollInfo(New Size(vpW, vpH), New Size(totalCols * cw, vpH))

                If itemCount > 0 Then
                    Dim firstCol As Integer = Math.Max(0, CInt(Math.Floor(_offset.X / cw)) - 1)
                    Dim lastCol As Integer = Math.Min(totalCols - 1, CInt(Math.Floor((_offset.X + vpW) / cw)) + 1)
                    firstIdx = firstCol * rowsPerCol
                    lastIdx = Math.Min(itemCount - 1, ((lastCol + 1) * rowsPerCol) - 1)
                End If
            Else
                Dim colsPerRow As Integer = Math.Max(1, CInt(Math.Floor(vpW / cw)))
                Dim totalRows As Integer = If(itemCount = 0, 0, CInt(Math.Ceiling(itemCount / CDbl(colsPerRow))))
                UpdateScrollInfo(New Size(vpW, vpH), New Size(vpW, totalRows * ch))

                If itemCount > 0 Then
                    Dim firstRow As Integer = Math.Max(0, CInt(Math.Floor(_offset.Y / ch)) - 1)
                    Dim lastRow As Integer = Math.Min(totalRows - 1, CInt(Math.Floor((_offset.Y + vpH) / ch)) + 1)
                    firstIdx = firstRow * colsPerRow
                    lastIdx = Math.Min(itemCount - 1, ((lastRow + 1) * colsPerRow) - 1)
                End If
            End If

            Dim children = InternalChildren
            Dim generator As IItemContainerGenerator = ItemContainerGenerator
            If generator Is Nothing Then
                Return New Size(vpW, vpH)
            End If

            If itemCount = 0 OrElse lastIdx < firstIdx Then
                CleanUpOutsideRange(-1, -1, generator)
                Return New Size(vpW, vpH)
            End If

            Dim startPos As GeneratorPosition = generator.GeneratorPositionFromIndex(firstIdx)
            Dim childIndex As Integer = If(startPos.Offset = 0, startPos.Index, startPos.Index + 1)

            Using generator.StartAt(startPos, GeneratorDirection.Forward, True)
                For itemIndex As Integer = firstIdx To lastIdx
                    Dim newlyRealized As Boolean = False
                    Dim child = TryCast(generator.GenerateNext(newlyRealized), UIElement)
                    If child Is Nothing Then Exit For
                    If newlyRealized Then
                        If childIndex >= children.Count Then
                            AddInternalChild(child)
                        Else
                            InsertInternalChild(childIndex, child)
                        End If
                        generator.PrepareItemContainer(child)
                    End If
                    child.Measure(New Size(cw, ch))
                    childIndex += 1
                Next
            End Using

            CleanUpOutsideRange(firstIdx, lastIdx, generator)
            Return New Size(vpW, vpH)
        End Function

        Protected Overrides Function ArrangeOverride(finalSize As Size) As Size
            Dim cw As Double = Math.Max(24.0, CellWidth)
            Dim ch As Double = Math.Max(16.0, CellHeight)
            Dim generator As IItemContainerGenerator = ItemContainerGenerator
            If generator Is Nothing Then Return finalSize

            If Mode = ListPresentation.Compact Then
                Dim rowsPerCol As Integer = Math.Max(1, CInt(Math.Floor(Math.Max(ch, finalSize.Height) / ch)))
                For i As Integer = 0 To InternalChildren.Count - 1
                    Dim itemIdx As Integer = generator.IndexFromGeneratorPosition(New GeneratorPosition(i, 0))
                    If itemIdx < 0 Then Continue For
                    Dim col As Integer = itemIdx \ rowsPerCol
                    Dim row As Integer = itemIdx Mod rowsPerCol
                    Dim x As Double = (col * cw) - _offset.X
                    Dim y As Double = row * ch
                    InternalChildren(i).Arrange(New Rect(x, y, cw, ch))
                Next
            Else
                Dim colsPerRow As Integer = Math.Max(1, CInt(Math.Floor(Math.Max(cw, finalSize.Width) / cw)))
                For i As Integer = 0 To InternalChildren.Count - 1
                    Dim itemIdx As Integer = generator.IndexFromGeneratorPosition(New GeneratorPosition(i, 0))
                    If itemIdx < 0 Then Continue For
                    Dim row As Integer = itemIdx \ colsPerRow
                    Dim col As Integer = itemIdx Mod colsPerRow
                    Dim x As Double = col * cw
                    Dim y As Double = (row * ch) - _offset.Y
                    InternalChildren(i).Arrange(New Rect(x, y, cw, ch))
                Next
            End If

            Return finalSize
        End Function

        Private Sub CleanUpOutsideRange(firstIdx As Integer, lastIdx As Integer, generator As IItemContainerGenerator)
            For i As Integer = InternalChildren.Count - 1 To 0 Step -1
                Dim pos As New GeneratorPosition(i, 0)
                Dim itemIdx As Integer = generator.IndexFromGeneratorPosition(pos)
                If itemIdx < firstIdx OrElse itemIdx > lastIdx Then
                    generator.Remove(pos, 1)
                    RemoveInternalChildRange(i, 1)
                End If
            Next
        End Sub

        Private Sub UpdateScrollInfo(viewport As Size, extent As Size)
            Dim changed As Boolean = (_viewport <> viewport) OrElse (_extent <> extent)
            _viewport = viewport
            _extent = extent
            Dim maxX As Double = Math.Max(0.0, _extent.Width - _viewport.Width)
            Dim maxY As Double = Math.Max(0.0, _extent.Height - _viewport.Height)
            If _offset.X > maxX Then _offset.X = maxX
            If _offset.Y > maxY Then _offset.Y = maxY
            If changed Then _scrollOwner?.InvalidateScrollInfo()
        End Sub

        Public Sub LineUp() Implements IScrollInfo.LineUp
            SetVerticalOffset(_offset.Y - CellHeight)
        End Sub

        Public Sub LineDown() Implements IScrollInfo.LineDown
            SetVerticalOffset(_offset.Y + CellHeight)
        End Sub

        Public Sub LineLeft() Implements IScrollInfo.LineLeft
            SetHorizontalOffset(_offset.X - CellWidth)
        End Sub

        Public Sub LineRight() Implements IScrollInfo.LineRight
            SetHorizontalOffset(_offset.X + CellWidth)
        End Sub

        Public Sub PageUp() Implements IScrollInfo.PageUp
            SetVerticalOffset(_offset.Y - _viewport.Height)
        End Sub

        Public Sub PageDown() Implements IScrollInfo.PageDown
            SetVerticalOffset(_offset.Y + _viewport.Height)
        End Sub

        Public Sub PageLeft() Implements IScrollInfo.PageLeft
            SetHorizontalOffset(_offset.X - _viewport.Width)
        End Sub

        Public Sub PageRight() Implements IScrollInfo.PageRight
            SetHorizontalOffset(_offset.X + _viewport.Width)
        End Sub

        Public Sub MouseWheelUp() Implements IScrollInfo.MouseWheelUp
            If Mode = ListPresentation.Compact Then LineLeft() Else LineUp()
        End Sub

        Public Sub MouseWheelDown() Implements IScrollInfo.MouseWheelDown
            If Mode = ListPresentation.Compact Then LineRight() Else LineDown()
        End Sub

        Public Sub MouseWheelLeft() Implements IScrollInfo.MouseWheelLeft
            LineLeft()
        End Sub

        Public Sub MouseWheelRight() Implements IScrollInfo.MouseWheelRight
            LineRight()
        End Sub

        Public Sub SetHorizontalOffset(offset As Double) Implements IScrollInfo.SetHorizontalOffset
            Dim clamped As Double = Math.Max(0.0, Math.Min(Math.Max(0.0, _extent.Width - _viewport.Width), offset))
            If Math.Abs(clamped - _offset.X) < 0.01 Then Return
            _offset.X = clamped
            InvalidateMeasure()
            _scrollOwner?.InvalidateScrollInfo()
        End Sub

        Public Sub SetVerticalOffset(offset As Double) Implements IScrollInfo.SetVerticalOffset
            Dim clamped As Double = Math.Max(0.0, Math.Min(Math.Max(0.0, _extent.Height - _viewport.Height), offset))
            If Math.Abs(clamped - _offset.Y) < 0.01 Then Return
            _offset.Y = clamped
            InvalidateMeasure()
            _scrollOwner?.InvalidateScrollInfo()
        End Sub

        Public Function MakeVisible(visual As Visual, rectangle As Rect) As Rect Implements IScrollInfo.MakeVisible
            If visual Is Nothing OrElse Not IsAncestorOf(visual) Then Return rectangle
            Dim generator As IItemContainerGenerator = ItemContainerGenerator
            If generator Is Nothing Then Return rectangle

            ' Climb to the direct child of this panel, then map it to its item index.
            Dim node As DependencyObject = visual
            While node IsNot Nothing AndAlso Not Object.ReferenceEquals(VisualTreeHelper.GetParent(node), Me)
                node = VisualTreeHelper.GetParent(node)
            End While
            Dim child As UIElement = TryCast(node, UIElement)
            If child Is Nothing Then Return rectangle
            Dim childIdx As Integer = InternalChildren.IndexOf(child)
            If childIdx < 0 Then Return rectangle
            Dim itemIdx As Integer = generator.IndexFromGeneratorPosition(New GeneratorPosition(childIdx, 0))
            If itemIdx >= 0 Then ScrollIndexIntoView(itemIdx, alignToStart:=False)
            Return rectangle
        End Function

        ''' <summary>Finds the tile panel inside a list box (first match in the visual tree), or Nothing.</summary>
        Friend Shared Function FindIn(root As DependencyObject) As KitTilePanel
            If root Is Nothing Then Return Nothing
            Dim count As Integer = VisualTreeHelper.GetChildrenCount(root)
            For i As Integer = 0 To count - 1
                Dim child As DependencyObject = VisualTreeHelper.GetChild(root, i)
                Dim hit As KitTilePanel = TryCast(child, KitTilePanel)
                If hit IsNot Nothing Then Return hit
                hit = FindIn(child)
                If hit IsNot Nothing Then Return hit
            Next
            Return Nothing
        End Function

        ''' <summary>Scrolls so the cell of item idx is visible, using this panel's own layout (items per row or
        ''' per column and the cell extent). alignToStart puts the cell at the viewport start.</summary>
        Friend Sub ScrollIndexIntoView(idx As Integer, alignToStart As Boolean)
            If idx < 0 Then Return
            Dim cw As Double = Math.Max(24.0, CellWidth)
            Dim ch As Double = Math.Max(16.0, CellHeight)
            If Mode = ListPresentation.Compact Then
                Dim rowsPerCol As Integer = Math.Max(1, CInt(Math.Floor(Math.Max(ch, _viewport.Height) / ch)))
                Dim left As Double = (idx \ rowsPerCol) * cw
                If alignToStart OrElse left < _offset.X Then
                    SetHorizontalOffset(left)
                ElseIf left + cw > _offset.X + _viewport.Width AndAlso _viewport.Width > 0 Then
                    SetHorizontalOffset(left + cw - _viewport.Width)
                End If
            Else
                Dim colsPerRow As Integer = Math.Max(1, CInt(Math.Floor(Math.Max(cw, _viewport.Width) / cw)))
                Dim top As Double = (idx \ colsPerRow) * ch
                If alignToStart OrElse top < _offset.Y Then
                    SetVerticalOffset(top)
                ElseIf top + ch > _offset.Y + _viewport.Height AndAlso _viewport.Height > 0 Then
                    SetVerticalOffset(top + ch - _viewport.Height)
                End If
            End If
        End Sub

    End Class

End Namespace
