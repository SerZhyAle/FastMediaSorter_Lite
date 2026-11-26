Namespace Model

    ''' <summary>The state of a part, a page, a group, a row or a command, with what the person can do about it.</summary>
    Public NotInheritable Class Availability

        Private Shared ReadOnly ReadyValue As New Availability(PartState.Ready, Nothing, Nothing)
        Private Shared ReadOnly AbsentValue As New Availability(PartState.Absent, Nothing, Nothing)

        Private Sub New(state As PartState, reason As String, repair As KitCommand)
            Me.State = state
            Me.Reason = reason
            Me.Repair = repair
        End Sub

        Public ReadOnly Property State As PartState
        ''' <summary>A sentence in the person's words; never an exception text. Nothing for Ready and Absent.</summary>
        Public ReadOnly Property Reason As String
        ''' <summary>The one command that changes the state; Nothing for Ready, Absent and Restricted.</summary>
        Public ReadOnly Property Repair As KitCommand

        Public Shared ReadOnly Property Ready As Availability
            Get
                Return ReadyValue
            End Get
        End Property

        Public Shared ReadOnly Property Absent As Availability
            Get
                Return AbsentValue
            End Get
        End Property

        Public Shared Function Off(reason As String, turnOn As KitCommand) As Availability
            If String.IsNullOrEmpty(reason) Then Throw New ArgumentException("An Off state names its reason.", NameOf(reason))
            Return New Availability(PartState.Off, reason, turnOn)
        End Function

        Public Shared Function Broken(reason As String, repair As KitCommand) As Availability
            If String.IsNullOrEmpty(reason) Then Throw New ArgumentException("A Broken state names its cause.", NameOf(reason))
            Return New Availability(PartState.Broken, reason, repair)
        End Function

        Public Shared Function Restricted(reason As String) As Availability
            If String.IsNullOrEmpty(reason) Then Throw New ArgumentException("A Restricted state names who restricts it.", NameOf(reason))
            Return New Availability(PartState.Restricted, reason, Nothing)
        End Function

    End Class

End Namespace
