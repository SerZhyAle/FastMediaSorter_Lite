#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Drawing
Imports System.Drawing.Imaging
Imports System.Runtime.InteropServices
Imports System.Threading

' In-app video frame extraction for the panel's thumbnails (FMSWIN-0637), the rung after the
' shell's two passes: a video Windows has no thumbnail handler for (an MKV or TS on a machine
' without a codec pack) has no picture otherwise. The recipe is FMS_A's, the Android viewer of
' the same family, which grabs a frame at candidate seek offsets and skips a black one:
'   P:\ANDROID\FastMediaSorter_mob_v2 app_v2 utils/VideoFrameExtractionPolicy.kt -
'   SEEK_OFFSETS_US 5/15/30 s, DARKNESS_LUMA_THRESHOLD 15/255 over a 64x64 downscale.
' The Windows analog of Android's MediaMetadataRetriever is the LibVLC the viewer already
' ships and plays every video with, driven headless through LibVLCSharp's vmem callbacks:
' no window, no video surface, no temp file - the frame arrives in an unmanaged RV32 buffer
' a display callback copies out. (TakeSnapshot over a dummy vout returns failure on the
' shipped 3.0.21 runtime - measured, see the ticket's evidence log.)
'
' Everything here is blocking and belongs on a panel thumbnail worker (STA); the loader owns
' that. One grab runs at a time (grab_Gate): the callback state below belongs to whichever
' attempt holds it. THE DISPLAY CALLBACK NEVER TAKES THAT GATE - GrabAt holds it while it
' waits on frame_Ready, so a display that reached for the same gate would deadlock the grab
' into its own watchdog. Ordering is what makes the lock-free hand-over safe instead:
' GrabAt clears frame_Copied before Play (no LibVLC thread of this player exists yet),
' displays are serialized on the player's own vout thread, and frame_Ready.Set happens
' after frame_Copied was written, so a waiter that saw the event reads finished bytes.

