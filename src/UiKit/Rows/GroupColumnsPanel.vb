Imports System.Windows
Imports System.Windows.Controls
Imports System.Windows.Input

Namespace Rows

    ''' <summary>The groups of a wide editor dialog (G52): whole groups in two columns, filled in reading order and
    ''' split where the taller column is shortest. One column when there is no room or only one group is drawn.</summary>
    Public NotInheritable Class GroupColumnsPanel
        Inherits Panel

        Private _split As Integer = -1      ' index of the first child of the second column; -1 = one column

        Protected Overrides Function MeasureOverride(availableSize As Size) As Size
            Dim gap As Double = Metric("Metric.FlowGap", 24.0)
            Dim roomNeeded As Double = Metric("Metric.DialogMedium", 480.0)
            Dim twoColumns As Boolean = Not Double.IsInfinity(availableSize.Width) AndAlso availableSize.Width >= roomNeeded
            Dim childWidth As Double = If(twoColumns, Math.Max(0.0, (availableSize.Width - gap) / 2.0), availableSize.Width)

            Dim heights(InternalChildren.Count - 1) As Double
            Dim width As Double = 0.0
            Dim total As Double = 0.0
            Dim drawn As Integer = 0
            For i As Integer = 0 To InternalChildren.Count - 1
                Dim child As UIElement = InternalChildren(i)
                child.Measure(New Size(childWidth, Double.PositiveInfinity))
                heights(i) = child.DesiredSize.Height
                width = Math.Max(width, child.DesiredSize.Width)
                total += heights(i)
                If heights(i) > 0.0 Then drawn += 1
            Next

            _split = -1
            If twoColumns AndAlso drawn >= 2 Then
                Dim best As Double = Double.PositiveInfinity
                Dim first As Double = 0.0
                For i As Integer = 1 To heights.Length - 1
                    first += heights(i - 1)
                    Dim taller As Double = Math.Max(first, total - first)
                    If first > 0.0 AndAlso taller < best Then
                        best = taller
                        _split = i
                    End If
                Next
                If _split >= 0 Then
                    MarkTabRegions(True)
                    Return New Size(availableSize.Width, best)
                End If
            End If

            ' One column: measure again at the full width.
            If twoColumns Then
                width = 0.0
                total = 0.0
                For Each child As UIElement In InternalChildren
                    child.Measure(New Size(availableSize.Width, Double.PositiveInfinity))
                    width = Math.Max(width, child.DesiredSize.Width)
                    total += child.DesiredSize.Height
                Next
            End If
            MarkTabRegions(False)
            Return New Size(width, total)
        End Function

        Protected Overrides Function ArrangeOverride(finalSize As Size) As Size
            Dim gap As Double = Metric("Metric.FlowGap", 24.0)
            Dim columnWidth As Double = If(_split >= 0, Math.Max(0.0, (finalSize.Width - gap) / 2.0), finalSize.Width)
            Dim x As Double = 0.0
            Dim y As Double = 0.0
            For i As Integer = 0 To InternalChildren.Count - 1
                If i = _split Then
                    x = columnWidth + gap
                    y = 0.0
                End If
                Dim child As UIElement = InternalChildren(i)
                child.Arrange(New Rect(x, y, columnWidth, child.DesiredSize.Height))
                y += child.DesiredSize.Height
            Next
            Return finalSize
        End Function

        ''' <summary>Tab runs through one group before the next, so the keyboard follows the columns.</summary>
        Private Sub MarkTabRegions(split As Boolean)
            Dim mode As KeyboardNavigationMode = If(split, KeyboardNavigationMode.Local, KeyboardNavigationMode.Continue)
            For Each child As UIElement In InternalChildren
                If KeyboardNavigation.GetTabNavigation(child) <> mode Then KeyboardNavigation.SetTabNavigation(child, mode)
            Next
        End Sub

        Private Function Metric(key As String, fallback As Double) As Double
            Dim value As Object = TryFindResource(key)
            If TypeOf value Is Double Then Return CDbl(value)
            Return fallback
        End Function

    End Class

End Namespace
