#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System
Imports System.Threading.Tasks
Imports Sza.UiKit.Model

''' <summary>Page `explorer-menu` of the window `settings` (FMSWIN-0518).</summary>
Friend NotInheritable Class ExplorerMenuPage
    Private Sub New()
    End Sub

    Friend Shared Function Node(ctx As ViewerPageContext) As PageNode
        Return New PageNode("explorer-menu", Localization.T("Контекстное меню Проводника"), "action.send-to") With {
            .IdentityInk = "settingsNavFiles",
            .Purpose = Localization.T("Добавляет подменю программы в контекстное меню Windows для файлов и папок и позволяет выбрать доступные операции."),
            .HelpId = "settings.explorer-menu",
            .Content = Function() Build(ctx)}
    End Function

    Friend Shared Function Build(ctx As ViewerPageContext) As SettingsPage
        Dim packaged As Boolean = ctx.Host.IsPackagedApp()
        Dim shareInstalled As Boolean = ctx.Host.ShareComponentInstalled()
        Dim sharingInstalled As Boolean = shareInstalled AndAlso ctx.Host.SharingComponentInstalled()
        Dim schedulingInstalled As Boolean = shareInstalled AndAlso ctx.Host.SchedulingComponentInstalled()

        Dim refreshState As Action =
            Sub()
                packaged = ctx.Host.IsPackagedApp()
                shareInstalled = ctx.Host.ShareComponentInstalled()
                sharingInstalled = shareInstalled AndAlso ctx.Host.SharingComponentInstalled()
                schedulingInstalled = shareInstalled AndAlso ctx.Host.SchedulingComponentInstalled()
            End Sub

        Dim syncMenu As Action(Of CommandContext) =
            Sub(c)
                Dim ok As Boolean = ctx.Host.SyncExplorerContextMenu()
                If c IsNot Nothing AndAlso c.Session IsNot Nothing AndAlso Not ok Then
                    c.Session.Notify(Localization.T("Не удалось обновить записи контекстного меню в реестре."), Tone.Warning)
                End If
            End Sub

        Dim integrationGroup As New SettingGroup("integration", Localization.T("Интеграция с Проводником Windows")) With {
            .InitiallyOpen = True,
            .Rows = New SettingBase() {
                New BoolSetting("explorer_menu_enabled", Localization.T("Показывать операции в контекстном меню Windows")) With {
                    .Description = Localization.T("Регистрирует подменю программы для текущего пользователя без прав администратора. В Windows 11 оно находится в пункте «Показать дополнительные параметры»."),
                    .Key = "ExplorerMenuEnabled",
                    .DefaultValue = Function() False,
                    .EnabledWhen = Function() Not packaged,
                    .Read = Function() ctx.Preferences.Invoke().ExplorerMenuEnabled,
                    .Write = Sub(v)
                                 PageRows.Store(ctx, Sub(p) p.ExplorerMenuEnabled = v)
                                 ctx.Host.SyncExplorerContextMenu()
                             End Sub},
                New InfoSetting("explorer_menu_status", Localization.T("Состояние интеграции")) With {
                    .Value = Function()
                                 If packaged Then Return Localization.T("Недоступно для сборки Microsoft Store (MSIX).")
                                 If ctx.Preferences.Invoke().ExplorerMenuEnabled Then Return Localization.T("Включено для текущего пользователя.")
                                 Return Localization.T("Выключено; записи в реестре не созданы.")
                             End Function,
                    .Tone = Function()
                                If packaged Then Return Tone.Warning
                                Return If(ctx.Preferences.Invoke().ExplorerMenuEnabled, Tone.Ok, Tone.Neutral)
                            End Function},
                New ActionSetting("explorer_menu_maintenance", Localization.T("Обслуживание записей реестра")) With {
                    .Description = Localization.T("Обновляет подписи меню под текущий язык интерфейса или полностью удаляет записи программы из реестра."),
                    .Commands = New KitCommand() {
                        New KitCommand("explorer-menu-refresh", Localization.T("Обновить меню"),
                            Function(c)
                                If ctx.Host.SyncExplorerContextMenu() Then
                                    c.Session.Notify(Localization.T("Записи контекстного меню Проводника обновлены."), Tone.Ok)
                                Else
                                    c.Session.Notify(Localization.T("Не удалось обновить записи контекстного меню в реестре."), Tone.Warning)
                                End If
                                Return c.Session.RefreshAsync()
                            End Function) With {
                            .Glyph = "action.refresh",
                            .CanRun = Function(c) Not packaged AndAlso ctx.Preferences.Invoke().ExplorerMenuEnabled},
                        New KitCommand("explorer-menu-remove", Localization.T("Удалить записи"),
                            Function(c)
                                PageRows.Store(ctx, Sub(p) p.ExplorerMenuEnabled = False)
                                If ctx.Host.RemoveExplorerContextMenu() Then
                                    c.Session.Notify(Localization.T("Записи программы удалены из контекстного меню Проводника."), Tone.Ok)
                                Else
                                    c.Session.Notify(Localization.T("Не удалось удалить записи контекстного меню из реестра."), Tone.Warning)
                                End If
                                Return c.Session.RefreshAsync()
                            End Function) With {
                            .Glyph = "action.delete",
                            .CanRun = Function(c) Not packaged}}}}}

        Dim fileOpsGroup As New SettingGroup("file_operations", Localization.T("Операции над файлами")) With {
            .InitiallyOpen = True,
            .Rows = New SettingBase() {
                MenuOpBool(ctx, "explorer_menu_open_images", Localization.T("Открыть изображение в просмотрщике"),
                    Localization.T("Предлагается для поддерживаемых графических файлов."),
                    "ExplorerMenuOpenImages",
                    Function(p) p.ExplorerMenuOpenImages, Sub(p, v) p.ExplorerMenuOpenImages = v,
                    Function() Not packaged AndAlso ctx.Preferences.Invoke().ExplorerMenuEnabled,
                    syncMenu),
                MenuOpBool(ctx, "explorer_menu_open_video_audio", Localization.T("Открыть видео или аудио в просмотрщике"),
                    Localization.T("Предлагается для поддерживаемых видео- и аудиофайлов."),
                    "ExplorerMenuOpenVideoAudio",
                    Function(p) p.ExplorerMenuOpenVideoAudio, Sub(p, v) p.ExplorerMenuOpenVideoAudio = v,
                    Function() Not packaged AndAlso ctx.Preferences.Invoke().ExplorerMenuEnabled,
                    syncMenu),
                MenuOpBool(ctx, "explorer_menu_open_documents", Localization.T("Открыть документ или текст в просмотрщике"),
                    Localization.T("Предлагается для PDF, EPUB, HTML и текстовых документов."),
                    "ExplorerMenuOpenDocuments",
                    Function(p) p.ExplorerMenuOpenDocuments, Sub(p, v) p.ExplorerMenuOpenDocuments = v,
                    Function() Not packaged AndAlso ctx.Preferences.Invoke().ExplorerMenuEnabled,
                    syncMenu),
                MenuOpBool(ctx, "explorer_menu_open_archives", Localization.T("Открыть архив или контейнер в просмотрщике"),
                    Localization.T("Предлагается для архивов ZIP, CBZ, 7Z, RAR и контейнеров .fd-sec."),
                    "ExplorerMenuOpenArchives",
                    Function(p) p.ExplorerMenuOpenArchives, Sub(p, v) p.ExplorerMenuOpenArchives = v,
                    Function() Not packaged AndAlso ctx.Preferences.Invoke().ExplorerMenuEnabled,
                    syncMenu),
                MenuOpBool(ctx, "explorer_menu_convert_document", Localization.T("Преобразовать или перевести документ"),
                    Localization.T("Открывает окно выбора параметров преобразования и перевода для поддерживаемых документов."),
                    "ExplorerMenuConvertDocument",
                    Function(p) p.ExplorerMenuConvertDocument, Sub(p, v) p.ExplorerMenuConvertDocument = v,
                    Function() Not packaged AndAlso ctx.Preferences.Invoke().ExplorerMenuEnabled,
                    syncMenu)}}

        Dim folderOpsGroup As New SettingGroup("folder_operations", Localization.T("Операции над папками")) With {
            .InitiallyOpen = True,
            .Rows = New SettingBase() {
                MenuOpBool(ctx, "explorer_menu_open_folder", Localization.T("Открыть папку в просмотрщике"),
                    Localization.T("Запускает просмотрщик для выбранной или открытой в Проводнике папки."),
                    "ExplorerMenuOpenFolder",
                    Function(p) p.ExplorerMenuOpenFolder, Sub(p, v) p.ExplorerMenuOpenFolder = v,
                    Function() Not packaged AndAlso ctx.Preferences.Invoke().ExplorerMenuEnabled,
                    syncMenu),
                MenuOpBool(ctx, "explorer_menu_schedule_backup", Localization.T("Настроить резервное копирование папки по расписанию"),
                    Localization.T("Открывает редактор расписаний с типом «Резервное копирование» и выбранной папкой в качестве источника."),
                    "ExplorerMenuScheduleBackup",
                    Function(p) p.ExplorerMenuScheduleBackup, Sub(p, v) p.ExplorerMenuScheduleBackup = v,
                    Function() Not packaged AndAlso ctx.Preferences.Invoke().ExplorerMenuEnabled AndAlso shareInstalled AndAlso schedulingInstalled,
                    syncMenu,
                    availability:=Function() If(shareInstalled AndAlso schedulingInstalled,
                                                Availability.Ready,
                                                Availability.Restricted(Localization.T("Требуется установленный компонент операций по расписанию.")))),
                MenuOpBool(ctx, "explorer_menu_schedule_operation", Localization.T("Запланировать операцию над папкой"),
                    Localization.T("Открывает редактор операций по расписанию с предзаполненной исходной папкой."),
                    "ExplorerMenuScheduleOperation",
                    Function(p) p.ExplorerMenuScheduleOperation, Sub(p, v) p.ExplorerMenuScheduleOperation = v,
                    Function() Not packaged AndAlso ctx.Preferences.Invoke().ExplorerMenuEnabled AndAlso shareInstalled AndAlso schedulingInstalled,
                    syncMenu,
                    availability:=Function() If(shareInstalled AndAlso schedulingInstalled,
                                                Availability.Ready,
                                                Availability.Restricted(Localization.T("Для создания расписания установите компонент планировщика Share Manager.")))),
                MenuOpBool(ctx, "explorer_menu_share_folder", Localization.T("Открыть доступ к папке (SFTP / Android)"),
                    Localization.T("Открывает диалог подтверждения доступа для выбранной папки в Share Manager."),
                    "ExplorerMenuShareFolder",
                    Function(p) p.ExplorerMenuShareFolder, Sub(p, v) p.ExplorerMenuShareFolder = v,
                    Function() Not packaged AndAlso ctx.Preferences.Invoke().ExplorerMenuEnabled AndAlso shareInstalled AndAlso sharingInstalled,
                    syncMenu,
                    availability:=Function() If(shareInstalled AndAlso sharingInstalled,
                                                Availability.Ready,
                                                Availability.Restricted(Localization.T("Требуется установленный компонент локального общего доступа.")))),
                MenuOpBool(ctx, "explorer_menu_broadcast", Localization.T("Транслировать файл или папку"),
                    Localization.T("Открывает настройку трансляции для выбранного медиафайла или папки в Share Manager."),
                    "ExplorerMenuBroadcast",
                    Function(p) p.ExplorerMenuBroadcast, Sub(p, v) p.ExplorerMenuBroadcast = v,
                    Function() Not packaged AndAlso ctx.Preferences.Invoke().ExplorerMenuEnabled AndAlso shareInstalled AndAlso sharingInstalled,
                    syncMenu,
                    availability:=Function() If(shareInstalled AndAlso sharingInstalled,
                                                Availability.Ready,
                                                Availability.Restricted(Localization.T("Для запуска трансляции установите компонент Share Manager для общего доступа."))))}}

        Return New SettingsPage With {
            .Groups = New SettingGroup() {integrationGroup, fileOpsGroup, folderOpsGroup},
            .Refresh = Function(ct) Task.Run(refreshState)}
    End Function

    Private Shared Function MenuOpBool(ctx As ViewerPageContext,
                                       id As String,
                                       caption As String,
                                       description As String,
                                       key As String,
                                       read As Func(Of ModernViewerPreferences, Boolean),
                                       write As Action(Of ModernViewerPreferences, Boolean),
                                       enabledWhen As Func(Of Boolean),
                                       syncMenu As Action(Of CommandContext),
                                       Optional availability As Func(Of Availability) = Nothing) As BoolSetting
        Dim row As BoolSetting = PageRows.Bool(ctx, id, caption, description, read, write)
        row.Key = key
        row.DefaultValue = Function() True
        row.EnabledWhen = enabledWhen
        row.Availability = availability
        row.Write = Sub(v)
                        PageRows.Store(ctx, Sub(p) write(p, v))
                        If ctx.Preferences.Invoke().ExplorerMenuEnabled Then
                            syncMenu(Nothing)
                        End If
                    End Sub
        Return row
    End Function

End Class
#End If
