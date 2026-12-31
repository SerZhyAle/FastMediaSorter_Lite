Option Strict On
Option Explicit On
Option Infer On
Option Compare Binary

Imports System
Imports System.Collections.Generic
Imports System.Globalization
Imports System.IO
Imports Sza.AppCommandsKit

' Pure rules, argument validation, geometry, batch safety planning and pixel-buffer comparison
' for the viewer's headless `picture *` commands (FMSWIN-0802). No Magick.NET, no WinForms,
' no registry, no disk writes - linked into Lite.Tests on both runtimes and compilable standalone.
Namespace AppCommands

    Friend NotInheritable Class PictureFacts
        Friend Property FilePath As String
        Friend Property Name As String
        Friend Property Width As Integer
        Friend Property Height As Integer
        Friend Property RawWidth As Integer
        Friend Property RawHeight As Integer
        Friend Property Format As String
        Friend Property HasAlpha As Boolean
        Friend Property ExifOrientation As Integer = 1
        Friend Property Orientation As String = "normal"
        Friend Property Bytes As Long
        Friend Property Frames As Integer = 1
        Friend Property UnreadableError As String

        Friend Function ToJson(includeChecks As Boolean, violations As List(Of String)) As AppJsonValue
            Dim o As AppJsonValue = AppCommandsProtocol.JsonObj()
            o.Add("path", AppJsonValue.Text(If(FilePath, String.Empty)))
            o.Add("name", AppJsonValue.Text(If(Name, String.Empty)))
            If Not String.IsNullOrEmpty(UnreadableError) Then
                o.Add("readable", AppJsonValue.Flag(False))
                o.Add("error", AppJsonValue.Text(UnreadableError))
                o.Add("bytes", AppJsonValue.Number(Bytes))
                If includeChecks Then
                    o.Add("meetsLimits", AppJsonValue.Flag(False))
                    o.Add("violations", AppCommandsProtocol.JsonStrings(If(violations, New List(Of String) From {UnreadableError})))
                End If
                Return o
            End If
            o.Add("readable", AppJsonValue.Flag(True))
            o.Add("width", AppJsonValue.Number(CLng(Width)))
            o.Add("height", AppJsonValue.Number(CLng(Height)))
            o.Add("format", AppJsonValue.Text(If(Format, "unknown")))
            o.Add("hasAlpha", AppJsonValue.Flag(HasAlpha))
            o.Add("orientation", AppJsonValue.Text(If(Orientation, "normal")))
            o.Add("exifOrientation", AppJsonValue.Number(CLng(ExifOrientation)))
            o.Add("bytes", AppJsonValue.Number(Bytes))
            o.Add("frames", AppJsonValue.Number(CLng(Frames)))
            If includeChecks Then
                Dim list As List(Of String) = If(violations, New List(Of String)())
                o.Add("meetsLimits", AppJsonValue.Flag(list.Count = 0))
                o.Add("violations", AppCommandsProtocol.JsonStrings(list))
            End If
            Return o
        End Function
    End Class

    Friend NotInheritable Class PictureInfoLimits
        Friend Property Width As Integer?
        Friend Property Height As Integer?
        Friend Property MinWidth As Integer?
        Friend Property MinHeight As Integer?
        Friend Property MaxWidth As Integer?
        Friend Property MaxHeight As Integer?
        Friend Property Format As String
        Friend Property NoAlpha As Boolean
        Friend Property Recursive As Boolean

        Friend ReadOnly Property HasAnyLimit As Boolean
            Get
                Return Width.HasValue OrElse Height.HasValue OrElse
                       MinWidth.HasValue OrElse MinHeight.HasValue OrElse
                       MaxWidth.HasValue OrElse MaxHeight.HasValue OrElse
                       Not String.IsNullOrEmpty(Format) OrElse NoAlpha
            End Get
        End Property
    End Class

    Friend NotInheritable Class PictureCropSpec
        Friend Property X As Integer
        Friend Property Y As Integer
        Friend Property Width As Integer
        Friend Property Height As Integer
        Friend Property ScalePercent As Integer = 100
        Friend Property Quality As Integer = 92
        Friend Property HasQuality As Boolean
        Friend Property Overwrite As Boolean
    End Class

    Friend NotInheritable Class PictureResizeSpec
        Friend Property MaxSide As Integer?
        Friend Property Width As Integer?
        Friend Property Height As Integer?
        Friend Property Format As String
        Friend Property Quality As Integer = 92
        Friend Property HasQuality As Boolean
        Friend Property AllowUpscale As Boolean
        Friend Property Recursive As Boolean
        Friend Property Overwrite As Boolean
    End Class

    Friend NotInheritable Class BatchResizeItem
        Friend Property SourcePath As String
        Friend Property OutputPath As String
        Friend Property OutputExtension As String
    End Class

    Friend NotInheritable Class PictureSheetSpec
        Friend Property Columns As Integer?
        Friend Property CellWidth As Integer = 480
        Friend Property CellHeight As Integer = 360
        Friend Property Padding As Integer = 16
        Friend Property Background As String = "white"
        Friend Property IncludeCaption As Boolean = True
        Friend Property Overwrite As Boolean
    End Class

    Friend NotInheritable Class SheetTileLayout
        Friend Property Index As Integer
        Friend Property TileX As Integer
        Friend Property TileY As Integer
        Friend Property ImageX As Integer
        Friend Property ImageY As Integer
        Friend Property ImageWidth As Integer
        Friend Property ImageHeight As Integer
        Friend Property CaptionX As Integer
        Friend Property CaptionY As Integer
        Friend Property CaptionWidth As Integer
        Friend Property CaptionHeight As Integer
        Friend Property CaptionText As String
    End Class

    Friend NotInheritable Class SheetLayout
        Friend Property CanvasWidth As Integer
        Friend Property CanvasHeight As Integer
        Friend Property Columns As Integer
        Friend Property Rows As Integer
        Friend Property CaptionHeight As Integer
        Friend Property Tiles As New List(Of SheetTileLayout)()
    End Class

    Friend NotInheritable Class PictureCompareSpec
        Friend Property Tolerance As Integer
        Friend Property Overwrite As Boolean
    End Class

    Friend NotInheritable Class PictureCompareBounds
        Friend Property X As Integer
        Friend Property Y As Integer
        Friend Property Width As Integer
        Friend Property Height As Integer

        Friend Function ToJson() As AppJsonValue
            Dim o As AppJsonValue = AppCommandsProtocol.JsonObj()
            o.Add("x", AppJsonValue.Number(CLng(X)))
            o.Add("y", AppJsonValue.Number(CLng(Y)))
            o.Add("width", AppJsonValue.Number(CLng(Width)))
            o.Add("height", AppJsonValue.Number(CLng(Height)))
            Return o
        End Function
    End Class

    Friend NotInheritable Class PictureCompareResult
        Friend Property Same As Boolean
        Friend Property Verdict As String
        Friend Property SameSize As Boolean
        Friend Property FirstWidth As Integer
        Friend Property FirstHeight As Integer
        Friend Property SecondWidth As Integer
        Friend Property SecondHeight As Integer
        Friend Property DiffPixels As Long
        Friend Property TotalPixels As Long
        Friend Property DiffPercent As Double
        Friend Property Bounds As PictureCompareBounds
        Friend Property DiffWidth As Integer
        Friend Property DiffHeight As Integer
        Friend Property DiffBgra As Byte()
    End Class

    Friend Module PictureCliPlan

        Friend Const DefaultJpegQuality As Integer = 92
        Friend Const MinScalePercent As Integer = 100
        Friend Const MaxScalePercent As Integer = 1000
        Friend Const MaxOutputDimension As Integer = 32768
        Friend Const MaxSheetPixels As Long = 64L * 1024L * 1024L
        Friend Const DefaultSheetCellWidth As Integer = 480
        Friend Const DefaultSheetCellHeight As Integer = 360
        Friend Const DefaultSheetPadding As Integer = 16
        Friend Const DefaultCaptionHeight As Integer = 28

        Friend ReadOnly InfoFormatValues As String() = {
            "png", "jpeg", "jpg", "webp", "gif", "bmp", "tiff", "tif", "avif", "heif", "jxl", "qoi", "tga", "pbm"}

        Friend ReadOnly WritableFormatValues As String() = {
            "png", "jpg", "jpeg", "webp", "bmp", "tiff"}

        Friend ReadOnly SheetBackgroundValues As String() = {
            "white", "black", "gray", "transparent"}

        Private ReadOnly ReadableExtensionSet As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase) From {
            ".png", ".jpg", ".jpeg", ".webp", ".gif", ".bmp", ".tif", ".tiff",
            ".avif", ".heic", ".heif", ".jxl", ".qoi", ".tga", ".pbm", ".pgm", ".ppm", ".pnm"}

        Private ReadOnly WritableExtensionSet As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase) From {
            ".png", ".jpg", ".jpeg", ".webp", ".bmp", ".tiff"}

        Friend Function IsReadableExtension(filePath As String) As Boolean
            If String.IsNullOrEmpty(filePath) Then Return False
            Dim ext As String = Path.GetExtension(filePath)
            Return Not String.IsNullOrEmpty(ext) AndAlso ReadableExtensionSet.Contains(ext)
        End Function

        Friend Function IsWritableExtension(filePath As String) As Boolean
            If String.IsNullOrEmpty(filePath) Then Return False
            Dim ext As String = Path.GetExtension(filePath)
            Return Not String.IsNullOrEmpty(ext) AndAlso WritableExtensionSet.Contains(ext)
        End Function

        Friend Function NormalizeFormatName(rawFormat As String) As String
            If String.IsNullOrWhiteSpace(rawFormat) Then Return String.Empty
            Select Case rawFormat.Trim().ToLowerInvariant()
                Case "jpg", "jpeg" : Return "jpeg"
                Case "tif", "tiff" : Return "tiff"
                Case "heic", "heif" : Return "heif"
                Case "pbm", "pgm", "ppm", "pnm" : Return "pbm"
                Case Else : Return rawFormat.Trim().ToLowerInvariant()
            End Select
        End Function

        Friend Function ExtensionForWritableFormat(formatName As String) As String
            If String.IsNullOrWhiteSpace(formatName) Then Return String.Empty
            Select Case formatName.Trim().ToLowerInvariant()
                Case "png" : Return ".png"
                Case "jpg" : Return ".jpg"
                Case "jpeg" : Return ".jpg"
                Case "webp" : Return ".webp"
                Case "bmp" : Return ".bmp"
                Case "tiff", "tif" : Return ".tiff"
                Case Else : Return String.Empty
            End Select
        End Function

        Friend Function FormatForExtension(extension As String) As String
            If String.IsNullOrWhiteSpace(extension) Then Return String.Empty
            Select Case extension.Trim().ToLowerInvariant()
                Case ".png" : Return "png"
                Case ".jpg", ".jpeg" : Return "jpeg"
                Case ".webp" : Return "webp"
                Case ".gif" : Return "gif"
                Case ".bmp" : Return "bmp"
                Case ".tif", ".tiff" : Return "tiff"
                Case ".avif" : Return "avif"
                Case ".heic", ".heif" : Return "heif"
                Case ".jxl" : Return "jxl"
                Case ".qoi" : Return "qoi"
                Case ".tga" : Return "tga"
                Case ".pbm", ".pgm", ".ppm", ".pnm" : Return "pbm"
                Case Else : Return String.Empty
            End Select
        End Function

        Friend Function NormalizeExifOrientation(rawValue As Integer) As Integer
            If rawValue >= 1 AndAlso rawValue <= 8 Then Return rawValue
            Return 1
        End Function

        Friend Function OrientationName(exifOrientation As Integer) As String
            Select Case exifOrientation
                Case 2 : Return "flip-horizontal"
                Case 3 : Return "rotate-180"
                Case 4 : Return "flip-vertical"
                Case 5 : Return "transpose"
                Case 6 : Return "rotate-90-cw"
                Case 7 : Return "transverse"
                Case 8 : Return "rotate-270-cw"
                Case Else : Return "normal"
            End Select
        End Function

        Friend Function SwapsDimensions(exifOrientation As Integer) As Boolean
            Return exifOrientation >= 5 AndAlso exifOrientation <= 8
        End Function

        Friend Function ResolveLocalPath(workingDir As String, rawPath As String, ByRef fullPath As String) As Boolean
            fullPath = Nothing
            If String.IsNullOrWhiteSpace(rawPath) Then Return False
            Dim trimmed As String = rawPath.Trim()
            For Each ch As Char In trimmed
                If Char.IsControl(ch) Then Return False
            Next
            If trimmed.StartsWith("::", StringComparison.Ordinal) AndAlso trimmed.EndsWith("::", StringComparison.Ordinal) Then Return False
            If trimmed.IndexOf("://", StringComparison.Ordinal) >= 0 Then Return False
            Try
                Dim combined As String = If(String.IsNullOrWhiteSpace(workingDir), trimmed, Path.Combine(workingDir, trimmed))
                fullPath = Path.GetFullPath(combined)
                Return Not String.IsNullOrEmpty(fullPath)
            Catch ex As Exception When TypeOf ex Is ArgumentException OrElse TypeOf ex Is NotSupportedException OrElse
                                       TypeOf ex Is PathTooLongException
                fullPath = Nothing
                Return False
            End Try
        End Function

        Friend Function SamePath(firstPath As String, secondPath As String) As Boolean
            If String.IsNullOrWhiteSpace(firstPath) OrElse String.IsNullOrWhiteSpace(secondPath) Then Return False
            Try
                Dim a As String = TrimTrailingSeparators(Path.GetFullPath(firstPath))
                Dim b As String = TrimTrailingSeparators(Path.GetFullPath(secondPath))
                Return String.Equals(a, b, StringComparison.OrdinalIgnoreCase)
            Catch ex As Exception When TypeOf ex Is ArgumentException OrElse TypeOf ex Is NotSupportedException OrElse
                                       TypeOf ex Is PathTooLongException
                Return False
            End Try
        End Function

        Private Function TrimTrailingSeparators(fullPath As String) As String
            If String.IsNullOrEmpty(fullPath) Then Return String.Empty
            Dim trimmed As String = fullPath.TrimEnd("\"c, "/"c)
            If trimmed.Length = 2 AndAlso trimmed(1) = ":"c Then Return trimmed & "\"
            Return If(trimmed.Length = 0, fullPath, trimmed)
        End Function

        Friend Function TryParsePositiveInt(rawValue As String, ByRef value As Integer) As Boolean
            value = 0
            Return Integer.TryParse(rawValue, NumberStyles.Integer, CultureInfo.InvariantCulture, value) AndAlso value > 0
        End Function

        Friend Function TryParseIntInRange(rawValue As String, minValue As Integer, maxValue As Integer, ByRef value As Integer) As Boolean
            value = 0
            If Not Integer.TryParse(rawValue, NumberStyles.Integer, CultureInfo.InvariantCulture, value) Then Return False
            Return value >= minValue AndAlso value <= maxValue
        End Function

        ' -----------------------------------------------------------------------------------------
        ' picture info
        ' -----------------------------------------------------------------------------------------

        Friend Function TryParseInfoLimits(parsed As AppParsedCommand, ByRef limits As PictureInfoLimits, ByRef badOption As String) As Boolean
            limits = New PictureInfoLimits()
            badOption = Nothing
            If parsed Is Nothing Then Return False

            limits.NoAlpha = parsed.Flag("no-alpha")
            limits.Recursive = parsed.Flag("recursive")

            Dim n As Integer
            If parsed.Has("width") Then
                If Not TryParsePositiveInt(parsed.Value("width"), n) Then badOption = "--width" : Return False
                limits.Width = n
            End If
            If parsed.Has("height") Then
                If Not TryParsePositiveInt(parsed.Value("height"), n) Then badOption = "--height" : Return False
                limits.Height = n
            End If
            If parsed.Has("min-width") Then
                If Not TryParsePositiveInt(parsed.Value("min-width"), n) Then badOption = "--min-width" : Return False
                limits.MinWidth = n
            End If
            If parsed.Has("min-height") Then
                If Not TryParsePositiveInt(parsed.Value("min-height"), n) Then badOption = "--min-height" : Return False
                limits.MinHeight = n
            End If
            If parsed.Has("max-width") Then
                If Not TryParsePositiveInt(parsed.Value("max-width"), n) Then badOption = "--max-width" : Return False
                limits.MaxWidth = n
            End If
            If parsed.Has("max-height") Then
                If Not TryParsePositiveInt(parsed.Value("max-height"), n) Then badOption = "--max-height" : Return False
                limits.MaxHeight = n
            End If
            If limits.MinWidth.HasValue AndAlso limits.MaxWidth.HasValue AndAlso limits.MinWidth.Value > limits.MaxWidth.Value Then
                badOption = "--min-width" : Return False
            End If
            If limits.MinHeight.HasValue AndAlso limits.MaxHeight.HasValue AndAlso limits.MinHeight.Value > limits.MaxHeight.Value Then
                badOption = "--min-height" : Return False
            End If
            If parsed.Has("format") Then
                limits.Format = NormalizeFormatName(parsed.Value("format"))
                If String.IsNullOrEmpty(limits.Format) Then badOption = "--format" : Return False
            End If
            Return True
        End Function

        Friend Function EvaluateLimits(facts As PictureFacts, limits As PictureInfoLimits) As List(Of String)
            Dim violations As New List(Of String)()
            If facts Is Nothing Then Return violations
            If Not String.IsNullOrEmpty(facts.UnreadableError) Then
                violations.Add(facts.UnreadableError)
                Return violations
            End If
            If limits Is Nothing OrElse Not limits.HasAnyLimit Then Return violations

            If limits.Width.HasValue AndAlso facts.Width <> limits.Width.Value Then
                violations.Add(String.Format(CultureInfo.InvariantCulture, "width {0} != {1}", facts.Width, limits.Width.Value))
            End If
            If limits.Height.HasValue AndAlso facts.Height <> limits.Height.Value Then
                violations.Add(String.Format(CultureInfo.InvariantCulture, "height {0} != {1}", facts.Height, limits.Height.Value))
            End If
            If limits.MinWidth.HasValue AndAlso facts.Width < limits.MinWidth.Value Then
                violations.Add(String.Format(CultureInfo.InvariantCulture, "width {0} < {1}", facts.Width, limits.MinWidth.Value))
            End If
            If limits.MinHeight.HasValue AndAlso facts.Height < limits.MinHeight.Value Then
                violations.Add(String.Format(CultureInfo.InvariantCulture, "height {0} < {1}", facts.Height, limits.MinHeight.Value))
            End If
            If limits.MaxWidth.HasValue AndAlso facts.Width > limits.MaxWidth.Value Then
                violations.Add(String.Format(CultureInfo.InvariantCulture, "width {0} > {1}", facts.Width, limits.MaxWidth.Value))
            End If
            If limits.MaxHeight.HasValue AndAlso facts.Height > limits.MaxHeight.Value Then
                violations.Add(String.Format(CultureInfo.InvariantCulture, "height {0} > {1}", facts.Height, limits.MaxHeight.Value))
            End If
            If Not String.IsNullOrEmpty(limits.Format) AndAlso
               Not String.Equals(NormalizeFormatName(facts.Format), limits.Format, StringComparison.Ordinal) Then
                violations.Add(String.Format(CultureInfo.InvariantCulture, "format {0} != {1}", If(facts.Format, "unknown"), limits.Format))
            End If
            If limits.NoAlpha AndAlso facts.HasAlpha Then
                violations.Add("has transparency")
            End If
            Return violations
        End Function

        ' -----------------------------------------------------------------------------------------
        ' picture crop
        ' -----------------------------------------------------------------------------------------

        Friend Function TryParseCropSpec(parsed As AppParsedCommand, ByRef spec As PictureCropSpec, ByRef badOption As String) As Boolean
            spec = New PictureCropSpec()
            badOption = Nothing
            If parsed Is Nothing Then Return False

            Dim v As Integer
            If Not TryParseIntInRange(parsed.Value("x"), 0, Integer.MaxValue, v) Then badOption = "--x" : Return False
            spec.X = v
            If Not TryParseIntInRange(parsed.Value("y"), 0, Integer.MaxValue, v) Then badOption = "--y" : Return False
            spec.Y = v
            If Not TryParsePositiveInt(parsed.Value("width"), v) Then badOption = "--width" : Return False
            spec.Width = v
            If Not TryParsePositiveInt(parsed.Value("height"), v) Then badOption = "--height" : Return False
            spec.Height = v

            If parsed.Has("scale") Then
                If Not TryParseIntInRange(parsed.Value("scale"), MinScalePercent, MaxScalePercent, v) Then
                    badOption = "--scale" : Return False
                End If
                spec.ScalePercent = v
            End If
            If parsed.Has("quality") Then
                If Not TryParseIntInRange(parsed.Value("quality"), 1, 100, v) Then
                    badOption = "--quality" : Return False
                End If
                spec.Quality = v
                spec.HasQuality = True
            End If
            spec.Overwrite = parsed.Flag("overwrite")
            Return True
        End Function

        ''' <summary>Clamps the requested crop rectangle to the source picture; False when the origin falls outside.</summary>
        Friend Function TryComputeCropWindow(srcWidth As Integer, srcHeight As Integer, x As Integer, y As Integer,
                                             width As Integer, height As Integer,
                                             ByRef cropX As Integer, ByRef cropY As Integer,
                                             ByRef cropW As Integer, ByRef cropH As Integer) As Boolean
            cropX = 0 : cropY = 0 : cropW = 0 : cropH = 0
            If srcWidth <= 0 OrElse srcHeight <= 0 Then Return False
            If x < 0 OrElse y < 0 OrElse width <= 0 OrElse height <= 0 Then Return False
            If x >= srcWidth OrElse y >= srcHeight Then Return False
            cropX = x
            cropY = y
            cropW = Math.Min(width, srcWidth - x)
            cropH = Math.Min(height, srcHeight - y)
            Return cropW > 0 AndAlso cropH > 0
        End Function

        Friend Function ComputeMagnifiedSize(width As Integer, height As Integer, scalePercent As Integer,
                                             ByRef outWidth As Integer, ByRef outHeight As Integer) As Boolean
            outWidth = 0 : outHeight = 0
            If width <= 0 OrElse height <= 0 OrElse scalePercent < MinScalePercent OrElse scalePercent > MaxScalePercent Then Return False
            If scalePercent = 100 Then
                outWidth = width
                outHeight = height
                Return True
            End If
            Dim w As Long = CLng(Math.Round(width * (scalePercent / 100.0)))
            Dim h As Long = CLng(Math.Round(height * (scalePercent / 100.0)))
            If w < 1 OrElse h < 1 OrElse w > MaxOutputDimension OrElse h > MaxOutputDimension Then Return False
            outWidth = CInt(w)
            outHeight = CInt(h)
            Return True
        End Function

        ' -----------------------------------------------------------------------------------------
        ' picture resize
        ' -----------------------------------------------------------------------------------------

        Friend Function TryParseResizeSpec(parsed As AppParsedCommand, ByRef spec As PictureResizeSpec, ByRef badOption As String) As Boolean
            spec = New PictureResizeSpec()
            badOption = Nothing
            If parsed Is Nothing Then Return False

            Dim v As Integer
            If parsed.Has("max-side") Then
                If Not TryParseIntInRange(parsed.Value("max-side"), 1, MaxOutputDimension, v) Then
                    badOption = "--max-side" : Return False
                End If
                spec.MaxSide = v
            End If
            If parsed.Has("width") Then
                If Not TryParseIntInRange(parsed.Value("width"), 1, MaxOutputDimension, v) Then
                    badOption = "--width" : Return False
                End If
                spec.Width = v
            End If
            If parsed.Has("height") Then
                If Not TryParseIntInRange(parsed.Value("height"), 1, MaxOutputDimension, v) Then
                    badOption = "--height" : Return False
                End If
                spec.Height = v
            End If
            If parsed.Has("format") Then
                Dim ext As String = ExtensionForWritableFormat(parsed.Value("format"))
                If String.IsNullOrEmpty(ext) Then badOption = "--format" : Return False
                spec.Format = parsed.Value("format").Trim().ToLowerInvariant()
            End If
            If parsed.Has("quality") Then
                If Not TryParseIntInRange(parsed.Value("quality"), 1, 100, v) Then
                    badOption = "--quality" : Return False
                End If
                spec.Quality = v
                spec.HasQuality = True
            End If
            spec.AllowUpscale = parsed.Flag("allow-upscale")
            spec.Recursive = parsed.Flag("recursive")
            spec.Overwrite = parsed.Flag("overwrite")
            Return True
        End Function

        ''' <summary>Computes aspect-preserving target dimensions for <c>picture resize</c>.</summary>
        Friend Function ComputeResizeDimensions(srcWidth As Integer, srcHeight As Integer, spec As PictureResizeSpec,
                                                ByRef outWidth As Integer, ByRef outHeight As Integer) As Boolean
            outWidth = srcWidth
            outHeight = srcHeight
            If srcWidth <= 0 OrElse srcHeight <= 0 Then Return False
            If spec Is Nothing Then Return True

            Dim ratio As Double = Double.PositiveInfinity
            If spec.MaxSide.HasValue Then
                Dim longer As Integer = Math.Max(srcWidth, srcHeight)
                ratio = Math.Min(ratio, spec.MaxSide.Value / CDbl(longer))
            End If
            If spec.Width.HasValue Then
                ratio = Math.Min(ratio, spec.Width.Value / CDbl(srcWidth))
            End If
            If spec.Height.HasValue Then
                ratio = Math.Min(ratio, spec.Height.Value / CDbl(srcHeight))
            End If

            If Double.IsPositiveInfinity(ratio) Then
                Return True
            End If
            If Not spec.AllowUpscale AndAlso ratio > 1.0 Then
                ratio = 1.0
            End If
            If Math.Abs(ratio - 1.0) < 0.0000001 Then
                Return True
            End If

            Dim w As Long = Math.Max(1L, CLng(Math.Round(srcWidth * ratio)))
            Dim h As Long = Math.Max(1L, CLng(Math.Round(srcHeight * ratio)))
            If w > MaxOutputDimension OrElse h > MaxOutputDimension Then Return False
            outWidth = CInt(w)
            outHeight = CInt(h)
            Return True
        End Function

        ''' <summary>
        ''' Maps every source picture inside <paramref name="inputDir"/> to its destination path under
        ''' <paramref name="outDir"/> and verifies no original is overwritten and no two sources map to the same output.
        ''' </summary>
        Friend Function BuildBatchResizePlan(inputDir As String, outDir As String, sourceFiles As IList(Of String),
                                             formatOption As String, ByRef items As List(Of BatchResizeItem),
                                             ByRef collisionMessage As String) As Boolean
            items = New List(Of BatchResizeItem)()
            collisionMessage = Nothing
            If sourceFiles Is Nothing OrElse sourceFiles.Count = 0 Then Return True

            Dim rootIn As String = TrimTrailingSeparators(Path.GetFullPath(inputDir))
            Dim rootOut As String = TrimTrailingSeparators(Path.GetFullPath(outDir))
            Dim forcedExt As String = If(String.IsNullOrEmpty(formatOption), String.Empty, ExtensionForWritableFormat(formatOption))

            Dim inputSet As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
            For Each src As String In sourceFiles
                inputSet.Add(TrimTrailingSeparators(Path.GetFullPath(src)))
            Next

            Dim seenOutputs As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
            For Each src As String In sourceFiles
                Dim fullSrc As String = Path.GetFullPath(src)
                Dim rel As String
                If fullSrc.StartsWith(rootIn, StringComparison.OrdinalIgnoreCase) AndAlso fullSrc.Length > rootIn.Length Then
                    rel = fullSrc.Substring(rootIn.Length).TrimStart("\"c, "/"c)
                Else
                    rel = Path.GetFileName(fullSrc)
                End If
                Dim srcExt As String = Path.GetExtension(fullSrc).ToLowerInvariant()
                Dim outExt As String
                If Not String.IsNullOrEmpty(forcedExt) Then
                    outExt = forcedExt
                ElseIf WritableExtensionSet.Contains(srcExt) Then
                    outExt = srcExt
                Else
                    outExt = ".png"
                End If

                Dim relDir As String = Path.GetDirectoryName(rel)
                Dim stem As String = Path.GetFileNameWithoutExtension(rel)
                Dim targetDir As String = If(String.IsNullOrEmpty(relDir), rootOut, Path.Combine(rootOut, relDir))
                Dim targetPath As String = Path.GetFullPath(Path.Combine(targetDir, stem & outExt))
                Dim normalizedTarget As String = TrimTrailingSeparators(targetPath)

                If inputSet.Contains(normalizedTarget) Then
                    collisionMessage = "output collides with original"
                    Return False
                End If
                If Not seenOutputs.Add(normalizedTarget) Then
                    collisionMessage = "duplicate output name"
                    Return False
                End If
                items.Add(New BatchResizeItem With {
                    .SourcePath = fullSrc,
                    .OutputPath = targetPath,
                    .OutputExtension = outExt})
            Next
            Return True
        End Function

        ' -----------------------------------------------------------------------------------------
        ' picture sheet
        ' -----------------------------------------------------------------------------------------

        Friend Function TryParseSheetSpec(parsed As AppParsedCommand, ByRef spec As PictureSheetSpec, ByRef badOption As String) As Boolean
            spec = New PictureSheetSpec()
            badOption = Nothing
            If parsed Is Nothing Then Return False

            Dim v As Integer
            If parsed.Has("columns") Then
                If Not TryParseIntInRange(parsed.Value("columns"), 1, 64, v) Then badOption = "--columns" : Return False
                spec.Columns = v
            End If
            If parsed.Has("cell-width") Then
                If Not TryParseIntInRange(parsed.Value("cell-width"), 32, 4096, v) Then badOption = "--cell-width" : Return False
                spec.CellWidth = v
            End If
            If parsed.Has("cell-height") Then
                If Not TryParseIntInRange(parsed.Value("cell-height"), 32, 4096, v) Then badOption = "--cell-height" : Return False
                spec.CellHeight = v
            End If
            If parsed.Has("padding") Then
                If Not TryParseIntInRange(parsed.Value("padding"), 0, 256, v) Then badOption = "--padding" : Return False
                spec.Padding = v
            End If
            If parsed.Has("background") Then
                spec.Background = parsed.Value("background").Trim().ToLowerInvariant()
            End If
            spec.IncludeCaption = Not parsed.Flag("no-caption")
            spec.Overwrite = parsed.Flag("overwrite")
            Return True
        End Function

        Friend Function AutoSheetColumns(itemCount As Integer) As Integer
            If itemCount <= 1 Then Return 1
            Dim root As Integer = CInt(Math.Ceiling(Math.Sqrt(itemCount)))
            Return Math.Min(itemCount, Math.Max(1, root))
        End Function

        Friend Function TruncateCaption(text As String, maxChars As Integer) As String
            If String.IsNullOrEmpty(text) Then Return String.Empty
            If maxChars < 4 OrElse text.Length <= maxChars Then Return text
            Return text.Substring(0, maxChars - 2) & ".."
        End Function

        ''' <summary>Computes tile, image fit and caption rectangles for a contact sheet; Nothing if canvas exceeds bounds.</summary>
        Friend Function ComputeSheetLayout(itemSizes As IList(Of KeyValuePair(Of Integer, Integer)),
                                           captions As IList(Of String),
                                           spec As PictureSheetSpec,
                                           Optional captionHeight As Integer = DefaultCaptionHeight) As SheetLayout
            If itemSizes Is Nothing OrElse itemSizes.Count = 0 OrElse spec Is Nothing Then Return Nothing

            Dim count As Integer = itemSizes.Count
            Dim cols As Integer = If(spec.Columns.HasValue, Math.Min(count, spec.Columns.Value), AutoSheetColumns(count))
            Dim rows As Integer = (count + cols - 1) \ cols
            Dim capH As Integer = If(spec.IncludeCaption, Math.Max(16, captionHeight), 0)
            Dim cellTotalH As Integer = spec.CellHeight + capH

            Dim canvasW As Long = CLng(spec.Padding) * (cols + 1) + CLng(spec.CellWidth) * cols
            Dim canvasH As Long = CLng(spec.Padding) * (rows + 1) + CLng(cellTotalH) * rows
            If canvasW <= 0 OrElse canvasH <= 0 OrElse canvasW > MaxOutputDimension OrElse canvasH > MaxOutputDimension Then Return Nothing
            If canvasW * canvasH > MaxSheetPixels Then Return Nothing

            Dim layout As New SheetLayout With {
                .CanvasWidth = CInt(canvasW),
                .CanvasHeight = CInt(canvasH),
                .Columns = cols,
                .Rows = rows,
                .CaptionHeight = capH}

            Dim maxCaptionChars As Integer = Math.Max(8, spec.CellWidth \ 7)
            For i As Integer = 0 To count - 1
                Dim col As Integer = i Mod cols
                Dim row As Integer = i \ cols
                Dim tileX As Integer = spec.Padding + col * (spec.CellWidth + spec.Padding)
                Dim tileY As Integer = spec.Padding + row * (cellTotalH + spec.Padding)

                Dim srcW As Integer = Math.Max(1, itemSizes(i).Key)
                Dim srcH As Integer = Math.Max(1, itemSizes(i).Value)
                Dim fitRatio As Double = Math.Min(1.0, Math.Min(spec.CellWidth / CDbl(srcW), spec.CellHeight / CDbl(srcH)))
                Dim drawW As Integer = Math.Max(1, CInt(Math.Round(srcW * fitRatio)))
                Dim drawH As Integer = Math.Max(1, CInt(Math.Round(srcH * fitRatio)))
                Dim imgX As Integer = tileX + (spec.CellWidth - drawW) \ 2
                Dim imgY As Integer = tileY + (spec.CellHeight - drawH) \ 2

                Dim rawCaption As String = If(captions IsNot Nothing AndAlso i < captions.Count, captions(i), String.Empty)
                layout.Tiles.Add(New SheetTileLayout With {
                    .Index = i,
                    .TileX = tileX,
                    .TileY = tileY,
                    .ImageX = imgX,
                    .ImageY = imgY,
                    .ImageWidth = drawW,
                    .ImageHeight = drawH,
                    .CaptionX = tileX,
                    .CaptionY = tileY + spec.CellHeight,
                    .CaptionWidth = spec.CellWidth,
                    .CaptionHeight = capH,
                    .CaptionText = TruncateCaption(rawCaption, maxCaptionChars)})
            Next
            Return layout
        End Function

        ' -----------------------------------------------------------------------------------------
        ' picture compare (Phase 2)
        ' -----------------------------------------------------------------------------------------

        Friend Function TryParseCompareSpec(parsed As AppParsedCommand, ByRef spec As PictureCompareSpec, ByRef badOption As String) As Boolean
            spec = New PictureCompareSpec()
            badOption = Nothing
            If parsed Is Nothing Then Return False

            Dim v As Integer
            If parsed.Has("tolerance") Then
                If Not TryParseIntInRange(parsed.Value("tolerance"), 0, 255, v) Then
                    badOption = "--tolerance" : Return False
                End If
                spec.Tolerance = v
            End If
            spec.Overwrite = parsed.Flag("overwrite")
            Return True
        End Function

        ''' <summary>
        ''' Compares two 32-bit BGRA buffers pixel by pixel. When sizes differ, pixels outside the smaller
        ''' picture count as differing. When <paramref name="buildDiffImage"/> is True, builds a 32-bit BGRA
        ''' image showing a dimmed copy of the second picture with differing pixels highlighted in red and a
        ''' bounding box drawn around the differing region.
        ''' </summary>
        Friend Function CompareBgraBuffers(firstBgra As Byte(), w1 As Integer, h1 As Integer,
                                           secondBgra As Byte(), w2 As Integer, h2 As Integer,
                                           tolerance As Integer, buildDiffImage As Boolean) As PictureCompareResult
            If firstBgra Is Nothing Then Throw New ArgumentNullException(NameOf(firstBgra))
            If secondBgra Is Nothing Then Throw New ArgumentNullException(NameOf(secondBgra))
            If w1 <= 0 OrElse h1 <= 0 OrElse w2 <= 0 OrElse h2 <= 0 Then
                Throw New ArgumentOutOfRangeException("Image dimensions must be positive.")
            End If
            If firstBgra.Length < CLng(w1) * h1 * 4L Then Throw New ArgumentException("First buffer is too short.")
            If secondBgra.Length < CLng(w2) * h2 * 4L Then Throw New ArgumentException("Second buffer is too short.")

            Dim tol As Integer = Math.Max(0, Math.Min(255, tolerance))
            Dim maxW As Integer = Math.Max(w1, w2)
            Dim maxH As Integer = Math.Max(h1, h2)
            Dim totalPixels As Long = CLng(maxW) * CLng(maxH)
            Dim diffPixels As Long = 0

            Dim minX As Integer = maxW
            Dim minY As Integer = maxH
            Dim maxX As Integer = -1
            Dim maxY As Integer = -1

            Dim diffBuf As Byte() = If(buildDiffImage, New Byte(CInt(totalPixels * 4L) - 1) {}, Nothing)

            For y As Integer = 0 To maxH - 1
                Dim in1Y As Boolean = y < h1
                Dim in2Y As Boolean = y < h2
                Dim row1 As Integer = y * w1 * 4
                Dim row2 As Integer = y * w2 * 4
                Dim rowOut As Integer = y * maxW * 4

                For x As Integer = 0 To maxW - 1
                    Dim has1 As Boolean = in1Y AndAlso x < w1
                    Dim has2 As Boolean = in2Y AndAlso x < w2
                    Dim differs As Boolean
                    Dim idx1 As Integer = row1 + x * 4
                    Dim idx2 As Integer = row2 + x * 4

                    If has1 AndAlso has2 Then
                        Dim db As Integer = Math.Abs(CInt(firstBgra(idx1)) - CInt(secondBgra(idx2)))
                        Dim dg As Integer = Math.Abs(CInt(firstBgra(idx1 + 1)) - CInt(secondBgra(idx2 + 1)))
                        Dim dr As Integer = Math.Abs(CInt(firstBgra(idx1 + 2)) - CInt(secondBgra(idx2 + 2)))
                        Dim da As Integer = Math.Abs(CInt(firstBgra(idx1 + 3)) - CInt(secondBgra(idx2 + 3)))
                        differs = db > tol OrElse dg > tol OrElse dr > tol OrElse da > tol
                    Else
                        differs = True
                    End If

                    If differs Then
                        diffPixels += 1
                        If x < minX Then minX = x
                        If y < minY Then minY = y
                        If x > maxX Then maxX = x
                        If y > maxY Then maxY = y
                    End If

                    If diffBuf IsNot Nothing Then
                        Dim outIdx As Integer = rowOut + x * 4
                        If Not differs Then
                            ' Dimmed context pixel from second image so highlights stand out clearly.
                            Dim b As Integer = secondBgra(idx2)
                            Dim g As Integer = secondBgra(idx2 + 1)
                            Dim r As Integer = secondBgra(idx2 + 2)
                            Dim luma As Integer = (r * 77 + g * 150 + b * 29) >> 8
                            Dim dimmed As Byte = CByte((luma * 45 + 245 * 55) \ 100)
                            diffBuf(outIdx) = dimmed
                            diffBuf(outIdx + 1) = dimmed
                            diffBuf(outIdx + 2) = dimmed
                            diffBuf(outIdx + 3) = 255
                        ElseIf has1 AndAlso has2 Then
                            ' Vivid red highlight blended over the differing pixel.
                            diffBuf(outIdx) = CByte((CInt(secondBgra(idx2)) * 25 + 35 * 75) \ 100)
                            diffBuf(outIdx + 1) = CByte((CInt(secondBgra(idx2 + 1)) * 25 + 35 * 75) \ 100)
                            diffBuf(outIdx + 2) = CByte((CInt(secondBgra(idx2 + 2)) * 25 + 235 * 75) \ 100)
                            diffBuf(outIdx + 3) = 255
                        Else
                            ' Area present in only one picture: magenta-red tint.
                            diffBuf(outIdx) = 160
                            diffBuf(outIdx + 1) = 40
                            diffBuf(outIdx + 2) = 235
                            diffBuf(outIdx + 3) = 255
                        End If
                    End If
                Next
            Next

            Dim bounds As PictureCompareBounds = Nothing
            If diffPixels > 0 Then
                bounds = New PictureCompareBounds With {
                    .X = minX,
                    .Y = minY,
                    .Width = maxX - minX + 1,
                    .Height = maxY - minY + 1}
                If diffBuf IsNot Nothing Then
                    DrawHighlightBox(diffBuf, maxW, maxH, bounds)
                End If
            End If

            Dim sameSize As Boolean = (w1 = w2 AndAlso h1 = h2)
            Dim isSame As Boolean = (diffPixels = 0 AndAlso sameSize)
            Dim diffPct As Double = If(totalPixels > 0, Math.Round((diffPixels * 100.0) / totalPixels, 4), 0.0)

            Return New PictureCompareResult With {
                .Same = isSame,
                .Verdict = If(isSame, "same", "differ"),
                .SameSize = sameSize,
                .FirstWidth = w1,
                .FirstHeight = h1,
                .SecondWidth = w2,
                .SecondHeight = h2,
                .DiffPixels = diffPixels,
                .TotalPixels = totalPixels,
                .DiffPercent = diffPct,
                .Bounds = bounds,
                .DiffWidth = If(diffBuf IsNot Nothing, maxW, 0),
                .DiffHeight = If(diffBuf IsNot Nothing, maxH, 0),
                .DiffBgra = diffBuf}
        End Function

        Private Sub DrawHighlightBox(bgra As Byte(), canvasW As Integer, canvasH As Integer, bounds As PictureCompareBounds)
            Dim left As Integer = Math.Max(0, bounds.X - 2)
            Dim top As Integer = Math.Max(0, bounds.Y - 2)
            Dim right As Integer = Math.Min(canvasW - 1, bounds.X + bounds.Width + 1)
            Dim bottom As Integer = Math.Min(canvasH - 1, bounds.Y + bounds.Height + 1)

            For thickness As Integer = 0 To 1
                Dim l As Integer = Math.Max(0, left - thickness)
                Dim t As Integer = Math.Max(0, top - thickness)
                Dim r As Integer = Math.Min(canvasW - 1, right + thickness)
                Dim b As Integer = Math.Min(canvasH - 1, bottom + thickness)
                For x As Integer = l To r
                    SetOpaqueRed(bgra, canvasW, x, t)
                    SetOpaqueRed(bgra, canvasW, x, b)
                Next
                For y As Integer = t To b
                    SetOpaqueRed(bgra, canvasW, l, y)
                    SetOpaqueRed(bgra, canvasW, r, y)
                Next
            Next
        End Sub

        Private Sub SetOpaqueRed(bgra As Byte(), canvasW As Integer, x As Integer, y As Integer)
            Dim idx As Integer = (y * canvasW + x) * 4
            bgra(idx) = 20
            bgra(idx + 1) = 20
            bgra(idx + 2) = 230
            bgra(idx + 3) = 255
        End Sub

    End Module

End Namespace
