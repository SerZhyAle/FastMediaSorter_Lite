Option Strict On

Imports System.Windows
Imports System.Windows.Automation
Imports System.Windows.Controls
Imports Fms.UiKit.Model
Imports Fms.UiKit.Rows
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

End Class
