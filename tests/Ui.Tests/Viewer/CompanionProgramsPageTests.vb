Option Strict On

Imports System
Imports System.Collections.Generic
Imports System.Linq
Imports System.Threading.Tasks
Imports fmsl
Imports Sza.UiKit.Model
Imports Ui.Tests.Fixtures
Imports Xunit

' FMSWIN-0521: the `companion-programs` page of the `settings` window.
<Trait("Kind", "UiKit")>
<Collection("ViewerProcessState")>
Public NotInheritable Class CompanionProgramsPageTests
    Implements IDisposable

    Private ReadOnly _openLink As Func(Of String, CommandResult) = CompanionProgramsPage.OpenLink

    Public Sub Dispose() Implements IDisposable.Dispose
        CompanionProgramsPage.OpenLink = _openLink
    End Sub

    Private Shared Function RowOf(page As SettingsPage, id As String) As ActionSetting
        Return page.Groups.SelectMany(Function(g) g.Rows).OfType(Of ActionSetting)().First(Function(r) r.Id = id)
    End Function

    Private Shared Function IdsOf(page As SettingsPage, groupId As String) As String()
        Return page.Groups.First(Function(g) g.Id = groupId).Rows.Select(Function(r) r.Id).ToArray()
    End Function

    Private Shared Function Context(session As FixtureSession) As CommandContext
        Return New CommandContext(Nothing, Nothing, session)
    End Function

    <Fact>
    Public Sub Node_Groups_And_Rows_Follow_Plan()
        Dim fixture As New ViewerFixture()
        Dim node As PageNode = CompanionProgramsPage.Node(fixture.Context())
        Assert.Equal("companion-programs", node.Id)
        Assert.Equal("content.apps", node.Glyph)
        Assert.Equal("settings.companion-programs", node.HelpId)

        Dim page As SettingsPage = CType(node.Content.Invoke(), SettingsPage)
        Assert.Null(page.Refresh)
        Assert.Equal(New String() {"components", "family"}, page.Groups.Select(Function(g) g.Id).ToArray())
        Assert.Equal(New String() {"comp_share_manager", "comp_scheduled", "comp_exchange_server"}, IdsOf(page, "components"))
        Assert.Equal(New String() {"family_fms_android", "family_fms_web", "family_cyrflip", "family_doc_html", "family_filedo"}, IdsOf(page, "family"))
        Assert.All(page.Groups, Sub(g) Assert.True(g.Rows.Length >= 3))
    End Sub

    <Fact>
    Public Sub Component_Launch_Buttons_Show_When_Installed_And_Hide_When_Absent()
        Dim fixture As New ViewerFixture()
        Dim page As SettingsPage = CompanionProgramsPage.Build(fixture.Context())

        Assert.Equal(Availability.Ready, RowOf(page, "comp_share_manager").Commands(0).Availability.Invoke())
        Assert.Equal(Availability.Ready, RowOf(page, "comp_scheduled").Commands(0).Availability.Invoke())
        Assert.Equal(Availability.Ready, RowOf(page, "comp_exchange_server").Commands(0).Availability.Invoke())

        fixture.SettingsHost.ExchangeServerInstalled = False
        Assert.Equal(Availability.Ready, RowOf(page, "comp_share_manager").Commands(0).Availability.Invoke())
        Assert.Equal(Availability.Ready, RowOf(page, "comp_scheduled").Commands(0).Availability.Invoke())
        Assert.Equal(Availability.Absent, RowOf(page, "comp_exchange_server").Commands(0).Availability.Invoke())

        fixture.SettingsHost.SharingInstalled = False
        Assert.Equal(Availability.Ready, RowOf(page, "comp_share_manager").Commands(0).Availability.Invoke())
        Assert.Equal(Availability.Ready, RowOf(page, "comp_scheduled").Commands(0).Availability.Invoke())

        fixture.SettingsHost.SchedulingInstalled = False
        Assert.Equal(Availability.Absent, RowOf(page, "comp_share_manager").Commands(0).Availability.Invoke())
        Assert.Equal(Availability.Absent, RowOf(page, "comp_scheduled").Commands(0).Availability.Invoke())

        fixture.SettingsHost.ShareInstalled = False
        fixture.SettingsHost.SharingInstalled = True
        fixture.SettingsHost.SchedulingInstalled = True
        fixture.SettingsHost.ExchangeServerInstalled = True
        Assert.Equal(Availability.Absent, RowOf(page, "comp_share_manager").Commands(0).Availability.Invoke())
        Assert.Equal(Availability.Absent, RowOf(page, "comp_scheduled").Commands(0).Availability.Invoke())
        Assert.Equal(Availability.Absent, RowOf(page, "comp_exchange_server").Commands(0).Availability.Invoke())
    End Sub

    <Fact>
    Public Async Function Component_Commands_Route_Through_Host() As Task
        Dim fixture As New ViewerFixture()
        Dim page As SettingsPage = CompanionProgramsPage.Build(fixture.Context())
        Dim ctx As CommandContext = Context(New FixtureSession())

        Await RowOf(page, "comp_share_manager").Commands(0).Run.Invoke(ctx)
        Await RowOf(page, "comp_scheduled").Commands(0).Run.Invoke(ctx)
        Await RowOf(page, "comp_exchange_server").Commands(0).Run.Invoke(ctx)

        Assert.Equal(New String() {"OpenShareManagerWindow", "OpenScheduledOperationsWindow", "OpenExchangeServerWindow"},
                     fixture.SettingsHost.Calls.ToArray())
    End Function

    <Fact>
    Public Async Function Family_Links_Open_Canonical_Urls_And_Report_Failure() As Task
        Dim opened As New List(Of String)()
        CompanionProgramsPage.OpenLink = Function(address)
                                             opened.Add(address)
                                             Return Nothing
                                         End Function
        Dim fixture As New ViewerFixture()
        Dim page As SettingsPage = CompanionProgramsPage.Build(fixture.Context())
        Dim session As New FixtureSession()

        For Each id As String In {"family_fms_android", "family_fms_web", "family_cyrflip", "family_doc_html", "family_filedo"}
            Await RowOf(page, id).Commands(0).Run.Invoke(Context(session))
        Next

        Assert.Equal(New String() {
            AboutLinks.Address("family_fms_android"),
            AboutLinks.Address("family_fms_web"),
            AboutLinks.Address("family_cyrflip"),
            AboutLinks.Address("family_doc_html"),
            AboutLinks.Address("family_filedo")}, opened.ToArray())
        Assert.Empty(session.Notices)

        CompanionProgramsPage.OpenLink = Function(address) CommandResult.Warning("failed: " & address)
        Await RowOf(page, "family_filedo").Commands(0).Run.Invoke(Context(session))
        Assert.Equal(Tone.Warning, session.Notices.Single().Tone)
    End Function

    <Fact>
    Public Sub Visible_Text_Has_No_Lite_And_Exchange_Server_Has_No_Download_Cta()
        Dim fixture As New ViewerFixture()
        Dim page As SettingsPage = CompanionProgramsPage.Build(fixture.Context())
        Dim exchangeRow As ActionSetting = RowOf(page, "comp_exchange_server")
        Assert.DoesNotContain("download", exchangeRow.Description, StringComparison.OrdinalIgnoreCase)
        Assert.DoesNotContain("install", exchangeRow.Description, StringComparison.OrdinalIgnoreCase)
        Assert.DoesNotContain("скача", exchangeRow.Description, StringComparison.OrdinalIgnoreCase)
        Assert.DoesNotContain("установ", exchangeRow.Description, StringComparison.OrdinalIgnoreCase)
        For Each row As SettingBase In page.Groups.SelectMany(Function(g) g.Rows)
            Assert.DoesNotContain("Lite", If(row.Caption, ""), StringComparison.OrdinalIgnoreCase)
            Assert.DoesNotContain("Lite", If(row.Description, ""), StringComparison.OrdinalIgnoreCase)
        Next
    End Sub

End Class
