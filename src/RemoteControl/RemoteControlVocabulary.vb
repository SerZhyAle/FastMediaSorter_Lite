#If Not NETFRAMEWORK Or EXCHANGEKIT_CORE Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Globalization

' REMOTE-CONTROL 0.6, target role (ticket FMSWIN-0373, phase P3): the closed vocabulary of the decision core.
'
' Everything in src\RemoteControl is PURE: no registry, no DPAPI, no file or network I/O, no clock of its own (every
' judgement takes `now`), no UI string and no Localization key. The two programs that listen (the viewer and the Share
' Manager) bind it to their control stream, their verb tables and their windows; this folder cannot drift between them
' because it is one set of files linked into both (whole-file "#If Not NETFRAMEWORK", like src\Exchange).
'
' This file holds the numbers and tokens that more than one file reads, so a status or an exit code is spelled once.

''' <summary>The bounds of the contract, rule by rule.</summary>
Public Module RemoteControlLimits

    ''' <summary>Rule 5: a clear payload is at most 65536 bytes of UTF-8.</summary>
    Public Const PayloadMaxBytes As Integer = 65536

    ''' <summary>Rule 5: ttlSeconds is an integer from 10 to 600, default 120.</summary>
    Public Const TtlMinSeconds As Integer = 10
    Public Const TtlMaxSeconds As Integer = 600
    Public Const TtlDefaultSeconds As Integer = 120

    ''' <summary>Rule 12: the clock difference two devices of one person are allowed.</summary>
    Public Const ClockSkewSeconds As Integer = 300

    ''' <summary>Rule 10: under ask the person has 60 seconds, then the answer is declined.</summary>
    Public Const ConsentWindowSeconds As Integer = 60

    ''' <summary>Rule 22 (0.11): a power verb that passed the grants and the consent opens a cancellable countdown of
    ''' 15 seconds on the target before it runs; the countdown is the last 15 seconds of a --delay-seconds wait.</summary>
    Public Const PowerCountdownSeconds As Integer = 15

    ''' <summary>Rule 22 (0.11): --delay-seconds lengthens the wait before a power action, 0 to 600.</summary>
    Public Const DelaySecondsMin As Integer = 0
    Public Const DelaySecondsMax As Integer = 600

    ''' <summary>Rule 12: the ring is bounded; a full ring answers busy and never drops a live entry.</summary>
    Public Const DefaultRingCapacity As Integer = 1024

    ''' <summary>Rule 11: the log keeps a bounded number of lines.</summary>
    Public Const DefaultLogCapacity As Integer = 500

    ''' <summary>A verb name is a manifest name; longer text is not one.</summary>
    Public Const MaxVerbLength As Integer = 128

    ''' <summary>The one-sentence message of an answer (rule 5) stays short; it is for the log.</summary>
    Public Const MaxMessageLength As Integer = 512

End Module

''' <summary>The target access mode (REMOTE-CONTROL 0.29 rule 32, P1-P2): local-only, never remote, imported, or server-driven.</summary>
Public Enum RemoteControlAccessMode
    ''' <summary>Existing rule 8-10 switch, per-command grants, and consent prompts.</summary>
    Strict = 0
    ''' <summary>Verified DEVICE-EXCHANGE 1.43 circle members receive always across all 6 risk classes.</summary>
    Personal = 1
End Enum

Public Module RemoteControlAccessModes

    Public Const StrictToken As String = "strict"
    Public Const PersonalToken As String = "personal"

    Public Function Token(mode As RemoteControlAccessMode) As String
        Return If(mode = RemoteControlAccessMode.Personal, PersonalToken, StrictToken)
    End Function

    ''' <summary>Ordinal exact parse; fails closed to <see cref="RemoteControlAccessMode.Strict"/>.</summary>
    Public Function TryParse(token As String, ByRef mode As RemoteControlAccessMode) As Boolean
        If String.Equals(token, PersonalToken, StringComparison.Ordinal) Then
            mode = RemoteControlAccessMode.Personal
            Return True
        End If
        If String.Equals(token, StrictToken, StringComparison.Ordinal) Then
            mode = RemoteControlAccessMode.Strict
            Return True
        End If
        mode = RemoteControlAccessMode.Strict
        Return False
    End Function