''' <summary>
''' The last rung of <see cref="ThumbnailService.Render"/> for a video the shell answered
''' nothing for. Never throws, never shows a window, never plays audio: "no frame" and
''' "LibVLC failed" are the same answer to a grid, which falls back to the kind's glyph.
''' </summary>
Friend Module VideoThumbnailGrabber

    ''' <summary>FMS_A's candidate seek positions, plus the final 0 s for a file shorter
    ''' than 5 s: a start-time past the file's end is an immediate Ended with no frame
    ''' (measured on the shipped runtime).</summary>
    Friend ReadOnly SeekOffsetsSeconds As Integer() = {5, 15, 30, 0}

    ''' <summary>FMS_A's dark-frame verdict: a mean BT.601 luma (0..1) below this is a
    ''' black leader or a fade, not the picture the user expects on the card.</summary>
    Friend Const Dark_Luma_Threshold As Double = 15.0R / 255.0R

    ''' <summary>The sample grid of the darkness check (FMS_A's downscale side).</summary>
    Friend Const Darkness_Grid_Side As Integer = 64

    ''' <summary>How long one seek offset may wait for its first frame. A local file
    ''' shows one in a few hundred milliseconds; this is the ceiling for a slow share.</summary>
    Friend Const Attempt_Wait_Ms As Integer = 6000

    ''' <summary>The ceiling over the whole grab, dark-frame retries included. The panel's
    ''' queue is replaced as the visible range changes; a stuck file must not hold a worker
    ''' for the offsets' full worst case.</summary>
    Friend Const Total_Budget_Ms As Integer = 18000

    ''' <summary>A frame wider or taller than this is refused, like the shell's own
    ''' <c>FromHandle</c> guard: a hostile file must not allocate gigabytes for one card.</summary>
    Friend Const Max_Frame_Side As Integer = 8192

    ' ---- The LibVLC pipeline: one process-wide instance, one grab at a time. ----

    Private ReadOnly grab_Gate As New Object()
    Private lib_Vlc As LibVLCSharp.Shared.LibVLC
    Private lib_Vlc_Broken As Boolean

    ' The delegates must outlive every player that holds their function pointers, so they
    ' are Shared and created exactly once (a collected delegate is a crash inside LibVLC).
    Private ReadOnly format_Callback As LibVLCSharp.Shared.MediaPlayer.LibVLCVideoFormatCb =
        AddressOf OnFormat
    Private ReadOnly cleanup_Callback As LibVLCSharp.Shared.MediaPlayer.LibVLCVideoCleanupCb =
        AddressOf OnCleanup
    Private ReadOnly lock_Callback As LibVLCSharp.Shared.MediaPlayer.LibVLCVideoLockCb =
        AddressOf OnLock
    Private ReadOnly unlock_Callback As LibVLCSharp.Shared.MediaPlayer.LibVLCVideoUnlockCb =
        AddressOf OnUnlock
    Private ReadOnly display_Callback As LibVLCSharp.Shared.MediaPlayer.LibVLCVideoDisplayCb =
        AddressOf OnDisplay

    ' Written by the LibVLC threads of the attempt that holds grab_Gate, read by that attempt
    ' after frame_Ready was seen (ordering, not a lock - see the header).
    Private frame_Buffer As IntPtr = IntPtr.Zero
    Private frame_Copied As Boolean
    Private ReadOnly frame_Ready As New ManualResetEvent(False)

    ''' <summary>One attempt's answer: a copy of the frame's bytes and the geometry it was
    ''' captured with (fields of the shared pipeline change only under grab_Gate, and a
    ''' later attempt changes them - a caller reads its own snapshot, not the fields).</summary>
    Private Structure FrameShot
        Friend Bytes As Byte()
        Friend Width As Integer
        Friend Height As Integer
        Friend Stride As Integer
    End Structure

    ''' <summary>
    ''' A frame of the video at <paramref name="path"/>, its longer side at most
    ''' <paramref name="px"/>, or Nothing when there is no frame to be had (no VLC runtime,
    ''' an unreadable file, every offset timed out). The caller owns the bitmap.
    ''' </summary>
    Friend Function TryGrab(path As String, px As Integer) As Bitmap
        If String.IsNullOrEmpty(path) OrElse px < 16 Then Return Nothing
        If Not OptionalRuntimeManager.HasVlcRuntime() Then Return Nothing

        SyncLock grab_Gate
            If Not EnsureLibVlc() Then Return Nothing

            Dim started As Long = Environment.TickCount
            Dim last_Shot As FrameShot = Nothing

            For Each offset As Integer In SeekOffsetsSeconds
                Dim remaining As Integer = Total_Budget_Ms - CInt(Environment.TickCount - started)
                If remaining <= 0 Then Exit For

                Dim shot As FrameShot = GrabAt(offset, path, remaining)
                If shot.Bytes Is Nothing Then Continue For

                ' The first frame that is not dark wins; a dark one is remembered so a video
                ' that is genuinely dark still shows its own picture rather than the glyph.
                If Not IsDarkFrame(shot) Then
                    AppFileLogger.WriteLine("FMSWIN-0637 probe: video frame grabbed from " &
                                            path & " at " &
                                            offset.ToString(Globalization.CultureInfo.InvariantCulture) & " s")
                    Return FrameToBitmap(shot, px)
                End If
                last_Shot = shot
            Next

            If last_Shot.Bytes IsNot Nothing Then
                AppFileLogger.WriteLine("FMSWIN-0637 probe: only dark frames in " & path &
                                        ", serving the one at the last offset")
                Return FrameToBitmap(last_Shot, px)
            End If
            Return Nothing
        End SyncLock
    End Function

    ''' <summary>One seek offset: play at <paramref name="offset"/>, wait for the first
    ''' displayed frame, stop. The frame as a snapshot, or a shot with no bytes. Caller
    ''' holds grab_Gate.</summary>
    Private Function GrabAt(offset As Integer, path As String, wait_Ms As Integer) As FrameShot
        Dim options(1) As String
        options(0) = ":start-time=" & offset.ToString(Globalization.CultureInfo.InvariantCulture)
        options(1) = ":no-audio"

        Dim media As LibVLCSharp.Shared.Media = Nothing
        Dim player As LibVLCSharp.Shared.MediaPlayer = Nothing
        Try
            media = New LibVLCSharp.Shared.Media(lib_Vlc, path, LibVLCSharp.Shared.FromType.FromPath, options)
            player = New LibVLCSharp.Shared.MediaPlayer(media) With {
                .EnableKeyInput = False,
                .EnableMouseInput = False
            }

            frame_Copied = False
            frame_Ready.Reset()

            player.SetVideoFormatCallbacks(format_Callback, cleanup_Callback)
            player.SetVideoCallbacks(lock_Callback, unlock_Callback, display_Callback)
            player.Play()

            Dim deadline As Long = Environment.TickCount + wait_Ms
            While Not frame_Ready.WaitOne(50)
                If Environment.TickCount >= deadline Then Exit While
                ' A start-time past the file's end stops at once (the short-file case), and a
                ' corrupt file reports itself only through the state; both end the wait early.
                Dim state As LibVLCSharp.Shared.VLCState = player.State
                If state = LibVLCSharp.Shared.VLCState.Ended OrElse
                   state = LibVLCSharp.Shared.VLCState.Error OrElse
                   state = LibVLCSharp.Shared.VLCState.Stopped Then Exit While
            End While

            If Not frame_Copied Then Return Nothing
            Return New FrameShot With {
                .Bytes = last_Frame_Bytes,
                .Width = last_Frame_Width,
                .Height = last_Frame_Height,
                .Stride = last_Frame_Stride
            }
        Catch
            Return Nothing
        Finally
            Try
                player?.Stop()
            Catch
            End Try
            player?.Dispose()
            media?.Dispose()
        End Try
    End Function

    ''' <summary>True when the shot's mean luma is below <see cref="Dark_Luma_Threshold"/>.</summary>
    Private Function IsDarkFrame(shot As FrameShot) As Boolean
        Return MeanLumaOfFrame(shot.Bytes, shot.Width, shot.Height, shot.Stride) < Dark_Luma_Threshold
    End Function

    ''' <summary>Creates the shared instance once. A failed creation is not retried this
    ''' session - a machine where LibVLC will not load answers nothing for every video, and
    ''' re-throwing per thumbnail would only slow the panel down. Caller holds grab_Gate.</summary>
    Private Function EnsureLibVlc() As Boolean
        If lib_Vlc IsNot Nothing Then Return True
        If lib_Vlc_Broken Then Return False
        Try
            Dim vlc_Dir As String = OptionalRuntimeManager.GetVlcRuntimeDir()
            If vlc_Dir.Length = 0 Then
                lib_Vlc_Broken = True
                Return False
            End If
            LibVLCSharp.Shared.Core.Initialize(vlc_Dir)
            lib_Vlc = New LibVLCSharp.Shared.LibVLC("--no-audio", "--no-osd", "--quiet",
                                                     "--no-video-title-show", "--no-mouse-events",
                                                     "--no-stats")
            Return True
        Catch ex As Exception
            AppFileLogger.LogException("Video thumbnail LibVLC init failed", ex)
            lib_Vlc_Broken = True
            Return False
        End Try
    End Function

    ''' <summary>LibVLC offers its decoded format; RV32 (32-bit BGRA) is taken at the
    ''' proposed size, with a 32-byte aligned pitch as its docs recommend. Returns 0 to
    ''' refuse (LibVLC then fails the vout and the attempt times out or errors).</summary>
    Private Function OnFormat(ByRef opaque As IntPtr, chroma As IntPtr,
                              ByRef width As UInteger, ByRef height As UInteger,
                              ByRef pitch As UInteger, ByRef lines As UInteger) As UInteger
        If width = 0UI OrElse height = 0UI OrElse
           width > CUInt(Max_Frame_Side) OrElse height > CUInt(Max_Frame_Side) Then Return 0UI

        last_Frame_Width = CInt(width)
        last_Frame_Height = CInt(height)
        last_Frame_Stride = CInt(((width * 4UI) + 31UI) And Not 31UI)
        pitch = CUInt(last_Frame_Stride)
        lines = height

        Marshal.WriteByte(chroma, 0, CByte(AscW("R"c)))
        Marshal.WriteByte(chroma, 1, CByte(AscW("V"c)))
        Marshal.WriteByte(chroma, 2, CByte(AscW("3"c)))
        Marshal.WriteByte(chroma, 3, CByte(AscW("2"c)))

        FreeFrameBuffer()
        frame_Buffer = Marshal.AllocHGlobal(last_Frame_Stride * last_Frame_Height)
        ReDim last_Frame_Bytes((last_Frame_Width * 4 * last_Frame_Height) - 1)
        frame_Copied = False
        Return 1UI
    End Function

    Private Sub OnCleanup(ByRef opaque As IntPtr)
        FreeFrameBuffer()
    End Sub

    Private Function OnLock(opaque As IntPtr, planes As IntPtr) As IntPtr
        Marshal.WriteIntPtr(planes, 0, frame_Buffer)
        Return frame_Buffer
    End Function

    Private Sub OnUnlock(opaque As IntPtr, picture As IntPtr, planes As IntPtr)
    End Sub

    ''' <summary>One decoded frame is ready: copy it out and let the waiter go. Later frames
    ''' of the same attempt are ignored. Takes no lock - see the header for the ordering that
    ''' makes this safe; only the attempt that owns the player can be running here.</summary>
    Private Sub OnDisplay(opaque As IntPtr, picture As IntPtr)
        If frame_Copied Then Return
        If frame_Buffer = IntPtr.Zero OrElse last_Frame_Bytes Is Nothing Then Return
        For row As Integer = 0 To last_Frame_Height - 1
            Marshal.Copy(IntPtr.Add(frame_Buffer, row * last_Frame_Stride), last_Frame_Bytes,
                         row * last_Frame_Width * 4, last_Frame_Width * 4)
        Next
        frame_Copied = True
        frame_Ready.[Set]()
    End Sub

    Private Sub FreeFrameBuffer()
        If frame_Buffer <> IntPtr.Zero Then
            Marshal.FreeHGlobal(frame_Buffer)
            frame_Buffer = IntPtr.Zero
        End If
    End Sub

    ''' <summary>
    ''' The mean BT.601 luma (0..1) of an RV32 frame sampled on a
    ''' <see cref="Darkness_Grid_Side"/> grid, honouring <paramref name="stride"/> (the
    ''' aligned pitch pads rows past width*4). Pure - no LibVLC, no I/O - because the one
    ''' wrong answer a dark-frame check can give is the one a unit test catches.
    ''' </summary>
    Friend Function MeanLumaOfFrame(pixels As Byte(), width As Integer, height As Integer,
                                            stride As Integer) As Double
        If pixels Is Nothing OrElse width <= 0 OrElse height <= 0 Then Return 0.0R
        stride = Math.Max(stride, width * 4)

        Dim steps_X As Integer = Math.Min(Darkness_Grid_Side, width)
        Dim steps_Y As Integer = Math.Min(Darkness_Grid_Side, height)
        Dim sum As Double = 0.0R
        Dim samples As Integer = 0
        For iy As Integer = 0 To steps_Y - 1
            Dim y As Integer = CInt(CLng(iy) * (height - 1) \ Math.Max(1, steps_Y - 1))
            For ix As Integer = 0 To steps_X - 1
                Dim x As Integer = CInt(CLng(ix) * (width - 1) \ Math.Max(1, steps_X - 1))
                Dim at As Integer = y * stride + x * 4
                ' RV32 is BGRA in memory: blue, green, red, alpha.
                Dim blue As Double = pixels(at)
                Dim green As Double = pixels(at + 1)
                Dim red As Double = pixels(at + 2)
                sum += (0.299R * red + 0.587R * green + 0.114R * blue) / 255.0R
                samples += 1
            Next
        Next
        Return If(samples = 0, 0.0R, sum / samples)
    End Function

    ''' <summary>The frame as a bitmap, its longer side at most <paramref name="px"/> - the
    ''' same fit the picture fallback's decode goes through.</summary>
    Private Function FrameToBitmap(shot As FrameShot, px As Integer) As Bitmap
        Dim full As New Bitmap(shot.Width, shot.Height, PixelFormat.Format32bppPArgb)
        Try
            Dim area As New Rectangle(0, 0, shot.Width, shot.Height)
            Dim data As BitmapData = full.LockBits(area, ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb)
            Try
                For row As Integer = 0 To shot.Height - 1
                    Marshal.Copy(shot.Bytes, row * shot.Stride, IntPtr.Add(data.Scan0, row * data.Stride),
                                 shot.Width * 4)
                Next
            Finally
                full.UnlockBits(data)
            End Try
            If shot.Width <= px AndAlso shot.Height <= px Then Return full
            Dim fitted As Bitmap = ShellThumbnails.FitInside(full, px)
            full.Dispose()
            Return fitted
        Catch
            full.Dispose()
            Return Nothing
        End Try
    End Function

    ' The geometry of the frame OnDisplay copied: written by OnFormat before any display,
    ' read by GrabAt only after frame_Ready was seen, and never touched outside grab_Gate.
    Private last_Frame_Bytes() As Byte
    Private last_Frame_Width As Integer
    Private last_Frame_Height As Integer
    Private last_Frame_Stride As Integer

End Module
#End If
