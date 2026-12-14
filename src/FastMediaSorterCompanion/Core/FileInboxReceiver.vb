#If Not NETFRAMEWORK Then
Option Strict On
Option Explicit On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.IO
Imports System.Text

' Places verified received files from a sealed file transfer (DEVICE-EXCHANGE 1.36 / FMSWIN-0801) into
' the received-files folder without touching the system clipboard or ClipboardExchange.

Friend NotInheritable Class FileInboxReceiver

    Private Sub New()
    End Sub

    Private Shared ReadOnly ReservedDeviceNames As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase) From {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"
    }

    Private Shared ReadOnly InvalidFileChars As New HashSet(Of Char)(Path.GetInvalidFileNameChars())

    ''' <summary>Normalizes a contract-safe manifest base name into a safe Windows file name, handling
    ''' reserved device names, trailing dots/spaces, invalid characters, and empty fallback.</summary>
    Friend Shared Function SanitizeWindowsFileName(name As String) As String
        Dim raw As String = If(name, "").Trim()
        If raw.Length = 0 Then Return "file"
        Dim sb As New StringBuilder(raw.Length)
        For Each ch As Char In raw
            Dim code As Integer = AscW(ch)
            If code < &H20 OrElse code = &H7F OrElse ch = "/"c OrElse ch = "\"c OrElse InvalidFileChars.Contains(ch) Then
                sb.Append("_"c)
            Else
                sb.Append(ch)
            End If
        Next
        Dim cleaned As String = sb.ToString().TrimEnd("."c, " "c)
        If cleaned.Length = 0 OrElse cleaned = "." OrElse cleaned = ".." Then Return "file"

        Dim stem As String = Path.GetFileNameWithoutExtension(cleaned)
        If ReservedDeviceNames.Contains(stem) Then
            cleaned = "_" & cleaned
        End If
        If cleaned.Length > 200 Then
            Dim ext As String = Path.GetExtension(cleaned)
            If ext.Length > 32 Then ext = ext.Substring(0, 32)
            Dim keep As Integer = Math.Max(1, 200 - ext.Length)
            Dim cutStem As String = Path.GetFileNameWithoutExtension(cleaned)
            If cutStem.Length > keep Then cutStem = cutStem.Substring(0, keep).TrimEnd("."c, " "c)
            If cutStem.Length = 0 Then cutStem = "file"
            cleaned = cutStem & ext
        End If
        Return cleaned
    End Function

    ''' <summary>Moves verified temporary files into <paramref name="destinationFolder"/> using
    ''' <see cref="FreeNameRule.Find"/> on name collisions. Deletes moved or remaining temp files as needed.</summary>
    Friend Shared Function PlaceVerifiedFiles(destinationFolder As String, manifest As ExchangeFileManifest, tempPaths As IReadOnlyList(Of String)) As IReadOnlyList(Of String)
        If String.IsNullOrWhiteSpace(destinationFolder) Then Throw New ArgumentException("destinationFolder", NameOf(destinationFolder))
        If manifest Is Nothing Then Throw New ArgumentNullException(NameOf(manifest))
        If tempPaths Is Nothing Then Throw New ArgumentNullException(NameOf(tempPaths))
        If manifest.Files Is Nothing OrElse manifest.Files.Count <> tempPaths.Count Then
            Throw New ArgumentException("tempPaths count does not match manifest")
        End If

        Directory.CreateDirectory(destinationFolder)
        Dim reserved As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        Dim placed As New List(Of String)(manifest.Files.Count)

        For i As Integer = 0 To manifest.Files.Count - 1
            Dim safeName As String = SanitizeWindowsFileName(manifest.Files(i).Name)
            Dim candidate As String = Path.Combine(destinationFolder, safeName)
            If reserved.Contains(candidate) OrElse File.Exists(candidate) OrElse Directory.Exists(candidate) Then
                Dim found As String = FreeNameRule.Find(destinationFolder, safeName,
                                                        Function(folder, fileName) Path.Combine(folder, fileName),
                                                        Function(pathText) File.Exists(pathText) OrElse Directory.Exists(pathText),
                                                        reserved)
                If String.IsNullOrEmpty(found) Then
                    Throw New IOException("No free destination file name available in folder")
                End If
                candidate = found
            End If
            reserved.Add(candidate)
            MoveIntoPlace(tempPaths(i), candidate)
            placed.Add(candidate)
        Next
        Return placed
    End Function

    Private Shared Sub MoveIntoPlace(sourceTempPath As String, destinationPath As String)
        Try
            File.Move(sourceTempPath, destinationPath)
        Catch ex As IOException
            ' Cross-volume or locked fallback: copy then remove temp source
            File.Copy(sourceTempPath, destinationPath, overwrite:=False)
            Try
                File.Delete(sourceTempPath)
            Catch
            End Try
        End Try
    End Sub

End Class
#End If
