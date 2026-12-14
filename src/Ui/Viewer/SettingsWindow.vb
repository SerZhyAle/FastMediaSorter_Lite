#If Not NETFRAMEWORK Then
Option Strict On
Imports System.Collections.Generic
Imports Sza.UiKit.Model

''' <summary>The window `settings` (structure/v-settings-a.md 1.1-1.3, 1.6): the Settings window of the mainline viewer.</summary>
Friend NotInheritable Class SettingsWindow
    Private Sub New()
    End Sub

    Friend Const Id As String = "settings"

    Friend Shared Function Spec(ctx As ViewerPageContext) As WindowSpec
        Return New WindowSpec(Id, Function() Localization.T("Настройки"), Function() Tree(ctx)) With {
            .Kind = WindowKind.Shell,
            .Modal = False,                          ' R20-1, taken by recommendation (G9)
            .DefaultWidth = 980, .DefaultHeight = 640,
            .MinWidth = 780, .MinHeight = 400,
            .PlacementKey = "SettingsWindow",        ' SettingsWindowX, Y, Width, Height, Dpi (R20-3)
            .ContextKey = "ModernSettingsContext",   ' src/SettingsUiContext.vb, schema 2
            .HelpSurface = "settings",
            .Searchable = True,
            .FirstPage = "general",
            .Aliases = Aliases,
            .StatusLine = Function() New StatusLine()}   ' an empty line: the place IPageSession.Notify writes to (section 6 R-9)
    End Function

    ''' <summary>Structure 1.6. Key and value are "page" or "page/group"; the shell splits on "/" (section 6 R-10).</summary>
    Friend Shared ReadOnly Property Aliases As IReadOnlyDictionary(Of String, String) =
        New Dictionary(Of String, String)(StringComparer.Ordinal) From {
            {"resources/devices", "devices"},
            {"resources/external-control", "devices/name"},
            {"resources/server", "resources/sharing"},
            {"documents/pdf", "documents-pdf"},
            {"documents/epub", "documents-epub"},
            {"documents/converter", "documents-converter"},
            {"documents/text.basic", "documents-text/text.basic"},
            {"documents/text.appearance", "documents-text/text.appearance"},
            {"documents/text.encoding", "documents-text/text.encoding"},
            {"documents/text.safety", "documents-text/text.safety"},
            {"documents/html.basic", "documents-html/html.basic"},
            {"documents/html.appearance", "documents-html/html.appearance"},
            {"documents/html.navigation", "documents-html/html.navigation"},
            {"documents/html.storage", "documents-html/html.storage"},
            {"documents/html.online", "documents-html/html.navigation"},
            {"files/content", "file-types"},
            {"files/history", "history/history"},
            {"files/advanced", "file-types/associations"},
            {"files/archives", "files/secure"},
            {"images/gestures", "gestures/gestures"},
            {"general/interface_scale", "general/basic"},
            {"general/reduce_motion", "general/basic"},
            {"images/advanced", "images/basic"},
            {"video/tracks", "video/basic"},
            {"translation/overlay", "translation/basic"},
            {"storage/ocr", "storage/basic"}}

    ''' <summary>Structure 1.2. A page slice adds its node at its line, in the same commit as its page file; a section
    ''' whose nodes are all absent is not drawn. 20-B1 lands before any page, so no node is listed yet.</summary>
    Private Shared Function Tree(ctx As ViewerPageContext) As NavTree
        Return New NavTree With {.Sections = New NavSection() {
            Section("main", "", GeneralPage.Node(ctx)),                 ' 20-C1
            Section("viewing", Localization.T("Просмотр"), RecipientsPage.Node(ctx), ImagesPage.Node(ctx), VideoPage.Node(ctx), AudioPage.Node(ctx)),   ' 20-C2, 20-C3, 20-D1
            Section("sec-documents", Localization.T("Документы"), DocumentsPage.Node(ctx), DocumentsPdfPage.Node(ctx), DocumentsEpubPage.Node(ctx), DocumentsTextPage.Node(ctx), DocumentsHtmlPage.Node(ctx), DocumentsConverterPage.Node(ctx)),   ' 21-C1
            Section("files-folders", Localization.T("Файлы и папки"), FilesPage.Node(ctx), FileTypesPage.Node(ctx), ExplorerMenuPage.Node(ctx), HistoryPage.Node(ctx), FileManagerPage.Node(ctx)),   ' 20-D2, 21-E, FMSWIN-0518, 21-F
            Section("network-devices", Localization.T("Сеть и устройства"), ResourcesPage.Node(ctx), DevicesPage.Node(ctx)),   ' 21-G1, 20-E1; external-control is a standalone window (FMSWIN-0778)
            Section("image-text", Localization.T("Текст на изображениях"), OcrPage.Node(ctx), TranslationPage.Node(ctx)),   ' 20-F1
            Section("program", Localization.TC("settings.nav", "Программа"), HotkeysPage.Node(ctx), GesturesPage.Node(ctx), StoragePage.Node(ctx), CompanionProgramsPage.Node(ctx), AboutPage.Node(ctx))}}   ' 21-D1, 21-D2, 20-F2, FMSWIN-0521
    End Function
    ' Places of the nodes (a page slice adds its XxxPage.Node(ctx) argument to the Section call of its line):
    '   main: general (20-C1)
    '   viewing: recipients (20-C2), images (20-C3), video + audio (20-D1)
    '   sec-documents: documents, documents-pdf, documents-epub, documents-text, documents-html, documents-converter (21-C1)
    '   files-folders: files (20-D2), file-types (21-E), explorer-menu (FMSWIN-0518), history (21-F), file-manager (20-D2)
    '   network-devices: resources (21-G1), devices (20-E1), external-control (20-E2)
    '   image-text: ocr + translation (20-F1)
    '   program: hotkeys (21-D1), gestures (21-D2), storage + about (20-F2), companion-programs (FMSWIN-0521)

    Private Shared Function Section(id As String, caption As String, ParamArray nodes As NavEntry()) As NavSection
        Return New NavSection(id, caption) With {.Entries = nodes}
    End Function
End Class
#End If
