Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Linq

' FMSWIN-0964: the public answers of the schedule verbs (contract APP-COMMANDS: schedule list / history / add / remove /
' run). Members() of a row or an answer gives the data of the verb as ordered name/value pairs with the verb's own member
' names, so a host writes them out without a list of names of its own. A value is a String, Boolean, Integer, Long or
' Nothing (JSON null); "operations" and "entries" hold a list with one such set of pairs per row.

''' <summary>The closed tokens of the schedule verbs' data and reasons.</summary>
Public NotInheritable Class ScheduledCommandTokens
    Private Sub New()
    End Sub

    Public Const ActionCopy As String = "copy"
    Public Const ActionMove As String = "move"
    Public Const ActionDelete As String = "delete"
    Public Const ActionArchive As String = "archive"
    Public Const ActionFillFreeSpace As String = "fill-free-space"
    Public Const ActionBackup As String = "backup"
    Public Const ActionUnknown As String = "unknown"

    Public Const RetentionGenerations As String = "generations"
    Public Const RetentionKeepDays As String = "keep-days"
    Public Const RetentionKeepDaysMonthly As String = "keep-days+keep-monthly"

    Public Const ResultNone As String = "none"
    Public Const ResultUnknown As String = "unknown"
    Public Const ResultOk As String = "ok"
    Public Const ResultFailed As String = "failed"
    Public Const ResultRefused As String = "refused"
    Public Const ResultWall As String = "wall"
    Public Const ResultCancelled As String = "cancelled"
    Public Const ResultSkipped As String = "skipped"
    ''' <summary>The <c>outcome</c> of a run that was accepted and not waited for.</summary>
    Public Const ResultQueued As String = "queued"

    Public Const ReasonBadArgument As String = "bad-argument"
    Public Const ReasonTargetMissing As String = "target-missing"
    Public Const ReasonBusy As String = "busy"
    Public Const ReasonCancelled As String = "cancelled"
    Public Const ReasonError As String = "error"
    Public Const ReasonNoSpace As String = "no-space"
    Public Const ReasonNetwork As String = "network"
End Class

''' <summary>What every schedule verb answers.</summary>
Public MustInherit Class ScheduledCommandAnswer
    Friend Sub New()
    End Sub

    ''' <summary>"" when the verb did what was asked (or accepted it), else one of the Reason tokens of
    ''' <see cref="ScheduledCommandTokens"/>.</summary>
    Public Property Reason As String = ""

    ''' <summary>The answer in the host's UI language; "" when <see cref="BadToken"/> says it all.</summary>
    Public Property Message As String = ""

    ''' <summary>The option or argument whose value was refused (<c>--keep</c>, <c>--source</c>, <c>target</c>), spelled as
    ''' the verb spells it, else "". The host words it as it words any bad value.</summary>
    Public Property BadToken As String = ""

    Public ReadOnly Property Succeeded As Boolean
        Get
            Return Reason.Length = 0
        End Get
    End Property

    ''' <summary>The data of the answer; Nothing when the verb carries none.</summary>
    Public Overridable Function Members() As IReadOnlyList(Of KeyValuePair(Of String, Object))
        Return Nothing
    End Function

    Friend Shared Function Pair(name As String, value As Object) As KeyValuePair(Of String, Object)
        Return New KeyValuePair(Of String, Object)(name, value)
    End Function
End Class

''' <summary>One operation of <c>schedule list</c>.</summary>
Public NotInheritable Class ScheduledOperationRow
    Friend Sub New()
    End Sub

    Public Property Id As String = ""
    ''' <summary>The name its owner gave it; may be empty.</summary>
    Public Property Name As String = ""
    Public Property Action As String = ""
    Public Property Source As String = ""
    Public Property Destination As String = ""
    Public Property Enabled As Boolean
    ''' <summary>Daily start, HH:mm.</summary>
    Public Property StartTime As String = ""
    Public Property IntervalMinutes As Long
    ''' <summary>ISO 8601 with offset, or Nothing while the operation is not armed.</summary>
    Public Property NextRun As String
    Public Property LastResult As String = ""
    ''' <summary>Backups only; Nothing for every other action, as are the four members below.</summary>
    Public Property Retention As String
    Public Property Keep As Long?
    Public Property KeepDays As Long?
    Public Property KeepMonthly As Boolean?
    Public Property SkipLinks As Boolean?
    Public Property ExcludeDirs As String
    Public Property ExcludeFiles As String

    Public Function Members() As IReadOnlyList(Of KeyValuePair(Of String, Object))
        Dim pair = Function(name As String, value As Object) New KeyValuePair(Of String, Object)(name, value)
        Dim list As New List(Of KeyValuePair(Of String, Object)) From {
            pair("id", Id), pair("name", Name), pair("action", Action), pair("source", Source),
            pair("destination", Destination), pair("enabled", Enabled), pair("startTime", StartTime),
            pair("intervalMinutes", IntervalMinutes), pair("nextRun", NextRun), pair("lastResult", LastResult)}
        If Retention IsNot Nothing Then
            list.Add(pair("retention", Retention))
            If KeepDays.HasValue Then list.Add(pair("keepDays", KeepDays.Value))
            If Keep.HasValue Then list.Add(pair("keep", Keep.Value))
            list.Add(pair("keepMonthly", KeepMonthly.GetValueOrDefault()))
            list.Add(pair("skipLinks", SkipLinks.GetValueOrDefault()))
            If Not String.IsNullOrEmpty(ExcludeDirs) Then list.Add(pair("excludeDirs", ExcludeDirs))
            If Not String.IsNullOrEmpty(ExcludeFiles) Then list.Add(pair("excludeFiles", ExcludeFiles))
        End If
        Return list
    End Function
