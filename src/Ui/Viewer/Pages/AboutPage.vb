#If Not NETFRAMEWORK Then
Option Strict On
Imports System.Collections.Generic
Imports System.Globalization
Imports System.IO
Imports System.Threading.Tasks
Imports System.Windows.Forms
Imports Fms.UiKit.Model

''' <summary>Page `about` of the window `settings` (structure/v-settings-a.md section 14, slice 20-F2). No stored value and no
''' <c>Refresh</c>: building the page opens no address, reads no file and contacts nothing (SETTINGS-NAVIGATION 2.0 section 3
''' rule 3.4); an address is built and opened by the <c>Run</c> of its command, on a click.</summary>
Friend NotInheritable Class AboutPage
    Private Sub New()
    End Sub

    ''' <summary>Opens a link address (<see cref="AboutLinks.Open"/>); a test replaces it so no browser starts.</summary>
    Friend Shared OpenLink As Func(Of String, CommandResult) = AddressOf AboutLinks.Open

    ''' <summary>Sweeps old archives and builds the log archive (<c>LogPackage</c>); a test replaces it.</summary>
    Friend Shared BuildLogPackage As Func(Of LogPackage.LogPackageResult) =
        Function()
            LogPackage.SweepOldPackages()
            Return LogPackage.Build()
        End Function

    ''' <summary>Hands the archive to the mail client (<see cref="LogPackageHandoff.Send"/>); a test replaces it.</summary>
    Friend Shared SendLogPackage As Func(Of String, LogPackagePorts, CommandResult) = AddressOf LogPackageHandoff.Send

    ''' <summary>Shows the archive in its folder (<see cref="LogPackageHandoff.Reveal"/>); a test replaces it.</summary>
    Friend Shared RevealLogPackage As Action(Of String) = AddressOf LogPackageHandoff.Reveal

    ''' <summary>The running version without the part after "+" (the old <c>ShortSettingsVersion</c>; memory only).</summary>
    Friend Shared Function RunningVersion() As String
        Return Application.ProductVersion.Split("+"c)(0)
    End Function

    Friend Shared Function Node(ctx As ViewerPageContext) As PageNode
        Return New PageNode("about", Localization.T("О программе"), "app.info") With {
            .Purpose = Localization.T("Версия программы, поддержка, ссылки на сайты и связанные проекты."),
            .HelpId = "settings.about",
            .Content = Function() Build(ctx)}
    End Function

    Private Shared Function Build(ctx As ViewerPageContext) As SettingsPage
        Return New SettingsPage With {
            .Groups = New SettingGroup() {BasicGroup(), SupportGroup(ctx), LinksGroup(), RelatedGroup()}}
    End Function

    Private Shared Function Info(id As String, caption As String, value As Func(Of String)) As InfoSetting
        Return New InfoSetting(id, caption) With {.Value = value}
    End Function

    ''' <summary>Structure 14.6: a row that opens an address is an ActionSetting with ONE command of the same id.</summary>
    Private Shared Function LinkRow(id As String, caption As String, description As String) As ActionSetting
        Dim command As New KitCommand(id, caption,
            Function(c)
                Dim r As CommandResult = OpenLink.Invoke(AboutLinks.Address(id))
                If r IsNot Nothing Then c.Session.Notify(r.Text, PageRows.ToneOf(r.Tone))
                Return Task.CompletedTask
            End Function) With {
            .Glyph = "nav.open-external"}
        Return New ActionSetting(id, caption) With {
            .Description = description,
            .Commands = New KitCommand() {command}}
    End Function

    Private Shared Function Group(id As String, caption As String, open As Boolean, ParamArray rows As SettingBase()) As SettingGroup
        Return New SettingGroup(id, caption) With {
            .InitiallyOpen = open,
            .Collapsible = True,
            .Rows = rows}
    End Function

    ' ---- 14.2 basic -----------------------------------------------------------------------------------------------

    Private Shared Function BasicGroup() As SettingGroup
        Return Group("basic", Localization.T("Версия и обновления"), True,
            Info("about_name", Localization.T("Название"), Function() ProductNames.Full),
            Info("about_intro", Localization.T("Описание"),
                 Function() Localization.T("Медиа- и файловый менеджер: просмотр и сортировка фото и видео одной клавишей, работа с файлами в папках, на серверах и устройствах.")),
            New InfoSetting("about_version", Localization.T("Версия")) With {
                .Value = Function() RunningVersion(),
                .IsData = True},
            LinkRow("about_author", Localization.T("Автор"), Localization.LtrValue(AboutAuthor.Line)),
            Info("about_updates", Localization.T("Обновления"),
                 Function() Localization.TF("Установлена версия {0}. Программа сама не проверяет обновления и ничего не скачивает: новые версии выходят на странице релизов GitHub, в winget и в Microsoft Store.", RunningVersion())))
    End Function

    ' ---- 14.3 support ---------------------------------------------------------------------------------------------

    Private Shared Function SupportGroup(ctx As ViewerPageContext) As SettingGroup
        Dim send As New KitCommand("support_send_logs", Localization.T("Отправить логи автору"),
            Function(c) SendLogs(ctx, c)) With {
            .Glyph = "action.email"}
        Dim sendRow As New ActionSetting("support_send_logs", Localization.T("Отправить логи автору")) With {
            .Description = Localization.T("Соберёт журналы работы программы в архив и создаст письмо автору. Ничего не отправляется без вашего подтверждения."),
            .Commands = New KitCommand() {send}}
        Return Group("support", Localization.T("Поддержка"), True,
            sendRow,
            LinkRow("project_help", Localization.T("Справка по программе"),
                    Localization.T("Встроенная справка на языке интерфейса. Если её нет на этом компьютере, откроется страница с темами на сайте.")),
            LinkRow("project_trust", Localization.T("Почему Windows предупреждает"),
                    Localization.T("Предупреждение SmartScreen, на что нажать и зачем нужны права администратора.")),
            LinkRow("project_email", Localization.T("Связаться с автором"),
                    Localization.T("Написать автору проекта по электронной почте.")))
    End Function

    ' ---- 14.4 links -----------------------------------------------------------------------------------------------

    Private Shared Function LinksGroup() As SettingGroup
        Return Group("links", Localization.T("Лицензии и сайты"), True,
            LinkRow("project_site", Localization.T("Сайт проекта"),
                    Localization.T("Описание возможностей, инструкции и материалы проекта.")),
            LinkRow("project_github", "GitHub",
                    Localization.T("Исходный код, задачи и техническая документация.")),
            LinkRow("project_releases", Localization.T("Новые версии"),
                    Localization.T("Список опубликованных версий и файлов для установки.")),
            LinkRow("project_privacy", Localization.T("Политика конфиденциальности"),
                    Localization.T("Как приложение обрабатывает пользовательские данные.")),
            LinkRow("project_license", Localization.T("Лицензия MIT"),
                    Localization.T("Текст лицензии MIT открывается из файла рядом с программой; без него - со страницы на GitHub.")),
            LinkRow("project_notices", Localization.T("Сторонние компоненты и лицензии"),
                    Localization.T("Используемые библиотеки и тексты их лицензий. Открывается файл рядом с программой; без него - страница на GitHub.")))
    End Function

    ' ---- 14.5 related ---------------------------------------------------------------------------------------------

    Private Shared Function RelatedGroup() As SettingGroup
        Dim related As SettingGroup = Group("related", Localization.T("Связанные проекты"), False,
            Info("doc_html_intro", "Doc HTML Translate",
                 Function() Localization.T("Преобразует EPUB, PDF и другие документы в локальный HTML с оглавлением и переводом в браузере. Для изображений, сканов и комиксов создаёт переводимый OCR-слой.")),
            LinkRow("doc_html_site", Localization.T("Сайт Doc HTML Translate"),
                    Localization.T("Описание возможностей, поддерживаемых форматов, установки и работы с документами и изображениями.")),
            LinkRow("related_android", Localization.T("Приложение для Android"),
                    Localization.T("Страница приложения для Android.")),
            LinkRow("related_portal", Localization.T("Портал обмена медиа"),
                    Localization.T("Как открыть папки ПК и телефона на других устройствах: домашняя сеть, проброс порта, постоянный сервер.")))
        related.Description = Localization.T("Другие программы автора, которые работают вместе с этой. Страницы открываются только по щелчку.")
        Return related
    End Function

    ' ---- 14.7 support_send_logs -----------------------------------------------------------------------------------

    ''' <summary>Structure 14.7: builds the archive off the UI thread, asks the consent (the archive name, size and entries,
    ''' the warning about file names, the size ceiling), then hands the archive to the mail client. «Открыть архив» shows the
    ''' archive and asks again; any answer other than «Отправить» deletes it. The program opens no network connection.</summary>
    Friend Shared Async Function SendLogs(ctx As ViewerPageContext, c As CommandContext) As Task
        Dim package As LogPackage.LogPackageResult = Nothing
        Try
            package = Await Task.Run(BuildLogPackage)
        Catch ex As Exception
            AppFileLogger.LogException("Settings send-logs", ex)
            c.Session.Notify(Localization.TF("Не удалось собрать архив: {0}", FailureText.Describe(ex)), Tone.Warning)
            Return
        End Try

        ' The window is modeless and the build takes a while: nobody is left to ask when it closed meanwhile.
        If c.Session.Cancel.IsCancellationRequested Then
            If Not String.IsNullOrEmpty(package.Path) Then LogPackageHandoff.Delete(package.Path)
            Return
        End If

        If String.IsNullOrEmpty(package.Path) Then
            c.Session.Notify(Localization.TF("Не удалось собрать архив: {0}", FailureText.Describe(package.Failure)), Tone.Warning)
            Return
        End If

        Dim answer As DialogOutcome = Nothing
        Do
            answer = Await c.Session.ShowAsync(ConsentQuestion(package))
            If Not String.Equals(answer.AnswerId, "open", StringComparison.Ordinal) Then Exit Do
            RevealLogPackage.Invoke(package.Path)
        Loop

        If String.Equals(answer.AnswerId, "send", StringComparison.Ordinal) AndAlso Not package.OverSizeLimit Then
            Dim handoff As CommandResult = SendLogPackage.Invoke(package.Path, ctx.Host.LogPackagePortsFor(c.Session.OwnerHandle))
            If handoff IsNot Nothing Then c.Session.Notify(handoff.Text, PageRows.ToneOf(handoff.Tone))
        Else
            LogPackageHandoff.Delete(package.Path)
        End If
    End Function

    ''' <summary>The consent question of the send-logs flow (the texts of <c>Table_Form.SendLogs.vb</c>). «Отправить» is left
    ''' out while the archive is over the mail ceiling, as the old dialog disabled it.</summary>
    Friend Shared Function ConsentQuestion(package As LogPackage.LogPackageResult) As QuestionDialog
        Dim detail As String = Localization.T("В журнале есть пути и имена файлов, которые вы открывали, и названия ваших каталогов. Откройте архив и посмотрите, что уходит, если это важно.")
        If package.OverSizeLimit Then
            detail &= Environment.NewLine & Localization.TF("Архив получился больше {0} МБ - такое письмо почта не пропустит. Откройте архив и пришлите только нужное.",
                                                            (LogPackage.MaxPackageBytes \ (1024L * 1024L)).ToString(CultureInfo.InvariantCulture))
        End If
        Dim entries As IReadOnlyList(Of String) = If(package.Entries, New List(Of String)())
        Dim answers As New List(Of DialogAnswer) From {
            New DialogAnswer("open", Localization.T("Открыть архив"), AnswerRole.Other) With {
                .Glyph = "nav.open-external", .IsDefault = package.OverSizeLimit},
            New DialogAnswer("cancel", Localization.T("Отмена"), AnswerRole.Cancel)}
        If Not package.OverSizeLimit Then
            answers.Add(New DialogAnswer("send", Localization.T("Отправить"), AnswerRole.Affirmative) With {
                .Glyph = "action.confirm", .IsDefault = True})
        End If
        Return New QuestionDialog("q.send-logs", Localization.T("Отправить логи автору"),
                                  Localization.TF("Готов архив {0} ({1}).", Path.GetFileName(package.Path), LogPackage.DescribeSize(package.SizeBytes))) With {
            .Detail = detail,
            .Severity = If(package.OverSizeLimit, Tone.Warning, Tone.Neutral),
            .Details = Function() entries,
            .Answers = answers.ToArray()}
    End Function
End Class
#End If
