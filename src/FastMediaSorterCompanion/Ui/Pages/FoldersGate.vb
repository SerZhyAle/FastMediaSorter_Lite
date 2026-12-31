Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Threading
Imports System.Threading.Tasks
Imports Sza.UiKit.Model

''' <summary>The one command that turns the server features on (structure/sm-folders.md 1.7, 5.6 row 9, 5.7.1).
''' Built once per page build; sm-shell and sm-settings call Create for their own entry points.</summary>
Friend NotInheritable Class ServerEnableCommand

    Private Sub New()
    End Sub

    Friend Shared Function Create(ctx As ManagerPageContext) As KitCommand
        Return New KitCommand("folders.gate.enable", Localization.T("Включить функции сервера.."),
            Async Function(c)
                ' The outcome is not read: a failure stays in the progress dialog with «retry».
                Await c.Session.RunAsync(EnableJob())
                If ServerFeatures.IsEnabled() Then ctx.ReportPartsChanged()
                Await c.Session.RefreshAsync()
            End Function) With {
            .Glyph = "action.run",
            .Rank = CommandRank.Primary,
            .Elevated = True,
            .Part = "sharing",
            .CanRun = Function(c) WorkerProcess.IsAvailable(),
            .Confirm = Function(c) Question()}
    End Function

    ''' <summary>The consent question (5.6 row 9). Friend: FolderDialogScenes builds it for the probe.</summary>
    Friend Shared Function Question() As QuestionDialog
        Return New QuestionDialog("server-enable", ShareText.ServerEnableTitle(), ShareText.ServerEnableBody()) With {
            .Severity = Tone.Neutral,
            .Answers = New DialogAnswer() {
                New DialogAnswer("cancel", Localization.T("Отмена"), AnswerRole.Cancel) With {.IsDefault = True},
                New DialogAnswer("enable", Localization.T("Включить"), AnswerRole.Affirmative) With {.Elevated = True}}}
    End Function

    ''' <summary>The progress step (5.7.1). Its id differs from the question's: one id per dialog.
    ''' <paramref name="attempt"/> replaces the elevated step for the probe, capture and timing scenes, which open
    ''' the dialog and must never raise a UAC prompt; the live command passes nothing.</summary>
    Friend Shared Function EnableJob(Optional attempt As Func(Of Task(Of ServerEnableOutcome)) = Nothing) As ProgressDialog
        Dim work As Func(Of Task(Of ServerEnableOutcome)) = attempt
        If work Is Nothing Then work = Function() Task.Run(Function() ServerEnableJob.Run(), CancellationToken.None)
        Return New ProgressDialog("server-enable-run", Localization.T("Включение общего доступа"),
            Async Function(sink, ct)
                sink.Report(Nothing, ShareText.ServerEnableWorking())     ' indeterminate
                Return JobOf(Await work())
            End Function) With {
            .CanCancel = False,                                 ' the elevated step takes no token
            .CloseWhenDone = True}
    End Function

    ''' <summary>The job result of an attempt. Friend: the failed preview of the dialog states it without a job.</summary>
    Friend Shared Function JobOf(r As ServerEnableOutcome) As JobResult
        Select Case r.Kind
            Case ServerEnableKind.Done : Return JobResult.Done(r.Text)
            Case ServerEnableKind.Unavailable : Return JobResult.Failed(r.Text, canRetry:=False)
            Case Else : Return JobResult.Failed(r.Text)     ' Declined, Failed: can retry
        End Select
    End Function

End Class

''' <summary>The Off content of the folders page while ServerFeatures.IsEnabled() is false (set G).</summary>
Friend NotInheritable Class FoldersGate

    Private Sub New()
    End Sub

    Friend Shared Function Build(ctx As ManagerPageContext) As SettingsPage
        Return New SettingsPage With {
            .ShowRowCounts = False,
            .Groups = New SettingGroup() {
                New SettingGroup("gate", Localization.T("Функции сервера выключены")) With {
                    .Collapsible = False,
                    .Rows = New SettingBase() {
                        New StateSetting("folders.gate.state", Localization.T("Функции сервера выключены")) With {
                            .Text = Function() Localization.T("Общий доступ к папкам запускает небольшую локальную службу и требует одного разрешения сетевого доступа Windows (один раз, с правами администратора). Пока это не включено, программа ничего не раздаёт."),
                            .Tone = Function() Tone.Warning},
                        New InfoSetting("folders.gate.what", Localization.T("Что произойдёт")) With {
                            .Value = Function() Localization.T("Программа запустит небольшую фоновую службу и добавит для неё разрешение сетевого доступа Windows. Windows один раз спросит подтверждения администратора. Пока раздача включена, отмеченные папки доступны по сети для чтения, а папки с разрешённой записью - и для записи. Если не отмечено «Только локальная сеть», программа также автоматически открывает доступ из интернета и проверяет его через внешний сервис.")},
                        New InfoSetting("folders.gate.undo", Localization.T("Как это забрать")) With {
                            .Value = Function() Localization.T("Выключить функции сервера можно в любой момент: Настройки - «Сеть и Wi-Fi» - «Выключить функции сервера..». Список папок и пароль сохранятся.")},
                        New ActionSetting("folders.gate.help", ShareText.TrustLinkText()) With {
                            .Commands = New KitCommand() {
                                New KitCommand("folders.gate.help.open", ShareText.TrustLinkText(),
                                    Function(c)
                                        NetworkInfo.OpenInBrowser(ShareText.TrustPageUrl())
                                        Return Task.CompletedTask
                                    End Function) With {.Glyph = "nav.open-external"}}}}}}}
    End Function

End Class
