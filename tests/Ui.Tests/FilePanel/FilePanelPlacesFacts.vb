Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks
Imports Sza.UiKit.Model
Imports fmsl
Imports Ui.Tests.Fixtures
Imports Xunit

Namespace FilePanel

    <Collection("UiSerial")>
    Public Class FilePanelPlacesFacts

        <Fact> <Trait("Kind", "UiModel")> <Trait("Window", "files")>
        Public Async Function Places_tree_exposes_triage_local_and_network_sections() As Task
            Using SceneLanguage.Apply("ru")
                Dim ctx As ViewerPageContext = ViewerFixture.Context("default")
                Dim tree As TreeSpec = FilePanelPlaces.Tree(ctx)
                Assert.Equal(FilePanelPlaces.TreeId, tree.Id)

                Dim roots As TreeNodeSpec() = tree.Roots.Invoke()
                Assert.Contains(roots, Function(r) r.Id = FilePanelPlaces.TriageNodeId AndAlso Not r.HasChildren)
                Assert.Contains(roots, Function(r) r.Id = FilePanelPlaces.LocalSectionId AndAlso r.HasChildren)
                Assert.Contains(roots, Function(r) r.Id = FilePanelPlaces.NetworkSectionId AndAlso r.HasChildren)

                Dim drives As TreeNodeSpec() = Await tree.Children.Invoke(FilePanelPlaces.LocalSectionId, CancellationToken.None)
                Assert.NotEmpty(drives)
                Assert.All(drives, Function(d) d.Id.StartsWith(FilePanelPlaces.DriveNodePrefix, StringComparison.Ordinal))

                Dim resources As TreeNodeSpec() = Await tree.Children.Invoke(FilePanelPlaces.NetworkSectionId, CancellationToken.None)
                Assert.Equal(2, resources.Length)
                Assert.All(resources, Function(r) r.Id.StartsWith(FilePanelPlaces.ResourceNodePrefix, StringComparison.Ordinal))
            End Using
        End Function

        <Fact> <Trait("Kind", "UiModel")> <Trait("Window", "files")>
        Public Async Function Devices_section_appears_for_places_devices_and_loading_scenes() As Task
            Using SceneLanguage.Apply("ru")
                Dim ctx As ViewerPageContext = ViewerFixture.Context("default")
                ctx.Panel.ApplyProbeScene("places-devices")
                Dim tree As TreeSpec = FilePanelPlaces.Tree(ctx)

                Dim roots As TreeNodeSpec() = tree.Roots.Invoke()
                Assert.Contains(roots, Function(r) r.Id = FilePanelPlaces.DevicesSectionId)

                Dim accounts As TreeNodeSpec() = Await tree.Children.Invoke(FilePanelPlaces.DevicesSectionId, CancellationToken.None)
                Assert.NotEmpty(accounts)

                ctx.Panel.ApplyProbeScene("places-loading")
                Dim loading As TreeNodeSpec() = Await tree.Children.Invoke(FilePanelPlaces.DevicesSectionId, CancellationToken.None)
                Assert.Single(loading)
                Assert.Equal(Localization.T("Устройства обновляются.."), loading(0).Caption)
            End Using
        End Function

        <Fact> <Trait("Kind", "UiModel")> <Trait("Window", "files")>
        Public Sub NodeState_maps_every_exchange_availability_value()
            Using SceneLanguage.Apply("ru")
                Dim retryCmd As New KitCommand("retry", Localization.T("Повторить"), Function(c) Task.CompletedTask)
                Dim editCmd As New KitCommand("edit", Localization.T("Изменить.."), Function(c) Task.CompletedTask)

                Assert.Equal(PartState.Ready, FilePanelPlaces.NodeState(ManagerExchangeAvailability.Available).State)
                Assert.Equal(PartState.Ready, FilePanelPlaces.NodeState(ManagerExchangeAvailability.Locked).State)
                Assert.Equal(Tone.Warning, FilePanelPlaces.NodeTone(ManagerExchangeAvailability.Locked))

                Dim offline As Availability = FilePanelPlaces.NodeState(ManagerExchangeAvailability.Offline, retryCommand:=retryCmd)
                Assert.Equal(PartState.Broken, offline.State)
                Assert.Same(retryCmd, offline.Repair)

                For Each repairable As ManagerExchangeAvailability In {
                    ManagerExchangeAvailability.SignInRequired,
                    ManagerExchangeAvailability.SharePaused,
                    ManagerExchangeAvailability.Revoked}
                    Dim st As Availability = FilePanelPlaces.NodeState(repairable, openSettingsCommand:=editCmd)
                    Assert.Equal(PartState.Broken, st.State)
                    Assert.Same(editCmd, st.Repair)
                Next

                For Each terminal As ManagerExchangeAvailability In {
                    ManagerExchangeAvailability.Removed,
                    ManagerExchangeAvailability.Unsupported}
                    Dim st As Availability = FilePanelPlaces.NodeState(terminal)
                    Assert.Equal(PartState.Broken, st.State)
                    Assert.Null(st.Repair)
                Next
            End Using
        End Sub

        <Fact> <Trait("Kind", "UiModel")> <Trait("Window", "files")>
        Public Sub Resource_node_menu_exposes_open_edit_and_test()
            Using SceneLanguage.Apply("ru")
                Dim ctx As ViewerPageContext = ViewerFixture.Context("default")
                Dim tree As TreeSpec = FilePanelPlaces.Tree(ctx)
                Dim cmds As KitCommand() = tree.Commands.Invoke(FilePanelPlaces.ResourceNodePrefix & "res-nas")
                Dim ids As String() = cmds.Select(Function(c) c.Id).ToArray()

                Assert.Equal(New String() {"cmd.node_open", "cmd.node_open_second", "cmd.node_edit", "cmd.node_test"}, ids)
                Assert.Empty(tree.Commands.Invoke(FilePanelPlaces.LocalSectionId))
            End Using
        End Sub

    End Class

End Namespace
