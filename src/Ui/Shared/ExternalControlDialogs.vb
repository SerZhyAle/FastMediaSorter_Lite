#If Not NETFRAMEWORK Then
Option Strict On

Imports Fms.UiKit.Model

''' <summary>Shared external-control confirmation dialogs compiled by both the mainline viewer and Share Manager.</summary>
Friend NotInheritable Class ExternalControlDialogs

    Private Sub New()
    End Sub

    ''' <summary>Confirmation before trusting a remote device permanently (dlg-ec-always).</summary>
    Friend Shared Function AlwaysQuestion(deviceName As String) As QuestionDialog
        Return New QuestionDialog("dlg-ec-always", ExternalControlWords.Text(ExternalControlKeys.AlwaysTitle),
                                  ExternalControlWords.TextF(ExternalControlKeys.AlwaysBody, deviceName)) With {
            .Severity = Tone.Warning,
            .Answers = New DialogAnswer() {
                New DialogAnswer("cancel", ExternalControlWords.Text(ExternalControlKeys.Cancel), AnswerRole.Cancel) With {.IsDefault = True},
                New DialogAnswer("always", ExternalControlWords.Text(ExternalControlKeys.Always), AnswerRole.Affirmative)}}
    End Function

End Class
#End If
