#If Not NETFRAMEWORK Or EXCHANGEKIT_CORE Then
Option Strict On

''' <summary>
''' The kind of message in the common diagnosis table (item CZ).
''' </summary>
Public Enum ConnectionDiagnosisKind
    Wire = 1
    Cast = 2
    Local = 3
    State = 4
    Result = 5
    Schedule = 6
    File = 7
End Enum

''' <summary>
''' Spec 232 / DEVICE-EXCHANGE 1.1 section 9 items CZ, DD, DR:
''' One row of the common connection message table.
''' </summary>
Public NotInheritable Class ConnectionDiagnosisMessage

    Public ReadOnly Property Code As String
    Public ReadOnly Property Kind As ConnectionDiagnosisKind
    Public ReadOnly Property StepValue As Nullable(Of ConnectionDiagnosisStep)
    Public ReadOnly Property IsWalked As Boolean

    Public Sub New(code As String, kind As ConnectionDiagnosisKind, stepValue As Nullable(Of ConnectionDiagnosisStep), isWalked As Boolean)
        Me.Code = If(code, String.Empty)
        Me.Kind = kind
        Me.StepValue = stepValue
        Me.IsWalked = isWalked
    End Sub

    Public Overrides Function ToString() As String
        Return Code
    End Function

End Class

''' <summary>
''' The canonical table of connection messages and mappings from wire/local failure codes.
''' </summary>
Public NotInheritable Class ConnectionDiagnosisMessages

    Private Sub New()
    End Sub

    Public Shared ReadOnly BadCredentials As New ConnectionDiagnosisMessage("bad-credentials", ConnectionDiagnosisKind.Wire, ConnectionDiagnosisStep.Credentials, False)
    Public Shared ReadOnly BadCredentialsCode As New ConnectionDiagnosisMessage("bad-credentials-code", ConnectionDiagnosisKind.Wire, ConnectionDiagnosisStep.Credentials, False)
    Public Shared ReadOnly DeviceRevoked As New ConnectionDiagnosisMessage("device-revoked", ConnectionDiagnosisKind.Wire, ConnectionDiagnosisStep.DeviceRemoved, False)
    Public Shared ReadOnly SignedOut As New ConnectionDiagnosisMessage("signed-out", ConnectionDiagnosisKind.Wire, ConnectionDiagnosisStep.Credentials, False)
    Public Shared ReadOnly VersionUnsupported As New ConnectionDiagnosisMessage("version-unsupported", ConnectionDiagnosisKind.Wire, ConnectionDiagnosisStep.Operator, False)
    Public Shared ReadOnly TlsRequired As New ConnectionDiagnosisMessage("tls-required", ConnectionDiagnosisKind.Wire, ConnectionDiagnosisStep.Operator, False)
    Public Shared ReadOnly IdCollision As New ConnectionDiagnosisMessage("id-collision", ConnectionDiagnosisKind.Wire, Nothing, False)
    Public Shared ReadOnly Capacity As New ConnectionDiagnosisMessage("capacity", ConnectionDiagnosisKind.Wire, ConnectionDiagnosisStep.Operator, False)
    Public Shared ReadOnly PortUnavailable As New ConnectionDiagnosisMessage("port-unavailable", ConnectionDiagnosisKind.Wire, ConnectionDiagnosisStep.Operator, False)
    Public Shared ReadOnly Unavailable As New ConnectionDiagnosisMessage("unavailable", ConnectionDiagnosisKind.Wire, ConnectionDiagnosisStep.PcAsleep, False)
    Public Shared ReadOnly RateLimited As New ConnectionDiagnosisMessage("rate-limited", ConnectionDiagnosisKind.Wire, ConnectionDiagnosisStep.SignInRate, False)
    Public Shared ReadOnly ProtectionUnsupported As New ConnectionDiagnosisMessage("protection-unsupported", ConnectionDiagnosisKind.Wire, Nothing, False)
    Public Shared ReadOnly InvitationInvalid As New ConnectionDiagnosisMessage("invitation-invalid", ConnectionDiagnosisKind.Wire, ConnectionDiagnosisStep.Invitation, False)
    Public Shared ReadOnly LoginTaken As New ConnectionDiagnosisMessage("login-taken", ConnectionDiagnosisKind.Wire, Nothing, False)
    Public Shared ReadOnly PasswordPolicy As New ConnectionDiagnosisMessage("password-policy", ConnectionDiagnosisKind.Wire, Nothing, False)
    Public Shared ReadOnly LimitReached As New ConnectionDiagnosisMessage("limit-reached", ConnectionDiagnosisKind.Wire, ConnectionDiagnosisStep.Operator, False)
    Public Shared ReadOnly LimitReachedClipboard As New ConnectionDiagnosisMessage("limit-reached-clipboard", ConnectionDiagnosisKind.Wire, Nothing, False)
    Public Shared ReadOnly NotPermitted As New ConnectionDiagnosisMessage("not-permitted", ConnectionDiagnosisKind.Wire, Nothing, False)
    ' contract-exception E-278-2 (L0278): the row is a native-surface wording of the web-binding sentence, kind wire, step `-`; held until
    ' PROPOSAL-2026-10-30-fmsw-native-remote-admin-client.md (ask 2) is decided. The wire reason is `admin-disabled` (an admin-auth refusal).
    Public Shared ReadOnly AdminDisabled As New ConnectionDiagnosisMessage("admin-disabled", ConnectionDiagnosisKind.Wire, Nothing, False)
    ' DEVICE-EXCHANGE 1.12 item EP (ticket L0296): the four reasons of the application settings standard.
    Public Shared ReadOnly NotFound As New ConnectionDiagnosisMessage("not-found", ConnectionDiagnosisKind.Wire, Nothing, False)
    Public Shared ReadOnly InvalidPayload As New ConnectionDiagnosisMessage("invalid-payload", ConnectionDiagnosisKind.Wire, Nothing, False)
    Public Shared ReadOnly AppIdMismatch As New ConnectionDiagnosisMessage("app-id-mismatch", ConnectionDiagnosisKind.Wire, ConnectionDiagnosisStep.Operator, False)
    Public Shared ReadOnly VersionIncompatible As New ConnectionDiagnosisMessage("version-incompatible", ConnectionDiagnosisKind.Wire, ConnectionDiagnosisStep.Operator, False)

    Public Shared ReadOnly Declined As New ConnectionDiagnosisMessage("declined", ConnectionDiagnosisKind.Cast, Nothing, False)
    Public Shared ReadOnly Timeout As New ConnectionDiagnosisMessage("timeout", ConnectionDiagnosisKind.Cast, Nothing, False)
    Public Shared ReadOnly Unsupported As New ConnectionDiagnosisMessage("unsupported", ConnectionDiagnosisKind.Cast, Nothing, False)

    ' DEVICE-EXCHANGE 1.15 item FU: the eight rows of schedule requests
    Public Shared ReadOnly ScheduleUnavailable As New ConnectionDiagnosisMessage("unavailable", ConnectionDiagnosisKind.Schedule, ConnectionDiagnosisStep.PcAsleep, False)
    Public Shared ReadOnly ScheduleNotPermitted As New ConnectionDiagnosisMessage("not-permitted", ConnectionDiagnosisKind.Schedule, Nothing, False)
    Public Shared ReadOnly ScheduleUnsupported As New ConnectionDiagnosisMessage("unsupported", ConnectionDiagnosisKind.Schedule, Nothing, False)
    Public Shared ReadOnly ScheduleDeclined As New ConnectionDiagnosisMessage("declined", ConnectionDiagnosisKind.Schedule, Nothing, False)
    Public Shared ReadOnly ScheduleInvalidPayload As New ConnectionDiagnosisMessage("invalid-payload", ConnectionDiagnosisKind.Schedule, Nothing, False)
    Public Shared ReadOnly ScheduleNotFound As New ConnectionDiagnosisMessage("not-found", ConnectionDiagnosisKind.Schedule, Nothing, False)
    Public Shared ReadOnly SchedulePinRequired As New ConnectionDiagnosisMessage("pin-required", ConnectionDiagnosisKind.Schedule, Nothing, False)
    Public Shared ReadOnly ScheduleTimeout As New ConnectionDiagnosisMessage("timeout", ConnectionDiagnosisKind.Schedule, Nothing, False)

    Public Shared ReadOnly UnreachableServer As New ConnectionDiagnosisMessage("unreachable-server", ConnectionDiagnosisKind.Local, ConnectionDiagnosisStep.PcAsleep, True)
    Public Shared ReadOnly UnreachableDevice As New ConnectionDiagnosisMessage("unreachable-device", ConnectionDiagnosisKind.Local, ConnectionDiagnosisStep.PcAsleep, True)
    Public Shared ReadOnly Unanswered As New ConnectionDiagnosisMessage("unanswered", ConnectionDiagnosisKind.Local, ConnectionDiagnosisStep.Operator, True)
    Public Shared ReadOnly TlsFailed As New ConnectionDiagnosisMessage("tls-failed", ConnectionDiagnosisKind.Local, ConnectionDiagnosisStep.DeviceClock, True)
    Public Shared ReadOnly CertificateChanged As New ConnectionDiagnosisMessage("certificate-changed", ConnectionDiagnosisKind.Local, ConnectionDiagnosisStep.Certificate, False)
    Public Shared ReadOnly CertificateNotNamed As New ConnectionDiagnosisMessage("certificate-not-named", ConnectionDiagnosisKind.Local, ConnectionDiagnosisStep.Invitation, False)
    Public Shared ReadOnly EmptyCredential As New ConnectionDiagnosisMessage("empty-credential", ConnectionDiagnosisKind.Local, Nothing, False)

    Public Shared ReadOnly ServerOffline As New ConnectionDiagnosisMessage("server-offline", ConnectionDiagnosisKind.State, ConnectionDiagnosisStep.PcAsleep, False)
    Public Shared ReadOnly ResourceLocked As New ConnectionDiagnosisMessage("resource-locked", ConnectionDiagnosisKind.State, Nothing, False)
    Public Shared ReadOnly ClipboardEmpty As New ConnectionDiagnosisMessage("clipboard-empty", ConnectionDiagnosisKind.Result, Nothing, False)

    ' Extended states (item DD & DR)
    Public Shared ReadOnly SharePaused As New ConnectionDiagnosisMessage("share-paused", ConnectionDiagnosisKind.State, Nothing, False)
    ' DEVICE-EXCHANGE 1.41 section 65 item IL (FMSWIN-0981): Kind: state row when another copy replaces this control stream (not a wire refusal reason).
    Public Shared ReadOnly SessionReplaced As New ConnectionDiagnosisMessage("session-replaced", ConnectionDiagnosisKind.State, Nothing, False)
    Public Shared ReadOnly E2eMissing As New ConnectionDiagnosisMessage("e2e-missing", ConnectionDiagnosisKind.State, Nothing, False)
    Public Shared ReadOnly NoOtherDevice As New ConnectionDiagnosisMessage("no-other-device", ConnectionDiagnosisKind.State, Nothing, False)
    ' DEVICE-EXCHANGE 1.12 item FB: a local state row, not a wire reason (7.10 does not change). It is shown only by a reader that holds
    ' a key and whose own listed record carries `e2eKey`, when the content cannot come from a source without one; a client that cannot
    ' tell which side lacks the key keeps `e2e-missing`. The words ask for no update (items DP and CK).
    Public Shared ReadOnly E2eMissingPeer As New ConnectionDiagnosisMessage("e2e-missing-peer", ConnectionDiagnosisKind.State, Nothing, False)
    Public Shared ReadOnly KeyChanged As New ConnectionDiagnosisMessage("key-changed", ConnectionDiagnosisKind.State, Nothing, False)
    Public Shared ReadOnly ServerNoE2e As New ConnectionDiagnosisMessage("server-no-e2e", ConnectionDiagnosisKind.State, ConnectionDiagnosisStep.Operator, False)
    Public Shared ReadOnly SealedFailed As New ConnectionDiagnosisMessage("sealed-failed", ConnectionDiagnosisKind.Local, Nothing, False)
    ' DEVICE-EXCHANGE 1.3 amendment of 2026-10-17: a higher FMSEXCH prefix or descriptor schema (connection string, .fmsexch file,
    ' LIVE-BROADCAST descriptor) is refused with this one local row - kind local, step `-`, no "update" demand. The wire reason
    ' `version-unsupported` keeps its own row above.
    Public Shared ReadOnly FormatUnsupported As New ConnectionDiagnosisMessage("format-unsupported", ConnectionDiagnosisKind.Local, Nothing, False)
    ' DEVICE-EXCHANGE 1.28 section 52 item HB (ticket FMSWIN-0520): a device enrolled after a sealed settings standard was saved
    ' has no entry in `box.keys` and cannot open it; kind local, step `-`.
    Public Shared ReadOnly SettingsNotAddressed As New ConnectionDiagnosisMessage("settings-not-addressed", ConnectionDiagnosisKind.Local, Nothing, False)

    ' DEVICE-EXCHANGE 1.36 item HY (FMSWIN-0801): Kind: file refusal rows
    Public Shared ReadOnly NoReceiverFile As New ConnectionDiagnosisMessage("no-receiver-file", ConnectionDiagnosisKind.File, Nothing, False)
    Public Shared ReadOnly LimitReachedFile As New ConnectionDiagnosisMessage("limit-reached-file", ConnectionDiagnosisKind.File, Nothing, False)
    Public Shared ReadOnly CapacityFile As New ConnectionDiagnosisMessage("capacity-file", ConnectionDiagnosisKind.File, Nothing, False)

    ' DEVICE-EXCHANGE 1.10 item DY (FMSWIN-1481): a tunnel `connect` by `broadcastId` for an ended broadcast.
    Public Shared ReadOnly Ended As New ConnectionDiagnosisMessage("ended", ConnectionDiagnosisKind.Wire, Nothing, False)

    ' Fallback generic refusal (DEVICE-EXCHANGE 7.10)
    Public Shared ReadOnly Refused As New ConnectionDiagnosisMessage("refused", ConnectionDiagnosisKind.Wire, ConnectionDiagnosisStep.Operator, False)

    Private Shared ReadOnly AllMessages As ConnectionDiagnosisMessage() = {
        BadCredentials, BadCredentialsCode, DeviceRevoked, SignedOut, VersionUnsupported,
        TlsRequired, IdCollision, Capacity, PortUnavailable, Unavailable, RateLimited,
        ProtectionUnsupported, InvitationInvalid, LoginTaken, PasswordPolicy, LimitReached,
        LimitReachedClipboard, NotPermitted, Declined, Timeout, Unsupported,
        UnreachableServer, UnreachableDevice, Unanswered, TlsFailed, CertificateChanged, CertificateNotNamed,
        EmptyCredential, ServerOffline, ResourceLocked, ClipboardEmpty,
        SharePaused, SessionReplaced, E2eMissing, NoOtherDevice, E2eMissingPeer, KeyChanged, ServerNoE2e, SealedFailed, FormatUnsupported, SettingsNotAddressed, AdminDisabled,
        NotFound, InvalidPayload, AppIdMismatch, VersionIncompatible, NoReceiverFile, LimitReachedFile, CapacityFile, Ended, Refused
    }

    Public Shared Function OfCode(code As String) As ConnectionDiagnosisMessage
        If String.IsNullOrWhiteSpace(code) Then Return Refused
        Dim normalized As String = code.Trim().ToLowerInvariant()
        For Each msg As ConnectionDiagnosisMessage In AllMessages
            If String.Equals(msg.Code, normalized, StringComparison.OrdinalIgnoreCase) Then
                Return msg
            End If
        Next
        Return Refused
    End Function

    ''' <summary>
    ''' Resolves wire refusal reason to message, taking oneTimeCode and clipboardSend contexts into account.
    ''' </summary>
    Public Shared Function OfWire(reason As String, Optional oneTimeCode As Boolean = False, Optional clipboardSend As Boolean = False) As ConnectionDiagnosisMessage
        If String.IsNullOrWhiteSpace(reason) Then Return Refused
        Dim r As String = reason.Trim().ToLowerInvariant()
        Select Case r
            Case "bad-credentials"
                Return If(oneTimeCode, BadCredentialsCode, BadCredentials)
            Case "device-revoked", "not-enrolled"
                Return DeviceRevoked
            Case "signed-out"
                Return SignedOut
            Case "version-unsupported"
                Return VersionUnsupported
            Case "tls-required"
                Return TlsRequired
            Case "id-collision"
                Return IdCollision
            Case "capacity"
                Return Capacity
            Case "port-unavailable"
                Return PortUnavailable
            Case "unavailable"
                Return Unavailable
            Case "rate-limited"
                Return RateLimited
            Case "protection-unsupported"
                Return ProtectionUnsupported
            Case "invitation-invalid"
                Return InvitationInvalid
            Case "login-taken"
                Return LoginTaken
            Case "password-policy"
                Return PasswordPolicy
            Case "limit-reached"
                Return If(clipboardSend, LimitReachedClipboard, LimitReached)
            Case "not-permitted"
                Return NotPermitted
            Case "admin-disabled"
                Return AdminDisabled
            Case "not-found"
                Return NotFound
            Case "invalid-payload"
                Return InvalidPayload
            Case "app-id-mismatch"
                Return AppIdMismatch
            Case "version-incompatible"
                Return VersionIncompatible
            Case "ended"
                Return Ended
            Case Else
                Return Refused
        End Select
    End Function

    Public Shared Function OfCast(reason As String) As ConnectionDiagnosisMessage
        If String.IsNullOrWhiteSpace(reason) Then Return Refused
        Select Case reason.Trim().ToLowerInvariant()
            Case "unavailable" : Return Unavailable
            Case "declined" : Return Declined
            Case "timeout" : Return Timeout
            Case "unsupported" : Return Unsupported
            Case Else : Return Refused
        End Select
    End Function

    Public Shared Function OfSchedule(reason As String) As ConnectionDiagnosisMessage
        If String.IsNullOrWhiteSpace(reason) Then Return Refused
        Select Case reason.Trim().ToLowerInvariant()
            Case "unavailable" : Return ScheduleUnavailable
            Case "not-permitted" : Return ScheduleNotPermitted
            Case "unsupported" : Return ScheduleUnsupported
            Case "declined" : Return ScheduleDeclined
            Case "invalid-payload" : Return ScheduleInvalidPayload
            Case "not-found" : Return ScheduleNotFound
            Case "pin-required" : Return SchedulePinRequired
            Case "timeout" : Return ScheduleTimeout
            Case Else : Return Refused
        End Select
    End Function

    Public Shared Function OfFile(reason As String) As ConnectionDiagnosisMessage
        If String.IsNullOrWhiteSpace(reason) Then Return Refused
        Select Case reason.Trim().ToLowerInvariant()
            Case "no-receiver" : Return NoReceiverFile
            Case "limit-reached" : Return LimitReachedFile
            Case "capacity" : Return CapacityFile
            Case "not-permitted" : Return NotPermitted
            Case Else : Return OfWire(reason)
        End Select
    End Function

    Friend Shared Function ForFileRefusal(refusal As ExchangeRefusal) As ConnectionDiagnosisMessage
        Select Case refusal
            Case ExchangeRefusal.NoReceiver : Return NoReceiverFile
            Case ExchangeRefusal.LimitReached : Return LimitReachedFile
            Case ExchangeRefusal.Capacity : Return CapacityFile
            Case ExchangeRefusal.NotPermitted : Return NotPermitted
            Case Else : Return OfWire(ExchangeRefusals.WireName(refusal))
        End Select
    End Function

End Class
#End If
