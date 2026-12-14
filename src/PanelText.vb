#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Globalization

''' <summary>The words and numbers of the details list. Pure, so a size is spelled the same on
''' every machine and a kind has one name in one place.</summary>
Friend Module PanelText

    ''' <summary>What a row IS in words (257): a link and a folder have no media kind, so they say so; a file takes its kind's name.</summary>
    Friend Function KindName(row As PanelFileRow) As String
        If row Is Nothing Then Return ""
        If row.IsLink Then Return Localization.T("Ссылка")
        If row.IsDirectory Then Return Localization.T("Папка")
        Return KindName(row.Kind)
    End Function

    Friend Function KindName(kind As MediaKind) As String
        Select Case kind
            Case MediaKind.Image : Return Localization.T("Изображение")
            Case MediaKind.Video : Return Localization.T("Видео")
            Case MediaKind.Audio : Return Localization.T("Аудио")
            Case MediaKind.Document : Return Localization.T("Документ")
            Case MediaKind.Container : Return Localization.T("Контейнер")
            Case MediaKind.Book : Return Localization.T("Книга")
            Case MediaKind.Stream : Return Localization.T("Поток")
            Case Else : Return Localization.T("Файл")
        End Select
    End Function

    ''' <summary>"4.2 MB". Units are the ones the audio plate and Explorer's own details view use;
    ''' empty for a row with no metadata yet (-1) rather than a "0" that would be a lie.</summary>
    Friend Function FormatSize(bytes As Long) As String
        If bytes < 0 Then Return ""
        Dim units() As String = {"B", "KB", "MB", "GB", "TB"}
        Dim size As Double = bytes
        Dim unit As Integer = 0
        While size >= 1024 AndAlso unit < units.Length - 1
            size /= 1024
            unit += 1
        End While
        Return If(unit = 0, CInt(size).ToString(CultureInfo.InvariantCulture), size.ToString("0.0", CultureInfo.InvariantCulture)) & " " & units(unit)
    End Function

    Friend Function FormatSpeed(bytesPerSecond As Double) As String
        If Double.IsNaN(bytesPerSecond) OrElse Double.IsInfinity(bytesPerSecond) OrElse bytesPerSecond <= 0.0 Then Return ""
        Return FormatSize(CLng(Math.Round(bytesPerSecond))) & "/s"
    End Function

    Friend Function FormatBatchProgress(index As Integer, total As Integer, name As String, bytesDone As Long, totalBytes As Long,
                                          Optional bytesPerSecond As Double = 0.0, Optional waitingForConnection As Boolean = False) As String
        Dim result As String = Localization.TF("Файл {0} из {1}: {2}", index, total, Localization.LtrValue(If(name, "")))
        If totalBytes > 0 Then
            Dim clampedDone As Long = Math.Max(0L, Math.Min(totalBytes, bytesDone))
            Dim pct As Integer = CInt(Math.Round((clampedDone / CDbl(totalBytes)) * 100.0))
            Dim details As String = FormatSize(clampedDone) & " / " & FormatSize(totalBytes) & " (" & pct.ToString(CultureInfo.InvariantCulture) & "%)"
            If Not waitingForConnection Then
                Dim speed As String = FormatSpeed(bytesPerSecond)
                If speed.Length > 0 Then details &= ", " & speed
            End If
            result &= " - " & details
        End If
        If waitingForConnection Then
            Dim waitingText As String = Localization.T("Ожидание связи..")
            result = String.Join(" - ", New String() {result, waitingText})
        End If
        Return result
    End Function

    Friend Function FormatDate(modified As DateTime, hasMetadata As Boolean) As String
        If Not hasMetadata OrElse modified = DateTime.MinValue Then Return ""
        Return modified.ToString("g", CultureInfo.CurrentCulture)
    End Function

End Module
#End If
