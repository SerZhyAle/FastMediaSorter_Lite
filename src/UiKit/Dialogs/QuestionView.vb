Imports System.Threading.Tasks
Imports System.Windows
Imports System.Windows.Automation
Imports System.Windows.Controls
Imports System.Windows.Media
Imports Sza.UiKit.Glyphs
Imports Sza.UiKit.Host
Imports Sza.UiKit.Model

Namespace Dialogs

    ''' <summary>D1 - question or confirmation frame.</summary>
    Friend NotInheritable Class QuestionView
        Implements IDialogView

        Private ReadOnly _spec As QuestionDialog
        Private ReadOnly _host As IKitHost
        Private ReadOnly _root As StackPanel
        Private ReadOnly _optionCheck As CheckBox
        Private ReadOnly _detailsList As ListBox
        Private ReadOnly _answers As DialogAnswer()

        Public Event AnswersChanged As EventHandler Implements IDialogView.AnswersChanged

        Friend Sub New(spec As QuestionDialog, host As IKitHost)
            If spec Is Nothing Then Throw New ArgumentNullException(NameOf(spec))
            _spec = spec
            _host = host
            _answers = If(spec.Answers IsNot Nothing AndAlso spec.Answers.Length > 0,
                          spec.Answers,
                          AnswerRules.Defaults(spec, host?.Strings))

            Dim m = If(host?.Metrics(), KitMetrics.ForProfile(KitProfile.Compact, 1.0))
            _root = New StackPanel With {.Orientation = Orientation.Vertical}

            Dim headerGrid As New Grid()
            headerGrid.ColumnDefinitions.Add(New ColumnDefinition With {.Width = GridLength.Auto})
            headerGrid.ColumnDefinitions.Add(New ColumnDefinition With {.Width = New GridLength(1, GridUnitType.Star)})

            Dim glyphId As String = SeverityGlyph(spec.Severity)
            If Not String.IsNullOrEmpty(glyphId) Then
                Dim g As New KitGlyph With {
                    .GlyphId = glyphId,
                    .Side = 24.0 * Math.Max(0.5, m.Factor),
                    .VerticalAlignment = VerticalAlignment.Top,
                    .Margin = New Thickness(0, 0, m.Gutter, 0)
                }
                g.SetResourceReference(KitGlyph.InkProperty, SeverityRole(spec.Severity))
                Probe.ProbeHint.SetAllow(g, Probe.ProbeAllow.Decorative)   ' the message beside it says it
                Grid.SetColumn(g, 0)
                headerGrid.Children.Add(g)
            End If

            Dim textStack As New StackPanel With {.Orientation = Orientation.Vertical}
            Dim msgTb As New TextBlock With {
                .FontWeight = FontWeights.SemiBold,
                .TextWrapping = TextWrapping.Wrap
            }
            KitBidi.SetText(msgTb, spec.Message)
            msgTb.SetResourceReference(TextBlock.ForegroundProperty, "Theme.TextPrimary")
            textStack.Children.Add(msgTb)

            If Not String.IsNullOrEmpty(spec.Detail) Then
                Dim detTb As New TextBlock With {
                    .TextWrapping = TextWrapping.Wrap,
                    .Margin = New Thickness(0, m.Gap, 0, 0)
                }
                KitBidi.SetText(detTb, spec.Detail)
                detTb.SetResourceReference(TextBlock.ForegroundProperty, "Theme.TextMuted")
                textStack.Children.Add(detTb)
            End If

            Grid.SetColumn(textStack, 1)
            headerGrid.Children.Add(textStack)
            _root.Children.Add(headerGrid)

            If spec.Details IsNot Nothing Then
                Dim items = If(spec.Details.Invoke(), Array.Empty(Of String)())
                Dim visibleRows As Integer = Math.Min(8, Math.Max(1, items.Count))
                _detailsList = New ListBox With {
                    .ItemsSource = items,
                    .Height = visibleRows * m.RowHeight + (2.0 * m.Border),
                    .Margin = New Thickness(0, m.Gap, 0, 0),
                    .HorizontalContentAlignment = HorizontalAlignment.Stretch
                }
                _detailsList.SetResourceReference(FrameworkElement.StyleProperty, "Dialog.QuestionDetailsList")
                _detailsList.SetResourceReference(ItemsControl.ItemTemplateProperty, "Dialog.QuestionDetailsText")
                AutomationProperties.SetName(_detailsList, If(spec.Title, ""))   ' the question names its list
                _root.Children.Add(_detailsList)
                Dim listBox As ListBox = _detailsList
                AddHandler listBox.Loaded,
                    Sub(sender, e)
                        Dim dpiY As Double = VisualTreeHelper.GetDpi(listBox).DpiScaleY
                        If dpiY <= 0.0 Then dpiY = 1.0
                        Dim roundedBorder As Double = Math.Round(m.Border * dpiY, MidpointRounding.AwayFromZero) / dpiY
                        listBox.Height = visibleRows * m.RowHeight + (2.0 * roundedBorder)
                    End Sub
            End If

            If spec.Option IsNot Nothing Then
                _optionCheck = New CheckBox With {
                    .Content = spec.Option.Caption,
                    .IsChecked = spec.Option.InitialChecked,
                    .Margin = New Thickness(0, m.Gap, 0, 0),
                    .HorizontalAlignment = HorizontalAlignment.Left
                }
                _optionCheck.SetResourceReference(FrameworkElement.StyleProperty, "Kit.CheckBox")
                _root.Children.Add(_optionCheck)
            End If
        End Sub

        Friend ReadOnly Property DetailsListBox As ListBox
            Get
                Return _detailsList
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
                Return _spec.Details IsNot Nothing
            End Get
        End Property

        Public Function AnswerAsync(answer As DialogAnswer) As Task(Of DialogOutcome) Implements IDialogView.AnswerAsync
            Dim checked As Boolean = If(_optionCheck IsNot Nothing, _optionCheck.IsChecked.GetValueOrDefault(False), False)
            Return Task.FromResult(New DialogOutcome(answer.Id, answer.Role, checked, Nothing, Nothing))
        End Function

        Public Sub Opened(dialog As KitDialog) Implements IDialogView.Opened
        End Sub

        Public Sub Closed() Implements IDialogView.Closed
        End Sub

        Friend Shared Function SeverityGlyph(tone As Tone) As String
            Select Case tone
                Case Tone.Info : Return "app.info"
                Case Tone.Warning : Return "status.warning"
                Case Tone.Danger : Return "status.error"
                Case Tone.Ok : Return "status.ok"
                Case Else : Return Nothing
            End Select
        End Function

        Friend Shared Function SeverityRole(tone As Tone) As String
            Select Case tone
                Case Tone.Info : Return "Theme.Info"
                Case Tone.Warning : Return "Theme.Warning"
                Case Tone.Danger : Return "Theme.Danger"
                Case Tone.Ok : Return "Theme.Success"
                Case Else : Return "Theme.TextPrimary"
            End Select
        End Function

        ''' <summary>The readable text ink of a severity (FMSWIN-0628): a value line is text and takes the
        ''' ink roles, while the question and report glyphs keep the mark tones of SeverityRole.</summary>
        Friend Shared Function SeverityTextRole(tone As Tone) As String
            Select Case tone
                Case Tone.Info : Return "Theme.InfoInk"
                Case Tone.Warning : Return "Theme.WarningInk"
                Case Tone.Danger : Return "Theme.DangerInk"
                Case Tone.Ok : Return "Theme.SuccessInk"
                Case Else : Return "Theme.TextPrimary"
            End Select
        End Function

    End Class

End Namespace
