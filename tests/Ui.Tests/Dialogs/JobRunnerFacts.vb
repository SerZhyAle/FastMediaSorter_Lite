Option Strict On

Imports System.Threading
Imports System.Threading.Tasks
Imports Fms.UiKit.Dialogs
Imports Fms.UiKit.Model
Imports Xunit

<Trait("Kind", "UiKit")>
Public NotInheritable Class JobRunnerFacts

    <Fact>
    Public Async Function Coalesces_thousand_reports_and_delivers_last_value() As Task
        Dim changedCount As Integer = 0
        Dim lastDetail As String = ""
        Dim runner As New JobRunner(
            Function(sink, cancel)
                For i As Integer = 1 To 1000
                    sink.Report(i / 1000.0, $"item {i}")
                Next
                Return Task.FromResult(JobResult.Done("ok"))
            End Function, Nothing)

        AddHandler runner.Changed, Sub(s, e)
                                       Interlocked.Increment(changedCount)
                                       lastDetail = runner.Detail
                                   End Sub

        Await runner.StartAsync()
        Await Task.Delay(80)

        Assert.True(changedCount < 30, $"Expected < 30 coalesced Changed events, got {changedCount}")
        Assert.Equal("item 1000", lastDetail)
        Assert.Equal(JobPhase.Done, runner.Phase)
    End Function

    <Fact>
    Public Async Function Synchronous_job_body_runs_off_the_calling_thread() As Task
        Dim callerThread As Integer = Environment.CurrentManagedThreadId
        Dim bodyThread As Integer = callerThread
        Dim runner As New JobRunner(
            Function(sink, cancel)
                bodyThread = Environment.CurrentManagedThreadId
                Return Task.FromResult(JobResult.Done("ok"))
            End Function, Nothing)

        Await runner.StartAsync()

        Assert.NotEqual(callerThread, bodyThread)
        Assert.Equal(JobPhase.Done, runner.Phase)
    End Function

    <Fact>
    Public Async Function Cancel_enters_cancelling_until_run_returns_and_failed_allows_retry() As Task
        Dim gate As New TaskCompletionSource(Of Boolean)(TaskCreationOptions.RunContinuationsAsynchronously)
        Dim runner As New JobRunner(
            Async Function(sink, cancel)
                Await gate.Task
                cancel.ThrowIfCancellationRequested()
                Return JobResult.Done("never")
            End Function, Nothing)

        Dim t = runner.StartAsync()
        runner.Cancel()
        Assert.Equal(JobPhase.Cancelling, runner.Phase)

        gate.SetResult(True)
        Await t
        Assert.Equal(JobPhase.Cancelled, runner.Phase)

        Dim attempt As Integer = 0
        Dim flaky As New JobRunner(
            Function(sink, cancel)
                attempt += 1
                If attempt = 1 Then Throw New InvalidOperationException("boom")
                Return Task.FromResult(JobResult.Done("recovered"))
            End Function, Nothing)

        Await flaky.StartAsync()
        Assert.Equal(JobPhase.Failed, flaky.Phase)

        Await flaky.StartAsync()
        Assert.Equal(JobPhase.Done, flaky.Phase)
        Assert.Equal(2, attempt)
    End Function

End Class
