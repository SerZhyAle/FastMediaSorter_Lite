#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Collections.Generic
Imports System.Threading.Tasks
Imports Sza.UiKit.Model

''' <summary>Shared external-control confirmation dialogs compiled by both the mainline viewer and Share Manager.</summary>
Friend NotInheritable Class ExternalControlDialogs

    Private Sub New()
    End Sub

    ''' <summary>Id of the confirmation dialog shown before removing a device from "My devices" (WINDOW.md 0.37 section 4a).</summary>
    Friend Const RemoveMyDeviceDialogId As String = "dlg-my-device-remove"
    ''' <summary>Id of the confirmation dialog shown before batch-removing long-offline unlinked records.</summary>
    Friend Const CleanOldUnlinkedDialogId As String = "dlg-my-devices-clean-old"
    ''' <summary>FMSWIN-1540: id and answer ids of the coordinated "Sign out on this device" confirmation dialog.</summary>
    Friend Const SignOutThisDeviceDialogId As String = "dlg-my-devices-sign-out"
    Friend Const SignOutThisOnlyAnswer As String = "this-only"
    Friend Const SignOutAllProgramsAnswer As String = "all-programs"

    ''' <summary>FMSWIN-1540: confirmation dialog for signing out on this PC, offering "all programs" when another
    ''' program on this PC is also linked to the account. Cancel holds initial focus.</summary>
    Friend Shared Function SignOutThisDeviceQuestion(hasOtherPrograms As Boolean,
                                                     Optional dialogId As String = SignOutThisDeviceDialogId) As QuestionDialog
        Dim answers As New List(Of DialogAnswer) From {
            New DialogAnswer("cancel", ExternalControlWords.Text(ExternalControlKeys.Cancel), AnswerRole.Cancel) With {.IsDefault = True}}
        If hasOtherPrograms Then
            answers.Add(New DialogAnswer(SignOutThisOnlyAnswer, ExternalControlWords.SignOutThisOnlyButton(), AnswerRole.Destructive))
            answers.Add(New DialogAnswer(SignOutAllProgramsAnswer, ExternalControlWords.SignOutAllProgramsButton(), AnswerRole.Destructive))
        Else
            answers.Add(New DialogAnswer(SignOutThisOnlyAnswer, ExternalControlWords.SignOutOnThisDeviceText(), AnswerRole.Destructive))
        End If
        Return New QuestionDialog(If(String.IsNullOrWhiteSpace(dialogId), SignOutThisDeviceDialogId, dialogId),
                                  ExternalControlWords.SignOutOnThisDeviceText(),
                                  ExternalControlWords.SignOutThisDevicePrompt()) With {
            .Detail = If(hasOtherPrograms, ExternalControlWords.SignOutAllProgramsDetail(), ExternalControlWords.SignOutThisOnlyDetail()),
            .Severity = Tone.Warning,
            .Answers = answers.ToArray()}
    End Function

    ''' <summary>One display line naming a long-offline unlinked record in the cleanup confirmation list.</summary>
    Friend Shared Function CleanOldItemLine(displayLabel As String, presenceText As String) As String
        Dim label As String = If(displayLabel, String.Empty).Trim()
        Dim presence As String = If(presenceText, String.Empty).Trim()
        If label.Length = 0 Then Return presence
        If presence.Length = 0 Then Return Localization.LtrValue(label)
        Return Localization.LtrValue(label) & " - " & presence
    End Function

    ''' <summary>Confirmation before batch-removing long-offline unlinked records from the account. Cancel holds initial focus.</summary>
    Friend Shared Function CleanOldUnlinkedQuestion(items As IReadOnlyList(Of String)) As QuestionDialog
        Dim list As IReadOnlyList(Of String) = If(items, Array.Empty(Of String)())
        Return New QuestionDialog(CleanOldUnlinkedDialogId,
                                  ExternalControlWords.Text(ExternalControlKeys.MyDevicesUnlinked),
                                  ExternalControlWords.TextF(ExternalControlKeys.MyDevicesCleanOldTitle, list.Count)) With {
            .Detail = ExternalControlWords.Text(ExternalControlKeys.MyDevicesCleanOldBody),
            .Details = Function() list,
            .Severity = Tone.Warning,
            .Answers = New DialogAnswer() {
                New DialogAnswer("cancel", ExternalControlWords.Text(ExternalControlKeys.Cancel), AnswerRole.Cancel) With {.IsDefault = True},
                New DialogAnswer(ExternalControlKeys.MyDevicesRemove, ExternalControlWords.Text(ExternalControlKeys.MyDevicesRemove), AnswerRole.Destructive)}}
    End Function

    ''' <summary>Quiet line reporting how many long-offline unlinked records were removed.</summary>
    Friend Shared Function CleanedOldUnlinkedNotice(count As Integer) As String
        Return ExternalControlWords.TextF(ExternalControlKeys.MyDevicesCleanOldDone, count)
    End Function

    ''' <summary>Best display name for a device in the Remove confirmation and post-removal line.</summary>
    Friend Shared Function DeviceNameForRemove(deviceName As String, fallbackLabel As String) As String
        If Not String.IsNullOrWhiteSpace(deviceName) Then Return deviceName.Trim()
        If Not String.IsNullOrWhiteSpace(fallbackLabel) Then Return fallbackLabel.Trim()
        Return ExternalControlWords.Text(ExternalControlKeys.MyDevices)
    End Function

    ''' <summary>Confirmation before removing a linked or unlinked device from "My devices" (WINDOW.md 0.37 section 4a,
    ''' DEVICE-EXCHANGE 1.53 item JT). Cancel holds initial focus and answers Enter/Escape.</summary>
    Friend Shared Function RemoveMyDeviceQuestion(deviceName As String) As QuestionDialog
        Return New QuestionDialog(RemoveMyDeviceDialogId,
                                  ExternalControlWords.Text(ExternalControlKeys.MyDevices),
                                  ExternalControlWords.TextF(ExternalControlKeys.MyDevicesRemoveTitle, ShownMyDeviceName(deviceName))) With {
            .Detail = ExternalControlWords.Text(ExternalControlKeys.MyDevicesRemoveBody),
            .Severity = Tone.Warning,
            .Answers = New DialogAnswer() {
                New DialogAnswer("cancel", ExternalControlWords.Text(ExternalControlKeys.Cancel), AnswerRole.Cancel) With {.IsDefault = True},
                New DialogAnswer(ExternalControlKeys.MyDevicesRemove, ExternalControlWords.Text(ExternalControlKeys.MyDevicesRemove), AnswerRole.Destructive)}}
    End Function

    ''' <summary>FMSWIN-1595: confirmation before removing all program records of one computer in a single step.</summary>
    Friend Shared Function RemoveComputerQuestion(computerName As String, programLabels As IReadOnlyList(Of String)) As QuestionDialog
        If programLabels Is Nothing OrElse programLabels.Count <= 1 Then
            Return RemoveMyDeviceQuestion(computerName)
        End If
        Dim shownLabels As String() = programLabels.Where(Function(l) Not String.IsNullOrWhiteSpace(l)).Select(Function(l) Localization.LtrValue(l.Trim())).ToArray()
        Return New QuestionDialog(RemoveMyDeviceDialogId,
                                  ExternalControlWords.Text(ExternalControlKeys.MyDevices),
                                  ExternalControlWords.TextF(ExternalControlKeys.MyDevicesRemoveTitle, ShownMyDeviceName(computerName))) With {
            .Detail = Localization.TF("Будут удалены все программы на этом компьютере ({0}). Они больше не смогут открывать ваши файлы. Чтобы вернуть их, нужно будет связать их снова.", shownLabels.Length),
            .Details = Function() shownLabels,
            .Severity = Tone.Warning,
            .Answers = New DialogAnswer() {
                New DialogAnswer("cancel", ExternalControlWords.Text(ExternalControlKeys.Cancel), AnswerRole.Cancel) With {.IsDefault = True},
                New DialogAnswer(ExternalControlKeys.MyDevicesRemove, ExternalControlWords.Text(ExternalControlKeys.MyDevicesRemove), AnswerRole.Destructive)}}
    End Function

    ''' <summary>FMSWIN-1595: label for the submenu that removes a single program inside a computer row.</summary>
    Friend Shared Function RemoveOneProgramCaption() As String
        Return Localization.T("Удалить одну программу")
    End Function

    ''' <summary>Quiet post-removal line naming the device that was removed (WINDOW.md 0.37 section 4a).</summary>
    Friend Shared Function RemovedMyDeviceNotice(deviceName As String) As String
        Return ExternalControlWords.TextF(ExternalControlKeys.MyDevicesRemovedDone, ShownMyDeviceName(deviceName))
    End Function

    Private Shared Function ShownMyDeviceName(deviceName As String) As String
        If String.IsNullOrWhiteSpace(deviceName) Then Return ExternalControlWords.Text(ExternalControlKeys.MyDevices)
        Return Localization.LtrValue(deviceName.Trim())
    End Function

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
        Dim isLinked As Func(Of Boolean) =
            Function() readPorts IsNot Nothing AndAlso ExternalControlPanel.IsPersonalLinked(readPorts.Invoke())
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
                    .DefaultValue = Function() False,
                    .VisibleWhen = Function() Not isLinked()},
                ExternalControlPanel.PersonalModeRow(isLinked, Nothing),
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
