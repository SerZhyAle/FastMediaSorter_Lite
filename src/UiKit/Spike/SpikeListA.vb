Imports System.Collections.ObjectModel
Imports System.ComponentModel
Imports System.Windows
Imports System.Windows.Controls
Imports System.Windows.Data
Imports System.Windows.Media

Namespace Spike

    ''' <summary>List candidate A: ListView + GridView with proportional column layout.</summary>
    Friend NotInheritable Class SpikeListA
        Implements ISpikeListBody

        Private ReadOnly _model As SpikeListModel
        Private ReadOnly _host As Global.Fms.UiKit.Host.IKitHost
        Private ReadOnly _lv As ListView
        Private ReadOnly _gv As GridView
        Private _items As ObservableCollection(Of SpikeRowItem)
        Private _editing As Boolean

        Public Sub New(model As SpikeListModel, host As Global.Fms.UiKit.Host.IKitHost)
            _model = model
            _host = host
            _gv = New GridView()
            Dim m As Double = Math.Max(0.5, host.Metrics().Factor)

            For Each col As SpikeColumn In model.Columns
                Dim tbFactory As New FrameworkElementFactory(GetType(TextBlock))
                tbFactory.SetBinding(TextBlock.TextProperty, New Binding("Cells[" & col.Id & "]"))
                tbFactory.SetValue(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis)
                Dim gvc As New GridViewColumn With {
                    .Header = If(col.Caption IsNot Nothing, Global.Fms.UiKit.Host.KitText.PlainText(col.Caption.Invoke()), col.Id),
                    .Width = col.MinWidth * m,
                    .CellTemplate = New DataTemplate With {.VisualTree = tbFactory}
                }
                _gv.Columns.Add(gvc)
            Next

            _lv = New ListView With {
                .View = _gv,
                .SelectionMode = If(model.MultiSelect, SelectionMode.Extended, SelectionMode.Single),
                .BorderThickness = New Thickness(1)
            }
            _lv.SetResourceReference(Control.BackgroundProperty, "Theme.SurfaceRaised")
            _lv.SetResourceReference(Control.ForegroundProperty, "Theme.TextPrimary")
            _lv.SetResourceReference(Control.BorderBrushProperty, "Theme.Border")
            VirtualizingPanel.SetIsVirtualizing(_lv, True)
            VirtualizingPanel.SetVirtualizationMode(_lv, VirtualizationMode.Recycling)
            VirtualizingPanel.SetScrollUnit(_lv, ScrollUnit.Pixel)
            VirtualizingPanel.SetIsVirtualizingWhenGrouping(_lv, True)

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
                _lv.GroupStyle.Add(gs)
            End If

            AddHandler _lv.SizeChanged, Sub(s, e) ResizeColumns(e.NewSize.Width, m)
            AddHandler _lv.SelectionChanged, Sub(s, e) RaiseEvent SelectionChanged(Me, EventArgs.Empty)
            AddHandler _lv.MouseDoubleClick, Sub(s, e) RaiseEvent RowActivated(Me, EventArgs.Empty)
        End Sub

        Private Sub ResizeColumns(totalWidth As Double, m As Double)
            If totalWidth <= 40 OrElse _gv.Columns.Count = 0 Then Return
            Dim avail As Double = Math.Max(0, totalWidth - 24.0)
            Dim minSum As Double = 0.0
            Dim weightSum As Double = 0.0
            For Each c As SpikeColumn In _model.Columns
                minSum += c.MinWidth * m
                weightSum += Math.Max(0.0, c.Weight)
            Next
            Dim extra As Double = Math.Max(0.0, avail - minSum)
            For i As Integer = 0 To _model.Columns.Count - 1
                Dim c As SpikeColumn = _model.Columns(i)
                Dim share As Double = If(weightSum > 0, extra * (Math.Max(0.0, c.Weight) / weightSum), 0.0)
                _gv.Columns(i).Width = c.MinWidth * m + share
            Next
        End Sub

        Public ReadOnly Property Element As FrameworkElement Implements ISpikeListBody.Element
            Get
                Return _lv
            End Get
        End Property

        Public ReadOnly Property SelectedItems As IReadOnlyList(Of SpikeRowItem) Implements ISpikeListBody.SelectedItems
            Get
                Dim list As New List(Of SpikeRowItem)()
                For Each o As Object In _lv.SelectedItems
                    Dim item As SpikeRowItem = TryCast(o, SpikeRowItem)
                    If item IsNot Nothing Then list.Add(item)
                Next
                Return list
            End Get
        End Property

        Public ReadOnly Property RealizedRowCount As Integer Implements ISpikeListBody.RealizedRowCount
            Get
                Dim count As Integer = 0
                For i As Integer = 0 To _lv.Items.Count - 1
                    If _lv.ItemContainerGenerator.ContainerFromIndex(i) IsNot Nothing Then count += 1
                Next
                Return count
            End Get
        End Property

        Public Sub Bind(items As ObservableCollection(Of SpikeRowItem), view As ICollectionView) Implements ISpikeListBody.Bind
            _items = items
            _lv.ItemsSource = view
        End Sub

        Public Sub SelectKeys(keys As HashSet(Of String)) Implements ISpikeListBody.SelectKeys
            If _items Is Nothing Then Return
            _lv.SelectedItems.Clear()
            For Each item As SpikeRowItem In _items
                If keys.Contains(item.Key) Then _lv.SelectedItems.Add(item)
            Next
        End Sub

        Public Sub ScrollToFraction(fraction As Double) Implements ISpikeListBody.ScrollToFraction
            If _items Is Nothing OrElse _items.Count = 0 Then Return
            Dim sv As ScrollViewer = FindScrollViewer(_lv)
            If sv IsNot Nothing AndAlso sv.ScrollableHeight > 0 Then
                sv.ScrollToVerticalOffset(sv.ScrollableHeight * fraction)
            Else
                Dim idx As Integer = Math.Min(_items.Count - 1, Math.Max(0, CInt(Math.Floor((_items.Count - 1) * fraction))))
                _lv.ScrollIntoView(_items(idx))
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
