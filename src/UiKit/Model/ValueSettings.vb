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

        ''' <summary>A token the row does not offer is refused, so the local value stays.</summary>
        Friend Overrides Function TransferFit(ByRef value As String, ByRef note As String) As Boolean
            If Not MyBase.TransferFit(value, note) Then Return False
            If Choices Is Nothing Then Return True
            Dim items As ChoiceItem() = Choices.Invoke()
            If items Is Nothing OrElse items.Length = 0 Then Return True
            For Each item As ChoiceItem In items
                If item IsNot Nothing AndAlso String.Equals(item.Id, value, StringComparison.Ordinal) Then Return True
            Next
            Return False
        End Function

        Friend Overrides Function ResetText(value As String, words As Host.IKitResetStrings) As String
            If Choices IsNot Nothing Then
                Dim items As ChoiceItem() = Choices.Invoke()
                If items IsNot Nothing Then
                    For Each item As ChoiceItem In items
                        If item IsNot Nothing AndAlso String.Equals(item.Id, value, StringComparison.Ordinal) Then
                            Return item.ToString()
                        End If
                    Next
                End If
            End If
            Return MyBase.ResetText(value, words)
        End Function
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

        ''' <summary>A local path never goes into a settings file (the contract's "localPaths" category).</summary>
        Friend Overrides Function TransferAdapter() As TransferAdapter
            Return Nothing
        End Function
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

        ''' <summary>A number outside the slider's range is brought to the nearest end; the note says so.</summary>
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

        Friend Overrides Function ResetText(value As Integer, words As Host.IKitResetStrings) As String
            If ValueText IsNot Nothing Then
                Dim text As String = ValueText.Invoke(value)
                If Not String.IsNullOrEmpty(text) Then Return text
            End If
            Return MyBase.ResetText(value, words)
        End Function
    End Class

End Namespace
