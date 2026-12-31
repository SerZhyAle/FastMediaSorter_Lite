#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System
Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Text
Imports System.Text.Json
Imports System.Threading
Imports System.Threading.Tasks
Imports Xunit

''' <summary>
''' FMSWIN-1288: tests for member removal rotation (revoke BEFORE circle-box-put, R max 40, overflow refusal,
''' re-seal hook), recipient offline pickup, concurrent tie-breaker (vector 03-secret-rotation.json + evicted union
''' + follow-up E' -> E'+1 rotation), and forged/removed/non-member/rollback rejection with bounded reject set.
''' </summary>
Public Class ExchangeCircleRotationTests

    Private Shared ReadOnly ScopeBytes As Byte() = Encoding.UTF8.GetBytes("server/exchange.example.test:8443/alice")

    Private Shared Function KeyFromHexScalar(hexScalar As String) As ExchangeDeviceKey
        Dim scalar(31) As Byte
        For i As Integer = 0 To 31
            scalar(i) = Convert.ToByte(hexScalar.Substring(i * 2, 2), 16)
        Next
        Return ExchangeDeviceKey.FromPrivateScalar(scalar)
    End Function

    <Fact>
    Public Async Function Remove_member_sends_revoke_strictly_before_circle_box_put_and_invokes_reseal_hook() As Task
        Using keyA As ExchangeDeviceKey = ExchangeDeviceKey.Generate(),
              keyB As ExchangeDeviceKey = ExchangeDeviceKey.Generate(),
              keyC As ExchangeDeviceKey = ExchangeDeviceKey.Generate()
            Dim idA As String = ExchangeIds.NewId()
            Dim idB As String = ExchangeIds.NewId()
            Dim idC As String = ExchangeIds.NewId()
            Dim storeA As New ExchangeMemoryCircleStore()
            Dim trustA As New ExchangeMemorySealedTrustStore()
            Dim stateA As ExchangeCircleState = Nothing
            Dim recA As ExchangeCircleRecord = Nothing
            Assert.True(ExchangeCircleBootstrap.CreateInitialCircle(storeA, ScopeBytes, idA, keyA.Kem, stateA, recA))
            Assert.True(trustA.Keep(idA, idB, keyB.Kem))
            Assert.True(trustA.Keep(idA, idC, keyC.Kem))

            Dim recB As ExchangeCircleRecord = ExchangeCircleCrypto.BuildCircleRecord(stateA, ScopeBytes, idB, keyB.Kem)
            Dim recC As ExchangeCircleRecord = ExchangeCircleCrypto.BuildCircleRecord(stateA, ScopeBytes, idC, keyC.Kem)
            Dim devA As String = "{""deviceId"":""" & idA & """,""deviceName"":""A"",""product"":""fms-windows"",""presence"":""online"",""capabilities"":[""e2e-v1"",""circle-v1""],""e2eKey"":{""v"":1,""kem"":""" & keyA.Kem & """},""circle"":" & recA.ToJson() & "}"
            Dim devB As String = "{""deviceId"":""" & idB & """,""deviceName"":""B"",""product"":""fms-windows"",""presence"":""online"",""capabilities"":[""e2e-v1"",""circle-v1""],""e2eKey"":{""v"":1,""kem"":""" & keyB.Kem & """},""circle"":" & recB.ToJson() & "}"
            Dim devC As String = "{""deviceId"":""" & idC & """,""deviceName"":""C"",""product"":""fms-windows"",""presence"":""online"",""capabilities"":[""e2e-v1"",""circle-v1""],""e2eKey"":{""v"":1,""kem"":""" & keyC.Kem & """},""circle"":" & recC.ToJson() & "}"

            Dim order As New List(Of String)()
            Dim putBoxRecipients As New List(Of String)()
            Dim fake As New CircleLoopbackTransport(
                welcomeFeatures:={"directory", "sealed", "circle"},
                welcomeEndpoint:="exchange.example.test:8443",
                onFrame:=Function(env)
                             If env.Is(ExchangeEnvelopeTypes.Revoke) Then
                                 SyncLock order : order.Add("revoke:" & env.Text("deviceId")) : End SyncLock
                                 Return Nothing
                             ElseIf env.Is(ExchangeEnvelopeTypes.CircleBoxPut) Then
                                 SyncLock order
                                     order.Add("circle-box-put")
                                     putBoxRecipients.AddRange(env.TextList("toDeviceIds"))
                                 End SyncLock
                                 Return New ExchangeEnvelope(ExchangeEnvelopeTypes.CircleOk).SetText("boxId", env.Text("boxId"))
                             ElseIf env.Is(ExchangeEnvelopeTypes.CircleRecordPut) Then
                                 SyncLock order : order.Add("circle-record-put") : End SyncLock
                                 Return New ExchangeEnvelope(ExchangeEnvelopeTypes.CircleOk)
                             End If
                             Return Nothing
                         End Function)

            Dim opts As New ExchangeControlOptions With {
                .Server = New ExchangeServerAddress("exchange.example.test", 8443),
                .Credentials = New ExchangeDeviceCredentials(idA, New String("A"c, 43)),
                .Transport = fake,
                .OwnKem = keyA.Kem,
                .Login = "alice",
                .KeepaliveUnitMs = 200
            }
            Dim session As New ExchangeControlSession(opts, Nothing)
            Using stateA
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
                    Dim reSealEpoch As UInteger = 0UI
                    Dim rotRes As ExchangeCircleRotationResult = Await ExchangeCircleRotation.RemoveMemberAsync(
                        session, storeA, trustA, idA, keyA, ScopeBytes, idC,
                        New DateTimeOffset(2026, 12, 26, 12, 0, 0, TimeSpan.Zero),
                        Function(st, ct)
                            reSealCalled = True
                            reSealEpoch = st.Epoch
                            Return Task.CompletedTask
                        End Function, cts.Token)

                    Assert.True(rotRes.Succeeded)
                    Assert.Equal(2UI, rotRes.NewEpoch)
                    Assert.Equal(1, rotRes.RecipientCount)
                    Assert.True(reSealCalled)
                    Assert.Equal(2UI, reSealEpoch)
                    Assert.Equal({"revoke:" & idC, "circle-box-put", "circle-record-put"}, order.ToArray())
                    Assert.Equal({idB}, putBoxRecipients.ToArray())
                    Assert.Equal("", trustA.TryGet(idA, idC))

                    cts.Cancel()
                    Await Task.WhenAny(runTask, Task.Delay(1000))
                End Using
            End Using
        End Using
    End Function

    <Fact>
    Public Async Function Remove_member_refuses_overflow_at_uint32_max() As Task
        Using keyA As ExchangeDeviceKey = ExchangeDeviceKey.Generate()
            Dim idA As String = ExchangeIds.NewId()
            Dim store As New ExchangeMemoryCircleStore()
            Dim dummySecret(31) As Byte
            dummySecret(0) = 7
            Dim maxState As ExchangeCircleState = Nothing
            Assert.True(ExchangeCircleState.TryCreate("24Ns3GBEVMb94CSQCJMrog", dummySecret, UInteger.MaxValue, "", Nothing, maxState))
            Using maxState
                Assert.True(store.Save(maxState))
            End Using
            Dim fake As New CircleLoopbackTransport({"sealed", "circle"}, "exchange.example.test:8443", Function(e) Nothing)
            Dim session As New ExchangeControlSession(New ExchangeControlOptions With {
                .Server = New ExchangeServerAddress("exchange.example.test", 8443),
                .Credentials = New ExchangeDeviceCredentials(idA, New String("A"c, 43)),
                .Transport = fake
            }, Nothing)
            Dim res As ExchangeCircleRotationResult = Await ExchangeCircleRotation.RemoveMemberAsync(
                session, store, New ExchangeMemorySealedTrustStore(), idA, keyA, ScopeBytes, ExchangeIds.NewId(),
                DateTimeOffset.UtcNow, Nothing, CancellationToken.None)
            Assert.Equal(ExchangeCircleRotationOutcome.EpochOverflow, res.Outcome)
            Assert.Equal(UInteger.MaxValue, res.NewEpoch)
        End Using
    End Function

    <Fact>
    Public Async Function Processor_replays_vector_03_tie_breaker_rejects_removed_non_member_and_rollback_and_caps_reject_set() As Task
        Dim root As String = Path.Combine(ExchangeWireTestKit.RepoRoot(), "tests", "Lite.Tests", "TestData", "circle-v1")
        Using devDoc As JsonDocument = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "00-test-devices.json"))),
              rotDoc As JsonDocument = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "03-secret-rotation.json")))
            Dim devMap As New Dictionary(Of String, String)(StringComparer.Ordinal)
            Dim privMap As New Dictionary(Of String, String)(StringComparer.Ordinal)
            Dim kemMap As New Dictionary(Of String, String)(StringComparer.Ordinal)
            For Each d As JsonElement In devDoc.RootElement.GetProperty("devices").EnumerateArray()
                Dim n As String = d.GetProperty("name").GetString()
                devMap(n) = d.GetProperty("deviceId").GetString()
                privMap(n) = d.GetProperty("privateKey").GetString()
                kemMap(n) = d.GetProperty("e2eKey").GetProperty("kem").GetString()
            Next
            Dim circleId As String = devDoc.RootElement.GetProperty("circle").GetProperty("id").GetString()
            Dim epoch1Secret As Byte() = Nothing
            Assert.True(ExchangeCircleCrypto.TryDecodeBase64Url(devDoc.RootElement.GetProperty("circle").GetProperty("epoch1Secret").GetString(), 32, epoch1Secret))
            Dim epoch2SecretB As Byte() = Nothing
            Assert.True(ExchangeCircleCrypto.TryDecodeBase64Url(devDoc.RootElement.GetProperty("circle").GetProperty("epoch2SecretB").GetString(), 32, epoch2SecretB))

            Using keyC As ExchangeDeviceKey = KeyFromHexScalar(privMap("dev-tablet-c"))
                Dim idA As String = devMap("dev-pc-a")
                Dim idB As String = devMap("dev-phone-b")
                Dim idC As String = devMap("dev-tablet-c")
                Dim idD As String = devMap("dev-removed-d")
                Dim idRogue As String = devMap("dev-rogue-server")

                Dim tie As JsonElement = rotDoc.RootElement.GetProperty("tieBreakers")(1) ' equal epoch, smaller boxHash wins
                Dim candAJson As String = tie.GetProperty("candidateA").GetProperty("box").GetRawText()
                Dim candAHash As String = tie.GetProperty("candidateA").GetProperty("boxHash").GetString()
                Dim candBHash As String = tie.GetProperty("candidateB").GetProperty("boxHash").GetString()
                Dim boxA As ExchangeSealedBox = Nothing
                Assert.True(ExchangeSealedBox.TryParse(candAJson, boxA))

                ' C locally holds epoch 2 rotation B (loser) which evicted B. Winner A evicted D (missing B!).
                Dim storeC As New ExchangeMemoryCircleStore()
                Dim stateC As ExchangeCircleState = Nothing
                Assert.True(ExchangeCircleState.TryCreate(circleId, epoch2SecretB, 2UI, candBHash, New String() {idB}, stateC))
                Using stateC
                    Assert.True(storeC.Save(stateC))
                End Using

                Dim trustC As New ExchangeMemorySealedTrustStore()
                Assert.True(trustC.Keep(idC, idA, kemMap("dev-pc-a")))
                Assert.True(trustC.Keep(idC, idD, kemMap("dev-removed-d")))

                Dim proc As New ExchangeCircleRotationProcessor()
                proc.TrustMember(idA)
                proc.TrustMember(idD)

                Dim negs As JsonElement = rotDoc.RootElement.GetProperty("negative")
                Dim removedBox As ExchangeSealedBox = Nothing
                Assert.True(ExchangeSealedBox.TryParse(negs(0).GetProperty("box").GetRawText(), removedBox))
                Dim nonMemberBox As ExchangeSealedBox = Nothing
                Assert.True(ExchangeSealedBox.TryParse(negs(1).GetProperty("box").GetRawText(), nonMemberBox))
                Dim rollbackBox As ExchangeSealedBox = Nothing
                Assert.True(ExchangeSealedBox.TryParse(negs(2).GetProperty("box").GetRawText(), rollbackBox))

                Dim queue As New List(Of ExchangeCircleQueuedBox) From {
                    New ExchangeCircleQueuedBox(tie.GetProperty("candidateA").GetProperty("boxId").GetString(), "secret", "2", 2UI, "2026-12-26T12:00:00Z", idA, candAJson, boxA),
                    New ExchangeCircleQueuedBox(ExchangeIds.NewId(), "secret", "3", 3UI, "2026-12-26T12:00:00Z", idRogue, negs(1).GetProperty("box").GetRawText(), nonMemberBox),
                    New ExchangeCircleQueuedBox(ExchangeIds.NewId(), "secret", "1", 1UI, "2026-12-26T12:00:00Z", idA, negs(2).GetProperty("box").GetRawText(), rollbackBox)
                }

                Dim res As ExchangeCirclePickupResult = Await proc.ProcessPendingBoxesAsync(
                    queue, Nothing, storeC, trustC, idC, keyC, ScopeBytes, DateTimeOffset.UtcNow, Nothing, CancellationToken.None)

                Assert.True(res.StateChanged)
                Assert.True(res.FollowUpRotationTriggered) ' B was locally evicted, absent from winner A
                Assert.Contains(tie.GetProperty("candidateA").GetProperty("boxId").GetString(), res.AckedBoxIds)
                Assert.True(res.Decisions.Any(Function(d) d.Kind = ExchangeCircleBoxDecisionKind.TieBreakAdopted))
                Assert.True(res.Decisions.Any(Function(d) d.Kind = ExchangeCircleBoxDecisionKind.UntrustedSender))
                Assert.True(res.Decisions.Any(Function(d) d.Kind = ExchangeCircleBoxDecisionKind.AntiRollback))

                ' Evicted union preserved: both B and D are evicted!
                Dim afterState As ExchangeCircleState = Nothing
                Assert.True(storeC.TryLoad(afterState))
                Using afterState
                    Assert.Equal(candAHash, afterState.EpochBoxHash)
                    Assert.Contains(idB, afterState.RemovedDeviceIds)
                    Assert.Contains(idD, afterState.RemovedDeviceIds)
                End Using

                ' Now D (removed) sends an epoch 3 box -> must be rejected as SenderRemoved.
                Dim removedRes As ExchangeCirclePickupResult = Await proc.ProcessPendingBoxesAsync(
                    New ExchangeCircleQueuedBox() {New ExchangeCircleQueuedBox(ExchangeIds.NewId(), "secret", "3", 3UI, "2026-12-26T12:01:00Z", idD, negs(0).GetProperty("box").GetRawText(), removedBox)},
                    Nothing, storeC, trustC, idC, keyC, ScopeBytes, DateTimeOffset.UtcNow, Nothing, CancellationToken.None)
                Assert.False(removedRes.StateChanged)
                Assert.Equal(ExchangeCircleBoxDecisionKind.SenderRemoved, removedRes.Decisions.Single().Kind)
                Assert.Empty(removedRes.AckedBoxIds)

                ' Verify bounded reject set never exceeds MaxRejectedBoxIds (512).
                Dim flood As New List(Of ExchangeCircleQueuedBox)()
                For i As Integer = 0 To ExchangeCircleRotationProcessor.MaxRejectedBoxIds + 20
                    flood.Add(New ExchangeCircleQueuedBox(ExchangeIds.NewId(), "secret", "99", 99UI, "2026-12-26T12:01:00Z", idRogue, negs(1).GetProperty("box").GetRawText(), nonMemberBox))
                Next
                Await proc.ProcessPendingBoxesAsync(flood, Nothing, storeC, trustC, idC, keyC, ScopeBytes, DateTimeOffset.UtcNow, Nothing, CancellationToken.None)
                Assert.Equal(ExchangeCircleRotationProcessor.MaxRejectedBoxIds, proc.RejectedCount)
            End Using
        End Using
    End Function

    <Fact>
    Public Async Function Losing_equal_epoch_box_is_acked_without_replacing_local_state() As Task
        Using keyA As ExchangeDeviceKey = ExchangeDeviceKey.Generate(),
              keyC As ExchangeDeviceKey = ExchangeDeviceKey.Generate()
            Dim idA As String = ExchangeIds.NewId()
            Dim idC As String = ExchangeIds.NewId()
            Dim storeC As New ExchangeMemoryCircleStore()
            Dim trustC As New ExchangeMemorySealedTrustStore()
            Assert.True(trustC.Keep(idC, idA, keyA.Kem))
            Dim proc As New ExchangeCircleRotationProcessor()
            proc.TrustMember(idA)

            ' Local state has minimum possible 64-hex hash "0000...0000" so any candidate loses.
            Dim zeroHash As String = New String("0"c, 64)
            Dim localSecret(31) As Byte
            localSecret(0) = &H11
            Dim stateC As ExchangeCircleState = Nothing
            Assert.True(ExchangeCircleState.TryCreate("24Ns3GBEVMb94CSQCJMrog", localSecret, 2UI, zeroHash, Nothing, stateC))
            Using stateC
                Assert.True(storeC.Save(stateC))
            End Using

            Dim candSecret(31) As Byte
            candSecret(0) = &H22
            Dim sealedBox As ExchangeCircleBoxSealResult = Nothing
            Using payload As New ExchangeCircleSecretPayload(1, "24Ns3GBEVMb94CSQCJMrog", 2UI, 1UI, candSecret, Array.Empty(Of String)(), "2026-12-26T12:00:00Z")
                sealedBox = ExchangeCircleBoxes.SealSecretBox(payload, idA, keyA, New ExchangeSealedRecipient() {New ExchangeSealedRecipient(idC, keyC.Kem)})
            End Using
            Assert.True(sealedBox.Succeeded)
            Dim boxId As String = ExchangeIds.NewId()
            Dim res As ExchangeCirclePickupResult = Await proc.ProcessPendingBoxesAsync(
                New ExchangeCircleQueuedBox() {New ExchangeCircleQueuedBox(boxId, "secret", "2", 2UI, "2026-12-26T12:00:00Z", idA, sealedBox.Box.ToJson(), sealedBox.Box)},
                Nothing, storeC, trustC, idC, keyC, ScopeBytes, DateTimeOffset.UtcNow, Nothing, CancellationToken.None)

            Assert.False(res.StateChanged)
            Assert.Contains(boxId, res.AckedBoxIds)
            Assert.Equal(ExchangeCircleBoxDecisionKind.KeptLocalAcked, res.Decisions.Single().Kind)
        End Using
    End Function

    <Fact>
    Public Async Function Offline_member_at_epoch_1_adopts_epoch_2_secret_box_and_evicts_target() As Task
        Using keyA As ExchangeDeviceKey = ExchangeDeviceKey.Generate(),
              keyC As ExchangeDeviceKey = ExchangeDeviceKey.Generate()
            Dim idA As String = ExchangeIds.NewId()
            Dim idC As String = ExchangeIds.NewId()
            Dim idRemoved As String = ExchangeIds.NewId()
            Dim circleId As String = "24Ns3GBEVMb94CSQCJMrog"

            Dim secret1(31) As Byte : secret1(0) = &H10
            Dim secret2(31) As Byte : secret2(0) = &H20

            Dim storeC As New ExchangeMemoryCircleStore()
            Dim state1 As ExchangeCircleState = Nothing
            Assert.True(ExchangeCircleState.TryCreate(circleId, secret1, 1UI, "", Nothing, state1))
            Using state1
                Assert.True(storeC.Save(state1))
            End Using

            Dim trustC As New ExchangeMemorySealedTrustStore()
            Assert.True(trustC.Keep(idC, idA, keyA.Kem))
            Dim proc As New ExchangeCircleRotationProcessor()
            proc.TrustMember(idA)
            proc.TrustMember(idRemoved)

            Dim sealedBox As ExchangeCircleBoxSealResult = Nothing
            Using payload As New ExchangeCircleSecretPayload(1, circleId, 2UI, 1UI, secret2, New String() {idRemoved}, "2026-12-26T12:00:00Z")
                sealedBox = ExchangeCircleBoxes.SealSecretBox(payload, idA, keyA, New ExchangeSealedRecipient() {New ExchangeSealedRecipient(idC, keyC.Kem)})
            End Using
            Assert.True(sealedBox.Succeeded)

            Dim boxId As String = ExchangeIds.NewId()
            Dim res As ExchangeCirclePickupResult = Await proc.ProcessPendingBoxesAsync(
                New ExchangeCircleQueuedBox() {New ExchangeCircleQueuedBox(boxId, "secret", "2", 2UI, "2026-12-26T12:00:00Z", idA, sealedBox.Box.ToJson(), sealedBox.Box)},
                Nothing, storeC, trustC, idC, keyC, ScopeBytes, DateTimeOffset.UtcNow, Nothing, CancellationToken.None)

            Assert.True(res.StateChanged)
            Assert.False(res.FollowUpRotationTriggered)
            Assert.Contains(boxId, res.AckedBoxIds)
            Assert.Equal(ExchangeCircleBoxDecisionKind.Adopted, res.Decisions.Single().Kind)
            Assert.False(proc.IsTrustedMember(idRemoved))

            Dim adopted As ExchangeCircleState = Nothing
            Assert.True(storeC.TryLoad(adopted))
            Using adopted
                Assert.Equal(2UI, adopted.Epoch)
                Assert.Equal(sealedBox.BoxHashHex, adopted.EpochBoxHash)
                Assert.Contains(idRemoved, adopted.RemovedDeviceIds)
                Dim gotSecret As Byte() = adopted.CopySecret()
                Assert.Equal(secret2, gotSecret)
            End Using
        End Using
    End Function

    <Fact>
    Public Async Function Offline_member_accepts_epoch_2_from_persisted_trusted_sender_whose_directory_is_already_at_epoch_2() As Task
        Using keyA As ExchangeDeviceKey = ExchangeDeviceKey.Generate(),
              keyB As ExchangeDeviceKey = ExchangeDeviceKey.Generate(),
              keyC As ExchangeDeviceKey = ExchangeDeviceKey.Generate(),
              keyD As ExchangeDeviceKey = ExchangeDeviceKey.Generate()
            Dim idA As String = ExchangeIds.NewId()
            Dim idB As String = ExchangeIds.NewId()
            Dim idC As String = ExchangeIds.NewId()
            Dim idD As String = ExchangeIds.NewId()
            Dim circleId As String = "24Ns3GBEVMb94CSQCJMrog"
            Dim circleIdRaw As Byte() = Nothing
            Assert.True(ExchangeCircleCrypto.TryDecodeBase64Url(circleId, 16, circleIdRaw))
            Dim secret1(31) As Byte : secret1(0) = &H11
            Dim secret2(31) As Byte : secret2(0) = &H22

            For Each includePrevProof As Boolean In {True, False}
                Dim storeC As New ExchangeMemoryCircleStore()
                Dim stateC1 As ExchangeCircleState = Nothing
                Assert.True(ExchangeCircleState.TryCreate(circleId, secret1, 1UI, "", Nothing, stateC1, New String() {idA, idB, idD}))
                Using stateC1
                    Assert.True(storeC.Save(stateC1))
                End Using

                Dim stateA2 As ExchangeCircleState = Nothing
                Assert.True(ExchangeCircleState.TryCreate(circleId, secret2, 2UI, "", New String() {idD}, stateA2))
                Dim recA2 As ExchangeCircleRecord = ExchangeCircleCrypto.BuildCircleRecord(stateA2, ScopeBytes, idA, keyA.Kem)
                stateA2.Dispose()

                Dim devA2 As String = "{""deviceId"":""" & idA & """,""deviceName"":""A"",""product"":""fms-windows"",""presence"":""online"",""capabilities"":[""e2e-v1"",""circle-v1""],""e2eKey"":{""v"":1,""kem"":""" & keyA.Kem & """},""circle"":" & recA2.ToJson() & "}"
                Dim fake As New CircleLoopbackTransport({"directory", "sealed", "circle"}, "exchange.example.test:8443", Function(e) Nothing)
                Dim sessionC As New ExchangeControlSession(New ExchangeControlOptions With {
                    .Server = New ExchangeServerAddress("exchange.example.test", 8443),
                    .Credentials = New ExchangeDeviceCredentials(idC, New String("C"c, 43)),
                    .Transport = fake,
                    .OwnKem = keyC.Kem,
                    .Login = "alice",
                    .KeepaliveUnitMs = 200
                }, Nothing)
                Using cts As New CancellationTokenSource(5000)
                    Dim runTask As Task = sessionC.RunAsync(cts.Token)
                    Dim deadline As Long = Environment.TickCount64 + 2000
                    While (sessionC.State <> ExchangeAgentState.Online OrElse Not sessionC.Model.HasSnapshot) AndAlso Environment.TickCount64 < deadline
                        Await Task.Delay(15)
                    End While
                    Dim dir As New ExchangeEnvelope(ExchangeEnvelopeTypes.Directory)
                    dir.SetNumber("revision", 2).SetRecords("devices", New String() {devA2})
                    sessionC.Model.ApplyDirectory(dir)

                    Dim trustC As New ExchangeMemorySealedTrustStore()
                    Assert.True(trustC.Keep(idC, idA, keyA.Kem))
                    ' Fresh processor simulating restart: relies solely on persisted TrustedMemberIds in storeC + trustC.
                    Dim procC As New ExchangeCircleRotationProcessor()

                    Dim proof As String = ""
                    If includePrevProof Then
                        proof = ExchangeCircleCrypto.EncodeBase64Url(
                            ExchangeCircleCrypto.ComputeRotationPrevProof(secret1, circleIdRaw, 1UI, 2UI, idA, keyA.PublicKey, secret2, New String() {idD}))
                    End If
                    Dim sealed As ExchangeCircleBoxSealResult = Nothing
                    Using payload As New ExchangeCircleSecretPayload(1, circleId, 2UI, 1UI, secret2, New String() {idD}, "2026-12-29T01:00:00Z", proof)
                        sealed = ExchangeCircleBoxes.SealSecretBox(payload, idA, keyA, New ExchangeSealedRecipient() {New ExchangeSealedRecipient(idC, keyC.Kem)})
                    End Using
                    Assert.True(sealed.Succeeded)

                    Dim boxId As String = ExchangeIds.NewId()
                    Dim res As ExchangeCirclePickupResult = Await procC.ProcessPendingBoxesAsync(
                        New ExchangeCircleQueuedBox() {New ExchangeCircleQueuedBox(boxId, "secret", "2", 2UI, "2026-12-29T01:00:00Z", idA, sealed.Box.ToJson(), sealed.Box)},
                        sessionC, storeC, trustC, idC, keyC, ScopeBytes, DateTimeOffset.UtcNow, Nothing, cts.Token)

                    Assert.True(res.StateChanged)
                    Assert.Equal(ExchangeCircleBoxDecisionKind.Adopted, res.Decisions.Single().Kind)
                    Assert.Contains(boxId, res.AckedBoxIds)

                    Dim afterC As ExchangeCircleState = Nothing
                    Assert.True(storeC.TryLoad(afterC))
                    Using afterC
                        Assert.Equal(2UI, afterC.Epoch)
                        Assert.Contains(idA, afterC.TrustedMemberIds)
                        Assert.DoesNotContain(idD, afterC.TrustedMemberIds)
                        Assert.Contains(idD, afterC.RemovedDeviceIds)
                        Assert.Equal(1UI, afterC.PrevEpoch)
                        Assert.Equal(secret1, afterC.CopyPrevSecret())
                    End Using

                    cts.Cancel()
                    Await Task.WhenAny(runTask, Task.Delay(1000))
                End Using
            Next
        End Using
    End Function

    <Fact>
    Public Async Function Two_consecutive_removals_keep_offline_member_in_recipients_and_catch_up_1_to_2_to_3() As Task
        Using keyA As ExchangeDeviceKey = ExchangeDeviceKey.Generate(),
              keyB As ExchangeDeviceKey = ExchangeDeviceKey.Generate(),
              keyC As ExchangeDeviceKey = ExchangeDeviceKey.Generate(),
              keyD As ExchangeDeviceKey = ExchangeDeviceKey.Generate()
            Dim idA As String = ExchangeIds.NewId()
            Dim idB As String = ExchangeIds.NewId()
            Dim idC As String = ExchangeIds.NewId()
            Dim idD As String = ExchangeIds.NewId()

            Dim storeA As New ExchangeMemoryCircleStore()
            Dim trustA As New ExchangeMemorySealedTrustStore()
            Dim stateA1 As ExchangeCircleState = Nothing
            Dim recA1 As ExchangeCircleRecord = Nothing
            Assert.True(ExchangeCircleBootstrap.CreateInitialCircle(storeA, ScopeBytes, idA, keyA.Kem, stateA1, recA1))
            Assert.True(trustA.Keep(idA, idB, keyB.Kem))
            Assert.True(trustA.Keep(idA, idC, keyC.Kem))
            Assert.True(trustA.Keep(idA, idD, keyD.Kem))

            Dim secret1 As Byte() = stateA1.CopySecret()
            Dim circleId As String = stateA1.CircleId
            Dim circleIdRaw As Byte() = Nothing
            Assert.True(ExchangeCircleCrypto.TryDecodeBase64Url(circleId, 16, circleIdRaw))

            Dim recB1 As ExchangeCircleRecord = ExchangeCircleCrypto.BuildCircleRecord(stateA1, ScopeBytes, idB, keyB.Kem)
            Dim recC1 As ExchangeCircleRecord = ExchangeCircleCrypto.BuildCircleRecord(stateA1, ScopeBytes, idC, keyC.Kem)
            Dim recD1 As ExchangeCircleRecord = ExchangeCircleCrypto.BuildCircleRecord(stateA1, ScopeBytes, idD, keyD.Kem)
            Dim devA1 As String = "{""deviceId"":""" & idA & """,""deviceName"":""A"",""product"":""fms-windows"",""presence"":""online"",""capabilities"":[""e2e-v1"",""circle-v1""],""e2eKey"":{""v"":1,""kem"":""" & keyA.Kem & """},""circle"":" & recA1.ToJson() & "}"
            Dim devB1 As String = "{""deviceId"":""" & idB & """,""deviceName"":""B"",""product"":""fms-windows"",""presence"":""online"",""capabilities"":[""e2e-v1"",""circle-v1""],""e2eKey"":{""v"":1,""kem"":""" & keyB.Kem & """},""circle"":" & recB1.ToJson() & "}"
            Dim devC1 As String = "{""deviceId"":""" & idC & """,""deviceName"":""C"",""product"":""fms-windows"",""presence"":""offline"",""capabilities"":[""e2e-v1"",""circle-v1""],""e2eKey"":{""v"":1,""kem"":""" & keyC.Kem & """},""circle"":" & recC1.ToJson() & "}"
            Dim devD1 As String = "{""deviceId"":""" & idD & """,""deviceName"":""D"",""product"":""fms-windows"",""presence"":""online"",""capabilities"":[""e2e-v1"",""circle-v1""],""e2eKey"":{""v"":1,""kem"":""" & keyD.Kem & """},""circle"":" & recD1.ToJson() & "}"

            Dim sentBoxes As New List(Of (BoxId As String, Epoch As UInteger, ToIds As List(Of String), BoxJson As String))()
            Dim fake As New CircleLoopbackTransport(
                {"directory", "sealed", "circle"}, "exchange.example.test:8443",
                Function(env)
                    If env.Is(ExchangeEnvelopeTypes.CircleBoxPut) Then
                        Dim bId As String = env.Text("boxId")
                        Dim ep As UInteger = CUInt(env.Number("epoch"))
                        Dim tos As New List(Of String)(env.TextList("toDeviceIds"))
                        Dim bJson As String = env.Record("box")
                        SyncLock sentBoxes : sentBoxes.Add((bId, ep, tos, bJson)) : End SyncLock
                        Return New ExchangeEnvelope(ExchangeEnvelopeTypes.CircleOk).SetText("boxId", bId)
                    ElseIf env.Is(ExchangeEnvelopeTypes.CircleRecordPut) Then
                        Return New ExchangeEnvelope(ExchangeEnvelopeTypes.CircleOk)
                    End If
                    Return Nothing
                End Function)

            Dim sessionA As New ExchangeControlSession(New ExchangeControlOptions With {
                .Server = New ExchangeServerAddress("exchange.example.test", 8443),
                .Credentials = New ExchangeDeviceCredentials(idA, New String("A"c, 43)),
                .Transport = fake,
                .OwnKem = keyA.Kem,
                .Login = "alice",
                .KeepaliveUnitMs = 200
            }, Nothing)

            Using stateA1
                Using cts As New CancellationTokenSource(5000)
                    Dim runTask As Task = sessionA.RunAsync(cts.Token)
                    Dim deadline As Long = Environment.TickCount64 + 2000
                    While (sessionA.State <> ExchangeAgentState.Online OrElse Not sessionA.Model.HasSnapshot) AndAlso Environment.TickCount64 < deadline
                        Await Task.Delay(15)
                    End While
                    Dim dir As New ExchangeEnvelope(ExchangeEnvelopeTypes.Directory)
                    dir.SetNumber("revision", 2).SetRecords("devices", New String() {devA1, devB1, devC1, devD1})
                    sessionA.Model.ApplyDirectory(dir)

                    ' Removal 1: remove D -> epoch 2 addressed to {B, C} with valid prevProof under secret1.
                    Dim r1 As ExchangeCircleRotationResult = Await ExchangeCircleRotation.RemoveMemberAsync(
                        sessionA, storeA, trustA, idA, keyA, ScopeBytes, idD, DateTimeOffset.UtcNow, Nothing, cts.Token)
                    Assert.True(r1.Succeeded)
                    Assert.Equal(2UI, r1.NewEpoch)
                    Assert.Single(sentBoxes)
                    Assert.Contains(idB, sentBoxes(0).ToIds)
                    Assert.Contains(idC, sentBoxes(0).ToIds)

                    ' Removal 2: remove B while C is STILL offline at epoch 1 -> epoch 3 STILL addresses C!
                    Dim r2 As ExchangeCircleRotationResult = Await ExchangeCircleRotation.RemoveMemberAsync(
                        sessionA, storeA, trustA, idA, keyA, ScopeBytes, idB, DateTimeOffset.UtcNow, Nothing, cts.Token)
                    Assert.True(r2.Succeeded)
                    Assert.Equal(3UI, r2.NewEpoch)
                    Assert.Equal(2, sentBoxes.Count)
                    Assert.Equal(New String() {idC}, sentBoxes(1).ToIds.ToArray())

                    ' Verify epoch 2 box carries valid prevProof under secret1.
                    Dim box2 As ExchangeSealedBox = Nothing
                    Assert.True(ExchangeSealedBox.TryParse(sentBoxes(0).BoxJson, box2))
                    Using open2 As ExchangeCircleSecretOpenResult = ExchangeCircleBoxes.OpenSecretBox(
                        box2, idC, keyC, 2UI, circleId, Function(id) If(id = idA, keyA.Kem, Nothing))
                        Assert.True(open2.Succeeded)
                        Assert.NotEmpty(open2.Payload.PrevProof)
                        Assert.True(ExchangeCircleCrypto.VerifyRotationPrevProof(
                            secret1, circleIdRaw, 1UI, 2UI, idA, keyA.PublicKey,
                            open2.Payload.CopyCircleSecret(), open2.Payload.RemovedDeviceIds, open2.Payload.PrevProof))
                    End Using

                    Dim box3 As ExchangeSealedBox = Nothing
                    Assert.True(ExchangeSealedBox.TryParse(sentBoxes(1).BoxJson, box3))

                    ' C catches up sequentially 1 -> 2 -> 3.
                    Dim storeCSeq As New ExchangeMemoryCircleStore()
                    Dim stateC1 As ExchangeCircleState = Nothing
                    Assert.True(ExchangeCircleState.TryCreate(circleId, secret1, 1UI, "", Nothing, stateC1, New String() {idA, idB, idD}))
                    Using stateC1 : Assert.True(storeCSeq.Save(stateC1)) : End Using
                    Dim trustC As New ExchangeMemorySealedTrustStore()
                    Assert.True(trustC.Keep(idC, idA, keyA.Kem))
                    Dim procSeq As New ExchangeCircleRotationProcessor()
                    Dim resSeq As ExchangeCirclePickupResult = Await procSeq.ProcessPendingBoxesAsync(
                        New ExchangeCircleQueuedBox() {
                            New ExchangeCircleQueuedBox(sentBoxes(1).BoxId, "secret", "3", 3UI, "2026-12-29T01:15:00Z", idA, sentBoxes(1).BoxJson, box3),
                            New ExchangeCircleQueuedBox(sentBoxes(0).BoxId, "secret", "2", 2UI, "2026-12-29T01:10:00Z", idA, sentBoxes(0).BoxJson, box2)
                        }, Nothing, storeCSeq, trustC, idC, keyC, ScopeBytes, DateTimeOffset.UtcNow, Nothing, cts.Token)
                    Assert.True(resSeq.StateChanged)
                    Dim afterSeq As ExchangeCircleState = Nothing
                    Assert.True(storeCSeq.TryLoad(afterSeq))
                    Using afterSeq
                        Assert.Equal(3UI, afterSeq.Epoch)
                        Assert.Contains(idD, afterSeq.RemovedDeviceIds)
                        Assert.Contains(idB, afterSeq.RemovedDeviceIds)
                    End Using

                    ' Direct jump 1 -> 3 if epoch 2 expired.
                    Dim storeCJump As New ExchangeMemoryCircleStore()
                    Dim stateCJ As ExchangeCircleState = Nothing
                    Assert.True(ExchangeCircleState.TryCreate(circleId, secret1, 1UI, "", Nothing, stateCJ, New String() {idA, idB, idD}))
                    Using stateCJ : Assert.True(storeCJump.Save(stateCJ)) : End Using
                    Dim procJump As New ExchangeCircleRotationProcessor()
                    Dim resJump As ExchangeCirclePickupResult = Await procJump.ProcessPendingBoxesAsync(
                        New ExchangeCircleQueuedBox() {New ExchangeCircleQueuedBox(sentBoxes(1).BoxId, "secret", "3", 3UI, "2026-12-29T01:15:00Z", idA, sentBoxes(1).BoxJson, box3)},
                        Nothing, storeCJump, trustC, idC, keyC, ScopeBytes, DateTimeOffset.UtcNow, Nothing, cts.Token)
                    Assert.True(resJump.StateChanged)
                    Dim afterJump As ExchangeCircleState = Nothing
                    Assert.True(storeCJump.TryLoad(afterJump))
                    Using afterJump
                        Assert.Equal(3UI, afterJump.Epoch)
                        Assert.Contains(idB, afterJump.RemovedDeviceIds)
                    End Using

                    cts.Cancel()
                    Await Task.WhenAny(runTask, Task.Delay(1000))
                End Using
            End Using
        End Using
    End Function

    <Fact>
    Public Async Function Unknown_remover_accepted_via_prev_proof_and_rejects_forged_removed_and_key_changed() As Task
        Using keyA As ExchangeDeviceKey = ExchangeDeviceKey.Generate(),
              keyC As ExchangeDeviceKey = ExchangeDeviceKey.Generate(),
              keyR As ExchangeDeviceKey = ExchangeDeviceKey.Generate(),
              keyD As ExchangeDeviceKey = ExchangeDeviceKey.Generate(),
              keyEvil As ExchangeDeviceKey = ExchangeDeviceKey.Generate()
            Dim idA As String = ExchangeIds.NewId()
            Dim idC As String = ExchangeIds.NewId()
            Dim idR As String = ExchangeIds.NewId()
            Dim idD As String = ExchangeIds.NewId()
            Dim idEvil As String = ExchangeIds.NewId()
            Dim circleId As String = "24Ns3GBEVMb94CSQCJMrog"
            Dim circleIdRaw As Byte() = Nothing
            Assert.True(ExchangeCircleCrypto.TryDecodeBase64Url(circleId, 16, circleIdRaw))
            Dim secret1(31) As Byte : secret1(0) = &H10
            Dim secret2(31) As Byte : secret2(0) = &H20
            Dim secret3(31) As Byte : secret3(0) = &H30

            ' Valid intro box from unknown remover R (epoch 1 -> 2)
            Dim proofR2 As String = ExchangeCircleCrypto.EncodeBase64Url(
                ExchangeCircleCrypto.ComputeRotationPrevProof(secret1, circleIdRaw, 1UI, 2UI, idR, keyR.PublicKey, secret2, New String() {idD}))
            Dim boxR2 As ExchangeCircleBoxSealResult = Nothing
            Using p As New ExchangeCircleSecretPayload(1, circleId, 2UI, 1UI, secret2, New String() {idD}, "2026-12-29T01:20:00Z", proofR2)
                boxR2 = ExchangeCircleBoxes.SealSecretBox(p, idR, keyR, New ExchangeSealedRecipient() {New ExchangeSealedRecipient(idC, keyC.Kem)})
            End Using
            Assert.True(boxR2.Succeeded)

            ' Chained second box from R (epoch 2 -> 3, no prevProof needed since R is now pinned)
            Dim boxR3 As ExchangeCircleBoxSealResult = Nothing
            Using p As New ExchangeCircleSecretPayload(1, circleId, 3UI, 2UI, secret3, Array.Empty(Of String)(), "2026-12-29T01:25:00Z")
                boxR3 = ExchangeCircleBoxes.SealSecretBox(p, idR, keyR, New ExchangeSealedRecipient() {New ExchangeSealedRecipient(idC, keyC.Kem)})
            End Using
            Assert.True(boxR3.Succeeded)

            Dim storeC As New ExchangeMemoryCircleStore()
            Dim stateC1 As ExchangeCircleState = Nothing
            Assert.True(ExchangeCircleState.TryCreate(circleId, secret1, 1UI, "", Nothing, stateC1, New String() {idA}))
            Using stateC1 : Assert.True(storeC.Save(stateC1)) : End Using
            Dim trustC As New ExchangeMemorySealedTrustStore()
            Assert.True(trustC.Keep(idC, idA, keyA.Kem))
            Dim proc As New ExchangeCircleRotationProcessor()

            Dim bR2Id As String = ExchangeIds.NewId()
            Dim resR2 As ExchangeCirclePickupResult = Await proc.ProcessPendingBoxesAsync(
                New ExchangeCircleQueuedBox() {New ExchangeCircleQueuedBox(bR2Id, "secret", "2", 2UI, "2026-12-29T01:20:00Z", idR, boxR2.Box.ToJson(), boxR2.Box)},
                Nothing, storeC, trustC, idC, keyC, ScopeBytes, DateTimeOffset.UtcNow, Nothing, CancellationToken.None)
            Assert.True(resR2.StateChanged)
            Assert.Equal(ExchangeCircleBoxDecisionKind.Adopted, resR2.Decisions.Single().Kind)
            Assert.Equal(keyR.Kem, trustC.TryGet(idC, idR))

            Dim bR3Id As String = ExchangeIds.NewId()
            Dim resR3 As ExchangeCirclePickupResult = Await proc.ProcessPendingBoxesAsync(
                New ExchangeCircleQueuedBox() {New ExchangeCircleQueuedBox(bR3Id, "secret", "3", 3UI, "2026-12-29T01:25:00Z", idR, boxR3.Box.ToJson(), boxR3.Box)},
                Nothing, storeC, trustC, idC, keyC, ScopeBytes, DateTimeOffset.UtcNow, Nothing, CancellationToken.None)
            Assert.True(resR3.StateChanged)
            Dim afterC As ExchangeCircleState = Nothing
            Assert.True(storeC.TryLoad(afterC))
            Using afterC
                Assert.Equal(3UI, afterC.Epoch)
                Assert.Contains(idR, afterC.TrustedMemberIds)
            End Using

            ' Negative cases on a fresh C at epoch 1 with D removed and A pinned.
            Dim storeNeg As New ExchangeMemoryCircleStore()
            Dim stateNeg As ExchangeCircleState = Nothing
            Assert.True(ExchangeCircleState.TryCreate(circleId, secret1, 1UI, "", New String() {idD}, stateNeg, New String() {idA}))
            Using stateNeg : Assert.True(storeNeg.Save(stateNeg)) : End Using
            Dim trustNeg As New ExchangeMemorySealedTrustStore()
            Assert.True(trustNeg.Keep(idC, idA, keyA.Kem))
            Dim procNeg As New ExchangeCircleRotationProcessor()

            ' Forged prevProof
            Dim badProofRaw As Byte() = ExchangeCircleCrypto.ComputeRotationPrevProof(secret1, circleIdRaw, 1UI, 2UI, idEvil, keyEvil.PublicKey, secret2, Array.Empty(Of String)())
            badProofRaw(0) = CByte(badProofRaw(0) Xor 1)
            Dim boxForged As ExchangeCircleBoxSealResult = Nothing
            Using p As New ExchangeCircleSecretPayload(1, circleId, 2UI, 1UI, secret2, Array.Empty(Of String)(), "2026-12-29T01:20:00Z", ExchangeCircleCrypto.EncodeBase64Url(badProofRaw))
                boxForged = ExchangeCircleBoxes.SealSecretBox(p, idEvil, keyEvil, New ExchangeSealedRecipient() {New ExchangeSealedRecipient(idC, keyC.Kem)})
            End Using
            Dim forgedId As String = ExchangeIds.NewId()
            Dim resForged As ExchangeCirclePickupResult = Await procNeg.ProcessPendingBoxesAsync(
                New ExchangeCircleQueuedBox() {New ExchangeCircleQueuedBox(forgedId, "secret", "2", 2UI, "2026-12-29T01:20:00Z", idEvil, boxForged.Box.ToJson(), boxForged.Box)},
                Nothing, storeNeg, trustNeg, idC, keyC, ScopeBytes, DateTimeOffset.UtcNow, Nothing, CancellationToken.None)
            Assert.False(resForged.StateChanged)
            Assert.Equal(ExchangeCircleBoxDecisionKind.SealedFailed, resForged.Decisions.Single().Kind)
            Assert.True(procNeg.IsRejected(forgedId))
            Assert.Equal("", trustNeg.TryGet(idC, idEvil))

            ' Removed sender with valid prevProof
            Dim proofD As String = ExchangeCircleCrypto.EncodeBase64Url(
                ExchangeCircleCrypto.ComputeRotationPrevProof(secret1, circleIdRaw, 1UI, 2UI, idD, keyD.PublicKey, secret2, Array.Empty(Of String)()))
            Dim boxD As ExchangeCircleBoxSealResult = Nothing
            Using p As New ExchangeCircleSecretPayload(1, circleId, 2UI, 1UI, secret2, Array.Empty(Of String)(), "2026-12-29T01:20:00Z", proofD)
                boxD = ExchangeCircleBoxes.SealSecretBox(p, idD, keyD, New ExchangeSealedRecipient() {New ExchangeSealedRecipient(idC, keyC.Kem)})
            End Using
            Dim dId As String = ExchangeIds.NewId()
            Dim resD As ExchangeCirclePickupResult = Await procNeg.ProcessPendingBoxesAsync(
                New ExchangeCircleQueuedBox() {New ExchangeCircleQueuedBox(dId, "secret", "2", 2UI, "2026-12-29T01:20:00Z", idD, boxD.Box.ToJson(), boxD.Box)},
                Nothing, storeNeg, trustNeg, idC, keyC, ScopeBytes, DateTimeOffset.UtcNow, Nothing, CancellationToken.None)
            Assert.False(resD.StateChanged)
            Assert.Equal(ExchangeCircleBoxDecisionKind.SenderRemoved, resD.Decisions.Single().Kind)
            Assert.True(procNeg.IsRejected(dId))

            ' KeyChanged sender claiming pinned idA with valid prevProof
            Dim proofKC As String = ExchangeCircleCrypto.EncodeBase64Url(
                ExchangeCircleCrypto.ComputeRotationPrevProof(secret1, circleIdRaw, 1UI, 2UI, idA, keyEvil.PublicKey, secret2, Array.Empty(Of String)()))
            Dim boxKC As ExchangeCircleBoxSealResult = Nothing
            Using p As New ExchangeCircleSecretPayload(1, circleId, 2UI, 1UI, secret2, Array.Empty(Of String)(), "2026-12-29T01:20:00Z", proofKC)
                boxKC = ExchangeCircleBoxes.SealSecretBox(p, idA, keyEvil, New ExchangeSealedRecipient() {New ExchangeSealedRecipient(idC, keyC.Kem)})
            End Using
            Dim kcId As String = ExchangeIds.NewId()
            Dim resKC As ExchangeCirclePickupResult = Await procNeg.ProcessPendingBoxesAsync(
                New ExchangeCircleQueuedBox() {New ExchangeCircleQueuedBox(kcId, "secret", "2", 2UI, "2026-12-29T01:20:00Z", idA, boxKC.Box.ToJson(), boxKC.Box)},
                Nothing, storeNeg, trustNeg, idC, keyC, ScopeBytes, DateTimeOffset.UtcNow, Nothing, CancellationToken.None)
            Assert.False(resKC.StateChanged)
            Assert.Equal(ExchangeCircleBoxDecisionKind.KeyChanged, resKC.Decisions.Single().Kind)
            Assert.True(procNeg.IsRejected(kcId))

            ' Concurrent equal-epoch tie-break from unknown remover using retained (prevEpoch=1, prevCircleSecret=secret1)
            Dim storeTie As New ExchangeMemoryCircleStore()
            Dim stateTie As ExchangeCircleState = Nothing
            Assert.True(ExchangeCircleState.TryCreate(circleId, secret2, 2UI, New String("f"c, 64), Nothing, stateTie, New String() {idA}, 1UI, secret1))
            Using stateTie : Assert.True(storeTie.Save(stateTie)) : End Using
            Dim trustTie As New ExchangeMemorySealedTrustStore()
            Assert.True(trustTie.Keep(idC, idA, keyA.Kem))
            Dim procTie As New ExchangeCircleRotationProcessor()
            Dim resTie As ExchangeCirclePickupResult = Await procTie.ProcessPendingBoxesAsync(
                New ExchangeCircleQueuedBox() {New ExchangeCircleQueuedBox(ExchangeIds.NewId(), "secret", "2", 2UI, "2026-12-29T01:20:00Z", idR, boxR2.Box.ToJson(), boxR2.Box)},
                Nothing, storeTie, trustTie, idC, keyC, ScopeBytes, DateTimeOffset.UtcNow, Nothing, CancellationToken.None)
            Assert.True(resTie.StateChanged)
            Assert.Equal(ExchangeCircleBoxDecisionKind.TieBreakAdopted, resTie.Decisions.Single().Kind)
            Assert.Equal(keyR.Kem, trustTie.TryGet(idC, idR))
        End Using
    End Function

    <Fact>
    Public Async Function Retryable_untrusted_sender_without_prev_proof_not_blacklisted_and_succeeds_after_refresh() As Task
        Using keyA As ExchangeDeviceKey = ExchangeDeviceKey.Generate(),
              keyB As ExchangeDeviceKey = ExchangeDeviceKey.Generate(),
              keyC As ExchangeDeviceKey = ExchangeDeviceKey.Generate(),
              keyD As ExchangeDeviceKey = ExchangeDeviceKey.Generate()
            Dim idA As String = ExchangeIds.NewId()
            Dim idB As String = ExchangeIds.NewId()
            Dim idC As String = ExchangeIds.NewId()
            Dim idD As String = ExchangeIds.NewId()
            Dim circleId As String = "24Ns3GBEVMb94CSQCJMrog"
            Dim secret1(31) As Byte : secret1(0) = &H11
            Dim secret2(31) As Byte : secret2(0) = &H22

            Dim storeC As New ExchangeMemoryCircleStore()
            Dim stateC1 As ExchangeCircleState = Nothing
            Assert.True(ExchangeCircleState.TryCreate(circleId, secret1, 1UI, "", Nothing, stateC1, New String() {idA}))
            Dim recB1 As ExchangeCircleRecord = ExchangeCircleCrypto.BuildCircleRecord(stateC1, ScopeBytes, idB, keyB.Kem)
            Assert.True(storeC.Save(stateC1))

            Dim trustC As New ExchangeMemorySealedTrustStore()
            Assert.True(trustC.Keep(idC, idA, keyA.Kem))
            Dim proc As New ExchangeCircleRotationProcessor()

            ' Legacy box without prevProof from peer B who has not yet been refreshed.
            Dim sealedBox As ExchangeCircleBoxSealResult = Nothing
            Using p As New ExchangeCircleSecretPayload(1, circleId, 2UI, 1UI, secret2, New String() {idD}, "2026-12-29T01:30:00Z")
                sealedBox = ExchangeCircleBoxes.SealSecretBox(p, idB, keyB, New ExchangeSealedRecipient() {New ExchangeSealedRecipient(idC, keyC.Kem)})
            End Using
            Assert.True(sealedBox.Succeeded)
            Dim boxId As String = ExchangeIds.NewId()
            Dim qb As New ExchangeCircleQueuedBox(boxId, "secret", "2", 2UI, "2026-12-29T01:30:00Z", idB, sealedBox.Box.ToJson(), sealedBox.Box)

            Using stateC1
                Dim res1 As ExchangeCirclePickupResult = Await proc.ProcessPendingBoxesAsync(
                    New ExchangeCircleQueuedBox() {qb}, Nothing, storeC, trustC, idC, keyC, ScopeBytes, DateTimeOffset.UtcNow, Nothing, CancellationToken.None)
                Assert.False(res1.StateChanged)
                Assert.Equal(ExchangeCircleBoxDecisionKind.UntrustedSender, res1.Decisions.Single().Kind)
                Assert.False(proc.IsRejected(boxId))
                Assert.Empty(res1.AckedBoxIds)

                ' Directory refresh sees B at epoch 1 and persists trust.
                Dim devB As New ExchangeDeviceRecord("{}", idB, "B", "fms-windows", "1.0", "windows", Array.Empty(Of String)(), "online", "2026-12-29T01:30:00Z", {"e2e-v1", "circle-v1"}, keyB.Kem, "", recB1)
                Dim snap As New ExchangeDirectorySnapshot(2, {devB}, Array.Empty(Of ExchangeResourceRecord)(), Array.Empty(Of ExchangeBroadcastRecord)())
                proc.RefreshTrustedMembers(stateC1, ScopeBytes, snap, idC, trustC, storeC)
                Assert.Equal(keyB.Kem, trustC.TryGet(idC, idB))

                Dim res2 As ExchangeCirclePickupResult = Await proc.ProcessPendingBoxesAsync(
                    New ExchangeCircleQueuedBox() {qb}, Nothing, storeC, trustC, idC, keyC, ScopeBytes, DateTimeOffset.UtcNow, Nothing, CancellationToken.None)
                Assert.True(res2.StateChanged)
                Assert.Equal(ExchangeCircleBoxDecisionKind.Adopted, res2.Decisions.Single().Kind)
                Assert.Contains(boxId, res2.AckedBoxIds)
            End Using
        End Using
    End Function

    <Fact>
    Public Async Function Follow_up_rotation_after_lost_tie_is_skipped_when_peer_is_ahead() As Task
        Using keyA As ExchangeDeviceKey = ExchangeDeviceKey.Generate(),
              keyB As ExchangeDeviceKey = ExchangeDeviceKey.Generate(),
              keyC As ExchangeDeviceKey = ExchangeDeviceKey.Generate(),
              keyD As ExchangeDeviceKey = ExchangeDeviceKey.Generate(),
              keyP As ExchangeDeviceKey = ExchangeDeviceKey.Generate()
            Dim idA As String = ExchangeIds.NewId()
            Dim idB As String = ExchangeIds.NewId()
            Dim idC As String = ExchangeIds.NewId()
            Dim idD As String = ExchangeIds.NewId()
            Dim idP As String = ExchangeIds.NewId()
            Dim circleId As String = "24Ns3GBEVMb94CSQCJMrog"

            Dim secret2Local(31) As Byte : secret2Local(0) = &H21
            Dim secret2Winner(31) As Byte : secret2Winner(0) = &H22
            Dim secret3(31) As Byte : secret3(0) = &H33

            Dim storeC As New ExchangeMemoryCircleStore()
            Dim trustC As New ExchangeMemorySealedTrustStore()
            Assert.True(trustC.Keep(idC, idA, keyA.Kem))
            Assert.True(trustC.Keep(idC, idP, keyP.Kem))

            ' C holds local epoch 2 with max hex hash so any SHA-256 winner hash beats it; C evicted B.
            Dim stateC2 As ExchangeCircleState = Nothing
            Assert.True(ExchangeCircleState.TryCreate(circleId, secret2Local, 2UI, New String("f"c, 64), New String() {idB}, stateC2, New String() {idA, idP}))
            Assert.True(storeC.Save(stateC2))

            ' Winner epoch 2 box from A evicted D only (missing local eviction B).
            Dim winnerBox As ExchangeCircleBoxSealResult = Nothing
            Using payload As New ExchangeCircleSecretPayload(1, circleId, 2UI, 1UI, secret2Winner, New String() {idD}, "2026-12-29T02:00:00Z")
                winnerBox = ExchangeCircleBoxes.SealSecretBox(payload, idA, keyA, New ExchangeSealedRecipient() {New ExchangeSealedRecipient(idC, keyC.Kem)})
            End Using
            Assert.True(winnerBox.Succeeded)

            Dim recC2 As ExchangeCircleRecord = ExchangeCircleCrypto.BuildCircleRecord(stateC2, ScopeBytes, idC, keyC.Kem)
            Dim recA2 As ExchangeCircleRecord = Nothing
            Dim stateA2 As ExchangeCircleState = Nothing
            Assert.True(ExchangeCircleState.TryCreate(circleId, secret2Winner, 2UI, "", Nothing, stateA2))
            Using stateA2
                recA2 = ExchangeCircleCrypto.BuildCircleRecord(stateA2, ScopeBytes, idA, keyA.Kem)
            End Using
            Dim recP3 As ExchangeCircleRecord = Nothing
            Dim stateP3 As ExchangeCircleState = Nothing
            Assert.True(ExchangeCircleState.TryCreate(circleId, secret3, 3UI, "", Nothing, stateP3))
            Using stateP3
                recP3 = ExchangeCircleCrypto.BuildCircleRecord(stateP3, ScopeBytes, idP, keyP.Kem)
            End Using

            Dim devC As String = "{""deviceId"":""" & idC & """,""deviceName"":""C"",""product"":""fms-windows"",""presence"":""online"",""capabilities"":[""e2e-v1"",""circle-v1""],""e2eKey"":{""v"":1,""kem"":""" & keyC.Kem & """},""circle"":" & recC2.ToJson() & "}"
            Dim devA As String = "{""deviceId"":""" & idA & """,""deviceName"":""A"",""product"":""fms-windows"",""presence"":""online"",""capabilities"":[""e2e-v1"",""circle-v1""],""e2eKey"":{""v"":1,""kem"":""" & keyA.Kem & """},""circle"":" & recA2.ToJson() & "}"
            Dim devP As String = "{""deviceId"":""" & idP & """,""deviceName"":""P"",""product"":""fms-windows"",""presence"":""online"",""capabilities"":[""e2e-v1"",""circle-v1""],""e2eKey"":{""v"":1,""kem"":""" & keyP.Kem & """},""circle"":" & recP3.ToJson() & "}"

            Dim sentFrames As New List(Of String)()
            Dim fake As New CircleLoopbackTransport(
                welcomeFeatures:={"directory", "sealed", "circle"},
                welcomeEndpoint:="exchange.example.test:8443",
                onFrame:=Function(env)
                             SyncLock sentFrames : sentFrames.Add(env.Type) : End SyncLock
                             If env.Is(ExchangeEnvelopeTypes.CircleBoxPut) OrElse env.Is(ExchangeEnvelopeTypes.CircleBoxAck) Then
                                 Return New ExchangeEnvelope(ExchangeEnvelopeTypes.CircleOk).SetText("boxId", env.Text("boxId"))
                             ElseIf env.Is(ExchangeEnvelopeTypes.CircleRecordPut) Then
                                 Return New ExchangeEnvelope(ExchangeEnvelopeTypes.CircleOk)
                             End If
                             Return Nothing
                         End Function)

            Dim sessionC As New ExchangeControlSession(New ExchangeControlOptions With {
                .Server = New ExchangeServerAddress("exchange.example.test", 8443),
                .Credentials = New ExchangeDeviceCredentials(idC, New String("C"c, 43)),
                .Transport = fake,
                .OwnKem = keyC.Kem,
                .Login = "alice",
                .KeepaliveUnitMs = 200
            }, Nothing)

            Using stateC2
                Using cts As New CancellationTokenSource(5000)
                    Dim runTask As Task = sessionC.RunAsync(cts.Token)
                    Dim deadline As Long = Environment.TickCount64 + 2000
                    While (sessionC.State <> ExchangeAgentState.Online OrElse Not sessionC.Model.HasSnapshot) AndAlso Environment.TickCount64 < deadline
                        Await Task.Delay(15)
                    End While
                    Assert.True(sessionC.Model.HasSnapshot)
                    Dim dir As New ExchangeEnvelope(ExchangeEnvelopeTypes.Directory)
                    dir.SetNumber("revision", 2).SetRecords("devices", New String() {devC, devA, devP})
                    sessionC.Model.ApplyDirectory(dir)

                    Dim proc As New ExchangeCircleRotationProcessor()
                    Dim boxId As String = ExchangeIds.NewId()
                    Dim reSealEpochs As New List(Of UInteger)()
                    Dim res As ExchangeCirclePickupResult = Await proc.ProcessPendingBoxesAsync(
                        New ExchangeCircleQueuedBox() {New ExchangeCircleQueuedBox(boxId, "secret", "2", 2UI, "2026-12-29T02:00:00Z", idA, winnerBox.Box.ToJson(), winnerBox.Box)},
                        sessionC, storeC, trustC, idC, keyC, ScopeBytes, DateTimeOffset.UtcNow,
                        Function(st, tok)
                            reSealEpochs.Add(st.Epoch)
                            Return Task.CompletedTask
                        End Function, cts.Token)

                    Assert.True(res.StateChanged)
                    Assert.Equal(ExchangeCircleBoxDecisionKind.TieBreakAdopted, res.Decisions.Single().Kind)
                    Assert.Contains(boxId, res.AckedBoxIds)
                    Assert.False(res.FollowUpRotationTriggered)
                    Assert.NotNull(res.FollowUpOutcome)
                    Assert.Equal(ExchangeCircleRotationOutcome.SkippedBehind, res.FollowUpOutcome.Outcome)
                    Assert.False(res.FollowUpOutcome.Succeeded)
                    Assert.Equal(2UI, res.FollowUpOutcome.NewEpoch)
                    Assert.DoesNotContain(ExchangeEnvelopeTypes.CircleBoxPut, sentFrames)
                    Assert.Equal(New UInteger() {2UI}, reSealEpochs.ToArray())

                    Dim afterState As ExchangeCircleState = Nothing
                    Assert.True(storeC.TryLoad(afterState))
                    Using afterState
                        Assert.Equal(2UI, afterState.Epoch)
                        Assert.Equal(winnerBox.BoxHashHex, afterState.EpochBoxHash)
                        Assert.Contains(idB, afterState.RemovedDeviceIds)
                        Assert.Contains(idD, afterState.RemovedDeviceIds)
                    End Using

                    cts.Cancel()
                    Await Task.WhenAny(runTask, Task.Delay(1000))
                End Using
            End Using
        End Using
    End Function

    <Fact>
    Public Sub AllowRejoined_clears_local_revoke_suppression_and_surfaces_peer_again()
        Dim ownId As String = ExchangeIds.NewId()
        Dim peerId As String = ExchangeIds.NewId()
        Using ownKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate(),
              peerKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate()
            Dim trust As New ExchangeMemorySealedTrustStore()
            Dim model As New ExchangeDirectoryModel()
            Dim recPeer As String = "{""deviceId"":""" & peerId & """,""deviceName"":""Peer"",""product"":""fms-windows"",""productVersion"":""1.0"",""platform"":""windows"",""roles"":[""resource-consumer""],""presence"":""online"",""lastSeen"":""2026-12-30T10:00:00Z"",""capabilities"":[""e2e-v1"",""circle-v1""],""e2eKey"":{""v"":1,""kem"":""" & peerKey.Kem & """}}"
            Dim env As New ExchangeEnvelope(ExchangeEnvelopeTypes.Directory)
            env.SetNumber("revision", 2).SetRecords("devices", New String() {recPeer})
            model.ApplyDirectory(env)
            Dim sealed As New ExchangeSealedRecipients(ownId, ownKey.Kem, trust, Function() model.Snapshot(), Function() New String() {ExchangeSealedNames.FeatureSealed})
            sealed.Refresh()
            Assert.True(sealed.StateOf(peerId).HasValue)
            sealed.Forget(peerId)
            Assert.True(sealed.IsLocallyRevoked(peerId))
            Assert.False(sealed.StateOf(peerId).HasValue)
            sealed.AllowRejoined(peerId)
            sealed.Refresh()
            Assert.False(sealed.IsLocallyRevoked(peerId))
            Assert.True(sealed.StateOf(peerId).HasValue)
        End Using
    End Sub

    <Fact>
    Public Sub LiftRemovedAndTrustMember_clears_removed_and_pending_eviction_and_persists()
        Dim store As New ExchangeMemoryCircleStore()
        Dim cid As String = ExchangeIds.NewId()
        Dim secret As Byte() = System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)
        Dim peerId As String = ExchangeIds.NewId()
        Dim state As ExchangeCircleState = Nothing
        Assert.True(ExchangeCircleState.TryCreate(cid, secret, 2UI, "", New String() {peerId}, state, Nothing, 0UI, Nothing, New String() {peerId}))
        Using state
            Assert.True(store.Save(state))
            Dim proc As New ExchangeCircleRotationProcessor()
            Assert.True(proc.LiftRemovedAndTrustMember(peerId, store))
            Dim loaded As ExchangeCircleState = Nothing
            Assert.True(store.TryLoad(loaded))
            Using loaded
                Assert.DoesNotContain(peerId, loaded.RemovedDeviceIds)
                Assert.DoesNotContain(peerId, loaded.PendingEvictionDeviceIds)
                Assert.Contains(peerId, loaded.TrustedMemberIds)
            End Using
        End Using
    End Sub

End Class
#End If
