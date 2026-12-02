Namespace Model

    Public Enum NoticeKind
        Toast = 0
        Consent = 1
        Chip = 2
    End Enum

    Public Enum NoticeLook
        ''' <summary>The themed D9 frame of the notice's kind: stripe, glyph, text and commands.</summary>
        Standard = 0
        ''' <summary>The fixed dark news card that lies over content of any colour: a stripe and the text, no glyph,
        ''' no command; the pointer goes through it and its time runs whatever lies under the cursor.</summary>
        Card = 1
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
        Public Property Look As NoticeLook = NoticeLook.Standard
        ''' <summary>The top-level window the notice belongs to. Zero = no owner, always on top. With an owner the
        ''' notice stays above it, hides with it while it is minimised, goes with it, and is topmost only when the
        ''' owner is.</summary>
        Public Property OwnerHandle As IntPtr
        ''' <summary>The screen rectangle, in device pixels, the notice is centred across near its bottom edge and
        ''' never leaves. Nothing = the corner stack of the working area. A chip keeps its own place.</summary>
        Public Property Anchor As Func(Of System.Drawing.Rectangle)
    End Class

End Namespace
