Namespace Host

    ''' <summary>Optional additive strings of the "Press a key" tester row (<see cref="Model.KeyTesterSetting"/>). A host
    ''' that does not implement this interface gets the English defaults of <see cref="KitKeyTesterWords"/>; a host that
    ''' does supplies every word in its own language. The kit never joins these words itself: a key goes through the
    ''' function so the host can place it in the sentence.</summary>
    Public Interface IKitKeyTesterStrings
        ''' <summary>What the empty well says: press a key to see what it does.</summary>
        ReadOnly Property TesterPrompt As String
        ''' <summary>The answer when the host's key map has nothing on the pressed key; <paramref name="key"/> is the key as shown in the well.</summary>
        Function TesterNothing(key As String) As String
        ''' <summary>The answer when the key cannot be shown or looked up at all.</summary>
        ReadOnly Property TesterUnreadable As String
    End Interface

    ''' <summary>The English words used when the host's strings do not implement <see cref="IKitKeyTesterStrings"/>.</summary>
    Friend NotInheritable Class KitKeyTesterWords
        Implements IKitKeyTesterStrings

        Friend Shared ReadOnly Instance As IKitKeyTesterStrings = New KitKeyTesterWords()

        Private Sub New()
        End Sub

        ''' <summary>The host's tester words, else the English defaults.</summary>
        Friend Shared Function [For](strings As IKitStrings) As IKitKeyTesterStrings
            Dim own As IKitKeyTesterStrings = TryCast(strings, IKitKeyTesterStrings)
            Return If(own, Instance)
        End Function

        Public ReadOnly Property TesterPrompt As String Implements IKitKeyTesterStrings.TesterPrompt
            Get
                Return "Press a key.."
            End Get
        End Property

        Public Function TesterNothing(key As String) As String Implements IKitKeyTesterStrings.TesterNothing
            Return key & " does nothing here."
        End Function

        Public ReadOnly Property TesterUnreadable As String Implements IKitKeyTesterStrings.TesterUnreadable
            Get
                Return "This key cannot be tested."
            End Get
        End Property
    End Class

End Namespace
