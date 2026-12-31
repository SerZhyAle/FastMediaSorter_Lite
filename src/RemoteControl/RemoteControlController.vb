#If Not NETFRAMEWORK Or EXCHANGEKIT_CORE Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.IO
Imports System.Text
Imports System.Text.Json
Imports System.Threading
Imports System.Threading.Tasks

' FMSWIN-0625 P5. REMOTE-CONTROL 0.11 rules 13, 14, 22 and 24 to 25, the CONTROLLER side: the pure core of a program that
' asks another device of the account to run one remote verb. The target role of FMSWIN-0373 lives in this folder beside it;
' the two halves share the payload (RemoteControlRequestParser here, RemoteControlRequestJson below), the answer
' (RemoteControlAnswer) and the vocabulary (RemoteControlVocabulary), and nothing else.
'
' Everything in src\RemoteControl is PURE: no registry, no DPAPI, no file or network I/O, no clock of its own (every
' judgement takes `now`), no UI string and no Localization key. The transports that seal and carry the request live in
' src\Exchange (the server control stream, ExchangeCommandController.vb) and beside the Drive writer of P4
' (ExchangeDriveCommandController.vb); they implement IRemoteCommandCarrier and this file never knows which one answered.
'
'   - C1 (rule 14): the devices of the account that declare `command-v1`, each with the transport that reaches it -
'     `transport-server` when both parties hold an exchange server, else `transport-via-gd` when both hold the Drive
'     channel (rule 25). A device that declares the capability but holds no e2e key is LISTED and never asked (item GD:
'     the controller shows it e2e-missing and seals nothing to it).
'   - C2 (rule 14): the remote `commands` answer, cached per deviceId + cliVersion, parsed into the verbs a person may
'     send with their args as fields; one verb is sent with typed arguments and the wait of rules 13/22/24.
'   - C3: the controller's own record of what it sent, newest first, in the line shape of T5 (WINDOW.md section 4); the
'     outcome token `timeout` is the controller's alone (WINDOW.md section 6, "The outcome words").
'   - Refusals are shown with the rows of DEVICE-EXCHANGE 1.18 item GE (rule 13): the three clear reasons of the server,
'     the target's sealed not-permitted, declined and expired, and the controller's own timeout - never the answer's
'     `message`. A token of APP-COMMANDS rule 12 or a verb's own answer has no row yet (item GE): it is shown with the
'     generic refusal and the answer's status (RemoteControlRefusalRow.None here; the window words it).

''' <summary>The transport that reaches one device (WINDOW.md C1): the exchange server when both parties hold one, else
''' Google Drive when both hold the Drive channel (REMOTE-CONTROL 0.11 rules 23 to 25).</summary>
Public Enum RemoteControlTransportKind
    ''' <summary>`transport-server`: both parties hold an exchange server.</summary>
    Server = 0
    ''' <summary>`transport-via-gd`: both parties hold the Drive channel and no server carries the request.</summary>
    Drive = 1
End Enum

''' <summary>The facts of one device of the account as a directory lists it (the server's or the Drive record's), the raw
''' input of <see cref="RemoteControlControllerDevices.List"/>. Carries no sentence and no decision.</summary>
Public NotInheritable Class RemoteControlTargetFact

    Public ReadOnly Property DeviceId As String
    Public ReadOnly Property DeviceName As String

    ''' <summary>The program's own name (item CX, the record's `product`), "" when the record carries none.</summary>
    Public ReadOnly Property ProgramName As String

    ''' <summary>Presence from 7.3: online now, or offline since <see cref="LastSeen"/> (an RFC 3339 text; "" when unknown).</summary>
    Public ReadOnly Property IsOnline As Boolean
    Public ReadOnly Property LastSeen As String

    ''' <summary>The device declares `command-v1` (REMOTE-CONTROL rule 1): only such a device is listed (rule 14).</summary>
    Public ReadOnly Property TakesCommands As Boolean

    ''' <summary>The `kem` of the record's `e2eKey` (items DF/HI): "" when the device holds no key - it is listed and never asked.</summary>
    Public ReadOnly Property Kem As String

    Public Sub New(deviceId As String, deviceName As String, programName As String, isOnline As Boolean, lastSeen As String,
                   takesCommands As Boolean, kem As String)
        Me.DeviceId = If(deviceId, String.Empty)
        Me.DeviceName = If(deviceName, String.Empty)
        Me.ProgramName = If(programName, String.Empty)
        Me.IsOnline = isOnline
        Me.LastSeen = If(lastSeen, String.Empty)
        Me.TakesCommands = takesCommands
        Me.Kem = If(kem, String.Empty)
    End Sub

    Public Overrides Function ToString() As String
        Return NameOf(RemoteControlTargetFact)
    End Function

End Class

''' <summary>One row of C1: a device of the account the controller can ask (rule 14). A device that declares `command-v1`
''' but holds no key has <see cref="CanSeal"/> False (e2e-missing, item GD) and is never asked.</summary>
Public NotInheritable Class RemoteControlTargetDevice

    Public ReadOnly Property DeviceId As String
    Public ReadOnly Property DeviceName As String
    Public ReadOnly Property ProgramName As String
    Public ReadOnly Property Transport As RemoteControlTransportKind
    Public ReadOnly Property IsOnline As Boolean
    Public ReadOnly Property LastSeen As String

    ''' <summary>The `kem` the controller seals the request box to ("" when the device holds no key).</summary>
    Public ReadOnly Property Kem As String

    ''' <summary>False when the device declares `command-v1` but holds no e2e key: it is shown e2e-missing and never asked (item GD).</summary>
    Public ReadOnly Property CanSeal As Boolean

    Public Sub New(deviceId As String, deviceName As String, programName As String, transport As RemoteControlTransportKind,
                   isOnline As Boolean, lastSeen As String, kem As String)
        Me.DeviceId = If(deviceId, String.Empty)
        Me.DeviceName = If(deviceName, String.Empty)
        Me.ProgramName = If(programName, String.Empty)
        Me.Transport = transport
        Me.IsOnline = isOnline
        Me.LastSeen = If(lastSeen, String.Empty)
        Me.Kem = If(kem, String.Empty)
        Me.CanSeal = Kem.Length > 0
    End Sub

    Public Overrides Function ToString() As String
        Return NameOf(RemoteControlTargetDevice)
    End Function

End Class

