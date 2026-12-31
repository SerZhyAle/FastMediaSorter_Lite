#If Not NETFRAMEWORK Or EXCHANGEKIT_CORE Then
Option Strict On

Imports System.Collections.Generic
Imports System.Threading
Imports System.Threading.Tasks

' Ticket 187 T-3 and rules 3-5. The quick join of a CONSUMER: a connection string (or an address typed by hand), a login and a
' password become an account entry with a stored token - with nothing but this program's own connection to the server. No Share
' Manager, no agent, no pipe, no other process (rule 5). The order is the proposal's Ask 5:
'
'   1. the string is parsed (ExchangeConnectionString); a refusal ends there;
'   2. TLS to `x`; the trust rule of rule 3: `fp` present = the leaf must equal it, with no prompt, and a different leaf is refused
'      with both fingerprints and NOTHING pinned and no password sent; `fp` absent = item D (the platform first; a leaf it rejects
'      is pinned only after the user was shown its fingerprint and accepted it);
'   3. `enroll` with the login and the password. The password lives in the sign-in field and in this one frame and is then wiped;
'      it is never stored - not in the registry, not in a file, not in the DPAPI store (rule 4);
'   4. on `enrolled` the token goes to the entry's DPAPI store and the entry (server, login, pin, device id) to the registry;
'   5. the caller shows the directory and lets the user mark what to attach.
'
' The device id is the ENTRY's own, generated before `enroll` (a retry after `id-collision` makes one fresh id, once), so two logins on
' one server never meet item G. This device declares `resource-consumer` and nothing else: it is complete without a producer.
' Its key (DEVICE-EXCHANGE 27 item DF) is made and kept in the entry's folder before anything is sent, and a key made for an enrollment
' that did not succeed is taken back. An entry that enrolled before it had one gets it from ExchangeEntrySession, with no password.

''' <summary>What this program needs from its surroundings, injectable so the whole join is tested against a stub server.</summary>
Friend NotInheritable Class ExchangeConsumerPorts

    Public Property Transport As IExchangeTransport = ExchangeTlsTransport.Instance
    Public Property Entries As ExchangeEntryStore = ExchangeEntryStore.CreateDefault()
    ''' <summary>The machine's name (the default device name is "&lt;machine&gt; (&lt;short program name&gt;)", DEVICE-EXCHANGE item JA, rule DN-1).</summary>
    Public Property MachineName As Func(Of String) = Function() Environment.MachineName
    Public Property ProductVersion As String = ""
    ''' <summary>A line for the log: never a token, an `access`, a pairing code, a password, a server or a login.</summary>
    Public Property Log As Action(Of String) = Sub(line) Return
    ''' <summary>Optional explicit short program name override; empty derives it from <c>ExchangeHost.Current.Product</c> (DN-1).</summary>
    Public Property DeviceNameSuffix As String = ""
    ''' <summary>The viewer's switch "Listen to commands from my other devices" (FMSWIN-0373 P5, REMOTE-CONTROL 0.6 rule 1). Read when an `enroll` or
    ''' `register` is built: on = the description asks to declare `command-v1` (the frame carries it only beside a key). Off unless the program
    ''' wires its own switch; the production factory wires <see cref="ExchangeCommandSwitches.Viewer"/>.</summary>
    Public Property CommandSwitch As IExchangeCommandSwitch = ExchangeCommandSwitches.Off
    ''' <summary>The program's local-only target access mode store (REMOTE-CONTROL 0.29 rule 32).</summary>
    Public Property AccessMode As IExchangeAccessModeStore = ExchangeAccessModes.StrictOnly
    ''' <summary>The mode store of one entry, for a program that keeps a choice per entry; Nothing uses <see cref="AccessMode"/>.</summary>
    Public Property AccessModeFor As Func(Of ExchangeEntry, IExchangeAccessModeStore) = Nothing
    ''' <summary>What the last successful `enroll` of each of this program's devices declared: written after a success, read by the refresh.</summary>
    Public Property CommandDeclared As IExchangeCommandDeclaredStore = New ExchangeNoCommandDeclaredStore()
    ''' <summary>The hooks of the control session an entry's <see cref="ExchangeEntrySession"/> opens (FMSWIN-0373 P4, the one seam for the
    ''' viewer's remote-control host): called once per session start with that entry, Nothing result or Nothing factory = no hooks, as before.
    ''' The factory must be cheap and must not throw; the session is its caller's, the hooks only route frames the session already reads.</summary>
    Public Property SessionHooks As Func(Of ExchangeEntry, IExchangeSessionHooks) = Nothing
    ''' <summary>Optional callback invoked with queued circle boxes picked up on `welcome` and `circle-box-arrived` (DEVICE-EXCHANGE 1.43).</summary>
    Public Property OnCircleBoxesPickedUpAsync As Func(Of ExchangeControlSession, IReadOnlyList(Of ExchangeCircleQueuedBox), CancellationToken, Task) = Nothing

End Class

