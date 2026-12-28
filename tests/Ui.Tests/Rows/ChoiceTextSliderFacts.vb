Option Strict On

Imports System.Globalization
Imports System.Threading.Tasks
Imports System.Windows
Imports System.Windows.Automation
Imports System.Windows.Automation.Peers
Imports System.Windows.Automation.Provider
Imports System.Windows.Controls
Imports System.Windows.Controls.Primitives
Imports System.Windows.Input
Imports Sza.UiKit.Dialogs
Imports Sza.UiKit.Host
Imports Sza.UiKit.Lists
Imports Sza.UiKit.Model
Imports Sza.UiKit.Rows
Imports Ui.Tests.Fixtures
Imports Ui.Tests.Rows
Imports Xunit

<Trait("Kind", "UiKit")>
<Collection("UiSerial")>
Public NotInheritable Class ChoiceTextSliderFacts

    <Fact>
    Public Sub Text_commits_on_enter_and_focus_loss_reverts_refused_and_honours_ltr_and_name()
        Sta.Run(
            Sub()
                Dim textVal As String = "initial"
                Dim writes As Integer = 0
                Dim ltrVal As String = "C:\path"

                Dim grp As New SettingGroup("g1", "Text") With {
                    .InitiallyOpen = True,
                    .Rows = New SettingBase() {
                        New TextSetting("t1", "Save &name") With {
                            .Read = Function() textVal,
                            .Write = Sub(v)
                                         writes += 1
                                         textVal = v
                                     End Sub,
                            .Validate = Function(v) If(v = "bad", "Not allowed", Nothing)
                        },
                        New TextSetting("t_ltr", "Address") With {
                            .LtrValue = True,
                            .Read = Function() ltrVal,
                            .Write = Sub(v) ltrVal = v
                        }
                    }
                }

                Dim bench As RowBench = RowBench.Show(New SettingGroup() {grp}, 744.0, rtl:=True, cultureName:="ar")
                Dim rowModel As TextRowModel = DirectCast(bench.Groups(0).Find("t1"), TextRowModel)

                ' Typing does not call Write
                rowModel.Text = "typed"
                Assert.Equal(0, writes)
                Assert.True(rowModel.IsEditing)

                ' Refresh does not overwrite uncommitted edit
                textVal = "external"
                rowModel.Refresh()
                Assert.Equal("typed", rowModel.Text)

                ' Esc restores stored text and calls no Write
                rowModel.CancelEdit()
                Assert.Equal("external", rowModel.Text)
                Assert.Equal(0, writes)
                Assert.False(rowModel.IsEditing)

                ' Commit on Enter
                rowModel.Text = "saved"
                rowModel.CommitEdit()
                Assert.Equal(1, writes)
                Assert.Equal("saved", textVal)

                ' Refused commit keeps text while editing, CancelEdit on focus loss reverts & clears message
                rowModel.Text = "bad"
                rowModel.CommitEdit()
                Assert.Equal(1, writes)
                Assert.Equal("bad", rowModel.Text)
                Assert.Equal("Not allowed", rowModel.StateText)
                Assert.True(rowModel.IsEditing)

                rowModel.CancelEdit()
                Assert.Equal("saved", rowModel.Text)
                Assert.Null(rowModel.StateText)

                ' LTR island inside RTL bench + PlainCaption accessible name
                Dim ltrBox = TryCast(bench.Editor("t_ltr"), TextBox)
                Assert.NotNull(ltrBox)
                Assert.Equal(FlowDirection.LeftToRight, ltrBox.FlowDirection)

                Dim nameBox = TryCast(bench.Editor("t1"), TextBox)
                Assert.NotNull(nameBox)
                Assert.Equal("Save name", AutomationProperties.GetName(nameBox))
            End Sub)
    End Sub

    <Fact>
    Public Sub Choice_radio_and_slider_follow_choice_membership_and_clamping()
        Sta.Run(
            Sub()
                Dim choiceList As New List(Of ChoiceItem) From {
                    New ChoiceItem("a", "Alpha"),
                    New ChoiceItem("b", "Beta")
                }
                Dim choiceVal As String = "a"
                Dim choiceWrites As Integer = 0
                Dim radioVal As String = "r1"
                Dim sliderVal As Integer = 50
                Dim sliderWrites As Integer = 0

                Dim grp As New SettingGroup("g2", "Choices") With {
                    .InitiallyOpen = True,
                    .Rows = New SettingBase() {
                        New ChoiceSetting("c1", "Mode") With {
                            .Choices = Function() choiceList.ToArray(),
                            .Read = Function() choiceVal,
                            .Write = Sub(v)
                                         choiceWrites += 1
                                         choiceVal = v
                                     End Sub
                        },
                        New ChoiceSetting("c_unknown", "Unknown") With {
                            .Choices = Function() choiceList.ToArray(),
                            .Read = Function() "missing",
                            .Write = Sub(v)
                                     End Sub
                        },
                        New ChoiceSetting("r1", "Radio") With {
                            .Style = ChoiceStyle.Radio,
                            .Choices = Function() New ChoiceItem() {
                                New ChoiceItem("r1", "One"),
                                New ChoiceItem("r2", "Two"),
                                New ChoiceItem("r3", "Three")
                            },
                            .Read = Function() radioVal,
                            .Write = Sub(v) radioVal = v
                        },
                        New SliderSetting("s1", "Opacity") With {
                            .Minimum = 0,
                            .Maximum = 100,
                            .Read = Function() sliderVal,
                            .Write = Sub(v)
                                         sliderWrites += 1
                                         sliderVal = v
                                     End Sub
                        },
                        New SliderSetting("s_live", "Scale") With {
                            .Minimum = 30,
                            .Maximum = 300,
                            .Live = True,
                            .Read = Function() sliderVal,
                            .Write = Sub(v)
                                         sliderWrites += 1
                                         sliderVal = v
                                     End Sub
                        }
                    }
                }

                Dim bench As RowBench = RowBench.Show(New SettingGroup() {grp}, 744.0)
                Dim cm As ChoiceRowModel = DirectCast(bench.Groups(0).Find("c1"), ChoiceRowModel)

                ' Setting unknown id commits nothing
                cm.SelectedId = "not_in_list"
                Assert.Equal(0, choiceWrites)
                Assert.Equal("a", cm.SelectedId)

                ' Choosing valid item commits
                cm.SelectedId = "b"
                Assert.Equal(1, choiceWrites)
                Assert.Equal("b", choiceVal)

                ' Growing Choices() keeps existing ChoiceItem instances
                Dim firstItem As ChoiceItem = cm.Items(0)
                choiceList.Add(New ChoiceItem("c", "Gamma"))
                cm.Refresh()
                Assert.Equal(3, cm.Items.Count)
                Assert.Same(firstItem, cm.Items(0))

                ' Unknown stored id selects nothing and throws nothing
                Dim unk As ChoiceRowModel = DirectCast(bench.Groups(0).Find("c_unknown"), ChoiceRowModel)
                Assert.Null(unk.SelectedId)

                ' Radio row has 3 RadioButtons
                Dim srRadio As SettingRow = bench.FindSettingRow("r1")
                Dim radios = RowBench.Descendants(Of RadioButton)(srRadio).ToList()
                Assert.Equal(3, radios.Count)

                ' Slider clamps 150 to 100 and commits once on release
                Dim sm As SliderRowModel = DirectCast(bench.Groups(0).Find("s1"), SliderRowModel)
                sm.Position = 150
                Assert.Equal(0, sliderWrites)
                sm.CommitEdit()
                Assert.Equal(1, sliderWrites)
                Assert.Equal(100, sliderVal)

                ' Live slider commits immediately during Position change and does not double-commit on release
                Dim liveSm As SliderRowModel = DirectCast(bench.Groups(0).Find("s_live"), SliderRowModel)
                liveSm.Position = 210
                Assert.Equal(2, sliderWrites)
                Assert.Equal(210, sliderVal)
                Assert.False(liveSm.IsEditing)
                liveSm.CommitEdit()
                Assert.Equal(2, sliderWrites)
            End Sub)
    End Sub

    <Fact>
    Public Sub Non_live_slider_commits_on_track_uia_wheel_and_focus_loss_without_drag_spam()
        Sta.Run(
            Sub()
                Dim stored As Integer = 50
                Dim writes As New List(Of Integer)()
                Dim rejectNext As Boolean = False

                Dim grp As New SettingGroup("g_nonlive_sld", "Non-live") With {
                    .InitiallyOpen = True,
                    .Rows = New SettingBase() {
                        New SliderSetting("s_nl", "Opacity") With {
                            .Minimum = 0,
                            .Maximum = 100,
                            .TickEvery = 10,
                            .Live = False,
                            .Read = Function() stored,
                            .Write = Sub(v)
                                         writes.Add(v)
                                         stored = v
                                     End Sub,
                            .Validate = Function(v) If(rejectNext AndAlso v = 90, "Blocked", Nothing)
                        }
                    }
                }

                Dim bench As RowBench = RowBench.Show(New SettingGroup() {grp}, 744.0)
                Dim win = ListTestHost.ShowElement(bench.Root, 760.0, 400.0)
                Try
                    ListTestHost.Pump(win.Dispatcher)
                    Dim model As SliderRowModel = DirectCast(bench.Groups(0).Find("s_nl"), SliderRowModel)
                    Dim sld As Slider = RowBench.Descendants(Of Slider)(bench.FindSettingRow("s_nl")).First()
                    Dim thumb As Thumb = TryCast(sld.Template.FindName("PART_Thumb", sld), Thumb)
                    Assert.NotNull(thumb)

                    ' External Refresh() must not echo a Write back.
                    stored = 40
                    model.Refresh()
                    ListTestHost.Pump(win.Dispatcher)
                    Assert.Empty(writes)
                    Assert.Equal(40.0, sld.Value)

                    ' Setting model.Position directly while loaded must wait for CommitEdit().
                    model.Position = 45
                    ListTestHost.Pump(win.Dispatcher)
                    Assert.Empty(writes)
                    Assert.True(model.IsEditing)
                    model.CancelEdit()
                    ListTestHost.Pump(win.Dispatcher)
                    Assert.Empty(writes)
                    Assert.Equal(40.0, sld.Value)

                    ' Track commands commit once per execution on a non-live slider.
                    Slider.IncreaseLarge.Execute(Nothing, sld)
                    ListTestHost.Pump(win.Dispatcher)
                    Assert.Equal(New Integer() {50}, writes.ToArray())
                    Assert.Equal(50, stored)
                    Slider.DecreaseLarge.Execute(Nothing, sld)
                    ListTestHost.Pump(win.Dispatcher)
                    Assert.Equal(New Integer() {50, 40}, writes.ToArray())
                    Assert.Equal(40, stored)

                    ' UIA RangeValuePattern.SetValue commits immediately once.
                    Dim peer = UIElementAutomationPeer.CreatePeerForElement(sld)
                    Assert.NotNull(peer)
                    Dim range = TryCast(peer.GetPattern(PatternInterface.RangeValue), IRangeValueProvider)
                    Assert.NotNull(range)
                    range.SetValue(75)
                    ListTestHost.Pump(win.Dispatcher)
                    Assert.Equal(New Integer() {50, 40, 75}, writes.ToArray())
                    Assert.Equal(75, stored)

                    ' Mouse wheel handler changing Value commits once.
                    Dim wheelHandler As MouseWheelEventHandler = Sub(s, e)
                                                                     sld.Value = Math.Min(sld.Maximum, sld.Value + 5)
                                                                     e.Handled = True
                                                                 End Sub
                    sld.AddHandler(UIElement.MouseWheelEvent, wheelHandler)
                    Try
                        sld.RaiseEvent(New MouseWheelEventArgs(Mouse.PrimaryDevice, 0, 120) With {
                            .RoutedEvent = UIElement.MouseWheelEvent
                        })
                        ListTestHost.Pump(win.Dispatcher)
                    Finally
                        sld.RemoveHandler(UIElement.MouseWheelEvent, wheelHandler)
                    End Try
                    Assert.Equal(New Integer() {50, 40, 75, 80}, writes.ToArray())
                    Assert.Equal(80, stored)

                    ' Active thumb drag does not spam writes; commits once on DragCompleted.
                    Dim dragStart As New DragStartedEventArgs(0, 0) With {.RoutedEvent = Thumb.DragStartedEvent}
                    thumb.RaiseEvent(dragStart)
                    sld.Value = 60
                    sld.Value = 65
                    sld.Value = 70
                    ListTestHost.Pump(win.Dispatcher)
                    Assert.Equal(4, writes.Count)
                    Assert.Equal(80, stored)
                    thumb.RaiseEvent(New DragCompletedEventArgs(0, 0, False) With {.RoutedEvent = Thumb.DragCompletedEvent})
                    ListTestHost.Pump(win.Dispatcher)
                    Assert.Equal(New Integer() {50, 40, 75, 80, 70}, writes.ToArray())
                    Assert.Equal(70, stored)

                    ' Escape during drag cancels cleanly and DragCompleted writes nothing.
                    thumb.RaiseEvent(New DragStartedEventArgs(0, 0) With {.RoutedEvent = Thumb.DragStartedEvent})
                    sld.Value = 55
                    ListTestHost.Pump(win.Dispatcher)
                    sld.RaiseEvent(New KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(sld), 0, Key.Escape) With {
                        .RoutedEvent = Keyboard.PreviewKeyDownEvent
                    })
                    thumb.RaiseEvent(New DragCompletedEventArgs(0, 0, True) With {.RoutedEvent = Thumb.DragCompletedEvent})
                    ListTestHost.Pump(win.Dispatcher)
                    Assert.Equal(5, writes.Count)
                    Assert.Equal(70, stored)
                    Assert.Equal(70.0, sld.Value)

                    ' Held navigation key batches repeats and commits once on PreviewKeyUp.
                    sld.RaiseEvent(New KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(sld), 0, Key.Right) With {
                        .RoutedEvent = Keyboard.PreviewKeyDownEvent
                    })
                    Slider.IncreaseSmall.Execute(Nothing, sld)
                    Slider.IncreaseSmall.Execute(Nothing, sld)
                    ListTestHost.Pump(win.Dispatcher)
                    Assert.Equal(5, writes.Count)
                    sld.RaiseEvent(New KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(sld), 0, Key.Right) With {
                        .RoutedEvent = Keyboard.PreviewKeyUpEvent
                    })
                    ListTestHost.Pump(win.Dispatcher)
                    Assert.Equal(New Integer() {50, 40, 75, 80, 70, 72}, writes.ToArray())
                    Assert.Equal(72, stored)

                    ' LostKeyboardFocus commits an in-progress edit, and is a no-op when untouched.
                    sld.RaiseEvent(New KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(sld), 0, Key.Right) With {
                        .RoutedEvent = Keyboard.PreviewKeyDownEvent
                    })
                    Slider.IncreaseSmall.Execute(Nothing, sld)
                    ListTestHost.Pump(win.Dispatcher)
                    Assert.Equal(6, writes.Count)
                    sld.RaiseEvent(New KeyboardFocusChangedEventArgs(Keyboard.PrimaryDevice, 0, sld, Nothing) With {
                        .RoutedEvent = Keyboard.LostKeyboardFocusEvent
                    })
                    ListTestHost.Pump(win.Dispatcher)
                    Assert.Equal(New Integer() {50, 40, 75, 80, 70, 72, 73}, writes.ToArray())
                    Assert.Equal(73, stored)
                    sld.RaiseEvent(New KeyboardFocusChangedEventArgs(Keyboard.PrimaryDevice, 0, sld, Nothing) With {
                        .RoutedEvent = Keyboard.LostKeyboardFocusEvent
                    })
                    ListTestHost.Pump(win.Dispatcher)
                    Assert.Equal(7, writes.Count)

                    ' Validation refusal on LostKeyboardFocus reverts position and clears refusal.
                    rejectNext = True
                    sld.RaiseEvent(New KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(sld), 0, Key.Right) With {
                        .RoutedEvent = Keyboard.PreviewKeyDownEvent
                    })
                    sld.Value = 90
                    ListTestHost.Pump(win.Dispatcher)
                    sld.RaiseEvent(New KeyboardFocusChangedEventArgs(Keyboard.PrimaryDevice, 0, sld, Nothing) With {
                        .RoutedEvent = Keyboard.LostKeyboardFocusEvent
                    })
                    ListTestHost.Pump(win.Dispatcher)
                    Assert.Equal(7, writes.Count)
                    Assert.Equal(73, stored)
                    Assert.Equal(73.0, sld.Value)
                    Assert.False(model.IsRefused)
                    Assert.False(model.IsEditing)
                Finally
                    win.Close()
                End Try
            End Sub)
    End Sub

    <Fact>
    Public Sub Choice_items_and_row_containers_expose_visible_UIA_names_not_type_names()
        Sta.Run(
            Sub()
                Assert.Equal("Alpha", New ChoiceItem("a", "Alpha").ToString())
                Assert.Equal("127.0.0.1", New ChoiceItem("b", ChrW(&H202A) & "127.0.0.1" & ChrW(&H202C)).ToString())
                Assert.Equal("", New ChoiceItem("c", Nothing).ToString())

                Dim boolVal As Boolean = True
                Dim themeVal As String = "system"
                Dim sliderVal As Integer = 50
                Dim countVal As Integer = 5
                Dim radioVal As String = "r1"

                Dim grp As New SettingGroup("g_gen", "General") With {
                    .InitiallyOpen = True,
                    .Rows = New SettingBase() {
                        New BoolSetting("b1", "Autoplay") With {.Read = Function() boolVal, .Write = Sub(v) boolVal = v},
                        New ChoiceSetting("theme", "Theme") With {
                            .Choices = Function() New ChoiceItem() {
                                New ChoiceItem("system", "As in system"),
                                New ChoiceItem("light", "Light"),
                                New ChoiceItem("dark", "Dark")
                            },
                            .Read = Function() themeVal,
                            .Write = Sub(v) themeVal = v
                        },
                        New ActionSetting("act", "Tools") With {
                            .Commands = New KitCommand() {New KitCommand("run", "Run", Function(c) Task.CompletedTask)}
                        },
                        New SliderSetting("s1", "Opacity") With {
                            .Minimum = 0, .Maximum = 100,
                            .Read = Function() sliderVal, .Write = Sub(v) sliderVal = v
                        },
                        New InfoSetting("info", "Status") With {.Value = Function() "Ready"},
                        New NumberSetting("num", "Count") With {
                            .Minimum = 1, .Maximum = 10,
                            .Read = Function() countVal, .Write = Sub(v) countVal = v
                        },
                        New ChoiceSetting("rad", "Radio") With {
                            .Style = ChoiceStyle.Radio,
                            .Choices = Function() New ChoiceItem() {
                                New ChoiceItem("r1", "One"),
                                New ChoiceItem("r2", "Two")
                            },
                            .Read = Function() radioVal,
                            .Write = Sub(v) radioVal = v
                        }
                    }
                }

                Dim bench As RowBench = RowBench.Show(New SettingGroup() {grp}, 744.0)
                Assert.Equal("General", bench.Groups(0).ToString())

                Dim win = ListTestHost.ShowElement(bench.Root, 760.0, 600.0)
                Try
                    Dim combo = TryCast(bench.Editor("theme"), ComboBox)
                    Assert.NotNull(combo)
                    combo.IsDropDownOpen = True
                    ListTestHost.Pump(win.Dispatcher)
                    Try
                        Dim expectedChoices As String() = {"As in system", "Light", "Dark"}
                        For i As Integer = 0 To expectedChoices.Length - 1
                            Dim item = TryCast(combo.ItemContainerGenerator.ContainerFromIndex(i), ComboBoxItem)
                            Assert.NotNull(item)
                            Assert.Equal(expectedChoices(i), AutomationProperties.GetName(item))
                            Dim itemPeer = UIElementAutomationPeer.CreatePeerForElement(item)
                            Assert.NotNull(itemPeer)
                            Assert.Equal(expectedChoices(i), itemPeer.GetName())
                        Next
                        Dim comboPeer = UIElementAutomationPeer.CreatePeerForElement(combo)
                        Assert.NotNull(comboPeer)
                        Dim childNames = comboPeer.GetChildren().
                            Where(Function(p) TypeOf p Is ListBoxItemAutomationPeer).
                            Select(Function(p) p.GetName()).
                            ToArray()
                        Assert.Equal(expectedChoices, childNames)
                    Finally
                        combo.IsDropDownOpen = False
                        ListTestHost.Pump(win.Dispatcher)
                    End Try

                    Dim block = RowBench.Descendants(Of GroupBlock)(bench.Root).First()
                    Dim rowsList = TryCast(block.Template.FindName("PART_Rows", block), ItemsControl)
                    Assert.NotNull(rowsList)
                    Dim expectedRows As String() = {"Autoplay", "Theme", "Tools", "Opacity", "Status", "Count", "Radio"}
                    For i As Integer = 0 To expectedRows.Length - 1
                        Assert.Equal(expectedRows(i), bench.Groups(0).Rows(i).ToString())
                        Dim container = TryCast(rowsList.ItemContainerGenerator.ContainerFromIndex(i), FrameworkElement)
                        Assert.NotNull(container)
                        Assert.Equal(expectedRows(i), AutomationProperties.GetName(container))
                    Next

                    Dim rowsPeer = UIElementAutomationPeer.CreatePeerForElement(rowsList)
                    Assert.NotNull(rowsPeer)
                    Dim rowPeerNames = rowsPeer.GetChildren().Select(Function(p) p.GetName()).ToArray()
                    Assert.Equal(expectedRows, rowPeerNames)

                    Dim radioModel = DirectCast(bench.Groups(0).Find("rad"), RadioRowModel)
                    Assert.Equal("One", radioModel.RadioOptions(0).ToString())
                    Assert.Equal("Two", radioModel.RadioOptions(1).ToString())
                Finally
                    win.Close()
                End Try
            End Sub)
    End Sub

    <Fact>
    Public Sub Slider_exposes_integer_small_and_large_change_and_steps_via_commands_in_ltr_and_rtl()
        Sta.Run(
            Sub()
                For Each dir As FlowDirection In New FlowDirection() {FlowDirection.LeftToRight, FlowDirection.RightToLeft}
                    Dim liveVal As Integer = 121
                    Dim defaultTickVal As Integer = 100

                    Dim grp As New SettingGroup("g_sld", "Sliders") With {
                        .InitiallyOpen = True,
                        .Rows = New SettingBase() {
                            New SliderSetting("s_live", "Scale") With {
                                .Minimum = 30,
                                .Maximum = 300,
                                .TickEvery = 10,
                                .Live = True,
                                .Read = Function() liveVal,
                                .Write = Sub(v) liveVal = v
                            },
                            New SliderSetting("s_notick", "Contrast") With {
                                .Minimum = 0,
                                .Maximum = 200,
                                .Read = Function() defaultTickVal,
                                .Write = Sub(v) defaultTickVal = v
                            }
                        }
                    }

                    Dim bench As RowBench = RowBench.Show(New SettingGroup() {grp}, 744.0)
                    bench.Root.FlowDirection = dir
                    Dim win = ListTestHost.ShowElement(bench.Root, 760.0, 400.0)
                    Try
                        Dim liveRow As SettingRow = bench.FindSettingRow("s_live")
                        Dim liveSlider As Slider = RowBench.Descendants(Of Slider)(liveRow).First()
                        Assert.Equal(1.0, liveSlider.SmallChange)
                        Assert.Equal(10.0, liveSlider.LargeChange)

                        Dim peer = UIElementAutomationPeer.CreatePeerForElement(liveSlider)
                        Assert.NotNull(peer)
                        Dim range = TryCast(peer.GetPattern(PatternInterface.RangeValue), IRangeValueProvider)
                        Assert.NotNull(range)
                        Assert.Equal(1.0, range.SmallChange)
                        Assert.Equal(10.0, range.LargeChange)

                        Slider.IncreaseSmall.Execute(Nothing, liveSlider)
                        Assert.Equal(122, liveVal)
                        Slider.DecreaseSmall.Execute(Nothing, liveSlider)
                        Assert.Equal(121, liveVal)
                        Slider.IncreaseLarge.Execute(Nothing, liveSlider)
                        Assert.Equal(131, liveVal)
                        Slider.DecreaseLarge.Execute(Nothing, liveSlider)
                        Assert.Equal(121, liveVal)

                        Dim noTickRow As SettingRow = bench.FindSettingRow("s_notick")
                        Dim noTickSlider As Slider = RowBench.Descendants(Of Slider)(noTickRow).First()
                        Assert.Equal(1.0, noTickSlider.SmallChange)
                        Assert.Equal(20.0, noTickSlider.LargeChange)
                    Finally
                        win.Close()
                    End Try
                Next
            End Sub)
    End Sub

    <Fact>
    Public Sub Slider_uses_theme_roles_in_light_dark_and_high_contrast_and_mirrors_thumb_in_rtl()
        Sta.Run(
            Sub()
                Dim palettes As KitPalette() = {
                    New KitPalette(False, False, HostTypeFacts.LightBaseColors()),
                    New KitPalette(True, False, HostTypeFacts.DarkBaseColors()),
                    New KitPalette(True, True, HostTypeFacts.DarkBaseColors())
                }

                Dim host As New ShellFixtureHost(dark:=False, factor:=1.0)
                Dim sliderVal As Integer = 40
                Dim grp As New SettingGroup("g_theme_sld", "Themed") With {
                    .InitiallyOpen = True,
                    .Rows = New SettingBase() {
                        New SliderSetting("s_themed", "Gain") With {
                            .Minimum = 0,
                            .Maximum = 100,
                            .Read = Function() sliderVal,
                            .Write = Sub(v) sliderVal = v
                        }
                    }
                }

                Dim bench As RowBench = RowBench.Show(New SettingGroup() {grp}, 744.0, host:=host)
                Dim win = ListTestHost.ShowElement(bench.Root, 760.0, 400.0)
                Try
                    Dim row As SettingRow = bench.FindSettingRow("s_themed")
                    Dim sld As Slider = RowBench.Descendants(Of Slider)(row).First()
                    Assert.Null(sld.FocusVisualStyle)

                    Dim trackBg = TryCast(sld.Template.FindName("PART_TrackBackground", sld), Border)
                    Dim track = TryCast(sld.Template.FindName("PART_Track", sld), Track)
                    Dim decBtn = TryCast(sld.Template.FindName("PART_DecreaseButton", sld), RepeatButton)
                    Dim incBtn = TryCast(sld.Template.FindName("PART_IncreaseButton", sld), RepeatButton)
                    Dim thumb = TryCast(sld.Template.FindName("PART_Thumb", sld), Thumb)
                    Dim focusFrame = TryCast(sld.Template.FindName("PART_FocusFrame", sld), Border)

                    Assert.NotNull(trackBg)
                    Assert.NotNull(track)
                    Assert.NotNull(decBtn)
                    Assert.NotNull(incBtn)
                    Assert.NotNull(thumb)
                    Assert.NotNull(focusFrame)

                    For Each pal As KitPalette In palettes
                        host.SetPalette(pal)
                        host.IsHighContrast = pal.IsHighContrast
                        host.RaiseThemeChanged()
                        ListTestHost.Pump(win.Dispatcher)

                        sld.IsEnabled = True
                        ListTestHost.Pump(win.Dispatcher)
                        Assert.Same(sld.TryFindResource("Theme.SurfaceSunken"), trackBg.Background)
                        Assert.Same(sld.TryFindResource("Theme.Border"), trackBg.BorderBrush)
                        Assert.Same(sld.TryFindResource("Theme.AccentRing"), decBtn.Background)
                        Assert.Same(sld.TryFindResource("Theme.SurfaceRaised"), thumb.Background)
                        Assert.Same(sld.TryFindResource("Theme.TextMuted"), thumb.BorderBrush)
                        Assert.Same(sld.TryFindResource("Theme.AccentRing"), focusFrame.BorderBrush)
                        Assert.Equal(Visibility.Collapsed, focusFrame.Visibility)

                        sld.IsEnabled = False
                        ListTestHost.Pump(win.Dispatcher)
                        Assert.Same(sld.TryFindResource("Theme.SurfaceWindow"), trackBg.Background)
                        Assert.Same(sld.TryFindResource("Theme.TextDisabled"), trackBg.BorderBrush)
                        Assert.Same(sld.TryFindResource("Theme.TextDisabled"), decBtn.Background)
                        Assert.Same(sld.TryFindResource("Theme.SurfaceWindow"), thumb.Background)
                        Assert.Same(sld.TryFindResource("Theme.TextDisabled"), thumb.BorderBrush)
                    Next

                    ' Verify thumb position mirrors in RTL while keeping LTR direction intact
                    sld.IsEnabled = True
                    bench.Root.FlowDirection = FlowDirection.LeftToRight
                    sld.Value = 25
                    ListTestHost.Pump(win.Dispatcher)
                    Dim ltr25 As Double = thumb.TranslatePoint(New Point(0, 0), win).X
                    sld.Value = 75
                    ListTestHost.Pump(win.Dispatcher)
                    Dim ltr75 As Double = thumb.TranslatePoint(New Point(0, 0), win).X
                    Assert.True(ltr75 > ltr25, $"Expected LTR thumb X to increase (25->{ltr25}, 75->{ltr75}).")

                    bench.Root.FlowDirection = FlowDirection.RightToLeft
                    sld.Value = 25
                    ListTestHost.Pump(win.Dispatcher)
                    Dim rtl25 As Double = thumb.TranslatePoint(New Point(0, 0), win).X
                    sld.Value = 75
                    ListTestHost.Pump(win.Dispatcher)
                    Dim rtl75 As Double = thumb.TranslatePoint(New Point(0, 0), win).X
                    Assert.True(rtl75 < rtl25, $"Expected RTL thumb X to decrease (25->{rtl25}, 75->{rtl75}).")
                Finally
                    win.Close()
                End Try
            End Sub)
    End Sub

    <Fact>
    Public Sub Single_line_text_and_secret_editors_share_width_and_edges_in_ltr_and_rtl_across_scales()
        Sta.Run(
            Sub()
                For Each scale As Double In New Double() {1.0, 1.75}
                    For Each isRtl As Boolean In New Boolean() {False, True}
                        Dim lang As String = If(isRtl, "ar", "en")
                        Dim host As ShellFixtureHost = ListTestHost.EnsureHost(dark:=False, factor:=scale)
                        host.IsRightToLeft = isRtl
                        host.LanguageCode = lang
                        host.UiCulture = New CultureInfo(lang)

                        Dim makeGroup = Function() As SettingGroup
                                            Dim nameVal As String = ""
                                            Dim hostVal As String = ""
                                            Dim notesVal As String = "one"
                                            Return New SettingGroup("g_editors", String.Empty) With {
                                                .Collapsible = False,
                                                .Flow = GroupFlow.OneColumn,
                                                .Rows = New SettingBase() {
                                                    New TextSetting("txt_name", "Name") With {
                                                        .Read = Function() nameVal,
                                                        .Write = Sub(v) nameVal = v
                                                    },
                                                    New TextSetting("txt_host", "Server") With {
                                                        .LtrValue = True,
                                                        .Read = Function() hostVal,
                                                        .Write = Sub(v) hostVal = v
                                                    },
                                                    New SecretSetting("sec_pass", "Password") With {
                                                        .HasValue = Function() False,
                                                        .Write = Sub(v)
                                                                 End Sub
                                                    },
                                                    New TextSetting("txt_multi", "Notes") With {
                                                        .Lines = 3,
                                                        .Read = Function() notesVal,
                                                        .Write = Sub(v) notesVal = v
                                                    }
                                                }
                                            }
                                        End Function

                        Dim expectedWidth As Double = host.Metrics().EditorMaxWidth

                        ' 1. Form rows
                        Dim benchWidth As Double = 744.0 * scale
                        Dim bench As RowBench = RowBench.Show(New SettingGroup() {makeGroup()}, benchWidth, host:=host, rtl:=isRtl, cultureName:=lang)
                        Dim screenAxes As New Grid With {.FlowDirection = FlowDirection.LeftToRight}
                        screenAxes.Children.Add(bench.Root)
                        RowBench.LayoutElement(screenAxes, benchWidth, 2000.0 * scale)

                        Dim nameBox As TextBox = Assert.IsType(Of TextBox)(bench.Editor("txt_name"))
                        Dim hostBox As TextBox = Assert.IsType(Of TextBox)(bench.Editor("txt_host"))
                        Dim passBox As PasswordBox = Assert.IsType(Of PasswordBox)(bench.Editor("sec_pass"))
                        Dim multiBox As TextBox = Assert.IsType(Of TextBox)(bench.Editor("txt_multi"))

                        Assert.Equal(expectedWidth, nameBox.ActualWidth, 1)
                        Assert.Equal(expectedWidth, hostBox.ActualWidth, 1)
                        Assert.Equal(expectedWidth, passBox.ActualWidth, 1)
                        Assert.True(multiBox.ActualWidth > expectedWidth + 1.0,
                            $"Expected multiline TextBox ({multiBox.ActualWidth}) to stretch past single-line width ({expectedWidth}).")

                        Dim benchBounds = Function(el As FrameworkElement) As Rect
                                              Return el.TransformToAncestor(screenAxes).TransformBounds(New Rect(0.0, 0.0, el.ActualWidth, el.ActualHeight))
                                          End Function
                        Dim bName As Rect = benchBounds(nameBox)
                        Dim bHost As Rect = benchBounds(hostBox)
                        Dim bPass As Rect = benchBounds(passBox)
                        Assert.True(Math.Abs(bName.Left - bPass.Left) <= 1.0 AndAlso Math.Abs(bName.Right - bPass.Right) <= 1.0,
                            $"Form row edge mismatch at scale {scale} rtl={isRtl}: name={bName}, pass={bPass}")
                        Assert.True(Math.Abs(bHost.Left - bPass.Left) <= 1.0 AndAlso Math.Abs(bHost.Right - bPass.Right) <= 1.0,
                            $"Form row LTR-value edge mismatch at scale {scale} rtl={isRtl}: host={bHost}, pass={bPass}")

                        ' 2. EditorDialog (DialogWidth.Medium)
                        Dim dlgSpec As New EditorDialog("ed_align", "Resource", New SettingGroup() {makeGroup()},
                            Function(vals, ct) Task.FromResult(DraftResult.Applied)) With {.Width = DialogWidth.Medium}
                        Dim dlg = KitDialogs.Build(dlgSpec, host)
                        dlg.Left = -20000
                        dlg.Top = -20000
                        dlg.ShowActivated = False
                        dlg.Show()
                        Try
                            ListTestHost.Pump(dlg.Dispatcher)
                            Dim view = Assert.IsType(Of EditorView)(dlg.View)
                            Dim dNameBox As TextBox = view.FindRowTextBox("txt_name")
                            Dim dHostBox As TextBox = view.FindRowTextBox("txt_host")
                            Dim dPassBox As PasswordBox = KitListBox.FindVisualChild(Of PasswordBox)(view.Content)
                            Assert.NotNull(dNameBox)
                            Assert.NotNull(dHostBox)
                            Assert.NotNull(dPassBox)

                            Assert.Equal(expectedWidth, dNameBox.ActualWidth, 1)
                            Assert.Equal(expectedWidth, dHostBox.ActualWidth, 1)
                            Assert.Equal(expectedWidth, dPassBox.ActualWidth, 1)

                            Dim dlgBounds = Function(el As FrameworkElement) As Rect
                                                Return el.TransformToAncestor(view.Content).TransformBounds(New Rect(0.0, 0.0, el.ActualWidth, el.ActualHeight))
                                            End Function
                            Dim dn As Rect = dlgBounds(dNameBox)
                            Dim dh As Rect = dlgBounds(dHostBox)
                            Dim dp As Rect = dlgBounds(dPassBox)
                            Assert.True(Math.Abs(dn.Left - dp.Left) <= 1.0 AndAlso Math.Abs(dn.Right - dp.Right) <= 1.0,
                                $"Dialog edge mismatch at scale {scale} rtl={isRtl}: name={dn}, pass={dp}")
                            Assert.True(Math.Abs(dh.Left - dp.Left) <= 1.0 AndAlso Math.Abs(dh.Right - dp.Right) <= 1.0,
                                $"Dialog LTR-value edge mismatch at scale {scale} rtl={isRtl}: host={dh}, pass={dp}")
                        Finally
                            If dlg.IsLoaded Then dlg.Close()
                        End Try
                    Next
                Next
            End Sub)
    End Sub

    <Fact>
    Public Sub Choice_uia_select_with_empty_id_and_mutating_choices_commits_once_without_recursion()
        Sta.Run(
            Sub()
                ' Reproduces FMSWIN-0678: Live window list leads with an empty-id choice ("", "None, whole screen")
                ' and selects a window item via UIA SelectionItemPattern.Select.
                Dim currentWindow As String = ""
                Dim windowWrites As Integer = 0
                Dim dynamicVal As String = "a"
                Dim dynamicWrites As Integer = 0
                Dim generation As Integer = 0

                Dim grp As New SettingGroup("g_live", "Source") With {
                    .InitiallyOpen = True,
                    .Rows = New SettingBase() {
                        New ChoiceSetting("source_window", "Window") With {
                            .Choices = Function() New ChoiceItem() {
                                New ChoiceItem("", "None, whole screen"),
                                New ChoiceItem("0", "Window A"),
                                New ChoiceItem("1", "Window B")
                            },
                            .Read = Function() currentWindow,
                            .Write = Sub(v)
                                         windowWrites += 1
                                         currentWindow = v
                                     End Sub
                        },
                        New ChoiceSetting("source_dynamic", "Dynamic") With {
                            .Choices = Function()
                                           generation += 1
                                           Return New ChoiceItem() {
                                               New ChoiceItem("gen_" & generation.ToString(CultureInfo.InvariantCulture), "Transient " & generation.ToString(CultureInfo.InvariantCulture)),
                                               New ChoiceItem("a", "Alpha"),
                                               New ChoiceItem("b", "Beta")
                                           }
                                       End Function,
                            .Read = Function() dynamicVal,
                            .Write = Sub(v)
                                         dynamicWrites += 1
                                         dynamicVal = v
                                     End Sub
                        }
                    }
                }

                Dim bench As RowBench = RowBench.Show(New SettingGroup() {grp}, 744.0)
                Dim win As Window = ListTestHost.ShowElement(bench.Root, 744.0, 400.0)
                Try
                    Dim winModel As ChoiceRowModel = DirectCast(bench.Groups(0).Find("source_window"), ChoiceRowModel)
                    Dim winCombo As ComboBox = Assert.IsType(Of ComboBox)(bench.Editor("source_window"))
                    Dim noneItemBefore As ChoiceItem = winModel.Items(0)

                    Assert.Equal("", winModel.SelectedId)
                    Assert.Equal(0, winCombo.SelectedIndex)

                    Dim winPeer As AutomationPeer = UIElementAutomationPeer.CreatePeerForElement(winCombo)
                    Dim expand As IExpandCollapseProvider = TryCast(winPeer.GetPattern(PatternInterface.ExpandCollapse), IExpandCollapseProvider)
                    Assert.NotNull(expand)
                    expand.Expand()
                    win.UpdateLayout()
                    ListTestHost.Pump(winCombo.Dispatcher)

                    Dim winChildren = winPeer.GetChildren()
                    Assert.True(winChildren IsNot Nothing AndAlso winChildren.Count = 3)
                    Dim selectWinA As ISelectionItemProvider = TryCast(winChildren(1).GetPattern(PatternInterface.SelectionItem), ISelectionItemProvider)
                    Assert.NotNull(selectWinA)
                    selectWinA.Select()
                    ListTestHost.Pump(winCombo.Dispatcher)

                    Assert.Equal("0", currentWindow)
                    Assert.Equal(1, windowWrites)
                    Assert.Equal("0", winModel.SelectedId)
                    Assert.Same(noneItemBefore, winModel.Items(0))

                    ' Selecting the empty-id choice back commits "" cleanly.
                    expand.Expand()
                    win.UpdateLayout()
                    ListTestHost.Pump(winCombo.Dispatcher)
                    winChildren = winPeer.GetChildren()
                    Assert.True(winChildren IsNot Nothing AndAlso winChildren.Count = 3)
                    Dim selectNone As ISelectionItemProvider = TryCast(winChildren(0).GetPattern(PatternInterface.SelectionItem), ISelectionItemProvider)
                    Assert.NotNull(selectNone)
                    selectNone.Select()
                    ListTestHost.Pump(winCombo.Dispatcher)

                    Assert.Equal("", currentWindow)
                    Assert.Equal(2, windowWrites)
                    Assert.Equal("", winModel.SelectedId)

                    ' Even when Choices() mutates Items on every ReadValue(), UIA Select must not recurse.
                    Dim dynCombo As ComboBox = Assert.IsType(Of ComboBox)(bench.Editor("source_dynamic"))
                    Dim dynPeer As AutomationPeer = UIElementAutomationPeer.CreatePeerForElement(dynCombo)
                    Dim dynExpand As IExpandCollapseProvider = TryCast(dynPeer.GetPattern(PatternInterface.ExpandCollapse), IExpandCollapseProvider)
                    Assert.NotNull(dynExpand)
                    dynExpand.Expand()
                    win.UpdateLayout()
                    ListTestHost.Pump(dynCombo.Dispatcher)
                    Dim dynChildren = dynPeer.GetChildren()
                    Assert.True(dynChildren IsNot Nothing AndAlso dynChildren.Count = 3)
                    Dim selectBeta As ISelectionItemProvider = TryCast(dynChildren(2).GetPattern(PatternInterface.SelectionItem), ISelectionItemProvider)
                    Assert.NotNull(selectBeta)
                    selectBeta.Select()
                    ListTestHost.Pump(dynCombo.Dispatcher)

                    Assert.Equal("b", dynamicVal)
                    Assert.Equal(1, dynamicWrites)
                Finally
                    win.Close()
                End Try
            End Sub)
    End Sub

    <Fact>
    Public Sub Choice_item_is_enabled_controls_uia_and_blocks_pointer_keyboard_and_uia_selection()
        Sta.Run(
            Sub()
                Dim selectedDevice As String = "dev1"
                Dim deviceWrites As Integer = 0
                Dim phase As Integer = 1
                Dim radioSelected As String = "r1"
                Dim radioWrites As Integer = 0
                Dim defaultSelected As String = "d1"

                Dim grp As New SettingGroup("c1", "Devices") With {
                    .InitiallyOpen = True,
                    .Rows = New SettingBase() {
                        New ChoiceSetting("c1_device", "Device") With {
                            .Choices = Function()
                                           If phase = 1 Then
                                               Return New ChoiceItem() {
                                                   New ChoiceItem("dev1", "Alpha laptop") With {.AutomationId = "device.1", .IsEnabled = True},
                                                   New ChoiceItem("dev2", "Offline phone") With {.AutomationId = "device.2", .IsEnabled = False},
                                                   New ChoiceItem("dev3", "Gamma tablet") With {.AutomationId = "device.3", .IsEnabled = True}
                                               }
                                           End If
                                           Return New ChoiceItem() {
                                               New ChoiceItem("dev1", "Alpha laptop") With {.AutomationId = "device.1", .IsEnabled = True},
                                               New ChoiceItem("dev2", "Online phone") With {.AutomationId = "device.2", .IsEnabled = True},
                                               New ChoiceItem("dev3", "Offline tablet") With {.AutomationId = "device.3", .IsEnabled = False}
                                           }
                                       End Function,
                            .Read = Function() selectedDevice,
                            .Write = Sub(v)
                                         deviceWrites += 1
                                         selectedDevice = v
                                     End Sub
                        },
                        New ChoiceSetting("c1_radio", "Radio device") With {
                            .Style = ChoiceStyle.Radio,
                            .Choices = Function() New ChoiceItem() {
                                New ChoiceItem("r1", "Reachable") With {.AutomationId = "radio.1", .IsEnabled = True},
                                New ChoiceItem("r2", "Unreachable") With {.AutomationId = "radio.2", .IsEnabled = False}
                            },
                            .Read = Function() radioSelected,
                            .Write = Sub(v)
                                         radioWrites += 1
                                         radioSelected = v
                                     End Sub
                        },
                        New ChoiceSetting("c1_default", "Default enabled") With {
                            .Choices = Function() New ChoiceItem() {
                                New ChoiceItem("d1", "First"),
                                New ChoiceItem("d2", "Second")
                            },
                            .Read = Function() defaultSelected,
                            .Write = Sub(v) defaultSelected = v
                        }
                    }
                }

                Dim bench As RowBench = RowBench.Show(New SettingGroup() {grp}, 744.0)
                Dim win As Window = ListTestHost.ShowElement(bench.Root, 744.0, 480.0)
                Try
                    Dim model As ChoiceRowModel = DirectCast(bench.Groups(0).Find("c1_device"), ChoiceRowModel)
                    Dim combo As ComboBox = Assert.IsType(Of ComboBox)(bench.Editor("c1_device"))
                    Dim defaultModel As ChoiceRowModel = DirectCast(bench.Groups(0).Find("c1_default"), ChoiceRowModel)

                    ' Unset ChoiceItem.IsEnabled defaults to True.
                    Assert.All(defaultModel.Items, Sub(item) Assert.True(item.IsEnabled))

                    ' Closed-dropdown keyboard navigation skips disabled dev2.
                    combo.Focus()
                    ListTestHost.Pump(combo.Dispatcher)
                    Dim downArgs As New KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(combo), 0, Key.Down) With {
                        .RoutedEvent = Keyboard.PreviewKeyDownEvent
                    }
                    combo.RaiseEvent(downArgs)
                    ListTestHost.Pump(combo.Dispatcher)
                    Assert.True(downArgs.Handled)
                    Assert.Equal("dev3", selectedDevice)
                    Assert.Equal("dev3", model.SelectedId)
                    Assert.Equal(1, deviceWrites)

                    Dim upArgs As New KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(combo), 0, Key.Up) With {
                        .RoutedEvent = Keyboard.PreviewKeyDownEvent
                    }
                    combo.RaiseEvent(upArgs)
                    ListTestHost.Pump(combo.Dispatcher)
                    Assert.Equal("dev1", selectedDevice)
                    Assert.Equal(2, deviceWrites)

                    ' Model and ComboBox guards reject direct/type-ahead selection of disabled dev2.
                    model.SelectedId = "dev2"
                    Assert.Equal("dev1", selectedDevice)
                    Assert.Equal(2, deviceWrites)
                    combo.SelectedItem = model.Items(1)
                    ListTestHost.Pump(combo.Dispatcher)
                    Assert.Equal("dev1", selectedDevice)
                    Assert.Same(model.Items(0), combo.SelectedItem)
                    Assert.Equal(2, deviceWrites)

                    ' Open dropdown: verify UIA IsEnabled=False, UIA Select() refusal, and pointer refusal.
                    Dim comboPeer = UIElementAutomationPeer.CreatePeerForElement(combo)
                    Dim expand = TryCast(comboPeer.GetPattern(PatternInterface.ExpandCollapse), IExpandCollapseProvider)
                    Assert.NotNull(expand)
                    expand.Expand()
                    win.UpdateLayout()
                    ListTestHost.Pump(combo.Dispatcher)

                    Dim disabledContainer = TryCast(combo.ItemContainerGenerator.ContainerFromIndex(1), ComboBoxItem)
                    Assert.NotNull(disabledContainer)
                    Assert.False(disabledContainer.IsEnabled)
                    Assert.Equal("device.2", AutomationProperties.GetAutomationId(disabledContainer))

                    Dim children = comboPeer.GetChildren()
                    Assert.Equal(3, children.Count)
                    Assert.True(children(0).IsEnabled())
                    Assert.False(children(1).IsEnabled())
                    Assert.Equal("device.2", children(1).GetAutomationId())
                    Assert.True(children(2).IsEnabled())

                    Dim disabledSelect = TryCast(children(1).GetPattern(PatternInterface.SelectionItem), ISelectionItemProvider)
                    Assert.NotNull(disabledSelect)
                    Assert.Throws(Of ElementNotEnabledException)(Sub() disabledSelect.Select())
                    Assert.Equal("dev1", selectedDevice)
                    Assert.Equal(2, deviceWrites)

                    disabledContainer.RaiseEvent(New MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) With {
                        .RoutedEvent = UIElement.MouseLeftButtonUpEvent
                    })
                    ListTestHost.Pump(combo.Dispatcher)
                    Assert.Equal("dev1", selectedDevice)
                    Assert.Equal(2, deviceWrites)

                    expand.Collapse()
                    ListTestHost.Pump(combo.Dispatcher)

                    ' Refresh toggles dev2 enabled and dev3 disabled; UIA and selection follow.
                    phase = 2
                    bench.Stack.Refresh()
                    win.UpdateLayout()
                    ListTestHost.Pump(combo.Dispatcher)

                    ' End key on closed dropdown skips trailing disabled dev3 and selects dev2.
                    Dim endArgs As New KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(combo), 0, Key.End) With {
                        .RoutedEvent = Keyboard.PreviewKeyDownEvent
                    }
                    combo.RaiseEvent(endArgs)
                    ListTestHost.Pump(combo.Dispatcher)
                    Assert.Equal("dev2", selectedDevice)
                    Assert.Equal(3, deviceWrites)

                    expand.Expand()
                    win.UpdateLayout()
                    ListTestHost.Pump(combo.Dispatcher)
                    Dim refreshedChildren = comboPeer.GetChildren()
                    Assert.Equal(3, refreshedChildren.Count)
                    Assert.True(refreshedChildren(1).IsEnabled())
                    Assert.False(refreshedChildren(2).IsEnabled())
                    Assert.Equal("device.3", refreshedChildren(2).GetAutomationId())
                    Dim disabledDev3Select = TryCast(refreshedChildren(2).GetPattern(PatternInterface.SelectionItem), ISelectionItemProvider)
                    Assert.NotNull(disabledDev3Select)
                    Assert.Throws(Of ElementNotEnabledException)(Sub() disabledDev3Select.Select())
                    expand.Collapse()
                    ListTestHost.Pump(combo.Dispatcher)

                    ' Radio style also honors ChoiceItem.IsEnabled.
                    Dim radioRow = bench.FindSettingRow("c1_radio")
                    Dim radios = RowBench.Descendants(Of RadioButton)(radioRow).ToArray()
                    Assert.Equal(2, radios.Length)
                    Assert.True(radios(0).IsEnabled)
                    Assert.False(radios(1).IsEnabled)
                    Dim disabledRadioPeer = UIElementAutomationPeer.CreatePeerForElement(radios(1))
                    Assert.False(disabledRadioPeer.IsEnabled())
                    Dim radioSelect = TryCast(disabledRadioPeer.GetPattern(PatternInterface.SelectionItem), ISelectionItemProvider)
                    Assert.NotNull(radioSelect)
                    Assert.Throws(Of ElementNotEnabledException)(Sub() radioSelect.Select())
                    Assert.Equal("r1", radioSelected)
                    Assert.Equal(0, radioWrites)
                Finally
                    win.Close()
                End Try
            End Sub)
    End Sub

End Class
