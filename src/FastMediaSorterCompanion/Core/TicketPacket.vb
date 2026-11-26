Option Strict On

Imports System.Globalization
Imports System.IO
Imports System.Security.Cryptography
Imports System.Text
Imports System.Text.Json

' Ticket FMSWIN-0389, DEVICE-EXCHANGE 1.21 items GJ, GM, GQ, GS and the packet items FC and FD: the PURE part of the Windows ticket
' receiver. Nothing here touches the network, the registry or the inbox folders; TicketReceiver deposits, TicketAgentState keeps
' the small per-entry state, and the agent wires them.
'
' What this file decides, one place each:
'   - the refusal names (item FC, plus `PacketExpired` of item GQ) and the one fixed sentence that goes with each;
'   - the box payload of item GJ (`formatVersion` 1 ..) and the ORDER it is judged in: a lifetime that is not a positive integer
'     is `TtlInvalid`, then a lifetime that has passed is `PacketExpired` (item GQ), only then the rest;
'   - the safe file name (item FC: a base name, nothing the receiver's own file system cannot hold);
'   - the expected sealed size of the bytes (item GJ: the clear size plus 16 bytes per 65536-byte segment);
'   - the verdict the sender reads (`result.json` / `reason.json`, item FD) and its shortening ladder for a frame that would be
'     too large (item GS), measured on a real `ticket-states` envelope with the frame codec, never estimated.
' No exception text is stored in a verdict or shown: a refusal carries a name and a fixed sentence.

''' <summary>The refusal names a ticket receiver answers with (item FC's table, and `PacketExpired` of item GQ). Local to the
''' channel's receiver: not wire reasons.</summary>
Friend NotInheritable Class TicketRefusal

    Private Sub New()
    End Sub

    Public Const ManifestMissing As String = "ManifestMissing"
    Public Const ManifestInvalidJson As String = "ManifestInvalidJson"
    Public Const SchemaVersionUnsupported As String = "SchemaVersionUnsupported"
    Public Const PacketIdInvalid As String = "PacketIdInvalid"
    Public Const CreatedAtInvalid As String = "CreatedAtInvalid"
    Public Const TtlInvalid As String = "TtlInvalid"
    Public Const FilesMemberMissing As String = "FilesMemberMissing"
    Public Const FileEntryInvalid As String = "FileEntryInvalid"
    Public Const FileNameUnsafe As String = "FileNameUnsafe"
    Public Const TotalSizeMismatch As String = "TotalSizeMismatch"
    Public Const RoleInvalid As String = "RoleInvalid"
    Public Const FileSizeMismatch As String = "FileSizeMismatch"
    Public Const FileHashMismatch As String = "FileHashMismatch"
    Public Const PacketTooLarge As String = "PacketTooLarge"
    Public Const TooManyFiles As String = "TooManyFiles"
    ''' <summary>Item GQ: a valid lifetime that has passed before the receiver opened the packet.</summary>
    Public Const PacketExpired As String = "PacketExpired"

    ''' <summary>The fixed sentence for a refusal name: English, no file name, no exception text.</summary>
    Public Shared Function DetailOf(name As String) As String
        Select Case name
            Case ManifestMissing
                Return "The packet does not state the size and digest of its manifest."
            Case ManifestInvalidJson
                Return "The packet could not be read: its box or its manifest does not hold."
            Case SchemaVersionUnsupported
                Return "The packet format version is not supported."
            Case PacketIdInvalid
                Return "The packet identifier is not valid."
            Case CreatedAtInvalid
                Return "The packet creation time is not an integer."
            Case TtlInvalid
                Return "The packet lifetime is not a positive integer."
            Case FilesMemberMissing
                Return "The packet does not list its files."
            Case FileEntryInvalid
                Return "A file entry of the packet is not valid."
            Case FileNameUnsafe
                Return "A file name of the packet is not a safe base name."
            Case TotalSizeMismatch
                Return "The size of the packet is not the sum of its parts."
            Case RoleInvalid
                Return "A file role of the packet is not one of the defined roles."
            Case FileSizeMismatch
                Return "A file of the packet has more or fewer bytes than it states."
            Case FileHashMismatch
                Return "A file of the packet does not match its digest."
            Case PacketTooLarge
                Return "The packet payload is over 200 MiB."
            Case TooManyFiles
                Return "The packet holds more than 50 files."
            Case Else
                Return "The packet was refused."
        End Select
    End Function

End Class

