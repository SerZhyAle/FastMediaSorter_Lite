Option Strict On

Imports System.Threading.Tasks
Imports System.Windows
Imports System.Windows.Automation
Imports System.Windows.Automation.Peers
Imports System.Windows.Automation.Provider
Imports System.Windows.Controls
Imports System.Windows.Input
Imports System.Windows.Interop
Imports System.Windows.Media
Imports Sza.UiKit.Host
Imports Sza.UiKit.Model
Imports Sza.UiKit.Rows
Imports Sza.UiKit.Theme
Imports Ui.Tests.Fixtures
Imports Ui.Tests.Rows
Imports Xunit

<Trait("Kind", "UiKit")>
<Collection("UiSerial")>
Public NotInheritable Class RowFrameFacts

    ''' <summary>FMSWIN-1168: a choice or shortcut editor wider than the room beside the caption goes under it.</summary>
    <Fact>
    Public Sub Wide_editor_goes_under_the_caption_and_stays_inside_the_row()
        Sta.Run(
            Sub()
                Dim longText As String = "Ctrl + rechte Maustaste und noch ein langer Zusatz"
                Dim grp As New SettingGroup("g_wide", "Wide") With {
                    .InitiallyOpen = True,
                    .Rows = New SettingBase() {
                        New ChoiceSetting("c_wide", "Open the menu with the mouse") With {
                            .Choices = Function() New ChoiceItem() {New ChoiceItem("a", longText)},
                            .Read = Function() "a",
                            .Write = Sub(v)
                                     End Sub
                        },
                        New ShortcutSetting("s_wide", "Open the menu with the keyboard") With {
                            .Read = Function() "Ctrl+Alt+Shift+Win+F12",
                            .Format = Function(ch) "Ctrl+A"
                        }
                    }
                }

                Dim bench As RowBench = RowBench.Show(New SettingGroup() {grp}, 420.0)
                For Each id As String In New String() {"c_wide", "s_wide"}
                    Dim row As SettingRow = bench.FindSettingRow(id)
                    Assert.True(row.IsNarrow, id)
                    For Each button As Button In RowBench.Descendants(Of Button)(row)
                        If Not button.IsVisible AndAlso button.ActualWidth = 0.0 Then Continue For
                        Dim right As Double = button.TranslatePoint(New Point(button.ActualWidth, 0.0), row).X
                        Assert.True(right <= row.ActualWidth + 0.5, id & ": button ends at " & right.ToString())
                    Next
                Next
            End Sub)
    End Sub

    <Fact>
    Public Sub Bool_row_draws_commits_refuses_and_skips_missing_part()
        Sta.Run(
            Sub()
                Dim host As New ShellFixtureHost()
                host.FixtureParts.SetParts("viewer")

                Dim value1 As Boolean = True
                Dim writes As Integer = 0
                Dim refusedVal As Boolean = True

                Dim grp As New SettingGroup("g1", "General") With {
                    .InitiallyOpen = True,
                    .Rows = New SettingBase() {
                        New BoolSetting("b1", "Autoplay") With {
                            .Description = New String("x"c, 300),
                            .Read = Function() value1,
                            .Write = Sub(v)
                                         writes += 1
                                         value1 = v
                                     End Sub
                        },
                        New BoolSetting("b_refuse", "Refused") With {
                            .Read = Function() refusedVal,
                            .Write = Sub(v) refusedVal = v,
                            .Validate = Function(v) If(Not v, "Must stay on", Nothing)
                        },
                        New BoolSetting("b_absent", "Absent share") With {
                            .Part = "sharing",
                            .Read = Function() False,
                            .Write = Sub(v)
                                     End Sub
                        }
                    }
                }

                Dim bench As RowBench = RowBench.Show(New SettingGroup() {grp}, 744.0, host)
                Assert.Equal(2, bench.Groups(0).Rows.Count)
                Assert.Equal("2", bench.Groups(0).RowCountText)
                Assert.Null(bench.Editor("b_absent"))

                ' Implicit DataTemplate resolved BoolRowModel to a CheckBox
                Dim cb = TryCast(bench.Editor("b1"), CheckBox)
                Assert.NotNull(cb)
                Assert.True(cb.IsChecked)

                bench.Toggle("b1")
                Assert.Equal(1, writes)
                Assert.False(value1)

                ' Refused toggle shows message and reverts box
                bench.Toggle("b_refuse")
                Dim cbRef = TryCast(bench.Editor("b_refuse"), CheckBox)
                Assert.True(cbRef.IsChecked)
                Assert.Contains("Must stay on", bench.TextOf("b_refuse"))

                ' 300-char description wraps without clipping at 744 and 480
                Dim sr As SettingRow = bench.FindSettingRow("b1")
                Dim desc = TryCast(sr.Template.FindName("PART_Description", sr), TextBlock)
                Assert.NotNull(desc)
                Assert.True(desc.ActualHeight >= desc.DesiredSize.Height - 0.5)

                bench.Relayout(480.0)
                Assert.True(desc.ActualHeight >= desc.DesiredSize.Height - 0.5)
            End Sub)
    End Sub

    <Fact>
    Public Sub Group_header_count_opt_out_defaults_to_visible_and_hides_only_when_asked()
        Sta.Run(
            Sub()
                Dim shown As New SettingGroup("g_shown", "Shown") With {
                    .InitiallyOpen = True,
                    .Rows = New SettingBase() {
                        New BoolSetting("b1", "Option 1") With {
                            .Read = Function() True,
                            .Write = Sub(v)
                                     End Sub
                        }
                    }
                }
                Dim hidden As New SettingGroup("g_hidden", "Hidden") With {
                    .InitiallyOpen = True,
                    .ShowRowCount = False,
                    .Rows = New SettingBase() {
                        New BoolSetting("b2", "Option 2") With {
                            .Read = Function() False,
                            .Write = Sub(v)
                                     End Sub
                        }
                    }
                }

                Dim bench As RowBench = RowBench.Show(New SettingGroup() {shown, hidden}, 744.0)
                Assert.True(bench.Groups(0).ShowRowCount)
                Assert.Equal("1", bench.Groups(0).RowCountText)
                Assert.False(bench.Groups(1).ShowRowCount)
                Assert.Equal("1", bench.Groups(1).RowCountText)
            End Sub)
    End Sub

    <Fact>
    Public Sub Collapsed_group_has_no_row_element_and_marker_angle_follows_rtl()
        Sta.Run(
            Sub()
                Dim grp As New SettingGroup("g_closed", "Closed") With {
                    .InitiallyOpen = False,
                    .Summary = Function() "Summary text",
                    .Rows = New SettingBase() {
                        New BoolSetting("hidden_b", "Hidden bool") With {
                            .Read = Function() False,
                            .Write = Sub(v)
                                     End Sub
                        }
                    }
                }

                Dim bench As RowBench = RowBench.Show(New SettingGroup() {grp}, 744.0)
                Assert.Null(bench.Editor("hidden_b"))
                Assert.Equal("Summary text", bench.Groups(0).SummaryText)

                Dim block As GroupBlock = RowBench.Descendants(Of GroupBlock)(bench.Root).First()
                Assert.Equal(-90.0, block.MarkerAngle)
                Dim marker = DirectCast(block.Template.FindName("PART_Marker", block), UIElement)
                Assert.Equal(-90.0, DirectCast(marker.RenderTransform, System.Windows.Media.RotateTransform).Angle)

                block.FlowDirection = FlowDirection.RightToLeft
                Assert.Equal(90.0, block.MarkerAngle)
                Assert.Equal(90.0, DirectCast(marker.RenderTransform, System.Windows.Media.RotateTransform).Angle)

                bench.Groups(0).IsOpen = True
                Assert.Equal(0.0, block.MarkerAngle)
                Assert.Equal("", bench.Groups(0).SummaryText)
                bench.Relayout(744.0)
                Assert.NotNull(bench.Editor("hidden_b"))
            End Sub)
    End Sub

    <Fact>
    Public Sub Group_header_peer_exposes_focus_name_control_type_and_expand_collapse()
        Sta.Run(
            Sub()
                Dim flag1 As Boolean = True
                Dim flag2 As Boolean = False
                Dim collapsible As New SettingGroup("g_col", "Display") With {
                    .InitiallyOpen = False,
                    .Summary = Function() "2 items",
                    .Rows = New SettingBase() {
                        New BoolSetting("b_col", "First option") With {
                            .Read = Function() flag1,
                            .Write = Sub(v) flag1 = v
                        }
                    }
                }
                Dim fixedGroup As New SettingGroup("g_fixed", "Fixed") With {
                    .Collapsible = False,
                    .Rows = New SettingBase() {
                        New BoolSetting("b_fixed", "Fixed option") With {
                            .Read = Function() flag2,
                            .Write = Sub(v) flag2 = v
                        }
                    }
                }

                Dim bench As RowBench = RowBench.Show(New SettingGroup() {collapsible, fixedGroup}, 744.0)
                ' A peer is keyboard focusable only for a visible element, and an element is visible only under a
                ' presentation source: this window handle is never shown.
                Dim hidden As New HwndSource(New HwndSourceParameters("peer-bench", 744, 600) With {.WindowStyle = 0})
                hidden.RootVisual = bench.Root
                Sta.PumpDispatcher()
                Dim blocks = RowBench.Descendants(Of GroupBlock)(bench.Root).ToArray()
                Assert.Equal(2, blocks.Length)

                Dim colHeader = TryCast(blocks(0).Template.FindName("PART_Header", blocks(0)), UIElement)
                Assert.NotNull(colHeader)
                Assert.IsType(Of GroupHeaderBand)(colHeader)
                Assert.True(colHeader.Focusable)
                Assert.True(KeyboardNavigation.GetIsTabStop(colHeader))

                Dim blockPeer As AutomationPeer = UIElementAutomationPeer.CreatePeerForElement(blocks(0))
                Assert.NotNull(blockPeer)
                Assert.Equal("group:g_col", blockPeer.GetAutomationId())

                Dim peer As AutomationPeer = UIElementAutomationPeer.CreatePeerForElement(colHeader)
                Assert.NotNull(peer)
                Assert.IsType(Of GroupHeaderAutomationPeer)(peer)
                Assert.True(peer.IsControlElement())
                Assert.True(peer.IsContentElement())
                Assert.True(peer.IsKeyboardFocusable())
                Assert.Equal(AutomationControlType.Button, peer.GetAutomationControlType())
                Assert.Equal("Display", peer.GetName())
                Assert.Equal("g_col", peer.GetAutomationId())
                Assert.Equal("2 items", peer.GetHelpText())

                Dim ec = TryCast(peer.GetPattern(PatternInterface.ExpandCollapse), IExpandCollapseProvider)
                Assert.NotNull(ec)
                Assert.Equal(ExpandCollapseState.Collapsed, ec.ExpandCollapseState)

                ec.Expand()
                Assert.True(bench.Groups(0).IsOpen)
                Assert.Equal(ExpandCollapseState.Expanded, ec.ExpandCollapseState)
                Assert.Equal("", peer.GetHelpText())

                ec.Collapse()
                Assert.False(bench.Groups(0).IsOpen)
                Assert.Equal(ExpandCollapseState.Collapsed, ec.ExpandCollapseState)

                Dim fixedHeader = TryCast(blocks(1).Template.FindName("PART_Header", blocks(1)), UIElement)
                Assert.NotNull(fixedHeader)
                Assert.False(fixedHeader.Focusable)
                Assert.False(KeyboardNavigation.GetIsTabStop(fixedHeader))

                Dim fixedPeer As AutomationPeer = UIElementAutomationPeer.CreatePeerForElement(fixedHeader)
                Assert.NotNull(fixedPeer)
                Assert.False(fixedPeer.IsControlElement())
                Assert.False(fixedPeer.IsContentElement())
                Assert.Null(fixedPeer.GetPattern(PatternInterface.ExpandCollapse))
                hidden.Dispose()
            End Sub)
    End Sub

    <Fact>
    Public Sub Unnamed_non_collapsible_group_collapses_header_band()
        Sta.Run(
            Sub()
                Dim flag As Boolean = False
                Dim unnamed As New SettingGroup("g_unnamed", String.Empty) With {
                    .Collapsible = False,
                    .Rows = New SettingBase() {
                        New BoolSetting("b_unnamed", "Option") With {
                            .Read = Function() flag,
                            .Write = Sub(v) flag = v
                        }
                    }
                }

                Dim bench As RowBench = RowBench.Show(New SettingGroup() {unnamed}, 744.0)
                Dim block As GroupBlock = RowBench.Descendants(Of GroupBlock)(bench.Root).Single()
                Dim header = TryCast(block.Template.FindName("PART_Header", block), UIElement)
                Assert.NotNull(header)
                Assert.Equal(Visibility.Collapsed, header.Visibility)
            End Sub)
    End Sub

    <Fact>
    Public Sub Group_row_count_excludes_hidden_and_blank_unlabeled_info_rows()
        Sta.Run(
            Sub()
                Dim destText As String = String.Empty
                Dim showOptional As Boolean = False
                Dim grp As New SettingGroup("g_counts", "Server") With {
                    .InitiallyOpen = True,
                    .Rows = New SettingBase() {
                        New InfoSetting("intro", String.Empty) With {.Value = Function() "Paste a server address."},
                        New TextSetting("addr", "Server address") With {.Read = Function() String.Empty},
                        New InfoSetting("dest", String.Empty) With {.Value = Function() destText},
                        New BoolSetting("opt", "Optional") With {
                            .Read = Function() False,
                            .Write = Sub(v)
                                     End Sub,
                            .VisibleWhen = Function() showOptional
                        }
                    }
                }

                Dim bench As RowBench = RowBench.Show(New SettingGroup() {grp}, 744.0)
                Dim groupModel = bench.Groups(0)
                Dim destModel = groupModel.Find("dest")
                Assert.NotNull(destModel)
                Assert.False(destModel.IsShown)
                Assert.Equal("2", groupModel.RowCountText)

                destText = "Server: example.org:443"
                groupModel.Reevaluate()
                Assert.True(destModel.IsShown)
                Assert.Equal("3", groupModel.RowCountText)

                showOptional = True
                groupModel.Reevaluate()
                Assert.Equal("4", groupModel.RowCountText)

                destText = String.Empty
                showOptional = False
                groupModel.Reevaluate()
                Assert.False(destModel.IsShown)
                Assert.Equal("2", groupModel.RowCountText)
            End Sub)
    End Sub

    <Fact>
    Public Sub Group_dynamic_caption_updates_on_reevaluate()
        Sta.Run(
            Sub()
                Dim count As Integer = 1
                Dim grp As New SettingGroup("not-allowed-there", "Not allowed") With {
                    .DynamicCaption = Function() "Not allowed: " & count.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    .Rows = New SettingBase() {
                        New InfoSetting("item", String.Empty) With {.Value = Function() "x"}
                    }
                }

                Dim bench As RowBench = RowBench.Show(New SettingGroup() {grp}, 744.0)
                Dim groupModel = bench.Groups(0)
                Assert.Equal("Not allowed: 1", groupModel.Caption)

                count = 3
                groupModel.Reevaluate()
                Assert.Equal("Not allowed: 3", groupModel.Caption)
            End Sub)
    End Sub

    <Theory>
    <InlineData("light")>
    <InlineData("dark")>
    <InlineData("contrast")>
    Public Sub Group_header_draws_top_rule_raises_to_avoid_doubling_and_bolds_caption_across_themes(themeName As String)
        Sta.Run(
            Sub()
                Dim palette As KitPalette = KitThemes.[For](themeName)
                Dim host As New ShellFixtureHost(dark:=palette.IsDark, factor:=1.0)
                host.SetPalette(palette)

                Dim g1 As New SettingGroup("g_top", "First section") With {
                    .InitiallyOpen = False,
                    .Summary = Function() "1 item",
                    .Rows = New SettingBase() {
                        New BoolSetting("b1", "Option 1") With {
                            .Read = Function() True,
                            .Write = Sub(v)
                                     End Sub
                        }
                    }
                }
                Dim g2 As New SettingGroup("g_next", "Second section") With {
                    .InitiallyOpen = True,
                    .Rows = New SettingBase() {
                        New BoolSetting("b2", "Option 2") With {
                            .Read = Function() False,
                            .Write = Sub(v)
                                     End Sub
                        }
                    }
                }
                Dim page As New PageNode("p1", "Page", "app.settings") With {.Content =
                                         Function() New SettingsPage With {.Groups = New SettingGroup() {g1, g2}}}
                Dim tree As New NavTree With {.Sections = New NavSection() {New NavSection("s1", "Section") With {.Entries = New NavEntry() {page}}}}
                Dim win As New WindowSpec("test-headers", Function() "Headers", Function() tree)

                Dim bench As RowBench = RowBench.ShowPage(win, "p1", 744.0, 600.0, host)
                Dim scroll As ScrollViewer = RowBench.Descendants(Of ScrollViewer)(bench.Root).First()
                Dim blocks As GroupBlock() = RowBench.Descendants(Of GroupBlock)(bench.Root).ToArray()
                Assert.Equal(2, blocks.Length)

                For i As Integer = 0 To blocks.Length - 1
                    Dim header = TryCast(blocks(i).Template.FindName("PART_Header", blocks(i)), GroupHeaderBand)
                    Assert.NotNull(header)
                    Assert.Equal(New Thickness(0.0, 1.0, 0.0, 1.0), header.BorderThickness)
                    Assert.Equal(New Thickness(0.0, -1.0, 0.0, 0.0), header.Margin)

                    Dim brush = Assert.IsType(Of SolidColorBrush)(header.BorderBrush)
                    Assert.Equal(palette.ColorOf("Hairline"), brush.Color)

                    Dim innerGrid = Assert.IsType(Of Grid)(header.Child)
                    Dim captionTb = innerGrid.Children.OfType(Of TextBlock)().Single(Function(tb) Grid.GetColumn(tb) = 3)
                    Assert.Equal(FontWeights.Bold, captionTb.FontWeight)

                    Dim countHost = innerGrid.Children.OfType(Of StackPanel)().Single(Function(sp) Grid.GetColumn(sp) = 4)
                    Dim countTb = countHost.Children.OfType(Of TextBlock)().Single()
                    Assert.Equal(FontWeights.Normal, countTb.FontWeight)

                    Dim summaryTb = innerGrid.Children.OfType(Of TextBlock)().Single(Function(tb) Grid.GetColumn(tb) = 5)
                    Assert.Equal(FontWeights.Normal, summaryTb.FontWeight)
                Next

                ' The first group sits flush under the page header: its 1-unit top rule is lifted above y = 0 so it
                ' does not double the page header's bottom rule, while the following group's top rule sits inside the viewport.
                Dim firstHeader = DirectCast(blocks(0).Template.FindName("PART_Header", blocks(0)), GroupHeaderBand)
                Dim firstInner = DirectCast(firstHeader.Child, Grid)
                Assert.Equal(-1.0, firstHeader.TranslatePoint(New Point(0.0, 0.0), scroll).Y, 2)
                Assert.Equal(0.0, firstInner.TranslatePoint(New Point(0.0, 0.0), scroll).Y, 2)

                Dim secondHeader = DirectCast(blocks(1).Template.FindName("PART_Header", blocks(1)), GroupHeaderBand)
                Assert.True(secondHeader.TranslatePoint(New Point(0.0, 0.0), scroll).Y > 0.0)
            End Sub)
    End Sub

    <Fact>
    Public Sub OpenWhen_user_collapse_survives_refresh_and_reopens_on_new_transition()
        Sta.Run(
            Sub()
                Dim alarm As Boolean? = True
                Dim grp As New SettingGroup("g_alarm", "Alarm group") With {
                    .InitiallyOpen = False,
                    .OpenWhen = Function() alarm,
                    .Rows = New SettingBase() {
                        New BoolSetting("b_alarm", "Option") With {
                            .Read = Function() False,
                            .Write = Sub(v)
                                     End Sub
                        }
                    }
                }

                Dim bench As RowBench = RowBench.Show(New SettingGroup() {grp}, 744.0)
                Dim groupModel As GroupModel = bench.Groups(0)
                Assert.True(groupModel.IsOpen)
                Assert.True(groupModel.IsStateFixed)

                groupModel.IsOpen = False
                Assert.False(groupModel.IsOpen)

                groupModel.Refresh()
                groupModel.Refresh()
                Assert.False(groupModel.IsOpen)
                Assert.True(groupModel.IsStateFixed)

                groupModel.ApplyRemembered(True)
                Assert.False(groupModel.IsOpen)

                alarm = Nothing
                groupModel.Refresh()
                Assert.False(groupModel.IsOpen)
                Assert.False(groupModel.IsStateFixed)

                alarm = True
                groupModel.Refresh()
                Assert.True(groupModel.IsOpen)
                Assert.True(groupModel.IsStateFixed)

                groupModel.IsOpen = False
                groupModel.Refresh()
                Assert.False(groupModel.IsOpen)

                alarm = False
                groupModel.Refresh()
                Assert.False(groupModel.IsOpen)
                Assert.True(groupModel.IsStateFixed)

                alarm = True
                groupModel.Refresh()
                Assert.True(groupModel.IsOpen)
                Assert.True(groupModel.IsStateFixed)

                groupModel.IsOpen = False
                groupModel.IsOpen = True
                groupModel.Refresh()
                Assert.True(groupModel.IsOpen)
            End Sub)
    End Sub

    <Fact>
    Public Sub Hidden_group_is_excluded_from_groups_automation_tree_and_pickers_stay_stable()
        Sta.Run(
            Sub()
                Dim showSecondGroup As Boolean = True
                Dim showSecondPicker As Boolean = True
                Dim picked As String = ""

                Dim primary As New SettingGroup("what", "What") With {
                    .InitiallyOpen = True,
                    .Rows = New SettingBase() {
                        New PickSetting(Of String)("source", "Source") With {
                            .Read = Function() picked,
                            .Write = Sub(v) picked = v,
                            .Display = Function(v) If(v, ""),
                            .Parse = Function(s) s,
                            .Pickers = New ValuePicker(Of String)() {
                                New ValuePicker(Of String)("folder", "Browse..", Function(s, cur) Task.FromResult(cur)),
                                New ValuePicker(Of String)("resource", "Resource..", Function(s, cur) Task.FromResult(cur)) With {
                                    .VisibleWhen = Function() showSecondPicker
                                }
                            }
                        }
                    }
                }
                Dim secondary As New SettingGroup("fill", "Fill") With {
                    .InitiallyOpen = True,
                    .VisibleWhen = Function() showSecondGroup,
                    .Rows = New SettingBase() {
                        New BoolSetting("fill-opt", "Fill option") With {
                            .Read = Function() True,
                            .Write = Sub(v)
                                     End Sub
                        }
                    }
                }

                Dim bench As RowBench = RowBench.Show(New SettingGroup() {primary, secondary}, 744.0)
                Dim pickModel = Assert.IsType(Of PickRowModel(Of String))(bench.Groups(0).Rows(0))
                Dim directBefore = pickModel.DirectPickers
                Assert.Equal(2, directBefore.Count)

                ' Reevaluate without changing visible pickers keeps the exact collection instance and items.
                pickModel.Reevaluate()
                Assert.Same(directBefore, pickModel.DirectPickers)
                Assert.Equal({"folder", "resource"}, pickModel.DirectPickers.Select(Function(p) p.Id).ToArray())

                ' Hiding a picker updates in place; the surviving picker stays untouched.
                showSecondPicker = False
                pickModel.Reevaluate()
                Assert.Same(directBefore, pickModel.DirectPickers)
                Assert.Equal({"folder"}, pickModel.DirectPickers.Select(Function(p) p.Id).ToArray())

                ' Hiding the second group excludes it from GroupBlockAutomationPeer and clears its children.
                showSecondGroup = False
                bench.Groups(1).Reevaluate()
                Assert.False(bench.Groups(1).IsShown)
                Dim hiddenBlock = RowBench.Descendants(Of GroupBlock)(bench.Root).
                    FirstOrDefault(Function(gb) gb.Model IsNot Nothing AndAlso String.Equals(gb.Model.Id, "fill", StringComparison.Ordinal))
                Assert.NotNull(hiddenBlock)
                Dim blockPeer = UIElementAutomationPeer.CreatePeerForElement(hiddenBlock)
                Assert.NotNull(blockPeer)
                Assert.False(blockPeer.IsControlElement())
                Assert.Empty(blockPeer.GetChildren())

                ' KitRows PART_Groups uses GroupsItemsControlAutomationPeer, which omits hidden groups.
                Dim kitRows As New Sza.UiKit.Controls.KitRows(New SettingGroup() {primary, secondary}, bench.Session, bench.Host)
                Dim kitRowsHost As New Grid()
                kitRowsHost.Children.Add(kitRows)
                RowBench.LayoutElement(kitRowsHost, 744.0, 2000.0)
                Dim groupsControl = RowBench.Descendants(Of GroupsItemsControl)(kitRows).FirstOrDefault()
                Assert.NotNull(groupsControl)
                Dim groupsPeer = UIElementAutomationPeer.CreatePeerForElement(groupsControl)
                Assert.NotNull(groupsPeer)
                Dim groupChildren = groupsPeer.GetChildren()
                Assert.NotNull(groupChildren)
                Assert.Single(groupChildren)
                Assert.Equal("What", groupChildren(0).GetName())
            End Sub)
    End Sub

End Class