End Class

''' <summary>The answer of <c>schedule list</c>.</summary>
Public NotInheritable Class ScheduledListAnswer
    Inherits ScheduledCommandAnswer

    Friend Sub New()
    End Sub

    Public Property Operations As IReadOnlyList(Of ScheduledOperationRow) = New List(Of ScheduledOperationRow)()

    Public Overrides Function Members() As IReadOnlyList(Of KeyValuePair(Of String, Object))
        If Not Succeeded Then Return Nothing
        Return New List(Of KeyValuePair(Of String, Object)) From {
            Pair("operations", Operations.Select(Function(row) row.Members()).ToList())}
    End Function
End Class

''' <summary>One journal entry of <c>schedule history</c>.</summary>
Public NotInheritable Class ScheduledHistoryRow
    Friend Sub New()
    End Sub

    Public Property Time As String = ""
    Public Property OperationId As String = ""
    Public Property Operation As String = ""
    Public Property Kind As String = ""
    Public Property Trigger As String = ""
    Public Property Outcome As String = ""
    Public Property Files As Integer
    Public Property Failed As Integer
    Public Property Bytes As Long
    Public Property DurationMs As Long
    Public Property Generation As Long?
    Public Property RetiredGeneration As Long?
    Public Property RetiredCount As Long?
    Public Property KeptCount As Long?
    Public Property KeepDays As Long?
    Public Property MonthlyKept As Long?
    Public Property SkippedLinks As Long?
    Public Property Detail As String = ""
    ''' <summary>What a backup left out, "code|path" each.</summary>
    Public Property LeftOut As IReadOnlyList(Of String) = Array.Empty(Of String)()

    ''' <summary>Every member of the verb, the absent numbers as Nothing.</summary>
    Public Function Members() As IReadOnlyList(Of KeyValuePair(Of String, Object))
        Dim pair = Function(name As String, value As Object) New KeyValuePair(Of String, Object)(name, value)
        Dim boxed = Function(value As Long?) If(value.HasValue, CObj(value.Value), Nothing)
        Return New List(Of KeyValuePair(Of String, Object)) From {
            pair("time", Time), pair("operationId", OperationId), pair("operation", Operation), pair("kind", Kind),
            pair("trigger", Trigger), pair("outcome", Outcome), pair("files", Files), pair("failed", Failed),
            pair("bytes", Bytes), pair("durationMs", DurationMs), pair("generation", boxed(Generation)),
            pair("retiredGeneration", boxed(RetiredGeneration)), pair("retiredCount", boxed(RetiredCount)),
            pair("keptCount", boxed(KeptCount)), pair("keepDays", boxed(KeepDays)),
            pair("monthlyKept", boxed(MonthlyKept)), pair("skippedLinks", boxed(SkippedLinks)), pair("detail", Detail),
            pair("leftOut", LeftOut)}
    End Function
End Class

