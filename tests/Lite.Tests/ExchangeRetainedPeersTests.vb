#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System
Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Text
Imports System.Text.Json.Nodes
Imports System.Threading
Imports System.Threading.Tasks
Imports Xunit

''' <summary>
''' DEVICE-EXCHANGE 1.46 section 70 item JG (REMOTE-CONTROL 0.31 rule 35 / case R30):
''' write-once retained-peers store, pre-link capture, manual vs base-offering recipients,
''' termination conditions (revoke, removedDeviceIds, key change, circle-v1), strict round-trip,
''' and sealed broadcast session integration.
''' </summary>
Public Class ExchangeRetainedPeersTests

    Private Shared Function NewKem() As String
        Using k As ExchangeDeviceKey = ExchangeDeviceKey.Generate()
            Return k.Kem
        End Using
    End Function

    Private Shared Function NewCircleState(Optional epoch As UInteger = 1UI, Optional removed As IEnumerable(Of String) = Nothing) As ExchangeCircleState
        Dim idRaw(ExchangeCircleConstants.CircleIdBytes - 1) As Byte
        Random.Shared.NextBytes(idRaw)
        Dim secret(ExchangeCircleConstants.CircleSecretBytes - 1) As Byte
        Random.Shared.NextBytes(secret)
        Dim state As ExchangeCircleState = Nothing
        Assert.True(ExchangeCircleState.TryCreate(ExchangeCircleCrypto.EncodeBase64Url(idRaw), secret, epoch, "", removed, state))
        Return state
    End Function

    Private Shared Function DevRec(id As String, name As String, kem As String,
                                   Optional hasE2e As Boolean = True,
                                   Optional hasCircle As Boolean = False,
                                   Optional circleRecord As ExchangeCircleRecord = Nothing,
                                   Optional online As Boolean = True,
                                   Optional lastSeen As String = "2026-12-27T08:00:00Z") As String
        Dim o As New JsonObject()
        o("deviceId") = id
        o("deviceName") = name
        o("product") = "fms-windows"
        o("presence") = If(online, "online", "offline")
        o("lastSeen") = lastSeen
        Dim caps As New JsonArray()
        If hasE2e Then caps.Add(JsonValue.Create(ExchangeSealedNames.CapabilityE2e))
        If hasCircle Then caps.Add(JsonValue.Create(ExchangeCircleConstants.CapabilityCircle))
        o("capabilities") = caps
        If kem.Length > 0 Then
            Dim key As New JsonObject()
            key("v") = 1
            key("kem") = kem
            o("e2eKey") = key
        End If
        If circleRecord IsNot Nothing Then
            o("circle") = JsonNode.Parse(circleRecord.ToJson())
        End If
        Return o.ToJsonString()
    End Function

    Private Shared Function Snap(revision As Long, ParamArray devices As String()) As ExchangeDirectorySnapshot
        Return ExchangeDirectorySnapshot.FromLocalJson("{""revision"":" & revision.ToString(Globalization.CultureInfo.InvariantCulture) &
                                                       ",""devices"":[" & String.Join(",", devices) & "]}")
    End Function

    Private NotInheritable Class Rig
        Public ReadOnly OwnId As String = ExchangeWireTestKit.IdOf("O"c)
        Public ReadOnly OwnKem As String = NewKem()
        Public ReadOnly ScopeBytes As Byte() = System.Text.Encoding.UTF8.GetBytes("test-scope-jg")
        Public ReadOnly Trust As New ExchangeMemorySealedTrustStore()
        Public ReadOnly Retained As New ExchangeMemoryRetainedPeersStore()
        Public CircleState As ExchangeCircleState = NewCircleState()
        Public CircleActive As Boolean
        Public Snapshot As ExchangeDirectorySnapshot = ExchangeDirectorySnapshot.Empty
        Public Features As IReadOnlyList(Of String) = New String() {"directory", ExchangeSealedNames.FeatureSealed, ExchangeWire.FeatureCircle}
        Public ReadOnly View As ExchangeSealedRecipients
        Public Changes As Integer

        Public Sub New()
            View = New ExchangeSealedRecipients(
                OwnId, OwnKem, Trust,
                Function() Snapshot,
                Function() Features,
                Function(rec) IsVerifiedMember(rec),
                Function() CircleActive,
                Retained,
                Function() If(CircleState Is Nothing, Array.Empty(Of String)(), CircleState.RemovedDeviceIds))
            AddHandler View.Changed, Sub(s, e) Changes += 1
        End Sub

        Public Function IsVerifiedMember(rec As ExchangeDeviceRecord) As Boolean
            If Not CircleActive OrElse CircleState Is Nothing OrElse rec Is Nothing Then Return False
            If CircleState.RemovedDeviceIds.Contains(rec.DeviceId) Then Return False
            Return ExchangeCircleCrypto.VerifyMember(CircleState, ScopeBytes, rec.DeviceId, rec.E2eKem, rec.Capabilities, False, rec.Circle) = ExchangeCircleMemberStatus.Verified
        End Function

        Public Function SelfRec() As String
            Dim cRec As ExchangeCircleRecord = If(CircleActive, ExchangeCircleCrypto.BuildCircleRecord(CircleState, ScopeBytes, OwnId, OwnKem), Nothing)
            Return DevRec(OwnId, "Self", OwnKem, True, CircleActive, cRec)
        End Function

        Public Function CircleMemberRec(id As String, name As String, kem As String) As String
            Dim cRec As ExchangeCircleRecord = ExchangeCircleCrypto.BuildCircleRecord(CircleState, ScopeBytes, id, kem)
            Return DevRec(id, name, kem, True, True, cRec)
        End Function

        Public Sub Show(revision As Long, ParamArray devices As String())
            Snapshot = Snap(revision, devices)
            View.Refresh()
        End Sub

        Public Function BaseIds(Optional includeSelf As Boolean = False) As String()
            Return View.Recipients(includeSelf).Select(Function(r) r.DeviceId).OrderBy(Function(s) s, StringComparer.Ordinal).ToArray()
        End Function

        Public Function ManualIds(Optional includeSelf As Boolean = False) As String()
            Return View.ManualRecipients(includeSelf).Select(Function(r) r.DeviceId).OrderBy(Function(s) s, StringComparer.Ordinal).ToArray()
        End Function
    End Class

    <Fact>
    Public Sub RetainedPeersStore_dormant_read_capture_once_remove_and_forget_scope()
        Dim dir As String = Path.Combine(Path.GetTempPath(), "fms-retained-" & Guid.NewGuid().ToString("N"))
        Try
            Dim scope As String = ExchangeWireTestKit.IdOf("S"c)
            Dim otherScope As String = ExchangeWireTestKit.IdOf("X"c)
            Dim peerA As String = ExchangeWireTestKit.IdOf("A"c)
            Dim peerB As String = ExchangeWireTestKit.IdOf("B"c)
            Dim kemA As String = NewKem()
            Dim kemB As String = NewKem()

            Dim store As New ExchangeRetainedPeersStore(dir)
            Assert.Equal("ExchangeRetainedPeersStore", store.ToString())
            Assert.False(store.HasSnapshot(scope))
            Assert.Equal("", store.TryGet(scope, peerA))
            Assert.False(Directory.Exists(dir))

            Assert.True(store.CaptureOnce(scope, {New KeyValuePair(Of String, String)(peerA, kemA)}))
            Assert.True(store.HasSnapshot(scope))
            Assert.Equal(kemA, store.TryGet(scope, peerA))

            ' Second capture cannot add peerB.
            Assert.True(store.CaptureOnce(scope, {New KeyValuePair(Of String, String)(peerB, kemB)}))
            Assert.Equal("", store.TryGet(scope, peerB))

            ' Reload from disk preserves snapshot and scope isolation.
            Dim reloaded As New ExchangeRetainedPeersStore(dir)
            Assert.True(reloaded.HasSnapshot(scope))
            Assert.Equal(kemA, reloaded.TryGet(scope, peerA))
            Assert.False(reloaded.HasSnapshot(otherScope))
            Assert.Equal("", reloaded.TryGet(otherScope, peerA))

            ' Remove deletes peerA while keeping snapshot marked captured.
            reloaded.Remove(scope, peerA)
            Assert.True(reloaded.HasSnapshot(scope))
            Assert.Equal("", reloaded.TryGet(scope, peerA))
            Assert.True(reloaded.CaptureOnce(scope, {New KeyValuePair(Of String, String)(peerA, kemA)}))
            Assert.Equal("", reloaded.TryGet(scope, peerA))

            Dim reloadedEmpty As New ExchangeRetainedPeersStore(dir)
            Assert.True(reloadedEmpty.HasSnapshot(scope))
            Assert.Equal("", reloadedEmpty.TryGet(scope, peerA))

            ' ForgetScope deletes the file.
            reloadedEmpty.ForgetScope(scope)
            Assert.False(reloadedEmpty.HasSnapshot(scope))
            Assert.False(File.Exists(reloadedEmpty.FilePath))
        Finally
            If Directory.Exists(dir) Then Directory.Delete(dir, True)
        End Try
    End Sub

    <Fact>
    Public Sub Personal_mode_seals_manual_to_retained_peer_and_excludes_from_base_and_post_link_peer()
        Dim r As New Rig()
        Dim oldPeer As String = ExchangeWireTestKit.IdOf("P"c)
        Dim oldKem As String = NewKem()
        Dim member As String = ExchangeWireTestKit.IdOf("M"c)
        Dim memberKem As String = NewKem()
        Dim postLinkPeer As String = ExchangeWireTestKit.IdOf("N"c)
        Dim postLinkKem As String = NewKem()

        ' Pre-link strict mode: oldPeer is pinned.
        r.Show(1, r.SelfRec(), DevRec(oldPeer, "Old", oldKem))
        Assert.Equal({oldPeer}, r.BaseIds())
        Assert.Equal(oldKem, r.Trust.TryGet(r.OwnId, oldPeer))

        ' Switch to personal mode with a verified circle member and a newly appearing non-circle-v1 peer.
        r.CircleActive = True
        r.Show(2, r.SelfRec(), DevRec(oldPeer, "Old", oldKem), r.CircleMemberRec(member, "Member", memberKem), DevRec(postLinkPeer, "New", postLinkKem))

        ' Base offering / Recipients() excludes oldPeer and postLinkPeer.
        Assert.Equal({member}, r.BaseIds())
        ' ManualRecipients() includes member and retained oldPeer, excludes postLinkPeer (case C3).
        Assert.Equal({member, oldPeer}.OrderBy(Function(s) s, StringComparer.Ordinal).ToArray(), r.ManualIds())

        Dim oldDev As ExchangeSealedDevice = r.View.Devices().Single(Function(d) d.DeviceId = oldPeer)
        Assert.False(oldDev.IsCircleMember)
        Assert.True(oldDev.IsRetainedPeer)
        Assert.Equal("", r.View.TrustedKeyOf(oldPeer))

        Dim postDev As ExchangeSealedDevice = r.View.Devices().Single(Function(d) d.DeviceId = postLinkPeer)
        Assert.False(postDev.IsCircleMember)
        Assert.False(postDev.IsRetainedPeer)
        Assert.Equal("", r.Trust.TryGet(r.OwnId, postLinkPeer))
    End Sub

    <Fact>
    Public Sub Upgrade_without_stored_set_captures_once_from_existing_trust_pins()
        Dim r As New Rig()
        Dim oldPeer As String = ExchangeWireTestKit.IdOf("P"c)
        Dim oldKem As String = NewKem()
        r.Trust.Keep(r.OwnId, oldPeer, oldKem)

        ' Already in personal mode with no retained-peers snapshot yet.
        r.CircleActive = True
        Assert.False(r.Retained.HasSnapshot(r.OwnId))
        r.Show(1, r.SelfRec(), DevRec(oldPeer, "Old", oldKem))
        Assert.True(r.Retained.HasSnapshot(r.OwnId))
        Assert.Equal(oldKem, r.Retained.TryGet(r.OwnId, oldPeer))
        Assert.Equal({oldPeer}, r.ManualIds())
        Assert.Empty(r.BaseIds())

        ' Fresh rig with no pins captures an empty snapshot once.
        Dim emptyRig As New Rig()
        emptyRig.CircleActive = True
        Dim peer As String = ExchangeWireTestKit.IdOf("Q"c)
        emptyRig.Show(1, emptyRig.SelfRec(), DevRec(peer, "Unpinned", NewKem()))
        Assert.True(emptyRig.Retained.HasSnapshot(emptyRig.OwnId))
        Assert.Empty(emptyRig.ManualIds())
        Assert.Equal("", emptyRig.Retained.TryGet(emptyRig.OwnId, peer))
    End Sub

    <Fact>
    Public Sub Retained_peer_stops_counting_on_revoke_removedDeviceIds_key_change_and_circle_v1()
        ' 1. Revoke
        Dim r1 As New Rig()
        Dim p1 As String = ExchangeWireTestKit.IdOf("A"c)
        Dim k1 As String = NewKem()
        r1.Show(1, r1.SelfRec(), DevRec(p1, "Old", k1))
        r1.CircleActive = True
        r1.Show(2, r1.SelfRec(), DevRec(p1, "Old", k1))
        Dim rev1 As Long = r1.View.Revision
        r1.View.Forget(p1)
        Assert.True(r1.View.Revision > rev1)
        Assert.Equal("", r1.Retained.TryGet(r1.OwnId, p1))
        Assert.Empty(r1.ManualIds())

        ' 2. removedDeviceIds
        Dim r2 As New Rig()
        Dim p2 As String = ExchangeWireTestKit.IdOf("B"c)
        Dim k2 As String = NewKem()
        r2.Show(1, r2.SelfRec(), DevRec(p2, "Old", k2))
        r2.CircleActive = True
        r2.Show(2, r2.SelfRec(), DevRec(p2, "Old", k2))
        Dim rev2 As Long = r2.View.Revision
        Dim changes2 As Integer = r2.Changes
        r2.CircleState = NewCircleState(2UI, {p2})
        r2.Show(3, r2.SelfRec(), DevRec(p2, "Old", k2))
        Assert.True(r2.View.Revision > rev2)
        Assert.True(r2.Changes > changes2)
        Assert.Equal("", r2.Retained.TryGet(r2.OwnId, p2))
        Assert.Empty(r2.ManualIds())

        ' 3. Key change (and permanent removal even if old key reappears)
        Dim r3 As New Rig()
        Dim p3 As String = ExchangeWireTestKit.IdOf("C"c)
        Dim k3 As String = NewKem()
        Dim k3New As String = NewKem()
        r3.Show(1, r3.SelfRec(), DevRec(p3, "Old", k3))
        r3.CircleActive = True
        r3.Show(2, r3.SelfRec(), DevRec(p3, "Old", k3))
        Dim rev3 As Long = r3.View.Revision
        r3.Show(3, r3.SelfRec(), DevRec(p3, "Old", k3New))
        Assert.True(r3.View.Revision > rev3)
        Assert.Equal("", r3.Retained.TryGet(r3.OwnId, p3))
        Assert.Empty(r3.ManualIds())
        Assert.Equal(ExchangeSealState.KeyChanged, r3.View.StateOf(p3).Value)
        r3.Show(4, r3.SelfRec(), DevRec(p3, "Old", k3))
        Assert.Empty(r3.ManualIds())

        ' 4. Declaring circle-v1 deletes the retained pair; only circle membership counts afterwards.
        Dim r4 As New Rig()
        Dim p4 As String = ExchangeWireTestKit.IdOf("D"c)
        Dim k4 As String = NewKem()
        r4.Show(1, r4.SelfRec(), DevRec(p4, "Old", k4))
        r4.CircleActive = True
        r4.Show(2, r4.SelfRec(), DevRec(p4, "Old", k4))
        Dim rev4 As Long = r4.View.Revision
        r4.Show(3, r4.SelfRec(), DevRec(p4, "Old", k4, True, True))
        Assert.True(r4.View.Revision > rev4)
        Assert.Equal("", r4.Retained.TryGet(r4.OwnId, p4))
        Assert.Empty(r4.ManualIds())
        ' Stripping circle-v1 later does not revive it.
        r4.Show(4, r4.SelfRec(), DevRec(p4, "Old", k4, True, False))
        Assert.Empty(r4.ManualIds())
        ' Joining the circle as a verified member admits it via circle membership.
        r4.Show(5, r4.SelfRec(), r4.CircleMemberRec(p4, "Member", k4))
        Assert.Equal({p4}, r4.ManualIds())
        Assert.Equal({p4}, r4.BaseIds())
    End Sub

    <Fact>
    Public Sub Switching_back_to_strict_returns_item_DG_recipients_and_adds_nothing_to_retained_set()
        Dim r As New Rig()
        Dim oldPeer As String = ExchangeWireTestKit.IdOf("P"c)
        Dim oldKem As String = NewKem()
        Dim strictLater As String = ExchangeWireTestKit.IdOf("L"c)
        Dim strictLaterKem As String = NewKem()

        r.Show(1, r.SelfRec(), DevRec(oldPeer, "Old", oldKem))
        r.CircleActive = True
        r.Show(2, r.SelfRec(), DevRec(oldPeer, "Old", oldKem))
        Assert.Equal({oldPeer}, r.ManualIds())

        ' Switch back to strict: new non-circle-v1 peer is pinned and included.
        r.CircleActive = False
        r.Show(3, r.SelfRec(), DevRec(oldPeer, "Old", oldKem), DevRec(strictLater, "Later", strictLaterKem))
        Assert.Equal({oldPeer, strictLater}.OrderBy(Function(s) s, StringComparer.Ordinal).ToArray(), r.BaseIds())
        Assert.Equal({oldPeer, strictLater}.OrderBy(Function(s) s, StringComparer.Ordinal).ToArray(), r.ManualIds())

        ' Switch back to personal: strictLater is NOT added to the retained snapshot.
        r.CircleActive = True
        r.Show(4, r.SelfRec(), DevRec(oldPeer, "Old", oldKem), DevRec(strictLater, "Later", strictLaterKem))
        Assert.Equal({oldPeer}, r.ManualIds())
        Assert.Equal("", r.Retained.TryGet(r.OwnId, strictLater))
    End Sub

    <Fact>
    Public Sub Broadcast_session_includes_retained_peer_and_rotates_on_termination()
        Dim r As New Rig()
        Using ownKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate()
            Dim ownKem As String = ownKey.Kem
            Dim ownId As String = r.OwnId
            Dim oldPeer As String = ExchangeWireTestKit.IdOf("P"c)
            Dim oldKem As String = NewKem()
            Dim member As String = ExchangeWireTestKit.IdOf("M"c)
            Dim memberKem As String = NewKem()
            Dim postLink As String = ExchangeWireTestKit.IdOf("N"c)
            Dim postLinkKem As String = NewKem()

            Dim localView As New ExchangeSealedRecipients(
                ownId, ownKem, r.Trust,
                Function() r.Snapshot,
                Function() r.Features,
                Function(rec) r.IsVerifiedMember(rec),
                Function() r.CircleActive,
                r.Retained,
                Function() r.CircleState.RemovedDeviceIds)

            r.Snapshot = Snap(1, DevRec(ownId, "Self", ownKem), DevRec(oldPeer, "Old", oldKem))
            localView.Refresh()

            r.CircleActive = True
            Dim selfCircle As ExchangeCircleRecord = ExchangeCircleCrypto.BuildCircleRecord(r.CircleState, r.ScopeBytes, ownId, ownKem)
            r.Snapshot = Snap(2, DevRec(ownId, "Self", ownKem, True, True, selfCircle),
                              DevRec(oldPeer, "Old", oldKem),
                              r.CircleMemberRec(member, "Member", memberKem),
                              DevRec(postLink, "New", postLinkKem))
            localView.Refresh()

            Using keys As New ExchangeBroadcastKeys()
                Using session As New ExchangeSealedBroadcastSession(
                    "bcast-jg-1", "video/mp2t", keys,
                    Function() localView,
                    Function() ExchangeDeviceKey.FromPrivateScalar(ownKey.ExportPrivateScalar()),
                    hasRelay:=True, tunnelPin:="", credentialUser:="", credentialPassword:="")
                    Assert.True(session.Refresh())
                    Assert.True(session.Addresses(ownId))
                    Assert.True(session.Addresses(member))
                    Assert.True(session.Addresses(oldPeer))
                    Assert.False(session.Addresses(postLink))
                    session.MarkPublished()
                    Dim relayKeyBefore As String = keys.RelayKeyText()

                    ' Terminating retained peer via circle-v1 rotates relayKey and requests replacement.
                    r.Snapshot = Snap(3, DevRec(ownId, "Self", ownKem, True, True, selfCircle),
                                      DevRec(oldPeer, "Old", oldKem, True, True),
                                      r.CircleMemberRec(member, "Member", memberKem))
                    localView.Refresh()
                    Assert.True(session.Refresh())
                    Assert.True(session.ReplacementPending)
                    Assert.NotEqual(relayKeyBefore, keys.RelayKeyText())
                    Assert.False(session.Addresses(oldPeer))
                    Assert.True(session.Addresses(member))
                End Using
            End Using
        End Using
    End Sub

    <Fact>
    Public Sub Item_JH_unpinned_non_member_is_E2eMissing_and_never_trusted_in_personal_mode()
        Dim r As New Rig()
        Dim oldPeer As String = ExchangeWireTestKit.IdOf("P"c)
        Dim oldKem As String = NewKem()
        Dim member As String = ExchangeWireTestKit.IdOf("M"c)
        Dim memberKem As String = NewKem()
        Dim postLink As String = ExchangeWireTestKit.IdOf("N"c)
        Dim postLinkKem As String = NewKem()
        Dim unlinkedCircle As String = ExchangeWireTestKit.IdOf("U"c)
        Dim unlinkedCircleKem As String = NewKem()

        ' Pre-link strict mode pins oldPeer.
        r.Show(1, r.SelfRec(), DevRec(oldPeer, "Old", oldKem))
        Assert.Equal(oldKem, r.View.ManualTrustedKeyOf(oldPeer))
        Assert.Equal(oldKem, ExchangeSealedRecipients.ManualTrustedKeyOf(r.View, oldPeer))

        ' Switch to personal mode: member is verified, oldPeer is retained, postLink and unlinkedCircle are unpinned.
        r.CircleActive = True
        r.Show(2, r.SelfRec(),
               DevRec(oldPeer, "Old", oldKem),
               r.CircleMemberRec(member, "Member", memberKem),
               DevRec(postLink, "New", postLinkKem),
               DevRec(unlinkedCircle, "Unlinked", unlinkedCircleKem, True, True))

        ' Unpinned non-members must be E2eMissing (not Ready).
        Assert.Equal(ExchangeSealState.Ready, r.View.StateOf(oldPeer).Value)
        Assert.Equal(ExchangeSealState.Ready, r.View.StateOf(member).Value)
        Assert.Equal(ExchangeSealState.E2eMissing, r.View.StateOf(postLink).Value)
        Assert.Equal(ExchangeSealState.E2eMissing, r.View.StateOf(unlinkedCircle).Value)

        ' IsRetainedPeer and ManualTrustedKeyOf honor item JH; TrustedKeyOf stays circle-only.
        Assert.True(r.View.IsRetainedPeer(oldPeer))
        Assert.False(r.View.IsRetainedPeer(member))
        Assert.False(r.View.IsRetainedPeer(postLink))
        Assert.False(r.View.IsRetainedPeer(unlinkedCircle))

        Assert.Equal(r.OwnKem, r.View.ManualTrustedKeyOf(r.OwnId))
        Assert.Equal(memberKem, r.View.ManualTrustedKeyOf(member))
        Assert.Equal(oldKem, r.View.ManualTrustedKeyOf(oldPeer))
        Assert.Equal(oldKem, ExchangeSealedRecipients.ManualTrustedKeyOf(r.View, oldPeer))
        Assert.Equal("", r.View.ManualTrustedKeyOf(postLink))
        Assert.Equal("", r.View.ManualTrustedKeyOf(unlinkedCircle))
        Assert.Equal("", r.View.TrustedKeyOf(oldPeer))
    End Sub

    <Fact>
    Public Sub Item_JH_clipboard_seal_and_open_and_strict_round_trip_and_termination()
        Dim r As New Rig()
        Using ownKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate(),
              oldKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate(),
              postKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate(),
              strictLaterKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate()
            Dim ownId As String = r.OwnId
            Dim oldId As String = ExchangeWireTestKit.IdOf("P"c)
            Dim postId As String = ExchangeWireTestKit.IdOf("N"c)
            Dim strictLaterId As String = ExchangeWireTestKit.IdOf("L"c)

            Dim localView As New ExchangeSealedRecipients(
                ownId, ownKey.Kem, r.Trust,
                Function() r.Snapshot,
                Function() r.Features,
                Function(rec) r.IsVerifiedMember(rec),
                Function() r.CircleActive,
                r.Retained,
                Function() r.CircleState.RemovedDeviceIds)

            r.Snapshot = Snap(1, DevRec(ownId, "Self", ownKey.Kem), DevRec(oldId, "Old", oldKey.Kem))
            localView.Refresh()

            r.CircleActive = True
            Dim selfCircle As ExchangeCircleRecord = ExchangeCircleCrypto.BuildCircleRecord(r.CircleState, r.ScopeBytes, ownId, ownKey.Kem)
            r.Snapshot = Snap(2, DevRec(ownId, "Self", ownKey.Kem, True, True, selfCircle),
                              DevRec(oldId, "Old", oldKey.Kem),
                              DevRec(postId, "Post", postKey.Kem))
            localView.Refresh()

            ' Outbound clipboard sealed via ManualRecipientsOf reaches oldPeer and excludes postLink.
            Dim clipRecipients As IReadOnlyList(Of ExchangeSealedRecipient) = ExchangeSealedRecipients.ManualRecipientsOf(localView, True)
            Dim recipientIds As String() = clipRecipients.Select(Function(x) x.DeviceId).ToArray()
            Assert.Contains(oldId, recipientIds)
            Assert.DoesNotContain(postId, recipientIds)

            Dim clear As Byte() = System.Text.Encoding.UTF8.GetBytes("clip-jh")
            Dim outSealed As ExchangeSealResult = ExchangeSealedBoxes.Seal(clear, ExchangeSealedContext.Clipboard, ownId, ownKey, clipRecipients, True)
            Try
                Assert.True(outSealed.Succeeded)
                Dim boxIds As String() = outSealed.Box.Keys.Select(Function(k) k.ToDeviceId).ToArray()
                Assert.Contains(oldId, boxIds)
                Assert.DoesNotContain(postId, boxIds)
                Dim oldOpened As ExchangeSealedOpenResult = ExchangeSealedBoxes.Open(outSealed.Box, oldId, oldKey, ExchangeSealedContext.Clipboard, Function(id) ownKey.Kem, True)
                Try
                    Assert.Equal(ExchangeSealedOpenOutcome.Opened, oldOpened.Outcome)
                Finally
                    oldOpened.Wipe()
                End Try
            Finally
                outSealed.Wipe()
            End Try

            ' Inbound clipboard from oldPeer opens via ManualTrustedKeyOf; postLink is rejected.
            Dim fromOld As ExchangeSealResult = ExchangeSealedBoxes.Seal(clear, ExchangeSealedContext.Clipboard, oldId, oldKey, {New ExchangeSealedRecipient(ownId, ownKey.Kem)}, True)
            Dim fromPost As ExchangeSealResult = ExchangeSealedBoxes.Seal(clear, ExchangeSealedContext.Clipboard, postId, postKey, {New ExchangeSealedRecipient(ownId, ownKey.Kem)}, True)
            Try
                Dim okOld As ExchangeSealedOpenResult = ExchangeSealedBoxes.Open(fromOld.Box, ownId, ownKey, ExchangeSealedContext.Clipboard,
                    Function(id) ExchangeSealedRecipients.ManualTrustedKeyOf(localView, id), True)
                Dim badPost As ExchangeSealedOpenResult = ExchangeSealedBoxes.Open(fromPost.Box, ownId, ownKey, ExchangeSealedContext.Clipboard,
                    Function(id) ExchangeSealedRecipients.ManualTrustedKeyOf(localView, id), True)
                Try
                    Assert.Equal(ExchangeSealedOpenOutcome.Opened, okOld.Outcome)
                    Assert.Equal(ExchangeSealedOpenOutcome.UntrustedFromKey, badPost.Outcome)
                Finally
                    okOld.Wipe()
                    badPost.Wipe()
                End Try
            Finally
                fromOld.Wipe()
                fromPost.Wipe()
            End Try

            ' Switching personal -> strict -> personal does not retain strictLater.
            r.CircleActive = False
            r.Snapshot = Snap(3, DevRec(ownId, "Self", ownKey.Kem), DevRec(oldId, "Old", oldKey.Kem), DevRec(strictLaterId, "Strict", strictLaterKey.Kem))
            localView.Refresh()
            Assert.Equal(strictLaterKey.Kem, localView.ManualTrustedKeyOf(strictLaterId))

            r.CircleActive = True
            r.Snapshot = Snap(4, DevRec(ownId, "Self", ownKey.Kem, True, True, selfCircle),
                              DevRec(oldId, "Old", oldKey.Kem),
                              DevRec(strictLaterId, "Strict", strictLaterKey.Kem))
            localView.Refresh()
            Assert.Equal(ExchangeSealState.Ready, localView.StateOf(strictLaterId).Value)
            Assert.False(localView.IsRetainedPeer(strictLaterId))
            Assert.Equal("", localView.ManualTrustedKeyOf(strictLaterId))

            ' Terminating oldPeer via removedDeviceIds drops ManualTrustedKeyOf and IsRetainedPeer immediately.
            r.CircleState = NewCircleState(2UI, {oldId})
            r.Snapshot = Snap(5, DevRec(ownId, "Self", ownKey.Kem, True, True, selfCircle),
                              DevRec(oldId, "Old", oldKey.Kem))
            localView.Refresh()
            Assert.False(localView.IsRetainedPeer(oldId))
            Assert.Equal("", localView.ManualTrustedKeyOf(oldId))
        End Using
    End Sub

    <Fact>
    Public Sub ExchangeKitDevice_CanReceiveFiles_honors_keyEligible()
        Dim rec As ExchangeDeviceRecord = Nothing
        Dim raw As String = "{""deviceId"":""" & ExchangeWireTestKit.IdOf("P"c) & """,""deviceName"":""Old"",""product"":""fms-windows"",""productVersion"":""0.1"",""platform"":""windows"",""roles"":[""file-inbox""],""presence"":""online"",""lastSeen"":""2026-12-27T08:00:00Z"",""capabilities"":[""e2e-v1""]}"
        Assert.True(ExchangeRecordReader.TryReadDevice(raw, rec))
        Assert.True(New ExchangeKitDevice(rec, isThisDevice:=False, serverInboxAvailable:=True, keyEligible:=True).CanReceiveFiles)
        Assert.False(New ExchangeKitDevice(rec, isThisDevice:=False, serverInboxAvailable:=True, keyEligible:=False).CanReceiveFiles)
        Assert.False(New ExchangeKitDevice(rec, isThisDevice:=True, serverInboxAvailable:=True, keyEligible:=True).CanReceiveFiles)
        Assert.False(New ExchangeKitDevice(rec, isThisDevice:=False, serverInboxAvailable:=False, keyEligible:=True).CanReceiveFiles)
    End Sub

    <Fact>
    Public Sub RetainedPeersStore_pre_change_fixture_reads_and_serializes_byte_identically()
        Dim dir As String = Path.Combine(Path.GetTempPath(), "fms-retained-fix-" & Guid.NewGuid().ToString("N"))
        Dim freshDir As String = Path.Combine(Path.GetTempPath(), "fms-retained-fix2-" & Guid.NewGuid().ToString("N"))
        Try
            Directory.CreateDirectory(dir)
            Dim fixtureBytes As Byte() = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "TestData", "exchangekit-compat-fixtures", "0.13.0", "retained-peers.json"))
            Dim store As New ExchangeRetainedPeersStore(dir)
            File.WriteAllBytes(store.FilePath, fixtureBytes)

            Const pcId As String = "cvICdUgbsDuahhItEKwSOg"
            Const tabletId As String = "C20Vfo8GTwPCaJScr6UgGQ"
            Const tabletKem As String = "BCDGKmv3xM75_tGAMGto-qow3O6mtinTSaWdj4nQf5ejOACT4av0jTN3gdgMcQlcPhOYy6OBwFs1LqI_1q9rHfk"
            Assert.True(store.HasSnapshot(pcId))
            Assert.Equal(tabletKem, store.TryGet(pcId, tabletId))

            Dim fresh As New ExchangeRetainedPeersStore(freshDir)
            Assert.True(fresh.CaptureOnce(pcId, {New KeyValuePair(Of String, String)(tabletId, tabletKem)}))
            Dim expected As Byte() = Encoding.UTF8.GetBytes("{""v"":1,""scope"":""" & pcId & """,""peers"":{""" & tabletId & """:""" & tabletKem & """}}")
            Assert.Equal(expected, File.ReadAllBytes(fresh.FilePath))
            Assert.Empty(Directory.GetFiles(freshDir, "*.tmp"))
        Finally
            If Directory.Exists(dir) Then Directory.Delete(dir, True)
            If Directory.Exists(freshDir) Then Directory.Delete(freshDir, True)
        End Try
    End Sub

    <Fact>
    Public Sub RetainedPeersStore_retries_transient_lock_and_keeps_old_file_on_persistent_lock()
        Dim dir As String = Path.Combine(Path.GetTempPath(), "fms-retained-lock-" & Guid.NewGuid().ToString("N"))
        Try
            Dim scope As String = ExchangeWireTestKit.IdOf("S"c)
            Dim peerA As String = ExchangeWireTestKit.IdOf("A"c)
            Dim peerB As String = ExchangeWireTestKit.IdOf("B"c)
            Dim peerC As String = ExchangeWireTestKit.IdOf("C"c)
            Dim kemA As String = NewKem()
            Dim kemB As String = NewKem()
            Dim kemC As String = NewKem()

            Dim store As New ExchangeRetainedPeersStore(dir)
            Assert.True(store.CaptureOnce(scope, {
                New KeyValuePair(Of String, String)(peerA, kemA),
                New KeyValuePair(Of String, String)(peerB, kemB),
                New KeyValuePair(Of String, String)(peerC, kemC)
            }))

            Dim locked As New System.Threading.ManualResetEventSlim(False)
            Dim startedWrite As New System.Threading.ManualResetEventSlim(False)
            Dim holder As New System.Threading.Thread(
                Sub()
                    Using fs As New FileStream(store.FilePath, FileMode.Open, FileAccess.Read, FileShare.Read)
                        locked.Set()
                        startedWrite.Wait(5000)
                        System.Threading.Thread.Sleep(120)
                    End Using
                End Sub) With {.IsBackground = True}
            holder.Start()
            Assert.True(locked.Wait(10000))
            startedWrite.Set()
            store.Remove(scope, peerB)
            Assert.True(holder.Join(5000))
            Assert.Equal("", store.TryGet(scope, peerB))
            Assert.Empty(Directory.GetFiles(dir, "*.tmp"))

            Dim before As Byte() = File.ReadAllBytes(store.FilePath)
            Using persistent As New FileStream(store.FilePath, FileMode.Open, FileAccess.Read, FileShare.Read)
                store.Remove(scope, peerC)
            End Using
            Assert.Equal(kemC, store.TryGet(scope, peerC))
            Assert.Equal(before, File.ReadAllBytes(store.FilePath))
            Assert.Empty(Directory.GetFiles(dir, "*.tmp"))
        Finally
            If Directory.Exists(dir) Then Directory.Delete(dir, True)
        End Try
    End Sub

End Class
#End If