End Module

''' <summary>The risk classes rule 9 grants per controller: the four classes of APP-COMMANDS rule 13, then the fifth
''' class `device-power` this contract adds after `leaves-machine` (0.11 rule 21) and the sixth class `runs-code` after
''' it (0.12 rule 27, FMSWIN-0630).</summary>
Public Enum RemoteControlRisk
    Safe = 0
    ReadsUserData = 1
    WritesUserData = 2
    LeavesMachine = 3
    DevicePower = 4
    RunsCode = 5
End Enum

''' <summary>How a granted class is confirmed (rule 10).</summary>
Public Enum RemoteControlConsent
    ''' <summary>The person confirms on the target, within 60 seconds.</summary>
    Ask = 0
    ''' <summary>The person chose that this controller runs verbs of this class unconfirmed.</summary>
    Always = 1
End Enum

''' <summary>The three-way access level of a single remote command (REMOTE-CONTROL 0.19 rule 9).</summary>
Public Enum RemoteControlGrantLevel
    NoAccess = 0
    Ask = 1
    Always = 2
End Enum

''' <summary>The manifest member remote.confirm (rule 7).</summary>
Public Enum RemoteControlConfirm
    ''' <summary>The grants and the consent of rules 9 and 10 decide.</summary>
    Grant = 0
    ''' <summary>Every request is confirmed by the person on the target's own screen, whatever the grants say.</summary>
    Device = 1
End Enum

Public Module RemoteControlGrantLevels

    Public Function Token(level As RemoteControlGrantLevel) As String
        Select Case level
            Case RemoteControlGrantLevel.Ask : Return "ask"
            Case RemoteControlGrantLevel.Always : Return "always"
            Case Else : Return "no-access"
        End Select
    End Function

    Public Function TryParse(token As String, ByRef level As RemoteControlGrantLevel) As Boolean
        Select Case token
            Case "no-access"
                level = RemoteControlGrantLevel.NoAccess
                Return True
            Case "ask"
                level = RemoteControlGrantLevel.Ask
                Return True
            Case "always"
                level = RemoteControlGrantLevel.Always
                Return True
            Case Else
                Return False
        End Select
    End Function

    ''' <summary>Rule 9: a verb marked confirm: device offers only no-access and ask.</summary>
    Public Function ClampFor(confirm As RemoteControlConfirm, level As RemoteControlGrantLevel) As RemoteControlGrantLevel
        If confirm = RemoteControlConfirm.Device AndAlso level = RemoteControlGrantLevel.Always Then Return RemoteControlGrantLevel.Ask
        Return level
    End Function

End Module

''' <summary>Rule 9 (0.19): the four base verbs share one level and stand as one row (`row-basics`).</summary>
Public Module RemoteControlBaseVerbs

    Public ReadOnly Names As IReadOnlyList(Of String) = New List(Of String)({"commands", "version", "status", "exchange status"}).AsReadOnly()

    Public Function IsBaseVerb(verb As String) As Boolean
        If String.IsNullOrEmpty(verb) Then Return False
        For Each candidate As String In Names
            If String.Equals(candidate, verb, StringComparison.Ordinal) Then Return True
        Next
        Return False
    End Function

End Module

