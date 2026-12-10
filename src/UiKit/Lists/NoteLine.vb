Imports System.Windows
Imports System.Windows.Automation
Imports System.Windows.Automation.Peers
Imports System.Windows.Controls
Imports Sza.UiKit.Controls
Imports Sza.UiKit.Glyphs
Imports Sza.UiKit.Host
Imports Sza.UiKit.Model

Namespace Lists
    Friend NotInheritable Class NoteLine
        Inherits Control

        Private ReadOnly _host As IKitHost
        Private ReadOnly _stripe As Border
        Private ReadOnly _mark As KitGlyph
        Private ReadOnly _label As TextBlock
        Private ReadOnly _action As ContentControl
        Private _tone As Tone
        Private _caption As String = ""   ' the label draws marked values as runs and cannot report it back
        Private _command As KitCommand
        Private _commandContext As Func(Of CommandContext)

        Friend Sub New(host As IKitHost)
            _host = host
            FlowDirection = If(host.IsRightToLeft, FlowDirection.RightToLeft, FlowDirection.LeftToRight)
            SetResourceReference(StyleProperty, "Kit.NoteLine")

            Dim layout As New DockPanel()
            _stripe = New Border()
            _stripe.SetResourceReference(WidthProperty, "Metric.BannerLine")
            DockPanel.SetDock(_stripe, Dock.Left)
            layout.Children.Add(_stripe)

            Dim gap = host.Metrics().Gap
            _mark = New KitGlyph With {.VerticalAlignment = VerticalAlignment.Center, .Margin = New Thickness(gap, 0, 0, 0)}
            _mark.SetResourceReference(KitGlyph.SideProperty, "Metric.Glyph")
            Probe.ProbeHint.SetAllow(_mark, Probe.ProbeAllow.Decorative)
            DockPanel.SetDock(_mark, Dock.Left)
            layout.Children.Add(_mark)

            _action = New ContentControl With {.Focusable = False, .VerticalAlignment = VerticalAlignment.Center}
            DockPanel.SetDock(_action, Dock.Right)
            layout.Children.Add(_action)

            _label = New TextBlock With {.TextWrapping = TextWrapping.Wrap, .VerticalAlignment = VerticalAlignment.Center,
                .Margin = New Thickness(gap, 0, gap, 0)}
            layout.Children.Add(_label)

            Tag = layout
            Tone = Tone.Neutral
            Text = ""
        End Sub

        Friend Property Text As String
            Get
                Return _caption
            End Get
            Set(value As String)
                Dim caption = If(value, "")
                Dim changed As Boolean = Not String.Equals(_caption, caption, StringComparison.Ordinal)
                _caption = caption
                KitBidi.SetText(_label, caption)
                Visibility = If(String.IsNullOrEmpty(value), Visibility.Collapsed, Visibility.Visible)
                AutomationProperties.SetName(Me, caption)
                If changed AndAlso Visibility = Visibility.Visible Then
                    Dim peer = UIElementAutomationPeer.FromElement(Me)
                    peer?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged)
                End If
            End Set
        End Property

        Friend Property Tone As Tone
            Get
                Return _tone
            End Get
            Set(value As Tone)
                _tone = value
                ' The stripe and the glyph keep the mark tone (ICON-RENDER); the label is text and takes
                ' the readable ink of the same state (FMSWIN-0628, APP-STYLE 0.10 section 10).
                Dim role As String = "Theme.TextMuted"
                Dim inkRole As String = "Theme.TextMuted"
                Dim glyph As String = Nothing
                Select Case value
                    Case Tone.Ok
                        role = "Theme.Success"
                        inkRole = "Theme.SuccessInk"
                        glyph = "status.ok"
                    Case Tone.Info
                        role = "Theme.Info"
                        inkRole = "Theme.InfoInk"
                        glyph = "app.info"
                    Case Tone.Warning
                        role = "Theme.Warning"
                        inkRole = "Theme.WarningInk"
                        glyph = "status.warning"
                    Case Tone.Danger
                        role = "Theme.Danger"
                        inkRole = "Theme.DangerInk"
                        glyph = "status.error"
                End Select
                _stripe.SetResourceReference(Border.BackgroundProperty, role)
                _mark.GlyphId = glyph
                _mark.Visibility = If(glyph Is Nothing, Visibility.Collapsed, Visibility.Visible)
                _mark.SetResourceReference(KitGlyph.InkProperty, role)
                _label.SetResourceReference(TextBlock.ForegroundProperty, inkRole)
                AutomationProperties.SetLiveSetting(Me, If(value = Tone.Danger, AutomationLiveSetting.Assertive, AutomationLiveSetting.Polite))
            End Set
        End Property

        Friend Property Command As KitCommand
            Get
                Return _command
            End Get
            Set(value As KitCommand)
                If Object.ReferenceEquals(value, _command) Then Return
                _command = value
                SetAction()
            End Set
        End Property

        Friend Property CommandContext As Func(Of CommandContext)
            Get
                Return _commandContext
            End Get
            Set(value As Func(Of CommandContext))
                _commandContext = value
                SetAction()
            End Set
        End Property

        Private Sub SetAction()
            _action.Content = If(_command Is Nothing OrElse _commandContext Is Nothing, Nothing,
                New KitCommandButton(_command, _commandContext, New CommandRunner(Nothing, _host), CommandLook.Framed))
        End Sub

        Protected Overrides Function OnCreateAutomationPeer() As AutomationPeer
            Return New FrameworkElementAutomationPeer(Me)
        End Function
    End Class
End Namespace
