Imports System.Windows
Imports System.Windows.Controls
Imports System.Windows.Media
Imports Sza.UiKit.Model

Namespace Rows

    Friend NotInheritable Class FlowRule

        Private Sub New()
        End Sub

        ''' <summary>How many columns a width gives: 1 .. 3.</summary>
        Friend Shared Function Columns(available As Double, columnMin As Double, gap As Double, rowCount As Integer) As Integer
            If Double.IsInfinity(available) OrElse Double.IsNaN(available) OrElse columnMin <= 0.0 OrElse rowCount <= 0 Then Return 1
            Dim fit As Integer = CInt(Math.Floor((available + gap) / (columnMin + gap)))
            Return Math.Max(1, Math.Min(3, Math.Min(fit, rowCount)))
        End Function

        ''' <summary>Rows per column, down then across: the first columns take the remainder.</summary>
        Friend Shared Function Split(rowCount As Integer, columns As Integer) As Integer()
            Dim safeCols As Integer = Math.Max(1, columns)
            Dim perColumn(safeCols - 1) As Integer
            For i As Integer = 0 To safeCols - 1
                perColumn(i) = rowCount \ safeCols + If(i < rowCount Mod safeCols, 1, 0)
            Next
            Return perColumn
        End Function

        Friend Shared Function ColumnWidth(available As Double, columns As Integer, gap As Double) As Double
            Dim safeCols As Integer = Math.Max(1, columns)
            Return (available - gap * (safeCols - 1)) / safeCols
        End Function

    End Class

    Friend Class FlowRowsPanel
        Inherits Panel

        Public Shared ReadOnly FlowProperty As DependencyProperty =
            DependencyProperty.Register(NameOf(Flow), GetType(GroupFlow), GetType(FlowRowsPanel),
                                        New FrameworkPropertyMetadata(GroupFlow.Auto, FrameworkPropertyMetadataOptions.AffectsMeasure))

        Public Property Flow As GroupFlow
            Get
                Return CType(GetValue(FlowProperty), GroupFlow)
            End Get
            Set(value As GroupFlow)
                SetValue(FlowProperty, value)
            End Set
        End Property

        Private _columns As Integer = 1
        Private _columnWidth As Double
        Private _gap As Double
        Private _tallestColumn As Double

        Friend ReadOnly Property ComputedColumns As Integer
            Get
                Return _columns
            End Get
        End Property

        ''' <summary>Logical column index (0 .. ComputedColumns - 1) of a descendant in down-then-across flow order, or -1.</summary>
        Friend Function ColumnIndexOf(descendant As DependencyObject) As Integer
            If descendant Is Nothing OrElse _columns <= 1 Then Return -1
            Dim cur As DependencyObject = descendant
            While cur IsNot Nothing
                Dim parent As DependencyObject = VisualTreeHelper.GetParent(cur)
                If Object.ReferenceEquals(parent, Me) Then
                    Dim direct As UIElement = TryCast(cur, UIElement)
                    If direct Is Nothing Then Return -1
                    Dim rows As List(Of UIElement) = ShownChildren()
                    Dim rowIndex As Integer = rows.IndexOf(direct)
                    If rowIndex < 0 Then Return -1
                    Dim perCol As Integer() = FlowRule.Split(rows.Count, _columns)
                    Dim offset As Integer = 0
                    For c As Integer = 0 To perCol.Length - 1
                        offset += perCol(c)
                        If rowIndex < offset Then Return c
                    Next
                    Return -1
                End If
                cur = parent
            End While
            Return -1
        End Function

        Protected Overrides Function MeasureOverride(available As Size) As Size
            Dim hidden As List(Of UIElement) = Nothing
            Dim rows As List(Of UIElement) = PartitionChildren(hidden)
            If hidden IsNot Nothing Then
                Dim zero As New Size(0.0, 0.0)
                For Each child As UIElement In hidden
                    child.Measure(zero)
                Next
            End If
            _columns = 1
            _gap = Metric("Metric.FlowGap", 24.0)

            If Flow = GroupFlow.Auto AndAlso rows.Count >= 2 AndAlso Not Double.IsInfinity(available.Width) Then
                Dim settingRows As List(Of SettingRow) = rows.Select(Function(el) UnwrapSettingRow(el)).ToList()
                If settingRows.All(Function(r) r IsNot Nothing) Then
                    Dim allChecks As Boolean = settingRows.All(Function(r) r.IsCheckOrRadio)
                    Dim columnMin As Double = Metric(If(allChecks, "Metric.FlowColumnChecks", "Metric.FlowColumnEditors"), If(allChecks, 300.0, 520.0))
                    Dim wanted As Integer = FlowRule.Columns(available.Width, columnMin, _gap, rows.Count)
                    If wanted >= 2 Then
                        Dim width As Double = FlowRule.ColumnWidth(available.Width, wanted, _gap)
                        If settingRows.All(Function(r) r.IsShortAt(width)) Then
                            _columns = wanted
                            _columnWidth = width
                        End If
                    End If
                End If
            End If

            If _columns = 1 Then _columnWidth = available.Width
            Grid.SetIsSharedSizeScope(Me, _columns > 1)
            SettingRow.SetCaptionLimit(Me, If(_columns > 1, CObj(_columnWidth * 0.4), DependencyProperty.UnsetValue))

            Return MeasureColumns(rows, FlowRule.Split(rows.Count, _columns), available.Width)
        End Function

        Protected Overrides Function ArrangeOverride(finalSize As Size) As Size
            Dim hidden As List(Of UIElement) = Nothing
            Dim rows As List(Of UIElement) = PartitionChildren(hidden)
            If hidden IsNot Nothing Then
                Dim emptyRect As New Rect(0.0, 0.0, 0.0, 0.0)
                For Each child As UIElement In hidden
                    child.Arrange(emptyRect)
                Next
            End If
            If rows.Count = 0 Then Return finalSize

            Dim perCol As Integer() = FlowRule.Split(rows.Count, _columns)
            Dim colW As Double = If(_columns = 1, finalSize.Width, FlowRule.ColumnWidth(finalSize.Width, _columns, _gap))
            Dim idx As Integer = 0
            Dim maxH As Double = 0.0

            For c As Integer = 0 To _columns - 1
                Dim x As Double = c * (colW + _gap)
                Dim y As Double = 0.0
                For r As Integer = 0 To perCol(c) - 1
                    If idx >= rows.Count Then Exit For
                    Dim child As UIElement = rows(idx)
                    idx += 1
                    Dim h As Double = child.DesiredSize.Height
                    child.Arrange(New Rect(x, y, Math.Max(0.0, colW), h))
                    y += h
                Next
                If y > maxH Then maxH = y
            Next

            _tallestColumn = maxH
            Return New Size(finalSize.Width, Math.Max(maxH, 0.0))
        End Function

        Protected Overrides Sub OnRender(dc As DrawingContext)
            MyBase.OnRender(dc)
            If _columns <= 1 OrElse _tallestColumn <= 0.0 Then Return
            Dim brush As Brush = TryCast(TryFindResource("Theme.BorderDim"), Brush)
            If brush Is Nothing AndAlso Application.Current IsNot Nothing Then
                brush = TryCast(Application.Current.TryFindResource("Theme.BorderDim"), Brush)
            End If
            If brush Is Nothing Then Return
            Dim thickness As Double = Math.Max(1.0, Metric("Metric.Border", 1.0))
            Dim pen As New Pen(brush, thickness)
            pen.Freeze()
            Dim colW As Double = FlowRule.ColumnWidth(ActualWidth, _columns, _gap)
            For c As Integer = 0 To _columns - 2
                Dim x As Double = (c + 1) * colW + c * _gap + (_gap / 2.0)
                dc.DrawLine(pen, New Point(x, 0.0), New Point(x, _tallestColumn))
            Next
        End Sub

        Private Function MeasureColumns(rows As List(Of UIElement), perCol As Integer(), availableWidth As Double) As Size
            Dim idx As Integer = 0
            Dim maxHeight As Double = 0.0
            Dim maxWidth As Double = 0.0
            Dim colConstraint As New Size(Math.Max(0.0, _columnWidth), Double.PositiveInfinity)

            For c As Integer = 0 To _columns - 1
                Dim colH As Double = 0.0
                Dim colW As Double = 0.0
                For r As Integer = 0 To perCol(c) - 1
                    If idx >= rows.Count Then Exit For
                    Dim child As UIElement = rows(idx)
                    idx += 1
                    child.Measure(colConstraint)
                    colH += child.DesiredSize.Height
                    If child.DesiredSize.Width > colW Then colW = child.DesiredSize.Width
                Next
                If colH > maxHeight Then maxHeight = colH
                If colW > maxWidth Then maxWidth = colW
            Next

            _tallestColumn = maxHeight
            Dim totalW As Double = If(Double.IsInfinity(availableWidth), maxWidth * _columns + _gap * (_columns - 1), availableWidth)
            Return New Size(Math.Max(0.0, totalW), maxHeight)
        End Function

        Private Function ShownChildren() As List(Of UIElement)
            Dim unused As List(Of UIElement) = Nothing
            Return PartitionChildren(unused)
        End Function

        Private Function PartitionChildren(ByRef hidden As List(Of UIElement)) As List(Of UIElement)
            Dim list As New List(Of UIElement)()
            hidden = Nothing
            For Each child As UIElement In InternalChildren
                If child Is Nothing OrElse child.Visibility = Visibility.Collapsed Then Continue For
                Dim sr As SettingRow = UnwrapSettingRow(child)
                If sr IsNot Nothing AndAlso sr.Model IsNot Nothing AndAlso Not sr.Model.IsShown Then
                    If hidden Is Nothing Then hidden = New List(Of UIElement)()
                    hidden.Add(child)
                    Continue For
                End If
                list.Add(child)
            Next
            Return list
        End Function

        Private Shared Function UnwrapSettingRow(el As UIElement) As SettingRow
            Dim direct As SettingRow = TryCast(el, SettingRow)
            If direct IsNot Nothing Then Return direct
            Dim cp As ContentPresenter = TryCast(el, ContentPresenter)
            If cp IsNot Nothing Then
                cp.ApplyTemplate()
                If VisualTreeHelper.GetChildrenCount(cp) > 0 Then
                    Return TryCast(VisualTreeHelper.GetChild(cp, 0), SettingRow)
                End If
            End If
            Return Nothing
        End Function

        Private Function Metric(key As String, fallback As Double) As Double
            Dim res As Object = TryFindResource(key)
            If TypeOf res Is Double Then Return CDbl(res)
            If Application.Current IsNot Nothing Then
                res = Application.Current.TryFindResource(key)
                If TypeOf res Is Double Then Return CDbl(res)
            End If
            Return fallback
        End Function

    End Class

End Namespace
