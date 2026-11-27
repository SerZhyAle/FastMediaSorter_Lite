Imports System.Threading.Tasks
Imports System.Windows
Imports System.Windows.Automation
Imports System.Windows.Controls
Imports System.Windows.Media
Imports Fms.UiKit.Controls
Imports Fms.UiKit.Glyphs
Imports Fms.UiKit.Host
Imports Fms.UiKit.Model

Namespace Dialogs

    ''' <summary>D3 - report frame: sections (selectable label/value pairs) OR a KitList table (MaxRows=12).</summary>
    Friend NotInheritable Class ReportView
        Implements IDialogView

        Private ReadOnly _spec As ReportDialog
        Private ReadOnly _host As IKitHost
        Private ReadOnly _root As StackPanel
        Private ReadOnly _answers As DialogAnswer()
        Private _dialog As KitDialog
        Private _table As KitList

        Public Event AnswersChanged As EventHandler Implements IDialogView.AnswersChanged

        Friend Sub New(spec As ReportDialog, host As IKitHost)
            If spec Is Nothing Then Throw New ArgumentNullException(NameOf(spec))
            If spec.Sections IsNot Nothing AndAlso spec.Table IsNot Nothing Then
                Throw New InvalidOperationException("ReportDialog '" & spec.Id & "' cannot declare both Sections and Table.")
            End If

            _spec = spec
            _host = host
            _answers = If(spec.Answers IsNot Nothing AndAlso spec.Answers.Length > 0,
                          spec.Answers,
                          AnswerRules.Defaults(spec, host?.Strings))

            Dim m = If(host?.Metrics(), KitMetrics.ForProfile(KitProfile.Compact, 1.0))
            _root = New StackPanel With {.Orientation = Orientation.Vertical}

            Dim header As New StackPanel With {
                .Orientation = Orientation.Horizontal,
                .Margin = New Thickness(0, 0, 0, m.Gap)
            }
            Dim glyphId = QuestionView.SeverityGlyph(spec.Severity)
            If Not String.IsNullOrEmpty(glyphId) Then
                Dim g As New KitGlyph With {
                    .GlyphId = glyphId,
                    .Side = 20.0 * Math.Max(0.5, m.Factor),
                    .Margin = New Thickness(0, 0, m.Gap, 0),
                    .VerticalAlignment = VerticalAlignment.Center
                }
                g.SetResourceReference(KitGlyph.InkProperty, QuestionView.SeverityRole(spec.Severity))
                header.Children.Add(g)
            End If

            Dim summaryTb As New TextBlock With {
                .Text = If(spec.Summary, ""),
                .TextWrapping = TextWrapping.Wrap,
                .FontWeight = FontWeights.SemiBold,
                .VerticalAlignment = VerticalAlignment.Center
            }
            summaryTb.SetResourceReference(TextBlock.ForegroundProperty, "Theme.TextPrimary")
            header.Children.Add(summaryTb)
            _root.Children.Add(header)

            If spec.Sections IsNot Nothing Then
                For Each sec As ReportSection In spec.Sections
                    If sec Is Nothing Then Continue For
                    Dim secCaption As New TextBlock With {
                        .Text = sec.Caption,
                        .FontWeight = FontWeights.SemiBold,
                        .Margin = New Thickness(0, m.Gap, 0, m.GroupGap)
                    }
                    secCaption.SetResourceReference(TextBlock.ForegroundProperty, "Theme.TextPrimary")
                    _root.Children.Add(secCaption)

                    If sec.Lines Is Nothing Then Continue For
                    For Each line As ReportLine In sec.Lines
                        If line Is Nothing Then Continue For
                        Dim row As New Grid With {.Margin = New Thickness(0, 0, 0, m.GroupGap)}
                        row.ColumnDefinitions.Add(New ColumnDefinition With {.Width = GridLength.Auto})
                        row.ColumnDefinitions.Add(New ColumnDefinition With {.Width = New GridLength(1, GridUnitType.Star)})

                        Dim lbl As New TextBlock With {
                            .Text = If(line.Label, ""),
                            .Margin = New Thickness(0, 0, m.Gutter, 0),
                            .VerticalAlignment = VerticalAlignment.Top
                        }
                        lbl.SetResourceReference(TextBlock.ForegroundProperty, "Theme.TextMuted")
                        Grid.SetColumn(lbl, 0)
                        row.Children.Add(lbl)

                        Dim valBox As New TextBox With {
                            .Text = If(line.Value, ""),
                            .IsReadOnly = True,
                            .BorderThickness = New Thickness(0),
                            .Background = Brushes.Transparent,
                            .TextWrapping = TextWrapping.Wrap,
                            .Padding = New Thickness(0),
                            .VerticalAlignment = VerticalAlignment.Top
                        }
                        valBox.SetResourceReference(TextBox.ForegroundProperty, QuestionView.SeverityRole(line.Tone))
                        AutomationProperties.SetName(valBox, If(line.Label, ""))
                        Grid.SetColumn(valBox, 1)
                        row.Children.Add(valBox)
                        _root.Children.Add(row)
                    Next
                Next
            ElseIf spec.Table IsNot Nothing Then
                _table = New KitList(spec.Table, Nothing, Nothing, host) With {
                    .MaxRows = 12
                }
                _root.Children.Add(_table)
            End If
        End Sub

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
                Return True
            End Get
        End Property

        Public Function AnswerAsync(answer As DialogAnswer) As Task(Of DialogOutcome) Implements IDialogView.AnswerAsync
            If String.Equals(answer.Id, "copy", StringComparison.Ordinal) AndAlso _spec.CopyText IsNot Nothing Then
                Dim text = If(_spec.CopyText.Invoke(), "")
                Try
                    Clipboard.SetDataObject(text, True)
                Catch
                End Try
                _dialog?.ShowLine(If(_host?.Strings?.Copied, "Copied"), Tone.Info)
                Return Task.FromResult(Of DialogOutcome)(Nothing)
            End If
            Return Task.FromResult(New DialogOutcome(answer.Id, answer.Role, False, Nothing, Nothing))
        End Function

        Public Sub Opened(dialog As KitDialog) Implements IDialogView.Opened
            _dialog = dialog
            If _table IsNot Nothing Then
                Dim unused = _table.RefreshAsync()
            End If
        End Sub

        Public Sub Closed() Implements IDialogView.Closed
        End Sub

    End Class

End Namespace
