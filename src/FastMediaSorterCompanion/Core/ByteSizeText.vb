Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Globalization

''' <summary>
''' N-6 (ticket FMSWIN-0402 part 13-C2): a byte count as the short size the Share Manager's lists show - "512 B", "1.5 KB",
''' "5120.0 MB" - in the culture of the interface. One formatter for the Drive queue's size column and the clipboard slot of the
''' local exchange server's account view. Pure.
''' </summary>
Friend NotInheritable Class ByteSizeText

    Private Sub New()
    End Sub

    Friend Shared Function Format(bytes As Long) As String
        If bytes < 1024L Then Return bytes.ToString(CultureInfo.CurrentCulture) & " B"
        If bytes < 1024L * 1024L Then Return (bytes / 1024.0).ToString("F1", CultureInfo.CurrentCulture) & " KB"
        Return (bytes / (1024.0 * 1024.0)).ToString("F1", CultureInfo.CurrentCulture) & " MB"
    End Function

End Class
