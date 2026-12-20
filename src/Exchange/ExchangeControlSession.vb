#If Not NETFRAMEWORK Then
Option Strict On

Imports System.IO
Imports System.Threading
Imports System.Threading.Tasks

' Ticket 180 T-2 (section 5): the control stream of the device agent and its state machine.
'
' ONE control stream per device, owned by the agent; its life is the device's presence. The loop:
'   hello (the stored token) -> welcome -> [republish hook] -> list -> subscribe -> read loop;
'   a keepalive at the accepted interval, a missing echo for three intervals is a dead stream;
'   reconnect with bounded backoff (1, 2, 4, 8, 16, 30 s with jitter), reset by a welcome;
'   a REFUSAL is not retried (ExchangeRefusalPolicy): bad-credentials, device-revoked and signed-out (item AT: the password
'   was changed elsewhere; the entry stays) stop and say "sign in again", a pin mismatch stops with a named state and NEVER
'   re-pins, version-unsupported stops (the two sides speak different versions), rate-limited backs off for a minute,
'   capacity retries slowly. Nothing is a retry storm and nothing is silent: every state change is an event.
'
' What this class never does: log or print a token, an `access`, a pairing code or a password; open a second control
' stream; speak a plain stream. It holds the clock and the delay as injected functions so the whole machine is tested
' with short intervals against a stub server.

''' <summary>Hooks the agent gives the session. Both are called from the session's own tasks.</summary>
Friend Interface IExchangeSessionHooks
    ''' <summary>After every `welcome` and before `list`: republish this device's resources and broadcasts (items G and H of
    ''' section 14.5 - `access` and `shareId` live in memory on the server, so everything is published again).</summary>
    Function OnWelcomeAsync(session As ExchangeControlSession, ct As CancellationToken) As Task

    ''' <summary>An envelope the session does not handle itself (`open`, `cast-offer`, `cast-result`, `published`, ..).</summary>
    Sub OnMessage(session As ExchangeControlSession, message As ExchangeEnvelope)
End Interface

Friend NotInheritable Class ExchangeControlOptions

    Public Property Server As ExchangeServerAddress
    ''' <summary>The pin the user accepted ("" when the platform validates the certificate).</summary>
    Public Property Pin As String = ""
    Public Property Credentials As ExchangeDeviceCredentials
    Public Property ProductVersion As String = ""
    Public Property Transport As IExchangeTransport = ExchangeTlsTransport.Instance
    ''' <summary>One keepalive "second" in milliseconds: 1000 in production; tests shorten it.</summary>
    Public Property KeepaliveUnitMs As Integer = 1000
    ''' <summary>The backoff before the n-th retry (0 is the first). The default is the jittered table of section 5.</summary>
    Public Property Backoff As Func(Of Integer, TimeSpan) = Function(attempt) ExchangeBackoff.Delay(attempt, Random.Shared.NextDouble())
    ''' <summary>The slow backoff (60, 120, 300 s with jitter) used after `session-replaced` or repeated rapid drops (DEVICE-EXCHANGE 1.41 item IK).</summary>
    Public Property SlowBackoff As Func(Of Integer, TimeSpan) = Function(attempt) ExchangeBackoff.SlowDelay(attempt, Random.Shared.NextDouble())
    ''' <summary>The monotonic clock in milliseconds.</summary>
    Public Property Clock As Func(Of Long) = Function() Environment.TickCount64
    ''' <summary>Wall-clock UTC time used to stamp <see cref="ExchangeControlSession.ConnectedSinceUtc"/> on <c>welcome</c> (REMOTE-CONTROL 0.23 rule 29).</summary>
    Public Property UtcClock As Func(Of DateTimeOffset) = Function() DateTimeOffset.UtcNow
    ''' <summary>Waits; the production one is Task.Delay.</summary>
    Public Property Delay As Func(Of TimeSpan, CancellationToken, Task) = Function(t, ct) Task.Delay(t, ct)
    ''' <summary>A line for the log. The session passes only names, states and ids already reduced to their log form - never a
    ''' token, an `access`, a pairing code or a password.</summary>
    Public Property Log As Action(Of String) = Sub(line) Return
    ''' <summary>The `kem` of this device's own key for the sealed scheme (item DF), "" when it has none - then it seals and opens
    ''' nothing and its own record shows `e2e-missing`. A public value.</summary>
    Public Property OwnKem As String = ""
    ''' <summary>The kept first-seen keys of this entry's devices (item DG). Nothing keeps them in memory for the session only.</summary>
    Public Property SealedTrust As IExchangeSealedTrustStore
    ''' <summary>Loads this device's private key for ONE use (the caller disposes it); Nothing, or a function that answers Nothing, when
    ''' this session holds none and so seals nothing. Read by the producer when it seals a folder (spec 234 item DI).</summary>
    Public Property OwnKey As Func(Of ExchangeDeviceKey)

End Class

