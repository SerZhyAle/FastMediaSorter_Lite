#If Not NETFRAMEWORK Then
Imports System.Threading
Imports System.Threading.Tasks
Imports Fms.UiKit.Model

Friend NotInheritable Class DownloadJob(Of T)
    Private ReadOnly work As Func(Of IProgress(Of DownloadReport), CancellationToken, Task(Of T))
    Private ReadOnly componentName As String
    Private ReadOnly canRetry As Boolean
    Private lastResult As DownloadRun(Of T)
    Private hasCommitted As Boolean

    Friend Sub New(work As Func(Of IProgress(Of DownloadReport), CancellationToken, Task(Of T)),
                   componentName As String, canRetry As Boolean)
        Me.work = work
        Me.componentName = componentName
        Me.canRetry = canRetry
    End Sub

    Friend ReadOnly Property Result As DownloadRun(Of T)
        Get
            Return lastResult
        End Get
    End Property

    Friend ReadOnly Property Committed As Boolean
        Get
            Return hasCommitted
        End Get
    End Property

    Friend Event CommittedChanged()

    Friend Async Function Run(sink As IProgressSink, ct As CancellationToken) As Task(Of JobResult)
        Dim current As New DownloadRun(Of T)
        lastResult = Nothing
        hasCommitted = False
        Dim reporter As New Progress(Of DownloadReport)(
            Sub(report)
                If report Is Nothing Then Return
                If report.Committed AndAlso Not hasCommitted Then
                    hasCommitted = True
                    sink.Committed()
                    RaiseEvent CommittedChanged()
                End If
                Dim fraction As Double? = Nothing
                If Not hasCommitted AndAlso report.BytesTotal > 0 Then
                    fraction = Math.Clamp(report.BytesDone / CDbl(report.BytesTotal), 0, 1)
                End If
                Dim detail As String = If(hasCommitted, DownloadProgressText.Installing, DownloadProgressText.Detail(report))
                sink.Report(fraction, detail)
            End Sub)
        Try
            current.Value = Await work(reporter, ct).ConfigureAwait(True)
        Catch ex As OperationCanceledException When ct.IsCancellationRequested
            current.Cancelled = True
        Catch ex As Exception
            current.Failure = ex
        End Try
        lastResult = current
        If current.Cancelled Then Return JobResult.Cancelled
        If current.Succeeded Then Return JobResult.Done(Nothing)
        Return JobResult.Failed(Localization.TF("Не удалось загрузить «{0}».", componentName) &
                                vbCrLf & FailureText.Describe(current.Failure), canRetry)
    End Function
End Class
#End If
