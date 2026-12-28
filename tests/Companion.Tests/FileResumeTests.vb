Option Strict On
Option Explicit On
Option Infer On
Option Compare Binary

Imports System
Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Security.Cryptography
Imports System.Text
Imports System.Text.Json
Imports FastMediaSorterCompanion
Imports System.Threading
Imports System.Threading.Tasks
Imports Xunit

''' <summary>
''' Conformance and unit tests for resumable sealed file transfers (DEVICE-EXCHANGE 1.45, items JC, JD, and JF; FMSWIN-1372).
''' Replays the catalog vectors vendored byte-for-byte in TestData\file-resume-v1\ and tests optional offset wire encoding,
''' feature gating, segment-index decryption continuation, whole-file integrity verification, and local checkpoint safety.
''' </summary>
Public Class FileResumeTests

    Private Shared Function VectorDir() As String
        Return Path.Combine(AppContext.BaseDirectory, "TestData", "file-resume-v1")
    End Function

    Private Shared Function ReadVectorDoc(fileName As String) As JsonDocument
        Return JsonDocument.Parse(File.ReadAllBytes(Path.Combine(VectorDir(), fileName)))
    End Function

    Private Shared Function Sha256Hex(data As Byte()) As String
        Return Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant()
    End Function

    Private Shared Function ParseManifestFiles(filesEl As JsonElement) As List(Of ExchangeFileManifestEntry)
        Dim list As New List(Of ExchangeFileManifestEntry)()
        For Each f As JsonElement In filesEl.EnumerateArray()
            list.Add(New ExchangeFileManifestEntry(
                f.GetProperty("name").GetString(),
                f.GetProperty("size").GetInt64(),
                f.GetProperty("sha256").GetString(),
                f.GetProperty("mimeType").GetString()))
        Next
        Return list
    End Function

    Private Shared Function ReadDeviceKey(devicesEl As JsonElement, label As String, ByRef deviceId As String, ByRef kem As String) As ExchangeDeviceKey
        For Each d As JsonElement In devicesEl.EnumerateArray()
            If String.Equals(d.GetProperty("label").GetString(), label, StringComparison.Ordinal) Then
                deviceId = d.GetProperty("deviceId").GetString()
                kem = d.GetProperty("e2eKey").GetProperty("kem").GetString()
                Return ExchangeDeviceKey.FromPrivateScalar(Convert.FromHexString(d.GetProperty("privateKey").GetString()))
            End If
        Next
        Throw New InvalidOperationException("Device not found in fixture: " & label)
    End Function

    Private Shared Function ReadSegmentClear(transferEl As JsonElement, index As Integer) As Byte()
        Return Convert.FromBase64String(transferEl.GetProperty("segment" & index.ToString() & "ClearBase64").GetString())
    End Function

    Private Shared Sub AssertWholeFilesMatch(allClear As Byte(), expectedFilesEl As JsonElement)
        Dim pos As Integer = 0
        For Each f As JsonElement In expectedFilesEl.EnumerateArray()
            Dim size As Integer = CInt(f.GetProperty("size").GetInt64())
            Dim expectedSha As String = f.GetProperty("sha256").GetString()
            Assert.True(pos + size <= allClear.Length)
            Dim slice(size - 1) As Byte
            Buffer.BlockCopy(allClear, pos, slice, 0, size)
            Assert.Equal(expectedSha, Sha256Hex(slice))
            pos += size
        Next
        Assert.Equal(allClear.Length, pos)
    End Sub

    <Fact>
    Public Sub Vendored_file_resume_v1_vectors_match_PROVENANCE_sha256()
        Dim provPath As String = Path.Combine(VectorDir(), "PROVENANCE.txt")
        Assert.True(File.Exists(provPath))
        Dim checkedCount As Integer = 0
        For Each rawLine As String In File.ReadAllLines(provPath)
            Dim line As String = rawLine.Trim()
            If line.Length < 67 OrElse line(64) <> " "c Then Continue For
            Dim expectedHash As String = line.Substring(0, 64)
            Dim fileName As String = line.Substring(64).Trim()
            If Not fileName.EndsWith(".json", StringComparison.Ordinal) Then Continue For
            Dim filePath As String = Path.Combine(VectorDir(), fileName)
            Assert.True(File.Exists(filePath), "Missing vector file: " & fileName)
            Assert.Equal(expectedHash, Sha256Hex(File.ReadAllBytes(filePath)))
            checkedCount += 1
        Next
        Assert.Equal(5, checkedCount)
    End Sub

    <Fact>
    Public Sub Fixture_00_opens_box_derives_file_key_and_verifies_segment_nonces_and_round_trip()
        Using doc As JsonDocument = ReadVectorDoc("00-transfer-fixture.json")
            Dim root As JsonElement = doc.RootElement
            Dim devices As JsonElement = root.GetProperty("devices")
            Dim tr As JsonElement = root.GetProperty("transfer")

            Dim senderId As String = ""
            Dim senderKem As String = ""
            Dim receiverId As String = ""
            Dim receiverKem As String = ""
            Using senderKey As ExchangeDeviceKey = ReadDeviceKey(devices, "sender-pc", senderId, senderKem),
                  receiverKey As ExchangeDeviceKey = ReadDeviceKey(devices, "receiver-phone", receiverId, receiverKem)
                Assert.Equal(senderKem, senderKey.Kem)
                Assert.Equal(receiverKem, receiverKey.Kem)

                Dim tid As String = tr.GetProperty("transferId").GetString()
                Dim boxJson As String = tr.GetProperty("box").GetRawText()
                Dim expectedCkHex As String = tr.GetProperty("contentKeyHex").GetString()
                Dim expectedVkHex As String = tr.GetProperty("fileValueKeyHex").GetString()
                Dim totalClear As Long = tr.GetProperty("totalClearSize").GetInt64()
                Dim totalSealed As Long = tr.GetProperty("totalSealedSize").GetInt64()

                Assert.Equal(totalSealed, ExchangeFileTransfer.SealedSizeFor(totalClear))

                Dim manifest As ExchangeFileManifest = Nothing
                Dim ck As Byte() = Nothing
                Dim outcome As ExchangeFileBoxOpenOutcome = ExchangeFileTransfer.OpenBox(
                    tid, senderId, boxJson, receiverId, receiverKey,
                    Function(id) If(String.Equals(id, senderId, StringComparison.Ordinal), senderKem, ""),
                    manifest, ck)
                Assert.Equal(ExchangeFileBoxOpenOutcome.Opened, outcome)
                Assert.NotNull(manifest)
                Assert.Equal(tid, manifest.TransferId)
                Assert.Equal(totalClear, manifest.TotalClearBytes())
                Assert.Equal(expectedCkHex, ExchangeClipboardSeal.Hex(ck))

                Dim vk As Byte() = ExchangeClipboardSeal.ValueKey(ck, ExchangeClipboardSeal.FileValueKeyInfo)
                Assert.Equal(expectedVkHex, ExchangeClipboardSeal.Hex(vk))

                For Each seg As JsonElement In tr.GetProperty("segments").EnumerateArray()
                    Dim idx As Long = seg.GetProperty("index").GetInt64()
                    Dim isLast As Boolean = seg.GetProperty("isLast").GetBoolean()
                    Dim expectedNonce As String = seg.GetProperty("nonceHex").GetString()
                    Assert.Equal(expectedNonce, ExchangeClipboardSeal.Hex(ExchangeClipboardSeal.SegmentNonce(idx, isLast)))
                Next

                Dim seg0 As Byte() = ReadSegmentClear(tr, 0)
                Dim seg1 As Byte() = ReadSegmentClear(tr, 1)
                Dim seg2 As Byte() = ReadSegmentClear(tr, 2)
                Dim allClear(seg0.Length + seg1.Length + seg2.Length - 1) As Byte
                Buffer.BlockCopy(seg0, 0, allClear, 0, seg0.Length)
                Buffer.BlockCopy(seg1, 0, allClear, seg0.Length, seg1.Length)
                Buffer.BlockCopy(seg2, 0, allClear, seg0.Length + seg1.Length, seg2.Length)
                Assert.Equal(tr.GetProperty("allClearSha256").GetString(), Sha256Hex(allClear))

                Using fullSealed As New MemoryStream()
                    Using s0 As New MemoryStream(seg0, False),
                          s1 As New MemoryStream(seg1, False),
                          s2 As New MemoryStream(seg2, False)
                        ExchangeFileTransfer.SealFilesStream(New Stream() {s0, s1, s2}, fullSealed, ck)
                    End Using
                    Dim sealedBytes As Byte() = fullSealed.ToArray()
                    Assert.Equal(totalSealed, CLng(sealedBytes.Length))
                    Assert.Equal(tr.GetProperty("allSealedSha256").GetString(), Sha256Hex(sealedBytes))

                    Dim workDir As String = Path.Combine(Path.GetTempPath(), "fms-resume-vec00-" & Guid.NewGuid().ToString("N"))
                    Dim tempPaths As List(Of String) = Nothing
                    Try
                        Using sealedIn As New MemoryStream(sealedBytes, False)
                            Assert.Equal(ExchangeFileOpenOutcome.Opened,
                                         ExchangeFileTransfer.OpenSegmentsToTempFiles(sealedIn, totalSealed, manifest, ck, workDir, tempPaths))
                        End Using
                        Assert.Equal(manifest.Files.Count, tempPaths.Count)
                        For i As Integer = 0 To manifest.Files.Count - 1
                            Dim bytes As Byte() = File.ReadAllBytes(tempPaths(i))
                            Assert.Equal(manifest.Files(i).Size, CLng(bytes.Length))
                            Assert.Equal(manifest.Files(i).Sha256, Sha256Hex(bytes))
                        Next
                    Finally
                        ExchangeFileTransfer.DeleteTempFiles(tempPaths)
                        Try : Directory.Delete(workDir, True) : Catch : End Try
                    End Try
                End Using
            End Using
        End Using
    End Sub

    <Fact>
    Public Sub Vector_01_resumes_from_segment_1_and_segment_2_and_rejects_wrong_start_nonce()
        Using fixDoc As JsonDocument = ReadVectorDoc("00-transfer-fixture.json"),
              vecDoc As JsonDocument = ReadVectorDoc("01-resume-segment-border.json")
            Dim tr As JsonElement = fixDoc.RootElement.GetProperty("transfer")
            Dim ck As Byte() = Convert.FromHexString(tr.GetProperty("contentKeyHex").GetString())
            Dim seg0 As Byte() = ReadSegmentClear(tr, 0)
            Dim seg1 As Byte() = ReadSegmentClear(tr, 1)

            Dim root As JsonElement = vecDoc.RootElement
            Dim features As String() = root.GetProperty("welcomeFeatures").EnumerateArray().Select(Function(e) e.GetString()).ToArray()
            Assert.True(ExchangeFileSender.FileResumeOffered(features))

            Dim cases As JsonElement = root.GetProperty("cases")
            Assert.Equal(2, cases.GetArrayLength())

            For Each c As JsonElement In cases.EnumerateArray()
                Dim reqJson As String = c.GetProperty("request").GetRawText()
                Dim respJson As String = c.GetProperty("response").GetRawText()
                Dim req As ExchangeEnvelope = ExchangeEnvelopeCodec.Decode(Encoding.UTF8.GetBytes(reqJson))
                Dim resp As ExchangeEnvelope = ExchangeEnvelopeCodec.Decode(Encoding.UTF8.GetBytes(respJson))

                Assert.Equal(ExchangeEnvelopeTypes.FileGet, req.Type)
                Assert.True(req.Has("offset"))
                Assert.Equal(ExchangeEnvelopeTypes.FileData, resp.Type)
                Assert.True(resp.Has("offset"))

                Dim size As Long = resp.Number("size")
                Dim offset As Long = resp.Number("offset")
                Assert.Equal(req.Number("offset"), offset)
                Assert.True(ExchangeFileTransfer.IsValidResumeOffset(offset, size))

                Dim expectedIdx As Long = c.GetProperty("checkpoint").GetProperty("startSegmentIndex").GetInt64()
                Assert.Equal(expectedIdx, offset \ CLng(ExchangeClipboardSeal.SealedSegmentSize))

                Dim rawBytes As Byte() = Convert.FromBase64String(c.GetProperty("rawBytesBase64").GetString())
                Assert.Equal(c.GetProperty("rawBytesLength").GetInt64(), CLng(rawBytes.Length))
                Assert.Equal(c.GetProperty("rawBytesSha256").GetString(), Sha256Hex(rawBytes))

                Using tailIn As New MemoryStream(rawBytes, False),
                      clearOut As New MemoryStream()
                    Dim clearWritten As Long = 0L
                    Dim segsOpened As Long = 0L
                    Assert.Equal(ExchangeFileOpenOutcome.Opened,
                                 ExchangeFileTransfer.OpenSegmentsFromOffset(tailIn, size, offset, ck, clearOut, clearWritten, segsOpened))
                    Dim slice As Byte() = clearOut.ToArray()
                    Assert.Equal(c.GetProperty("expectedDecryptedSliceLength").GetInt64(), clearWritten)
                    Assert.Equal(c.GetProperty("expectedDecryptedSliceSha256").GetString(), Sha256Hex(slice))
                    Assert.True(segsOpened >= 1L)

                    ' Reassemble prior clear bytes + decrypted tail and verify whole-file SHA-256 digests.
                    Dim prior As New List(Of Byte)()
                    If expectedIdx >= 1L Then prior.AddRange(seg0)
                    If expectedIdx >= 2L Then prior.AddRange(seg1)
                    prior.AddRange(slice)
                    AssertWholeFilesMatch(prior.ToArray(), c.GetProperty("expectedWholeFiles"))
                End Using

                ' Decrypting the resumed slice starting at segment index 0 MUST fail AES-256-GCM tag verification.
                If expectedIdx = 1L Then
                    Using wrongIn As New MemoryStream(rawBytes, False),
                          wrongOut As New MemoryStream()
                        Dim clearWritten As Long = 0L
                        Assert.Equal(ExchangeFileOpenOutcome.TagFailed,
                                     ExchangeFileTransfer.OpenSegmentsFromOffset(wrongIn, CLng(rawBytes.Length), 0L, ck, wrongOut, clearWritten))
                    End Using
                End If

                ' Wire encode round-trip preserves offset.
                Dim reEncodedReq As ExchangeEnvelope = ExchangeEnvelopeCodec.Decode(ExchangeEnvelopeCodec.Encode(req))
                Assert.True(reEncodedReq.Has("offset"))
                Assert.Equal(offset, reEncodedReq.Number("offset"))
                Dim reEncodedResp As ExchangeEnvelope = ExchangeEnvelopeCodec.Decode(ExchangeEnvelopeCodec.Encode(resp))
                Assert.True(reEncodedResp.Has("offset"))
                Assert.Equal(offset, reEncodedResp.Number("offset"))
            Next
        End Using
    End Sub

    <Fact>
    Public Sub Vector_02_rejects_off_border_and_negative_offsets()
        Using fixDoc As JsonDocument = ReadVectorDoc("00-transfer-fixture.json"),
              vecDoc As JsonDocument = ReadVectorDoc("02-offset-not-on-border.json")
            Dim totalSealed As Long = fixDoc.RootElement.GetProperty("transfer").GetProperty("totalSealedSize").GetInt64()
            For Each c As JsonElement In vecDoc.RootElement.GetProperty("cases").EnumerateArray()
                Dim req As JsonElement = c.GetProperty("request")
                Dim tid As String = req.GetProperty("transferId").GetString()
                Dim offset As Long = req.GetProperty("offset").GetInt64()
                Assert.False(ExchangeFileTransfer.IsValidResumeOffset(offset, totalSealed))
                If offset < 0L Then
                    Assert.Throws(Of ArgumentOutOfRangeException)(Function() ExchangeMessages.FileGet(tid, offset))
                Else
                    Assert.Equal("invalid-payload", c.GetProperty("expectedResponse").GetProperty("reason").GetString())
                End If
            Next
        End Using
    End Sub

    <Fact>
    Public Sub Vector_03_rejects_border_offsets_past_or_equal_to_size()
        Using vecDoc As JsonDocument = ReadVectorDoc("03-offset-past-end.json")
            For Each c As JsonElement In vecDoc.RootElement.GetProperty("cases").EnumerateArray()
                Dim size As Long = c.GetProperty("storedSealedSize").GetInt64()
                Dim offset As Long = c.GetProperty("request").GetProperty("offset").GetInt64()
                Assert.False(ExchangeFileTransfer.IsValidResumeOffset(offset, size))
                Assert.Equal("invalid-payload", c.GetProperty("expectedResponse").GetProperty("reason").GetString())
            Next
        End Using
    End Sub

    <Fact>
    Public Sub Vector_04_old_server_without_file_resume_omits_offset_and_decrypts_from_zero()
        Using fixDoc As JsonDocument = ReadVectorDoc("00-transfer-fixture.json"),
              vecDoc As JsonDocument = ReadVectorDoc("04-old-server-ignores-offset.json")
            Dim root As JsonElement = vecDoc.RootElement
            Dim features As String() = root.GetProperty("welcomeFeatures").EnumerateArray().Select(Function(e) e.GetString()).ToArray()
            Assert.False(ExchangeFileSender.FileResumeOffered(features))

            Dim respJson As String = root.GetProperty("response").GetRawText()
            Dim resp As ExchangeEnvelope = ExchangeEnvelopeCodec.Decode(Encoding.UTF8.GetBytes(respJson))
            Assert.Equal(ExchangeEnvelopeTypes.FileData, resp.Type)
            Assert.False(resp.Has("offset"))
            Dim servedOffset As Long = If(resp.Has("offset"), resp.Number("offset"), 0L)
            Assert.Equal(0L, servedOffset)

            Dim size As Long = resp.Number("size")
            Dim rawBytes As Byte() = Convert.FromBase64String(root.GetProperty("rawBytesBase64").GetString())
            Assert.Equal(root.GetProperty("rawBytesLength").GetInt64(), CLng(rawBytes.Length))
            Assert.Equal(root.GetProperty("rawBytesSha256").GetString(), Sha256Hex(rawBytes))

            Dim ck As Byte() = Convert.FromHexString(fixDoc.RootElement.GetProperty("transfer").GetProperty("contentKeyHex").GetString())
            Using fullIn As New MemoryStream(rawBytes, False),
                  clearOut As New MemoryStream()
                Dim clearWritten As Long = 0L
                Assert.Equal(ExchangeFileOpenOutcome.Opened,
                             ExchangeFileTransfer.OpenSegmentsFromOffset(fullIn, size, servedOffset, ck, clearOut, clearWritten))
                Dim exp As JsonElement = root.GetProperty("expectedReceiverBehavior")
                Assert.Equal(exp.GetProperty("totalDecryptedClearLength").GetInt64(), clearWritten)
                AssertWholeFilesMatch(clearOut.ToArray(), exp.GetProperty("expectedWholeFiles"))
            End Using
        End Using
    End Sub

    <Fact>
    Public Sub FileGet_and_FileData_omit_offset_when_unset_and_preserve_zero_when_explicitly_set()
        Dim tid As String = ExchangeIds.NewId()
        Dim omitted As String = Encoding.UTF8.GetString(ExchangeEnvelopeCodec.Encode(ExchangeMessages.FileGet(tid)))
        Assert.DoesNotContain("""offset""", omitted, StringComparison.Ordinal)

        Dim omittedNull As String = Encoding.UTF8.GetString(ExchangeEnvelopeCodec.Encode(ExchangeMessages.FileGet(tid, Nothing)))
        Assert.DoesNotContain("""offset""", omittedNull, StringComparison.Ordinal)

        Dim zeroExplicit As String = Encoding.UTF8.GetString(ExchangeEnvelopeCodec.Encode(ExchangeMessages.FileGet(tid, 0L)))
        Assert.Contains("""offset"":0", zeroExplicit, StringComparison.Ordinal)

        Dim nonZero As String = Encoding.UTF8.GetString(ExchangeEnvelopeCodec.Encode(ExchangeMessages.FileGet(tid, 65552L)))
        Assert.Contains("""offset"":65552", nonZero, StringComparison.Ordinal)

        Assert.False(ExchangeFileSender.FileResumeOffered(New String() {"files", "file-resume"}))
        Assert.False(ExchangeFileSender.FileResumeOffered(New String() {"sealed", "file-resume"}))
        Assert.False(ExchangeFileSender.FileResumeOffered(New String() {"sealed", "files"}))
        Assert.True(ExchangeFileSender.FileResumeOffered(New String() {"sealed", "files", "file-resume"}))
    End Sub

    <Fact>
    Public Sub AlignResumeOffset_and_trailing_bytes_check_enforce_item_JC_and_JD()
        Assert.Equal(0L, ExchangeFileTransfer.AlignResumeOffset(0L, 132144L))
        Assert.Equal(0L, ExchangeFileTransfer.AlignResumeOffset(65551L, 132144L))
        Assert.Equal(65552L, ExchangeFileTransfer.AlignResumeOffset(65552L, 132144L))
        Assert.Equal(65552L, ExchangeFileTransfer.AlignResumeOffset(100000L, 132144L))
        Assert.Equal(131104L, ExchangeFileTransfer.AlignResumeOffset(131104L, 132144L))
        Assert.Equal(0L, ExchangeFileTransfer.AlignResumeOffset(65552L, 65552L))

        ' Trailing byte after a valid final segment must be refused as SizeMismatch.
        Dim ck(31) As Byte
        RandomNumberGenerator.Fill(ck)
        Dim clear As Byte() = Encoding.UTF8.GetBytes("hello resume")
        Dim sealedOk As Byte()
        Using ms As New MemoryStream(), src As New MemoryStream(clear, False)
            ExchangeFileTransfer.SealFilesStream(New Stream() {src}, ms, ck)
            sealedOk = ms.ToArray()
        End Using
        Dim withTrailing(sealedOk.Length) As Byte
        Buffer.BlockCopy(sealedOk, 0, withTrailing, 0, sealedOk.Length)
        withTrailing(withTrailing.Length - 1) = &HAA
        Using badIn As New MemoryStream(withTrailing, False), outMs As New MemoryStream()
            Dim written As Long = 0L
            Assert.Equal(ExchangeFileOpenOutcome.SizeMismatch,
                         ExchangeFileTransfer.OpenSegmentsFromOffset(badIn, CLng(sealedOk.Length), 0L, ck, outMs, written))
        End Using
    End Sub

    <Fact>
    Public Sub ResumeStream_allows_only_the_requested_border_or_a_full_restart()
        Dim border As Long = ExchangeClipboardSeal.SealedSegmentSize
        Dim size As Long = 2L * border + 17L
        Assert.True(ExchangeDeviceAgent.ValidServedOffset(border, border, size))
        Assert.True(ExchangeDeviceAgent.ValidServedOffset(border, 0L, size))
        Assert.False(ExchangeDeviceAgent.ValidServedOffset(border, 2L * border, size))
        Assert.False(ExchangeDeviceAgent.ValidServedOffset(0L, border, size))
        Assert.False(ExchangeDeviceAgent.ValidServedOffset(border, border, border))
        Assert.True(ExchangeDeviceAgent.CanRetryFileGet(border, ExchangeRefusal.InvalidPayload))
        Assert.False(ExchangeDeviceAgent.CanRetryFileGet(0L, ExchangeRefusal.InvalidPayload))
        Assert.False(ExchangeDeviceAgent.CanRetryFileGet(border, ExchangeRefusal.NotFound))
    End Sub

    <Fact>
    Public Async Function ResumeStream_keeps_the_prefix_after_a_drop_and_requires_exact_EOF() As Task
        Dim path As String = IO.Path.GetTempFileName()
        Try
            Using doc As JsonDocument = ReadVectorDoc("04-old-server-ignores-offset.json")
                Dim raw As Byte() = Convert.FromBase64String(doc.RootElement.GetProperty("rawBytesBase64").GetString())
                Dim border As Integer = ExchangeClipboardSeal.SealedSegmentSize
                Using partialStream As New MemoryStream(raw, 0, border + 7, False)
                    Dim dropped = Await ExchangeDeviceAgent.CopyFileIntoStagedAsync(partialStream, path, 0L, raw.Length, CancellationToken.None)
                    Assert.False(dropped.Item1)
                    Assert.Equal(CLng(border), ExchangeFileTransfer.AlignResumeOffset(dropped.Item2, raw.Length))
                End Using
                Using tail As New MemoryStream(raw, border, raw.Length - border, False)
                    Dim resumed = Await ExchangeDeviceAgent.CopyFileIntoStagedAsync(tail, path, border, raw.Length, CancellationToken.None)
                    Assert.True(resumed.Item1)
                    Assert.Equal(CLng(raw.Length - border), resumed.Item2)
                    Assert.Equal(raw, File.ReadAllBytes(path))
                End Using
                Using extra As New MemoryStream(raw, False)
                    Dim overlong = Await ExchangeDeviceAgent.CopyFileIntoStagedAsync(extra, path, 0L, raw.Length - 1L, CancellationToken.None)
                    Assert.False(overlong.Item1)
                End Using
            End Using
        Finally
            File.Delete(path)
        End Try
    End Function

    <Fact>
    Public Sub FileResumeCheckpoint_persists_no_raw_key_or_filename_and_detects_every_mismatch()
        Dim root As String = Path.Combine(Path.GetTempPath(), "fms-ckpt-test-" & Guid.NewGuid().ToString("N"))
        Directory.CreateDirectory(root)
        Try
            Dim stagedPath As String = Path.Combine(root, "staged.fmsfile")
            Dim ckptPath As String = Path.Combine(root, "staged.fmsckpt")
            Dim tid As String = ExchangeIds.NewId()
            Dim srcId As String = ExchangeIds.NewId()
            Dim secretCk(31) As Byte
            RandomNumberGenerator.Fill(secretCk)
            Dim ckHex As String = ExchangeFileTransfer.Sha256Hex(secretCk)
            Dim manifest As New ExchangeFileManifest(1, tid, 1000L, New List(Of ExchangeFileManifestEntry) From {
                New ExchangeFileManifestEntry("super-secret-photo.jpg", 100000L, Sha256Hex(New Byte(9) {}), "image/jpeg")
            })
            Dim manHex As String = ExchangeDeviceAgent.ManifestDigestHex(manifest)
            Dim size As Long = 132144L

            File.WriteAllBytes(stagedPath, New Byte(65552 - 1) {})
            Dim ckpt As New ExchangeDeviceAgent.FileResumeCheckpoint(size, 65552L, srcId, manHex, ckHex)
            ckpt.Save(ckptPath)

            Dim rawJson As String = File.ReadAllText(ckptPath, Encoding.UTF8)
            Assert.DoesNotContain("super-secret-photo.jpg", rawJson, StringComparison.Ordinal)
            Assert.DoesNotContain(tid, rawJson, StringComparison.Ordinal)
            Assert.DoesNotContain(Convert.ToHexString(secretCk).ToLowerInvariant(), rawJson, StringComparison.OrdinalIgnoreCase)

            Dim loaded As ExchangeDeviceAgent.FileResumeCheckpoint = Nothing
            Assert.True(ExchangeDeviceAgent.FileResumeCheckpoint.TryLoad(ckptPath, stagedPath, loaded))
            Assert.True(loaded.Matches(size, srcId, manHex, ckHex))
            Assert.False(loaded.Matches(size + 1L, srcId, manHex, ckHex))
            Assert.False(loaded.Matches(size, ExchangeIds.NewId(), manHex, ckHex))
            Assert.False(loaded.Matches(size, srcId, Sha256Hex(New Byte() {1}), ckHex))
            Assert.False(loaded.Matches(size, srcId, manHex, Sha256Hex(New Byte() {2})))

            ' Staged file shorter than checkpoint offset is rejected.
            File.WriteAllBytes(stagedPath, New Byte(65550) {})
            Assert.False(ExchangeDeviceAgent.FileResumeCheckpoint.TryLoad(ckptPath, stagedPath, loaded))

            ' Non-border offset is rejected.
            File.WriteAllBytes(stagedPath, New Byte(65552 - 1) {})
            Dim badCkpt As New ExchangeDeviceAgent.FileResumeCheckpoint(size, 65536L, srcId, manHex, ckHex)
            badCkpt.Save(ckptPath)
            Assert.False(ExchangeDeviceAgent.FileResumeCheckpoint.TryLoad(ckptPath, stagedPath, loaded))
            ' The replaced checkpoint leaves no temporary beside the staged file.
            Assert.Equal(2, Directory.GetFiles(root).Length)
        Finally
            Try : Directory.Delete(root, True) : Catch : End Try
        End Try
    End Sub

End Class