Friend Enum ExchangeConsumerEnrollOutcome
    ''' <summary>Enrolled; the entry and its token are stored.</summary>
    Enrolled = 0
    ''' <summary>The server answered `refused`; <see cref="ExchangeConsumerEnrollResult.Refusal"/> says why.</summary>
    Refused = 1
    ''' <summary>A pin exists (the string's `fp`, or an earlier accept) and the certificate differs: both fingerprints are in the result,
    ''' nothing was pinned and no password was sent.</summary>
    PinMismatch = 2
    ''' <summary>The platform does not accept the certificate and no fingerprint was accepted yet.</summary>
    Untrusted = 3
    TlsFailed = 4
    Network = 5
    TimedOut = 6
    Cancelled = 7
    Protocol = 8
    ''' <summary>The address, the login or the credential is not usable (nothing was sent).</summary>
    BadInput = 9
    ''' <summary>Enrolled, but the token or the entry could not be stored: nothing is configured here.</summary>
    StoreFailed = 10
    ''' <summary>The entry limit is reached.</summary>
    TooMany = 11
    ''' <summary>The TCP connection was accepted and closed or reset before the TLS handshake ended, with no alert.</summary>
    Unanswered = 12
End Enum

Friend NotInheritable Class ExchangeConsumerEnrollResult

    Public ReadOnly Outcome As ExchangeConsumerEnrollOutcome
    Public ReadOnly Refusal As ExchangeRefusal
    ''' <summary>The fingerprint the server showed ("" when the handshake did not get that far).</summary>
    Public ReadOnly Fingerprint As String
    ''' <summary>The stored entry on success.</summary>
    Public ReadOnly Entry As ExchangeEntry

    Public Sub New(outcome As ExchangeConsumerEnrollOutcome, refusal As ExchangeRefusal, fingerprint As String, entry As ExchangeEntry)
        Me.Outcome = outcome
        Me.Refusal = refusal
        Me.Fingerprint = If(fingerprint, "")
        Me.Entry = entry
    End Sub

End Class

''' <summary>What the user gave. The password is cleared as soon as the frame is built, whatever happens.</summary>
Friend NotInheritable Class ExchangeConsumerEnrollRequest

    ''' <summary>host:port.</summary>
    Public Property Server As String = ""
    Public Property Login As String = ""
    Public Property Password As String = ""
    ''' <summary>One-time pairing code shown on another device of the account; mutually exclusive with <see cref="Password"/>.</summary>
    Public Property PairingCode As String = ""
    ''' <summary>The fingerprint to trust without a prompt: the string's `fp`, or the one the user accepted after seeing it. "" = none.</summary>
    Public Property TrustedFingerprint As String = ""
    ''' <summary>Optional SPKI key pin of an existing entry being re-enrolled (DEVICE-EXCHANGE item AY); "" for fresh joins or explicit string `fp`.</summary>
    Public Property TrustedKeyPin As String = ""
    ''' <summary>The probe found the certificate validated by the platform: no pin is made.</summary>
    Public Property PlatformValid As Boolean
    ''' <summary>The server's display name (the string's `n`), a hint.</summary>
    Public Property ServerName As String = ""
    ''' <summary>"" = default "&lt;machine&gt; (&lt;short program name&gt;)" (DN-1) or stored entry name on re-enrollment (DN-5).</summary>
    Public Property DeviceName As String = ""
    ''' <summary>When True, mints a fresh (deviceId, e2eKey) even if an existing entry and device key exist (DEVICE-EXCHANGE 1.63 item KC).</summary>
    Public Property ForceFreshDeviceId As Boolean

    Public Sub Wipe()
        Password = ""
        PairingCode = ""
    End Sub

    Public Overrides Function ToString() As String
        Return "ExchangeConsumerEnrollRequest"
    End Function

End Class

