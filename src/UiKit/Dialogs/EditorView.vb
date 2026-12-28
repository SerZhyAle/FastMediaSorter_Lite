Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows
Imports System.Windows.Automation
Imports System.Windows.Controls
Imports System.Windows.Media
Imports Sza.UiKit.Controls
Imports Sza.UiKit.Glyphs
Imports Sza.UiKit.Host
Imports Sza.UiKit.Model
Imports Sza.UiKit.Rows

Namespace Dialogs

    ''' <summary>D5 - item editor frame over KitRows in draft mode.</summary>
    Friend NotInheritable Class EditorView
        Implements IDialogView

        Private ReadOnly _spec As EditorDialog
        Private ReadOnly _host As IKitHost
        Private ReadOnly _draft As DraftValues
        Private ReadOnly _leadingButtons As New List(Of Tuple(Of EditorCommand, Button))()
        Private _dialog As KitDialog
        Private _session As EditorSession
        Private _rows As KitRows
        Private _answers As DialogAnswer()
        Private _saveCts As CancellationTokenSource
        Private _refusalText As String
        Private _refusalRowId As String

        Public Event AnswersChanged As EventHandler Implements IDialogView.AnswersChanged

        Friend Sub New(spec As EditorDialog, host As IKitHost)
            If spec Is Nothing Then Throw New ArgumentNullException(NameOf(spec))
            _spec = spec
            _host = host
            _draft = If(spec.Draft, New DraftValues())
            _session = New EditorSession(Nothing, Me, _draft)
            _rows = New KitRows(spec.Groups, _session, If(host, Shell.KitApp.Host)) With {
                .FrameDraft = _draft,
                .GroupColumns = spec.Width = DialogWidth.Wide AndAlso spec.Flow = GroupFlow.Auto
            }
            EnsureDialogGroupsOpen()

            AddHandler _draft.Changed, AddressOf OnDraftChanged
            BuildLeadingCommands()
            _answers = BuildAnswers()
        End Sub

        Friend ReadOnly Property RowsControl As KitRows
            Get
                Return _rows
            End Get
        End Property

        Friend ReadOnly Property Session As EditorSession
            Get
                Return _session
            End Get
        End Property

        Friend ReadOnly Property Draft As DraftValues
            Get
                Return _draft
            End Get
        End Property

        Public ReadOnly Property Content As FrameworkElement Implements IDialogView.Content
            Get
                Return _rows
            End Get
        End Property

        Public ReadOnly Property Answers As IReadOnlyList(Of DialogAnswer) Implements IDialogView.Answers
            Get
                Return _answers
            End Get
        End Property

        Public ReadOnly Property LeadingCommands As IReadOnlyList(Of FrameworkElement) Implements IDialogView.LeadingCommands
            Get
                Return _leadingButtons.Select(Function(p) DirectCast(p.Item2, FrameworkElement)).ToArray()
            End Get
        End Property

        Public ReadOnly Property InitialFocus As IInputElement Implements IDialogView.InitialFocus
            Get
                Return FindInitialFocusElement()
            End Get
        End Property

        Public ReadOnly Property Resizable As Boolean Implements IDialogView.Resizable
            Get
                Return _spec.Resizable
            End Get
        End Property

        Public Async Function AnswerAsync(answer As DialogAnswer) As Task(Of DialogOutcome) Implements IDialogView.AnswerAsync
            If answer.Role = AnswerRole.Cancel Then
                CancelPendingSave()
                Return New DialogOutcome(answer.Id, answer.Role, False, Nothing, Nothing)
            End If

            _dialog?.ShowLine("", Tone.Neutral)
            FlushPendingEdits(_rows)

            If Not _rows.ValidateAll() Then
                Return Nothing
            End If

            If _spec.Validate IsNot Nothing Then
                Dim checkRes = _spec.Validate.Invoke(_draft)
                If checkRes IsNot Nothing AndAlso Not checkRes.IsApplied Then
                    ShowRefusal(checkRes)
                    Return Nothing
                End If
            End If

            CancelPendingSave()
            _saveCts = New CancellationTokenSource()
            Dim saveToken = _saveCts.Token
            Dim result As DraftResult = DraftResult.Applied
            Try
                If _spec.Save IsNot Nothing Then
                    result = Await _spec.Save.Invoke(_draft, saveToken)
                End If
            Catch ex As OperationCanceledException
                Return Nothing
            End Try
            If saveToken.IsCancellationRequested Then Return Nothing

            If result IsNot Nothing AndAlso Not result.IsApplied Then
                ShowRefusal(result)
                Return Nothing
            End If

            If answer.Role = AnswerRole.Apply Then
                Return Nothing
            End If

            Return New DialogOutcome(answer.Id, answer.Role, False, _draft, Nothing)
        End Function

        Public Sub Opened(dialog As KitDialog) Implements IDialogView.Opened
            _dialog = dialog
            _session.AttachDialog(dialog)
            RefreshLeadingCommands()
            ApplyInitialFocusAndSelection()
        End Sub

        Public Sub Closed() Implements IDialogView.Closed
            RemoveHandler _draft.Changed, AddressOf OnDraftChanged
            CancelPendingSave()
            _rows?.Close()
            _session?.CancelSession()
            _draft.WipeSecrets()
        End Sub

        Friend Sub RevealTarget(id As String)
            If String.IsNullOrEmpty(id) Then Return
            _rows.RefreshInPlace()
            _rows.Reveal(id)
        End Sub

        Friend Sub RefreshRows()
            _rows.RefreshInPlace()
        End Sub

        Friend Function FindRowTextBox(rowId As String) As TextBox
            Dim sr = SettingsPageBody.FindSettingRow(_rows, rowId)
            If sr Is Nothing Then Return Nothing
            Return Lists.KitListBox.FindVisualChild(Of TextBox)(sr)
        End Function

        Friend Shared Sub FlushPendingEdits(rows As KitRows)
            If rows Is Nothing Then Return
            For Each tb As TextBox In FindVisualChildren(Of TextBox)(rows)
                Dim expr = System.Windows.Data.BindingOperations.GetBindingExpression(tb, TextBox.TextProperty)
                expr?.UpdateSource()
            Next
            Dim stack = rows.Stack
            If stack Is Nothing Then Return
            For Each g As GroupModel In stack.Groups
                For Each r As RowModel In g.Rows
                    Dim editable = TryCast(r, IEditCommit)
                    editable?.CommitEdit()
                Next
            Next
        End Sub

        Private Shared Function FindVisualChildren(Of T As DependencyObject)(root As DependencyObject) As List(Of T)
            Dim result As New List(Of T)()
            If root Is Nothing Then Return result
            Dim queue As New Queue(Of DependencyObject)()
            queue.Enqueue(root)
            While queue.Count > 0
                Dim cur = queue.Dequeue()
                Dim n = VisualTreeHelper.GetChildrenCount(cur)
                For i As Integer = 0 To n - 1
                    Dim ch = VisualTreeHelper.GetChild(cur, i)
                    Dim typed = TryCast(ch, T)
                    If typed IsNot Nothing Then result.Add(typed)
                    queue.Enqueue(ch)
                Next
            End While
            Return result
        End Function

        Private Sub EnsureDialogGroupsOpen()
            Dim stack = _rows.Stack
            If stack Is Nothing Then Return
            For Each g As GroupModel In stack.Groups
                If Not g.Collapsible OrElse String.IsNullOrEmpty(g.Caption) OrElse stack.Groups.Count = 1 Then
                    g.OpenForVisit()
                ElseIf Not String.IsNullOrEmpty(_spec.InitialFocus) AndAlso
                       g.Rows.Any(Function(r) String.Equals(r.Id, _spec.InitialFocus, StringComparison.Ordinal)) Then
                    g.OpenForVisit()
                End If
            Next
        End Sub

        Private Sub ApplyInitialFocusAndSelection()
            Dim el = FindInitialFocusElement()
            If el Is Nothing Then Return
            el.Focus()
            If _spec.SelectAllOnFocus Then
                Dim tb = TryCast(el, TextBox)
                tb?.SelectAll()
            End If
        End Sub

        Private Function FindInitialFocusElement() As IInputElement
            _rows.UpdateLayout()
            If Not String.IsNullOrEmpty(_spec.InitialFocus) Then
                Dim sr = SettingsPageBody.FindSettingRow(_rows, _spec.InitialFocus)
                If sr IsNot Nothing Then
                    Dim ed = SettingsPageBody.FindFirstFocusableEditor(sr)
                    If ed IsNot Nothing Then Return ed
                End If
            End If
            Return SettingsPageBody.FindFirstFocusableEditor(_rows, skipReadOnly:=True)
        End Function

        Private Sub ShowRefusal(result As DraftResult)
            If result?.Issues Is Nothing OrElse result.Issues.Count = 0 Then Return
            Dim first = result.Issues(0)
            If Not String.IsNullOrEmpty(first.RowId) Then
                ' The refused Save may have made the row visible: draw first, Reveal skips a hidden row.
                _rows.RefreshInPlace()
                _rows.Reveal(first.RowId)
            End If
            _dialog?.ShowLine(first.Message, Tone.Danger)
            _refusalText = first.Message
            _refusalRowId = first.RowId
        End Sub

        ''' <summary>An edit of the refused row (of any row, when the refusal names none) takes the refusal line away.</summary>
        Private Sub ClearResolvedRefusal()
            If String.IsNullOrEmpty(_refusalText) Then Return
            If Not String.IsNullOrEmpty(_refusalRowId) AndAlso
               Not String.Equals(_refusalRowId, _draft.LastChangedId, StringComparison.Ordinal) Then Return
            ' A later notice in the same line is not ours to erase.
            If _dialog IsNot Nothing AndAlso String.Equals(_dialog.LineText, _refusalText, StringComparison.Ordinal) Then
                _dialog.ShowLine("", Tone.Neutral)
            End If
            _refusalText = Nothing
        End Sub

        Private Sub OnDraftChanged(sender As Object, e As EventArgs)
            ClearResolvedRefusal()
            RefreshLeadingCommands()
            Dim nextAnswers = BuildAnswers()
            If AnswersDiffer(_answers, nextAnswers) Then
                _answers = nextAnswers
                RaiseEvent AnswersChanged(Me, EventArgs.Empty)
            End If
        End Sub

        Private Function BuildAnswers() As DialogAnswer()
            Dim isDestructive As Boolean = If(_spec.SaveIsDestructive?.Invoke(_draft), False)
            Dim dynamicCaption As String = If(_spec.SaveCaptionFor IsNot Nothing, _spec.SaveCaptionFor.Invoke(_draft), Nothing)
            Dim hasDynamicCaption As Boolean = Not String.IsNullOrEmpty(dynamicCaption)
            Dim baseAnswers = If(_spec.Answers IsNot Nothing AndAlso _spec.Answers.Length > 0,
                                 _spec.Answers,
                                 AnswerRules.Defaults(_spec, _host?.Strings))
            If Not isDestructive AndAlso Not hasDynamicCaption Then Return baseAnswers

            Dim adjusted(baseAnswers.Length - 1) As DialogAnswer
            For i As Integer = 0 To baseAnswers.Length - 1
                Dim a = baseAnswers(i)
                If a.Role = AnswerRole.Affirmative Then
                    adjusted(i) = New DialogAnswer(a.Id, If(hasDynamicCaption, dynamicCaption, a.Caption),
                                                   If(isDestructive, AnswerRole.Destructive, a.Role)) With {
                        .Glyph = a.Glyph,
                        .Elevated = a.Elevated,
                        .Enabled = a.Enabled,
                        .OnPress = a.OnPress,
                        .IsDefault = If(isDestructive, False, a.IsDefault)
                    }
                ElseIf isDestructive AndAlso a.Role = AnswerRole.Cancel Then
                    adjusted(i) = New DialogAnswer(a.Id, a.Caption, AnswerRole.Cancel) With {
                        .Glyph = a.Glyph,
                        .Elevated = a.Elevated,
                        .Enabled = a.Enabled,
                        .OnPress = a.OnPress,
                        .IsDefault = True
                    }
                Else
                    adjusted(i) = a
                End If
            Next
            Return adjusted
        End Function

        Private Shared Function AnswersDiffer(a As DialogAnswer(), b As DialogAnswer()) As Boolean
            If a.Length <> b.Length Then Return True
            For i As Integer = 0 To a.Length - 1
                If a(i).Id <> b(i).Id OrElse a(i).Role <> b(i).Role OrElse a(i).IsDefault <> b(i).IsDefault OrElse
                   Not String.Equals(a(i).Caption, b(i).Caption, StringComparison.Ordinal) Then Return True
            Next
            Return False
        End Function

        Private Sub BuildLeadingCommands()
            _leadingButtons.Clear()
            If _spec.Commands Is Nothing Then Return
            Dim m = If(_host?.Metrics(), KitMetrics.ForProfile(KitProfile.Compact, 1.0))

            For Each cmd As EditorCommand In _spec.Commands
                If cmd Is Nothing Then Continue For
                Dim content As New StackPanel With {.Orientation = Orientation.Horizontal, .VerticalAlignment = VerticalAlignment.Center}
                If Not String.IsNullOrEmpty(cmd.Glyph) Then
                    Dim glyph As New KitGlyph With {
                        .GlyphId = cmd.Glyph,
                        .Side = m.Glyph,
                        .Margin = New Thickness(0, 0, m.ToolbarGap, 0),
                        .VerticalAlignment = VerticalAlignment.Center
                    }
                    Probe.ProbeHint.SetAllow(glyph, Probe.ProbeAllow.Decorative)
                    content.Children.Add(glyph)
                End If
                content.Children.Add(New AccessText With {
                    .Text = KitText.ToAccessText(cmd.Caption),
                    .VerticalAlignment = VerticalAlignment.Center
                })

                Dim btn As New Button With {
                    .Content = content,
                    .MinHeight = m.ControlHeight,
                    .Padding = New Thickness(m.ButtonPadX, 0, m.ButtonPadX, 0)
                }
                btn.SetResourceReference(FrameworkElement.StyleProperty, "Dialog.AnswerButton")
                ToolTipService.SetShowOnDisabled(btn, True)
                AutomationProperties.SetAutomationId(btn, "cmd:" & cmd.Id)
                AutomationProperties.SetName(btn, KitText.PlainText(cmd.Caption))

                Dim capturedCmd = cmd
                AddHandler btn.Click,
                    Async Sub(s, e)
                        e.Handled = True
                        btn.IsEnabled = False
                        Try
                            If capturedCmd.Run IsNot Nothing Then
                                Await capturedCmd.Run.Invoke(_session)
                            End If
                        Catch ex As Exception
                            Dim failureMessage As String = KitErrorReporting.ReportCommandFailure(_host, $"EditorCommand {capturedCmd.Id}", capturedCmd.Id, ex, "Command failed.")
                            _dialog?.ShowLine(failureMessage, Tone.Danger)
                        Finally
                            RefreshLeadingCommands()
                        End Try
                    End Sub

                _leadingButtons.Add(Tuple.Create(cmd, btn))
            Next
            RefreshLeadingCommands()
        End Sub

        Private Sub RefreshLeadingCommands()
            For Each pair In _leadingButtons
                Dim reason As String = pair.Item1.DisabledReason?.Invoke(_draft)
                pair.Item2.IsEnabled = String.IsNullOrEmpty(reason)
                pair.Item2.ToolTip = If(String.IsNullOrEmpty(reason), Nothing, reason)
            Next
        End Sub

        Private Sub CancelPendingSave()
            If _saveCts IsNot Nothing Then
                Try
                    _saveCts.Cancel()
                    _saveCts.Dispose()
                Catch
                End Try
                _saveCts = Nothing
            End If
        End Sub

    End Class

End Namespace
