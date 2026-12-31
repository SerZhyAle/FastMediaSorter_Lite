Option Strict On
Option Explicit On
Option Infer On
Option Compare Binary

Imports System
Imports System.Collections.Generic
Imports System.Drawing
Imports System.Drawing.Imaging
Imports System.IO
Imports System.Linq
Imports System.Security.Cryptography
Imports Xunit
Imports fmsl.AppCommands
Imports Sza.AppCommandsKit

''' <summary>
''' FMSWIN-0802: manifest declarations, strict parsing, pure planning/geometry/safety rules and
''' pixel-buffer comparison for the five headless <c>picture *</c> commands. Runs on both net48 and net10.
''' </summary>
Public Class PictureCliManifestAndPlanTests

    Private Shared ReadOnly PictureVerbs As String() = {
        "picture info", "picture crop", "picture resize", "picture sheet", "picture compare"}

    Private Shared Function Manifest() As AppCommandManifest
        Return ViewerCommandTable.Build()
    End Function

    <Fact>
    Public Sub PictureVerbs_AreDeclaredAsOneshotNeverForwardedLocalVerbsInVersion112()
        Dim manifest As AppCommandManifest = PictureCliManifestAndPlanTests.Manifest()
        Assert.Equal("1.21", manifest.CliVersion)
        Assert.Equal("1.12", ViewerCommandTable.PictureSince)

        For Each verb As String In PictureVerbs
            Dim spec As AppManifestCommand = manifest.Find(verb)
            Assert.NotNull(spec)
            Assert.Equal(AppColdStart.Oneshot, spec.ColdStart)
            Assert.Equal(AppCommandForward.Never, spec.Forward)
            Assert.Equal("1.12", spec.Since)
            Assert.True(spec.Idempotent)
            Assert.Null(spec.Remote)
            Assert.NotNull(spec.FindOption("json"))
            Assert.NotNull(spec.FindOption("result"))
            Assert.NotEmpty(spec.Examples)
        Next

        Assert.Equal(AppCommandRisk.ReadsUserData, manifest.Find("picture info").Risk)
        Assert.Equal(AppCommandRisk.WritesUserData, manifest.Find("picture crop").Risk)
        Assert.Equal(AppCommandRisk.WritesUserData, manifest.Find("picture resize").Risk)
        Assert.Equal(AppCommandRisk.WritesUserData, manifest.Find("picture sheet").Risk)
        Assert.Equal(AppCommandRisk.WritesUserData, manifest.Find("picture compare").Risk)
    End Sub

    <Fact>
    Public Sub PictureVerbs_ParseValidLinesAndRefuseBadArgumentsWithExit10()
        Dim manifest As AppCommandManifest = PictureCliManifestAndPlanTests.Manifest()

        Dim infoResult As AppCommandParseResult = AppCommandParser.Parse(manifest, {"picture", "info", "D:\shots", "--width", "1080", "--height", "1920", "--no-alpha"}, AppCommandsProtocol.FmsParseOptions)
        Assert.True(infoResult.IsParsed)
        Assert.Equal("picture info", infoResult.Parsed.Command.Name)
        Assert.True(infoResult.Parsed.Flag("no-alpha"))

        Dim cropResult As AppCommandParseResult = AppCommandParser.Parse(manifest, {"picture", "crop", "D:\a.png", "--x", "10", "--y", "20", "--width", "100", "--height", "50", "--scale", "200", "--out", "D:\b.png"}, AppCommandsProtocol.FmsParseOptions)
        Assert.True(cropResult.IsParsed)
        Assert.Equal("picture crop", cropResult.Parsed.Command.Name)
        Assert.Equal("200", cropResult.Parsed.Value("scale"))

        Dim resizeResult As AppCommandParseResult = AppCommandParser.Parse(manifest, {"picture", "resize", "D:\photos", "--out", "D:\small", "--max-side", "1600", "--format", "jpg"}, AppCommandsProtocol.FmsParseOptions)
        Assert.True(resizeResult.IsParsed)
        Assert.Equal("picture resize", resizeResult.Parsed.Command.Name)

        Dim sheetResult As AppCommandParseResult = AppCommandParser.Parse(manifest, {"picture", "sheet", "--in", "D:\a.png", "--in", "D:\b.png", "--out", "D:\sheet.png", "--columns", "2"}, AppCommandsProtocol.FmsParseOptions)
        Assert.True(sheetResult.IsParsed)
        Assert.Equal("picture sheet", sheetResult.Parsed.Command.Name)
        Assert.Equal(2, sheetResult.Parsed.Options("in").Count)

        Dim compareResult As AppCommandParseResult = AppCommandParser.Parse(manifest, {"picture", "compare", "D:\before.png", "D:\after.png", "--out", "D:\diff.png", "--tolerance", "3"}, AppCommandsProtocol.FmsParseOptions)
        Assert.True(compareResult.IsParsed)
        Assert.Equal("picture compare", compareResult.Parsed.Command.Name)
        Assert.Equal(2, compareResult.Parsed.Values.Count)

        Dim bareResult As AppCommandParseResult = AppCommandParser.Parse(manifest, {"picture"}, AppCommandsProtocol.FmsParseOptions)
        Assert.True(bareResult.IsRefused)
        Assert.Equal(AppCommandReason.UnknownVerb, bareResult.Refusal.Reason)
        Assert.Equal(AppExitCode.Usage, AppCommandsProtocol.FmsReasonTable.Resolve(bareResult.Refusal.Reason).ExitCode)

        Dim badFormatResult As AppCommandParseResult = AppCommandParser.Parse(manifest, {"picture", "resize", "D:\a.png", "--out", "D:\b.svg", "--format", "svg"}, AppCommandsProtocol.FmsParseOptions)
        Assert.True(badFormatResult.IsRefused)
        Assert.Equal(AppExitCode.Usage, AppCommandsProtocol.FmsReasonTable.Resolve(badFormatResult.Refusal.Reason).ExitCode)

        Dim missingOutResult As AppCommandParseResult = AppCommandParser.Parse(manifest, {"picture", "sheet", "--in", "D:\a.png"}, AppCommandsProtocol.FmsParseOptions)
        Assert.True(missingOutResult.IsRefused)
        Assert.Equal("--out", AppCommandsProtocol.NormalizeOffendingWord(missingOutResult.Refusal))
    End Sub

    <Fact>
    Public Sub EvaluateLimits_FlagsSizeFormatAndAlphaViolations()
        Dim limits As New PictureInfoLimits With {
            .Width = 1080, .Height = 1920, .Format = "png", .NoAlpha = True}
        Dim ok As New PictureFacts With {.Name = "ok.png", .Width = 1080, .Height = 1920, .Format = "png", .HasAlpha = False}
        Assert.Empty(PictureCliPlan.EvaluateLimits(ok, limits))

        Dim bad As New PictureFacts With {.Name = "bad.jpg", .Width = 800, .Height = 1920, .Format = "jpeg", .HasAlpha = True}
        Dim violations As List(Of String) = PictureCliPlan.EvaluateLimits(bad, limits)
        Assert.Equal(3, violations.Count)
        Assert.Contains("width 800 != 1080", violations)
        Assert.Contains("format jpeg != png", violations)
        Assert.Contains("has transparency", violations)
    End Sub

    <Fact>
    Public Sub CropAndResizeMath_ClampEdgesRespectAspectAndPreventUnrequestedUpscale()
        Dim cx As Integer, cy As Integer, cw As Integer, ch As Integer
        Assert.True(PictureCliPlan.TryComputeCropWindow(100, 80, 70, 50, 50, 50, cx, cy, cw, ch))
        Assert.Equal(70, cx)
        Assert.Equal(50, cy)
        Assert.Equal(30, cw)
        Assert.Equal(30, ch)
        Assert.False(PictureCliPlan.TryComputeCropWindow(100, 80, 100, 10, 10, 10, cx, cy, cw, ch))

        Dim mw As Integer, mh As Integer
        Assert.True(PictureCliPlan.ComputeMagnifiedSize(30, 20, 200, mw, mh))
        Assert.Equal(60, mw)
        Assert.Equal(40, mh)
        Assert.False(PictureCliPlan.ComputeMagnifiedSize(30, 20, 50, mw, mh))

        Dim rw As Integer, rh As Integer
        Dim shrink As New PictureResizeSpec With {.MaxSide = 1000, .AllowUpscale = False}
        Assert.True(PictureCliPlan.ComputeResizeDimensions(4000, 2000, shrink, rw, rh))
        Assert.Equal(1000, rw)
        Assert.Equal(500, rh)
        ' Small image stays untouched without AllowUpscale.
        Assert.True(PictureCliPlan.ComputeResizeDimensions(400, 300, shrink, rw, rh))
        Assert.Equal(400, rw)
        Assert.Equal(300, rh)
        ' With AllowUpscale it grows.
        shrink.AllowUpscale = True
        Assert.True(PictureCliPlan.ComputeResizeDimensions(400, 200, shrink, rw, rh))
        Assert.Equal(1000, rw)
        Assert.Equal(500, rh)
    End Sub

    <Fact>
    Public Sub BatchResizePlan_RefusesOriginalCollisionAndDuplicateOutputs()
        Dim items As List(Of BatchResizeItem) = Nothing
        Dim reason As String = Nothing
        Dim sameFolder As Boolean = PictureCliPlan.BuildBatchResizePlan(
            "C:\photos", "C:\photos", {"C:\photos\a.jpg"}, Nothing, items, reason)
        Assert.False(sameFolder)

        Dim dupOutput As Boolean = PictureCliPlan.BuildBatchResizePlan(
            "C:\photos", "C:\out", {"C:\photos\a.png", "C:\photos\a.jpg"}, "webp", items, reason)
        Assert.False(dupOutput)

        Dim ok As Boolean = PictureCliPlan.BuildBatchResizePlan(
            "C:\photos", "C:\out", {"C:\photos\a.png", "C:\photos\sub\b.jpg"}, "jpg", items, reason)
        Assert.True(ok)
        Assert.Equal(2, items.Count)
        Assert.EndsWith("a.jpg", items(0).OutputPath, StringComparison.OrdinalIgnoreCase)
        Assert.EndsWith(Path.Combine("sub", "b.jpg"), items(1).OutputPath, StringComparison.OrdinalIgnoreCase)
    End Sub

    <Fact>
    Public Sub SheetLayout_ArrangesSixScreensIntoThreeByTwoGridWithCaptions()
        Dim sizes As New List(Of KeyValuePair(Of Integer, Integer))()
        Dim names As New List(Of String)()
        For i As Integer = 1 To 6
            sizes.Add(New KeyValuePair(Of Integer, Integer)(1920, 1080))
            names.Add("screen_" & i.ToString() & ".png")
        Next
        Dim spec As New PictureSheetSpec With {.CellWidth = 320, .CellHeight = 200, .Padding = 10, .IncludeCaption = True}
        Dim layout As SheetLayout = PictureCliPlan.ComputeSheetLayout(sizes, names, spec, 28)
        Assert.NotNull(layout)
        Assert.Equal(3, layout.Columns)
        Assert.Equal(2, layout.Rows)
        Assert.Equal(6, layout.Tiles.Count)
        Assert.Equal(10 * 4 + 320 * 3, layout.CanvasWidth)
        Assert.Equal(10 * 3 + (200 + 28) * 2, layout.CanvasHeight)
        Assert.Equal("screen_6.png", layout.Tiles(5).CaptionText)
        Assert.Equal("abcdefgh..", PictureCliPlan.TruncateCaption("abcdefghijklmno", 10))
    End Sub

    <Fact>
    Public Sub CompareBgraBuffers_DetectsIdenticalSingleWordRegionToleranceAndDiffSize()
        Dim w As Integer = 20
        Dim h As Integer = 10
        Dim a(w * h * 4 - 1) As Byte
        Dim b(w * h * 4 - 1) As Byte
        For i As Integer = 0 To a.Length - 1 Step 4
            a(i) = 200 : a(i + 1) = 200 : a(i + 2) = 200 : a(i + 3) = 255
            b(i) = 200 : b(i + 1) = 200 : b(i + 2) = 200 : b(i + 3) = 255
        Next

        Dim same As PictureCompareResult = PictureCliPlan.CompareBgraBuffers(a, w, h, b, w, h, 0, False)
        Assert.True(same.Same)
        Assert.Equal("same", same.Verdict)
        Assert.Equal(0L, same.DiffPixels)
        Assert.Null(same.Bounds)

        ' Mutate a 4x2 word-like region at (5,3)..(8,4).
        For y As Integer = 3 To 4
            For x As Integer = 5 To 8
                Dim idx As Integer = (y * w + x) * 4
                b(idx) = 20 : b(idx + 1) = 20 : b(idx + 2) = 20
            Next
        Next

        Dim diff As PictureCompareResult = PictureCliPlan.CompareBgraBuffers(a, w, h, b, w, h, 0, True)
        Assert.False(diff.Same)
        Assert.Equal("differ", diff.Verdict)
        Assert.Equal(8L, diff.DiffPixels)
        Assert.Equal(200L, diff.TotalPixels)
        Assert.Equal(4.0, diff.DiffPercent)
        Assert.NotNull(diff.Bounds)
        Assert.Equal(5, diff.Bounds.X)
        Assert.Equal(3, diff.Bounds.Y)
        Assert.Equal(4, diff.Bounds.Width)
        Assert.Equal(2, diff.Bounds.Height)
        Assert.NotNull(diff.DiffBgra)
        ' Highlighted pixel inside the differing region has strong red channel.
        Dim hitIdx As Integer = (3 * w + 5) * 4
        Assert.True(diff.DiffBgra(hitIdx + 2) > 150)

        ' Small noise within tolerance is ignored.
        Dim noisy As Byte() = DirectCast(a.Clone(), Byte())
        noisy(0) = 202
        Assert.True(PictureCliPlan.CompareBgraBuffers(a, w, h, noisy, w, h, 2, False).Same)
        Assert.False(PictureCliPlan.CompareBgraBuffers(a, w, h, noisy, w, h, 1, False).Same)
    End Sub

    <Fact>
    Public Sub SourceWiring_DispatchesPictureVerbsBeforeDeliveryAndKeepsX86Untouched()
        Dim client As String = ConformanceSupport.TextOf("src", "AppCommands", "ViewerCommandClient.vb")
        Dim caseIndex As Integer = client.IndexOf("Case ""picture info"", ""picture crop"", ""picture resize"", ""picture sheet"", ""picture compare""", StringComparison.Ordinal)
        Dim deliverIndex As Integer = client.IndexOf("Deliver(request)", StringComparison.Ordinal)
        Assert.True(caseIndex > 0 AndAlso caseIndex < deliverIndex, "picture verbs must execute oneshot before Deliver(request)")
        Assert.Contains("PictureCliRunner.Run(", client)
        Assert.DoesNotContain("PictureCli", ConformanceSupport.TextOf("src", "FastMediaSorter.vbproj"))
    End Sub

    <Fact>
    Public Sub PictureVerbs_AreNotHeldByAllowAppCommandsAndDocsStateForwardNeverExemption()
        Dim manifest As AppCommandManifest = PictureCliManifestAndPlanTests.Manifest()
        For Each verb As String In PictureVerbs
            Dim spec As AppManifestCommand = manifest.Find(verb)
            Assert.NotNull(spec)
            Assert.True(spec.IsNeverForwarded, verb & " must declare forward: never")
            Assert.True(AppCommandsProtocol.IsAdmittedByRisk(spec, False, False), verb & " must be admitted while AllowAppCommands is off")
            Assert.DoesNotContain(spec.ExitCodes, Function(e) e.Code = AppExitCode.Permission)
        Next

        Dim cliDoc As String = ConformanceSupport.TextOf("docs", "CLI.md").Replace(vbCrLf, vbLf)
        Assert.Contains("A command marked `forward: never` runs in the started process with the caller's own rights and reaches nothing a running copy holds, so this setting does not hold it (contract `APP-COMMANDS` item C.4).", cliDoc)
        For Each verb As String In PictureVerbs
            Dim header As String = vbLf & "## " & verb & vbLf
            Dim startAt As Integer = cliDoc.IndexOf(header, StringComparison.Ordinal)
            Assert.True(startAt >= 0, "docs/CLI.md missing section for " & verb)
            Dim nextAt As Integer = cliDoc.IndexOf(vbLf & "## ", startAt + header.Length, StringComparison.Ordinal)
            Dim section As String = If(nextAt >= 0, cliDoc.Substring(startAt, nextAt - startAt), cliDoc.Substring(startAt))
            Assert.Contains("forward: `never` (runs in the started process; not held by the setting above)", section)
        Next

        Dim recipes As String = ConformanceSupport.TextOf("docs", "guides", "COMMAND_LINE_RECIPES.md").Replace(vbCrLf, vbLf)
        Assert.Contains("Because they never forward to a running viewer, the **" & ViewerCommandTable.SettingLabelEnglish & "** setting does not hold them", recipes)
    End Sub

