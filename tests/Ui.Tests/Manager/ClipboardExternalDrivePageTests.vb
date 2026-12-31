Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Linq
Imports System.Text
Imports System.Text.Json
Imports System.Threading
Imports System.Threading.Tasks
Imports FastMediaSorterCompanion
Imports Sza.UiKit.Model
Imports Ui.Tests.Fixtures
Imports Xunit

''' <summary>Targeted model and command checks for pages <c>exchange-clipboard</c>, <c>external-control</c>
''' and <c>drive</c> plus their dialogs and 13-J2 help targets (ticket FMSWIN-0469, spec 13 slices 13-H..13-J2).</summary>
<Collection("UiSerial")>
<Trait("Kind", "UiModel")>
Public Class ClipboardExternalDrivePageTests

    <Fact>
    Public Sub Three_pages_are_registered_in_share_main_with_expected_availability()
        Using SceneLanguage.Apply("ru")
            Dim readyCtx As ManagerPageContext = ManagerFixture.Context("default", "sharing")
            Assert.True(ManagerUiCatalog.HasShareMainPage(readyCtx, "exchange-clipboard"))
            Assert.False(ManagerUiCatalog.HasShareMainPage(readyCtx, "external-control"))
            Assert.True(ManagerUiCatalog.HasWindow("external-control"))
            Assert.True(ManagerUiCatalog.HasShareMainPage(readyCtx, "drive"))

            Assert.Equal(PartState.Ready, ClipboardPage.Node(readyCtx).Availability.Invoke().State)
            Assert.Equal(PartState.Ready, ExternalControlPage.Node(readyCtx).Availability.Invoke().State)
            Assert.Equal(PartState.Ready, DrivePage.Node(readyCtx).Availability.Invoke().State)

            Dim offCtx As ManagerPageContext = ManagerFixture.Context("off", "sharing")
            Assert.Equal(PartState.Absent, ClipboardPage.Node(offCtx).Availability.Invoke().State)
            ' WINDOW.md 0.21 section 2 item 6: External control opens even when neither server nor Drive is configured.
            Assert.Equal(PartState.Ready, ExternalControlPage.Node(offCtx).Availability.Invoke().State)
            Assert.Equal(PartState.Ready, DrivePage.Node(offCtx).Availability.Invoke().State)

            Dim driveOnlyCtx As ManagerPageContext = ManagerFixture.Context("clip-no-account", "sharing")
            Assert.Equal(PartState.Ready, ClipboardPage.Node(driveOnlyCtx).Availability.Invoke().State)
            Assert.Equal(PartState.Ready, ExternalControlPage.Node(driveOnlyCtx).Availability.Invoke().State)
        End Using
    End Sub

    <Fact>
    Public Async Function Clipboard_page_reads_writes_settings_validates_folders_and_notifies_on_shortcuts() As Task
        Using SceneLanguage.Apply("ru")
            Dim ctx As ManagerPageContext = ManagerFixture.Context("default", "sharing")
            Dim page = DirectCast(ClipboardPage.Node(ctx).Content.Invoke(), SettingsPage)
            Dim received = page.Groups.Single(Function(g) g.Id = "received")

            Dim folderRow = DirectCast(received.Rows.Single(Function(r) r.Id = "rcv-folder"), PathSetting)
            Assert.Null(folderRow.Validate.Invoke(""))
            Assert.Null(folderRow.Validate.Invoke("D:\Clipboard"))
            Assert.NotNull(folderRow.Validate.Invoke("relative\path"))
            folderRow.Write.Invoke("D:\Clipboard")
            Assert.Equal("D:\Clipboard", folderRow.Read.Invoke())

            Dim ticketFolder = DirectCast(received.Rows.Single(Function(r) r.Id = "rcv-ticket-folder"), PathSetting)
            Dim ticketEnabled = DirectCast(received.Rows.Single(Function(r) r.Id = "rcv-ticket-enabled"), BoolSetting)
            Assert.True(ticketFolder.VisibleWhen.Invoke())
            Assert.True(ticketEnabled.EnabledWhen.Invoke())
            ticketEnabled.Write.Invoke(True)
            Assert.True(ticketEnabled.Read.Invoke())
            ' Clearing inbox folder while receiving is on is refused.
            Assert.NotNull(ticketFolder.Validate.Invoke(""))
            ticketEnabled.Write.Invoke(False)
            Assert.Null(ticketFolder.Validate.Invoke(""))

            Dim shortcutsRow = DirectCast(received.Rows.Single(Function(r) r.Id = "rcv-shortcuts"), ActionSetting)
            Assert.Equal(PartState.Ready, shortcutsRow.Availability.Invoke().State)
            Dim session As New FixtureSession()
            Await shortcutsRow.Commands(0).Run.Invoke(New CommandContext(Array.Empty(Of String)(), Array.Empty(Of Object)(), session))
            Assert.Single(session.Notices)
            Assert.Equal(Tone.Ok, session.Notices(0).Tone)

            Dim storeCtx As ManagerPageContext = ManagerFixture.Context("default", "store")
            Dim storePage = DirectCast(ClipboardPage.Node(storeCtx).Content.Invoke(), SettingsPage)
            Dim storeShortcuts = DirectCast(storePage.Groups.Single(Function(g) g.Id = "received").Rows.Single(Function(r) r.Id = "rcv-shortcuts"), ActionSetting)
            Assert.Equal(PartState.Off, storeShortcuts.Availability.Invoke().State)
        End Using
    End Function

    <Fact>
    Public Async Function External_control_page_toggles_switch_answers_pending_request_and_loads_lists() As Task
        Using SceneLanguage.Apply("ru")
            Dim ctx As ManagerPageContext = ManagerFixture.Context("ec-request", "sharing")
            Dim page = DirectCast(ExternalControlPage.Node(ctx).Content.Invoke(), SettingsPage)

            Dim deviceGroup = page.Groups.Single(Function(g) g.Id = "t1")
            Dim switchRow = DirectCast(deviceGroup.Rows.Single(Function(r) r.Id = "switch"), BoolSetting)
            Assert.True(switchRow.Read.Invoke())
            switchRow.Write.Invoke(False)
            Assert.False(switchRow.Read.Invoke())
            switchRow.Write.Invoke(True)
            Assert.True(switchRow.Read.Invoke())

            Dim waitingGroup = page.Groups.Single(Function(g) g.Id = "t2")
            Dim pendingRows = waitingGroup.DynamicRows.Invoke()
            Dim requestRow = DirectCast(Assert.Single(pendingRows), ActionSetting)
            Assert.Equal({"allow", "decline"}, requestRow.Commands.Select(Function(c) c.Id).ToArray())
            Dim session As New FixtureSession()
            Await requestRow.Commands(0).Run.Invoke(New CommandContext(Array.Empty(Of String)(), Array.Empty(Of Object)(), session))
            Assert.Empty(waitingGroup.DynamicRows.Invoke())

            Dim controllersGroup = page.Groups.Single(Function(g) g.Id = "t3")
            Dim ctrlRows = controllersGroup.DynamicRows.Invoke()
            Dim picker = DirectCast(ctrlRows.Single(Function(r) r.Id = "t3-for"), ChoiceSetting)
            Assert.NotEmpty(picker.Choices.Invoke())

            Dim bulkRow = DirectCast(ctrlRows.Single(Function(r) r.Id = "t3-bulk"), ActionSetting)
            Dim allowCmd = bulkRow.Commands.Single(Function(c) c.Id = "bulk-always")
            Dim commandContext As New CommandContext(Array.Empty(Of String)(), Array.Empty(Of Object)(), session)
            Assert.True(allowCmd.CanRun.Invoke(commandContext))
            Dim bulkDlg = allowCmd.Confirm.Invoke(commandContext)
            Assert.NotNull(bulkDlg)
            Assert.Equal("dlg-ec-bulk-always", bulkDlg.Id)
            Assert.True(bulkDlg.Answers.Single(Function(a) a.Id = "cancel").IsDefault)
            Await allowCmd.Run.Invoke(commandContext)
            Assert.False(allowCmd.CanRun.Invoke(commandContext))
            Assert.Single(controllersGroup.DynamicRows.Invoke().Where(Function(r) r.Id = "bulk-done"))

            Dim verbRows = page.Groups.Single(Function(g) g.Id = "t4").DynamicRows.Invoke()
            Assert.Contains(verbRows, Function(r) r.Id.StartsWith("accepted-class.", StringComparison.Ordinal))
            Assert.Contains(verbRows, Function(r) r.Id.StartsWith("t4-verb.", StringComparison.Ordinal))
            Dim logList = DirectCast(page.Groups.Single(Function(g) g.Id = "t5").Rows.Single(Function(r) r.Id = "t5-list"), ListSetting)
            Dim logLoaded = Await logList.List.CreateSource().LoadAsync(CancellationToken.None)
            Assert.Equal(12, logLoaded.Count)

            Dim alwaysDlg = ExternalControlPage.AlwaysQuestion("Pixel 8")
            Assert.Equal("dlg-ec-always", alwaysDlg.Id)
            Assert.Equal(AnswerRole.Cancel, alwaysDlg.Answers(0).Role)
            Assert.True(alwaysDlg.Answers(0).IsDefault)
        End Using
    End Function

    <Fact>
    Public Async Function External_control_page_supports_drive_only_t1_state_and_via_gd_controllers() As Task
        Using SceneLanguage.Apply("en")
            Dim driveOnlyCtx As ManagerPageContext = ManagerFixture.Context("clip-no-account", "sharing")
            Dim page = DirectCast(ExternalControlPage.Node(driveOnlyCtx).Content.Invoke(), SettingsPage)

            Dim deviceGroup = page.Groups.Single(Function(g) g.Id = "t1")
            Dim dynRows = deviceGroup.DynamicRows.Invoke()
            Dim stateRow = DirectCast(dynRows.Single(Function(r) r.Id = ExternalControlKeys.StateReady), InfoSetting)
            Assert.Equal(ExternalControlWords.Text(ExternalControlKeys.StateReady), stateRow.Value.Invoke())
            Assert.DoesNotContain(dynRows, Function(r) r.Id = "ec-server")
            Assert.Contains(dynRows, Function(r) r.Id = "ec-drive")

            Dim controllersGroup = page.Groups.Single(Function(g) g.Id = "t3")
            Dim ctrlRows = controllersGroup.DynamicRows.Invoke()
            Dim picker = DirectCast(ctrlRows.Single(Function(r) r.Id = "t3-for"), ChoiceSetting)
            Assert.Contains(picker.Choices.Invoke(), Function(c) c.Text.Contains("via GD"))
            Dim table = DirectCast(ctrlRows.Single(Function(r) r.Id = "t3-table"), ChoiceTableSetting)
            Dim safeGroup = table.Read.Invoke().Groups.Single(Function(g) g.Id = ExternalControlKeys.ClassSafe)
            Await table.SelectCell.Invoke(New ChoiceTableSelection(True, safeGroup.Id, Nothing, ExternalControlAccessModel.ColAskId, Nothing))
            Dim entries = driveOnlyCtx.ExternalControlPorts().Entries.Invoke()
            Dim settings = entries.Single().ReadSettings.Invoke()
            Assert.NotNull(settings.Controller(ExchangeDeviceAgent.DriveCommandEntryId, "dev-pixel-drive"))
        End Using
    End Function

    <Fact>
    Public Async Function External_control_page_supports_new_devices_and_bulk_all_to_all_atomically_across_server_and_drive() As Task
        Using SceneLanguage.Apply("en")
            Dim ctx As ManagerPageContext = ManagerFixture.Context("default", "sharing")
            Dim sharedSettings As RemoteControlSettings = RemoteControlSettings.Off.WithListening(True)
            Dim saveCalls As Integer = 0
            Dim serverControllers As ExternalControlController() = {New ExternalControlController("srv-1", "ks-1", "Laptop", True, String.Empty, "fms-windows", RemoteControlTransportKind.Server)}
            Dim driveControllers As ExternalControlController() = {New ExternalControlController("drv-1", "kd-1", "Phone", True, String.Empty, "fms-android", RemoteControlTransportKind.Drive)}
            Dim serverEntry As New ExternalControlEntry(ExchangeDeviceAgent.CommandEntryId, "exchange.example",
                Function() serverControllers, Function() sharedSettings,
                Function(edit)
                    saveCalls += 1
                    sharedSettings = edit(sharedSettings)
                    Return True
                End Function,
                transport:=RemoteControlTransportKind.Server, storageGroup:="share-manager-store")
            Dim driveEntry As New ExternalControlEntry(ExchangeDeviceAgent.DriveCommandEntryId, "Google Drive",
                Function() driveControllers, Function() sharedSettings,
                Function(edit)
                    saveCalls += 1
                    sharedSettings = edit(sharedSettings)
                    Return True
                End Function,
                transport:=RemoteControlTransportKind.Drive, storageGroup:="share-manager-store")
            Dim ports As New ExternalControlPorts With {
                .Switch = New ExchangeRegistryCommandSwitch(ExchangeCommandProgram.ShareManager, New InMemoryExchangeSettingsPort("1")),
                .Entries = Function() New ExternalControlEntry() {serverEntry, driveEntry},
                .Verbs = Function() New RemoteControlVerbInfo() {
                    New RemoteControlVerbInfo("status", RemoteControlRisk.Safe, RemoteControlConfirm.Grant, Array.Empty(Of String)()),
                    New RemoteControlVerbInfo("device lock", RemoteControlRisk.DevicePower, RemoteControlConfirm.Grant, Array.Empty(Of String)())},
                .VerbSummary = AddressOf RemoteConsentPrompt.VerbWords,
                .ReadLog = Function(n) Array.Empty(Of String)()}
            ctx.ReadExternalControlPorts = Function() ports

            Dim page = DirectCast(ExternalControlPage.Node(ctx).Content.Invoke(), SettingsPage)
            Dim controllersGroup = page.Groups.Single(Function(g) g.Id = "t3")
            Dim ctrlRows = controllersGroup.DynamicRows.Invoke()
            Dim picker = DirectCast(ctrlRows.Single(Function(r) r.Id = "t3-for"), ChoiceSetting)
            Assert.Equal(ExternalControlKeys.NewDevices, picker.Choices.Invoke()(1).AutomationId)

            Dim bulkRow = DirectCast(ctrlRows.Single(Function(r) r.Id = "t3-bulk"), ActionSetting)
            Dim allToAllCmd = bulkRow.Commands.Single(Function(c) c.Id = ExternalControlKeys.BulkAllToAll)
            Dim session As New FixtureSession()
            Await allToAllCmd.Run.Invoke(New CommandContext(Array.Empty(Of String)(), Array.Empty(Of Object)(), session))

            ' Shared StorageGroup commits BOTH server and Drive carriers in ONE atomic write.
            Assert.Equal(1, saveCalls)
            Assert.NotNull(sharedSettings.Controller(ExchangeDeviceAgent.CommandEntryId, "srv-1"))
            Assert.NotNull(sharedSettings.Controller(ExchangeDeviceAgent.DriveCommandEntryId, "drv-1"))
            Assert.NotNull(sharedSettings.NewDeviceTemplate(ExchangeDeviceAgent.CommandEntryId))
            Assert.NotNull(sharedSettings.NewDeviceTemplate(ExchangeDeviceAgent.DriveCommandEntryId))
        End Using
    End Function

    <Fact>
    Public Sub W24_c1_in_share_manager_offers_exchange_until_an_account_or_drive_exists()
        Using SceneLanguage.Apply("en")
            Dim ctx As ManagerPageContext = ManagerFixture.Context("default", "sharing")
            Dim entries As ExternalControlEntry() = Array.Empty(Of ExternalControlEntry)()
            Dim ports As New ExternalControlPorts With {
                .Switch = New ExchangeRegistryCommandSwitch(ExchangeCommandProgram.ShareManager, New InMemoryExchangeSettingsPort("1")),
                .Entries = Function() entries,
                .Controller = New ExternalControlControllerHost With {
                    .Devices = Function() Array.Empty(Of RemoteControlTargetDevice)(),
                    .LoadLastTargetId = Function() Nothing,
                    .CurrentLanguage = Function() "en"}}
            ctx.ReadExternalControlPorts = Function() ports

            Dim page = DirectCast(ExternalControlPage.Node(ctx).Content.Invoke(), SettingsPage)
            Dim c1 = page.Groups.Single(Function(g) g.Id = "c1")

            Dim empty = DirectCast(Assert.Single(c1.DynamicRows.Invoke()), InfoSetting)
            Assert.Equal("c1-no-account-channel", empty.Id)
            Assert.Equal("c1-open-exchange", empty.Command.Id)

            entries = New ExternalControlEntry() {
                New ExternalControlEntry(ExchangeDeviceAgent.DriveCommandEntryId, "Google Drive",
                    Function() Array.Empty(Of ExternalControlController)(), Function() RemoteControlSettings.Off,
                    Function(edit) True, transport:=RemoteControlTransportKind.Drive)}
            Assert.Equal("c1-empty", Assert.Single(c1.DynamicRows.Invoke()).Id)
        End Using
    End Sub

    <Fact>
    Public Async Function Drive_page_reflects_states_loads_queue_and_routes_commands() As Task
        Using SceneLanguage.Apply("ru")
            Dim ctx As ManagerPageContext = ManagerFixture.Context("default", "sharing")
            Dim helpOpened As String = Nothing
            Dim signInChanged As Integer = 0
            ctx.OpenDriveHelpAction = Sub(id) helpOpened = id
            ctx.NotifyDriveSignInChanged = Sub() signInChanged += 1

            Dim page = DirectCast(DrivePage.Node(ctx).Content.Invoke(), SettingsPage)
            Dim accGroup = page.Groups.Single(Function(g) g.Id = "account")
            Dim devGroup = page.Groups.Single(Function(g) g.Id = "device")

            Dim stateRow = DirectCast(accGroup.Rows.Single(Function(r) r.Id = "drv-state"), StateSetting)
            Assert.Equal(PartState.Ready, stateRow.State.Invoke().State)
            Assert.Equal(PartState.Absent, stateRow.Command.Availability.Invoke().State)

            Dim queueRow = DirectCast(devGroup.Rows.Single(Function(r) r.Id = "drv-queue"), ListSetting)
            Dim queueItems = Await queueRow.List.CreateSource().LoadAsync(CancellationToken.None)
            Assert.Equal(3, queueItems.Count)

            Dim helpCmd = accGroup.Commands.Single(Function(c) c.Id = "drv-help")
            Dim session As New FixtureSession()
            Await helpCmd.Run.Invoke(New CommandContext(Array.Empty(Of String)(), Array.Empty(Of Object)(), session))
            Assert.Equal("share-settings.drive", helpOpened)

            Dim signOutCmd = accGroup.Commands.Single(Function(c) c.Id = "drv-signout")
            Assert.Equal(PartState.Ready, signOutCmd.Availability.Invoke().State)
            Await signOutCmd.Run.Invoke(New CommandContext(Array.Empty(Of String)(), Array.Empty(Of Object)(), session))
            Assert.Equal(1, signInChanged)

            Dim notCfgCtx As ManagerPageContext = ManagerFixture.Context("drv-not-configured", "sharing")
            Dim notCfgPage = DirectCast(DrivePage.Node(notCfgCtx).Content.Invoke(), SettingsPage)
            Dim notCfgState = DirectCast(notCfgPage.Groups.Single(Function(g) g.Id = "account").Rows.Single(Function(r) r.Id = "drv-state"), StateSetting)
            Assert.Equal(PartState.Restricted, notCfgState.State.Invoke().State)

            Dim signingInCtx As ManagerPageContext = ManagerFixture.Context("drv-signing-in", "sharing")
            Dim signingInPage = DirectCast(DrivePage.Node(signingInCtx).Content.Invoke(), SettingsPage)
            Dim signingInState = DirectCast(signingInPage.Groups.Single(Function(g) g.Id = "account").Rows.Single(Function(r) r.Id = "drv-state"), StateSetting)
            Assert.True(signingInState.Busy.Invoke())
            Assert.Equal(PartState.Ready, signingInState.Command.Availability.Invoke().State)
        End Using
    End Function

    <Fact>
    Public Sub All_four_account_pages_resolve_their_13_J2_help_targets()
        Using SceneLanguage.Apply("ru")
            Dim map = FixtureHost.RepositoryHelpMap()
            Dim ctx As ManagerPageContext = ManagerFixture.Context("default", "sharing")
            For Each pair In {
                (PublishingPage.Node(ctx), "share-settings.exchange-publishing"),
                (ClipboardPage.Node(ctx), "share-settings.exchange-clipboard"),
                (ExternalControlPage.Node(ctx), "share-settings.external-control"),
                (DrivePage.Node(ctx), "share-settings.drive")
            }
                Assert.Equal(pair.Item2, pair.Item1.HelpId)
                Assert.True(Global.fmsl.ContextHelp.HasTarget(map, pair.Item2), $"Help target missing: {pair.Item2}")
            Next
        End Using
    End Sub

    <Fact>
    Public Async Function External_control_page_supports_dual_role_views_and_switch_routes_to_this_device() As Task
        Using SceneLanguage.Apply("en")
            Dim ctx As ManagerPageContext = ManagerFixture.Context("ec-request", "sharing")
            Dim basePorts = ctx.ExternalControlPorts()
            Dim savedView As String = Nothing
            Dim targetDev As New RemoteControlTargetDevice("dev-remote", "Viewer PC", "FastMediaSorter", RemoteControlTransportKind.Server, True, "", "KEM-R")
            Dim manifestJson As String = "{""product"":""FastMediaSorter"",""exe"":""FastMediaSorter_LITE.exe"",""cliVersion"":""1.10"",""commands"":[" &
                "{""name"":""commands"",""risk"":""safe"",""remote"":{""confirm"":""grant"",""since"":""1.2"",""access"":""always""},""args"":[{""name"":""lang"",""kind"":""string"",""required"":false}]}," &
                "{""name"":""device brightness-set"",""risk"":""safe"",""remote"":{""confirm"":""grant"",""since"":""1.5"",""access"":""always""}}," &
                "{""name"":""schedule list"",""risk"":""reads-user-data"",""remote"":{""confirm"":""grant"",""since"":""1.11"",""access"":""always""}}," &
                "{""name"":""schedule run"",""risk"":""writes-user-data"",""remote"":{""confirm"":""grant"",""since"":""1.11"",""access"":""ask""}}" &
                "]}"
            Dim carrier As New StubManagerCarrier(
                Function(verb)
                    If verb = "commands" Then Return RemoteControlCarrierReply.Sealed(RemoteControlAnswer.Done(manifestJson))
                    If verb = "schedule list" Then Return RemoteControlCarrierReply.Sealed(RemoteControlAnswer.Done("{""operations"":[{""id"":""op-1"",""name"":""Sync""}]}"))
                    Return RemoteControlCarrierReply.Sealed(RemoteControlAnswer.Done(Nothing))
                End Function)
            basePorts.Controller = New ExternalControlControllerHost With {
                .Devices = Function() New RemoteControlTargetDevice() {targetDev},
                .CarrierOf = Function(d) carrier,
                .CurrentLanguage = Function() "en"}
            basePorts.LoadLastView = Function() savedView
            basePorts.SaveLastView = Sub(v) savedView = v
            basePorts.OpenedFromSwitchOn = Function() False
            ctx.ReadExternalControlPorts = Function() basePorts

            Dim page = DirectCast(ExternalControlPage.Node(ctx).Content.Invoke(), SettingsPage)
            Assert.Equal({"my-devices-link", "ec-view", "t2", "c1", "c2", "not-allowed-there", "c3", "t1", "t3", "t4", "t5"},
                         page.Groups.Select(Function(g) g.Id).ToArray())

            Dim waitingGroup = page.Groups.Single(Function(g) g.Id = "t2")
            Assert.True(waitingGroup.VisibleWhen Is Nothing OrElse waitingGroup.VisibleWhen.Invoke())
            Dim c1Group = page.Groups.Single(Function(g) g.Id = "c1")
            Dim c2Group = page.Groups.Single(Function(g) g.Id = "c2")
            Dim c3Group = page.Groups.Single(Function(g) g.Id = "c3")
            Dim deviceGroup = page.Groups.Single(Function(g) g.Id = "t1")
            Dim controllersGroup = page.Groups.Single(Function(g) g.Id = "t3")

            Assert.True(c1Group.VisibleWhen.Invoke())
            Assert.False(deviceGroup.VisibleWhen.Invoke())
            Assert.False(c3Group.InitiallyOpen)

            Assert.True(basePorts.Controller.Pick("dev-remote"))
            Await basePorts.Controller.LoadCommandsAsync(CancellationToken.None)
            Dim c2Rows = c2Group.DynamicRows.Invoke()
            Assert.IsType(Of SliderSetting)(c2Rows.Single(Function(r) r.Id = "do.device-brightness-set"))
            Await basePorts.Controller.SendWithArgsAsync(basePorts.Controller.OfferedManifest().Verbs.Single(Function(v) v.Name = "schedule list"), Nothing, CancellationToken.None)
            Dim afterSchedule = c2Group.DynamicRows.Invoke()
            Dim schedRow = Assert.IsType(Of ActionSetting)(afterSchedule.Single(Function(r) r.Id = "list-row.schedule-list.1"))
            Assert.Contains(schedRow.Commands, Function(c) c.Id = "do.schedule-run.1")

            ' Turning switch ON switches view to ThisDevice and opens T3.
            Dim swRow = DirectCast(deviceGroup.Rows.Single(Function(r) r.Id = "switch"), BoolSetting)
            swRow.Write.Invoke(True)
            Assert.True(deviceGroup.VisibleWhen.Invoke())
            Assert.True(waitingGroup.VisibleWhen Is Nothing OrElse waitingGroup.VisibleWhen.Invoke())
            Assert.Equal(CType(True, Boolean?), controllersGroup.OpenWhen.Invoke())
        End Using
    End Function

    Private NotInheritable Class StubManagerCarrier
        Implements IRemoteCommandCarrier

        Private ReadOnly _respond As Func(Of String, RemoteControlCarrierReply)

        Public Sub New(respond As Func(Of String, RemoteControlCarrierReply))
            _respond = respond
        End Sub

        Public Function AskAsync(target As RemoteControlTargetDevice, requestId As String, clear As Byte(), ttlSeconds As Integer,
                                 ct As CancellationToken) As Task(Of RemoteControlCarrierReply) Implements IRemoteCommandCarrier.AskAsync
            Using doc As JsonDocument = JsonDocument.Parse(Encoding.UTF8.GetString(clear))
                Return Task.FromResult(_respond.Invoke(doc.RootElement.GetProperty("verb").GetString()))
            End Using
        End Function

    End Class

End Class
