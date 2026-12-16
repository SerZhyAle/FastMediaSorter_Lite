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

''' <summary>
''' FMSWIN-0802: manifest declarations, strict parsing, pure planning/geometry/safety rules and
''' pixel-buffer comparison for the five headless <c>picture *</c> commands. Runs on both net48 and net10.
''' </summary>
Public Class PictureCliManifestAndPlanTests

    Private Shared ReadOnly PictureVerbs As String() = {
        "picture info", "picture crop", "picture resize", "picture sheet", "picture compare"}

    <Fact>
    Public Sub PictureVerbs_AreDeclaredAsOneshotNeverForwardedLocalVerbsInVersion112()
        Dim manifest As CommandManifest = ViewerCommandTable.Build()
        Assert.Equal("1.14", manifest.CliVersion)
        Assert.Equal("1.12", ViewerCommandTable.PictureSince)

        For Each verb As String In PictureVerbs
            Dim spec As CommandSpec = manifest.Find(verb)
            Assert.NotNull(spec)
            Assert.Equal("oneshot", spec.ColdStart)
            Assert.Equal(CommandForward.Never, spec.Forward)
            Assert.Equal("1.12", spec.Since)
            Assert.True(spec.Idempotent)
            Assert.Null(spec.Remote)
            Assert.NotNull(spec.FindOption("json"))
            Assert.NotNull(spec.FindOption("result"))
            Assert.NotEmpty(spec.Examples)
        Next

        Assert.Equal(CommandRisk.ReadsUserData, manifest.Find("picture info").Risk)
        Assert.Equal(CommandRisk.WritesUserData, manifest.Find("picture crop").Risk)
        Assert.Equal(CommandRisk.WritesUserData, manifest.Find("picture resize").Risk)
        Assert.Equal(CommandRisk.WritesUserData, manifest.Find("picture sheet").Risk)
        Assert.Equal(CommandRisk.WritesUserData, manifest.Find("picture compare").Risk)
    End Sub

    <Fact>
    Public Sub PictureVerbs_ParseValidLinesAndRefuseBadArgumentsWithExit10()
        Dim manifest As CommandManifest = ViewerCommandTable.Build()
        Dim parsed As ParsedCommand = Nothing

        Assert.Null(CommandLineParser.Parse({"picture", "info", "D:\shots", "--width", "1080", "--height", "1920", "--no-alpha"}, manifest, parsed))
        Assert.Equal("picture info", parsed.Spec.Name)
        Assert.True(parsed.Flag("no-alpha"))

        Assert.Null(CommandLineParser.Parse({"picture", "crop", "D:\a.png", "--x", "10", "--y", "20", "--width", "100", "--height", "50", "--scale", "200", "--out", "D:\b.png"}, manifest, parsed))
        Assert.Equal("picture crop", parsed.Spec.Name)
        Assert.Equal("200", parsed.Value("scale"))

        Assert.Null(CommandLineParser.Parse({"picture", "resize", "D:\photos", "--out", "D:\small", "--max-side", "1600", "--format", "jpg"}, manifest, parsed))
        Assert.Equal("picture resize", parsed.Spec.Name)

        Assert.Null(CommandLineParser.Parse({"picture", "sheet", "--in", "D:\a.png", "--in", "D:\b.png", "--out", "D:\sheet.png", "--columns", "2"}, manifest, parsed))
        Assert.Equal("picture sheet", parsed.Spec.Name)
        Assert.Equal(2, parsed.Options("in").Count)

        Assert.Null(CommandLineParser.Parse({"picture", "compare", "D:\before.png", "D:\after.png", "--out", "D:\diff.png", "--tolerance", "3"}, manifest, parsed))
        Assert.Equal("picture compare", parsed.Spec.Name)
        Assert.Equal(2, parsed.Positionals.Count)

        Dim bare As ParseRefusal = CommandLineParser.Parse({"picture"}, manifest, parsed)
        Assert.NotNull(bare)
        Assert.Equal(CommandReasons.UnknownVerb, bare.Reason)
        Assert.Equal(CommandExit.Usage, CommandReasons.ExitOf(bare.Reason))

        Dim badFormat As ParseRefusal = CommandLineParser.Parse({"picture", "resize", "D:\a.png", "--out", "D:\b.svg", "--format", "svg"}, manifest, parsed)
        Assert.NotNull(badFormat)
        Assert.Equal(CommandExit.Usage, CommandReasons.ExitOf(badFormat.Reason))

        Dim missingOut As ParseRefusal = CommandLineParser.Parse({"picture", "sheet", "--in", "D:\a.png"}, manifest, parsed)
        Assert.NotNull(missingOut)
        Assert.Equal("--out", missingOut.Token)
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

    Private Shared Function RunCli(workingDir As String, ParamArray args As String()) As CommandResponse
        Dim parsed As ParsedCommand = Nothing
        Dim refusal As ParseRefusal = CommandLineParser.Parse(args, ViewerCommandTable.Build(), parsed)
        Assert.True(refusal Is Nothing, "parse refused: " & If(refusal Is Nothing, "", refusal.Detail & " " & refusal.Token))
        Return PictureCliRunner.Run(parsed, Guid.NewGuid().ToString("D"), workingDir)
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

            Dim resp As CommandResponse = RunCli(root, "picture", "info", root, "--width", "108", "--height", "192", "--no-alpha")
            Assert.Equal(CommandExit.Done, resp.ExitCode)
            Assert.Equal(3, resp.Data.GetInt("count", 0))
            Assert.False(resp.Data.GetBool("passed", True))
            Assert.Equal(2, resp.Data.GetInt("failedCount", 0))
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
            Dim selfOut As CommandResponse = RunCli(root, "picture", "crop", src, "--x", "10", "--y", "10", "--width", "10", "--height", "10", "--out", src, "--overwrite")
            Assert.Equal(CommandExit.Usage, selfOut.ExitCode)
            Assert.Equal(srcHash, Sha256Hex(src))

            Dim dst As String = Path.Combine(root, "detail.png")
            Dim ok As CommandResponse = RunCli(root, "picture", "crop", src, "--x", "10", "--y", "10", "--width", "15", "--height", "10", "--scale", "200", "--out", dst)
            Assert.Equal(CommandExit.Done, ok.ExitCode)
            Assert.Equal(30, ok.Data.GetInt("width", 0))
            Assert.Equal(20, ok.Data.GetInt("height", 0))
            Assert.Equal(srcHash, Sha256Hex(src))

            ' Refuses existing output without --overwrite.
            Dim existsResp As CommandResponse = RunCli(root, "picture", "crop", src, "--x", "0", "--y", "0", "--width", "10", "--height", "10", "--out", dst)
            Assert.Equal(CommandExit.NotReady, existsResp.ExitCode)
            Assert.Equal(CommandReasons.Exists, existsResp.Reason)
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

            Dim resp As CommandResponse = RunCli(root, "picture", "resize", inDir, "--out", outDir, "--max-side", "80", "--format", "jpg")
            Assert.Equal(CommandExit.Done, resp.ExitCode)
            Assert.Equal(2, resp.Data.GetInt("count", 0))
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
            Dim resp As CommandResponse = RunCli(root, "picture", "sheet", "--in", inDir, "--out", sheetPath, "--cell-width", "120", "--cell-height", "80")
            Assert.Equal(CommandExit.Done, resp.ExitCode)
            Assert.True(File.Exists(sheetPath))
            Assert.Equal(6, resp.Data.GetInt("count", 0))
            Assert.Equal(3, resp.Data.GetInt("columns", 0))
            Assert.Equal(2, resp.Data.GetInt("rows", 0))
            Dim facts As PictureFacts = PictureCliRunner.ReadPictureFacts(sheetPath)
            Assert.Equal(resp.Data.GetInt("width", 0), facts.Width)
            Assert.Equal(resp.Data.GetInt("height", 0), facts.Height)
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

            Dim sameResp As CommandResponse = RunCli(root, "picture", "compare", a, a)
            Assert.Equal(CommandExit.Done, sameResp.ExitCode)
            Assert.True(sameResp.Data.GetBool("same", False))
            Assert.Equal("same", sameResp.Data.GetString("verdict"))

            Dim diffResp As CommandResponse = RunCli(root, "picture", "compare", a, b, "--out", diffOut)
            Assert.Equal(CommandExit.Done, diffResp.ExitCode)
            Assert.False(diffResp.Data.GetBool("same", True))
            Assert.Equal("differ", diffResp.Data.GetString("verdict"))
            Assert.True(File.Exists(diffOut))
            Dim boundsObj As Object = Nothing
            Assert.True(diffResp.Data.TryGet("bounds", boundsObj))
            Dim bounds As JsonObject = DirectCast(boundsObj, JsonObject)
            Assert.Equal(20, bounds.GetInt("x", -1))
            Assert.Equal(15, bounds.GetInt("y", -1))
            Assert.Equal(30, bounds.GetInt("width", -1))
            Assert.Equal(10, bounds.GetInt("height", -1))
        Finally
            Directory.Delete(root, True)
        End Try
    End Sub

End Class
#End If
