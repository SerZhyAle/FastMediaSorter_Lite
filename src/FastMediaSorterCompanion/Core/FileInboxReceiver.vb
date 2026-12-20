#If Not NETFRAMEWORK Then
Option Strict On
Option Explicit On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.IO

' Places verified received files from a sealed file transfer (DEVICE-EXCHANGE 1.36 / FMSWIN-0801) into
' the received-files folder without touching the system clipboard or ClipboardExchange.

Friend NotInheritable Class FileInboxReceiver

    Private Sub New()
    End Sub

    ''' <summary>Normalizes a contract-safe manifest base name into a safe Windows file name. The rule lives
    ''' once in the exchange kit (ExchangeKitFileReceive.SafeName, FMSWIN-0940); this forwards to it.</summary>
    Friend Shared Function SanitizeWindowsFileName(name As String) As String
        Return ExchangeKitFileReceive.SafeName(name)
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
