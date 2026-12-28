#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Concurrent
Imports System.Collections.Generic
Imports System.Diagnostics
Imports System.Threading
Imports System.Threading.Tasks
Imports Xunit

''' <summary>
''' Unit tests for <see cref="VlcInitCoordinator(Of TEngine, TPlayer)"/>: proves cold native
''' engine/player construction never blocks the caller/UI thread, deduplicates concurrent callers,
''' respects <see cref="VlcNativeLease"/> shutdown ordering, disposes in reverse order on close or
''' error, and allows retries after failures.
''' </summary>
Public NotInheritable Class VlcInitCoordinatorTests

    Private NotInheritable Class FakeEngine
        Public ReadOnly Id As Integer
        Public Disposed As Boolean

        Public Sub New(id As Integer)
            Me.Id = id
        End Sub
    End Class

    Private NotInheritable Class FakePlayer
        Public ReadOnly Engine As FakeEngine
        Public Disposed As Boolean

        Public Sub New(engine As FakeEngine)
            Me.Engine = engine
        End Sub
    End Class

    Private NotInheritable Class CapturingSyncContext
        Inherits SynchronizationContext

        Public ReadOnly PostedCount As New StrongBox(Of Integer)(0)
        Private ReadOnly queue As New BlockingCollection(Of Tuple(Of SendOrPostCallback, Object))()

        Public Overrides Sub Post(d As SendOrPostCallback, state As Object)
            Interlocked.Increment(PostedCount.Value)
            queue.Add(Tuple.Create(d, state))
        End Sub

        Public Sub PumpUntil(condition As Func(Of Boolean), timeoutMs As Integer)
            Dim sw As Stopwatch = Stopwatch.StartNew()
            While Not condition() AndAlso sw.ElapsedMilliseconds < timeoutMs
                Dim item As Tuple(Of SendOrPostCallback, Object) = Nothing
                If queue.TryTake(item, 20) Then
                    Dim prev As SynchronizationContext = SynchronizationContext.Current
                    SynchronizationContext.SetSynchronizationContext(Me)
                    Try
                        item.Item1.Invoke(item.Item2)
                    Finally
                        SynchronizationContext.SetSynchronizationContext(prev)
                    End Try
                End If
            End While
        End Sub
    End Class

    Private NotInheritable Class StrongBox(Of T)
        Public Value As T
        Public Sub New(initial As T)
            Value = initial
        End Sub
    End Class

    <Fact>
    Public Sub Cold_init_runs_engine_and_player_creation_off_caller_thread_without_blocking()
        Dim lease As New VlcNativeLease()
        Dim coord As New VlcInitCoordinator(Of FakeEngine, FakePlayer)(lease)
        Dim callerThread As Integer = Environment.CurrentManagedThreadId
        Dim engineThread As Integer = -1
        Dim playerThread As Integer = -1
        Dim releaseFactory As New ManualResetEventSlim(False)
        Dim attached As Boolean = False

        Dim sw As Stopwatch = Stopwatch.StartNew()
        Dim initTask As Task(Of Boolean) = coord.EnsureInitializedAsync(
            isReady:=Function() attached,
            isClosing:=Function() False,
            prepareRuntimeAsync:=Function() Task.FromResult(True),
            tryTakePrewarmedAsync:=Function() Task.FromResult(Of FakeEngine)(Nothing),
            createEngine:=Function() As FakeEngine
                              engineThread = Environment.CurrentManagedThreadId
                              Assert.True(releaseFactory.Wait(600))
                              Return New FakeEngine(1)
                          End Function,
            createPlayer:=Function(engine As FakeEngine) As FakePlayer
                              playerThread = Environment.CurrentManagedThreadId
                              Return New FakePlayer(engine)
                          End Function,
            attachOnUi:=Sub(e As FakeEngine, p As FakePlayer) attached = True,
            disposePlayer:=Sub(p As FakePlayer) p.Disposed = True,
            disposeEngine:=Sub(e As FakeEngine) e.Disposed = True)
        sw.Stop()

        ' Caller returned immediately without waiting on the blocked native factory.
        Assert.False(initTask.IsCompleted)
        Assert.True(sw.ElapsedMilliseconds < 250, "Expected non-blocking return, took " & sw.ElapsedMilliseconds.ToString() & " ms")

        releaseFactory.Set()
        Assert.True(initTask.GetAwaiter().GetResult())
        Assert.True(attached)
        Assert.NotEqual(callerThread, engineThread)
        Assert.NotEqual(callerThread, playerThread)
        Assert.Equal(0, lease.ActiveCount)
    End Sub

    <Fact>
    Public Sub Concurrent_callers_share_single_in_flight_init_attempt()
        Dim lease As New VlcNativeLease()
        Dim coord As New VlcInitCoordinator(Of FakeEngine, FakePlayer)(lease)
        Dim releaseFactory As New ManualResetEventSlim(False)
        Dim engineCalls As Integer = 0
        Dim playerCalls As Integer = 0
        Dim attachCalls As Integer = 0
        Dim attached As Boolean = False

        Dim startCall As Func(Of Task(Of Boolean)) =
            Function() coord.EnsureInitializedAsync(
                isReady:=Function() attached,
                isClosing:=Function() False,
                prepareRuntimeAsync:=Function() Task.FromResult(True),
                tryTakePrewarmedAsync:=Function() Task.FromResult(Of FakeEngine)(Nothing),
                createEngine:=Function() As FakeEngine
                                  Interlocked.Increment(engineCalls)
                                  releaseFactory.Wait(5000)
                                  Return New FakeEngine(1)
                              End Function,
                createPlayer:=Function(engine As FakeEngine) As FakePlayer
                                  Interlocked.Increment(playerCalls)
                                  Return New FakePlayer(engine)
                              End Function,
                attachOnUi:=Sub(e As FakeEngine, p As FakePlayer)
                                Interlocked.Increment(attachCalls)
                                attached = True
                            End Sub,
                disposePlayer:=Sub(p As FakePlayer) p.Disposed = True,
                disposeEngine:=Sub(e As FakeEngine) e.Disposed = True)

        Dim first As Task(Of Boolean) = startCall()
        Dim second As Task(Of Boolean) = startCall()
        Assert.Same(first, second)

        releaseFactory.Set()
        Assert.True(first.GetAwaiter().GetResult())
        Assert.True(second.GetAwaiter().GetResult())
        Assert.Equal(1, engineCalls)
        Assert.Equal(1, playerCalls)
        Assert.Equal(1, attachCalls)
    End Sub

    <Fact>
    Public Sub Prewarmed_engine_is_reused_and_player_is_still_created_off_caller_thread()
        Dim lease As New VlcNativeLease()
        Dim coord As New VlcInitCoordinator(Of FakeEngine, FakePlayer)(lease)
        Dim prewarmed As New FakeEngine(42)
        Dim createEngineCalled As Boolean = False
        Dim callerThread As Integer = Environment.CurrentManagedThreadId
        Dim playerThread As Integer = -1
        Dim attachedEngine As FakeEngine = Nothing

        Dim result As Boolean = coord.EnsureInitializedAsync(
            isReady:=Function() attachedEngine IsNot Nothing,
            isClosing:=Function() False,
            prepareRuntimeAsync:=Function() Task.FromResult(True),
            tryTakePrewarmedAsync:=Function() Task.FromResult(prewarmed),
            createEngine:=Function() As FakeEngine
                              createEngineCalled = True
                              Return New FakeEngine(99)
                          End Function,
            createPlayer:=Function(engine As FakeEngine) As FakePlayer
                              playerThread = Environment.CurrentManagedThreadId
                              Return New FakePlayer(engine)
                          End Function,
            attachOnUi:=Sub(e As FakeEngine, p As FakePlayer) attachedEngine = e,
            disposePlayer:=Sub(p As FakePlayer) p.Disposed = True,
            disposeEngine:=Sub(e As FakeEngine) e.Disposed = True).GetAwaiter().GetResult()

        Assert.True(result)
        Assert.False(createEngineCalled)
        Assert.Same(prewarmed, attachedEngine)
        Assert.NotEqual(callerThread, playerThread)
        Assert.Equal(0, lease.ActiveCount)
    End Sub

    <Fact>
    Public Sub Closing_during_engine_creation_disposes_engine_and_skips_ui_attach()
        Dim lease As New VlcNativeLease()
        Dim coord As New VlcInitCoordinator(Of FakeEngine, FakePlayer)(lease)
        Dim enteredFactory As New ManualResetEventSlim(False)
        Dim allowFinish As New ManualResetEventSlim(False)
        Dim createdEngine As FakeEngine = Nothing
        Dim playerCreated As Boolean = False
        Dim attachCalled As Boolean = False

        Dim initTask As Task(Of Boolean) = coord.EnsureInitializedAsync(
            isReady:=Function() False,
            isClosing:=Function() lease.IsClosing,
            prepareRuntimeAsync:=Function() Task.FromResult(True),
            tryTakePrewarmedAsync:=Function() Task.FromResult(Of FakeEngine)(Nothing),
            createEngine:=Function() As FakeEngine
                              enteredFactory.Set()
                              Assert.True(allowFinish.Wait(5000))
                              createdEngine = New FakeEngine(7)
                              Return createdEngine
                          End Function,
            createPlayer:=Function(engine As FakeEngine) As FakePlayer
                              playerCreated = True
                              Return New FakePlayer(engine)
                          End Function,
            attachOnUi:=Sub(e As FakeEngine, p As FakePlayer) attachCalled = True,
            disposePlayer:=Sub(p As FakePlayer) p.Disposed = True,
            disposeEngine:=Sub(e As FakeEngine) e.Disposed = True)

        Assert.True(enteredFactory.Wait(5000))
        ' Start closing on another thread; CloseAndWaitForIdle marks lease closing immediately.
        Dim closeTask As Task(Of Boolean) = Task.Run(Function() lease.CloseAndWaitForIdle(5000))
        Dim spin As Stopwatch = Stopwatch.StartNew()
        While Not lease.IsClosing AndAlso spin.ElapsedMilliseconds < 2000
            Thread.Sleep(5)
        End While
        Assert.True(lease.IsClosing)

        allowFinish.Set()
        Assert.True(closeTask.GetAwaiter().GetResult())
        Assert.False(initTask.GetAwaiter().GetResult())
        Assert.NotNull(createdEngine)
        Assert.True(createdEngine.Disposed)
        Assert.False(playerCreated)
        Assert.False(attachCalled)
        Assert.Equal(0, lease.ActiveCount)
    End Sub

    <Fact>
    Public Sub Closing_during_player_creation_disposes_player_then_engine_and_skips_ui_attach()
        Dim lease As New VlcNativeLease()
        Dim coord As New VlcInitCoordinator(Of FakeEngine, FakePlayer)(lease)
        Dim enteredPlayer As New ManualResetEventSlim(False)
        Dim allowFinish As New ManualResetEventSlim(False)
        Dim disposeOrder As New List(Of String)()
        Dim attachCalled As Boolean = False

        Dim initTask As Task(Of Boolean) = coord.EnsureInitializedAsync(
            isReady:=Function() False,
            isClosing:=Function() lease.IsClosing,
            prepareRuntimeAsync:=Function() Task.FromResult(True),
            tryTakePrewarmedAsync:=Function() Task.FromResult(Of FakeEngine)(Nothing),
            createEngine:=Function() New FakeEngine(8),
            createPlayer:=Function(engine As FakeEngine) As FakePlayer
                              enteredPlayer.Set()
                              Assert.True(allowFinish.Wait(5000))
                              Return New FakePlayer(engine)
                          End Function,
            attachOnUi:=Sub(e As FakeEngine, p As FakePlayer) attachCalled = True,
            disposePlayer:=Sub(p As FakePlayer)
                               p.Disposed = True
                               disposeOrder.Add("player")
                           End Sub,
            disposeEngine:=Sub(e As FakeEngine)
                               e.Disposed = True
                               disposeOrder.Add("engine")
                           End Sub)

        Assert.True(enteredPlayer.Wait(5000))
        Dim closeTask As Task(Of Boolean) = Task.Run(Function() lease.CloseAndWaitForIdle(5000))
        Dim spin As Stopwatch = Stopwatch.StartNew()
        While Not lease.IsClosing AndAlso spin.ElapsedMilliseconds < 2000
            Thread.Sleep(5)
        End While
        Assert.True(lease.IsClosing)

        allowFinish.Set()
        Assert.True(closeTask.GetAwaiter().GetResult())
        Assert.False(initTask.GetAwaiter().GetResult())
        Assert.False(attachCalled)
        Assert.Equal(New String() {"player", "engine"}, disposeOrder.ToArray())
        Assert.Equal(0, lease.ActiveCount)
    End Sub

    <Fact>
    Public Sub Already_closing_lease_refuses_init_without_calling_factories()
        Dim lease As New VlcNativeLease()
        lease.CloseAndWaitForIdle(0)
        Dim coord As New VlcInitCoordinator(Of FakeEngine, FakePlayer)(lease)
        Dim anyCalled As Boolean = False

        Dim result As Boolean = coord.EnsureInitializedAsync(
            isReady:=Function() False,
            isClosing:=Function() False,
            prepareRuntimeAsync:=Function() As Task(Of Boolean)
                                     anyCalled = True
                                     Return Task.FromResult(True)
                                 End Function,
            tryTakePrewarmedAsync:=Function() As Task(Of FakeEngine)
                                       anyCalled = True
                                       Return Task.FromResult(Of FakeEngine)(Nothing)
                                   End Function,
            createEngine:=Function() As FakeEngine
                              anyCalled = True
                              Return New FakeEngine(1)
                          End Function,
            createPlayer:=Function(e As FakeEngine) As FakePlayer
                              anyCalled = True
                              Return New FakePlayer(e)
                          End Function,
            attachOnUi:=Sub(e As FakeEngine, p As FakePlayer) anyCalled = True,
            disposePlayer:=Sub(p As FakePlayer) Return,
            disposeEngine:=Sub(e As FakeEngine) Return).GetAwaiter().GetResult()

        Assert.False(result)
        Assert.False(anyCalled)
    End Sub

    <Fact>
    Public Sub Failed_attempt_is_not_cached_and_next_call_retries_cleanly()
        Dim lease As New VlcNativeLease()
        Dim coord As New VlcInitCoordinator(Of FakeEngine, FakePlayer)(lease)
        Dim attempt As Integer = 0
        Dim disposedEngines As Integer = 0
        Dim loggedErrors As Integer = 0
        Dim attached As Boolean = False

        Dim runOnce As Func(Of Boolean) =
            Function() coord.EnsureInitializedAsync(
                isReady:=Function() attached,
                isClosing:=Function() False,
                prepareRuntimeAsync:=Function() Task.FromResult(True),
                tryTakePrewarmedAsync:=Function() Task.FromResult(Of FakeEngine)(Nothing),
                createEngine:=Function() As FakeEngine
                                  Dim n As Integer = Interlocked.Increment(attempt)
                                  Return New FakeEngine(n)
                              End Function,
                createPlayer:=Function(engine As FakeEngine) As FakePlayer
                                  If engine.Id = 1 Then Throw New InvalidOperationException("transient init error")
                                  Return New FakePlayer(engine)
                              End Function,
                attachOnUi:=Sub(e As FakeEngine, p As FakePlayer) attached = True,
                disposePlayer:=Sub(p As FakePlayer) p.Disposed = True,
                disposeEngine:=Sub(e As FakeEngine)
                                   e.Disposed = True
                                   Interlocked.Increment(disposedEngines)
                               End Sub,
                onError:=Sub(ex As Exception) Interlocked.Increment(loggedErrors)).GetAwaiter().GetResult()

        Assert.False(runOnce())
        Assert.Equal(1, disposedEngines)
        Assert.Equal(1, loggedErrors)
        Assert.False(attached)

        Assert.True(runOnce())
        Assert.True(attached)
        Assert.Equal(2, attempt)
        Assert.Equal(0, lease.ActiveCount)
    End Sub

    <Fact>
    Public Sub Ui_attach_failure_disposes_player_then_engine_and_allows_retry()
        Dim lease As New VlcNativeLease()
        Dim coord As New VlcInitCoordinator(Of FakeEngine, FakePlayer)(lease)
        Dim disposeOrder As New List(Of String)()
        Dim failAttach As Boolean = True
        Dim attached As Boolean = False

        Dim runOnce As Func(Of Boolean) =
            Function() coord.EnsureInitializedAsync(
                isReady:=Function() attached,
                isClosing:=Function() False,
                prepareRuntimeAsync:=Function() Task.FromResult(True),
                tryTakePrewarmedAsync:=Function() Task.FromResult(Of FakeEngine)(Nothing),
                createEngine:=Function() New FakeEngine(1),
                createPlayer:=Function(e As FakeEngine) New FakePlayer(e),
                attachOnUi:=Sub(e As FakeEngine, p As FakePlayer)
                                If failAttach Then Throw New InvalidOperationException("VideoView failed")
                                attached = True
                            End Sub,
                disposePlayer:=Sub(p As FakePlayer)
                                   p.Disposed = True
                                   disposeOrder.Add("player")
                               End Sub,
                disposeEngine:=Sub(e As FakeEngine)
                                   e.Disposed = True
                                   disposeOrder.Add("engine")
                               End Sub).GetAwaiter().GetResult()

        Assert.False(runOnce())
        Assert.Equal(New String() {"player", "engine"}, disposeOrder.ToArray())

        failAttach = False
        Assert.True(runOnce())
        Assert.True(attached)
    End Sub

    <Fact>
    Public Sub Ready_short_circuit_returns_true_synchronously()
        Dim lease As New VlcNativeLease()
        Dim coord As New VlcInitCoordinator(Of FakeEngine, FakePlayer)(lease)
        Dim prepareCalled As Boolean = False

        Dim t As Task(Of Boolean) = coord.EnsureInitializedAsync(
            isReady:=Function() True,
            isClosing:=Function() False,
            prepareRuntimeAsync:=Function() As Task(Of Boolean)
                                     prepareCalled = True
                                     Return Task.FromResult(True)
                                 End Function,
            tryTakePrewarmedAsync:=Nothing,
            createEngine:=Function() New FakeEngine(1),
            createPlayer:=Function(e As FakeEngine) New FakePlayer(e),
            attachOnUi:=Sub(e As FakeEngine, p As FakePlayer) Return,
            disposePlayer:=Sub(p As FakePlayer) Return,
            disposeEngine:=Sub(e As FakeEngine) Return)

        Assert.True(t.IsCompleted)
        Assert.True(t.Result)
        Assert.False(prepareCalled)
    End Sub

    <Fact>
    Public Sub Attach_runs_on_captured_synchronization_context_while_factories_run_off_it()
        Dim lease As New VlcNativeLease()
        Dim coord As New VlcInitCoordinator(Of FakeEngine, FakePlayer)(lease)
        Dim uiContext As New CapturingSyncContext()
        Dim uiThread As Integer = Environment.CurrentManagedThreadId
        Dim engineThread As Integer = -1
        Dim playerThread As Integer = -1
        Dim attachThread As Integer = -1
        Dim attachSawContext As Boolean = False

        Dim prev As SynchronizationContext = SynchronizationContext.Current
        SynchronizationContext.SetSynchronizationContext(uiContext)
        Dim initTask As Task(Of Boolean)
        Try
            initTask = coord.EnsureInitializedAsync(
                isReady:=Function() False,
                isClosing:=Function() False,
                prepareRuntimeAsync:=Function() Task.FromResult(True),
                tryTakePrewarmedAsync:=Function() Task.FromResult(Of FakeEngine)(Nothing),
                createEngine:=Function() As FakeEngine
                                  engineThread = Environment.CurrentManagedThreadId
                                  Return New FakeEngine(1)
                              End Function,
                createPlayer:=Function(e As FakeEngine) As FakePlayer
                                  playerThread = Environment.CurrentManagedThreadId
                                  Return New FakePlayer(e)
                              End Function,
                attachOnUi:=Sub(e As FakeEngine, p As FakePlayer)
                                attachThread = Environment.CurrentManagedThreadId
                                attachSawContext = Object.ReferenceEquals(SynchronizationContext.Current, uiContext)
                            End Sub,
                disposePlayer:=Sub(p As FakePlayer) p.Disposed = True,
                disposeEngine:=Sub(e As FakeEngine) e.Disposed = True)
        Finally
            SynchronizationContext.SetSynchronizationContext(prev)
        End Try

        uiContext.PumpUntil(Function() initTask.IsCompleted, 5000)

        Assert.True(initTask.IsCompleted)
        Assert.True(initTask.Result)
        Assert.NotEqual(uiThread, engineThread)
        Assert.NotEqual(uiThread, playerThread)
        Assert.Equal(uiThread, attachThread)
        Assert.True(attachSawContext)
        Assert.True(uiContext.PostedCount.Value >= 1)
    End Sub

End Class
#End If
