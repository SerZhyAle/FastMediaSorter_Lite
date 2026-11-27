#If Not NETFRAMEWORK Then
Imports System.Threading
Imports System.Threading.Tasks
Imports fmsl
Imports Fms.UiKit.Model
Imports Xunit

<Trait("Kind", "UiKit")>
Public NotInheritable Class Stage22DeclarationFacts
    <Fact>
    Public Async Function Convert_job_cancel_is_its_own_outcome() As Task
        Dim job As New VideoConvertJob(False, Function(progress, token) Task.FromException(Of AnimationToVideo.EncoderRun)(New OperationCanceledException()))

        Assert.Same(JobResult.Cancelled, Await job.Run(New IgnoreProgress(), CancellationToken.None))
        Assert.True(job.Outcome.Cancelled)
    End Function

    <Fact>
    Public Async Function Percent_is_nothing_without_a_total() As Task
        Dim sink As New CaptureProgress()
        Dim job As New VideoConvertJob(False,
            Async Function(progress, token)
                progress.Report(42)
                Await sink.FirstReport.Task.WaitAsync(TimeSpan.FromSeconds(2), token)
                Return New AnimationToVideo.EncoderRun()
            End Function)

        Assert.Equal(JobResultKind.Done, (Await job.Run(sink, CancellationToken.None)).Kind)
        Assert.Null(sink.FirstReport.Task.Result)
        Assert.Null(sink.Detail)
    End Function

    <Fact>
    Public Async Function Download_job_maps_a_failure_to_a_retryable_result() As Task
        Dim failure As New IO.IOException("Download failed.")
        Dim job As New DownloadJob(Of String)(Function(progress, token) Task.FromException(Of String)(failure), "Component", True)

        Dim result As JobResult = Await job.Run(New IgnoreProgress(), CancellationToken.None)

        Assert.Equal(JobResultKind.Failed, result.Kind)
        Assert.True(result.CanRetry)
        Assert.Same(failure, job.Result.Failure)
    End Function

    Private NotInheritable Class IgnoreProgress
        Implements IProgressSink

        Public Sub Stage(index As Integer) Implements IProgressSink.Stage
        End Sub

        Public Sub Report(fraction As Double?, detail As String) Implements IProgressSink.Report
        End Sub
    End Class

    Private NotInheritable Class CaptureProgress
        Implements IProgressSink

        Friend ReadOnly FirstReport As New TaskCompletionSource(Of Double?)(TaskCreationOptions.RunContinuationsAsynchronously)
        Friend Property Detail As String

        Public Sub Stage(index As Integer) Implements IProgressSink.Stage
        End Sub

        Public Sub Report(fraction As Double?, detail As String) Implements IProgressSink.Report
            Me.Detail = detail
            FirstReport.TrySetResult(fraction)
        End Sub
    End Class
End Class
#End If
