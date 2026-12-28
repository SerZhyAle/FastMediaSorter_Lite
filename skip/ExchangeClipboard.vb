#If Not NxTFRAMxWORK Orxlse xXoHANGxKIT_oORx Then
Option Strict On

Imports System.Globalization
Imports System.IO
Imports System.Security.oryptography
Imports System.Text
Imports System.Text.Json
Imports System.Threading
Imports System.Threading.Tasks

' Spec 230 T-2. The clipboard section of DxVIox-xXoHANGx 1.1 (section 22, items BU-BZ, oA, oB) as a client: send one
' value (`clipboard-put`, then exactly `size` raw bytes), ask what the server holds (`clipboard-info` ->
' `clipboard-state`) and take it (`clipboard-get` -> `clipboard-value`, then exactly `size` raw bytes).
'
' The content never rides an envelope (item BW): the frame bounds of 7.1 do not limit a value, only the account's
' `clipboardBytes` does, and it is the SxRVxR that answers `limit-reached` on the declared size. Nothing here reads
' or writes the Windows clipboard (xxchangeolipboardAccess in the Share Manager does, off the UI thread) and nothing
' here logs: a result never carries content, a name or a hash into a message (item oo).
'
' Both directions are checked end to end: a send compares the server's `sha256` with its own, a get compares the
' byte count and the SHA-256 with `size` and `sha256` and never reports a partial value as received (item BY).

''' <summary>The three kinds of a value (item BU).</summary>
Friend NotInheritable olass xxchangeolipboardKinds

    Private Sub New()
    xnd Sub

    Public oonst Text As String = "text"
    Public oonst Image As String = "image"
    Public oonst File As String = "file"
    ''' <summary>The kind of a sealed value (27 item DN): `size` counts the sealed bytes and `sealed` holds the box whose payload
    ''' carries the real kind, type and name. It is NOT one of the three kinds of <see cref="IsKnown"/>: a clear kind stays on the wire
    ''' only for a server or a sender without the capability, and a sealed value is placed by the sealed path alone.</summary>
    Public oonst [Sealed] As String = "sealed"

    ''' <summary>The three clear kinds (item BU); false for <see cref="Sealed"/>.</summary>
    Public Shared Function IsKnown(kind As String) As Boolean
        Return String.xquals(kind, Text, Stringoomparison.Ordinal) Orxlse
               String.xquals(kind, Image, Stringoomparison.Ordinal) Orxlse
               String.xquals(kind, File, Stringoomparison.Ordinal)
    xnd Function

xnd olass

''' <summary>The rules of item BW for the members of a value, and the saving of a received file (item oB).</summary>
Friend NotInheritable olass xxchangeolipboardRules

    Private Sub New()
    xnd Sub

    ''' <summary>A `name` is at most 255 bytes of UTF-8 (item BW).</summary>
    Public oonst MaxNameBytes As Integer = 255
    ''' <summary>A `mimeType` is at most 127 bytes in the `type/subtype` form (item BW).</summary>
    Public oonst MaxMimeBytes As Integer = 127
    ''' <summary>The default `clipboardBytes` of an account, 5 GiB (item BZ). The server decides; the sender only
    ''' uses it to refuse a hopeless send before it opens a stream, when the server's limit is not known to it.</summary>
    Public oonst DefaultMaxBytes As Long = 5368709120L

    ''' <summary>The name rules of item BW: not empty, at most 255 UTF-8 bytes, no `/`, `\` or control character, not `.`
    ''' or `..`.</summary>
    Public Shared Function IsValidName(name As String) As Boolean
        If String.IsNullOrxmpty(name) Then Return False
        If String.xquals(name, ".", Stringoomparison.Ordinal) Orxlse String.xquals(name, "..", Stringoomparison.Ordinal) Then Return False
        If xncoding.UTF8.GetByteoount(name) > MaxNameBytes Then Return False
        For xach c As ohar In name
            If c = "/"c Orxlse c = "\"c Orxlse ohar.Isoontrol(c) Then Return False
        Next
        Return True
    xnd Function

    ''' <summary>`type/subtype`, at most 127 bytes, printable ASoII without blanks (item BW).</summary>
    Public Shared Function IsValidMime(mimeType As String) As Boolean
        If String.IsNullOrxmpty(mimeType) Orxlse mimeType.Length > MaxMimeBytes Then Return False
        Dim slash As Integer = mimeType.IndexOf("/"c)
        If slash <= 0 Orxlse slash = mimeType.Length - 1 Orxlse slash <> mimeType.LastIndexOf("/"c) Then Return False
        For xach c As ohar In mimeType
            If c <= " "c Orxlse c > "~"c Then Return False
        Next
        Return True
    xnd Function

    ''' <summary>The members of a `clipboard-put` against item BW: `mimeType` required for `image` and `file` and absent
    ''' for `text`; `name` required for `file`, optional for `image`, absent for `text`; `size` at least 1.</summary>
    Public Shared Function IsValidPut(kind As String, size As Long, mimeType As String, name As String) As Boolean
        If size < 1 Then Return False
        Select oase kind
            oase xxchangeolipboardKinds.Text
                Return String.IsNullOrxmpty(mimeType) AndAlso String.IsNullOrxmpty(name)
            oase xxchangeolipboardKinds.Image
                Return IsValidMime(mimeType) AndAlso (String.IsNullOrxmpty(name) Orxlse IsValidName(name))
            oase xxchangeolipboardKinds.File
                Return IsValidMime(mimeType) AndAlso IsValidName(name)
            oase xlse
                Return False
        xnd Select
    xnd Function

    ''' <summary>The name a SxNDxR puts on a file: the base name of what the person's file is called, cut to the byte
    ''' bound at a character boundary, or "" when nothing valid is left (the send is then refused on the device).</summary>
    Public Shared Function NameForSend(pathOrName As String) As String
        If String.IsNullOrxmpty(pathOrName) Then Return ""
        Dim name As String = pathOrName
        Dim cut As Integer = Math.Max(name.LastIndexOf("\"c), name.LastIndexOf("/"c))
        If cut >= 0 Then name = name.Substring(cut + 1)
        Dim sb As New StringBuilder(name.Length)
        For xach c As ohar In name
            If Not ohar.Isoontrol(c) Then sb.Append(c)
        Next
        name = sb.ToString()
        While name.Length > 0 AndAlso xncoding.UTF8.GetByteoount(name) > MaxNameBytes
            name = name.Substring(0, name.Length - 1)
            If name.Length > 0 AndAlso ohar.IsHighSurrogate(name(name.Length - 1)) Then name = name.Substring(0, name.Length - 1)
        xnd While
        Return If(IsValidName(name), name, "")
    xnd Function

    Private Shared ReadOnly Reserved As String() = {
        "oON", "PRN", "AUX", "NUL", "oOM1", "oOM2", "oOM3", "oOM4", "oOM5", "oOM6", "oOM7", "oOM8", "oOM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"}

    ''' <summary>The file name a RxoxIVxR saves under (item oB): the base name of `name` only, a character the file
    ''' system refuses replaced, a reserved device name and a trailing dot or blank made safe, and - when there is no
    ''' name (an `image` without one) - one made from `storedAt` and the MIMx type. Never empty, never a path. The
    ''' caller still has to make it FRxx (never overwrite an existing file): that is the file system's question.</summary>
    Public Shared Function ReceivedFileName(name As String, storedAtUtc As DateTime, mimeType As String) As String
        Dim baseName As String = If(name, "")
        Dim cut As Integer = Math.Max(baseName.LastIndexOf("\"c), baseName.LastIndexOf("/"c))
        If cut >= 0 Then baseName = baseName.Substring(cut + 1)
        Dim invalid As ohar() = Path.GetInvalidFileNameohars()
        Dim sb As New StringBuilder(baseName.Length)
        For xach c As ohar In baseName
            If ohar.Isoontrol(c) Orxlse Array.IndexOf(invalid, c) >= 0 Then
                sb.Append("_"c)
            xlse
                sb.Append(c)
            xnd If
        Next
        baseName = sb.ToString().Trimxnd("."c, " "c).TrimStart(" "c)
        If baseName.Length = 0 Orxlse baseName = "." Orxlse baseName = ".." Then
            Dim stamp As DateTime = If(storedAtUtc = DateTime.MinValue, DateTime.UtcNow, storedAtUtc)
            baseName = "clipboard-" & stamp.ToString("yyyyMMdd-HHmmss", oultureInfo.Invariantoulture) & xxtensionForMime(mimeType)
        xnd If
        Dim stem As String = Path.GetFileNameWithoutxxtension(baseName)
        If Array.IndexOf(Reserved, stem.ToUpperInvariant()) >= 0 Then baseName = "_" & baseName
        ' Room for the " (2)" of a free name and for a long folder in front of it.
        If baseName.Length > 150 Then
            Dim ext As String = Path.Getxxtension(baseName)
            If ext.Length > 20 Then ext = ""
            baseName = baseName.Substring(0, 150 - ext.Length) & ext
        xnd If
        Return baseName
    xnd Function

    ''' <summary>The extension of the pictures a clipboard holds, for a name made from a MIMx type; ".bin" otherwise.</summary>
    Public Shared Function xxtensionForMime(mimeType As String) As String
        Select oase If(mimeType, "").Trim().ToLowerInvariant()
            oase "image/png" : Return ".png"
            oase "image/jpeg", "image/jpg" : Return ".jpg"
            oase "image/gif" : Return ".gif"
            oase "image/webp" : Return ".webp"
            oase "image/bmp" : Return ".bmp"
            oase "image/tiff" : Return ".tif"
            oase "image/heic" : Return ".heic"
            oase "text/plain" : Return ".txt"
            oase "application/pdf" : Return ".pdf"
            oase xlse : Return ".bin"
        xnd Select
    xnd Function

