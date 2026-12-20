Imports System.Globalization

Namespace Model

    Public NotInheritable Class NumberSetting
        Inherits ValueSetting(Of Integer)

        Public Sub New(id As String, caption As String)
            MyBase.New(id, caption)
        End Sub

        Public Property Minimum As Integer
        Public Property Maximum As Integer = 100
        Public Property Increment As Integer = 1
        Public Property Unit As String

        ''' <summary>A number outside the range is brought to the nearest end; the note says so.</summary>
        Friend Overrides Function TransferFit(ByRef value As Integer, ByRef note As String) As Boolean
            If Not MyBase.TransferFit(value, note) Then Return False
            If value < Minimum Then
                value = Minimum
                note = "clamped"
            ElseIf value > Maximum Then
                value = Maximum
                note = "clamped"
            End If
            Return True
        End Function
    End Class

    Public NotInheritable Class DecimalSetting
        Inherits ValueSetting(Of Decimal)

        Public Sub New(id As String, caption As String)
            MyBase.New(id, caption)
        End Sub

        Public Property Minimum As Decimal
        Public Property Maximum As Decimal = 100D
        Public Property Increment As Decimal = 1D
        Public Property Decimals As Integer = 1
        Public Property Unit As String

        Friend Overrides Function TransferFit(ByRef value As Decimal, ByRef note As String) As Boolean
            If Not MyBase.TransferFit(value, note) Then Return False
            If value < Minimum Then
                value = Minimum
                note = "clamped"
            ElseIf value > Maximum Then
                value = Maximum
                note = "clamped"
            End If
            Return True
        End Function
    End Class

    Public NotInheritable Class OptionalNumberSetting
        Inherits ValueSetting(Of Integer?)

        Public Sub New(id As String, caption As String)
            MyBase.New(id, caption)
        End Sub

        Public Property Minimum As Integer
        Public Property Maximum As Integer = 100
        Public Property Increment As Integer = 1
        Public Property Unit As String
        Public Property ValueWhenTicked As Integer        ' what the box holds when the person ticks an empty row
    End Class

    Public NotInheritable Class TimeSetting
        Inherits ValueSetting(Of Integer)               ' minutes after midnight, 0 .. 1439

        Public Sub New(id As String, caption As String)
            MyBase.New(id, caption)
        End Sub

        Public Property MinuteStep As Integer = 1
    End Class

    Public Enum DurationParts
        DaysHours = 0        ' the value counts hours
        HoursMinutes = 1     ' the value counts minutes
        MinutesSeconds = 2   ' the value counts seconds
    End Enum

    Public NotInheritable Class DurationSetting
        Inherits ValueSetting(Of Integer?)

        Public Sub New(id As String, caption As String)
            MyBase.New(id, caption)
        End Sub

        Public Property Parts As DurationParts = DurationParts.HoursMinutes
        Public Property Maximum As Integer                ' in the counted unit; 0 = no cap
        Public Property [Optional] As Boolean             ' False = Read never returns Nothing
        Public Property UnitTexts As Func(Of String())    ' the two unit texts, from the program's table
    End Class

    Public Structure NumberRange
        Implements IEquatable(Of NumberRange)

        Public ReadOnly Low As Integer
        Public ReadOnly High As Integer

        Public Sub New(low As Integer, high As Integer)
            Me.Low = low
            Me.High = high
        End Sub

        Public Overloads Function Equals(other As NumberRange) As Boolean Implements IEquatable(Of NumberRange).Equals
            Return Low = other.Low AndAlso High = other.High
        End Function

        Public Overrides Function Equals(obj As Object) As Boolean
            Return TypeOf obj Is NumberRange AndAlso Equals(DirectCast(obj, NumberRange))
        End Function

        Public Overrides Function GetHashCode() As Integer
            Return (Low * 397) Xor High
        End Function

        Public Overrides Function ToString() As String
            Return Low.ToString(CultureInfo.InvariantCulture) & "-" & High.ToString(CultureInfo.InvariantCulture)
        End Function

        Public Shared Operator =(a As NumberRange, b As NumberRange) As Boolean
            Return a.Equals(b)
        End Operator

        Public Shared Operator <>(a As NumberRange, b As NumberRange) As Boolean
            Return Not a.Equals(b)
        End Operator
    End Structure

    Public NotInheritable Class NumberRangeSetting
        Inherits ValueSetting(Of NumberRange)

        Public Sub New(id As String, caption As String)
            MyBase.New(id, caption)
        End Sub

        Public Property Minimum As Integer
        Public Property Maximum As Integer = 100
        Public Property Increment As Integer = 1
        Public Property LowLabel As String
        Public Property HighLabel As String
        Public Property Unit As String
    End Class

End Namespace
