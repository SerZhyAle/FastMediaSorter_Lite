Imports System.Runtime.InteropServices
Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows
Imports System.Windows.Automation
Imports System.Windows.Controls
Imports System.Windows.Input
Imports System.Windows.Interop
Imports System.Windows.Media
Imports System.Windows.Threading
Imports Sza.UiKit.Controls
Imports Sza.UiKit.Glyphs
Imports Sza.UiKit.Host
Imports Sza.UiKit.Lists
Imports Sza.UiKit.Model

Namespace Dialogs

    ''' <summary>Non-activating floating window for D9 notices (Toast, Consent, Chip).</summary>
    Friend NotInheritable Class FloatingNotice
        Inherits Window
        Implements IDisposable

        Private Const GwlExStyle As Integer = -20
        Private Const WsExNoActivate As Long = &H8000000L
        Private Const WsExToolWindow As Long = &H80L
        Private Const WsExTransparent As Long = &H20L
        Private Const WsExLayered As Long = &H80000L
        Private Const DefaultToastSeconds As Double = 4.0
        Private Const AnchorBottomMargin As Double = 64.0

        Private ReadOnly _spec As NoticeSpec
        Private ReadOnly _host As IKitHost
        Private ReadOnly _session As NoticeSession
        Private ReadOnly _runner As CommandRunner
        Private _textBlock As TextBlock
        Private _chipTimer As DispatcherTimer
        Private _timeoutTimer As DispatcherTimer
        Private _overrideText As String
        Private _overrideUntilUtc As DateTime
        Private _disposed As Boolean
        Private _shown As Boolean
        Private _remainingTimeout As TimeSpan
        Private _lastTickUtc As DateTime

        Friend Sub New(spec As NoticeSpec, host As IKitHost)
            If spec Is Nothing Then Throw New ArgumentNullException(NameOf(spec))
            If spec.Commands IsNot Nothing AndAlso spec.Commands.Length > 2 Then
                Throw New ArgumentException("NoticeSpec supports at most two commands.", NameOf(spec))
            End If
            CheckCard(spec)
            _spec = spec
            _host = If(host, Shell.KitApp.Host)

            WindowStyle = WindowStyle.None
            ResizeMode = ResizeMode.NoResize
            ShowInTaskbar = False
            ShowActivated = False
            If _spec.OwnerHandle = IntPtr.Zero Then
                Topmost = True
            Else
                Dim interop As New WindowInteropHelper(Me)
                interop.Owner = _spec.OwnerHandle
                Topmost = Shell.ShellNative.IsTopmost(_spec.OwnerHandle)
            End If
            SizeToContent = SizeToContent.WidthAndHeight
            Focusable = False
            UseLayoutRounding = True
            SnapsToDevicePixels = True
            TextOptions.SetTextFormattingMode(Me, TextFormattingMode.Display)
            If _spec.Look = NoticeLook.Card Then
                ' Both before the handle exists: a window cannot become layered afterwards.
                AllowsTransparency = True
                Opacity = NoticeCard.Opacity
                Background = NoticeCard.Brush(NoticeCard.Fill)
                Foreground = NoticeCard.Brush(NoticeCard.Ink)
            Else
                SetResourceReference(BackgroundProperty, "Theme.SurfaceRaised")
                SetResourceReference(ForegroundProperty, "Theme.TextPrimary")
            End If
            SetResourceReference(FontSizeProperty, "Metric.Text")

            If _host IsNot Nothing Then
                KitLanguageSurface.Apply(Me, _host)
                AddHandler _host.LanguageChanged, AddressOf OnHostChanged
                AddHandler _host.ThemeChanged, AddressOf OnHostChanged
                AddHandler _host.ScaleChanged, AddressOf OnHostChanged
            End If

            _session = New NoticeSession(Me)
            _runner = New CommandRunner(_session, _host)

            Dim built = BuildBodyCore(_spec, _host, _runner, _session, AddressOf OnCommandCompleted)
            _textBlock = built.Item2
            Content = built.Item1

            AutomationProperties.SetAutomationId(Me, _spec.Id)
            RefreshText()

            If _spec.Kind = NoticeKind.Chip OrElse _spec.Kind = NoticeKind.Consent Then
                _chipTimer = New DispatcherTimer With {.Interval = TimeSpan.FromSeconds(1)}
                AddHandler _chipTimer.Tick, Sub(s, e) RefreshText()
                _chipTimer.Start()
            End If
            If _spec.Kind = NoticeKind.Chip Then
                AddHandler PreviewMouseLeftButtonDown, AddressOf OnChipMouseLeftButtonDown
            Else
                Dim timeout As TimeSpan = _spec.Timeout
                If _spec.Kind = NoticeKind.Toast AndAlso timeout <= TimeSpan.Zero Then
                    timeout = TimeSpan.FromSeconds(DefaultToastSeconds)
                End If
                If timeout > TimeSpan.Zero Then
                    _remainingTimeout = timeout
                    _lastTickUtc = DateTime.UtcNow
                    _timeoutTimer = New DispatcherTimer With {.Interval = TimeSpan.FromMilliseconds(50)}
                    AddHandler _timeoutTimer.Tick, AddressOf OnTimeoutTick
                    _timeoutTimer.Start()
                End If
            End If
            If IsAnchored(_spec) Then AddHandler SizeChanged, AddressOf OnAnchoredSizeChanged
        End Sub

        Friend ReadOnly Property Spec As NoticeSpec
            Get
                Return _spec
            End Get
        End Property

        ''' <summary>True for a notice that lies over NoticeSpec.Anchor instead of the corner stack.</summary>
        Friend Shared Function IsAnchored(spec As NoticeSpec) As Boolean
            Return spec.Anchor IsNot Nothing AndAlso spec.Kind <> NoticeKind.Chip
        End Function

        ''' <summary>Puts an anchored notice over its anchor: cuts it to the anchor, creates the handle when there is
        ''' none and moves the window in device pixels. A notice on screen also takes the top of its z-order band,
        ''' without activation. The kit calls it before the show and again after it.</summary>
        Friend Sub PlaceOverAnchor()
            If _disposed OrElse Not IsAnchored(_spec) Then Return
            Dim body = TryCast(Content, FrameworkElement)
            If body Is Nothing Then Return
            Dim anchor As System.Drawing.Rectangle = _spec.Anchor.Invoke()
            If anchor.Width <= 0 OrElse anchor.Height <= 0 Then Return

            Dim hwnd As IntPtr = New WindowInteropHelper(Me).EnsureHandle()
            ' The owner's scale: the anchor is on its monitor, while this window may still stand on another one.
            Dim scale As Double = Shell.ShellNative.DpiScaleOf(If(_spec.OwnerHandle <> IntPtr.Zero, _spec.OwnerHandle, hwnd))
            Dim factor As Double = If(_host?.Metrics(), KitMetrics.ForProfile(KitProfile.Compact, 1.0)).Factor
            body.MaxWidth = NoticePlacement.AnchoredWidthLimit(anchor.Width / scale, factor)
            body.MaxHeight = anchor.Height / scale
            body.Measure(New Size(Double.PositiveInfinity, Double.PositiveInfinity))

            Dim pixels As New Size(Math.Ceiling(body.DesiredSize.Width * scale), Math.Ceiling(body.DesiredSize.Height * scale))
            Dim placed As Rect = NoticePlacement.OverAnchor(New Rect(anchor.Left, anchor.Top, anchor.Width, anchor.Height),
                                                            pixels, Math.Round(AnchorBottomMargin * factor * scale))
            ' A position alone (no size): the window keeps sizing itself to its content.
            Shell.ShellNative.MoveWindow(hwnd, New Int32Rect(CInt(Math.Round(placed.Left)), CInt(Math.Round(placed.Top)), 0, 0))
            If IsVisible Then Shell.ShellNative.RaiseWithoutActivating(hwnd)
        End Sub

        Private Sub OnAnchoredSizeChanged(sender As Object, e As SizeChangedEventArgs)
            Try
                PlaceOverAnchor()
            Catch
                ' The anchor's own window may be on its way out; a notice that stays where it was harms nothing.
            End Try
        End Sub

        Protected Overrides Sub OnClosed(e As EventArgs)
            MyBase.OnClosed(e)
            ' An owner that goes takes its notice with it; the timers and the open list have to learn that.
            If _spec.OwnerHandle <> IntPtr.Zero Then Dispose()
        End Sub

        Friend Sub RefreshText()
            Dim text As String
            If Not String.IsNullOrEmpty(_overrideText) AndAlso DateTime.UtcNow < _overrideUntilUtc Then
                text = _overrideText
            Else
                _overrideText = Nothing
                text = If(_spec.Text IsNot Nothing, _spec.Text.Invoke(), "")
            End If
            If _textBlock IsNot Nothing Then KitBidi.SetText(_textBlock, If(text, ""))
            Title = If(text, "")
            AutomationProperties.SetName(Me, If(text, ""))
        End Sub

        Friend Sub ShowTemporaryText(text As String)
            _overrideText = text
            _overrideUntilUtc = DateTime.UtcNow.AddSeconds(3)
            RefreshText()
        End Sub

        Protected Overrides Sub OnSourceInitialized(e As EventArgs)
            MyBase.OnSourceInitialized(e)
            _shown = True
            Dim hwnd As IntPtr = New WindowInteropHelper(Me).Handle
            If hwnd <> IntPtr.Zero Then
                Dim ex As Long = GetExStyle(hwnd)
                Dim added As Long = WsExNoActivate Or WsExToolWindow
                ' Layered and transparent together: the pointer goes to whatever lies under the card.
                If _spec.Look = NoticeLook.Card Then added = added Or WsExTransparent Or WsExLayered
                SetExStyle(hwnd, ex Or added)
                _host?.ApplyTitleBar(hwnd)
            End If
        End Sub

        Public Sub Dispose() Implements IDisposable.Dispose
            If _disposed Then Return
            _disposed = True

            If _chipTimer IsNot Nothing Then
                _chipTimer.Stop()
                _chipTimer = Nothing
            End If
            If _timeoutTimer IsNot Nothing Then
                _timeoutTimer.Stop()
                _timeoutTimer = Nothing
            End If
            If _host IsNot Nothing Then
                RemoveHandler _host.LanguageChanged, AddressOf OnHostChanged
                RemoveHandler _host.ThemeChanged, AddressOf OnHostChanged
                RemoveHandler _host.ScaleChanged, AddressOf OnHostChanged
            End If

            KitNotices.RemoveOpen(Me)
            Try
                ' A window shown but not yet loaded must still be closed, or a topmost window stays on screen. An
                ' owned one is closed even before its handle, so a failed show leaves nothing in the application.
                If _shown OrElse IsLoaded OrElse _spec.OwnerHandle <> IntPtr.Zero Then Close()
            Catch
            End Try
        End Sub

        Friend Shared Function BuildBodyCore(spec As NoticeSpec, host As IKitHost,
                                             runner As CommandRunner, session As IPageSession,
                                             onCommandDone As Action) As Tuple(Of FrameworkElement, TextBlock)
            If spec Is Nothing Then Throw New ArgumentNullException(NameOf(spec))
            If spec.Commands IsNot Nothing AndAlso spec.Commands.Length > 2 Then
                Throw New ArgumentException("NoticeSpec supports at most two commands.", NameOf(spec))
            End If
            CheckCard(spec)

            Dim m = If(host?.Metrics(), KitMetrics.ForProfile(KitProfile.Compact, 1.0))
            If spec.Look = NoticeLook.Card Then Return BuildCardBody(spec, m)
            Dim isChip As Boolean = (spec.Kind = NoticeKind.Chip)

            Dim row As New DockPanel With {
                .LastChildFill = True,
                .VerticalAlignment = VerticalAlignment.Center
            }

            Dim glyphId As String = If(String.IsNullOrEmpty(spec.Glyph), DefaultGlyphFor(spec.Tone), spec.Glyph)
            If Not String.IsNullOrEmpty(glyphId) Then
                Dim glyph As New KitGlyph With {
                    .GlyphId = glyphId,
                    .Side = m.Glyph,
                    .VerticalAlignment = VerticalAlignment.Center,
                    .Margin = New Thickness(0, 0, m.AnswerGap, 0)
                }
                glyph.SetResourceReference(KitGlyph.InkProperty, InkKeyFor(spec.Tone))
                Probe.ProbeHint.SetAllow(glyph, Probe.ProbeAllow.Decorative)
                DockPanel.SetDock(glyph, Dock.Left)
                row.Children.Add(glyph)
            End If

            If spec.Commands IsNot Nothing AndAlso spec.Commands.Length > 0 Then
                Dim cmdPanel As New StackPanel With {
                    .Orientation = Orientation.Horizontal,
                    .VerticalAlignment = VerticalAlignment.Center,
                    .Margin = New Thickness(m.AnswerGap, 0, 0, 0)
                }
                Dim effectiveRunner = If(runner, New CommandRunner(session, host))
                Dim contextFactory As Func(Of CommandContext) = Function() New CommandContext(Array.Empty(Of String)(), Array.Empty(Of Object)(), session)
                For Each cmd As KitCommand In spec.Commands
                    If cmd Is Nothing Then Continue For
                    Dim effectiveCmd As KitCommand = cmd
                    If onCommandDone IsNot Nothing AndAlso spec.Kind <> NoticeKind.Chip Then
                        Dim original = cmd
                        effectiveCmd = New KitCommand(
                            original.Id, original.Caption,
                            Async Function(ctx)
                                If original.Run IsNot Nothing Then Await original.Run.Invoke(ctx)
                                onCommandDone.Invoke()
                            End Function) With {
                            .Glyph = original.Glyph,
                            .Rank = original.Rank,
                            .Confirm = original.Confirm,
                            .Availability = original.Availability,
                            .CanRun = original.CanRun,
                            .DisabledReason = original.DisabledReason,
                            .LiveCaption = original.LiveCaption,
                            .Shortcut = original.Shortcut,
                            .Elevated = original.Elevated
                        }
                    End If
                    Dim btn As New KitCommandButton(effectiveCmd, contextFactory, effectiveRunner, CommandLook.Framed) With {
                        .Focusable = False,
                        .Margin = New Thickness(m.ToolbarGap, 0, 0, 0)
                    }
                    cmdPanel.Children.Add(btn)
                Next
                DockPanel.SetDock(cmdPanel, Dock.Right)
                row.Children.Add(cmdPanel)
            End If

            Dim tb As New TextBlock With {
                .VerticalAlignment = VerticalAlignment.Center,
                .TextWrapping = If(isChip, TextWrapping.NoWrap, TextWrapping.Wrap)
            }
            KitBidi.SetText(tb, If(spec.Text IsNot Nothing, spec.Text.Invoke(), ""))
            ' The notice body is text on a status fill: the one status ink of APP-STYLE 0.13 (FMSWIN-0628).
            tb.SetResourceReference(TextBlock.ForegroundProperty, "Theme.StatusInk")
            AutomationProperties.SetLiveSetting(tb, AutomationLiveSetting.Polite)
            row.Children.Add(tb)

            Dim frame As Border
            If isChip Then
                frame = New Border With {
                    .Height = m.ChipHeight,
                    .Padding = New Thickness(m.AnswerGap, 0, m.AnswerGap, 0),
                    .Child = row
                }
                frame.SetResourceReference(FrameworkElement.StyleProperty, "Dialog.NoticeChipFrame")
            Else
                Dim outer As New Grid With {
                    .MaxWidth = m.TipMaxWidth
                }
                outer.ColumnDefinitions.Add(New ColumnDefinition With {.Width = New GridLength(m.BannerLine)})
                outer.ColumnDefinitions.Add(New ColumnDefinition With {.Width = New GridLength(1, GridUnitType.Star)})

                Dim stripe As New Border()
                stripe.SetResourceReference(Border.BackgroundProperty, InkKeyFor(spec.Tone))
                Grid.SetColumn(stripe, 0)
                outer.Children.Add(stripe)

                Dim padHost As New Border With {
                    .Padding = New Thickness(m.AnswerGap, m.ToolbarGap * 3, m.AnswerGap, m.ToolbarGap * 3),
                    .Child = row
                }
                Grid.SetColumn(padHost, 1)
                outer.Children.Add(padHost)

                frame = New Border With {
                    .Child = outer
                }
                frame.SetResourceReference(Border.BorderThicknessProperty, "Metric.BorderThickness")
                frame.SetResourceReference(Border.BackgroundProperty, TintKeyFor(spec.Tone))
                frame.SetResourceReference(Border.BorderBrushProperty, "Theme.Border")
            End If

            AutomationProperties.SetAutomationId(frame, "notice:" & spec.Id)
            Return Tuple.Create(DirectCast(frame, FrameworkElement), tb)
        End Function

        Friend Shared Sub CheckCard(spec As NoticeSpec)
            If spec.Look = NoticeLook.Card AndAlso spec.Commands IsNot Nothing AndAlso spec.Commands.Length > 0 Then
                Throw New ArgumentException("A card notice takes no command: the pointer goes through it.", NameOf(spec))
            End If
        End Sub

        Private Shared Function BuildCardBody(spec As NoticeSpec, m As KitMetrics) As Tuple(Of FrameworkElement, TextBlock)
            Dim row As New DockPanel With {.LastChildFill = True}

            Dim stripe As New Border With {
                .Width = NoticeCard.StripeWidth * m.Factor,
                .Background = NoticeCard.Brush(NoticeCard.StripeFor(spec.Tone))
            }
            DockPanel.SetDock(stripe, Dock.Left)
            row.Children.Add(stripe)

            Dim tb As New TextBlock With {
                .VerticalAlignment = VerticalAlignment.Center,
                .TextWrapping = TextWrapping.Wrap,
                .Margin = New Thickness(NoticeCard.Padding * m.Factor),
                .FontSize = m.TitleText,
                .Foreground = NoticeCard.Brush(NoticeCard.Ink)
            }
            KitBidi.SetText(tb, If(spec.Text IsNot Nothing, spec.Text.Invoke(), ""))
            AutomationProperties.SetLiveSetting(tb, AutomationLiveSetting.Polite)
            row.Children.Add(tb)

            Dim frame As New Border With {
                .Background = NoticeCard.Brush(NoticeCard.Fill),
                .Child = row
            }
            AutomationProperties.SetAutomationId(frame, "notice:" & spec.Id)
            Return Tuple.Create(DirectCast(frame, FrameworkElement), tb)
        End Function

        Private Sub OnCommandCompleted()
            If _spec.Kind <> NoticeKind.Chip Then
                Dispose()
            End If
        End Sub

        Private Sub OnTimeoutTick(sender As Object, e As EventArgs)
            Dim nowUtc = DateTime.UtcNow
            Dim dt = nowUtc - _lastTickUtc
            _lastTickUtc = nowUtc
            If _spec.Kind = NoticeKind.Toast AndAlso _spec.Look <> NoticeLook.Card AndAlso IsMouseOver Then Return
            _remainingTimeout -= dt
            If _remainingTimeout <= TimeSpan.Zero Then
                Dispose()
            End If
        End Sub

        Private Sub OnHostChanged(sender As Object, e As EventArgs)
            KitLanguageSurface.Apply(Me, _host)
            RefreshText()
        End Sub

        Private Sub OnChipMouseLeftButtonDown(sender As Object, e As MouseButtonEventArgs)
            If String.IsNullOrEmpty(_spec.PlacementKey) Then Return
            Dim src = TryCast(e.OriginalSource, DependencyObject)
            While src IsNot Nothing
                If TypeOf src Is Button Then Return
                src = VisualTreeHelper.GetParent(src)
            End While
            Try
                DragMove()
                If _host IsNot Nothing Then
                    _host.SavePlacement(_spec.PlacementKey, New KitPlacement With {
                        .IsEmpty = False,
                        .Left = CInt(Math.Round(Left)),
                        .Top = CInt(Math.Round(Top)),
                        .Width = CInt(Math.Round(ActualWidth)),
                        .Height = CInt(Math.Round(ActualHeight))
                    })
                End If
            Catch
            End Try
        End Sub

        Private Shared Function DefaultGlyphFor(tone As Tone) As String
            Select Case tone
                Case Tone.Ok : Return "status.ok"
                Case Tone.Info : Return "app.info"
                Case Tone.Warning : Return "status.warning"
                Case Tone.Danger : Return "status.error"
                Case Else : Return Nothing
            End Select
        End Function

        ' The glyph and the stripe are drawn on the notice's own status fill, so they take the readable
        ' ink roles of their states - the mark tone of a warning on its light tint measured under the
        ' 3:1 glyph floor before this (FMSWIN-0628).
        Private Shared Function InkKeyFor(tone As Tone) As String
            Select Case tone
                Case Tone.Ok : Return "Theme.SuccessInk"
                Case Tone.Info : Return "Theme.InfoInk"
                Case Tone.Warning : Return "Theme.WarningInk"
                Case Tone.Danger : Return "Theme.DangerInk"
                Case Else : Return "Theme.TextMuted"
            End Select
        End Function

        Private Shared Function TintKeyFor(tone As Tone) As String
            Select Case tone
                Case Tone.Ok : Return "Theme.SuccessTint"
                Case Tone.Info : Return "Theme.InfoTint"
                Case Tone.Warning : Return "Theme.WarningTint"
                Case Tone.Danger : Return "Theme.DangerTint"
                Case Else : Return "Theme.SurfaceRaised"
            End Select
        End Function

        Private Shared Function GetExStyle(hwnd As IntPtr) As Long
            If IntPtr.Size = 8 Then Return GetWindowLongPtr64(hwnd, GwlExStyle).ToInt64()
            Return CLng(GetWindowLong32(hwnd, GwlExStyle))
        End Function

        Private Shared Sub SetExStyle(hwnd As IntPtr, value As Long)
            If IntPtr.Size = 8 Then
                SetWindowLongPtr64(hwnd, GwlExStyle, New IntPtr(value))
            Else
                SetWindowLong32(hwnd, GwlExStyle, CInt(value))
            End If
        End Sub

        <DllImport("user32.dll", EntryPoint:="GetWindowLongPtr", SetLastError:=True)>
        Private Shared Function GetWindowLongPtr64(hWnd As IntPtr, nIndex As Integer) As IntPtr
        End Function

        <DllImport("user32.dll", EntryPoint:="SetWindowLongPtr", SetLastError:=True)>
        Private Shared Function SetWindowLongPtr64(hWnd As IntPtr, nIndex As Integer, dwNewLong As IntPtr) As IntPtr
        End Function

        <DllImport("user32.dll", EntryPoint:="GetWindowLong", SetLastError:=True)>
        Private Shared Function GetWindowLong32(hWnd As IntPtr, nIndex As Integer) As Integer
        End Function

        <DllImport("user32.dll", EntryPoint:="SetWindowLong", SetLastError:=True)>
        Private Shared Function SetWindowLong32(hWnd As IntPtr, nIndex As Integer, dwNewLong As Integer) As Integer
        End Function

        Friend NotInheritable Class NoticeSession
            Implements IPageSession

            Private ReadOnly _owner As FloatingNotice

            Friend Sub New(owner As FloatingNotice)
                _owner = owner
            End Sub

            Public ReadOnly Property OwnerHandle As IntPtr Implements IPageSession.OwnerHandle
                Get
                    Return IntPtr.Zero
                End Get
            End Property

            Public ReadOnly Property Cancel As CancellationToken Implements IPageSession.Cancel
                Get
                    Return CancellationToken.None
                End Get
            End Property

            Public Sub Notify(text As String, Optional tone As Tone = Tone.Neutral) Implements IPageSession.Notify
                _owner?.ShowTemporaryText(text)
            End Sub

            Public Function RefreshAsync() As Task Implements IPageSession.RefreshAsync
                _owner?.RefreshText()
                Return Task.CompletedTask
            End Function

            Public Function ShowAsync(dialog As DialogSpec) As Task(Of DialogOutcome) Implements IPageSession.ShowAsync
                Return KitDialogs.ShowAsync(Nothing, dialog)
            End Function

            Public Function RunAsync(progress As ProgressDialog) As Task(Of DialogOutcome) Implements IPageSession.RunAsync
                Return KitDialogs.ShowAsync(Nothing, progress)
            End Function

            Public Sub Navigate(pageId As String, Optional rowId As String = Nothing) Implements IPageSession.Navigate
            End Sub

            Public Sub OpenWindow(windowId As String, Optional pageId As String = Nothing) Implements IPageSession.OpenWindow
            End Sub

            Public Sub CloseWindow(Optional result As Object = Nothing) Implements IPageSession.CloseWindow
            End Sub

            Public Function RunInStatusAsync(caption As String, work As Func(Of IProgressSink, CancellationToken, Task)) As Task Implements IPageSession.RunInStatusAsync
                Return Task.CompletedTask
            End Function

            Public Sub SetTitleDetail(detail As String) Implements IPageSession.SetTitleDetail
            End Sub

            Public Sub SetStatus(text As String, Optional tone As Tone = Tone.Neutral) Implements IPageSession.SetStatus
            End Sub
        End Class

    End Class

End Namespace
