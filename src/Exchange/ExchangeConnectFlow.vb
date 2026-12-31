#If Not NETFRAMEWORK Or EXCHANGEKIT_CORE Then
Option Strict On

Imports System.Threading
Imports System.Threading.Tasks

' Ticket 187 T-4: the order of the quick join as a pure-ish controller (no window in it), so the dialog is a skin over rules a test can
' drive against the stub server. Step by step, as the proposal's Ask 5 and the grammar proposal's rule 13 say:
'
'   1. the input is classified (ExchangeConnectInput); a refusal ends here, with the one sentence of its reason;
'   2. `fp` in the string is the trust anchor - no prompt; no `fp` and an entry's own pin (signing in again) is the same; otherwise a
'      first-contact probe: the platform's acceptance needs nothing, anything else asks the person ONCE with the fingerprint shown and
'      "No" as the default (the prompt is a delegate: no window is in here);
'   3. the quick join (ExchangeConsumer.EnrollAsync): TLS under that trust, `enroll`, the token under DPAPI, the entry in the registry.
'      A leaf that is not the pinned one is a named outcome with BOTH fingerprints; nothing is pinned and no password was sent.
'
' The password is a parameter of one call and is wiped by the callee; this class stores nothing and logs nothing.

Friend Enum ExchangeConnectResultKind
    ''' <summary>The entry exists and holds its token.</summary>
    Added = 0
    ''' <summary>The input is not a string or an address: <see cref="ExchangeConnectResult.Input"/> says why.</summary>
    InputRefused = 1
    ''' <summary>The leaf is not the pinned one: <see cref="ExchangeConnectResult.Expected"/> and <see cref="ExchangeConnectResult.Seen"/>.</summary>
    PinMismatch = 2
    ''' <summary>The person was shown the fingerprint of an unknown certificate and said no (or the probe failed on trust).</summary>
    TrustDeclined = 3
    ''' <summary>The join itself failed: <see cref="ExchangeConnectResult.Enroll"/> and <see cref="ExchangeConnectResult.Refusal"/>.</summary>
    Failed = 4
    Cancelled = 5
End Enum

Friend NotInheritable Class ExchangeConnectResult
    Public ReadOnly Kind As ExchangeConnectResultKind
    Public ReadOnly Entry As ExchangeEntry
    Public ReadOnly Input As ExchangeConnectInput
    Public ReadOnly Enroll As ExchangeConsumerEnrollOutcome
    Public ReadOnly Refusal As ExchangeRefusal
    ''' <summary>The pin the string (or the entry) held.</summary>
    Public ReadOnly Expected As String
    ''' <summary>The fingerprint the server presented.</summary>
    Public ReadOnly Seen As String
    ''' <summary>True when the client already held an entry for this server before the attempt.</summary>
    Public ReadOnly HasHeldServerEntry As Boolean

    Public Sub New(kind As ExchangeConnectResultKind, entry As ExchangeEntry, input As ExchangeConnectInput, enroll As ExchangeConsumerEnrollOutcome,
                   refusal As ExchangeRefusal, expected As String, seen As String, Optional hasHeldServerEntry As Boolean = False)
        Me.Kind = kind
        Me.Entry = entry
        Me.Input = input
        Me.Enroll = enroll
        Me.Refusal = refusal
        Me.Expected = If(expected, "")
        Me.Seen = If(seen, "")
        Me.HasHeldServerEntry = hasHeldServerEntry
    End Sub
End Class

Friend NotInheritable Class ExchangeTrustOutcome

    ''' <summary>The trust anchor the string or the entry held, or the fingerprint the person accepted ("" when the platform validated).</summary>
    Public ReadOnly Pin As String
    Public ReadOnly PlatformValid As Boolean
    ''' <summary>The failure that ends the flow (Nothing when the trust is established and the pin is the anchor).</summary>
    Public ReadOnly Failure As ExchangeConnectResult

    Public Sub New(pin As String, platformValid As Boolean, failure As ExchangeConnectResult)
        Me.Pin = If(pin, "")
        Me.PlatformValid = platformValid
        Me.Failure = failure
    End Sub

