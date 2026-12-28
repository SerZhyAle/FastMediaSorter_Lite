#If Not NETFRAMEWORK Or EXCHANGEKIT_CORE Then
Option Strict On
Option Explicit On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.IO
Imports System.Security.Cryptography
Imports System.Text
Imports System.Text.Json

' Targeted sealed file transfer (DEVICE-EXCHANGE 1.36 items HU and HX, FMSWIN-0801).
' Pure crypto/manifest/stream layer: no UI strings, no localization calls, no dialogs, no clipboard, no network.
' Context is always `file:<transferId>`, segment key info is `fmsx-e2e-v1 file`, and a 0-byte total transfer
' produces 1 segment (index 0, last flag 0x01, 0 plaintext bytes -> 16-byte GCM tag, sealed size 16).

Friend Enum ExchangeFileBoxOpenOutcome
    Opened = 0
    NotForThisDevice = 1
    UnknownVersion = 2
    UntrustedFromKey = 3
    KeyChanged = 4
    TagFailed = 5
    Malformed = 6
End Enum

Friend Enum ExchangeFileOpenOutcome
    Opened = 0
    TagFailed = 1
    MissingLastSegment = 2
    Malformed = 3
    SizeMismatch = 4
    HashMismatch = 5
End Enum

Friend NotInheritable Class ExchangeFileManifestEntry
    Public ReadOnly Name As String
    Public ReadOnly Size As Long
    Public ReadOnly Sha256 As String
    Public ReadOnly MimeType As String

    Public Sub New(name As String, size As Long, sha256 As String, mimeType As String)
        Me.Name = If(name, "")
        Me.Size = size
        Me.Sha256 = If(sha256, "")
        Me.MimeType = If(mimeType, "")
    End Sub
End Class

Friend NotInheritable Class ExchangeFileManifest
    Public Const CurrentFormatVersion As Integer = 1

    Public ReadOnly FormatVersion As Integer
    Public ReadOnly TransferId As String
    Public ReadOnly CreatedAtEpochMs As Long
    Public ReadOnly Files As IReadOnlyList(Of ExchangeFileManifestEntry)

    Public Sub New(formatVersion As Integer, transferId As String, createdAtEpochMs As Long, files As IReadOnlyList(Of ExchangeFileManifestEntry))
        Me.FormatVersion = formatVersion
        Me.TransferId = If(transferId, "")
        Me.CreatedAtEpochMs = createdAtEpochMs
        Me.Files = files
    End Sub

    Public Function TotalClearBytes() As Long
        Dim total As Long = 0
        If Files Is Nothing Then Return 0
        For Each f As ExchangeFileManifestEntry In Files
            total += f.Size
        Next
        Return total
    End Function
End Class

