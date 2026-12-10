Imports System.Threading
Imports System.Threading.Tasks
Imports Sza.UiKit.Model

Namespace Dialogs

    Friend Enum JobPhase
        Running = 0
        Cancelling = 1
        Done = 2
        Failed = 3
        Cancelled = 4
    End Enum

    ''' <summary>Runs one job and coalesces progress updates to at most every 50 ms on uiContext.</summary>
    Friend NotInheritable Class JobRunner
        Implements IProgressSink

        Private Const CoalesceMs As Long = 50L

        Private ReadOnly _run As Func(Of IProgressSink, CancellationToken, Task(Of JobResult))
        Private ReadOnly _uiContext As SynchronizationContext
        Private ReadOnly _gate As New Object()

        Private _cts As CancellationTokenSource
        Private _phase As JobPhase = JobPhase.Running
        Private _stageIndex As Integer = -1
        Private _fraction As Double?
        Private _detail As String = ""
        Private _result As JobResult
        Private _lastEmitTicks As Long = -1000L
        Private _dirty As Boolean
        Private _scheduled As Boolean
        Private _committed As Boolean

        Friend Event Changed As EventHandler

        Friend Sub New(run As Func(Of IProgressSink, CancellationToken, Task(Of JobResult)),
                       uiContext As SynchronizationContext)
            If run Is Nothing Then Throw New ArgumentNullException(NameOf(run))
            _run = run
            _uiContext = uiContext
        End Sub

        Friend ReadOnly Property Phase As JobPhase
            Get
                SyncLock _gate
                    Return _phase
                End SyncLock
            End Get
        End Property

        Friend ReadOnly Property StageIndex As Integer
            Get
                SyncLock _gate
                    Return _stageIndex
                End SyncLock
            End Get
        End Property

        Friend ReadOnly Property Fraction As Double?
            Get
                SyncLock _gate
                    Return _fraction
                End SyncLock
            End Get
        End Property

        Friend ReadOnly Property Detail As String
            Get
                SyncLock _gate
                    Return _detail
                End SyncLock
            End Get
        End Property

        Friend ReadOnly Property Result As JobResult
            Get
                SyncLock _gate
                    Return _result
                End SyncLock
            End Get
        End Property

        Friend ReadOnly Property IsCommitted As Boolean
            Get
                SyncLock _gate
                    Return _committed
                End SyncLock
            End Get
        End Property

        Friend Async Function StartAsync() As Task
            Dim token As CancellationToken
            SyncLock _gate
                If _cts IsNot Nothing Then
                    Try
                        _cts.Dispose()
                    Catch
                    End Try
                End If
                _cts = New CancellationTokenSource()
                token = _cts.Token
                _phase = JobPhase.Running
                _stageIndex = -1
                _fraction = Nothing
                _detail = ""
                _result = Nothing
                _committed = False
            End SyncLock
            EmitImmediate()

            Dim res As JobResult
            Try
                ' Task.Run keeps a synchronous job body off the UI thread; the overload unwraps the inner task.
                res = Await Task.Run(Function() _run.Invoke(Me, token)).ConfigureAwait(False)
                If res Is Nothing Then res = JobResult.Done("")
            Catch ex As OperationCanceledException
                ' The token check must stay in the handler body, never in a Catch..When filter:
                ' a Release build does not preserve the closure holding the token across the await,
                ' so the filter would fault and count every cancellation as a failure.
                If token.IsCancellationRequested Then
                    res = JobResult.Cancelled
                Else
                    System.Diagnostics.Trace.TraceError("JobRunner: {0}: {1}", ex.GetType().Name, ex.Message)
                    res = JobResult.Failed("")
                End If
            Catch ex As Exception
                System.Diagnostics.Trace.TraceError("JobRunner: {0}: {1}", ex.GetType().Name, ex.Message)
                res = JobResult.Failed("")
            End Try

            SyncLock _gate
                _result = res
                Select Case res.Kind
                    Case JobResultKind.Done : _phase = JobPhase.Done
                    Case JobResultKind.Failed : _phase = JobPhase.Failed
                    Case Else : _phase = JobPhase.Cancelled
                End Select
                _dirty = False
            End SyncLock
            EmitImmediate()
        End Function

        ''' <summary>Takes the failed phase of a result without running the job (layout probe and capture only).
        ''' False for any other result.</summary>
        Friend Function Pose(failure As JobResult) As Boolean
            If failure Is Nothing OrElse failure.Kind <> JobResultKind.Failed Then Return False
            SyncLock _gate
                _result = failure
                _phase = JobPhase.Failed
                _dirty = False
            End SyncLock
            RaiseEvent Changed(Me, EventArgs.Empty)
            Return True
        End Function

        Friend Sub Cancel()
            Dim ctsToCancel As CancellationTokenSource = Nothing
            Dim changedPhase As Boolean = False
            SyncLock _gate
                If _phase = JobPhase.Running AndAlso Not _committed Then
                    _phase = JobPhase.Cancelling
                    ctsToCancel = _cts
                    changedPhase = True
                End If
            End SyncLock
            If changedPhase Then
                EmitImmediate()
            End If
            If ctsToCancel IsNot Nothing Then
                Try
                    ctsToCancel.Cancel()
                Catch
                End Try
            End If
        End Sub

        Public Sub Stage(index As Integer) Implements IProgressSink.Stage
            SyncLock _gate
                _stageIndex = index
                _dirty = True
            End SyncLock
            ScheduleCoalesced()
        End Sub

        Public Sub Report(fraction As Double?, detail As String) Implements IProgressSink.Report
            Dim clamped As Double? = Nothing
            If fraction.HasValue Then
                clamped = Math.Max(0.0, Math.Min(1.0, fraction.Value))
            End If
            SyncLock _gate
                _fraction = If(_committed, CType(Nothing, Double?), clamped)
                _detail = If(detail, "")
                _dirty = True
            End SyncLock
            ScheduleCoalesced()
        End Sub

        Public Sub Committed() Implements IProgressSink.Committed
            Dim changedNow As Boolean = False
            SyncLock _gate
                If Not _committed Then
                    _committed = True
                    _fraction = Nothing
                    _dirty = False
                    changedNow = True
                End If
            End SyncLock
            If changedNow Then EmitImmediate()
        End Sub

        Private Sub ScheduleCoalesced()
            Dim dispatchNow As Boolean = False
            Dim delayNeeded As Boolean = False

            SyncLock _gate
                If _scheduled Then Return
                Dim nowMs As Long = Environment.TickCount64
                If nowMs - _lastEmitTicks >= CoalesceMs Then
                    _scheduled = True
                    dispatchNow = True
                Else
                    _scheduled = True
                    delayNeeded = True
                End If
            End SyncLock

            If dispatchNow Then
                PostToUi(AddressOf FlushPending)
            ElseIf delayNeeded Then
                Dim unused = Task.Delay(CInt(CoalesceMs)).ContinueWith(
                    Sub(t) PostToUi(AddressOf FlushPending),
                    TaskScheduler.Default)
            End If
        End Sub

        Private Sub FlushPending()
            Dim shouldRaise As Boolean = False
            SyncLock _gate
                _scheduled = False
                If _dirty Then
                    _dirty = False
                    _lastEmitTicks = Environment.TickCount64
                    shouldRaise = True
                End If
            End SyncLock
            If shouldRaise Then
                RaiseEvent Changed(Me, EventArgs.Empty)
            End If
        End Sub

        Private Sub EmitImmediate()
            PostToUi(Sub()
                         SyncLock _gate
                             _lastEmitTicks = Environment.TickCount64
                         End SyncLock
                         RaiseEvent Changed(Me, EventArgs.Empty)
                     End Sub)
        End Sub

        Private Sub PostToUi(action As Action)
            If _uiContext Is Nothing OrElse Object.ReferenceEquals(SynchronizationContext.Current, _uiContext) Then
                action()
            Else
                _uiContext.Post(Sub(unused) action(), Nothing)
            End If
        End Sub

    End Class

End Namespace
