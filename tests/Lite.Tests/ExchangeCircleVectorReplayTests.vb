#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System
Imports System.Collections.Generic
Imports System.IO
Imports System.Security.Cryptography
Imports System.Text
Imports System.Text.Json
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
            "05-password-change-keep-devices.json"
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

End Class
#End If
