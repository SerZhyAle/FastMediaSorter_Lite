#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Runtime.InteropServices
Imports System.Threading.Tasks

''' <summary>
''' Has the display driver in memory by the time the player asks for it (FMSWIN-0782).
'''
''' The video engine draws through Direct3D 11. The first device of a process loads the driver - with NVIDIA well over
''' a hundred megabytes of code - and the player makes that device only after it was told to play, so half of the time
''' between "play" and the first picture went there. A device made here first, on a pool thread, loads the same driver
''' while the window is still being built. Nothing is drawn with it and the player never sees it.
'''
''' Windows drops the driver with the last device, so the device is held until the player has its own. Ten seconds is
''' that moment with a wide margin; on a machine where the player is later than that the head start is lost and nothing
''' else. The setting PreloadVideoDriver (the page Video) switches the whole step off.
''' </summary>
Friend Module VideoDriverWarmUp

    Private Const Hold_Ms As Integer = 10000

    Private Const D3D_DRIVER_TYPE_HARDWARE As Integer = 1
    ''' <summary>The player asks for a device that can decode video; so does this one.</summary>
    Private Const D3D11_CREATE_DEVICE_VIDEO_SUPPORT As UInteger = &H800UI
    Private Const D3D11_SDK_VERSION As UInteger = 7UI

    <DllImport("d3d11.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)>
    Private Function D3D11CreateDevice(adapter As IntPtr, driverType As Integer, software As IntPtr, flags As UInteger,
                                       featureLevels As IntPtr, featureLevelCount As UInteger, sdkVersion As UInteger,
                                       ByRef device As IntPtr, ByRef featureLevel As Integer, ByRef context As IntPtr) As Integer
    End Function

    ''' <summary>Returns at once. A machine without a driver answers with an error, and the video opens as it always did.</summary>
    Friend Sub Start()
        Task.Run(AddressOf HoldDriverAsync)
    End Sub

    Private Async Function HoldDriverAsync() As Task
        Dim device As IntPtr = IntPtr.Zero
        Dim context As IntPtr = IntPtr.Zero
        Try
            Dim featureLevel As Integer = 0
            If D3D11CreateDevice(IntPtr.Zero, D3D_DRIVER_TYPE_HARDWARE, IntPtr.Zero, D3D11_CREATE_DEVICE_VIDEO_SUPPORT,
                                 IntPtr.Zero, 0UI, D3D11_SDK_VERSION, device, featureLevel, context) < 0 Then Return
            Await Task.Delay(Hold_Ms).ConfigureAwait(False)
        Catch ex As Exception
            AppFileLogger.LogException("Loading the display driver for a video early", ex)
        Finally
            If context <> IntPtr.Zero Then Marshal.Release(context)
            If device <> IntPtr.Zero Then Marshal.Release(device)
        End Try
    End Function

End Module
#End If
