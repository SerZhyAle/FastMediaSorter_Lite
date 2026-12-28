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

        ' Two new members at once -> coalesced notice-devices-added
        coalescer.Reset("e1")
        Assert.Null(coalescer.Observe("e1", {p1}))
        Dim multiJoin As ViewerJoinNotice = coalescer.Observe("e1", {p1, p2, p3})
        Assert.NotNull(multiJoin)
        Assert.Equal(ExternalControlElementIds.NoticeDevicesAdded, multiJoin.ElementId)
        Assert.Equal(String.Empty, multiJoin.ActionElementId)
        Assert.Contains("2", multiJoin.Text)

        ' Same-PC auto-join notice carries Undo
        Dim samePc As ViewerJoinNotice = ViewerJoinNoticeCoalescer.BuildSamePcJoinedNotice("e1", ProductNames.Compact)
        Assert.Equal(ExternalControlElementIds.NoticeSamePcJoined, samePc.ElementId)
        Assert.Equal(ExternalControlElementIds.NoticeSamePcUndo, samePc.ActionElementId)
        Assert.True(samePc.IsSamePc)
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

End Class
#End If
