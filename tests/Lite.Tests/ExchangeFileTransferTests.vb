#If Not NETFRAMEWORK Then
Option Strict On
Option Explicit On
Option Infer On
Option Compare Binary

Imports System
Imports System.Collections.Generic
Imports System.IO
Imports System.Security.Cryptography
Imports System.Text
Imports Xunit

''' <summary>
''' Unit tests for targeted sealed file transfers (<see cref="ExchangeFileTransfer"/>, DEVICE-EXCHANGE 1.36 items HU &amp; HX).
''' </summary>
Public Class ExchangeFileTransferTests

    Private Shared Function Sha256Hex(bytes As Byte()) As String
        Return Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant()
    End Function

    <Fact>
    Public Sub SealedSizeFor_computes_zero_boundary_and_multi_segment_sizes()
        ' Item HU: a 0-byte transfer emits 1 segment (0 plaintext bytes + 16-byte tag = 16).
        Assert.Equal(16L, ExchangeFileTransfer.SealedSizeFor(0L))
        Assert.Equal(17L, ExchangeFileTransfer.SealedSizeFor(1L))
        Assert.Equal(65536L + 16L, ExchangeFileTransfer.SealedSizeFor(65536L))
        Assert.Equal(65537L + 32L, ExchangeFileTransfer.SealedSizeFor(65537L))
    End Sub

    <Fact>
    Public Sub SerializeManifest_and_TryParseManifest_round_trip_and_reject_invalid_entries()
        Dim tid As String = ExchangeIds.NewId()
        Dim entries As New List(Of ExchangeFileManifestEntry) From {
            New ExchangeFileManifestEntry("photo.jpg", 123L, Sha256Hex(Encoding.UTF8.GetBytes("abc")), "image/jpeg"),
            New ExchangeFileManifestEntry("empty.txt", 0L, Sha256Hex(Array.Empty(Of Byte)()), "text/plain")
        }
        Dim manifest As New ExchangeFileManifest(ExchangeFileManifest.CurrentFormatVersion, tid, 1734134400000L, entries)
        Dim jsonBytes As Byte() = ExchangeFileTransfer.SerializeManifest(manifest)

        Dim back As ExchangeFileManifest = Nothing
        Assert.True(ExchangeFileTransfer.TryParseManifest(jsonBytes, tid, back))
        Assert.NotNull(back)
        Assert.Equal(2, back.Files.Count)
        Assert.Equal("photo.jpg", back.Files(0).Name)
        Assert.Equal(123L, back.Files(0).Size)
        Assert.Equal("empty.txt", back.Files(1).Name)
        Assert.Equal(0L, back.Files(1).Size)

        ' Mismatched transferId fails
        Dim wrongId As ExchangeFileManifest = Nothing
        Assert.False(ExchangeFileTransfer.TryParseManifest(jsonBytes, ExchangeIds.NewId(), wrongId))

        ' Traversal / path separators rejected
        Assert.False(ExchangeFileTransfer.IsSafeBaseName(".."))
        Assert.False(ExchangeFileTransfer.IsSafeBaseName("."))
        Assert.False(ExchangeFileTransfer.IsSafeBaseName("../a.txt"))
        Assert.False(ExchangeFileTransfer.IsSafeBaseName("sub/a.txt"))
        Assert.False(ExchangeFileTransfer.IsSafeBaseName("sub\a.txt"))
        Assert.True(ExchangeFileTransfer.IsSafeBaseName("note (2).txt"))
    End Sub

    <Fact>
    Public Sub SealBox_OpenBox_and_OpenOwnBox_enforce_context_and_trusted_sender_key()
        Dim tid As String = ExchangeIds.NewId()
        Dim senderId As String = ExchangeIds.NewId()
        Dim targetId As String = ExchangeIds.NewId()
        Using senderKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate(),
              targetKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate(),
              strayKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate()
            Dim entries As New List(Of ExchangeFileManifestEntry) From {
                New ExchangeFileManifestEntry("hello.txt", 5L, Sha256Hex(Encoding.UTF8.GetBytes("hello")), "text/plain")
            }
            Dim manifest As New ExchangeFileManifest(1, tid, 1000L, entries)
            Dim ck As Byte() = Nothing
            Dim boxJson As String = ExchangeFileTransfer.SealBox(tid, manifest, senderId, senderKey, targetId, targetKey.Kem, includeSelf:=True, ck)
            Assert.False(String.IsNullOrEmpty(boxJson))
            Assert.NotNull(ck)
            Array.Clear(ck, 0, ck.Length)

            ' Target opens with trusted sender KEM
            Dim openedManifest As ExchangeFileManifest = Nothing
            Dim openedCk As Byte() = Nothing
            Dim outcome As ExchangeFileBoxOpenOutcome = ExchangeFileTransfer.OpenBox(
                tid, senderId, boxJson, targetId, targetKey, Function(id) If(id = senderId, senderKey.Kem, ""), openedManifest, openedCk)
            Assert.Equal(ExchangeFileBoxOpenOutcome.Opened, outcome)
            Assert.NotNull(openedManifest)
            Assert.NotNull(openedCk)
            Array.Clear(openedCk, 0, openedCk.Length)

            ' Sender recovers own box across restarts
            Dim ownManifest As ExchangeFileManifest = Nothing
            Assert.True(ExchangeFileTransfer.OpenOwnBox(tid, boxJson, senderId, senderKey, ownManifest))
            Assert.Equal("hello.txt", ownManifest.Files(0).Name)

            ' KeyChanged when trusted KEM differs
            Dim changedManifest As ExchangeFileManifest = Nothing
            Dim changedCk As Byte() = Nothing
            Assert.Equal(ExchangeFileBoxOpenOutcome.KeyChanged,
                         ExchangeFileTransfer.OpenBox(tid, senderId, boxJson, targetId, targetKey, Function(id) strayKey.Kem, changedManifest, changedCk))

            ' UntrustedFromKey when sender key is unknown
            Assert.Equal(ExchangeFileBoxOpenOutcome.UntrustedFromKey,
                         ExchangeFileTransfer.OpenBox(tid, senderId, boxJson, targetId, targetKey, Function(id) "", changedManifest, changedCk))

            ' NotForThisDevice when another device tries
            Assert.Equal(ExchangeFileBoxOpenOutcome.NotForThisDevice,
                         ExchangeFileTransfer.OpenBox(tid, senderId, boxJson, ExchangeIds.NewId(), strayKey, Function(id) senderKey.Kem, changedManifest, changedCk))
        End Using
    End Sub

    <Fact>
    Public Sub SealFilesStream_and_OpenSegmentsToTempFiles_round_trip_multi_file_and_zero_byte_and_reject_tampering()
        Dim tmpDir As String = Path.Combine(Path.GetTempPath(), "fms-file-xfr-test-" & Guid.NewGuid().ToString("N"))
        Directory.CreateDirectory(tmpDir)
        Try
            Dim payload1 As Byte() = Encoding.UTF8.GetBytes("first-payload-")
            Dim payload2(70000) As Byte
            RandomNumberGenerator.Fill(payload2)
            Dim payload3 As Byte() = Array.Empty(Of Byte)()

            Dim tid As String = ExchangeIds.NewId()
            Dim entries As New List(Of ExchangeFileManifestEntry) From {
                New ExchangeFileManifestEntry("a.bin", CLng(payload1.Length), Sha256Hex(payload1), "application/octet-stream"),
                New ExchangeFileManifestEntry("b.bin", CLng(payload2.Length), Sha256Hex(payload2), "application/octet-stream"),
                New ExchangeFileManifestEntry("c.empty", 0L, Sha256Hex(payload3), "application/octet-stream")
            }
            Dim manifest As New ExchangeFileManifest(1, tid, 2000L, entries)
            Dim clearTotal As Long = manifest.TotalClearBytes()
            Dim expectedSealed As Long = ExchangeFileTransfer.SealedSizeFor(clearTotal)

            Dim ck(31) As Byte
            RandomNumberGenerator.Fill(ck)

            Dim sealedBytes As Byte()
            Using ms As New MemoryStream()
                Dim inputs As Stream() = {New MemoryStream(payload1), New MemoryStream(payload2), New MemoryStream(payload3)}
                ExchangeFileTransfer.SealFilesStream(inputs, ms, ck)
                For Each s As Stream In inputs
                    s.Dispose()
                Next
                sealedBytes = ms.ToArray()
            End Using
            Assert.Equal(expectedSealed, CLng(sealedBytes.Length))

            ' Valid round-trip
            Dim outPaths As List(Of String) = Nothing
            Using src As New MemoryStream(sealedBytes)
                Assert.Equal(ExchangeFileOpenOutcome.Opened,
                             ExchangeFileTransfer.OpenSegmentsToTempFiles(src, expectedSealed, manifest, ck, Path.Combine(tmpDir, "ok"), outPaths))
            End Using
            Assert.Equal(3, outPaths.Count)
            Assert.Equal(payload1, File.ReadAllBytes(outPaths(0)))
            Assert.Equal(payload2, File.ReadAllBytes(outPaths(1)))
            Assert.Equal(payload3, File.ReadAllBytes(outPaths(2)))

            ' Zero-byte total transfer round-trip (16-byte single tag-only segment)
            Dim zeroTid As String = ExchangeIds.NewId()
            Dim zeroManifest As New ExchangeFileManifest(1, zeroTid, 3000L, New List(Of ExchangeFileManifestEntry) From {
                New ExchangeFileManifestEntry("empty.dat", 0L, Sha256Hex(Array.Empty(Of Byte)()), "application/octet-stream")
            })
            Dim zeroSealed As Byte()
            Using msZero As New MemoryStream()
                Using sZero As New MemoryStream(Array.Empty(Of Byte)())
                    ExchangeFileTransfer.SealFilesStream(New Stream() {sZero}, msZero, ck)
                End Using
                zeroSealed = msZero.ToArray()
            End Using
            Assert.Equal(16, zeroSealed.Length)
            Dim zeroPaths As List(Of String) = Nothing
            Using srcZero As New MemoryStream(zeroSealed)
                Assert.Equal(ExchangeFileOpenOutcome.Opened,
                             ExchangeFileTransfer.OpenSegmentsToTempFiles(srcZero, 16L, zeroManifest, ck, Path.Combine(tmpDir, "zero"), zeroPaths))
            End Using
            Assert.Single(zeroPaths)
            Assert.Empty(File.ReadAllBytes(zeroPaths(0)))

            ' Tampered ciphertext fails and cleans up temp files
            Dim tampered As Byte() = CType(sealedBytes.Clone(), Byte())
            tampered(10) = CByte(tampered(10) Xor &HFF)
            Dim failPaths As List(Of String) = Nothing
            Dim tamperDir As String = Path.Combine(tmpDir, "tamper")
            Using srcTamper As New MemoryStream(tampered)
                Assert.Equal(ExchangeFileOpenOutcome.TagFailed,
                             ExchangeFileTransfer.OpenSegmentsToTempFiles(srcTamper, expectedSealed, manifest, ck, tamperDir, failPaths))
            End Using
            Assert.Empty(failPaths)
            If Directory.Exists(tamperDir) Then
                Assert.Empty(Directory.GetFiles(tamperDir))
            End If
        Finally
            Try : Directory.Delete(tmpDir, True) : Catch : End Try
        End Try
    End Sub

End Class
#End If
