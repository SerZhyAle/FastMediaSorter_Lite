Imports System.Windows
Imports System.Windows.Automation
Imports System.Windows.Controls
Imports System.Windows.Data
Imports Sza.UiKit.Controls
Imports Sza.UiKit.Dialogs
Imports Sza.UiKit.Glyphs
Imports Sza.UiKit.Host
Imports Sza.UiKit.Model
Imports Sza.UiKit.Shell

Namespace Lists

    ''' <summary>The kit's menu (UI-23), built from kit commands.</summary>
    Public NotInheritable Class KitMenus
        Private Sub New()
        End Sub

        ''' <summary>A themed context menu of these commands, for the application's own elements. Call
        ''' KitApp.Ensure first, on the UI thread. A command whose Visible answers False is left out; enabled
        ''' state, check marks and live captions are read now and again each time the menu opens. Build a new
        ''' menu when the set of commands changes.</summary>
        ''' <param name="commands">In menu order. A separator is drawn above the first destructive command and
        ''' above every command with StartsGroup.</param>
        ''' <param name="context">What a command gets when it runs; Nothing means no selection and no page
        ''' session. Without a session a command that has Confirm asks in a kit dialog with no owner window.</param>
        ''' <param name="defaultCommandId">The command drawn in bold: what a double-click does.</param>
        Public Shared Function Create(commands As IReadOnlyList(Of KitCommand),
                                      Optional context As Func(Of CommandContext) = Nothing,
                                      Optional defaultCommandId As String = Nothing) As ContextMenu
            If commands Is Nothing Then Throw New ArgumentNullException(NameOf(commands))
            Dim host As IKitHost = KitApp.Host
            If host Is Nothing Then Throw New InvalidOperationException("KitApp.Ensure must be called before KitMenus.Create.")
            Return CreateWith(commands, context, defaultCommandId, StandaloneRunner(host), host)
        End Function

        ''' <summary>The runner of a menu that belongs to no page.</summary>
        Friend Shared Function StandaloneRunner(host As IKitHost) As CommandRunner
            Return New CommandRunner(Nothing, host, Function(question) KitDialogs.ShowAsync(Nothing, question))
        End Function

        ''' <summary><see cref="Create"/> with the caller's runner, so a menu rebuilt at every opening still
        ''' knows which of its commands is running.</summary>
        Friend Shared Function CreateWith(commands As IReadOnlyList(Of KitCommand), context As Func(Of CommandContext),
                                          defaultCommandId As String, runner As CommandRunner, host As IKitHost) As ContextMenu
            Dim contextOf As Func(Of CommandContext) =
                If(context, Function() New CommandContext(Nothing, Nothing, Nothing))
            Dim menu As ContextMenu = Build(commands, defaultCommandId, contextOf, runner, host, leaveOutHidden:=True)
            ' No kit window stands behind this menu: it gets the window's text size, font and language itself.
            KitLanguageSurface.Apply(menu, host)
            menu.SetResourceReference(Control.FontSizeProperty, "Metric.Text")
            Return menu
        End Function

        ''' <param name="leaveOutHidden">The kit's own bars and lists filter by Visible before they call, so
        ''' only the public path asks for it here.</param>
        Friend Shared Function Build(commands As IReadOnlyList(Of KitCommand), boldId As String,
                                     context As Func(Of CommandContext), runner As CommandRunner,
                                     host As IKitHost, Optional leaveOutHidden As Boolean = False) As ContextMenu
            Dim menu As New ContextMenu With {
                .FlowDirection = If(If(host?.IsRightToLeft, False), FlowDirection.RightToLeft, FlowDirection.LeftToRight)
            }
            menu.SetResourceReference(FrameworkElement.StyleProperty, "Kit.CommandMenu")
            Dim refreshers As New List(Of Action)()
            Dim hasDestructive As Boolean = False
            For Each row In RowsToDraw(commands, leaveOutHidden)
                Dim command As KitCommand = row.Command
                If command.Rank = CommandRank.Destructive AndAlso Not hasDestructive Then
                    hasDestructive = True
                    AddDivider(menu.Items)
                ElseIf row.StartsGroup Then
                    AddDivider(menu.Items)
                End If
                menu.Items.Add(BuildItem(command, boldId, context, runner, host, refreshers, leaveOutHidden))
            Next
            AddHandler menu.Opened,
                Sub(sender, args)
                    For Each refresh As Action In refreshers
                        refresh()
                    Next
                End Sub
            Return menu
        End Function

        ''' <summary>The rows to draw. A hidden command that opened a group hands its separator to the next
        ''' command that is shown.</summary>
        Private Shared Function RowsToDraw(commands As IEnumerable(Of KitCommand), leaveOutHidden As Boolean) _
                As List(Of (Command As KitCommand, StartsGroup As Boolean))
            Dim shown As New List(Of (Command As KitCommand, StartsGroup As Boolean))()
            Dim handedOn As Boolean = False
            For Each command As KitCommand In commands
                If leaveOutHidden Then
                    If command Is Nothing Then Continue For
                    If command.Visible IsNot Nothing AndAlso Not command.Visible.Invoke() Then
                        handedOn = handedOn OrElse command.StartsGroup
                        Continue For
                    End If
                End If
                shown.Add((command, command.StartsGroup OrElse handedOn))
                handedOn = False
            Next
            Return shown
        End Function

        ''' <summary>A separator never opens a menu and never follows another one.</summary>
        Private Shared Sub AddDivider(items As ItemCollection)
            If items.Count = 0 OrElse TypeOf items(items.Count - 1) Is Separator Then Return
            Dim divider As New Separator()
            divider.SetResourceReference(FrameworkElement.StyleProperty, "Kit.CommandMenuSeparator")
            items.Add(divider)
        End Sub

        Private Shared Function BuildItem(command As KitCommand, boldId As String, context As Func(Of CommandContext),
                                          runner As CommandRunner, host As IKitHost,
                                          refreshers As List(Of Action), leaveOutHidden As Boolean) As MenuItem
            Dim children As KitCommand() = command.Submenu?.Invoke()
            Dim isParent As Boolean = command.Submenu IsNot Nothing

            Dim item As New MenuItem()
            item.SetResourceReference(FrameworkElement.StyleProperty,
                If(isParent, "Kit.SubmenuItem",
                   If(command.Rank = CommandRank.Destructive, "Kit.DestructiveMenuItem", "Kit.CommandMenuItem")))
            If String.Equals(command.Id, boldId, StringComparison.Ordinal) Then item.FontWeight = FontWeights.Bold
            AutomationProperties.SetAutomationId(item, command.Id)
            ToolTipService.SetShowOnDisabled(item, True)

            Dim header As New DockPanel With {.LastChildFill = True}
            ' The chevron of a parent follows the menu's direction; a typed shortcut always reads left to right.
            Dim shortcutText As String = If(isParent, ChrW(&H203A).ToString(), command.Shortcut)
            Dim shortcut As New TextBlock With {.Text = shortcutText,
                .VerticalAlignment = VerticalAlignment.Center}
            If Not isParent Then shortcut.FlowDirection = FlowDirection.LeftToRight
            shortcut.SetResourceReference(FrameworkElement.StyleProperty, "Kit.MenuMutedText")
            DockPanel.SetDock(shortcut, Dock.Right)
            header.Children.Add(shortcut)
            ' A separate Dock.Right spacer inherits header.FlowDirection so the gap always sits between caption and shortcut in both LTR and RTL.
            If Not String.IsNullOrEmpty(shortcutText) Then
                Dim shortcutGap As New Border With {.IsHitTestVisible = False}
                shortcutGap.SetResourceReference(FrameworkElement.WidthProperty, "Metric.Gutter")
                DockPanel.SetDock(shortcutGap, Dock.Right)
                header.Children.Add(shortcutGap)
            End If
            ' A checkable row keeps the place of its mark in MenuItem.Icon; SharedSizeGroup aligns glyph and glyph-less rows.
            Dim mark As FrameworkElement = Nothing
            If command.Checked IsNot Nothing Then
                item.IsCheckable = True
                mark = KitCommandButton.CommandIcon(
                    New KitCommand(command.Id, command.Caption, Nothing) With {.Glyph = "action.confirm"}, host)
                BindMenuGlyphInk(mark, item)
            End If
            Dim icon As FrameworkElement = KitCommandButton.CommandIcon(command, host)
            BindMenuGlyphInk(icon, item)
            item.Icon = CombineLeadingIcons(mark, icon)
            Dim label As New AccessText With {.VerticalAlignment = VerticalAlignment.Center}
            If String.IsNullOrEmpty(command.Description) Then
                header.Children.Add(label)
            Else
                Dim lines As New StackPanel With {.VerticalAlignment = VerticalAlignment.Center}
                Dim second As New TextBlock With {.Text = command.Description, .TextWrapping = TextWrapping.Wrap,
                    .HorizontalAlignment = HorizontalAlignment.Left}
                second.SetResourceReference(FrameworkElement.StyleProperty, "Kit.MenuMutedText")
                second.SetResourceReference(FrameworkElement.MaxWidthProperty, "Metric.TipMaxWidth")
                lines.Children.Add(label)
                lines.Children.Add(second)
                header.Children.Add(lines)
            End If
            item.Header = header

            Dim refresh As Action =
                Sub()
                    Dim reason As String = Nothing
                    Dim caption = If(command.LiveCaption?.Invoke(), command.Caption)
                    label.Text = KitText.ToAccessText(caption)
                    If isParent Then
                        item.IsEnabled = item.HasItems AndAlso
                            (command.CanRun Is Nothing OrElse command.CanRun.Invoke(context()))
                        If Not item.IsEnabled Then reason = command.DisabledReason?.Invoke(context())
                    Else
                        item.IsEnabled = runner.Evaluate(command, context(), reason)
                    End If
                    item.ToolTip = If(String.IsNullOrEmpty(reason),
                        If(String.IsNullOrEmpty(command.Hint), Nothing, command.Hint), reason)
                    If mark IsNot Nothing Then
                        item.IsChecked = command.Checked.Invoke()
                        mark.Visibility = If(item.IsChecked, Visibility.Visible, Visibility.Hidden)
                    End If
                    AutomationProperties.SetName(item, ShellRules.PlainCaption(caption))
                    AutomationProperties.SetHelpText(item, String.Join(" ", {reason, command.Description, command.Shortcut}.
                        Where(Function(value) Not String.IsNullOrEmpty(value))))
                End Sub
            If isParent Then
                If children IsNot Nothing Then
                    For Each row In RowsToDraw(children, leaveOutHidden)
                        If row.StartsGroup Then AddDivider(item.Items)
                        item.Items.Add(BuildItem(row.Command, boldId, context, runner, host, refreshers, leaveOutHidden))
                    Next
                End If
            Else
                AddHandler item.Click,
                    Async Sub(sender, args)
                        args.Handled = True
                        Await runner.RunAsync(command, context())
                    End Sub
            End If
            refresh()
            refreshers.Add(refresh)
            Return item
        End Function

        ''' <summary>Binds the glyph's ink to its owning menu item's foreground, so it follows the item's
        ''' highlight and disabled states. A direct source binding, never an ancestor lookup: the icon of a
        ''' closed menu is not in the item's visual tree, and a FindAncestor binding reports an error there.</summary>
        Friend Shared Sub BindMenuGlyphInk(element As FrameworkElement, item As MenuItem)
            Dim glyph As KitGlyph = TryCast(element, KitGlyph)
            If glyph Is Nothing OrElse item Is Nothing Then Return
            glyph.SetBinding(KitGlyph.InkProperty, New Binding("Foreground") With {.Source = item})
        End Sub

        Private Shared Function CombineLeadingIcons(mark As FrameworkElement, icon As FrameworkElement) As FrameworkElement
            If mark Is Nothing Then Return icon
            If icon Is Nothing Then Return mark
            Dim panel As New StackPanel With {
                .Orientation = Orientation.Horizontal,
                .VerticalAlignment = VerticalAlignment.Center
            }
            panel.Children.Add(mark)
            Dim spacer As New Border With {.IsHitTestVisible = False}
            spacer.SetResourceReference(FrameworkElement.WidthProperty, "Metric.Sp2")
            panel.Children.Add(spacer)
            panel.Children.Add(icon)
            Return panel
        End Function
    End Class
End Namespace