''' <summary>The listing of C1 (rules 14 and 25): the devices of the account that declare `command-v1`, with the transport
''' that reaches each one.</summary>
Public Module RemoteControlControllerDevices

    ''' <summary>The C1 rows: every device that declares `command-v1`, the server's directory first (a device both directories
    ''' list is reached over the server - `transport-server` when both parties hold one, rule 25), then the devices only the
    ''' Drive directory lists (`transport-via-gd`). A device without a key stays listed with <see cref="RemoteControlTargetDevice.CanSeal"/>
    ''' False. Order: the server's order, then the Drive-only devices in the Drive order; the caller sorts for the window as it likes.</summary>
    ''' <param name="server">The server directory's facts; Nothing (the viewer holds no Drive channel) lists the Drive devices alone.</param>
    ''' <param name="drive">The Drive directory's facts (item HI); Nothing lists the server's devices alone.</param>
    Public Function List(server As IEnumerable(Of RemoteControlTargetFact), drive As IEnumerable(Of RemoteControlTargetFact)) As IReadOnlyList(Of RemoteControlTargetDevice)
        Dim result As New List(Of RemoteControlTargetDevice)()
        Dim seen As New HashSet(Of String)(StringComparer.Ordinal)
        If server IsNot Nothing Then
            For Each fact As RemoteControlTargetFact In server
                If fact Is Nothing OrElse Not fact.TakesCommands OrElse Not seen.Add(fact.DeviceId) Then Continue For
                result.Add(New RemoteControlTargetDevice(fact.DeviceId, fact.DeviceName, fact.ProgramName, RemoteControlTransportKind.Server, fact.IsOnline, fact.LastSeen, fact.Kem))
            Next
        End If
        If drive IsNot Nothing Then
            For Each fact As RemoteControlTargetFact In drive
                If fact Is Nothing OrElse Not fact.TakesCommands OrElse Not seen.Add(fact.DeviceId) Then Continue For
                result.Add(New RemoteControlTargetDevice(fact.DeviceId, fact.DeviceName, fact.ProgramName, RemoteControlTransportKind.Drive, fact.IsOnline, fact.LastSeen, fact.Kem))
            Next
        End If
        Return result.AsReadOnly()
    End Function

End Module

''' <summary>The wait budgets of rules 13, 22 and 24: how long a controller waits for the answer of one verb before its own
''' `timeout` verdict (failed, exit 2 - the outcome is not proven, never done).</summary>
Public Module RemoteControlWaits

    ''' <summary>Rule 13: a verb's own timeoutMs default, 30 seconds.</summary>
    Public Const DefaultVerbTimeoutMs As Integer = 30000

    ''' <summary>Rule 13: a verb's own timeoutMs bound, 600 seconds.</summary>
    Public Const MaxVerbTimeoutMs As Integer = 600000

    Private Const ServerConsentSeconds As Integer = 60
    Private Const ServerMarginSeconds As Integer = 30
    Private Const DriveMarginSeconds As Integer = 900

    ''' <summary>Rule 22: the inclusive effective wait of a power verb, max(15, delaySeconds) - the countdown is its last
    ''' 15 seconds (the same bound RemotePowerCountdown.RunAt applies on the target).</summary>
    Public Function EffectiveWaitSeconds(delaySeconds As Integer) As Integer
        Dim bounded As Integer = Math.Max(RemoteControlLimits.DelaySecondsMin, Math.Min(RemoteControlLimits.DelaySecondsMax, delaySeconds))
        Return Math.Max(RemoteControlLimits.PowerCountdownSeconds, bounded)
    End Function

    ''' <summary>Rule 13 over the exchange server: an ordinary verb waits its timeoutMs (default 30 s, at most 600 s) plus
    ''' 60 seconds of possible confirmation; a `device-power` verb waits effectiveWait plus 60 seconds of possible consent
    ''' plus 30 seconds of execution/observation margin (rule 22: at most 690 seconds).</summary>
    Public Function ServerWaitMs(verbTimeoutMs As Integer, isPower As Boolean, effectiveWaitSeconds As Integer) As Integer
        If isPower Then
            Dim wait As Integer = RemoteControlWaits.EffectiveWaitSeconds(effectiveWaitSeconds) + ServerConsentSeconds + ServerMarginSeconds
            Return Math.Min(wait, 690) * 1000
        End If
        Dim timeout As Integer = If(verbTimeoutMs <= 0, DefaultVerbTimeoutMs, Math.Min(verbTimeoutMs, MaxVerbTimeoutMs))
        Return timeout + ServerConsentSeconds * 1000
    End Function

    ''' <summary>Rule 24 over Google Drive: the request's ttlSeconds plus 900 seconds of the two polling delays, plus the
    ''' effectiveWait of rule 22 for a `device-power` verb.</summary>
    Public Function DriveWaitMs(ttlSeconds As Integer, isPower As Boolean, effectiveWaitSeconds As Integer) As Integer
        Dim ttl As Integer = If(ttlSeconds <= 0, RemoteControlLimits.TtlDefaultSeconds, Math.Min(ttlSeconds, RemoteControlLimits.TtlMaxSeconds))
        Dim wait As Integer = ttl + DriveMarginSeconds
        If isPower Then wait += RemoteControlWaits.EffectiveWaitSeconds(effectiveWaitSeconds)
        Return wait * 1000
    End Function

    ''' <summary>The wait of one ask by its transport (rules 13 and 24).</summary>
    Public Function WaitMs(transport As RemoteControlTransportKind, verbTimeoutMs As Integer, ttlSeconds As Integer,
                           isPower As Boolean, effectiveWaitSeconds As Integer) As Integer
        If transport = RemoteControlTransportKind.Drive Then Return DriveWaitMs(ttlSeconds, isPower, effectiveWaitSeconds)
        Return ServerWaitMs(verbTimeoutMs, isPower, effectiveWaitSeconds)
    End Function

End Module

