#If Not NETFRAMEWORK Then
Option Strict On
Imports System.Globalization
Imports System.Linq
Imports Sza.UiKit.Model

''' <summary>Page `documents-epub` (structure/v-settings-b.md section 3, slice 21-C2).</summary>
Friend NotInheritable Class DocumentsEpubPage
    Private Sub New()
    End Sub

    ''' <summary>Stand-in for content.book (ICON_MAP section 6 row 8, not yet vendored in assets/glyphs).</summary>
    Private Const PageGlyph As String = "content.document"

    ''' <summary>Optional test seam; when Nothing the page asks <see cref="ISettingsViewerHost.EpubReaderHostAvailable"/>.</summary>
    Friend Shared HostAvailable As Func(Of Boolean)

    Friend Shared Function Node(ctx As ViewerPageContext) As PageNode
        Return New PageNode("documents-epub", "EPUB", PageGlyph) With {
            .IdentityInk = "settingsNavDocuments",
            .Purpose = Localization.T("Как открывается и выглядит книга EPUB в полном чтении: режим страницы, тема, шрифт, поля и стили книги."),
            .HelpId = "settings.documents-epub",
            .Content = Function() Build(ctx)}
    End Function

    Private Shared Function Build(ctx As ViewerPageContext) As SettingsPage
        Dim full = PageRows.Bool(ctx, "doc_FullEpubReader", Localization.T("Полное чтение EPUB"),
            Localization.T("Читает EPUB в окне просмотрщика: главы, оглавление, поиск, закладки. Пока параметр выключен, показываются обложка, название и автор."),
            Function(p) p.FullEpubReader, Sub(p, v) p.FullEpubReader = v)
        full.DefaultValue = Function() False
        full.Availability = Function()
                                Dim available As Boolean = If(HostAvailable IsNot Nothing, HostAvailable.Invoke(), ctx.Host.EpubReaderHostAvailable())
                                Return If(available, Availability.Ready, Availability.Restricted(Localization.T("Чтение EPUB недоступно")))
                            End Function

        Dim layout = PageRows.Choice(ctx, "doc_EpubLayout", Localization.T("Режим просмотра"), Nothing,
            Function() PageRows.Items(
                "continuous", Localization.T("Непрерывно"),
                "paginated", Localization.T("По страницам")),
            Function(p) p.EpubLayout, Sub(p, v) p.EpubLayout = v)
        layout.DefaultValue = Function() "continuous"

        Dim theme = PageRows.Choice(ctx, "doc_EpubTheme", Localization.T("Тема документа"), Nothing,
            Function() PageRows.Items(
                "system", Localization.T("Как в системе"),
                "light", Localization.T("Светлая"),
                "dark", Localization.T("Тёмная"),
                "sepia", Localization.T("Сепия"),
                "black", Localization.T("Чёрная")),
            Function(p) p.EpubTheme, Sub(p, v) p.EpubTheme = v)
        theme.DefaultValue = Function() "system"

        Dim tocDepth = PageRows.Number(ctx, "doc_EpubTocDepth", Localization.T("Глубина оглавления"),
            Localization.T("Вложенные главы глубже этого уровня в оглавлении не показываются."),
            1, 32, 32, Nothing,
            Function(p) p.EpubTocDepth, Sub(p, v) p.EpubTocDepth = v)

        Dim searchScope = PageRows.Choice(ctx, "doc_EpubSearchScope", Localization.T("Область поиска"), Nothing,
            Function() PageRows.Items(
                "whole", Localization.T("Весь документ"),
                "chapter", Localization.T("Текущая глава")),
            Function(p) p.EpubSearchScope, Sub(p, v) p.EpubSearchScope = v)
        searchScope.DefaultValue = Function() "whole"

        Dim reading As New SettingGroup("epub.reading", Localization.T("Чтение")) With {
            .InitiallyOpen = True,
            .Rows = New SettingBase() {full, layout, theme, tocDepth, searchScope}}

        Dim font As New TextSetting("doc_EpubFontFamily", Localization.T("Шрифт")) With {
            .Description = Localization.T("Название установленного шрифта. Значение book оставляет шрифт книги."),
            .MaxLength = 128,
            .DefaultValue = Function() "book",
            .Read = Function() ctx.Preferences.Invoke().EpubFontFamily,
            .Write = Sub(v) PageRows.Store(ctx, Sub(p) p.EpubFontFamily = v)}

        Dim fontSize = PageRows.Number(ctx, "doc_EpubFontSize", Localization.T("Размер текста"), Nothing,
            10, 48, 18, Nothing,
            Function(p) p.EpubFontSize, Sub(p, v) p.EpubFontSize = v)

        Dim lineHeight As New DecimalSetting("doc_EpubLineHeight", Localization.T("Межстрочный интервал")) With {
            .Minimum = 1D, .Maximum = 3D, .Increment = 0.1D, .Decimals = 1, .DefaultValue = Function() 1.6D,
            .Read = Function() CDec(ctx.Preferences.Invoke().EpubLineHeight),
            .Write = Sub(v) PageRows.Store(ctx, Sub(p) p.EpubLineHeight = CDbl(v))}

        Dim paragraph As New DecimalSetting("doc_EpubParagraphSpacing", Localization.T("Интервал между абзацами")) With {
            .Minimum = 0D, .Maximum = 2D, .Increment = 0.1D, .Decimals = 1, .DefaultValue = Function() 0.5D,
            .Read = Function() CDec(ctx.Preferences.Invoke().EpubParagraphSpacing),
            .Write = Sub(v) PageRows.Store(ctx, Sub(p) p.EpubParagraphSpacing = CDbl(v))}

        Dim hMargin = PageRows.Number(ctx, "doc_EpubHorizontalMargin", Localization.T("Поля по горизонтали"), Nothing,
            0, 96, 16, Nothing,
            Function(p) p.EpubHorizontalMargin, Sub(p, v) p.EpubHorizontalMargin = v)

        Dim colWidth = PageRows.Choice(ctx, "doc_EpubColumnWidth", Localization.T("Ширина текста"), Nothing,
            Function() DocumentChoiceLists.ColumnWidths(ctx.Preferences.Invoke().EpubColumnWidth.ToString(CultureInfo.InvariantCulture)).
                           Select(Function(c) New ChoiceItem(c.Id, c.Text)).ToArray(),
            Function(p) p.EpubColumnWidth.ToString(CultureInfo.InvariantCulture),
            Sub(p, v) p.EpubColumnWidth = Integer.Parse(v, CultureInfo.InvariantCulture))
        colWidth.DefaultValue = Function() "80"

        Dim alignment = PageRows.Choice(ctx, "doc_EpubAlignment", Localization.T("Выравнивание текста"), Nothing,
            Function() PageRows.Items(
                "book", Localization.T("Как в документе"),
                "left", Localization.T("Слева"),
                "justify", Localization.T("По ширине")),
            Function(p) p.EpubAlignment, Sub(p, v) p.EpubAlignment = v)
        alignment.DefaultValue = Function() "book"

        Dim hyphenation = PageRows.Choice(ctx, "doc_EpubHyphenation", Localization.T("Перенос слов"), Nothing,
            Function() PageRows.Items(
                "book", Localization.T("Как в документе"),
                "on", Localization.T("Включено"),
                "off", Localization.T("Выключено")),
            Function(p) p.EpubHyphenation, Sub(p, v) p.EpubHyphenation = v)
        hyphenation.DefaultValue = Function() "book"

        Dim text As New SettingGroup("epub.text", Localization.T("Текст и поля")) With {
            .InitiallyOpen = True,
            .Rows = New SettingBase() {font, fontSize, lineHeight, paragraph, hMargin, colWidth, alignment, hyphenation}}

        Dim bookStyles = PageRows.Bool(ctx, "doc_EpubUseBookStyles", Localization.T("Использовать стили книги"),
            Localization.T("Оформление, заданное самой книгой, применяется вместе с вашими значениями."),
            Function(p) p.EpubUseBookStyles, Sub(p, v) p.EpubUseBookStyles = v)
        bookStyles.DefaultValue = Function() True

        Dim bookFonts = PageRows.Bool(ctx, "doc_EpubUseEmbeddedFonts", Localization.T("Использовать шрифты книги"),
            Localization.T("Шрифты, вложенные в книгу, загружаются при открытии. Выключите, чтобы читать системными шрифтами."),
            Function(p) p.EpubUseEmbeddedFonts, Sub(p, v) p.EpubUseEmbeddedFonts = v)
        bookFonts.DefaultValue = Function() True

        Dim resetEpub As New ActionSetting("doc_reset_epub", Localization.T("Сбросить оформление")) With {
            .Description = Localization.T("Возвращает все значения этой страницы, кроме полного чтения, к исходным. Закладки и позиции чтения остаются."),
            .Commands = New KitCommand() {
                PageRows.Run("doc-reset-epub", Localization.T("Сбросить"),
                             Function() DocumentSettingsCommands.ResetEpubAsync(ctx.Preferences.Invoke()),
                             AddressOf AskSpecs.ResetEpubSettings, apply:=ctx, refresh:=True)}}

        Dim styles As New SettingGroup("epub.styles", Localization.T("Стили книги")) With {
            .InitiallyOpen = False,
            .Summary = Function() String.Join(" · ",
                OnOff(ctx.Preferences.Invoke().EpubUseBookStyles),
                OnOff(ctx.Preferences.Invoke().EpubUseEmbeddedFonts)),
            .Rows = New SettingBase() {bookStyles, bookFonts, resetEpub}}

        Return New SettingsPage With {.Groups = New SettingGroup() {reading, text, styles}}
    End Function

    Private Shared Function OnOff(value As Boolean) As String
        Return If(value, Localization.T("вкл."), Localization.T("выкл."))
    End Function
End Class
#End If
