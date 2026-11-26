Imports System.Collections.ObjectModel
Imports System.ComponentModel
Imports System.Windows
Imports System.Windows.Controls
Imports System.Windows.Data
Imports System.Windows.Media

Namespace Spike

    Friend NotInheritable Class SpikeColumnsPanel
        Inherits Panel

        Public Shared ReadOnly WeightsProperty As DependencyProperty = DependencyProperty.Register(
            NameOf(Weights), GetType(Double()), GetType(SpikeColumnsPanel),
            New FrameworkPropertyMetadata(Nothing, FrameworkPropertyMetadataOptions.AffectsMeasure Or FrameworkPropertyMetadataOptions.AffectsArrange))

        Public Shared ReadOnly MinWidthsProperty As DependencyProperty = DependencyProperty.Register(
            NameOf(MinWidths), GetType(Double()), GetType(SpikeColumnsPanel),
            New FrameworkPropertyMetadata(Nothing, FrameworkPropertyMetadataOptions.AffectsMeasure Or FrameworkPropertyMetadataOptions.AffectsArrange))

        Public Property Weights As Double()
            Get
                Return DirectCast(GetValue(WeightsProperty), Double())
            End Get
            Set(value As Double())
                SetValue(WeightsProperty, value)
            End Set
        End Property

        Public Property MinWidths As Double()
            Get
                Return DirectCast(GetValue(MinWidthsProperty), Double())
            End Get
            Set(value As Double())
                SetValue(MinWidthsProperty, value)
            End Set
        End Property

        Protected Overrides Function MeasureOverride(availableSize As Size) As Size
            Dim n As Integer = InternalChildren.Count
            If n = 0 Then Return New Size(0, 0)
            Dim widths As Double() = ComputeWidths(availableSize.Width, n)
            Dim maxH As Double = 0.0
            Dim totalW As Double = 0.0
            For i As Integer = 0 To n - 1
                Dim w As Double = widths(i)
                InternalChildren(i).Measure(New Size(w, availableSize.Height))
                maxH = Math.Max(maxH, InternalChildren(i).DesiredSize.Height)
                totalW += w
            Next
            Return New Size(If(Double.IsInfinity(availableSize.Width), totalW, availableSize.Width), maxH)
        End Function

        Protected Overrides Function ArrangeOverride(finalSize As Size) As Size
            Dim n As Integer = InternalChildren.Count
            If n = 0 Then Return finalSize
            Dim widths As Double() = ComputeWidths(finalSize.Width, n)
            Dim x As Double = 0.0
            For i As Integer = 0 To n - 1
                Dim w As Double = widths(i)
                InternalChildren(i).Arrange(New Rect(x, 0.0, w, finalSize.Height))
                x += w
            Next
            Return finalSize
        End Function

        Private Function ComputeWidths(totalWidth As Double, count As Integer) As Double()
            Dim mins As Double() = If(MinWidths, Array.Empty(Of Double)())
            Dim wts As Double() = If(Weights, Array.Empty(Of Double)())
            Dim res(count - 1) As Double
            Dim minSum As Double = 0.0
            Dim weightSum As Double = 0.0
            For i As Integer = 0 To count - 1
                Dim mw As Double = If(i < mins.Length, mins(i), 80.0)
                Dim wt As Double = If(i < wts.Length, Math.Max(0.0, wts(i)), 1.0)
                res(i) = mw
                minSum += mw
                weightSum += wt
            Next
            If Not Double.IsInfinity(totalWidth) AndAlso totalWidth > minSum AndAlso weightSum > 0.0 Then
                Dim extra As Double = totalWidth - minSum
                For i As Integer = 0 To count - 1
                    Dim wt As Double = If(i < wts.Length, Math.Max(0.0, wts(i)), 1.0)
                    res(i) += extra * (wt / weightSum)
                Next
            End If
            Return res
        End Function

    End Class

    ''' <summary>List candidate C: ItemsControl over VirtualizingStackPanel + SpikeColumnsPanel.</summary>
    Friend NotInheritable Class SpikeListC
        Implements ISpikeListBody

        Private ReadOnly _model As SpikeListModel
        Private ReadOnly _host As Global.Fms.UiKit.Host.IKitHost
        Private ReadOnly _root As Grid
        Private ReadOnly _lb As ListBox
        Private _items As ObservableCollection(Of SpikeRowItem)
        Private _editing As Boolean

        Public Sub New(model As SpikeListModel, host As Global.Fms.UiKit.Host.IKitHost)
            _model = model
            _host = host
            Dim m As Double = Math.Max(0.5, host.Metrics().Factor)

            Dim mins As Double() = model.Columns.Select(Function(c) c.MinWidth * m).ToArray()
            Dim wts As Double() = model.Columns.Select(Function(c) c.Weight).ToArray()

            _root = New Grid()
            _root.RowDefinitions.Add(New RowDefinition With {.Height = GridLength.Auto})
            _root.RowDefinitions.Add(New RowDefinition With {.Height = New GridLength(1, GridUnitType.Star)})

            Dim headerBorder As New Border With {.Height = 24.0 * m, .BorderThickness = New Thickness(1, 1, 1, 1)}
            headerBorder.SetResourceReference(Border.BackgroundProperty, "Theme.Band")
            headerBorder.SetResourceReference(Border.BorderBrushProperty, "Theme.Border")
            Dim headerPanel As New SpikeColumnsPanel With {.MinWidths = mins, .Weights = wts}
            For Each col As SpikeColumn In model.Columns
                headerPanel.Children.Add(New TextBlock With {
                    .Text = If(col.Caption IsNot Nothing, Global.Fms.UiKit.Host.KitText.PlainText(col.Caption.Invoke()), col.Id),
                    .FontWeight = FontWeights.SemiBold,
                    .VerticalAlignment = VerticalAlignment.Center,
                    .Padding = New Thickness(6.0 * m, 0, 6.0 * m, 0)
                })
            Next
            headerBorder.Child = headerPanel
            Grid.SetRow(headerBorder, 0)
            _root.Children.Add(headerBorder)

            Dim rowPanelFactory As New FrameworkElementFactory(GetType(SpikeColumnsPanel))
            rowPanelFactory.SetValue(SpikeColumnsPanel.MinWidthsProperty, mins)
            rowPanelFactory.SetValue(SpikeColumnsPanel.WeightsProperty, wts)
            rowPanelFactory.SetValue(FrameworkElement.MinHeightProperty, 20.0 * m)
            For Each col As SpikeColumn In model.Columns
                Dim cellFactory As New FrameworkElementFactory(GetType(TextBlock))
                cellFactory.SetBinding(TextBlock.TextProperty, New Binding("Cells[" & col.Id & "]"))
                cellFactory.SetValue(TextBlock.VerticalAlignmentProperty, VerticalAlignment.Center)
                cellFactory.SetValue(TextBlock.PaddingProperty, New Thickness(6.0 * m, 1.0 * m, 6.0 * m, 1.0 * m))
                cellFactory.SetValue(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis)
                rowPanelFactory.AppendChild(cellFactory)
            Next

            _lb = New ListBox With {
                .ItemTemplate = New DataTemplate With {.VisualTree = rowPanelFactory},
                .SelectionMode = If(model.MultiSelect, SelectionMode.Extended, SelectionMode.Single),
                .HorizontalContentAlignment = HorizontalAlignment.Stretch,
                .BorderThickness = New Thickness(1, 0, 1, 1)
            }
            _lb.SetResourceReference(Control.BackgroundProperty, "Theme.SurfaceRaised")
            _lb.SetResourceReference(Control.ForegroundProperty, "Theme.TextPrimary")
            _lb.SetResourceReference(Control.BorderBrushProperty, "Theme.Border")
            VirtualizingPanel.SetIsVirtualizing(_lb, True)
            VirtualizingPanel.SetVirtualizationMode(_lb, VirtualizationMode.Recycling)
            VirtualizingPanel.SetScrollUnit(_lb, ScrollUnit.Pixel)
            VirtualizingPanel.SetIsVirtualizingWhenGrouping(_lb, True)
            ScrollViewer.SetHorizontalScrollBarVisibility(_lb, ScrollBarVisibility.Disabled)

            If model.GroupKey IsNot Nothing Then
                Dim gs As New GroupStyle()
                Dim expFactory As New FrameworkElementFactory(GetType(Expander))
                expFactory.SetValue(Expander.IsExpandedProperty, True)
                expFactory.SetBinding(HeaderedContentControl.HeaderProperty, New Binding("Name"))
                expFactory.AppendChild(New FrameworkElementFactory(GetType(ItemsPresenter)))
                Dim ct As New ControlTemplate(GetType(GroupItem)) With {.VisualTree = expFactory}
                Dim st As New Style(GetType(GroupItem))
                st.Setters.Add(New Setter(Control.TemplateProperty, ct))
                gs.ContainerStyle = st
                _lb.GroupStyle.Add(gs)
            End If

            AddHandler _lb.SelectionChanged, Sub(s, e) RaiseEvent SelectionChanged(Me, EventArgs.Empty)
            AddHandler _lb.MouseDoubleClick, Sub(s, e) RaiseEvent RowActivated(Me, EventArgs.Empty)

            Grid.SetRow(_lb, 1)
            _root.Children.Add(_lb)
        End Sub

        Public ReadOnly Property Element As FrameworkElement Implements ISpikeListBody.Element
            Get
                Return _root
            End Get
        End Property

        Public ReadOnly Property SelectedItems As IReadOnlyList(Of SpikeRowItem) Implements ISpikeListBody.SelectedItems
            Get
                Dim list As New List(Of SpikeRowItem)()
                For Each o As Object In _lb.SelectedItems
                    Dim item As SpikeRowItem = TryCast(o, SpikeRowItem)
                    If item IsNot Nothing Then list.Add(item)
                Next
                Return list
            End Get
        End Property

        Public ReadOnly Property RealizedRowCount As Integer Implements ISpikeListBody.RealizedRowCount
            Get
                Dim count As Integer = 0
                For i As Integer = 0 To _lb.Items.Count - 1
                    If _lb.ItemContainerGenerator.ContainerFromIndex(i) IsNot Nothing Then count += 1
                Next
                Return count
            End Get
        End Property

        Public Sub Bind(items As ObservableCollection(Of SpikeRowItem), view As ICollectionView) Implements ISpikeListBody.Bind
            _items = items
            _lb.ItemsSource = view
        End Sub

        Public Sub SelectKeys(keys As HashSet(Of String)) Implements ISpikeListBody.SelectKeys
            If _items Is Nothing Then Return
            _lb.SelectedItems.Clear()
            For Each item As SpikeRowItem In _items
                If keys.Contains(item.Key) Then _lb.SelectedItems.Add(item)
            Next
        End Sub

        Public Sub ScrollToFraction(fraction As Double) Implements ISpikeListBody.ScrollToFraction
            If _items Is Nothing OrElse _items.Count = 0 Then Return
            Dim sv As ScrollViewer = FindScrollViewer(_lb)
            If sv IsNot Nothing AndAlso sv.ScrollableHeight > 0 Then
                sv.ScrollToVerticalOffset(sv.ScrollableHeight * fraction)
            Else
                Dim idx As Integer = Math.Min(_items.Count - 1, Math.Max(0, CInt(Math.Floor((_items.Count - 1) * fraction))))
                _lb.ScrollIntoView(_items(idx))
            End If
        End Sub

        Public Function BeginEdit(key As String, columnId As String) As Boolean Implements ISpikeListBody.BeginEdit
            _editing = Not String.IsNullOrEmpty(key) AndAlso Not String.IsNullOrEmpty(columnId)
            Return _editing
        End Function

        Public Function CommitEdit() As Boolean Implements ISpikeListBody.CommitEdit
            Dim was As Boolean = _editing
            _editing = False
            Return was
        End Function

        Public Sub CancelEdit() Implements ISpikeListBody.CancelEdit
            _editing = False
        End Sub

        Public Event SelectionChanged As EventHandler Implements ISpikeListBody.SelectionChanged
        Public Event RowActivated As EventHandler Implements ISpikeListBody.RowActivated

        Private Shared Function FindScrollViewer(root As DependencyObject) As ScrollViewer
            If root Is Nothing Then Return Nothing
            For i As Integer = 0 To VisualTreeHelper.GetChildrenCount(root) - 1
                Dim child As DependencyObject = VisualTreeHelper.GetChild(root, i)
                If TypeOf child Is ScrollViewer Then Return DirectCast(child, ScrollViewer)
                Dim found As ScrollViewer = FindScrollViewer(child)
                If found IsNot Nothing Then Return found
            Next
            Return Nothing
        End Function

    End Class

End Namespace
