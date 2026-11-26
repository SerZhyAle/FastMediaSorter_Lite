#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Collections.Generic
Imports System.Drawing.Text
Imports System.Globalization
Imports System.Linq
Imports Fms.UiKit.Spike
Imports WpfColor = System.Windows.Media.Color

Friend NotInheritable Class SpikeText

    Private Shared _currentContext As ViewerPageContext
    Private Shared _installedFonts As List(Of String)

    Private Sub New()
    End Sub

    Friend Shared Sub Register(ctx As ViewerPageContext)
        _currentContext = ctx
        SpikeWindows.Register("spike-text",
                              Function() New SpikeNode() {TextNode(_currentContext)})
    End Sub

    Private Shared Function DocumentsInk(dark As Boolean) As WpfColor
        Return If(dark, WpfColor.FromRgb(&HDC, &HD2, &H46), WpfColor.FromRgb(&H78, &H64, &H0))
    End Function

    Private Shared Function TextNode(ctx As ViewerPageContext) As SpikeNode
        Return New SpikeNode("documents-text", Function() Localization.T("Текстовые файлы"), "app.settings",
                             AddressOf DocumentsInk, Function() TextPage(ctx))
    End Function

    Friend Shared Function BuildPage(ctx As ViewerPageContext) As SpikePage
        Return TextPage(ctx)
    End Function

    Private Shared Function TextPage(ctx As ViewerPageContext) As SpikePage
        Dim page As New SpikePage("documents-text", Function() Localization.T("Текстовые файлы")) With {
            .GlyphId = "app.settings"
        }

        Dim p As Func(Of ModernViewerPreferences) = Function() ctx.Preferences.Invoke()
        Dim apply As Action = Sub() If ctx.Applied IsNot Nothing Then ctx.Applied.Invoke()

        ' Group 1: text.basic (open)
        Dim gBasic As New SpikeGroup("text.basic", Function() Localization.T("Текстовые файлы")) With {.StartsOpen = True}
        gBasic.Rows.Add(BoolRow("textdoc_reader", "Полное чтение текстовых файлов",
                                "Открывает текстовые файлы в читателе со шрифтами, темами, номерами строк и поиском. Пока параметр выключен, показывается быстрый просмотр для сортировки.",
                                Function() p().FullTextReaderEnabled, Sub(v) p().FullTextReaderEnabled = v, apply))
        gBasic.Rows.Add(BoolRow("textdoc_editing", "Правка текстовых файлов",
                                "Разрешает править файлы этого компьютера и общих папок: кнопка «Править» или Ctrl+E. Действует при включённом полном чтении.",
                                Function() p().TextEditingEnabled, Sub(v) p().TextEditingEnabled = v, apply))
        gBasic.Rows.Add(BoolRow("textdoc_translation", "Перевод текстовых файлов",
                                "Добавляет на панель документа кнопку doc-html-translate: выделенный фрагмент, весь текст редактора или сохранённый файл. Текст передаётся копией, файл не сохраняется и не меняется. Действует при включённом полном чтении.",
                                Function() p().TextTranslationEnabled, Sub(v) p().TextTranslationEnabled = v, apply))
        gBasic.Rows.Add(ChoiceRow("textdoc_translation_scope", "Что переводить в первую очередь",
                                  "Какой пункт стоит первым в меню кнопки doc-html-translate.",
                                  Function() New KeyValuePair(Of String, String)() {
                                      New KeyValuePair(Of String, String)("selection_or_buffer", Localization.T("Выделенный фрагмент")),
                                      New KeyValuePair(Of String, String)("file", Localization.T("Сохранённый файл"))
                                  },
                                  Function() p().TextTranslationScope, Sub(v) p().TextTranslationScope = v, apply))
        gBasic.Rows.Add(BoolRow("textdoc_remember_position", "Запоминать позицию в текстовых файлах",
                                "Открывает файл там, где вы остановились.",
                                Function() p().TextRememberPosition, Sub(v) p().TextRememberPosition = v, apply))
        gBasic.Rows.Add(BoolRow("textdoc_remember_encoding", "Запоминать выбранную кодировку",
                                "Помнит кодировку, выбранную вручную для файла, пока файл не изменится.",
                                Function() p().TextRememberEncoding, Sub(v) p().TextRememberEncoding = v, apply))
        gBasic.Rows.Add(New SpikeRow("textdoc_clear_history", SpikeRowKind.Action, Function() Localization.T("Очистить историю текстовых файлов")) With {
            .Hint = Function() Localization.T("Удаляет запомненные позиции и кодировки. Сами файлы и общие настройки не меняются."),
            .GetValue = Function() CObj(Localization.T("Очистить")),
            .Run = Sub(w) AppFileLogger.WriteLine("Spike: textdoc_clear_history pressed")
        })
        page.Groups.Add(gBasic)

        ' Group 2: text.appearance (collapsed)
        Dim gApp As New SpikeGroup("text.appearance", Function() Localization.T("Оформление текстовых файлов")) With {.StartsOpen = False}
        gApp.Rows.Add(ChoiceRow("textdoc_font_proportional", "Шрифт обычного текста",
                                "Для простого текста и Markdown.",
                                Function() FontChoices(p().TextFontFamilyProportional),
                                Function() p().TextFontFamilyProportional, Sub(v) p().TextFontFamilyProportional = v, apply))
        gApp.Rows.Add(ChoiceRow("textdoc_font_monospace", "Шрифт кода и данных",
                                "Для журналов, JSON, XML, CSV и исходного кода.",
                                Function() FontChoices(p().TextFontFamilyMonospace),
                                Function() p().TextFontFamilyMonospace, Sub(v) p().TextFontFamilyMonospace = v, apply))
        gApp.Rows.Add(DecimalRow("textdoc_font_size", "Размер текста",
                                 "Размер шрифта в пунктах; учитывает масштаб экрана.",
                                 CDbl(ModernViewerPreferences.TextFontSizeMin), CDbl(ModernViewerPreferences.TextFontSizeMax), 0.5,
                                 Function() CDbl(p().TextFontSize), Sub(v) p().TextFontSize = CSng(v), apply))
        gApp.Rows.Add(ChoiceRow("textdoc_theme", "Тема документа",
                                "Цвета текста и фона. «Как в системе» следует теме Windows.",
                                Function() New KeyValuePair(Of String, String)() {
                                    New KeyValuePair(Of String, String)("system", Localization.T("Как в системе")),
                                    New KeyValuePair(Of String, String)("light", Localization.T("Светлая")),
                                    New KeyValuePair(Of String, String)("dark", Localization.T("Тёмная")),
                                    New KeyValuePair(Of String, String)("sepia", Localization.T("Сепия")),
                                    New KeyValuePair(Of String, String)("black", Localization.T("Чёрная"))
                                },
                                Function() p().TextTheme, Sub(v) p().TextTheme = v, apply))
        gApp.Rows.Add(BoolRow("textdoc_wrap", "Переносить длинные строки",
                              "Без переноса длинная строка прокручивается в сторону.",
                              Function() p().TextWrap, Sub(v) p().TextWrap = v, apply))
        gApp.Rows.Add(BoolRow("textdoc_line_numbers", "Номера строк",
                              "Показывает номера строк слева от текста.",
                              Function() p().TextLineNumbers, Sub(v) p().TextLineNumbers = v, apply))
        gApp.Rows.Add(NumberRow("textdoc_tab_width", "Ширина табуляции",
                                "Сколько колонок занимает символ табуляции на экране. Файл не меняется.",
                                ModernViewerPreferences.TextTabWidthMin, ModernViewerPreferences.TextTabWidthMax,
                                Function() p().TextTabWidth, Sub(v) p().TextTabWidth = v, apply))
        gApp.Rows.Add(DecimalRow("textdoc_line_spacing", "Межстрочный интервал",
                                 "Расстояние между строками при чтении.",
                                 CDbl(ModernViewerPreferences.TextLineSpacingMin), CDbl(ModernViewerPreferences.TextLineSpacingMax), 0.1,
                                 Function() CDbl(p().TextLineSpacing), Sub(v) p().TextLineSpacing = CSng(v), apply))
        gApp.Rows.Add(BoolRow("textdoc_whitespace", "Показывать пробелы и табуляции",
                              "Делает видимыми пробелы, табуляции и концы строк при чтении.",
                              Function() p().TextWhitespace, Sub(v) p().TextWhitespace = v, apply))
        gApp.Rows.Add(BoolRow("textdoc_status_bar", "Строка состояния",
                              "Показывает под текстом строку, столбец, кодировку и концы строк.",
                              Function() p().TextStatusBar, Sub(v) p().TextStatusBar = v, apply))
        gApp.Rows.Add(BoolRow("textdoc_syntax", "Подсветка синтаксиса",
                              "Выделяет цветом JSON, XML, YAML, Markdown, INI и журналы. Большие файлы показываются без подсветки.",
                              Function() p().TextSyntaxHighlighting, Sub(v) p().TextSyntaxHighlighting = v, apply))
        gApp.Rows.Add(ChoiceRow("textdoc_markdown", "Вид Markdown",
                                "С чего начинать файл Markdown. Ctrl+Shift+M переключает вид во время чтения.",
                                Function() New KeyValuePair(Of String, String)() {
                                    New KeyValuePair(Of String, String)("source", Localization.T("Исходный текст")),
                                    New KeyValuePair(Of String, String)("rendered", Localization.T("Оформленный вид"))
                                },
                                Function() p().TextMarkdownPresentation, Sub(v) p().TextMarkdownPresentation = v, apply))
        page.Groups.Add(gApp)

        ' Group 3: text.encoding (collapsed)
        Dim gEnc As New SpikeGroup("text.encoding", Function() Localization.T("Кодировка и поиск в текстовых файлах")) With {.StartsOpen = False}
        gEnc.Rows.Add(New SpikeRow("textdoc_fallback_encoding", SpikeRowKind.Choice, Function() Localization.T("Кодировка, если определить не удалось")) With {
            .Hint = Function() Localization.T("Какой считать кодировку файла, когда по содержимому её определить нельзя."),
            .Choices = AddressOf EncodingChoices,
            .GetValue = Function() CObj(p().TextEncodingFallbackCodePage.ToString(CultureInfo.InvariantCulture)),
            .SetValue = Sub(v)
                            Dim cp As Integer
                            If Integer.TryParse(CStr(v), NumberStyles.Integer, CultureInfo.InvariantCulture, cp) Then
                                p().TextEncodingFallbackCodePage = cp
                                apply()
                            End If
                        End Sub
        })
        gEnc.Rows.Add(BoolRow("textdoc_find_case", "Учитывать регистр",
                              "Поиск по файлу различает заглавные и строчные буквы.",
                              Function() p().TextSearchCase, Sub(v) p().TextSearchCase = v, apply))
        gEnc.Rows.Add(BoolRow("textdoc_find_word", "Только слова целиком",
                              "Поиск по файлу находит только слова целиком.",
                              Function() p().TextSearchWholeWord, Sub(v) p().TextSearchWholeWord = v, apply))
        gEnc.Rows.Add(BoolRow("textdoc_find_regex", "Регулярные выражения",
                              "Считает строку поиска регулярным выражением. Слишком долгий поиск останавливается.",
                              Function() p().TextRegexSearch, Sub(v) p().TextRegexSearch = v, apply))
        gEnc.Rows.Add(NumberRow("textdoc_read_window", "Размер части большого файла, МБ",
                                "Файл больше предела правки читается частями такого размера.",
                                ModernViewerPreferences.TextReadWindowMbMin, ModernViewerPreferences.TextReadWindowMbMax,
                                Function() p().TextReadWindowMb, Sub(v) p().TextReadWindowMb = v, apply))
        page.Groups.Add(gEnc)

        ' Group 4: text.safety (collapsed)
        Dim gSafe As New SpikeGroup("text.safety", Function() Localization.T("Правка и восстановление текстовых файлов")) With {.StartsOpen = False}
        gSafe.Rows.Add(NumberRow("textdoc_edit_limit", "Наибольший размер файла для правки, МБ",
                                 "Файл больше этого размера открывается только для чтения.",
                                 ModernViewerPreferences.TextEditingMaxMbMin, ModernViewerPreferences.TextEditingMaxMbMax,
                                 Function() p().TextEditingMaxMb, Sub(v) p().TextEditingMaxMb = v, apply))
        gSafe.Rows.Add(BoolRow("textdoc_recovery", "Черновики несохранённых правок",
                               "Периодически сохраняет зашифрованный черновик, чтобы правки пережили сбой. Для общих папок черновики не ведутся.",
                               Function() p().TextRecoveryAutosave, Sub(v) p().TextRecoveryAutosave = v, apply))
        gSafe.Rows.Add(NumberRow("textdoc_recovery_interval", "Интервал черновиков, с",
                                 "Как часто записывается черновик.",
                                 ModernViewerPreferences.TextRecoveryIntervalSecondsMin, ModernViewerPreferences.TextRecoveryIntervalSecondsMax,
                                 Function() p().TextRecoveryIntervalSeconds, Sub(v) p().TextRecoveryIntervalSeconds = v, apply))
        gSafe.Rows.Add(BoolRow("textdoc_backup", "Резервная копия при сохранении",
                               "Перед перезаписью оставляет прежнюю версию рядом с файлом.",
                               Function() p().TextBackupOnSave, Sub(v) p().TextBackupOnSave = v, apply))
        gSafe.Rows.Add(NumberRow("textdoc_backup_versions", "Резервных копий на файл",
                                 "Сколько прежних версий хранится рядом с файлом.",
                                 ModernViewerPreferences.TextBackupVersionsMin, ModernViewerPreferences.TextBackupVersionsMax,
                                 Function() p().TextBackupVersions, Sub(v) p().TextBackupVersions = v, apply))
        page.Groups.Add(gSafe)

        Return page
    End Function

    Private Shared Function BoolRow(id As String, captionKey As String, hintKey As String,
                                    getter As Func(Of Boolean), setter As Action(Of Boolean), apply As Action) As SpikeRow
        Return New SpikeRow(id, SpikeRowKind.Bool, Function() Localization.T(captionKey)) With {
            .Hint = Function() Localization.T(hintKey),
            .GetValue = Function() CObj(getter.Invoke()),
            .SetValue = Sub(v)
                            setter.Invoke(CBool(v))
                            apply.Invoke()
                        End Sub
        }
    End Function

    Private Shared Function ChoiceRow(id As String, captionKey As String, hintKey As String,
                                      choices As Func(Of IReadOnlyList(Of KeyValuePair(Of String, String))),
                                      getter As Func(Of String), setter As Action(Of String), apply As Action) As SpikeRow
        Return New SpikeRow(id, SpikeRowKind.Choice, Function() Localization.T(captionKey)) With {
            .Hint = Function() Localization.T(hintKey),
            .Choices = choices,
            .GetValue = Function() CObj(getter.Invoke()),
            .SetValue = Sub(v)
                            setter.Invoke(CStr(v))
                            apply.Invoke()
                        End Sub
        }
    End Function

    Private Shared Function NumberRow(id As String, captionKey As String, hintKey As String,
                                      minVal As Integer, maxVal As Integer,
                                      getter As Func(Of Integer), setter As Action(Of Integer), apply As Action) As SpikeRow
        Return New SpikeRow(id, SpikeRowKind.Number, Function() Localization.T(captionKey)) With {
            .Hint = Function() Localization.T(hintKey),
            .Minimum = CDbl(minVal),
            .Maximum = CDbl(maxVal),
            .Step = 1.0,
            .GetValue = Function() CObj(CDbl(getter.Invoke())),
            .SetValue = Sub(v)
                            setter.Invoke(CInt(Math.Round(CDbl(v))))
                            apply.Invoke()
                        End Sub
        }
    End Function

    Private Shared Function DecimalRow(id As String, captionKey As String, hintKey As String,
                                       minVal As Double, maxVal As Double, stepVal As Double,
                                       getter As Func(Of Double), setter As Action(Of Double), apply As Action) As SpikeRow
        Return New SpikeRow(id, SpikeRowKind.[Decimal], Function() Localization.T(captionKey)) With {
            .Hint = Function() Localization.T(hintKey),
            .Minimum = minVal,
            .Maximum = maxVal,
            .Step = stepVal,
            .GetValue = Function() CObj(getter.Invoke()),
            .SetValue = Sub(v)
                            setter.Invoke(CDbl(v))
                            apply.Invoke()
                        End Sub
        }
    End Function

    Private Shared Function FontChoices(current As String) As IReadOnlyList(Of KeyValuePair(Of String, String))
        If _installedFonts Is Nothing Then
            Using col As New InstalledFontCollection()
                _installedFonts = col.Families.Select(Function(f) f.Name).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(Function(n) n, StringComparer.OrdinalIgnoreCase).ToList()
            End Using
        End If
        Dim list As New List(Of KeyValuePair(Of String, String))(_installedFonts.Count + 1)
        If Not String.IsNullOrWhiteSpace(current) AndAlso Not _installedFonts.Contains(current, StringComparer.OrdinalIgnoreCase) Then
            list.Add(New KeyValuePair(Of String, String)(current, current))
        End If
        For Each f As String In _installedFonts
            list.Add(New KeyValuePair(Of String, String)(f, f))
        Next
        Return list
    End Function

    Private Shared Function EncodingChoices() As IReadOnlyList(Of KeyValuePair(Of String, String))
        Dim list As New List(Of KeyValuePair(Of String, String))()
        list.Add(New KeyValuePair(Of String, String)("0", Localization.T("Системная (ANSI)")))
        For Each cand In TextEncodingDetector.ManualCandidates
            list.Add(New KeyValuePair(Of String, String)(cand.CodePage.ToString(CultureInfo.InvariantCulture), cand.Name))
        Next
        Return list
    End Function

End Class
#End If
