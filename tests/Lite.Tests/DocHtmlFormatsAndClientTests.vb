#If Not NETFRAMEWORK Then
Option Strict On

Imports System
Imports System.IO
Imports System.Linq
Imports Xunit

''' <summary>
''' Unit tests for FMSWIN-0765: unified OCR-INVOCATION 1.2 item A format catalog, one-step viewer setup,
''' APP-COMMANDS manifest/doctor/input-check/output-status/convert-result parsing, plain-words blocker messages,
''' and direct output-directory verification.
''' </summary>
Public NotInheritable Class DocHtmlFormatsAndClientTests

    <Fact>
    Public Sub FormatCatalog_MatchesContractItemA_AndKeepsComicsOutOfPlaceholderMainAction()
        Dim expectedConvertible As String() = {
            ".epub", ".pdf", ".txt", ".md", ".fb2", ".rtf", ".html", ".htm", ".mobi", ".azw3",
            ".cbz", ".cbr", ".cb7", ".cbt"
        }
        Assert.Equal(
            expectedConvertible.OrderBy(Function(s) s, StringComparer.OrdinalIgnoreCase).ToArray(),
            DocHtmlFormats.ConvertibleDocumentExtensions.OrderBy(Function(s) s, StringComparer.OrdinalIgnoreCase).ToArray())
        Assert.Equal(
            DocHtmlFormats.ConvertibleDocumentExtensions.OrderBy(Function(s) s, StringComparer.OrdinalIgnoreCase).ToArray(),
            ExplorerContextMenuCatalog.ConvertibleDocumentExtensions.OrderBy(Function(s) s, StringComparer.OrdinalIgnoreCase).ToArray())

        For Each ext As String In {".epub", ".fb2", ".mobi", ".azw3", ".rtf"}
            Assert.True(DocHtmlFormats.IsPlaceholderMainActionExtension(ext))
        Next
        For Each comic As String In {".cbz", ".cbr", ".cb7", ".cbt"}
            Assert.True(DocHtmlFormats.IsComicArchiveExtension(comic))
            Assert.False(DocHtmlFormats.IsPlaceholderMainActionExtension(comic))
        Next
        For Each unsupported As String In {".doc", ".docx", ".odt"}
            Assert.False(DocHtmlFormats.IsConvertibleDocumentExtension(unsupported))
        Next
    End Sub

    <Fact>
    Public Sub ViewerSetup_AcceptAndDeclineTransitions_WorkAsSpecified()
        Dim prefs As New ModernViewerPreferences()
        Assert.Equal(DocHtmlViewerSetup.ChoiceAsk, prefs.DocumentConvertShowHereChoice)
        Assert.False(prefs.DocumentConverterEnabled)
        Assert.False(prefs.HtmlViewerEnabled)
        Assert.Equal("browser", prefs.DocumentResultDestination)

        Assert.True(DocHtmlViewerSetup.ShouldOfferShowHere(prefs, converterAvailable:=True))
        Assert.False(DocHtmlViewerSetup.ShouldOfferShowHere(prefs, converterAvailable:=False))
        Assert.True(DocHtmlViewerSetup.PlaceholderShowsConvertHere(".azw3", prefs, converterAvailable:=True))
        Assert.False(DocHtmlViewerSetup.PlaceholderShowsConvertHere(".cbz", prefs, converterAvailable:=True))

        Dim declinedPrefs As New ModernViewerPreferences()
        DocHtmlViewerSetup.DeclineShowHere(declinedPrefs)
        Assert.Equal(DocHtmlViewerSetup.ChoiceDeclined, declinedPrefs.DocumentConvertShowHereChoice)
        Assert.False(declinedPrefs.DocumentConverterEnabled)
        Assert.False(declinedPrefs.HtmlViewerEnabled)
        Assert.Equal("browser", declinedPrefs.DocumentResultDestination)
        Assert.False(DocHtmlViewerSetup.ShouldOfferShowHere(declinedPrefs, converterAvailable:=True))

        DocHtmlViewerSetup.AcceptShowHere(prefs)
        Assert.Equal(DocHtmlViewerSetup.ChoiceAccepted, prefs.DocumentConvertShowHereChoice)
        Assert.True(prefs.DocumentConverterEnabled)
        Assert.True(prefs.HtmlViewerEnabled)
        Assert.Equal("viewer", prefs.DocumentResultDestination)
        Assert.True(DocHtmlViewerSetup.IsConfiguredForViewer(prefs))
        Assert.False(DocHtmlViewerSetup.ShouldOfferShowHere(prefs, converterAvailable:=True))
    End Sub

    <Fact>
    Public Sub ParseCommandsManifest_RecognizesNewVerbs_AndFallsBackSafelyOnLegacyOutput()
        Dim json As String = "{""commands"":[{""name"":""doctor""},{""name"":""input check""},{""name"":""output status""},{""name"":""convert""},{""name"":""ocr langs""},{""name"":""open""}]}"
        Dim caps = DocHtmlConverterClient.ParseCommandsManifest(json, "C:\Tools\doc-html-translate.exe", "doc-html-translate 26.1212.0221")
        Assert.True(caps.HasDoctor)
        Assert.True(caps.HasInputCheck)
        Assert.True(caps.HasOutputStatus)
        Assert.True(caps.HasConvert)
        Assert.True(caps.HasOcrLangs)
        Assert.True(caps.HasUiOpen)

        Dim legacy = DocHtmlConverterClient.ParseCommandsManifest("not json", "C:\Tools\doc-html-translate.exe", "doc-html-translate 26.1112.0100")
        Assert.False(legacy.HasDoctor)
        Assert.False(legacy.HasInputCheck)
        Assert.False(legacy.HasOutputStatus)
        Assert.False(legacy.HasConvert)
        Assert.False(legacy.HasOcrLangs)
        Assert.False(legacy.HasUiOpen)
    End Sub

    <Fact>
    Public Sub ParseDoctor_ReadsToolsFormatsAndLanguages()
        Dim json As String = "{""version"":""26.1212.0221"",""packaged"":false,""tools"":{""calibre"":{""found"":false,""version"":""""},""sevenzip"":{""found"":true,""version"":""26.06""}},""formats"":[{""ext"":"".azw3"",""tool"":""calibre"",""ready"":false},{""ext"":"".epub"",""tool"":"""",""ready"":true}],""ocrLangs"":[""eng"",""rus""],""googleKeyPresent"":true}"
        Dim report = DocHtmlConverterClient.ParseDoctor(json)
        Assert.NotNull(report)
        Assert.Equal("26.1212.0221", report.Version)
        Assert.True(report.GoogleKeyPresent)
        Assert.False(report.Tools("calibre").Found)
        Assert.True(report.Tools("sevenzip").Found)
        Assert.Equal("26.06", report.Tools("sevenzip").Version)
        Assert.False(report.Formats(".azw3").Ready)
        Assert.Equal("calibre", report.Formats(".azw3").Tool)
        Assert.True(report.Formats(".epub").Ready)
        Assert.Equal(New String() {"eng", "rus"}, report.OcrLangs.ToArray())
        Assert.Null(DocHtmlConverterClient.ParseDoctor("not json"))
    End Sub

    <Fact>
    Public Sub ParseInputCheck_AndDescribeBlockingIssues_NamesMissingExternalPrograms()
        Dim calibreJson As String = "{""state"":""action"",""issues"":[{""code"":""calibre"",""level"":""action"",""detail"":""""}]}"
        Dim calibreCheck = DocHtmlConverterClient.ParseInputCheck(calibreJson)
        Assert.NotNull(calibreCheck)
        Assert.True(calibreCheck.IsBlocking)
        Dim calibreMessage = DocHtmlConverterClient.DescribeBlockingIssues(calibreCheck, "book.mobi")
        Assert.Contains("Calibre", calibreMessage)
        Assert.Contains("book.mobi", calibreMessage)

        Dim sevenZipJson As String = "{""state"":""action"",""issues"":[{""code"":""sevenzip"",""level"":""action"",""detail"":""""}]}"
        Dim sevenZipCheck = DocHtmlConverterClient.ParseInputCheck(sevenZipJson)
        Assert.True(sevenZipCheck.IsBlocking)
        Dim sevenZipMessage = DocHtmlConverterClient.DescribeBlockingIssues(sevenZipCheck, "issue.cbr")
        Assert.Contains("7-Zip", sevenZipMessage)
        Assert.Contains("issue.cbr", sevenZipMessage)

        Dim optionalCheck = DocHtmlConverterClient.ParseInputCheck("{""state"":""optional"",""issues"":[{""code"":""ocrData"",""level"":""optional"",""detail"":""rus""}]}")
        Assert.NotNull(optionalCheck)
        Assert.False(optionalCheck.IsBlocking)
        Assert.Equal("", DocHtmlConverterClient.DescribeBlockingIssues(optionalCheck, "scan.pdf"))
        Assert.Null(DocHtmlConverterClient.ParseInputCheck("{}"))
    End Sub

    <Fact>
    Public Sub ParseOutputStatus_AndConvertResult_MapReusedAndSafetyPrecedence()
        Dim status = DocHtmlConverterClient.ParseOutputStatus("{""exists"":true,""complete"":true,""stale"":false,""outputDir"":""C:\\cache\\book"",""entryFile"":""C:\\cache\\book\\index.html"",""pageFile"":""C:\\cache\\book\\OEBPS\\index.html"",""translation"":""none"",""toolVersion"":""26.1212.0221""}")
        Assert.NotNull(status)
        Assert.True(status.IsReusable)
        Assert.Equal("C:\cache\book\OEBPS\index.html", status.PageFile)

        Dim stale = DocHtmlConverterClient.ParseOutputStatus("{""exists"":true,""complete"":true,""stale"":true,""reason"":""source-changed"",""outputDir"":""C:\\cache\\book""}")
        Assert.NotNull(stale)
        Assert.False(stale.IsReusable)

        Dim convertRes = DocHtmlConverterClient.ParseConvertResult("{""outcome"":""reused"",""outputDir"":""C:\\cache\\book"",""entryFile"":""C:\\cache\\book\\index.html"",""translation"":""none"",""exitCode"":0}")
        Assert.NotNull(convertRes)

        Dim verifiedOk As New DocHtmlResult With {.State = DocHtmlResultState.Completed, .EntryPath = "C:\cache\book\index.html"}
        Assert.Equal(DocHtmlJobOutcome.Converted, DocHtmlConverterClient.MapConvertResultOutcome(convertRes, verifiedOk, 0, False, False))

        Dim verifiedUnsafe As New DocHtmlResult With {.State = DocHtmlResultState.Unsafe}
        Assert.Equal(DocHtmlJobOutcome.Unsafe, DocHtmlConverterClient.MapConvertResultOutcome(convertRes, verifiedUnsafe, 0, False, False))
    End Sub

    <Fact>
    Public Sub ArgumentBuilders_BuildExpectedVerbs_AndFallBackForUiOpen()
        Dim input As String = "C:\Books\book.azw3"
        Dim root As String = "C:\Cache\job1"
        Dim resultPath As String = "C:\Cache\job1\.fms-convert-result.json"

        Dim convertArgs = DocHtmlJobArguments.BuildConvertVerb(input, root, DocHtmlJobArguments.ModeConvert, False, resultPath, noOpen:=True)
        Assert.Equal(New String() {"convert", "--folder", root, "--notranslate", "--noopen", "--result", resultPath, input}, convertArgs.ToArray())

        Dim checkArgs = DocHtmlConverterClient.BuildInputCheckArguments(input, DocHtmlJobArguments.ModeLocal, New DocHtmlJobOptions With {.LocalModel = "llama3.1:8b", .OcrForce = True})
        Assert.Equal(New String() {"input", "check", "--in", input, "--ollama", "--ollama-model", "llama3.1:8b", "--ocr", "--json"}, checkArgs.ToArray())

        Dim statusArgs = DocHtmlConverterClient.BuildOutputStatusArguments(input, root, DocHtmlJobArguments.ModeLocal, New DocHtmlJobOptions With {.TargetLanguage = "uk"})
        Assert.Equal(New String() {"output", "status", "--in", input, "--folder", root, "--ollama", "--dst", "uk", "--json"}, statusArgs.ToArray())

        Assert.Equal(New String() {"open", "--in", input}, DocHtmlJobArguments.BuildUiOpenArguments(input, supportsOpenVerb:=True).ToArray())
        Assert.Empty(DocHtmlJobArguments.BuildUiOpenArguments(input, supportsOpenVerb:=False))
        Assert.Empty(DocHtmlJobArguments.BuildUiOpenArguments("relative.azw3", supportsOpenVerb:=True))
    End Sub

    <Fact>
    Public Sub ReadOutputDirectory_VerifiesSingleDirectoryWithRedirectStub()
        Dim tempRoot As String = Path.Combine(Path.GetTempPath(), "fms-0765-" & Guid.NewGuid().ToString("N").Substring(0, 8))
        Try
            Dim source As String = "C:\Books\sample.epub"
            Dim outDir As String = Path.Combine(tempRoot, "sample")
            Dim oebpsDir As String = Path.Combine(outDir, "OEBPS")
            Directory.CreateDirectory(oebpsDir)
            File.WriteAllText(Path.Combine(oebpsDir, "chapter.html"), "<html><body><p>Hello</p></body></html>")
            File.WriteAllText(Path.Combine(outDir, "index.html"), "<script>location.replace(""OEBPS/chapter.html"");</script>")
            File.WriteAllText(Path.Combine(outDir, DocHtmlResultReader.RecordFileName),
                "{""schemaVersion"":1,""tool"":""doc-html-translate"",""source"":""C:\\Books\\sample.epub"",""complete"":{""toolVersion"":""26.1212.0221"",""translation"":""none"",""options"":{""engine"":""none""}}}")

            Dim result = DocHtmlResultReader.ReadOutputDirectory(outDir, source)
            Assert.Equal(DocHtmlResultState.Completed, result.State)
            Assert.Equal(Path.GetFullPath(Path.Combine(outDir, "index.html")), result.EntryPath)
            Assert.Equal(Path.GetFullPath(Path.Combine(oebpsDir, "chapter.html")), result.PagePath)
        Finally
            If Directory.Exists(tempRoot) Then Directory.Delete(tempRoot, True)
        End Try
    End Sub

End Class
#End If