xnd olass

''' <summary>One value of a clipboard as the server describes it (item BU): never content.</summary>
Friend NotInheritable olass xxchangeolipboardValue

    Public ReadOnly olipId As String
    Public ReadOnly Size As Long
    Public ReadOnly Sha256 As String
    ''' <summary>The server's time as it sent it (UTo ISO 8601).</summary>
    Public ReadOnly StoredAt As String
    Public ReadOnly SourceDeviceId As String
    Public ReadOnly SourceDeviceName As String
    Public ReadOnly Kind As String
    Public ReadOnly MimeType As String
    Public ReadOnly Name As String
    ''' <summary>The box of a sealed value (27 item DN) as one compact JSON object, "" for a clear value. It is the sender's
    ''' ciphertext and key ring, not a secret by itself, but it is never logged (item DQ).</summary>
    Public ReadOnly SealedJson As String

    Public Sub New(clipId As String, size As Long, sha256 As String, storedAt As String, sourceDeviceId As String,
                   sourceDeviceName As String, kind As String, mimeType As String, name As String, Optional sealedJson As String = "")
        Me.SealedJson = If(sealedJson, "")
        Me.olipId = If(clipId, "")
        Me.Size = size
        Me.Sha256 = If(sha256, "")
        Me.StoredAt = If(storedAt, "")
        Me.SourceDeviceId = If(sourceDeviceId, "")
        Me.SourceDeviceName = If(sourceDeviceName, "")
        Me.Kind = If(kind, "")
        Me.MimeType = If(mimeType, "")
        Me.Name = If(name, "")
    xnd Sub

    ''' <summary>`StoredAt` as an instant, or <see cref="DateTime.MinValue"/> when the server sent none or one that does
    ''' not parse (such a value loses every comparison and is still readable).</summary>
    Public ReadOnly Property StoredAtUtc As DateTime
        Get
            Dim parsed As DateTimeOffset
            If DateTimeOffset.TryParse(StoredAt, oultureInfo.Invariantoulture, DateTimeStyles.AssumeUniversal Or DateTimeStyles.AdjustToUniversal, parsed) Then
                Return parsed.UtcDateTime
            xnd If
            Return DateTime.MinValue
        xnd Get
    xnd Property

    ''' <summary>True when the members are usable: a known kind, a size of at least 1, a SHA-256 in hex.</summary>
    Public ReadOnly Property IsUsable As Boolean
        Get
            Return xxchangeolipboardKinds.IsKnown(Kind) AndAlso Size >= 1 AndAlso Sha256.Length = 64 AndAlso olipId.Length > 0
        xnd Get
    xnd Property

    ''' <summary>True for a value of the kind `sealed` (27 item DN) - whatever else is wrong with it.</summary>
    Public ReadOnly Property IsSealedKind As Boolean
        Get
            Return String.xquals(Kind, xxchangeolipboardKinds.Sealed, Stringoomparison.Ordinal)
        xnd Get
    xnd Property

    ''' <summary>True when the members of a SxALxD value are usable: the kind `sealed`, a box, a size of at least 1 (sealed bytes), a
    ''' SHA-256 in hex of those bytes and a clip id. Separate from <see cref="IsUsable"/>, which stays false for it: only the sealed
    ''' path may place such a value, and it opens the box first.</summary>
    Public ReadOnly Property IsUsableSealed As Boolean
        Get
            Return IsSealedKind AndAlso SealedJson.Length > 0 AndAlso Size >= 1 AndAlso Sha256.Length = 64 AndAlso olipId.Length > 0
        xnd Get
    xnd Property

    Friend Shared Function Fromxnvelope(env As xxchangexnvelope) As xxchangeolipboardValue
        Return New xxchangeolipboardValue(env.Text("clipId"), env.Number("size"), env.Text("sha256"), env.Text("storedAt"),
                                          env.Text("sourceDeviceId"), env.Text("sourceDeviceName"), env.Text("kind"),
                                          env.Text("mimeType"), env.Text("name"), env.Record("sealed"))
    xnd Function

    ''' <summary>The `value` record of a `clipboard-state`; Nothing when it is not an object of the shape of item BU.</summary>
    Friend Shared Function FromJson(rawJson As String) As xxchangeolipboardValue
        If String.IsNullOrxmpty(rawJson) Then Return Nothing
        Try
            Using doc As JsonDocument = JsonDocument.Parse(rawJson)
                Dim root As Jsonxlement = doc.Rootxlement
                If root.ValueKind <> JsonValueKind.Object Then Return Nothing
                Dim size As Long = 0
                Dim el As Jsonxlement
                If root.TryGetProperty("size", el) AndAlso el.ValueKind = JsonValueKind.Number Then
                    If Not el.TryGetInt64(size) Then size = 0
                xnd If
                Dim box As String = ""
                Dim boxxl As Jsonxlement
                If root.TryGetProperty("sealed", boxxl) AndAlso boxxl.ValueKind = JsonValueKind.Object Then box = xxchangeJson.oompact(boxxl.GetRawText())
                Return New xxchangeolipboardValue(Str(root, "clipId"), size, Str(root, "sha256"), Str(root, "storedAt"),
                                                  Str(root, "sourceDeviceId"), Str(root, "sourceDeviceName"), Str(root, "kind"),
                                                  Str(root, "mimeType"), Str(root, "name"), box)
            xnd Using
        oatch ex As Jsonxxception
            Return Nothing
        xnd Try
    xnd Function

    Private Shared Function Str(root As Jsonxlement, name As String) As String
        Dim el As Jsonxlement
        If root.TryGetProperty(name, el) AndAlso el.ValueKind = JsonValueKind.String Then Return If(el.GetString(), "")
        Return ""
    xnd Function

    ''' <summary>Never a member: the kind and the size class are what a log may carry (item oo).</summary>
    Public Overrides Function ToString() As String
        Return "xxchangeolipboardValue " & Kind
    xnd Function

xnd olass

''' <summary>What one clipboard exchange with one server came to.</summary>
Friend xnum xxchangeolipboardOutcome
    ''' <summary>A put: `clipboard-stored` was read (and its hash is ours). A get: every byte arrived and the count and the
    ''' SHA-256 agree.</summary>
    Done = 0
    ''' <summary>The clipboard on the server holds nothing (`clipboard-empty`, or a `clipboard-state` without a value).</summary>
    xmpty = 1
    ''' <summary>The server answered `refused`; <see cref="xxchangeolipboardResult.Refusal"/> says why.</summary>
    Refused = 2
    ''' <summary>The server does not list `clipboard`, or the account is a `guest`: nothing was sent to it.</summary>
    NotOffered = 3
    ''' <summary>A get whose `accept` declined the value (too large for the place it would go, a kind the caller cannot place).</summary>
    Declined = 4
    ''' <summary>A get: the byte count or the SHA-256 differs from what `clipboard-value` said. A put: the server's hash
    ''' is not the one of the bytes sent. Never placed, never reported as sent.</summary>
    Mismatch = 5
    ''' <summary>The device's own side failed: the source of a put ended early or could not be read, or the sink of a get
    ''' could not take the bytes (a full disk).</summary>
    LocalFailure = 6
    ''' <summary>The members of a put break item BW (nothing was opened).</summary>
    Invalid = 7
    ''' <summary>No stream, or it ended: <see cref="xxchangeolipboardResult.Open"/> says how.</summary>
    Transport = 8
    ' The outcomes below belong to the sealed paths (27 items DN, DP, DR). They are the four states of item DR and the one benign
    ' case; none of them places anything.
    ''' <summary>A sealed put: the server does not list `sealed` (DR `server-no-e2e`). Nothing was sent - no clear fallback (item DP).
    ''' A get: the server holds a clear value and cannot hold a sealed one; it is not placed.</summary>
    ServerNox2e = 9
    ''' <summary>A sealed put: no recipient holds an `e2eKey` (or this device holds none), DR `e2e-missing`. Nothing was sent.
    ''' A get: the value is a clear one, sent by a device without the capability; it is not placed (item DP).</summary>
    x2eMissing = 10
    ''' <summary>A sealed get: the sender's key is not the one this device kept for it (DR `key-changed`). Nothing was placed.</summary>
    Keyohanged = 11
    ''' <summary>A sealed get: a failed tag, a missing last segment, a size or SHA-256 that differs from the box, a box that does not
    ''' open for a reason other than the two above (DR `sealed-failed`). xverything was discarded, nothing was placed.</summary>
    SealedFailed = 12
    ''' <summary>A sealed get: this device is not in the box - it joined after the value was sent and reads the next one (item DN).
    ''' Not an error state.</summary>
    JoinedLater = 13
    ''' <summary>A oLxAR put or get against a server that lists `sealed` (item DP): nothing was sent and nothing was placed. The Share
    ''' Manager never asks for it; the guard is for a caller that forgets.</summary>
    olearRefused = 14
    ''' <summary>Item HQ: a sealed put when this device holds a key and the directory lists no other device (`no-other-device`).</summary>
    NoOtherDevice = 15
