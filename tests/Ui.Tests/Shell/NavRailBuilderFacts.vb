Option Strict On

Imports System.Linq
Imports System.Windows
Imports Sza.UiKit.Model
Imports Sza.UiKit.Shell
Imports Ui.Tests.Fixtures
Imports Xunit

<Trait("Kind", "UiKit")>
<Collection("UiSerial")>
Public NotInheritable Class NavRailBuilderFacts

    Private Shared Function DrawnSignatureIds(rows As IReadOnlyList(Of NavRailRow)) As String()
        Return rows.Select(Function(r) If(r.Kind = RailRowKind.Heading, "#" & r.Id, r.Id)).ToArray()
    End Function

    <Fact>
    Public Sub AllParts()
        ShellSample.Reset()
        Dim parts = New ShellFixtureParts("all", {"sharing", "scheduling", "exchange-server"})
        Dim rows = NavRailBuilder.Build(ShellSample.Tree(), parts, New ShellFixtureStrings(), ShellSample.Catalog())
        Assert.Equal({"#work", "overview", "folders", "folders-smb", "folders-sftp", "#service", "live", "scheduled", "server", "about"},
                     DrawnSignatureIds(rows))
    End Sub

    <Fact>
    Public Sub SchedulingOnly()
        ShellSample.Reset()
        Dim parts = New ShellFixtureParts("sched", {"scheduling"})
        Dim rows = NavRailBuilder.Build(ShellSample.Tree(), parts, New ShellFixtureStrings(), ShellSample.Catalog())
        Assert.Equal({"#work", "overview", "#service", "scheduled", "about"}, DrawnSignatureIds(rows))
    End Sub

    <Fact>
    Public Sub NoParts()
        ShellSample.Reset()
        Dim parts = New ShellFixtureParts("none", Array.Empty(Of String)())
        Dim rows = NavRailBuilder.Build(ShellSample.Tree(), parts, New ShellFixtureStrings(), ShellSample.Catalog())
        Assert.Equal({"#work", "overview", "about"}, DrawnSignatureIds(rows))
    End Sub

    <Fact>
    Public Sub AbsentParent_HidesChildren()
        ShellSample.Reset()
        ShellSample.FoldersState = Availability.Absent
        Dim parts = New ShellFixtureParts("all", {"sharing", "scheduling", "exchange-server"})
        Dim rows = NavRailBuilder.Build(ShellSample.Tree(), parts, New ShellFixtureStrings(), ShellSample.Catalog())
        Dim ids = DrawnSignatureIds(rows)
        Assert.DoesNotContain("folders", ids)
        Assert.DoesNotContain("folders-smb", ids)
        Assert.DoesNotContain("folders-sftp", ids)
        ShellSample.Reset()
    End Sub

    <Fact>
    Public Sub Broken_CarriesMarkAndReason()
        ShellSample.Reset()
        Dim tree = ShellSample.Tree()
        Dim live = tree.Sections(1).Entries(0)
        live.Availability = Function() Availability.Broken("r", Nothing)
        Dim parts = New ShellFixtureParts("all", {"sharing", "scheduling", "exchange-server"})
        Dim rows = NavRailBuilder.Build(tree, parts, New ShellFixtureStrings(), ShellSample.Catalog())
        Dim row = rows.First(Function(r) r.Id = "live")
        Assert.Equal("status.error", row.MarkGlyph)
        Assert.Equal("r", row.Reason)
    End Sub

    <Fact>
    Public Sub Restricted_CarriesLock()
        ShellSample.Reset()
        ShellSample.FoldersState = Availability.Restricted("locked")
        Dim parts = New ShellFixtureParts("all", {"sharing", "scheduling", "exchange-server"})
        Dim rows = NavRailBuilder.Build(ShellSample.Tree(), parts, New ShellFixtureStrings(), ShellSample.Catalog())
        Dim row = rows.First(Function(r) r.Id = "folders")
        Assert.Equal("status.locked", row.MarkGlyph)
        ShellSample.Reset()
    End Sub

    <Fact>
    Public Sub Off_DrawsAsReady()
        ShellSample.Reset()
        ShellSample.FoldersState = Availability.Off("off", Nothing)
        Dim parts = New ShellFixtureParts("all", {"sharing", "scheduling", "exchange-server"})
        Dim rows = NavRailBuilder.Build(ShellSample.Tree(), parts, New ShellFixtureStrings(), ShellSample.Catalog())
        Dim row = rows.First(Function(r) r.Id = "folders")
        Assert.Null(row.MarkGlyph)
        ShellSample.Reset()
    End Sub

    <Fact>
    Public Sub Jump_DrawsTheOpenWindowGlyphOnTheLeftAndNoMark()
        ShellSample.Reset()
        Dim tree = ShellSample.Tree()
        Dim sched = tree.Sections(1).Entries(1)
        sched.Availability = Function() Availability.Broken("err", Nothing)
        Dim parts = New ShellFixtureParts("all", {"sharing", "scheduling", "exchange-server"})
        Dim rows = NavRailBuilder.Build(tree, parts, New ShellFixtureStrings(), ShellSample.Catalog())
        Dim row = rows.First(Function(r) r.Id = "scheduled")
        ' A jump row is a button: the "opens a window" glyph stands left of the text, nothing on the right edge.
        Assert.Equal("nav.open-external", row.Glyph)
        Assert.Null(row.MarkGlyph)
        Assert.Equal(PartState.Ready, row.State)
    End Sub

    <Fact>
    Public Sub EmptyBadge_IsNoBadge()
        ShellSample.Reset()
        ShellSample.LiveBadge = ""
        Dim parts = New ShellFixtureParts("all", {"sharing", "scheduling", "exchange-server"})
        Dim rows = NavRailBuilder.Build(ShellSample.Tree(), parts, New ShellFixtureStrings(), ShellSample.Catalog())
        Assert.Null(rows.First(Function(r) r.Id = "live").Badge)
        ShellSample.Reset()
    End Sub

    <Fact>
    Public Sub ThrowingBadge_IsNoBadge()
        ShellSample.Reset()
        Dim tree = ShellSample.Tree()
        tree.Sections(1).Entries(0).Badge = Function()
                                                Throw New InvalidOperationException("boom")
                                            End Function
        Dim parts = New ShellFixtureParts("all", {"sharing", "scheduling", "exchange-server"})
        Dim rows = NavRailBuilder.Build(tree, parts, New ShellFixtureStrings(), ShellSample.Catalog())
        Assert.Null(rows.First(Function(r) r.Id = "live").Badge)
    End Sub

    <Fact>
    Public Sub EveryRowHasAGlyph()
        ShellSample.Reset()
        Dim parts = New ShellFixtureParts("all", {"sharing", "scheduling", "exchange-server"})
        Dim rows = NavRailBuilder.Build(ShellSample.Tree(), parts, New ShellFixtureStrings(), ShellSample.Catalog())
        For Each r As NavRailRow In rows
            If r.Kind <> RailRowKind.Heading Then
                Assert.False(String.IsNullOrWhiteSpace(r.Glyph), "Missing glyph on " & r.Id)
            End If
        Next
    End Sub

    <Fact>
    Public Sub SameRows_IgnoresIsOpen()
        ShellSample.Reset()
        Dim parts = New ShellFixtureParts("all", {"sharing", "scheduling", "exchange-server"})
        Dim a = NavRailBuilder.Build(ShellSample.Tree(), parts, New ShellFixtureStrings(), ShellSample.Catalog())
        Dim b = NavRailBuilder.Build(ShellSample.Tree(), parts, New ShellFixtureStrings(), ShellSample.Catalog())
        a.First(Function(r) r.Id = "overview").IsOpen = True
        Assert.True(NavRailBuilder.SameRows(a, b))
    End Sub

    <Fact>
    Public Sub Width_WidensToCaption()
        Sta.Run(
            Sub()
                Dim host As New ShellFixtureHost()
                Dim longCaption As String = New String("W"c, 40)
                Dim tree As New NavTree With {
                    .Sections = New NavSection() {
                        New NavSection("s", "S") With {
                            .Entries = New NavEntry() {New PageNode("p1", longCaption, "app.info")}
                        }
                    }
                }
                Dim spec As New WindowSpec("wide-rail", Function() "Wide", Function() tree)
                KitApp.EnsureForTest(host, New KitCatalog("test", New WindowSpec() {spec}, Array.Empty(Of DialogScene)()))
                Dim w As New KitWindow(spec, host)
                Assert.True(w.View.RailWidth > 216.0 AndAlso w.View.RailWidth <= 320.0,
                            $"Expected RailWidth in (216, 320], actual {w.View.RailWidth}")
            End Sub)
    End Sub

    <Fact>
    Public Sub NamedSection_IndentsEntries_UnnamedSectionDoesNot()
        ShellSample.Reset()
        Dim parts = New ShellFixtureParts("all", {"sharing", "scheduling", "exchange-server"})
        Dim rows = NavRailBuilder.Build(ShellSample.Tree(), parts, New ShellFixtureStrings(), ShellSample.Catalog())
        Assert.True(rows.First(Function(r) r.Id = "overview").IsIndented)
        Assert.True(rows.First(Function(r) r.Id = "folders").IsIndented)
        Assert.True(rows.First(Function(r) r.Id = "folders-smb").IsIndented)
        Assert.True(rows.First(Function(r) r.Id = "scheduled").IsIndented)
        Assert.False(rows.First(Function(r) r.Id = "about").IsIndented)
    End Sub

    <Fact>
    Public Sub CollapsedSection_HidesEntries_And_ExpandAllIncludesThem()
        ShellSample.Reset()
        Dim parts = New ShellFixtureParts("all", {"sharing", "scheduling", "exchange-server"})
        Dim tree = ShellSample.Tree()
        Dim collapsed = NavRailBuilder.Build(tree, parts, New ShellFixtureStrings(), ShellSample.Catalog(),
                                             Function(secId) If(secId = "work", CType(False, Boolean?), Nothing))
        Assert.Equal({"#work", "#service", "live", "scheduled", "server", "about"}, DrawnSignatureIds(collapsed))
        Assert.False(collapsed.First(Function(r) r.Id = "work").IsExpanded)

        Dim expanded = NavRailBuilder.Build(tree, parts, New ShellFixtureStrings(), ShellSample.Catalog(),
                                            Function(secId) If(secId = "work", CType(False, Boolean?), Nothing),
                                            expandAll:=True)
        Assert.Equal({"#work", "overview", "folders", "folders-smb", "folders-sftp", "#service", "live", "scheduled", "server", "about"},
                     DrawnSignatureIds(expanded))
        Assert.True(expanded.First(Function(r) r.Id = "work").IsExpanded)
    End Sub

    <Fact>
    Public Sub SectionIdOfPage_ReturnsOwningSection()
        ShellSample.Reset()
        Dim tree = ShellSample.Tree()
        Assert.Equal("work", NavRailBuilder.SectionIdOfPage(tree, "folders-smb"))
        Assert.Equal("more", NavRailBuilder.SectionIdOfPage(tree, "about"))
        Assert.Null(NavRailBuilder.SectionIdOfPage(tree, "missing"))
    End Sub

End Class
