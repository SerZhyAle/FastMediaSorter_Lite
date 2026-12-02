Imports System.Windows
Imports System.Windows.Automation
Imports System.Windows.Controls
Imports System.Windows.Media
Imports Fms.UiKit.Glyphs
Imports Fms.UiKit.Host
Imports Fms.UiKit.Lists
Imports Fms.UiKit.Model
Imports Fms.UiKit.Shell

Namespace Controls
    Friend Enum CommandLook
        Flat = 0
        Framed = 1
    End Enum

    Friend NotInheritable Class KitCommandButton
        Inherits Button

        Private ReadOnly _context As Func(Of CommandContext)
        Private ReadOnly _runner As CommandRunner
        Private ReadOnly _label As AccessText
        Private ReadOnly _icon As FrameworkElement
        Private ReadOnly _activity As ProgressBar

        Friend Sub New(command As KitCommand, context As Func(Of CommandContext), runner As CommandRunner, look As CommandLook)
            Me.Command = command
            _context = context
            _runner = runner

            Dim metrics = If(runner.Host?.Metrics(), KitMetrics.ForProfile(KitProfile.Compact, 1.0))
            Dim panel As New StackPanel With {.Orientation = Orientation.Horizontal, .VerticalAlignment = VerticalAlignment.Center}
            Dim badge As New Grid With {.Width = metrics.Glyph, .Height = metrics.Glyph,
                .Margin = New Thickness(0, 0, metrics.ToolbarGap, 0)}
            _icon = CommandIcon(command, runner.Host)
            If _icon IsNot Nothing Then badge.Children.Add(_icon)
            _activity = New ProgressBar With {.IsIndeterminate = False, .Visibility = Visibility.Hidden,
                .Height = metrics.ProgressHeight, .VerticalAlignment = VerticalAlignment.Center, .Focusable = False}
            badge.Children.Add(_activity)
            panel.Children.Add(badge)
            _label = New AccessText With {.VerticalAlignment = VerticalAlignment.Center}
            panel.Children.Add(_label)
            Content = panel
            MinWidth = metrics.TargetMin
            MinHeight = Math.Max(metrics.TargetMin, metrics.ControlHeight)
            Dim pad = If(look = CommandLook.Flat, metrics.ToolbarPadX, metrics.ButtonPadX)
            Padding = New Thickness(pad, 0, pad, 0)
            SetResourceReference(StyleProperty, StyleKey(command.Rank, look))
            AutomationProperties.SetAutomationId(Me, command.Id)
            ToolTipService.SetShowOnDisabled(Me, True)
            AddHandler Click, AddressOf OnClickCommand
            Refresh()
        End Sub

        Friend Shadows ReadOnly Property Command As KitCommand

        Friend Sub Refresh()
            Dim args = _context()
            Dim reason As String = Nothing
            Dim caption As String = If(Command.LiveCaption?.Invoke(), Command.Caption)
            Dim busy As Boolean = _runner.IsBusy(Command)
            _label.Text = KitText.ToAccessText(caption)
            If _icon IsNot Nothing Then _icon.Visibility = If(busy, Visibility.Hidden, Visibility.Visible)
            _activity.Visibility = If(busy, Visibility.Visible, Visibility.Hidden)
            _activity.IsIndeterminate = busy
            IsEnabled = _runner.Evaluate(Command, args, reason)
            ' The glyph carries its own ink, so the disabled caption colour does not reach it.
            TryCast(_icon, KitGlyph)?.SetResourceReference(KitGlyph.InkProperty, InkKey(Command.Rank, IsEnabled))
            ToolTip = If(String.IsNullOrEmpty(reason), Nothing, reason)
            AutomationProperties.SetName(Me, ShellRules.PlainCaption(caption))
            AutomationProperties.SetHelpText(Me, String.Join(" ", {reason, Command.Shortcut}.Where(
                Function(value) Not String.IsNullOrEmpty(value))))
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
                Return New Image With {.Source = source, .Width = side, .Height = side}
            End If
            If String.IsNullOrEmpty(command.Glyph) Then Return Nothing
            Dim glyph As New KitGlyph With {.GlyphId = command.Glyph, .Side = side}
            glyph.SetResourceReference(KitGlyph.InkProperty, InkKey(command.Rank, True))
            Return glyph
        End Function

        Private Shared Function InkKey(rank As CommandRank, enabled As Boolean) As String
            If Not enabled Then Return "Theme.TextDisabled"
            Return If(rank = CommandRank.Destructive, "Theme.Danger", "Theme.TextPrimary")
        End Function
    End Class
End Namespace
