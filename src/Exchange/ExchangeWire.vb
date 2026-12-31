#If Not NETFRAMEWORK Or EXCHANGEKIT_CORE Then
Option Strict On

Imports System.Security.Cryptography
Imports System.Text

' Ticket 180 T-1, the client library of the device exchange (contract DEVICE-EXCHANGE, read at 0.17).
'
' This file holds the numbers and names of the wire in ONE place. Nothing else in the library spells a
' frame limit, a reason, a role or a feature: a changed owner decision costs an edit here. The Go module
' (exchange-server/internal/wire) is the other implementation; the two are held to the same generated
' vectors (ExchangeVectorReplayTests), never to each other's source.
'
' No user-facing text lives in src/Exchange: the library is linked into the viewer and the Share Manager,
' and the words belong to the program that shows them (the localization coverage tests scan these files).

''' <summary>The numbers of the wire (DEVICE-EXCHANGE 7.1, 6, 7.6 and item T of section 15).</summary>
Friend NotInheritable Class ExchangeWire

    Private Sub New()
    End Sub

    ''' <summary>The integer every envelope carries (7.1).</summary>
    Public Const SchemaVersion As Integer = 2

    ''' <summary>The most JSON a frame may carry until the stream is authenticated, in both directions: every
    ''' frame up to and including <c>welcome</c> or <c>enrolled</c>, and every frame of a stream that never
    ''' authenticates (15 item T).</summary>
    Public Const MaxFramePreAuth As Integer = 16 * 1024

    ''' <summary>The most JSON a frame may carry after <c>welcome</c> or <c>enrolled</c>, in both directions
    ''' (15 item T, the owner's answer of 2026-10-07: no paging).</summary>
    Public Const MaxFrameAuthenticated As Integer = 256 * 1024

    ''' <summary>The most one record (a device, a resource, a broadcast, a receiver block) may hold (6).</summary>
    Public Const MaxRecordBytes As Integer = 16 * 1024

    ''' <summary>A relay chunk's length field counts the flag byte plus the payload and is at most 1 MiB (15 item U).</summary>
    Public Const MaxChunkLengthField As Integer = 1048576

    ''' <summary>What this client proposes for the keepalive (7.3); the server clamps it to 10..120 and echoes it.</summary>
    Public Const ProposedKeepaliveSeconds As Integer = 30

    ''' <summary>Three missed intervals are a dead stream (7.3).</summary>
    Public Const KeepaliveWindowIntervals As Integer = 3

    ''' <summary>The id form: 16 random bytes, base64url without padding (2).</summary>
    Public Const IdLength As Integer = 22

    ''' <summary>The token form: 32 random bytes, base64url without padding (5.2).</summary>
    Public Const TokenLength As Integer = 43

    ' --- the product ids of 6.1 ---
    Public Const ProductWindows As String = "fms-windows"

    ' --- the roles of 6.1 and item CE ---
    Public Const RoleResourceProducer As String = "resource-producer"
    Public Const RoleResourceConsumer As String = "resource-consumer"
    Public Const RoleBroadcaster As String = "broadcaster"
    Public Const RoleReceiver As String = "receiver"
    ''' <summary>Item BV (section 22) and item CE: a device that sends or receives clipboard values; `fms-windows` declares it
    ''' (<see cref="ExchangeRoles.Compute"/>). The server does not refuse a clipboard envelope for a missing role: the role tells the
    ''' account's other devices which of them take part.</summary>
    Public Const RoleClipboard As String = "clipboard"
    ''' <summary>DEVICE-EXCHANGE 1.20 item GI (ticket FMSWIN-0389): a device that receives sealed ticket packets declares it at `enroll`.
    ''' The Share Manager declares it only while receiving is switched on and the inbox folder exists
    ''' (<see cref="IExchangeTicketRoleFacts"/>). An entry enrolled before the role existed is never a receiver.</summary>
    Public Const RoleTicketInbox As String = "ticket-inbox"
    ''' <summary>DEVICE-EXCHANGE 1.36 item HT (FMSWIN-0801): a device that receives targeted sealed file transfers declares it at `enroll`.</summary>
    Public Const RoleFileInbox As String = "file-inbox"

    ' --- the features of `welcome` (7.2) ---
    Public Const FeatureDirectory As String = "directory"
    Public Const FeatureTunnel As String = "tunnel"
    Public Const FeatureRelay As String = "relay"
    ''' <summary>DEVICE-EXCHANGE 1.58 item KA: the server reports active relay listener counts via `broadcast-listeners`.</summary>
    Public Const FeatureRelayListenerCount As String = "relay-listener-count"
    Public Const FeatureCast As String = "cast"
    Public Const FeaturePairing As String = "pairing"
    ''' <summary>Item BV: the server holds one clipboard value per `member` account (section 22).</summary>
    Public Const FeatureClipboard As String = "clipboard"
    ''' <summary>Item GI: the server implements the ticket frames of item GK. A client uses them only beside `sealed` (item DP).</summary>
    Public Const FeatureTickets As String = "tickets"
    ''' <summary>Item HT: the server implements targeted sealed file transfers. Listed only beside `sealed`.</summary>
    Public Const FeatureFiles As String = "files"
    ''' <summary>DEVICE-EXCHANGE 1.45 item JC: the server supports segment-aligned `file-get` offset resume. Listed only beside `files` and `sealed`.</summary>
    Public Const FeatureFileResume As String = "file-resume"

    ' --- targeted sealed file transfer constants (DEVICE-EXCHANGE 1.36 items HT-HV, FMSWIN-0801) ---
    Public Const DefaultFileBytes As Long = 536870912L
    Public Const DefaultFilesPerAccount As Integer = 64
    Public Const DefaultFileBytesPerAccount As Long = 2147483648L
    Public Const FileStageStored As String = "stored"
    Public Const FileStageDelivered As String = "delivered"
    Public Const FileStageCancelled As String = "cancelled"
    Public Const MaxFileStateIds As Integer = 64
    Public Const MaxFileTransferFiles As Integer = 100
    Public Const MaxFileBoxBytes As Integer = 96 * 1024
    Public Const MaxFileBoxPayloadBytes As Integer = 65536
    ''' <summary>Ticket L0296, DEVICE-EXCHANGE 1.12 item EO: the server keeps application settings standards.</summary>
    Public Const FeatureSettings As String = "settings"
    ''' <summary>Ticket FMSWIN-0520, DEVICE-EXCHANGE 1.28 item HA: the server keeps formatVersion 2 sealed settings standards (always alongside `settings` and `sealed`).</summary>
    Public Const FeatureSettingsSealed As String = "settings-sealed"
    ''' <summary>DEVICE-EXCHANGE 1.15 item FQ: the server forwards sealed `schedule-request` and `schedule-result` frames (always alongside `sealed`).</summary>
    Public Const FeatureSchedule As String = "schedule"
    ''' <summary>DEVICE-EXCHANGE 1.15 item FQ: device capability for answering remote schedule requests.</summary>
    Public Const CapabilitySchedule As String = "schedule-v1"
    ''' <summary>DEVICE-EXCHANGE 1.15 item FR: maximum clear UTF-8 payload size of a remote schedule box.</summary>
    Public Const MaxSchedulePayloadBytes As Integer = 65536
    ''' <summary>DEVICE-EXCHANGE 1.15 item FQ: default requester wait timeout in seconds.</summary>
    Public Const ScheduleRequesterTimeoutSeconds As Integer = 90

    ' --- personal access circle (DEVICE-EXCHANGE 1.43 section 67 items IS-IY) ---
    Public Const FeatureCircle As String = "circle"
    Public Const CapabilityCircle As String = "circle-v1"
    Public Const DefaultCircleBoxesPerAccount As Integer = 32
    Public Const DefaultCircleBytesPerAccount As Long = 4194304L
    Public Const MaxCircleRecordBytes As Integer = 256
    Public Const MaxCircleBoxBytes As Integer = 98304
    Public Const MaxCircleClearBytes As Integer = 65536
    Public Const MaxCircleSecretRecipients As Integer = 40
    Public Const CircleBoxKindJoin As String = "join"
    Public Const CircleBoxKindSecret As String = "secret"
    Public Const CircleSasAbortMismatch As String = "mismatch"
    Public Const CircleSasAbortDeclined As String = "declined"
    Public Const CircleSasAbortExpired As String = "expired"

    ' --- presence (6.1) ---
    Public Const PresenceOnline As String = "online"
    Public Const PresenceOffline As String = "offline"
    ''' <summary>Item DC: the one value of `offlineReason` in v1, a platform limit paused the device's sharing.</summary>
    Public Const OfflineReasonTimeLimit As String = "time-limit"

    ' --- the schemes of a broadcast tunnel (7.5) ---
    Public Const SchemeHttp As String = "http"
    Public Const SchemeRtsp As String = "rtsp"

    ''' <summary>The one resource kind of v1 (6.2).</summary>
    Public Const KindSftpShare As String = "sftp-share"

End Class

''' <summary>The twenty-one reasons of 7.10 (the complete list of `refused.reason`, item BR, plus the four of 1.12 item EP). An unknown value is <see cref="Unknown"/>,
''' shown as a generic refusal. The numbers are not a wire value: the wire spelling is <see cref="ExchangeRefusals.WireName"/>.</summary>
Friend Enum ExchangeRefusal
    Unknown = 0
    BadCredentials = 1
    DeviceRevoked = 2
    VersionUnsupported = 3
    TlsRequired = 4
    IdCollision = 5
    Capacity = 6
    PortUnavailable = 7
    Unavailable = 8
    RateLimited = 9
    ProtectionUnsupported = 10
    ''' <summary>Item BW: a `clipboard-put` from a `guest` account.</summary>
    NotPermitted = 11
    ''' <summary>Item BW and BZ: a `clipboard-put` whose `size` is above the account's `clipboardBytes`.</summary>
    LimitReached = 12
    ''' <summary>Item AQ: a `register` whose one-time invitation or shared invitation password the server does not accept.</summary>
    InvitationInvalid = 13
    ''' <summary>Item AQ: a `register` whose login already exists.</summary>
    LoginTaken = 14
    ''' <summary>Items AQ and AT: a password outside the policy of 1.2, on `register` or `password-change`.</summary>
    PasswordPolicy = 15
    ''' <summary>Item AT: a `hello` whose token died with a password change or a reset.</summary>
    SignedOut = 16
    ''' <summary>Remote administration (L0278 / DEVICE-EXCHANGE admin channel): the answer to an `admin-auth` when administration is
    ''' switched off on the server. Appended as 17; the names array below is index-addressed, so it is append-only.</summary>
    AdminDisabled = 17
    ''' <summary>Ticket L0296, item EP: a `settings_get_standard` for a pair with no standard.</summary>
    NotFound = 18
    ''' <summary>Item EP: a `settingsPayload` that is not one object of the shape of item EO, or above 65536 bytes.</summary>
    InvalidPayload = 19
    ''' <summary>Item EP: an `appId` that is not the one the device's `product` maps to (item EN).</summary>
    AppIdMismatch = 20
    ''' <summary>Item EP: a `formatVersion` the server does not implement.</summary>
    VersionIncompatible = 21
    ''' <summary>Ticket L0336 / DEVICE-EXCHANGE 1.10 item DY: a tunnel `connect` by `broadcastId` for an ended broadcast.</summary>
    Ended = 22
    ''' <summary>DEVICE-EXCHANGE 1.21 / 1.36: target device did not declare the inbox role or holds no key.</summary>
    NoReceiver = 23
    ''' <summary>DEVICE-EXCHANGE 1.21 / 1.36: transfer id already used or held for a different sender/target.</summary>
    Duplicate = 24
