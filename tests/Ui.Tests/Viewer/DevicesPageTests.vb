Option Strict On

Imports System.Collections.Generic
Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows.Automation
Imports System.Windows.Controls
Imports System.Windows.Media
Imports System.Windows.Media.Imaging
Imports fmsl
Imports Sza.UiKit.Dialogs
Imports Sza.UiKit.Model
Imports Sza.UiKit.Rows
Imports Ui.Tests.Fixtures
Imports Ui.Tests.Rows
Imports Xunit

''' <summary>FMSWIN-0479 / 20-E1: Devices page gate, columns, commands, details pane and confirmations.</summary>
<Collection("UiSerial")>
<Trait("Kind", "UiModel")>
Public NotInheritable Class DevicesPageTests

    <Fact>
    Public Sub Node_is_absent_when_exchange_gate_is_shut_and_ready_when_open()
        Dim fx As New ViewerFixture()
        fx.SettingsHost.ExchangeEnabled = False
        Dim node = DevicesPage.Node(fx.Context())
        Assert.Equal("devices", node.Id)
        Assert.Equal("exchange-account", node.Part)
        Assert.Equal(Availability.Absent, node.Availability.Invoke())

        fx.SettingsHost.ExchangeEnabled = True
        Assert.Equal(Availability.Ready, node.Availability.Invoke())
    End Sub

    <Fact>
    Public Async Function List_declares_ten_commands_three_columns_and_account_details() As Task
        Dim fx As New ViewerFixture()
        Dim backend = fx.SettingsHost.CreateDevicesBackend()
        Dim page = DevicesPage.Build(fx.Context(), backend)
        Dim list = Assert.IsType(Of ListSpec(Of DeviceListRow))(page.List)

        Assert.Equal({"name", "device", "state"}, list.Columns.Select(Function(c) c.Id).ToArray())
        Assert.All(list.Columns, Sub(c) Assert.False(c.Sortable))
        Assert.Equal(
            {"devices_add", "devices_attach_all", "devices_sign_in_again", "devices_diagnose",
             "devices_update_address", "devices_hand_on", "devices_change_password",
             "devices_save_standard", "devices_read_standard", "devices_sign_out"},
            list.Commands.Select(Function(k) k.Id).ToArray())

        Dim rows = Await list.Load.Invoke(CancellationToken.None)
        Assert.Single(rows)
        Assert.True(list.Checked.Invoke(rows(0)))

        Dim details = list.Details.Invoke(rows(0))
        Assert.Single(details)
        Assert.Equal("account", details(0).Id)
        Assert.Equal({"devices_d_server", "devices_d_login", "devices_d_state", "devices_d_auto"},
                     details(0).Rows.Select(Function(r) r.Id).ToArray())

        Dim autoRow = Assert.IsType(Of StateSetting)(details(0).Rows.Single(Function(r) r.Id = "devices_d_auto"))
        Assert.Equal(Localization.T("выключено"), autoRow.Text.Invoke())
        Await autoRow.Command.Run.Invoke(New CommandContext(Array.Empty(Of String)(), Array.Empty(Of Object)(), Nothing))
        Assert.Equal(Localization.T("включено"), autoRow.Text.Invoke())
    End Function

    <Fact>
    Public Sub Confirm_questions_have_expected_defaults_and_named_verbs()
        Dim updateQ = DevicesPage.UpdateAddressQuestion("old:443", "new:443")
        Assert.Equal("q.devices-update-address", updateQ.Id)
        Assert.True(updateQ.Answers.Single(Function(a) a.Id = "ok").IsDefault)
        Assert.Equal(Localization.T("Отмена"), updateQ.Answers.Single(Function(a) a.Id = "cancel").Caption)
        Assert.Equal(ExchangeEntryText.UpdateAddressButton(), updateQ.Answers.Single(Function(a) a.Id = "ok").Caption)
        Assert.DoesNotContain(updateQ.Answers, Function(a) a.Caption = Localization.T("Да") OrElse a.Caption = Localization.T("Нет"))

        Dim signOutQ = DevicesPage.SignOutQuestion("Home", "alex")
        Assert.Equal("q.devices-sign-out", signOutQ.Id)
        Assert.True(signOutQ.Answers.Single(Function(a) a.Id = "cancel").IsDefault)
        Assert.Equal(AnswerRole.Destructive, signOutQ.Answers.Single(Function(a) a.Id = "signout").Role)
        Assert.Equal(Localization.T("Отмена"), signOutQ.Answers.Single(Function(a) a.Id = "cancel").Caption)
        Assert.Equal(ExchangeEntryText.SignOutButton(), signOutQ.Answers.Single(Function(a) a.Id = "signout").Caption)
        Assert.DoesNotContain(signOutQ.Answers, Function(a) a.Caption = Localization.T("Да") OrElse a.Caption = Localization.T("Нет"))
    End Sub

    ''' <summary>FMSWIN-0773: "attach everything listed" names each folder it left alone under its device, with the reason.</summary>
    <Fact>
    Public Sub Attach_all_report_names_every_skipped_folder_with_its_reason()
        Dim skipped As New List(Of ExchangeSkippedFolder) From {
            New ExchangeSkippedFolder("Camera", "Phone", ExchangeAttachOutcome.PinNeeded, deviceOnline:=True),
            New ExchangeSkippedFolder("Photos", "Home PC", ExchangeAttachOutcome.NoAccess, deviceOnline:=False),
            New ExchangeSkippedFolder("Music", "Phone", ExchangeAttachOutcome.Unusable, deviceOnline:=True)}
        Dim result As New ExchangeAttachAllResult(True, 2, 0, skipped)
        Dim report As ReportDialog = DevicesPage.AttachAllReport(result)
        Assert.Equal("devices-attach-report", report.Id)
        Assert.Equal(ExchangeEntryText.AttachAllLine(result), report.Summary)
        Assert.Equal({"Phone", "Home PC"}, report.Sections.Select(Function(s) s.Caption).ToArray())
        Assert.Equal({"Camera", "Music"}, report.Sections(0).Lines.Select(Function(l) l.Label).ToArray())
        For Each folder As ExchangeSkippedFolder In skipped
            Dim line = report.Sections.SelectMany(Function(s) s.Lines).Single(Function(l) l.Label = folder.FolderName)
            Assert.Equal(ExchangeResourceText.SkipReason(folder), line.Value)
            Assert.False(String.IsNullOrWhiteSpace(line.Value))
        Next
        Assert.NotEmpty(DevicesPage.SampleAttachAllReport().Sections)
    End Sub

    ''' <summary>FMSWIN-0810: save and read settings for other devices are enabled with no folder row selected when a sole connected account offers settings.</summary>
    <Fact>
    Public Sub Standard_commands_are_enabled_without_selection_when_sole_account_offers_settings()
        Dim fx As New ViewerFixture()
        Dim backend = fx.SettingsHost.CreateDevicesBackend()
        Dim page = DevicesPage.Build(fx.Context(), backend)
        Dim list = Assert.IsType(Of ListSpec(Of DeviceListRow))(page.List)
        Dim emptySelection As New CommandContext(Array.Empty(Of String)(), Array.Empty(Of Object)(), Nothing)

        For Each cmdId As String In {"devices_save_standard", "devices_read_standard"}
            Dim cmd = list.Commands.Single(Function(k) k.Id = cmdId)
            Assert.False(cmd.NeedsSelection)
            Assert.False(cmd.SingleSelection)
            Assert.True(cmd.CanRun.Invoke(emptySelection), cmdId & " must be enabled without row selection")
        Next

        Dim emptyBackend = New FixtureDevicesBackend(empty:=True)
        Dim emptyPage = DevicesPage.Build(fx.Context(), emptyBackend)
        Dim emptyList = Assert.IsType(Of ListSpec(Of DeviceListRow))(emptyPage.List)
        For Each cmdId As String In {"devices_save_standard", "devices_read_standard"}
            Dim cmd = emptyList.Commands.Single(Function(k) k.Id = cmdId)
            Assert.False(cmd.CanRun.Invoke(emptySelection), cmdId & " must be disabled when no account is connected")
        Next
    End Sub

    <Fact>
    Public Async Function MyDevices_moves_to_external_control_grouped_with_folded_not_linked_and_devices_page_keeps_one_open_action() As Task
        Dim fx As New ViewerFixture()
        Dim backend As New FixtureDevicesBackend(empty:=False)
        Dim ownPeer As New ViewerMyDeviceItem(
            "entry-1", "dev-own", "Zed PC (FMS Share)", "fms-windows", ExchangeWire.PresenceOnline, "",
            ExchangeKitMyDeviceStatus.LinkedMember, 2UI, False, "", True, True)
        Dim peerWithStorage As New ViewerMyDeviceItem(
            "entry-1", "dev-a", "Alpha PC (FMS Viewer)", "fms-windows", ExchangeWire.PresenceOnline, "",
            ExchangeKitMyDeviceStatus.LinkedMember, 2UI, True, "res-1", True, True)
        Dim peerNoStorage As New ViewerMyDeviceItem(
            "entry-1", "dev-b", "Alpha PC (CyrFlip)", "cyrflip", ExchangeWire.PresenceOffline, "2026-12-26T10:00:00Z",
            ExchangeKitMyDeviceStatus.LinkedMember, 2UI, False, "", True, True)
        Dim oldPeer As New ViewerMyDeviceItem(
            "entry-1", "dev-old", "Old Phone", "fms-android", ExchangeWire.PresenceOnline, "",
            ExchangeKitMyDeviceStatus.UpdateNeeded, 0UI, False, "", False, False)
        Dim stalePeer As New ViewerMyDeviceItem(
            "entry-1", "dev-stale", "Stale Tablet", "fms-android", ExchangeWire.PresenceOffline,
            DateTimeOffset.UtcNow.AddDays(-45).ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ", System.Globalization.CultureInfo.InvariantCulture),
            ExchangeKitMyDeviceStatus.UpdateNeeded, 0UI, False, "", False, False)
        Dim roguePeer As New ViewerMyDeviceItem(
            "entry-1", "dev-rogue", "Leftover PC", "fms-windows", ExchangeWire.PresenceOffline, "2026-12-20T09:00:00Z",
            ExchangeKitMyDeviceStatus.UnlinkedAccountDevice, 0UI, False, "", False, False)
        backend.CustomMyDevicesSnapshot = New ViewerMyDevicesSnapshot(
            1, True, RemoteControlAccessMode.Personal, True, True,
            {peerWithStorage, peerNoStorage, ownPeer}, {oldPeer, stalePeer, roguePeer}, "entry-1", "Zed PC (FMS Viewer)")

        Dim emptyCtx As New CommandContext(Array.Empty(Of String)(), Array.Empty(Of Object)(), Nothing)

        ' Settings page caption is not "My devices", keeps one open action at its top and no second list of linked devices.
        Dim devNode = DevicesPage.Node(fx.Context())
        Assert.Equal(ExchangeResourceText.SectionTitle(), devNode.Caption)
        Assert.NotEqual(ExternalControlWords.Text(ExternalControlKeys.MyDevices), devNode.Caption)

        Dim page = DevicesPage.Build(fx.Context(), backend)
        Assert.DoesNotContain(page.Above, Function(g) g.Id = ExternalControlElementIds.MyDevices)
        Dim openGroup = page.[Shared](0)
        Assert.Equal("my-devices-open", openGroup.Id)
        Dim openRow = Assert.IsType(Of ActionSetting)(openGroup.Rows.Single(Function(r) r.Id = "my-devices-row"))
        Dim openCmd = openRow.Commands.Single(Function(c) c.Id = ExternalControlElementIds.MyDevices)
        Await openCmd.Run.Invoke(emptyCtx)
        Assert.Contains("OpenMyDevices", fx.SettingsHost.Calls)

        ' Standalone My devices window hosts one row per other computer (this computer excluded) with folded not-linked records.
        Assert.Equal(ExternalControlWords.Text(ExternalControlKeys.MyDevices), MyDevicesPage.Window(fx.Context()).Title.Invoke())
        Dim ecPage = MyDevicesPage.Build(fx.Context(), backend, fx.SettingsHost.CreateExternalControlPorts())
        Assert.Equal(ExternalControlElementIds.MyDevices, ecPage.Groups(0).Id)
        Assert.Equal(ExternalControlElementIds.MyDevicesUnlinked, ecPage.Groups(1).Id)
        Dim myDevGroup = ecPage.Groups(0)
        Assert.True(myDevGroup.InitiallyOpen)
        Assert.Equal({ExternalControlElementIds.MyDevicesAdd, ExternalControlElementIds.MyDevicesLog, "my-devices-sign-out"},
                     myDevGroup.Commands.Select(Function(c) c.Id).ToArray())

        Dim rows = myDevGroup.DynamicRows.Invoke()
        Assert.Contains(rows, Function(r) r.Id = ExternalControlElementIds.MyDevicesUpgradeOffer)
        Assert.Contains(rows, Function(r) r.Id = ExternalControlElementIds.MyDevicesServerUpdate)
        Assert.DoesNotContain(rows, Function(r) r.Id = ExternalControlElementIds.MyDevicesUpdateDevice)

        ' This computer (Zed PC) is excluded; Alpha PC appears as one row with Open files and More menu (no direct Manage/Remove).
        Dim computerRows = rows.OfType(Of ActionSetting)().Where(Function(r) r.Id.StartsWith("my-device.", StringComparison.Ordinal)).ToArray()
        Dim row1 = Assert.Single(computerRows)
        Assert.Equal(ExternalControlElementIds.MyDevice(1), row1.Id)
        Assert.Equal("Alpha PC", row1.Caption)
        Assert.Equal({ExternalControlElementIds.MyDeviceOpenFiles(1)},
                     row1.Commands.Select(Function(c) c.Id).ToArray())
        Assert.NotNull(row1.Command)
        Assert.Equal(ExternalControlElementIds.MyDevice(1) & ".more", row1.Command.Id)
        Assert.DoesNotContain(rows, Function(r) r.Caption.Contains("Zed PC"))

        Await row1.Commands(0).Run.Invoke(emptyCtx)
        Assert.Contains("OpenPeerFiles:entry-1:dev-a", backend.Actions)

        ' Manage (submenu for multi-program computer) and Remove live in the More menu.
        Dim list = ViewerCircleModel.GroupSnapshot(backend.CustomMyDevicesSnapshot, Environment.MachineName)
        Dim alphaComp = Assert.Single(LinkScreenDialogs.OtherComputers(
            list,
            Function(m) m.DisplayLabel(), Function(m) m.PresenceText(),
            Function(m) m.IsOnline, Function(m) m.HasOfferedStorage,
            foldersOnlyCount:=Function(m) m.FoldersOnlyCount,
            hasOpenDrive:=Function(m) m.OfferedDriveCount > 0,
            offeredDriveCount:=Function(m) m.OfferedDriveCount,
            offeredFolderCount:=Function(m) m.OfferedFolderCount))
        Dim menuCmds = MyDevicesPage.BuildComputerMenuCommands(1, alphaComp, backend)
        ' FMSWIN-1595: a computer with several programs also offers removing just one of them.
        Assert.Equal({ExternalControlElementIds.MyDeviceControl(1), ExternalControlElementIds.MyDeviceRemove(1),
                      ExternalControlElementIds.MyDeviceRemove(1) & ".program"},
                     menuCmds.Select(Function(c) c.Id).ToArray())
        Assert.NotNull(menuCmds(0).Submenu)
        Dim subCmds = menuCmds(0).Submenu.Invoke()
        Assert.Equal(2, subCmds.Length)
        Await subCmds(1).Run.Invoke(emptyCtx)
        Assert.Contains("OpenPeerControl:dev-a", backend.Actions)
        Await menuCmds(1).Run.Invoke(emptyCtx)
        Dim removedAll = Assert.Single(backend.Actions, Function(a) a.StartsWith("RemoveCircleMembers:", StringComparison.Ordinal))
        Assert.Contains("entry-1:dev-a", removedAll)
        Assert.Contains("entry-1:dev-b", removedAll)

        ' Folded "Not linked" group carries every unlinked record with destructive Remove + revoke confirmation, and update hint only for non-long-unseen UpdateNeeded.
        Dim unlinkedGroup = ecPage.Groups(1)
        Assert.False(unlinkedGroup.InitiallyOpen)
        Assert.True(unlinkedGroup.HideWhenEmpty)
        Dim unlinkedRows = unlinkedGroup.DynamicRows.Invoke()
        Dim hintRow = Assert.IsType(Of InfoSetting)(unlinkedRows.Single(Function(r) r.Id = ExternalControlElementIds.MyDevicesUpdateDevice))
        Assert.Contains("Old Phone", hintRow.Caption)
        Dim unlinked1 = Assert.IsType(Of ActionSetting)(unlinkedRows.Single(Function(r) r.Id = ExternalControlElementIds.MyDevicesUnlinked & ".row"))
        Dim unlinked2 = Assert.IsType(Of ActionSetting)(unlinkedRows.Single(Function(r) r.Id = ExternalControlElementIds.MyDevicesUnlinked & ".row.2"))
        Dim unlinked3 = Assert.IsType(Of ActionSetting)(unlinkedRows.Single(Function(r) r.Id = ExternalControlElementIds.MyDevicesUnlinked & ".row.3"))
        Assert.Equal(ExternalControlElementIds.MyDevicesRemove, unlinked1.Commands(0).Id)
        Assert.Equal(ExternalControlElementIds.MyDevicesRemove & ".2", unlinked2.Commands(0).Id)
        Assert.Equal(ExternalControlElementIds.MyDevicesRemove & ".3", unlinked3.Commands(0).Id)
        Dim confirmQ = Assert.IsType(Of QuestionDialog)(unlinked1.Commands(0).Confirm.Invoke(emptyCtx))
        Assert.Equal(ExternalControlDialogs.RemoveMyDeviceDialogId, confirmQ.Id)
        Assert.Equal(ExternalControlWords.TextF(ExternalControlKeys.MyDevicesRemoveTitle, "Leftover PC"), confirmQ.Message)
        Assert.Equal(ExternalControlWords.Text(ExternalControlKeys.MyDevicesRemoveBody), confirmQ.Detail)
        Assert.True(confirmQ.Answers.Single(Function(a) a.Id = "cancel").IsDefault)
        Assert.Equal(AnswerRole.Destructive, confirmQ.Answers.Single(Function(a) a.Id = ExternalControlKeys.MyDevicesRemove).Role)
        Await unlinked1.Commands(0).Run.Invoke(emptyCtx)
        Assert.Contains("RemoveAccountDevice:entry-1:dev-rogue", backend.Actions)

        ' External control window stays separate and links to My devices (no duplicate inline list).
        Dim extCtrlPage = ExternalControlPage.Build(fx.Context(), fx.SettingsHost.CreateExternalControlPorts(), backend)
        Assert.Equal("my-devices-link", extCtrlPage.Groups(0).Id)
        Dim t1Group = extCtrlPage.Groups.Single(Function(g) g.Id = ExternalControlKeys.T1)
        Dim personalRow = Assert.IsType(Of InfoSetting)(t1Group.Rows.Single(Function(r) r.Id = "ec-personal"))
        Assert.Null(personalRow.Command)

        ' Empty unlinked set leaves Not linked empty so HideWhenEmpty hides it.
        backend.CustomMyDevicesSnapshot = New ViewerMyDevicesSnapshot(
            1, True, RemoteControlAccessMode.Personal, False, False,
            {ownPeer}, Array.Empty(Of ViewerMyDeviceItem)(), "entry-1", "Zed PC (FMS Viewer)")
        Assert.Empty(unlinkedGroup.DynamicRows.Invoke())

        Dim modeGroup = page.Above.Single(Function(g) g.Id = "access-mode-advanced")
        Assert.False(modeGroup.InitiallyOpen)
        Dim modeChoice = Assert.IsType(Of ChoiceSetting)(modeGroup.Rows.Single(Function(r) r.Id = ExternalControlElementIds.AccessMode))
        Assert.Equal({ExternalControlElementIds.AccessModePersonal, ExternalControlElementIds.AccessModeStrict},
                     modeChoice.Choices.Invoke().Select(Function(c) c.AutomationId).ToArray())
        Assert.Contains(modeGroup.Rows, Function(r) r.Id = ExternalControlElementIds.AccessModeNote)
        modeChoice.Write.Invoke("personal")
        Assert.Equal(RemoteControlAccessMode.Personal, backend.GetAccessMode())

        ' Guided link-screen (WINDOW.md 0.36): two choices, numbered steps, short button verbs, wide link-code-field, no access-mode.
        Dim linkDlg = ViewerLinkDeviceDialog.CreateDialog(Nothing, hasCamera:=True)
        Assert.Equal(ExternalControlElementIds.LinkScreen, linkDlg.Id)
        Assert.Equal(DialogWidth.Wide, linkDlg.Width)
        Assert.Empty(linkDlg.Commands)
        Dim allIds = linkDlg.Groups.SelectMany(Function(g) If(g.Rows, Array.Empty(Of SettingBase)())).Select(Function(r) r.Id).ToArray()
        Assert.Contains(ExternalControlElementIds.LinkOptInNote, allIds)
        Assert.Contains(ExternalControlElementIds.LinkSasPrompt, allIds)
        Assert.Contains(ExternalControlElementIds.LinkSasCode, allIds)
        Assert.DoesNotContain(ExternalControlElementIds.AccessMode, allIds)

        Dim choiceGrp = linkDlg.Groups.Single(Function(g) g.Id = "link-choice")
        Dim optInGrp = linkDlg.Groups.Single(Function(g) g.Id = "link-opt-in")
        Dim joinExGrp = linkDlg.Groups.Single(Function(g) g.Id = "link-join-exchange")
        Dim navGrp = linkDlg.Groups.Single(Function(g) g.Id = "link-nav")
        Assert.True(choiceGrp.VisibleWhen.Invoke())
        Assert.False(optInGrp.VisibleWhen.Invoke())
        Assert.False(joinExGrp.VisibleWhen.Invoke())
        ' FMSWIN-1489: the confirm answer exists only on a step that links.
        Assert.Equal(AnswerRole.Cancel, Assert.Single(linkDlg.Answers).Role)

        Assert.Equal("link-join-mine-row", choiceGrp.Rows(0).Id)
        Assert.Equal("link-add-mine-row", choiceGrp.Rows(1).Id)
        Dim joinChoiceCmd = choiceGrp.Rows.OfType(Of ActionSetting)().SelectMany(Function(r) r.Commands).Single(Function(c) c.Id = ExternalControlElementIds.LinkJoinMine)
        Dim addChoiceCmd = choiceGrp.Rows.OfType(Of ActionSetting)().SelectMany(Function(r) r.Commands).Single(Function(c) c.Id = ExternalControlElementIds.LinkAddMine)
        Assert.Equal(CommandRank.Primary, joinChoiceCmd.Rank)
        Assert.NotEqual(CommandRank.Primary, addChoiceCmd.Rank)
        Assert.DoesNotContain(linkDlg.Groups, Function(g) g.Id = "link-add-open")
        Assert.DoesNotContain(linkDlg.Groups, Function(g) g.Id = "link-add-exchange")

        Await joinChoiceCmd.Run.Invoke(emptyCtx)
        Dim joinOpenGrp = linkDlg.Groups.Single(Function(g) g.Id = "link-join-open")
        Assert.Equal(LinkScreenState.NumberedStepText(1, ExternalControlWords.Text(ExternalControlKeys.LinkStepJoinOpen)),
                     DirectCast(joinOpenGrp.Rows.Single(), InfoSetting).Value.Invoke())
        Assert.DoesNotContain("choose to add another",
                               DirectCast(joinOpenGrp.Rows.Single(), InfoSetting).Value.Invoke(),
                               StringComparison.OrdinalIgnoreCase)
        Await DirectCast(navGrp.DynamicRows.Invoke().Single(), ActionSetting).Commands.Single(Function(c) c.Id = ExternalControlElementIds.LinkStepNext).Run.Invoke(emptyCtx)
        Assert.True(joinExGrp.VisibleWhen.Invoke())
        Assert.Equal(ExternalControlElementIds.LinkQrScan, Assert.IsType(Of ActionSetting)(joinExGrp.Rows.Single(Function(r) r.Id = ExternalControlElementIds.LinkStepJoinQr)).Commands.Single().Id)
        Assert.Equal(ExternalControlElementIds.LinkFileOpen, Assert.IsType(Of ActionSetting)(joinExGrp.Rows.Single(Function(r) r.Id = ExternalControlElementIds.LinkStepJoinFile)).Commands.Single().Id)
        Dim codeField = Assert.IsType(Of TextSetting)(joinExGrp.Rows.Single(Function(r) r.Id = ExternalControlElementIds.LinkCodeField))
        Assert.Equal(ExternalControlWords.Text(ExternalControlKeys.LinkCodeField), codeField.Caption)
        Assert.True(codeField.Lines >= 2)
        Assert.False(codeField.VisibleWhen.Invoke())
        Dim pasteRow = Assert.IsType(Of ActionSetting)(joinExGrp.Rows.Single(Function(r) r.Id = LinkScreenDialogs.PasteCodeRowId))
        Await pasteRow.Commands.Single(Function(c) c.Id = LinkScreenDialogs.PasteCodeCommandId).Run.Invoke(emptyCtx)
        Assert.True(codeField.VisibleWhen.Invoke())
        Assert.False(pasteRow.VisibleWhen.Invoke())
        Assert.Contains(linkDlg.Answers, Function(a) a.Id = ExternalControlElementIds.LinkConfirm)
        Assert.Single(joinExGrp.Rows, Function(r) r.Caption.StartsWith("2. ", StringComparison.Ordinal))

        ' The window after a link: this computer by its account name, never as one of the others.
        Dim doneDlg = ViewerLinkDeviceDialog.CreateDoneDialog(backend.CustomMyDevicesSnapshot)
        Assert.Equal(LinkScreenDialogs.DoneId, doneDlg.Id)
        Assert.Contains("Zed PC", doneDlg.Summary)
        Assert.DoesNotContain(doneDlg.Sections.SelectMany(Function(s) s.Lines), Function(l) l.Label = "Zed PC")

        Dim sasEditor = ViewerLinkDeviceDialog.CreateDialog(Nothing, activeSas:=New ViewerLinkSasState("Pixel 8", "123456"))
        Assert.True(sasEditor.Groups.Single(Function(g) g.Id = "link-sas").VisibleWhen.Invoke())
        Assert.StartsWith("3. ", DirectCast(sasEditor.Groups.Single(Function(g) g.Id = "link-sas").Rows.Single(Function(r) r.Id = ExternalControlElementIds.LinkSasPrompt), InfoSetting).Value.Invoke())

        Dim qrDlg = ViewerLinkDeviceDialog.CreateQrHandOverDialog("FMSLINK1:sample", DateTime.UtcNow.AddMinutes(10), Nothing, IntPtr.Zero, Nothing)
        Assert.Equal(LinkScreenDialogs.AddOtherDeviceInstruction(), qrDlg.Subject)
        Assert.Equal("exchange-mark", qrDlg.HeaderMark)
        Assert.Equal(LinkScreenDialogs.CarryText(), qrDlg.Description)
    End Function

    <Fact>
    Public Sub Attach_all_report_groups_skipped_folders_by_device_and_program_even_with_parentheses()
        Dim skipped As New List(Of ExchangeSkippedFolder) From {
            New ExchangeSkippedFolder("Camera", "MARK (FMS Share)", ExchangeAttachOutcome.PinNeeded, deviceOnline:=True, product:="fms-windows"),
            New ExchangeSkippedFolder("Docs", "MARK (FMS Share)", ExchangeAttachOutcome.NoAccess, deviceOnline:=False, product:="fms-android"),
            New ExchangeSkippedFolder("Music", "fms-android", ExchangeAttachOutcome.Unusable, deviceOnline:=True, product:="fms-android")}
        Dim report As ReportDialog = DevicesPage.AttachAllReport(New ExchangeAttachAllResult(True, 0, 0, skipped))
        Assert.Equal(
            {"MARK (FMS Share) - " & ProductNames.Full,
             "MARK (FMS Share) - Fast Media Sorter & Organizer for Android",
             "Fast Media Sorter & Organizer for Android"},
            report.Sections.Select(Function(s) s.Caption).ToArray())
    End Sub

    <Fact>
    Public Async Function ExternalControlPage_shows_fallen_out_banner_with_primary_relink_action_and_clears_when_repaired() As Task
        Dim fx As New ViewerFixture()
        Dim backend As New FixtureDevicesBackend(empty:=False)
        backend.CustomMyDevicesSnapshot = New ViewerMyDevicesSnapshot(
            1, True, RemoteControlAccessMode.Personal, False, False,
            Array.Empty(Of ViewerMyDeviceItem)(), Array.Empty(Of ViewerMyDeviceItem)(), "entry-1", "Zed PC", isFallenOut:=True)

        Dim ecPage = MyDevicesPage.Build(fx.Context(), backend, fx.SettingsHost.CreateExternalControlPorts())
        Dim myDevGroup = ecPage.Groups(0)
        Dim rows = myDevGroup.DynamicRows.Invoke()
        Assert.DoesNotContain(rows, Function(r) r.Id = ExternalControlElementIds.MyDevicesEmpty)
        Dim banner = Assert.IsType(Of InfoSetting)(rows.Single(Function(r) r.Id = ExternalControlElementIds.MyDevicesRelinkNote))
        Assert.Equal(Tone.Warning, banner.Tone.Invoke())
        Assert.Equal(ExternalControlWords.Text(ExternalControlKeys.MyDevicesRelinkNote), banner.Value.Invoke())
        Assert.NotNull(banner.Command)
        Assert.Equal(ExternalControlElementIds.MyDevicesRelink, banner.Command.Id)
        Assert.Equal(CommandRank.Primary, banner.Command.Rank)
        Assert.Equal(ExternalControlWords.Text(ExternalControlKeys.MyDevicesRelink), banner.Command.Caption)

        Await banner.Command.Run.Invoke(New CommandContext(Array.Empty(Of String)(), Array.Empty(Of Object)(), Nothing))
        Assert.Contains("OpenLinkScreen", backend.Actions)

        ' Banner clears automatically once linked or auto-repaired.
        backend.CustomMyDevicesSnapshot = New ViewerMyDevicesSnapshot(
            1, True, RemoteControlAccessMode.Personal, False, False,
            Array.Empty(Of ViewerMyDeviceItem)(), Array.Empty(Of ViewerMyDeviceItem)(), "entry-1", "Zed PC", isFallenOut:=False)
        Dim clearedRows = myDevGroup.DynamicRows.Invoke()
        Assert.DoesNotContain(clearedRows, Function(r) r.Id = ExternalControlElementIds.MyDevicesRelinkNote)
        Assert.True(myDevGroup.Commands.Single(Function(c) c.Id = ExternalControlElementIds.MyDevicesAdd).Visible.Invoke())

        ' Co-fallen peers (linked.Count > 0 + behind): relink banner stays visible and my-devices-add is hidden.
        Dim coFallenPeer As New ViewerMyDeviceItem(
            "entry-1", "dev-old-peer", "Laptop", "fms-windows", ExchangeWire.PresenceOnline, String.Empty,
            ExchangeKitMyDeviceStatus.LinkedMember, 1UI, False, String.Empty, True, True)
        backend.CustomMyDevicesSnapshot = New ViewerMyDevicesSnapshot(
            1, True, RemoteControlAccessMode.Personal, False, False,
            {coFallenPeer}, Array.Empty(Of ViewerMyDeviceItem)(), "entry-1", "Zed PC", isFallenOut:=True, showRelinkNote:=True)
        Dim coFallenRows = myDevGroup.DynamicRows.Invoke()
        Assert.Contains(coFallenRows, Function(r) r.Id = ExternalControlElementIds.MyDevicesRelinkNote)
        Assert.False(myDevGroup.Commands.Single(Function(c) c.Id = ExternalControlElementIds.MyDevicesAdd).Visible.Invoke())
    End Function

    <Fact>
    Public Async Function ViewerLinkDeviceDialog_join_only_opens_at_join_step_and_omits_add_qr_and_file_controls() As Task
        Using SceneLanguage.Apply("en")
            Dim emptyCtx As New CommandContext(Array.Empty(Of String)(), Array.Empty(Of Object)(), Nothing)
            Dim dlg As EditorDialog = ViewerLinkDeviceDialog.CreateDialog(Nothing, joinOnly:=True)
            Dim groupIds As String() = dlg.Groups.Select(Function(g) g.Id).ToArray()
            Assert.DoesNotContain("link-choice", groupIds)
            Assert.DoesNotContain("link-add-open", groupIds)
            Assert.DoesNotContain("link-add-exchange", groupIds)

            Dim allCmdIds As String() = dlg.Groups.SelectMany(Function(g) If(g.Rows, Array.Empty(Of SettingBase)())).
                OfType(Of ActionSetting)().SelectMany(Function(r) r.Commands).Select(Function(c) c.Id).ToArray()
            Assert.DoesNotContain(ExternalControlElementIds.LinkAddMine, allCmdIds)
            Assert.DoesNotContain(ExternalControlElementIds.LinkQrShow, allCmdIds)
            Assert.DoesNotContain(ExternalControlElementIds.LinkFileSave, allCmdIds)

            Dim optInGrp = dlg.Groups.Single(Function(g) g.Id = "link-opt-in")
            Dim joinOpenGrp = dlg.Groups.Single(Function(g) g.Id = "link-join-open")
            Dim joinExGrp = dlg.Groups.Single(Function(g) g.Id = "link-join-exchange")
            Dim navGrp = dlg.Groups.Single(Function(g) g.Id = "link-nav")

            Assert.True(optInGrp.VisibleWhen.Invoke())
            Assert.True(joinOpenGrp.VisibleWhen.Invoke())
            Assert.False(joinExGrp.VisibleWhen.Invoke())
            Assert.Equal(AnswerRole.Cancel, Assert.Single(dlg.Answers).Role)

            Dim step1Nav = DirectCast(navGrp.DynamicRows.Invoke().Single(), ActionSetting).Commands
            Assert.DoesNotContain(step1Nav, Function(c) c.Id = ExternalControlElementIds.LinkStepBack)
            Dim nextCmd = step1Nav.Single(Function(c) c.Id = ExternalControlElementIds.LinkStepNext)
            Await nextCmd.Run.Invoke(emptyCtx)

            Assert.True(joinExGrp.VisibleWhen.Invoke())
            Assert.Contains(joinExGrp.Rows, Function(r) r.Id = ExternalControlElementIds.LinkCodeField)
            Assert.Contains(dlg.Answers, Function(a) a.Id = ExternalControlElementIds.LinkConfirm)

            Dim backCmd = DirectCast(navGrp.DynamicRows.Invoke().Single(), ActionSetting).Commands.Single(Function(c) c.Id = ExternalControlElementIds.LinkStepBack)
            Await backCmd.Run.Invoke(emptyCtx)
            Assert.True(joinOpenGrp.VisibleWhen.Invoke())
            Assert.DoesNotContain(DirectCast(navGrp.DynamicRows.Invoke().Single(), ActionSetting).Commands,
                                  Function(c) c.Id = ExternalControlElementIds.LinkStepBack)
        End Using
    End Function

    <Fact>
    Public Async Function ExternalControlPage_shows_account_mismatch_banner_with_primary_switch_action_and_hides_when_cleared() As Task
        Using SceneLanguage.Apply("en")
            Dim fx As New ViewerFixture()
            Dim backend As New FixtureDevicesBackend(empty:=False)
            backend.CustomMyDevicesSnapshot = New ViewerMyDevicesSnapshot(
                1, True, RemoteControlAccessMode.Personal, False, False,
                Array.Empty(Of ViewerMyDeviceItem)(), Array.Empty(Of ViewerMyDeviceItem)(), "entry-1", "Zed PC",
                shareManagerAccountMismatch:=True)

            Dim ecPage = MyDevicesPage.Build(fx.Context(), backend, fx.SettingsHost.CreateExternalControlPorts())
            Dim myDevGroup = ecPage.Groups(0)
            Dim rows = myDevGroup.DynamicRows.Invoke()
            Dim banner = Assert.IsType(Of InfoSetting)(rows.Single(Function(r) r.Id = ExternalControlElementIds.MyDevicesAccountMismatchNote))
            Assert.Equal(Tone.Warning, banner.Tone.Invoke())
            Assert.Equal(ExternalControlWords.Text(ExternalControlKeys.MyDevicesAccountMismatchNote), banner.Value.Invoke())
            Assert.NotNull(banner.Command)
            Assert.Equal(ExternalControlElementIds.MyDevicesUseHereToo, banner.Command.Id)
            Assert.Equal(CommandRank.Primary, banner.Command.Rank)
            Assert.Equal(ExternalControlWords.Text(ExternalControlKeys.MyDevicesUseHereToo), banner.Command.Caption)

            Await banner.Command.Run.Invoke(New CommandContext(Array.Empty(Of String)(), Array.Empty(Of Object)(), Nothing))
            Assert.Contains("SwitchShareManagerToMyDevices", backend.Actions)

            backend.CustomMyDevicesSnapshot = New ViewerMyDevicesSnapshot(
                1, True, RemoteControlAccessMode.Personal, False, False,
                Array.Empty(Of ViewerMyDeviceItem)(), Array.Empty(Of ViewerMyDeviceItem)(), "entry-1", "Zed PC",
                shareManagerAccountMismatch:=False)
            Dim clearedRows = myDevGroup.DynamicRows.Invoke()
            Assert.DoesNotContain(clearedRows, Function(r) r.Id = ExternalControlElementIds.MyDevicesAccountMismatchNote)
        End Using
    End Function

    <Fact>
    Public Async Function ViewerLinkDeviceDialog_done_surfaces_account_mismatch_warning_and_triggers_switch_action() As Task
        Using SceneLanguage.Apply("en")
            Dim mismatchedSnap As New ViewerMyDevicesSnapshot(
                1, True, RemoteControlAccessMode.Personal, False, False,
                Array.Empty(Of ViewerMyDeviceItem)(), Array.Empty(Of ViewerMyDeviceItem)(), "entry-1", "Zed PC",
                shareManagerAccountMismatch:=True)
            Dim matchedSnap As New ViewerMyDevicesSnapshot(
                1, True, RemoteControlAccessMode.Personal, False, False,
                Array.Empty(Of ViewerMyDeviceItem)(), Array.Empty(Of ViewerMyDeviceItem)(), "entry-1", "Zed PC",
                shareManagerAccountMismatch:=False)

            Dim mismatchDlg As ReportDialog = ViewerLinkDeviceDialog.CreateDoneDialog(mismatchedSnap)
            Assert.Equal(Tone.Warning, mismatchDlg.Severity)
            Assert.Contains(ExternalControlWords.Text(ExternalControlKeys.MyDevicesAccountMismatchNote), mismatchDlg.Summary)
            Dim useHereAns As DialogAnswer = mismatchDlg.Answers.Single(Function(a) a.Id = ExternalControlElementIds.MyDevicesUseHereToo)
            Assert.Equal(AnswerRole.Affirmative, useHereAns.Role)
            Assert.True(useHereAns.IsDefault)
            Assert.Equal(ExternalControlWords.Text(ExternalControlKeys.MyDevicesUseHereToo), useHereAns.Caption)

            Dim okDlg As ReportDialog = ViewerLinkDeviceDialog.CreateDoneDialog(matchedSnap)
            Assert.Equal(Tone.Ok, okDlg.Severity)
            Assert.DoesNotContain(ExternalControlWords.Text(ExternalControlKeys.MyDevicesAccountMismatchNote), okDlg.Summary)
            Assert.DoesNotContain(okDlg.Answers, Function(a) a.Id = ExternalControlElementIds.MyDevicesUseHereToo)

            Dim session As New FixtureSession()
            session.QueueOutcome(ExternalControlElementIds.MyDevicesUseHereToo)
            Dim switchCalled As Boolean = False
            Await ViewerLinkDeviceDialog.ShowDoneAsync(
                IntPtr.Zero,
                Function(spec) session.ShowAsync(spec),
                Sub() Return,
                CancellationToken.None,
                snapshotProvider:=Function() mismatchedSnap,
                switchShareManagerAsync:=Function(ct)
                                             switchCalled = True
                                             Return Task.FromResult(True)
                                         End Function)
            Assert.True(switchCalled)
            Assert.Single(session.Dialogs)
        End Using
    End Function

    <Fact>
    Public Sub MyDevices_remove_click_asks_first_cancels_without_revoke_and_notifies_after_confirm()
        Using SceneLanguage.Apply("en")
            Sta.Run(
                Sub()
                    Dim fx As New ViewerFixture()
                    Dim backend As New FixtureDevicesBackend(empty:=False)
                    Dim linkedPeer As New ViewerMyDeviceItem(
                        "entry-1", "dev-staging", "STAGING (FMS Viewer)", "fms-windows",
                        ExchangeWire.PresenceOffline, "2026-12-29T01:46:00Z",
                        ExchangeKitMyDeviceStatus.LinkedMember, 2UI, False, "", True, True)
                    Dim unlinkedPeer As New ViewerMyDeviceItem(
                        "entry-1", "dev-old", "Old Phone", "fms-android",
                        ExchangeWire.PresenceOnline, "",
                        ExchangeKitMyDeviceStatus.UnlinkedAccountDevice, 0UI, False, "", False, False)
                    backend.CustomMyDevicesSnapshot = New ViewerMyDevicesSnapshot(
                        1, True, RemoteControlAccessMode.Personal, False, False,
                        {linkedPeer}, {unlinkedPeer}, "entry-1", "MARK")

                    Dim ecPage = MyDevicesPage.Build(fx.Context(), backend, fx.SettingsHost.CreateExternalControlPorts())
                    Dim linkedSetting = Assert.IsType(Of ActionSetting)(ecPage.Groups(0).DynamicRows.Invoke().Single(Function(r) r.Id = ExternalControlElementIds.MyDevice(1)))
                    Dim unlinkedSetting = Assert.IsType(Of ActionSetting)(ecPage.Groups(1).DynamicRows.Invoke().Single(Function(r) r.Id = ExternalControlElementIds.MyDevicesUnlinked & ".row"))
                    Dim session As New FixtureSession()
                    Dim scope As New RowScope(ListTestHost.EnsureHost(dark:=False, factor:=1.0), session, MyDevicesPage.WindowId) With {
                        .CommandContext = Function() New CommandContext(Nothing, Nothing, session)}

                    ' Linked row: Remove lives inside the More menu (never a direct button on the row), and More stays in the row frame slot.
                    Dim linkedRow As New ActionRowModel(linkedSetting, scope)
                    Dim linkedStrip = Assert.IsType(Of RowCommandStrip)(linkedRow.CommandBarHost)
                    Assert.DoesNotContain(linkedStrip.Buttons, Function(b) AutomationProperties.GetAutomationId(b) = ExternalControlElementIds.MyDeviceRemove(1))
                    Assert.NotNull(linkedRow.FrameCommand)
                    Assert.Equal(ExternalControlElementIds.MyDevice(1) & ".more", linkedRow.FrameCommand.Id)
                    Assert.Equal(ExternalControlWords.OfflineText(),
                                 (New ViewerMyDeviceItem("entry-1", "dev-off", "Off PC", "fms-windows", ExchangeWire.PresenceOffline, "",
                                                         ExchangeKitMyDeviceStatus.LinkedMember, 1UI, False, "", True, True)).PresenceText())

                    Dim list = ViewerCircleModel.GroupSnapshot(backend.CustomMyDevicesSnapshot, Environment.MachineName)
                    Dim stagingComp = Assert.Single(LinkScreenDialogs.OtherComputers(
                        list, Function(m) m.DisplayLabel(), Function(m) m.PresenceText(),
                        Function(m) m.IsOnline, Function(m) m.HasOfferedStorage))
                    Dim menuCmds = MyDevicesPage.BuildComputerMenuCommands(1, stagingComp, backend)
                    Dim menuRemove = menuCmds.Single(Function(c) c.Id = ExternalControlElementIds.MyDeviceRemove(1))
                    Dim menuRow As New ActionRowModel(New ActionSetting("menu-proxy", "STAGING") With {.Commands = New KitCommand() {menuRemove}}, scope)
                    Dim menuStrip = Assert.IsType(Of RowCommandStrip)(menuRow.CommandBarHost)
                    Dim linkedRemoveBtn = menuStrip.Buttons.Single(Function(b) AutomationProperties.GetAutomationId(b) = ExternalControlElementIds.MyDeviceRemove(1))
                    linkedRemoveBtn.RaiseEvent(New System.Windows.RoutedEventArgs(Button.ClickEvent))

                    Dim linkedQ = Assert.IsType(Of QuestionDialog)(Assert.Single(session.Dialogs))
                    Assert.Equal(ExternalControlDialogs.RemoveMyDeviceDialogId, linkedQ.Id)
                    Assert.Equal("Remove STAGING from your devices?", linkedQ.Message)
                    Assert.Equal("It will no longer open your files. To bring it back you will have to link it again.", linkedQ.Detail)
                    Assert.True(linkedQ.Answers.Single(Function(a) a.Id = "cancel").IsDefault)
                    Assert.Equal(AnswerRole.Destructive, linkedQ.Answers.Single(Function(a) a.Id = ExternalControlKeys.MyDevicesRemove).Role)
                    Assert.Empty(backend.Actions)
                    Assert.Empty(session.Notices)

                    ' Linked row: confirming revokes and shows one completion notice naming the computer.
                    session.QueueOutcome(ExternalControlKeys.MyDevicesRemove)
                    linkedRemoveBtn.RaiseEvent(New System.Windows.RoutedEventArgs(Button.ClickEvent))
                    Assert.Contains("RemoveCircleMember:entry-1:dev-staging", backend.Actions)
                    Assert.Equal(("STAGING was removed from your devices.", Tone.Ok), Assert.Single(session.Notices))

                    ' Unlinked row: clicking Remove without confirmation sends no revoke; confirming removes and notifies.
                    backend.Actions.Clear()
                    session.Dialogs.Clear()
                    session.Notices.Clear()
                    Dim unlinkedRow As New ActionRowModel(unlinkedSetting, scope)
                    Dim unlinkedStrip = Assert.IsType(Of RowCommandStrip)(unlinkedRow.CommandBarHost)
                    Dim unlinkedRemoveBtn = unlinkedStrip.Buttons.Single(Function(b) AutomationProperties.GetAutomationId(b) = ExternalControlElementIds.MyDevicesRemove)
                    unlinkedRemoveBtn.RaiseEvent(New System.Windows.RoutedEventArgs(Button.ClickEvent))

                    Dim unlinkedQ = Assert.IsType(Of QuestionDialog)(Assert.Single(session.Dialogs))
                    Assert.Equal(ExternalControlDialogs.RemoveMyDeviceDialogId, unlinkedQ.Id)
                    Assert.Equal("Remove Old Phone from your devices?", unlinkedQ.Message)
                    Assert.Empty(backend.Actions)
                    Assert.Empty(session.Notices)

                    session.QueueOutcome(ExternalControlKeys.MyDevicesRemove)
                    unlinkedRemoveBtn.RaiseEvent(New System.Windows.RoutedEventArgs(Button.ClickEvent))
                    Assert.Contains("RemoveAccountDevice:entry-1:dev-old", backend.Actions)
                    Assert.Equal(("Old Phone was removed from your devices.", Tone.Ok), Assert.Single(session.Notices))
                End Sub)
        End Using
    End Sub

    <Fact>
    Public Sub ViewerLinkDeviceDialog_qr_handles_clocks_ahead_and_behind_utc_and_refreshes_when_expired()
        Using SceneLanguage.Apply("en")
            Sta.Run(
                Sub()
                    Dim host = ListTestHost.EnsureHost()
                    Dim prevMask = HandOverView.MaskSecrets
                    Dim prevClock = HandOverView.ClockProvider
                    Dim prevQr = HandOverView.QrProvider
                    Dim nowUtc As New DateTime(2026, 12, 29, 10, 0, 0, DateTimeKind.Utc)
                    Try
                        HandOverView.MaskSecrets = False
                        HandOverView.QrProvider = Function(text As String, side As Integer) As ImageSource
                                                      Dim pixels As Byte() = {0, 255, 255, 0}
                                                      Dim bmp = BitmapSource.Create(2, 2, 96, 96, PixelFormats.Gray8, Nothing, pixels, 2)
                                                      bmp.Freeze()
                                                      Return bmp
                                                  End Function

                        For Each offsetHours As Integer In {3, -5}
                            Dim nowLocal As DateTime = DateTime.SpecifyKind(nowUtc.AddHours(offsetHours), DateTimeKind.Local)
                            HandOverView.ClockProvider = Function() (Utc:=nowUtc, Local:=nowLocal)

                            ' Live invite: valid ~10 min regardless of timezone sign.
                            Dim liveSpec = ViewerLinkDeviceDialog.CreateQrHandOverDialog(
                                "FMSLINK1:live", nowUtc.AddMinutes(10), Nothing, IntPtr.Zero, Nothing)
                            Dim liveDlg = KitDialogs.Build(liveSpec, host)
                            liveDlg.Left = -20000 : liveDlg.Top = -20000 : liveDlg.ShowActivated = False
                            liveDlg.Show()
                            Try
                                ListTestHost.Pump(liveDlg.Dispatcher)
                                Dim liveView = Assert.IsType(Of HandOverView)(liveDlg.View)
                                Assert.False(liveView.IsExpired)
                                Assert.True(liveView.QrHostVisible)
                                Assert.Equal("", liveView.ExpiredNoteText)
                                Assert.True(liveView.ExpiryText.Contains("10:00") OrElse liveView.ExpiryText.Contains("9:59"), liveView.ExpiryText)
                                Assert.False(System.Text.RegularExpressions.Regex.IsMatch(liveView.ExpiryText, "(?<!\d)0:00"), liveView.ExpiryText)
                                Assert.True(liveDlg.Bar.ButtonFor("copy").IsEnabled)
                                Assert.True(liveDlg.Bar.ButtonFor("save").IsEnabled)
                                Assert.Null(liveDlg.Bar.ButtonFor("refresh"))
                            Finally
                                If liveDlg.IsLoaded Then liveDlg.Close()
                            End Try

                            ' Expired invite: shows notice, hides QR, disables Copy/Save, offers "New code" refresh.
                            Dim stub As New StubViewerLinkActions(nowUtc)
                            Dim expSpec = ViewerLinkDeviceDialog.CreateQrHandOverDialog(
                                "FMSLINK1:old", nowUtc.AddMinutes(-1), Nothing, IntPtr.Zero, stub)
                            Dim expDlg = KitDialogs.Build(expSpec, host)
                            expDlg.Left = -20000 : expDlg.Top = -20000 : expDlg.ShowActivated = False
                            expDlg.Show()
                            Try
                                ListTestHost.Pump(expDlg.Dispatcher)
                                Dim expView = Assert.IsType(Of HandOverView)(expDlg.View)
                                Assert.True(expView.IsExpired)
                                Assert.False(expView.QrHostVisible)
                                Assert.Equal(LinkScreenDialogs.QrExpiredText(), expView.ExpiredNoteText)
                                Assert.Equal("", expView.ExpiryText)
                                Assert.False(expDlg.Bar.ButtonFor("copy").IsEnabled)
                                Assert.False(expDlg.Bar.ButtonFor("save").IsEnabled)
                                Dim refreshBtn = expDlg.Bar.ButtonFor("refresh")
                                Assert.NotNull(refreshBtn)
                                Assert.True(refreshBtn.IsEnabled)
                                Assert.Equal(LinkScreenDialogs.NewCodeCaption(), AutomationProperties.GetName(refreshBtn))

                                ' First refresh fails.
                                Dim failPress = expDlg.PressAnswerForTestAsync("refresh")
                                ListTestHost.WaitFor(failPress, expDlg.Dispatcher)
                                Assert.Null(failPress.Result)
                                Assert.True(expView.IsExpired)
                                Assert.Contains("Temporary failure", expDlg.LineText)
                                Assert.True(expDlg.Bar.ButtonFor("refresh").IsEnabled)

                                ' Second refresh succeeds and restores QR and countdown.
                                Dim okPress = expDlg.PressAnswerForTestAsync("refresh")
                                ListTestHost.WaitFor(okPress, expDlg.Dispatcher)
                                Assert.Null(okPress.Result)
                                Assert.False(expView.IsExpired)
                                Assert.True(expView.QrHostVisible)
                                Assert.Equal("", expView.ExpiredNoteText)
                                Assert.True(expView.ExpiryText.Contains("10:00") OrElse expView.ExpiryText.Contains("9:59"), expView.ExpiryText)
                                Assert.True(expDlg.Bar.ButtonFor("copy").IsEnabled)
                                Assert.True(expDlg.Bar.ButtonFor("save").IsEnabled)
                                Assert.Null(expDlg.Bar.ButtonFor("refresh"))
                            Finally
                                If expDlg.IsLoaded Then expDlg.Close()
                            End Try
                        Next
                    Finally
                        HandOverView.MaskSecrets = prevMask
                        HandOverView.ClockProvider = prevClock
                        HandOverView.QrProvider = prevQr
                    End Try
                End Sub)
        End Using
    End Sub

    <Fact>
    Public Async Function ExternalControlPage_folds_older_offline_duplicates_and_cleans_only_long_offline_unlinked() As Task
        Dim fx As New ViewerFixture()
        Dim backend As New FixtureDevicesBackend(empty:=False)
        Dim now As DateTimeOffset = DateTimeOffset.UtcNow
        Dim liveDup As New ViewerMyDeviceItem("e1", "dev-live", "STAGING (FMS Viewer)", "fms-windows",
                                              ExchangeWire.PresenceOnline, now.ToString("o"),
                                              ExchangeKitMyDeviceStatus.LinkedMember, 2UI, False, "", True, True)
        Dim deadDup As New ViewerMyDeviceItem("e1", "dev-dead", "STAGING (FMS Viewer)", "fms-windows",
                                              ExchangeWire.PresenceOffline, now.AddHours(-1).ToString("o"),
                                              ExchangeKitMyDeviceStatus.LinkedMember, 2UI, False, "", True, True)
        Dim recentUnlinked As New ViewerMyDeviceItem("e1", "u-recent", "Recent Phone", "fms-android",
                                                     ExchangeWire.PresenceOffline, now.AddDays(-2).ToString("o"),
                                                     ExchangeKitMyDeviceStatus.UpdateNeeded, 0UI, False, "", False, False)
        Dim oldUnlinked As New ViewerMyDeviceItem("e1", "u-old", "Old Laptop", "fms-windows",
                                                  ExchangeWire.PresenceOffline, now.AddDays(-60).ToString("o"),
                                                  ExchangeKitMyDeviceStatus.UnlinkedAccountDevice, 0UI, False, "", False, False)
        backend.CustomMyDevicesSnapshot = New ViewerMyDevicesSnapshot(
            1, True, RemoteControlAccessMode.Personal, False, False,
            {deadDup, liveDup}, {recentUnlinked, oldUnlinked}, "e1", "OWN")

        Dim ecPage = MyDevicesPage.Build(fx.Context(), backend, fx.SettingsHost.CreateExternalControlPorts())
        Assert.Equal(ExternalControlElementIds.MyDevicesDuplicates, ecPage.Groups(2).Id)
        Assert.False(ecPage.Groups(2).InitiallyOpen)
        Assert.True(ecPage.Groups(2).HideWhenEmpty)
        Assert.Single(ecPage.Groups(0).DynamicRows.Invoke().OfType(Of ActionSetting)())
        Assert.Single(ecPage.Groups(2).DynamicRows.Invoke().OfType(Of ActionSetting)())

        Dim cleanCmd = ecPage.Groups(1).Commands.Single(Function(c) c.Id = ExternalControlElementIds.MyDevicesCleanOld)
        Assert.True(cleanCmd.Visible.Invoke())
        Dim confirmQ = cleanCmd.Confirm.Invoke(New CommandContext(Array.Empty(Of String)(), Array.Empty(Of Object)(), Nothing))
        Assert.Equal(ExternalControlDialogs.CleanOldUnlinkedDialogId, confirmQ.Id)
        Assert.Single(confirmQ.Details.Invoke())
        Assert.Contains("Old Laptop", confirmQ.Details.Invoke()(0))
        Assert.True(confirmQ.Answers.Single(Function(a) a.Id = "cancel").IsDefault)

        Await cleanCmd.Run.Invoke(New CommandContext(Array.Empty(Of String)(), Array.Empty(Of Object)(), Nothing))
        Assert.Contains("RemoveLongOfflineUnlinked:e1:u-old", backend.Actions)
    End Function

    Private NotInheritable Class StubViewerLinkActions
        Implements IViewerLinkScreenActions

        Private ReadOnly _nowUtc As DateTime
        Private _calls As Integer

        Friend Sub New(nowUtc As DateTime)
            _nowUtc = nowUtc
        End Sub

        Public Function CreateInviteAsync(ct As CancellationToken) As Task(Of ViewerLinkInviteResult) Implements IViewerLinkScreenActions.CreateInviteAsync
            _calls += 1
            If _calls = 1 Then
                Return Task.FromResult(New ViewerLinkInviteResult(String.Empty, Nothing, Nothing, "Temporary failure"))
            End If
            Return Task.FromResult(New ViewerLinkInviteResult("FMSLINK1:fresh", _nowUtc.AddMinutes(10), Nothing, String.Empty))
        End Function

        Public Function JoinFromInputAsync(input As ExchangeKitCircleLinkInput, ownerHandle As IntPtr, ct As CancellationToken) As Task(Of String) Implements IViewerLinkScreenActions.JoinFromInputAsync
            Return Task.FromResult(String.Empty)
        End Function

        Public Function PickLinkFile(ownerHandle As IntPtr) As String Implements IViewerLinkScreenActions.PickLinkFile
            Return String.Empty
        End Function

        Public Function PickSaveLinkFile(ownerHandle As IntPtr, defaultFileName As String) As String Implements IViewerLinkScreenActions.PickSaveLinkFile
            Return String.Empty
        End Function

        Public Function ConfirmSasAsync(ct As CancellationToken) As Task(Of String) Implements IViewerLinkScreenActions.ConfirmSasAsync
            Return Task.FromResult(String.Empty)
        End Function
    End Class

    Private Const TestValidLinkSza As String =
        "FMSLINK1:x=exchange.example.test%3A8443&fp=SHA256%3AjHg1qsm31BvgiqBk%2BOtCsaS2E%2BKm9rLegcw70r%2BUhl8&u=sza&c=ABCDEFGH&lid=WSjjb8SBzUMGN-3EqzWnvg&ls=mNh9OKVHL76_8aTgAhVpy80KjNeRVBq_n9q89Rxq6fw&inv=cvICdUgbsDuahhItEKwSOg&ik=ZUqmYkZgxkxzxVDokRxbfkOhRsMoEjZZi3XoE11LkR8&exp=1798287000"

    Private NotInheritable Class RecordingViewerLinkActions
        Implements IViewerLinkScreenActions

        Friend Property PickedFile As String = String.Empty
        Friend Property JoinedUsable As Boolean
        Friend Property JoinedSourcePath As String = String.Empty

        Public Function CreateInviteAsync(ct As CancellationToken) As Task(Of ViewerLinkInviteResult) Implements IViewerLinkScreenActions.CreateInviteAsync
            Return Task.FromResult(New ViewerLinkInviteResult(String.Empty, Nothing, Nothing, "unused"))
        End Function

        Public Function JoinFromInputAsync(input As ExchangeKitCircleLinkInput, ownerHandle As IntPtr, ct As CancellationToken) As Task(Of String) Implements IViewerLinkScreenActions.JoinFromInputAsync
            JoinedUsable = input IsNot Nothing AndAlso input.IsUsable
            JoinedSourcePath = If(input?.SourceFilePath, String.Empty)
            Return Task.FromResult(String.Empty)
        End Function

        Public Function PickLinkFile(ownerHandle As IntPtr) As String Implements IViewerLinkScreenActions.PickLinkFile
            Return PickedFile
        End Function

        Public Function PickSaveLinkFile(ownerHandle As IntPtr, defaultFileName As String) As String Implements IViewerLinkScreenActions.PickSaveLinkFile
            Return String.Empty
        End Function

        Public Function ConfirmSasAsync(ct As CancellationToken) As Task(Of String) Implements IViewerLinkScreenActions.ConfirmSasAsync
            Return Task.FromResult(String.Empty)
        End Function
    End Class

    <Fact>
    Public Async Function ViewerLinkDeviceDialog_from_file_asks_plain_question_with_account_and_server_without_secret_code() As Task
        Using SceneLanguage.Apply("en")
            Dim tempPath As String = IO.Path.Combine(IO.Path.GetTempPath(), "fmswin1538-" & Guid.NewGuid().ToString("N") & ".fmslink")
            IO.File.WriteAllText(tempPath, TestValidLinkSza, New System.Text.UTF8Encoding(False))
            Try
                Dim actions As New RecordingViewerLinkActions()
                Dim dlg As EditorDialog = ViewerLinkDeviceDialog.CreateDialog(actions, initialLinkFilePath:=tempPath, hasCamera:=False)
                Assert.Equal(DialogWidth.Medium, dlg.Width)
                Assert.Equal(2, dlg.Answers.Length)
                Assert.Equal(AnswerRole.Cancel, dlg.Answers(0).Role)
                Assert.Equal(ExternalControlElementIds.LinkConfirm, dlg.Answers(1).Id)
                Assert.True(dlg.Answers(1).IsDefault)

                Dim allRows As SettingBase() = dlg.Groups.SelectMany(Function(g) If(g.Rows, Array.Empty(Of SettingBase)())).ToArray()
                Dim allIds As String() = allRows.Select(Function(r) r.Id).ToArray()
                Assert.Contains(LinkScreenDialogs.ConfirmQuestionRowId, allIds)
                Assert.Contains(LinkScreenDialogs.ConfirmServerRowId, allIds)
                Assert.DoesNotContain(ExternalControlElementIds.LinkCodeField, allIds)
                Assert.DoesNotContain(ExternalControlElementIds.LinkStepJoinQr, allIds)
                Assert.DoesNotContain(ExternalControlElementIds.LinkStepJoinFile, allIds)
                Assert.DoesNotContain(dlg.Groups, Function(g) g.Id = "link-nav")

                Dim questionRow = Assert.IsType(Of InfoSetting)(allRows.Single(Function(r) r.Id = LinkScreenDialogs.ConfirmQuestionRowId))
                Dim serverRow = Assert.IsType(Of InfoSetting)(allRows.Single(Function(r) r.Id = LinkScreenDialogs.ConfirmServerRowId))
                Assert.Equal("Link this device to the devices of sza?", questionRow.Value.Invoke())
                Assert.Contains("exchange.example.test:8443", serverRow.Value.Invoke())

                For Each row As SettingBase In allRows
                    Assert.DoesNotContain("FMSLINK1:", If(row.Caption, String.Empty))
                    Assert.DoesNotContain("mNh9OKVHL76_8aTgAhVpy80KjNeRVBq_n9q89Rxq6fw", If(row.Caption, String.Empty))
                    Dim info = TryCast(row, InfoSetting)
                    If info IsNot Nothing AndAlso info.Value IsNot Nothing Then
                        Dim val As String = If(info.Value.Invoke(), String.Empty)
                        Assert.DoesNotContain("FMSLINK1:", val)
                        Assert.DoesNotContain("mNh9OKVHL76_8aTgAhVpy80KjNeRVBq_n9q89Rxq6fw", val)
                    End If
                Next
                Assert.Null(dlg.Draft.Get(Of String)(ExternalControlElementIds.LinkCodeField))

                Dim result As DraftResult = Await dlg.Save.Invoke(dlg.Draft, CancellationToken.None)
                Assert.True(result.IsApplied)
                Assert.True(actions.JoinedUsable)
                Assert.Equal(tempPath, actions.JoinedSourcePath)
            Finally
                If IO.File.Exists(tempPath) Then IO.File.Delete(tempPath)
            End Try
        End Using
    End Function

    <Fact>
    Public Async Function ViewerLinkDeviceDialog_hides_camera_without_camera_and_reveals_code_field_only_on_paste() As Task
        Using SceneLanguage.Apply("en")
            Dim tempPath As String = IO.Path.Combine(IO.Path.GetTempPath(), "fmswin1538-pick-" & Guid.NewGuid().ToString("N") & ".fmslink")
            IO.File.WriteAllText(tempPath, TestValidLinkSza, New System.Text.UTF8Encoding(False))
            Try
                Dim emptyCtx As New CommandContext(Array.Empty(Of String)(), Array.Empty(Of Object)(), Nothing)
                Dim actions As New RecordingViewerLinkActions() With {.PickedFile = tempPath}
                Dim dlg As EditorDialog = ViewerLinkDeviceDialog.CreateDialog(actions, joinOnly:=True, hasCamera:=False)
                Dim navGrp = dlg.Groups.Single(Function(g) g.Id = "link-nav")
                Await DirectCast(navGrp.DynamicRows.Invoke().Single(), ActionSetting).Commands.Single(Function(c) c.Id = ExternalControlElementIds.LinkStepNext).Run.Invoke(emptyCtx)

                Dim joinExGrp = dlg.Groups.Single(Function(g) g.Id = "link-join-exchange")
                Assert.DoesNotContain(joinExGrp.Rows, Function(r) r.Id = ExternalControlElementIds.LinkStepJoinQr)
                Dim fileRow = Assert.IsType(Of ActionSetting)(joinExGrp.Rows.Single(Function(r) r.Id = ExternalControlElementIds.LinkStepJoinFile))
                Assert.StartsWith("2. ", fileRow.Caption)

                Dim codeField = Assert.IsType(Of TextSetting)(joinExGrp.Rows.Single(Function(r) r.Id = ExternalControlElementIds.LinkCodeField))
                Assert.False(codeField.VisibleWhen.Invoke())
                Dim pasteRow = Assert.IsType(Of ActionSetting)(joinExGrp.Rows.Single(Function(r) r.Id = LinkScreenDialogs.PasteCodeRowId))
                Await pasteRow.Commands.Single(Function(c) c.Id = LinkScreenDialogs.PasteCodeCommandId).Run.Invoke(emptyCtx)
                Assert.True(codeField.VisibleWhen.Invoke())

                Await fileRow.Commands.Single(Function(c) c.Id = ExternalControlElementIds.LinkFileOpen).Run.Invoke(emptyCtx)
                Dim confirmGrp = dlg.Groups.Single(Function(g) g.Id = "link-confirm-group")
                Assert.True(confirmGrp.VisibleWhen.Invoke())
                Assert.False(joinExGrp.VisibleWhen.Invoke())
                Assert.Equal("Link this device to the devices of sza?",
                             DirectCast(confirmGrp.Rows.Single(Function(r) r.Id = LinkScreenDialogs.ConfirmQuestionRowId), InfoSetting).Value.Invoke())
            Finally
                If IO.File.Exists(tempPath) Then IO.File.Delete(tempPath)
            End Try
        End Using
    End Function

    <Fact>
    Public Sub MyDevicesPage_and_LinkDone_show_folders_not_open_hint_until_drive_is_open()
        Using SceneLanguage.Apply("en")
            Dim fx As New ViewerFixture()
            Dim backend As New FixtureDevicesBackend(empty:=False)
            Dim foldersOnly As New ViewerMyDeviceItem("e1", "dev-sz", "SZAMEDIA", "fms-windows",
                                                      ExchangeWire.PresenceOnline, String.Empty,
                                                      ExchangeKitMyDeviceStatus.LinkedMember, 1UI, True, "r1", True, True,
                                                      offeredFolderCount:=4, offeredDriveCount:=0)
            Dim snap1 As New ViewerMyDevicesSnapshot(1, True, RemoteControlAccessMode.Personal, False, False,
                                                     {foldersOnly}, Array.Empty(Of ViewerMyDeviceItem)(), "e1", "OWN")
            backend.CustomMyDevicesSnapshot = snap1
            Dim page1 = MyDevicesPage.Build(fx.Context(), backend, fx.SettingsHost.CreateExternalControlPorts())
            Dim row1 As ActionSetting = page1.Groups(0).DynamicRows.Invoke().OfType(Of ActionSetting)().Single(Function(r) r.Caption.StartsWith("SZAMEDIA", StringComparison.Ordinal))
            Assert.Contains("4 folders, drives not open", row1.Description)
            Dim done1 As ReportDialog = ViewerLinkDeviceDialog.CreateDoneDialog(snap1)
            Assert.Contains("4 folders, drives not open", done1.Sections.Single().Lines.Single().Value)

            Dim withDrive As New ViewerMyDeviceItem("e1", "dev-sz", "SZAMEDIA", "fms-windows",
                                                    ExchangeWire.PresenceOnline, String.Empty,
                                                    ExchangeKitMyDeviceStatus.LinkedMember, 1UI, True, "r1", True, True,
                                                    offeredFolderCount:=4, offeredDriveCount:=1)
            Dim snap2 As New ViewerMyDevicesSnapshot(1, True, RemoteControlAccessMode.Personal, False, False,
                                                     {withDrive}, Array.Empty(Of ViewerMyDeviceItem)(), "e1", "OWN")
            backend.CustomMyDevicesSnapshot = snap2
            Dim page2 = MyDevicesPage.Build(fx.Context(), backend, fx.SettingsHost.CreateExternalControlPorts())
            Dim row2 As ActionSetting = page2.Groups(0).DynamicRows.Invoke().OfType(Of ActionSetting)().Single(Function(r) r.Caption.StartsWith("SZAMEDIA", StringComparison.Ordinal))
            Assert.DoesNotContain("drives not open", row2.Description)
            Assert.Contains("1 drive", row2.Description)
            Dim done2 As ReportDialog = ViewerLinkDeviceDialog.CreateDoneDialog(snap2)
            Assert.DoesNotContain("drives not open", done2.Sections.Single().Lines.Single().Value)
            Assert.Contains("1 drive", done2.Sections.Single().Lines.Single().Value)
        End Using
    End Sub

    <Fact>
    Public Async Function ViewerLinkDeviceDialog_ShowDoneAsync_routes_yes_not_now_and_open_files_explicitly() As Task
        Using SceneLanguage.Apply("en")
            Dim peer As New ViewerMyDeviceItem("e1", "dev-hw", "HW11", "fms-windows",
                                               ExchangeWire.PresenceOnline, String.Empty,
                                               ExchangeKitMyDeviceStatus.LinkedMember, 1UI, True, "r1", True, True,
                                               offeredFolderCount:=0, offeredDriveCount:=2)
            Dim snap As New ViewerMyDevicesSnapshot(1, True, RemoteControlAccessMode.Personal, False, False,
                                                    {peer}, Array.Empty(Of ViewerMyDeviceItem)(), "e1", "STAGING")

            Dim preview As ReportDialog = ViewerLinkDeviceDialog.CreateDoneDialog(snap, offerOwnDrives:=True)
            Assert.Contains("Let my other devices open the drives of this computer?", preview.Summary)
            Assert.Contains(preview.Answers, Function(a) a.Id = LinkScreenDialogs.OpenOwnDrivesAnswer)
            Assert.Contains(preview.Answers, Function(a) a.Id = LinkScreenDialogs.NotNowAnswer)
            Assert.Contains(preview.Answers, Function(a) a.Id = LinkScreenDialogs.OpenFilesAnswer)

            Dim openedOwn As Integer = 0
            Dim declinedOwn As Integer = 0
            Dim openedPeerFiles As Integer = 0

            ' Choosing "Yes" calls openOwnDrivesAsync and must NOT fall through to opening peer files.
            Await ViewerLinkDeviceDialog.ShowDoneAsync(
                IntPtr.Zero,
                Function(spec) Task.FromResult(New DialogOutcome(LinkScreenDialogs.OpenOwnDrivesAnswer, AnswerRole.Affirmative, False, Nothing, Nothing)),
                Sub() openedPeerFiles += 1,
                Threading.CancellationToken.None,
                snapshotProvider:=Function() snap,
                offerOwnDrives:=True,
                openOwnDrivesAsync:=Function(ct)
                                        openedOwn += 1
                                        Return Task.FromResult(True)
                                    End Function,
                declineOwnDrivesAsync:=Function(ct)
                                           declinedOwn += 1
                                           Return Task.FromResult(True)
                                       End Function)
            Assert.Equal(1, openedOwn)
            Assert.Equal(0, declinedOwn)
            Assert.Equal(0, openedPeerFiles)

            ' Choosing "Not now" calls declineOwnDrivesAsync.
            Await ViewerLinkDeviceDialog.ShowDoneAsync(
                IntPtr.Zero,
                Function(spec) Task.FromResult(New DialogOutcome(LinkScreenDialogs.NotNowAnswer, AnswerRole.Cancel, False, Nothing, Nothing)),
                Sub() openedPeerFiles += 1,
                Threading.CancellationToken.None,
                snapshotProvider:=Function() snap,
                offerOwnDrives:=True,
                openOwnDrivesAsync:=Function(ct)
                                        openedOwn += 1
                                        Return Task.FromResult(True)
                                    End Function,
                declineOwnDrivesAsync:=Function(ct)
                                           declinedOwn += 1
                                           Return Task.FromResult(True)
                                       End Function)
            Assert.Equal(1, openedOwn)
            Assert.Equal(1, declinedOwn)
            Assert.Equal(0, openedPeerFiles)
        End Using
    End Function

    <Fact>
    Public Async Function MyDevicesPage_shows_drive_counts_phone_no_open_files_and_sign_out_banner() As Task
        Using SceneLanguage.Apply("en")
            Dim fx As New ViewerFixture()
            Dim backend As New FixtureDevicesBackend(empty:=False)
            Dim w25 As New ViewerMyDeviceItem("e1", "dev-w25", "W25 (FMS Share)", "fms-windows",
                                              ExchangeWire.PresenceOnline, String.Empty,
                                              ExchangeKitMyDeviceStatus.LinkedMember, 1UI, True, "r-w25", True, True,
                                              offeredFolderCount:=0, offeredDriveCount:=2)
            Dim phone As New ViewerMyDeviceItem("e1", "dev-ph", "Galaxy S21+ 5G (FMS)", "fms-android",
                                                ExchangeWire.PresenceOnline, String.Empty,
                                                ExchangeKitMyDeviceStatus.LinkedMember, 1UI, False, String.Empty, False, True)
            backend.CustomMyDevicesSnapshot = New ViewerMyDevicesSnapshot(
                1, True, RemoteControlAccessMode.Personal, False, False,
                {w25, phone}, Array.Empty(Of ViewerMyDeviceItem)(), "e1", "STAGING",
                shareManagerSignedOut:=True)

            Dim page = MyDevicesPage.Build(fx.Context(), backend, fx.SettingsHost.CreateExternalControlPorts())
            Dim rows = page.Groups(0).DynamicRows.Invoke()
            Dim banner = Assert.IsType(Of InfoSetting)(rows.Single(Function(r) r.Id = "my-devices-manager-signed-out"))
            Assert.Equal(Tone.Warning, banner.Tone.Invoke())
            Assert.Contains("Share Manager", banner.Value.Invoke())
            Await banner.Command.Run.Invoke(New CommandContext(Array.Empty(Of String)(), Array.Empty(Of Object)(), Nothing))
            Assert.Contains("SignOutThisDevice", backend.Actions)

            Dim w25Row = rows.OfType(Of ActionSetting)().Single(Function(r) r.Caption = "W25")
            Assert.Contains("2 drives", w25Row.Description)
            Dim phoneRow = rows.OfType(Of ActionSetting)().Single(Function(r) r.Caption = "Galaxy S21+ 5G")
            Assert.Contains("no open files", phoneRow.Description)
            Assert.DoesNotContain(phoneRow.Commands, Function(c) c.Id.EndsWith(".open-files", StringComparison.Ordinal))

            Dim signOutCmd = page.Groups(0).Commands.Single(Function(c) c.Id = "my-devices-sign-out")
            Assert.True(signOutCmd.Visible.Invoke())

            Dim twoAns = ExternalControlDialogs.SignOutThisDeviceQuestion(hasOtherPrograms:=False)
            Assert.Equal(2, twoAns.Answers.Length)
            Assert.True(twoAns.Answers.Single(Function(a) a.Id = "cancel").IsDefault)
            Assert.Contains(twoAns.Answers, Function(a) a.Id = ExternalControlDialogs.SignOutThisOnlyAnswer)

            Dim threeAns = ExternalControlDialogs.SignOutThisDeviceQuestion(hasOtherPrograms:=True)
            Assert.Equal(3, threeAns.Answers.Length)
            Assert.True(threeAns.Answers.Single(Function(a) a.Id = "cancel").IsDefault)
            Assert.Contains(threeAns.Answers, Function(a) a.Id = ExternalControlDialogs.SignOutThisOnlyAnswer)
            Assert.Contains(threeAns.Answers, Function(a) a.Id = ExternalControlDialogs.SignOutAllProgramsAnswer)
        End Using
    End Function

    <Fact>
    Public Sub MyDevicesPage_shows_too_old_circle_peer_in_main_group_without_duplicating_in_not_linked()
        Using SceneLanguage.Apply("en")
            Dim fx As New ViewerFixture()
            Dim backend As New FixtureDevicesBackend(empty:=False)
            Dim downgraded As New ViewerMyDeviceItem("e1", "dev-staging", "STAGING", "fms-windows",
                                                     ExchangeWire.PresenceOnline, String.Empty,
                                                     ExchangeKitMyDeviceStatus.UpdateNeeded, 1UI, False, String.Empty, True, False,
                                                     inOwnCircleWithoutCapability:=True)
            Dim neverLinkedOld As New ViewerMyDeviceItem("e1", "dev-old", "Old Phone", "fms-android",
                                                         ExchangeWire.PresenceOnline, String.Empty,
                                                         ExchangeKitMyDeviceStatus.UpdateNeeded, 0UI, False, String.Empty, False, False)
            Dim longUnseenDowngraded As New ViewerMyDeviceItem("e1", "dev-gone", "Gone PC", "fms-windows",
                                                               ExchangeWire.PresenceOffline,
                                                               DateTimeOffset.UtcNow.AddDays(-45).ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ", System.Globalization.CultureInfo.InvariantCulture),
                                                               ExchangeKitMyDeviceStatus.UpdateNeeded, 1UI, False, String.Empty, True, False,
                                                               inOwnCircleWithoutCapability:=True)
            backend.CustomMyDevicesSnapshot = New ViewerMyDevicesSnapshot(
                1, True, RemoteControlAccessMode.Personal, False, False,
                Array.Empty(Of ViewerMyDeviceItem)(), {downgraded, neverLinkedOld, longUnseenDowngraded}, "e1", "MARK")

            Dim page = MyDevicesPage.Build(fx.Context(), backend, fx.SettingsHost.CreateExternalControlPorts())
            Dim mainRows = page.Groups(0).DynamicRows.Invoke()
            Assert.DoesNotContain(mainRows, Function(r) r.Id = ExternalControlElementIds.MyDevicesEmpty)
            Dim mainHint = Assert.IsType(Of InfoSetting)(mainRows.Single(Function(r) r.Id = ExternalControlElementIds.MyDevicesUpdateDevice))
            Assert.Contains("STAGING", mainHint.Caption)
            Assert.Equal(Tone.Warning, mainHint.Tone.Invoke())
            Assert.Equal(ExternalControlWords.Text(ExternalControlKeys.MyDevicesUpdateDevice), mainHint.Value.Invoke())

            Dim unlinkedRows = page.Groups(1).DynamicRows.Invoke()
            Assert.DoesNotContain(unlinkedRows, Function(r) r.Id = ExternalControlElementIds.MyDevicesUpdateDevice)
            Dim unlinkedHint = Assert.IsType(Of InfoSetting)(unlinkedRows.Single(Function(r) r.Id = ExternalControlElementIds.MyDevicesUpdateDevice & ".2"))
            Assert.Contains("Old Phone", unlinkedHint.Caption)
            Assert.Equal(3, unlinkedRows.OfType(Of ActionSetting)().Count(Function(r) r.Commands.Any(Function(c) c.Caption = ExternalControlWords.Text(ExternalControlKeys.MyDevicesRemove))))
        End Using
    End Sub

    Private NotInheritable Class FlowViewerLinkActions
        Implements IViewerLinkScreenActions

        Private ReadOnly _disposed As New List(Of Integer)()
        Friend Property CreateCount As Integer
        Friend Property SavePath As String = "C:\Links\device-link.fmslink"

        Friend ReadOnly Property DisposedCount(index As Integer) As Integer
            Get
                Return _disposed(index)
            End Get
        End Property

        Public Function CreateInviteAsync(ct As CancellationToken) As Task(Of ViewerLinkInviteResult) Implements IViewerLinkScreenActions.CreateInviteAsync
            Dim idx As Integer = CreateCount
            CreateCount += 1
            _disposed.Add(0)
            Dim tcs As New TaskCompletionSource(Of LinkInviteUsageOutcome)(TaskCreationOptions.RunContinuationsAsynchronously)
            Return Task.FromResult(New ViewerLinkInviteResult(
                "FMSLINK1:viewer-invite-" & (idx + 1).ToString(System.Globalization.CultureInfo.InvariantCulture),
                DateTime.UtcNow.AddMinutes(10),
                Function(path As String) LinkScreenDialogs.SavedReport(path, DateTime.UtcNow.AddMinutes(10)),
                String.Empty,
                Sub() _disposed(idx) += 1,
                Function(tok As CancellationToken) tcs.Task))
        End Function

        Public Function JoinFromInputAsync(input As ExchangeKitCircleLinkInput, ownerHandle As IntPtr, ct As CancellationToken) As Task(Of String) Implements IViewerLinkScreenActions.JoinFromInputAsync
            Return Task.FromResult(String.Empty)
        End Function

        Public Function PickLinkFile(ownerHandle As IntPtr) As String Implements IViewerLinkScreenActions.PickLinkFile
            Return String.Empty
        End Function

        Public Function PickSaveLinkFile(ownerHandle As IntPtr, defaultFileName As String) As String Implements IViewerLinkScreenActions.PickSaveLinkFile
            Return SavePath
        End Function

        Public Function ConfirmSasAsync(ct As CancellationToken) As Task(Of String) Implements IViewerLinkScreenActions.ConfirmSasAsync
            Return Task.FromResult(String.Empty)
        End Function
    End Class

    <Fact>
    Public Async Function ViewerLinkDeviceDialog_RunAddDeviceFlow_reports_added_and_retries_on_failure_and_tracks_lifetime() As Task
        Using SceneLanguage.Apply("en")
            ' Added outcome: displays device name, refreshes session, and disposes invite.
            Dim addedActions As New FlowViewerLinkActions()
            Dim addedSession As New FixtureSession() With {
                .Responder = Function(spec As DialogSpec) As Task(Of DialogOutcome)
                                 If String.Equals(spec.Id, ExternalControlElementIds.LinkQr, StringComparison.Ordinal) Then
                                     Return Task.FromResult(New DialogOutcome("ok", AnswerRole.Affirmative, False, Nothing,
                                                                              LinkInviteUsageOutcome.Added("Galaxy Tab A").Encode()))
                                 End If
                                 Return Task.FromResult(New DialogOutcome("cancel", AnswerRole.Cancel, False, Nothing, Nothing))
                             End Function}
            Await ViewerLinkDeviceDialog.RunAddDeviceFlowAsync(addedActions, addedSession, IntPtr.Zero, CancellationToken.None)
            Assert.Equal(1, addedActions.CreateCount)
            Assert.Equal(1, addedActions.DisposedCount(0))
            Assert.Equal(1, addedSession.RefreshCount)
            Dim addedReport = Assert.IsType(Of ReportDialog)(addedSession.Dialogs(1))
            Assert.Equal(Tone.Ok, addedReport.Severity)
            Assert.Equal("Galaxy Tab A is added.", addedReport.Summary)

            ' Failed outcome -> MakeNewLinkAnswer creates a fresh invite and re-opens QR.
            Dim failActions As New FlowViewerLinkActions()
            Dim qrShown As Integer = 0
            Dim failSession As New FixtureSession() With {
                .Responder = Function(spec As DialogSpec) As Task(Of DialogOutcome)
                                 If String.Equals(spec.Id, ExternalControlElementIds.LinkQr, StringComparison.Ordinal) Then
                                     qrShown += 1
                                     If qrShown = 1 Then
                                         Return Task.FromResult(New DialogOutcome("ok", AnswerRole.Affirmative, False, Nothing,
                                                                                  LinkInviteUsageOutcome.Failed().Encode()))
                                     End If
                                     Return Task.FromResult(New DialogOutcome("close", AnswerRole.Cancel, False, Nothing, Nothing))
                                 End If
                                 If String.Equals(spec.Id, LinkScreenDialogs.LinkUsageResultDialogId, StringComparison.Ordinal) Then
                                     Return Task.FromResult(New DialogOutcome(LinkScreenDialogs.MakeNewLinkAnswer, AnswerRole.Affirmative, False, Nothing, Nothing))
                                 End If
                                 Return Task.FromResult(New DialogOutcome("cancel", AnswerRole.Cancel, False, Nothing, Nothing))
                             End Function}
            Await ViewerLinkDeviceDialog.RunAddDeviceFlowAsync(failActions, failSession, IntPtr.Zero, CancellationToken.None)
            Assert.Equal(2, failActions.CreateCount)
            Assert.Equal(1, failActions.DisposedCount(0))
            Assert.Equal(1, failActions.DisposedCount(1))
            Dim failReport = Assert.IsType(Of ReportDialog)(failSession.Dialogs(1))
            Assert.Equal(Tone.Warning, failReport.Severity)
            Assert.Equal("A device tried this link but was not added, make a new one.", failReport.Summary)
            Assert.Equal(LinkScreenDialogs.MakeNewLinkAnswer, failReport.Answers.Single(Function(a) a.IsDefault).Id)

            ' Closing after saving a link file keeps the invite alive.
            Dim savedActions As New FlowViewerLinkActions()
            Dim savedSession As New FixtureSession() With {
                .Responder = Function(spec As DialogSpec) As Task(Of DialogOutcome)
                                 Dim hand = Assert.IsType(Of HandOverDialog)(spec)
                                 Dim rep = hand.HandOff.Invoke(HandOffParts.Save)
                                 Assert.Equal(Tone.Ok, rep.Tone)
                                 Return Task.FromResult(New DialogOutcome("close", AnswerRole.Cancel, False, Nothing, Nothing))
                             End Function}
            Await ViewerLinkDeviceDialog.RunAddDeviceFlowAsync(savedActions, savedSession, IntPtr.Zero, CancellationToken.None)
            Assert.Equal(1, savedActions.CreateCount)
            Assert.Equal(0, savedActions.DisposedCount(0))
        End Using
    End Function

    <Fact>
    Public Async Function MyDevicesPage_multi_program_computer_menu_removes_all_in_batch_and_offers_remove_one_program() As Task
        Using SceneLanguage.Apply("en")
            Dim backend As New FixtureDevicesBackend(empty:=False)
            Dim p1 As New ViewerMyDeviceItem("entry-1", "dev-1", "STAGING (FMS Share)", "fms-windows", ExchangeWire.PresenceOnline, "", ExchangeKitMyDeviceStatus.LinkedMember, 2UI, False, "", True, True)
            Dim p2 As New ViewerMyDeviceItem("entry-1", "dev-2", "STAGING (FMS Viewer)", "fms-windows", ExchangeWire.PresenceOnline, "", ExchangeKitMyDeviceStatus.LinkedMember, 2UI, False, "", True, True)
            Dim pDup As New ViewerMyDeviceItem("entry-1", "dev-3", "STAGING (FMS Viewer)", "fms-windows", ExchangeWire.PresenceOffline, "2026-12-20T00:00:00Z", ExchangeKitMyDeviceStatus.LinkedMember, 2UI, False, "", True, True)
            backend.CustomMyDevicesSnapshot = New ViewerMyDevicesSnapshot(1, True, RemoteControlAccessMode.Personal, False, False, {p1, p2, pDup}, Array.Empty(Of ViewerMyDeviceItem)(), "entry-1", "MARK")

            Dim list = ViewerCircleModel.GroupSnapshot(backend.CustomMyDevicesSnapshot, "MARK")
            Dim comp = Assert.Single(LinkScreenDialogs.OtherComputers(list, Function(m) m.DisplayLabel(), Function(m) m.PresenceText(), Function(m) m.IsOnline, Function(m) m.HasOfferedStorage))
            Dim menuCmds = MyDevicesPage.BuildComputerMenuCommands(1, comp, backend, list.FoldedDuplicates)
            Assert.Equal(3, menuCmds.Length)

            Dim removeAll = menuCmds.Single(Function(c) c.Id = ExternalControlElementIds.MyDeviceRemove(1))
            Dim q = removeAll.Confirm.Invoke(Nothing)
            Assert.Equal("Remove STAGING from your devices?", q.Message)
            Assert.Contains("(3)", q.Detail)
            Assert.Equal(3, q.Details.Invoke().Count)
            Assert.True(q.Answers.Single(Function(a) a.Id = "cancel").IsDefault)

            Dim session As New FixtureSession()
            Await removeAll.Run.Invoke(New CommandContext(Nothing, Nothing, session))
            Assert.Equal({"RemoveCircleMembers:entry-1:dev-1,entry-1:dev-2,entry-1:dev-3"}, backend.Actions.ToArray())
            Assert.Equal(("STAGING was removed from your devices.", Tone.Ok), Assert.Single(session.Notices))

            backend.Actions.Clear()
            session.Notices.Clear()
            Dim removeOne = menuCmds.Single(Function(c) c.Id = ExternalControlElementIds.MyDeviceRemove(1) & ".program")
            Assert.Equal("Remove one program", removeOne.Caption)
            Dim subItems = removeOne.Submenu.Invoke()
            Assert.Equal(2, subItems.Length)
            Await subItems(0).Run.Invoke(New CommandContext(Nothing, Nothing, session))
            Assert.Single(backend.Actions)
            Assert.StartsWith("RemoveCircleMember:entry-1:", backend.Actions(0))
        End Using
    End Function

End Class
