Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows
Imports System.Windows.Automation
Imports System.Windows.Controls
Imports Sza.UiKit.Controls
Imports Sza.UiKit.Glyphs
Imports Sza.UiKit.Host
Imports Sza.UiKit.Model
Imports Sza.UiKit.Rows

Namespace Dialogs

    ''' <summary>D7 - step wizard dialog over one shared DraftValues.</summary>
    Friend NotInheritable Class WizardView
        Implements IDialogView

        Private Const StepRailUnits As Double = 160.0

        Private ReadOnly _spec As WizardDialog
        Private ReadOnly _host As IKitHost
        Private ReadOnly _draft As DraftValues
        Private ReadOnly _doneSteps As New HashSet(Of Integer)()
        Private ReadOnly _root As Grid
        Private ReadOnly _railPanel As StackPanel
        Private ReadOnly _stepCaptionText As TextBlock
        Private ReadOnly _stepCounterText As TextBlock
        Private ReadOnly _purposeText As TextBlock
        Private ReadOnly _rowsHost As ContentControl

        Private _dialog As KitDialog
        Private _session As WizardSession
        Private _stepIndex As Integer
        Private _currentRows As KitRows
        Private _answers As DialogAnswer()
        Private _stepCts As CancellationTokenSource
        Private _refusalText As String
        Private _refusalRowId As String

        Public Event AnswersChanged As EventHandler Implements IDialogView.AnswersChanged

        Friend Sub New(spec As WizardDialog, host As IKitHost)
            If spec Is Nothing Then Throw New ArgumentNullException(NameOf(spec))
            If spec.Steps Is Nothing OrElse spec.Steps.Length = 0 Then
                Throw New ArgumentException("WizardDialog requires at least one step.", NameOf(spec))
            End If
            _spec = spec
            _host = host
            _draft = If(spec.Draft, New DraftValues())

            Dim m = CurrentMetrics()
            _root = New Grid()
            _root.ColumnDefinitions.Add(New ColumnDefinition With {.Width = New GridLength(StepRailUnits * m.Factor)})
            _root.ColumnDefinitions.Add(New ColumnDefinition With {.Width = New GridLength(1, GridUnitType.Star)})

            Dim railBorder As New Border With {
                .Padding = New Thickness(0, 0, m.DialogPad, 0),
                .BorderThickness = New Thickness(0, 0, 1.0, 0)
            }
            railBorder.SetResourceReference(Border.BorderBrushProperty, "Theme.Hairline")
            _railPanel = New StackPanel()
            railBorder.Child = _railPanel
            Grid.SetColumn(railBorder, 0)
            _root.Children.Add(railBorder)

            Dim stepArea As New StackPanel With {.Margin = New Thickness(m.DialogPad, 0, 0, 0)}

            Dim headerDock As New DockPanel With {.LastChildFill = True}
            _stepCounterText = New TextBlock With {
                .VerticalAlignment = VerticalAlignment.Center,
                .Margin = New Thickness(m.AnswerGap, 0, 0, 0)
            }
            _stepCounterText.SetResourceReference(TextBlock.ForegroundProperty, "Theme.TextMuted")
            DockPanel.SetDock(_stepCounterText, Dock.Right)
            headerDock.Children.Add(_stepCounterText)

            _stepCaptionText = New TextBlock With {
                .FontWeight = FontWeights.SemiBold,
                .TextWrapping = TextWrapping.Wrap,
                .VerticalAlignment = VerticalAlignment.Center
            }
            headerDock.Children.Add(_stepCaptionText)
            stepArea.Children.Add(headerDock)

            _purposeText = New TextBlock With {
                .TextWrapping = TextWrapping.Wrap,
                .Margin = New Thickness(0, m.ToolbarGap, 0, m.GroupGap)
            }
            _purposeText.SetResourceReference(TextBlock.ForegroundProperty, "Theme.TextMuted")
            stepArea.Children.Add(_purposeText)

            _rowsHost = New ContentControl With {.Focusable = False}
            stepArea.Children.Add(_rowsHost)

            Grid.SetColumn(stepArea, 1)
            _root.Children.Add(stepArea)

            _session = New WizardSession(Nothing, Me)
            AddHandler _draft.Changed, AddressOf OnDraftChanged
            _answers = BuildAnswers()
            LoadStep(0)
        End Sub

        Friend ReadOnly Property CurrentStepIndex As Integer
            Get
                Return _stepIndex
            End Get
        End Property

        Friend ReadOnly Property CurrentRows As KitRows
            Get
                Return _currentRows
            End Get
        End Property

        Friend ReadOnly Property Draft As DraftValues
            Get
                Return _draft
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
                If _currentRows Is Nothing Then Return Nothing
                _currentRows.UpdateLayout()
                Return SettingsPageBody.FindFirstFocusableEditor(_currentRows, skipReadOnly:=True)
            End Get
        End Property

        Public ReadOnly Property Resizable As Boolean Implements IDialogView.Resizable
            Get
                Return False
            End Get
        End Property

        Public Async Function AnswerAsync(answer As DialogAnswer) As Task(Of DialogOutcome) Implements IDialogView.AnswerAsync
            If answer.Role = AnswerRole.Cancel Then
                CancelPending()
                Return New DialogOutcome(answer.Id, answer.Role, False, Nothing, Nothing)
            End If

            _dialog?.ShowLine("", Tone.Neutral)
            _refusalText = Nothing

            If String.Equals(answer.Id, "back", StringComparison.Ordinal) Then
                If _stepIndex > 0 Then
                    LoadStep(_stepIndex - 1)
                End If
                Return Nothing
            End If

            If String.Equals(answer.Id, "skip", StringComparison.Ordinal) Then
                If _stepIndex < _spec.Steps.Length - 1 Then
                    LoadStep(_stepIndex + 1)
                End If
                Return Nothing
            End If

            Dim current = _spec.Steps(_stepIndex)
            EditorView.FlushPendingEdits(_currentRows)

            If _currentRows IsNot Nothing AndAlso Not _currentRows.ValidateAll() Then
                Return Nothing
            End If

            If current.Validate IsNot Nothing Then
                Dim checkRes = current.Validate.Invoke(_draft)
                If checkRes IsNot Nothing AndAlso Not checkRes.IsApplied Then
                    ShowRefusal(checkRes)
                    Return Nothing
                End If
            End If

            CancelPending()
            _stepCts = New CancellationTokenSource()
            Dim token = _stepCts.Token

            If current.Leave IsNot Nothing Then
                Dim leaveRes As DraftResult
                Try
                    leaveRes = Await current.Leave.Invoke(_draft, token)
                Catch ex As OperationCanceledException
                    Return Nothing
                End Try
                If leaveRes IsNot Nothing AndAlso Not leaveRes.IsApplied Then
                    ShowRefusal(leaveRes)
                    Return Nothing
                End If
            End If

            _doneSteps.Add(_stepIndex)

            If _stepIndex < _spec.Steps.Length - 1 Then
                LoadStep(_stepIndex + 1)
                Return Nothing
            End If

            If _spec.Finish IsNot Nothing Then
                Dim finishRes As DraftResult
                Try
                    finishRes = Await _spec.Finish.Invoke(_draft, token)
                Catch ex As OperationCanceledException
                    Return Nothing
                End Try
                If finishRes IsNot Nothing AndAlso Not finishRes.IsApplied Then
                    ShowRefusal(finishRes)
                    Return Nothing
                End If
            End If

            Return New DialogOutcome(answer.Id, answer.Role, False, _draft, Nothing)
        End Function

        Public Sub Opened(dialog As KitDialog) Implements IDialogView.Opened
            _dialog = dialog
            _session.AttachDialog(dialog)
        End Sub

        Public Sub Closed() Implements IDialogView.Closed
            RemoveHandler _draft.Changed, AddressOf OnDraftChanged
            CancelPending()
            _session.EndSession()
            _draft.WipeSecrets()
        End Sub

        Private Sub LoadStep(index As Integer)
            _stepIndex = Math.Max(0, Math.Min(_spec.Steps.Length - 1, index))
            Dim current = _spec.Steps(_stepIndex)
            Dim strings = _host?.Strings

            _stepCaptionText.Text = current.Caption
            _stepCounterText.Text = If(strings IsNot Nothing,
                                       strings.StepOf(_stepIndex + 1, _spec.Steps.Length),
                                       $"Step {_stepIndex + 1} of {_spec.Steps.Length}")
            KitBidi.SetText(_purposeText, If(current.Purpose, ""))
            _purposeText.Visibility = If(String.IsNullOrEmpty(current.Purpose), Visibility.Collapsed, Visibility.Visible)

            _currentRows = New KitRows(current.Groups, _session, If(_host, Shell.KitApp.Host)) With {
                .FrameDraft = _draft
            }
            Dim stack = _currentRows.Stack
            If stack IsNot Nothing Then
                For Each g As GroupModel In stack.Groups
                    If Not g.Collapsible OrElse String.IsNullOrEmpty(g.Caption) OrElse stack.Groups.Count = 1 Then
                        g.OpenForVisit()
                    End If
                Next
            End If
            _rowsHost.Content = _currentRows

            RebuildRail()
            _answers = BuildAnswers()
            RaiseEvent AnswersChanged(Me, EventArgs.Empty)
        End Sub

        Private Sub RebuildRail()
            _railPanel.Children.Clear()
            Dim m = CurrentMetrics()
            For i As Integer = 0 To _spec.Steps.Length - 1
                Dim st = _spec.Steps(i)
                Dim row As New Grid With {
                    .Margin = New Thickness(0, m.ToolbarGap, 0, m.ToolbarGap)
                }
                row.ColumnDefinitions.Add(New ColumnDefinition With {.Width = GridLength.Auto})
                row.ColumnDefinitions.Add(New ColumnDefinition With {.Width = New GridLength(1, GridUnitType.Star)})
                If _doneSteps.Contains(i) AndAlso i <> _stepIndex Then
                    Dim g As New KitGlyph With {
                        .GlyphId = "status.ok",
                        .Side = m.Glyph,
                        .Margin = New Thickness(0, 0, m.ToolbarGap, 0),
                        .VerticalAlignment = VerticalAlignment.Center
                    }
                    g.SetResourceReference(KitGlyph.InkProperty, "Theme.Success")
                    Probe.ProbeHint.SetAllow(g, Probe.ProbeAllow.Decorative)
                    Grid.SetColumn(g, 0)
                    row.Children.Add(g)
                End If
                Dim label As New TextBlock With {
                    .Text = st.Caption,
                    .TextWrapping = TextWrapping.Wrap,
                    .VerticalAlignment = VerticalAlignment.Center,
                    .FontWeight = If(i = _stepIndex, FontWeights.SemiBold, FontWeights.Normal)
                }
                If i = _stepIndex Then
                    label.SetResourceReference(TextBlock.ForegroundProperty, "Theme.TextPrimary")
                Else
                    label.SetResourceReference(TextBlock.ForegroundProperty, "Theme.TextMuted")
                End If
                Grid.SetColumn(label, 1)
                row.Children.Add(label)
                AutomationProperties.SetAutomationId(row, "step:" & st.Id)
                _railPanel.Children.Add(row)
            Next
        End Sub

        Private Function BuildAnswers() As DialogAnswer()
            Dim strings = _host?.Strings
            Dim current = _spec.Steps(_stepIndex)
            Dim isLast = (_stepIndex = _spec.Steps.Length - 1)
            Dim list As New List(Of DialogAnswer)()

            If _stepIndex > 0 Then
                list.Add(New DialogAnswer("back", If(strings?.Back, "Back"), AnswerRole.Other))
            End If
            If current.Skippable AndAlso Not isLast Then
                list.Add(New DialogAnswer("skip", If(strings?.Skip, "Skip"), AnswerRole.Other))
            End If
            list.Add(New DialogAnswer("cancel", If(strings?.Cancel, "Cancel"), AnswerRole.Cancel))
            If isLast Then
                Dim finishCap = If(String.IsNullOrEmpty(_spec.FinishCaption), If(strings?.Finish, "Done"), _spec.FinishCaption)
                list.Add(New DialogAnswer("finish", finishCap, AnswerRole.Affirmative) With {.IsDefault = True})
            Else
                list.Add(New DialogAnswer("next", If(strings?.Next, "Next"), AnswerRole.Affirmative) With {.IsDefault = True})
            End If
            Return list.ToArray()
        End Function

        Private Sub ShowRefusal(result As DraftResult)
            If result?.Issues Is Nothing OrElse result.Issues.Count = 0 Then Return
            Dim first = result.Issues(0)
            If Not String.IsNullOrEmpty(first.RowId) Then
                ' The refused step may have made the row visible: draw first, Reveal skips a hidden row.
                _currentRows?.RefreshInPlace()
                _currentRows?.Reveal(first.RowId)
            End If
            _dialog?.ShowLine(first.Message, Tone.Danger)
            _refusalText = first.Message
            _refusalRowId = first.RowId
        End Sub

        ''' <summary>An edit of the refused row (of any row, when the refusal names none) takes the refusal line away.</summary>
        Private Sub OnDraftChanged(sender As Object, e As EventArgs)
            If String.IsNullOrEmpty(_refusalText) Then Return
            If Not String.IsNullOrEmpty(_refusalRowId) AndAlso
               Not String.Equals(_refusalRowId, _draft.LastChangedId, StringComparison.Ordinal) Then Return
            ' A later notice in the same line is not ours to erase.
            If _dialog IsNot Nothing AndAlso String.Equals(_dialog.LineText, _refusalText, StringComparison.Ordinal) Then
                _dialog.ShowLine("", Tone.Neutral)
            End If
            _refusalText = Nothing
        End Sub

        Private Sub CancelPending()
            If _stepCts IsNot Nothing Then
                Try
                    _stepCts.Cancel()
                    _stepCts.Dispose()
                Catch
                End Try
                _stepCts = Nothing
            End If
        End Sub

        Private Function CurrentMetrics() As KitMetrics
            Return If(_host?.Metrics(), KitMetrics.ForProfile(KitProfile.Compact, 1.0))
        End Function

        Private NotInheritable Class WizardSession
            Implements IPageSession

            Private _dialog As KitDialog
            Private ReadOnly _owner As WizardView
            Private ReadOnly _cts As New CancellationTokenSource()
            Private ReadOnly _token As CancellationToken

            Friend Sub New(dialog As KitDialog, owner As WizardView)
                _dialog = dialog
                _owner = owner
                _token = _cts.Token
            End Sub

            ''' <summary>Assigned when the dialog opens, so a dialog opened from a row is owned by the wizard.</summary>
            Friend Sub AttachDialog(dialog As KitDialog)
                _dialog = dialog
            End Sub

            ''' <summary>Cancels the session token and releases the source; later reads still return the cancelled token.</summary>
            Friend Sub EndSession()
                Try
                    _cts.Cancel()
                Catch
                End Try
                _cts.Dispose()
            End Sub

            Public ReadOnly Property OwnerHandle As IntPtr Implements IPageSession.OwnerHandle
                Get
                    If _dialog Is Nothing Then Return IntPtr.Zero
                    Return New System.Windows.Interop.WindowInteropHelper(_dialog).Handle
                End Get
            End Property

            Public ReadOnly Property Cancel As CancellationToken Implements IPageSession.Cancel
                Get
                    Return _token
                End Get
            End Property

            Public Sub Notify(text As String, Optional tone As Tone = Tone.Neutral) Implements IPageSession.Notify
                _dialog?.ShowLine(text, tone)
            End Sub

            Public Function RefreshAsync() As Task Implements IPageSession.RefreshAsync
                _owner?._currentRows?.RefreshInPlace()
                Return Task.CompletedTask
            End Function

            Public Function ShowAsync(dialog As DialogSpec) As Task(Of DialogOutcome) Implements IPageSession.ShowAsync
                If TypeOf dialog Is QuestionDialog OrElse TypeOf dialog Is SecretDialog Then
                    Return KitDialogs.ShowAsync(_dialog, dialog)
                End If
                Throw New InvalidOperationException("Wizard dialog only permits QuestionDialog or SecretDialog nesting.")
            End Function

            Public Function RunAsync(progress As ProgressDialog) As Task(Of DialogOutcome) Implements IPageSession.RunAsync
                Throw New InvalidOperationException("Wizard dialog does not permit nested ProgressDialog.")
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
