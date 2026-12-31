#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System
Imports System.Collections.Generic
Imports System.IO
Imports System.IO.Pipes
Imports System.Linq
Imports System.Security.AccessControl
Imports System.Security.Cryptography
Imports System.Security.Principal
Imports System.Text
Imports System.Text.Json
Imports System.Text.Json.Nodes
Imports System.Threading
Imports System.Threading.Tasks
Imports Microsoft.Win32
Imports Xunit

''' <summary>FMSWIN-1289: unit tests for same-machine Windows named pipe handover,
''' unified My Devices classification, and deterministic kit-to-Go vector export.</summary>
<Collection("Exchange device host")>
Public Class ExchangeCircleLocalHandoverTests

    Private Const TestEndpoint As String = "exchange.example.test:8443"
    Private Const TestLogin As String = "alice"
    Private Const TestFingerprint As String = "SHA256:8f6TQvCbXjDMOyu4A9JzKcWlEHmR5pNsGgVaU2wYqhk"

    Private Shared Function ServerScopeBytes() As Byte()
        Dim scope As Byte() = Nothing
        Assert.True(ExchangeCircleCrypto.TryBuildServerScope(TestEndpoint, "", TestLogin, scope))
        Return scope
    End Function

    Private Shared Function MakeCircleState(circleId As String, secret As Byte(), epoch As UInteger, Optional removed As IEnumerable(Of String) = Nothing) As ExchangeCircleState
        Dim state As ExchangeCircleState = Nothing
        Assert.True(ExchangeCircleState.TryCreate(circleId, secret, epoch, "", removed, state))
        Return state
    End Function

    Private Shared Function MakeDeviceRecord(deviceId As String, name As String, kem As String, caps As String(),
                                             Optional circle As ExchangeCircleRecord = Nothing,
                                             Optional roles As String() = Nothing,
                                             Optional presence As String = Nothing) As ExchangeDeviceRecord
        Dim r As String() = If(roles, New String() {ExchangeWire.RoleResourceConsumer, ExchangeWire.RoleFileInbox})
        Dim p As String = If(String.IsNullOrEmpty(presence), ExchangeWire.PresenceOnline, presence)
        Dim w As New ExchangeJsonWriter()
        w.BeginObject()
        w.Name("deviceId") : w.Text(deviceId)
        w.Name("deviceName") : w.Text(name)
        w.Name("product") : w.Text("fms-windows")
        w.Name("productVersion") : w.Text("1.0")
        w.Name("platform") : w.Text("windows")
        w.Name("roles") : w.BeginArray() : For Each role In r : w.Text(role) : Next : w.EndArray()
        w.Name("presence") : w.Text(p)
        w.Name("lastSeen") : w.Text("2026-12-26T12:00:00Z")
        w.Name("capabilities") : w.BeginArray() : For Each c In caps : w.Text(c) : Next : w.EndArray()
        If Not String.IsNullOrEmpty(kem) Then
            w.Name("e2eKey") : w.BeginObject() : w.Name("v") : w.Number(1) : w.Name("kem") : w.Text(kem) : w.EndObject()
        End If
        If circle IsNot Nothing Then
            w.Name("circle") : w.Raw(circle.ToJson())
        End If
        w.EndObject()
        Dim raw As String = Encoding.UTF8.GetString(w.ToArray())
        Dim rec As ExchangeDeviceRecord = Nothing
        Assert.True(ExchangeRecordReader.TryReadDevice(raw, rec))
        Return rec
    End Function

    <Fact>
    Public Sub Handover_pipe_security_allows_current_user_and_denies_network_sid()
        Dim sec As PipeSecurity = ExchangeCircleLocalPipe.BuildSecurity()
        Dim rules As AuthorizationRuleCollection = sec.GetAccessRules(True, False, GetType(SecurityIdentifier))
        Dim mySid As SecurityIdentifier = WindowsIdentity.GetCurrent().User
        Dim netSid As New SecurityIdentifier(WellKnownSidType.NetworkSid, Nothing)

        Dim hasAllowMe As Boolean = False
        Dim hasDenyNet As Boolean = False
        For Each rule As PipeAccessRule In rules
            If rule.IdentityReference.Equals(mySid) AndAlso rule.AccessControlType = AccessControlType.Allow AndAlso
               (rule.PipeAccessRights And PipeAccessRights.FullControl) = PipeAccessRights.FullControl Then
                hasAllowMe = True
            End If
            If rule.IdentityReference.Equals(netSid) AndAlso rule.AccessControlType = AccessControlType.Deny Then
                hasDenyNet = True
            End If
        Next
        Assert.True(hasAllowMe, "Pipe DACL must allow current user FullControl")
        Assert.True(hasDenyNet, "Pipe DACL must deny NetworkSid")
        Assert.StartsWith(ExchangeCircleLocalPipe.NamePrefix, ExchangeCircleLocalPipe.PipeName(), StringComparison.Ordinal)
    End Sub

    <Fact>
    Public Async Function Local_handover_round_trip_issues_method_local_without_proof_and_commits() As Task
        Dim scope As Byte() = ServerScopeBytes()
        Dim scopeText As String = Encoding.UTF8.GetString(scope)
        Dim pipeName As String = "fms-circle-test-" & Guid.NewGuid().ToString("N")
        Dim invId As String = ExchangeIds.NewId()
        Dim sibId As String = ExchangeIds.NewId()
        Dim circleIdRaw(15) As Byte : RandomNumberGenerator.Fill(circleIdRaw)
        Dim circleSecret(31) As Byte : RandomNumberGenerator.Fill(circleSecret)
        Dim circleId As String = ExchangeCircleCrypto.EncodeBase64Url(circleIdRaw)

        Dim invStore As New ExchangeMemoryCircleStore()
        Dim sibStore As New ExchangeMemoryCircleStore()
        Dim invTrust As New ExchangeMemorySealedTrustStore()
        Dim sibTrust As New ExchangeMemorySealedTrustStore()
        Assert.True(invStore.Save(MakeCircleState(circleId, circleSecret, 1UI)))

        Using invKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate()
            Using sibKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate()
                Dim invKem As String = invKey.Kem
                Using server As New ExchangeCircleLocalHandoverServer(
                    invId,
                    Function() ExchangeDeviceKey.FromPrivateScalar(invKey.ExportPrivateScalar()),
                    invStore, invTrust, Function() scope, pipeName,
                    prepareEnrollAsync:=Function(ct) Task.FromResult(New ExchangeCircleLocalEnrollInfo(TestEndpoint, TestFingerprint, TestLogin, "ABCD2345")))
                    server.Start()

                    Dim client As New ExchangeCircleLocalHandoverClient(pipeName)
                    Using enrollRes As ExchangeCircleLocalEnrollResult = Await client.RequestEnrollInfoAsync(CancellationToken.None)
                        Assert.True(enrollRes.Succeeded)
                        Assert.Equal(TestEndpoint, enrollRes.Info.Endpoint)
                        Assert.Equal("ABCD2345", enrollRes.Info.PairingCode)
                    End Using

                    Dim joinRes As ExchangeCircleLocalJoinResult = Await client.RequestLocalJoinAsync(
                        sibId, sibKey.Kem, {ExchangeCircleConstants.CapabilityE2e, ExchangeCircleConstants.CapabilityCircle}, scopeText, CancellationToken.None)
                    Assert.True(joinRes.Succeeded)
                    Assert.Equal(invId, joinRes.Reply.InviterDeviceId)
                    Assert.Equal(invKem, joinRes.Reply.InviterKem)

                    ' Verify box decrypts cleanly with method="local" and proof omitted.
                    Using opened As ExchangeCircleJoinOpenResult = ExchangeCircleBoxes.OpenJoinBox(
                        joinRes.Reply.Box, sibId, sibKey, joinRes.Reply.LinkId, invId,
                        Function(id) If(id = invId, invKem, Nothing))
                        Assert.True(opened.Succeeded)
                        Assert.Equal(ExchangeCircleConstants.MethodLocal, opened.Payload.Method)
                        Assert.Equal("", opened.Payload.Proof)
                    End Using

                    Using done As ExchangeCircleJoinCompleteResult = ExchangeCircleLocalHandoverClient.VerifyAndCommitLocalJoin(
                        joinRes.Reply, scope, sibId, sibKey, sibTrust, sibStore)
                        Assert.True(done.Succeeded)
                        Assert.Equal(circleId, done.State.CircleId)
                        Assert.Equal(1UI, done.State.Epoch)
                        Assert.True(sibStore.Exists())
                    End Using
                End Using
            End Using
        End Using
    End Function

    <Fact>
    Public Async Function Local_handover_refuses_untrusted_peer_missing_circle_v1_and_key_changed() As Task
        Dim scope As Byte() = ServerScopeBytes()
        Dim scopeText As String = Encoding.UTF8.GetString(scope)
        Dim invId As String = ExchangeIds.NewId()
        Dim sibId As String = ExchangeIds.NewId()
        Dim circleIdRaw(15) As Byte : RandomNumberGenerator.Fill(circleIdRaw)
        Dim circleSecret(31) As Byte : RandomNumberGenerator.Fill(circleSecret)
        Dim invStore As New ExchangeMemoryCircleStore()
        Assert.True(invStore.Save(MakeCircleState(ExchangeCircleCrypto.EncodeBase64Url(circleIdRaw), circleSecret, 1UI)))
        Dim trust As New ExchangeMemorySealedTrustStore()

        Using invKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate()
            Using sibKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate()
                Using wrongKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate()
                    ' 1. Server rejects foreign-user / foreign-session peer.
                    Dim pipe1 As String = "fms-circle-untrusted-" & Guid.NewGuid().ToString("N")
                    Using server1 As New ExchangeCircleLocalHandoverServer(
                        invId, Function() ExchangeDeviceKey.FromPrivateScalar(invKey.ExportPrivateScalar()),
                        invStore, trust, Function() scope, pipe1, peerVerifier:=Function(p) False)
                        server1.Start()
                        Dim client1 As New ExchangeCircleLocalHandoverClient(pipe1)
                        Dim denied As ExchangeCircleLocalJoinResult = Await client1.RequestLocalJoinAsync(
                            sibId, sibKey.Kem, {ExchangeCircleConstants.CapabilityE2e, ExchangeCircleConstants.CapabilityCircle}, scopeText, CancellationToken.None)
                        Assert.False(denied.Succeeded)
                        Assert.Equal(ExchangeCircleLocalPipe.ErrorUntrustedPeer, denied.ErrorToken)
                    End Using

                    ' 2. Client rejects server when client-side peer verifier fails.
                    Dim pipe2 As String = "fms-circle-untrusted-srv-" & Guid.NewGuid().ToString("N")
                    Using server2 As New ExchangeCircleLocalHandoverServer(
                        invId, Function() ExchangeDeviceKey.FromPrivateScalar(invKey.ExportPrivateScalar()),
                        invStore, trust, Function() scope, pipe2)
                        server2.Start()
                        Dim client2 As New ExchangeCircleLocalHandoverClient(pipe2, peerVerifier:=Function(p) False)
                        Dim deniedSrv As ExchangeCircleLocalJoinResult = Await client2.RequestLocalJoinAsync(
                            sibId, sibKey.Kem, {ExchangeCircleConstants.CapabilityE2e, ExchangeCircleConstants.CapabilityCircle}, scopeText, CancellationToken.None)
                        Assert.Equal(ExchangeCircleLocalHandoverOutcome.UntrustedPeer, deniedSrv.Outcome)
                    End Using

                    ' 3. Server refuses peer missing circle-v1, and refuses key-changed peer.
                    Dim pipe3 As String = "fms-circle-checks-" & Guid.NewGuid().ToString("N")
                    Using server3 As New ExchangeCircleLocalHandoverServer(
                        invId, Function() ExchangeDeviceKey.FromPrivateScalar(invKey.ExportPrivateScalar()),
                        invStore, trust, Function() scope, pipe3)
                        server3.Start()
                        Dim client3 As New ExchangeCircleLocalHandoverClient(pipe3)
                        Dim noCircle As ExchangeCircleLocalJoinResult = Await client3.RequestLocalJoinAsync(
                            sibId, sibKey.Kem, {ExchangeCircleConstants.CapabilityE2e}, scopeText, CancellationToken.None)
                        Assert.Equal(ExchangeCircleLocalPipe.ErrorUnsupported, noCircle.ErrorToken)

                        Assert.True(trust.Keep(invId, sibId, wrongKey.Kem))
                        Dim keyChanged As ExchangeCircleLocalJoinResult = Await client3.RequestLocalJoinAsync(
                            sibId, sibKey.Kem, {ExchangeCircleConstants.CapabilityE2e, ExchangeCircleConstants.CapabilityCircle}, scopeText, CancellationToken.None)
                        Assert.Equal(ExchangeCircleLocalPipe.ErrorKeyChanged, keyChanged.ErrorToken)
                    End Using
                End Using
            End Using
        End Using
    End Function

    <Fact>
    Public Sub ClassifyMyDevices_distinguishes_all_five_statuses_and_never_links_rogue_device()
        Dim scope As Byte() = ServerScopeBytes()
        Dim circleIdRaw(15) As Byte : RandomNumberGenerator.Fill(circleIdRaw)
        Dim circleSecret(31) As Byte : RandomNumberGenerator.Fill(circleSecret)
        Dim circleId As String = ExchangeCircleCrypto.EncodeBase64Url(circleIdRaw)
        Dim state As ExchangeCircleState = MakeCircleState(circleId, circleSecret, 2UI)
        Dim trust As New ExchangeMemorySealedTrustStore()

        Dim selfId As String = ExchangeIds.NewId()
        Dim linkedId As String = ExchangeIds.NewId()
        Dim rogueId As String = ExchangeIds.NewId()
        Dim oldPeerId As String = ExchangeIds.NewId()
        Dim keyChangedId As String = ExchangeIds.NewId()

        Using selfKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate(),
              linkedKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate(),
              rogueKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate(),
              oldKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate(),
              changedOldKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate(),
              changedNewKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate()

            Assert.True(trust.Keep(selfId, keyChangedId, changedOldKey.Kem))
            Dim selfRec = MakeDeviceRecord(selfId, "Self", selfKey.Kem, {"e2e-v1", "circle-v1"},
                ExchangeCircleCrypto.BuildCircleRecord(state, scope, selfId, selfKey.Kem))
            Dim linkedRec = MakeDeviceRecord(linkedId, "Linked", linkedKey.Kem, {"e2e-v1", "circle-v1"},
                ExchangeCircleCrypto.BuildCircleRecord(state, scope, linkedId, linkedKey.Kem))
            ' Rogue device injected by server without circleSecret: bogus tag.
            Dim bogusTag As String = ExchangeCircleCrypto.EncodeBase64Url(New Byte(31) {})
            Dim rogueRec = MakeDeviceRecord(rogueId, "Rogue", rogueKey.Kem, {"e2e-v1", "circle-v1"},
                New ExchangeCircleRecord(1, circleId, 2UI, bogusTag))
            ' Pre-circle-v1 peer lacks circle-v1.
            Dim oldRec = MakeDeviceRecord(oldPeerId, "OldClient", oldKey.Kem, {"e2e-v1"})
            Dim changedRec = MakeDeviceRecord(keyChangedId, "Changed", changedNewKey.Kem, {"e2e-v1", "circle-v1"},
                ExchangeCircleCrypto.BuildCircleRecord(state, scope, keyChangedId, changedNewKey.Kem))

            Dim snap As New ExchangeDirectorySnapshot(1, {selfRec, linkedRec, rogueRec, oldRec, changedRec}, Array.Empty(Of ExchangeResourceRecord)(), Array.Empty(Of ExchangeBroadcastRecord)())
            Dim listed As IReadOnlyList(Of ExchangeKitMyDevice) = ExchangeKitClient.ClassifyMyDevices(snap, selfId, state, scope, trust, True)

            Assert.Equal(5, listed.Count)
            Dim byId = listed.ToDictionary(Function(d) d.DeviceId, StringComparer.Ordinal)

            Assert.Equal(ExchangeKitMyDeviceStatus.ThisDevice, byId(selfId).Status)
            Assert.True(byId(selfId).IsLinked)

            Assert.Equal(ExchangeKitMyDeviceStatus.LinkedMember, byId(linkedId).Status)
            Assert.True(byId(linkedId).IsLinked)

            Assert.Equal(ExchangeKitMyDeviceStatus.UnlinkedAccountDevice, byId(rogueId).Status)
            Assert.False(byId(rogueId).IsLinked)

            Assert.Equal(ExchangeKitMyDeviceStatus.UpdateNeeded, byId(oldPeerId).Status)
            Assert.False(byId(oldPeerId).IsLinked)
            Assert.True(byId(oldPeerId).RequiresUpdate)

            Assert.Equal(ExchangeKitMyDeviceStatus.KeyChanged, byId(keyChangedId).Status)
            Assert.False(byId(keyChangedId).IsLinked)
        End Using
    End Sub

    <Fact>
    Public Sub ClassifyMyDevices_marks_trusted_earlier_epoch_peers_as_pending_secret_update_without_linking_rogue_or_removed()
        Dim scope As Byte() = ServerScopeBytes()
        Dim circleIdRaw(15) As Byte : RandomNumberGenerator.Fill(circleIdRaw)
        Dim secret1(31) As Byte : RandomNumberGenerator.Fill(secret1)
        Dim secret2(31) As Byte : RandomNumberGenerator.Fill(secret2)
        Dim secret3(31) As Byte : RandomNumberGenerator.Fill(secret3)
        Dim secret4(31) As Byte : RandomNumberGenerator.Fill(secret4)
        Dim circleId As String = ExchangeCircleCrypto.EncodeBase64Url(circleIdRaw)

        Dim selfId As String = ExchangeIds.NewId()
        Dim multiEpochOfflineId As String = ExchangeIds.NewId()
        Dim prevEpochPeerId As String = ExchangeIds.NewId()
        Dim removedId As String = ExchangeIds.NewId()
        Dim rogueOldId As String = ExchangeIds.NewId()
        Dim aheadId As String = ExchangeIds.NewId()
        Dim keyChangedOldId As String = ExchangeIds.NewId()

        Dim state1 As ExchangeCircleState = MakeCircleState(circleId, secret1, 1UI)
        Dim state2 As ExchangeCircleState = MakeCircleState(circleId, secret2, 2UI)
        Dim state4 As ExchangeCircleState = MakeCircleState(circleId, secret4, 4UI)
        Dim state3 As ExchangeCircleState = Nothing
        Assert.True(ExchangeCircleState.TryCreate(
            circleId, secret3, 3UI, "", New String() {removedId}, state3,
            trustedMemberIds:=New String() {multiEpochOfflineId, aheadId},
            prevEpoch:=2UI, prevCircleSecret:=secret2))
        Dim trust As New ExchangeMemorySealedTrustStore()

        Using state1
            Using state2
                Using state3
                    Using state4
                        Using selfKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate(),
                              multiKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate(),
                              prevKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate(),
                              removedKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate(),
                              rogueKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate(),
                              aheadKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate(),
                              chgOldKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate(),
                              chgNewKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate()

                            Assert.True(trust.Keep(selfId, keyChangedOldId, chgOldKey.Kem))
                            Dim caps As String() = {"e2e-v1", "circle-v1"}
                            Dim selfRec = MakeDeviceRecord(selfId, "Self", selfKey.Kem, caps,
                                ExchangeCircleCrypto.BuildCircleRecord(state3, scope, selfId, selfKey.Kem))
                            Dim multiRec = MakeDeviceRecord(multiEpochOfflineId, "MultiOffline", multiKey.Kem, caps,
                                ExchangeCircleCrypto.BuildCircleRecord(state1, scope, multiEpochOfflineId, multiKey.Kem), presence:=ExchangeWire.PresenceOffline)
                            Dim prevRec = MakeDeviceRecord(prevEpochPeerId, "PrevEpoch", prevKey.Kem, caps,
                                ExchangeCircleCrypto.BuildCircleRecord(state2, scope, prevEpochPeerId, prevKey.Kem), presence:=ExchangeWire.PresenceOffline)
                            Dim removedRec = MakeDeviceRecord(removedId, "RemovedPrev", removedKey.Kem, caps,
                                ExchangeCircleCrypto.BuildCircleRecord(state2, scope, removedId, removedKey.Kem), presence:=ExchangeWire.PresenceOffline)
                            Dim bogusTag As String = ExchangeCircleCrypto.EncodeBase64Url(New Byte(31) {})
                            Dim rogueRec = MakeDeviceRecord(rogueOldId, "RogueOld", rogueKey.Kem, caps,
                                New ExchangeCircleRecord(1, circleId, 1UI, bogusTag), presence:=ExchangeWire.PresenceOffline)
                            Dim aheadRec = MakeDeviceRecord(aheadId, "Ahead", aheadKey.Kem, caps,
                                ExchangeCircleCrypto.BuildCircleRecord(state4, scope, aheadId, aheadKey.Kem))
                            Dim chgRec = MakeDeviceRecord(keyChangedOldId, "ChangedOld", chgNewKey.Kem, caps,
                                ExchangeCircleCrypto.BuildCircleRecord(state1, scope, keyChangedOldId, chgNewKey.Kem))

                            Dim snap As New ExchangeDirectorySnapshot(
                                1, {selfRec, multiRec, prevRec, removedRec, rogueRec, aheadRec, chgRec},
                                Array.Empty(Of ExchangeResourceRecord)(), Array.Empty(Of ExchangeBroadcastRecord)())
                            Dim listed As IReadOnlyList(Of ExchangeKitMyDevice) = ExchangeKitClient.ClassifyMyDevices(snap, selfId, state3, scope, trust, True)
                            Dim byId = listed.ToDictionary(Function(d) d.DeviceId, StringComparer.Ordinal)

                            Assert.Equal(ExchangeKitMyDeviceStatus.PendingSecretUpdate, byId(multiEpochOfflineId).Status)
                            Assert.True(byId(multiEpochOfflineId).IsLinked)
                            Assert.False(byId(multiEpochOfflineId).CanReceiveFiles)

                            Assert.Equal(ExchangeKitMyDeviceStatus.PendingSecretUpdate, byId(prevEpochPeerId).Status)
                            Assert.True(byId(prevEpochPeerId).IsLinked)
                            Assert.False(byId(prevEpochPeerId).CanReceiveFiles)

                            Assert.Equal(ExchangeKitMyDeviceStatus.UnlinkedAccountDevice, byId(removedId).Status)
                            Assert.False(byId(removedId).IsLinked)

                            Assert.Equal(ExchangeKitMyDeviceStatus.UnlinkedAccountDevice, byId(rogueOldId).Status)
                            Assert.False(byId(rogueOldId).IsLinked)

                            Assert.Equal(ExchangeKitMyDeviceStatus.UnlinkedAccountDevice, byId(aheadId).Status)
                            Assert.False(byId(aheadId).IsLinked)

                            Assert.Equal(ExchangeKitMyDeviceStatus.KeyChanged, byId(keyChangedOldId).Status)
                            Assert.False(byId(keyChangedOldId).IsLinked)

                            Dim store As New ExchangeMemoryCircleStore()
                            Assert.True(store.Save(state3))
                            Dim proc As New ExchangeCircleRotationProcessor()
                            proc.RefreshTrustedMembers(state3, scope, snap, selfId, trust, store)
                            Dim reloaded As ExchangeCircleState = Nothing
                            Assert.True(store.TryLoad(reloaded))
                            Using reloaded
                                Assert.Contains(prevEpochPeerId, reloaded.TrustedMemberIds)
                                Assert.DoesNotContain(removedId, reloaded.TrustedMemberIds)
                                Assert.DoesNotContain(rogueOldId, reloaded.TrustedMemberIds)
                            End Using
                        End Using
                    End Using
                End Using
            End Using
        End Using
    End Sub

    <Fact>
    Public Sub CheckFallenOut_detects_strictly_behind_epoch_and_ignores_healthy_removed_and_other_circles()
        Dim scope As Byte() = ServerScopeBytes()
        Dim cidRaw(15) As Byte : RandomNumberGenerator.Fill(cidRaw)
        Dim otherCidRaw(15) As Byte : RandomNumberGenerator.Fill(otherCidRaw)
        Dim secret1(31) As Byte : RandomNumberGenerator.Fill(secret1)
        Dim secret2(31) As Byte : RandomNumberGenerator.Fill(secret2)
        Dim secret5(31) As Byte : RandomNumberGenerator.Fill(secret5)
        Dim circleId As String = ExchangeCircleCrypto.EncodeBase64Url(cidRaw)
        Dim otherCircleId As String = ExchangeCircleCrypto.EncodeBase64Url(otherCidRaw)
        Dim trust As New ExchangeMemorySealedTrustStore()

        Dim selfId As String = ExchangeIds.NewId()
        Dim healthyId As String = ExchangeIds.NewId()
        Dim behindId As String = ExchangeIds.NewId()
        Dim aheadId As String = ExchangeIds.NewId()
        Dim removedId As String = ExchangeIds.NewId()
        Dim changedId As String = ExchangeIds.NewId()
        Dim oldClientId As String = ExchangeIds.NewId()
        Dim otherCirclePeerId As String = ExchangeIds.NewId()

        Dim localState As ExchangeCircleState = MakeCircleState(circleId, secret1, 1UI, {removedId})
        Dim stateEpoch2 As ExchangeCircleState = MakeCircleState(circleId, secret2, 2UI)
        Dim otherState5 As ExchangeCircleState = MakeCircleState(otherCircleId, secret5, 5UI)

        Using selfKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate(),
              healthyKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate(),
              behindKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate(),
              aheadKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate(),
              removedKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate(),
              changedOldKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate(),
              changedNewKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate(),
              oldClientKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate(),
              otherKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate()

            Assert.True(trust.Keep(selfId, changedId, changedOldKey.Kem))

            Dim selfRec = MakeDeviceRecord(selfId, "Self", selfKey.Kem, {"e2e-v1", "circle-v1"},
                ExchangeCircleCrypto.BuildCircleRecord(localState, scope, selfId, selfKey.Kem))
            Dim healthyRec = MakeDeviceRecord(healthyId, "Healthy", healthyKey.Kem, {"e2e-v1", "circle-v1"},
                ExchangeCircleCrypto.BuildCircleRecord(localState, scope, healthyId, healthyKey.Kem))
            Dim healthy2Id As String = ExchangeIds.NewId()
            Using healthy2Key As ExchangeDeviceKey = ExchangeDeviceKey.Generate()
                Dim healthy2Rec = MakeDeviceRecord(healthy2Id, "Healthy2", healthy2Key.Kem, {"e2e-v1", "circle-v1"},
                    ExchangeCircleCrypto.BuildCircleRecord(localState, scope, healthy2Id, healthy2Key.Kem))
                Dim offlineBehindRec = MakeDeviceRecord(behindId, "Behind", behindKey.Kem, {"e2e-v1", "circle-v1"},
                    ExchangeCircleCrypto.BuildCircleRecord(localState, scope, behindId, behindKey.Kem),
                    presence:=ExchangeWire.PresenceOffline)
                Dim aheadRec = MakeDeviceRecord(aheadId, "Ahead", aheadKey.Kem, {"e2e-v1", "circle-v1"},
                    ExchangeCircleCrypto.BuildCircleRecord(stateEpoch2, scope, aheadId, aheadKey.Kem))
                Dim offlineAheadRec = MakeDeviceRecord(aheadId, "AheadOffline", aheadKey.Kem, {"e2e-v1", "circle-v1"},
                    ExchangeCircleCrypto.BuildCircleRecord(stateEpoch2, scope, aheadId, aheadKey.Kem),
                    presence:=ExchangeWire.PresenceOffline)
                Dim removedRec = MakeDeviceRecord(removedId, "Removed", removedKey.Kem, {"e2e-v1", "circle-v1"},
                    ExchangeCircleCrypto.BuildCircleRecord(stateEpoch2, scope, removedId, removedKey.Kem))
                Dim changedRec = MakeDeviceRecord(changedId, "Changed", changedNewKey.Kem, {"e2e-v1", "circle-v1"},
                    ExchangeCircleCrypto.BuildCircleRecord(stateEpoch2, scope, changedId, changedNewKey.Kem))
                Dim oldClientRec = MakeDeviceRecord(oldClientId, "Old", oldClientKey.Kem, {"e2e-v1"})
                Dim otherCircleRec = MakeDeviceRecord(otherCirclePeerId, "Other", otherKey.Kem, {"e2e-v1", "circle-v1"},
                    ExchangeCircleCrypto.BuildCircleRecord(otherState5, scope, otherCirclePeerId, otherKey.Kem))
                Dim badTagRec = MakeDeviceRecord(ExchangeIds.NewId(), "BadTag", oldClientKey.Kem, {"e2e-v1", "circle-v1"},
                    New ExchangeCircleRecord(1, circleId, 1UI, ExchangeCircleCrypto.EncodeBase64Url(New Byte(31) {})))

                ' Solo device -> not behind, no relink note, may give secret.
                Dim soloSnap As New ExchangeDirectorySnapshot(1, {selfRec}, Array.Empty(Of ExchangeResourceRecord)(), Array.Empty(Of ExchangeBroadcastRecord)())
                Dim soloRes As ExchangeCircleFallenOutCheck = ExchangeCircleLocalRepair.CheckFallenOut(localState, scope, soloSnap, selfId, trust)
                Assert.False(soloRes.IsFallenOut)
                Assert.False(soloRes.ShowRelinkNote)
                Assert.True(soloRes.MayGiveSecret)

                ' Healthy verified peer only -> not behind, no relink note, may give secret.
                Dim healthyOnlySnap As New ExchangeDirectorySnapshot(1, {selfRec, healthyRec}, Array.Empty(Of ExchangeResourceRecord)(), Array.Empty(Of ExchangeBroadcastRecord)())
                Dim healthyOnlyRes As ExchangeCircleFallenOutCheck = ExchangeCircleLocalRepair.CheckFallenOut(localState, scope, healthyOnlySnap, selfId, trust)
                Assert.False(healthyOnlyRes.IsFallenOut)
                Assert.False(healthyOnlyRes.ShowRelinkNote)
                Assert.True(healthyOnlyRes.MayGiveSecret)
                Assert.Equal(1, healthyOnlyRes.VerifiedPeersAtLocalEpoch)

                ' Two online verified peers at local epoch PLUS one ahead -> behind (DEVICE-EXCHANGE 1.57 item JW).
                Dim groupFallenSnap As New ExchangeDirectorySnapshot(1, {selfRec, healthyRec, healthy2Rec, aheadRec}, Array.Empty(Of ExchangeResourceRecord)(), Array.Empty(Of ExchangeBroadcastRecord)())
                Dim groupFallenRes As ExchangeCircleFallenOutCheck = ExchangeCircleLocalRepair.CheckFallenOut(localState, scope, groupFallenSnap, selfId, trust)
                Assert.True(groupFallenRes.IsFallenOut)
                Assert.True(groupFallenRes.ShowRelinkNote)
                Assert.False(groupFallenRes.MayGiveSecret)
                Assert.Equal(2, groupFallenRes.VerifiedPeersAtLocalEpoch)
                Assert.Equal(2UI, groupFallenRes.HighestPeerEpoch)

                ' Offline ahead peer alongside online verified peer -> still behind.
                Dim offlineAheadSnap As New ExchangeDirectorySnapshot(1, {selfRec, healthyRec, offlineAheadRec}, Array.Empty(Of ExchangeResourceRecord)(), Array.Empty(Of ExchangeBroadcastRecord)())
                Dim offlineAheadRes As ExchangeCircleFallenOutCheck = ExchangeCircleLocalRepair.CheckFallenOut(localState, scope, offlineAheadSnap, selfId, trust)
                Assert.True(offlineAheadRes.IsFallenOut)
                Assert.True(offlineAheadRes.ShowRelinkNote)
                Assert.False(offlineAheadRes.MayGiveSecret)
                Assert.Equal(2UI, offlineAheadRes.HighestPeerEpoch)

                ' Online peer ahead (epoch 2) with 0 verified -> True.
                Dim fallenSnap As New ExchangeDirectorySnapshot(1, {selfRec, aheadRec}, Array.Empty(Of ExchangeResourceRecord)(), Array.Empty(Of ExchangeBroadcastRecord)())
                Dim fallenRes As ExchangeCircleFallenOutCheck = ExchangeCircleLocalRepair.CheckFallenOut(localState, scope, fallenSnap, selfId, trust)
                Assert.True(fallenRes.IsFallenOut)
                Assert.True(fallenRes.ShowRelinkNote)
                Assert.False(fallenRes.MayGiveSecret)
                Assert.Equal(2UI, fallenRes.HighestPeerEpoch)

                ' Online peer ahead (epoch 2) even when an offline sibling is still stuck at epoch 1 -> True.
                Dim stalePairSnap As New ExchangeDirectorySnapshot(1, {selfRec, offlineBehindRec, aheadRec}, Array.Empty(Of ExchangeResourceRecord)(), Array.Empty(Of ExchangeBroadcastRecord)())
                Dim stalePairRes As ExchangeCircleFallenOutCheck = ExchangeCircleLocalRepair.CheckFallenOut(localState, scope, stalePairSnap, selfId, trust)
                Assert.True(stalePairRes.IsFallenOut)
                Assert.Equal(2UI, stalePairRes.HighestPeerEpoch)

                ' Current member (epoch 2) while all same-circle peers are behind (epoch 1) -> not behind, no relink note, may give secret.
                Dim currentSelfRec = MakeDeviceRecord(selfId, "Self", selfKey.Kem, {"e2e-v1", "circle-v1"},
                    ExchangeCircleCrypto.BuildCircleRecord(stateEpoch2, scope, selfId, selfKey.Kem))
                Dim allBehindSnap As New ExchangeDirectorySnapshot(1, {currentSelfRec, healthyRec, offlineBehindRec}, Array.Empty(Of ExchangeResourceRecord)(), Array.Empty(Of ExchangeBroadcastRecord)())
                Dim allBehindRes As ExchangeCircleFallenOutCheck = ExchangeCircleLocalRepair.CheckFallenOut(stateEpoch2, scope, allBehindSnap, selfId, trust)
                Assert.False(allBehindRes.IsFallenOut)
                Assert.False(allBehindRes.ShowRelinkNote)
                Assert.True(allBehindRes.MayGiveSecret)
                Assert.Equal(0, allBehindRes.VerifiedPeersAtLocalEpoch)

                ' Narrowed JR(3): 0 verified + wrong-tag same-epoch circle-v1 peer -> ShowRelinkNote=True, IsFallenOut=False, MayGiveSecret=True.
                Dim badTagSnap As New ExchangeDirectorySnapshot(1, {selfRec, badTagRec}, Array.Empty(Of ExchangeResourceRecord)(), Array.Empty(Of ExchangeBroadcastRecord)())
                Dim badTagRes As ExchangeCircleFallenOutCheck = ExchangeCircleLocalRepair.CheckFallenOut(localState, scope, badTagSnap, selfId, trust)
                Assert.False(badTagRes.IsFallenOut)
                Assert.True(badTagRes.ShowRelinkNote)
                Assert.True(badTagRes.MayGiveSecret)

                ' Narrowed JR(3): 0 verified + other-circle circle-v1 peer -> ShowRelinkNote=True, IsFallenOut=False.
                Dim otherOnlySnap As New ExchangeDirectorySnapshot(1, {selfRec, otherCircleRec}, Array.Empty(Of ExchangeResourceRecord)(), Array.Empty(Of ExchangeBroadcastRecord)())
                Dim otherOnlyRes As ExchangeCircleFallenOutCheck = ExchangeCircleLocalRepair.CheckFallenOut(localState, scope, otherOnlySnap, selfId, trust)
                Assert.False(otherOnlyRes.IsFallenOut)
                Assert.True(otherOnlyRes.ShowRelinkNote)
                Assert.True(otherOnlyRes.MayGiveSecret)

                ' Narrowed JR(3): 0 verified + older-build peer lacking circle-v1 -> ShowRelinkNote=False, IsFallenOut=False.
                Dim oldWithCircleRec = MakeDeviceRecord(oldClientId, "OldCircle", oldClientKey.Kem, {"e2e-v1"},
                    ExchangeCircleCrypto.BuildCircleRecord(localState, scope, oldClientId, oldClientKey.Kem))
                Dim oldOnlySnap As New ExchangeDirectorySnapshot(1, {selfRec, oldWithCircleRec}, Array.Empty(Of ExchangeResourceRecord)(), Array.Empty(Of ExchangeBroadcastRecord)())
                Dim oldOnlyRes As ExchangeCircleFallenOutCheck = ExchangeCircleLocalRepair.CheckFallenOut(localState, scope, oldOnlySnap, selfId, trust)
                Assert.False(oldOnlyRes.IsFallenOut)
                Assert.False(oldOnlyRes.ShowRelinkNote)
                Assert.True(oldOnlyRes.MayGiveSecret)

                ' Different circleId at epoch 5, removed peer, key-changed peer, and pre-circle-v1 peer alongside a verified peer -> ignored.
                Dim ignoredSnap As New ExchangeDirectorySnapshot(1, {selfRec, healthyRec, removedRec, changedRec, oldClientRec, otherCircleRec}, Array.Empty(Of ExchangeResourceRecord)(), Array.Empty(Of ExchangeBroadcastRecord)())
                Dim ignoredRes As ExchangeCircleFallenOutCheck = ExchangeCircleLocalRepair.CheckFallenOut(localState, scope, ignoredSnap, selfId, trust)
                Assert.False(ignoredRes.IsFallenOut)
                Assert.False(ignoredRes.ShowRelinkNote)
                Assert.True(ignoredRes.MayGiveSecret)
            End Using
        End Using
    End Sub

    <Fact>
    Public Async Function Local_repair_round_trip_replaces_stale_state_silently_over_named_pipe() As Task
        Dim scope As Byte() = ServerScopeBytes()
        Dim scopeText As String = Encoding.UTF8.GetString(scope)
        Dim pipeName As String = "fms-circle-repair-" & Guid.NewGuid().ToString("N")
        Dim invId As String = ExchangeIds.NewId()
        Dim sibId As String = ExchangeIds.NewId()
        Dim removedId As String = ExchangeIds.NewId()
        Dim staleTrustedId As String = ExchangeIds.NewId()
        Dim circleIdRaw(15) As Byte : RandomNumberGenerator.Fill(circleIdRaw)
        Dim secret1(31) As Byte : RandomNumberGenerator.Fill(secret1)
        Dim secret3(31) As Byte : RandomNumberGenerator.Fill(secret3)
        Dim circleId As String = ExchangeCircleCrypto.EncodeBase64Url(circleIdRaw)

        Dim invStore As New ExchangeMemoryCircleStore()
        Dim sibStore As New ExchangeMemoryCircleStore()
        Dim invTrust As New ExchangeMemorySealedTrustStore()
        Dim sibTrust As New ExchangeMemorySealedTrustStore()
        Assert.True(invStore.Save(MakeCircleState(circleId, secret3, 3UI, {removedId})))
        Dim staleState As ExchangeCircleState = Nothing
        Assert.True(ExchangeCircleState.TryCreate(circleId, secret1, 1UI, "", {removedId}, staleState, {staleTrustedId}))
        Assert.True(sibStore.Save(staleState))
        staleState.Dispose()

        Dim joinedCount As Integer = 0
        Dim repairedCount As Integer = 0

        Using invKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate()
            Using sibKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate()
                Using server As New ExchangeCircleLocalHandoverServer(
                    invId,
                    Function() ExchangeDeviceKey.FromPrivateScalar(invKey.ExportPrivateScalar()),
                    invStore, invTrust, Function() scope, pipeName,
                    onSiblingJoined:=Sub(id) Interlocked.Increment(joinedCount),
                    onSiblingRepaired:=Sub(id) Interlocked.Increment(repairedCount))
                    server.Start()

                    Dim client As New ExchangeCircleLocalHandoverClient(pipeName)
                    Dim repairRes As ExchangeCircleLocalJoinResult = Await client.RequestLocalRepairAsync(
                        sibId, sibKey.Kem, {ExchangeCircleConstants.CapabilityE2e, ExchangeCircleConstants.CapabilityCircle},
                        scopeText, circleId, 1UI, CancellationToken.None)
                    Assert.True(repairRes.Succeeded)
                    Assert.Equal(1, Volatile.Read(repairedCount))
                    Assert.Equal(0, Volatile.Read(joinedCount))

                    Using opened As ExchangeCircleJoinOpenResult = ExchangeCircleBoxes.OpenJoinBox(
                        repairRes.Reply.Box, sibId, sibKey, repairRes.Reply.LinkId, invId,
                        Function(id) If(id = invId, invKey.Kem, Nothing))
                        Assert.True(opened.Succeeded)
                        Assert.Equal(ExchangeCircleConstants.MethodLocal, opened.Payload.Method)
                        Assert.Equal("", opened.Payload.Proof)
                        Assert.Equal(3UI, opened.Payload.Epoch)
                    End Using

                    Using done As ExchangeCircleLocalRepairCommitResult = ExchangeCircleLocalHandoverClient.VerifyAndCommitLocalRepair(
                        repairRes.Reply, scope, sibId, sibKey, sibTrust, sibStore)
                        Assert.True(done.Succeeded)
                        Assert.Equal(3UI, done.State.Epoch)
                        Assert.Equal(circleId, done.State.CircleId)
                        Assert.Contains(removedId, done.State.RemovedDeviceIds)
                        Assert.DoesNotContain(staleTrustedId, done.State.TrustedMemberIds)
                        Assert.Contains(invId, done.State.TrustedMemberIds)
                        Dim reloaded As ExchangeCircleState = Nothing
                        Assert.True(sibStore.TryLoad(reloaded))
                        Using reloaded
                            Assert.Equal(3UI, reloaded.Epoch)
                            Assert.Equal(secret3, reloaded.CopySecret())
                            Assert.Equal(ExchangeCircleMemberStatus.Verified,
                                ExchangeCircleCrypto.VerifyMember(reloaded, scope, sibId, sibKey.Kem,
                                    {ExchangeCircleConstants.CapabilityE2e, ExchangeCircleConstants.CapabilityCircle}, False, done.Record))
                        End Using
                    End Using
                End Using
            End Using
        End Using
    End Function

    <Fact>
    Public Async Function Local_repair_refuses_sibling_not_ahead_wrong_circle_removed_sibling_and_stale_v1_reply() As Task
        Dim scope As Byte() = ServerScopeBytes()
        Dim scopeText As String = Encoding.UTF8.GetString(scope)
        Dim invId As String = ExchangeIds.NewId()
        Dim sibId As String = ExchangeIds.NewId()
        Dim cidRaw(15) As Byte : RandomNumberGenerator.Fill(cidRaw)
        Dim otherCidRaw(15) As Byte : RandomNumberGenerator.Fill(otherCidRaw)
        Dim secret1(31) As Byte : RandomNumberGenerator.Fill(secret1)
        Dim secret2(31) As Byte : RandomNumberGenerator.Fill(secret2)
        Dim secret3(31) As Byte : RandomNumberGenerator.Fill(secret3)
        Dim circleId As String = ExchangeCircleCrypto.EncodeBase64Url(cidRaw)
        Dim otherCircleId As String = ExchangeCircleCrypto.EncodeBase64Url(otherCidRaw)

        Using invKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate(),
              sibKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate()
            Dim trust As New ExchangeMemorySealedTrustStore()

            ' 1. Server at same epoch 1 -> ErrorNotAhead.
            Dim invStore1 As New ExchangeMemoryCircleStore()
            Assert.True(invStore1.Save(MakeCircleState(circleId, secret1, 1UI)))
            Dim pipe1 As String = "fms-circle-rep-eq-" & Guid.NewGuid().ToString("N")
            Using srv1 As New ExchangeCircleLocalHandoverServer(
                invId, Function() ExchangeDeviceKey.FromPrivateScalar(invKey.ExportPrivateScalar()),
                invStore1, trust, Function() scope, pipe1)
                srv1.Start()
                Dim cli1 As New ExchangeCircleLocalHandoverClient(pipe1)
                Dim resNotAhead As ExchangeCircleLocalJoinResult = Await cli1.RequestLocalRepairAsync(
                    sibId, sibKey.Kem, {ExchangeCircleConstants.CapabilityE2e, ExchangeCircleConstants.CapabilityCircle},
                    scopeText, circleId, 1UI, CancellationToken.None)
                Assert.False(resNotAhead.Succeeded)
                Assert.Equal(ExchangeCircleLocalPipe.ErrorNotAhead, resNotAhead.ErrorToken)

                ' Backward-compat v1 check: stale v1 RequestLocalJoinAsync reply refused locally by VerifyAndCommitLocalRepair.
                Dim v1Reply As ExchangeCircleLocalJoinResult = Await cli1.RequestLocalJoinAsync(
                    sibId, sibKey.Kem, {ExchangeCircleConstants.CapabilityE2e, ExchangeCircleConstants.CapabilityCircle},
                    scopeText, CancellationToken.None)
                Assert.True(v1Reply.Succeeded)
                Dim sibStoreLocal As New ExchangeMemoryCircleStore()
                Assert.True(sibStoreLocal.Save(MakeCircleState(circleId, secret1, 1UI)))
                Using commitNotAhead As ExchangeCircleLocalRepairCommitResult = ExchangeCircleLocalHandoverClient.VerifyAndCommitLocalRepair(
                    v1Reply.Reply, scope, sibId, sibKey, New ExchangeMemorySealedTrustStore(), sibStoreLocal)
                    Assert.False(commitNotAhead.Succeeded)
                    Assert.Equal(ExchangeCircleLocalRepairCommitOutcome.NotAhead, commitNotAhead.Outcome)
                End Using
            End Using

            ' 2. Server with different circleId -> ErrorScopeMismatch (and client-side CircleIdMismatch for v1 reply).
            Dim invStoreOther As New ExchangeMemoryCircleStore()
            Assert.True(invStoreOther.Save(MakeCircleState(otherCircleId, secret2, 2UI)))
            Dim pipe2 As String = "fms-circle-rep-cid-" & Guid.NewGuid().ToString("N")
            Using srv2 As New ExchangeCircleLocalHandoverServer(
                invId, Function() ExchangeDeviceKey.FromPrivateScalar(invKey.ExportPrivateScalar()),
                invStoreOther, trust, Function() scope, pipe2)
                srv2.Start()
                Dim cli2 As New ExchangeCircleLocalHandoverClient(pipe2)
                Dim resWrongCid As ExchangeCircleLocalJoinResult = Await cli2.RequestLocalRepairAsync(
                    sibId, sibKey.Kem, {ExchangeCircleConstants.CapabilityE2e, ExchangeCircleConstants.CapabilityCircle},
                    scopeText, circleId, 1UI, CancellationToken.None)
                Assert.False(resWrongCid.Succeeded)
                Assert.Equal(ExchangeCircleLocalPipe.ErrorScopeMismatch, resWrongCid.ErrorToken)

                Dim v1Other As ExchangeCircleLocalJoinResult = Await cli2.RequestLocalJoinAsync(
                    sibId, sibKey.Kem, {ExchangeCircleConstants.CapabilityE2e, ExchangeCircleConstants.CapabilityCircle},
                    scopeText, CancellationToken.None)
                Assert.True(v1Other.Succeeded)
                Dim sibStoreLocal As New ExchangeMemoryCircleStore()
                Assert.True(sibStoreLocal.Save(MakeCircleState(circleId, secret1, 1UI)))
                Using commitCid As ExchangeCircleLocalRepairCommitResult = ExchangeCircleLocalHandoverClient.VerifyAndCommitLocalRepair(
                    v1Other.Reply, scope, sibId, sibKey, New ExchangeMemorySealedTrustStore(), sibStoreLocal)
                    Assert.False(commitCid.Succeeded)
                    Assert.Equal(ExchangeCircleLocalRepairCommitOutcome.CircleIdMismatch, commitCid.Outcome)
                End Using
            End Using

            ' 3. Server whose RemovedDeviceIds includes sibId -> ErrorRemoved.
            Dim invStoreRem As New ExchangeMemoryCircleStore()
            Assert.True(invStoreRem.Save(MakeCircleState(circleId, secret2, 2UI, {sibId})))
            Dim pipe3 As String = "fms-circle-rep-rem-" & Guid.NewGuid().ToString("N")
            Using srv3 As New ExchangeCircleLocalHandoverServer(
                invId, Function() ExchangeDeviceKey.FromPrivateScalar(invKey.ExportPrivateScalar()),
                invStoreRem, trust, Function() scope, pipe3)
                srv3.Start()
                Dim cli3 As New ExchangeCircleLocalHandoverClient(pipe3)
                Dim resRem As ExchangeCircleLocalJoinResult = Await cli3.RequestLocalRepairAsync(
                    sibId, sibKey.Kem, {ExchangeCircleConstants.CapabilityE2e, ExchangeCircleConstants.CapabilityCircle},
                    scopeText, circleId, 1UI, CancellationToken.None)
                Assert.False(resRem.Succeeded)
                Assert.Equal(ExchangeCircleLocalPipe.ErrorRemoved, resRem.ErrorToken)
            End Using

            ' 4. Concurrent local advance before commit -> NotAhead and store stays at epoch 3.
            Dim invStore2 As New ExchangeMemoryCircleStore()
            Assert.True(invStore2.Save(MakeCircleState(circleId, secret2, 2UI)))
            Dim pipe4 As String = "fms-circle-rep-race-" & Guid.NewGuid().ToString("N")
            Using srv4 As New ExchangeCircleLocalHandoverServer(
                invId, Function() ExchangeDeviceKey.FromPrivateScalar(invKey.ExportPrivateScalar()),
                invStore2, trust, Function() scope, pipe4)
                srv4.Start()
                Dim cli4 As New ExchangeCircleLocalHandoverClient(pipe4)
                Dim repEpoch2 As ExchangeCircleLocalJoinResult = Await cli4.RequestLocalRepairAsync(
                    sibId, sibKey.Kem, {ExchangeCircleConstants.CapabilityE2e, ExchangeCircleConstants.CapabilityCircle},
                    scopeText, circleId, 1UI, CancellationToken.None)
                Assert.True(repEpoch2.Succeeded)
                Dim sibStoreRace As New ExchangeMemoryCircleStore()
                Assert.True(sibStoreRace.Save(MakeCircleState(circleId, secret3, 3UI)))
                Using commitRace As ExchangeCircleLocalRepairCommitResult = ExchangeCircleLocalHandoverClient.VerifyAndCommitLocalRepair(
                    repEpoch2.Reply, scope, sibId, sibKey, New ExchangeMemorySealedTrustStore(), sibStoreRace)
                    Assert.False(commitRace.Succeeded)
                    Assert.Equal(ExchangeCircleLocalRepairCommitOutcome.NotAhead, commitRace.Outcome)
                End Using
                Dim kept As ExchangeCircleState = Nothing
                Assert.True(sibStoreRace.TryLoad(kept))
                Using kept
                    Assert.Equal(3UI, kept.Epoch)
                End Using
            End Using
        End Using
    End Function

    <Fact>
    Public Sub Local_repair_pacer_backs_off_exponentially_and_resets_on_epoch_change_or_success()
        Dim nowMs As Long = 0L
        Dim pacer As New ExchangeCircleLocalRepairPacer(Function() nowMs, initialBackoffMs:=5000L, maxBackoffMs:=20000L)
        Const cid As String = "circle-a"

        Assert.True(pacer.CanAttemptNow(cid, 1UI))
        Assert.Equal(ExchangeCircleLocalRepairPaceDecision.Allowed, pacer.TryBeginAttempt(cid, 1UI))
        Assert.Equal(ExchangeCircleLocalRepairPaceDecision.InFlight, pacer.TryBeginAttempt(cid, 1UI))
        Assert.False(pacer.CanAttemptNow(cid, 1UI))

        ' CancelAttempt releases in-flight without escalating backoff.
        pacer.CancelAttempt()
        Assert.True(pacer.CanAttemptNow(cid, 1UI))
        Assert.Equal(ExchangeCircleLocalRepairPaceDecision.Allowed, pacer.TryBeginAttempt(cid, 1UI))

        ' Failure 1 -> 5000 ms backoff.
        pacer.RecordFailure(cid, 1UI)
        nowMs = 4999L
        Assert.False(pacer.CanAttemptNow(cid, 1UI))
        Assert.Equal(ExchangeCircleLocalRepairPaceDecision.Throttled, pacer.TryBeginAttempt(cid, 1UI))
        nowMs = 5000L
        Assert.Equal(ExchangeCircleLocalRepairPaceDecision.Allowed, pacer.TryBeginAttempt(cid, 1UI))

        ' Failure 2 -> 10000 ms backoff.
        pacer.RecordFailure(cid, 1UI)
        nowMs = 14999L
        Assert.Equal(ExchangeCircleLocalRepairPaceDecision.Throttled, pacer.TryBeginAttempt(cid, 1UI))
        nowMs = 15000L
        Assert.Equal(ExchangeCircleLocalRepairPaceDecision.Allowed, pacer.TryBeginAttempt(cid, 1UI))

        ' Failure 3 -> 20000 ms (capped at maxBackoffMs).
        pacer.RecordFailure(cid, 1UI)
        nowMs = 34999L
        Assert.Equal(ExchangeCircleLocalRepairPaceDecision.Throttled, pacer.TryBeginAttempt(cid, 1UI))
        nowMs = 35000L
        Assert.Equal(ExchangeCircleLocalRepairPaceDecision.Allowed, pacer.TryBeginAttempt(cid, 1UI))

        ' Failure 4 -> still capped at 20000 ms.
        pacer.RecordFailure(cid, 1UI)
        nowMs = 54999L
        Assert.Equal(ExchangeCircleLocalRepairPaceDecision.Throttled, pacer.TryBeginAttempt(cid, 1UI))

        ' Epoch change resets backoff immediately.
        Assert.True(pacer.CanAttemptNow(cid, 2UI))
        Assert.Equal(ExchangeCircleLocalRepairPaceDecision.Allowed, pacer.TryBeginAttempt(cid, 2UI))
        pacer.RecordFailure(cid, 2UI)
        Assert.False(pacer.CanAttemptNow(cid, 2UI))

        ' Success resets backoff immediately.
        pacer.RecordSuccess()
        Assert.True(pacer.CanAttemptNow(cid, 2UI))
        Assert.Equal(ExchangeCircleLocalRepairPaceDecision.Allowed, pacer.TryBeginAttempt(cid, 2UI))
    End Sub

    <Fact>
    Public Async Function Local_repair_missing_pipe_returns_not_running_and_pacer_blocks_loop() As Task
        Dim nowMs As Long = 0L
        Dim pacer As New ExchangeCircleLocalRepairPacer(Function() nowMs, initialBackoffMs:=5000L, maxBackoffMs:=30000L)
        Dim missingPipe As String = "fms-circle-missing-" & Guid.NewGuid().ToString("N")
        Dim scopeText As String = Encoding.UTF8.GetString(ServerScopeBytes())
        Dim cidRaw(15) As Byte : RandomNumberGenerator.Fill(cidRaw)
        Dim circleId As String = ExchangeCircleCrypto.EncodeBase64Url(cidRaw)

        Using sibKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate()
            Assert.Equal(ExchangeCircleLocalRepairPaceDecision.Allowed, pacer.TryBeginAttempt(circleId, 1UI))
            Dim cli As New ExchangeCircleLocalHandoverClient(missingPipe, connectTimeoutMs:=200)
            Dim res As ExchangeCircleLocalJoinResult = Await cli.RequestLocalRepairAsync(
                ExchangeIds.NewId(), sibKey.Kem, {ExchangeCircleConstants.CapabilityE2e, ExchangeCircleConstants.CapabilityCircle},
                scopeText, circleId, 1UI, CancellationToken.None)
            Assert.Equal(ExchangeCircleLocalHandoverOutcome.NotRunning, res.Outcome)
            pacer.RecordFailure(circleId, 1UI)
            Assert.Equal(ExchangeCircleLocalRepairPaceDecision.Throttled, pacer.TryBeginAttempt(circleId, 1UI))
        End Using
    End Function

    <Fact>
    Public Async Function Local_handover_server_refuses_with_not_ready_when_isBehind_is_true() As Task
        Dim scope As Byte() = ServerScopeBytes()
        Dim scopeText As String = Encoding.UTF8.GetString(scope)
        Dim pipeName As String = "fms-circle-behind-" & Guid.NewGuid().ToString("N")
        Dim invId As String = ExchangeIds.NewId()
        Dim sibId As String = ExchangeIds.NewId()
        Dim cidRaw(15) As Byte : RandomNumberGenerator.Fill(cidRaw)
        Dim secret1(31) As Byte : RandomNumberGenerator.Fill(secret1)
        Dim circleId As String = ExchangeCircleCrypto.EncodeBase64Url(cidRaw)
        Dim invStore As New ExchangeMemoryCircleStore()
        Assert.True(invStore.Save(MakeCircleState(circleId, secret1, 2UI)))
        Dim behind As Boolean = True

        Using invKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate(),
              sibKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate()
            Using server As New ExchangeCircleLocalHandoverServer(
                invId, Function() ExchangeDeviceKey.FromPrivateScalar(invKey.ExportPrivateScalar()),
                invStore, New ExchangeMemorySealedTrustStore(), Function() scope, pipeName,
                prepareEnrollAsync:=Function(ct) Task.FromResult(New ExchangeCircleLocalEnrollInfo(TestEndpoint, TestFingerprint, TestLogin, "ABCD2345")),
                isBehind:=Function() Volatile.Read(behind))
                server.Start()
                Dim client As New ExchangeCircleLocalHandoverClient(pipeName)

                Using enrollDenied As ExchangeCircleLocalEnrollResult = Await client.RequestEnrollInfoAsync(CancellationToken.None)
                    Assert.False(enrollDenied.Succeeded)
                    Assert.Equal(ExchangeCircleLocalPipe.ErrorNotReady, enrollDenied.ErrorToken)
                End Using

                Dim joinDenied As ExchangeCircleLocalJoinResult = Await client.RequestLocalJoinAsync(
                    sibId, sibKey.Kem, {ExchangeCircleConstants.CapabilityE2e, ExchangeCircleConstants.CapabilityCircle}, scopeText, CancellationToken.None)
                Assert.False(joinDenied.Succeeded)
                Assert.Equal(ExchangeCircleLocalPipe.ErrorNotReady, joinDenied.ErrorToken)

                Dim repairDenied As ExchangeCircleLocalJoinResult = Await client.RequestLocalRepairAsync(
                    sibId, sibKey.Kem, {ExchangeCircleConstants.CapabilityE2e, ExchangeCircleConstants.CapabilityCircle}, scopeText, circleId, 1UI, CancellationToken.None)
                Assert.False(repairDenied.Succeeded)
                Assert.Equal(ExchangeCircleLocalPipe.ErrorNotReady, repairDenied.ErrorToken)

                Volatile.Write(behind, False)
                Using enrollOk As ExchangeCircleLocalEnrollResult = Await client.RequestEnrollInfoAsync(CancellationToken.None)
                    Assert.True(enrollOk.Succeeded)
                End Using
                Dim joinOk As ExchangeCircleLocalJoinResult = Await client.RequestLocalJoinAsync(
                    sibId, sibKey.Kem, {ExchangeCircleConstants.CapabilityE2e, ExchangeCircleConstants.CapabilityCircle}, scopeText, CancellationToken.None)
                Assert.True(joinOk.Succeeded)
            End Using
        End Using
    End Function

    <Fact>
    Public Async Function Remove_member_when_behind_revokes_without_rotating_or_bumping_epoch() As Task
        Dim scope As Byte() = ServerScopeBytes()
        Using keyA As ExchangeDeviceKey = ExchangeDeviceKey.Generate(),
              keyB As ExchangeDeviceKey = ExchangeDeviceKey.Generate(),
              keyC As ExchangeDeviceKey = ExchangeDeviceKey.Generate()
            Dim idA As String = ExchangeIds.NewId()
            Dim idB As String = ExchangeIds.NewId()
            Dim idC As String = ExchangeIds.NewId()
            Dim storeA As New ExchangeMemoryCircleStore()
            Dim trustA As New ExchangeMemorySealedTrustStore()
            Dim cidRaw(15) As Byte : RandomNumberGenerator.Fill(cidRaw)
            Dim secret1(31) As Byte : RandomNumberGenerator.Fill(secret1)
            Dim secret2(31) As Byte : RandomNumberGenerator.Fill(secret2)
            Dim circleId As String = ExchangeCircleCrypto.EncodeBase64Url(cidRaw)
            Dim state1 As ExchangeCircleState = MakeCircleState(circleId, secret1, 1UI)
            Dim state2 As ExchangeCircleState = MakeCircleState(circleId, secret2, 2UI)
            Assert.True(storeA.Save(state1))
            Assert.True(trustA.Keep(idA, idB, keyB.Kem))
            Assert.True(trustA.Keep(idA, idC, keyC.Kem))

            Dim recA As ExchangeCircleRecord = ExchangeCircleCrypto.BuildCircleRecord(state1, scope, idA, keyA.Kem)
            Dim recB As ExchangeCircleRecord = ExchangeCircleCrypto.BuildCircleRecord(state1, scope, idB, keyB.Kem)
            Dim recC As ExchangeCircleRecord = ExchangeCircleCrypto.BuildCircleRecord(state2, scope, idC, keyC.Kem)
            Dim devA As String = MakeDeviceJson(idA, "A", keyA.Kem, recA)
            Dim devB As String = MakeDeviceJson(idB, "B", keyB.Kem, recB)
            Dim devC As String = MakeDeviceJson(idC, "C", keyC.Kem, recC)

            Dim frames As New List(Of String)()
            Dim fake As New CircleLoopbackTransport(
                welcomeFeatures:={"directory", "sealed", "circle"},
                welcomeEndpoint:=TestEndpoint,
                onFrame:=Function(env)
                             SyncLock frames : frames.Add(env.Type) : End SyncLock
                             If env.Is(ExchangeEnvelopeTypes.Revoke) Then
                                 Return Nothing
                             ElseIf env.Is(ExchangeEnvelopeTypes.CircleBoxPut) OrElse env.Is(ExchangeEnvelopeTypes.CircleRecordPut) Then
                                 Return New ExchangeEnvelope(ExchangeEnvelopeTypes.CircleOk)
                             End If
                             Return Nothing
                         End Function)

            Dim opts As New ExchangeControlOptions With {
                .Server = New ExchangeServerAddress("exchange.example.test", 8443),
                .Credentials = New ExchangeDeviceCredentials(idA, New String("A"c, 43)),
                .Transport = fake,
                .OwnKem = keyA.Kem,
                .Login = TestLogin,
                .KeepaliveUnitMs = 200
            }
            Dim session As New ExchangeControlSession(opts, Nothing)
            Using state1
                Using state2
                    Using cts As New CancellationTokenSource(5000)
                        Dim runTask As Task = session.RunAsync(cts.Token)
                        Dim deadline As Long = Environment.TickCount64 + 2000
                        While (session.State <> ExchangeAgentState.Online OrElse Not session.Model.HasSnapshot) AndAlso Environment.TickCount64 < deadline
                            Await Task.Delay(15)
                        End While
                        Assert.True(session.Model.HasSnapshot)
                        Dim dir As New ExchangeEnvelope(ExchangeEnvelopeTypes.Directory)
                        dir.SetNumber("revision", 2).SetRecords("devices", New String() {devA, devB, devC})
                        session.Model.ApplyDirectory(dir)

                        Dim reSealCalled As Boolean = False
                        Dim res As ExchangeCircleRotationResult = Await ExchangeCircleRotation.RemoveMemberAsync(
                            session, storeA, trustA, idA, keyA, scope, idB, DateTimeOffset.UtcNow,
                            Function(s, tok)
                                reSealCalled = True
                                Return Task.CompletedTask
                            End Function,
                            cts.Token)
                        Assert.True(res.Succeeded)
                        Assert.Equal(ExchangeCircleRotationOutcome.RevokedWithoutRotation, res.Outcome)
                        Assert.Equal(1UI, res.NewEpoch)
                        Assert.False(reSealCalled)
                        Assert.Contains(ExchangeEnvelopeTypes.Revoke, frames)
                        Assert.DoesNotContain(ExchangeEnvelopeTypes.CircleBoxPut, frames)
                        Assert.DoesNotContain(ExchangeEnvelopeTypes.CircleRecordPut, frames)

                        Dim after As ExchangeCircleState = Nothing
                        Assert.True(storeA.TryLoad(after))
                        Using after
                            Assert.Equal(1UI, after.Epoch)
                        End Using
                        cts.Cancel()
                        Try : Await runTask : Catch ex As OperationCanceledException : End Try
                    End Using
                End Using
            End Using
        End Using
    End Function

    <Fact>
    Public Async Function Undo_local_join_when_behind_revokes_without_rotating_or_bumping_epoch() As Task
        Dim scope As Byte() = ServerScopeBytes()
        Using keyA As ExchangeDeviceKey = ExchangeDeviceKey.Generate(),
              keyB As ExchangeDeviceKey = ExchangeDeviceKey.Generate(),
              keyC As ExchangeDeviceKey = ExchangeDeviceKey.Generate()
            Dim idA As String = ExchangeIds.NewId()
            Dim idB As String = ExchangeIds.NewId()
            Dim idC As String = ExchangeIds.NewId()
            Dim storeA As New ExchangeMemoryCircleStore()
            Dim trustA As New ExchangeMemorySealedTrustStore()
            Dim cidRaw(15) As Byte : RandomNumberGenerator.Fill(cidRaw)
            Dim secret1(31) As Byte : RandomNumberGenerator.Fill(secret1)
            Dim secret2(31) As Byte : RandomNumberGenerator.Fill(secret2)
            Dim circleId As String = ExchangeCircleCrypto.EncodeBase64Url(cidRaw)
            Dim state1 As ExchangeCircleState = MakeCircleState(circleId, secret1, 1UI)
            Dim state2 As ExchangeCircleState = MakeCircleState(circleId, secret2, 2UI)
            Assert.True(storeA.Save(state1))
            Assert.True(trustA.Keep(idA, idB, keyB.Kem))
            Assert.True(trustA.Keep(idA, idC, keyC.Kem))

            Dim recA As ExchangeCircleRecord = ExchangeCircleCrypto.BuildCircleRecord(state1, scope, idA, keyA.Kem)
            Dim recB As ExchangeCircleRecord = ExchangeCircleCrypto.BuildCircleRecord(state1, scope, idB, keyB.Kem)
            Dim recC As ExchangeCircleRecord = ExchangeCircleCrypto.BuildCircleRecord(state2, scope, idC, keyC.Kem)
            Dim devA As String = MakeDeviceJson(idA, "A", keyA.Kem, recA)
            Dim devB As String = MakeDeviceJson(idB, "B", keyB.Kem, recB)
            Dim devC As String = MakeDeviceJson(idC, "C", keyC.Kem, recC)

            Dim frames As New List(Of String)()
            Dim fake As New CircleLoopbackTransport(
                welcomeFeatures:={"directory", "sealed", "circle"},
                welcomeEndpoint:=TestEndpoint,
                onFrame:=Function(env)
                             SyncLock frames : frames.Add(env.Type) : End SyncLock
                             If env.Is(ExchangeEnvelopeTypes.Revoke) Then
                                 Return Nothing
                             ElseIf env.Is(ExchangeEnvelopeTypes.CircleBoxPut) OrElse env.Is(ExchangeEnvelopeTypes.CircleRecordPut) Then
                                 Return New ExchangeEnvelope(ExchangeEnvelopeTypes.CircleOk)
                             End If
                             Return Nothing
                         End Function)

            Dim opts As New ExchangeControlOptions With {
                .Server = New ExchangeServerAddress("exchange.example.test", 8443),
                .Credentials = New ExchangeDeviceCredentials(idA, New String("A"c, 43)),
                .Transport = fake,
                .OwnKem = keyA.Kem,
                .Login = TestLogin,
                .KeepaliveUnitMs = 200
            }
            Dim session As New ExchangeControlSession(opts, Nothing)
            Using state1
                Using state2
                    Using cts As New CancellationTokenSource(5000)
                        Dim runTask As Task = session.RunAsync(cts.Token)
                        Dim deadline As Long = Environment.TickCount64 + 2000
                        While (session.State <> ExchangeAgentState.Online OrElse Not session.Model.HasSnapshot) AndAlso Environment.TickCount64 < deadline
                            Await Task.Delay(15)
                        End While
                        Assert.True(session.Model.HasSnapshot)
                        Dim dir As New ExchangeEnvelope(ExchangeEnvelopeTypes.Directory)
                        dir.SetNumber("revision", 2).SetRecords("devices", New String() {devA, devB, devC})
                        session.Model.ApplyDirectory(dir)

                        Dim res As ExchangeCircleLocalUndoResult = Await ExchangeCircleLocalHandoverClient.UndoLocalJoinAsync(
                            session, storeA, trustA, idA, keyA, scope, DateTimeOffset.UtcNow, cts.Token)
                        Assert.True(res.Succeeded)
                        Assert.False(res.Rotated)
                        Assert.Equal(1UI, res.NewEpoch)
                        Assert.Contains(ExchangeEnvelopeTypes.Revoke, frames)
                        Assert.DoesNotContain(ExchangeEnvelopeTypes.CircleBoxPut, frames)
                        Assert.DoesNotContain(ExchangeEnvelopeTypes.CircleRecordPut, frames)
                        Assert.False(storeA.Exists())

                        cts.Cancel()
                        Try : Await runTask : Catch ex As OperationCanceledException : End Try
                    End Using
                End Using
            End Using
        End Using
    End Function

    <Fact>
    Public Async Function ExchangeKitClient_behind_health_and_item_JX_guards() As Task
        Dim savedHost As IExchangeHost = ExchangeHost.Current
        Dim token As String = Guid.NewGuid().ToString("N")
        Dim regPath As String = "Software\SZA\FastMediaSorter_CircleBehindTest_" & token
        Dim secretsDir As String = Path.Combine(Path.GetTempPath(), "fmswin-1545-" & token)
        Directory.CreateDirectory(secretsDir)

        Try
            Dim scope As Byte() = ServerScopeBytes()
            Dim idA As String = ExchangeIds.NewId()
            Dim idB As String = ExchangeIds.NewId()
            Dim idC As String = ExchangeIds.NewId()
            Dim entryId As String = ExchangeEntryStore.NewEntryId()
            Dim cidRaw(15) As Byte : RandomNumberGenerator.Fill(cidRaw)
            Dim secret1(31) As Byte : RandomNumberGenerator.Fill(secret1)
            Dim secret2(31) As Byte : RandomNumberGenerator.Fill(secret2)
            Dim circleId As String = ExchangeCircleCrypto.EncodeBase64Url(cidRaw)

            Using keyA As ExchangeDeviceKey = ExchangeDeviceKey.Generate(),
                  keyB As ExchangeDeviceKey = ExchangeDeviceKey.Generate(),
                  keyC As ExchangeDeviceKey = ExchangeDeviceKey.Generate(),
                  state1 As ExchangeCircleState = MakeCircleState(circleId, secret1, 1UI),
                  state2 As ExchangeCircleState = MakeCircleState(circleId, secret2, 2UI)

                Dim entryStore As New ExchangeEntryStore(New ExchangeRegistrySettings(regPath), Path.Combine(secretsDir, "entries"))
                Dim entry As New ExchangeEntry(entryId, TestEndpoint, TestLogin, TestFingerprint, ExchangeCertificateKind.Pinned, idA, "A", "A", False, accountKind:="personal")
                Assert.True(entryStore.Upsert(entry))
                Assert.True(entryStore.TokenStoreFor(entryId).Save(idA, ExchangeWireTestKit.TokenOf("T"c)))
                Assert.True(entryStore.DeviceKeysFor(entryId).Save(idA, keyA))
                Assert.True(entryStore.CircleStoreFor(entryId).Save(state1))
                Assert.True(entryStore.TrustStoreFor(entryId).Keep(idA, idB, keyB.Kem))
                Dim declaredSettings As New ExchangeRegistrySettings(regPath)
                declaredSettings.SetValue("Exchange_CommandDeclaredKit", idA)

                Dim recA As ExchangeCircleRecord = ExchangeCircleCrypto.BuildCircleRecord(state1, scope, idA, keyA.Kem)
                Dim recB As ExchangeCircleRecord = ExchangeCircleCrypto.BuildCircleRecord(state1, scope, idB, keyB.Kem)
                Dim recC1 As ExchangeCircleRecord = ExchangeCircleCrypto.BuildCircleRecord(state1, scope, idC, keyC.Kem)
                Dim recC2 As ExchangeCircleRecord = ExchangeCircleCrypto.BuildCircleRecord(state2, scope, idC, keyC.Kem)
                Dim devA As String = MakeDeviceJson(idA, "A", keyA.Kem, recA)
                Dim devB As String = MakeDeviceJson(idB, "B", keyB.Kem, recB)
                Dim devC1 As String = MakeDeviceJson(idC, "C", keyC.Kem, recC1)
                Dim devC2 As String = MakeDeviceJson(idC, "C", keyC.Kem, recC2)

                Dim dirDevices As String() = {devA, devB, devC1}
                Dim dirRev As Integer = 1
                Dim seenFrames As New List(Of String)()
                Dim transport As New MutableCircleLoopbackTransport(
                    TestEndpoint, TestFingerprint,
                    Function() (dirRev, dirDevices),
                    Function(env)
                        SyncLock seenFrames : seenFrames.Add(env.Type) : End SyncLock
                        If env.Is(ExchangeEnvelopeTypes.PairingRequest) Then
                            Return New ExchangeEnvelope(ExchangeEnvelopeTypes.PairingCode).
                                SetText("code", "ABCD2345").
                                SetText("expiresAt", DateTimeOffset.UtcNow.AddMinutes(5).ToString("o"))
                        ElseIf env.Is(ExchangeEnvelopeTypes.CircleBoxPut) OrElse env.Is(ExchangeEnvelopeTypes.CircleRecordPut) Then
                            Return New ExchangeEnvelope(ExchangeEnvelopeTypes.CircleOk)
                        End If
                        Return Nothing
                    End Function)

                Dim client As New ExchangeKitClient(New ExchangeKitHost With {
                    .Product = "kit-behind-test",
                    .Roles = New String() {ExchangeWire.RoleResourceConsumer},
                    .RegistryKeyPath = regPath,
                    .SecretsDirectory = secretsDir
                })
                client.SetTransportForTest(transport)

                ' Initially healthy at epoch 1: keep one control session open across the scenario so RemoveCircleMemberAsync
                ' does not reconnect and trigger welcome SyncCircleOnWelcomeAsync after seenFrames.Clear().
                Dim pipeName As String = "fms-circle-kit-jx-" & Guid.NewGuid().ToString("N")
                Using hold As ExchangeKitConnectionHold = Await client.HoldConnectionAsync(entryId)
                    Dim invite As ExchangeKitCircleLinkInvite = Await client.CreateCircleLinkAsync(entryId, 5000)
                    Dim handover As ExchangeKitLocalHandoverServer = Await client.StartLocalHandoverServerAsync(entryId, 5000, pipeName)
                    Using invite
                        Using handover
                            ' Push epoch 2 directory update -> entry becomes behind even though B still verifies at epoch 1.
                            dirDevices = {devA, devB, devC2}
                            dirRev = 2
                            Dim pushDir As New ExchangeEnvelope(ExchangeEnvelopeTypes.Directory)
                            pushDir.SetNumber("revision", 2).SetRecords("devices", dirDevices)
                            transport.PushToClient(pushDir)

                            Dim waitEnd As Long = Environment.TickCount64 + 3000L
                            Dim inviteDone As ExchangeKitCircleJoinResult = Nothing
                            While Environment.TickCount64 < waitEnd
                                Dim healthNow As ExchangeKitCircleHealth = Await client.GetCircleHealthAsync(entryId, 5000)
                                If healthNow.IsBehind Then
                                    Assert.True(healthNow.ShowRelinkNote)
                                    Assert.False(healthNow.MayGiveSecret)
                                    Assert.Equal(1, healthNow.VerifiedPeersAtLocalEpoch)
                                    Assert.Equal(2UI, healthNow.HighestPeerEpoch)
                                    Exit While
                                End If
                                Await Task.Delay(25)
                            End While

                            ' Unused invite is dropped with Refused / "behind".
                            inviteDone = Await invite.WaitForJoinAsync(3000)
                            Assert.False(inviteDone.Succeeded)
                            Assert.Equal(ExchangeKitCircleOutcome.Refused, inviteDone.Outcome)
                            Assert.Equal("behind", inviteDone.RefusalReason)

                            ' Handover server stopped or refuses with not-ready.
                            Dim pipeClient As New ExchangeCircleLocalHandoverClient(pipeName, connectTimeoutMs:=400)
                            Dim joinAttempt As ExchangeCircleLocalJoinResult = Nothing
                            Dim pipeWaitEnd As Long = Environment.TickCount64 + 2000L
                            Do
                                joinAttempt = Await pipeClient.RequestLocalJoinAsync(
                                    ExchangeIds.NewId(), keyC.Kem, {ExchangeCircleConstants.CapabilityE2e, ExchangeCircleConstants.CapabilityCircle},
                                    Encoding.UTF8.GetString(scope), CancellationToken.None)
                                Assert.False(joinAttempt.Succeeded)
                                If joinAttempt.Outcome = ExchangeCircleLocalHandoverOutcome.NotRunning OrElse
                                   String.Equals(joinAttempt.ErrorToken, ExchangeCircleLocalPipe.ErrorNotReady, StringComparison.Ordinal) Then
                                    Exit Do
                                End If
                                If joinAttempt.Outcome <> ExchangeCircleLocalHandoverOutcome.Malformed OrElse Environment.TickCount64 >= pipeWaitEnd Then
                                    Exit Do
                                End If
                                Await Task.Delay(25)
                            Loop
                            Assert.True(joinAttempt.Outcome = ExchangeCircleLocalHandoverOutcome.NotRunning OrElse
                                        String.Equals(joinAttempt.ErrorToken, ExchangeCircleLocalPipe.ErrorNotReady, StringComparison.Ordinal),
                                        "expected pipe stopped or not-ready, got " & joinAttempt.Outcome.ToString() & " / " & joinAttempt.ErrorToken)

                            ' New link / SAS approver / handover server creation are refused while behind.
                            Await Assert.ThrowsAsync(Of InvalidOperationException)(Function() client.CreateCircleLinkAsync(entryId, 5000))
                            Await Assert.ThrowsAsync(Of InvalidOperationException)(Function() client.StartCircleSasApproverAsync(entryId, Function(p, ct) Task.FromResult(True), 5000))
                            Await Assert.ThrowsAsync(Of InvalidOperationException)(Function() client.StartLocalHandoverServerAsync(entryId, 5000, pipeName))

                            ' RemoveCircleMemberAsync revokes without rotating or sending circle-box-put.
                            SyncLock seenFrames : seenFrames.Clear() : End SyncLock
                            Dim remRes As ExchangeKitCircleRotationResult = Await client.RemoveCircleMemberAsync(entryId, idB, 5000)
                            Assert.True(remRes.Succeeded)
                            Assert.Equal(1UI, remRes.NewEpoch)
                            SyncLock seenFrames
                                Assert.Contains(ExchangeEnvelopeTypes.Revoke, seenFrames)
                                Assert.DoesNotContain(ExchangeEnvelopeTypes.CircleBoxPut, seenFrames)
                                Assert.DoesNotContain(ExchangeEnvelopeTypes.CircleRecordPut, seenFrames)
                            End SyncLock
                        End Using
                    End Using
                End Using
            End Using
        Finally
            ExchangeHost.Current = savedHost
            Try
                Registry.CurrentUser.DeleteSubKeyTree(regPath, throwOnMissingSubKey:=False)
            Catch
            End Try
            Try
                If Directory.Exists(secretsDir) Then Directory.Delete(secretsDir, True)
            Catch
            End Try
        End Try
    End Function

    <Fact>
    Public Async Function Local_handover_picks_highest_epoch_confirmed_by_directory_in_both_orders_and_refuses_dropped_out_only() As Task
        Dim scope As Byte() = ServerScopeBytes()
        Dim cidRaw(15) As Byte : RandomNumberGenerator.Fill(cidRaw)
        Dim secret1(31) As Byte : RandomNumberGenerator.Fill(secret1)
        Dim secret3(31) As Byte : RandomNumberGenerator.Fill(secret3)
        Dim circleId As String = ExchangeCircleCrypto.EncodeBase64Url(cidRaw)
        Dim oldId As String = ExchangeIds.NewId()
        Dim currentId As String = ExchangeIds.NewId()
        Dim joinerId As String = ExchangeIds.NewId()

        Using oldKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate(),
              currentKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate(),
              joinerKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate(),
              state1 As ExchangeCircleState = MakeCircleState(circleId, secret1, 1UI),
              state3 As ExchangeCircleState = MakeCircleState(circleId, secret3, 3UI)
            Dim oldStore As New ExchangeMemoryCircleStore()
            Dim currentStore As New ExchangeMemoryCircleStore()
            Assert.True(oldStore.Save(state1))
            Assert.True(currentStore.Save(state3))

            Dim recOld As ExchangeCircleRecord = ExchangeCircleCrypto.BuildCircleRecord(state1, scope, oldId, oldKey.Kem)
            Dim recCur As ExchangeCircleRecord = ExchangeCircleCrypto.BuildCircleRecord(state3, scope, currentId, currentKey.Kem)
            Dim devOld As ExchangeDeviceRecord = MakeDeviceRecord(oldId, "old", oldKey.Kem, {ExchangeCircleConstants.CapabilityE2e, ExchangeCircleConstants.CapabilityCircle}, recOld)
            Dim devCur As ExchangeDeviceRecord = MakeDeviceRecord(currentId, "current", currentKey.Kem, {ExchangeCircleConstants.CapabilityE2e, ExchangeCircleConstants.CapabilityCircle}, recCur)
            Dim snap As New ExchangeDirectorySnapshot(1, {devOld, devCur}, Array.Empty(Of ExchangeResourceRecord)(), Array.Empty(Of ExchangeBroadcastRecord)())

            Dim pipeOld As String = "fms-circle-jy-old-" & Guid.NewGuid().ToString("N")
            Dim pipeCur As String = "fms-circle-jy-cur-" & Guid.NewGuid().ToString("N")
            Using srvOld As New ExchangeCircleLocalHandoverServer(
                oldId, Function() ExchangeDeviceKey.FromPrivateScalar(oldKey.ExportPrivateScalar()),
                oldStore, New ExchangeMemorySealedTrustStore(), Function() scope, pipeOld),
                  srvCur As New ExchangeCircleLocalHandoverServer(
                currentId, Function() ExchangeDeviceKey.FromPrivateScalar(currentKey.ExportPrivateScalar()),
                currentStore, New ExchangeMemorySealedTrustStore(), Function() scope, pipeCur)
                srvOld.Start()
                srvCur.Start()

                Dim caps As String() = {ExchangeCircleConstants.CapabilityE2e, ExchangeCircleConstants.CapabilityCircle}
                For Each order As String() In New String()() {New String() {pipeOld, pipeCur}, New String() {pipeCur, pipeOld}}
                    Dim trust As New ExchangeMemorySealedTrustStore()
                    Dim store As New ExchangeMemoryCircleStore()
                    Dim res As ExchangeCircleLocalJoinResult = Await ExchangeCircleLocalHandoverClient.RequestBestLocalJoinFromPipesAsync(
                        order, joinerId, joinerKey.Kem, caps, scope, joinerKey, trust, snap, CancellationToken.None)
                    Assert.True(res.Succeeded)
                    Assert.Equal(currentId, res.Reply.InviterDeviceId)
                    Using committed As ExchangeCircleJoinCompleteResult = ExchangeCircleLocalHandoverClient.VerifyAndCommitLocalJoin(
                        res.Reply, scope, joinerId, joinerKey, trust, store, snap)
                        Assert.True(committed.Succeeded)
                        Assert.Equal(3UI, committed.State.Epoch)
                        Assert.Equal(currentKey.Kem, trust.TryGet(joinerId, currentId))
                        Assert.Equal("", trust.TryGet(joinerId, oldId))
                    End Using
                Next

                ' Dropped-out sibling alone is refused before anything is stored or pinned.
                Dim onlyOldRes As ExchangeCircleLocalJoinResult = Await ExchangeCircleLocalHandoverClient.RequestBestLocalJoinFromPipesAsync(
                    {pipeOld}, joinerId, joinerKey.Kem, caps, scope, joinerKey, New ExchangeMemorySealedTrustStore(), snap, CancellationToken.None)
                Assert.False(onlyOldRes.Succeeded)
                Assert.Equal(ExchangeCircleLocalHandoverOutcome.Refused, onlyOldRes.Outcome)
                Assert.Equal(ExchangeCircleLocalPipe.ErrorNotAhead, onlyOldRes.ErrorToken)

                Dim directOldCli As New ExchangeCircleLocalHandoverClient(pipeOld)
                Dim rawOld As ExchangeCircleLocalJoinResult = Await directOldCli.RequestLocalJoinAsync(
                    joinerId, joinerKey.Kem, caps, Encoding.UTF8.GetString(scope), CancellationToken.None)
                Assert.True(rawOld.Succeeded)
                Dim untouchedStore As New ExchangeMemoryCircleStore()
                Dim untouchedTrust As New ExchangeMemorySealedTrustStore()
                Using refused As ExchangeCircleJoinCompleteResult = ExchangeCircleLocalHandoverClient.VerifyAndCommitLocalJoin(
                    rawOld.Reply, scope, joinerId, joinerKey, untouchedTrust, untouchedStore, snap)
                    Assert.False(refused.Succeeded)
                    Assert.Equal(ExchangeCircleJoinCompleteOutcome.BehindDirectory, refused.Outcome)
                    Assert.False(untouchedStore.Exists())
                    Assert.Equal("", untouchedTrust.TryGet(joinerId, oldId))
                End Using
            End Using
        End Using
    End Function

    <Fact>
    Public Async Function Local_repair_multi_pipe_picks_current_epoch_over_intermediate_behind_sibling_in_both_orders() As Task
        Dim scope As Byte() = ServerScopeBytes()
        Dim cidRaw(15) As Byte : RandomNumberGenerator.Fill(cidRaw)
        Dim secret1(31) As Byte : RandomNumberGenerator.Fill(secret1)
        Dim secret2(31) As Byte : RandomNumberGenerator.Fill(secret2)
        Dim secret3(31) As Byte : RandomNumberGenerator.Fill(secret3)
        Dim circleId As String = ExchangeCircleCrypto.EncodeBase64Url(cidRaw)
        Dim selfId As String = ExchangeIds.NewId()
        Dim midId As String = ExchangeIds.NewId()
        Dim curId As String = ExchangeIds.NewId()

        Using selfKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate(),
              midKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate(),
              curKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate(),
              state1 As ExchangeCircleState = MakeCircleState(circleId, secret1, 1UI),
              state2 As ExchangeCircleState = MakeCircleState(circleId, secret2, 2UI),
              state3 As ExchangeCircleState = MakeCircleState(circleId, secret3, 3UI)
            Dim midStore As New ExchangeMemoryCircleStore()
            Dim curStore As New ExchangeMemoryCircleStore()
            Assert.True(midStore.Save(state2))
            Assert.True(curStore.Save(state3))

            Dim recMid As ExchangeCircleRecord = ExchangeCircleCrypto.BuildCircleRecord(state2, scope, midId, midKey.Kem)
            Dim recCur As ExchangeCircleRecord = ExchangeCircleCrypto.BuildCircleRecord(state3, scope, curId, curKey.Kem)
            Dim devMid As ExchangeDeviceRecord = MakeDeviceRecord(midId, "mid", midKey.Kem, {ExchangeCircleConstants.CapabilityE2e, ExchangeCircleConstants.CapabilityCircle}, recMid)
            Dim devCur As ExchangeDeviceRecord = MakeDeviceRecord(curId, "cur", curKey.Kem, {ExchangeCircleConstants.CapabilityE2e, ExchangeCircleConstants.CapabilityCircle}, recCur)
            Dim snap As New ExchangeDirectorySnapshot(1, {devMid, devCur}, Array.Empty(Of ExchangeResourceRecord)(), Array.Empty(Of ExchangeBroadcastRecord)())

            Dim pipeMid As String = "fms-circle-jy-mid-" & Guid.NewGuid().ToString("N")
            Dim pipeCur As String = "fms-circle-jy-rcur-" & Guid.NewGuid().ToString("N")
            Using srvMid As New ExchangeCircleLocalHandoverServer(
                midId, Function() ExchangeDeviceKey.FromPrivateScalar(midKey.ExportPrivateScalar()),
                midStore, New ExchangeMemorySealedTrustStore(), Function() scope, pipeMid),
                  srvCur As New ExchangeCircleLocalHandoverServer(
                curId, Function() ExchangeDeviceKey.FromPrivateScalar(curKey.ExportPrivateScalar()),
                curStore, New ExchangeMemorySealedTrustStore(), Function() scope, pipeCur)
                srvMid.Start()
                srvCur.Start()

                Dim caps As String() = {ExchangeCircleConstants.CapabilityE2e, ExchangeCircleConstants.CapabilityCircle}
                For Each order As String() In New String()() {New String() {pipeMid, pipeCur}, New String() {pipeCur, pipeMid}}
                    Dim trust As New ExchangeMemorySealedTrustStore()
                    Dim localStore As New ExchangeMemoryCircleStore()
                    Assert.True(localStore.Save(MakeCircleState(circleId, secret1, 1UI)))
                    Dim res As ExchangeCircleLocalJoinResult = Await ExchangeCircleLocalHandoverClient.RequestBestLocalJoinFromPipesAsync(
                        order, selfId, selfKey.Kem, caps, scope, selfKey, trust, snap, CancellationToken.None,
                        expectedCircleId:=circleId, minExclusiveEpoch:=1UI, isRepair:=True)
                    Assert.True(res.Succeeded)
                    Assert.Equal(curId, res.Reply.InviterDeviceId)
                    Using committed As ExchangeCircleLocalRepairCommitResult = ExchangeCircleLocalHandoverClient.VerifyAndCommitLocalRepair(
                        res.Reply, scope, selfId, selfKey, trust, localStore, snap)
                        Assert.True(committed.Succeeded)
                        Assert.Equal(3UI, committed.State.Epoch)
                    End Using
                Next

                ' Intermediate sibling alone is refused and local epoch 1 stays unchanged.
                Dim onlyMid As ExchangeCircleLocalJoinResult = Await ExchangeCircleLocalHandoverClient.RequestBestLocalJoinFromPipesAsync(
                    {pipeMid}, selfId, selfKey.Kem, caps, scope, selfKey, New ExchangeMemorySealedTrustStore(), snap, CancellationToken.None,
                    expectedCircleId:=circleId, minExclusiveEpoch:=1UI, isRepair:=True)
                Assert.False(onlyMid.Succeeded)
                Assert.Equal(ExchangeCircleLocalHandoverOutcome.Refused, onlyMid.Outcome)
                Assert.Equal(ExchangeCircleLocalPipe.ErrorNotAhead, onlyMid.ErrorToken)

                Dim rawMidCli As New ExchangeCircleLocalHandoverClient(pipeMid)
                Dim rawMid As ExchangeCircleLocalJoinResult = Await rawMidCli.RequestLocalRepairAsync(
                    selfId, selfKey.Kem, caps, Encoding.UTF8.GetString(scope), circleId, 1UI, CancellationToken.None)
                Assert.True(rawMid.Succeeded)
                Dim stayStore As New ExchangeMemoryCircleStore()
                Assert.True(stayStore.Save(MakeCircleState(circleId, secret1, 1UI)))
                Using refused As ExchangeCircleLocalRepairCommitResult = ExchangeCircleLocalHandoverClient.VerifyAndCommitLocalRepair(
                    rawMid.Reply, scope, selfId, selfKey, New ExchangeMemorySealedTrustStore(), stayStore, snap)
                    Assert.False(refused.Succeeded)
                    Assert.Equal(ExchangeCircleLocalRepairCommitOutcome.NotAhead, refused.Outcome)
                End Using
                Dim afterState As ExchangeCircleState = Nothing
                Assert.True(stayStore.TryLoad(afterState))
                Using afterState
                    Assert.Equal(1UI, afterState.Epoch)
                End Using
            End Using
        End Using
    End Function

    <Fact>
    Public Async Function ExchangeKitClient_JoinCircleLocalAsync_picks_current_sibling_in_both_orders_and_refuses_dropped_out_only() As Task
        Dim savedHost As IExchangeHost = ExchangeHost.Current
        Dim token As String = Guid.NewGuid().ToString("N")
        Dim regPath As String = "Software\SZA\FastMediaSorter_CircleJyTest_" & token
        Dim secretsDir As String = Path.Combine(Path.GetTempPath(), "fmswin-1533-" & token)
        Directory.CreateDirectory(secretsDir)

        Try
            Dim scope As Byte() = ServerScopeBytes()
            Dim joinerId As String = ExchangeIds.NewId()
            Dim oldId As String = ExchangeIds.NewId()
            Dim curId As String = ExchangeIds.NewId()
            Dim entryId As String = ExchangeEntryStore.NewEntryId()
            Dim cidRaw(15) As Byte : RandomNumberGenerator.Fill(cidRaw)
            Dim secret1(31) As Byte : RandomNumberGenerator.Fill(secret1)
            Dim secret3(31) As Byte : RandomNumberGenerator.Fill(secret3)
            Dim circleId As String = ExchangeCircleCrypto.EncodeBase64Url(cidRaw)

            Using joinerKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate(),
                  oldKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate(),
                  curKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate(),
                  state1 As ExchangeCircleState = MakeCircleState(circleId, secret1, 1UI),
                  state3 As ExchangeCircleState = MakeCircleState(circleId, secret3, 3UI)
                Dim entryStore As New ExchangeEntryStore(New ExchangeRegistrySettings(regPath), Path.Combine(secretsDir, "entries"))
                Dim entry As New ExchangeEntry(entryId, TestEndpoint, TestLogin, TestFingerprint, ExchangeCertificateKind.Pinned, joinerId, "Joiner", "Joiner", False, accountKind:="personal")
                Assert.True(entryStore.Upsert(entry))
                Assert.True(entryStore.TokenStoreFor(entryId).Save(joinerId, ExchangeWireTestKit.TokenOf("T"c)))
                Assert.True(entryStore.DeviceKeysFor(entryId).Save(joinerId, joinerKey))

                Dim oldStore As New ExchangeMemoryCircleStore()
                Dim curStore As New ExchangeMemoryCircleStore()
                Assert.True(oldStore.Save(state1))
                Assert.True(curStore.Save(state3))

                Dim recOld As ExchangeCircleRecord = ExchangeCircleCrypto.BuildCircleRecord(state1, scope, oldId, oldKey.Kem)
                Dim recCur As ExchangeCircleRecord = ExchangeCircleCrypto.BuildCircleRecord(state3, scope, curId, curKey.Kem)
                Dim devOld As String = MakeDeviceJson(oldId, "Old", oldKey.Kem, recOld)
                Dim devCur As String = MakeDeviceJson(curId, "Current", curKey.Kem, recCur)
                Dim devJoiner As String = "{""deviceId"":""" & joinerId & """,""deviceName"":""Joiner"",""product"":""fms-windows"",""presence"":""online"",""capabilities"":[""e2e-v1"",""circle-v1""],""e2eKey"":{""v"":1,""kem"":""" & joinerKey.Kem & """}}"
                Dim dirDevices As String() = {devOld, devCur, devJoiner}

                Dim seenFrames As New List(Of String)()
                Dim transport As New MutableCircleLoopbackTransport(
                    TestEndpoint, TestFingerprint,
                    Function() (1, dirDevices),
                    Function(env)
                        SyncLock seenFrames : seenFrames.Add(env.Type) : End SyncLock
                        If env.Is(ExchangeEnvelopeTypes.CircleRecordPut) Then
                            Return New ExchangeEnvelope(ExchangeEnvelopeTypes.CircleOk)
                        End If
                        Return Nothing
                    End Function)

                Dim client As New ExchangeKitClient(New ExchangeKitHost With {
                    .Product = "kit-jy-test",
                    .Roles = New String() {ExchangeWire.RoleResourceConsumer},
                    .RegistryKeyPath = regPath,
                    .SecretsDirectory = secretsDir
                })
                client.SetTransportForTest(transport)

                Dim pipeOld As String = "fms-circle-kit-jy-old-" & Guid.NewGuid().ToString("N")
                Dim pipeCur As String = "fms-circle-kit-jy-cur-" & Guid.NewGuid().ToString("N")
                Using srvOld As New ExchangeCircleLocalHandoverServer(
                    oldId, Function() ExchangeDeviceKey.FromPrivateScalar(oldKey.ExportPrivateScalar()),
                    oldStore, New ExchangeMemorySealedTrustStore(), Function() scope, pipeOld),
                      srvCur As New ExchangeCircleLocalHandoverServer(
                    curId, Function() ExchangeDeviceKey.FromPrivateScalar(curKey.ExportPrivateScalar()),
                    curStore, New ExchangeMemorySealedTrustStore(), Function() scope, pipeCur)
                    srvOld.Start()
                    srvCur.Start()

                    For Each order As String() In New String()() {New String() {pipeOld, pipeCur}, New String() {pipeCur, pipeOld}}
                        entryStore.CircleStoreFor(entryId).TryDelete()
                        entryStore.TrustStoreFor(entryId).ForgetScope(joinerId)
                        client.LocalHandoverPipeNames = order
                        Dim joined As ExchangeKitCircleJoinResult = Await client.JoinCircleLocalAsync("Joiner", 5000, existingEntryId:=entryId)
                        Assert.True(joined.Succeeded)
                        Assert.Equal(3UI, joined.Epoch)
                        Assert.Equal(circleId, joined.CircleId)
                        Assert.Equal(3UI, client.GetCircleStatus(entryId).Epoch)
                    Next

                    ' Only dropped-out sibling answering -> refused, not active, zero circle-record-put.
                    entryStore.CircleStoreFor(entryId).TryDelete()
                    entryStore.TrustStoreFor(entryId).ForgetScope(joinerId)
                    SyncLock seenFrames : seenFrames.Clear() : End SyncLock
                    client.LocalHandoverPipeNames = New String() {pipeOld}
                    Dim refused As ExchangeKitCircleJoinResult = Await client.JoinCircleLocalAsync("Joiner", 5000, existingEntryId:=entryId)
                    Assert.False(refused.Succeeded)
                    Assert.Equal(ExchangeKitCircleOutcome.Refused, refused.Outcome)
                    Assert.Equal(ExchangeCircleLocalPipe.ErrorNotAhead, refused.RefusalReason)
                    Assert.False(client.GetCircleStatus(entryId).IsActive)
                    SyncLock seenFrames
                        Assert.DoesNotContain(ExchangeEnvelopeTypes.CircleRecordPut, seenFrames)
                    End SyncLock
                End Using
            End Using
        Finally
            ExchangeHost.Current = savedHost
            Try
                Registry.CurrentUser.DeleteSubKeyTree(regPath, throwOnMissingSubKey:=False)
            Catch
            End Try
            Try
                If Directory.Exists(secretsDir) Then Directory.Delete(secretsDir, True)
            Catch
            End Try
        End Try
    End Function

    <Fact>
    Public Async Function Local_handover_refuses_ordinary_join_for_removed_device() As Task
        Dim scope As Byte() = ServerScopeBytes()
        Dim scopeText As String = Encoding.UTF8.GetString(scope)
        Dim pipeName As String = "fms-circle-rem-join-" & Guid.NewGuid().ToString("N")
        Dim invId As String = ExchangeIds.NewId()
        Dim removedId As String = ExchangeIds.NewId()
        Dim allowedId As String = ExchangeIds.NewId()
        Dim circleIdRaw(15) As Byte : RandomNumberGenerator.Fill(circleIdRaw)
        Dim circleSecret(31) As Byte : RandomNumberGenerator.Fill(circleSecret)
        Dim circleId As String = ExchangeCircleCrypto.EncodeBase64Url(circleIdRaw)

        Dim invStore As New ExchangeMemoryCircleStore()
        Dim invTrust As New ExchangeMemorySealedTrustStore()
        Assert.True(invStore.Save(MakeCircleState(circleId, circleSecret, 2UI, {removedId})))

        Using invKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate(),
              removedKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate(),
              allowedKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate(),
              server As New ExchangeCircleLocalHandoverServer(
                  invId, Function() ExchangeDeviceKey.FromPrivateScalar(invKey.ExportPrivateScalar()),
                  invStore, invTrust, Function() scope, pipeName)
            server.Start()
            Dim client As New ExchangeCircleLocalHandoverClient(pipeName)

            Dim refused As ExchangeCircleLocalJoinResult = Await client.RequestLocalJoinAsync(
                removedId, removedKey.Kem, {ExchangeCircleConstants.CapabilityE2e, ExchangeCircleConstants.CapabilityCircle}, scopeText, CancellationToken.None)
            Assert.False(refused.Succeeded)
            Assert.Equal(ExchangeCircleLocalHandoverOutcome.Refused, refused.Outcome)
            Assert.Equal(ExchangeCircleLocalPipe.ErrorRemoved, refused.ErrorToken)
            Assert.Equal("", invTrust.TryGet(invId, removedId))

            Dim ok As ExchangeCircleLocalJoinResult = Await client.RequestLocalJoinAsync(
                allowedId, allowedKey.Kem, {ExchangeCircleConstants.CapabilityE2e, ExchangeCircleConstants.CapabilityCircle}, scopeText, CancellationToken.None)
            Assert.True(ok.Succeeded)
        End Using
    End Function

    <Fact>
    Public Async Function VerifyAndCommitLocalJoin_refuses_wrong_scope_before_storing_or_pinning() As Task
        Dim scopeA As Byte() = ServerScopeBytes()
        Dim scopeAText As String = Encoding.UTF8.GetString(scopeA)
        Dim scopeB As Byte() = Nothing
        Assert.True(ExchangeCircleCrypto.TryBuildServerScope("other.example.test:8443", "", "bob", scopeB))
        Dim pipeName As String = "fms-circle-scope-" & Guid.NewGuid().ToString("N")
        Dim invId As String = ExchangeIds.NewId()
        Dim sibId As String = ExchangeIds.NewId()
        Dim circleIdRaw(15) As Byte : RandomNumberGenerator.Fill(circleIdRaw)
        Dim circleSecret(31) As Byte : RandomNumberGenerator.Fill(circleSecret)
        Dim invStore As New ExchangeMemoryCircleStore()
        Assert.True(invStore.Save(MakeCircleState(ExchangeCircleCrypto.EncodeBase64Url(circleIdRaw), circleSecret, 1UI)))

        Using invKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate(),
              sibKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate(),
              server As New ExchangeCircleLocalHandoverServer(
                  invId, Function() ExchangeDeviceKey.FromPrivateScalar(invKey.ExportPrivateScalar()),
                  invStore, New ExchangeMemorySealedTrustStore(), Function() scopeA, pipeName)
            server.Start()
            Dim client As New ExchangeCircleLocalHandoverClient(pipeName)
            Dim joinRes As ExchangeCircleLocalJoinResult = Await client.RequestLocalJoinAsync(
                sibId, sibKey.Kem, {ExchangeCircleConstants.CapabilityE2e, ExchangeCircleConstants.CapabilityCircle}, scopeAText, CancellationToken.None)
            Assert.True(joinRes.Succeeded)

            Dim wrongStore As New ExchangeMemoryCircleStore()
            Dim wrongTrust As New ExchangeMemorySealedTrustStore()
            Using refused As ExchangeCircleJoinCompleteResult = ExchangeCircleLocalHandoverClient.VerifyAndCommitLocalJoin(
                joinRes.Reply, scopeB, sibId, sibKey, wrongTrust, wrongStore)
                Assert.False(refused.Succeeded)
                Assert.Equal(ExchangeCircleJoinCompleteOutcome.BadBox, refused.Outcome)
                Assert.False(wrongStore.Exists())
                Assert.Equal("", wrongTrust.TryGet(sibId, invId))
            End Using

            Dim okStore As New ExchangeMemoryCircleStore()
            Dim okTrust As New ExchangeMemorySealedTrustStore()
            Using accepted As ExchangeCircleJoinCompleteResult = ExchangeCircleLocalHandoverClient.VerifyAndCommitLocalJoin(
                joinRes.Reply, scopeA, sibId, sibKey, okTrust, okStore)
                Assert.True(accepted.Succeeded)
                Assert.True(okStore.Exists())
                Assert.Equal(invKey.Kem, okTrust.TryGet(sibId, invId))
            End Using
        End Using
    End Function

    <Fact>
    Public Async Function RequestEnrollInfoAsync_rejects_malformed_endpoint_fingerprint_login_and_pairing_code() As Task
        Dim scope As Byte() = ServerScopeBytes()
        Dim invId As String = ExchangeIds.NewId()
        Dim circleIdRaw(15) As Byte : RandomNumberGenerator.Fill(circleIdRaw)
        Dim circleSecret(31) As Byte : RandomNumberGenerator.Fill(circleSecret)
        Dim invStore As New ExchangeMemoryCircleStore()
        Assert.True(invStore.Save(MakeCircleState(ExchangeCircleCrypto.EncodeBase64Url(circleIdRaw), circleSecret, 1UI)))

        Dim badCases As (Endpoint As String, Fingerprint As String, Login As String, PairingCode As String)() = {
            ("not-an-endpoint", TestFingerprint, TestLogin, "ABCD2345"),
            ("host:0", TestFingerprint, TestLogin, "ABCD2345"),
            ("https://host:443", TestFingerprint, TestLogin, "ABCD2345"),
            (TestEndpoint, "not-a-pin", TestLogin, "ABCD2345"),
            (TestEndpoint, "SHA256:short", TestLogin, "ABCD2345"),
            (TestEndpoint, "SHA256:8f6TQvCbXjDMOyu4A9JzKcWlEHmR5pNsGgVaU2wYqhl", TestLogin, "ABCD2345"),
            (TestEndpoint, TestFingerprint, "ab", "ABCD2345"),
            (TestEndpoint, TestFingerprint, "bad login", "ABCD2345"),
            (TestEndpoint, TestFingerprint, TestLogin, "1234567"),
            (TestEndpoint, TestFingerprint, TestLogin, "abcd2345"),
            (TestEndpoint, TestFingerprint, TestLogin, "LIVE1111")
        }

        Using invKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate()
            For Each badCase In badCases
                Dim currentCase = badCase
                Dim pipeName As String = "fms-circle-bad-enroll-" & Guid.NewGuid().ToString("N")
                Using srv As New ExchangeCircleLocalHandoverServer(
                    invId, Function() ExchangeDeviceKey.FromPrivateScalar(invKey.ExportPrivateScalar()),
                    invStore, New ExchangeMemorySealedTrustStore(), Function() scope, pipeName,
                    prepareEnrollAsync:=Function(ct) Task.FromResult(New ExchangeCircleLocalEnrollInfo(
                        currentCase.Endpoint, currentCase.Fingerprint, currentCase.Login, currentCase.PairingCode)))
                    srv.Start()
                    Dim cli As New ExchangeCircleLocalHandoverClient(pipeName)
                    Using res As ExchangeCircleLocalEnrollResult = Await cli.RequestEnrollInfoAsync(CancellationToken.None)
                        Assert.False(res.Succeeded)
                        Assert.Equal(ExchangeCircleLocalHandoverOutcome.Malformed, res.Outcome)
                    End Using
                End Using
            Next

            ' Valid pinned and unpinned (empty fingerprint) replies succeed.
            For Each fp As String In {TestFingerprint, ""}
                Dim currentFp As String = fp
                Dim pipeOk As String = "fms-circle-ok-enroll-" & Guid.NewGuid().ToString("N")
                Using srvOk As New ExchangeCircleLocalHandoverServer(
                    invId, Function() ExchangeDeviceKey.FromPrivateScalar(invKey.ExportPrivateScalar()),
                    invStore, New ExchangeMemorySealedTrustStore(), Function() scope, pipeOk,
                    prepareEnrollAsync:=Function(ct) Task.FromResult(New ExchangeCircleLocalEnrollInfo(
                        TestEndpoint, currentFp, TestLogin, "ABCD2345")))
                    srvOk.Start()
                    Dim cliOk As New ExchangeCircleLocalHandoverClient(pipeOk)
                    Using resOk As ExchangeCircleLocalEnrollResult = Await cliOk.RequestEnrollInfoAsync(CancellationToken.None)
                        Assert.True(resOk.Succeeded)
                        Assert.Equal(currentFp, resOk.Info.Fingerprint)
                    End Using
                End Using
            Next
        End Using

        ' Raw pipe JSON with non-string fingerprint or lone UTF-16 surrogate returns Malformed.
        For Each rawReply As String In {
            "{""ok"":true,""error"":"""",""data"":{""endpoint"":""" & TestEndpoint & """,""fingerprint"":123,""login"":""" & TestLogin & """,""pairingCode"":""ABCD2345""}}",
            "{""ok"":true,""error"":"""",""data"":{""endpoint"":""" & TestEndpoint & """,""fingerprint"":"""",""login"":""\ud800"",""pairingCode"":""ABCD2345""}}"
        }
            Dim rawPipeName As String = "fms-circle-raw-enroll-" & Guid.NewGuid().ToString("N")
            Dim replyLine As String = rawReply
            Using rawServer As NamedPipeServerStream = NamedPipeServerStreamAcl.Create(
                rawPipeName, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous,
                ExchangeCircleLocalPipe.MaxRequestBytes, ExchangeCircleLocalPipe.MaxRequestBytes, ExchangeCircleLocalPipe.BuildSecurity())
                Dim serveTask As Task = Task.Run(Async Function()
                                                     Await rawServer.WaitForConnectionAsync().ConfigureAwait(False)
                                                     Dim unusedReq As String = Await ExchangeCircleLocalPipe.ReadLineAsync(rawServer, ExchangeCircleLocalPipe.MaxRequestBytes, CancellationToken.None).ConfigureAwait(False)
                                                     Await ExchangeCircleLocalPipe.WriteLineAsync(rawServer, replyLine, CancellationToken.None).ConfigureAwait(False)
                                                     rawServer.WaitForPipeDrain()
                                                 End Function)
                Dim cliRaw As New ExchangeCircleLocalHandoverClient(rawPipeName)
                Using resRaw As ExchangeCircleLocalEnrollResult = Await cliRaw.RequestEnrollInfoAsync(CancellationToken.None)
                    Assert.False(resRaw.Succeeded)
                    Assert.Equal(ExchangeCircleLocalHandoverOutcome.Malformed, resRaw.Outcome)
                End Using
                Await serveTask
            End Using
        Next
    End Function

    <Fact>
    Public Async Function AcceptLoopAsync_recovers_from_transient_create_ioexception_and_reports_stop_on_exhaustion() As Task
        Dim scope As Byte() = ServerScopeBytes()
        Dim invId As String = ExchangeIds.NewId()
        Dim circleIdRaw(15) As Byte : RandomNumberGenerator.Fill(circleIdRaw)
        Dim circleSecret(31) As Byte : RandomNumberGenerator.Fill(circleSecret)
        Dim invStore As New ExchangeMemoryCircleStore()
        Assert.True(invStore.Save(MakeCircleState(ExchangeCircleCrypto.EncodeBase64Url(circleIdRaw), circleSecret, 1UI)))

        Using invKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate()
            ' Subcase A: transient IOException twice on replacement instance, then recovers.
            Dim logsA As New List(Of String)()
            Dim pipeA As String = "fms-circle-recover-" & Guid.NewGuid().ToString("N")
            Dim failuresLeft As Integer = 2
            Using srvA As New ExchangeCircleLocalHandoverServer(
                invId, Function() ExchangeDeviceKey.FromPrivateScalar(invKey.ExportPrivateScalar()),
                invStore, New ExchangeMemorySealedTrustStore(), Function() scope, pipeA,
                prepareEnrollAsync:=Function(ct) Task.FromResult(New ExchangeCircleLocalEnrollInfo(TestEndpoint, TestFingerprint, TestLogin, "ABCD2345")),
                log:=Sub(line)
                         SyncLock logsA : logsA.Add(line) : End SyncLock
                     End Sub)
                srvA.SetCreateRetryPolicyForTest(10, 20, 5)
                srvA.SetCreateInstanceForTest(Function(isFirst)
                                                  If Not isFirst AndAlso Interlocked.Decrement(failuresLeft) >= 0 Then
                                                      Throw New IOException("transient failure")
                                                  End If
                                                  Return srvA.CreateDefaultInstanceForTest(isFirst)
                                              End Function)
                srvA.Start()
                Dim cliA As New ExchangeCircleLocalHandoverClient(pipeA)
                Using firstRes As ExchangeCircleLocalEnrollResult = Await cliA.RequestEnrollInfoAsync(CancellationToken.None)
                    Assert.True(firstRes.Succeeded)
                End Using
                Dim recoveredDeadline As Long = Environment.TickCount64 + 2000L
                Do
                    Dim isRecovered As Boolean = False
                    SyncLock logsA
                        isRecovered = logsA.Any(Function(l) l.Contains("recovered", StringComparison.Ordinal))
                    End SyncLock
                    If isRecovered Then Exit Do
                    Await Task.Delay(10)
                Loop While Environment.TickCount64 < recoveredDeadline
                Using secondRes As ExchangeCircleLocalEnrollResult = Await cliA.RequestEnrollInfoAsync(CancellationToken.None)
                    Assert.True(secondRes.Succeeded)
                End Using
                Assert.False(srvA.AcceptLoopStopped)
                SyncLock logsA
                    Assert.Contains(logsA, Function(l) l.Contains("retrying", StringComparison.Ordinal))
                    Assert.Contains(logsA, Function(l) l.Contains("recovered", StringComparison.Ordinal))
                End SyncLock
            End Using

            ' Subcase B: persistent IOException exhausts retries, logs stop, and reports AcceptLoopStopped.
            Dim logsB As New List(Of String)()
            Dim pipeB As String = "fms-circle-exhaust-" & Guid.NewGuid().ToString("N")
            Using srvB As New ExchangeCircleLocalHandoverServer(
                invId, Function() ExchangeDeviceKey.FromPrivateScalar(invKey.ExportPrivateScalar()),
                invStore, New ExchangeMemorySealedTrustStore(), Function() scope, pipeB,
                prepareEnrollAsync:=Function(ct) Task.FromResult(New ExchangeCircleLocalEnrollInfo(TestEndpoint, TestFingerprint, TestLogin, "ABCD2345")),
                log:=Sub(line)
                         SyncLock logsB : logsB.Add(line) : End SyncLock
                     End Sub)
                srvB.SetCreateRetryPolicyForTest(10, 20, 3)
                srvB.SetCreateInstanceForTest(Function(isFirst)
                                                  If Not isFirst Then Throw New IOException("permanent failure")
                                                  Return srvB.CreateDefaultInstanceForTest(isFirst)
                                              End Function)
                srvB.Start()
                Dim cliB As New ExchangeCircleLocalHandoverClient(pipeB)
                Using resB As ExchangeCircleLocalEnrollResult = Await cliB.RequestEnrollInfoAsync(CancellationToken.None)
                    Assert.True(resB.Succeeded)
                End Using
                Dim deadline As Long = Environment.TickCount64 + 2000L
                While Not srvB.AcceptLoopStopped AndAlso Environment.TickCount64 < deadline
                    Await Task.Delay(15)
                End While
                Assert.True(srvB.AcceptLoopStopped)
                SyncLock logsB
                    Assert.Contains(logsB, Function(l) l.Contains("stopped", StringComparison.Ordinal))
                End SyncLock
            End Using

            ' Subcase C: 6 concurrent clients followed by a 7th client all succeed.
            Dim pipeC As String = "fms-circle-burst-" & Guid.NewGuid().ToString("N")
            Using srvC As New ExchangeCircleLocalHandoverServer(
                invId, Function() ExchangeDeviceKey.FromPrivateScalar(invKey.ExportPrivateScalar()),
                invStore, New ExchangeMemorySealedTrustStore(), Function() scope, pipeC,
                prepareEnrollAsync:=Function(ct) Task.FromResult(New ExchangeCircleLocalEnrollInfo(TestEndpoint, TestFingerprint, TestLogin, "ABCD2345")))
                srvC.Start()
                Dim cliC As New ExchangeCircleLocalHandoverClient(pipeC, connectTimeoutMs:=2000)
                Dim tasks As New List(Of Task(Of Boolean))()
                For i As Integer = 1 To 6
                    tasks.Add(Task.Run(Async Function()
                                           Using r As ExchangeCircleLocalEnrollResult = Await cliC.RequestEnrollInfoAsync(CancellationToken.None).ConfigureAwait(False)
                                               Return r.Succeeded
                                           End Using
                                       End Function))
                Next
                Dim outcomes As Boolean() = Await Task.WhenAll(tasks)
                Assert.All(outcomes, Sub(ok) Assert.True(ok))
                Using afterBurst As ExchangeCircleLocalEnrollResult = Await cliC.RequestEnrollInfoAsync(CancellationToken.None)
                    Assert.True(afterBurst.Succeeded)
                End Using
            End Using
        End Using
    End Function

    Private Shared Function MakeDeviceJson(deviceId As String, name As String, kem As String, circle As ExchangeCircleRecord) As String
        Return "{""deviceId"":""" & deviceId & """,""deviceName"":""" & name & """,""product"":""fms-windows"",""presence"":""online"",""capabilities"":[""pin-v1"",""e2e-v1"",""schedule-v1"",""circle-v1""],""e2eKey"":{""v"":1,""kem"":""" & kem & """},""circle"":" & circle.ToJson() & "}"
    End Function

    Private NotInheritable Class MutableCircleLoopbackTransport
        Implements IExchangeTransport

        Private ReadOnly _endpoint As String
        Private ReadOnly _fingerprint As String
        Private ReadOnly _getDirectory As Func(Of (Revision As Integer, Devices As String()))
        Private ReadOnly _onFrame As Func(Of ExchangeEnvelope, ExchangeEnvelope)
        Private _serverWriter As ExchangeFrameWriter
        Private ReadOnly _writeGate As New SemaphoreSlim(1, 1)

        Public Sub New(endpoint As String, fingerprint As String,
                       getDirectory As Func(Of (Revision As Integer, Devices As String())),
                       onFrame As Func(Of ExchangeEnvelope, ExchangeEnvelope))
            _endpoint = endpoint
            _fingerprint = fingerprint
            _getDirectory = getDirectory
            _onFrame = onFrame
        End Sub

        Public Sub PushToClient(env As ExchangeEnvelope)
            Dim w As ExchangeFrameWriter = _serverWriter
            If w Is Nothing Then Return
            _writeGate.Wait()
            Try
                w.WriteAsync(env, CancellationToken.None).GetAwaiter().GetResult()
            Catch
            Finally
                _writeGate.Release()
            End Try
        End Sub

        Public Function ConnectAsync(host As String, port As Integer, pin As String, ct As CancellationToken) As Task(Of ExchangeTlsConnection) Implements IExchangeTransport.ConnectAsync
            Dim clientToServer As New MemoryDuplexPipe()
            Dim serverToClient As New MemoryDuplexPipe()
            Dim clientDuplex As New PairedStream(serverToClient, clientToServer)
            Dim serverDuplex As New PairedStream(clientToServer, serverToClient)
            Dim serverReader As New ExchangeFrameReader(serverDuplex)
            Dim serverWriter As New ExchangeFrameWriter(serverDuplex)
            _serverWriter = serverWriter

            Dim unused As Task = Task.Run(Async Function()
                                              Try
                                                  Dim first As ExchangeEnvelope = Await serverReader.ReadAsync(CancellationToken.None).ConfigureAwait(False)
                                                  If first.Is(ExchangeEnvelopeTypes.Hello) Then
                                                      Dim w As New ExchangeEnvelope(ExchangeEnvelopeTypes.Welcome)
                                                      w.SetText("account", TestLogin).SetText("publicEndpoint", _endpoint).
                                                        SetText("accountKind", "personal").
                                                        SetNumber("keepaliveSeconds", 30).SetTextList("features", {"directory", "sealed", "circle"}).
                                                        SetText("serverVersion", "test")
                                                      Await WriteAsync(serverWriter, w).ConfigureAwait(False)
                                                      serverReader.MarkAuthenticated()
                                                      serverWriter.MarkAuthenticated()
                                                  End If
                                                  While True
                                                      Dim env As ExchangeEnvelope = Await serverReader.ReadAsync(CancellationToken.None).ConfigureAwait(False)
                                                      If env.Is(ExchangeEnvelopeTypes.List) Then
                                                          Dim cur = _getDirectory.Invoke()
                                                          Dim d As New ExchangeEnvelope(ExchangeEnvelopeTypes.Directory)
                                                          d.SetNumber("revision", cur.Revision).SetRecords("devices", cur.Devices)
                                                          Await WriteAsync(serverWriter, d).ConfigureAwait(False)
                                                      ElseIf env.Is(ExchangeEnvelopeTypes.Keepalive) Then
                                                          Await WriteAsync(serverWriter, env).ConfigureAwait(False)
                                                      ElseIf env.Is(ExchangeEnvelopeTypes.Subscribe) Then
                                                          ' no reply
                                                      ElseIf env.Is(ExchangeEnvelopeTypes.CircleBoxList) Then
                                                          Dim q As New ExchangeEnvelope(ExchangeEnvelopeTypes.CircleBoxQueue)
                                                          q.SetRecords("records", Array.Empty(Of String)()).SetFlag("more", False)
                                                          Await WriteAsync(serverWriter, q).ConfigureAwait(False)
                                                      Else
                                                          Dim reply As ExchangeEnvelope = _onFrame.Invoke(env)
                                                          If reply IsNot Nothing Then Await WriteAsync(serverWriter, reply).ConfigureAwait(False)
                                                      End If
                                                  End While
                                              Catch
                                              End Try
                                          End Function)

            Return Task.FromResult(New ExchangeTlsConnection(clientDuplex, _fingerprint, ExchangeTrustVerdict.PinMatch, ""))
        End Function

        Private Async Function WriteAsync(w As ExchangeFrameWriter, env As ExchangeEnvelope) As Task
            Await _writeGate.WaitAsync().ConfigureAwait(False)
            Try
                Await w.WriteAsync(env, CancellationToken.None).ConfigureAwait(False)
            Finally
                _writeGate.Release()
            End Try
        End Function

        Private NotInheritable Class MemoryDuplexPipe
            Inherits Stream

            Private ReadOnly _queue As New System.Collections.Concurrent.BlockingCollection(Of Byte())()
            Private _current As Byte()
            Private _offset As Integer

            Public Overrides ReadOnly Property CanRead As Boolean = True
            Public Overrides ReadOnly Property CanSeek As Boolean = False
            Public Overrides ReadOnly Property CanWrite As Boolean = True
            Public Overrides ReadOnly Property Length As Long
                Get
                    Throw New NotSupportedException()
                End Get
            End Property
            Public Overrides Property Position As Long
                Get
                    Throw New NotSupportedException()
                End Get
                Set(value As Long)
                    Throw New NotSupportedException()
                End Set
            End Property

            Public Overrides Sub Flush()
            End Sub

            Public Overrides Function Read(buffer As Byte(), offset As Integer, count As Integer) As Integer
                If _current Is Nothing OrElse _offset >= _current.Length Then
                    Dim chunk As Byte() = Nothing
                    If Not _queue.TryTake(chunk, Timeout.Infinite) Then Return 0
                    _current = chunk
                    _offset = 0
                End If
                Dim n As Integer = Math.Min(count, _current.Length - _offset)
                System.Buffer.BlockCopy(_current, _offset, buffer, offset, n)
                _offset += n
                Return n
            End Function

            Public Overrides Function ReadAsync(buffer As Byte(), offset As Integer, count As Integer, cancellationToken As CancellationToken) As Task(Of Integer)
                Return Task.Run(Function()
                                    Try
                                        If _current Is Nothing OrElse _offset >= _current.Length Then
                                            Dim chunk As Byte() = Nothing
                                            If Not _queue.TryTake(chunk, Timeout.Infinite, cancellationToken) Then Return 0
                                            _current = chunk
                                            _offset = 0
                                        End If
                                        Dim n As Integer = Math.Min(count, _current.Length - _offset)
                                        System.Buffer.BlockCopy(_current, _offset, buffer, offset, n)
                                        _offset += n
                                        Return n
                                    Catch ex As Exception When TypeOf ex Is InvalidOperationException OrElse TypeOf ex Is ObjectDisposedException
                                        Return 0
                                    End Try
                                End Function, cancellationToken)
            End Function

            Public Overrides Sub Write(buffer As Byte(), offset As Integer, count As Integer)
                If count <= 0 Then Return
                Dim copy(count - 1) As Byte
                System.Buffer.BlockCopy(buffer, offset, copy, 0, count)
                _queue.Add(copy)
            End Sub

            Public Overrides Function Seek(offset As Long, origin As SeekOrigin) As Long
                Throw New NotSupportedException()
            End Function
            Public Overrides Sub SetLength(value As Long)
                Throw New NotSupportedException()
            End Sub

            Protected Overrides Sub Dispose(disposing As Boolean)
                If disposing Then _queue.CompleteAdding()
                MyBase.Dispose(disposing)
            End Sub
        End Class

        Private NotInheritable Class PairedStream
            Inherits Stream

            Private ReadOnly _reader As Stream
            Private ReadOnly _writer As Stream

            Public Sub New(reader As Stream, writer As Stream)
                _reader = reader
                _writer = writer
            End Sub

            Public Overrides ReadOnly Property CanRead As Boolean = True
            Public Overrides ReadOnly Property CanSeek As Boolean = False
            Public Overrides ReadOnly Property CanWrite As Boolean = True
            Public Overrides ReadOnly Property Length As Long
                Get
                    Throw New NotSupportedException()
                End Get
            End Property
            Public Overrides Property Position As Long
                Get
                    Throw New NotSupportedException()
                End Get
                Set(value As Long)
                    Throw New NotSupportedException()
                End Set
            End Property
            Public Overrides Sub Flush()
                _writer.Flush()
            End Sub
            Public Overrides Function Read(buffer As Byte(), offset As Integer, count As Integer) As Integer
                Return _reader.Read(buffer, offset, count)
            End Function
            Public Overrides Function ReadAsync(buffer As Byte(), offset As Integer, count As Integer, cancellationToken As CancellationToken) As Task(Of Integer)
                Return _reader.ReadAsync(buffer, offset, count, cancellationToken)
            End Function
            Public Overrides Sub Write(buffer As Byte(), offset As Integer, count As Integer)
                _writer.Write(buffer, offset, count)
            End Sub
            Public Overrides Function Seek(offset As Long, origin As SeekOrigin) As Long
                Throw New NotSupportedException()
            End Function
            Public Overrides Sub SetLength(value As Long)
                Throw New NotSupportedException()
            End Sub
            Protected Overrides Sub Dispose(disposing As Boolean)
                If disposing Then
                    _reader.Dispose()
                    _writer.Dispose()
                End If
                MyBase.Dispose(disposing)
            End Sub
        End Class
    End Class

    <Fact>
    Public Sub HasAnyListeningPipe_probes_without_invoking_prepare_enroll()
        Assert.False(ExchangeCircleLocalPipe.HasAnyListeningPipe(Array.Empty(Of String)()))
        Dim pipeName As String = "fms-circle-probe-" & Guid.NewGuid().ToString("N")
        Assert.False(ExchangeCircleLocalPipe.HasAnyListeningPipe({pipeName}))

        Dim scope As Byte() = ServerScopeBytes()
        Dim invId As String = ExchangeIds.NewId()
        Dim cidRaw(15) As Byte : RandomNumberGenerator.Fill(cidRaw)
        Dim secret(31) As Byte : RandomNumberGenerator.Fill(secret)
        Dim circleStore As New ExchangeMemoryCircleStore()
        Assert.True(circleStore.Save(MakeCircleState(ExchangeCircleCrypto.EncodeBase64Url(cidRaw), secret, 1UI)))

        Dim prepareCalls As Integer = 0
        Using invKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate()
            Using server As New ExchangeCircleLocalHandoverServer(
                invId,
                Function() ExchangeDeviceKey.FromPrivateScalar(invKey.ExportPrivateScalar()),
                circleStore,
                New ExchangeMemorySealedTrustStore(),
                Function() scope,
                pipeName,
                prepareEnrollAsync:=Function(ct)
                                        Interlocked.Increment(prepareCalls)
                                        Return Task.FromResult(Of ExchangeCircleLocalEnrollInfo)(Nothing)
                                    End Function)
                server.Start()
                Assert.True(ExchangeCircleLocalPipe.HasAnyListeningPipe({pipeName}))
                Assert.Equal(0, Volatile.Read(prepareCalls))
            End Using
        End Using

        Assert.False(ExchangeCircleLocalPipe.HasAnyListeningPipe({pipeName}))
    End Sub

    <Fact>
    Public Sub Repair_pacer_stops_permanently_on_removed_until_reset_or_circle_change()
        Dim nowMs As Long = 1000L
        Dim pacer As New ExchangeCircleLocalRepairPacer(clock:=Function() nowMs, initialBackoffMs:=100L, maxBackoffMs:=1000L)
        Dim cid As String = ExchangeIds.NewId()
        Dim otherCid As String = ExchangeIds.NewId()

        Assert.False(pacer.StoppedForRemoved)
        Assert.Equal(ExchangeCircleLocalRepairPaceDecision.Allowed, pacer.TryBeginAttempt(cid, 2UI))
        pacer.RecordRemoved(cid)
        Assert.True(pacer.StoppedForRemoved)
        Assert.True(pacer.IsStoppedForRemoved(cid))
        Assert.False(pacer.IsStoppedForRemoved(otherCid))
        nowMs = 999999L
        Assert.False(pacer.CanAttemptNow(cid, 2UI))
        Assert.Equal(ExchangeCircleLocalRepairPaceDecision.Throttled, pacer.TryBeginAttempt(cid, 3UI))
        Assert.True(pacer.CanAttemptNow(otherCid, 1UI))
        pacer.Reset()
        Assert.False(pacer.StoppedForRemoved)
        Assert.True(pacer.CanAttemptNow(cid, 2UI))
    End Sub

End Class

''' <summary>Deterministic exporter producing exchange-server/testdata/kit-circle-v1.json from the real .NET kit codecs
''' so Go exchange-server tests can replay and verify kit-generated vectors independently (FMSWIN-1275 / FMSWIN-1289).</summary>
Public NotInheritable Class ExchangeCircleKitVectorExporter

    Private Sub New()
    End Sub

    Public Shared Function ExportToFile(outputPath As String) As String
        Dim dir As String = Path.GetDirectoryName(outputPath)
        If Not String.IsNullOrEmpty(dir) Then Directory.CreateDirectory(dir)

        Const endpoint As String = "exchange.example.test:8443"
        Const login As String = "alice"
        Const fp As String = "SHA256:8f6TQvCbXjDMOyu4A9JzKcWlEHmR5pNsGgVaU2wYqhk"
        Const pairingCode As String = "ABCD2345"
        Dim makeId As Func(Of Byte, String) = Function(seed As Byte) As String
                                                  Dim b(15) As Byte
                                                  For idx As Integer = 0 To 15
                                                      b(idx) = CByte((CInt(seed) + idx) And &HFF)
                                                  Next
                                                  Return ExchangeCircleCrypto.EncodeBase64Url(b)
                                              End Function
        Dim invId As String = makeId(&H0)
        Dim joinerId As String = makeId(&H10)
        Dim thirdId As String = makeId(&H20)
        Dim removedId As String = makeId(&H30)
        Dim circleId As String = makeId(&H40)
        Dim linkId As String = makeId(&H50)
        Dim sessionId As String = makeId(&H60)
        Dim secretBoxId As String = makeId(&H70)
        Const issuedAt As String = "2026-12-26T12:00:00Z"
        Const expUnix As Long = 1798287000L

        Dim circleSecret1(31) As Byte
        Dim circleSecret2(31) As Byte
        Dim linkSecret(31) As Byte
        Dim nonceA(31) As Byte
        Dim nonceB(31) As Byte
        For i As Integer = 0 To 31
            circleSecret1(i) = CByte(&H11 + i)
            circleSecret2(i) = CByte(&H51 + i)
            linkSecret(i) = CByte(&H91 + i)
            nonceA(i) = CByte(&HA1 + i)
            nonceB(i) = CByte(&HC1 + i)
        Next

        Dim invPriv(31) As Byte : invPriv(31) = &H21
        Dim joinPriv(31) As Byte : joinPriv(31) = &H22
        Dim thirdPriv(31) As Byte : thirdPriv(31) = &H23
        Dim removedPriv(31) As Byte : removedPriv(31) = &H24

        Using invKey As ExchangeDeviceKey = ExchangeDeviceKey.FromPrivateScalar(invPriv),
              joinKey As ExchangeDeviceKey = ExchangeDeviceKey.FromPrivateScalar(joinPriv),
              thirdKey As ExchangeDeviceKey = ExchangeDeviceKey.FromPrivateScalar(thirdPriv),
              removedKey As ExchangeDeviceKey = ExchangeDeviceKey.FromPrivateScalar(removedPriv)

            Dim scopeBytes As Byte() = Nothing
            If Not ExchangeCircleCrypto.TryBuildServerScope(endpoint, "", login, scopeBytes) Then
                Throw New InvalidOperationException("TryBuildServerScope failed")
            End If
            Dim driveScope As Byte() = ExchangeCircleCrypto.DriveScope()
            Dim circleIdRaw As Byte() = Nothing
            ExchangeCircleCrypto.TryDecodeBase64Url(circleId, 16, circleIdRaw)
            Dim linkIdRaw As Byte() = Nothing
            ExchangeCircleCrypto.TryDecodeBase64Url(linkId, 16, linkIdRaw)
            Dim sessionIdRaw As Byte() = Nothing
            ExchangeCircleCrypto.TryDecodeBase64Url(sessionId, 16, sessionIdRaw)

            Dim state1 As ExchangeCircleState = Nothing
            ExchangeCircleState.TryCreate(circleId, circleSecret1, 1UI, "", Nothing, state1)
            Dim serverRec As ExchangeCircleRecord = ExchangeCircleCrypto.BuildCircleRecord(state1, scopeBytes, invId, invKey.Kem)
            Dim driveRec As ExchangeCircleRecord = ExchangeCircleCrypto.BuildCircleRecord(state1, driveScope, invId, invKey.Kem)

            Dim ikRaw As Byte() = ExchangeCircleCrypto.KemSha256(invKey.PublicKey)
            Dim ikB64 As String = ExchangeCircleCrypto.EncodeBase64Url(ikRaw)
            Dim linkVal As New ExchangeLinkStringValue(ExchangeLinkTransport.Server, endpoint, fp, login, pairingCode,
                                                       linkId, ExchangeCircleSecretHolder.FromBytes(linkSecret), invId, ikB64, expUnix)
            Dim linkRefusal As ExchangeLinkStringResult = Nothing
            Dim linkText As String = ExchangeLinkString.Format(linkVal, linkRefusal)
            If linkText Is Nothing Then Throw New InvalidOperationException("link format failed")

            Dim joinProof As Byte() = ExchangeCircleCrypto.ComputeJoinProof(linkSecret, linkIdRaw, scopeBytes, invId, ikRaw, joinerId, joinKey.PublicKey)
            Dim inviterProof As Byte() = ExchangeCircleCrypto.ComputeInviterProof(linkSecret, linkIdRaw, scopeBytes, circleIdRaw, 1UI, invId, invKey.PublicKey, joinerId, joinKey.PublicKey)

            Dim commitB As Byte() = ExchangeCircleCrypto.ComputeSasCommit(sessionIdRaw, scopeBytes, joinerId, joinKey.PublicKey, nonceB)
            Dim sasDigest As Byte() = ExchangeCircleCrypto.ComputeSasDigest(sessionIdRaw, scopeBytes, invId, invKey.PublicKey, joinerId, joinKey.PublicKey, nonceA, nonceB)
            Dim sasCode As String = ExchangeCircleCrypto.FormatSasCode(sasDigest)

            Dim recipientJoiner As New ExchangeSealedRecipient(joinerId, joinKey.Kem)
            Dim boxLink As ExchangeCircleBoxSealResult
            Using pLink As New ExchangeCircleJoinPayload(1, linkId, ExchangeCircleConstants.MethodLink, circleId, 1UI, circleSecret1, ExchangeCircleCrypto.EncodeBase64Url(inviterProof), issuedAt)
                boxLink = ExchangeCircleBoxes.SealJoinBox(pLink, invId, invKey, recipientJoiner)
            End Using
            Dim boxSas As ExchangeCircleBoxSealResult
            Using pSas As New ExchangeCircleJoinPayload(1, sessionId, ExchangeCircleConstants.MethodSas, circleId, 1UI, circleSecret1, ExchangeCircleCrypto.EncodeBase64Url(sasDigest), issuedAt)
                boxSas = ExchangeCircleBoxes.SealJoinBox(pSas, invId, invKey, recipientJoiner)
            End Using
            Dim boxLocal As ExchangeCircleBoxSealResult
            Using pLocal As New ExchangeCircleJoinPayload(1, linkId, ExchangeCircleConstants.MethodLocal, circleId, 1UI, circleSecret1, "", issuedAt)
                boxLocal = ExchangeCircleBoxes.SealJoinBox(pLocal, invId, invKey, recipientJoiner)
            End Using
            Dim boxSecret As ExchangeCircleBoxSealResult
            Using pSec As New ExchangeCircleSecretPayload(1, circleId, 2UI, 1UI, circleSecret2, New String() {removedId}, issuedAt)
                boxSecret = ExchangeCircleBoxes.SealSecretBox(pSec, invId, invKey, New ExchangeSealedRecipient() {recipientJoiner, New ExchangeSealedRecipient(thirdId, thirdKey.Kem)})
            End Using

            If Not (boxLink.Succeeded AndAlso boxSas.Succeeded AndAlso boxLocal.Succeeded AndAlso boxSecret.Succeeded) Then
                Throw New InvalidOperationException("one or more kit boxes failed to seal")
            End If

            Dim root As New JsonObject()
            root("generator") = "Sza.ExchangeKit"
            root("endpoint") = endpoint
            root("login") = login
            root("scopeBytesUtf8") = Encoding.UTF8.GetString(scopeBytes)
            root("circleId") = circleId
            root("circleSecret1") = ExchangeCircleCrypto.EncodeBase64Url(circleSecret1)
            root("circleSecret2") = ExchangeCircleCrypto.EncodeBase64Url(circleSecret2)
            root("linkId") = linkId
            root("linkSecret") = ExchangeCircleCrypto.EncodeBase64Url(linkSecret)
            root("linkText") = linkText
            root("sessionId") = sessionId
            root("nonceA") = ExchangeCircleCrypto.EncodeBase64Url(nonceA)
            root("nonceB") = ExchangeCircleCrypto.EncodeBase64Url(nonceB)
            root("issuedAt") = issuedAt

            Dim devices As New JsonObject()
            devices("inviter") = New JsonObject From {{"deviceId", invId}, {"privateKeyHex", Convert.ToHexString(invPriv).ToLowerInvariant()}, {"kem", invKey.Kem}, {"ik", ikB64}}
            devices("joiner") = New JsonObject From {{"deviceId", joinerId}, {"privateKeyHex", Convert.ToHexString(joinPriv).ToLowerInvariant()}, {"kem", joinKey.Kem}}
            devices("third") = New JsonObject From {{"deviceId", thirdId}, {"privateKeyHex", Convert.ToHexString(thirdPriv).ToLowerInvariant()}, {"kem", thirdKey.Kem}}
            devices("removed") = New JsonObject From {{"deviceId", removedId}, {"privateKeyHex", Convert.ToHexString(removedPriv).ToLowerInvariant()}, {"kem", removedKey.Kem}}
            root("devices") = devices

            root("serverCircleRecord") = JsonNode.Parse(serverRec.ToJson())
            root("driveCircleRecord") = JsonNode.Parse(driveRec.ToJson())
            root("joinProof") = ExchangeCircleCrypto.EncodeBase64Url(joinProof)
            root("inviterProof") = ExchangeCircleCrypto.EncodeBase64Url(inviterProof)
            root("sasCommitB") = ExchangeCircleCrypto.EncodeBase64Url(commitB)
            root("sasDigest") = ExchangeCircleCrypto.EncodeBase64Url(sasDigest)
            root("sasCode") = sasCode

            root("joinBoxLink") = JsonNode.Parse(boxLink.Box.ToJson())
            root("joinBoxSas") = JsonNode.Parse(boxSas.Box.ToJson())
            root("joinBoxLocal") = JsonNode.Parse(boxLocal.Box.ToJson())
            root("secretBox") = JsonNode.Parse(boxSecret.Box.ToJson())
            root("secretBoxHashHex") = boxSecret.BoxHashHex

            Dim frames As New JsonObject()
            frames("circleRecordPut") = JsonNode.Parse(Encoding.UTF8.GetString(ExchangeEnvelopeCodec.Encode(ExchangeMessages.CircleRecordPut(serverRec))))
            frames("circleJoinRequest") = JsonNode.Parse(Encoding.UTF8.GetString(ExchangeEnvelopeCodec.Encode(ExchangeMessages.CircleJoinRequest(invId, linkId, ExchangeCircleCrypto.EncodeBase64Url(joinProof)))))
            frames("circleSasStart") = JsonNode.Parse(Encoding.UTF8.GetString(ExchangeEnvelopeCodec.Encode(ExchangeMessages.CircleSasStart(invId, sessionId, ExchangeCircleCrypto.EncodeBase64Url(commitB)))))
            frames("circleSasAccept") = JsonNode.Parse(Encoding.UTF8.GetString(ExchangeEnvelopeCodec.Encode(ExchangeMessages.CircleSasAccept(joinerId, sessionId, ExchangeCircleCrypto.EncodeBase64Url(nonceA)))))
            frames("circleSasReveal") = JsonNode.Parse(Encoding.UTF8.GetString(ExchangeEnvelopeCodec.Encode(ExchangeMessages.CircleSasReveal(invId, sessionId, ExchangeCircleCrypto.EncodeBase64Url(nonceB)))))
            frames("circleSasAbort") = JsonNode.Parse(Encoding.UTF8.GetString(ExchangeEnvelopeCodec.Encode(ExchangeMessages.CircleSasAbort(invId, sessionId, ExchangeWire.CircleSasAbortDeclined))))
            frames("circleBoxPutSecret") = JsonNode.Parse(Encoding.UTF8.GetString(ExchangeEnvelopeCodec.Encode(ExchangeMessages.CircleBoxPutSecret(secretBoxId, 2UI, {joinerId, thirdId}, boxSecret.Box.ToJson()))))
            frames("circleBoxList") = JsonNode.Parse(Encoding.UTF8.GetString(ExchangeEnvelopeCodec.Encode(ExchangeMessages.CircleBoxList(0))))
            frames("circleBoxAck") = JsonNode.Parse(Encoding.UTF8.GetString(ExchangeEnvelopeCodec.Encode(ExchangeMessages.CircleBoxAck(secretBoxId))))
            frames("passwordChangeKeepDevices") = JsonNode.Parse(Encoding.UTF8.GetString(ExchangeEnvelopeCodec.Encode(ExchangeMessages.PasswordChange("OldPass1234", "NewPass5678", True))))
            root("frames") = frames

            Dim json As String = root.ToJsonString(New JsonSerializerOptions With {.WriteIndented = True}) & vbLf
            File.WriteAllText(outputPath, json, New UTF8Encoding(False))
            state1.Dispose()
            linkVal.Dispose()
            Return outputPath
        End Using
    End Function

End Class
#End If
