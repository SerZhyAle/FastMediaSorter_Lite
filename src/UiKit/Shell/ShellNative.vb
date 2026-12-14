Imports System.Runtime.InteropServices
Imports System.Windows

Namespace Shell

    ''' <summary>The Win32 calls of the shell. Nothing else in src/UiKit/Shell declares a native call.</summary>
    Partial Friend NotInheritable Class ShellNative

        Private Const SwpNosize As UInteger = &H1UI
        Private Const SwpNomove As UInteger = &H2UI
        Private Const SwpNozorder As UInteger = &H4UI
        Private Const SwpNoactivate As UInteger = &H10UI
        Private Const SwpFrameChanged As UInteger = &H20UI
        Private Const SwpNoownerzorder As UInteger = &H200UI
        Private Const MonitorDefaultToNearest As UInteger = 2UI
        Private Const MonitorDefaultToPrimary As UInteger = 1UI
        Private Const GwlStyle As Integer = -16
        Private Const GwlExStyle As Integer = -20
        Private Const WsMaximizeBox As Long = &H10000L
        Private Const WsMinimizeBox As Long = &H20000L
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

        ''' <summary>Returns the native Win32 GWL_STYLE bitmask for a window handle.</summary>
        Friend Shared Function WindowStyle(hwnd As IntPtr) As Long
            If hwnd = IntPtr.Zero Then Return 0L
            Dim style As IntPtr = If(IntPtr.Size = 8,
                                     GetWindowLongPtr64(hwnd, GwlStyle),
                                     New IntPtr(GetWindowLong32(hwnd, GwlStyle)))
            Return style.ToInt64()
        End Function

        ''' <summary>Clears WS_MINIMIZEBOX and WS_MAXIMIZEBOX while keeping WS_THICKFRAME and WS_SYSMENU (UI-37).</summary>
        Friend Shared Sub HideMinMaxButtons(hwnd As IntPtr)
            If hwnd = IntPtr.Zero Then Return
            If IntPtr.Size = 8 Then
                Dim style As Long = GetWindowLongPtr64(hwnd, GwlStyle).ToInt64()
                Dim updated As Long = style And Not (WsMinimizeBox Or WsMaximizeBox)
                If updated = style Then Return
                SetWindowLongPtr64(hwnd, GwlStyle, New IntPtr(updated))
            Else
                Dim style32 As Integer = GetWindowLong32(hwnd, GwlStyle)
                Dim updated32 As Integer = style32 And Not (&H20000 Or &H10000)
                If updated32 = style32 Then Return
                SetWindowLong32(hwnd, GwlStyle, updated32)
            End If
            SetWindowPos(hwnd, IntPtr.Zero, 0, 0, 0, 0,
                         SwpNomove Or SwpNosize Or SwpNozorder Or SwpNoactivate Or SwpFrameChanged)
        End Sub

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

        ''' <summary>True while Windows holds the window maximized or minimized. WPF reports the move of a maximize
        ''' before it changes WindowState, so the window handle is the one to ask.</summary>
        Friend Shared Function IsMaximizedOrMinimized(hwnd As IntPtr) As Boolean
            Return IsZoomed(hwnd) OrElse IsIconic(hwnd)
        End Function

        <DllImport("user32.dll")>
        Private Shared Function IsZoomed(hwnd As IntPtr) As <MarshalAs(UnmanagedType.Bool)> Boolean
        End Function

        <DllImport("user32.dll")>
        Private Shared Function IsIconic(hwnd As IntPtr) As <MarshalAs(UnmanagedType.Bool)> Boolean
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

        <DllImport("user32.dll", EntryPoint:="SetWindowLongW", SetLastError:=True)>
        Private Shared Function SetWindowLong32(hWnd As IntPtr, nIndex As Integer, dwNewLong As Integer) As Integer
        End Function

        <DllImport("user32.dll", EntryPoint:="SetWindowLongPtrW", SetLastError:=True)>
        Private Shared Function SetWindowLongPtr64(hWnd As IntPtr, nIndex As Integer, dwNewLong As IntPtr) As IntPtr
        End Function

    End Class

End Namespace
