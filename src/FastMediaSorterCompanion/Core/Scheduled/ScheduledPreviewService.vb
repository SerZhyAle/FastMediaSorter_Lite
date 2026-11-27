Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks

' Scheduled file operations (ticket FMSWIN-0403, slice 14-A3) - the "what would run now" scan as a service.
'
' The editor asks for a preview, the scan runs on a worker thread (it is read-only and changes nothing), and the answer
' comes back as one outcome in the order of structure/sm-scheduled.md 6.3: issues, a problem folder, a Drive source,
' files. No System.Windows.Forms and no System.Windows reference; an exception is logged here and never shown.

''' <summary>The six outcomes of a preview (structure/sm-scheduled.md 6.3).</summary>
Friend Enum ScheduledPreviewKind
    ''' <summary>The issues go under their rows; the group is not drawn.</summary>
    Issues = 0
    ''' <summary>A folder cannot be read: «Папка недоступна: {0}».</summary>
    Problem = 1
    ''' <summary>«Что придёт через Google Drive, станет известно при запуске.»</summary>
    DriveSource = 2
    ''' <summary>Summary, list, truncated mark.</summary>
    Files = 3
    ''' <summary>«Не удалось получить список.»; the exception goes to the log only.</summary>
    Failed = 4
    ''' <summary>The dialog closed; nothing is shown.</summary>
    Cancelled = 5
End Enum

Friend NotInheritable Class ScheduledPreviewOutcome

    Private Shared ReadOnly NoIssues As IReadOnlyList(Of ScheduledIssue) = New List(Of ScheduledIssue)().AsReadOnly()

    Friend ReadOnly Property Kind As ScheduledPreviewKind
    ''' <summary>Nothing for Issues, Failed and Cancelled.</summary>
    Friend ReadOnly Property Preview As ScheduledPreview
    ''' <summary>Kind = Issues: at least one; otherwise empty.</summary>
    Friend ReadOnly Property Issues As IReadOnlyList(Of ScheduledIssue)

    Friend Sub New(kind As ScheduledPreviewKind, preview As ScheduledPreview, issues As IReadOnlyList(Of ScheduledIssue))
        Me.Kind = kind
        Me.Preview = preview
        Me.Issues = If(issues, NoIssues)
    End Sub

End Class

Friend NotInheritable Class ScheduledPreviewService

    Private Sub New()
    End Sub

    ''' <summary>engine.RunExecutor.Preview(op, ct) on a worker thread (ScheduledExecutor.Preview); read-only.</summary>
    Friend Shared Async Function RunAsync(draft As ScheduledOperationDraft, basis As ScheduledOperation,
                                          engine As ScheduledEngine, ct As CancellationToken) As Task(Of ScheduledPreviewOutcome)
        If ct.IsCancellationRequested Then Return New ScheduledPreviewOutcome(ScheduledPreviewKind.Cancelled, Nothing, Nothing)
        Dim result As ScheduledPreview = Nothing
        Try
            Dim op As ScheduledOperation = draft.ToOperation(basis)
            result = Await Task.Run(Function() engine.RunExecutor.Preview(op, ct)).ConfigureAwait(False)
        Catch ex As OperationCanceledException
            Return New ScheduledPreviewOutcome(ScheduledPreviewKind.Cancelled, Nothing, Nothing)
        Catch ex As Exception
            AppFileLogger.LogException("Scheduled operations: preview", ex)
            Return New ScheduledPreviewOutcome(ScheduledPreviewKind.Failed, Nothing, Nothing)
        End Try
        If ct.IsCancellationRequested Then Return New ScheduledPreviewOutcome(ScheduledPreviewKind.Cancelled, Nothing, Nothing)
        Return OutcomeOf(result)
    End Function

    ''' <summary>The order of ShowPreview: issues, problem folder, Drive source, files.</summary>
    Friend Shared Function OutcomeOf(result As ScheduledPreview) As ScheduledPreviewOutcome
        If result.Issues.Count > 0 Then
            Return New ScheduledPreviewOutcome(ScheduledPreviewKind.Issues, Nothing, result.Issues.ToList().AsReadOnly())
        End If
        If result.Problem.IsProblem Then Return New ScheduledPreviewOutcome(ScheduledPreviewKind.Problem, result, Nothing)
        If result.DriveSource Then Return New ScheduledPreviewOutcome(ScheduledPreviewKind.DriveSource, result, Nothing)
        Return New ScheduledPreviewOutcome(ScheduledPreviewKind.Files, result, Nothing)
    End Function

End Class
