Option Strict On

Imports System.Threading.Tasks
Imports Sza.UiKit.Model
Imports Xunit

<Trait("Kind", "UiKit")>
Public NotInheritable Class ModelBaseFacts

    <Fact>
    Public Sub Availability_ready_and_absent_are_singletons_without_reason()
        Assert.Same(Availability.Ready, Availability.Ready)
        Assert.Same(Availability.Absent, Availability.Absent)
        Assert.Equal(PartState.Ready, Availability.Ready.State)
        Assert.Equal(PartState.Absent, Availability.Absent.State)
        Assert.Null(Availability.Ready.Reason)
        Assert.Null(Availability.Absent.Reason)
        Assert.Null(Availability.Ready.Repair)
        Assert.Null(Availability.Absent.Repair)
    End Sub

    <Fact>
    Public Sub Availability_off_broken_restricted_carry_state_and_require_reason()
        Dim cmd As New KitCommand("turn-on", "Turn on", Function(c) Task.CompletedTask)
        Dim offState As Availability = Availability.Off("Switched off", cmd)
        Assert.Equal(PartState.Off, offState.State)
        Assert.Equal("Switched off", offState.Reason)
        Assert.Same(cmd, offState.Repair)

        Dim brokenState As Availability = Availability.Broken("Port busy", cmd)
        Assert.Equal(PartState.Broken, brokenState.State)
        Assert.Equal("Port busy", brokenState.Reason)
        Assert.Same(cmd, brokenState.Repair)

        Dim restrictedState As Availability = Availability.Restricted("Blocked by policy")
        Assert.Equal(PartState.Restricted, restrictedState.State)
        Assert.Equal("Blocked by policy", restrictedState.Reason)
        Assert.Null(restrictedState.Repair)

        Assert.Throws(Of ArgumentException)(Function() Availability.Off("", cmd))
        Assert.Throws(Of ArgumentException)(Function() Availability.Off(Nothing, cmd))
        Assert.Throws(Of ArgumentException)(Function() Availability.Broken("", cmd))
        Assert.Throws(Of ArgumentException)(Function() Availability.Restricted(""))
    End Sub

    <Fact>
    Public Sub NavTree_single_holds_one_section_with_the_page()
        Dim page As New PageNode("video", "Video", "media.video")
        Assert.Null(page.HelpId)
        Assert.Null(page.Children)

        Dim tree As NavTree = NavTree.Single(page)
        Assert.NotNull(tree.Sections)
        Assert.Single(tree.Sections)
        Assert.Equal("", tree.Sections(0).Id)
        Assert.Equal("", tree.Sections(0).Caption)
        Assert.Single(tree.Sections(0).Entries)
        Assert.Same(page, tree.Sections(0).Entries(0))
    End Sub

    <Fact>
    Public Sub All_base_model_types_are_public_in_model_namespace()
        Dim expected As Type() = {
            GetType(Tone),
            GetType(PartState),
            GetType(Availability),
            GetType(NavTree),
            GetType(NavSection),
            GetType(NavEntry),
            GetType(PageNode),
            GetType(JumpNode),
            GetType(PageContent),
            GetType(SettingsPage),
            GetType(ListPageView),
            GetType(ListPage),
            GetType(CustomPage)
        }
        For Each t As Type In expected
            Assert.True(t.IsPublic, t.FullName & " must be Public")
            Assert.Equal("Sza.UiKit.Model", t.Namespace)
        Next
    End Sub

End Class