''' <summary>The refusal rows a controller shows (rule 13, DEVICE-EXCHANGE 1.18 item GE): one per reason of the carrier -
''' the three clear ones of the server, the target's sealed not-permitted, declined and expired, and the controller's own
''' timeout. A clear `not-permitted` (a guest account) is the existing guest row of item CZ, not item GE's sealed one.
''' <see cref="None"/> is every other answer: a token of APP-COMMANDS rule 12 or a verb's own, shown with the generic
''' refusal of 7.10 and the answer's status - and still never the answer's `message` (item GE).</summary>
Public Enum RemoteControlRefusalRow
    ''' <summary>No row: the generic refusal and the answer's status (a token of APP-COMMANDS rule 12 or the verb's own answer).</summary>
    None = 0
    Unavailable = 1
    Unsupported = 2

    ''' <summary>The server's clear `not-permitted`: a guest account - item CZ's guest row, not item GE's sealed one.</summary>
    GuestNotPermitted = 3

    ''' <summary>The target's sealed `not-permitted` (the switch is off, the controller is not ticked or the class is not granted).</summary>
    NotPermitted = 4
    Declined = 5
    Expired = 6

    ''' <summary>The controller's own verdict (rules 13 and 22): no answer within the wait budget - failed, exit 2.</summary>
    Timeout = 7
End Enum

Public Module RemoteControlRefusalRows

    ''' <summary>Rule 13, the reasons the server sends in clear (no box): `unavailable`, `unsupported`, `not-permitted` (a
    ''' guest). Any other clear reason is <see cref="RemoteControlRefusalRow.None"/>: shown with the generic refusal of 7.10.</summary>
    Public Function RowOfClear(reason As String) As RemoteControlRefusalRow
        Select Case If(reason, String.Empty)
            Case "unavailable" : Return RemoteControlRefusalRow.Unavailable
            Case "unsupported" : Return RemoteControlRefusalRow.Unsupported
            Case "not-permitted" : Return RemoteControlRefusalRow.GuestNotPermitted
            Case Else : Return RemoteControlRefusalRow.None
        End Select
    End Function

    ''' <summary>Rule 13, the reasons inside the opened box: the target's `not-permitted`, `declined` and `expired` carry
    ''' item GE's rows. The controller's own `timeout` verdict (failed/2, reason `timeout`) carries the timeout row. Any
    ''' other reason - a token of APP-COMMANDS rule 12 or the verb's own answer - is <see cref="RemoteControlRefusalRow.None"/>:
    ''' the generic refusal of 7.10 with the answer's status, never the `message` (item GE).</summary>
    Public Function RowOfAnswer(answer As RemoteControlAnswer) As RemoteControlRefusalRow
        If answer Is Nothing Then Return RemoteControlRefusalRow.None
        If String.Equals(answer.Reason, "timeout", StringComparison.Ordinal) AndAlso answer.Status = RemoteControlStatus.Failed Then
            Return RemoteControlRefusalRow.Timeout
        End If
        Select Case If(answer.Reason, String.Empty)
            Case "not-permitted" : Return RemoteControlRefusalRow.NotPermitted
            Case "declined" : Return RemoteControlRefusalRow.Declined
            Case "expired" : Return RemoteControlRefusalRow.Expired
            Case Else : Return RemoteControlRefusalRow.None
        End Select
    End Function

End Module

''' <summary>The controller's own timeout verdict (rules 13 and 22): failed, exit 2, reason `timeout` - the outcome is not
''' proven, never done, also when the connection closed during a power action without a command-result.</summary>
Public NotInheritable Class RemoteControlTimeoutAnswer

    Private Sub New()
    End Sub

    Public Const Reason As String = "timeout"

    Public Shared Function Create() As RemoteControlAnswer
        Return RemoteControlAnswer.Create(RemoteControlStatus.Failed, 2, Reason, Nothing, Nothing)
    End Function

End Class

''' <summary>The C3 record (WINDOW.md section 4): what the controller sent, in the line shape of T5 with the target's
''' `deviceName` in place of the controller's - `{time} {deviceName} - {verb summary}: {outcome}`. The outcome token is
''' WINDOW.md's "The outcome words" table; `timeout` is the controller's alone.</summary>
Public NotInheritable Class RemoteControlSentCommand

    Public ReadOnly Property Time As DateTimeOffset
    Public ReadOnly Property TargetDeviceId As String
    Public ReadOnly Property TargetDeviceName As String
    Public ReadOnly Property Verb As String

    ''' <summary>One of WINDOW.md's outcome tokens (the window words it through ExternalControlWords.OutcomeWord).</summary>
    Public ReadOnly Property OutcomeToken As String

    ''' <summary>True when the controller's own wait budget passed with no answer (the `timeout` outcome, C3 only).</summary>
    Public ReadOnly Property TimedOut As Boolean

    ''' <summary>The pressed answer of a `device ask` (rule 30), shown in place of the outcome word; empty otherwise.</summary>
    Public ReadOnly Property Detail As String

    Private Sub New(time As DateTimeOffset, targetDeviceId As String, targetDeviceName As String, verb As String, outcomeToken As String,
                    timedOut As Boolean, Optional detail As String = Nothing)
        Me.Detail = If(detail, String.Empty)
        Me.Time = time
        Me.TargetDeviceId = If(targetDeviceId, String.Empty)
        Me.TargetDeviceName = If(targetDeviceName, String.Empty)
        Me.Verb = If(verb, String.Empty)
        Me.OutcomeToken = If(outcomeToken, String.Empty)
        Me.TimedOut = timedOut
    End Sub

    ''' <summary>The record of one answer that arrived: the outcome token of WINDOW.md's table - a refusal reason that has
    ''' a word (not-permitted, declined, expired, unknown-verb, bad-argument, power-cancelled), else the word of the answer's
    ''' status (the table has no word for the status refused, so it reads not-permitted).</summary>
    Public Shared Function OfAnswer(time As DateTimeOffset, targetDeviceId As String, targetDeviceName As String, verb As String,
                                    answer As RemoteControlAnswer, Optional detail As String = Nothing) As RemoteControlSentCommand
        Return New RemoteControlSentCommand(time, targetDeviceId, targetDeviceName, verb, TokenOf(answer), False, detail)
    End Function

    ''' <summary>The record of a wait that passed with no answer: the controller's own `timeout` (C3 only).</summary>
    Public Shared Function OfTimeout(time As DateTimeOffset, targetDeviceId As String, targetDeviceName As String, verb As String) As RemoteControlSentCommand
        Return New RemoteControlSentCommand(time, targetDeviceId, targetDeviceName, verb, "timeout", True)
    End Function

    ''' <summary>WINDOW.md section 6, "The outcome words": done, accepted, busy, failed, the refusal reasons that have words
    ''' (not-permitted, declined, expired, unknown-verb, bad-argument, power-cancelled), the controller's timeout - any other
    ''' APP-COMMANDS reason is shown with the word of its answer's status.</summary>
    Public Shared Function TokenOf(answer As RemoteControlAnswer) As String
        If answer Is Nothing Then Return "failed"
        ' rule 30's two outcomes have words of their own (WINDOW.md section 6)
        If String.Equals(answer.Reason, "no-reply", StringComparison.Ordinal) OrElse
           String.Equals(answer.Reason, "ask-withdrawn", StringComparison.Ordinal) Then Return answer.Reason
        If answer.Status = RemoteControlStatus.Refused Then
            Select Case If(answer.Reason, String.Empty)
                Case "not-permitted", "declined", "expired", "unknown-verb", "bad-argument", "power-cancelled" : Return answer.Reason
                Case Else : Return "not-permitted"
            End Select
        End If
        Return RemoteControlStatuses.Token(answer.Status)
    End Function

    Public Overrides Function ToString() As String
        Return NameOf(RemoteControlSentCommand)
    End Function

End Class

''' <summary>One argument of an offered remote verb (REMOTE-CONTROL 0.20 rule 7): name, kind, required flag, optional
''' localized <c>title</c>, enum <c>values</c>, and stringified default.</summary>
Public NotInheritable Class RemoteControlOfferedArg

    Public ReadOnly Property Name As String
    Public ReadOnly Property Kind As String
    Public ReadOnly Property Required As Boolean
    Public ReadOnly Property Title As String
    Public ReadOnly Property Values As IReadOnlyList(Of String)
    Public ReadOnly Property DefaultValue As String
    ''' <summary>REMOTE-CONTROL 0.38 rule 7 / APP-COMMANDS 0.17 item AQ: element kind for <c>Kind = "array"</c> (for example <c>"string"</c>); empty for scalar arguments.</summary>
    Public ReadOnly Property ItemKind As String

    Public Sub New(name As String, Optional kind As String = "string", Optional required As Boolean = False,
                   Optional title As String = Nothing, Optional values As IEnumerable(Of String) = Nothing,
                   Optional defaultValue As String = Nothing)
        Me.New(name, kind, required, title, values, defaultValue, Nothing)
    End Sub

    Public Sub New(name As String, kind As String, required As Boolean, title As String,
                   values As IEnumerable(Of String), defaultValue As String, itemKind As String)
        Me.Name = If(name, String.Empty)
        Me.Kind = If(String.IsNullOrEmpty(kind), "string", kind)
        Me.Required = required
        Me.Title = If(title, String.Empty)
        Dim list As New List(Of String)()
        If values IsNot Nothing Then
            For Each v As String In values
                If Not String.IsNullOrEmpty(v) Then list.Add(v)
            Next
        End If
        Me.Values = list.AsReadOnly()
        Me.DefaultValue = If(defaultValue, String.Empty)
        Me.ItemKind = If(itemKind, String.Empty)
    End Sub

    Public Overrides Function ToString() As String
        Return Name
    End Function

End Class

''' <summary>One verb of the chosen device as its remote `commands` answer lists it (rule 14, C2): the manifest summary with
''' the class and the confirm of rule 7, the args as fields, optional localized <see cref="RemoteTitle"/>, live
''' <see cref="RemoteAccess"/>, and the verb's own timeoutMs for the wait of rule 13.</summary>
Public NotInheritable Class RemoteControlOfferedVerb

    Public ReadOnly Property Name As String
    Public ReadOnly Property Summary As String
    Public ReadOnly Property Risk As RemoteControlRisk
    Public ReadOnly Property Confirm As RemoteControlConfirm

    ''' <summary>The option names of the entry's args[]: what C2 shows as fields (the local-only options are already cut by
    ''' the target's remote manifest, RemoteVerbCatalogue.RemoteEntry).</summary>
    Public ReadOnly Property ArgNames As IReadOnlyList(Of String)

    ''' <summary>Full argument descriptors parsed from <c>args[]</c> (REMOTE-CONTROL 0.20).</summary>
    Public ReadOnly Property Args As IReadOnlyList(Of RemoteControlOfferedArg)

    ''' <summary>The manifest entry's timeoutMs, for the wait of rule 13 (0 reads the default of 30 seconds).</summary>
    Public ReadOnly Property TimeoutMs As Integer

    ''' <summary>REMOTE-CONTROL 0.17 rules 7 and 22: <c>by-itself</c> or <c>after-sign-in</c> on <c>device restart</c>, empty when omitted.</summary>
    Public ReadOnly Property RemoteReturns As String

    ''' <summary>REMOTE-CONTROL 0.20 rule 7: optional localized short caption from <c>remote.title</c>, empty when omitted.</summary>
    Public ReadOnly Property RemoteTitle As String

    ''' <summary>REMOTE-CONTROL 0.20 rule 7: live controller access (<c>no-access</c>, <c>ask</c>, <c>always</c>), empty when omitted.</summary>
    Public ReadOnly Property RemoteAccess As String

    ''' <summary>True unless <see cref="RemoteAccess"/> is <c>no-access</c> (targets omitting <c>remote.access</c> show every verb usable).</summary>
    Public ReadOnly Property IsAllowedHere As Boolean
        Get
            Return Not String.Equals(RemoteAccess, "no-access", StringComparison.Ordinal)
        End Get
    End Property

    Public Sub New(name As String, summary As String, risk As RemoteControlRisk, confirm As RemoteControlConfirm,
                   argNames As IEnumerable(Of String), timeoutMs As Integer, Optional remoteReturns As String = Nothing,
                   Optional args As IEnumerable(Of RemoteControlOfferedArg) = Nothing,
                   Optional remoteTitle As String = Nothing, Optional remoteAccess As String = Nothing)
        Me.Name = If(name, String.Empty)
        Me.Summary = If(summary, String.Empty)
        Me.Risk = risk
        Me.Confirm = confirm
        Dim names As New List(Of String)()
        Dim argList As New List(Of RemoteControlOfferedArg)()
        If args IsNot Nothing Then
            For Each a As RemoteControlOfferedArg In args
                If a Is Nothing OrElse a.Name.Length = 0 Then Continue For
                argList.Add(a)
                names.Add(a.Name)
            Next
        ElseIf argNames IsNot Nothing Then
            For Each n As String In argNames
                If String.IsNullOrEmpty(n) Then Continue For
                names.Add(n)
                argList.Add(New RemoteControlOfferedArg(n))
            Next
        End If
        Me.ArgNames = names.AsReadOnly()
        Me.Args = argList.AsReadOnly()
        Me.TimeoutMs = timeoutMs
        Me.RemoteReturns = If(remoteReturns, String.Empty)
        Me.RemoteTitle = If(remoteTitle, String.Empty)
        Me.RemoteAccess = If(remoteAccess, String.Empty)
    End Sub

    Public Overrides Function ToString() As String
        Return Name
    End Function

End Class

''' <summary>The parsed remote `commands` answer of one device (rule 14): the manifest the target sent - only the entries
''' that carry `remote`, the target already cut them (RemoteVerbCatalogue.CommandsAnswer) - with its cliVersion, the key
''' the answer is cached under. Nothing for a text that is not that shape.</summary>
Public NotInheritable Class RemoteControlOfferedManifest

    Public ReadOnly Property CliVersion As String
    Public ReadOnly Property Product As String
    Public ReadOnly Property Verbs As IReadOnlyList(Of RemoteControlOfferedVerb)
    Public ReadOnly Property SupportsLang As Boolean

    Private Sub New(cliVersion As String, product As String, verbs As IReadOnlyList(Of RemoteControlOfferedVerb))
        Me.CliVersion = If(cliVersion, String.Empty)
        Me.Product = If(product, String.Empty)
        Me.Verbs = verbs
        Dim hasLang As Boolean = False
        If verbs IsNot Nothing Then
            For Each v As RemoteControlOfferedVerb In verbs
                If v IsNot Nothing AndAlso String.Equals(v.Name, "commands", StringComparison.Ordinal) Then
                    For Each argName As String In v.ArgNames
                        If String.Equals(argName, "lang", StringComparison.Ordinal) Then
                            hasLang = True
                            Exit For
                        End If
                    Next
                    Exit For
                End If
            Next
        End If
        Me.SupportsLang = hasLang
    End Sub

    ''' <summary>The data member of a `commands` answer: one JSON object with `cliVersion` and `commands` (the manifest shape
    ''' of APP-COMMANDS, the remote view of RemoteVerbCatalogue.RemoteManifest). An entry without `remote` is kept as it
    ''' comes - the target lists only remote entries, and a reader that does not know the member ignores it. Nothing for any
    ''' other shape; a bad entry is skipped, never guessed at.</summary>
    Public Shared Function Parse(dataJson As String) As RemoteControlOfferedManifest
        If String.IsNullOrWhiteSpace(dataJson) Then Return Nothing
        Try
            Using doc As JsonDocument = JsonDocument.Parse(dataJson)
                Dim root As JsonElement = doc.RootElement
                If root.ValueKind <> JsonValueKind.Object Then Return Nothing
                Dim cliVersion As String = TextOf(root, "cliVersion")
                Dim product As String = TextOf(root, "product")
                Dim commands As JsonElement = Nothing
                If Not root.TryGetProperty("commands", commands) OrElse commands.ValueKind <> JsonValueKind.Array Then Return Nothing
                Dim verbs As New List(Of RemoteControlOfferedVerb)()
                For Each entry As JsonElement In commands.EnumerateArray()
                    Dim verb As RemoteControlOfferedVerb = ParseVerb(entry)
                    If verb IsNot Nothing Then verbs.Add(verb)
                Next
                If verbs.Count = 0 Then Return Nothing
                Return New RemoteControlOfferedManifest(cliVersion, product, verbs.AsReadOnly())
            End Using
        Catch ex As JsonException
            Return Nothing
        End Try
    End Function

    Private Shared Function ParseVerb(entry As JsonElement) As RemoteControlOfferedVerb
        If entry.ValueKind <> JsonValueKind.Object Then Return Nothing
        Dim name As String = TextOf(entry, "name")
        If name.Length = 0 Then Return Nothing
        Dim risk As RemoteControlRisk
        If Not RemoteControlRisks.TryParse(TextOf(entry, "risk"), risk) Then risk = RemoteControlRisk.Safe
        Dim confirm As RemoteControlConfirm = RemoteControlConfirm.Device
        Dim remoteReturns As String = String.Empty
        Dim remoteTitle As String = String.Empty
        Dim remoteAccess As String = String.Empty
        Dim remote As JsonElement = Nothing
        If entry.TryGetProperty("remote", remote) AndAlso remote.ValueKind = JsonValueKind.Object Then
            ' rule 7: `grant` (the target's grants decide) or `device` (the person confirms on the target). An unknown value
            ' reads as `device`: the safer display, and the target decides anyway.
            If String.Equals(TextOf(remote, "confirm"), "grant", StringComparison.Ordinal) Then confirm = RemoteControlConfirm.Grant
            remoteReturns = TextOf(remote, "returns")
            remoteTitle = TextOf(remote, "title")
            Dim rawAccess As String = TextOf(remote, "access")
            If String.Equals(rawAccess, "no-access", StringComparison.Ordinal) OrElse
               String.Equals(rawAccess, "ask", StringComparison.Ordinal) OrElse
               String.Equals(rawAccess, "always", StringComparison.Ordinal) Then
                remoteAccess = rawAccess
            End If
        End If
        Dim timeout As Integer = 0
        Dim timeoutElement As JsonElement = Nothing
        If entry.TryGetProperty("timeoutMs", timeoutElement) AndAlso timeoutElement.ValueKind = JsonValueKind.Number Then timeoutElement.TryGetInt32(timeout)
        Dim argList As New List(Of RemoteControlOfferedArg)()
        Dim args As JsonElement = Nothing
        If entry.TryGetProperty("args", args) AndAlso args.ValueKind = JsonValueKind.Array Then
            For Each arg As JsonElement In args.EnumerateArray()
                Dim argName As String = TextOf(arg, "name")
                If argName.Length = 0 Then Continue For
                Dim kind As String = TextOf(arg, "kind")
                Dim itemKind As String = String.Empty
                Dim itemsEl As JsonElement = Nothing
                If arg.TryGetProperty("items", itemsEl) AndAlso itemsEl.ValueKind = JsonValueKind.Object Then
                    itemKind = TextOf(itemsEl, "kind")
                End If
                Dim req As Boolean = False
                Dim reqEl As JsonElement = Nothing
                If arg.TryGetProperty("required", reqEl) AndAlso (reqEl.ValueKind = JsonValueKind.True OrElse reqEl.ValueKind = JsonValueKind.False) Then
                    req = reqEl.GetBoolean()
                End If
                Dim title As String = TextOf(arg, "title")
                Dim values As New List(Of String)()
                Dim valuesEl As JsonElement = Nothing
                If arg.TryGetProperty("values", valuesEl) AndAlso valuesEl.ValueKind = JsonValueKind.Array Then
                    For Each item As JsonElement In valuesEl.EnumerateArray()
                        If item.ValueKind = JsonValueKind.String Then
                            Dim s As String = item.GetString()
                            If Not String.IsNullOrEmpty(s) Then values.Add(s)
                        End If
                    Next
                End If
                If values.Count = 0 AndAlso arg.TryGetProperty("enum", valuesEl) AndAlso valuesEl.ValueKind = JsonValueKind.Array Then
                    For Each item As JsonElement In valuesEl.EnumerateArray()
                        If item.ValueKind = JsonValueKind.String Then
                            Dim s As String = item.GetString()
                            If Not String.IsNullOrEmpty(s) Then values.Add(s)
                        End If
                    Next
                End If
                Dim defVal As String = String.Empty
                Dim defEl As JsonElement = Nothing
                If arg.TryGetProperty("default", defEl) Then
                    Select Case defEl.ValueKind
                        Case JsonValueKind.String : defVal = If(defEl.GetString(), String.Empty)
                        Case JsonValueKind.True : defVal = "true"
                        Case JsonValueKind.False : defVal = "false"
                        Case JsonValueKind.Number : defVal = defEl.GetRawText()
                    End Select
                End If
                argList.Add(New RemoteControlOfferedArg(argName, kind, req, title, values, defVal, itemKind))
            Next
        End If
        Return New RemoteControlOfferedVerb(name, TextOf(entry, "summary"), risk, confirm, Nothing, timeout, remoteReturns, argList, remoteTitle, remoteAccess)
    End Function

    Private Shared Function TextOf(element As JsonElement, name As String) As String
        Dim value As JsonElement = Nothing
        If element.ValueKind = JsonValueKind.Object AndAlso element.TryGetProperty(name, value) AndAlso value.ValueKind = JsonValueKind.String Then Return If(value.GetString(), String.Empty)
        Return String.Empty
    End Function

    Public Overrides Function ToString() As String
        Return NameOf(RemoteControlOfferedManifest)
    End Function

End Class

''' <summary>The cache of the remote `commands` answer (rule 14): one answer per deviceId + cliVersion (+ language) - the key a newer
''' cliVersion or language never reuses, so a device that updated its command set or UI language asks again.</summary>
Public NotInheritable Class RemoteControlCommandsCache

    Private ReadOnly _gate As New Object()
    Private ReadOnly _answers As New Dictionary(Of String, RemoteControlOfferedManifest)(StringComparer.Ordinal)

    ''' <summary>The cache key: the device and the cliVersion of the answer.</summary>
    Public Shared Function Key(deviceId As String, cliVersion As String) As String
        Return If(deviceId, String.Empty) & vbLf & If(cliVersion, String.Empty)
    End Function

    ''' <summary>The language-aware cache key (REMOTE-CONTROL 0.20 rule 14): device, cliVersion, and normalized language tag.</summary>
    Public Shared Function Key(deviceId As String, cliVersion As String, langTag As String) As String
        Dim lang As String = If(langTag, String.Empty).Trim().ToLowerInvariant()
        If lang.Length = 0 Then Return Key(deviceId, cliVersion)
        Return If(deviceId, String.Empty) & vbLf & If(cliVersion, String.Empty) & vbLf & lang
    End Function

    Public Sub Store(deviceId As String, cliVersion As String, manifest As RemoteControlOfferedManifest)
        If manifest Is Nothing Then Return
        SyncLock _gate
            _answers(Key(deviceId, cliVersion)) = manifest
        End SyncLock
    End Sub

    Public Sub Store(deviceId As String, cliVersion As String, langTag As String, manifest As RemoteControlOfferedManifest)
        If manifest Is Nothing Then Return
        SyncLock _gate
            _answers(Key(deviceId, cliVersion, langTag)) = manifest
        End SyncLock
    End Sub

    ''' <summary>True and the stored answer when this device answered `commands` at this cliVersion before.</summary>
    Public Function TryGet(deviceId As String, cliVersion As String, ByRef manifest As RemoteControlOfferedManifest) As Boolean
        SyncLock _gate
            Return _answers.TryGetValue(Key(deviceId, cliVersion), manifest)
        End SyncLock
    End Function

    ''' <summary>True and the stored answer when this device answered `commands` at this cliVersion and language tag before.</summary>
    Public Function TryGet(deviceId As String, cliVersion As String, langTag As String, ByRef manifest As RemoteControlOfferedManifest) As Boolean
        SyncLock _gate
            Return _answers.TryGetValue(Key(deviceId, cliVersion, langTag), manifest)
        End SyncLock
    End Function

    Public Sub Forget(deviceId As String)
        Dim prefix As String = If(deviceId, String.Empty) & vbLf
        SyncLock _gate
            Dim keys As New List(Of String)()
            For Each key As String In _answers.Keys
                If key.StartsWith(prefix, StringComparison.Ordinal) Then keys.Add(key)
            Next
            For Each key As String In keys
                _answers.Remove(key)
            Next
        End SyncLock
    End Sub

    Public ReadOnly Property Count As Integer
        Get
            SyncLock _gate
                Return _answers.Count
            End SyncLock
        End Get
    End Property

    Public Overrides Function ToString() As String
        Return NameOf(RemoteControlCommandsCache)
    End Function

End Class

''' <summary>The clear payload of a command-request as the CONTROLLER writes it (rule 5): the writer of the parser
''' <see cref="RemoteControlRequestParser"/> - v, verb, args, issuedAt and ttlSeconds, nothing else.</summary>
Public Module RemoteControlRequestJson

    ''' <summary>The clear payload of one request, UTF-8 JSON: v 1, the verb, the args as one object, the time in the fixed
    ''' instant format of the ring and the ttl (10 to 600, the default 120). The bytes are sealed by the carrier and wiped
    ''' by the caller.</summary>
    Public Function Serialize(request As RemoteControlRequest) As Byte()
        If request Is Nothing Then Throw New ArgumentNullException(NameOf(request))
        Using stream As New MemoryStream()
            Using writer As New Utf8JsonWriter(stream)
                writer.WriteStartObject()
                writer.WriteNumber("v", 1)
                writer.WriteString("verb", request.Verb)
                writer.WriteStartObject("args")
                For Each arg As RemoteControlArg In request.Args
                    writer.WritePropertyName(arg.Name)
                    writer.WriteRawValue(arg.RawJson, skipInputValidation:=True)
                Next
                writer.WriteEndObject()
                writer.WriteString("issuedAt", RemoteControlTime.Format(request.IssuedAt))
                writer.WriteNumber("ttlSeconds", request.TtlSeconds)
                writer.WriteEndObject()
            End Using
            Return stream.ToArray()
        End Using
    End Function

End Module

''' <summary>What a carrier hands back for one ask: the opened answer of the box, or a clear reason the server sent instead
''' (item GC: exactly one of `box` and `reason`), or no answer at all. Never a sentence.</summary>
Public NotInheritable Class RemoteControlCarrierReply

    ''' <summary>The answer out of the box the target sealed to this controller; Nothing for <see cref="ClearReason"/> and <see cref="NoAnswer"/>.</summary>
    Public ReadOnly Property Answer As RemoteControlAnswer

    ''' <summary>A reason the server sent in clear with no box (item GC: `not-permitted`, `unavailable`, `unsupported`); Nothing otherwise.</summary>
    Public ReadOnly Property ClearReason As String

    Private Sub New(answer As RemoteControlAnswer, clearReason As String)
        Me.Answer = answer
        Me.ClearReason = clearReason
    End Sub

    Public Shared Function Sealed(answer As RemoteControlAnswer) As RemoteControlCarrierReply
        If answer Is Nothing Then Throw New ArgumentNullException(NameOf(answer))
        Return New RemoteControlCarrierReply(answer, Nothing)
    End Function

    Public Shared Function Clear(reason As String) As RemoteControlCarrierReply
        Return New RemoteControlCarrierReply(Nothing, If(reason, String.Empty))
    End Function

    ''' <summary>No answer arrived (or a box did not open - item GD: the controller's time-out ends the wait).</summary>
    Public Shared ReadOnly NoAnswer As New RemoteControlCarrierReply(Nothing, Nothing)

    Public ReadOnly Property HasAnswer As Boolean
        Get
            Return Answer IsNot Nothing
        End Get
    End Property

    Public Overrides Function ToString() As String
        Return NameOf(RemoteControlCarrierReply)
    End Function

End Class

''' <summary>The one seam the controller core knows: seals the clear payload to the device (context `command:&lt;requestId&gt;`,
''' item GD), carries it (the exchange server's control stream or the Drive packet queue), waits for the answer and opens it
''' (context `command-result:&lt;requestId&gt;`). The implementations are ExchangeSessionCommandCarrier (src\Exchange) and
''' ExchangeDriveCommandController (src\Exchange); a test passes a memory one.</summary>
Public Interface IRemoteCommandCarrier

    ''' <summary>One ask. The reply is the opened answer, a clear reason of the server, or <see cref="RemoteControlCarrierReply.NoAnswer"/>.
    ''' <paramref name="ct"/> bounds the carrier's own wait; the caller's wait budget is the caller's (the core cancels when it passes).</summary>
    ''' <param name="requestId">Chosen by the caller: 1 to 64 characters of a-z, A-Z, 0-9, _ and -; over Drive it is the packet id (item HH).</param>
    ''' <param name="clear">The request payload of <see cref="RemoteControlRequestJson"/>; the carrier seals it and never keeps it.</param>
    ''' <param name="ttlSeconds">The request's ttl: over Drive it is also the packet's own (item HH); the server keeps nothing (item GC).</param>
    Function AskAsync(target As RemoteControlTargetDevice, requestId As String, clear As Byte(), ttlSeconds As Integer,
                      ct As CancellationToken) As Task(Of RemoteControlCarrierReply)
End Interface

''' <summary>One ask through a carrier: everything the core needs to send one verb and judge what came back.</summary>
Public NotInheritable Class RemoteControlAsk

    Public ReadOnly Property Target As RemoteControlTargetDevice
    Public ReadOnly Property Verb As String

    ''' <summary>The arguments as the person filled the fields (C2), one RemoteControlArg per field.</summary>
    Public ReadOnly Property Args As IReadOnlyList(Of RemoteControlArg)

    ''' <summary>Chosen by the caller: 1 to 64 characters of a-z, A-Z, 0-9, _ and - (item GC); over Drive the packet id (item HH).</summary>
    Public ReadOnly Property RequestId As String

    ''' <summary>The controller's clock, UTC (rule 12).</summary>
    Public ReadOnly Property IssuedAt As DateTimeOffset

    ''' <summary>Rule 5: 10 to 600 seconds, the default 120.</summary>
    Public ReadOnly Property TtlSeconds As Integer

    ''' <summary>The manifest entry's timeoutMs, for the wait of rule 13 (0 reads the default of 30 seconds).</summary>
    Public ReadOnly Property VerbTimeoutMs As Integer

    ''' <summary>True for a verb of the class `device-power` (rule 21): the wait adds the effective wait of rule 22.</summary>
    Public ReadOnly Property IsPower As Boolean

    ''' <summary>The --delay-seconds of the power verb (rule 22); ignored for an ordinary verb.</summary>
    Public ReadOnly Property EffectiveWaitSeconds As Integer

    Public Sub New(target As RemoteControlTargetDevice, verb As String, args As IEnumerable(Of RemoteControlArg), requestId As String,
                   issuedAt As DateTimeOffset, ttlSeconds As Integer, verbTimeoutMs As Integer, isPower As Boolean, effectiveWaitSeconds As Integer)
        If target Is Nothing Then Throw New ArgumentNullException(NameOf(target))
        Me.Target = target
        Me.Verb = If(verb, String.Empty)
        Dim list As New List(Of RemoteControlArg)()
        If args IsNot Nothing Then list.AddRange(args)
        Me.Args = list.AsReadOnly()
        Me.RequestId = If(requestId, String.Empty)
        Me.IssuedAt = issuedAt
        Me.TtlSeconds = ttlSeconds
        Me.VerbTimeoutMs = verbTimeoutMs
        Me.IsPower = isPower
        Me.EffectiveWaitSeconds = effectiveWaitSeconds
    End Sub

    Public ReadOnly Property Request As RemoteControlRequest
        Get
            Return New RemoteControlRequest(Verb, IssuedAt, TtlSeconds, Args)
        End Get
    End Property

    Public Overrides Function ToString() As String
        Return NameOf(RemoteControlAsk)
    End Function

End Class

''' <summary>What one ask ended in: the answer the window shows under the verb (its `data`, or the refusal row of item GE -
''' never the answer's `message`), and the C3 record of what was sent.</summary>
Public NotInheritable Class RemoteControlSendOutcome

    ''' <summary>Never Nothing: the target's answer, the server's clear reason turned into an answer, or the controller's own
    ''' timeout verdict (failed, exit 2, reason `timeout`).</summary>
    Public ReadOnly Property Answer As RemoteControlAnswer

    ''' <summary>The item GE row the window shows the refusal with; <see cref="RemoteControlRefusalRow.None"/> is the generic
    ''' refusal with the answer's status.</summary>
    Public ReadOnly Property Row As RemoteControlRefusalRow

    ''' <summary>The C3 record, in the line shape of T5.</summary>
    Public ReadOnly Property Sent As RemoteControlSentCommand

    Private Sub New(answer As RemoteControlAnswer, row As RemoteControlRefusalRow, sent As RemoteControlSentCommand)
        Me.Answer = answer
        Me.Row = row
        Me.Sent = sent
    End Sub

    Public Shared Function OfAnswer(answer As RemoteControlAnswer, row As RemoteControlRefusalRow, sent As RemoteControlSentCommand) As RemoteControlSendOutcome
        Return New RemoteControlSendOutcome(answer, row, sent)
    End Function

    Public Overrides Function ToString() As String
        Return NameOf(RemoteControlSendOutcome)
    End Function

End Class

''' <summary>The controller core (rule 14): sends one verb through a carrier and judges what came back. Pure - the carrier
''' carries, the caller owns the clock, the window words it.</summary>
Public NotInheritable Class RemoteControlController

    Private Sub New()
    End Sub

    ''' <summary>One ask (rule 14): the payload of <see cref="RemoteControlRequestJson"/> sealed and carried by
    ''' <paramref name="carrier"/>, awaited at most <paramref name="waitMs"/> (the caller computed it with
    ''' <see cref="RemoteControlWaits"/>). No answer within the budget - or a box that does not open, or a carrier that
    ''' gives up - is the controller's own `timeout` verdict (rules 13 and 22): failed, exit 2, outcome not proven. The
    ''' C3 record is stamped with <paramref name="now"/>, the moment the ask ended.</summary>
    Public Shared Function SendAsync(carrier As IRemoteCommandCarrier, ask As RemoteControlAsk, waitMs As Integer,
                                     now As DateTimeOffset, ct As CancellationToken) As Task(Of RemoteControlSendOutcome)
        Return SendAsync(carrier, ask, waitMs, now, ct, drainOnCancellation:=False)
    End Function

    Friend Shared Async Function SendAsync(carrier As IRemoteCommandCarrier, ask As RemoteControlAsk, waitMs As Integer,
                                           now As DateTimeOffset, ct As CancellationToken,
                                           drainOnCancellation As Boolean) As Task(Of RemoteControlSendOutcome)
        If carrier Is Nothing Then Throw New ArgumentNullException(NameOf(carrier))
        If ask Is Nothing Then Throw New ArgumentNullException(NameOf(ask))
        If ask.Target.CanSeal = False Then
            ' item GD: a device without a key is never asked - the controller shows it e2e-missing; nothing is sent
            Dim refused As RemoteControlAnswer = RemoteControlAnswer.FromRefusal(RemoteControlRefusal.NotPermitted)
            Return OutcomeOf(refused, ask, now)
        End If

        Dim clear As Byte() = RemoteControlRequestJson.Serialize(ask.Request)
        Dim reply As RemoteControlCarrierReply
        Try
            Using bound As CancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(ct)
                Dim carried As Task(Of RemoteControlCarrierReply) = carrier.AskAsync(ask.Target, ask.RequestId, clear, ask.TtlSeconds, bound.Token)
                Dim timer As Task = Task.Delay(waitMs, bound.Token)
                Dim first As Task = Await Task.WhenAny(carried, timer).ConfigureAwait(False)
                If Object.ReferenceEquals(first, carried) Then
                    bound.Cancel()
                    reply = Await carried.ConfigureAwait(False)
                Else
                    bound.Cancel()
                    If drainOnCancellation Then
                        ' The phone-question coordinator withdraws after the carrier has stopped publishing its request.
                        Try
                            Await carried.ConfigureAwait(False)
                        Catch ex As OperationCanceledException When bound.IsCancellationRequested
                        End Try
                    End If
                    reply = Nothing ' the budget passed with no answer
                End If
            End Using
        Finally
            Array.Clear(clear, 0, clear.Length)
        End Try

        If reply Is Nothing OrElse (Not reply.HasAnswer AndAlso String.IsNullOrEmpty(reply.ClearReason)) Then
            ' rules 13 and 22: no answer observed in time - failed, exit 2, never done
            Dim timedOut As RemoteControlAnswer = RemoteControlTimeoutAnswer.Create()
            Dim sent As RemoteControlSentCommand = RemoteControlSentCommand.OfTimeout(now, ask.Target.DeviceId, ask.Target.DeviceName, ask.Verb)
            Return RemoteControlSendOutcome.OfAnswer(timedOut, RemoteControlRefusalRow.Timeout, sent)
        End If

        If reply.HasAnswer Then
            Return OutcomeOf(reply.Answer, ask, now)
        End If

        ' a clear reason of the server (item GC): no box, no status of the target - the window shows the row. The C3 line
        ' reads the outcome word of the reason: not-permitted keeps its own word, unavailable and unsupported have none and
        ' read the word of a failed ask (the product's reading of WINDOW.md's "the word of its answer's status").
        If String.Equals(reply.ClearReason, "not-permitted", StringComparison.Ordinal) Then
            Dim refused As RemoteControlAnswer = RemoteControlAnswer.FromRefusal(RemoteControlRefusal.NotPermitted)
            Dim sent As RemoteControlSentCommand = RemoteControlSentCommand.OfAnswer(now, ask.Target.DeviceId, ask.Target.DeviceName, ask.Verb, refused)
            Return RemoteControlSendOutcome.OfAnswer(refused, RemoteControlRefusalRow.GuestNotPermitted, sent)
        End If
        Dim failed As RemoteControlAnswer = RemoteControlAnswer.Failed(reply.ClearReason, Nothing)
        Dim clearSent As RemoteControlSentCommand = RemoteControlSentCommand.OfAnswer(now, ask.Target.DeviceId, ask.Target.DeviceName, ask.Verb, failed)
        Return RemoteControlSendOutcome.OfAnswer(failed, RemoteControlRefusalRows.RowOfClear(reply.ClearReason), clearSent)
    End Function

    Private Shared Function OutcomeOf(answer As RemoteControlAnswer, ask As RemoteControlAsk, now As DateTimeOffset) As RemoteControlSendOutcome
        Dim sent As RemoteControlSentCommand = RemoteControlSentCommand.OfAnswer(now, ask.Target.DeviceId, ask.Target.DeviceName, ask.Verb, answer)
        Return RemoteControlSendOutcome.OfAnswer(answer, RemoteControlRefusalRows.RowOfAnswer(answer), sent)
    End Function

End Class
#End If