End Enum

Friend NotInheritable Class ExchangeRefusals

    Private Sub New()
    End Sub

    Private Shared ReadOnly Names As String() = {
        "", "bad-credentials", "device-revoked", "version-unsupported", "tls-required",
        "id-collision", "capacity", "port-unavailable", "unavailable", "rate-limited", "protection-unsupported",
        "not-permitted", "limit-reached", "invitation-invalid", "login-taken", "password-policy", "signed-out",
        "admin-disabled", "not-found", "invalid-payload", "app-id-mismatch", "version-incompatible",
        "ended", "no-receiver", "duplicate"}

    ''' <summary>The enum of a wire reason; <see cref="ExchangeRefusal.Unknown"/> for anything else.</summary>
    Public Shared Function Parse(reason As String) As ExchangeRefusal
        If String.IsNullOrEmpty(reason) Then Return ExchangeRefusal.Unknown
        For i As Integer = 1 To Names.Length - 1
            If String.Equals(Names(i), reason, StringComparison.Ordinal) Then Return CType(i, ExchangeRefusal)
        Next
        Return ExchangeRefusal.Unknown
    End Function

    ''' <summary>The wire spelling of a known reason ("" for Unknown).</summary>
    Public Shared Function WireName(refusal As ExchangeRefusal) As String
        Dim i As Integer = CInt(refusal)
        If i < 0 OrElse i >= Names.Length Then Return ""
        Return Names(i)
    End Function

    ''' <summary>Every known reason, in the order of the contract.</summary>
    Public Shared Function All() As ExchangeRefusal()
        Return {ExchangeRefusal.BadCredentials, ExchangeRefusal.DeviceRevoked, ExchangeRefusal.VersionUnsupported,
                ExchangeRefusal.TlsRequired, ExchangeRefusal.IdCollision, ExchangeRefusal.Capacity,
                ExchangeRefusal.PortUnavailable, ExchangeRefusal.Unavailable, ExchangeRefusal.RateLimited, ExchangeRefusal.ProtectionUnsupported,
                ExchangeRefusal.NotPermitted, ExchangeRefusal.LimitReached, ExchangeRefusal.InvitationInvalid,
                ExchangeRefusal.LoginTaken, ExchangeRefusal.PasswordPolicy, ExchangeRefusal.SignedOut,
                ExchangeRefusal.AdminDisabled, ExchangeRefusal.NotFound, ExchangeRefusal.InvalidPayload,
                ExchangeRefusal.AppIdMismatch, ExchangeRefusal.VersionIncompatible,
                ExchangeRefusal.Ended, ExchangeRefusal.NoReceiver, ExchangeRefusal.Duplicate}
    End Function

End Class

''' <summary>The id and token forms (DEVICE-EXCHANGE 2, 5.2) and the one way an id is written to a log
''' (7.9: the first 8 hex characters of its SHA-256).</summary>
Friend NotInheritable Class ExchangeIds

    Private Sub New()
    End Sub

    Private Shared Function Base64Url(bytes As Byte()) As String
        Return Convert.ToBase64String(bytes).TrimEnd("="c).Replace("+"c, "-"c).Replace("/"c, "_"c)
    End Function

    ''' <summary>16 random bytes from the system generator in the id form.</summary>
    Public Shared Function NewId() As String
        Dim b(15) As Byte
        ExchangeCompat.FillRandom(b)
        Return Base64Url(b)
    End Function

    ''' <summary>True for exactly 22 characters of base64url that decode to 16 bytes.</summary>
    Public Shared Function IsValidId(s As String) As Boolean
        Return Decodes(s, ExchangeWire.IdLength, 16)
    End Function

    ''' <summary>True for exactly 43 characters of base64url that decode to 32 bytes.</summary>
    Public Shared Function IsValidToken(s As String) As Boolean
        Return Decodes(s, ExchangeWire.TokenLength, 32)
    End Function

    Private Shared Function Decodes(s As String, length As Integer, bytes As Integer) As Boolean
        If s Is Nothing OrElse s.Length <> length Then Return False
        For Each c As Char In s
            Dim ok As Boolean = (c >= "A"c AndAlso c <= "Z"c) OrElse (c >= "a"c AndAlso c <= "z"c) OrElse
                                (c >= "0"c AndAlso c <= "9"c) OrElse c = "-"c OrElse c = "_"c
            If Not ok Then Return False
        Next
        ' The last character carries only the bits that fill the byte count; a non-canonical tail is not an id.
        Dim padded As String = s.Replace("-"c, "+"c).Replace("_"c, "/"c) & If(length Mod 4 = 2, "==", If(length Mod 4 = 3, "=", ""))
        Try
            Dim raw As Byte() = Convert.FromBase64String(padded)
            Return raw.Length = bytes AndAlso String.Equals(Base64Url(raw), s, StringComparison.Ordinal)
        Catch ex As FormatException
            Return False
        End Try
    End Function

    ''' <summary>The only form in which an id, a token's owner or a code may appear in a log: the first
    ''' 8 hex characters of the SHA-256 of its text.</summary>
    Public Shared Function ForLog(value As String) As String
        If String.IsNullOrEmpty(value) Then Return "-"
        Dim h As Byte() = ExchangeCompat.Sha256(Encoding.UTF8.GetBytes(value))
        Return ExchangeCompat.ToHexString(h, 0, 4).ToLowerInvariant()
    End Function

End Class
#End If
