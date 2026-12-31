Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System
Imports System.Linq
Imports Xunit

''' <summary>FMSWIN-1456: the window-free "My devices" list model.</summary>
Public Class MyDevicesListModelTests

    Private NotInheritable Class Rec
        Friend ReadOnly Id As String
        Friend ReadOnly Name As String
        Friend ReadOnly Program As String
        Friend ReadOnly Linked As Boolean
        Friend Sub New(id As String, name As String, program As String, linked As Boolean)
            Me.Id = id
            Me.Name = name
            Me.Program = program
            Me.Linked = linked
        End Sub
    End Class

    Private Shared Function Build(thisComputer As String, ParamArray items As Rec()) As MyDevicesList(Of Rec)
        Return MyDevicesListModel.Build(Of Rec)(items, Function(r) r.Id, Function(r) r.Name, Function(r) r.Program,
                                                Function(r) r.Linked, thisComputer)
    End Function

    <Fact>
    Public Sub Groups_by_computer_with_this_computer_first_then_by_name_and_programs_by_name()
        Dim list = Build("ZED",
            New Rec("1", "BOX (FMS Viewer)", "FMS Viewer", True),
            New Rec("2", "ZED (FMS Share)", "FMS Share", True),
            New Rec("3", "BOX (CyrFlip)", "CyrFlip", True),
            New Rec("4", "ALPHA", "FMS", True))
        Assert.Equal({"ZED", "ALPHA", "BOX"}, list.Groups.Select(Function(g) g.Title).ToArray())
        Assert.True(list.Groups(0).IsThisComputer)
        Assert.Equal({"3", "1"}, list.Groups(2).Members.Select(Function(r) r.Id).ToArray())
        Assert.Empty(list.NotLinked)
    End Sub

    <Fact>
    Public Sub Two_phones_with_one_name_stay_two_records_and_unlinked_records_are_set_apart()
        Dim list = Build("PC",
            New Rec("a", "Pixel 8", "FMS", True),
            New Rec("b", "Pixel 8", "FMS", True),
            New Rec("c", "Old PC (FMS Share)", "FMS Share", False))
        Assert.Equal(2, list.Groups.Single().Members.Count)
        Assert.Equal("c", list.NotLinked.Single().Id)
    End Sub

    <Fact>
    Public Sub No_records_give_no_groups_and_no_folded_set()
        Dim list = Build("PC")
        Assert.Empty(list.Groups)
        Assert.Empty(list.NotLinked)
    End Sub

    <Fact>
    Public Sub Update_hint_respects_thirty_day_limit_online_state_and_missing_last_seen()
        Dim now As New DateTimeOffset(2026, 12, 28, 12, 0, 0, TimeSpan.Zero)
        Dim seenJustInside As String = now.AddDays(-30).AddSeconds(1).ToString("o")
        Dim seenExactLimit As String = now.AddDays(-30).ToString("o")
        Dim seenJustOutside As String = now.AddDays(-30).AddSeconds(-1).ToString("o")
        Dim seenAncient As String = now.AddDays(-120).ToString("o")

        Assert.True(MyDevicesListModel.ShouldShowUpdateHint(True, False, seenJustInside, now))
        Assert.True(MyDevicesListModel.ShouldShowUpdateHint(True, False, seenExactLimit, now))
        Assert.False(MyDevicesListModel.ShouldShowUpdateHint(True, False, seenJustOutside, now))
        Assert.False(MyDevicesListModel.ShouldShowUpdateHint(True, False, seenAncient, now))
        Assert.False(MyDevicesListModel.ShouldShowUpdateHint(True, False, String.Empty, now))
        Assert.False(MyDevicesListModel.ShouldShowUpdateHint(True, False, "not-a-date", now))

        Assert.True(MyDevicesListModel.ShouldShowUpdateHint(True, True, String.Empty, now))
        Assert.True(MyDevicesListModel.ShouldShowUpdateHint(True, True, seenAncient, now))
        Assert.False(MyDevicesListModel.ShouldShowUpdateHint(False, True, seenJustInside, now))
    End Sub

    <Fact>
    Public Sub Link_screen_state_steps_through_both_choices_initial_inputs_and_sas()
        Dim start = LinkScreenState.Initial(String.Empty, hasSas:=False)
        Assert.Equal(LinkScreenChoice.None, start.Choice)
        Assert.Equal(LinkScreenStep.ChooseRole, start.CurrentStep)
        Assert.False(start.ShowOptInNote)
        Assert.False(start.ShowLinkCodeField)
        Assert.False(start.CanConfirm)
        Assert.False(start.CanGoBack)
        Assert.False(start.CanGoNext)

        ' Add-this-device-is-already-mine path
        Dim addStep1 = start.SelectChoice(LinkScreenChoice.AddMine)
        Assert.Equal(LinkScreenStep.OpenOtherDevice, addStep1.CurrentStep)
        Assert.True(addStep1.ShowOptInNote)
        Assert.False(addStep1.ShowLinkCodeField)
        Assert.False(addStep1.CanConfirm)
        Assert.True(addStep1.CanGoBack)
        Assert.True(addStep1.CanGoNext)

        Dim addStep2 = addStep1.NextStep()
        Assert.Equal(LinkScreenStep.ExchangeLink, addStep2.CurrentStep)
        Assert.True(addStep2.ShowOptInNote)
        Assert.False(addStep2.ShowLinkCodeField)
        Assert.False(addStep2.CanConfirm)
        Assert.False(addStep2.CanGoNext)
        Assert.Equal(LinkScreenStep.OpenOtherDevice, addStep2.PreviousStep().CurrentStep)
        Assert.Equal(LinkScreenStep.ChooseRole, addStep1.PreviousStep().CurrentStep)
        Assert.Equal(LinkScreenChoice.None, addStep1.PreviousStep().Choice)

        ' Join-this-device path with SAS step
        Dim joinWithSas = LinkScreenState.Initial(String.Empty, hasSas:=False)
        Dim joinStep1 = New LinkScreenState(LinkScreenChoice.None, LinkScreenStep.ChooseRole, True).SelectChoice(LinkScreenChoice.JoinMine)
        Dim joinStep2 = joinStep1.NextStep()
        Assert.Equal(LinkScreenStep.ExchangeLink, joinStep2.CurrentStep)
        Assert.False(joinStep2.ShowLinkCodeField)
        Assert.True(joinStep2.CanConfirm)
        Assert.True(joinStep2.CanGoNext)

        Dim joinPaste = joinStep2.OpenPasteCode()
        Assert.True(joinPaste.ShowLinkCodeField)
        Assert.True(joinPaste.CanConfirm)

        Dim confirmPicked = joinStep2.ConfirmPickedLink()
        Assert.Equal(LinkScreenStep.ConfirmLink, confirmPicked.CurrentStep)
        Assert.False(confirmPicked.ShowLinkCodeField)
        Assert.False(confirmPicked.IsDirectConfirm)
        Assert.True(confirmPicked.CanConfirm)
        Assert.True(confirmPicked.CanGoBack)
        Assert.Equal(LinkScreenStep.ExchangeLink, confirmPicked.PreviousStep().CurrentStep)
        Assert.False(confirmPicked.PreviousStep().ShowLinkCodeField)

        Dim joinStep3 = joinStep2.NextStep()
        Assert.Equal(LinkScreenStep.VerifyCode, joinStep3.CurrentStep)
        Assert.False(joinStep3.ShowLinkCodeField)
        Assert.True(joinStep3.CanConfirm)
        Assert.False(joinStep3.CanGoNext)
        Assert.Equal(LinkScreenStep.ExchangeLink, joinStep3.PreviousStep().CurrentStep)

        ' Direct entry shortcuts
        Dim directLink = LinkScreenState.Initial("FMSLINK1:abc", hasSas:=False)
        Assert.Equal(LinkScreenChoice.JoinMine, directLink.Choice)
        Assert.Equal(LinkScreenStep.ConfirmLink, directLink.CurrentStep)
        Assert.True(directLink.IsDirectConfirm)
        Assert.True(directLink.ShowOptInNote)
        Assert.False(directLink.ShowLinkCodeField)
        Assert.True(directLink.CanConfirm)
        Assert.False(directLink.CanGoBack)
        Assert.False(directLink.CanGoNext)
        Assert.Equal(LinkScreenStep.ConfirmLink, directLink.PreviousStep().CurrentStep)

        Dim directSas = LinkScreenState.Initial(String.Empty, hasSas:=True)
        Assert.Equal(LinkScreenStep.VerifyCode, directSas.CurrentStep)
        Assert.True(directSas.ShowOptInNote)
        Assert.True(directSas.CanConfirm)
        Assert.False(joinWithSas.CanGoNext)
        Assert.Equal("1. Step", LinkScreenState.NumberedStepText(1, "Step"))
    End Sub

    <Fact>
    Public Sub Link_screen_state_join_only_locks_to_join_path_and_blocks_back_to_choose_role()
        Dim start = LinkScreenState.Initial(String.Empty, hasSas:=False, joinOnly:=True)
        Assert.True(start.JoinOnly)
        Assert.Equal(LinkScreenChoice.JoinMine, start.Choice)
        Assert.Equal(LinkScreenStep.OpenOtherDevice, start.CurrentStep)
        Assert.True(start.ShowOptInNote)
        Assert.False(start.CanGoBack)
        Assert.True(start.CanGoNext)

        ' PreviousStep and SelectChoice never return to ChooseRole or AddMine.
        Assert.Equal(LinkScreenStep.OpenOtherDevice, start.PreviousStep().CurrentStep)
        Dim forcedAdd = start.SelectChoice(LinkScreenChoice.AddMine)
        Assert.True(forcedAdd.JoinOnly)
        Assert.Equal(LinkScreenChoice.JoinMine, forcedAdd.Choice)
        Assert.Equal(LinkScreenStep.OpenOtherDevice, forcedAdd.CurrentStep)
        Dim forcedNone = start.SelectChoice(LinkScreenChoice.None)
        Assert.True(forcedNone.JoinOnly)
        Assert.Equal(LinkScreenChoice.JoinMine, forcedNone.Choice)
        Assert.Equal(LinkScreenStep.OpenOtherDevice, forcedNone.CurrentStep)

        ' Next reaches ExchangeLink and Back stops at OpenOtherDevice.
        Dim step2 = start.NextStep()
        Assert.True(step2.JoinOnly)
        Assert.Equal(LinkScreenStep.ExchangeLink, step2.CurrentStep)
        Assert.False(step2.ShowLinkCodeField)
        Assert.True(step2.OpenPasteCode().ShowLinkCodeField)
        Assert.True(step2.CanConfirm)
        Assert.True(step2.CanGoBack)
        Dim backTo1 = step2.PreviousStep()
        Assert.Equal(LinkScreenStep.OpenOtherDevice, backTo1.CurrentStep)
        Assert.False(backTo1.CanGoBack)

        ' Direct link input in joinOnly mode opens directly on ConfirmLink with no Back button.
        Dim direct = LinkScreenState.Initial("FMSLINK1:abc", hasSas:=False, joinOnly:=True)
        Assert.True(direct.JoinOnly)
        Assert.Equal(LinkScreenStep.ConfirmLink, direct.CurrentStep)
        Assert.True(direct.IsDirectConfirm)
        Assert.False(direct.ShowLinkCodeField)
        Assert.False(direct.CanGoBack)
        Assert.Equal(LinkScreenStep.ConfirmLink, direct.PreviousStep().CurrentStep)
    End Sub

    Private NotInheritable Class TimedRec
        Friend ReadOnly Id As String
        Friend ReadOnly Name As String
        Friend ReadOnly Program As String
        Friend ReadOnly Linked As Boolean
        Friend ReadOnly Online As Boolean
        Friend ReadOnly LastSeen As String
        Friend Sub New(id As String, name As String, program As String, linked As Boolean, online As Boolean, lastSeen As String)
            Me.Id = id
            Me.Name = name
            Me.Program = program
            Me.Linked = linked
            Me.Online = online
            Me.LastSeen = lastSeen
        End Sub
    End Class

    <Fact>
    Public Sub Equal_names_order_online_and_newest_first_and_fold_only_older_offline_duplicates()
        Dim now As New DateTimeOffset(2026, 12, 29, 10, 0, 0, TimeSpan.Zero)
        Dim items As TimedRec() = {
            New TimedRec("dead-old", "STAGING (FMS Viewer)", "FMS Viewer", True, False, now.AddHours(-2).ToString("o")),
            New TimedRec("dead-newer", "STAGING (FMS Viewer)", "FMS Viewer", True, False, now.AddMinutes(-15).ToString("o")),
            New TimedRec("live-1", "BOX (FMS Viewer)", "FMS Viewer", True, True, now.AddMinutes(-10).ToString("o")),
            New TimedRec("live-2", "BOX (FMS Viewer)", "FMS Viewer", True, True, now.AddMinutes(-1).ToString("o")),
            New TimedRec("dead-box", "BOX (FMS Viewer)", "FMS Viewer", True, False, now.AddHours(-1).ToString("o"))}

        Dim list = MyDevicesListModel.Build(Of TimedRec)(
            items,
            Function(r) r.Id,
            Function(r) r.Name,
            Function(r) r.Program,
            Function(r) r.Linked,
            "OWN",
            Function(r) r.Online,
            Function(r) r.LastSeen)

        Dim boxGroup = list.Groups.Single(Function(g) g.Title = "BOX")
        Assert.Equal({"live-2", "live-1"}, boxGroup.Members.Select(Function(r) r.Id).ToArray())
        Dim stagingGroup = list.Groups.Single(Function(g) g.Title = "STAGING")
        Assert.Equal({"dead-newer"}, stagingGroup.Members.Select(Function(r) r.Id).ToArray())
        Assert.Equal({"dead-box", "dead-old"}, list.FoldedDuplicates.Select(Function(r) r.Id).ToArray())
    End Sub

    <Fact>
    Public Sub Long_unseen_filter_picks_only_offline_over_30_days_or_missing_last_seen()
        Dim now As New DateTimeOffset(2026, 12, 29, 10, 0, 0, TimeSpan.Zero)
        Dim items As TimedRec() = {
            New TimedRec("online-no-ts", "A", "FMS", False, True, String.Empty),
            New TimedRec("recent", "B", "FMS", False, False, now.AddDays(-5).ToString("o")),
            New TimedRec("old", "C", "FMS", False, False, now.AddDays(-31).ToString("o")),
            New TimedRec("missing", "D", "FMS", False, False, String.Empty)}
        Dim picked = MyDevicesListModel.LongUnseenOf(items, Function(r) r.Online, Function(r) r.LastSeen, now)
        Assert.Equal({"old", "missing"}, picked.Select(Function(r) r.Id).ToArray())
    End Sub

    <Fact>
    Public Sub ComputerName_strips_display_and_localized_program_suffixes_and_groups_into_one_row()
        Assert.Equal("SZAMEDIA", MyDevicesListModel.ComputerName("SZAMEDIA - Fast Media Sorter & Sharing for Windows"))
        Assert.Equal("SZAMEDIA", MyDevicesListModel.ComputerName("SZAMEDIA (FMS Share) - Fast Media Sorter & Sharing for Windows"))
        Assert.Equal("W25", MyDevicesListModel.ComputerName("W25 - FileDO Commander"))
        Assert.Equal("PIXEL", MyDevicesListModel.ComputerName("PIXEL - Fast Media Sorter & Organizer для часов"))
        Assert.Equal("MARK", MyDevicesListModel.ComputerName("MARK (просмотрщик)"))
        Assert.Equal("MARK", MyDevicesListModel.ComputerName("MARK (viewer)"))
        Assert.Equal("MARK", MyDevicesListModel.ComputerName("MARK (Переглядач)"))
        Assert.Equal("MARK", MyDevicesListModel.ComputerName("MARK (Betrachter)"))
        Assert.Equal("MARK", MyDevicesListModel.ComputerName("MARK (Visualizzatore)"))
        Assert.Equal("MARK", MyDevicesListModel.ComputerName("MARK (Visor)"))
        Assert.Equal("MARK", MyDevicesListModel.ComputerName("MARK (Visionneuse)"))
        Assert.Equal("MARK", MyDevicesListModel.ComputerName("MARK (Visualizador)"))
        Assert.Equal("MARK", MyDevicesListModel.ComputerName("MARK (العارض)"))
        Assert.Equal("MARK", MyDevicesListModel.ComputerName("MARK (व्यूअर)"))
        Assert.Equal("MARK", MyDevicesListModel.ComputerName("MARK (ভিউয়ার)"))
        Assert.Equal("MARK", MyDevicesListModel.ComputerName("MARK (ویوئر)"))
        Assert.Equal("MARK", MyDevicesListModel.ComputerName("MARK (查看器)"))
        Assert.Equal("MARK", MyDevicesListModel.ComputerName("MARK（查看器）"))
        Assert.Equal("MARK", MyDevicesListModel.ComputerName("MARK (Менеджер общего доступа)"))
        Assert.Equal("MARK", MyDevicesListModel.ComputerName("MARK (Share Manager)"))

        ' Non-program parentheses and suffix-only names stay intact.
        Assert.Equal("Galaxy Tab A (8.0"", 2019)", MyDevicesListModel.ComputerName("Galaxy Tab A (8.0"", 2019)"))
        Assert.Equal("Phone (Work)", MyDevicesListModel.ComputerName("Phone (Work)"))
        Assert.Equal("MARK (Home)", MyDevicesListModel.ComputerName("MARK (Home)"))
        Assert.Equal("Office-PC", MyDevicesListModel.ComputerName("Office-PC"))
        Assert.Equal("(viewer)", MyDevicesListModel.ComputerName("(viewer)"))

        Dim now As New DateTimeOffset(2026, 12, 29, 23, 0, 0, TimeSpan.Zero)
        Dim list = MyDevicesListModel.Build(Of TimedRec)(
            {
                New TimedRec("share-id", "MARK", "fms-windows", True, True, now.ToString("o")),
                New TimedRec("legacy-viewer-id", "MARK (просмотрщик)", "fms-windows", True, False, now.AddHours(-1).ToString("o"))
            },
            Function(r) r.Id,
            Function(r) r.Name,
            Function(r) r.Program,
            Function(r) r.Linked,
            "HW11",
            Function(r) r.Online,
            Function(r) r.LastSeen)

        Dim markGroup = Assert.Single(list.Groups)
        Assert.Equal("MARK", markGroup.Title)
        Assert.Equal({"share-id", "legacy-viewer-id"}, markGroup.Members.Select(Function(r) r.Id).ToArray())
    End Sub

End Class
