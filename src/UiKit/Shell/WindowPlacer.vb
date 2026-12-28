Imports System.Windows
Imports System.Windows.Interop
Imports System.Windows.Threading
Imports Sza.UiKit.Host
Imports Sza.UiKit.Model

Namespace Shell

    ''' <summary>Places one KitWindow in device pixels and remembers where it is.</summary>
    Friend NotInheritable Class WindowPlacer

        Private ReadOnly _window As KitWindow
        Private ReadOnly _host As IKitHost
        Private ReadOnly _saveTimer As DispatcherTimer
        Private _saveDelay As TimeSpan = TimeSpan.FromSeconds(1)
        Private _tracking As Boolean
        Private _lastNormalRect As Int32Rect = Int32Rect.Empty

        Friend Sub New(window As KitWindow, host As IKitHost)
            If window Is Nothing Then Throw New ArgumentNullException(NameOf(window))
            If host Is Nothing Then Throw New ArgumentNullException(NameOf(host))
            _window = window
            _host = host
            _saveTimer = New DispatcherTimer With {.Interval = _saveDelay}
            AddHandler _saveTimer.Tick, AddressOf OnSaveTimerTick
            Mover = AddressOf ShellNative.MoveWindow
            Reader = AddressOf ShellNative.WindowRect
            IsHeldByWindows = AddressOf ShellNative.IsMaximizedOrMinimized
        End Sub

        Friend Property SaveDelay As TimeSpan
            Get
                Return _saveDelay
            End Get
            Set(value As TimeSpan)
                _saveDelay = If(value < TimeSpan.Zero, TimeSpan.Zero, value)
                _saveTimer.Interval = _saveDelay
            End Set
        End Property

        Friend Property Mover As Action(Of IntPtr, Int32Rect)
        Friend Property Reader As Func(Of IntPtr, Int32Rect)
        Friend Property IsHeldByWindows As Func(Of IntPtr, Boolean)

        Friend Sub ApplyAtSourceInitialized()
            Dim hwnd As IntPtr = New WindowInteropHelper(_window).Handle
            If hwnd = IntPtr.Zero Then Return

            Dim key As String = _window.Spec.PlacementKey
            Dim maximize As Boolean = False
            If Not String.IsNullOrWhiteSpace(key) Then
                Dim p As KitPlacement = _host.LoadPlacement(key)
                If p IsNot Nothing AndAlso Not p.IsEmpty AndAlso p.Width > 0 AndAlso p.Height > 0 Then
                    Dim rect As New Int32Rect(p.Left, p.Top, p.Width, p.Height)
                    _lastNormalRect = rect
                    Mover.Invoke(hwnd, rect)
                    ' Read after the move: the window now reports the DPI of the monitor it was stored on.
                    If Not IsBelowMinimum(_window.Spec, _host.Metrics().Factor, ShellNative.DpiScaleOf(hwnd),
                                          rect, ShellNative.WorkAreaOf(hwnd)) Then
                        If p.Maximized Then
                            _window.WindowState = WindowState.Maximized
                        End If
                        Return
                    End If
                    maximize = p.Maximized
                End If
            End If

            Dim ownerHwnd As IntPtr = _window.OwnerHandle
            Dim refHwnd As IntPtr = If(ownerHwnd <> IntPtr.Zero, ownerHwnd, hwnd)
            Dim workArea As Int32Rect = ShellNative.WorkAreaOf(refHwnd)
            Dim ownerRect As Int32Rect = If(ownerHwnd <> IntPtr.Zero, Reader.Invoke(ownerHwnd), Int32Rect.Empty)
            If ownerRect.IsEmpty OrElse ownerRect.Width <= 0 OrElse ownerRect.Height <= 0 Then
                ownerRect = workArea
            End If
            Dim dpiScale As Double = ShellNative.DpiScaleOf(refHwnd)
            Dim defRect As Int32Rect = DefaultRect(_window.Spec, _host.Metrics().Factor, dpiScale, ownerRect, workArea)
            _lastNormalRect = defRect
            Mover.Invoke(hwnd, defRect)
            If maximize Then _window.WindowState = WindowState.Maximized
        End Sub

        ''' <summary>A stored size under the window's minimum cannot have been chosen at this scale: it was
        ''' saved at a lower one, and restoring it would leave the window at its minimum (FMSWIN-1129).
        ''' The minimum is cut to the work area; 2 px absorb rounding.</summary>
        Friend Shared Function IsBelowMinimum(spec As WindowSpec, factor As Double, dpiScale As Double,
                                              stored As Int32Rect, workArea As Int32Rect) As Boolean
            If spec Is Nothing Then Throw New ArgumentNullException(NameOf(spec))
            Dim scale As Double = If(dpiScale > 0.0, dpiScale, 1.0)
            Dim logicalWork As New Size(Math.Max(0.0, workArea.Width / scale), Math.Max(0.0, workArea.Height / scale))
            Dim clamped As Size = ShellRules.ClampMinSize(spec, factor, logicalWork)
            Dim minW As Double = clamped.Width * scale
            Dim minH As Double = clamped.Height * scale
            If workArea.Width > 0 Then minW = Math.Min(minW, workArea.Width)
            If workArea.Height > 0 Then minH = Math.Min(minH, workArea.Height)
            Return stored.Width < minW - 2.0 OrElse stored.Height < minH - 2.0
        End Function

        Friend Sub Track()
            If _tracking Then Return
            _tracking = True
            CaptureNormalRect()
            AddHandler _window.LocationChanged, AddressOf OnGeometryChanged
            AddHandler _window.SizeChanged, AddressOf OnGeometryChanged
            AddHandler _window.StateChanged, AddressOf OnGeometryChanged
        End Sub

        Friend Sub StopTracking()
            _saveTimer.Stop()
            If Not _tracking Then Return
            _tracking = False
            RemoveHandler _window.LocationChanged, AddressOf OnGeometryChanged
            RemoveHandler _window.SizeChanged, AddressOf OnGeometryChanged
            RemoveHandler _window.StateChanged, AddressOf OnGeometryChanged
        End Sub

        Friend Sub SaveNow()
            _saveTimer.Stop()
            Dim key As String = _window.Spec.PlacementKey
            If String.IsNullOrWhiteSpace(key) Then Return

            If _window.WindowState = WindowState.Normal Then
                CaptureNormalRect()
            End If
            If _lastNormalRect.IsEmpty OrElse _lastNormalRect.Width <= 0 OrElse _lastNormalRect.Height <= 0 Then Return

            _host.SavePlacement(key, New KitPlacement With {
                .IsEmpty = False,
                .Left = _lastNormalRect.X,
                .Top = _lastNormalRect.Y,
                .Width = _lastNormalRect.Width,
                .Height = _lastNormalRect.Height,
                .Maximized = (_window.WindowState = WindowState.Maximized)
            })
        End Sub

        Friend Sub ClampToWorkArea()
            Dim hwnd As IntPtr = New WindowInteropHelper(_window).Handle
            If hwnd = IntPtr.Zero OrElse _window.WindowState <> WindowState.Normal Then Return
            Dim current As Int32Rect = Reader.Invoke(hwnd)
            If current.IsEmpty OrElse current.Width <= 0 OrElse current.Height <= 0 Then Return
            Dim work As Int32Rect = ShellNative.WorkAreaOf(hwnd)
            If work.IsEmpty OrElse work.Width <= 0 OrElse work.Height <= 0 Then Return

            Dim w As Integer = Math.Min(current.Width, work.Width)
            Dim h As Integer = Math.Min(current.Height, work.Height)
            Dim x As Integer = Math.Max(work.X, Math.Min(current.X, work.X + work.Width - w))
            Dim y As Integer = Math.Max(work.Y, Math.Min(current.Y, work.Y + work.Height - h))
            If x <> current.X OrElse y <> current.Y OrElse w <> current.Width OrElse h <> current.Height Then
                Dim clamped As New Int32Rect(x, y, w, h)
                _lastNormalRect = clamped
                Mover.Invoke(hwnd, clamped)
            End If
        End Sub

        Friend Shared Function DefaultRect(spec As WindowSpec, factor As Double, dpiScale As Double,
                                           ownerRect As Int32Rect, workArea As Int32Rect) As Int32Rect
            If spec Is Nothing Then Throw New ArgumentNullException(NameOf(spec))
            Dim scale As Double = If(dpiScale > 0.0, dpiScale, 1.0)
            Dim logicalWork As New Size(workArea.Width / scale, workArea.Height / scale)
            Dim logicalSize As Size = ShellRules.DefaultSize(spec, factor, logicalWork)

            Dim pxW As Integer = Math.Max(1, CInt(Math.Round(logicalSize.Width * scale)))
            Dim pxH As Integer = Math.Max(1, CInt(Math.Round(logicalSize.Height * scale)))
            If workArea.Width > 0 AndAlso pxW > workArea.Width Then pxW = workArea.Width
            If workArea.Height > 0 AndAlso pxH > workArea.Height Then pxH = workArea.Height

            Dim refRect As Int32Rect = If(ownerRect.Width > 0 AndAlso ownerRect.Height > 0, ownerRect, workArea)
            Dim x As Integer = refRect.X + (refRect.Width - pxW) \ 2
            Dim y As Integer = refRect.Y + (refRect.Height - pxH) \ 2

            If workArea.Width > 0 Then
                x = Math.Max(workArea.X, Math.Min(x, workArea.X + workArea.Width - pxW))
            End If
            If workArea.Height > 0 Then
                y = Math.Max(workArea.Y, Math.Min(y, workArea.Y + workArea.Height - pxH))
            End If

            Return New Int32Rect(x, y, pxW, pxH)
        End Function

        Private Sub CaptureNormalRect()
            If _window.WindowState <> WindowState.Normal Then Return
            Dim hwnd As IntPtr = New WindowInteropHelper(_window).Handle
            If hwnd = IntPtr.Zero OrElse IsHeldByWindows.Invoke(hwnd) Then Return
            Dim rect As Int32Rect = Reader.Invoke(hwnd)
            If Not rect.IsEmpty AndAlso rect.Width > 0 AndAlso rect.Height > 0 Then
                _lastNormalRect = rect
            End If
        End Sub

        Private Sub OnGeometryChanged(sender As Object, e As EventArgs)
            If _window.WindowState = WindowState.Normal Then
                CaptureNormalRect()
            End If
            If String.IsNullOrWhiteSpace(_window.Spec.PlacementKey) Then Return
            _saveTimer.Stop()
            _saveTimer.Interval = _saveDelay
            _saveTimer.Start()
        End Sub

        Private Sub OnSaveTimerTick(sender As Object, e As EventArgs)
            _saveTimer.Stop()
            SaveNow()
        End Sub

    End Class

End Namespace
