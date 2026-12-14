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

''' <summary>
''' FMSWIN-0766 (OCR-INVOCATION 1.3 Part 2 section 4): manifest declaration, strict parsing, availability
''' classification, refusal mapping, folder immutability, and form/client wiring for <c>page status</c> and
''' <c>page open --in &lt;folder&gt;</c>.
''' </summary>
Public Class ViewerPageManifestTests

    <Fact>
    Public Sub PageVerbs_AreDeclaredInManifestWithVersion19AndSafeClass()
        Dim manifest As CommandManifest = ViewerCommandTable.Build()
        Assert.Equal("1.13", manifest.CliVersion)
        Assert.Equal("1.9", ViewerCommandTable.PageSince)

        Dim statusSpec As CommandSpec = manifest.Find("page status")
        Assert.NotNull(statusSpec)
        Assert.Equal(CommandRisk.Safe, statusSpec.Risk)
        Assert.Equal("oneshot", statusSpec.ColdStart)
        Assert.Equal(CommandForward.Never, statusSpec.Forward)
        Assert.True(statusSpec.Idempotent)
        Assert.Equal("1.9", statusSpec.Since)
        Assert.Null(statusSpec.Remote)
        Assert.NotNull(statusSpec.FindOption("json"))
        Assert.NotNull(statusSpec.FindOption("result"))
        Assert.Equal(New String() {"available", "reason", "recordSchema"},
                     statusSpec.Returns.Select(Function(r) r.Name).ToArray())
        Assert.Equal(New Integer() {0, 10}, statusSpec.ExitCodes.Select(Function(e) e.Code).ToArray())

        Dim openSpec As CommandSpec = manifest.Find("page open")
        Assert.NotNull(openSpec)
        Assert.Equal(CommandRisk.Safe, openSpec.Risk)
        Assert.Equal("start", openSpec.ColdStart)
        Assert.True(String.IsNullOrEmpty(openSpec.Forward))
        Assert.True(openSpec.Idempotent)
        Assert.Equal("1.9", openSpec.Since)
        Assert.Null(openSpec.Remote)
        Dim inArg As CommandArg = openSpec.FindOption("in")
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
        Dim manifest As CommandManifest = ViewerCommandTable.Build()
        Dim parsed As ParsedCommand = Nothing

        Assert.Null(CommandLineParser.Parse({"page", "status"}, manifest, parsed))
        Assert.Equal("page status", parsed.Spec.Name)

        Assert.Null(CommandLineParser.Parse({"page", "open", "--in", "D:\Converted\book"}, manifest, parsed))
        Assert.Equal("page open", parsed.Spec.Name)
        Assert.Equal("D:\Converted\book", parsed.Value("in"))

        Dim missingIn As ParseRefusal = CommandLineParser.Parse({"page", "open"}, manifest, parsed)
        Assert.NotNull(missingIn)
        Assert.Equal(CommandExit.Usage, CommandReasons.ExitOf(missingIn.Reason))
        Assert.Equal("--in", missingIn.Token)

        Dim unknownOption As ParseRefusal = CommandLineParser.Parse({"page", "status", "--bogus"}, manifest, parsed)
        Assert.NotNull(unknownOption)
        Assert.Equal(CommandExit.Usage, CommandReasons.ExitOf(unknownOption.Reason))

        Dim barePage As ParseRefusal = CommandLineParser.Parse({"page"}, manifest, parsed)
        Assert.NotNull(barePage)
        Assert.Equal(CommandReasons.UnknownVerb, barePage.Reason)
        Assert.Equal(CommandExit.Usage, CommandReasons.ExitOf(barePage.Reason))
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
        Dim offResp As CommandResponse = ViewerPageCommands.BuildPageStatusResponse(
            "req-1", htmlViewerEnabled:=False, platformOutcome:=HtmlOutcome.Ok,
            detectRuntime:=Function()
                               probed = True
                               Return HtmlOutcome.Ok
                           End Function)
        Assert.False(probed)
        Assert.Equal(CommandExit.Done, offResp.ExitCode)
        Assert.False(offResp.Data.GetBool("available", True))
        Assert.Equal("off", offResp.Data.GetString("reason"))
        Assert.Equal(1, offResp.Data.GetInt("recordSchema", 0))

        Dim unsupportedResp As CommandResponse = ViewerPageCommands.BuildPageStatusResponse(
            "req-2", htmlViewerEnabled:=True, platformOutcome:=HtmlOutcome.UnsupportedPlatform,
            detectRuntime:=Function()
                               probed = True
                               Return HtmlOutcome.Ok
                           End Function)
        Assert.False(probed)
        Assert.Equal(CommandExit.Done, unsupportedResp.ExitCode)
        Assert.False(unsupportedResp.Data.GetBool("available", True))
        Assert.Equal("unsupported", unsupportedResp.Data.GetString("reason"))
        Assert.Equal(1, unsupportedResp.Data.GetInt("recordSchema", 0))

        Dim missingResp As CommandResponse = ViewerPageCommands.BuildPageStatusResponse(
            "req-3", htmlViewerEnabled:=True, platformOutcome:=HtmlOutcome.Ok,
            detectRuntime:=Function() HtmlOutcome.RuntimeMissing)
        Assert.Equal(CommandExit.Done, missingResp.ExitCode)
        Assert.False(missingResp.Data.GetBool("available", True))
        Assert.Equal("runtime-missing", missingResp.Data.GetString("reason"))
        Assert.Equal(1, missingResp.Data.GetInt("recordSchema", 0))

        Dim readyResp As CommandResponse = ViewerPageCommands.BuildPageStatusResponse(
            "req-4", htmlViewerEnabled:=True, platformOutcome:=HtmlOutcome.Ok,
            detectRuntime:=Function() HtmlOutcome.Ok)
        Assert.Equal(CommandExit.Done, readyResp.ExitCode)
        Assert.True(readyResp.Data.GetBool("available", False))
        Dim ignored As Object = Nothing
        Assert.False(readyResp.Data.TryGet("reason", ignored))
        Assert.Equal(1, readyResp.Data.GetInt("recordSchema", 0))
        Dim roundTripped As CommandResponse = Nothing
        Assert.True(CommandResponse.TryParse(readyResp.ToLine(), roundTripped))
        Assert.Equal(1, roundTripped.Data.GetInt("recordSchema", 0))
    End Sub

    <Fact>
    Public Sub RefusalForAvailability_And_RefusalForResult_ReturnExit11AndSentence()
        Dim offRefusal As CommandResponse = ViewerPageCommands.RefusalForAvailability(
            "req-a", htmlViewerEnabled:=False, platformOutcome:=HtmlOutcome.Ok,
            detectRuntime:=Function() HtmlOutcome.Ok)
        Assert.NotNull(offRefusal)
        Assert.Equal(CommandExit.NotReady, offRefusal.ExitCode)
        Assert.Equal("off", offRefusal.Reason)
        Assert.False(String.IsNullOrWhiteSpace(offRefusal.Message))

        Assert.Null(ViewerPageCommands.RefusalForAvailability(
            "req-b", htmlViewerEnabled:=True, platformOutcome:=HtmlOutcome.Ok,
            detectRuntime:=Function() HtmlOutcome.Ok))

        For Each state As DocHtmlResultState In New DocHtmlResultState() {
            DocHtmlResultState.Missing, DocHtmlResultState.Incomplete,
            DocHtmlResultState.NewerSchema, DocHtmlResultState.Foreign, DocHtmlResultState.Unsafe}
            Dim refusal As CommandResponse = ViewerPageCommands.RefusalForResult(
                "req-r", New DocHtmlResult With {.State = state})
            Assert.NotNull(refusal)
            Assert.Equal(CommandExit.NotReady, refusal.ExitCode)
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

        Dim done As CommandResponse = ViewerPageCommands.PageOpenDoneResponse("req-done")
        Assert.Equal(CommandExit.Done, done.ExitCode)
        Assert.Equal(CommandStatus.Done, done.Status)
        Assert.True(done.Data.GetBool("shown", False))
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
