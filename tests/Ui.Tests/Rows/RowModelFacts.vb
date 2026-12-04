Option Strict On

Imports Sza.UiKit.Controls
Imports Sza.UiKit.Model
Imports Sza.UiKit.Rows
Imports System.Threading.Tasks
Imports Ui.Tests.Fixtures
Imports Ui.Tests.Rows
Imports Xunit

<Trait("Kind", "UiKit")>
<Collection("UiSerial")>
Public NotInheritable Class RowModelFacts

    <Fact>
    Public Sub Bool_row_model_reads_commits_in_order_and_handles_refusal_and_exceptions()
        Dim host As New ShellFixtureHost()
        Dim session As New FakeSession()
        Dim order As New List(Of String)()
        Dim flag As Boolean = True
        Dim writeCount As Integer = 0

        Dim scope As New RowScope(host, session, "p1") With {
            .AfterCommit = Sub(id) order.Add("after:" & id),
            .Reevaluate = Sub() order.Add("reeval")
        }

        Dim setting As New BoolSetting("b1", "Enable feature") With {
            .Read = Function() flag,
            .Write = Sub(v)
                         writeCount += 1
                         order.Add("write:" & v.ToString())
                         flag = v
                     End Sub
        }

        Dim model As New BoolRowModel(setting, scope)
        Assert.True(model.Checked)

        model.Checked = False
        Assert.Equal(1, writeCount)
        Assert.False(flag)
        Assert.False(model.Checked)
        Assert.Equal(New String() {"write:False", "after:b1", "reeval"}, order)

        ' Refused validation stops Write and reverts Checked
        Dim refusedSetting As New BoolSetting("b2", "Locked") With {
            .Read = Function() True,
            .Write = Sub(v) writeCount += 100,
            .Validate = Function(v) If(Not v, "Cannot turn off", Nothing)
        }
        Dim refusedModel As New BoolRowModel(refusedSetting, scope)
        refusedModel.Checked = False
        Assert.Equal(1, writeCount)
        Assert.Equal("Cannot turn off", refusedModel.StateText)
        Assert.Equal(Tone.Danger, refusedModel.StateTone)
        Assert.True(refusedModel.Checked)

        ' Throwing Write shows Strings.CommandFailed and reverts
        Dim throwingSetting As New BoolSetting("b3", "Throws") With {
            .Read = Function() False,
            .Write = Sub(v) Throw New InvalidOperationException("disk full")
        }
        Dim throwingModel As New BoolRowModel(throwingSetting, scope)
        throwingModel.Checked = True
        Assert.Equal(host.Strings.CommandFailed, throwingModel.StateText)
        Assert.Equal(Tone.Danger, throwingModel.StateTone)
        Assert.False(throwingModel.Checked)
    End Sub

    <Fact>
    Public Sub Refusal_that_repeats_the_description_is_written_once()
        Dim scope As New RowScope(New ShellFixtureHost(), New FakeSession(), "p1")
        Dim setting As New BoolSetting("b1", "Login") With {
            .Description = "The hint",
            .Read = Function() True
        }
        Dim model As New BoolRowModel(setting, scope)
        Dim raised As New List(Of String)()
        AddHandler model.PropertyChanged, Sub(s, e) raised.Add(e.PropertyName)
        Assert.Equal("The hint", model.DescriptionLine)

        model.Refuse("The hint")
        Assert.Equal("", model.DescriptionLine)
        Assert.Equal("The hint", model.StateText)
        Assert.Contains(NameOf(RowModel.DescriptionLine), raised)

        model.Refuse("Another reason")
        Assert.Equal("The hint", model.DescriptionLine)

        model.Refuse("The hint")
        model.ClearRefusal()
        Assert.Equal("The hint", model.DescriptionLine)
    End Sub

    <Fact>
    Public Sub Dependent_row_missing_part_and_refresh_respect_editing_flag()
        Dim host As New ShellFixtureHost()
        host.FixtureParts.SetParts("viewer")
        Dim session As New FakeSession()

        Dim master As Boolean = False
        Dim depVal As Boolean = False
        Dim second As BoolRowModel = Nothing

        Dim scope As New RowScope(host, session, "p1") With {
            .Reevaluate = Sub() If second IsNot Nothing Then second.Reevaluate()
        }

        Dim first As New BoolRowModel(New BoolSetting("m", "Master") With {
            .Read = Function() master,
            .Write = Sub(v) master = v
        }, scope)

        second = New BoolRowModel(New BoolSetting("d", "Dependent") With {
            .Read = Function() depVal,
            .Write = Sub(v) depVal = v,
            .EnabledWhen = Function() master,
            .DisabledReason = Function() "Enable master first"
        }, scope)

        Assert.False(second.IsEnabled)
        Assert.Equal("Enable master first", second.Description)
        Assert.True(second.IsReasonShown)

        first.Checked = True
        Assert.True(second.IsEnabled)

        ' Missing part -> IsShown = False
        Dim missingPart As New BoolRowModel(New BoolSetting("mp", "Share") With {
            .Part = "sharing",
            .Read = Function() False,
            .Write = Sub(v)
                     End Sub
        }, scope)
        Assert.False(missingPart.IsShown)

        ' Refresh skips IsEditing = True and re-reads otherwise
        depVal = True
        second.IsEditing = True
        second.Refresh()
        Assert.False(second.Checked)

        second.IsEditing = False
        second.Refresh()
        Assert.True(second.Checked)

    End Sub

    <Fact>
    Public Sub List_setting_builds_a_list_as_tall_as_its_rows_with_its_command_bar()
        Sta.Run(
            Sub()
                Dim host As New ShellFixtureHost()
                Dim scope As New RowScope(host, New FakeSession(), "p1")
                Dim rows As IReadOnlyList(Of String) = New String() {"a", "b"}
                Dim spec As New ListSpec(Of String)("l1-spec", Function(s) s, Function(ct) Task.FromResult(rows)) With {
                    .Columns = New ListColumn(Of String)() {New ListColumn(Of String)("name", "Name", Function(s) s)},
                    .Commands = New KitCommand() {
                        New KitCommand("add", "Add", Function(c) Task.CompletedTask) With {.Place = CommandPlace.Bar}}}

                Dim model = Assert.IsType(Of ListRowModel)(
                    RowModelFactory.Create(New ListSetting("l1", "List") With {.List = spec, .MaxRows = 6}, scope))

                Assert.Equal(RowArrangement.Wide, model.Arrangement)
                Assert.Equal(6, model.MaxRows)
                Assert.NotNull(model.Element)
                Assert.Same(model.Element, model.Element)
                Assert.Equal(6, model.Control.MaxRows)
                Assert.NotNull(model.CommandBar)
                Assert.False(model.IsRefused)
                model.Close()
            End Sub)
    End Sub

    <Fact>
    Public Sub Note_without_a_caption_is_named_by_its_text()
        Sta.Run(
            Sub()
                Dim scope As New RowScope(New ShellFixtureHost(), New FakeSession(), "p1")
                Dim bare As New InfoRowModel(New InfoSetting("i1", "") With {.Value = Function() "Read me"}, scope)
                Dim named As New InfoRowModel(New InfoSetting("i2", "State") With {.Value = Function() "Ready"}, scope)

                Assert.Equal("Read me", bare.AccessibleName)
                Assert.Equal("State", named.AccessibleName)
                Assert.Equal("Read me", bare.ToString())
                Assert.Equal("State", named.ToString())
                bare.Close()
                named.Close()
            End Sub)
    End Sub

    <Fact>
    Public Sub List_setting_without_a_list_says_so_in_the_row()
        Sta.Run(
            Sub()
                Dim host As New ShellFixtureHost()
                Dim model = Assert.IsType(Of ListRowModel)(
                    RowModelFactory.Create(New ListSetting("l2", "List"), New RowScope(host, New FakeSession(), "p1")))

                Assert.Null(model.Element)
                Assert.True(model.IsRefused)
            End Sub)
    End Sub

    <Fact>
    Public Sub Level_meter_clamps_formats_words_and_stops_timer_when_hidden_or_closed()
        Sta.Run(
            Sub()
                Dim host As New ShellFixtureHost()
                Dim scope As New RowScope(host, New FakeSession(), "p1")
                Dim peak As Double = 0.42
                Dim visible As Boolean = True

                Dim model = Assert.IsType(Of LevelMeterRowModel)(
                    RowModelFactory.Create(New LevelMeterSetting("air_level", "Level") With {
                        .Level = Function() peak,
                        .VisibleWhen = Function() visible
                    }, scope))

                Assert.Equal(RowArrangement.Stacked, model.Arrangement)
                Assert.Equal(0.42, model.Level, 4)
                Assert.Equal("42 %", model.ValueText)

                peak = 1.5
                model.Refresh()
                Assert.Equal(1.0, model.Level, 4)
                Assert.Equal("100 %", model.ValueText)

                peak = Double.NaN
                model.Refresh()
                Assert.Equal(0.0, model.Level, 4)
                Assert.Equal("0 %", model.ValueText)

                visible = False
                model.Reevaluate()
                Assert.False(model.IsShown)

                Dim custom = Assert.IsType(Of LevelMeterRowModel)(
                    RowModelFactory.Create(New LevelMeterSetting("air_custom", "Level") With {
                        .Level = Function() 0.25,
                        .ValueText = Function(v) "25 pct"
                    }, scope))
                Assert.Equal("25 pct", custom.ValueText)

                model.Close()
                custom.Close()
            End Sub)
    End Sub

    <Fact>
    Public Sub Kit_text_box_syncs_placeholder_to_editor_hooks()
        Sta.Run(
            Sub()
                Dim box As New KitTextBox With {.Placeholder = "Filter"}
                Assert.Equal("Filter", box.Placeholder)
                Assert.Equal("Filter", EditorHooks.GetPlaceholder(box))
            End Sub)
    End Sub

End Class
