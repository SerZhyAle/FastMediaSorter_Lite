Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows
Imports System.Windows.Controls
Imports Sza.UiKit.Glyphs
Imports Sza.UiKit.Host
Imports Sza.UiKit.Model

Namespace Dialogs

    ''' <summary>D2 - progress frame; swaps in-place to ReportView (D3) when Done carries a Report.</summary>
    Friend NotInheritable Class ProgressView
        Implements IDialogView

        Private ReadOnly _spec As ProgressDialog
        Private ReadOnly _host As IKitHost
        Private ReadOnly _runner As JobRunner
        Private ReadOnly _root As StackPanel
        Private ReadOnly _stagesPanel As StackPanel
        Private ReadOnly _progressBar As ProgressBar
        Private ReadOnly _detailText As TextBlock
        Private _dialog As KitDialog
        Private _answers As DialogAnswer()
        Private _answersPhase As JobPhase = JobPhase.Running
        Private _runTask As Task

        Public Event AnswersChanged As EventHandler Implements IDialogView.AnswersChanged

        Friend Sub New(spec As ProgressDialog, host As IKitHost)
            If spec Is Nothing Then Throw New ArgumentNullException(NameOf(spec))
            _spec = spec
            _host = host
            _runner = New JobRunner(spec.Run, SynchronizationContext.Current)
            AddHandler _runner.Changed, AddressOf OnRunnerChanged

            Dim m = If(host?.Metrics(), KitMetrics.ForProfile(KitProfile.Compact, 1.0))
            _root = New StackPanel With {.Orientation = Orientation.Vertical}

            If Not String.IsNullOrEmpty(spec.Subject) Then
                Dim subjectTb As New TextBlock With {
                    .TextWrapping = TextWrapping.Wrap,
                    .Margin = New Thickness(0, 0, 0, m.Gap)
                }
                KitBidi.SetText(subjectTb, spec.Subject)
                subjectTb.SetResourceReference(TextBlock.ForegroundProperty, "Theme.TextPrimary")
                _root.Children.Add(subjectTb)
            End If

            If spec.Stages IsNot Nothing AndAlso spec.Stages.Length > 0 Then
                _stagesPanel = New StackPanel With {
                    .Orientation = Orientation.Vertical,
                    .Margin = New Thickness(0, 0, 0, m.Gap)
                }
                _root.Children.Add(_stagesPanel)
            End If

            _progressBar = New ProgressBar With {
                .MinWidth = m.ProgressWidth,
                .Height = m.ProgressHeight,
                .Minimum = 0.0,
                .Maximum = 1.0,
                .IsIndeterminate = True
            }
            _progressBar.SetResourceReference(FrameworkElement.StyleProperty, "Dialog.ProgressTrack")
            _root.Children.Add(_progressBar)

            _detailText = New TextBlock With {
                .Text = "",
                .TextWrapping = TextWrapping.Wrap,
                .Margin = New Thickness(0, m.Gap, 0, 0)
            }
            _detailText.SetResourceReference(TextBlock.ForegroundProperty, "Theme.TextMuted")
            _root.Children.Add(_detailText)

            _answers = BuildAnswersForPhase(JobPhase.Running)
            RenderStages(-1, False)
        End Sub

        Friend ReadOnly Property Runner As JobRunner
            Get
                Return _runner
            End Get
        End Property

        Friend ReadOnly Property ActiveTask As Task
            Get
                Return _runTask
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
                Return Nothing
            End Get
        End Property

        Public ReadOnly Property Resizable As Boolean Implements IDialogView.Resizable
            Get
                Return False
            End Get
        End Property

        Public Function AnswerAsync(answer As DialogAnswer) As Task(Of DialogOutcome) Implements IDialogView.AnswerAsync
            Dim phase = _runner.Phase
            If String.Equals(answer.Id, "cancel", StringComparison.Ordinal) Then
                If _runner.IsCommitted Then
                    Return Task.FromResult(Of DialogOutcome)(Nothing)
                End If
                If phase = JobPhase.Running Then
                    _runner.Cancel()
                    Return Task.FromResult(Of DialogOutcome)(Nothing)
                End If
                If phase = JobPhase.Cancelling Then
                    Return Task.FromResult(Of DialogOutcome)(Nothing)
                End If
            End If

            If String.Equals(answer.Id, "retry", StringComparison.Ordinal) AndAlso phase = JobPhase.Failed Then
                _dialog?.ShowLine("", Tone.Neutral)
                _runTask = _runner.StartAsync()
                Return Task.FromResult(Of DialogOutcome)(Nothing)
            End If

            If phase = JobPhase.Done OrElse phase = JobPhase.Failed OrElse phase = JobPhase.Cancelled Then
                Return Task.FromResult(New DialogOutcome(answer.Id, answer.Role, False, Nothing, Nothing))
            End If
            Return Task.FromResult(Of DialogOutcome)(Nothing)
        End Function

        Public Sub Opened(dialog As KitDialog) Implements IDialogView.Opened
            _dialog = dialog
            _runTask = _runner.StartAsync()
        End Sub

        ''' <summary>Draws the frame as a failed job leaves it, in a dialog that is never shown: no job starts.</summary>
        Friend Function Pose(dialog As KitDialog, failure As JobResult) As Boolean
            _dialog = dialog
            Return _runner.Pose(failure)
        End Function

        Friend ReadOnly Property IsJobActive As Boolean
            Get
                Dim phase = _runner.Phase
                Return phase = JobPhase.Running OrElse phase = JobPhase.Cancelling
            End Get
        End Property

        Friend ReadOnly Property IsCommitted As Boolean
            Get
                Return _runner.IsCommitted
            End Get
        End Property

        Public Sub Closed() Implements IDialogView.Closed
            RemoveHandler _runner.Changed, AddressOf OnRunnerChanged
            If _runner.Phase = JobPhase.Running Then _runner.Cancel()
        End Sub

        Private Sub OnRunnerChanged(sender As Object, e As EventArgs)
            Dim phase = _runner.Phase
            Dim committed = _runner.IsCommitted
            Dim frac = _runner.Fraction
            If committed Then
                _progressBar.IsIndeterminate = (phase = JobPhase.Running OrElse phase = JobPhase.Cancelling)
            ElseIf frac.HasValue Then
                _progressBar.IsIndeterminate = False
                _progressBar.Value = frac.Value
            Else
                _progressBar.IsIndeterminate = (phase = JobPhase.Running OrElse phase = JobPhase.Cancelling)
            End If

            KitBidi.SetText(_detailText, If(_runner.Detail, ""))
            RenderStages(_runner.StageIndex, phase = JobPhase.Done)

            Select Case phase
                Case JobPhase.Running
                    _dialog?.ShowLine("", Tone.Neutral)
                    UpdateAnswersForPhase(phase)
                    _dialog?.Bar.SetAnswerEnabled("cancel", Not committed)

                Case JobPhase.Cancelling
                    UpdateAnswersForPhase(phase)
                    _dialog?.Bar.SetAnswerEnabled("cancel", False)

                Case JobPhase.Failed
                    Dim reason As String = If(_runner.Result?.Text, "")
                    If String.IsNullOrEmpty(reason) Then
                        reason = If(_host?.Strings?.CommandFailed, "Command failed.")
                    End If
                    _dialog?.ShowLine(reason, Tone.Danger)
                    UpdateAnswersForPhase(phase)

                Case JobPhase.Cancelled
                    _dialog?.CloseWithOutcome(New DialogOutcome("cancel", AnswerRole.Cancel, False, Nothing, Nothing))

                Case JobPhase.Done
                    Dim res = _runner.Result
                    If _spec.CloseWhenDone Then
                        _dialog?.CloseWithOutcome(New DialogOutcome("done", AnswerRole.Affirmative, False, Nothing, Nothing))
                    ElseIf res IsNot Nothing AndAlso res.Report IsNot Nothing AndAlso _dialog IsNot Nothing Then
                        _dialog.SwapView(res.Report, New ReportView(res.Report, _host))
                    Else
                        If Not String.IsNullOrEmpty(res?.Text) Then KitBidi.SetText(_detailText, res.Text)
                        _progressBar.IsIndeterminate = False
                        _progressBar.Value = 1.0
                        UpdateAnswersForPhase(phase)
                    End If
            End Select
        End Sub

        ''' <summary>Rebuilds the answer bar only when the phase changed, never on a progress tick.</summary>
        Private Sub UpdateAnswersForPhase(phase As JobPhase)
            If phase = _answersPhase Then Return
            _answersPhase = phase
            UpdateAnswers(BuildAnswersForPhase(phase))
        End Sub

        Private Sub UpdateAnswers(nextAnswers As DialogAnswer())
            _answers = nextAnswers
            RaiseEvent AnswersChanged(Me, EventArgs.Empty)
        End Sub

        Private Function BuildAnswersForPhase(phase As JobPhase) As DialogAnswer()
            Dim strings = _host?.Strings
            Select Case phase
                Case JobPhase.Running, JobPhase.Cancelling
                    If _spec.CanCancel Then
                        Return {New DialogAnswer("cancel", If(strings?.Cancel, "Cancel"), AnswerRole.Cancel)}
                    End If
                    Return Array.Empty(Of DialogAnswer)()

                Case JobPhase.Failed
                    Dim list As New List(Of DialogAnswer)()
                    If _runner.Result Is Nothing OrElse _runner.Result.CanRetry Then
                        list.Add(New DialogAnswer("retry", If(strings?.Retry, "Retry"), AnswerRole.Other))
                    End If
                    list.Add(New DialogAnswer("close", If(strings?.Close, "Close"), AnswerRole.Cancel) With {.IsDefault = True})
                    Return list.ToArray()

                Case Else
                    Return {New DialogAnswer("close", If(strings?.Close, "Close"), AnswerRole.Cancel) With {.IsDefault = True}}
            End Select
        End Function

        Private Sub RenderStages(currentIndex As Integer, allDone As Boolean)
            If _stagesPanel Is Nothing OrElse _spec.Stages Is Nothing Then Return
            _stagesPanel.Children.Clear()
            Dim m = If(_host?.Metrics(), KitMetrics.ForProfile(KitProfile.Compact, 1.0))

            For i As Integer = 0 To _spec.Stages.Length - 1
                Dim row As New StackPanel With {
                    .Orientation = Orientation.Horizontal,
                    .Margin = New Thickness(0, 0, 0, m.GroupGap)
                }
                Dim isDone As Boolean = allDone OrElse (currentIndex >= 0 AndAlso i < currentIndex)
                Dim isCurrent As Boolean = (Not allDone) AndAlso (i = currentIndex)

                If isDone Then
                    Dim g As New KitGlyph With {
                        .GlyphId = "status.ok",
                        .Side = m.Glyph,
                        .Margin = New Thickness(0, 0, m.Gap, 0),
                        .VerticalAlignment = VerticalAlignment.Center
                    }
                    g.SetResourceReference(KitGlyph.InkProperty, "Theme.Success")
                    Probe.ProbeHint.SetAllow(g, Probe.ProbeAllow.Decorative)
                    row.Children.Add(g)
                Else
                    row.Children.Add(New Border With {.Width = m.Glyph + m.Gap})
                End If

                Dim tb As New TextBlock With {
                    .FontWeight = If(isCurrent, FontWeights.SemiBold, FontWeights.Normal),
                    .VerticalAlignment = VerticalAlignment.Center
                }
                KitBidi.SetText(tb, _spec.Stages(i))
                tb.SetResourceReference(TextBlock.ForegroundProperty, If(isCurrent OrElse isDone, "Theme.TextPrimary", "Theme.TextMuted"))
                row.Children.Add(tb)
                _stagesPanel.Children.Add(row)
            Next
        End Sub

    End Class

End Namespace
