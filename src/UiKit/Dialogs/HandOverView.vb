Imports System.Globalization
Imports System.IO
Imports System.Text
Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows
Imports System.Windows.Automation
Imports System.Windows.Automation.Peers
Imports System.Windows.Automation.Provider
Imports System.Windows.Controls
Imports System.Windows.Input
Imports System.Windows.Interop
Imports System.Windows.Media
Imports System.Windows.Threading
Imports Sza.UiKit.Controls
Imports Sza.UiKit.Host
Imports Sza.UiKit.Lists
Imports Sza.UiKit.Model
Imports Sza.UiKit.Rows
Imports Microsoft.Win32

Namespace Dialogs

    ''' <summary>D8 - show-once hand-over dialog (secret, invitation, QR, expiry). With HandOverDialog.QrImage
    ''' the picture is the dialog's subject: it opens large, follows the window size and acts on a click.</summary>
    Friend NotInheritable Class HandOverView
        Implements IDialogView

        Private Const QrEdgeUnits As Double = 160.0
        Private Const PictureEdgeSlack As Double = 24.0    ' room left between the largest picture and the screen edge
        Private Const SideTolerance As Double = 1.5        ' layout rounding moves a side by up to a device pixel
        Private Const MaskedPlaceholder As String = "●●●●-●●●●-●●●●-●●●●"

        ''' <summary>Text -> QR picture of the given edge in device pixels. Set once by the adapter; Nothing =
        ''' ShowQr draws nothing.</summary>
        Friend Shared Property QrProvider As Func(Of String, Integer, ImageSource)
            Get
                Return KitDialogs.QrProvider
            End Get
            Set(value As Func(Of String, Integer, ImageSource))
                KitDialogs.QrProvider = value
            End Set
        End Property

        ''' <summary>True while the probe or the capture runner builds frames: a secret value is drawn as a
        ''' fixed placeholder. Set by specification 05's runner.</summary>
        Friend Shared Property MaskSecrets As Boolean

        ''' <summary>Optional UTC/local clock override for tests; Nothing uses DateTime.UtcNow / DateTime.Now.</summary>
        Friend Shared Property ClockProvider As Func(Of (Utc As DateTime, Local As DateTime))

        Private ReadOnly _spec As HandOverDialog
        Private ReadOnly _host As IKitHost
        Private ReadOnly _root As Panel
        Private ReadOnly _valueBox As HandOverValueBox      ' Nothing when the value is not drawn
        Private ReadOnly _qrHost As Border                  ' the code encoded from the value
        Private ReadOnly _picture As QrPicture              ' the product's own picture
        Private ReadOnly _square As QrSquare
        Private ReadOnly _expiredNote As NoteLine
        Private ReadOnly _expiryText As TextBlock
        Private ReadOnly _waitingText As TextBlock
        Private ReadOnly _modeDraft As DraftValues
        Private _answers As DialogAnswer()
        Private _dialog As KitDialog
        Private _expiryTimer As DispatcherTimer
        Private _receiveCts As CancellationTokenSource
        Private _refreshCts As CancellationTokenSource
        Private _expired As Boolean
        Private _pictureFailed As Boolean
        Private _hasValue As Boolean = True
        Private _closed As Boolean
        Private _copyVersion As Integer

        Public Event AnswersChanged As EventHandler Implements IDialogView.AnswersChanged

        Friend Sub New(spec As HandOverDialog, host As IKitHost)
            If spec Is Nothing Then Throw New ArgumentNullException(NameOf(spec))
            _spec = spec
            _host = host

            Dim m = CurrentMetrics()
            ' A supplied picture takes the height that is left, so its frame is a grid with one star row.
            _root = If(IsPictureFrame, DirectCast(New Grid(), Panel), New StackPanel())

            If Not String.IsNullOrEmpty(spec.Subject) Then
                Dim subj As New TextBlock With {
                    .TextWrapping = TextWrapping.Wrap,
                    .Margin = New Thickness(0, 0, 0, m.GroupGap)
                }
                KitBidi.SetText(subj, spec.Subject)
                AddRow(subj)
            End If

            If spec.Mode IsNot Nothing Then
                _modeDraft = New DraftValues()
                Dim modeGroup As New SettingGroup("mode", String.Empty) With {
                    .Collapsible = False,
                    .Rows = New SettingBase() {spec.Mode}
                }
                Dim modeRows As New KitRows({modeGroup}, Nothing, If(host, Shell.KitApp.Host)) With {
                    .FrameDraft = _modeDraft,
                    .Margin = New Thickness(0, 0, 0, m.GroupGap)
                }
                Dim stack = modeRows.Stack
                If stack IsNot Nothing Then
                    For Each g In stack.Groups
                        g.OpenForVisit()
                    Next
                End If
                AddHandler _modeDraft.Changed, AddressOf OnModeDraftChanged
                AddRow(modeRows)
            End If

            If spec.ValueVisible Then
                _valueBox = New HandOverValueBox(spec.IsSecret) With {
                    .IsReadOnly = True,
                    .FlowDirection = FlowDirection.LeftToRight,
                    .FontFamily = New FontFamily("Consolas"),
                    .TextWrapping = TextWrapping.Wrap,
                    .MinHeight = m.ControlHeight,
                    .Margin = New Thickness(0, 0, 0, m.GroupGap)
                }
                _valueBox.SetResourceReference(FrameworkElement.StyleProperty, "Dialog.HandOverValue")
                AutomationProperties.SetAutomationId(_valueBox, "handover-value")
                AutomationProperties.SetName(_valueBox, KitText.PlainText(If(spec.Subject, spec.Title)))
                ' Ctrl+C, Ctrl+Insert and the box's menu all raise this; a secret never takes the plain way out.
                If spec.IsSecret Then DataObject.AddCopyingHandler(_valueBox, AddressOf OnSecretCopying)
                AddRow(_valueBox)
            End If

            If Not String.IsNullOrEmpty(spec.Warning) Then
                Dim warn As New NoteLine(If(host, Shell.KitApp.Host)) With {
                    .Tone = Tone.Warning,
                    .Text = spec.Warning,
                    .Margin = New Thickness(0, 0, 0, m.GroupGap)
                }
                AddRow(warn)
            End If

            If IsPictureFrame Then
                _picture = New QrPicture(KitText.PlainText(If(spec.Subject, spec.Title)))
                _picture.FlowDirection = FlowDirection.LeftToRight   ' a code is never mirrored
                AddHandler _picture.Activated, AddressOf OnPictureActivated
                AddHandler _picture.Dismissed, AddressOf OnPictureDismissed
                _square = New QrSquare With {
                    .PreferredSide = EntrySide(SystemParameters.WorkArea.Height),
                    .Margin = New Thickness(0, 0, 0, m.GroupGap),
                    .Child = _picture
                }
                AddRow(_square, fills:=True)
            ElseIf spec.ShowQr Then
                Dim side As Double = QrEdgeUnits * m.Factor
                _qrHost = New Border With {
                    .Width = side,
                    .Height = side,
                    .HorizontalAlignment = HorizontalAlignment.Center,
                    .Margin = New Thickness(0, 0, 0, m.GroupGap)
                }
                _qrHost.SetResourceReference(Border.BorderThicknessProperty, "Metric.BorderThickness")
                _qrHost.SetResourceReference(Border.BorderBrushProperty, "Theme.Border")
                _qrHost.SetResourceReference(Border.BackgroundProperty, "Theme.SurfaceRaised")
                AddRow(_qrHost)
            End If

            If Not String.IsNullOrEmpty(spec.Description) Then
                Dim description As New TextBlock With {
                    .TextWrapping = TextWrapping.Wrap,
                    .Margin = New Thickness(0, 0, 0, m.GroupGap)
                }
                KitBidi.SetText(description, spec.Description)
                description.SetResourceReference(TextBlock.ForegroundProperty, "Theme.TextMuted")
                AddRow(description)
            End If

            If spec.ExpiresAt IsNot Nothing Then
                _expiredNote = New NoteLine(If(host, Shell.KitApp.Host)) With {
                    .Tone = Tone.Warning,
                    .Margin = New Thickness(0, 0, 0, m.GroupGap)
                }
                AddRow(_expiredNote)
                _expiryText = New TextBlock With {
                    .TextWrapping = TextWrapping.Wrap
                }
                _expiryText.SetResourceReference(TextBlock.ForegroundProperty, "Theme.TextMuted")
                AddRow(_expiryText)
            End If

            If spec.Receive IsNot Nothing AndAlso Not String.IsNullOrEmpty(spec.WaitingText) Then
                _waitingText = New TextBlock With {
                    .TextWrapping = TextWrapping.Wrap,
                    .Margin = New Thickness(0, m.ToolbarGap, 0, 0)
                }
                KitBidi.SetText(_waitingText, spec.WaitingText)
                _waitingText.SetResourceReference(TextBlock.ForegroundProperty, "Theme.TextMuted")
                AddRow(_waitingText)
            End If

            PopulateValueAndQr()
            UpdateExpiry()
            _answers = BuildAnswers()
        End Sub

        Private ReadOnly Property IsPictureFrame As Boolean
            Get
                Return _spec.ShowQr AndAlso _spec.QrImage IsNot Nothing
            End Get
        End Property

        Private Sub AddRow(element As UIElement, Optional fills As Boolean = False)
            Dim grid = TryCast(_root, Grid)
            If grid IsNot Nothing Then
                grid.RowDefinitions.Add(New RowDefinition With {
                    .Height = If(fills, New GridLength(1, GridUnitType.Star), GridLength.Auto)
                })
                Grid.SetRow(element, grid.RowDefinitions.Count - 1)
            End If
            _root.Children.Add(element)
        End Sub

        Friend ReadOnly Property ValueBox As TextBox
            Get
                Return _valueBox
            End Get
        End Property

        Friend ReadOnly Property Picture As QrPicture
            Get
                Return _picture
            End Get
        End Property

        Friend ReadOnly Property Square As QrSquare
            Get
                Return _square
            End Get
        End Property

        Friend ReadOnly Property IsExpired As Boolean
            Get
                Return _expired
            End Get
        End Property

        Friend ReadOnly Property ExpiryText As String
            Get
                Return If(_expiryText Is Nothing, String.Empty, _expiryText.Text)
            End Get
        End Property

        Friend ReadOnly Property ExpiredNoteText As String
            Get
                Return If(_expiredNote Is Nothing, String.Empty, _expiredNote.Text)
            End Get
        End Property

        Friend ReadOnly Property QrHostVisible As Boolean
            Get
                Return _qrHost IsNot Nothing AndAlso _qrHost.Visibility = Visibility.Visible
            End Get
        End Property

        ''' <summary>Remaining time until <paramref name="target"/>. UTC targets compare against <paramref name="nowUtc"/>;
        ''' local or unspecified targets compare against <paramref name="nowLocal"/> so a UTC expiry never mixes clocks.</summary>
        Friend Shared Function RemainingUntil(target As DateTime, nowUtc As DateTime, nowLocal As DateTime) As TimeSpan
            If target.Kind = DateTimeKind.Utc Then
                Return target - nowUtc
            End If
            Return target - nowLocal
        End Function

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
                If _valueBox IsNot Nothing Then Return _valueBox
                If _square IsNot Nothing AndAlso _square.Visibility = Visibility.Visible Then Return _picture
                Return Nothing
            End Get
        End Property

        Public ReadOnly Property Resizable As Boolean Implements IDialogView.Resizable
            Get
                Return IsPictureFrame
            End Get
        End Property

        Public Async Function AnswerAsync(answer As DialogAnswer) As Task(Of DialogOutcome) Implements IDialogView.AnswerAsync
            If String.Equals(answer.Id, "paste", StringComparison.Ordinal) AndAlso _spec.ReceiveFromClipboard IsNot Nothing Then
                Dim res As HandOverReceiveResult = Await _spec.ReceiveFromClipboard.Invoke()
                If res Is Nothing Then Return Nothing
                If Not String.IsNullOrEmpty(res.ErrorText) Then
                    _dialog?.ShowLine(res.ErrorText, Tone.Danger)
                    Return Nothing
                End If
                If Not String.IsNullOrEmpty(res.Text) Then
                    CancelReceive()
                    Return New DialogOutcome("ok", AnswerRole.Affirmative, False, Nothing, res.Text)
                End If
                Return Nothing
            End If

            If String.Equals(answer.Id, "refresh", StringComparison.Ordinal) AndAlso _spec.RefreshOnExpired IsNot Nothing Then
                Await RunRefreshAsync()
                Return Nothing
            End If

            If _spec.HandOff IsNot Nothing Then
                If String.Equals(answer.Id, "copy", StringComparison.Ordinal) Then
                    RunHandOff(HandOffParts.Copy)
                    Return Nothing
                End If
                If String.Equals(answer.Id, "save", StringComparison.Ordinal) Then
                    RunHandOff(HandOffParts.Save)
                    Return Nothing
                End If
            End If

            If String.Equals(answer.Id, "copy", StringComparison.Ordinal) Then
                If _expired Then Return Nothing
                Await CopyTextAsync(If(_spec.Value?.Invoke(), ""))
                Return Nothing
            End If

            If String.Equals(answer.Id, "save", StringComparison.Ordinal) Then
                If _expired Then Return Nothing
                Dim dlg As New SaveFileDialog With {
                    .FileName = If(_spec.SaveFileName, "value.txt")
                }
                Dim ok As Boolean? = If(_dialog IsNot Nothing, dlg.ShowDialog(_dialog), dlg.ShowDialog())
                If ok.GetValueOrDefault() AndAlso Not String.IsNullOrEmpty(dlg.FileName) Then
                    Dim raw = If(_spec.Value?.Invoke(), "")
                    File.WriteAllText(dlg.FileName, raw, New UTF8Encoding(False))
                End If
                Return Nothing
            End If

            If answer.Role = AnswerRole.Cancel Then
                CancelReceive()
                CancelRefresh()
            End If
            Return New DialogOutcome(answer.Id, answer.Role, False, Nothing, Nothing)
        End Function

        ''' <summary>The side a supplied picture opens with, from the height of the screen's work area.</summary>
        Friend Shared Function EntrySide(workHeight As Double) As Double
            Return Math.Max(200.0, Math.Min(720.0, 0.9 * workHeight - 220.0))
        End Function

        ''' <summary>The step a click takes: twice the side while that fits, then the largest side that fits, then
        ''' back to the entry side.</summary>
        Friend Shared Function NextPictureSide(current As Double, entry As Double, largest As Double) As Double
            If current * 2.0 <= largest + SideTolerance Then Return Math.Min(current * 2.0, largest)
            If current < largest - SideTolerance Then Return largest
            Return Math.Min(entry, largest)
        End Function

        Private Async Function CopyTextAsync(text As String) As Task
            _copyVersion += 1
            Dim version As Integer = _copyVersion
            ' A secret leaves as it is; any other value leaves without a display mark.
            Dim payload As String = If(_spec.IsSecret, text, KitBidi.Plain(text))
            Dim res = Await KitClipboard.TrySetTextAsync(payload, _spec.IsSecret)
            If _closed OrElse version <> _copyVersion Then Return
            If res.Succeeded Then
                _dialog?.ShowLine(If(_spec.CopiedLine, If(_host?.Strings?.Copied, "Copied")), Tone.Ok)
            Else
                _dialog?.ShowLine(If(_spec.CopyFailedLine, If(_host?.Strings?.CommandFailed, "Command failed.")), Tone.Danger)
            End If
        End Function

        ' The box's own copy of a secret is replaced by the guarded one. A drag does not touch the clipboard.
        Private Async Sub OnSecretCopying(sender As Object, e As DataObjectCopyingEventArgs)
            If e.IsDragDrop Then Return
            e.CancelCommand()
            If _expired Then Return
            Dim selected As String = _valueBox.SelectedText
            If selected.Length = 0 Then Return
            Try
                Await CopyTextAsync(selected)
            Catch ex As Exception
                System.Diagnostics.Trace.TraceError("Dialog {0}: copy: {1}: {2}", _spec.Id, ex.GetType().Name, ex.Message)
                If Not _closed Then ShowFailure()
            End Try
        End Sub

        Private Sub RunHandOff(parts As HandOffParts)
            If _expired OrElse _spec.HandOff Is Nothing Then Return
            Try
                Dim report As HandOffReport = _spec.HandOff.Invoke(parts)
                If report IsNot Nothing Then _dialog?.ShowLine(report.Text, report.Tone)
            Catch ex As Exception
                System.Diagnostics.Trace.TraceError("Dialog {0}: hand-off: {1}: {2}", _spec.Id, ex.GetType().Name, ex.Message)
                ShowFailure()
            End Try
        End Sub

        Private Sub ShowFailure()
            _dialog?.ShowLine(If(_host?.Strings?.CommandFailed, "Command failed."), Tone.Danger)
        End Sub

        Private Sub OnPictureActivated(sender As Object, e As EventArgs)
            If _expired Then Return
            RunHandOff(HandOffParts.Save Or HandOffParts.Copy)
            StepPictureSide()
        End Sub

        Private Async Sub OnPictureDismissed(sender As Object, e As EventArgs)
            If _dialog Is Nothing Then Return
            Try
                Await _dialog.RunAnswerAsync("close")
            Catch ex As Exception
                System.Diagnostics.Trace.TraceError("Dialog {0}: close: {1}: {2}", _spec.Id, ex.GetType().Name, ex.Message)
            End Try
        End Sub

        ' Ctrl+C and Ctrl+S act without disabling the body, so the focus stays where it is.
        Private Async Sub OnPictureKeyDown(sender As Object, e As KeyEventArgs)
            If e.Handled OrElse Keyboard.Modifiers <> ModifierKeys.Control Then Return
            If e.Key = Key.C Then
                ' The value box copies its own selection.
                If _valueBox IsNot Nothing AndAlso _valueBox.IsKeyboardFocused Then Return
                e.Handled = True
                Dim copy = _answers.First(Function(a) String.Equals(a.Id, "copy", StringComparison.Ordinal))
                Try
                    Await AnswerAsync(copy)
                Catch ex As Exception
                    System.Diagnostics.Trace.TraceError("Dialog {0}: copy: {1}: {2}", _spec.Id, ex.GetType().Name, ex.Message)
                    ShowFailure()
                End Try
            ElseIf e.Key = Key.S AndAlso _spec.HandOff IsNot Nothing Then
                e.Handled = True
                RunHandOff(HandOffParts.Save)
            End If
        End Sub

        Private Sub OnPictureDialogSizeChanged(sender As Object, e As SizeChangedEventArgs)
            ' The user dragged the frame (WPF drops SizeToContent) or maximised it: the picture takes the room.
            Dim fill As Boolean = _dialog.SizeToContent = SizeToContent.Manual OrElse _dialog.WindowState = WindowState.Maximized
            If fill = _square.Fill Then Return
            _square.Fill = fill
            _square.InvalidateMeasure()
        End Sub

        Private Sub OpenPictureFrame()
            _dialog.LetBodyFill()
            AddHandler _dialog.PreviewKeyDown, AddressOf OnPictureKeyDown

            Dim work As Rect = PictureWorkArea()
            _dialog.MaxWidth = Math.Max(_dialog.MinWidth, work.Width)
            _dialog.MaxHeight = Math.Max(200.0, work.Height)
            If _square.Visibility = Visibility.Visible Then
                ApplyPictureSide(Math.Min(EntrySide(work.Height), LargestPictureSide(work)))
                _dialog.MinHeight = Math.Min(_dialog.MaxHeight, _dialog.ActualHeight - _square.Side + QrSquare.MinimumSide)
            End If
            AddHandler _dialog.SizeChanged, AddressOf OnPictureDialogSizeChanged
        End Sub

        Private Sub StepPictureSide()
            If _dialog Is Nothing OrElse _square Is Nothing OrElse _square.Visibility <> Visibility.Visible Then Return
            _dialog.UpdateLayout()   ' the report line above has just taken its height
            Dim current As Double = _square.Side
            Dim work As Rect = PictureWorkArea()
            If _dialog.WindowState = WindowState.Maximized Then
                _dialog.WindowState = WindowState.Normal
                _dialog.UpdateLayout()
            End If
            Dim largest As Double = LargestPictureSide(work)
            ApplyPictureSide(NextPictureSide(current, Math.Min(EntrySide(work.Height), largest), largest))
        End Sub

        ''' <summary>The largest side the screen holds together with everything else the frame draws.</summary>
        Private Function LargestPictureSide(work As Rect) As Double
            Dim chrome As Size = NonClientSize()
            Dim aroundW As Double = chrome.Width + 2.0 * CurrentMetrics().DialogPad
            Dim aroundH As Double = Math.Max(0.0, _dialog.ActualHeight - _square.ActualHeight)
            Return Math.Max(QrSquare.MinimumSide,
                            Math.Min(work.Width - aroundW, work.Height - aroundH) - PictureEdgeSlack)
        End Function

        Private Function NonClientSize() As Size
            Dim client = TryCast(_dialog.Content, FrameworkElement)
            If client Is Nothing OrElse client.ActualWidth <= 0 Then Return New Size(0, 0)
            Return New Size(Math.Max(0.0, _dialog.ActualWidth - client.ActualWidth),
                            Math.Max(0.0, _dialog.ActualHeight - client.ActualHeight))
        End Function

        ' Sizes the frame around a picture of this side, keeping the frame's centre; a frame that was on the
        ' screen stays wholly on it.
        Private Sub ApplyPictureSide(side As Double)
            Dim hwnd As IntPtr = New WindowInteropHelper(_dialog).Handle
            Dim before As Int32Rect = Shell.ShellNative.WindowRect(hwnd)

            Dim aroundW As Double = NonClientSize().Width + 2.0 * CurrentMetrics().DialogPad
            _square.Fill = False
            _square.PreferredSide = side
            _square.InvalidateMeasure()
            ' Back to SizeToContent first: a width change while the frame is user-sized would set Fill again.
            _dialog.SizeToContent = SizeToContent.Height
            _dialog.Width = Math.Min(_dialog.MaxWidth, Math.Max(_dialog.MinWidth, side + aroundW))
            _dialog.UpdateLayout()

            Dim after As Int32Rect = Shell.ShellNative.WindowRect(hwnd)
            If Not before.HasArea OrElse Not after.HasArea Then Return
            Dim centreX As Integer = before.X + before.Width \ 2
            Dim centreY As Integer = before.Y + before.Height \ 2
            Dim x As Integer = centreX - after.Width \ 2
            Dim y As Integer = centreY - after.Height \ 2
            Dim screen As Int32Rect = Shell.ShellNative.WorkAreaOf(hwnd)
            If screen.HasArea AndAlso centreX >= screen.X AndAlso centreX < screen.X + screen.Width AndAlso
               centreY >= screen.Y AndAlso centreY < screen.Y + screen.Height Then
                x = Math.Max(screen.X, Math.Min(x, screen.X + screen.Width - after.Width))
                y = Math.Max(screen.Y, Math.Min(y, screen.Y + screen.Height - after.Height))
            End If
            Shell.ShellNative.MoveWindow(hwnd, New Int32Rect(x, y, 0, 0))
        End Sub

        ''' <summary>The work area of the frame's monitor in device-independent units.</summary>
        Private Function PictureWorkArea() As Rect
            Dim hwnd As IntPtr = New WindowInteropHelper(_dialog).Handle
            If hwnd <> IntPtr.Zero Then
                Dim px As Int32Rect = Shell.ShellNative.WorkAreaOf(hwnd)
                Dim scale As Double = Shell.ShellNative.DpiScaleOf(hwnd)
                If px.HasArea AndAlso scale > 0 Then Return New Rect(px.X / scale, px.Y / scale, px.Width / scale, px.Height / scale)
            End If
            Return SystemParameters.WorkArea
        End Function

        Public Sub Opened(dialog As KitDialog) Implements IDialogView.Opened
            _dialog = dialog
            SyncActionButtons()
            If IsPictureFrame Then OpenPictureFrame()
            If _pictureFailed Then ShowFailure()
            If _spec.ExpiresAt IsNot Nothing AndAlso Not _expired Then
                StartExpiryTimer()
            End If
            If _spec.Receive IsNot Nothing Then
                Dim unused = RunReceiveAsync()
            End If
        End Sub

        Public Sub Closed() Implements IDialogView.Closed
            _closed = True
            CancelReceive()
            CancelRefresh()
            If _modeDraft IsNot Nothing Then
                RemoveHandler _modeDraft.Changed, AddressOf OnModeDraftChanged
            End If
            StopExpiryTimer()
            If _dialog IsNot Nothing AndAlso IsPictureFrame Then
                RemoveHandler _dialog.PreviewKeyDown, AddressOf OnPictureKeyDown
                RemoveHandler _dialog.SizeChanged, AddressOf OnPictureDialogSizeChanged
            End If
            ClearSecrets()
        End Sub

        Private Sub StartExpiryTimer()
            If _expiryTimer IsNot Nothing OrElse _closed OrElse _spec.ExpiresAt Is Nothing Then Return
            _expiryTimer = New DispatcherTimer With {.Interval = TimeSpan.FromSeconds(1)}
            AddHandler _expiryTimer.Tick, Sub(s, e) UpdateExpiry()
            _expiryTimer.Start()
        End Sub

        Private Sub StopExpiryTimer()
            If _expiryTimer IsNot Nothing Then
                _expiryTimer.Stop()
                _expiryTimer = Nothing
            End If
        End Sub

        Private Sub CancelRefresh()
            If _refreshCts IsNot Nothing Then
                Try
                    _refreshCts.Cancel()
                    _refreshCts.Dispose()
                Catch
                End Try
                _refreshCts = Nothing
            End If
        End Sub

        Private Sub RebuildAnswers()
            _answers = BuildAnswers()
            RaiseEvent AnswersChanged(Me, EventArgs.Empty)
        End Sub

        Private Function ExpiredDisplayText() As String
            If Not String.IsNullOrEmpty(_spec.ExpiredText) Then Return _spec.ExpiredText
            Return "The code has expired."
        End Function

        Private Async Function RunRefreshAsync() As Task
            If _spec.RefreshOnExpired Is Nothing Then Return
            CancelRefresh()
            _refreshCts = New CancellationTokenSource()
            Dim token = _refreshCts.Token
            Dim err As String
            Try
                err = Await _spec.RefreshOnExpired.Invoke(token)
            Catch ex As OperationCanceledException
                Return
            Catch ex As Exception
                System.Diagnostics.Trace.TraceError("Dialog {0}: refresh: {1}: {2}", _spec.Id, ex.GetType().Name, ex.Message)
                If Not _closed Then ShowFailure()
                Return
            End Try
            If _closed OrElse token.IsCancellationRequested Then Return
            If Not String.IsNullOrEmpty(err) Then
                _dialog?.ShowLine(err, Tone.Danger)
                Return
            End If
            _dialog?.ShowLine("", Tone.Neutral)
            _expired = False
            PopulateValueAndQr()
            UpdateExpiry()
            If Not _expired AndAlso _dialog IsNot Nothing Then
                StartExpiryTimer()
            End If
            RebuildAnswers()
            SyncActionButtons()
        End Function

        Private Sub OnModeDraftChanged(sender As Object, e As EventArgs)
            If _spec.Mode Is Nothing OrElse _modeDraft Is Nothing Then Return
            Dim chosen As String = _modeDraft.Get(Of String)(_spec.Mode.Id)
            If _spec.Mode.Write IsNot Nothing Then
                _spec.Mode.Write.Invoke(chosen)
            End If
            PopulateValueAndQr()
            SyncActionButtons()
        End Sub

        Private Async Function RunReceiveAsync() As Task
            CancelReceive()
            _receiveCts = New CancellationTokenSource()
            Dim token = _receiveCts.Token
            Try
                Dim received As String = Await _spec.Receive.Invoke(token)
                If _closed OrElse token.IsCancellationRequested Then Return
                If Not String.IsNullOrEmpty(received) Then
                    _dialog?.CloseWithOutcome(New DialogOutcome("ok", AnswerRole.Affirmative, False, Nothing, received))
                End If
            Catch ex As OperationCanceledException
            Catch ex As Exception
                If Not _closed AndAlso Not token.IsCancellationRequested Then
                    System.Diagnostics.Trace.TraceError("Dialog {0}: receive: {1}: {2}", _spec.Id, ex.GetType().Name, ex.Message)
                    _dialog?.ShowLine(If(_host?.Strings?.CommandFailed, "Command failed."), Tone.Danger)
                End If
            End Try
        End Function

        Private Sub CancelReceive()
            If _receiveCts IsNot Nothing Then
                Try
                    _receiveCts.Cancel()
                    _receiveCts.Dispose()
                Catch
                End Try
                _receiveCts = Nothing
            End If
        End Sub

        Private Sub ClearSecrets()
            If _valueBox IsNot Nothing Then _valueBox.Text = ""
            If _qrHost IsNot Nothing Then _qrHost.Child = Nothing
            If _picture IsNot Nothing Then _picture.Source = Nothing
        End Sub

        Private Sub PopulateValueAndQr()
            Dim mask As Boolean = _spec.IsSecret AndAlso MaskSecrets
            If _picture IsNot Nothing Then PopulatePicture(mask)
            If _valueBox Is Nothing AndAlso _qrHost Is Nothing Then Return

            Dim raw = If(_spec.Value?.Invoke(), "")
            _hasValue = Not String.IsNullOrEmpty(raw)
            If _valueBox IsNot Nothing Then _valueBox.Text = If(mask, MaskedPlaceholder, raw)

            If _qrHost Is Nothing Then Return
            If mask Then
                _qrHost.Child = New Border()
                _qrHost.Visibility = Visibility.Visible
                Return
            End If
            If QrProvider Is Nothing OrElse String.IsNullOrEmpty(raw) Then
                _qrHost.Visibility = Visibility.Collapsed
                Return
            End If
            Dim m = CurrentMetrics()
            Dim edgePx As Integer = Math.Max(41, CInt(Math.Round(QrEdgeUnits * m.Factor)))
            Dim imgSource = QrProvider.Invoke(raw, edgePx)
            If imgSource Is Nothing Then
                _qrHost.Visibility = Visibility.Collapsed
                Return
            End If
            Dim img As New Image With {
                .Source = imgSource,
                .Stretch = Stretch.Uniform
            }
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.NearestNeighbor)
            _qrHost.Child = img
            _qrHost.Visibility = Visibility.Visible
        End Sub

        Private Sub PopulatePicture(mask As Boolean)
            ' Masked: the white ground stands for the picture, which is never asked for.
            If mask Then Return
            Dim picture As ImageSource = Nothing
            Try
                picture = _spec.QrImage.Invoke()
            Catch ex As Exception
                System.Diagnostics.Trace.TraceError("Dialog {0}: picture: {1}: {2}", _spec.Id, ex.GetType().Name, ex.Message)
                _pictureFailed = True
            End Try
            _picture.Source = picture
            If picture Is Nothing Then _square.Visibility = Visibility.Collapsed
        End Sub

        Private Sub UpdateExpiry()
            If _spec.ExpiresAt Is Nothing Then Return
            Dim target = _spec.ExpiresAt.Invoke()
            If Not target.HasValue Then Return

            Dim clock = If(ClockProvider IsNot Nothing, ClockProvider.Invoke(), (Utc:=DateTime.UtcNow, Local:=DateTime.Now))
            Dim remaining As TimeSpan = RemainingUntil(target.Value, clock.Utc, clock.Local)
            If remaining <= TimeSpan.Zero Then
                Dim wasExpired As Boolean = _expired
                _expired = True
                StopExpiryTimer()
                ClearSecrets()
                If _qrHost IsNot Nothing Then _qrHost.Visibility = Visibility.Collapsed
                If _square IsNot Nothing Then _square.Visibility = Visibility.Collapsed
                If _expiryText IsNot Nothing Then
                    _expiryText.Text = ""
                    _expiryText.Visibility = Visibility.Collapsed
                End If
                If _expiredNote IsNot Nothing Then
                    _expiredNote.Text = ExpiredDisplayText()
                End If
                If Not wasExpired AndAlso _answers IsNot Nothing Then
                    RebuildAnswers()
                End If
                SyncActionButtons()
                Return
            End If

            If _expiredNote IsNot Nothing Then _expiredNote.Text = ""
            If _expiryText IsNot Nothing Then
                _expiryText.Visibility = Visibility.Visible
                _expiryText.Text = FormatExpiresText(remaining)
            End If
        End Sub

        Private Function FormatExpiresText(remaining As TimeSpan) As String
            Dim totalSeconds As Integer = Math.Max(0, CInt(Math.Floor(remaining.TotalSeconds)))
            Dim mins As Integer = totalSeconds \ 60
            Dim secs As Integer = totalSeconds Mod 60
            Dim formatted As String = String.Format(CultureInfo.InvariantCulture, "{0}:{1:D2}", mins, secs)
            Return If(_host?.Strings IsNot Nothing, _host.Strings.ExpiresIn(formatted), "Valid for another " & formatted)
        End Function

        Private Sub SyncActionButtons()
            If _dialog Is Nothing Then Return
            Dim canAct As Boolean = (Not _expired) AndAlso (IsPictureFrame OrElse _hasValue OrElse _spec.HandOff IsNot Nothing)
            _dialog.Bar.SetAnswerEnabled("copy", canAct)
            _dialog.Bar.SetAnswerEnabled("save", canAct)
        End Sub

        Private Function BuildAnswers() As DialogAnswer()
            Dim strings = _host?.Strings
            Dim canAct As Boolean = (Not _expired) AndAlso (IsPictureFrame OrElse _hasValue OrElse _spec.HandOff IsNot Nothing)
            Dim canRefresh As Boolean = _expired AndAlso _spec.RefreshOnExpired IsNot Nothing
            Dim list As New List(Of DialogAnswer) From {
                New DialogAnswer("copy", If(strings?.Copy, "Copy"), AnswerRole.Other) With {.Glyph = "action.copy", .Enabled = canAct}
            }
            If _spec.Receive IsNot Nothing AndAlso _spec.ReceiveFromClipboard IsNot Nothing AndAlso
               Not String.IsNullOrEmpty(_spec.ReceiveCommandCaption) Then
                list.Add(New DialogAnswer("paste", _spec.ReceiveCommandCaption, AnswerRole.Other) With {.Glyph = "action.paste"})
            End If
            If Not String.IsNullOrEmpty(_spec.SaveFileName) OrElse _spec.HandOff IsNot Nothing Then
                Dim saveCaption As String = If(String.IsNullOrEmpty(_spec.SaveCaption),
                                               If(strings?.SaveToFile, "Save to file.."), _spec.SaveCaption)
                list.Add(New DialogAnswer("save", saveCaption, AnswerRole.Other) With {.Enabled = canAct})
            End If
            If canRefresh Then
                Dim refreshCaption As String = If(String.IsNullOrEmpty(_spec.RefreshCaption),
                                                  If(strings?.Refresh, "Refresh"), _spec.RefreshCaption)
                list.Add(New DialogAnswer("refresh", refreshCaption, AnswerRole.Affirmative) With {.Glyph = "action.refresh", .IsDefault = True})
            End If
            list.Add(New DialogAnswer("close", If(strings?.Close, "Close"), AnswerRole.Cancel) With {.IsDefault = Not canRefresh})
            Return list.ToArray()
        End Function

        Private Function CurrentMetrics() As KitMetrics
            Return If(_host?.Metrics(), KitMetrics.ForProfile(KitProfile.Compact, 1.0))
        End Function

        Private NotInheritable Class HandOverValueBox
            Inherits TextBox

            Private ReadOnly _isSecret As Boolean

            Friend Sub New(isSecret As Boolean)
                _isSecret = isSecret
            End Sub

            Protected Overrides Function OnCreateAutomationPeer() As AutomationPeer
                If _isSecret Then Return New SecretValueTextBoxPeer(Me)
                Return MyBase.OnCreateAutomationPeer()
            End Function
        End Class

        Private NotInheritable Class SecretValueTextBoxPeer
            Inherits TextBoxAutomationPeer
            Implements IValueProvider

            Friend Sub New(owner As TextBox)
                MyBase.New(owner)
            End Sub

            Public Overrides Function GetPattern(patternInterface As PatternInterface) As Object
                If patternInterface = PatternInterface.Value Then Return Me
                ' The base peer would expose the real text through TextPattern.
                If patternInterface = PatternInterface.Text Then Return Nothing
                Return MyBase.GetPattern(patternInterface)
            End Function

            Private ReadOnly Property ValueProviderValue As String Implements IValueProvider.Value
                Get
                    Return ""
                End Get
            End Property

            Private ReadOnly Property ValueProviderIsReadOnly As Boolean Implements IValueProvider.IsReadOnly
                Get
                    Return True
                End Get
            End Property

            Private Sub ValueProviderSetValue(value As String) Implements IValueProvider.SetValue
            End Sub
        End Class

    End Class

End Namespace
