#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.IO

''' <summary>What a file on the command line lets the start do beside the building of the window.</summary>
Friend Enum LaunchWork
    ''' <summary>Nothing worth starting early.</summary>
    None = 0
    ''' <summary>A picture: its decode.</summary>
    Picture = 1
    ''' <summary>A video: the creation of the video engine and the loading of the display driver.</summary>
    Video = 2
    ''' <summary>An audio file: the same engine plays it, and it draws nothing through the driver.</summary>
    Audio = 3
End Enum

''' <summary>
''' Which work a launch with a file can start before the window exists (FMSWIN-0782). Pure: no I/O, no form, no
''' setting - <c>Main_Form.BeginLaunchMedia</c> acts on the answer.
'''
''' The answer is a guess that costs nothing when it is wrong. The file still goes through
''' <c>Main_Form.ProcessArgument</c> and every check there (missing, locked, a sleeping share, an archive, a
''' container); the early work is only taken over by the display path when that path asks for the very same file, and
''' is thrown away otherwise.
''' </summary>
Friend Module LaunchMedia

    ''' <summary>
    ''' The early work for <paramref name="target"/>. Only a full path qualifies: a resource address, a broadcast
    ''' link, a command and a relative name all answer None, and so does a device path, which some decoders refuse.
    ''' </summary>
    Friend Function WorkFor(target As String) As LaunchWork
        If String.IsNullOrEmpty(target) OrElse target.IndexOf(ControlChars.NullChar) >= 0 Then Return LaunchWork.None
        If target.StartsWith("\\?\", StringComparison.Ordinal) OrElse
           target.StartsWith("\\.\", StringComparison.Ordinal) Then Return LaunchWork.None
        If Not Path.IsPathFullyQualified(target) Then Return LaunchWork.None

        Select Case MediaKindClassifier.KindOf(target)
            Case MediaKind.Image
                ' The one picture format the viewer lists but has no decoder for.
                If MediaKindClassifier.ExtensionOf(target) = ".svg" Then Return LaunchWork.None
                Return LaunchWork.Picture
            Case MediaKind.Video
                Return LaunchWork.Video
            Case MediaKind.Audio
                Return LaunchWork.Audio
            Case Else
                Return LaunchWork.None
        End Select
    End Function

End Module
#End If
