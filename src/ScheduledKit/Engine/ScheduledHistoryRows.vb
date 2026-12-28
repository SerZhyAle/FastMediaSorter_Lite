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

    ''' <summary>The details row «Последние запуски» of the page scheduled (slice 14-B): the first <paramref name="count"/>
    ''' entries of one operation in the order given (the journal reads newest first), one line each - time, trigger (a run
    ''' only) and result; "-" when the operation has none.</summary>
    Friend Shared Function RecentLine(entries As IReadOnlyList(Of JournalEntry), operationId As String, count As Integer,
                                      today As DateTime) As String
        If String.IsNullOrEmpty(operationId) Then Return "-"
        Dim lines As New List(Of String)()
        For Each entry As JournalEntry In Build(entries, operationId)
            If lines.Count >= count Then Exit For
            Dim parts As New List(Of String) From {ScheduledText.WhenText(entry.Timestamp, today)}
            If entry.Kind = "run" Then parts.Add(ScheduledText.TriggerText(entry.Trigger))
            parts.Add(ScheduledText.HistoryResultText(entry, includeBackupRetention:=False))
            lines.Add(String.Join(" - ", parts))
        Next
        Return If(lines.Count = 0, "-", String.Join(Environment.NewLine, lines))
    End Function

    ''' <summary>The row key of each entry of the page scheduled-history (slice 14-C). The journal keeps whole seconds, so
    ''' <see cref="KeyText"/> is not unique (two busy notes of one operation in one second): the n-th repeat of the same text,
    ''' counted from the OLDEST entry, gets the suffix "#n", so an entry added at the top leaves the older keys as they were.</summary>
    Friend Shared Function Keys(entries As IReadOnlyList(Of JournalEntry)) As Dictionary(Of JournalEntry, String)
        Dim result As New Dictionary(Of JournalEntry, String)()
        If entries Is Nothing Then Return result
        Dim seen As New Dictionary(Of String, Integer)(StringComparer.Ordinal)
        For i As Integer = entries.Count - 1 To 0 Step -1
            Dim entry As JournalEntry = entries(i)
            If entry Is Nothing OrElse result.ContainsKey(entry) Then Continue For
            Dim text As String = KeyText(entry)
            Dim n As Integer = 0
            seen.TryGetValue(text, n)
            n += 1
            seen(text) = n
            result(entry) = If(n = 1, text, text & "#" & n.ToString(System.Globalization.CultureInfo.InvariantCulture))
        Next
        Return result
    End Function

    ''' <summary>The recorded verdict of the newest successful run per operation id, from newest-first journal entries.</summary>
    Friend Shared Function LastOkVerdicts(entries As IReadOnlyList(Of JournalEntry)) As Dictionary(Of String, String)
        Dim result As New Dictionary(Of String, String)(StringComparer.Ordinal)
        If entries Is Nothing Then Return result
        For Each entry As JournalEntry In entries
            If entry Is Nothing OrElse String.IsNullOrEmpty(entry.OperationId) Then Continue For
            If result.ContainsKey(entry.OperationId) Then Continue For
            If entry.Kind = "run" AndAlso entry.Code = "ok" Then
                result(entry.OperationId) = If(entry.Verdict, "")
            End If
        Next
        Return result
    End Function

    ''' <summary>"stamp|operation|kind|code|trigger" - the stamp in the journal's own whole-second form.</summary>
    Friend Shared Function KeyText(entry As JournalEntry) As String
        If entry Is Nothing Then Return ""
        Return String.Join("|", entry.Timestamp.ToString("yyyy-MM-dd'T'HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture),
                           entry.OperationId, entry.Kind, entry.Code, entry.Trigger)
    End Function

End Class
