Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Globalization
Imports System.IO
Imports System.Threading.Tasks
Imports Sza.UiKit.Model

''' <summary>W1 «Справка и о программе» (structure/sm-settings.md section 4, ticket FMSWIN-0401 slice 12-E).
''' Three groups: about, documentation, related projects. About comes first so the author block (ABOUT-PAGE 1.1 rule 3)
''' stands above every resource and related list.</summary>
Friend NotInheritable Class HelpPage

    Private Sub New()
    End Sub

    Friend Shared Function Node(ctx As ManagerPageContext) As PageNode
        Return New PageNode("help", Localization.T("Справка и о программе"), "app.info") With {
            .Purpose = Localization.T("Версия, лицензия, документация и помощь."),
            .IdentityInk = "settingsNavAbout",
            .HelpId = "share-main.help",
            .Content = Function() CType(Build(ctx), PageContent)}
    End Function

    Private Shared Function Build(ctx As ManagerPageContext) As SettingsPage
        Dim docGroup As New SettingGroup("documentation", Localization.T("Документация")) With {
            .InitiallyOpen = True,
            .Rows = New SettingBase() {
                New LinkSetting("managerWelcomeReplay", Localization.T("Первые шаги")) With {
                    .Description = Localization.T("Список шагов, с которых начинают работу с менеджером: что уже сделано и что осталось. Он находится на странице «Обзор»."),
                    .Glyph = "app.tour",
                    .TargetPage = "overview",
                    .TargetRow = "first-steps"},
                ProductLinkRow("managerHelp",
                               Localization.T("Справка по программе"),
                               Localization.T("Встроенная справка на языке интерфейса. Если её нет на этом компьютере, откроется страница с темами на сайте."),
                               ProductLinks.Help, "share-main.help"),
                WebLinkRow("publishGuide",
                           Localization.T("Как публиковать папки (сайт)"),
                           Localization.T("Пошаговая инструкция на сайте проекта: как открыть папки этого компьютера для телефона."),
                           Function() ShareLinks.Localized(ShareGuide.SiteGuideUrl),
                           part:="sharing"),
                RouterGuideRow(ctx),
                New ActionSetting("installServer", HostingText.InstallServerButton()) With {
                    .Description = HostingText.DownloadNote(),
                    .VisibleWhen = Function() Not ctx.IsPackaged AndAlso ctx.HostingProbe IsNot Nothing AndAlso
                                              Not ctx.HostingProbe.Installed AndAlso Not ctx.HostingProbe.CanSwitch,
                    .Commands = New KitCommand() {ServiceCommands.OpenServerPage("installServer", HostingText.InstallServerButton(), "action.install")}},
                New ActionSetting("installServerStore", HostingText.InstallServerButton()) With {
                    .Description = HostingText.SwitchUnavailablePackagedHint(),
                    .VisibleWhen = Function() ctx.IsPackaged AndAlso
                                              (ctx.HostingProbe Is Nothing OrElse (Not ctx.HostingProbe.Installed AndAlso Not ctx.HostingProbe.CanSwitch)),
                    .Commands = New KitCommand() {ServiceCommands.OpenServerPage("installServerStore", HostingText.InstallServerButton(), "action.install")}},
                WebLinkRow("portalServers",
                           Localization.T("ПК как постоянный сервер (портал)"),
                           Localization.T("Как настроить компьютер, который раздаёт папки круглосуточно, - на портале обмена медиа."),
                           Function() ShareLinks.ExchangePortalUrl("windows-servers")),
                WebLinkRow("portalEditions",
                           Localization.T("Редакции продукта (портал)"),
                           Localization.T("Чем различаются редакции продукта и какая из них что ставит, - на портале обмена медиа."),
                           Function() ShareLinks.ExchangePortalUrl("editions"))},
            .Commands = New KitCommand() {
                New KitCommand("eventLog", Localization.T("Открыть журнал событий в редакторе"),
                    Async Function(c)
                        If Not ManagementLog.Open(False) Then Await c.Session.ShowAsync(LogFailed())
                    End Function) With {.Glyph = "action.edit"},
                New KitCommand("eventLogFolder", Localization.T("Папка журнала событий.."),
                    Async Function(c)
                        If Not ManagementLog.Open(True) Then Await c.Session.ShowAsync(LogFailed())
                    End Function) With {.Glyph = "content.folder"},
                New KitCommand("trustPage", ShareText.TrustLinkText(),
                    Async Function(c)
                        Dim r As AddressOpenResult = AddressOpener.OpenTrustPage()
                        If Not r.Opened Then Await c.Session.ShowAsync(LinkFailed(r.ManualAddress))
                    End Function) With {
                    .Glyph = "nav.open-external",
                    .Availability = Function() If(ctx.IsPackaged, Availability.Absent, Availability.Ready)}}}

        Dim aboutGroup As New SettingGroup("about", Localization.T("О программе")) With {
            .InitiallyOpen = True,
            .Rows = New SettingBase() {
                New InfoSetting("managerDescription", KitHost.ProductDisplayName()) With {
                    .Value = Function() AboutText.Description(Function(id) ctx.HasPart(id))},
                New InfoSetting("partsNotInstalled", Localization.T("Сведения")) With {
                    .Value = Function()
                                 Dim missing As String = AboutText.NotInstalledList(Function(id) ctx.HasPart(id), AddressOf AboutText.LocalizedPartName)
                                 If String.IsNullOrEmpty(missing) Then Return ""
                                 Return Localization.TF("Не установлены на этом компьютере: {0}.", missing)
                             End Function,
                    .VisibleWhen = Function() AboutText.NotInstalledList(Function(id) ctx.HasPart(id), AddressOf AboutText.LocalizedPartName).Length > 0},
                New InfoSetting("managerVersion", Localization.T("Версия")) With {
                    .Value = Function() AboutText.Version(),
                    .IsData = True},
                ProductLinkRow("managerAuthor",
                               Localization.T("Автор"),
                               Localization.LtrValue(AboutAuthor.Line),
                               ProductLinks.Author, ""),
                ProductLinkRow("managerUpdates",
                               Localization.T("Новые версии"),
                               Localization.T("Программа сама не проверяет обновления и ничего не скачивает: новые версии выходят на странице релизов GitHub, в winget и в Microsoft Store."),
                               ProductLinks.Releases, ""),
                New ActionSetting("managerSupportBundle", Localization.T("Экспорт журналов для анализа")) With {
                    .Description = Localization.T("Собрать локальные серверные журналы для анализа, отправить автору или скопировать ZIP через Проводник."),
                    .Commands = New KitCommand() {
                        New KitCommand("managerSupportBundle", Localization.T("Экспорт журналов для анализа"),
                            Function(c) RunSendLogsAsync(c)) With {
                            .Glyph = "action.email",
                            .LiveCaption = Function() If(SendLogsCommand.Busy,
                                                         Localization.T("Сбор журналов.."),
                                                         Localization.T("Экспорт журналов для анализа"))}}},
                DefenderExclusionRow.Row(),
                ProductLinkRow("managerSite",
                               Localization.T("Сайт проекта"),
                               Localization.T("Описание возможностей, инструкции и материалы проекта."),
                               ProductLinks.Site, ""),
                ProductLinkRow("managerRepository",
                               "GitHub",
                               Localization.T("Исходный код, задачи и техническая документация."),
                               ProductLinks.Repository, ""),
                New InfoSetting("managerLicenseText", Localization.T("Лицензия")) With {
                    .Description = Localization.TF("Лицензия {0}. Текст читается из файла LICENSE, который поставляется вместе с программой; сеть не используется.", AboutText.LicenseName),
                    .Value = Function() AboutText.LicenseText(),
                    .Compute = Function(ct) Task.FromResult(AboutText.LicenseText()),
                    .LtrValue = True},
                ProductLinkRow("managerNotices",
                               Localization.T("Сторонние компоненты и лицензии"),
                               Localization.T("Используемые библиотеки и тексты их лицензий. Открывается файл рядом с программой; без него - страница на GitHub."),
                               ProductLinks.Notices, ""),
                ProductLinkRow("managerPrivacy",
                               Localization.T("Политика конфиденциальности"),
                               Localization.T("Как приложение обрабатывает пользовательские данные."),
                               ProductLinks.Privacy, ""),
                ProductLinkRow("managerContact",
                               Localization.T("Связаться с автором"),
                               Localization.T("Написать автору проекта по электронной почте."),
                               ProductLinks.Contact, "", glyph:="action.email")}}

        Dim relatedGroup As New SettingGroup("managerRelated", Localization.T("Связанные проекты")) With {
            .InitiallyOpen = True,
            .Description = Localization.T("Другие программы автора, которые работают вместе с этой. Страницы открываются только по щелчку."),
            .Rows = New SettingBase() {
                ProductLinkRow("managerRelatedAndroid",
                               Localization.T("Приложение для Android"),
                               Localization.T("Страница приложения для Android."),
                               ProductLinks.AndroidApp, ""),
                ProductLinkRow("managerRelatedDocHtml",
                               Localization.T("Сайт Doc HTML Translate"),
                               Localization.T("Описание возможностей, поддерживаемых форматов, установки и работы с документами и изображениями."),
                               ProductLinks.DocHtml, ""),
                ProductLinkRow("managerRelatedPortal",
                               Localization.T("Портал обмена медиа"),
                               Localization.T("Как открыть папки ПК и телефона на других устройствах: домашняя сеть, доступ вне дома, постоянный сервер."),
                               ProductLinks.Portal, "")}}

        Return New SettingsPage With {
            .ShowRowCounts = False,
            .Groups = New SettingGroup() {aboutGroup, docGroup, relatedGroup},
            .Refresh = Async Function(ct)
                           If ctx.IsFixture AndAlso ctx.ReadWorkerStatus Is Nothing Then Return
                           Await ctx.EnsureWorkerStatusAsync(ct)
                           If Not ctx.IsFixture AndAlso ctx.HostingProbe Is Nothing Then
                               ctx.HostingProbe = HostingProbe.TakeLocal(ctx.LastStatus)
                           End If
                       End Function,
            .RefreshEvery = TimeSpan.Zero,
            .Subscribe = Function(changed) ctx.OnFoldersChanged(changed)}
    End Function

    Private Shared Function ProductLinkRow(id As String, caption As String, description As String,
                                           linkKey As String, helpSurface As String,
                                           Optional glyph As String = "nav.open-external") As ActionSetting
        Return New ActionSetting(id, caption) With {
            .Description = description,
            .Commands = New KitCommand() {
                New KitCommand(id, caption,
                    Async Function(c)
                        Dim r As AddressOpenResult = AddressOpener.OpenProductLink(linkKey, helpSurface)
                        If Not r.Opened Then Await c.Session.ShowAsync(LinkFailed(r.ManualAddress))
                    End Function) With {.Glyph = glyph}}}
    End Function

    Private Shared Function WebLinkRow(id As String, caption As String, description As String,
                                       url As Func(Of String), Optional part As String = Nothing) As ActionSetting
        Return New ActionSetting(id, caption) With {
            .Description = description,
            .Part = part,
            .Commands = New KitCommand() {
                New KitCommand(id, caption,
                    Async Function(c)
                        Dim r As AddressOpenResult = AddressOpener.OpenAddress(url())
                        If Not r.Opened Then Await c.Session.ShowAsync(LinkFailed(r.ManualAddress))
                    End Function) With {.Glyph = "nav.open-external"}}}
    End Function

    Private Shared Function RouterGuideRow(ctx As ManagerPageContext) As ActionSetting
        Dim caption As String = Localization.T("Инструкция для моей модели роутера")
        Return New ActionSetting("routerGuide", caption) With {
            .Description = Localization.T("Спрашивает роутер в локальной сети, какая он модели, и открывает в браузере поиск инструкции по пробросу порта для неё."),
            .Part = "sharing",
            .EnabledWhen = Function() ctx.LastStatus IsNot Nothing AndAlso ctx.LastStatus.Running,
            .DisabledReason = Function() Localization.T("Раздача не запущена - пробрасывать пока нечего."),
            .Commands = New KitCommand() {
                New KitCommand("routerGuide", caption,
                    Function(c) RunRouterGuideAsync(c)) With {
                    .Glyph = "nav.open-external",
                    .CanRun = Function(c) ctx.LastStatus IsNot Nothing AndAlso ctx.LastStatus.Running,
                    .DisabledReason = Function(c) If(ctx.LastStatus IsNot Nothing AndAlso ctx.LastStatus.Running,
                                                     Nothing,
                                                     Localization.T("Раздача не запущена - пробрасывать пока нечего."))}}}
    End Function

    Private Shared Async Function RunRouterGuideAsync(c As CommandContext) As Task
        Dim identity As RouterIdentity = Nothing
        Await c.Session.RunInStatusAsync(Localization.T("Определяем роутер.."),
            Async Function(sink, ct)
                identity = Await RouterGuide.OpenSearchAsync()
            End Function)
        Dim name As String = If(identity IsNot Nothing, identity.DisplayName(), "")
        Dim line As String = If(name.Length > 0,
                                Localization.TF("Роутер: {0}", name),
                                Localization.T("Модель не определена - открыт общий поиск."))
        c.Session.Notify(line, Tone.Neutral)
    End Function

    Private Shared Function RunSendLogsAsync(c As CommandContext) As Task
        Return SendLogsCommand.RunAsync(
            c.Session.OwnerHandle,
            Function(title, work) c.Session.RunInStatusAsync(title, Function(sink, ct) work()),
            Async Function(package)
                Dim dlg As QuestionDialog = ConsentDialog(package, Not package.OverSizeLimit)
                Dim outcome As DialogOutcome = Await c.Session.ShowAsync(dlg)
                Return If(outcome IsNot Nothing, outcome.AnswerId, "cancel")
            End Function,
            Async Function(variantId, path)
                Await c.Session.ShowAsync(SendLogsNotice(variantId, path))
            End Function)
    End Function

    ' ---- Dialog builders (structure/sm-settings.md 5.4, 5.5) ----------------------------------------------------

    Friend Shared Function ConsentDialog(package As LogPackage.LogPackageResult, withinLimit As Boolean) As QuestionDialog
        Dim fileName As String = If(String.IsNullOrEmpty(package.Path), "fms-logs.zip", Path.GetFileName(package.Path))
        Dim sizeText As String = LogPackage.DescribeSize(package.SizeBytes)
        Dim lines As New List(Of String)()
        If Not withinLimit OrElse package.OverSizeLimit Then
            Dim mb As String = (LogPackage.MaxPackageBytes \ (1024L * 1024L)).ToString(CultureInfo.InvariantCulture)
            lines.Add(Localization.TF("Архив больше {0} МБ. Отправка через почтовую программу недоступна; скопируйте ZIP через Проводник.", mb))
        End If
        Dim isPartial As Boolean = package.IsPartial
        lines.Add(If(isPartial,
                     Localization.T("Архив неполный: часть журналов сокращена, пропущена или недоступна."),
                     Localization.T("Сбор доступных журналов завершён.")))
        If Not package.ServerSourcesFound Then
            lines.Add(Localization.T("Локальные серверные журналы не найдены. В архиве только доступная диагностика приложения; удалённые журналы не собираются."))
        End If
        lines.Add(Localization.T("Секреты удалены. Проверьте архив перед отправкой: в журналах могут остаться имена файлов. Программа ничего не отправляет сама."))

        Dim detailsList As New List(Of String)()
        detailsList.Add(Localization.TF("Путь к архиву: {0}", If(package.Path, "")))
        If package.Entries IsNot Nothing Then
            detailsList.AddRange(package.Entries)
        End If

        Dim answers As New List(Of DialogAnswer) From {
            New DialogAnswer("reveal", Localization.T("Показать в Проводнике"), AnswerRole.Other) With {.Glyph = "nav.open-external"},
            New DialogAnswer("cancel", Localization.T("Отмена"), AnswerRole.Cancel) With {.IsDefault = True}
        }
        If withinLimit Then
            answers.Add(New DialogAnswer("send", Localization.T("Отправить автору"), AnswerRole.Affirmative))
        End If

        Dim sev As Tone = If(isPartial OrElse Not withinLimit, Tone.Warning, Tone.Info)
        Return New QuestionDialog("send-logs-consent",
                                  Localization.T("Экспорт журналов для анализа"),
                                  Localization.TF("Готов архив {0} ({1}).", fileName, sizeText)) With {
            .Detail = String.Join(Environment.NewLine, lines),
            .Severity = sev,
            .Details = Function() detailsList,
            .Width = DialogWidth.Wide,
            .Answers = answers.ToArray()}
    End Function

    Friend Shared Function LinkFailed(address As String) As QuestionDialog
        Dim item As String = If(address, "")
        Return New QuestionDialog("open-link-failed",
                                  Localization.T("Открыть ссылку"),
                                  Localization.T("Не удалось открыть ссылку в браузере. Откройте её вручную.")) With {
            .Severity = Tone.Warning,
            .Details = Function() New String() {item},
            .Width = DialogWidth.Medium,
            .Answers = New DialogAnswer() {
                New DialogAnswer("ok", Localization.T("ОК"), AnswerRole.Affirmative) With {.IsDefault = True}}}
    End Function

    Friend Shared Function LogFailed() As QuestionDialog
        Return New QuestionDialog("open-log-failed",
                                  Localization.T("Журнал событий"),
                                  Localization.T("Не удалось открыть журнал. Проверьте доступ к папке и приложение для текстовых файлов.")) With {
            .Severity = Tone.Warning,
            .Width = DialogWidth.Narrow,
            .Answers = New DialogAnswer() {
                New DialogAnswer("ok", Localization.T("ОК"), AnswerRole.Affirmative) With {.IsDefault = True}}}
    End Function

    Friend Shared Function SendLogsNotice(variantId As String, path As String) As QuestionDialog
        Dim msg As String
        Dim sev As Tone = Tone.Info
        Dim width As DialogWidth = DialogWidth.Narrow
        Select Case variantId
            Case "reveal-failed"
                msg = Localization.T("Не удалось открыть Проводник. Скопируйте путь к архиву из окна проверки и откройте папку вручную.")
            Case "no-mail", "no-mail-handler"
                msg = Localization.TF("Почтовая программа не найдена. Архив сохранён. Полный путь к архиву: {0}", If(path, ""))
                width = DialogWidth.Medium
            Case "mailto-failed"
                msg = Localization.T("Открыть письмо с вложением не удалось. Архив сохранён; добавьте ZIP в письмо вручную. Путь можно скопировать из окна проверки.")
                width = DialogWidth.Medium
            Case Else
                msg = Localization.T("Не удалось собрать архив журналов. Подробности записаны в журнал программы.")
                sev = Tone.Warning
        End Select
        Return New QuestionDialog("send-logs-notice",
                                  Localization.T("Экспорт журналов для анализа"),
                                  msg) With {
            .Severity = sev,
            .Width = width,
            .Answers = New DialogAnswer() {
                New DialogAnswer("ok", Localization.T("ОК"), AnswerRole.Affirmative) With {.IsDefault = True}}}
    End Function

End Class
