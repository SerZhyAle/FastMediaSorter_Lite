#If Not NETFRAMEWORK Then
Option Strict On

Imports System
Imports System.Drawing
Imports System.Drawing.Imaging
Imports System.IO
Imports System.Runtime.InteropServices

''' <summary>Raw straight-alpha BGRA pixels decoded from a single standalone WEBP frame.</summary>
Friend NotInheritable Class WebpDecodedFramePixels

    Friend ReadOnly Width As Integer
    Friend ReadOnly Height As Integer
    Friend ReadOnly Bgra As Byte()

    Friend Sub New(width As Integer, height As Integer, bgra As Byte())
        Me.Width = width
        Me.Height = height
        Me.Bgra = bgra
    End Sub

End Class

''' <summary>A composited animated WEBP frame detached from the compositor's internal canvas.</summary>
Friend NotInheritable Class WebpCompositedFrame
    Implements IDisposable

    Friend ReadOnly FrameIndex As Integer
    Friend ReadOnly Bitmap As Bitmap
    Friend ReadOnly DurationMs As Integer
    Friend ReadOnly WasDamaged As Boolean

    Friend Sub New(frameIndex As Integer, bitmap As Bitmap, durationMs As Integer, wasDamaged As Boolean)
        Me.FrameIndex = frameIndex
        Me.Bitmap = bitmap
        Me.DurationMs = durationMs
        Me.WasDamaged = wasDamaged
    End Sub

    Public Sub Dispose() Implements IDisposable.Dispose
        If Bitmap IsNot Nothing Then Bitmap.Dispose()
    End Sub

End Class

