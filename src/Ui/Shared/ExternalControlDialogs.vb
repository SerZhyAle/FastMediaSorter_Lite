#If Not NETFRAMEWORK Then
Option Strict On

Imports Sza.UiKit.Model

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

    ''' <summary>FMSWIN-0625 (WINDOW.md C2, REMOTE-CONTROL 0.11 rule 14): the confirmation before the controller sends a verb of a
    ''' class that may change the target's data, send it off the device, control its power or run the controller's text -
    ''' send-title with the class name, cancel holding the focus. 0.11 asks it for writes-user-data, leaves-machine and
    ''' device-power; 0.12 (FMSWIN-0630) adds runs-code. The ask set itself is decided in one place
    ''' (<see cref="RemoteControlRisks.AsksBeforeSend"/>).</summary>
    Friend Shared Function SendQuestion(className As String) As QuestionDialog
        Return New QuestionDialog("dlg-ec-send", ExternalControlWords.Text(ExternalControlKeys.SendTitle),
                                  ExternalControlWords.TextF(ExternalControlKeys.PromptKind, className)) With {
            .Severity = Tone.Warning,
            .Answers = New DialogAnswer() {
                New DialogAnswer("cancel", ExternalControlWords.Text(ExternalControlKeys.Cancel), AnswerRole.Cancel) With {.IsDefault = True},
                New DialogAnswer("send", ExternalControlWords.Text(ExternalControlKeys.Send), AnswerRole.Affirmative)}}
    End Function

End Class
#End If
