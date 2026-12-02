Imports System.Runtime.InteropServices
Imports System.Windows

Namespace Shell

    ''' <summary>The Win32 calls of the shell. Nothing else in src/UiKit/Shell declares a native call.</summary>
    Friend NotInheritable Class ShellNative

        Private Const SwpNosize As UInteger = &H1UI
        Private Const SwpNomove As UInteger = &H2UI
        Private Const SwpNozorder As UInteger = &H4UI
        Private Const SwpNoactivate As UInteger = &H10UI
        Private Const SwpNoownerzorder As UInteger = &H200UI
        Private Const MonitorDefaultToNearest As UInteger = 2UI
        Private Const MonitorDefaultToPrimary As UInteger = 1UI
        Private Const GwlExStyle As Integer = -20
        Private Const WsExTopmost As Long = &H8L

        Private Sub New()
        End Sub

        ''' <summary>True when the native window carries WS_EX_TOPMOST (K-D3).</summary>
        Friend Shared Function IsTopmost(hwnd As IntPtr) As Boolean
            If hwnd = IntPtr.Zero Then Return False
            Dim exStyle As IntPtr = If(IntPtr.Size = 8,
                                       GetWindowLongPtr64(hwnd, GwlExStyle),
                                       New IntPtr(GetWindowLong32(hwnd, GwlExStyle)))
            Return (exStyle.ToInt64() And WsExTopmost) <> 0L
        End Function

        ''' <summary>Two SetWindowPos calls: position alone, then size alone, so a monitor DPI jump settles first.</summary>
        Friend Shared Sub MoveWindow(hwnd As IntPtr, rect As Int32Rect)
            If hwnd = IntPtr.Zero Then Return
            SetWindowPos(hwnd, IntPtr.Zero, rect.X, rect.Y, 0, 0, SwpNosize Or SwpNozorder Or SwpNoactivate)
            If rect.Width > 0 AndAlso rect.Height > 0 Then
                SetWindowPos(hwnd, IntPtr.Zero, 0, 0, rect.Width, rect.Height, SwpNomove Or SwpNozorder Or SwpNoactivate)
            End If
        End Sub

        ''' <summary>The window at the top of its own z-order band, without activating it and without moving its owner:
        ''' a window shown without activation is not lifted over its owner's other owned windows.</summary>
        Friend Shared Sub RaiseWithoutActivating(hwnd As IntPtr)
            If hwnd = IntPtr.Zero Then Return
            SetWindowPos(hwnd, IntPtr.Zero, 0, 0, 0, 0, SwpNosize Or SwpNomove Or SwpNoactivate Or SwpNoownerzorder)
        End Sub

        Friend Shared Function WindowRect(hwnd As IntPtr) As Int32Rect
            If hwnd = IntPtr.Zero Then Return Int32Rect.Empty
            Dim r As RECT
            If Not GetWindowRect(hwnd, r) Then Return Int32Rect.Empty
            Dim w As Integer = r.Right - r.Left
            Dim h As Integer = r.Bottom - r.Top
            If w <= 0 OrElse h <= 0 Then Return Int32Rect.Empty
            Return New Int32Rect(r.Left, r.Top, w, h)
        End Function

        Friend Shared Function WorkAreaOf(hwnd As IntPtr) As Int32Rect
            Dim flags As UInteger = If(hwnd <> IntPtr.Zero, MonitorDefaultToNearest, MonitorDefaultToPrimary)
            Dim hMon As IntPtr = MonitorFromWindow(hwnd, flags)
            If hMon <> IntPtr.Zero Then
                Dim mi As New MONITORINFO With {.cbSize = CUInt(Marshal.SizeOf(Of MONITORINFO)())}
                If GetMonitorInfo(hMon, mi) Then
                    Dim w As Integer = mi.rcWork.Right - mi.rcWork.Left
                    Dim h As Integer = mi.rcWork.Bottom - mi.rcWork.Top
                    If w > 0 AndAlso h > 0 Then
                        Return New Int32Rect(mi.rcWork.Left, mi.rcWork.Top, w, h)
                    End If
                End If
            End If
            Return New Int32Rect(0, 0, 1280, 800)
        End Function

        Friend Shared Function DpiScaleOf(hwnd As IntPtr) As Double
            If hwnd <> IntPtr.Zero Then
                Try
                    Dim dpi As UInteger = GetDpiForWindow(hwnd)
                    If dpi >= 96UI Then Return dpi / 96.0
                Catch
                End Try
            End If
            Return 1.0
        End Function

        <StructLayout(LayoutKind.Sequential)>
        Private Structure RECT
            Public Left As Integer
            Public Top As Integer
            Public Right As Integer
            Public Bottom As Integer
        End Structure

        <StructLayout(LayoutKind.Sequential)>
        Private Structure MONITORINFO
            Public cbSize As UInteger
            Public rcMonitor As RECT
            Public rcWork As RECT
            Public dwFlags As UInteger
        End Structure

        <DllImport("user32.dll", SetLastError:=True)>
        Private Shared Function SetWindowPos(hWnd As IntPtr, hWndInsertAfter As IntPtr,
                                             x As Integer, y As Integer, cx As Integer, cy As Integer,
                                             uFlags As UInteger) As Boolean
        End Function

        <DllImport("user32.dll", SetLastError:=True)>
        Private Shared Function GetWindowRect(hWnd As IntPtr, ByRef lpRect As RECT) As Boolean
        End Function

        <DllImport("user32.dll")>
        Private Shared Function MonitorFromWindow(hwnd As IntPtr, dwFlags As UInteger) As IntPtr
        End Function

        <DllImport("user32.dll", SetLastError:=True)>
        Private Shared Function GetMonitorInfo(hMonitor As IntPtr, ByRef lpmi As MONITORINFO) As Boolean
        End Function

        <DllImport("user32.dll")>
        Private Shared Function GetDpiForWindow(hwnd As IntPtr) As UInteger
        End Function

        <DllImport("user32.dll", EntryPoint:="GetWindowLongW", SetLastError:=True)>
        Private Shared Function GetWindowLong32(hWnd As IntPtr, nIndex As Integer) As Integer
        End Function

        <DllImport("user32.dll", EntryPoint:="GetWindowLongPtrW", SetLastError:=True)>
        Private Shared Function GetWindowLongPtr64(hWnd As IntPtr, nIndex As Integer) As IntPtr
        End Function

    End Class

End Namespace
