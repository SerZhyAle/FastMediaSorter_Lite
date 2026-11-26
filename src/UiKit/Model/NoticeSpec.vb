Namespace Model

    Public Enum NoticeKind
        Toast = 0
        Consent = 1
        Chip = 2
    End Enum

    Public NotInheritable Class NoticeSpec

        Public Sub New(id As String, kind As NoticeKind, text As Func(Of String))
            If id Is Nothing Then Throw New ArgumentNullException(NameOf(id))
            Me.Id = id
            Me.Kind = kind
            Me.Text = text
        End Sub

        Public ReadOnly Property Id As String
        Public ReadOnly Property Kind As NoticeKind
        Public ReadOnly Property Text As Func(Of String)
        Public Property Tone As Tone = Tone.Neutral
        Public Property Glyph As String
        Public Property Commands As KitCommand()
        Public Property Timeout As TimeSpan
        Public Property PlacementKey As String
    End Class

End Namespace
