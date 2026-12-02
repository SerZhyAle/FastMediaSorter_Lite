Imports System.Windows
Imports System.Windows.Controls

Namespace Rows

    ''' <summary>Holds an editor of a set width, giving it that width when the line has room and the line's own width
    ''' when it has less, so the editor never runs past a narrow row.</summary>
    Public NotInheritable Class CappedWidth
        Inherits Decorator

        Public Shared ReadOnly LimitProperty As DependencyProperty =
            DependencyProperty.Register(NameOf(Limit), GetType(Double), GetType(CappedWidth),
                New FrameworkPropertyMetadata(Double.PositiveInfinity, FrameworkPropertyMetadataOptions.AffectsMeasure))

        Public Property Limit As Double
            Get
                Return CDbl(GetValue(LimitProperty))
            End Get
            Set(value As Double)
                SetValue(LimitProperty, value)
            End Set
        End Property

        Protected Overrides Function MeasureOverride(constraint As Size) As Size
            If Child Is Nothing Then Return New Size()
            Dim width As Double = Math.Min(Limit, constraint.Width)
            Child.Measure(New Size(width, constraint.Height))
            If Double.IsInfinity(width) Then Return Child.DesiredSize
            Return New Size(width, Child.DesiredSize.Height)
        End Function

    End Class

End Namespace
