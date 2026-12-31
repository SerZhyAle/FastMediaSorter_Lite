Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows
Imports System.Windows.Automation
Imports System.Windows.Controls
Imports System.Windows.Media
Imports System.Windows.Media.Imaging
Imports FastMediaSorterCompanion
Imports Sza.UiKit.Dialogs
Imports Sza.UiKit.Model
Imports Sza.UiKit.Rows
Imports Ui.Tests.Rows
Imports Xunit

''' <summary>Model checks for Share Manager My devices page, single-act link-screen dialog,
''' access-mode switch, and ExternalControlPage personal/strict visibility (FMSWIN-1319).</summary>
<Collection("UiSerial")>
<Trait("Kind", "UiModel")>
Public Class MyDevicesAndExternalControlTests

    <Fact>
    Public Sub MyDevicesPage_is_registered_under_overview_and_external_control_links_to_it()
        Using SceneLanguage.Apply("en")
            Dim ctx As ManagerPageContext = ManagerFixture.Context("default", "sharing-exchange")
            Assert.True(ManagerUiCatalog.HasShareMainPage(ctx, ExternalControlElementIds.MyDevices))
            Dim tree As NavTree = ManagerUiCatalog.ShareMainTree(ctx)
            Assert.Equal("overview", tree.Sections(0).Entries(0).Id)
            Assert.Equal(ExternalControlElementIds.MyDevices, tree.Sections(0).Entries(1).Id)
            Assert.Equal(ExternalControlWords.Text(ExternalControlKeys.MyDevices), tree.Sections(0).Entries(1).Caption)

            Dim myPage As SettingsPage = DirectCast(MyDevicesPage.Node(ctx).Content.Invoke(), SettingsPage)
            Assert.Equal({ExternalControlElementIds.MyDevices, ExternalControlElementIds.MyDevicesUnlinked, ExternalControlElementIds.MyDevicesDuplicates},
                         myPage.Groups.Select(Function(g) g.Id).ToArray())

            Dim ecPage As SettingsPage = DirectCast(ExternalControlPage.Node(ctx).Content.Invoke(), SettingsPage)
            Assert.Equal("my-devices-link", ecPage.Groups(0).Id)
            Assert.DoesNotContain(ecPage.Groups, Function(g) g.Id = ExternalControlElementIds.MyDevices)
            Assert.DoesNotContain(ecPage.Groups, Function(g) g.Id = ExternalControlElementIds.MyDevicesUnlinked)
            Assert.DoesNotContain(ecPage.Groups, Function(g) g.Id = ExternalControlElementIds.MyDevicesDuplicates)
            Dim linkRow As ActionSetting = Assert.IsType(Of ActionSetting)(ecPage.Groups(0).DynamicRows.Invoke().Single())
            Assert.Equal(ExternalControlElementIds.MyDevices, linkRow.Commands(0).Id)
            Dim openedMyDevices As Boolean = False
            Dim openedEc As Boolean = False
            ctx.OpenMyDevicesAction = Sub() openedMyDevices = True
            ctx.OpenExternalControlAction = Sub(v) openedEc = True
            ctx.OpenMyDevices()
            Assert.True(openedMyDevices)
            Assert.False(openedEc)

            Dim myGrp As SettingGroup = MyDevicesSection.DevicesGroup(ctx)
            Assert.True(myGrp.InitiallyOpen)

            Assert.Equal(
                {ExternalControlElementIds.MyDevicesAdd, ExternalControlElementIds.OfferedScreen, ExternalControlElementIds.MyDevicesLog},
                myGrp.Commands.Select(Function(c) c.Id).ToArray())

            Dim rows As SettingBase() = myGrp.DynamicRows.Invoke()
            Dim firstRow As ActionSetting = DirectCast(rows.Single(Function(r) r.Id = ExternalControlElementIds.MyDevice(1)), ActionSetting)
            Assert.Equal(
                {ExternalControlElementIds.MyDeviceOpenFiles(1), ExternalControlElementIds.MyDeviceControl(1), ExternalControlElementIds.MyDeviceRemove(1)},
                firstRow.Commands.Select(Function(c) c.Id).ToArray())
            Dim unlinkedGrp As SettingGroup = MyDevicesSection.NotLinkedGroup(ctx)
            Assert.False(unlinkedGrp.InitiallyOpen)
            Assert.True(unlinkedGrp.HideWhenEmpty)
            Assert.Contains(unlinkedGrp.DynamicRows.Invoke(), Function(r) r.Id = ExternalControlElementIds.MyDevicesUpdateDevice)

            Dim modeGrp As SettingGroup = MyDevicesSection.AccessModeGroup(ctx)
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
    Public Sub MyDevicesSection_omits_open_files_when_peer_offers_no_storage_and_shows_empty_upgrade_and_server_notices()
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

            Dim myGrp As SettingGroup = MyDevicesSection.DevicesGroup(ctx)
            Dim rows As SettingBase() = myGrp.DynamicRows.Invoke()
            Dim row As ActionSetting = DirectCast(rows.Single(Function(r) r.Id = ExternalControlElementIds.MyDevice(1)), ActionSetting)
            Assert.Equal(
                {ExternalControlElementIds.MyDeviceControl(1), ExternalControlElementIds.MyDeviceRemove(1)},
                row.Commands.Select(Function(c) c.Id).ToArray())

            ' Empty + upgrade offer + server update notice.
            ctx.ReadMyDevicesSnapshot = Function() New ManagerMyDevicesSnapshot(
                True, False, RemoteControlAccessMode.Strict, False, True, True,
                Array.Empty(Of ManagerMyDeviceItem)(), Array.Empty(Of ManagerMyDeviceItem)(), "dev-self")
            Dim emptyRows As SettingBase() = myGrp.DynamicRows.Invoke()
            Assert.Empty(MyDevicesSection.NotLinkedGroup(ctx).DynamicRows.Invoke())
            Assert.Contains(emptyRows, Function(r) r.Id = ExternalControlElementIds.MyDevicesUpgradeOffer)
            Assert.Contains(emptyRows, Function(r) r.Id = ExternalControlElementIds.MyDevicesServerUpdate)
            Assert.Contains(emptyRows, Function(r) r.Id = ExternalControlElementIds.MyDevicesEmpty)
        End Using
    End Sub

    <Fact>
    Public Sub MyDevicesSection_hides_update_hint_for_long_unseen_and_missing_last_seen_while_keeping_remove()
        Using SceneLanguage.Apply("en")
            Dim ctx As ManagerPageContext = ManagerFixture.Context("default", "sharing-exchange")
            Dim oldOffline As New ManagerMyDeviceItem("dev-stale", "Old Laptop", ExchangeWire.ProductWindows,
                                                      ExchangeWire.PresenceOffline,
                                                      DateTimeOffset.UtcNow.AddDays(-45).ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ", System.Globalization.CultureInfo.InvariantCulture),
                                                      ExchangeKitMyDeviceStatus.UpdateNeeded, 0UI,
                                                      False, String.Empty, True, False)
            Dim missingLastSeen As New ManagerMyDeviceItem("dev-none", "Unknown Phone", "fms-android",
                                                           ExchangeWire.PresenceOffline, String.Empty,
                                                           ExchangeKitMyDeviceStatus.UpdateNeeded, 0UI,
                                                           False, String.Empty, False, False)
            Dim recentOffline As New ManagerMyDeviceItem("dev-recent", "Active Tablet", "fms-android",
                                                         ExchangeWire.PresenceOffline,
                                                         DateTimeOffset.UtcNow.AddDays(-2).ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ", System.Globalization.CultureInfo.InvariantCulture),
                                                         ExchangeKitMyDeviceStatus.UpdateNeeded, 0UI,
                                                         False, String.Empty, False, False)
            ctx.ReadMyDevicesSnapshot = Function() New ManagerMyDevicesSnapshot(
                True, True, RemoteControlAccessMode.Personal, True, False, False,
                Array.Empty(Of ManagerMyDeviceItem)(), {oldOffline, missingLastSeen, recentOffline}, "dev-self")

            Dim rows As SettingBase() = MyDevicesSection.NotLinkedGroup(ctx).DynamicRows.Invoke()
            Assert.Single(rows, Function(r) r.Id = ExternalControlElementIds.MyDevicesUpdateDevice)
            Dim hint As InfoSetting = Assert.IsType(Of InfoSetting)(rows.Single(Function(r) r.Id = ExternalControlElementIds.MyDevicesUpdateDevice))
            Assert.Contains("Active Tablet", hint.Caption)
            Assert.Equal(3, rows.OfType(Of ActionSetting)().Count(Function(r) r.Commands.Any(Function(c) c.Caption = ExternalControlWords.Text(ExternalControlKeys.MyDevicesRemove))))
        End Using
    End Sub

    <Fact>
    Public Async Function ManagerLinkDeviceDialog_shows_two_choices_numbered_steps_short_verbs_and_wide_code_field() As Task
        Using SceneLanguage.Apply("en")
            Dim emptyCtx As New CommandContext(Array.Empty(Of String)(), Array.Empty(Of Object)(), Nothing)
            Dim dlg As EditorDialog = ManagerLinkDeviceDialog.CreateDialog(Nothing, hasCamera:=True)
            Assert.Equal(ExternalControlElementIds.LinkScreen, dlg.Id)
            Assert.Equal(DialogWidth.Wide, dlg.Width)
            Assert.Empty(dlg.Commands)
            Assert.DoesNotContain(dlg.Groups.SelectMany(Function(g) If(g.Rows, Array.Empty(Of SettingBase)())), Function(r) r.Id = ExternalControlElementIds.AccessMode)

            Dim choiceGrp = dlg.Groups.Single(Function(g) g.Id = "link-choice")
            Dim optInGrp = dlg.Groups.Single(Function(g) g.Id = "link-opt-in")
            Dim joinOpenGrp = dlg.Groups.Single(Function(g) g.Id = "link-join-open")
            Dim joinExGrp = dlg.Groups.Single(Function(g) g.Id = "link-join-exchange")
            Dim navGrp = dlg.Groups.Single(Function(g) g.Id = "link-nav")

            ' Old multi-step add-device pages are gone: AddMine jumps straight to QR.
            Assert.DoesNotContain(dlg.Groups, Function(g) g.Id = "link-add-open")
            Assert.DoesNotContain(dlg.Groups, Function(g) g.Id = "link-add-exchange")

            ' Opens with two choices and nothing to type: Join comes first and primary on an unlinked PC (FMSWIN-1595).
            Assert.True(choiceGrp.VisibleWhen.Invoke())
            Assert.False(optInGrp.VisibleWhen.Invoke())
            Assert.False(joinExGrp.VisibleWhen.Invoke())
            Assert.False(navGrp.VisibleWhen.Invoke())
            AssertOnlyClose(dlg)
            Assert.Equal("link-join-mine-row", choiceGrp.Rows(0).Id)
            Assert.Equal("link-add-mine-row", choiceGrp.Rows(1).Id)
            Dim joinChoiceCmd = choiceGrp.Rows.OfType(Of ActionSetting)().SelectMany(Function(r) r.Commands).Single(Function(c) c.Id = ExternalControlElementIds.LinkJoinMine)
            Dim addChoiceCmd = choiceGrp.Rows.OfType(Of ActionSetting)().SelectMany(Function(r) r.Commands).Single(Function(c) c.Id = ExternalControlElementIds.LinkAddMine)
            Assert.Equal(CommandRank.Primary, joinChoiceCmd.Rank)
            Assert.NotEqual(CommandRank.Primary, addChoiceCmd.Rank)

            ' Join-mine branch: step 1 -> step 2 (short verbs + wide named link-code-field).
            Await joinChoiceCmd.Run.Invoke(emptyCtx)
            Assert.True(joinOpenGrp.VisibleWhen.Invoke())
            Dim joinStep1Text As String = DirectCast(joinOpenGrp.Rows.Single(), InfoSetting).Value.Invoke()
            Assert.Equal(LinkScreenState.NumberedStepText(1, ExternalControlWords.Text(ExternalControlKeys.LinkStepJoinOpen)), joinStep1Text)
            Assert.DoesNotContain("choose to add another", joinStep1Text, StringComparison.OrdinalIgnoreCase)
            AssertOnlyClose(dlg)
            Dim nextJoin = DirectCast(navGrp.DynamicRows.Invoke().Single(), ActionSetting).Commands.Single(Function(c) c.Id = ExternalControlElementIds.LinkStepNext)
            Await nextJoin.Run.Invoke(emptyCtx)
            Assert.True(joinExGrp.VisibleWhen.Invoke())
            Dim joinQrRow = Assert.IsType(Of ActionSetting)(joinExGrp.Rows.Single(Function(r) r.Id = ExternalControlElementIds.LinkStepJoinQr))
            Dim joinFileRow = Assert.IsType(Of ActionSetting)(joinExGrp.Rows.Single(Function(r) r.Id = ExternalControlElementIds.LinkStepJoinFile))
            Assert.StartsWith("2. Either this way. ", joinQrRow.Caption)
            Assert.StartsWith("Or this way. ", joinFileRow.Caption)
            Assert.Equal(ExternalControlElementIds.LinkQrScan, joinQrRow.Commands.Single().Id)
            Assert.Equal(ExternalControlElementIds.LinkFileOpen, joinFileRow.Commands.Single().Id)
            Dim codeField = Assert.IsType(Of TextSetting)(joinExGrp.Rows.Single(Function(r) r.Id = ExternalControlElementIds.LinkCodeField))
            Assert.Equal(ExternalControlWords.Text(ExternalControlKeys.LinkCodeField), codeField.Caption)
            Assert.NotEqual(ExternalControlWords.Text(ExternalControlKeys.LinkFileOpen), codeField.Caption)
            Assert.True(codeField.Lines >= 2)
            Assert.False(codeField.VisibleWhen.Invoke())
            Dim pasteRow = Assert.IsType(Of ActionSetting)(joinExGrp.Rows.Single(Function(r) r.Id = LinkScreenDialogs.PasteCodeRowId))
            Await pasteRow.Commands.Single(Function(c) c.Id = LinkScreenDialogs.PasteCodeCommandId).Run.Invoke(emptyCtx)
            Assert.True(codeField.VisibleWhen.Invoke())
            Assert.False(pasteRow.VisibleWhen.Invoke())

            Assert.Equal(AnswerRole.Cancel, dlg.Answers(0).Role)
            Assert.Equal(ExternalControlElementIds.LinkConfirm, dlg.Answers(1).Id)
            Assert.True(dlg.Answers(1).IsDefault)
            Dim backFromJoin2 = DirectCast(navGrp.DynamicRows.Invoke().Single(), ActionSetting).Commands.Single(Function(c) c.Id = ExternalControlElementIds.LinkStepBack)
            Await backFromJoin2.Run.Invoke(emptyCtx)
            AssertOnlyClose(dlg)

            ' SAS state opens on step 3 with prompt + code + opt-in note visible.
            Dim sasEditor As EditorDialog = ManagerLinkDeviceDialog.CreateDialog(
                Nothing, activeSas:=New ManagerLinkSasState("Pixel 8", "654321"))
            Assert.Equal(ExternalControlElementIds.LinkConfirm, sasEditor.Answers.Single(Function(a) a.IsDefault).Id)
            Dim sasGrp = sasEditor.Groups.Single(Function(g) g.Id = "link-sas")
            Assert.True(sasGrp.VisibleWhen.Invoke())
            Assert.True(sasEditor.Groups.Single(Function(g) g.Id = "link-opt-in").VisibleWhen.Invoke())
            Assert.StartsWith("3. ", DirectCast(sasGrp.Rows.Single(Function(r) r.Id = ExternalControlElementIds.LinkSasPrompt), InfoSetting).Value.Invoke())
            Assert.Contains(sasGrp.Rows, Function(r) r.Id = ExternalControlElementIds.LinkSasCode)

            Dim qrDlg As HandOverDialog = ManagerLinkDeviceDialog.CreateQrHandOverDialog(
                "FMSLINK1:sample", DateTime.UtcNow.AddMinutes(10), Nothing, IntPtr.Zero, Nothing)
            Assert.Equal(ExternalControlElementIds.LinkQr, qrDlg.Id)
            Assert.Equal(LinkScreenDialogs.AddOtherDeviceInstruction(), qrDlg.Subject)
            Assert.Equal("exchange-mark", qrDlg.HeaderMark)
            Assert.Equal(LinkScreenDialogs.CarryText(), qrDlg.Description)
            Assert.Equal(ExternalControlWords.Text(ExternalControlKeys.LinkFileSave), qrDlg.SaveCaption)
            Assert.True(qrDlg.ShowQr)
            Assert.True(qrDlg.IsSecret)

            Dim sasDlg As QuestionDialog = ManagerLinkDeviceDialog.CreateSasPromptQuestion("Pixel 8", "654321")
            Assert.Equal(ExternalControlElementIds.LinkSasPrompt, sasDlg.Id)
            Assert.Equal(AnswerRole.Cancel, sasDlg.Answers(0).Role)
            Assert.True(sasDlg.Answers(0).IsDefault)
            Assert.Equal(ExternalControlElementIds.LinkConfirm, sasDlg.Answers(1).Id)
        End Using
    End Function

    ''' <summary>FMSWIN-1489: a step that links nothing can only be closed.</summary>
    Private Shared Sub AssertOnlyClose(dlg As EditorDialog)
        Dim only As DialogAnswer = Assert.Single(dlg.Answers)
        Assert.Equal(AnswerRole.Cancel, only.Role)
        Assert.Equal(ExternalControlWords.Text(ExternalControlKeys.Close), only.Caption)
    End Sub

    <Fact>
    Public Sub Link_step_change_raises_the_draft_event_that_makes_the_open_dialog_read_its_answers_again()
        Dim draft As New DraftValues()
        Dim raised As Integer = 0
        AddHandler draft.Changed, Sub() raised += 1
        Dim dlg As New EditorDialog("x", "x", Array.Empty(Of SettingGroup)(), Nothing)
        Dim state As LinkScreenState = LinkScreenState.Initial(String.Empty, False).SelectChoice(LinkScreenChoice.JoinMine)
        LinkScreenDialogs.ShowStep(dlg, draft, state)
        Assert.Single(dlg.Answers)
        LinkScreenDialogs.ShowStep(dlg, draft, state.NextStep())
        Assert.Equal(2, dlg.Answers.Length)
        Assert.Equal(2, raised)
    End Sub

    <Fact>
    Public Async Function Link_done_names_this_computer_its_other_devices_and_offers_open_files_only_when_it_can() As Task
        Using SceneLanguage.Apply("en")
            Dim shareProgram As ManagerMyDeviceItem = LinkedItem("d1", "Home PC (FMS Share)", ExchangeWire.PresenceOnline, offersStorage:=True)
            Dim viewerProgram As ManagerMyDeviceItem = LinkedItem("d2", "Home PC (FMS Viewer)", ExchangeWire.PresenceOffline, offersStorage:=False)
            Dim ownViewer As ManagerMyDeviceItem = LinkedItem("d3", "Zed PC (FMS Viewer)", ExchangeWire.PresenceOnline, offersStorage:=True)
            Dim phone As ManagerMyDeviceItem = LinkedItem("d4", "Pixel 8", ExchangeWire.PresenceOffline, offersStorage:=False)
            Dim computers = OthersOf(shareProgram, viewerProgram, ownViewer, phone)
            Assert.Equal({"Home PC", "Pixel 8"}, computers.Select(Function(c) c.Name).ToArray())
            Assert.Same(shareProgram, computers(0).StorageMember)
            Assert.Equal(ExternalControlWords.Text(ExternalControlKeys.Online), computers(0).Presence)

            Dim done As ReportDialog = LinkScreenDialogs.Done("Zed PC (FMS Share)", computers)
            Assert.Equal(LinkScreenDialogs.DoneId, done.Id)
            Assert.Contains("Zed PC", done.Summary)
            Assert.DoesNotContain("FMS Share", done.Summary)
            Assert.Equal(2, done.Sections.Single().Lines.Length)
            Assert.Equal(LinkScreenDialogs.OpenFilesAnswer, done.Answers.Single(Function(a) a.IsDefault).Id)
            Assert.Equal(ExternalControlWords.Text(ExternalControlKeys.MyDevicesOpenFiles), done.Answers.Single(Function(a) a.IsDefault).Caption)

            ' Nobody offers folders, and a list that has not come yet: Close only, and the window says why.
            Dim noStorage As ReportDialog = LinkScreenDialogs.Done("Zed PC", OthersOf(phone))
            Assert.Equal(AnswerRole.Cancel, Assert.Single(noStorage.Answers).Role)
            Assert.Contains("nothing to open yet", noStorage.Summary)
            Dim empty As ReportDialog = LinkScreenDialogs.Done("Zed PC", OthersOf())
            Assert.Equal(AnswerRole.Cancel, Assert.Single(empty.Answers).Role)
            Assert.Empty(empty.Sections)
            Assert.Contains(ExternalControlWords.Text(ExternalControlKeys.MyDevices), empty.Summary)

            ' One computer with folders is taken without a question; two are asked about; giving up opens nothing.
            Dim asked As Integer = 0
            Dim giveUp As Func(Of DialogSpec, Task(Of DialogOutcome)) =
                Function(spec)
                    asked += 1
                    Return Task.FromResult(Of DialogOutcome)(Nothing)
                End Function
            Assert.Same(computers(0), Await LinkScreenDialogs.ChooseComputerAsync(computers, giveUp))
            Assert.Equal(0, asked)
            Dim second As ManagerMyDeviceItem = LinkedItem("d5", "Attic PC", ExchangeWire.PresenceOnline, offersStorage:=True)
            Assert.Null(Await LinkScreenDialogs.ChooseComputerAsync(OthersOf(shareProgram, second), giveUp))
            Assert.Equal(1, asked)
        End Using
    End Function

    <Fact>
    Public Sub Link_file_report_names_the_file_the_other_device_and_the_time_it_works_until()
        Using SceneLanguage.Apply("en")
            Dim expires As New DateTime(2026, 12, 29, 10, 30, 0, DateTimeKind.Utc)
            Dim timed As HandOffReport = LinkScreenDialogs.SavedReport("C:\Links\device-link.fmslink", expires)
            Assert.Equal(Tone.Ok, timed.Tone)
            Assert.Contains("device-link.fmslink", timed.Text)
            Assert.Contains("other device", timed.Text)
            Assert.Contains(expires.ToLocalTime().ToString("t", System.Globalization.CultureInfo.CurrentCulture), timed.Text)
            Assert.DoesNotContain("before", LinkScreenDialogs.SavedReport("C:\Links\device-link.fmslink", Nothing).Text)
        End Using
    End Sub

    Private Shared Function LinkedItem(id As String, name As String, presence As String, offersStorage As Boolean) As ManagerMyDeviceItem
        Return New ManagerMyDeviceItem(id, name, ExchangeWire.ProductWindows, presence, String.Empty,
                                       ExchangeKitMyDeviceStatus.LinkedMember, 1UI,
                                       hasOfferedStorage:=offersStorage, primaryResourceId:=String.Empty,
                                       offersCommand:=True, declaresCircle:=True)
    End Function

    Private Shared Function OthersOf(ParamArray items As ManagerMyDeviceItem()) As IReadOnlyList(Of LinkedComputer(Of ManagerMyDeviceItem))
        Dim list As MyDevicesList(Of ManagerMyDeviceItem) = MyDevicesListModel.Build(Of ManagerMyDeviceItem)(
            items, Function(i) i.DeviceId, Function(i) i.DeviceName, Function(i) i.Product, Function(i) True, "Zed PC (FMS Share)")
        Return LinkScreenDialogs.OtherComputers(list,
            Function(m As ManagerMyDeviceItem) m.DisplayLabel(), Function(m As ManagerMyDeviceItem) m.PresenceText(),
            Function(m As ManagerMyDeviceItem) m.IsOnline, Function(m As ManagerMyDeviceItem) m.HasOfferedStorage)
    End Function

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

    <Fact>
    Public Async Function MyDevicesSection_shows_fallen_out_banner_with_primary_relink_action_and_clears_when_repaired() As Task
        Using SceneLanguage.Apply("en")
            Dim ctx As ManagerPageContext = ManagerFixture.Context("default", "sharing-exchange")
            Dim linkOpened As Boolean = False
            ctx.OpenLinkScreenAction = Function(s)
                                           linkOpened = True
                                           Return Task.CompletedTask
                                       End Function
            ctx.ReadMyDevicesSnapshot = Function() New ManagerMyDevicesSnapshot(
                True, True, RemoteControlAccessMode.Personal, True, False, False,
                Array.Empty(Of ManagerMyDeviceItem)(), Array.Empty(Of ManagerMyDeviceItem)(), "dev-self", isFallenOut:=True)

            Dim myGrp As SettingGroup = MyDevicesSection.DevicesGroup(ctx)
            Dim rows As SettingBase() = myGrp.DynamicRows.Invoke()
            Assert.DoesNotContain(rows, Function(r) r.Id = ExternalControlElementIds.MyDevicesEmpty)
            Dim banner As InfoSetting = Assert.IsType(Of InfoSetting)(rows.Single(Function(r) r.Id = ExternalControlElementIds.MyDevicesRelinkNote))
            Assert.Equal(Tone.Warning, banner.Tone.Invoke())
            Assert.Equal(ExternalControlWords.Text(ExternalControlKeys.MyDevicesRelinkNote), banner.Value.Invoke())
            Assert.NotNull(banner.Command)
            Assert.Equal(ExternalControlElementIds.MyDevicesRelink, banner.Command.Id)
            Assert.Equal(CommandRank.Primary, banner.Command.Rank)
            Assert.Equal(ExternalControlWords.Text(ExternalControlKeys.MyDevicesRelink), banner.Command.Caption)

            Await banner.Command.Run.Invoke(New CommandContext(Array.Empty(Of String)(), Array.Empty(Of Object)(), Nothing))
            Assert.True(linkOpened)

            ' Banner clears automatically once linked or auto-repaired.
            ctx.ReadMyDevicesSnapshot = Function() New ManagerMyDevicesSnapshot(
                True, True, RemoteControlAccessMode.Personal, True, False, False,
                Array.Empty(Of ManagerMyDeviceItem)(), Array.Empty(Of ManagerMyDeviceItem)(), "dev-self", isFallenOut:=False)
            Dim clearedRows As SettingBase() = myGrp.DynamicRows.Invoke()
            Assert.DoesNotContain(clearedRows, Function(r) r.Id = ExternalControlElementIds.MyDevicesRelinkNote)
            Assert.True(myGrp.Commands.Single(Function(c) c.Id = ExternalControlElementIds.MyDevicesAdd).Visible.Invoke())

            ' Co-fallen peers (linked.Count > 0 + behind): relink banner stays visible and my-devices-add is hidden.
            Dim coFallenPeer As New ManagerMyDeviceItem("dev-old-peer", "Laptop", ExchangeWire.ProductWindows,
                                                        ExchangeWire.PresenceOnline, String.Empty,
                                                        ExchangeKitMyDeviceStatus.LinkedMember, 1UI,
                                                        False, String.Empty, True, True)
            ctx.ReadMyDevicesSnapshot = Function() New ManagerMyDevicesSnapshot(
                True, True, RemoteControlAccessMode.Personal, True, False, False,
                {coFallenPeer}, Array.Empty(Of ManagerMyDeviceItem)(), "dev-self", isFallenOut:=True, showRelinkNote:=True)
            Dim coFallenRows As SettingBase() = myGrp.DynamicRows.Invoke()
            Assert.Contains(coFallenRows, Function(r) r.Id = ExternalControlElementIds.MyDevicesRelinkNote)
            Assert.False(myGrp.Commands.Single(Function(c) c.Id = ExternalControlElementIds.MyDevicesAdd).Visible.Invoke())

            ' OverviewPage mirrors the behind notice and hides my-devices-add even with linked peers.
            Dim overviewGroup As SettingGroup = OverviewPage.Build(ctx).Groups.Single(Function(g) g.Id = ExternalControlElementIds.MyDevices)
            Assert.False(overviewGroup.Commands.Single(Function(c) c.Id = ExternalControlElementIds.MyDevicesAdd).Visible.Invoke())
            Assert.Contains(overviewGroup.DynamicRows.Invoke(), Function(r) r.Id = ExternalControlElementIds.MyDevicesRelinkNote)

            ' FirstStepsGroup hides step-exchange-account-act (my-devices-add) while behind and restores it when current.
            Dim stepsBehind As SettingGroup = FirstStepsGroup.Build(ctx)
            Dim exchangeStepBehind As StepSetting = DirectCast(stepsBehind.Rows.Single(Function(r) r.Id = "step.exchange-account"), StepSetting)
            Assert.False(exchangeStepBehind.Command.Visible.Invoke())
            ctx.ReadMyDevicesSnapshot = Function() New ManagerMyDevicesSnapshot(
                True, True, RemoteControlAccessMode.Personal, True, False, False,
                Array.Empty(Of ManagerMyDeviceItem)(), Array.Empty(Of ManagerMyDeviceItem)(), "dev-self", isFallenOut:=False)
            Dim stepsCurrent As SettingGroup = FirstStepsGroup.Build(ctx)
            Dim exchangeStepCurrent As StepSetting = DirectCast(stepsCurrent.Rows.Single(Function(r) r.Id = "step.exchange-account"), StepSetting)
            Assert.True(exchangeStepCurrent.Command.Visible.Invoke())
        End Using
    End Function

    <Fact>
    Public Async Function ManagerLinkDeviceDialog_join_only_opens_at_join_step_and_omits_add_qr_and_file_controls() As Task
        Using SceneLanguage.Apply("en")
            Dim emptyCtx As New CommandContext(Array.Empty(Of String)(), Array.Empty(Of Object)(), Nothing)
            Dim dlg As EditorDialog = ManagerLinkDeviceDialog.CreateDialog(Nothing, joinOnly:=True)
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
            AssertOnlyClose(dlg)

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
    Public Async Function MyDevicesSection_shows_account_mismatch_banner_with_primary_switch_action_and_hides_when_cleared() As Task
        Using SceneLanguage.Apply("en")
            Dim ctx As ManagerPageContext = ManagerFixture.Context("default", "sharing-exchange")
            Dim switched As Boolean = False
            ctx.SwitchToViewerAccountAction = Function(s)
                                                  switched = True
                                                  Return Task.CompletedTask
                                              End Function
            ctx.ReadMyDevicesSnapshot = Function() New ManagerMyDevicesSnapshot(
                True, True, RemoteControlAccessMode.Personal, True, False, False,
                Array.Empty(Of ManagerMyDeviceItem)(), Array.Empty(Of ManagerMyDeviceItem)(), "dev-self", viewerAccountMismatch:=True)

            Dim myGrp As SettingGroup = MyDevicesSection.DevicesGroup(ctx)
            Dim rows As SettingBase() = myGrp.DynamicRows.Invoke()
            Dim banner As InfoSetting = Assert.IsType(Of InfoSetting)(rows.Single(Function(r) r.Id = ExternalControlElementIds.MyDevicesAccountMismatchNote))
            Assert.Equal(Tone.Warning, banner.Tone.Invoke())
            Assert.Equal(ExternalControlWords.Text(ExternalControlKeys.MyDevicesAccountMismatchNote), banner.Value.Invoke())
            Assert.NotNull(banner.Command)
            Assert.Equal(ExternalControlElementIds.MyDevicesUseHereToo, banner.Command.Id)
            Assert.Equal(CommandRank.Primary, banner.Command.Rank)
            Assert.Equal(ExternalControlWords.Text(ExternalControlKeys.MyDevicesUseHereToo), banner.Command.Caption)

            Await banner.Command.Run.Invoke(New CommandContext(Array.Empty(Of String)(), Array.Empty(Of Object)(), Nothing))
            Assert.True(switched)

            ctx.ReadMyDevicesSnapshot = Function() New ManagerMyDevicesSnapshot(
                True, True, RemoteControlAccessMode.Personal, True, False, False,
                Array.Empty(Of ManagerMyDeviceItem)(), Array.Empty(Of ManagerMyDeviceItem)(), "dev-self", viewerAccountMismatch:=False)
            Dim clearedRows As SettingBase() = myGrp.DynamicRows.Invoke()
            Assert.DoesNotContain(clearedRows, Function(r) r.Id = ExternalControlElementIds.MyDevicesAccountMismatchNote)
        End Using
    End Function

    <Fact>
    Public Sub MyDevicesSection_remove_click_asks_first_cancels_without_revoke_and_notifies_after_confirm()
        Using SceneLanguage.Apply("en")
            Sta.Run(
                Sub()
                    Dim ctx As ManagerPageContext = ManagerFixture.Context("default", "sharing-exchange")
                    Dim removed As New List(Of String)()
                    ctx.RemoveCircleMemberAction = Function(id, s)
                                                       removed.Add(id)
                                                       Return Task.CompletedTask
                                                   End Function
                    Dim linkedPeer As New ManagerMyDeviceItem(
                        "dev-staging", "STAGING (FMS Viewer)", ExchangeWire.ProductWindows,
                        ExchangeWire.PresenceOffline, "2026-12-29T01:46:00Z",
                        ExchangeKitMyDeviceStatus.LinkedMember, 2UI, False, "", True, True)
                    Dim unlinkedPeer As New ManagerMyDeviceItem(
                        "dev-old", "Old Phone", "fms-android",
                        ExchangeWire.PresenceOnline, "",
                        ExchangeKitMyDeviceStatus.UnlinkedAccountDevice, 0UI, False, "", False, False)
                    ctx.ReadMyDevicesSnapshot = Function() New ManagerMyDevicesSnapshot(
                        True, True, RemoteControlAccessMode.Personal, True, False, False,
                        {linkedPeer}, {unlinkedPeer}, "dev-self")

                    Dim linkedSetting As ActionSetting = Assert.IsType(Of ActionSetting)(MyDevicesSection.DevicesGroup(ctx).DynamicRows.Invoke().Single(Function(r) r.Id = ExternalControlElementIds.MyDevice(1)))
                    Dim unlinkedSetting As ActionSetting = Assert.IsType(Of ActionSetting)(MyDevicesSection.NotLinkedGroup(ctx).DynamicRows.Invoke().Single(Function(r) r.Id = ExternalControlElementIds.MyDevicesUnlinked & ".row"))
                    Dim session As New FixtureSession()
                    Dim scope As New RowScope(ListTestHost.EnsureHost(dark:=False, factor:=1.0), session, ExternalControlPage.WindowId) With {
                        .CommandContext = Function() New CommandContext(Nothing, Nothing, session)}

                    ' Linked row: cancel sends no revoke and shows no done notice.
                    Dim linkedRow As New ActionRowModel(linkedSetting, scope)
                    Dim linkedStrip = Assert.IsType(Of RowCommandStrip)(linkedRow.CommandBarHost)
                    Dim linkedRemoveBtn = linkedStrip.Buttons.Single(Function(b) AutomationProperties.GetAutomationId(b) = ExternalControlElementIds.MyDeviceRemove(1))
                    linkedRemoveBtn.RaiseEvent(New RoutedEventArgs(Button.ClickEvent))

                    Dim linkedQ = Assert.IsType(Of QuestionDialog)(Assert.Single(session.Dialogs))
                    Assert.Equal(ExternalControlDialogs.RemoveMyDeviceDialogId, linkedQ.Id)
                    Assert.Equal("Remove STAGING (FMS Viewer) from your devices?", linkedQ.Message)
                    Assert.Equal("It will no longer open your files. To bring it back you will have to link it again.", linkedQ.Detail)
                    Assert.True(linkedQ.Answers.Single(Function(a) a.Id = "cancel").IsDefault)
                    Assert.Equal(AnswerRole.Destructive, linkedQ.Answers.Single(Function(a) a.Id = ExternalControlKeys.MyDevicesRemove).Role)
                    Assert.Empty(removed)
                    Assert.Empty(session.Notices)

                    ' Linked row: confirm removes and emits one done notice naming the device.
                    session.QueueOutcome(ExternalControlKeys.MyDevicesRemove)
                    linkedRemoveBtn.RaiseEvent(New RoutedEventArgs(Button.ClickEvent))
                    Assert.Equal({"dev-staging"}, removed.ToArray())
                    Assert.Equal(("STAGING (FMS Viewer) was removed from your devices.", Tone.Ok), Assert.Single(session.Notices))

                    ' Unlinked row: cancel sends no revoke; confirm removes and notifies.
                    removed.Clear()
                    session.Dialogs.Clear()
                    session.Notices.Clear()
                    Dim unlinkedRow As New ActionRowModel(unlinkedSetting, scope)
                    Dim unlinkedStrip = Assert.IsType(Of RowCommandStrip)(unlinkedRow.CommandBarHost)
                    Dim unlinkedRemoveBtn = unlinkedStrip.Buttons.Single(Function(b) AutomationProperties.GetAutomationId(b) = ExternalControlElementIds.MyDevicesRemove)
                    unlinkedRemoveBtn.RaiseEvent(New RoutedEventArgs(Button.ClickEvent))

                    Dim unlinkedQ = Assert.IsType(Of QuestionDialog)(Assert.Single(session.Dialogs))
                    Assert.Equal(ExternalControlDialogs.RemoveMyDeviceDialogId, unlinkedQ.Id)
                    Assert.Equal("Remove Old Phone from your devices?", unlinkedQ.Message)
                    Assert.Empty(removed)
                    Assert.Empty(session.Notices)

                    session.QueueOutcome(ExternalControlKeys.MyDevicesRemove)
                    unlinkedRemoveBtn.RaiseEvent(New RoutedEventArgs(Button.ClickEvent))
                    Assert.Equal({"dev-old"}, removed.ToArray())
                    Assert.Equal(("Old Phone was removed from your devices.", Tone.Ok), Assert.Single(session.Notices))
                End Sub)
        End Using
    End Sub

    <Fact>
    Public Sub ManagerLinkDeviceDialog_qr_handles_clocks_ahead_and_behind_utc_and_refreshes_when_expired()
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
                            Dim liveSpec = ManagerLinkDeviceDialog.CreateQrHandOverDialog(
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
                            Dim stub As New StubManagerLinkActions(nowUtc)
                            Dim replaced As ManagerLinkInviteResult = Nothing
                            Dim expSpec = ManagerLinkDeviceDialog.CreateQrHandOverDialog(
                                "FMSLINK1:old", nowUtc.AddMinutes(-1), Nothing, IntPtr.Zero, stub,
                                Sub(nextInv) replaced = nextInv)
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

                                ' Second refresh succeeds and replaces invite.
                                Dim okPress = expDlg.PressAnswerForTestAsync("refresh")
                                ListTestHost.WaitFor(okPress, expDlg.Dispatcher)
                                Assert.Null(okPress.Result)
                                Assert.NotNull(replaced)
                                Assert.Equal("FMSLINK1:fresh", replaced.LinkText)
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
    Public Async Function MyDevicesSection_folds_older_offline_duplicates_and_cleans_only_long_offline_unlinked() As Task
        Using SceneLanguage.Apply("en")
            Dim ctx As ManagerPageContext = ManagerFixture.Context("default", "sharing-exchange")
            Dim now As DateTimeOffset = DateTimeOffset.UtcNow
            Dim liveDup As New ManagerMyDeviceItem("dev-live", "STAGING (FMS Viewer)", ExchangeWire.ProductWindows,
                                                   ExchangeWire.PresenceOnline, now.ToString("o"),
                                                   ExchangeKitMyDeviceStatus.LinkedMember, 2UI, False, String.Empty, True, True)
            Dim deadDup As New ManagerMyDeviceItem("dev-dead", "STAGING (FMS Viewer)", ExchangeWire.ProductWindows,
                                                   ExchangeWire.PresenceOffline, now.AddHours(-1).ToString("o"),
                                                   ExchangeKitMyDeviceStatus.LinkedMember, 2UI, False, String.Empty, True, True)
            Dim recentUnlinked As New ManagerMyDeviceItem("u-recent", "Recent Phone", "fms-android",
                                                          ExchangeWire.PresenceOffline, now.AddDays(-2).ToString("o"),
                                                          ExchangeKitMyDeviceStatus.UpdateNeeded, 0UI, False, String.Empty, False, False)
            Dim oldUnlinked As New ManagerMyDeviceItem("u-old", "Old Laptop", ExchangeWire.ProductWindows,
                                                       ExchangeWire.PresenceOffline, now.AddDays(-60).ToString("o"),
                                                       ExchangeKitMyDeviceStatus.UnlinkedAccountDevice, 0UI, False, String.Empty, False, False)
            Dim noDateUnlinked As New ManagerMyDeviceItem("u-nodate", "Ghost PC", ExchangeWire.ProductWindows,
                                                          ExchangeWire.PresenceOffline, String.Empty,
                                                          ExchangeKitMyDeviceStatus.UnlinkedAccountDevice, 0UI, False, String.Empty, False, False)
            ctx.ReadMyDevicesSnapshot = Function() New ManagerMyDevicesSnapshot(
                True, True, RemoteControlAccessMode.Personal, True, False, False,
                {deadDup, liveDup}, {recentUnlinked, oldUnlinked, noDateUnlinked}, "dev-self")

            Dim page As SettingsPage = DirectCast(MyDevicesPage.Node(ctx).Content.Invoke(), SettingsPage)
            Assert.Equal(ExternalControlElementIds.MyDevicesDuplicates, page.Groups(2).Id)
            Assert.False(page.Groups(2).InitiallyOpen)
            Assert.True(page.Groups(2).HideWhenEmpty)
            ' FMSWIN-1595: the computer row removes every program of that computer, its folded duplicate included.
            Assert.Equal({ExternalControlElementIds.MyDevicesComputer(1), ExternalControlElementIds.MyDevice(1)},
                         page.Groups(0).DynamicRows.Invoke().OfType(Of ActionSetting)().Select(Function(r) r.Id).ToArray())
            Assert.Single(page.Groups(2).DynamicRows.Invoke().OfType(Of ActionSetting)())

            Dim unlinkedGrp As SettingGroup = page.Groups(1)
            Dim cleanCmd As KitCommand = unlinkedGrp.Commands.Single(Function(c) c.Id = ExternalControlElementIds.MyDevicesCleanOld)
            Assert.True(cleanCmd.Visible.Invoke())
            Dim confirmQ As QuestionDialog = cleanCmd.Confirm.Invoke(New CommandContext(Array.Empty(Of String)(), Array.Empty(Of Object)(), Nothing))
            Assert.Equal(ExternalControlDialogs.CleanOldUnlinkedDialogId, confirmQ.Id)
            Assert.True(confirmQ.Answers.Single(Function(a) a.Id = "cancel").IsDefault)
            Assert.Equal(AnswerRole.Destructive, confirmQ.Answers.Single(Function(a) a.Id = ExternalControlKeys.MyDevicesRemove).Role)
            Dim detailLines As IReadOnlyList(Of String) = confirmQ.Details.Invoke()
            Assert.Equal(2, detailLines.Count)
            Assert.DoesNotContain(detailLines, Function(l) l.Contains("Recent Phone"))

            Dim cleanedIds As New List(Of String)()
            ctx.CleanLongOfflineUnlinkedAction = Function(ids, s)
                                                     cleanedIds.AddRange(ids)
                                                     Return Task.CompletedTask
                                                 End Function
            Await cleanCmd.Run.Invoke(New CommandContext(Array.Empty(Of String)(), Array.Empty(Of Object)(), Nothing))
            Assert.Equal({"u-nodate", "u-old"}, cleanedIds.ToArray())
        End Using
    End Function

    Private NotInheritable Class StubManagerLinkActions
        Implements IManagerLinkScreenActions

        Private ReadOnly _nowUtc As DateTime
        Private _calls As Integer

        Friend Sub New(nowUtc As DateTime)
            _nowUtc = nowUtc
        End Sub

        Public Function CreateInviteAsync(ct As CancellationToken) As Task(Of ManagerLinkInviteResult) Implements IManagerLinkScreenActions.CreateInviteAsync
            _calls += 1
            If _calls = 1 Then
                Return Task.FromResult(New ManagerLinkInviteResult(String.Empty, Nothing, Nothing, "Temporary failure"))
            End If
            Return Task.FromResult(New ManagerLinkInviteResult("FMSLINK1:fresh", _nowUtc.AddMinutes(10), Nothing, String.Empty))
        End Function

        Public Function JoinFromInputAsync(input As ExchangeKitCircleLinkInput, ownerHandle As IntPtr, ct As CancellationToken) As Task(Of String) Implements IManagerLinkScreenActions.JoinFromInputAsync
            Return Task.FromResult(String.Empty)
        End Function

        Public Function PickLinkFile(ownerHandle As IntPtr) As String Implements IManagerLinkScreenActions.PickLinkFile
            Return String.Empty
        End Function

        Public Function PickSaveLinkFile(ownerHandle As IntPtr, defaultFileName As String) As String Implements IManagerLinkScreenActions.PickSaveLinkFile
            Return String.Empty
        End Function

        Public Function ConfirmSasAsync(ct As CancellationToken) As Task(Of String) Implements IManagerLinkScreenActions.ConfirmSasAsync
            Return Task.FromResult(String.Empty)
        End Function

        Public Function ScanQrCode(ownerHandle As IntPtr) As String Implements IManagerLinkScreenActions.ScanQrCode
            Return String.Empty
        End Function
    End Class

    Private Const TestValidLinkSza As String =
        "FMSLINK1:x=exchange.example.test%3A8443&fp=SHA256%3AjHg1qsm31BvgiqBk%2BOtCsaS2E%2BKm9rLegcw70r%2BUhl8&u=sza&c=ABCDEFGH&lid=WSjjb8SBzUMGN-3EqzWnvg&ls=mNh9OKVHL76_8aTgAhVpy80KjNeRVBq_n9q89Rxq6fw&inv=cvICdUgbsDuahhItEKwSOg&ik=ZUqmYkZgxkxzxVDokRxbfkOhRsMoEjZZi3XoE11LkR8&exp=1798287000"

    Private NotInheritable Class RecordingManagerLinkActions
        Implements IManagerLinkScreenActions

        Friend Property PickedFile As String = String.Empty
        Friend Property ScannedText As String = String.Empty
        Friend Property JoinedUsable As Boolean
        Friend Property JoinedSourcePath As String = String.Empty

        Public Function CreateInviteAsync(ct As CancellationToken) As Task(Of ManagerLinkInviteResult) Implements IManagerLinkScreenActions.CreateInviteAsync
            Return Task.FromResult(New ManagerLinkInviteResult(String.Empty, Nothing, Nothing, "unused"))
        End Function

        Public Function JoinFromInputAsync(input As ExchangeKitCircleLinkInput, ownerHandle As IntPtr, ct As CancellationToken) As Task(Of String) Implements IManagerLinkScreenActions.JoinFromInputAsync
            JoinedUsable = input IsNot Nothing AndAlso input.IsUsable
            JoinedSourcePath = If(input?.SourceFilePath, String.Empty)
            Return Task.FromResult(String.Empty)
        End Function

        Public Function PickLinkFile(ownerHandle As IntPtr) As String Implements IManagerLinkScreenActions.PickLinkFile
            Return PickedFile
        End Function

        Public Function PickSaveLinkFile(ownerHandle As IntPtr, defaultFileName As String) As String Implements IManagerLinkScreenActions.PickSaveLinkFile
            Return String.Empty
        End Function

        Public Function ConfirmSasAsync(ct As CancellationToken) As Task(Of String) Implements IManagerLinkScreenActions.ConfirmSasAsync
            Return Task.FromResult(String.Empty)
        End Function

        Public Function ScanQrCode(ownerHandle As IntPtr) As String Implements IManagerLinkScreenActions.ScanQrCode
            Return ScannedText
        End Function
    End Class

    <Fact>
    Public Async Function ManagerLinkDeviceDialog_from_file_asks_plain_question_without_secret_code_and_gates_camera() As Task
        Using SceneLanguage.Apply("en")
            Dim tempPath As String = IO.Path.Combine(IO.Path.GetTempPath(), "fmswin1538-mgr-" & Guid.NewGuid().ToString("N") & ".fmslink")
            IO.File.WriteAllText(tempPath, TestValidLinkSza, New System.Text.UTF8Encoding(False))
            Try
                Dim actions As New RecordingManagerLinkActions()
                Dim dlg As EditorDialog = ManagerLinkDeviceDialog.CreateDialog(actions, initialLinkFilePath:=tempPath, hasCamera:=False)
                Assert.Equal(DialogWidth.Medium, dlg.Width)
                Assert.Equal(2, dlg.Answers.Length)
                Assert.Equal(AnswerRole.Cancel, dlg.Answers(0).Role)
                Assert.Equal(ExternalControlElementIds.LinkConfirm, dlg.Answers(1).Id)
                Assert.True(dlg.Answers(1).IsDefault)

                Dim allRows As SettingBase() = dlg.Groups.SelectMany(Function(g) If(g.Rows, Array.Empty(Of SettingBase)())).ToArray()
                Dim allIds As String() = allRows.Select(Function(r) r.Id).ToArray()
                Assert.DoesNotContain(ExternalControlElementIds.LinkCodeField, allIds)
                Assert.DoesNotContain(ExternalControlElementIds.LinkStepJoinQr, allIds)
                Assert.DoesNotContain(dlg.Groups, Function(g) g.Id = "link-nav")

                Dim questionRow = Assert.IsType(Of InfoSetting)(allRows.Single(Function(r) r.Id = LinkScreenDialogs.ConfirmQuestionRowId))
                Dim serverRow = Assert.IsType(Of InfoSetting)(allRows.Single(Function(r) r.Id = LinkScreenDialogs.ConfirmServerRowId))
                Assert.Equal("Link this device to the devices of sza?", questionRow.Value.Invoke())
                Assert.Contains("exchange.example.test:8443", serverRow.Value.Invoke())
                Assert.Null(dlg.Draft.Get(Of String)(ExternalControlElementIds.LinkCodeField))

                Dim result As DraftResult = Await dlg.Save.Invoke(dlg.Draft, CancellationToken.None)
                Assert.True(result.IsApplied)
                Assert.True(actions.JoinedUsable)
                Assert.Equal(tempPath, actions.JoinedSourcePath)

                ' Without camera, QR scan row is omitted and file row is numbered step 2.
                Dim emptyCtx As New CommandContext(Array.Empty(Of String)(), Array.Empty(Of Object)(), Nothing)
                Dim noCamDlg As EditorDialog = ManagerLinkDeviceDialog.CreateDialog(actions, joinOnly:=True, hasCamera:=False)
                Dim navNoCam = noCamDlg.Groups.Single(Function(g) g.Id = "link-nav")
                Await DirectCast(navNoCam.DynamicRows.Invoke().Single(), ActionSetting).Commands.Single(Function(c) c.Id = ExternalControlElementIds.LinkStepNext).Run.Invoke(emptyCtx)
                Dim joinNoCam = noCamDlg.Groups.Single(Function(g) g.Id = "link-join-exchange")
                Assert.DoesNotContain(joinNoCam.Rows, Function(r) r.Id = ExternalControlElementIds.LinkStepJoinQr)
                Assert.StartsWith("2. ", joinNoCam.Rows.Single(Function(r) r.Id = ExternalControlElementIds.LinkStepJoinFile).Caption)

                ' With camera, scanning a QR transitions directly to account/server confirmation without exposing secret.
                actions.ScannedText = TestValidLinkSza
                Dim camDlg As EditorDialog = ManagerLinkDeviceDialog.CreateDialog(actions, joinOnly:=True, hasCamera:=True)
                Dim navCam = camDlg.Groups.Single(Function(g) g.Id = "link-nav")
                Await DirectCast(navCam.DynamicRows.Invoke().Single(), ActionSetting).Commands.Single(Function(c) c.Id = ExternalControlElementIds.LinkStepNext).Run.Invoke(emptyCtx)
                Dim joinCam = camDlg.Groups.Single(Function(g) g.Id = "link-join-exchange")
                Dim scanRow = Assert.IsType(Of ActionSetting)(joinCam.Rows.Single(Function(r) r.Id = ExternalControlElementIds.LinkStepJoinQr))
                Await scanRow.Commands.Single(Function(c) c.Id = ExternalControlElementIds.LinkQrScan).Run.Invoke(emptyCtx)
                Dim confirmCam = camDlg.Groups.Single(Function(g) g.Id = "link-confirm-group")
                Assert.True(confirmCam.VisibleWhen.Invoke())
                Assert.False(joinCam.VisibleWhen.Invoke())
                Assert.Null(camDlg.Draft.Get(Of String)(ExternalControlElementIds.LinkCodeField))
                Assert.Equal("Link this device to the devices of sza?",
                             DirectCast(confirmCam.Rows.Single(Function(r) r.Id = LinkScreenDialogs.ConfirmQuestionRowId), InfoSetting).Value.Invoke())
            Finally
                If IO.File.Exists(tempPath) Then IO.File.Delete(tempPath)
            End Try
        End Using
    End Function

    ' --- FMSWIN-1493: pre-link drives offer & remote folders-only hint --------------------------------------

    Private NotInheritable Class PreLinkMemoryPort
        Implements IExchangeSettingsPort

        Public ReadOnly Values As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)

        Public Function GetValue(name As String) As String Implements IExchangeSettingsPort.GetValue
            Dim v As String = Nothing
            Return If(Values.TryGetValue(If(name, String.Empty), v), v, String.Empty)
        End Function

        Public Sub SetValue(name As String, value As String) Implements IExchangeSettingsPort.SetValue
            Values(If(name, String.Empty)) = If(value, String.Empty)
        End Sub

        Public Sub DeleteValue(name As String) Implements IExchangeSettingsPort.DeleteValue
            Values.Remove(If(name, String.Empty))
        End Sub
    End Class

    <Fact>
    Public Async Function MyDevicesSection_shows_prelink_drives_offer_and_dismisses_on_accept_or_keep() As Task
        Using SceneLanguage.Apply("en")
            For Each accept As Boolean In {False, True}
                Dim port As New PreLinkMemoryPort()
                port.Values(PersonalOfferedStore.ValueName) =
                    "{""v"":1,""mode"":""edited"",""startedFromPreLink"":true,""servedKnown"":true,""entries"":[" &
                    "{""HostPath"":""D:\\A"",""Name"":""A"",""IsReadOnly"":false,""IsDrive"":false}," &
                    "{""HostPath"":""D:\\B"",""Name"":""B"",""IsReadOnly"":false,""IsDrive"":false}," &
                    "{""HostPath"":""D:\\C"",""Name"":""C"",""IsReadOnly"":false,""IsDrive"":false}," &
                    "{""HostPath"":""D:\\D"",""Name"":""D"",""IsReadOnly"":false,""IsDrive"":false}]}"
                Dim ctx As ManagerPageContext = ManagerFixture.Context("default", "sharing-exchange")
                ctx.OfferedFolders = New PersonalOfferedManager(
                    New PersonalOfferedStore(port),
                    Function() New PersonalOfferedDrive() {New PersonalOfferedDrive("C:\", "System", IO.DriveType.Fixed)},
                    Function() Array.Empty(Of String)(),
                    Function(p) New ShareRootParams(),
                    Function(p, v) True,
                    Function(f, b) Task.CompletedTask,
                    Function() True)
                Dim grp As SettingGroup = MyDevicesSection.DevicesGroup(ctx)
                Dim offer As ActionSetting = grp.DynamicRows.Invoke().OfType(Of ActionSetting)().Single(Function(r) r.Id = MyDevicesSection.PreLinkDrivesOfferRowId)
                Assert.Equal("Your devices see 4 folders of this computer. Open all drives too?", offer.Caption)
                Dim cmdIdx As Integer = If(accept, 0, 1)
                Await offer.Commands(cmdIdx).Run.Invoke(New CommandContext(Array.Empty(Of String)(), Array.Empty(Of Object)(), New FixtureSession()))
                Assert.DoesNotContain(grp.DynamicRows.Invoke(), Function(r) r.Id = MyDevicesSection.PreLinkDrivesOfferRowId)
                Assert.True(New PersonalOfferedStore(port).Load().PreLinkDrivesOfferDismissed)
                Assert.Equal(accept, ctx.OfferedFolders.ResolveEntries().Any(Function(e) String.Equals(e.HostPath, "C:\", StringComparison.OrdinalIgnoreCase)))
            Next
        End Using
    End Function

    <Fact>
    Public Sub MyDevicesSection_and_LinkDone_show_folders_not_open_hint_until_drive_is_open()
        Using SceneLanguage.Apply("en")
            Dim ctx As ManagerPageContext = ManagerFixture.Context("default", "sharing-exchange")
            Dim foldersOnly As New ManagerMyDeviceItem("dev-sz", "SZAMEDIA", ExchangeWire.ProductWindows, ExchangeWire.PresenceOnline, String.Empty,
                                                       ExchangeKitMyDeviceStatus.LinkedMember, 1UI, hasOfferedStorage:=True, primaryResourceId:="r1",
                                                       offersCommand:=True, declaresCircle:=True, offeredFolderCount:=4, offeredDriveCount:=0)
            ctx.ReadMyDevicesSnapshot = Function() New ManagerMyDevicesSnapshot(
                True, True, RemoteControlAccessMode.Personal, True, False, False,
                {foldersOnly}, Array.Empty(Of ManagerMyDeviceItem)(), "dev-self")
            Dim grp As SettingGroup = MyDevicesSection.DevicesGroup(ctx)
            Dim row1 As ActionSetting = grp.DynamicRows.Invoke().OfType(Of ActionSetting)().Single(Function(r) r.Caption.StartsWith("SZAMEDIA", StringComparison.Ordinal))
            Assert.Contains("4 folders, drives not open", row1.Description)
            Dim done1 As ReportDialog = LinkScreenDialogs.Done("OWN", MyDevicesSection.OtherComputers(ctx))
            Assert.Contains("4 folders, drives not open", done1.Sections.Single().Lines.Single().Value)

            Dim withDrive As New ManagerMyDeviceItem("dev-sz", "SZAMEDIA", ExchangeWire.ProductWindows, ExchangeWire.PresenceOnline, String.Empty,
                                                     ExchangeKitMyDeviceStatus.LinkedMember, 1UI, hasOfferedStorage:=True, primaryResourceId:="r1",
                                                     offersCommand:=True, declaresCircle:=True, offeredFolderCount:=4, offeredDriveCount:=1)
            ctx.ReadMyDevicesSnapshot = Function() New ManagerMyDevicesSnapshot(
                True, True, RemoteControlAccessMode.Personal, True, False, False,
                {withDrive}, Array.Empty(Of ManagerMyDeviceItem)(), "dev-self")
            Dim row2 As ActionSetting = grp.DynamicRows.Invoke().OfType(Of ActionSetting)().Single(Function(r) r.Caption.StartsWith("SZAMEDIA", StringComparison.Ordinal))
            Assert.DoesNotContain("drives not open", row2.Description)
            Dim done2 As ReportDialog = LinkScreenDialogs.Done("OWN", MyDevicesSection.OtherComputers(ctx))
            Assert.DoesNotContain("drives not open", done2.Sections.Single().Lines.Single().Value)
        End Using
    End Sub

    <Fact>
    Public Sub Link_done_with_offer_own_drives_asks_question_with_yes_not_now_and_open_other_computers()
        Using SceneLanguage.Apply("en")
            Dim sharePc As ManagerMyDeviceItem = LinkedItem("d1", "HW11 (FMS Share)", ExchangeWire.PresenceOnline, offersStorage:=True)
            Dim phone As ManagerMyDeviceItem = LinkedItem("d2", "Pixel 8", ExchangeWire.PresenceOnline, offersStorage:=False)

            ' With a computer offering storage: question + Open files of my other computers + Not now + Yes (default).
            Dim withStorage As ReportDialog = LinkScreenDialogs.Done("STAGING", OthersOf(sharePc, phone), offerOwnDrives:=True)
            Assert.Contains("Let my other devices open the drives of this computer?", withStorage.Summary)
            Dim yesAns = withStorage.Answers.Single(Function(a) a.Id = LinkScreenDialogs.OpenOwnDrivesAnswer)
            Assert.Equal("Yes", yesAns.Caption)
            Assert.Equal(AnswerRole.Affirmative, yesAns.Role)
            Assert.True(yesAns.IsDefault)
            Dim notNowAns = withStorage.Answers.Single(Function(a) a.Id = LinkScreenDialogs.NotNowAnswer)
            Assert.Equal("Not now", notNowAns.Caption)
            Assert.Equal(AnswerRole.Cancel, notNowAns.Role)
            Dim openAns = withStorage.Answers.Single(Function(a) a.Id = LinkScreenDialogs.OpenFilesAnswer)
            Assert.Equal("Open files of my other computers", openAns.Caption)
            Assert.Equal(AnswerRole.Other, openAns.Role)
            Assert.Equal("content.folder", openAns.Glyph)

            ' Empty device list (not arrived yet): keeps Open files of my other computers beside Yes / Not now.
            Dim empty As ReportDialog = LinkScreenDialogs.Done("STAGING", OthersOf(), offerOwnDrives:=True)
            Assert.Contains("Let my other devices open the drives of this computer?", empty.Summary)
            Assert.Contains(empty.Answers, Function(a) a.Id = LinkScreenDialogs.OpenFilesAnswer)
            Assert.Contains(empty.Answers, Function(a) a.Id = LinkScreenDialogs.OpenOwnDrivesAnswer)
            Assert.Contains(empty.Answers, Function(a) a.Id = LinkScreenDialogs.NotNowAnswer)

            ' Only non-storage devices (phone only): omits Open files, keeps Yes / Not now.
            Dim phoneOnly As ReportDialog = LinkScreenDialogs.Done("STAGING", OthersOf(phone), offerOwnDrives:=True)
            Assert.DoesNotContain(phoneOnly.Answers, Function(a) a.Id = LinkScreenDialogs.OpenFilesAnswer)
            Assert.Contains(phoneOnly.Answers, Function(a) a.Id = LinkScreenDialogs.OpenOwnDrivesAnswer)
            Assert.Contains(phoneOnly.Answers, Function(a) a.Id = LinkScreenDialogs.NotNowAnswer)

            ' Account mismatch takes precedence over own-drives offer.
            Dim mismatch As ReportDialog = LinkScreenDialogs.Done("STAGING", OthersOf(sharePc), accountMismatch:=True, offerOwnDrives:=True)
            Assert.DoesNotContain("Let my other devices open the drives of this computer?", mismatch.Summary)
            Assert.DoesNotContain(mismatch.Answers, Function(a) a.Id = LinkScreenDialogs.OpenOwnDrivesAnswer)
            Assert.Contains(mismatch.Answers, Function(a) a.Id = LinkScreenDialogs.UseHereTooAnswer)
        End Using
    End Sub

    <Fact>
    Public Sub Overview_shows_drive_counts_folders_only_and_phone_no_open_files()
        Using SceneLanguage.Apply("en")
            Dim ctx As ManagerPageContext = ManagerFixture.Context("default", "sharing-exchange")
            Dim w25 As New ManagerMyDeviceItem("d1", "W25 (FMS Share)", ExchangeWire.ProductWindows, ExchangeWire.PresenceOnline, String.Empty,
                                               ExchangeKitMyDeviceStatus.LinkedMember, 1UI, hasOfferedStorage:=True, primaryResourceId:="r1",
                                               offersCommand:=True, declaresCircle:=True, offeredFolderCount:=0, offeredDriveCount:=2)
            Dim mark As New ManagerMyDeviceItem("d2", "MARK (FMS Share)", ExchangeWire.ProductWindows, ExchangeWire.PresenceOnline, String.Empty,
                                                ExchangeKitMyDeviceStatus.LinkedMember, 1UI, hasOfferedStorage:=True, primaryResourceId:="r2",
                                                offersCommand:=True, declaresCircle:=True, offeredFolderCount:=3, offeredDriveCount:=0)
            Dim phone As New ManagerMyDeviceItem("d3", "Galaxy S21+ 5G (FMS)", "fms-android", ExchangeWire.PresenceOnline, String.Empty,
                                                 ExchangeKitMyDeviceStatus.LinkedMember, 1UI, hasOfferedStorage:=False, primaryResourceId:=String.Empty,
                                                 offersCommand:=False, declaresCircle:=True)
            ctx.ReadMyDevicesSnapshot = Function() New ManagerMyDevicesSnapshot(
                True, True, RemoteControlAccessMode.Personal, True, False, False,
                {w25, mark, phone}, Array.Empty(Of ManagerMyDeviceItem)(), "dev-self")

            Dim page As SettingsPage = OverviewPage.Build(ctx)
            Dim grp As SettingGroup = page.Groups.Single(Function(g) g.Id = ExternalControlElementIds.MyDevices)
            Dim rows As StateSetting() = grp.DynamicRows.Invoke().OfType(Of StateSetting)().ToArray()
            Dim w25Row = rows.Single(Function(r) r.Caption = "W25")
            Dim markRow = rows.Single(Function(r) r.Caption = "MARK")
            Dim phoneRow = rows.Single(Function(r) r.Caption = "Galaxy S21+ 5G")
            Assert.Contains("2 drives", w25Row.Text.Invoke())
            Assert.Contains("3 folders, drives not open", markRow.Text.Invoke())
            Assert.Contains("no open files", phoneRow.Text.Invoke())
        End Using
    End Sub

    <Fact>
    Public Async Function ExchangeAccountPage_disconnect_offers_all_programs_when_viewer_linked() As Task
        Using SceneLanguage.Apply("en")
            Dim singleDlg As QuestionDialog = ExchangeAccountPage.DisconnectQuestion(includeAllPrograms:=False)
            Assert.Equal("dlg-disconnect", singleDlg.Id)
            Assert.Equal(2, singleDlg.Answers.Length)

            Dim multiDlg As QuestionDialog = ExchangeAccountPage.DisconnectQuestion(includeAllPrograms:=True)
            Assert.Equal("dlg-disconnect", multiDlg.Id)
            Assert.Equal(3, multiDlg.Answers.Length)
            Assert.Contains(multiDlg.Answers, Function(a) a.Id = ExternalControlDialogs.SignOutThisOnlyAnswer)
            Assert.Contains(multiDlg.Answers, Function(a) a.Id = ExternalControlDialogs.SignOutAllProgramsAnswer)

            Dim ctx As ManagerPageContext = ManagerFixture.Context("default", "sharing-exchange")
            Dim disconnected As Integer = 0
            Dim viewerSignOutCalls As Integer = 0
            ctx.DisconnectAccountAction = Function()
                                              disconnected += 1
                                              Return Task.CompletedTask
                                          End Function
            ctx.ReadHasSamePcViewerEntries = Function() True
            ctx.SignOutSamePcViewerAction = Function(ct)
                                                viewerSignOutCalls += 1
                                                Return Task.FromResult(True)
                                            End Function
            Dim page As SettingsPage = DirectCast(ExchangeAccountPage.Node(ctx).Content.Invoke(), SettingsPage)
            Dim accGroup As SettingGroup = page.Groups.Single(Function(g) g.Id = "account")
            Dim discCmd As KitCommand = accGroup.Commands.Single(Function(c) c.Id = "acc-disconnect")
            Assert.Null(discCmd.Confirm)

            Dim session As New FixtureSession()
            session.QueueOutcome(ExternalControlDialogs.SignOutAllProgramsAnswer)
            Await discCmd.Run.Invoke(New CommandContext(Array.Empty(Of String)(), Array.Empty(Of Object)(), session))
            Assert.Equal("dlg-disconnect", Assert.Single(session.Dialogs).Id)
            Assert.Equal(1, disconnected)
            Assert.Equal(1, viewerSignOutCalls)
        End Using
    End Function

    <Fact>
    Public Sub MyDevicesSection_shows_too_old_circle_peer_in_main_group_without_duplicating_in_not_linked()
        Using SceneLanguage.Apply("en")
            Dim ctx As ManagerPageContext = ManagerFixture.Context("default", "sharing-exchange")
            Dim downgraded As New ManagerMyDeviceItem("dev-staging", "STAGING", ExchangeWire.ProductWindows,
                                                      ExchangeWire.PresenceOnline, String.Empty,
                                                      ExchangeKitMyDeviceStatus.UpdateNeeded, 1UI,
                                                      False, String.Empty, True, False,
                                                      inOwnCircleWithoutCapability:=True)
            Dim neverLinkedOld As New ManagerMyDeviceItem("dev-old", "Old Phone", "fms-android",
                                                          ExchangeWire.PresenceOnline, String.Empty,
                                                          ExchangeKitMyDeviceStatus.UpdateNeeded, 0UI,
                                                          False, String.Empty, False, False)
            Dim longUnseenDowngraded As New ManagerMyDeviceItem("dev-gone", "Gone PC", ExchangeWire.ProductWindows,
                                                                ExchangeWire.PresenceOffline,
                                                                DateTimeOffset.UtcNow.AddDays(-45).ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ", System.Globalization.CultureInfo.InvariantCulture),
                                                                ExchangeKitMyDeviceStatus.UpdateNeeded, 1UI,
                                                                False, String.Empty, True, False,
                                                                inOwnCircleWithoutCapability:=True)
            ctx.ReadMyDevicesSnapshot = Function() New ManagerMyDevicesSnapshot(
                True, True, RemoteControlAccessMode.Personal, True, False, False,
                Array.Empty(Of ManagerMyDeviceItem)(), {downgraded, neverLinkedOld, longUnseenDowngraded}, "dev-self")

            Dim mainRows As SettingBase() = MyDevicesSection.DevicesGroup(ctx).DynamicRows.Invoke()
            Assert.DoesNotContain(mainRows, Function(r) r.Id = ExternalControlElementIds.MyDevicesEmpty)
            Dim mainHint As InfoSetting = Assert.IsType(Of InfoSetting)(mainRows.Single(Function(r) r.Id = ExternalControlElementIds.MyDevicesUpdateDevice))
            Assert.Contains("STAGING", mainHint.Caption)
            Assert.Equal(Tone.Warning, mainHint.Tone.Invoke())
            Assert.Equal(ExternalControlWords.Text(ExternalControlKeys.MyDevicesUpdateDevice), mainHint.Value.Invoke())

            Dim unlinkedRows As SettingBase() = MyDevicesSection.NotLinkedGroup(ctx).DynamicRows.Invoke()
            Assert.DoesNotContain(unlinkedRows, Function(r) r.Id = ExternalControlElementIds.MyDevicesUpdateDevice)
            Dim unlinkedHint As InfoSetting = Assert.IsType(Of InfoSetting)(unlinkedRows.Single(Function(r) r.Id = ExternalControlElementIds.MyDevicesUpdateDevice & ".2"))
            Assert.Contains("Old Phone", unlinkedHint.Caption)
            Assert.Equal(3, unlinkedRows.OfType(Of ActionSetting)().Count(Function(r) r.Commands.Any(Function(c) c.Caption = ExternalControlWords.Text(ExternalControlKeys.MyDevicesRemove))))
        End Using
    End Sub

    Private NotInheritable Class FlowManagerLinkActions
        Implements IManagerLinkScreenActions

        Private ReadOnly _invites As New List(Of (Disposed As Integer, Tcs As TaskCompletionSource(Of LinkInviteUsageOutcome)))()
        Friend Property CreateCount As Integer
        Friend Property SavePath As String = "C:\Links\device-link.fmslink"

        Friend ReadOnly Property DisposedCount(index As Integer) As Integer
            Get
                Return _invites(index).Disposed
            End Get
        End Property

        Public Function CreateInviteAsync(ct As CancellationToken) As Task(Of ManagerLinkInviteResult) Implements IManagerLinkScreenActions.CreateInviteAsync
            Dim idx As Integer = CreateCount
            CreateCount += 1
            Dim entry As (Disposed As Integer, Tcs As TaskCompletionSource(Of LinkInviteUsageOutcome)) =
                (0, New TaskCompletionSource(Of LinkInviteUsageOutcome)(TaskCreationOptions.RunContinuationsAsynchronously))
            _invites.Add(entry)
            Return Task.FromResult(New ManagerLinkInviteResult(
                "FMSLINK1:invite-" & (idx + 1).ToString(System.Globalization.CultureInfo.InvariantCulture),
                DateTime.UtcNow.AddMinutes(10),
                Function(path As String) LinkScreenDialogs.SavedReport(path, DateTime.UtcNow.AddMinutes(10)),
                String.Empty,
                Sub()
                    Dim cur = _invites(idx)
                    _invites(idx) = (cur.Disposed + 1, cur.Tcs)
                End Sub,
                Function(tok As CancellationToken) entry.Tcs.Task))
        End Function

        Public Function JoinFromInputAsync(input As ExchangeKitCircleLinkInput, ownerHandle As IntPtr, ct As CancellationToken) As Task(Of String) Implements IManagerLinkScreenActions.JoinFromInputAsync
            Return Task.FromResult(String.Empty)
        End Function

        Public Function PickLinkFile(ownerHandle As IntPtr) As String Implements IManagerLinkScreenActions.PickLinkFile
            Return String.Empty
        End Function

        Public Function PickSaveLinkFile(ownerHandle As IntPtr, defaultFileName As String) As String Implements IManagerLinkScreenActions.PickSaveLinkFile
            Return SavePath
        End Function

        Public Function ConfirmSasAsync(ct As CancellationToken) As Task(Of String) Implements IManagerLinkScreenActions.ConfirmSasAsync
            Return Task.FromResult(String.Empty)
        End Function

        Public Function ScanQrCode(ownerHandle As IntPtr) As String Implements IManagerLinkScreenActions.ScanQrCode
            Return String.Empty
        End Function
    End Class

    <Fact>
    Public Async Function ManagerLinkDeviceDialog_RunAddDeviceFlow_reports_added_and_retries_on_failure_and_tracks_lifetime() As Task
        Using SceneLanguage.Apply("en")
            ' Added outcome: displays device name, refreshes session, and disposes invite.
            Dim addedActions As New FlowManagerLinkActions()
            Dim addedSession As New FixtureSession() With {
                .Responder = Function(spec As DialogSpec) As Task(Of DialogOutcome)
                                 If String.Equals(spec.Id, ExternalControlElementIds.LinkQr, StringComparison.Ordinal) Then
                                     Return Task.FromResult(New DialogOutcome("ok", AnswerRole.Affirmative, False, Nothing,
                                                                              LinkInviteUsageOutcome.Added("Galaxy Tab A (FMS)").Encode()))
                                 End If
                                 Return Task.FromResult(New DialogOutcome("cancel", AnswerRole.Cancel, False, Nothing, Nothing))
                             End Function}
            Await ManagerLinkDeviceDialog.RunAddDeviceFlowAsync(addedActions, addedSession, IntPtr.Zero, CancellationToken.None)
            Assert.Equal(1, addedActions.CreateCount)
            Assert.Equal(1, addedActions.DisposedCount(0))
            Assert.Equal(1, addedSession.RefreshCount)
            Assert.Equal(2, addedSession.Dialogs.Count)
            Dim addedReport = Assert.IsType(Of ReportDialog)(addedSession.Dialogs(1))
            Assert.Equal(Tone.Ok, addedReport.Severity)
            Assert.Equal("Galaxy Tab A is added.", addedReport.Summary)
            Assert.Equal(AnswerRole.Cancel, Assert.Single(addedReport.Answers).Role)

            ' Failed outcome -> MakeNewLinkAnswer creates a fresh invite and re-opens QR.
            Dim failActions As New FlowManagerLinkActions()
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
            Await ManagerLinkDeviceDialog.RunAddDeviceFlowAsync(failActions, failSession, IntPtr.Zero, CancellationToken.None)
            Assert.Equal(2, failActions.CreateCount)
            Assert.Equal(1, failActions.DisposedCount(0))
            Assert.Equal(1, failActions.DisposedCount(1))
            Dim failReport = Assert.IsType(Of ReportDialog)(failSession.Dialogs(1))
            Assert.Equal(Tone.Warning, failReport.Severity)
            Assert.Equal("A device tried this link but was not added, make a new one.", failReport.Summary)
            Assert.Equal(LinkScreenDialogs.MakeNewLinkAnswer, failReport.Answers.Single(Function(a) a.IsDefault).Id)

            ' Closing after saving a link file keeps the invite alive until used or expired.
            Dim savedActions As New FlowManagerLinkActions()
            Dim savedSession As New FixtureSession() With {
                .Responder = Function(spec As DialogSpec) As Task(Of DialogOutcome)
                                 Dim hand = Assert.IsType(Of HandOverDialog)(spec)
                                 Dim rep = hand.HandOff.Invoke(HandOffParts.Save)
                                 Assert.Equal(Tone.Ok, rep.Tone)
                                 Return Task.FromResult(New DialogOutcome("close", AnswerRole.Cancel, False, Nothing, Nothing))
                             End Function}
            Await ManagerLinkDeviceDialog.RunAddDeviceFlowAsync(savedActions, savedSession, IntPtr.Zero, CancellationToken.None)
            Assert.Equal(1, savedActions.CreateCount)
            Assert.Equal(0, savedActions.DisposedCount(0))
        End Using
    End Function

    <Fact>
    Public Sub Link_file_filters_are_translated_in_ukrainian_and_english_with_identical_patterns()
        Dim enSave As String
        Dim enOpen As String
        Using SceneLanguage.Apply("en")
            enSave = LinkScreenDialogs.SaveLinkFileFilter()
            enOpen = LinkScreenDialogs.OpenLinkFileFilter()
            Assert.Equal("Link file (*.fmslink)|*.fmslink|All files (*.*)|*.*", enSave)
            Assert.Equal("Link file (*.fmslink;*.png;*.jpg)|*.fmslink;*.png;*.jpg|All files (*.*)|*.*", enOpen)
        End Using
        Using SceneLanguage.Apply("uk")
            Dim ukSave As String = LinkScreenDialogs.SaveLinkFileFilter()
            Dim ukOpen As String = LinkScreenDialogs.OpenLinkFileFilter()
            Assert.Equal("Файл зв'язки (*.fmslink)|*.fmslink|Усі файли (*.*)|*.*", ukSave)
            Assert.Equal("Файл зв'язки (*.fmslink;*.png;*.jpg)|*.fmslink;*.png;*.jpg|Усі файли (*.*)|*.*", ukOpen)
            Assert.Equal(enSave.Split("|"c)(1), ukSave.Split("|"c)(1))
            Assert.Equal(enSave.Split("|"c)(3), ukSave.Split("|"c)(3))
            Assert.Equal(enOpen.Split("|"c)(1), ukOpen.Split("|"c)(1))
            Assert.Equal(enOpen.Split("|"c)(3), ukOpen.Split("|"c)(3))
        End Using
    End Sub

    <Fact>
    Public Sub MyDevicesSection_computer_header_removes_all_programs_and_duplicates_in_one_batch_while_rows_remove_one()
        Using SceneLanguage.Apply("en")
            Sta.Run(
                Sub()
                    Dim ctx As ManagerPageContext = ManagerFixture.Context("default", "sharing-exchange")
                    Dim batchRemoved As New List(Of String())()
                    Dim singleRemoved As New List(Of String)()
                    ctx.RemoveComputerMembersAction = Function(ids, s)
                                                          batchRemoved.Add(ids.ToArray())
                                                          Return Task.CompletedTask
                                                      End Function
                    ctx.RemoveCircleMemberAction = Function(id, s)
                                                       singleRemoved.Add(id)
                                                       Return Task.CompletedTask
                                                   End Function

                    Dim pShare As New ManagerMyDeviceItem("dev-1", "STAGING (FMS Share)", ExchangeWire.ProductWindows, ExchangeWire.PresenceOnline, "", ExchangeKitMyDeviceStatus.LinkedMember, 2UI, False, "", True, True)
                    Dim pViewer As New ManagerMyDeviceItem("dev-2", "STAGING (FMS Viewer)", ExchangeWire.ProductWindows, ExchangeWire.PresenceOnline, "", ExchangeKitMyDeviceStatus.LinkedMember, 2UI, False, "", True, True)
                    Dim pDup As New ManagerMyDeviceItem("dev-3", "STAGING (FMS Viewer)", ExchangeWire.ProductWindows, ExchangeWire.PresenceOffline, "2026-12-20T00:00:00Z", ExchangeKitMyDeviceStatus.LinkedMember, 2UI, False, "", True, True)
                    Dim otherPc As New ManagerMyDeviceItem("dev-4", "MARK", ExchangeWire.ProductWindows, ExchangeWire.PresenceOnline, "", ExchangeKitMyDeviceStatus.LinkedMember, 2UI, False, "", True, True)

                    ctx.ReadMyDevicesSnapshot = Function() New ManagerMyDevicesSnapshot(
                        True, True, RemoteControlAccessMode.Personal, True, False, False,
                        {pShare, pViewer, pDup, otherPc}, Array.Empty(Of ManagerMyDeviceItem)(), "dev-self")

                    Dim rows As SettingBase() = MyDevicesSection.DevicesGroup(ctx).DynamicRows.Invoke()
                    Dim header As ActionSetting = Assert.IsType(Of ActionSetting)(rows.Single(Function(r) r.Id = ExternalControlElementIds.MyDevicesComputer(2)))
                    Dim singleHeader As InfoSetting = Assert.IsType(Of InfoSetting)(rows.Single(Function(r) r.Id = ExternalControlElementIds.MyDevicesComputer(1)))
                    Assert.Equal("MARK", singleHeader.Caption)
                    Assert.Equal("STAGING", header.Caption)

                    Dim session As New FixtureSession()
                    Dim scope As New RowScope(ListTestHost.EnsureHost(dark:=False, factor:=1.0), session, ExternalControlPage.WindowId) With {
                        .CommandContext = Function() New CommandContext(Nothing, Nothing, session)}

                    Dim headerRow As New ActionRowModel(header, scope)
                    Dim headerStrip = Assert.IsType(Of RowCommandStrip)(headerRow.CommandBarHost)
                    Dim removeAllBtn = headerStrip.Buttons.Single(Function(b) AutomationProperties.GetAutomationId(b) = ExternalControlElementIds.MyDevicesComputer(2) & ".remove")
                    removeAllBtn.RaiseEvent(New RoutedEventArgs(Button.ClickEvent))

                    Dim q = Assert.IsType(Of QuestionDialog)(Assert.Single(session.Dialogs))
                    Assert.Equal("Remove STAGING from your devices?", q.Message)
                    Assert.Contains("(3)", q.Detail)
                    Assert.Equal(3, q.Details.Invoke().Count)
                    Assert.True(q.Answers.Single(Function(a) a.Id = "cancel").IsDefault)
                    Assert.Empty(batchRemoved)

                    session.QueueOutcome(ExternalControlKeys.MyDevicesRemove)
                    removeAllBtn.RaiseEvent(New RoutedEventArgs(Button.ClickEvent))
                    Dim callIds As String() = Assert.Single(batchRemoved)
                    Assert.Equal({"dev-1", "dev-2", "dev-3"}, callIds.OrderBy(Function(x) x).ToArray())
                    Assert.Empty(singleRemoved)
                    Assert.Equal(("STAGING was removed from your devices.", Tone.Ok), Assert.Single(session.Notices))

                    ' Individual program row still removes only that single program.
                    session.Dialogs.Clear()
                    session.Notices.Clear()
                    Dim progSetting As ActionSetting = Assert.IsType(Of ActionSetting)(rows.Single(Function(r) r.Id = ExternalControlElementIds.MyDevice(2)))
                    Dim progRow As New ActionRowModel(progSetting, scope)
                    Dim progStrip = Assert.IsType(Of RowCommandStrip)(progRow.CommandBarHost)
                    Dim progRemoveBtn = progStrip.Buttons.Single(Function(b) AutomationProperties.GetAutomationId(b) = ExternalControlElementIds.MyDeviceRemove(2))
                    session.QueueOutcome(ExternalControlKeys.MyDevicesRemove)
                    progRemoveBtn.RaiseEvent(New RoutedEventArgs(Button.ClickEvent))
                    Assert.Single(singleRemoved)
                End Sub)
        End Using
    End Sub

End Class
