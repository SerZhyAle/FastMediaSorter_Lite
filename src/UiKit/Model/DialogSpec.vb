Namespace Model

    Public Enum AnswerRole
        Affirmative = 0
        Apply = 1
        Cancel = 2
        Negative = 3
        Destructive = 4
        Other = 5
    End Enum

    Public NotInheritable Class DialogAnswer

        Public Sub New(id As String, caption As String, role As AnswerRole)
            If id Is Nothing Then Throw New ArgumentNullException(NameOf(id))
            If caption Is Nothing Then Throw New ArgumentNullException(NameOf(caption))
            Me.Id = id
            Me.Caption = caption
            Me.Role = role
        End Sub

        Public ReadOnly Property Id As String
        Public ReadOnly Property Caption As String
        Public ReadOnly Property Role As AnswerRole
        Public Property Glyph As String
        Public Property IsDefault As Boolean
        Public Property Elevated As Boolean
        ''' <summary>When set, pressing the answer runs this and the frame stays open (K-D1). Never on the Cancel
        ''' role: Esc and the close box always close (AnswerRules refuses the pair).</summary>
        Public Property OnPress As Action
        ''' <summary>False draws the answer disabled; a disabled answer is never the default (K-D2).</summary>
        Public Property Enabled As Boolean = True
    End Class

    Public NotInheritable Class DialogOption

        Public Sub New(caption As String)
            If caption Is Nothing Then Throw New ArgumentNullException(NameOf(caption))
            Me.Caption = caption
        End Sub

        Public ReadOnly Property Caption As String
        Public Property InitialChecked As Boolean
    End Class

    Public Enum DialogWidth
        Narrow = 0
        Medium = 1
        Wide = 2
        ExtraWide = 3
    End Enum

    ''' <summary>The base of the eight activating frames D1-D8.</summary>
    Public MustInherit Class DialogSpec

        Protected Sub New(id As String, title As String)
            If id Is Nothing Then Throw New ArgumentNullException(NameOf(id))
            If title Is Nothing Then Throw New ArgumentNullException(NameOf(title))
            Me.Id = id
            Me.Title = title
        End Sub

        Public ReadOnly Property Id As String
        Public ReadOnly Property Title As String
        Public Property HelpSurface As String
        Public Property HelpAnchor As String
        Public Property Width As DialogWidth = DialogWidth.Narrow
        Public Property Answers As DialogAnswer()
        ''' <summary>False = modeless and owned; one instance per Id: a second show closes the first (K-D7).</summary>
        Public Property Modal As Boolean = True
        ''' <summary>Caption of the affirmative default answer of D4, D6 and single-OK D1 (K-D9).</summary>
        Public Property AcceptCaption As String
        ''' <summary>A glyph id drawn at the reading start of the title, 32 units (K-D17).</summary>
        Public Property HeaderMark As String
    End Class

    Public NotInheritable Class DialogOutcome

        Friend Sub New(answerId As String, role As AnswerRole, optionChecked As Boolean,
                       values As DraftValues, picked As String)
            If answerId Is Nothing Then Throw New ArgumentNullException(NameOf(answerId))
            Me.AnswerId = answerId
            Me.Role = role
            Me.OptionChecked = optionChecked
            Me.Values = values
            Me.Picked = picked
        End Sub

        Public ReadOnly Property AnswerId As String
        Public ReadOnly Property Role As AnswerRole
        Public ReadOnly Property IsAffirmative As Boolean
            Get
                Return Role = AnswerRole.Affirmative OrElse Role = AnswerRole.Apply OrElse Role = AnswerRole.Destructive
            End Get
        End Property

        Public ReadOnly Property OptionChecked As Boolean
        Public ReadOnly Property Values As DraftValues
        Public ReadOnly Property Picked As String
    End Class

End Namespace
