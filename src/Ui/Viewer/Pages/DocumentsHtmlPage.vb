#If Not NETFRAMEWORK Then
Option Strict On
Imports System.Globalization
Imports System.Linq
Imports System.Runtime.CompilerServices
Imports System.Threading.Tasks
Imports Fms.UiKit.Model

''' <summary>Page `documents-html` (structure/v-settings-b.md section 5, slice 21-C3).</summary>
Friend NotInheritable Class DocumentsHtmlPage
    Private Sub New()
    End Sub

    ''' <summary>Stand-in for content.html / app.developer (ICON_MAP section 9 M4, not yet vendored in assets/glyphs).</summary>
    Private Const PageGlyph As String = "system.internet"

    ''' <summary>The official Microsoft Edge WebView2 download/repair page (same literal as Table_Form.Documents.vb).</summary>
    Friend Const HtmlRepairAddress As String = "https://developer.microsoft.com/microsoft-edge/webview2/"

    ''' <summary>Opens the runtime repair link (<see cref="AboutLinks.Open"/>); a test replaces it so no browser starts.</summary>
    Friend Shared OpenLink As Func(Of String, CommandResult) = AddressOf AboutLinks.Open

    Private NotInheritable Class RuntimeCheckState
        Friend Text As String
        Friend Tone As Tone = Tone.Neutral
        Friend Busy As Boolean
    End Class

    ''' <summary>Per-context check answer so a rebuilt page or language switch shows the last check result.</summary>
    Private Shared ReadOnly States As New ConditionalWeakTable(Of ViewerPageContext, RuntimeCheckState)()

    Friend Shared Function Node(ctx As ViewerPageContext) As PageNode
        Return New PageNode("documents-html", Localization.T("HTML-страницы"), PageGlyph) With {
            .IdentityInk = "settingsNavDocuments",
            .Purpose = Localization.T("Просмотр HTML-файлов как страниц в защищённом окне: вид, ссылки и поиск, данные просмотра."),
            .HelpId = "settings.documents-html",
            .Content = Function() Build(ctx)}
    End Function

    Private Shared Function Build(ctx As ViewerPageContext) As SettingsPage
        Dim state As RuntimeCheckState = States.GetOrCreateValue(ctx)
        Return New SettingsPage With {
            .Groups = New SettingGroup() {
                BasicGroup(ctx, state),
                AppearanceGroup(ctx),
                NavigationGroup(ctx),
                StorageGroup(ctx)}}
    End Function

    Private Shared Function BasicGroup(ctx As ViewerPageContext, state As RuntimeCheckState) As SettingGroup
        Dim enabled = PageRows.Bool(ctx, "html_enabled", Localization.T("Просмотр HTML-страниц"),
            Localization.T("Показывает HTML-файлы как страницы в защищённом окне: скрипты, формы и загрузки не выполняются, файл не изменяется. Пока параметр выключен, HTML открывается как исходный текст."),
            Function(p) p.HtmlViewerEnabled, Sub(p, v) p.HtmlViewerEnabled = v)
        enabled.DefaultValue = Function() False

        Dim presentation = PageRows.Choice(ctx, "html_presentation", Localization.T("Вид страницы"),
            Localization.T("«Оригинал» показывает страницу так, как её оформил автор. «Режим чтения» применяет тему, шрифт, ширину и поля из группы «Оформление». Файл не изменяется."),
            Function() PageRows.Items(
                "original", Localization.T("Оригинал"),
                "reader", Localization.T("Режим чтения")),
            Function(p) p.HtmlPresentation, Sub(p, v) p.HtmlPresentation = v)
        presentation.DefaultValue = Function() "original"

        Dim zoom = PageRows.Number(ctx, "html_zoom", Localization.T("Масштаб, %"),
            Localization.T("Начальный масштаб страницы. Для отдельной страницы его можно изменить при чтении."),
            ModernViewerPreferences.HtmlZoomMin, ModernViewerPreferences.HtmlZoomMax, 100, Nothing,
            Function(p) p.HtmlZoom, Sub(p, v) p.HtmlZoom = v)

        Dim hint As String = Localization.T("Проверка выполняется только по кнопке: ничего не устанавливается и не скачивается.")
        Dim checkCmd As New KitCommand("html-runtime-check", Localization.T("Проверить"),
            Async Function(c)
                state.Busy = True
                Try
                    Dim answer As CommandResult = Await DocumentSettingsCommands.CheckHtmlRuntimeAsync()
                    state.Text = answer.Text
                    state.Tone = PageRows.ToneOf(answer.Tone)
                Finally
                    state.Busy = False
                End Try
                If c IsNot Nothing AndAlso c.Session IsNot Nothing Then Await c.Session.RefreshAsync()
            End Function) With {
            .CanRun = Function(c) Not state.Busy}

        Dim runtimeStatus As New StateSetting("html_runtime_status", Localization.T("Компонент просмотра страниц")) With {
            .Text = Function() If(String.IsNullOrEmpty(state.Text), hint, state.Text),
            .Tone = Function() If(String.IsNullOrEmpty(state.Text), Tone.Neutral, state.Tone),
            .Busy = Function() state.Busy,
            .Command = checkCmd}

        Dim repairCmd As New KitCommand("html-runtime-repair", Localization.T("Открыть"),
            Function(c)
                Dim answer As CommandResult = OpenLink.Invoke(HtmlRepairAddress)
                If answer IsNot Nothing AndAlso c IsNot Nothing AndAlso c.Session IsNot Nothing AndAlso Not String.IsNullOrEmpty(answer.Text) Then
                    c.Session.Notify(answer.Text, PageRows.ToneOf(answer.Tone))
                End If
                Return Task.CompletedTask
            End Function) With {
            .Glyph = "nav.open-external"}

        Dim runtimeRepair As New ActionSetting("html_runtime_repair", Localization.T("Страница загрузки компонента")) With {
            .Description = Localization.T("Открывает в браузере страницу Microsoft, где компонент можно установить или обновить. Страница открывается только по щелчку."),
            .Commands = New KitCommand() {repairCmd}}

        Return New SettingGroup("html.basic", Localization.T("Просмотр")) With {
            .InitiallyOpen = True,
            .Rows = New SettingBase() {enabled, presentation, zoom, runtimeStatus, runtimeRepair}}
    End Function

    Private Shared Function AppearanceGroup(ctx As ViewerPageContext) As SettingGroup
        Dim theme = PageRows.Choice(ctx, "html_theme", Localization.T("Тема документа"),
            Localization.T("Цвета страницы в режиме чтения. «Как в системе» следует теме Windows."),
            Function() PageRows.Items(
                "system", Localization.T("Как в системе"),
                "light", Localization.T("Светлая"),
                "dark", Localization.T("Тёмная"),
                "sepia", Localization.T("Сепия"),
                "black", Localization.T("Чёрная")),
            Function(p) p.HtmlTheme, Sub(p, v) p.HtmlTheme = v)
        theme.DefaultValue = Function() "system"

        Dim font = PageRows.Choice(ctx, "html_font", Localization.T("Шрифт"),
            Localization.T("Шрифт страницы в режиме чтения. «Как в документе» оставляет шрифт автора."),
            Function() DocumentChoiceLists.HtmlFonts(ctx.Preferences.Invoke().HtmlFontFamily).
                           Select(Function(f) New ChoiceItem(f.Id, f.Text)).ToArray(),
            Function(p) p.HtmlFontFamily, Sub(p, v) p.HtmlFontFamily = v)
        font.DefaultValue = Function() "authored"

        Dim fontSize = PageRows.Number(ctx, "html_font_size", Localization.T("Размер текста"),
            Localization.T("Размер текста в режиме чтения в пикселях страницы; не зависит от масштаба экрана."),
            ModernViewerPreferences.HtmlFontSizeMin, ModernViewerPreferences.HtmlFontSizeMax, 18, Nothing,
            Function(p) p.HtmlFontSize, Sub(p, v) p.HtmlFontSize = v)

        Dim lineHeight As New DecimalSetting("html_line_height", Localization.T("Межстрочный интервал")) With {
            .Description = Localization.T("Расстояние между строками в режиме чтения."),
            .Minimum = 1D, .Maximum = 3D, .Increment = 0.1D, .Decimals = 1, .DefaultValue = Function() 1.6D,
            .Read = Function() CDec(ctx.Preferences.Invoke().HtmlLineHeight),
            .Write = Sub(v) PageRows.Store(ctx, Sub(p) p.HtmlLineHeight = CDbl(v))}

        Dim colWidth = PageRows.Choice(ctx, "html_column_width", Localization.T("Ширина текста"),
            Localization.T("Ширина колонки текста в режиме чтения в символах. «На всю ширину» не ограничивает колонку."),
            Function() DocumentChoiceLists.ColumnWidths(ctx.Preferences.Invoke().HtmlColumnWidth.ToString(CultureInfo.InvariantCulture)).
                           Select(Function(c) New ChoiceItem(c.Id, c.Text)).ToArray(),
            Function(p) p.HtmlColumnWidth.ToString(CultureInfo.InvariantCulture),
            Sub(p, v) p.HtmlColumnWidth = Integer.Parse(v, CultureInfo.InvariantCulture))
        colWidth.DefaultValue = Function() "80"

        Dim margin = PageRows.Number(ctx, "html_margin", Localization.T("Поля по горизонтали"),
            Localization.T("Поля страницы в режиме чтения в пикселях страницы; размер окна не меняется."),
            0, ModernViewerPreferences.HtmlMarginMax, 16, Nothing,
            Function(p) p.HtmlMargin, Sub(p, v) p.HtmlMargin = v)

        Dim wrap = PageRows.Bool(ctx, "html_wrap", Localization.T("Переносить широкое содержимое"),
            Localization.T("Длинные строки таблиц и блоков кода переносятся, а не прокручиваются в стороны."),
            Function(p) p.HtmlWrapWideContent, Sub(p, v) p.HtmlWrapWideContent = v)
        wrap.DefaultValue = Function() False

        Dim rememberApp = PageRows.Bool(ctx, "html_remember_appearance", Localization.T("Запоминать оформление HTML-страниц"),
            Localization.T("Помнит тему, шрифт и масштаб, выбранные для отдельной страницы."),
            Function(p) p.HtmlRememberAppearance, Sub(p, v) p.HtmlRememberAppearance = v)
        rememberApp.DefaultValue = Function() True

        Dim resetApp As New ActionSetting("html_reset_appearance", Localization.T("Сбросить оформление HTML-страниц")) With {
            .Description = Localization.T("Возвращает оформление HTML к значениям по умолчанию и убирает оформление отдельных страниц. Позиции чтения остаются."),
            .Commands = New KitCommand() {
                PageRows.Run("html-reset-appearance", Localization.T("Сбросить"),
                             Function() DocumentSettingsCommands.ResetHtmlAppearanceAsync(ctx.Preferences.Invoke()),
                             AddressOf AskSpecs.ResetHtmlAppearance, apply:=ctx, refresh:=True)}}

        Return New SettingGroup("html.appearance", Localization.T("Оформление")) With {
            .InitiallyOpen = False,
            .Summary = Function() AppearanceSummary(ctx.Preferences.Invoke()),
            .Rows = New SettingBase() {theme, font, fontSize, lineHeight, colWidth, margin, wrap, rememberApp, resetApp}}
    End Function

    Private Shared Function NavigationGroup(ctx As ViewerPageContext) As SettingGroup
        Dim extLinks = PageRows.Choice(ctx, "html_external_links", Localization.T("Ссылки на другие сайты"),
            Localization.T("Что делать со ссылкой на другой сайт: «Спрашивать» открывает браузер после подтверждения, «Блокировать» не открывает ничего."),
            Function() PageRows.Items(
                "ask", Localization.T("Спрашивать"),
                "block", Localization.T("Блокировать")),
            Function(p) p.HtmlExternalLinks, Sub(p, v) p.HtmlExternalLinks = v)
        extLinks.DefaultValue = Function() "ask"

        Dim findCase = PageRows.Bool(ctx, "html_find_case", Localization.T("Учитывать регистр"),
            Localization.T("Поиск по странице различает заглавные и строчные буквы; применяется к новому поиску."),
            Function(p) p.HtmlFindCase, Sub(p, v) p.HtmlFindCase = v)
        findCase.DefaultValue = Function() False

        Dim findWord = PageRows.Bool(ctx, "html_find_word", Localization.T("Только слова целиком"),
            Localization.T("Поиск находит только слова целиком; границы слов определяет компонент просмотра с учётом языка."),
            Function(p) p.HtmlFindWholeWord, Sub(p, v) p.HtmlFindWholeWord = v)
        findWord.DefaultValue = Function() False

        Dim rememberPos = PageRows.Bool(ctx, "html_remember_position", Localization.T("Запоминать позицию в HTML-страницах"),
            Localization.T("Помнит место, где вы остановились. Выключение прекращает новые записи; уже сохранённое удаляет очистка истории."),
            Function(p) p.HtmlRememberPosition, Sub(p, v) p.HtmlRememberPosition = v)
        rememberPos.DefaultValue = Function() True

        Dim online = PageRows.Bool(ctx, "html_online_enabled", Localization.T("Страницы из интернета"),
            Localization.T("Разрешает открывать HTML-страницу по адресу в интернете. Такие страницы открываются отдельно от локальных, без скриптов и входа в учётные записи."),
            Function(p) p.HtmlOnlinePagesEnabled, Sub(p, v) p.HtmlOnlinePagesEnabled = v)
        online.DefaultValue = Function() False
        online.EnabledWhen = Function() ctx.Preferences.Invoke().HtmlViewerEnabled
        online.DisabledReason = Function() Localization.T("Включите просмотр HTML-страниц.")

        Dim remoteNote As New InfoSetting("html_remote_note", Localization.T("Внешние ресурсы локальных страниц")) With {
            .Value = Function() Localization.T("Загрузку картинок и стилей с других сайтов для локальной страницы вы разрешаете при её открытии, отдельно для каждого сайта и только на текущий сеанс. Здесь это не сохраняется."),
            .IsData = False}

        Return New SettingGroup("html.navigation", Localization.T("Ссылки, поиск и позиция")) With {
            .InitiallyOpen = False,
            .Summary = Function() NavigationSummary(ctx.Preferences.Invoke()),
            .Rows = New SettingBase() {extLinks, findCase, findWord, rememberPos, online, remoteNote}}
    End Function

    Private Shared Function StorageGroup(ctx As ViewerPageContext) As SettingGroup
        Dim historyLimit = PageRows.Number(ctx, "html_history_limit", Localization.T("Страниц в истории чтения"),
            Localization.T("Сколько страниц помнит программа. Ноль отключает запись позиций и оформления."),
            0, ModernViewerPreferences.HtmlHistoryLimitMax, 500, Nothing,
            Function(p) p.HtmlHistoryLimit, Sub(p, v) p.HtmlHistoryLimit = v)

        Dim snapshotCache = PageRows.Number(ctx, "html_snapshot_cache", Localization.T("Кэш HTML-страниц"),
            Localization.T("Сколько памяти занимают копии открытых страниц и их ресурсов; входит в общий кэш документов."),
            ModernViewerPreferences.HtmlSnapshotCacheMbMin, ModernViewerPreferences.HtmlSnapshotCacheMbMax, 128, Localization.T("МБ"),
            Function(p) p.HtmlSnapshotCacheMb, Sub(p, v) p.HtmlSnapshotCacheMb = v)

        Dim clearHistory As New ActionSetting("html_clear_history", Localization.T("Очистить историю HTML-страниц")) With {
            .Description = Localization.T("Удаляет позиции чтения и оформление отдельных HTML-страниц. Сами файлы и общие настройки не меняются."),
            .Commands = New KitCommand() {
                PageRows.Run("html-clear-history", Localization.T("Очистить"),
                             Function() DocumentSettingsCommands.ClearHtmlHistoryAsync(),
                             AddressOf AskSpecs.HtmlHistoryClear, destructive:=True)}}

        Dim clearRuntime As New ActionSetting("html_clear_runtime", Localization.T("Очистить временные данные просмотра")) With {
            .Description = Localization.T("Удаляет временные данные, которые создаёт окно просмотра. Профили браузера не затрагиваются."),
            .Commands = New KitCommand() {
                PageRows.Run("html-clear-runtime", Localization.T("Очистить"),
                             Function() DocumentSettingsCommands.ClearHtmlRuntimeAsync(),
                             destructive:=True)}}

        Return New SettingGroup("html.storage", Localization.T("Данные страниц")) With {
            .InitiallyOpen = False,
            .Summary = Function() StorageSummary(ctx.Preferences.Invoke()),
            .Rows = New SettingBase() {historyLimit, snapshotCache, clearHistory, clearRuntime}}
    End Function

    Private Shared Function AppearanceSummary(p As ModernViewerPreferences) As String
        Dim fontMatch = DocumentChoiceLists.HtmlFonts(p.HtmlFontFamily).FirstOrDefault(Function(f) String.Equals(f.Id, p.HtmlFontFamily, StringComparison.Ordinal))
        Dim fontText As String = If(String.IsNullOrEmpty(fontMatch.Text), p.HtmlFontFamily, fontMatch.Text)
        Return String.Join(" · ",
            ThemeLabel(p.HtmlTheme),
            fontText,
            p.HtmlFontSize.ToString(CultureInfo.InvariantCulture))
    End Function

    Private Shared Function NavigationSummary(p As ModernViewerPreferences) As String
        Dim linkText As String = If(String.Equals(p.HtmlExternalLinks, "block", StringComparison.Ordinal), Localization.T("Блокировать"), Localization.T("Спрашивать"))
        Return String.Join(" · ", linkText, OnOff(p.HtmlOnlinePagesEnabled), OnOff(p.HtmlRememberPosition))
    End Function

    Private Shared Function StorageSummary(p As ModernViewerPreferences) As String
        Return String.Join(" · ",
            p.HtmlHistoryLimit.ToString(CultureInfo.InvariantCulture),
            Localization.TF("{0} МБ", p.HtmlSnapshotCacheMb))
    End Function

    Private Shared Function ThemeLabel(id As String) As String
        Select Case id
            Case "light" : Return Localization.T("Светлая")
            Case "dark" : Return Localization.T("Тёмная")
            Case "sepia" : Return Localization.T("Сепия")
            Case "black" : Return Localization.T("Чёрная")
            Case Else : Return Localization.T("Как в системе")
        End Select
    End Function

    Private Shared Function OnOff(value As Boolean) As String
        Return If(value, Localization.T("вкл."), Localization.T("выкл."))
    End Function
End Class
#End If
