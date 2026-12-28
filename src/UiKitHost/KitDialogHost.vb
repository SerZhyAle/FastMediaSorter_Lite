#If Not NETFRAMEWORK Then
Option Strict On

Imports System.IO
Imports System.Runtime.InteropServices
Imports System.Threading
Imports System.Windows.Forms
Imports System.Windows.Media
Imports System.Windows.Media.Imaging
Imports Sza.UiKit.Dialogs
Imports Sza.UiKit.Model

''' <summary>Shows a kit dialog owned by a WinForms window from any thread.</summary>
Friend NotInheritable Class KitDialogHost

    Private Const GaRoot As UInteger = 2UI
    Private Const GwlExStyle As Integer = -20
    Private Const WsExTopMost As Integer = &H8
    Private Const SwRestore As Integer = 9
    Private Const SwpRestack As UInteger = &H13UI
    Private Shared ReadOnly HwndTopMost As New IntPtr(-1)
    Private Shared ReadOnly HwndNoTopMost As New IntPtr(-2)

    Friend Shared Property UiContext As SynchronizationContext

    Private Sub New()
    End Sub

    Private Shared Function IsNativeTopMost(hwnd As IntPtr) As Boolean
        If hwnd = IntPtr.Zero Then Return False
        Return (GetWindowLong(hwnd, GwlExStyle) And WsExTopMost) <> 0
    End Function

    ''' <summary>Decides whether a window needs a topmost z-order pulse to break through foreground-lock
    ''' suppression and whether it should return to the non-topmost band afterward.</summary>
    Friend Shared Sub ResolveForegroundPulse(targetHwnd As IntPtr, foregroundHwnd As IntPtr,
                                             keepTopMost As Boolean, currentlyTopMost As Boolean,
                                             ByRef needsPulse As Boolean, ByRef restoreNonTopMost As Boolean)
        needsPulse = targetHwnd <> IntPtr.Zero AndAlso foregroundHwnd <> targetHwnd
        restoreNonTopMost = needsPulse AndAlso Not (keepTopMost OrElse currentlyTopMost)
    End Sub

    ''' <summary>Raises a native window inside its current z-order band without activating it.</summary>
    Friend Shared Sub RaiseHandleInZOrder(hwnd As IntPtr, Optional keepTopMost As Boolean = False)
        If hwnd = IntPtr.Zero Then Return
        Try
            Dim currentlyTopMost As Boolean = IsNativeTopMost(hwnd)
            SetWindowPos(hwnd, HwndTopMost, 0, 0, 0, 0, SwpRestack)
            If Not (keepTopMost OrElse currentlyTopMost) Then
                SetWindowPos(hwnd, HwndNoTopMost, 0, 0, 0, 0, SwpRestack)
            End If
        Catch
        End Try
    End Sub

    ''' <summary>Restores a minimized window and raises it to the foreground, pulsing topmost only when
    ''' Windows keeps another window in front and restoring the non-topmost band unless pinned.</summary>
    Friend Shared Sub BringHandleToForeground(hwnd As IntPtr, Optional keepTopMost As Boolean = False)
        If hwnd = IntPtr.Zero Then Return
        Try
            If IsIconic(hwnd) Then ShowWindow(hwnd, SwRestore)
            Dim currentlyTopMost As Boolean = IsNativeTopMost(hwnd)
            BringWindowToTop(hwnd)
            SetForegroundWindow(hwnd)
            Dim needsPulse As Boolean = False
            Dim restoreNonTopMost As Boolean = False
            ResolveForegroundPulse(hwnd, GetForegroundWindow(), keepTopMost, currentlyTopMost, needsPulse, restoreNonTopMost)
            If needsPulse Then
                SetWindowPos(hwnd, HwndTopMost, 0, 0, 0, 0, SwpRestack)
                If restoreNonTopMost Then
                    SetWindowPos(hwnd, HwndNoTopMost, 0, 0, 0, 0, SwpRestack)
                End If
                BringWindowToTop(hwnd)
                SetForegroundWindow(hwnd)
            End If
        Catch
        End Try
    End Sub

    ''' <summary>Gives the kit its QR encoder. Called by KitWindows.EnsureApp, not by a type initializer: a frame
    ''' opened through KitDialogs or a page session never touches this class and would draw no code.</summary>
    Friend Shared Sub InstallQrProvider()
        KitDialogs.QrProvider = AddressOf RenderQrImage
    End Sub

    Private Shared Function RenderQrImage(text As String, edge As Integer) As ImageSource
        If String.IsNullOrEmpty(text) Then Return Nothing
        Dim pixelsPerModule As Integer = Math.Max(1, edge \ 41)
        Using generator As New QRCoder.QRCodeGenerator()
            Using data = generator.CreateQrCode(text, QRCoder.QRCodeGenerator.ECCLevel.M)
                Using png As New QRCoder.PngByteQRCode(data)
                    Dim bytes As Byte() = png.GetGraphic(pixelsPerModule)
                    Using ms As New MemoryStream(bytes)
                        Return LoadFrozen(ms)
                    End Using
                End Using
            End Using
        End Using
    End Function

    ''' <summary>A WinForms picture as the frozen WPF picture HandOverDialog.QrImage returns; Nothing stays
    ''' Nothing. The caller keeps ownership of the source image.</summary>
    Friend Shared Function ToImageSource(image As System.Drawing.Image) As ImageSource
        If image Is Nothing Then Return Nothing
        Using ms As New MemoryStream()
            image.Save(ms, System.Drawing.Imaging.ImageFormat.Png)
            ms.Position = 0
            Return LoadFrozen(ms)
        End Using
    End Function

    Private Shared Function LoadFrozen(stream As Stream) As ImageSource
        Dim bmp As New BitmapImage()
        bmp.BeginInit()
        bmp.CacheOption = BitmapCacheOption.OnLoad
        bmp.StreamSource = stream
        bmp.EndInit()
        bmp.Freeze()
        Return bmp
    End Function

    ''' <summary>Shows a kit dialog owned by a WinForms window from any thread. owner = Nothing or a window
    ''' without a handle = ownerless. Calls KitWindows.EnsureApp first.</summary>
    Friend Shared Function Show(owner As IWin32Window, spec As DialogSpec) As DialogOutcome
        If spec Is Nothing Then Throw New ArgumentNullException(NameOf(spec))

        Dim cur = SynchronizationContext.Current
        If TypeOf cur Is WindowsFormsSynchronizationContext Then
            If UiContext Is Nothing Then UiContext = cur
            Return ShowOnUiThread(owner, spec)
        End If

        Dim targetContext = UiContext
        If targetContext Is Nothing Then
            If Thread.CurrentThread.GetApartmentState() = ApartmentState.STA Then
                Return ShowOnUiThread(owner, spec)
            End If
            Throw New InvalidOperationException("KitDialogHost.Show called off the UI thread before UiContext was established for dialog '" & spec.Id & "'.")
        End If

        Dim outcome As DialogOutcome = Nothing
        Dim capturedError As Exception = Nothing
        targetContext.Send(
            Sub(unused)
                Try
                    outcome = ShowOnUiThread(owner, spec)
                Catch ex As Exception
                    capturedError = ex
                End Try
            End Sub, Nothing)
        If capturedError IsNot Nothing Then Throw capturedError
        Return outcome
    End Function

    ''' <summary>Shows a modal kit dialog bounded by <paramref name="timeoutMs"/> (when positive) and optional
    ''' cancellation. When the timer expires or <paramref name="ct"/> is cancelled, the matching kit window is
    ''' closed cleanly on the UI thread; <paramref name="timedOut"/> is True when the timeout closed it.</summary>
    Friend Shared Function ShowWithTimeout(owner As IWin32Window, spec As DialogSpec, timeoutMs As Integer,
                                           ByRef timedOut As Boolean, Optional ct As CancellationToken = Nothing,
                                           Optional bringToForeground As Boolean = False) As DialogOutcome
        If spec Is Nothing Then Throw New ArgumentNullException(NameOf(spec))
        timedOut = False
        If ct.IsCancellationRequested Then Return Nothing
        If timeoutMs <= 0 AndAlso Not ct.CanBeCanceled AndAlso Not bringToForeground Then Return Show(owner, spec)

        Dim cur = SynchronizationContext.Current
        If TypeOf cur Is WindowsFormsSynchronizationContext Then
            If UiContext Is Nothing Then UiContext = cur
            Return ShowOnUiThreadWithTimeout(owner, spec, timeoutMs, timedOut, ct, bringToForeground)
        End If

        Dim targetContext = UiContext
        If targetContext Is Nothing Then
            If Thread.CurrentThread.GetApartmentState() = ApartmentState.STA Then
                Return ShowOnUiThreadWithTimeout(owner, spec, timeoutMs, timedOut, ct, bringToForeground)
            End If
            Throw New InvalidOperationException("KitDialogHost.ShowWithTimeout called off the UI thread before UiContext was established for dialog '" & spec.Id & "'.")
        End If

        Dim outcome As DialogOutcome = Nothing
        Dim didTimeout As Boolean = False
        Dim capturedError As Exception = Nothing
        targetContext.Send(
            Sub(unused)
                Try
                    outcome = ShowOnUiThreadWithTimeout(owner, spec, timeoutMs, didTimeout, ct, bringToForeground)
                Catch ex As Exception
                    capturedError = ex
                End Try
            End Sub, Nothing)
        If capturedError IsNot Nothing Then Throw capturedError
        timedOut = didTimeout
        Return outcome
    End Function

    Private Shared Function ShowOnUiThread(owner As IWin32Window, spec As DialogSpec) As DialogOutcome
        KitWindows.EnsureApp()
        Dim handle As IntPtr = IntPtr.Zero
        If owner IsNot Nothing AndAlso owner.Handle <> IntPtr.Zero Then
            Dim root As IntPtr = GetAncestor(owner.Handle, GaRoot)
            handle = If(root <> IntPtr.Zero, root, owner.Handle)
        End If
        Return KitDialogs.Show(handle, spec)
    End Function

    Private Shared Function ShowOnUiThreadWithTimeout(owner As IWin32Window, spec As DialogSpec, timeoutMs As Integer,
                                                      ByRef timedOut As Boolean, ct As CancellationToken,
                                                      bringToForeground As Boolean) As DialogOutcome
        timedOut = False
        If ct.IsCancellationRequested Then Return Nothing
        KitWindows.EnsureApp()
        Dim handle As IntPtr = IntPtr.Zero
        If owner IsNot Nothing AndAlso owner.Handle <> IntPtr.Zero Then
            Dim root As IntPtr = GetAncestor(owner.Handle, GaRoot)
            handle = If(root <> IntPtr.Zero, root, owner.Handle)
        End If
        Dim ownerWasTopMost As Boolean = (handle <> IntPtr.Zero) AndAlso IsNativeTopMost(handle)

        Dim existing As New System.Collections.Generic.HashSet(Of System.Windows.Window)()
        Dim wpfApp As System.Windows.Application = System.Windows.Application.Current
        If wpfApp IsNot Nothing Then
            For Each obj As Object In wpfApp.Windows
                Dim w As System.Windows.Window = TryCast(obj, System.Windows.Window)
                If w IsNot Nothing Then existing.Add(w)
            Next
        End If

        Dim findDialog As Func(Of System.Windows.Window) =
            Function() As System.Windows.Window
                Dim app As System.Windows.Application = System.Windows.Application.Current
                If app Is Nothing Then Return Nothing
                For Each obj As Object In app.Windows
                    Dim w As System.Windows.Window = TryCast(obj, System.Windows.Window)
                    If w Is Nothing OrElse existing.Contains(w) Then Continue For
                    Dim autoId As String = System.Windows.Automation.AutomationProperties.GetAutomationId(w)
                    If String.Equals(autoId, spec.Id, StringComparison.Ordinal) Then Return w
                Next
                Return Nothing
            End Function

        Dim closeDialog As Action =
            Sub()
                Dim w As System.Windows.Window = findDialog()
                If w Is Nothing Then Return
                Try
                    w.Close()
                Catch
                End Try
            End Sub

        Dim didTimeout As Boolean = False
        Dim timer As System.Windows.Threading.DispatcherTimer = Nothing
        If timeoutMs > 0 Then
            timer = New System.Windows.Threading.DispatcherTimer(System.Windows.Threading.DispatcherPriority.Normal) With {
                .Interval = TimeSpan.FromMilliseconds(timeoutMs)}
            AddHandler timer.Tick,
                Sub(s, args)
                    timer.Stop()
                    didTimeout = True
                    closeDialog()
                End Sub
            timer.Start()
        End If

        Dim dispatcher As System.Windows.Threading.Dispatcher = System.Windows.Threading.Dispatcher.CurrentDispatcher
        Dim reg As CancellationTokenRegistration = Nothing
        If ct.CanBeCanceled Then
            reg = ct.Register(
                Sub()
                    Try
                        dispatcher.BeginInvoke(closeDialog)
                    Catch
                    End Try
                End Sub)
        End If

        If bringToForeground Then
            Dim raiseDialog As Action =
                Sub()
                    Dim w As System.Windows.Window = findDialog()
                    If w Is Nothing OrElse Not w.IsVisible Then Return
                    Dim dialogHwnd As IntPtr = New System.Windows.Interop.WindowInteropHelper(w).Handle
                    If dialogHwnd = IntPtr.Zero Then
                        w.Activate()
                        Return
                    End If
                    If GetForegroundWindow() <> dialogHwnd Then
                        If handle <> IntPtr.Zero Then RaiseHandleInZOrder(handle, keepTopMost:=ownerWasTopMost)
                        BringHandleToForeground(dialogHwnd, keepTopMost:=w.Topmost OrElse ownerWasTopMost)
                    End If
                    w.Activate()
                End Sub
            dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, raiseDialog)
        End If

        Try
            Return KitDialogs.Show(handle, spec)
        Finally
            If timer IsNot Nothing Then timer.Stop()
            reg.Dispose()
            timedOut = didTimeout
        End Try
    End Function

    <DllImport("user32.dll", ExactSpelling:=True)>
    Private Shared Function GetAncestor(hWnd As IntPtr, gaFlags As UInteger) As IntPtr
    End Function

    <DllImport("user32.dll", ExactSpelling:=True)>
    Private Shared Function GetForegroundWindow() As IntPtr
    End Function

    <DllImport("user32.dll", ExactSpelling:=True)>
    Private Shared Function SetForegroundWindow(hWnd As IntPtr) As <MarshalAs(UnmanagedType.Bool)> Boolean
    End Function

    <DllImport("user32.dll", ExactSpelling:=True)>
    Private Shared Function BringWindowToTop(hWnd As IntPtr) As <MarshalAs(UnmanagedType.Bool)> Boolean
    End Function

    <DllImport("user32.dll", ExactSpelling:=True)>
    Private Shared Function IsIconic(hWnd As IntPtr) As <MarshalAs(UnmanagedType.Bool)> Boolean
    End Function

    <DllImport("user32.dll", ExactSpelling:=True)>
    Private Shared Function ShowWindow(hWnd As IntPtr, nCmdShow As Integer) As <MarshalAs(UnmanagedType.Bool)> Boolean
    End Function

    <DllImport("user32.dll", EntryPoint:="GetWindowLongW", ExactSpelling:=True)>
    Private Shared Function GetWindowLong(hWnd As IntPtr, nIndex As Integer) As Integer
    End Function

    <DllImport("user32.dll", ExactSpelling:=True, SetLastError:=True)>
    Private Shared Function SetWindowPos(hWnd As IntPtr, hWndInsertAfter As IntPtr,
                                         x As Integer, y As Integer, cx As Integer, cy As Integer,
                                         uFlags As UInteger) As <MarshalAs(UnmanagedType.Bool)> Boolean
    End Function

End Class
#End If
