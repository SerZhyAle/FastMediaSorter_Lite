#If Not NETFRAMEWORK Then
Option Strict On
Imports System.Globalization
Imports Sza.UiKit.Model

''' <summary>Page `documents-pdf` (structure/v-settings-b.md section 2, slice 21-C1).</summary>
Friend NotInheritable Class DocumentsPdfPage
    Private Sub New()
    End Sub

    ''' <summary>Stand-in for content.pdf (ICON_MAP section 9 M3, not yet vendored in assets/glyphs).</summary>
    Private Const PageGlyph As String = "content.document"

    Friend Shared Function Node(ctx As ViewerPageContext) As PageNode
        Return New PageNode("documents-pdf", "PDF", PageGlyph) With {
            .IdentityInk = "settingsNavDocuments",
            .Purpose = Localization.T("Как открывается и выглядит PDF в полном чтении: режим страницы, масштаб, панели, поиск, качество и память."),
            .HelpId = "settings.documents-pdf",
            .Content = Function() Build(ctx)}
    End Function

    Private Shared Function Build(ctx As ViewerPageContext) As SettingsPage
        Dim isSpread As Func(Of Boolean) = Function() String.Equals(ctx.Preferences.Invoke().PdfLayout, "spread", StringComparison.Ordinal)
        Dim spreadReason As Func(Of String) = Function() Localization.T("Действует в режиме «Разворот».")
        Dim isManualZoom As Func(Of Boolean) = Function() String.Equals(ctx.Preferences.Invoke().PdfZoom, "manual", StringComparison.Ordinal)
        Dim manualZoomReason As Func(Of String) = Function() Localization.T("Действует при масштабе «Вручную».")

        Dim fullPdf = PageRows.Bool(ctx, "doc_FullPdfReader", Localization.T("Полное чтение PDF"),
            Localization.T("Читает PDF в окне просмотрщика: страницы, оглавление, поиск, закладки. Пока параметр выключен, показывается предварительный просмотр страницы; закладки сохраняются. Для чтения нужен компонент отрисовки PDF."),
            Function(p) p.FullPdfReader, Sub(p, v) p.FullPdfReader = v)
        fullPdf.DefaultValue = Function() False

        Dim layout = PageRows.Choice(ctx, "doc_PdfLayout", Localization.T("Режим просмотра"), Nothing,
            Function() PageRows.Items(
                "single", Localization.T("Одна страница"),
                "continuous", Localization.T("Непрерывно"),
                "spread", Localization.T("Разворот")),
            Function(p) p.PdfLayout, Sub(p, v) p.PdfLayout = v)
        layout.DefaultValue = Function() "single"

        Dim firstAlone = PageRows.Bool(ctx, "doc_PdfFirstPageAlone", Localization.T("Первая страница отдельно"),
            Localization.T("В развороте первая страница стоит одна, как обложка."),
            Function(p) p.PdfFirstPageAlone, Sub(p, v) p.PdfFirstPageAlone = v)
        firstAlone.DefaultValue = Function() True
        firstAlone.EnabledWhen = isSpread
        firstAlone.DisabledReason = spreadReason

        Dim spreadDir = PageRows.Choice(ctx, "doc_PdfSpreadDirection", Localization.T("Направление чтения"), Nothing,
            Function() PageRows.Items(
                "document", Localization.T("Как в документе"),
                "ltr", Localization.T("Слева направо"),
                "rtl", Localization.T("Справа налево")),
            Function(p) p.PdfSpreadDirection, Sub(p, v) p.PdfSpreadDirection = v)
        spreadDir.DefaultValue = Function() "document"
        spreadDir.EnabledWhen = isSpread
        spreadDir.DisabledReason = spreadReason

        Dim zoom = PageRows.Choice(ctx, "doc_PdfZoom", Localization.T("Масштаб"), Nothing,
            Function() PageRows.Items(
                "fitPage", Localization.T("Вписать"),
                "fitWidth", Localization.T("По ширине"),
                "actual", "100 %",
                "manual", Localization.T("Вручную")),
            Function(p) p.PdfZoom, Sub(p, v) p.PdfZoom = v)
        zoom.DefaultValue = Function() "fitPage"

        Dim zoomPercent = PageRows.Number(ctx, "doc_PdfZoomPercent", Localization.T("Масштаб, %"), Nothing,
            25, 800, 100, Nothing,
            Function(p) p.PdfZoomPercent, Sub(p, v) p.PdfZoomPercent = v)
        zoomPercent.EnabledWhen = isManualZoom
        zoomPercent.DisabledReason = manualZoomReason

        Dim colorMode = PageRows.Choice(ctx, "doc_PdfColorMode", Localization.T("Цвет страницы"), Nothing,
            Function() PageRows.Items(
                "original", Localization.T("Оригинал"),
                "night", Localization.T("Ночь"),
                "sepia", Localization.T("Сепия")),
            Function(p) p.PdfColorMode, Sub(p, v) p.PdfColorMode = v)
        colorMode.DefaultValue = Function() "original"

        Dim reading As New SettingGroup("pdf.reading", Localization.T("Чтение")) With {
            .InitiallyOpen = True,
            .Rows = New SettingBase() {fullPdf, layout, firstAlone, spreadDir, zoom, zoomPercent, colorMode}}

        Dim thumbPanel = PageRows.Bool(ctx, "doc_PdfThumbnailPanel", Localization.T("Миниатюры страниц"), Nothing,
            Function(p) p.PdfThumbnailPanel, Sub(p, v) p.PdfThumbnailPanel = v)
        thumbPanel.DefaultValue = Function() False

        Dim outlinePanel = PageRows.Bool(ctx, "doc_PdfOutlinePanel", Localization.T("Оглавление"), Nothing,
            Function(p) p.PdfOutlinePanel, Sub(p, v) p.PdfOutlinePanel = v)
        outlinePanel.DefaultValue = Function() False

        Dim panelWidth = PageRows.Number(ctx, "doc_PdfPanelWidth", Localization.T("Ширина панели"), Nothing,
            120, 640, 240, Localization.T("пикс."),
            Function(p) p.PdfPanelWidth, Sub(p, v) p.PdfPanelWidth = v)

        Dim searchScope = PageRows.Choice(ctx, "doc_PdfSearchScope", Localization.T("Область поиска"), Nothing,
            Function() PageRows.Items(
                "whole", Localization.T("Весь документ"),
                "page", Localization.T("Текущая страница")),
            Function(p) p.PdfSearchScope, Sub(p, v) p.PdfSearchScope = v)
        searchScope.DefaultValue = Function() "whole"

        Dim searchCase = PageRows.Bool(ctx, "doc_PdfSearchCase", Localization.T("Учитывать регистр"), Nothing,
            Function(p) p.PdfSearchCase, Sub(p, v) p.PdfSearchCase = v)
        searchCase.DefaultValue = Function() False

        Dim panels As New SettingGroup("pdf.panels", Localization.T("Панели и поиск")) With {
            .InitiallyOpen = True,
            .Rows = New SettingBase() {thumbPanel, outlinePanel, panelWidth, searchScope, searchCase}}

        Dim renderQuality = PageRows.Choice(ctx, "doc_PdfRenderQuality", Localization.T("Качество отображения"), Nothing,
            Function() PageRows.Items(
                "automatic", Localization.T("Автоматически"),
                "fast", Localization.T("Быстро"),
                "high", Localization.T("Высокое")),
            Function(p) p.PdfRenderQuality, Sub(p, v) p.PdfRenderQuality = v)
        renderQuality.DefaultValue = Function() "automatic"

        Dim renderCache = PageRows.Number(ctx, "doc_PdfRenderCacheMb", Localization.T("Кэш страниц в памяти"),
            Localization.T("Не больше двух пятых общего кэша документов."),
            32, 512, 128, Localization.T("МБ"),
            Function(p) p.PdfRenderCacheMb, Sub(p, v) p.PdfRenderCacheMb = v)

        Dim prefetch = PageRows.Number(ctx, "doc_PdfPrefetchPages", Localization.T("Страниц для предзагрузки"),
            Localization.T("Сколько страниц впереди рисуется заранее. 0 - только текущая."),
            0, 3, 1, Nothing,
            Function(p) p.PdfPrefetchPages, Sub(p, v) p.PdfPrefetchPages = v)

        Dim resetPdf As New ActionSetting("doc_reset_pdf", Localization.T("Сбросить оформление")) With {
            .Description = Localization.T("Возвращает все значения этой страницы, кроме полного чтения, к исходным. Закладки и позиции чтения остаются."),
            .Commands = New KitCommand() {
                PageRows.Run("doc-reset-pdf", Localization.T("Сбросить"),
                             Function() DocumentSettingsCommands.ResetPdfAsync(ctx.Preferences.Invoke()),
                             AddressOf AskSpecs.ResetPdfSettings, apply:=ctx, refresh:=True)}}

        Dim quality As New SettingGroup("pdf.quality", Localization.T("Качество и память")) With {
            .InitiallyOpen = False,
            .Summary = Function() QualitySummary(ctx.Preferences.Invoke()),
            .Rows = New SettingBase() {renderQuality, renderCache, prefetch, resetPdf}}

        Return New SettingsPage With {.Groups = New SettingGroup() {reading, panels, quality}}
    End Function

    Private Shared Function QualitySummary(p As ModernViewerPreferences) As String
        Dim qualityLabel As String
        Select Case p.PdfRenderQuality
            Case "fast" : qualityLabel = Localization.T("Быстро")
            Case "high" : qualityLabel = Localization.T("Высокое")
            Case Else : qualityLabel = Localization.T("Автоматически")
        End Select
        Return String.Join(" · ",
            qualityLabel,
            Localization.TF("{0} МБ", p.PdfRenderCacheMb),
            p.PdfPrefetchPages.ToString(CultureInfo.InvariantCulture))
    End Function
End Class
#End If
