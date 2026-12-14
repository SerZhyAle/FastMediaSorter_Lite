#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Collections.Generic
Imports System.IO
Imports System.Text

' Ticket FMSWIN-0738 (LIVE-BROADCAST item I): minimal streaming Matroska writer feeding top-down
' 32-bit BGRA frames into the FFmpeg child process on pipe:0. Normal frames carry an even tick
' (0.1 ms resolution, TimestampScale = 100 000 ns); a frame that should trigger an immediate IDR
' carries an odd tick (+0.1 ms), read by FFmpeg's -force_key_frames "expr:mod(round(t*10000),2)"
' with -forced-idr 1. No listening port, no encoder restart, and 0.1 ms is below 1/300 of a frame.

Friend NotInheritable Class LiveMkvRawWriter

    ''' <summary>Maximum relative timestamp span of one Cluster (30 000 ticks = 3.0 s), safely below
    ''' the signed 16-bit SimpleBlock relative-timestamp limit of 32 767 ticks.</summary>
    Public Const ClusterSpanTicks As Long = 30000L

    Private ReadOnly _width As Integer
    Private ReadOnly _height As Integer
    Private ReadOnly _fps As Integer
    Private ReadOnly _frameByteLength As Integer
    Private _headerWritten As Boolean
    Private _clusterOpen As Boolean
    Private _clusterStartTick As Long
    Private _frameIndex As Long

    Public Sub New(width As Integer, height As Integer, fps As Integer)
        If width <= 0 Then Throw New ArgumentOutOfRangeException(NameOf(width))
        If height <= 0 Then Throw New ArgumentOutOfRangeException(NameOf(height))
        _width = width
        _height = height
        _fps = Math.Max(1, fps)
        _frameByteLength = width * height * 4
    End Sub

    Public ReadOnly Property Width As Integer
        Get
            Return _width
        End Get
    End Property

    Public ReadOnly Property Height As Integer
        Get
            Return _height
        End Get
    End Property

    Public ReadOnly Property FramesPerSecond As Integer
        Get
            Return _fps
        End Get
    End Property

    Public ReadOnly Property FrameIndex As Long
        Get
            Return _frameIndex
        End Get
    End Property

    ''' <summary>Computes the 0.1 ms Matroska tick for <paramref name="frameIndex"/>. Normal frames
    ''' always land on an even tick; <paramref name="forceKeyframe"/> adds 1 tick (+0.1 ms) so the
    ''' parity expression in FFmpeg forces an IDR on exactly this frame.</summary>
    Public Shared Function ComputeFrameTick(frameIndex As Long, fps As Integer, forceKeyframe As Boolean) As Long
        Dim safeFps As Integer = Math.Max(1, fps)
        Dim halfStep As Long = CLng(Math.Round(frameIndex * (LiveProducerContract.MkvTicksPerSecond / 2.0R) / safeFps))
        Dim evenTick As Long = halfStep * 2L
        Return If(forceKeyframe, evenTick + 1L, evenTick)
    End Function

    ''' <summary>Builds the EBML, Segment (unknown size), Info and Tracks bytes for the video stream.</summary>
    Public Function BuildHeaderBytes() As Byte()
        Using ms As New MemoryStream(256)
            ' EBML header
            Using ebml As New MemoryStream(64)
                WriteElement(ebml, New Byte() {&H42, &H86}, New Byte() {1})  ' EBMLVersion = 1
                WriteElement(ebml, New Byte() {&H42, &HF7}, New Byte() {1})  ' EBMLReadVersion = 1
                WriteElement(ebml, New Byte() {&H42, &HF2}, New Byte() {4})  ' EBMLMaxIDLength = 4
                WriteElement(ebml, New Byte() {&H42, &HF3}, New Byte() {8})  ' EBMLMaxSizeLength = 8
                WriteElement(ebml, New Byte() {&H42, &H82}, Encoding.ASCII.GetBytes("matroska"))
                WriteElement(ebml, New Byte() {&H42, &H87}, New Byte() {4})  ' DocTypeVersion = 4
                WriteElement(ebml, New Byte() {&H42, &H85}, New Byte() {2})  ' DocTypeReadVersion = 2
                WriteElement(ms, New Byte() {&H1A, &H45, &HDF, &HA3}, ebml.ToArray())
            End Using

            ' Segment with unknown size (streaming live pipe)
            ms.Write(New Byte() {&H18, &H53, &H80, &H67, &H1, &HFF, &HFF, &HFF, &HFF, &HFF, &HFF, &HFF}, 0, 12)

            ' Info: TimestampScale = 100 000 ns (0.1 ms per tick)
            Using info As New MemoryStream(16)
                WriteElement(info, New Byte() {&H2A, &HD7, &HB1}, EncodeUInt(LiveProducerContract.MkvTimestampScaleNs))
                WriteElement(ms, New Byte() {&H15, &H49, &HA9, &H66}, info.ToArray())
            End Using

            ' Tracks: Track 1 = top-down 32-bit BGRA via V_MS/VFW/FOURCC BITMAPINFOHEADER
            Dim bih As Byte() = BuildBitmapInfoHeader(_width, _height, _frameByteLength)
            Dim defaultDurationNs As Long = 1000000000L \ _fps
            Using tracks As New MemoryStream(128)
                Using entry As New MemoryStream(112)
                    WriteElement(entry, New Byte() {&HD7}, New Byte() {1})       ' TrackNumber = 1
                    WriteElement(entry, New Byte() {&H73, &HC5}, New Byte() {1}) ' TrackUID = 1
                    WriteElement(entry, New Byte() {&H83}, New Byte() {1})       ' TrackType = video
                    WriteElement(entry, New Byte() {&H23, &HE3, &H83}, EncodeUInt(defaultDurationNs))
                    WriteElement(entry, New Byte() {&H86}, Encoding.ASCII.GetBytes("V_MS/VFW/FOURCC"))
                    WriteElement(entry, New Byte() {&H63, &HA2}, bih)
                    Using video As New MemoryStream(16)
                        WriteElement(video, New Byte() {&HB0}, EncodeUInt(_width))
                        WriteElement(video, New Byte() {&HBA}, EncodeUInt(_height))
                        WriteElement(entry, New Byte() {&HE0}, video.ToArray())
                    End Using
                    WriteElement(tracks, New Byte() {&HAE}, entry.ToArray())
                End Using
                WriteElement(ms, New Byte() {&H16, &H54, &HAE, &H6B}, tracks.ToArray())
            End Using

            Return ms.ToArray()
        End Using
    End Function

    ''' <summary>Writes the Matroska header once if not yet written.</summary>
    Public Sub WriteHeader(stream As Stream)
        If stream Is Nothing OrElse _headerWritten Then Return
        Dim header As Byte() = BuildHeaderBytes()
        stream.Write(header, 0, header.Length)
        _headerWritten = True
    End Sub

    ''' <summary>Writes one BGRA frame as a SimpleBlock, opening or rolling the Cluster when the
    ''' relative timestamp would approach the signed 16-bit limit.</summary>
    Public Sub WriteFrame(stream As Stream, pixels As Byte(), forceKeyframe As Boolean)
        If stream Is Nothing OrElse pixels Is Nothing OrElse pixels.Length = 0 Then Return
        If Not _headerWritten Then WriteHeader(stream)

        Dim tick As Long = ComputeFrameTick(_frameIndex, _fps, forceKeyframe)
        If Not _clusterOpen OrElse (tick - _clusterStartTick) >= ClusterSpanTicks OrElse tick < _clusterStartTick Then
            Dim clusterBase As Long = tick And Not 1L ' Keep cluster timestamp even so tick parity is clear.
            WriteClusterStart(stream, clusterBase)
            _clusterStartTick = clusterBase
            _clusterOpen = True
        End If

        Dim relTick As Integer = CInt(tick - _clusterStartTick)
        Using blockHead As New MemoryStream(16)
            blockHead.WriteByte(&HA3) ' SimpleBlock
            WriteVint(blockHead, 4L + pixels.Length)
            blockHead.WriteByte(&H81) ' TrackNumber 1 as VINT
            blockHead.WriteByte(CByte((relTick >> 8) And &HFF))
            blockHead.WriteByte(CByte(relTick And &HFF))
            blockHead.WriteByte(&H80) ' Flags: keyframe
            Dim headBytes As Byte() = blockHead.ToArray()
            stream.Write(headBytes, 0, headBytes.Length)
        End Using
        stream.Write(pixels, 0, pixels.Length)
        _frameIndex += 1
    End Sub

    Private Shared Sub WriteClusterStart(stream As Stream, clusterTick As Long)
        Using ms As New MemoryStream(24)
            ' Cluster with unknown size
            ms.Write(New Byte() {&H1F, &H43, &HB6, &H75, &H1, &HFF, &HFF, &HFF, &HFF, &HFF, &HFF, &HFF}, 0, 12)
            WriteElement(ms, New Byte() {&HE7}, EncodeUInt(clusterTick))
            Dim bytes As Byte() = ms.ToArray()
            stream.Write(bytes, 0, bytes.Length)
        End Using
    End Sub

    Private Shared Function BuildBitmapInfoHeader(width As Integer, height As Integer, imageBytes As Integer) As Byte()
        Dim buf(39) As Byte
        WriteInt32LE(buf, 0, 40)           ' biSize
        WriteInt32LE(buf, 4, width)        ' biWidth
        WriteInt32LE(buf, 8, -height)      ' biHeight (negative = top-down BGRA)
        WriteInt16LE(buf, 12, 1)           ' biPlanes
        WriteInt16LE(buf, 14, 32)          ' biBitCount
        WriteInt32LE(buf, 16, 0)           ' biCompression = BI_RGB
        WriteInt32LE(buf, 20, imageBytes)  ' biSizeImage
        Return buf
    End Function

    Private Shared Sub WriteInt16LE(buf As Byte(), offset As Integer, value As Integer)
        buf(offset) = CByte(value And &HFF)
        buf(offset + 1) = CByte((value >> 8) And &HFF)
    End Sub

    Private Shared Sub WriteInt32LE(buf As Byte(), offset As Integer, value As Integer)
        buf(offset) = CByte(value And &HFF)
        buf(offset + 1) = CByte((value >> 8) And &HFF)
        buf(offset + 2) = CByte((value >> 16) And &HFF)
        buf(offset + 3) = CByte((value >> 24) And &HFF)
    End Sub

    Private Shared Sub WriteElement(stream As Stream, id As Byte(), payload As Byte())
        stream.Write(id, 0, id.Length)
        WriteVint(stream, payload.Length)
        stream.Write(payload, 0, payload.Length)
    End Sub

    Private Shared Sub WriteVint(stream As Stream, value As Long)
        If value < &H7FL Then
            stream.WriteByte(CByte(&H80L Or value))
        ElseIf value < &H3FFFL Then
            stream.WriteByte(CByte(&H40L Or (value >> 8)))
            stream.WriteByte(CByte(value And &HFFL))
        ElseIf value < &H1FFFFFL Then
            stream.WriteByte(CByte(&H20L Or (value >> 16)))
            stream.WriteByte(CByte((value >> 8) And &HFFL))
            stream.WriteByte(CByte(value And &HFFL))
        ElseIf value < &HFFFFFFFL Then
            stream.WriteByte(CByte(&H10L Or (value >> 24)))
            stream.WriteByte(CByte((value >> 16) And &HFFL))
            stream.WriteByte(CByte((value >> 8) And &HFFL))
            stream.WriteByte(CByte(value And &HFFL))
        Else
            Throw New ArgumentOutOfRangeException(NameOf(value))
        End If
    End Sub

    Private Shared Function EncodeUInt(value As Long) As Byte()
        If value <= 0L Then Return New Byte() {0}
        Dim bytes As New List(Of Byte)(8)
        Dim remaining As Long = value
        While remaining > 0L
            bytes.Add(CByte(remaining And &HFFL))
            remaining >>= 8
        End While
        bytes.Reverse()
        Return bytes.ToArray()
    End Function

End Class
#End If
