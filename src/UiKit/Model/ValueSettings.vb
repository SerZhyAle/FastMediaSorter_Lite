Namespace Model

    Public NotInheritable Class BoolSetting
        Inherits ValueSetting(Of Boolean)

        Public Sub New(id As String, caption As String)
            MyBase.New(id, caption)
        End Sub
    End Class

    Public Enum ChoiceStyle
        DropDown = 0
        Radio = 1
    End Enum

    Public NotInheritable Class ChoiceItem
        Public Sub New(id As String, text As String)
            Me.Id = id
            Me.Text = text
        End Sub

        Public ReadOnly Property Id As String             ' the stored value
        Public ReadOnly Property Text As String
        Public Property Description As String
        Public Property Image As String                   ' logical asset name (a flag beside an endonym, G53)
        ''' <summary>Optional UI Automation AutomationId published on ComboBoxItem or RadioButton; Nothing leaves ComboBoxItem unset and RadioButton on Id.</summary>
        Public Property AutomationId As String
        ''' <summary>Whether this option can be selected; defaults to True so existing callers stay enabled.</summary>
        Public Property IsEnabled As Boolean = True

        Public Overrides Function ToString() As String
            Return Host.KitBidi.Plain(Text)
        End Function
    End Class

    Public NotInheritable Class ChoiceSetting
        Inherits ValueSetting(Of String)

        Public Sub New(id As String, caption As String)
            MyBase.New(id, caption)
        End Sub

        Public Property Choices As Func(Of ChoiceItem())
        Public Property Style As ChoiceStyle = ChoiceStyle.DropDown
    End Class

    Public NotInheritable Class TextSetting
        Inherits ValueSetting(Of String)

        Public Sub New(id As String, caption As String)
            MyBase.New(id, caption)
        End Sub

        Public Property MaxLength As Integer
        Public Property Placeholder As String
        Public Property Monospace As Boolean
        Public Property LtrValue As Boolean               ' paths, addresses, codes keep left-to-right order
        Public Property Lines As Integer = 1
    End Class

    Public Enum PathKind
        Folder = 0
        File = 1
        SaveFile = 2
    End Enum

    Public NotInheritable Class PathSetting
        Inherits ValueSetting(Of String)

        Public Sub New(id As String, caption As String)
            MyBase.New(id, caption)
        End Sub

        Public Property PathKind As PathKind = PathKind.Folder
        Public Property Filter As String
        Public Property MustExist As Boolean
    End Class

    Public NotInheritable Class SliderSetting
        Inherits ValueSetting(Of Integer)

        Public Sub New(id As String, caption As String)
            MyBase.New(id, caption)
        End Sub

        Public Property Minimum As Integer
        Public Property Maximum As Integer = 100
        Public Property TickEvery As Integer
        Public Property ValueText As Func(Of Integer, String)
        Public Property Live As Boolean
    End Class

End Namespace
