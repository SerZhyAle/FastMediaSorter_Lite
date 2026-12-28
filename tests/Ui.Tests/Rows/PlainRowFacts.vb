Option Strict On

Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows
Imports System.Windows.Automation
Imports System.Windows.Controls
Imports System.Windows.Media
Imports Sza.UiKit.Glyphs
Imports Sza.UiKit.Model
Imports Sza.UiKit.Rows
Imports Ui.Tests.Rows
Imports Xunit

<Trait("Kind", "UiKit")>
<Collection("UiSerial")>
Public NotInheritable Class PlainRowFacts

    <Fact>
    Public Sub Action_visibility_refreshes_the_row_and_guards_a_stale_click()
        Sta.Run(
            Sub()
                Dim visible As Boolean = True
                Dim runs As Integer = 0
                Dim command As New KitCommand("trust", "Trust",
                    Function(context)
                        runs += 1
                        Return Task.CompletedTask
                    End Function) With {.Visible = Function() visible}
                Dim setting As New ActionSetting("server.trust", "Trust the server") With {
                    .Commands = {command}, .SearchOnlyCaption = True}
                Dim scope As New RowScope(ListTestHost.EnsureHost(dark:=False, factor:=1.0), Nothing, "server")
                Dim row As New ActionRowModel(setting, scope)
                Dim strip = Assert.IsType(Of RowCommandStrip)(row.CommandBarHost)
                Dim button As Button = Assert.Single(strip.Buttons)
                Assert.True(row.IsShown)
                Assert.False(row.HasCaption)
                Assert.Equal(setting.Caption, row.AccessibleName)

                visible = False
                button.RaiseEvent(New RoutedEventArgs(Button.ClickEvent))
                Assert.Equal(0, runs)
                row.Reevaluate()
                Assert.False(row.IsShown)
                Assert.Equal(Visibility.Collapsed, button.Visibility)

                visible = True
                row.Reevaluate()
                Assert.True(row.IsShown)
                Assert.Equal(Visibility.Visible, button.Visibility)
                button.RaiseEvent(New RoutedEventArgs(Button.ClickEvent))
                Assert.Equal(1, runs)
            End Sub)
    End Sub

    <Fact>
    Public Sub Step_command_visibility_and_can_run_refresh_with_the_row()
        Sta.Run(
            Sub()
                Dim done As Boolean = False
                Dim visible As Boolean = True
                Dim canRun As Boolean = False
                Dim cmd As New KitCommand("step-act", "Enable", Function(c) Task.CompletedTask) With {
                    .Visible = Function() visible,
                    .CanRun = Function(c) canRun}
                Dim setting As New StepSetting("step.autostart", "Start at logon") With {
                    .Done = Function() done,
                    .Command = cmd}
                Dim scope As New RowScope(ListTestHost.EnsureHost(dark:=False, factor:=1.0), Nothing, "overview")
                Dim row As New StepRowModel(setting, scope)
                Dim changedProps As New List(Of String)()
                AddHandler row.PropertyChanged, Sub(s, e) changedProps.Add(e.PropertyName)

                Dim strip = Assert.IsType(Of RowCommandStrip)(row.StepCommandHost)
                Dim button As Button = Assert.Single(strip.Buttons)
                Assert.False(row.IsDone)
                Assert.False(button.IsEnabled)

                canRun = True
                row.Refresh()
                Assert.True(button.IsEnabled)

                done = True
                visible = False
                changedProps.Clear()
                row.Refresh()
                Assert.True(row.IsDone)
                Assert.Null(row.StepCommandHost)
                Assert.Contains("StepCommandHost", changedProps)

                done = False
                visible = True
                changedProps.Clear()
                row.Refresh()
                Assert.False(row.IsDone)
                Assert.NotNull(row.StepCommandHost)
                Assert.Contains("StepCommandHost", changedProps)
            End Sub)
    End Sub

    <Fact>
    Public Sub Wrapped_command_lines_keep_a_common_start_and_gap()
        Sta.Run(
            Sub()
                Dim commands = Enumerable.Range(1, 3).
                    Select(Function(i) New KitCommand(i.ToString(), "Run", Function(c) Task.CompletedTask)).ToArray()
                Dim strip As New RowCommandStrip(commands, Nothing, Nothing)
                strip.Resources("Metric.Gap") = 6.0
                For Each button In strip.Buttons
                    button.Width = 45.0
                    button.Height = 20.0
                    button.MinHeight = 0.0
                Next

                strip.Measure(New Size(100.0, Double.PositiveInfinity))
                strip.Arrange(New Rect(0.0, 0.0, 100.0, strip.DesiredSize.Height))

                Assert.Equal(New Vector(0.0, 0.0), VisualTreeHelper.GetOffset(strip.Buttons(0)))
                Assert.Equal(New Vector(51.0, 0.0), VisualTreeHelper.GetOffset(strip.Buttons(1)))
                Assert.Equal(New Vector(0.0, 26.0), VisualTreeHelper.GetOffset(strip.Buttons(2)))
            End Sub)
    End Sub

    <Fact>
    Public Sub Both_custom_row_kinds_allow_inline_layout_and_default_to_wide()
        Sta.Run(
            Sub()
                Dim scope As New RowScope(ListTestHost.EnsureHost(), Nothing, "settings")
                Dim custom As New CustomSetting("custom", "Custom")
                Dim value As New CustomValueSetting(Of String)("value", "Value")

                Assert.Equal(RowArrangement.Wide, New CustomRowModel(custom, scope).Arrangement)
                Assert.Equal(RowArrangement.Wide, New CustomValueRowModel(Of String)(value, scope).Arrangement)

                custom.Arrangement = CustomRowArrangement.Inline
                value.Arrangement = CustomRowArrangement.Inline
                Assert.Equal(RowArrangement.Stacked, New CustomRowModel(custom, scope).Arrangement)
                Assert.Equal(RowArrangement.Stacked, New CustomValueRowModel(Of String)(value, scope).Arrangement)
            End Sub)
    End Sub

    <Theory>
    <InlineData("cancel", 0)>
    <InlineData("reset", 1)>
    <InlineData(Nothing, 1)>
    Public Sub Setting_command_runs_only_after_confirmation_when_required(answerId As String, expectedRuns As Integer)
        Sta.Run(
            Sub()
                Dim session As New FixtureSession()
                Dim runs As Integer = 0
                Dim question As New QuestionDialog("q.reset", "Reset", "Reset settings?") With {
                    .Answers = {New DialogAnswer("reset", "Reset", AnswerRole.Destructive),
                                New DialogAnswer("cancel", "Cancel", AnswerRole.Cancel)}}
                Dim command As New KitCommand("reset", "Reset",
                    Function(context)
                        runs += 1
                        Return Task.CompletedTask
                    End Function) With {.Confirm = Function(context) If(answerId Is Nothing, Nothing, question)}
                If answerId IsNot Nothing Then session.QueueOutcome(answerId)
                Dim strip As New RowCommandStrip({command}, Function() New CommandContext(Nothing, Nothing, session), Nothing)
                Dim button As Button = Assert.Single(strip.Buttons)

                button.RaiseEvent(New RoutedEventArgs(Button.ClickEvent))

                Assert.Equal(expectedRuns, runs)
                If answerId Is Nothing Then
                    Assert.Empty(session.Dialogs)
                Else
                    Assert.Same(question, Assert.Single(session.Dialogs))
                End If
            End Sub)
    End Sub

    <Fact>
    Public Sub A_command_of_a_state_or_step_row_is_drawn_once()
        Sta.Run(
            Sub()
                Dim run = Function(id As String) New KitCommand(id, "Run " & id, Function(c) Task.CompletedTask)
                Dim stepCmd As KitCommand = run("step-act")
                Dim stateCmd As KitCommand = run("state-act")
                Dim repairCmd As KitCommand = run("state-repair")
                Dim bothCmd As KitCommand = run("state-both")

                Dim grp As New SettingGroup("g2", "Commands") With {
                    .InitiallyOpen = True,
                    .Rows = New SettingBase() {
                        New StepSetting("stp", "Step") With {.Done = Function() False, .Command = stepCmd},
                        New StateSetting("st_cmd", "Declared") With {
                            .State = Function() Availability.Ready, .Command = stateCmd},
                        New StateSetting("st_rep", "Repair") With {
                            .State = Function() Availability.Broken("Down", repairCmd)},
                        New StateSetting("st_same", "Both") With {
                            .State = Function() Availability.Broken("Down", bothCmd), .Command = bothCmd}
                    }
                }

                Dim bench As RowBench = RowBench.Show(New SettingGroup() {grp}, 744.0)
                Sta.PumpDispatcher()

                For Each pair In {("stp", "Run step-act"), ("st_cmd", "Run state-act"),
                                  ("st_rep", "Run state-repair"), ("st_same", "Run state-both")}
                    Dim buttons = ShownButtons(bench.FindSettingRow(pair.Item1)).
                        Where(Function(b) AutomationProperties.GetName(b) = pair.Item2).ToList()
                    Assert.True(buttons.Count = 1, pair.Item1 & ": " & buttons.Count.ToString() & " buttons")
                Next
            End Sub)
    End Sub

    Private Shared Iterator Function ShownButtons(root As DependencyObject) As IEnumerable(Of Button)
        For i As Integer = 0 To VisualTreeHelper.GetChildrenCount(root) - 1
            Dim child As DependencyObject = VisualTreeHelper.GetChild(root, i)
            Dim element = TryCast(child, UIElement)
            If element IsNot Nothing AndAlso element.Visibility <> Visibility.Visible Then Continue For
            Dim button = TryCast(child, Button)
            If button IsNot Nothing Then Yield button
            For Each inner As Button In ShownButtons(child)
                Yield inner
            Next
        Next
    End Function

    <Fact>
    Public Sub Info_state_step_action_link_custom_and_custom_value_rows_work()
        Sta.Run(
            Sub()
                Dim computeCalls As Integer = 0
                Dim repairCmd As New KitCommand("rep", "Repair", Function(c) Task.CompletedTask)
                Dim c1 As New KitCommand("a1", "One", Function(c) Task.CompletedTask)
                Dim c2 As New KitCommand("a2", "Two", Function(c) Task.CompletedTask)
                Dim c3 As New KitCommand("a3", "Three", Function(c) Task.CompletedTask)
                Dim customVal As Integer = 10
                Dim customSlot As IValueSlot(Of Integer) = Nothing

                Dim grp As New SettingGroup("g1", "Plain") With {
                    .InitiallyOpen = True,
                    .Rows = New SettingBase() {
                        New InfoSetting("inf", "Status info") With {
                            .Value = Function() "Initial",
                            .Compute = Function(ct)
                                           Interlocked.Increment(computeCalls)
                                           Return Task.FromResult("Computed")
                                       End Function
                        },
                        New InfoSetting("inf_err", "Failing info") With {
                            .Value = Function() "Keep me",
                            .Compute = Function(ct) Task.FromException(Of String)(New InvalidOperationException("boom"))
                        },
                        New StateSetting("st1", "Worker") With {
                            .State = Function() Availability.Broken("Down", repairCmd),
                            .TargetPage = "hosting",
                            .TargetRow = "service_status"
                        },
                        New StepSetting("stp1", "Step one") With {
                            .Done = Function() True,
                            .Optional = True
                        },
                        New ActionSetting("act1", "Tools") With {
                            .Commands = New KitCommand() {c1, c2, c3},
                            .MenuCaption = "More tools"
                        },
                        New LinkSetting("lnk1", "Go to audio") With {
                            .TargetPage = "audio",
                            .TargetRow = "vol"
                        },
                        New CustomSetting("cst_bad", "Bad custom") With {
                            .Create = Function() As FrameworkElement
                                          Throw New InvalidOperationException("broken control")
                                      End Function
                        },
                        New CustomValueSetting(Of Integer)("cst_val", "Custom value") With {
                            .Read = Function() customVal,
                            .Write = Sub(v) customVal = v,
                            .Validate = Function(v) If(v < 0, "Negative", Nothing),
                            .Create = Function(slot)
                                          customSlot = slot
                                          Return New TextBlock With {.Text = slot.Value.ToString()}
                                      End Function
                        }
                    }
                }

                Dim bench As RowBench = RowBench.Show(New SettingGroup() {grp}, 744.0)

                ' Info shows Value() at once; 3 Reevaluate calls coalesce to 1 Compute
                Dim inf As InfoRowModel = DirectCast(bench.Groups(0).Find("inf"), InfoRowModel)
                Assert.Equal("Initial", inf.Text)
                ' A first (cold) show can outlast the 250 ms wait, so the row's own first compute may already
                ' have started: let it settle and count from there.
                Thread.Sleep(350)
                Sta.PumpDispatcher()
                Thread.Sleep(50)
                Sta.PumpDispatcher()
                Dim settledCalls As Integer = computeCalls
                inf.Reevaluate()
                inf.Reevaluate()
                inf.Reevaluate()
                Thread.Sleep(350)
                Sta.PumpDispatcher()
                Thread.Sleep(50)
                Sta.PumpDispatcher()
                Assert.Equal(settledCalls + 1, computeCalls)
                Assert.Equal("Computed", inf.Text)

                ' Throwing Compute leaves old text
                Dim infErr As InfoRowModel = DirectCast(bench.Groups(0).Find("inf_err"), InfoRowModel)
                Assert.Equal("Keep me", infErr.Text)

                ' State broken has status.error mark, offers Repair, and Follow navigates
                Dim st As StateRowModel = DirectCast(bench.Groups(0).Find("st1"), StateRowModel)
                Assert.Equal("status.error", st.Mark)
                Assert.Same(repairCmd, st.Repair)
                st.Follow()
                Assert.Single(bench.Session.Navigations)
                Assert.Equal("hosting", bench.Session.Navigations(0).Item1)
                Assert.Equal("service_status", bench.Session.Navigations(0).Item2)

                ' Step done & optional
                Dim stp As StepRowModel = DirectCast(bench.Groups(0).Find("stp1"), StepRowModel)
                Assert.True(stp.IsDone)
                Assert.True(stp.IsOptional)

                ' Action has 3 commands
                Dim act As ActionRowModel = DirectCast(bench.Groups(0).Find("act1"), ActionRowModel)
                Assert.Equal(3, act.Commands.Count)

                ' Link hides PART_Caption
                Dim linkRow As SettingRow = bench.FindSettingRow("lnk1")
                Dim cap = TryCast(linkRow.Template.FindName("PART_Caption", linkRow), TextBlock)
                Assert.NotNull(cap)
                Assert.Equal(Visibility.Collapsed, cap.Visibility)

                ' Throwing CustomSetting refuses with CommandFailed and leaves Element Nothing
                Dim cstBad As CustomRowModel = DirectCast(bench.Groups(0).Find("cst_bad"), CustomRowModel)
                Assert.Null(cstBad.Element)
                Assert.Equal(bench.Host.Strings.CommandFailed, cstBad.StateText)

                ' CustomValueSetting slot Commit runs Validate then Write
                Assert.NotNull(customSlot)
                Assert.Equal(10, customSlot.Value)
                customSlot.Commit(-5)
                Assert.Equal(10, customVal)
                customSlot.Commit(25)
                Assert.Equal(25, customVal)
            End Sub)
    End Sub

    <Theory>
    <InlineData("ar")>
    <InlineData("ur")>
    Public Sub Info_ltr_value_keeps_left_to_right_flow_and_order_in_rtl(language As String)
        Sta.Run(
            Sub()
                Dim sampleText As String = "Copyright (c) 2025 Serhii Zhyhunenko (SZA)" & Environment.NewLine &
                                           "Permission is hereby granted, free of charge."
                Dim grp As New SettingGroup("g_ltr", "Info") With {
                    .InitiallyOpen = True,
                    .Rows = New SettingBase() {
                        New InfoSetting("inf_ltr", "Licence") With {
                            .Value = Function() sampleText,
                            .LtrValue = True
                        },
                        New InfoSetting("inf_rtl", "Other") With {
                            .Value = Function() sampleText
                        }
                    }
                }

                Dim bench As RowBench = RowBench.Show(New SettingGroup() {grp}, 744.0, rtl:=True, cultureName:=language)

                Dim ltrModel As InfoRowModel = DirectCast(bench.Groups(0).Find("inf_ltr"), InfoRowModel)
                Dim rtlModel As InfoRowModel = DirectCast(bench.Groups(0).Find("inf_rtl"), InfoRowModel)
                Assert.True(ltrModel.LtrValue)
                Assert.False(rtlModel.LtrValue)

                Dim ltrBox As TextBox = Assert.IsType(Of TextBox)(bench.Editor("inf_ltr"))
                Dim rtlBox As TextBox = Assert.IsType(Of TextBox)(bench.Editor("inf_rtl"))
                Assert.Equal(FlowDirection.LeftToRight, ltrBox.FlowDirection)
                Assert.Equal(FlowDirection.RightToLeft, rtlBox.FlowDirection)

                Dim ltrRow As SettingRow = bench.FindSettingRow("inf_ltr")
                Dim ltrRich As RichTextBox = RowBench.Descendants(Of RichTextBox)(ltrRow).FirstOrDefault()
                Assert.NotNull(ltrRich)
                Assert.Equal(FlowDirection.LeftToRight, ltrRich.FlowDirection)

                Dim cIdx As Integer = 0
                Dim parenIdx As Integer = sampleText.IndexOf("(SZA)", StringComparison.Ordinal) + 4
                Dim pIdx As Integer = sampleText.IndexOf("Permission", StringComparison.Ordinal)
                Dim dotIdx As Integer = sampleText.Length - 1

                Dim ltrStart1 As Double = ScreenX(ltrBox, bench.Root, cIdx)
                Dim ltrEnd1 As Double = ScreenX(ltrBox, bench.Root, parenIdx)
                Dim ltrStart2 As Double = ScreenX(ltrBox, bench.Root, pIdx)
                Dim ltrEnd2 As Double = ScreenX(ltrBox, bench.Root, dotIdx)
                Assert.True(ltrEnd1 > ltrStart1, $"line 1 not LTR: start={ltrStart1}, end={ltrEnd1}")
                Assert.True(ltrEnd2 > ltrStart2, $"line 2 not LTR: start={ltrStart2}, end={ltrEnd2}")

                ' Control: without LtrValue, RTL layout reorders trailing punctuation to the left.
                Dim rtlStart1 As Double = ScreenX(rtlBox, bench.Root, cIdx)
                Dim rtlEnd1 As Double = ScreenX(rtlBox, bench.Root, parenIdx)
                Dim rtlStart2 As Double = ScreenX(rtlBox, bench.Root, pIdx)
                Dim rtlEnd2 As Double = ScreenX(rtlBox, bench.Root, dotIdx)
                Assert.True(rtlEnd1 <= rtlStart1, $"control line 1 unexpectedly ordered: start={rtlStart1}, end={rtlEnd1}")
                Assert.True(rtlEnd2 <= rtlStart2, $"control line 2 unexpectedly ordered: start={rtlStart2}, end={rtlEnd2}")
            End Sub)
    End Sub

    Private Shared Function ScreenX(box As TextBox, rtlRoot As FrameworkElement, charIndex As Integer) As Double
        Dim r As Rect = box.GetRectFromCharacterIndex(charIndex, False)
        Dim pt As Point = box.TransformToAncestor(rtlRoot).Transform(New Point(r.X, r.Y))
        Return rtlRoot.ActualWidth - pt.X
    End Function

    <Theory>
    <InlineData(1200.0, False, "ru")>
    <InlineData(1920.0, False, "ru")>
    <InlineData(1200.0, True, "ar")>
    <InlineData(1920.0, True, "ar")>
    Public Sub Wide_rows_align_to_reading_edge_and_empty_caption_state_row_uses_single_gap(width As Double, rtl As Boolean, cultureName As String)
        Sta.Run(
            Sub()
                Dim fixCmd As New KitCommand("fix_cmd", "Fix", Function(c) Task.CompletedTask)
                Dim stepCmd As New KitCommand("step_cmd", "Run", Function(c) Task.CompletedTask)
                Dim qrBox As New Border With {.Width = 200, .Height = 200}

                Dim grp As New SettingGroup("g_wide", "Wide alignment") With {
                    .InitiallyOpen = True,
                    .Rows = New SettingBase() {
                        New InfoSetting("inf_ref", "Reference") With {.Value = Function() "Neighbor"},
                        New StateSetting("st_cap", "Worker") With {
                            .Description = "Status description",
                            .State = Function() Availability.Ready,
                            .Text = Function() "Running",
                            .Command = fixCmd
                        },
                        New StateSetting("st_nocap", "") With {
                            .State = Function() Availability.Ready,
                            .Text = Function() "Only words"
                        },
                        New StepSetting("stp_row", "First step") With {
                            .Done = Function() True,
                            .Command = stepCmd
                        },
                        New CustomValueSetting(Of String)("cst_row", "QR") With {
                            .Read = Function() "qr",
                            .Create = Function(slot) qrBox
                        }
                    }
                }

                Dim bench As RowBench = RowBench.Show(New SettingGroup() {grp}, width, rtl:=rtl, cultureName:=cultureName)
                Dim screenAxes As New Grid With {.FlowDirection = FlowDirection.LeftToRight}
                screenAxes.Children.Add(bench.Root)
                RowBench.LayoutElement(screenAxes, width, 2000.0)

                Dim panel As FlowRowsPanel = RowBench.Descendants(Of FlowRowsPanel)(bench.Root).First()
                Dim refRow As SettingRow = bench.FindSettingRow("inf_ref")
                Dim refStart As Double = ReadingStartX(refRow, screenAxes, rtl)
                Dim panelStart As Double = ReadingStartX(panel, screenAxes, rtl)
                Assert.True(Math.Abs(refStart - panelStart) <= 0.5, $"Reference start {refStart} != panel start {panelStart}")

                For Each id As String In {"st_cap", "st_nocap", "stp_row", "cst_row"}
                    Dim row As SettingRow = bench.FindSettingRow(id)
                    Dim rowStart As Double = ReadingStartX(row, screenAxes, rtl)
                    Assert.True(Math.Abs(rowStart - refStart) <= 0.5, $"{id} start {rowStart} != ref start {refStart}")
                    Assert.True(Math.Abs(row.ActualWidth - panel.ActualWidth) <= 0.5, $"{id} width {row.ActualWidth} != panel width {panel.ActualWidth}")
                Next

                Dim stCapRow As SettingRow = bench.FindSettingRow("st_cap")
                Dim stCapDesc = TryCast(stCapRow.Template.FindName("PART_Description", stCapRow), TextBlock)
                Assert.NotNull(stCapDesc)
                Assert.True(Math.Abs(ReadingStartX(stCapDesc, screenAxes, rtl) - refStart) <= 0.5)

                Dim stNoCapRow As SettingRow = bench.FindSettingRow("st_nocap")
                Dim noCapEditor As DependencyObject = TryCast(stNoCapRow.Template.FindName("PART_Editor", stNoCapRow), DependencyObject)
                Assert.NotNull(noCapEditor)
                Dim noCapMark As KitGlyph = RowBench.Descendants(Of KitGlyph)(noCapEditor).First()
                Dim noCapWords As TextBlock = RowBench.Descendants(Of TextBlock)(noCapEditor).
                    Single(Function(tb) tb.Visibility = Visibility.Visible AndAlso Sza.UiKit.Host.KitBidi.ShownText(tb) = "Only words")

                Dim markStart As Double = ReadingStartX(noCapMark, screenAxes, rtl)
                Assert.True(Math.Abs(markStart - refStart) <= 0.5, $"st_nocap mark start {markStart} != ref {refStart}")
                Dim markEnd As Double = ReadingEndX(noCapMark, screenAxes, rtl)
                Dim wordsStart As Double = ReadingStartX(noCapWords, screenAxes, rtl)
                Dim expectedGap As Double = bench.Host.Metrics().Gap
                Assert.True(Math.Abs((wordsStart - markEnd) - expectedGap) <= 0.5,
                            $"Expected single gap {expectedGap}, got {wordsStart - markEnd}")

                Dim cstRow As SettingRow = bench.FindSettingRow("cst_row")
                Dim cstCaption = TryCast(cstRow.Template.FindName("PART_Caption", cstRow), TextBlock)
                Assert.NotNull(cstCaption)
                Assert.True(Math.Abs(ReadingStartX(cstCaption, screenAxes, rtl) - refStart) <= 0.5)
                Assert.True(Math.Abs(ReadingStartX(qrBox, screenAxes, rtl) - refStart) <= 0.5)
            End Sub)
    End Sub

    <Fact>
    Public Sub Row_frame_command_refreshes_enabled_state_on_row_refresh()
        Sta.Run(
            Sub()
                Dim canZoom As Boolean = False
                Dim zoomCmd As New KitCommand("qr.zoom", "Zoom", Function(c) Task.CompletedTask) With {
                    .CanRun = Function(c) canZoom}
                Dim grp As New SettingGroup("g_qr", "QR") With {
                    .InitiallyOpen = True,
                    .Rows = New SettingBase() {
                        New CustomValueSetting(Of String)("qr.row", "QR code") With {
                            .Read = Function() If(canZoom, "ready", ""),
                            .Create = Function(slot) New TextBlock With {.Text = "QR"},
                            .Command = zoomCmd}
                    }
                }

                Dim bench As RowBench = RowBench.Show(New SettingGroup() {grp}, 744.0)
                Sta.PumpDispatcher()

                Dim row As SettingRow = bench.FindSettingRow("qr.row")
                Dim host As ContentPresenter = TryCast(row.Template.FindName("PART_RowCommand", row), ContentPresenter)
                Assert.NotNull(host)
                Dim strip As RowCommandStrip = TryCast(host.Content, RowCommandStrip)
                Assert.NotNull(strip)
                Dim btn As Button = Assert.Single(strip.Buttons)
                Assert.False(btn.IsEnabled)

                canZoom = True
                bench.Stack.Refresh()
                Assert.True(btn.IsEnabled)

                canZoom = False
                bench.Stack.Refresh()
                Assert.False(btn.IsEnabled)
            End Sub)
    End Sub

    <Theory>
    <InlineData(False, "en")>
    <InlineData(True, "ar")>
    Public Sub Unlabeled_info_row_spans_full_width_and_collapses_caption_column(rtl As Boolean, cultureName As String)
        Sta.Run(
            Sub()
                Dim grp As New SettingGroup("g_unlabeled", "Server") With {
                    .InitiallyOpen = True,
                    .Rows = New SettingBase() {
                        New InfoSetting("intro", String.Empty) With {
                            .Value = Function() "Paste the connection string the server's operator gave you, or type the server's address."
                        },
                        New TextSetting("addr", "Connection string or server address") With {
                            .Read = Function() String.Empty
                        }
                    }
                }

                Dim bench As RowBench = RowBench.Show(New SettingGroup() {grp}, 520.0, rtl:=rtl, cultureName:=cultureName)
                Dim screenAxes As New Grid With {.FlowDirection = FlowDirection.LeftToRight}
                screenAxes.Children.Add(bench.Root)
                RowBench.LayoutElement(screenAxes, 520.0, 600.0)

                Dim introRow As SettingRow = bench.FindSettingRow("intro")
                Dim addrRow As SettingRow = bench.FindSettingRow("addr")
                Assert.False(introRow.Model.HasCaption)
                Assert.True(addrRow.Model.HasCaption)

                Dim introCap = TryCast(introRow.Template.FindName("PART_Caption", introRow), TextBlock)
                Dim introGap = TryCast(introRow.Template.FindName("PART_CaptionGap", introRow), Border)
                Dim introLine = TryCast(introRow.Template.FindName("PART_EditorLine", introRow), UIElement)
                Assert.NotNull(introCap)
                Assert.NotNull(introGap)
                Assert.NotNull(introLine)
                Assert.Equal(Visibility.Collapsed, introCap.Visibility)
                Assert.Equal(Visibility.Collapsed, introGap.Visibility)
                Assert.Equal(0, Grid.GetColumn(introLine))
                Assert.Equal(3, Grid.GetColumnSpan(introLine))

                Dim addrCap = TryCast(addrRow.Template.FindName("PART_Caption", addrRow), TextBlock)
                Dim addrLine = TryCast(addrRow.Template.FindName("PART_EditorLine", addrRow), UIElement)
                Assert.NotNull(addrCap)
                Assert.NotNull(addrLine)
                Assert.Equal(Visibility.Visible, addrCap.Visibility)
                Assert.Equal(2, Grid.GetColumn(addrLine))

                Dim introEditor = TryCast(bench.Editor("intro"), FrameworkElement)
                Assert.NotNull(introEditor)
                Dim introStart As Double = ReadingStartX(introEditor, screenAxes, rtl)
                Dim captionStart As Double = ReadingStartX(addrCap, screenAxes, rtl)
                Assert.True(Math.Abs(introStart - captionStart) <= 1.0,
                            $"Unlabeled info start {introStart} differed from caption start {captionStart}")
            End Sub)
    End Sub

    <Fact>
    Public Sub List_search_only_caption_hides_row_caption_while_preserving_accessible_name()
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost(dark:=False, factor:=1.0)
                Dim scope As New RowScope(host, Nothing, "preview")
                Dim spec As New ListSpec(Of String)("items", Function(s) s, Function(ct) Task.FromResult(Of IReadOnlyList(Of String))(Array.Empty(Of String)())) With {
                    .Columns = New ListColumn(Of String)() {
                        New ListColumn(Of String)("name", "Files", Function(s) s)}}

                Dim hiddenSetting As New ListSetting("preview-list", "Files") With {
                    .List = spec,
                    .SearchOnlyCaption = True}
                Dim hiddenRow As New ListRowModel(hiddenSetting, scope)
                Assert.False(hiddenRow.HasCaption)
                Assert.Equal("Files", hiddenRow.PlainCaption)
                Assert.NotNull(hiddenRow.Element)
                Assert.Equal("Files", AutomationProperties.GetName(hiddenRow.Control))

                Dim visibleSetting As New ListSetting("visible-list", "Files") With {
                    .List = spec}
                Dim visibleRow As New ListRowModel(visibleSetting, scope)
                Assert.True(visibleRow.HasCaption)
                Assert.Equal("Files", visibleRow.PlainCaption)
            End Sub)
    End Sub

    ' The screen box of an element, not its local origin: a glyph is never mirrored, so in a right-to-left line its
    ' own origin sits at its reading end.
    Private Shared Function ScreenBox(el As FrameworkElement, screenAxes As FrameworkElement) As Rect
        Return el.TransformToVisual(screenAxes).TransformBounds(New Rect(0.0, 0.0, el.ActualWidth, el.ActualHeight))
    End Function

    Private Shared Function ReadingStartX(el As FrameworkElement, screenAxes As FrameworkElement, rtl As Boolean) As Double
        Dim box As Rect = ScreenBox(el, screenAxes)
        Return If(rtl, screenAxes.ActualWidth - box.Right, box.Left)
    End Function

    Private Shared Function ReadingEndX(el As FrameworkElement, screenAxes As FrameworkElement, rtl As Boolean) As Double
        Dim box As Rect = ScreenBox(el, screenAxes)
        Return If(rtl, screenAxes.ActualWidth - box.Left, box.Right)
    End Function

End Class
