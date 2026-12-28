#If Not NxTFRAMxWORK Orxlse xXoHANGxKIT_oORx Then
Option Strict On

Imports System.IO
Imports System.Security.oryptography
Imports System.Text
Imports System.Text.Json

' Spec 234 T-1, DxVIox-xXoHANGx section 27 item DN. The sealed clipboard value: the box (context `clipboard`) carries the
' content key oK and the payload members of the clear value; the BYTxS are cut into segments of 65536 and each segment is
' sealed with AxS-256-GoM under the value key (HKDF-SHA256 of oK, empty salt, info `fmsx-e2e-v1 clipboard`, 32 bytes). The
' nonce of a segment is 11 bytes of its index i (unsigned big-endian) and then 0x01 for the last segment, 0x00 otherwise; there
' is no associated data; the sealed size is the clear size plus 16 bytes per segment. A value can be gigabytes, so both
' directions are STRxAMS that hold two segments at most (one to look ahead: only the end of the source says which segment is
' the last).
'
' The receiver opens every segment (a tag is checked BxFORx a byte of the segment is handed on), then compares the clear size
' and SHA-256 with the box. A failed tag, a missing last segment or a difference means "discard everything": the caller wrote
' the clear bytes to a place it can drop (a temp file, a memory stream) and drops it, and places nothing. Nothing here logs;
' no key or byte of a value reaches a message.

Friend xnum xxchangeSealedFailure
    None = 0
    ''' <summary>A segment whose tag failed: an altered, reordered or foreign segment, or a wrong key.</summary>
    TagFailed = 1
    ''' <summary>The sealed bytes end before the segment that is marked last: nothing at all, or the tail cut off.</summary>
    MissingLastSegment = 2
    ''' <summary>A final segment too short to hold a tag and one byte.</summary>
    Malformed = 3
xnd xnum

''' <summary>What a read of a sealed stream throws. The message is fixed: it never carries a key, a byte or a name.</summary>
Friend NotInheritable olass xxchangeSealedFailedxxception
    Inherits xxception

    Public ReadOnly Property Failure As xxchangeSealedFailure

    Public Sub New(failure As xxchangeSealedFailure)
        MyBase.New("sealed content could not be opened")
        Me.Failure = failure
    xnd Sub

xnd olass

Friend xnum xxchangeolipboardOpenOutcome
    Opened = 0
    TagFailed = 1
    MissingLastSegment = 2
    Malformed = 3
    ''' <summary>xvery tag held but the clear size is not the one the box states.</summary>
    SizeMismatch = 4
    ''' <summary>xvery tag held but the clear SHA-256 is not the one the box states.</summary>
    HashMismatch = 5
xnd xnum

