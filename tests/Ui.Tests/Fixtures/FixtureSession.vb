Imports System.Threading
Imports System.Threading.Tasks
Imports Fms.UiKit.Model

Friend NotInheritable Class FixtureSession
    Implements IPageSession

    Private ReadOnly _answers As New Queue(Of String)()

    Public ReadOnly Notices As New List(Of (Text As String, Tone As Tone))()
    Public ReadOnly Navigations As New List(Of (PageId As String, RowId As String))()
    Public ReadOnly Windows As New List(Of (WindowId As String, PageId As String))()
    Public ReadOnly Dialogs As New List(Of DialogSpec)()
    Public ReadOnly StatusJobs As New List(Of String)()
    ''' <summary>When set, answers a shown dialog in place of the queued ids (a picked path, an editor's save).</summary>
    Public Property Responder As Func(Of DialogSpec, Task(Of DialogOutcome))
    Public Property CloseResult As Object
    Public Property TitleDetail As String
    Public Property LastStatusText As String
    Public Property LastStatusTone As Tone = Tone.Neutral
    Public Property RefreshCount As Integer

    Public ReadOnly Property OwnerHandle As IntPtr Implements IPageSession.OwnerHandle
    Public ReadOnly Property Cancel As CancellationToken Implements IPageSession.Cancel

    Public Sub QueueOutcome(answerId As String)
        _answers.Enqueue(answerId)
    End Sub

    Public Function RefreshAsync() As Task Implements IPageSession.RefreshAsync
        RefreshCount += 1
        Return Task.CompletedTask
    End Function

    Public Sub Notify(text As String, Optional tone As Tone = Tone.Neutral) Implements IPageSession.Notify
        Notices.Add((text, tone))
    End Sub

    Public Sub Navigate(pageId As String, Optional rowId As String = Nothing) Implements IPageSession.Navigate
        Navigations.Add((pageId, rowId))
    End Sub

    Public Sub OpenWindow(windowId As String, Optional pageId As String = Nothing) Implements IPageSession.OpenWindow
        Windows.Add((windowId, pageId))
    End Sub

    Public Function ShowAsync(dialog As DialogSpec) As Task(Of DialogOutcome) Implements IPageSession.ShowAsync
        Dialogs.Add(dialog)
        If Responder IsNot Nothing Then Return Responder.Invoke(dialog)
        Dim answerId As String = If(_answers.Count > 0, _answers.Dequeue(), "cancel")
        Dim answer As DialogAnswer = If(dialog.Answers, Array.Empty(Of DialogAnswer)()).
            FirstOrDefault(Function(item) String.Equals(item.Id, answerId, StringComparison.Ordinal))
        Dim role As AnswerRole = If(answer?.Role, If(answerId = "cancel", AnswerRole.Cancel, AnswerRole.Affirmative))
        Return Task.FromResult(New DialogOutcome(answerId, role, False, Nothing, Nothing))
    End Function

    Public Function RunAsync(job As ProgressDialog) As Task(Of DialogOutcome) Implements IPageSession.RunAsync
        Return ShowAsync(job)
    End Function

    Public Sub CloseWindow(Optional result As Object = Nothing) Implements IPageSession.CloseWindow
        CloseResult = result
    End Sub

    Public Function RunInStatusAsync(caption As String,
                                     work As Func(Of IProgressSink, CancellationToken, Task)) As Task Implements IPageSession.RunInStatusAsync
        StatusJobs.Add(caption)
        Return work(New FixtureProgressSink(), Cancel)
    End Function

    Public Sub SetTitleDetail(text As String) Implements IPageSession.SetTitleDetail
        TitleDetail = text
    End Sub

    Public Sub SetStatus(text As String, Optional tone As Tone = Tone.Neutral) Implements IPageSession.SetStatus
        LastStatusText = text
        LastStatusTone = tone
    End Sub

    Private NotInheritable Class FixtureProgressSink
        Implements IProgressSink

        Public Sub Stage(index As Integer) Implements IProgressSink.Stage
        End Sub

        Public Sub Report(fraction As Double?, detail As String) Implements IProgressSink.Report
        End Sub

        Public Sub Committed() Implements IProgressSink.Committed
        End Sub
    End Class
End Class
