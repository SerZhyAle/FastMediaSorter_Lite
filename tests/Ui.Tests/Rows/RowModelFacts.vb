Option Strict On

Imports Fms.UiKit.Model
Imports Fms.UiKit.Rows
Imports Ui.Tests.Fixtures
Imports Ui.Tests.Rows
Imports Xunit

<Trait("Kind", "UiKit")>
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

        ' ListSetting still throws NotSupportedException while KitList is absent
        Assert.Throws(Of NotSupportedException)(Function() RowModelFactory.Create(New ListSetting("l1", "List"), scope))
    End Sub

End Class
