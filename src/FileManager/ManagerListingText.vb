#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic

Friend NotInheritable Class ManagerListingText
    Private Sub New()
    End Sub

    Friend Shared Function Describe(result As ManagerListingResult) As String
        Select Case result.Status
            Case ManagerStatusKind.Denied, ManagerStatusKind.Disconnected
                If result.Failure IsNot Nothing Then
                    Dim reason As String = ResourceMessages.ForFailure(result.Failure)
                    If Not String.IsNullOrWhiteSpace(reason) Then Return reason
                End If
                Return If(result.Status = ManagerStatusKind.Denied,
                          Localization.T("Нет доступа к папке"), Localization.T("Нет связи с ресурсом"))
            Case ManagerStatusKind.Missing
                Return Localization.T("Папка не найдена")
            Case ManagerStatusKind.NotADirectory
                Return Localization.T("Это не папка")
            Case ManagerStatusKind.Cancelled
                Return Localization.T("Чтение папки отменено")
            Case ManagerStatusKind.OutsideRoot
                Return Localization.T("Путь выходит за пределы этого места")
            Case ManagerStatusKind.SignInNeeded
                Return Localization.T("Для этого ресурса нужен пароль - подключитесь к нему в главном окне")
            Case ManagerStatusKind.HostKeyUnknown
                Return Localization.T("Ключ сервера не подтверждён - подключитесь к нему в главном окне")
            Case ManagerStatusKind.Truncated
                If result.Failure IsNot Nothing AndAlso result.Failure.Kind = ResourceFailureKind.Timeout Then
                    Return Localization.TF("Сервер перестал отвечать - показано {0} элементов (F5 - повторить)", result.Entries.Count)
                End If
                Return Localization.T("Показана только часть папки - список неполный")
            Case Else
                Return Localization.T("Это место недоступно")
        End Select
    End Function

    ''' <summary>Human-readable location for status lines: resource title and folder segments
    ''' (e.g. "SM-S731B / LAB phone / tree-wide"), never a raw locator URL.</summary>
    Friend Shared Function DisplayLocation(place As ManagerPlace, directoryPath As String) As String
        If place Is Nothing Then Return StripUrlScheme(If(directoryPath, ""))
        If place.Kind = ResourceKind.Local Then
            Dim localPath As String = If(directoryPath, "").Trim()
            Return If(localPath.Length > 0, localPath, If(place.Title, "").Trim())
        End If

        Dim parts As New List(Of String)()
        Dim title As String = If(place.Title, "").Trim()
        If title.Length > 0 AndAlso title.IndexOf("://", StringComparison.Ordinal) < 0 Then
            parts.Add(title)
        End If

        Dim isPosix As Boolean = place.Kind = ResourceKind.Sftp OrElse place.Kind = ResourceKind.Drive
        Dim sep As Char() = If(isPosix, {"/"c}, {"/"c, "\"c})
        Dim comparison As StringComparison = If(isPosix, StringComparison.Ordinal, StringComparison.OrdinalIgnoreCase)

        Dim rootNorm As String = If(place.RootPath, "").TrimEnd(sep)
        If isPosix AndAlso rootNorm.Length = 0 Then rootNorm = "/"
        Dim rel As String = If(directoryPath, "").TrimEnd(sep)

        If rel.IndexOf("://", StringComparison.Ordinal) < 0 Then
            If rel.Length > rootNorm.Length AndAlso rel.StartsWith(rootNorm, comparison) Then
                Dim suffix As String = rel.Substring(rootNorm.Length).Trim(sep)
                For Each seg As String In suffix.Split(sep, StringSplitOptions.RemoveEmptyEntries)
                    parts.Add(seg)
                Next
            ElseIf rel.Length > 0 AndAlso Not String.Equals(rel, rootNorm, comparison) Then
                Dim trimmed As String = rel.Trim(sep)
                For Each seg As String In trimmed.Split(sep, StringSplitOptions.RemoveEmptyEntries)
                    parts.Add(seg)
                Next
            End If
        End If

        If parts.Count > 0 Then Return String.Join(" / ", parts)
        Return StripUrlScheme(If(directoryPath, ""))
    End Function

    Friend Shared Function ReadingStatus(location As ManagerLocation) As String
        If location Is Nothing Then Return Localization.T("Чтение папки..")
        Dim label As String = DisplayLocation(location.Place, location.DirectoryPath)
        If String.IsNullOrWhiteSpace(label) Then Return Localization.T("Чтение папки..")
        Return Localization.TF("Чтение: {0}.. (Esc - отмена)", label)
    End Function

    Friend Shared Function PreparingFilesStatus(foundFiles As Integer) As String
        If foundFiles <= 0 Then Return Localization.T("Чтение списка файлов..")
        Return Localization.TF("Чтение списка файлов: найдено {0}..", foundFiles)
    End Function

    Friend Shared Function VerifyingFilesStatus(checkedFiles As Integer, totalFiles As Integer) As String
        If totalFiles <= 0 OrElse checkedFiles <= 0 Then Return Localization.T("Проверка файлов..")
        Return Localization.TF("Проверка файлов: {0} из {1}..", Math.Min(checkedFiles, totalFiles), totalFiles)
    End Function

    Friend Shared Function ManifestText(fileCount As Integer, folderCount As Integer, totalBytes As Long,
                                        Optional unknownBytes As Boolean = False) As String
        Dim sizeText As String = If(unknownBytes OrElse totalBytes < 0L, Localization.T("Объём передачи неизвестен"), PanelText.FormatSize(totalBytes))
        Return Localization.TF("Файлов: {0}; папок: {1}; размер: {2}", fileCount, folderCount, sizeText)
    End Function

    Private Shared Function StripUrlScheme(text As String) As String
        If String.IsNullOrEmpty(text) Then Return ""
        Dim idx As Integer = text.IndexOf("://", StringComparison.Ordinal)
        If idx < 0 Then Return text
        Dim slash As Integer = text.IndexOf("/"c, idx + 3)
        If slash < 0 Then Return ""
        Dim pathPart As String = text.Substring(slash + 1)
        Try
            pathPart = Uri.UnescapeDataString(pathPart)
        Catch
        End Try
        Dim segs As String() = pathPart.Split("/"c, StringSplitOptions.RemoveEmptyEntries)
        Return String.Join(" / ", segs)
    End Function
End Class
#End If
