#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Globalization
Imports System.IO
Imports System.Runtime.InteropServices
Imports System.Security
Imports ImageMagick

''' <summary>One place a frame may be saved to. Only a folder the platform owns is created: a folder the user
''' chose that is gone counts as unreachable.</summary>
Friend Structure FrameFolder
    Friend ReadOnly Folder As String
    Friend ReadOnly CreateIfMissing As Boolean

    Friend Sub New(folder As String, createIfMissing As Boolean)
        Me.Folder = folder
        Me.CreateIfMissing = createIfMissing
    End Sub
End Structure

''' <summary>Where a published frame went.</summary>
Friend NotInheritable Class SavedVideoFrame
    Friend ReadOnly Property FilePath As String
    ''' <summary>An earlier folder of the order could not take the file, so the user must be told (rule 11).</summary>
    Friend ReadOnly Property FellBack As Boolean

    Friend Sub New(filePath As String, fellBack As Boolean)
        Me.FilePath = filePath
        Me.FellBack = fellBack
    End Sub
End Class

''' <summary>A frame taken from a video, as CAPTURE-OUTPUT asks: the name of the <c>video_frame</c> kind (rules 1 and
''' 3), a free ordinal instead of an overwrite (rules 5 and 6), the chosen folder, then <c>Pictures\Frames</c>, then
''' Downloads (rules 9 to 11), a file that appears only when whole (rule 12) and the capture time inside it
''' (rule 16). No form and no setting is read here.</summary>
Friend Module VideoFrameCapture

    Friend Const NamePrefix As String = "video_frame"
    Friend Const JpegQuality As UInteger = 95UI

    ''' <summary>How often the move is retried when another writer takes the chosen name first.</summary>
    Private Const MoveAttempts As Integer = 16

    ''' <summary><c>video_frame_yyMMdd_HHmmss.jpg</c>: local time of the grab, ASCII digits in every language.</summary>
    Friend Function FileName(captured As Date) As String
        Return NamePrefix & "_" & captured.ToString("yyMMdd_HHmmss", CultureInfo.InvariantCulture) & ".jpg"
    End Function

    ''' <summary><c>Pictures\Frames</c>, or an empty string when the account has no Pictures folder.</summary>
    Friend Function DefaultFolder() As String
        Dim pictures As String = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures,
                                                           Environment.SpecialFolderOption.DoNotVerify)
        Return If(String.IsNullOrEmpty(pictures), String.Empty, Path.Combine(pictures, "Frames"))
    End Function

    ''' <summary>The Downloads folder as the shell knows it, else "Downloads" under the profile.</summary>
    Friend Function DownloadsFolder() As String
        Dim found As IntPtr = IntPtr.Zero
        Try
            If SHGetKnownFolderPath(New Guid("374DE290-123F-4565-9164-39C4925E467B"), 0UI, IntPtr.Zero, found) = 0 Then
                Dim known As String = Marshal.PtrToStringUni(found)
                If Not String.IsNullOrWhiteSpace(known) Then Return known
            End If
        Catch ex As Exception When TypeOf ex Is COMException OrElse TypeOf ex Is DllNotFoundException OrElse TypeOf ex Is EntryPointNotFoundException
        Finally
            If found <> IntPtr.Zero Then Marshal.FreeCoTaskMem(found)
        End Try
        Return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads")
    End Function

    <DllImport("shell32.dll")>
    Private Function SHGetKnownFolderPath(<MarshalAs(UnmanagedType.LPStruct)> rfid As Guid,
                                          flags As UInteger, token As IntPtr, ByRef path As IntPtr) As Integer
    End Function

    ''' <summary>The order of rules 9 and 10: the user's choice when there is one, the default, Downloads and nothing
    ''' else. The first entry is where the frame is meant to go.</summary>
    Friend Function Destinations(chosen As String, defaultPath As String, downloadsPath As String) As List(Of FrameFolder)
        Dim order As New List(Of FrameFolder)()
        Dim wanted As String = If(chosen, String.Empty).Trim()
        If wanted.Length > 0 AndAlso Not SameFolder(wanted, defaultPath) Then order.Add(New FrameFolder(wanted, False))
        order.Add(New FrameFolder(defaultPath, True))
        order.Add(New FrameFolder(downloadsPath, True))
        Return order
    End Function

    Friend Function SameFolder(first As String, second As String) As Boolean
        If String.IsNullOrEmpty(first) OrElse String.IsNullOrEmpty(second) Then Return False
        Return String.Equals(Path.TrimEndingDirectorySeparator(first), Path.TrimEndingDirectorySeparator(second),
                             StringComparison.OrdinalIgnoreCase)
    End Function

    ''' <summary>The player's snapshot re-encoded as the kind's JPEG, carrying the capture time in EXIF
    ''' <c>DateTimeOriginal</c> and no other metadata.</summary>
    Friend Function ToJpeg(snapshot As Byte(), captured As Date) As Byte()
        Using source As New MemoryStream(snapshot, False)
            Using image As MagickImage = MagickReadGate.ReadFirstFrame(source, MagickReadGate.Sniff(source))
                image.Strip()
                Dim exif As New ExifProfile()
                exif.SetValue(ImageMagick.ExifTag.DateTimeOriginal,
                              captured.ToString("yyyy:MM:dd HH:mm:ss", CultureInfo.InvariantCulture))
                image.SetProfile(exif)
                image.Quality = JpegQuality
                Return image.ToByteArray(MagickFormat.Jpeg)
            End Using
        End Using
    End Function

    ''' <summary>Writes the frame into the first folder that takes it, or answers Nothing when none does.</summary>
    Friend Function Publish(jpeg As Byte(), captured As Date, folders As IEnumerable(Of FrameFolder)) As SavedVideoFrame
        Dim fellBack As Boolean = False
        For Each folder As FrameFolder In folders
            Dim saved As String = TryPublishInto(folder, FileName(captured), jpeg)
            If saved IsNot Nothing Then Return New SavedVideoFrame(saved, fellBack)
            fellBack = True
        Next
        Return Nothing
    End Function

    ''' <summary>Turns the player's snapshot file into the published frame; the snapshot is removed either way.
    ''' Blocking: call it off the UI thread, a chosen folder may be a slow share.</summary>
    Friend Function Save(snapshotPath As String, captured As Date, folders As IEnumerable(Of FrameFolder)) As SavedVideoFrame
        Try
            Return Publish(ToJpeg(File.ReadAllBytes(snapshotPath), captured), captured, folders)
        Finally
            TryDelete(snapshotPath)
        End Try
    End Function

    Private Function TryPublishInto(folder As FrameFolder, name As String, bytes As Byte()) As String
        ' A relative path would resolve against whatever the process's current folder happens to be.
        If String.IsNullOrEmpty(folder.Folder) OrElse Not Path.IsPathFullyQualified(folder.Folder) Then Return Nothing
        Dim partFile As String = Nothing
        Try
            If folder.CreateIfMissing Then
                Directory.CreateDirectory(folder.Folder)
            ElseIf Not Directory.Exists(folder.Folder) Then
                Return Nothing
            End If
            partFile = Path.Combine(folder.Folder, name & "." & Guid.NewGuid().ToString("N") & ".tmp")
            File.WriteAllBytes(partFile, bytes)
            For attempt As Integer = 1 To MoveAttempts
                Dim target As String = Path.Combine(folder.Folder, name)
                If Taken(target) Then
                    target = FreeNameRule.Find(folder.Folder, name, Function(a, b) Path.Combine(a, b), AddressOf Taken, Nothing)
                End If
                If target Is Nothing Then Return Nothing
                Try
                    File.Move(partFile, target)
                    Return target
                Catch ex As IOException When Taken(target)
                    ' Another writer took the name between the check and the move: choose again (rule 5).
                End Try
            Next
            Return Nothing
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse
                                   TypeOf ex Is ArgumentException OrElse TypeOf ex Is NotSupportedException OrElse
                                   TypeOf ex Is SecurityException
            AppFileLogger.LogException("Saving a video frame into " & folder.Folder, ex)
            Return Nothing
        Finally
            If partFile IsNot Nothing Then TryDelete(partFile)
        End Try
    End Function

    Private Function Taken(candidate As String) As Boolean
        Return File.Exists(candidate) OrElse Directory.Exists(candidate)
    End Function

    Private Sub TryDelete(filePath As String)
        Try
            If File.Exists(filePath) Then File.Delete(filePath)
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            AppFileLogger.LogException("Removing a temporary video frame file", ex)
        End Try
    End Sub

End Module
#End If
