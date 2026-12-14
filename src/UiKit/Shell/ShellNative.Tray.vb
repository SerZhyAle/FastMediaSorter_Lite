Imports System.Runtime.InteropServices

Namespace Shell

    ''' <summary>The notification-area part of the shell's Win32 calls.</summary>
    Partial Friend NotInheritable Class ShellNative

        ''' <summary>The message the shell sends back about the icon (WM_APP + 1).</summary>
        Friend Const TrayCallbackMessage As Integer = &H8001

        ''' <summary>The picture a notification carries (NIIF_NONE, _INFO, _WARNING, _ERROR).</summary>
        Friend Enum BalloonPicture As Integer
            None = 0
            Information = 1
            Warning = 2
            Failure = 3
        End Enum

        Private Const NimAdd As UInteger = 0UI
        Private Const NimModify As UInteger = 1UI
        Private Const NimDelete As UInteger = 2UI
        Private Const NimSetVersion As UInteger = 4UI
        Private Const NifMessage As UInteger = &H1UI
        Private Const NifIcon As UInteger = &H2UI
        Private Const NifTip As UInteger = &H4UI
        Private Const NifInfo As UInteger = &H10UI
        Private Const NifShowTip As UInteger = &H80UI
        Private Const NotifyIconVersion4 As UInteger = 4UI
        ' One icon per window, so one number is enough.
        Private Const TrayIconId As UInteger = 1UI
        Private Const SmCxSmIcon As Integer = 49
        Private Const IconResourceVersion As UInteger = &H30000UI
        Private Const IdiApplication As Integer = 32512
        Private Const MsgfltAllow As UInteger = 1UI

        Friend Shared Function AddTrayIcon(hwnd As IntPtr, icon As IntPtr, toolTip As String) As Boolean
            Dim data As NOTIFYICONDATA = TrayData(hwnd, NifMessage Or NifIcon Or NifTip Or NifShowTip)
            data.uCallbackMessage = CUInt(TrayCallbackMessage)
            data.hIcon = icon
            data.szTip = toolTip
            If Not Shell_NotifyIcon(NimAdd, data) Then Return False
            data.uVersion = NotifyIconVersion4
            Return Shell_NotifyIcon(NimSetVersion, data)
        End Function

        Friend Shared Function ModifyTrayIcon(hwnd As IntPtr, icon As IntPtr, toolTip As String) As Boolean
            Dim data As NOTIFYICONDATA = TrayData(hwnd, NifIcon Or NifTip Or NifShowTip)
            data.hIcon = icon
            data.szTip = toolTip
            Return Shell_NotifyIcon(NimModify, data)
        End Function

        Friend Shared Function DeleteTrayIcon(hwnd As IntPtr) As Boolean
            Dim data As NOTIFYICONDATA = TrayData(hwnd, 0UI)
            Return Shell_NotifyIcon(NimDelete, data)
        End Function

        Friend Shared Function ShowTrayBalloon(hwnd As IntPtr, title As String, text As String,
                                               picture As BalloonPicture) As Boolean
            ' NIF_SHOWTIP stays set, or the icon loses its tooltip.
            Dim data As NOTIFYICONDATA = TrayData(hwnd, NifInfo Or NifShowTip)
            data.szInfoTitle = title
            data.szInfo = text
            data.dwInfoFlags = CUInt(picture)
            Return Shell_NotifyIcon(NimModify, data)
        End Function

        ''' <summary>The side in pixels of the picture the notification area draws.</summary>
        Friend Shared Function SmallIconSide() As Integer
            Return Math.Max(16, GetSystemMetrics(SmCxSmIcon))
        End Function

        ''' <summary>An icon handle from one picture of an .ico file; the caller destroys it. Zero when Windows
        ''' cannot read the picture.</summary>
        Friend Shared Function CreateIcon(ico As Byte(), offset As Integer, length As Integer, side As Integer) As IntPtr
            Dim picture(length - 1) As Byte
            Array.Copy(ico, offset, picture, 0, length)
            Return CreateIconFromResourceEx(picture, CUInt(length), True, IconResourceVersion, side, side, 0UI)
        End Function

        ''' <summary>The small icon of this program's exe, else the Windows icon of a program; the caller
        ''' destroys it.</summary>
        Friend Shared Function ProgramIcon() As IntPtr
            Dim path As String = Environment.ProcessPath
            If Not String.IsNullOrEmpty(path) Then
                Dim large As IntPtr = IntPtr.Zero
                Dim small As IntPtr = IntPtr.Zero
                ExtractIconEx(path, 0, large, small, 1UI)
                DestroyIconHandle(large)
                If small <> IntPtr.Zero Then Return small
            End If
            Return CopyIcon(LoadIcon(IntPtr.Zero, New IntPtr(IdiApplication)))
        End Function

        Friend Shared Sub DestroyIconHandle(icon As IntPtr)
            If icon <> IntPtr.Zero Then DestroyIcon(icon)
        End Sub

        ''' <summary>The message a new taskbar broadcasts (Explorer started again), let through to this window
        ''' even when the program runs elevated.</summary>
        Friend Shared Function ListenForNewTaskbar(hwnd As IntPtr) As Integer
            Dim message As UInteger = RegisterWindowMessage("TaskbarCreated")
            If message <> 0UI Then ChangeWindowMessageFilterEx(hwnd, message, MsgfltAllow, IntPtr.Zero)
            Return CInt(message)
        End Function

        Friend Shared Sub BringToForeground(hwnd As IntPtr)
            If hwnd <> IntPtr.Zero Then SetForegroundWindow(hwnd)
        End Sub

        Private Shared Function TrayData(hwnd As IntPtr, flags As UInteger) As NOTIFYICONDATA
            Return New NOTIFYICONDATA With {
                .cbSize = CUInt(Marshal.SizeOf(Of NOTIFYICONDATA)()),
                .hWnd = hwnd,
                .uID = TrayIconId,
                .uFlags = flags,
                .szTip = "",
                .szInfo = "",
                .szInfoTitle = ""
            }
        End Function

        <StructLayout(LayoutKind.Sequential, CharSet:=CharSet.Unicode)>
        Private Structure NOTIFYICONDATA
            Public cbSize As UInteger
            Public hWnd As IntPtr
            Public uID As UInteger
            Public uFlags As UInteger
            Public uCallbackMessage As UInteger
            Public hIcon As IntPtr
            <MarshalAs(UnmanagedType.ByValTStr, SizeConst:=128)>
            Public szTip As String
            Public dwState As UInteger
            Public dwStateMask As UInteger
            <MarshalAs(UnmanagedType.ByValTStr, SizeConst:=256)>
            Public szInfo As String
            ' Shares its place with uTimeout.
            Public uVersion As UInteger
            <MarshalAs(UnmanagedType.ByValTStr, SizeConst:=64)>
            Public szInfoTitle As String
            Public dwInfoFlags As UInteger
            Public guidItem As Guid
            Public hBalloonIcon As IntPtr
        End Structure

        <DllImport("shell32.dll", EntryPoint:="Shell_NotifyIconW", CharSet:=CharSet.Unicode)>
        Private Shared Function Shell_NotifyIcon(dwMessage As UInteger, ByRef lpData As NOTIFYICONDATA) As Boolean
        End Function

        <DllImport("shell32.dll", EntryPoint:="ExtractIconExW", CharSet:=CharSet.Unicode)>
        Private Shared Function ExtractIconEx(lpszFile As String, nIconIndex As Integer, ByRef phiconLarge As IntPtr,
                                              ByRef phiconSmall As IntPtr, nIcons As UInteger) As UInteger
        End Function

        <DllImport("user32.dll", SetLastError:=True)>
        Private Shared Function CreateIconFromResourceEx(presbits As Byte(), dwResSize As UInteger,
                                                         <MarshalAs(UnmanagedType.Bool)> fIcon As Boolean,
                                                         dwVer As UInteger, cxDesired As Integer,
                                                         cyDesired As Integer, flags As UInteger) As IntPtr
        End Function

        <DllImport("user32.dll", EntryPoint:="LoadIconW")>
        Private Shared Function LoadIcon(hInstance As IntPtr, lpIconName As IntPtr) As IntPtr
        End Function

        <DllImport("user32.dll")>
        Private Shared Function CopyIcon(hIcon As IntPtr) As IntPtr
        End Function

        <DllImport("user32.dll")>
        Private Shared Function DestroyIcon(hIcon As IntPtr) As Boolean
        End Function

        <DllImport("user32.dll")>
        Private Shared Function GetSystemMetrics(nIndex As Integer) As Integer
        End Function

        <DllImport("user32.dll", EntryPoint:="RegisterWindowMessageW", CharSet:=CharSet.Unicode)>
        Private Shared Function RegisterWindowMessage(lpString As String) As UInteger
        End Function

        <DllImport("user32.dll")>
        Private Shared Function ChangeWindowMessageFilterEx(hwnd As IntPtr, message As UInteger, action As UInteger,
                                                            changeInfo As IntPtr) As Boolean
        End Function

        <DllImport("user32.dll")>
        Private Shared Function SetForegroundWindow(hWnd As IntPtr) As Boolean
        End Function

    End Class

End Namespace
