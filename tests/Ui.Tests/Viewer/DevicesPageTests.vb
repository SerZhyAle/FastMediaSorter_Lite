Option Strict On

Imports System.Collections.Generic
Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks
Imports fmsl
Imports Sza.UiKit.Model
Imports Ui.Tests.Fixtures
Imports Xunit

''' <summary>FMSWIN-0479 / 20-E1: Devices page gate, columns, commands, details pane and confirmations.</summary>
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
    Public Async Function MyDevices_and_access_mode_groups_expose_expected_ids_actions_and_link_screen() As Task
        Dim fx As New ViewerFixture()
        Dim backend As New FixtureDevicesBackend(empty:=False)
        Dim peerWithStorage As New ViewerMyDeviceItem(
            "entry-1", "dev-a", "Office PC", "fms-windows", ExchangeWire.PresenceOnline, "",
            ExchangeKitMyDeviceStatus.LinkedMember, 2UI, True, "res-1", True, True)
        Dim peerNoStorage As New ViewerMyDeviceItem(
            "entry-1", "dev-b", "Phone", "fms-android", ExchangeWire.PresenceOffline, "2026-12-26T10:00:00Z",
            ExchangeKitMyDeviceStatus.LinkedMember, 2UI, False, "", True, True)
        Dim oldPeer As New ViewerMyDeviceItem(
            "entry-1", "dev-old", "Old Phone", "fms-android", ExchangeWire.PresenceOnline, "",
            ExchangeKitMyDeviceStatus.UpdateNeeded, 0UI, False, "", False, False)
        backend.CustomMyDevicesSnapshot = New ViewerMyDevicesSnapshot(
            1, True, RemoteControlAccessMode.Personal, True, True,
            {peerWithStorage, peerNoStorage}, {oldPeer}, "entry-1")

        Dim page = DevicesPage.Build(fx.Context(), backend)
        Dim myDevGroup = page.Above.Single(Function(g) g.Id = ExternalControlElementIds.MyDevices)
        Assert.Equal({ExternalControlElementIds.MyDevicesAdd, ExternalControlElementIds.MyDevicesLog},
                     myDevGroup.Commands.Select(Function(c) c.Id).ToArray())

        Dim rows = myDevGroup.DynamicRows.Invoke()
        Assert.Contains(rows, Function(r) r.Id = ExternalControlElementIds.MyDevicesUpgradeOffer)
        Assert.Contains(rows, Function(r) r.Id = ExternalControlElementIds.MyDevicesServerUpdate)
        Assert.Contains(rows, Function(r) r.Id = ExternalControlElementIds.MyDevicesUpdateDevice)

        Dim row1 = Assert.IsType(Of ActionSetting)(rows.Single(Function(r) r.Id = ExternalControlElementIds.MyDevice(1)))
        Assert.Equal({ExternalControlElementIds.MyDeviceOpenFiles(1), ExternalControlElementIds.MyDeviceControl(1), ExternalControlElementIds.MyDeviceRemove(1)},
                     row1.Commands.Select(Function(c) c.Id).ToArray())
        Dim row2 = Assert.IsType(Of ActionSetting)(rows.Single(Function(r) r.Id = ExternalControlElementIds.MyDevice(2)))
        Assert.Equal({ExternalControlElementIds.MyDeviceControl(2), ExternalControlElementIds.MyDeviceRemove(2)},
                     row2.Commands.Select(Function(c) c.Id).ToArray())

        Dim emptyCtx As New CommandContext(Array.Empty(Of String)(), Array.Empty(Of Object)(), Nothing)
        Await row1.Commands(0).Run.Invoke(emptyCtx)
        Await row1.Commands(1).Run.Invoke(emptyCtx)
        Await row1.Commands(2).Run.Invoke(emptyCtx)
        Assert.Contains("OpenPeerFiles:entry-1:dev-a", backend.Actions)
        Assert.Contains("OpenPeerControl:dev-a", backend.Actions)
        Assert.Contains("RemoveCircleMember:entry-1:dev-a", backend.Actions)

        Dim modeGroup = page.Above.Single(Function(g) g.Id = "access-mode-advanced")
        Assert.False(modeGroup.InitiallyOpen)
        Dim modeChoice = Assert.IsType(Of ChoiceSetting)(modeGroup.Rows.Single(Function(r) r.Id = ExternalControlElementIds.AccessMode))
        Assert.Equal({ExternalControlElementIds.AccessModePersonal, ExternalControlElementIds.AccessModeStrict},
                     modeChoice.Choices.Invoke().Select(Function(c) c.AutomationId).ToArray())
        Assert.Contains(modeGroup.Rows, Function(r) r.Id = ExternalControlElementIds.AccessModeNote)
        modeChoice.Write.Invoke("personal")
        Assert.Equal(RemoteControlAccessMode.Personal, backend.GetAccessMode())

        ' Single-act link-screen exposes all required ids and never asks which mode to use
        Dim linkDlg = ViewerLinkDeviceDialog.CreateDialog(Nothing, activeSas:=New ViewerLinkSasState("Pixel 8", "123456"))
        Assert.Equal(ExternalControlElementIds.LinkScreen, linkDlg.Id)
        Dim allIds = linkDlg.Groups.SelectMany(Function(g) g.Rows).Select(Function(r) r.Id).ToArray()
        Assert.Contains(ExternalControlElementIds.LinkOptInNote, allIds)
        Assert.Contains(ExternalControlElementIds.LinkSasPrompt, allIds)
        Assert.Contains(ExternalControlElementIds.LinkSasCode, allIds)
        Assert.DoesNotContain(ExternalControlElementIds.AccessMode, allIds)
        Assert.Equal({ExternalControlElementIds.LinkQr, ExternalControlElementIds.LinkFileSave, ExternalControlElementIds.LinkFileOpen},
                     linkDlg.Commands.Select(Function(c) c.Id).ToArray())
        Assert.Contains(linkDlg.Answers, Function(a) a.Id = ExternalControlElementIds.LinkConfirm)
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

End Class
