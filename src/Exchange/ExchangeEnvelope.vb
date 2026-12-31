#If Not NETFRAMEWORK Or EXCHANGEKIT_CORE Then
Option Strict On

Imports System.Text.Json

' Ticket 180 T-1. The envelopes of DEVICE-EXCHANGE 7.2-7.8 as DATA: one table row per type, member names in
' the ORDER the encoder writes them (the table of ticket 161 section 4), their kind and which are required.
' Encode and decode both read the table, so a member added to the wire is one row, and the byte-stable
' member order is a property of the table, not of a hundred call sites.
'
' Records (a resource, a broadcast, a receiver block) travel as RAW JSON text: a newer client's extra members
' reach another newer client through this one untouched, at any depth (the server's rule 6 held on this side).
'
' Nothing here ever prints a member: an enroll holds a password, enrolled and hello a token, directory a
' resource's `access`. ToString names the type and nothing else.

Friend Enum ExchangeMemberKind
    ''' <summary>A JSON string.</summary>
    Text
    ''' <summary>A JSON integer.</summary>
    Number
    ''' <summary>A JSON boolean.</summary>
    Flag
    ''' <summary>An array of strings.</summary>
    TextList
    ''' <summary>One JSON object kept verbatim.</summary>
    Record
    ''' <summary>An array of JSON objects kept verbatim.</summary>
    RecordList
    ''' <summary>The `upserts` object of `changed`.</summary>
    Upserts
    ''' <summary>The `removals` object of `changed`.</summary>
    Removals
    ''' <summary>A JSON object or array kept verbatim (admin-reply data).</summary>
    AnyRecord
    ''' <summary>One JSON object kept verbatim, or JSON null (`circle-record-put.circle`).</summary>
    NullableRecord
End Enum

''' <summary>When a member is written.</summary>
Friend Enum ExchangeOmit
    ''' <summary>Always written, an empty value included (a `[]`, a `0`).</summary>
    Never
    ''' <summary>Left out when empty or zero (Go's omitempty).</summary>
    WhenEmpty
    ''' <summary>Left out only when it was never set: present with 0 when set (a pointer in Go).</summary>
    WhenUnset
End Enum

Friend NotInheritable Class ExchangeMemberSpec
    Public ReadOnly Name As String
    Public ReadOnly Kind As ExchangeMemberKind
    Public ReadOnly Required As Boolean
    Public ReadOnly Omit As ExchangeOmit

    Public Sub New(name As String, kind As ExchangeMemberKind, required As Boolean, omit As ExchangeOmit)
        Me.Name = name
        Me.Kind = kind
        Me.Required = required
        Me.Omit = omit
    End Sub
End Class

''' <summary>The records of a `changed.upserts` (or a directory), each a raw JSON object.</summary>
Friend NotInheritable Class ExchangeRecordSets
    Public ReadOnly Property Devices As New List(Of String)
    Public ReadOnly Property Resources As New List(Of String)
    Public ReadOnly Property Broadcasts As New List(Of String)
    ''' <summary>A member account's grants, added or changed (DEVICE-EXCHANGE 27 item DJ); left out of the wire when empty.</summary>
    Public ReadOnly Property Grants As New List(Of String)
End Class

''' <summary>The ids of a `changed.removals`.</summary>
Friend NotInheritable Class ExchangeIdSets
    Public ReadOnly Property DeviceIds As New List(Of String)
    Public ReadOnly Property ResourceIds As New List(Of String)
    Public ReadOnly Property BroadcastIds As New List(Of String)
    ''' <summary>A member account's grants taken back (item DJ); left out of the wire when empty.</summary>
    Public ReadOnly Property GrantIds As New List(Of String)
End Class

''' <summary>What can be wrong with a frame or an envelope. Every one of them ends the stream; an unknown
''' TYPE and an unknown MEMBER are not errors (7.1).</summary>
Friend Enum ExchangeWireError
    ''' <summary>Not one JSON object, a member of the wrong shape, a required member missing.</summary>
    Malformed = 1
    ''' <summary>A `schemaVersion` other than 2 (the client has no reading of any other).</summary>
    Schema = 2
    ''' <summary>An object with no `type`.</summary>
    NoType = 3
    ''' <summary>A zero length, or one above the limit in force for the stream's state.</summary>
    FrameSize = 4
    ''' <summary>An envelope that cannot be encoded.</summary>
    BadMessage = 5
    ''' <summary>The stream ended inside a frame.</summary>
    Truncated = 6
End Enum

Friend NotInheritable Class ExchangeWireException
    Inherits Exception

    Public ReadOnly Property [Error] As ExchangeWireError

    Public Sub New(kind As ExchangeWireError, message As String)
        MyBase.New(message)
        [Error] = kind
    End Sub
End Class

