Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Linq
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
    Public Async Function Outside_access_opens_the_old_dialog_while_the_publishing_page_is_not_declared() As Task
        Using SceneLanguage.Apply("ru")
            Dim ctx As ManagerPageContext = ManagerFixture.Context("default")
            Dim declared As Boolean = ManagerUiCatalog.HasShareMainPage(ctx, "exchange-publishing")
            Dim opened As New List(Of String)()
            ctx.OpenOldOutsideAccess = Sub(owner, row) opened.Add(row.Name)
            Assert.Equal(Availability.Ready, ctx.PublishingAvailability())

            Dim session As New FixtureSession()
            Await ctx.OpenOutsideAccessAsync(session, New FolderRow With {.Name = "Photos", .HostPath = "C:\Photos"})

            If declared Then
                Assert.Equal("exchange-publishing", session.Navigations.Single().PageId)
            Else
                Assert.Equal({"Photos"}, opened.ToArray())
                Assert.Empty(session.Navigations)
            End If
        End Using
    End Function

    <Fact>
    Public Async Function The_scheduled_window_opens_the_share_manager_the_trays_way() As Task
        Using SceneLanguage.Apply("ru")
            Dim command As KitCommand = ScheduledPage.Build(ManagerFixture.Context("default")).Commands.
                Single(Function(item) item.Id = "managerSchedOpenShare")
            Dim session As New FixtureSession()
            Dim calls As Integer = 0
            ScheduledPage.OpenShareManager = Sub() calls += 1
            Try
                Await command.Run.Invoke(New CommandContext(Array.Empty(Of String)(), Array.Empty(Of Object)(), session))
            Finally
                ScheduledPage.OpenShareManager = Nothing
            End Try
            Assert.Equal(1, calls)
            Assert.Empty(session.Windows)
        End Using
    End Function

End Class
