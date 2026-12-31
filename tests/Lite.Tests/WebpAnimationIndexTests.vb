#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Collections.Generic
Imports System.Drawing
Imports System.IO
Imports System.Text
Imports ImageMagick
Imports Xunit

Public Class WebpAnimationIndexTests

    Private Shared Sub WriteLE24(target As Stream, value As Integer)
        target.WriteByte(CByte(value And &HFF))
        target.WriteByte(CByte((value >> 8) And &HFF))
        target.WriteByte(CByte((value >> 16) And &HFF))
    End Sub

    Private Shared Sub WriteLE32(target As Stream, value As UInteger)
        target.Write(BitConverter.GetBytes(value), 0, 4)
    End Sub

    Private Shared Sub WriteChunk(target As Stream, fourCc As String, payload As Byte())
        Dim tag As Byte() = Encoding.ASCII.GetBytes(fourCc)
        target.Write(tag, 0, 4)
        WriteLE32(target, CUInt(payload.Length))
        target.Write(payload, 0, payload.Length)
        If (payload.Length And 1) = 1 Then target.WriteByte(0)
    End Sub

    Private Shared Function BuildAnmfPayload(x As Integer, y As Integer, width As Integer, height As Integer,
                                             durationMs As Integer, flags As Byte, frameChunks As Byte()) As Byte()
        Using ms As New MemoryStream()
            WriteLE24(ms, x \ 2)
            WriteLE24(ms, y \ 2)
            WriteLE24(ms, width - 1)
            WriteLE24(ms, height - 1)
            WriteLE24(ms, durationMs)
            ms.WriteByte(flags)
            If frameChunks IsNot Nothing AndAlso frameChunks.Length > 0 Then
                ms.Write(frameChunks, 0, frameChunks.Length)
            End If
            Return ms.ToArray()
        End Using
    End Function

    Private Shared Function BuildAnimatedWebp(canvasWidth As Integer, canvasHeight As Integer, hasAlpha As Boolean,
                                              bgra As Byte(), loopCount As UShort, frames As IEnumerable(Of Byte())) As Byte()
        Using body As New MemoryStream()
            Dim vp8x(9) As Byte
            vp8x(0) = CByte(&H2 Or If(hasAlpha, &H10, 0))
            Using s As New MemoryStream(vp8x, writable:=True)
                s.Position = 4
                WriteLE24(s, canvasWidth - 1)
                WriteLE24(s, canvasHeight - 1)
            End Using
            WriteChunk(body, "VP8X", vp8x)

            If bgra IsNot Nothing Then
                Dim anim(5) As Byte
                Array.Copy(bgra, 0, anim, 0, 4)
                anim(4) = CByte(loopCount And &HFFUS)
                anim(5) = CByte((loopCount >> 8) And &HFFUS)
                WriteChunk(body, "ANIM", anim)
            End If

            For Each framePayload As Byte() In frames
                WriteChunk(body, "ANMF", framePayload)
            Next

            Using output As New MemoryStream()
                output.Write(Encoding.ASCII.GetBytes("RIFF"), 0, 4)
                WriteLE32(output, CUInt(4L + body.Length))
                output.Write(Encoding.ASCII.GetBytes("WEBP"), 0, 4)
                body.Position = 0
                body.CopyTo(output)
                Return output.ToArray()
            End Using
        End Using
    End Function

    ''' <summary>Extracts top-level chunks (e.g. ALPH + VP8 or VP8L) from a still WEBP file.</summary>
    Private Shared Function ExtractBitstreamChunks(stillWebp As Byte(), includeAlpha As Boolean) As Byte()
        Using output As New MemoryStream()
            Dim pos As Integer = 12
            Do While pos + 8 <= stillWebp.Length
                Dim fourCc As String = Encoding.ASCII.GetString(stillWebp, pos, 4)
                Dim size As Integer = BitConverter.ToInt32(stillWebp, pos + 4)
                If pos + 8 + size > stillWebp.Length Then Exit Do
                If fourCc = "VP8 " OrElse fourCc = "VP8L" OrElse (includeAlpha AndAlso fourCc = "ALPH") Then
                    Dim padded As Integer = 8 + size + (size And 1)
                    Dim copyLen As Integer = Math.Min(padded, stillWebp.Length - pos)
                    output.Write(stillWebp, pos, copyLen)
                End If
                pos += 8 + size + (size And 1)
            Loop
            Return output.ToArray()
        End Using
    End Function

    Private Shared Function EncodeStillWebp(color As MagickColor, width As Integer, height As Integer, lossless As Boolean) As Byte()
        Using img As New MagickImage(color, CUInt(width), CUInt(height))
            img.Settings.SetDefine(MagickFormat.WebP, "lossless", lossless)
            Return img.ToByteArray(MagickFormat.WebP)
        End Using
    End Function

    <Fact>
    Public Sub Reads_vp8x_anim_bgra_and_loop_counts_and_restores_position()
        Dim dummyFrame As Byte() = BuildAnmfPayload(0, 0, 10, 10, 50, 0, New Byte() {&H56, &H50, &H38, &H4C, 0, 0, 0, 0})
        Dim loopCounts As UShort() = {0US, 1US, 5US, 65535US}

        For Each expectedLoop As UShort In loopCounts
            Dim bgra As Byte() = {&H11, &H22, &H33, &HAA} ' B=17, G=34, R=51, A=170
            Dim data As Byte() = BuildAnimatedWebp(320, 240, hasAlpha:=True, bgra:=bgra, loopCount:=expectedLoop,
                                                   frames:=New Byte()() {dummyFrame, dummyFrame})
            Using stream As New MemoryStream(data)
                stream.Position = 7
                Dim index As WebpAnimationIndex = WebpAnimationIndex.Read(stream)
                Assert.Equal(7L, stream.Position)
                Assert.NotNull(index)
                Assert.Equal(320, index.CanvasWidth)
                Assert.Equal(240, index.CanvasHeight)
                Assert.True(index.HasAlpha)
                Assert.True(index.HasAnimationFlag)
                Assert.True(index.HasAnimChunk)
                Assert.True(index.IsAnimated)
                Assert.Equal(2, index.FrameCount)
                Assert.Equal(100L, index.TotalDurationMs)
                Assert.Equal(expectedLoop, index.LoopCount)
                Assert.Equal(Color.FromArgb(&HAA, &H33, &H22, &H11), index.BackgroundColor)
            End Using
        Next
    End Sub

    <Fact>
    Public Sub Parses_anmf_rectangles_durations_and_blend_dispose_flags()
        Dim chunk As Byte() = New Byte() {&H56, &H50, &H38, &H4C, 0, 0, 0, 0}
        Dim f0 As Byte() = BuildAnmfPayload(0, 0, 20, 10, 30, &H0, chunk)       ' AlphaBlend + None
        Dim f1 As Byte() = BuildAnmfPayload(4, 6, 12, 8, 45, &H1, chunk)        ' AlphaBlend + DisposeToBackground
        Dim f2 As Byte() = BuildAnmfPayload(10, 2, 16, 14, 60, &H2, chunk)      ' Overwrite + None
        Dim f3 As Byte() = BuildAnmfPayload(100, 200, 32, 24, 120, &HFF, chunk) ' Overwrite + DisposeToBackground + reserved bits

        Dim data As Byte() = BuildAnimatedWebp(200, 250, hasAlpha:=False, bgra:=New Byte() {0, 0, 0, 0},
                                               loopCount:=0US, frames:=New Byte()() {f0, f1, f2, f3})
        Using stream As New MemoryStream(data)
            Dim index As WebpAnimationIndex = WebpAnimationIndex.Read(stream)
            Assert.NotNull(index)
            Assert.Equal(4, index.FrameCount)
            Assert.Equal(255L, index.TotalDurationMs)

            Assert.Equal(0, index.Frames(0).X)
            Assert.Equal(0, index.Frames(0).Y)
            Assert.Equal(20, index.Frames(0).Width)
            Assert.Equal(10, index.Frames(0).Height)
            Assert.Equal(30, index.Frames(0).DurationMs)
            Assert.Equal(WebpFrameBlendMode.AlphaBlend, index.Frames(0).BlendMode)
            Assert.Equal(WebpFrameDisposeMode.None, index.Frames(0).DisposeMode)

            Assert.Equal(4, index.Frames(1).X)
            Assert.Equal(6, index.Frames(1).Y)
            Assert.Equal(12, index.Frames(1).Width)
            Assert.Equal(8, index.Frames(1).Height)
            Assert.Equal(45, index.Frames(1).DurationMs)
            Assert.Equal(WebpFrameBlendMode.AlphaBlend, index.Frames(1).BlendMode)
            Assert.Equal(WebpFrameDisposeMode.DisposeToBackground, index.Frames(1).DisposeMode)

            Assert.Equal(10, index.Frames(2).X)
            Assert.Equal(2, index.Frames(2).Y)
            Assert.Equal(16, index.Frames(2).Width)
            Assert.Equal(14, index.Frames(2).Height)
            Assert.Equal(60, index.Frames(2).DurationMs)
            Assert.Equal(WebpFrameBlendMode.Overwrite, index.Frames(2).BlendMode)
            Assert.Equal(WebpFrameDisposeMode.None, index.Frames(2).DisposeMode)

            Assert.Equal(100, index.Frames(3).X)
            Assert.Equal(200, index.Frames(3).Y)
            Assert.Equal(32, index.Frames(3).Width)
            Assert.Equal(24, index.Frames(3).Height)
            Assert.Equal(120, index.Frames(3).DurationMs)
            Assert.Equal(WebpFrameBlendMode.Overwrite, index.Frames(3).BlendMode)
            Assert.Equal(WebpFrameDisposeMode.DisposeToBackground, index.Frames(3).DisposeMode)
        End Using
    End Sub

    <Fact>
    Public Sub Extracts_arbitrary_lossless_and_lossy_alpha_frames_and_checks_bounds()
        Dim frame0Chunks As Byte() = ExtractBitstreamChunks(EncodeStillWebp(MagickColors.Red, 16, 12, lossless:=True), includeAlpha:=False)
        Dim frame1Chunks As Byte() = ExtractBitstreamChunks(EncodeStillWebp(New MagickColor(0, 255, 0, 128), 12, 10, lossless:=False), includeAlpha:=True)
        Dim frame2Chunks As Byte() = ExtractBitstreamChunks(EncodeStillWebp(MagickColors.Blue, 8, 6, lossless:=True), includeAlpha:=False)

        Dim f0 As Byte() = BuildAnmfPayload(0, 0, 16, 12, 40, 0, frame0Chunks)
        Dim f1 As Byte() = BuildAnmfPayload(2, 2, 12, 10, 50, 1, frame1Chunks)
        Dim f2 As Byte() = BuildAnmfPayload(4, 4, 8, 6, 60, 2, frame2Chunks)

        Dim data As Byte() = BuildAnimatedWebp(16, 12, hasAlpha:=True, bgra:=New Byte() {0, 0, 0, 0},
                                               loopCount:=3US, frames:=New Byte()() {f0, f1, f2})

        Using stream As New MemoryStream(data)
            Dim index As WebpAnimationIndex = WebpAnimationIndex.Read(stream)
            Assert.NotNull(index)
            Assert.Equal(3, index.FrameCount)

            stream.Position = 11
            ' Extract out of order: 2, 0, 1
            Dim extracted2 As WebpFirstFrame = index.ExtractFrame(stream, 2)
            Assert.Equal(11L, stream.Position)
            Assert.NotNull(extracted2)
            Assert.Equal(4, extracted2.X)
            Assert.Equal(4, extracted2.Y)
            Assert.Equal(8, extracted2.Width)
            Assert.Equal(6, extracted2.Height)
            Using img2 As New MagickImage(extracted2.Bytes, New MagickReadSettings With {.Format = MagickFormat.WebP})
                Assert.Equal(8UI, img2.Width)
                Assert.Equal(6UI, img2.Height)
                Dim px As IPixel(Of Byte) = img2.GetPixels().GetPixel(2, 2)
                Assert.Equal(CByte(0), px.GetChannel(0))
                Assert.Equal(CByte(0), px.GetChannel(1))
                Assert.Equal(CByte(255), px.GetChannel(2))
            End Using

            Dim bytes0 As Byte() = index.ExtractFrameBytes(stream, 0)
            Assert.NotNull(bytes0)
            Using img0 As New MagickImage(bytes0, New MagickReadSettings With {.Format = MagickFormat.WebP})
                Assert.Equal(16UI, img0.Width)
                Assert.Equal(12UI, img0.Height)
                Dim px As IPixel(Of Byte) = img0.GetPixels().GetPixel(2, 2)
                Assert.Equal(CByte(255), px.GetChannel(0))
                Assert.Equal(CByte(0), px.GetChannel(1))
                Assert.Equal(CByte(0), px.GetChannel(2))
            End Using

            Dim extracted1 As WebpFirstFrame = index.ExtractFrame(stream, 1)
            Assert.NotNull(extracted1)
            Assert.Equal(12, extracted1.Width)
            Assert.Equal(10, extracted1.Height)
            Using img1 As New MagickImage(extracted1.Bytes, New MagickReadSettings With {.Format = MagickFormat.WebP})
                Assert.Equal(12UI, img1.Width)
                Assert.Equal(10UI, img1.Height)
                Dim px As IPixel(Of Byte) = img1.GetPixels().GetPixel(2, 2)
                Assert.True(px.GetChannel(1) > 220)
                Assert.True(px.GetChannel(0) < 35)
                Assert.True(px.GetChannel(2) < 35)
                Assert.InRange(CInt(px.GetChannel(3)), 110, 146)
            End Using

            Assert.Null(index.ExtractFrame(stream, -1))
            Assert.Null(index.ExtractFrame(stream, 3))
            Assert.Null(index.ExtractFrameBytes(stream, -1))
            Assert.Null(index.ExtractFrameBytes(stream, 3))
            Assert.Equal(11L, stream.Position)
        End Using
    End Sub

    <Fact>
    Public Sub Round_trips_magick_encoded_animated_webp()
        Dim colors As MagickColor() = {MagickColors.Red, MagickColors.Lime, MagickColors.Blue}
        Dim webpBytes As Byte()
        Using frames As New MagickImageCollection()
            For Each c As MagickColor In colors
                Dim img As New MagickImage(c, 24UI, 16UI)
                img.AnimationTicksPerSecond = 100UI
                img.AnimationDelay = 7UI ' 70 ms
                img.Settings.SetDefine(MagickFormat.WebP, "lossless", True)
                frames.Add(img)
            Next
            frames(0).AnimationIterations = 4UI
            Using out As New MemoryStream()
                frames.Write(out, MagickFormat.WebP)
                webpBytes = out.ToArray()
            End Using
        End Using

        Using stream As New MemoryStream(webpBytes)
            Dim index As WebpAnimationIndex = WebpAnimationIndex.Read(stream)
            Assert.NotNull(index)
            Assert.Equal(24, index.CanvasWidth)
            Assert.Equal(16, index.CanvasHeight)
            Assert.Equal(3, index.FrameCount)
            Assert.Equal(210L, index.TotalDurationMs)
            Assert.Equal(4US, index.LoopCount)

            For i As Integer = 0 To colors.Length - 1
                Dim bytes As Byte() = index.ExtractFrameBytes(stream, i)
                Assert.NotNull(bytes)
                Using decoded As New MagickImage(bytes, New MagickReadSettings With {.Format = MagickFormat.WebP})
                    Dim px As IPixel(Of Byte) = decoded.GetPixels().GetPixel(4, 4)
                    Assert.Equal(colors(i).R, px.GetChannel(0))
                    Assert.Equal(colors(i).G, px.GetChannel(1))
                    Assert.Equal(colors(i).B, px.GetChannel(2))
                End Using
            Next
        End Using
    End Sub

    <Fact>
    Public Sub Allows_long_animation_but_rejects_oversized_canvas_or_frame()
        Dim dummyChunk As Byte() = New Byte() {&H56, &H50, &H38, &H4C, 0, 0, 0, 0}

        ' 720x1280 x 1503 frames: AnimationTooLong overall, but each frame fits Max_Frame_Pixels.
        Assert.Equal(BudgetVerdict.AnimationTooLong, DecodeBudget.Classify(720, 1280, 1503))
        Dim validFrame As Byte() = BuildAnmfPayload(0, 0, 720, 1280, 40, 0, dummyChunk)
        Dim longFrames As New List(Of Byte())(1503)
        For i As Integer = 0 To 1502
            longFrames.Add(validFrame)
        Next
        Dim longWebp As Byte() = BuildAnimatedWebp(720, 1280, hasAlpha:=False, bgra:=New Byte() {0, 0, 0, 0},
                                                   loopCount:=0US, frames:=longFrames)
        Using stream As New MemoryStream(longWebp)
            Dim index As WebpAnimationIndex = WebpAnimationIndex.Read(stream)
            Assert.NotNull(index)
            Assert.Equal(1503, index.FrameCount)
            Assert.Equal(1503L * 40L, index.TotalDurationMs)
        End Using

        ' Canvas exceeding Max_Frame_Pixels (20001 x 20000 > 400,000,000) -> rejected.
        Dim bigCanvas As Byte() = BuildAnimatedWebp(20001, 20000, hasAlpha:=False, bgra:=New Byte() {0, 0, 0, 0},
                                                    loopCount:=0US, frames:=New Byte()() {BuildAnmfPayload(0, 0, 100, 100, 40, 0, dummyChunk)})
        Using stream As New MemoryStream(bigCanvas)
            Assert.Null(WebpAnimationIndex.Read(stream))
        End Using

        ' Small canvas with an oversized ANMF frame (20001 x 20000) -> rejected.
        Dim bigFrame As Byte() = BuildAnimatedWebp(100, 100, hasAlpha:=False, bgra:=New Byte() {0, 0, 0, 0},
                                                   loopCount:=0US, frames:=New Byte()() {BuildAnmfPayload(0, 0, 20001, 20000, 40, 0, dummyChunk)})
        Using stream As New MemoryStream(bigFrame)
            Assert.Null(WebpAnimationIndex.Read(stream))
        End Using
    End Sub

    <Fact>
    Public Sub Rejects_hostile_truncated_and_non_animated_streams()
        Assert.Null(WebpAnimationIndex.Read(Nothing))
        Using empty As New MemoryStream()
            Assert.Null(WebpAnimationIndex.Read(empty))
        End Using
        Using png As New MemoryStream(New Byte() {&H89, &H50, &H4E, &H47, &HD, &HA, &H1A, &HA, 0, 0, 0, 0})
            Assert.Null(WebpAnimationIndex.Read(png))
        End Using

        Dim stillBytes As Byte() = EncodeStillWebp(MagickColors.Orange, 16, 16, lossless:=True)
        Using still As New MemoryStream(stillBytes)
            Assert.Null(WebpAnimationIndex.Read(still))
        End Using

        Dim chunk As Byte() = ExtractBitstreamChunks(EncodeStillWebp(MagickColors.Red, 16, 12, lossless:=True), includeAlpha:=False)
        Dim f0 As Byte() = BuildAnmfPayload(0, 0, 16, 12, 40, 0, chunk)
        Dim f1 As Byte() = BuildAnmfPayload(0, 0, 16, 12, 40, 0, chunk)
        Dim full As Byte() = BuildAnimatedWebp(16, 12, hasAlpha:=False, bgra:=New Byte() {0, 0, 0, 0},
                                               loopCount:=0US, frames:=New Byte()() {f0, f1})

        ' Truncated lengths before the first frame is complete return Nothing; later cuts return fewer frames.
        For Each cutLen As Integer In {0, 6, 12, 20, 30, full.Length \ 2, full.Length - 2}
            Dim cut(cutLen - 1) As Byte
            If cutLen > 0 Then Array.Copy(full, cut, cutLen)
            Using stream As New MemoryStream(cut)
                Dim index As WebpAnimationIndex = WebpAnimationIndex.Read(stream)
                If index IsNot Nothing Then
                    Assert.True(index.FrameCount < 2)
                End If
            End Using
        Next

        ' Chunk claiming 0xFFFFFFFF bytes ends walk quietly.
        Dim hostile As Byte() = DirectCast(full.Clone(), Byte())
        Dim vp8xSize As Integer = BitConverter.ToInt32(hostile, 16)
        Dim nextSizeAt As Integer = 12 + 8 + vp8xSize + 4
        hostile(nextSizeAt) = &HFF : hostile(nextSizeAt + 1) = &HFF : hostile(nextSizeAt + 2) = &HFF : hostile(nextSizeAt + 3) = &HFF
        Using stream As New MemoryStream(hostile)
            Assert.Null(WebpAnimationIndex.Read(stream))
        End Using

        ' VP8X size < 10 -> rejected.
        Dim badVp8x As Byte() = Encoding.ASCII.GetBytes("RIFF" & ChrW(12) & ChrW(0) & ChrW(0) & ChrW(0) & "WEBPVP8X" & ChrW(4) & ChrW(0) & ChrW(0) & ChrW(0) & ChrW(2) & ChrW(0) & ChrW(0) & ChrW(0))
        Using stream As New MemoryStream(badVp8x)
            Assert.Null(WebpAnimationIndex.Read(stream))
        End Using

        ' ANMF size < 16 -> walk stops and returns Nothing (no valid frames).
        Dim badAnmf As Byte() = BuildAnimatedWebp(16, 12, hasAlpha:=False, bgra:=New Byte() {0, 0, 0, 0},
                                                  loopCount:=0US, frames:=New Byte()() {New Byte(7) {}})
        Using stream As New MemoryStream(badAnmf)
            Assert.Null(WebpAnimationIndex.Read(stream))
        End Using

        ' ExtractFrame against a shortened stream smaller than frame.Offset + frame.Length -> Nothing.
        Using fullStream As New MemoryStream(full)
            Dim index As WebpAnimationIndex = WebpAnimationIndex.Read(fullStream)
            Assert.NotNull(index)
            Dim shortData(CInt(index.Frames(1).Offset + index.Frames(1).Length - 5) - 1) As Byte
            Array.Copy(full, shortData, shortData.Length)
            Using shortStream As New MemoryStream(shortData)
                Assert.Null(index.ExtractFrame(shortStream, 1))
                Assert.Null(index.ExtractFrameBytes(shortStream, 1))
            End Using
        End Using
    End Sub

End Class
#End If
