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
        Private ReadOnly _bodyScroll As ScrollViewer
        Private ReadOnly _bodyHost As ContentControl
        Private ReadOnly _noteLine As NoteLine
        Private ReadOnly _answerBar As AnswerBar
        Private _spec As DialogSpec
        Private _view As IDialogView
        Private _outcome As DialogOutcome
        Private _busy As Boolean
        Private _closingByOutcome As Boolean
        Private _ownerHandle As IntPtr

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
            _bodyHost = parts.BodyHost
            _bodyScroll = parts.BodyScroll
            _noteLine = parts.NoteLine
            _answerBar = parts.Bar
            AddHandler _answerBar.Answered, AddressOf OnBarAnswered

            Content = parts.Root

            AttachView(spec, view)

            AddHandler Loaded, AddressOf OnDialogLoaded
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
            AttachView(newSpec, newView)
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
            End If
        End Sub

        Private Sub AttachView(spec As DialogSpec, view As IDialogView)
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
            Dim baseW As Double = TargetWidth(spec.Width, m)
            Dim work = SystemParameters.WorkArea
            MinWidth = baseW
            Width = baseW
            MaxWidth = Math.Max(baseW, work.Width * 0.9)
            MaxHeight = Math.Max(200.0, work.Height * 0.9)

            _bodyHost.Content = view.Content
            AddHandler view.AnswersChanged, AddressOf OnViewAnswersChanged
            SyncAnswers()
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
        End Sub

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
                        System.Diagnostics.Trace.TraceError("Dialog {0}/{1}: {2}: {3}", _spec.Id, answer.Id, ex.GetType().Name, ex.Message)
                        ShowLine(If(_host?.Strings?.CommandFailed, "Command failed."), Tone.Danger)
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
                    System.Diagnostics.Trace.TraceError("Dialog {0}/{1}: {2}: {3}", _spec.Id, answer.Id, ex.GetType().Name, ex.Message)
                    ShowLine(If(_host?.Strings?.CommandFailed, "Command failed."), Tone.Danger)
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
                If HelpRoute.OpenDialog(_host, _spec.HelpSurface, _spec.HelpAnchor,
                                        TryCast(Keyboard.FocusedElement, DependencyObject)) Then e.Handled = True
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
            RemoveHandler _view.AnswersChanged, AddressOf OnViewAnswersChanged
            _view.Closed()
        End Sub

        Protected Overrides Sub OnDpiChanged(oldDpi As DpiScale, newDpi As DpiScale)
            MyBase.OnDpiChanged(oldDpi, newDpi)
            EditorHooks.ResetTextBoxLineMetrics(Me)
        End Sub

        Private Function CurrentMetrics() As KitMetrics
            Return If(_host?.Metrics(), KitMetrics.ForProfile(KitProfile.Compact, 1.0))
        End Function

        Friend Shared Function TargetWidth(widthKind As DialogWidth, m As KitMetrics) As Double
            Select Case widthKind
                Case DialogWidth.Wide : Return m.DialogWide
                Case DialogWidth.Medium : Return m.DialogMedium
                Case Else : Return m.DialogNarrow
            End Select
        End Function

    End Class

End Namespace
