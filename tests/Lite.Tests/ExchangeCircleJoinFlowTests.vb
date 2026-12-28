#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System
Imports System.Collections.Generic
Imports System.IO
Imports System.Text
Imports Xunit

''' <summary>
''' FMSWIN-1288: tests for first-device circle bootstrap, Path 1 (FMSLINK1: QR/file) inviter/joiner flows
''' including TTL, single-use, attempt burn, concurrent cap, ik pin check, inviterProof, and .fmslink deletion,
''' and Path 2 (6-digit SAS) joiner/approver flows including first-accept binding, commitB check, rate limits, and cooldown.
''' </summary>
Public Class ExchangeCircleJoinFlowTests

    Private Shared ReadOnly ScopeBytes As Byte() = Encoding.UTF8.GetBytes("server/exchange.example.test:8443/alice")
    Private Const DevA As String = "cvICdUgbsDuahhItEKwSOg"
    Private Const DevB As String = "AKk0ezqEzqIl49NMi8S2bg"

    Private Shared Function Filled32(seed As Byte) As Byte()
        Dim b(31) As Byte
        b(0) = seed
        Return b
    End Function

    Private Shared Function MakeDeviceRecord(id As String, kem As String, ParamArray caps As String()) As ExchangeDeviceRecord
        Dim capList As String = String.Join(",", Array.ConvertAll(caps, Function(c) """" & c & """"))
        Dim raw As String = "{""deviceId"":""" & id & """,""deviceName"":""Dev"",""product"":""fms-windows"",""presence"":""online"",""capabilities"":[" & capList & "],""e2eKey"":{""v"":1,""kem"":""" & kem & """}}"
        Dim rec As ExchangeDeviceRecord = Nothing
        Assert.True(ExchangeRecordReader.TryReadDevice(raw, rec))
        Return rec
    End Function

    <Fact>
    Public Sub First_device_bootstrap_creates_epoch_one_persists_and_builds_verifiable_record()
        Using keyA As ExchangeDeviceKey = ExchangeDeviceKey.Generate()
            Dim store As New ExchangeMemoryCircleStore()
            Dim state As ExchangeCircleState = Nothing
            Dim record As ExchangeCircleRecord = Nothing
            Assert.True(ExchangeCircleBootstrap.CreateInitialCircle(store, ScopeBytes, DevA, keyA.Kem, state, record))
            Using state
                Assert.Equal(1UI, state.Epoch)
                Assert.Equal(22, state.CircleId.Length)
                Assert.Equal("", state.EpochBoxHash)
                Assert.True(store.Exists())
                Assert.Equal(ExchangeCircleMemberStatus.Verified,
                             ExchangeCircleCrypto.VerifyMember(state, ScopeBytes, DevA, keyA.Kem, {"e2e-v1", "circle-v1"}, False, record))
            End Using
        End Using
    End Sub

    <Fact>
    Public Sub Path1_fmslink_full_join_flow_verifies_proofs_commits_secret_and_deletes_fmslink_file()
        Using keyA As ExchangeDeviceKey = ExchangeDeviceKey.Generate(),
              keyB As ExchangeDeviceKey = ExchangeDeviceKey.Generate()
            Dim storeA As New ExchangeMemoryCircleStore()
            Dim storeB As New ExchangeMemoryCircleStore()
            Dim trustA As New ExchangeMemorySealedTrustStore()
            Dim trustB As New ExchangeMemorySealedTrustStore()
            Dim stateA As ExchangeCircleState = Nothing
            Dim recA As ExchangeCircleRecord = Nothing
            Assert.True(ExchangeCircleBootstrap.CreateInitialCircle(storeA, ScopeBytes, DevA, keyA.Kem, stateA, recA))

            Dim monoMs As Long = 10000L
            Dim utcNow As New DateTimeOffset(2026, 12, 26, 12, 0, 0, TimeSpan.Zero)
            Dim tempLinkFile As String = Path.Combine(Path.GetTempPath(), "fmswin1288-" & Guid.NewGuid().ToString("N") & ".fmslink")

            Try
                Using stateA
                    Using inviter As New ExchangeCircleLinkInviter(Function() monoMs, Function() utcNow)
                        Dim linkForA As ExchangeLinkStringValue = Nothing
                        Assert.True(inviter.TryCreateLink(ExchangeLinkTransport.Server, "exchange.example.test:8443", "", "alice", "ABCD2345",
                                                          DevA, keyA.Kem, ScopeBytes, linkForA))
                        Dim refusal As ExchangeLinkStringResult = Nothing
                        Assert.True(ExchangeLinkString.TryWriteFile(tempLinkFile, linkForA, refusal))
                        Assert.True(File.Exists(tempLinkFile))

                        Using linkB As ExchangeLinkStringValue = ExchangeLinkString.TryReadFile(tempLinkFile).Value
                            Assert.NotNull(linkB)
                            Assert.False(ExchangeCircleLinkJoiner.IsLinkExpired(linkB, utcNow.ToUnixTimeSeconds()))

                            Dim joinerKemRaw As Byte() = Nothing
                            Assert.True(ExchangeDeviceKey.TryParseKem(keyB.Kem, joinerKemRaw))
                            Dim reqEnv As ExchangeEnvelope = ExchangeCircleLinkJoiner.BuildJoinRequest(linkB, ScopeBytes, DevB, joinerKemRaw)
                            Dim recB As ExchangeDeviceRecord = MakeDeviceRecord(DevB, keyB.Kem, "e2e-v1", "circle-v1")

                            Dim invRes As ExchangeCircleLinkInviterResult = inviter.HandleJoinRequest(
                                DevB, reqEnv.Text("linkId"), reqEnv.Text("proof"), recB, stateA, keyA, trustA)
                            Assert.True(invRes.Succeeded)
                            Assert.Equal(ExchangeCircleLinkInviterOutcome.BoxReady, invRes.Outcome)

                            ' Single-use: a second request for the same linkId is rejected.
                            Dim replay As ExchangeCircleLinkInviterResult = inviter.HandleJoinRequest(
                                DevB, reqEnv.Text("linkId"), reqEnv.Text("proof"), recB, stateA, keyA, trustA)
                            Assert.Equal(ExchangeCircleLinkInviterOutcome.AlreadyUsed, replay.Outcome)

                            Dim queued As New ExchangeCircleQueuedBox(
                                invRes.BoxId, ExchangeWire.CircleBoxKindJoin, linkB.LinkId, Nothing,
                                "2026-12-26T12:00:01Z", DevA, invRes.BoxJson, invRes.Box)

                            Using joinRes As ExchangeCircleJoinCompleteResult = ExchangeCircleLinkJoiner.VerifyAndCommitJoinBox(
                                linkB, queued, ScopeBytes, DevB, keyB, trustB, storeB, tempLinkFile)
                                Assert.True(joinRes.Succeeded)
                                Assert.Equal(stateA.CircleId, joinRes.State.CircleId)
                                Assert.Equal(stateA.Epoch, joinRes.State.Epoch)
                                Assert.True(linkB.LinkSecret.IsErased)
                                Assert.False(File.Exists(tempLinkFile))
                                Assert.True(storeB.Exists())
                                Assert.Equal(keyA.Kem, trustB.TryGet(DevB, DevA))
                                Assert.Equal(keyB.Kem, trustA.TryGet(DevA, DevB))
                            End Using
                        End Using
                        linkForA.Dispose()
                    End Using
                End Using
            Finally
                If File.Exists(tempLinkFile) Then File.Delete(tempLinkFile)
            End Try
        End Using
    End Sub

    <Fact>
    Public Sub Path1_inviter_enforces_concurrent_cap_5_invalid_attempt_burn_and_600s_ttl()
        Using keyA As ExchangeDeviceKey = ExchangeDeviceKey.Generate(),
              keyB As ExchangeDeviceKey = ExchangeDeviceKey.Generate()
            Dim storeA As New ExchangeMemoryCircleStore()
            Dim stateA As ExchangeCircleState = Nothing
            Dim recA As ExchangeCircleRecord = Nothing
            Assert.True(ExchangeCircleBootstrap.CreateInitialCircle(storeA, ScopeBytes, DevA, keyA.Kem, stateA, recA))

            Dim monoMs As Long = 0L
            Dim utcNow As New DateTimeOffset(2026, 12, 26, 12, 0, 0, TimeSpan.Zero)
            Dim recB As ExchangeDeviceRecord = MakeDeviceRecord(DevB, keyB.Kem, "e2e-v1", "circle-v1")
            Dim badProof As String = ExchangeCircleCrypto.EncodeBase64Url(New Byte(31) {})

            Using stateA
                Using inviter As New ExchangeCircleLinkInviter(Function() monoMs, Function() utcNow)
                    Dim links As New List(Of ExchangeLinkStringValue)()
                    For i As Integer = 1 To 5
                        Dim lv As ExchangeLinkStringValue = Nothing
                        Assert.True(inviter.TryCreateLink(ExchangeLinkTransport.Server, "exchange.example.test:8443", "", "alice", "ABCD2345",
                                                          DevA, keyA.Kem, ScopeBytes, lv))
                        links.Add(lv)
                    Next
                    ' 6th concurrent pending linkId refused.
                    Dim extra As ExchangeLinkStringValue = Nothing
                    Assert.False(inviter.TryCreateLink(ExchangeLinkTransport.Server, "exchange.example.test:8443", "", "alice", "ABCD2345",
                                                       DevA, keyA.Kem, ScopeBytes, extra))

                    ' 5 invalid attempts burn link 0.
                    For attempt As Integer = 1 To 4
                        Dim r As ExchangeCircleLinkInviterResult = inviter.HandleJoinRequest(
                            DevB, links(0).LinkId, badProof, recB, stateA, keyA, Nothing)
                        Assert.Equal(ExchangeCircleLinkInviterOutcome.InvalidProof, r.Outcome)
                        Assert.Equal(attempt, r.AttemptsUsed)
                    Next
                    Dim burned As ExchangeCircleLinkInviterResult = inviter.HandleJoinRequest(
                        DevB, links(0).LinkId, badProof, recB, stateA, keyA, Nothing)
                    Assert.Equal(ExchangeCircleLinkInviterOutcome.Burned, burned.Outcome)
                    Assert.Equal(5, burned.AttemptsUsed)

                    ' After 600 s monotonic TTL, link 1 expires.
                    monoMs = ExchangeCircleLinkInviter.LinkTtlMs
                    Dim expRes As ExchangeCircleLinkInviterResult = inviter.HandleJoinRequest(
                        DevB, links(1).LinkId, badProof, recB, stateA, keyA, Nothing)
                    Assert.Equal(ExchangeCircleLinkInviterOutcome.Expired, expRes.Outcome)

                    For Each lv In links
                        lv.Dispose()
                    Next
                End Using
            End Using
        End Using
    End Sub

    <Fact>
    Public Sub Path1_joiner_rejects_wrong_fromKey_against_ik_pin()
        Using keyA As ExchangeDeviceKey = ExchangeDeviceKey.Generate(),
              keyB As ExchangeDeviceKey = ExchangeDeviceKey.Generate(),
              keyEvil As ExchangeDeviceKey = ExchangeDeviceKey.Generate()
            Dim storeA As New ExchangeMemoryCircleStore()
            Dim storeB As New ExchangeMemoryCircleStore()
            Dim stateA As ExchangeCircleState = Nothing
            Dim recA As ExchangeCircleRecord = Nothing
            Assert.True(ExchangeCircleBootstrap.CreateInitialCircle(storeA, ScopeBytes, DevA, keyA.Kem, stateA, recA))

            Dim utcNow As New DateTimeOffset(2026, 12, 26, 12, 0, 0, TimeSpan.Zero)
            Using stateA
                Using inviter As New ExchangeCircleLinkInviter(Function() 0L, Function() utcNow)
                    Dim link As ExchangeLinkStringValue = Nothing
                    Assert.True(inviter.TryCreateLink(ExchangeLinkTransport.Server, "exchange.example.test:8443", "", "alice", "ABCD2345",
                                                      DevA, keyA.Kem, ScopeBytes, link))
                    Using link
                        Dim secret As Byte() = stateA.CopySecret()
                        Using evilPayload As New ExchangeCircleJoinPayload(1, link.LinkId, "link", stateA.CircleId, 1UI, secret,
                                                                           ExchangeCircleCrypto.EncodeBase64Url(New Byte(31) {}), "2026-12-26T12:00:00Z")
                            Dim evilBox As ExchangeCircleBoxSealResult = ExchangeCircleBoxes.SealJoinBox(
                                evilPayload, DevA, keyEvil, New ExchangeSealedRecipient(DevB, keyB.Kem))
                            Assert.True(evilBox.Succeeded)
                            Dim queued As New ExchangeCircleQueuedBox(ExchangeIds.NewId(), "join", link.LinkId, Nothing,
                                                                      "2026-12-26T12:00:00Z", DevA, evilBox.Box.ToJson(), evilBox.Box)
                            Dim res As ExchangeCircleJoinCompleteResult = ExchangeCircleLinkJoiner.VerifyAndCommitJoinBox(
                                link, queued, ScopeBytes, DevB, keyB, New ExchangeMemorySealedTrustStore(), storeB)
                            Assert.Equal(ExchangeCircleJoinCompleteOutcome.UntrustedInviter, res.Outcome)
                            Assert.False(storeB.Exists())
                        End Using
                    End Using
                End Using
            End Using
        End Using
    End Sub

    <Fact>
    Public Sub Path2_sas_full_flow_binds_first_accept_verifies_pkA_and_commits()
        Using keyA As ExchangeDeviceKey = ExchangeDeviceKey.Generate(),
              keyB As ExchangeDeviceKey = ExchangeDeviceKey.Generate(),
              keyEvil As ExchangeDeviceKey = ExchangeDeviceKey.Generate()
            Dim storeA As New ExchangeMemoryCircleStore()
            Dim storeB As New ExchangeMemoryCircleStore()
            Dim trustA As New ExchangeMemorySealedTrustStore()
            Dim trustB As New ExchangeMemorySealedTrustStore()
            Dim stateA As ExchangeCircleState = Nothing
            Dim recA As ExchangeCircleRecord = Nothing
            Assert.True(ExchangeCircleBootstrap.CreateInitialCircle(storeA, ScopeBytes, DevA, keyA.Kem, stateA, recA))

            Dim approverKemRaw As Byte() = Nothing
            Assert.True(ExchangeDeviceKey.TryParseKem(keyA.Kem, approverKemRaw))
            Dim recB As ExchangeDeviceRecord = MakeDeviceRecord(DevB, keyB.Kem, "e2e-v1", "circle-v1")
            Dim utcNow As New DateTimeOffset(2026, 12, 26, 12, 0, 0, TimeSpan.Zero)

            Using stateA
                Using joiner As New ExchangeCircleSasJoiner(), approver As New ExchangeCircleSasApprover()
                    Dim startRes As ExchangeCircleSasStepResult = joiner.Start(DevA, keyA.Kem, ScopeBytes, DevB, keyB.Kem, 1000L)
                    Assert.True(startRes.Succeeded)
                    startRes.Envelope.SetText("fromDeviceId", DevB)

                    Dim accRes As ExchangeCircleSasStepResult = approver.HandleStart(startRes.Envelope, recB, ScopeBytes, 1100L)
                    Assert.True(accRes.Succeeded)
                    Assert.True(approver.HasActivePrompt)
                    accRes.Envelope.SetText("fromDeviceId", DevA)

                    Dim revealRes As ExchangeCircleSasStepResult = joiner.HandleAccept(accRes.Envelope, 1200L)
                    Assert.True(revealRes.Succeeded)
                    Assert.Equal(7, revealRes.SasCode.Length) ' "DDD DDD"

                    ' Duplicate accept must be rejected (binds strictly to first accept).
                    Dim secondAcc As ExchangeEnvelope = ExchangeMessages.CircleSasAccept(
                        DevB, startRes.SessionId, ExchangeCircleCrypto.EncodeBase64Url(Filled32(1)))
                    secondAcc.SetText("fromDeviceId", DevA)
                    Dim dupRes As ExchangeCircleSasStepResult = joiner.HandleAccept(secondAcc, 1250L)
                    Assert.Equal(ExchangeCircleSasOutcome.DuplicateAccept, dupRes.Outcome)

                    revealRes.Envelope.SetText("fromDeviceId", DevB)
                    Dim appReveal As ExchangeCircleSasStepResult = approver.HandleReveal(revealRes.Envelope, DevA, approverKemRaw, 1300L)
                    Assert.True(appReveal.Succeeded)
                    Assert.Equal(revealRes.SasCode, appReveal.SasCode)

                    Dim confirmRes As ExchangeCircleSasStepResult = approver.Confirm(stateA, DevA, keyA, trustA, 1400L, utcNow)
                    Assert.True(confirmRes.Succeeded)
                    Assert.False(approver.HasActivePrompt)

                    Dim boxJson As String = confirmRes.Envelope.Record("box")
                    Dim parsedBox As ExchangeSealedBox = Nothing
                    Assert.True(ExchangeSealedBox.TryParse(boxJson, parsedBox))
                    Dim queued As New ExchangeCircleQueuedBox(confirmRes.BoxId, "join", startRes.SessionId, Nothing,
                                                              "2026-12-26T12:00:01Z", DevA, boxJson, parsedBox)

                    ' Tampered sender key (not pkA) is refused before opening.
                    Dim evilSecret As Byte() = stateA.CopySecret()
                    Using evilPayload As New ExchangeCircleJoinPayload(1, startRes.SessionId, "sas", stateA.CircleId, 1UI, evilSecret,
                                                                       ExchangeCircleCrypto.EncodeBase64Url(New Byte(31) {}), "2026-12-26T12:00:01Z")
                        Dim evilBox As ExchangeCircleBoxSealResult = ExchangeCircleBoxes.SealJoinBox(
                            evilPayload, DevA, keyEvil, New ExchangeSealedRecipient(DevB, keyB.Kem))
                        Dim evilQueued As New ExchangeCircleQueuedBox(ExchangeIds.NewId(), "join", startRes.SessionId, Nothing,
                                                                      "2026-12-26T12:00:01Z", DevA, evilBox.Box.ToJson(), evilBox.Box)
                        Assert.Equal(ExchangeCircleJoinCompleteOutcome.UntrustedInviter,
                                     joiner.VerifyAndCommitJoinBox(evilQueued, keyB, trustB, storeB, 1500L).Outcome)
                    End Using

                    ' Genuine box commits cleanly.
                    Using joinRes As ExchangeCircleJoinCompleteResult = joiner.VerifyAndCommitJoinBox(queued, keyB, trustB, storeB, 1500L)
                        Assert.True(joinRes.Succeeded)
                        Assert.Equal(stateA.CircleId, joinRes.State.CircleId)
                        Assert.True(storeB.Exists())
                        Assert.Equal(keyA.Kem, trustB.TryGet(DevB, DevA))
                    End Using
                End Using
            End Using
        End Using
    End Sub

    <Fact>
    Public Sub Path2_approver_enforces_active_prompt_commit_mismatch_cooldown_expiry_and_3_per_10min_limit()
        Using keyA As ExchangeDeviceKey = ExchangeDeviceKey.Generate(),
              keyB As ExchangeDeviceKey = ExchangeDeviceKey.Generate()
            Dim approverKemRaw As Byte() = Nothing
            Assert.True(ExchangeDeviceKey.TryParseKem(keyA.Kem, approverKemRaw))
            Dim recB As ExchangeDeviceRecord = MakeDeviceRecord(DevB, keyB.Kem, "e2e-v1", "circle-v1")

            Using approver As New ExchangeCircleSasApprover()
                Dim s1 As ExchangeEnvelope = ExchangeMessages.CircleSasStart(DevA, ExchangeIds.NewId(), ExchangeCircleCrypto.EncodeBase64Url(Filled32(1)))
                s1.SetText("fromDeviceId", DevB)
                Assert.True(approver.HandleStart(s1, recB, ScopeBytes, 0L).Succeeded)

                ' Busy while active prompt exists.
                Dim sBusy As ExchangeEnvelope = ExchangeMessages.CircleSasStart(DevA, ExchangeIds.NewId(), ExchangeCircleCrypto.EncodeBase64Url(Filled32(2)))
                sBusy.SetText("fromDeviceId", DevB)
                Assert.Equal(ExchangeCircleSasOutcome.SessionBusy, approver.HandleStart(sBusy, recB, ScopeBytes, 1000L).Outcome)

                ' Commit mismatch triggers abort + 60 s cooldown.
                Dim badReveal As ExchangeEnvelope = ExchangeMessages.CircleSasReveal(DevA, s1.Text("sessionId"), ExchangeCircleCrypto.EncodeBase64Url(Filled32(9)))
                badReveal.SetText("fromDeviceId", DevB)
                Dim mis As ExchangeCircleSasStepResult = approver.HandleReveal(badReveal, DevA, approverKemRaw, 2000L)
                Assert.Equal(ExchangeCircleSasOutcome.CommitMismatch, mis.Outcome)
                Assert.Equal("mismatch", mis.Envelope.Text("reason"))
                Assert.True(approver.IsInCooldown(2000L))
                Assert.Equal(ExchangeCircleSasOutcome.Cooldown, approver.HandleStart(sBusy, recB, ScopeBytes, 30000L).Outcome)

                ' After cooldown expires, session 2 runs and is declined -> 60 s cooldown.
                Assert.True(approver.HandleStart(sBusy, recB, ScopeBytes, 62000L).Succeeded)
                Dim dec As ExchangeCircleSasStepResult = approver.Decline(63000L)
                Assert.Equal("declined", dec.Envelope.Text("reason"))
                Assert.True(approver.IsInCooldown(63000L))

                ' Session 3 expires at 180 s -> abort expired + 60 s cooldown.
                Dim s3 As ExchangeEnvelope = ExchangeMessages.CircleSasStart(DevA, ExchangeIds.NewId(), ExchangeCircleCrypto.EncodeBase64Url(Filled32(3)))
                s3.SetText("fromDeviceId", DevB)
                Assert.True(approver.HandleStart(s3, recB, ScopeBytes, 123000L).Succeeded)
                Dim exp As ExchangeCircleSasStepResult = approver.CheckExpiry(123000L + ExchangeCircleSasApprover.SasTtlMs)
                Assert.NotNull(exp)
                Assert.Equal("expired", exp.Envelope.Text("reason"))

                ' 4th session within 10-minute window is rate-limited even after cooldown.
                Dim s4 As ExchangeEnvelope = ExchangeMessages.CircleSasStart(DevA, ExchangeIds.NewId(), ExchangeCircleCrypto.EncodeBase64Url(Filled32(4)))
                s4.SetText("fromDeviceId", DevB)
                Assert.Equal(ExchangeCircleSasOutcome.RateLimited, approver.HandleStart(s4, recB, ScopeBytes, 400000L).Outcome)
            End Using
        End Using
    End Sub

End Class
#End If
