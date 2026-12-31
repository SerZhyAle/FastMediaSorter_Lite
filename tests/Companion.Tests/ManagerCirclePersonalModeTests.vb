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
<Collection(UiLanguageCollection.Name)>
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

        ' Reset + seed + two simultaneous new members coalesce into notice-devices-added with Show (no Remove).
        coalescer.Reset()
        Assert.Null(coalescer.Observe({m1}))
        Dim multiNotice As ManagerJoinNotice = coalescer.Observe({m1, m2, m3})
        Assert.NotNull(multiNotice)
        Assert.Equal(ExternalControlElementIds.NoticeDevicesAdded, multiNotice.ElementId)
        Assert.Equal(ExternalControlElementIds.NoticeDevicesAddedShow, multiNotice.ActionElementId)
        Assert.Equal(ExternalControlWords.Text(ExternalControlKeys.NoticeDevicesAddedShow), multiNotice.ActionCaption)
        Assert.Equal(String.Empty, multiNotice.TargetDeviceId)
        Assert.Contains("Laptop", multiNotice.Text)
        Assert.Contains("Tablet", multiNotice.Text)

        ' Same-PC sibling notice carries Undo.
        Dim samePc As ManagerJoinNotice = ManagerJoinNoticeCoalescer.BuildSamePcJoinedNotice(ProductNames.Compact, "sib-1")
        Assert.Equal(ExternalControlElementIds.NoticeSamePcJoined, samePc.ElementId)
        Assert.Equal(ExternalControlElementIds.NoticeSamePcUndo, samePc.ActionElementId)
        Assert.True(samePc.IsSamePc)
        Assert.Equal("sib-1", samePc.TargetDeviceId)
    End Sub

    <Fact>
    Public Sub NoticeCoalescer_words_follow_computer_count_and_button_follows_record_count()
        Dim coalescer As New ManagerJoinNoticeCoalescer()
        Dim basePeer As New ManagerMyDeviceItem("d0", "Server", ExchangeWire.ProductWindows, ExchangeWire.PresenceOnline, String.Empty, ExchangeKitMyDeviceStatus.LinkedMember, 1UI, False, String.Empty, True, True)
        Dim hwViewer As New ManagerMyDeviceItem("d1", "HW11 - Fast Media Sorter & Sharing", ExchangeWire.ProductWindows, ExchangeWire.PresenceOnline, String.Empty, ExchangeKitMyDeviceStatus.LinkedMember, 1UI, False, String.Empty, True, True)
        Dim hwShare As New ManagerMyDeviceItem("d2", "HW11 - Share Manager", ExchangeWire.ProductWindows, ExchangeWire.PresenceOnline, String.Empty, ExchangeKitMyDeviceStatus.LinkedMember, 1UI, False, String.Empty, True, True)
        Dim pixel As New ManagerMyDeviceItem("d3", "Pixel 8", "fms-android", ExchangeWire.PresenceOnline, String.Empty, ExchangeKitMyDeviceStatus.LinkedMember, 1UI, False, String.Empty, True, True)

        ' Two programs on one computer: single-computer wording, Show button (no Remove).
        Assert.Null(coalescer.Observe({basePeer}))
        Dim twoProgs As ManagerJoinNotice = coalescer.Observe({basePeer, hwViewer, hwShare})
        Assert.NotNull(twoProgs)
        Assert.Equal(ExternalControlElementIds.NoticeDeviceAdded, twoProgs.ElementId)
        Assert.Contains("HW11", twoProgs.Text)
        Assert.Equal(ExternalControlElementIds.NoticeDevicesAddedShow, twoProgs.ActionElementId)
        Assert.Equal(String.Empty, twoProgs.TargetDeviceId)

        ' Three records across two computers: count 2, both computer names listed, Show button.
        coalescer.Reset()
        Assert.Null(coalescer.Observe({basePeer}))
        Dim twoComputers As ManagerJoinNotice = coalescer.Observe({basePeer, hwViewer, hwShare, pixel})
        Assert.NotNull(twoComputers)
        Assert.Equal(ExternalControlElementIds.NoticeDevicesAdded, twoComputers.ElementId)
        Assert.Contains("2", twoComputers.Text)
        Assert.Contains("HW11", twoComputers.Text)
        Assert.Contains("Pixel 8", twoComputers.Text)
        Assert.Equal(ExternalControlElementIds.NoticeDevicesAddedShow, twoComputers.ActionElementId)
        Assert.Equal(String.Empty, twoComputers.TargetDeviceId)

        ' One record with program suffix: group title in text, full DeviceName preserved for confirm dialog.
        coalescer.Reset()
        Assert.Null(coalescer.Observe({basePeer}))
        Dim oneProg As ManagerJoinNotice = coalescer.Observe({basePeer, hwShare})
        Assert.NotNull(oneProg)
        Assert.Equal(ExternalControlElementIds.NoticeDeviceAdded, oneProg.ElementId)
        Assert.Contains("HW11", oneProg.Text)
        Assert.Equal(ExternalControlElementIds.NoticeDeviceAddedRemove, oneProg.ActionElementId)
        Assert.Equal("d2", oneProg.TargetDeviceId)
        Assert.Equal("HW11 - Share Manager", oneProg.TargetDeviceName)
    End Sub

    <Fact>
    Public Sub NoticeCoalescer_persists_known_members_across_restarts_and_forgets_removed()
        Dim dir As String = IO.Path.Combine(IO.Path.GetTempPath(), "fms-1563-mgr-" & Guid.NewGuid().ToString("N"))
        Try
            Dim store As New ExchangeCircleKnownMembersStore(dir)
            ' Pure reads create no directory or file.
            Assert.False(store.HasMemory("c1"))
            Assert.Empty(store.Load("c1"))
            Assert.False(IO.Directory.Exists(dir))

            Dim fourteen As New List(Of ManagerMyDeviceItem)()
            For i As Integer = 1 To 14
                fourteen.Add(New ManagerMyDeviceItem("d" & i.ToString(), "PC" & i.ToString(), ExchangeWire.ProductWindows, ExchangeWire.PresenceOnline, String.Empty, ExchangeKitMyDeviceStatus.LinkedMember, 1UI, False, String.Empty, True, True))
            Next
            Dim behindUnverified As New ManagerMyDeviceItem("d15", "OldPC", ExchangeWire.ProductWindows, ExchangeWire.PresenceOnline, String.Empty, ExchangeKitMyDeviceStatus.LinkedMember, 1UI, False, String.Empty, True, True)
            Dim brandNew As New ManagerMyDeviceItem("d16", "NewPhone", "fms-android", ExchangeWire.PresenceOnline, String.Empty, ExchangeKitMyDeviceStatus.LinkedMember, 1UI, False, String.Empty, True, True)

            ' W39: leave/re-link with 14 known devices + unverified same-circle record seeds silently.
            store.Clear()
            Dim first As New ManagerJoinNoticeCoalescer()
            Assert.Null(first.Observe(fourteen, circleId:="c1", knownStore:=store, sameCircleMemberIds:=fourteen.Select(Function(x) x.DeviceId).Concat({"d15"})))

            ' Restart: unverified same-circle member verifies later without notice; brand-new member is announced once.
            Dim restarted As New ManagerJoinNoticeCoalescer()
            Dim reloadedStore As New ExchangeCircleKnownMembersStore(dir)
            Dim afterVerify As List(Of ManagerMyDeviceItem) = fourteen.Concat({behindUnverified}).ToList()
            Assert.Null(restarted.Observe(afterVerify, circleId:="c1", knownStore:=reloadedStore, sameCircleMemberIds:=afterVerify.Select(Function(x) x.DeviceId)))

            Dim withNew As List(Of ManagerMyDeviceItem) = afterVerify.Concat({brandNew}).ToList()
            Dim added As ManagerJoinNotice = restarted.Observe(withNew, circleId:="c1", knownStore:=reloadedStore, sameCircleMemberIds:=withNew.Select(Function(x) x.DeviceId))
            Assert.NotNull(added)
            Assert.Equal("d16", added.TargetDeviceId)
            Assert.Equal(ExternalControlElementIds.NoticeDeviceAddedRemove, added.ActionElementId)

            ' Second restart: brandNew is already remembered -> silent.
            Dim restarted2 As New ManagerJoinNoticeCoalescer()
            Dim reloadedStore2 As New ExchangeCircleKnownMembersStore(dir)
            Assert.Null(restarted2.Observe(withNew, circleId:="c1", knownStore:=reloadedStore2, sameCircleMemberIds:=withNew.Select(Function(x) x.DeviceId)))

            ' Removed device is forgotten; re-linking it is announced.
            restarted2.Forget("d16")
            reloadedStore2.Forget("d16")
            Assert.Null(restarted2.Observe(afterVerify, circleId:="c1", knownStore:=reloadedStore2, sameCircleMemberIds:=afterVerify.Select(Function(x) x.DeviceId), removedMemberIds:={"d16"}))
            Dim reAdded As ManagerJoinNotice = restarted2.Observe(withNew, circleId:="c1", knownStore:=reloadedStore2, sameCircleMemberIds:=withNew.Select(Function(x) x.DeviceId))
            Assert.NotNull(reAdded)
            Assert.Equal("d16", reAdded.TargetDeviceId)
        Finally
            If IO.Directory.Exists(dir) Then IO.Directory.Delete(dir, True)
        End Try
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

    <Fact>
    Public Sub ClassifySnapshot_sets_IsFallenOut_only_when_configured_online_local_circle_falls_behind_same_circle_peer()
        Dim scopeBytes As Byte() = System.Text.Encoding.UTF8.GetBytes("srv:exchange.example.net:8443|login:family")
        Dim secret1(ExchangeCircleConstants.CircleSecretBytes - 1) As Byte
        Dim secret2(ExchangeCircleConstants.CircleSecretBytes - 1) As Byte
        For i As Integer = 0 To secret1.Length - 1
            secret1(i) = CByte(i + 1)
            secret2(i) = CByte(i + 65)
        Next
        Dim circleId As String = ExchangeCircleCrypto.EncodeBase64Url(New Byte(15) {1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16})
        Dim otherCircleId As String = ExchangeCircleCrypto.EncodeBase64Url(New Byte(15) {16, 15, 14, 13, 12, 11, 10, 9, 8, 7, 6, 5, 4, 3, 2, 1})
        Dim state1 As ExchangeCircleState = Nothing
        Dim state2 As ExchangeCircleState = Nothing
        Dim otherState As ExchangeCircleState = Nothing
        Dim stateWithRemoved As ExchangeCircleState = Nothing
        Assert.True(ExchangeCircleState.TryCreate(circleId, secret1, 1UI, String.Empty, Nothing, state1))
        Assert.True(ExchangeCircleState.TryCreate(circleId, secret2, 2UI, String.Empty, Nothing, state2))
        Assert.True(ExchangeCircleState.TryCreate(otherCircleId, secret2, 2UI, String.Empty, Nothing, otherState))
        Assert.True(ExchangeCircleState.TryCreate(circleId, secret1, 1UI, String.Empty, {"dev-rm"}, stateWithRemoved))

        Using state1
            Using state2
                Using otherState
                    Using stateWithRemoved
                        Using peerKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate(),
                              okKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate(),
                              otherKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate(),
                              rmKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate(),
                              oldKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate()
                            Dim caps As String() = {ExchangeCircleConstants.CapabilityE2e, ExchangeCircleConstants.CapabilityCircle}
                            Dim peerAhead As New ExchangeDeviceRecord("{}", "dev-ahead", "Office PC", ExchangeWire.ProductWindows, "1", "windows",
                                                                        Array.Empty(Of String)(), ExchangeWire.PresenceOnline, String.Empty,
                                                                        capabilities:=caps, e2eKem:=peerKey.Kem,
                                                                        circle:=ExchangeCircleCrypto.BuildCircleRecord(state2, scopeBytes, "dev-ahead", peerKey.PublicKey))
                            Dim peerAheadOffline As New ExchangeDeviceRecord("{}", "dev-ahead-off", "Home PC", ExchangeWire.ProductWindows, "1", "windows",
                                                                               Array.Empty(Of String)(), ExchangeWire.PresenceOffline, "2026-12-29T01:00:00Z",
                                                                               capabilities:=caps, e2eKem:=peerKey.Kem,
                                                                               circle:=ExchangeCircleCrypto.BuildCircleRecord(state2, scopeBytes, "dev-ahead-off", peerKey.PublicKey))
                            Dim peerOk As New ExchangeDeviceRecord("{}", "dev-ok", "Laptop", ExchangeWire.ProductWindows, "1", "windows",
                                                                     Array.Empty(Of String)(), ExchangeWire.PresenceOnline, String.Empty,
                                                                     capabilities:=caps, e2eKem:=okKey.Kem,
                                                                     circle:=ExchangeCircleCrypto.BuildCircleRecord(state1, scopeBytes, "dev-ok", okKey.PublicKey))
                            Dim peerOther As New ExchangeDeviceRecord("{}", "dev-other", "Other", ExchangeWire.ProductWindows, "1", "windows",
                                                                        Array.Empty(Of String)(), ExchangeWire.PresenceOnline, String.Empty,
                                                                        capabilities:=caps, e2eKem:=otherKey.Kem,
                                                                        circle:=ExchangeCircleCrypto.BuildCircleRecord(otherState, scopeBytes, "dev-other", otherKey.PublicKey))
                            Dim peerRm As New ExchangeDeviceRecord("{}", "dev-rm", "Removed", ExchangeWire.ProductWindows, "1", "windows",
                                                                     Array.Empty(Of String)(), ExchangeWire.PresenceOnline, String.Empty,
                                                                     capabilities:=caps, e2eKem:=rmKey.Kem,
                                                                     circle:=ExchangeCircleCrypto.BuildCircleRecord(state2, scopeBytes, "dev-rm", rmKey.PublicKey))
                            Dim peerChanged As New ExchangeDeviceRecord("{}", "dev-chg", "Changed", ExchangeWire.ProductWindows, "1", "windows",
                                                                          Array.Empty(Of String)(), ExchangeWire.PresenceOnline, String.Empty,
                                                                          capabilities:=caps, e2eKem:=peerKey.Kem,
                                                                          circle:=ExchangeCircleCrypto.BuildCircleRecord(state2, scopeBytes, "dev-chg", peerKey.PublicKey))

                            Dim snapAhead As New ExchangeDirectorySnapshot(1L, {peerAhead}, Array.Empty(Of ExchangeResourceRecord)(), Array.Empty(Of ExchangeBroadcastRecord)())
                            Dim aheadModel = ManagerCircleModel.ClassifySnapshot(True, True, snapAhead, "dev-self", state1, scopeBytes, Nothing, True, RemoteControlAccessMode.Personal)
                            Assert.True(aheadModel.IsFallenOut)
                            Assert.True(aheadModel.ShowRelinkNote)
                            Assert.False(ManagerCircleModel.ClassifySnapshot(True, False, snapAhead, "dev-self", state1, scopeBytes, Nothing, True, RemoteControlAccessMode.Personal).IsFallenOut)
                            Assert.False(ManagerCircleModel.ClassifySnapshot(False, True, snapAhead, "dev-self", state1, scopeBytes, Nothing, True, RemoteControlAccessMode.Personal).IsFallenOut)
                            Assert.False(ManagerCircleModel.ClassifySnapshot(True, True, snapAhead, "dev-self", Nothing, scopeBytes, Nothing, True, RemoteControlAccessMode.Strict).IsFallenOut)
                            ' Clears once repaired/rejoined to epoch 2
                            Dim repairedModel = ManagerCircleModel.ClassifySnapshot(True, True, snapAhead, "dev-self", state2, scopeBytes, Nothing, True, RemoteControlAccessMode.Personal)
                            Assert.False(repairedModel.IsFallenOut)
                            Assert.False(repairedModel.ShowRelinkNote)

                            ' Solo device
                            Dim soloModel = ManagerCircleModel.ClassifySnapshot(True, True, ExchangeDirectorySnapshot.Empty, "dev-self", state1, scopeBytes, Nothing, True, RemoteControlAccessMode.Personal)
                            Assert.False(soloModel.IsFallenOut)
                            Assert.False(soloModel.ShowRelinkNote)

                            ' Healthy-only circle (no peer ahead)
                            Dim snapHealthyOnly As New ExchangeDirectorySnapshot(1L, {peerOk}, Array.Empty(Of ExchangeResourceRecord)(), Array.Empty(Of ExchangeBroadcastRecord)())
                            Dim healthyOnlyModel = ManagerCircleModel.ClassifySnapshot(True, True, snapHealthyOnly, "dev-self", state1, scopeBytes, Nothing, True, RemoteControlAccessMode.Personal)
                            Assert.False(healthyOnlyModel.IsFallenOut)
                            Assert.False(healthyOnlyModel.ShowRelinkNote)

                            ' Co-fallen peers (linked.Count > 0 + peer ahead -> IsFallenOut = True, ShowRelinkNote = True, JW/C17)
                            Dim snapCoFallen As New ExchangeDirectorySnapshot(1L, {peerOk, peerAhead}, Array.Empty(Of ExchangeResourceRecord)(), Array.Empty(Of ExchangeBroadcastRecord)())
                            Dim coFallenModel = ManagerCircleModel.ClassifySnapshot(True, True, snapCoFallen, "dev-self", state1, scopeBytes, Nothing, True, RemoteControlAccessMode.Personal)
                            Assert.Single(coFallenModel.LinkedMembers)
                            Assert.True(coFallenModel.IsFallenOut)
                            Assert.True(coFallenModel.ShowRelinkNote)

                            ' Offline peer ahead also marks device behind
                            Dim snapOfflineAhead As New ExchangeDirectorySnapshot(1L, {peerOk, peerAheadOffline}, Array.Empty(Of ExchangeResourceRecord)(), Array.Empty(Of ExchangeBroadcastRecord)())
                            Dim offlineAheadModel = ManagerCircleModel.ClassifySnapshot(True, True, snapOfflineAhead, "dev-self", state1, scopeBytes, Nothing, True, RemoteControlAccessMode.Personal)
                            Assert.True(offlineAheadModel.IsFallenOut)
                            Assert.True(offlineAheadModel.ShowRelinkNote)

                            ' Current member (epoch 2) with all peers behind (epoch 1) shows NO relink note
                            Dim currentAllBehindModel = ManagerCircleModel.ClassifySnapshot(True, True, snapHealthyOnly, "dev-self", state2, scopeBytes, Nothing, True, RemoteControlAccessMode.Personal)
                            Assert.False(currentAllBehindModel.IsFallenOut)
                            Assert.False(currentAllBehindModel.ShowRelinkNote)

                            ' Different circleId: not behind, narrowed JR(3) sets ShowRelinkNote
                            Dim snapOther As New ExchangeDirectorySnapshot(1L, {peerOther}, Array.Empty(Of ExchangeResourceRecord)(), Array.Empty(Of ExchangeBroadcastRecord)())
                            Dim otherModel = ManagerCircleModel.ClassifySnapshot(True, True, snapOther, "dev-self", state1, scopeBytes, Nothing, True, RemoteControlAccessMode.Personal)
                            Assert.False(otherModel.IsFallenOut)
                            Assert.True(otherModel.ShowRelinkNote)

                            ' Removed peer
                            Dim snapRm As New ExchangeDirectorySnapshot(1L, {peerRm}, Array.Empty(Of ExchangeResourceRecord)(), Array.Empty(Of ExchangeBroadcastRecord)())
                            Assert.False(ManagerCircleModel.ClassifySnapshot(True, True, snapRm, "dev-self", stateWithRemoved, scopeBytes, Nothing, True, RemoteControlAccessMode.Personal).IsFallenOut)

                            ' Key-changed peer
                            Dim trust As New ExchangeMemorySealedTrustStore()
                            Assert.True(trust.Keep("dev-self", "dev-chg", oldKey.Kem))
                            Dim snapChg As New ExchangeDirectorySnapshot(1L, {peerChanged}, Array.Empty(Of ExchangeResourceRecord)(), Array.Empty(Of ExchangeBroadcastRecord)())
                            Assert.False(ManagerCircleModel.ClassifySnapshot(True, True, snapChg, "dev-self", state1, scopeBytes, trust, True, RemoteControlAccessMode.Personal).IsFallenOut)
                        End Using
                    End Using
                End Using
            End Using
        End Using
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

    ' --- FMSWIN-1493: remote folders-only hint --------------------------------------------------------------

    <Fact>
    Public Sub ClassifySnapshot_reports_folders_only_count_for_windows_peers_until_a_drive_is_open()
        Dim scopeBytes As Byte() = System.Text.Encoding.UTF8.GetBytes("srv:exchange.example.net:8443|login:family")
        Dim secret(ExchangeCircleConstants.CircleSecretBytes - 1) As Byte
        For i As Integer = 0 To secret.Length - 1
            secret(i) = CByte(i + 5)
        Next
        Dim state As ExchangeCircleState = Nothing
        Assert.True(ExchangeCircleState.TryCreate(
            ExchangeCircleCrypto.EncodeBase64Url(New Byte(15) {5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20}),
            secret, 1UI, String.Empty, Nothing, state))

        Using state
            Using winKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate()
                Using phoneKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate()
                    Dim caps As String() = {ExchangeCircleConstants.CapabilityE2e, ExchangeCircleConstants.CapabilityCircle}
                    Dim winDev As New ExchangeDeviceRecord("{}", "dev-win", "SZAMEDIA", ExchangeWire.ProductWindows, "1", "windows",
                                                           Array.Empty(Of String)(), ExchangeWire.PresenceOnline, String.Empty,
                                                           capabilities:=caps, e2eKem:=winKey.Kem,
                                                           circle:=ExchangeCircleCrypto.BuildCircleRecord(state, scopeBytes, "dev-win", winKey.PublicKey))
                    Dim phoneDev As New ExchangeDeviceRecord("{}", "dev-phone", "Pixel 8", "fms-android", "1", "android",
                                                             Array.Empty(Of String)(), ExchangeWire.PresenceOnline, String.Empty,
                                                             capabilities:=caps, e2eKem:=phoneKey.Kem,
                                                             circle:=ExchangeCircleCrypto.BuildCircleRecord(state, scopeBytes, "dev-phone", phoneKey.PublicKey))
                    Dim winFolders As ExchangeResourceRecord() = {
                        New ExchangeResourceRecord("{}", "r1", "dev-win", ExchangeWire.KindSftpShare, "Photos", ExchangeWire.PresenceOnline, String.Empty),
                        New ExchangeResourceRecord("{}", "r2", "dev-win", ExchangeWire.KindSftpShare, "Music", ExchangeWire.PresenceOnline, String.Empty),
                        New ExchangeResourceRecord("{}", "r3", "dev-win", ExchangeWire.KindSftpShare, "Video", ExchangeWire.PresenceOnline, String.Empty),
                        New ExchangeResourceRecord("{}", "r4", "dev-win", ExchangeWire.KindSftpShare, "Docs", ExchangeWire.PresenceOnline, String.Empty)}
                    Dim phoneFolders As ExchangeResourceRecord() = {
                        New ExchangeResourceRecord("{}", "p1", "dev-phone", ExchangeWire.KindSftpShare, "DCIM", ExchangeWire.PresenceOnline, String.Empty),
                        New ExchangeResourceRecord("{}", "p2", "dev-phone", ExchangeWire.KindSftpShare, "Download", ExchangeWire.PresenceOnline, String.Empty),
                        New ExchangeResourceRecord("{}", "p3", "dev-phone", ExchangeWire.KindSftpShare, "Movies", ExchangeWire.PresenceOnline, String.Empty),
                        New ExchangeResourceRecord("{}", "p4", "dev-phone", ExchangeWire.KindSftpShare, "Music", ExchangeWire.PresenceOnline, String.Empty)}

                    Dim savedLang As String = Localization.CurrentCode
                    Try
                        Localization.CurrentCode = "en"
                        Dim foldersOnlySnap As New ExchangeDirectorySnapshot(1L, {winDev, phoneDev}, winFolders.Concat(phoneFolders).ToArray(), Array.Empty(Of ExchangeBroadcastRecord)())
                        Dim model1 As ManagerMyDevicesSnapshot = ManagerCircleModel.ClassifySnapshot(
                            True, True, foldersOnlySnap, "dev-self", state, scopeBytes, Nothing, True, RemoteControlAccessMode.Personal)
                        Dim winItem1 As ManagerMyDeviceItem = model1.LinkedMembers.Single(Function(m) m.DeviceId = "dev-win")
                        Dim phoneItem1 As ManagerMyDeviceItem = model1.LinkedMembers.Single(Function(m) m.DeviceId = "dev-phone")
                        Assert.Equal(4, winItem1.FoldersOnlyCount)
                        Assert.Contains("4 folders, drives not open", winItem1.RowDescriptionText())
                        Assert.Equal(0, phoneItem1.FoldersOnlyCount)
                        Assert.DoesNotContain("drives not open", phoneItem1.RowDescriptionText())

                        Dim driveRes As New ExchangeResourceRecord("{}", "r-drive", "dev-win", ExchangeWire.KindSftpShare, "C",
                                                                   ExchangeWire.PresenceOnline, String.Empty,
                                                                   drive:=New ExchangeResourceDrive("C", "System", ExchangeResourceDrive.DriveTypeFixed))
                        Dim withDriveSnap As New ExchangeDirectorySnapshot(2L, {winDev, phoneDev}, winFolders.Concat({driveRes}).ToArray(), Array.Empty(Of ExchangeBroadcastRecord)())
                        Dim model2 As ManagerMyDevicesSnapshot = ManagerCircleModel.ClassifySnapshot(
                            True, True, withDriveSnap, "dev-self", state, scopeBytes, Nothing, True, RemoteControlAccessMode.Personal)
                        Dim winItem2 As ManagerMyDeviceItem = model2.LinkedMembers.Single(Function(m) m.DeviceId = "dev-win")
                        Assert.Equal(0, winItem2.FoldersOnlyCount)
                        Assert.DoesNotContain("drives not open", winItem2.RowDescriptionText())
                    Finally
                        Localization.CurrentCode = savedLang
                    End Try
                End Using
            End Using
        End Using
    End Sub

    <Fact>
    Public Sub ClassifySnapshot_keeps_offline_trusted_earlier_epoch_peer_in_my_devices_with_pending_update_text()
        Dim scopeBytes As Byte() = System.Text.Encoding.UTF8.GetBytes("srv:exchange.example.net:8443|login:family")
        Dim secret1(ExchangeCircleConstants.CircleSecretBytes - 1) As Byte
        Dim secret2(ExchangeCircleConstants.CircleSecretBytes - 1) As Byte
        For i As Integer = 0 To secret1.Length - 1
            secret1(i) = CByte(i + 1)
            secret2(i) = CByte(i + 33)
        Next
        Dim circleId As String = ExchangeCircleCrypto.EncodeBase64Url(New Byte(15) {2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17})
        Dim state1 As ExchangeCircleState = Nothing
        Dim state2 As ExchangeCircleState = Nothing
        Assert.True(ExchangeCircleState.TryCreate(circleId, secret1, 1UI, String.Empty, Nothing, state1))
        Assert.True(ExchangeCircleState.TryCreate(circleId, secret2, 2UI, String.Empty, {"dev-removed"}, state2,
                                                  trustedMemberIds:={"dev-trusted-off"}, prevEpoch:=1UI, prevCircleSecret:=secret1))
        Using state1
            Using state2
                Using offKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate(),
                      rmKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate(),
                      rogueKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate()
                    Dim caps As String() = {ExchangeCircleConstants.CapabilityE2e, ExchangeCircleConstants.CapabilityCircle}
                    Dim trustedOff As New ExchangeDeviceRecord("{}", "dev-trusted-off", "SZAMEDIA", ExchangeWire.ProductWindows, "1", "windows",
                                                                 Array.Empty(Of String)(), ExchangeWire.PresenceOffline, "2026-12-29T10:00:00Z",
                                                                 capabilities:=caps, e2eKem:=offKey.Kem,
                                                                 circle:=ExchangeCircleCrypto.BuildCircleRecord(state1, scopeBytes, "dev-trusted-off", offKey.PublicKey))
                    Dim removedPrev As New ExchangeDeviceRecord("{}", "dev-removed", "STAGING", ExchangeWire.ProductWindows, "1", "windows",
                                                                  Array.Empty(Of String)(), ExchangeWire.PresenceOffline, "2026-12-29T10:00:00Z",
                                                                  capabilities:=caps, e2eKem:=rmKey.Kem,
                                                                  circle:=ExchangeCircleCrypto.BuildCircleRecord(state1, scopeBytes, "dev-removed", rmKey.PublicKey))
                    Dim roguePrev As New ExchangeDeviceRecord("{}", "dev-rogue", "Rogue", ExchangeWire.ProductWindows, "1", "windows",
                                                                Array.Empty(Of String)(), ExchangeWire.PresenceOffline, "2026-12-29T10:00:00Z",
                                                                capabilities:=caps, e2eKem:=rogueKey.Kem,
                                                                circle:=New ExchangeCircleRecord(1, circleId, 1UI, ExchangeCircleCrypto.EncodeBase64Url(New Byte(31) {})))
                    Dim offRes As New ExchangeResourceRecord("{}", "res-off-1", "dev-trusted-off", ExchangeWire.KindSftpShare, "Photos", ExchangeWire.PresenceOffline, String.Empty)
                    Dim snap As New ExchangeDirectorySnapshot(1L, {trustedOff, removedPrev, roguePrev}, {offRes}, Array.Empty(Of ExchangeBroadcastRecord)())

                    Dim savedLang As String = Localization.CurrentCode
                    Try
                        Localization.CurrentCode = "en"
                        Dim model As ManagerMyDevicesSnapshot = ManagerCircleModel.ClassifySnapshot(
                            True, True, snap, "dev-self", state2, scopeBytes, Nothing, True, RemoteControlAccessMode.Personal)
                        Dim pending As ManagerMyDeviceItem = Assert.Single(model.LinkedMembers)
                        Assert.Equal("dev-trusted-off", pending.DeviceId)
                        Assert.Equal(ExchangeKitMyDeviceStatus.PendingSecretUpdate, pending.Status)
                        Assert.False(pending.HasOfferedStorage)
                        Assert.Equal(String.Empty, pending.PrimaryResourceId)
                        Assert.Equal(ExternalControlWords.PendingSecretUpdateOfflineText(), pending.PresenceText())
                        Assert.Equal(ExternalControlWords.PendingSecretUpdateOfflineText(), pending.RowDescriptionText())

                        Assert.Equal(2, model.UnlinkedPeers.Count)
                        Assert.Contains(model.UnlinkedPeers, Function(p) p.DeviceId = "dev-removed")
                        Assert.Contains(model.UnlinkedPeers, Function(p) p.DeviceId = "dev-rogue")
                    Finally
                        Localization.CurrentCode = savedLang
                    End Try
                End Using
            End Using
        End Using
    End Sub

    <Fact>
    Public Sub NoticeCoalescer_does_not_emit_false_added_notices_across_epoch_rotation_or_behind_startup()
        Dim coalescer As New ManagerJoinNoticeCoalescer()
        Dim d1 As New ManagerMyDeviceItem("d1", "MARK", ExchangeWire.ProductWindows, ExchangeWire.PresenceOnline, String.Empty, ExchangeKitMyDeviceStatus.LinkedMember, 1UI, False, String.Empty, True, True)
        Dim d1Pending As New ManagerMyDeviceItem("d1", "MARK", ExchangeWire.ProductWindows, ExchangeWire.PresenceOffline, String.Empty, ExchangeKitMyDeviceStatus.PendingSecretUpdate, 1UI, False, String.Empty, True, True)
        Dim d2 As New ManagerMyDeviceItem("d2", "W25", ExchangeWire.ProductWindows, ExchangeWire.PresenceOnline, String.Empty, ExchangeKitMyDeviceStatus.LinkedMember, 2UI, False, String.Empty, True, True)
        Dim d3 As New ManagerMyDeviceItem("d3", "HW11", ExchangeWire.ProductWindows, ExchangeWire.PresenceOnline, String.Empty, ExchangeKitMyDeviceStatus.LinkedMember, 2UI, False, String.Empty, True, True)
        Dim d4 As New ManagerMyDeviceItem("d4", "Phone", "fms-android", ExchangeWire.PresenceOnline, String.Empty, ExchangeKitMyDeviceStatus.LinkedMember, 2UI, False, String.Empty, True, True)
        Dim d5 As New ManagerMyDeviceItem("d5", "Tablet", "fms-android", ExchangeWire.PresenceOnline, String.Empty, ExchangeKitMyDeviceStatus.LinkedMember, 2UI, False, String.Empty, True, True)
        Dim d6 As New ManagerMyDeviceItem("d6", "New Laptop", ExchangeWire.ProductWindows, ExchangeWire.PresenceOnline, String.Empty, ExchangeKitMyDeviceStatus.LinkedMember, 2UI, False, String.Empty, True, True)

        ' Transient drop and return across epoch rotation does not re-announce existing member.
        Assert.Null(coalescer.Observe({d1}, {"d1"}, "c1"))
        Assert.Null(coalescer.Observe(Array.Empty(Of ManagerMyDeviceItem)(), {"d1"}, "c1"))
        Assert.Null(coalescer.Observe({d1Pending}, {"d1"}, "c1"))
        Assert.Null(coalescer.Observe({d1}, {"d1"}, "c1"))

        ' Cold start behind epoch seeds persisted trusted ids even when the initial snapshot has zero linked members.
        coalescer.Reset()
        Assert.Null(coalescer.Observe(Array.Empty(Of ManagerMyDeviceItem)(), {"d1", "d2", "d3", "d4", "d5"}, "c1"))
        Assert.Null(coalescer.Observe({d1, d2, d3, d4, d5}, {"d1", "d2", "d3", "d4", "d5"}, "c1"))

        ' Genuinely new member added alongside existing members still emits a single notice for d6 only.
        Dim added As ManagerJoinNotice = coalescer.Observe({d1, d2, d3, d4, d5, d6}, {"d1", "d2", "d3", "d4", "d5"}, "c1")
        Assert.NotNull(added)
        Assert.Equal(ExternalControlElementIds.NoticeDeviceAdded, added.ElementId)
        Assert.Equal("d6", added.TargetDeviceId)
    End Sub

    <Fact>
    Public Sub ClassifySnapshot_marks_older_build_with_kept_circle_record_as_too_old_without_relink_note()
        Dim scopeBytes As Byte() = System.Text.Encoding.UTF8.GetBytes("srv:exchange.example.net:8443|login:family")
        Dim secret(ExchangeCircleConstants.CircleSecretBytes - 1) As Byte
        For i As Integer = 0 To secret.Length - 1
            secret(i) = CByte(i + 1)
        Next
        Dim circleId As String = ExchangeCircleCrypto.EncodeBase64Url(New Byte(15) {1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16})
        Dim state As ExchangeCircleState = Nothing
        Assert.True(ExchangeCircleState.TryCreate(circleId, secret, 1UI, String.Empty, Nothing, state))
        Using state
            Using peerKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate()
                Dim recCircle As ExchangeCircleRecord = ExchangeCircleCrypto.BuildCircleRecord(state, scopeBytes, "dev-staging", peerKey.PublicKey)
                Dim oldBuildPeer As New ExchangeDeviceRecord("{}", "dev-staging", "STAGING", ExchangeWire.ProductWindows, "26.12.20.1850", "windows",
                                                             Array.Empty(Of String)(), ExchangeWire.PresenceOnline, String.Empty,
                                                             capabilities:={ExchangeCircleConstants.CapabilityE2e}, e2eKem:=peerKey.Kem,
                                                             circle:=recCircle)
                Dim snapOld As New ExchangeDirectorySnapshot(1L, {oldBuildPeer}, Array.Empty(Of ExchangeResourceRecord)(), Array.Empty(Of ExchangeBroadcastRecord)())
                Dim modelOld As ManagerMyDevicesSnapshot = ManagerCircleModel.ClassifySnapshot(
                    True, True, snapOld, "dev-self", state, scopeBytes, Nothing, True, RemoteControlAccessMode.Personal)
                Assert.Empty(modelOld.LinkedMembers)
                Dim unlinked As ManagerMyDeviceItem = Assert.Single(modelOld.UnlinkedPeers)
                Assert.Equal(ExchangeKitMyDeviceStatus.UpdateNeeded, unlinked.Status)
                Assert.True(unlinked.InOwnCircleWithoutCapability)
                Assert.False(unlinked.HasOfferedStorage)
                Assert.False(modelOld.IsFallenOut)
                Assert.False(modelOld.ShowRelinkNote)

                ' Returning newer build restores circle-v1 and verifies with no relink.
                Dim newBuildPeer As New ExchangeDeviceRecord("{}", "dev-staging", "STAGING", ExchangeWire.ProductWindows, "26.12.29.1406", "windows",
                                                             Array.Empty(Of String)(), ExchangeWire.PresenceOnline, String.Empty,
                                                             capabilities:={ExchangeCircleConstants.CapabilityE2e, ExchangeCircleConstants.CapabilityCircle}, e2eKem:=peerKey.Kem,
                                                             circle:=recCircle)
                Dim snapNew As New ExchangeDirectorySnapshot(2L, {newBuildPeer}, Array.Empty(Of ExchangeResourceRecord)(), Array.Empty(Of ExchangeBroadcastRecord)())
                Dim modelNew As ManagerMyDevicesSnapshot = ManagerCircleModel.ClassifySnapshot(
                    True, True, snapNew, "dev-self", state, scopeBytes, Nothing, True, RemoteControlAccessMode.Personal)
                Dim linked As ManagerMyDeviceItem = Assert.Single(modelNew.LinkedMembers)
                Assert.Equal(ExchangeKitMyDeviceStatus.LinkedMember, linked.Status)
                Assert.False(linked.InOwnCircleWithoutCapability)
                Assert.Empty(modelNew.UnlinkedPeers)
            End Using
        End Using
    End Sub

    <Fact>
    Public Sub NoticeCoalescer_never_announces_own_computer_siblings_but_records_them_and_announces_remote()
        Dim coalescer As New ManagerJoinNoticeCoalescer()
        Dim basePeer As New ManagerMyDeviceItem("d0", "W25", ExchangeWire.ProductWindows, ExchangeWire.PresenceOnline, String.Empty, ExchangeKitMyDeviceStatus.LinkedMember, 1UI, False, String.Empty, True, True)
        Dim selfViewer As New ManagerMyDeviceItem("d1", "STAGING (FMS Viewer)", ExchangeWire.ProductWindows, ExchangeWire.PresenceOnline, String.Empty, ExchangeKitMyDeviceStatus.LinkedMember, 1UI, False, String.Empty, True, True)
        Dim selfFileDo As New ManagerMyDeviceItem("d2", "STAGING (FileDO)", ExchangeWire.ProductWindows, ExchangeWire.PresenceOnline, String.Empty, ExchangeKitMyDeviceStatus.LinkedMember, 1UI, False, String.Empty, True, True)
        Dim remotePhone As New ManagerMyDeviceItem("d3", "Pixel 8", "fms-android", ExchangeWire.PresenceOnline, String.Empty, ExchangeKitMyDeviceStatus.LinkedMember, 1UI, False, String.Empty, True, True)

        Assert.Null(coalescer.Observe({basePeer}, ownComputerName:="STAGING (FMS Share)"))
        ' Sibling programs on own computer produce no notice.
        Assert.Null(coalescer.Observe({basePeer, selfViewer, selfFileDo}, ownComputerName:="STAGING (FMS Share)"))
        ' Remote device is announced; already-recorded siblings are not.
        Dim notice As ManagerJoinNotice = coalescer.Observe({basePeer, selfViewer, selfFileDo, remotePhone}, ownComputerName:="STAGING (FMS Share)")
        Assert.NotNull(notice)
        Assert.Equal(ExternalControlElementIds.NoticeDeviceAdded, notice.ElementId)
        Assert.Contains("Pixel 8", notice.Text)
        Assert.DoesNotContain("STAGING", notice.Text)
        Assert.Equal("d3", notice.TargetDeviceId)
    End Sub

End Class
