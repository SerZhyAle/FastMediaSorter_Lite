Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

' What the history page shows of the journal, apart from the words of ScheduledText (slice 14-A4, section 3.2 item 12).
'
' Pure over the entries: no file, no registry, no window. The facet (one operation or all), the facet's choices, the
' tone of a result and the length of a run are decided here once, so the old list and the kit page read the same answers.
' The journal line is not touched: everything here is derived from the members JournalEntry already has.
Friend NotInheritable Class ScheduledHistoryRows

    Private Sub New()
    End Sub

    ''' <summary>operationId "" = all operations (the facet's first item). The order of the entries is kept.</summary>
    Friend Shared Function Build(entries As IReadOnlyList(Of JournalEntry), operationId As String) As IReadOnlyList(Of JournalEntry)
        Dim result As New List(Of JournalEntry)()
        If entries Is Nothing Then Return result
        Dim all As Boolean = String.IsNullOrEmpty(operationId)
        For Each entry As JournalEntry In entries
            If entry Is Nothing Then Continue For
            If all OrElse String.Equals(entry.OperationId, operationId, StringComparison.Ordinal) Then result.Add(entry)
        Next
        Return result
    End Function

    ''' <summary>The facet choices: one (OperationId, OperationName) per operation present in the entries, in first-seen order.
    ''' An entry with no operation id (a note of the machine) is not an operation and gives no choice.</summary>
    Friend Shared Function Operations(entries As IReadOnlyList(Of JournalEntry)) As IReadOnlyList(Of KeyValuePair(Of String, String))
        Dim result As New List(Of KeyValuePair(Of String, String))()
        If entries Is Nothing Then Return result
        Dim seen As New HashSet(Of String)(StringComparer.Ordinal)
        For Each entry As JournalEntry In entries
            If entry Is Nothing OrElse String.IsNullOrEmpty(entry.OperationId) Then Continue For
            If seen.Add(entry.OperationId) Then
                result.Add(New KeyValuePair(Of String, String)(entry.OperationId, entry.OperationName))
            End If
        Next
        Return result
    End Function

    ''' <summary>The tone of the result cell (structure 4.2): failed, wall and refused are Error; skipped, cancelled and the notes
    ''' missed, late and busy are Warning; everything else (ok, resumed, an unknown code) is Normal.</summary>
    Friend Shared Function ResultTone(entry As JournalEntry) As ScheduledRowTone
        If entry Is Nothing Then Return ScheduledRowTone.Normal
        If entry.Kind = "note" Then
            Select Case entry.Code
                Case "missed", "late", "busy" : Return ScheduledRowTone.Warning
                Case Else : Return ScheduledRowTone.Normal
            End Select
        End If
        Select Case entry.Code
            Case "failed", "wall", "refused" : Return ScheduledRowTone.Error
            Case "skipped", "cancelled" : Return ScheduledRowTone.Warning
            Case Else : Return ScheduledRowTone.Normal
        End Select
    End Function

    ''' <summary>The length of a run: under a minute «{0} с», else «{0} мин {1} с»; "" for a note (it has no duration).</summary>
    Friend Shared Function DurationText(entry As JournalEntry) As String
        If entry Is Nothing OrElse entry.Kind <> "run" Then Return ""
        Dim seconds As Long = Math.Max(0L, entry.DurationMs) \ 1000L
        If seconds < 60L Then Return Localization.TF("{0} с", seconds)
        Return Localization.TF("{0} мин {1} с", seconds \ 60L, seconds Mod 60L)
    End Function

End Class