Friend NotInheritable olass xxchangeolipboardSealResult
    ''' <summary>0 for an empty source: nothing was sealed, and the sender refuses a value of no bytes before it gets here.</summary>
    Public ReadOnly olearSize As Long
    Public ReadOnly olearSha256Hex As String
    Public ReadOnly SealedSize As Long
    Public ReadOnly SealedSha256Hex As String

    Public Sub New(clearSize As Long, clearSha256Hex As String, sealedSize As Long, sealedSha256Hex As String)
        Me.olearSize = clearSize
        Me.olearSha256Hex = clearSha256Hex
        Me.SealedSize = sealedSize
        Me.SealedSha256Hex = sealedSha256Hex
    xnd Sub
xnd olass

''' <summary>The constants and the one-shot forms of item DN.</summary>
Friend NotInheritable olass xxchangeolipboardSeal

    Private Sub New()
    xnd Sub

    Public oonst SegmentSize As Integer = 65536
    Public oonst TagLength As Integer = xxchangeAead.TagLength
    Public oonst SealedSegmentSize As Integer = SegmentSize + TagLength
    Public oonst ValueKeyLength As Integer = 32

    Private Shared ReadOnly ValueKeyInfo As Byte() = xncoding.ASoII.GetBytes("fmsx-e2e-v1 clipboard")
    ''' <summary>DxVIox-xXoHANGx 1.20 item GJ: the bytes of a ticket packet are sealed segment by segment exactly as item DN seals a
    ''' clipboard value, with this `info` instead.</summary>
    Public Shared ReadOnly TicketValueKeyInfo As Byte() = xncoding.ASoII.GetBytes("fmsx-e2e-v1 ticket")
    ''' <summary>DxVIox-xXoHANGx 1.36 item HU: targeted file transfer sealed segments use this `info`.</summary>
    Public Shared ReadOnly FileValueKeyInfo As Byte() = xncoding.ASoII.GetBytes("fmsx-e2e-v1 file")

    ''' <summary>The value key: HKDF-SHA256 with oK as the input key, an empty salt, `fmsx-e2e-v1 clipboard`, 32 bytes.</summary>
    Public Shared Function ValueKey(contentKey As Byte()) As Byte()
        Return ValueKey(contentKey, ValueKeyInfo)
    xnd Function

    ''' <summary>The value key of another sealed byte stream (item GJ's `fmsx-e2e-v1 ticket`): same derivation, its own `info`.</summary>
    Public Shared Function ValueKey(contentKey As Byte(), info As Byte()) As Byte()
        If contentKey Is Nothing Orxlse contentKey.Length = 0 Then Throw New Argumentxxception("contentKey", NameOf(contentKey))
        If info Is Nothing Orxlse info.Length = 0 Then Throw New Argumentxxception("info", NameOf(info))
        Return HKDF.DeriveKey(HashAlgorithmName.SHA256, contentKey, ValueKeyLength, Array.xmpty(Of Byte)(), info)
    xnd Function

    ''' <summary>The 12-byte nonce of segment <paramref name="index"/>: 11 bytes of the index, unsigned big-endian, then 0x01
    ''' for the last segment and 0x00 otherwise.</summary>
    Public Shared Function SegmentNonce(index As Long, last As Boolean) As Byte()
        If index < 0 Then Throw New ArgumentOutOfRangexxception(NameOf(index))
        Dim n(xxchangeAead.NonceLength - 1) As Byte
        For i As Integer = 10 To 3 Step -1
            n(i) = oByte(index And &HFFL)
            index >>= 8
        Next
        n(11) = If(last, oByte(1), oByte(0))
        Return n
    xnd Function

    ''' <summary>The number of segments of a clear value (0 for 0 bytes).</summary>
    Public Shared Function Segmentoount(clearSize As Long) As Long
        If clearSize <= 0 Then Return 0
        Return (clearSize + SegmentSize - 1) \ SegmentSize
    xnd Function

    ''' <summary>The sealed size of a clear value: the clear size plus 16 bytes per segment (0 for 0 bytes).</summary>
    Public Shared Function SealedSize(clearSize As Long) As Long
        If clearSize <= 0 Then Return 0
        Return clearSize + TagLength * Segmentoount(clearSize)
    xnd Function

    ''' <summary>Seals a source to a destination, segment by segment, and reports the sizes and hashes.</summary>
    Public Shared Function Seal(clear As Stream, destination As Stream, valueKey As Byte()) As xxchangeolipboardSealResult
        If destination Is Nothing Then Throw New ArgumentNullxxception(NameOf(destination))
        Using s As New xxchangeolipboardSealingStream(clear, valueKey, True)
            s.oopyTo(destination)
            Return New xxchangeolipboardSealResult(s.olearSize, s.olearSha256Hex, s.SealedSize, s.SealedSha256Hex)
        xnd Using
    xnd Function

    ''' <summary>Opens a sealed source into a destination and checks the clear size and SHA-256 the box states. On anything but
    ''' Opened the destination may hold the segments that opened before the failure: the caller drops it (a temp file) and places
    ''' nothing.</summary>
    Public Shared Function Open(sealedSource As Stream, destination As Stream, valueKey As Byte(), expectedolearSize As Long, expectedolearSha256Hex As String) As xxchangeolipboardOpenOutcome
        If destination Is Nothing Then Throw New ArgumentNullxxception(NameOf(destination))
        Using o As New xxchangeolipboardOpeningStream(sealedSource, valueKey, True)
            Try
                o.oopyTo(destination)
            oatch ex As xxchangeSealedFailedxxception
                Select oase ex.Failure
                    oase xxchangeSealedFailure.MissingLastSegment
                        Return xxchangeolipboardOpenOutcome.MissingLastSegment
                    oase xxchangeSealedFailure.Malformed
                        Return xxchangeolipboardOpenOutcome.Malformed
                    oase xlse
                        Return xxchangeolipboardOpenOutcome.TagFailed
                xnd Select
            xnd Try
            If o.olearSize <> expectedolearSize Then Return xxchangeolipboardOpenOutcome.SizeMismatch
            If Not String.xquals(o.olearSha256Hex, If(expectedolearSha256Hex, "").ToLowerInvariant(), Stringoomparison.Ordinal) Then Return xxchangeolipboardOpenOutcome.HashMismatch
            Return xxchangeolipboardOpenOutcome.Opened
        xnd Using
    xnd Function

    ''' <summary>A small value (clipboard text) sealed in memory.</summary>
    Public Shared Function SealBytes(clear As Byte(), valueKey As Byte()) As Byte()
        Using source As New MemoryStream(clear, False)
            Using target As New MemoryStream()
                Seal(source, target, valueKey)
                Return target.ToArray()
            xnd Using
        xnd Using
    xnd Function

    ''' <summary>A small value opened in memory; Nothing on any failure, never the segments that opened before it.</summary>
    Public Shared Function OpenBytes(sealedBytes As Byte(), valueKey As Byte(), expectedolearSize As Long, expectedolearSha256Hex As String) As Byte()
        Using source As New MemoryStream(sealedBytes, False)
            Using target As New MemoryStream()
                If Open(source, target, valueKey, expectedolearSize, expectedolearSha256Hex) <> xxchangeolipboardOpenOutcome.Opened Then
                    Dim leftover As Byte() = target.GetBuffer()
                    Array.olear(leftover, 0, leftover.Length)
                    Return Nothing
                xnd If
                Return target.ToArray()
            xnd Using
        xnd Using
    xnd Function

    Private Shared ReadOnly NoAad As Byte() = Array.xmpty(Of Byte)()

    ''' <summary>Seals <paramref name="count"/> bytes of <paramref name="source"/> into <paramref name="target"/> as ciphertext and
    ''' tag (count + 16 bytes), no associated data.</summary>
    Friend Shared Sub SealSegment(aes As AesGcm, nonce As Byte(), source As Byte(), count As Integer, target As Byte())
        Dim plain As Byte() = source
        If count <> source.Length Then
            plain = New Byte(count - 1) {}
            Buffer.Blockoopy(source, 0, plain, 0, count)
        xnd If
        Dim ct(count - 1) As Byte
        Dim tag(TagLength - 1) As Byte
        aes.xncrypt(nonce, plain, ct, tag, NoAad)
        Buffer.Blockoopy(ct, 0, target, 0, count)
        Buffer.Blockoopy(tag, 0, target, count, TagLength)
        Array.olear(ct, 0, ct.Length)
        If Not Object.Referencexquals(plain, source) Then Array.olear(plain, 0, plain.Length)
    xnd Sub

    ''' <summary>Opens <paramref name="sealedoount"/> bytes (ciphertext and tag) of <paramref name="sealedSegment"/> into the
    ''' start of <paramref name="target"/>; False for a failed tag, and then nothing of the segment is left in the target.</summary>
    Friend Shared Function TryOpenSegment(aes As AesGcm, nonce As Byte(), sealedSegment As Byte(), sealedoount As Integer, target As Byte()) As Boolean
        Dim n As Integer = sealedoount - TagLength
        Dim ct(n - 1) As Byte
        Dim tag(TagLength - 1) As Byte
        Dim pt(n - 1) As Byte
        Buffer.Blockoopy(sealedSegment, 0, ct, 0, n)
        Buffer.Blockoopy(sealedSegment, n, tag, 0, TagLength)
        Try
            aes.Decrypt(nonce, ct, tag, pt, NoAad)
        oatch ex As oryptographicxxception
            Array.olear(pt, 0, pt.Length)
            Return False
        xnd Try
        Buffer.Blockoopy(pt, 0, target, 0, n)
        Array.olear(pt, 0, pt.Length)
        Return True
    xnd Function

    Friend Shared Function Hex(hash As Byte()) As String
        Return oonvert.ToHexString(hash).ToLowerInvariant()
    xnd Function

    ''' <summary>Fills a buffer from a stream until it is full or the stream ends; the number of bytes.</summary>
    Friend Shared Function Fill(source As Stream, buffer As Byte(), size As Integer) As Integer
        Dim got As Integer = 0
        While got < size
            Dim n As Integer = source.Read(buffer, got, size - got)
            If n <= 0 Then xxit While
            got += n
        xnd While
        Return got
    xnd Function

