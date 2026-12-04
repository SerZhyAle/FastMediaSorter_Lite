Option Strict On

Imports System.Collections.Generic
Imports System.Linq
Imports fmsl
Imports Sza.UiKit.Model
Imports Ui.Tests.Fixtures
Imports Xunit

' FMSWIN-0393 30-B1: the resolver of a node id given on a command line (src/UiKitHost/KitDeepLink.vb, compiled into both
' programs; here the viewer's copy, fmsl.KitDeepLink). Trait Kind=UiModel: these facts walk declarations; none opens a
' window. The Share Manager facts of 30-A and the named installed sets of KIT 7.6 (fixture 05-B) join this file when
' those slices land.
<Trait("Kind", "UiModel")>
Public NotInheritable Class KitDeepLinkTests

    Private Shared ReadOnly AllParts As New ShellFixtureParts("all", {"exchange-account", "share", "scheduled", "exchange"})

    Private Shared Function ViewerCatalog() As KitCatalog
        Return ViewerUiCatalog.Catalog(New ViewerFixture().Context())
    End Function

    Private Shared Function SettingsEntries(catalog As KitCatalog) As IEnumerable(Of NavEntry)
        Dim tree As NavTree = catalog.Find(SettingsWindow.Id).Tree.Invoke()
        Dim list As New List(Of NavEntry)()
        For Each section As NavSection In tree.Sections
            For Each entry As NavEntry In If(section.Entries, Array.Empty(Of NavEntry)())
                list.Add(entry)
                Dim page As PageNode = TryCast(entry, PageNode)
                If page IsNot Nothing AndAlso page.Children IsNot Nothing Then list.AddRange(page.Children)
            Next
        Next
        Return list
    End Function

    ' --- the viewer's settings window -------------------------------------------------------------

    <Fact>
    Public Sub Viewer_every_settings_page_resolves_to_itself()
        Dim catalog As KitCatalog = ViewerCatalog()
        Dim entries As List(Of NavEntry) = SettingsEntries(catalog).ToList()
        Assert.NotEmpty(entries)
        For Each entry As NavEntry In entries
            Dim link As DeepLinkTarget = fmsl.KitDeepLink.Resolve(catalog, entry.Id, AllParts, windowId:=SettingsWindow.Id)
            Dim absent As Boolean = entry.Availability IsNot Nothing AndAlso entry.Availability.Invoke().State = PartState.Absent
            If absent Then
                Assert.Equal(DeepLinkOutcome.Absent, link.Outcome)
            Else
                Assert.Equal(DeepLinkOutcome.Found, link.Outcome)
                Assert.Equal(SettingsWindow.Id, link.Window.Id)
                Assert.Equal(entry.Id, link.PageId)
            End If
        Next
    End Sub

    <Fact>
    Public Sub Viewer_drawn_ids_are_what_resolves()
        Dim catalog As KitCatalog = ViewerCatalog()
        Dim ids As IReadOnlyList(Of String) = fmsl.KitDeepLink.DrawnPageIds(catalog, AllParts, SettingsWindow.Id)
        Assert.Contains("general", ids)
        Assert.Equal(ids.Count, ids.Distinct(StringComparer.OrdinalIgnoreCase).Count())
        For Each id As String In ids
            Assert.Equal(DeepLinkOutcome.Found, fmsl.KitDeepLink.Resolve(catalog, id, AllParts, windowId:=SettingsWindow.Id).Outcome)
        Next
        Dim upper As DeepLinkTarget = fmsl.KitDeepLink.Resolve(catalog, "GENERAL", AllParts, windowId:=SettingsWindow.Id)
        Assert.Equal(DeepLinkOutcome.Found, upper.Outcome)
        Assert.Equal("general", upper.PageId)
    End Sub

    <Fact>
    Public Sub Viewer_every_alias_lands_on_its_new_page_or_answers()
        Dim catalog As KitCatalog = ViewerCatalog()
        Dim drawn As IReadOnlyList(Of String) = fmsl.KitDeepLink.DrawnPageIds(catalog, AllParts, SettingsWindow.Id)
        For Each pair As KeyValuePair(Of String, String) In SettingsWindow.Aliases
            Dim parts As String() = pair.Value.Split("/"c)
            Dim link As DeepLinkTarget = fmsl.KitDeepLink.Resolve(catalog, pair.Key, AllParts, windowId:=SettingsWindow.Id)
            If drawn.Contains(parts(0), StringComparer.OrdinalIgnoreCase) Then
                Assert.Equal(DeepLinkOutcome.Found, link.Outcome)
                Assert.Equal(parts(0), link.PageId)
                Assert.Equal(If(parts.Length > 1, parts(1), Nothing), link.GroupId)
            Else
                ' the new page is not in the tree yet (its page slice has not landed): never a silent landing
                Assert.NotEqual(DeepLinkOutcome.Found, link.Outcome)
            End If
        Next
    End Sub

    <Fact>
    Public Sub An_unknown_id_is_unknown()
        Dim catalog As KitCatalog = ViewerCatalog()
        For Each id As String In {"nope", "", Nothing}
            Assert.Equal(DeepLinkOutcome.Unknown, fmsl.KitDeepLink.Resolve(catalog, id, AllParts, windowId:=SettingsWindow.Id).Outcome)
        Next
        Assert.Equal(DeepLinkOutcome.Unknown, fmsl.KitDeepLink.Resolve(catalog, "general", AllParts, windowId:="no-such-window").Outcome)
    End Sub

    ' --- the resolution order on a hand-made catalog (30-A declaration 2, steps 1-7) ----------------

    Private Shared Function Page(id As String, Optional part As String = Nothing,
                                 Optional state As Availability = Nothing, Optional children As PageNode() = Nothing) As PageNode
        Dim node As New PageNode(id, id, "app.settings") With {.Part = part, .Children = children}
        If state IsNot Nothing Then node.Availability = Function() state
        Return node
    End Function

    Private Shared Function Window(id As String, ParamArray entries As NavEntry()) As WindowSpec
        Return New WindowSpec(id, Function() id, Function() New NavTree With {
            .Sections = {New NavSection("main", "") With {.Entries = entries}}})
    End Function

    Private Shared Function SampleCatalog() As KitCatalog
        Dim main As WindowSpec = Window("main",
            Page("folders", part:="share"),
            Page("account", state:=Availability.Off("signed out", Nothing)),
            Page("server", state:=Availability.Absent, children:={Page("server-users")}),
            Page("parent", children:={Page("child", part:="share")}),
            New JumpNode("jump-scheduled", "Scheduled", "app.schedule", Nothing) With {.TargetWindow = "scheduled"})
        main.Aliases = New Dictionary(Of String, String)(StringComparer.Ordinal) From {
            {"old/group", "parent/new-group"}, {"old-page", "folders"}}
        Dim scheduled As WindowSpec = Window("scheduled",
            Page("list"),
            Page("history", part:="scheduled"),
            New JumpNode("jump-main", "Main", "app.home", Nothing) With {.TargetWindow = "main", .Part = "share"})
        Dim server As WindowSpec = Window("server",
            New JumpNode("jump-main", "Main", "app.home", Nothing) With {.TargetWindow = "main"})
        Return New KitCatalog("sample", {main, scheduled, server}, Array.Empty(Of DialogScene)())
    End Function

    <Fact>
    Public Sub A_part_that_is_not_installed_is_absent_and_off_is_drawn()
        Dim catalog As KitCatalog = SampleCatalog()
        Dim none As New ShellFixtureParts("none", Array.Empty(Of String)())
        Dim share As New ShellFixtureParts("sharing", {"share"})
        Assert.Equal(DeepLinkOutcome.Absent, fmsl.KitDeepLink.Resolve(catalog, "folders", none).Outcome)
        Assert.Equal(DeepLinkOutcome.Found, fmsl.KitDeepLink.Resolve(catalog, "folders", share).Outcome)
        Dim off As DeepLinkTarget = fmsl.KitDeepLink.Resolve(catalog, "account", none)
        Assert.Equal(DeepLinkOutcome.Found, off.Outcome)
        Assert.Equal("main", off.Window.Id)
        Assert.Equal(DeepLinkOutcome.Absent, fmsl.KitDeepLink.Resolve(catalog, "server", share).Outcome)
    End Sub

    <Fact>
    Public Sub A_child_page_is_found_and_is_absent_with_its_parent()
        Dim catalog As KitCatalog = SampleCatalog()
        Dim share As New ShellFixtureParts("sharing", {"share"})
        Assert.Equal(DeepLinkOutcome.Absent, fmsl.KitDeepLink.Resolve(catalog, "server-users", share).Outcome)
        Dim child As DeepLinkTarget = fmsl.KitDeepLink.Resolve(catalog, "child", share)
        Assert.Equal(DeepLinkOutcome.Found, child.Outcome)
        Assert.Equal("child", child.PageId)
        Assert.Equal(DeepLinkOutcome.Absent, fmsl.KitDeepLink.Resolve(catalog, "child", New ShellFixtureParts("none", Array.Empty(Of String)())).Outcome)
    End Sub

    <Fact>
    Public Sub A_jump_row_opens_its_window_on_the_first_page()
        Dim catalog As KitCatalog = SampleCatalog()
        Dim jump As DeepLinkTarget = fmsl.KitDeepLink.Resolve(catalog, "jump-scheduled", New ShellFixtureParts("none", Array.Empty(Of String)()))
        Assert.Equal(DeepLinkOutcome.Found, jump.Outcome)
        Assert.Equal("scheduled", jump.Window.Id)
        Assert.Null(jump.PageId)
    End Sub

    <Fact>
    Public Sub An_id_absent_in_one_window_is_found_in_the_next()
        Dim catalog As KitCatalog = SampleCatalog()
        ' jump-main is absent in "scheduled" without the share part and drawn in "server": both lead to "main"
        Dim link As DeepLinkTarget = fmsl.KitDeepLink.Resolve(catalog, "jump-main", New ShellFixtureParts("none", Array.Empty(Of String)()))
        Assert.Equal(DeepLinkOutcome.Found, link.Outcome)
        Assert.Equal("main", link.Window.Id)
        Dim ids As IReadOnlyList(Of String) = fmsl.KitDeepLink.DrawnPageIds(catalog, New ShellFixtureParts("none", Array.Empty(Of String)()))
        Assert.Equal(1, ids.Where(Function(i) i = "jump-main").Count())
        Assert.DoesNotContain("folders", ids)
        Assert.DoesNotContain("history", ids)
    End Sub

    <Fact>
    Public Sub A_page_of_another_window_is_unknown_when_the_window_is_named()
        Dim catalog As KitCatalog = SampleCatalog()
        Dim all As New ShellFixtureParts("all", {"share", "scheduled"})
        Assert.Equal(DeepLinkOutcome.Found, fmsl.KitDeepLink.Resolve(catalog, "list", all).Outcome)
        Assert.Equal(DeepLinkOutcome.Unknown, fmsl.KitDeepLink.Resolve(catalog, "list", all, windowId:="main").Outcome)
        Assert.Equal(DeepLinkOutcome.Found, fmsl.KitDeepLink.Resolve(catalog, "list", all, windowId:="scheduled").Outcome)
    End Sub

    <Fact>
    Public Sub A_retired_id_takes_one_hop_and_keeps_its_group()
        Dim catalog As KitCatalog = SampleCatalog()
        Dim share As New ShellFixtureParts("sharing", {"share"})
        Dim grouped As DeepLinkTarget = fmsl.KitDeepLink.Resolve(catalog, "OLD/Group", share)
        Assert.Equal(DeepLinkOutcome.Found, grouped.Outcome)
        Assert.Equal("parent", grouped.PageId)
        Assert.Equal("new-group", grouped.GroupId)
        Dim plain As DeepLinkTarget = fmsl.KitDeepLink.Resolve(catalog, "old-page", share)
        Assert.Equal("folders", plain.PageId)
        Assert.Null(plain.GroupId)
        Assert.Equal(DeepLinkOutcome.Absent, fmsl.KitDeepLink.Resolve(catalog, "old-page", New ShellFixtureParts("none", Array.Empty(Of String)())).Outcome)
    End Sub

End Class
