Imports System.Windows
Imports System.Windows.Automation
Imports System.Windows.Controls
Imports Sza.UiKit.Glyphs
Imports Sza.UiKit.Host
Imports Sza.UiKit.Lists
Imports Sza.UiKit.Model

Namespace Shell

    Friend NotInheritable Class ShellCommandHost
        Inherits StackPanel

        Private ReadOnly _commands As KitCommand()
        Private ReadOnly _contextFactory As Func(Of CommandContext)
        Private ReadOnly _runner As CommandRunner
        Private ReadOnly _buttons As New List(Of (Command As KitCommand, Button As Button, Gap As Border))()
        Private ReadOnly _glyphOnly As Boolean

        ''' <summary><paramref name="glyphOnly"/> draws a command that has a glyph without its caption; the
        ''' caption stays as the button's tooltip and accessible name (WINDOWS-UI section 2 rule 3).</summary>
        Friend Sub New(commands As KitCommand(), contextFactory As Func(Of CommandContext),
                       Optional glyphOnly As Boolean = False)
            Orientation = Orientation.Horizontal
            VerticalAlignment = VerticalAlignment.Center
            _commands = If(commands, Array.Empty(Of KitCommand)())
            _contextFactory = contextFactory
            _runner = New CommandRunner(Nothing, KitApp.Host)
            _glyphOnly = glyphOnly

            For i As Integer = 0 To _commands.Length - 1
                Dim cmd As KitCommand = _commands(i)
                If cmd Is Nothing Then Continue For
                Dim gap As Border = Nothing
                If _buttons.Count > 0 Then
                    gap = New Border With {.IsHitTestVisible = False}
                    gap.SetResourceReference(WidthProperty, "Metric.Hair2")
                    Children.Add(gap)
                End If

                Dim btn As Button = CreateButton(cmd)
                _buttons.Add((cmd, btn, gap))
                Children.Add(btn)
            Next

            RefreshEnabled()
        End Sub

        Friend ReadOnly Property Commands As KitCommand()
            Get
                Return _commands
            End Get
        End Property

        Friend Sub RefreshEnabled()
            Dim ctx As CommandContext = NewContext()
            Dim hasPrevious As Boolean = False
            For Each item In _buttons
                Dim cmd As KitCommand = item.Command
                Dim btn As Button = item.Button
                Dim shown As Boolean = ModelWalk.CommandIsVisible(cmd)
                btn.Visibility = If(shown, Visibility.Visible, Visibility.Collapsed)
                If item.Gap IsNot Nothing Then
                    item.Gap.Visibility = If(shown AndAlso hasPrevious, Visibility.Visible, Visibility.Collapsed)
                End If
                If Not shown Then
                    btn.IsEnabled = False
                    Continue For
                End If
                hasPrevious = True
                Dim reason As String = Nothing
                Dim enabled As Boolean = _runner.Evaluate(cmd, ctx, reason)
                btn.IsEnabled = enabled
                ' A refused command says why in its tooltip (the same as KitCommandButton).
                ' A button with no visible caption names itself there otherwise.
                Dim name As String = If(HidesCaption(cmd), ShellRules.PlainCaption(cmd.Caption), Nothing)
                btn.ToolTip = If(String.IsNullOrEmpty(reason), name, reason)
                If cmd.LiveCaption IsNot Nothing Then
                    Dim label As String = cmd.LiveCaption.Invoke()
                    Dim textBlock As AccessText = FindAccessText(btn.Content)
                    If textBlock IsNot Nothing AndAlso label IsNot Nothing Then
                        textBlock.Text = KitText.ToAccessText(label)
                        AutomationProperties.SetName(btn, ShellRules.PlainCaption(label))
                    End If
                End If
            Next
        End Sub

        Friend Function FocusFirstEnabled() As Boolean
            For Each item In _buttons
                If item.Button.IsEnabled AndAlso item.Button.Focusable Then
                    Return item.Button.Focus()
                End If
            Next
            Return False
        End Function

        Private Function HidesCaption(cmd As KitCommand) As Boolean
            Return _glyphOnly AndAlso Not String.IsNullOrEmpty(cmd.Glyph)
        End Function

        Private Function CreateButton(cmd As KitCommand) As Button
            Dim showCaption As Boolean = Not String.IsNullOrEmpty(cmd.Caption) AndAlso Not HidesCaption(cmd)
            Dim contentPanel As New StackPanel With {
                .Orientation = Orientation.Horizontal,
                .VerticalAlignment = VerticalAlignment.Center
            }

            If Not String.IsNullOrEmpty(cmd.Glyph) Then
                Dim glyph As New KitGlyph With {
                    .GlyphId = cmd.Glyph,
                    .VerticalAlignment = VerticalAlignment.Center
                }
                glyph.SetResourceReference(KitGlyph.SideProperty, "Metric.Glyph")
                Probe.ProbeHint.SetAllow(glyph, Probe.ProbeAllow.Decorative)
                contentPanel.Children.Add(glyph)

                If showCaption Then
                    Dim sp As New Border With {.IsHitTestVisible = False}
                    sp.SetResourceReference(WidthProperty, "Metric.RailInset")
                    contentPanel.Children.Add(sp)
                End If
            End If

            If showCaption Then
                Dim access As New AccessText With {
                    .Text = KitText.ToAccessText(cmd.Caption),
                    .VerticalAlignment = VerticalAlignment.Center
                }
                contentPanel.Children.Add(access)
            End If

            If cmd.Submenu IsNot Nothing Then
                If contentPanel.Children.Count > 0 Then
                    Dim dropGap As New Border With {.IsHitTestVisible = False}
                    dropGap.SetResourceReference(WidthProperty, "Metric.GroupGap")
                    contentPanel.Children.Add(dropGap)
                End If
                Dim dropMark As New KitGlyph With {
                    .GlyphId = "nav.dropdown",
                    .VerticalAlignment = VerticalAlignment.Center
                }
                dropMark.SetResourceReference(KitGlyph.SideProperty, "Metric.Glyph")
                Probe.ProbeHint.SetAllow(dropMark, Probe.ProbeAllow.Decorative)
                contentPanel.Children.Add(dropMark)
            End If

            Dim btn As New Button With {
                .Content = contentPanel,
                .VerticalAlignment = VerticalAlignment.Center
            }
            btn.SetResourceReference(StyleProperty, "Shell.CommandButton")
            ToolTipService.SetShowOnDisabled(btn, True)
            AutomationProperties.SetAutomationId(btn, cmd.Id)
            AutomationProperties.SetName(btn, If(ShellRules.PlainCaption(cmd.Caption), cmd.Id))

            AddHandler btn.Click,
                Async Sub(s, e)
                    Dim ctx As CommandContext = NewContext()
                    If cmd.Submenu IsNot Nothing Then
                        e.Handled = True
                        Dim reason As String = Nothing
                        If Not _runner.Evaluate(cmd, ctx, reason) Then
                            RefreshEnabled()
                            Return
                        End If
                        OpenMenu(cmd, btn)
                        Return
                    End If
                    Dim running = _runner.RunAsync(cmd, ctx)
                    RefreshEnabled()
                    Await running
                    RefreshEnabled()
                End Sub

            Return btn
        End Function

        Private Sub OpenMenu(cmd As KitCommand, btn As Button)
            If cmd.Submenu Is Nothing Then Return
            Dim children As KitCommand() = cmd.Submenu.Invoke()
            If children Is Nothing OrElse children.Length = 0 Then Return
            Dim menu As ContextMenu = KitMenus.Build(children, Nothing, AddressOf NewContext, _runner, _runner.Host, leaveOutHidden:=True)
            If menu.Items.Count = 0 Then Return
            menu.PlacementTarget = btn
            menu.Placement = Primitives.PlacementMode.Bottom
            btn.ContextMenu = menu
            menu.IsOpen = True
        End Sub

        Private Function NewContext() As CommandContext
            Return If(_contextFactory IsNot Nothing, _contextFactory.Invoke(), New CommandContext(Nothing, Nothing, Nothing))
        End Function

        Private Shared Function FindAccessText(content As Object) As AccessText
            Dim panel As Panel = TryCast(content, Panel)
            If panel Is Nothing Then Return Nothing
            For Each child As UIElement In panel.Children
                Dim at As AccessText = TryCast(child, AccessText)
                If at IsNot Nothing Then Return at
            Next
            Return Nothing
        End Function

    End Class

End Namespace
