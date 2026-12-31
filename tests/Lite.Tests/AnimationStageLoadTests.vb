#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Drawing
Imports System.Drawing.Imaging
Imports System.IO
Imports ImageMagick
Imports Xunit

''' <summary>
''' Long animated WEBP, fast open (specification 241), phase B: what each loading stage hands back
''' for a long and for a small animation, through the real loader (<c>FileManager.LoadImageStaged</c>
''' -> <c>DecodeCache.LoadImage</c> -> the decoder). The decode cache is switched off, so what is
''' loaded is the decode itself. Animations are generated here at run time.
''' </summary>
<Collection("DecodeCacheBudget")>
Public Class AnimationStageLoadTests

    Private Const LongSide As Integer = 400
    Private Const LongFrames As Integer = 70       ' 400 x 400 x 70 = 11.2 Mpx, over the 10 Mpx threshold

    ''' <summary>Solid-colour frames, so the encode and the later GIF transcode cost milliseconds
    ''' while the animation is still over the stage-1 threshold.</summary>
    Private Shared Function LongAnimationWebp(Optional withAlpha As Boolean = False) As Byte()
        Dim channels As Integer = If(withAlpha, 4, 3)
        Using frames As New MagickImageCollection()
            For f As Integer = 0 To LongFrames - 1
                Dim pixels(LongSide * LongSide * channels - 1) As Byte
                Dim red As Byte = CByte((f * 3) And 255)
                Dim green As Byte = CByte(255 - ((f * 3) And 255))
                For at As Integer = 0 To pixels.Length - channels Step channels
                    pixels(at) = red
                    pixels(at + 1) = green
                    pixels(at + 2) = 90
                    If withAlpha Then pixels(at + 3) = If(at < 4 * LongSide, CByte(0), CByte(255))
                Next
                Dim frame As New MagickImage()
                frame.ReadPixels(pixels, New PixelReadSettings(CUInt(LongSide), CUInt(LongSide), StorageType.Char,
                                                              If(withAlpha, PixelMapping.RGBA, PixelMapping.RGB)))
                frame.AnimationDelay = 8UI
                frame.AnimationTicksPerSecond = 100
                frame.Settings.SetDefine(MagickFormat.WebP, "lossless", True)
                frames.Add(frame)
            Next
            Using output As New MemoryStream()
                frames.Write(output, MagickFormat.WebP)
                Return output.ToArray()
            End Using
        End Using
    End Function

    Private Shared Function WriteTemp(bytes As Byte(), ext As String) As String
        Dim tmpPath As String = Path.Combine(Path.GetTempPath(), "fms_stagetest_" & Guid.NewGuid().ToString("N") & ext)
        File.WriteAllBytes(tmpPath, bytes)
        Return tmpPath
    End Function

    ''' <summary>Runs <paramref name="check"/> on the load of <paramref name="bytes"/> at one stage, with the
    ''' cache off and the picture and its stream disposed afterwards.</summary>
    Private Shared Sub WithLoaded(bytes As Byte(), stage As ImageLoadStage, check As Action(Of Tuple(Of System.Drawing.Image, MemoryStream)))
        Dim saved As Integer = DecodeCacheStore.BudgetMb
        DecodeCacheStore.BudgetMb = 0
        Dim path As String = WriteTemp(bytes, ".webp")
        Try
            Dim failure As PathFailureKind = PathFailureKind.None
            Dim loaded As Tuple(Of System.Drawing.Image, MemoryStream) = FileManager.LoadImageStaged(path, failure, stage)
            Assert.NotNull(loaded)
            Try
                check(loaded)
            Finally
                AnimationStaging.Unmark(loaded.Item1)
                loaded.Item1.Dispose()
                loaded.Item2?.Dispose()
            End Try
        Finally
            DecodeCacheStore.BudgetMb = saved
            File.Delete(path)
        End Try
    End Sub

    Private Shared Function FrameCountOf(picture As System.Drawing.Image) As Integer
        Return picture.GetFrameCount(FrameDimension.Time)
    End Function

    ''' <summary>A long animation arrives at the Staged stage as its first frame: a plain picture of
    ''' the canvas, no stream, marked with the figures of the whole animation.</summary>
    <Fact>
    Public Sub Staged_gives_a_long_animation_as_a_marked_first_frame()
        WithLoaded(LongAnimationWebp(), ImageLoadStage.Staged,
            Sub(loaded)
                Assert.Null(loaded.Item2)
                Assert.Equal(New System.Drawing.Size(LongSide, LongSide), loaded.Item1.Size)
                Assert.Equal(1, FrameCountOf(loaded.Item1))
                Assert.NotEqual(ImageFormat.Gif, loaded.Item1.RawFormat)

                Dim info As StagedInfo = AnimationStaging.InfoOf(loaded.Item1)
                Assert.NotNull(info)
                Assert.Equal(LongFrames, info.Frames)
                Assert.Equal(LongSide, info.Width)
                Assert.Equal(LongSide, info.Height)
                Assert.Equal(LongFrames * 80L, info.DurationMs)
                Assert.False(info.HasAlpha)
                Assert.False(info.IsTooLong)
            End Sub)
    End Sub

    <Fact>
    Public Sub Staged_reports_transparency_of_a_long_animation_from_its_header()
        WithLoaded(LongAnimationWebp(withAlpha:=True), ImageLoadStage.Staged,
            Sub(loaded)
                Dim info As StagedInfo = AnimationStaging.InfoOf(loaded.Item1)
                Assert.NotNull(info)
                Assert.True(info.HasAlpha)
            End Sub)
    End Sub

    ''' <summary>The Whole stage is today's behaviour: the complete GIF, its stream kept for GDI+,
    ''' and no mark - this is what the upgrade worker asks for.</summary>
    <Fact>
    Public Sub Whole_gives_the_complete_animation_unmarked()
        WithLoaded(LongAnimationWebp(), ImageLoadStage.Whole,
            Sub(loaded)
                Assert.NotNull(loaded.Item2)
                Assert.Equal(ImageFormat.Gif, loaded.Item1.RawFormat)
                Assert.Equal(LongFrames, FrameCountOf(loaded.Item1))
                Assert.Null(AnimationStaging.InfoOf(loaded.Item1))
            End Sub)
    End Sub

    ''' <summary>A small animation keeps today's single step even at the Staged stage (rule 9).</summary>
    <Fact>
    Public Sub Staged_keeps_a_small_animation_whole()
        WithLoaded(AnimatedWebpFastOpenTests.AnimatedWebp(), ImageLoadStage.Staged,
            Sub(loaded)
                Assert.NotNull(loaded.Item2)
                Assert.Equal(ImageFormat.Gif, loaded.Item1.RawFormat)
                Assert.True(FrameCountOf(loaded.Item1) > 1)
                Assert.Null(AnimationStaging.InfoOf(loaded.Item1))
            End Sub)
    End Sub

    ''' <summary>A thumbnail wants the first frame of any animation, however small (rule 14).</summary>
    <Fact>
    Public Sub FirstFrame_gives_even_a_small_animation_as_one_picture()
        WithLoaded(AnimatedWebpFastOpenTests.AnimatedWebp(), ImageLoadStage.FirstFrame,
            Sub(loaded)
                Assert.Null(loaded.Item2)
                Assert.Equal(New System.Drawing.Size(64, 48), loaded.Item1.Size)
                Assert.Equal(1, FrameCountOf(loaded.Item1))
            End Sub)
    End Sub

    ''' <summary>A still is a still at every stage: the same picture, no mark.</summary>
    <Theory>
    <InlineData(0)>   ' Whole
    <InlineData(1)>   ' Staged
    <InlineData(2)>   ' FirstFrame
    Public Sub A_still_webp_is_loaded_the_same_at_every_stage(stageNumber As Integer)
        Dim stage As ImageLoadStage = CType(stageNumber, ImageLoadStage)
        Dim bytes As Byte()
        Using one As New MagickImage(MagickColors.Transparent, 30UI, 20UI)
            one.Settings.SetDefine(MagickFormat.WebP, "lossless", True)
            bytes = one.ToByteArray(MagickFormat.WebP)
        End Using

        WithLoaded(bytes, stage,
            Sub(loaded)
                Assert.Equal(New System.Drawing.Size(30, 20), loaded.Item1.Size)
                Assert.Null(AnimationStaging.InfoOf(loaded.Item1))
            End Sub)
    End Sub

    <Fact>
    Public Sub Staged_bypasses_cached_gif_for_long_animated_webp_while_Whole_keeps_cache_hit()
        Dim bytes As Byte() = LongAnimationWebp()
        Dim webpPath As String = WriteTemp(bytes, ".webp")
        Dim cacheDir As String = Path.Combine(Path.GetTempPath(), "fms_stagecache_" & Guid.NewGuid().ToString("N"))
        Directory.CreateDirectory(cacheDir)
        Dim savedBudget As Integer = DecodeCacheStore.BudgetMb
        Try
            DecodeCacheStore.BudgetMb = 512
            Dim info As New FileInfo(webpPath)
            Dim key As String = DecodeCacheKey.Build(webpPath, info.LastWriteTimeUtc.Ticks, info.Length,
                                                     Is_Exif_AutoRotate, DecodeCache.Cache_Format_Version)
            Dim fakeGifBytes As Byte() = CreateMinimalAnimatedGifBytes()
            Assert.True(DecodeCacheStore.TryStore(cacheDir, key, New DecodedPayload With {
                .Bytes = fakeGifBytes,
                .Kind = DecodedPayloadKind.Gif,
                .IsAnimation = True,
                .DecodeMs = 5000
            }, 512))

            Dim failure As PathFailureKind = PathFailureKind.Content
            Dim staged As Tuple(Of System.Drawing.Image, MemoryStream) = DecodeCache.LoadImageInDir(webpPath, cacheDir, failure, ImageLoadStage.Staged)
            Assert.NotNull(staged)
            Try
                Assert.NotEqual(ImageFormat.Gif, staged.Item1.RawFormat)
                Assert.NotNull(AnimationStaging.InfoOf(staged.Item1))
                Assert.Equal(LongFrames, AnimationStaging.InfoOf(staged.Item1).Frames)
            Finally
                AnimationStaging.Unmark(staged.Item1)
                staged.Item1.Dispose()
                staged.Item2?.Dispose()
            End Try

            Dim whole As Tuple(Of System.Drawing.Image, MemoryStream) = DecodeCache.LoadImageInDir(webpPath, cacheDir, failure, ImageLoadStage.Whole)
            Assert.NotNull(whole)
            Try
                Assert.Equal(ImageFormat.Gif, whole.Item1.RawFormat)
                Assert.Null(AnimationStaging.InfoOf(whole.Item1))
            Finally
                whole.Item1.Dispose()
                whole.Item2?.Dispose()
            End Try
        Finally
            DecodeCacheStore.BudgetMb = savedBudget
            Try : File.Delete(webpPath) : Catch : End Try
            Try : Directory.Delete(cacheDir, True) : Catch : End Try
        End Try
    End Sub

    <Fact>
    Public Sub Staged_keeps_cached_gif_for_small_animated_webp()
        Dim bytes As Byte() = AnimatedWebpFastOpenTests.AnimatedWebp()
        Dim webpPath As String = WriteTemp(bytes, ".webp")
        Dim cacheDir As String = Path.Combine(Path.GetTempPath(), "fms_stagecache_" & Guid.NewGuid().ToString("N"))
        Directory.CreateDirectory(cacheDir)
        Dim savedBudget As Integer = DecodeCacheStore.BudgetMb
        Try
            DecodeCacheStore.BudgetMb = 512
            Dim info As New FileInfo(webpPath)
            Dim key As String = DecodeCacheKey.Build(webpPath, info.LastWriteTimeUtc.Ticks, info.Length,
                                                     Is_Exif_AutoRotate, DecodeCache.Cache_Format_Version)
            Dim fakeGifBytes As Byte() = CreateMinimalAnimatedGifBytes()
            Assert.True(DecodeCacheStore.TryStore(cacheDir, key, New DecodedPayload With {
                .Bytes = fakeGifBytes,
                .Kind = DecodedPayloadKind.Gif,
                .IsAnimation = True,
                .DecodeMs = 5000
            }, 512))

            Dim failure As PathFailureKind = PathFailureKind.Content
            Dim staged As Tuple(Of System.Drawing.Image, MemoryStream) = DecodeCache.LoadImageInDir(webpPath, cacheDir, failure, ImageLoadStage.Staged)
            Assert.NotNull(staged)
            Try
                Assert.Equal(ImageFormat.Gif, staged.Item1.RawFormat)
                Assert.Null(AnimationStaging.InfoOf(staged.Item1))
            Finally
                staged.Item1.Dispose()
                staged.Item2?.Dispose()
            End Try
        Finally
            DecodeCacheStore.BudgetMb = savedBudget
            Try : File.Delete(webpPath) : Catch : End Try
            Try : Directory.Delete(cacheDir, True) : Catch : End Try
        End Try
    End Sub

    Private Shared Function CreateMinimalAnimatedGifBytes() As Byte()
        Using frames As New MagickImageCollection()
            For i As Integer = 0 To 1
                Dim frame As New MagickImage(If(i = 0, MagickColors.Red, MagickColors.Blue), 8UI, 8UI)
                frame.AnimationDelay = 10UI
                frame.AnimationTicksPerSecond = 100
                frames.Add(frame)
            Next
            Using output As New MemoryStream()
                frames.Write(output, MagickFormat.Gif)
                Return output.ToArray()
            End Using
        End Using
    End Function

End Class
#End If
