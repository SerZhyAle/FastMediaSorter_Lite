Option Strict On

Imports System.Linq
Imports System.Threading.Tasks
Imports fmsl
Imports Xunit

' FMSWIN-0393 21-A2: the document commands and the choice lists that left Table_Form.Documents.vb. The two classes name
' HtmlRuntimeService and DocumentSpeech, which tests/Lite.Tests does not link, so the facts live here.
<Trait("Kind", "UiKit")>
Public NotInheritable Class DocumentSettingsLogicTests

    <Fact>
    Public Sub ColumnWidths_keeps_a_stored_width_that_is_no_stop_in_order()
        Dim items = DocumentChoiceLists.ColumnWidths("55")
        Dim ids = items.Select(Function(item) item.Id).ToArray()

        Assert.Contains("55", ids)
        Assert.Equal("0", ids(0))
        Assert.Equal(Array.IndexOf(ids, "50") + 1, Array.IndexOf(ids, "55"))
        Assert.Equal(DocumentChoiceLists.ColumnWidthStops.Length + 1, ids.Length)
        ' A stop is not added twice, and a value that is no number adds nothing.
        Assert.Equal(DocumentChoiceLists.ColumnWidthStops.Length, DocumentChoiceLists.ColumnWidths("80").Length)
        Assert.Equal(DocumentChoiceLists.ColumnWidthStops.Length, DocumentChoiceLists.ColumnWidths("abc").Length)
    End Sub

    <Fact>
    Public Sub Voices_begins_with_the_system_voice_and_keeps_the_stored_name()
        Dim items = DocumentChoiceLists.Voices("Imported Voice", {"Anna", "Boris"})

        Assert.Equal("", items(0).Id)
        Assert.Equal({"", "Anna", "Boris", "Imported Voice"}, items.Select(Function(item) item.Id).ToArray())
        Assert.Equal(3, DocumentChoiceLists.Voices("Anna", {"Anna", "Boris"}).Length)
        Assert.Equal("", DocumentChoiceLists.Voices("", {"Anna"})(0).Id)
    End Sub

    <Fact>
    Public Async Function ResetPdf_keeps_the_full_reader_switch() As Task
        Dim p As New ModernViewerPreferences()
        p.FullPdfReader = True
        p.FullEpubReader = True
        p.PdfZoom = "manual"
        p.PdfRenderCacheMb = 200
        p.EpubLayout = "paginated"

        Dim result = Await DocumentSettingsCommands.ResetPdfAsync(p)
        Dim defaults As New ModernViewerPreferences()

        Assert.True(p.FullPdfReader)
        Assert.True(p.FullEpubReader)
        Assert.Equal(defaults.PdfZoom, p.PdfZoom)
        Assert.Equal(defaults.PdfRenderCacheMb, p.PdfRenderCacheMb)
        Assert.Equal("paginated", p.EpubLayout)
        Assert.NotNull(result)
        Assert.Equal(CommandResult.ToneOk, result.Tone)
    End Function

    <Fact>
    Public Async Function ClearReadingHistory_leaves_the_bookmarks() As Task
        Dim p As New ModernViewerPreferences()
        Dim identity As New DocumentIdentity With {.Path = "C:\docs\a.pdf", .LastWriteUtcTicks = 1, .Length = 10}
        p.AddDocumentBookmark(identity, New DocumentReadingPosition With {.PageNumber = 3}, "three")
        p.DocumentPageHistory = "[{""Path"":""C:\\docs\\a.pdf"",""PageNumber"":3}]"
        Assert.Single(p.ReadDocumentBookmarks())

        Dim result = Await DocumentSettingsCommands.ClearReadingHistoryAsync(p)

        Assert.Equal("[]", p.DocumentPageHistory)
        Assert.Single(p.ReadDocumentBookmarks())
        Assert.Equal("three", p.ReadDocumentBookmarks()(0).Label)
        Assert.Equal(CommandResult.ToneOk, result.Tone)
    End Function

End Class
