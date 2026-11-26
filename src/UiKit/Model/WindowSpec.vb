Namespace Model

    Public Enum WindowKind
        Shell = 0
        SinglePage = 1
        Canvas = 2
    End Enum

    Public NotInheritable Class WindowSpec
        Public Sub New(id As String, title As Func(Of String), tree As Func(Of NavTree))
            If String.IsNullOrWhiteSpace(id) Then Throw New ArgumentException("Window id is required.", NameOf(id))
            Me.Id = id
            Me.Title = title
            Me.Tree = tree
        End Sub

        Public ReadOnly Property Id As String
        Public ReadOnly Property Title As Func(Of String)
        Public ReadOnly Property Tree As Func(Of NavTree)
        Public Property Kind As WindowKind = WindowKind.Shell
        Public Property Modal As Boolean
        Public Property DefaultWidth As Integer = 960
        Public Property DefaultHeight As Integer = 600
        Public Property MinWidth As Integer = 720
        Public Property MinHeight As Integer = 440
        Public Property PlacementKey As String
        Public Property ContextKey As String
        Public Property HelpSurface As String
        Public Property Searchable As Boolean = True
        Public Property FirstPage As String
        Public Property Aliases As IReadOnlyDictionary(Of String, String)
        Public Property StatusLine As Func(Of StatusLine)
    End Class

    Public NotInheritable Class StatusLine
        Public Property Text As String
        Public Property Tone As Tone = Tone.Neutral
        Public Property Command As KitCommand
        Public Property Fraction As Double?
    End Class

End Namespace
