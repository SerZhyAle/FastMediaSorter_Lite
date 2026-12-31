Option Strict On

Imports System.Threading
Imports FastMediaSorterCompanion
Imports Xunit

Public Class ScreenCaptureFirstFrameTests

    <Fact>
    Public Sub WaitForFirstFrame_returns_true_without_calling_fallback_when_frame_arrives_in_time()
        Using ready As New ManualResetEventSlim(False)
            Dim fallbackCalls As Integer = 0
            ThreadPool.QueueUserWorkItem(
                Sub()
                    Thread.Sleep(15)
                    ready.Set()
                End Sub)
            Dim result As Boolean = ScreenCaptureSource.WaitForFirstFrame(
                ready,
                1000,
                Function() False,
                Function()
                    fallbackCalls += 1
                    Return True
                End Function)
            Assert.True(result)
            Assert.Equal(0, fallbackCalls)
        End Using
    End Sub

    <Fact>
    Public Sub WaitForFirstFrame_calls_monitor_fallback_when_wgc_times_out()
        Using ready As New ManualResetEventSlim(False)
            Dim fallbackCalls As Integer = 0
            Dim result As Boolean = ScreenCaptureSource.WaitForFirstFrame(
                ready,
                15,
                Function() False,
                Function()
                    fallbackCalls += 1
                    Return True
                End Function)
            Assert.True(result)
            Assert.Equal(1, fallbackCalls)
        End Using
    End Sub

    <Fact>
    Public Sub WaitForFirstFrame_returns_false_without_fallback_in_window_mode()
        Using ready As New ManualResetEventSlim(False)
            Dim result As Boolean = ScreenCaptureSource.WaitForFirstFrame(
                ready,
                15,
                Function() False,
                Nothing)
            Assert.False(result)
        End Using
    End Sub

    <Fact>
    Public Sub WaitForFirstFrame_returns_false_without_waiting_or_fallback_when_already_stopped()
        Using ready As New ManualResetEventSlim(False)
            Dim fallbackCalls As Integer = 0
            Dim result As Boolean = ScreenCaptureSource.WaitForFirstFrame(
                ready,
                5000,
                Function() True,
                Function()
                    fallbackCalls += 1
                    Return True
                End Function)
            Assert.False(result)
            Assert.Equal(0, fallbackCalls)
        End Using
    End Sub

    <Fact>
    Public Sub WaitForFirstFrame_swallows_fallback_exception_and_returns_false()
        Using ready As New ManualResetEventSlim(False)
            Dim result As Boolean = ScreenCaptureSource.WaitForFirstFrame(
                ready,
                5,
                Function() False,
                Function() As Boolean
                    Throw New InvalidOperationException("gdi unavailable")
                End Function)
            Assert.False(result)
        End Using
    End Sub

    <Fact>
    Public Sub FirstFrameWaitMs_is_positive_and_bounded()
        Assert.InRange(ScreenCaptureSource.FirstFrameWaitMs, 500, 5000)
    End Sub

End Class
