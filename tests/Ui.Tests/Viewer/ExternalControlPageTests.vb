Option Strict On

Imports System.Collections.Generic
Imports System.Linq
Imports System.Text
Imports System.Text.Json
Imports System.Threading
Imports System.Threading.Tasks
Imports fmsl
Imports Sza.UiKit.Model
Imports Ui.Tests.Fixtures
Imports Xunit

''' <summary>FMSWIN-0479 / 20-E2: External control page groups, switch, pending requests, controllers and log list.</summary>
<Trait("Kind", "UiModel")>
Public NotInheritable Class ExternalControlPageTests

    <Fact>
    Public Async Function Page_declares_two_groups_and_log_list_and_opens_controllers_when_turned_on() As Task
        Dim fx As New ViewerFixture()
        Dim port As New InMemoryExchangeSettingsPort("0")
        Dim pending As New ExternalControlPendingList()
        Dim answered As Boolean? = Nothing
        pending.Add("Phone asks Viewer", "show", "Safe", Sub(ok) answered = ok)

        Dim ports As New ExternalControlPorts With {
            .Switch = New ExchangeRegistryCommandSwitch(ExchangeCommandProgram.Viewer, port),
            .Entries = Function() Array.Empty(Of ExternalControlEntry)(),
            .Verbs = Function() New RemoteControlVerbInfo() {
                New RemoteControlVerbInfo("status", RemoteControlRisk.Safe, RemoteControlConfirm.Grant, Array.Empty(Of String)())},
            .VerbSummary = AddressOf RemoteConsentPrompt.VerbWords,
            .ReadLog = Function(n) New String() {
                RemoteControlLogWriter.Describe(New RemoteControlLogEntry(
                    New DateTimeOffset(2026, 11, 28, 10, 0, 0, TimeSpan.Zero),
                    "Phone", "dev-1", True, "status", "safe", Array.Empty(Of String)(), 0, 0, "done", Nothing, 0)),
                RemoteControlLogWriter.Describe(New RemoteControlLogEntry(
                    New DateTimeOffset(2026, 11, 28, 10, 5, 0, TimeSpan.Zero),
                    "Phone", "dev-1", True, "show", "safe", Array.Empty(Of String)(), 0, 0, "declined", Nothing, Nothing))},
            .Pending = pending}

        Dim page = ExternalControlPage.Build(fx.Context(), ports)
        Assert.Equal({"my-devices-link", "t1", "t2", "t3", "t4", "t5"}, page.Groups.Select(Function(g) g.Id).ToArray())
        Assert.Equal({"close"}, page.Commands.Select(Function(c) c.Id).ToArray())
        Dim linkRow = Assert.IsType(Of ActionSetting)(page.Groups(0).DynamicRows.Invoke().Single())
        Await linkRow.Commands.Single(Function(c) c.Id = ExternalControlElementIds.MyDevices).Run.Invoke(New CommandContext(Array.Empty(Of String)(), Array.Empty(Of Object)(), New DummySession()))
        Assert.Contains("OpenMyDevices", fx.SettingsHost.Calls)

        Dim deviceGroup = page.Groups.Single(Function(g) g.Id = "t1")
        Dim waitingGroup = page.Groups.Single(Function(g) g.Id = "t2")
        Dim controllersGroup = page.Groups.Single(Function(g) g.Id = "t3")
        Assert.Null(controllersGroup.OpenWhen.Invoke())

        Dim swRow = Assert.IsType(Of BoolSetting)(deviceGroup.Rows.Single(Function(r) r.Id = "switch"))
        Assert.False(swRow.Read.Invoke())
        swRow.Write.Invoke(True)
        Assert.True(swRow.Read.Invoke())
        Assert.Equal(CType(True, Boolean?), controllersGroup.OpenWhen.Invoke())

        Dim stateRows = deviceGroup.DynamicRows.Invoke()
        Assert.Single(stateRows)
        Assert.Equal("state-no-server", stateRows(0).Id)

        Dim reqRows = waitingGroup.DynamicRows.Invoke()
        Assert.Single(reqRows)
        Dim reqAction = Assert.IsType(Of ActionSetting)(reqRows(0))
        Assert.Equal({"allow", "decline"}, reqAction.Commands.Select(Function(c) c.Id).ToArray())
        Await reqAction.Commands(0).Run.Invoke(New CommandContext(Array.Empty(Of String)(), Array.Empty(Of Object)(), New DummySession()))
        Assert.Equal(CType(True, Boolean?), answered)

        Dim logRow = Assert.IsType(Of ListSetting)(page.Groups.Single(Function(g) g.Id = "t5").Rows.Single(Function(r) r.Id = "t5-list"))
        Dim logList = Assert.IsType(Of ListSpec(Of ExternalControlLogRow))(logRow.List)
        Assert.Equal("externalControlLog", logList.Id)
        Assert.Equal("t5-empty", logList.Empty.Invoke().AutomationId)
        Assert.Equal({"time", "device", "program", "request", "result"}, logList.Columns.Select(Function(c) c.Id).ToArray())
        Dim logRows = Await logList.Load.Invoke(CancellationToken.None)
        Assert.Equal(2, logRows.Count)
        Assert.Equal("show", logRows(0).Line.Verb)
    End Function

    <Fact>
    Public Sub Always_question_defaults_to_cancel()
        Dim q = ExternalControlPage.AlwaysQuestion("Phone")
        Assert.Equal("dlg-ec-always", q.Id)
        Assert.True(q.Answers.Single(Function(a) a.Id = "cancel").IsDefault)
        Assert.False(q.Answers.Single(Function(a) a.Id = "always").IsDefault)
    End Sub

    <Fact>
    Public Sub Bulk_always_question_defaults_to_cancel()
        Dim q = ExternalControlDialogs.BulkAlwaysQuestion("Phone", {"Safe commands", "Commands that read your data"})
        Assert.Equal("dlg-ec-bulk-always", q.Id)
        Assert.True(q.Answers.Single(Function(a) a.Id = "cancel").IsDefault)
        Assert.False(q.Answers.Single(Function(a) a.Id = "always").IsDefault)
        Assert.Contains("Phone", q.Message)
        Assert.Contains("Safe commands", q.Message)
    End Sub

    <Fact>
    Public Async Function Controllers_t3_table_supports_picker_bulk_ops_and_undo() As Task
        Dim fx As New ViewerFixture()
        Dim port As New InMemoryExchangeSettingsPort("1")
        Dim settings As RemoteControlSettings = RemoteControlSettings.Off.WithListening(True)
        Dim controllers As ExternalControlController() = {
            New ExternalControlController("dev-1", "key-1", "Phone", True, String.Empty, "fms-android"),
            New ExternalControlController("dev-2", "key-2", "Tablet", False, String.Empty, "fms-windows")}
        Dim entry As New ExternalControlEntry("entry-1", "server-1",
            Function() controllers,
            Function() settings,
            Function(edit)
                settings = edit(settings)
                Return True
            End Function)
        Dim ports As New ExternalControlPorts With {
            .Switch = New ExchangeRegistryCommandSwitch(ExchangeCommandProgram.Viewer, port),
            .Entries = Function() New ExternalControlEntry() {entry},
            .Verbs = Function() New RemoteControlVerbInfo() {
                New RemoteControlVerbInfo("status", RemoteControlRisk.Safe, RemoteControlConfirm.Grant, Array.Empty(Of String)()),
                New RemoteControlVerbInfo("device screenshot", RemoteControlRisk.ReadsUserData, RemoteControlConfirm.Grant, Array.Empty(Of String)())},
            .VerbSummary = AddressOf RemoteConsentPrompt.VerbWords,
            .ReadLog = Function(n) Array.Empty(Of String)()}

        Dim page = ExternalControlPage.Build(fx.Context(), ports)
        Dim controllersGroup = page.Groups.Single(Function(g) g.Id = "t3")
        Dim rows = controllersGroup.DynamicRows.Invoke()
        Dim picker = DirectCast(rows.Single(Function(r) r.Id = "t3-for"), ChoiceSetting)
        Assert.Equal(ChoiceStyle.Radio, picker.Style)
        Assert.Equal(ExternalControlAccessModel.AllDevicesPickerId, picker.Read.Invoke())
        Dim pickerItems = picker.Choices.Invoke()
        Assert.Equal(4, pickerItems.Length)
        Assert.Equal({"all-devices", "new-devices", "device.1", "device.2"}, pickerItems.Select(Function(i) i.AutomationId).ToArray())
        Assert.Contains("Fast Media Sorter & Organizer for Android", pickerItems(2).Text)
        Assert.DoesNotContain("fms-android", pickerItems(2).Text)
        Assert.Contains(ProductNames.Full, pickerItems(3).Text)
        Assert.DoesNotContain("fms-windows", pickerItems(3).Text)

        Dim bulkRow = DirectCast(rows.Single(Function(r) r.Id = "t3-bulk"), ActionSetting)
        Dim allowCmd = bulkRow.Commands.Single(Function(c) c.Id = "bulk-always")
        Dim ctx As New CommandContext(Array.Empty(Of String)(), Array.Empty(Of Object)(), New DummySession())
        Assert.True(allowCmd.CanRun.Invoke(ctx))
        Dim confirmDlg = allowCmd.Confirm.Invoke(ctx)
        Assert.NotNull(confirmDlg)
        Assert.Equal("dlg-ec-bulk-always", confirmDlg.Id)

        Dim tableRow = DirectCast(rows.Single(Function(r) r.Id = "t3-table"), ChoiceTableSetting)
        Dim tableData = tableRow.Read.Invoke()
        Assert.Equal("col-command", tableData.CaptionHeadingAutomationId)
        Assert.Equal({"col-none", "col-ask", "col-always"}, tableData.Columns.Select(Function(c) c.AutomationId).ToArray())
        Assert.Equal(2, tableData.Groups.Length)
        Assert.Equal("class-safe", tableData.Groups(0).AutomationId)
        Assert.Equal("cell.class-safe", tableData.Groups(0).CellIdPrefix)
        Assert.Equal("row.row-basics", tableData.Groups(0).Rows(0).AutomationId)
        Assert.Equal("cell.row-basics", tableData.Groups(0).Rows(0).CellIdPrefix)
        Assert.Equal("row.device-screenshot", tableData.Groups(1).Rows(0).AutomationId)
        Assert.Equal("cell.device-screenshot", tableData.Groups(1).Rows(0).CellIdPrefix)

        Await allowCmd.Run.Invoke(ctx)
        Dim verbs = ports.Verbs.Invoke()
        Assert.Equal(RemoteControlGrantLevel.Always, settings.Controller("entry-1", "dev-1").LevelFor(verbs(1), verbs))
        Assert.Equal(RemoteControlGrantLevel.Always, settings.Controller("entry-1", "dev-2").LevelFor(verbs(1), verbs))
        Assert.False(allowCmd.CanRun.Invoke(ctx))

        Dim afterRows = controllersGroup.DynamicRows.Invoke()
        Dim undoRow = DirectCast(afterRows.Single(Function(r) r.Id = "bulk-done"), ActionSetting)
        Await undoRow.Commands.Single(Function(c) c.Id = "undo").Run.Invoke(ctx)
        Assert.Null(settings.Controller("entry-1", "dev-1"))
        Assert.Empty(controllersGroup.DynamicRows.Invoke().Where(Function(r) r.Id = "bulk-done"))
    End Function

    <Fact>
    Public Async Function W22_Bulk_all_to_all_is_always_visible_warns_applies_undoes_and_rolls_back_on_save_failure() As Task
        Dim fx As New ViewerFixture()
        Dim port As New InMemoryExchangeSettingsPort("1")
        Dim settingsA As RemoteControlSettings = RemoteControlSettings.Off.WithListening(True)
        Dim settingsB As RemoteControlSettings = RemoteControlSettings.Off.WithListening(True)
        Dim failSecondSave As Boolean = False
        Dim controllersA As ExternalControlController() = {New ExternalControlController("dev-1", "key-1", "Phone", True, String.Empty, "fms-android")}
        Dim controllersB As ExternalControlController() = {New ExternalControlController("dev-2", "key-2", "Tablet", True, String.Empty, "fms-windows")}
        Dim entryA As New ExternalControlEntry("entry-a", "srv-a", Function() controllersA, Function() settingsA,
            Function(edit)
                settingsA = edit(settingsA)
                Return True
            End Function)
        Dim entryB As New ExternalControlEntry("entry-b", "srv-b", Function() controllersB, Function() settingsB,
            Function(edit)
                If failSecondSave Then Return False
                settingsB = edit(settingsB)
                Return True
            End Function)
        Dim ports As New ExternalControlPorts With {
            .Switch = New ExchangeRegistryCommandSwitch(ExchangeCommandProgram.Viewer, port),
            .Entries = Function() New ExternalControlEntry() {entryA, entryB},
            .Verbs = Function() New RemoteControlVerbInfo() {
                New RemoteControlVerbInfo("status", RemoteControlRisk.Safe, RemoteControlConfirm.Grant, Array.Empty(Of String)()),
                New RemoteControlVerbInfo("share add", RemoteControlRisk.WritesUserData, RemoteControlConfirm.Device, Array.Empty(Of String)()),
                New RemoteControlVerbInfo("device lock", RemoteControlRisk.DevicePower, RemoteControlConfirm.Grant, Array.Empty(Of String)()),
                New RemoteControlVerbInfo("device exec", RemoteControlRisk.RunsCode, RemoteControlConfirm.Grant, Array.Empty(Of String)())},
            .VerbSummary = AddressOf RemoteConsentPrompt.VerbWords,
            .ReadLog = Function(n) Array.Empty(Of String)()}

        Dim page = ExternalControlPage.Build(fx.Context(), ports)
        Dim controllersGroup = page.Groups.Single(Function(g) g.Id = "t3")
        Dim rows = controllersGroup.DynamicRows.Invoke()
        Dim picker = DirectCast(rows.Single(Function(r) r.Id = "t3-for"), ChoiceSetting)
        Dim bulkRow = DirectCast(rows.Single(Function(r) r.Id = "t3-bulk"), ActionSetting)
        Dim allToAllCmd = bulkRow.Commands.Single(Function(c) c.Id = ExternalControlKeys.BulkAllToAll)
        Dim ctx As New CommandContext(Array.Empty(Of String)(), Array.Empty(Of Object)(), New DummySession())

        ' Always visible regardless of picker selection (all-devices, new-devices, single device).
        For Each pick In {ExternalControlAccessModel.AllDevicesPickerId, ExternalControlAccessModel.NewDevicesPickerId, picker.Choices.Invoke()(2).Id}
            picker.Write.Invoke(pick)
            Assert.NotNull(DirectCast(controllersGroup.DynamicRows.Invoke().Single(Function(r) r.Id = "t3-bulk"), ActionSetting).Commands.SingleOrDefault(Function(c) c.Id = ExternalControlKeys.BulkAllToAll))
        Next

        ' Confirm dialog names device-power and runs-code classes with cancel holding focus.
        Dim dlg = allToAllCmd.Confirm.Invoke(ctx)
        Assert.Equal("dlg-ec-bulk-all-to-all", dlg.Id)
        Assert.True(dlg.Answers.Single(Function(a) a.Id = "cancel").IsDefault)
        Assert.Contains(ExternalControlWords.ClassName(RemoteControlRisk.DevicePower), dlg.Message)
        Assert.Contains(ExternalControlWords.ClassName(RemoteControlRisk.RunsCode), dlg.Message)

        ' Save failure on second entry rolls back first entry cleanly.
        failSecondSave = True
        Await allToAllCmd.Run.Invoke(ctx)
        Assert.Null(settingsA.Controller("entry-a", "dev-1"))
        Assert.Null(settingsA.NewDeviceTemplate("entry-a"))
        Assert.Null(settingsB.Controller("entry-b", "dev-2"))
        Assert.Null(settingsB.NewDeviceTemplate("entry-b"))

        ' Succeed -> both entries' listed devices and templates set (confirm: device clamped to ask).
        failSecondSave = False
        Await allToAllCmd.Run.Invoke(ctx)
        Dim verbs = ports.Verbs.Invoke()
        Assert.Equal(RemoteControlGrantLevel.Ask, settingsA.Controller("entry-a", "dev-1").LevelFor(verbs(1), verbs))
        Assert.Equal(RemoteControlGrantLevel.Always, settingsA.Controller("entry-a", "dev-1").LevelFor(verbs(2), verbs))
        Assert.Equal(RemoteControlGrantLevel.Ask, settingsA.NewDeviceTemplate("entry-a").LevelFor(verbs(1), verbs))
        Assert.Equal(RemoteControlGrantLevel.Always, settingsB.NewDeviceTemplate("entry-b").LevelFor(verbs(3), verbs))
        Assert.False(allToAllCmd.CanRun.Invoke(ctx))

        ' Undo restores both listed devices and new-devices templates.
        Dim undoRow = DirectCast(controllersGroup.DynamicRows.Invoke().Single(Function(r) r.Id = "bulk-done"), ActionSetting)
        Await undoRow.Commands.Single(Function(c) c.Id = "undo").Run.Invoke(ctx)
        Assert.Null(settingsA.Controller("entry-a", "dev-1"))
        Assert.Null(settingsA.NewDeviceTemplate("entry-a"))
        Assert.Null(settingsB.Controller("entry-b", "dev-2"))
        Assert.Null(settingsB.NewDeviceTemplate("entry-b"))
    End Function

    <Fact>
    Public Async Function Dual_role_page_exposes_two_views_t2_above_both_c1_picker_c2_intent_groups_and_closed_c3() As Task
        Dim fx As New ViewerFixture()
        Dim port As New InMemoryExchangeSettingsPort("0")
        Dim pending As New ExternalControlPendingList()
        pending.Add("Phone asks Viewer", "show", "Safe", Sub(ok) Return)

        Dim savedView As String = Nothing
        Dim savedTarget As String = Nothing
        Dim sentVerbs As New List(Of String)()

        Dim reachOnline As New RemoteControlTargetDevice("dev-reach", "Laptop", "FastMediaSorter", RemoteControlTransportKind.Server, True, "", "KEM-1")
        Dim reachOffline As New RemoteControlTargetDevice("dev-off", "Desktop", "FastMediaSorter", RemoteControlTransportKind.Server, False, "2026-12-13T00:00:00Z", "KEM-2")
        Dim keyless As New RemoteControlTargetDevice("dev-nokey", "Tablet", "fms-android", RemoteControlTransportKind.Server, True, "", "")

        Dim manifestJson As String = "{""product"":""FastMediaSorter"",""exe"":""FastMediaSorter_LITE.exe"",""cliVersion"":""1.10"",""commands"":[" &
            "{""name"":""commands"",""risk"":""safe"",""remote"":{""confirm"":""grant"",""since"":""1.2"",""access"":""always""},""args"":[{""name"":""lang"",""kind"":""string"",""required"":false}]}," &
            "{""name"":""status"",""risk"":""safe"",""remote"":{""confirm"":""grant"",""since"":""1.2"",""access"":""always""}}," &
            "{""name"":""device status"",""risk"":""safe"",""remote"":{""confirm"":""grant"",""since"":""1.5"",""access"":""always""}}," &
            "{""name"":""device volume-get"",""risk"":""safe"",""remote"":{""confirm"":""grant"",""since"":""1.5"",""access"":""always""}}," &
            "{""name"":""device volume-set"",""risk"":""safe"",""remote"":{""confirm"":""grant"",""since"":""1.5"",""access"":""always""}}," &
            "{""name"":""device media-control"",""risk"":""safe"",""remote"":{""confirm"":""grant"",""since"":""1.5"",""access"":""always""}}," &
            "{""name"":""device lock"",""risk"":""device-power"",""remote"":{""confirm"":""grant"",""since"":""1.5"",""access"":""ask""}}," &
            "{""name"":""device power-cancel"",""risk"":""safe"",""remote"":{""confirm"":""grant"",""since"":""1.5"",""access"":""always""}}," &
            "{""name"":""broadcast list"",""risk"":""reads-user-data"",""remote"":{""confirm"":""grant"",""since"":""1.11"",""access"":""always""}}," &
            "{""name"":""broadcast stop"",""risk"":""writes-user-data"",""remote"":{""confirm"":""grant"",""since"":""1.11"",""access"":""ask""}}," &
            "{""name"":""device notify"",""risk"":""safe"",""remote"":{""confirm"":""grant"",""since"":""1.5"",""access"":""always""},""args"":[{""name"":""text"",""kind"":""string"",""required"":true},{""name"":""seconds"",""kind"":""integer"",""required"":false}]}," &
            "{""name"":""device exec"",""risk"":""runs-code"",""remote"":{""confirm"":""grant"",""since"":""1.6"",""access"":""no-access""}}" &
            "]}"

        Dim carrier As New StubRemoteCarrier(
            Function(verb, argsJson)
                sentVerbs.Add(verb)
                Select Case verb
                    Case "commands"
                        Return RemoteControlCarrierReply.Sealed(RemoteControlAnswer.Done(manifestJson))
                    Case "status"
                        Return RemoteControlCarrierReply.Sealed(RemoteControlAnswer.Done("{""ready"":true}"))
                    Case "device status"
                        Return RemoteControlCarrierReply.Sealed(RemoteControlAnswer.Done("{""batteryPercent"":85,""charging"":true,""volumePercent"":40,""muted"":false}"))
                    Case "device volume-get"
                        Return RemoteControlCarrierReply.Sealed(RemoteControlAnswer.Done("{""volumePercent"":40,""muted"":false}"))
                    Case "broadcast list"
                        Return RemoteControlCarrierReply.Sealed(RemoteControlAnswer.Done("{""broadcasts"":[{""id"":""b-1"",""title"":""Photo stream""}]}"))
                    Case Else
                        Return RemoteControlCarrierReply.Sealed(RemoteControlAnswer.Done(Nothing))
                End Select
            End Function)

        Dim controller As New ExternalControlControllerHost With {
            .Devices = Function() New RemoteControlTargetDevice() {reachOffline, reachOnline, keyless},
            .CarrierOf = Function(d) carrier,
            .LoadLastTargetId = Function() Nothing,
            .SaveLastTargetId = Sub(id) savedTarget = id,
            .CurrentLanguage = Function() "en"}

        Dim ports As New ExternalControlPorts With {
            .Switch = New ExchangeRegistryCommandSwitch(ExchangeCommandProgram.Viewer, port),
            .Entries = Function() Array.Empty(Of ExternalControlEntry)(),
            .Verbs = Function() New RemoteControlVerbInfo() {
                New RemoteControlVerbInfo("status", RemoteControlRisk.Safe, RemoteControlConfirm.Grant, Array.Empty(Of String)())},
            .VerbSummary = AddressOf RemoteConsentPrompt.VerbWords,
            .ReadLog = Function(n) Array.Empty(Of String)(),
            .Pending = pending,
            .Controller = controller,
            .LoadLastView = Function() savedView,
            .SaveLastView = Sub(v) savedView = v,
            .OpenedFromSwitchOn = Function() False}

        Dim page = ExternalControlPage.Build(fx.Context(), ports)
        Assert.Equal({"my-devices-link", "ec-view", "t2", "c1", "c2", "not-allowed-there", "c3", "t1", "t3", "t4", "t5"},
                     page.Groups.Select(Function(g) g.Id).ToArray())

        Dim viewGroup = page.Groups.Single(Function(g) g.Id = "ec-view")
        Dim waitingGroup = page.Groups.Single(Function(g) g.Id = "t2")
        Dim c1Group = page.Groups.Single(Function(g) g.Id = "c1")
        Dim c2Group = page.Groups.Single(Function(g) g.Id = "c2")
        Dim disallowedGroup = page.Groups.Single(Function(g) g.Id = "not-allowed-there")
        Dim c3Group = page.Groups.Single(Function(g) g.Id = "c3")
        Dim deviceGroup = page.Groups.Single(Function(g) g.Id = "t1")
        Dim controllersGroup = page.Groups.Single(Function(g) g.Id = "t3")

        ' Initial view is ControlOthers; T2 has no view filter so it stands above both views.
        Assert.Null(waitingGroup.VisibleWhen)
        Assert.True(c1Group.VisibleWhen.Invoke())
        Assert.False(deviceGroup.VisibleWhen.Invoke())
        Assert.False(c3Group.InitiallyOpen)

        ' C1 puts reachable devices in the picker and unreachable ones at the bottom without pickability.
        Dim c1Rows = c1Group.DynamicRows.Invoke()
        Dim c1Picker = Assert.IsType(Of ChoiceSetting)(c1Rows.Single(Function(r) r.Id = "c1-picker"))
        Assert.Equal(ChoiceStyle.Radio, c1Picker.Style)
        Dim choices = c1Picker.Choices.Invoke()
        Assert.Single(choices)
        Assert.Equal("dev-reach", choices(0).Id)
        Assert.Equal("device.1", choices(0).AutomationId)
        Assert.Contains(c1Rows, Function(r) r.Id = "device.2")
        Dim keylessRow = Assert.IsType(Of InfoSetting)(c1Rows.Single(Function(r) r.Id = "device.3"))
        Assert.Contains("Fast Media Sorter & Organizer for Android", keylessRow.Value.Invoke())
        Assert.DoesNotContain("fms-android", keylessRow.Value.Invoke())
        Assert.False(controller.Pick("dev-off"))

        ' Load manifest and check intent groups, sliders, inline fields with More, inline row button, and disabled disallowed group.
        Await controller.LoadCommandsAsync(CancellationToken.None)
        Dim c2Rows = c2Group.DynamicRows.Invoke()
        Assert.IsType(Of SliderSetting)(c2Rows.Single(Function(r) r.Id = "do.device-volume-set"))
        Assert.Contains(c2Rows, Function(r) r.Id = "g-sound")
        Assert.Contains(c2Rows, Function(r) r.Id = "g-power")
        Assert.DoesNotContain(c2Rows, Function(r) r.Id = "do.device-power-cancel")
        Assert.Contains("commands", sentVerbs)
        Assert.Contains("device status", sentVerbs)

        ' Expand inline .. form (`device notify`) -> required field shown, optional behind `More`.
        Dim cmdCtx As New CommandContext(Array.Empty(Of String)(), Array.Empty(Of Object)(), New DummySession())
        Dim findRow = Assert.IsType(Of ActionSetting)(c2Rows.Single(Function(r) r.Id = "g-find"))
        Dim msgBtn = findRow.Commands.Single(Function(c) c.Id = "do.device-notify")
        Await msgBtn.Run.Invoke(cmdCtx)
        Dim expandedRows = c2Group.DynamicRows.Invoke()
        Assert.Contains(expandedRows, Function(r) r.Id = "arg.device-notify.text")
        Assert.DoesNotContain(expandedRows, Function(r) r.Id = "arg.device-notify.seconds")
        Dim formActions = Assert.IsType(Of ActionSetting)(expandedRows.Single(Function(r) r.Id = "arg-actions.device-notify"))
        Await formActions.Commands.Single(Function(c) c.Id = "more").Run.Invoke(cmdCtx)
        Assert.Contains(c2Group.DynamicRows.Invoke(), Function(r) r.Id = "arg.device-notify.seconds")
        Assert.Contains(formActions.Commands, Function(c) c.Id = "send")

        ' Fetch broadcast list -> inline row Stop button appears with do.broadcast-stop.1 and answer.broadcast-list.
        Dim bcastGrpRow = Assert.IsType(Of ActionSetting)(expandedRows.Single(Function(r) r.Id = "g-broadcasts"))
        Assert.Contains(bcastGrpRow.Commands, Function(c) c.Id = "do.broadcast-list")
        Await controller.SendWithArgsAsync(controller.OfferedManifest().Verbs.Single(Function(v) v.Name = "broadcast list"), Nothing, CancellationToken.None)
        Dim afterListRows = c2Group.DynamicRows.Invoke()
        Dim listRow = Assert.IsType(Of ActionSetting)(afterListRows.Single(Function(r) r.Id = "list-row.broadcast-list.1"))
        Assert.Contains(listRow.Commands, Function(c) c.Id = "do.broadcast-stop.1")
        Assert.Contains(afterListRows, Function(r) r.Id = "answer.broadcast-list")

        ' Disallowed verb sits in closed disabled group not-allowed-there with live counted caption and id do.device-exec.
        Assert.True(disallowedGroup.VisibleWhen.Invoke())
        Assert.False(disallowedGroup.InitiallyOpen)
        Assert.NotNull(disallowedGroup.DynamicCaption)
        Assert.Equal(ExternalControlWords.TextF(ExternalControlKeys.NotAllowedThere, 1), disallowedGroup.DynamicCaption.Invoke())
        Assert.Null(disallowedGroup.Summary)
        Dim stateRow = Assert.IsType(Of InfoSetting)(deviceGroup.DynamicRows.Invoke().Single())
        Assert.Equal(String.Empty, stateRow.Caption)
        Dim disallowedRows = disallowedGroup.DynamicRows.Invoke()
        Dim disList = Assert.IsType(Of ActionSetting)(disallowedRows.Single(Function(r) r.Id = "not-allowed-list"))
        Assert.Equal("do.device-exec", disList.Commands.Single().Id)
        Assert.False(disList.Commands.Single().CanRun.Invoke(cmdCtx))

        ' Switching views works, and turning the switch ON switches to ThisDevice and opens T3.
        Dim viewChoice = Assert.IsType(Of ChoiceSetting)(viewGroup.Rows.Single(Function(r) r.Id = "ec-view-choice"))
        viewChoice.Write.Invoke(ExternalControlKeys.ViewThis)
        Assert.True(deviceGroup.VisibleWhen.Invoke())
        Assert.False(c1Group.VisibleWhen.Invoke())
        viewChoice.Write.Invoke(ExternalControlKeys.ViewControl)
        Assert.True(c1Group.VisibleWhen.Invoke())

        Dim swRow = Assert.IsType(Of BoolSetting)(deviceGroup.Rows.Single(Function(r) r.Id = "switch"))
        swRow.Write.Invoke(True)
        Assert.True(deviceGroup.VisibleWhen.Invoke())
        Assert.Equal(CType(True, Boolean?), controllersGroup.OpenWhen.Invoke())
    End Function

    <Fact>
    Public Sub W23_W24_view_state_and_no_account_line()
        Dim fx As New ViewerFixture()
        Dim entries As ExternalControlEntry() = Array.Empty(Of ExternalControlEntry)()
        Dim guest As Boolean = True
        Dim needsSignIn As Boolean = False
        Dim ports As New ExternalControlPorts With {
            .Switch = New ExchangeRegistryCommandSwitch(ExchangeCommandProgram.Viewer, New InMemoryExchangeSettingsPort("0")),
            .Entries = Function() entries,
            .Controller = New ExternalControlControllerHost With {
                .Devices = Function() Array.Empty(Of RemoteControlTargetDevice)(),
                .LoadLastTargetId = Function() Nothing,
                .CurrentLanguage = Function() "en"}}

        Dim page = ExternalControlPage.Build(fx.Context(), ports)
        Dim viewGroup = page.Groups.Single(Function(g) g.Id = "ec-view")
        Dim state = DirectCast(viewGroup.Rows.Single(Function(r) r.Id = "view-state"), InfoSetting)
        Assert.Null(state.Command)
        Assert.True(state.VisibleWhen.Invoke())
        Assert.Equal(ExternalControlWords.Text(ExternalControlKeys.StateOff), state.Value.Invoke())
        Assert.Equal(Tone.Neutral, state.Tone.Invoke())

        Dim c1 = page.Groups.Single(Function(g) g.Id = "c1")
        Dim noAccount = DirectCast(Assert.Single(c1.DynamicRows.Invoke()), InfoSetting)
        Assert.Equal("c1-no-account", noAccount.Id)
        Assert.Equal("c1-open-exchange", noAccount.Command.Id)

        Dim refresh As Action = Sub() page.Refresh.Invoke(CancellationToken.None).GetAwaiter().GetResult()
        entries = New ExternalControlEntry() {
            New ExternalControlEntry("entry-1", "server-1",
                Function() Array.Empty(Of ExternalControlController)(), Function() RemoteControlSettings.Off,
                Function(edit) True, needsSignIn:=Function() needsSignIn, isGuest:=Function() guest)}
        refresh()
        Assert.Equal("c1-no-account", Assert.Single(c1.DynamicRows.Invoke()).Id)

        guest = False
        needsSignIn = True
        refresh()
        Assert.Equal("c1-no-account", Assert.Single(c1.DynamicRows.Invoke()).Id)

        needsSignIn = False
        refresh()
        Assert.Equal("c1-empty", Assert.Single(c1.DynamicRows.Invoke()).Id)

        Dim viewChoice = DirectCast(viewGroup.Rows.Single(Function(r) r.Id = "ec-view-choice"), ChoiceSetting)
        viewChoice.Write.Invoke(ExternalControlKeys.ViewThis)
        Assert.False(state.VisibleWhen.Invoke())
    End Sub

    <Fact>
    Public Sub W25_t4_groups_verbs_under_class_headings()
        Dim fx As New ViewerFixture()
        Dim ports As New ExternalControlPorts With {
            .Switch = New ExchangeRegistryCommandSwitch(ExchangeCommandProgram.Viewer, New InMemoryExchangeSettingsPort("0")),
            .Verbs = Function() New RemoteControlVerbInfo() {
                New RemoteControlVerbInfo("share add", RemoteControlRisk.WritesUserData, RemoteControlConfirm.Device, Array.Empty(Of String)()),
                New RemoteControlVerbInfo("status", RemoteControlRisk.Safe, RemoteControlConfirm.Grant, Array.Empty(Of String)())}}

        Dim rows = ExternalControlPage.Build(fx.Context(), ports).Groups.Single(Function(g) g.Id = "t4").DynamicRows.Invoke()
        Assert.Equal({"accepted-class.safe", "t4-verb.status", "accepted-class.writes-user-data", "t4-verb.share-add"},
                     rows.Select(Function(r) r.Id).ToArray())
        Assert.Equal(String.Empty, DirectCast(rows(1), InfoSetting).Value.Invoke())
        Assert.Equal(ExternalControlWords.Text(ExternalControlKeys.AsksHere), DirectCast(rows(3), InfoSetting).Value.Invoke())
        Assert.NotEqual(rows(2).Caption, rows(3).Caption)
    End Sub

    Private NotInheritable Class StubRemoteCarrier
        Implements IRemoteCommandCarrier

        Private ReadOnly _respond As Func(Of String, String, RemoteControlCarrierReply)

        Public Sub New(respond As Func(Of String, String, RemoteControlCarrierReply))
            _respond = respond
        End Sub

        Public Function AskAsync(target As RemoteControlTargetDevice, requestId As String, clear As Byte(), ttlSeconds As Integer,
                                 ct As CancellationToken) As Task(Of RemoteControlCarrierReply) Implements IRemoteCommandCarrier.AskAsync
            Using doc As JsonDocument = JsonDocument.Parse(Encoding.UTF8.GetString(clear))
                Dim verb As String = doc.RootElement.GetProperty("verb").GetString()
                Dim argsJson As String = doc.RootElement.GetProperty("args").GetRawText()
                Return Task.FromResult(_respond.Invoke(verb, argsJson))
            End Using
        End Function

    End Class

    <Fact>
    Public Sub Personal_mode_hides_t2_and_t3_while_keeping_t5_visible_and_strict_restores_them()
        Dim fx As New ViewerFixture()
        Dim modeStore As New ExchangeMemoryAccessModeStore(RemoteControlAccessMode.Personal)
        Dim pending As New ExternalControlPendingList()
        pending.Add("Phone asks Viewer", "show", "Safe", Sub(ok) Return)
        Dim ports As New ExternalControlPorts With {
            .Switch = New ExchangeRegistryCommandSwitch(ExchangeCommandProgram.Viewer, New InMemoryExchangeSettingsPort("1")),
            .AccessMode = modeStore,
            .Entries = Function() Array.Empty(Of ExternalControlEntry)(),
            .Verbs = Function() New RemoteControlVerbInfo() {
                New RemoteControlVerbInfo("status", RemoteControlRisk.Safe, RemoteControlConfirm.Grant, Array.Empty(Of String)())},
            .VerbSummary = AddressOf RemoteConsentPrompt.VerbWords,
            .ReadLog = Function(n) Array.Empty(Of String)(),
            .Pending = pending}

        Dim page = ExternalControlPage.Build(fx.Context(), ports)
        Dim t2 = page.Groups.Single(Function(g) g.Id = "t2")
        Dim t3 = page.Groups.Single(Function(g) g.Id = "t3")
        Dim t5 = page.Groups.Single(Function(g) g.Id = "t5")

        Assert.False(t2.VisibleWhen.Invoke())
        Assert.Empty(t2.DynamicRows.Invoke())
        Assert.False(t3.VisibleWhen.Invoke())
        Assert.Null(t5.VisibleWhen)

        modeStore.SetForTest(RemoteControlAccessMode.Strict)
        Assert.True(t2.VisibleWhen.Invoke())
        Assert.Single(t2.DynamicRows.Invoke())
        Assert.True(t3.VisibleWhen.Invoke())
        Assert.Null(t5.VisibleWhen)
    End Sub

    Private NotInheritable Class DummySession
        Implements IPageSession
        Public ReadOnly Property OwnerHandle As IntPtr Implements IPageSession.OwnerHandle
            Get
                Return IntPtr.Zero
            End Get
        End Property
        Public ReadOnly Property Cancel As CancellationToken Implements IPageSession.Cancel
            Get
                Return CancellationToken.None
            End Get
        End Property
        Public Sub Notify(text As String, Optional tone As Tone = Tone.Neutral) Implements IPageSession.Notify
        End Sub
        Public Function RefreshAsync() As Task Implements IPageSession.RefreshAsync
            Return Task.CompletedTask
        End Function
        Public Function ShowAsync(dialog As DialogSpec) As Task(Of DialogOutcome) Implements IPageSession.ShowAsync
            Return Task.FromResult(New DialogOutcome("cancel", AnswerRole.Cancel, False, Nothing, Nothing))
        End Function
        Public Function RunAsync(progress As ProgressDialog) As Task(Of DialogOutcome) Implements IPageSession.RunAsync
            Return Task.FromResult(New DialogOutcome("cancel", AnswerRole.Cancel, False, Nothing, Nothing))
        End Function
        Public Sub Navigate(pageId As String, Optional rowId As String = Nothing) Implements IPageSession.Navigate
        End Sub
        Public Sub OpenWindow(windowId As String, Optional pageId As String = Nothing) Implements IPageSession.OpenWindow
        End Sub
        Public Sub CloseWindow(Optional result As Object = Nothing) Implements IPageSession.CloseWindow
        End Sub
        Public Function RunInStatusAsync(caption As String, work As Func(Of IProgressSink, CancellationToken, Task)) As Task Implements IPageSession.RunInStatusAsync
            Return Task.CompletedTask
        End Function
        Public Sub SetTitleDetail(detail As String) Implements IPageSession.SetTitleDetail
        End Sub

        Public Sub SetStatus(text As String, Optional tone As Tone = Tone.Neutral) Implements IPageSession.SetStatus
        End Sub
    End Class

End Class
