Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks
Imports FastMediaSorterCompanion
Imports Fms.UiKit.Model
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
            Assert.True(ManagerUiCatalog.HasShareMainPage(readyCtx, "external-control"))
            Assert.True(ManagerUiCatalog.HasShareMainPage(readyCtx, "drive"))

            Assert.Equal(PartState.Ready, ClipboardPage.Node(readyCtx).Availability.Invoke().State)
            Assert.Equal(PartState.Ready, ExternalControlPage.Node(readyCtx).Availability.Invoke().State)
            Assert.Equal(PartState.Ready, DrivePage.Node(readyCtx).Availability.Invoke().State)

            Dim offCtx As ManagerPageContext = ManagerFixture.Context("off", "sharing")
            Assert.Equal(PartState.Absent, ClipboardPage.Node(offCtx).Availability.Invoke().State)
            Assert.Equal(PartState.Absent, ExternalControlPage.Node(offCtx).Availability.Invoke().State)
            Assert.Equal(PartState.Ready, DrivePage.Node(offCtx).Availability.Invoke().State)

            Dim driveOnlyCtx As ManagerPageContext = ManagerFixture.Context("clip-no-account", "sharing")
            Assert.Equal(PartState.Ready, ClipboardPage.Node(driveOnlyCtx).Availability.Invoke().State)
            Assert.Equal(PartState.Absent, ExternalControlPage.Node(driveOnlyCtx).Availability.Invoke().State)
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

            Dim deviceGroup = page.Groups.Single(Function(g) g.Id = "ec-device")
            Dim switchRow = DirectCast(deviceGroup.Rows.Single(Function(r) r.Id = "ec-switch"), BoolSetting)
            Assert.True(switchRow.Read.Invoke())
            switchRow.Write.Invoke(False)
            Assert.False(switchRow.Read.Invoke())
            switchRow.Write.Invoke(True)
            Assert.True(switchRow.Read.Invoke())

            Dim waitingGroup = page.Groups.Single(Function(g) g.Id = "ec-waiting")
            Dim pendingRows = waitingGroup.DynamicRows.Invoke()
            Dim requestRow = DirectCast(Assert.Single(pendingRows), ActionSetting)
            Dim session As New FixtureSession()
            Await requestRow.Commands(0).Run.Invoke(New CommandContext(Array.Empty(Of String)(), Array.Empty(Of Object)(), session))
            Assert.Empty(waitingGroup.DynamicRows.Invoke())

            Dim controllersGroup = page.Groups.Single(Function(g) g.Id = "ec-controllers")
            Dim ctrlRows = controllersGroup.DynamicRows.Invoke()
            Dim tickRow = ctrlRows.OfType(Of BoolSetting)().First()
            Assert.True(tickRow.Read.Invoke())
            tickRow.Write.Invoke(False)
            Assert.False(tickRow.Read.Invoke())
            tickRow.Write.Invoke(True)
            Assert.True(tickRow.Read.Invoke())

            Dim verbsList = DirectCast(page.Groups.Single(Function(g) g.Id = "ec-verbs").Rows.Single(Function(r) r.Id = "ec-verb-list"), ListSetting)
            Dim verbsLoaded = Await verbsList.List.CreateSource().LoadAsync(CancellationToken.None)
            Assert.NotEmpty(verbsLoaded)

            Dim logList = DirectCast(page.Groups.Single(Function(g) g.Id = "ec-recent").Rows.Single(Function(r) r.Id = "ec-log-list"), ListSetting)
            Dim logLoaded = Await logList.List.CreateSource().LoadAsync(CancellationToken.None)
            Assert.Equal(12, logLoaded.Count)

            Dim alwaysDlg = ExternalControlPage.AlwaysQuestion("Pixel 8")
            Assert.Equal("dlg-ec-always", alwaysDlg.Id)
            Assert.Equal(AnswerRole.Cancel, alwaysDlg.Answers(0).Role)
            Assert.True(alwaysDlg.Answers(0).IsDefault)
        End Using
    End Function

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

End Class
