Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows
Imports System.Windows.Automation
Imports System.Windows.Controls
Imports System.Windows.Controls.Primitives
Imports System.Windows.Input
Imports System.Windows.Interop
Imports Sza.UiKit.Controls
Imports Sza.UiKit.Glyphs
Imports Sza.UiKit.Host
Imports Sza.UiKit.Model

Namespace Dialogs

    ''' <summary>D3 - report frame: sections (static or streamed via Source, selectable label/value pairs) OR a KitList table (MaxRows=12), with optional leading Commands.</summary>
    Friend NotInheritable Class ReportView
        Implements IDialogView

        Private ReadOnly _spec As ReportDialog
        Private ReadOnly _host As IKitHost
        Private ReadOnly _root As StackPanel
        Private ReadOnly _answers As DialogAnswer()
        Private ReadOnly _leadingButtons As New List(Of Tuple(Of KitCommand, Button))()
        Private ReadOnly _session As ReportSession
        Private _dialog As KitDialog
        Private _table As KitList
        Private _tableRefreshStarted As Boolean
        Private _sectionsPanel As StackPanel
        Private _loadingText As TextBlock
        Private _sourceCts As CancellationTokenSource
        Private _closed As Boolean

        Public Event AnswersChanged As EventHandler Implements IDialogView.AnswersChanged

        Friend Sub New(spec As ReportDialog, host As IKitHost)
            If spec Is Nothing Then Throw New ArgumentNullException(NameOf(spec))
            If (spec.Sections IsNot Nothing OrElse spec.Source IsNot Nothing) AndAlso spec.Table IsNot Nothing Then
                Throw New InvalidOperationException("ReportDialog '" & spec.Id & "' cannot declare both Sections/Source and Table.")
            End If

            _spec = spec
            _host = host
            _session = New ReportSession(Me)
            _answers = If(spec.Answers IsNot Nothing AndAlso spec.Answers.Length > 0,
                          spec.Answers,
                          AnswerRules.Defaults(spec, host?.Strings))

            Dim m = CurrentMetrics()
            _root = New StackPanel With {.Orientation = Orientation.Vertical}

            ' A grid, not a horizontal panel: the summary needs a bounded width to wrap in.
            Dim header As New Grid With {.Margin = New Thickness(0, 0, 0, m.Gap)}
            header.ColumnDefinitions.Add(New ColumnDefinition With {.Width = GridLength.Auto})
            header.ColumnDefinitions.Add(New ColumnDefinition With {.Width = New GridLength(1, GridUnitType.Star)})
            Dim glyphId = QuestionView.SeverityGlyph(spec.Severity)
            If Not String.IsNullOrEmpty(glyphId) Then
                Dim g As New KitGlyph With {
                    .GlyphId = glyphId,
                    .Side = 20.0 * Math.Max(0.5, m.Factor),
                    .Margin = New Thickness(0, 0, m.Gap, 0),
                    .VerticalAlignment = VerticalAlignment.Center
                }
                g.SetResourceReference(KitGlyph.InkProperty, QuestionView.SeverityRole(spec.Severity))
                Probe.ProbeHint.SetAllow(g, Probe.ProbeAllow.Decorative)   ' the summary beside it says it
                header.Children.Add(g)
            End If

            Dim summaryTb As New TextBlock With {
                .TextWrapping = TextWrapping.Wrap,
                .FontWeight = FontWeights.SemiBold,
                .VerticalAlignment = VerticalAlignment.Center
            }
            KitBidi.SetText(summaryTb, spec.Summary)
            summaryTb.SetResourceReference(TextBlock.ForegroundProperty, "Theme.TextPrimary")
            Grid.SetColumn(summaryTb, 1)
            header.Children.Add(summaryTb)
            _root.Children.Add(header)

            If spec.Table IsNot Nothing Then
                _table = New KitList(spec.Table, _session, Nothing, host) With {
                    .MaxRows = 12
                }
                AutomationProperties.SetName(_table, If(spec.Title, ""))
                AddHandler _table.Selection.Changed, AddressOf OnTableSelectionChanged
                _table.OnStateVisualChanged = AddressOf OnTableStateChanged
                UpdateCopyEnabled(raiseChanged:=False)
                _root.Children.Add(_table)
                _tableRefreshStarted = True
                Dim unused = _table.RefreshAsync()
            ElseIf spec.Sections IsNot Nothing OrElse spec.Source IsNot Nothing Then
                _sectionsPanel = New StackPanel With {.Orientation = Orientation.Vertical}
                Grid.SetIsSharedSizeScope(_sectionsPanel, True)
                _root.Children.Add(_sectionsPanel)
                If spec.Sections IsNot Nothing Then
                    For Each sec As ReportSection In spec.Sections
                        AppendSectionControl(sec)
                    Next
                End If
                If spec.Source IsNot Nothing AndAlso Not String.IsNullOrEmpty(spec.LoadingText) Then
                    _loadingText = New TextBlock With {
                        .TextWrapping = TextWrapping.Wrap,
                        .Margin = New Thickness(0, m.Gap, 0, 0)
                    }
                    KitBidi.SetText(_loadingText, spec.LoadingText)
                    _loadingText.SetResourceReference(TextBlock.ForegroundProperty, "Theme.TextMuted")
                    _root.Children.Add(_loadingText)
                End If
            End If

            BuildLeadingCommands()
        End Sub

        Friend ReadOnly Property TableControl As KitList
            Get
                Return _table
            End Get
        End Property

        Friend ReadOnly Property SectionsCount As Integer
            Get
                Return If(_sectionsPanel IsNot Nothing, _sectionsPanel.Children.Count, 0)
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
                Return _leadingButtons.Select(Function(p) DirectCast(p.Item2, FrameworkElement)).ToArray()
            End Get
        End Property

        Public ReadOnly Property InitialFocus As IInputElement Implements IDialogView.InitialFocus
            Get
                Return Nothing
            End Get
        End Property

        Public ReadOnly Property Resizable As Boolean Implements IDialogView.Resizable
            Get
                Return True
            End Get
        End Property

        Public Async Function AnswerAsync(answer As DialogAnswer) As Task(Of DialogOutcome) Implements IDialogView.AnswerAsync
            If String.Equals(answer.Id, "copy", StringComparison.Ordinal) AndAlso _spec.CopyText IsNot Nothing Then
                Dim text = KitBidi.Plain(_spec.CopyText.Invoke())
                Dim res = Await KitClipboard.TrySetTextAsync(text, isSecret:=False)
                If Not _closed Then
                    If res.Succeeded Then
                        _dialog?.ShowLine(If(_spec.CopiedLine, If(_host?.Strings?.Copied, "Copied")), Tone.Ok)
                    Else
                        _dialog?.ShowLine(If(_spec.CopyFailedLine, If(_host?.Strings?.CommandFailed, "Command failed.")), Tone.Danger)
                    End If
                End If
                Return Nothing
            End If
            Return New DialogOutcome(answer.Id, answer.Role, False, Nothing, Nothing)
        End Function

        Public Sub Opened(dialog As KitDialog) Implements IDialogView.Opened
            _dialog = dialog
            _session.AttachDialog(dialog)
            If _dialog IsNot Nothing AndAlso _leadingButtons.Count > 0 Then
                AddHandler _dialog.PreviewKeyDown, AddressOf OnDialogPreviewKeyDown
            End If
            RefreshLeadingCommands()
            If _table IsNot Nothing AndAlso Not _tableRefreshStarted Then
                _tableRefreshStarted = True
                Dim unused = _table.RefreshAsync()
            End If
            If _spec.Source IsNot Nothing Then
                Dim unused = RunSourceAsync()
            End If
        End Sub

        Public Sub Closed() Implements IDialogView.Closed
            _closed = True
            CancelSource()
            _session.EndSession()
            If _table IsNot Nothing Then
                RemoveHandler _table.Selection.Changed, AddressOf OnTableSelectionChanged
                _table.OnStateVisualChanged = Nothing
            End If
            If _dialog IsNot Nothing AndAlso _leadingButtons.Count > 0 Then
                RemoveHandler _dialog.PreviewKeyDown, AddressOf OnDialogPreviewKeyDown
            End If
        End Sub

        Private Sub AppendSectionControl(sec As ReportSection)
            If sec Is Nothing OrElse _sectionsPanel Is Nothing Then Return
            Dim m = CurrentMetrics()
            Dim block As New StackPanel With {.Orientation = Orientation.Vertical}

            Dim secCaption As New TextBlock With {
                .Text = sec.Caption,
                .FontWeight = FontWeights.SemiBold,
                .TextWrapping = TextWrapping.Wrap,
                .Margin = New Thickness(0, m.Gap, 0, m.GroupGap)
            }
            secCaption.SetResourceReference(TextBlock.ForegroundProperty, "Theme.TextPrimary")
            block.Children.Add(secCaption)

            If sec.Lines IsNot Nothing Then
                Dim labelCap As Double = Math.Max(120.0, KitDialog.TargetWidth(_spec.Width, m) * 0.4)
                For Each line As ReportLine In sec.Lines
                    If line Is Nothing Then Continue For
                    Dim hasLabel As Boolean = Not String.IsNullOrWhiteSpace(line.Label)

                    Dim valBox As TextBoxBase = KitBidi.ValueBox(line.Value)
                    ' Set only on request: every other value keeps the direction of its dialog.
                    If line.LeftToRight Then valBox.FlowDirection = FlowDirection.LeftToRight
                    valBox.MinWidth = m.TargetMin
                    valBox.MinHeight = m.TargetMin
                    valBox.VerticalContentAlignment = VerticalAlignment.Center
                    valBox.VerticalAlignment = VerticalAlignment.Top
                    valBox.SetResourceReference(Control.ForegroundProperty, QuestionView.SeverityTextRole(line.Tone))
                    AutomationProperties.SetName(valBox, If(hasLabel, line.Label, KitBidi.Plain(line.Value)))

                    If line.LabelAbove Then
                        Dim stacked As New StackPanel With {
                            .Orientation = Orientation.Vertical,
                            .Margin = New Thickness(0, 0, 0, m.GroupGap)
                        }
                        If hasLabel Then
                            Dim lbl As New TextBlock With {
                                .Text = line.Label,
                                .TextWrapping = TextWrapping.Wrap,
                                .Margin = New Thickness(0, 0, 0, m.Hair2)
                            }
                            lbl.SetResourceReference(TextBlock.ForegroundProperty, "Theme.TextMuted")
                            stacked.Children.Add(lbl)
                        End If
                        stacked.Children.Add(valBox)
                        block.Children.Add(stacked)
                    Else
                        Dim row As New Grid With {.Margin = New Thickness(0, 0, 0, m.GroupGap)}
                        row.ColumnDefinitions.Add(New ColumnDefinition With {
                            .Width = GridLength.Auto,
                            .SharedSizeGroup = "ReportLabel",
                            .MaxWidth = labelCap
                        })
                        row.ColumnDefinitions.Add(New ColumnDefinition With {.Width = New GridLength(1, GridUnitType.Star)})

                        If hasLabel Then
                            Dim lbl As New TextBlock With {
                                .Text = line.Label,
                                .MaxWidth = labelCap,
                                .TextWrapping = TextWrapping.Wrap,
                                .Margin = New Thickness(0, 0, m.Gutter, 0),
                                .VerticalAlignment = VerticalAlignment.Center
                            }
                            lbl.SetResourceReference(TextBlock.ForegroundProperty, "Theme.TextMuted")
                            Grid.SetColumn(lbl, 0)
                            row.Children.Add(lbl)
                        End If

                        If hasLabel Then
                            Grid.SetColumn(valBox, 1)
                        Else
                            Grid.SetColumn(valBox, 0)
                            Grid.SetColumnSpan(valBox, 2)
                        End If
                        row.Children.Add(valBox)
                        block.Children.Add(row)
                    End If
                Next
            End If
            _sectionsPanel.Children.Add(block)
        End Sub

        Private Async Function RunSourceAsync() As Task
            CancelSource()
            _sourceCts = New CancellationTokenSource()
            Dim token = _sourceCts.Token
            Dim sink As New SectionSink(Me)
            Try
                Await _spec.Source.Invoke(sink, token)
            Catch ex As OperationCanceledException
            Catch ex As Exception
                Dim failureMessage As String = KitErrorReporting.ReportCommandFailure(_host, $"Dialog {_spec.Id}: report source", $"dialog:{_spec.Id}:source", ex, "Command failed.")
                sink.Fail(failureMessage)
            Finally
                DispatchToUi(Sub()
                                 If _loadingText IsNot Nothing Then _loadingText.Visibility = Visibility.Collapsed
                             End Sub)
            End Try
        End Function

        Private Sub CancelSource()
            If _sourceCts IsNot Nothing Then
                Try
                    _sourceCts.Cancel()
                    _sourceCts.Dispose()
                Catch
                End Try
                _sourceCts = Nothing
            End If
        End Sub

        Private Sub DispatchToUi(action As Action)
            If _closed OrElse _root Is Nothing Then Return
            If _root.Dispatcher.CheckAccess() Then
                action()
            Else
                _root.Dispatcher.BeginInvoke(action)
            End If
        End Sub

        Private Sub BuildLeadingCommands()
            _leadingButtons.Clear()
            If _spec.Commands Is Nothing Then Return
            Dim m = CurrentMetrics()

            For Each cmd As KitCommand In _spec.Commands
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
                        Await InvokeCommandAsync(capturedCmd)
                    End Sub
                _leadingButtons.Add(Tuple.Create(cmd, btn))
            Next
            RefreshLeadingCommands()
        End Sub

        Private Async Function InvokeCommandAsync(cmd As KitCommand) As Task
            If cmd Is Nothing OrElse cmd.Run Is Nothing Then Return
            Dim ctx = CurrentContext()
            If Not IsCommandEnabled(cmd, ctx) Then Return
            Try
                Await cmd.Run.Invoke(ctx)
            Catch ex As Exception
                Dim failureMessage As String = KitErrorReporting.ReportCommandFailure(_host, $"Dialog {_spec.Id}/cmd:{cmd.Id}", cmd.Id, ex, "Command failed.")
                _dialog?.ShowLine(failureMessage, Tone.Danger)
            Finally
                RefreshLeadingCommands()
            End Try
        End Function

        Private Sub OnTableSelectionChanged(sender As Object, e As EventArgs)
            RefreshLeadingCommands()
        End Sub

        Private Sub OnTableStateChanged()
            UpdateCopyEnabled(raiseChanged:=True)
        End Sub

        Private Sub UpdateCopyEnabled(raiseChanged As Boolean)
            If _table Is Nothing OrElse _answers Is Nothing Then Return
            Dim hasRows As Boolean = (_table.ProbeRowCount > 0)
            Dim changed As Boolean = False
            For Each a As DialogAnswer In _answers
                If a IsNot Nothing AndAlso String.Equals(a.Id, "copy", StringComparison.Ordinal) Then
                    If a.Enabled <> hasRows Then
                        a.Enabled = hasRows
                        changed = True
                    End If
                End If
            Next
            If changed AndAlso raiseChanged Then
                RaiseEvent AnswersChanged(Me, EventArgs.Empty)
            End If
        End Sub

        Private Async Sub OnDialogPreviewKeyDown(sender As Object, e As KeyEventArgs)
            If e.Handled OrElse Keyboard.Modifiers <> ModifierKeys.Control OrElse e.Key <> Key.C Then Return
            Dim tb = TryCast(Keyboard.FocusedElement, TextBoxBase)
            If tb IsNot Nothing Then
                Dim plainTb = TryCast(tb, TextBox)
                If plainTb IsNot Nothing AndAlso plainTb.SelectionLength > 0 Then Return
            End If
            For Each pair In _leadingButtons
                If String.Equals(pair.Item1.Shortcut, "Ctrl+C", StringComparison.OrdinalIgnoreCase) Then
                    e.Handled = True
                    Await InvokeCommandAsync(pair.Item1)
                    Return
                End If
            Next
        End Sub

        Private Sub RefreshLeadingCommands()
            If _leadingButtons.Count = 0 Then Return
            Dim ctx = CurrentContext()
            For Each pair In _leadingButtons
                Dim cmd = pair.Item1
                Dim btn = pair.Item2
                Dim enabled As Boolean = IsCommandEnabled(cmd, ctx)
                btn.IsEnabled = enabled
                Dim reason As String = If(Not enabled AndAlso cmd.DisabledReason IsNot Nothing, cmd.DisabledReason.Invoke(ctx), Nothing)
                btn.ToolTip = If(String.IsNullOrEmpty(reason), Nothing, reason)
            Next
        End Sub

        Private Shared Function IsCommandEnabled(cmd As KitCommand, ctx As CommandContext) As Boolean
            Dim count As Integer = If(ctx?.SelectedKeys IsNot Nothing, ctx.SelectedKeys.Count, 0)
            If cmd.NeedsSelection AndAlso count = 0 Then Return False
            If cmd.SingleSelection AndAlso count <> 1 Then Return False
            If cmd.CanRun IsNot Nothing AndAlso Not cmd.CanRun.Invoke(ctx) Then Return False
            If cmd.DisabledReason IsNot Nothing AndAlso Not String.IsNullOrEmpty(cmd.DisabledReason.Invoke(ctx)) Then Return False
            Return True
        End Function

        Private Function CurrentContext() As CommandContext
            If _table IsNot Nothing Then Return _table.Context()
            Return New CommandContext(Array.Empty(Of String)(), Array.Empty(Of Object)(), _session)
        End Function

        Private Function CurrentMetrics() As KitMetrics
            Return If(_host?.Metrics(), KitMetrics.ForProfile(KitProfile.Compact, 1.0))
        End Function

        Private NotInheritable Class SectionSink
            Implements ISectionSink

            Private ReadOnly _owner As ReportView

            Friend Sub New(owner As ReportView)
                _owner = owner
            End Sub

            Public Sub Add(section As ReportSection) Implements ISectionSink.Add
                If section Is Nothing Then Return
                _owner.DispatchToUi(Sub() _owner.AppendSectionControl(section))
            End Sub

            Public Sub Fail(message As String) Implements ISectionSink.Fail
                _owner.DispatchToUi(Sub()
                                        If _owner._loadingText IsNot Nothing Then _owner._loadingText.Visibility = Visibility.Collapsed
                                        _owner._dialog?.ShowLine(If(message, ""), Tone.Danger)
                                    End Sub)
            End Sub
        End Class

        Private NotInheritable Class ReportSession
            Implements IPageSession

            Private ReadOnly _owner As ReportView
            Private ReadOnly _cts As New CancellationTokenSource()
            Private _dialog As KitDialog

            Friend Sub New(owner As ReportView)
                _owner = owner
            End Sub

            Friend Sub AttachDialog(dialog As KitDialog)
                _dialog = dialog
            End Sub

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
                    Return New WindowInteropHelper(_dialog).Handle
                End Get
            End Property

            Public ReadOnly Property Cancel As CancellationToken Implements IPageSession.Cancel
                Get
                    Return _cts.Token
                End Get
            End Property

            Public Sub Notify(text As String, Optional tone As Tone = Tone.Neutral) Implements IPageSession.Notify
                _owner.DispatchToUi(Sub() _dialog?.ShowLine(text, tone))
            End Sub

            Public Function RefreshAsync() As Task Implements IPageSession.RefreshAsync
                If _owner._table IsNot Nothing Then Return _owner._table.RefreshAsync()
                Return Task.CompletedTask
            End Function

            Public Function ShowAsync(dialog As DialogSpec) As Task(Of DialogOutcome) Implements IPageSession.ShowAsync
                Return KitDialogs.ShowAsync(_dialog, dialog)
            End Function

            Public Function RunAsync(progress As ProgressDialog) As Task(Of DialogOutcome) Implements IPageSession.RunAsync
                Return KitDialogs.ShowAsync(_dialog, progress)
            End Function

            Public Sub Navigate(pageId As String, Optional rowId As String = Nothing) Implements IPageSession.Navigate
            End Sub

            Public Sub OpenWindow(windowId As String, Optional pageId As String = Nothing) Implements IPageSession.OpenWindow
            End Sub

            Public Sub CloseWindow(Optional result As Object = Nothing) Implements IPageSession.CloseWindow
                _dialog?.CloseWithOutcome(New DialogOutcome("close", AnswerRole.Cancel, False, Nothing, Nothing))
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
