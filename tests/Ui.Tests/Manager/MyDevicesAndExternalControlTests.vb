Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Linq
Imports FastMediaSorterCompanion
Imports Sza.UiKit.Model
Imports Xunit

''' <summary>Model checks for Share Manager My devices page, single-act link-screen dialog,
''' access-mode switch, and ExternalControlPage personal/strict visibility (FMSWIN-1319).</summary>
<Collection("UiSerial")>
<Trait("Kind", "UiModel")>
Public Class MyDevicesAndExternalControlTests

    <Fact>
    Public Sub MyDevicesPage_is_registered_in_share_main_with_expected_commands_rows_and_access_mode()
        Using SceneLanguage.Apply("en")
            Dim ctx As ManagerPageContext = ManagerFixture.Context("default", "sharing-exchange")
            Assert.True(ManagerUiCatalog.HasShareMainPage(ctx, ExternalControlElementIds.MyDevices))

            Dim node As PageNode = MyDevicesPage.Node(ctx)
            Dim page As SettingsPage = DirectCast(node.Content.Invoke(), SettingsPage)
            Dim myGrp As SettingGroup = page.Groups.Single(Function(g) g.Id = ExternalControlElementIds.MyDevices)

            Assert.Equal(
                {ExternalControlElementIds.MyDevicesAdd, ExternalControlElementIds.OfferedScreen, ExternalControlElementIds.MyDevicesLog},
                myGrp.Commands.Select(Function(c) c.Id).ToArray())

            Dim rows As SettingBase() = myGrp.DynamicRows.Invoke()
            Dim firstRow As ActionSetting = DirectCast(rows.Single(Function(r) r.Id = ExternalControlElementIds.MyDevice(1)), ActionSetting)
            Assert.Equal(
                {ExternalControlElementIds.MyDeviceOpenFiles(1), ExternalControlElementIds.MyDeviceControl(1), ExternalControlElementIds.MyDeviceRemove(1)},
                firstRow.Commands.Select(Function(c) c.Id).ToArray())
            Assert.Contains(rows, Function(r) r.Id = ExternalControlElementIds.MyDevicesUpdateDevice)

            Dim modeGrp As SettingGroup = page.Groups.Single(Function(g) g.Id = "access-mode-advanced")
            Assert.False(modeGrp.InitiallyOpen)
            Dim modeRow As ChoiceSetting = DirectCast(modeGrp.Rows.Single(Function(r) r.Id = ExternalControlElementIds.AccessMode), ChoiceSetting)
            Assert.Equal(ExchangeAccessModeNames.ShareManager, modeRow.Key)
            Assert.Equal(RemoteControlAccessModes.Token(RemoteControlAccessMode.Strict), modeRow.DefaultValue.Invoke())
            Assert.Equal(
                {ExternalControlElementIds.AccessModePersonal, ExternalControlElementIds.AccessModeStrict},
                modeRow.Choices.Invoke().Select(Function(c) c.AutomationId).ToArray())
            Assert.Single(modeGrp.DynamicRows.Invoke(), Function(r) r.Id = ExternalControlElementIds.AccessModeNote)

            modeRow.Write.Invoke(RemoteControlAccessModes.Token(RemoteControlAccessMode.Personal))
            Assert.Equal(RemoteControlAccessModes.Token(RemoteControlAccessMode.Personal), modeRow.Read.Invoke())
            modeRow.Write.Invoke(RemoteControlAccessModes.Token(RemoteControlAccessMode.Strict))
            Assert.Equal(RemoteControlAccessModes.Token(RemoteControlAccessMode.Strict), modeRow.Read.Invoke())
        End Using
    End Sub

    <Fact>
    Public Sub MyDevicesPage_omits_open_files_when_peer_offers_no_storage_and_shows_empty_upgrade_and_server_notices()
        Using SceneLanguage.Apply("en")
            Dim ctx As ManagerPageContext = ManagerFixture.Context("default", "sharing-exchange")
            Dim noStoragePeer As New ManagerMyDeviceItem("dev-no-store", "Work Laptop", ExchangeWire.ProductWindows,
                                                         ExchangeWire.PresenceOnline, String.Empty,
                                                         ExchangeKitMyDeviceStatus.LinkedMember, 1UI,
                                                         hasOfferedStorage:=False, primaryResourceId:=String.Empty,
                                                         offersCommand:=True, declaresCircle:=True)
            ctx.ReadMyDevicesSnapshot = Function() New ManagerMyDevicesSnapshot(
                True, True, RemoteControlAccessMode.Personal, True, False, False,
                {noStoragePeer}, Array.Empty(Of ManagerMyDeviceItem)(), "dev-self")

            Dim page As SettingsPage = DirectCast(MyDevicesPage.Node(ctx).Content.Invoke(), SettingsPage)
            Dim rows As SettingBase() = page.Groups.Single(Function(g) g.Id = ExternalControlElementIds.MyDevices).DynamicRows.Invoke()
            Dim row As ActionSetting = DirectCast(rows.Single(Function(r) r.Id = ExternalControlElementIds.MyDevice(1)), ActionSetting)
            Assert.Equal(
                {ExternalControlElementIds.MyDeviceControl(1), ExternalControlElementIds.MyDeviceRemove(1)},
                row.Commands.Select(Function(c) c.Id).ToArray())

            ' Empty + upgrade offer + server update notice.
            ctx.ReadMyDevicesSnapshot = Function() New ManagerMyDevicesSnapshot(
                True, False, RemoteControlAccessMode.Strict, False, True, True,
                Array.Empty(Of ManagerMyDeviceItem)(), Array.Empty(Of ManagerMyDeviceItem)(), "dev-self")
            Dim emptyRows As SettingBase() = page.Groups.Single(Function(g) g.Id = ExternalControlElementIds.MyDevices).DynamicRows.Invoke()
            Assert.Contains(emptyRows, Function(r) r.Id = ExternalControlElementIds.MyDevicesUpgradeOffer)
            Assert.Contains(emptyRows, Function(r) r.Id = ExternalControlElementIds.MyDevicesServerUpdate)
            Assert.Contains(emptyRows, Function(r) r.Id = ExternalControlElementIds.MyDevicesEmpty)
        End Using
    End Sub

    <Fact>
    Public Sub ManagerLinkDeviceDialog_exposes_single_act_link_ids_sas_and_cancel_first_answers()
        Using SceneLanguage.Apply("en")
            Dim dlg As EditorDialog = ManagerLinkDeviceDialog.CreateDialog(
                Nothing, activeSas:=New ManagerLinkSasState("Pixel 8", "654321"))
            Assert.Equal(ExternalControlElementIds.LinkScreen, dlg.Id)
            Assert.Equal(
                {ExternalControlElementIds.LinkQr, ExternalControlElementIds.LinkFileSave, ExternalControlElementIds.LinkFileOpen},
                dlg.Commands.Select(Function(c) c.Id).ToArray())

            Dim allRows As SettingBase() = dlg.Groups.SelectMany(Function(g) g.Rows).ToArray()
            Assert.Contains(allRows, Function(r) r.Id = ExternalControlElementIds.LinkOptInNote)
            Assert.Contains(allRows, Function(r) r.Id = ExternalControlElementIds.LinkSasPrompt)
            Assert.Contains(allRows, Function(r) r.Id = ExternalControlElementIds.LinkSasCode)

            Assert.Equal(AnswerRole.Cancel, dlg.Answers(0).Role)
            Assert.Equal(ExternalControlElementIds.LinkConfirm, dlg.Answers(1).Id)
            Assert.True(dlg.Answers(1).IsDefault)

            Dim qrDlg As HandOverDialog = ManagerLinkDeviceDialog.CreateQrHandOverDialog(
                "FMSLINK1:sample", DateTime.UtcNow.AddMinutes(10), Nothing, IntPtr.Zero, Nothing)
            Assert.Equal(ExternalControlElementIds.LinkQr, qrDlg.Id)
            Assert.True(qrDlg.ShowQr)
            Assert.True(qrDlg.IsSecret)

            Dim sasDlg As QuestionDialog = ManagerLinkDeviceDialog.CreateSasPromptQuestion("Pixel 8", "654321")
            Assert.Equal(ExternalControlElementIds.LinkSasPrompt, sasDlg.Id)
            Assert.Equal(AnswerRole.Cancel, sasDlg.Answers(0).Role)
            Assert.True(sasDlg.Answers(0).IsDefault)
            Assert.Equal(ExternalControlElementIds.LinkConfirm, sasDlg.Answers(1).Id)
        End Using
    End Sub

    <Fact>
    Public Sub ExternalControlPage_hides_t2_and_t3_in_personal_mode_and_keeps_t5_visible()
        Using SceneLanguage.Apply("en")
            Dim ctx As ManagerPageContext = ManagerFixture.Context("ec-request", "sharing-exchange")
            Dim modeStore As ExchangeRegistryAccessModeStore = DirectCast(ctx.AccessModeStore, ExchangeRegistryAccessModeStore)

            Dim page As SettingsPage = DirectCast(ExternalControlPage.Node(ctx).Content.Invoke(), SettingsPage)
            Dim t2 As SettingGroup = page.Groups.Single(Function(g) g.Id = ExternalControlKeys.T2)
            Dim t3 As SettingGroup = page.Groups.Single(Function(g) g.Id = ExternalControlKeys.T3)
            Dim t5 As SettingGroup = page.Groups.Single(Function(g) g.Id = ExternalControlKeys.T5)

            ' Strict mode keeps T2, T3, and T5 visible.
            modeStore.SetLocally(RemoteControlAccessMode.Strict)
            Assert.True(If(t2.VisibleWhen Is Nothing, True, t2.VisibleWhen.Invoke()))
            Assert.True(If(t3.VisibleWhen Is Nothing, True, t3.VisibleWhen.Invoke()))
            Assert.True(If(t5.VisibleWhen Is Nothing, True, t5.VisibleWhen.Invoke()))

            ' Personal mode hides T2 and T3 while keeping T5 visible.
            modeStore.SetLocally(RemoteControlAccessMode.Personal)
            Assert.False(t2.VisibleWhen.Invoke())
            Assert.False(t3.VisibleWhen.Invoke())
            Assert.True(If(t5.VisibleWhen Is Nothing, True, t5.VisibleWhen.Invoke()))
        End Using
    End Sub

End Class
