Imports System.Linq
Imports System.Windows
Imports System.Windows.Automation
Imports System.Windows.Controls
Imports Sza.UiKit.Glyphs
Imports Sza.UiKit.Host
Imports Sza.UiKit.Lists
Imports Sza.UiKit.Model
Imports Sza.UiKit.Shell

Namespace Controls

    ''' <summary>Wrapping strip of status/action chips: a state mark for a tone other than Neutral, Key in SemiBold +
    ''' Caption, focusable button when Command is set. The tooltip is also the chip's help text.</summary>
    Public NotInheritable Class KitChipStrip
        Inherits Control

        Private ReadOnly _chipsProvider As Func(Of KitChip())
        Private ReadOnly _host As IKitHost
        Private ReadOnly _runner As CommandRunner
        Private _panel As WrapPanel

        Shared Sub New()
            DefaultStyleKeyProperty.OverrideMetadata(GetType(KitChipStrip), New FrameworkPropertyMetadata(GetType(KitChipStrip)))
        End Sub

        Public Sub New(chips As Func(Of KitChip()))
            Me.New(chips, KitApp.Host)
        End Sub

        Friend Sub New(chips As Func(Of KitChip()), host As IKitHost)
            If chips Is Nothing Then Throw New ArgumentNullException(NameOf(chips))
            _chipsProvider = chips
            _host = host
            _runner = New CommandRunner(Nothing, host)
            Focusable = False
            FlowDirection = If(If(host?.IsRightToLeft, False), FlowDirection.RightToLeft, FlowDirection.LeftToRight)
        End Sub

        Public Overrides Sub OnApplyTemplate()
            MyBase.OnApplyTemplate()
            _panel = TryCast(GetTemplateChild("PART_ChipPanel"), WrapPanel)
            Refresh()
        End Sub

        Public Sub Refresh()
            If _panel Is Nothing Then Return
            ' A rebuild replaces the buttons, so the focused chip is found again by its id.
            Dim focused As UIElement = _panel.Children.OfType(Of UIElement)().FirstOrDefault(Function(child) child.IsKeyboardFocused)
            Dim focusedId As String = If(focused Is Nothing, Nothing, AutomationProperties.GetAutomationId(focused))
            _panel.Children.Clear()
            Dim items = If(_chipsProvider.Invoke(), Array.Empty(Of KitChip)())
            Dim m = If(_host?.Metrics(), KitMetrics.ForProfile(KitProfile.Compact, 1.0))

            For Each chip As KitChip In items
                If chip Is Nothing Then Continue For
                Dim content As New StackPanel With {
                    .Orientation = Orientation.Horizontal,
                    .VerticalAlignment = VerticalAlignment.Center
                }
                Dim hasCaption As Boolean = Not String.IsNullOrEmpty(chip.Caption)
                If chip.Tone <> Tone.Neutral Then
                    Dim mark As New KitGlyph With {
                        .GlyphId = StatusBand.ToneGlyph(chip.Tone),
                        .Side = m.Glyph,
                        .Margin = New Thickness(0, 0, m.ToolbarGap, 0),
                        .VerticalAlignment = VerticalAlignment.Center
                    }
                    mark.SetResourceReference(KitGlyph.InkProperty, InkKeyFor(chip.Tone))
                    Probe.ProbeHint.SetAllow(mark, Probe.ProbeAllow.Decorative)
                    content.Children.Add(mark)
                End If
                If Not String.IsNullOrEmpty(chip.Key) Then
                    Dim keyTb As New TextBlock With {
                        .Text = chip.Key,
                        .FontWeight = FontWeights.SemiBold,
                        .Margin = New Thickness(0, 0, If(hasCaption, m.HeadingGap, 0), 0),
                        .VerticalAlignment = VerticalAlignment.Center
                    }
                    content.Children.Add(keyTb)
                End If
                If hasCaption Then
                    content.Children.Add(New TextBlock With {
                        .Text = chip.Caption,
                        .VerticalAlignment = VerticalAlignment.Center
                    })
                End If

                If chip.Command IsNot Nothing Then
                    Dim capturedCmd = chip.Command
                    Dim btn As New Button With {
                        .Content = content,
                        .MinHeight = m.ControlHeight,
                        .Padding = New Thickness(m.ButtonPadX, 0, m.ButtonPadX, 0),
                        .Margin = New Thickness(0, 0, m.ToolbarGap, m.ToolbarGap),
                        .ToolTip = If(String.IsNullOrEmpty(chip.ToolTip), Nothing, chip.ToolTip)
                    }
                    btn.SetResourceReference(StyleProperty, "Kit.FramedCommand")
                    AutomationProperties.SetAutomationId(btn, chip.Id)
                    AutomationProperties.SetName(btn, Trim(If(chip.Key, "") & " " & If(chip.Caption, "")))
                    AutomationProperties.SetHelpText(btn, If(chip.ToolTip, ""))
                    AddHandler btn.Click, Async Sub(s, e)
                                              e.Handled = True
                                              Await _runner.RunAsync(capturedCmd, New CommandContext(Nothing, Nothing, Nothing))
                                          End Sub
                    _panel.Children.Add(btn)
                Else
                    Dim border As New Border With {
                        .Child = content,
                        .MinHeight = m.ControlHeight,
                        .Padding = New Thickness(m.ButtonPadX, 0, m.ButtonPadX, 0),
                        .Margin = New Thickness(0, 0, m.ToolbarGap, m.ToolbarGap),
                        .ToolTip = If(String.IsNullOrEmpty(chip.ToolTip), Nothing, chip.ToolTip)
                    }
                    border.SetResourceReference(Border.BackgroundProperty, "Theme.SurfaceRaised")
                    border.SetResourceReference(Border.BorderBrushProperty, "Theme.BorderDim")
                    border.SetResourceReference(Border.BorderThicknessProperty, "Metric.BorderThickness")
                    border.SetResourceReference(Border.CornerRadiusProperty, "Metric.CornerRadius")
                    AutomationProperties.SetAutomationId(border, chip.Id)
                    AutomationProperties.SetName(border, Trim(If(chip.Key, "") & " " & If(chip.Caption, "")))
                    AutomationProperties.SetHelpText(border, If(chip.ToolTip, ""))
                    _panel.Children.Add(border)
                End If
            Next

            If String.IsNullOrEmpty(focusedId) Then Return
            Dim again As UIElement = _panel.Children.OfType(Of UIElement)().FirstOrDefault(
                Function(child) String.Equals(AutomationProperties.GetAutomationId(child), focusedId, StringComparison.Ordinal))
            If again Is Nothing Then Return
            _panel.UpdateLayout()
            again.Focus()
        End Sub

        ' The chip mark is the state carrier of the chip and was graded with the text inks (FMSWIN-0628),
        ' so it reads the readable ink roles, not the mark tones.
        Private Shared Function InkKeyFor(tone As Tone) As String
            Select Case tone
                Case Tone.Ok : Return "Theme.SuccessInk"
                Case Tone.Info : Return "Theme.InfoInk"
                Case Tone.Warning : Return "Theme.WarningInk"
                Case Tone.Danger : Return "Theme.DangerInk"
                Case Else : Return "Theme.TextMuted"
            End Select
        End Function

    End Class

End Namespace
