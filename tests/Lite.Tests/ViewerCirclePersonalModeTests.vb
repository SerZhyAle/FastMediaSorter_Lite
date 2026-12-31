#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Linq
Imports System.Security.Cryptography
Imports System.Text
Imports Xunit

''' <summary>FMSWIN-1318 (DEVICE-EXCHANGE 1.43 P6; REMOTE-CONTROL 0.29 rules 32, 35; WINDOW.md 0.29 section 4a):
''' Pure unit tests for viewer circle classification, item CX display labels, join-notice coalescing,
''' and personal-mode folder auto-attach/confirm policy.</summary>
<Collection("LocalizationState")>
Public NotInheritable Class ViewerCirclePersonalModeTests

    Private Shared Function NewTestKey() As ExchangeDeviceKey
        Return ExchangeDeviceKey.Generate()
    End Function

    Private Shared Function NewCircleState(circleId As String, secret As Byte(), epoch As UInteger) As ExchangeCircleState
        Dim state As ExchangeCircleState = Nothing
        Assert.True(ExchangeCircleState.TryCreate(circleId, secret, epoch, "", Nothing, state))
        Return state
    End Function

    Private Shared Function NewPeerDevice(deviceId As String, name As String, product As String,
                                          kem As String, presence As String,
                                          caps As String(), circleRec As ExchangeCircleRecord,
                                          Optional lastSeen As String = "2026-12-26T12:00:00Z") As ExchangeDeviceRecord
        Return New ExchangeDeviceRecord("{}", deviceId, name, product, "26.12.26", "windows",
                                        New String() {"resource-producer"}, presence, lastSeen,
                                        caps, kem, "", circleRec)
    End Function

    <Fact>
    Public Sub ClassifySnapshot_distinguishes_verified_linked_rogue_unlinked_and_pre_circle_peers()
        Dim scopeBytes As Byte() = Encoding.UTF8.GetBytes("test-scope")
        Dim secret(ExchangeCircleConstants.CircleSecretBytes - 1) As Byte
        RandomNumberGenerator.Fill(secret)
        Dim circleId As String = ExchangeIds.NewId()

        Using selfKey = NewTestKey(), peerWithStorageKey = NewTestKey(), peerNoStorageKey = NewTestKey(),
              rogueKey = NewTestKey(), oldKey = NewTestKey(), state = NewCircleState(circleId, secret, 2UI)
            Dim selfRec = NewPeerDevice("self-1", "Self PC", "fms-windows", selfKey.Kem, ExchangeWire.PresenceOnline,
                                        {ExchangeCircleConstants.CapabilityE2e, ExchangeCircleConstants.CapabilityCircle, ExchangeCommandDeclaration.Capability},
                                        ExchangeCircleCrypto.BuildCircleRecord(state, scopeBytes, "self-1", selfKey.Kem))
            Dim peerWithStorage = NewPeerDevice("peer-a", "Office PC", "fms-windows", peerWithStorageKey.Kem, ExchangeWire.PresenceOnline,
                                                {ExchangeCircleConstants.CapabilityE2e, ExchangeCircleConstants.CapabilityCircle, ExchangeCommandDeclaration.Capability},
                                                ExchangeCircleCrypto.BuildCircleRecord(state, scopeBytes, "peer-a", peerWithStorageKey.Kem))
            Dim peerNoStorage = NewPeerDevice("peer-b", "Phone", "fms-android", peerNoStorageKey.Kem, ExchangeWire.PresenceOffline,
                                              {ExchangeCircleConstants.CapabilityE2e, ExchangeCircleConstants.CapabilityCircle},
                                              ExchangeCircleCrypto.BuildCircleRecord(state, scopeBytes, "peer-b", peerNoStorageKey.Kem))
            ' Rogue server-added device carries a bad tag
            Dim badTag As New ExchangeCircleRecord(1, circleId, 2UI, Convert.ToBase64String(New Byte(31) {}))
            Dim roguePeer = NewPeerDevice("peer-rogue", "Rogue", "fms-windows", rogueKey.Kem, ExchangeWire.PresenceOnline,
                                          {ExchangeCircleConstants.CapabilityE2e, ExchangeCircleConstants.CapabilityCircle}, badTag)
            ' Pre-circle-v1 peer
            Dim oldPeer = NewPeerDevice("peer-old", "Legacy Phone", "fms-android", oldKey.Kem, ExchangeWire.PresenceOnline,
                                        {ExchangeCircleConstants.CapabilityE2e}, Nothing)

            Dim resOnline As New ExchangeResourceRecord("{}", "res-1", "peer-a", ExchangeWire.KindSftpShare, "Photos", ExchangeWire.PresenceOnline, "{}")
            Dim resRogue As New ExchangeResourceRecord("{}", "res-rogue", "peer-rogue", ExchangeWire.KindSftpShare, "Trap", ExchangeWire.PresenceOnline, "{}")
            Dim snap As New ExchangeDirectorySnapshot(1, {selfRec, peerWithStorage, peerNoStorage, roguePeer, oldPeer}, {resOnline, resRogue}, Array.Empty(Of ExchangeBroadcastRecord)(), Array.Empty(Of String)())

            Dim model As ViewerMyDevicesSnapshot = ViewerCircleModel.ClassifySnapshot(
                "entry-1", snap, "self-1", state, scopeBytes, Nothing,
                serverOffersCircle:=True, accessMode:=RemoteControlAccessMode.Personal)

            Assert.True(model.AnyCircleActive)
            Assert.False(model.ServerNeedsUpdate)
            Assert.False(model.ShowUpgradeOffer)
            Assert.Equal(2, model.LinkedMembers.Count)
            Assert.Equal("peer-a", model.LinkedMembers(0).DeviceId)
            Assert.True(model.LinkedMembers(0).HasOfferedStorage)
            Assert.Equal("res-1", model.LinkedMembers(0).PrimaryResourceId)
            Assert.Equal("peer-b", model.LinkedMembers(1).DeviceId)
            Assert.False(model.LinkedMembers(1).HasOfferedStorage)

            ' Rogue and old peers are strictly unlinked
            Assert.Equal(2, model.UnlinkedPeers.Count)
            Assert.Contains(model.UnlinkedPeers, Function(p) p.DeviceId = "peer-rogue" AndAlso p.Status = ExchangeKitMyDeviceStatus.UnlinkedAccountDevice)
            Assert.Contains(model.UnlinkedPeers, Function(p) p.DeviceId = "peer-old" AndAlso p.Status = ExchangeKitMyDeviceStatus.UpdateNeeded)

            ' Display labels use item CX product display names, never raw slugs
            Assert.Contains(ProductNames.Full, model.LinkedMembers(0).DisplayLabel())
            Assert.DoesNotContain("fms-windows", model.LinkedMembers(0).DisplayLabel())
            Assert.Contains("Fast Media Sorter & Organizer for Android", model.LinkedMembers(1).DisplayLabel())
            Assert.DoesNotContain("fms-android", model.LinkedMembers(1).DisplayLabel())

            ' Folder auto-attach selects only verified linked members' online non-PIN resources
            Dim autoIds As HashSet(Of String) = ViewerCircleFolderPolicy.SelectAutoAttachResourceIds(
                snap, "self-1", state, scopeBytes, Nothing)
            Assert.Equal({"res-1"}, autoIds.OrderBy(Function(x) x).ToArray())
        End Using
    End Sub

    <Fact>
    Public Sub ClassifySnapshot_sets_server_update_and_upgrade_offer_flags()
        Dim snap As New ExchangeDirectorySnapshot(1, Array.Empty(Of ExchangeDeviceRecord)(), Array.Empty(Of ExchangeResourceRecord)(), Array.Empty(Of ExchangeBroadcastRecord)(), Array.Empty(Of String)())

        Dim oldServer As ViewerMyDevicesSnapshot = ViewerCircleModel.ClassifySnapshot(
            "entry-1", snap, "self-1", Nothing, Nothing, Nothing,
            serverOffersCircle:=False, accessMode:=RemoteControlAccessMode.Strict)
        Assert.True(oldServer.ServerNeedsUpdate)
        Assert.False(oldServer.ShowUpgradeOffer)

        Dim unlinkedModern As ViewerMyDevicesSnapshot = ViewerCircleModel.ClassifySnapshot(
            "entry-1", snap, "self-1", Nothing, Nothing, Nothing,
            serverOffersCircle:=True, accessMode:=RemoteControlAccessMode.Strict)
        Assert.False(unlinkedModern.ServerNeedsUpdate)
        Assert.True(unlinkedModern.ShowUpgradeOffer)
    End Sub

    <Fact>
    Public Sub JoinNoticeCoalescer_seeds_silently_emits_single_with_remove_and_coalesces_multiple()
        Dim coalescer As New ViewerJoinNoticeCoalescer()
        Dim p1 As New ViewerMyDeviceItem("e1", "d1", "Home PC", "fms-windows", ExchangeWire.PresenceOnline, "", ExchangeKitMyDeviceStatus.LinkedMember, 1UI, True, "r1", True, True)
        Dim p2 As New ViewerMyDeviceItem("e1", "d2", "Pixel 8", "fms-android", ExchangeWire.PresenceOnline, "", ExchangeKitMyDeviceStatus.LinkedMember, 1UI, False, "", True, True)
        Dim p3 As New ViewerMyDeviceItem("e1", "d3", "Laptop", "fms-windows", ExchangeWire.PresenceOnline, "", ExchangeKitMyDeviceStatus.LinkedMember, 1UI, True, "r2", True, True)

        ' First call seeds without spam
        Assert.Null(coalescer.Observe("e1", {p1}))
        ' No change -> Nothing
        Assert.Null(coalescer.Observe("e1", {p1}))
        ' Single new member -> notice-device-added with remove action
        Dim singleJoin As ViewerJoinNotice = coalescer.Observe("e1", {p1, p2})
        Assert.NotNull(singleJoin)
        Assert.Equal(ExternalControlElementIds.NoticeDeviceAdded, singleJoin.ElementId)
        Assert.Equal(ExternalControlElementIds.NoticeDeviceAddedRemove, singleJoin.ActionElementId)
        Assert.Contains("Pixel 8", singleJoin.Text)

        ' Two new members at once -> coalesced notice-devices-added with Show (no Remove).
        coalescer.Reset("e1")
        Assert.Null(coalescer.Observe("e1", {p1}))
        Dim multiJoin As ViewerJoinNotice = coalescer.Observe("e1", {p1, p2, p3})
        Assert.NotNull(multiJoin)
        Assert.Equal(ExternalControlElementIds.NoticeDevicesAdded, multiJoin.ElementId)
        Assert.Equal(ExternalControlElementIds.NoticeDevicesAddedShow, multiJoin.ActionElementId)
        Assert.Equal(ExternalControlWords.Text(ExternalControlKeys.NoticeDevicesAddedShow), multiJoin.ActionCaption)
        Assert.Equal(String.Empty, multiJoin.TargetDeviceId)
        Assert.Contains("2", multiJoin.Text)
        Assert.Contains("Laptop", multiJoin.Text)
        Assert.Contains("Pixel 8", multiJoin.Text)

        ' Same-PC auto-join notice carries Undo
        Dim samePc As ViewerJoinNotice = ViewerJoinNoticeCoalescer.BuildSamePcJoinedNotice("e1", ProductNames.Compact)
        Assert.Equal(ExternalControlElementIds.NoticeSamePcJoined, samePc.ElementId)
        Assert.Equal(ExternalControlElementIds.NoticeSamePcUndo, samePc.ActionElementId)
        Assert.True(samePc.IsSamePc)
    End Sub

    <Fact>
    Public Sub JoinNoticeCoalescer_words_follow_computer_count_and_button_follows_record_count()
        Dim coalescer As New ViewerJoinNoticeCoalescer()
        Dim basePeer As New ViewerMyDeviceItem("e1", "d0", "Server", "fms-windows", ExchangeWire.PresenceOnline, "", ExchangeKitMyDeviceStatus.LinkedMember, 1UI, False, "", True, True)
        Dim hwViewer As New ViewerMyDeviceItem("e1", "d1", "HW11 - Fast Media Sorter & Sharing", "fms-windows", ExchangeWire.PresenceOnline, "", ExchangeKitMyDeviceStatus.LinkedMember, 1UI, False, "", True, True)
        Dim hwShare As New ViewerMyDeviceItem("e1", "d2", "HW11 - Share Manager", "fms-windows", ExchangeWire.PresenceOnline, "", ExchangeKitMyDeviceStatus.LinkedMember, 1UI, False, "", True, True)
        Dim pixel As New ViewerMyDeviceItem("e1", "d3", "Pixel 8", "fms-android", ExchangeWire.PresenceOnline, "", ExchangeKitMyDeviceStatus.LinkedMember, 1UI, False, "", True, True)

        ' Two programs on one computer: single-computer wording, Show button (no Remove).
        Assert.Null(coalescer.Observe("e1", {basePeer}))
        Dim twoProgs As ViewerJoinNotice = coalescer.Observe("e1", {basePeer, hwViewer, hwShare})
        Assert.NotNull(twoProgs)
        Assert.Equal(ExternalControlElementIds.NoticeDeviceAdded, twoProgs.ElementId)
        Assert.Contains("HW11", twoProgs.Text)
        Assert.Equal(ExternalControlElementIds.NoticeDevicesAddedShow, twoProgs.ActionElementId)
        Assert.Equal(String.Empty, twoProgs.TargetDeviceId)

        ' Three records across two computers: count 2, both computer names listed, Show button.
        coalescer.Reset("e1")
        Assert.Null(coalescer.Observe("e1", {basePeer}))
        Dim twoComputers As ViewerJoinNotice = coalescer.Observe("e1", {basePeer, hwViewer, hwShare, pixel})
        Assert.NotNull(twoComputers)
        Assert.Equal(ExternalControlElementIds.NoticeDevicesAdded, twoComputers.ElementId)
        Assert.Contains("2", twoComputers.Text)
        Assert.Contains("HW11", twoComputers.Text)
        Assert.Contains("Pixel 8", twoComputers.Text)
        Assert.Equal(ExternalControlElementIds.NoticeDevicesAddedShow, twoComputers.ActionElementId)
        Assert.Equal(String.Empty, twoComputers.TargetDeviceId)

        ' One record with program suffix: group title in text, full DeviceName preserved for confirm dialog.
        coalescer.Reset("e1")
        Assert.Null(coalescer.Observe("e1", {basePeer}))
        Dim oneProg As ViewerJoinNotice = coalescer.Observe("e1", {basePeer, hwShare})
        Assert.NotNull(oneProg)
        Assert.Equal(ExternalControlElementIds.NoticeDeviceAdded, oneProg.ElementId)
        Assert.Contains("HW11", oneProg.Text)
        Assert.Equal(ExternalControlElementIds.NoticeDeviceAddedRemove, oneProg.ActionElementId)
        Assert.Equal("d2", oneProg.TargetDeviceId)
        Assert.Equal("HW11 - Share Manager", oneProg.TargetDeviceName)
    End Sub

    <Fact>
    Public Sub JoinNoticeCoalescer_persists_known_members_across_restarts_and_forgets_removed()
        Dim dir As String = IO.Path.Combine(IO.Path.GetTempPath(), "fms-1563-viewer-" & Guid.NewGuid().ToString("N"))
        Try
            Dim store As New ExchangeCircleKnownMembersStore(dir)
            ' Pure reads create no directory or file.
            Assert.False(store.HasMemory("c1"))
            Assert.Empty(store.Load("c1"))
            Assert.False(IO.Directory.Exists(dir))

            Dim fourteen As New List(Of ViewerMyDeviceItem)()
            For i As Integer = 1 To 14
                fourteen.Add(New ViewerMyDeviceItem("e1", "d" & i.ToString(), "PC" & i.ToString(), "fms-windows", ExchangeWire.PresenceOnline, "", ExchangeKitMyDeviceStatus.LinkedMember, 1UI, False, "", True, True))
            Next
            Dim behindUnverified As New ViewerMyDeviceItem("e1", "d15", "OldPC", "fms-windows", ExchangeWire.PresenceOnline, "", ExchangeKitMyDeviceStatus.LinkedMember, 1UI, False, "", True, True)
            Dim brandNew As New ViewerMyDeviceItem("e1", "d16", "NewPhone", "fms-android", ExchangeWire.PresenceOnline, "", ExchangeKitMyDeviceStatus.LinkedMember, 1UI, False, "", True, True)

            ' W39: leave/re-link with 14 known devices + unverified same-circle record seeds silently.
            store.Clear()
            Dim first As New ViewerJoinNoticeCoalescer()
            Assert.Null(first.Observe("e1", fourteen, circleId:="c1", knownStore:=store, sameCircleMemberIds:=fourteen.Select(Function(x) x.DeviceId).Concat({"d15"})))

            ' Restart: unverified same-circle member verifies later without notice; brand-new member is announced once.
            Dim restarted As New ViewerJoinNoticeCoalescer()
            Dim reloadedStore As New ExchangeCircleKnownMembersStore(dir)
            Dim afterVerify As List(Of ViewerMyDeviceItem) = fourteen.Concat({behindUnverified}).ToList()
            Assert.Null(restarted.Observe("e1", afterVerify, circleId:="c1", knownStore:=reloadedStore, sameCircleMemberIds:=afterVerify.Select(Function(x) x.DeviceId)))

            Dim withNew As List(Of ViewerMyDeviceItem) = afterVerify.Concat({brandNew}).ToList()
            Dim added As ViewerJoinNotice = restarted.Observe("e1", withNew, circleId:="c1", knownStore:=reloadedStore, sameCircleMemberIds:=withNew.Select(Function(x) x.DeviceId))
            Assert.NotNull(added)
            Assert.Equal("d16", added.TargetDeviceId)
            Assert.Equal(ExternalControlElementIds.NoticeDeviceAddedRemove, added.ActionElementId)

            ' Second restart: brandNew is already remembered -> silent.
            Dim restarted2 As New ViewerJoinNoticeCoalescer()
            Dim reloadedStore2 As New ExchangeCircleKnownMembersStore(dir)
            Assert.Null(restarted2.Observe("e1", withNew, circleId:="c1", knownStore:=reloadedStore2, sameCircleMemberIds:=withNew.Select(Function(x) x.DeviceId)))

            ' Removed device is forgotten; re-linking it is announced.
            restarted2.Forget("e1", "d16")
            reloadedStore2.Forget("d16")
            Assert.Null(restarted2.Observe("e1", afterVerify, circleId:="c1", knownStore:=reloadedStore2, sameCircleMemberIds:=afterVerify.Select(Function(x) x.DeviceId), removedMemberIds:={"d16"}))
            Dim reAdded As ViewerJoinNotice = restarted2.Observe("e1", withNew, circleId:="c1", knownStore:=reloadedStore2, sameCircleMemberIds:=withNew.Select(Function(x) x.DeviceId))
            Assert.NotNull(reAdded)
            Assert.Equal("d16", reAdded.TargetDeviceId)
        Finally
            If IO.Directory.Exists(dir) Then IO.Directory.Delete(dir, True)
        End Try
    End Sub

    <Fact>
    Public Sub FolderPolicy_preserves_strict_and_skips_confirm_only_for_verified_non_pin_personal_members()
        Assert.False(ViewerCircleFolderPolicy.ShouldAutoAttachInPersonalMode(RemoteControlAccessMode.Strict, False, False))
        Assert.False(ViewerCircleFolderPolicy.ShouldAutoAttachInPersonalMode(RemoteControlAccessMode.Personal, False, False))
        Assert.True(ViewerCircleFolderPolicy.ShouldAutoAttachInPersonalMode(RemoteControlAccessMode.Strict, False, True))
        Assert.True(ViewerCircleFolderPolicy.ShouldAutoAttachInPersonalMode(RemoteControlAccessMode.Personal, True, False))

        Assert.False(ViewerCircleFolderPolicy.ShouldSkipManualAttachConfirm(RemoteControlAccessMode.Strict, True, True, False))
        Assert.False(ViewerCircleFolderPolicy.ShouldSkipManualAttachConfirm(RemoteControlAccessMode.Personal, False, True, False))
        Assert.False(ViewerCircleFolderPolicy.ShouldSkipManualAttachConfirm(RemoteControlAccessMode.Personal, True, False, False))
        Assert.False(ViewerCircleFolderPolicy.ShouldSkipManualAttachConfirm(RemoteControlAccessMode.Personal, True, True, True))
        Assert.True(ViewerCircleFolderPolicy.ShouldSkipManualAttachConfirm(RemoteControlAccessMode.Personal, True, True, False))
    End Sub

    <Fact>
    Public Sub GroupSnapshot_groups_linked_by_computer_with_this_computer_first_and_keeps_unlinked_apart()
        Dim ownPeer As New ViewerMyDeviceItem("e1", "d-own", "Zed PC (FMS Share)", "fms-windows", ExchangeWire.PresenceOnline, "",
                                              ExchangeKitMyDeviceStatus.LinkedMember, 2UI, False, "", True, True)
        Dim boxViewer As New ViewerMyDeviceItem("e1", "d-bv", "Box (FMS Viewer)", "fms-windows", ExchangeWire.PresenceOnline, "",
                                                ExchangeKitMyDeviceStatus.LinkedMember, 2UI, True, "r1", True, True)
        Dim boxCyrFlip As New ViewerMyDeviceItem("e1", "d-bc", "Box (CyrFlip)", "cyrflip", ExchangeWire.PresenceOnline, "",
                                                 ExchangeKitMyDeviceStatus.LinkedMember, 2UI, False, "", True, True)
        Dim phone1 As New ViewerMyDeviceItem("e1", "d-p1", "Pixel 8", "fms-android", ExchangeWire.PresenceOnline, "",
                                             ExchangeKitMyDeviceStatus.LinkedMember, 2UI, False, "", True, True)
        Dim phone2 As New ViewerMyDeviceItem("e1", "d-p2", "Pixel 8", "fms-android", ExchangeWire.PresenceOffline, "",
                                             ExchangeKitMyDeviceStatus.LinkedMember, 2UI, False, "", True, True)
        Dim rogue As New ViewerMyDeviceItem("e1", "d-r", "Old PC (FMS Share)", "fms-windows", ExchangeWire.PresenceOffline, "",
                                            ExchangeKitMyDeviceStatus.UnlinkedAccountDevice, 0UI, False, "", False, False)
        Dim legacy As New ViewerMyDeviceItem("e1", "d-u", "Legacy Phone", "fms-android", ExchangeWire.PresenceOnline, "",
                                             ExchangeKitMyDeviceStatus.UpdateNeeded, 0UI, False, "", False, False)
        Dim changed As New ViewerMyDeviceItem("e1", "d-k", "Alpha Tablet", "fms-android", ExchangeWire.PresenceOffline, "",
                                              ExchangeKitMyDeviceStatus.KeyChanged, 0UI, False, "", False, False)

        Dim snap As New ViewerMyDevicesSnapshot(
            1, True, RemoteControlAccessMode.Personal, False, False,
            {boxViewer, phone1, ownPeer, boxCyrFlip, phone2}, {rogue, legacy, changed}, "e1", "Zed PC (FMS Viewer)")
        Dim grouped = ViewerCircleModel.GroupSnapshot(snap, "Other PC")

        Assert.Equal({"Zed PC", "Box", "Pixel 8"}, grouped.Groups.Select(Function(g) g.Title).ToArray())
        Assert.True(grouped.Groups(0).IsThisComputer)
        Assert.Equal({"d-bc", "d-bv"}, grouped.Groups(1).Members.Select(Function(m) m.DeviceId).ToArray())
        Assert.Equal({"d-p1"}, grouped.Groups(2).Members.Select(Function(m) m.DeviceId).ToArray())
        Assert.Equal({"d-p2"}, grouped.FoldedDuplicates.Select(Function(m) m.DeviceId).ToArray())
        Assert.Equal({"d-k", "d-u", "d-r"}, grouped.NotLinked.Select(Function(m) m.DeviceId).ToArray())

        Dim emptyGrouped = ViewerCircleModel.GroupSnapshot(ViewerMyDevicesSnapshot.Empty, "PC")
        Assert.Empty(emptyGrouped.Groups)
        Assert.Empty(emptyGrouped.NotLinked)
    End Sub

    <Fact>
    Public Sub ClassifySnapshot_and_MergeSnapshots_propagate_own_device_name()
        Dim scopeBytes As Byte() = Encoding.UTF8.GetBytes("test-scope")
        Dim secret(ExchangeCircleConstants.CircleSecretBytes - 1) As Byte
        RandomNumberGenerator.Fill(secret)
        Dim circleId As String = ExchangeIds.NewId()
        Using selfKey = NewTestKey(), state = NewCircleState(circleId, secret, 1UI)
            Dim selfRec = NewPeerDevice("self-1", "MARK (FMS Viewer)", "fms-windows", selfKey.Kem, ExchangeWire.PresenceOnline,
                                        {ExchangeCircleConstants.CapabilityE2e, ExchangeCircleConstants.CapabilityCircle},
                                        ExchangeCircleCrypto.BuildCircleRecord(state, scopeBytes, "self-1", selfKey.Kem))
            Dim snap As New ExchangeDirectorySnapshot(1, {selfRec}, Array.Empty(Of ExchangeResourceRecord)(),
                                                      Array.Empty(Of ExchangeBroadcastRecord)(), Array.Empty(Of String)())
            Dim classified = ViewerCircleModel.ClassifySnapshot("e1", snap, "self-1", state, scopeBytes, Nothing,
                                                                serverOffersCircle:=True, accessMode:=RemoteControlAccessMode.Personal)
            Assert.Equal("MARK (FMS Viewer)", classified.OwnDeviceName)

            Dim merged = ViewerCircleModel.MergeSnapshots(2, RemoteControlAccessMode.Personal,
                                                          {ViewerMyDevicesSnapshot.Empty, classified})
            Assert.Equal("MARK (FMS Viewer)", merged.OwnDeviceName)
        End Using
    End Sub

    <Fact>
    Public Sub AddCommand_shows_folders_only_when_linked_and_personal()
        Assert.True(ViewerReachPolicy.AddCommandShowsFolders(RemoteControlAccessMode.Personal, hasActiveCircle:=True))
        Assert.False(ViewerReachPolicy.AddCommandShowsFolders(RemoteControlAccessMode.Personal, hasActiveCircle:=False))
        Assert.False(ViewerReachPolicy.AddCommandShowsFolders(RemoteControlAccessMode.Strict, hasActiveCircle:=True))
    End Sub

    <Fact>
    Public Sub StartActions_follow_the_open_folder_and_the_exchange_gate()
        Assert.Equal(ViewerStartActions.None, ViewerReachPolicy.StartActions(folderOpen:=True, exchangeOn:=True))
        Assert.Equal(ViewerStartActions.OpenFolder Or ViewerStartActions.ShortcutsLink,
                     ViewerReachPolicy.StartActions(folderOpen:=False, exchangeOn:=False))
        Assert.Equal(ViewerStartActions.OpenFolder Or ViewerStartActions.OtherComputerFiles Or ViewerStartActions.ShortcutsLink,
                     ViewerReachPolicy.StartActions(folderOpen:=False, exchangeOn:=True))
    End Sub

    <Fact>
    Public Sub First_start_with_empty_profile_shows_start_screen_without_legacy_help_wall()
        For Each firstRun As String In New String() {Nothing, "", "1", "0"}
            Assert.False(ViewerReachPolicy.ShowLegacyFirstRunHelpWall(firstRun, hasFileArgument:=False))
            Assert.False(ViewerReachPolicy.ShowLegacyFirstRunHelpWall(firstRun, hasFileArgument:=True))
            Assert.True(ViewerReachPolicy.FirstStartShowsStartScreen(hasOpenFolder:=False, hasFileArgument:=False, firstRunSetting:=firstRun))
            Assert.False(ViewerReachPolicy.FirstStartShowsStartScreen(hasOpenFolder:=True, hasFileArgument:=False, firstRunSetting:=firstRun))
            Assert.False(ViewerReachPolicy.FirstStartShowsStartScreen(hasOpenFolder:=False, hasFileArgument:=True, firstRunSetting:=firstRun))
        Next
    End Sub

    <Fact>
    Public Sub ClassifySnapshot_sets_IsFallenOut_only_when_online_local_circle_has_zero_verified_peers_and_same_circle_peer_ahead()
        Dim scopeBytes As Byte() = Encoding.UTF8.GetBytes("test-scope")
        Dim secret1(ExchangeCircleConstants.CircleSecretBytes - 1) As Byte
        Dim secret2(ExchangeCircleConstants.CircleSecretBytes - 1) As Byte
        RandomNumberGenerator.Fill(secret1)
        RandomNumberGenerator.Fill(secret2)
        Dim circleId As String = ExchangeIds.NewId()
        Dim otherCircleId As String = ExchangeIds.NewId()
        Dim caps As String() = {ExchangeCircleConstants.CapabilityE2e, ExchangeCircleConstants.CapabilityCircle}

        Using selfKey = NewTestKey(), peerKey = NewTestKey(), healthyKey = NewTestKey(),
              otherKey = NewTestKey(), removedKey = NewTestKey(), changedKey = NewTestKey(),
              state1 = NewCircleState(circleId, secret1, 1UI),
              state2 = NewCircleState(circleId, secret2, 2UI),
              otherState = NewCircleState(otherCircleId, secret2, 2UI)
            Dim peerAhead = NewPeerDevice("peer-ahead", "Office PC", "fms-windows", peerKey.Kem, ExchangeWire.PresenceOnline,
                                          caps, ExchangeCircleCrypto.BuildCircleRecord(state2, scopeBytes, "peer-ahead", peerKey.Kem))
            Dim peerAheadOffline = NewPeerDevice("peer-ahead-off", "Home PC", "fms-windows", peerKey.Kem, ExchangeWire.PresenceOffline,
                                                 caps, ExchangeCircleCrypto.BuildCircleRecord(state2, scopeBytes, "peer-ahead-off", peerKey.Kem))
            Dim peerHealthy = NewPeerDevice("peer-ok", "Laptop", "fms-windows", healthyKey.Kem, ExchangeWire.PresenceOnline,
                                            caps, ExchangeCircleCrypto.BuildCircleRecord(state1, scopeBytes, "peer-ok", healthyKey.Kem))
            Dim peerOtherCircle = NewPeerDevice("peer-other", "Other", "fms-windows", otherKey.Kem, ExchangeWire.PresenceOnline,
                                                caps, ExchangeCircleCrypto.BuildCircleRecord(otherState, scopeBytes, "peer-other", otherKey.Kem))
            Dim peerRemoved = NewPeerDevice("peer-rm", "Removed", "fms-windows", removedKey.Kem, ExchangeWire.PresenceOnline,
                                            caps, ExchangeCircleCrypto.BuildCircleRecord(state2, scopeBytes, "peer-rm", removedKey.Kem))
            Dim peerChanged = NewPeerDevice("peer-chg", "Changed", "fms-windows", peerKey.Kem, ExchangeWire.PresenceOnline,
                                            caps, ExchangeCircleCrypto.BuildCircleRecord(state2, scopeBytes, "peer-chg", peerKey.Kem))

            Dim snapAhead = New ExchangeDirectorySnapshot(1, {peerAhead}, Array.Empty(Of ExchangeResourceRecord)(), Array.Empty(Of ExchangeBroadcastRecord)(), Array.Empty(Of String)())
            Dim aheadModel = ViewerCircleModel.ClassifySnapshot("e1", snapAhead, "self-1", state1, scopeBytes, Nothing, True, RemoteControlAccessMode.Personal, isOnline:=True)
            Assert.True(aheadModel.IsFallenOut)
            Assert.True(aheadModel.ShowRelinkNote)
            Assert.False(ViewerCircleModel.ClassifySnapshot("e1", snapAhead, "self-1", state1, scopeBytes, Nothing, True, RemoteControlAccessMode.Personal, isOnline:=False).IsFallenOut)
            Assert.False(ViewerCircleModel.ClassifySnapshot("e1", snapAhead, "self-1", Nothing, scopeBytes, Nothing, True, RemoteControlAccessMode.Strict, isOnline:=True).IsFallenOut)
            ' Clears once repaired/rejoined to epoch 2
            Dim repairedModel = ViewerCircleModel.ClassifySnapshot("e1", snapAhead, "self-1", state2, scopeBytes, Nothing, True, RemoteControlAccessMode.Personal, isOnline:=True)
            Assert.False(repairedModel.IsFallenOut)
            Assert.False(repairedModel.ShowRelinkNote)

            ' Solo device (no peers)
            Dim snapSolo = New ExchangeDirectorySnapshot(1, Array.Empty(Of ExchangeDeviceRecord)(), Array.Empty(Of ExchangeResourceRecord)(), Array.Empty(Of ExchangeBroadcastRecord)(), Array.Empty(Of String)())
            Dim soloModel = ViewerCircleModel.ClassifySnapshot("e1", snapSolo, "self-1", state1, scopeBytes, Nothing, True, RemoteControlAccessMode.Personal, isOnline:=True)
            Assert.False(soloModel.IsFallenOut)
            Assert.False(soloModel.ShowRelinkNote)

            ' Healthy-only circle (no peer ahead)
            Dim snapHealthyOnly = New ExchangeDirectorySnapshot(1, {peerHealthy}, Array.Empty(Of ExchangeResourceRecord)(), Array.Empty(Of ExchangeBroadcastRecord)(), Array.Empty(Of String)())
            Dim healthyOnlyModel = ViewerCircleModel.ClassifySnapshot("e1", snapHealthyOnly, "self-1", state1, scopeBytes, Nothing, True, RemoteControlAccessMode.Personal, isOnline:=True)
            Assert.False(healthyOnlyModel.IsFallenOut)
            Assert.False(healthyOnlyModel.ShowRelinkNote)

            ' Co-fallen peers (linked.Count > 0 + peer ahead -> IsFallenOut = True, ShowRelinkNote = True, JW/C17)
            Dim snapCoFallen = New ExchangeDirectorySnapshot(1, {peerHealthy, peerAhead}, Array.Empty(Of ExchangeResourceRecord)(), Array.Empty(Of ExchangeBroadcastRecord)(), Array.Empty(Of String)())
            Dim coFallenModel = ViewerCircleModel.ClassifySnapshot("e1", snapCoFallen, "self-1", state1, scopeBytes, Nothing, True, RemoteControlAccessMode.Personal, isOnline:=True)
            Assert.Single(coFallenModel.LinkedMembers)
            Assert.True(coFallenModel.IsFallenOut)
            Assert.True(coFallenModel.ShowRelinkNote)

            ' Offline peer ahead also marks device behind
            Dim snapOfflineAhead = New ExchangeDirectorySnapshot(1, {peerHealthy, peerAheadOffline}, Array.Empty(Of ExchangeResourceRecord)(), Array.Empty(Of ExchangeBroadcastRecord)(), Array.Empty(Of String)())
            Dim offlineAheadModel = ViewerCircleModel.ClassifySnapshot("e1", snapOfflineAhead, "self-1", state1, scopeBytes, Nothing, True, RemoteControlAccessMode.Personal, isOnline:=True)
            Assert.True(offlineAheadModel.IsFallenOut)
            Assert.True(offlineAheadModel.ShowRelinkNote)

            ' Current member (epoch 2) with all peers behind (epoch 1) shows NO relink note
            Dim currentAllBehindModel = ViewerCircleModel.ClassifySnapshot("e1", snapHealthyOnly, "self-1", state2, scopeBytes, Nothing, True, RemoteControlAccessMode.Personal, isOnline:=True)
            Assert.False(currentAllBehindModel.IsFallenOut)
            Assert.False(currentAllBehindModel.ShowRelinkNote)

            ' Different circleId at higher epoch: not behind, narrowed JR(3) sets ShowRelinkNote
            Dim snapOther = New ExchangeDirectorySnapshot(1, {peerOtherCircle}, Array.Empty(Of ExchangeResourceRecord)(), Array.Empty(Of ExchangeBroadcastRecord)(), Array.Empty(Of String)())
            Dim otherModel = ViewerCircleModel.ClassifySnapshot("e1", snapOther, "self-1", state1, scopeBytes, Nothing, True, RemoteControlAccessMode.Personal, isOnline:=True)
            Assert.False(otherModel.IsFallenOut)
            Assert.True(otherModel.ShowRelinkNote)

            ' Removed peer at higher epoch
            Dim stateWithRemoved As ExchangeCircleState = Nothing
            Assert.True(ExchangeCircleState.TryCreate(circleId, secret1, 1UI, "", {"peer-rm"}, stateWithRemoved))
            Using stateWithRemoved
                Dim snapRemoved = New ExchangeDirectorySnapshot(1, {peerRemoved}, Array.Empty(Of ExchangeResourceRecord)(), Array.Empty(Of ExchangeBroadcastRecord)(), Array.Empty(Of String)())
                Assert.False(ViewerCircleModel.ClassifySnapshot("e1", snapRemoved, "self-1", stateWithRemoved, scopeBytes, Nothing, True, RemoteControlAccessMode.Personal, isOnline:=True).IsFallenOut)
            End Using

            ' Key-changed peer at higher epoch
            Dim trust As New ExchangeMemorySealedTrustStore()
            Assert.True(trust.Keep("self-1", "peer-chg", changedKey.Kem))
            Dim snapChanged = New ExchangeDirectorySnapshot(1, {peerChanged}, Array.Empty(Of ExchangeResourceRecord)(), Array.Empty(Of ExchangeBroadcastRecord)(), Array.Empty(Of String)())
            Assert.False(ViewerCircleModel.ClassifySnapshot("e1", snapChanged, "self-1", state1, scopeBytes, trust, True, RemoteControlAccessMode.Personal, isOnline:=True).IsFallenOut)
        End Using
    End Sub

    <Fact>
    Public Sub MergeSnapshots_propagates_IsFallenOut_when_any_entry_fell_out()
        Dim healthy As New ViewerMyDevicesSnapshot(1, True, RemoteControlAccessMode.Personal, False, False,
                                                   Array.Empty(Of ViewerMyDeviceItem)(), Array.Empty(Of ViewerMyDeviceItem)(), "e1", isFallenOut:=False, showRelinkNote:=False)
        Dim relinkOnly As New ViewerMyDevicesSnapshot(1, True, RemoteControlAccessMode.Personal, False, False,
                                                      Array.Empty(Of ViewerMyDeviceItem)(), Array.Empty(Of ViewerMyDeviceItem)(), "e3", isFallenOut:=False, showRelinkNote:=True)
        Dim fallen As New ViewerMyDevicesSnapshot(1, True, RemoteControlAccessMode.Personal, False, False,
                                                  Array.Empty(Of ViewerMyDeviceItem)(), Array.Empty(Of ViewerMyDeviceItem)(), "e2", isFallenOut:=True, showRelinkNote:=True)
        Assert.False(ViewerCircleModel.MergeSnapshots(1, RemoteControlAccessMode.Personal, {healthy}).IsFallenOut)
        Assert.False(ViewerCircleModel.MergeSnapshots(1, RemoteControlAccessMode.Personal, {healthy}).ShowRelinkNote)
        Assert.False(ViewerCircleModel.MergeSnapshots(2, RemoteControlAccessMode.Personal, {healthy, relinkOnly}).IsFallenOut)
        Assert.True(ViewerCircleModel.MergeSnapshots(2, RemoteControlAccessMode.Personal, {healthy, relinkOnly}).ShowRelinkNote)
        Assert.True(ViewerCircleModel.MergeSnapshots(2, RemoteControlAccessMode.Personal, {healthy, fallen}).IsFallenOut)
        Assert.True(ViewerCircleModel.MergeSnapshots(2, RemoteControlAccessMode.Personal, {healthy, fallen}).ShowRelinkNote)
    End Sub

    <Fact>
    Public Sub ClassifySnapshot_reports_folders_only_count_for_windows_peers_until_a_drive_is_open()
        Dim scopeBytes As Byte() = Encoding.UTF8.GetBytes("test-scope-1493")
        Dim secret(ExchangeCircleConstants.CircleSecretBytes - 1) As Byte
        RandomNumberGenerator.Fill(secret)
        Dim circleId As String = ExchangeIds.NewId()
        Dim caps As String() = {ExchangeCircleConstants.CapabilityE2e, ExchangeCircleConstants.CapabilityCircle}

        Using winKey = NewTestKey(), phoneKey = NewTestKey(), state = NewCircleState(circleId, secret, 1UI)
            Dim winDev = NewPeerDevice("peer-win", "SZAMEDIA", "fms-windows", winKey.Kem, ExchangeWire.PresenceOnline,
                                       caps, ExchangeCircleCrypto.BuildCircleRecord(state, scopeBytes, "peer-win", winKey.Kem))
            Dim phoneDev = NewPeerDevice("peer-phone", "Pixel 8", "fms-android", phoneKey.Kem, ExchangeWire.PresenceOnline,
                                         caps, ExchangeCircleCrypto.BuildCircleRecord(state, scopeBytes, "peer-phone", phoneKey.Kem))
            Dim winFolders As ExchangeResourceRecord() = {
                New ExchangeResourceRecord("{}", "r1", "peer-win", ExchangeWire.KindSftpShare, "Photos", ExchangeWire.PresenceOnline, String.Empty),
                New ExchangeResourceRecord("{}", "r2", "peer-win", ExchangeWire.KindSftpShare, "Music", ExchangeWire.PresenceOnline, String.Empty),
                New ExchangeResourceRecord("{}", "r3", "peer-win", ExchangeWire.KindSftpShare, "Video", ExchangeWire.PresenceOnline, String.Empty),
                New ExchangeResourceRecord("{}", "r4", "peer-win", ExchangeWire.KindSftpShare, "Docs", ExchangeWire.PresenceOnline, String.Empty)}
            Dim phoneFolders As ExchangeResourceRecord() = {
                New ExchangeResourceRecord("{}", "p1", "peer-phone", ExchangeWire.KindSftpShare, "DCIM", ExchangeWire.PresenceOnline, String.Empty),
                New ExchangeResourceRecord("{}", "p2", "peer-phone", ExchangeWire.KindSftpShare, "Download", ExchangeWire.PresenceOnline, String.Empty),
                New ExchangeResourceRecord("{}", "p3", "peer-phone", ExchangeWire.KindSftpShare, "Movies", ExchangeWire.PresenceOnline, String.Empty),
                New ExchangeResourceRecord("{}", "p4", "peer-phone", ExchangeWire.KindSftpShare, "Music", ExchangeWire.PresenceOnline, String.Empty)}

            Dim savedLang As String = Localization.CurrentCode
            Try
                Localization.CurrentCode = "en"
                Dim foldersOnlySnap = New ExchangeDirectorySnapshot(1, {winDev, phoneDev}, winFolders.Concat(phoneFolders).ToArray(),
                                                                    Array.Empty(Of ExchangeBroadcastRecord)(), Array.Empty(Of String)())
                Dim model1 = ViewerCircleModel.ClassifySnapshot("e1", foldersOnlySnap, "self-1", state, scopeBytes, Nothing, True, RemoteControlAccessMode.Personal)
                Dim winItem1 = model1.LinkedMembers.Single(Function(m) m.DeviceId = "peer-win")
                Dim phoneItem1 = model1.LinkedMembers.Single(Function(m) m.DeviceId = "peer-phone")
                Assert.Equal(4, winItem1.FoldersOnlyCount)
                Assert.Contains("4 folders, drives not open", winItem1.RowDescriptionText())
                Assert.Equal(0, phoneItem1.FoldersOnlyCount)
                Assert.DoesNotContain("drives not open", phoneItem1.RowDescriptionText())

                Dim driveRes = New ExchangeResourceRecord("{}", "r-drive", "peer-win", ExchangeWire.KindSftpShare, "C",
                                                          ExchangeWire.PresenceOnline, String.Empty,
                                                          drive:=New ExchangeResourceDrive("C", "System", ExchangeResourceDrive.DriveTypeFixed))
                Dim withDriveSnap = New ExchangeDirectorySnapshot(2, {winDev, phoneDev}, winFolders.Concat({driveRes}).ToArray(),
                                                                  Array.Empty(Of ExchangeBroadcastRecord)(), Array.Empty(Of String)())
                Dim model2 = ViewerCircleModel.ClassifySnapshot("e1", withDriveSnap, "self-1", state, scopeBytes, Nothing, True, RemoteControlAccessMode.Personal)
                Dim winItem2 = model2.LinkedMembers.Single(Function(m) m.DeviceId = "peer-win")
                Assert.Equal(0, winItem2.FoldersOnlyCount)
                Assert.DoesNotContain("drives not open", winItem2.RowDescriptionText())
            Finally
                Localization.CurrentCode = savedLang
            End Try
        End Using
    End Sub

    <Fact>
    Public Sub ClassifySnapshot_and_GroupSnapshot_keep_pending_secret_update_peer_in_my_devices_without_auto_attach()
        Dim scopeBytes As Byte() = Encoding.UTF8.GetBytes("test-scope-1536")
        Dim secret1(ExchangeCircleConstants.CircleSecretBytes - 1) As Byte
        Dim secret2(ExchangeCircleConstants.CircleSecretBytes - 1) As Byte
        RandomNumberGenerator.Fill(secret1)
        RandomNumberGenerator.Fill(secret2)
        Dim circleId As String = ExchangeIds.NewId()
        Dim caps As String() = {ExchangeCircleConstants.CapabilityE2e, ExchangeCircleConstants.CapabilityCircle}

        Dim state2 As ExchangeCircleState = Nothing
        Assert.True(ExchangeCircleState.TryCreate(circleId, secret2, 2UI, "", New String() {"peer-rm"}, state2,
                                                  trustedMemberIds:={"peer-off"}, prevEpoch:=1UI, prevCircleSecret:=secret1))
        Using state2
            Using state1 = NewCircleState(circleId, secret1, 1UI),
                  offKey = NewTestKey(), rmKey = NewTestKey()
                Dim offDev = NewPeerDevice("peer-off", "SZAMEDIA", "fms-windows", offKey.Kem, ExchangeWire.PresenceOffline,
                                           caps, ExchangeCircleCrypto.BuildCircleRecord(state1, scopeBytes, "peer-off", offKey.Kem))
                Dim rmDev = NewPeerDevice("peer-rm", "STAGING", "fms-windows", rmKey.Kem, ExchangeWire.PresenceOffline,
                                          caps, ExchangeCircleCrypto.BuildCircleRecord(state1, scopeBytes, "peer-rm", rmKey.Kem))
                Dim offRes As New ExchangeResourceRecord("{}", "res-off", "peer-off", ExchangeWire.KindSftpShare, "Photos", ExchangeWire.PresenceOnline, "{}")
                Dim snap As New ExchangeDirectorySnapshot(1, {offDev, rmDev}, {offRes}, Array.Empty(Of ExchangeBroadcastRecord)(), Array.Empty(Of String)())

                Dim savedLang As String = Localization.CurrentCode
                Try
                    Localization.CurrentCode = "en"
                    Dim model As ViewerMyDevicesSnapshot = ViewerCircleModel.ClassifySnapshot(
                        "e1", snap, "self-1", state2, scopeBytes, Nothing, True, RemoteControlAccessMode.Personal)
                    Dim pending As ViewerMyDeviceItem = Assert.Single(model.LinkedMembers)
                    Assert.Equal("peer-off", pending.DeviceId)
                    Assert.Equal(ExchangeKitMyDeviceStatus.PendingSecretUpdate, pending.Status)
                    Assert.False(pending.HasOfferedStorage)
                    Assert.Equal(ExternalControlWords.PendingSecretUpdateOfflineText(), pending.PresenceText())
                    Assert.Equal(ExternalControlWords.PendingSecretUpdateOfflineText(), pending.RowDescriptionText())
                    Assert.Single(model.UnlinkedPeers)
                    Assert.Equal("peer-rm", model.UnlinkedPeers(0).DeviceId)

                    Dim grouped = ViewerCircleModel.GroupSnapshot(model, "HW11")
                    Assert.Single(grouped.Groups)
                    Assert.Equal("peer-off", grouped.Groups(0).Members(0).DeviceId)
                    Assert.Single(grouped.NotLinked)
                    Assert.Equal("peer-rm", grouped.NotLinked(0).DeviceId)

                    Dim autoIds As HashSet(Of String) = ViewerCircleFolderPolicy.SelectAutoAttachResourceIds(
                        snap, "self-1", state2, scopeBytes, Nothing)
                    Assert.Empty(autoIds)
                Finally
                    Localization.CurrentCode = savedLang
                End Try
            End Using
        End Using
    End Sub

    <Fact>
    Public Sub JoinNoticeCoalescer_suppresses_rotation_and_behind_startup_false_notices_but_announces_new_member()
        Dim coalescer As New ViewerJoinNoticeCoalescer()
        Dim d1 As New ViewerMyDeviceItem("e1", "d1", "MARK", "fms-windows", ExchangeWire.PresenceOnline, "", ExchangeKitMyDeviceStatus.LinkedMember, 1UI, False, "", True, True)
        Dim d1Pending As New ViewerMyDeviceItem("e1", "d1", "MARK", "fms-windows", ExchangeWire.PresenceOffline, "", ExchangeKitMyDeviceStatus.PendingSecretUpdate, 1UI, False, "", True, True)
        Dim d2 As New ViewerMyDeviceItem("e1", "d2", "W25", "fms-windows", ExchangeWire.PresenceOnline, "", ExchangeKitMyDeviceStatus.LinkedMember, 2UI, False, "", True, True)
        Dim d3 As New ViewerMyDeviceItem("e1", "d3", "HW11", "fms-windows", ExchangeWire.PresenceOnline, "", ExchangeKitMyDeviceStatus.LinkedMember, 2UI, False, "", True, True)
        Dim d4 As New ViewerMyDeviceItem("e1", "d4", "Phone", "fms-android", ExchangeWire.PresenceOnline, "", ExchangeKitMyDeviceStatus.LinkedMember, 2UI, False, "", True, True)
        Dim d5 As New ViewerMyDeviceItem("e1", "d5", "Tablet", "fms-android", ExchangeWire.PresenceOnline, "", ExchangeKitMyDeviceStatus.LinkedMember, 2UI, False, "", True, True)
        Dim d6 As New ViewerMyDeviceItem("e1", "d6", "New Laptop", "fms-windows", ExchangeWire.PresenceOnline, "", ExchangeKitMyDeviceStatus.LinkedMember, 2UI, False, "", True, True)

        ' Transient drop and return across epoch rotation does not re-announce existing member.
        Assert.Null(coalescer.Observe("e1", {d1}, {"d1"}, "c1"))
        Assert.Null(coalescer.Observe("e1", Array.Empty(Of ViewerMyDeviceItem)(), {"d1"}, "c1"))
        Assert.Null(coalescer.Observe("e1", {d1Pending}, {"d1"}, "c1"))
        Assert.Null(coalescer.Observe("e1", {d1}, {"d1"}, "c1"))

        ' Cold start behind epoch seeds persisted trusted ids even when initial snapshot is empty.
        coalescer.Reset("e1")
        Assert.Null(coalescer.Observe("e1", Array.Empty(Of ViewerMyDeviceItem)(), {"d1", "d2", "d3", "d4", "d5"}, "c1"))
        Assert.Null(coalescer.Observe("e1", {d1, d2, d3, d4, d5}, {"d1", "d2", "d3", "d4", "d5"}, "c1"))

        ' Genuinely new member added alongside existing members still emits a single notice for d6 only.
        Dim added As ViewerJoinNotice = coalescer.Observe("e1", {d1, d2, d3, d4, d5, d6}, {"d1", "d2", "d3", "d4", "d5"}, "c1")
        Assert.NotNull(added)
        Assert.Equal(ExternalControlElementIds.NoticeDeviceAdded, added.ElementId)
        Assert.Equal("d6", added.TargetDeviceId)
    End Sub

    <Fact>
    Public Sub JoinNoticeCoalescer_never_announces_own_computer_siblings_but_records_them_and_announces_remote()
        Dim coalescer As New ViewerJoinNoticeCoalescer()
        Dim basePeer As New ViewerMyDeviceItem("e1", "d0", "W25", "fms-windows", ExchangeWire.PresenceOnline, "", ExchangeKitMyDeviceStatus.LinkedMember, 1UI, False, "", True, True)
        Dim selfShare As New ViewerMyDeviceItem("e1", "d1", "STAGING (FMS Share)", "fms-windows", ExchangeWire.PresenceOnline, "", ExchangeKitMyDeviceStatus.LinkedMember, 1UI, False, "", True, True)
        Dim selfFileDo As New ViewerMyDeviceItem("e1", "d2", "STAGING (FileDO)", "fms-windows", ExchangeWire.PresenceOnline, "", ExchangeKitMyDeviceStatus.LinkedMember, 1UI, False, "", True, True)
        Dim remotePhone As New ViewerMyDeviceItem("e1", "d3", "Pixel 8", "fms-android", ExchangeWire.PresenceOnline, "", ExchangeKitMyDeviceStatus.LinkedMember, 1UI, False, "", True, True)

        Assert.Null(coalescer.Observe("e1", {basePeer}, ownComputerName:="STAGING (FMS Viewer)"))
        ' Sibling programs on own computer produce no notice.
        Assert.Null(coalescer.Observe("e1", {basePeer, selfShare, selfFileDo}, ownComputerName:="STAGING (FMS Viewer)"))
        ' Remote device is announced; already-recorded siblings are not.
        Dim notice As ViewerJoinNotice = coalescer.Observe("e1", {basePeer, selfShare, selfFileDo, remotePhone}, ownComputerName:="STAGING (FMS Viewer)")
        Assert.NotNull(notice)
        Assert.Equal(ExternalControlElementIds.NoticeDeviceAdded, notice.ElementId)
        Assert.Contains("Pixel 8", notice.Text)
        Assert.DoesNotContain("STAGING", notice.Text)
        Assert.Equal("d3", notice.TargetDeviceId)
    End Sub

End Class
#End If
