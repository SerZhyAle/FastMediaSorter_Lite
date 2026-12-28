Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Linq

' The rows of the page "scheduled" as it draws them (ticket FMSWIN-0393, specification 14-sm-scheduled, 14-A1).
'
' Pure over its arguments: the engine's snapshot, the two machine switches and the clock come in as parameters, nothing is
' read from ScheduledHost, a file or the registry, so the page and the facts see the same composition.

''' <summary>How a "last run" cell is toned (structure/sm-scheduled.md 3.3, row tone).</summary>
Friend Enum ScheduledRowTone
    Normal = 0
    Running = 1
    Warning = 2
    [Error] = 3
End Enum

''' <summary>One row of the list managerSchedList as the page draws it (structure/sm-scheduled.md 3.3).</summary>
Friend NotInheritable Class ScheduledListRow

    Friend ReadOnly Property Id As String
    Friend ReadOnly Property State As ScheduledOperationState
    Friend ReadOnly Property Enabled As Boolean
    ''' <summary>op.DisplayName(); never ScheduledText.RowTitleText, which adds the "! " prefix.</summary>
    Friend ReadOnly Property NameText As String
    ''' <summary>Record.SkippedSinceSuccess: the warning glyph and its tooltip.</summary>
    Friend ReadOnly Property Skipped As Boolean
    ''' <summary>ScheduledText.ShortActionName.</summary>
    Friend ReadOnly Property ActionText As String
    ''' <summary>ScheduledText.WhereText.</summary>
    Friend ReadOnly Property WhereText As String
    ''' <summary>ScheduledText.ShortLocation(op.Source).</summary>
    Friend ReadOnly Property SourceText As String
    ''' <summary>"" when the action has no destination.</summary>
    Friend ReadOnly Property DestinationText As String
    ''' <summary>ScheduledText.ScheduleText.</summary>
    Friend ReadOnly Property ScheduleText As String
    ''' <summary>ScheduledText.LastResultText(state), one line.</summary>
    Friend ReadOnly Property LastText As String
    Friend ReadOnly Property LastTone As ScheduledRowTone
    ''' <summary>"-" while the operation is not armable, the switch is off or the schedule is paused.</summary>
    Friend ReadOnly Property NextText As String
    ''' <summary>The sort key of the next-run column; Nothing together with "-".</summary>
    Friend ReadOnly Property NextAt As DateTime?

    Friend Sub New(id As String, state As ScheduledOperationState, enabled As Boolean, nameText As String,
                   skipped As Boolean, actionText As String, whereText As String, sourceText As String,
                   destinationText As String, scheduleText As String, lastText As String, lastTone As ScheduledRowTone,
                   nextText As String, nextAt As DateTime?)
        Me.Id = id
        Me.State = state
        Me.Enabled = enabled
        Me.NameText = nameText
        Me.Skipped = skipped
        Me.ActionText = actionText
        Me.WhereText = whereText
        Me.SourceText = sourceText
        Me.DestinationText = destinationText
        Me.ScheduleText = scheduleText
        Me.LastText = lastText
        Me.LastTone = lastTone
        Me.NextText = nextText
        Me.NextAt = nextAt
    End Sub

End Class

