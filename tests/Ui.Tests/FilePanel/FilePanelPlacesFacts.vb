Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.IO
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

        <Fact> <Trait("Kind", "UiModel")> <Trait("Window", "files")>
        Public Sub MarkPlaceFailed_updates_state_without_reloading_roots()
            Using SceneLanguage.Apply("ru")
                Dim ctx As ViewerPageContext = ViewerFixture.Context("default")
                Dim reloads As Integer = 0
                Using ctx.Panel.SubscribeRoots(Sub() reloads += 1)
                    ctx.Panel.MarkPlaceFailed("local:D:\", True)
                    Assert.True(ctx.Panel.IsPlaceFailed("local:D:\"))
                    ctx.Panel.MarkPlaceFailed("local:D:\", False)
                    Assert.False(ctx.Panel.IsPlaceFailed("local:D:\"))
                End Using
                Assert.Equal(0, reloads)
            End Using
        End Sub

        <Fact> <Trait("Kind", "UiModel")> <Trait("Window", "files")>
        Public Async Function Local_drives_show_distinct_captions_glyphs_and_readiness() As Task
            Using SceneLanguage.Apply("ru")
                Dim ctx As ViewerPageContext = ViewerFixture.Context("default")
                Dim panel As New FilePanelController(ctx, isProbe:=False) With {
                    .ResourceSource = Function() New List(Of ResourceDescriptor)(),
                    .LogicalDrivesSource = Function() New String() {
                        "C:\", "D:\", "E:\", "F:\", "G:\", "H:\", "I:\", "J:\", "Y:\", "Z:\"
                    },
                    .DriveInfoSource = Function(root)
                                           Select Case root
                                               Case "C:\" : Return New FilePanelPlaces.LocalDriveDisplayInfo(DriveType.Fixed, True, "Windows")
                                               Case "D:\" : Return New FilePanelPlaces.LocalDriveDisplayInfo(DriveType.CDRom, False, "")
                                               Case "E:\" : Return New FilePanelPlaces.LocalDriveDisplayInfo(DriveType.Removable, True, "")
                                               Case "F:\" : Return New FilePanelPlaces.LocalDriveDisplayInfo(DriveType.Removable, True, "USB_MEDIA")
                                               Case "G:\" : Return New FilePanelPlaces.LocalDriveDisplayInfo(DriveType.Removable, False, "")
                                               Case "H:\" : Return New FilePanelPlaces.LocalDriveDisplayInfo(DriveType.CDRom, True, "PHOTOS")
                                               Case "I:\" : Return New FilePanelPlaces.LocalDriveDisplayInfo(DriveType.CDRom, True, "")
                                               Case "J:\" : Return New FilePanelPlaces.LocalDriveDisplayInfo(DriveType.Fixed, True, "")
                                               Case "Y:\" : Throw New IOException("drive disconnected")
                                               Case "Z:\" : Return New FilePanelPlaces.LocalDriveDisplayInfo(DriveType.Network, False, "")
                                               Case Else : Return New FilePanelPlaces.LocalDriveDisplayInfo(DriveType.Unknown, False, "")
                                           End Select
                                       End Function
                }
                panel.ReadPlaces()
                ctx.Panel = panel

                Dim tree As TreeSpec = FilePanelPlaces.Tree(ctx)
                Dim drives As TreeNodeSpec() = Await tree.Children.Invoke(FilePanelPlaces.LocalSectionId, CancellationToken.None)
                Dim byId = drives.ToDictionary(Function(n) n.Id, StringComparer.Ordinal)

                Assert.Equal(10, byId.Count)

                Dim fixedLabeled = byId(FilePanelPlaces.DriveNodePrefix & "local:C:\")
                Assert.Equal("C: (Windows)", fixedLabeled.Caption)
                Assert.Equal("system.storage", fixedLabeled.Glyph)
                Assert.True(fixedLabeled.HasChildren)

                Dim emptyOptical = byId(FilePanelPlaces.DriveNodePrefix & "local:D:\")
                Assert.Equal("D: CD/DVD (пусто)", emptyOptical.Caption)
                Assert.Equal("source.removable", emptyOptical.Glyph)
                Assert.False(emptyOptical.HasChildren)

                Dim removableUnnamed = byId(FilePanelPlaces.DriveNodePrefix & "local:E:\")
                Assert.Equal("E: (съёмный)", removableUnnamed.Caption)
                Assert.Equal("source.removable", removableUnnamed.Glyph)
                Assert.True(removableUnnamed.HasChildren)

                Dim removableLabeled = byId(FilePanelPlaces.DriveNodePrefix & "local:F:\")
                Assert.Equal("F: (USB_MEDIA)", removableLabeled.Caption)
                Assert.Equal("source.removable", removableLabeled.Glyph)
                Assert.True(removableLabeled.HasChildren)

                Dim removableEmpty = byId(FilePanelPlaces.DriveNodePrefix & "local:G:\")
                Assert.Equal("G: (пусто)", removableEmpty.Caption)
                Assert.Equal("source.removable", removableEmpty.Glyph)
                Assert.False(removableEmpty.HasChildren)

                Dim opticalLabeled = byId(FilePanelPlaces.DriveNodePrefix & "local:H:\")
                Assert.Equal("H: CD/DVD (PHOTOS)", opticalLabeled.Caption)
                Assert.Equal("source.removable", opticalLabeled.Glyph)
                Assert.True(opticalLabeled.HasChildren)

                Dim opticalUnnamed = byId(FilePanelPlaces.DriveNodePrefix & "local:I:\")
                Assert.Equal("I: CD/DVD", opticalUnnamed.Caption)
                Assert.Equal("source.removable", opticalUnnamed.Glyph)
                Assert.True(opticalUnnamed.HasChildren)

                Dim fixedUnnamed = byId(FilePanelPlaces.DriveNodePrefix & "local:J:\")
                Assert.Equal("J:", fixedUnnamed.Caption)
                Assert.Equal("system.storage", fixedUnnamed.Glyph)
                Assert.True(fixedUnnamed.HasChildren)

                Dim failedProbe = byId(FilePanelPlaces.DriveNodePrefix & "local:Y:\")
                Assert.Equal("Y: (не готов)", failedProbe.Caption)
                Assert.Equal("system.storage", failedProbe.Glyph)
                Assert.False(failedProbe.HasChildren)

                Dim netOffline = byId(FilePanelPlaces.DriveNodePrefix & "local:Z:\")
                Assert.Equal("Z: (не готов)", netOffline.Caption)
                Assert.Equal("system.local-network", netOffline.Glyph)
                Assert.False(netOffline.HasChildren)

                Assert.Equal("K:", FilePanelPlaces.DriveCaption("K:", Nothing))
                Assert.Equal("system.storage", FilePanelPlaces.DriveGlyph(Nothing))
                Assert.True(FilePanelPlaces.DriveHasChildren(False, Nothing))
                Assert.False(FilePanelPlaces.DriveHasChildren(True, Nothing))
            End Using
        End Function

        <Fact> <Trait("Kind", "UiModel")> <Trait("Window", "files")>
        Public Async Function Probe_places_show_fixed_and_empty_optical_drive_cues() As Task
            Using SceneLanguage.Apply("en")
                Dim ctx As ViewerPageContext = ViewerFixture.Context("default")
                Dim tree As TreeSpec = FilePanelPlaces.Tree(ctx)
                Dim drives As TreeNodeSpec() = Await tree.Children.Invoke(FilePanelPlaces.LocalSectionId, CancellationToken.None)
                Dim byId = drives.ToDictionary(Function(n) n.Id, StringComparer.Ordinal)

                Assert.Equal("C: (Windows)", byId(FilePanelPlaces.DriveNodePrefix & "local:C:\").Caption)
                Assert.Equal("system.storage", byId(FilePanelPlaces.DriveNodePrefix & "local:C:\").Glyph)
                Assert.False(byId(FilePanelPlaces.DriveNodePrefix & "local:C:\").HasChildren)

                Assert.Equal("D: CD/DVD (empty)", byId(FilePanelPlaces.DriveNodePrefix & "local:D:\").Caption)
                Assert.Equal("source.removable", byId(FilePanelPlaces.DriveNodePrefix & "local:D:\").Glyph)
                Assert.False(byId(FilePanelPlaces.DriveNodePrefix & "local:D:\").HasChildren)
            End Using
        End Function

        <Fact> <Trait("Kind", "UiModel")> <Trait("Window", "files")>
        Public Sub ParseDriveType_and_ReadLocalDrives_fallback_handle_engine_tokens_and_disable_flag()
            Assert.Equal(DriveType.Fixed, FilePanelPlaces.ParseDriveType("fixed"))
            Assert.Equal(DriveType.Removable, FilePanelPlaces.ParseDriveType("removable"))
            Assert.Equal(DriveType.CDRom, FilePanelPlaces.ParseDriveType("cd-rom"))
            Assert.Equal(DriveType.Network, FilePanelPlaces.ParseDriveType("network"))
            Assert.Equal(DriveType.Ram, FilePanelPlaces.ParseDriveType("ramdisk"))
            Assert.Equal(DriveType.Unknown, FilePanelPlaces.ParseDriveType("mystery"))

            Dim saved As String = Environment.GetEnvironmentVariable(FileEngineBridge.DisableEnvVar)
            Try
                Environment.SetEnvironmentVariable(FileEngineBridge.DisableEnvVar, "1")
                FileEngineBridge.ResetForTests()
                Dim roots As String() = Nothing
                Dim infoMap As Dictionary(Of String, FilePanelPlaces.LocalDriveDisplayInfo) = Nothing
                FilePanelPlaces.ReadLocalDrives(roots, infoMap)
                Assert.NotEmpty(roots)
                Assert.Equal(roots.Length, infoMap.Count)
            Finally
                Environment.SetEnvironmentVariable(FileEngineBridge.DisableEnvVar, saved)
                FileEngineBridge.ResetForTests()
            End Try
        End Sub

    End Class

End Namespace
