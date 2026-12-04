#If Not NETFRAMEWORK Then
Option Strict On
Imports System.Threading.Tasks
Imports Fms.UiKit.Model

''' <summary>Page `companion-programs` of the window `settings` (FMSWIN-0521). Lists optional local components
''' (with launchers when installed) and sibling SZA family programs with canonical links. No stored value and
''' no <c>Refresh</c>: building the page contacts nothing; links open on click only.</summary>
Friend NotInheritable Class CompanionProgramsPage
    Private Sub New()
    End Sub

    ''' <summary>Opens a link address (<see cref="AboutLinks.Open"/>); a test replaces it so no browser starts.</summary>
    Friend Shared OpenLink As Func(Of String, CommandResult) = AddressOf AboutLinks.Open

    Friend Shared Function Node(ctx As ViewerPageContext) As PageNode
        Return New PageNode("companion-programs", Localization.T("Сопутствующие программы"), "content.apps") With {
            .IdentityInk = "settingsNavGeneral",
            .Purpose = Localization.T("Дополнительные компоненты для этого компьютера и другие программы семейства SZA."),
            .HelpId = "settings.companion-programs",
            .Content = Function() Build(ctx)}
    End Function

    Friend Shared Function Build(ctx As ViewerPageContext) As SettingsPage
        Return New SettingsPage With {
            .Groups = New SettingGroup() {ComponentsGroup(ctx), FamilyGroup()}}
    End Function

    Private Shared Function ComponentsGroup(ctx As ViewerPageContext) As SettingGroup
        Dim shareRow As New ActionSetting("comp_share_manager", ProductNames.ShareManager) With {
            .Description = Localization.T("Открывает папки этого компьютера для телефона по SFTP и QR-коду, подключает ПК к учётной записи обмена и ведёт живые трансляции."),
            .Commands = New KitCommand() {
                New KitCommand("open_share_manager", Localization.T("Открыть менеджер"),
                    Function(c)
                        ctx.Host.OpenShareManagerWindow()
                        Return Task.CompletedTask
                    End Function) With {
                    .Glyph = "action.share",
                    .Availability = Function() If(ctx.Host.ShareComponentInstalled() AndAlso
                                                  (ctx.Host.SharingComponentInstalled() OrElse ctx.Host.SchedulingComponentInstalled()),
                                                  Availability.Ready, Availability.Absent)}}}

        Dim scheduledRow As New ActionSetting("comp_scheduled", Localization.T("Операции по расписанию")) With {
            .Description = Localization.T("Копирование, перемещение, удаление, архивирование и резервное копирование по расписанию с предпросмотром и журналом; работает в текущей сессии Windows вместе с Share Manager."),
            .Commands = New KitCommand() {
                New KitCommand("open_scheduled_operations", Localization.T("Открыть расписание"),
                    Function(c)
                        ctx.Host.OpenScheduledOperationsWindow()
                        Return Task.CompletedTask
                    End Function) With {
                    .Glyph = "app.schedule",
                    .Availability = Function() If(ctx.Host.ShareComponentInstalled() AndAlso
                                                  ctx.Host.SchedulingComponentInstalled(),
                                                  Availability.Ready, Availability.Absent)}}}

        Dim exchangeRow As New ActionSetting("comp_exchange_server", ProductNames.ExchangeServer) With {
            .Description = Localization.T("Отдельный сервер, который вы запускаете сами: устройства вашей учётной записи находят друг друга через него, когда прямое подключение недоступно."),
            .Commands = New KitCommand() {
                New KitCommand("open_exchange_server", Localization.T("Открыть сервер обмена"),
                    Function(c)
                        ctx.Host.OpenExchangeServerWindow()
                        Return Task.CompletedTask
                    End Function) With {
                    .Glyph = "source.exchange-server",
                    .Availability = Function() If(ctx.Host.ShareComponentInstalled() AndAlso
                                                  ctx.Host.ExchangeServerComponentInstalled(),
                                                  Availability.Ready, Availability.Absent)}}}

        Return New SettingGroup("components", Localization.T("Компоненты на этом компьютере")) With {
            .InitiallyOpen = True,
            .Collapsible = True,
            .Rows = New SettingBase() {shareRow, scheduledRow, exchangeRow}}
    End Function

    Private Shared Function FamilyGroup() As SettingGroup
        Dim group As New SettingGroup("family", Localization.T("Другие программы семейства SZA")) With {
            .InitiallyOpen = True,
            .Collapsible = True,
            .Description = Localization.T("Программы для других платформ и дополнительные утилиты для Windows. Ссылки открываются в браузере только по щелчку."),
            .Rows = New SettingBase() {
                LinkRow("family_fms_android", "Fast Media Sorter & Organizer (Android)",
                        Localization.T("Мобильный медиа- и файловый менеджер фото, видео и документов для Android и Wear OS с поддержкой сетевых папок и обмена между устройствами.")),
                LinkRow("family_fms_web", "FastMediaSorter for Web",
                        Localization.T("Браузерная версия для просмотра и сортировки медиафайлов на системах, где нет нативного приложения.")),
                LinkRow("family_cyrflip", "CyrFlip (Windows)",
                        Localization.T("Автоматическое исправление раскладки клавиатуры и быстрая перекодировка набранного текста на Windows.")),
                LinkRow("family_doc_html", "doc-html-translate (Windows)",
                        Localization.T("Преобразование EPUB, PDF и других документов в локальный HTML с оглавлением, переводом в браузере и OCR-слоем для сканов.")),
                LinkRow("family_filedo", "FileDO (Windows)",
                        Localization.T("Проверка накопителей на реальный объём и скорость, поиск дубликатов, резервное копирование папок и зашифрованные виртуальные диски .fdd."))}}
        Return group
    End Function

    Private Shared Function LinkRow(id As String, caption As String, description As String) As ActionSetting
        Dim command As New KitCommand(id, Localization.T("Открыть страницу"),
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

End Class
#End If
