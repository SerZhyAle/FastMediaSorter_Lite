Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks
Imports FastMediaSorterCompanion
Imports Sza.UiKit.Model
Imports Xunit

''' <summary>No command of the new windows ends in nothing (ticket FMSWIN-0466): a target that is not written yet opens
''' the old window, and the add and camera landings open their flow.</summary>
<Collection("UiSerial")>
<Trait("Kind", "UiModel")>
Public Class OldWindowFallbackTests

    <Fact>
    Public Sub An_undeclared_target_goes_to_the_old_window_and_a_declared_one_to_the_kit()
        Dim kit As New FixtureSession()
        Dim old As New List(Of (WindowId As String, PageId As String))()
        Dim shell As New KitShellSession(kit,
                                         Function(pageId) pageId = "folders",
                                         Sub(windowId, pageId) old.Add((windowId, pageId)))

        shell.Navigate("folders", Nothing)
        shell.Navigate("live", Nothing)
        shell.OpenWindow("scheduled-manager", "scheduled")
        shell.OpenWindow("exchange-server", "exchange")
        shell.OpenWindow("undeclared-window", "page-a")

        Assert.Equal(New(String, String)() {("share-main", "live"), ("undeclared-window", "page-a")}, old.ToArray())
        Assert.Equal("folders", kit.Navigations.Single().PageId)
        Assert.Equal(New String() {"scheduled-manager", "exchange-server"}, kit.Windows.Select(Function(w) w.WindowId).ToArray())
    End Sub

    <Fact>
    Public Sub Without_a_tray_every_request_stays_with_the_kit()
        Dim kit As New FixtureSession()
        Dim shell As New KitShellSession(kit, Function(pageId) False, Nothing)

        shell.Navigate("live", Nothing)
        shell.OpenWindow("exchange-server", "setup")

        Assert.Equal("live", kit.Navigations.Single().PageId)
        Assert.Equal("exchange-server", kit.Windows.Single().WindowId)
    End Sub

    <Fact>
    Public Sub The_add_folder_step_shows_the_folders_page_and_opens_the_editor()
        Dim kit As New FixtureSession()
        Dim editors As Integer = 0
        Dim shell As New KitShellSession(kit, Function(pageId) True, Nothing,
                                         Function(session)
                                             editors += 1
                                             Return Task.CompletedTask
                                         End Function)

        shell.Navigate("folders", "add-folder")

        Assert.Equal("folders", kit.Navigations.Single().PageId)
        Assert.Null(kit.Navigations.Single().RowId)
        Assert.Equal(1, editors)
    End Sub

    <Fact>
    Public Sub The_overview_row_of_exchange_server_links_to_the_kit_window()
        Using SceneLanguage.Apply("ru")
            Dim page = DirectCast(OverviewPage.Node(ManagerFixture.Context("default")).Content.Invoke(), SettingsPage)
            Dim parts = page.Groups.Single(Function(group) group.Id = "state").DynamicRows.Invoke()
            Dim row As StateSetting = parts.OfType(Of StateSetting)().
                Single(Function(item) item.Id = "state.exchange-server")
            Assert.Equal("exchange-server", row.TargetWindow)
            Assert.Null(row.FollowAction)
        End Using
    End Sub

    <Fact>
    Public Async Function The_add_resource_landing_opens_the_editor() As Task
        Using SceneLanguage.Apply("ru")
            Dim session As New FixtureSession()
            Await ManagerFixture.Context("default").OpenAddResourceAsync(session)
            Assert.Single(session.Dialogs)

            Dim shut As New FixtureSession()
            Await ManagerFixture.Context("gate-off").OpenAddResourceAsync(shut)
            Assert.Empty(shut.Dialogs)
        End Using
    End Function

    <Fact>
    Public Async Function The_camera_landing_scans_and_answers() As Task
        Using SceneLanguage.Apply("ru")
            Dim ctx As ManagerPageContext = ManagerFixture.Context("default")
            Dim closed As New FixtureSession()
            Dim scans As Integer = 0
            Await ctx.ScanPhoneCodeAsync(closed, Function(owner) As String
                                                     scans += 1
                                                     Return Nothing
                                                 End Function)
            Assert.Equal(1, scans)
            Assert.Empty(closed.Notices)

            ' A text that is no phone code: told to the user, nothing sent on.
            Dim unknown As New FixtureSession()
            Await ctx.ScanPhoneCodeAsync(unknown, Function(owner) "not a phone code")
            Assert.Single(unknown.Notices)
            Assert.Equal(1, unknown.RefreshCount)
        End Using
    End Function

    <Fact>
    Public Async Function Outside_access_navigates_to_the_publishing_page() As Task
        Using SceneLanguage.Apply("ru")
            Dim ctx As ManagerPageContext = ManagerFixture.Context("default")
            Assert.True(ManagerUiCatalog.HasShareMainPage(ctx, "exchange-publishing"))
            Assert.Equal(Availability.Ready, ctx.PublishingAvailability())

            Dim session As New FixtureSession()
            Await ctx.OpenOutsideAccessAsync(session, New FolderRow With {.Name = "Photos", .HostPath = "C:\Photos"})

            Assert.Equal("exchange-publishing", session.Navigations.Single().PageId)
            Assert.Equal("outside", session.Navigations.Single().RowId)
        End Using
    End Function

    <Fact>
    Public Async Function The_scheduled_window_opens_the_share_manager_the_trays_way() As Task
        Using SceneLanguage.Apply("ru")
            Dim command As KitCommand = ScheduledPage.Build(ManagerFixture.Context("default").Scheduled).Commands.
                Single(Function(item) item.Id = "managerSchedOpenShare")
            Dim session As New FixtureSession()
            Dim calls As Integer = 0
            ManagerPageContext.OpenShareManager = Sub() calls += 1
            Try
                Await command.Run.Invoke(New CommandContext(Array.Empty(Of String)(), Array.Empty(Of Object)(), session))
            Finally
                ManagerPageContext.OpenShareManager = Nothing
            End Try
            Assert.Equal(1, calls)
            Assert.Empty(session.Windows)
        End Using
    End Function

    <Fact>
    Public Async Function Phone_page_refresh_loads_folder_status_before_access_check_and_enables_code_command() As Task
        Using SceneLanguage.Apply("ru")
            Dim folders As New FolderPageSource()
            Dim servedRow As New FolderRow With {.HostPath = "D:\Photos", .Name = "Photos", .Served = True}
            folders.Reload = Function(ct)
                                 folders.Status = New WorkerStatus With {.Running = True, .ListenPort = 2222}
                                 Return Task.FromResult(Of IReadOnlyList(Of FolderRow))(New FolderRow() {servedRow})
                             End Function
            Dim ctx As New ManagerPageContext With {
                .IsFixture = True,
                .ReadServerFeatures = Function() True,
                .ReadWorkerAvailable = Function() True,
                .Folders = folders,
                .PhoneCheck = New PhoneCodeAccessCheck(Function() True, Nothing) With {.FinishedOverride = True}
            }
            Dim page = DirectCast(PhonePage.Node(ctx).Content.Invoke(), SettingsPage)
            Dim createCode As KitCommand = FindCodeCreateCommand(page)
            Dim cmdCtx As New CommandContext(Array.Empty(Of String)(), Array.Empty(Of Object)(), New FixtureSession())

            Assert.False(createCode.CanRun.Invoke(cmdCtx))
            Assert.Equal(ShareServing.WaitText(), createCode.DisabledReason.Invoke(cmdCtx))

            Await ManagerPageContext.RefreshPhoneCoreAsync(ctx, Function() False, CancellationToken.None)

            Assert.True(folders.StatusRead)
            Assert.True(ctx.ServerRuns)
            Assert.True(ctx.Folders.AnyServed)
            Assert.True(createCode.CanRun.Invoke(cmdCtx))
            Assert.Null(createCode.DisabledReason.Invoke(cmdCtx))

            Dim gateOffReloaded As Boolean = False
            Dim gateOffFolders As New FolderPageSource With {
                .Reload = Function(ct)
                              gateOffReloaded = True
                              Return Task.FromResult(Of IReadOnlyList(Of FolderRow))(Array.Empty(Of FolderRow)())
                          End Function
            }
            Dim gateOffCtx As New ManagerPageContext With {
                .IsFixture = True,
                .ReadServerFeatures = Function() False,
                .ReadWorkerAvailable = Function() True,
                .Folders = gateOffFolders,
                .PhoneCheck = New PhoneCodeAccessCheck(Function() True, Nothing) With {.FinishedOverride = True}
            }
            Await ManagerPageContext.RefreshPhoneCoreAsync(gateOffCtx, Function() False, CancellationToken.None)
            Assert.False(gateOffReloaded)
        End Using
    End Function

    <Fact>
    Public Sub Phone_code_create_disabled_reason_explains_each_blocked_state()
        Using SceneLanguage.Apply("ru")
            Dim cmdCtx As New CommandContext(Array.Empty(Of String)(), Array.Empty(Of Object)(), New FixtureSession())
            Dim servedRow As New FolderRow With {.HostPath = "D:\Photos", .Name = "Photos", .Served = True}

            Dim noFoldersCtx As New ManagerPageContext With {
                .IsFixture = True,
                .Folders = New FolderPageSource With {.StatusRead = True, .Status = New WorkerStatus With {.Running = True}},
                .PhoneCheck = New PhoneCodeAccessCheck(Function() True, Nothing) With {.FinishedOverride = True}
            }
            Dim noFoldersCmd = FindCodeCreateCommand(DirectCast(PhonePage.Node(noFoldersCtx).Content.Invoke(), SettingsPage))
            Assert.False(noFoldersCmd.CanRun.Invoke(cmdCtx))
            Assert.Equal(Localization.T("Нет раздаваемых папок."), noFoldersCmd.DisabledReason.Invoke(cmdCtx))

            Dim stoppedCtx As New ManagerPageContext With {
                .IsFixture = True,
                .Folders = New FolderPageSource With {
                    .StatusRead = True,
                    .Status = New WorkerStatus With {.Running = False},
                    .Rows = New FolderRow() {servedRow}
                },
                .PhoneCheck = New PhoneCodeAccessCheck(Function() True, Nothing) With {.FinishedOverride = True}
            }
            Dim stoppedCmd = FindCodeCreateCommand(DirectCast(PhonePage.Node(stoppedCtx).Content.Invoke(), SettingsPage))
            Assert.False(stoppedCmd.CanRun.Invoke(cmdCtx))
            Assert.Equal(Localization.T("Раздача выключена"), stoppedCmd.DisabledReason.Invoke(cmdCtx))

            Dim checkUnfinishedCtx As New ManagerPageContext With {
                .IsFixture = True,
                .Folders = New FolderPageSource With {
                    .StatusRead = True,
                    .Status = New WorkerStatus With {.Running = True},
                    .Rows = New FolderRow() {servedRow}
                },
                .PhoneCheck = New PhoneCodeAccessCheck(Function() True, Nothing) With {.FinishedOverride = False}
            }
            Dim checkUnfinishedCmd = FindCodeCreateCommand(DirectCast(PhonePage.Node(checkUnfinishedCtx).Content.Invoke(), SettingsPage))
            Assert.False(checkUnfinishedCmd.CanRun.Invoke(cmdCtx))
            Assert.Equal(Localization.T("Проверка доступа не завершена - код и файл не выдаются. Нажмите «Проверить доступ снова»."),
                         checkUnfinishedCmd.DisabledReason.Invoke(cmdCtx))
        End Using
    End Sub

    <Fact>
    Public Sub Phone_page_code_rows_follow_the_access_check_and_the_server_lan_limit()
        Using SceneLanguage.Apply("ru")
            Dim limited As Boolean = False
            Dim check As New PhoneCodeAccessCheck(Function() True, Nothing) With {.FinishedOverride = False}
            Dim ctx As New ManagerPageContext With {
                .IsFixture = True,
                .PhoneCheck = check,
                .PhoneCode = New PhoneCodeBuilder() With {.ServerLanOnly = Function() limited}
            }
            Dim rows = DirectCast(PhonePage.Node(ctx).Content.Invoke(), SettingsPage).Groups.
                Single(Function(g) g.Id = "code").Rows
            Dim qr = DirectCast(rows.Single(Function(r) r.Id = "phone.code.qr"), CustomValueSetting(Of QrCodeImage))
            Dim lan = DirectCast(rows.Single(Function(r) r.Id = "phone.code.lanonly"), BoolSetting)

            check.FinishedOverride = True   ' the check ends after the page is built
            qr.Read.Invoke()
            Assert.Equal(Localization.T("Код ещё не создан."), qr.Description)

            Assert.False(lan.Read.Invoke())
            Assert.True(lan.EnabledWhen.Invoke())
            limited = True
            Assert.True(lan.Read.Invoke())
            Assert.False(lan.EnabledWhen.Invoke())
        End Using
    End Sub

    Private Shared Function FindCodeCreateCommand(page As SettingsPage) As KitCommand
        Dim row = DirectCast(page.Groups.Single(Function(g) g.Id = "code").Rows.
            Single(Function(r) r.Id = "phone.code.create.row"), ActionSetting)
        Return row.Commands.Single(Function(item) item.Id = "phone.code.create")
    End Function

    <Fact>
    Public Sub Share_folder_ux_wording_and_phone_code_row_order_match_FMSWIN_1140()
        Using SceneLanguage.Apply("ru")
            Dim outsideDlg = FolderProposalDialog.Create("D:\Photos", fromViewer:=False)
            Assert.Equal(Tone.Warning, outsideDlg.Severity)
            Assert.Contains("Другая программа", outsideDlg.Message, StringComparison.Ordinal)
            Assert.True(outsideDlg.Answers.Single(Function(a) a.Id = "cancel").IsDefault)

            Dim viewerDlg = FolderProposalDialog.Create("D:\Photos", fromViewer:=True)
            Assert.Equal(Tone.Neutral, viewerDlg.Severity)
            Assert.Contains("Вы собираетесь открыть эту папку", viewerDlg.Message, StringComparison.Ordinal)
            Assert.True(viewerDlg.Answers.Single(Function(a) a.Id = "open").IsDefault)

            Dim ctx As New ManagerPageContext With {
                .IsFixture = True,
                .ReadServerFeatures = Function() True,
                .ReadWorkerAvailable = Function() True,
                .Folders = New FolderPageSource()
            }
            Dim foldersPage = DirectCast(FastMediaSorterCompanion.FoldersPage.Node(ctx).Content.Invoke(), ListPage)
            Dim emptyState = foldersPage.List.Empty.Invoke()
            Assert.Equal("Добавьте первую папку..", emptyState.Command.Caption)

            Dim removeDlg = FastMediaSorterCompanion.FoldersPage.RemoveQuestion(ctx, New FolderRow With {.HostPath = "D:\Photos"})
            Assert.Contains("Файлы в папке останутся на месте.", removeDlg.Detail, StringComparison.Ordinal)

            Dim phonePage = DirectCast(FastMediaSorterCompanion.PhonePage.Node(ctx).Content.Invoke(), SettingsPage)
            Dim codeGroup = phonePage.Groups.Single(Function(g) g.Id = "code")
            Dim ids = codeGroup.Rows.Select(Function(r) r.Id).ToList()
            Assert.True(ids.IndexOf("phone.code.create.row") < ids.IndexOf("phone.code.qr"))
            Dim qr = codeGroup.Rows.Single(Function(r) r.Id = "phone.code.qr")
            Assert.False(qr.VisibleWhen.Invoke())
        End Using
    End Sub

    <Fact>
    Public Async Function Disks_page_load_hydrates_worker_status_and_enables_add_command() As Task
        Using SceneLanguage.Apply("ru")
            Dim statusReads As Integer = 0
            Dim liveStatus As New WorkerStatus With {
                .Running = True,
                .BroadcastSupported = True,
                .Capabilities = New Dictionary(Of String, Boolean)(StringComparer.Ordinal) From {
                    {"disk-sharing", True},
                    {"disk-autostart", True}
                }
            }
            Dim ctx As New ManagerPageContext With {
                .IsFixture = True,
                .ReadServerFeatures = Function() True,
                .ReadWorkerAvailable = Function() True,
                .ReadWorkerStatus = Function(ct)
                                        statusReads += 1
                                        Return Task.FromResult(liveStatus)
                                    End Function,
                .Disks = New DiskListSource(
                    Function() Task.FromResult(New WorkerResponse With {.Ok = True, .SchemaVersion = 2, .Disks = New List(Of SharedDisk)()}),
                    Sub(d)
                    End Sub)
            }
            Dim disksNode As PageNode = DisksPage.Node(ctx)
            Dim broadcastsNode As PageNode = BroadcastsPage.Node(ctx)
            Dim page = DirectCast(disksNode.Content.Invoke(), ListPage)
            Dim listSpec = DirectCast(page.List, ListSpec(Of SharedDisk))
            Dim addCmd As KitCommand = listSpec.Commands.Single(Function(c) c.Id = "disks.add")
            Dim cmdCtx As New CommandContext(Array.Empty(Of String)(), Array.Empty(Of Object)(), New FixtureSession())

            Assert.Equal(PartState.Broken, disksNode.Availability.Invoke().State)
            Assert.Equal(PartState.Absent, broadcastsNode.Availability.Invoke().State)
            Assert.False(addCmd.CanRun.Invoke(cmdCtx))

            Await listSpec.Load.Invoke(CancellationToken.None)

            Assert.Equal(1, statusReads)
            Assert.True(ctx.DiskSharingSupported())
            Assert.True(ctx.DiskSharingSupported("disk-autostart"))
            Assert.Equal(PartState.Ready, disksNode.Availability.Invoke().State)
            Assert.Equal(PartState.Ready, broadcastsNode.Availability.Invoke().State)
            Assert.True(addCmd.CanRun.Invoke(cmdCtx))

            Dim gateOffReads As Integer = 0
            Dim gateOffCtx As New ManagerPageContext With {
                .IsFixture = True,
                .ReadServerFeatures = Function() False,
                .ReadWorkerAvailable = Function() True,
                .ReadWorkerStatus = Function(ct)
                                        gateOffReads += 1
                                        Return Task.FromResult(liveStatus)
                                    End Function
            }
            Await gateOffCtx.EnsureWorkerStatusAsync(CancellationToken.None)
            Assert.Equal(0, gateOffReads)
        End Using
    End Function

    <Fact>
    Public Async Function Help_and_network_refresh_hydrate_status_and_landing_classifier_covers_w1_pages() As Task
        Using SceneLanguage.Apply("ru")
            Dim liveStatus As New WorkerStatus With {.Running = True, .BroadcastSupported = True}
            Dim helpReads As Integer = 0
            Dim helpCtx As New ManagerPageContext With {
                .IsFixture = True,
                .ReadServerFeatures = Function() True,
                .ReadWorkerAvailable = Function() True,
                .ReadWorkerStatus = Function(ct)
                                        helpReads += 1
                                        Return Task.FromResult(liveStatus)
                                    End Function
            }
            Dim helpPageSpec = DirectCast(HelpPage.Node(helpCtx).Content.Invoke(), SettingsPage)
            Dim routerRow As SettingBase = helpPageSpec.Groups.SelectMany(Function(g) g.Rows).
                Single(Function(r) r.Id = "routerGuide")

            Assert.False(routerRow.EnabledWhen.Invoke())
            Assert.Equal(PartState.Absent, BroadcastsPage.Node(helpCtx).Availability.Invoke().State)

            Await helpPageSpec.Refresh.Invoke(CancellationToken.None)

            Assert.Equal(1, helpReads)
            Assert.True(routerRow.EnabledWhen.Invoke())
            Assert.Equal(PartState.Ready, BroadcastsPage.Node(helpCtx).Availability.Invoke().State)

            Dim netReads As Integer = 0
            Dim netCtx As New ManagerPageContext With {
                .IsFixture = True,
                .ReadServerFeatures = Function() True,
                .ReadWorkerAvailable = Function() True,
                .ReadWorkerStatus = Function(ct)
                                        netReads += 1
                                        Return Task.FromResult(liveStatus)
                                    End Function
            }
            Dim netPageSpec = DirectCast(NetworkPage.Node(netCtx).Content.Invoke(), SettingsPage)
            Await netPageSpec.Refresh.Invoke(CancellationToken.None)
            Assert.Equal(1, netReads)
            Assert.Same(liveStatus, netCtx.LastStatus)

            Assert.True(TrayContext.NeedsWorkerStatusForLanding(New LandingRequest(LandingIntent.Page, LandingSource.Verb) With {.PageId = "disks"}))
            Assert.True(TrayContext.NeedsWorkerStatusForLanding(New LandingRequest(LandingIntent.Page, LandingSource.Verb) With {.PageId = "broadcasts"}))
            Assert.True(TrayContext.NeedsWorkerStatusForLanding(New LandingRequest(LandingIntent.Broadcasts, LandingSource.Tray)))
            Assert.True(TrayContext.NeedsWorkerStatusForLanding(New LandingRequest(LandingIntent.BroadcastPath, LandingSource.Marker) With {.Path = "D:\Clip.mp4"}))
            Assert.False(TrayContext.NeedsWorkerStatusForLanding(New LandingRequest(LandingIntent.Page, LandingSource.Verb) With {.PageId = "scheduled"}))
            Assert.False(TrayContext.NeedsWorkerStatusForLanding(New LandingRequest(LandingIntent.Page, LandingSource.Verb) With {.PageId = "exchange"}))
            Assert.False(TrayContext.NeedsWorkerStatusForLanding(New LandingRequest(LandingIntent.PlainStart, LandingSource.ColdStart) With {.Silent = True}))
            Assert.False(TrayContext.NeedsWorkerStatusForLanding(New LandingRequest(LandingIntent.NoWindow, LandingSource.ColdStart)))
        End Using
    End Function

End Class