End Class

Friend NotInheritable Class ExchangeConnectFlow

    Private Sub New()
    End Sub

    ''' <param name="inputText">A string, a file's text or a host:port.</param>
    ''' <param name="pinOfEntry">The pin an existing entry already holds (signing in again); "" for a new server.</param>
    ''' <param name="confirmTrust">Asked with (host:port, fingerprint) for an unknown certificate: True = trust and remember. Never asked when
    ''' the platform validated the certificate or a pin exists.</param>
    Public Shared Async Function RunAsync(inputText As String, login As String, password As String, pinOfEntry As String,
                                          deviceName As String, ports As ExchangeConsumerPorts,
                                          confirmTrust As Func(Of String, String, Boolean), ct As CancellationToken,
                                          Optional usePairingCode As Boolean = False) As Task(Of ExchangeConnectResult)
        Return Await RunClassifiedAsync(ExchangeConnectInput.Classify(inputText), login, password, pinOfEntry, deviceName,
                                        ports, confirmTrust, ct, usePairingCode, False).ConfigureAwait(False)
    End Function

    Public Shared Async Function RunAsync(inputText As String, login As String, password As String, pinOfEntry As String,
                                          deviceName As String, ports As ExchangeConsumerPorts,
                                          confirmTrust As Func(Of String, String, Boolean), ct As CancellationToken,
                                          usePairingCode As Boolean, forceFreshDeviceId As Boolean) As Task(Of ExchangeConnectResult)
        Return Await RunClassifiedAsync(ExchangeConnectInput.Classify(inputText), login, password, pinOfEntry, deviceName,
                                        ports, confirmTrust, ct, usePairingCode, forceFreshDeviceId).ConfigureAwait(False)
    End Function

    ''' <summary><see cref="RunAsync"/> over an input that is already classified (a file's or a picture's content).</summary>
    Public Shared Async Function RunClassifiedAsync(input As ExchangeConnectInput, login As String, password As String, pinOfEntry As String,
                                                    deviceName As String, ports As ExchangeConsumerPorts,
                                                    confirmTrust As Func(Of String, String, Boolean), ct As CancellationToken,
                                                    Optional usePairingCode As Boolean = False) As Task(Of ExchangeConnectResult)
        Return Await RunClassifiedAsync(input, login, password, pinOfEntry, deviceName, ports, confirmTrust, ct, usePairingCode, False).ConfigureAwait(False)
    End Function

    ''' <summary><see cref="RunAsync"/> over an input that is already classified with explicit fresh-identity control (DEVICE-EXCHANGE 1.63 item KC).</summary>
    Public Shared Async Function RunClassifiedAsync(input As ExchangeConnectInput, login As String, password As String, pinOfEntry As String,
                                                    deviceName As String, ports As ExchangeConsumerPorts,
                                                    confirmTrust As Func(Of String, String, Boolean), ct As CancellationToken,
                                                    usePairingCode As Boolean, forceFreshDeviceId As Boolean) As Task(Of ExchangeConnectResult)
        If Not input.IsUsable Then
            Return New ExchangeConnectResult(ExchangeConnectResultKind.InputRefused, Nothing, input, ExchangeConsumerEnrollOutcome.BadInput, ExchangeRefusal.Unknown, "", "")
        End If
        Dim endpoint As String = input.Value.Endpoint
        Dim request As New ExchangeConsumerEnrollRequest With {
            .Server = endpoint, .Login = If(login, "").Trim(),
            .Password = If(usePairingCode, "", If(password, "")),
            .PairingCode = If(usePairingCode, If(password, "").Trim(), ""),
            .ServerName = input.Value.Name, .DeviceName = If(deviceName, ""),
            .ForceFreshDeviceId = forceFreshDeviceId}
        Dim hasSecret As Boolean = If(usePairingCode, request.PairingCode.Length > 0, request.Password.Length > 0)
        If request.Login.Length = 0 OrElse Not hasSecret Then
            request.Wipe()
            Return New ExchangeConnectResult(ExchangeConnectResultKind.Failed, Nothing, input, ExchangeConsumerEnrollOutcome.BadInput, ExchangeRefusal.Unknown, "", "")
        End If
        Dim capacityRefusal As ExchangeConnectResult = RefusesNewEntryAtCapacity(ports, endpoint, request.Login, input, If(input.HasPin, input.Value.Fingerprint, pinOfEntry))
        If capacityRefusal IsNot Nothing Then
            request.Wipe()
            Return capacityRefusal
        End If

        Dim hasHeldServerEntry As Boolean = HasHeldEntry(ports, endpoint, pinOfEntry)
        Dim trust As ExchangeTrustOutcome = Await TrustOfAsync(input, ports, pinOfEntry, confirmTrust, ct).ConfigureAwait(False)
        If trust.Failure IsNot Nothing Then
            request.Wipe()
            Return trust.Failure
        End If
        request.TrustedFingerprint = trust.Pin
        request.PlatformValid = trust.PlatformValid
        If Not input.HasPin AndAlso Not String.IsNullOrEmpty(pinOfEntry) AndAlso ports IsNot Nothing AndAlso ports.Entries IsNot Nothing Then
            Dim held As ExchangeEntry = ports.Entries.FindByAccount(endpoint, request.Login, pinOfEntry)
            If held IsNot Nothing AndAlso String.Equals(held.Pin, pinOfEntry, StringComparison.Ordinal) AndAlso ExchangeTrust.IsFingerprint(held.KeyPin) Then
                request.TrustedKeyPin = held.KeyPin
            End If
        End If

        Dim result As ExchangeConsumerEnrollResult = Await ExchangeConsumer.EnrollAsync(request, ports, ct).ConfigureAwait(False)
        Return Finished(input, result, trust.Pin, hasHeldServerEntry)
    End Function

    ''' <summary>226 rule 1: register with an INVITATION string - the third way beside a sign-in and a pairing code. The string's
    ''' `i` is the one-time code (a secret holder), or the person types the operator's shared invitation password; the login and the
    ''' password are chosen here. On success the entry is stored in exactly a sign-in's shape. A refusal is the common table's own
    ''' sentence (232) - a used code and a wrong code answer the same (224 rule 6).</summary>
    ''' <param name="sharedPassword">The operator's shared invitation password, when no one-time code is used: "" with a code in the string.</param>
    Public Shared Async Function RegisterAsync(inputText As String, login As String, password As String, sharedPassword As String,
                                                deviceName As String, ports As ExchangeConsumerPorts,
                                                confirmTrust As Func(Of String, String, Boolean), ct As CancellationToken) As Task(Of ExchangeConnectResult)
        Return Await RegisterClassifiedAsync(ExchangeConnectInput.Classify(inputText), login, password, sharedPassword,
                                             deviceName, ports, confirmTrust, ct).ConfigureAwait(False)
    End Function

    ''' <summary><see cref="RegisterAsync"/> over an input that is already classified (a file's, a picture's or a pinned programmatic input).</summary>
    Public Shared Async Function RegisterClassifiedAsync(input As ExchangeConnectInput, login As String, password As String, sharedPassword As String,
                                                          deviceName As String, ports As ExchangeConsumerPorts,
                                                          confirmTrust As Func(Of String, String, Boolean), ct As CancellationToken) As Task(Of ExchangeConnectResult)
        If input Is Nothing OrElse Not input.IsUsable Then
            Return New ExchangeConnectResult(ExchangeConnectResultKind.InputRefused, Nothing, input, ExchangeConsumerEnrollOutcome.BadInput, ExchangeRefusal.Unknown, "", "")
        End If
        ' the registration is offered only where the string is an invitation (rule 1) or a shared word is typed:
        ' both at once or neither is refused before any contact
        Dim hasShared As Boolean = Not String.IsNullOrEmpty(sharedPassword)
        If input.HasInvitation = hasShared Then
            Return New ExchangeConnectResult(ExchangeConnectResultKind.InputRefused, Nothing, input, ExchangeConsumerEnrollOutcome.BadInput, ExchangeRefusal.Unknown, "", "")
        End If
        Dim endpoint As String = input.Value.Endpoint
        Dim request As New ExchangeConsumerRegisterRequest With {
            .Server = endpoint, .Login = If(login, "").Trim(), .Password = If(password, ""),
            .InvitationCode = If(input.HasInvitation, input.Value.Invitation, ""), .SharedPassword = If(sharedPassword, ""),
            .ServerName = input.Value.Name, .DeviceName = If(deviceName, "")}
        If request.Login.Length = 0 OrElse request.Password.Length = 0 Then
            request.Wipe()
            Return New ExchangeConnectResult(ExchangeConnectResultKind.Failed, Nothing, input, ExchangeConsumerEnrollOutcome.BadInput, ExchangeRefusal.Unknown, "", "")
        End If
        Dim capacityRefusal As ExchangeConnectResult = RefusesNewEntryAtCapacity(ports, endpoint, request.Login, input)
        If capacityRefusal IsNot Nothing Then
            request.Wipe()
            Return capacityRefusal
        End If

        Dim hasHeldServerEntry As Boolean = HasHeldEntry(ports, endpoint, "")
        Dim trust As ExchangeTrustOutcome = Await TrustOfAsync(input, ports, "", confirmTrust, ct).ConfigureAwait(False)
        If trust.Failure IsNot Nothing Then
            request.Wipe()
            Return trust.Failure
        End If
        request.TrustedFingerprint = trust.Pin
        request.PlatformValid = trust.PlatformValid

        Dim result As ExchangeConsumerEnrollResult = Await ExchangeConsumer.RegisterAsync(request, ports, ct).ConfigureAwait(False)
        Return Finished(input, result, trust.Pin, hasHeldServerEntry)
    End Function

    ''' <summary>The trust rule of both flows: `fp` (or an entry's own pin) is the anchor with no prompt; otherwise the platform
    ''' first and, for a leaf it rejects, ONE question with the fingerprint shown and "No" as the default.</summary>
    Private Shared Async Function TrustOfAsync(input As ExchangeConnectInput, ports As ExchangeConsumerPorts, pinOfEntry As String,
                                               confirmTrust As Func(Of String, String, Boolean), ct As CancellationToken) As Task(Of ExchangeTrustOutcome)
        Dim expected As String = ""
        If input.HasPin Then
            expected = input.Value.Fingerprint
        ElseIf Not String.IsNullOrEmpty(pinOfEntry) Then
            expected = pinOfEntry
        End If
        If expected.Length > 0 Then
            Return New ExchangeTrustOutcome(expected, False, Nothing)
        End If
        Dim info As ExchangeCertificateInfo
        Try
            info = Await ExchangeConsumer.ProbeAsync(input.Value.Endpoint, ports, ct).ConfigureAwait(False)
        Catch ex As ExchangeConnectException
            Return New ExchangeTrustOutcome("", False, New ExchangeConnectResult(ExchangeConnectResultKind.Failed, Nothing, input, OutcomeOf(ex.Failure), ExchangeRefusal.Unknown, "", ex.Fingerprint))
        Catch ex As OperationCanceledException
            Return New ExchangeTrustOutcome("", False, New ExchangeConnectResult(ExchangeConnectResultKind.Cancelled, Nothing, input, ExchangeConsumerEnrollOutcome.Cancelled, ExchangeRefusal.Unknown, "", ""))
        End Try
        If info.PlatformValid Then
            Return New ExchangeTrustOutcome("", True, Nothing)
        End If
        ' only an explicit yes pins it; the question's default is No (the delegate is the window's)
        If confirmTrust Is Nothing OrElse Not confirmTrust.Invoke(input.Value.Endpoint, info.Fingerprint) Then
            Return New ExchangeTrustOutcome("", False, New ExchangeConnectResult(ExchangeConnectResultKind.TrustDeclined, Nothing, input, ExchangeConsumerEnrollOutcome.Untrusted, ExchangeRefusal.Unknown, "", info.Fingerprint))
        End If
        Return New ExchangeTrustOutcome(info.Fingerprint, False, Nothing)
    End Function

    Private Shared Function Finished(input As ExchangeConnectInput, result As ExchangeConsumerEnrollResult, expected As String, hasHeldServerEntry As Boolean) As ExchangeConnectResult
        Select Case result.Outcome
            Case ExchangeConsumerEnrollOutcome.Enrolled
                Return New ExchangeConnectResult(ExchangeConnectResultKind.Added, result.Entry, input, result.Outcome, ExchangeRefusal.Unknown, expected, result.Fingerprint, hasHeldServerEntry)
            Case ExchangeConsumerEnrollOutcome.PinMismatch
                Return New ExchangeConnectResult(ExchangeConnectResultKind.PinMismatch, Nothing, input, result.Outcome, ExchangeRefusal.Unknown, expected, result.Fingerprint, hasHeldServerEntry)
            Case ExchangeConsumerEnrollOutcome.Cancelled
                Return New ExchangeConnectResult(ExchangeConnectResultKind.Cancelled, Nothing, input, result.Outcome, ExchangeRefusal.Unknown, "", result.Fingerprint, hasHeldServerEntry)
            Case Else
                Return New ExchangeConnectResult(ExchangeConnectResultKind.Failed, Nothing, input, result.Outcome, result.Refusal, "", result.Fingerprint, hasHeldServerEntry)
        End Select
    End Function

    Private Shared Function HasHeldEntry(ports As ExchangeConsumerPorts, endpoint As String, pinOfEntry As String) As Boolean
        If Not String.IsNullOrEmpty(pinOfEntry) Then Return True
        If ports Is Nothing OrElse ports.Entries Is Nothing Then Return False
        For Each existing As ExchangeEntry In ports.Entries.Load()
            If String.Equals(existing.Server, endpoint, StringComparison.OrdinalIgnoreCase) Then Return True
        Next
        Return False
    End Function

    Private Shared Function OutcomeOf(failure As ExchangeConnectFailure) As ExchangeConsumerEnrollOutcome
        Select Case failure
            Case ExchangeConnectFailure.TlsFailed : Return ExchangeConsumerEnrollOutcome.TlsFailed
            Case ExchangeConnectFailure.TimedOut : Return ExchangeConsumerEnrollOutcome.TimedOut
            Case ExchangeConnectFailure.Unanswered : Return ExchangeConsumerEnrollOutcome.Unanswered
            Case ExchangeConnectFailure.Cancelled : Return ExchangeConsumerEnrollOutcome.Cancelled
            Case ExchangeConnectFailure.PinMismatch, ExchangeConnectFailure.Untrusted : Return ExchangeConsumerEnrollOutcome.Untrusted
            Case Else : Return ExchangeConsumerEnrollOutcome.Network
        End Select
    End Function

    Private Shared Function RefusesNewEntryAtCapacity(ports As ExchangeConsumerPorts, endpoint As String, login As String,
                                                      input As ExchangeConnectInput, Optional pin As String = "") As ExchangeConnectResult
        If ports Is Nothing OrElse ports.Entries Is Nothing Then Return Nothing
        Dim existing As ExchangeEntry = ports.Entries.FindByAccount(endpoint, login, pin)
        Dim candidateId As String = If(existing IsNot Nothing, existing.Id, ExchangeEntryStore.NewEntryId())
        If ports.Entries.HasRoomFor(candidateId) Then Return Nothing
        Return New ExchangeConnectResult(ExchangeConnectResultKind.Failed, Nothing, input,
                                         ExchangeConsumerEnrollOutcome.TooMany, ExchangeRefusal.Unknown, "", "")
    End Function

End Class
#End If
