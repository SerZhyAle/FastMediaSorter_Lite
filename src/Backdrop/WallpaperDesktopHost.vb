#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System
Imports System.Drawing
Imports System.Runtime.InteropServices
Imports System.Text
Imports Microsoft.Win32

''' <summary>
''' Win32 Progman/WorkerW discovery, desktop attachment, display-change repositioning, live
''' system animation/theme reads, low-memory probing, occlusion check, and desktop wallpaper refresh.
''' </summary>
Friend NotInheritable Class WallpaperDesktopHost

    Private Sub New()
    End Sub

    Private Delegate Function EnumWindowsProc(hWnd As IntPtr, lParam As IntPtr) As Boolean

    <StructLayout(LayoutKind.Sequential)>
    Private Structure NativeRect
        Public Left As Integer
        Public Top As Integer
        Public Right As Integer
        Public Bottom As Integer
    End Structure

    <StructLayout(LayoutKind.Sequential)>
    Private Structure NativePoint
        Public X As Integer
        Public Y As Integer
    End Structure

    <StructLayout(LayoutKind.Sequential)>
    Private Structure MemoryStatusEx
        Public dwLength As UInteger
        Public dwMemoryLoad As UInteger
        Public ullTotalPhys As ULong
        Public ullAvailPhys As ULong
        Public ullTotalPageFile As ULong
        Public ullAvailPageFile As ULong
        Public ullTotalVirtual As ULong
        Public ullAvailVirtual As ULong
        Public ullAvailExtendedVirtual As ULong
    End Structure

    <DllImport("user32.dll", CharSet:=CharSet.Unicode, SetLastError:=True)>
    Private Shared Function FindWindow(className As String, windowName As String) As IntPtr
    End Function

    <DllImport("user32.dll", CharSet:=CharSet.Unicode, SetLastError:=True)>
    Private Shared Function FindWindowEx(parent As IntPtr, childAfter As IntPtr, className As String, windowName As String) As IntPtr
    End Function

    <DllImport("user32.dll", SetLastError:=True)>
    Private Shared Function SendMessageTimeout(hWnd As IntPtr, msg As UInteger, wParam As IntPtr, lParam As IntPtr,
                                               flags As UInteger, timeoutMs As UInteger, ByRef result As IntPtr) As IntPtr
    End Function

    <DllImport("user32.dll")>
    Private Shared Function EnumWindows(callback As EnumWindowsProc, lParam As IntPtr) As Boolean
    End Function

    <DllImport("user32.dll", SetLastError:=True)>
    Private Shared Function SetParent(hWndChild As IntPtr, hWndNewParent As IntPtr) As IntPtr
    End Function

    <DllImport("user32.dll", SetLastError:=True)>
    Private Shared Function SetWindowPos(hWnd As IntPtr, hWndInsertAfter As IntPtr,
                                         x As Integer, y As Integer, cx As Integer, cy As Integer, flags As UInteger) As Boolean
    End Function

    <DllImport("user32.dll", EntryPoint:="GetWindowLongPtrW", SetLastError:=True)>
    Private Shared Function GetWindowLongPtr(hWnd As IntPtr, nIndex As Integer) As IntPtr
    End Function

    <DllImport("user32.dll", EntryPoint:="SetWindowLongPtrW", SetLastError:=True)>
    Private Shared Function SetWindowLongPtr(hWnd As IntPtr, nIndex As Integer, dwNewLong As IntPtr) As IntPtr
    End Function

    <DllImport("user32.dll", SetLastError:=True)>
    Private Shared Function SetLayeredWindowAttributes(hWnd As IntPtr, crKey As UInteger, bAlpha As Byte, dwFlags As UInteger) As Boolean
    End Function

    <DllImport("user32.dll")>
    Private Shared Function ScreenToClient(hWnd As IntPtr, ByRef pt As NativePoint) As Boolean
    End Function

    <DllImport("user32.dll")>
    Private Shared Function GetForegroundWindow() As IntPtr
    End Function

    <DllImport("user32.dll")>
    Private Shared Function GetShellWindow() As IntPtr
    End Function

    <DllImport("user32.dll")>
    Private Shared Function IsWindowVisible(hWnd As IntPtr) As Boolean
    End Function

    <DllImport("user32.dll")>
    Private Shared Function IsIconic(hWnd As IntPtr) As Boolean
    End Function

    <DllImport("user32.dll")>
    Private Shared Function GetWindowRect(hWnd As IntPtr, ByRef rect As NativeRect) As Boolean
    End Function

    <DllImport("user32.dll", CharSet:=CharSet.Unicode)>
    Private Shared Function GetClassName(hWnd As IntPtr, text As StringBuilder, maxCount As Integer) As Integer
    End Function

    <DllImport("user32.dll", SetLastError:=True)>
    Private Shared Function SystemParametersInfo(uiAction As UInteger, uiParam As UInteger, ByRef pvParam As Boolean, fWinIni As UInteger) As Boolean
    End Function

    <DllImport("user32.dll", EntryPoint:="SystemParametersInfoW", CharSet:=CharSet.Unicode, SetLastError:=True)>
    Private Shared Function SystemParametersInfoWallpaper(uiAction As UInteger, uiParam As UInteger, pvParam As String, fWinIni As UInteger) As Boolean
    End Function

    <DllImport("kernel32.dll", SetLastError:=True)>
    Private Shared Function GlobalMemoryStatusEx(ByRef buffer As MemoryStatusEx) As Boolean
    End Function

    Private Const MsgSpawnWorkerW As UInteger = &H52CUI
    Private Const SmtoNormal As UInteger = 0UI
    Private Const SpawnTimeoutMs As UInteger = 1000UI

    Private Const GwlExStyle As Integer = -20
    Private Const WsExLayered As Long = &H80000L
    Private Const LwaAlpha As UInteger = &H2UI

    Private Const SwpNoActivate As UInteger = &H10UI
    Private Const SwpShowWindow As UInteger = &H40UI
    Private Const SwpFrameChanged As UInteger = &H20UI

    Private Const SpiGetClientAreaAnimation As UInteger = &H1042UI
    Private Const SpiSetDeskWallpaper As UInteger = &H14UI
    Private Const SpifSendChange As UInteger = &H2UI

    Private Const LowMemoryThresholdBytes As ULong = 4UL * 1024UL * 1024UL * 1024UL

    ''' <summary>Sends 0x052C to Progman, discovers either the Windows 10/11 23H2 WorkerW child
    ''' host or the Windows 11 24H2+ raised Progman sibling placement, and positions the host
    ''' window across <paramref name="virtualBounds"/>.</summary>
    Friend Shared Function AttachBehindDesktopIcons(formHandle As IntPtr, virtualBounds As Rectangle) As WorkerWPlacement
        Dim placement As WorkerWPlacement = DiscoverWorkerWPlacement()
        ApplyPlacement(formHandle, placement, virtualBounds)
        Return placement
    End Function

    Friend Shared Function DiscoverWorkerWPlacement() As WorkerWPlacement
        Dim progman As IntPtr = FindWindow("Progman", Nothing)
        If progman <> IntPtr.Zero Then
            Dim result As IntPtr = IntPtr.Zero
            SendMessageTimeout(progman, MsgSpawnWorkerW, New IntPtr(&HD), New IntPtr(&H1), SmtoNormal, SpawnTimeoutMs, result)
        End If

        Dim defViewHwnd As IntPtr = IntPtr.Zero
        Dim defViewParentHwnd As IntPtr = IntPtr.Zero
        Dim workerWAfterDefView As IntPtr = IntPtr.Zero
        Dim childWorkerWUnderProgman As IntPtr = IntPtr.Zero

        If progman <> IntPtr.Zero Then
            Dim progmanDefView As IntPtr = FindWindowEx(progman, IntPtr.Zero, "SHELLDLL_DefView", Nothing)
            If progmanDefView <> IntPtr.Zero Then
                defViewHwnd = progmanDefView
                defViewParentHwnd = progman
                childWorkerWUnderProgman = FindWindowEx(progman, progmanDefView, "WorkerW", Nothing)
            End If
            If childWorkerWUnderProgman = IntPtr.Zero Then
                childWorkerWUnderProgman = FindWindowEx(progman, IntPtr.Zero, "WorkerW", Nothing)
            End If
        End If

        EnumWindows(Function(topHwnd As IntPtr, lParam As IntPtr) As Boolean
                        Dim dv As IntPtr = FindWindowEx(topHwnd, IntPtr.Zero, "SHELLDLL_DefView", Nothing)
                        If dv <> IntPtr.Zero Then
                            defViewHwnd = dv
                            defViewParentHwnd = topHwnd
                            If topHwnd <> progman Then
                                workerWAfterDefView = FindWindowEx(IntPtr.Zero, topHwnd, "WorkerW", Nothing)
                            End If
                            Return False
                        End If
                        Return True
                    End Function, IntPtr.Zero)

        Return WallpaperCli.ChooseWorkerWTarget(progman, defViewHwnd, defViewParentHwnd, workerWAfterDefView, childWorkerWUnderProgman)
    End Function

    Friend Shared Sub ApplyPlacement(formHandle As IntPtr, placement As WorkerWPlacement, virtualBounds As Rectangle)
        If formHandle = IntPtr.Zero Then Return
        Try
            If placement.ParentHwnd <> IntPtr.Zero Then
                SetParent(formHandle, placement.ParentHwnd)
            End If
            If placement.Mode = WorkerWParentMode.ProgmanSibling Then
                Dim exStyle As Long = GetWindowLongPtr(formHandle, GwlExStyle).ToInt64()
                If (exStyle And WsExLayered) = 0L Then
                    SetWindowLongPtr(formHandle, GwlExStyle, New IntPtr(exStyle Or WsExLayered))
                End If
                SetLayeredWindowAttributes(formHandle, 0UI, 255, LwaAlpha)
            End If
            Dim origin As New NativePoint With {.X = virtualBounds.Left, .Y = virtualBounds.Top}
            If placement.ParentHwnd <> IntPtr.Zero Then
                ScreenToClient(placement.ParentHwnd, origin)
            End If
            SetWindowPos(formHandle, placement.InsertAfterHwnd, origin.X, origin.Y,
                         Math.Max(1, virtualBounds.Width), Math.Max(1, virtualBounds.Height),
                         SwpNoActivate Or SwpShowWindow Or SwpFrameChanged)
        Catch ex As Exception
            AppFileLogger.LogException("Wallpaper: ApplyPlacement failed", ex)
        End Try
    End Sub

    Friend Shared Function ReadSystemAnimationsEnabled() As Boolean
        Try
            Dim enabled As Boolean = True
            If Not SystemParametersInfo(SpiGetClientAreaAnimation, 0UI, enabled, 0UI) Then Return True
            Return enabled
        Catch
            Return True
        End Try
    End Function

    Friend Shared Function ReadSystemUsesLightTheme() As Boolean
        Try
            Using key As RegistryKey = Registry.CurrentUser.OpenSubKey("Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", False)
                If key Is Nothing Then Return False
                Dim sysValue As Object = key.GetValue("SystemUsesLightTheme")
                If sysValue IsNot Nothing Then Return Convert.ToInt32(sysValue) <> 0
                Dim appValue As Object = key.GetValue("AppsUseLightTheme")
                If appValue IsNot Nothing Then Return Convert.ToInt32(appValue) <> 0
            End Using
        Catch
        End Try
        Return False
    End Function

    Friend Shared Function IsLowMemoryDevice() As Boolean
        Try
            Dim status As New MemoryStatusEx()
            status.dwLength = CUInt(Marshal.SizeOf(GetType(MemoryStatusEx)))
            If GlobalMemoryStatusEx(status) Then
                Return status.ullTotalPhys > 0UL AndAlso status.ullTotalPhys < LowMemoryThresholdBytes
            End If
        Catch
        End Try
        Return False
    End Function

    ''' <summary>Best-effort occlusion check for rule 10: pauses while a visible, non-shell
    ''' foreground window spans the virtual desktop.</summary>
    Friend Shared Function IsDesktopOccluded(hostHandle As IntPtr, virtualBounds As Rectangle) As Boolean
        Try
            Dim fg As IntPtr = GetForegroundWindow()
            If fg = IntPtr.Zero OrElse fg = hostHandle OrElse fg = GetShellWindow() Then Return False
            If Not IsWindowVisible(fg) OrElse IsIconic(fg) OrElse BackdropHostSignals.IsWindowCloaked(fg) Then Return False
            Dim sb As New StringBuilder(128)
            Dim len As Integer = GetClassName(fg, sb, sb.Capacity)
            Dim className As String = If(len > 0, sb.ToString(0, len), String.Empty)
            If WallpaperCli.IsShellWindowClass(className) Then Return False
            Dim rect As NativeRect
            If Not GetWindowRect(fg, rect) Then Return False
            Dim fgBounds As New Rectangle(rect.Left, rect.Top, rect.Right - rect.Left, rect.Bottom - rect.Top)
            Return WallpaperCli.IsRectCoveringBounds(fgBounds, virtualBounds)
        Catch
            Return False
        End Try
    End Function

    ''' <summary>Asks Windows to redraw the configured static desktop wallpaper so stopping or
    ''' uninstalling the live host never leaves a black desktop behind.</summary>
    Friend Shared Sub RefreshDesktopWallpaper()
        Try
            SystemParametersInfoWallpaper(SpiSetDeskWallpaper, 0UI, Nothing, SpifSendChange)
        Catch ex As Exception
            AppFileLogger.LogException("Wallpaper: RefreshDesktopWallpaper failed", ex)
        End Try
    End Sub

End Class
#End If
