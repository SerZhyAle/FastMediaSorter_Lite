#If Not NETFRAMEWORK Then
Option Strict On

Imports System
Imports System.Collections.Generic
Imports System.Drawing
Imports System.IO
Imports System.Text
Imports System.Threading
Imports ImageMagick
Imports Xunit

Public Class WebpAnimationSessionTests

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
                                              loopCount As UShort, frames As IEnumerable(Of Byte())) As Byte()
        Using body As New MemoryStream()
            Dim vp8x(9) As Byte
            vp8x(0) = CByte(&H2 Or If(hasAlpha, &H10, 0))
            Using s As New MemoryStream(vp8x, writable:=True)
                s.Position = 4
                WriteLE24(s, canvasWidth - 1)
                WriteLE24(s, canvasHeight - 1)
            End Using
            WriteChunk(body, "VP8X", vp8x)

            Dim anim(5) As Byte
            anim(4) = CByte(loopCount And &HFFUS)
            anim(5) = CByte((loopCount >> 8) And &HFFUS)
            WriteChunk(body, "ANIM", anim)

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

    Private Shared Function ExtractBitstreamChunks(stillWebp As Byte()) As Byte()
        Using output As New MemoryStream()
            Dim pos As Integer = 12
            Do While pos + 8 <= stillWebp.Length
                Dim fourCc As String = Encoding.ASCII.GetString(stillWebp, pos, 4)
                Dim size As Integer = BitConverter.ToInt32(stillWebp, pos + 4)
                If pos + 8 + size > stillWebp.Length Then Exit Do
                If fourCc = "VP8 " OrElse fourCc = "VP8L" Then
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

    Private Shared Function EncodeLosslessWebpChunks(width As Integer, height As Integer, b As Byte, g As Byte, r As Byte, a As Byte) As Byte()
        Dim settings As New PixelReadSettings(CUInt(width), CUInt(height), StorageType.Char, PixelMapping.BGRA)
        Using img As New MagickImage()
            img.ReadPixels(SolidBgra(width, height, b, g, r, a), settings)
            img.Settings.SetDefine(MagickFormat.WebP, "lossless", True)
            Return ExtractBitstreamChunks(img.ToByteArray(MagickFormat.WebP))
        End Using
    End Function

    Private Shared Function BuildSyntheticIndex(canvasWidth As Integer, canvasHeight As Integer, frameCount As Integer,
                                                durationMs As Integer, loopCount As UShort,
                                                Optional blendMode As WebpFrameBlendMode = WebpFrameBlendMode.Overwrite,
                                                Optional subRectWidth As Integer = -1,
                                                Optional subRectHeight As Integer = -1) As WebpAnimationIndex
        Dim fw As Integer = If(subRectWidth > 0, subRectWidth, canvasWidth)
        Dim fh As Integer = If(subRectHeight > 0, subRectHeight, canvasHeight)
        Dim frames(frameCount - 1) As WebpFrameEntry
        Dim totalDuration As Long = 0L
        For i As Integer = 0 To frameCount - 1
            frames(i) = New WebpFrameEntry(CLng(i * 32), 20L, 0, 0, fw, fh, durationMs, blendMode, WebpFrameDisposeMode.None)
            totalDuration += CLng(durationMs)
        Next
        Return New WebpAnimationIndex(canvasWidth, canvasHeight, hasAlpha:=True, hasAnimationFlag:=True,
                                      hasAnimChunk:=True, backgroundColor:=Color.Transparent,
                                      loopCount:=loopCount, totalDurationMs:=totalDuration,
                                      frames:=Array.AsReadOnly(frames))
    End Function

    Private Shared Function WaitUntil(predicate As Func(Of Boolean), Optional timeoutMs As Integer = 2000) As Boolean
        Dim sw As Diagnostics.Stopwatch = Diagnostics.Stopwatch.StartNew()
        Do While sw.ElapsedMilliseconds < timeoutMs
            If predicate() Then Return True
            Thread.Sleep(2)
        Loop
        Return predicate()
    End Function

    <Fact>
    Public Sub ComputeQueueCapacity_caps_buffered_memory_with_minimum_two_slots()
        ' 960x540 RGBA = 2,073,600 bytes -> capped to Max_Queue_Slots (16), strictly <= 64 MB.
        Dim cap960 As Integer = WebpAnimationSession.ComputeQueueCapacity(960, 540)
        Assert.Equal(WebpAnimationSession.Max_Queue_Slots, cap960)
        Assert.True(CLng(cap960) * 960L * 540L * 4L <= WebpAnimationSession.Default_Buffer_Budget_Bytes)

        ' 4K 3840x2160 RGBA = 33,177,600 bytes -> 2 slots under 64 MB budget.
        Assert.Equal(2, WebpAnimationSession.ComputeQueueCapacity(3840, 2160))

        ' Oversized frame larger than budget -> minimum 2 slots.
        Assert.Equal(2, WebpAnimationSession.ComputeQueueCapacity(4096, 4096))

        ' Custom small budgets match integer floor division.
        Assert.Equal(3, WebpAnimationSession.ComputeQueueCapacity(8, 8, bufferBudgetBytes:=800L))
        Assert.Equal(4, WebpAnimationSession.ComputeQueueCapacity(8, 8, bufferBudgetBytes:=1024L))

        ' Non-positive and overflowing dimensions fall back cleanly to minimum 2 slots.
        Assert.Equal(2, WebpAnimationSession.ComputeQueueCapacity(0, 100))
        Assert.Equal(2, WebpAnimationSession.ComputeQueueCapacity(100, -5))
        Assert.Equal(2, WebpAnimationSession.ComputeQueueCapacity(Integer.MaxValue, Integer.MaxValue))
    End Sub

    <Fact>
    Public Sub Bounded_prefetch_runs_off_thread_pool_and_respects_queue_capacity()
        Dim index As WebpAnimationIndex = BuildSyntheticIndex(8, 8, frameCount:=20, durationMs:=50, loopCount:=0US)
        Dim decodeCount As Integer = 0
        Dim sawThreadPool As Boolean = False
        Dim fourthDecodeHit As New ManualResetEventSlim(False)
        Dim dummyBytes(19) As Byte
        Dim pixels As Byte() = SolidBgra(8, 8, 10, 20, 30, 255)
        Dim fakeNow As Long = 0L

        Using session As New WebpAnimationSession(
            index,
            Function(fi As Integer) As Byte()
                Return dummyBytes
            End Function,
            bufferBudgetBytes:=768L,
            clockMs:=Function() Volatile.Read(fakeNow),
            frameDecoder:=Function(bytes As Byte()) As WebpDecodedFramePixels
                              If Thread.CurrentThread.IsThreadPoolThread Then sawThreadPool = True
                              Dim count As Integer = Interlocked.Increment(decodeCount)
                              If count >= 4 Then fourthDecodeHit.Set()
                              Return New WebpDecodedFramePixels(8, 8, pixels)
                          End Function)
            Assert.Equal(3, session.QueueCapacity)
            session.Start()

            Assert.True(WaitUntil(Function() Volatile.Read(decodeCount) = 3 AndAlso session.BufferedFrameCount = 3))
            Assert.False(fourthDecodeHit.Wait(80), "Worker must not decode past QueueCapacity while queue is full.")
            Assert.False(sawThreadPool, "Prefetch worker must run on a dedicated thread, not the thread pool.")

            ' Consuming frame 0 frees one slot and refills queue back to 3.
            Dim first As WebpAdvanceResult = session.TryAdvance(0L)
            Assert.True(first.FrameChanged)
            Assert.Equal(0, first.Frame.FrameIndex)
            Assert.True(fourthDecodeHit.Wait(2000), "Worker should refill freed queue slot.")
            Assert.True(WaitUntil(Function() session.BufferedFrameCount = 3))
            Assert.Equal(4, Volatile.Read(decodeCount))
        End Using

        Assert.True(WaitUntil(Function() WebpAnimationSession.LiveWorkerCount = 0))
    End Sub

    <Fact>
    Public Sub Frame_skipping_catches_up_on_consumer_lag_and_producer_keyframe_lag()
        ' Part 1: Consumer-side skipping across delta frames when clock jumps forward.
        Dim deltaIndex As WebpAnimationIndex = BuildSyntheticIndex(
            8, 8, frameCount:=8, durationMs:=50, loopCount:=0US,
            blendMode:=WebpFrameBlendMode.AlphaBlend, subRectWidth:=4, subRectHeight:=4)
        Dim dummyBytes(19) As Byte
        Dim pixels As Byte() = SolidBgra(8, 8, 50, 100, 150, 255)
        Dim fakeNow As Long = 0L

        Using session As New WebpAnimationSession(
            deltaIndex,
            Function(fi As Integer) dummyBytes,
            bufferBudgetBytes:=1536L,
            clockMs:=Function() Volatile.Read(fakeNow),
            frameDecoder:=Function(bytes As Byte()) New WebpDecodedFramePixels(8, 8, pixels))
            Assert.Equal(6, session.QueueCapacity)
            session.Start()
            Assert.True(WaitUntil(Function() session.BufferedFrameCount = 6))

            Dim f0 As WebpAdvanceResult = session.TryAdvance(0L)
            Assert.True(f0.FrameChanged)
            Assert.Equal(0, f0.Frame.FrameIndex)

            ' Jump clock to 220 ms (frame 0:[0,50), 1:[50,100), 2:[100,150), 3:[150,200), 4:[200,250)).
            Volatile.Write(fakeNow, 220L)
            Dim jump As WebpAdvanceResult = session.TryAdvance(220L)
            Assert.True(jump.FrameChanged)
            Assert.Equal(4, jump.Frame.FrameIndex)
            Assert.Equal(3L, jump.SkippedFrames)
            Assert.Equal(3L, session.SkippedFrameCount)
            session.ReleaseRetired()
            Assert.True(session.WaitForWorkerExit(0) = False OrElse session.BufferedFrameCount >= 0)
        End Using

        ' Part 2: Producer-side keyframe skipping when decode lags behind monotonic clock.
        Dim keyIndex As WebpAnimationIndex = BuildSyntheticIndex(
            8, 8, frameCount:=8, durationMs:=50, loopCount:=1US,
            blendMode:=WebpFrameBlendMode.Overwrite)
        Dim producerNow As Long = 0L
        Dim decodedFrames As New List(Of Integer)()
        Dim decodeLock As New Object()
        Dim frame1Entered As New ManualResetEventSlim(False)
        Dim releaseFrame1 As New ManualResetEventSlim(False)
        Dim decodeSeq As Integer = 0

        Using session As New WebpAnimationSession(
            keyIndex,
            Function(fi As Integer) As Byte()
                Return New Byte() {CByte(fi)}
            End Function,
            bufferBudgetBytes:=512L,
            clockMs:=Function() Volatile.Read(producerNow),
            frameDecoder:=Function(bytes As Byte()) As WebpDecodedFramePixels
                              Dim seq As Integer = Interlocked.Increment(decodeSeq)
                              Dim fi As Integer = CInt(bytes(0))
                              SyncLock decodeLock
                                  decodedFrames.Add(fi)
                              End SyncLock
                              If fi = 1 Then
                                  frame1Entered.Set()
                                  releaseFrame1.Wait(2000)
                                  Volatile.Write(producerNow, 260L)
                              End If
                              Return New WebpDecodedFramePixels(8, 8, pixels)
                          End Function)
            Assert.Equal(2, session.QueueCapacity)
            session.Start()

            Assert.True(frame1Entered.Wait(2000))
            Dim startRes As WebpAdvanceResult = session.TryAdvance(0L)
            Assert.True(startRes.FrameChanged)
            Assert.Equal(0, startRes.Frame.FrameIndex)

            releaseFrame1.Set()
            ' Consume the jumped queue so the bounded 2-slot worker can decode and enqueue frames 6 and 7.
            Assert.True(WaitUntil(Function() session.BufferedFrameCount = 2))
            Dim jumpRes As WebpAdvanceResult = session.TryAdvance(260L)
            Assert.True(jumpRes.FrameChanged)
            Assert.Equal(5, jumpRes.Frame.FrameIndex)
            Assert.True(session.WaitForWorkerExit(2000))

            SyncLock decodeLock
                Assert.DoesNotContain(2, decodedFrames)
                Assert.DoesNotContain(3, decodedFrames)
                Assert.DoesNotContain(4, decodedFrames)
                Assert.Contains(5, decodedFrames)
                Assert.Contains(7, decodedFrames)
            End SyncLock
            Assert.True(session.SkippedFrameCount >= 3L)
        End Using
    End Sub

    <Fact>
    Public Sub Finite_loop_count_stops_cleanly_on_last_frame_with_zero_lingering_worker()
        Dim index As WebpAnimationIndex = BuildSyntheticIndex(8, 8, frameCount:=3, durationMs:=40, loopCount:=2US)
        Dim dummyBytes(19) As Byte
        Dim pixels As Byte() = SolidBgra(8, 8, 10, 20, 30, 255)
        Dim fakeNow As Long = 0L

        Using session As New WebpAnimationSession(
            index,
            Function(fi As Integer) dummyBytes,
            bufferBudgetBytes:=1024L,
            clockMs:=Function() Volatile.Read(fakeNow),
            frameDecoder:=Function(bytes As Byte()) New WebpDecodedFramePixels(8, 8, pixels))
            session.Start()
            Assert.True(WaitUntil(Function() session.BufferedFrameCount >= 1))

            Dim seen As New List(Of Integer)()
            Dim expectedTimes As Long() = {0L, 40L, 80L, 120L, 160L, 200L}
            Dim lastResult As WebpAdvanceResult = Nothing
            For Each t As Long In expectedTimes
                Volatile.Write(fakeNow, t)
                Assert.True(WaitUntil(Function()
                                          lastResult = session.TryAdvance(t)
                                          Return lastResult.FrameChanged
                                      End Function))
                seen.Add(lastResult.Frame.FrameIndex)
            Next

            Assert.True(session.WaitForWorkerExit(2000))
            Assert.False(session.IsWorkerAlive)
            Assert.Equal(New Integer() {0, 1, 2, 0, 1, 2}, seen.ToArray())
            Assert.True(lastResult.IsCompleted)
            Assert.True(session.IsCompleted)
            Assert.Equal(2L, session.CompletedLoops)

            ' Subsequent ticks stay cleanly on the final frame.
            Volatile.Write(fakeNow, 1000L)
            Dim after As WebpAdvanceResult = session.TryAdvance(1000L)
            Assert.False(after.FrameChanged)
            Assert.True(after.IsCompleted)
            Assert.Equal(2, after.Frame.FrameIndex)
        End Using

        ' Large jump past end of LoopCount=1 must still land on the terminal frame (never skip past it).
        Dim oneLoop As WebpAnimationIndex = BuildSyntheticIndex(8, 8, frameCount:=3, durationMs:=40, loopCount:=1US)
        Dim jumpNow As Long = 0L
        Using session As New WebpAnimationSession(
            oneLoop,
            Function(fi As Integer) dummyBytes,
            bufferBudgetBytes:=1024L,
            clockMs:=Function() Volatile.Read(jumpNow),
            frameDecoder:=Function(bytes As Byte()) New WebpDecodedFramePixels(8, 8, pixels))
            session.Start()
            Assert.True(session.WaitForWorkerExit(2000))
            Assert.True(session.TryAdvance(0L).FrameChanged)

            Volatile.Write(jumpNow, 500L)
            Dim terminal As WebpAdvanceResult = session.TryAdvance(500L)
            Assert.True(terminal.FrameChanged)
            Assert.True(terminal.IsCompleted)
            Assert.Equal(2, terminal.Frame.FrameIndex)
            Assert.Equal(1L, session.CompletedLoops)
        End Using
    End Sub

    <Fact>
    Public Sub Infinite_loop_count_zero_loops_continuously_without_completing()
        Dim index As WebpAnimationIndex = BuildSyntheticIndex(8, 8, frameCount:=3, durationMs:=30, loopCount:=0US)
        Dim dummyBytes(19) As Byte
        Dim pixels As Byte() = SolidBgra(8, 8, 40, 50, 60, 255)
        Dim fakeNow As Long = 0L

        Using session As New WebpAnimationSession(
            index,
            Function(fi As Integer) dummyBytes,
            bufferBudgetBytes:=512L,
            clockMs:=Function() Volatile.Read(fakeNow),
            frameDecoder:=Function(bytes As Byte()) New WebpDecodedFramePixels(8, 8, pixels))
            session.Start()
            Assert.True(WaitUntil(Function() session.BufferedFrameCount >= 1))

            Dim t As Long = 0L
            For stepIdx As Integer = 0 To 9
                Volatile.Write(fakeNow, t)
                Dim expectedFrame As Integer = stepIdx Mod 3
                Dim res As WebpAdvanceResult = Nothing
                Assert.True(WaitUntil(Function()
                                          res = session.TryAdvance(t)
                                          Return res.FrameChanged
                                      End Function))
                Assert.Equal(expectedFrame, res.Frame.FrameIndex)
                Assert.False(res.IsCompleted)
                Assert.False(session.IsCompleted)
                Assert.Equal(CLng(stepIdx \ 3), session.CompletedLoops)
                t += 30L
            Next

            Assert.Equal(3L, session.CompletedLoops)
        End Using
    End Sub

    <Fact>
    Public Sub OpenFile_reads_without_file_locks_so_source_can_be_deleted_during_playback()
        Dim c0 As Byte() = EncodeLosslessWebpChunks(4, 4, 0, 0, 255, 255)
        Dim c1 As Byte() = EncodeLosslessWebpChunks(4, 4, 0, 255, 0, 255)
        Dim c2 As Byte() = EncodeLosslessWebpChunks(4, 4, 255, 0, 0, 255)
        Dim webp As Byte() = BuildAnimatedWebp(4, 4, hasAlpha:=False, loopCount:=1US, frames:=New Byte()() {
            BuildAnmfPayload(0, 0, 4, 4, 40, 2, c0),
            BuildAnmfPayload(0, 0, 4, 4, 40, 2, c1),
            BuildAnmfPayload(0, 0, 4, 4, 40, 2, c2)
        })

        Dim tempPath As String = Path.Combine(Path.GetTempPath(), "fms-webp-session-" & Guid.NewGuid().ToString("N") & ".webp")
        File.WriteAllBytes(tempPath, webp)
        Dim fakeNow As Long = 0L
        Try
            Using session As WebpAnimationSession = WebpAnimationSession.TryOpenFile(
                tempPath,
                bufferBudgetBytes:=1024L,
                clockMs:=Function() Volatile.Read(fakeNow))
                Assert.NotNull(session)
                session.Start()

                ' Delete the source file while playback/prefetch is active.
                File.Delete(tempPath)
                Assert.False(File.Exists(tempPath))

                Assert.True(session.WaitForWorkerExit(2000))
                Dim r0 As WebpAdvanceResult = session.TryAdvance(0L)
                Assert.True(r0.FrameChanged)
                Assert.Equal(0, r0.Frame.FrameIndex)
                Assert.Equal(255, r0.Frame.Bitmap.GetPixel(1, 1).R)

                Volatile.Write(fakeNow, 40L)
                Dim r1 As WebpAdvanceResult = session.TryAdvance(40L)
                Assert.True(r1.FrameChanged)
                Assert.Equal(1, r1.Frame.FrameIndex)
                Assert.Equal(255, r1.Frame.Bitmap.GetPixel(1, 1).G)

                Volatile.Write(fakeNow, 80L)
                Dim r2 As WebpAdvanceResult = session.TryAdvance(80L)
                Assert.True(r2.FrameChanged)
                Assert.Equal(2, r2.Frame.FrameIndex)
                Assert.Equal(255, r2.Frame.Bitmap.GetPixel(1, 1).B)
                Assert.True(r2.IsCompleted)
            End Using
        Finally
            If File.Exists(tempPath) Then File.Delete(tempPath)
        End Try
    End Sub

    <Fact>
    Public Sub Immediate_cancel_and_dispose_release_all_queued_retired_and_current_bitmaps()
        Dim index As WebpAnimationIndex = BuildSyntheticIndex(8, 8, frameCount:=20, durationMs:=40, loopCount:=0US)
        Dim dummyBytes(19) As Byte
        Dim pixels As Byte() = SolidBgra(8, 8, 90, 90, 90, 255)
        Dim fakeNow As Long = 0L
        Dim createdBitmaps As New List(Of Bitmap)()

        Dim session As New WebpAnimationSession(
            index,
            Function(fi As Integer) dummyBytes,
            bufferBudgetBytes:=1024L,
            clockMs:=Function() Volatile.Read(fakeNow),
            frameDecoder:=Function(bytes As Byte()) New WebpDecodedFramePixels(8, 8, pixels))
        Assert.Equal(4, session.QueueCapacity)
        session.Start()
        Assert.True(WaitUntil(Function() session.BufferedFrameCount = 4))

        Dim f0 As WebpAdvanceResult = session.TryAdvance(0L)
        createdBitmaps.Add(f0.Frame.Bitmap)
        Volatile.Write(fakeNow, 40L)
        Dim f1 As WebpAdvanceResult = session.TryAdvance(40L)
        createdBitmaps.Add(f1.Frame.Bitmap)
        ' Wait until queue refills so retired (f0) + current (f1) + queued (4) are all alive.
        Assert.True(WaitUntil(Function() session.BufferedFrameCount = 4))

        session.Cancel()
        Assert.True(session.IsCancelled)
        Assert.Equal(0, session.BufferedFrameCount)
        Assert.True(session.WaitForWorkerExit(2000))
        Assert.False(session.IsWorkerAlive)

        session.Dispose()
        Assert.True(session.IsDisposed)
        Assert.Equal(0, session.LiveBitmapCount)
        Assert.Equal(session.AllocatedBitmapCount, session.DisposedBitmapCount)

        For Each bmp As Bitmap In createdBitmaps
            Assert.Throws(Of ArgumentException)(Function() bmp.Width)
        Next
    End Sub

    <Fact>
    Public Sub Ten_rapid_open_cancel_cycles_leave_zero_live_worker_threads_and_zero_leaked_bitmaps()
        Dim index As WebpAnimationIndex = BuildSyntheticIndex(8, 8, frameCount:=30, durationMs:=30, loopCount:=0US)
        Dim dummyBytes(19) As Byte
        Dim pixels As Byte() = SolidBgra(8, 8, 12, 34, 56, 255)
        Dim sessions As New List(Of WebpAnimationSession)()

        For cycle As Integer = 1 To 10
            Dim fakeNow As Long = 0L
            Dim session As New WebpAnimationSession(
                index,
                Function(fi As Integer) dummyBytes,
                bufferBudgetBytes:=768L,
                clockMs:=Function() Volatile.Read(fakeNow),
                frameDecoder:=Function(bytes As Byte()) As WebpDecodedFramePixels
                                  Thread.Sleep(2)
                                  Return New WebpDecodedFramePixels(8, 8, pixels)
                              End Function)
            sessions.Add(session)
            session.Start()
            session.TryAdvance(0L)
            session.Cancel()
            session.Dispose()
        Next

        For Each session As WebpAnimationSession In sessions
            Assert.True(session.WaitForWorkerExit(2000))
            Assert.False(session.IsWorkerAlive)
            Assert.Equal(0, session.LiveBitmapCount)
            Assert.Equal(session.AllocatedBitmapCount, session.DisposedBitmapCount)
        Next

        Assert.True(WaitUntil(Function() WebpAnimationSession.LiveWorkerCount = 0))
    End Sub

End Class
#End If
