Option Strict On

Imports System.Windows.Controls
Imports System.Windows.Controls.Primitives
Imports System.Windows.Input
Imports System.Windows.Media
Imports System.Windows.Shapes
Imports System.Threading.Tasks
Imports Sza.UiKit.Host
Imports Sza.UiKit.Model
Imports Sza.UiKit.Probe
Imports Sza.UiKit.Rows
Imports Ui.Tests.Fixtures
Imports Ui.Tests.Rows
Imports Xunit

<Trait("Kind", "UiKit")>
<Collection("UiSerial")>
Public NotInheritable Class NumberFacts

    <Fact>
    Public Sub Number_clamps_before_validate_rejects_letters_spins_and_handles_empty()
        Sta.Run(
            Sub()
                Dim stored As Integer = 10
                Dim validatedWith As Integer = -1
                Dim writes As Integer = 0

                Dim grp As New SettingGroup("g1", "Numbers") With {
                    .InitiallyOpen = True,
                    .Rows = New SettingBase() {
                        New NumberSetting("n1", "Count") With {
                            .Minimum = 1,
                            .Maximum = 100,
                            .Increment = 5,
                            .Unit = "pcs",
                            .Read = Function() stored,
                            .Write = Sub(v)
                                         writes += 1
                                         stored = v
                                     End Sub,
                            .Validate = Function(v)
                                            validatedWith = v
                                            Return Nothing
                                        End Function
                        }
                    }
                }

                Dim bench As RowBench = RowBench.Show(New SettingGroup() {grp}, 744.0)
                Dim nb = TryCast(bench.Editor("n1"), NumberBox)
                Assert.NotNull(nb)
                Assert.False(nb.TryAcceptText("a"))
                Assert.True(nb.TryAcceptText("42"))

                Dim nm As NumberRowModel = DirectCast(bench.Groups(0).Find("n1"), NumberRowModel)
                nm.Edited = 250D
                nm.CommitEdit()
                Assert.Equal(100, validatedWith)
                Assert.Equal(100, stored)
                Assert.Equal(1, writes)

                ' Spin step commits once
                nb.StepBy(-5D)
                Assert.Equal(95, stored)
                Assert.Equal(2, writes)

                ' Emptied box returns to stored value
                nm.Edited = Nothing
                nm.CommitEdit()
                Assert.Equal(95D, nm.Edited)
                Assert.Equal(2, writes)
            End Sub)
    End Sub

    <Fact>
    Public Sub Decimal_optional_time_and_duration_behave_as_specified()
        Sta.Run(
            Sub()
                Dim decVal As Decimal = 1.5D
                Dim optVal As Integer? = Nothing
                Dim timeVal As Integer = 9 * 60 + 59
                Dim durVal As Integer? = 3 * 24 + 5

                Dim makeGroup = Function() As SettingGroup
                                    Return New SettingGroup("g2", "More numbers") With {
                                        .InitiallyOpen = True,
                                        .Rows = New SettingBase() {
                                            New DecimalSetting("dec", "Zoom") With {
                                                .Minimum = 0D,
                                                .Maximum = 10D,
                                                .Increment = 0.5D,
                                                .Decimals = 1,
                                                .Read = Function() decVal,
                                                .Write = Sub(v) decVal = v
                                            },
                                            New OptionalNumberSetting("opt", "Limit") With {
                                                .Minimum = 1,
                                                .Maximum = 500,
                                                .ValueWhenTicked = 42,
                                                .Read = Function() optVal,
                                                .Write = Sub(v) optVal = v
                                            },
                                            New TimeSetting("tm", "Start") With {
                                                .MinuteStep = 1,
                                                .Read = Function() timeVal,
                                                .Write = Sub(v) timeVal = v
                                            },
                                            New DurationSetting("dur", "Retention") With {
                                                .Parts = DurationParts.DaysHours,
                                                .UnitTexts = Function() New String() {"d", "h"},
                                                .Read = Function() durVal,
                                                .Write = Sub(v) durVal = v
                                            }
                                        }
                                    }
                                End Function

                Dim ruBench As RowBench = RowBench.Show(New SettingGroup() {makeGroup()}, 744.0, cultureName:="ru")
                Dim ruDecBox = TryCast(ruBench.Editor("dec"), NumberBox)
                Assert.Equal("1,5", ruDecBox.GetDisplayedText())

                Dim enBench As RowBench = RowBench.Show(New SettingGroup() {makeGroup()}, 744.0, cultureName:="en")
                Dim enDecBox = TryCast(enBench.Editor("dec"), NumberBox)
                Assert.Equal("1.5", enDecBox.GetDisplayedText())

                ' OptionalNumber ticking commits ValueWhenTicked; unticking commits Nothing
                Dim om As OptionalNumberRowModel = DirectCast(ruBench.Groups(0).Find("opt"), OptionalNumberRowModel)
                Assert.False(om.IsTicked)
                om.IsTicked = True
                Assert.Equal(42, optVal)
                om.IsTicked = False
                Assert.Null(optVal)

                ' Time 09:59 -> Minutes=60 carries to 10:00 (600); 23:59 stores 1439
                Dim tm As TimeRowModel = DirectCast(ruBench.Groups(0).Find("tm"), TimeRowModel)
                tm.Minutes = 60D
                tm.CommitEdit()
                Assert.Equal(600, timeVal)
                tm.Hours = 23D
                tm.Minutes = 59D
                tm.CommitEdit()
                Assert.Equal(1439, timeVal)

                ' Duration DaysHours 3 and 5 -> 77
                Dim dm As DurationRowModel = DirectCast(ruBench.Groups(0).Find("dur"), DurationRowModel)
                Assert.Equal(3D, dm.Major)
                Assert.Equal(5D, dm.Minor)
                Assert.Equal("d", dm.MajorUnit)
                Assert.Equal("h", dm.MinorUnit)
                dm.Major = 2D
                dm.Minor = 4D
                dm.CommitEdit()
                Assert.Equal(52, durVal)
            End Sub)
    End Sub

    <Fact>
    Public Sub Number_range_clamps_endpoints_keeps_order_for_validate_and_commits_draft()
        Sta.Run(
            Sub()
                Dim stored As New NumberRange(40000, 40100)
                Dim validatedRange As NumberRange? = Nothing
                Dim draftSet As New DraftSet("net", "Apply", Function(v) Task.FromResult(DraftResult.Applied))
                Dim grp As New SettingGroup("g3", "Range") With {
                    .InitiallyOpen = True,
                    .Rows = New SettingBase() {
                        New NumberRangeSetting("ports", "Ports") With {
                            .Minimum = 1024,
                            .Maximum = 65535,
                            .LowLabel = "from",
                            .HighLabel = "to",
                            .Apply = ApplyMode.Draft,
                            .DraftSet = "net",
                            .Read = Function() stored,
                            .Validate = Function(v)
                                            validatedRange = v
                                            If v.Low > v.High Then Return "Low must not exceed high"
                                            Return Nothing
                                        End Function
                        }
                    }
                }

                Dim bench As RowBench = RowBench.Show(New SettingGroup() {grp}, 744.0, draftSets:={draftSet})
                Dim lowBox = TryCast(bench.Editor("ports.low"), NumberBox)
                Dim highBox = TryCast(bench.Editor("ports.high"), NumberBox)
                Assert.NotNull(lowBox)
                Assert.NotNull(highBox)

                Dim rm As NumberRangeRowModel = DirectCast(bench.Groups(0).Find("ports"), NumberRangeRowModel)
                Assert.Equal(40000D, rm.Low)
                Assert.Equal(40100D, rm.High)

                ' Inverted order reaches Validate after clamping bounds
                rm.Low = 70000D
                rm.High = 500D
                rm.CommitEdit()
                Assert.Equal(New NumberRange(65535, 1024), validatedRange)
                Assert.True(rm.IsRefused)
                Assert.Equal("Low must not exceed high", rm.StateText)

                ' Valid range clears refusal and keeps pending draft value
                rm.Low = 41000D
                rm.High = 41100D
                rm.CommitEdit()
                Assert.False(rm.IsRefused)
                Assert.Equal(New NumberRange(41000, 41100), rm.Value)
                Assert.True(rm.IsPending)
                Assert.Equal(New NumberRange(40000, 40100), stored)
            End Sub)
    End Sub

    <Fact>
    Public Sub Disabled_spin_buttons_use_disabled_theme_roles_in_dark_light_and_contrast()
        Sta.Run(
            Sub()
                Dim isRowEnabled As Boolean = False
                Dim speed As Decimal = 1.0D
                Dim grp As New SettingGroup("g4", "Documents") With {
                    .InitiallyOpen = True,
                    .Rows = New SettingBase() {
                        New DecimalSetting("speed", "Reading speed") With {
                            .Minimum = 0.5D,
                            .Maximum = 3.0D,
                            .Increment = 0.1D,
                            .Decimals = 1,
                            .EnabledWhen = Function() isRowEnabled,
                            .Read = Function() speed,
                            .Write = Sub(v) speed = v
                        }
                    }
                }

                Dim host As New ShellFixtureHost(dark:=True, factor:=1.0)
                Dim bench As RowBench = RowBench.Show(New SettingGroup() {grp}, 744.0, host:=host)
                ' The bench tree lives outside a window, so a theme swap does not reach the Style setters by itself;
                ' this is the production mechanism for such elements.
                Sza.UiKit.Shell.LiveSwitch.SetTrackLiveResources(bench.Root, True)
                Dim nb = TryCast(bench.Editor("speed"), NumberBox)
                Assert.NotNull(nb)

                Dim up = TryCast(nb.Template.FindName("PART_Up", nb), RepeatButton)
                Dim down = TryCast(nb.Template.FindName("PART_Down", nb), RepeatButton)
                Assert.NotNull(up)
                Assert.NotNull(down)

                Dim upFace = TryCast(up.Template.FindName("Face", up), Border)
                Dim downFace = TryCast(down.Template.FindName("Face", down), Border)
                Assert.NotNull(upFace)
                Assert.NotNull(downFace)

                Dim upArrow = TryCast(up.Content, Path)
                Dim downArrow = TryCast(down.Content, Path)
                Assert.NotNull(upArrow)
                Assert.NotNull(downArrow)

                Dim palettes As KitPalette() = {
                    ScenePalettes.For("dark"),
                    ScenePalettes.For("light"),
                    ScenePalettes.For("contrast")
                }

                For Each pal As KitPalette In palettes
                    host.SetPalette(pal)
                    host.RaiseThemeChanged()

                    isRowEnabled = False
                    bench.Groups(0).Reevaluate()
                    Sta.PumpDispatcher()
                    Assert.False(nb.IsEnabled)
                    Assert.False(up.IsEnabled)
                    Assert.False(down.IsEnabled)
                    Assert.Equal(pal.ColorOf("SurfaceWindow"), Assert.IsType(Of SolidColorBrush)(upFace.Background).Color)
                    Assert.Equal(pal.ColorOf("DisabledFrame"), Assert.IsType(Of SolidColorBrush)(upFace.BorderBrush).Color)
                    Assert.Equal(pal.ColorOf("TextDisabled"), Assert.IsType(Of SolidColorBrush)(upArrow.Fill).Color)
                    Assert.Equal(pal.ColorOf("SurfaceWindow"), Assert.IsType(Of SolidColorBrush)(downFace.Background).Color)
                    Assert.Equal(pal.ColorOf("DisabledFrame"), Assert.IsType(Of SolidColorBrush)(downFace.BorderBrush).Color)
                    Assert.Equal(pal.ColorOf("TextDisabled"), Assert.IsType(Of SolidColorBrush)(downArrow.Fill).Color)

                    isRowEnabled = True
                    bench.Groups(0).Reevaluate()
                    Sta.PumpDispatcher()
                    Assert.True(nb.IsEnabled)
                    Assert.True(up.IsEnabled)
                    Assert.True(down.IsEnabled)
                    Assert.Equal(pal.ColorOf("Control"), Assert.IsType(Of SolidColorBrush)(upFace.Background).Color)
                    Assert.Equal(pal.ColorOf("BorderDim"), Assert.IsType(Of SolidColorBrush)(upFace.BorderBrush).Color)
                    Assert.Equal(pal.ColorOf("TextPrimary"), Assert.IsType(Of SolidColorBrush)(upArrow.Fill).Color)
                    Assert.Equal(pal.ColorOf("Control"), Assert.IsType(Of SolidColorBrush)(downFace.Background).Color)
                    Assert.Equal(pal.ColorOf("BorderDim"), Assert.IsType(Of SolidColorBrush)(downFace.BorderBrush).Color)
                    Assert.Equal(pal.ColorOf("TextPrimary"), Assert.IsType(Of SolidColorBrush)(downArrow.Fill).Color)
                Next
            End Sub)
    End Sub

    <Fact>
    Public Sub Time_row_zero_pads_single_digit_hours_and_minutes()
        Sta.Run(
            Sub()
                Dim timeVal As Integer = 5 * 60 + 0
                Dim grp As New SettingGroup("gtime", "Time") With {
                    .InitiallyOpen = True,
                    .Rows = New SettingBase() {
                        New TimeSetting("tm", "Start") With {
                            .MinuteStep = 1,
                            .Read = Function() timeVal,
                            .Write = Sub(v) timeVal = v
                        }
                    }
                }

                Dim bench As RowBench = RowBench.Show(New SettingGroup() {grp}, 744.0, cultureName:="ru")
                Dim hourBox = TryCast(bench.Editor("tm"), NumberBox)
                Assert.NotNull(hourBox)
                Assert.Equal(2, hourBox.MinDigits)
                Assert.Equal("05", hourBox.GetDisplayedText())

                Dim minuteBox As New NumberBox With {.MinDigits = 2, .Value = 0D}
                Assert.Equal("00", minuteBox.FormatNumber(0D))
                Assert.Equal("04", minuteBox.FormatNumber(4D))
                Assert.Equal("30", minuteBox.FormatNumber(30D))
            End Sub)
    End Sub

End Class
