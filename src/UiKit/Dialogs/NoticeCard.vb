Imports System.Windows.Media
Imports Fms.UiKit.Model

Namespace Dialogs

    ''' <summary>The kit-owned style of NoticeLook.Card. The card lies over content of any colour, so its own surface is
    ''' what its text and its stripe are read against: the colours and the opacity never follow the theme. The lengths are
    ''' units at metric factor 1.</summary>
    Friend NotInheritable Class NoticeCard

        Friend Shared ReadOnly Fill As Color = Color.FromRgb(34, 34, 34)
        Friend Shared ReadOnly Ink As Color = Color.FromRgb(240, 240, 240)
        ''' <summary>The warning and danger hues of a dark surface (4.5 : 1 or better on the fill).</summary>
        Friend Shared ReadOnly WarningStripe As Color = Color.FromRgb(240, 178, 82)
        Friend Shared ReadOnly DangerStripe As Color = Color.FromRgb(255, 140, 130)
        Friend Const Opacity As Double = 0.94
        Friend Const Padding As Double = 14.0
        Friend Const StripeWidth As Double = 4.0

        Private Sub New()
        End Sub

        Friend Shared Function StripeFor(tone As Tone) As Color
            Select Case tone
                Case Tone.Warning : Return WarningStripe
                Case Tone.Danger : Return DangerStripe
                Case Else : Return Ink
            End Select
        End Function

        Friend Shared Function Brush(colour As Color) As SolidColorBrush
            Dim result As New SolidColorBrush(colour)
            result.Freeze()
            Return result
        End Function

    End Class

End Namespace
