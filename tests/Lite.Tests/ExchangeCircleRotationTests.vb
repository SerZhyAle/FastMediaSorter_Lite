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

End Class
#End If