''' <summary>The five statuses of APP-COMMANDS (rule 5 of the contract: answer.status).</summary>
Public Enum RemoteControlStatus
    Done = 0
    Accepted = 1
    Refused = 2
    Busy = 3
    Failed = 4
End Enum

Public Module RemoteControlRisks

    Public ReadOnly All As IReadOnlyList(Of RemoteControlRisk) = New List(Of RemoteControlRisk)(
        {RemoteControlRisk.Safe, RemoteControlRisk.ReadsUserData, RemoteControlRisk.WritesUserData, RemoteControlRisk.LeavesMachine,
         RemoteControlRisk.DevicePower, RemoteControlRisk.RunsCode}).AsReadOnly()

    ''' <summary>The manifest token of a class (APP-COMMANDS rule 13; rule 21 adds `device-power`, rule 27 `runs-code`).</summary>
    Public Function Token(risk As RemoteControlRisk) As String
        Select Case risk
            Case RemoteControlRisk.Safe : Return "safe"
            Case RemoteControlRisk.ReadsUserData : Return "reads-user-data"
            Case RemoteControlRisk.WritesUserData : Return "writes-user-data"
            Case RemoteControlRisk.LeavesMachine : Return "leaves-machine"
            Case RemoteControlRisk.DevicePower : Return "device-power"
            Case RemoteControlRisk.RunsCode : Return "runs-code"
            Case Else : Return "unknown"
        End Select
    End Function

    Public Function TryParse(token As String, ByRef risk As RemoteControlRisk) As Boolean
        For Each candidate As RemoteControlRisk In All
            If String.Equals(RemoteControlRisks.Token(candidate), token, StringComparison.Ordinal) Then
                risk = candidate
                Return True
            End If
        Next
        Return False
    End Function

    ''' <summary>Rule 10: always for safe, ask for every other class.</summary>
    Public Function DefaultConsent(risk As RemoteControlRisk) As RemoteControlConsent
        Return If(risk = RemoteControlRisk.Safe, RemoteControlConsent.Always, RemoteControlConsent.Ask)
    End Function

    ''' <summary>Rule 14 (0.12 extends it): the classes a controller asks its own person about before the request
    ''' leaves - <c>writes-user-data</c>, <c>leaves-machine</c>, <c>device-power</c> and <c>runs-code</c> - with the
    ''' class name in the <c>send-title</c> question (WINDOW.md C2). A <c>safe</c> or <c>reads-user-data</c> verb sends
    ''' at once. The one place both programs' controller pages read (FMSWIN-0630).</summary>
    Public Function AsksBeforeSend(risk As RemoteControlRisk) As Boolean
        Return risk <> RemoteControlRisk.Safe AndAlso risk <> RemoteControlRisk.ReadsUserData
    End Function

End Module

Public Module RemoteControlStatuses

    Public Function Token(status As RemoteControlStatus) As String
        Select Case status
            Case RemoteControlStatus.Done : Return "done"
            Case RemoteControlStatus.Accepted : Return "accepted"
            Case RemoteControlStatus.Refused : Return "refused"
            Case RemoteControlStatus.Busy : Return "busy"
            Case Else : Return "failed"
        End Select
    End Function

    Public Function TryParse(token As String, ByRef status As RemoteControlStatus) As Boolean
        For Each candidate As RemoteControlStatus In {RemoteControlStatus.Done, RemoteControlStatus.Accepted, RemoteControlStatus.Refused, RemoteControlStatus.Busy, RemoteControlStatus.Failed}
            If String.Equals(RemoteControlStatuses.Token(candidate), token, StringComparison.Ordinal) Then
                status = candidate
                Return True
            End If
        Next
        Return False
    End Function

End Module

''' <summary>
''' The refusals the target itself gives, inside the box (rule 13), as ONE closed set. Each carries the status and
''' exit code of APP-COMMANDS rules 11 and 12: not-permitted is refused/12, declined refused/16, power-cancelled refused/16
''' (rule 22: a person at the device stopped it, the declined pair), expired refused/2, unknown-verb, bad-argument and
''' too-large refused/10, schema refused/2, busy busy/11. The three clear reasons of the server (not-permitted,
''' unavailable, unsupported) and the controller's own timeout are not the target's and are not here.
''' </summary>
Public NotInheritable Class RemoteControlRefusal

    Public ReadOnly Property Token As String
    Public ReadOnly Property Status As RemoteControlStatus
    Public ReadOnly Property ExitCode As Integer

    ''' <summary>One English sentence for the log (rule 5: message); a controller shows the words of its own table.</summary>
    Public ReadOnly Property Message As String

    Private Sub New(token As String, status As RemoteControlStatus, exitCode As Integer, message As String)
        Me.Token = token
        Me.Status = status
        Me.ExitCode = exitCode
        Me.Message = message
    End Sub

    ''' <summary>The switch is off, the controller is not ticked, or the class is not granted (rules 8 and 9).</summary>
    Public Shared ReadOnly NotPermitted As New RemoteControlRefusal("not-permitted", RemoteControlStatus.Refused, 12, "This device does not accept that request from this controller.")

    ''' <summary>The person did not accept within 60 seconds, or declined (rule 10).</summary>
    Public Shared ReadOnly Declined As New RemoteControlRefusal("declined", RemoteControlStatus.Refused, 16, "The person on this device did not confirm the request.")

    ''' <summary>The time check of rule 12.</summary>
    Public Shared ReadOnly Expired As New RemoteControlRefusal("expired", RemoteControlStatus.Refused, 2, "The request is outside its time window.")

    ''' <summary>Not in the manifest, or in it but not remote (rule 13), so a controller cannot list hidden verbs.</summary>
    Public Shared ReadOnly UnknownVerb As New RemoteControlRefusal("unknown-verb", RemoteControlStatus.Refused, 10, "This device has no such remote verb.")

    ''' <summary>An unknown, missing or ill-typed member (rule 5; section 3: an unknown member is never ignored).</summary>
    Public Shared ReadOnly BadArgument As New RemoteControlRefusal("bad-argument", RemoteControlStatus.Refused, 10, "The request is malformed or names an option the verb does not have.")

    ''' <summary>The clear payload is over 65536 bytes (APP-COMMANDS rule 12).</summary>
    Public Shared ReadOnly TooLarge As New RemoteControlRefusal("too-large", RemoteControlStatus.Refused, 10, "The request is larger than this device reads.")

    ''' <summary>The payload's v is above 1 (section 3).</summary>
    Public Shared ReadOnly Schema As New RemoteControlRefusal("schema", RemoteControlStatus.Refused, 2, "The request uses a newer payload version than this device reads.")

    ''' <summary>The ring is full (rule 12), or the verb is still running.</summary>
    Public Shared ReadOnly Busy As New RemoteControlRefusal("busy", RemoteControlStatus.Busy, 11, "This device cannot take the request now.")

    ''' <summary>Rule 22 (0.11): a person present at the device stopped a granted power action - the countdown's Cancel,
    ''' a `device power-cancel` request, or local input. The answer is refused and nothing ran.</summary>
    Public Shared ReadOnly PowerCancelled As New RemoteControlRefusal("power-cancelled", RemoteControlStatus.Refused, 16, "The person on this device stopped the power action.")

    Public Shared ReadOnly All As IReadOnlyList(Of RemoteControlRefusal) = New List(Of RemoteControlRefusal)(
        {NotPermitted, Declined, Expired, UnknownVerb, BadArgument, TooLarge, Schema, Busy, PowerCancelled}).AsReadOnly()

    Public Shared Function FromToken(token As String) As RemoteControlRefusal
        For Each candidate As RemoteControlRefusal In All
            If String.Equals(candidate.Token, token, StringComparison.Ordinal) Then Return candidate
        Next
        Return Nothing
    End Function

    Public Overrides Function ToString() As String
        Return Token
    End Function

End Class

''' <summary>The time rules of rule 12, pure on the target's own clock.</summary>
Public Module RemoteControlTime

    ''' <summary>The moment a handled request leaves the ring and from which the time check refuses it anyway:
    ''' issuedAt + ttlSeconds + 300 seconds. Saturates at the largest representable moment.</summary>
    Public Function KeepUntil(issuedAt As DateTimeOffset, ttlSeconds As Integer) As DateTimeOffset
        Dim ticks As Long = issuedAt.UtcTicks + (CLng(ttlSeconds) + CLng(RemoteControlLimits.ClockSkewSeconds)) * TimeSpan.TicksPerSecond
        If ticks > DateTimeOffset.MaxValue.UtcTicks OrElse ticks < 0L Then Return DateTimeOffset.MaxValue
        Return New DateTimeOffset(ticks, TimeSpan.Zero)
    End Function

    ''' <summary>Rule 12: expired when issuedAt + ttl + 300 s is earlier than the target's clock, or when issuedAt is
    ''' more than 300 s ahead of it.</summary>
    Public Function IsExpired(issuedAt As DateTimeOffset, ttlSeconds As Integer, now As DateTimeOffset) As Boolean
        If KeepUntil(issuedAt, ttlSeconds) < now Then Return True
        Return issuedAt - now > TimeSpan.FromSeconds(RemoteControlLimits.ClockSkewSeconds)
    End Function

    ''' <summary>Rule 10: the person may accept up to 60 seconds after the prompt was shown.</summary>
    Public Function ConsentWindowOpen(shownAt As DateTimeOffset, now As DateTimeOffset) As Boolean
        Return now - shownAt <= TimeSpan.FromSeconds(RemoteControlLimits.ConsentWindowSeconds)
    End Function

    ''' <summary>The fixed instant format of the ring file and the settings file (always UTC).</summary>
    Public Function Format(moment As DateTimeOffset) As String
        Return moment.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'", CultureInfo.InvariantCulture)
    End Function

    Public Function TryParse(text As String, ByRef moment As DateTimeOffset) As Boolean
        If text Is Nothing Then Return False
        Return DateTimeOffset.TryParseExact(text, InstantFormats, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal Or DateTimeStyles.AdjustToUniversal, moment)
    End Function

    ''' <summary>RFC 3339 in UTC: a Z suffix or a zero offset, with or without a fraction of a second.</summary>
    Private ReadOnly InstantFormats As String() = {
        "yyyy-MM-dd'T'HH:mm:ss'Z'",
        "yyyy-MM-dd'T'HH:mm:ss.FFFFFFF'Z'",
        "yyyy-MM-dd'T'HH:mm:ss+00:00",
        "yyyy-MM-dd'T'HH:mm:ss.FFFFFFF+00:00",
        "yyyy-MM-dd'T'HH:mm:ss-00:00",
        "yyyy-MM-dd'T'HH:mm:ss.FFFFFFF-00:00"}

End Module

''' <summary>REMOTE-CONTROL 0.38 rule 38: the three direct peer-to-peer SFTP copy verb names.</summary>
Public Module RemoteControlPeerCopyVerbs

    Public Const Start As String = "share peer-copy-start"
    Public Const Status As String = "share peer-copy-status"
    Public Const Cancel As String = "share peer-copy-cancel"

    Public ReadOnly All As IReadOnlyList(Of String) = New List(Of String)({Start, Status, Cancel}).AsReadOnly()

    Public Function IsPeerCopyVerb(verb As String) As Boolean
        If String.IsNullOrEmpty(verb) Then Return False
        For Each candidate As String In All
            If String.Equals(candidate, verb, StringComparison.Ordinal) Then Return True
        Next
        Return False
    End Function

End Module

''' <summary>REMOTE-CONTROL 0.38 rule 38 / DEVICE-EXCHANGE 1.54 item JU: structured kebab-case peer-copy reason tokens.
''' Kept separate from <see cref="RemoteControlRefusal.All"/> so the 9 protocol-level target refusals stay unchanged.</summary>
Public Module RemoteControlPeerCopyReasons

    Public Const DirectUnreachable As String = "direct-unreachable"
    Public Const HostKeyMismatch As String = "host-key-mismatch"
    Public Const PinRequired As String = "pin-required"
    Public Const ProtectionUnsupported As String = "protection-unsupported"
    Public Const ResourceNotFound As String = "resource-not-found"
    Public Const SourceNotFound As String = "source-not-found"
    Public Const SourceDenied As String = "source-denied"
    Public Const DestinationDenied As String = "destination-denied"
    Public Const DiskFull As String = "disk-full"
    Public Const PeerDisconnected As String = "peer-disconnected"
    Public Const ControllerTimeout As String = "controller-timeout"
    Public Const CopyFailed As String = "copy-failed"
    Public Const NotFound As String = "not-found"

    Public ReadOnly All As IReadOnlyList(Of String) = New List(Of String)({
        DirectUnreachable,
        HostKeyMismatch,
        PinRequired,
        ProtectionUnsupported,
        ResourceNotFound,
        SourceNotFound,
        SourceDenied,
        DestinationDenied,
        DiskFull,
        PeerDisconnected,
        ControllerTimeout,
        CopyFailed,
        NotFound
    }).AsReadOnly()

    Public Function IsKnown(token As String) As Boolean
        If String.IsNullOrEmpty(token) Then Return False
        For Each candidate As String In All
            If String.Equals(candidate, token, StringComparison.Ordinal) Then Return True
        Next
        Return False
    End Function

End Module
#End If
