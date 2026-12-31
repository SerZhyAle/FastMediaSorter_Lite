#If Not NETFRAMEWORK Then
Option Strict On

Imports System
Imports System.Collections.Generic
Imports System.Drawing
Imports System.Drawing.Imaging
Imports System.IO
Imports System.Text
Imports ImageMagick
Imports Xunit

Public Class WebpAnimationCompositorTests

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

    Private Shared Function SolidBgra(width As Integer, height As Integer, b As Byte, g As Byte, r As Byte, a As Byte) As Byte()
        Dim data(width * height * 4 - 1) As Byte
        For i As Integer = 0 To data.Length - 1 Step 4
            data(i) = b
            data(i + 1) = g
            data(i + 2) = r
            data(i + 3) = a
        Next
        Return data
    End Function

    Private Shared Function EncodeLosslessWebpFromBgra(width As Integer, height As Integer, bgra As Byte()) As Byte()
        Dim settings As New PixelReadSettings(CUInt(width), CUInt(height), StorageType.Char, PixelMapping.BGRA)
        Using img As New MagickImage()
            img.ReadPixels(bgra, settings)
            img.Settings.SetDefine(MagickFormat.WebP, "lossless", True)
            Return img.ToByteArray(MagickFormat.WebP)
        End Using
    End Function

    Private Shared Function EncodeLosslessWebpChunks(width As Integer, height As Integer, bgra As Byte()) As Byte()
        Return ExtractBitstreamChunks(EncodeLosslessWebpFromBgra(width, height, bgra), includeAlpha:=False)
    End Function

    Private Shared Sub AssertPixel(bmp As Bitmap, x As Integer, y As Integer, expectedA As Byte, expectedR As Byte,
                                   expectedG As Byte, expectedB As Byte, Optional tolerance As Integer = 0)
        Dim actual As Color = bmp.GetPixel(x, y)
        Assert.InRange(Math.Abs(CInt(actual.A) - CInt(expectedA)), 0, tolerance)
        Assert.InRange(Math.Abs(CInt(actual.R) - CInt(expectedR)), 0, tolerance)
        Assert.InRange(Math.Abs(CInt(actual.G) - CInt(expectedG)), 0, tolerance)
        Assert.InRange(Math.Abs(CInt(actual.B) - CInt(expectedB)), 0, tolerance)
    End Sub

    <Fact>
    Public Sub AlphaBlend_vs_overwrite_semantics_match_source_over_and_source_copy()
        Dim compositor As New WebpAnimationCompositor(8, 8)
        Assert.Equal(8 * 8 * 4, compositor.CanvasByteLength)
        Assert.False(compositor.HasRenderedFrame)

        ' Frame 0: opaque red base over full canvas.
        Using f0 As WebpCompositedFrame = compositor.CompositePixels(
            frameIndex:=0, x:=0, y:=0, width:=8, height:=8, durationMs:=40,
            blendMode:=WebpFrameBlendMode.Overwrite, disposeMode:=WebpFrameDisposeMode.None,
            bgra:=SolidBgra(8, 8, 0, 0, 255, 255))
            Assert.False(f0.WasDamaged)
            Assert.True(compositor.HasRenderedFrame)
            Assert.Equal(PixelFormat.Format32bppArgb, f0.Bitmap.PixelFormat)
            AssertPixel(f0.Bitmap, 2, 2, 255, 255, 0, 0)

            ' Frame 1: semi-transparent blue (A=128) AlphaBlend at (0,0,4,4) -> purple on red base.
            Using f1 As WebpCompositedFrame = compositor.CompositePixels(
                frameIndex:=1, x:=0, y:=0, width:=4, height:=4, durationMs:=40,
                blendMode:=WebpFrameBlendMode.AlphaBlend, disposeMode:=WebpFrameDisposeMode.None,
                bgra:=SolidBgra(4, 4, 255, 0, 0, 128))
                AssertPixel(f1.Bitmap, 1, 1, 255, 127, 0, 128, tolerance:=1)
                AssertPixel(f1.Bitmap, 6, 6, 255, 255, 0, 0)
                ' Detached check: frame 0 snapshot must not change when frame 1 updates the canvas.
                AssertPixel(f0.Bitmap, 1, 1, 255, 255, 0, 0)
            End Using

            ' Frame 2: fully transparent AlphaBlend at (4,0,4,4) -> preserves red base.
            Using f2 As WebpCompositedFrame = compositor.CompositePixels(
                frameIndex:=2, x:=4, y:=0, width:=4, height:=4, durationMs:=40,
                blendMode:=WebpFrameBlendMode.AlphaBlend, disposeMode:=WebpFrameDisposeMode.None,
                bgra:=SolidBgra(4, 4, 0, 255, 0, 0))
                AssertPixel(f2.Bitmap, 5, 1, 255, 255, 0, 0)
            End Using

            ' Frame 3: fully transparent Overwrite at (4,0,4,4) -> punches transparent hole.
            Using f3 As WebpCompositedFrame = compositor.CompositePixels(
                frameIndex:=3, x:=4, y:=0, width:=4, height:=4, durationMs:=40,
                blendMode:=WebpFrameBlendMode.Overwrite, disposeMode:=WebpFrameDisposeMode.None,
                bgra:=SolidBgra(4, 4, 0, 0, 0, 0))
                AssertPixel(f3.Bitmap, 5, 1, 0, 0, 0, 0)
                AssertPixel(f3.Bitmap, 6, 6, 255, 255, 0, 0)
            End Using

            ' Frame 4: semi-transparent green (A=128) Overwrite at (4,4,4,4) -> SourceCopy replaces red.
            Using f4 As WebpCompositedFrame = compositor.CompositePixels(
                frameIndex:=4, x:=4, y:=4, width:=4, height:=4, durationMs:=40,
                blendMode:=WebpFrameBlendMode.Overwrite, disposeMode:=WebpFrameDisposeMode.None,
                bgra:=SolidBgra(4, 4, 0, 255, 0, 128))
                AssertPixel(f4.Bitmap, 5, 5, 128, 0, 255, 0)
            End Using

            ' Frame 5: semi-transparent red (A=128) AlphaBlend over semi-transparent green (A=128).
            Using f5 As WebpCompositedFrame = compositor.CompositePixels(
                frameIndex:=5, x:=4, y:=4, width:=4, height:=4, durationMs:=40,
                blendMode:=WebpFrameBlendMode.AlphaBlend, disposeMode:=WebpFrameDisposeMode.None,
                bgra:=SolidBgra(4, 4, 0, 0, 255, 128))
                ' outA = (128*255 + 128*127 + 127) \ 255 = 192; R ~ 171, G ~ 84
                AssertPixel(f5.Bitmap, 5, 5, 192, 171, 84, 0, tolerance:=1)
            End Using
        End Using
    End Sub

    <Fact>
    Public Sub Dispose_none_preserves_canvas_while_dispose_to_background_clears_previous_rect_to_transparent()
        Dim dummyChunk As Byte() = EncodeLosslessWebpChunks(4, 4, SolidBgra(4, 4, 0, 0, 255, 255))
        ' Non-zero ANIM background color: browser/libwebp disposes to transparent (0,0,0,0).
        Dim data As Byte() = BuildAnimatedWebp(16, 16, hasAlpha:=True, bgra:=New Byte() {255, 128, 64, 255},
                                               loopCount:=0US, frames:=New Byte()() {
                                                   BuildAnmfPayload(0, 0, 4, 4, 40, 0, dummyChunk),
                                                   BuildAnmfPayload(0, 0, 4, 4, 40, 0, dummyChunk)
                                               })
        Using stream As New MemoryStream(data)
            Dim index As WebpAnimationIndex = WebpAnimationIndex.Read(stream)
            Assert.NotNull(index)
            Assert.Equal(Color.FromArgb(255, 64, 128, 255), index.BackgroundColor)

            Dim compositor As New WebpAnimationCompositor(index)
            ' Frame 0: full opaque red, DisposeNone
            Using f0 As WebpCompositedFrame = compositor.CompositePixels(
                frameIndex:=0, x:=0, y:=0, width:=16, height:=16, durationMs:=40,
                blendMode:=WebpFrameBlendMode.Overwrite, disposeMode:=WebpFrameDisposeMode.None,
                bgra:=SolidBgra(16, 16, 0, 0, 255, 255))
                AssertPixel(f0.Bitmap, 1, 1, 255, 255, 0, 0)
            End Using

            ' Frame 1: green at (4,4,8,8), DisposeToBackground
            Using f1 As WebpCompositedFrame = compositor.CompositePixels(
                frameIndex:=1, x:=4, y:=4, width:=8, height:=8, durationMs:=40,
                blendMode:=WebpFrameBlendMode.Overwrite, disposeMode:=WebpFrameDisposeMode.DisposeToBackground,
                bgra:=SolidBgra(8, 8, 0, 255, 0, 255))
                AssertPixel(f1.Bitmap, 6, 6, 255, 0, 255, 0)
                AssertPixel(f1.Bitmap, 1, 1, 255, 255, 0, 0)
            End Using

            ' Frame 2: blue at (10,10,4,4), DisposeNone -> (4,4,8,8) outside (10,10,4,4) must be transparent (0,0,0,0).
            Using f2 As WebpCompositedFrame = compositor.CompositePixels(
                frameIndex:=2, x:=10, y:=10, width:=4, height:=4, durationMs:=40,
                blendMode:=WebpFrameBlendMode.Overwrite, disposeMode:=WebpFrameDisposeMode.None,
                bgra:=SolidBgra(4, 4, 255, 0, 0, 255))
                AssertPixel(f2.Bitmap, 1, 1, 255, 255, 0, 0)
                AssertPixel(f2.Bitmap, 6, 6, 0, 0, 0, 0)
                AssertPixel(f2.Bitmap, 11, 11, 255, 0, 0, 255)
            End Using
        End Using
    End Sub

    <Fact>
    Public Sub Subrect_positioning_and_out_of_bounds_clamping_never_crash()
        Dim compositor As New WebpAnimationCompositor(10, 10)

        ' Partial right/bottom overflow with DisposeToBackground.
        Using f0 As WebpCompositedFrame = compositor.CompositePixels(
            frameIndex:=0, x:=7, y:=8, width:=6, height:=5, durationMs:=40,
            blendMode:=WebpFrameBlendMode.Overwrite, disposeMode:=WebpFrameDisposeMode.DisposeToBackground,
            bgra:=SolidBgra(6, 5, 0, 255, 0, 255))
            Assert.False(f0.WasDamaged)
            AssertPixel(f0.Bitmap, 9, 9, 255, 0, 255, 0)
            AssertPixel(f0.Bitmap, 6, 9, 0, 0, 0, 0)
        End Using

        ' Completely out-of-bounds frame -> previous (7,8) disposed, nothing crashes.
        Using f1 As WebpCompositedFrame = compositor.CompositePixels(
            frameIndex:=1, x:=50, y:=50, width:=8, height:=8, durationMs:=40,
            blendMode:=WebpFrameBlendMode.Overwrite, disposeMode:=WebpFrameDisposeMode.DisposeToBackground,
            bgra:=SolidBgra(8, 8, 255, 0, 0, 255))
            Assert.False(f1.WasDamaged)
            AssertPixel(f1.Bitmap, 9, 9, 0, 0, 0, 0)
        End Using

        ' Negative coordinates clamped safely.
        Using f2 As WebpCompositedFrame = compositor.CompositePixels(
            frameIndex:=2, x:=-2, y:=-3, width:=5, height:=5, durationMs:=40,
            blendMode:=WebpFrameBlendMode.Overwrite, disposeMode:=WebpFrameDisposeMode.None,
            bgra:=SolidBgra(5, 5, 0, 0, 255, 255))
            Assert.False(f2.WasDamaged)
            AssertPixel(f2.Bitmap, 0, 0, 255, 255, 0, 0)
            AssertPixel(f2.Bitmap, 2, 1, 255, 255, 0, 0)
            AssertPixel(f2.Bitmap, 3, 2, 0, 0, 0, 0)
        End Using

        ' Decoded pixel dimensions smaller than ANMF rect clip safely without out-of-bounds read.
        Using f3 As WebpCompositedFrame = compositor.CompositePixels(
            frameIndex:=3, x:=4, y:=4, width:=8, height:=8, durationMs:=40,
            blendMode:=WebpFrameBlendMode.Overwrite, disposeMode:=WebpFrameDisposeMode.None,
            bgra:=SolidBgra(2, 2, 255, 255, 0, 255), decodedWidth:=2, decodedHeight:=2)
            Assert.False(f3.WasDamaged)
            AssertPixel(f3.Bitmap, 4, 4, 255, 0, 255, 255)
            AssertPixel(f3.Bitmap, 5, 5, 255, 0, 255, 255)
            AssertPixel(f3.Bitmap, 6, 6, 0, 0, 0, 0)
        End Using
    End Sub

    <Fact>
    Public Sub Matches_magick_coalesce_pixel_and_transparency_parity_on_multiframe_animated_webp()
        ' Frame 0: partial sub-rect (2,2,12,10) on 20x16 canvas (Overwrite, None).
        ' Include one transparent corner pixel so MagickImageCollection.Coalesce() keeps an alpha
        ' channel on the initial canvas; opaque partial frame 0 is also asserted separately below.
        Dim f0Pixels As Byte() = SolidBgra(12, 10, 40, 80, 220, 255)
        f0Pixels(0) = 0 : f0Pixels(1) = 0 : f0Pixels(2) = 0 : f0Pixels(3) = 0
        Dim f0Chunks As Byte() = EncodeLosslessWebpChunks(12, 10, f0Pixels)
        ' Frame 1: semi-transparent sub-rect (6,4,10,8) overlapping frame 0 (AlphaBlend, DisposeToBackground)
        Dim f1Chunks As Byte() = EncodeLosslessWebpChunks(10, 8, SolidBgra(10, 8, 240, 200, 20, 128))
        ' Frame 2: opaque sub-rect (0,0,8,8) (Overwrite, None) - frame 1 rect must be transparent outside overlap
        Dim f2Chunks As Byte() = EncodeLosslessWebpChunks(8, 8, SolidBgra(8, 8, 30, 210, 50, 255))
        ' Frame 3: mixed transparent + semi-transparent sub-rect (2,2,10,10) (Overwrite, None)
        Dim f3Pixels(10 * 10 * 4 - 1) As Byte
        For py As Integer = 0 To 9
            For px As Integer = 0 To 9
                Dim off As Integer = (py * 10 + px) * 4
                If px < 5 Then
                    f3Pixels(off) = 0 : f3Pixels(off + 1) = 0 : f3Pixels(off + 2) = 0 : f3Pixels(off + 3) = 0
                Else
                    f3Pixels(off) = 200 : f3Pixels(off + 1) = 40 : f3Pixels(off + 2) = 180 : f3Pixels(off + 3) = 128
                End If
            Next
        Next
        Dim f3Chunks As Byte() = EncodeLosslessWebpChunks(10, 10, f3Pixels)

        Dim webpBytes As Byte() = BuildAnimatedWebp(20, 16, hasAlpha:=True, bgra:=New Byte() {0, 0, 0, 0},
                                                    loopCount:=2US, frames:=New Byte()() {
                                                        BuildAnmfPayload(2, 2, 12, 10, 40, &H2, f0Chunks),
                                                        BuildAnmfPayload(6, 4, 10, 8, 50, &H1, f1Chunks),
                                                        BuildAnmfPayload(0, 0, 8, 8, 60, &H2, f2Chunks),
                                                        BuildAnmfPayload(2, 2, 10, 10, 70, &H2, f3Chunks)
                                                    })

        VerifyParityWithMagickCoalesce(webpBytes)

        ' Opaque partial sub-rect on frame 0 must still sit on a transparent canvas (browser/libwebp spec).
        Dim opaqueF0Chunks As Byte() = EncodeLosslessWebpChunks(8, 6, SolidBgra(8, 6, 40, 80, 220, 255))
        Dim opaquePartialWebp As Byte() = BuildAnimatedWebp(16, 12, hasAlpha:=True, bgra:=New Byte() {0, 0, 0, 0},
                                                            loopCount:=0US, frames:=New Byte()() {
                                                                BuildAnmfPayload(4, 3, 8, 6, 40, &H2, opaqueF0Chunks),
                                                                BuildAnmfPayload(4, 3, 8, 6, 40, &H2, opaqueF0Chunks)
                                                            })
        Using opaqueStream As New MemoryStream(opaquePartialWebp)
            Dim opaqueIndex As WebpAnimationIndex = WebpAnimationIndex.Read(opaqueStream)
            Assert.NotNull(opaqueIndex)
            Dim opaqueComp As New WebpAnimationCompositor(opaqueIndex)
            Using f0 As WebpCompositedFrame = opaqueComp.CompositeFrame(opaqueStream, opaqueIndex, 0)
                Assert.False(f0.WasDamaged)
                AssertPixel(f0.Bitmap, 0, 0, 0, 0, 0, 0)
                AssertPixel(f0.Bitmap, 6, 5, 255, 220, 80, 40)
            End Using
        End Using

        ' Also verify a MagickImageCollection-encoded multi-frame animated WEBP.
        ' Start with a frame that has an alpha channel so MagickImageCollection.Coalesce() retains
        ' alpha when compositing frame 1 (ImageMagick drops alpha if frame 0 is strictly opaque).
        Dim magickWebpBytes As Byte()
        Using col As New MagickImageCollection()
            Dim colors As MagickColor() = {
                New MagickColor(255, 0, 0, 200),
                New MagickColor(0, 255, 0, 128),
                New MagickColor(0, 0, 255, 255)
            }
            For Each c As MagickColor In colors
                Dim img As New MagickImage(c, 16UI, 12UI)
                img.AnimationTicksPerSecond = 100UI
                img.AnimationDelay = 5UI
                img.Settings.SetDefine(MagickFormat.WebP, "lossless", True)
                col.Add(img)
            Next
            Using out As New MemoryStream()
                col.Write(out, MagickFormat.WebP)
                magickWebpBytes = out.ToArray()
            End Using
        End Using
        VerifyParityWithMagickCoalesce(magickWebpBytes)
    End Sub

    Private Shared Sub VerifyParityWithMagickCoalesce(webpBytes As Byte())
        Using stream As New MemoryStream(webpBytes)
            Dim index As WebpAnimationIndex = WebpAnimationIndex.Read(stream)
            Assert.NotNull(index)

            Using reference As MagickImageCollection = MagickReadGate.ReadAll(stream, ImageContainer.Webp)
                reference.Coalesce()
                Assert.Equal(reference.Count, index.FrameCount)

                Dim compositor As New WebpAnimationCompositor(index)
                For i As Integer = 0 To index.FrameCount - 1
                    Using actualFrame As WebpCompositedFrame = compositor.CompositeFrame(stream, index, i)
                        Assert.False(actualFrame.WasDamaged)
                        Using expectedBmp As Bitmap = MagickReadGate.ToBitmap(reference(i))
                            Assert.NotNull(expectedBmp)
                            Assert.Equal(expectedBmp.Width, actualFrame.Bitmap.Width)
                            Assert.Equal(expectedBmp.Height, actualFrame.Bitmap.Height)

                            For y As Integer = 0 To expectedBmp.Height - 1
                                For x As Integer = 0 To expectedBmp.Width - 1
                                    Dim exp As Color = expectedBmp.GetPixel(x, y)
                                    Dim act As Color = actualFrame.Bitmap.GetPixel(x, y)
                                    Assert.InRange(Math.Abs(CInt(act.A) - CInt(exp.A)), 0, 1)
                                    If exp.A = 0 AndAlso act.A = 0 Then Continue For
                                    Dim tol As Integer = If(exp.A = 255 OrElse exp.A = 0, 0, 2)
                                    Assert.InRange(Math.Abs(CInt(act.R) - CInt(exp.R)), 0, tol)
                                    Assert.InRange(Math.Abs(CInt(act.G) - CInt(exp.G)), 0, tol)
                                    Assert.InRange(Math.Abs(CInt(act.B) - CInt(exp.B)), 0, tol)
                                Next
                            Next
                        End Using
                    End Using
                Next
            End Using
        End Using
    End Sub

    <Fact>
    Public Sub Loop_restart_clears_full_canvas_both_implicitly_on_frame_zero_and_explicitly()
        Dim compositor As New WebpAnimationCompositor(12, 12)

        ' First loop: frame 0 partial red at (0,0,4,4), frame 1 covers rest in green with DisposeNone.
        Using f0 As WebpCompositedFrame = compositor.CompositePixels(
            0, 0, 0, 4, 4, 40, WebpFrameBlendMode.Overwrite, WebpFrameDisposeMode.None, SolidBgra(4, 4, 0, 0, 255, 255))
            AssertPixel(f0.Bitmap, 1, 1, 255, 255, 0, 0)
            AssertPixel(f0.Bitmap, 10, 10, 0, 0, 0, 0)
        End Using
        Using f1 As WebpCompositedFrame = compositor.CompositePixels(
            1, 4, 4, 8, 8, 40, WebpFrameBlendMode.Overwrite, WebpFrameDisposeMode.None, SolidBgra(8, 8, 0, 255, 0, 255))
            AssertPixel(f1.Bitmap, 10, 10, 255, 0, 255, 0)
        End Using

        ' Implicit loop restart when frameIndex = 0 clears full canvas first.
        Using looped As WebpCompositedFrame = compositor.CompositePixels(
            0, 0, 0, 4, 4, 40, WebpFrameBlendMode.AlphaBlend, WebpFrameDisposeMode.None, SolidBgra(4, 4, 0, 0, 255, 255))
            AssertPixel(looped.Bitmap, 1, 1, 255, 255, 0, 0)
            AssertPixel(looped.Bitmap, 10, 10, 0, 0, 0, 0)
        End Using

        ' Explicit ResetForLoop clears full canvas and pending disposal.
        Using f1Again As WebpCompositedFrame = compositor.CompositePixels(
            1, 4, 4, 8, 8, 40, WebpFrameBlendMode.Overwrite, WebpFrameDisposeMode.DisposeToBackground, SolidBgra(8, 8, 255, 0, 0, 255))
            AssertPixel(f1Again.Bitmap, 10, 10, 255, 0, 0, 255)
        End Using
        compositor.ResetForLoop()
        Using snapshot As Bitmap = compositor.CreateDetachedBitmap()
            AssertPixel(snapshot, 1, 1, 0, 0, 0, 0)
            AssertPixel(snapshot, 10, 10, 0, 0, 0, 0)
        End Using
    End Sub

    <Fact>
    Public Sub Normalizes_browser_minimum_frame_delay()
        For Each raw As Integer In {-1, 0, 1, 9, 10}
            Assert.Equal(100, WebpAnimationCompositor.NormalizeFrameDelayMs(raw))
        Next
        For Each raw As Integer In {11, 16, 40, 100, 500}
            Assert.Equal(raw, WebpAnimationCompositor.NormalizeFrameDelayMs(raw))
        Next

        Dim chunk As Byte() = EncodeLosslessWebpChunks(4, 4, SolidBgra(4, 4, 0, 0, 255, 255))
        Dim data As Byte() = BuildAnimatedWebp(4, 4, hasAlpha:=False, bgra:=New Byte() {0, 0, 0, 0},
                                               loopCount:=0US, frames:=New Byte()() {
                                                   BuildAnmfPayload(0, 0, 4, 4, 0, 2, chunk),
                                                   BuildAnmfPayload(0, 0, 4, 4, 10, 2, chunk),
                                                   BuildAnmfPayload(0, 0, 4, 4, 11, 2, chunk),
                                                   BuildAnmfPayload(0, 0, 4, 4, 40, 2, chunk)
                                               })
        Using stream As New MemoryStream(data)
            Dim index As WebpAnimationIndex = WebpAnimationIndex.Read(stream)
            Assert.NotNull(index)
            Dim compositor As New WebpAnimationCompositor(index)
            Dim expected As Integer() = {100, 100, 11, 40}
            For i As Integer = 0 To expected.Length - 1
                Using f As WebpCompositedFrame = compositor.CompositeFrame(stream, index, i)
                    Assert.False(f.WasDamaged)
                    Assert.Equal(expected(i), f.DurationMs)
                End Using
            Next
        End Using
    End Sub

    <Fact>
    Public Sub Damaged_frame_preserves_last_good_canvas_without_crashing()
        Dim goodRedChunk As Byte() = EncodeLosslessWebpChunks(8, 8, SolidBgra(8, 8, 0, 0, 255, 255))
        Dim goodBlueChunk As Byte() = EncodeLosslessWebpChunks(4, 4, SolidBgra(4, 4, 255, 0, 0, 255))
        Dim corruptChunk As Byte() = {&H56, &H50, &H38, &H4C, 8, 0, 0, 0, &HFF, &HFE, &HFD, &HFC, &H1, &H2, &H3, &H4}

        ' Fresh compositor with corrupt frame 0 returns a valid transparent bitmap without throwing.
        Dim badStartEntry As New WebpFrameEntry(0, 16, 0, 0, 8, 8, 40, WebpFrameBlendMode.Overwrite, WebpFrameDisposeMode.None)
        Dim freshCompositor As New WebpAnimationCompositor(8, 8)
        Using badStart As WebpCompositedFrame = freshCompositor.CompositeEncodedFrame(0, badStartEntry, New Byte() {1, 2, 3, 4})
            Assert.True(badStart.WasDamaged)
            Assert.NotNull(badStart.Bitmap)
            AssertPixel(badStart.Bitmap, 2, 2, 0, 0, 0, 0)
        End Using

        ' Corrupt middle frame preserves last good canvas AND leaves pending disposal intact.
        Dim data As Byte() = BuildAnimatedWebp(8, 8, hasAlpha:=True, bgra:=New Byte() {0, 0, 0, 0},
                                               loopCount:=0US, frames:=New Byte()() {
                                                   BuildAnmfPayload(0, 0, 8, 8, 40, &H3, goodRedChunk),
                                                   BuildAnmfPayload(0, 0, 8, 8, 40, &H2, corruptChunk),
                                                   BuildAnmfPayload(0, 0, 4, 4, 40, &H2, goodBlueChunk)
                                               })
        Using stream As New MemoryStream(data)
            Dim index As WebpAnimationIndex = WebpAnimationIndex.Read(stream)
            Assert.NotNull(index)
            Dim compositor As New WebpAnimationCompositor(index)

            Using f0 As WebpCompositedFrame = compositor.CompositeFrame(stream, index, 0)
                Assert.False(f0.WasDamaged)
                AssertPixel(f0.Bitmap, 2, 2, 255, 255, 0, 0)
                AssertPixel(f0.Bitmap, 6, 6, 255, 255, 0, 0)
            End Using

            Using f1 As WebpCompositedFrame = compositor.CompositeFrame(stream, index, 1)
                Assert.True(f1.WasDamaged)
                AssertPixel(f1.Bitmap, 2, 2, 255, 255, 0, 0)
                AssertPixel(f1.Bitmap, 6, 6, 255, 255, 0, 0)
            End Using

            ' Frame 2 applies frame 0's pending DisposeToBackground before drawing blue at (0,0,4,4).
            Using f2 As WebpCompositedFrame = compositor.CompositeFrame(stream, index, 2)
                Assert.False(f2.WasDamaged)
                AssertPixel(f2.Bitmap, 1, 1, 255, 0, 0, 255)
                AssertPixel(f2.Bitmap, 6, 6, 0, 0, 0, 0)
            End Using
        End Using

        ' Decoder exception + corrupt frame 0 on loop restart preserve the last good canvas.
        Dim throwingDecoder As Func(Of Byte(), WebpDecodedFramePixels) =
            Function(bytes As Byte()) As WebpDecodedFramePixels
                Throw New InvalidOperationException("Simulated decode failure")
            End Function
        Dim resilientCompositor As New WebpAnimationCompositor(8, 8, throwingDecoder)
        Using f0 As WebpCompositedFrame = resilientCompositor.CompositePixels(
            0, 0, 0, 8, 8, 40, WebpFrameBlendMode.Overwrite, WebpFrameDisposeMode.None, SolidBgra(8, 8, 0, 128, 255, 255))
            Assert.False(f0.WasDamaged)
            AssertPixel(f0.Bitmap, 3, 3, 255, 255, 128, 0)
        End Using
        Using badLoop As WebpCompositedFrame = resilientCompositor.CompositeEncodedFrame(0, badStartEntry, New Byte() {9, 8, 7, 6})
            Assert.True(badLoop.WasDamaged)
            AssertPixel(badLoop.Bitmap, 3, 3, 255, 255, 128, 0)
        End Using
    End Sub

End Class
#End If
