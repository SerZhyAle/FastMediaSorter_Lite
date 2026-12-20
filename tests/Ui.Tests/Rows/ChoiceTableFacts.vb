Option Strict On

Imports System.Threading.Tasks
Imports System.Windows
Imports System.Windows.Automation
Imports System.Windows.Automation.Peers
Imports System.Windows.Controls
Imports System.Windows.Controls.Primitives
Imports System.Windows.Input
Imports Sza.UiKit.Host
Imports Sza.UiKit.Model
Imports Sza.UiKit.Probe
Imports Sza.UiKit.Rows
Imports Sza.UiKit.Shell
Imports Ui.Tests.Fixtures
Imports Ui.Tests.Rows
Imports UiKit.NativeConsumer
Imports Xunit

<Trait("Kind", "UiKit")>
<Collection("UiSerial")>
Public NotInheritable Class ChoiceTableFacts

    Private Shared Function StandardColumns() As ChoiceTableColumn()
        Return {
            New ChoiceTableColumn("none", "Never", "no-access"),
            New ChoiceTableColumn("ask", "Ask", "ask"),
            New ChoiceTableColumn("always", "Always", "always")
        }
    End Function

    <Fact>
    Public Sub Choice_table_renders_groups_badges_second_line_unavailable_cells_and_accessible_names()
        Sta.Run(
            Sub()
                Dim selections As New List(Of ChoiceTableSelection)()
                Dim data As New ChoiceTableData With {
                    .CaptionHeading = "Command",
                    .Columns = StandardColumns(),
                    .Groups = {
                        New ChoiceTableGroup("safe", "Safe commands") With {
                            .SelectedColumnId = "always",
                            .Rows = {
                                New ChoiceTableRow("basics", "See that this program is on") With {.SelectedColumnId = "always"},
                                New ChoiceTableRow("open_folder", "Open folder") With {
                                    .Description = "Always asks on this device",
                                    .Badge = "differs",
                                    .BadgeTone = Tone.Warning,
                                    .SelectedColumnId = Nothing,
                                    .UnavailableColumns = {"always"}
                                }
                            }
                        }
                    }
                }

                Dim setting As New ChoiceTableSetting("t3_table", "") With {
                    .Read = Function() data,
                    .SelectCell = Function(sel)
                                      selections.Add(sel)
                                      Return Task.CompletedTask
                                  End Function
                }

                Dim grp As New SettingGroup("g_t3", "Permissions") With {
                    .InitiallyOpen = True,
                    .Rows = New SettingBase() {setting}
                }

                Dim bench As RowBench = RowBench.Show(New SettingGroup() {grp}, 560.0)
                Dim view As ChoiceTableView = RowBench.Descendants(Of ChoiceTableView)(bench.Root).First()
                Dim model As ChoiceTableRowModel = view.Model

                Assert.Equal(3, model.Lines.Count)
                Dim groupLine As ChoiceTableLineModel = model.Lines(0)
                Dim openLine As ChoiceTableLineModel = model.Lines(2)
                Assert.True(groupLine.IsGroup)
                Assert.False(openLine.IsGroup)
                Assert.Equal("differs", openLine.Badge)
                Assert.Equal("Always asks on this device", openLine.Description)
                Assert.Null(openLine.SelectedColumnId)
                Assert.False(openLine.Cells(2).IsOffered)

                Dim buttons = RowBench.Descendants(Of ChoiceTableCellButton)(view).ToList()
                Dim openAlwaysBtn = buttons.First(Function(b) AutomationProperties.GetAutomationId(b) = "t3_table.R:open_folder.always")
                Assert.Equal(Visibility.Collapsed, openAlwaysBtn.Visibility)

                Dim openAskBtn = buttons.First(Function(b) AutomationProperties.GetAutomationId(b) = "t3_table.R:open_folder.ask")
                Assert.Equal("Open folder, ask", AutomationProperties.GetName(openAskBtn))

                Dim grpAskBtn = buttons.First(Function(b) AutomationProperties.GetAutomationId(b) = "t3_table.G:safe.ask")
                Assert.Equal("Safe commands, ask", AutomationProperties.GetName(grpAskBtn))

                grpAskBtn.IsChecked = True
                Sta.PumpDispatcher()
                Assert.Single(selections)
                Assert.True(selections(0).IsGroup)
                Assert.Equal("safe", selections(0).GroupId)
                Assert.Null(selections(0).RowId)
                Assert.Equal("ask", selections(0).ColumnId)
            End Sub)
    End Sub

    <Theory>
    <InlineData(False, "en")>
    <InlineData(True, "ar")>
    Public Sub Choice_table_uses_one_tab_stop_per_row_and_arrows_move_between_offered_cells(rtl As Boolean, cultureName As String)
        Sta.Run(
            Sub()
                Dim host As New ShellFixtureHost(dark:=False, factor:=1.0) With {
                    .IsRightToLeft = rtl,
                    .LanguageCode = cultureName
                }
                Dim data As New ChoiceTableData With {
                    .CaptionHeading = "Command",
                    .Columns = StandardColumns(),
                    .Groups = {
                        New ChoiceTableGroup("g1", "Group one") With {
                            .SelectedColumnId = "ask",
                            .Rows = {
                                New ChoiceTableRow("r1", "Row one") With {
                                    .SelectedColumnId = "none",
                                    .UnavailableColumns = {"ask"}
                                },
                                New ChoiceTableRow("r2", "Row two") With {
                                    .SelectedColumnId = "always"
                                }
                            }
                        }
                    }
                }
                Dim grp As New SettingGroup("g", "Table") With {
                    .InitiallyOpen = True,
                    .Rows = New SettingBase() {
                        New ChoiceTableSetting("tbl", "") With {
                            .Read = Function() data,
                            .SelectCell = Function(sel) Task.CompletedTask
                        }
                    }
                }

                Dim bench As RowBench = RowBench.Show(New SettingGroup() {grp}, 560.0, host:=host, rtl:=rtl, cultureName:=cultureName)
                Dim view As ChoiceTableView = RowBench.Descendants(Of ChoiceTableView)(bench.Root).First()
                Dim stops As List(Of FrameworkElement) = InteractionRules.TabSequence(bench.Root).
                    Where(Function(el) TypeOf el Is ChoiceTableCellButton).ToList()

                Assert.Equal(3, stops.Count)
                Assert.Equal("tbl.G:g1.ask", AutomationProperties.GetAutomationId(stops(0)))
                Assert.Equal("tbl.R:r1.none", AutomationProperties.GetAutomationId(stops(1)))
                Assert.Equal("tbl.R:r2.always", AutomationProperties.GetAutomationId(stops(2)))

                ' Move along reading direction on row 1 (which skips unavailable middle cell "ask")
                Dim hostWnd As New Window With {
                    .Width = 560.0,
                    .Height = 400.0,
                    .FlowDirection = If(rtl, FlowDirection.RightToLeft, FlowDirection.LeftToRight),
                    .ShowInTaskbar = False,
                    .WindowStyle = WindowStyle.None,
                    .Left = -10000.0,
                    .Top = -10000.0,
                    .Content = bench.Root
                }
                Try
                    hostWnd.Show()
                    Sta.PumpDispatcher()
                    Dim liveBtns = RowBench.Descendants(Of ChoiceTableCellButton)(hostWnd).ToList()
                    Dim row1None = liveBtns.First(Function(b) AutomationProperties.GetAutomationId(b) = "tbl.R:r1.none")
                    Dim row1Always = liveBtns.First(Function(b) AutomationProperties.GetAutomationId(b) = "tbl.R:r1.always")
                    row1None.Focus()
                    Sta.PumpDispatcher()
                    Dim forwardKey As Key = If(rtl, Key.Left, Key.Right)
                    Dim args As New KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(row1None), 0, forwardKey) With {
                        .RoutedEvent = Keyboard.KeyDownEvent
                    }
                    row1None.RaiseEvent(args)
                    Sta.PumpDispatcher()
                    Assert.True(args.Handled)
                    Assert.Same(row1Always, Keyboard.FocusedElement)
                Finally
                    hostWnd.Content = Nothing
                    hostWnd.Close()
                End Try
            End Sub)
    End Sub

    <Fact>
    Public Sub Choice_table_keeps_sticky_header_and_zero_layout_probe_faults_at_560px_ltr_and_rtl()
        Sta.Run(
            Sub()
                Dim rows As New List(Of ChoiceTableRow)()
                For i As Integer = 1 To 40
                    rows.Add(New ChoiceTableRow("cmd_" & i.ToString(), "Command caption that wraps cleanly when narrow " & i.ToString()) With {
                        .SelectedColumnId = If(i Mod 2 = 0, "always", "none"),
                        .Description = If(i Mod 5 = 0, "Always asks on this device", Nothing),
                        .Badge = If(i Mod 7 = 0, "differs", Nothing),
                        .UnavailableColumns = If(i Mod 5 = 0, New String() {"always"}, Nothing)
                    })
                Next

                Dim data As New ChoiceTableData With {
                    .CaptionHeading = "Command",
                    .Columns = StandardColumns(),
                    .Groups = {
                        New ChoiceTableGroup("g1", "Commands") With {.Rows = rows.ToArray()}
                    }
                }
                Dim page As New SettingsPage With {
                    .Groups = {
                        New SettingGroup("ec", "Who can control this device") With {
                            .InitiallyOpen = True,
                            .Rows = New SettingBase() {
                                New ChoiceTableSetting("t3", "") With {
                                    .Read = Function() data,
                                    .SelectCell = Function(sel) Task.CompletedTask
                                }
                            }
                        }
                    }
                }
                Dim tree As NavTree = NavTree.Single(New PageNode("p", "P", "app.settings") With {.Content = Function() page})
                Dim win As New WindowSpec("w", Function() "W", Function() tree) With {.Kind = WindowKind.SinglePage}

                For Each rtlPair In {(False, "en"), (True, "ar")}
                    Dim host As New ShellFixtureHost(dark:=False, factor:=1.0) With {
                        .IsRightToLeft = rtlPair.Item1,
                        .LanguageCode = rtlPair.Item2
                    }
                    Fixtures.PageBodyGuard.RestoreDefaultSettingsBody()
                    KitApp.EnsureForTest(host, New KitCatalog("test", {win}, Array.Empty(Of DialogScene)()))
                    Dim scene As New ProbeScene With {.Language = rtlPair.Item2, .Size = "560x640", .Profile = KitProfile.Compact}
                    Dim faults = LayoutProbe.Check(win, "p", scene, host)
                    Assert.Empty(faults)
                Next

                ' Verify sticky header tracks ancestor ScrollViewer offset (needs a loaded Window host so IsLoaded is True).
                Dim bench As RowBench = RowBench.ShowPage(win, "p", 560.0, 420.0)
                Dim hostWin As New Window With {
                    .Width = 560.0,
                    .Height = 420.0,
                    .ShowInTaskbar = False,
                    .ShowActivated = False,
                    .WindowStyle = WindowStyle.None,
                    .Left = -4000.0,
                    .Top = -4000.0,
                    .Content = bench.Root
                }
                Try
                    hostWin.Show()
                    hostWin.UpdateLayout()
                    Sta.PumpDispatcher()
                    Dim sv As ScrollViewer = RowBench.Descendants(Of ScrollViewer)(bench.Root).First()
                    Dim view As ChoiceTableView = RowBench.Descendants(Of ChoiceTableView)(bench.Root).First()
                    Assert.Equal(0.0, view.StickyHeaderOffset, 1)
                    sv.ScrollToVerticalOffset(160.0)
                    hostWin.UpdateLayout()
                    Sta.PumpDispatcher()
                    Assert.True(view.StickyHeaderOffset > 100.0, $"Expected sticky header offset > 100, got {view.StickyHeaderOffset}")
                Finally
                    hostWin.Content = Nothing
                    hostWin.Close()
                End Try
            End Sub)
    End Sub

    <Fact>
    Public Sub Choice_table_refresh_preserves_focus_and_scroll_and_reverts_on_failed_select()
        Sta.Run(
            Sub()
                Dim rows As New List(Of ChoiceTableRow)()
                For i As Integer = 1 To 40
                    rows.Add(New ChoiceTableRow("c" & i.ToString(), "Command " & i.ToString()) With {
                        .SelectedColumnId = "none"
                    })
                Next
                Dim failNext As Boolean = False
                Dim cancelNext As Boolean = False
                Dim selectDone As TaskCompletionSource(Of Boolean) = Nothing
                Dim readCount As Integer = 0

                Dim buildPage As Func(Of SettingsPage) =
                    Function()
                        Return New SettingsPage With {
                            .Groups = {
                                New SettingGroup("ec", "Permissions") With {
                                    .InitiallyOpen = True,
                                    .DynamicRows = Function()
                                                       Return New SettingBase() {
                                                           New ChoiceTableSetting("t3", "") With {
                                                               .Read = Function()
                                                                           readCount += 1
                                                                           Return New ChoiceTableData With {
                                                                               .CaptionHeading = "Command",
                                                                               .Columns = StandardColumns(),
                                                                               .Groups = {New ChoiceTableGroup("g1", "Safe") With {.Rows = rows.ToArray()}}
                                                                           }
                                                                       End Function,
                                                               .SelectCell = Async Function(sel)
                                                                                 Await Task.Yield()
                                                                                 Try
                                                                                     If cancelNext Then Throw New OperationCanceledException()
                                                                                     If failNext Then Throw New InvalidOperationException("save failed")
                                                                                     rows.First(Function(r) r.Id = sel.RowId).SelectedColumnId = sel.ColumnId
                                                                                 Finally
                                                                                     selectDone?.TrySetResult(True)
                                                                                 End Try
                                                                             End Function
                                                           }
                                                       }
                                                   End Function
                                }
                            }
                        }
                    End Function

                Dim tree As NavTree = NavTree.Single(New PageNode("p", "P", "app.settings") With {.Content = buildPage})
                Dim win As New WindowSpec("w", Function() "W", Function() tree) With {.Kind = WindowKind.SinglePage}
                Dim bench As RowBench = RowBench.ShowPage(win, "p", 560.0, 400.0)
                Dim sv As ScrollViewer = RowBench.Descendants(Of ScrollViewer)(bench.Root).First()
                sv.ScrollToVerticalOffset(120.0)
                bench.Root.UpdateLayout()
                Sta.PumpDispatcher()
                Dim savedScroll As Double = sv.VerticalOffset

                Dim targetBtn As ChoiceTableCellButton = RowBench.Descendants(Of ChoiceTableCellButton)(bench.Root).
                    First(Function(b) AutomationProperties.GetAutomationId(b) = "t3.R:c20.none")
                Dim modelBefore As ChoiceTableRowModel = RowBench.Descendants(Of ChoiceTableView)(bench.Root).First().Model

                bench.Stack.Refresh()
                bench.Root.UpdateLayout()
                Sta.PumpDispatcher()

                Dim targetAfter As ChoiceTableCellButton = RowBench.Descendants(Of ChoiceTableCellButton)(bench.Root).
                    First(Function(b) AutomationProperties.GetAutomationId(b) = "t3.R:c20.none")
                Assert.Same(targetBtn, targetAfter)
                Assert.Same(modelBefore, RowBench.Descendants(Of ChoiceTableView)(bench.Root).First().Model)
                Assert.Equal(savedScroll, sv.VerticalOffset, 1)

                ' Async cancellation rolls back visual mark without refusal
                cancelNext = True
                selectDone = New TaskCompletionSource(Of Boolean)()
                Dim askBtn As ChoiceTableCellButton = RowBench.Descendants(Of ChoiceTableCellButton)(bench.Root).
                    First(Function(b) AutomationProperties.GetAutomationId(b) = "t3.R:c20.ask")
                askBtn.IsChecked = True
                WaitForTaskOnDispatcher(selectDone.Task)
                Sta.PumpDispatcher()
                Assert.True(targetBtn.IsChecked)
                Assert.False(askBtn.IsChecked)
                Assert.False(modelBefore.IsRefused)
                cancelNext = False

                ' Async failure rolls back visual mark and raises refusal
                failNext = True
                selectDone = New TaskCompletionSource(Of Boolean)()
                askBtn.IsChecked = True
                WaitForTaskOnDispatcher(selectDone.Task)
                Sta.PumpDispatcher()
                Assert.True(targetBtn.IsChecked)
                Assert.False(askBtn.IsChecked)
                Assert.True(modelBefore.IsRefused)
            End Sub)
    End Sub

    Private Shared Sub WaitForTaskOnDispatcher(t As Task)
        Dim deadline As Long = Environment.TickCount64 + 10000L
        While Not t.IsCompleted AndAlso Environment.TickCount64 < deadline
            Sta.PumpDispatcher()
            System.Threading.Thread.Sleep(5)
        End While
        Assert.True(t.IsCompleted, "Timed out waiting for ChoiceTable SelectCell task")
        t.GetAwaiter().GetResult()
    End Sub

    <Fact>
    Public Sub Row_models_rebind_takes_over_new_descriptors_in_place()
        Sta.Run(
            Sub()
                Dim bVal As Boolean = False
                Dim cVal As String = "a"
                Dim rVal As String = "a"
                Dim tVal As String = "old"
                Dim actRuns As New List(Of String)()

                Dim phase As Integer = 1
                Dim buildDynamic As Func(Of SettingBase()) =
                    Function()
                        Dim tag As String = If(phase = 1, "one", "two")
                        Return New SettingBase() {
                            New BoolSetting("b", "Bool " & tag) With {.Read = Function() bVal, .Write = Sub(v) bVal = v},
                            New ChoiceSetting("c", "Choice " & tag) With {
                                .Choices = Function() {New ChoiceItem("a", "A " & tag), New ChoiceItem("b", "B " & tag)},
                                .Read = Function() cVal,
                                .Write = Sub(v) cVal = v
                            },
                            New ChoiceSetting("r", "Radio " & tag) With {
                                .Style = ChoiceStyle.Radio,
                                .Choices = Function() {New ChoiceItem("a", "RA " & tag), New ChoiceItem("b", "RB " & tag)},
                                .Read = Function() rVal,
                                .Write = Sub(v) rVal = v
                            },
                            New ActionSetting("a", "Action " & tag) With {
                                .Commands = {New KitCommand("cmd", "Run " & tag, Function(ctx)
                                                                                     actRuns.Add(tag)
                                                                                     Return Task.CompletedTask
                                                                                 End Function)}
                            },
                            New TextSetting("t", "Text " & tag) With {.Read = Function() tVal, .Write = Sub(v) tVal = v}
                        }
                    End Function

                Dim grp As New SettingGroup("dyn", "Dynamic") With {
                    .InitiallyOpen = True,
                    .DynamicRows = buildDynamic
                }
                Dim bench As RowBench = RowBench.Show(New SettingGroup() {grp}, 744.0)
                Dim b1 = bench.Groups(0).Find("b")
                Dim c1 = bench.Groups(0).Find("c")
                Dim r1 = bench.Groups(0).Find("r")
                Dim a1 = bench.Groups(0).Find("a")
                Dim t1 = bench.Groups(0).Find("t")

                phase = 2
                bench.Stack.Refresh()
                Sta.PumpDispatcher()

                Assert.Same(b1, bench.Groups(0).Find("b"))
                Assert.Same(c1, bench.Groups(0).Find("c"))
                Assert.Same(r1, bench.Groups(0).Find("r"))
                Assert.Same(a1, bench.Groups(0).Find("a"))
                Assert.Same(t1, bench.Groups(0).Find("t"))

                Assert.Equal("Bool two", b1.PlainCaption)
                Assert.Equal("Choice two", c1.PlainCaption)
                Assert.Equal("Radio two", r1.PlainCaption)
                Assert.Equal("Action two", a1.PlainCaption)
                Assert.Equal("Text two", t1.PlainCaption)

                Dim actModel = DirectCast(a1, ActionRowModel)
                Assert.Equal("Run two", actModel.Commands(0).Caption)
                Dim strip = TryCast(actModel.CommandBarHost, RowCommandStrip)
                Assert.NotNull(strip)
                strip.Buttons(0).RaiseEvent(New RoutedEventArgs(Button.ClickEvent))
                Sta.PumpDispatcher()
                Assert.Equal(New String() {"two"}, actRuns)
            End Sub)
    End Sub

    <Fact>
    Public Sub Native_window_consumer_refreshes_choice_data_in_place_and_keeps_focus_and_scroll()
        Sta.Run(
            Sub()
                Dim host As New ShellFixtureHost(dark:=False, factor:=1.0)
                KitApp.EnsureForTest(host, New KitCatalog("native-consumer", Array.Empty(Of WindowSpec)(), Array.Empty(Of DialogScene)()))

                Dim readCount As Integer = 0
                Dim caption20 As String = "Command 20"
                Dim selected20 As String = "none"
                Dim setting As New ChoiceTableSetting("t3", "") With {
                    .Read = Function()
                                readCount += 1
                                Dim rows As New List(Of ChoiceTableRow)()
                                For i As Integer = 1 To 40
                                    Dim rowId As String = "c" & i.ToString(Globalization.CultureInfo.InvariantCulture)
                                    rows.Add(New ChoiceTableRow(rowId, If(i = 20, caption20, "Command " & i.ToString(Globalization.CultureInfo.InvariantCulture))) With {
                                        .SelectedColumnId = If(i = 20, selected20, "none")
                                    })
                                Next
                                Return New ChoiceTableData With {
                                    .CaptionHeading = "Command",
                                    .Columns = StandardColumns(),
                                    .Groups = {New ChoiceTableGroup("commands", "Remote commands") With {.Rows = rows.ToArray()}}
                                }
                            End Function,
                    .SelectCell = Function(sel) Task.CompletedTask
                }
                Dim group As New SettingGroup("permissions", "Permissions") With {
                    .InitiallyOpen = True,
                    .Rows = New SettingBase() {setting}
                }
                Dim window As New NativeChoiceTableWindow({group}) With {
                    .Width = 560.0,
                    .Height = 360.0,
                    .ShowInTaskbar = False,
                    .ShowActivated = False,
                    .WindowStyle = WindowStyle.None,
                    .Left = -4000.0,
                    .Top = -4000.0
                }

                Try
                    window.Show()
                    window.UpdateLayout()
                    Sta.PumpDispatcher()

                    Dim view As ChoiceTableView = RowBench.Descendants(Of ChoiceTableView)(window).Single()
                    Dim modelBefore As ChoiceTableRowModel = view.Model
                    Dim scroller As ScrollViewer = window.ScrollHost
                    scroller.ScrollToVerticalOffset(180.0)
                    window.UpdateLayout()
                    Sta.PumpDispatcher()

                    Dim focusedCell As ChoiceTableCellButton = RowBench.Descendants(Of ChoiceTableCellButton)(window).
                        Single(Function(button) AutomationProperties.GetAutomationId(button) = "t3.R:c20.ask")
                    Assert.True(focusedCell.Focus())
                    Sta.PumpDispatcher()
                    Assert.Same(focusedCell, Keyboard.FocusedElement)
                    Dim savedScroll As Double = scroller.VerticalOffset

                    Dim readsBefore As Integer = readCount
                    caption20 = "Updated command 20"
                    selected20 = "always"
                    window.RefreshInPlace()
                    window.UpdateLayout()
                    Sta.PumpDispatcher()

                    Assert.True(readCount > readsBefore)
                    Assert.Same(modelBefore, view.Model)
                    Assert.Contains(modelBefore.Lines, Function(line) line.Caption = "Updated command 20")
                    Assert.Same(focusedCell, Keyboard.FocusedElement)
                    Assert.Equal(savedScroll, scroller.VerticalOffset, 1.0)
                    Dim alwaysCell As ChoiceTableCellButton = RowBench.Descendants(Of ChoiceTableCellButton)(window).
                        Single(Function(button) AutomationProperties.GetAutomationId(button) = "t3.R:c20.always")
                    Assert.False(focusedCell.IsChecked)
                    Assert.True(alwaysCell.IsChecked)
                Finally
                    window.Content = Nothing
                    window.Close()
                End Try
            End Sub)
    End Sub

    <Fact>
    Public Sub Choice_table_publishes_line_and_cell_automation_ids_after_rebind_and_rebuild()
        Sta.Run(
            Sub()
                Dim idSuffix As String = ""
                Dim selectedColumn As String = "none"
                Dim selection As ChoiceTableSelection = Nothing
                Dim grp As New SettingGroup("t3", "Permissions") With {
                    .InitiallyOpen = True,
                    .DynamicRows = Function() New SettingBase() {
                        New ChoiceTableSetting("t3_table", "") With {
                            .Read = Function() AutomationTable(idSuffix, selectedColumn),
                            .SelectCell = Function(sel)
                                              selection = sel
                                              selectedColumn = sel.ColumnId
                                              Return Task.CompletedTask
                                          End Function
                        }}
                }
                Dim bench As RowBench = RowBench.Show(New SettingGroup() {grp}, 560.0)
                Dim view As ChoiceTableView = RowBench.Descendants(Of ChoiceTableView)(bench.Root).First()
                Dim model = view.Model
                Dim lines = RowBench.Descendants(Of ChoiceTableLineBorder)(view).ToArray()
                Assert.Equal(2, lines.Length)
                AssertAutomationIds(lines(0), "class-device-power", "cell.class-device-power")
                AssertAutomationIds(lines(1), "row.device-volume-set", "cell.device-volume-set")
                AssertDiscoversAutomationIds(bench)

                Dim button = RowBench.Descendants(Of ChoiceTableCellButton)(lines(1)).
                    Single(Function(b) AutomationProperties.GetAutomationId(b) = "cell.device-volume-set.ask")
                button.SetCurrentValue(ToggleButton.IsCheckedProperty, True)
                Sta.PumpDispatcher()
                Assert.NotNull(selection)
                Assert.False(selection.IsGroup)
                Assert.Equal("internal-class", selection.GroupId)
                Assert.Equal("internal-command", selection.RowId)
                Assert.Equal("ask", selection.ColumnId)

                bench.Stack.Refresh()
                bench.Relayout(560.0)
                Assert.Same(model, view.Model)
                AssertAutomationIds(lines(0), "class-device-power", "cell.class-device-power")
                AssertAutomationIds(lines(1), "row.device-volume-set", "cell.device-volume-set")

                idSuffix = "-updated"
                bench.Stack.Refresh()
                bench.Relayout(560.0)
                Assert.Same(lines(1), RowBench.Descendants(Of ChoiceTableLineBorder)(view).Last())
                Assert.Same(button, RowBench.Descendants(Of ChoiceTableCellButton)(lines(1)).
                            Single(Function(b) AutomationProperties.GetAutomationId(b) = "cell.device-volume-set-updated.ask"))
                AssertAutomationIds(lines(0), "class-device-power-updated", "cell.class-device-power-updated")
                AssertAutomationIds(lines(1), "row.device-volume-set-updated", "cell.device-volume-set-updated")
                Assert.True(button.IsChecked)

                idSuffix = Nothing
                bench.Stack.Refresh()
                bench.Relayout(560.0)
                AssertAutomationIds(lines(0), "", "t3_table.G:internal-class")
                AssertAutomationIds(lines(1), "", "t3_table.R:internal-command")

                idSuffix = ""
                Dim rebuilt = RowBench.Show(New SettingGroup() {grp}, 560.0)
                Dim rebuiltLines = RowBench.Descendants(Of ChoiceTableLineBorder)(rebuilt.Root).ToArray()
                Assert.Equal(2, rebuiltLines.Length)
                AssertAutomationIds(rebuiltLines(0), "class-device-power", "cell.class-device-power")
                AssertAutomationIds(rebuiltLines(1), "row.device-volume-set", "cell.device-volume-set")
            End Sub)
    End Sub

    <Fact>
    Public Sub Choice_table_publishes_heading_automation_ids_across_rebind_rebuild_and_defaults()
        Sta.Run(
            Sub()
                Dim headingSuffix As String = ""
                Dim selectedColumn As String = "none"
                Dim selection As ChoiceTableSelection = Nothing
                Dim buildData As Func(Of ChoiceTableData) =
                    Function()
                        Dim cols As ChoiceTableColumn() = {
                            New ChoiceTableColumn("none", "Never", "no-access") With {
                                .AutomationId = If(headingSuffix Is Nothing, Nothing, "col-none" & headingSuffix)
                            },
                            New ChoiceTableColumn("ask", "Ask", "ask") With {
                                .AutomationId = If(headingSuffix Is Nothing, Nothing, "col-ask" & headingSuffix)
                            },
                            New ChoiceTableColumn("always", "Always", "always") With {
                                .AutomationId = If(headingSuffix Is Nothing, Nothing, "col-always" & headingSuffix)
                            }
                        }
                        Return New ChoiceTableData With {
                            .CaptionHeading = "Command",
                            .CaptionHeadingAutomationId = If(headingSuffix Is Nothing, Nothing, "col-command" & headingSuffix),
                            .Columns = cols,
                            .Groups = {
                                New ChoiceTableGroup("internal-class", "Power commands") With {
                                    .AutomationId = "class-device-power",
                                    .CellIdPrefix = "cell.class-device-power",
                                    .SelectedColumnId = "ask",
                                    .Rows = {
                                        New ChoiceTableRow("internal-command", "Volume") With {
                                            .AutomationId = "row.device-volume-set",
                                            .CellIdPrefix = "cell.device-volume-set",
                                            .SelectedColumnId = selectedColumn
                                        }
                                    }
                                }
                            }
                        }
                    End Function

                Dim grp As New SettingGroup("t3_headings", "Permissions") With {
                    .InitiallyOpen = True,
                    .DynamicRows = Function() New SettingBase() {
                        New ChoiceTableSetting("t3_table", "") With {
                            .Read = buildData,
                            .SelectCell = Function(sel)
                                              selection = sel
                                              selectedColumn = sel.ColumnId
                                              Return Task.CompletedTask
                                          End Function
                        }}
                }

                Dim bench As RowBench = RowBench.Show(New SettingGroup() {grp}, 560.0)
                Dim view As ChoiceTableView = RowBench.Descendants(Of ChoiceTableView)(bench.Root).Single()
                Dim headings = RowBench.Descendants(Of ChoiceTableHeadingText)(view).ToArray()
                Assert.Equal(4, headings.Length)
                AssertHeadingIds(headings, {"col-command", "col-none", "col-ask", "col-always"}, expectExplicit:=True)

                Dim window As New Window With {
                    .Width = 560, .Height = 600, .Left = -4000, .Top = -4000,
                    .ShowInTaskbar = False, .ShowActivated = False, .Content = bench.Root
                }
                Try
                    window.Show()
                    window.UpdateLayout()
                    Dim groupPeer = UIElementAutomationPeer.CreatePeerForElement(RowBench.Descendants(Of GroupBlock)(bench.Root).Single())
                    For Each expectedId As String In {"col-command", "col-none", "col-ask", "col-always",
                                                      "row.device-volume-set", "cell.device-volume-set.none",
                                                      "cell.device-volume-set.ask", "cell.device-volume-set.always",
                                                      "cell.class-device-power.none"}
                        Assert.True(ContainsControlId(groupPeer, expectedId), "Missing UIA id: " & expectedId)
                    Next

                    ' Selection still delivers internal column key "ask", independent of heading ID "col-ask".
                    Dim askBtn = RowBench.Descendants(Of ChoiceTableCellButton)(view).
                        Single(Function(b) AutomationProperties.GetAutomationId(b) = "cell.device-volume-set.ask")
                    askBtn.SetCurrentValue(ToggleButton.IsCheckedProperty, True)
                    Sta.PumpDispatcher()
                    Assert.NotNull(selection)
                    Assert.Equal("ask", selection.ColumnId)

                    ' Rebind updates retained heading peers in place without disturbing cell IDs.
                    headingSuffix = "-v2"
                    bench.Stack.Refresh()
                    window.UpdateLayout()
                    Sta.PumpDispatcher()
                    Dim headingsAfterRebind = RowBench.Descendants(Of ChoiceTableHeadingText)(view).ToArray()
                    Assert.Equal(4, headingsAfterRebind.Length)
                    For i As Integer = 0 To 3
                        Assert.Same(headings(i), headingsAfterRebind(i))
                    Next
                    AssertHeadingIds(headingsAfterRebind, {"col-command-v2", "col-none-v2", "col-ask-v2", "col-always-v2"}, expectExplicit:=True)
                    Assert.Equal("cell.device-volume-set.ask", AutomationProperties.GetAutomationId(askBtn))

                    ' Clearing overrides restores default heading peer behavior (empty IDs, Text control type).
                    headingSuffix = Nothing
                    bench.Stack.Refresh()
                    window.UpdateLayout()
                    Sta.PumpDispatcher()
                    AssertHeadingIds(headingsAfterRebind, {"", "", "", ""}, expectExplicit:=False)

                    ' Fresh rebuild publishes explicit heading IDs again.
                    headingSuffix = ""
                    Dim rebuilt = RowBench.Show(New SettingGroup() {grp}, 560.0)
                    window.Content = rebuilt.Root
                    window.UpdateLayout()
                    Sta.PumpDispatcher()
                    Dim rebuiltHeadings = RowBench.Descendants(Of ChoiceTableHeadingText)(rebuilt.Root).ToArray()
                    Assert.Equal(4, rebuiltHeadings.Length)
                    AssertHeadingIds(rebuiltHeadings, {"col-command", "col-none", "col-ask", "col-always"}, expectExplicit:=True)

                    ' Fresh default table (unset heading IDs) preserves default heading peer behavior.
                    headingSuffix = Nothing
                    Dim defaultTable = RowBench.Show(New SettingGroup() {grp}, 560.0)
                    window.Content = defaultTable.Root
                    window.UpdateLayout()
                    Sta.PumpDispatcher()
                    Dim defaultHeadings = RowBench.Descendants(Of ChoiceTableHeadingText)(defaultTable.Root).ToArray()
                    Assert.Equal(4, defaultHeadings.Length)
                    AssertHeadingIds(defaultHeadings, {"", "", "", ""}, expectExplicit:=False)
                Finally
                    window.Content = Nothing
                    window.Close()
                End Try
            End Sub)
    End Sub

    Private Shared Sub AssertHeadingIds(headings As ChoiceTableHeadingText(), expectedIds As String(), expectExplicit As Boolean)
        Assert.Equal(expectedIds.Length, headings.Length)
        For i As Integer = 0 To expectedIds.Length - 1
            Dim peer = UIElementAutomationPeer.CreatePeerForElement(headings(i))
            Assert.NotNull(peer)
            Assert.Equal(expectedIds(i), peer.GetAutomationId())
            Dim expectedControl As Boolean = expectExplicit OrElse (i > 0)
            Assert.Equal(expectedControl, peer.IsControlElement())
            Assert.Equal(expectedControl, peer.IsContentElement())
            Assert.Equal(If(expectExplicit, AutomationControlType.HeaderItem, AutomationControlType.Text),
                         peer.GetAutomationControlType())
        Next
    End Sub

    Private Shared Function AutomationTable(idSuffix As String, selectedColumn As String) As ChoiceTableData
        Return New ChoiceTableData With {
            .CaptionHeading = "Command",
            .Columns = StandardColumns(),
            .Groups = {
                New ChoiceTableGroup("internal-class", "Power commands") With {
                    .AutomationId = If(idSuffix Is Nothing, Nothing, "class-device-power" & idSuffix),
                    .CellIdPrefix = If(idSuffix Is Nothing, Nothing, "cell.class-device-power" & idSuffix),
                    .SelectedColumnId = "ask",
                    .Rows = {
                        New ChoiceTableRow("internal-command", "Volume") With {
                            .AutomationId = If(idSuffix Is Nothing, Nothing, "row.device-volume-set" & idSuffix),
                            .CellIdPrefix = If(idSuffix Is Nothing, Nothing, "cell.device-volume-set" & idSuffix),
                            .SelectedColumnId = selectedColumn
                        }
                    }
                }
            }
        }
    End Function

    Private Shared Sub AssertAutomationIds(line As ChoiceTableLineBorder, expectedRowId As String, expectedCellPrefix As String)
        Dim rowPeer = UIElementAutomationPeer.CreatePeerForElement(line)
        Assert.Equal(expectedRowId, rowPeer.GetAutomationId())
        Assert.Equal(expectedRowId.Length > 0, rowPeer.IsControlElement())
        Dim childIds = RadioCellIds(rowPeer).ToArray()
        Assert.Equal({expectedCellPrefix & ".none", expectedCellPrefix & ".ask", expectedCellPrefix & ".always"}, childIds)
    End Sub

    Private Shared Sub AssertDiscoversAutomationIds(bench As RowBench)
        Dim window As New Window With {
            .Width = 560, .Height = 600, .Left = -4000, .Top = -4000,
            .ShowInTaskbar = False, .ShowActivated = False, .Content = bench.Root
        }
        Try
            window.Show()
            window.UpdateLayout()
            Dim group = RowBench.Descendants(Of GroupBlock)(bench.Root).Single()
            Dim groupPeer = UIElementAutomationPeer.CreatePeerForElement(group)
            Assert.True(ContainsControlId(groupPeer, "row.device-volume-set"))
            Assert.True(ContainsControlId(groupPeer, "cell.device-volume-set.ask"))
        Finally
            window.Content = Nothing
            window.Close()
        End Try
    End Sub

    Private Shared Function ContainsControlId(peer As AutomationPeer, automationId As String) As Boolean
        If peer.IsControlElement() AndAlso String.Equals(peer.GetAutomationId(), automationId, StringComparison.Ordinal) Then Return True
        Dim children = peer.GetChildren()
        Return children IsNot Nothing AndAlso children.Any(Function(child) ContainsControlId(child, automationId))
    End Function

    Private Shared Iterator Function RadioCellIds(peer As AutomationPeer) As IEnumerable(Of String)
        Dim children = peer.GetChildren()
        If children Is Nothing Then Return
        For Each child In children
            If child.GetAutomationControlType() = AutomationControlType.RadioButton Then
                Yield child.GetAutomationId()
            Else
                For Each childId In RadioCellIds(child)
                    Yield childId
                Next
            End If
        Next
    End Function

End Class
