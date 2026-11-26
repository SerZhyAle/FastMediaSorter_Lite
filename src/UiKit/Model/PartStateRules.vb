Namespace Model

    Friend NotInheritable Class PartStateRules

        Private Sub New()
        End Sub

        ''' <summary>Ruling C3: a page or group that is Off keeps its rows drawn and disabled. One line to reverse.</summary>
        Friend Const OffDisablesRows As Boolean = True

        Friend Shared Function ToneOf(state As PartState) As Tone
            Select Case state
                Case PartState.Ready
                    Return Tone.Ok
                Case PartState.Off
                    Return Tone.Neutral
                Case PartState.Broken
                    Return Tone.Danger
                Case PartState.Restricted
                    Return Tone.Neutral
                Case Else
                    Return Tone.Neutral
            End Select
        End Function

        Friend Shared Function GlyphOf(state As PartState) As String
            Select Case state
                Case PartState.Off
                    Return "app.info"
                Case PartState.Broken
                    Return "status.error"
                Case PartState.Restricted
                    Return "status.locked"
                Case Else
                    Return Nothing
            End Select
        End Function

        Friend Shared Function RowsEnabled(container As PartState) As Boolean
            Select Case container
                Case PartState.Restricted
                    Return False
                Case PartState.Off
                    Return Not OffDisablesRows
                Case Else
                    Return True
            End Select
        End Function

    End Class

End Namespace
