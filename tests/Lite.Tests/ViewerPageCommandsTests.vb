Option Strict On
Option Explicit On
Option Infer On
Option Compare Binary

Imports System
Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Security.Cryptography
Imports Xunit
Imports fmsl.AppCommands
Imports Sza.AppCommandsKit

''' <summary>
''' FMSWIN-0766 (OCR-INVOCATION 1.3 Part 2 section 4): manifest declaration, strict parsing, availability
''' classification, refusal mapping, folder immutability, and form/client wiring for <c>page status</c> and
''' <c>page open --in &lt;folder&gt;</c>.
''' </summary>
Public Class ViewerPageManifestTests

    Private Shared Function Manifest() As AppCommandManifest
        Return ViewerCommandTable.Build()
    End Function

    <Fact>
    Public Sub PageVerbs_AreDeclaredInManifestWithVersion19AndSafeClass()
        Dim manifest As AppCommandManifest = ViewerPageManifestTests.Manifest()
        Assert.Equal("1.21", manifest.CliVersion)
        Assert.Equal("1.9", ViewerCommandTable.PageSince)

        Dim statusSpec As AppManifestCommand = manifest.Find("page status")
        Assert.NotNull(statusSpec)
        Assert.Equal(AppCommandRisk.Safe, statusSpec.Risk)
        Assert.Equal(AppColdStart.Oneshot, statusSpec.ColdStart)
        Assert.Equal(AppCommandForward.Never, statusSpec.Forward)
        Assert.True(statusSpec.Idempotent)
        Assert.Equal("1.9", statusSpec.Since)
        Assert.Null(statusSpec.Remote)
        Assert.NotNull(statusSpec.FindOption("json"))
        Assert.NotNull(statusSpec.FindOption("result"))
        Assert.Equal(New String() {"available", "reason", "recordSchema"},
                     statusSpec.Returns.Select(Function(r) r.Name).ToArray())
        Assert.Equal(New Integer() {0, 10}, statusSpec.ExitCodes.Select(Function(e) e.Code).ToArray())

        Dim openSpec As AppManifestCommand = manifest.Find("page open")
        Assert.NotNull(openSpec)
        Assert.Equal(AppCommandRisk.Safe, openSpec.Risk)
        Assert.Equal(AppColdStart.Start, openSpec.ColdStart)
        Assert.True(String.IsNullOrEmpty(openSpec.Forward))
        Assert.True(openSpec.Idempotent)
        Assert.Equal("1.9", openSpec.Since)
        Assert.Null(openSpec.Remote)
        Dim inArg As AppManifestArg = openSpec.FindOption("in")
        Assert.NotNull(inArg)
        Assert.True(inArg.Required)
        Assert.Equal("path", inArg.Kind)
        Assert.NotNull(openSpec.FindOption("json"))
        Assert.NotNull(openSpec.FindOption("result"))
        Assert.Equal(New String() {"shown"}, openSpec.Returns.Select(Function(r) r.Name).ToArray())
        Assert.Equal(New Integer() {0, 1, 2, 10, 11}, openSpec.ExitCodes.Select(Function(e) e.Code).ToArray())
    End Sub

    <Fact>
    Public Sub PageVerbs_ParseValidCallsAndRefuseInvalidArgumentsWithExit10()
        Dim manifest As AppCommandManifest = ViewerPageManifestTests.Manifest()

        Dim statusResult As AppCommandParseResult = AppCommandParser.Parse(manifest, {"page", "status"}, AppCommandsProtocol.FmsParseOptions)
        Assert.True(statusResult.IsParsed)
        Assert.Equal("page status", statusResult.Parsed.Command.Name)

        Dim openResult As AppCommandParseResult = AppCommandParser.Parse(manifest, {"page", "open", "--in", "D:\Converted\book"}, AppCommandsProtocol.FmsParseOptions)
        Assert.True(openResult.IsParsed)
        Assert.Equal("page open", openResult.Parsed.Command.Name)
        Assert.Equal("D:\Converted\book", openResult.Parsed.Value("in"))

        Dim missingInResult As AppCommandParseResult = AppCommandParser.Parse(manifest, {"page", "open"}, AppCommandsProtocol.FmsParseOptions)
        Assert.True(missingInResult.IsRefused)
        Dim missingIn As AppCommandRefusal = missingInResult.Refusal
        Assert.Equal(AppExitCode.Usage, AppCommandsProtocol.FmsReasonTable.Resolve(missingIn.Reason).ExitCode)
        Assert.Equal("--in", AppCommandsProtocol.NormalizeOffendingWord(missingIn))

        Dim unknownOptionResult As AppCommandParseResult = AppCommandParser.Parse(manifest, {"page", "status", "--bogus"}, AppCommandsProtocol.FmsParseOptions)
        Assert.True(unknownOptionResult.IsRefused)
        Assert.Equal(AppExitCode.Usage, AppCommandsProtocol.FmsReasonTable.Resolve(unknownOptionResult.Refusal.Reason).ExitCode)

        Dim barePageResult As AppCommandParseResult = AppCommandParser.Parse(manifest, {"page"}, AppCommandsProtocol.FmsParseOptions)
        Assert.True(barePageResult.IsRefused)
        Dim barePage As AppCommandRefusal = barePageResult.Refusal
        Assert.Equal(AppCommandReason.UnknownVerb, barePage.Reason)
        Assert.Equal(AppExitCode.Usage, AppCommandsProtocol.FmsReasonTable.Resolve(barePage.Reason).ExitCode)
    End Sub

    <Fact>
    Public Sub SourceWiring_ConnectsClientHostExternalReturnAndNeverLeasesExternalFolder()
        Dim client As String = ConformanceSupport.TextOf("src", "AppCommands", "ViewerCommandClient.vb")
        Assert.Contains("Case ""page status""", client)
        Assert.Contains("Case ""page open""", client)
        Assert.Contains("ViewerPageCommands.BuildPageStatusResponse", client)
        Assert.Contains("ViewerPageCommands.RefusalForAvailability", client)
        Assert.Contains("DocHtmlResultReader.ReadStandaloneOutputDirectory", client)
        Assert.Contains("ViewerPageCommands.RefusalForResult", client)

        Dim appCmd As String = ConformanceSupport.TextOf("src", "Main_Form.AppCommands.vb")
        Assert.Contains("Case ""page open""", appCmd)
        Assert.Contains("ReadStandaloneOutputDirectory", appCmd)
        Assert.Contains(".IsExternal = True", appCmd)
        Assert.Contains(".PreviousFilePath = previousFile", appCmd)
        Assert.Contains("ShowDocumentResultInViewerCoreAsync(view, interactiveOnEmpty:=False)", appCmd)
        Assert.Contains("PageOpenDoneResponse", appCmd)

        Dim convert As String = ConformanceSupport.TextOf("src", "Main_Form.DocumentConvert.vb")
        Assert.Contains("CanReturnFromExternalPage", convert)
        Assert.Contains("If view.IsExternal Then", convert)
        Assert.Contains("interactiveOnEmpty", convert)

        Dim htmlView As String = ConformanceSupport.TextOf("src", "Main_Form.HtmlView.vb")
        Assert.Contains("CanReturnFromExternalPage()", htmlView)
        Assert.Contains("suppressFailureUi", htmlView)
    End Sub

End Class

#If Not NETFRAMEWORK Then
Public Class ViewerPageCommandsTests

    <Fact>
    Public Sub PageStatus_ClassifiesOffUnsupportedRuntimeMissingAndReadyWithoutProbingWhenOffOrUnsupported()
        Dim probed As Boolean = False
        Dim offResp As AppCommandResponse = ViewerPageCommands.BuildPageStatusResponse(
            "req-1", htmlViewerEnabled:=False, platformOutcome:=HtmlOutcome.Ok,
            detectRuntime:=Function()
                               probed = True
                               Return HtmlOutcome.Ok
                           End Function)
        Assert.False(probed)
        Assert.Equal(AppExitCode.Done, offResp.ExitCode)
        Assert.False(AppCommandsProtocol.GetBool(offResp.Data, "available", True))
        Assert.Equal("off", AppCommandsProtocol.GetString(offResp.Data, "reason"))
        Assert.Equal(1, AppCommandsProtocol.GetInt(offResp.Data, "recordSchema", 0))

        Dim unsupportedResp As AppCommandResponse = ViewerPageCommands.BuildPageStatusResponse(
            "req-2", htmlViewerEnabled:=True, platformOutcome:=HtmlOutcome.UnsupportedPlatform,
            detectRuntime:=Function()
                               probed = True
                               Return HtmlOutcome.Ok
                           End Function)
        Assert.False(probed)
        Assert.Equal(AppExitCode.Done, unsupportedResp.ExitCode)
        Assert.False(AppCommandsProtocol.GetBool(unsupportedResp.Data, "available", True))
        Assert.Equal("unsupported", AppCommandsProtocol.GetString(unsupportedResp.Data, "reason"))
        Assert.Equal(1, AppCommandsProtocol.GetInt(unsupportedResp.Data, "recordSchema", 0))

        Dim missingResp As AppCommandResponse = ViewerPageCommands.BuildPageStatusResponse(
            "req-3", htmlViewerEnabled:=True, platformOutcome:=HtmlOutcome.Ok,
            detectRuntime:=Function() HtmlOutcome.RuntimeMissing)
        Assert.Equal(AppExitCode.Done, missingResp.ExitCode)
        Assert.False(AppCommandsProtocol.GetBool(missingResp.Data, "available", True))
        Assert.Equal("runtime-missing", AppCommandsProtocol.GetString(missingResp.Data, "reason"))
        Assert.Equal(1, AppCommandsProtocol.GetInt(missingResp.Data, "recordSchema", 0))

        Dim readyResp As AppCommandResponse = ViewerPageCommands.BuildPageStatusResponse(
            "req-4", htmlViewerEnabled:=True, platformOutcome:=HtmlOutcome.Ok,
            detectRuntime:=Function() HtmlOutcome.Ok)
        Assert.Equal(AppExitCode.Done, readyResp.ExitCode)
        Assert.True(AppCommandsProtocol.GetBool(readyResp.Data, "available", False))
        Assert.Null(readyResp.Data.Find("reason"))
        Assert.Equal(1, AppCommandsProtocol.GetInt(readyResp.Data, "recordSchema", 0))
        Dim roundTripped As AppCommandResponse = Nothing
        Assert.True(AppCommandsProtocol.TryReadResponse(AppCommandsProtocol.WriteResponseLine(readyResp), roundTripped))
        Assert.Equal(1, AppCommandsProtocol.GetInt(roundTripped.Data, "recordSchema", 0))
    End Sub

    <Fact>
    Public Sub RefusalForAvailability_And_RefusalForResult_ReturnExit11AndSentence()
        Dim offRefusal As AppCommandResponse = ViewerPageCommands.RefusalForAvailability(
            "req-a", htmlViewerEnabled:=False, platformOutcome:=HtmlOutcome.Ok,
            detectRuntime:=Function() HtmlOutcome.Ok)
        Assert.NotNull(offRefusal)
        Assert.Equal(AppExitCode.NotReady, offRefusal.ExitCode)
        Assert.Equal("off", offRefusal.Reason)
        Assert.False(String.IsNullOrWhiteSpace(offRefusal.Message))

        Assert.Null(ViewerPageCommands.RefusalForAvailability(
            "req-b", htmlViewerEnabled:=True, platformOutcome:=HtmlOutcome.Ok,
            detectRuntime:=Function() HtmlOutcome.Ok))

        For Each state As DocHtmlResultState In New DocHtmlResultState() {
            DocHtmlResultState.Missing, DocHtmlResultState.Incomplete,
            DocHtmlResultState.NewerSchema, DocHtmlResultState.Foreign, DocHtmlResultState.Unsafe}
            Dim refusal As AppCommandResponse = ViewerPageCommands.RefusalForResult(
                "req-r", New DocHtmlResult With {.State = state})
            Assert.NotNull(refusal)
            Assert.Equal(AppExitCode.NotReady, refusal.ExitCode)
            Assert.False(String.IsNullOrWhiteSpace(refusal.Message))
        Next

        Assert.Null(ViewerPageCommands.RefusalForResult("req-ok", New DocHtmlResult With {.State = DocHtmlResultState.Completed}))
    End Sub

    <Fact>
    Public Sub ResolveFolderArgument_And_PageOpenDoneResponse_BehaveAsContractRequires()
        Dim resolved As String = Nothing
        Assert.True(ViewerPageCommands.ResolveFolderArgument("C:\work", "sub\book", resolved))
        Assert.Equal(Path.GetFullPath("C:\work\sub\book"), resolved)

        Assert.False(ViewerPageCommands.ResolveFolderArgument("C:\work", "", resolved))
        Assert.False(ViewerPageCommands.ResolveFolderArgument("C:\work", "::fms-show-window::", resolved))
        Assert.False(ViewerPageCommands.ResolveFolderArgument("C:\work", "https://example.org/x", resolved))
        Assert.False(ViewerPageCommands.ResolveFolderArgument("C:\work", "bad" & ControlChars.NullChar & "path", resolved))

        Dim done As AppCommandResponse = ViewerPageCommands.PageOpenDoneResponse("req-done")
        Assert.Equal(AppExitCode.Done, done.ExitCode)
        Assert.Equal(AppCommandStatus.Done, done.Status)
        Assert.True(AppCommandsProtocol.GetBool(done.Data, "shown", False))
    End Sub

    <Fact>
    Public Sub ReadStandaloneOutputDirectory_PreservesFolderByteForByte()
        Dim root As String = Path.Combine(Path.GetTempPath(), "fms-0766-immutable-" & Guid.NewGuid().ToString("N"))
        Try
            Dim output As String = Path.Combine(root, "book")
            Dim oebps As String = Path.Combine(output, "OEBPS")
            Directory.CreateDirectory(oebps)
            File.WriteAllText(Path.Combine(output, DocHtmlResultReader.RecordFileName),
                "{""schemaVersion"":1,""tool"":""doc-html-translate"",""source"":""D:\\Books\\book.epub""," &
                """sourceSize"":123,""sourceModTime"":""2026-12-12T10:00:00Z"",""created"":""2026-12-12T10:00:01Z""," &
                """complete"":{""completed"":""2026-12-12T10:01:00Z"",""toolVersion"":""26.1212.0221""," &
                """options"":{""engine"":""none"",""ocr"":false,""singlePage"":false,""splitSize"":0,""tocDepth"":0},""translation"":""none""}}")
            File.WriteAllText(Path.Combine(output, DocHtmlResultReader.EntryFileName),
                "<script>location.replace(""OEBPS/index.html"");</script>")
            File.WriteAllText(Path.Combine(oebps, "index.html"),
                "<html><body><p>Chapter 1</p></body></html>")

            Dim beforeHashes As Dictionary(Of String, String) = SnapshotFolderHashes(output)
            Dim result As DocHtmlResult = DocHtmlResultReader.ReadStandaloneOutputDirectory(output)
            Assert.Equal(DocHtmlResultState.Completed, result.State)
            Assert.Equal(Path.GetFullPath(Path.Combine(oebps, "index.html")), result.PagePath)

            Dim afterHashes As Dictionary(Of String, String) = SnapshotFolderHashes(output)
            Assert.Equal(beforeHashes.Count, afterHashes.Count)
            For Each pair As KeyValuePair(Of String, String) In beforeHashes
                Assert.True(afterHashes.ContainsKey(pair.Key), "missing file: " & pair.Key)
                Assert.Equal(pair.Value, afterHashes(pair.Key))
            Next
        Finally
            If Directory.Exists(root) Then Directory.Delete(root, True)
        End Try
    End Sub

    Private Shared Function SnapshotFolderHashes(folder As String) As Dictionary(Of String, String)
        Dim map As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)
        Using sha As SHA256 = SHA256.Create()
            For Each filePath As String In Directory.GetFiles(folder, "*", SearchOption.AllDirectories)
                Dim rel As String = filePath.Substring(folder.Length).TrimStart("\"c, "/"c)
                Dim hash As Byte() = sha.ComputeHash(File.ReadAllBytes(filePath))
                map(rel) = BitConverter.ToString(hash)
            Next
        End Using
        Return map
    End Function

End Class
#End If
