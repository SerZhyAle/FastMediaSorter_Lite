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
