#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Collections.Generic
Imports System.Threading.Tasks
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

    ''' <summary>FMSWIN-0775 (WINDOW.md 0.19 section 4 T3): single confirmation before raising non-safe commands to always across
    ''' multiple commands or devices (dlg-ec-bulk-always), naming who and every non-safe class concerned.</summary>
    Friend Shared Function BulkAlwaysQuestion(who As String, classNames As IReadOnlyList(Of String)) As QuestionDialog
        Dim joinedClasses As String = If(classNames Is Nothing, String.Empty, String.Join(", ", classNames))
        Return New QuestionDialog("dlg-ec-bulk-always",
                                  ExternalControlWords.Text(ExternalControlKeys.AlwaysTitle),
                                  ExternalControlWords.TextF(ExternalControlKeys.BulkAlwaysBody, who, joinedClasses)) With {
            .Severity = Tone.Warning,
            .Answers = New DialogAnswer() {
                New DialogAnswer("cancel", ExternalControlWords.Text(ExternalControlKeys.Cancel), AnswerRole.Cancel) With {.IsDefault = True},
                New DialogAnswer("always", ExternalControlWords.Text(ExternalControlKeys.Always), AnswerRole.Affirmative)}}
    End Function

    ''' <summary>REMOTE-CONTROL 0.26 / WINDOW.md 0.26 section 4 T3: single confirmation for <c>bulk-all-to-all</c>
    ''' (dlg-ec-bulk-all-to-all), naming both listed and newly joining devices plus every non-safe class concerned.</summary>
    Friend Shared Function BulkAllToAllQuestion(classNames As IReadOnlyList(Of String)) As QuestionDialog
        Dim joinedClasses As String = If(classNames Is Nothing, String.Empty, String.Join(", ", classNames))
        Return New QuestionDialog("dlg-ec-bulk-all-to-all",
                                  ExternalControlWords.Text(ExternalControlKeys.AlwaysTitle),
                                  ExternalControlWords.TextF(ExternalControlKeys.BulkAllToAllBody, joinedClasses)) With {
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

    ''' <summary>FMSWIN-0759 (WINDOW.md 0.17 section 4 C2): named controller confirmation (<c>{action}: {deviceName}?</c>),
    ''' controller-side class wording without "this device", and extra <c>send-restart-after-sign-in</c> caution when
    ''' <c>device restart</c> carries <c>entry.remote.returns</c> <c>after-sign-in</c>.</summary>
    Friend Shared Function SendQuestion(actionLabel As String, deviceName As String, risk As RemoteControlRisk,
                                        Optional verbName As String = Nothing,
                                        Optional remoteReturns As String = Nothing) As QuestionDialog
        Dim title As String = If(Not String.IsNullOrWhiteSpace(actionLabel) AndAlso Not String.IsNullOrWhiteSpace(deviceName),
                                 ExternalControlWords.TextF(ExternalControlKeys.SendTitleNamed, actionLabel, deviceName),
                                 ExternalControlWords.Text(ExternalControlKeys.SendTitle))
        Dim body As String = ExternalControlWords.TextF(ExternalControlKeys.PromptKind, ExternalControlWords.SendClassName(risk))
        If String.Equals(verbName, "device restart", StringComparison.Ordinal) AndAlso
           String.Equals(remoteReturns, "after-sign-in", StringComparison.Ordinal) Then
            body &= Environment.NewLine & Environment.NewLine & ExternalControlWords.Text(ExternalControlKeys.SendRestartAfterSignIn)
        End If
        Return New QuestionDialog("dlg-ec-send", title, body) With {
            .Severity = Tone.Warning,
            .Answers = New DialogAnswer() {
                New DialogAnswer("cancel", ExternalControlWords.Text(ExternalControlKeys.Cancel), AnswerRole.Cancel) With {.IsDefault = True},
                New DialogAnswer("send", ExternalControlWords.Text(ExternalControlKeys.Send), AnswerRole.Affirmative)}}
    End Function

    ''' <summary>FMSWIN-0726 (REMOTE-CONTROL 0.15 rule 8): first-sign-in plain-language question. Equal-weight answers, no
    ''' default preselected, closing equals Not now, novice lexicon only.</summary>
    Friend Shared Function FirstSignInQuestion() As QuestionDialog
        Return New QuestionDialog("dlg-ec-first-signin",
                                  Localization.T("Другие ваши устройства"),
                                  Localization.T("Разрешить другим вашим устройствам в этой учётной записи присматривать за этим? Они смогут видеть его состояние и делать простые вещи, например ставить музыку на паузу. Для всего большего программа сначала спросит вас.")) With {
            .Severity = Tone.Info,
            .Answers = New DialogAnswer() {
                New DialogAnswer("not-now", Localization.T("Не сейчас"), AnswerRole.Cancel) With {.IsDefault = False},
                New DialogAnswer("yes", Localization.T("Да"), AnswerRole.Affirmative) With {.IsDefault = False}}}
    End Function

    ''' <summary>FMSWIN-0726 (REMOTE-CONTROL 0.15 rule 8): once per newly joined device while listening is on.</summary>
    Friend Shared Function NewDeviceJoinedQuestion(deviceName As String) As QuestionDialog
        Dim shownName As String = If(String.IsNullOrWhiteSpace(deviceName), Localization.T("неизвестное устройство"), deviceName.Trim())
        Return New QuestionDialog("dlg-ec-new-device",
                                  Localization.T("Другие ваши устройства"),
                                  Localization.TF("К вашей учётной записи подключилось новое устройство: {0}. Разрешить ему тоже присматривать за этим?", shownName)) With {
            .Severity = Tone.Info,
            .Answers = New DialogAnswer() {
                New DialogAnswer("not-now", Localization.T("Не сейчас"), AnswerRole.Cancel) With {.IsDefault = False},
                New DialogAnswer("yes", Localization.T("Да"), AnswerRole.Affirmative) With {.IsDefault = False}}}
    End Function

    ''' <summary>FMSWIN-0778 (REMOTE-CONTROL 0.21, WINDOW.md section 2): the two-row External control group placed on the
    ''' Settings page that holds the exchange connection (<c>switch</c> with <c>switch-note</c>, and always-enabled <c>open</c>).
    ''' Turning the switch on opens the External control window on <c>view-this</c> at <c>t3</c>; turning it off opens nothing.</summary>
    Friend Shared Function SettingsGroup(switchKey As String,
                                         readPorts As Func(Of ExternalControlPorts),
                                         openWindow As Action(Of Boolean),
                                         Optional part As String = Nothing) As SettingGroup
        Return New SettingGroup(ExternalControlKeys.Name, ExternalControlWords.Text(ExternalControlKeys.Name)) With {
            .InitiallyOpen = True,
            .Collapsible = True,
            .Part = part,
            .Rows = New SettingBase() {
                New BoolSetting(ExternalControlKeys.Switch, ExternalControlWords.Text(ExternalControlKeys.Switch)) With {
                    .Key = switchKey,
                    .HelpAnchor = "external-control",
                    .Description = ExternalControlWords.Text(ExternalControlKeys.SwitchNote),
                    .Read = Function()
                                Dim p As ExternalControlPorts = If(readPorts Is Nothing, Nothing, readPorts.Invoke())
                                Return p IsNot Nothing AndAlso p.Switch IsNot Nothing AndAlso p.Switch.IsOn
                            End Function,
                    .Write = Sub(v)
                                 Dim p As ExternalControlPorts = If(readPorts Is Nothing, Nothing, readPorts.Invoke())
                                 If p IsNot Nothing AndAlso p.Switch IsNot Nothing AndAlso p.Switch.SetByPerson(v) Then
                                     If v AndAlso openWindow IsNot Nothing Then openWindow.Invoke(True)
                                 End If
                             End Sub,
                    .DefaultValue = Function() False},
                New ActionSetting("ec-open-row", ExternalControlWords.Text(ExternalControlKeys.Open)) With {
                    .SearchOnlyCaption = True,
                    .Commands = New KitCommand() {
                        New KitCommand(ExternalControlKeys.Open, ExternalControlWords.Text(ExternalControlKeys.Open),
                            Function(c)
                                If openWindow IsNot Nothing Then openWindow.Invoke(False)
                                Return Task.CompletedTask
                            End Function) With {.Glyph = "nav.open-external"}}}}}
    End Function

End Class
#End If