Friend NotInheritable Class ScheduledListRows

    Private Sub New()
    End Sub

    ''' <summary>The rows of a snapshot, in the engine's order. The next run is shown only while the machine switch is on
    ''' and the schedule is not paused (structure 3.3, column next).</summary>
    Friend Shared Function Build(snapshot As IReadOnlyList(Of ScheduledOperationState), paused As Boolean,
                                 featureOn As Boolean, now As DateTime,
                                 Optional lastVerdicts As IReadOnlyDictionary(Of String, String) = Nothing) As IReadOnlyList(Of ScheduledListRow)
        Dim rows As New List(Of ScheduledListRow)()
        If snapshot Is Nothing Then Return rows
        For Each state As ScheduledOperationState In snapshot
            Dim op As ScheduledOperation = state.Operation
            Dim nextAt As DateTime? = Nothing
            If featureOn AndAlso Not paused AndAlso op.IsArmable AndAlso state.UnreachableServiceLetter.Length = 0 Then nextAt = op.Record.NextRunAt
            Dim verdict As String = ""
            If lastVerdicts IsNot Nothing Then lastVerdicts.TryGetValue(op.Id, verdict)
            rows.Add(New ScheduledListRow(
                op.Id, state, op.Enabled, op.DisplayName(), op.Record.SkippedSinceSuccess,
                ScheduledText.ShortActionName(op.Action), ScheduledText.WhereText(op),
                ScheduledText.ShortSource(op),
                If(op.NeedsDestination, ScheduledText.ShortLocation(op.Destination), ""),
                ScheduledText.ScheduleText(op), ScheduledText.LastResultText(state, verdict), ToneOf(state),
                If(nextAt.HasValue, ScheduledText.WhenText(nextAt, now), "-"), nextAt))
        Next
        Return rows
    End Function

    ''' <summary>A running row is Running; a halted operation or a failed last run is an Error; a skipped or cancelled last
    ''' run is a Warning; everything else, a queued row included, is Normal.</summary>
    Private Shared Function ToneOf(state As ScheduledOperationState) As ScheduledRowTone
        If state.IsRunning Then Return ScheduledRowTone.Running
        If state.IsQueued Then Return ScheduledRowTone.Normal
        If state.UnreachableServiceLetter.Length > 0 Then Return ScheduledRowTone.Warning
        Dim op As ScheduledOperation = state.Operation
        If op.Halt <> ScheduledHalt.None Then Return ScheduledRowTone.Error
        Select Case op.Record.LastOutcome
            Case ScheduledRunOutcome.Failed, ScheduledRunOutcome.Wall, ScheduledRunOutcome.Refused
                Return ScheduledRowTone.Error
            Case ScheduledRunOutcome.Skipped, ScheduledRunOutcome.Cancelled
                Return ScheduledRowTone.Warning
            Case Else
                Return ScheduledRowTone.Normal
        End Select
    End Function

    ''' <summary>The soonest NextRunAt over enabled armable operations; Nothing while paused or switched off (the rows
    ''' then carry no NextAt).</summary>
    Friend Shared Function NextOfAll(rows As IReadOnlyList(Of ScheduledListRow)) As ScheduledListRow
        If rows Is Nothing Then Return Nothing
        Dim best As ScheduledListRow = Nothing
        For Each row As ScheduledListRow In rows
            If Not row.Enabled OrElse Not row.NextAt.HasValue Then Continue For
            If best Is Nothing OrElse row.NextAt.Value < best.NextAt.Value Then best = row
        Next
        Return best
    End Function

    ''' <summary>"Operations: {0} - enabled: {1} - running: {2} - failed: {3} - next: {4}".</summary>
    Friend Shared Function StatusLine(rows As IReadOnlyList(Of ScheduledListRow),
                                      Optional unreadableCount As Integer = 0) As String
        Dim items As IReadOnlyList(Of ScheduledListRow) = If(rows, New List(Of ScheduledListRow)())
        Dim soonest As ScheduledListRow = NextOfAll(items)
        Dim line As String = Localization.TF("Операций: {0} - включено: {1} - выполняется: {2} - с ошибкой: {3} - следующая: {4}",
                                             items.Count,
                                             Enumerable.Count(items, Function(r As ScheduledListRow) r.Enabled),
                                             Enumerable.Count(items, Function(r As ScheduledListRow) r.State.IsRunning),
                                             Enumerable.Count(items, Function(r As ScheduledListRow) r.LastTone = ScheduledRowTone.Error),
                                             If(soonest Is Nothing, "-", soonest.NextText))
        If unreadableCount > 0 Then
            Return Localization.TF("{0} - пропущено повреждённых: {1}", line, unreadableCount)
        End If
        Return line
    End Function

    ''' <summary>The closed head bar: "{state} - operations: {n} - next: {t}" or "{state} - no operations".</summary>
    Friend Shared Function HeadSummary(engineExists As Boolean, featureOn As Boolean, paused As Boolean,
                                       rows As IReadOnlyList(Of ScheduledListRow),
                                       Optional unreadableCount As Integer = 0) As String
        Dim state As String
        If Not engineExists Then
            state = Localization.T("не запущено")
        ElseIf Not featureOn Then
            state = Localization.T("выключено")
        ElseIf paused Then
            state = Localization.T("приостановлено")
        Else
            state = Localization.T("включено")
        End If
        Dim items As IReadOnlyList(Of ScheduledListRow) = If(rows, New List(Of ScheduledListRow)())
        Dim summary As String
        If items.Count = 0 Then
            summary = Localization.TF("{0} - операций нет", state)
        Else
            Dim soonest As ScheduledListRow = NextOfAll(items)
            summary = Localization.TF("{0} - операций: {1} - следующая: {2}", state, items.Count, If(soonest Is Nothing, "-", soonest.NextText))
        End If
        If unreadableCount > 0 Then
            Return Localization.TF("{0} - пропущено повреждённых: {1}", summary, unreadableCount)
        End If
        Return summary
    End Function

    ''' <summary>OpenWhen of the group "operations": engine missing, switch off, paused, a last failure, unreadable files,
    ''' or autostart off with at least one enabled operation.</summary>
    Friend Shared Function HeadIsAlarm(engineExists As Boolean, featureOn As Boolean, paused As Boolean,
                                       hasFailure As Boolean, autostartOn As Boolean,
                                       rows As IReadOnlyList(Of ScheduledListRow),
                                       Optional unreadableCount As Integer = 0) As Boolean
        If Not engineExists OrElse Not featureOn OrElse paused OrElse hasFailure OrElse unreadableCount > 0 Then Return True
        If autostartOn OrElse rows Is Nothing Then Return False
        Return rows.Any(Function(r As ScheduledListRow) r.Enabled)
    End Function

End Class
