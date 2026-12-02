Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

''' <summary>How one attempt to turn the server features on ended.</summary>
Friend Enum ServerEnableKind
    Done
    Declined
    Failed
    Unavailable
End Enum

''' <summary>The result of <see cref="ServerEnableJob.Run"/>: the kind and the sentence the user reads.</summary>
Friend NotInheritable Class ServerEnableOutcome

    Private Sub New(kind As ServerEnableKind, text As String)
        Me.Kind = kind
        Me.Text = text
    End Sub

    Friend ReadOnly Property Kind As ServerEnableKind
    Friend ReadOnly Property Text As String

    ''' <summary>The outcome of one elevated attempt, worded in the current language.</summary>
    Friend Shared Function From(result As ServerFeatures.EnableResult) As ServerEnableOutcome
        Select Case result
            Case ServerFeatures.EnableResult.Enabled
                Return New ServerEnableOutcome(ServerEnableKind.Done, ShareText.ServerEnableSuccess())
            Case ServerFeatures.EnableResult.Declined
                Return New ServerEnableOutcome(ServerEnableKind.Declined, ShareText.ServerEnableDeclined())
            Case ServerFeatures.EnableResult.Unavailable
                Return New ServerEnableOutcome(ServerEnableKind.Unavailable, ShareText.ServerEnableUnavailable())
            Case Else
                Return New ServerEnableOutcome(ServerEnableKind.Failed, ShareText.ServerEnableFailed())
        End Select
    End Function

End Class

''' <summary>The one privileged step behind «turn the server features on», shared by the enable dialog and the kit
''' command.</summary>
Friend NotInheritable Class ServerEnableJob

    Private Sub New()
    End Sub

    ''' <summary>Raises one UAC prompt and blocks until the elevated helper ends: call it off the UI thread.</summary>
    Friend Shared Function Run() As ServerEnableOutcome
        Return ServerEnableOutcome.From(ServerFeatures.EnableViaElevation())
    End Function

End Class