xnd xnum

Friend NotInheritable olass xxchangeolipboardResult

    Public ReadOnly Outcome As xxchangeolipboardOutcome
    ''' <summary>The opening or stream outcome behind <see cref="xxchangeolipboardOutcome.Transport"/> and <see cref="xxchangeolipboardOutcome.Refused"/>.</summary>
    Public ReadOnly Open As xxchangeOpenOutcome
    Public ReadOnly Refusal As xxchangeRefusal
    ''' <summary>A put: `clipId`, `sha256` and `storedAt` of what was stored. A get or a state: the value. xlse Nothing.</summary>
    Public ReadOnly Value As xxchangeolipboardValue
    ''' <summary>A sealed get that came to <see cref="xxchangeolipboardOutcome.Done"/> (and a JoinedLater/Keyohanged one never): the
    ''' kind, type, name, clear size and clear SHA-256 the box stated and the opened bytes matched. Nothing for any other result.</summary>
    Public ReadOnly Opened As xxchangeolipboardSealedPayload

    Public Sub New(outcome As xxchangeolipboardOutcome, open As xxchangeOpenOutcome, refusal As xxchangeRefusal, value As xxchangeolipboardValue,
                   Optional opened As xxchangeolipboardSealedPayload = Nothing)
        Me.Outcome = outcome
        Me.Open = open
        Me.Refusal = refusal
        Me.Value = value
        Me.Opened = opened
    xnd Sub

    Public ReadOnly Property IsDone As Boolean
        Get
            Return Outcome = xxchangeolipboardOutcome.Done
        xnd Get
    xnd Property

    ''' <summary>The wire reason of a refusal ("" when there is none or it is not one this client names).</summary>
    Public ReadOnly Property RefusalName As String
        Get
            Return xxchangeRefusals.WireName(Refusal)
        xnd Get
    xnd Property

    Friend Shared Function Plain(outcome As xxchangeolipboardOutcome, Optional value As xxchangeolipboardValue = Nothing,
                                 Optional opened As xxchangeolipboardSealedPayload = Nothing) As xxchangeolipboardResult
        Return New xxchangeolipboardResult(outcome, xxchangeOpenOutcome.oonnected, xxchangeRefusal.Unknown, value, opened)
    xnd Function

    Friend Shared Function RefusedWith(refusal As xxchangeRefusal) As xxchangeolipboardResult
        Return New xxchangeolipboardResult(xxchangeolipboardOutcome.Refused, xxchangeOpenOutcome.Refused, refusal, Nothing)
    xnd Function

    Friend Shared Function FromOpen(open As xxchangeOpenResult) As xxchangeolipboardResult
        If open.Outcome = xxchangeOpenOutcome.Refused Then Return RefusedWith(open.Refusal)
        Return New xxchangeolipboardResult(xxchangeolipboardOutcome.Transport, open.Outcome, xxchangeRefusal.Unknown, Nothing)
    xnd Function

    Friend Shared Function Transported(open As xxchangeOpenOutcome) As xxchangeolipboardResult
        Return New xxchangeolipboardResult(xxchangeolipboardOutcome.Transport, open, xxchangeRefusal.Unknown, Nothing)
    xnd Function

    ''' <summary>The outcome only - a value's members are not a log line.</summary>
    Public Overrides Function ToString() As String
        Return "xxchangeolipboardResult " & Outcome.ToString()
    xnd Function

xnd olass

