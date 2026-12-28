Imports System.Windows
Imports System.Windows.Automation
Imports System.Windows.Controls
Imports Sza.UiKit.Glyphs
Imports Sza.UiKit.Host
Imports Sza.UiKit.Lists
Imports Sza.UiKit.Model

Namespace Dialogs

    Friend NotInheritable Class AnswerEventArgs
        Inherits EventArgs

        Friend Sub New(answer As DialogAnswer)
            Me.Answer = answer
        End Sub

        Friend ReadOnly Property Answer As DialogAnswer
    End Class

    ''' <summary>Gives both answer groups the full line to measure. If they cannot share it,
    ''' the trailing answers move to a line below the leading commands.</summary>
    Friend NotInheritable Class AnswerSlots
        Inherits Panel

        Private _separateLines As Boolean

        Protected Overrides Function MeasureOverride(availableSize As Size) As Size
            Dim start = InternalChildren(0)
            Dim finish = InternalChildren(1)
            start.Measure(availableSize)
            finish.Measure(availableSize)

            Dim combinedWidth As Double = start.DesiredSize.Width + finish.DesiredSize.Width
            _separateLines = combinedWidth > availableSize.Width
            If _separateLines Then
                Return New Size(Math.Max(start.DesiredSize.Width, finish.DesiredSize.Width),
                                start.DesiredSize.Height + finish.DesiredSize.Height)
            End If
            Return New Size(combinedWidth, Math.Max(start.DesiredSize.Height, finish.DesiredSize.Height))
        End Function

        Protected Overrides Function ArrangeOverride(finalSize As Size) As Size
            Dim start = InternalChildren(0)
            Dim finish = InternalChildren(1)
            Dim startHeight As Double = If(_separateLines, start.DesiredSize.Height, finalSize.Height)
            Dim finishTop As Double = If(_separateLines, startHeight, 0.0)
            Dim finishWidth As Double = finish.DesiredSize.Width

            start.Arrange(New Rect(0.0, 0.0, start.DesiredSize.Width, startHeight))
            finish.Arrange(New Rect(finalSize.Width - finishWidth, finishTop, finishWidth,
                                    Math.Max(0.0, finalSize.Height - finishTop)))
            Return finalSize
        End Function
    End Class

    ''' <summary>A wrap panel whose every line finishes at the reading end: an answer group that
    ''' wraps keeps its short line under the buttons it belongs to (BUTTONS section 13 item N).
    ''' Right to left needs no case of its own, because layout mirrors the whole panel.</summary>
    Friend NotInheritable Class EndWrapPanel
        Inherits WrapPanel

        ' Layout rounding may leave the panel a fraction narrower than the line it measured.
        Private Const Slack As Double = 0.5

        Protected Overrides Function ArrangeOverride(finalSize As Size) As Size
            Dim top As Double = 0.0
            Dim first As Integer = 0
            Dim width As Double = 0.0
            Dim height As Double = 0.0
            For i As Integer = 0 To InternalChildren.Count - 1
                Dim size As Size = InternalChildren(i).DesiredSize
                If i > first AndAlso width + size.Width > finalSize.Width + Slack Then
                    ArrangeLine(first, i - 1, finalSize.Width - width, top, height)
                    top += height
                    first = i
                    width = 0.0
                    height = 0.0
                End If
                width += size.Width
                height = Math.Max(height, size.Height)
            Next
            If InternalChildren.Count > 0 Then
                ArrangeLine(first, InternalChildren.Count - 1, finalSize.Width - width, top, height)
            End If
            Return finalSize
        End Function

        Private Sub ArrangeLine(first As Integer, last As Integer, left As Double, top As Double, height As Double)
            Dim x As Double = left
            For i As Integer = first To last
                Dim child As UIElement = InternalChildren(i)
                child.Arrange(New Rect(x, top, child.DesiredSize.Width, height))
                x += child.DesiredSize.Width
            Next
        End Sub
    End Class

    ''' <summary>Single dialog answer bar: leading commands and Other answers at reading start,
    ''' standard answers in AnswerRules.Order at reading end.</summary>
    Friend NotInheritable Class AnswerBar
        Inherits Control

        Private ReadOnly _host As IKitHost
        Private ReadOnly _buttonsById As New Dictionary(Of String, Button)(StringComparer.Ordinal)
        Private ReadOnly _enabledById As New Dictionary(Of String, Boolean)(StringComparer.Ordinal)
        Private _startPanel As WrapPanel
        Private _endPanel As WrapPanel
        Private _answers As IReadOnlyList(Of DialogAnswer) = Array.Empty(Of DialogAnswer)()
        Private _leading As IReadOnlyList(Of FrameworkElement) = Array.Empty(Of FrameworkElement)()
        Private _helpButton As Button
        Private _defaultButton As Button
        Private _busy As Boolean

        Friend Event Answered As EventHandler(Of AnswerEventArgs)

        Friend Sub New(host As IKitHost)
            _host = host
            Focusable = False
            Dim m = If(host?.Metrics(), KitMetrics.ForProfile(KitProfile.Compact, 1.0))
            Padding = New Thickness(m.DialogPad, m.GroupGap, m.DialogPad, m.GroupGap)
            SetResourceReference(StyleProperty, "Dialog.AnswerBar")
        End Sub

        Friend ReadOnly Property DefaultButton As Button
            Get
                Return _defaultButton
            End Get
        End Property

        Friend ReadOnly Property Answers As IReadOnlyList(Of DialogAnswer)
            Get
                Return _answers
            End Get
        End Property

        Friend Function ButtonFor(answerId As String) As Button
            If String.IsNullOrEmpty(answerId) Then Return Nothing
            Dim btn As Button = Nothing
            _buttonsById.TryGetValue(answerId, btn)
            Return btn
        End Function

        Friend Sub SetAnswerEnabled(answerId As String, enabled As Boolean)
            If String.IsNullOrEmpty(answerId) Then Return
            _enabledById(answerId) = enabled
            Dim btn = ButtonFor(answerId)
            If btn IsNot Nothing Then btn.IsEnabled = enabled AndAlso Not _busy
        End Sub

        Friend Sub SetBusy(busy As Boolean)
            _busy = busy
            For Each pair In _buttonsById
                Dim ownEnabled As Boolean = True
                _enabledById.TryGetValue(pair.Key, ownEnabled)
                pair.Value.IsEnabled = (Not busy) AndAlso ownEnabled
            Next
        End Sub

        Friend Sub SetHelpButton(button As Button)
            If Object.ReferenceEquals(_helpButton, button) Then Return
            _helpButton = button
            Rebuild()
        End Sub

        Friend Sub SetAnswers(answers As IReadOnlyList(Of DialogAnswer),
                              leading As IReadOnlyList(Of FrameworkElement))
            _answers = If(answers, Array.Empty(Of DialogAnswer)())
            _leading = If(leading, Array.Empty(Of FrameworkElement)())
            Rebuild()
        End Sub

        Public Overrides Sub OnApplyTemplate()
            MyBase.OnApplyTemplate()
            _startPanel = TryCast(GetTemplateChild("PART_StartAnswers"), WrapPanel)
            _endPanel = TryCast(GetTemplateChild("PART_EndAnswers"), WrapPanel)
            Rebuild()
        End Sub

        Private Sub Rebuild()
            If _startPanel Is Nothing OrElse _endPanel Is Nothing Then Return
            _startPanel.Children.Clear()
            _endPanel.Children.Clear()
            _buttonsById.Clear()
            _enabledById.Clear()
            _defaultButton = Nothing

            Dim m = If(_host?.Metrics(), KitMetrics.ForProfile(KitProfile.Compact, 1.0))

            If _helpButton IsNot Nothing Then
                _helpButton.Margin = New Thickness(0, 0, m.AnswerGap, 0)
                _startPanel.Children.Add(_helpButton)
            End If

            For Each el As FrameworkElement In _leading
                If el Is Nothing Then Continue For
                el.Margin = New Thickness(0, 0, m.AnswerGap, 0)
                _startPanel.Children.Add(el)
            Next

            Dim order = AnswerRules.Order(_answers)
            Dim defaultIdx As Integer = AnswerRules.DefaultIndex(_answers)

            For Each idx As Integer In order
                Dim ans = _answers(idx)
                Dim isDef As Boolean = (idx = defaultIdx)
                Dim btn = BuildAnswerButton(ans, isDef, m)
                _buttonsById(ans.Id) = btn
                _enabledById(ans.Id) = ans.Enabled
                If isDef Then _defaultButton = btn

                If ans.Role = AnswerRole.Other Then
                    btn.Margin = New Thickness(0, 0, m.AnswerGap, 0)
                    _startPanel.Children.Add(btn)
                Else
                    btn.Margin = New Thickness(m.AnswerGap, 0, 0, 0)
                    _endPanel.Children.Add(btn)
                End If
            Next
        End Sub

        Private Function BuildAnswerButton(ans As DialogAnswer, isDefault As Boolean, m As KitMetrics) As Button
            Dim content As New StackPanel With {
                .Orientation = Orientation.Horizontal,
                .VerticalAlignment = VerticalAlignment.Center,
                .HorizontalAlignment = HorizontalAlignment.Center
            }

            If ans.Elevated Then
                Dim shield = ElevationMark.Image(Math.Max(16, CInt(Math.Round(m.Glyph))))
                If shield IsNot Nothing Then
                    Dim shieldImage As New Image With {
                        .Source = shield,
                        .Width = m.Glyph,
                        .Height = m.Glyph,
                        .Margin = New Thickness(0, 0, m.ToolbarGap, 0),
                        .VerticalAlignment = VerticalAlignment.Center
                    }
                    Probe.ProbeHint.SetAllow(shieldImage, Probe.ProbeAllow.Decorative)
                    content.Children.Add(shieldImage)
                End If
            End If

            If Not String.IsNullOrEmpty(ans.Glyph) Then
                Dim g As New KitGlyph With {
                    .GlyphId = ans.Glyph,
                    .Side = m.Glyph,
                    .VerticalAlignment = VerticalAlignment.Center,
                    .Margin = New Thickness(0, 0, m.ToolbarGap, 0)
                }
                Probe.ProbeHint.SetAllow(g, Probe.ProbeAllow.Decorative)
                content.Children.Add(g)
            End If

            content.Children.Add(New AccessText With {
                .Text = KitText.ToAccessText(ans.Caption),
                .VerticalAlignment = VerticalAlignment.Center
            })

            Dim btn As New Button With {
                .Content = content,
                .MinWidth = m.AnswerMinWidth,
                .MinHeight = m.ControlHeight,
                .Padding = New Thickness(m.ButtonPadX, 0, m.ButtonPadX, 0),
                .IsEnabled = ans.Enabled AndAlso Not _busy
            }

            If ans.Role = AnswerRole.Destructive Then
                btn.SetResourceReference(StyleProperty, "Dialog.DestructiveAnswer")
            ElseIf isDefault Then
                btn.SetResourceReference(StyleProperty, "Dialog.DefaultAnswer")
                btn.BorderThickness = New Thickness(m.Hair2)
            Else
                btn.SetResourceReference(StyleProperty, "Dialog.AnswerButton")
            End If

            AutomationProperties.SetAutomationId(btn, ans.Id)
            AutomationProperties.SetName(btn, KitText.PlainText(ans.Caption))

            Dim captured = ans
            AddHandler btn.Click,
                Sub(s, e)
                    e.Handled = True
                    RaiseEvent Answered(Me, New AnswerEventArgs(captured))
                End Sub
            Return btn
        End Function

    End Class

End Namespace
