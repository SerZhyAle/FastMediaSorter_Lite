Imports System.Windows
Imports System.Windows.Automation
Imports System.Windows.Automation.Peers
Imports System.Windows.Controls
Imports System.Windows.Media
Imports Sza.UiKit.Glyphs
Imports Sza.UiKit.Host
Imports Sza.UiKit.Lists
Imports Sza.UiKit.Model
Imports Sza.UiKit.Shell

Namespace Controls
    Friend Enum CommandLook
        Flat = 0
        Framed = 1
    End Enum

    Friend NotInheritable Class KitCommandButton
        Inherits Button

        Public Shared ReadOnly IsCheckedProperty As DependencyProperty = DependencyProperty.Register(
            NameOf(IsChecked), GetType(Boolean), GetType(KitCommandButton), New FrameworkPropertyMetadata(False))

        Private ReadOnly _context As Func(Of CommandContext)
        Private ReadOnly _runner As CommandRunner
        Private ReadOnly _label As AccessText
        Private ReadOnly _badge As Grid
        Private ReadOnly _icon As FrameworkElement
        Private ReadOnly _swatch As Border
        Private ReadOnly _activity As ProgressBar
        Private ReadOnly _dropGap As Border
        Private ReadOnly _dropMark As KitGlyph
        Private _lastSwatchColor As Color?
        Private _appliedChecked As Boolean

        Friend Sub New(command As KitCommand, context As Func(Of CommandContext), runner As CommandRunner, look As CommandLook)
            Me.Command = command
            _context = context
            _runner = runner

            Dim metrics = If(runner.Host?.Metrics(), KitMetrics.ForProfile(KitProfile.Compact, 1.0))
            Dim panel As New StackPanel With {.Orientation = Orientation.Horizontal, .VerticalAlignment = VerticalAlignment.Center}
            _badge = New Grid With {
                .Width = metrics.Glyph,
                .Height = metrics.Glyph,
                .Margin = If(command.HideCaption, New Thickness(0), New Thickness(0, 0, metrics.ToolbarGap, 0))
            }
            If command.Swatch IsNot Nothing Then
                _swatch = New Border With {
                    .Width = metrics.Glyph,
                    .Height = metrics.Glyph
                }
                _swatch.SetResourceReference(Border.BorderBrushProperty, "Theme.Border")
                _swatch.SetResourceReference(Border.BorderThicknessProperty, "Metric.BorderThickness")
                _badge.Children.Add(_swatch)
            Else
                _icon = CommandIcon(command, runner.Host)
                If _icon IsNot Nothing Then _badge.Children.Add(_icon)
            End If
            _activity = New DecorativeActivityBar With {.IsIndeterminate = False, .Visibility = Visibility.Collapsed,
                .Height = metrics.ProgressHeight, .VerticalAlignment = VerticalAlignment.Center, .Focusable = False}
            _badge.Children.Add(_activity)
            panel.Children.Add(_badge)
            _label = New AccessText With {.VerticalAlignment = VerticalAlignment.Center}
            If Not command.HideCaption Then
                panel.Children.Add(_label)
            End If
            If command.Submenu IsNot Nothing Then
                _dropGap = New Border With {.IsHitTestVisible = False}
                _dropGap.SetResourceReference(WidthProperty, "Metric.GroupGap")
                panel.Children.Add(_dropGap)
                _dropMark = New KitGlyph With {
                    .GlyphId = "nav.dropdown",
                    .VerticalAlignment = VerticalAlignment.Center
                }
                _dropMark.SetResourceReference(KitGlyph.SideProperty, "Metric.Glyph")
                Probe.ProbeHint.SetAllow(_dropMark, Probe.ProbeAllow.Decorative)
                panel.Children.Add(_dropMark)
            End If
            Content = panel
            Dim targetHeight As Double = Math.Max(metrics.TargetMin, metrics.ControlHeight)
            MinHeight = targetHeight
            If command.HideCaption AndAlso command.Submenu Is Nothing Then
                Dim minGlyphWidth As Double = If(look = CommandLook.Flat, metrics.Glyph + (10.0 * metrics.Factor), targetHeight)
                Dim btnWidth As Double = Math.Max(targetHeight, minGlyphWidth)
                Width = btnWidth
                Height = targetHeight
                MinWidth = btnWidth
                Padding = New Thickness(0)
            Else
                MinWidth = metrics.TargetMin
                Dim pad = If(look = CommandLook.Flat, metrics.ToolbarPadX, metrics.ButtonPadX)
                Padding = New Thickness(pad, 0, pad, 0)
            End If
            SetResourceReference(StyleProperty, StyleKey(command.Rank, look))
            If command.Rank = CommandRank.Primary Then
                BorderThickness = New Thickness(metrics.Hair2)
            End If
            AutomationProperties.SetAutomationId(Me, command.Id)
            ToolTipService.SetShowOnDisabled(Me, True)
            AddHandler IsEnabledChanged, AddressOf OnIsEnabledChanged
            AddHandler Click, AddressOf OnClickCommand
            Refresh()
        End Sub

        Public Property IsChecked As Boolean
            Get
                Return CBool(GetValue(IsCheckedProperty))
            End Get
            Set(value As Boolean)
                SetValue(IsCheckedProperty, value)
            End Set
        End Property

        Friend Shadows ReadOnly Property Command As KitCommand

        Friend Sub Refresh()
            Dim args = _context()
            Dim reason As String = Nothing
            Dim caption As String = If(Command.LiveCaption?.Invoke(), Command.Caption)
            Dim busy As Boolean = _runner.IsBusy(Command)
            If Not Command.HideCaption Then
                _label.Text = KitText.ToAccessText(caption)
            End If
            If _icon IsNot Nothing Then _icon.Visibility = If(busy, Visibility.Hidden, Visibility.Visible)
            If _swatch IsNot Nothing Then
                Dim colorValue As Color? = Command.Swatch.Invoke()
                If colorValue.HasValue Then
                    If Not _lastSwatchColor.HasValue OrElse _lastSwatchColor.Value <> colorValue.Value Then
                        Dim brush As New SolidColorBrush(colorValue.Value)
                        brush.Freeze()
                        _swatch.Background = brush
                        _lastSwatchColor = colorValue
                    End If
                    _swatch.Visibility = If(busy, Visibility.Hidden, Visibility.Visible)
                Else
                    _swatch.Visibility = Visibility.Collapsed
                End If
            End If
            _badge.Visibility = If(_icon IsNot Nothing OrElse
                                   (_swatch IsNot Nothing AndAlso _swatch.Visibility <> Visibility.Collapsed) OrElse
                                   busy,
                                   Visibility.Visible, Visibility.Collapsed)
            If _dropGap IsNot Nothing Then
                Dim hasPreceding As Boolean = (Not Command.HideCaption) OrElse (_badge.Visibility = Visibility.Visible)
                _dropGap.Visibility = If(hasPreceding, Visibility.Visible, Visibility.Collapsed)
            End If
            _activity.Visibility = If(busy, Visibility.Visible, Visibility.Collapsed)
            _activity.IsIndeterminate = busy
            IsEnabled = _runner.Evaluate(Command, args, reason)
            ApplyGlyphInk()
            Dim isHeld As Boolean = If(Command.Checked IsNot Nothing, Command.Checked.Invoke(), False)
            IsChecked = isHeld
            If isHeld Then
                SetResourceReference(BackgroundProperty, "Theme.SurfaceSelected")
                SetResourceReference(BorderBrushProperty, "Theme.AccentRing")
                _appliedChecked = True
            ElseIf _appliedChecked Then
                ClearValue(BackgroundProperty)
                ClearValue(BorderBrushProperty)
                _appliedChecked = False
            End If
            Dim fallbackTip As String = If(String.IsNullOrEmpty(Command.Hint),
                                           If(Command.HideCaption, ShellRules.PlainCaption(caption), Nothing),
                                           Command.Hint)
            ToolTip = If(String.IsNullOrEmpty(reason), fallbackTip, reason)
            AutomationProperties.SetName(Me, ShellRules.PlainCaption(caption))
            AutomationProperties.SetHelpText(Me, String.Join(" ", {reason, Command.Shortcut}.Where(
                Function(value) Not String.IsNullOrEmpty(value))))
        End Sub

        Private Sub OnIsEnabledChanged(sender As Object, e As DependencyPropertyChangedEventArgs)
            ApplyGlyphInk()
        End Sub

        Private Sub ApplyGlyphInk()
            ' The glyph carries its own ink, so the disabled caption colour does not reach it.
            TryCast(_icon, KitGlyph)?.SetResourceReference(KitGlyph.InkProperty, InkKey(Command.Rank, IsEnabled))
        End Sub

        Private Async Sub OnClickCommand(sender As Object, e As RoutedEventArgs)
            e.Handled = True
            ' A parent runs nothing itself: its button opens the children below it.
            If Command.Submenu IsNot Nothing Then
                OpenMenu()
                Return
            End If
            Dim running = _runner.RunAsync(Command, _context())
            Refresh()
            Await running
            Refresh()
        End Sub

        Friend Sub OpenMenu()
            If Command.Submenu Is Nothing Then Return
            Dim menu = KitMenus.Build(Command.Submenu.Invoke(), Nothing, _context, _runner, _runner.Host)
            menu.PlacementTarget = Me
            menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom
            ContextMenu = menu
            menu.IsOpen = True
        End Sub

        Private Shared Function StyleKey(rank As CommandRank, look As CommandLook) As String
            Select Case rank
                Case CommandRank.Primary
                    Return "Kit.PrimaryCommand"
                Case CommandRank.Destructive
                    Return "Kit.DestructiveCommand"
                Case Else
                    Return If(look = CommandLook.Framed, "Kit.FramedCommand", "Kit.FlatCommand")
            End Select
        End Function

        Friend Shared Function CommandIcon(command As KitCommand, host As IKitHost) As FrameworkElement
            Dim side = If(host?.Metrics().Glyph, 16.0)
            If command.Elevated Then
                Dim source = ElevationMark.Image(CInt(Math.Round(side)))
                If source Is Nothing Then Return Nothing
                Dim shield As New Image With {.Source = source, .Width = side, .Height = side}
                Probe.ProbeHint.SetAllow(shield, Probe.ProbeAllow.Decorative)
                Return shield
            End If
            If String.IsNullOrEmpty(command.Glyph) Then Return Nothing
            Dim glyph As New KitGlyph With {.GlyphId = command.Glyph, .Side = side}
            glyph.SetResourceReference(KitGlyph.InkProperty, InkKey(command.Rank, True))
            Probe.ProbeHint.SetAllow(glyph, Probe.ProbeAllow.Decorative)
            Return glyph
        End Function

        Private Shared Function InkKey(rank As CommandRank, enabled As Boolean) As String
            If Not enabled Then Return "Theme.TextDisabled"
            Return If(rank = CommandRank.Destructive, "Theme.Danger", "Theme.TextPrimary")
        End Function

        ''' <summary>Internal button busy indicator omitted from UIA so toolbar buttons do not expose anonymous
        ''' ControlType.ProgressBar children to screen readers or automation (FMSWIN-1067).</summary>
        Private NotInheritable Class DecorativeActivityBar
            Inherits ProgressBar

            Protected Overrides Function OnCreateAutomationPeer() As AutomationPeer
                Return Nothing
            End Function
        End Class
    End Class
End Namespace
