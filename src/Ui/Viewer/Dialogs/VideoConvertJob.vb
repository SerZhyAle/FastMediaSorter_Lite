#If Not NETFRAMEWORK Then
Imports System.Threading
Imports System.Threading.Tasks
Imports Fms.UiKit.Model

Friend NotInheritable Class VideoConvertJob
    Private ReadOnly encode As Func(Of IProgress(Of Integer), CancellationToken, Task(Of AnimationToVideo.EncoderRun))
    Private lastOutcome As AnimationToVideo.EncoderRun

    Friend Sub New(determinate As Boolean, encode As Func(Of IProgress(Of Integer), CancellationToken, Task(Of AnimationToVideo.EncoderRun)))
        Me.Determinate = determinate
        Me.encode = encode
    End Sub

    Friend ReadOnly Property Determinate As Boolean

    Friend ReadOnly Property Outcome As AnimationToVideo.EncoderRun
        Get
            Return lastOutcome
        End Get
    End Property

    Friend Async Function Run(sink As IProgressSink, ct As CancellationToken) As Task(Of JobResult)
        lastOutcome = Nothing
        Dim reporter As New Progress(Of Integer)(
            Sub(percent)
                If Determinate Then
                    sink.Report(Math.Clamp(percent, 0, 100) / 100.0, VideoConvertText.Percent(percent))
                Else
                    sink.Report(Nothing, Nothing)
                End If
            End Sub)
        Try
            lastOutcome = Await encode(reporter, ct).ConfigureAwait(True)
        Catch ex As OperationCanceledException
            lastOutcome = New AnimationToVideo.EncoderRun With {.Cancelled = True}
        End Try
        Return If(lastOutcome.Cancelled, JobResult.Cancelled, JobResult.Done(Nothing))
    End Function
End Class
#End If
