Imports System.Windows
Imports System.Windows.Automation
Imports System.Windows.Controls
Imports Fms.UiKit.Controls
Imports Fms.UiKit.Host
Imports Fms.UiKit.Model
Imports Fms.UiKit.Shell

Namespace Lists
    Friend NotInheritable Class KitMenus
        Private Sub New()
        End Sub

        Friend Shared Function Build(commands As IReadOnlyList(Of KitCommand), boldId As String,
                                     context As Func(Of CommandContext), runner As CommandRunner,
                                     host As IKitHost) As ContextMenu
            Dim menu As New ContextMenu With {
                .FlowDirection = If(If(host?.IsRightToLeft, False), FlowDirection.RightToLeft, FlowDirection.LeftToRight)
            }
            menu.SetResourceReference(FrameworkElement.StyleProperty, "Kit.CommandMenu")
            Dim refreshers As New List(Of Action)()
            Dim hasDestructive As Boolean = False
            For Each command As KitCommand In commands
                If command.Rank = CommandRank.Destructive AndAlso Not hasDestructive Then
                    hasDestructive = True
                    If menu.Items.Count > 0 Then
                        Dim divider As New Separator()
                        divider.SetResourceReference(FrameworkElement.StyleProperty, "Kit.CommandMenuSeparator")
                        menu.Items.Add(divider)
                    End If
                End If

                Dim item As New MenuItem()
                item.SetResourceReference(FrameworkElement.StyleProperty,
                    If(command.Rank = CommandRank.Destructive, "Kit.DestructiveMenuItem", "Kit.CommandMenuItem"))
                If String.Equals(command.Id, boldId, StringComparison.Ordinal) Then item.FontWeight = FontWeights.Bold
                AutomationProperties.SetAutomationId(item, command.Id)
                ToolTipService.SetShowOnDisabled(item, True)

                Dim header As New DockPanel With {.LastChildFill = True}
                Dim shortcut As New TextBlock With {.Text = command.Shortcut, .FlowDirection = FlowDirection.LeftToRight,
                    .VerticalAlignment = VerticalAlignment.Center}
                shortcut.SetResourceReference(TextBlock.ForegroundProperty, "Theme.TextMuted")
                DockPanel.SetDock(shortcut, Dock.Right)
                header.Children.Add(shortcut)
                Dim glyph = KitCommandButton.CommandIcon(command, host)
                If glyph IsNot Nothing Then
                    DockPanel.SetDock(glyph, Dock.Left)
                    header.Children.Add(glyph)
                    Dim spacer As New Border()
                    spacer.SetResourceReference(FrameworkElement.WidthProperty, "Metric.Sp2")
                    DockPanel.SetDock(spacer, Dock.Left)
                    header.Children.Add(spacer)
                End If
                Dim label As New AccessText With {.VerticalAlignment = VerticalAlignment.Center}
                header.Children.Add(label)
                item.Header = header

                Dim refresh As Action =
                    Sub()
                        Dim reason As String = Nothing
                        Dim caption = If(command.LiveCaption?.Invoke(), command.Caption)
                        label.Text = KitText.ToAccessText(caption)
                        item.IsEnabled = runner.Evaluate(command, context(), reason)
                        item.ToolTip = If(String.IsNullOrEmpty(reason), Nothing, reason)
                        AutomationProperties.SetName(item, ShellRules.PlainCaption(caption))
                        AutomationProperties.SetHelpText(item, String.Join(" ", {reason, command.Shortcut}.Where(
                            Function(value) Not String.IsNullOrEmpty(value))))
                    End Sub
                AddHandler item.Click,
                    Async Sub(sender, args)
                        args.Handled = True
                        Await runner.RunAsync(command, context())
                    End Sub
                refresh()
                refreshers.Add(refresh)
                menu.Items.Add(item)
            Next
            AddHandler menu.Opened,
                Sub(sender, args)
                    For Each refresh As Action In refreshers
                        refresh()
                    Next
                End Sub
            Return menu
        End Function
    End Class
End Namespace
