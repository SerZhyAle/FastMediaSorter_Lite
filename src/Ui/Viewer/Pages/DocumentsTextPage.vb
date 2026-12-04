#If Not NETFRAMEWORK Then
Option Strict On
Imports System.Collections.Generic
Imports System.Globalization
Imports System.Linq
Imports System.Threading.Tasks
Imports Fms.UiKit.Model

''' <summary>Page `documents-text` (structure/v-settings-b.md section 4, slice 21-C2).</summary>
Friend NotInheritable Class DocumentsTextPage
    Private Sub New()
    End Sub

    ''' <summary>Stand-in for content.text-file / tool.text (ICON_MAP section 9 M5, not yet vendored in assets/glyphs).</summary>
    Private Const PageGlyph As String = "action.edit"

    ''' <summary>Cached system font family names so the Choices lambda stays under the M14 2 ms ceiling.</summary>
    Private Shared _cachedFonts As List(Of String)

    Private Shared Function InstalledFontsCached() As List(Of String)
        If _cachedFonts Is Nothing Then _cachedFonts = DocumentChoiceLists.InstalledFamilyNames()
        Return _cachedFonts
    End Function

    Friend Shared Function Node(ctx As ViewerPageContext) As PageNode
        Return New PageNode("documents-text", Localization.T("Текстовые файлы"), PageGlyph) With {
            .IdentityInk = "settingsNavDocuments",
            .Purpose = Localization.T("Чтение и правка текстовых файлов: шрифты и вид, кодировка и поиск, черновики и резервные копии."),
            .HelpId = "settings.documents-text",
            .Content = Function() Build(ctx)}
    End Function

    Private Shared Function Build(ctx As ViewerPageContext) As SettingsPage
        Return New SettingsPage With {
            .Groups = New SettingGroup() {
                BasicGroup(ctx),
                AppearanceGroup(ctx),
                EncodingGroup(ctx),
                SafetyGroup(ctx)}}
    End Function

    Private Shared Function BasicGroup(ctx As ViewerPageContext) As SettingGroup
        Dim readerOn As Func(Of Boolean) = Function() ctx.Preferences.Invoke().FullTextReaderEnabled
        Dim readerReason As Func(Of String) = Function() Localization.T("Включите полное чтение текстовых файлов.")

        Dim reader = PageRows.Bool(ctx, "textdoc_reader", Localization.T("Полное чтение текстовых файлов"),
            Localization.T("Открывает текстовые файлы в читателе со шрифтами, темами, номерами строк и поиском. Пока параметр выключен, показывается быстрый просмотр для сортировки."),
            Function(p) p.FullTextReaderEnabled, Sub(p, v) p.FullTextReaderEnabled = v)
        reader.Key = "FullTextReaderEnabled"
        reader.DefaultValue = Function() False

        Dim editing = PageRows.Bool(ctx, "textdoc_editing", Localization.T("Правка текстовых файлов"),
            Localization.T("Разрешает править файлы этого компьютера и общих папок: кнопка «Править» или Ctrl+E. Действует при включённом полном чтении."),
            Function(p) p.TextEditingEnabled, Sub(p, v) p.TextEditingEnabled = v)
        editing.Key = "TextEditingEnabled"
        editing.DefaultValue = Function() False
        editing.EnabledWhen = readerOn
        editing.DisabledReason = readerReason

        Dim translation = PageRows.Bool(ctx, "textdoc_translation", Localization.T("Перевод текстовых файлов"),
            Localization.T("Добавляет на панель документа кнопку doc-html-translate: выделенный фрагмент, весь текст редактора или сохранённый файл. Текст передаётся копией, файл не сохраняется и не меняется."),
            Function(p) p.TextTranslationEnabled, Sub(p, v) p.TextTranslationEnabled = v)
        translation.Key = "TextTranslationEnabled"
        translation.DefaultValue = Function() False
        translation.EnabledWhen = readerOn
        translation.DisabledReason = readerReason

        Dim scope = PageRows.Choice(ctx, "textdoc_translation_scope", Localization.T("Что переводить в первую очередь"),
            Localization.T("Какой пункт стоит первым в меню кнопки doc-html-translate."),
            Function() PageRows.Items(
                "selection_or_buffer", Localization.T("Выделенный фрагмент"),
                "file", Localization.T("Сохранённый файл")),
            Function(p) p.TextTranslationScope, Sub(p, v) p.TextTranslationScope = v)
        scope.Key = "TextTranslationScope"
        scope.DefaultValue = Function() "selection_or_buffer"
        scope.EnabledWhen = readerOn
        scope.DisabledReason = readerReason

        Dim rememberPos = PageRows.Bool(ctx, "textdoc_remember_position", Localization.T("Запоминать позицию в текстовых файлах"),
            Localization.T("Открывает файл там, где вы остановились."),
            Function(p) p.TextRememberPosition, Sub(p, v) p.TextRememberPosition = v)
        rememberPos.Key = "TextRememberPosition"
        rememberPos.DefaultValue = Function() True

        Dim rememberEnc = PageRows.Bool(ctx, "textdoc_remember_encoding", Localization.T("Запоминать выбранную кодировку"),
            Localization.T("Помнит кодировку, выбранную вручную для файла, пока файл не изменится."),
            Function(p) p.TextRememberEncoding, Sub(p, v) p.TextRememberEncoding = v)
        rememberEnc.Key = "TextRememberEncoding"
        rememberEnc.DefaultValue = Function() True

        Dim clearing As Boolean = False
        Dim clearCmd As New KitCommand("textdoc-clear-history", Localization.T("Очистить"),
            Async Function(c)
                clearing = True
                Try
                    Dim answer As CommandResult = Await DocumentSettingsCommands.ClearTextHistoryAsync()
                    If c IsNot Nothing AndAlso c.Session IsNot Nothing AndAlso answer IsNot Nothing AndAlso Not String.IsNullOrEmpty(answer.Text) Then
                        c.Session.Notify(answer.Text, PageRows.ToneOf(answer.Tone))
                    End If
                Finally
                    clearing = False
                End Try
            End Function) With {
            .Rank = CommandRank.Destructive,
            .CanRun = Function(c) Not clearing,
            .Confirm = Function(c) PageRows.ToQuestion(AskSpecs.ClearTextHistory())}

        Dim clearHistory As New ActionSetting("textdoc_clear_history", Localization.T("Очистить историю текстовых файлов")) With {
            .Description = Localization.T("Удаляет запомненные позиции и кодировки. Сами файлы и общие настройки не меняются."),
            .Commands = New KitCommand() {clearCmd}}

        Return New SettingGroup("text.basic", Localization.T("Чтение")) With {
            .InitiallyOpen = True,
            .Rows = New SettingBase() {reader, editing, translation, scope, rememberPos, rememberEnc, clearHistory}}
    End Function

    Private Shared Function AppearanceGroup(ctx As ViewerPageContext) As SettingGroup
        Dim fontProp = PageRows.Choice(ctx, "textdoc_font_proportional", Localization.T("Шрифт обычного текста"),
            Localization.T("Для простого текста и Markdown."),
            Function() DocumentChoiceLists.FontFamilies(ctx.Preferences.Invoke().TextFontFamilyProportional, InstalledFontsCached()).
                           Select(Function(f) New ChoiceItem(f.Id, f.Text)).ToArray(),
            Function(p) p.TextFontFamilyProportional, Sub(p, v) p.TextFontFamilyProportional = v)
        fontProp.Key = "TextFontFamilyProportional"
        fontProp.DefaultValue = Function() "Segoe UI"

        Dim fontMono = PageRows.Choice(ctx, "textdoc_font_monospace", Localization.T("Шрифт кода и данных"),
            Localization.T("Для журналов, JSON, XML, CSV и исходного кода."),
            Function() DocumentChoiceLists.FontFamilies(ctx.Preferences.Invoke().TextFontFamilyMonospace, InstalledFontsCached()).
                           Select(Function(f) New ChoiceItem(f.Id, f.Text)).ToArray(),
            Function(p) p.TextFontFamilyMonospace, Sub(p, v) p.TextFontFamilyMonospace = v)
        fontMono.Key = "TextFontFamilyMonospace"
        fontMono.DefaultValue = Function() "Consolas"

        Dim fontSize As New DecimalSetting("textdoc_font_size", Localization.T("Размер текста")) With {
            .Description = Localization.T("Размер шрифта в пунктах; учитывает масштаб экрана."),
            .Key = "TextFontSize",
            .Minimum = CDec(ModernViewerPreferences.TextFontSizeMin),
            .Maximum = CDec(ModernViewerPreferences.TextFontSizeMax),
            .Increment = 0.5D, .Decimals = 1,
            .Unit = Localization.T("пт"),
            .DefaultValue = Function() 12D,
            .Read = Function() CDec(ctx.Preferences.Invoke().TextFontSize),
            .Write = Sub(v) PageRows.Store(ctx, Sub(p) p.TextFontSize = CSng(v))}

        Dim theme = PageRows.Choice(ctx, "textdoc_theme", Localization.T("Тема документа"),
            Localization.T("Цвета текста и фона. «Как в системе» следует теме Windows."),
            Function() PageRows.Items(
                "system", Localization.T("Как в системе"),
                "light", Localization.T("Светлая"),
                "dark", Localization.T("Тёмная"),
                "sepia", Localization.T("Сепия"),
                "black", Localization.T("Чёрная")),
            Function(p) p.TextTheme, Sub(p, v) p.TextTheme = v)
        theme.Key = "TextTheme"
        theme.DefaultValue = Function() "system"

        Dim wrap = PageRows.Bool(ctx, "textdoc_wrap", Localization.T("Переносить длинные строки"),
            Localization.T("Без переноса длинная строка прокручивается в сторону."),
            Function(p) p.TextWrap, Sub(p, v) p.TextWrap = v)
        wrap.Key = "TextWrap"
        wrap.DefaultValue = Function() True

        Dim lineNumbers = PageRows.Bool(ctx, "textdoc_line_numbers", Localization.T("Номера строк"),
            Localization.T("Показывает номера строк слева от текста."),
            Function(p) p.TextLineNumbers, Sub(p, v) p.TextLineNumbers = v)
        lineNumbers.Key = "TextLineNumbers"
        lineNumbers.DefaultValue = Function() False

        Dim tabWidth = PageRows.Number(ctx, "textdoc_tab_width", Localization.T("Ширина табуляции"),
            Localization.T("Сколько колонок занимает символ табуляции на экране. Файл не меняется."),
            ModernViewerPreferences.TextTabWidthMin, ModernViewerPreferences.TextTabWidthMax, 4, Nothing,
            Function(p) p.TextTabWidth, Sub(p, v) p.TextTabWidth = v)
        tabWidth.Key = "TextTabWidth"

        Dim lineSpacing As New DecimalSetting("textdoc_line_spacing", Localization.T("Межстрочный интервал")) With {
            .Description = Localization.T("Расстояние между строками при чтении."),
            .Key = "TextLineSpacing",
            .Minimum = CDec(ModernViewerPreferences.TextLineSpacingMin),
            .Maximum = CDec(ModernViewerPreferences.TextLineSpacingMax),
            .Increment = 0.1D, .Decimals = 1,
            .DefaultValue = Function() 1.2D,
            .Read = Function() CDec(ctx.Preferences.Invoke().TextLineSpacing),
            .Write = Sub(v) PageRows.Store(ctx, Sub(p) p.TextLineSpacing = CSng(v))}

        Dim whitespace = PageRows.Bool(ctx, "textdoc_whitespace", Localization.T("Показывать пробелы и табуляции"),
            Localization.T("Делает видимыми пробелы, табуляции и концы строк при чтении."),
            Function(p) p.TextWhitespace, Sub(p, v) p.TextWhitespace = v)
        whitespace.Key = "TextWhitespace"
        whitespace.DefaultValue = Function() False

        Dim statusBar = PageRows.Bool(ctx, "textdoc_status_bar", Localization.T("Строка состояния"),
            Localization.T("Показывает под текстом строку, столбец, кодировку и концы строк."),
            Function(p) p.TextStatusBar, Sub(p, v) p.TextStatusBar = v)
        statusBar.Key = "TextStatusBar"
        statusBar.DefaultValue = Function() True

        Dim syntax = PageRows.Bool(ctx, "textdoc_syntax", Localization.T("Подсветка синтаксиса"),
            Localization.T("Выделяет цветом JSON, XML, YAML, Markdown, INI и журналы. Большие файлы показываются без подсветки."),
            Function(p) p.TextSyntaxHighlighting, Sub(p, v) p.TextSyntaxHighlighting = v)
        syntax.Key = "TextSyntaxHighlighting"
        syntax.DefaultValue = Function() True

        Dim markdown = PageRows.Choice(ctx, "textdoc_markdown", Localization.T("Вид Markdown"),
            Localization.T("С чего начинать файл Markdown. Ctrl+Shift+M переключает вид во время чтения."),
            Function() PageRows.Items(
                "source", Localization.T("Исходный текст"),
                "rendered", Localization.T("Оформленный вид")),
            Function(p) p.TextMarkdownPresentation, Sub(p, v) p.TextMarkdownPresentation = v)
        markdown.Key = "TextMarkdownPresentation"
        markdown.DefaultValue = Function() "source"

        Return New SettingGroup("text.appearance", Localization.T("Оформление")) With {
            .InitiallyOpen = False,
            .Summary = Function() AppearanceSummary(ctx.Preferences.Invoke()),
            .Rows = New SettingBase() {fontProp, fontMono, fontSize, theme, wrap, lineNumbers, tabWidth, lineSpacing, whitespace, statusBar, syntax, markdown}}
    End Function

    Private Shared Function EncodingGroup(ctx As ViewerPageContext) As SettingGroup
        Dim fallback = PageRows.Choice(ctx, "textdoc_fallback_encoding", Localization.T("Кодировка, если определить не удалось"),
            Localization.T("Какой считать кодировку файла, когда по содержимому её определить нельзя."),
            Function() DocumentChoiceLists.FallbackEncodings().Select(Function(e) New ChoiceItem(e.Id, e.Text)).ToArray(),
            Function(p) p.TextEncodingFallbackCodePage.ToString(CultureInfo.InvariantCulture),
            Sub(p, v) p.TextEncodingFallbackCodePage = Integer.Parse(v, CultureInfo.InvariantCulture))
        fallback.Key = "TextEncodingFallbackCodePage"
        fallback.DefaultValue = Function() "0"

        Dim findCase = PageRows.Bool(ctx, "textdoc_find_case", Localization.T("Учитывать регистр"),
            Localization.T("Поиск по файлу различает заглавные и строчные буквы."),
            Function(p) p.TextSearchCase, Sub(p, v) p.TextSearchCase = v)
        findCase.Key = "TextSearchCase"
        findCase.DefaultValue = Function() False

        Dim findWord = PageRows.Bool(ctx, "textdoc_find_word", Localization.T("Только слова целиком"),
            Localization.T("Поиск по файлу находит только слова целиком."),
            Function(p) p.TextSearchWholeWord, Sub(p, v) p.TextSearchWholeWord = v)
        findWord.Key = "TextSearchWholeWord"
        findWord.DefaultValue = Function() False

        Dim findRegex = PageRows.Bool(ctx, "textdoc_find_regex", Localization.T("Регулярные выражения"),
            Localization.T("Считает строку поиска регулярным выражением. Слишком долгий поиск останавливается."),
            Function(p) p.TextRegexSearch, Sub(p, v) p.TextRegexSearch = v)
        findRegex.Key = "TextRegexSearch"
        findRegex.DefaultValue = Function() False

        Dim readWindow = PageRows.Number(ctx, "textdoc_read_window", Localization.T("Размер части большого файла, МБ"),
            Localization.T("Файл больше предела правки читается частями такого размера."),
            ModernViewerPreferences.TextReadWindowMbMin, ModernViewerPreferences.TextReadWindowMbMax, 4, Nothing,
            Function(p) p.TextReadWindowMb, Sub(p, v) p.TextReadWindowMb = v)
        readWindow.Key = "TextReadWindowMb"

        Return New SettingGroup("text.encoding", Localization.T("Кодировка и поиск")) With {
            .InitiallyOpen = False,
            .Summary = Function() EncodingSummary(ctx.Preferences.Invoke()),
            .Rows = New SettingBase() {fallback, findCase, findWord, findRegex, readWindow}}
    End Function

    Private Shared Function SafetyGroup(ctx As ViewerPageContext) As SettingGroup
        Dim editLimit = PageRows.Number(ctx, "textdoc_edit_limit", Localization.T("Наибольший размер файла для правки, МБ"),
            Localization.T("Файл больше этого размера открывается только для чтения."),
            ModernViewerPreferences.TextEditingMaxMbMin, ModernViewerPreferences.TextEditingMaxMbMax, 16, Nothing,
            Function(p) p.TextEditingMaxMb, Sub(p, v) p.TextEditingMaxMb = v)
        editLimit.Key = "TextEditingMaxMb"

        Dim recovery = PageRows.Bool(ctx, "textdoc_recovery", Localization.T("Черновики несохранённых правок"),
            Localization.T("Периодически сохраняет зашифрованный черновик, чтобы правки пережили сбой. Для общих папок черновики не ведутся."),
            Function(p) p.TextRecoveryAutosave, Sub(p, v) p.TextRecoveryAutosave = v)
        recovery.Key = "TextRecoveryAutosave"
        recovery.DefaultValue = Function() True

        Dim recoveryInterval = PageRows.Number(ctx, "textdoc_recovery_interval", Localization.T("Интервал черновиков, с"),
            Localization.T("Как часто записывается черновик."),
            ModernViewerPreferences.TextRecoveryIntervalSecondsMin, ModernViewerPreferences.TextRecoveryIntervalSecondsMax, 30, Nothing,
            Function(p) p.TextRecoveryIntervalSeconds, Sub(p, v) p.TextRecoveryIntervalSeconds = v)
        recoveryInterval.Key = "TextRecoveryIntervalSeconds"

        Dim backup = PageRows.Bool(ctx, "textdoc_backup", Localization.T("Резервная копия при сохранении"),
            Localization.T("Перед перезаписью оставляет прежнюю версию рядом с файлом."),
            Function(p) p.TextBackupOnSave, Sub(p, v) p.TextBackupOnSave = v)
        backup.Key = "TextBackupOnSave"
        backup.DefaultValue = Function() True

        Dim backupVersions = PageRows.Number(ctx, "textdoc_backup_versions", Localization.T("Резервных копий на файл"),
            Localization.T("Сколько прежних версий хранится рядом с файлом."),
            ModernViewerPreferences.TextBackupVersionsMin, ModernViewerPreferences.TextBackupVersionsMax, 1, Nothing,
            Function(p) p.TextBackupVersions, Sub(p, v) p.TextBackupVersions = v)
        backupVersions.Key = "TextBackupVersions"

        Return New SettingGroup("text.safety", Localization.T("Правка и восстановление")) With {
            .InitiallyOpen = False,
            .Summary = Function() SafetySummary(ctx.Preferences.Invoke()),
            .Rows = New SettingBase() {editLimit, recovery, recoveryInterval, backup, backupVersions}}
    End Function

    Private Shared Function AppearanceSummary(p As ModernViewerPreferences) As String
        Return String.Join(" · ",
            p.TextFontFamilyProportional,
            Localization.TF("{0} пт", p.TextFontSize.ToString("0.#", CultureInfo.CurrentCulture)),
            ThemeLabel(p.TextTheme))
    End Function

    Private Shared Function EncodingSummary(p As ModernViewerPreferences) As String
        Dim code As String = p.TextEncodingFallbackCodePage.ToString(CultureInfo.InvariantCulture)
        Dim match = DocumentChoiceLists.FallbackEncodings().FirstOrDefault(Function(e) String.Equals(e.Id, code, StringComparison.Ordinal))
        Dim name As String = If(String.IsNullOrEmpty(match.Text), Localization.T("Системная (ANSI)"), match.Text)
        Return String.Join(" · ", name, Localization.TF("{0} МБ", p.TextReadWindowMb))
    End Function

    Private Shared Function SafetySummary(p As ModernViewerPreferences) As String
        Return String.Join(" · ",
            Localization.TF("{0} МБ", p.TextEditingMaxMb),
            Localization.TF("{0}: {1}", Localization.T("черновики"), OnOff(p.TextRecoveryAutosave)),
            Localization.TF("{0}: {1}", Localization.T("копия"), OnOff(p.TextBackupOnSave)))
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
