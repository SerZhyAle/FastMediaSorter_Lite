Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Globalization

''' <summary>
''' The two local-time forms of a worker timestamp (ISO 8601, UTC) that the sharing surfaces show. Moved
''' out of <c>Share_Status_Form</c> (spec 10-A3), which is dissolved by the overhaul; pure.
''' </summary>
Friend Module SharingFormat

    ''' <summary>Local "dd.MM.yyyy HH:mm"; "" when empty or unreadable.</summary>
    Friend Function LocalTime(iso As String) As String
        Return ToLocalForm(iso, "dd.MM.yyyy HH:mm")
    End Function

    ''' <summary>Compact local "dd.MM HH:mm" for the tray tooltip; "" when empty or unreadable.</summary>
    Friend Function ShortTime(iso As String) As String
        Return ToLocalForm(iso, "dd.MM HH:mm")
    End Function

    Private Function ToLocalForm(iso As String, pattern As String) As String
        If String.IsNullOrEmpty(iso) Then Return ""
        Dim dto As DateTimeOffset
        If DateTimeOffset.TryParse(iso, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal Or DateTimeStyles.AdjustToUniversal, dto) Then
            Return dto.ToLocalTime().ToString(pattern)
        End If
        Return ""
    End Function

End Module
