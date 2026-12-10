Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows
Imports System.Windows.Automation
Imports System.Windows.Controls
Imports Sza.UiKit.Host
Imports Sza.UiKit.Model

Namespace Dialogs

    ''' <summary>D4 - secret prompt: masked PasswordBox (never TextBox, never reveal control),
    ''' optional repeat confirmation, optional Remember checkbox. Secret leaves only via Check.</summary>
    Friend NotInheritable Class SecretView
        Implements IDialogView

        Private ReadOnly _spec As SecretDialog
        Private ReadOnly _host As IKitHost
        Private ReadOnly _root As StackPanel
        Private ReadOnly _passwordBox As PasswordBox
        Private ReadOnly _confirmBox As PasswordBox
        Private ReadOnly _errorText As TextBlock
        Private ReadOnly _rememberCheck As CheckBox
        Private ReadOnly _answers As DialogAnswer()
        Private _dialog As KitDialog
        Private _checkCts As CancellationTokenSource
        Private _emptyNoticeShown As Boolean

        Public Event AnswersChanged As EventHandler Implements IDialogView.AnswersChanged

        Friend Sub New(spec As SecretDialog, host As IKitHost)
            If spec Is Nothing Then Throw New ArgumentNullException(NameOf(spec))
            _spec = spec
            _host = host
            _answers = If(spec.Answers IsNot Nothing AndAlso spec.Answers.Length > 0,
                          spec.Answers,
                          AnswerRules.Defaults(spec, host?.Strings))

            Dim m = If(host?.Metrics(), KitMetrics.ForProfile(KitProfile.Compact, 1.0))
            Dim strings = host?.Strings
            _root = New StackPanel With {.Orientation = Orientation.Vertical}

            If Not String.IsNullOrEmpty(spec.Subject) Then
                Dim subjTb As New TextBlock With {
                    .TextWrapping = TextWrapping.Wrap,
                    .Margin = New Thickness(0, 0, 0, m.Gap)
                }
                KitBidi.SetText(subjTb, spec.Subject)
                subjTb.SetResourceReference(TextBlock.ForegroundProperty, "Theme.TextPrimary")
                _root.Children.Add(subjTb)
            End If

            If Not String.IsNullOrEmpty(spec.FieldCaption) Then
                Dim capTb As New TextBlock With {
                    .Text = spec.FieldCaption,
                    .Margin = New Thickness(0, 0, 0, m.GroupGap)
                }
                capTb.SetResourceReference(TextBlock.ForegroundProperty, "Theme.TextPrimary")
                _root.Children.Add(capTb)
            End If

            _passwordBox = New PasswordBox With {
                .MinHeight = m.ControlHeight,
                .VerticalContentAlignment = VerticalAlignment.Center
            }
            _passwordBox.SetResourceReference(FrameworkElement.StyleProperty, "Dialog.SecretBox")
            AutomationProperties.SetAutomationId(_passwordBox, "secret-input")
            AutomationProperties.SetName(_passwordBox, If(spec.FieldCaption, spec.Title))
            AddHandler _passwordBox.PasswordChanged, AddressOf OnPasswordChanged
            _root.Children.Add(_passwordBox)

            If Not String.IsNullOrEmpty(spec.Hint) Then
                Dim hintTb As New TextBlock With {
                    .TextWrapping = TextWrapping.Wrap,
                    .Margin = New Thickness(0, m.GroupGap, 0, 0)
                }
                KitBidi.SetText(hintTb, spec.Hint)
                hintTb.SetResourceReference(TextBlock.ForegroundProperty, "Theme.TextMuted")
                _root.Children.Add(hintTb)
            End If

            If spec.Confirm Then
                Dim repCaption As String = If(strings?.SecretRepeat, "Repeat")
                Dim repTb As New TextBlock With {
                    .Text = repCaption,
                    .Margin = New Thickness(0, m.Gap, 0, m.GroupGap)
                }
                repTb.SetResourceReference(TextBlock.ForegroundProperty, "Theme.TextPrimary")
                _root.Children.Add(repTb)

                _confirmBox = New PasswordBox With {
                    .MinHeight = m.ControlHeight,
                    .VerticalContentAlignment = VerticalAlignment.Center
                }
                _confirmBox.SetResourceReference(FrameworkElement.StyleProperty, "Dialog.SecretBox")
                AutomationProperties.SetAutomationId(_confirmBox, "secret-confirm")
                AutomationProperties.SetName(_confirmBox, repCaption)
                _root.Children.Add(_confirmBox)
            End If

            _errorText = New TextBlock With {
                .TextWrapping = TextWrapping.Wrap,
                .Margin = New Thickness(0, m.GroupGap, 0, 0),
                .Visibility = Visibility.Collapsed
            }
            _errorText.SetResourceReference(TextBlock.ForegroundProperty, "Theme.DangerInk")
            _root.Children.Add(_errorText)
            If Not String.IsNullOrEmpty(spec.InitialMessage) Then
                ShowError(spec.InitialMessage)
            End If

            If spec.Remember IsNot Nothing Then
                _rememberCheck = New CheckBox With {
                    .Content = spec.Remember.Caption,
                    .IsChecked = spec.Remember.InitialChecked,
                    .Margin = New Thickness(0, m.Gap, 0, 0),
                    .HorizontalAlignment = HorizontalAlignment.Left
                }
                _rememberCheck.SetResourceReference(FrameworkElement.StyleProperty, "Kit.CheckBox")
                _root.Children.Add(_rememberCheck)
            End If
        End Sub

        Friend ReadOnly Property SecretBox As PasswordBox
            Get
                Return _passwordBox
            End Get
        End Property

        Friend ReadOnly Property ConfirmSecretBox As PasswordBox
            Get
                Return _confirmBox
            End Get
        End Property

        Friend ReadOnly Property ErrorMessage As String
            Get
                Return KitBidi.ShownText(_errorText)
            End Get
        End Property

        Public ReadOnly Property Content As FrameworkElement Implements IDialogView.Content
            Get
                Return _root
            End Get
        End Property

        Public ReadOnly Property Answers As IReadOnlyList(Of DialogAnswer) Implements IDialogView.Answers
            Get
                Return _answers
            End Get
        End Property

        Public ReadOnly Property LeadingCommands As IReadOnlyList(Of FrameworkElement) Implements IDialogView.LeadingCommands
            Get
                Return Array.Empty(Of FrameworkElement)()
            End Get
        End Property

        Public ReadOnly Property InitialFocus As IInputElement Implements IDialogView.InitialFocus
            Get
                Return _passwordBox
            End Get
        End Property

        Public ReadOnly Property Resizable As Boolean Implements IDialogView.Resizable
            Get
                Return False
            End Get
        End Property

        Public Async Function AnswerAsync(answer As DialogAnswer) As Task(Of DialogOutcome) Implements IDialogView.AnswerAsync
            If answer.Role = AnswerRole.Cancel Then
                CancelPendingCheck()
                Return New DialogOutcome(answer.Id, answer.Role, False, Nothing, Nothing)
            End If

            Dim secret As String = If(_passwordBox.Password, "")
            Dim strings = _host?.Strings
            If secret.Length = 0 AndAlso Not String.IsNullOrEmpty(_spec.EmptyNotice) Then
                If Not _emptyNoticeShown Then
                    _emptyNoticeShown = True
                    ShowError(_spec.EmptyNotice)
                    RefocusSecret()
                    Return Nothing
                End If
                _emptyNoticeShown = False
            End If
            If _spec.MinLength > 0 AndAlso secret.Length < _spec.MinLength Then
                ShowError(If(strings IsNot Nothing, strings.SecretTooShort(_spec.MinLength), "Too short."))
                RefocusSecret()
                Return Nothing
            End If

            If _spec.Confirm AndAlso _confirmBox IsNot Nothing Then
                Dim repeatVal As String = If(_confirmBox.Password, "")
                If Not String.Equals(secret, repeatVal, StringComparison.Ordinal) Then
                    ShowError(If(strings?.SecretMismatch, "Entries do not match."))
                    RefocusSecret()
                    Return Nothing
                End If
            End If

            ShowError("")
            _dialog?.ShowLine(If(strings?.Checking, "Checking.."), Tone.Info)

            CancelPendingCheck()
            _checkCts = New CancellationTokenSource()
            Dim checkToken = _checkCts.Token
            Dim problem As String = Nothing
            Try
                If _spec.Check IsNot Nothing Then
                    problem = Await _spec.Check.Invoke(secret, checkToken)
                End If
            Catch ex As OperationCanceledException
                If Not checkToken.IsCancellationRequested Then _dialog?.ShowLine("", Tone.Neutral)
                Return Nothing
            End Try
            If checkToken.IsCancellationRequested Then Return Nothing

            _dialog?.ShowLine("", Tone.Neutral)
            If Not String.IsNullOrEmpty(problem) Then
                ShowError(problem)
                RefocusSecret()
                Return Nothing
            End If

            Dim rememberChecked As Boolean = If(_rememberCheck IsNot Nothing, _rememberCheck.IsChecked.GetValueOrDefault(False), False)
            Return New DialogOutcome(answer.Id, answer.Role, rememberChecked, Nothing, Nothing)
        End Function

        Public Sub Opened(dialog As KitDialog) Implements IDialogView.Opened
            _dialog = dialog
        End Sub

        Public Sub Closed() Implements IDialogView.Closed
            CancelPendingCheck()
            _passwordBox.Clear()
            _confirmBox?.Clear()
        End Sub

        Private Sub OnPasswordChanged(sender As Object, e As RoutedEventArgs)
            If _emptyNoticeShown Then
                _emptyNoticeShown = False
                ShowError("")
            End If
        End Sub

        Private Sub ShowError(message As String)
            KitBidi.SetText(_errorText, If(message, ""))
            _errorText.Visibility = If(String.IsNullOrEmpty(message), Visibility.Collapsed, Visibility.Visible)
        End Sub

        Private Sub RefocusSecret()
            _passwordBox.Focus()
            _passwordBox.SelectAll()
        End Sub

        Private Sub CancelPendingCheck()
            If _checkCts IsNot Nothing Then
                Try
                    _checkCts.Cancel()
                    _checkCts.Dispose()
                Catch
                End Try
                _checkCts = Nothing
            End If
        End Sub

    End Class

End Namespace