''' <summary>What the user gave to REGISTER (226 rule 1): the invitation code of the string (or the shared invitation
''' password the operator handed out), the chosen login and the password typed twice by the person (the field's twin is
''' the window's business). The code and the password are cleared as soon as the frame is built, whatever happens - and
''' the code is never stored after use (rule 6).</summary>
Friend NotInheritable Class ExchangeConsumerRegisterRequest

    ''' <summary>host:port.</summary>
    Public Property Server As String = ""
    Public Property Login As String = ""
    Public Property Password As String = ""
    ''' <summary>The one-time code the invitation string carried; "" when the person typed the shared password instead.</summary>
    Public Property InvitationCode As String = ""
    ''' <summary>The shared invitation password the operator set; "" when a one-time code is used.</summary>
    Public Property SharedPassword As String = ""
    ''' <summary>The fingerprint to trust without a prompt: the string's `fp`, or the one the user accepted. "" = none.</summary>
    Public Property TrustedFingerprint As String = ""
    ''' <summary>The probe found the certificate validated by the platform: no pin is made.</summary>
    Public Property PlatformValid As Boolean
    ''' <summary>The server's display name (the string's `n`), a hint.</summary>
    Public Property ServerName As String = ""
    ''' <summary>"" = default "&lt;machine&gt; (&lt;short program name&gt;)" (DN-1) or stored entry name on re-enrollment (DN-5).</summary>
    Public Property DeviceName As String = ""
    ''' <summary>When True, mints a fresh (deviceId, e2eKey) even if an existing entry and device key exist (DEVICE-EXCHANGE 1.63 item KC).</summary>
    Public Property ForceFreshDeviceId As Boolean

    ''' <summary>Overwrites the secrets.</summary>
    Public Sub Wipe()
        Password = ""
        InvitationCode = ""
        SharedPassword = ""
    End Sub

    Public Overrides Function ToString() As String
        Return "ExchangeConsumerRegisterRequest"
    End Function

End Class

Friend NotInheritable Class ExchangeConsumer

    Private Sub New()
    End Sub

    ''' <summary>First contact: what certificate does this server show? No byte of envelope is sent.</summary>
    Public Shared Async Function ProbeAsync(server As String, ports As ExchangeConsumerPorts, ct As CancellationToken) As Task(Of ExchangeCertificateInfo)
        Dim address As ExchangeServerAddress = Nothing
        If Not ExchangeServerAddress.TryParse(server, address) Then Throw New ArgumentException("server")
        If TypeOf ports.Transport Is ExchangeTlsTransport Then
            Return Await ExchangeTlsTransport.ProbeAsync(address.Host, address.Port, ct).ConfigureAwait(False)
        End If
        ' an injected transport (a test): connect with no pin and report what it showed
        Using conn As ExchangeTlsConnection = Await ports.Transport.ConnectAsync(address.Host, address.Port, "", ct).ConfigureAwait(False)
            Return New ExchangeCertificateInfo(conn.Fingerprint, conn.Verdict = ExchangeTrustVerdict.PlatformValid, conn.KeyPin)
        End Using
    End Function

    ''' <summary>The default device name for this host: "&lt;machine&gt; (&lt;short program name&gt;)", clipped host-first to 64 (DN-1, DN-2).</summary>
    Public Shared Function DefaultDeviceName(ports As ExchangeConsumerPorts) As String
        Dim machine As String = If(ports IsNot Nothing AndAlso ports.MachineName IsNot Nothing, ports.MachineName.Invoke(), "")
        Dim explicitSuffix As String = If(ports IsNot Nothing AndAlso ports.DeviceNameSuffix IsNot Nothing, ports.DeviceNameSuffix.Trim(), "")
        Dim shortName As String
        If explicitSuffix.Length > 0 Then
            shortName = explicitSuffix
            If shortName.StartsWith("(", StringComparison.Ordinal) AndAlso shortName.EndsWith(")", StringComparison.Ordinal) AndAlso shortName.Length >= 2 Then
                shortName = shortName.Substring(1, shortName.Length - 2).Trim()
            End If
        Else
            shortName = ExchangeDeviceDescription.DefaultShortNameForProduct(ExchangeHost.Current.Product)
        End If
        Return ExchangeDeviceDescription.DefaultName(machine, shortName)
    End Function

    Private Shared Function ProposeEntry(ports As ExchangeConsumerPorts, address As ExchangeServerAddress, login As String,
                                         serverName As String, requestedDeviceName As String, pin As String) As ExchangeEntry
        ' DN-4: an explicitly typed name stays verbatim (trimmed, control chars stripped, clipped to 64).
        ' DN-5: when no name was typed, re-enrolling an existing entry preserves its stored DeviceName.
        Dim typedName As String = ExchangeDeviceDescription.Clip(requestedDeviceName, ExchangeDeviceDescription.MaxDeviceNameLength)
        Dim entry As ExchangeEntry = ports.Entries.Propose(address.ToString(), login, ExchangeDeviceDescription.Clip(serverName, ExchangeDeviceDescription.MaxDeviceNameLength), typedName, pin)
        If entry.DeviceName.Length = 0 Then
            ' DN-5: the same account under another spelling of the address (same login, same certificate pin) keeps its name
            Dim sameAccount As ExchangeEntry = If(pin.Length = 0, Nothing, ports.Entries.Load().Find(
                Function(e) e.DeviceName.Length > 0 AndAlso String.Equals(e.Login, login, StringComparison.OrdinalIgnoreCase) AndAlso
                            String.Equals(e.Pin, pin, StringComparison.OrdinalIgnoreCase)))
            entry = New ExchangeEntry(entry.Id, entry.Server, entry.Login, entry.Pin, entry.Certificate, entry.DeviceId,
                                      If(sameAccount IsNot Nothing, sameAccount.DeviceName, DefaultDeviceName(ports)),
                                      entry.Name, entry.AutoAttach, entry.Seen, entry.KeyPin, entry.AccountKind)
        End If
        Return entry
    End Function

    ''' <summary>True when this entry is not a guest's and holds a valid personal circle. A pure read.</summary>
    Friend Shared Function HoldsPersonalCircle(entry As ExchangeEntry, entries As ExchangeEntryStore) As Boolean
        If entry Is Nothing OrElse entry.IsGuest OrElse entries Is Nothing Then Return False
        Dim store As IExchangeCircleStore = entries.CircleStoreFor(entry.Id)
        If store Is Nothing OrElse Not store.Exists() Then Return False
        Dim state As ExchangeCircleState = Nothing
        If Not store.TryLoad(state) OrElse state Is Nothing Then Return False
        state.Dispose()
        Return True
    End Function

    ''' <summary>True when the program is in personal mode for this entry and the entry holds a circle: `command-v1` is then declared
    ''' whatever the strict switch says (REMOTE-CONTROL rule 32).</summary>
    Friend Shared Function IsPersonalCircleActive(entry As ExchangeEntry, ports As ExchangeConsumerPorts) As Boolean
        Dim mode As IExchangeAccessModeStore = If(ports.AccessModeFor Is Nothing, ports.AccessMode, ports.AccessModeFor.Invoke(entry))
        Return mode IsNot Nothing AndAlso mode.Mode = RemoteControlAccessMode.Personal AndAlso HoldsPersonalCircle(entry, ports.Entries)
    End Function

    ''' <summary>What this device says about itself in `enroll` and `register`: one role, and its key when it has one.</summary>
    Friend Shared Function DescriptionOf(entry As ExchangeEntry, ports As ExchangeConsumerPorts, deviceName As String, kem As String) As ExchangeDeviceDescription
        Return New ExchangeDeviceDescription(entry.DeviceId, deviceName, ExchangeHost.Current.Product,
            ExchangeDeviceDescription.Clip(ports.ProductVersion, 64), ExchangeDeviceDescription.PlatformText(),
            New List(Of String)(ExchangeHost.Current.Roles), "", kem,
            ExchangeCommandDeclaration.Wanted(ports.CommandSwitch, True, IsPersonalCircleActive(entry, ports)))
    End Function

    ''' <summary>After a successful `enroll` or `register`: what the frame declared is recorded for the device id, so a later change of the
    ''' switch is seen as a difference (<see cref="ExchangeCommandDeclaration.IsDue"/>). A result that is not `Enrolled` records nothing.</summary>
    Private Shared Function RecordDeclared(result As ExchangeConsumerEnrollResult, ports As ExchangeConsumerPorts, entry As ExchangeEntry,
                                           description As ExchangeDeviceDescription) As ExchangeConsumerEnrollResult
        If result IsNot Nothing AndAlso result.Outcome = ExchangeConsumerEnrollOutcome.Enrolled AndAlso ports.CommandDeclared IsNot Nothing Then
            ports.CommandDeclared.Record(entry.DeviceId, description.CarriesCommandCapability())
        End If
        Return result
    End Function

    ''' <summary>One attempt under the entry's key: the kept one, or a new one kept first. No key that can be kept, nothing sent. A key made for
    ''' this attempt goes again unless the attempt enrolled; a key that was there before is the device's and stays.</summary>
    Private Shared Async Function WithDeviceKeyAsync(ports As ExchangeConsumerPorts, entry As ExchangeEntry,
                                                     attempt As Func(Of String, Task(Of ExchangeConsumerEnrollResult))) As Task(Of ExchangeConsumerEnrollResult)
        If Not ports.Entries.HasRoomFor(entry.Id) Then
            Return New ExchangeConsumerEnrollResult(ExchangeConsumerEnrollOutcome.TooMany, ExchangeRefusal.Unknown, "", Nothing)
        End If
        Dim store As IExchangeDeviceKeyStore = ports.Entries.DeviceKeysFor(entry.Id)
        Dim created As Boolean = Not store.Exists(entry.DeviceId)
        Dim kem As String
        Using key As ExchangeDeviceKey = ExchangeDeviceKeys.LoadOrCreate(store, entry.DeviceId)
            If key Is Nothing Then
                ports.Log.Invoke("Exchange: the device key could not be kept on this computer - nothing was sent")
                Return New ExchangeConsumerEnrollResult(ExchangeConsumerEnrollOutcome.StoreFailed, ExchangeRefusal.Unknown, "", Nothing)
            End If
            kem = key.Kem
        End Using
        Dim result As ExchangeConsumerEnrollResult = Nothing
        Try
            result = Await attempt.Invoke(kem).ConfigureAwait(False)
            Return result
        Finally
            If created AndAlso (result Is Nothing OrElse result.Outcome <> ExchangeConsumerEnrollOutcome.Enrolled) Then ports.Entries.DropFreshKey(entry.Id, entry.DeviceId)
        End Try
    End Function

    ''' <summary>REGISTER by invitation (226 rule 1): TLS under the invitation string's trust, `register` with the code (or
    ''' the shared password), the chosen login and the password, and the answer `enrolled` stores the SAME entry a sign-in
    ''' stores - same shape, same token store, same pin decision. The request's secrets are wiped whatever happens, and
    ''' the invitation code is left behind nowhere (it crossed the wire once).</summary>
    Public Shared Async Function RegisterAsync(request As ExchangeConsumerRegisterRequest, ports As ExchangeConsumerPorts, ct As CancellationToken) As Task(Of ExchangeConsumerEnrollResult)
        Try
            Dim address As ExchangeServerAddress = Nothing
            Dim login As String = request.Login.Trim()
            Dim hasCode As Boolean = request.InvitationCode.Trim().Length > 0
            Dim hasShared As Boolean = request.SharedPassword.Length > 0
            If Not ExchangeHost.Current.CanRegister OrElse Not ExchangeServerAddress.TryParse(request.Server, address) OrElse login.Length = 0 OrElse
               request.Password.Length = 0 OrElse hasCode = hasShared Then
                Return New ExchangeConsumerEnrollResult(ExchangeConsumerEnrollOutcome.BadInput, ExchangeRefusal.Unknown, "", Nothing)
            End If
            Dim pin As String = If(request.PlatformValid, "", request.TrustedFingerprint)
            If Not request.PlatformValid AndAlso Not ExchangeTrust.IsFingerprint(pin) Then
                Return New ExchangeConsumerEnrollResult(ExchangeConsumerEnrollOutcome.Untrusted, ExchangeRefusal.Unknown, "", Nothing)
            End If

            ' a failed registration leaves nothing behind: the entry is stored only after `enrolled`
            Dim entry As ExchangeEntry = ProposeEntry(ports, address, login, request.ServerName, request.DeviceName, pin)
            Dim platformValid As Boolean = request.PlatformValid
            Dim password As String = request.Password
            Dim invitation As String = request.InvitationCode.Trim()
            Dim sharedPw As String = request.SharedPassword
            request.Wipe()
            Dim outcome As ExchangeConsumerEnrollResult = Nothing
            For attempt As Integer = 0 To 1
                Dim current As ExchangeEntry = entry
                outcome = Await WithDeviceKeyAsync(ports, current, Function(kem) TryRegisterOnceAsync(password, invitation, sharedPw, ports, address, pin, platformValid, current, kem, ct)).ConfigureAwait(False)
                ' a device id already known in another account of the deployment: one fresh id, once (the same item G as a sign-in's)
                If outcome.Outcome = ExchangeConsumerEnrollOutcome.Refused AndAlso outcome.Refusal = ExchangeRefusal.IdCollision AndAlso attempt = 0 Then
                    entry = New ExchangeEntry(entry.Id, entry.Server, entry.Login, entry.Pin, entry.Certificate, ExchangeIds.NewId(), entry.DeviceName, entry.Name, entry.AutoAttach, entry.Seen, entry.KeyPin, entry.AccountKind)
                    Continue For
                End If
                Exit For
            Next
            Return outcome
        Finally
            request.Wipe()
        End Try
    End Function

    Private Shared Async Function TryRegisterOnceAsync(password As String, invitation As String, sharedPw As String, ports As ExchangeConsumerPorts,
                                                       address As ExchangeServerAddress, pin As String, platformValid As Boolean, entry As ExchangeEntry, kem As String, ct As CancellationToken) As Task(Of ExchangeConsumerEnrollResult)
        Dim description As ExchangeDeviceDescription = DescriptionOf(entry, ports, entry.DeviceName, kem)
        Dim register As ExchangeEnvelope = ExchangeMessages.Register(invitation, sharedPw, entry.Login, password, description, ExchangeWire.ProposedKeepaliveSeconds)
        Dim opened As ExchangeOpenResult
        Try
            ' the answer of `register` is `enrolled`, the same frame a sign-in answers with (224 rule 6)
            opened = Await ExchangeSessions.EnrollAsync(ports.Transport, address, pin, register, ct).ConfigureAwait(False)
        Finally
            ' the frame's buffer was overwritten in the writer; the envelope's copies go too
            register.SetText("password", "").SetText("invitation", "").SetText("invitationPassword", "")
        End Try
        Select Case opened.Outcome
            Case ExchangeOpenOutcome.Connected
                ' the completion path is a sign-in's own: a registered entry is stored in the same shape (226 rule 1)
                Dim shim As New ExchangeConsumerEnrollRequest With {.PlatformValid = platformValid, .TrustedFingerprint = pin}
                Return RecordDeclared(Await CompleteAsync(opened, ports, address, shim, pin, entry).ConfigureAwait(False), ports, entry, description)
            Case Else
                Return OpenFailure(opened)
        End Select
    End Function

    ''' <summary>The open outcome of a registration attempt, in the sign-in's own vocabulary (a refusal, a pin mismatch,
    ''' a failed handshake - the same answers the dialog maps to the common sentences of 232).</summary>
    Private Shared Function OpenFailure(opened As ExchangeOpenResult) As ExchangeConsumerEnrollResult
        Select Case opened.Outcome
            Case ExchangeOpenOutcome.Refused
                Return New ExchangeConsumerEnrollResult(ExchangeConsumerEnrollOutcome.Refused, opened.Refusal, opened.Fingerprint, Nothing)
            Case ExchangeOpenOutcome.PinMismatch
                Return New ExchangeConsumerEnrollResult(ExchangeConsumerEnrollOutcome.PinMismatch, ExchangeRefusal.Unknown, opened.Fingerprint, Nothing)
            Case ExchangeOpenOutcome.Untrusted
                Return New ExchangeConsumerEnrollResult(ExchangeConsumerEnrollOutcome.Untrusted, ExchangeRefusal.Unknown, opened.Fingerprint, Nothing)
            Case ExchangeOpenOutcome.TlsFailed
                Return New ExchangeConsumerEnrollResult(ExchangeConsumerEnrollOutcome.TlsFailed, ExchangeRefusal.Unknown, opened.Fingerprint, Nothing)
            Case ExchangeOpenOutcome.Network
                Return New ExchangeConsumerEnrollResult(ExchangeConsumerEnrollOutcome.Network, ExchangeRefusal.Unknown, opened.Fingerprint, Nothing)
            Case ExchangeOpenOutcome.TimedOut
                Return New ExchangeConsumerEnrollResult(ExchangeConsumerEnrollOutcome.TimedOut, ExchangeRefusal.Unknown, opened.Fingerprint, Nothing)
            Case ExchangeOpenOutcome.Unanswered
                Return New ExchangeConsumerEnrollResult(ExchangeConsumerEnrollOutcome.Unanswered, ExchangeRefusal.Unknown, opened.Fingerprint, Nothing)
            Case ExchangeOpenOutcome.Cancelled
                Return New ExchangeConsumerEnrollResult(ExchangeConsumerEnrollOutcome.Cancelled, ExchangeRefusal.Unknown, opened.Fingerprint, Nothing)
            Case Else
                Return New ExchangeConsumerEnrollResult(ExchangeConsumerEnrollOutcome.Protocol, ExchangeRefusal.Unknown, opened.Fingerprint, Nothing)
        End Select
    End Function
    ''' <summary>The quick join, steps 2-4. The request's password is wiped whatever happens.</summary>
    Public Shared Async Function EnrollAsync(request As ExchangeConsumerEnrollRequest, ports As ExchangeConsumerPorts, ct As CancellationToken) As Task(Of ExchangeConsumerEnrollResult)
        Try
            Dim address As ExchangeServerAddress = Nothing
            Dim login As String = request.Login.Trim()
            Dim hasPassword As Boolean = request.Password.Length > 0
            Dim hasCode As Boolean = request.PairingCode.Trim().Length > 0
            If Not ExchangeServerAddress.TryParse(request.Server, address) OrElse login.Length = 0 OrElse hasPassword = hasCode Then
                Return New ExchangeConsumerEnrollResult(ExchangeConsumerEnrollOutcome.BadInput, ExchangeRefusal.Unknown, "", Nothing)
            End If
            Dim pin As String = If(request.PlatformValid, "", request.TrustedFingerprint)
            If Not request.PlatformValid AndAlso Not ExchangeTrust.IsFingerprint(pin) Then
                Return New ExchangeConsumerEnrollResult(ExchangeConsumerEnrollOutcome.Untrusted, ExchangeRefusal.Unknown, "", Nothing)
            End If

            ' a failed enrollment leaves nothing behind: the entry is stored only after `enrolled`
            Dim entry As ExchangeEntry = ProposeEntry(ports, address, login, request.ServerName, request.DeviceName, pin)
            Dim existingEntry As ExchangeEntry = ports.Entries.Find(entry.Id)
            Dim priorOwnDeviceIds As New List(Of String)()
            Dim retiredIds As IReadOnlyList(Of String) = ports.Entries.RetiredDeviceIdsFor(address.ToString(), login, pin)
            Dim isExistingRetired As Boolean = existingEntry IsNot Nothing AndAlso retiredIds IsNot Nothing AndAlso
                                               retiredIds.Contains(existingEntry.DeviceId, StringComparer.Ordinal)
            ' Mint a fresh (deviceId, e2eKey) when explicitly forced (circle re-join), when the existing id was retired (item KC),
            ' or when a one-time pairing code enroll finds the local key gone.
            If existingEntry IsNot Nothing AndAlso
               (request.ForceFreshDeviceId OrElse isExistingRetired OrElse
                (hasCode AndAlso Not ports.Entries.DeviceKeysFor(entry.Id).Exists(entry.DeviceId))) Then
                priorOwnDeviceIds.Add(entry.DeviceId)
                entry = New ExchangeEntry(entry.Id, entry.Server, entry.Login, entry.Pin, entry.Certificate, ExchangeIds.NewId(), entry.DeviceName, entry.Name, entry.AutoAttach, entry.Seen, entry.KeyPin, entry.AccountKind)
            End If
            ' the field is cleared now; the one frame (and a retry after `id-collision`) is built from this local, which lives to the end of the call
            Dim password As String = request.Password
            Dim pairingCode As String = request.PairingCode.Trim().ToUpperInvariant()
            request.Wipe()
            Dim outcome As ExchangeConsumerEnrollResult = Nothing
            For attempt As Integer = 0 To 1
                Dim current As ExchangeEntry = entry
                outcome = Await WithDeviceKeyAsync(ports, current, Function(kem) TryEnrollOnceAsync(password, pairingCode, request, ports, address, pin, current, kem, priorOwnDeviceIds, ct)).ConfigureAwait(False)
                ' item G: a device id that is enrolled in another account of the deployment - one fresh id, once (a second is shown)
                If outcome.Outcome = ExchangeConsumerEnrollOutcome.Refused AndAlso outcome.Refusal = ExchangeRefusal.IdCollision AndAlso attempt = 0 Then
                    If existingEntry IsNot Nothing AndAlso Not priorOwnDeviceIds.Contains(entry.DeviceId) Then
                        priorOwnDeviceIds.Add(entry.DeviceId)
                    End If
                    entry = New ExchangeEntry(entry.Id, entry.Server, entry.Login, entry.Pin, entry.Certificate, ExchangeIds.NewId(), entry.DeviceName, entry.Name, entry.AutoAttach, entry.Seen, entry.KeyPin, entry.AccountKind)
                    Continue For
                End If
                Exit For
            Next
            Return outcome
        Finally
            request.Wipe()
        End Try
    End Function

    Private Shared Async Function TryEnrollOnceAsync(password As String, pairingCode As String, request As ExchangeConsumerEnrollRequest, ports As ExchangeConsumerPorts, address As ExchangeServerAddress,
                                                     pin As String, entry As ExchangeEntry, kem As String, priorOwnDeviceIds As IReadOnlyList(Of String), ct As CancellationToken) As Task(Of ExchangeConsumerEnrollResult)
        ' the one role of this device: it enrols, lists, attaches and opens a tunnel with nothing else on the machine
        Dim description As ExchangeDeviceDescription = DescriptionOf(entry, ports, entry.DeviceName, kem)
        Dim enroll As ExchangeEnvelope = ExchangeMessages.Enroll(entry.Login, password, pairingCode, description, ExchangeWire.ProposedKeepaliveSeconds)
        Dim transport As IExchangeTransport = If(Not request.PlatformValid AndAlso ExchangeTrust.IsFingerprint(request.TrustedKeyPin),
                                                 New ExchangeRenewalTransport(ports.Transport, pin, request.TrustedKeyPin, Sub(leaf, key) Return),
                                                 ports.Transport)
        Dim opened As ExchangeOpenResult
        Try
            opened = Await ExchangeSessions.EnrollAsync(transport, address, pin, enroll, ct).ConfigureAwait(False)
        Finally
            ' the frame's buffer was overwritten in the writer; the envelope's copy of the secrets goes too
            enroll.SetText("password", "").SetText("pairingCode", "")
        End Try

        Select Case opened.Outcome
            Case ExchangeOpenOutcome.Connected
                Return RecordDeclared(Await CompleteAsync(opened, ports, address, request, pin, entry, priorOwnDeviceIds).ConfigureAwait(False), ports, entry, description)
            Case ExchangeOpenOutcome.Refused
                Return New ExchangeConsumerEnrollResult(ExchangeConsumerEnrollOutcome.Refused, opened.Refusal, opened.Fingerprint, Nothing)
            Case ExchangeOpenOutcome.PinMismatch
                Return New ExchangeConsumerEnrollResult(ExchangeConsumerEnrollOutcome.PinMismatch, ExchangeRefusal.Unknown, opened.Fingerprint, Nothing)
            Case ExchangeOpenOutcome.Untrusted
                Return New ExchangeConsumerEnrollResult(ExchangeConsumerEnrollOutcome.Untrusted, ExchangeRefusal.Unknown, opened.Fingerprint, Nothing)
            Case ExchangeOpenOutcome.TlsFailed
                Return New ExchangeConsumerEnrollResult(ExchangeConsumerEnrollOutcome.TlsFailed, ExchangeRefusal.Unknown, opened.Fingerprint, Nothing)
            Case ExchangeOpenOutcome.Network
                Return New ExchangeConsumerEnrollResult(ExchangeConsumerEnrollOutcome.Network, ExchangeRefusal.Unknown, opened.Fingerprint, Nothing)
            Case ExchangeOpenOutcome.TimedOut
                Return New ExchangeConsumerEnrollResult(ExchangeConsumerEnrollOutcome.TimedOut, ExchangeRefusal.Unknown, opened.Fingerprint, Nothing)
            Case ExchangeOpenOutcome.Unanswered
                Return New ExchangeConsumerEnrollResult(ExchangeConsumerEnrollOutcome.Unanswered, ExchangeRefusal.Unknown, opened.Fingerprint, Nothing)
            Case ExchangeOpenOutcome.Cancelled
                Return New ExchangeConsumerEnrollResult(ExchangeConsumerEnrollOutcome.Cancelled, ExchangeRefusal.Unknown, opened.Fingerprint, Nothing)
            Case Else
                Return New ExchangeConsumerEnrollResult(ExchangeConsumerEnrollOutcome.Protocol, ExchangeRefusal.Unknown, opened.Fingerprint, Nothing)
        End Select
    End Function

    Private Shared Async Function CompleteAsync(opened As ExchangeOpenResult, ports As ExchangeConsumerPorts, address As ExchangeServerAddress,
                                                request As ExchangeConsumerEnrollRequest, pin As String, entry As ExchangeEntry,
                                                Optional priorOwnDeviceIds As IReadOnlyList(Of String) = Nothing) As Task(Of ExchangeConsumerEnrollResult)
        Using opened
            Dim token As String = opened.Welcome.Text("deviceToken")
            If Not ExchangeIds.IsValidToken(token) Then
                Return New ExchangeConsumerEnrollResult(ExchangeConsumerEnrollOutcome.Protocol, ExchangeRefusal.Unknown, opened.Fingerprint, Nothing)
            End If
            Dim kind As ExchangeCertificateKind = If(request.PlatformValid, ExchangeCertificateKind.CaSigned, ExchangeCertificateKind.Pinned)
            Dim storedPin As String = If(request.PlatformValid, "", If(ExchangeTrust.IsFingerprint(opened.Fingerprint), opened.Fingerprint, pin))
            Dim stored As New ExchangeEntry(entry.Id, entry.Server, entry.Login, storedPin, kind, entry.DeviceId, entry.DeviceName,
                                            entry.Name, entry.AutoAttach, entry.Seen, If(request.PlatformValid, "", opened.KeyPin), opened.Welcome.Text("accountKind"))
            ' the token first, the entry last: a stored entry without its token is a worse state than a token without an entry
            If Not ports.Entries.HasRoomFor(entry.Id) Then
                Return New ExchangeConsumerEnrollResult(ExchangeConsumerEnrollOutcome.TooMany, ExchangeRefusal.Unknown, opened.Fingerprint, Nothing)
            End If
            If Not ports.Entries.TokenStoreFor(entry.Id).Save(entry.DeviceId, token) Then
                ports.Log.Invoke("Exchange: enrolled, but the token could not be stored under DPAPI")
                Return New ExchangeConsumerEnrollResult(ExchangeConsumerEnrollOutcome.StoreFailed, ExchangeRefusal.Unknown, opened.Fingerprint, Nothing)
            End If
            If Not ports.Entries.Upsert(stored) Then
                ports.Entries.TokenStoreFor(entry.Id).Delete()
                Return New ExchangeConsumerEnrollResult(ExchangeConsumerEnrollOutcome.StoreFailed, ExchangeRefusal.Unknown, opened.Fingerprint, Nothing)
            End If

            ' signed in again: whatever the person declined before is over (the same-PC join never gets here while it is declined)
            ports.Entries.SetLocalJoinDeclined(False)

            ' Retire only device ids that this installation itself recorded for this account (never match by deviceName).
            Dim toRetire As New HashSet(Of String)(StringComparer.Ordinal)
            If priorOwnDeviceIds IsNot Nothing Then
                For Each id As String In priorOwnDeviceIds
                    If ExchangeIds.IsValidId(id) AndAlso Not String.Equals(id, stored.DeviceId, StringComparison.Ordinal) Then
                        toRetire.Add(id)
                    End If
                Next
            End If
            Dim duplicates As List(Of ExchangeEntry) = ports.Entries.FindAllByAccount(stored.Server, stored.Login, stored.Pin, stored.KeyPin).
                FindAll(Function(e) Not String.Equals(e.Id, stored.Id, StringComparison.Ordinal))
            For Each dup As ExchangeEntry In duplicates
                If ExchangeIds.IsValidId(dup.DeviceId) AndAlso Not String.Equals(dup.DeviceId, stored.DeviceId, StringComparison.Ordinal) Then
                    toRetire.Add(dup.DeviceId)
                End If
            Next
            For Each retiredId As String In ports.Entries.RetiredDeviceIdsFor(stored.Server, stored.Login, stored.Pin)
                If ExchangeIds.IsValidId(retiredId) AndAlso Not String.Equals(retiredId, stored.DeviceId, StringComparison.Ordinal) Then
                    toRetire.Add(retiredId)
                End If
            Next
            For Each oldId As String In toRetire
                Try
                    Using cts As New CancellationTokenSource(1500)
                        Await opened.Writer.WriteAsync(ExchangeMessages.Revoke(oldId), cts.Token).ConfigureAwait(False)
                    End Using
                    ports.Log.Invoke("Exchange: retired prior own device " & ExchangeIds.ForLog(oldId))
                Catch ex As Exception When TypeOf ex Is OperationCanceledException OrElse TypeOf ex Is System.IO.IOException OrElse TypeOf ex Is ExchangeWireException OrElse TypeOf ex Is ObjectDisposedException
                End Try
            Next
            For Each dup As ExchangeEntry In duplicates
                ports.Entries.Remove(dup.Id, rememberForRetire:=False)
            Next
            If priorOwnDeviceIds IsNot Nothing Then
                Dim keyStore As IExchangeDeviceKeyStore = ports.Entries.DeviceKeysFor(stored.Id)
                For Each oldId As String In priorOwnDeviceIds
                    If ExchangeIds.IsValidId(oldId) AndAlso Not String.Equals(oldId, stored.DeviceId, StringComparison.Ordinal) Then
                        Try : keyStore.Delete(oldId) : Catch : End Try
                    End If
                Next
            End If
            ports.Entries.ClearRetiredDeviceIdsFor(stored.Server, stored.Login, stored.Pin)

            ' this stream only enrolled: the viewer opens a control stream when a view is open, not before
            Try
                Using cts As New CancellationTokenSource(1500)
                    Await opened.Writer.WriteAsync(ExchangeMessages.Simple(ExchangeEnvelopeTypes.Bye), cts.Token).ConfigureAwait(False)
                End Using
            Catch ex As Exception When TypeOf ex Is OperationCanceledException OrElse TypeOf ex Is System.IO.IOException OrElse TypeOf ex Is ExchangeWireException OrElse TypeOf ex Is ObjectDisposedException
            End Try
            ports.Log.Invoke("Exchange: enrolled as device " & ExchangeIds.ForLog(entry.DeviceId))
            Return New ExchangeConsumerEnrollResult(ExchangeConsumerEnrollOutcome.Enrolled, ExchangeRefusal.Unknown, opened.Fingerprint, stored)
        End Using
    End Function

End Class
#End If