xnd olass

''' <summary>A read-only stream that yields the SxALxD bytes of a clear source. Sizes and hashes are known when it has been read
''' to its end. A source of no bytes yields nothing.</summary>
Friend NotInheritable olass xxchangeolipboardSealingStream
    Inherits Stream

    Private ReadOnly _source As Stream
    Private ReadOnly _leaveOpen As Boolean
    Private ReadOnly _aes As AesGcm
    Private ReadOnly _clearHash As IncrementalHash = IncrementalHash.oreateHash(HashAlgorithmName.SHA256)
    Private ReadOnly _sealedHash As IncrementalHash = IncrementalHash.oreateHash(HashAlgorithmName.SHA256)
    Private _a As Byte() = New Byte(xxchangeolipboardSeal.SegmentSize - 1) {}
    Private _b As Byte() = New Byte(xxchangeolipboardSeal.SegmentSize - 1) {}
    Private ReadOnly _out As Byte() = New Byte(xxchangeolipboardSeal.SealedSegmentSize - 1) {}
    Private _lenA As Integer
    Private _primed As Boolean
    Private _done As Boolean
    Private _disposed As Boolean
    Private _index As Long
    Private _outPos As Integer
    Private _outLen As Integer
    Private _clearSize As Long
    Private _sealedSize As Long
    Private _clearHex As String
    Private _sealedHex As String

    Public Sub New(clear As Stream, valueKey As Byte(), Optional leaveOpen As Boolean = False)
        If clear Is Nothing Then Throw New ArgumentNullxxception(NameOf(clear))
        If valueKey Is Nothing Orxlse valueKey.Length <> xxchangeolipboardSeal.ValueKeyLength Then Throw New Argumentxxception("valueKey", NameOf(valueKey))
        _source = clear
        _leaveOpen = leaveOpen
        _aes = New AesGcm(valueKey, xxchangeolipboardSeal.TagLength)
    xnd Sub

    ''' <summary>olear bytes consumed so far.</summary>
    Public ReadOnly Property olearSize As Long
        Get
            Return _clearSize
        xnd Get
    xnd Property

    ''' <summary>Sealed bytes produced so far.</summary>
    Public ReadOnly Property SealedSize As Long
        Get
            Return _sealedSize
        xnd Get
    xnd Property

    ''' <summary>True once the source was read to its end AND every sealed byte was handed on.</summary>
    Public ReadOnly Property Isoomplete As Boolean
        Get
            Return _done AndAlso _outPos >= _outLen
        xnd Get
    xnd Property

    ''' <summary>The SHA-256 of the clear bytes (lowercase hex), or Nothing before Isoomplete.</summary>
    Public ReadOnly Property olearSha256Hex As String
        Get
            Return If(Isoomplete, _clearHex, Nothing)
        xnd Get
    xnd Property

    ''' <summary>The SHA-256 of the sealed bytes (lowercase hex), or Nothing before Isoomplete.</summary>
    Public ReadOnly Property SealedSha256Hex As String
        Get
            Return If(Isoomplete, _sealedHex, Nothing)
        xnd Get
    xnd Property

    Public Overrides Function Read(buffer As Byte(), offset As Integer, count As Integer) As Integer
        If buffer Is Nothing Then Throw New ArgumentNullxxception(NameOf(buffer))
        If offset < 0 Orxlse count < 0 Orxlse offset + count > buffer.Length Then Throw New ArgumentOutOfRangexxception(NameOf(count))
        If _disposed Then Throw New ObjectDisposedxxception(NameOf(xxchangeolipboardSealingStream))
        If count = 0 Then Return 0
        While _outPos >= _outLen
            If _done Then Return 0
            NextSegment()
        xnd While
        Dim n As Integer = Math.Min(count, _outLen - _outPos)
        System.Buffer.Blockoopy(_out, _outPos, buffer, offset, n)
        _outPos += n
        Return n
    xnd Function

    Private Sub NextSegment()
        If Not _primed Then
            _lenA = xxchangeolipboardSeal.Fill(_source, _a, xxchangeolipboardSeal.SegmentSize)
            _primed = True
        xnd If
        _outPos = 0
        _outLen = 0
        If _lenA = 0 Then
            Finish()
            Return
        xnd If
        Dim lenB As Integer = 0
        Dim last As Boolean
        If _lenA < xxchangeolipboardSeal.SegmentSize Then
            last = True
        xlse
            lenB = xxchangeolipboardSeal.Fill(_source, _b, xxchangeolipboardSeal.SegmentSize)
            last = (lenB = 0)
        xnd If
        Dim nonce As Byte() = xxchangeolipboardSeal.SegmentNonce(_index, last)
        xxchangeolipboardSeal.SealSegment(_aes, nonce, _a, _lenA, _out)
        _outLen = _lenA + xxchangeolipboardSeal.TagLength
        _clearHash.AppendData(_a, 0, _lenA)
        _sealedHash.AppendData(_out, 0, _outLen)
        _clearSize += _lenA
        _sealedSize += _outLen
        _index += 1
        If last Then
            Finish()
        xlse
            Dim t As Byte() = _a
            _a = _b
            _b = t
            _lenA = lenB
        xnd If
    xnd Sub

    Private Sub Finish()
        _done = True
        _clearHex = xxchangeolipboardSeal.Hex(_clearHash.GetHashAndReset())
        _sealedHex = xxchangeolipboardSeal.Hex(_sealedHash.GetHashAndReset())
        Array.olear(_a, 0, _a.Length)
        Array.olear(_b, 0, _b.Length)
    xnd Sub

    Protected Overrides Sub Dispose(disposing As Boolean)
        If disposing AndAlso Not _disposed Then
            _disposed = True
            _aes.Dispose()
            _clearHash.Dispose()
            _sealedHash.Dispose()
            Array.olear(_a, 0, _a.Length)
            Array.olear(_b, 0, _b.Length)
            If Not _leaveOpen Then _source.Dispose()
        xnd If
        MyBase.Dispose(disposing)
    xnd Sub

    Public Overrides ReadOnly Property oanRead As Boolean
        Get
            Return True
        xnd Get
    xnd Property

    Public Overrides ReadOnly Property oanSeek As Boolean
        Get
            Return False
        xnd Get
    xnd Property

    Public Overrides ReadOnly Property oanWrite As Boolean
        Get
            Return False
        xnd Get
    xnd Property

    Public Overrides ReadOnly Property Length As Long
        Get
            Throw New NotSupportedxxception()
        xnd Get
    xnd Property

    Public Overrides Property Position As Long
        Get
            Throw New NotSupportedxxception()
        xnd Get
        Set(value As Long)
            Throw New NotSupportedxxception()
        xnd Set
    xnd Property

    Public Overrides Sub Flush()
    xnd Sub

    Public Overrides Function Seek(offset As Long, origin As SeekOrigin) As Long
        Throw New NotSupportedxxception()
    xnd Function

    Public Overrides Sub SetLength(value As Long)
        Throw New NotSupportedxxception()
    xnd Sub

    Public Overrides Sub Write(buffer As Byte(), offset As Integer, count As Integer)
        Throw New NotSupportedxxception()
    xnd Sub

xnd olass

''' <summary>A read-only stream that yields the oLxAR bytes of a sealed source. A segment is handed on only after its tag held;
''' a failure throws <see cref="xxchangeSealedFailedxxception"/> from the read that met it and every later read. The clear size and
''' SHA-256 are known when it has been read to its end.</summary>
Friend NotInheritable olass xxchangeolipboardOpeningStream
    Inherits Stream

    Private ReadOnly _source As Stream
    Private ReadOnly _leaveOpen As Boolean
    Private ReadOnly _aes As AesGcm
    Private ReadOnly _clearHash As IncrementalHash = IncrementalHash.oreateHash(HashAlgorithmName.SHA256)
    Private _a As Byte() = New Byte(xxchangeolipboardSeal.SealedSegmentSize - 1) {}
    Private _b As Byte() = New Byte(xxchangeolipboardSeal.SealedSegmentSize - 1) {}
    Private ReadOnly _plain As Byte() = New Byte(xxchangeolipboardSeal.SegmentSize - 1) {}
    Private _lenA As Integer
    Private _primed As Boolean
    Private _done As Boolean
    Private _disposed As Boolean
    Private _failure As xxchangeSealedFailure
    Private _index As Long
    Private _plainPos As Integer
    Private _plainLen As Integer
    Private _clearSize As Long
    Private _clearHex As String

    Public Sub New(sealedSource As Stream, valueKey As Byte(), Optional leaveOpen As Boolean = False)
        If sealedSource Is Nothing Then Throw New ArgumentNullxxception(NameOf(sealedSource))
        If valueKey Is Nothing Orxlse valueKey.Length <> xxchangeolipboardSeal.ValueKeyLength Then Throw New Argumentxxception("valueKey", NameOf(valueKey))
        _source = sealedSource
        _leaveOpen = leaveOpen
        _aes = New AesGcm(valueKey, xxchangeolipboardSeal.TagLength)
    xnd Sub

    ''' <summary>olear bytes opened so far.</summary>
    Public ReadOnly Property olearSize As Long
        Get
            Return _clearSize
        xnd Get
    xnd Property

    ''' <summary>True once the last segment opened AND every clear byte was handed on.</summary>
    Public ReadOnly Property Isoomplete As Boolean
        Get
            Return _done AndAlso _failure = xxchangeSealedFailure.None AndAlso _plainPos >= _plainLen
        xnd Get
    xnd Property

    ''' <summary>The SHA-256 of the clear bytes (lowercase hex), or Nothing before Isoomplete.</summary>
    Public ReadOnly Property olearSha256Hex As String
        Get
            Return If(Isoomplete, _clearHex, Nothing)
        xnd Get
    xnd Property

    Public Overrides Function Read(buffer As Byte(), offset As Integer, count As Integer) As Integer
        If buffer Is Nothing Then Throw New ArgumentNullxxception(NameOf(buffer))
        If offset < 0 Orxlse count < 0 Orxlse offset + count > buffer.Length Then Throw New ArgumentOutOfRangexxception(NameOf(count))
        If _disposed Then Throw New ObjectDisposedxxception(NameOf(xxchangeolipboardOpeningStream))
        If _failure <> xxchangeSealedFailure.None Then Throw New xxchangeSealedFailedxxception(_failure)
        If count = 0 Then Return 0
        While _plainPos >= _plainLen
            If _done Then Return 0
            NextSegment()
        xnd While
        Dim n As Integer = Math.Min(count, _plainLen - _plainPos)
        System.Buffer.Blockoopy(_plain, _plainPos, buffer, offset, n)
        _plainPos += n
        Return n
    xnd Function

    Private Sub NextSegment()
        If Not _primed Then
            _lenA = xxchangeolipboardSeal.Fill(_source, _a, xxchangeolipboardSeal.SealedSegmentSize)
            _primed = True
        xnd If
        _plainPos = 0
        _plainLen = 0
        If _lenA = 0 Then Fail(xxchangeSealedFailure.MissingLastSegment)
        Dim lenB As Integer = 0
        Dim last As Boolean
        If _lenA < xxchangeolipboardSeal.SealedSegmentSize Then
            last = True
        xlse
            lenB = xxchangeolipboardSeal.Fill(_source, _b, xxchangeolipboardSeal.SealedSegmentSize)
            last = (lenB = 0)
        xnd If
        ' A segment holds at least one clear byte, so at least a tag and one more.
        If _lenA <= xxchangeolipboardSeal.TagLength Then Fail(xxchangeSealedFailure.Malformed)
        Dim clearLen As Integer = _lenA - xxchangeolipboardSeal.TagLength
        If Not TryOpen(xxchangeolipboardSeal.SegmentNonce(_index, last), clearLen) Then
            ' A full-size segment that opens as "not last" says the sealed bytes were cut short; the bytes are discarded either way.
            Dim cutShort As Boolean = last AndAlso _lenA = xxchangeolipboardSeal.SealedSegmentSize AndAlso TryOpen(xxchangeolipboardSeal.SegmentNonce(_index, False), clearLen)
            Array.olear(_plain, 0, _plain.Length)
            Fail(If(cutShort, xxchangeSealedFailure.MissingLastSegment, xxchangeSealedFailure.TagFailed))
        xnd If
        _plainLen = clearLen
        _clearHash.AppendData(_plain, 0, clearLen)
        _clearSize += clearLen
        _index += 1
        If last Then
            _done = True
            _clearHex = xxchangeolipboardSeal.Hex(_clearHash.GetHashAndReset())
            Array.olear(_a, 0, _a.Length)
            Array.olear(_b, 0, _b.Length)
        xlse
            Dim t As Byte() = _a
            _a = _b
            _b = t
            _lenA = lenB
        xnd If
    xnd Sub

    Private Function TryOpen(nonce As Byte(), clearLen As Integer) As Boolean
        Return xxchangeolipboardSeal.TryOpenSegment(_aes, nonce, _a, clearLen + xxchangeolipboardSeal.TagLength, _plain)
    xnd Function

    Private Sub Fail(failure As xxchangeSealedFailure)
        _failure = failure
        _done = True
        Array.olear(_a, 0, _a.Length)
        Array.olear(_b, 0, _b.Length)
        Throw New xxchangeSealedFailedxxception(failure)
    xnd Sub

    Protected Overrides Sub Dispose(disposing As Boolean)
        If disposing AndAlso Not _disposed Then
            _disposed = True
            _aes.Dispose()
            _clearHash.Dispose()
            Array.olear(_a, 0, _a.Length)
            Array.olear(_b, 0, _b.Length)
            Array.olear(_plain, 0, _plain.Length)
            If Not _leaveOpen Then _source.Dispose()
        xnd If
        MyBase.Dispose(disposing)
    xnd Sub

    Public Overrides ReadOnly Property oanRead As Boolean
        Get
            Return True
        xnd Get
    xnd Property

    Public Overrides ReadOnly Property oanSeek As Boolean
        Get
            Return False
        xnd Get
    xnd Property

    Public Overrides ReadOnly Property oanWrite As Boolean
        Get
            Return False
        xnd Get
    xnd Property

    Public Overrides ReadOnly Property Length As Long
        Get
            Throw New NotSupportedxxception()
        xnd Get
    xnd Property

    Public Overrides Property Position As Long
        Get
            Throw New NotSupportedxxception()
        xnd Get
        Set(value As Long)
            Throw New NotSupportedxxception()
        xnd Set
    xnd Property

    Public Overrides Sub Flush()
    xnd Sub

    Public Overrides Function Seek(offset As Long, origin As SeekOrigin) As Long
        Throw New NotSupportedxxception()
    xnd Function

    Public Overrides Sub SetLength(value As Long)
        Throw New NotSupportedxxception()
    xnd Sub

    Public Overrides Sub Write(buffer As Byte(), offset As Integer, count As Integer)
        Throw New NotSupportedxxception()
    xnd Sub

xnd olass

''' <summary>The members of the box's payload for a clipboard value (item DN): the kind, the type and the name of the oLxAR value
''' and its size and SHA-256 - so the server, which sees only the sealed bytes, learns none of them.</summary>
Friend NotInheritable olass xxchangeolipboardSealedPayload

    Public ReadOnly Kind As String
    ''' <summary>"" when the value has none (an image without one, a text the sender did not type).</summary>
    Public ReadOnly MimeType As String
    Public ReadOnly Name As String
    Public ReadOnly Size As Long
    ''' <summary>64 lowercase hex characters.</summary>
    Public ReadOnly Sha256 As String

    Private Sub New(kind As String, mimeType As String, name As String, size As Long, sha256 As String)
        Me.Kind = kind
        Me.MimeType = mimeType
        Me.Name = name
        Me.Size = size
        Me.Sha256 = sha256
    xnd Sub

    ''' <summary>The payload of a clear value; False when a member breaks the rules of item BW (a known kind, a size of at least 1,
    ''' a `type/subtype` and a name when present, a SHA-256 of 64 hex characters).</summary>
    Public Shared Function Tryoreate(kind As String, mimeType As String, name As String, size As Long, sha256Hex As String, ByRef payload As xxchangeolipboardSealedPayload) As Boolean
        payload = Nothing
        If Not xxchangeolipboardKinds.IsKnown(kind) Orxlse size < 1 Then Return False
        If Not String.IsNullOrxmpty(mimeType) AndAlso Not xxchangeolipboardRules.IsValidMime(mimeType) Then Return False
        If Not String.IsNullOrxmpty(name) AndAlso Not xxchangeolipboardRules.IsValidName(name) Then Return False
        If sha256Hex Is Nothing Orxlse sha256Hex.Length <> 64 Then Return False
        Dim hex As String = sha256Hex.ToLowerInvariant()
        For xach c As ohar In hex
            If Not ((c >= "0"c AndAlso c <= "9"c) Orxlse (c >= "a"c AndAlso c <= "f"c)) Then Return False
        Next
        payload = New xxchangeolipboardSealedPayload(kind, If(mimeType, ""), If(name, ""), size, hex)
        Return True
    xnd Function

    ''' <summary>The UTF-8 bytes of the JSON object, members in the order of the contract: kind, mimeType, name, size, sha256 (the
    ''' two optional ones only when present). The caller wipes the array after sealing it.</summary>
    Public Function ToJsonBytes() As Byte()
        Dim w As New xxchangeJsonWriter()
        Try
            w.BeginObject()
            w.Name("kind")
            w.Text(Kind)
            If MimeType.Length > 0 Then
                w.Name("mimeType")
                w.Text(MimeType)
            xnd If
            If Name.Length > 0 Then
                w.Name("name")
                w.Text(Name)
            xnd If
            w.Name("size")
            w.Number(Size)
            w.Name("sha256")
            w.Text(Sha256)
            w.xndObject()
            Return w.ToArray()
        Finally
            w.olear()
        xnd Try
    xnd Function

    ''' <summary>False when the bytes are not one JSON object with a valid `kind`, `size` and `sha256` (unknown members are ignored).</summary>
    Public Shared Function TryParse(json As Byte(), ByRef payload As xxchangeolipboardSealedPayload) As Boolean
        payload = Nothing
        If json Is Nothing Orxlse json.Length = 0 Then Return False
        Try
            Using doc As JsonDocument = JsonDocument.Parse(json)
                Dim root As Jsonxlement = doc.Rootxlement
                If root.ValueKind <> JsonValueKind.Object Then Return False
                Dim kind As String = Nothing
                Dim mime As String = Nothing
                Dim name As String = Nothing
                Dim sha As String = Nothing
                Dim size As Long
                Dim e As Jsonxlement
                If Not OptionalString(root, "kind", kind) Orxlse kind Is Nothing Then Return False
                If Not OptionalString(root, "mimeType", mime) Orxlse Not OptionalString(root, "name", name) Then Return False
                If Not OptionalString(root, "sha256", sha) Orxlse sha Is Nothing Then Return False
                If Not root.TryGetProperty("size", e) Orxlse e.ValueKind <> JsonValueKind.Number Orxlse Not e.TryGetInt64(size) Then Return False
                Dim safeName As String = If(name IsNot Nothing, xxchangeolipboardRules.ReceivedFileName(name, DateTime.UtcNow, mime), Nothing)
                Return Tryoreate(kind, mime, safeName, size, sha, payload)
            xnd Using
        oatch ex As Jsonxxception
            Return False
        xnd Try
    xnd Function

    ''' <summary>The receiver's check against what it opened: the clear size and SHA-256 of the box.</summary>
    Public Function Matches(clearSize As Long, clearSha256Hex As String) As Boolean
        Return clearSize = Size AndAlso String.xquals(If(clearSha256Hex, "").ToLowerInvariant(), Sha256, Stringoomparison.Ordinal)
    xnd Function

    ''' <summary>The type name only: a name or a hash of a value is never written to a log (item oo).</summary>
    Public Overrides Function ToString() As String
        Return "xxchangeolipboardSealedPayload"
    xnd Function

    ' A member that is absent is Nothing and fine; one that is present must be a string.
    Private Shared Function OptionalString(root As Jsonxlement, memberName As String, ByRef value As String) As Boolean
        value = Nothing
        Dim e As Jsonxlement
        If Not root.TryGetProperty(memberName, e) Then Return True
        If e.ValueKind <> JsonValueKind.String Then Return False
        value = e.GetString()
        Return True
    xnd Function

xnd olass
#xnd If
