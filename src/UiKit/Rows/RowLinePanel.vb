Imports System.Windows
Imports System.Windows.Controls

Namespace Rows

    ''' <summary>One line of a row. Horizontal: the children side by side, the one marked TakesRest getting only the width
    ''' the others leave, so its text wraps instead of running past the row. Vertical: a plain top-to-bottom
    ''' stack.</summary>
    Public NotInheritable Class RowLinePanel
        Inherits Panel

        Public Shared ReadOnly TakesRestProperty As DependencyProperty =
            DependencyProperty.RegisterAttached("TakesRest", GetType(Boolean), GetType(RowLinePanel),
                New FrameworkPropertyMetadata(False, FrameworkPropertyMetadataOptions.AffectsParentMeasure))

        Public Shared ReadOnly OrientationProperty As DependencyProperty =
            DependencyProperty.Register(NameOf(Orientation), GetType(Orientation), GetType(RowLinePanel),
                New FrameworkPropertyMetadata(Orientation.Horizontal, FrameworkPropertyMetadataOptions.AffectsMeasure))

        Public Property Orientation As Orientation
            Get
                Return DirectCast(GetValue(OrientationProperty), Orientation)
            End Get
            Set(value As Orientation)
                SetValue(OrientationProperty, value)
            End Set
        End Property

        Public Shared Sub SetTakesRest(element As UIElement, value As Boolean)
            If element Is Nothing Then Throw New ArgumentNullException(NameOf(element))
            element.SetValue(TakesRestProperty, value)
        End Sub

        Public Shared Function GetTakesRest(element As UIElement) As Boolean
            If element Is Nothing Then Throw New ArgumentNullException(NameOf(element))
            Return CBool(element.GetValue(TakesRestProperty))
        End Function

        Protected Overrides Function MeasureOverride(availableSize As Size) As Size
            Dim width As Double = 0.0
            Dim height As Double = 0.0

            If Orientation = Orientation.Vertical Then
                For Each child As UIElement In InternalChildren
                    child.Measure(New Size(availableSize.Width, Double.PositiveInfinity))
                    width = Math.Max(width, child.DesiredSize.Width)
                    height += child.DesiredSize.Height
                Next
                Return New Size(width, height)
            End If

            Dim rest As UIElement = RestChild()
            For Each child As UIElement In InternalChildren
                If child Is rest Then Continue For
                child.Measure(New Size(Double.PositiveInfinity, availableSize.Height))
                width += child.DesiredSize.Width
                height = Math.Max(height, child.DesiredSize.Height)
            Next
            If rest IsNot Nothing Then
                rest.Measure(New Size(Math.Max(0.0, availableSize.Width - width), availableSize.Height))
                width += rest.DesiredSize.Width
                height = Math.Max(height, rest.DesiredSize.Height)
            End If
            Return New Size(width, height)
        End Function

        Protected Overrides Function ArrangeOverride(finalSize As Size) As Size
            If Orientation = Orientation.Vertical Then
                Dim y As Double = 0.0
                For Each child As UIElement In InternalChildren
                    Dim childHeight As Double = child.DesiredSize.Height
                    child.Arrange(New Rect(0.0, y, Math.Max(finalSize.Width, child.DesiredSize.Width), childHeight))
                    y += childHeight
                Next
                Return finalSize
            End If

            Dim rest As UIElement = RestChild()
            Dim others As Double = 0.0
            For Each child As UIElement In InternalChildren
                If child IsNot rest Then others += child.DesiredSize.Width
            Next

            Dim x As Double = 0.0
            For Each child As UIElement In InternalChildren
                Dim childWidth As Double = child.DesiredSize.Width
                If child Is rest Then childWidth = Math.Min(childWidth, Math.Max(0.0, finalSize.Width - others))
                child.Arrange(New Rect(x, 0.0, childWidth, Math.Max(finalSize.Height, child.DesiredSize.Height)))
                x += childWidth
            Next
            Return finalSize
        End Function

        Private Function RestChild() As UIElement
            For Each child As UIElement In InternalChildren
                If GetTakesRest(child) Then Return child
            Next
            Return Nothing
        End Function

    End Class

End Namespace
