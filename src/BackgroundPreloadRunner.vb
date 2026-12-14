#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Collections.Generic
Imports System.Threading

''' <summary>Outcome of offering a decoded preload item to the UI thread.</summary>
Friend Enum BackgroundPreloadDeliveryOutcome
    Accepted
    BudgetFull
    Dropped
End Enum

''' <summary>Immutable snapshot of one preload pass submitted from the UI thread.</summary>
Friend NotInheritable Class BackgroundPreloadJob
    Public Property Generation As Integer
    Public Property ListGeneration As Integer
    Public Property ExifAutoRotate As Boolean
    Public Property TargetPaths As IReadOnlyList(Of String)
    Public Property ProtectedPaths As ISet(Of String)
End Class

''' <summary>
''' Single-thread, <see cref="ThreadPriority.BelowNormal"/> cooperative background preload worker
''' (FMSWIN-0791). Coalesces rapid navigation updates (latest job wins), pauses while foreground
''' decoding is active, stops early when memory pressure is high or the cache budget is full, and
''' shuts down cleanly without blocking or leaking items.
''' </summary>
Friend NotInheritable Class BackgroundPreloadRunner(Of TItem As Class)
    Implements IDisposable

    Private ReadOnly _decodeItem As Func(Of String, BackgroundPreloadJob, CancellationToken, TItem)
    Private ReadOnly _deliverItem As Func(Of BackgroundPreloadJob, String, TItem, CancellationToken, BackgroundPreloadDeliveryOutcome)
    Private ReadOnly _disposeItem As Action(Of TItem)
    Private ReadOnly _isAlreadyCached As Func(Of String, Boolean)
    Private ReadOnly _isForegroundBusy As Func(Of Boolean)
    Private ReadOnly _isMemoryPressureHigh As Func(Of Boolean)
    Private ReadOnly _paceDelayMs As Integer
    Private ReadOnly _foregroundYieldMs As Integer
    Private ReadOnly _logException As Action(Of String, Exception)

    Private ReadOnly _gate As New Object()
    Private ReadOnly _wake As New AutoResetEvent(False)

    Private _worker As Thread
    Private _pendingJob As BackgroundPreloadJob
    Private _activeCts As CancellationTokenSource
    Private _disposed As Boolean

    Friend Sub New(decodeItem As Func(Of String, BackgroundPreloadJob, CancellationToken, TItem),
                   deliverItem As Func(Of BackgroundPreloadJob, String, TItem, CancellationToken, BackgroundPreloadDeliveryOutcome),
                   disposeItem As Action(Of TItem),
                   Optional isAlreadyCached As Func(Of String, Boolean) = Nothing,
                   Optional isForegroundBusy As Func(Of Boolean) = Nothing,
                   Optional isMemoryPressureHigh As Func(Of Boolean) = Nothing,
                   Optional paceDelayMs As Integer = BackgroundPreloadPlan.PaceDelayMs,
                   Optional foregroundYieldMs As Integer = BackgroundPreloadPlan.ForegroundYieldSliceMs,
                   Optional logException As Action(Of String, Exception) = Nothing)
        If decodeItem Is Nothing Then Throw New ArgumentNullException(NameOf(decodeItem))
        If deliverItem Is Nothing Then Throw New ArgumentNullException(NameOf(deliverItem))
        If disposeItem Is Nothing Then Throw New ArgumentNullException(NameOf(disposeItem))
        _decodeItem = decodeItem
        _deliverItem = deliverItem
        _disposeItem = disposeItem
        _isAlreadyCached = isAlreadyCached
        _isForegroundBusy = isForegroundBusy
        _isMemoryPressureHigh = isMemoryPressureHigh
        _paceDelayMs = Math.Max(0, paceDelayMs)
        _foregroundYieldMs = Math.Max(1, foregroundYieldMs)
        _logException = logException
    End Sub

    ''' <summary>Queues <paramref name="job"/>, cancelling any older running or queued job.</summary>
    Friend Sub Submit(job As BackgroundPreloadJob)
        If job Is Nothing Then Return
        Dim previousCts As CancellationTokenSource = Nothing
        SyncLock _gate
            If _disposed Then Return
            previousCts = _activeCts
            _activeCts = New CancellationTokenSource()
            _pendingJob = job
            EnsureWorkerStartedLocked()
            _wake.Set()
        End SyncLock
        CancelQuietly(previousCts)
    End Sub

    ''' <summary>Cancels the running or queued preload job without shutting down the worker thread.</summary>
    Friend Sub CancelCurrent()
        Dim previousCts As CancellationTokenSource = Nothing
        SyncLock _gate
            If _disposed Then Return
            _pendingJob = Nothing
            previousCts = _activeCts
            _activeCts = Nothing
        End SyncLock
        CancelQuietly(previousCts)
    End Sub

    ''' <summary>
    ''' Cancels active work and waits up to <paramref name="timeoutMs"/> for the worker thread to exit.
    ''' Returns <c>True</c> when no thread was running or the thread exited before the timeout.
    ''' </summary>
    Friend Function Shutdown(Optional timeoutMs As Integer = 400) As Boolean
        Dim previousCts As CancellationTokenSource = Nothing
        Dim workerToJoin As Thread = Nothing
        SyncLock _gate
            If _disposed Then
                workerToJoin = _worker
                If workerToJoin Is Nothing OrElse Not workerToJoin.IsAlive Then Return True
            Else
                _disposed = True
                _pendingJob = Nothing
                previousCts = _activeCts
                _activeCts = Nothing
                workerToJoin = _worker
                _wake.Set()
            End If
        End SyncLock

        CancelQuietly(previousCts)

        Dim joined As Boolean = True
        If workerToJoin IsNot Nothing AndAlso workerToJoin.IsAlive AndAlso
           Not Object.ReferenceEquals(workerToJoin, Thread.CurrentThread) Then
            joined = workerToJoin.Join(Math.Max(0, timeoutMs))
        End If

        If joined Then
            SyncLock _gate
                _worker = Nothing
            End SyncLock
            Try
                _wake.Dispose()
            Catch
            End Try
        End If
        Return joined
    End Function

    Public Sub Dispose() Implements IDisposable.Dispose
        Shutdown(400)
    End Sub

    Private Sub EnsureWorkerStartedLocked()
        If _worker IsNot Nothing AndAlso _worker.IsAlive Then Return
        Dim t As New Thread(AddressOf WorkerLoop) With {
            .IsBackground = True,
            .Priority = ThreadPriority.BelowNormal,
            .Name = "FMS.BackgroundPreload"
        }
        _worker = t
        t.Start()
    End Sub

    Private Sub WorkerLoop()
        While True
            Dim job As BackgroundPreloadJob = Nothing
            Dim cts As CancellationTokenSource = Nothing

            SyncLock _gate
                If _disposed Then Return
                job = _pendingJob
                If job IsNot Nothing Then
                    _pendingJob = Nothing
                    cts = _activeCts
                End If
            End SyncLock

            If job Is Nothing OrElse cts Is Nothing Then
                Try
                    _wake.WaitOne()
                Catch ex As ObjectDisposedException
                    Return
                End Try
                Continue While
            End If

            Try
                ProcessJob(job, cts.Token)
            Catch ex As OperationCanceledException
                ' Expected when superseded or cancelled.
            Catch ex As Exception
                LogSafe("Background preload worker failed", ex)
            Finally
                SyncLock _gate
                    If Object.ReferenceEquals(_activeCts, cts) AndAlso _pendingJob Is Nothing Then
                        _activeCts = Nothing
                    End If
                End SyncLock
                Try
                    cts.Dispose()
                Catch
                End Try
            End Try
        End While
    End Sub

    Private Sub ProcessJob(job As BackgroundPreloadJob, ct As CancellationToken)
        Dim targets As IReadOnlyList(Of String) = job.TargetPaths
        If targets Is Nothing OrElse targets.Count = 0 Then Return

        For i As Integer = 0 To targets.Count - 1
            If ct.IsCancellationRequested Then Exit For
            If _isMemoryPressureHigh IsNot Nothing AndAlso _isMemoryPressureHigh() Then Exit For

            If Not WaitWhileForegroundBusy(ct) Then Exit For

            Dim targetPath As String = targets(i)
            If String.IsNullOrEmpty(targetPath) Then Continue For
            If _isAlreadyCached IsNot Nothing AndAlso _isAlreadyCached(targetPath) Then Continue For

            Dim item As TItem = Nothing
            Try
                item = _decodeItem(targetPath, job, ct)
            Catch ex As OperationCanceledException
                DisposeSafe(item)
                Exit For
            Catch ex As Exception
                DisposeSafe(item)
                LogSafe("Background preload decode failed: " & targetPath, ex)
                Continue For
            End Try

            If item Is Nothing Then Continue For

            If ct.IsCancellationRequested Then
                DisposeSafe(item)
                Exit For
            End If

            Dim outcome As BackgroundPreloadDeliveryOutcome = BackgroundPreloadDeliveryOutcome.Dropped
            Try
                outcome = _deliverItem(job, targetPath, item, ct)
            Catch ex As OperationCanceledException
                DisposeSafe(item)
                Exit For
            Catch ex As Exception
                DisposeSafe(item)
                LogSafe("Background preload delivery failed: " & targetPath, ex)
                Continue For
            End Try

            If outcome = BackgroundPreloadDeliveryOutcome.BudgetFull Then Exit For

            If i < targets.Count - 1 AndAlso _paceDelayMs > 0 Then
                If ct.WaitHandle.WaitOne(_paceDelayMs) Then Exit For
            End If
        Next
    End Sub

    Private Function WaitWhileForegroundBusy(ct As CancellationToken) As Boolean
        If _isForegroundBusy Is Nothing Then Return True
        While _isForegroundBusy()
            If ct.IsCancellationRequested Then Return False
            If ct.WaitHandle.WaitOne(_foregroundYieldMs) Then Return False
        End While
        Return Not ct.IsCancellationRequested
    End Function

    Private Sub DisposeSafe(item As TItem)
        If item Is Nothing Then Return
        Try
            _disposeItem(item)
        Catch
        End Try
    End Sub

    Private Sub LogSafe(message As String, ex As Exception)
        If _logException Is Nothing Then Return
        Try
            _logException(message, ex)
        Catch
        End Try
    End Sub

    Private Shared Sub CancelQuietly(cts As CancellationTokenSource)
        If cts Is Nothing Then Return
        Try
            cts.Cancel()
        Catch
        End Try
    End Sub

End Class
#End If
