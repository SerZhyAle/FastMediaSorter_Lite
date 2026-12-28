Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Runtime.InteropServices

''' <summary>
''' DPI awareness is process-wide and one-way: once anything in the run makes testhost aware, every later window is
''' built at the monitor's scaling. A window test that measures pixels at 100 percent pins its own STA thread instead
''' of depending on what ran before it (FMSWIN-1346).
''' </summary>
Friend Module TestThreadDpi

    Private ReadOnly Unaware As New IntPtr(-1)

    <DllImport("user32.dll")>
    Private Function SetThreadDpiAwarenessContext(context As IntPtr) As IntPtr
    End Function

    ''' <summary>Call first on a test's own thread, before it creates a window or a font; the pin ends with the thread.</summary>
    Friend Sub PinUnaware()
        If SetThreadDpiAwarenessContext(Unaware) = IntPtr.Zero Then Throw New InvalidOperationException("The test thread could not be made DPI unaware.")
    End Sub

End Module
