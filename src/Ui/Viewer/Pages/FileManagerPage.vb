#If Not NETFRAMEWORK Then
Option Strict On
Imports System.Globalization
Imports System.Linq
Imports Fms.UiKit.Model

''' <summary>Page `file-manager` of the window `settings` (structure/v-settings-a.md section 8, slice 20-D2). Every row AtOnce;
''' both groups flow into columns on a wide window (structure 8.1, Flow).</summary>
Friend NotInheritable Class FileManagerPage
    Private Sub New()
    End Sub

    Friend Shared Function Node(ctx As ViewerPageContext) As PageNode
        Return New PageNode("file-manager", Localization.T("Файловый менеджер"), "view.grid") With {
            .IdentityInk = "settingsNavFileManager",
            .Purpose = Localization.T("Как выглядит файловый менеджер панели, какие файлы он показывает и какие места есть в его списке."),
            .HelpId = "settings.filemanager",
            .Content = Function() Build(ctx)}
    End Function

    Private Shared Function Build(ctx As ViewerPageContext) As SettingsPage
        Return New SettingsPage With {.Groups = New SettingGroup() {DisplayGroup(ctx), PlacesGroup(ctx)}}
    End Function

    Private Shared Function Defaulted(row As BoolSetting, key As String, value As Boolean) As BoolSetting
        row.Key = key
        row.DefaultValue = Function() value
        Return row
    End Function

    Private Shared Function Defaulted(row As ChoiceSetting, key As String, value As String) As ChoiceSetting
        row.Key = key
        row.DefaultValue = Function() value
        Return row
    End Function

    ''' <summary>A stored value outside the allowed ids reads as the default, as the old window's ReadChoice did.</summary>
    Private Shared Function OneOf(stored As String, defaultValue As String, ParamArray allowed As String()) As String
        Return If(allowed.Contains(stored), stored, defaultValue)
    End Function

    ' ---- 8.2 display «Вид и содержимое» ----------------------------------------------------------------------------

    ''' <summary>The window reads its panes' own modes, so both take the choice; a pane that already shows a table or
    ''' a list keeps it when «Список» is chosen.</summary>
    Friend Shared Sub ChooseViewMode(prefs As ModernViewerPreferences, value As String)
        prefs.FileManagerViewMode = value
        prefs.FilesPaneModeA = PaneModeFor(value, prefs.FilesPaneModeA)
        prefs.FilesPaneModeB = PaneModeFor(value, prefs.FilesPaneModeB)
    End Sub

    Private Shared Function PaneModeFor(value As String, current As String) As String
        If String.Equals(value, "grid", StringComparison.Ordinal) Then Return FilePanelView.Thumbnails
        Return If(String.Equals(current, FilePanelView.Thumbnails, StringComparison.Ordinal), FilePanelView.Details, current)
    End Function

    ''' <summary>The row shows what the left pane draws, so a first run says «Список» as the window opens on a
    ''' table (spec 23, `view.mode`).</summary>
    Private Shared Function ShownViewMode(prefs As ModernViewerPreferences) As String
        Return If(String.Equals(prefs.FilesPaneModeA, FilePanelView.Thumbnails, StringComparison.Ordinal), "grid", "list")
    End Function

    Private Shared Function DisplayGroup(ctx As ViewerPageContext) As SettingGroup
        Dim viewMode = Defaulted(PageRows.Choice(ctx, "file_manager_view_mode", Localization.T("Режим отображения"),
            Localization.T("Сетка карточек или таблица с подробными сведениями."),
            Function() PageRows.Items("grid", Localization.T("Плитки"), "list", Localization.T("Список")),
            Function(p) ShownViewMode(p), Sub(p, v) ChooseViewMode(p, v)), "FileManagerViewMode", "list")

        Dim content = Defaulted(PageRows.Choice(ctx, "file_manager_content_mode", Localization.T("Фильтр содержимого"),
            Localization.T("Какие файлы показывать в проводнике по умолчанию: медиафайлы, медиа и документы или все файлы."),
            Function() PageRows.Items("media", Localization.T("Медиафайлы"), "documents", Localization.T("Медиа и документы"), "all", Localization.T("Все файлы")),
            Function(p) OneOf(p.FileManagerContentMode, "media", "media", "documents", "all"), Sub(p, v) p.FileManagerContentMode = v), "FileManagerContentMode", "media")

        Dim hidden = Defaulted(PageRows.Bool(ctx, "file_manager_show_hidden_files", Localization.T("Скрытые и системные файлы"),
            Localization.T("Отображать скрытые и системные файлы и папки."),
            Function(p) p.FileManagerShowHiddenFiles, Sub(p, v) p.FileManagerShowHiddenFiles = v), "FileManagerShowHiddenFiles", False)

        Dim nonMedia = Defaulted(PageRows.Choice(ctx, "file_manager_non_media_open_action", Localization.T("Действие для не-медиа файлов"),
            Localization.T("Открывать документы и другие файлы в программе по умолчанию или запрашивать выбор программы."),
            Function() PageRows.Items("default", Localization.T("Программа по умолчанию"), "openWith", Localization.T("Диалог «Открыть с помощью»")),
            Function(p) OneOf(p.FileManagerNonMediaOpenAction, "default", "default", "openWith"), Sub(p, v) p.FileManagerNonMediaOpenAction = v),
            "FileManagerNonMediaOpenAction", "default")

        Return New SettingGroup("display", Localization.T("Вид и содержимое")) With {
            .InitiallyOpen = True,
            .Flow = GroupFlow.Auto,
            .Rows = New SettingBase() {viewMode, content, hidden, nonMedia, ThumbnailRow(ctx)}}
    End Function

    ''' <summary>Structure 8.2 row 5 (M4): the card size of the panel. Stored 0 means "follow the legacy card size" and reads as the
    ''' tier nearest to the larger legacy side (a fresh profile shows 96). The write stores the tier and saves; it does not apply
    ''' the preferences, because the panel reads the value when it is built (structure 8.2, Table_Form.vb:977-980).</summary>
    Private Shared Function ThumbnailRow(ctx As ViewerPageContext) As ChoiceSetting
        Return New ChoiceSetting("thumbnail_size", Localization.T("Размер карточки изображения")) With {
            .Description = Localization.T("Размер карточек в панели предварительного просмотра."),
            .Key = "PanelThumbnailSize",
            .Choices = Function() ModernViewerPreferences.PanelThumbnailTiers.Select(
                Function(t) New ChoiceItem(t.ToString(CultureInfo.InvariantCulture), t.ToString(CultureInfo.InvariantCulture) & " px")).ToArray(),
            .DefaultValue = Function() ModernViewerPreferences.PanelThumbnailTiers(0).ToString(CultureInfo.InvariantCulture),
            .Read = Function() EffectiveThumbnailTier(ctx.Preferences.Invoke().PanelThumbnailSize).ToString(CultureInfo.InvariantCulture),
            .Write = Sub(v)
                         Dim tier As Integer
                         If Not Integer.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, tier) Then Return
                         ctx.Preferences.Invoke().PanelThumbnailSize = ModernViewerPreferences.SnapPanelThumbnailSize(tier)
                         ctx.Host.SaveSettingsNow()
                     End Sub}
    End Function

    Friend Shared Function EffectiveThumbnailTier(stored As Integer) As Integer
        Dim value As Integer = If(stored > 0, stored, Math.Max(Picture_Box_Width_At_Panel, Picture_Box_Height_At_Panel))
        Dim snapped As Integer = ModernViewerPreferences.SnapPanelThumbnailSize(value)
        Return If(snapped > 0, snapped, ModernViewerPreferences.PanelThumbnailTiers(0))
    End Function

    ' ---- 8.3 places «Места» -------------------------------------------------------------------------------------------

    Private Shared Function PlacesGroup(ctx As ViewerPageContext) As SettingGroup
        Dim local = Defaulted(PageRows.Bool(ctx, "file_manager_show_local_places", Localization.T("Локальные папки"),
            Localization.T("Показывать стандартные системные папки и диски в списке расположений."),
            Function(p) p.FileManagerShowLocalPlaces, Sub(p, v) p.FileManagerShowLocalPlaces = v), "FileManagerShowLocalPlaces", True)

        Dim resources = Defaulted(PageRows.Bool(ctx, "file_manager_show_resource_places", Localization.T("Сетевые ресурсы"),
            Localization.T("Показывать настроенные ресурсы и серверы в списке расположений."),
            Function(p) p.FileManagerShowResourcePlaces, Sub(p, v) p.FileManagerShowResourcePlaces = v), "FileManagerShowResourcePlaces", True)

        ' Drawn and enabled whatever the exchange gate says: the section it switches exists only while the exchange client is on.
        Dim devices = Defaulted(PageRows.Bool(ctx, "file_manager_show_device_places", Localization.T("Подключённые устройства"),
            Localization.T("Показывать устройства и мобильные подключения в списке расположений."),
            Function(p) p.FileManagerShowDevicePlaces, Sub(p, v) p.FileManagerShowDevicePlaces = v), "FileManagerShowDevicePlaces", True)

        Dim rememberSort = Defaulted(PageRows.Bool(ctx, "file_manager_remember_sort", Localization.T("Запоминать сортировку"),
            Localization.T("Сохранять выбранную колонку и направление сортировки для каждого расположения."),
            Function(p) p.FileManagerRememberSort, Sub(p, v) p.FileManagerRememberSort = v), "FileManagerRememberSort", True)

        Return New SettingGroup("places", Localization.T("Места")) With {
            .InitiallyOpen = True,
            .Flow = GroupFlow.Auto,
            .Rows = New SettingBase() {local, resources, devices, rememberSort}}
    End Function
End Class
#End If
