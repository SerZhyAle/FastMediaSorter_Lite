#If Not NETFRAMEWORK Then
Option Strict On
Imports System.Globalization
Imports System.Runtime.CompilerServices
Imports System.Threading.Tasks
Imports Fms.UiKit.Model

''' <summary>Page `documents-converter` (structure/v-settings-b.md section 6, slice 21-C3). The caption is a product name.</summary>
Friend NotInheritable Class DocumentsConverterPage
    Private Sub New()
    End Sub

    Private NotInheritable Class ConverterCheckState
        Friend Text As String
        Friend Tone As Tone = Tone.Neutral
        Friend Busy As Boolean
    End Class

    ''' <summary>Per-context check answer so a rebuilt page or language switch shows the last check result.</summary>
    Private Shared ReadOnly States As New ConditionalWeakTable(Of ViewerPageContext, ConverterCheckState)()

    Friend Shared Function Node(ctx As ViewerPageContext) As PageNode
        Return New PageNode("documents-converter", "doc-html-translate", "action.convert") With {
            .IdentityInk = "settingsNavDocuments",
            .Purpose = Localization.T("Обработка PDF, EPUB и текстов программой doc-html-translate: что делать с документом, распознавание и перевод, готовые страницы."),
            .HelpId = "settings.documents-converter",
            .Content = Function() Build(ctx)}
    End Function

    Private Shared Function Build(ctx As ViewerPageContext) As SettingsPage
        Dim state As ConverterCheckState = States.GetOrCreateValue(ctx)
        Return New SettingsPage With {
            .Groups = New SettingGroup() {
                RunGroup(ctx, state),
                OcrGroup(ctx),
                PagesGroup(ctx)}}
    End Function

    Private Shared Function RunGroup(ctx As ViewerPageContext, state As ConverterCheckState) As SettingGroup
        Dim hint As String = Localization.T("Проверка выполняется только по кнопке: ничего не устанавливается и не скачивается.")

        Dim enabled = PageRows.Bool(ctx, "doc_converter_enabled", Localization.T("Обработка документов в doc-html-translate"),
            Localization.T("Кнопка doc-html-translate в PDF и EPUB сначала проверяет программу и спрашивает, что сделать с документом. Пока параметр выключен, кнопка передаёт документ программе сразу. Перевод изображений не меняется."),
            Function(p) p.DocumentConverterEnabled, Sub(p, v) p.DocumentConverterEnabled = v)
        enabled.DefaultValue = Function() False

        Dim mode = PageRows.Choice(ctx, "doc_converter_mode", Localization.T("Что делать с документом"),
            Localization.T("Что предлагается первым: страница для перевода в браузере, только преобразование, перевод локальной моделью Ollama или платный перевод через Google."),
            Function() PageRows.Items(
                DocHtmlJobArguments.ModeBrowser, Localization.T("Открыть в браузере"),
                DocHtmlJobArguments.ModeConvert, Localization.T("Только преобразовать"),
                DocHtmlJobArguments.ModeLocal, Localization.T("Перевести через Ollama"),
                DocHtmlJobArguments.ModePaid, Localization.T("Перевести через Google")),
            Function(p) p.DocumentProcessingMode, Sub(p, v) p.DocumentProcessingMode = v)
        mode.DefaultValue = Function() DocHtmlJobArguments.ModeBrowser

        Dim checkCmd As New KitCommand("doc-converter-check", Localization.T("Проверить doc-html-translate"),
            Async Function(c)
                state.Busy = True
                Try
                    Dim answer As CommandResult = Await DocumentSettingsCommands.CheckConverterAsync(ctx.Preferences.Invoke().DocumentConverterLocation)
                    state.Text = answer.Text
                    state.Tone = PageRows.ToneOf(answer.Tone)
                Finally
                    state.Busy = False
                End Try
                If c IsNot Nothing AndAlso c.Session IsNot Nothing Then Await c.Session.RefreshAsync()
            End Function) With {
            .CanRun = Function(c) Not state.Busy}

        Dim location As New PathSetting("doc_converter_location", Localization.T("Программа doc-html-translate")) With {
            .Description = Localization.T("Полный путь к doc-html-translate.exe. Пустое поле - найти программу автоматически."),
            .PathKind = PathKind.File,
            .Filter = "doc-html-translate.exe|doc-html-translate.exe",
            .MustExist = False,
            .DefaultValue = Function() String.Empty,
            .Validate = Function(v) If(String.IsNullOrEmpty(v) OrElse DocHtmlConverterLocator.IsAcceptableExplicitPath(v),
                                       Nothing, Localization.T("Нужен полный путь к doc-html-translate.exe.")),
            .Read = Function() ctx.Preferences.Invoke().DocumentConverterLocation,
            .Write = Sub(v) PageRows.Store(ctx, Sub(p) p.DocumentConverterLocation = If(v, String.Empty).Trim())}

        Dim checkState As New StateSetting("doc_converter_check", Localization.T("Проверить doc-html-translate")) With {
            .Text = Function() If(String.IsNullOrEmpty(state.Text), hint, state.Text),
            .Tone = Function() If(String.IsNullOrEmpty(state.Text), Tone.Neutral, state.Tone),
            .Busy = Function() state.Busy,
            .Command = checkCmd}

        Dim destination = PageRows.Choice(ctx, "doc_converter_destination", Localization.T("Где открывать готовую страницу"),
            Localization.T("В просмотрщике страница открывается поверх документа, с командами возврата к нему, сохранения и повторной обработки. Для этого нужен включённый просмотр HTML; без него страница открывается в браузере."),
            Function() PageRows.Items(
                "browser", Localization.T("В браузере"),
                "viewer", Localization.T("В просмотрщике")),
            Function(p) p.DocumentResultDestination, Sub(p, v) p.DocumentResultDestination = v)
        destination.DefaultValue = Function() "browser"

        Dim autoOpen = PageRows.Bool(ctx, "doc_converter_auto_open", Localization.T("Открывать готовую страницу сразу"),
            Localization.T("Готовая страница сразу открывается, если вы всё ещё смотрите этот документ. Иначе программа сообщает, где лежит страница."),
            Function(p) p.DocumentOpenResultAutomatically, Sub(p, v) p.DocumentOpenResultAutomatically = v)
        autoOpen.DefaultValue = Function() True

        Return New SettingGroup("converter.run", Localization.T("Обработка")) With {
            .InitiallyOpen = True,
            .Rows = New SettingBase() {enabled, mode, location, checkState, destination, autoOpen}}
    End Function

    Private Shared Function OcrGroup(ctx As ViewerPageContext) As SettingGroup
        Dim ocrMode = PageRows.Choice(ctx, "doc_converter_ocr", Localization.T("Распознавание текста"),
            Localization.T("Автоматически: doc-html-translate распознаёт текст только там, где его нет, например в сканах. Всегда: распознаются все страницы, это дольше."),
            Function() PageRows.Items(
                "auto", Localization.T("Автоматически, для сканов"),
                "force", Localization.T("Всегда распознавать")),
            Function(p) p.DocumentOcrMode, Sub(p, v) p.DocumentOcrMode = v)
        ocrMode.DefaultValue = Function() "auto"

        Dim ocrLangs = LanguageRow(ctx, "doc_converter_ocr_langs",
            Localization.T("Языки распознавания"),
            Localization.T("Языки распознавания, например rus+eng. Пустое поле - языки выбирает doc-html-translate."),
            Function(p) p.DocumentOcrLanguages, Sub(p, v) p.DocumentOcrLanguages = v)

        Dim srcLang = LanguageRow(ctx, "doc_converter_src",
            Localization.T("Язык документа"),
            Localization.T("Язык документа для перевода через Ollama, например en. Пустое поле - определяется автоматически."),
            Function(p) p.DocumentSourceLanguage, Sub(p, v) p.DocumentSourceLanguage = v)

        Dim dstLang = LanguageRow(ctx, "doc_converter_dst",
            Localization.T("Язык перевода"),
            Localization.T("На какой язык переводить через Ollama, например uk. Пустое поле - язык интерфейса программы."),
            Function(p) p.DocumentTargetLanguage, Sub(p, v) p.DocumentTargetLanguage = v)

        Dim model As New TextSetting("doc_converter_model", Localization.T("Модель Ollama")) With {
            .Description = Localization.T("Модель Ollama для перевода, например llama3.1:8b. Пустое поле - модель, настроенная в doc-html-translate."),
            .MaxLength = 128,
            .LtrValue = True,
            .DefaultValue = Function() String.Empty,
            .Validate = Function(v) If(String.IsNullOrEmpty(v) OrElse DocHtmlJobArguments.IsModelName(v.Trim()), Nothing, Localization.T("Модель Ollama")),
            .Read = Function() ctx.Preferences.Invoke().DocumentLocalModel,
            .Write = Sub(v) PageRows.Store(ctx, Sub(p) p.DocumentLocalModel = If(v, String.Empty).Trim())}

        Dim cost = PageRows.Number(ctx, "doc_converter_cost", Localization.T("Предел расходов на перевод через Google, $"),
            Localization.T("Перевод через Google платный и идёт с ключом Google, сохранённым в doc-html-translate. Перед каждым запуском программа спрашивает разрешения; doc-html-translate не начнёт перевод, если оценка выше предела. 0 - предел не задан: перевод через Google тогда делается в окне doc-html-translate."),
            0, CInt(DocHtmlJobArguments.MaxPaidCostLimit), 0, Nothing,
            Function(p) p.DocumentPaidCostLimit, Sub(p, v) p.DocumentPaidCostLimit = v)

        Dim timeout = PageRows.Number(ctx, "doc_converter_timeout", Localization.T("Наибольшее время обработки, мин"),
            Localization.T("Обработка, которая идёт дольше, останавливается; незаконченная страница не открывается."),
            1, 240, 30, Nothing,
            Function(p) p.DocumentJobTimeoutMinutes, Sub(p, v) p.DocumentJobTimeoutMinutes = v)

        Return New SettingGroup("converter.ocr", Localization.T("Распознавание и перевод")) With {
            .InitiallyOpen = False,
            .Summary = Function() OcrSummary(ctx.Preferences.Invoke()),
            .Rows = New SettingBase() {ocrMode, ocrLangs, srcLang, dstLang, model, cost, timeout}}
    End Function

    Private Shared Function PagesGroup(ctx As ViewerPageContext) As SettingGroup
        Dim reuse = PageRows.Bool(ctx, "doc_converter_reuse", Localization.T("Открывать готовую страницу повторно"),
            Localization.T("Если документ не менялся и параметры те же, открывается готовая страница без новой обработки."),
            Function(p) p.DocumentReuseResults, Sub(p, v) p.DocumentReuseResults = v)
        reuse.DefaultValue = Function() True

        Dim cache = PageRows.Number(ctx, "doc_converter_cache", Localization.T("Место для готовых страниц, МБ"),
            Localization.T("Сколько места занимают готовые страницы. Перед новой обработкой старые удаляются; страницы, открытые в браузере, остаются до очистки."),
            128, 8192, 1024, Nothing,
            Function(p) p.DocumentResultCacheMb, Sub(p, v) p.DocumentResultCacheMb = v)

        Dim retention = PageRows.Number(ctx, "doc_converter_retention", Localization.T("Хранить готовые страницы, дней"),
            Localization.T("Страницы старше этого срока удаляются перед новой обработкой, кроме открытых в браузере."),
            1, 90, 7, Nothing,
            Function(p) p.DocumentResultRetentionDays, Sub(p, v) p.DocumentResultRetentionDays = v)

        Dim keep = PageRows.Bool(ctx, "doc_converter_keep", Localization.T("Не удалять готовые страницы"),
            Localization.T("Готовые страницы не удаляются по сроку хранения и по месту, только кнопкой «Очистить». Сохранённая вами копия - ваш файл, её очистка не трогает."),
            Function(p) p.DocumentKeepCompletedResults, Sub(p, v) p.DocumentKeepCompletedResults = v)
        keep.DefaultValue = Function() False

        Dim clearing As Boolean = False
        Dim clearCmd As New KitCommand("doc-converter-clear", Localization.T("Очистить"),
            Async Function(c)
                clearing = True
                Try
                    Dim answer As CommandResult = Await DocumentSettingsCommands.ClearConverterPagesAsync(Function() ctx.Host.ClearDocumentResultsAsync())
                    If c IsNot Nothing AndAlso c.Session IsNot Nothing AndAlso answer IsNot Nothing AndAlso Not String.IsNullOrEmpty(answer.Text) Then
                        c.Session.Notify(answer.Text, PageRows.ToneOf(answer.Tone))
                    End If
                Finally
                    clearing = False
                End Try
            End Function) With {
            .Rank = CommandRank.Destructive,
            .CanRun = Function(c) Not clearing,
            .Confirm = Function(c) PageRows.ToQuestion(AskSpecs.ClearConverterPages())}

        Dim clearPages As New ActionSetting("doc_converter_clear", Localization.T("Очистить готовые страницы")) With {
            .Description = Localization.T("Удаляет все готовые страницы doc-html-translate, кроме той, что делается сейчас. Исходные документы не меняются."),
            .Commands = New KitCommand() {clearCmd}}

        Return New SettingGroup("converter.pages", Localization.T("Готовые страницы")) With {
            .InitiallyOpen = False,
            .Summary = Function() PagesSummary(ctx.Preferences.Invoke()),
            .Rows = New SettingBase() {reuse, cache, retention, keep, clearPages}}
    End Function

    Private Shared Function LanguageRow(ctx As ViewerPageContext, id As String, caption As String, description As String,
                                        read As Func(Of ModernViewerPreferences, String),
                                        write As Action(Of ModernViewerPreferences, String)) As TextSetting
        Return New TextSetting(id, caption) With {
            .Description = description,
            .MaxLength = 64,
            .LtrValue = True,
            .DefaultValue = Function() String.Empty,
            .Validate = Function(v) If(String.IsNullOrEmpty(v) OrElse DocHtmlJobArguments.IsLanguageList(v.Trim()), Nothing, caption),
            .Read = Function() read(ctx.Preferences.Invoke()),
            .Write = Sub(v) PageRows.Store(ctx, Sub(p) write(p, If(v, String.Empty).Trim()))}
    End Function

    Private Shared Function OcrSummary(p As ModernViewerPreferences) As String
        Return If(String.Equals(p.DocumentOcrMode, "force", StringComparison.Ordinal),
                  Localization.T("Всегда распознавать"),
                  Localization.T("Автоматически, для сканов"))
    End Function

    Private Shared Function PagesSummary(p As ModernViewerPreferences) As String
        Return String.Join(" · ",
            Localization.TF("{0} МБ", p.DocumentResultCacheMb),
            p.DocumentResultRetentionDays.ToString(CultureInfo.InvariantCulture))
    End Function
End Class
#End If
