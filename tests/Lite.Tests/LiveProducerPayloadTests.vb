#If Not NETFRAMEWORK Then
Option Strict On

Imports System.IO
Imports Xunit

' Ticket 199 B0 and section 8: the pure checks of the two payload formats - ADTS (the 2.1 shape) and
' MPEG-TS (the item C shape). "Frames decode with AdtsFrameCounter" is the CONSUMER's counter and has
' its own tests; this file proves the producer-side walkers: frame boundaries for the audio join
' policy, and PAT/PMT/IDR finding, 188-byte alignment and the no-IDR-in-2-s flag for the video half.

Public Class LiveProducerAdtsTests

    <Fact>
    Public Sub A_built_frame_parses_and_declares_its_own_length()
        Dim frame As Byte() = LiveAdtsBuilder.AdtsFrame(44100, 1, 40)
        Assert.Equal(47, frame.Length)

        Dim h As LiveAdtsFrames.AdtsHeader = LiveAdtsFrames.ReadHeader(frame, 0)
        Assert.True(h.IsValid)
        Assert.Equal(44100, h.SampleRate)
        Assert.Equal(1, h.Channels)
        Assert.Equal(47, h.FrameLengthBytes)
        Assert.False(h.HasCrc)
    End Sub

    <Fact>
    Public Sub A_frame_length_over_255_is_read_whole()
        ' FMSWIN-0828: a VB shift of a Byte stays a Byte, so the 13-bit frame length lost its top bits:
        ' a real 338-byte frame of the 128 kbps shape was read as 82 and the framer never moved past
        ' it. The length must come back as an Integer with every bit of the header.
        For Each shape As Integer() In New Integer()() {New Integer() {44100, 2, 331, 338},
                                                        New Integer() {44100, 1, 331, 338},
                                                        New Integer() {48000, 2, 415, 422},
                                                        New Integer() {44100, 1, 279, 286}}
            Dim frame As Byte() = LiveAdtsBuilder.AdtsFrame(shape(0), shape(1), shape(2))
            Assert.Equal(shape(3), frame.Length)

            Dim h As LiveAdtsFrames.AdtsHeader = LiveAdtsFrames.ReadHeader(frame, 0)
            Assert.True(h.IsValid, $"a {frame.Length}-byte frame must parse")
            Assert.Equal(shape(3), h.FrameLengthBytes)
            Assert.Equal(1, LiveAdtsFrames.CountFrames(frame))
        Next
    End Sub

    ''' <summary>The directory of the real-encoder ADTS goldens of FMSWIN-0828 (see its PROVENANCE.txt):
    ''' two seconds of the pinned FFmpeg 9.0.1 output, the bytes a listener really received. Every
    ''' frame of the 128 kbps shapes is longer than 255 bytes, exactly the size class the Byte-shift
    ''' loss destroyed.</summary>
    Private Shared ReadOnly AdtsGoldenDirectory As String =
        Path.Combine(AppContext.BaseDirectory, "TestData", "live-adts")

    <Theory>
    <InlineData("adts-128k-stereo-44100.adts", 2)>
    <InlineData("adts-128k-mono-44100.adts", 1)>
    Public Sub Real_encoder_output_walks_frame_by_frame_to_the_exact_end(fileName As String, channels As Integer)
        Dim bytes As Byte() = File.ReadAllBytes(Path.Combine(AdtsGoldenDirectory, fileName))
        Assert.True(bytes.Length > 30000, "two seconds of 128 kbps ADTS")

        Dim lengths As New List(Of Integer)()
        Dim i As Integer = 0
        While i + 7 <= bytes.Length
            Dim h As LiveAdtsFrames.AdtsHeader = LiveAdtsFrames.ReadHeader(bytes, i)
            Assert.True(h.IsValid, "the walk must stay on frame heads, at offset " & i)
            Assert.Equal(44100, h.SampleRate)
            Assert.Equal(channels, h.Channels)
            lengths.Add(h.FrameLengthBytes)
            i += h.FrameLengthBytes
        End While
        ' The headline of FMSWIN-0828: with the lost top bits this walk desynced inside the first
        ' frame (a 346-byte frame read as 90) and the payload never went out whole. The exact landing
        ' at the end is the regression trap; the flush tail of a real stream also carries a few
        ' short final frames, so the size-class check counts the frames over the line.
        Assert.Equal(bytes.Length, i)
        Assert.True(lengths.Count >= 40, "two seconds at 43.07 frames per second")
        Dim over255 As Integer = 0
        For Each length As Integer In lengths
            If length > 255 Then over255 += 1
        Next
        Assert.True(over255 >= 40, $"the 128 kbps shape carries nearly every frame over the 255-byte line, got {over255}")
        Assert.Equal(lengths.Count, LiveAdtsFrames.CountFrames(bytes))
    End Sub

    <Fact>
    Public Sub Every_frame_boundary_is_found_the_audio_join_cut()
        Dim bytes As Byte() = LiveAdtsBuilder.AdtsStream(44100, 1, 5, 13)
        Assert.Equal(5, LiveAdtsFrames.CountFrames(bytes))

        ' The first frame sits at 0; the next frame boundary of the audio policy is the NEXT frame.
        Dim first As Integer = LiveAdtsFrames.FirstFrameAt(bytes, 0)
        Assert.Equal(0, first)
        Dim h As LiveAdtsFrames.AdtsHeader = LiveAdtsFrames.ReadHeader(bytes, first)
        Dim second As Integer = LiveAdtsFrames.FirstFrameAt(bytes, first + h.FrameLengthBytes)
        Assert.Equal(h.FrameLengthBytes, second)
    End Sub

    <Fact>
    Public Sub The_44100_frame_rate_is_the_contracts_own_figure()
        ' AAC-LC carries 1024 samples per frame: 43.07 frames per second at 44 100 Hz, the watch's
        ' measured figure of contract section 5.5.
        Assert.Equal(44100 / 1024.0, LiveAdtsFrames.FramesPerSecond(44100), 5)
    End Sub

    <Fact>
    Public Sub Garbage_is_not_a_frame()
        Dim junk As Byte() = New Byte(99) {}
        Assert.Equal(0, LiveAdtsFrames.CountFrames(junk))
        Assert.Equal(-1, LiveAdtsFrames.FirstFrameAt(junk, 0))
    End Sub

    <Fact>
    Public Sub A_truncated_frame_does_not_count_as_decoded()
        Dim whole As Byte() = LiveAdtsBuilder.AdtsFrame(44100, 2, 30)
        Dim truncated As Byte() = New Byte(20 - 1) {}
        Array.Copy(whole, truncated, 20)
        Assert.Equal(0, LiveAdtsFrames.CountFrames(truncated))
    End Sub

    <Fact>
    Public Sub The_consumer_counter_accepts_the_producers_frames()
        ' The round-trip on the payload level: the viewer's own AdtsFrameCounter must accept the
        ' bytes the producer's audio join policy walks.
        Dim bytes As Byte() = LiveAdtsBuilder.AdtsStream(44100, 1, 4, 11)
        Dim counter As New AdtsFrameCounter()
        counter.Feed(bytes, 0, bytes.Length)
        Assert.Equal(4, counter.FrameCount)
        Assert.Equal(4 * 1024.0 * 1000.0 / 44100.0, counter.DurationMs, 2)
    End Sub

