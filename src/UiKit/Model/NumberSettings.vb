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

End Namespace
