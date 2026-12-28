#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System
Imports System.Diagnostics
Imports System.Drawing
Imports System.Drawing.Drawing2D
Imports System.Drawing.Imaging
Imports System.Threading
Imports System.Windows.Forms
Imports Microsoft.Win32

''' <summary>
''' Desktop live wallpaper host window rendering WAVE-PARTICLES 0.16 behind desktop icons
''' (Progman/WorkerW on Win10/11 23H2 and Win11 24H2+) with a double-buffered GDI+ loop,
''' Energy Saver/animation-effects/lock/occlusion pause, display-change resize, tray icon,
''' and live 13-language settings dialog. Mainline only.
''' </summary>
Friend NotInheritable Class WallpaperHostForm
    Inherits Form

    Private Const ActiveFrameIntervalMs As Integer = 16
    Private Const HoldPollIntervalMs As Integer = 250
    Private Const SystemPollIntervalMs As Long = 1000
    Private Const WsExToolWindow As Integer = &H80
    Private Const WsExNoActivate As Integer = &H8000000

    Private _settings As WallpaperSettings
    Private _resolvedProfile As WaveParticlesProfile
    Private _placement As WorkerWPlacement
    Private _virtualBounds As Rectangle

    Private _buffer As Bitmap
    Private _session As WaveParticlesSession
    Private _pen As Pen
    Private _fill As SolidBrush
    Private _presentAttrs As ImageAttributes
    Private ReadOnly _presentMatrix As New ColorMatrix()

    Private _lastTicks As Long = -1
    Private _stillRendered As Boolean
    Private _userPaused As Boolean
    Private _sessionLocked As Boolean
    Private _stopRequested As Boolean
    Private _allowClose As Boolean
    Private _systemAnimEnabled As Boolean = True
    Private _systemUsesLight As Boolean
    Private _systemPollAtMs As Long = Long.MinValue

    Private WithEvents _frameTimer As New System.Windows.Forms.Timer() With {.Interval = ActiveFrameIntervalMs}
    Private _trayIcon As NotifyIcon
    Private _trayMenu As ContextMenuStrip
    Private _settingsMenuItem As ToolStripMenuItem
    Private _pauseMenuItem As ToolStripMenuItem
    Private _stopDisableMenuItem As ToolStripMenuItem
    Private _appIcon As Icon
    Private _settingsForm As WallpaperSettingsForm

    Private _stopEvent As EventWaitHandle
    Private _reloadEvent As EventWaitHandle

    Friend Sub New()
        Name = "WallpaperHostForm"
        FormBorderStyle = FormBorderStyle.None
        ShowInTaskbar = False
        StartPosition = FormStartPosition.Manual
        DoubleBuffered = True
        SetStyle(ControlStyles.OptimizedDoubleBuffer Or ControlStyles.AllPaintingInWmPaint Or
                 ControlStyles.UserPaint Or ControlStyles.Opaque, True)
        UpdateStyles()

        _settings = WallpaperSettings.Load()
        _resolvedProfile = WallpaperSettings.ResolveProfile(_settings.ProfileMode, WallpaperDesktopHost.IsLowMemoryDevice())
        _systemAnimEnabled = WallpaperDesktopHost.ReadSystemAnimationsEnabled()
        _systemUsesLight = WallpaperDesktopHost.ReadSystemUsesLightTheme()
        _systemPollAtMs = Environment.TickCount64
        _virtualBounds = ResolveVirtualBounds()
        Bounds = _virtualBounds

        CreateIpcEvents()
        CreateTrayUi()

        AddHandler SystemEvents.DisplaySettingsChanged, AddressOf OnDisplaySettingsChanged
        AddHandler SystemEvents.UserPreferenceChanged, AddressOf OnUserPreferenceChanged
        AddHandler SystemEvents.SessionSwitch, AddressOf OnSessionSwitch
        AddHandler Localization.CodeChanged, AddressOf OnLanguageChanged
    End Sub

    Protected Overrides ReadOnly Property CreateParams As CreateParams
        Get
            Dim cp As CreateParams = MyBase.CreateParams
            cp.ExStyle = cp.ExStyle Or WsExToolWindow Or WsExNoActivate
            Return cp
        End Get
    End Property

    Protected Overrides ReadOnly Property ShowWithoutActivation As Boolean
        Get
            Return True
        End Get
    End Property

    Private Shared Function ResolveVirtualBounds() As Rectangle
        Dim virtualRect As Rectangle = SystemInformation.VirtualScreen
        If virtualRect.Width > 1 AndAlso virtualRect.Height > 1 Then Return virtualRect
        Dim primary As Screen = Screen.PrimaryScreen
        If primary IsNot Nothing AndAlso primary.Bounds.Width > 1 AndAlso primary.Bounds.Height > 1 Then
            Return primary.Bounds
        End If
        Return New Rectangle(0, 0, 1280, 720)
    End Function

    Private Sub CreateIpcEvents()
        Try
            Dim createdNew As Boolean = False
            _stopEvent = New EventWaitHandle(False, EventResetMode.AutoReset, WallpaperCli.WallpaperStopEventName, createdNew)
        Catch ex As Exception
            AppFileLogger.LogException("Wallpaper: create stop event failed", ex)
        End Try
        Try
            Dim createdNew As Boolean = False
            _reloadEvent = New EventWaitHandle(False, EventResetMode.AutoReset, WallpaperCli.WallpaperReloadEventName, createdNew)
        Catch ex As Exception
            AppFileLogger.LogException("Wallpaper: create reload event failed", ex)
        End Try
    End Sub

    Private Sub CreateTrayUi()
        _trayMenu = New ContextMenuStrip()
        _settingsMenuItem = New ToolStripMenuItem()
        AddHandler _settingsMenuItem.Click, Sub(sender, e) OpenSettingsDialog()
        _pauseMenuItem = New ToolStripMenuItem()
        AddHandler _pauseMenuItem.Click, Sub(sender, e) TogglePause()
        _stopDisableMenuItem = New ToolStripMenuItem()
        AddHandler _stopDisableMenuItem.Click, Sub(sender, e) StopAndDisable()

        _trayMenu.Items.Add(_settingsMenuItem)
        _trayMenu.Items.Add(_pauseMenuItem)
        _trayMenu.Items.Add(New ToolStripSeparator())
        _trayMenu.Items.Add(_stopDisableMenuItem)

        Try
            Dim exePath As String = WallpaperAutostart.CurrentExePath()
            If Not String.IsNullOrWhiteSpace(exePath) Then
                _appIcon = Icon.ExtractAssociatedIcon(exePath)
            End If
        Catch
            _appIcon = Nothing
        End Try

        _trayIcon = New NotifyIcon() With {
            .Icon = If(_appIcon, SystemIcons.Application),
            .ContextMenuStrip = _trayMenu,
            .Visible = True
        }
        AddHandler _trayIcon.DoubleClick, Sub(sender, e) OpenSettingsDialog()

        ApplyTrayLocalization()
    End Sub

    Private Sub ApplyTrayLocalization()
        If _trayMenu Is Nothing Then Return
        _trayMenu.RightToLeft = If(Localization.IsRightToLeft(), RightToLeft.Yes, RightToLeft.No)
        _settingsMenuItem.Text = Localization.T("Настройки обоев..")
        _pauseMenuItem.Text = If(_userPaused, Localization.T("Продолжить"), Localization.T("Пауза"))
        _stopDisableMenuItem.Text = Localization.T("Остановить и отключить")
        If _trayIcon IsNot Nothing Then
            Dim tip As String = Localization.T("Анимированные обои")
            _trayIcon.Text = If(tip.Length > 63, tip.Substring(0, 63), tip)
        End If
    End Sub

    Protected Overrides Sub OnLoad(e As EventArgs)
        MyBase.OnLoad(e)
        _virtualBounds = ResolveVirtualBounds()
        _placement = WallpaperDesktopHost.AttachBehindDesktopIcons(Handle, _virtualBounds)
        EnsureBufferAndSession(_virtualBounds.Size)
        RenderInitialState()
        _lastTicks = -1
        _frameTimer.Start()
    End Sub

    Protected Overrides Sub OnShown(e As EventArgs)
        MyBase.OnShown(e)
        WallpaperDesktopHost.ApplyPlacement(Handle, _placement, _virtualBounds)
        Invalidate()
    End Sub

    Protected Overrides Sub OnPaintBackground(e As PaintEventArgs)
        ' Double-buffered opaque surface; OnPaint fills the wash colour before presenting.
    End Sub

    Protected Overrides Sub OnPaint(e As PaintEventArgs)
        If _session Is Nothing OrElse _buffer Is Nothing Then
            e.Graphics.Clear(Color.FromArgb(WaveParticlesConstants.WashDarkChannel,
                                            WaveParticlesConstants.WashDarkChannel,
                                            WaveParticlesConstants.WashDarkChannel))
            Return
        End If
        ' Rule 15 & 16: present the accumulated buffer at opacity intensity over WashColour.
        e.Graphics.Clear(_session.WashColour)
        Dim intensity As Double = _session.Intensity
        If intensity <= 0.001R Then Return
        If intensity >= 0.999R Then
            e.Graphics.DrawImageUnscaled(_buffer, 0, 0)
            Return
        End If
        EnsurePresentAttrs()
        _presentMatrix.Matrix33 = CSng(intensity)
        _presentAttrs.SetColorMatrix(_presentMatrix)
        e.Graphics.DrawImage(_buffer,
                             New Rectangle(0, 0, _buffer.Width, _buffer.Height),
                             0, 0, _buffer.Width, _buffer.Height,
                             GraphicsUnit.Pixel, _presentAttrs)
    End Sub

    Private Sub EnsurePaintObjects()
        If _pen Is Nothing Then
            _pen = New Pen(Color.White, 1.0F) With {
                .StartCap = LineCap.Round,
                .EndCap = LineCap.Round,
                .LineJoin = LineJoin.Round
            }
        End If
        If _fill Is Nothing Then _fill = New SolidBrush(Color.White)
    End Sub

    Private Sub EnsurePresentAttrs()
        If _presentAttrs Is Nothing Then _presentAttrs = New ImageAttributes()
    End Sub

    Private Sub EnsureBufferAndSession(size As Size)
        Dim width As Integer = Math.Max(2, size.Width)
        Dim height As Integer = Math.Max(2, size.Height)
        If _buffer IsNot Nothing AndAlso _session IsNot Nothing AndAlso
           _buffer.Width = width AndAlso _buffer.Height = height Then
            Return
        End If

        Dim previous As Bitmap = _buffer
        ' Straight alpha (Format32bppArgb) so ColorMatrix.Matrix33 intensity dimming scales alpha cleanly over WashColour (rules 15 and 16).
        _buffer = New Bitmap(width, height, PixelFormat.Format32bppArgb)
        Dim isLight As Boolean = WallpaperCli.ResolveIsLightTheme(_settings.ThemeMode, _systemUsesLight, SystemInformation.HighContrast)

        If _session Is Nothing Then
            _session = New WaveParticlesSession(New Random(), width, height, isLight,
                                                _settings.Palette, _resolvedProfile,
                                                _settings.Intensity, _settings.Speed, _settings.Density)
            _lastTicks = -1
            _stillRendered = False
            FillWash()
        Else
            ' Rule 12: keep rolls and ramp counter, stretch previous buffer, re-seed particle positions only.
            _session.Light = isLight
            _session.Resize(width, height)
            FillWash()
            If previous IsNot Nothing Then
                Try
                    Using canvas As Graphics = Graphics.FromImage(_buffer)
                        canvas.InterpolationMode = InterpolationMode.Bilinear
                        canvas.DrawImage(previous, 0, 0, width, height)
                    End Using
                Catch ex As Exception
                    AppFileLogger.LogException("Wallpaper: resize carry-over failed", ex)
                End Try
            End If
            _stillRendered = False
        End If
        If previous IsNot Nothing Then previous.Dispose()
    End Sub

    Private Sub FillWash()
        If _buffer Is Nothing OrElse _session Is Nothing Then Return
        Try
            Using canvas As Graphics = Graphics.FromImage(_buffer)
                canvas.Clear(_session.WashColour)
            End Using
        Catch ex As Exception
            AppFileLogger.LogException("Wallpaper: FillWash failed", ex)
        End Try
    End Sub

    Private Sub RenderInitialState()
        If _session Is Nothing OrElse _buffer Is Nothing Then Return
        Dim action As WallpaperMotionAction = EvaluateMotionNow()
        If action = WallpaperMotionAction.ShowStillFrame Then
            RenderSettledStillFrame()
        Else
            AdvanceFrame(1.0R)
        End If
    End Sub

    Private Sub RenderSettledStillFrame()
        If _session Is Nothing OrElse _buffer Is Nothing Then Return
        Try
            Using canvas As Graphics = Graphics.FromImage(_buffer)
                canvas.Clear(_session.WashColour)
                _session.SettledFrame(Sub(washAlpha As Double) DrawPass(canvas, washAlpha))
            End Using
            _stillRendered = True
        Catch ex As Exception
            AppFileLogger.LogException("Wallpaper: RenderSettledStillFrame failed", ex)
        End Try
    End Sub

    Private Sub AdvanceFrame(referenceFrames As Double)
        If _session Is Nothing OrElse _buffer Is Nothing Then Return
        Try
            Dim washAlpha As Double = _session.Advance(referenceFrames)
            Using canvas As Graphics = Graphics.FromImage(_buffer)
                DrawPass(canvas, washAlpha)
            End Using
            _stillRendered = False
        Catch ex As Exception
            AppFileLogger.LogException("Wallpaper: AdvanceFrame failed", ex)
        End Try
    End Sub

    ''' <summary>WAVE-PARTICLES section 4 pass: wash, lines, and first VisibleParticleCount particles.</summary>
    Private Sub DrawPass(canvas As Graphics, washAlpha As Double)
        EnsurePaintObjects()
        canvas.SmoothingMode = SmoothingMode.AntiAlias
        _fill.Color = Color.FromArgb(Math.Max(0, Math.Min(255, CInt(Math.Round(washAlpha * 255.0R)))), _session.WashColour)
        canvas.FillRectangle(_fill, 0, 0, _session.Width, _session.Height)

        _pen.Width = CSng(_session.StrokeWidth)
        For lane As Integer = 0 To _session.LineCount - 1
            Dim points As PointF() = _session.LinePoints(lane)
            If points.Length < 2 Then Continue For
            _pen.Color = _session.LineColour(lane)
            canvas.DrawLines(_pen, points)
        Next

        Dim visibleParticles As Integer = _session.VisibleParticleCount
        For i As Integer = 0 To visibleParticles - 1
            Dim p As WaveParticlesSession.Particle = _session.Particles(i)
            _fill.Color = _session.ParticleColour(i)
            canvas.FillEllipse(_fill, CSng(p.X - p.Radius), CSng(p.Y - p.Radius),
                               CSng(p.Radius * 2.0R), CSng(p.Radius * 2.0R))
        Next
    End Sub

    Private Sub PollSystemSignalsIfDue()
        Dim nowMs As Long = Environment.TickCount64
        If _systemPollAtMs <> Long.MinValue AndAlso nowMs - _systemPollAtMs < SystemPollIntervalMs Then Return
        _systemPollAtMs = nowMs
        _systemAnimEnabled = WallpaperDesktopHost.ReadSystemAnimationsEnabled()
        Dim latestLight As Boolean = WallpaperDesktopHost.ReadSystemUsesLightTheme()
        If latestLight <> _systemUsesLight Then
            _systemUsesLight = latestLight
            SyncSessionLightness()
        End If
    End Sub

    Private Sub SyncSessionLightness()
        If _session Is Nothing Then Return
        Dim isLight As Boolean = WallpaperCli.ResolveIsLightTheme(_settings.ThemeMode, _systemUsesLight, SystemInformation.HighContrast)
        If isLight = _session.Light Then Return
        _session.Light = isLight
        FillWash()
        _stillRendered = False
    End Sub

    Private Function EvaluateMotionNow() As WallpaperMotionAction
        Dim occluded As Boolean = WallpaperDesktopHost.IsDesktopOccluded(Handle, _virtualBounds)
        Dim cloaked As Boolean = BackdropHostSignals.IsWindowCloaked(Handle)
        Dim saver As Boolean = BackdropHostSignals.IsEnergySaverActive()
        Dim framesDrawn As Double = If(_session Is Nothing, 0.0R, _session.FramesDrawn)
        Return WallpaperCli.EvaluateHostMotion(_userPaused, _sessionLocked, Visible, cloaked,
                                               occluded, saver, _systemAnimEnabled, framesDrawn)
    End Function

    Private Sub OnFrameTimerTick(sender As Object, e As EventArgs) Handles _frameTimer.Tick
        If IsDisposed OrElse _stopRequested Then Return

        If _stopEvent IsNot Nothing Then
            Try
                If _stopEvent.WaitOne(0) Then
                    RequestCleanExit()
                    Return
                End If
            Catch
            End Try
        End If
        If _reloadEvent IsNot Nothing Then
            Try
                If _reloadEvent.WaitOne(0) Then
                    ReloadSettings(WallpaperSettings.Load())
                End If
            Catch
            End Try
        End If

        PollSystemSignalsIfDue()
        If _session Is Nothing OrElse _buffer Is Nothing Then Return

        Dim action As WallpaperMotionAction = EvaluateMotionNow()
        Select Case action
            Case WallpaperMotionAction.PauseUnseen
                _lastTicks = -1
                SetTimerInterval(HoldPollIntervalMs)
                Return
            Case WallpaperMotionAction.ShowStillFrame
                _lastTicks = -1
                SetTimerInterval(HoldPollIntervalMs)
                If Not _stillRendered Then
                    RenderSettledStillFrame()
                    Invalidate()
                End If
                Return
            Case WallpaperMotionAction.HoldLastFrame
                _lastTicks = -1
                SetTimerInterval(HoldPollIntervalMs)
                Return
            Case Else
                SetTimerInterval(ActiveFrameIntervalMs)
        End Select

        ' Rule 2: advance strictly by real elapsed time in 1/60 s reference frames.
        Dim nowTicks As Long = Stopwatch.GetTimestamp()
        Dim frames As Double = If(_lastTicks < 0, 1.0R,
                                  WaveParticlesSession.FramesIn((nowTicks - _lastTicks) / CDbl(Stopwatch.Frequency)))
        _lastTicks = nowTicks
        AdvanceFrame(frames)
        Invalidate()
    End Sub

    Private Sub SetTimerInterval(intervalMs As Integer)
        If _frameTimer.Interval <> intervalMs Then _frameTimer.Interval = intervalMs
    End Sub

    Private Sub ReloadSettings(updated As WallpaperSettings)
        If updated Is Nothing Then Return
        Dim newProfile As WaveParticlesProfile = WallpaperSettings.ResolveProfile(updated.ProfileMode, WallpaperDesktopHost.IsLowMemoryDevice())
        Dim needsReroll As Boolean = _session Is Nothing OrElse
                                     updated.Palette <> _settings.Palette OrElse
                                     newProfile <> _resolvedProfile
        _settings = updated
        _resolvedProfile = newProfile
        Dim isLight As Boolean = WallpaperCli.ResolveIsLightTheme(_settings.ThemeMode, _systemUsesLight, SystemInformation.HighContrast)

        If needsReroll Then
            _session = New WaveParticlesSession(New Random(), Math.Max(2, _virtualBounds.Width), Math.Max(2, _virtualBounds.Height),
                                                isLight, _settings.Palette, _resolvedProfile,
                                                _settings.Intensity, _settings.Speed, _settings.Density)
            _lastTicks = -1
            _stillRendered = False
            FillWash()
            RenderInitialState()
        Else
            Dim lightChanged As Boolean = isLight <> _session.Light
            _session.Light = isLight
            _session.Intensity = _settings.Intensity
            _session.Speed = _settings.Speed
            _session.Density = _settings.Density
            If lightChanged Then
                FillWash()
                _stillRendered = False
            End If
            Dim action As WallpaperMotionAction = EvaluateMotionNow()
            If action = WallpaperMotionAction.ShowStillFrame OrElse
               (lightChanged AndAlso action = WallpaperMotionAction.HoldLastFrame) Then
                RenderSettledStillFrame()
            End If
        End If
        Invalidate()
    End Sub

    Private Sub TogglePause()
        _userPaused = Not _userPaused
        _lastTicks = -1
        ApplyTrayLocalization()
    End Sub

    Private Sub OpenSettingsDialog()
        If IsDisposed OrElse _stopRequested Then Return
        If _settingsForm IsNot Nothing AndAlso Not _settingsForm.IsDisposed Then
            If _settingsForm.WindowState = FormWindowState.Minimized Then
                _settingsForm.WindowState = FormWindowState.Normal
            End If
            _settingsForm.Activate()
            _settingsForm.BringToFront()
            Return
        End If
        _settingsForm = New WallpaperSettingsForm(
            WallpaperSettings.Load(),
            onApplied:=Sub(updated)
                           ReloadSettings(updated)
                       End Sub,
            onStopAndDisable:=Sub()
                                  StopAndDisable()
                              End Sub)
        AddHandler _settingsForm.FormClosed, Sub(sender, e) _settingsForm = Nothing
        _settingsForm.Show()
        _settingsForm.Activate()
    End Sub

    Private Sub StopAndDisable()
        Try
            Dim settings As WallpaperSettings = WallpaperSettings.Load()
            settings.Autostart = False
            settings.Save()
        Catch ex As Exception
            AppFileLogger.LogException("Wallpaper: save disabled autostart failed", ex)
        End Try
        Try
            WallpaperAutostart.Disable()
        Catch ex As Exception
            AppFileLogger.LogException("Wallpaper: remove Run entry failed", ex)
        End Try
        RequestCleanExit()
    End Sub

    Private Sub RequestCleanExit()
        If _stopRequested Then Return
        _stopRequested = True
        _allowClose = True
        _frameTimer.Stop()
        If _settingsForm IsNot Nothing AndAlso Not _settingsForm.IsDisposed Then
            Try
                _settingsForm.Close()
            Catch
            End Try
        End If
        Close()
    End Sub

    Private Sub OnDisplaySettingsChanged(sender As Object, e As EventArgs)
        RunOnUi(Sub()
                    If IsDisposed OrElse _stopRequested Then Return
                    _virtualBounds = ResolveVirtualBounds()
                    _placement = WallpaperDesktopHost.AttachBehindDesktopIcons(Handle, _virtualBounds)
                    EnsureBufferAndSession(_virtualBounds.Size)
                    If EvaluateMotionNow() = WallpaperMotionAction.ShowStillFrame Then
                        RenderSettledStillFrame()
                    End If
                    Invalidate()
                End Sub)
    End Sub

    Private Sub OnUserPreferenceChanged(sender As Object, e As UserPreferenceChangedEventArgs)
        RunOnUi(Sub()
                    If IsDisposed OrElse _stopRequested Then Return
                    _systemPollAtMs = Long.MinValue
                    PollSystemSignalsIfDue()
                    If EvaluateMotionNow() = WallpaperMotionAction.ShowStillFrame Then
                        RenderSettledStillFrame()
                    End If
                    Invalidate()
                End Sub)
    End Sub

    Private Sub OnSessionSwitch(sender As Object, e As SessionSwitchEventArgs)
        RunOnUi(Sub()
                    If IsDisposed OrElse _stopRequested Then Return
                    Select Case e.Reason
                        Case SessionSwitchReason.SessionLock, SessionSwitchReason.ConsoleDisconnect, SessionSwitchReason.RemoteDisconnect
                            _sessionLocked = True
                            _lastTicks = -1
                        Case SessionSwitchReason.SessionUnlock, SessionSwitchReason.ConsoleConnect, SessionSwitchReason.RemoteConnect
                            _sessionLocked = False
                            _lastTicks = -1
                    End Select
                End Sub)
    End Sub

    Private Sub OnLanguageChanged(sender As Object, e As EventArgs)
        RunOnUi(AddressOf ApplyTrayLocalization)
    End Sub

    Private Sub RunOnUi(action As Action)
        If IsDisposed OrElse Not IsHandleCreated Then Return
        Try
            If InvokeRequired Then
                BeginInvoke(action)
            Else
                action()
            End If
        Catch
        End Try
    End Sub

    Protected Overrides Sub OnFormClosing(e As FormClosingEventArgs)
        _frameTimer.Stop()
        If _trayIcon IsNot Nothing Then
            _trayIcon.Visible = False
        End If
        If e.CloseReason <> CloseReason.WindowsShutDown AndAlso e.CloseReason <> CloseReason.TaskManagerClosing Then
            WallpaperDesktopHost.RefreshDesktopWallpaper()
        End If
        If Not _allowClose AndAlso e.CloseReason = CloseReason.UserClosing Then
            _allowClose = True
        End If
        MyBase.OnFormClosing(e)
    End Sub

    Protected Overrides Sub Dispose(disposing As Boolean)
        If disposing Then
            _frameTimer.Stop()
            _frameTimer.Dispose()
            RemoveHandler SystemEvents.DisplaySettingsChanged, AddressOf OnDisplaySettingsChanged
            RemoveHandler SystemEvents.UserPreferenceChanged, AddressOf OnUserPreferenceChanged
            RemoveHandler SystemEvents.SessionSwitch, AddressOf OnSessionSwitch
            RemoveHandler Localization.CodeChanged, AddressOf OnLanguageChanged
            If _settingsForm IsNot Nothing AndAlso Not _settingsForm.IsDisposed Then
                _settingsForm.Dispose()
                _settingsForm = Nothing
            End If
            If _trayIcon IsNot Nothing Then
                _trayIcon.Visible = False
                _trayIcon.Dispose()
                _trayIcon = Nothing
            End If
            If _trayMenu IsNot Nothing Then
                _trayMenu.Dispose()
                _trayMenu = Nothing
            End If
            If _appIcon IsNot Nothing Then
                _appIcon.Dispose()
                _appIcon = Nothing
            End If
            If _buffer IsNot Nothing Then _buffer.Dispose() : _buffer = Nothing
            If _pen IsNot Nothing Then _pen.Dispose() : _pen = Nothing
            If _fill IsNot Nothing Then _fill.Dispose() : _fill = Nothing
            If _presentAttrs IsNot Nothing Then _presentAttrs.Dispose() : _presentAttrs = Nothing
            If _stopEvent IsNot Nothing Then _stopEvent.Dispose() : _stopEvent = Nothing
            If _reloadEvent IsNot Nothing Then _reloadEvent.Dispose() : _reloadEvent = Nothing
        End If
        MyBase.Dispose(disposing)
    End Sub

End Class
#End If