''' <summary>One envelope: a type and the members its table row lists.</summary>
Friend NotInheritable Class ExchangeEnvelope

    Private ReadOnly _values As New Dictionary(Of String, Object)(StringComparer.Ordinal)

    Public Sub New(typeName As String)
        Type = typeName
    End Sub

    ''' <summary>The `type` as written or read.</summary>
    Public ReadOnly Property Type As String

    ''' <summary>False for a type this wire does not define: a reader ignores such an envelope (7.1).</summary>
    Public ReadOnly Property IsKnown As Boolean
        Get
            Return ExchangeEnvelopeTable.Find(Type) IsNot Nothing
        End Get
    End Property

    Public Function [Is](typeName As String) As Boolean
        Return String.Equals(Type, typeName, StringComparison.Ordinal)
    End Function

    ''' <summary>Never a member: see the class remark.</summary>
    Public Overrides Function ToString() As String
        Return "wire." & Type
    End Function

    Public Function Has(name As String) As Boolean
        Return _values.ContainsKey(name)
    End Function

    ' --- setters (chainable) ---

    Public Function SetText(name As String, value As String) As ExchangeEnvelope
        _values(name) = If(value, "")
        Return Me
    End Function

    Public Function SetNumber(name As String, value As Long) As ExchangeEnvelope
        _values(name) = value
        Return Me
    End Function

    Public Function SetFlag(name As String, value As Boolean) As ExchangeEnvelope
        _values(name) = value
        Return Me
    End Function

    Public Function SetTextList(name As String, values As IEnumerable(Of String)) As ExchangeEnvelope
        _values(name) = New List(Of String)(If(values, Array.Empty(Of String)()))
        Return Me
    End Function

    ''' <summary>A record as raw JSON text (one object).</summary>
    Public Function SetRecord(name As String, rawJson As String) As ExchangeEnvelope
        _values(name) = If(rawJson, "")
        Return Me
    End Function

    Public Function SetRecords(name As String, rawJson As IEnumerable(Of String)) As ExchangeEnvelope
        _values(name) = New List(Of String)(If(rawJson, Array.Empty(Of String)()))
        Return Me
    End Function

    Public Function SetUpserts(value As ExchangeRecordSets) As ExchangeEnvelope
        _values("upserts") = value
        Return Me
    End Function

    Public Function SetRemovals(value As ExchangeIdSets) As ExchangeEnvelope
        _values("removals") = value
        Return Me
    End Function

    ' --- getters ---

    Public Function Text(name As String) As String
        Dim v As Object = Nothing
        If _values.TryGetValue(name, v) Then
            Dim s As String = TryCast(v, String)
            If s IsNot Nothing Then Return s
        End If
        Return ""
    End Function

    Public Function Number(name As String) As Long
        Dim v As Object = Nothing
        If _values.TryGetValue(name, v) AndAlso TypeOf v Is Long Then Return DirectCast(v, Long)
        Return 0L
    End Function

    ''' <summary>The number, or <paramref name="absent"/> when the member is not there (the test stub's "no cap sent" marker, ticket 263).</summary>
    Public Function Number(name As String, absent As Long) As Long
        Dim n As Long? = NumberOrNothing(name)
        Return If(n.HasValue, n.Value, absent)
    End Function

    ''' <summary>The number, or Nothing when the member is absent.</summary>
    Public Function NumberOrNothing(name As String) As Long?
        Dim v As Object = Nothing
        If _values.TryGetValue(name, v) AndAlso TypeOf v Is Long Then Return DirectCast(v, Long)
        Return Nothing
    End Function

    Public Function Flag(name As String) As Boolean
        Dim v As Object = Nothing
        If _values.TryGetValue(name, v) AndAlso TypeOf v Is Boolean Then Return DirectCast(v, Boolean)
        Return False
    End Function

    Public Function TextList(name As String) As IReadOnlyList(Of String)
        Dim v As Object = Nothing
        If _values.TryGetValue(name, v) Then
            Dim l As List(Of String) = TryCast(v, List(Of String))
            If l IsNot Nothing Then Return l
        End If
        Return Array.Empty(Of String)()
    End Function

    ''' <summary>The raw JSON of a record member, or "" when absent.</summary>
    Public Function Record(name As String) As String
        Return Text(name)
    End Function

    Public Function Records(name As String) As IReadOnlyList(Of String)
        Return TextList(name)
    End Function

    Public Function Upserts() As ExchangeRecordSets
        Dim v As Object = Nothing
        If _values.TryGetValue("upserts", v) Then
            Dim s As ExchangeRecordSets = TryCast(v, ExchangeRecordSets)
            If s IsNot Nothing Then Return s
        End If
        Return New ExchangeRecordSets()
    End Function

    Public Function Removals() As ExchangeIdSets
        Dim v As Object = Nothing
        If _values.TryGetValue("removals", v) Then
            Dim s As ExchangeIdSets = TryCast(v, ExchangeIdSets)
            If s IsNot Nothing Then Return s
        End If
        Return New ExchangeIdSets()
    End Function

    ''' <summary>The `refused.reason` as an enum (Unknown for any value outside the nine).</summary>
    Public Function Refusal() As ExchangeRefusal
        Return ExchangeRefusals.Parse(Text("reason"))
    End Function

End Class

''' <summary>The table of ticket 161 section 4: every type, its members in wire order.</summary>
Friend NotInheritable Class ExchangeEnvelopeTable

    Private Sub New()
    End Sub

    Private Shared ReadOnly Rows As New Dictionary(Of String, ExchangeMemberSpec())(StringComparer.Ordinal)
    Private Shared ReadOnly Order As New List(Of String)

    Private Shared Function T(name As String, Optional required As Boolean = False, Optional omit As ExchangeOmit = ExchangeOmit.Never) As ExchangeMemberSpec
        Return New ExchangeMemberSpec(name, ExchangeMemberKind.Text, required, omit)
    End Function

    Private Shared Function N(name As String, Optional omit As ExchangeOmit = ExchangeOmit.Never) As ExchangeMemberSpec
        Return New ExchangeMemberSpec(name, ExchangeMemberKind.Number, False, omit)
    End Function

    Private Shared Function F(name As String, Optional omit As ExchangeOmit = ExchangeOmit.Never) As ExchangeMemberSpec
        Return New ExchangeMemberSpec(name, ExchangeMemberKind.Flag, False, omit)
    End Function

    Private Shared Function L(name As String, Optional omit As ExchangeOmit = ExchangeOmit.Never) As ExchangeMemberSpec
        Return New ExchangeMemberSpec(name, ExchangeMemberKind.TextList, False, omit)
    End Function

    Private Shared Function R(name As String, Optional required As Boolean = False, Optional omit As ExchangeOmit = ExchangeOmit.Never) As ExchangeMemberSpec
        Return New ExchangeMemberSpec(name, ExchangeMemberKind.Record, required, omit)
    End Function

    Private Shared Function AnyR(name As String, Optional required As Boolean = False, Optional omit As ExchangeOmit = ExchangeOmit.Never) As ExchangeMemberSpec
        Return New ExchangeMemberSpec(name, ExchangeMemberKind.AnyRecord, required, omit)
    End Function

    Private Shared Function NR(name As String, Optional required As Boolean = False, Optional omit As ExchangeOmit = ExchangeOmit.Never) As ExchangeMemberSpec
        Return New ExchangeMemberSpec(name, ExchangeMemberKind.NullableRecord, required, omit)
    End Function

    Private Shared Function RL(name As String, Optional omit As ExchangeOmit = ExchangeOmit.Never) As ExchangeMemberSpec
        Return New ExchangeMemberSpec(name, ExchangeMemberKind.RecordList, False, omit)
    End Function

    Private Shared Sub Row(typeName As String, ParamArray members As ExchangeMemberSpec())
        Rows(typeName) = members
        Order.Add(typeName)
    End Sub

    Shared Sub New()
        Const WhenEmpty As ExchangeOmit = ExchangeOmit.WhenEmpty
        ' --- opening a stream (7.2) ---
        Row("enroll", T("login", True), T("password", omit:=WhenEmpty), T("pairingCode", omit:=WhenEmpty),
            T("deviceId", True), T("deviceName", True), T("product", True), T("productVersion", omit:=WhenEmpty),
            T("platform", omit:=WhenEmpty), L("roles", WhenEmpty), L("capabilities", WhenEmpty),
            R("receiver", omit:=WhenEmpty), N("keepaliveSeconds", WhenEmpty), R("e2eKey", omit:=WhenEmpty),
            R("circle", omit:=WhenEmpty))
        Row("enrolled", T("deviceToken", True), T("account"), T("accountKind", omit:=WhenEmpty), T("publicEndpoint"), N("keepaliveSeconds"),
            L("features"), T("serverVersion"), N("fileBytes", ExchangeOmit.WhenUnset), N("filesPerAccount", ExchangeOmit.WhenUnset),
            N("fileBytesPerAccount", ExchangeOmit.WhenUnset), N("circleBoxesPerAccount", ExchangeOmit.WhenUnset),
            N("circleBytesPerAccount", ExchangeOmit.WhenUnset))
        Row("hello", T("deviceId", True), T("deviceToken", True), T("productVersion", omit:=WhenEmpty),
            N("keepaliveSeconds", WhenEmpty))
        Row("welcome", T("account"), T("accountKind", omit:=WhenEmpty), T("publicEndpoint"), N("keepaliveSeconds"), L("features"),
            T("serverVersion"), N("fileBytes", ExchangeOmit.WhenUnset), N("filesPerAccount", ExchangeOmit.WhenUnset),
            N("fileBytesPerAccount", ExchangeOmit.WhenUnset), N("circleBoxesPerAccount", ExchangeOmit.WhenUnset),
            N("circleBytesPerAccount", ExchangeOmit.WhenUnset))
        ' `current` is the stored note of a `note-conflict` (DEVICE-EXCHANGE 1.13 item FJ); every other refusal omits it.
        Row("refused", T("reason", True), R("current", omit:=WhenEmpty))
        ' --- the control stream (7.3, 7.4) ---
        Row("keepalive")
        Row("bye", T("offlineReason", omit:=WhenEmpty))
        ' DEVICE-EXCHANGE 1.41 section 65 item IJ (FMSWIN-0981): server-to-client notice on a superseded control stream.
        Row("session-replaced")
        Row("list")
        Row("directory", N("revision"), RL("devices"), RL("resources"), RL("broadcasts"), RL("grants", ExchangeOmit.WhenEmpty))
        Row("subscribe")
        Row("changed", N("revision"),
            New ExchangeMemberSpec("upserts", ExchangeMemberKind.Upserts, False, ExchangeOmit.Never),
            New ExchangeMemberSpec("removals", ExchangeMemberKind.Removals, False, ExchangeOmit.Never))
        Row("publish", R("resource", True))
        Row("published", T("resourceId", True), N("publicPort", ExchangeOmit.WhenUnset))
        Row("unpublish", T("resourceId", True))
        ' `verifiers` (item BF, item DV): left out when never set; `[]` when set and empty (the relay checks nobody).
        Row("broadcast-start", R("broadcast", True), N("maxListeners", ExchangeOmit.WhenUnset), RL("verifiers", ExchangeOmit.WhenUnset), F("keyframeHint", ExchangeOmit.WhenUnset), F("listenerCount", ExchangeOmit.WhenUnset))
        Row("broadcast-started", T("broadcastId", True))
        Row("broadcast-update", R("broadcast", True), N("maxListeners", ExchangeOmit.WhenUnset), RL("verifiers", ExchangeOmit.WhenUnset), F("keyframeHint", ExchangeOmit.WhenUnset), F("listenerCount", ExchangeOmit.WhenUnset))
        Row("broadcast-end", T("broadcastId", True))
        Row("broadcast-keyframe-hint", T("broadcastId", True))
        Row("broadcast-listeners", T("broadcastId", True), N("relayListeners"))
        Row("pairing-request")
        Row("pairing-code", T("code", True), T("expiresAt"))
        Row("revoke", T("deviceId", True))
        ' --- grants (section 20 items BD/BE, section 27 item DJ): a member account gives one resource or broadcast to a
        ' guest account. Exactly one payload member (access, credentials, sealed) travels; the server never opens it. ---
        Row("grant", T("grantId", True), T("kind", omit:=WhenEmpty), T("guest", omit:=WhenEmpty), T("resourceId", omit:=WhenEmpty),
            T("broadcastId", omit:=WhenEmpty), T("shareId", omit:=WhenEmpty), R("access", omit:=WhenEmpty),
            R("credentials", omit:=WhenEmpty), R("sealed", omit:=WhenEmpty))
        Row("granted", T("grantId", True))
        Row("ungrant", T("grantId", True))
        ' --- tunnels (7.5) ---
        Row("connect", T("resourceId", omit:=WhenEmpty), T("shareId", omit:=WhenEmpty),
            T("broadcastId", omit:=WhenEmpty), T("scheme", omit:=WhenEmpty))
        Row("connected")
        Row("open", T("tunnelId", True), T("resourceId", omit:=WhenEmpty), T("shareId", omit:=WhenEmpty),
            T("grantId", omit:=WhenEmpty), T("broadcastId", omit:=WhenEmpty), T("scheme", omit:=WhenEmpty))
        Row("attach", T("tunnelId", True))
        ' --- the relay (7.6) ---
        Row("upload", T("broadcastId", True), T("contentType", True))
        Row("upload-accepted")
        ' --- cast (7.8) ---
        Row("cast", T("broadcastId", True), T("receiverDeviceId", True))
        Row("cast-offer", R("broadcast", True), T("fromDeviceId", True))
        Row("cast-answer", T("broadcastId", True),
            New ExchangeMemberSpec("accepted", ExchangeMemberKind.Flag, False, ExchangeOmit.Never),
            T("reason", omit:=WhenEmpty))
        Row("cast-result", T("broadcastId", True), T("receiverDeviceId", True),
            New ExchangeMemberSpec("accepted", ExchangeMemberKind.Flag, False, ExchangeOmit.Never),
            T("reason", omit:=WhenEmpty))
        Row("cast-stop", T("broadcastId", True), T("receiverDeviceId", True))
        ' --- ticket 224 account lifecycle: registration, passwords, deletion ---
        ' The invitation members: the names of item AQ first (the only ones this client writes), then the first spelling a server
        ' of the S4214 fold wrote (`invitationCode`, `sharedPassword`), kept so a frame of the adopted corpus still reads and
        ' re-encodes byte for byte. A legacy member is omitted when empty, so nothing writes it any more.
        Row("register", T("invitation", omit:=WhenEmpty), T("invitationPassword", omit:=WhenEmpty),
            T("invitationCode", omit:=WhenEmpty), T("sharedPassword", omit:=WhenEmpty),
            T("login", True), T("password", True), T("deviceId", True), T("deviceName", True),
            T("product", True), T("productVersion", omit:=WhenEmpty), T("platform", omit:=WhenEmpty),
            L("roles", WhenEmpty), L("capabilities", WhenEmpty), R("receiver", omit:=WhenEmpty),
            N("keepaliveSeconds", WhenEmpty), R("e2eKey", omit:=WhenEmpty), R("circle", omit:=WhenEmpty))
        Row("password-change", T("oldPassword", True), T("newPassword", True), F("keepDevices", WhenEmpty))
        Row("password-changed", T("deviceToken", True))
        Row("account-delete", T("password", True))
        Row("account-deleted")
        ' --- spec 230 / DEVICE-EXCHANGE section 22 items BW-BY: the clipboard. The value itself is never an envelope
        ' member: after `clipboard-ready` (a put) or `clipboard-value` (a get) exactly `size` raw bytes follow. ---
        Row("clipboard-put", T("kind", True), N("size"), T("mimeType", omit:=WhenEmpty), T("name", omit:=WhenEmpty),
            R("sealed", omit:=WhenEmpty))
        Row("clipboard-ready")
        Row("clipboard-stored", T("clipId", True), T("sha256", True), T("storedAt"))
        Row("clipboard-info")
        Row("clipboard-state", R("value", omit:=WhenEmpty))
        Row("clipboard-get", T("clipId", omit:=WhenEmpty))
        Row("clipboard-value", T("clipId", True), N("size"), T("sha256", True), T("storedAt"),
            T("sourceDeviceId", omit:=WhenEmpty), T("sourceDeviceName", omit:=WhenEmpty), T("kind", True),
            T("mimeType", omit:=WhenEmpty), T("name", omit:=WhenEmpty), R("sealed", omit:=WhenEmpty))
        Row("clipboard-empty")
        ' --- spec 245 / DEVICE-EXCHANGE 1.4: remote administration ---
        Const WhenUnset As ExchangeOmit = ExchangeOmit.WhenUnset
        Row("admin-auth", T("password", True))
        Row("admin-auth-ok", T("token", True), N("expiresSeconds"))
        Row("admin-request", N("id"), T("token", omit:=WhenEmpty), T("op", True),
            T("login", omit:=WhenEmpty), T("password", omit:=WhenEmpty), T("kind", omit:=WhenEmpty),
            T("expectedLogin", omit:=WhenEmpty), N("maxAccounts", WhenUnset), T("codeHash", omit:=WhenEmpty),
            T("targetId", omit:=WhenEmpty), T("guestAccount", omit:=WhenEmpty), T("deviceId", omit:=WhenEmpty),
            R("limits", omit:=WhenEmpty))
        Row("admin-reply", N("id"),
            New ExchangeMemberSpec("ok", ExchangeMemberKind.Flag, False, ExchangeOmit.Never),
            AnyR("data", omit:=WhenEmpty), T("code", omit:=WhenEmpty), T("error", omit:=WhenEmpty))
        ' --- ticket L0296 / DEVICE-EXCHANGE 1.12 items EN-ER: the application settings standard. The names are snake case as
        ' filed in the vectors; `settingsPayload` is the payload JSON as a STRING member, never parsed by the codec. ---
        Row("settings_save_standard", T("appId", True), N("formatVersion"), T("settingsPayload", True), T("timestamp", omit:=WhenEmpty))
        Row("settings_saved", T("appId", True), N("version"), T("updatedAt"))
        Row("settings_get_standard", T("appId", True))
        Row("settings_standard_payload", T("appId", True), N("formatVersion"), T("settingsPayload", True), T("updatedAt"))
        ' --- ticket L0321 / DEVICE-EXCHANGE 1.13 items FG-FM: the notes of an account (L0358 added the rows; the
        ' client's own notes sync is not built - the replay codec must know every type the server's vectors carry).
        ' The server never opens a box: `sealed` travels as the bytes it came with. ---
        Row("notes_list", N("since"),
            New ExchangeMemberSpec("full", ExchangeMemberKind.Flag, False, ExchangeOmit.WhenUnset))
        Row("notes_changes", N("notesRevision"), N("notesHorizon"), RL("records"),
            New ExchangeMemberSpec("more", ExchangeMemberKind.Flag, False, ExchangeOmit.Never),
            New ExchangeMemberSpec("full", ExchangeMemberKind.Flag, False, ExchangeOmit.Never))
        Row("notes_put", T("noteId", True), N("baseRevision"),
            New ExchangeMemberSpec("deleted", ExchangeMemberKind.Flag, False, ExchangeOmit.WhenUnset),
            R("sealed", omit:=WhenEmpty))
        Row("notes_stored", T("noteId", True), N("revision"), T("storedAt"))
        Row("notes_changed", N("notesRevision"))
        ' --- ticket L0338 / DEVICE-EXCHANGE 1.15 item FQ: remote schedule control. The requester-to-server frame
        ' gains `fromDeviceId` when the server forwards it; the answer carries `box` or `reason`, never both. ---
        Row("schedule-request", T("fromDeviceId", omit:=WhenEmpty), T("toDeviceId", True), T("requestId", True),
            R("box", True))
        Row("schedule-result", T("fromDeviceId", omit:=WhenEmpty), T("toDeviceId", omit:=WhenEmpty),
            T("requestId", True), T("reason", omit:=WhenEmpty), R("box", omit:=WhenEmpty))
        ' --- ticket FMSWIN-0373 / DEVICE-EXCHANGE 1.18 items GC-GF / REMOTE-CONTROL 0.6: remote commands. The same members
        ' and shapes as the Go rows (exchange-server/internal/wire/command.go) and as the schedule rows above. ---
        Row("command-request", T("fromDeviceId", omit:=WhenEmpty), T("toDeviceId", True), T("requestId", True),
            R("box", True))
        Row("command-result", T("fromDeviceId", omit:=WhenEmpty), T("toDeviceId", omit:=WhenEmpty),
            T("requestId", True), T("reason", omit:=WhenEmpty), R("box", omit:=WhenEmpty))
        ' --- ticket FMSWIN-0389 / DEVICE-EXCHANGE 1.20 and 1.21 items GI-GS: the ticket channel. The same members as the Go
        ' rows (exchange-server/internal/wire/tickets.go). A `box` travels as the raw JSON object it came with; the sealed
        ' bytes of a packet follow `ticket-ready` / `ticket-data` as exactly `size` raw bytes, never as an envelope member. ---
        Row("ticket-put", T("packetId", True), N("size"), R("box", True))
        Row("ticket-ready")
        Row("ticket-stored", T("packetId", True), T("storedAt"))
        Row("ticket-arrived", N("count"))
        Row("ticket-list", N("since"))
        Row("ticket-queue", RL("records"), New ExchangeMemberSpec("more", ExchangeMemberKind.Flag, False, ExchangeOmit.Never))
        Row("ticket-get", T("packetId", True))
        Row("ticket-data", T("packetId", True), N("size"), R("box", True))
        Row("ticket-ack", T("packetId", True))
        Row("ticket-result", T("packetId", True), R("box", True))
        Row("ticket-state", L("packetIds"))
        Row("ticket-states", RL("records"))
        Row("ticket-projects-put", R("box", True))
        Row("ticket-projects-get")
        Row("ticket-projects", R("box", True))
        Row("ticket-ok", T("packetId", omit:=WhenEmpty), T("storedAt"))
        ' --- FMSWIN-0801 / DEVICE-EXCHANGE 1.36 items HT-HZ: targeted sealed file transfer ---
        Row("file-put", T("transferId", True), T("targetDeviceId", True), N("size"), R("box", True))
        Row("file-ready")
        Row("file-stored", T("transferId", True), T("storedAt"))
        Row("file-arrived", N("count"))
        Row("file-status", T("transferId", True), T("stage", True), T("at"))
        Row("file-list", N("since"))
        Row("file-queue", RL("records"), New ExchangeMemberSpec("more", ExchangeMemberKind.Flag, False, ExchangeOmit.Never))
        Row("file-outgoing", N("since"))
        Row("file-outgoing-list", RL("records"), New ExchangeMemberSpec("more", ExchangeMemberKind.Flag, False, ExchangeOmit.Never))
        Row("file-get", T("transferId", True), N("offset", ExchangeOmit.WhenUnset))
        Row("file-data", T("transferId", True), N("size"), N("offset", ExchangeOmit.WhenUnset), R("box", True))
        Row("file-ack", T("transferId", True))
        Row("file-cancel", T("transferId", True))
        Row("file-ok", T("transferId", True), T("storedAt"))
        Row("file-state", L("transferIds"))
        Row("file-states", RL("records"))
        ' --- FMSWIN-1288 / DEVICE-EXCHANGE 1.43 section 67 items IS-IY: personal access circle ---
        Row("circle-record-put", NR("circle", True))
        Row("circle-join-request", T("fromDeviceId", omit:=WhenEmpty), T("toDeviceId", True), T("linkId", True), T("proof", True))
        Row("circle-sas-start", T("fromDeviceId", omit:=WhenEmpty), T("toDeviceId", True), T("sessionId", True), T("commit", True))
        Row("circle-sas-accept", T("fromDeviceId", omit:=WhenEmpty), T("toDeviceId", True), T("sessionId", True), T("nonce", True))
        Row("circle-sas-reveal", T("fromDeviceId", omit:=WhenEmpty), T("toDeviceId", True), T("sessionId", True), T("nonce", True))
        Row("circle-sas-abort", T("fromDeviceId", omit:=WhenEmpty), T("toDeviceId", True), T("sessionId", True), T("reason", True))
        Row("circle-box-put", T("boxId", True), T("kind", True), T("contextRef", True), N("epoch", WhenUnset), L("toDeviceIds"), R("box", True))
        Row("circle-box-arrived", N("count"))
        Row("circle-box-list", N("since"))
        Row("circle-box-queue", RL("records"), F("more"))
        Row("circle-box-ack", T("boxId", True))
        Row("circle-ok", T("boxId", omit:=WhenEmpty), T("storedAt", omit:=WhenEmpty))
    End Sub

    ''' <summary>The members of a type in wire order, or Nothing for a type this wire does not define.</summary>
    Public Shared Function Find(typeName As String) As ExchangeMemberSpec()
        If typeName Is Nothing Then Return Nothing
        Dim m As ExchangeMemberSpec() = Nothing
        If Rows.TryGetValue(typeName, m) Then Return m
        Return Nothing
    End Function

    ''' <summary>Every type, in the order of the table of ticket 161 section 4.</summary>
    Public Shared Function Types() As IReadOnlyList(Of String)
        Return Order
    End Function

End Class

''' <summary>Encode and decode of one envelope body (the JSON of a frame, without its 4-byte length).</summary>
Friend NotInheritable Class ExchangeEnvelopeCodec

    Private Sub New()
    End Sub

    ''' <summary>The body of an envelope: members in table order, schema version and type first.</summary>
    Public Shared Function Encode(env As ExchangeEnvelope) As Byte()
        Dim w As ExchangeJsonWriter = EncodeToWriter(env)
        Try
            Return w.ToArray()
        Finally
            w.Clear()
        End Try
    End Function

    ''' <summary>Encodes into a writer the caller clears (a frame that carries a secret is wiped after the send).</summary>
    Public Shared Function EncodeToWriter(env As ExchangeEnvelope) As ExchangeJsonWriter
        If env Is Nothing Then Throw New ExchangeWireException(ExchangeWireError.BadMessage, "no envelope")
        Dim specs As ExchangeMemberSpec() = ExchangeEnvelopeTable.Find(env.Type)
        If specs Is Nothing Then Throw New ExchangeWireException(ExchangeWireError.BadMessage, "unknown type")
        Dim w As New ExchangeJsonWriter()
        Try
            w.BeginObject()
            w.Name("schemaVersion")
            w.Number(ExchangeWire.SchemaVersion)
            w.Name("type")
            w.Text(env.Type)
            For Each s As ExchangeMemberSpec In specs
                WriteMember(w, env, s)
            Next
            w.EndObject()
            Return w
        Catch
            w.Clear()
            Throw
        End Try
    End Function

    Private Shared Sub WriteMember(w As ExchangeJsonWriter, env As ExchangeEnvelope, s As ExchangeMemberSpec)
        Select Case s.Kind
            Case ExchangeMemberKind.Text
                Dim v As String = env.Text(s.Name)
                If s.Required AndAlso v.Length = 0 Then Throw New ExchangeWireException(ExchangeWireError.BadMessage, s.Name & " is required")
                If s.Omit = ExchangeOmit.WhenEmpty AndAlso v.Length = 0 Then Return
                w.Name(s.Name)
                w.Text(v)
            Case ExchangeMemberKind.Number
                Dim v As Long? = env.NumberOrNothing(s.Name)
                If s.Omit = ExchangeOmit.WhenUnset AndAlso Not v.HasValue Then Return
                If s.Omit = ExchangeOmit.WhenEmpty AndAlso (Not v.HasValue OrElse v.Value = 0) Then Return
                w.Name(s.Name)
                w.Number(If(v.HasValue, v.Value, 0L))
            Case ExchangeMemberKind.Flag
                If s.Omit = ExchangeOmit.WhenEmpty AndAlso Not env.Flag(s.Name) Then Return
                ' WhenUnset: a flag the writer never set stays absent (a Go `omitempty` boolean, e.g. the
                ' `full` of a `notes_list`); a flag the row declares Never is always written, false included.
                If s.Omit = ExchangeOmit.WhenUnset AndAlso Not env.Has(s.Name) Then Return
                w.Name(s.Name)
                w.Flag(env.Flag(s.Name))
            Case ExchangeMemberKind.TextList
                Dim l As IReadOnlyList(Of String) = env.TextList(s.Name)
                If s.Omit = ExchangeOmit.WhenEmpty AndAlso l.Count = 0 Then Return
                w.Name(s.Name)
                WriteTextArray(w, l)
            Case ExchangeMemberKind.Record
                Dim raw As String = env.Record(s.Name)
                If raw.Length = 0 Then
                    If s.Required Then Throw New ExchangeWireException(ExchangeWireError.BadMessage, s.Name & " is required")
                    Return
                End If
                If Not ExchangeJson.IsObject(raw) Then Throw New ExchangeWireException(ExchangeWireError.BadMessage, s.Name & " is not an object")
                w.Name(s.Name)
                w.Raw(ExchangeJson.Compact(raw))
            Case ExchangeMemberKind.AnyRecord
                Dim raw As String = env.Record(s.Name)
                If raw.Length = 0 Then
                    If s.Required Then Throw New ExchangeWireException(ExchangeWireError.BadMessage, s.Name & " is required")
                    Return
                End If
                If Not ExchangeJson.IsObjectOrArray(raw) Then Throw New ExchangeWireException(ExchangeWireError.BadMessage, s.Name & " is not an object or array")
                w.Name(s.Name)
                w.Raw(ExchangeJson.Compact(raw))
            Case ExchangeMemberKind.NullableRecord
                Dim raw As String = env.Record(s.Name)
                If raw.Length = 0 OrElse String.Equals(raw.Trim(), "null", StringComparison.Ordinal) Then
                    If s.Omit = ExchangeOmit.WhenEmpty Then Return
                    If s.Omit = ExchangeOmit.WhenUnset AndAlso Not env.Has(s.Name) Then Return
                    w.Name(s.Name)
                    w.Raw("null")
                    Return
                End If
                If Not ExchangeJson.IsObject(raw) Then Throw New ExchangeWireException(ExchangeWireError.BadMessage, s.Name & " is not an object or null")
                w.Name(s.Name)
                w.Raw(ExchangeJson.Compact(raw))
            Case ExchangeMemberKind.RecordList
                Dim items As IReadOnlyList(Of String) = env.Records(s.Name)
                If s.Omit = ExchangeOmit.WhenEmpty AndAlso items.Count = 0 Then Return
                ' WhenUnset: absent when never set, `[]` when set and empty (item DV: "an empty array included")
                If s.Omit = ExchangeOmit.WhenUnset AndAlso Not env.Has(s.Name) Then Return
                w.Name(s.Name)
                WriteRecordArray(w, items)
            Case ExchangeMemberKind.Upserts
                Dim u As ExchangeRecordSets = env.Upserts()
                w.Name(s.Name)
                w.BeginObject()
                w.Name("devices") : WriteRecordArray(w, u.Devices)
                w.Name("resources") : WriteRecordArray(w, u.Resources)
                w.Name("broadcasts") : WriteRecordArray(w, u.Broadcasts)
                If u.Grants.Count > 0 Then
                    w.Name("grants") : WriteRecordArray(w, u.Grants)
                End If
                w.EndObject()
            Case ExchangeMemberKind.Removals
                Dim r As ExchangeIdSets = env.Removals()
                w.Name(s.Name)
                w.BeginObject()
                w.Name("deviceIds") : WriteTextArray(w, r.DeviceIds)
                w.Name("resourceIds") : WriteTextArray(w, r.ResourceIds)
                w.Name("broadcastIds") : WriteTextArray(w, r.BroadcastIds)
                If r.GrantIds.Count > 0 Then
                    w.Name("grantIds") : WriteTextArray(w, r.GrantIds)
                End If
                w.EndObject()
        End Select
    End Sub

    Private Shared Sub WriteTextArray(w As ExchangeJsonWriter, items As IEnumerable(Of String))
        w.BeginArray()
        For Each item As String In items
            w.Text(item)
        Next
        w.EndArray()
    End Sub

    Private Shared Sub WriteRecordArray(w As ExchangeJsonWriter, items As IEnumerable(Of String))
        w.BeginArray()
        For Each item As String In items
            If Not ExchangeJson.IsObject(item) Then Throw New ExchangeWireException(ExchangeWireError.BadMessage, "a record is not an object")
            w.Raw(ExchangeJson.Compact(item))
        Next
        w.EndArray()
    End Sub

    ''' <summary>Parses one body. An unknown type comes back as an envelope with <see cref="ExchangeEnvelope.IsKnown"/>
    ''' False for the caller to ignore; unknown members are ignored.</summary>
    Public Shared Function Decode(body As Byte()) As ExchangeEnvelope
        Dim doc As JsonDocument
        Try
            doc = JsonDocument.Parse(body)
        Catch ex As JsonException
            Throw New ExchangeWireException(ExchangeWireError.Malformed, "not JSON")
        End Try
        Using doc
            Try
                Dim root As JsonElement = doc.RootElement
                If root.ValueKind <> JsonValueKind.Object Then Throw New ExchangeWireException(ExchangeWireError.Malformed, "not an object")

                Dim version As JsonElement = Nothing
                Dim versionNumber As Integer
                If Not root.TryGetProperty("schemaVersion", version) OrElse version.ValueKind <> JsonValueKind.Number OrElse
                   Not version.TryGetInt32(versionNumber) OrElse versionNumber <> ExchangeWire.SchemaVersion Then
                    Throw New ExchangeWireException(ExchangeWireError.Schema, "unsupported schemaVersion")
                End If

                Dim typeElement As JsonElement = Nothing
                If Not root.TryGetProperty("type", typeElement) Then Throw New ExchangeWireException(ExchangeWireError.NoType, "no type")
                If typeElement.ValueKind <> JsonValueKind.String Then Throw New ExchangeWireException(ExchangeWireError.Malformed, "type is not a string")
                Dim typeName As String = ReadString(typeElement, "type has an invalid string escape")
                If String.IsNullOrEmpty(typeName) Then Throw New ExchangeWireException(ExchangeWireError.NoType, "no type")

                Dim env As New ExchangeEnvelope(typeName)
                Dim specs As ExchangeMemberSpec() = ExchangeEnvelopeTable.Find(typeName)
                If specs Is Nothing Then Return env

                For Each s As ExchangeMemberSpec In specs
                    Dim el As JsonElement = Nothing
                    If Not root.TryGetProperty(s.Name, el) Then
                        If s.Required Then Throw New ExchangeWireException(ExchangeWireError.Malformed, s.Name & " is required")
                        Continue For
                    End If
                    ReadMember(env, s, el)
                Next
                Return env
            Catch ex As InvalidOperationException
                Throw New ExchangeWireException(ExchangeWireError.Malformed, "invalid string escape")
            End Try
        End Using
    End Function

    Private Shared Function ReadString(el As JsonElement, message As String) As String
        Try
            Return If(el.GetString(), "")
        Catch ex As InvalidOperationException
            Throw New ExchangeWireException(ExchangeWireError.Malformed, message)
        End Try
    End Function

    Private Shared Sub ReadMember(env As ExchangeEnvelope, s As ExchangeMemberSpec, el As JsonElement)
        Select Case s.Kind
            Case ExchangeMemberKind.Text
                If el.ValueKind <> JsonValueKind.String Then Throw Bad(s)
                Dim v As String = ReadString(el, s.Name & " has the wrong shape")
                If s.Required AndAlso String.IsNullOrEmpty(v) Then Throw Bad(s)
                env.SetText(s.Name, v)
            Case ExchangeMemberKind.Number
                Dim n As Long
                If el.ValueKind <> JsonValueKind.Number OrElse Not el.TryGetInt64(n) Then Throw Bad(s)
                env.SetNumber(s.Name, n)
            Case ExchangeMemberKind.Flag
                If el.ValueKind <> JsonValueKind.True AndAlso el.ValueKind <> JsonValueKind.False Then Throw Bad(s)
                env.SetFlag(s.Name, el.GetBoolean())
            Case ExchangeMemberKind.TextList
                env.SetTextList(s.Name, ReadTextArray(el, s))
            Case ExchangeMemberKind.Record
                If el.ValueKind <> JsonValueKind.Object Then Throw Bad(s)
                env.SetRecord(s.Name, ExchangeJson.Compact(el.GetRawText()))
            Case ExchangeMemberKind.AnyRecord
                If el.ValueKind <> JsonValueKind.Object AndAlso el.ValueKind <> JsonValueKind.Array Then Throw Bad(s)
                env.SetRecord(s.Name, ExchangeJson.Compact(el.GetRawText()))
            Case ExchangeMemberKind.NullableRecord
                If el.ValueKind = JsonValueKind.Null Then
                    env.SetRecord(s.Name, "null")
                ElseIf el.ValueKind = JsonValueKind.Object Then
                    env.SetRecord(s.Name, ExchangeJson.Compact(el.GetRawText()))
                Else
                    Throw Bad(s)
                End If
            Case ExchangeMemberKind.RecordList
                env.SetRecords(s.Name, ReadRecordArray(el, s))
            Case ExchangeMemberKind.Upserts
                If el.ValueKind <> JsonValueKind.Object Then Throw Bad(s)
                Dim u As New ExchangeRecordSets()
                Dim part As JsonElement = Nothing
                If el.TryGetProperty("devices", part) Then u.Devices.AddRange(ReadRecordArray(part, s))
                If el.TryGetProperty("resources", part) Then u.Resources.AddRange(ReadRecordArray(part, s))
                If el.TryGetProperty("broadcasts", part) Then u.Broadcasts.AddRange(ReadRecordArray(part, s))
                If el.TryGetProperty("grants", part) Then u.Grants.AddRange(ReadRecordArray(part, s))
                env.SetUpserts(u)
            Case ExchangeMemberKind.Removals
                If el.ValueKind <> JsonValueKind.Object Then Throw Bad(s)
                Dim r As New ExchangeIdSets()
                Dim part As JsonElement = Nothing
                If el.TryGetProperty("deviceIds", part) Then r.DeviceIds.AddRange(ReadTextArray(part, s))
                If el.TryGetProperty("resourceIds", part) Then r.ResourceIds.AddRange(ReadTextArray(part, s))
                If el.TryGetProperty("broadcastIds", part) Then r.BroadcastIds.AddRange(ReadTextArray(part, s))
                If el.TryGetProperty("grantIds", part) Then r.GrantIds.AddRange(ReadTextArray(part, s))
                env.SetRemovals(r)
        End Select
    End Sub

    Private Shared Function Bad(s As ExchangeMemberSpec) As ExchangeWireException
        Return New ExchangeWireException(ExchangeWireError.Malformed, s.Name & " has the wrong shape")
    End Function

    Private Shared Function ReadTextArray(el As JsonElement, s As ExchangeMemberSpec) As List(Of String)
        If el.ValueKind <> JsonValueKind.Array Then Throw Bad(s)
        Dim list As New List(Of String)
        For Each item As JsonElement In el.EnumerateArray()
            If item.ValueKind <> JsonValueKind.String Then Throw Bad(s)
            list.Add(ReadString(item, s.Name & " has the wrong shape"))
        Next
        Return list
    End Function

    Private Shared Function ReadRecordArray(el As JsonElement, s As ExchangeMemberSpec) As List(Of String)
        If el.ValueKind <> JsonValueKind.Array Then Throw Bad(s)
        Dim list As New List(Of String)
        For Each item As JsonElement In el.EnumerateArray()
            If item.ValueKind <> JsonValueKind.Object Then Throw Bad(s)
            list.Add(ExchangeJson.Compact(item.GetRawText()))
        Next
        Return list
    End Function

End Class
#End If
