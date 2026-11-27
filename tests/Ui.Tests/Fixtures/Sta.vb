Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Threading
Imports System.Windows.Threading
Imports Xunit.Sdk

Friend NotInheritable Class Sta

    Private Shared ReadOnly InitLock As New Object()
    Private Shared _dispatcher As Dispatcher

    Private Sub New()
    End Sub

    Private Shared Function EnsureDispatcher() As Dispatcher
        SyncLock InitLock
            If _dispatcher IsNot Nothing AndAlso Not _dispatcher.HasShutdownStarted AndAlso Not _dispatcher.HasShutdownFinished Then
                Return _dispatcher
            End If
            Dim ready As New ManualResetEventSlim(False)
            Dim worker As New Thread(
                Sub()
                    _dispatcher = Dispatcher.CurrentDispatcher
                    ready.Set()
                    Dispatcher.Run()
                End Sub)
            worker.IsBackground = True
            worker.SetApartmentState(ApartmentState.STA)
            worker.Start()
            ready.Wait()
            Return _dispatcher
        End SyncLock
    End Function

    ''' <summary>Runs the body on the shared WPF STA thread with a live dispatcher and rethrows what it threw.</summary>
    Friend Shared Sub Run(body As Action)
        If body Is Nothing Then Throw New ArgumentNullException(NameOf(body))
        Dim disp As Dispatcher = EnsureDispatcher()
        If disp.CheckAccess() Then
            body()
            Return
        End If
        Dim failure As Exception = Nothing
        disp.Invoke(
            Sub()
                Try
                    body()
                Catch ex As Exception
                    failure = ex
                End Try
            End Sub)
        If failure IsNot Nothing Then Throw New XunitException(failure.ToString())
    End Sub

    Friend Shared Sub PumpDispatcher()
        Dim frame As New DispatcherFrame()
        Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, New Action(Sub() frame.Continue = False))
        Dispatcher.PushFrame(frame)
    End Sub

End Class