Friend NotInheritable Class ExchangePairingResult

    Public ReadOnly Succeeded As Boolean
    Public ReadOnly Code As String
    ''' <summary>`expiresAt` as the server sent it (UTC ISO 8601).</summary>
    Public ReadOnly ExpiresAt As String
    Public ReadOnly Refusal As ExchangeRefusal
    ''' <summary>False when there was no answer at all (not connected, or the stream died).</summary>
    Public ReadOnly Answered As Boolean

    Public Sub New(succeeded As Boolean, code As String, expiresAt As String, refusal As ExchangeRefusal, answered As Boolean)
        Me.Succeeded = succeeded
        Me.Code = If(code, "")
        Me.ExpiresAt = If(expiresAt, "")
        Me.Refusal = refusal
        Me.Answered = answered
    End Sub

    ''' <summary>A pairing code is a secret until used: never printed.</summary>
    Public Overrides Function ToString() As String
        Return "ExchangePairingResult"
    End Function

End Class

''' <summary>The outcome of a `password-change` (ticket 224 rule 9).</summary>
Friend Enum ExchangeAccountDeleteOutcome
    Deleted
    Refused
    Unconfirmed
    CleanupIncomplete
End Enum

Friend NotInheritable Class ExchangeAccountDeleteResult
    Public ReadOnly Outcome As ExchangeAccountDeleteOutcome
    Public ReadOnly Refusal As ExchangeRefusal

    Public Sub New(outcome As ExchangeAccountDeleteOutcome, Optional refusal As ExchangeRefusal = ExchangeRefusal.Unknown)
        Me.Outcome = outcome
        Me.Refusal = refusal
    End Sub
End Class

Friend Enum ExchangePasswordChangeOutcome
    ''' <summary>The server answered `password-changed`: <see cref="ExchangePasswordChangeResult.FreshToken"/> is this device's new key.</summary>
    Changed = 0
    ''' <summary>The server answered `refused` (a wrong old password is `bad-credentials`).</summary>
    Refused = 1
    ''' <summary>No stream, no answer in time, or the stream died: nothing changed anywhere.</summary>
    NoStream = 2
    ''' <summary>The answer was not a `password-changed` a client can use: nothing changed anywhere.</summary>
    Protocol = 3
End Enum

Friend NotInheritable Class ExchangePasswordChangeResult

    Public ReadOnly Outcome As ExchangePasswordChangeOutcome
    Public ReadOnly Refusal As ExchangeRefusal
    ''' <summary>The fresh token of this device on success ("" otherwise): the caller stores it at once.</summary>
    Public ReadOnly FreshToken As String

    Public Sub New(outcome As ExchangePasswordChangeOutcome, refusal As ExchangeRefusal, freshToken As String)
        Me.Outcome = outcome
        Me.Refusal = refusal
        Me.FreshToken = If(freshToken, "")
    End Sub

    ''' <summary>The fresh key is a secret: never printed.</summary>
    Public Overrides Function ToString() As String
        Return "ExchangePasswordChangeResult " & Outcome.ToString()
    End Function

End Class