''' <summary>The answer of <c>schedule history</c>, newest first. <see cref="ScheduledCommandAnswer.Message"/> is the
''' readable text of the entries.</summary>
Public NotInheritable Class ScheduledHistoryAnswer
    Inherits ScheduledCommandAnswer

    Friend Sub New()
    End Sub

    Public Property Entries As IReadOnlyList(Of ScheduledHistoryRow) = New List(Of ScheduledHistoryRow)()

    Public Overrides Function Members() As IReadOnlyList(Of KeyValuePair(Of String, Object))
        If Not Succeeded Then Return Nothing
        Return New List(Of KeyValuePair(Of String, Object)) From {
            Pair("entries", Entries.Select(Function(row) row.Members()).ToList())}
    End Function
End Class

''' <summary>What <c>schedule add</c> takes. Only backups are added by command.</summary>
Public NotInheritable Class ScheduledBackupRequest
    Public Property Action As String = ScheduledCommandTokens.ActionBackup
    ''' <summary>A full drive or UNC path: the host resolves a relative one against its caller's folder.</summary>
    Public Property Source As String = ""
    Public Property Destination As String = ""
    ''' <summary>HH:mm or H:mm.</summary>
    Public Property Daily As String = ""
    ''' <summary>Nothing = not given: an existing operation keeps its name.</summary>
    Public Property Name As String
    Public Property Keep As Integer?
    Public Property KeepDays As Integer?
    ''' <summary>Needs <see cref="KeepDays"/>.</summary>
    Public Property KeepMonthly As Boolean
    ''' <summary>Nothing = not given: an existing operation keeps its setting.</summary>
    Public Property SkipLinks As Boolean?
    ''' <summary>Nothing = not given: an existing operation keeps its setting. Semicolon-separated directory patterns.</summary>
    Public Property ExcludeDirs As String
    ''' <summary>Nothing = not given: an existing operation keeps its setting. Semicolon-separated file globs.</summary>
    Public Property ExcludeFiles As String
End Class

''' <summary>The answer of <c>schedule add</c>.</summary>
Public NotInheritable Class ScheduledAddAnswer
    Inherits ScheduledCommandAnswer

    Friend Sub New()
    End Sub

    Public Property Id As String = ""
    ''' <summary>False when the operation with this action, source and destination was updated.</summary>
    Public Property Created As Boolean
    Public Property NextRun As String
    ''' <summary>The refusals of the save, one localized sentence each.</summary>
    Public Property Issues As IReadOnlyList(Of String) = New List(Of String)()

    Public Overrides Function Members() As IReadOnlyList(Of KeyValuePair(Of String, Object))
        If Not Succeeded Then Return Nothing
        Return New List(Of KeyValuePair(Of String, Object)) From {
            Pair("id", Id), Pair("created", Created), Pair("nextRun", NextRun)}
    End Function
End Class

''' <summary>The answer of <c>schedule remove</c>. Not found is <c>target-missing</c>; a name several operations carry is
''' <c>bad-argument</c>.</summary>
Public NotInheritable Class ScheduledRemoveAnswer
    Inherits ScheduledCommandAnswer

    Friend Sub New()
    End Sub

    Public Property Id As String = ""

    Public Overrides Function Members() As IReadOnlyList(Of KeyValuePair(Of String, Object))
        If Not Succeeded Then Return Nothing
        Return New List(Of KeyValuePair(Of String, Object)) From {Pair("id", Id), Pair("removed", True)}
    End Function
End Class

''' <summary>The answer of <c>schedule run</c>.</summary>
Public NotInheritable Class ScheduledRunAnswer
    Inherits ScheduledCommandAnswer

    Friend Sub New()
    End Sub

    ''' <summary>What the engine did with the request; meaningful once the target was resolved.</summary>
    Public Property Trigger As TriggerOutcome = TriggerOutcome.NothingToRun
    ''' <summary>False when the request was refused before anything was queued: there is no data then.</summary>
    Public Property HasData As Boolean
    ''' <summary>True for an accepted run that was not waited for.</summary>
    Public ReadOnly Property Queued As Boolean
        Get
            Return HasData AndAlso Not Completed
        End Get
    End Property

    Public Property QueuedCount As Integer
    Public Property Completed As Boolean
    Public Property SucceededCount As Integer
    Public Property FailedCount As Integer
    ''' <summary>A Result token; the first failed run's when any failed.</summary>
    Public Property Outcome As String = ""

    Public Overrides Function Members() As IReadOnlyList(Of KeyValuePair(Of String, Object))
        If Not HasData Then Return Nothing
        Return New List(Of KeyValuePair(Of String, Object)) From {
            Pair("queued", QueuedCount), Pair("completed", Completed), Pair("succeeded", SucceededCount),
            Pair("failed", FailedCount), Pair("outcome", Outcome)}
    End Function
End Class
