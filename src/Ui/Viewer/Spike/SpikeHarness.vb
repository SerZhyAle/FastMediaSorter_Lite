#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Diagnostics
Imports System.Threading.Tasks
Imports System.Windows.Forms
Imports Fms.UiKit.Shell

Friend NotInheritable Class SpikeHarness

    Private Sub New()
    End Sub

    Friend Shared Sub ArmWarmUp()
        Dim slice As Integer = 0
        Dim timer As New Timer With {.Interval = 10000}
        AddHandler timer.Tick,
            Sub(s, e)
                Dim sw As Stopwatch = Stopwatch.StartNew()
                If slice = 0 Then
                    KitWindows.EnsureApp()
                    KitApp.WarmUp(0)
                Else
                    KitApp.WarmUp(slice)
                End If
                sw.Stop()
                AppFileLogger.WriteLine("Spike warm-up slice " & slice & ": " & Math.Round(sw.Elapsed.TotalMilliseconds, 1) & " ms")
                slice += 1
                If slice > 2 Then
                    timer.Stop()
                    timer.Dispose()
                Else
                    timer.Interval = 2000
                End If
            End Sub
        timer.Start()
    End Sub

    Private NotInheritable Class H7State
        Public Timer As Timer
        Public Marshal As Control
        Public Timers As Integer
        Public Posts As Integer
        Public Awaits As Integer
        Public LastPostSeen As Integer = -1
        Public OrderOk As Boolean = True
        Public Cancelled As Boolean
    End Class

    Friend Shared Function H7Begin() As Object
        Dim st As New H7State()
        st.Marshal = New Control()
        Dim ignored As IntPtr = st.Marshal.Handle

        st.Timer = New Timer With {.Interval = 10}
        AddHandler st.Timer.Tick,
            Sub(s, e)
                If st.Cancelled Then
                    st.Timer.Stop()
                    Return
                End If
                st.Timers += 1
                If st.Timers >= 1000 Then st.Timer.Stop()
            End Sub
        st.Timer.Start()

        For i As Integer = 0 To 999
            Dim idx As Integer = i
            st.Marshal.BeginInvoke(New Action(
                Sub()
                    If idx <> st.LastPostSeen + 1 Then st.OrderOk = False
                    st.LastPostSeen = idx
                    st.Posts += 1
                End Sub))
        Next

        Dim unused As Task = RunAwaitsAsync(st)
        Return st
    End Function

    Private Shared Async Function RunAwaitsAsync(st As H7State) As Task
        For i As Integer = 1 To 1000
            If st.Cancelled Then Exit For
            Await Task.Yield()
            st.Awaits += 1
        Next
    End Function

    Friend Shared Sub H7End(state As Object)
        Dim st As H7State = TryCast(state, H7State)
        If st Is Nothing Then Return
        st.Cancelled = True
        If st.Timer IsNot Nothing Then
            st.Timer.Stop()
            st.Timer.Dispose()
        End If
        If st.Marshal IsNot Nothing Then
            st.Marshal.Dispose()
        End If
        AppFileLogger.WriteLine($"Spike H7: timers={st.Timers}/1000 posts={st.Posts}/1000 awaits={st.Awaits}/1000 order={If(st.OrderOk, "ok", "broken")}")
    End Sub

End Class
#End If
