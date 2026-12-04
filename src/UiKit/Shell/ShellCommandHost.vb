Imports System.Windows
Imports System.Windows.Automation
Imports System.Windows.Controls
Imports Fms.UiKit.Glyphs
Imports Fms.UiKit.Host
Imports Fms.UiKit.Model

Namespace Shell

    ''' <summary>Internal flat command button strip used by PageHeader and StatusBand until 04-E KitCommandBar lands.</summary>
    Friend NotInheritable Class ShellCommandHost
        Inherits StackPanel

        Private ReadOnly _commands As KitCommand()
        Private ReadOnly _contextFactory As Func(Of CommandContext)
        Private ReadOnly _buttons As New List(Of Tuple(Of KitCommand, Button))()
        Private ReadOnly _glyphOnly As Boolean

        ''' <summary><paramref name="glyphOnly"/> draws a command that has a glyph without its caption; the
        ''' caption stays as the button's tooltip and accessible name (WINDOWS-UI section 2 rule 3).</summary>
        Friend Sub New(commands As KitCommand(), contextFactory As Func(Of CommandContext),
                       Optional glyphOnly As Boolean = False)
            Orientation = Orientation.Horizontal
            VerticalAlignment = VerticalAlignment.Center
            _commands = If(commands, Array.Empty(Of KitCommand)())
            _contextFactory = contextFactory
            _glyphOnly = glyphOnly

            For i As Integer = 0 To _commands.Length - 1
                Dim cmd As KitCommand = _commands(i)
                If cmd Is Nothing Then Continue For
                If i > 0 Then
                    Dim gap As New Border With {.IsHitTestVisible = False}
                    gap.SetResourceReference(WidthProperty, "Metric.Hair2")
                    Children.Add(gap)
                End If

                Dim btn As Button = CreateButton(cmd)
                _buttons.Add(Tuple.Create(cmd, btn))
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
            Dim ctx As CommandContext = If(_contextFactory IsNot Nothing, _contextFactory.Invoke(), New CommandContext(Nothing, Nothing, Nothing))
            For Each pair As Tuple(Of KitCommand, Button) In _buttons
                Dim cmd As KitCommand = pair.Item1
                Dim btn As Button = pair.Item2
                Dim reason As String = Nothing
                Dim enabled As Boolean = Evaluate(cmd, ctx, reason)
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

        ''' <summary>Whether the command may run now: its Availability must be Ready (the same rule as
        ''' CommandRunner.Evaluate - a header button used to read CanRun alone, so a command that states
        ''' only an Availability stayed pressable while its page said it could not run) and CanRun must agree.
        ''' <paramref name="reason"/> is the Availability's sentence when it refuses.</summary>
        Private Shared Function Evaluate(cmd As KitCommand, ctx As CommandContext, ByRef reason As String) As Boolean
            reason = Nothing
            Try
                Dim available As Availability = If(cmd.Availability Is Nothing, Nothing, cmd.Availability.Invoke())
                If available IsNot Nothing AndAlso available.State <> PartState.Ready Then
                    reason = available.Reason
                    Return False
                End If
                If cmd.CanRun IsNot Nothing AndAlso Not cmd.CanRun.Invoke(ctx) Then
                    If cmd.DisabledReason IsNot Nothing Then reason = cmd.DisabledReason.Invoke(ctx)
                    Return False
                End If
                Return True
            Catch
                Return False
            End Try
        End Function

        Friend Function FocusFirstEnabled() As Boolean
            For Each pair As Tuple(Of KitCommand, Button) In _buttons
                If pair.Item2.IsEnabled AndAlso pair.Item2.Focusable Then
                    Return pair.Item2.Focus()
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

            Dim btn As New Button With {
                .Content = contentPanel,
                .VerticalAlignment = VerticalAlignment.Center
            }
            btn.SetResourceReference(StyleProperty, "Shell.CommandButton")
            ToolTipService.SetShowOnDisabled(btn, True)
            AutomationProperties.SetAutomationId(btn, cmd.Id)
            AutomationProperties.SetName(btn, If(ShellRules.PlainCaption(cmd.Caption), cmd.Id))

            Dim capturedCmd As KitCommand = cmd
            AddHandler btn.Click,
                Async Sub(s, e)
                    If capturedCmd.Run Is Nothing Then Return
                    Dim ctx As CommandContext = If(_contextFactory IsNot Nothing, _contextFactory.Invoke(), New CommandContext(Nothing, Nothing, Nothing))
                    Dim refusal As String = Nothing
                    If Not Evaluate(capturedCmd, ctx, refusal) Then Return
                    Try
                        Await capturedCmd.Run.Invoke(ctx)
                    Catch
                    Finally
                        RefreshEnabled()
                    End Try
                End Sub

            Return btn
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