End Class

#If Not NETFRAMEWORK Then
''' <summary>
''' End-to-end Magick.NET + disk tests covering all four acceptance criteria of FMSWIN-0802 section 6
''' and the original-protection / overwrite safety rules of section 3.6.
''' </summary>
Public Class PictureCliRunnerTests

    Private Shared Function NewTempDir() As String
        Dim dir As String = Path.Combine(Path.GetTempPath(), "fms-0802-" & Guid.NewGuid().ToString("N"))
        Directory.CreateDirectory(dir)
        Return dir
    End Function

    Private Shared Function RunCli(workingDir As String, ParamArray args As String()) As AppCommandResponse
        Dim parseResult As AppCommandParseResult = AppCommandParser.Parse(ViewerCommandTable.Build(), args, AppCommandsProtocol.FmsParseOptions)
        Assert.True(parseResult.IsParsed, "parse refused: " & If(parseResult.Refusal Is Nothing, "", AppCommandsProtocol.MapParseDetail(parseResult.Refusal) & " " & AppCommandsProtocol.NormalizeOffendingWord(parseResult.Refusal)))
        Return PictureCliRunner.Run(parseResult.Parsed, Guid.NewGuid().ToString("D"), workingDir)
    End Function

    Private Shared Sub WriteSolidPng(filePath As String, width As Integer, height As Integer, color As Color, withAlpha As Boolean)
        Dim format As PixelFormat = If(withAlpha, PixelFormat.Format32bppArgb, PixelFormat.Format24bppRgb)
        Using bmp As New Bitmap(width, height, format)
            Using g As Graphics = Graphics.FromImage(bmp)
                g.Clear(color)
            End Using
            bmp.Save(filePath, ImageFormat.Png)
        End Using
    End Sub

    Private Shared Function Sha256Hex(filePath As String) As String
        Using sha As SHA256 = SHA256.Create()
            Return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(filePath)))
        End Using
    End Function

    <Fact>
    Public Sub PictureInfo_ChecksStoreLimitsOnFolderAndNamesWrongFiles()
        Dim root As String = NewTempDir()
        Try
            WriteSolidPng(Path.Combine(root, "good.png"), 108, 192, Color.Blue, withAlpha:=False)
            WriteSolidPng(Path.Combine(root, "wrong-size.png"), 80, 192, Color.Green, withAlpha:=False)
            WriteSolidPng(Path.Combine(root, "has-alpha.png"), 108, 192, Color.FromArgb(128, 255, 0, 0), withAlpha:=True)

            Dim resp As AppCommandResponse = RunCli(root, "picture", "info", root, "--width", "108", "--height", "192", "--no-alpha")
            Assert.Equal(AppExitCode.Done, resp.ExitCode)
            Assert.Equal(3, AppCommandsProtocol.GetInt(resp.Data, "count", 0))
            Assert.False(AppCommandsProtocol.GetBool(resp.Data, "passed", True))
            Assert.Equal(2, AppCommandsProtocol.GetInt(resp.Data, "failedCount", 0))
            Assert.Contains("wrong-size.png", resp.Message)
            Assert.Contains("has-alpha.png", resp.Message)
            Assert.DoesNotContain("good.png", resp.Message)
        Finally
            Directory.Delete(root, True)
        End Try
    End Sub

    <Fact>
    Public Sub PictureCrop_CutsAndMagnifiesAndProtectsOriginalAndExistingOutput()
        Dim root As String = NewTempDir()
        Try
            Dim src As String = Path.Combine(root, "src.png")
            Using bmp As New Bitmap(40, 40, PixelFormat.Format24bppRgb)
                Using g As Graphics = Graphics.FromImage(bmp)
                    g.Clear(Color.White)
                    Using br As New SolidBrush(Color.FromArgb(20, 140, 220))
                        g.FillRectangle(br, 10, 10, 20, 20)
                    End Using
                End Using
                bmp.Save(src, ImageFormat.Png)
            End Using
            Dim srcHash As String = Sha256Hex(src)

            ' Original protection even with --overwrite.
            Dim selfOut As AppCommandResponse = RunCli(root, "picture", "crop", src, "--x", "10", "--y", "10", "--width", "10", "--height", "10", "--out", src, "--overwrite")
            Assert.Equal(AppExitCode.Usage, selfOut.ExitCode)
            Assert.Equal(srcHash, Sha256Hex(src))

            Dim dst As String = Path.Combine(root, "detail.png")
            Dim ok As AppCommandResponse = RunCli(root, "picture", "crop", src, "--x", "10", "--y", "10", "--width", "15", "--height", "10", "--scale", "200", "--out", dst)
            Assert.Equal(AppExitCode.Done, ok.ExitCode)
            Assert.Equal(30, AppCommandsProtocol.GetInt(ok.Data, "width", 0))
            Assert.Equal(20, AppCommandsProtocol.GetInt(ok.Data, "height", 0))
            Assert.Equal(srcHash, Sha256Hex(src))

            ' Refuses existing output without --overwrite.
            Dim existsResp As AppCommandResponse = RunCli(root, "picture", "crop", src, "--x", "0", "--y", "0", "--width", "10", "--height", "10", "--out", dst)
            Assert.Equal(AppExitCode.NotReady, existsResp.ExitCode)
            Assert.Equal(AppCommandReason.Exists, existsResp.Reason)
        Finally
            Directory.Delete(root, True)
        End Try
    End Sub

    <Fact>
    Public Sub PictureResize_ShrinksFolderIntoNewFolderLeavingOriginalsUnchanged()
        Dim root As String = NewTempDir()
        Try
            Dim inDir As String = Path.Combine(root, "photos")
            Dim outDir As String = Path.Combine(root, "photos-small")
            Directory.CreateDirectory(inDir)
            Dim p1 As String = Path.Combine(inDir, "one.png")
            Dim p2 As String = Path.Combine(inDir, "two.png")
            WriteSolidPng(p1, 200, 100, Color.Red, withAlpha:=False)
            WriteSolidPng(p2, 80, 160, Color.Navy, withAlpha:=False)
            Dim h1 As String = Sha256Hex(p1)
            Dim h2 As String = Sha256Hex(p2)

            Dim resp As AppCommandResponse = RunCli(root, "picture", "resize", inDir, "--out", outDir, "--max-side", "80", "--format", "jpg")
            Assert.Equal(AppExitCode.Done, resp.ExitCode)
            Assert.Equal(2, AppCommandsProtocol.GetInt(resp.Data, "count", 0))
            Assert.True(File.Exists(Path.Combine(outDir, "one.jpg")))
            Assert.True(File.Exists(Path.Combine(outDir, "two.jpg")))
            Dim f1 As PictureFacts = PictureCliRunner.ReadPictureFacts(Path.Combine(outDir, "one.jpg"))
            Dim f2 As PictureFacts = PictureCliRunner.ReadPictureFacts(Path.Combine(outDir, "two.jpg"))
            Assert.Equal(80, f1.Width)
            Assert.Equal(40, f1.Height)
            Assert.Equal("jpeg", f1.Format)
            Assert.Equal(40, f2.Width)
            Assert.Equal(80, f2.Height)
            Assert.Equal(h1, Sha256Hex(p1))
            Assert.Equal(h2, Sha256Hex(p2))
        Finally
            Directory.Delete(root, True)
        End Try
    End Sub

    <Fact>
    Public Sub PictureSheet_CombinesSixScreensWithSixCaptions()
        Dim root As String = NewTempDir()
        Try
            Dim inDir As String = Path.Combine(root, "screens")
            Directory.CreateDirectory(inDir)
            For i As Integer = 1 To 6
                WriteSolidPng(Path.Combine(inDir, "screen_" & i.ToString() & ".png"), 120, 80, Color.FromArgb(30 * i, 100, 180), withAlpha:=False)
            Next
            Dim sheetPath As String = Path.Combine(root, "sheet.png")
            Dim resp As AppCommandResponse = RunCli(root, "picture", "sheet", "--in", inDir, "--out", sheetPath, "--cell-width", "120", "--cell-height", "80")
            Assert.Equal(AppExitCode.Done, resp.ExitCode)
            Assert.True(File.Exists(sheetPath))
            Assert.Equal(6, AppCommandsProtocol.GetInt(resp.Data, "count", 0))
            Assert.Equal(3, AppCommandsProtocol.GetInt(resp.Data, "columns", 0))
            Assert.Equal(2, AppCommandsProtocol.GetInt(resp.Data, "rows", 0))
            Dim facts As PictureFacts = PictureCliRunner.ReadPictureFacts(sheetPath)
            Assert.Equal(AppCommandsProtocol.GetInt(resp.Data, "width", 0), facts.Width)
            Assert.Equal(AppCommandsProtocol.GetInt(resp.Data, "height", 0), facts.Height)
        Finally
            Directory.Delete(root, True)
        End Try
    End Sub

    <Fact>
    Public Sub PictureCompare_ReportsSameAndDifferWithMarkedBounds()
        Dim root As String = NewTempDir()
        Try
            Dim a As String = Path.Combine(root, "before.png")
            Dim b As String = Path.Combine(root, "after.png")
            Dim diffOut As String = Path.Combine(root, "diff.png")
            WriteSolidPng(a, 100, 60, Color.White, withAlpha:=False)
            Using bmp As New Bitmap(100, 60, PixelFormat.Format24bppRgb)
                Using g As Graphics = Graphics.FromImage(bmp)
                    g.Clear(Color.White)
                    Using br As New SolidBrush(Color.Black)
                        g.FillRectangle(br, 20, 15, 30, 10)
                    End Using
                End Using
                bmp.Save(b, ImageFormat.Png)
            End Using

            Dim sameResp As AppCommandResponse = RunCli(root, "picture", "compare", a, a)
            Assert.Equal(AppExitCode.Done, sameResp.ExitCode)
            Assert.True(AppCommandsProtocol.GetBool(sameResp.Data, "same", False))
            Assert.Equal("same", AppCommandsProtocol.GetString(sameResp.Data, "verdict"))

            Dim diffResp As AppCommandResponse = RunCli(root, "picture", "compare", a, b, "--out", diffOut)
            Assert.Equal(AppExitCode.Done, diffResp.ExitCode)
            Assert.False(AppCommandsProtocol.GetBool(diffResp.Data, "same", True))
            Assert.Equal("differ", AppCommandsProtocol.GetString(diffResp.Data, "verdict"))
            Assert.True(File.Exists(diffOut))
            Dim bounds As AppJsonValue = AppCommandsProtocol.GetObject(diffResp.Data, "bounds")
            Assert.NotNull(bounds)
            Assert.Equal(20, AppCommandsProtocol.GetInt(bounds, "x", -1))
            Assert.Equal(15, AppCommandsProtocol.GetInt(bounds, "y", -1))
            Assert.Equal(30, AppCommandsProtocol.GetInt(bounds, "width", -1))
            Assert.Equal(10, AppCommandsProtocol.GetInt(bounds, "height", -1))
        Finally
            Directory.Delete(root, True)
        End Try
    End Sub

    <Fact>
    Public Sub PictureWriteCommands_ReturnPlainPermissionMessageWhenOutputWriteIsDenied()
        Dim root As String = NewTempDir()
        Try
            Dim inDir As String = Path.Combine(root, "in")
            Dim lockedDir As String = Path.Combine(root, "locked-dir")
            Directory.CreateDirectory(inDir)
            Directory.CreateDirectory(lockedDir)

            Dim a As String = Path.Combine(inDir, "a.png")
            Dim b As String = Path.Combine(inDir, "b.png")
            WriteSolidPng(a, 60, 40, Color.White, withAlpha:=False)
            WriteSolidPng(b, 60, 40, Color.Black, withAlpha:=False)

            Dim lockedFile As String = Path.Combine(root, "locked.png")
            WriteSolidPng(lockedFile, 16, 16, Color.Gray, withAlpha:=False)
            File.SetAttributes(lockedFile, FileAttributes.ReadOnly)

            Dim lockedBatchFile As String = Path.Combine(lockedDir, "a.png")
            WriteSolidPng(lockedBatchFile, 16, 16, Color.Gray, withAlpha:=False)
            File.SetAttributes(lockedBatchFile, FileAttributes.ReadOnly)

            Dim responses As AppCommandResponse() = {
                RunCli(root, "picture", "crop", a, "--x", "0", "--y", "0", "--width", "20", "--height", "20", "--out", lockedFile, "--overwrite"),
                RunCli(root, "picture", "resize", a, "--out", lockedFile, "--max-side", "32", "--overwrite"),
                RunCli(root, "picture", "resize", inDir, "--out", lockedDir, "--max-side", "32", "--overwrite"),
                RunCli(root, "picture", "sheet", "--in", a, "--in", b, "--out", lockedFile, "--overwrite"),
                RunCli(root, "picture", "compare", a, b, "--out", lockedFile, "--overwrite")
            }

            Dim expectedMessage As String = AppCommandsText.PictureWriteDenied()
            Dim genericMessage As String = AppCommandsText.ForReason(AppCommandReason.[Error])
            Assert.NotEqual(genericMessage, expectedMessage)

            For Each resp As AppCommandResponse In responses
                Assert.Equal(AppCommandStatus.Failed, resp.Status)
                Assert.Equal(AppExitCode.Failed, resp.ExitCode)
                Assert.Equal(AppCommandReason.[Error], resp.Reason)
                Assert.Equal(expectedMessage, resp.Message)
                Assert.NotEqual(genericMessage, resp.Message)
                Assert.DoesNotContain("locked.png", resp.Message, StringComparison.OrdinalIgnoreCase)
                Assert.DoesNotContain(root, resp.Message, StringComparison.OrdinalIgnoreCase)
            Next
        Finally
            For Each f As String In Directory.GetFiles(root, "*", SearchOption.AllDirectories)
                File.SetAttributes(f, FileAttributes.Normal)
            Next
            Directory.Delete(root, True)
        End Try
    End Sub

    <Fact>
    Public Sub PicturePermissionClassifier_RecognizesUnauthorizedAndWin32WriteProtectHResults()
        Assert.True(PictureCliRunner.IsWritePermissionException(New UnauthorizedAccessException("denied")))
        Assert.True(PictureCliRunner.IsWritePermissionException(New IOException("access denied", &H80070005)))
        Assert.True(PictureCliRunner.IsWritePermissionException(New IOException("write protected", &H80070013)))
        Assert.False(PictureCliRunner.IsWritePermissionException(New IOException("sharing violation", &H80070020)))
        Assert.False(PictureCliRunner.IsWritePermissionException(New InvalidOperationException("other")))
        Assert.False(PictureCliRunner.IsWritePermissionException(Nothing))

        Dim saved As String = Localization.CurrentCode
        Try
            Localization.CurrentCode = "ru"
            Dim ruWrite As String = AppCommandsText.PictureWriteDenied()
            Dim ruRead As String = AppCommandsText.PictureReadDenied()
            Assert.False(String.IsNullOrWhiteSpace(ruWrite))
            Assert.False(String.IsNullOrWhiteSpace(ruRead))
            Assert.NotEqual(ruWrite, ruRead)
            Assert.NotEqual(AppCommandsText.ForReason(AppCommandReason.[Error]), ruWrite)

            Localization.CurrentCode = "en"
            Dim enWrite As String = AppCommandsText.PictureWriteDenied()
            Dim enRead As String = AppCommandsText.PictureReadDenied()
            Assert.False(String.IsNullOrWhiteSpace(enWrite))
            Assert.False(String.IsNullOrWhiteSpace(enRead))
            Assert.NotEqual(enWrite, enRead)
            Assert.NotEqual(ruWrite, enWrite)
            Assert.NotEqual(ruRead, enRead)
            Assert.NotEqual(AppCommandsText.ForReason(AppCommandReason.[Error]), enWrite)
        Finally
            Localization.CurrentCode = saved
        End Try
    End Sub

End Class
#End If
