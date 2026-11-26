Option Strict On

Imports System.Threading.Tasks
Imports System.Windows
Imports System.Windows.Automation
Imports System.Windows.Controls
Imports Fms.UiKit.Controls
Imports Fms.UiKit.Model
Imports Fms.UiKit.Rows
Imports Ui.Tests.Fixtures
Imports Ui.Tests.Rows
Imports Xunit

<Trait("Kind", "UiKit")>
<Collection("UiSerial")>
Public NotInheritable Class PartStateFacts

    <Fact>
    Public Sub Row_group_and_container_part_states_behave_and_update_without_rebuild()
        Sta.Run(
            Sub()
                Dim host As New ShellFixtureHost()
                Dim turnOnCmd As New KitCommand("turn_on", "Turn on", Function(c) Task.CompletedTask)
                Dim containerState As Availability = Availability.Off("Feature switched off", turnOnCmd)

                Dim grpNormal As New SettingGroup("g_norm", "Normal") With {
                    .InitiallyOpen = True,
                    .Rows = New SettingBase() {
                        New BoolSetting("r_restricted", "Restricted row") With {
                            .Description = "Original desc",
                            .Availability = Function() Availability.Restricted("Managed by policy"),
                            .Read = Function() True,
                            .Write = Sub(v)
                                     End Sub
                        },
                        New BoolSetting("r_broken", "Broken row") With {
                            .Description = "Keep desc",
                            .Availability = Function() Availability.Broken("Service crashed", Nothing),
                            .Read = Function() True,
                            .Write = Sub(v)
                                     End Sub
                        },
                        New BoolSetting("r_plain", "Plain row") With {
                            .Description = "Plain desc",
                            .Read = Function() False,
                            .Write = Sub(v)
                                     End Sub
                        }
                    }
                }

                Dim grpOff As New SettingGroup("g_off", "Off group") With {
                    .InitiallyOpen = True,
                    .Availability = Function() Availability.Off("Group off", turnOnCmd),
                    .Rows = New SettingBase() {
                        New BoolSetting("r_in_off", "Inside off") With {
                            .Read = Function() False,
                            .Write = Sub(v)
                                     End Sub
                        }
                    }
                }

                Dim grpRestricted As New SettingGroup("g_restr", "Restricted group") With {
                    .InitiallyOpen = True,
                    .Availability = Function() Availability.Restricted("Store package restriction"),
                    .Rows = New SettingBase() {
                        New BoolSetting("r_in_restr", "Inside restricted") With {
                            .Read = Function() False,
                            .Write = Sub(v)
                                     End Sub
                        }
                    }
                }

                Dim bench As RowBench = RowBench.Show(
                    New SettingGroup() {grpNormal, grpOff, grpRestricted},
                    744.0, host, container:=Function() containerState)

                ' Restricted row is drawn disabled with reason replacing description and keeps AutomationId
                Dim rRestr As RowModel = bench.Groups(0).Find("r_restricted")
                Assert.True(rRestr.IsShown)
                Assert.False(rRestr.IsEnabled)
                Assert.Equal("Managed by policy", rRestr.Description)
                Assert.NotNull(bench.Editor("r_restricted"))

                ' Broken row keeps cause in state line (disabled while container is Off -> enabled when Ready)
                Dim rBroken As RowModel = bench.Groups(0).Find("r_broken")
                Assert.Equal("Service crashed", rBroken.StateText)
                Assert.Equal("status.error", rBroken.StateGlyph)

                ' Plain row disabled by Off container carries ContainerReason
                Dim rPlain As RowModel = bench.Groups(0).Find("r_plain")
                Assert.False(rPlain.IsEnabled)
                Assert.Equal("Feature switched off", rPlain.ContainerReason)

                ' Off group shows header and strip, no row element
                Assert.False(bench.Groups(1).AreRowsDrawn)
                Assert.Null(bench.Editor("r_in_off"))

                ' Restricted group disables every row with group's reason
                Dim rInRestr As RowModel = bench.Groups(2).Find("r_in_restr")
                Assert.False(rInRestr.IsEnabled)
                Assert.Equal("Store package restriction", rInRestr.Description)

                ' Switching container from Off to Ready enables rows without rebuilding element
                Dim plainElementBefore As FrameworkElement = bench.Editor("r_plain")
                containerState = Availability.Ready
                bench.Groups(0).Reevaluate()
                Assert.True(rPlain.IsEnabled)
                Assert.True(rBroken.IsEnabled)
                Assert.Same(plainElementBefore, bench.Editor("r_plain"))

                ' KitStateStrip direct assertions: Off has repair button, Restricted has none, Ready/Nothing draw 0 height
                Dim strip As New KitStateStrip With {
                    .HostOverride = host,
                    .State = Availability.Off("Off reason", turnOnCmd)
                }
                Dim stripHost As New Grid
                stripHost.Children.Add(strip)
                RowBench.LayoutElement(stripHost, 700.0, 200.0)
                Assert.Equal(Visibility.Visible, strip.Visibility)
                Assert.Equal(host.Strings.StateOff, strip.StateWord)
                Assert.Equal("Off reason", strip.ReasonText)
                Assert.NotNull(strip.Template)
                Dim repairHost = Assert.IsType(Of ContentControl)(strip.Template.FindName("PART_Repair", strip))
                Dim repairButton = Assert.Single(RowBench.Descendants(Of Button)(repairHost))
                Assert.Equal("turn_on", AutomationProperties.GetAutomationId(repairButton))

                strip.State = Availability.Restricted("Locked reason")
                RowBench.LayoutElement(stripHost, 700.0, 200.0)
                Assert.Null(repairHost.Content)
                Assert.Empty(RowBench.Descendants(Of Button)(repairHost))

                strip.State = Availability.Ready
                RowBench.LayoutElement(stripHost, 700.0, 200.0)
                Assert.Equal(0.0, strip.DesiredSize.Height)

                strip.State = Nothing
                RowBench.LayoutElement(stripHost, 700.0, 200.0)
                Assert.Equal(0.0, strip.DesiredSize.Height)
            End Sub)
    End Sub

End Class
