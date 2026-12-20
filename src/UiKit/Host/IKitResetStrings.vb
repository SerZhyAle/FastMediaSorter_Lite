Namespace Host

    ''' <summary>Optional additive strings of the page reset (Reset this page, with Undo). A host that does not
    ''' implement this interface gets the English defaults of <see cref="KitResetWords"/>; a host that does
    ''' supplies every word in its own language. The kit never joins these words itself: a count or a value goes
    ''' through the function so the host can inflect it.</summary>
    Public Interface IKitResetStrings
        ''' <summary>The caption of the command in the page header.</summary>
        ReadOnly Property ResetPage As String
        ''' <summary>The caption of the command that takes the reset back.</summary>
        ReadOnly Property UndoReset As String
        ''' <summary>The question that opens the confirmation; <paramref name="count"/> rows will change.</summary>
        Function ResetQuestion(count As Integer) As String
        ''' <summary>One line of the confirmation list: what the row is, what it holds now and what it will hold.</summary>
        Function ResetChange(caption As String, current As String, target As String) As String
        ''' <summary>Why the command is off: every row of the page already holds its default.</summary>
        ReadOnly Property ResetNothing As String
        ''' <summary>The notice after a reset.</summary>
        Function ResetDone(count As Integer) As String
        ''' <summary>The notice after an undo: <paramref name="restored"/> of <paramref name="total"/> rows came back
        ''' (a row changed since the reset is left as the person set it).</summary>
        Function UndoDone(restored As Integer, total As Integer) As String
        ''' <summary>A boolean row's value in the confirmation list.</summary>
        ReadOnly Property ValueOn As String
        ReadOnly Property ValueOff As String
        ''' <summary>An empty text row's value in the confirmation list.</summary>
        ReadOnly Property ValueEmpty As String
    End Interface

    ''' <summary>The English words used when the host's strings do not implement <see cref="IKitResetStrings"/>.</summary>
    Friend NotInheritable Class KitResetWords
        Implements IKitResetStrings

        Friend Shared ReadOnly Instance As IKitResetStrings = New KitResetWords()

        Private Sub New()
        End Sub

        ''' <summary>The host's reset words, else the English defaults.</summary>
        Friend Shared Function [For](strings As IKitStrings) As IKitResetStrings
            Dim own As IKitResetStrings = TryCast(strings, IKitResetStrings)
            Return If(own, Instance)
        End Function

        Public ReadOnly Property ResetPage As String Implements IKitResetStrings.ResetPage
            Get
                Return "Reset this page"
            End Get
        End Property

        Public ReadOnly Property UndoReset As String Implements IKitResetStrings.UndoReset
            Get
                Return "Undo reset"
            End Get
        End Property

        Public Function ResetQuestion(count As Integer) As String Implements IKitResetStrings.ResetQuestion
            Return If(count = 1,
                      "1 setting on this page will return to its default.",
                      count.ToString(Globalization.CultureInfo.CurrentCulture) & " settings on this page will return to their defaults.")
        End Function

        Public Function ResetChange(caption As String, current As String, target As String) As String Implements IKitResetStrings.ResetChange
            Return caption & ": " & current & " -> " & target
        End Function

        Public ReadOnly Property ResetNothing As String Implements IKitResetStrings.ResetNothing
            Get
                Return "Every setting on this page already has its default."
            End Get
        End Property

        Public Function ResetDone(count As Integer) As String Implements IKitResetStrings.ResetDone
            Return If(count = 1, "1 setting was reset.", count.ToString(Globalization.CultureInfo.CurrentCulture) & " settings were reset.")
        End Function

        Public Function UndoDone(restored As Integer, total As Integer) As String Implements IKitResetStrings.UndoDone
            If restored >= total Then
                Return If(total = 1, "1 setting is back as it was.", total.ToString(Globalization.CultureInfo.CurrentCulture) & " settings are back as they were.")
            End If
            Return restored.ToString(Globalization.CultureInfo.CurrentCulture) & " of " &
                   total.ToString(Globalization.CultureInfo.CurrentCulture) & " settings are back as they were; the others were changed since the reset."
        End Function

        Public ReadOnly Property ValueOn As String Implements IKitResetStrings.ValueOn
            Get
                Return "On"
            End Get
        End Property

        Public ReadOnly Property ValueOff As String Implements IKitResetStrings.ValueOff
            Get
                Return "Off"
            End Get
        End Property

        Public ReadOnly Property ValueEmpty As String Implements IKitResetStrings.ValueEmpty
            Get
                Return "(empty)"
            End Get
        End Property
    End Class

End Namespace
