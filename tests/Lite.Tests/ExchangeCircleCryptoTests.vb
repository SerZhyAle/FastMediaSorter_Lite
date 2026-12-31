#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System
Imports System.Collections.Generic
Imports System.Drawing
Imports System.IO
Imports System.Security.Cryptography
Imports System.Text
Imports System.Text.Json
Imports System.Threading
Imports System.Threading.Tasks
Imports Xunit
Imports ZXing
Imports ZXing.Common
Imports ZXing.Windows.Compatibility

Public Class ExchangeCircleCryptoTests

    Private Shared Function NewCircleState(Optional epoch As UInteger = 1UI, Optional boxHash As String = "",
                                           Optional removed As IEnumerable(Of String) = Nothing) As ExchangeCircleState
        Dim state As ExchangeCircleState = Nothing
        Dim circleId As String = ExchangeCircleCrypto.EncodeBase64Url(RandomNumberGenerator.GetBytes(16))
        Dim secret As Byte() = RandomNumberGenerator.GetBytes(32)
        Assert.True(ExchangeCircleState.TryCreate(circleId, secret, epoch, boxHash, removed, state))
        Return state
    End Function

    <Fact>
    Public Sub Server_and_drive_scope_bytes_normalize_and_reject_invalid_inputs()
        Dim serverScope As Byte() = Nothing
        Assert.True(ExchangeCircleCrypto.TryBuildServerScope("EXCHANGE.Example.TEST:8443", "fallback.test:443", "Alice", serverScope))
        Assert.Equal("server/exchange.example.test:8443/alice", Encoding.UTF8.GetString(serverScope))

        Dim fallbackScope As Byte() = Nothing
        Assert.True(ExchangeCircleCrypto.TryBuildServerScope("", "[2001:0db8::0001]:443", "bob_1", fallbackScope))
        Assert.Equal("server/[2001:db8::1]:443/bob_1", Encoding.UTF8.GetString(fallbackScope))

        Dim driveScope As Byte() = ExchangeCircleCrypto.DriveScope()
        Assert.Equal(5, driveScope.Length)
        Assert.Equal("drive", Encoding.ASCII.GetString(driveScope))

        Dim bad As Byte() = Nothing
        Assert.False(ExchangeCircleCrypto.TryBuildServerScope("", "", "alice", bad))
        Assert.False(ExchangeCircleCrypto.TryBuildServerScope("exchange.test:8443", "", "", bad))
        Assert.False(ExchangeCircleCrypto.TryBuildServerScope("exchange.test/path:8443", "", "alice", bad))
        Assert.False(ExchangeCircleCrypto.TryBuildServerScope("exchange.test:8443", "", "a/b", bad))
        Assert.False(ExchangeCircleCrypto.TryBuildServerScope("exchange.test:0", "", "alice", bad))
    End Sub

    <Fact>
    Public Sub Strict_base64url_and_lp_framing_enforce_canonical_rules()
        Dim raw As Byte() = New Byte() {0, 1, 2, 253, 254, 255}
        Dim enc As String = ExchangeCircleCrypto.EncodeBase64Url(raw)
        Dim dec As Byte() = Nothing
        Assert.True(ExchangeCircleCrypto.TryDecodeBase64Url(enc, raw.Length, dec))
        Assert.Equal(raw, dec)

        Assert.False(ExchangeCircleCrypto.TryDecodeBase64Url(enc & "=", dec))
        Assert.False(ExchangeCircleCrypto.TryDecodeBase64Url("AA+B", dec))
        Assert.False(ExchangeCircleCrypto.TryDecodeBase64Url("AA/B", dec))
        Assert.False(ExchangeCircleCrypto.TryDecodeBase64Url("A", dec))
        Assert.False(ExchangeCircleCrypto.TryDecodeBase64Url("AB", dec)) ' non-zero trailing bits
        Assert.False(ExchangeCircleCrypto.TryDecodeBase64Url(" AA ", dec))
        Assert.False(ExchangeCircleCrypto.TryDecodeBase64Url(enc, raw.Length + 1, dec))

        Dim lpEmpty As Byte() = ExchangeCircleCrypto.LengthPrefix(Array.Empty(Of Byte)())
        Assert.Equal(New Byte() {0, 0}, lpEmpty)
        Dim lpThree As Byte() = ExchangeCircleCrypto.LengthPrefix(New Byte() {&H11, &H22, &H33})
        Assert.Equal(New Byte() {0, 3, &H11, &H22, &H33}, lpThree)
        Assert.Throws(Of ArgumentOutOfRangeException)(Function() ExchangeCircleCrypto.LengthPrefix(New Byte(65535) {}))
    End Sub

    <Fact>
    Public Sub Circle_record_round_trips_ignores_unknown_members_and_enforces_256_byte_limit()
        Using state As ExchangeCircleState = NewCircleState(3UI)
            Using key As ExchangeDeviceKey = ExchangeDeviceKey.Generate()
                Dim scope As Byte() = Encoding.UTF8.GetBytes("server/example.test:8443/alice")
                Dim rec As ExchangeCircleRecord = ExchangeCircleCrypto.BuildCircleRecord(state, scope, ExchangeIds.NewId(), key.PublicKey)
                Dim json As String = rec.ToJson()
                Assert.True(Encoding.UTF8.GetByteCount(json) <= ExchangeCircleConstants.MaxCircleRecordJsonBytes)
                Assert.Equal("ExchangeCircleRecord", rec.ToString())

                Dim parsed As ExchangeCircleRecord = Nothing
                Assert.True(ExchangeCircleRecord.TryParse(json, parsed))
                Assert.Equal(rec.Version, parsed.Version)
                Assert.Equal(rec.Id, parsed.Id)
                Assert.Equal(rec.Epoch, parsed.Epoch)
                Assert.Equal(rec.Tag, parsed.Tag)

                Dim withExtra As String = "{""v"":1,""id"":""" & rec.Id & """,""epoch"":3,""tag"":""" & rec.Tag & """,""extra"":123}"
                Assert.True(ExchangeCircleRecord.TryParse(withExtra, parsed))

                Dim oversized As String = "{""v"":1,""id"":""" & rec.Id & """,""epoch"":3,""tag"":""" & rec.Tag & """,""pad"":""" & New String("x"c, 220) & """}"
                Assert.False(ExchangeCircleRecord.TryParse(oversized, parsed))
            End Using
        End Using
    End Sub

    <Fact>
    Public Sub Verify_member_covers_all_ten_statuses()
        Dim scope As Byte() = Encoding.UTF8.GetBytes("server/example.test:8443/alice")
        Dim devId As String = ExchangeIds.NewId()
        Dim bothCaps As String() = {"e2e-v1", "circle-v1"}
        Using state As ExchangeCircleState = NewCircleState(2UI)
            Using key As ExchangeDeviceKey = ExchangeDeviceKey.Generate()
                Dim validRec As ExchangeCircleRecord = ExchangeCircleCrypto.BuildCircleRecord(state, scope, devId, key.PublicKey)

                Assert.Equal(ExchangeCircleMemberStatus.Verified,
                             ExchangeCircleCrypto.VerifyMember(state, scope, devId, key.Kem, bothCaps, False, validRec))
                Assert.Equal(ExchangeCircleMemberStatus.MissingE2eCapability,
                             ExchangeCircleCrypto.VerifyMember(state, scope, devId, key.Kem, New String() {"circle-v1"}, False, validRec))
                Assert.Equal(ExchangeCircleMemberStatus.MissingCircleCapability,
                             ExchangeCircleCrypto.VerifyMember(state, scope, devId, key.Kem, New String() {"e2e-v1"}, False, validRec))
                Assert.Equal(ExchangeCircleMemberStatus.KeyChanged,
                             ExchangeCircleCrypto.VerifyMember(state, scope, devId, key.Kem, bothCaps, True, validRec))
                Assert.Equal(ExchangeCircleMemberStatus.InvalidKem,
                             ExchangeCircleCrypto.VerifyMember(state, scope, devId, "not-a-kem", bothCaps, False, validRec))
                Assert.Equal(ExchangeCircleMemberStatus.MissingCircleRecord,
                             ExchangeCircleCrypto.VerifyMember(state, scope, devId, key.Kem, bothCaps, False, Nothing))
                Assert.Equal(ExchangeCircleMemberStatus.UnsupportedVersion,
                             ExchangeCircleCrypto.VerifyMember(state, scope, devId, key.Kem, bothCaps, False,
                                                               New ExchangeCircleRecord(2, validRec.Id, validRec.Epoch, validRec.Tag)))
                Assert.Equal(ExchangeCircleMemberStatus.CircleIdMismatch,
                             ExchangeCircleCrypto.VerifyMember(state, scope, devId, key.Kem, bothCaps, False,
                                                               New ExchangeCircleRecord(1, ExchangeIds.NewId(), validRec.Epoch, validRec.Tag)))
                Assert.Equal(ExchangeCircleMemberStatus.EpochMismatch,
                             ExchangeCircleCrypto.VerifyMember(state, scope, devId, key.Kem, bothCaps, False,
                                                               New ExchangeCircleRecord(1, validRec.Id, 1UI, validRec.Tag)))

                Dim badTagBytes As Byte() = Nothing
                Assert.True(ExchangeCircleCrypto.TryDecodeBase64Url(validRec.Tag, 32, badTagBytes))
                badTagBytes(0) = CByte(badTagBytes(0) Xor &HFF)
                Assert.Equal(ExchangeCircleMemberStatus.TagMismatch,
                             ExchangeCircleCrypto.VerifyMember(state, scope, devId, key.Kem, bothCaps, False,
                                                               New ExchangeCircleRecord(1, validRec.Id, validRec.Epoch, ExchangeCircleCrypto.EncodeBase64Url(badTagBytes))))
            End Using
        End Using
    End Sub

    <Fact>
    Public Sub Box_hash_rejects_duplicate_recipients_and_is_order_invariant()
        Using sender As ExchangeDeviceKey = ExchangeDeviceKey.Generate()
            Using r1 As ExchangeDeviceKey = ExchangeDeviceKey.Generate()
                Using r2 As ExchangeDeviceKey = ExchangeDeviceKey.Generate()
                    Dim id1 As String = "AAAAAAAAAAAAAAAAAAAAAA"
                    Dim id2 As String = "BBBBBBBBBBBBBBBBBBBBBB"
                    Dim payload As New ExchangeCircleSecretPayload(1, ExchangeIds.NewId(), 2UI, 1UI, RandomNumberGenerator.GetBytes(32), New String() {}, "2026-12-26T12:00:00Z")
                    Dim sealed As ExchangeCircleBoxSealResult = ExchangeCircleBoxes.SealSecretBox(
                        payload, ExchangeIds.NewId(), sender,
                        New ExchangeSealedRecipient() {New ExchangeSealedRecipient(id1, r1.Kem), New ExchangeSealedRecipient(id2, r2.Kem)})
                    Assert.True(sealed.Succeeded)

                    Dim h1 As String = ""
                    Assert.True(ExchangeCircleCrypto.TryComputeBoxHashHex(sealed.Box, h1))
                    Assert.Equal(sealed.BoxHashHex, h1)

                    Dim reversedBox As New ExchangeSealedBox(
                        sealed.Box.Version, sealed.Box.FromDeviceId, sealed.Box.FromKey, sealed.Box.Nonce, sealed.Box.Ciphertext,
                        New ExchangeSealedBoxKey() {sealed.Box.Keys(1), sealed.Box.Keys(0)})
                    Dim h2 As String = ""
                    Assert.True(ExchangeCircleCrypto.TryComputeBoxHashHex(reversedBox, h2))
                    Assert.Equal(h1, h2)

                    Dim dupBox As New ExchangeSealedBox(
                        sealed.Box.Version, sealed.Box.FromDeviceId, sealed.Box.FromKey, sealed.Box.Nonce, sealed.Box.Ciphertext,
                        New ExchangeSealedBoxKey() {sealed.Box.Keys(0), sealed.Box.Keys(0)})
                    Dim hDup As String = ""
                    Assert.False(ExchangeCircleCrypto.TryComputeBoxHashHex(dupBox, hDup))
                End Using
            End Using
        End Using
    End Sub

    <Fact>
    Public Sub Fmslink1_codec_writer_order_version_refusal_file_rules_and_secret_holder()
        Dim lid As String = ExchangeIds.NewId()
        Dim lsBytes As Byte() = RandomNumberGenerator.GetBytes(32)
        Dim inv As String = ExchangeIds.NewId()
        Dim ik As String = ""
        Using invKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate()
            ik = ExchangeCircleCrypto.KemSha256Base64Url(invKey.PublicKey)
        End Using
        Dim fp As String = "SHA256:" & Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd("="c)
        Dim exp As Long = 1798287000L

        Using val As New ExchangeLinkStringValue(
            ExchangeLinkTransport.Server, "exchange.example.test:8443", fp, "alice", "ABCD2345",
            lid, ExchangeCircleSecretHolder.FromBytes(lsBytes), inv, ik, exp)
            Assert.Equal("ExchangeLinkStringValue", val.ToString())
            Assert.Equal("ExchangeCircleSecretHolder", val.LinkSecret.ToString())

            Dim refusal As ExchangeLinkStringResult = Nothing
            Dim text As String = ExchangeLinkString.Format(val, refusal)
            Assert.NotNull(text)
            Assert.StartsWith("FMSLINK1:x=", text, StringComparison.Ordinal)
            Assert.True(text.IndexOf("&fp=", StringComparison.Ordinal) > text.IndexOf("x=", StringComparison.Ordinal))
            Assert.True(text.IndexOf("&u=", StringComparison.Ordinal) > text.IndexOf("&fp=", StringComparison.Ordinal))
            Assert.True(text.IndexOf("&c=", StringComparison.Ordinal) > text.IndexOf("&u=", StringComparison.Ordinal))
            Assert.True(text.IndexOf("&lid=", StringComparison.Ordinal) > text.IndexOf("&c=", StringComparison.Ordinal))
            Assert.True(text.IndexOf("&ls=", StringComparison.Ordinal) > text.IndexOf("&lid=", StringComparison.Ordinal))
            Assert.True(text.IndexOf("&inv=", StringComparison.Ordinal) > text.IndexOf("&ls=", StringComparison.Ordinal))
            Assert.True(text.IndexOf("&ik=", StringComparison.Ordinal) > text.IndexOf("&inv=", StringComparison.Ordinal))
            Assert.True(text.IndexOf("&exp=", StringComparison.Ordinal) > text.IndexOf("&ik=", StringComparison.Ordinal))

            ' Parse tolerates BOM, outer whitespace, and unknown keys.
            Dim parsed As ExchangeLinkStringResult = ExchangeLinkString.Parse(ChrW(&HFEFF) & "  " & text & "&future=ok  " & vbLf)
            Assert.True(parsed.Succeeded)
            Using parsed.Value
                Assert.Equal(ExchangeLinkTransport.Server, parsed.Value.Transport)
                Assert.Equal("exchange.example.test:8443", parsed.Value.Endpoint)
                Assert.Equal(fp, parsed.Value.Fingerprint)
                Assert.Equal("alice", parsed.Value.Login)
                Assert.Equal("ABCD2345", parsed.Value.PairingCode)
                Assert.Equal(lid, parsed.Value.LinkId)
                Assert.Equal(inv, parsed.Value.InviterDeviceId)
                Assert.Equal(ik, parsed.Value.InviterKeySha256)
                Assert.Equal(exp, parsed.Value.ExpiresAtUnix)
                Assert.False(parsed.Value.IsExpired(exp))
                Assert.True(parsed.Value.IsExpired(exp + 1L))

                ' Single-use secret holder zeroes after consume.
                Dim consumed As Byte() = parsed.Value.LinkSecret.ConsumeBytes()
                Assert.Equal(lsBytes, consumed)
                Assert.True(parsed.Value.LinkSecret.IsErased)
                Assert.Equal(0, parsed.Value.LinkSecret.Length)
                Assert.Null(parsed.Value.LinkSecret.CopyBytes())
                Assert.Null(parsed.Value.LinkSecret.ConsumeBytes())
            End Using

            ' File write / read / delete round-trip.
            Dim dir As String = Path.Combine(Path.GetTempPath(), "fms-link-test-" & Guid.NewGuid().ToString("N"))
            Dim filePath As String = Path.Combine(dir, "invite.fmslink")
            Try
                Assert.True(ExchangeLinkString.TryWriteFile(filePath, val, refusal))
                Dim rawBytes As Byte() = File.ReadAllBytes(filePath)
                Assert.False(rawBytes.Length >= 3 AndAlso rawBytes(0) = &HEF AndAlso rawBytes(1) = &HBB AndAlso rawBytes(2) = &HBF)
                Assert.NotEqual(CByte(10), rawBytes(rawBytes.Length - 1))

                Dim fromFile As ExchangeLinkStringResult = ExchangeLinkString.TryReadFile(filePath)
                Assert.True(fromFile.Succeeded)
                fromFile.Value.Dispose()

                Assert.True(ExchangeLinkString.TryDeleteFile(filePath))
                Assert.False(File.Exists(filePath))
            Finally
                If Directory.Exists(dir) Then Directory.Delete(dir, True)
            End Try

            ' Drive transport writer starts with t=drive.
            Using driveVal As New ExchangeLinkStringValue(
                ExchangeLinkTransport.Drive, "", "", "", "",
                lid, ExchangeCircleSecretHolder.FromBytes(lsBytes), inv, ik, exp)
                Dim driveText As String = ExchangeLinkString.Format(driveVal, refusal)
                Assert.StartsWith("FMSLINK1:t=drive&lid=", driveText, StringComparison.Ordinal)
                Dim driveParsed As ExchangeLinkStringResult = ExchangeLinkString.Parse(driveText)
                Assert.True(driveParsed.Succeeded)
                Assert.Equal(ExchangeLinkTransport.Drive, driveParsed.Value.Transport)
                driveParsed.Value.Dispose()
            End Using

            ' Reject FMSLINK2:+ with format-unsupported.
            Dim r2 As ExchangeLinkStringResult = ExchangeLinkString.Parse("FMSLINK2:lid=" & lid)
            Assert.False(r2.Succeeded)
            Assert.Equal(ExchangeLinkStringReason.FormatUnsupported, r2.Reason)

            Dim r10 As ExchangeLinkStringResult = ExchangeLinkString.Parse("FMSLINK10:lid=" & lid)
            Assert.False(r10.Succeeded)
            Assert.Equal(ExchangeLinkStringReason.FormatUnsupported, r10.Reason)

            ' Reject internal whitespace, >512 chars, repeated key, >4096 file bytes, multi-line file.
            Assert.Equal(ExchangeLinkStringReason.Whitespace, ExchangeLinkString.Parse(text.Replace("&", " &")).Reason)
            Assert.Equal(ExchangeLinkStringReason.TooLong, ExchangeLinkString.Parse(text & "&pad=" & New String("a"c, 400)).Reason)
            Assert.Equal(ExchangeLinkStringReason.RepeatedKey, ExchangeLinkString.Parse(text & "&u=alice").Reason)
            Assert.Equal(ExchangeLinkStringReason.FileTooLong, ExchangeLinkString.ParseFile(New Byte(4096) {}).Reason)
            Assert.Equal(ExchangeLinkStringReason.FileLines, ExchangeLinkString.ParseFile(Encoding.UTF8.GetBytes(text & vbLf & text)).Reason)

            ' One leading BOM is dropped, a second one or one after a blank line is not (FMSWIN-1515).
            Dim mark As String = ChrW(&HFEFF)
            Dim marked As ExchangeLinkStringResult = ExchangeLinkString.ParseFile(Encoding.UTF8.GetBytes(mark & text & vbCrLf))
            Assert.True(marked.Succeeded)
            marked.Value.Dispose()
            Assert.Equal(ExchangeLinkStringReason.NotALink, ExchangeLinkString.Parse(mark & mark & text).Reason)
            Assert.Equal(ExchangeLinkStringReason.NotALink, ExchangeLinkString.ParseFile(Encoding.UTF8.GetBytes(mark & mark & text)).Reason)
            Assert.Equal(ExchangeLinkStringReason.NotALink, ExchangeLinkString.ParseFile(Encoding.UTF8.GetBytes(vbLf & mark & text)).Reason)
        End Using
    End Sub

    <Fact>
    Public Sub Fmslink1_round_trips_through_zxing_qr_encode_and_decode()
        Dim lid As String = ExchangeIds.NewId()
        Dim lsBytes As Byte() = RandomNumberGenerator.GetBytes(32)
        Dim inv As String = ExchangeIds.NewId()
        Dim ik As String = ""
        Using invKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate()
            ik = ExchangeCircleCrypto.KemSha256Base64Url(invKey.PublicKey)
        End Using
        Dim fp As String = "SHA256:" & Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd("="c)
        Using val As New ExchangeLinkStringValue(
            ExchangeLinkTransport.Server, "exchange.example.test:8443", fp, "alice", "ABCD2345",
            lid, ExchangeCircleSecretHolder.FromBytes(lsBytes), inv, ik, 1798287000L)
            Dim refusal As ExchangeLinkStringResult = Nothing
            Dim text As String = ExchangeLinkString.Format(val, refusal)
            Assert.NotNull(text)

            Dim writer As New BarcodeWriter() With {
                .Format = BarcodeFormat.QR_CODE,
                .Options = New EncodingOptions With {.Width = 400, .Height = 400, .Margin = 4}
            }
            Using bmp As Bitmap = writer.Write(text)
                Dim decoded As ExchangeLinkStringResult = ExchangeQrDecoder.TryDecodeLinkBitmap(bmp)
                Assert.True(decoded.Succeeded, decoded.Reason & ": " & decoded.Detail)
                Using decoded.Value
                    Assert.Equal(lid, decoded.Value.LinkId)
                    Assert.Equal(inv, decoded.Value.InviterDeviceId)
                    Assert.Equal(ik, decoded.Value.InviterKeySha256)
                End Using
            End Using
        End Using
    End Sub

    <Fact>
    Public Sub Circle_join_box_enforces_proof_rules_per_method_and_round_trips()
        Dim invId As String = ExchangeIds.NewId()
        Dim joinId As String = ExchangeIds.NewId()
        Dim circleId As String = ExchangeIds.NewId()
        Dim secret As Byte() = RandomNumberGenerator.GetBytes(32)
        Dim proof As String = ExchangeCircleCrypto.EncodeBase64Url(RandomNumberGenerator.GetBytes(32))

        Using invKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate()
            Using joinKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate()
                Dim recipient As New ExchangeSealedRecipient(joinId, joinKey.Kem)
                Dim ikRaw As Byte() = ExchangeCircleCrypto.KemSha256(invKey.PublicKey)

                For Each method As String In {ExchangeCircleConstants.MethodLink, ExchangeCircleConstants.MethodSas,
                                              ExchangeCircleConstants.MethodWatch, ExchangeCircleConstants.MethodLocal}
                    Dim linkId As String = ExchangeIds.NewId()
                    Dim needsProof As Boolean = (method = ExchangeCircleConstants.MethodLink OrElse method = ExchangeCircleConstants.MethodSas)
                    Using payload As New ExchangeCircleJoinPayload(1, linkId, method, circleId, 1UI, secret, If(needsProof, proof, ""), "2026-12-26T12:00:00Z")
                        Assert.Equal("ExchangeCircleJoinPayload", payload.ToString())
                        Dim sealed As ExchangeCircleBoxSealResult = ExchangeCircleBoxes.SealJoinBox(payload, invId, invKey, recipient)
                        Assert.True(sealed.Succeeded)

                        Using opened As ExchangeCircleJoinOpenResult = ExchangeCircleBoxes.OpenJoinBoxWithIkPin(sealed.Box, joinId, joinKey, linkId, invId, ikRaw)
                            Assert.True(opened.Succeeded)
                            Assert.Equal(method, opened.Payload.Method)
                            Assert.Equal(circleId, opened.Payload.CircleId)
                            Assert.Equal(secret, opened.Payload.CopyCircleSecret())
                            Assert.Equal(If(needsProof, proof, ""), opened.Payload.Proof)
                        End Using
                    End Using
                Next

                ' Invalid proof combinations are rejected.
                Using badWatch As New ExchangeCircleJoinPayload(1, ExchangeIds.NewId(), ExchangeCircleConstants.MethodWatch, circleId, 1UI, secret, proof, "2026-12-26T12:00:00Z")
                    Assert.Equal(ExchangeCircleBoxSealOutcome.InvalidPayload, ExchangeCircleBoxes.SealJoinBox(badWatch, invId, invKey, recipient).Outcome)
                End Using
                Using badLocal As New ExchangeCircleJoinPayload(1, ExchangeIds.NewId(), ExchangeCircleConstants.MethodLocal, circleId, 1UI, secret, proof, "2026-12-26T12:00:00Z")
                    Assert.Equal(ExchangeCircleBoxSealOutcome.InvalidPayload, ExchangeCircleBoxes.SealJoinBox(badLocal, invId, invKey, recipient).Outcome)
                End Using
                Using badLink As New ExchangeCircleJoinPayload(1, ExchangeIds.NewId(), ExchangeCircleConstants.MethodLink, circleId, 1UI, secret, "", "2026-12-26T12:00:00Z")
                    Assert.Equal(ExchangeCircleBoxSealOutcome.InvalidPayload, ExchangeCircleBoxes.SealJoinBox(badLink, invId, invKey, recipient).Outcome)
                End Using
                Using badSas As New ExchangeCircleJoinPayload(1, ExchangeIds.NewId(), ExchangeCircleConstants.MethodSas, circleId, 1UI, secret, "", "2026-12-26T12:00:00Z")
                    Assert.Equal(ExchangeCircleBoxSealOutcome.InvalidPayload, ExchangeCircleBoxes.SealJoinBox(badSas, invId, invKey, recipient).Outcome)
                End Using
            End Using
        End Using
    End Sub

    <Fact>
    Public Sub Circle_secret_box_enforces_recipient_and_epoch_bounds()
        Dim senderId As String = ExchangeIds.NewId()
        Dim recId As String = ExchangeIds.NewId()
        Dim circleId As String = ExchangeIds.NewId()
        Dim secret As Byte() = RandomNumberGenerator.GetBytes(32)

        Using senderKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate()
            Using recKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate()
                Dim rec As New ExchangeSealedRecipient(recId, recKey.Kem)

                Using badEpoch As New ExchangeCircleSecretPayload(1, circleId, 2UI, 2UI, secret, Array.Empty(Of String)(), "2026-12-26T12:00:00Z")
                    Assert.Equal(ExchangeCircleBoxSealOutcome.InvalidPayload,
                                 ExchangeCircleBoxes.SealSecretBox(badEpoch, senderId, senderKey, New ExchangeSealedRecipient() {rec}).Outcome)
                End Using

                Dim tooManyRemoved(40) As String
                For i As Integer = 0 To 40
                    tooManyRemoved(i) = ExchangeIds.NewId()
                Next
                Using badRemoved As New ExchangeCircleSecretPayload(1, circleId, 2UI, 1UI, secret, tooManyRemoved, "2026-12-26T12:00:00Z")
                    Assert.Equal(ExchangeCircleBoxSealOutcome.InvalidPayload,
                                 ExchangeCircleBoxes.SealSecretBox(badRemoved, senderId, senderKey, New ExchangeSealedRecipient() {rec}).Outcome)
                End Using

                Assert.Equal(ExchangeCircleBoxSealOutcome.NoRecipients,
                             ExchangeCircleBoxes.SealSecretBox(
                                 New ExchangeCircleSecretPayload(1, circleId, 2UI, 1UI, secret, Array.Empty(Of String)(), "2026-12-26T12:00:00Z"),
                                 senderId, senderKey, Array.Empty(Of ExchangeSealedRecipient)()).Outcome)

                Dim tooManyRecs(40) As ExchangeSealedRecipient
                For i As Integer = 0 To 40
                    tooManyRecs(i) = New ExchangeSealedRecipient(ExchangeIds.NewId(), recKey.Kem)
                Next
                Assert.Equal(ExchangeCircleBoxSealOutcome.TooManyRecipients,
                             ExchangeCircleBoxes.SealSecretBox(
                                 New ExchangeCircleSecretPayload(1, circleId, 2UI, 1UI, secret, Array.Empty(Of String)(), "2026-12-26T12:00:00Z"),
                                 senderId, senderKey, tooManyRecs).Outcome)
            End Using
        End Using
    End Sub

    <Fact>
    Public Sub Log_tag_returns_8_lower_hex_chars_of_sha256_and_state_wipes_secret()
        Assert.Equal("-", ExchangeCircleCrypto.LogTag(""))
        Dim tag As String = ExchangeCircleCrypto.LogTag("WSjjb8SBzUMGN-3EqzWnvg")
        Assert.Equal(8, tag.Length)
        Assert.Equal(Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("WSjjb8SBzUMGN-3EqzWnvg")), 0, 4).ToLowerInvariant(), tag)

        Using state As ExchangeCircleState = NewCircleState(1UI, "", New String() {"a", "a", "b"})
            Assert.Equal("ExchangeCircleState", state.ToString())
            Assert.Equal(2, state.RemovedDeviceIds.Count)
            state.Wipe()
            Assert.True(state.IsWiped)
            Assert.Null(state.CopySecret())
        End Using
    End Sub

    <Fact>
    Public Sub Fmslink1_TryWriteFile_and_TryWriteFileStrict_cover_fixture_replace_transient_and_persistent_lock()
        Dim lid As String = ExchangeIds.NewId()
        Dim lsBytes As Byte() = RandomNumberGenerator.GetBytes(32)
        Dim inv As String = ExchangeIds.NewId()
        Dim ik As String = ""
        Using invKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate()
            ik = ExchangeCircleCrypto.KemSha256Base64Url(invKey.PublicKey)
        End Using
        Dim fp As String = "SHA256:" & Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd("="c)
        Dim dir As String = Path.Combine(Path.GetTempPath(), "fms-link-atomic-" & Guid.NewGuid().ToString("N"))
        Dim missingDir As String = Path.Combine(dir, "absent")
        Dim filePath As String = Path.Combine(dir, "invite.fmslink")
        Try
            Using val1 As New ExchangeLinkStringValue(
                ExchangeLinkTransport.Server, "exchange.example.test:8443", fp, "alice", "ABCD2345",
                lid, ExchangeCircleSecretHolder.FromBytes(lsBytes), inv, ik, 1798287000L),
                val2 As New ExchangeLinkStringValue(
                ExchangeLinkTransport.Server, "exchange.example.test:8443", fp, "bob", "ABCD2345",
                lid, ExchangeCircleSecretHolder.FromBytes(lsBytes), inv, ik, 1798287001L)

                Dim refusal As ExchangeLinkStringResult = Nothing
                Dim expectedBytes1 As Byte() = ExchangeLinkString.FormatFileBytes(val1, refusal)
                Dim expectedBytes2 As Byte() = ExchangeLinkString.FormatFileBytes(val2, refusal)
                Assert.NotNull(expectedBytes1)
                Assert.NotNull(expectedBytes2)

                ' Strict missing parent fails cleanly without creating folder.
                Assert.False(ExchangeLinkString.TryWriteFileStrict(Path.Combine(missingDir, "x.fmslink"), val1, False, refusal))
                Assert.Equal(ExchangeLinkStringReason.ParentMissing, refusal.Reason)
                Assert.False(Directory.Exists(missingDir))

                ' Create via TryWriteFile and verify exact bytes.
                Assert.True(ExchangeLinkString.TryWriteFile(filePath, val1, refusal))
                Assert.Equal(expectedBytes1, File.ReadAllBytes(filePath))
                Assert.Empty(Directory.GetFiles(dir, "*.tmp"))

                ' Strict overwrite:=False preserves existing file and returns FileExists.
                Assert.False(ExchangeLinkString.TryWriteFileStrict(filePath, val2, False, refusal))
                Assert.Equal(ExchangeLinkStringReason.FileExists, refusal.Reason)
                Assert.Equal(expectedBytes1, File.ReadAllBytes(filePath))
                Assert.Empty(Directory.GetFiles(dir, "*.tmp"))

                ' TryWriteFile retries transient lock and replaces atomically.
                Dim locked As New System.Threading.ManualResetEventSlim(False)
                Dim startedWrite As New System.Threading.ManualResetEventSlim(False)
                Dim holder As New System.Threading.Thread(
                    Sub()
                        Using fs As New FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read)
                            locked.Set()
                            startedWrite.Wait(5000)
                            System.Threading.Thread.Sleep(120)
                        End Using
                    End Sub) With {.IsBackground = True}
                holder.Start()
                Assert.True(locked.Wait(10000))
                startedWrite.Set()
                Assert.True(ExchangeLinkString.TryWriteFile(filePath, val2, refusal))
                Assert.True(holder.Join(5000))
                Assert.Equal(expectedBytes2, File.ReadAllBytes(filePath))
                Assert.Empty(Directory.GetFiles(dir, "*.tmp"))

                ' TryWriteFileStrict overwrite:=True retries transient lock and replaces atomically.
                Dim locked2 As New System.Threading.ManualResetEventSlim(False)
                Dim startedWrite2 As New System.Threading.ManualResetEventSlim(False)
                Dim holder2 As New System.Threading.Thread(
                    Sub()
                        Using fs As New FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read)
                            locked2.Set()
                            startedWrite2.Wait(5000)
                            System.Threading.Thread.Sleep(120)
                        End Using
                    End Sub) With {.IsBackground = True}
                holder2.Start()
                Assert.True(locked2.Wait(10000))
                startedWrite2.Set()
                Assert.True(ExchangeLinkString.TryWriteFileStrict(filePath, val1, True, refusal))
                Assert.True(holder2.Join(5000))
                Assert.Equal(expectedBytes1, File.ReadAllBytes(filePath))
                Assert.Empty(Directory.GetFiles(dir, "*.tmp"))

                ' Persistent lock on both TryWriteFile and TryWriteFileStrict(overwrite:=True) keeps old bytes, returns FileIoError, zero .tmp.
                Using persistent As New FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read)
                    Assert.False(ExchangeLinkString.TryWriteFile(filePath, val2, refusal))
                    Assert.Equal(ExchangeLinkStringReason.FileIoError, refusal.Reason)
                    Assert.False(ExchangeLinkString.TryWriteFileStrict(filePath, val2, True, refusal))
                    Assert.Equal(ExchangeLinkStringReason.FileIoError, refusal.Reason)
                End Using
                Assert.Equal(expectedBytes1, File.ReadAllBytes(filePath))
                Assert.Empty(Directory.GetFiles(dir, "*.tmp"))
            End Using
        Finally
            If Directory.Exists(dir) Then Directory.Delete(dir, True)
        End Try
    End Sub

    <Fact>
    Public Sub Circle_record_tryread_rejects_lone_surrogates_bad_version_zero_epoch_and_non_canonical_lengths()
        Dim validId As String = ExchangeIds.NewId()
        Dim validTag As String = ExchangeCircleCrypto.EncodeBase64Url(RandomNumberGenerator.GetBytes(32))
        Dim parsed As ExchangeCircleRecord = Nothing

        ' Rejects v != 1 and epoch == 0.
        Assert.False(ExchangeCircleRecord.TryParse("{""v"":0,""id"":""" & validId & """,""epoch"":1,""tag"":""" & validTag & """}", parsed))
        Assert.Null(parsed)
        Assert.False(ExchangeCircleRecord.TryParse("{""v"":2,""id"":""" & validId & """,""epoch"":1,""tag"":""" & validTag & """}", parsed))
        Assert.Null(parsed)
        Assert.False(ExchangeCircleRecord.TryParse("{""v"":1,""id"":""" & validId & """,""epoch"":0,""tag"":""" & validTag & """}", parsed))
        Assert.Null(parsed)

        ' Rejects non-canonical / wrong-length id and tag.
        Assert.False(ExchangeCircleRecord.TryParse("{""v"":1,""id"":""short"",""epoch"":1,""tag"":""" & validTag & """}", parsed))
        Assert.False(ExchangeCircleRecord.TryParse("{""v"":1,""id"":""" & validId & "=="",""epoch"":1,""tag"":""" & validTag & """}", parsed))
        Assert.False(ExchangeCircleRecord.TryParse("{""v"":1,""id"":""" & validId & """,""epoch"":1,""tag"":""short""}", parsed))
        Assert.False(ExchangeCircleRecord.TryParse("{""v"":1,""id"":""" & validId & """,""epoch"":1,""tag"":""" & validTag & "=""}", parsed))

        ' Returns False (never throws InvalidOperationException) on lone UTF-16 surrogates in known string fields; ignores unknown members.
        Assert.False(ExchangeCircleRecord.TryParse("{""v"":1,""id"":""\ud800"",""epoch"":1,""tag"":""" & validTag & """}", parsed))
        Assert.False(ExchangeCircleRecord.TryParse("{""v"":1,""id"":""" & validId & """,""epoch"":1,""tag"":""\udc00""}", parsed))
        Assert.True(ExchangeCircleRecord.TryParse("{""\ud800"":1,""v"":1,""id"":""" & validId & """,""epoch"":1,""tag"":""" & validTag & """}", parsed))
        Assert.False(ExchangeCircleRecord.TryRead(Nothing, parsed))
        Assert.Null(parsed)
    End Sub

    <Fact>
    Public Sub Box_hash_enforces_current_version_only()
        Using sender As ExchangeDeviceKey = ExchangeDeviceKey.Generate()
            Using r1 As ExchangeDeviceKey = ExchangeDeviceKey.Generate()
                Dim payload As New ExchangeCircleSecretPayload(1, ExchangeIds.NewId(), 2UI, 1UI, RandomNumberGenerator.GetBytes(32), Array.Empty(Of String)(), "2026-12-26T12:00:00Z")
                Dim sealed As ExchangeCircleBoxSealResult = ExchangeCircleBoxes.SealSecretBox(
                    payload, ExchangeIds.NewId(), sender,
                    New ExchangeSealedRecipient() {New ExchangeSealedRecipient(ExchangeIds.NewId(), r1.Kem)})
                Assert.True(sealed.Succeeded)

                For Each badVersion As Integer In New Integer() {-1, 0, 2, 255, 256}
                    Dim badBox As New ExchangeSealedBox(
                        badVersion, sealed.Box.FromDeviceId, sealed.Box.FromKey, sealed.Box.Nonce, sealed.Box.Ciphertext, sealed.Box.Keys)
                    Dim h As String = ""
                    Assert.False(ExchangeCircleCrypto.TryComputeBoxHashHex(badBox, h))
                    Assert.Equal("", h)
                Next
            End Using
        End Using
    End Sub

    <Fact>
    Public Sub Circle_box_payload_parsers_reject_lone_surrogates_null_proof_and_non_z_issued_at()
        Dim invId As String = ExchangeIds.NewId()
        Dim joinId As String = ExchangeIds.NewId()
        Dim linkId As String = ExchangeIds.NewId()
        Dim circleId As String = ExchangeIds.NewId()
        Dim secretB64 As String = ExchangeCircleCrypto.EncodeBase64Url(RandomNumberGenerator.GetBytes(32))
        Dim proofB64 As String = ExchangeCircleCrypto.EncodeBase64Url(RandomNumberGenerator.GetBytes(32))

        Using invKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate()
            Using joinKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate()
                Dim recipient As New ExchangeSealedRecipient(joinId, joinKey.Kem)
                Dim trust As Func(Of String, String) = Function(fromId) If(fromId = invId, invKey.Kem, Nothing)

                Dim badJoinJsons As String() = {
                    "{""v"":1,""linkId"":""" & linkId & """,""method"":""link"",""circleId"":""" & circleId & """,""epoch"":1,""circleSecret"":""" & secretB64 & """,""proof"":""\ud800"",""issuedAt"":""2026-12-26T12:00:00Z""}",
                    "{""v"":1,""linkId"":""" & linkId & """,""method"":""\ud800"",""circleId"":""" & circleId & """,""epoch"":1,""circleSecret"":""" & secretB64 & """,""proof"":""" & proofB64 & """,""issuedAt"":""2026-12-26T12:00:00Z""}",
                    "{""v"":1,""linkId"":""\ud800"",""method"":""watch"",""circleId"":""" & circleId & """,""epoch"":1,""circleSecret"":""" & secretB64 & """,""issuedAt"":""2026-12-26T12:00:00Z""}",
                    "{""v"":1,""linkId"":""" & linkId & """,""method"":""watch"",""circleId"":""\ud800"",""epoch"":1,""circleSecret"":""" & secretB64 & """,""issuedAt"":""2026-12-26T12:00:00Z""}",
                    "{""v"":1,""linkId"":""" & linkId & """,""method"":""watch"",""circleId"":""" & circleId & """,""epoch"":1,""circleSecret"":""\ud800"",""issuedAt"":""2026-12-26T12:00:00Z""}",
                    "{""v"":1,""linkId"":""" & linkId & """,""method"":""watch"",""circleId"":""" & circleId & """,""epoch"":1,""circleSecret"":""" & secretB64 & """,""issuedAt"":""\ud800""}",
                    "{""v"":1,""linkId"":""" & linkId & """,""method"":""watch"",""circleId"":""" & circleId & """,""epoch"":1,""circleSecret"":""" & secretB64 & """,""proof"":null,""issuedAt"":""2026-12-26T12:00:00Z""}",
                    "{""v"":1,""linkId"":""" & linkId & """,""method"":""local"",""circleId"":""" & circleId & """,""epoch"":1,""circleSecret"":""" & secretB64 & """,""proof"":null,""issuedAt"":""2026-12-26T12:00:00Z""}",
                    "{""v"":1,""linkId"":""" & linkId & """,""method"":""link"",""circleId"":""" & circleId & """,""epoch"":1,""circleSecret"":""" & secretB64 & """,""proof"":null,""issuedAt"":""2026-12-26T12:00:00Z""}",
                    "{""v"":1,""linkId"":""" & linkId & """,""method"":""sas"",""circleId"":""" & circleId & """,""epoch"":1,""circleSecret"":""" & secretB64 & """,""proof"":null,""issuedAt"":""2026-12-26T12:00:00Z""}",
                    "{""v"":1,""linkId"":""" & linkId & """,""method"":""watch"",""circleId"":""" & circleId & """,""epoch"":1,""circleSecret"":""" & secretB64 & """,""issuedAt"":""2026-12-26T12:00:00+00:00""}",
                    "{""v"":1,""linkId"":""" & linkId & """,""method"":""watch"",""circleId"":""" & circleId & """,""epoch"":1,""circleSecret"":""" & secretB64 & """,""issuedAt"":""2026-12-26T12:00:00+02:00""}",
                    "{""v"":1,""linkId"":""" & linkId & """,""method"":""watch"",""circleId"":""" & circleId & """,""epoch"":1,""circleSecret"":""" & secretB64 & """,""issuedAt"":""2026-12-26T12:00:00z""}"
                }
                For Each raw As String In badJoinJsons
                    Dim s As ExchangeSealResult = ExchangeSealedBoxes.Seal(
                        Encoding.UTF8.GetBytes(raw), ExchangeCircleContext.Join(linkId), invId, invKey, New ExchangeSealedRecipient() {recipient})
                    Assert.True(s.Succeeded)
                    Using opened As ExchangeCircleJoinOpenResult = ExchangeCircleBoxes.OpenJoinBox(s.Box, joinId, joinKey, linkId, invId, trust)
                        Assert.Equal(ExchangeCircleBoxOpenOutcome.InvalidPayload, opened.Outcome)
                    End Using
                Next

                Dim badSecretJsons As String() = {
                    "{""v"":1,""circleId"":""" & circleId & """,""epoch"":2,""prevEpoch"":1,""circleSecret"":""" & secretB64 & """,""removedDeviceIds"":[""\ud800""],""issuedAt"":""2026-12-26T12:00:00Z""}",
                    "{""v"":1,""circleId"":""\ud800"",""epoch"":2,""prevEpoch"":1,""circleSecret"":""" & secretB64 & """,""removedDeviceIds"":[],""issuedAt"":""2026-12-26T12:00:00Z""}",
                    "{""v"":1,""circleId"":""" & circleId & """,""epoch"":2,""prevEpoch"":1,""circleSecret"":""\ud800"",""removedDeviceIds"":[],""issuedAt"":""2026-12-26T12:00:00Z""}",
                    "{""v"":1,""circleId"":""" & circleId & """,""epoch"":2,""prevEpoch"":1,""circleSecret"":""" & secretB64 & """,""removedDeviceIds"":[],""issuedAt"":""\ud800""}",
                    "{""v"":1,""circleId"":""" & circleId & """,""epoch"":2,""prevEpoch"":1,""circleSecret"":""" & secretB64 & """,""removedDeviceIds"":[],""issuedAt"":""2026-12-26T12:00:00-05:00""}"
                }
                For Each raw As String In badSecretJsons
                    Dim s As ExchangeSealResult = ExchangeSealedBoxes.Seal(
                        Encoding.UTF8.GetBytes(raw), ExchangeCircleContext.Secret(2UI), invId, invKey, New ExchangeSealedRecipient() {recipient})
                    Assert.True(s.Succeeded)
                    Using opened As ExchangeCircleSecretOpenResult = ExchangeCircleBoxes.OpenSecretBox(s.Box, joinId, joinKey, 2UI, circleId, trust)
                        Assert.Equal(ExchangeCircleBoxOpenOutcome.InvalidPayload, opened.Outcome)
                    End Using
                Next
            End Using
        End Using
    End Sub

End Class
#End If