Friend NotInheritable Class ExchangeFileTransfer

    Private Sub New()
    End Sub

    Private Shared ReadOnly NoAad As Byte() = Array.Empty(Of Byte)()

    Public Shared Function FileTransferContext(transferId As String) As String
        If String.IsNullOrEmpty(transferId) Then Throw New ArgumentException("transferId", NameOf(transferId))
        Return "file:" & transferId
    End Function

    Public Shared Function TransferTag(transferId As String) As String
        Return ExchangeIds.ForLog(transferId)
    End Function

    ''' <summary>Sealed size per item HU: 16 bytes when clearTotal = 0; clearTotal + 16 * ceil(clearTotal / 65536) otherwise.</summary>
    Public Shared Function SealedSizeFor(clearTotal As Long) As Long
        If clearTotal < 0L Then Throw New ArgumentOutOfRangeException(NameOf(clearTotal))
        If clearTotal = 0L Then Return CLng(ExchangeClipboardSeal.TagLength)
        Dim segs As Long = (clearTotal + CLng(ExchangeClipboardSeal.SegmentSize) - 1L) \ CLng(ExchangeClipboardSeal.SegmentSize)
        Return clearTotal + CLng(ExchangeClipboardSeal.TagLength) * segs
    End Function

    ''' <summary>True when <paramref name="offset"/> is a non-zero multiple of <see cref="ExchangeClipboardSeal.SealedSegmentSize"/>
    ''' strictly below <paramref name="totalSealedSize"/> (DEVICE-EXCHANGE 1.45 item JC).</summary>
    Public Shared Function IsValidResumeOffset(offset As Long, totalSealedSize As Long) As Boolean
        If offset <= 0L OrElse offset >= totalSealedSize Then Return False
        Return (offset Mod CLng(ExchangeClipboardSeal.SealedSegmentSize)) = 0L
    End Function

    ''' <summary>Largest sealed segment border strictly below <paramref name="totalSealedSize"/> for <paramref name="receivedBytes"/>,
    ''' or 0 when no complete border is held yet (DEVICE-EXCHANGE 1.45 item JC).</summary>
    Public Shared Function AlignResumeOffset(receivedBytes As Long, totalSealedSize As Long) As Long
        If receivedBytes <= 0L OrElse totalSealedSize <= CLng(ExchangeClipboardSeal.SealedSegmentSize) Then Return 0L
        Dim capped As Long = Math.Min(receivedBytes, totalSealedSize - 1L)
        Dim aligned As Long = (capped \ CLng(ExchangeClipboardSeal.SealedSegmentSize)) * CLng(ExchangeClipboardSeal.SealedSegmentSize)
        Return If(IsValidResumeOffset(aligned, totalSealedSize), aligned, 0L)
    End Function

    ''' <summary>Lower-case SHA-256 hex digest using <see cref="IncrementalHash"/> for net48/net8/net10 compatibility.</summary>
    Public Shared Function Sha256Hex(data As Byte()) As String
        Using h As IncrementalHash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256)
            If data IsNot Nothing AndAlso data.Length > 0 Then h.AppendData(data, 0, data.Length)
            Return ExchangeClipboardSeal.Hex(h.GetHashAndReset())
        End Using
    End Function

    Public Shared Function IsSafeBaseName(name As String) As Boolean
        If String.IsNullOrEmpty(name) Then Return False
        If name = "." OrElse name = ".." Then Return False
        If Encoding.UTF8.GetByteCount(name) > 255 Then Return False
        For Each ch As Char In name
            Dim code As Integer = AscW(ch)
            If ch = "/"c OrElse ch = "\"c OrElse code < &H20 OrElse code = &H7F Then Return False
        Next
        Return True
    End Function

    Public Shared Function IsValidSha256Hex(hex As String) As Boolean
        If hex Is Nothing OrElse hex.Length <> 64 Then Return False
        For Each ch As Char In hex
            If Not ((ch >= "0"c AndAlso ch <= "9"c) OrElse (ch >= "a"c AndAlso ch <= "f"c)) Then Return False
        Next
        Return True
    End Function

    Public Shared Function IsValidMimeType(mime As String) As Boolean
        If String.IsNullOrEmpty(mime) Then Return False
        If Encoding.UTF8.GetByteCount(mime) > 127 Then Return False
        Dim slash As Integer = mime.IndexOf("/"c)
        If slash <= 0 OrElse slash >= mime.Length - 1 Then Return False
        If mime.IndexOf("/"c, slash + 1) >= 0 Then Return False
        For Each ch As Char In mime
            Dim code As Integer = AscW(ch)
            If code <= &H20 OrElse code >= &H7F Then Return False
        Next
        Return True
    End Function

    Public Shared Function MimeTypeForPath(filePath As String) As String
        Dim ext As String = Path.GetExtension(If(filePath, "")).ToLowerInvariant()
        Select Case ext
            Case ".jpg", ".jpeg" : Return "image/jpeg"
            Case ".png" : Return "image/png"
            Case ".gif" : Return "image/gif"
            Case ".webp" : Return "image/webp"
            Case ".bmp" : Return "image/bmp"
            Case ".avif" : Return "image/avif"
            Case ".heic" : Return "image/heic"
            Case ".heif" : Return "image/heif"
            Case ".mp4" : Return "video/mp4"
            Case ".mkv" : Return "video/x-matroska"
            Case ".webm" : Return "video/webm"
            Case ".mov" : Return "video/quicktime"
            Case ".mp3" : Return "audio/mpeg"
            Case ".wav" : Return "audio/wav"
            Case ".flac" : Return "audio/flac"
            Case ".m4a" : Return "audio/mp4"
            Case ".pdf" : Return "application/pdf"
            Case ".txt", ".log" : Return "text/plain"
            Case ".md" : Return "text/markdown"
            Case ".json" : Return "application/json"
            Case ".zip" : Return "application/zip"
            Case Else : Return "application/octet-stream"
        End Select
    End Function

    Public Shared Function SerializeManifest(manifest As ExchangeFileManifest) As Byte()
        If manifest Is Nothing Then Throw New ArgumentNullException(NameOf(manifest))
        If manifest.FormatVersion <> ExchangeFileManifest.CurrentFormatVersion Then Throw New ArgumentException("formatVersion")
        If Not ExchangeIds.IsValidId(manifest.TransferId) Then Throw New ArgumentException("transferId")
        If manifest.Files Is Nothing OrElse manifest.Files.Count < 1 OrElse manifest.Files.Count > ExchangeWire.MaxFileTransferFiles Then
            Throw New ArgumentException("files count")
        End If
        Dim w As New ExchangeJsonWriter()
        Try
            w.BeginObject()
            w.Name("formatVersion") : w.Number(manifest.FormatVersion)
            w.Name("transferId") : w.Text(manifest.TransferId)
            w.Name("createdAtEpochMs") : w.Number(manifest.CreatedAtEpochMs)
            w.Name("files") : w.BeginArray()
            For Each entry As ExchangeFileManifestEntry In manifest.Files
                If entry Is Nothing OrElse Not IsSafeBaseName(entry.Name) OrElse entry.Size < 0L OrElse
                   Not IsValidSha256Hex(entry.Sha256) OrElse Not IsValidMimeType(entry.MimeType) Then
                    Throw New ArgumentException("invalid file entry")
                End If
                w.BeginObject()
                w.Name("name") : w.Text(entry.Name)
                w.Name("size") : w.Number(entry.Size)
                w.Name("sha256") : w.Text(entry.Sha256)
                w.Name("mimeType") : w.Text(entry.MimeType)
                w.EndObject()
            Next
            w.EndArray()
            w.EndObject()
            Dim bytes As Byte() = w.ToArray()
            If bytes.Length > ExchangeWire.MaxFileBoxPayloadBytes Then Throw New ArgumentException("manifest exceeds 65536 bytes")
            Return bytes
        Finally
            w.Clear()
        End Try
    End Function

    Public Shared Function TryParseManifest(payloadJson As Byte(), expectedTransferId As String, ByRef manifest As ExchangeFileManifest) As Boolean
        manifest = Nothing
        If payloadJson Is Nothing OrElse payloadJson.Length = 0 OrElse payloadJson.Length > ExchangeWire.MaxFileBoxPayloadBytes Then Return False
        Try
            Using doc As JsonDocument = JsonDocument.Parse(payloadJson)
                Dim root As JsonElement = doc.RootElement
                If root.ValueKind <> JsonValueKind.Object Then Return False
                Dim fmtEl, tidEl, createdEl, filesEl As JsonElement
                Dim fmt As Integer
                Dim createdMs As Long
                If Not root.TryGetProperty("formatVersion", fmtEl) OrElse fmtEl.ValueKind <> JsonValueKind.Number OrElse Not fmtEl.TryGetInt32(fmt) Then Return False
                If fmt <> ExchangeFileManifest.CurrentFormatVersion Then Return False
                If Not root.TryGetProperty("transferId", tidEl) OrElse tidEl.ValueKind <> JsonValueKind.String Then Return False
                Dim tid As String = tidEl.GetString()
                If Not String.Equals(tid, expectedTransferId, StringComparison.Ordinal) OrElse Not ExchangeIds.IsValidId(tid) Then Return False
                If Not root.TryGetProperty("createdAtEpochMs", createdEl) OrElse createdEl.ValueKind <> JsonValueKind.Number OrElse Not createdEl.TryGetInt64(createdMs) Then Return False
                If Not root.TryGetProperty("files", filesEl) OrElse filesEl.ValueKind <> JsonValueKind.Array Then Return False
                Dim count As Integer = filesEl.GetArrayLength()
                If count < 1 OrElse count > ExchangeWire.MaxFileTransferFiles Then Return False
                Dim entries As New List(Of ExchangeFileManifestEntry)(count)
                For Each item As JsonElement In filesEl.EnumerateArray()
                    If item.ValueKind <> JsonValueKind.Object Then Return False
                    Dim nEl, sEl, hEl, mEl As JsonElement
                    Dim fSize As Long
                    If Not item.TryGetProperty("name", nEl) OrElse nEl.ValueKind <> JsonValueKind.String Then Return False
                    If Not item.TryGetProperty("size", sEl) OrElse sEl.ValueKind <> JsonValueKind.Number OrElse Not sEl.TryGetInt64(fSize) Then Return False
                    If Not item.TryGetProperty("sha256", hEl) OrElse hEl.ValueKind <> JsonValueKind.String Then Return False
                    If Not item.TryGetProperty("mimeType", mEl) OrElse mEl.ValueKind <> JsonValueKind.String Then Return False
                    Dim fName As String = nEl.GetString()
                    Dim fSha As String = hEl.GetString()
                    Dim fMime As String = mEl.GetString()
                    If Not IsSafeBaseName(fName) OrElse fSize < 0L OrElse Not IsValidSha256Hex(fSha) OrElse Not IsValidMimeType(fMime) Then Return False
                    entries.Add(New ExchangeFileManifestEntry(fName, fSize, fSha, fMime))
                Next
                manifest = New ExchangeFileManifest(fmt, tid, createdMs, entries)
                Return True
            End Using
        Catch ex As JsonException
            Return False
        End Try
    End Function

    Public Shared Function SealBox(transferId As String, manifest As ExchangeFileManifest,
                                   senderDeviceId As String, senderKey As ExchangeDeviceKey,
                                   targetDeviceId As String, targetKem As String,
                                   includeSelf As Boolean, ByRef contentKey As Byte()) As String
        contentKey = Nothing
        Dim payload As Byte() = SerializeManifest(manifest)
        Try
            Dim recipients As New List(Of ExchangeSealedRecipient)(2)
            recipients.Add(New ExchangeSealedRecipient(targetDeviceId, targetKem))
            If includeSelf AndAlso Not String.Equals(targetDeviceId, senderDeviceId, StringComparison.Ordinal) Then
                recipients.Add(New ExchangeSealedRecipient(senderDeviceId, senderKey.Kem))
            End If
            Dim res As ExchangeSealResult = ExchangeSealedBoxes.Seal(payload, FileTransferContext(transferId), senderDeviceId, senderKey, recipients, keepContentKey:=True)
            If res.Outcome <> ExchangeSealOutcome.Sealed OrElse res.Box Is Nothing Then Return Nothing
            Dim boxJson As String = res.Box.ToJson()
            If Encoding.UTF8.GetByteCount(boxJson) > ExchangeWire.MaxFileBoxBytes Then
                res.Wipe()
                Return Nothing
            End If
            contentKey = CType(res.ContentKey.Clone(), Byte())
            res.Wipe()
            Return boxJson
        Finally
            Array.Clear(payload, 0, payload.Length)
        End Try
    End Function

    Public Shared Function OpenBox(transferId As String, expectedSourceDeviceId As String, boxJson As String,
                                   ownDeviceId As String, ownKey As ExchangeDeviceKey,
                                   trustedKeyOf As Func(Of String, String),
                                   ByRef manifest As ExchangeFileManifest, ByRef contentKey As Byte()) As ExchangeFileBoxOpenOutcome
        manifest = Nothing
        contentKey = Nothing
        If String.IsNullOrEmpty(boxJson) OrElse ownKey Is Nothing OrElse String.IsNullOrEmpty(ownDeviceId) Then
            Return ExchangeFileBoxOpenOutcome.Malformed
        End If
        Dim box As ExchangeSealedBox = Nothing
        If Not ExchangeSealedBox.TryParse(boxJson, box) Then Return ExchangeFileBoxOpenOutcome.Malformed
        If box.Version <> ExchangeSealedBox.CurrentVersion Then Return ExchangeFileBoxOpenOutcome.UnknownVersion
        If Not String.Equals(box.FromDeviceId, expectedSourceDeviceId, StringComparison.Ordinal) Then
            Return ExchangeFileBoxOpenOutcome.UntrustedFromKey
        End If
        If Not HasRecipient(box, ownDeviceId) Then Return ExchangeFileBoxOpenOutcome.NotForThisDevice
        Dim trustedKem As String = Nothing
        If String.Equals(expectedSourceDeviceId, ownDeviceId, StringComparison.Ordinal) Then
            trustedKem = ownKey.Kem
        ElseIf trustedKeyOf IsNot Nothing Then
            trustedKem = trustedKeyOf(expectedSourceDeviceId)
        End If
        If String.IsNullOrEmpty(trustedKem) Then Return ExchangeFileBoxOpenOutcome.UntrustedFromKey
        Dim claimedBytes As Byte() = Nothing
        Dim trustedBytes As Byte() = Nothing
        If Not ExchangeDeviceKey.TryParseKem(box.FromKey, claimedBytes) OrElse
           Not ExchangeDeviceKey.TryParseKem(trustedKem, trustedBytes) OrElse
           Not CryptographicOperations.FixedTimeEquals(claimedBytes, trustedBytes) Then
            Return ExchangeFileBoxOpenOutcome.KeyChanged
        End If

        Dim opened As ExchangeSealedOpenResult = ExchangeSealedBoxes.Open(box, ownDeviceId, ownKey, FileTransferContext(transferId), Function(id) trustedKem, keepContentKey:=True)
        Try
            Select Case opened.Outcome
                Case ExchangeSealedOpenOutcome.NoEntry
                    Return ExchangeFileBoxOpenOutcome.NotForThisDevice
                Case ExchangeSealedOpenOutcome.UnknownVersion
                    Return ExchangeFileBoxOpenOutcome.UnknownVersion
                Case ExchangeSealedOpenOutcome.UntrustedFromKey
                    Return ExchangeFileBoxOpenOutcome.UntrustedFromKey
                Case ExchangeSealedOpenOutcome.Opened
                    If Not TryParseManifest(opened.Payload, transferId, manifest) Then
                        Return ExchangeFileBoxOpenOutcome.Malformed
                    End If
                    contentKey = CType(opened.ContentKey.Clone(), Byte())
                    Return ExchangeFileBoxOpenOutcome.Opened
                Case Else
                    Return ExchangeFileBoxOpenOutcome.TagFailed
            End Select
        Finally
            opened.Wipe()
        End Try
    End Function

    ''' <summary>Opens a sender's own outgoing box to recover file names across restarts.</summary>
    Public Shared Function OpenOwnBox(transferId As String, boxJson As String, ownDeviceId As String, ownKey As ExchangeDeviceKey,
                                      ByRef manifest As ExchangeFileManifest) As Boolean
        manifest = Nothing
        Dim ck As Byte() = Nothing
        Try
            Return OpenBox(transferId, ownDeviceId, boxJson, ownDeviceId, ownKey, Nothing, manifest, ck) = ExchangeFileBoxOpenOutcome.Opened
        Finally
            If ck IsNot Nothing Then Array.Clear(ck, 0, ck.Length)
        End Try
    End Function

    Private Shared Function HasRecipient(box As ExchangeSealedBox, deviceId As String) As Boolean
        If box Is Nothing OrElse box.Keys Is Nothing OrElse String.IsNullOrEmpty(deviceId) Then Return False
        For Each k As ExchangeSealedBoxKey In box.Keys
            If String.Equals(k.ToDeviceId, deviceId, StringComparison.Ordinal) Then Return True
        Next
        Return False
    End Function

    ''' <summary>Seals concatenated clear streams into item HU segments (including 0-byte -> 16-byte tag).</summary>
    Public Shared Sub SealFilesStream(clearFiles As IReadOnlyList(Of Stream), destination As Stream, contentKey As Byte())
        If clearFiles Is Nothing Then Throw New ArgumentNullException(NameOf(clearFiles))
        If destination Is Nothing Then Throw New ArgumentNullException(NameOf(destination))
        Dim valueKey As Byte() = ExchangeClipboardSeal.ValueKey(contentKey, ExchangeClipboardSeal.FileValueKeyInfo)
        Dim segBuf(ExchangeClipboardSeal.SegmentSize - 1) As Byte
        Dim nextBuf(ExchangeClipboardSeal.SegmentSize - 1) As Byte
        Dim outBuf(ExchangeClipboardSeal.SealedSegmentSize - 1) As Byte
        Dim fileIdx As Integer = 0
        Using aes As New AesGcm(valueKey, ExchangeClipboardSeal.TagLength)
            Try
                Dim readConcat As Func(Of Byte(), Integer) = Function(buf As Byte()) As Integer
                                                                 Dim filled As Integer = 0
                                                                 While filled < buf.Length AndAlso fileIdx < clearFiles.Count
                                                                     Dim n As Integer = clearFiles(fileIdx).Read(buf, filled, buf.Length - filled)
                                                                     If n <= 0 Then
                                                                         fileIdx += 1
                                                                     Else
                                                                         filled += n
                                                                     End If
                                                                 End While
                                                                 Return filled
                                                             End Function
                Dim lenA As Integer = readConcat(segBuf)
                If lenA = 0 Then
                    Dim tagOnly(ExchangeClipboardSeal.TagLength - 1) As Byte
                    ExchangeClipboardSeal.SealSegment(aes, ExchangeClipboardSeal.SegmentNonce(0L, True), Array.Empty(Of Byte)(), 0, tagOnly)
                    destination.Write(tagOnly, 0, tagOnly.Length)
                    Return
                End If
                Dim segIndex As Long = 0L
                Do
                    Dim lenB As Integer = If(lenA = ExchangeClipboardSeal.SegmentSize, readConcat(nextBuf), 0)
                    Dim isLast As Boolean = (lenB = 0)
                    ExchangeClipboardSeal.SealSegment(aes, ExchangeClipboardSeal.SegmentNonce(segIndex, isLast), segBuf, lenA, outBuf)
                    destination.Write(outBuf, 0, lenA + ExchangeClipboardSeal.TagLength)
                    If isLast Then Exit Do
                    Dim tmp As Byte() = segBuf
                    segBuf = nextBuf
                    nextBuf = tmp
                    lenA = lenB
                    segIndex += 1L
                Loop
            Finally
                Array.Clear(valueKey, 0, valueKey.Length)
                Array.Clear(segBuf, 0, segBuf.Length)
                Array.Clear(nextBuf, 0, nextBuf.Length)
                Array.Clear(outBuf, 0, outBuf.Length)
            End Try
        End Using
    End Sub

    ''' <summary>Opens sealed segments from <paramref name="sealedSource"/> into temp files inside <paramref name="tempDir"/>,
    ''' verifying exact total length, per-file byte count, and per-file SHA-256. Deletes all temp files on any failure.</summary>
    Public Shared Function OpenSegmentsToTempFiles(sealedSource As Stream, expectedSealedSize As Long,
                                                   manifest As ExchangeFileManifest, contentKey As Byte(),
                                                   tempDir As String, ByRef tempPaths As List(Of String)) As ExchangeFileOpenOutcome
        tempPaths = New List(Of String)()
        If sealedSource Is Nothing OrElse manifest Is Nothing OrElse contentKey Is Nothing Then Return ExchangeFileOpenOutcome.Malformed
        Dim expectedClearTotal As Long = manifest.TotalClearBytes()
        If expectedSealedSize <> SealedSizeFor(expectedClearTotal) Then Return ExchangeFileOpenOutcome.SizeMismatch
        Directory.CreateDirectory(tempDir)

        Dim valueKey As Byte() = ExchangeClipboardSeal.ValueKey(contentKey, ExchangeClipboardSeal.FileValueKeyInfo)
        Dim segA(ExchangeClipboardSeal.SealedSegmentSize - 1) As Byte
        Dim segB(ExchangeClipboardSeal.SealedSegmentSize - 1) As Byte
        Dim plain(ExchangeClipboardSeal.SegmentSize - 1) As Byte
        Dim createdStreams As New List(Of FileStream)()
        Dim fileHashes As New List(Of IncrementalHash)()
        Dim fileRemaining As New List(Of Long)()
        Dim outcome As ExchangeFileOpenOutcome = ExchangeFileOpenOutcome.Malformed
        Try
            For i As Integer = 0 To manifest.Files.Count - 1
                Dim tp As String = Path.Combine(tempDir, "part-" & i.ToString(Globalization.CultureInfo.InvariantCulture) & ".tmp")
                tempPaths.Add(tp)
                createdStreams.Add(New FileStream(tp, FileMode.Create, FileAccess.Write, FileShare.None))
                fileHashes.Add(IncrementalHash.CreateHash(HashAlgorithmName.SHA256))
                fileRemaining.Add(manifest.Files(i).Size)
            Next

            Using aes As New AesGcm(valueKey, ExchangeClipboardSeal.TagLength)
                Dim lenA As Integer = ExchangeClipboardSeal.Fill(sealedSource, segA, ExchangeClipboardSeal.SealedSegmentSize)
                If lenA = 0 Then
                    outcome = ExchangeFileOpenOutcome.MissingLastSegment
                    Return outcome
                End If

                Dim totalClearRead As Long = 0L
                Dim segIndex As Long = 0L
                Dim fileCursor As Integer = 0
                Do
                    Dim lenB As Integer = If(lenA = ExchangeClipboardSeal.SealedSegmentSize, ExchangeClipboardSeal.Fill(sealedSource, segB, ExchangeClipboardSeal.SealedSegmentSize), 0)
                    Dim isLast As Boolean = (lenB = 0)
                    If lenA < ExchangeClipboardSeal.TagLength Then
                        outcome = ExchangeFileOpenOutcome.Malformed
                        Return outcome
                    End If
                    If lenA = ExchangeClipboardSeal.TagLength AndAlso Not (segIndex = 0L AndAlso isLast) Then
                        outcome = ExchangeFileOpenOutcome.Malformed
                        Return outcome
                    End If
                    Dim clearLen As Integer = lenA - ExchangeClipboardSeal.TagLength
                    If Not ExchangeClipboardSeal.TryOpenSegment(aes, ExchangeClipboardSeal.SegmentNonce(segIndex, isLast), segA, lenA, plain) Then
                        Dim cutShort As Boolean = isLast AndAlso lenA = ExchangeClipboardSeal.SealedSegmentSize AndAlso
                                                  ExchangeClipboardSeal.TryOpenSegment(aes, ExchangeClipboardSeal.SegmentNonce(segIndex, False), segA, lenA, plain)
                        outcome = If(cutShort, ExchangeFileOpenOutcome.MissingLastSegment, ExchangeFileOpenOutcome.TagFailed)
                        Return outcome
                    End If
                    totalClearRead += CLng(clearLen)
                    If totalClearRead > expectedClearTotal Then
                        outcome = ExchangeFileOpenOutcome.SizeMismatch
                        Return outcome
                    End If

                    Dim off As Integer = 0
                    While off < clearLen
                        While fileCursor < fileRemaining.Count AndAlso fileRemaining(fileCursor) = 0L
                            fileCursor += 1
                        End While
                        If fileCursor >= fileRemaining.Count Then
                            outcome = ExchangeFileOpenOutcome.SizeMismatch
                            Return outcome
                        End If
                        Dim take As Integer = CInt(Math.Min(CLng(clearLen - off), fileRemaining(fileCursor)))
                        createdStreams(fileCursor).Write(plain, off, take)
                        fileHashes(fileCursor).AppendData(plain, off, take)
                        fileRemaining(fileCursor) -= CLng(take)
                        off += take
                    End While

                    If isLast Then Exit Do
                    Dim tmp As Byte() = segA
                    segA = segB
                    segB = tmp
                    lenA = lenB
                    segIndex += 1L
                Loop

                If totalClearRead <> expectedClearTotal Then
                    outcome = ExchangeFileOpenOutcome.SizeMismatch
                    Return outcome
                End If
                If lenA < ExchangeClipboardSeal.SealedSegmentSize AndAlso sealedSource.ReadByte() <> -1 Then
                    outcome = ExchangeFileOpenOutcome.SizeMismatch
                    Return outcome
                End If
                For i As Integer = 0 To manifest.Files.Count - 1
                    If fileRemaining(i) <> 0L Then
                        outcome = ExchangeFileOpenOutcome.SizeMismatch
                        Return outcome
                    End If
                    createdStreams(i).Flush()
                    createdStreams(i).Dispose()
                    createdStreams(i) = Nothing
                    Dim gotHash As String = ExchangeClipboardSeal.Hex(fileHashes(i).GetHashAndReset())
                    If Not String.Equals(gotHash, manifest.Files(i).Sha256, StringComparison.Ordinal) Then
                        outcome = ExchangeFileOpenOutcome.HashMismatch
                        Return outcome
                    End If
                Next
            End Using
            outcome = ExchangeFileOpenOutcome.Opened
            Return outcome
        Finally
            Array.Clear(valueKey, 0, valueKey.Length)
            Array.Clear(segA, 0, segA.Length)
            Array.Clear(segB, 0, segB.Length)
            Array.Clear(plain, 0, plain.Length)
            For Each fs As FileStream In createdStreams
                If fs IsNot Nothing Then fs.Dispose()
            Next
            For Each ih As IncrementalHash In fileHashes
                ih.Dispose()
            Next
            If outcome <> ExchangeFileOpenOutcome.Opened Then
                DeleteTempFiles(tempPaths)
                tempPaths.Clear()
            End If
        End Try
    End Function

    ''' <summary>Opens sealed segments from <paramref name="sealedSource"/> starting at sealed byte offset
    ''' <paramref name="startSealedOffset"/> (0 or a valid 65552-byte border strictly below
    ''' <paramref name="expectedTotalSealedSize"/>), deriving segment index <c>i0 = startSealedOffset \ 65552</c>
    ''' with AES-256-GCM nonces <c>u88be(i) || lastFlag</c> (DEVICE-EXCHANGE 1.45 item JD).</summary>
    Public Shared Function OpenSegmentsFromOffset(sealedSource As Stream, expectedTotalSealedSize As Long,
                                                  startSealedOffset As Long, contentKey As Byte(),
                                                  destination As Stream, ByRef clearBytesWritten As Long,
                                                  Optional ByRef segmentsOpened As Long = 0L) As ExchangeFileOpenOutcome
        clearBytesWritten = 0L
        segmentsOpened = 0L
        If sealedSource Is Nothing OrElse contentKey Is Nothing OrElse destination Is Nothing Then
            Return ExchangeFileOpenOutcome.Malformed
        End If
        If expectedTotalSealedSize < CLng(ExchangeClipboardSeal.TagLength) Then
            Return ExchangeFileOpenOutcome.SizeMismatch
        End If
        If startSealedOffset <> 0L AndAlso Not IsValidResumeOffset(startSealedOffset, expectedTotalSealedSize) Then
            Return ExchangeFileOpenOutcome.SizeMismatch
        End If

        Dim startSegIndex As Long = startSealedOffset \ CLng(ExchangeClipboardSeal.SealedSegmentSize)
        Dim expectedRemainingSealed As Long = expectedTotalSealedSize - startSealedOffset
        Dim valueKey As Byte() = ExchangeClipboardSeal.ValueKey(contentKey, ExchangeClipboardSeal.FileValueKeyInfo)
        Dim segA(ExchangeClipboardSeal.SealedSegmentSize - 1) As Byte
        Dim segB(ExchangeClipboardSeal.SealedSegmentSize - 1) As Byte
        Dim plain(ExchangeClipboardSeal.SegmentSize - 1) As Byte
        Try
            Using aes As New AesGcm(valueKey, ExchangeClipboardSeal.TagLength)
                Dim lenA As Integer = ExchangeClipboardSeal.Fill(sealedSource, segA, ExchangeClipboardSeal.SealedSegmentSize)
                If lenA = 0 Then Return ExchangeFileOpenOutcome.MissingLastSegment

                Dim totalSealedRead As Long = 0L
                Dim segIndex As Long = startSegIndex
                Do
                    Dim lenB As Integer = If(lenA = ExchangeClipboardSeal.SealedSegmentSize, ExchangeClipboardSeal.Fill(sealedSource, segB, ExchangeClipboardSeal.SealedSegmentSize), 0)
                    Dim isLast As Boolean = (lenB = 0)
                    If lenA < ExchangeClipboardSeal.TagLength Then Return ExchangeFileOpenOutcome.Malformed
                    If lenA = ExchangeClipboardSeal.TagLength AndAlso Not (segIndex = 0L AndAlso isLast) Then Return ExchangeFileOpenOutcome.Malformed
                    totalSealedRead += CLng(lenA)
                    If totalSealedRead > expectedRemainingSealed Then Return ExchangeFileOpenOutcome.SizeMismatch

                    If Not ExchangeClipboardSeal.TryOpenSegment(aes, ExchangeClipboardSeal.SegmentNonce(segIndex, isLast), segA, lenA, plain) Then
                        Dim cutShort As Boolean = isLast AndAlso lenA = ExchangeClipboardSeal.SealedSegmentSize AndAlso
                                                  ExchangeClipboardSeal.TryOpenSegment(aes, ExchangeClipboardSeal.SegmentNonce(segIndex, False), segA, lenA, plain)
                        Return If(cutShort, ExchangeFileOpenOutcome.MissingLastSegment, ExchangeFileOpenOutcome.TagFailed)
                    End If

                    Dim clearLen As Integer = lenA - ExchangeClipboardSeal.TagLength
                    If clearLen > 0 Then
                        destination.Write(plain, 0, clearLen)
                        clearBytesWritten += CLng(clearLen)
                    End If
                    segmentsOpened += 1L

                    If isLast Then
                        If lenA < ExchangeClipboardSeal.SealedSegmentSize AndAlso sealedSource.ReadByte() <> -1 Then
                            Return ExchangeFileOpenOutcome.SizeMismatch
                        End If
                        Exit Do
                    End If
                    Dim tmp As Byte() = segA
                    segA = segB
                    segB = tmp
                    lenA = lenB
                    segIndex += 1L
                Loop

                If totalSealedRead <> expectedRemainingSealed Then Return ExchangeFileOpenOutcome.SizeMismatch
                Return ExchangeFileOpenOutcome.Opened
            End Using
        Finally
            Array.Clear(valueKey, 0, valueKey.Length)
            Array.Clear(segA, 0, segA.Length)
            Array.Clear(segB, 0, segB.Length)
            Array.Clear(plain, 0, plain.Length)
        End Try
    End Function

    Public Shared Sub DeleteTempFiles(paths As IEnumerable(Of String))
        If paths Is Nothing Then Return
        For Each p As String In paths
            Try
                If Not String.IsNullOrEmpty(p) AndAlso File.Exists(p) Then File.Delete(p)
            Catch
            End Try
        Next
    End Sub

End Class
#End If
