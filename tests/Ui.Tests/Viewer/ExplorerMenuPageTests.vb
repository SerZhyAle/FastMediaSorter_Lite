Option Strict On

Imports System.Linq
Imports fmsl
Imports Sza.UiKit.Model
Imports Ui.Tests.Fixtures
Imports Xunit

' FMSWIN-0518: page `explorer-menu` of the window `settings`.
<Trait("Kind", "UiModel")>
Public NotInheritable Class ExplorerMenuPageTests

    Private Shared Function BuildPage(fixture As ViewerFixture) As SettingsPage
        Return CType(ExplorerMenuPage.Node(fixture.Context()).Content.Invoke(), SettingsPage)
    End Function

    Private Shared Function RowOf(page As SettingsPage, id As String) As SettingBase
        Return page.Groups.SelectMany(Function(g) g.Rows).First(Function(r) r.Id = id)
    End Function

    <Fact>
    Public Sub Node_HasExpectedIdentityGlyphAndHelp()
        Dim node As PageNode = ExplorerMenuPage.Node(New ViewerFixture().Context())
        Assert.Equal("explorer-menu", node.Id)
        Assert.Equal("action.send-to", node.Glyph)
        Assert.Equal("settings.explorer-menu", node.HelpId)
        Assert.False(String.IsNullOrWhiteSpace(node.Purpose))
    End Sub

    <Fact>
    Public Sub Groups_EachHaveAtLeastThreeVisibleRows_AndPackagedDisablesMasterToggle()
        Dim fixture As New ViewerFixture()
        fixture.SettingsHost.ShareInstalled = False
        fixture.SettingsHost.SharingInstalled = False
        fixture.SettingsHost.SchedulingInstalled = False
        fixture.SettingsHost.PackagedApp = True

        Dim page As SettingsPage = BuildPage(fixture)
        Assert.Equal(New String() {"integration", "file_operations", "folder_operations"},
                     page.Groups.Select(Function(g) g.Id).ToArray())
        Assert.All(page.Groups, Sub(g) Assert.True(g.Rows.Length >= 3))

        Dim enabledRow As BoolSetting = DirectCast(RowOf(page, "explorer_menu_enabled"), BoolSetting)
        Assert.False(enabledRow.EnabledWhen.Invoke())
        Dim statusRow As InfoSetting = DirectCast(RowOf(page, "explorer_menu_status"), InfoSetting)
        Assert.Contains("MSIX", statusRow.Value.Invoke())

        For Each restrictedId As String In {"explorer_menu_schedule_backup", "explorer_menu_schedule_operation",
                                            "explorer_menu_share_folder", "explorer_menu_broadcast"}
            Dim avail As Availability = RowOf(page, restrictedId).Availability.Invoke()
            Assert.Equal(PartState.Restricted, avail.State)
            Assert.False(String.IsNullOrWhiteSpace(avail.Reason))
        Next
    End Sub

    <Fact>
    Public Sub MasterToggleAndMaintenanceCommands_SyncAndRemoveThroughHost()
        Dim fixture As New ViewerFixture()
        Dim page As SettingsPage = BuildPage(fixture)

        Dim master As BoolSetting = DirectCast(RowOf(page, "explorer_menu_enabled"), BoolSetting)
        Assert.False(master.Read.Invoke())
        master.Write.Invoke(True)
        Assert.True(fixture.Preferences.ExplorerMenuEnabled)
        Assert.Contains("SyncExplorerContextMenu", fixture.SettingsHost.Calls)

        Dim session As New FixtureSession()
        Dim maintenance As ActionSetting = DirectCast(RowOf(page, "explorer_menu_maintenance"), ActionSetting)
        Dim removeCmd As KitCommand = maintenance.Commands.First(Function(c) c.Id = "explorer-menu-remove")
        removeCmd.Run.Invoke(New CommandContext(Array.Empty(Of String)(), Array.Empty(Of Object)(), session)).GetAwaiter().GetResult()

        Assert.False(fixture.Preferences.ExplorerMenuEnabled)
        Assert.Contains("RemoveExplorerContextMenu", fixture.SettingsHost.Calls)
    End Sub

End Class
