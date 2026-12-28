Option Strict On

Imports System.Net
Imports System.Security
Imports System.Threading

''' <summary>The decisions of the exchange sign-in, without a control (structure/sm-account.md 7.1, N-7).
''' Used by Exchange_Account_Form until 13-K and by SignInDialog.
'''
''' Moved out of Exchange_Account_Form (ticket FMSWIN-0402, part 13-A1): the string reading, the first-contact probe, the trust
''' state, the replace test, the enrol-or-register request and the diagnosis context. The order of the steps is the guard: the
''' password never leaves the caller before a certificate has been vouched for, and no secret is ever written to a log.
''' A plain class: no System.Windows.Forms and no System.Windows type.</summary>
Friend NotInheritable Class AccountSignInFlow

    Friend Const ModePassword As String = "password"
    Friend Const ModeCode As String = "code"
    Friend Const ModeInvitationWord As String = "invitation-word"

    Friend Enum Field
        None = 0
        ConnectionString = 1
        Server = 2
        Trust = 3
        Secret = 4
        InvitationWord = 5
    End Enum

    ''' <summary>What a sign-in came to. A refusal names the row it belongs to; nothing secret is held here.</summary>
    Friend NotInheritable Class Outcome
        Friend ReadOnly Property Succeeded As Boolean
        ''' <summary>The sentence of the refusal; Nothing when Succeeded. For a pin mismatch of a string it is the two-fingerprint
        ''' notice (at the string row), otherwise the line of the failure.</summary>
        Friend ReadOnly Property Refusal As String
        Friend ReadOnly Property At As Field
        ''' <summary>Step 1 of 7.1 Save: a probe was taken and is shown; the person has to vouch for it first.</summary>
        Friend ReadOnly Property NeedsTrust As Boolean
        ''' <summary>The pin-mismatch notice (rule 3: both fingerprints, nothing was sent) when the string named a leaf and the
        ''' server presented another; "" otherwise. The old window shows it in a box and the failure line besides.</summary>
        Friend ReadOnly Property PinNotice As String
        ''' <summary>The line of a failed enrol or register, always set for a failure that came from the agent; "" otherwise.</summary>
        Friend ReadOnly Property FailureLine As String

        Friend Sub New(succeeded As Boolean, refusal As String, at As Field, needsTrust As Boolean,
                       Optional pinNotice As String = "", Optional failureLine As String = "")
            Me.Succeeded = succeeded
            Me.Refusal = refusal
            Me.At = at
            Me.NeedsTrust = needsTrust
            Me.PinNotice = If(pinNotice, "")
            Me.FailureLine = If(failureLine, "")
        End Sub

        Friend Shared Function Applied() As Outcome
            Return New Outcome(True, Nothing, Field.None, False)
        End Function

        Friend Shared Function Refused(text As String, at As Field, Optional needsTrust As Boolean = False) As Outcome
            Return New Outcome(False, text, at, needsTrust)
        End Function
    End Class

    Private ReadOnly _agent As ExchangeDeviceAgent
    Private ReadOnly _held As ExchangeDeviceStatus
    Private ReadOnly _probeSource As Func(Of String, CancellationToken, Task(Of ExchangeCertificateInfo))
    Private _probe As ExchangeCertificateInfo
    Private _pinnedFromString As String = ""
    Private _trusted As Boolean
    Private _register As Boolean
    Private _invitationCode As String = ""
    Private _loginHintApplied As String = ""
    Private _lastDiagnosisMessage As ConnectionDiagnosisMessage
    Private _lastServer As String = ""
    Private _observed As Boolean
    Private _observedServer As String = ""
    Private _observedString As String = ""

    ''' <summary>The flow of one sign-in. <paramref name="agent"/> does the network; <paramref name="held"/> is the status the
    ''' window opened with. A live agent is asked again at the moment of the decision (ReplacesHeld), so the answer is never older
    ''' than the click; without an agent <paramref name="held"/> decides.</summary>
    Friend Sub New(agent As ExchangeDeviceAgent, held As ExchangeDeviceStatus)
        Me.New(agent, held, Nothing)
    End Sub

    ''' <summary>The same, with the certificate fetch replaced (tests only: nothing is contacted).</summary>
    Friend Sub New(agent As ExchangeDeviceAgent, held As ExchangeDeviceStatus,
                   probe As Func(Of String, CancellationToken, Task(Of ExchangeCertificateInfo)))
        _agent = agent
        _held = held
        _probeSource = probe
    End Sub

    ''' <summary>What the first contact showed; Nothing until probed (or until the string pinned a leaf).</summary>
    Friend ReadOnly Property Probe As ExchangeCertificateInfo
        Get
            Return _probe
        End Get
    End Property

    ''' <summary>The fingerprint the pasted string named (the trust anchor, no prompt); "" when it named none.</summary>
    Friend ReadOnly Property PinnedFromString As String
        Get
            Return _pinnedFromString
        End Get
    End Property

    ''' <summary>The certificate may carry the password: platform-valid, pinned by the string, or explicitly vouched for.</summary>
    Friend Property Trusted As Boolean
        Get
            Return _trusted
        End Get
        Set(value As Boolean)
            _trusted = value
        End Set
    End Property

    ''' <summary>The string carried an invitation (:351): the password is the account's new one.</summary>
    Friend ReadOnly Property Register As Boolean
        Get
            Return _register
        End Get
    End Property

    ''' <summary>The one-time code of the invitation: a secret holder, "" outside the register mode. Never logged.</summary>
    Friend ReadOnly Property InvitationCode As String
        Get
            Return _invitationCode
        End Get
    End Property

    ''' <summary>The row of the common message table the last failure read as; Nothing until a failure.</summary>
    Friend ReadOnly Property LastDiagnosisMessage As ConnectionDiagnosisMessage
        Get
            Return _lastDiagnosisMessage
        End Get
    End Property

    ''' <summary>The server of that failure.</summary>
    Friend ReadOnly Property LastServer As String
        Get
            Return _lastServer
        End Get
    End Property

    ''' <summary>The login the window opened with counts as an applied hint, so the string's own hint may replace it (:175).</summary>
    Friend Sub SeedLoginHint(presetLogin As String)
        _loginHintApplied = If(presetLogin, "")
    End Sub

    ''' <summary>OnStringChanged :328-351: classify, fill the hints, set Register; Nothing for an empty text. A new hand-off is a
    ''' new trust decision even when its endpoint text is unchanged, so the probe is forgotten first, and a string that no longer
    ''' carries an invitation leaves the register mode. A refused text comes back as it is classified (Kind Refused).</summary>
    Friend Function ReadString(text As String) As ExchangeConnectInput
        Dim input As ExchangeConnectInput = ExchangeConnectInput.Classify(text)
        ForgetProbe()
        LeaveRegister()
        _observed = True
        _observedString = If(text, "")
        If input.Kind = ExchangeConnectInputKind.Empty Then Return Nothing
        If input.Kind = ExchangeConnectInputKind.Refused Then Return input
        ' 226 rule 1: an invitation string offers the REGISTRATION. The code is a secret holder: it lives here and nowhere after.
        If input.HasInvitation Then
            _register = True
            _invitationCode = input.Value.Invitation
        End If
        If input.HasPin Then
            ' the string's fp is the trust anchor: nothing to compare by hand, a different leaf is refused at enrollment
            _pinnedFromString = input.Value.Fingerprint
            _probe = New ExchangeCertificateInfo(_pinnedFromString, False)
            _trusted = True
        End If
        Return input
    End Function

    ''' <summary>OnServerChanged :315-324: a new hand-off is a new trust decision.</summary>
    Friend Sub ForgetProbe()
        _pinnedFromString = ""
        _probe = Nothing
        _trusted = False
    End Sub

    ''' <summary>The old window also leaves the register mode when the server text changes (ApplyRegisterMode("")).</summary>
    Friend Sub LeaveRegister()
        _register = False
        _invitationCode = ""
    End Sub

    ''' <summary>Nothing secret outlives the window: the invitation code goes.</summary>
    Friend Sub Wipe()
        _invitationCode = ""
        _register = False
    End Sub

    ''' <summary>Called on every draft change by the D5: ForgetProbe when the server or the string differs from the last call (the
    ''' D5 has no per-row change event). The first call only records what the draft holds.</summary>
    Friend Sub Observe(server As String, connectionString As String)
        Dim s As String = If(server, "")
        Dim c As String = If(connectionString, "")
        If _observed AndAlso (Not String.Equals(s, _observedServer, StringComparison.Ordinal) OrElse
                              Not String.Equals(c, _observedString, StringComparison.Ordinal)) Then
            ForgetProbe()
        End If
        _observed = True
        _observedServer = s
        _observedString = c
    End Sub

    ''' <summary>The si-trust box changed: Trusted becomes True only for the fingerprint of the probe shown at that moment (K-16
    ''' fallback: a box the kit cannot reset never vouches for a later probe, because a later probe starts untrusted).</summary>
    Friend Sub TrustTicked(ticked As Boolean)
        If _probe Is Nothing Then Return
        If ticked Then
            _trusted = True
        Else
            _trusted = _probe.PlatformValid OrElse _pinnedFromString.Length > 0
        End If
    End Sub

    ''' <summary>The typed server, or the string's host:port when the box is empty (K-16: the string cannot fill the row).</summary>
    Friend Function ServerFor(typed As String, input As ExchangeConnectInput) As String
        Dim t As String = If(typed, "").Trim()
        If t.Length > 0 Then Return t
        If input IsNot Nothing AndAlso input.Value IsNot Nothing Then Return input.Value.Endpoint
        Return ""
    End Function

    ''' <summary>The typed login, or the string's login hint when the box is empty or still holds the earlier hint (:342-345).</summary>
    Friend Function LoginFor(typed As String, input As ExchangeConnectInput) As String
        Dim t As String = If(typed, "")
        If input IsNot Nothing AndAlso input.Value IsNot Nothing AndAlso input.Value.Login.Length > 0 AndAlso
           (t.Length = 0 OrElse String.Equals(t, _loginHintApplied, StringComparison.Ordinal)) Then
            _loginHintApplied = input.Value.Login
            Return input.Value.Login
        End If
        Return t
    End Function

    ''' <summary>The probe of :472-481. Returns Nothing when the certificate is taken (platform-valid or pinned by the string) or
    ''' needs the person's trust (see NeedsTrust); otherwise the refusal text (TableText(ConnectFailureRow(..))). A cancelled
    ''' fetch throws OperationCanceledException and leaves the state as it was.</summary>
    Friend Async Function ProbeAsync(server As String, ct As CancellationToken) As Task(Of String)
        If _probe IsNot Nothing Then Return Nothing
        Dim target As String = If(server, "").Trim()
        Dim address As ExchangeServerAddress = Nothing
        If Not ExchangeServerAddress.TryParse(target, address) Then
            Return Localization.T("Проверьте адрес сервера, логин и пароль или код.")
        End If
        Try
            Dim info As ExchangeCertificateInfo
            If _probeSource IsNot Nothing Then
                info = Await _probeSource(target, ct)
            Else
                info = Await _agent.ProbeCertificateAsync(target, ct)
            End If
            _probe = info
            ' the system trusts it: recorded as such, nothing to pin, nothing to compare; any other leaf waits for the person
            _trusted = info IsNot Nothing AndAlso info.PlatformValid
            Return Nothing
        Catch ex As ExchangeConnectException
            _probe = Nothing
            _trusted = False
            _lastDiagnosisMessage = ConnectFailureRow(ex.Failure)
            _lastServer = target
            Return ExchangeDeviceText.TableText(_lastDiagnosisMessage)
        End Try
    End Function

    ''' <summary>A probe that is neither valid nor pinned: the person has to vouch for its fingerprint.</summary>
    Friend Function NeedsTrust() As Boolean
        Return _probe IsNot Nothing AndAlso Not _probe.PlatformValid AndAlso _pinnedFromString.Length = 0
    End Function

    ''' <summary>The current account status (live agent when present, else the snapshot the flow opened with).</summary>
    Friend Function HeldStatus() As ExchangeDeviceStatus
        Return If(_agent IsNot Nothing, _agent.GetStatus(), _held)
    End Function

    ''' <summary>:567-569: the device holds another server or login.</summary>
    Friend Function ReplacesHeld(server As String, login As String) As Boolean
        Dim held As ExchangeDeviceStatus = If(_agent IsNot Nothing, _agent.GetStatus(), _held)
        If held Is Nothing OrElse Not held.Configured Then Return False
        Return Not (String.Equals(held.Server, If(server, "").Trim(), StringComparison.OrdinalIgnoreCase) AndAlso
                    String.Equals(held.Login, If(login, "").Trim(), StringComparison.OrdinalIgnoreCase))
    End Function

    ''' <summary>The si-replace-note sentence (structure 7.1): the facts of ExchangeJoinText.ReplaceQuestion :44 as a statement,
    ''' not a question (part 13-E1). The three values are addresses and a login, kept left to right. The old window does not call
    ''' this member.</summary>
    Friend Function ReplaceNote(server As String, login As String) As String
        Dim held As ExchangeDeviceStatus = If(_agent IsNot Nothing, _agent.GetStatus(), _held)
        Dim heldServer As String = If(held IsNot Nothing, held.Server, "")
        Dim heldLogin As String = If(held IsNot Nothing, held.Login, "")
        Return Localization.TF("Это устройство уже подключено к серверу обмена {0} как {1}. Вход на {2} выведет его оттуда: публикация там прекратится, а папки, их пароль и QR-коды не изменятся.",
                               Localization.LtrValue(heldServer), Localization.LtrValue(heldLogin),
                               Localization.LtrValue(If(server, "").Trim()))
    End Function

    ''' <summary>OnSignInClicked :548-650 in the order of 7.1 Save steps 1-5. mode is "password", "code", or "invitation-word";
    ''' secrets are converted only inside the request and wiped in Finally (the SecureStrings are disposed here: they are spent).
    ''' A cancelled call throws OperationCanceledException.</summary>
    Friend Async Function SignInAsync(server As String, login As String, mode As String, secret As SecureString,
                                      deviceName As String, publishNow As Boolean, autostart As Boolean,
                                      leaveHeldFirst As Boolean, ct As CancellationToken,
                                      Optional invitationWord As SecureString = Nothing) As Task(Of Outcome)
        Dim plain As String = ""
        Dim plainWord As String = ""
        Dim enroll As ExchangeEnrollRequest = Nothing
        Dim registerRequest As ExchangeRegisterRequest = Nothing
        Try
            Dim target As String = If(server, "").Trim()
            Dim name As String = If(login, "").Trim()
            Dim hasStringInvitation As Boolean = _register
            Dim useSharedWord As Boolean = String.Equals(mode, ModeInvitationWord, StringComparison.Ordinal) OrElse invitationWord IsNot Nothing
            Dim isRegistering As Boolean = hasStringInvitation OrElse useSharedWord
            If hasStringInvitation AndAlso useSharedWord Then
                Return Outcome.Refused(Localization.T("Строка уже содержит приглашение: слово-приглашение не нужно."), Field.InvitationWord)
            End If
            If String.Equals(mode, ModeCode, StringComparison.Ordinal) AndAlso invitationWord IsNot Nothing Then
                Return Outcome.Refused(Localization.T("Проверьте адрес сервера, логин и пароль или код."), Field.InvitationWord)
            End If
            Dim address As ExchangeServerAddress = Nothing
            If Not ExchangeServerAddress.TryParse(target, address) Then
                Return Outcome.Refused(Localization.T("Проверьте адрес сервера, логин и пароль или код."), Field.Server)
            End If
            If name.Length = 0 OrElse secret Is Nothing OrElse secret.Length = 0 Then
                Return Outcome.Refused(Localization.T("Проверьте адрес сервера, логин и пароль или код."), Field.None)
            End If
            If useSharedWord AndAlso (invitationWord Is Nothing OrElse invitationWord.Length = 0) Then
                Return Outcome.Refused(Localization.T("Введите слово-приглашение."), Field.InvitationWord)
            End If

            ' 1. no probe yet: take it, and stop for the person's trust unless the platform or the string already vouched for it
            Dim tookProbe As Boolean = _probe Is Nothing
            If tookProbe Then
                Dim failed As String = Await ProbeAsync(target, ct)
                If failed IsNot Nothing Then Return Outcome.Refused(failed, Field.Server)
            End If
            If Not _trusted Then
                Return Outcome.Refused(Localization.T("Сервер не подтверждён. Отметьте согласие на доверие серверу и повторите вход."), Field.Trust, tookProbe)
            End If

            ' the replace step: leaving the first server runs before anything of this account is sent
            Dim heldBefore As ExchangeDeviceStatus = If(_agent IsNot Nothing, _agent.GetStatus(), _held)
            Dim holdsEntryForTarget As Boolean = Not leaveHeldFirst AndAlso heldBefore IsNot Nothing AndAlso heldBefore.Configured AndAlso
                                                 String.Equals(heldBefore.Server, target, StringComparison.OrdinalIgnoreCase)
            If leaveHeldFirst AndAlso _agent IsNot Nothing Then Await _agent.LeaveAccountAsync(ct)

            ' 2/3. the secret is taken only now, and lives in a string only as long as the request holds it
            plain = New NetworkCredential(String.Empty, secret).Password
            If useSharedWord Then
                plainWord = New NetworkCredential(String.Empty, invitationWord).Password
                If plainWord.Length = 0 Then
                    Return Outcome.Refused(Localization.T("Введите слово-приглашение."), Field.InvitationWord)
                End If
            End If
            Dim result As ExchangeEnrollResult
            If isRegistering Then
                registerRequest = New ExchangeRegisterRequest With {
                    .Server = target, .Login = name, .DeviceName = deviceName,
                    .PlatformValid = _probe.PlatformValid, .AcceptedFingerprint = _probe.Fingerprint,
                    .InvitationCode = If(hasStringInvitation, _invitationCode, ""),
                    .SharedPassword = If(useSharedWord, plainWord, ""),
                    .Password = plain}
                plain = ""
                plainWord = ""
                result = Await _agent.RegisterAsync(registerRequest, ct)
            Else
                enroll = New ExchangeEnrollRequest With {
                    .Server = target, .Login = name, .DeviceName = deviceName,
                    .PlatformValid = _probe.PlatformValid, .AcceptedFingerprint = _probe.Fingerprint}
                If String.Equals(mode, ModeCode, StringComparison.Ordinal) Then enroll.PairingCode = plain Else enroll.Password = plain
                plain = ""
                result = Await _agent.EnrollAsync(enroll, ct)
            End If

            ' 4. enrolled: apply the two options exactly as the window did
            If result.Outcome = ExchangeEnrollOutcome.Enrolled Then
                ' publishing is the person's explicit choice, made in the sign-in; it is recorded only now that there is an account
                If publishNow AndAlso _agent.Publisher IsNot Nothing Then
                    _agent.Publisher.Settings.SetPublishShares(True)
                    _agent.Publisher.Notify()
                End If
                If autostart Then
                    Try
                        AutostartManager.SetEnabled(True)
                    Catch ex As Exception When TypeOf ex Is InvalidOperationException OrElse TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is SecurityException
                        AppFileLogger.WriteLine("Exchange sign-in: the autostart choice could not be applied - " & ex.GetType().Name)
                    End Try
                End If
                Return Outcome.Applied()
            End If

            ' 5. anything else: the string named a leaf and the server presented another - both fingerprints, nothing pinned, no
            ' password sent (rule 3)
            Dim isNotNamed As Boolean = _pinnedFromString.Length > 0 AndAlso Not holdsEntryForTarget
            Dim pinNotice As String = ""
            If result.Outcome = ExchangeEnrollOutcome.PinMismatch AndAlso _pinnedFromString.Length > 0 Then
                pinNotice = ExchangeJoinText.PinMismatch(_pinnedFromString, result.Fingerprint, isNotNamed)
            End If
            ' a certificate that changed between the check and the sign-in is a new first contact
            If result.Outcome = ExchangeEnrollOutcome.PinMismatch OrElse result.Outcome = ExchangeEnrollOutcome.Untrusted Then ForgetProbe()
            ' the row of the common message table the failure reads as (item CZ): the diagnosis walks it
            Dim oneTimeCode As Boolean = Not isRegistering AndAlso String.Equals(mode, ModeCode, StringComparison.Ordinal)
            If result.Outcome = ExchangeEnrollOutcome.PinMismatch AndAlso isNotNamed Then
                _lastDiagnosisMessage = ConnectionDiagnosisMessages.CertificateNotNamed
            Else
                _lastDiagnosisMessage = ExchangeDeviceText.EnrollRow(result, oneTimeCode)
                If _lastDiagnosisMessage Is Nothing Then
                    _lastDiagnosisMessage = If(result.Outcome = ExchangeEnrollOutcome.Untrusted,
                                               ConnectionDiagnosisMessages.CertificateChanged, ConnectionDiagnosisMessages.UnreachableServer)
                End If
            End If
            _lastServer = target
            Dim line As String = If(isRegistering, ExchangeJoinText.RegisterFailure(result), ExchangeDeviceText.EnrollFailure(result, oneTimeCode))
            If pinNotice.Length > 0 Then Return New Outcome(False, pinNotice, Field.ConnectionString, False, pinNotice, line)
            Dim failureField As Field = If(useSharedWord AndAlso result.Outcome = ExchangeEnrollOutcome.Refused AndAlso result.Refusal = ExchangeRefusal.InvitationInvalid,
                                           Field.InvitationWord, Field.Secret)
            Return New Outcome(False, line, failureField, False, "", line)
        Finally
            plain = ""
            plainWord = ""
            If enroll IsNot Nothing Then enroll.Wipe()
            If registerRequest IsNot Nothing Then registerRequest.Wipe()
            Try
                If secret IsNot Nothing Then secret.Dispose()
            Catch ex As ObjectDisposedException
            End Try
            Try
                If invitationWord IsNot Nothing Then invitationWord.Dispose()
            Catch ex As ObjectDisposedException
            End Try
        End Try
    End Function

    ''' <summary>OnDiagnoseClicked :670-678: host and port split, target Server, the remembered message. The server is the one of the
    ''' last failure; the old window passes the text it holds now (<paramref name="serverText"/>), as it always did.</summary>
    Friend Function DiagnosisContext(Optional serverText As String = Nothing) As ConnectionDiagnosisContext
        Dim host As String = If(serverText IsNot Nothing, serverText.Trim(), _lastServer)
        Dim port As Integer = 443
        If host.Contains(":"c) Then
            Dim parts As String() = host.Split(":"c)
            host = parts(0)
            Integer.TryParse(parts(1), port)
        End If
        Dim msg As ConnectionDiagnosisMessage = If(_lastDiagnosisMessage, ConnectionDiagnosisMessages.UnreachableServer)
        Return New ConnectionDiagnosisContext(host, port, ConnectionDiagnosisTarget.Server, msg)
    End Function

    ''' <summary>The row of the common message table (item CZ) a failed first contact reads as: the server did not answer is `unanswered`
    ''' (the `timeout` row belongs to a cast and its other device), a handshake that failed is `tls-failed`, anything else cannot be
    ''' reached. Moved from Exchange_Account_Form :501 with the same signature.</summary>
    Friend Shared Function ConnectFailureRow(failure As ExchangeConnectFailure) As ConnectionDiagnosisMessage
        Select Case failure
            Case ExchangeConnectFailure.TlsFailed
                Return ConnectionDiagnosisMessages.TlsFailed
            Case ExchangeConnectFailure.TimedOut, ExchangeConnectFailure.Unanswered
                Return ConnectionDiagnosisMessages.Unanswered
            Case Else
                Return ConnectionDiagnosisMessages.UnreachableServer
        End Select
    End Function

End Class
