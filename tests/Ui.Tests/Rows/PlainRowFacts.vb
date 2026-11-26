Option Strict On

Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows
Imports System.Windows.Controls
Imports Fms.UiKit.Model
Imports Fms.UiKit.Rows
Imports Ui.Tests.Rows
Imports Xunit

<Trait("Kind", "UiKit")>
<Collection("UiSerial")>
Public NotInheritable Class PlainRowFacts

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
                inf.Reevaluate()
                inf.Reevaluate()
                inf.Reevaluate()
                Thread.Sleep(350)
                Sta.PumpDispatcher()
                Thread.Sleep(50)
                Sta.PumpDispatcher()
                Assert.Equal(1, computeCalls)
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

End Class
