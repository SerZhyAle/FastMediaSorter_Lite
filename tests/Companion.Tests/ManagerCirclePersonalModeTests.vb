Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Linq
Imports FastMediaSorterCompanion
Imports Xunit

''' <summary>Unit tests for FMSWIN-1319: Share Manager My devices model, join-notice coalescer,
''' dormant local handover server lifecycle, and ExternalControlLauncher access-mode wiring.</summary>
Public Class ManagerCirclePersonalModeTests

    <Fact>
    Public Sub ClassifySnapshot_separates_linked_members_and_pre_circle_peers_and_sets_storage_flags()
        Dim scopeBytes As Byte() = System.Text.Encoding.UTF8.GetBytes("srv:exchange.example.net:8443|login:family")
        Dim secret(ExchangeCircleConstants.CircleSecretBytes - 1) As Byte
        For i As Integer = 0 To secret.Length - 1
            secret(i) = CByte(i + 1)
        Next
        Dim state As ExchangeCircleState = Nothing
        Assert.True(ExchangeCircleState.TryCreate(
            ExchangeCircleCrypto.EncodeBase64Url(New Byte(15) {1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16}),
            secret, 1UI, String.Empty, Nothing, state))

        Using state
            Using selfKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate()
                Using phoneKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate()
                    Dim phoneRecCircle As ExchangeCircleRecord = ExchangeCircleCrypto.BuildCircleRecord(
                        state, scopeBytes, "dev-phone", phoneKey.PublicKey)
                    Dim selfDev As New ExchangeDeviceRecord("{}", "dev-self", "Office PC", ExchangeWire.ProductWindows, "1", "windows",
                                                            Array.Empty(Of String)(), ExchangeWire.PresenceOnline, String.Empty,
                                                            capabilities:={ExchangeCircleConstants.CapabilityE2e, ExchangeCircleConstants.CapabilityCircle},
                                                            e2eKem:=selfKey.Kem)
                    Dim phoneDev As New ExchangeDeviceRecord("{}", "dev-phone", "Pixel 8", "fms-android", "1", "android",
                                                             Array.Empty(Of String)(), ExchangeWire.PresenceOnline, String.Empty,
                                                             capabilities:={ExchangeCircleConstants.CapabilityE2e, ExchangeCircleConstants.CapabilityCircle, ExchangeCommandDeclaration.Capability},
                                                             e2eKem:=phoneKey.Kem, circle:=phoneRecCircle)
                    Dim oldDev As New ExchangeDeviceRecord("{}", "dev-old", "Old Laptop", ExchangeWire.ProductWindows, "1", "windows",
                                                           Array.Empty(Of String)(), ExchangeWire.PresenceOffline, "2026-11-24T18:30:00Z",
                                                           capabilities:={ExchangeCircleConstants.CapabilityE2e, ExchangeCommandDeclaration.Capability})
                    Dim phoneRes As New ExchangeResourceRecord("{}", "res-phone-1", "dev-phone", ExchangeWire.KindSftpShare,
                                                               "Camera", ExchangeWire.PresenceOnline, String.Empty)
                    Dim snap As New ExchangeDirectorySnapshot(1L, {selfDev, phoneDev, oldDev}, {phoneRes}, Array.Empty(Of ExchangeBroadcastRecord)())

                    Dim model As ManagerMyDevicesSnapshot = ManagerCircleModel.ClassifySnapshot(
                        configured:=True, isOnline:=True, snapshot:=snap, ownDeviceId:="dev-self",
                        localState:=state, scopeBytes:=scopeBytes, trustStore:=Nothing,
                        serverOffersCircle:=True, accessMode:=RemoteControlAccessMode.Personal)

                    Assert.True(model.Configured)
                    Assert.True(model.IsCircleActive)
                    Assert.False(model.ServerNeedsUpdate)
                    Assert.False(model.ShowUpgradeOffer)

                    Dim member As ManagerMyDeviceItem = Assert.Single(model.LinkedMembers)
                    Assert.Equal("dev-phone", member.DeviceId)
                    Assert.True(member.HasOfferedStorage)
                    Assert.Equal("res-phone-1", member.PrimaryResourceId)
                    Assert.True(member.OffersCommand)
                    Assert.True(member.DeclaresCircle)

                    Dim unlinked As ManagerMyDeviceItem = Assert.Single(model.UnlinkedPeers)
                    Assert.Equal("dev-old", unlinked.DeviceId)
                    Assert.Equal(ExchangeKitMyDeviceStatus.UpdateNeeded, unlinked.Status)
                    Assert.False(unlinked.HasOfferedStorage)
                End Using
            End Using
        End Using
    End Sub

    <Fact>
    Public Sub ClassifySnapshot_shows_upgrade_offer_only_on_unlinked_strict_install_when_server_offers_circle()
        Dim upgrade As ManagerMyDevicesSnapshot = ManagerCircleModel.ClassifySnapshot(
            configured:=True, isOnline:=True, snapshot:=ExchangeDirectorySnapshot.Empty, ownDeviceId:="dev-self",
            localState:=Nothing, scopeBytes:=Nothing, trustStore:=Nothing,
            serverOffersCircle:=True, accessMode:=RemoteControlAccessMode.Strict)
        Assert.True(upgrade.ShowUpgradeOffer)
        Assert.False(upgrade.ServerNeedsUpdate)

        Dim oldServer As ManagerMyDevicesSnapshot = ManagerCircleModel.ClassifySnapshot(
            configured:=True, isOnline:=True, snapshot:=ExchangeDirectorySnapshot.Empty, ownDeviceId:="dev-self",
            localState:=Nothing, scopeBytes:=Nothing, trustStore:=Nothing,
            serverOffersCircle:=False, accessMode:=RemoteControlAccessMode.Strict)
        Assert.False(oldServer.ShowUpgradeOffer)
        Assert.True(oldServer.ServerNeedsUpdate)

        Dim dormant As ManagerMyDevicesSnapshot = ManagerCircleModel.ClassifySnapshot(
            configured:=False, isOnline:=False, snapshot:=Nothing, ownDeviceId:=String.Empty,
            localState:=Nothing, scopeBytes:=Nothing, trustStore:=Nothing,
            serverOffersCircle:=False, accessMode:=RemoteControlAccessMode.Strict)
        Assert.False(dormant.ShowUpgradeOffer)
        Assert.False(dormant.ServerNeedsUpdate)
    End Sub

    <Fact>
    Public Sub DeviceItem_formats_item_cx_label_and_presence_text()
        Dim online As New ManagerMyDeviceItem("d1", "Pixel 8", "fms-android", ExchangeWire.PresenceOnline,
                                              String.Empty, ExchangeKitMyDeviceStatus.LinkedMember, 1UI,
                                              True, "r1", True, True)
        Assert.Contains("Pixel 8", online.DisplayLabel(), StringComparison.Ordinal)
        Assert.Equal(ExternalControlWords.Text(ExternalControlKeys.Online), online.PresenceText())

        Dim offlineCmd As New ManagerMyDeviceItem("d2", "Laptop", ExchangeWire.ProductWindows, ExchangeWire.PresenceOffline,
                                                  "2026-11-24T18:30:00Z", ExchangeKitMyDeviceStatus.LinkedMember, 1UI,
                                                  False, String.Empty, True, True)
        Assert.NotEqual(ExternalControlWords.Text(ExternalControlKeys.Online), offlineCmd.PresenceText())
    End Sub

    <Fact>
    Public Sub NoticeCoalescer_seeds_silently_emits_single_with_remove_coalesces_many_and_builds_same_pc_undo()
        Dim coalescer As New ManagerJoinNoticeCoalescer()
        Dim m1 As New ManagerMyDeviceItem("d1", "Pixel 8", "fms-android", ExchangeWire.PresenceOnline, String.Empty, ExchangeKitMyDeviceStatus.LinkedMember, 1UI, False, String.Empty, True, True)
        Dim m2 As New ManagerMyDeviceItem("d2", "Laptop", ExchangeWire.ProductWindows, ExchangeWire.PresenceOnline, String.Empty, ExchangeKitMyDeviceStatus.LinkedMember, 1UI, False, String.Empty, True, True)
        Dim m3 As New ManagerMyDeviceItem("d3", "Tablet", "fms-android", ExchangeWire.PresenceOnline, String.Empty, ExchangeKitMyDeviceStatus.LinkedMember, 1UI, False, String.Empty, True, True)

        ' First observation seeds silently.
        Assert.Null(coalescer.Observe({m1}))
        Assert.Null(coalescer.Observe({m1}))

        ' Single new member emits notice-device-added with Remove.
        Dim singleNotice As ManagerJoinNotice = coalescer.Observe({m1, m2})
        Assert.NotNull(singleNotice)
        Assert.Equal(ExternalControlElementIds.NoticeDeviceAdded, singleNotice.ElementId)
        Assert.Equal(ExternalControlElementIds.NoticeDeviceAddedRemove, singleNotice.ActionElementId)
        Assert.Equal("d2", singleNotice.TargetDeviceId)
        Assert.False(singleNotice.IsSamePc)

        ' Reset + seed + two simultaneous new members coalesce into notice-devices-added.
        coalescer.Reset()
        Assert.Null(coalescer.Observe({m1}))
        Dim multiNotice As ManagerJoinNotice = coalescer.Observe({m1, m2, m3})
        Assert.NotNull(multiNotice)
        Assert.Equal(ExternalControlElementIds.NoticeDevicesAdded, multiNotice.ElementId)
        Assert.Equal(String.Empty, multiNotice.ActionElementId)

        ' Same-PC sibling notice carries Undo.
        Dim samePc As ManagerJoinNotice = ManagerJoinNoticeCoalescer.BuildSamePcJoinedNotice(ProductNames.Compact, "sib-1")
        Assert.Equal(ExternalControlElementIds.NoticeSamePcJoined, samePc.ElementId)
        Assert.Equal(ExternalControlElementIds.NoticeSamePcUndo, samePc.ActionElementId)
        Assert.True(samePc.IsSamePc)
        Assert.Equal("sib-1", samePc.TargetDeviceId)
    End Sub

    <Fact>
    Public Sub ExternalControlLauncher_wires_share_manager_access_mode_store()
        Dim ports As ExternalControlPorts = ExternalControlLauncher.PagePorts()
        Assert.NotNull(ports)
        Assert.Same(ExchangeAccessModes.ShareManager, ports.AccessMode)
    End Sub

    <Fact>
    Public Sub Agent_is_dormant_with_no_local_handover_running_when_unconfigured()
        Dim ports As New ExchangeAgentPorts With {
            .Accounts = New ExchangeAccountStore(New TestMemorySettingsPort()),
            .Credentials = New ExchangeCredentialStore(IO.Path.Combine(IO.Path.GetTempPath(), "fms-1319-dormant-" & Guid.NewGuid().ToString("N")), New ExchangeDeviceAgentTests.XorCipher()),
            .DriveSignedIn = Function() False,
            .StartLocalChannel = Function(h) Nothing,
            .AccessMode = New ExchangeRegistryAccessModeStore(ExchangeCommandProgram.ShareManager, New TestMemorySettingsPort()),
            .LocalHandoverPipeName = "fms-test-unused-" & Guid.NewGuid().ToString("N")}
        Using agent As New ExchangeDeviceAgent(ports)
            Assert.False(agent.IsLocalHandoverRunning)
            Dim snap As ManagerMyDevicesSnapshot = agent.GetMyDevicesSnapshot()
            Assert.False(snap.Configured)
            Assert.False(snap.IsCircleActive)
            Assert.Empty(snap.LinkedMembers)
        End Using
    End Sub

    <Fact>
    Public Sub Personal_to_strict_mode_transition_preserves_existing_rule9_grants()
        Dim mem As New TestMemorySettingsPort()
        Dim modeStore As New ExchangeRegistryAccessModeStore(ExchangeCommandProgram.ShareManager, mem)
        Assert.Equal(RemoteControlAccessMode.Strict, modeStore.Mode)

        Dim grant As RemoteControlGrant = RemoteControlGrant.NewController("dev-peer", "k1", "Laptop")
        Dim strictSettings As RemoteControlSettings = RemoteControlSettings.Off.
            WithListening(True).
            WithController(ExchangeDeviceAgent.CommandEntryId, grant)

        modeStore.SetLocally(RemoteControlAccessMode.Personal)
        Assert.Equal(RemoteControlAccessMode.Personal, modeStore.Mode)

        modeStore.SetLocally(RemoteControlAccessMode.Strict)
        Assert.Equal(RemoteControlAccessMode.Strict, modeStore.Mode)
        Assert.NotNull(strictSettings.Controller(ExchangeDeviceAgent.CommandEntryId, "dev-peer"))
        Assert.Equal(RemoteControlConsent.Always, strictSettings.Controller(ExchangeDeviceAgent.CommandEntryId, "dev-peer").ConsentFor(RemoteControlRisk.Safe))
    End Sub

    Private NotInheritable Class TestMemorySettingsPort
        Implements IExchangeSettingsPort
        Private ReadOnly _values As New Dictionary(Of String, String)(StringComparer.Ordinal)
        Public Function GetValue(name As String) As String Implements IExchangeSettingsPort.GetValue
            Dim v As String = String.Empty
            _values.TryGetValue(If(name, String.Empty), v)
            Return If(v, String.Empty)
        End Function
        Public Sub SetValue(name As String, value As String) Implements IExchangeSettingsPort.SetValue
            _values(If(name, String.Empty)) = If(value, String.Empty)
        End Sub
        Public Sub DeleteValue(name As String) Implements IExchangeSettingsPort.DeleteValue
            _values.Remove(If(name, String.Empty))
        End Sub
    End Class

End Class