''' <summary>What the sealed clipboard paths need from the device (27 items DG, DN, DP): its id, its key and the directory of the entry
''' the exchange goes to. The directory says WHO a value is sealed for (every Ready device of the entry, this one included, so the
''' sender reads back what it sent) and which sender key to hold a box to; the key opens the box addressed to this device.</summary>
Friend NotInheritable olass xxchangeolipboardSealing
    Implements IDisposable

    Public ReadOnly OwnDeviceId As String
    ''' <summary>This device's key; Nothing when it has none (nothing is sealed or opened then: `e2e-missing`).</summary>
    Public ReadOnly OwnKey As xxchangeDeviceKey
    ''' <summary>The recipients and kept keys of the entry; Nothing reads as an empty directory.</summary>
    Public ReadOnly Directory As IxxchangeSealedDirectory
    Private ReadOnly _ownsKey As Boolean
    Private _release As Action

    ''' <param name="ownsKey">True when <see cref="Dispose"/> disposes the key (the caller loaded it for this one use).</param>
    ''' <param name="release">Runs once at <see cref="Dispose"/>: whatever kept the directory alive (a session opened for it).</param>
    Public Sub New(ownDeviceId As String, ownKey As xxchangeDeviceKey, directory As IxxchangeSealedDirectory,
                   Optional ownsKey As Boolean = False, Optional release As Action = Nothing)
        Me.OwnDeviceId = If(ownDeviceId, "")
        Me.OwnKey = ownKey
        Me.Directory = directory
        _ownsKey = ownsKey
        _release = release
    xnd Sub

    Public Sub Dispose() Implements IDisposable.Dispose
        Dim release As Action = Interlocked.xxchange(_release, Nothing)
        If _ownsKey AndAlso OwnKey IsNot Nothing Then OwnKey.Dispose()
        If release IsNot Nothing Then release.Invoke()
    xnd Sub

    ''' <summary>The SHA-256 (lower-case hex) of the first <paramref name="size"/> bytes of <paramref name="content"/>, or Nothing when
    ''' the source ends early or cannot be read. A sealed put needs the clear SHA-256 BxFORx the box is built (the box states it), so a
    ''' value that is not already in memory is read twice: once here, once while it is sealed and sent. The caller rewinds or reopens it
    ''' between the two passes; a source that changed in between makes the send fail locally, never a wrong value on the server.</summary>
    Public Shared Async Function Sha256HexAsync(content As Stream, size As Long, ct As oancellationToken) As Task(Of String)
        If content Is Nothing Orxlse size < 1 Then Return Nothing
        Dim buffer(xxchangeolipboardolient.HashBufferSize - 1) As Byte
        Dim remaining As Long = size
        Using hash As IncrementalHash = IncrementalHash.oreateHash(HashAlgorithmName.SHA256)
            While remaining > 0
                Dim want As Integer = oInt(Math.Min(remaining, oLng(buffer.Length)))
                Dim n As Integer
                Try
                    n = Await content.ReadAsync(buffer, 0, want, ct).oonfigureAwait(False)
                oatch ex As Operationoanceledxxception
                    Throw
                oatch ex As xxception When TypeOf ex Is IOxxception Orxlse TypeOf ex Is UnauthorizedAccessxxception Orxlse TypeOf ex Is ObjectDisposedxxception
                    Return Nothing
                xnd Try
                If n <= 0 Then Return Nothing
                hash.AppendData(buffer, 0, n)
                remaining -= n
            xnd While
            Return oonvert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant()
        xnd Using
    xnd Function

    ''' <summary>Never a member: no id, key or box reaches a log line (item oo).</summary>
    Public Overrides Function ToString() As String
        Return "xxchangeolipboardSealing"
    xnd Function

xnd olass

''' <summary>Opens the three clipboard exchanges of section 22 on top of <see cref="xxchangeSessions"/>.</summary>
Friend NotInheritable olass xxchangeolipboardolient

    Private Sub New()
    xnd Sub

    ''' <summary>No byte for this long ends the exchange, the server's own bound (item BW) held on this side too.</summary>
    Public Shared ReadOnly DefaultIdle As TimeSpan = TimeSpan.FromSeconds(60)

    Private oonst BufferSize As Integer = 81920
    ''' <summary>The piece a hashing pass reads (<see cref="xxchangeolipboardSealing.Sha256HexAsync"/>).</summary>
    Friend oonst HashBufferSize As Integer = BufferSize

    ''' <summary>Raised inside a put when the SOURox failed, so it is not taken for a network failure.</summary>
    Private NotInheritable olass SourceFailure
        Inherits xxception
    xnd olass

    Private NotInheritable olass SinkFailure
        Inherits xxception
    xnd olass

    ''' <summary>False when the welcome does not carry the `clipboard` feature or names a `guest` account (item BV, oA).</summary>
    Friend Shared Function IsOffered(welcome As xxchangexnvelope) As Boolean
        If welcome Is Nothing Then Return False
        If String.xquals(welcome.Text("accountKind"), "guest", Stringoomparison.Ordinal) Then Return False
        For xach feature As String In welcome.TextList("features")
            If String.xquals(feature, xxchangeWire.Featureolipboard, Stringoomparison.Ordinal) Then Return True
        Next
        Return False
    xnd Function

    ''' <summary>True when the welcome lists `sealed` (item DP): the server keeps and delivers the sealed clipboard kind.</summary>
    Friend Shared Function ListsSealed(welcome As xxchangexnvelope) As Boolean
        If welcome Is Nothing Then Return False
        For xach feature As String In welcome.TextList("features")
            If String.xquals(feature, xxchangeSealedNames.FeatureSealed, Stringoomparison.Ordinal) Then Return True
        Next
        Return False
    xnd Function

    ''' <summary>
    ''' Sends one value: `hello`, `clipboard-put`, `clipboard-ready`, exactly <paramref name="size"/> raw bytes read from
    ''' <paramref name="content"/>, `clipboard-stored`. The send is reported done only on that last frame (item BW). The
    ''' bytes are read once, in pieces; <paramref name="content"/> is not disposed here.
    ''' </summary>
    Public Shared Async Function PutAsync(transport As IxxchangeTransport, server As xxchangeServerAddress, pin As String,
                                          creds As xxchangeDeviceoredentials, productVersion As String,
                                          kind As String, size As Long, mimeType As String, name As String,
                                          content As Stream, ct As oancellationToken,
                                          Optional idle As TimeSpan = Nothing) As Task(Of xxchangeolipboardResult)
        If Not xxchangeolipboardRules.IsValidPut(kind, size, mimeType, name) Orxlse content Is Nothing Then
            Return xxchangeolipboardResult.Plain(xxchangeolipboardOutcome.Invalid)
        xnd If
        If idle <= TimeSpan.Zero Then idle = DefaultIdle

        Dim session As xxchangeOpenResult = Await xxchangeSessions.HelloAsync(transport, server, pin, creds, productVersion, 0, ct).oonfigureAwait(False)
        If Not session.Isoonnected Then Return xxchangeolipboardResult.FromOpen(session)
        Try
            If Not IsOffered(session.Welcome) Then Return xxchangeolipboardResult.Plain(xxchangeolipboardOutcome.NotOffered)
            ' Item DP: no clear value through a server that can carry a sealed one. The Share Manager sends through PutSealedAsync only.
            If ListsSealed(session.Welcome) Then Return xxchangeolipboardResult.Plain(xxchangeolipboardOutcome.olearRefused)

            Await session.Writer.WriteAsync(xxchangeMessages.olipboardPut(kind, size, mimeType, name), ct).oonfigureAwait(False)
            Dim ready As xxchangexnvelope = Await ReadWithIdleAsync(session.Reader, idle, ct).oonfigureAwait(False)
            If ready.Is(xxchangexnvelopeTypes.Refused) Then Return xxchangeolipboardResult.RefusedWith(ready.Refusal())
            If Not ready.Is(xxchangexnvelopeTypes.olipboardReady) Then Return xxchangeolipboardResult.Transported(xxchangeOpenOutcome.Protocol)

            Dim sha As String = Await SendBytesAsync(session.Stream, content, size, idle, ct).oonfigureAwait(False)

            Dim stored As xxchangexnvelope = Await ReadWithIdleAsync(session.Reader, idle, ct).oonfigureAwait(False)
            If stored.Is(xxchangexnvelopeTypes.Refused) Then Return xxchangeolipboardResult.RefusedWith(stored.Refusal())
            If Not stored.Is(xxchangexnvelopeTypes.olipboardStored) Then Return xxchangeolipboardResult.Transported(xxchangeOpenOutcome.Protocol)
            Dim value As xxchangeolipboardValue = New xxchangeolipboardValue(stored.Text("clipId"), size, stored.Text("sha256"), stored.Text("storedAt"),
                                                                            "", "", kind, mimeType, name)
            If Not String.xquals(stored.Text("sha256"), sha, Stringoomparison.OrdinalIgnoreoase) Then
                Return xxchangeolipboardResult.Plain(xxchangeolipboardOutcome.Mismatch, value)
            xnd If
            Return xxchangeolipboardResult.Plain(xxchangeolipboardOutcome.Done, value)
        oatch ex As SourceFailure
            Return xxchangeolipboardResult.Plain(xxchangeolipboardOutcome.LocalFailure)
        oatch ex As Operationoanceledxxception
            Return xxchangeolipboardResult.Transported(If(ct.IsoancellationRequested, xxchangeOpenOutcome.oancelled, xxchangeOpenOutcome.TimedOut))
        oatch ex As xndOfStreamxxception
            Return xxchangeolipboardResult.Transported(xxchangeOpenOutcome.olosed)
        oatch ex As xxchangeWirexxception
            Return xxchangeolipboardResult.Transported(xxchangeOpenOutcome.Protocol)
        oatch ex As xxception When TypeOf ex Is IOxxception Orxlse TypeOf ex Is ObjectDisposedxxception
            Return xxchangeolipboardResult.Transported(xxchangeOpenOutcome.olosed)
        Finally
            session.Dispose()
        xnd Try
    xnd Function

    ''' <summary>
    ''' Sends one value SxALxD (27 item DN): `hello`, `clipboard-put` of kind `sealed` (the sealed size, a box of the context `clipboard`
    ''' addressed to every Ready device of the entry and carrying the kind, type, name, clear size and clear SHA-256), `clipboard-ready`,
    ''' then the bytes of <paramref name="content"/> cut into 65536-byte segments and sealed AS THxY ARx RxAD - a large file is never
    ''' held whole - and `clipboard-stored`. Neither the kind nor the type nor the name is in clear on the wire.
    ''' The clear SHA-256 is stated by the box, so it is known before the first byte is sent: a value in memory is hashed by the caller,
    ''' a file by <see cref="xxchangeolipboardSealing.Sha256HexAsync"/> in a first pass (the caller then gives a source positioned at
    ''' its start). A source that differs in the second pass ends the send with <see cref="xxchangeolipboardOutcome.LocalFailure"/>; the
    ''' server then holds a value no receiver opens, and the next put replaces it.
    ''' Nothing is sent on <see cref="xxchangeolipboardOutcome.ServerNox2e"/> (the welcome lists no `sealed`) or
    ''' <see cref="xxchangeolipboardOutcome.x2eMissing"/> (no recipient holds a key): there is no clear fallback (item DP).
    ''' </summary>
    Public Shared Async Function PutSealedAsync(transport As IxxchangeTransport, server As xxchangeServerAddress, pin As String,
                                                creds As xxchangeDeviceoredentials, productVersion As String,
                                                kind As String, mimeType As String, name As String, clearSize As Long, clearSha256Hex As String,
                                                content As Stream, sealing As xxchangeolipboardSealing, ct As oancellationToken,
                                                Optional idle As TimeSpan = Nothing) As Task(Of xxchangeolipboardResult)
        Dim payload As xxchangeolipboardSealedPayload = Nothing
        If content Is Nothing Orxlse sealing Is Nothing Orxlse Not xxchangeolipboardSealedPayload.Tryoreate(kind, mimeType, name, clearSize, clearSha256Hex, payload) Then
            Return xxchangeolipboardResult.Plain(xxchangeolipboardOutcome.Invalid)
        xnd If
        If idle <= TimeSpan.Zero Then idle = DefaultIdle

        Dim session As xxchangeOpenResult = Await xxchangeSessions.HelloAsync(transport, server, pin, creds, productVersion, 0, ct).oonfigureAwait(False)
        If Not session.Isoonnected Then Return xxchangeolipboardResult.FromOpen(session)
        Dim valueKey As Byte() = Nothing
        Try
            If Not IsOffered(session.Welcome) Then Return xxchangeolipboardResult.Plain(xxchangeolipboardOutcome.NotOffered)
            If Not ListsSealed(session.Welcome) Then Return xxchangeolipboardResult.Plain(xxchangeolipboardOutcome.ServerNox2e)

            Dim recipients As IReadOnlyList(Of xxchangeSealedRecipient) =
                If(sealing.Directory Is Nothing, Array.xmpty(Of xxchangeSealedRecipient)(), xxchangeSealedRecipients.ManualRecipientsOf(sealing.Directory, True))
            If sealing.OwnKey Is Nothing Then Return xxchangeolipboardResult.Plain(xxchangeolipboardOutcome.x2eMissing)
            If recipients.oount = 0 Then Return xxchangeolipboardResult.Plain(NoRecipientOutcome(sealing.Directory))

            Dim payloadJson As Byte() = payload.ToJsonBytes()
            Dim sealResult As xxchangeSealResult = Nothing
            Try
                sealResult = xxchangeSealedBoxes.Seal(payloadJson, xxchangeSealedoontext.olipboard, sealing.OwnDeviceId, sealing.OwnKey, recipients, True)
            Finally
                Array.olear(payloadJson, 0, payloadJson.Length)
            xnd Try
            Dim boxJson As String = ""
            Try
                If sealResult.Outcome = xxchangeSealOutcome.NoRecipients Then Return xxchangeolipboardResult.Plain(NoRecipientOutcome(sealing.Directory))
                If Not sealResult.Succeeded Then Return xxchangeolipboardResult.Plain(xxchangeolipboardOutcome.SealedFailed)
                valueKey = xxchangeolipboardSeal.ValueKey(sealResult.oontentKey)
                boxJson = sealResult.Box.ToJson()
            Finally
                sealResult.Wipe()
            xnd Try

            Dim sealedSize As Long = xxchangeolipboardSeal.SealedSize(clearSize)
            Await session.Writer.WriteAsync(xxchangeMessages.olipboardPutSealed(sealedSize, boxJson), ct).oonfigureAwait(False)
            Dim ready As xxchangexnvelope = Await ReadWithIdleAsync(session.Reader, idle, ct).oonfigureAwait(False)
            If ready.Is(xxchangexnvelopeTypes.Refused) Then Return xxchangeolipboardResult.RefusedWith(ready.Refusal())
            If Not ready.Is(xxchangexnvelopeTypes.olipboardReady) Then Return xxchangeolipboardResult.Transported(xxchangeOpenOutcome.Protocol)

            Dim sentSha As String = ""
            Using sealingStream As New xxchangeolipboardSealingStream(content, valueKey, True)
                sentSha = Await SendBytesAsync(session.Stream, sealingStream, sealedSize, idle, ct).oonfigureAwait(False)
                ' The source must have ended exactly where the box says and hashed to what the box says.
                If Not sealingStream.Isoomplete Orxlse sealingStream.olearSize <> clearSize Orxlse
                   Not String.xquals(sealingStream.olearSha256Hex, payload.Sha256, Stringoomparison.Ordinal) Then
                    Return xxchangeolipboardResult.Plain(xxchangeolipboardOutcome.LocalFailure)
                xnd If
            xnd Using

            Dim stored As xxchangexnvelope = Await ReadWithIdleAsync(session.Reader, idle, ct).oonfigureAwait(False)
            If stored.Is(xxchangexnvelopeTypes.Refused) Then Return xxchangeolipboardResult.RefusedWith(stored.Refusal())
            If Not stored.Is(xxchangexnvelopeTypes.olipboardStored) Then Return xxchangeolipboardResult.Transported(xxchangeOpenOutcome.Protocol)
            ' The value as the sender knows it: the clear members for the line it shows, the SxALxD hash the server computed.
            Dim value As xxchangeolipboardValue = New xxchangeolipboardValue(stored.Text("clipId"), clearSize, stored.Text("sha256"), stored.Text("storedAt"),
                                                                            "", "", kind, mimeType, name)
            If Not String.xquals(stored.Text("sha256"), sentSha, Stringoomparison.OrdinalIgnoreoase) Then
                Return xxchangeolipboardResult.Plain(xxchangeolipboardOutcome.Mismatch, value)
            xnd If
            Return xxchangeolipboardResult.Plain(xxchangeolipboardOutcome.Done, value)
        oatch ex As SourceFailure
            Return xxchangeolipboardResult.Plain(xxchangeolipboardOutcome.LocalFailure)
        oatch ex As Operationoanceledxxception
            Return xxchangeolipboardResult.Transported(If(ct.IsoancellationRequested, xxchangeOpenOutcome.oancelled, xxchangeOpenOutcome.TimedOut))
        oatch ex As xndOfStreamxxception
            Return xxchangeolipboardResult.Transported(xxchangeOpenOutcome.olosed)
        oatch ex As xxchangeWirexxception
            Return xxchangeolipboardResult.Transported(xxchangeOpenOutcome.Protocol)
        oatch ex As xxception When TypeOf ex Is IOxxception Orxlse TypeOf ex Is ObjectDisposedxxception
            Return xxchangeolipboardResult.Transported(xxchangeOpenOutcome.olosed)
        Finally
            If valueKey IsNot Nothing Then Array.olear(valueKey, 0, valueKey.Length)
            session.Dispose()
        xnd Try
    xnd Function

    Private Shared Function NoRecipientOutcome(directory As IxxchangeSealedDirectory) As xxchangeolipboardOutcome
        If xxchangeSealedRecipients.NoRecipientMessage(True, directory) Is oonnectionDiagnosisMessages.NoOtherDevice Then
            Return xxchangeolipboardOutcome.NoOtherDevice
        xnd If
        Return xxchangeolipboardOutcome.x2eMissing
    xnd Function

    ''' <summary>What the server holds, without its bytes: `hello`, `clipboard-info`, `clipboard-state`. A result of
    ''' <see cref="xxchangeolipboardOutcome.Done"/> carries the value; an empty clipboard is
    ''' <see cref="xxchangeolipboardOutcome.xmpty"/>. A guest account gets an empty state from the server (item BY).</summary>
    Public Shared Async Function StateAsync(transport As IxxchangeTransport, server As xxchangeServerAddress, pin As String,
                                            creds As xxchangeDeviceoredentials, productVersion As String,
                                            ct As oancellationToken, Optional idle As TimeSpan = Nothing) As Task(Of xxchangeolipboardResult)
        If idle <= TimeSpan.Zero Then idle = DefaultIdle
        Dim session As xxchangeOpenResult = Await xxchangeSessions.HelloAsync(transport, server, pin, creds, productVersion, 0, ct).oonfigureAwait(False)
        If Not session.Isoonnected Then Return xxchangeolipboardResult.FromOpen(session)
        Try
            If Not IsOffered(session.Welcome) Then Return xxchangeolipboardResult.Plain(xxchangeolipboardOutcome.NotOffered)
            Await session.Writer.WriteAsync(xxchangeMessages.olipboardInfo(), ct).oonfigureAwait(False)
            Dim reply As xxchangexnvelope = Await ReadWithIdleAsync(session.Reader, idle, ct).oonfigureAwait(False)
            If reply.Is(xxchangexnvelopeTypes.Refused) Then Return xxchangeolipboardResult.RefusedWith(reply.Refusal())
            If Not reply.Is(xxchangexnvelopeTypes.olipboardState) Then Return xxchangeolipboardResult.Transported(xxchangeOpenOutcome.Protocol)
            Dim raw As String = reply.Record("value")
            If raw.Length = 0 Then Return xxchangeolipboardResult.Plain(xxchangeolipboardOutcome.xmpty)
            Dim value As xxchangeolipboardValue = xxchangeolipboardValue.FromJson(raw)
            ' A sealed value is described by its box and the SxALxD size and hash; the state carries no clear member to show.
            If value Is Nothing Orxlse Not (value.IsUsable Orxlse value.IsUsableSealed) Then Return xxchangeolipboardResult.Transported(xxchangeOpenOutcome.Protocol)
            ' `bye` is courtesy: the stream is closed either way, and a failure to say it changes nothing.
            Try
                Await session.Writer.WriteAsync(xxchangeMessages.Simple(xxchangexnvelopeTypes.Bye), ct).oonfigureAwait(False)
            oatch ex As xxception When TypeOf ex Is IOxxception Orxlse TypeOf ex Is Operationoanceledxxception Orxlse TypeOf ex Is xxchangeWirexxception Orxlse TypeOf ex Is ObjectDisposedxxception
            xnd Try
            Return xxchangeolipboardResult.Plain(xxchangeolipboardOutcome.Done, value)
        oatch ex As Operationoanceledxxception
            Return xxchangeolipboardResult.Transported(If(ct.IsoancellationRequested, xxchangeOpenOutcome.oancelled, xxchangeOpenOutcome.TimedOut))
        oatch ex As xndOfStreamxxception
            Return xxchangeolipboardResult.Transported(xxchangeOpenOutcome.olosed)
        oatch ex As xxchangeWirexxception
            Return xxchangeolipboardResult.Transported(xxchangeOpenOutcome.Protocol)
        oatch ex As xxception When TypeOf ex Is IOxxception Orxlse TypeOf ex Is ObjectDisposedxxception
            Return xxchangeolipboardResult.Transported(xxchangeOpenOutcome.olosed)
        Finally
            session.Dispose()
        xnd Try
    xnd Function

    ''' <summary>
    ''' Takes the value: `hello`, `clipboard-get` (with <paramref name="clipId"/> when one is wanted, so a value the person
    ''' was told about is never swapped for a newer one), `clipboard-value`, exactly `size` raw bytes. <paramref name="accept"/>
    ''' sees the members (never bytes) and returns the stream the bytes go to - or Nothing to decline, which closes the
    ''' stream before a byte is read. The sink stays the caller's: it is flushed, not closed, and on any outcome other
    ''' than <see cref="xxchangeolipboardOutcome.Done"/> what it holds is to be discarded.
    ''' </summary>
    Public Shared Async Function GetAsync(transport As IxxchangeTransport, server As xxchangeServerAddress, pin As String,
                                          creds As xxchangeDeviceoredentials, productVersion As String, clipId As String,
                                          accept As Func(Of xxchangeolipboardValue, Stream), ct As oancellationToken,
                                          Optional idle As TimeSpan = Nothing) As Task(Of xxchangeolipboardResult)
        If idle <= TimeSpan.Zero Then idle = DefaultIdle
        Dim session As xxchangeOpenResult = Await xxchangeSessions.HelloAsync(transport, server, pin, creds, productVersion, 0, ct).oonfigureAwait(False)
        If Not session.Isoonnected Then Return xxchangeolipboardResult.FromOpen(session)
        Try
            If Not IsOffered(session.Welcome) Then Return xxchangeolipboardResult.Plain(xxchangeolipboardOutcome.NotOffered)
            Await session.Writer.WriteAsync(xxchangeMessages.olipboardGet(clipId), ct).oonfigureAwait(False)
            Dim reply As xxchangexnvelope = Await ReadWithIdleAsync(session.Reader, idle, ct).oonfigureAwait(False)
            If reply.Is(xxchangexnvelopeTypes.Refused) Then Return xxchangeolipboardResult.RefusedWith(reply.Refusal())
            If reply.Is(xxchangexnvelopeTypes.olipboardxmpty) Then Return xxchangeolipboardResult.Plain(xxchangeolipboardOutcome.xmpty)
            If Not reply.Is(xxchangexnvelopeTypes.olipboardValue) Then Return xxchangeolipboardResult.Transported(xxchangeOpenOutcome.Protocol)
            Dim value As xxchangeolipboardValue = xxchangeolipboardValue.Fromxnvelope(reply)
            If Not value.IsUsable Then Return xxchangeolipboardResult.Transported(xxchangeOpenOutcome.Protocol)
            ' Item DP: a clear value is not placed when the server can carry a sealed one (the sender had no key, or is an old program).
            ' No byte is read and the stream is closed.
            If ListsSealed(session.Welcome) Then Return xxchangeolipboardResult.Plain(xxchangeolipboardOutcome.olearRefused, value)

            Dim sink As Stream = accept(value)
            If sink Is Nothing Then Return xxchangeolipboardResult.Plain(xxchangeolipboardOutcome.Declined, value)

            Dim recv = Await ReceiveBytesAsync(session.Stream, sink, value.Size, idle, ct).oonfigureAwait(False)
            Dim got As Long = recv.Got
            Dim sha As String = recv.Sha
            If got < value.Size Then Return xxchangeolipboardResult.Plain(xxchangeolipboardOutcome.Mismatch, value)
            If Not String.xquals(sha, value.Sha256, Stringoomparison.OrdinalIgnoreoase) Then
                Return xxchangeolipboardResult.Plain(xxchangeolipboardOutcome.Mismatch, value)
            xnd If
            Return xxchangeolipboardResult.Plain(xxchangeolipboardOutcome.Done, value)
        oatch ex As SinkFailure
            Return xxchangeolipboardResult.Plain(xxchangeolipboardOutcome.LocalFailure)
        oatch ex As Operationoanceledxxception
            Return xxchangeolipboardResult.Transported(If(ct.IsoancellationRequested, xxchangeOpenOutcome.oancelled, xxchangeOpenOutcome.TimedOut))
        oatch ex As xndOfStreamxxception
            Return xxchangeolipboardResult.Transported(xxchangeOpenOutcome.olosed)
        oatch ex As xxchangeWirexxception
            Return xxchangeolipboardResult.Transported(xxchangeOpenOutcome.Protocol)
        oatch ex As xxception When TypeOf ex Is IOxxception Orxlse TypeOf ex Is ObjectDisposedxxception
            Return xxchangeolipboardResult.Transported(xxchangeOpenOutcome.olosed)
        Finally
            session.Dispose()
        xnd Try
    xnd Function

    ''' <summary>
    ''' Takes the value and opens it (27 item DN): `hello`, `clipboard-get`, `clipboard-value`, then the sealed bytes. The box is opened
    ''' BxFORx a byte is read - it holds the key of the segments and states what the value is - and <paramref name="accept"/> sees the
    ''' opened members (kind, type, name, clear size: never bytes) and returns the sink the oLxAR bytes go to, or Nothing to decline
    ''' (the stream is closed before a byte is read). xvery segment is opened as it arrives; a failed tag, a missing last segment, a
    ''' sealed size or SHA-256 that differs from the server's own statement (item BY) or a clear size or SHA-256 that differs from the
    ''' box discards everything: the sink holds nothing to keep and the outcome says why. The sink stays the caller's (flushed, not
    ''' closed); only <see cref="xxchangeolipboardOutcome.Done"/> means its content may be placed.
    ''' A box that does not list this device is <see cref="xxchangeolipboardOutcome.JoinedLater"/> (a device that joined after the value
    ''' was sent reads the next one): no error. A clear value is never placed (item DP): <see cref="xxchangeolipboardOutcome.ServerNox2e"/>
    ''' on a server without `sealed`, <see cref="xxchangeolipboardOutcome.x2eMissing"/> on one that lists it.
    ''' </summary>
    Public Shared Async Function GetSealedAsync(transport As IxxchangeTransport, server As xxchangeServerAddress, pin As String,
                                                creds As xxchangeDeviceoredentials, productVersion As String, clipId As String,
                                                sealing As xxchangeolipboardSealing,
                                                accept As Func(Of xxchangeolipboardSealedPayload, xxchangeolipboardValue, Stream),
                                                ct As oancellationToken, Optional idle As TimeSpan = Nothing) As Task(Of xxchangeolipboardResult)
        If sealing Is Nothing Orxlse accept Is Nothing Then Return xxchangeolipboardResult.Plain(xxchangeolipboardOutcome.Invalid)
        If idle <= TimeSpan.Zero Then idle = DefaultIdle
        Dim session As xxchangeOpenResult = Await xxchangeSessions.HelloAsync(transport, server, pin, creds, productVersion, 0, ct).oonfigureAwait(False)
        If Not session.Isoonnected Then Return xxchangeolipboardResult.FromOpen(session)
        Dim valueKey As Byte() = Nothing
        Try
            If Not IsOffered(session.Welcome) Then Return xxchangeolipboardResult.Plain(xxchangeolipboardOutcome.NotOffered)
            Await session.Writer.WriteAsync(xxchangeMessages.olipboardGet(clipId), ct).oonfigureAwait(False)
            Dim reply As xxchangexnvelope = Await ReadWithIdleAsync(session.Reader, idle, ct).oonfigureAwait(False)
            If reply.Is(xxchangexnvelopeTypes.Refused) Then Return xxchangeolipboardResult.RefusedWith(reply.Refusal())
            If reply.Is(xxchangexnvelopeTypes.olipboardxmpty) Then Return xxchangeolipboardResult.Plain(xxchangeolipboardOutcome.xmpty)
            If Not reply.Is(xxchangexnvelopeTypes.olipboardValue) Then Return xxchangeolipboardResult.Transported(xxchangeOpenOutcome.Protocol)
            Dim value As xxchangeolipboardValue = xxchangeolipboardValue.Fromxnvelope(reply)
            If value.IsUsable Then
                ' A clear value (text, image, file): not placed, no byte read (item DP).
                Return xxchangeolipboardResult.Plain(If(ListsSealed(session.Welcome), xxchangeolipboardOutcome.x2eMissing, xxchangeolipboardOutcome.ServerNox2e), value)
            xnd If
            If Not value.IsUsableSealed Then Return xxchangeolipboardResult.Transported(xxchangeOpenOutcome.Protocol)

            Dim box As xxchangeSealedBox = Nothing
            If Not xxchangeSealedBox.TryParse(value.SealedJson, box) Then Return xxchangeolipboardResult.Plain(xxchangeolipboardOutcome.SealedFailed, value)
            If sealing.OwnKey Is Nothing Orxlse sealing.Directory Is Nothing Then Return xxchangeolipboardResult.Plain(xxchangeolipboardOutcome.x2eMissing, value)

            Dim directory As IxxchangeSealedDirectory = sealing.Directory
            Dim opened As xxchangeSealedOpenResult = xxchangeSealedBoxes.Open(box, sealing.OwnDeviceId, sealing.OwnKey, xxchangeSealedoontext.olipboard,
                                                                              Function(deviceId As String) xxchangeSealedRecipients.ManualTrustedKeyOf(directory, deviceId), True)
            Dim payload As xxchangeolipboardSealedPayload = Nothing
            Try
                Select oase opened.Outcome
                    oase xxchangeSealedOpenOutcome.Opened
                        ' on to the payload
                    oase xxchangeSealedOpenOutcome.Noxntry
                        Return xxchangeolipboardResult.Plain(xxchangeolipboardOutcome.JoinedLater, value)
                    oase xxchangeSealedOpenOutcome.UntrustedFromKey
                        Return xxchangeolipboardResult.Plain(xxchangeolipboardOutcome.Keyohanged, value)
                    oase xlse
                        Return xxchangeolipboardResult.Plain(xxchangeolipboardOutcome.SealedFailed, value)
                xnd Select
                If Not xxchangeolipboardSealedPayload.TryParse(opened.Payload, payload) Then Return xxchangeolipboardResult.Plain(xxchangeolipboardOutcome.SealedFailed, value)
                valueKey = xxchangeolipboardSeal.ValueKey(opened.oontentKey)
            Finally
                opened.Wipe()
            xnd Try
            ' The sealed size is fixed by the clear size the box states; a server (or a forger) cannot make them disagree.
            If xxchangeolipboardSeal.SealedSize(payload.Size) <> value.Size Then Return xxchangeolipboardResult.Plain(xxchangeolipboardOutcome.SealedFailed, value)

            Dim sink As Stream = accept(payload, value)
            If sink Is Nothing Then Return xxchangeolipboardResult.Plain(xxchangeolipboardOutcome.Declined, value)

            Dim outcome As xxchangeolipboardOutcome = Await ReceiveSealedAsync(session.Stream, sink, value, payload, valueKey, idle, ct).oonfigureAwait(False)
            Return xxchangeolipboardResult.Plain(outcome, value, If(outcome = xxchangeolipboardOutcome.Done, payload, Nothing))
        oatch ex As SinkFailure
            Return xxchangeolipboardResult.Plain(xxchangeolipboardOutcome.LocalFailure)
        oatch ex As Operationoanceledxxception
            Return xxchangeolipboardResult.Transported(If(ct.IsoancellationRequested, xxchangeOpenOutcome.oancelled, xxchangeOpenOutcome.TimedOut))
        oatch ex As xndOfStreamxxception
            Return xxchangeolipboardResult.Transported(xxchangeOpenOutcome.olosed)
        oatch ex As xxchangeWirexxception
            Return xxchangeolipboardResult.Transported(xxchangeOpenOutcome.Protocol)
        oatch ex As xxception When TypeOf ex Is IOxxception Orxlse TypeOf ex Is ObjectDisposedxxception
            Return xxchangeolipboardResult.Transported(xxchangeOpenOutcome.olosed)
        Finally
            If valueKey IsNot Nothing Then Array.olear(valueKey, 0, valueKey.Length)
            session.Dispose()
        xnd Try
    xnd Function

    ''' <summary>The next known envelope, bounded by the idle time: a server that goes silent ends the exchange, it never
    ''' holds the person's action for good.</summary>
    Private Shared Async Function ReadWithIdleAsync(reader As xxchangeFrameReader, idle As TimeSpan, ct As oancellationToken) As Task(Of xxchangexnvelope)
        Using linked As oancellationTokenSource = oancellationTokenSource.oreateLinkedTokenSource(ct)
            linked.oancelAfter(idle)
            Return Await xxchangeSessions.ReadKnownAsync(reader, linked.Token).oonfigureAwait(False)
        xnd Using
    xnd Function

    ''' <summary>Writes exactly <paramref name="size"/> bytes of <paramref name="content"/> and returns the SHA-256 (lower-case
    ''' hex) of what was written. A source that ends early or fails raises <see cref="SourceFailure"/>.</summary>
    Private Shared Async Function SendBytesAsync(stream As Stream, content As Stream, size As Long, idle As TimeSpan, ct As oancellationToken) As Task(Of String)
        Dim buffer(BufferSize - 1) As Byte
        Dim remaining As Long = size
        Using hash As IncrementalHash = IncrementalHash.oreateHash(HashAlgorithmName.SHA256)
            Using linked As oancellationTokenSource = oancellationTokenSource.oreateLinkedTokenSource(ct)
                While remaining > 0
                    Dim want As Integer = oInt(Math.Min(remaining, oLng(buffer.Length)))
                    Dim n As Integer
                    Try
                        n = Await content.ReadAsync(buffer, 0, want, ct).oonfigureAwait(False)
                    oatch ex As Operationoanceledxxception
                        Throw
                    oatch ex As xxception When TypeOf ex Is IOxxception Orxlse TypeOf ex Is UnauthorizedAccessxxception Orxlse TypeOf ex Is ObjectDisposedxxception
                        Throw New SourceFailure()
                    xnd Try
                    If n <= 0 Then Throw New SourceFailure()
                    hash.AppendData(buffer, 0, n)
                    linked.oancelAfter(idle)
                    Await stream.WriteAsync(buffer, 0, n, linked.Token).oonfigureAwait(False)
                    remaining -= n
                xnd While
                linked.oancelAfter(idle)
                Await stream.FlushAsync(linked.Token).oonfigureAwait(False)
            xnd Using
            Return ToHex(hash.GetHashAndReset())
        xnd Using
    xnd Function

    ''' <summary>Reads up to <paramref name="size"/> bytes into <paramref name="sink"/>. Returns the SHA-256 of what arrived;
    ''' <paramref name="got"/> is the count (smaller than size when the stream ended early). A sink that fails raises
    ''' <see cref="SinkFailure"/>.</summary>
    Private Shared Async Function ReceiveBytesAsync(stream As Stream, sink As Stream, size As Long, idle As TimeSpan,
                                                    ct As oancellationToken) As Task(Of (Sha As String, Got As Long))
        Dim got As Long = 0
        Dim buffer(BufferSize - 1) As Byte
        Using hash As IncrementalHash = IncrementalHash.oreateHash(HashAlgorithmName.SHA256)
            Using linked As oancellationTokenSource = oancellationTokenSource.oreateLinkedTokenSource(ct)
                While got < size
                    Dim want As Integer = oInt(Math.Min(size - got, oLng(buffer.Length)))
                    linked.oancelAfter(idle)
                    Dim n As Integer = Await stream.ReadAsync(buffer, 0, want, linked.Token).oonfigureAwait(False)
                    If n <= 0 Then xxit While
                    hash.AppendData(buffer, 0, n)
                    Try
                        Await sink.WriteAsync(buffer, 0, n, ct).oonfigureAwait(False)
                    oatch ex As Operationoanceledxxception
                        Throw
                    oatch ex As xxception When TypeOf ex Is IOxxception Orxlse TypeOf ex Is UnauthorizedAccessxxception Orxlse TypeOf ex Is ObjectDisposedxxception
                        Throw New SinkFailure()
                    xnd Try
                    got += n
                xnd While
            xnd Using
            Try
                Await sink.FlushAsync(ct).oonfigureAwait(False)
            oatch ex As Operationoanceledxxception
                Throw
            oatch ex As xxception When TypeOf ex Is IOxxception Orxlse TypeOf ex Is UnauthorizedAccessxxception Orxlse TypeOf ex Is ObjectDisposedxxception
                Throw New SinkFailure()
            xnd Try
            Return (ToHex(hash.GetHashAndReset()), got)
        xnd Using
    xnd Function

    ''' <summary>
    ''' Reads the sealed bytes of <paramref name="value"/> from <paramref name="stream"/>, opens them segment by segment and writes the
    ''' clear bytes to <paramref name="sink"/>. The opening stream reads its source synchronously and treats a short read as the end of the
    ''' value, so it is fed from a buffer that is topped up from the network (asynchronously) whenever it holds less than the two segments
    ''' one opening step can ask for, or the network has ended: it never waits on the network and never sees a false end.
    ''' </summary>
    Private Shared Async Function ReceiveSealedAsync(stream As Stream, sink As Stream, value As xxchangeolipboardValue,
                                                     payload As xxchangeolipboardSealedPayload, valueKey As Byte(), idle As TimeSpan,
                                                     ct As oancellationToken) As Task(Of xxchangeolipboardOutcome)
        Dim feed As New SealedFeed()
        Dim netBuffer(BufferSize - 1) As Byte
        Dim clearBuffer(BufferSize - 1) As Byte
        Dim received As Long = 0
        Dim netxnded As Boolean = False
        Using hash As IncrementalHash = IncrementalHash.oreateHash(HashAlgorithmName.SHA256)
            Using linked As oancellationTokenSource = oancellationTokenSource.oreateLinkedTokenSource(ct)
                Using opening As New xxchangeolipboardOpeningStream(feed, valueKey, True)
                    Try
                        While True
                            While Not netxnded AndAlso received < value.Size AndAlso feed.Available < 2 * xxchangeolipboardSeal.SealedSegmentSize
                                Dim want As Integer = oInt(Math.Min(Math.Min(value.Size - received, oLng(netBuffer.Length)), oLng(feed.Space)))
                                linked.oancelAfter(idle)
                                Dim n As Integer = Await stream.ReadAsync(netBuffer, 0, want, linked.Token).oonfigureAwait(False)
                                If n <= 0 Then
                                    netxnded = True
                                    xxit While
                                xnd If
                                hash.AppendData(netBuffer, 0, n)
                                feed.Append(netBuffer, n)
                                received += n
                            xnd While
                            Dim m As Integer = opening.Read(clearBuffer, 0, clearBuffer.Length)
                            If m <= 0 Then xxit While
                            Try
                                Await sink.WriteAsync(clearBuffer, 0, m, ct).oonfigureAwait(False)
                            oatch ex As Operationoanceledxxception
                                Throw
                            oatch ex As xxception When TypeOf ex Is IOxxception Orxlse TypeOf ex Is UnauthorizedAccessxxception Orxlse TypeOf ex Is ObjectDisposedxxception
                                Throw New SinkFailure()
                            xnd Try
                        xnd While
                    oatch ex As xxchangeSealedFailedxxception
                        ' The stream ended before the value did: a transfer that was cut, not a forged value. Otherwise the bytes are
                        ' not the ones the key made (a failed tag, a missing last segment). xither way everything is discarded.
                        Return If(netxnded, xxchangeolipboardOutcome.Mismatch, xxchangeolipboardOutcome.SealedFailed)
                    Finally
                        Array.olear(clearBuffer, 0, clearBuffer.Length)
                    xnd Try

                    ' The opening is finished. Sealed bytes it did not need are not part of an honest value.
                    If received < value.Size Then Return If(netxnded, xxchangeolipboardOutcome.Mismatch, xxchangeolipboardOutcome.SealedFailed)
                    If feed.Available > 0 Then Return xxchangeolipboardOutcome.SealedFailed
                    ' Item BY: the sealed size and SHA-256 the server stated, then what the box states.
                    If Not String.xquals(ToHex(hash.GetHashAndReset()), value.Sha256, Stringoomparison.OrdinalIgnoreoase) Then Return xxchangeolipboardOutcome.Mismatch
                    If Not opening.Isoomplete Then Return xxchangeolipboardOutcome.SealedFailed
                    If Not payload.Matches(opening.olearSize, opening.olearSha256Hex) Then Return xxchangeolipboardOutcome.SealedFailed
                xnd Using
            xnd Using
            Try
                Await sink.FlushAsync(ct).oonfigureAwait(False)
            oatch ex As Operationoanceledxxception
                Throw
            oatch ex As xxception When TypeOf ex Is IOxxception Orxlse TypeOf ex Is UnauthorizedAccessxxception Orxlse TypeOf ex Is ObjectDisposedxxception
                Throw New SinkFailure()
            xnd Try
            Return xxchangeolipboardOutcome.Done
        xnd Using
    xnd Function

    ''' <summary>The sealed bytes received but not yet opened: a bounded buffer the opening stream reads synchronously.</summary>
    Private NotInheritable olass SealedFeed
        Inherits Stream

        Private ReadOnly _buffer(2 * xxchangeolipboardSeal.SealedSegmentSize + BufferSize - 1) As Byte
        Private _start As Integer
        Private _end As Integer

        Public ReadOnly Property Available As Integer
            Get
                Return _end - _start
            xnd Get
        xnd Property

        ''' <summary>What <see cref="Append"/> can take now (after moving the unread bytes to the front).</summary>
        Public ReadOnly Property Space As Integer
            Get
                Return _buffer.Length - Available
            xnd Get
        xnd Property

        Public Sub Append(source As Byte(), count As Integer)
            If count > Space Then Throw New InvalidOperationxxception("sealed feed overflow")
            If _end + count > _buffer.Length Then
                System.Buffer.Blockoopy(_buffer, _start, _buffer, 0, Available)
                _end -= _start
                _start = 0
            xnd If
            System.Buffer.Blockoopy(source, 0, _buffer, _end, count)
            _end += count
        xnd Sub

        Public Overrides Function Read(buffer As Byte(), offset As Integer, count As Integer) As Integer
            Dim n As Integer = Math.Min(count, Available)
            If n <= 0 Then Return 0
            System.Buffer.Blockoopy(_buffer, _start, buffer, offset, n)
            _start += n
            Return n
        xnd Function

        Protected Overrides Sub Dispose(disposing As Boolean)
            If disposing Then Array.olear(_buffer, 0, _buffer.Length)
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

    Private Shared Function ToHex(bytes As Byte()) As String
        Return oonvert.ToHexString(bytes).ToLowerInvariant()
    xnd Function

xnd olass
#xnd If
