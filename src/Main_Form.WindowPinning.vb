Option Strict On

Imports System.Drawing
Imports System.Runtime.InteropServices
Imports System.Windows.Forms

' The "keep on top" z-order band, in one place.
'
' WHY THIS FILE EXISTS: Windows keeps an owned window above its owner only INSIDE
' one z-order band. "Поверх всех окон" moves the viewer into the topmost band,
' while a window created afterwards is born in the normal band - so Show(Me) /
' ShowDialog(Me) is not enough, and the settings window (or any other window the
' viewer opens) waits behind the pinned viewer where nobody can see it. On a modal
' one that looks exactly like the app froze. The same trap has now been walked into
' from three different call sites, so the rule lives here instead of being
' rediscovered per window:
'
'   * every window the viewer opens joins the viewer's band right before it is
'     shown (PinToViewerBand),
'   * toggling the checkbox re-applies the band to whatever is already open
'     (SyncPinnedWindowsWithViewer),
'   * and the whole set is dropped together while an external window - installer,
'     mail editor, browser - has to be visible (SuspendAlwaysOnTop / Resume),
'   * or for as long as the settings window is open, because what it launches may
'     live in another process and no band of ours can reach it (HoldAlwaysOnTop /
'     Release).
'
' Native dialogs (MessageBox, the file/folder pickers) cannot carry the flag; they
' get an explicit owner instead, which is what puts them above their owner.
Partial Public Class Main_Form

    Private Const Pin_Gwl_ExStyle As Integer = -20
    Private Const Pin_Ws_Ex_TopMost As Integer = &H8
    Private Const Pin_Swp_Band As UInteger = &H13UI
    Private Shared ReadOnly Pin_Hwnd_TopMost As New IntPtr(-1)
    Private Shared ReadOnly Pin_Hwnd_NoTopMost As New IntPtr(-2)

    <DllImport("user32.dll", EntryPoint:="SetWindowPos", SetLastError:=True)>
    Private Shared Function PinSetWindowPos(hWnd As IntPtr, hWndInsertAfter As IntPtr,
                                            x As Integer, y As Integer, cx As Integer, cy As Integer,
                                            uFlags As UInteger) As Boolean
    End Function

    <DllImport("user32.dll", EntryPoint:="GetWindowLong")>
    Private Shared Function PinGetWindowLong(hWnd As IntPtr, nIndex As Integer) As Integer
    End Function

    ''' <summary>Whether the native Win32 window currently carries WS_EX_TOPMOST.</summary>
    Friend Shared Function IsWindowNativeTopMost(handle As IntPtr) As Boolean
        If handle = IntPtr.Zero Then Return False
        Return (PinGetWindowLong(handle, Pin_Gwl_ExStyle) And Pin_Ws_Ex_TopMost) <> 0
    End Function

    ''' <summary>Puts a window the viewer opens into the viewer's z-order band without activating it.
    ''' Call it right before Show/ShowDialog - a window shown first and pinned later
    ''' still flashes behind the viewer for a frame.</summary>
    Friend Sub PinToViewerBand(child As Form)
        If child Is Nothing OrElse child.IsDisposed Then Return
        Try
            Dim targetTopMost As Boolean = Me.TopMost
            If Not child.IsHandleCreated Then
                child.TopMost = targetTopMost
                Return
            End If
            ' Form.TopMost setter calls SetWindowPos without SWP_NOACTIVATE, which steals foreground
            ' focus from Settings when applied to a handle-created no-activate panel. Inspect and
            ' update WS_EX_TOPMOST natively with SWP_NOACTIVATE instead.
            If IsWindowNativeTopMost(child.Handle) = targetTopMost Then Return
            PinSetWindowPos(child.Handle, If(targetTopMost, Pin_Hwnd_TopMost, Pin_Hwnd_NoTopMost),
                            0, 0, 0, 0, Pin_Swp_Band)
        Catch ex As Exception
            AppFileLogger.LogException("Main_Form pin child window", ex)
        End Try
    End Sub

    ''' <summary>Places a window opened by the viewer on the viewer's current monitor.
    '''
    ''' Window coordinates are global to the virtual desktop.  Therefore a remembered
    ''' editor/panel rectangle can be perfectly valid while still being on another
    ''' monitor; FormStartPosition also falls back to the primary monitor before the
    ''' child has an owner.  Centre after the owner has been assigned instead.
    ''' </summary>
    Friend Sub PositionChildOnViewerMonitor(child As Form)
        If child Is Nothing OrElse child.IsDisposed Then Return
        Try
            Dim workArea As Rectangle = Screen.FromControl(Me).WorkingArea
            Dim width As Integer = Math.Min(child.Width, workArea.Width)
            Dim height As Integer = Math.Min(child.Height, workArea.Height)
            If width <> child.Width OrElse height <> child.Height Then
                child.Size = New Size(width, height)
            End If

            child.Location = New Point(
                workArea.Left + Math.Max(0, (workArea.Width - child.Width) \ 2),
                workArea.Top + Math.Max(0, (workArea.Height - child.Height) \ 2))
        Catch ex As Exception
            AppFileLogger.LogException("Main_Form position child window", ex)
        End Try
    End Sub

    ''' <summary>Optional hook wired by the modern host so toggling TopMost also moves open kit windows.</summary>
    Friend Shared SyncKitTopMost As Action(Of IWin32Window, Boolean)

    ''' <summary>Mirrors the viewer's band onto every window already open, so
    ''' switching "поверх всех окон" on or off also moves the open settings /
    ''' thumbnail window instead of leaving it in the wrong band.</summary>
    Friend Sub SyncPinnedWindowsWithViewer()
        Try
            ' Setting TopMost only calls SetWindowPos - it neither recreates the
            ' handle nor touches OpenForms, so iterating it directly is safe.
            For Each opened As Form In Application.OpenForms
                If opened IsNot Me Then PinToViewerBand(opened)
            Next
            If Me.IsHandleCreated AndAlso SyncKitTopMost IsNot Nothing Then
                SyncKitTopMost.Invoke(Me, Me.TopMost)
            End If
        Catch ex As Exception
            AppFileLogger.LogException("Main_Form sync pinned windows", ex)
        End Try
    End Sub

    ''' <summary>Drops the pinned band on the viewer AND on every window it opened,
    ''' so something we launched outside the app is not covered by it. Returns True
    ''' when there was anything to drop - feed that value back to
    ''' <see cref="ResumeAlwaysOnTop"/>. The checkbox itself is left alone: this is a
    ''' temporary suspension, not a change of the user's setting.</summary>
    Friend Function SuspendAlwaysOnTop() As Boolean
        If Not Me.TopMost Then Return False
        Me.TopMost = False
        SyncPinnedWindowsWithViewer()
        Return True
    End Function

    ''' <summary>Restores what <see cref="SuspendAlwaysOnTop"/> dropped. It restores
    ''' the checkbox, not the snapshot: the user may have switched "поверх всех окон"
    ''' off while the external window was up, and that choice outranks ours.</summary>
    Friend Sub ResumeAlwaysOnTop(wasPinned As Boolean)
        If Not wasPinned Then Return
        ApplyAlwaysOnTop()
    End Sub

    Private is_Always_On_Top_Held As Boolean

    ''' <summary>Puts the viewer and everything it opened into the band due now: the
    ''' checkbox, unless <see cref="HoldAlwaysOnTop"/> is in force.</summary>
    Friend Sub ApplyAlwaysOnTop()
        Me.TopMost = chkbox_Top_Most.Checked AndAlso Not is_Always_On_Top_Held
        SyncPinnedWindowsWithViewer()
    End Sub

    ''' <summary>Switches "поверх всех окон" off until <see cref="ReleaseAlwaysOnTop"/>:
    ''' neither the checkbox nor a nested suspension pins the viewer in between. For the
    ''' settings window, which starts other programs (the Share Manager, the exchange
    ''' server window, a browser) - they would open behind a pinned viewer, unnoticed.
    ''' The checkbox itself is left alone. A second hold changes nothing.</summary>
    Friend Sub HoldAlwaysOnTop()
        If is_Always_On_Top_Held Then Return
        SuspendAlwaysOnTop()
        is_Always_On_Top_Held = True
    End Sub

    ''' <summary>Ends <see cref="HoldAlwaysOnTop"/>: the viewer returns to what the
    ''' checkbox says now.</summary>
    Friend Sub ReleaseAlwaysOnTop()
        If Not is_Always_On_Top_Held Then Return
        is_Always_On_Top_Held = False
        If Not Me.IsDisposed AndAlso chkbox_Top_Most.Checked Then ApplyAlwaysOnTop()
    End Sub

End Class