End Class

Public Class LiveProducerTsChunkerTests

    <Fact>
    Public Sub Pat_and_Pmt_are_found()
        Dim segment As Byte() = LiveTsBuilder.Segment(LiveTsBuilder.PatPacket(), LiveTsBuilder.PmtPacket())
        Dim analysis As TsAnalysis = TsChunker.Analyze(segment)
        Assert.True(analysis.Aligned)
        Assert.True(analysis.PatFound)
        Assert.True(analysis.PmtFound)
        Assert.True(analysis.VideoPidFound)
        Assert.True(analysis.AudioPidFound)
    End Sub

    <Fact>
    Public Sub A_PAT_program_number_with_a_nonzero_high_byte_still_leads_to_the_PMT()
        ' FMSWIN-0828 sweep: the program number read as (Byte << 8), which stays a Byte and always
        ' dropped the high byte - a program of 256 read as 0 and the PMT pid was never picked up.
        Dim state As New TsChunkerState()
        state.Feed(LiveTsBuilder.Segment(LiveTsBuilder.PatPacket(256), LiveTsBuilder.PmtPacket(),
                                         LiveTsBuilder.VideoPesPacket(True)))
        Assert.True(state.PatSeen)
        Assert.True(state.PmtSeen)
        Assert.Equal(LiveTsBuilder.VideoPid, state.VideoPid)
        Assert.Equal(LiveTsBuilder.AudioPid, state.AudioPid)
    End Sub

    <Fact>
    Public Sub A_PES_with_an_IDR_is_a_join_point()
        Dim segment As Byte() = LiveTsBuilder.Segment(LiveTsBuilder.PatPacket(), LiveTsBuilder.PmtPacket(),
                                                      LiveTsBuilder.VideoPesPacket(False), LiveTsBuilder.VideoPesPacket(True))
        Dim analysis As TsAnalysis = TsChunker.Analyze(segment)
        Assert.Single(analysis.JoinPointOffsets)
        Assert.Equal(3 * 188, analysis.JoinPointOffsets(0))
    End Sub

    <Fact>
    Public Sub A_stream_without_an_IDR_has_no_join_point_and_is_flagged()
        Dim segment As Byte() = LiveTsBuilder.Segment(LiveTsBuilder.PatPacket(), LiveTsBuilder.PmtPacket(),
                                                      LiveTsBuilder.VideoPesPacket(False), LiveTsBuilder.VideoPesPacket(False))
        Dim analysis As TsAnalysis = TsChunker.Analyze(segment)
        Assert.Empty(analysis.JoinPointOffsets)
        Assert.False(TsChunker.HasJoinPointInWindow(New List(Of TsChunkEvent) From
                {New TsChunkEvent With {.EventKind = TsChunkEvent.Kind.PatPacket}}, TsChunkEvent.Kind.JoinPoint),
            "a stream with no IDR in the window is flagged, not joined mid-frame")
    End Sub

    <Fact>
    Public Sub Misaligned_bytes_fail_the_188_byte_alignment_check()
        Dim segment As Byte() = LiveTsBuilder.Segment(LiveTsBuilder.PatPacket())
        Dim cut(segment.Length - 10 - 1) As Byte
        Array.Copy(segment, cut, cut.Length)
        Assert.False(TsChunker.IsAligned(cut))

        Dim noSync As Byte() = New Byte(188 * 2 - 1) {}
        Assert.False(TsChunker.IsAligned(noSync))
    End Sub

    <Fact>
    Public Sub The_header_block_is_the_latest_PAT_then_PMT_preceding_a_join()
        Dim state As New TsChunkerState()
        state.Feed(LiveTsBuilder.Segment(LiveTsBuilder.PatPacket(), LiveTsBuilder.PmtPacket(), LiveTsBuilder.VideoPesPacket(True)))

        Assert.True(state.PatSeen)
        Assert.True(state.PmtSeen)
        Assert.Equal(LiveTsBuilder.VideoPid, state.VideoPid)
        Assert.Equal(LiveTsBuilder.AudioPid, state.AudioPid)

        ' Item C: "a new connection starts at the next keyframe, PRECEDED BY PAT and PMT" - the
        ' header block is exactly the two packets, PAT first, 376 bytes.
        Dim header As Byte() = state.HeaderBlock()
        Assert.NotNull(header)
        Assert.Equal(376, header.Length)
        Dim pat As Byte() = LiveTsBuilder.PatPacket()
        Dim pmt As Byte() = LiveTsBuilder.PmtPacket()
        For i As Integer = 0 To 187
            Assert.Equal(pat(i), header(i))
        Next
        For i As Integer = 0 To 187
            Assert.Equal(pmt(i), header(188 + i))
        Next
    End Sub

    <Fact>
    Public Sub No_header_block_before_either_table_was_seen()
        Dim state As New TsChunkerState()
        state.Feed(LiveTsBuilder.Segment(LiveTsBuilder.PatPacket(), LiveTsBuilder.VideoPesPacket(True)))
        Assert.Null(state.HeaderBlock())
    End Sub

    <Fact>
    Public Sub A_video_PES_start_with_random_access_indicator_is_a_join_point_even_when_SEI_pushes_IDR_to_the_next_packet()
        Dim segment As Byte() = LiveTsBuilder.Segment(LiveTsBuilder.PatPacket(), LiveTsBuilder.PmtPacket(),
                                                      LiveTsBuilder.VideoPesPacketWithRai(False, False),
                                                      LiveTsBuilder.VideoPesPacketWithRai(True, False))
        Dim analysis As TsAnalysis = TsChunker.Analyze(segment)
        Assert.Single(analysis.JoinPointOffsets)
        Assert.Equal(3 * 188, analysis.JoinPointOffsets(0))
    End Sub

    <Fact>
    Public Sub Analyze_counts_all_video_frames_and_audio_packets_not_just_keyframes()
        Dim packets As New List(Of Byte()) From {
            LiveTsBuilder.PatPacket(),
            LiveTsBuilder.PmtPacket(),
            LiveTsBuilder.VideoPesPacket(True)
        }
        For i As Integer = 1 To 24
            packets.Add(LiveTsBuilder.VideoPesPacket(False))
        Next
        For i As Integer = 1 To 3
            packets.Add(LiveTsBuilder.AudioPesPacket())
        Next
        Dim segment As Byte() = LiveTsBuilder.Segment(packets.ToArray())
        Dim analysis As TsAnalysis = TsChunker.Analyze(segment)
        Assert.True(analysis.Aligned)
        Assert.Single(analysis.JoinPointOffsets)
        Assert.Equal(25, analysis.VideoFrameCount)
        Assert.Equal(3, analysis.AudioPacketCount)
    End Sub

