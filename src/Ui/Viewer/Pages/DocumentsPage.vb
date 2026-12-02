#If Not NETFRAMEWORK Then
Option Strict On
Imports System.Linq
Imports Fms.UiKit.Model

''' <summary>Page `documents` (structure/v-settings-b.md section 1, slice 21-C1): what every document kind shares.</summary>
Friend NotInheritable Class DocumentsPage
    Private Sub New()
    End Sub

    ''' <summary>Cached system voice names so the Choices lambda stays under the M14 2 ms ceiling.</summary>
    Private Shared _cachedVoices As String()

    Private Shared Function InstalledVoicesCached() As String()
        If _cachedVoices Is Nothing Then _cachedVoices = DocumentSpeech.InstalledVoices()
        Return _cachedVoices
    End Function

    Friend Shared Function Node(ctx As ViewerPageContext) As PageNode
        Return New PageNode("documents", Localization.T("Документы"), "content.document") With {
            .Purpose = Localization.T("Что общего у всех документов: запоминание места и вида, переход между файлами, чтение вслух и кэш в памяти. У каждого вида документа есть своя страница ниже."),
            .HelpId = "settings.documents",
            .Content = Function() Build(ctx),
            .Children = New PageNode() {
                DocumentsPdfPage.Node(ctx),
                DocumentsEpubPage.Node(ctx),
                DocumentsTextPage.Node(ctx),
                DocumentsHtmlPage.Node(ctx),
                DocumentsConverterPage.Node(ctx)}}
    End Function

    Private Shared Function Build(ctx As ViewerPageContext) As SettingsPage
        Dim ttsOn As Func(Of Boolean) = Function() ctx.Preferences.Invoke().DocumentTtsEnabled
        Dim ttsReason As Func(Of String) = Function() Localization.T("Включите чтение вслух.")

        Dim rememberPos = PageRows.Bool(ctx, "doc_RememberDocumentPosition", Localization.T("Запоминать позицию чтения"),
            Localization.T("Документ открывается на месте, где вы остановились. Запоминаются позиции последних 500 версий файлов."),
            Function(p) p.RememberDocumentPosition, Sub(p, v) p.RememberDocumentPosition = v)
        rememberPos.DefaultValue = Function() True

        Dim rememberApp = PageRows.Bool(ctx, "doc_RememberDocumentAppearance", Localization.T("Запоминать оформление документа"),
            Localization.T("Режим просмотра, масштаб и цвет страницы, выбранные для отдельного документа, возвращаются при его открытии."),
            Function(p) p.RememberDocumentAppearance, Sub(p, v) p.RememberDocumentAppearance = v)
        rememberApp.DefaultValue = Function() True

        Dim boundary = PageRows.Bool(ctx, "doc_DocumentBoundaryNavigation", Localization.T("Переходить к следующему файлу на границе документа"),
            Localization.T("Страница вперёд на последней странице открывает следующий файл, страница назад на первой - предыдущий. Действует в полном чтении PDF и EPUB."),
            Function(p) p.DocumentBoundaryNavigation, Sub(p, v) p.DocumentBoundaryNavigation = v)
        boundary.DefaultValue = Function() False

        Dim tts = PageRows.Bool(ctx, "doc_DocumentTtsEnabled", Localization.T("Чтение вслух"),
            Localization.T("Добавляет на панель документа кнопку чтения вслух голосом Windows. Службы голоса не запускаются и ничего не скачивается."),
            Function(p) p.DocumentTtsEnabled, Sub(p, v) p.DocumentTtsEnabled = v)
        tts.DefaultValue = Function() False

        Dim voice = PageRows.Choice(ctx, "doc_DocumentTtsVoice", Localization.T("Голос"), Nothing,
            Function() DocumentChoiceLists.Voices(ctx.Preferences.Invoke().DocumentTtsVoice, InstalledVoicesCached()).
                           Select(Function(v) New ChoiceItem(v.Id, v.Text)).ToArray(),
            Function(p) p.DocumentTtsVoice, Sub(p, v) p.DocumentTtsVoice = v)
        voice.DefaultValue = Function() String.Empty
        voice.EnabledWhen = ttsOn
        voice.DisabledReason = ttsReason

        Dim rate As New DecimalSetting("doc_DocumentTtsRate", Localization.T("Скорость чтения")) With {
            .Minimum = 0.5D, .Maximum = 2D, .Increment = 0.1D, .Decimals = 1, .DefaultValue = Function() 1D,
            .Read = Function() CDec(ctx.Preferences.Invoke().DocumentTtsRate),
            .Write = Sub(v) PageRows.Store(ctx, Sub(p) p.DocumentTtsRate = CDbl(v)),
            .EnabledWhen = ttsOn, .DisabledReason = ttsReason}

        Dim memCache = PageRows.Number(ctx, "doc_DocumentMemoryCacheMb", Localization.T("Кэш документов в памяти"),
            Localization.T("Сколько памяти занимают страницы, открытые для чтения. HTML-страницы входят в тот же кэш."),
            64, 1024, 256, Localization.T("МБ"),
            Function(p) p.DocumentMemoryCacheMb, Sub(p, v) p.DocumentMemoryCacheMb = v)

        Dim clear As New ActionSetting("doc_clear_history", Localization.T("Очистить историю чтения")) With {
            .Description = Localization.T("Удаляет запомненные позиции чтения. Закладки и оформление документов не меняются."),
            .Commands = New KitCommand() {
                PageRows.Run("doc-clear-history", Localization.T("Очистить"),
                             Function() DocumentSettingsCommands.ClearReadingHistoryAsync(ctx.Preferences.Invoke()),
                             AddressOf AskSpecs.ClearReadingHistory, destructive:=True, apply:=ctx)}}

        Dim keysNote As New InfoSetting("doc_keys_note", Localization.T("Клавиши документа")) With {
            .Value = Function() Localization.T("Документы: колесо и PgUp/PgDn - прокрутка или страницы; Ctrl+колесо - масштаб; Home/End - начало/конец документа, Ctrl+Home/End - первый/последний файл. Стрелки - файлы."),
            .IsData = False}

        Dim basic As New SettingGroup("basic", String.Empty) With {
            .Collapsible = False,
            .Flow = GroupFlow.Auto,
            .Rows = New SettingBase() {
                rememberPos,
                rememberApp,
                boundary,
                tts,
                voice,
                rate,
                memCache,
                clear,
                keysNote}}

        Return New SettingsPage With {.Groups = New SettingGroup() {basic}}
    End Function
End Class
#End If