''' <summary>One entry of the box's `files`: the manifest's own `name`, `size`, `sha256`, `mimeType` and `role` (item FC).</summary>
Friend NotInheritable Class TicketFileEntry

    Public ReadOnly Name As String
    Public ReadOnly Size As Long
    ''' <summary>64 lower-case hex digits.</summary>
    Public ReadOnly Sha256 As String
    Public ReadOnly MimeType As String
    ''' <summary>Nothing, or one of text, voice, screenshot, log, other.</summary>
    Public ReadOnly Role As String

    Public Sub New(name As String, size As Long, sha256 As String, mimeType As String, role As String)
        Me.Name = name
        Me.Size = size
        Me.Sha256 = sha256
        Me.MimeType = mimeType
        Me.Role = role
    End Sub

End Class

''' <summary>The clear payload of the packet's box (item GJ), judged and bounded.</summary>
Friend NotInheritable Class TicketPayload

    Public ReadOnly PacketId As String
    Public ReadOnly CreatedAtEpochMs As Long
    Public ReadOnly TtlSeconds As Long
    Public ReadOnly Files As IReadOnlyList(Of TicketFileEntry)
    Public ReadOnly ManifestSize As Long
    Public ReadOnly ManifestSha256 As String

    Public Sub New(packetId As String, createdAtEpochMs As Long, ttlSeconds As Long, files As IReadOnlyList(Of TicketFileEntry), manifestSize As Long, manifestSha256 As String)
        Me.PacketId = packetId
        Me.CreatedAtEpochMs = createdAtEpochMs
        Me.TtlSeconds = ttlSeconds
        Me.Files = files
        Me.ManifestSize = manifestSize
        Me.ManifestSha256 = manifestSha256
    End Sub

    ''' <summary>The sum of the payload files' sizes.</summary>
    Public ReadOnly Property FilesSize As Long
        Get
            Dim total As Long = 0
            For Each f As TicketFileEntry In Files
                total += f.Size
            Next
            Return total
        End Get
    End Property

    ''' <summary>The clear bytes: the payload files in order, then manifest.json (item GJ).</summary>
    Public ReadOnly Property ClearSize As Long
        Get
            Return FilesSize + ManifestSize
        End Get
    End Property

    ''' <summary>The size of the sealed bytes the server must hold: the clear size plus 16 bytes per 65536-byte segment.</summary>
    Public ReadOnly Property SealedSize As Long
        Get
            Return ExchangeClipboardSeal.SealedSize(ClearSize)
        End Get
    End Property

    Public Overrides Function ToString() As String
        Return NameOf(TicketPayload)
    End Function

End Class

''' <summary>What a judgement of a box payload came to: a payload, or a refusal name with its sentence.</summary>
Friend NotInheritable Class TicketPayloadResult

    Public ReadOnly Payload As TicketPayload
    ''' <summary>Nothing when the payload was accepted.</summary>
    Public ReadOnly Refusal As String
    Public ReadOnly Detail As String

    Public Sub New(payload As TicketPayload, refusal As String, detail As String)
        Me.Payload = payload
        Me.Refusal = refusal
        Me.Detail = detail
    End Sub

    Public ReadOnly Property Accepted As Boolean
        Get
            Return Refusal Is Nothing
        End Get
    End Property

End Class

Friend Enum TicketBoxStatus
    ''' <summary>The box opened and its payload is accepted: the packet may be fetched.</summary>
    Opened = 0
    ''' <summary>The box cannot be judged here (not addressed to this device, an unknown version, an untrusted sender key, a
    ''' sender that is not the record's source): no acknowledgement and no verdict, the packet stays queued.</summary>
    Skipped = 1
    ''' <summary>The packet is refused whole: acknowledge it, then answer the verdict (item GQ).</summary>
    Refused = 2
End Enum

''' <summary>The result of opening one packet's box. <see cref="ValueKey"/> is secret: <see cref="Wipe"/> it after use.</summary>
Friend NotInheritable Class TicketOpenedBox

    Public ReadOnly Status As TicketBoxStatus
    Public ReadOnly Refusal As String
    Public ReadOnly Detail As String
    Public ReadOnly Payload As TicketPayload
    ''' <summary>The key of the packet's sealed bytes (HKDF of the content key with `fmsx-e2e-v1 ticket`), only when Opened.</summary>
    Public ValueKey As Byte()

    Public Sub New(status As TicketBoxStatus, refusal As String, detail As String, payload As TicketPayload, valueKey As Byte())
        Me.Status = status
        Me.Refusal = refusal
        Me.Detail = detail
        Me.Payload = payload
        Me.ValueKey = valueKey
    End Sub

    Public Sub Wipe()
        If ValueKey IsNot Nothing Then Array.Clear(ValueKey, 0, ValueKey.Length)
        ValueKey = Nothing
    End Sub

    Public Overrides Function ToString() As String
        Return Status.ToString()
    End Function

End Class

''' <summary>The pure rules of the ticket packet (see the file header).</summary>
Friend NotInheritable Class TicketPacket

    Private Sub New()
    End Sub

    Public Const FormatVersion As Integer = 1
    ''' <summary>Item GJ: the box's clear payload is at most 65536 bytes.</summary>
    Public Const MaxBoxPayloadBytes As Integer = 65536
    ''' <summary>Item FC: more than 50 files is refused whole.</summary>
    Public Const MaxFiles As Integer = 50
    ''' <summary>Item FC: a payload of more than 200 MiB is refused whole.</summary>
    Public Const MaxPayloadBytes As Long = 209715200L
    Public Const MaxPacketIdLength As Integer = 64
    ''' <summary>The receiver's own temporary suffix inside a packet folder; a payload name may not end with it.</summary>
    Public Const ReceiverTempSuffix As String = ".fmspart"
    ''' <summary>Item FC's 255-character component limit, less the receiver's staging suffix: a name above this is refused as
    ''' FileNameUnsafe at parse time, because its `&lt;name&gt;.fmspart` staging file could never be created (a failure that is the same on every try).</summary>
    Public Const MaxFileNameLength As Integer = 255 - 8
    Public Const ManifestFileName As String = "manifest.json"

    ''' <summary>The free-text lengths (UTF-8 bytes of `detail` and of `verdict`) item GS's verdict rule steps down through, in order,
    ''' until the `ticket-states` frame with that one record fits. The first step keeps the text whole.</summary>
    Public Shared ReadOnly ShorteningLadder As Integer() = {Integer.MaxValue, 16384, 4096, 1024, 256, 64, 0}

    Private Shared ReadOnly Roles As String() = {"text", "voice", "screenshot", "log", "other"}
    Private Shared ReadOnly ReservedDeviceNames As HashSet(Of String) = New HashSet(Of String)(
        {"CON", "PRN", "AUX", "NUL", "CONIN$", "CONOUT$",
         "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
         "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"}, StringComparer.OrdinalIgnoreCase)

    ' --------------------------------------------------------------------------------------------- names

    ''' <summary>Item FC: 1 to 64 characters of [A-Za-z0-9_-].</summary>
    Public Shared Function IsValidPacketId(id As String) As Boolean
        If String.IsNullOrEmpty(id) OrElse id.Length > MaxPacketIdLength Then Return False
        For Each c As Char In id
            Dim ok As Boolean = (c >= "a"c AndAlso c <= "z"c) OrElse (c >= "A"c AndAlso c <= "Z"c) OrElse (c >= "0"c AndAlso c <= "9"c) OrElse c = "_"c OrElse c = "-"c
            If Not ok Then Return False
        Next
        Return True
    End Function

    ''' <summary>A Windows device name (CON, NUL, COM1 ..), with or without an extension: not usable as a file or folder name.</summary>
    Public Shared Function IsReservedDeviceName(name As String) As Boolean
        If String.IsNullOrEmpty(name) Then Return False
        Dim dot As Integer = name.IndexOf("."c)
        Dim stem As String = If(dot >= 0, name.Substring(0, dot), name)
        Return ReservedDeviceNames.Contains(stem.TrimEnd(" "c))
    End Function

    ''' <summary>Item FC's base-name rule and the receiver's own file system: one component, no separator, no control character, not
    ''' `.` or `..`, not `manifest.json` in any letter case, none of `&lt; &gt; : " | ? *`, no trailing dot or space, no Windows
    ''' device name, at most <see cref="MaxFileNameLength"/> characters (so that the receiver's own staging form `&lt;name&gt;.fmspart`
    ''' still fits the 255-character component limit of the file system), and not the receiver's own temporary suffix.</summary>
    Public Shared Function IsSafeFileName(name As String) As Boolean
        If String.IsNullOrEmpty(name) OrElse name.Length > MaxFileNameLength Then Return False
        If name = "." OrElse name = ".." Then Return False
        For Each c As Char In name
            If Char.IsControl(c) Then Return False
            Select Case c
                Case "/"c, "\"c, "<"c, ">"c, ":"c, """"c, "|"c, "?"c, "*"c
                    Return False
            End Select
        Next
        If name.EndsWith(".", StringComparison.Ordinal) OrElse name.EndsWith(" ", StringComparison.Ordinal) Then Return False
        If String.Equals(name, ManifestFileName, StringComparison.OrdinalIgnoreCase) Then Return False
        If name.EndsWith(ReceiverTempSuffix, StringComparison.OrdinalIgnoreCase) Then Return False
        If IsReservedDeviceName(name) Then Return False
        Return True
    End Function

    ' --------------------------------------------------------------------------------------------- lifetime

    ''' <summary>Item GQ: the packet has elapsed when the clock is AT or past createdAtEpochMs + ttlSeconds * 1000. Decimal, so a
    ''' lifetime near the top of the integer range neither wraps nor throws.</summary>
    Public Shared Function IsExpired(createdAtEpochMs As Long, ttlSeconds As Long, nowEpochMs As Long) As Boolean
        Return CDec(nowEpochMs) >= CDec(createdAtEpochMs) + CDec(ttlSeconds) * 1000D
    End Function

    Private Shared Function Iso(epochMs As Long) As String
        Try
            Return DateTimeOffset.FromUnixTimeMilliseconds(epochMs).UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture)
        Catch ex As ArgumentOutOfRangeException
            Return epochMs.ToString(CultureInfo.InvariantCulture)
        End Try
    End Function

    ''' <summary>The sentence of item GQ's example: when the lifetime ended and when the packet was opened.</summary>
    Public Shared Function ExpiredDetail(createdAtEpochMs As Long, ttlSeconds As Long, nowEpochMs As Long) As String
        Dim ended As Decimal = CDec(createdAtEpochMs) + CDec(ttlSeconds) * 1000D
        Dim endedMs As Long = If(ended > CDec(Long.MaxValue), Long.MaxValue, If(ended < CDec(Long.MinValue), Long.MinValue, CLng(ended)))
        Return "The lifetime ended " & Iso(endedMs) & "; the packet was opened " & Iso(nowEpochMs) & "."
    End Function

    ' --------------------------------------------------------------------------------------------- the payload

    Private Shared Function Refuse(name As String) As TicketPayloadResult
        Return New TicketPayloadResult(Nothing, name, TicketRefusal.DetailOf(name))
    End Function

    Private Shared Function TryInteger(owner As JsonElement, name As String, ByRef value As Long) As Boolean
        Dim e As JsonElement = Nothing
        If Not owner.TryGetProperty(name, e) Then Return False
        If e.ValueKind <> JsonValueKind.Number Then Return False
        Return e.TryGetInt64(value)
    End Function

    Private Shared Function TextMember(owner As JsonElement, name As String) As String
        Dim e As JsonElement = Nothing
        If Not owner.TryGetProperty(name, e) Then Return Nothing
        If e.ValueKind <> JsonValueKind.String Then Return Nothing
        Return e.GetString()
    End Function

    Private Shared Function IsLowerHex64(text As String) As Boolean
        If text Is Nothing OrElse text.Length <> 64 Then Return False
        For Each c As Char In text
            If Not ((c >= "0"c AndAlso c <= "9"c) OrElse (c >= "a"c AndAlso c <= "f"c)) Then Return False
        Next
        Return True
    End Function

    ''' <summary>Judges the box's clear payload (item GJ). The order is part of the contract (item GQ): a payload that is not one
    ''' JSON object is `ManifestInvalidJson`; a `ttlSeconds` that is absent, not an integer or not positive is `TtlInvalid`
    ''' and is judged FIRST; then a valid lifetime that has passed (<paramref name="nowEpochMs"/> at or past the expiry) is
    ''' `PacketExpired`; then the rest, in the order of item FC's table. <paramref name="expectedPacketId"/> is the id the box was
    ''' found under (the reader built the context from it); a payload that names another id is `PacketIdInvalid`.</summary>
    Public Shared Function ParsePayload(json As Byte(), expectedPacketId As String, nowEpochMs As Long) As TicketPayloadResult
        If json Is Nothing OrElse json.Length = 0 OrElse json.Length > MaxBoxPayloadBytes Then Return Refuse(TicketRefusal.ManifestInvalidJson)
        Dim doc As JsonDocument = Nothing
        Try
            doc = JsonDocument.Parse(json, New JsonDocumentOptions With {.MaxDepth = 16})
        Catch ex As Exception When TypeOf ex Is JsonException OrElse TypeOf ex Is ArgumentException OrElse TypeOf ex Is InvalidOperationException
            Return Refuse(TicketRefusal.ManifestInvalidJson)
        End Try
        Using doc
            Dim root As JsonElement = doc.RootElement
            If root.ValueKind <> JsonValueKind.Object Then Return Refuse(TicketRefusal.ManifestInvalidJson)

            ' 1. the lifetime: TtlInvalid, then PacketExpired
            Dim ttl As Long
            If Not TryInteger(root, "ttlSeconds", ttl) OrElse ttl <= 0 Then Return Refuse(TicketRefusal.TtlInvalid)
            Dim created As Long
            Dim hasCreated As Boolean = TryInteger(root, "createdAtEpochMs", created)
            If hasCreated AndAlso IsExpired(created, ttl, nowEpochMs) Then
                Return New TicketPayloadResult(Nothing, TicketRefusal.PacketExpired, ExpiredDetail(created, ttl, nowEpochMs))
            End If

            ' 2. the rest
            Dim version As Long
            If Not TryInteger(root, "formatVersion", version) OrElse version <> FormatVersion Then Return Refuse(TicketRefusal.SchemaVersionUnsupported)
            Dim id As String = TextMember(root, "packetId")
            If Not IsValidPacketId(id) OrElse IsReservedDeviceName(id) Then Return Refuse(TicketRefusal.PacketIdInvalid)
            If expectedPacketId IsNot Nothing AndAlso Not String.Equals(id, expectedPacketId, StringComparison.Ordinal) Then Return Refuse(TicketRefusal.PacketIdInvalid)
            If Not hasCreated Then Return Refuse(TicketRefusal.CreatedAtInvalid)

            Dim filesElement As JsonElement = Nothing
            If Not root.TryGetProperty("files", filesElement) OrElse filesElement.ValueKind <> JsonValueKind.Array Then Return Refuse(TicketRefusal.FilesMemberMissing)
            If filesElement.GetArrayLength() > MaxFiles Then Return Refuse(TicketRefusal.TooManyFiles)

            Dim entries As New List(Of TicketFileEntry)
            Dim names As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
            Dim total As Long = 0
            For Each item As JsonElement In filesElement.EnumerateArray()
                If item.ValueKind <> JsonValueKind.Object Then Return Refuse(TicketRefusal.FileEntryInvalid)
                Dim name As String = TextMember(item, "name")
                Dim mime As String = TextMember(item, "mimeType")
                Dim sha As String = TextMember(item, "sha256")
                Dim size As Long
                If name Is Nothing OrElse String.IsNullOrEmpty(mime) OrElse sha Is Nothing OrElse Not TryInteger(item, "size", size) OrElse size < 0 Then Return Refuse(TicketRefusal.FileEntryInvalid)
                If Not IsLowerHex64(sha) Then Return Refuse(TicketRefusal.FileEntryInvalid)
                Dim role As String = Nothing
                Dim roleElement As JsonElement = Nothing
                If item.TryGetProperty("role", roleElement) AndAlso roleElement.ValueKind <> JsonValueKind.Null Then
                    If roleElement.ValueKind <> JsonValueKind.String Then Return Refuse(TicketRefusal.RoleInvalid)
                    role = roleElement.GetString()
                    If Array.IndexOf(Roles, role) < 0 Then Return Refuse(TicketRefusal.RoleInvalid)
                End If
                If Not IsSafeFileName(name) Then Return Refuse(TicketRefusal.FileNameUnsafe)
                If Not names.Add(name) Then Return Refuse(TicketRefusal.FileEntryInvalid)
                If size > MaxPayloadBytes Then Return Refuse(TicketRefusal.PacketTooLarge)
                total += size
                entries.Add(New TicketFileEntry(name, size, sha, mime, role))
            Next
            If total > MaxPayloadBytes Then Return Refuse(TicketRefusal.PacketTooLarge)

            Dim manifestSize As Long
            Dim manifestSha As String = TextMember(root, "manifestSha256")
            If Not TryInteger(root, "manifestSize", manifestSize) OrElse manifestSize <= 0 OrElse Not IsLowerHex64(manifestSha) Then Return Refuse(TicketRefusal.ManifestMissing)
            If manifestSize > MaxPayloadBytes Then Return Refuse(TicketRefusal.PacketTooLarge)

            Return New TicketPayloadResult(New TicketPayload(id, created, ttl, entries, manifestSize, manifestSha), Nothing, Nothing)
        End Using
    End Function

    ''' <summary>The key of the packet's sealed bytes: item GJ's `info` `fmsx-e2e-v1 ticket` over the box's content key.</summary>
    Public Shared Function ValueKeyOf(contentKey As Byte()) As Byte()
        Return ExchangeClipboardSeal.ValueKey(contentKey, ExchangeClipboardSeal.TicketValueKeyInfo)
    End Function

    ''' <summary>Opens one packet's box and judges its payload, once, on the receiver's own clock (item GQ), before a byte of the
    ''' packet is fetched. <paramref name="sourceDeviceId"/> is the record's `sourceDeviceId`: the box's `from` must be it.
    ''' A box that is not addressed to this device, has an unknown version, comes from a key this device does not trust or
    ''' from another device than the record's is <see cref="TicketBoxStatus.Skipped"/> (it may become readable once the state
    ''' changes); a box that fails its tag, under the context of this packet, or a payload that is refused is
    ''' <see cref="TicketBoxStatus.Refused"/> with the name of item FC (a box that cannot be opened and a failed manifest digest
    ''' are `ManifestInvalidJson`).</summary>
    Public Shared Function OpenBox(box As ExchangeSealedBox, packetId As String, sourceDeviceId As String, ownDeviceId As String,
                                   ownKey As ExchangeDeviceKey, trustedKeyForFrom As Func(Of String, String), nowEpochMs As Long) As TicketOpenedBox
        If box Is Nothing OrElse Not IsValidPacketId(packetId) OrElse IsReservedDeviceName(packetId) Then Return New TicketOpenedBox(TicketBoxStatus.Skipped, Nothing, Nothing, Nothing, Nothing)
        If Not String.Equals(box.FromDeviceId, sourceDeviceId, StringComparison.Ordinal) Then Return New TicketOpenedBox(TicketBoxStatus.Skipped, Nothing, Nothing, Nothing, Nothing)
        Dim opened As ExchangeSealedOpenResult = ExchangeSealedBoxes.Open(box, ownDeviceId, ownKey, ExchangeSealedContext.Ticket(packetId), trustedKeyForFrom, True)
        Try
            Select Case opened.Outcome
                Case ExchangeSealedOpenOutcome.Opened
                    Dim judged As TicketPayloadResult = ParsePayload(opened.Payload, packetId, nowEpochMs)
                    If Not judged.Accepted Then Return New TicketOpenedBox(TicketBoxStatus.Refused, judged.Refusal, judged.Detail, Nothing, Nothing)
                    Return New TicketOpenedBox(TicketBoxStatus.Opened, Nothing, Nothing, judged.Payload, ValueKeyOf(opened.ContentKey))
                Case ExchangeSealedOpenOutcome.TagFailed
                    Return New TicketOpenedBox(TicketBoxStatus.Refused, TicketRefusal.ManifestInvalidJson, TicketRefusal.DetailOf(TicketRefusal.ManifestInvalidJson), Nothing, Nothing)
                Case Else
                    Return New TicketOpenedBox(TicketBoxStatus.Skipped, Nothing, Nothing, Nothing, Nothing)
            End Select
        Finally
            opened.Wipe()
        End Try
    End Function

    ''' <summary>The lower-case hex SHA-256 of some bytes.</summary>
    Public Shared Function Sha256Hex(bytes As Byte()) As String
        Return ExchangeClipboardSeal.Hex(SHA256.HashData(If(bytes, Array.Empty(Of Byte)())))
    End Function

    ' --------------------------------------------------------------------------------------------- the verdict

    ''' <summary>A verdict in the form the sender reads, from `result.json` (item FD: `packetId`, `tickets`, `verdict`, `at`) or
    ''' `reason.json` (`error`, `detail`). It carries exactly those members and no other.</summary>
    Public Shared Function ReadResult(json As Byte(), packetId As String) As TicketVerdict
        Dim doc As JsonDocument = ParseObject(json)
        If doc Is Nothing Then Return Nothing
        Using doc
            Dim root As JsonElement = doc.RootElement
            Dim tickets As New List(Of String)
            Dim list As JsonElement = Nothing
            If root.TryGetProperty("tickets", list) AndAlso list.ValueKind = JsonValueKind.Array Then
                For Each t As JsonElement In list.EnumerateArray()
                    If t.ValueKind = JsonValueKind.String Then tickets.Add(t.GetString())
                Next
            End If
            Return TicketVerdict.ForResult(packetId, tickets, If(TextMember(root, "verdict"), ""), If(TextMember(root, "at"), ""))
        End Using
    End Function

    ''' <summary>The verdict of a `reason.json`; Nothing when it is not one object with a non-empty `error`.</summary>
    Public Shared Function ReadReason(json As Byte()) As TicketVerdict
        Dim doc As JsonDocument = ParseObject(json)
        If doc Is Nothing Then Return Nothing
        Using doc
            Dim name As String = TextMember(doc.RootElement, "error")
            If String.IsNullOrEmpty(name) Then Return Nothing
            Return TicketVerdict.ForRefusal(name, If(TextMember(doc.RootElement, "detail"), ""))
        End Using
    End Function

    Private Shared Function ParseObject(json As Byte()) As JsonDocument
        If json Is Nothing OrElse json.Length = 0 Then Return Nothing
        Dim doc As JsonDocument = Nothing
        Try
            doc = JsonDocument.Parse(json, New JsonDocumentOptions With {.MaxDepth = 16})
        Catch ex As Exception When TypeOf ex Is JsonException OrElse TypeOf ex Is ArgumentException OrElse TypeOf ex Is InvalidOperationException
            Return Nothing
        End Try
        If doc.RootElement.ValueKind <> JsonValueKind.Object Then
            doc.Dispose()
            Return Nothing
        End If
        Return doc
    End Function

    ''' <summary>The verdict for a packet this receiver discarded (item GM, item GQ): `{"error":name,"detail":..}`.</summary>
    Public Shared Function RefusalVerdict(refusal As String, Optional detail As String = Nothing) As TicketVerdict
        Return TicketVerdict.ForRefusal(refusal, If(detail, TicketRefusal.DetailOf(refusal)))
    End Function

    ' --------------------------------------------------------------------------------------------- item GS

    ''' <summary>The bytes of the `ticket-states` frame (item GR) that would carry this one verdict box as the server received it:
    ''' measured with the real frame codec. Integer.MaxValue when the box cannot be encoded.</summary>
    Public Shared Function StatesFrameBytes(packetId As String, boxJson As String) As Integer
        Try
            Dim record As String = "{""packetId"":""" & JsonEncodedText.Encode(If(packetId, "")).ToString() & """,""stage"":""answered"",""box"":" & If(boxJson, "") & "}"
            Dim env As New ExchangeEnvelope(ExchangeEnvelopeTypes.TicketStates)
            env.SetRecords("records", New String() {record})
            Return ExchangeEnvelopeCodec.Encode(env).Length
        Catch ex As ExchangeWireException
            Return Integer.MaxValue
        End Try
    End Function

    ''' <summary>Item GS's verdict rule: seals the verdict and, while the frame that would deliver it exceeds
    ''' <paramref name="frameLimit"/>, seals it again with the free text of `detail` / `verdict` cut to the next step of
    ''' <see cref="ShorteningLadder"/>; `packetId`, `tickets` and `error` are never dropped. <paramref name="sealer"/> seals the
    ''' clear bytes to the sender and returns the box JSON (Nothing when it cannot). The result has no box when even the last step
    ''' does not fit or the sealer fails.</summary>
    Public Shared Function Fit(packetId As String, verdict As TicketVerdict, sealer As Func(Of Byte(), String), Optional frameLimit As Integer = ExchangeWire.MaxFrameAuthenticated) As TicketFittedVerdict
        If verdict Is Nothing Then Throw New ArgumentNullException(NameOf(verdict))
        If sealer Is Nothing Then Throw New ArgumentNullException(NameOf(sealer))
        For i As Integer = 0 To ShorteningLadder.Length - 1
            Dim candidate As TicketVerdict = verdict.Shortened(ShorteningLadder(i))
            Dim boxJson As String = sealer(candidate.ToClearBytes())
            If String.IsNullOrEmpty(boxJson) Then Return New TicketFittedVerdict(Nothing, i, 0)
            Dim bytes As Integer = StatesFrameBytes(packetId, boxJson)
            If bytes <= frameLimit Then Return New TicketFittedVerdict(boxJson, i, bytes)
            If i = ShorteningLadder.Length - 1 Then Return New TicketFittedVerdict(Nothing, i, bytes)
        Next
        Return New TicketFittedVerdict(Nothing, ShorteningLadder.Length - 1, 0)
    End Function

    ''' <summary>The text cut to at most <paramref name="maxBytes"/> UTF-8 bytes, never in the middle of a surrogate pair.</summary>
    Public Shared Function TruncateUtf8(text As String, maxBytes As Integer) As String
        If String.IsNullOrEmpty(text) OrElse maxBytes <= 0 Then Return ""
        If Encoding.UTF8.GetByteCount(text) <= maxBytes Then Return text
        Dim used As Integer = 0
        Dim i As Integer = 0
        While i < text.Length
            Dim len As Integer = If(Char.IsHighSurrogate(text(i)) AndAlso i + 1 < text.Length AndAlso Char.IsLowSurrogate(text(i + 1)), 2, 1)
            Dim n As Integer = Encoding.UTF8.GetByteCount(text.Substring(i, len))
            If used + n > maxBytes Then Exit While
            used += n
            i += len
        End While
        Return text.Substring(0, i)
    End Function

End Class

''' <summary>The box of a verdict that fits its frame (item GS), or none.</summary>
Friend NotInheritable Class TicketFittedVerdict

    ''' <summary>The sealed verdict box as JSON; Nothing when nothing fits.</summary>
    Public ReadOnly BoxJson As String
    ''' <summary>The index in <see cref="TicketPacket.ShorteningLadder"/> that fitted (0: the text was kept whole).</summary>
    Public ReadOnly LadderIndex As Integer
    ''' <summary>The measured `ticket-states` frame of that box.</summary>
    Public ReadOnly FrameBytes As Integer

    Public Sub New(boxJson As String, ladderIndex As Integer, frameBytes As Integer)
        Me.BoxJson = boxJson
        Me.LadderIndex = ladderIndex
        Me.FrameBytes = frameBytes
    End Sub

    Public ReadOnly Property Fits As Boolean
        Get
            Return Not String.IsNullOrEmpty(BoxJson)
        End Get
    End Property

End Class

''' <summary>What the sender reads of a packet: a result (`packetId`, `tickets`, `verdict`, `at`) or a refusal (`error`, `detail`).</summary>
Friend NotInheritable Class TicketVerdict

    Public ReadOnly IsRefusal As Boolean
    Public ReadOnly PacketId As String
    Public ReadOnly Tickets As IReadOnlyList(Of String)
    Public ReadOnly Verdict As String
    Public ReadOnly At As String
    Public ReadOnly ErrorName As String
    Public ReadOnly Detail As String

    Private Sub New(isRefusal As Boolean, packetId As String, tickets As IReadOnlyList(Of String), verdict As String, at As String, errorName As String, detail As String)
        Me.IsRefusal = isRefusal
        Me.PacketId = packetId
        Me.Tickets = tickets
        Me.Verdict = verdict
        Me.At = at
        Me.ErrorName = errorName
        Me.Detail = detail
    End Sub

    Public Shared Function ForResult(packetId As String, tickets As IEnumerable(Of String), verdict As String, at As String) As TicketVerdict
        Dim list As New List(Of String)(If(tickets, Array.Empty(Of String)()))
        Return New TicketVerdict(False, packetId, list, If(verdict, ""), If(at, ""), Nothing, Nothing)
    End Function

    Public Shared Function ForRefusal(errorName As String, detail As String) As TicketVerdict
        Return New TicketVerdict(True, Nothing, Array.Empty(Of String)(), Nothing, Nothing, errorName, If(detail, ""))
    End Function

    ''' <summary>The copy whose free text (`detail` of a refusal, `verdict` of a result) is cut to at most
    ''' <paramref name="maxBytes"/> UTF-8 bytes. Everything else is kept.</summary>
    Public Function Shortened(maxBytes As Integer) As TicketVerdict
        If IsRefusal Then Return New TicketVerdict(True, PacketId, Tickets, Verdict, At, ErrorName, TicketPacket.TruncateUtf8(Detail, maxBytes))
        Return New TicketVerdict(False, PacketId, Tickets, TicketPacket.TruncateUtf8(Verdict, maxBytes), At, ErrorName, Detail)
    End Function

    ''' <summary>The clear payload of the verdict box: the UTF-8 bytes of one JSON object with exactly the members of
    ''' `result.json` or exactly those of `reason.json`.</summary>
    Public Function ToClearBytes() As Byte()
        Using ms As New MemoryStream()
            Using w As New Utf8JsonWriter(ms, New JsonWriterOptions With {.Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping})
                w.WriteStartObject()
                If IsRefusal Then
                    w.WriteString("error", ErrorName)
                    w.WriteString("detail", Detail)
                Else
                    w.WriteString("packetId", PacketId)
                    w.WriteStartArray("tickets")
                    For Each t As String In Tickets
                        w.WriteStringValue(t)
                    Next
                    w.WriteEndArray()
                    w.WriteString("verdict", Verdict)
                    w.WriteString("at", At)
                End If
                w.WriteEndObject()
            End Using
            Return ms.ToArray()
        End Using
    End Function

    Public Overrides Function ToString() As String
        Return If(IsRefusal, "refusal", "result")
    End Function

End Class