End Class

Public Class LiveMkvRawWriterTests

    <Fact>
    Public Sub Normal_frames_land_on_even_ticks_and_forced_keyframes_on_odd_ticks()
        For i As Long = 0 To 35
            Dim normalTick As Long = LiveMkvRawWriter.ComputeFrameTick(i, 25, False)
            Dim forcedTick As Long = LiveMkvRawWriter.ComputeFrameTick(i, 25, True)
            Assert.Equal(0L, normalTick Mod 2L)
            Assert.Equal(normalTick + 1L, forcedTick)
        Next
        ' Non-divisible fps (30 fps) keeps strict even/odd parity as well.
        For i As Long = 0 To 35
            Assert.Equal(0L, LiveMkvRawWriter.ComputeFrameTick(i, 30, False) Mod 2L)
            Assert.Equal(1L, LiveMkvRawWriter.ComputeFrameTick(i, 30, True) Mod 2L)
        Next
    End Sub

    <Fact>
    Public Sub Header_carries_matroska_VFW_codec_and_top_down_negative_height()
        Dim writer As New LiveMkvRawWriter(16, 8, 25)
        Dim header As Byte() = writer.BuildHeaderBytes()
        ' EBML magic
        Assert.Equal(CByte(&H1A), header(0))
        Assert.Equal(CByte(&H45), header(1))
        Assert.Equal(CByte(&HDF), header(2))
        Assert.Equal(CByte(&HA3), header(3))
        Dim ascii As String = System.Text.Encoding.ASCII.GetString(header)
        Assert.Contains("matroska", ascii)
        Assert.Contains("V_MS/VFW/FOURCC", ascii)
        ' biHeight = -8 in little-endian: F8 FF FF FF
        Dim negHeight As Byte() = {&HF8, &HFF, &HFF, &HFF}
        Dim found As Boolean = False
        For i As Integer = 0 To header.Length - 4
            If header(i) = negHeight(0) AndAlso header(i + 1) = negHeight(1) AndAlso header(i + 2) = negHeight(2) AndAlso header(i + 3) = negHeight(3) Then
                found = True
                Exit For
            End If
        Next
        Assert.True(found, "BITMAPINFOHEADER must carry negative height for top-down BGRA")
    End Sub

    <Fact>
    Public Sub Writer_rolls_cluster_past_three_seconds_without_overflowing_relative_timestamps()
        Dim writer As New LiveMkvRawWriter(2, 2, 25)
        Dim pixels(15) As Byte
        Using ms As New System.IO.MemoryStream()
            ' 80 frames at 25 fps = 3.2 s = 32 000 ticks > ClusterSpanTicks (30 000) -> at least 2 Clusters.
            For i As Integer = 0 To 79
                writer.WriteFrame(ms, pixels, forceKeyframe:=(i = 10 OrElse i = 76))
            Next
            Dim bytes As Byte() = ms.ToArray()
            Dim clusters As Integer = 0
            For i As Integer = 0 To bytes.Length - 4
                If bytes(i) = &H1F AndAlso bytes(i + 1) = &H43 AndAlso bytes(i + 2) = &HB6 AndAlso bytes(i + 3) = &H75 Then
                    clusters += 1
                End If
            Next
            Assert.True(clusters >= 2, "writer must open a fresh Cluster before relative tick exceeds signed Int16")
            Assert.Equal(80L, writer.FrameIndex)
        End Using
    End Sub

End Class
#End If
