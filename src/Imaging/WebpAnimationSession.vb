#If Not NETFRAMEWORK Then
Option Strict On

Imports System
Imports System.Collections.Generic
Imports System.Diagnostics
Imports System.Drawing
Imports System.IO
Imports System.Threading

''' <summary>Result of a single pacing tick on <see cref="WebpAnimationSession"/>.</summary>
Friend NotInheritable Class WebpAdvanceResult

    Friend ReadOnly FrameChanged As Boolean
    Friend ReadOnly Frame As WebpCompositedFrame
    Friend ReadOnly SkippedFrames As Long
    Friend ReadOnly NextDelayMs As Integer
    Friend ReadOnly IsCompleted As Boolean
    Friend ReadOnly IsWaiting As Boolean
    Friend ReadOnly IsStopped As Boolean

    Friend Sub New(frameChanged As Boolean, frame As WebpCompositedFrame, skippedFrames As Long,
                   nextDelayMs As Integer, isCompleted As Boolean, isWaiting As Boolean, isStopped As Boolean)
        Me.FrameChanged = frameChanged
        Me.Frame = frame
        Me.SkippedFrames = skippedFrames
        Me.NextDelayMs = nextDelayMs
        Me.IsCompleted = isCompleted
        Me.IsWaiting = isWaiting
        Me.IsStopped = isStopped
    End Sub

End Class

''' <summary>
''' Bounded-memory streaming prefetch and pacing session for animated WEBP files.
''' Runs a dedicated background worker (never the thread pool) that extracts and composites
''' frames ahead into a strictly capped queue, reads compressed WEBP bytes without leaving
''' file locks on disk, skips frames on lag using a monotonic clock to preserve real-time
''' speed, enforces finite and infinite <c>ANIM</c> loop counts, and cancels/disposes immediately
''' with zero lingering worker threads or leaked <see cref="Bitmap"/> instances.
''' </summary>
Friend NotInheritable Class WebpAnimationSession
    Implements IDisposable

    Friend Const Default_Buffer_Budget_Bytes As Long = 64L * 1024L * 1024L
    Friend Const Min_Queue_Slots As Integer = 2
    Friend Const Max_Queue_Slots As Integer = 16
    Friend Const Default_Max_In_Memory_Source_Bytes As Long = 128L * 1024L * 1024L
    Friend Const Default_Waiting_Poll_Ms As Integer = 10

    Private NotInheritable Class QueuedWebpFrame
        Friend ReadOnly Frame As WebpCompositedFrame
        Friend ReadOnly LoopNumber As Long
        Friend ReadOnly IsTerminal As Boolean
        Friend ReadOnly LogicalStartMs As Long
        Friend ReadOnly LogicalEndMs As Long

        Friend Sub New(frame As WebpCompositedFrame, loopNumber As Long, isTerminal As Boolean,
                       logicalStartMs As Long, logicalEndMs As Long)
            Me.Frame = frame
            Me.LoopNumber = loopNumber
            Me.IsTerminal = isTerminal
            Me.LogicalStartMs = logicalStartMs
            Me.LogicalEndMs = logicalEndMs
        End Sub
    End Class

    Private Shared _liveWorkerCount As Integer

    Private ReadOnly _gate As New Object()
    Private ReadOnly _index As WebpAnimationIndex
    Private ReadOnly _sourceBytes As Byte()
    Private ReadOnly _frameBytesProvider As Func(Of Integer, Byte())
    Private ReadOnly _bufferBudgetBytes As Long
    Private ReadOnly _queueCapacity As Integer
    Private ReadOnly _clockMs As Func(Of Long)
    Private ReadOnly _frameDecoder As Func(Of Byte(), WebpDecodedFramePixels)
    Private ReadOnly _frameDurations As Integer()
    Private ReadOnly _loopDurationMs As Long
    Private ReadOnly _queue As New Queue(Of QueuedWebpFrame)()
    Private ReadOnly _retiredFrames As New List(Of WebpCompositedFrame)()

    Private _worker As Thread
    Private _workerAlive As Integer
    Private _allocatedBitmapCount As Integer
    Private _disposedBitmapCount As Integer

    Private _currentFrame As WebpCompositedFrame
    Private _started As Boolean
    Private _cancelled As Boolean
    Private _disposed As Boolean
    Private _workerFinished As Boolean
    Private _hasStartedPlayback As Boolean
    Private _playbackOriginMs As Long
    Private _latestObservedElapsedMs As Long
    Private _currentLogicalEndMs As Long
    Private _currentLoopNumber As Long
    Private _completedLoops As Long
    Private _skippedFrameCount As Long
    Private _isCompleted As Boolean

    Friend Shared ReadOnly Property LiveWorkerCount As Integer
        Get
            Return Volatile.Read(_liveWorkerCount)
        End Get
    End Property

    Friend ReadOnly Property Index As WebpAnimationIndex
        Get
            Return _index
        End Get
    End Property

    Friend ReadOnly Property CanvasWidth As Integer
        Get
            Return _index.CanvasWidth
        End Get
    End Property

    Friend ReadOnly Property CanvasHeight As Integer
        Get
            Return _index.CanvasHeight
        End Get
    End Property

    Friend ReadOnly Property FrameCount As Integer
        Get
            Return _index.FrameCount
        End Get
    End Property

    Friend ReadOnly Property TotalDurationMs As Long
        Get
            Return _index.TotalDurationMs
        End Get
    End Property

    Friend ReadOnly Property LoopDurationMs As Long
        Get
            Return _loopDurationMs
        End Get
    End Property

    Friend ReadOnly Property HasAlpha As Boolean
        Get
            Return _index.HasAlpha
        End Get
    End Property

    Friend ReadOnly Property LoopCount As UShort
        Get
            Return _index.LoopCount
        End Get
    End Property

    Friend ReadOnly Property QueueCapacity As Integer
        Get
            Return _queueCapacity
        End Get
    End Property

    Friend ReadOnly Property BufferBudgetBytes As Long
        Get
            Return _bufferBudgetBytes
        End Get
    End Property

    Friend ReadOnly Property BufferedFrameCount As Integer
        Get
            SyncLock _gate
                Return _queue.Count
            End SyncLock
        End Get
    End Property

    Friend ReadOnly Property CurrentFrame As WebpCompositedFrame
        Get
            SyncLock _gate
                Return _currentFrame
            End SyncLock
        End Get
    End Property

    Friend ReadOnly Property CurrentBitmap As Bitmap
        Get
            SyncLock _gate
                Return If(_currentFrame IsNot Nothing, _currentFrame.Bitmap, Nothing)
            End SyncLock
        End Get
    End Property

    Friend ReadOnly Property CurrentFrameIndex As Integer
        Get
            SyncLock _gate
                Return If(_currentFrame IsNot Nothing, _currentFrame.FrameIndex, -1)
            End SyncLock
        End Get
    End Property

    Friend ReadOnly Property CompletedLoops As Long
        Get
            SyncLock _gate
                Return _completedLoops
            End SyncLock
        End Get
    End Property

    Friend ReadOnly Property SkippedFrameCount As Long
        Get
            SyncLock _gate
                Return _skippedFrameCount
            End SyncLock
        End Get
    End Property

    Friend ReadOnly Property IsCompleted As Boolean
        Get
            SyncLock _gate
                Return _isCompleted
            End SyncLock
        End Get
    End Property

    Friend ReadOnly Property IsCancelled As Boolean
        Get
            SyncLock _gate
                Return _cancelled
            End SyncLock
        End Get
    End Property

    Friend ReadOnly Property IsDisposed As Boolean
        Get
            SyncLock _gate
                Return _disposed
            End SyncLock
        End Get
    End Property

    Friend ReadOnly Property IsWorkerAlive As Boolean
        Get
            Return Volatile.Read(_workerAlive) <> 0
        End Get
    End Property

    Friend ReadOnly Property AllocatedBitmapCount As Integer
        Get
            Return Volatile.Read(_allocatedBitmapCount)
        End Get
    End Property

    Friend ReadOnly Property DisposedBitmapCount As Integer
        Get
            Return Volatile.Read(_disposedBitmapCount)
        End Get
    End Property

    Friend ReadOnly Property LiveBitmapCount As Integer
        Get
            Return AllocatedBitmapCount - DisposedBitmapCount
        End Get
    End Property

    ''' <summary>Returns a monotonic millisecond timestamp derived from <see cref="Stopwatch"/> without Int64 overflow.</summary>
    Friend Shared Function DefaultMonotonicClockMs() As Long
        Dim ticks As Long = Stopwatch.GetTimestamp()
        Dim freq As Long = Stopwatch.Frequency
        If freq <= 0L Then Return 0L
        Return (ticks \ freq) * 1000L + ((ticks Mod freq) * 1000L) \ freq
    End Function

    ''' <summary>Computes the bounded frame queue capacity from canvas RGBA byte size and buffer ceiling.</summary>
    Friend Shared Function ComputeQueueCapacity(canvasWidth As Integer, canvasHeight As Integer,
                                                Optional bufferBudgetBytes As Long = Default_Buffer_Budget_Bytes,
                                                Optional maxSlots As Integer = Max_Queue_Slots) As Integer
        Dim upperSlots As Integer = Math.Max(Min_Queue_Slots, maxSlots)
        If canvasWidth <= 0 OrElse canvasHeight <= 0 Then Return Min_Queue_Slots
        If CLng(canvasWidth) > (Long.MaxValue \ 4L) \ CLng(canvasHeight) Then Return Min_Queue_Slots

        Dim frameBytes As Long = CLng(canvasWidth) * CLng(canvasHeight) * 4L
        If frameBytes <= 0L Then Return Min_Queue_Slots

        Dim effectiveBudget As Long = Math.Max(1L, bufferBudgetBytes)
        Dim computed As Long = effectiveBudget \ frameBytes
        If computed <= CLng(Min_Queue_Slots) Then Return Min_Queue_Slots
        If computed >= CLng(upperSlots) Then Return upperSlots
        Return CInt(computed)
    End Function

    ''' <summary>True when a frame completely overwrites the canvas and can be jumped to without decoding prior frames.</summary>
    Friend Shared Function IsKeyframe(index As WebpAnimationIndex, frameIndex As Integer) As Boolean
        If index Is Nothing OrElse frameIndex < 0 OrElse frameIndex >= index.FrameCount Then Return False
        If frameIndex = 0 Then Return True
        Dim entry As WebpFrameEntry = index.Frames(frameIndex)
        Return entry.X = 0 AndAlso entry.Y = 0 AndAlso
               entry.Width >= index.CanvasWidth AndAlso entry.Height >= index.CanvasHeight AndAlso
               entry.BlendMode = WebpFrameBlendMode.Overwrite
    End Function

    ''' <summary>
    ''' Opens an animated WEBP file without retaining an open OS file handle during playback.
    ''' Files up to <paramref name="maxInMemorySourceBytes"/> are read into memory immediately;
    ''' larger files use short-lived per-frame reads opened with delete-sharing.
    ''' </summary>
    Friend Shared Function TryOpenFile(filePath As String,
                                       Optional bufferBudgetBytes As Long = Default_Buffer_Budget_Bytes,
                                       Optional clockMs As Func(Of Long) = Nothing,
                                       Optional frameDecoder As Func(Of Byte(), WebpDecodedFramePixels) = Nothing,
                                       Optional maxInMemorySourceBytes As Long = Default_Max_In_Memory_Source_Bytes) As WebpAnimationSession
        If String.IsNullOrWhiteSpace(filePath) Then Return Nothing
        Try
            If Not File.Exists(filePath) Then Return Nothing
            Using fs As New FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite Or FileShare.Delete)
                Dim index As WebpAnimationIndex = WebpAnimationIndex.Read(fs)
                If index Is Nothing OrElse Not index.IsAnimated Then Return Nothing

                Dim fileLength As Long = fs.Length
                Dim memoryCap As Long = Math.Max(0L, maxInMemorySourceBytes)
                If fileLength <= memoryCap AndAlso fileLength <= Integer.MaxValue Then
                    Dim buffer(CInt(fileLength) - 1) As Byte
                    fs.Position = 0L
                    If Not ReadStreamFully(fs, buffer, buffer.Length) Then Return Nothing
                    Return New WebpAnimationSession(index, buffer, bufferBudgetBytes, clockMs, frameDecoder)
                End If

                Dim capturedPath As String = filePath
                Return New WebpAnimationSession(
                    index,
                    Function(frameIndex As Integer) As Byte()
                        Return ReadFrameBytesShortLived(capturedPath, index, frameIndex)
                    End Function,
                    bufferBudgetBytes,
                    clockMs,
                    frameDecoder)
            End Using
        Catch ex As IOException
            Return Nothing
        Catch ex As UnauthorizedAccessException
            Return Nothing
        Catch ex As ArgumentException
            Return Nothing
        End Try
    End Function

    ''' <summary>Opens an animated WEBP from an in-memory byte array, or returns Nothing if invalid or not animated.</summary>
    Friend Shared Function TryOpenBytes(webpBytes As Byte(),
                                        Optional bufferBudgetBytes As Long = Default_Buffer_Budget_Bytes,
                                        Optional clockMs As Func(Of Long) = Nothing,
                                        Optional frameDecoder As Func(Of Byte(), WebpDecodedFramePixels) = Nothing) As WebpAnimationSession
        If webpBytes Is Nothing OrElse webpBytes.Length = 0 Then Return Nothing
        Using ms As New MemoryStream(webpBytes, writable:=False)
            Dim index As WebpAnimationIndex = WebpAnimationIndex.Read(ms)
            If index Is Nothing OrElse Not index.IsAnimated Then Return Nothing
            Return New WebpAnimationSession(index, webpBytes, bufferBudgetBytes, clockMs, frameDecoder)
        End Using
    End Function

    Friend Sub New(index As WebpAnimationIndex, webpBytes As Byte(),
                   Optional bufferBudgetBytes As Long = Default_Buffer_Budget_Bytes,
                   Optional clockMs As Func(Of Long) = Nothing,
                   Optional frameDecoder As Func(Of Byte(), WebpDecodedFramePixels) = Nothing)
        Me.New(index, webpBytes, Nothing, bufferBudgetBytes, clockMs, frameDecoder)
        If webpBytes Is Nothing Then Throw New ArgumentNullException(NameOf(webpBytes))
    End Sub

    Friend Sub New(index As WebpAnimationIndex, frameBytesProvider As Func(Of Integer, Byte()),
                   Optional bufferBudgetBytes As Long = Default_Buffer_Budget_Bytes,
                   Optional clockMs As Func(Of Long) = Nothing,
                   Optional frameDecoder As Func(Of Byte(), WebpDecodedFramePixels) = Nothing)
        Me.New(index, Nothing, frameBytesProvider, bufferBudgetBytes, clockMs, frameDecoder)
        If frameBytesProvider Is Nothing Then Throw New ArgumentNullException(NameOf(frameBytesProvider))
    End Sub

    Private Sub New(index As WebpAnimationIndex, sourceBytes As Byte(), frameBytesProvider As Func(Of Integer, Byte()),
                    bufferBudgetBytes As Long, clockMs As Func(Of Long),
                    frameDecoder As Func(Of Byte(), WebpDecodedFramePixels))
        If index Is Nothing Then Throw New ArgumentNullException(NameOf(index))
        If index.FrameCount <= 0 Then Throw New ArgumentException("Animation index must contain at least one frame.", NameOf(index))

        _index = index
        _sourceBytes = sourceBytes
        _frameBytesProvider = frameBytesProvider
        _bufferBudgetBytes = Math.Max(1L, bufferBudgetBytes)
        _queueCapacity = ComputeQueueCapacity(index.CanvasWidth, index.CanvasHeight, _bufferBudgetBytes)
        _clockMs = If(clockMs, AddressOf DefaultMonotonicClockMs)
        _frameDecoder = frameDecoder

        Dim durations(index.FrameCount - 1) As Integer
        Dim total As Long = 0L
        For i As Integer = 0 To index.FrameCount - 1
            Dim normalized As Integer = WebpAnimationCompositor.NormalizeFrameDelayMs(index.Frames(i).DurationMs)
            durations(i) = normalized
            total = AddSaturating(total, CLng(normalized))
        Next
        _frameDurations = durations
        _loopDurationMs = total
    End Sub

    ''' <summary>Starts the dedicated background prefetch worker once. No-op if already started, cancelled, or disposed.</summary>
    Friend Sub Start()
        Dim workerToStart As Thread = Nothing
        SyncLock _gate
            If _started OrElse _cancelled OrElse _disposed Then Return
            _started = True
            workerToStart = New Thread(AddressOf WorkerLoop) With {
                .IsBackground = True,
                .Name = "FMS webp stream"
            }
            _worker = workerToStart
        End SyncLock

        Volatile.Write(_workerAlive, 1)
        Interlocked.Increment(_liveWorkerCount)
        Try
            workerToStart.Start()
        Catch
            Volatile.Write(_workerAlive, 0)
            Interlocked.Decrement(_liveWorkerCount)
            SyncLock _gate
                _worker = Nothing
                _workerFinished = True
                Monitor.PulseAll(_gate)
            End SyncLock
            Throw
        End Try
    End Sub

    ''' <summary>Advances playback state using the configured monotonic clock.</summary>
    Friend Function TryAdvance() As WebpAdvanceResult
        Return TryAdvance(_clockMs())
    End Function

    ''' <summary>Advances playback state to <paramref name="nowMs"/>, skipping late frames and respecting loop count.</summary>
    Friend Function TryAdvance(nowMs As Long) As WebpAdvanceResult
        Dim toDispose As List(Of WebpCompositedFrame) = Nothing
        Dim result As WebpAdvanceResult = Nothing

        SyncLock _gate
            If _cancelled OrElse _disposed Then
                Return New WebpAdvanceResult(False, Nothing, 0L, 0, _isCompleted, False, True)
            End If

            If _isCompleted Then
                Return New WebpAdvanceResult(False, _currentFrame, 0L, 0, True, False, False)
            End If

            If Not _hasStartedPlayback Then
                If _queue.Count = 0 Then
                    If _workerFinished Then
                        _isCompleted = True
                        Return New WebpAdvanceResult(False, _currentFrame, 0L, 0, True, False, False)
                    End If
                    Return New WebpAdvanceResult(False, _currentFrame, 0L, Default_Waiting_Poll_Ms, False, True, False)
                End If

                Dim first As QueuedWebpFrame = _queue.Dequeue()
                _hasStartedPlayback = True
                _playbackOriginMs = nowMs
                _latestObservedElapsedMs = 0L
                _currentFrame = first.Frame
                _currentLoopNumber = first.LoopNumber
                _currentLogicalEndMs = first.LogicalEndMs
                Monitor.PulseAll(_gate)

                If first.IsTerminal Then
                    _isCompleted = True
                    _completedLoops = first.LoopNumber + 1L
                    result = New WebpAdvanceResult(True, first.Frame, 0L, 0, True, False, False)
                Else
                    _completedLoops = first.LoopNumber
                    result = New WebpAdvanceResult(True, first.Frame, 0L, Math.Max(1, first.Frame.DurationMs), False, False, False)
                End If
                Return result
            End If

            Dim elapsedMs As Long = Math.Max(_latestObservedElapsedMs, Math.Max(0L, nowMs - _playbackOriginMs))
            _latestObservedElapsedMs = elapsedMs

            If elapsedMs < _currentLogicalEndMs Then
                Dim waitMs As Integer = CInt(Math.Min(CLng(Integer.MaxValue), _currentLogicalEndMs - elapsedMs))
                Return New WebpAdvanceResult(False, _currentFrame, 0L, Math.Max(1, waitMs), False, False, False)
            End If

            If _queue.Count = 0 Then
                If _workerFinished Then
                    _isCompleted = True
                    Return New WebpAdvanceResult(False, _currentFrame, 0L, 0, True, False, False)
                End If
                Return New WebpAdvanceResult(False, _currentFrame, 0L, Default_Waiting_Poll_Ms, False, True, False)
            End If

            Dim chosen As QueuedWebpFrame = Nothing
            Dim skippedNow As Long = 0L
            Do While _queue.Count > 0
                Dim candidate As QueuedWebpFrame = _queue.Dequeue()
                If candidate.IsTerminal Then
                    chosen = candidate
                    Exit Do
                End If
                If candidate.LogicalEndMs <= elapsedMs AndAlso _queue.Count > 0 Then
                    If toDispose Is Nothing Then toDispose = New List(Of WebpCompositedFrame)()
                    toDispose.Add(candidate.Frame)
                    skippedNow += 1L
                    _skippedFrameCount += 1L
                Else
                    chosen = candidate
                    Exit Do
                End If
            Loop

            Monitor.PulseAll(_gate)

            If _retiredFrames.Count > 0 Then
                If toDispose Is Nothing Then toDispose = New List(Of WebpCompositedFrame)()
                toDispose.AddRange(_retiredFrames)
                _retiredFrames.Clear()
            End If

            If _currentFrame IsNot Nothing Then
                _retiredFrames.Add(_currentFrame)
            End If

            _currentFrame = chosen.Frame
            _currentLoopNumber = chosen.LoopNumber
            _currentLogicalEndMs = chosen.LogicalEndMs

            Dim nextDelay As Integer = 0
            If chosen.IsTerminal Then
                _isCompleted = True
                _completedLoops = chosen.LoopNumber + 1L
                nextDelay = 0
            Else
                _completedLoops = chosen.LoopNumber
                If chosen.LogicalEndMs > elapsedMs Then
                    nextDelay = CInt(Math.Min(CLng(Integer.MaxValue), chosen.LogicalEndMs - elapsedMs))
                Else
                    nextDelay = 1
                End If
            End If

            result = New WebpAdvanceResult(True, chosen.Frame, skippedNow, nextDelay, _isCompleted, False, False)
        End SyncLock

        DisposeFrames(toDispose)
        Return result
    End Function

    ''' <summary>Disposes previously swapped-out frames once the caller has finished presenting the current frame.</summary>
    Friend Sub ReleaseRetired()
        Dim toDispose As List(Of WebpCompositedFrame) = Nothing
        SyncLock _gate
            If _retiredFrames.Count > 0 Then
                toDispose = New List(Of WebpCompositedFrame)(_retiredFrames)
                _retiredFrames.Clear()
            End If
        End SyncLock
        DisposeFrames(toDispose)
    End Sub

    ''' <summary>Stops the worker promptly and disposes all queued and retired frames.</summary>
    Friend Sub Cancel()
        Dim toDispose As List(Of WebpCompositedFrame) = Nothing
        SyncLock _gate
            _cancelled = True
            If _queue.Count > 0 OrElse _retiredFrames.Count > 0 Then
                toDispose = New List(Of WebpCompositedFrame)(_queue.Count + _retiredFrames.Count)
                Do While _queue.Count > 0
                    toDispose.Add(_queue.Dequeue().Frame)
                Loop
                toDispose.AddRange(_retiredFrames)
                _retiredFrames.Clear()
            End If
            Monitor.PulseAll(_gate)
        End SyncLock
        DisposeFrames(toDispose)
    End Sub

    ''' <summary>Cancels prefetching and disposes all queued, retired, and current frames.</summary>
    Public Sub Dispose() Implements IDisposable.Dispose
        Cancel()
        Dim toDispose As List(Of WebpCompositedFrame) = Nothing
        Dim currentToDispose As WebpCompositedFrame = Nothing
        SyncLock _gate
            _disposed = True
            If _currentFrame IsNot Nothing Then
                currentToDispose = _currentFrame
                _currentFrame = Nothing
            End If
            If _queue.Count > 0 OrElse _retiredFrames.Count > 0 Then
                toDispose = New List(Of WebpCompositedFrame)(_queue.Count + _retiredFrames.Count)
                Do While _queue.Count > 0
                    toDispose.Add(_queue.Dequeue().Frame)
                Loop
                toDispose.AddRange(_retiredFrames)
                _retiredFrames.Clear()
            End If
            Monitor.PulseAll(_gate)
        End SyncLock
        DisposeFrame(currentToDispose)
        DisposeFrames(toDispose)
    End Sub

    ''' <summary>Waits up to <paramref name="timeoutMs"/> milliseconds for the background worker thread to exit.</summary>
    Friend Function WaitForWorkerExit(Optional timeoutMs As Integer = 5000) As Boolean
        Dim threadToJoin As Thread = Nothing
        SyncLock _gate
            threadToJoin = _worker
        End SyncLock
        If threadToJoin Is Nothing OrElse Object.ReferenceEquals(Thread.CurrentThread, threadToJoin) Then
            Return True
        End If
        Return threadToJoin.Join(timeoutMs)
    End Function

    Private Sub WorkerLoop()
        Dim sourceStream As MemoryStream = Nothing
        Try
            If _sourceBytes IsNot Nothing Then
                sourceStream = New MemoryStream(_sourceBytes, writable:=False)
            End If
            Dim compositor As New WebpAnimationCompositor(_index, _frameDecoder)
            Dim nextFrameIndex As Integer = 0
            Dim nextLoopNumber As Long = 0L
            Dim nextLogicalStartMs As Long = 0L

            Do
                Dim started As Boolean = False
                Dim originMs As Long = 0L
                Dim observedElapsed As Long = 0L

                SyncLock _gate
                    Do While Not _cancelled AndAlso _queue.Count >= _queueCapacity
                        Monitor.Wait(_gate)
                    Loop
                    If _cancelled Then Exit Do
                    started = _hasStartedPlayback
                    originMs = _playbackOriginMs
                    observedElapsed = _latestObservedElapsedMs
                End SyncLock

                If started Then
                    Dim currentElapsed As Long = Math.Max(observedElapsed, Math.Max(0L, _clockMs() - originMs))
                    If AddSaturating(nextLogicalStartMs, CLng(_frameDurations(nextFrameIndex))) <= currentElapsed Then
                        Dim skippedHere As Long = 0L

                        If nextFrameIndex = 0 AndAlso _loopDurationMs > 0L Then
                            Dim behindMs As Long = currentElapsed - nextLogicalStartMs
                            If behindMs >= _loopDurationMs Then
                                Dim wholeLoops As Long = behindMs \ _loopDurationMs
                                If _index.LoopCount > 0US Then
                                    Dim maxLoopsAhead As Long = Math.Max(0L, CLng(_index.LoopCount) - 1L - nextLoopNumber)
                                    wholeLoops = Math.Min(wholeLoops, maxLoopsAhead)
                                End If
                                If wholeLoops > 0L Then
                                    nextLoopNumber += wholeLoops
                                    nextLogicalStartMs = AddSaturating(nextLogicalStartMs, MultiplySaturating(wholeLoops, _loopDurationMs))
                                    skippedHere = AddSaturating(skippedHere, MultiplySaturating(wholeLoops, CLng(_index.FrameCount)))
                                End If
                            End If
                        End If

                        Dim scanFrame As Integer = nextFrameIndex
                        Dim scanLoop As Long = nextLoopNumber
                        Dim scanStartMs As Long = nextLogicalStartMs
                        Dim stepsAhead As Long = 0L
                        Dim bestLoop As Long = nextLoopNumber
                        Dim bestFrame As Integer = nextFrameIndex
                        Dim bestStartMs As Long = nextLogicalStartMs
                        Dim bestSkipped As Long = 0L

                        For stepIdx As Integer = 1 To _index.FrameCount
                            If _index.LoopCount > 0US AndAlso scanLoop = CLng(_index.LoopCount) - 1L AndAlso scanFrame = _index.FrameCount - 1 Then
                                Exit For
                            End If
                            Dim scanEndMs As Long = AddSaturating(scanStartMs, CLng(_frameDurations(scanFrame)))
                            If scanEndMs > currentElapsed Then Exit For

                            If scanFrame + 1 < _index.FrameCount Then
                                scanFrame += 1
                            Else
                                scanFrame = 0
                                scanLoop += 1L
                            End If
                            scanStartMs = scanEndMs
                            stepsAhead += 1L

                            If IsKeyframe(_index, scanFrame) Then
                                bestLoop = scanLoop
                                bestFrame = scanFrame
                                bestStartMs = scanStartMs
                                bestSkipped = stepsAhead
                            End If
                        Next

                        If bestSkipped > 0L Then
                            nextLoopNumber = bestLoop
                            nextFrameIndex = bestFrame
                            nextLogicalStartMs = bestStartMs
                            skippedHere = AddSaturating(skippedHere, bestSkipped)
                        End If

                        If skippedHere > 0L Then
                            SyncLock _gate
                                _skippedFrameCount += skippedHere
                            End SyncLock
                        End If
                    End If
                End If

                Dim isTerminal As Boolean = (_index.FrameCount = 1) OrElse
                                            (_index.LoopCount > 0US AndAlso nextLoopNumber = CLng(_index.LoopCount) - 1L AndAlso nextFrameIndex = _index.FrameCount - 1)

                Dim frameBytes As Byte() = Nothing
                If sourceStream IsNot Nothing Then
                    frameBytes = _index.ExtractFrameBytes(sourceStream, nextFrameIndex)
                ElseIf _frameBytesProvider IsNot Nothing Then
                    Try
                        frameBytes = _frameBytesProvider(nextFrameIndex)
                    Catch
                        frameBytes = Nothing
                    End Try
                End If

                Dim composited As WebpCompositedFrame = compositor.CompositeEncodedFrame(
                    nextFrameIndex,
                    _index.Frames(nextFrameIndex),
                    frameBytes)
                If composited IsNot Nothing Then
                    Interlocked.Increment(_allocatedBitmapCount)
                End If

                Dim frameEndMs As Long = AddSaturating(nextLogicalStartMs, CLng(_frameDurations(nextFrameIndex)))
                Dim dropNow As Boolean = False
                Dim stopLoop As Boolean = False

                SyncLock _gate
                    If _cancelled Then
                        dropNow = True
                        stopLoop = True
                    Else
                        Dim latestElapsed As Long = If(_hasStartedPlayback,
                                                       Math.Max(_latestObservedElapsedMs, Math.Max(0L, _clockMs() - _playbackOriginMs)),
                                                       0L)
                        If _hasStartedPlayback AndAlso Not isTerminal AndAlso frameEndMs <= latestElapsed AndAlso _queue.Count > 0 Then
                            dropNow = True
                            _skippedFrameCount += 1L
                        Else
                            _queue.Enqueue(New QueuedWebpFrame(composited, nextLoopNumber, isTerminal, nextLogicalStartMs, frameEndMs))
                            Monitor.PulseAll(_gate)
                        End If
                        If isTerminal Then
                            _workerFinished = True
                            stopLoop = True
                        End If
                    End If
                End SyncLock

                If dropNow Then
                    DisposeFrame(composited)
                End If
                If stopLoop Then
                    Exit Do
                End If

                If nextFrameIndex + 1 < _index.FrameCount Then
                    nextFrameIndex += 1
                Else
                    nextFrameIndex = 0
                    nextLoopNumber += 1L
                End If
                nextLogicalStartMs = frameEndMs
            Loop
        Catch
            SyncLock _gate
                _workerFinished = True
                Monitor.PulseAll(_gate)
            End SyncLock
        Finally
            If sourceStream IsNot Nothing Then
                sourceStream.Dispose()
            End If
            SyncLock _gate
                _workerFinished = True
                Monitor.PulseAll(_gate)
            End SyncLock
            Volatile.Write(_workerAlive, 0)
            Interlocked.Decrement(_liveWorkerCount)
        End Try
    End Sub

    Private Sub DisposeFrame(frame As WebpCompositedFrame)
        If frame Is Nothing Then Return
        Interlocked.Increment(_disposedBitmapCount)
        frame.Dispose()
    End Sub

    Private Sub DisposeFrames(frames As List(Of WebpCompositedFrame))
        If frames Is Nothing Then Return
        For Each frame As WebpCompositedFrame In frames
            DisposeFrame(frame)
        Next
    End Sub

    Private Shared Function ReadFrameBytesShortLived(filePath As String, index As WebpAnimationIndex, frameIndex As Integer) As Byte()
        Try
            Using fs As New FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite Or FileShare.Delete)
                Return index.ExtractFrameBytes(fs, frameIndex)
            End Using
        Catch ex As IOException
            Return Nothing
        Catch ex As UnauthorizedAccessException
            Return Nothing
        End Try
    End Function

    Private Shared Function ReadStreamFully(source As Stream, buffer As Byte(), count As Integer) As Boolean
        Dim total As Integer = 0
        Do While total < count
            Dim read As Integer = source.Read(buffer, total, count - total)
            If read <= 0 Then Return False
            total += read
        Loop
        Return True
    End Function

    Private Shared Function AddSaturating(a As Long, b As Long) As Long
        If b > 0L AndAlso a > Long.MaxValue - b Then Return Long.MaxValue
        If b < 0L AndAlso a < Long.MinValue - b Then Return Long.MinValue
        Return a + b
    End Function

    Private Shared Function MultiplySaturating(a As Long, b As Long) As Long
        If a <= 0L OrElse b <= 0L Then Return 0L
        If a > Long.MaxValue \ b Then Return Long.MaxValue
        Return a * b
    End Function

End Class
#End If
