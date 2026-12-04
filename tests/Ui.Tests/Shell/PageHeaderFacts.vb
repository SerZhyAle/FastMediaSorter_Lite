Option Strict On

Imports System.Linq
Imports System.Threading.Tasks
Imports System.Windows
Imports System.Windows.Automation
Imports System.Windows.Automation.Peers
Imports System.Windows.Controls
Imports System.Windows.Input
Imports System.Windows.Media
Imports Sza.UiKit.Glyphs
Imports Sza.UiKit.Model
Imports Sza.UiKit.Probe
Imports Sza.UiKit.Rows
Imports Sza.UiKit.Shell
Imports Ui.Tests.Fixtures
Imports Ui.Tests.ShellTests
Imports Xunit

<Trait("Kind", "UiKit")>
<Collection("UiSerial")>
Public NotInheritable Class PageHeaderFacts

    Private Shared Function CreateHeader(host As ShellFixtureHost, page As PageNode, content As PageContent, body As StubPageBody,
                                         Optional width As Double = 900.0,
                                         Optional flow As FlowDirection = FlowDirection.LeftToRight,
                                         Optional ByRef ltrHost As Border = Nothing) As PageHeader
        Dim spec As New WindowSpec("hdr-win", Function() "Win", Function() NavTree.Single(page)) With {.HelpSurface = "settings"}
        KitApp.EnsureForTest(host, New KitCatalog("test", New WindowSpec() {spec}, Array.Empty(Of DialogScene)()))
        Dim header As New PageHeader With {.FlowDirection = flow}
        ltrHost = New Border With {.FlowDirection = FlowDirection.LeftToRight, .Child = header}
        Dim hostWin As New Window With {.Content = ltrHost, .FlowDirection = FlowDirection.LeftToRight}
        header.SetPage(page, content, body, Nothing, host, spec)
        ltrHost.Measure(New Size(width, 200.0))
        ltrHost.Arrange(New Rect(0.0, 0.0, width, Math.Max(32.0, ltrHost.DesiredSize.Height)))
        ltrHost.UpdateLayout()
        Return header
    End Function

    <Fact>
    Public Sub Ink_IsIdentity_Accent_OrText()
        Sta.Run(
            Sub()
                Dim host As New ShellFixtureHost()
                Dim body As New StubPageBody()
                Dim pNamed As New PageNode("p1", "Title", "content.folder") With {.IdentityInk = "sample"}
                Dim h1 = CreateHeader(host, pNamed, New SettingsPage(), body)
                Assert.Equal(Color.FromRgb(&HC2, &H41, &HC), DirectCast(h1.GlyphInk, SolidColorBrush).Color)

                Dim pNone As New PageNode("p2", "Title", "content.folder")
                Dim h2 = CreateHeader(host, pNone, New SettingsPage(), body)
                Assert.Equal(host.Palette().ColorOf("AccentRing"), DirectCast(h2.GlyphInk, SolidColorBrush).Color)

                Dim pUnknown As New PageNode("p3", "Title", "content.folder") With {.IdentityInk = "unknown-ink"}
                Dim h3 = CreateHeader(host, pUnknown, New SettingsPage(), body)
                Assert.Equal(host.Palette().ColorOf("AccentRing"), DirectCast(h3.GlyphInk, SolidColorBrush).Color)

                Dim darkNavyBase = HostTypeFacts.DarkBaseColors()
                darkNavyBase("Accent") = Color.FromRgb(19, 54, 98)
                Dim darkNavyPal As New Sza.UiKit.Host.KitPalette(True, False, darkNavyBase)
                host.SetPalette(darkNavyPal)
                Dim hNavy = CreateHeader(host, pNone, New SettingsPage(), body)
                Assert.True(Sza.UiKit.Host.KitPalette.Contrast(DirectCast(hNavy.GlyphInk, SolidColorBrush).Color,
                                                               darkNavyPal.ColorOf("SurfaceWindow")) >= 3.0)

                host.IsHighContrast = True
                Dim h4 = CreateHeader(host, pNamed, New SettingsPage(), body)
                Assert.Equal(host.Palette().ColorOf("TextPrimary"), DirectCast(h4.GlyphInk, SolidColorBrush).Color)
            End Sub)
    End Sub

    <Fact>
    Public Sub Pair_Behavior_Order_Disable_CollapseAll_And_StateChanged()
        Sta.Run(
            Sub()
                Dim host As New ShellFixtureHost()
                Dim body As New StubPageBody With {.HasCollapsibleGroups = False}
                Dim page As New PageNode("p", "Title", "app.info")
                Dim spec As New WindowSpec("w", Function() "W", Function() NavTree.Single(page))
                KitApp.EnsureForTest(host, New KitCatalog("test", New WindowSpec() {spec}, Array.Empty(Of DialogScene)()))
                PageHost.RegisterBody(GetType(SettingsPage), Function(p, c, s, h) body)
                page.Content = Function() New SettingsPage()

                Dim win As New KitWindow(spec, host)
                win.Navigate("p")
                Assert.Null(win.HeaderControl.PairBar)

                body.HasCollapsibleGroups = True
                body.AllExpanded = True
                body.AllCollapsed = False
                body.RaiseStateChanged()

                Assert.NotNull(win.HeaderControl.PairBar)
                Dim pairHost As ShellCommandHost = DirectCast(win.HeaderControl.PairBar, ShellCommandHost)
                Assert.Equal({"@expand-all", "@collapse-all"}, pairHost.Commands.Select(Function(c) c.Id).ToArray())
                Assert.False(pairHost.Commands(0).CanRun.Invoke(New CommandContext(Nothing, Nothing, Nothing)))
                Assert.True(pairHost.Commands(1).CanRun.Invoke(New CommandContext(Nothing, Nothing, Nothing)))

                ' Glyph-only buttons: no visible caption, the caption names the button in tooltip and UIA.
                Dim pairButtons As Button() = pairHost.Children.OfType(Of Button)().ToArray()
                Assert.Equal(2, pairButtons.Length)
                For Each btn As Button In pairButtons
                    Dim content As Panel = DirectCast(btn.Content, Panel)
                    Assert.Single(content.Children)
                    Assert.IsType(Of KitGlyph)(content.Children(0))
                Next
                Assert.Equal({"ExpandAll", "CollapseAll"},
                             pairButtons.Select(Function(b) DirectCast(b.ToolTip, String)).ToArray())
                Assert.Equal({"ExpandAll", "CollapseAll"},
                             pairButtons.Select(Function(b) AutomationProperties.GetName(b)).ToArray())

                win.HeaderControl.CollapseAll()
                Assert.Equal(1, body.SetAllGroupsCalls)
                Assert.Equal(False, body.LastSetAllExpanded)
            End Sub)
    End Sub

    <Fact>
    Public Sub Command_Availability_Disables_The_Header_Button_And_Says_Why()
        Sta.Run(
            Sub()
                Dim host As New ShellFixtureHost()
                Dim body As New StubPageBody()
                Dim page As New PageNode("p", "Title", "app.info")
                Dim reason As String = "A service is registered, it runs the server."
                Dim content As New SettingsPage With {
                    .Commands = New KitCommand() {
                        New KitCommand("refused", "Refused", Function(c) Task.CompletedTask) With {
                            .Availability = Function() Availability.Restricted(reason)},
                        New KitCommand("ready", "Ready", Function(c) Task.CompletedTask) With {
                            .Availability = Function() Availability.Ready}}}
                Dim header = CreateHeader(host, page, content, body)
                Dim bar As ShellCommandHost = DirectCast(header.CommandBar, ShellCommandHost)
                Dim buttons As Button() = bar.Children.OfType(Of Button)().ToArray()
                Assert.Equal(2, buttons.Length)
                Assert.False(buttons(0).IsEnabled)
                Assert.Equal(reason, DirectCast(buttons(0).ToolTip, String))
                Assert.True(buttons(1).IsEnabled)
                Assert.Null(buttons(1).ToolTip)
            End Sub)
    End Sub

    <Fact>
    Public Sub Header_Button_Runs_Only_After_Confirmation()
        Sta.Run(
            Sub()
                Dim session As New FixtureSession()
                Dim question As New QuestionDialog("reset", "Reset", "Restore defaults?") With {
                    .Answers = {New DialogAnswer("confirm", "Restore", AnswerRole.Destructive),
                                New DialogAnswer("cancel", "Cancel", AnswerRole.Cancel)}}
                Dim runs As Integer = 0
                Dim command As New KitCommand("reset", "Reset",
                    Function(ctx)
                        runs += 1
                        Return Task.CompletedTask
                    End Function) With {.Confirm = Function(ctx) question}
                Dim bar As New ShellCommandHost({command}, Function() New CommandContext(Nothing, Nothing, session))
                Dim button = Assert.Single(bar.Children.OfType(Of Button)())

                session.QueueOutcome("cancel")
                button.RaiseEvent(New RoutedEventArgs(Button.ClickEvent))
                Assert.Same(question, Assert.Single(session.Dialogs))
                Assert.Equal(0, runs)

                session.QueueOutcome("confirm")
                button.RaiseEvent(New RoutedEventArgs(Button.ClickEvent))
                Assert.Equal(2, session.Dialogs.Count)
                Assert.Equal(1, runs)
            End Sub)
    End Sub

    <Fact>
    Public Sub Purpose_MovesBelow_WhenNarrow_And_HelpHidden_And_OrderOfEndGroup()
        Sta.Run(
            Sub()
                Dim host As New ShellFixtureHost() With {.HelpExistsAnswer = False}
                Dim body As New StubPageBody With {.HasCollapsibleGroups = True, .AllExpanded = False, .AllCollapsed = False}
                Dim page As New PageNode("p", New String("A"c, 30), "app.info") With {.Purpose = "Long explanatory purpose sentence."}
                Dim content As New SettingsPage With {
                    .Commands = New KitCommand() {New KitCommand("cmd1", "Action", Function(c) Task.CompletedTask)}
                }

                Dim hNoHelp = CreateHeader(host, page, content, body, width:=360.0)
                Assert.False(hNoHelp.HasHelp)
                Assert.True(hNoHelp.PurposeBelow)

                host.HelpExistsAnswer = True
                Dim ltrRoot As Border = Nothing
                Dim hWideLtr = CreateHeader(host, page, content, body, width:=900.0, flow:=FlowDirection.LeftToRight, ltrHost:=ltrRoot)
                Assert.False(hWideLtr.PurposeBelow)
                Assert.True(hWideLtr.HasHelp)

                Dim cmdPres = DirectCast(hWideLtr.Template.FindName("PART_CommandBar", hWideLtr), UIElement)
                Dim pairPres = DirectCast(hWideLtr.Template.FindName("PART_PairBar", hWideLtr), UIElement)
                Dim helpBtn = DirectCast(hWideLtr.Template.FindName("PART_Help", hWideLtr), UIElement)

                Dim xCmd = cmdPres.TransformToAncestor(ltrRoot).Transform(New Point(0, 0)).X
                Dim xPair = pairPres.TransformToAncestor(ltrRoot).Transform(New Point(0, 0)).X
                Dim xHelp = helpBtn.TransformToAncestor(ltrRoot).Transform(New Point(0, 0)).X
                Assert.True(xCmd < xPair AndAlso xPair < xHelp, $"LTR expected ascending X: {xCmd}, {xPair}, {xHelp}")

                Dim rtlRoot As Border = Nothing
                Dim hWideRtl = CreateHeader(host, page, content, body, width:=900.0, flow:=FlowDirection.RightToLeft, ltrHost:=rtlRoot)
                Dim cmdRtl = DirectCast(hWideRtl.Template.FindName("PART_CommandBar", hWideRtl), UIElement)
                Dim pairRtl = DirectCast(hWideRtl.Template.FindName("PART_PairBar", hWideRtl), UIElement)
                Dim helpRtl = DirectCast(hWideRtl.Template.FindName("PART_Help", hWideRtl), UIElement)

                Dim rxCmd = cmdRtl.TransformToAncestor(rtlRoot).Transform(New Point(0, 0)).X
                Dim rxPair = pairRtl.TransformToAncestor(rtlRoot).Transform(New Point(0, 0)).X
                Dim rxHelp = helpRtl.TransformToAncestor(rtlRoot).Transform(New Point(0, 0)).X
                Assert.True(rxCmd > rxPair AndAlso rxPair > rxHelp, $"RTL expected descending X: {rxCmd}, {rxPair}, {rxHelp}")
            End Sub)
    End Sub

    <Fact>
    Public Sub Canvas_HasNoHeader()
        Sta.Run(
            Sub()
                Dim host As New ShellFixtureHost()
                Dim spec As New WindowSpec("c", Function() "Canvas", Function() New NavTree()) With {.Kind = WindowKind.Canvas}
                KitApp.EnsureForTest(host, New KitCatalog("test", New WindowSpec() {spec}, Array.Empty(Of DialogScene)()))
                Dim w As New KitWindow(spec, host)
                Assert.Null(w.View.Header)
            End Sub)
    End Sub

    <Fact>
    Public Sub Shell_structural_containers_are_not_focus_or_tab_stops()
        Sta.Run(
            Sub()
                KitApp.CloseAll()
                Dim standaloneHeader As New PageHeader()
                Dim standaloneView As New ShellView()
                Dim standaloneSearch As New SearchBox()
                Dim standaloneStatus As New StatusBand()
                For Each ctl As Control In New Control() {standaloneHeader, standaloneView, standaloneSearch, standaloneStatus}
                    Assert.False(ctl.Focusable)
                    Assert.False(ctl.IsTabStop)
                Next

                Dim host As New ShellFixtureHost()
                Dim opt As Boolean = False
                PageHost.RegisterBody(GetType(SettingsPage),
                                      Function(p, c, s, h) SettingsPageBody.Create(p, DirectCast(c, SettingsPage), s, h))
                Dim page As New PageNode("general", "General", "app.info") With {
                    .Purpose = "General settings",
                    .Content = Function() New SettingsPage With {
                        .Groups = New SettingGroup() {
                            New SettingGroup("g1", "Behaviour") With {
                                .InitiallyOpen = True,
                                .Rows = New SettingBase() {
                                    New BoolSetting("opt1", "Autoplay") With {
                                        .Read = Function() opt,
                                        .Write = Sub(v) opt = v
                                    }
                                }
                            }
                        }
                    }
                }
                Dim spec As New WindowSpec("hdr-focus-win", Function() "Win", Function() NavTree.Single(page)) With {
                    .HelpSurface = "settings",
                    .Searchable = True,
                    .StatusLine = Function() New StatusLine With {.Text = "Ready", .Tone = Tone.Ok}
                }
                KitApp.EnsureForTest(host, New KitCatalog("test", New WindowSpec() {spec}, Array.Empty(Of DialogScene)()))
                Dim w As KitWindow = KitApp.OpenWindow(spec, IntPtr.Zero)
                w.Left = -32000
                Try
                    w.Navigate("general")
                    w.View.UpdateLayout()

                    Assert.False(w.View.Focusable)
                    Assert.False(w.View.IsTabStop)
                    Assert.False(w.HeaderControl.Focusable)
                    Assert.False(w.HeaderControl.IsTabStop)
                    Assert.False(w.SearchBoxControl.Focusable)
                    Assert.False(w.SearchBoxControl.IsTabStop)
                    Assert.False(w.StatusBandControl.Focusable)
                    Assert.False(w.StatusBandControl.IsTabStop)

                    Dim stops As List(Of FrameworkElement) = InteractionRules.TabSequence(w.View)
                    Assert.DoesNotContain(DirectCast(w.View, FrameworkElement), stops)
                    Assert.DoesNotContain(DirectCast(w.HeaderControl, FrameworkElement), stops)
                    Assert.DoesNotContain(DirectCast(w.SearchBoxControl, FrameworkElement), stops)
                    Assert.DoesNotContain(DirectCast(w.StatusBandControl, FrameworkElement), stops)
                    Assert.NotEmpty(stops)

                    For Each fe As FrameworkElement In stops
                        Dim peer As AutomationPeer = UIElementAutomationPeer.CreatePeerForElement(fe)
                        Assert.NotNull(peer)
                        Assert.False(String.IsNullOrWhiteSpace(peer.GetName()))
                    Next
                Finally
                    KitApp.CloseAll()
                End Try
            End Sub)
    End Sub

End Class
