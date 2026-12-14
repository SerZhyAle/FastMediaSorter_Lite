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
        ''' <summary>True lets Escape close this non-modal window (when no narrow drawer is open).</summary>
        Public Property CloseOnEscape As Boolean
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

        ''' <summary>The question asked before the user leaves a page that holds a pending draft, or closes a window
        ''' with one. The kit gives the answer ids "apply" and "discard" their behaviour; every other answer keeps
        ''' the user where they are. Nothing, or a delegate that returns Nothing: no question on a page change, and a
        ''' close warns and shows the page.</summary>
        Public Property DraftQuestion As Func(Of DraftLeave, QuestionDialog)

        ''' <summary>True = a close hides the window instead of disposing it (after the draft question);
        ''' KitApp.OpenWindow brings the same instance back. Not asked for a modal window, for KitApp.CloseAll or
        ''' for a close forced by a closing owner.</summary>
        Public Property CloseToTray As Func(Of Boolean)

        ''' <summary>Asked first when the person closes the window: the close button, Alt+F4, Esc, or a page's
        ''' CloseWindow. False = the window stays and the delegate says why itself. Not asked for KitApp.CloseAll, a
        ''' close forced by a closing owner or a dispatcher that is shutting down. A failing delegate lets the window
        ''' close.</summary>
        Public Property MayClose As Func(Of Boolean)
    End Class

    Public NotInheritable Class StatusLine
        Public Property Text As String
        Public Property Tone As Tone = Tone.Neutral
        Public Property Command As KitCommand
        Public Property Fraction As Double?
    End Class

End Namespace
