#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Collections.Generic
Imports System.Drawing
Imports System.IO

''' <summary>How an animated WEBP frame combines with the canvas (ANMF flags bit 1).</summary>
Friend Enum WebpFrameBlendMode
    AlphaBlend = 0
    Overwrite = 1
End Enum

''' <summary>How an animated WEBP frame rectangle is cleared before the next frame (ANMF flags bit 0).</summary>
Friend Enum WebpFrameDisposeMode
    None = 0
    DisposeToBackground = 1
End Enum

''' <summary>Indexed metadata and payload bounds for a single ANMF chunk in a RIFF/WEBP file. Immutable.</summary>
Friend NotInheritable Class WebpFrameEntry

    Friend ReadOnly Offset As Long
    Friend ReadOnly Length As Long
    Friend ReadOnly X As Integer
    Friend ReadOnly Y As Integer
    Friend ReadOnly Width As Integer
    Friend ReadOnly Height As Integer
    Friend ReadOnly DurationMs As Integer
    Friend ReadOnly BlendMode As WebpFrameBlendMode
    Friend ReadOnly DisposeMode As WebpFrameDisposeMode

    Friend Sub New(offset As Long, length As Long, x As Integer, y As Integer, width As Integer, height As Integer,
                   durationMs As Integer, blendMode As WebpFrameBlendMode, disposeMode As WebpFrameDisposeMode)
        Me.Offset = offset
        Me.Length = length
        Me.X = x
        Me.Y = y
        Me.Width = width
        Me.Height = height
        Me.DurationMs = durationMs
        Me.BlendMode = blendMode
        Me.DisposeMode = disposeMode
    End Sub

End Class

''' <summary>
''' Hostile-safe, overflow-safe RIFF/WEBP ANIM+ANMF frame indexer and arbitrary-frame extractor.
''' Walks container chunks in one pass without decoding pixels or rejecting long frame counts,
''' enforces the single-frame <see cref="DecodeBudget.Max_Frame_Pixels"/> ceiling on the canvas
''' and every frame, restores the stream position, and rebuilds any frame as a standalone still
''' WEBP via <see cref="AnimationHeader.BuildStillFromFrame"/>.
''' </summary>
Friend NotInheritable Class WebpAnimationIndex

    Friend ReadOnly CanvasWidth As Integer
    Friend ReadOnly CanvasHeight As Integer
    Friend ReadOnly HasAlpha As Boolean
    Friend ReadOnly HasAnimationFlag As Boolean
    Friend ReadOnly HasAnimChunk As Boolean
    Friend ReadOnly BackgroundColor As Color
    Friend ReadOnly LoopCount As UShort
    Friend ReadOnly TotalDurationMs As Long
    Friend ReadOnly Frames As IReadOnlyList(Of WebpFrameEntry)

    Friend ReadOnly Property FrameCount As Integer
        Get
            Return Frames.Count
        End Get
    End Property

    Friend ReadOnly Property IsAnimated As Boolean
        Get
            Return HasAnimationFlag AndAlso Frames.Count > 1
        End Get
    End Property

    Friend Sub New(canvasWidth As Integer, canvasHeight As Integer, hasAlpha As Boolean, hasAnimationFlag As Boolean,
                   hasAnimChunk As Boolean, backgroundColor As Color, loopCount As UShort, totalDurationMs As Long,
                   frames As IReadOnlyList(Of WebpFrameEntry))
        Me.CanvasWidth = canvasWidth
        Me.CanvasHeight = canvasHeight
        Me.HasAlpha = hasAlpha
        Me.HasAnimationFlag = hasAnimationFlag
        Me.HasAnimChunk = hasAnimChunk
        Me.BackgroundColor = backgroundColor
        Me.LoopCount = loopCount
        Me.TotalDurationMs = totalDurationMs
        Me.Frames = frames
    End Sub

    ''' <summary>Indexes a seekable RIFF/WEBP animated stream, or returns Nothing when invalid,
    ''' non-animated, or exceeding single-frame pixel limits. Always restores stream position.</summary>
    Friend Shared Function Read(source As Stream) As WebpAnimationIndex
        If source Is Nothing OrElse Not source.CanRead OrElse Not source.CanSeek Then Return Nothing
        Dim start As Long = source.Position
        Try
            Return Walk(source)
        Catch ex As IOException
            Return Nothing
        Finally
            source.Position = start
        End Try
    End Function

    ''' <summary>Extracts the indexed frame as a standalone still WEBP, or Nothing on error or out-of-range index.</summary>
    Friend Function ExtractFrame(source As Stream, frameIndex As Integer) As WebpFirstFrame
        If frameIndex < 0 OrElse frameIndex >= Frames.Count Then Return Nothing
        Return ExtractFrame(source, Frames(frameIndex))
    End Function

    ''' <summary>Extracts the specified frame entry as a standalone still WEBP, or Nothing on error.</summary>
    Friend Shared Function ExtractFrame(source As Stream, frame As WebpFrameEntry) As WebpFirstFrame
        If source Is Nothing OrElse Not source.CanRead OrElse Not source.CanSeek OrElse frame Is Nothing Then Return Nothing
        If frame.Offset < 0L OrElse frame.Length < 16L OrElse frame.Length > Integer.MaxValue Then Return Nothing
        Dim start As Long = source.Position
        Try
            Dim length As Long = source.Length
            If frame.Offset > length OrElse frame.Length > length - frame.Offset Then Return Nothing
            source.Position = frame.Offset
            Dim payload(CInt(frame.Length) - 1) As Byte
            If Not ReadFully(source, payload, payload.Length) Then Return Nothing
            Return AnimationHeader.BuildStillFromFrame(payload)
        Catch ex As IOException
            Return Nothing
        Finally
            source.Position = start
        End Try
    End Function

    ''' <summary>Extracts the indexed frame's standalone still WEBP bytes, or Nothing on error or out-of-range index.</summary>
    Friend Function ExtractFrameBytes(source As Stream, frameIndex As Integer) As Byte()
        Dim extracted As WebpFirstFrame = ExtractFrame(source, frameIndex)
        Return If(extracted IsNot Nothing, extracted.Bytes, Nothing)
    End Function

    ''' <summary>Extracts the specified frame entry's standalone still WEBP bytes, or Nothing on error.</summary>
    Friend Shared Function ExtractFrameBytes(source As Stream, frame As WebpFrameEntry) As Byte()
        Dim extracted As WebpFirstFrame = ExtractFrame(source, frame)
        Return If(extracted IsNot Nothing, extracted.Bytes, Nothing)
    End Function

    Private Shared Function Walk(source As Stream) As WebpAnimationIndex
        Dim riff(11) As Byte
        source.Position = 0
        If Not ReadFully(source, riff, 12) Then Return Nothing
        If Not (riff(0) = &H52 AndAlso riff(1) = &H49 AndAlso riff(2) = &H46 AndAlso riff(3) = &H46 AndAlso
                riff(8) = &H57 AndAlso riff(9) = &H45 AndAlso riff(10) = &H42 AndAlso riff(11) = &H50) Then Return Nothing

        Dim riffEnd As Long = Math.Min(source.Length, 8L + LittleEndian32(riff, 4))

        Dim hasVp8x As Boolean = False
        Dim hasAlpha As Boolean = False
        Dim hasAnimationFlag As Boolean = False
        Dim canvasWidth As Integer = 0
        Dim canvasHeight As Integer = 0

        Dim hasAnimChunk As Boolean = False
        Dim backgroundColor As Color = Color.Transparent
        Dim loopCount As UShort = 0US

        Dim totalDuration As Long = 0L
        Dim frames As New List(Of WebpFrameEntry)()

        Dim position As Long = 12L
        Dim chunk(7) As Byte
        Do While position <= riffEnd - 8L
            source.Position = position
            If Not ReadFully(source, chunk, 8) Then Exit Do
            Dim fourCc As String = System.Text.Encoding.ASCII.GetString(chunk, 0, 4)
            Dim size As Long = LittleEndian32(chunk, 4)
            Dim payload As Long = position + 8L
            If size > riffEnd - payload Then Exit Do

            Select Case fourCc
                Case "VP8X"
                    If size < 10L Then Exit Do
                    If Not hasVp8x Then
                        Dim vp8x(9) As Byte
                        If Not ReadFully(source, vp8x, 10) Then Exit Do
                        hasVp8x = True
                        hasAlpha = hasAlpha OrElse (vp8x(0) And &H10) <> 0
                        hasAnimationFlag = (vp8x(0) And &H2) <> 0
                        canvasWidth = 1 + LittleEndian24(vp8x, 4)
                        canvasHeight = 1 + LittleEndian24(vp8x, 7)
                        If DecodeBudget.Classify(canvasWidth, canvasHeight, 1L) = BudgetVerdict.FrameTooLarge Then Return Nothing
                    End If
                Case "ANIM"
                    If size < 6L Then Exit Do
                    If Not hasAnimChunk Then
                        Dim anim(5) As Byte
                        If Not ReadFully(source, anim, 6) Then Exit Do
                        hasAnimChunk = True
                        ' ANIM stores background color in BGRA byte order.
                        backgroundColor = Color.FromArgb(anim(3), anim(2), anim(1), anim(0))
                        loopCount = CUShort(CInt(anim(4)) Or (CInt(anim(5)) << 8))
                    End If
                Case "ANMF"
                    If size < 16L Then Exit Do
                    Dim anmf(15) As Byte
                    If Not ReadFully(source, anmf, 16) Then Exit Do
                    Dim fx As Integer = 2 * LittleEndian24(anmf, 0)
                    Dim fy As Integer = 2 * LittleEndian24(anmf, 3)
                    Dim fw As Integer = 1 + LittleEndian24(anmf, 6)
                    Dim fh As Integer = 1 + LittleEndian24(anmf, 9)
                    Dim durationMs As Integer = LittleEndian24(anmf, 12)
                    Dim flags As Byte = anmf(15)
                    Dim disposeMode As WebpFrameDisposeMode = If((flags And &H1) <> 0, WebpFrameDisposeMode.DisposeToBackground, WebpFrameDisposeMode.None)
                    Dim blendMode As WebpFrameBlendMode = If((flags And &H2) <> 0, WebpFrameBlendMode.Overwrite, WebpFrameBlendMode.AlphaBlend)
                    If DecodeBudget.Classify(fw, fh, 1L) = BudgetVerdict.FrameTooLarge Then Return Nothing
                    If totalDuration <= Long.MaxValue - durationMs Then
                        totalDuration += durationMs
                    Else
                        totalDuration = Long.MaxValue
                    End If
                    frames.Add(New WebpFrameEntry(payload, size, fx, fy, fw, fh, durationMs, blendMode, disposeMode))
                Case "ALPH"
                    hasAlpha = True
            End Select

            Dim pad As Long = size And 1L
            If size > riffEnd - payload - pad Then Exit Do
            position = payload + size + pad
        Loop

        If Not hasVp8x OrElse Not hasAnimationFlag OrElse canvasWidth <= 0 OrElse canvasHeight <= 0 OrElse frames.Count = 0 Then
            Return Nothing
        End If

        Return New WebpAnimationIndex(canvasWidth, canvasHeight, hasAlpha, hasAnimationFlag, hasAnimChunk,
                                      backgroundColor, loopCount, totalDuration, Array.AsReadOnly(frames.ToArray()))
    End Function

    Private Shared Function ReadFully(source As Stream, buffer As Byte(), count As Integer) As Boolean
        Dim total As Integer = 0
        Do While total < count
            Dim read As Integer = source.Read(buffer, total, count - total)
            If read <= 0 Then Return False
            total += read
        Loop
        Return True
    End Function

    ' CInt/CLng first: a shift on a Byte is a Byte shift.
    Private Shared Function LittleEndian24(data As Byte(), offset As Integer) As Integer
        Return CInt(data(offset)) Or (CInt(data(offset + 1)) << 8) Or (CInt(data(offset + 2)) << 16)
    End Function

    Private Shared Function LittleEndian32(data As Byte(), offset As Integer) As Long
        Return CLng(data(offset)) Or (CLng(data(offset + 1)) << 8) Or (CLng(data(offset + 2)) << 16) Or (CLng(data(offset + 3)) << 24)
    End Function

End Class
#End If
