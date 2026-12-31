#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System
Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Security.Cryptography
Imports System.Text
Imports System.Text.Json
Imports System.Threading
Imports System.Threading.Tasks
Imports Xunit

Public Class ExchangeCircleVectorReplayTests

    Private Shared Function VectorDir() As String
        Dim candidate As String = Path.Combine(AppContext.BaseDirectory, "TestData", "circle-v1")
        If Directory.Exists(candidate) Then Return candidate
        Dim root As String = ExchangeWireTestKit.RepoRoot()
        Return Path.Combine(root, "tests", "Lite.Tests", "TestData", "circle-v1")
    End Function

    Private Shared Function LoadDoc(name As String) As JsonDocument
        Dim path As String = IO.Path.Combine(VectorDir(), name)
        Return JsonDocument.Parse(File.ReadAllText(path, New UTF8Encoding(False)))
    End Function

    Private Shared Function DecodeB64U(text As String, Optional expectedLen As Integer = -1) As Byte()
        Dim raw As Byte() = Nothing
        If expectedLen >= 0 Then
            Assert.True(ExchangeCircleCrypto.TryDecodeBase64Url(text, expectedLen, raw), "invalid base64url: " & text)
        Else
            Assert.True(ExchangeCircleCrypto.TryDecodeBase64Url(text, raw), "invalid base64url: " & text)
        End If
        Return raw
    End Function

    Private Shared Function ReadBox(el As JsonElement) As ExchangeSealedBox
        Dim box As ExchangeSealedBox = Nothing
        Assert.True(ExchangeSealedBox.TryRead(el, box))
        Return box
    End Function

    Private Shared Function LoadDevicesByName(doc00 As JsonDocument) As Dictionary(Of String, (Id As String, Key As ExchangeDeviceKey, Kem As String, Ik As String, CheckCode As String))
        Dim map As New Dictionary(Of String, (Id As String, Key As ExchangeDeviceKey, Kem As String, Ik As String, CheckCode As String))(StringComparer.Ordinal)
        For Each d As JsonElement In doc00.RootElement.GetProperty("devices").EnumerateArray()
            Dim name As String = d.GetProperty("name").GetString()
            Dim id As String = d.GetProperty("deviceId").GetString()
            Dim priv As Byte() = Convert.FromHexString(d.GetProperty("privateKey").GetString())
            Dim kem As String = d.GetProperty("e2eKey").GetProperty("kem").GetString()
            Dim ik As String = d.GetProperty("kemSha256").GetString()
            Dim cc As String = d.GetProperty("checkCode").GetString()
            Dim key As ExchangeDeviceKey = ExchangeDeviceKey.FromPrivateScalar(priv)
            Assert.NotNull(key)
            map(name) = (id, key, kem, ik, cc)
        Next
        Return map
    End Function

    Private Shared Sub DisposeDevices(map As Dictionary(Of String, (Id As String, Key As ExchangeDeviceKey, Kem As String, Ik As String, CheckCode As String)))
        For Each item In map.Values
            item.Key.Dispose()
        Next
    End Sub

    <Fact>
    Public Sub Vendored_circle_v1_vectors_match_provenance_sha256()
        Dim provText As String = File.ReadAllText(Path.Combine(VectorDir(), "PROVENANCE.txt"), New UTF8Encoding(False))
        Dim jsonFiles As String() = {
            "00-test-devices.json",
            "01-membership-tag.json",
            "02-join-box-link.json",
            "03-secret-rotation.json",
            "04-sas-commitment.json",
            "05-password-change-keep-devices.json",
            "06-offline-rotation-and-intro.json",
            "07-behind-and-handover.json",
            "08-rejoin-after-removal.json"
        }
        For Each name As String In jsonFiles
            Dim full As String = Path.Combine(VectorDir(), name)
            Assert.True(File.Exists(full), "missing vector file: " & name)
            Dim digest As String = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(full))).ToLowerInvariant()
            Assert.Contains(digest & "  " & name, provText)
        Next
    End Sub

    <Fact>
    Public Sub Vector_00_test_devices_and_canonical_scopes_match_byte_for_byte()
        Using doc As JsonDocument = LoadDoc("00-test-devices.json")
            Dim scopeEl As JsonElement = doc.RootElement.GetProperty("scope")
            Dim srv As JsonElement = scopeEl.GetProperty("server")
            Dim srvScope As Byte() = Nothing
            Assert.True(ExchangeCircleCrypto.TryBuildServerScope(
                srv.GetProperty("publicEndpoint").GetString(), "", srv.GetProperty("login").GetString(), srvScope))
            Assert.Equal(srv.GetProperty("scopeBytesUtf8").GetString(), Encoding.UTF8.GetString(srvScope))
            Assert.Equal(srv.GetProperty("scopeBytesHex").GetString(), Convert.ToHexString(srvScope).ToLowerInvariant())

            Dim drv As JsonElement = scopeEl.GetProperty("drive")
            Dim drvScope As Byte() = ExchangeCircleCrypto.DriveScope()
            Assert.Equal(drv.GetProperty("scopeBytesUtf8").GetString(), Encoding.UTF8.GetString(drvScope))
            Assert.Equal(drv.GetProperty("scopeBytesHex").GetString(), Convert.ToHexString(drvScope).ToLowerInvariant())

            Dim alt As JsonElement = scopeEl.GetProperty("alternateAccount")
            Dim altScope As Byte() = Nothing
            Assert.True(ExchangeCircleCrypto.TryBuildServerScope("exchange.example.test:8443", "", "mallory", altScope))
            Assert.Equal(alt.GetProperty("scopeBytesHex").GetString(), Convert.ToHexString(altScope).ToLowerInvariant())

            Dim devices = LoadDevicesByName(doc)
            Try
                Assert.Equal(5, devices.Count)
                For Each kv In devices
                    Assert.Equal(kv.Value.Kem, kv.Value.Key.Kem)
                    Assert.Equal(kv.Value.Ik, ExchangeCircleCrypto.KemSha256Base64Url(kv.Value.Key.PublicKey))
                    Assert.Equal(kv.Value.CheckCode, kv.Value.Key.CheckCode)
                Next
            Finally
                DisposeDevices(devices)
            End Try
        End Using
    End Sub

    <Fact>
    Public Sub Vector_01_membership_tag_replays_all_positive_and_negative_cases()
        Using doc As JsonDocument = LoadDoc("01-membership-tag.json")
            Dim circleId As String = doc.RootElement.GetProperty("circleId").GetString()
            Dim casesEl As JsonElement = doc.RootElement.GetProperty("cases")
            Assert.Equal(7, casesEl.GetArrayLength())

            For Each c As JsonElement In casesEl.EnumerateArray()
                Dim name As String = c.GetProperty("name").GetString()
                Dim expected As String = c.GetProperty("expected").GetString()
                Dim localEpoch As UInteger = c.GetProperty("localEpoch").GetUInt32()
                Dim secret As Byte() = DecodeB64U(c.GetProperty("circleSecret").GetString(), 32)
                Dim scopeBytes As Byte() = Encoding.UTF8.GetBytes(c.GetProperty("scopeBytesUtf8").GetString())
                Dim deviceId As String = c.GetProperty("deviceId").GetString()
                Dim kem As String = c.GetProperty("kem").GetString()

                Dim caps As New List(Of String)()
                For Each capEl As JsonElement In c.GetProperty("capabilities").EnumerateArray()
                    caps.Add(capEl.GetString())
                Next

                Dim recEl As JsonElement = c.GetProperty("circle")
                Dim rec As New ExchangeCircleRecord(
                    recEl.GetProperty("v").GetInt32(),
                    recEl.GetProperty("id").GetString(),
                    recEl.GetProperty("epoch").GetUInt32(),
                    recEl.GetProperty("tag").GetString())

                Dim state As ExchangeCircleState = Nothing
                Assert.True(ExchangeCircleState.TryCreate(circleId, secret, localEpoch, "", Nothing, state))
                Using state
                    Dim actual As ExchangeCircleMemberStatus = ExchangeCircleCrypto.VerifyMember(state, scopeBytes, deviceId, kem, caps, False, rec)
                    If expected = "ACCEPT" Then
                        Assert.True(actual = ExchangeCircleMemberStatus.Verified, name & ": expected Verified, got " & actual.ToString())
                    Else
                        Dim reason As String = c.GetProperty("reason").GetString()
                        Select Case reason
                            Case "tag-mismatch"
                                Assert.True(actual = ExchangeCircleMemberStatus.TagMismatch OrElse actual = ExchangeCircleMemberStatus.InvalidKem,
                                            name & ": expected TagMismatch/InvalidKem, got " & actual.ToString())
                            Case "epoch-mismatch"
                                Assert.True(actual = ExchangeCircleMemberStatus.EpochMismatch,
                                            name & ": expected EpochMismatch, got " & actual.ToString())
                            Case Else
                                Assert.True(False, "unexpected reason: " & reason)
                        End Select
                    End If

                    Dim currentRecEl As JsonElement = Nothing
                    If c.TryGetProperty("currentEpochRecord", currentRecEl) Then
                        Dim currentRec As New ExchangeCircleRecord(
                            currentRecEl.GetProperty("v").GetInt32(),
                            currentRecEl.GetProperty("id").GetString(),
                            currentRecEl.GetProperty("epoch").GetUInt32(),
                            currentRecEl.GetProperty("tag").GetString())
                        Assert.Equal(ExchangeCircleMemberStatus.Verified,
                                     ExchangeCircleCrypto.VerifyMember(state, scopeBytes, deviceId, kem, caps, False, currentRec))
                    End If
                End Using
            Next
        End Using
    End Sub

    <Fact>
    Public Sub Vector_02_join_box_link_replays_valid_and_all_negative_cases()
        Using doc00 As JsonDocument = LoadDoc("00-test-devices.json")
            Using doc02 As JsonDocument = LoadDoc("02-join-box-link.json")
                Dim devices = LoadDevicesByName(doc00)
                Try
                    Dim valid As JsonElement = doc02.RootElement.GetProperty("valid")
                    Dim fmslink As String = valid.GetProperty("fmslink").GetString()
                    Dim parsed As ExchangeLinkStringResult = ExchangeLinkString.Parse(fmslink)
                    Assert.True(parsed.Succeeded, parsed.Reason & ": " & parsed.Detail)

                    Using linkVal As ExchangeLinkStringValue = parsed.Value
                        Dim fields As JsonElement = valid.GetProperty("fields")
                        Assert.Equal(fields.GetProperty("x").GetString(), linkVal.Endpoint)
                        Assert.Equal(fields.GetProperty("fp").GetString(), linkVal.Fingerprint)
                        Assert.Equal(fields.GetProperty("u").GetString(), linkVal.Login)
                        Assert.Equal(fields.GetProperty("c").GetString(), linkVal.PairingCode)
                        Assert.Equal(fields.GetProperty("lid").GetString(), linkVal.LinkId)
                        Assert.Equal(fields.GetProperty("inv").GetString(), linkVal.InviterDeviceId)
                        Assert.Equal(fields.GetProperty("ik").GetString(), linkVal.InviterKeySha256)
                        Assert.Equal(Long.Parse(fields.GetProperty("exp").GetString()), linkVal.ExpiresAtUnix)
                        Assert.False(linkVal.IsExpired(valid.GetProperty("nowUnix").GetInt64()))

                        Dim refusal As ExchangeLinkStringResult = Nothing
                        Assert.Equal(fmslink, ExchangeLinkString.Format(linkVal, refusal))

                        Dim scopeBytes As Byte() = Encoding.UTF8.GetBytes(valid.GetProperty("scopeBytesUtf8").GetString())
                        Dim linkSecret As Byte() = linkVal.LinkSecret.CopyBytes()
                        Dim linkIdRaw As Byte() = DecodeB64U(linkVal.LinkId, 16)
                        Dim ikRaw As Byte() = DecodeB64U(linkVal.InviterKeySha256, 32)
                        Dim joinerId As String = valid.GetProperty("joinerDeviceId").GetString()
                        Dim joinerKemRaw As Byte() = DecodeB64U(valid.GetProperty("joinerKem").GetString(), 65)
                        Dim inviter = devices("dev-pc-a")
                        Dim joiner = devices("dev-phone-b")

                        Dim expectedJoinProof As String = valid.GetProperty("joinProof").GetString()
                        Dim computedJoinProof As Byte() = ExchangeCircleCrypto.ComputeJoinProof(
                            linkSecret, linkIdRaw, scopeBytes, inviter.Id, ikRaw, joinerId, joinerKemRaw)
                        Assert.Equal(expectedJoinProof, ExchangeCircleCrypto.EncodeBase64Url(computedJoinProof))
                        Assert.True(ExchangeCircleCrypto.VerifyJoinProof(
                            linkSecret, linkIdRaw, scopeBytes, inviter.Id, ikRaw, joinerId, joinerKemRaw, expectedJoinProof))

                        Dim expectedClear As JsonElement = valid.GetProperty("expectedClearPayload")
                        Dim circleIdRaw As Byte() = DecodeB64U(expectedClear.GetProperty("circleId").GetString(), 16)
                        Dim epoch As UInteger = expectedClear.GetProperty("epoch").GetUInt32()
                        Dim expectedInviterProof As String = valid.GetProperty("inviterProof").GetString()
                        Dim computedInviterProof As Byte() = ExchangeCircleCrypto.ComputeInviterProof(
                            linkSecret, linkIdRaw, scopeBytes, circleIdRaw, epoch,
                            inviter.Id, inviter.Key.PublicKey, joiner.Id, joiner.Key.PublicKey)
                        Assert.Equal(expectedInviterProof, ExchangeCircleCrypto.EncodeBase64Url(computedInviterProof))
                        Assert.True(ExchangeCircleCrypto.VerifyInviterProof(
                            linkSecret, linkIdRaw, scopeBytes, circleIdRaw, epoch,
                            inviter.Id, inviter.Key.PublicKey, joiner.Id, joiner.Key.PublicKey, expectedInviterProof))

                        Dim box As ExchangeSealedBox = ReadBox(valid.GetProperty("circleBoxPutFrame").GetProperty("box"))
                        Using opened As ExchangeCircleJoinOpenResult = ExchangeCircleBoxes.OpenJoinBoxWithIkPin(
                            box, joiner.Id, joiner.Key, linkVal.LinkId, inviter.Id, ikRaw)
                            Assert.True(opened.Succeeded, opened.Outcome.ToString())
                            Assert.Equal(expectedClear.GetProperty("v").GetInt32(), opened.Payload.Version)
                            Assert.Equal(expectedClear.GetProperty("linkId").GetString(), opened.Payload.LinkId)
                            Assert.Equal(expectedClear.GetProperty("method").GetString(), opened.Payload.Method)
                            Assert.Equal(expectedClear.GetProperty("circleId").GetString(), opened.Payload.CircleId)
                            Assert.Equal(epoch, opened.Payload.Epoch)
                            Assert.Equal(expectedClear.GetProperty("circleSecret").GetString(),
                                         ExchangeCircleCrypto.EncodeBase64Url(opened.Payload.CopyCircleSecret()))
                            Assert.Equal(expectedClear.GetProperty("proof").GetString(), opened.Payload.Proof)
                            Assert.Equal(expectedClear.GetProperty("issuedAt").GetString(), opened.Payload.IssuedAt)
                        End Using

                        ' Negative cases
                        Dim negs As JsonElement = doc02.RootElement.GetProperty("negative")
                        Assert.Equal(4, negs.GetArrayLength())
                        For Each neg As JsonElement In negs.EnumerateArray()
                            Dim name As String = neg.GetProperty("name").GetString()
                            Select Case name
                                Case "used-link"
                                    Assert.True(neg.GetProperty("alreadyConsumed").GetBoolean())
                                Case "expired-link"
                                    Dim expParsed As ExchangeLinkStringResult = ExchangeLinkString.Parse(neg.GetProperty("fmslink").GetString())
                                    Assert.True(expParsed.Succeeded)
                                    Using expParsed.Value
                                        Assert.True(expParsed.Value.IsExpired(neg.GetProperty("nowUnix").GetInt64()))
                                    End Using
                                Case "tampered-link-secret"
                                    Dim tamperedSecret As Byte() = DecodeB64U(neg.GetProperty("tamperedLinkSecret").GetString(), 32)
                                    Dim tamperedProof As Byte() = ExchangeCircleCrypto.ComputeJoinProof(
                                        tamperedSecret, linkIdRaw, scopeBytes, inviter.Id, ikRaw, joinerId, joinerKemRaw)
                                    Assert.Equal(neg.GetProperty("joinProof").GetString(), ExchangeCircleCrypto.EncodeBase64Url(tamperedProof))
                                    Assert.False(ExchangeCircleCrypto.VerifyJoinProof(
                                        linkSecret, linkIdRaw, scopeBytes, inviter.Id, ikRaw, joinerId, joinerKemRaw,
                                        neg.GetProperty("joinProof").GetString()))
                                Case "wrong-from-key"
                                    Dim rogueBox As ExchangeSealedBox = ReadBox(neg.GetProperty("replacedBox"))
                                    Dim expectedIk As Byte() = DecodeB64U(neg.GetProperty("expectedIk").GetString(), 32)
                                    Using badOpen As ExchangeCircleJoinOpenResult = ExchangeCircleBoxes.OpenJoinBoxWithIkPin(
                                        rogueBox, joiner.Id, joiner.Key, linkVal.LinkId, inviter.Id, expectedIk)
                                        Assert.Equal(ExchangeCircleBoxOpenOutcome.UntrustedFromKey, badOpen.Outcome)
                                    End Using
                                Case Else
                                    Assert.True(False, "unexpected negative case: " & name)
                            End Select
                        Next
                    End Using
                Finally
                    DisposeDevices(devices)
                End Try
            End Using
        End Using
    End Sub

    <Fact>
    Public Sub Vector_03_secret_rotation_tie_breakers_and_negative_cases_match()
        Using doc00 As JsonDocument = LoadDoc("00-test-devices.json")
            Using doc03 As JsonDocument = LoadDoc("03-secret-rotation.json")
                Dim devices = LoadDevicesByName(doc00)
                Try
                    Dim pcA = devices("dev-pc-a")
                    Dim phoneB = devices("dev-phone-b")
                    Dim tabletC = devices("dev-tablet-c")
                    Dim removedD = devices("dev-removed-d")

                    Dim trustedAtE1 As Func(Of String, String) =
                        Function(id)
                            If id = pcA.Id Then Return pcA.Kem
                            If id = phoneB.Id Then Return phoneB.Kem
                            If id = tabletC.Id Then Return tabletC.Kem
                            If id = removedD.Id Then Return removedD.Kem
                            Return Nothing
                        End Function

                    Dim valid As JsonElement = doc03.RootElement.GetProperty("valid")
                    Dim validBox As ExchangeSealedBox = ReadBox(valid.GetProperty("circleBoxPutFrame").GetProperty("box"))
                    Dim expectedClear As JsonElement = valid.GetProperty("expectedClearPayload")
                    Dim expectedHash As String = valid.GetProperty("boxHash").GetString()
                    Dim computedHash As String = ""
                    Assert.True(ExchangeCircleCrypto.TryComputeBoxHashHex(validBox, computedHash))
                    Assert.Equal(expectedHash, computedHash)
                    Assert.Equal(valid.GetProperty("reorderedKeysBoxHash").GetString(), computedHash)

                    Using opened As ExchangeCircleSecretOpenResult = ExchangeCircleBoxes.OpenSecretBox(
                        validBox, tabletC.Id, tabletC.Key, 2UI, expectedClear.GetProperty("circleId").GetString(), trustedAtE1, Nothing, 1UI)
                        Assert.True(opened.Succeeded, opened.Outcome.ToString())
                        Assert.Equal(expectedHash, opened.BoxHashHex)
                        Assert.Equal(expectedClear.GetProperty("epoch").GetUInt32(), opened.Payload.Epoch)
                        Assert.Equal(expectedClear.GetProperty("prevEpoch").GetUInt32(), opened.Payload.PrevEpoch)
                        Assert.Equal(expectedClear.GetProperty("circleSecret").GetString(),
                                     ExchangeCircleCrypto.EncodeBase64Url(opened.Payload.CopyCircleSecret()))
                        Assert.Equal(removedD.Id, opened.Payload.RemovedDeviceIds(0))
                        Assert.Equal(expectedClear.GetProperty("issuedAt").GetString(), opened.Payload.IssuedAt)
                    End Using

                    Using removedRes As ExchangeCircleSecretOpenResult = ExchangeCircleBoxes.OpenSecretBox(
                        validBox, removedD.Id, removedD.Key, 2UI, expectedClear.GetProperty("circleId").GetString(), trustedAtE1, Nothing, 1UI)
                        Assert.Equal(ExchangeCircleBoxOpenOutcome.NoEntry, removedRes.Outcome)
                    End Using

                    ' Tie-breakers
                    For Each tb As JsonElement In doc03.RootElement.GetProperty("tieBreakers").EnumerateArray()
                        Dim name As String = tb.GetProperty("name").GetString()
                        If name = "concurrent-higher-epoch-wins" Then
                            Dim e3 As JsonElement = tb.GetProperty("epoch3")
                            Dim e3Box As ExchangeSealedBox = ReadBox(e3.GetProperty("box"))
                            Dim e3Hash As String = ""
                            Assert.True(ExchangeCircleCrypto.TryComputeBoxHashHex(e3Box, e3Hash))
                            Assert.Equal(e3.GetProperty("boxHash").GetString(), e3Hash)
                            Dim e3Clear As JsonElement = e3.GetProperty("expectedClearPayload")
                            Using opened3 As ExchangeCircleSecretOpenResult = ExchangeCircleBoxes.OpenSecretBox(
                                e3Box, tabletC.Id, tabletC.Key, 3UI, e3Clear.GetProperty("circleId").GetString(), trustedAtE1, Nothing, 2UI)
                                Assert.True(opened3.Succeeded)
                                Assert.Equal(3UI, opened3.Payload.Epoch)
                                Assert.Equal(2, opened3.Payload.RemovedDeviceIds.Count)
                                Assert.Equal(e3Clear.GetProperty("circleSecret").GetString(),
                                             ExchangeCircleCrypto.EncodeBase64Url(opened3.Payload.CopyCircleSecret()))
                            End Using
                        ElseIf name = "concurrent-equal-epoch-smaller-box-hash-wins" Then
                            Dim candA As JsonElement = tb.GetProperty("candidateA")
                            Dim candB As JsonElement = tb.GetProperty("candidateB")
                            Dim boxA As ExchangeSealedBox = ReadBox(candA.GetProperty("box"))
                            Dim boxARev As ExchangeSealedBox = ReadBox(candA.GetProperty("boxWithReversedKeys"))
                            Dim boxB As ExchangeSealedBox = ReadBox(candB.GetProperty("box"))
                            Dim hashA As String = ""
                            Dim hashARev As String = ""
                            Dim hashB As String = ""
                            Assert.True(ExchangeCircleCrypto.TryComputeBoxHashHex(boxA, hashA))
                            Assert.True(ExchangeCircleCrypto.TryComputeBoxHashHex(boxARev, hashARev))
                            Assert.True(ExchangeCircleCrypto.TryComputeBoxHashHex(boxB, hashB))
                            Assert.Equal(candA.GetProperty("boxHash").GetString(), hashA)
                            Assert.Equal(hashA, hashARev)
                            Assert.Equal(candB.GetProperty("boxHash").GetString(), hashB)
                            Assert.True(ExchangeCircleCrypto.CompareBoxHashHex(hashA, hashB) < 0)

                            Using openB As ExchangeCircleSecretOpenResult = ExchangeCircleBoxes.OpenSecretBox(
                                boxB, pcA.Id, pcA.Key, 2UI, expectedClear.GetProperty("circleId").GetString(), trustedAtE1, Nothing, 1UI)
                                Assert.True(openB.Succeeded)
                                Assert.Equal(candB.GetProperty("expectedClearPayload").GetProperty("circleSecret").GetString(),
                                             ExchangeCircleCrypto.EncodeBase64Url(openB.Payload.CopyCircleSecret()))
                            End Using
                        End If
                    Next

                    ' Negative cases
                    Dim trustedMembersOnly As Func(Of String, String) =
                        Function(id)
                            If id = pcA.Id Then Return pcA.Kem
                            If id = phoneB.Id Then Return phoneB.Kem
                            If id = tabletC.Id Then Return tabletC.Kem
                            Return Nothing
                        End Function

                    For Each neg As JsonElement In doc03.RootElement.GetProperty("negative").EnumerateArray()
                        Dim name As String = neg.GetProperty("name").GetString()
                        Dim negBox As ExchangeSealedBox = ReadBox(neg.GetProperty("box"))
                        Select Case name
                            Case "box-from-removed-device"
                                Dim removedIds As New List(Of String)()
                                For Each r As JsonElement In neg.GetProperty("localRemovedDeviceIds").EnumerateArray()
                                    removedIds.Add(r.GetString())
                                Next
                                Using res As ExchangeCircleSecretOpenResult = ExchangeCircleBoxes.OpenSecretBox(
                                    negBox, tabletC.Id, tabletC.Key, 3UI, expectedClear.GetProperty("circleId").GetString(),
                                    trustedAtE1, removedIds, neg.GetProperty("localEpoch").GetUInt32())
                                    Assert.Equal(ExchangeCircleBoxOpenOutcome.SenderRemoved, res.Outcome)
                                End Using
                            Case "box-from-non-member"
                                Using res As ExchangeCircleSecretOpenResult = ExchangeCircleBoxes.OpenSecretBox(
                                    negBox, tabletC.Id, tabletC.Key, 3UI, expectedClear.GetProperty("circleId").GetString(),
                                    trustedMembersOnly, Nothing, neg.GetProperty("localEpoch").GetUInt32())
                                    Assert.Equal(ExchangeCircleBoxOpenOutcome.UntrustedFromKey, res.Outcome)
                                End Using
                            Case "old-epoch-replay"
                                Using res As ExchangeCircleSecretOpenResult = ExchangeCircleBoxes.OpenSecretBox(
                                    negBox, tabletC.Id, tabletC.Key, neg.GetProperty("candidateEpoch").GetUInt32(),
                                    expectedClear.GetProperty("circleId").GetString(), trustedMembersOnly,
                                    Nothing, neg.GetProperty("localEpoch").GetUInt32())
                                    Assert.Equal(ExchangeCircleBoxOpenOutcome.AntiRollback, res.Outcome)
                                End Using
                            Case Else
                                Assert.True(False, "unexpected negative case: " & name)
                        End Select
                    Next
                Finally
                    DisposeDevices(devices)
                End Try
            End Using
        End Using
    End Sub

    <Fact>
    Public Sub Vector_04_sas_commitment_and_negative_cases_match()
        Using doc00 As JsonDocument = LoadDoc("00-test-devices.json")
            Using doc04 As JsonDocument = LoadDoc("04-sas-commitment.json")
                Dim devices = LoadDevicesByName(doc00)
                Try
                    Dim valid As JsonElement = doc04.RootElement.GetProperty("valid")
                    Dim sessionId As String = valid.GetProperty("sessionId").GetString()
                    Dim sessionIdRaw As Byte() = DecodeB64U(sessionId, 16)
                    Dim scopeBytes As Byte() = Encoding.UTF8.GetBytes(valid.GetProperty("scopeBytesUtf8").GetString())
                    Dim approver = devices("dev-pc-a")
                    Dim joiner = devices("dev-phone-b")
                    Dim nonceA As Byte() = DecodeB64U(valid.GetProperty("nonceA").GetString(), 32)
                    Dim nonceB As Byte() = DecodeB64U(valid.GetProperty("nonceB").GetString(), 32)

                    Dim expectedCommit As String = valid.GetProperty("commitB").GetString()
                    Dim computedCommit As Byte() = ExchangeCircleCrypto.ComputeSasCommit(
                        sessionIdRaw, scopeBytes, joiner.Id, joiner.Key.PublicKey, nonceB)
                    Assert.Equal(expectedCommit, ExchangeCircleCrypto.EncodeBase64Url(computedCommit))
                    Assert.True(ExchangeCircleCrypto.VerifySasCommit(
                        sessionIdRaw, scopeBytes, joiner.Id, joiner.Key.PublicKey, nonceB, expectedCommit))

                    Dim expectedDigest As String = valid.GetProperty("sasDigest").GetString()
                    Dim computedDigest As Byte() = ExchangeCircleCrypto.ComputeSasDigest(
                        sessionIdRaw, scopeBytes, approver.Id, approver.Key.PublicKey, joiner.Id, joiner.Key.PublicKey, nonceA, nonceB)
                    Assert.Equal(expectedDigest, ExchangeCircleCrypto.EncodeBase64Url(computedDigest))
                    Assert.Equal(valid.GetProperty("sasCode").GetString(), ExchangeCircleCrypto.FormatSasCode(computedDigest))

                    Dim box As ExchangeSealedBox = ReadBox(valid.GetProperty("frames").GetProperty("boxPut").GetProperty("box"))
                    Dim expectedClear As JsonElement = valid.GetProperty("expectedClearPayload")
                    Using opened As ExchangeCircleJoinOpenResult = ExchangeCircleBoxes.OpenJoinBox(
                        box, joiner.Id, joiner.Key, sessionId, approver.Id,
                        Function(id) If(id = approver.Id, approver.Kem, Nothing))
                        Assert.True(opened.Succeeded)
                        Assert.Equal("sas", opened.Payload.Method)
                        Assert.Equal(expectedDigest, opened.Payload.Proof)
                        Assert.Equal(expectedClear.GetProperty("circleId").GetString(), opened.Payload.CircleId)
                        Assert.Equal(expectedClear.GetProperty("epoch").GetUInt32(), opened.Payload.Epoch)
                        Assert.Equal(expectedClear.GetProperty("circleSecret").GetString(),
                                     ExchangeCircleCrypto.EncodeBase64Url(opened.Payload.CopyCircleSecret()))
                    End Using

                    ' Negative cases
                    For Each neg As JsonElement In doc04.RootElement.GetProperty("negative").EnumerateArray()
                        Dim name As String = neg.GetProperty("name").GetString()
                        Select Case name
                            Case "mismatched-commitment"
                                Dim badNonceB As Byte() = DecodeB64U(neg.GetProperty("revealedNonceB").GetString(), 32)
                                Dim recomputed As Byte() = ExchangeCircleCrypto.ComputeSasCommit(
                                    sessionIdRaw, scopeBytes, joiner.Id, joiner.Key.PublicKey, badNonceB)
                                Assert.Equal(neg.GetProperty("recomputedCommit").GetString(), ExchangeCircleCrypto.EncodeBase64Url(recomputed))
                                Assert.False(ExchangeCircleCrypto.VerifySasCommit(
                                    sessionIdRaw, scopeBytes, joiner.Id, joiner.Key.PublicKey, badNonceB, neg.GetProperty("commitB").GetString()))
                            Case "altered-approver-key"
                                Dim altKem As Byte() = DecodeB64U(neg.GetProperty("alteredApproverKem").GetString(), 65)
                                Dim recomputed As Byte() = ExchangeCircleCrypto.ComputeSasDigest(
                                    sessionIdRaw, scopeBytes, approver.Id, altKem, joiner.Id, joiner.Key.PublicKey, nonceA, nonceB)
                                Assert.Equal(neg.GetProperty("recomputedSasDigest").GetString(), ExchangeCircleCrypto.EncodeBase64Url(recomputed))
                                Assert.Equal(neg.GetProperty("recomputedSasCode").GetString(), ExchangeCircleCrypto.FormatSasCode(recomputed))
                            Case "altered-joiner-key"
                                Dim altKem As Byte() = DecodeB64U(neg.GetProperty("alteredJoinerKem").GetString(), 65)
                                Dim recomputed As Byte() = ExchangeCircleCrypto.ComputeSasDigest(
                                    sessionIdRaw, scopeBytes, approver.Id, approver.Key.PublicKey, joiner.Id, altKem, nonceA, nonceB)
                                Assert.Equal(neg.GetProperty("recomputedSasDigest").GetString(), ExchangeCircleCrypto.EncodeBase64Url(recomputed))
                                Assert.Equal(neg.GetProperty("recomputedSasCode").GetString(), ExchangeCircleCrypto.FormatSasCode(recomputed))
                            Case Else
                                Assert.True(False, "unexpected negative case: " & name)
                        End Select
                    Next
                Finally
                    DisposeDevices(devices)
                End Try
            End Using
        End Using
    End Sub

    Private Shared Function ReadDeviceRecord(el As JsonElement) As ExchangeDeviceRecord
        Dim rec As ExchangeDeviceRecord = Nothing
        Assert.True(ExchangeRecordReader.TryReadDevice(el.GetRawText(), rec), "invalid device record: " & el.GetRawText())
        Return rec
    End Function

    <Fact>
    Public Async Function Vector_06_offline_rotation_and_intro_replays_all_cases_and_negatives() As Task
        Using doc00 As JsonDocument = LoadDoc("00-test-devices.json"),
              doc06 As JsonDocument = LoadDoc("06-offline-rotation-and-intro.json")
            Dim devices = LoadDevicesByName(doc00)
            For Each d As JsonElement In doc06.RootElement.GetProperty("additionalDevices").EnumerateArray()
                Dim name As String = d.GetProperty("name").GetString()
                Dim id As String = d.GetProperty("deviceId").GetString()
                Dim priv As Byte() = Convert.FromHexString(d.GetProperty("privateKey").GetString())
                Dim kem As String = d.GetProperty("e2eKey").GetProperty("kem").GetString()
                Dim ik As String = d.GetProperty("kemSha256").GetString()
                Dim cc As String = d.GetProperty("checkCode").GetString()
                Dim key As ExchangeDeviceKey = ExchangeDeviceKey.FromPrivateScalar(priv)
                Assert.NotNull(key)
                Assert.Equal(kem, key.Kem)
                Assert.Equal(ik, ExchangeCircleCrypto.KemSha256Base64Url(key.PublicKey))
                Assert.Equal(cc, key.CheckCode)
                devices(name) = (id, key, kem, ik, cc)
            Next

            Try
                Dim scopeBytes As Byte() = Encoding.UTF8.GetBytes(doc00.RootElement.GetProperty("scope").GetProperty("server").GetProperty("scopeBytesUtf8").GetString())
                Dim circleId As String = doc00.RootElement.GetProperty("circle").GetProperty("id").GetString()
                Dim circleIdRaw As Byte() = DecodeB64U(circleId, 16)
                Dim epoch1Secret As Byte() = DecodeB64U(doc00.RootElement.GetProperty("circle").GetProperty("epoch1Secret").GetString(), 32)
                Dim casesEl As JsonElement = doc06.RootElement.GetProperty("cases")

                Dim devA = devices("dev-pc-a")
                Dim devB = devices("dev-phone-b")
                Dim devC = devices("dev-tablet-c")
                Dim devD = devices("dev-removed-d")
                Dim devN = devices("dev-new-remover-n")
                Dim devE = devices("dev-removed-e")

                ' Case C13: offlineDuringOneRemoval (1.53 box with prevProof AND 1.43 legacy box without prevProof)
                Dim c13 As JsonElement = casesEl.GetProperty("offlineDuringOneRemoval")
                For Each boxProp As String In {"rotationBox", "legacy143BoxWithoutPrevProof"}
                    Dim entry As JsonElement = c13.GetProperty(boxProp)
                    Dim boxJson As String = entry.GetProperty("box").GetRawText()
                    Dim box As ExchangeSealedBox = ReadBox(entry.GetProperty("box"))
                    Dim boxHash As String = ""
                    Assert.True(ExchangeCircleCrypto.TryComputeBoxHashHex(box, boxHash))
                    Assert.Equal(entry.GetProperty("boxHash").GetString(), boxHash)

                    Dim store As New ExchangeMemoryCircleStore()
                    Dim trust As New ExchangeMemorySealedTrustStore()
                    Dim trustedIds As New List(Of String)()
                    For Each t As JsonElement In c13.GetProperty("initialPersistedTrusted").EnumerateArray()
                        Dim tId As String = t.GetProperty("deviceId").GetString()
                        Dim tKem As String = t.GetProperty("kem").GetString()
                        trustedIds.Add(tId)
                        Assert.True(trust.Keep(devC.Id, tId, tKem))
                    Next
                    Dim st1 As ExchangeCircleState = Nothing
                    Assert.True(ExchangeCircleState.TryCreate(circleId, epoch1Secret, 1UI, "", Nothing, st1, trustedIds))
                    Using st1 : Assert.True(store.Save(st1)) : End Using

                    Dim expectedClear As JsonElement = entry.GetProperty("expectedClearPayload")
                    Dim prevProofEl As JsonElement = Nothing
                    If expectedClear.TryGetProperty("prevProof", prevProofEl) Then
                        Dim newSec As Byte() = DecodeB64U(expectedClear.GetProperty("circleSecret").GetString(), 32)
                        Dim remList As New List(Of String)()
                        For Each r As JsonElement In expectedClear.GetProperty("removedDeviceIds").EnumerateArray()
                            remList.Add(r.GetString())
                        Next
                        Assert.True(ExchangeCircleCrypto.VerifyRotationPrevProof(
                            epoch1Secret, circleIdRaw, 1UI, 2UI, devA.Id, devA.Key.PublicKey, newSec, remList, prevProofEl.GetString()))
                    End If

                    Dim proc As New ExchangeCircleRotationProcessor()
                    Dim qb As New ExchangeCircleQueuedBox(entry.GetProperty("boxId").GetString(), "secret", "2", 2UI, "2026-12-29T01:00:00Z", box.FromDeviceId, boxJson, box)
                    Dim res As ExchangeCirclePickupResult = Await proc.ProcessPendingBoxesAsync(
                        New ExchangeCircleQueuedBox() {qb}, Nothing, store, trust, devC.Id, devC.Key, scopeBytes, DateTimeOffset.UtcNow, Nothing, CancellationToken.None)
                    Assert.True(res.StateChanged, boxProp)
                    Assert.Equal(ExchangeCircleBoxDecisionKind.Adopted, res.Decisions.Single().Kind)
                    Dim after As ExchangeCircleState = Nothing
                    Assert.True(store.TryLoad(after))
                    Using after
                        Assert.Equal(2UI, after.Epoch)
                        Assert.Contains(devD.Id, after.RemovedDeviceIds)
                    End Using
                Next

                ' Case C14: offlineDuringTwoRemovals (sequential 1->2->3, direct jump 1->3, and recipient computation includes offline C at epoch 1)
                Dim c14 As JsonElement = casesEl.GetProperty("offlineDuringTwoRemovals")
                Dim r0 As JsonElement = c14.GetProperty("rotations")(0)
                Dim r1 As JsonElement = c14.GetProperty("rotations")(1)
                Dim box2 As ExchangeSealedBox = ReadBox(r0.GetProperty("box"))
                Dim box3 As ExchangeSealedBox = ReadBox(r1.GetProperty("box"))
                Dim qb2 As New ExchangeCircleQueuedBox(r0.GetProperty("boxId").GetString(), "secret", "2", 2UI, "2026-12-29T01:10:00Z", box2.FromDeviceId, r0.GetProperty("box").GetRawText(), box2)
                Dim qb3 As New ExchangeCircleQueuedBox(r1.GetProperty("boxId").GetString(), "secret", "3", 3UI, "2026-12-29T01:15:00Z", box3.FromDeviceId, r1.GetProperty("box").GetRawText(), box3)

                Dim storeC14 As New ExchangeMemoryCircleStore()
                Dim trustC14 As New ExchangeMemorySealedTrustStore()
                Dim c14Trusted As New List(Of String)()
                For Each t As JsonElement In c14.GetProperty("initialPersistedTrusted").EnumerateArray()
                    Dim tId As String = t.GetProperty("deviceId").GetString()
                    c14Trusted.Add(tId)
                    Assert.True(trustC14.Keep(devC.Id, tId, t.GetProperty("kem").GetString()))
                Next
                Dim stC14 As ExchangeCircleState = Nothing
                Assert.True(ExchangeCircleState.TryCreate(circleId, epoch1Secret, 1UI, "", Nothing, stC14, c14Trusted))
                Using stC14 : Assert.True(storeC14.Save(stC14)) : End Using
                Dim procC14 As New ExchangeCircleRotationProcessor()
                Dim resC14 As ExchangeCirclePickupResult = Await procC14.ProcessPendingBoxesAsync(
                    New ExchangeCircleQueuedBox() {qb3, qb2}, Nothing, storeC14, trustC14, devC.Id, devC.Key, scopeBytes, DateTimeOffset.UtcNow, Nothing, CancellationToken.None)
                Assert.True(resC14.StateChanged)
                Dim afterC14 As ExchangeCircleState = Nothing
                Assert.True(storeC14.TryLoad(afterC14))
                Using afterC14
                    Assert.Equal(3UI, afterC14.Epoch)
                    Assert.Contains(devD.Id, afterC14.RemovedDeviceIds)
                    Assert.Contains(devE.Id, afterC14.RemovedDeviceIds)
                End Using

                ' Direct jump 1 -> 3 if epoch 2 expired
                Dim storeC14Jump As New ExchangeMemoryCircleStore()
                Dim stC14J As ExchangeCircleState = Nothing
                Assert.True(ExchangeCircleState.TryCreate(circleId, epoch1Secret, 1UI, "", Nothing, stC14J, c14Trusted))
                Using stC14J : Assert.True(storeC14Jump.Save(stC14J)) : End Using
                Dim procC14Jump As New ExchangeCircleRotationProcessor()
                Dim resC14Jump As ExchangeCirclePickupResult = Await procC14Jump.ProcessPendingBoxesAsync(
                    New ExchangeCircleQueuedBox() {qb3}, Nothing, storeC14Jump, trustC14, devC.Id, devC.Key, scopeBytes, DateTimeOffset.UtcNow, Nothing, CancellationToken.None)
                Assert.True(resC14Jump.StateChanged)
                Dim afterC14J As ExchangeCircleState = Nothing
                Assert.True(storeC14Jump.TryLoad(afterC14J))
                Using afterC14J
                    Assert.Equal(3UI, afterC14J.Epoch)
                End Using

                ' Recipient computation at epoch 2 still addresses offline C whose directory record is epoch 1.
                Dim epoch2Sec14 As Byte() = DecodeB64U(r0.GetProperty("expectedClearPayload").GetProperty("circleSecret").GetString(), 32)
                Dim bState2 As ExchangeCircleState = Nothing
                Assert.True(ExchangeCircleState.TryCreate(circleId, epoch2Sec14, 2UI, r0.GetProperty("boxHash").GetString(), New String() {devD.Id}, bState2, New String() {devA.Id, devC.Id, devE.Id}))
                Using bState2
                    Dim trustB As New ExchangeMemorySealedTrustStore()
                    Assert.True(trustB.Keep(devB.Id, devC.Id, devC.Kem))
                    Dim offlineCRec As ExchangeDeviceRecord = ReadDeviceRecord(c14.GetProperty("offlineMemberDirectoryRecordDuringSecondRemoval"))
                    Dim recipients = ExchangeCircleRotation.ComputeRemainingVerifiedMembers(
                        bState2, scopeBytes, New ExchangeDirectorySnapshot(3, {offlineCRec}, Array.Empty(Of ExchangeResourceRecord)(), Array.Empty(Of ExchangeBroadcastRecord)()),
                        devB.Id, New String() {devE.Id}, trustB)
                    Assert.Single(recipients)
                    Assert.Equal(devC.Id, recipients(0).DeviceId)
                End Using

                ' Removed device E cannot open epoch 3 box.
                Using openE As ExchangeCircleSecretOpenResult = ExchangeCircleBoxes.OpenSecretBox(
                    box3, devE.Id, devE.Key, 3UI, circleId, Function(id) If(id = devB.Id, devB.Kem, Nothing))
                    Assert.Equal(ExchangeCircleBoxOpenOutcome.NoEntry, openE.Outcome)
                End Using

                ' Case C15: unknownRemoverIntroProof (valid + chained second removal + 3 negatives)
                Dim c15 As JsonElement = casesEl.GetProperty("unknownRemoverIntroProof")
                Dim c15Valid As JsonElement = c15.GetProperty("valid")
                Dim c15Chain As JsonElement = c15.GetProperty("chainedSecondRemoval")
                Dim boxN2 As ExchangeSealedBox = ReadBox(c15Valid.GetProperty("box"))
                Dim boxN3 As ExchangeSealedBox = ReadBox(c15Chain.GetProperty("box"))
                Dim storeC15 As New ExchangeMemoryCircleStore()
                Dim trustC15 As New ExchangeMemorySealedTrustStore()
                Assert.True(trustC15.Keep(devC.Id, devA.Id, devA.Kem))
                Dim stC15 As ExchangeCircleState = Nothing
                Assert.True(ExchangeCircleState.TryCreate(circleId, epoch1Secret, 1UI, "", Nothing, stC15, New String() {devA.Id}))
                Using stC15 : Assert.True(storeC15.Save(stC15)) : End Using

                Dim procC15 As New ExchangeCircleRotationProcessor()
                Dim resN2 As ExchangeCirclePickupResult = Await procC15.ProcessPendingBoxesAsync(
                    New ExchangeCircleQueuedBox() {New ExchangeCircleQueuedBox(c15Valid.GetProperty("boxId").GetString(), "secret", "2", 2UI, "2026-12-29T01:20:00Z", boxN2.FromDeviceId, c15Valid.GetProperty("box").GetRawText(), boxN2)},
                    Nothing, storeC15, trustC15, devC.Id, devC.Key, scopeBytes, DateTimeOffset.UtcNow, Nothing, CancellationToken.None)
                Assert.True(resN2.StateChanged)
                Assert.Equal(devN.Kem, trustC15.TryGet(devC.Id, devN.Id))

                Dim resN3 As ExchangeCirclePickupResult = Await procC15.ProcessPendingBoxesAsync(
                    New ExchangeCircleQueuedBox() {New ExchangeCircleQueuedBox(c15Chain.GetProperty("boxId").GetString(), "secret", "3", 3UI, "2026-12-29T01:25:00Z", boxN3.FromDeviceId, c15Chain.GetProperty("box").GetRawText(), boxN3)},
                    Nothing, storeC15, trustC15, devC.Id, devC.Key, scopeBytes, DateTimeOffset.UtcNow, Nothing, CancellationToken.None)
                Assert.True(resN3.StateChanged)
                Dim afterC15 As ExchangeCircleState = Nothing
                Assert.True(storeC15.TryLoad(afterC15))
                Using afterC15
                    Assert.Equal(3UI, afterC15.Epoch)
                    Assert.Contains(devN.Id, afterC15.TrustedMemberIds)
                End Using

                For Each neg As JsonElement In c15.GetProperty("negative").EnumerateArray()
                    Dim name As String = neg.GetProperty("name").GetString()
                    Dim negBox As ExchangeSealedBox = ReadBox(neg.GetProperty("box"))
                    Dim negBoxId As String = neg.GetProperty("boxId").GetString()
                    Dim storeNeg As New ExchangeMemoryCircleStore()
                    Dim trustNeg As New ExchangeMemorySealedTrustStore()
                    Dim remIds As New List(Of String)()
                    Dim remEl As JsonElement = Nothing
                    If neg.TryGetProperty("localRemovedDeviceIds", remEl) Then
                        For Each r As JsonElement In remEl.EnumerateArray()
                            remIds.Add(r.GetString())
                        Next
                    End If
                    Dim pinEl As JsonElement = Nothing
                    If neg.TryGetProperty("pinnedSender", pinEl) Then
                        Assert.True(trustNeg.Keep(devC.Id, pinEl.GetProperty("deviceId").GetString(), pinEl.GetProperty("kem").GetString()))
                    End If
                    Dim stNeg As ExchangeCircleState = Nothing
                    Assert.True(ExchangeCircleState.TryCreate(circleId, epoch1Secret, 1UI, "", remIds, stNeg, New String() {devA.Id}))
                    Using stNeg : Assert.True(storeNeg.Save(stNeg)) : End Using
                    Dim procNeg As New ExchangeCircleRotationProcessor()
                    Dim resNeg As ExchangeCirclePickupResult = Await procNeg.ProcessPendingBoxesAsync(
                        New ExchangeCircleQueuedBox() {New ExchangeCircleQueuedBox(negBoxId, "secret", "2", 2UI, "2026-12-29T01:20:00Z", negBox.FromDeviceId, neg.GetProperty("box").GetRawText(), negBox)},
                        Nothing, storeNeg, trustNeg, devC.Id, devC.Key, scopeBytes, DateTimeOffset.UtcNow, Nothing, CancellationToken.None)
                    Assert.False(resNeg.StateChanged, name)
                    Assert.True(procNeg.IsRejected(negBoxId), name)
                    Assert.Empty(resNeg.AckedBoxIds)
                    Select Case neg.GetProperty("reason").GetString()
                        Case "forged-prev-proof"
                            Assert.Equal(ExchangeCircleBoxDecisionKind.SealedFailed, resNeg.Decisions.Single().Kind)
                        Case "sender-removed"
                            Assert.Equal(ExchangeCircleBoxDecisionKind.SenderRemoved, resNeg.Decisions.Single().Kind)
                        Case "key-changed"
                            Assert.Equal(ExchangeCircleBoxDecisionKind.KeyChanged, resNeg.Decisions.Single().Kind)
                        Case Else
                            Assert.True(False, "unexpected reason: " & neg.GetProperty("reason").GetString())
                    End Select
                Next

                ' Case C16: refusedFirstThenAcceptedAfterRefresh
                Dim c16 As JsonElement = casesEl.GetProperty("refusedFirstThenAcceptedAfterRefresh")
                Dim box16 As ExchangeSealedBox = ReadBox(c16.GetProperty("box"))
                Dim box16Id As String = c16.GetProperty("boxId").GetString()
                Dim qb16 As New ExchangeCircleQueuedBox(box16Id, "secret", "2", 2UI, "2026-12-29T01:30:00Z", box16.FromDeviceId, c16.GetProperty("box").GetRawText(), box16)
                Dim storeC16 As New ExchangeMemoryCircleStore()
                Dim trustC16 As New ExchangeMemorySealedTrustStore()
                Assert.True(trustC16.Keep(devC.Id, devA.Id, devA.Kem))
                Dim stC16 As ExchangeCircleState = Nothing
                Assert.True(ExchangeCircleState.TryCreate(circleId, epoch1Secret, 1UI, "", Nothing, stC16, New String() {devA.Id}))
                Using stC16
                    Assert.True(storeC16.Save(stC16))
                    Dim procC16 As New ExchangeCircleRotationProcessor()
                    Dim step1 As ExchangeCirclePickupResult = Await procC16.ProcessPendingBoxesAsync(
                        New ExchangeCircleQueuedBox() {qb16}, Nothing, storeC16, trustC16, devC.Id, devC.Key, scopeBytes, DateTimeOffset.UtcNow, Nothing, CancellationToken.None)
                    Assert.False(step1.StateChanged)
                    Assert.Equal(ExchangeCircleBoxDecisionKind.UntrustedSender, step1.Decisions.Single().Kind)
                    Assert.False(procC16.IsRejected(box16Id))
                    Assert.Empty(step1.AckedBoxIds)

                    Dim refreshRec As ExchangeDeviceRecord = ReadDeviceRecord(c16.GetProperty("directoryRefreshRecord"))
                    procC16.RefreshTrustedMembers(stC16, scopeBytes, New ExchangeDirectorySnapshot(2, {refreshRec}, Array.Empty(Of ExchangeResourceRecord)(), Array.Empty(Of ExchangeBroadcastRecord)()), devC.Id, trustC16, storeC16)

                    Dim step2 As ExchangeCirclePickupResult = Await procC16.ProcessPendingBoxesAsync(
                        New ExchangeCircleQueuedBox() {qb16}, Nothing, storeC16, trustC16, devC.Id, devC.Key, scopeBytes, DateTimeOffset.UtcNow, Nothing, CancellationToken.None)
                    Assert.True(step2.StateChanged)
                    Assert.Equal(ExchangeCircleBoxDecisionKind.Adopted, step2.Decisions.Single().Kind)
                    Assert.Contains(box16Id, step2.AckedBoxIds)
                End Using
            Finally
                DisposeDevices(devices)
            End Try
        End Using
    End Function

    Private Shared Function ReadVector07DeviceRecord(el As JsonElement) As ExchangeDeviceRecord
        Dim w As New ExchangeJsonWriter()
        w.BeginObject()
        w.Name("deviceId") : w.Text(el.GetProperty("deviceId").GetString())
        w.Name("deviceName") : w.Text(el.GetProperty("name").GetString())
        w.Name("product") : w.Text("fms-windows")
        w.Name("productVersion") : w.Text("1.0")
        w.Name("platform") : w.Text("windows")
        w.Name("roles") : w.BeginArray() : w.Text(ExchangeWire.RoleResourceConsumer) : w.EndArray()
        Dim isOnline As Boolean = el.GetProperty("online").GetBoolean()
        w.Name("presence") : w.Text(If(isOnline, ExchangeWire.PresenceOnline, ExchangeWire.PresenceOffline))
        w.Name("lastSeen") : w.Text("2026-12-29T16:00:00Z")
        w.Name("capabilities") : w.BeginArray()
        For Each cap As JsonElement In el.GetProperty("capabilities").EnumerateArray()
            w.Text(cap.GetString())
        Next
        w.EndArray()
        Dim keyEl As JsonElement = Nothing
        If el.TryGetProperty("e2eKey", keyEl) AndAlso keyEl.ValueKind = JsonValueKind.Object Then
            w.Name("e2eKey") : w.Raw(keyEl.GetRawText())
        End If
        Dim circleEl As JsonElement = Nothing
        If el.TryGetProperty("circle", circleEl) AndAlso circleEl.ValueKind = JsonValueKind.Object Then
            Dim parsedCircle As ExchangeCircleRecord = Nothing
            Assert.True(ExchangeCircleRecord.TryRead(circleEl, parsedCircle), "invalid circle record in vector 07")
            w.Name("circle") : w.Raw(parsedCircle.ToJson())
        End If
        w.EndObject()
        Dim rec As ExchangeDeviceRecord = Nothing
        Assert.True(ExchangeRecordReader.TryReadDevice(Encoding.UTF8.GetString(w.ToArray()), rec), "invalid vector 07 device record")
        Return rec
    End Function

    <Fact>
    Public Sub Vector_07_behind_cases_replay_C17_and_C19()
        Using doc07 As JsonDocument = LoadDoc("07-behind-and-handover.json")
            Dim circleId As String = doc07.RootElement.GetProperty("circleId").GetString()
            Dim scopeBytes As Byte() = Encoding.UTF8.GetBytes(doc07.RootElement.GetProperty("scopeBytesUtf8").GetString())
            Dim casesEl As JsonElement = doc07.RootElement.GetProperty("behind").GetProperty("cases")
            Assert.Equal(6, casesEl.GetArrayLength())

            For Each c As JsonElement In casesEl.EnumerateArray()
                Dim name As String = c.GetProperty("name").GetString()
                Dim localDeviceId As String = c.GetProperty("localDeviceId").GetString()
                Dim localEpoch As UInteger = c.GetProperty("localEpoch").GetUInt32()
                Dim localSecret As Byte() = DecodeB64U(c.GetProperty("localCircleSecret").GetString(), 32)
                Dim removedIds As New List(Of String)()
                For Each r As JsonElement In c.GetProperty("localRemovedDeviceIds").EnumerateArray()
                    removedIds.Add(r.GetString())
                Next
                Dim devices As New List(Of ExchangeDeviceRecord)()
                For Each d As JsonElement In c.GetProperty("directory").EnumerateArray()
                    devices.Add(ReadVector07DeviceRecord(d))
                Next
                Dim localState As ExchangeCircleState = Nothing
                Assert.True(ExchangeCircleState.TryCreate(circleId, localSecret, localEpoch, "", removedIds, localState), name)
                Using localState
                    Dim snap As New ExchangeDirectorySnapshot(1, devices, Array.Empty(Of ExchangeResourceRecord)(), Array.Empty(Of ExchangeBroadcastRecord)())
                    Dim actual As ExchangeCircleFallenOutCheck = ExchangeCircleLocalRepair.CheckFallenOut(
                        localState, scopeBytes, snap, localDeviceId, New ExchangeMemorySealedTrustStore())
                    Dim expected As JsonElement = c.GetProperty("expected")
                    Assert.True(expected.GetProperty("verifiedPeersAtLocalEpoch").GetInt32() = actual.VerifiedPeersAtLocalEpoch,
                                name & ": verifiedPeersAtLocalEpoch expected " & expected.GetProperty("verifiedPeersAtLocalEpoch").GetInt32().ToString() & " got " & actual.VerifiedPeersAtLocalEpoch.ToString())
                    Assert.True(expected.GetProperty("behind").GetBoolean() = actual.IsFallenOut,
                                name & ": behind expected " & expected.GetProperty("behind").GetBoolean().ToString() & " got " & actual.IsFallenOut.ToString())
                    Assert.True(expected.GetProperty("relinkNote").GetBoolean() = actual.ShowRelinkNote,
                                name & ": relinkNote expected " & expected.GetProperty("relinkNote").GetBoolean().ToString() & " got " & actual.ShowRelinkNote.ToString())
                    Assert.True(expected.GetProperty("mayGiveSecret").GetBoolean() = actual.MayGiveSecret,
                                name & ": mayGiveSecret expected " & expected.GetProperty("mayGiveSecret").GetBoolean().ToString() & " got " & actual.MayGiveSecret.ToString())
                End Using
            Next

            ' Verify olderBuildEnroll (C20/R53): all 3 steps.
            Dim obe As JsonElement = doc07.RootElement.GetProperty("olderBuildEnroll")
            Dim oldDevId As String = obe.GetProperty("deviceId").GetString()
            Dim otherMemberId As String = obe.GetProperty("otherMemberDeviceId").GetString()
            Dim stepsEl As JsonElement = obe.GetProperty("steps")
            Assert.Equal(3, stepsEl.GetArrayLength())
            Using doc00 As JsonDocument = LoadDoc("00-test-devices.json")
                Dim devs = LoadDevicesByName(doc00)
                Try
                    Dim oldDev = devs.Values.First(Function(x) String.Equals(x.Id, oldDevId, StringComparison.Ordinal))
                    Dim epoch1Secret As Byte() = DecodeB64U(doc00.RootElement.GetProperty("circle").GetProperty("epoch1Secret").GetString(), 32)
                    Dim otherState As ExchangeCircleState = Nothing
                    Assert.True(ExchangeCircleState.TryCreate(circleId, epoch1Secret, 1UI, "", Nothing, otherState))
                    Using otherState
                        For Each st As JsonElement In stepsEl.EnumerateArray()
                            Dim stepName As String = st.GetProperty("name").GetString()
                            Dim storedCircleEl As JsonElement = st.GetProperty("expectedStoredCircle")
                            Dim w As New ExchangeJsonWriter()
                            w.BeginObject()
                            w.Name("deviceId") : w.Text(oldDev.Id)
                            w.Name("deviceName") : w.Text(stepName)
                            w.Name("product") : w.Text("fms-windows")
                            w.Name("productVersion") : w.Text("0.9")
                            w.Name("platform") : w.Text("windows")
                            w.Name("roles") : w.BeginArray() : w.Text(ExchangeWire.RoleResourceConsumer) : w.EndArray()
                            w.Name("presence") : w.Text(ExchangeWire.PresenceOnline)
                            w.Name("lastSeen") : w.Text("2026-12-29T16:00:00Z")
                            w.Name("capabilities") : w.BeginArray()
                            For Each cap As JsonElement In st.GetProperty("capabilities").EnumerateArray()
                                w.Text(cap.GetString())
                            Next
                            w.EndArray()
                            w.Name("e2eKey") : w.BeginObject() : w.Name("v") : w.Number(1) : w.Name("kem") : w.Text(oldDev.Kem) : w.EndObject()
                            If storedCircleEl.ValueKind = JsonValueKind.Object Then
                                w.Name("circle") : w.Raw(storedCircleEl.GetRawText())
                            End If
                            w.EndObject()
                            Dim peerRec As ExchangeDeviceRecord = Nothing
                            Assert.True(ExchangeRecordReader.TryReadDevice(Encoding.UTF8.GetString(w.ToArray()), peerRec), stepName)

                            Dim snapStep As New ExchangeDirectorySnapshot(1, {peerRec}, Array.Empty(Of ExchangeResourceRecord)(), Array.Empty(Of ExchangeBroadcastRecord)())
                            Dim checkStep As ExchangeCircleFallenOutCheck = ExchangeCircleLocalRepair.CheckFallenOut(
                                otherState, scopeBytes, snapStep, otherMemberId, New ExchangeMemorySealedTrustStore())
                            Assert.False(checkStep.IsFallenOut, stepName)
                            Assert.Equal(st.GetProperty("expectedRelinkNoteOnOtherMember").GetBoolean(), checkStep.ShowRelinkNote)
                            Assert.True(checkStep.MayGiveSecret, stepName)

                            Dim classified As ExchangeKitMyDevice = Assert.Single(ExchangeKitClient.ClassifyMyDevices(
                                snapStep, otherMemberId, otherState, scopeBytes, New ExchangeMemorySealedTrustStore(), True))
                            If stepName = "older-build-enrolls" Then
                                Assert.Equal(ExchangeKitMyDeviceStatus.UpdateNeeded, classified.Status)
                                Assert.True(classified.InOwnCircleWithoutCapability)
                                Assert.False(classified.IsLinked)
                                Assert.False(classified.CanReceiveFiles)
                            ElseIf stepName = "newer-build-returns" Then
                                Assert.Equal(ExchangeKitMyDeviceStatus.LinkedMember, classified.Status)
                                Assert.False(classified.InOwnCircleWithoutCapability)
                                Assert.True(classified.IsLinked)
                            Else
                                Assert.Equal(ExchangeKitMyDeviceStatus.UnlinkedAccountDevice, classified.Status)
                                Assert.False(classified.InOwnCircleWithoutCapability)
                                Assert.False(classified.IsLinked)
                            End If
                        Next
                    End Using
                Finally
                    DisposeDevices(devs)
                End Try
            End Using
        End Using
    End Sub

    <Fact>
    Public Sub Vector_07_handover_orders_replay_C18()
        Using doc07 As JsonDocument = LoadDoc("07-behind-and-handover.json"),
              doc00 As JsonDocument = LoadDoc("00-test-devices.json")
            Dim scopeBytes As Byte() = Encoding.UTF8.GetBytes(doc07.RootElement.GetProperty("scopeBytesUtf8").GetString())
            Dim handover As JsonElement = doc07.RootElement.GetProperty("handover")
            Dim joinerDeviceId As String = handover.GetProperty("joinerDeviceId").GetString()

            Dim devices As New List(Of ExchangeDeviceRecord)()
            For Each d As JsonElement In handover.GetProperty("directory").EnumerateArray()
                devices.Add(ReadVector07DeviceRecord(d))
            Next
            Dim snap As New ExchangeDirectorySnapshot(1, devices, Array.Empty(Of ExchangeResourceRecord)(), Array.Empty(Of ExchangeBroadcastRecord)())

            Dim devs = LoadDevicesByName(doc00)
            Try
                Dim joiner = devs.Values.First(Function(x) String.Equals(x.Id, joinerDeviceId, StringComparison.Ordinal))
                Dim answersByInviter As New Dictionary(Of String, ExchangeCircleLocalJoinReply)(StringComparer.Ordinal)
                For Each a As JsonElement In handover.GetProperty("answers").EnumerateArray()
                    Dim invId As String = a.GetProperty("inviterDeviceId").GetString()
                    Dim invKem As String = a.GetProperty("inviterKem").GetString()
                    Dim linkId As String = a.GetProperty("linkId").GetString()
                    Dim box As ExchangeSealedBox = Nothing
                    Assert.True(ExchangeSealedBox.TryRead(a.GetProperty("box"), box), "invalid box for " & invId)
                    Dim reply As New ExchangeCircleLocalJoinReply(linkId, invId, invKem, Encoding.UTF8.GetString(scopeBytes), box)

                    ' Confirm vector box decrypts to expected clear payload.
                    Using opened As ExchangeCircleJoinOpenResult = ExchangeCircleBoxes.OpenJoinBox(
                        reply.Box, joinerDeviceId, joiner.Key, reply.LinkId, invId,
                        Function(fromId) If(String.Equals(fromId, invId, StringComparison.Ordinal), invKem, Nothing))
                        Assert.True(opened.Succeeded)
                        Dim expClear As JsonElement = a.GetProperty("expectedClearPayload")
                        Assert.Equal(expClear.GetProperty("circleId").GetString(), opened.Payload.CircleId)
                        Assert.Equal(expClear.GetProperty("epoch").GetUInt32(), opened.Payload.Epoch)
                        Assert.Equal(ExchangeCircleConstants.MethodLocal, opened.Payload.Method)
                        Assert.Equal("", opened.Payload.Proof)
                    End Using

                    answersByInviter(invId) = reply
                Next

                Dim ordersEl As JsonElement = handover.GetProperty("orders")
                Assert.Equal(3, ordersEl.GetArrayLength())
                For Each ord As JsonElement In ordersEl.EnumerateArray()
                    Dim name As String = ord.GetProperty("name").GetString()
                    Dim orderedReplies As New List(Of ExchangeCircleLocalJoinReply)()
                    For Each invEl As JsonElement In ord.GetProperty("order").EnumerateArray()
                        orderedReplies.Add(answersByInviter(invEl.GetString()))
                    Next

                    Dim pick As ExchangeCircleLocalHandoverPickResult = ExchangeCircleLocalHandoverClient.SelectBestLocalJoinReply(
                        orderedReplies, scopeBytes, joinerDeviceId, joiner.Key, New ExchangeMemorySealedTrustStore(), snap)
                    Dim expInvEl As JsonElement = ord.GetProperty("expectedAcceptedInviterDeviceId")
                    If expInvEl.ValueKind = JsonValueKind.Null Then
                        Assert.False(pick.Succeeded, name)
                        Assert.Equal(ExchangeCircleLocalHandoverPickOutcome.AllBehindDirectory, pick.Outcome)
                        Assert.Null(pick.Reply)

                        Dim droppedReply As ExchangeCircleLocalJoinReply = orderedReplies(0)
                        Dim refusedStore As New ExchangeMemoryCircleStore()
                        Dim refusedTrust As New ExchangeMemorySealedTrustStore()
                        Using commitRefused As ExchangeCircleJoinCompleteResult = ExchangeCircleLocalHandoverClient.VerifyAndCommitLocalJoin(
                            droppedReply, scopeBytes, joinerDeviceId, joiner.Key, refusedTrust, refusedStore, snap)
                            Assert.False(commitRefused.Succeeded, name)
                            Assert.Equal(ExchangeCircleJoinCompleteOutcome.BehindDirectory, commitRefused.Outcome)
                            Assert.False(refusedStore.Exists())
                            Assert.Equal("", refusedTrust.TryGet(joinerDeviceId, droppedReply.InviterDeviceId))
                        End Using
                    Else
                        Dim expInv As String = expInvEl.GetString()
                        Dim expEpoch As UInteger = ord.GetProperty("expectedEpoch").GetUInt32()
                        Assert.True(pick.Succeeded, name)
                        Assert.Equal(expInv, pick.Reply.InviterDeviceId)
                        Assert.Equal(expEpoch, pick.Epoch)

                        Dim okStore As New ExchangeMemoryCircleStore()
                        Dim okTrust As New ExchangeMemorySealedTrustStore()
                        Using commitOk As ExchangeCircleJoinCompleteResult = ExchangeCircleLocalHandoverClient.VerifyAndCommitLocalJoin(
                            pick.Reply, scopeBytes, joinerDeviceId, joiner.Key, okTrust, okStore, snap)
                            Assert.True(commitOk.Succeeded, name)
                            Assert.Equal(ExchangeCircleJoinCompleteOutcome.Joined, commitOk.Outcome)
                            Assert.Equal(expEpoch, commitOk.State.Epoch)
                            Assert.True(okStore.Exists())
                        End Using
                    End If
                Next
            Finally
                DisposeDevices(devs)
            End Try
        End Using
    End Sub

    <Fact>
    Public Async Function Vector_08_rejoin_after_removal_replays_C21_C22_C23() As Task
        Using doc08 As JsonDocument = LoadDoc("08-rejoin-after-removal.json"),
              doc00 As JsonDocument = LoadDoc("00-test-devices.json")
            Dim root As JsonElement = doc08.RootElement
            Dim circleId As String = root.GetProperty("circleId").GetString()
            Dim scopeBytes As Byte() = Encoding.UTF8.GetBytes(root.GetProperty("scopeBytesUtf8").GetString())
            Dim epoch1Secret As Byte() = DecodeB64U(doc00.RootElement.GetProperty("circle").GetProperty("epoch1Secret").GetString(), 32)
            Dim epoch2Secret As Byte() = DecodeB64U(root.GetProperty("epoch2Secret").GetString(), 32)
            Dim epoch3Secret As Byte() = DecodeB64U(root.GetProperty("epoch3Secret").GetString(), 32)

            Dim devs = LoadDevicesByName(doc00)
            Dim freshList As New List(Of ExchangeDeviceKey)()
            Try
                For Each ad As JsonElement In root.GetProperty("additionalDevices").EnumerateArray()
                    Dim adName As String = ad.GetProperty("name").GetString()
                    Dim adId As String = ad.GetProperty("deviceId").GetString()
                    Dim adPriv As Byte() = Convert.FromHexString(ad.GetProperty("privateKey").GetString())
                    Dim adKem As String = ad.GetProperty("e2eKey").GetProperty("kem").GetString()
                    Dim adIk As String = ad.GetProperty("kemSha256").GetString()
                    Dim adCc As String = ad.GetProperty("checkCode").GetString()
                    Dim adKey As ExchangeDeviceKey = ExchangeDeviceKey.FromPrivateScalar(adPriv)
                    Assert.NotNull(adKey)
                    freshList.Add(adKey)
                    devs(adName) = (adId, adKey, adKem, adIk, adCc)
                Next

                Dim devA = devs("dev-pc-a")
                Dim devOldD = devs("dev-removed-d")
                Dim devFresh = devs("dev-removed-d-rejoined")
                Dim devC = devs("dev-tablet-c")

                ' --- C21 / R54: rejoinWithFreshIdentity ---
                Dim c21 As JsonElement = root.GetProperty("rejoinWithFreshIdentity")
                Assert.NotEqual(c21.GetProperty("removedOldDeviceId").GetString(), c21.GetProperty("rejoinedFreshDeviceId").GetString())
                Assert.NotEqual(devOldD.Kem, devFresh.Kem)

                Dim remRot As JsonElement = c21.GetProperty("removalRotation")
                Dim remBox As ExchangeSealedBox = ReadBox(remRot.GetProperty("box"))
                Using oldOpen As ExchangeCircleSecretOpenResult = ExchangeCircleBoxes.OpenSecretBox(
                    remBox, devOldD.Id, devOldD.Key, 2UI, circleId, Function(id) If(id = devA.Id, devA.Kem, Nothing))
                    Assert.Equal(ExchangeCircleBoxOpenOutcome.NoEntry, oldOpen.Outcome)
                End Using

                Dim reJoin As JsonElement = c21.GetProperty("explicitRejoin")
                Dim reJoinBox As ExchangeSealedBox = ReadBox(reJoin.GetProperty("box"))
                Dim linkVal As ExchangeLinkStringValue = Nothing
                Assert.True(ExchangeLinkString.Parse(reJoin.GetProperty("fmslink1").GetString()).Succeeded)
                linkVal = ExchangeLinkString.Parse(reJoin.GetProperty("fmslink1").GetString()).Value
                Using linkVal
                    Using openedJoin As ExchangeCircleJoinOpenResult = ExchangeCircleBoxes.OpenJoinBox(
                        reJoinBox, devFresh.Id, devFresh.Key, reJoin.GetProperty("linkId").GetString(), devA.Id,
                        Function(id) If(id = devA.Id, devA.Kem, Nothing))
                        Assert.True(openedJoin.Succeeded)
                        Assert.Equal(2UI, openedJoin.Payload.Epoch)
                        Assert.Equal(circleId, openedJoin.Payload.CircleId)
                    End Using
                End Using

                Dim freshState2 As ExchangeCircleState = Nothing
                Assert.True(ExchangeCircleState.TryCreate(circleId, epoch2Secret, 2UI, "", Nothing, freshState2))
                Using freshState2
                    Dim builtRec As ExchangeCircleRecord = ExchangeCircleCrypto.BuildCircleRecord(freshState2, scopeBytes, devFresh.Id, devFresh.Kem)
                    Dim expRec As JsonElement = reJoin.GetProperty("rejoinedFreshDirectoryCircle")
                    Assert.Equal(expRec.GetProperty("tag").GetString(), builtRec.Tag)
                End Using

                Dim subRot As JsonElement = c21.GetProperty("subsequentRemoval")
                Dim subBox As ExchangeSealedBox = ReadBox(subRot.GetProperty("box"))
                Using freshOpen3 As ExchangeCircleSecretOpenResult = ExchangeCircleBoxes.OpenSecretBox(
                    subBox, devFresh.Id, devFresh.Key, 3UI, circleId, Function(id) If(id = devA.Id, devA.Kem, Nothing))
                    Assert.True(freshOpen3.Succeeded)
                    Assert.Equal(epoch3Secret, freshOpen3.Payload.CopyCircleSecret())
                End Using
                Using oldOpen3 As ExchangeCircleSecretOpenResult = ExchangeCircleBoxes.OpenSecretBox(
                    subBox, devOldD.Id, devOldD.Key, 3UI, circleId, Function(id) If(id = devA.Id, devA.Kem, Nothing))
                    Assert.Equal(ExchangeCircleBoxOpenOutcome.NoEntry, oldOpen3.Outcome)
                End Using

                ' --- C22 / R55: tagVerifiedDirectoryHealing ---
                Dim c22 As JsonElement = root.GetProperty("tagVerifiedDirectoryHealing")
                Dim localDevId As String = c22.GetProperty("localDeviceId").GetString()
                Dim localRemoved As New List(Of String)()
                For Each r As JsonElement In c22.GetProperty("localRemovedDeviceIds").EnumerateArray()
                    localRemoved.Add(r.GetString())
                Next

                ' 1. validStrictLocalEpochHeal
                Dim validCase As JsonElement = c22.GetProperty("validStrictLocalEpochHeal")
                Dim peerValid As ExchangeDeviceRecord = ReadVector07DeviceRecord(validCase.GetProperty("directoryPeer"))
                Dim trustValid As New ExchangeMemorySealedTrustStore()
                For Each p As JsonProperty In validCase.GetProperty("pinnedKeys").EnumerateObject()
                    Assert.True(trustValid.Keep(localDevId, p.Name, p.Value.GetString()))
                Next
                Dim localState2 As ExchangeCircleState = Nothing
                Assert.True(ExchangeCircleState.TryCreate(circleId, epoch2Secret, 2UI, "", localRemoved, localState2, Nothing, 1UI, epoch1Secret, Array.Empty(Of String)()))
                Using localState2
                    Assert.Equal(ExchangeCircleHealOutcome.Healed,
                                 ExchangeCircleRotation.EvaluateDirectoryHeal(localState2, scopeBytes, peerValid, localDevId, trustValid))
                    Dim memStore As New ExchangeMemoryCircleStore()
                    Assert.True(memStore.Save(localState2))
                    Dim proc As New ExchangeCircleRotationProcessor()
                    Dim snapValid As New ExchangeDirectorySnapshot(2, {peerValid}, Array.Empty(Of ExchangeResourceRecord)(), Array.Empty(Of ExchangeBroadcastRecord)())
                    Dim healed = proc.RefreshTrustedMembersAndHeal(localState2, scopeBytes, snapValid, localDevId, trustValid, memStore)
                    Assert.Equal(New String() {peerValid.DeviceId}, healed)
                    Dim afterHeal As ExchangeCircleState = Nothing
                    Assert.True(memStore.TryLoad(afterHeal))
                    Using afterHeal
                        Assert.DoesNotContain(peerValid.DeviceId, afterHeal.RemovedDeviceIds)
                        Assert.Contains(peerValid.DeviceId, afterHeal.TrustedMemberIds)
                    End Using
                End Using

                ' 2. explicitOobInviterLift
                Dim oobCase As JsonElement = c22.GetProperty("explicitOobInviterLift")
                Dim oobJoinerId As String = oobCase.GetProperty("joinerDeviceId").GetString()
                Dim oobStore As New ExchangeMemoryCircleStore()
                Dim oobState As ExchangeCircleState = Nothing
                Assert.True(ExchangeCircleState.TryCreate(circleId, epoch2Secret, 2UI, "", New String() {oobJoinerId}, oobState, Nothing, 1UI, epoch1Secret, New String() {oobJoinerId}))
                Using oobState
                    Assert.True(oobStore.Save(oobState))
                    Dim procOob As New ExchangeCircleRotationProcessor()
                    Assert.True(procOob.LiftRemovedAndTrustMember(oobJoinerId, oobStore))
                    Dim afterOob As ExchangeCircleState = Nothing
                    Assert.True(oobStore.TryLoad(afterOob))
                    Using afterOob
                        Assert.DoesNotContain(oobJoinerId, afterOob.RemovedDeviceIds)
                        Assert.DoesNotContain(oobJoinerId, afterOob.PendingEvictionDeviceIds)
                        Assert.Contains(oobJoinerId, afterOob.TrustedMemberIds)
                    End Using
                End Using

                ' 3. All 5 negative cases
                For Each neg As JsonElement In c22.GetProperty("negative").EnumerateArray()
                    Dim negName As String = neg.GetProperty("name").GetString()
                    Dim reason As String = neg.GetProperty("reason").GetString()
                    If reason = "sender-removed" Then
                        Dim negBox As ExchangeSealedBox = ReadBox(neg.GetProperty("box"))
                        Dim negBoxId As String = neg.GetProperty("boxId").GetString()
                        Dim negStore As New ExchangeMemoryCircleStore()
                        Dim negTrust As New ExchangeMemorySealedTrustStore()
                        Dim negState As ExchangeCircleState = Nothing
                        Assert.True(ExchangeCircleState.TryCreate(circleId, epoch2Secret, 2UI, "", localRemoved, negState, Nothing, 1UI, epoch1Secret, Array.Empty(Of String)()))
                        Using negState
                            Assert.True(negStore.Save(negState))
                            Dim procNeg As New ExchangeCircleRotationProcessor()
                            Dim qb As New ExchangeCircleQueuedBox(negBoxId, "secret", "3", 3UI, "2026-12-30T10:15:00Z", negBox.FromDeviceId, neg.GetProperty("box").GetRawText(), negBox)
                            Dim pickup As ExchangeCirclePickupResult = Await procNeg.ProcessPendingBoxesAsync(
                                New ExchangeCircleQueuedBox() {qb}, Nothing, negStore, negTrust, devA.Id, devA.Key, scopeBytes, DateTimeOffset.UtcNow, Nothing, CancellationToken.None)
                            Assert.False(pickup.StateChanged, negName)
                            Assert.True(procNeg.IsRejected(negBoxId), negName)
                            Assert.Equal(ExchangeCircleBoxDecisionKind.SenderRemoved, pickup.Decisions.Single().Kind)
                        End Using
                    Else
                        Dim negPeer As ExchangeDeviceRecord = ReadVector07DeviceRecord(neg.GetProperty("directoryPeer"))
                        Dim negTrust As New ExchangeMemorySealedTrustStore()
                        For Each p As JsonProperty In neg.GetProperty("pinnedKeys").EnumerateObject()
                            Assert.True(negTrust.Keep(localDevId, p.Name, p.Value.GetString()))
                        Next
                        Dim pendingList As New List(Of String)()
                        For Each pid As JsonElement In neg.GetProperty("localPendingEvictionDeviceIds").EnumerateArray()
                            pendingList.Add(pid.GetString())
                        Next
                        Dim negState As ExchangeCircleState = Nothing
                        Assert.True(ExchangeCircleState.TryCreate(circleId, epoch2Secret, 2UI, "", localRemoved, negState, Nothing, 1UI, epoch1Secret, pendingList))
                        Using negState
                            Dim actualOutcome As ExchangeCircleHealOutcome = ExchangeCircleRotation.EvaluateDirectoryHeal(
                                negState, scopeBytes, negPeer, localDevId, negTrust)
                            Select Case reason
                                Case "epoch-not-local"
                                    Assert.Equal(ExchangeCircleHealOutcome.EpochNotLocal, actualOutcome)
                                Case "bad-tag"
                                    Assert.Equal(ExchangeCircleHealOutcome.InvalidTag, actualOutcome)
                                Case "pending-eviction"
                                    Assert.Equal(ExchangeCircleHealOutcome.PendingEviction, actualOutcome)
                                Case "key-changed"
                                    Assert.Equal(ExchangeCircleHealOutcome.KeyChanged, actualOutcome)
                                Case Else
                                    Assert.True(False, "unexpected reason: " & reason)
                            End Select
                        End Using
                    End If
                Next

                ' --- C23 / R56: silentLocalHandoverRefusesRemoved ---
                Dim c23 As JsonElement = root.GetProperty("silentLocalHandoverRefusesRemoved")
                Dim pacer As New ExchangeCircleLocalRepairPacer()
                pacer.RecordRemoved(circleId)
                Assert.True(pacer.StoppedForRemoved)
                Assert.True(pacer.IsStoppedForRemoved(circleId))
                Assert.False(pacer.CanAttemptNow(circleId, 2UI))
                Assert.Equal(ExchangeCircleLocalRepairPaceDecision.Throttled, pacer.TryBeginAttempt(circleId, 3UI))
                Assert.True(pacer.CanAttemptNow(ExchangeIds.NewId(), 1UI))
            Finally
                DisposeDevices(devs)
            End Try
        End Using
    End Function

End Class
#End If
