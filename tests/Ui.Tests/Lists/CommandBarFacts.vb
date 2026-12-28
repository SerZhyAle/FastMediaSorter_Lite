Imports System.Threading.Tasks
Imports System.Windows
Imports System.Windows.Automation
Imports System.Windows.Controls
Imports System.Windows.Media
Imports Sza.UiKit.Controls
Imports Sza.UiKit.Glyphs
Imports Sza.UiKit.Lists
Imports Sza.UiKit.Model
Imports Sza.UiKit.Shell
Imports Ui.Tests.Fixtures
Imports Xunit

<Trait("Kind", "UiKit")>
<Collection("UiSerial")>
Public NotInheritable Class CommandBarFacts
    <Theory>
    <InlineData(2000, True)>
    <InlineData(200, False)>
    Public Sub OverflowRetainsThePrimaryAndKeepsMenuOrder(width As Double, wide As Boolean)
        Sta.Run(
            Sub()
                Dim host As New ShellFixtureHost()
                Dim catalog As New KitCatalog("test", Array.Empty(Of WindowSpec)(), Array.Empty(Of DialogScene)())
                KitApp.EnsureForTest(host, catalog)
                Dim session As New FixtureSession()
                Dim context As Func(Of CommandContext) = Function() New CommandContext({"a"}, Nothing, session)
                Dim commands = ListFixtures.Operations(ListFixtures.Rows(0), New List(Of String)()).Commands
                Dim bar As New KitCommandBar(commands, context)
                Dim root As New Border With {.Child = bar}
                Dim window As New Window With {.Content = root}
                Try
                    root.Measure(New Size(width, 120))
                    root.Arrange(New Rect(0, 0, width, root.DesiredSize.Height))
                    root.UpdateLayout()

                    Assert.NotNull(bar.Template)
                    Dim surface = Assert.IsType(Of ContentControl)(bar.Template.FindName("PART_Items", bar))
                    Assert.IsAssignableFrom(Of Panel)(surface.Content)
                    Dim buttons = Descendants(Of Button)(bar).Where(Function(button) button.Visibility = Visibility.Visible).ToArray()
                    Dim ids = buttons.Select(Function(button) AutomationProperties.GetAutomationId(button)).ToArray()
                    Dim expected = If(wide, {"create", "edit", "run", "delete", "@more"}, {"create", "@more"})
                    Assert.Equal(expected, ids)

                    Dim menu = buttons.Last().ContextMenu
                    Assert.NotNull(menu)
                    Dim menuIds = menu.Items.OfType(Of MenuItem)().Select(Function(item) AutomationProperties.GetAutomationId(item))
                    Assert.Equal(If(wide, {"export"}, {"edit", "run", "delete", "export"}), menuIds)
                Finally
                    window.Close()
                End Try
            End Sub)
    End Sub

    <Fact>
    Public Sub DangerNoteAnnouncesItselfAndUsesAnAccessibleCommand()
        Sta.Run(
            Sub()
                Dim host As New ShellFixtureHost()
                KitApp.EnsureForTest(host, New KitCatalog("test", Array.Empty(Of WindowSpec)(), Array.Empty(Of DialogScene)()))
                Dim note As New NoteLine(host)
                Assert.Equal(Visibility.Collapsed, note.Visibility)

                Dim session As New FixtureSession()
                note.Tone = Tone.Danger
                note.Text = "The list could not be loaded."
                note.CommandContext = Function() New CommandContext(Nothing, Nothing, session)
                note.Command = New KitCommand("retry", "Retry", Function(context) Task.CompletedTask)
                note.Measure(New Size(600, 120))
                note.Arrange(New Rect(0, 0, 600, note.DesiredSize.Height))
                note.UpdateLayout()

                Assert.Equal(AutomationLiveSetting.Assertive, AutomationProperties.GetLiveSetting(note))
                Assert.Equal("status.error", Assert.Single(Descendants(Of KitGlyph)(note)).GlyphId)
                Assert.True(Assert.Single(Descendants(Of KitCommandButton)(note)).ActualHeight >= host.Metrics().TargetMin)
            End Sub)
    End Sub

    <Fact>
    Public Sub Checked_Swatch_And_Visible_Commands_Refresh_In_CommandBar()
        Sta.Run(
            Sub()
                Dim host As New ShellFixtureHost()
                KitApp.EnsureForTest(host, New KitCatalog("test", Array.Empty(Of WindowSpec)(), Array.Empty(Of DialogScene)()))
                Dim session As New FixtureSession()
                Dim selected As Boolean = True
                Dim showCrop As Boolean = False
                Dim activeColor As Color = Colors.Red
                Dim commands As KitCommand() = {
                    New KitCommand("tool.brush", "Brush", Function(c) Task.CompletedTask) With {
                        .Glyph = "tool.brush",
                        .Checked = Function() selected
                    },
                    New KitCommand("color.pick", "Color", Function(c) Task.CompletedTask) With {
                        .Swatch = Function() activeColor,
                        .Hint = "Pick color"
                    },
                    New KitCommand("color.swatch.1", "Red", Function(c) Task.CompletedTask) With {
                        .Swatch = Function() Colors.Red,
                        .HideCaption = True
                    },
                    New KitCommand("cmd.apply", "Apply", Function(c) Task.CompletedTask) With {
                        .Rank = CommandRank.Primary,
                        .Visible = Function() showCrop
                    }
                }
                Dim bar As New KitCommandBar(commands, Function() New CommandContext(Nothing, Nothing, session)) With {.Wraps = True}
                Dim window As New Window With {.Content = bar}
                Try
                    bar.Measure(New Size(600, 120))
                    bar.Arrange(New Rect(0, 0, 600, bar.DesiredSize.Height))
                    bar.UpdateLayout()

                    Dim visibleButtons = Descendants(Of KitCommandButton)(bar).ToArray()
                    Assert.Equal({"tool.brush", "color.pick", "color.swatch.1"},
                                 visibleButtons.Select(Function(b) AutomationProperties.GetAutomationId(b)).ToArray())

                    Dim brushBtn = visibleButtons(0)
                    Assert.True(brushBtn.IsChecked)
                    Assert.Same(brushBtn.TryFindResource("Theme.SurfaceSelected"), brushBtn.Background)
                    Assert.Same(brushBtn.TryFindResource("Theme.AccentRing"), brushBtn.BorderBrush)

                    Dim swatchBtn = visibleButtons(2)
                    Assert.Empty(Descendants(Of AccessText)(swatchBtn))
                    Assert.Equal("Red", AutomationProperties.GetName(swatchBtn))
                    Assert.Equal("Red", CStr(swatchBtn.ToolTip))

                    Dim pickChip = Assert.Single(Descendants(Of Border)(visibleButtons(1)).
                        Where(Function(b) b.Width = host.Metrics().Glyph AndAlso b.Height = host.Metrics().Glyph))
                    Assert.Equal(Colors.Red, Assert.IsType(Of SolidColorBrush)(pickChip.Background).Color)

                    selected = False
                    showCrop = True
                    activeColor = Colors.Blue
                    bar.Refresh()
                    bar.Measure(New Size(600, 120))
                    bar.Arrange(New Rect(0, 0, 600, bar.DesiredSize.Height))
                    bar.UpdateLayout()

                    visibleButtons = Descendants(Of KitCommandButton)(bar).ToArray()
                    Assert.Equal({"cmd.apply", "tool.brush", "color.pick", "color.swatch.1"},
                                 visibleButtons.Select(Function(b) AutomationProperties.GetAutomationId(b)).ToArray())
                    Assert.False(visibleButtons(1).IsChecked)
                    Assert.NotSame(visibleButtons(1).TryFindResource("Theme.SurfaceSelected"), visibleButtons(1).Background)

                    pickChip = Assert.Single(Descendants(Of Border)(visibleButtons(2)).
                        Where(Function(b) b.Width = host.Metrics().Glyph AndAlso b.Height = host.Metrics().Glyph))
                    Assert.Equal(Colors.Blue, Assert.IsType(Of SolidColorBrush)(pickChip.Background).Color)
                Finally
                    window.Close()
                End Try
            End Sub)
    End Sub

    <Fact>
    Public Sub AnswerRow_Preserves_Order_Hosts_Leading_And_Refreshes_State()
        Sta.Run(
            Sub()
                Dim host As New ShellFixtureHost()
                KitApp.EnsureForTest(host, New KitCatalog("test", Array.Empty(Of WindowSpec)(), Array.Empty(Of DialogScene)()))
                Dim session As New FixtureSession()
                Dim canSave As Boolean = False
                Dim commands As KitCommand() = {
                    New KitCommand("cmd.undo", "Undo", Function(c) Task.CompletedTask) With {.Hint = "Undo (Ctrl+Z)"},
                    New KitCommand("cmd.save", "Save", Function(c) Task.CompletedTask) With {
                        .Rank = CommandRank.Primary,
                        .CanRun = Function(c) canSave,
                        .DisabledReason = Function(c) "No changes",
                        .Hint = "Save (Ctrl+S)"
                    },
                    New KitCommand("cmd.close", "Close", Function(c) Task.CompletedTask)
                }
                Dim leading As New TextBlock With {.Text = "Leading"}
                Dim row As New KitAnswerRow(commands, Function() New CommandContext(Nothing, Nothing, session), leading)
                Dim window As New Window With {.Content = row}
                Try
                    row.Measure(New Size(700, 120))
                    row.Arrange(New Rect(0, 0, 700, row.DesiredSize.Height))
                    row.UpdateLayout()

                    Dim buttons = Descendants(Of KitCommandButton)(row).ToArray()
                    Assert.Equal({"cmd.undo", "cmd.save", "cmd.close"},
                                 buttons.Select(Function(b) AutomationProperties.GetAutomationId(b)).ToArray())
                    Assert.All(buttons, Sub(b) Assert.Equal(host.Metrics().AnswerMinWidth, b.MinWidth))
                    Assert.Contains(leading, Descendants(Of TextBlock)(row))
                    Assert.False(buttons(1).IsEnabled)
                    Assert.Equal("No changes", CStr(buttons(1).ToolTip))

                    canSave = True
                    row.Refresh()
                    Assert.True(buttons(1).IsEnabled)
                    Assert.Equal("Save (Ctrl+S)", CStr(buttons(1).ToolTip))
                Finally
                    window.Close()
                End Try
            End Sub)
    End Sub

    <Fact>
    Public Sub KitBarSurface_Binds_SurfaceRaised_Border_And_Edge_Hairline()
        Sta.Run(
            Sub()
                Dim host As New ShellFixtureHost()
                KitApp.EnsureForTest(host, New KitCatalog("test", Array.Empty(Of WindowSpec)(), Array.Empty(Of DialogScene)()))
                Dim topBar As New KitBarSurface(False)
                Dim bottomBar As New KitBarSurface(True)
                Dim root As New StackPanel()
                root.Children.Add(topBar)
                root.Children.Add(bottomBar)
                Dim window As New Window With {.Content = root}
                Try
                    Assert.Same(topBar.TryFindResource("Theme.SurfaceRaised"), topBar.Background)
                    Assert.Same(topBar.TryFindResource("Theme.Border"), topBar.BorderBrush)
                    Assert.Equal(topBar.TryFindResource("Metric.BorderThickness.Bottom"), topBar.BorderThickness)
                    Assert.Same(bottomBar.TryFindResource("Theme.SurfaceRaised"), bottomBar.Background)
                    Assert.Same(bottomBar.TryFindResource("Theme.Border"), bottomBar.BorderBrush)
                    Assert.Equal(bottomBar.TryFindResource("Metric.BorderThickness.Top"), bottomBar.BorderThickness)
                Finally
                    window.Close()
                End Try
            End Sub)
    End Sub

    <Theory>
    <InlineData(False)>
    <InlineData(True)>
    Public Sub KitMenus_Aligns_Mixed_Glyph_And_Glyphless_Items_In_Ltr_And_Rtl(rtl As Boolean)
        Sta.Run(
            Sub()
                Dim host As New ShellFixtureHost() With {.IsRightToLeft = rtl}
                KitApp.EnsureForTest(host, New KitCatalog("test", Array.Empty(Of WindowSpec)(), Array.Empty(Of DialogScene)()))
                Dim session As New FixtureSession()
                Dim runner As New CommandRunner(session, host)
                Dim context As Func(Of CommandContext) = Function() New CommandContext(Nothing, Nothing, session)

                Dim mixedCommands As KitCommand() = {
                    New KitCommand("with-glyph", "Export", Function(c) Task.CompletedTask) With {.Glyph = "action.share"},
                    New KitCommand("no-glyph", "Columns", Function(c) Task.CompletedTask),
                    New KitCommand("checked-only", "Active", Function(c) Task.CompletedTask) With {.Checked = Function() True},
                    New KitCommand("sub-no-glyph", "More", Function(c) Task.CompletedTask) With {
                        .Submenu = Function() {New KitCommand("child", "Child", Function(c) Task.CompletedTask)}
                    },
                    New KitCommand("danger-glyph", "Delete", Function(c) Task.CompletedTask) With {
                        .Rank = CommandRank.Destructive,
                        .Glyph = "action.delete"
                    }
                }
                Dim plainCommands As KitCommand() = {
                    New KitCommand("plain-a", "Alpha", Function(c) Task.CompletedTask),
                    New KitCommand("plain-b", "Beta", Function(c) Task.CompletedTask)
                }

                Dim anchor As New Border()
                Dim window = ListTestHost.ShowElement(anchor, 320, 120)
                Try
                    Dim mixedMenu = KitMenus.Build(mixedCommands, Nothing, context, runner, host)
                    mixedMenu.PlacementTarget = anchor
                    mixedMenu.Placement = Primitives.PlacementMode.Bottom
                    mixedMenu.IsOpen = True
                    Dim mixedStarts As Double()
                    Try
                        ListTestHost.Pump(window.Dispatcher)
                        mixedMenu.UpdateLayout()
                        mixedStarts = mixedMenu.Items.OfType(Of MenuItem)().
                            Select(Function(mi) Descendants(Of AccessText)(mi).First().TransformToAncestor(mixedMenu).Transform(New Point(0, 0)).X).
                            ToArray()
                    Finally
                        mixedMenu.IsOpen = False
                    End Try

                    Assert.Equal(5, mixedStarts.Length)
                    Dim expectedMixed As Double = mixedStarts(0)
                    Assert.True(expectedMixed > host.Metrics().Glyph, $"expected glyph gutter > {host.Metrics().Glyph}, got {expectedMixed}")
                    For Each x As Double In mixedStarts
                        Assert.True(Math.Abs(x - expectedMixed) <= 0.5, $"mixed menu item caption {x} misaligned with {expectedMixed} (rtl={rtl})")
                    Next

                    Dim plainMenu = KitMenus.Build(plainCommands, Nothing, context, runner, host)
                    plainMenu.PlacementTarget = anchor
                    plainMenu.Placement = Primitives.PlacementMode.Bottom
                    plainMenu.IsOpen = True
                    Dim plainStarts As Double()
                    Try
                        ListTestHost.Pump(window.Dispatcher)
                        plainMenu.UpdateLayout()
                        Dim plainItems = plainMenu.Items.OfType(Of MenuItem)().ToArray()
                        For Each mi In plainItems
                            Dim slot = Assert.IsAssignableFrom(Of FrameworkElement)(mi.Template.FindName("PART_IconSlot", mi))
                            Assert.Equal(Visibility.Collapsed, slot.Visibility)
                        Next
                        plainStarts = plainItems.
                            Select(Function(mi) Descendants(Of AccessText)(mi).First().TransformToAncestor(plainMenu).Transform(New Point(0, 0)).X).
                            ToArray()
                    Finally
                        plainMenu.IsOpen = False
                    End Try

                    Assert.True(plainStarts(0) < expectedMixed - host.Metrics().Glyph * 0.5,
                                $"glyphless menu should collapse icon gutter: plain={plainStarts(0)} vs mixed={expectedMixed}")
                    Assert.True(Math.Abs(plainStarts(0) - plainStarts(1)) <= 0.5)
                Finally
                    window.Close()
                End Try
            End Sub)
    End Sub

    <Theory>
    <InlineData(False)>
    <InlineData(True)>
    Public Sub KitMenus_Separates_Caption_From_Shortcut_And_Chevron_In_Ltr_And_Rtl(rtl As Boolean)
        Sta.Run(
            Sub()
                Dim host As New ShellFixtureHost() With {.IsRightToLeft = rtl}
                KitApp.EnsureForTest(host, New KitCatalog("test", Array.Empty(Of WindowSpec)(), Array.Empty(Of DialogScene)()))
                Dim session As New FixtureSession()
                Dim runner As New CommandRunner(session, host)
                Dim context As Func(Of CommandContext) = Function() New CommandContext(Nothing, Nothing, session)
                Dim expectedGap As Double = host.Metrics().Gutter

                Dim commands As KitCommand() = {
                    New KitCommand("capture", "..region capture", Function(c) Task.CompletedTask) With {.Shortcut = "Ctrl+F12"},
                    New KitCommand("more", "More", Function(c) Task.CompletedTask) With {
                        .Submenu = Function() {New KitCommand("child", "Child", Function(c) Task.CompletedTask)}
                    },
                    New KitCommand("described", "Details", Function(c) Task.CompletedTask) With {
                        .Description = "Second line description",
                        .Shortcut = "Alt+D"
                    },
                    New KitCommand("plain", "Plain", Function(c) Task.CompletedTask)
                }

                Dim anchor As New Border()
                Dim window = ListTestHost.ShowElement(anchor, 360, 120)
                Try
                    Dim menu = KitMenus.Build(commands, Nothing, context, runner, host)
                    menu.PlacementTarget = anchor
                    menu.Placement = Primitives.PlacementMode.Bottom
                    menu.IsOpen = True
                    Try
                        ListTestHost.Pump(window.Dispatcher)
                        menu.UpdateLayout()
                        Dim items = menu.Items.OfType(Of MenuItem)().ToArray()
                        Assert.Equal(4, items.Length)

                        Dim expectedMenuFlow As FlowDirection = If(rtl, FlowDirection.RightToLeft, FlowDirection.LeftToRight)
                        Assert.Equal(expectedMenuFlow, menu.FlowDirection)

                        ' 0: shortcut item, 1: submenu chevron item, 2: description + shortcut item
                        For Each idx As Integer In {0, 1, 2}
                            Dim header = Assert.IsType(Of DockPanel)(items(idx).Header)
                            Assert.Equal(expectedMenuFlow, header.FlowDirection)
                            Dim shortcut = Assert.IsType(Of TextBlock)(header.Children(0))
                            Dim spacer = Assert.IsType(Of Border)(header.Children(1))
                            Dim content = Assert.IsAssignableFrom(Of FrameworkElement)(header.Children(2))

                            Assert.Equal(Dock.Right, DockPanel.GetDock(shortcut))
                            Assert.Equal(Dock.Right, DockPanel.GetDock(spacer))
                            Assert.Equal(expectedMenuFlow, spacer.FlowDirection)
                            Assert.Equal(If(idx = 1, expectedMenuFlow, FlowDirection.LeftToRight), shortcut.FlowDirection)

                            Dim contentRect = content.TransformToAncestor(header).TransformBounds(New Rect(0, 0, content.ActualWidth, content.ActualHeight))
                            Dim gapRect = spacer.TransformToAncestor(header).TransformBounds(New Rect(0, 0, spacer.ActualWidth, spacer.ActualHeight))
                            Dim shortcutRect = shortcut.TransformToAncestor(header).TransformBounds(New Rect(0, 0, shortcut.ActualWidth, shortcut.ActualHeight))

                            Assert.True(spacer.ActualWidth >= expectedGap - 0.5,
                                        $"item {idx}: spacer width {spacer.ActualWidth} < expected {expectedGap} (rtl={rtl})")
                            Assert.True(contentRect.Right <= gapRect.Left + 0.5,
                                        $"item {idx}: content right {contentRect.Right} crosses gap left {gapRect.Left} (rtl={rtl})")
                            Assert.True(gapRect.Right <= shortcutRect.Left + 0.5,
                                        $"item {idx}: gap right {gapRect.Right} crosses shortcut left {shortcutRect.Left} (rtl={rtl})")
                            Assert.True(shortcutRect.Left - contentRect.Right >= expectedGap - 0.5,
                                        $"item {idx}: gap {shortcutRect.Left - contentRect.Right} < expected {expectedGap} (rtl={rtl})")
                        Next

                        ' 3: plain item without shortcut or submenu gets no trailing spacer
                        Dim plainHeader = Assert.IsType(Of DockPanel)(items(3).Header)
                        Assert.Empty(plainHeader.Children.OfType(Of Border)())
                    Finally
                        menu.IsOpen = False
                    End Try
                Finally
                    window.Close()
                End Try
            End Sub)
    End Sub

    <Fact>
    Public Sub KitCommandButton_omits_internal_activity_progress_bar_from_uia_children()
        Sta.Run(
            Sub()
                Dim host As New ShellFixtureHost()
                KitApp.EnsureForTest(host, New KitCatalog("test", Array.Empty(Of WindowSpec)(), Array.Empty(Of DialogScene)()))
                Dim session As New FixtureSession()
                Dim runner As New CommandRunner(session, host)
                Dim cmd As New KitCommand("managerSchedNew", "New..", Function(c) Task.CompletedTask) With {.Glyph = "action.add"}
                Dim btn As New KitCommandButton(cmd, Function() New CommandContext(Nothing, Nothing, session), runner, CommandLook.Framed)
                Dim window As New Window With {.Content = btn}
                Try
                    btn.Measure(New Size(200, 40))
                    btn.Arrange(New Rect(0, 0, 200, 40))
                    btn.UpdateLayout()

                    Dim bars = Descendants(Of ProgressBar)(btn).ToArray()
                    Assert.Single(bars)
                    Assert.Equal(Visibility.Collapsed, bars(0).Visibility)
                    Assert.Null(System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(bars(0)))

                    Dim btnPeer = System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(btn)
                    Assert.NotNull(btnPeer)
                    Dim children = If(btnPeer.GetChildren(), New List(Of System.Windows.Automation.Peers.AutomationPeer)())
                    Assert.DoesNotContain(children, Function(p) p.GetAutomationControlType() = System.Windows.Automation.Peers.AutomationControlType.ProgressBar)
                Finally
                    window.Close()
                End Try
            End Sub)
    End Sub

    <Theory>
    <InlineData(False)>
    <InlineData(True)>
    Public Sub KitCommandButton_submenu_shows_dropdown_mark_for_caption_glyph_and_hidden_caption(rtl As Boolean)
        Sta.Run(
            Sub()
                Dim host As New ShellFixtureHost() With {.IsRightToLeft = rtl}
                KitApp.EnsureForTest(host, New KitCatalog("test", Array.Empty(Of WindowSpec)(), Array.Empty(Of DialogScene)()))
                Dim session As New FixtureSession()
                Dim runner As New CommandRunner(session, host)
                Dim context As Func(Of CommandContext) = Function() New CommandContext(Nothing, Nothing, session)
                Dim metrics = host.Metrics()
                Dim flow As FlowDirection = If(rtl, FlowDirection.RightToLeft, FlowDirection.LeftToRight)
                Dim makeSubmenu As Func(Of KitCommand()) = Function() {New KitCommand("child", "Child", Function(c) Task.CompletedTask)}

                Dim enabledFlag As Boolean = True
                Dim captionCmd As New KitCommand("sub-caption", "Actions", Nothing) With {
                    .Submenu = makeSubmenu,
                    .CanRun = Function(c) enabledFlag
                }
                Dim glyphCaptionCmd As New KitCommand("sub-both", "Add", Nothing) With {
                    .Glyph = "action.add",
                    .Submenu = makeSubmenu
                }
                Dim glyphOnlyCmd As New KitCommand("sub-glyph", "Add", Nothing) With {
                    .Glyph = "action.add",
                    .HideCaption = True,
                    .Submenu = makeSubmenu
                }
                Dim bareHiddenCmd As New KitCommand("sub-bare", "More", Nothing) With {
                    .HideCaption = True,
                    .Submenu = makeSubmenu
                }
                Dim plainCmd As New KitCommand("plain", "Plain", Function(c) Task.CompletedTask) With {
                    .Glyph = "action.add"
                }

                Dim captionBtn As New KitCommandButton(captionCmd, context, runner, CommandLook.Framed)
                Dim glyphCaptionBtn As New KitCommandButton(glyphCaptionCmd, context, runner, CommandLook.Framed)
                Dim glyphOnlyBtn As New KitCommandButton(glyphOnlyCmd, context, runner, CommandLook.Flat)
                Dim bareHiddenBtn As New KitCommandButton(bareHiddenCmd, context, runner, CommandLook.Flat)
                Dim plainBtn As New KitCommandButton(plainCmd, context, runner, CommandLook.Flat)

                Dim hostPanel As New StackPanel With {.Orientation = Orientation.Horizontal, .FlowDirection = flow}
                For Each btn In {captionBtn, glyphCaptionBtn, glyphOnlyBtn, bareHiddenBtn, plainBtn}
                    hostPanel.Children.Add(btn)
                Next

                Dim window = ListTestHost.ShowElement(hostPanel, 640, 80)
                Try
                    ListTestHost.Pump(window.Dispatcher)
                    hostPanel.UpdateLayout()

                    ' Caption-only submenu button: spacer + decorative nav.dropdown inheriting foreground ink.
                    Dim captionPanel = Assert.IsType(Of StackPanel)(captionBtn.Content)
                    Assert.Equal(4, captionPanel.Children.Count)
                    Assert.Equal(Visibility.Collapsed, captionPanel.Children(0).Visibility)
                    Dim captionLabel = Assert.IsType(Of AccessText)(captionPanel.Children(1))
                    Dim captionGap = Assert.IsType(Of Border)(captionPanel.Children(2))
                    Dim captionDrop = Assert.IsType(Of KitGlyph)(captionPanel.Children(3))
                    Assert.Equal(Visibility.Visible, captionGap.Visibility)
                    Assert.True(Math.Abs(captionGap.ActualWidth - metrics.GroupGap) <= 0.5,
                                $"expected spacer width {metrics.GroupGap}, got {captionGap.ActualWidth}")
                    Assert.Equal("nav.dropdown", captionDrop.GlyphId)
                    Assert.True(Math.Abs(captionDrop.Side - metrics.Glyph) <= 0.5,
                                $"expected dropdown side {metrics.Glyph}, got {captionDrop.Side}")
                    Assert.Null(captionDrop.Ink)
                    Assert.Equal(Sza.UiKit.Probe.ProbeAllow.Decorative, Sza.UiKit.Probe.ProbeHint.GetAllow(captionDrop))
                    Assert.Same(captionBtn.TryFindResource("Theme.TextPrimary"),
                                System.Windows.Documents.TextElement.GetForeground(captionDrop))

                    Dim labelRect = captionLabel.TransformToAncestor(captionBtn).TransformBounds(
                        New Rect(0, 0, captionLabel.ActualWidth, captionLabel.ActualHeight))
                    Dim dropRect = captionDrop.TransformToAncestor(captionBtn).TransformBounds(
                        New Rect(0, 0, captionDrop.ActualWidth, captionDrop.ActualHeight))
                    If rtl Then
                        Assert.True(dropRect.Right <= labelRect.Left + 0.5, $"RTL dropdown {dropRect} should sit left of label {labelRect}")
                    Else
                        Assert.True(labelRect.Right <= dropRect.Left + 0.5, $"LTR dropdown {dropRect} should sit right of label {labelRect}")
                    End If

                    ' Disabled state flows through Foreground to the unset-Ink dropdown mark.
                    enabledFlag = False
                    captionBtn.Refresh()
                    hostPanel.UpdateLayout()
                    Assert.False(captionBtn.IsEnabled)
                    Assert.Same(captionBtn.TryFindResource("Theme.TextDisabled"),
                                System.Windows.Documents.TextElement.GetForeground(captionDrop))

                    ' Glyph + caption submenu button: badge + label + spacer + dropdown mark.
                    Dim bothPanel = Assert.IsType(Of StackPanel)(glyphCaptionBtn.Content)
                    Assert.Equal(4, bothPanel.Children.Count)
                    Assert.Equal(Visibility.Visible, bothPanel.Children(0).Visibility)
                    Assert.Equal(Visibility.Visible, bothPanel.Children(2).Visibility)
                    Assert.Equal("nav.dropdown", Assert.IsType(Of KitGlyph)(bothPanel.Children(3)).GlyphId)

                    ' HideCaption + glyph submenu button: must not lock to single-glyph Width or clip.
                    Assert.True(Double.IsNaN(glyphOnlyBtn.Width))
                    Assert.True(glyphOnlyBtn.Padding.Left > 0)
                    Dim glyphPanel = Assert.IsType(Of StackPanel)(glyphOnlyBtn.Content)
                    Assert.Equal(3, glyphPanel.Children.Count)
                    Assert.Equal(Visibility.Visible, glyphPanel.Children(0).Visibility)
                    Assert.Equal(Visibility.Visible, glyphPanel.Children(1).Visibility)
                    Assert.Equal("nav.dropdown", Assert.IsType(Of KitGlyph)(glyphPanel.Children(2)).GlyphId)
                    Assert.True(glyphOnlyBtn.ActualWidth >= (metrics.Glyph * 2.0) + metrics.GroupGap - 0.5,
                                $"HideCaption submenu width {glyphOnlyBtn.ActualWidth} clips glyph + spacer + dropdown")

                    ' HideCaption without icon/swatch: spacer collapses so only nav.dropdown remains visible.
                    Assert.True(Double.IsNaN(bareHiddenBtn.Width))
                    Dim barePanel = Assert.IsType(Of StackPanel)(bareHiddenBtn.Content)
                    Assert.Equal(3, barePanel.Children.Count)
                    Assert.Equal(Visibility.Collapsed, barePanel.Children(0).Visibility)
                    Assert.Equal(Visibility.Collapsed, barePanel.Children(1).Visibility)
                    Assert.Equal("nav.dropdown", Assert.IsType(Of KitGlyph)(barePanel.Children(2)).GlyphId)

                    ' Non-submenu button keeps no nav.dropdown mark.
                    Assert.DoesNotContain(Descendants(Of KitGlyph)(plainBtn), Function(g) g.GlyphId = "nav.dropdown")
                Finally
                    window.Close()
                End Try
            End Sub)
    End Sub

    Private Shared Iterator Function Descendants(Of T As DependencyObject)(root As DependencyObject) As IEnumerable(Of T)
        For index As Integer = 0 To VisualTreeHelper.GetChildrenCount(root) - 1
            Dim child = VisualTreeHelper.GetChild(root, index)
            Dim match = TryCast(child, T)
            If match IsNot Nothing Then Yield match
            For Each nested As T In Descendants(Of T)(child)
                Yield nested
            Next
        Next
    End Function
End Class
