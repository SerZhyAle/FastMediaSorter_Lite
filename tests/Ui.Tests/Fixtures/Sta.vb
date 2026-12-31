Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Diagnostics
Imports System.Runtime.CompilerServices
Imports System.Runtime.InteropServices
Imports System.Threading
Imports System.Windows.Threading
Imports Xunit.Sdk

''' <summary>A run on the STA thread that stopped making progress and was given up (FMSWIN-0451). The message is the
''' report of what the watcher saw; a later run on the same abandoned thread fails with it at once.</summary>
Friend NotInheritable Class StaStallException
    Inherits XunitException

    Friend Sub New(message As String)
        MyBase.New(message)
    End Sub
End Class

Friend NotInheritable Class Sta

    Private Shared ReadOnly InitLock As New Object()
    Private Shared _dispatcher As Dispatcher

    ''' <summary>The dispatchers whose thread spins in a run that was given up: nothing more can run on them, and a
    ''' thread cannot be cancelled, so a later run is refused instead of waiting behind the spin for ever.</summary>
    Private Shared ReadOnly Abandoned As New ConditionalWeakTable(Of Dispatcher, String)()

    Private Sub New()
    End Sub

    <DllImport("user32.dll")>
    Private Shared Function SetKeyboardState(state As Byte()) As Boolean
    End Function

    ''' <summary>Sets which keys the CALLING thread believes are down; without arguments, none. Keyboard.Modifiers reads that
    ''' table, and it starts with whatever a person holds at the desk, so a Shift there made a fact fail (FMSWIN-1613).
    ''' The desktop and other threads are not touched.</summary>
    Friend Shared Sub SetKeysDown(ParamArray virtualKeys As Integer())
        Dim state(255) As Byte
        For Each key As Integer In virtualKeys
            state(key) = &H80
        Next
        SetKeyboardState(state)
    End Sub

    Private Shared Function CreateDispatcher() As Dispatcher
        Dim created As Dispatcher = Nothing
        Dim ready As New ManualResetEventSlim(False)
        Dim worker As New Thread(
            Sub()
                created = Dispatcher.CurrentDispatcher
                ready.Set()
                Dispatcher.Run()
            End Sub)
        worker.IsBackground = True
        worker.SetApartmentState(ApartmentState.STA)
        worker.Start()
        ready.Wait()
        Return created
    End Function

    Private Shared Function EnsureDispatcher() As Dispatcher
        SyncLock InitLock
            If _dispatcher IsNot Nothing AndAlso Not _dispatcher.HasShutdownStarted AndAlso Not _dispatcher.HasShutdownFinished Then
                Return _dispatcher
            End If
            _dispatcher = CreateDispatcher()
            Return _dispatcher
        End SyncLock
    End Function

    ''' <summary>A dispatcher on a private STA thread, for a fact that stalls on purpose and must not take the shared
    ''' thread down with it. The caller ends it with <see cref="Release"/> once the stall is over.</summary>
    Friend Shared Function CreateIsolated() As Dispatcher
        Return CreateDispatcher()
    End Function

    Friend Shared Sub Release(target As Dispatcher)
        If target IsNot Nothing Then target.BeginInvokeShutdown(DispatcherPriority.Normal)
    End Sub

    Private Shared Sub ThrowIfAbandoned(disp As Dispatcher)
        Dim why As String = Nothing
        If Abandoned.TryGetValue(disp, why) Then
            Throw New StaStallException("The STA thread was given up after a run that did not return, so this run was not started: " & why)
        End If
    End Sub

    ''' <summary>Runs the body on the shared WPF STA thread with a live dispatcher and rethrows what it threw.</summary>
    Friend Shared Sub Run(body As Action)
        If body Is Nothing Then Throw New ArgumentNullException(NameOf(body))
        Dim disp As Dispatcher = EnsureDispatcher()
        ThrowIfAbandoned(disp)
        If disp.CheckAccess() Then
            body()
            Return
        End If
        Dim failure As Exception = Nothing
        disp.Invoke(
            Sub()
                Try
                    SetKeysDown()
                    body()
                Catch ex As Exception
                    failure = ex
                End Try
            End Sub)
        If failure IsNot Nothing Then Throw New XunitException(failure.ToString())
    End Sub

    ''' <summary>Runs the body like <see cref="Run"/>, with a watcher on the calling thread: every 250 ms it asks
    ''' <paramref name="stalled"/> (given the time since the start) and a text answer means the body is not coming back.
    ''' The thread cannot be cancelled, so it is marked abandoned - a later run on it fails at once - and the call
    ''' throws <see cref="StaStallException"/> carrying that text. <paramref name="target"/> is the isolated dispatcher of a
    ''' fact; left out, the shared one runs the body.</summary>
    Friend Shared Sub RunBounded(body As Action, stalled As Func(Of TimeSpan, String),
                                 Optional target As Dispatcher = Nothing)
        If body Is Nothing Then Throw New ArgumentNullException(NameOf(body))
        If stalled Is Nothing Then Throw New ArgumentNullException(NameOf(stalled))
        Dim disp As Dispatcher = If(target, EnsureDispatcher())
        ThrowIfAbandoned(disp)
        If disp.CheckAccess() Then
            body()
            Return
        End If
        Dim failure As Exception = Nothing
        Dim operation As DispatcherOperation = disp.InvokeAsync(
            Sub()
                Try
                    SetKeysDown()
                    body()
                Catch ex As Exception
                    failure = ex
                End Try
            End Sub)
        Dim clock As Stopwatch = Stopwatch.StartNew()
        While Not operation.Task.Wait(250)
            Dim why As String = stalled(clock.Elapsed)
            If why IsNot Nothing Then
                Abandoned.AddOrUpdate(disp, why)
                Throw New StaStallException(why)
            End If
        End While
        If failure IsNot Nothing Then Throw New XunitException(failure.ToString())
    End Sub

    Friend Shared Sub PumpDispatcher()
        Dim frame As New DispatcherFrame()
        Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, New Action(Sub() frame.Continue = False))
        Dispatcher.PushFrame(frame)
    End Sub

End Class
