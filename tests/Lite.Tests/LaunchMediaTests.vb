#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports Xunit

''' <summary>
''' What a file on the command line lets the start do before the window exists (FMSWIN-0782). The answer is a guess the
''' display path may throw away, but it decides whether a decoder or the video engine is started at all - so a name that
''' is not a plain local or network file must answer None.
''' </summary>
Public NotInheritable Class LaunchMediaTests

    <Theory>
    <InlineData("C:\pics\photo.jpg")>
    <InlineData("C:\pics\PHOTO.JPEG")>
    <InlineData("C:\pics\a photo, with spaces.png")>
    <InlineData("D:\anim.webp")>
    <InlineData("\\server\share\photo.jpg")>
    Public Sub A_picture_starts_its_decode(target As String)
        Assert.Equal(LaunchWork.Picture, LaunchMedia.WorkFor(target))
    End Sub

    <Theory>
    <InlineData("C:\clips\film.mp4")>
    <InlineData("C:\clips\film.MKV")>
    <InlineData("\\server\share\film.mp4")>
    Public Sub A_video_starts_the_engine_and_the_driver(target As String)
        Assert.Equal(LaunchWork.Video, LaunchMedia.WorkFor(target))
    End Sub

    <Theory>
    <InlineData("C:\music\track.mp3")>
    <InlineData("\\server\music\track.M4A")>
    Public Sub A_track_starts_the_engine_alone(target As String)
        Assert.Equal(LaunchWork.Audio, LaunchMedia.WorkFor(target))
    End Sub

    <Theory>
    <InlineData("")>
    <InlineData("photo.jpg")>
    <InlineData(".\photo.jpg")>
    <InlineData("C:photo.jpg")>
    <InlineData("\photo.jpg")>
    <InlineData("sftp://host/photo.jpg")>
    <InlineData("http://host/film.mp4")>
    <InlineData("\\?\C:\pics\photo.jpg")>
    <InlineData("\\.\C:\pics\photo.jpg")>
    <InlineData("C:\pics")>
    <InlineData("C:\pics\")>
    <InlineData("C:\pics\drawing.svg")>
    <InlineData("C:\docs\page.txt")>
    <InlineData("C:\docs\book.pdf")>
    <InlineData("C:\docs\photos.zip")>
    <InlineData("C:\docs\photo.jpg.fd-sec")>
    Public Sub Anything_else_starts_nothing(target As String)
        Assert.Equal(LaunchWork.None, LaunchMedia.WorkFor(target))
    End Sub

    ' Its own fact: a VB InlineData(Nothing) passes a null argument array, not one null argument.
    <Fact>
    Public Sub No_argument_starts_nothing()
        Assert.Equal(LaunchWork.None, LaunchMedia.WorkFor(Nothing))
    End Sub

    <Fact>
    Public Sub A_name_with_a_null_character_starts_nothing()
        Assert.Equal(LaunchWork.None, LaunchMedia.WorkFor("C:\pics\photo" & ControlChars.NullChar & ".jpg"))
    End Sub

End Class
#End If
