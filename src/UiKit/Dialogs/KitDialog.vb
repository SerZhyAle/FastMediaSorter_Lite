Imports System.ComponentModel
Imports System.Threading.Tasks
Imports System.Windows
Imports System.Windows.Automation
Imports System.Windows.Controls
Imports System.Windows.Input
Imports System.Windows.Interop
Imports System.Windows.Media
Imports Sza.UiKit.Host
Imports Sza.UiKit.Lists
Imports Sza.UiKit.Model
Imports Sza.UiKit.Rows
Imports Sza.UiKit.Shell

Namespace Dialogs

    ''' <summary>What a frame's content gives the dialog window.</summary>
    Friend Interface IDialogView
        ReadOnly Property Content As FrameworkElement
        ReadOnly Property Answers As IReadOnlyList(Of DialogAnswer)
        ReadOnly Property LeadingCommands As IReadOnlyList(Of FrameworkElement)
        ReadOnly Property InitialFocus As IInputElement
        ReadOnly Property Resizable As Boolean
        Function AnswerAsync(answer As DialogAnswer) As Task(Of DialogOutcome)
        Event AnswersChanged As EventHandler
        Sub Opened(dialog As KitDialog)
        Sub Closed()
    End Interface

    ''' <summary>Single activating dialog window for frames D1-D8.</summary>
    Friend NotInheritable Class KitDialog
        Inherits Window

        Private ReadOnly _host As IKitHost
        Private ReadOnly _rootGrid As Grid
        Private ReadOnly _bodyScroll As ScrollViewer
        Private ReadOnly _bodyHost As ContentControl
        Private ReadOnly _noteLine As NoteLine
        Private ReadOnly _answerBar As AnswerBar
        Private _headerBand As FrameworkElement
        Private _helpButton As Button
        Private _spec As DialogSpec
        Private _view As IDialogView
        Private _outcome As DialogOutcome
        Private _busy As Boolean
        Private _closingByOutcome As Boolean
        Private _ownerHandle As IntPtr
        Private _clamping As Boolean

        Friend Property WindowRectReader As Func(Of IntPtr, Int32Rect) = AddressOf ShellNative.WindowRect
        Friend Property WorkAreaReader As Func(Of IntPtr, Int32Rect) = AddressOf ShellNative.WorkAreaOf
        Friend Property WindowMover As Action(Of IntPtr, Int32Rect) = AddressOf ShellNative.MoveWindow

        Friend Sub New(spec As DialogSpec, view As IDialogView, host As IKitHost)
            If spec Is Nothing Then Throw New ArgumentNullException(NameOf(spec))
            If view Is Nothing Then Throw New ArgumentNullException(NameOf(view))
            _spec = spec
            _view = view
            _host = host

            ShowInTaskbar = False
            SizeToContent = SizeToContent.Height
            WindowStartupLocation = WindowStartupLocation.CenterOwner
            SnapsToDevicePixels = True
            UseLayoutRounding = True
            TextOptions.SetTextFormattingMode(Me, TextFormattingMode.Display)
            SetResourceReference(Window.BackgroundProperty, "Theme.SurfaceWindow")
            SetResourceReference(Window.ForegroundProperty, "Theme.TextPrimary")

            Dim m = CurrentMetrics()
            ApplyHostAppearance(m)

            ' The client area is the construction KitDialogs.BuildBody probes; no Width is pinned here.
            Dim parts = KitDialogs.BuildClient(spec, view, _host)
            _rootGrid = TryCast(parts.Root, Grid)
            _headerBand = parts.HeaderBand
            _bodyHost = parts.BodyHost
            _bodyScroll = parts.BodyScroll
            _noteLine = parts.NoteLine
            _answerBar = parts.Bar
            SetHelpButton(parts.HelpButton)
            AddHandler _answerBar.Answered, AddressOf OnBarAnswered

            Content = parts.Root

            AttachView(spec, view, updateHeader:=False)

            AddHandler Loaded, AddressOf OnDialogLoaded
            AddHandler SizeChanged, AddressOf OnDialogSizeChanged
            AddHandler PreviewKeyDown, AddressOf OnDialogPreviewKeyDown
            AddHandler Closing, AddressOf OnDialogClosing
            AddHandler Closed, AddressOf OnDialogClosed
        End Sub

        Friend ReadOnly Property Spec As DialogSpec
            Get
                Return _spec
            End Get
        End Property

        Friend ReadOnly Property View As IDialogView
            Get
                Return _view
            End Get
        End Property

        Friend ReadOnly Property Outcome As DialogOutcome
            Get
                Return _outcome
            End Get
        End Property

        Friend ReadOnly Property Bar As AnswerBar
            Get
                Return _answerBar
            End Get
        End Property

        Friend ReadOnly Property HelpButton As Button
            Get
                Return _helpButton
            End Get
        End Property

        Friend ReadOnly Property BodyScroll As ScrollViewer
            Get
                Return _bodyScroll
            End Get
        End Property

        Friend ReadOnly Property LineText As String
            Get
                Return _noteLine.Text
            End Get
        End Property

        Friend Property OwnerHandleForPrep As IntPtr
            Get
                Return _ownerHandle
            End Get
            Set(value As IntPtr)
                _ownerHandle = value
            End Set
        End Property

        Friend Sub SetBusy(busy As Boolean)
            _busy = busy
            _answerBar.SetBusy(busy)
            _bodyHost.IsEnabled = Not busy
        End Sub

        Friend Sub ShowLine(text As String, tone As Tone)
            _noteLine.Tone = tone
            _noteLine.Text = If(text, "")
        End Sub

        Friend Sub SwapView(newSpec As DialogSpec, newView As IDialogView)
            If newSpec Is Nothing OrElse newView Is Nothing Then Return
            If _view IsNot Nothing Then
                RemoveHandler _view.AnswersChanged, AddressOf OnViewAnswersChanged
                _view.Closed()
            End If
            ShowLine("", Tone.Neutral)
            AttachView(newSpec, newView, updateHeader:=True)
            newView.Opened(Me)
            ApplyInitialFocus()
        End Sub

        Friend Sub CloseWithOutcome(outcome As DialogOutcome)
            _outcome = outcome
            _closingByOutcome = True
            If IsLoaded Then
                Try
                    Close()
                Catch
                End Try
            End If
        End Sub

        Friend Sub CloseForProbe()
            _closingByOutcome = True
            Close()
        End Sub

        ''' <summary>Runs an answer as its button does, for a view's own gesture.</summary>
        Friend Async Function RunAnswerAsync(answerId As String) As Task(Of DialogOutcome)
            Dim ans = CurrentAnswers().FirstOrDefault(Function(a) String.Equals(a.Id, answerId, StringComparison.Ordinal))
            If ans Is Nothing Then Return Nothing
            Await HandleAnswerAsync(ans)
            Return _outcome
        End Function

        Friend Function PressAnswerForTestAsync(answerId As String) As Task(Of DialogOutcome)
            Return RunAnswerAsync(answerId)
        End Function

        ''' <summary>The content takes the whole body height instead of scrolling: it sizes itself.</summary>
        Friend Sub LetBodyFill()
            _bodyScroll.VerticalScrollBarVisibility = ScrollBarVisibility.Disabled
        End Sub

        Friend Sub TriggerOpenedForTest()
            _view.Opened(Me)
            ApplyInitialFocus()
        End Sub

        Protected Overrides Sub OnSourceInitialized(e As EventArgs)
            MyBase.OnSourceInitialized(e)
            Dim hwnd = New WindowInteropHelper(Me).Handle
            If hwnd <> IntPtr.Zero Then
                ShellNative.HideMinMaxButtons(hwnd)
                If _host IsNot Nothing Then
                    _host.ApplyTitleBar(hwnd)
                    _host.PrepareDialog(hwnd, _ownerHandle)
                End If
                Dim refHwnd As IntPtr = If(_ownerHandle <> IntPtr.Zero, _ownerHandle, hwnd)
                If Not (TypeOf _view Is HandOverView AndAlso _view.Resizable) Then
                    ApplyWorkAreaLimits(_spec.Width, CurrentMetrics(), refHwnd, 0.0, applyWidth:=True)
                End If
                CenterOverOwner()
            End If
        End Sub

        Private Sub AttachView(spec As DialogSpec, view As IDialogView, updateHeader As Boolean)
            _spec = spec
            _view = view
            Title = spec.Title
            AutomationProperties.SetAutomationId(Me, spec.Id)
            AutomationProperties.SetName(Me, spec.Title)
            ResizeMode = If(view.Resizable, ResizeMode.CanResize, ResizeMode.NoResize)
            Dim hwnd = New WindowInteropHelper(Me).Handle
            If hwnd <> IntPtr.Zero Then
                ShellNative.HideMinMaxButtons(hwnd)
            End If

            Dim m = CurrentMetrics()
            ApplyWorkAreaLimits(spec.Width, m, If(hwnd <> IntPtr.Zero, hwnd, _ownerHandle), 0.0, applyWidth:=True)

            If updateHeader Then
                UpdateHeaderBand(spec, m)
            End If

            _bodyHost.Content = view.Content
            AddHandler view.AnswersChanged, AddressOf OnViewAnswersChanged
            SyncAnswers()
        End Sub

        Private Sub UpdateHeaderBand(spec As DialogSpec, m As KitMetrics)
            If _rootGrid Is Nothing Then Return
            If _headerBand IsNot Nothing Then
                _rootGrid.Children.Remove(_headerBand)
                _headerBand = Nothing
            End If
            SetHelpButton(Nothing)
            _answerBar.SetHelpButton(Nothing)

            Dim hasMark As Boolean = Not String.IsNullOrEmpty(spec.HeaderMark)
            Dim hasHelp As Boolean = KitDialogs.HasHelp(spec, _host)
            Dim hasHeader As Boolean = hasMark
            Dim rowOffset As Integer = If(hasHeader, 1, 0)

            If hasHeader AndAlso _rootGrid.RowDefinitions.Count < 4 Then
                _rootGrid.RowDefinitions.Insert(0, New RowDefinition With {.Height = GridLength.Auto})
            ElseIf Not hasHeader AndAlso _rootGrid.RowDefinitions.Count > 3 Then
                _rootGrid.RowDefinitions.RemoveAt(0)
            End If

            _bodyHost.Margin = If(hasHeader, New Thickness(m.DialogPad, m.GroupGap, m.DialogPad, m.DialogPad), New Thickness(m.DialogPad))
            Grid.SetRow(_bodyScroll, rowOffset)
            Grid.SetRow(_noteLine, rowOffset + 1)
            Grid.SetRow(_answerBar, rowOffset + 2)

            If hasHeader Then
                Dim helpBtn As Button = Nothing
                _headerBand = KitDialogs.BuildHeaderBand(spec, m, _host, hasMark, hasHelp, helpBtn)
                Grid.SetRow(_headerBand, 0)
                _rootGrid.Children.Insert(0, _headerBand)
                SetHelpButton(helpBtn)
            ElseIf hasHelp Then
                Dim helpBtn As Button = KitDialogs.BuildHelpButton(_host, m, inAnswerBar:=True)
                _answerBar.SetHelpButton(helpBtn)
                SetHelpButton(helpBtn)
            End If
        End Sub

        Private Sub SetHelpButton(button As Button)
            If _helpButton IsNot Nothing Then
                RemoveHandler _helpButton.Click, AddressOf OnHelpButtonClick
            End If
            _helpButton = button
            If _helpButton IsNot Nothing Then
                AddHandler _helpButton.Click, AddressOf OnHelpButtonClick
            End If
        End Sub

        Friend Function OpenHelp(Optional focused As DependencyObject = Nothing) As Boolean
            Return HelpRoute.OpenDialog(_host, _spec.HelpSurface, _spec.HelpAnchor, focused)
        End Function

        Private Sub OnHelpButtonClick(sender As Object, e As RoutedEventArgs)
            e.Handled = True
            OpenHelp(Nothing)
        End Sub

        Private Sub SyncAnswers()
            _answerBar.SetAnswers(CurrentAnswers(), _view.LeadingCommands)
        End Sub

        Private Function CurrentAnswers() As IReadOnlyList(Of DialogAnswer)
            Dim fromView = _view.Answers
            If fromView IsNot Nothing AndAlso fromView.Count > 0 Then Return fromView
            If _spec.Answers IsNot Nothing AndAlso _spec.Answers.Length > 0 Then Return _spec.Answers
            Return AnswerRules.Defaults(_spec, _host?.Strings)
        End Function

        Private Sub ApplyHostAppearance(m As KitMetrics)
            KitLanguageSurface.Apply(Me, _host)
            FontSize = m.Text
        End Sub

        Private Sub ApplyInitialFocus()
            Dim target = _view.InitialFocus
            If target IsNot Nothing Then
                Keyboard.Focus(target)
                Return
            End If
            Dim defBtn = _answerBar.DefaultButton
            If defBtn IsNot Nothing Then
                Keyboard.Focus(defBtn)
            End If
        End Sub

        Private Sub OnDialogLoaded(sender As Object, e As RoutedEventArgs)
            _view.Opened(Me)
            ApplyInitialFocus()
            CenterOverOwner()
            ClampToWorkArea()
        End Sub

        ''' <summary>Centers a dialog owned by a native (non-WPF) window handle over that owner's rectangle.
        ''' WPF ignores WindowStartupLocation.CenterOwner when Window.Owner is Nothing and only WindowInteropHelper.Owner is set.</summary>
        Friend Sub CenterOverOwner()
            If _clamping OrElse Owner IsNot Nothing OrElse _ownerHandle = IntPtr.Zero Then Return
            If WindowStartupLocation <> WindowStartupLocation.CenterOwner Then Return
            If WindowState <> WindowState.Normal Then Return
            Dim hwnd As IntPtr = New WindowInteropHelper(Me).Handle
            If hwnd = IntPtr.Zero OrElse ShellNative.IsMaximizedOrMinimized(hwnd) Then Return
            Dim current As Int32Rect = WindowRectReader.Invoke(hwnd)
            Dim ownerRect As Int32Rect = WindowRectReader.Invoke(_ownerHandle)
            Dim work As Int32Rect = WorkAreaReader.Invoke(_ownerHandle)
            Dim centered As Int32Rect = CenterRectOverOwner(current, ownerRect, work)
            If centered.X <> current.X OrElse centered.Y <> current.Y Then
                _clamping = True
                Try
                    WindowMover.Invoke(hwnd, New Int32Rect(centered.X, centered.Y, 0, 0))
                Finally
                    _clamping = False
                End Try
            End If
        End Sub

        Friend Shared Function CenterRectOverOwner(current As Int32Rect, ownerRect As Int32Rect, work As Int32Rect) As Int32Rect
            If current.IsEmpty OrElse current.Width <= 0 OrElse current.Height <= 0 Then Return current
            Dim hasWork As Boolean = Not work.IsEmpty AndAlso work.Width > 0 AndAlso work.Height > 0
            Dim hasOwner As Boolean = Not ownerRect.IsEmpty AndAlso ownerRect.Width > 0 AndAlso ownerRect.Height > 0
            If hasOwner AndAlso hasWork Then
                Dim ownerIntersectsWork As Boolean =
                    ownerRect.X < work.X + work.Width AndAlso
                    ownerRect.X + ownerRect.Width > work.X AndAlso
                    ownerRect.Y < work.Y + work.Height AndAlso
                    ownerRect.Y + ownerRect.Height > work.Y
                If Not ownerIntersectsWork Then hasOwner = False
            End If
            Dim target As Int32Rect = If(hasOwner, ownerRect, If(hasWork, work, Int32Rect.Empty))
            If target.IsEmpty Then Return current
            Dim x As Integer = target.X + (target.Width - current.Width) \ 2
            Dim y As Integer = target.Y + (target.Height - current.Height) \ 2
            If hasWork Then
                x = If(current.Width >= work.Width,
                       work.X,
                       Math.Max(work.X, Math.Min(x, work.X + work.Width - current.Width)))
                y = If(current.Height >= work.Height,
                       work.Y,
                       Math.Max(work.Y, Math.Min(y, work.Y + work.Height - current.Height)))
            End If
            Return New Int32Rect(x, y, current.Width, current.Height)
        End Function

        Private Sub OnDialogSizeChanged(sender As Object, e As SizeChangedEventArgs)
            If e.WidthChanged OrElse e.HeightChanged Then
                ClampToWorkArea()
            End If
        End Sub

        ''' <summary>Keeps an on-screen dialog inside its monitor work area after expanding or resizing.</summary>
        Friend Sub ClampToWorkArea()
            If _clamping OrElse Not IsLoaded Then Return
            Dim hwnd As IntPtr = New WindowInteropHelper(Me).Handle
            If hwnd = IntPtr.Zero OrElse WindowState <> WindowState.Normal OrElse ShellNative.IsMaximizedOrMinimized(hwnd) Then Return
            Dim current As Int32Rect = WindowRectReader.Invoke(hwnd)
            Dim work As Int32Rect = WorkAreaReader.Invoke(hwnd)
            Dim clamped As Int32Rect = ClampRectToWorkArea(current, work)
            If clamped.X <> current.X OrElse clamped.Y <> current.Y Then
                _clamping = True
                Try
                    WindowMover.Invoke(hwnd, New Int32Rect(clamped.X, clamped.Y, 0, 0))
                Finally
                    _clamping = False
                End Try
            End If
        End Sub

        Friend Shared Function ClampRectToWorkArea(current As Int32Rect, work As Int32Rect) As Int32Rect
            If current.IsEmpty OrElse current.Width <= 0 OrElse current.Height <= 0 Then Return current
            If work.IsEmpty OrElse work.Width <= 0 OrElse work.Height <= 0 Then Return current
            ' Leave intentionally off-screen windows (e.g. headless test hosts at -20000) untouched.
            Dim intersects As Boolean =
                current.X < work.X + work.Width AndAlso
                current.X + current.Width > work.X AndAlso
                current.Y < work.Y + work.Height AndAlso
                current.Y + current.Height > work.Y
            If Not intersects Then Return current

            Dim x As Integer = If(current.Width >= work.Width,
                                  work.X,
                                  Math.Max(work.X, Math.Min(current.X, work.X + work.Width - current.Width)))
            Dim y As Integer = If(current.Height >= work.Height,
                                  work.Y,
                                  Math.Max(work.Y, Math.Min(current.Y, work.Y + work.Height - current.Height)))
            Return New Int32Rect(x, y, current.Width, current.Height)
        End Function

        Friend Shared Function ClampWidthToWorkArea(desiredWidth As Double, workWidth As Double) As Double
            If Double.IsNaN(workWidth) OrElse Double.IsInfinity(workWidth) OrElse workWidth <= 0.0 Then
                Return desiredWidth
            End If
            Return Math.Min(desiredWidth, workWidth * 0.9)
        End Function

        Private Sub ApplyWorkAreaLimits(widthKind As DialogWidth, m As KitMetrics, refHwnd As IntPtr, dpiScale As Double, applyWidth As Boolean)
            Dim work As Rect = ActiveWorkArea(refHwnd, dpiScale)
            Dim baseW As Double = TargetWidth(widthKind, m)
            Dim minTargetW As Double = If(widthKind = DialogWidth.ExtraWide, m.DialogWide, baseW)
            Dim hasWorkWidth As Boolean = Not Double.IsNaN(work.Width) AndAlso Not Double.IsInfinity(work.Width) AndAlso work.Width > 0.0
            Dim limitW As Double = If(hasWorkWidth, Math.Max(200.0, work.Width * 0.9), Math.Max(baseW, minTargetW))
            Dim clampedW As Double = ClampWidthToWorkArea(baseW, work.Width)
            Dim floorW As Double = ClampWidthToWorkArea(minTargetW, work.Width)
            If applyWidth Then
                Dim nextMinW As Double = Math.Min(floorW, limitW)
                Dim nextMaxW As Double = Math.Max(nextMinW, limitW)
                ' Lower MinWidth before updating MaxWidth so WPF never coerces to a stale bound.
                If nextMinW < MinWidth Then MinWidth = nextMinW
                MaxWidth = nextMaxW
                MinWidth = nextMinW
                Width = Math.Max(nextMinW, Math.Min(clampedW, nextMaxW))
            Else
                If MinWidth > limitW Then MinWidth = limitW
                MaxWidth = Math.Max(MinWidth, limitW)
            End If
            MaxHeight = Math.Max(200.0, work.Height * 0.9)
        End Sub

        Private Function ActiveWorkArea(refHwnd As IntPtr, dpiScale As Double) As Rect
            If refHwnd <> IntPtr.Zero Then
                Dim px As Int32Rect = WorkAreaReader.Invoke(refHwnd)
                Dim scale As Double = If(dpiScale > 0.0, dpiScale, ShellNative.DpiScaleOf(refHwnd))
                If px.HasArea AndAlso scale > 0.0 Then
                    Return New Rect(px.X / scale, px.Y / scale, px.Width / scale, px.Height / scale)
                End If
            End If
            Return SystemParameters.WorkArea
        End Function

        Private Sub OnViewAnswersChanged(sender As Object, e As EventArgs)
            SyncAnswers()
        End Sub

        Private Async Sub OnBarAnswered(sender As Object, e As AnswerEventArgs)
            Await HandleAnswerAsync(e.Answer)
        End Sub

        Private Async Function HandleAnswerAsync(answer As DialogAnswer) As Task
            If _busy OrElse answer Is Nothing OrElse Not answer.Enabled Then Return
            If answer.OnPress IsNot Nothing Then
                SetBusy(True)
                Try
                    Try
                        answer.OnPress.Invoke()
                    Catch ex As Exception
                        Dim failureMessage As String = KitErrorReporting.ReportCommandFailure(_host, $"Dialog {_spec.Id}/{answer.Id}", $"{_spec.Id}/{answer.Id}", ex, "Command failed.")
                        ShowLine(failureMessage, Tone.Danger)
                    End Try
                Finally
                    SetBusy(False)
                End Try
                Return
            End If
            SetBusy(True)
            Try
                Dim result As DialogOutcome = Nothing
                Try
                    result = Await _view.AnswerAsync(answer)
                Catch ex As Exception
                    Dim failureMessage As String = KitErrorReporting.ReportCommandFailure(_host, $"Dialog {_spec.Id}/{answer.Id}", $"{_spec.Id}/{answer.Id}", ex, "Command failed.")
                    ShowLine(failureMessage, Tone.Danger)
                    Return
                End Try

                If result IsNot Nothing Then
                    CloseWithOutcome(result)
                End If
            Finally
                SetBusy(False)
            End Try
        End Function

        Private Async Sub OnDialogPreviewKeyDown(sender As Object, e As KeyEventArgs)
            If e.Handled Then Return
            If e.Key = Key.F1 AndAlso Keyboard.Modifiers = ModifierKeys.None Then
                If OpenHelp(TryCast(Keyboard.FocusedElement, DependencyObject)) Then e.Handled = True
                Return
            End If

            ' FMSWIN-1153: a shortcut well that is listening owns Enter and Esc; this handler tunnels ahead of it.
            If e.Key = Key.Enter OrElse e.Key = Key.Escape Then
                Dim well = TryCast(Keyboard.FocusedElement, ShortcutBox)
                If well IsNot Nothing AndAlso (well.IsCapturing OrElse well.TestsKeys) Then Return
            End If

            ' FMSWIN-1205: let Page Down / Page Up scroll a ReportDialog body from answer buttons or read-only value boxes.
            If TryScrollReportBody(e.Key, Keyboard.Modifiers, TryCast(Keyboard.FocusedElement, DependencyObject)) Then
                e.Handled = True
                Return
            End If

            If e.Key = Key.Escape AndAlso Keyboard.Modifiers = ModifierKeys.None Then
                Dim answers = CurrentAnswers()
                Dim cancelIdx = AnswerRules.CancelIndex(answers)
                If cancelIdx >= 0 AndAlso cancelIdx < answers.Count Then
                    e.Handled = True
                    Await HandleAnswerAsync(answers(cancelIdx))
                End If
                Return
            End If

            If e.Key = Key.Enter AndAlso Keyboard.Modifiers = ModifierKeys.None Then
                If TypeOf _spec Is ReportDialog AndAlso Not _spec.Modal Then Return
                Dim focusedTb = TryCast(Keyboard.FocusedElement, TextBox)
                If focusedTb IsNot Nothing AndAlso focusedTb.AcceptsReturn Then Return
                If TypeOf Keyboard.FocusedElement Is Button Then Return

                Dim answers = CurrentAnswers()
                Dim defIdx = AnswerRules.DefaultIndex(answers)
                If defIdx >= 0 AndAlso defIdx < answers.Count Then
                    e.Handled = True
                    Await HandleAnswerAsync(answers(defIdx))
                End If
            End If
        End Sub

        Private Function TryScrollReportBody(key As Key, modifiers As ModifierKeys, focused As DependencyObject) As Boolean
            If modifiers <> ModifierKeys.None Then Return False
            If key <> Key.PageDown AndAlso key <> Key.PageUp Then Return False
            If Not (TypeOf _spec Is ReportDialog) Then Return False
            If _bodyScroll Is Nothing OrElse _bodyScroll.VerticalScrollBarVisibility = ScrollBarVisibility.Disabled Then Return False
            If _bodyScroll.ScrollableHeight <= 0.0 Then Return False
            If IsInsideSelfScrollingControl(focused) Then Return False

            If key = Key.PageDown Then
                _bodyScroll.PageDown()
            Else
                _bodyScroll.PageUp()
            End If
            Return True
        End Function

        Private Function IsInsideSelfScrollingControl(element As DependencyObject) As Boolean
            Dim cur As DependencyObject = element
            While cur IsNot Nothing AndAlso Not Object.ReferenceEquals(cur, _bodyScroll)
                If TypeOf cur Is Sza.UiKit.Controls.KitList OrElse TypeOf cur Is Primitives.Selector Then
                    Return True
                End If
                Dim sv = TryCast(cur, ScrollViewer)
                If sv IsNot Nothing AndAlso sv.ScrollableHeight > 0.0 Then
                    Return True
                End If
                cur = If(TypeOf cur Is Visual OrElse TypeOf cur Is System.Windows.Media.Media3D.Visual3D,
                         VisualTreeHelper.GetParent(cur),
                         LogicalTreeHelper.GetParent(cur))
            End While
            Return False
        End Function

        Private Sub OnDialogClosing(sender As Object, e As CancelEventArgs)
            If _closingByOutcome Then Return
            If _busy Then
                e.Cancel = True
                Return
            End If
            Dim answers = CurrentAnswers()
            Dim cancelIdx = AnswerRules.CancelIndex(answers)
            If cancelIdx < 0 OrElse cancelIdx >= answers.Count Then
                e.Cancel = True
                Return
            End If
            Dim cancelAns = answers(cancelIdx)
            Dim progress = TryCast(_view, ProgressView)
            If progress IsNot Nothing AndAlso progress.IsJobActive Then
                ' The close box on a running job is the cancel answer, the same path Esc takes.
                e.Cancel = True
                If Not progress.IsCommitted Then RouteCloseToCancelAsync(cancelAns)
                Return
            End If
            If _outcome Is Nothing Then
                _outcome = New DialogOutcome(cancelAns.Id, cancelAns.Role, False, Nothing, Nothing)
            End If
        End Sub

        Private Async Sub RouteCloseToCancelAsync(cancelAnswer As DialogAnswer)
            Try
                Await HandleAnswerAsync(cancelAnswer)
            Catch ex As Exception
                System.Diagnostics.Trace.TraceError("Dialog {0}: close routing: {1}: {2}", _spec.Id, ex.GetType().Name, ex.Message)
            End Try
        End Sub

        Private Sub OnDialogClosed(sender As Object, e As EventArgs)
            SetHelpButton(Nothing)
            RemoveHandler SizeChanged, AddressOf OnDialogSizeChanged
            RemoveHandler _view.AnswersChanged, AddressOf OnViewAnswersChanged
            _view.Closed()
        End Sub

        Protected Overrides Sub OnDpiChanged(oldDpi As DpiScale, newDpi As DpiScale)
            MyBase.OnDpiChanged(oldDpi, newDpi)
            EditorHooks.ResetTextBoxLineMetrics(Me)
            Dim hwnd As IntPtr = New WindowInteropHelper(Me).Handle
            If hwnd <> IntPtr.Zero AndAlso Not (TypeOf _view Is HandOverView) Then
                ApplyWorkAreaLimits(_spec.Width, CurrentMetrics(), hwnd, newDpi.DpiScaleX, applyWidth:=False)
            End If
            ClampToWorkArea()
        End Sub

        Private Function CurrentMetrics() As KitMetrics
            Return If(_host?.Metrics(), KitMetrics.ForProfile(KitProfile.Compact, 1.0))
        End Function

        Friend Shared Function TargetWidth(widthKind As DialogWidth, m As KitMetrics) As Double
            Select Case widthKind
                Case DialogWidth.ExtraWide : Return m.DialogExtraWide
                Case DialogWidth.Wide : Return m.DialogWide
                Case DialogWidth.Medium : Return m.DialogMedium
                Case Else : Return m.DialogNarrow
            End Select
        End Function

    End Class

End Namespace
