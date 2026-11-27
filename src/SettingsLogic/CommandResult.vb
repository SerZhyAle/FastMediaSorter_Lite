#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

''' <summary>
''' The answer of a settings command that the page shows as one line: the text and a tone
''' (<c>ok</c>, <c>warning</c>, <c>danger</c>, <c>neutral</c>). Pure; the page maps the tone to the
''' kit's own tone type, so this file knows no window (FMSWIN-0393 specs/20 slice 20-A1).
''' </summary>
Friend NotInheritable Class CommandResult

    Friend Const ToneOk As String = "ok"
    Friend Const ToneWarning As String = "warning"
    Friend Const ToneDanger As String = "danger"
    Friend Const ToneNeutral As String = "neutral"

    Friend Sub New(text As String, tone As String)
        _text = If(text, String.Empty)
        _tone = If(tone, ToneNeutral)
    End Sub

    Private ReadOnly _text As String
    Private ReadOnly _tone As String

    Friend ReadOnly Property Text As String
        Get
            Return _text
        End Get
    End Property

    Friend ReadOnly Property Tone As String
        Get
            Return _tone
        End Get
    End Property

    Friend Shared Function Ok(text As String) As CommandResult
        Return New CommandResult(text, ToneOk)
    End Function

    Friend Shared Function Warning(text As String) As CommandResult
        Return New CommandResult(text, ToneWarning)
    End Function

    Friend Shared Function Danger(text As String) As CommandResult
        Return New CommandResult(text, ToneDanger)
    End Function

    Friend Shared Function Neutral(text As String) As CommandResult
        Return New CommandResult(text, ToneNeutral)
    End Function

End Class
#End If
