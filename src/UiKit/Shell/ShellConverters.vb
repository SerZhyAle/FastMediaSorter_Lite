Imports System.Globalization
Imports System.Windows
Imports System.Windows.Data

Namespace Shell

    Friend NotInheritable Class DoubleToGridLengthConverter
        Implements IValueConverter

        Public Function Convert(value As Object, targetType As Type, parameter As Object, culture As CultureInfo) As Object Implements IValueConverter.Convert
            If TypeOf value Is Double Then
                Dim d As Double = CDbl(value)
                If Not Double.IsNaN(d) AndAlso Not Double.IsInfinity(d) AndAlso d >= 0.0 Then
                    Return New GridLength(d, GridUnitType.Pixel)
                End If
            End If
            Return GridLength.Auto
        End Function

        Public Function ConvertBack(value As Object, targetType As Type, parameter As Object, culture As CultureInfo) As Object Implements IValueConverter.ConvertBack
            Return Binding.DoNothing
        End Function
    End Class

    Friend NotInheritable Class NullToVisibilityConverter
        Implements IValueConverter

        Public Function Convert(value As Object, targetType As Type, parameter As Object, culture As CultureInfo) As Object Implements IValueConverter.Convert
            Return If(value Is Nothing, Visibility.Collapsed, Visibility.Visible)
        End Function

        Public Function ConvertBack(value As Object, targetType As Type, parameter As Object, culture As CultureInfo) As Object Implements IValueConverter.ConvertBack
            Return Binding.DoNothing
        End Function
    End Class

    Friend NotInheritable Class BoolToVisibilityConverter
        Implements IValueConverter

        Public Function Convert(value As Object, targetType As Type, parameter As Object, culture As CultureInfo) As Object Implements IValueConverter.Convert
            Dim flag As Boolean = TypeOf value Is Boolean AndAlso CBool(value)
            Return If(flag, Visibility.Visible, Visibility.Collapsed)
        End Function

        Public Function ConvertBack(value As Object, targetType As Type, parameter As Object, culture As CultureInfo) As Object Implements IValueConverter.ConvertBack
            Return Binding.DoNothing
        End Function
    End Class

    Friend NotInheritable Class InverseBoolToVisibilityConverter
        Implements IValueConverter

        Public Function Convert(value As Object, targetType As Type, parameter As Object, culture As CultureInfo) As Object Implements IValueConverter.Convert
            Dim flag As Boolean = TypeOf value Is Boolean AndAlso CBool(value)
            Return If(flag, Visibility.Collapsed, Visibility.Visible)
        End Function

        Public Function ConvertBack(value As Object, targetType As Type, parameter As Object, culture As CultureInfo) As Object Implements IValueConverter.ConvertBack
            Return Binding.DoNothing
        End Function
    End Class

    Friend NotInheritable Class StringNotEmptyToVisibilityConverter
        Implements IValueConverter

        Public Function Convert(value As Object, targetType As Type, parameter As Object, culture As CultureInfo) As Object Implements IValueConverter.Convert
            Dim s As String = TryCast(value, String)
            Return If(String.IsNullOrEmpty(s), Visibility.Collapsed, Visibility.Visible)
        End Function

        Public Function ConvertBack(value As Object, targetType As Type, parameter As Object, culture As CultureInfo) As Object Implements IValueConverter.ConvertBack
            Return Binding.DoNothing
        End Function
    End Class

    Friend NotInheritable Class StringEmptyToVisibilityConverter
        Implements IValueConverter

        Public Function Convert(value As Object, targetType As Type, parameter As Object, culture As CultureInfo) As Object Implements IValueConverter.Convert
            Dim s As String = TryCast(value, String)
            Return If(String.IsNullOrEmpty(s), Visibility.Visible, Visibility.Collapsed)
        End Function

        Public Function ConvertBack(value As Object, targetType As Type, parameter As Object, culture As CultureInfo) As Object Implements IValueConverter.ConvertBack
            Return Binding.DoNothing
        End Function
    End Class

    Friend NotInheritable Class ProgressFillWidthConverter
        Implements IMultiValueConverter

        Public Function Convert(values As Object(), targetType As Type, parameter As Object, culture As CultureInfo) As Object Implements IMultiValueConverter.Convert
            If values Is Nothing OrElse values.Length < 3 Then Return 0.0
            Dim trackWidth As Double = If(TypeOf values(0) Is Double, CDbl(values(0)), 0.0)
            Dim fraction As Double = If(TypeOf values(1) Is Double, CDbl(values(1)), 0.0)
            Dim indeterminate As Boolean = TypeOf values(2) Is Boolean AndAlso CBool(values(2))
            If Double.IsNaN(trackWidth) OrElse trackWidth <= 0.0 Then Return 0.0
            If indeterminate Then Return trackWidth
            Dim clamped As Double = Math.Max(0.0, Math.Min(1.0, fraction))
            Return trackWidth * clamped
        End Function

        Public Function ConvertBack(value As Object, targetTypes As Type(), parameter As Object, culture As CultureInfo) As Object() Implements IMultiValueConverter.ConvertBack
            Return Array.Empty(Of Object)()
        End Function
    End Class

End Namespace
