#If Not NETFRAMEWORK Then
Option Strict On
Option Explicit On
Option Infer On
Option Compare Binary

Imports System
Imports System.Collections.Generic
Imports System.Drawing
Imports System.Drawing.Drawing2D
Imports System.Drawing.Imaging
Imports System.Drawing.Text
Imports System.Globalization
Imports System.IO
Imports ImageMagick
Imports Sza.AppCommandsKit

' Headless execution of the viewer's five `picture *` commands (FMSWIN-0802):
'   picture info    - facts & optional limit checks for a file or folder
'   picture crop    - cut a rectangle out of a picture (with optional magnification)
'   picture resize  - resize and/or convert a picture or folder without touching originals
'   picture sheet   - combine several pictures side by side with file name captions
'   picture compare - compare two pictures, report diff area/bounds, optionally write diff image
'
' Runs in the started process (`oneshot`, `forward: never`): never touches the single-instance
' mutex, never opens a window, never modifies an original file, and reuses the existing
' MagickReadGate / ImageSignature / AnimationHeader / GifBlockWalker / ModernMagickEncoder seam.
Namespace AppCommands

    Friend Module PictureCliRunner

        Private Const SavedPngExcludedChunks As String = "bKGD,cHRM,gAMA,date,tIME,oFFs,vpAg,caNv"

        Friend Function Run(parsed As AppParsedCommand, requestId As String, workingDir As String) As AppCommandResponse
            If parsed Is Nothing OrElse parsed.Command Is Nothing Then
                Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.[Error], AppCommandsText.ForReason(AppCommandReason.[Error]))
            End If
            Try
                Select Case parsed.Command.Name
                    Case "picture info" : Return RunInfo(parsed, requestId, workingDir)
                    Case "picture crop" : Return RunCrop(parsed, requestId, workingDir)
                    Case "picture resize" : Return RunResize(parsed, requestId, workingDir)
                    Case "picture sheet" : Return RunSheet(parsed, requestId, workingDir)
                    Case "picture compare" : Return RunCompare(parsed, requestId, workingDir)
                    Case Else
                        Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.UnknownVerb, AppCommandsText.ForReason(AppCommandReason.UnknownVerb))
                End Select
            Catch ex As Exception When IsWritePermissionException(ex)
                AppFileLogger.LogException("App command: " & parsed.Command.Name, ex)
                If String.Equals(parsed.Command.Name, "picture info", StringComparison.Ordinal) Then
                    Return ReadPermissionDeniedResponse(requestId)
                End If
                Return WritePermissionDeniedResponse(requestId)
            Catch ex As Exception
                AppFileLogger.LogException("App command: " & parsed.Command.Name, ex)
                Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.[Error], AppCommandsText.ForReason(AppCommandReason.[Error]))
            End Try
        End Function

        ' -----------------------------------------------------------------------------------------
        ' picture info
        ' -----------------------------------------------------------------------------------------

        Friend Function RunInfo(parsed As AppParsedCommand, requestId As String, workingDir As String) As AppCommandResponse
            Dim targetPath As String = Nothing
            If parsed.Values.Count < 1 OrElse Not PictureCliPlan.ResolveLocalPath(workingDir, parsed.Values(0), targetPath) Then
                Return BadArg(requestId, "target")
            End If

            Dim limits As PictureInfoLimits = Nothing
            Dim badOption As String = Nothing
            If Not PictureCliPlan.TryParseInfoLimits(parsed, limits, badOption) Then
                Return BadArg(requestId, badOption)
            End If

            Dim files As New List(Of String)()
            If File.Exists(targetPath) Then
                files.Add(targetPath)
            ElseIf Directory.Exists(targetPath) Then
                Dim collectErr As AppCommandResponse = Nothing
                If Not TryCollectPicturesFromFolder(targetPath, limits.Recursive, files, requestId, collectErr) Then Return collectErr
                If files.Count = 0 Then
                    Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.TargetMissing, AppCommandsText.PictureNoneFound())
                End If
            Else
                Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.TargetMissing, Localization.T("Файл или папка не найдены."))
            End If

            Dim itemObjects As AppJsonValue = AppCommandsProtocol.JsonArr()
            Dim failedObjects As AppJsonValue = AppCommandsProtocol.JsonArr()
            Dim failedNames As New List(Of String)()
            Dim includeChecks As Boolean = limits.HasAnyLimit

            For Each filePath As String In files
                Dim facts As PictureFacts = ReadPictureFacts(filePath)
                Dim violations As List(Of String) = PictureCliPlan.EvaluateLimits(facts, limits)
                itemObjects.Add(facts.ToJson(includeChecks, violations))
                If violations.Count > 0 Then
                    Dim failEntry As AppJsonValue = AppCommandsProtocol.JsonObj()
                    failEntry.Add("path", AppJsonValue.Text(facts.FilePath))
                    failEntry.Add("name", AppJsonValue.Text(facts.Name))
                    failEntry.Add("violations", AppCommandsProtocol.JsonStrings(violations))
                    failedObjects.Add(failEntry)
                    failedNames.Add(facts.Name & " (" & String.Join(", ", violations.ToArray()) & ")")
                End If
            Next

            Dim passed As Boolean = (failedObjects.Items.Count = 0)
            Dim data As AppJsonValue = AppCommandsProtocol.JsonObj()
            data.Add("count", AppJsonValue.Number(CLng(files.Count)))
            data.Add("passed", AppJsonValue.Flag(passed))
            data.Add("failedCount", AppJsonValue.Number(CLng(failedObjects.Items.Count)))
            data.Add("items", itemObjects)
            data.Add("failed", failedObjects)

            Dim message As String
            If files.Count = 1 AndAlso Not includeChecks AndAlso failedObjects.Items.Count = 0 Then
                Dim singleFacts As AppJsonValue = itemObjects.Items(0)
                message = AppCommandsText.PictureInfoSingle(
                    AppCommandsProtocol.GetString(singleFacts, "name"),
                    AppCommandsProtocol.GetInt(singleFacts, "width", 0),
                    AppCommandsProtocol.GetInt(singleFacts, "height", 0),
                    AppCommandsProtocol.GetString(singleFacts, "format"),
                    AppCommandsProtocol.GetBool(singleFacts, "hasAlpha", False),
                    AppCommandsProtocol.GetString(singleFacts, "orientation"),
                    AppCommandsProtocol.GetLong(singleFacts, "bytes", 0L))
            ElseIf passed Then
                message = AppCommandsText.PictureInfoAllPassed(files.Count)
            Else
                Dim preview As String = String.Join("; ", failedNames.GetRange(0, Math.Min(5, failedNames.Count)).ToArray())
                If failedNames.Count > 5 Then preview &= " .."
                message = AppCommandsText.PictureInfoFailed(files.Count, failedObjects.Items.Count, preview)
            End If
            Return AppCommandsProtocol.DoneResponse(requestId, message, data)
        End Function

        Friend Function ReadPictureFacts(filePath As String) As PictureFacts
            Dim facts As New PictureFacts With {
                .FilePath = filePath,
                .Name = Path.GetFileName(filePath)}
            Try
                Dim info As New FileInfo(filePath)
                facts.Bytes = info.Length
                Using stream As New FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite Or FileShare.Delete)
                    Dim container As ImageContainer = MagickReadGate.Sniff(stream)
                    If container = ImageContainer.Unknown Then
                        facts.UnreadableError = "unsupported or unrecognised image format"
                        Return facts
                    End If
                    facts.Format = ContainerName(container)

                    Dim rawW As Integer = 0
                    Dim rawH As Integer = 0
                    Dim frames As Integer = 1
                    Dim hasAlpha As Boolean = False
                    Dim exifOrient As Integer = 1

                    Select Case container
                        Case ImageContainer.Png
                            Dim pngHeader As AnimationHeaderInfo = AnimationHeader.ReadPng(stream)
                            If pngHeader IsNot Nothing Then
                                rawW = pngHeader.Width
                                rawH = pngHeader.Height
                                frames = Math.Max(1, pngHeader.Frames)
                                hasAlpha = pngHeader.HasAlpha
                            End If
                            Dim pngOrient As Integer = TryPingOrientation(stream, container)
                            If pngOrient >= 1 AndAlso pngOrient <= 8 Then exifOrient = pngOrient
                            If rawW <= 0 OrElse rawH <= 0 Then
                                If Not TryPingBasic(stream, container, rawW, rawH, hasAlpha, exifOrient) Then
                                    facts.UnreadableError = "unreadable PNG header"
                                    Return facts
                                End If
                            End If
                        Case ImageContainer.Webp
                            Dim webpHeader As AnimationHeaderInfo = AnimationHeader.ReadWebp(stream)
                            If webpHeader IsNot Nothing Then
                                rawW = webpHeader.Width
                                rawH = webpHeader.Height
                                frames = Math.Max(1, webpHeader.Frames)
                                hasAlpha = webpHeader.HasAlpha
                            End If
                            exifOrient = ReadWebpExifOrientation(stream)
                            If rawW <= 0 OrElse rawH <= 0 Then
                                If Not TryPingBasic(stream, container, rawW, rawH, hasAlpha, exifOrient) Then
                                    facts.UnreadableError = "unreadable WebP header"
                                    Return facts
                                End If
                            End If
                        Case ImageContainer.Gif
                            stream.Position = 0
                            Dim gif As GifWalkResult = GifBlockWalker.Walk(stream)
                            stream.Position = 0
                            If gif.IsGif AndAlso gif.Width > 0 AndAlso gif.Height > 0 Then
                                rawW = gif.Width
                                rawH = gif.Height
                                frames = Math.Max(1, gif.Frames)
                            End If
                            Dim pingW As Integer = 0, pingH As Integer = 0, pingOrient As Integer = 1
                            TryPingBasic(stream, container, pingW, pingH, hasAlpha, pingOrient)
                            If rawW <= 0 OrElse rawH <= 0 Then
                                rawW = pingW
                                rawH = pingH
                            End If
                            If rawW <= 0 OrElse rawH <= 0 Then
                                facts.UnreadableError = "unreadable GIF header"
                                Return facts
                            End If
                        Case ImageContainer.Jpeg
                            If Not TryPingBasic(stream, container, rawW, rawH, hasAlpha, exifOrient) Then
                                facts.UnreadableError = "unreadable JPEG header"
                                Return facts
                            End If
                            hasAlpha = False
                        Case Else
                            Dim allHeaders As List(Of IMagickImageInfo) = MagickReadGate.PingAll(stream, container)
                            If allHeaders.Count > 0 Then
                                frames = If(container = ImageContainer.Avif OrElse container = ImageContainer.Heif, 1, allHeaders.Count)
                            End If
                            If Not TryPingBasic(stream, container, rawW, rawH, hasAlpha, exifOrient) Then
                                facts.UnreadableError = "unreadable image header"
                                Return facts
                            End If
                    End Select

                    exifOrient = PictureCliPlan.NormalizeExifOrientation(exifOrient)
                    facts.RawWidth = rawW
                    facts.RawHeight = rawH
                    If PictureCliPlan.SwapsDimensions(exifOrient) Then
                        facts.Width = rawH
                        facts.Height = rawW
                    Else
                        facts.Width = rawW
                        facts.Height = rawH
                    End If
                    facts.HasAlpha = hasAlpha
                    facts.ExifOrientation = exifOrient
                    facts.Orientation = PictureCliPlan.OrientationName(exifOrient)
                    facts.Frames = Math.Max(1, frames)
                End Using
            Catch ex As Exception
                facts.UnreadableError = "failed to read picture: " & ex.GetType().Name
            End Try
            Return facts
        End Function

        ' -----------------------------------------------------------------------------------------
        ' picture crop
        ' -----------------------------------------------------------------------------------------

        Friend Function RunCrop(parsed As AppParsedCommand, requestId As String, workingDir As String) As AppCommandResponse
            Dim inputPath As String = Nothing
            If parsed.Values.Count < 1 OrElse Not PictureCliPlan.ResolveLocalPath(workingDir, parsed.Values(0), inputPath) Then
                Return BadArg(requestId, "input")
            End If
            Dim outPath As String = Nothing
            If Not PictureCliPlan.ResolveLocalPath(workingDir, parsed.Value("out"), outPath) Then
                Return BadArg(requestId, "--out")
            End If

            Dim spec As PictureCropSpec = Nothing
            Dim badOption As String = Nothing
            If Not PictureCliPlan.TryParseCropSpec(parsed, spec, badOption) Then
                Return BadArg(requestId, badOption)
            End If

            Dim outExt As String = Path.GetExtension(outPath).ToLowerInvariant()
            If Not PictureCliPlan.IsWritableExtension(outPath) Then
                Return BadArg(requestId, "--out")
            End If
            If PictureCliPlan.SamePath(inputPath, outPath) Then
                Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.BadArgument, AppCommandsText.PictureOriginalProtected())
            End If
            If Not File.Exists(inputPath) Then
                Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.TargetMissing, Localization.T("Файл или папка не найдены."))
            End If

            Dim preflight As AppCommandResponse = CheckSingleOutputTarget(outPath, spec.Overwrite, requestId)
            If preflight IsNot Nothing Then Return preflight

            Dim donor As ModernMagickEncoder.DonorMetadata = ReadDonorSafe(inputPath)
            Dim loadError As AppCommandResponse = Nothing
            Using img As MagickImage = LoadUprightImage(inputPath, requestId, loadError)
                If img Is Nothing Then Return loadError

                Dim cropX As Integer, cropY As Integer, cropW As Integer, cropH As Integer
                If Not PictureCliPlan.TryComputeCropWindow(CInt(img.Width), CInt(img.Height),
                                                           spec.X, spec.Y, spec.Width, spec.Height,
                                                           cropX, cropY, cropW, cropH) Then
                    Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.BadArgument, AppCommandsText.PictureCropOutOfBounds())
                End If

                Dim outW As Integer, outH As Integer
                If Not PictureCliPlan.ComputeMagnifiedSize(cropW, cropH, spec.ScalePercent, outW, outH) Then
                    Return BadArg(requestId, "--scale")
                End If
                If Not DecodeBudget.IsWithinBudget(outW, outH, 1) Then
                    Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.NoSpace, AppCommandsText.ForReason(AppCommandReason.NoSpace))
                End If

                img.Crop(New MagickGeometry(cropX, cropY, CUInt(cropW), CUInt(cropH)))
                img.ResetPage()
                If outW <> cropW OrElse outH <> cropH Then
                    Dim geo As New MagickGeometry(CUInt(outW), CUInt(outH)) With {.IgnoreAspectRatio = True}
                    img.Resize(geo, FilterType.Lanczos)
                End If

                ApplyUprightDonorMetadata(img, donor, CInt(img.Width), CInt(img.Height))
                Dim encoded As Byte() = EncodeMagickImage(img, outExt, spec.Quality, spec.HasQuality)
                Dim writeFailure As AppCommandResponse = WriteOutputBytes(outPath, encoded, spec.Overwrite, requestId)
                If writeFailure IsNot Nothing Then Return writeFailure

                Dim data As AppJsonValue = AppCommandsProtocol.JsonObj()
                data.Add("out", AppJsonValue.Text(outPath))
                data.Add("width", AppJsonValue.Number(CLng(img.Width)))
                data.Add("height", AppJsonValue.Number(CLng(img.Height)))
                data.Add("format", AppJsonValue.Text(PictureCliPlan.FormatForExtension(outExt)))
                data.Add("bytes", AppJsonValue.Number(CLng(encoded.Length)))
                Return AppCommandsProtocol.DoneResponse(requestId, AppCommandsText.PictureSaved(Path.GetFileName(outPath), CInt(img.Width), CInt(img.Height)), data)
            End Using
        End Function

        ' -----------------------------------------------------------------------------------------
        ' picture resize
        ' -----------------------------------------------------------------------------------------

        Friend Function RunResize(parsed As AppParsedCommand, requestId As String, workingDir As String) As AppCommandResponse
            Dim inputPath As String = Nothing
            If parsed.Values.Count < 1 OrElse Not PictureCliPlan.ResolveLocalPath(workingDir, parsed.Values(0), inputPath) Then
                Return BadArg(requestId, "input")
            End If
            Dim outPath As String = Nothing
            If Not PictureCliPlan.ResolveLocalPath(workingDir, parsed.Value("out"), outPath) Then
                Return BadArg(requestId, "--out")
            End If

            Dim spec As PictureResizeSpec = Nothing
            Dim badOption As String = Nothing
            If Not PictureCliPlan.TryParseResizeSpec(parsed, spec, badOption) Then
                Return BadArg(requestId, badOption)
            End If

            If File.Exists(inputPath) Then
                Return RunResizeSingle(inputPath, outPath, spec, requestId)
            ElseIf Directory.Exists(inputPath) Then
                Return RunResizeFolder(inputPath, outPath, spec, requestId)
            Else
                Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.TargetMissing, Localization.T("Файл или папка не найдены."))
            End If
        End Function

        Private Function RunResizeSingle(inputPath As String, outPath As String, spec As PictureResizeSpec, requestId As String) As AppCommandResponse
            Dim finalOut As String = outPath
            Dim outExt As String
            If Directory.Exists(outPath) OrElse outPath.EndsWith("\"c) OrElse outPath.EndsWith("/"c) Then
                Dim folder As String = outPath.TrimEnd("\"c, "/"c)
                If folder.Length = 2 AndAlso folder(1) = ":"c Then folder &= "\"
                If Not Directory.Exists(folder) Then
                    Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.TargetMissing, Localization.T("Файл или папка не найдены."))
                End If
                outExt = ResolveSingleOutputExtension(inputPath, Nothing, spec.Format)
                finalOut = Path.Combine(folder, Path.GetFileNameWithoutExtension(inputPath) & outExt)
            Else
                outExt = ResolveSingleOutputExtension(inputPath, outPath, spec.Format)
                If String.IsNullOrEmpty(outExt) Then Return BadArg(requestId, "--out")
                If Not String.IsNullOrEmpty(spec.Format) AndAlso
                   Not String.Equals(Path.GetExtension(finalOut), outExt, StringComparison.OrdinalIgnoreCase) AndAlso
                   Not String.Equals(PictureCliPlan.NormalizeFormatName(PictureCliPlan.FormatForExtension(Path.GetExtension(finalOut))),
                                     PictureCliPlan.NormalizeFormatName(spec.Format), StringComparison.Ordinal) Then
                    Return BadArg(requestId, "--format")
                End If
            End If

            If PictureCliPlan.SamePath(inputPath, finalOut) Then
                Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.BadArgument, AppCommandsText.PictureOriginalProtected())
            End If
            Dim preflight As AppCommandResponse = CheckSingleOutputTarget(finalOut, spec.Overwrite, requestId)
            If preflight IsNot Nothing Then Return preflight

            Dim writtenItem As AppJsonValue = Nothing
            Dim itemError As AppCommandResponse = ResizeOneFile(inputPath, finalOut, outExt, spec, requestId, writtenItem)
            If itemError IsNot Nothing Then Return itemError

            Dim items As AppJsonValue = AppCommandsProtocol.JsonArr()
            items.Add(writtenItem)
            Dim data As AppJsonValue = AppCommandsProtocol.JsonObj()
            data.Add("count", AppJsonValue.Number(1L))
            data.Add("out", AppJsonValue.Text(finalOut))
            data.Add("width", AppJsonValue.Number(CLng(AppCommandsProtocol.GetInt(writtenItem, "width", 0))))
            data.Add("height", AppJsonValue.Number(CLng(AppCommandsProtocol.GetInt(writtenItem, "height", 0))))
            data.Add("format", AppJsonValue.Text(AppCommandsProtocol.GetString(writtenItem, "format")))
            data.Add("bytes", AppJsonValue.Number(AppCommandsProtocol.GetLong(writtenItem, "bytes", 0L)))
            data.Add("items", items)
            Return AppCommandsProtocol.DoneResponse(requestId,
                AppCommandsText.PictureSaved(Path.GetFileName(finalOut), AppCommandsProtocol.GetInt(writtenItem, "width", 0), AppCommandsProtocol.GetInt(writtenItem, "height", 0)),
                data)
        End Function

        Private Function RunResizeFolder(inputDir As String, outDir As String, spec As PictureResizeSpec, requestId As String) As AppCommandResponse
            If File.Exists(outDir) Then Return BadArg(requestId, "--out")

            Dim sources As New List(Of String)()
            Dim collectErr As AppCommandResponse = Nothing
            If Not TryCollectPicturesFromFolder(inputDir, spec.Recursive, sources, requestId, collectErr) Then Return collectErr
            If sources.Count = 0 Then
                Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.TargetMissing, AppCommandsText.PictureNoneFound())
            End If

            Dim plan As List(Of BatchResizeItem) = Nothing
            Dim collision As String = Nothing
            If Not PictureCliPlan.BuildBatchResizePlan(inputDir, outDir, sources, spec.Format, plan, collision) Then
                Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.BadArgument, AppCommandsText.PictureOriginalProtected())
            End If

            ' Pre-flight every destination before writing a single file so refused runs leave no partial output.
            Dim outParent As String = Path.GetDirectoryName(outDir.TrimEnd("\"c, "/"c))
            If Not Directory.Exists(outDir) AndAlso Not String.IsNullOrEmpty(outParent) AndAlso Not Directory.Exists(outParent) Then
                Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.TargetMissing, Localization.T("Файл или папка не найдены."))
            End If
            If Not spec.Overwrite Then
                For Each item As BatchResizeItem In plan
                    If File.Exists(item.OutputPath) Then
                        Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.Exists, AppCommandsText.ForReason(AppCommandReason.Exists))
                    End If
                Next
            End If

            ' Ensure output root (and mirrored subfolders for --recursive) exist once pre-flight has passed.
            Dim rootDirErr As AppCommandResponse = EnsureOutputDirectory(outDir, requestId)
            If rootDirErr IsNot Nothing Then Return rootDirErr
            Dim resultItems As AppJsonValue = AppCommandsProtocol.JsonArr()
            For Each item As BatchResizeItem In plan
                Dim dir As String = Path.GetDirectoryName(item.OutputPath)
                Dim subDirErr As AppCommandResponse = EnsureOutputDirectory(dir, requestId)
                If subDirErr IsNot Nothing Then Return subDirErr
                Dim writtenObj As AppJsonValue = Nothing
                Dim itemErr As AppCommandResponse = ResizeOneFile(item.SourcePath, item.OutputPath, item.OutputExtension, spec, requestId, writtenObj)
                If itemErr IsNot Nothing Then Return itemErr
                resultItems.Add(writtenObj)
            Next

            Dim data As AppJsonValue = AppCommandsProtocol.JsonObj()
            data.Add("count", AppJsonValue.Number(CLng(resultItems.Items.Count)))
            data.Add("out", AppJsonValue.Text(outDir))
            data.Add("items", resultItems)
            Return AppCommandsProtocol.DoneResponse(requestId, AppCommandsText.PictureResizedBatch(resultItems.Items.Count), data)
        End Function

        Private Function ResizeOneFile(inputPath As String, outPath As String, outExt As String, spec As PictureResizeSpec,
                                       requestId As String, ByRef itemJson As AppJsonValue) As AppCommandResponse
            itemJson = Nothing
            Dim donor As ModernMagickEncoder.DonorMetadata = ReadDonorSafe(inputPath)
            Dim loadError As AppCommandResponse = Nothing
            Using img As MagickImage = LoadUprightImage(inputPath, requestId, loadError)
                If img Is Nothing Then Return loadError

                Dim srcW As Integer = CInt(img.Width)
                Dim srcH As Integer = CInt(img.Height)
                Dim dstW As Integer, dstH As Integer
                If Not PictureCliPlan.ComputeResizeDimensions(srcW, srcH, spec, dstW, dstH) Then
                    Return BadArg(requestId, "--max-side")
                End If
                If Not DecodeBudget.IsWithinBudget(dstW, dstH, 1) Then
                    Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.NoSpace, AppCommandsText.ForReason(AppCommandReason.NoSpace))
                End If
                If dstW <> srcW OrElse dstH <> srcH Then
                    Dim geo As New MagickGeometry(CUInt(dstW), CUInt(dstH)) With {.IgnoreAspectRatio = True}
                    img.Resize(geo, FilterType.Lanczos)
                End If

                ApplyUprightDonorMetadata(img, donor, CInt(img.Width), CInt(img.Height))
                Dim encoded As Byte() = EncodeMagickImage(img, outExt, spec.Quality, spec.HasQuality)
                Dim writeFailure As AppCommandResponse = WriteOutputBytes(outPath, encoded, spec.Overwrite, requestId)
                If writeFailure IsNot Nothing Then Return writeFailure

                Dim obj As AppJsonValue = AppCommandsProtocol.JsonObj()
                obj.Add("input", AppJsonValue.Text(inputPath))
                obj.Add("out", AppJsonValue.Text(outPath))
                obj.Add("width", AppJsonValue.Number(CLng(img.Width)))
                obj.Add("height", AppJsonValue.Number(CLng(img.Height)))
                obj.Add("format", AppJsonValue.Text(PictureCliPlan.FormatForExtension(outExt)))
                obj.Add("bytes", AppJsonValue.Number(CLng(encoded.Length)))
                itemJson = obj
                Return Nothing
            End Using
        End Function

        ' -----------------------------------------------------------------------------------------
        ' picture sheet
        ' -----------------------------------------------------------------------------------------

        Friend Function RunSheet(parsed As AppParsedCommand, requestId As String, workingDir As String) As AppCommandResponse
            Dim rawInputs As IReadOnlyList(Of String) = Nothing
            If Not parsed.Options.TryGetValue("in", rawInputs) OrElse rawInputs.Count = 0 Then
                Return BadArg(requestId, "--in")
            End If
            Dim outPath As String = Nothing
            If Not PictureCliPlan.ResolveLocalPath(workingDir, parsed.Value("out"), outPath) Then
                Return BadArg(requestId, "--out")
            End If
            If Not PictureCliPlan.IsWritableExtension(outPath) Then
                Return BadArg(requestId, "--out")
            End If

            Dim spec As PictureSheetSpec = Nothing
            Dim badOption As String = Nothing
            If Not PictureCliPlan.TryParseSheetSpec(parsed, spec, badOption) Then
                Return BadArg(requestId, badOption)
            End If

            Dim files As New List(Of String)()
            For Each rawIn As String In rawInputs
                Dim resolved As String = Nothing
                If Not PictureCliPlan.ResolveLocalPath(workingDir, rawIn, resolved) Then
                    Return BadArg(requestId, "--in")
                End If
                If File.Exists(resolved) Then
                    files.Add(resolved)
                ElseIf Directory.Exists(resolved) Then
                    Dim collectErr As AppCommandResponse = Nothing
                    If Not TryCollectPicturesFromFolder(resolved, False, files, requestId, collectErr) Then Return collectErr
                Else
                    Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.TargetMissing, Localization.T("Файл или папка не найдены."))
                End If
            Next
            If files.Count = 0 Then
                Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.TargetMissing, AppCommandsText.PictureNoneFound())
            End If
            For Each src As String In files
                If PictureCliPlan.SamePath(src, outPath) Then
                    Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.BadArgument, AppCommandsText.PictureOriginalProtected())
                End If
            Next

            Dim preflight As AppCommandResponse = CheckSingleOutputTarget(outPath, spec.Overwrite, requestId)
            If preflight IsNot Nothing Then Return preflight

            Dim sizes As New List(Of KeyValuePair(Of Integer, Integer))()
            Dim captions As New List(Of String)()
            For Each src As String In files
                Dim facts As PictureFacts = ReadPictureFacts(src)
                If Not String.IsNullOrEmpty(facts.UnreadableError) OrElse facts.Width <= 0 OrElse facts.Height <= 0 Then
                    Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.[Error], AppCommandsText.PictureUnreadable(facts.Name))
                End If
                sizes.Add(New KeyValuePair(Of Integer, Integer)(facts.Width, facts.Height))
                captions.Add(facts.Name)
            Next

            Dim layout As SheetLayout = PictureCliPlan.ComputeSheetLayout(sizes, captions, spec)
            If layout Is Nothing Then
                Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.NoSpace, AppCommandsText.ForReason(AppCommandReason.NoSpace))
            End If

            Dim outExt As String = Path.GetExtension(outPath).ToLowerInvariant()
            Dim bgColor As Color = ResolveSheetBackground(spec.Background, outExt)
            Dim inkColor As Color = If(spec.Background = "black", Color.FromArgb(240, 240, 240), Color.FromArgb(26, 26, 26))
            Dim borderColor As Color = If(spec.Background = "black", Color.FromArgb(90, 90, 90), Color.FromArgb(196, 196, 196))

            Dim encoded As Byte()
            Using canvas As New Bitmap(layout.CanvasWidth, layout.CanvasHeight, PixelFormat.Format32bppArgb)
                Using g As Graphics = Graphics.FromImage(canvas)
                    g.CompositingMode = CompositingMode.SourceOver
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic
                    g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit
                    g.Clear(bgColor)

                    Using borderPen As New Pen(borderColor, 1.0F)
                        Using inkBrush As New SolidBrush(inkColor)
                            Using captionFont As New Font("Segoe UI", 13.0F, FontStyle.Regular, GraphicsUnit.Pixel)
                                Using captionFmt As New StringFormat()
                                    captionFmt.Alignment = StringAlignment.Center
                                    captionFmt.LineAlignment = StringAlignment.Center
                                    captionFmt.FormatFlags = StringFormatFlags.NoWrap
                                    captionFmt.Trimming = StringTrimming.EllipsisCharacter

                                    For Each tile As SheetTileLayout In layout.Tiles
                                        Dim srcPath As String = files(tile.Index)
                                        Dim loadError As AppCommandResponse = Nothing
                                        Using img As MagickImage = LoadUprightImage(srcPath, requestId, loadError)
                                            If img Is Nothing Then Return loadError
                                            If CInt(img.Width) <> tile.ImageWidth OrElse CInt(img.Height) <> tile.ImageHeight Then
                                                Dim geo As New MagickGeometry(CUInt(tile.ImageWidth), CUInt(tile.ImageHeight)) With {.IgnoreAspectRatio = True}
                                                img.Resize(geo, FilterType.Lanczos)
                                            End If
                                            Using tileBmp As Bitmap = MagickToBitmap(img)
                                                g.DrawImage(tileBmp, New Rectangle(tile.ImageX, tile.ImageY, tile.ImageWidth, tile.ImageHeight))
                                            End Using
                                        End Using
                                        g.DrawRectangle(borderPen, tile.ImageX, tile.ImageY, Math.Max(1, tile.ImageWidth - 1), Math.Max(1, tile.ImageHeight - 1))

                                        If spec.IncludeCaption AndAlso tile.CaptionHeight > 0 Then
                                            Dim textRect As New RectangleF(tile.CaptionX, tile.CaptionY + 2, tile.CaptionWidth, Math.Max(1, tile.CaptionHeight - 2))
                                            g.DrawString(tile.CaptionText, captionFont, inkBrush, textRect, captionFmt)
                                        End If
                                    Next
                                End Using
                            End Using
                        End Using
                    End Using
                End Using

                Using ms As New MemoryStream()
                    ImageEncoderProvider.Current.EncodeToStream(canvas, ms, outExt, Nothing, ExifOrientationPolicy.PixelsAreUpright)
                    encoded = ms.ToArray()
                End Using
            End Using

            Dim writeFailure As AppCommandResponse = WriteOutputBytes(outPath, encoded, spec.Overwrite, requestId)
            If writeFailure IsNot Nothing Then Return writeFailure

            Dim drawnCaptions As New List(Of String)()
            For Each tile As SheetTileLayout In layout.Tiles
                drawnCaptions.Add(tile.CaptionText)
            Next
            Dim data As AppJsonValue = AppCommandsProtocol.JsonObj()
            data.Add("out", AppJsonValue.Text(outPath))
            data.Add("width", AppJsonValue.Number(CLng(layout.CanvasWidth)))
            data.Add("height", AppJsonValue.Number(CLng(layout.CanvasHeight)))
            data.Add("columns", AppJsonValue.Number(CLng(layout.Columns)))
            data.Add("rows", AppJsonValue.Number(CLng(layout.Rows)))
            data.Add("count", AppJsonValue.Number(CLng(layout.Tiles.Count)))
            data.Add("captions", AppCommandsProtocol.JsonStrings(drawnCaptions))
            data.Add("bytes", AppJsonValue.Number(CLng(encoded.Length)))
            Return AppCommandsProtocol.DoneResponse(requestId,
                AppCommandsText.PictureSheetSaved(Path.GetFileName(outPath), layout.Tiles.Count, layout.CanvasWidth, layout.CanvasHeight),
                data)
        End Function

        ' -----------------------------------------------------------------------------------------
        ' picture compare (Phase 2)
        ' -----------------------------------------------------------------------------------------

        Friend Function RunCompare(parsed As AppParsedCommand, requestId As String, workingDir As String) As AppCommandResponse
            Dim firstPath As String = Nothing
            Dim secondPath As String = Nothing
            If parsed.Values.Count < 2 OrElse Not PictureCliPlan.ResolveLocalPath(workingDir, parsed.Values(0), firstPath) Then
                Return BadArg(requestId, "first")
            End If
            If Not PictureCliPlan.ResolveLocalPath(workingDir, parsed.Values(1), secondPath) Then
                Return BadArg(requestId, "second")
            End If

            Dim spec As PictureCompareSpec = Nothing
            Dim badOption As String = Nothing
            If Not PictureCliPlan.TryParseCompareSpec(parsed, spec, badOption) Then
                Return BadArg(requestId, badOption)
            End If

            Dim outPath As String = Nothing
            Dim outExt As String = String.Empty
            If parsed.Has("out") Then
                If Not PictureCliPlan.ResolveLocalPath(workingDir, parsed.Value("out"), outPath) Then
                    Return BadArg(requestId, "--out")
                End If
                If Not PictureCliPlan.IsWritableExtension(outPath) Then
                    Return BadArg(requestId, "--out")
                End If
                If PictureCliPlan.SamePath(firstPath, outPath) OrElse PictureCliPlan.SamePath(secondPath, outPath) Then
                    Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.BadArgument, AppCommandsText.PictureOriginalProtected())
                End If
                outExt = Path.GetExtension(outPath).ToLowerInvariant()
            End If

            If Not File.Exists(firstPath) OrElse Not File.Exists(secondPath) Then
                Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.TargetMissing, Localization.T("Файл или папка не найдены."))
            End If
            If outPath IsNot Nothing Then
                Dim preflight As AppCommandResponse = CheckSingleOutputTarget(outPath, spec.Overwrite, requestId)
                If preflight IsNot Nothing Then Return preflight
            End If

            Dim loadError As AppCommandResponse = Nothing
            Dim firstBgra As Byte()
            Dim w1 As Integer, h1 As Integer
            Using img1 As MagickImage = LoadUprightImage(firstPath, requestId, loadError)
                If img1 Is Nothing Then Return loadError
                w1 = CInt(img1.Width)
                h1 = CInt(img1.Height)
                firstBgra = ExtractBgra(img1)
            End Using

            Dim secondBgra As Byte()
            Dim w2 As Integer, h2 As Integer
            Using img2 As MagickImage = LoadUprightImage(secondPath, requestId, loadError)
                If img2 Is Nothing Then Return loadError
                w2 = CInt(img2.Width)
                h2 = CInt(img2.Height)
                secondBgra = ExtractBgra(img2)
            End Using

            Dim maxW As Integer = Math.Max(w1, w2)
            Dim maxH As Integer = Math.Max(h1, h2)
            If Not DecodeBudget.IsWithinBudget(maxW, maxH, 1) Then
                Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.NoSpace, AppCommandsText.ForReason(AppCommandReason.NoSpace))
            End If

            Dim result As PictureCompareResult = PictureCliPlan.CompareBgraBuffers(
                firstBgra, w1, h1, secondBgra, w2, h2, spec.Tolerance, buildDiffImage:=outPath IsNot Nothing)

            Dim writtenBytes As Long = 0
            If outPath IsNot Nothing AndAlso result.DiffBgra IsNot Nothing Then
                Dim encoded As Byte()
                Using diffImg As New MagickImage()
                    diffImg.ReadPixels(result.DiffBgra, New PixelReadSettings(CUInt(result.DiffWidth), CUInt(result.DiffHeight), StorageType.Char, PixelMapping.BGRA))
                    diffImg.Alpha(AlphaAction.Off)
                    encoded = EncodeMagickImage(diffImg, outExt, PictureCliPlan.DefaultJpegQuality, False)
                End Using
                Dim writeFailure As AppCommandResponse = WriteOutputBytes(outPath, encoded, spec.Overwrite, requestId)
                If writeFailure IsNot Nothing Then Return writeFailure
                writtenBytes = encoded.Length
            End If

            Dim data As AppJsonValue = AppCommandsProtocol.JsonObj()
            data.Add("same", AppJsonValue.Flag(result.Same))
            data.Add("verdict", AppJsonValue.Text(result.Verdict))
            data.Add("sameSize", AppJsonValue.Flag(result.SameSize))
            data.Add("firstWidth", AppJsonValue.Number(CLng(result.FirstWidth)))
            data.Add("firstHeight", AppJsonValue.Number(CLng(result.FirstHeight)))
            data.Add("secondWidth", AppJsonValue.Number(CLng(result.SecondWidth)))
            data.Add("secondHeight", AppJsonValue.Number(CLng(result.SecondHeight)))
            data.Add("diffPixels", AppJsonValue.Number(result.DiffPixels))
            data.Add("totalPixels", AppJsonValue.Number(result.TotalPixels))
            data.Add("diffPercent", AppJsonValue.Number(result.DiffPercent))
            data.Add("bounds", If(result.Bounds IsNot Nothing, result.Bounds.ToJson(), AppJsonValue.Null))
            If outPath IsNot Nothing Then
                data.Add("out", AppJsonValue.Text(outPath))
                data.Add("bytes", AppJsonValue.Number(writtenBytes))
            End If

            Dim message As String
            If result.Same Then
                message = AppCommandsText.PictureCompareSame()
            Else
                Dim areaText As String = String.Format(CultureInfo.InvariantCulture, "{0},{1} {2}x{3}",
                    result.Bounds.X, result.Bounds.Y, result.Bounds.Width, result.Bounds.Height)
                message = AppCommandsText.PictureCompareDiffer(
                    result.DiffPercent.ToString("0.##", CultureInfo.InvariantCulture), areaText)
            End If
            Return AppCommandsProtocol.DoneResponse(requestId, message, data)
        End Function

        ' -----------------------------------------------------------------------------------------
        ' Shared helpers
        ' -----------------------------------------------------------------------------------------

        Private Function BadArg(requestId As String, token As String) As AppCommandResponse
            Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.BadArgument, AppCommandsText.ForRefusal(
                AppCommandRefusal.ForHost(AppCommandReason.BadArgument, AppCommandsProtocol.DetailBadValue, token, Nothing, AppExitCode.Usage)))
        End Function

        Private Function CheckSingleOutputTarget(outPath As String, overwrite As Boolean, requestId As String) As AppCommandResponse
            Dim folder As String = Path.GetDirectoryName(outPath)
            If String.IsNullOrEmpty(folder) OrElse Not Directory.Exists(folder) Then
                Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.TargetMissing, Localization.T("Файл или папка не найдены."))
            End If
            If Not overwrite AndAlso File.Exists(outPath) Then
                Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.Exists, AppCommandsText.ForReason(AppCommandReason.Exists))
            End If
            Return Nothing
        End Function

        Friend Function IsWritePermissionException(ex As Exception) As Boolean
            If ex Is Nothing Then Return False
            If TypeOf ex Is UnauthorizedAccessException Then Return True
            If TypeOf ex Is IOException Then
                If (ex.HResult And &HFFFF0000) = &H80070000 Then
                    Dim code As Integer = ex.HResult And &HFFFF
                    Return code = 5 OrElse code = 19 ' ERROR_ACCESS_DENIED or ERROR_WRITE_PROTECT
                End If
            End If
            Return False
        End Function

        Friend Function WritePermissionDeniedResponse(requestId As String) As AppCommandResponse
            Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.[Error], AppCommandsText.PictureWriteDenied())
        End Function

        Friend Function ReadPermissionDeniedResponse(requestId As String) As AppCommandResponse
            Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.[Error], AppCommandsText.PictureReadDenied())
        End Function

        Friend Function EnsureOutputDirectory(dirPath As String, requestId As String) As AppCommandResponse
            If String.IsNullOrEmpty(dirPath) Then Return Nothing
            Try
                If Not Directory.Exists(dirPath) Then Directory.CreateDirectory(dirPath)
                Return Nothing
            Catch ex As Exception When IsWritePermissionException(ex)
                AppFileLogger.LogException("App command picture write", ex)
                Return WritePermissionDeniedResponse(requestId)
            Catch ex As DirectoryNotFoundException
                Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.TargetMissing, Localization.T("Файл или папка не найдены."))
            Catch ex As IOException When ViewerNavigation.IsDiskFullHResult(ex.HResult)
                Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.NoSpace, AppCommandsText.ForReason(AppCommandReason.NoSpace))
            Catch ex As IOException
                AppFileLogger.LogException("App command picture write", ex)
                Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.[Error], AppCommandsText.ForReason(AppCommandReason.[Error]))
            End Try
        End Function

        Friend Function TryCollectPicturesFromFolder(folderPath As String, recursive As Boolean, target As List(Of String),
                                                     requestId As String, ByRef errorResponse As AppCommandResponse) As Boolean
            errorResponse = Nothing
            Try
                CollectPicturesFromFolder(folderPath, recursive, target)
                Return True
            Catch ex As UnauthorizedAccessException
                AppFileLogger.LogException("App command picture read", ex)
                errorResponse = ReadPermissionDeniedResponse(requestId)
                Return False
            End Try
        End Function

        Friend Function WriteOutputBytes(outPath As String, bytes As Byte(), overwrite As Boolean, requestId As String) As AppCommandResponse
            Try
                If Not CommandFiles.TryWriteOut(outPath, bytes, overwrite) Then
                    Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.Exists, AppCommandsText.ForReason(AppCommandReason.Exists))
                End If
                Return Nothing
            Catch ex As DirectoryNotFoundException
                Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.TargetMissing, Localization.T("Файл или папка не найдены."))
            Catch ex As Exception When IsWritePermissionException(ex)
                AppFileLogger.LogException("App command picture write", ex)
                Return WritePermissionDeniedResponse(requestId)
            Catch ex As IOException When ViewerNavigation.IsDiskFullHResult(ex.HResult)
                Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.NoSpace, AppCommandsText.ForReason(AppCommandReason.NoSpace))
            Catch ex As IOException
                AppFileLogger.LogException("App command picture write", ex)
                Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.[Error], AppCommandsText.ForReason(AppCommandReason.[Error]))
            End Try
        End Function

        Private Sub CollectPicturesFromFolder(folderPath As String, recursive As Boolean, target As List(Of String))
            Dim option_ As SearchOption = If(recursive, SearchOption.AllDirectories, SearchOption.TopDirectoryOnly)
            Dim found As New List(Of String)()
            For Each entry As String In Directory.GetFiles(folderPath, "*", option_)
                If PictureCliPlan.IsReadableExtension(entry) Then found.Add(entry)
            Next
            found.Sort(StringComparer.OrdinalIgnoreCase)
            target.AddRange(found)
        End Sub

        Private Function LoadUprightImage(filePath As String, requestId As String, ByRef errorResponse As AppCommandResponse) As MagickImage
            errorResponse = Nothing
            Dim facts As PictureFacts = ReadPictureFacts(filePath)
            If Not String.IsNullOrEmpty(facts.UnreadableError) OrElse facts.RawWidth <= 0 OrElse facts.RawHeight <= 0 Then
                errorResponse = AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.[Error], AppCommandsText.PictureUnreadable(Path.GetFileName(filePath)))
                Return Nothing
            End If
            If Not DecodeBudget.IsWithinBudget(facts.RawWidth, facts.RawHeight, 1) Then
                errorResponse = AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.NoSpace, AppCommandsText.ForReason(AppCommandReason.NoSpace))
                Return Nothing
            End If

            Try
                Using stream As New FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite Or FileShare.Delete)
                    Dim container As ImageContainer = MagickReadGate.Sniff(stream)
                    If container = ImageContainer.Unknown Then
                        errorResponse = AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.[Error], AppCommandsText.PictureUnreadable(Path.GetFileName(filePath)))
                        Return Nothing
                    End If
                    Dim img As MagickImage = MagickReadGate.ReadFirstFrame(stream, container)
                    img.AutoOrient()
                    img.ResetPage()
                    Return img
                End Using
            Catch ex As UnauthorizedAccessException
                AppFileLogger.LogException("App command picture read", ex)
                errorResponse = ReadPermissionDeniedResponse(requestId)
                Return Nothing
            End Try
        End Function

        Private Function ExtractBgra(image As MagickImage) As Byte()
            Using pixels As IPixelCollection(Of Byte) = image.GetPixels()
                Return pixels.ToByteArray(PixelMapping.BGRA)
            End Using
        End Function

        Private Function MagickToBitmap(sourceImage As MagickImage) As Bitmap
            Dim pngBytes As Byte() = MagickReadGate.ToPngBytes(sourceImage)
            Using ms As New MemoryStream(pngBytes)
                Using decoded As System.Drawing.Image = System.Drawing.Image.FromStream(ms)
                    Return New Bitmap(decoded)
                End Using
            End Using
        End Function

        Private Function EncodeMagickImage(image As MagickImage, extension As String, quality As Integer, hasQuality As Boolean) As Byte()
            Dim ext As String = extension.ToLowerInvariant()
            Using ms As New MemoryStream()
                Select Case ext
                    Case ".jpg", ".jpeg"
                        If image.HasAlpha Then
                            image.BackgroundColor = MagickColors.White
                            image.Alpha(AlphaAction.Remove)
                        End If
                        image.Quality = CUInt(quality)
                        image.Settings.SetDefine(MagickFormat.Jpeg, "sampling-factor", ModernMagickEncoder.Jpeg_Sampling_Factor)
                        image.Write(ms, MagickFormat.Jpeg)
                    Case ".webp"
                        If hasQuality Then
                            image.Quality = CUInt(quality)
                        Else
                            image.Settings.SetDefine(MagickFormat.WebP, "lossless", True)
                        End If
                        image.Write(ms, MagickFormat.WebP)
                    Case ".png"
                        image.Settings.SetDefine(MagickFormat.Png, "exclude-chunks", SavedPngExcludedChunks)
                        image.Write(ms, MagickFormat.Png)
                    Case ".bmp"
                        image.Write(ms, MagickFormat.Bmp)
                    Case ".tiff"
                        image.Write(ms, MagickFormat.Tiff)
                    Case Else
                        Throw New NotSupportedException("Cannot write " & ext)
                End Select
                Return ms.ToArray()
            End Using
        End Function

        Private Function ReadDonorSafe(filePath As String) As ModernMagickEncoder.DonorMetadata
            Try
                Dim info As New FileInfo(filePath)
                If info.Length > 128L * 1024L * 1024L Then Return New ModernMagickEncoder.DonorMetadata()
                Return ModernMagickEncoder.ReadDonorMetadata(File.ReadAllBytes(filePath))
            Catch ex As Exception
                Return New ModernMagickEncoder.DonorMetadata()
            End Try
        End Function

        Private Sub ApplyUprightDonorMetadata(image As MagickImage, donor As ModernMagickEncoder.DonorMetadata, width As Integer, height As Integer)
            If donor Is Nothing Then Return
            If donor.Exif IsNot Nothing Then
                Try
                    Dim profile As New ExifProfile(donor.Exif.ToByteArray())
                    profile.RemoveValue(ExifTag.Orientation)
                    profile.RemoveThumbnail()
                    profile.RemoveValue(ExifTag.JPEGInterchangeFormat)
                    profile.RemoveValue(ExifTag.JPEGInterchangeFormatLength)
                    profile.SetValue(ExifTag.PixelXDimension, New Number(CUInt(width)))
                    profile.SetValue(ExifTag.PixelYDimension, New Number(CUInt(height)))
                    image.SetProfile(profile)
                    image.Orientation = ImageMagick.Orientation.TopLeft
                Catch ex As Exception
                    AppFileLogger.WriteLine("App command picture: EXIF transfer skipped: " & ex.Message)
                End Try
            End If
            Try
                If donor.Icc IsNot Nothing Then image.SetProfile(New ImageProfile("icc", donor.Icc.ToByteArray()))
            Catch ex As Exception
            End Try
            Try
                If donor.Xmp IsNot Nothing Then image.SetProfile(New ImageProfile("xmp", donor.Xmp.ToByteArray()))
            Catch ex As Exception
            End Try
            Try
                If donor.Iptc IsNot Nothing Then image.SetProfile(New ImageProfile("iptc", donor.Iptc.ToByteArray()))
            Catch ex As Exception
            End Try
        End Sub

        Private Function ResolveSingleOutputExtension(inputPath As String, outPath As String, formatOption As String) As String
            If Not String.IsNullOrEmpty(outPath) Then
                Dim outExt As String = Path.GetExtension(outPath).ToLowerInvariant()
                If PictureCliPlan.IsWritableExtension(outPath) Then Return outExt
                Return String.Empty
            End If
            If Not String.IsNullOrEmpty(formatOption) Then
                Return PictureCliPlan.ExtensionForWritableFormat(formatOption)
            End If
            Dim srcExt As String = Path.GetExtension(inputPath).ToLowerInvariant()
            Return If(PictureCliPlan.IsWritableExtension(inputPath), srcExt, ".png")
        End Function

        Private Function ResolveSheetBackground(background As String, outExt As String) As Color
            Select Case If(background, "white").ToLowerInvariant()
                Case "black" : Return Color.FromArgb(24, 24, 24)
                Case "gray" : Return Color.FromArgb(232, 232, 232)
                Case "transparent"
                    If outExt = ".jpg" OrElse outExt = ".jpeg" OrElse outExt = ".bmp" Then Return Color.White
                    Return Color.Transparent
                Case Else : Return Color.White
            End Select
        End Function

        Private Function ContainerName(container As ImageContainer) As String
            Select Case container
                Case ImageContainer.Png : Return "png"
                Case ImageContainer.Jpeg : Return "jpeg"
                Case ImageContainer.Webp : Return "webp"
                Case ImageContainer.Gif : Return "gif"
                Case ImageContainer.Bmp : Return "bmp"
                Case ImageContainer.Tiff : Return "tiff"
                Case ImageContainer.Avif : Return "avif"
                Case ImageContainer.Heif : Return "heif"
                Case ImageContainer.Jxl : Return "jxl"
                Case ImageContainer.Qoi : Return "qoi"
                Case ImageContainer.Tga : Return "tga"
                Case ImageContainer.Pbm : Return "pbm"
                Case Else : Return "unknown"
            End Select
        End Function

        Private Function TryPingBasic(stream As Stream, container As ImageContainer,
                                      ByRef width As Integer, ByRef height As Integer,
                                      ByRef hasAlpha As Boolean, ByRef exifOrientation As Integer) As Boolean
            width = 0 : height = 0 : hasAlpha = False : exifOrientation = 1
            MagickResourceLimits.EnsureApplied()
            stream.Position = 0
            Try
                Using probe As New MagickImage()
                    probe.Ping(stream, MagickReadGate.SettingsFor(container))
                    width = CInt(probe.Width)
                    height = CInt(probe.Height)
                    hasAlpha = probe.HasAlpha
                    Dim o As Integer = CInt(probe.Orientation)
                    If o >= 1 AndAlso o <= 8 Then
                        exifOrientation = o
                    Else
                        Dim exif As IExifProfile = probe.GetExifProfile()
                        If exif IsNot Nothing Then
                            Dim val As IExifValue(Of UShort) = exif.GetValue(ExifTag.Orientation)
                            If val IsNot Nothing AndAlso val.Value >= 1US AndAlso val.Value <= 8US Then
                                exifOrientation = CInt(val.Value)
                            End If
                        End If
                    End If
                    Return width > 0 AndAlso height > 0
                End Using
            Catch ex As Exception
                Return False
            Finally
                stream.Position = 0
            End Try
        End Function

        Private Function TryPingOrientation(stream As Stream, container As ImageContainer) As Integer
            Dim w As Integer = 0, h As Integer = 0, alpha As Boolean = False, orient As Integer = 1
            If TryPingBasic(stream, container, w, h, alpha, orient) Then Return orient
            Return 1
        End Function

        Private Function ReadWebpExifOrientation(stream As Stream) As Integer
            Try
                Dim chunk As Byte() = AnimationHeader.ReadWebpChunk(stream, "EXIF")
                Dim tiff As Byte() = ModernMagickEncoder.TiffHeaderOnwards(chunk)
                If tiff Is Nothing Then Return 1
                Dim profile As New ExifProfile(tiff)
                Dim val As IExifValue(Of UShort) = profile.GetValue(ExifTag.Orientation)
                If val IsNot Nothing AndAlso val.Value >= 1US AndAlso val.Value <= 8US Then Return CInt(val.Value)
            Catch ex As Exception
            End Try
            Return 1
        End Function

    End Module

End Namespace
#End If
