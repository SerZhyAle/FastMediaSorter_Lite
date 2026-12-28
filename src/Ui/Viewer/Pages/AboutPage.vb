#If Not NETFRAMEWORK Then
Option Strict On
Imports System.Collections.Generic
Imports System.Globalization
Imports System.IO
Imports System.Threading.Tasks
Imports System.Windows.Forms
Imports Sza.UiKit.About
Imports Sza.UiKit.Model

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

    ''' <summary>Reports whether the animated wallpaper host is running (<see cref="WallpaperAutostart.IsHostRunning"/>); a test replaces it.</summary>
    Friend Shared IsWallpaperRunning As Func(Of Boolean) = AddressOf WallpaperAutostart.IsHostRunning

    ''' <summary>Starts the animated wallpaper CLI flag (<see cref="WallpaperAutostart.StartCli"/>); a test replaces it so no process starts.</summary>
    Friend Shared LaunchWallpaper As Func(Of String, Boolean) = AddressOf WallpaperAutostart.StartCli

    ''' <summary>Resolves the current program folder for Windows Defender exclusion; a test replaces it.</summary>
    Friend Shared ResolveDefenderFolder As Func(Of String) = AddressOf DefenderExclusion.CurrentProgramFolder

    ''' <summary>Adds the current program folder to Windows Defender exclusions; a test replaces it so no UAC prompt opens.</summary>
    Friend Shared AddDefenderExclusion As Func(Of DefenderExclusionResult) = AddressOf DefenderExclusion.AddCurrentProgramFolder

    ''' <summary>The running version without the part after "+" (the old <c>ShortSettingsVersion</c>; memory only).</summary>
    Friend Shared Function RunningVersion() As String
        Return KitAboutVersion.Normalize(Application.ProductVersion)
    End Function

    Friend Shared Function Node(ctx As ViewerPageContext) As PageNode
        Return New PageNode("about", Localization.T("О программе"), "app.info") With {
            .IdentityInk = "settingsNavAbout",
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
        Dim command As New KitCommand(id, Localization.T("Открыть"),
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
            Info("about_name", Localization.T("Название"), Function() KitHost.ProductDisplayName()),
            Info("about_intro", Localization.T("Описание"),
                 Function() Localization.T("Медиа- и файловый менеджер: просмотр и сортировка фото и видео одной клавишей, работа с файлами в папках, на серверах и устройствах.")),
            New InfoSetting("about_version", Localization.T("Версия")) With {
                .Value = Function() RunningVersion(),
                .IsData = True},
            LinkRow("about_author", Localization.T("Автор"), Localization.LtrValue(AboutAuthor.Line)),
            Info("about_updates", Localization.T("Обновления"),
                 Function() Localization.TF("Установлена версия {0}. Программа сама не проверяет обновления и ничего не скачивает: новые версии выходят на странице релизов GitHub, в winget и в Microsoft Store.", RunningVersion())),
            WallpaperRow())
    End Function

    ''' <summary>Dedicated animated wallpaper row (FMSWIN-1087). Building it touches nothing;
    ''' clicking probes the host state and starts install or settings through the replaceable delegates.</summary>
    Private Shared Function WallpaperRow() As ActionSetting
        Dim command As New KitCommand("about_wallpaper", Localization.T("Установить / настроить"),
            Function(c)
                Dim r As CommandResult = InvokeWallpaper()
                If r IsNot Nothing Then c.Session.Notify(r.Text, PageRows.ToneOf(r.Tone))
                Return Task.CompletedTask
            End Function) With {
            .Glyph = "view.screen"}
        Return New ActionSetting("about_wallpaper", Localization.T("Анимированные обои")) With {
            .Description = Localization.T("Анимированный фон рабочего стола Windows в стиле программы. Открывает установку или настройки обоев; можно отключить в любой момент."),
            .Commands = New KitCommand() {command}}
    End Function

    ''' <summary>Checks whether the wallpaper host is active and invokes <see cref="LaunchWallpaper"/>
    ''' with <c>--wallpaper-settings</c> or <c>--wallpaper-install</c>.</summary>
    Friend Shared Function InvokeWallpaper() As CommandResult
        Dim active As Boolean = False
        Try
            active = IsWallpaperRunning.Invoke()
        Catch ex As Exception
            AppFileLogger.LogException("About: checking animated wallpaper state", ex)
        End Try
        Dim flag As String = WallpaperAutostart.AboutButtonFlag(active)
        Try
            If LaunchWallpaper.Invoke(flag) Then
                Return CommandResult.Ok(If(active,
                    Localization.T("Открыты настройки анимированных обоев."),
                    Localization.T("Запущена установка анимированных обоев.")))
            End If
            Return CommandResult.Warning(Localization.T("Не удалось запустить управление анимированными обоями."))
        Catch ex As Exception
            AppFileLogger.LogException("About: launching animated wallpaper", ex)
            Return CommandResult.Warning(Localization.TF("Не удалось запустить управление анимированными обоями: {0}", FailureText.Describe(ex)))
        End Try
    End Function

    ' ---- 14.3 support ---------------------------------------------------------------------------------------------

    Private Shared Function SupportGroup(ctx As ViewerPageContext) As SettingGroup
        Dim send As New KitCommand("support_send_logs", Localization.T("Отправить логи автору"),
            Function(c) SendLogs(ctx, c)) With {
            .Glyph = "action.email"}
        Dim sendRow As New ActionSetting("support_send_logs", Localization.T("Отправка журналов")) With {
            .Description = Localization.T("Соберёт журналы работы программы в архив и создаст письмо автору. Ничего не отправляется без вашего подтверждения."),
            .Commands = New KitCommand() {send}}
        Return Group("support", Localization.T("Поддержка"), True,
            sendRow,
            LinkRow("project_help", Localization.T("Справка по программе"),
                    Localization.T("Встроенная справка на языке интерфейса. Если её нет на этом компьютере, откроется страница с темами на сайте.")),
            LinkRow("project_trust", Localization.T("Почему Windows предупреждает"),
                    Localization.T("Предупреждение SmartScreen, на что нажать и зачем нужны права администратора.")),
            DefenderExclusionRow(),
            LinkRow("project_email", Localization.T("Связаться с автором"),
                    Localization.T("Написать автору проекта по электронной почте.")))
    End Function

    ''' <summary>Adds the current program folder to Windows Defender exclusions via an explicit confirmation and UAC prompt (FMSWIN-1178).</summary>
    Private Shared Function DefenderExclusionRow() As ActionSetting
        Dim command As New KitCommand("support_defender_exclusion", Localization.T("Добавить в исключения"),
            Function(c) RunDefenderExclusion(c)) With {
            .Glyph = "action.secure",
            .Confirm = Function(c)
                           Dim folder As String = ResolveDefenderFolder.Invoke()
                           If String.IsNullOrEmpty(folder) Then Return Nothing
                           Return DefenderExclusionQuestion(folder)
                       End Function}
        Return New ActionSetting("support_defender_exclusion", Localization.T("Исключения Защитника Windows")) With {
            .Description = Localization.T("Добавляет папку программы в исключения Защитника Windows, чтобы избежать ложных срабатываний и замедления работы. Потребуются права администратора."),
            .Commands = New KitCommand() {command}}
    End Function

    Friend Shared Function DefenderExclusionQuestion(folder As String) As QuestionDialog
        Return PageRows.Question("q.defender-exclusion",
            Localization.T("Исключения Защитника Windows"),
            Localization.TF("Добавить папку программы в исключения Защитника Windows? Потребуются права администратора. Папка: {0}",
                            Localization.LtrValue(folder)),
            Localization.T("Добавить в исключения"))
    End Function

    Friend Shared Async Function RunDefenderExclusion(c As CommandContext) As Task
        Dim outcome As DefenderExclusionResult = Await Task.Run(AddDefenderExclusion)
        If c Is Nothing OrElse c.Session Is Nothing OrElse c.Session.Cancel.IsCancellationRequested Then Return
        Dim result As CommandResult = outcome.ToCommandResult()
        If result IsNot Nothing Then c.Session.Notify(result.Text, PageRows.ToneOf(result.Tone))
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
                    Localization.T("Как открыть папки ПК и телефона на других устройствах: домашняя сеть, доступ вне дома, постоянный сервер.")))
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
            answer = Await c.Session.ShowAsync(ConsentQuestion(package, Sub() RevealLogPackage.Invoke(package.Path)))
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

    ''' <summary>The consent question of the send-logs flow, shared with <see cref="SendLogsDialogs.Consent"/>.</summary>
    Friend Shared Function ConsentQuestion(package As LogPackage.LogPackageResult,
                                           Optional reveal As Action = Nothing) As QuestionDialog
        Return SendLogsDialogs.Consent(package, If(reveal, Sub() RevealLogPackage.Invoke(package.Path)))
    End Function
End Class
#End If
