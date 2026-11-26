#If Not NETFRAMEWORK Then
Option Strict On
Imports System.Globalization
Imports System.IO
Imports System.Threading
Imports ImageMagick
Imports Xunit

''' <summary>CAPTURE-OUTPUT, the frame kind: name, folder order, free ordinal, whole-file publication and the capture
''' time inside the JPEG.</summary>
Public Class VideoFrameCaptureTests
    Implements IDisposable

    Private Shared ReadOnly Captured As New Date(2026, 9, 26, 14, 30, 15, DateTimeKind.Local)
    Private Const Expected As String = "video_frame_260926_143015.jpg"

    Private ReadOnly root As String = Path.Combine(Path.GetTempPath(), "fms-frame-tests-" & Guid.NewGuid().ToString("N"))

    Public Sub New()
        Directory.CreateDirectory(root)
    End Sub

    Public Sub Dispose() Implements IDisposable.Dispose
        Directory.Delete(root, True)
    End Sub

    Private Function Under(name As String) As String
        Return Path.Combine(root, name)
    End Function

    <Theory>
    <InlineData("ru-RU")>
    <InlineData("ar-SA")>
    <InlineData("th-TH")>
    Public Sub The_name_is_invariant_in_every_culture(culture As String)
        Dim before As CultureInfo = Thread.CurrentThread.CurrentCulture
        Try
            Thread.CurrentThread.CurrentCulture = New CultureInfo(culture)
            Assert.Equal(Expected, VideoFrameCapture.FileName(Captured))
        Finally
            Thread.CurrentThread.CurrentCulture = before
        End Try
    End Sub

    <Fact>
    Public Sub A_second_frame_of_the_same_second_takes_the_ordinal_and_overwrites_nothing()
        Dim folders = VideoFrameCapture.Destinations("", Under("Frames"), Under("Downloads"))
        Dim first = VideoFrameCapture.Publish({1}, Captured, folders)
        Dim second = VideoFrameCapture.Publish({2}, Captured, folders)
        Assert.Equal(Path.Combine(Under("Frames"), Expected), first.FilePath)
        Assert.Equal(Path.Combine(Under("Frames"), "video_frame_260926_143015 (2).jpg"), second.FilePath)
        Assert.Equal({CByte(1)}, File.ReadAllBytes(first.FilePath))
        Assert.False(second.FellBack)
        Assert.Equal(2, Directory.GetFiles(Under("Frames")).Length) ' no part file is left
    End Sub

    <Fact>
    Public Sub The_chosen_folder_wins()
        Directory.CreateDirectory(Under("Chosen"))
        Dim saved = VideoFrameCapture.Publish({1}, Captured,
            VideoFrameCapture.Destinations(Under("Chosen"), Under("Frames"), Under("Downloads")))
        Assert.Equal(Path.Combine(Under("Chosen"), Expected), saved.FilePath)
        Assert.False(saved.FellBack)
        Assert.False(Directory.Exists(Under("Frames")))
    End Sub

    <Theory>
    <InlineData("missing")>
    <InlineData("relative\folder")>
    Public Sub A_chosen_folder_that_cannot_be_used_falls_back_to_the_default_and_says_so(chosen As String)
        Dim folder As String = If(chosen = "missing", Under("Gone"), chosen)
        Dim saved = VideoFrameCapture.Publish({1}, Captured,
            VideoFrameCapture.Destinations(folder, Under("Frames"), Under("Downloads")))
        Assert.Equal(Path.Combine(Under("Frames"), Expected), saved.FilePath)
        Assert.True(saved.FellBack)
        Assert.False(Directory.Exists(Under("Gone"))) ' a folder the user chose is never created
    End Sub

    <Fact>
    Public Sub An_unwritable_default_falls_back_to_downloads()
        File.WriteAllText(Under("Frames"), "a file where the folder should be")
        Dim saved = VideoFrameCapture.Publish({1}, Captured,
            VideoFrameCapture.Destinations("", Under("Frames"), Under("Downloads")))
        Assert.Equal(Path.Combine(Under("Downloads"), Expected), saved.FilePath)
        Assert.True(saved.FellBack)
    End Sub

    <Fact>
    Public Sub An_account_without_a_pictures_folder_goes_to_downloads_and_says_so()
        Dim saved = VideoFrameCapture.Publish({1}, Captured, VideoFrameCapture.Destinations("", "", Under("Downloads")))
        Assert.True(saved.FellBack)
    End Sub

    <Fact>
    Public Sub Nothing_is_reported_saved_when_no_folder_takes_the_frame()
        File.WriteAllText(Under("Frames"), "x")
        File.WriteAllText(Under("Downloads"), "x")
        Assert.Null(VideoFrameCapture.Publish({1}, Captured,
            VideoFrameCapture.Destinations("", Under("Frames"), Under("Downloads"))))
    End Sub

    <Fact>
    Public Sub Choosing_the_default_folder_is_not_a_second_destination()
        Assert.Equal(2, VideoFrameCapture.Destinations(Under("Frames") & "\", Under("Frames"), Under("Downloads")).Count)
    End Sub

    <Fact>
    Public Sub The_saved_file_is_a_jpeg_carrying_the_time_of_its_name_and_the_snapshot_is_removed()
        Dim snapshot As String = Under("snapshot.png")
        Using picture As New MagickImage(MagickColors.Red, 4UI, 3UI)
            picture.Write(snapshot, MagickFormat.Png)
        End Using
        Dim saved = VideoFrameCapture.Save(snapshot, Captured,
            VideoFrameCapture.Destinations("", Under("Frames"), Under("Downloads")))
        Assert.False(File.Exists(snapshot))
        Using result As New MagickImage(saved.FilePath)
            Assert.Equal(MagickFormat.Jpeg, result.Format)
            Assert.Equal(4UI, result.Width)
            Assert.Equal("2026:09:26 14:30:15", result.GetExifProfile().GetValue(ImageMagick.ExifTag.DateTimeOriginal).Value)
        End Using
    End Sub

End Class
#End If
