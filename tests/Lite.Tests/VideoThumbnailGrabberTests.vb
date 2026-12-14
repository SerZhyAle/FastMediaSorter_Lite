#If Not NETFRAMEWORK Then
Option Strict On

Imports System
Imports Xunit

''' <summary>
''' FMSWIN-0637: the video grabber's pure half - the seek offsets FMS_A's policy prescribes
''' (with the final 0 s for a file shorter than the first offset) and the dark-frame verdict
''' (mean BT.601 luma under 15/255 over a 64x64 grid, honouring the aligned pitch). The LibVLC
''' interop half is not tested: it has no frame to grab on a machine without the runtime and
''' degrades to "no frame", which is the caller's contract anyway.
''' </summary>
Public Class VideoThumbnailGrabberTests

    <Fact>
    Public Sub Offsets_Are_FMSA_Policy_With_The_Short_File_Fallback()
        Assert.Equal({5, 15, 30, 0}, VideoThumbnailGrabber.SeekOffsetsSeconds)
    End Sub

    <Theory>
    <InlineData(1)>
    <InlineData(16)>
    <InlineData(65)>
    Public Sub White_Frame_Is_Not_Dark(width As Integer)
        Assert.False(VideoThumbnailGrabber.MeanLumaOfFrame(SolidFrame(width, 4, 255, 255, 255),
                                                          width, 4, width * 4) <
                     VideoThumbnailGrabber.Dark_Luma_Threshold)
    End Sub

    <Fact>
    Public Sub Black_Frame_Is_Dark()
        Dim frame As Byte() = SolidFrame(32, 32, 0, 0, 0)
        Assert.True(VideoThumbnailGrabber.MeanLumaOfFrame(frame, 32, 32, 32 * 4) <
                    VideoThumbnailGrabber.Dark_Luma_Threshold)
    End Sub

    <Fact>
    Public Sub Padding_In_The_Pitch_Changes_Nothing()
        ' A 32-byte aligned pitch pads rows past width*4; the sampler must walk the stride,
        ' and garbage in the padding must not move the mean. The clean frame (stride 40,
        ' 10*4) and the padded one (stride 48, bytes 40..47 of every row set) hold the same
        ' pixels, so their means must be equal.
        Dim clean As Byte() = SolidFrame(10, 7, 200, 200, 200)
        Dim padded As Byte() = New Byte(48 * 7 - 1) {}
        For row As Integer = 0 To 6
            Array.Copy(clean, row * 40, padded, row * 48, 40)
            For at As Integer = 40 To 47
                padded(row * 48 + at) = 13
            Next
        Next

        Assert.Equal(VideoThumbnailGrabber.MeanLumaOfFrame(clean, 10, 7, 10 * 4),
                     VideoThumbnailGrabber.MeanLumaOfFrame(padded, 10, 7, 48), 5)
        Assert.Equal(200.0R / 255.0R, VideoThumbnailGrabber.MeanLumaOfFrame(padded, 10, 7, 48), 3)
    End Sub

    <Fact>
    Public Sub A_Single_Pixel_Frame_Answers()
        ' width and height of 1 leave the grid math without a span; it must not throw.
        ' SolidFrame takes (blue, green, red) in RV32/BGRA order: pure red -> 0.299, pure blue -> 0.114.
        Dim redMean As Double = VideoThumbnailGrabber.MeanLumaOfFrame(SolidFrame(1, 1, blue:=0, green:=0, red:=255), 1, 1, 4)
        Assert.Equal(0.299R, redMean, 3)
        Dim blueMean As Double = VideoThumbnailGrabber.MeanLumaOfFrame(SolidFrame(1, 1, blue:=255, green:=0, red:=0), 1, 1, 4)
        Assert.Equal(0.114R, blueMean, 3)
    End Sub

    <Fact>
    Public Sub No_Frame_Answers_Zero()
        Assert.Equal(0.0R, VideoThumbnailGrabber.MeanLumaOfFrame(Nothing, 32, 32, 32 * 4))
        Assert.Equal(0.0R, VideoThumbnailGrabber.MeanLumaOfFrame(New Byte(127) {}, 0, 32, 32 * 4))
        Assert.Equal(0.0R, VideoThumbnailGrabber.MeanLumaOfFrame(New Byte(127) {}, 32, 0, 32 * 4))
    End Sub

    ''' <summary>An RV32 frame of one colour: BGRA in memory, blue first.</summary>
    Private Shared Function SolidFrame(width As Integer, height As Integer,
                                       blue As Byte, green As Byte, red As Byte) As Byte()
        Dim frame(width * 4 * height - 1) As Byte
        For at As Integer = 0 To frame.Length - 1 Step 4
            frame(at) = blue
            frame(at + 1) = green
            frame(at + 2) = red
            frame(at + 3) = 255
        Next
        Return frame
    End Function

End Class
#End If