''' <summary>The outcome of one settings standard request (ticket L0296, DEVICE-EXCHANGE 1.12 items EO and ER).</summary>
Friend Enum ExchangeSettingsRequestOutcome
    ''' <summary>`settings_saved` (a save) or `settings_standard_payload` (a read) arrived.</summary>
    Answered = 0
    ''' <summary>The server answered `refused`; nothing changed on the server.</summary>
    Refused = 1
    ''' <summary>No stream, or no answer before the stream closed or the time ran out. After a read nothing was applied; after a
    ''' save this client does not know whether the server stored it (a repeat is safe, item ER).</summary>
    NoAnswer = 2
    ''' <summary>The server of this connection does not list `settings`: nothing was sent (item EO).</summary>
    NotOffered = 3
    ''' <summary>The answer was not one a client can use.</summary>
    Protocol = 4
End Enum

Friend NotInheritable Class ExchangeSettingsRequestResult

    Public ReadOnly Outcome As ExchangeSettingsRequestOutcome
    Public ReadOnly Refusal As ExchangeRefusal
    ''' <summary>A save: the pair's new `version`; 0 otherwise.</summary>
    Public ReadOnly Version As Long
    ''' <summary>A read: the stored `formatVersion`; 0 otherwise.</summary>
    Public ReadOnly FormatVersion As Long
    ''' <summary>A read: the stored `settingsPayload` as the server holds it; "" otherwise.</summary>
    Public ReadOnly SettingsPayload As String
    ''' <summary>The server's `updatedAt` of the standard ("" when not answered).</summary>
    Public ReadOnly UpdatedAt As String

    Public Sub New(outcome As ExchangeSettingsRequestOutcome, refusal As ExchangeRefusal, version As Long, formatVersion As Long,
                   settingsPayload As String, updatedAt As String)
        Me.Outcome = outcome
        Me.Refusal = refusal
        Me.Version = version
        Me.FormatVersion = formatVersion
        Me.SettingsPayload = If(settingsPayload, "")
        Me.UpdatedAt = If(updatedAt, "")
    End Sub

    Public Shared Function Without(outcome As ExchangeSettingsRequestOutcome, Optional refusal As ExchangeRefusal = ExchangeRefusal.Unknown) As ExchangeSettingsRequestResult
        Return New ExchangeSettingsRequestResult(outcome, refusal, 0, 0, "", "")
    End Function

    Public Overrides Function ToString() As String
        Return "ExchangeSettingsRequestResult " & Outcome.ToString()
    End Function

End Class

Friend NotInheritable Class ExchangeControlSession

    Private ReadOnly _options As ExchangeControlOptions
    Private ReadOnly _hooks As IExchangeSessionHooks
    Private ReadOnly _gate As New Object()
    Private ReadOnly _model As New ExchangeDirectoryModel()
    Private ReadOnly _requestGate As New SemaphoreSlim(1, 1)

    Private _state As ExchangeAgentState = ExchangeAgentState.Stopped
    Private _lastReason As String = ""
    Private _features As IReadOnlyList(Of String) = Array.Empty(Of String)()
    Private _writer As ExchangeFrameWriter
    Private _pending As TaskCompletionSource(Of ExchangeEnvelope)
    Private _pendingTypes As String()
    Private _accountDeleted As Boolean
    Private _sessionReplaced As Boolean
    Private _lastEcho As Long
    Private _publicEndpoint As String = ""
    ' True between a `welcome` and the end of that connection: the features are then the server's own word.
    Private _welcomed As Boolean
    Private _connectedSinceUtc As DateTimeOffset?
    Private _fileBytes As Long = ExchangeWire.DefaultFileBytes
    Private _filesPerAccount As Integer = ExchangeWire.DefaultFilesPerAccount
    Private _fileBytesPerAccount As Long = ExchangeWire.DefaultFileBytesPerAccount
    Private ReadOnly _sealed As ExchangeSealedRecipients

    ''' <summary>The state or its reason changed (raised on the session's own thread).</summary>
    Public Event StateChanged As EventHandler
    ''' <summary>The mirrored directory moved a revision.</summary>
    Public Event DirectoryChanged As EventHandler
    ''' <summary>The server said `device-revoked`: the token must be thrown away.</summary>
    Public Event DeviceRevoked As EventHandler

    Public Sub New(options As ExchangeControlOptions, hooks As IExchangeSessionHooks)
        If options Is Nothing Then Throw New ArgumentNullException(NameOf(options))
        _options = options
        _hooks = hooks
        _sealed = New ExchangeSealedRecipients(If(options.Credentials Is Nothing, "", options.Credentials.DeviceId), options.OwnKem, options.SealedTrust,
                                               AddressOf _model.Snapshot, AddressOf FeaturesOfConnection)
    End Sub

    ''' <summary>Who this entry may seal to and what the person is told about the rest (DEVICE-EXCHANGE 27 items DG, DP, DR). It
    ''' follows the directory of this session: it is refreshed after every `directory`, `changed` and `welcome`, and empty
    ''' while the connection is down.</summary>
    Public ReadOnly Property Sealed As ExchangeSealedRecipients
        Get
            Return _sealed
        End Get
    End Property

    ''' <summary>The `features` of the last `welcome` of this connection, or Nothing while there is none.</summary>
    Private Function FeaturesOfConnection() As IReadOnlyList(Of String)
        SyncLock _gate
            Return If(_welcomed, _features, Nothing)
        End SyncLock
    End Function

    Public ReadOnly Property State As ExchangeAgentState
        Get
            SyncLock _gate
                Return _state
            End SyncLock
        End Get
    End Property

    ''' <summary>The wire reason or a named cause of the last stop or wait ("" when none): `bad-credentials`, `pin-mismatch`, ..</summary>
    Public ReadOnly Property LastReason As String
        Get
            SyncLock _gate
                Return _lastReason
            End SyncLock
        End Get
    End Property

    ''' <summary>What the last `welcome` said the server offers; the agent hides what is absent.</summary>
    Public ReadOnly Property Features As IReadOnlyList(Of String)
        Get
            SyncLock _gate
                Return _features
            End SyncLock
        End Get
    End Property

    ''' <summary>The `host:port` the operator configured as the address every client reaches the server by.</summary>
    Public ReadOnly Property PublicEndpoint As String
        Get
            SyncLock _gate
                Return _publicEndpoint
            End SyncLock
        End Get
    End Property

    ''' <summary>Largest single sealed file transfer advertised in `welcome` (item HT).</summary>
    Public ReadOnly Property FileBytes As Long
        Get
            SyncLock _gate
                Return _fileBytes
            End SyncLock
        End Get
    End Property

    ''' <summary>Maximum `stored` file transfers per account advertised in `welcome` (item HT).</summary>
    Public ReadOnly Property FilesPerAccount As Integer
        Get
            SyncLock _gate
                Return _filesPerAccount
            End SyncLock
        End Get
    End Property

    ''' <summary>Maximum total `stored` file-transfer bytes per account advertised in `welcome` (item HT).</summary>
    Public ReadOnly Property FileBytesPerAccount As Long
        Get
            SyncLock _gate
                Return _fileBytesPerAccount
            End SyncLock
        End Get
    End Property

    ''' <summary>UTC instant when the current welcomed control stream became live, or Nothing while disconnected (REMOTE-CONTROL 0.23 rule 29).</summary>
    Public ReadOnly Property ConnectedSinceUtc As DateTimeOffset?
        Get
            SyncLock _gate
                Return _connectedSinceUtc
            End SyncLock
        End Get
    End Property

    ''' <summary>Atomic snapshot of a welcomed live control stream for REMOTE-CONTROL 0.23 rule 29.</summary>
    Public Function TryGetConnectedInfo(ByRef server As String, ByRef sinceUtc As DateTimeOffset?) As Boolean
        SyncLock _gate
            If Not _welcomed Then
                server = ""
                sinceUtc = Nothing
                Return False
            End If
            server = If(_options.Server Is Nothing, "", _options.Server.ToString())
            sinceUtc = _connectedSinceUtc
            Return True
        End SyncLock
    End Function

    Public ReadOnly Property Model As ExchangeDirectoryModel
        Get
            Return _model
        End Get
    End Property

    ''' <summary>The server, the pin, the credentials and the transport this session was made with. Ticket 170: the producer opens its
    ''' tunnel (data) streams to the same server with the same token; a data stream never conflicts with the control stream. A secret
    ''' holder (the credentials): never printed.</summary>
    Public ReadOnly Property ConnectionOptions As ExchangeControlOptions
        Get
            Return _options
        End Get
    End Property

    Private Sub SetState(newState As ExchangeAgentState, reason As String)
        Dim changed As Boolean
        SyncLock _gate
            changed = (_state <> newState) OrElse Not String.Equals(_lastReason, reason, StringComparison.Ordinal)
            _state = newState
            _lastReason = reason
        End SyncLock
        If changed Then RaiseEvent StateChanged(Me, EventArgs.Empty)
    End Sub

    ' --- the loop ---

    Private Structure ConnectedOutcome
        Public ReadOnly Replaced As Boolean
        Public ReadOnly Stable As Boolean

        Public Sub New(replaced As Boolean, stable As Boolean)
            Me.Replaced = replaced
            Me.Stable = stable
        End Sub
    End Structure

    ''' <summary>Runs until cancelled or until a refusal that is not retried. <paramref name="adopted"/> is an already
    ''' authenticated stream (the one `enroll` just opened), used for the first connection instead of a `hello`.</summary>
    Public Async Function RunAsync(ct As CancellationToken, Optional adopted As ExchangeOpenResult = Nothing) As Task
        Dim attempt As Integer = 0
        Dim rapidDrops As Integer = 0
        Dim slowAttempt As Integer = 0
        Dim pendingAdopted As ExchangeOpenResult = adopted
        Try
            While Not ct.IsCancellationRequested
                SetState(ExchangeAgentState.Connecting, "")
                Dim open As ExchangeOpenResult
                If pendingAdopted IsNot Nothing Then
                    open = pendingAdopted
                    pendingAdopted = Nothing
                Else
                    open = Await ExchangeSessions.HelloAsync(_options.Transport, _options.Server, _options.Pin, _options.Credentials,
                                                             _options.ProductVersion, ExchangeWire.ProposedKeepaliveSeconds, ct).ConfigureAwait(False)
                End If

                Dim waitFor As TimeSpan = TimeSpan.Zero
                Select Case open.Outcome
                    Case ExchangeOpenOutcome.Connected
                        ' DEVICE-EXCHANGE 1.41 item IK: do not reset back-off on welcome alone;
                        ' only a stream that stays alive past the stability window resets it.
                        Dim ended As ConnectedOutcome = Await RunConnectedAsync(open, ct).ConfigureAwait(False)
                        If ct.IsCancellationRequested OrElse Volatile.Read(_accountDeleted) Then Exit While
                        If ended.Replaced Then
                            rapidDrops += 1
                            waitFor = _options.SlowBackoff.Invoke(slowAttempt)
                            slowAttempt += 1
                            SetState(ExchangeAgentState.Reconnecting, ConnectionDiagnosisMessages.SessionReplaced.Code)
                        ElseIf ended.Stable Then
                            attempt = 0
                            rapidDrops = 0
                            slowAttempt = 0
                            waitFor = _options.Backoff.Invoke(attempt)
                            attempt += 1
                            SetState(ExchangeAgentState.Reconnecting, "lost")
                        Else
                            rapidDrops += 1
                            If rapidDrops >= ExchangeBackoff.RapidDropEscalationThreshold Then
                                waitFor = _options.SlowBackoff.Invoke(slowAttempt)
                                slowAttempt += 1
                            Else
                                waitFor = _options.Backoff.Invoke(attempt)
                                attempt += 1
                            End If
                            SetState(ExchangeAgentState.Reconnecting, "lost")
                        End If
                    Case ExchangeOpenOutcome.Refused
                        Dim decision As ExchangeRefusalDecision = ExchangeRefusalPolicy.ForHello(open.Refusal)
                        Dim reason As String = ExchangeRefusals.WireName(open.Refusal)
                        If reason.Length = 0 Then reason = "refused"
                        If open.Refusal = ExchangeRefusal.DeviceRevoked Then RaiseEvent DeviceRevoked(Me, EventArgs.Empty)
                        If decision.Stops Then
                            SetState(decision.State, reason)
                            Return
                        End If
                        SetState(ExchangeAgentState.Reconnecting, reason)
                        waitFor = TimeSpan.FromSeconds(decision.RetryAfterSeconds)
                    Case ExchangeOpenOutcome.PinMismatch
                        SetState(ExchangeAgentState.PinMismatch, "pin-mismatch")
                        Return
                    Case ExchangeOpenOutcome.Untrusted
                        SetState(ExchangeAgentState.PinMismatch, "untrusted")
                        Return
                    Case ExchangeOpenOutcome.Cancelled
                        Exit While
                    Case Else
                        ' no connection, a failed handshake, a stream that closed or spoke nonsense: back off and try again
                        SetState(ExchangeAgentState.Reconnecting, open.Outcome.ToString())
                        waitFor = _options.Backoff.Invoke(attempt)
                        attempt += 1
                End Select

                Try
                    Await _options.Delay.Invoke(waitFor, ct).ConfigureAwait(False)
                Catch ex As OperationCanceledException
                    Exit While
                End Try
            End While
        Catch ex As Exception When Not TypeOf ex Is OperationCanceledException
            ' A fault this class did not expect is a defect of this program, never a silent end: logged by type, the state says so, nothing retries.
            _options.Log.Invoke("control session: unexpected " & ex.GetType().Name)
            SetState(ExchangeAgentState.Defect, "unexpected")
            Return
        Finally
            ClearConnection()
        End Try
        SetState(ExchangeAgentState.Stopped, "")
    End Function

    Private Sub ClearConnection()
        SyncLock _gate
            _writer = Nothing
            _features = Array.Empty(Of String)()
            _welcomed = False
            _connectedSinceUtc = Nothing
            _fileBytes = ExchangeWire.DefaultFileBytes
            _filesPerAccount = ExchangeWire.DefaultFilesPerAccount
            _fileBytesPerAccount = ExchangeWire.DefaultFileBytesPerAccount
        End SyncLock
        Dim p As TaskCompletionSource(Of ExchangeEnvelope) = Interlocked.Exchange(_pending, Nothing)
        If p IsNot Nothing Then p.TrySetCanceled()
        _model.Clear()
        _sealed.Refresh()
    End Sub

    Private Async Function RunConnectedAsync(open As ExchangeOpenResult, ct As CancellationToken) As Task(Of ConnectedOutcome)
        Using open
            Volatile.Write(_sessionReplaced, False)
            Dim welcome As ExchangeEnvelope = open.Welcome
            Dim seconds As Integer = CInt(Math.Max(1L, welcome.Number("keepaliveSeconds")))
            Dim intervalMs As Long = CLng(seconds) * _options.KeepaliveUnitMs
            Dim stabilityMs As Long = ExchangeBackoff.StabilityWindowMs(seconds, _options.KeepaliveUnitMs)
            Dim connectedAtMs As Long = _options.Clock.Invoke()
            SyncLock _gate
                _writer = open.Writer
                _features = New List(Of String)(welcome.TextList("features"))
                _welcomed = True
                _connectedSinceUtc = If(_options.UtcClock Is Nothing, DateTimeOffset.UtcNow, _options.UtcClock.Invoke().ToUniversalTime())
                _publicEndpoint = welcome.Text("publicEndpoint")
                Dim fb As Long? = welcome.NumberOrNothing("fileBytes")
                _fileBytes = If(fb.HasValue AndAlso fb.Value >= 0L, fb.Value, ExchangeWire.DefaultFileBytes)
                Dim fpa As Long? = welcome.NumberOrNothing("filesPerAccount")
                _filesPerAccount = If(fpa.HasValue AndAlso fpa.Value >= 0L AndAlso fpa.Value <= Integer.MaxValue, CInt(fpa.Value), ExchangeWire.DefaultFilesPerAccount)
                Dim fbpa As Long? = welcome.NumberOrNothing("fileBytesPerAccount")
                _fileBytesPerAccount = If(fbpa.HasValue AndAlso fbpa.Value >= 0L, fbpa.Value, ExchangeWire.DefaultFileBytesPerAccount)
            End SyncLock
            _sealed.Refresh()
            _lastEcho = connectedAtMs
            SetState(ExchangeAgentState.Online, "")

            Using linked As CancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(ct)
                Dim reading As Task = ReadLoopAsync(open, linked.Token)
                Dim watching As Task = KeepaliveLoopAsync(open.Writer, intervalMs, linked.Token)
                Try
                    ' items G and H: publish everything again after every welcome, then list, then subscribe
                    If _hooks IsNot Nothing Then Await _hooks.OnWelcomeAsync(Me, linked.Token).ConfigureAwait(False)
                    Await open.Writer.WriteAsync(ExchangeMessages.Simple(ExchangeEnvelopeTypes.List), linked.Token).ConfigureAwait(False)
                    Await open.Writer.WriteAsync(ExchangeMessages.Simple(ExchangeEnvelopeTypes.Subscribe), linked.Token).ConfigureAwait(False)
                    Await Task.WhenAny(reading, watching).ConfigureAwait(False)
                Catch ex As Exception When TypeOf ex Is OperationCanceledException OrElse TypeOf ex Is IOException OrElse TypeOf ex Is ExchangeWireException OrElse TypeOf ex Is ObjectDisposedException
                    ' the stream is gone
                Catch ex As Exception
                    ' a fault in a hook must end the connection (and be reconnected by the loop), never the agent
                    _options.Log.Invoke("control session: hook failed - " & ex.GetType().Name)
                Finally
                    linked.Cancel()
                    ClearConnection()
                End Try
                Try
                    Await Task.WhenAll(reading, watching).ConfigureAwait(False)
                Catch
                End Try
            End Using
            Dim replaced As Boolean = Volatile.Read(_sessionReplaced)
            Dim livedMs As Long = Math.Max(0L, _options.Clock.Invoke() - connectedAtMs)
            Return New ConnectedOutcome(replaced, (Not replaced) AndAlso livedMs >= stabilityMs)
        End Using
    End Function

    Private Async Function ReadLoopAsync(open As ExchangeOpenResult, ct As CancellationToken) As Task
        Try
            While Not ct.IsCancellationRequested
                Dim env As ExchangeEnvelope = Await open.Reader.ReadAsync(ct).ConfigureAwait(False)
                If Not env.IsKnown Then Continue While   ' an unknown type is ignored (7.1)
                If env.Is(ExchangeEnvelopeTypes.SessionReplaced) Then
                    ' DEVICE-EXCHANGE 1.41 item IJ/IK: never match an in-flight RequestAsync waiter; end this superseded stream cleanly.
                    Volatile.Write(_sessionReplaced, True)
                    _options.Log.Invoke("control session: session-replaced")
                    Return
                End If
                Handle(env)
            End While
        Catch ex As Exception When TypeOf ex Is OperationCanceledException OrElse TypeOf ex Is IOException OrElse TypeOf ex Is ExchangeWireException OrElse TypeOf ex Is ObjectDisposedException
            ' ends the connection
        End Try
    End Function

    Private Sub Handle(env As ExchangeEnvelope)
        Select Case env.Type
            Case ExchangeEnvelopeTypes.PasswordChanged
                ' The read loop may reconnect before the awaiting window persists the token and rebuilds its hub.
                Dim token As String = env.Text("deviceToken")
                If ExchangeIds.IsValidToken(token) Then
                    _options.Credentials = New ExchangeDeviceCredentials(_options.Credentials.DeviceId, token)
                End If
            Case ExchangeEnvelopeTypes.Keepalive
                _lastEcho = _options.Clock.Invoke()
                Return
            Case ExchangeEnvelopeTypes.Directory
                _model.ApplyDirectory(env)
                _sealed.Refresh()
                RaiseEvent DirectoryChanged(Me, EventArgs.Empty)
                Return
            Case ExchangeEnvelopeTypes.Changed
                Select Case _model.ApplyChanged(env)
                    Case ExchangeDirectoryApply.Applied
                        _sealed.Refresh()
                        RaiseEvent DirectoryChanged(Me, EventArgs.Empty)
                    Case ExchangeDirectoryApply.Gap
                        ' a gap in the revisions: take the whole directory again
                        Dim w As ExchangeFrameWriter = CurrentWriter()
                        If w IsNot Nothing Then
                            Dim t As Task = w.WriteAsync(ExchangeMessages.Simple(ExchangeEnvelopeTypes.List), CancellationToken.None)
                        End If
                End Select
                Return
        End Select

        ' an answer somebody waits for
        Dim pending As TaskCompletionSource(Of ExchangeEnvelope) = _pending
        Dim types As String() = _pendingTypes
        If pending IsNot Nothing AndAlso types IsNot Nothing Then
            If env.Is(ExchangeEnvelopeTypes.Refused) OrElse Array.IndexOf(types, env.Type) >= 0 Then
                If env.Is(ExchangeEnvelopeTypes.AccountDeleted) Then
                    Volatile.Write(_accountDeleted, True)
                    If pending.TrySetResult(env) Then Return
                    Volatile.Write(_accountDeleted, False)
                ElseIf pending.TrySetResult(env) Then
                    Return
                End If
            End If
        End If
        If _hooks IsNot Nothing Then _hooks.OnMessage(Me, env)
    End Sub

    Private Function CurrentWriter() As ExchangeFrameWriter
        SyncLock _gate
            Return _writer
        End SyncLock
    End Function

    Private Async Function KeepaliveLoopAsync(writer As ExchangeFrameWriter, intervalMs As Long, ct As CancellationToken) As Task
        Dim tickMs As Integer = CInt(Math.Max(1L, intervalMs \ 2))
        Dim sinceSend As Long = 0
        Try
            While Not ct.IsCancellationRequested
                Await _options.Delay.Invoke(TimeSpan.FromMilliseconds(tickMs), ct).ConfigureAwait(False)
                ' three intervals without an echo is a dead stream (7.3)
                If _options.Clock.Invoke() - _lastEcho > intervalMs * ExchangeWire.KeepaliveWindowIntervals Then Return
                sinceSend += tickMs
                If sinceSend >= intervalMs Then
                    sinceSend = 0
                    Await writer.WriteAsync(ExchangeMessages.Simple(ExchangeEnvelopeTypes.Keepalive), ct).ConfigureAwait(False)
                End If
            End While
        Catch ex As Exception When TypeOf ex Is OperationCanceledException OrElse TypeOf ex Is IOException OrElse TypeOf ex Is ExchangeWireException OrElse TypeOf ex Is ObjectDisposedException
            ' ends the connection
        End Try
    End Function

    ' --- requests of the agent ---

    ''' <summary>Sends one envelope that has no answer (`revoke`, `unpublish`, `bye`, ..). False when there is no stream.</summary>
    Public Async Function SendAsync(env As ExchangeEnvelope, ct As CancellationToken) As Task(Of Boolean)
        Dim w As ExchangeFrameWriter = CurrentWriter()
        If w Is Nothing Then Return False
        Try
            Await w.WriteAsync(env, ct).ConfigureAwait(False)
            Return True
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is ExchangeWireException OrElse TypeOf ex Is ObjectDisposedException
            Return False
        End Try
    End Function

    ''' <summary>Sends an envelope and waits for the next one of the given types, or `refused`. Nothing when there is no stream,
    ''' no answer in time, or the stream died.</summary>
    Public Async Function RequestAsync(env As ExchangeEnvelope, expectedTypes As String(), timeoutMs As Integer, ct As CancellationToken) As Task(Of ExchangeEnvelope)
        Using deadline As New CancellationTokenSource(timeoutMs)
            Using linked As CancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(ct, deadline.Token)
                Try
                    Await _requestGate.WaitAsync(linked.Token).ConfigureAwait(False)
                Catch ex As OperationCanceledException
                    Return Nothing
                End Try
                Try
                    Dim w As ExchangeFrameWriter = CurrentWriter()
                    If w Is Nothing Then Return Nothing
                    Dim tcs As New TaskCompletionSource(Of ExchangeEnvelope)(TaskCreationOptions.RunContinuationsAsynchronously)
                    _pendingTypes = expectedTypes
                    _pending = tcs
                    Try
                        Await w.WriteAsync(env, linked.Token).ConfigureAwait(False)
                        Using linked.Token.Register(Sub() tcs.TrySetCanceled())
                            Return Await tcs.Task.ConfigureAwait(False)
                        End Using
                    Catch ex As Exception When TypeOf ex Is OperationCanceledException OrElse TypeOf ex Is IOException OrElse TypeOf ex Is ExchangeWireException OrElse TypeOf ex Is ObjectDisposedException
                        Return Nothing
                    Finally
                        _pending = Nothing
                        _pendingTypes = Nothing
                    End Try
                Finally
                    _requestGate.Release()
                End Try
            End Using
        End Using
    End Function

    ''' <summary>`pairing-request` -> `pairing-code` (or a refusal): the code another device enrolls with, valid until `expiresAt`.</summary>
    Public Async Function RequestPairingCodeAsync(ct As CancellationToken) As Task(Of ExchangePairingResult)
        Dim reply As ExchangeEnvelope = Await RequestAsync(ExchangeMessages.Simple(ExchangeEnvelopeTypes.PairingRequest),
                                                           {ExchangeEnvelopeTypes.PairingCode}, 10000, ct).ConfigureAwait(False)
        If reply Is Nothing Then Return New ExchangePairingResult(False, "", "", ExchangeRefusal.Unknown, False)
        If reply.Is(ExchangeEnvelopeTypes.Refused) Then Return New ExchangePairingResult(False, "", "", reply.Refusal(), True)
        Return New ExchangePairingResult(True, reply.Text("code"), reply.Text("expiresAt"), ExchangeRefusal.Unknown, True)
    End Function

    ''' <summary>`password-change` -> `password-changed` (ticket 224 rule 9, the client half 226): the old password and the new
    ''' one, on this authenticated control stream. On success the answer carries this device's FRESH token - the caller stores it
    ''' before anything else - and the account's OTHER devices are signed out; the surface says so. A wrong old password is the
    ''' common refusal. The secrets live in the caller's fields and in this one frame, and are wiped as soon as it is built.</summary>
    Public Async Function ChangePasswordAsync(oldPassword As String, newPassword As String, ct As CancellationToken) As Task(Of ExchangePasswordChangeResult)
        Dim env As ExchangeEnvelope = ExchangeMessages.PasswordChange(oldPassword, newPassword)
        Dim reply As ExchangeEnvelope
        Try
            reply = Await RequestAsync(env, {ExchangeEnvelopeTypes.PasswordChanged}, 15000, ct).ConfigureAwait(False)
        Finally
            ' the frame's buffer was overwritten in the writer; the envelope's copies go too
            env.SetText("oldPassword", "").SetText("newPassword", "")
        End Try
        If reply Is Nothing Then Return New ExchangePasswordChangeResult(ExchangePasswordChangeOutcome.NoStream, ExchangeRefusal.Unknown, "")
        If reply.Is(ExchangeEnvelopeTypes.Refused) Then Return New ExchangePasswordChangeResult(ExchangePasswordChangeOutcome.Refused, reply.Refusal(), "")
        Dim token As String = reply.Text("deviceToken")
        If Not ExchangeIds.IsValidToken(token) Then Return New ExchangePasswordChangeResult(ExchangePasswordChangeOutcome.Protocol, ExchangeRefusal.Unknown, "")
        Return New ExchangePasswordChangeResult(ExchangePasswordChangeOutcome.Changed, ExchangeRefusal.Unknown, token)
    End Function

    Public Async Function DeleteAccountAsync(password As String, ct As CancellationToken) As Task(Of ExchangeAccountDeleteResult)
        Dim request As ExchangeEnvelope = New ExchangeEnvelope(ExchangeEnvelopeTypes.AccountDelete).SetText("password", password)
        Dim reply As ExchangeEnvelope = Nothing
        Try
            Using deadline As CancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(ct)
                deadline.CancelAfter(15000)
                reply = Await RequestAsync(request, {ExchangeEnvelopeTypes.AccountDeleted}, 15000, deadline.Token).ConfigureAwait(False)
            End Using
        Catch ex As OperationCanceledException
            Return New ExchangeAccountDeleteResult(ExchangeAccountDeleteOutcome.Unconfirmed)
        Finally
            request.SetText("password", "")
        End Try
        If reply IsNot Nothing AndAlso reply.Is(ExchangeEnvelopeTypes.Refused) Then
            Return New ExchangeAccountDeleteResult(ExchangeAccountDeleteOutcome.Refused, reply.Refusal())
        End If
        Return New ExchangeAccountDeleteResult(If(reply IsNot Nothing AndAlso reply.Is(ExchangeEnvelopeTypes.AccountDeleted),
                                                   ExchangeAccountDeleteOutcome.Deleted, ExchangeAccountDeleteOutcome.Unconfirmed))
    End Function

    ''' <summary>True when the `welcome` of the live connection lists `settings` (item EO): only then are the settings actions shown
    ''' and the frames sent.</summary>
    Public Function OffersSettings() As Boolean
        Dim features As IReadOnlyList(Of String) = FeaturesOfConnection()
        If features Is Nothing Then Return False
        For Each feature As String In features
            If String.Equals(feature, ExchangeWire.FeatureSettings, StringComparison.Ordinal) Then Return True
        Next
        Return False
    End Function

    ''' <summary>True when the `welcome` of the live connection lists `settings`, `settings-sealed` and `sealed`, and this device holds
    ''' its own E2E key (DEVICE-EXCHANGE 1.28 items GY, HA).</summary>
    Public Function OffersSealedSettings() As Boolean
        Dim features As IReadOnlyList(Of String) = FeaturesOfConnection()
        If features Is Nothing OrElse Not _sealed.HasOwnKey Then Return False
        Dim hasSettings As Boolean = False
        Dim hasSettingsSealed As Boolean = False
        Dim hasSealed As Boolean = False
        For Each feature As String In features
            If String.Equals(feature, ExchangeWire.FeatureSettings, StringComparison.Ordinal) Then
                hasSettings = True
            ElseIf String.Equals(feature, ExchangeWire.FeatureSettingsSealed, StringComparison.Ordinal) Then
                hasSettingsSealed = True
            ElseIf String.Equals(feature, ExchangeSealedNames.FeatureSealed, StringComparison.Ordinal) Then
                hasSealed = True
            End If
        Next
        Return hasSettings AndAlso hasSettingsSealed AndAlso hasSealed
    End Function

    ''' <summary>`settings_save_standard` -> `settings_saved` or `refused` (item EO / GZ): one request, one answer (item EF). Sent only
    ''' on the person's act; nothing in this session sends it on its own (item ER).</summary>
    Public Async Function SaveSettingsStandardAsync(appId As String, formatVersion As Integer, settingsPayload As String, timestamp As String,
                                                    ct As CancellationToken) As Task(Of ExchangeSettingsRequestResult)
        If Not OffersSettings() Then Return ExchangeSettingsRequestResult.Without(ExchangeSettingsRequestOutcome.NotOffered)
        If formatVersion = 2 AndAlso Not OffersSealedSettings() Then Return ExchangeSettingsRequestResult.Without(ExchangeSettingsRequestOutcome.NotOffered)
        Dim reply As ExchangeEnvelope = Await RequestAsync(ExchangeMessages.SettingsSaveStandard(appId, formatVersion, settingsPayload, timestamp),
                                                           {ExchangeEnvelopeTypes.SettingsSaved}, 10000, ct).ConfigureAwait(False)
        If reply Is Nothing Then Return ExchangeSettingsRequestResult.Without(ExchangeSettingsRequestOutcome.NoAnswer)
        If reply.Is(ExchangeEnvelopeTypes.Refused) Then Return ExchangeSettingsRequestResult.Without(ExchangeSettingsRequestOutcome.Refused, reply.Refusal())
        Dim version As Long = reply.Number("version", 0)
        If version < 1 Then Return ExchangeSettingsRequestResult.Without(ExchangeSettingsRequestOutcome.Protocol)
        Return New ExchangeSettingsRequestResult(ExchangeSettingsRequestOutcome.Answered, ExchangeRefusal.Unknown, version, 0, "", reply.Text("updatedAt"))
    End Function

    ''' <summary>`settings_get_standard` -> `settings_standard_payload` or `refused` (item EO). It returns the payload untouched; the
    ''' caller understands the whole of it before it applies anything (item ER).</summary>
    Public Async Function GetSettingsStandardAsync(appId As String, ct As CancellationToken) As Task(Of ExchangeSettingsRequestResult)
        If Not OffersSettings() Then Return ExchangeSettingsRequestResult.Without(ExchangeSettingsRequestOutcome.NotOffered)
        Dim reply As ExchangeEnvelope = Await RequestAsync(ExchangeMessages.SettingsGetStandard(appId),
                                                           {ExchangeEnvelopeTypes.SettingsStandardPayload}, 10000, ct).ConfigureAwait(False)
        If reply Is Nothing Then Return ExchangeSettingsRequestResult.Without(ExchangeSettingsRequestOutcome.NoAnswer)
        If reply.Is(ExchangeEnvelopeTypes.Refused) Then Return ExchangeSettingsRequestResult.Without(ExchangeSettingsRequestOutcome.Refused, reply.Refusal())
        If Not String.Equals(reply.Text("appId"), appId, StringComparison.Ordinal) Then Return ExchangeSettingsRequestResult.Without(ExchangeSettingsRequestOutcome.Protocol)
        Return New ExchangeSettingsRequestResult(ExchangeSettingsRequestOutcome.Answered, ExchangeRefusal.Unknown, 0,
                                                 reply.Number("formatVersion", 0), reply.Text("settingsPayload"), reply.Text("updatedAt"))
    End Function

    ''' <summary>`revoke`: the token of another device (or this one) dies; the change arrives as `changed`.</summary>
    Public Async Function RevokeAsync(deviceId As String, ct As CancellationToken) As Task(Of Boolean)
        Dim sent As Boolean = Await SendAsync(ExchangeMessages.Revoke(deviceId), ct).ConfigureAwait(False)
        ' item DG: removing a device from the account drops the key kept for it
        If sent Then _sealed.Forget(deviceId)
        Return sent
    End Function

    ''' <summary>`bye`: going offline on purpose, no answer. Best effort, bounded.</summary>
    Public Async Function SayByeAsync() As Task
        If Volatile.Read(_accountDeleted) Then Return
        Using cts As New CancellationTokenSource(1500)
            Try
                Await SendAsync(ExchangeMessages.Simple(ExchangeEnvelopeTypes.Bye), cts.Token).ConfigureAwait(False)
            Catch ex As OperationCanceledException
            End Try
        End Using
    End Function

End Class

#End If