''' <summary>
''' Single-canvas compositor for animated WEBP frames. Keeps one reusable
''' <c>width * height * 4</c> BGRA buffer, decodes one standalone <c>ANMF</c> frame at a time via
''' <see cref="MagickReadGate.DecodeSingleWebpFrameBgra"/>, applies browser/libwebp sub-rect
''' clipping, <c>SourceOver</c> alpha blending vs <c>SourceCopy</c> overwrite, previous-frame
''' disposal to transparent, full canvas clear on loop restart, and minimum frame delay
''' normalization (<c>&lt;= 10 ms -&gt; 100 ms</c>). Corrupt frames preserve the last good canvas.
''' </summary>
Friend NotInheritable Class WebpAnimationCompositor

    Friend Const Min_Frame_Delay_Threshold_Ms As Integer = 10
    Friend Const Default_Slow_Frame_Delay_Ms As Integer = 100

    Private ReadOnly _canvasWidth As Integer
    Private ReadOnly _canvasHeight As Integer
    Private ReadOnly _canvas As Byte()
    Private ReadOnly _frameDecoder As Func(Of Byte(), WebpDecodedFramePixels)
    Private _hasPendingDispose As Boolean
    Private _pendingDisposeRect As Rectangle
    Private _hasRenderedFrame As Boolean

    Friend ReadOnly Property CanvasWidth As Integer
        Get
            Return _canvasWidth
        End Get
    End Property

    Friend ReadOnly Property CanvasHeight As Integer
        Get
            Return _canvasHeight
        End Get
    End Property

    Friend ReadOnly Property CanvasByteLength As Integer
        Get
            Return _canvas.Length
        End Get
    End Property

    Friend ReadOnly Property HasRenderedFrame As Boolean
        Get
            Return _hasRenderedFrame
        End Get
    End Property

    Friend Sub New(canvasWidth As Integer, canvasHeight As Integer,
                   Optional frameDecoder As Func(Of Byte(), WebpDecodedFramePixels) = Nothing)
        If canvasWidth <= 0 Then Throw New ArgumentOutOfRangeException(NameOf(canvasWidth), "Canvas width must be positive.")
        If canvasHeight <= 0 Then Throw New ArgumentOutOfRangeException(NameOf(canvasHeight), "Canvas height must be positive.")
        If DecodeBudget.Classify(canvasWidth, canvasHeight, 1L) = BudgetVerdict.FrameTooLarge Then
            Throw New ArgumentOutOfRangeException(NameOf(canvasWidth), "Canvas exceeds DecodeBudget.Max_Frame_Pixels.")
        End If
        Dim byteLength As Long = CLng(canvasWidth) * CLng(canvasHeight) * 4L
        If byteLength <= 0L OrElse byteLength > Integer.MaxValue Then
            Throw New ArgumentOutOfRangeException(NameOf(canvasWidth), "Canvas BGRA buffer size overflows Int32.")
        End If

        _canvasWidth = canvasWidth
        _canvasHeight = canvasHeight
        _canvas = New Byte(CInt(byteLength) - 1) {}
        _frameDecoder = If(frameDecoder, AddressOf DecodeWebpFrameViaMagick)
    End Sub

    Friend Sub New(index As WebpAnimationIndex,
                   Optional frameDecoder As Func(Of Byte(), WebpDecodedFramePixels) = Nothing)
        Me.New(ValidateIndex(index).CanvasWidth, index.CanvasHeight, frameDecoder)
    End Sub

    Private Shared Function ValidateIndex(index As WebpAnimationIndex) As WebpAnimationIndex
        If index Is Nothing Then Throw New ArgumentNullException(NameOf(index))
        Return index
    End Function

    ''' <summary>Applies browser minimum frame delay normalization: durations &lt;= 10 ms become 100 ms.</summary>
    Friend Shared Function NormalizeFrameDelayMs(rawDurationMs As Integer) As Integer
        If rawDurationMs <= Min_Frame_Delay_Threshold_Ms Then Return Default_Slow_Frame_Delay_Ms
        Return rawDurationMs
    End Function

    ''' <summary>Default single-frame decoder backed by <see cref="MagickReadGate.DecodeSingleWebpFrameBgra"/>.</summary>
    Friend Shared Function DecodeWebpFrameViaMagick(frameBytes As Byte()) As WebpDecodedFramePixels
        Dim w As Integer = 0
        Dim h As Integer = 0
        Dim bgra As Byte() = MagickReadGate.DecodeSingleWebpFrameBgra(frameBytes, w, h)
        If bgra Is Nothing OrElse w <= 0 OrElse h <= 0 Then Return Nothing
        Return New WebpDecodedFramePixels(w, h, bgra)
    End Function

    ''' <summary>Clears the entire canvas to transparent (0,0,0,0) and cancels any pending disposal.</summary>
    Friend Sub ResetForLoop()
        Array.Clear(_canvas, 0, _canvas.Length)
        _hasPendingDispose = False
        _pendingDisposeRect = Rectangle.Empty
    End Sub

    ''' <summary>Extracts, decodes, and composites one indexed frame from <paramref name="source"/>.</summary>
    Friend Function CompositeFrame(source As Stream, index As WebpAnimationIndex, frameIndex As Integer) As WebpCompositedFrame
        If index Is Nothing Then Throw New ArgumentNullException(NameOf(index))
        If frameIndex < 0 OrElse frameIndex >= index.FrameCount Then
            Throw New ArgumentOutOfRangeException(NameOf(frameIndex), "Frame index is outside the animation bounds.")
        End If

        Dim frameBytes As Byte() = Nothing
        Try
            frameBytes = index.ExtractFrameBytes(source, frameIndex)
        Catch
            frameBytes = Nothing
        End Try
        Return CompositeEncodedFrame(frameIndex, index.Frames(frameIndex), frameBytes)
    End Function

    ''' <summary>Decodes and composites standalone still WEBP bytes for a single <c>ANMF</c> frame entry.</summary>
    Friend Function CompositeEncodedFrame(frameIndex As Integer, entry As WebpFrameEntry,
                                          encodedWebpBytes As Byte()) As WebpCompositedFrame
        If entry Is Nothing Then Throw New ArgumentNullException(NameOf(entry))
        Dim delayMs As Integer = NormalizeFrameDelayMs(entry.DurationMs)

        Dim decoded As WebpDecodedFramePixels = Nothing
        If encodedWebpBytes IsNot Nothing AndAlso encodedWebpBytes.Length > 0 Then
            Try
                decoded = _frameDecoder(encodedWebpBytes)
            Catch
                decoded = Nothing
            End Try
        End If

        If decoded Is Nothing OrElse decoded.Width <= 0 OrElse decoded.Height <= 0 OrElse decoded.Bgra Is Nothing OrElse
           CLng(decoded.Width) * CLng(decoded.Height) * 4L > CLng(decoded.Bgra.Length) Then
            Return New WebpCompositedFrame(frameIndex, CreateDetachedBitmap(), delayMs, wasDamaged:=True)
        End If

        Return CompositeDecodedPixels(frameIndex, entry.X, entry.Y, entry.Width, entry.Height, delayMs,
                                      entry.BlendMode, entry.DisposeMode, decoded.Bgra, decoded.Width, decoded.Height)
    End Function

    ''' <summary>Composites caller-supplied straight-alpha BGRA pixels directly onto the canvas.</summary>
    Friend Function CompositePixels(frameIndex As Integer, x As Integer, y As Integer, width As Integer, height As Integer,
                                    durationMs As Integer, blendMode As WebpFrameBlendMode, disposeMode As WebpFrameDisposeMode,
                                    bgra As Byte(), Optional decodedWidth As Integer = -1,
                                    Optional decodedHeight As Integer = -1) As WebpCompositedFrame
        Dim delayMs As Integer = NormalizeFrameDelayMs(durationMs)
        Dim actualW As Integer = If(decodedWidth > 0, decodedWidth, width)
        Dim actualH As Integer = If(decodedHeight > 0, decodedHeight, height)
        If bgra Is Nothing OrElse actualW <= 0 OrElse actualH <= 0 OrElse width <= 0 OrElse height <= 0 OrElse
           CLng(actualW) * CLng(actualH) * 4L > CLng(bgra.Length) Then
            Return New WebpCompositedFrame(frameIndex, CreateDetachedBitmap(), delayMs, wasDamaged:=True)
        End If

        Return CompositeDecodedPixels(frameIndex, x, y, width, height, delayMs,
                                      blendMode, disposeMode, bgra, actualW, actualH)
    End Function

    ''' <summary>Creates a detached <see cref="PixelFormat.Format32bppArgb"/> bitmap snapshot of the current canvas.</summary>
    Friend Function CreateDetachedBitmap() As Bitmap
        Dim bmp As New Bitmap(_canvasWidth, _canvasHeight, PixelFormat.Format32bppArgb)
        Try
            Dim rect As New Rectangle(0, 0, _canvasWidth, _canvasHeight)
            Dim rowBytes As Integer = _canvasWidth * 4
            Dim data As BitmapData = bmp.LockBits(rect, ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb)
            Try
                Dim baseAddress As Long = data.Scan0.ToInt64()
                Dim stride As Long = CLng(data.Stride)
                If stride = CLng(rowBytes) Then
                    Marshal.Copy(_canvas, 0, data.Scan0, _canvas.Length)
                Else
                    For row As Integer = 0 To _canvasHeight - 1
                        Marshal.Copy(_canvas, row * rowBytes, New IntPtr(baseAddress + CLng(row) * stride), rowBytes)
                    Next
                End If
            Finally
                bmp.UnlockBits(data)
            End Try
            Return bmp
        Catch
            bmp.Dispose()
            Throw
        End Try
    End Function

    Private Function CompositeDecodedPixels(frameIndex As Integer, x As Integer, y As Integer,
                                            frameWidth As Integer, frameHeight As Integer, delayMs As Integer,
                                            blendMode As WebpFrameBlendMode, disposeMode As WebpFrameDisposeMode,
                                            bgra As Byte(), decodedWidth As Integer, decodedHeight As Integer) As WebpCompositedFrame
        ' Full canvas clear on start and loop restart; otherwise honor previous frame's disposal.
        If frameIndex = 0 Then
            ResetForLoop()
        ElseIf _hasPendingDispose Then
            ClearRectToTransparent(_pendingDisposeRect)
            _hasPendingDispose = False
            _pendingDisposeRect = Rectangle.Empty
        End If

        Dim srcW As Integer = Math.Min(frameWidth, decodedWidth)
        Dim srcH As Integer = Math.Min(frameHeight, decodedHeight)
        Dim dstX0 As Integer = Math.Max(0, x)
        Dim dstY0 As Integer = Math.Max(0, y)
        Dim dstX1 As Integer = CInt(Math.Min(CLng(_canvasWidth), CLng(x) + CLng(srcW)))
        Dim dstY1 As Integer = CInt(Math.Min(CLng(_canvasHeight), CLng(y) + CLng(srcH)))

        If dstX1 > dstX0 AndAlso dstY1 > dstY0 Then
            Dim srcStartX As Integer = dstX0 - x
            Dim srcStartY As Integer = dstY0 - y
            Dim copyW As Integer = dstX1 - dstX0
            Dim copyH As Integer = dstY1 - dstY0
            Dim canvasStride As Integer = _canvasWidth * 4
            Dim srcStride As Integer = decodedWidth * 4

            If blendMode = WebpFrameBlendMode.Overwrite Then
                Dim copyBytes As Integer = copyW * 4
                For row As Integer = 0 To copyH - 1
                    Dim srcOff As Integer = (srcStartY + row) * srcStride + srcStartX * 4
                    Dim dstOff As Integer = (dstY0 + row) * canvasStride + dstX0 * 4
                    Buffer.BlockCopy(bgra, srcOff, _canvas, dstOff, copyBytes)
                Next
            Else
                For row As Integer = 0 To copyH - 1
                    Dim srcRowOff As Integer = (srcStartY + row) * srcStride + srcStartX * 4
                    Dim dstRowOff As Integer = (dstY0 + row) * canvasStride + dstX0 * 4
                    For col As Integer = 0 To copyW - 1
                        Dim srcIdx As Integer = srcRowOff + col * 4
                        Dim sA As Integer = CInt(bgra(srcIdx + 3))
                        If sA = 0 Then Continue For

                        Dim dstIdx As Integer = dstRowOff + col * 4
                        Dim dA As Integer = CInt(_canvas(dstIdx + 3))
                        If sA = 255 OrElse dA = 0 Then
                            _canvas(dstIdx) = bgra(srcIdx)
                            _canvas(dstIdx + 1) = bgra(srcIdx + 1)
                            _canvas(dstIdx + 2) = bgra(srcIdx + 2)
                            _canvas(dstIdx + 3) = CByte(sA)
                        Else
                            Dim sB As Integer = CInt(bgra(srcIdx))
                            Dim sG As Integer = CInt(bgra(srcIdx + 1))
                            Dim sR As Integer = CInt(bgra(srcIdx + 2))
                            Dim dB As Integer = CInt(_canvas(dstIdx))
                            Dim dG As Integer = CInt(_canvas(dstIdx + 1))
                            Dim dR As Integer = CInt(_canvas(dstIdx + 2))
                            Dim sWeight As Integer = sA * 255
                            Dim dWeight As Integer = dA * (255 - sA)
                            Dim outAlphaNum As Integer = sWeight + dWeight
                            Dim half As Integer = outAlphaNum >> 1
                            Dim outA As Integer = (outAlphaNum + 127) \ 255
                            _canvas(dstIdx) = CByte((sB * sWeight + dB * dWeight + half) \ outAlphaNum)
                            _canvas(dstIdx + 1) = CByte((sG * sWeight + dG * dWeight + half) \ outAlphaNum)
                            _canvas(dstIdx + 2) = CByte((sR * sWeight + dR * dWeight + half) \ outAlphaNum)
                            _canvas(dstIdx + 3) = CByte(outA)
                        End If
                    Next
                Next
            End If
        End If

        If disposeMode = WebpFrameDisposeMode.DisposeToBackground Then
            Dim dispX0 As Integer = Math.Max(0, x)
            Dim dispY0 As Integer = Math.Max(0, y)
            Dim dispX1 As Integer = CInt(Math.Min(CLng(_canvasWidth), CLng(x) + CLng(frameWidth)))
            Dim dispY1 As Integer = CInt(Math.Min(CLng(_canvasHeight), CLng(y) + CLng(frameHeight)))
            If dispX1 > dispX0 AndAlso dispY1 > dispY0 Then
                _hasPendingDispose = True
                _pendingDisposeRect = New Rectangle(dispX0, dispY0, dispX1 - dispX0, dispY1 - dispY0)
            Else
                _hasPendingDispose = False
                _pendingDisposeRect = Rectangle.Empty
            End If
        Else
            _hasPendingDispose = False
            _pendingDisposeRect = Rectangle.Empty
        End If

        _hasRenderedFrame = True
        Return New WebpCompositedFrame(frameIndex, CreateDetachedBitmap(), delayMs, wasDamaged:=False)
    End Function

    Private Sub ClearRectToTransparent(rect As Rectangle)
        Dim x0 As Integer = Math.Max(0, rect.X)
        Dim y0 As Integer = Math.Max(0, rect.Y)
        Dim x1 As Integer = Math.Min(_canvasWidth, rect.Right)
        Dim y1 As Integer = Math.Min(_canvasHeight, rect.Bottom)
        If x1 <= x0 OrElse y1 <= y0 Then Return

        Dim canvasStride As Integer = _canvasWidth * 4
        Dim clearBytes As Integer = (x1 - x0) * 4
        For y As Integer = y0 To y1 - 1
            Array.Clear(_canvas, y * canvasStride + x0 * 4, clearBytes)
        Next
    End Sub

End Class
#End If
