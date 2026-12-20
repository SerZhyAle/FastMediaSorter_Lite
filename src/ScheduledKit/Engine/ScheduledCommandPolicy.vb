Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Linq

' Which command of the page "scheduled" runs and, when it does not, the sentence that says why (ticket FMSWIN-0393,
' specification 14-sm-scheduled, 14-A1; structure/sm-scheduled.md 3.4, 3.5, 3.9).
'
' Pure: the selection, the rows, whether the engine exists and the pause switch come in as parameters.

Friend Enum ScheduledPageCommand
    Edit = 0
    RunNow = 1
    RunAll = 2
    Export = 3
    Import = 4
    [New] = 5
    Delete = 6
    RestoreBackup = 7
End Enum

Friend Structure ScheduledCommandState

    Friend ReadOnly Enabled As Boolean
    ''' <summary>"" when enabled; the DisabledReason sentence otherwise ("" too while a command only waits for a selection).</summary>
    Friend ReadOnly Reason As String

    Friend Sub New(enabled As Boolean, reason As String)
        Me.Enabled = enabled
        Me.Reason = If(reason, "")
    End Sub

End Structure

Friend NotInheritable Class ScheduledCommandPolicy

    Private Sub New()
    End Sub

    ''' <summary>selected = Nothing when no row is selected. engineExists = False gives the managerSchedEngine reason to
    ''' every command.</summary>
    Friend Shared Function [For](command As ScheduledPageCommand, selected As ScheduledListRow,
                                 rows As IReadOnlyList(Of ScheduledListRow), engineExists As Boolean,
                                 paused As Boolean) As ScheduledCommandState
        If Not engineExists Then
            Return New ScheduledCommandState(False, Localization.TF("Механизм выполнения не запущен. Закройте программу {0} и откройте её снова.", Localization.HostName()))
        End If
        Dim list As IReadOnlyList(Of ScheduledListRow) = If(rows, New List(Of ScheduledListRow)())
        Select Case command
            Case ScheduledPageCommand.Edit
                If selected Is Nothing Then Return New ScheduledCommandState(False, "")
                If selected.State.Operation.Halt = ScheduledHalt.InvalidDefinition Then
                    Return New ScheduledCommandState(False, ScheduledText.IssueText(New ScheduledIssue(ScheduledIssueCode.DefinitionUnreadable)))
                End If
            Case ScheduledPageCommand.RunNow
                If selected Is Nothing Then Return New ScheduledCommandState(False, "")
                If selected.State.IsRunning OrElse selected.State.IsQueued Then
                    Return New ScheduledCommandState(False, Localization.T("Эта операция уже выполняется или ждёт очереди."))
                End If
            Case ScheduledPageCommand.RestoreBackup
                If selected Is Nothing Then Return New ScheduledCommandState(False, "")
                Return ScheduledBackupRestorePolicy.CheckOperation(selected.State.Operation, selected.State.IsRunning, selected.State.IsQueued)
            Case ScheduledPageCommand.RunAll
                If paused Then
                    Return New ScheduledCommandState(False, Localization.T("Расписание приостановлено: сначала возобновите его."))
                End If
                If Not list.Any(Function(r As ScheduledListRow) r.Enabled) Then
                    Return New ScheduledCommandState(False, Localization.T("Нет включённых операций."))
                End If
            Case ScheduledPageCommand.Export
                If list.Count = 0 Then Return New ScheduledCommandState(False, Localization.T("Нет операций для экспорта."))
            Case ScheduledPageCommand.Delete
                If selected Is Nothing Then Return New ScheduledCommandState(False, "")
        End Select
        Return New ScheduledCommandState(True, "")
    End Function

End Class
