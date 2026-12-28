#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System
Imports System.Collections.Generic
Imports System.IO
Imports System.IO.Pipes
Imports System.Security.AccessControl
Imports System.Security.Cryptography
Imports System.Security.Principal
Imports System.Text
Imports System.Text.Json
Imports System.Text.Json.Nodes
Imports System.Threading
Imports System.Threading.Tasks
Imports Xunit

''' <summary>FMSWIN-1289: unit tests for same-machine Windows named pipe handover,
''' unified My Devices classification, and deterministic kit-to-Go vector export.</summary>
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
                                             Optional roles As String() = Nothing) As ExchangeDeviceRecord
        Dim r As String() = If(roles, New String() {ExchangeWire.RoleResourceConsumer, ExchangeWire.RoleFileInbox})
        Dim w As New ExchangeJsonWriter()
        w.BeginObject()
        w.Name("deviceId") : w.Text(deviceId)
        w.Name("deviceName") : w.Text(name)
        w.Name("product") : w.Text("fms-windows")
        w.Name("productVersion") : w.Text("1.0")
        w.Name("platform") : w.Text("windows")
        w.Name("roles") : w.BeginArray() : For Each role In r : w.Text(role) : Next : w.EndArray()
        w.Name("presence") : w.Text(ExchangeWire.PresenceOnline)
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
