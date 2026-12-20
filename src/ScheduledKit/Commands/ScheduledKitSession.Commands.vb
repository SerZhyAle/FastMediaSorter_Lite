Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Threading.Tasks

' FMSWIN-0964: the public command surface of the schedule verbs for a host that is not a friend assembly. List and history
' read a dormant session (no election, nothing run); add, remove and run need a started one, which may or may not host the
' store - the engine writes and forwards by the rules of SCHEDULED-OPERATIONS either way.

Partial Public NotInheritable Class ScheduledKitSession

    ''' <summary>How many entries <see cref="ReadScheduleHistory"/> answers when not told.</summary>
    Public Const DefaultHistoryLast As Integer = ScheduledCommandLogic.DefaultHistoryLast

    ''' <summary><c>schedule list</c>: every readable operation of the store.</summary>
    Public Function ReadScheduleList() As ScheduledListAnswer
        EnsureOffered()
        Return ScheduledCommandLogic.List(_store, DateTime.Now, TimeZoneInfo.Local)
    End Function

    ''' <summary><c>schedule history</c>: the journal, newest first.</summary>
    ''' <param name="operation">An id or a name; Nothing or empty = every operation.</param>
    ''' <param name="last">1..500.</param>
    Public Function ReadScheduleHistory(Optional operation As String = Nothing,
                                        Optional last As Integer = DefaultHistoryLast) As ScheduledHistoryAnswer
        EnsureOffered()
        Return ScheduledCommandLogic.History(_journal, _store, operation, last, TimeZoneInfo.Local)
    End Function

    ''' <summary><c>schedule add</c>: creates or updates a backup operation.</summary>
    Public Function AddBackup(request As ScheduledBackupRequest) As ScheduledAddAnswer
        ArgumentNullException.ThrowIfNull(request)
        EnsureStarted()
        Return ScheduledCommandLogic.AddBackup(_engine, request)
    End Function

    ''' <summary><c>schedule remove</c>.</summary>
    ''' <param name="target">An id or an exact name.</param>
    Public Function RemoveOperation(target As String) As ScheduledRemoveAnswer
        EnsureStarted()
        Return ScheduledCommandLogic.Remove(_engine, target)
    End Function

    ''' <summary><c>schedule run &lt;target&gt;</c>. With <paramref name="wait"/> the task ends when the run has; do not block
    ''' the UI thread on it.</summary>
    Public Function RunScheduledAsync(target As String, Optional wait As Boolean = False) As Task(Of ScheduledRunAnswer)
        EnsureStarted()
        Return ScheduledCommandLogic.RunAsync(_engine, False, wait, target)
    End Function

    ''' <summary><c>schedule run --all</c>.</summary>
    Public Function RunAllScheduledAsync(Optional wait As Boolean = False) As Task(Of ScheduledRunAnswer)
        EnsureStarted()
        Return ScheduledCommandLogic.RunAsync(_engine, True, wait, "")
    End Function

    Private Sub EnsureStarted()
        EnsureOffered()
        If Not IsStarted Then Throw New InvalidOperationException("Start the scheduled kit session before this call.")
    End Sub

End Class
