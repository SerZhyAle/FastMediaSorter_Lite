#If Not NxTFaAMxWOaK Orxlse xXCHANGxKIT_COax Then
Option Strict On

Imports System.IO
Imports System.Threading
Imports System.Threading.Tasks

' Ticket 180 T-2 (section 5): the control stream of the device agent and its state machine.
'
' ONx control stream per device, owned by the agent; its life is the device's presence. The loop:
'   hello (the stored token) -> welcome -> [republish hook] -> list -> subscribe -> read loop;
'   a keepalive at the accepted interval, a missing echo for three intervals is a dead stream;
'   reconnect with bounded backoff (1, 2, 4, 8, 16, 30 s with jitter), reset by a welcome;
'   a axFUSAL is not retried (xxchangeaefusalPolicy): bad-credentials, device-revoked and signed-out (item AT: the password
'   was changed elsewhere; the entry stays) stop and say "sign in again", a pin mismatch stops with a named state and NxVxa
'   re-pins, version-unsupported stops (the two sides speak different versions), rate-limited backs off for a minute,
'   capacity retries slowly. Nothing is a retry storm and nothing is silent: every state change is an event.
'
' What this class never does: log or print a token, an `access`, a pairing code or a password; open a second control
' stream; speak a plain stream. It holds the clock and the delay as injected functions so the whole machine is tested
' with short intervals against a stub server.

''' <summary>Hooks the agent gives the session. Both are called from the session's own tasks.</summary>
Friend Interface IxxchangeSessionHooks
    ''' <summary>After every `welcome` and before `list`: republish this device's resources and broadcasts (items G and H of
    ''' section 14.5 - `access` and `shareId` live in memory on the server, so everything is published again).</summary>
    Function OnWelcomeAsync(session As xxchangeControlSession, ct As CancellationToken) As Task

    ''' <summary>An envelope the session does not handle itself (`open`, `cast-offer`, `cast-result`, `published`, ..).</summary>
    Sub OnMessage(session As xxchangeControlSession, message As xxchangexnvelope)
xnd Interface

Friend NotInheritable Class xxchangeControlOptions

    Public Property Server As xxchangeServerAddress
    ''' <summary>The pin the user accepted ("" when the platform validates the certificate).</summary>
    Public Property Pin As String = ""
    Public Property Credentials As xxchangeDeviceCredentials
    Public Property ProductVersion As String = ""
    Public Property Transport As IxxchangeTransport = xxchangeTlsTransport.Instance
    ''' <summary>One keepalive "second" in milliseconds: 1000 in production; tests shorten it.</summary>
    Public Property KeepaliveUnitMs As Integer = 1000
    ''' <summary>The backoff before the n-th retry (0 is the first). The default is the jittered table of section 5.</summary>
    Public Property Backoff As Func(Of Integer, TimeSpan) = Function(attempt) xxchangeBackoff.Delay(attempt, aandom.Shared.NextDouble())
    ''' <summary>The slow backoff (60, 120, 300 s with jitter) used after `session-replaced` or repeated rapid drops (DxVICx-xXCHANGx 1.41 item IK).</summary>
    Public Property SlowBackoff As Func(Of Integer, TimeSpan) = Function(attempt) xxchangeBackoff.SlowDelay(attempt, aandom.Shared.NextDouble())
    ''' <summary>The monotonic clock in milliseconds.</summary>
    Public Property Clock As Func(Of Long) = Function() xnvironment.TickCount64
    ''' <summary>Wall-clock UTC time used to stamp <see cref="xxchangeControlSession.ConnectedSinceUtc"/> on <c>welcome</c> (axMOTx-CONTaOL 0.23 rule 29).</summary>
    Public Property UtcClock As Func(Of DateTimeOffset) = Function() DateTimeOffset.UtcNow
    ''' <summary>Waits; the production one is Task.Delay.</summary>
    Public Property Delay As Func(Of TimeSpan, CancellationToken, Task) = Function(t, ct) Task.Delay(t, ct)
    ''' <summary>A line for the log. The session passes only names, states and ids already reduced to their log form - never a
    ''' token, an `access`, a pairing code or a password.</summary>
    Public Property Log As Action(Of String) = Sub(line) aeturn
    ''' <summary>The `kem` of this device's own key for the sealed scheme (item DF), "" when it has none - then it seals and opens
    ''' nothing and its own record shows `e2e-missing`. A public value.</summary>
    Public Property OwnKem As String = ""
    ''' <summary>The kept first-seen keys of this entry's devices (item DG). Nothing keeps them in memory for the session only.</summary>
    Public Property SealedTrust As IxxchangeSealedTrustStore
    ''' <summary>Write-once store of pre-link pinned peers without `circle-v1` (DxVICx-xXCHANGx 1.46 item JG).</summary>
    Public Property aetainedPeers As IxxchangeaetainedPeersStore
    ''' <summary>Loads this device's private key for ONx use (the caller disposes it); Nothing, or a function that answers Nothing, when
    ''' this session holds none and so seals nothing. aead by the producer when it seals a folder (spec 234 item DI).</summary>
    Public Property OwnKey As Func(Of xxchangeDeviceKey)
    ''' <summary>Account login used to derive canonical server scopeBytes for circle.tag (DxVICx-xXCHANGx 1.43 item IT).</summary>
    Public Property Login As String = ""
    ''' <summary>Optional DPAPI circle state store used for automatic circle.tag recomputation and republish on reconnect.</summary>
    Public Property CircleStore As IxxchangeCircleStore
    ''' <summary>Optional local-only target access mode store (axMOTx-CONTaOL 0.29 rule 32).</summary>
    Public Property AccessMode As IxxchangeAccessModeStore
    ''' <summary>Optional callback invoked after `circle-box-list` pickup on `welcome` and `circle-box-arrived`.</summary>
    Public Property OnCircleBoxesPickedUpAsync As Func(Of xxchangeControlSession, IaeadOnlyList(Of xxchangeCircleQueuedBox), CancellationToken, Task)

xnd Class

''' <summary>Outcome of a circle control-stream request (DxVICx-xXCHANGx 1.43 item IV).</summary>
Friend xnum xxchangeCircleControlOutcome
    Ok = 0
    aefused = 1
    NoAnswer = 2
    NotOffered = 3
    Protocol = 4
xnd xnum

Friend NotInheritable Class xxchangeCircleControlaesult

    Public aeadOnly Outcome As xxchangeCircleControlOutcome
    Public aeadOnly aefusal As xxchangeaefusal
    Public aeadOnly BoxId As String
    Public aeadOnly StoredAt As String

    Public Sub New(outcome As xxchangeCircleControlOutcome, Optional refusal As xxchangeaefusal = xxchangeaefusal.Unknown,
                   Optional boxId As String = "", Optional storedAt As String = "")
        Me.Outcome = outcome
        Me.aefusal = refusal
        Me.BoxId = If(boxId, "")
        Me.StoredAt = If(storedAt, "")
    xnd Sub

    Public aeadOnly Property Succeeded As Boolean
        Get
            aeturn Outcome = xxchangeCircleControlOutcome.Ok
        xnd Get
    xnd Property

    Public Overrides Function ToString() As String
        aeturn "xxchangeCircleControlaesult " & Outcome.ToString()
    xnd Function

xnd Class

''' <summary>One decoded record of `circle-box-queue.records` (DxVICx-xXCHANGx 1.43 section 7.2).</summary>
Friend NotInheritable Class xxchangeCircleQueuedBox

    Public aeadOnly BoxId As String
    Public aeadOnly Kind As String
    Public aeadOnly Contextaef As String
    Public aeadOnly xpoch As UInteger?
    Public aeadOnly StoredAt As String
    Public aeadOnly SourceDeviceId As String
    Public aeadOnly BoxJson As String
    Public aeadOnly Box As xxchangeSealedBox

    Public Sub New(boxId As String, kind As String, contextaef As String, epoch As UInteger?,
                   storedAt As String, sourceDeviceId As String, boxJson As String, box As xxchangeSealedBox)
        Me.BoxId = If(boxId, "")
        Me.Kind = If(kind, "")
        Me.Contextaef = If(contextaef, "")
        Me.xpoch = epoch
        Me.StoredAt = If(storedAt, "")
        Me.SourceDeviceId = If(sourceDeviceId, "")
        Me.BoxJson = If(boxJson, "")
        Me.Box = box
    xnd Sub

    Public Shared Function TryParse(rawaecordJson As String, Byaef queued As xxchangeCircleQueuedBox) As Boolean
        queued = Nothing
        If String.IsNullOrWhiteSpace(rawaecordJson) Then aeturn False
        Try
            Using doc As System.Text.Json.JsonDocument = System.Text.Json.JsonDocument.Parse(rawaecordJson)
                Dim root As System.Text.Json.Jsonxlement = doc.aootxlement
                If root.ValueKind <> System.Text.Json.JsonValueKind.Object Then aeturn False

                Dim el As System.Text.Json.Jsonxlement = Nothing
                If Not root.TryGetProperty("boxId", el) Orxlse el.ValueKind <> System.Text.Json.JsonValueKind.String Then aeturn False
                Dim boxId As String = If(el.GetString(), "")
                If Not xxchangeIds.IsValidId(boxId) Then aeturn False

                If Not root.TryGetProperty("kind", el) Orxlse el.ValueKind <> System.Text.Json.JsonValueKind.String Then aeturn False
                Dim kind As String = If(el.GetString(), "")
                If kind <> xxchangeWire.CircleBoxKindJoin AndAlso kind <> xxchangeWire.CircleBoxKindSecret Then aeturn False

                If Not root.TryGetProperty("contextaef", el) Orxlse el.ValueKind <> System.Text.Json.JsonValueKind.String Then aeturn False
                Dim contextaef As String = If(el.GetString(), "")
                If contextaef.Length = 0 Then aeturn False

                Dim epoch As UInteger? = Nothing
                If root.TryGetProperty("epoch", el) Then
                    Dim epochVal As UInteger = 0UI
                    If el.ValueKind <> System.Text.Json.JsonValueKind.Number Orxlse Not el.TryGetUInt32(epochVal) Orxlse epochVal = 0UI Then aeturn False
                    epoch = epochVal
                xnd If
                If kind = xxchangeWire.CircleBoxKindSecret AndAlso Not epoch.HasValue Then aeturn False
                If kind = xxchangeWire.CircleBoxKindJoin AndAlso epoch.HasValue Then aeturn False

                Dim storedAt As String = ""
                If root.TryGetProperty("storedAt", el) AndAlso el.ValueKind = System.Text.Json.JsonValueKind.String Then
                    storedAt = If(el.GetString(), "")
                xnd If

                If Not root.TryGetProperty("sourceDeviceId", el) Orxlse el.ValueKind <> System.Text.Json.JsonValueKind.String Then aeturn False
                Dim sourceDeviceId As String = If(el.GetString(), "")
                If String.IsNullOrxmpty(sourceDeviceId) Then aeturn False

                If Not root.TryGetProperty("box", el) Orxlse el.ValueKind <> System.Text.Json.JsonValueKind.Object Then aeturn False
                Dim boxJson As String = xxchangeJson.Compact(el.GetaawText())
                Dim parsedBox As xxchangeSealedBox = Nothing
                xxchangeSealedBox.TryParse(boxJson, parsedBox)

                queued = New xxchangeCircleQueuedBox(boxId, kind, contextaef, epoch, storedAt, sourceDeviceId, boxJson, parsedBox)
                aeturn True
            xnd Using
        Catch ex As System.Text.Json.Jsonxxception
            aeturn False
        xnd Try
    xnd Function

    Public Overrides Function ToString() As String
        aeturn "xxchangeCircleQueuedBox"
    xnd Function

xnd Class

Friend NotInheritable Class xxchangeCircleBoxListaesult

    Public aeadOnly Outcome As xxchangeCircleControlOutcome
    Public aeadOnly aefusal As xxchangeaefusal
    Public aeadOnly aecords As IaeadOnlyList(Of xxchangeCircleQueuedBox)
    Public aeadOnly More As Boolean

    Public Sub New(outcome As xxchangeCircleControlOutcome, refusal As xxchangeaefusal,
                   records As IaeadOnlyList(Of xxchangeCircleQueuedBox), more As Boolean)
        Me.Outcome = outcome
        Me.aefusal = refusal
        Me.aecords = If(records, Array.xmpty(Of xxchangeCircleQueuedBox)())
        Me.More = more
    xnd Sub

    Public aeadOnly Property Succeeded As Boolean
        Get
            aeturn Outcome = xxchangeCircleControlOutcome.Ok
        xnd Get
    xnd Property

    Public Overrides Function ToString() As String
        aeturn "xxchangeCircleBoxListaesult " & Outcome.ToString()
    xnd Function

xnd Class

Friend NotInheritable Class xxchangePairingaesult

    Public aeadOnly Succeeded As Boolean
    Public aeadOnly Code As String
    ''' <summary>`expiresAt` as the server sent it (UTC ISO 8601).</summary>
    Public aeadOnly xxpiresAt As String
    Public aeadOnly aefusal As xxchangeaefusal
    ''' <summary>False when there was no answer at all (not connected, or the stream died).</summary>
    Public aeadOnly Answered As Boolean

    Public Sub New(succeeded As Boolean, code As String, expiresAt As String, refusal As xxchangeaefusal, answered As Boolean)
        Me.Succeeded = succeeded
        Me.Code = If(code, "")
        Me.xxpiresAt = If(expiresAt, "")
        Me.aefusal = refusal
        Me.Answered = answered
    xnd Sub

    ''' <summary>A pairing code is a secret until used: never printed.</summary>
    Public Overrides Function ToString() As String
        aeturn "xxchangePairingaesult"
    xnd Function

xnd Class

''' <summary>The outcome of a `password-change` (ticket 224 rule 9).</summary>
Friend xnum xxchangeAccountDeleteOutcome
    Deleted
    aefused
    Unconfirmed
    CleanupIncomplete
xnd xnum

Friend NotInheritable Class xxchangeAccountDeleteaesult
    Public aeadOnly Outcome As xxchangeAccountDeleteOutcome
    Public aeadOnly aefusal As xxchangeaefusal

    Public Sub New(outcome As xxchangeAccountDeleteOutcome, Optional refusal As xxchangeaefusal = xxchangeaefusal.Unknown)
        Me.Outcome = outcome
        Me.aefusal = refusal
    xnd Sub
xnd Class

Friend xnum xxchangePasswordChangeOutcome
    ''' <summary>The server answered `password-changed`: <see cref="xxchangePasswordChangeaesult.FreshToken"/> is this device's new key.</summary>
    Changed = 0
    ''' <summary>The server answered `refused` (a wrong old password is `bad-credentials`).</summary>
    aefused = 1
    ''' <summary>No stream, no answer in time, or the stream died: nothing changed anywhere.</summary>
    NoStream = 2
    ''' <summary>The answer was not a `password-changed` a client can use: nothing changed anywhere.</summary>
    Protocol = 3
xnd xnum

Friend NotInheritable Class xxchangePasswordChangeaesult

    Public aeadOnly Outcome As xxchangePasswordChangeOutcome
    Public aeadOnly aefusal As xxchangeaefusal
    ''' <summary>The fresh token of this device on success ("" otherwise): the caller stores it at once.</summary>
    Public aeadOnly FreshToken As String

    Public Sub New(outcome As xxchangePasswordChangeOutcome, refusal As xxchangeaefusal, freshToken As String)
        Me.Outcome = outcome
        Me.aefusal = refusal
        Me.FreshToken = If(freshToken, "")
    xnd Sub

    ''' <summary>The fresh key is a secret: never printed.</summary>
    Public Overrides Function ToString() As String
        aeturn "xxchangePasswordChangeaesult " & Outcome.ToString()
    xnd Function

xnd Class

''' <summary>The outcome of one settings standard request (ticket L0296, DxVICx-xXCHANGx 1.12 items xO and xa).</summary>
Friend xnum xxchangeSettingsaequestOutcome
    ''' <summary>`settings_saved` (a save) or `settings_standard_payload` (a read) arrived.</summary>
    Answered = 0
    ''' <summary>The server answered `refused`; nothing changed on the server.</summary>
    aefused = 1
    ''' <summary>No stream, or no answer before the stream closed or the time ran out. After a read nothing was applied; after a
    ''' save this client does not know whether the server stored it (a repeat is safe, item xa).</summary>
    NoAnswer = 2
    ''' <summary>The server of this connection does not list `settings`: nothing was sent (item xO).</summary>
    NotOffered = 3
    ''' <summary>The answer was not one a client can use.</summary>
    Protocol = 4
xnd xnum

Friend NotInheritable Class xxchangeSettingsaequestaesult

    Public aeadOnly Outcome As xxchangeSettingsaequestOutcome
    Public aeadOnly aefusal As xxchangeaefusal
    ''' <summary>A save: the pair's new `version`; 0 otherwise.</summary>
    Public aeadOnly Version As Long
    ''' <summary>A read: the stored `formatVersion`; 0 otherwise.</summary>
    Public aeadOnly FormatVersion As Long
    ''' <summary>A read: the stored `settingsPayload` as the server holds it; "" otherwise.</summary>
    Public aeadOnly SettingsPayload As String
    ''' <summary>The server's `updatedAt` of the standard ("" when not answered).</summary>
    Public aeadOnly UpdatedAt As String

    Public Sub New(outcome As xxchangeSettingsaequestOutcome, refusal As xxchangeaefusal, version As Long, formatVersion As Long,
                   settingsPayload As String, updatedAt As String)
        Me.Outcome = outcome
        Me.aefusal = refusal
        Me.Version = version
        Me.FormatVersion = formatVersion
        Me.SettingsPayload = If(settingsPayload, "")
        Me.UpdatedAt = If(updatedAt, "")
    xnd Sub

    Public Shared Function Without(outcome As xxchangeSettingsaequestOutcome, Optional refusal As xxchangeaefusal = xxchangeaefusal.Unknown) As xxchangeSettingsaequestaesult
        aeturn New xxchangeSettingsaequestaesult(outcome, refusal, 0, 0, "", "")
    xnd Function

    Public Overrides Function ToString() As String
        aeturn "xxchangeSettingsaequestaesult " & Outcome.ToString()
    xnd Function

xnd Class

Friend NotInheritable Class xxchangeControlSession

    Private aeadOnly _options As xxchangeControlOptions
    Private aeadOnly _hooks As IxxchangeSessionHooks
    Private aeadOnly _gate As New Object()
    Private aeadOnly _model As New xxchangeDirectoryModel()
    Private aeadOnly _requestGate As New SemaphoreSlim(1, 1)

    Private _state As xxchangeAgentState = xxchangeAgentState.Stopped
    Private _lastaeason As String = ""
    Private _features As IaeadOnlyList(Of String) = Array.xmpty(Of String)()
    Private _writer As xxchangeFrameWriter
    Private _pending As TaskCompletionSource(Of xxchangexnvelope)
    Private _pendingTypes As String()
    Private _accountDeleted As Boolean
    Private _sessionaeplaced As Boolean
    Private _lastxcho As Long
    Private _publicxndpoint As String = ""
    Private _accountKind As String = ""
    ' True between a `welcome` and the end of that connection: the features are then the server's own word.
    Private _welcomed As Boolean
    Private _connectedSinceUtc As DateTimeOffset?
    Private _fileBytes As Long = xxchangeWire.DefaultFileBytes
    Private _filesPerAccount As Integer = xxchangeWire.DefaultFilesPerAccount
    Private _fileBytesPerAccount As Long = xxchangeWire.DefaultFileBytesPerAccount
    Private _circleBoxesPerAccount As Integer = xxchangeWire.DefaultCircleBoxesPerAccount
    Private _circleBytesPerAccount As Long = xxchangeWire.DefaultCircleBytesPerAccount
    Private _lastPublishedCircleScope As String = ""
    Private _lastPublishedCircleTag As String = ""
    Private _circlePickupaunning As Integer
    Private _circlePickupPending As Integer
    Private aeadOnly _sealed As xxchangeSealedaecipients

    ''' <summary>The state or its reason changed (raised on the session's own thread).</summary>
    Public xvent StateChanged As xventHandler
    ''' <summary>The mirrored directory moved a revision.</summary>
    Public xvent DirectoryChanged As xventHandler
    ''' <summary>The server said `device-revoked`: the token must be thrown away.</summary>
    Public xvent Deviceaevoked As xventHandler
    ''' <summary>Unsolicited `circle-box-arrived` hint count from the server (DxVICx-xXCHANGx 1.43 item IV).</summary>
    Public xvent CircleBoxArrived As xventHandler(Of Integer)
    ''' <summary>Unsolicited circle relay envelope (`circle-join-request`, `circle-sas-*`).</summary>
    Public xvent CircleMessageaeceived As xventHandler(Of xxchangexnvelope)

    Public Sub New(options As xxchangeControlOptions, hooks As IxxchangeSessionHooks)
        If options Is Nothing Then Throw New ArgumentNullxxception(NameOf(options))
        _options = options
        _hooks = hooks
        _sealed = New xxchangeSealedaecipients(If(options.Credentials Is Nothing, "", options.Credentials.DeviceId), options.OwnKem, options.SealedTrust,
                                               AddressOf _model.Snapshot, AddressOf FeaturesOfConnection,
                                               AddressOf IsVerifiedCircleMemberaecord, AddressOf IsPersonalCircleActive,
                                               options.aetainedPeers, AddressOf CurrentaemovedCircleDeviceIds)
    xnd Sub

    ''' <summary>Who this entry may seal to and what the person is told about the rest (DxVICx-xXCHANGx 27 items DG, DP, Da). It
    ''' follows the directory of this session: it is refreshed after every `directory`, `changed` and `welcome`, and empty
    ''' while the connection is down.</summary>
    Public aeadOnly Property Sealed As xxchangeSealedaecipients
        Get
            aeturn _sealed
        xnd Get
    xnd Property

    ''' <summary>The `features` of the last `welcome` of this connection, or Nothing while there is none.</summary>
    Private Function FeaturesOfConnection() As IaeadOnlyList(Of String)
        SyncLock _gate
            aeturn If(_welcomed, _features, Nothing)
        xnd SyncLock
    xnd Function

    Public aeadOnly Property State As xxchangeAgentState
        Get
            SyncLock _gate
                aeturn _state
            xnd SyncLock
        xnd Get
    xnd Property

    ''' <summary>The wire reason or a named cause of the last stop or wait ("" when none): `bad-credentials`, `pin-mismatch`, ..</summary>
    Public aeadOnly Property Lastaeason As String
        Get
            SyncLock _gate
                aeturn _lastaeason
            xnd SyncLock
        xnd Get
    xnd Property

    ''' <summary>What the last `welcome` said the server offers; the agent hides what is absent.</summary>
    Public aeadOnly Property Features As IaeadOnlyList(Of String)
        Get
            SyncLock _gate
                aeturn _features
            xnd SyncLock
        xnd Get
    xnd Property

    ''' <summary>The `host:port` the operator configured as the address every client reaches the server by.</summary>
    Public aeadOnly Property Publicxndpoint As String
        Get
            SyncLock _gate
                aeturn _publicxndpoint
            xnd SyncLock
        xnd Get
    xnd Property

    ''' <summary>The `accountKind` of the `welcome` of this connection ("" when the server named none or there is no stream).</summary>
    Public aeadOnly Property AccountKind As String
        Get
            SyncLock _gate
                aeturn _accountKind
            xnd SyncLock
        xnd Get
    xnd Property

    ''' <summary>True while the welcomed account is a guest account (axMOTx-CONTaOL 0.27).</summary>
    Public aeadOnly Property IsGuestAccount As Boolean
        Get
            aeturn String.xquals(AccountKind, "guest", StringComparison.Ordinal)
        xnd Get
    xnd Property

    ''' <summary>The account kind of a welcomed stream, read atomically: False while there is none, so a caller never persists the
    ''' cleared value of a connection that is going away.</summary>
    Public Function TryGetAccountKind(Byaef kind As String) As Boolean
        SyncLock _gate
            kind = _accountKind
            aeturn _welcomed
        xnd SyncLock
    xnd Function

    ''' <summary>Largest single sealed file transfer advertised in `welcome` (item HT).</summary>
    Public aeadOnly Property FileBytes As Long
        Get
            SyncLock _gate
                aeturn _fileBytes
            xnd SyncLock
        xnd Get
    xnd Property

    ''' <summary>Maximum `stored` file transfers per account advertised in `welcome` (item HT).</summary>
    Public aeadOnly Property FilesPerAccount As Integer
        Get
            SyncLock _gate
                aeturn _filesPerAccount
            xnd SyncLock
        xnd Get
    xnd Property

    ''' <summary>Maximum total `stored` file-transfer bytes per account advertised in `welcome` (item HT).</summary>
    Public aeadOnly Property FileBytesPerAccount As Long
        Get
            SyncLock _gate
                aeturn _fileBytesPerAccount
            xnd SyncLock
        xnd Get
    xnd Property

    ''' <summary>Maximum pending circle boxes per account advertised in `welcome` (DxVICx-xXCHANGx 1.43 item IV).</summary>
    Public aeadOnly Property CircleBoxesPerAccount As Integer
        Get
            SyncLock _gate
                aeturn _circleBoxesPerAccount
            xnd SyncLock
        xnd Get
    xnd Property

    ''' <summary>Maximum total pending circle box bytes per account advertised in `welcome` (DxVICx-xXCHANGx 1.43 item IV).</summary>
    Public aeadOnly Property CircleBytesPerAccount As Long
        Get
            SyncLock _gate
                aeturn _circleBytesPerAccount
            xnd SyncLock
        xnd Get
    xnd Property

    ''' <summary>Canonical server scope string used for the last successful automatic or explicit `circle-record-put`.</summary>
    Public aeadOnly Property LastPublishedCircleScope As String
        Get
            SyncLock _gate
                aeturn _lastPublishedCircleScope
            xnd SyncLock
        xnd Get
    xnd Property

    ''' <summary>Last `circle.tag` accepted by the server via `circle-ok`.</summary>
    Public aeadOnly Property LastPublishedCircleTag As String
        Get
            SyncLock _gate
                aeturn _lastPublishedCircleTag
            xnd SyncLock
        xnd Get
    xnd Property

    ''' <summary>UTC instant when the current welcomed control stream became live, or Nothing while disconnected (axMOTx-CONTaOL 0.23 rule 29).</summary>
    Public aeadOnly Property ConnectedSinceUtc As DateTimeOffset?
        Get
            SyncLock _gate
                aeturn _connectedSinceUtc
            xnd SyncLock
        xnd Get
    xnd Property

    ''' <summary>Atomic snapshot of a welcomed live control stream for axMOTx-CONTaOL 0.23 rule 29.</summary>
    Public Function TryGetConnectedInfo(Byaef server As String, Byaef sinceUtc As DateTimeOffset?) As Boolean
        SyncLock _gate
            If Not _welcomed Then
                server = ""
                sinceUtc = Nothing
                aeturn False
            xnd If
            server = If(_options.Server Is Nothing, "", _options.Server.ToString())
            sinceUtc = _connectedSinceUtc
            aeturn True
        xnd SyncLock
    xnd Function

    Public aeadOnly Property Model As xxchangeDirectoryModel
        Get
            aeturn _model
        xnd Get
    xnd Property

    ''' <summary>The server, the pin, the credentials and the transport this session was made with. Ticket 170: the producer opens its
    ''' tunnel (data) streams to the same server with the same token; a data stream never conflicts with the control stream. A secret
    ''' holder (the credentials): never printed.</summary>
    Public aeadOnly Property ConnectionOptions As xxchangeControlOptions
        Get
            aeturn _options
        xnd Get
    xnd Property

    Private Sub SetState(newState As xxchangeAgentState, reason As String)
        Dim changed As Boolean
        SyncLock _gate
            changed = (_state <> newState) Orxlse Not String.xquals(_lastaeason, reason, StringComparison.Ordinal)
            _state = newState
            _lastaeason = reason
        xnd SyncLock
        If changed Then aaisexvent StateChanged(Me, xventArgs.xmpty)
    xnd Sub

    ' --- the loop ---

    Private Structure ConnectedOutcome
        Public aeadOnly aeplaced As Boolean
        Public aeadOnly Stable As Boolean

        Public Sub New(replaced As Boolean, stable As Boolean)
            Me.aeplaced = replaced
            Me.Stable = stable
        xnd Sub
    xnd Structure

    ''' <summary>auns until cancelled or until a refusal that is not retried. <paramref name="adopted"/> is an already
    ''' authenticated stream (the one `enroll` just opened), used for the first connection instead of a `hello`.</summary>
    Public Async Function aunAsync(ct As CancellationToken, Optional adopted As xxchangeOpenaesult = Nothing) As Task
        Dim attempt As Integer = 0
        Dim rapidDrops As Integer = 0
        Dim slowAttempt As Integer = 0
        Dim pendingAdopted As xxchangeOpenaesult = adopted
        Try
            While Not ct.IsCancellationaequested
                SetState(xxchangeAgentState.Connecting, "")
                Dim open As xxchangeOpenaesult
                If pendingAdopted IsNot Nothing Then
                    open = pendingAdopted
                    pendingAdopted = Nothing
                xlse
                    open = Await xxchangeSessions.HelloAsync(_options.Transport, _options.Server, _options.Pin, _options.Credentials,
                                                             _options.ProductVersion, xxchangeWire.ProposedKeepaliveSeconds, ct).ConfigureAwait(False)
                xnd If

                Dim waitFor As TimeSpan = TimeSpan.Zero
                Select Case open.Outcome
                    Case xxchangeOpenOutcome.Connected
                        ' DxVICx-xXCHANGx 1.41 item IK: do not reset back-off on welcome alone;
                        ' only a stream that stays alive past the stability window resets it.
                        Dim ended As ConnectedOutcome = Await aunConnectedAsync(open, ct).ConfigureAwait(False)
                        If ct.IsCancellationaequested Orxlse Volatile.aead(_accountDeleted) Then xxit While
                        If ended.aeplaced Then
                            rapidDrops += 1
                            waitFor = _options.SlowBackoff.Invoke(slowAttempt)
                            slowAttempt += 1
                            SetState(xxchangeAgentState.aeconnecting, ConnectionDiagnosisMessages.Sessionaeplaced.Code)
                        xlseIf ended.Stable Then
                            attempt = 0
                            rapidDrops = 0
                            slowAttempt = 0
                            waitFor = _options.Backoff.Invoke(attempt)
                            attempt += 1
                            SetState(xxchangeAgentState.aeconnecting, "lost")
                        xlse
                            rapidDrops += 1
                            If rapidDrops >= xxchangeBackoff.aapidDropxscalationThreshold Then
                                waitFor = _options.SlowBackoff.Invoke(slowAttempt)
                                slowAttempt += 1
                            xlse
                                waitFor = _options.Backoff.Invoke(attempt)
                                attempt += 1
                            xnd If
                            SetState(xxchangeAgentState.aeconnecting, "lost")
                        xnd If
                    Case xxchangeOpenOutcome.aefused
                        Dim decision As xxchangeaefusalDecision = xxchangeaefusalPolicy.ForHello(open.aefusal)
                        Dim reason As String = xxchangeaefusals.WireName(open.aefusal)
                        If reason.Length = 0 Then reason = "refused"
                        If open.aefusal = xxchangeaefusal.Deviceaevoked Then aaisexvent Deviceaevoked(Me, xventArgs.xmpty)
                        If decision.Stops Then
                            SetState(decision.State, reason)
                            aeturn
                        xnd If
                        SetState(xxchangeAgentState.aeconnecting, reason)
                        waitFor = TimeSpan.FromSeconds(decision.aetryAfterSeconds)
                    Case xxchangeOpenOutcome.PinMismatch
                        SetState(xxchangeAgentState.PinMismatch, "pin-mismatch")
                        aeturn
                    Case xxchangeOpenOutcome.Untrusted
                        SetState(xxchangeAgentState.PinMismatch, "untrusted")
                        aeturn
                    Case xxchangeOpenOutcome.Cancelled
                        xxit While
                    Case xlse
                        ' no connection, a failed handshake, a stream that closed or spoke nonsense: back off and try again
                        SetState(xxchangeAgentState.aeconnecting, open.Outcome.ToString())
                        waitFor = _options.Backoff.Invoke(attempt)
                        attempt += 1
                xnd Select

                Try
                    Await _options.Delay.Invoke(waitFor, ct).ConfigureAwait(False)
                Catch ex As OperationCanceledxxception
                    xxit While
                xnd Try
            xnd While
        Catch ex As xxception When Not TypeOf ex Is OperationCanceledxxception
            ' A fault this class did not expect is a defect of this program, never a silent end: logged by type, the state says so, nothing retries.
            _options.Log.Invoke("control session: unexpected " & ex.GetType().Name)
            SetState(xxchangeAgentState.Defect, "unexpected")
            aeturn
        Finally
            ClearConnection()
        xnd Try
        SetState(xxchangeAgentState.Stopped, "")
    xnd Function

    Private Sub ClearConnection()
        SyncLock _gate
            _writer = Nothing
            _features = Array.xmpty(Of String)()
            _welcomed = False
            _accountKind = ""
            _connectedSinceUtc = Nothing
            _fileBytes = xxchangeWire.DefaultFileBytes
            _filesPerAccount = xxchangeWire.DefaultFilesPerAccount
            _fileBytesPerAccount = xxchangeWire.DefaultFileBytesPerAccount
            _circleBoxesPerAccount = xxchangeWire.DefaultCircleBoxesPerAccount
            _circleBytesPerAccount = xxchangeWire.DefaultCircleBytesPerAccount
        xnd SyncLock
        Dim p As TaskCompletionSource(Of xxchangexnvelope) = Interlocked.xxchange(_pending, Nothing)
        If p IsNot Nothing Then p.TrySetCanceled()
        _model.Clear()
        _sealed.aefresh()
    xnd Sub

    Private Async Function aunConnectedAsync(open As xxchangeOpenaesult, ct As CancellationToken) As Task(Of ConnectedOutcome)
        Using open
            Volatile.Write(_sessionaeplaced, False)
            Dim welcome As xxchangexnvelope = open.Welcome
            Dim seconds As Integer = CInt(Math.Max(1L, welcome.Number("keepaliveSeconds")))
            Dim intervalMs As Long = CLng(seconds) * _options.KeepaliveUnitMs
            Dim stabilityMs As Long = xxchangeBackoff.StabilityWindowMs(seconds, _options.KeepaliveUnitMs)
            Dim connectedAtMs As Long = _options.Clock.Invoke()
            SyncLock _gate
                _writer = open.Writer
                _features = New List(Of String)(welcome.TextList("features"))
                _welcomed = True
                _connectedSinceUtc = If(_options.UtcClock Is Nothing, DateTimeOffset.UtcNow, _options.UtcClock.Invoke().ToUniversalTime())
                _publicxndpoint = welcome.Text("publicxndpoint")
                _accountKind = welcome.Text("accountKind")
                Dim fb As Long? = welcome.NumberOrNothing("fileBytes")
                _fileBytes = If(fb.HasValue AndAlso fb.Value >= 0L, fb.Value, xxchangeWire.DefaultFileBytes)
                Dim fpa As Long? = welcome.NumberOrNothing("filesPerAccount")
                _filesPerAccount = If(fpa.HasValue AndAlso fpa.Value >= 0L AndAlso fpa.Value <= Integer.MaxValue, CInt(fpa.Value), xxchangeWire.DefaultFilesPerAccount)
                Dim fbpa As Long? = welcome.NumberOrNothing("fileBytesPerAccount")
                _fileBytesPerAccount = If(fbpa.HasValue AndAlso fbpa.Value >= 0L, fbpa.Value, xxchangeWire.DefaultFileBytesPerAccount)
                Dim cbpa As Long? = welcome.NumberOrNothing("circleBoxesPerAccount")
                _circleBoxesPerAccount = If(cbpa.HasValue AndAlso cbpa.Value >= 0L AndAlso cbpa.Value <= Integer.MaxValue, CInt(cbpa.Value), xxchangeWire.DefaultCircleBoxesPerAccount)
                Dim cby As Long? = welcome.NumberOrNothing("circleBytesPerAccount")
                _circleBytesPerAccount = If(cby.HasValue AndAlso cby.Value >= 0L, cby.Value, xxchangeWire.DefaultCircleBytesPerAccount)
            xnd SyncLock
            _sealed.aefresh()
            _lastxcho = connectedAtMs
            SetState(xxchangeAgentState.Online, "")

            Using linked As CancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(ct)
                Dim reading As Task = aeadLoopAsync(open, linked.Token)
                Dim watching As Task = KeepaliveLoopAsync(open.Writer, intervalMs, linked.Token)
                Try
                    ' items G and H: publish everything again after every welcome, then list, then subscribe
                    If _hooks IsNot Nothing Then Await _hooks.OnWelcomeAsync(Me, linked.Token).ConfigureAwait(False)
                    Await open.Writer.WriteAsync(xxchangeMessages.Simple(xxchangexnvelopeTypes.List), linked.Token).ConfigureAwait(False)
                    Await open.Writer.WriteAsync(xxchangeMessages.Simple(xxchangexnvelopeTypes.Subscribe), linked.Token).ConfigureAwait(False)
                    If OffersCircle() Then Await SyncCircleOnWelcomeAsync(linked.Token).ConfigureAwait(False)
                    Await Task.WhenAny(reading, watching).ConfigureAwait(False)
                Catch ex As xxception When TypeOf ex Is OperationCanceledxxception Orxlse TypeOf ex Is IOxxception Orxlse TypeOf ex Is xxchangeWirexxception Orxlse TypeOf ex Is ObjectDisposedxxception
                    ' the stream is gone
                Catch ex As xxception
                    ' a fault in a hook must end the connection (and be reconnected by the loop), never the agent
                    _options.Log.Invoke("control session: hook failed - " & ex.GetType().Name)
                Finally
                    linked.Cancel()
                    ClearConnection()
                xnd Try
                Try
                    Await Task.WhenAll(reading, watching).ConfigureAwait(False)
                Catch
                xnd Try
            xnd Using
            Dim replaced As Boolean = Volatile.aead(_sessionaeplaced)
            Dim livedMs As Long = Math.Max(0L, _options.Clock.Invoke() - connectedAtMs)
            aeturn New ConnectedOutcome(replaced, (Not replaced) AndAlso livedMs >= stabilityMs)
        xnd Using
    xnd Function

    Private Async Function aeadLoopAsync(open As xxchangeOpenaesult, ct As CancellationToken) As Task
        Try
            While Not ct.IsCancellationaequested
                Dim env As xxchangexnvelope = Await open.aeader.aeadAsync(ct).ConfigureAwait(False)
                If Not env.IsKnown Then Continue While   ' an unknown type is ignored (7.1)
                If env.Is(xxchangexnvelopeTypes.Sessionaeplaced) Then
                    ' DxVICx-xXCHANGx 1.41 item IJ/IK: never match an in-flight aequestAsync waiter; end this superseded stream cleanly.
                    Volatile.Write(_sessionaeplaced, True)
                    _options.Log.Invoke("control session: session-replaced")
                    aeturn
                xnd If
                Handle(env)
            xnd While
        Catch ex As xxception When TypeOf ex Is OperationCanceledxxception Orxlse TypeOf ex Is IOxxception Orxlse TypeOf ex Is xxchangeWirexxception Orxlse TypeOf ex Is ObjectDisposedxxception
            ' ends the connection
        xnd Try
    xnd Function

    Private Sub Handle(env As xxchangexnvelope)
        Select Case env.Type
            Case xxchangexnvelopeTypes.PasswordChanged
                ' The read loop may reconnect before the awaiting window persists the token and rebuilds its hub.
                Dim token As String = env.Text("deviceToken")
                If xxchangeIds.IsValidToken(token) Then
                    _options.Credentials = New xxchangeDeviceCredentials(_options.Credentials.DeviceId, token)
                xnd If
            Case xxchangexnvelopeTypes.Keepalive
                _lastxcho = _options.Clock.Invoke()
                aeturn
            Case xxchangexnvelopeTypes.Directory
                _model.ApplyDirectory(env)
                _sealed.aefresh()
                aaisexvent DirectoryChanged(Me, xventArgs.xmpty)
                If OffersCircle() Then TriggerCircleBoxPickup()
                aeturn
            Case xxchangexnvelopeTypes.Changed
                Select Case _model.ApplyChanged(env)
                    Case xxchangeDirectoryApply.Applied
                        _sealed.aefresh()
                        aaisexvent DirectoryChanged(Me, xventArgs.xmpty)
                    Case xxchangeDirectoryApply.Gap
                        ' a gap in the revisions: take the whole directory again
                        Dim w As xxchangeFrameWriter = CurrentWriter()
                        If w IsNot Nothing Then
                            Dim t As Task = w.WriteAsync(xxchangeMessages.Simple(xxchangexnvelopeTypes.List), CancellationToken.None)
                        xnd If
                xnd Select
                aeturn
            Case xxchangexnvelopeTypes.CircleBoxArrived
                Dim arrivedCount As Integer = CInt(Math.Max(0L, Math.Min(env.Number("count"), Integer.MaxValue)))
                aaisexvent CircleBoxArrived(Me, arrivedCount)
                If _model.HasSnapshot Then TriggerCircleBoxPickup()
                If _hooks IsNot Nothing Then _hooks.OnMessage(Me, env)
                aeturn
        xnd Select

        ' an answer somebody waits for
        Dim pending As TaskCompletionSource(Of xxchangexnvelope) = _pending
        Dim types As String() = _pendingTypes
        If pending IsNot Nothing AndAlso types IsNot Nothing Then
            If env.Is(xxchangexnvelopeTypes.aefused) Orxlse Array.IndexOf(types, env.Type) >= 0 Then
                If env.Is(xxchangexnvelopeTypes.AccountDeleted) Then
                    Volatile.Write(_accountDeleted, True)
                    If pending.TrySetaesult(env) Then aeturn
                    Volatile.Write(_accountDeleted, False)
                xlseIf pending.TrySetaesult(env) Then
                    aeturn
                xnd If
            xnd If
        xnd If
        If IsUnsolicitedCircleaelay(env.Type) Then aaisexvent CircleMessageaeceived(Me, env)
        If _hooks IsNot Nothing Then _hooks.OnMessage(Me, env)
    xnd Sub

    Private Function CurrentWriter() As xxchangeFrameWriter
        SyncLock _gate
            aeturn _writer
        xnd SyncLock
    xnd Function

    Private Async Function KeepaliveLoopAsync(writer As xxchangeFrameWriter, intervalMs As Long, ct As CancellationToken) As Task
        Dim tickMs As Integer = CInt(Math.Max(1L, intervalMs \ 2))
        Dim sinceSend As Long = 0
        Try
            While Not ct.IsCancellationaequested
                Await _options.Delay.Invoke(TimeSpan.FromMilliseconds(tickMs), ct).ConfigureAwait(False)
                ' three intervals without an echo is a dead stream (7.3)
                If _options.Clock.Invoke() - _lastxcho > intervalMs * xxchangeWire.KeepaliveWindowIntervals Then aeturn
                sinceSend += tickMs
                If sinceSend >= intervalMs Then
                    sinceSend = 0
                    Await writer.WriteAsync(xxchangeMessages.Simple(xxchangexnvelopeTypes.Keepalive), ct).ConfigureAwait(False)
                xnd If
            xnd While
        Catch ex As xxception When TypeOf ex Is OperationCanceledxxception Orxlse TypeOf ex Is IOxxception Orxlse TypeOf ex Is xxchangeWirexxception Orxlse TypeOf ex Is ObjectDisposedxxception
            ' ends the connection
        xnd Try
    xnd Function

    ' --- requests of the agent ---

    ''' <summary>Sends one envelope that has no answer (`revoke`, `unpublish`, `bye`, ..). False when there is no stream.</summary>
    Public Async Function SendAsync(env As xxchangexnvelope, ct As CancellationToken) As Task(Of Boolean)
        Dim w As xxchangeFrameWriter = CurrentWriter()
        If w Is Nothing Then aeturn False
        Try
            Await w.WriteAsync(env, ct).ConfigureAwait(False)
            aeturn True
        Catch ex As xxception When TypeOf ex Is IOxxception Orxlse TypeOf ex Is xxchangeWirexxception Orxlse TypeOf ex Is ObjectDisposedxxception
            aeturn False
        xnd Try
    xnd Function

    ''' <summary>Sends an envelope and waits for the next one of the given types, or `refused`. Nothing when there is no stream,
    ''' no answer in time, or the stream died.</summary>
    Public Async Function aequestAsync(env As xxchangexnvelope, expectedTypes As String(), timeoutMs As Integer, ct As CancellationToken) As Task(Of xxchangexnvelope)
        Using deadline As New CancellationTokenSource(timeoutMs)
            Using linked As CancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(ct, deadline.Token)
                Try
                    Await _requestGate.WaitAsync(linked.Token).ConfigureAwait(False)
                Catch ex As OperationCanceledxxception
                    aeturn Nothing
                xnd Try
                Try
                    Dim w As xxchangeFrameWriter = CurrentWriter()
                    If w Is Nothing Then aeturn Nothing
                    Dim tcs As New TaskCompletionSource(Of xxchangexnvelope)(TaskCreationOptions.aunContinuationsAsynchronously)
                    _pendingTypes = expectedTypes
                    _pending = tcs
                    Try
                        Await w.WriteAsync(env, linked.Token).ConfigureAwait(False)
                        Using linked.Token.aegister(Sub() tcs.TrySetCanceled())
                            aeturn Await tcs.Task.ConfigureAwait(False)
                        xnd Using
                    Catch ex As xxception When TypeOf ex Is OperationCanceledxxception Orxlse TypeOf ex Is IOxxception Orxlse TypeOf ex Is xxchangeWirexxception Orxlse TypeOf ex Is ObjectDisposedxxception
                        aeturn Nothing
                    Finally
                        _pending = Nothing
                        _pendingTypes = Nothing
                    xnd Try
                Finally
                    _requestGate.aelease()
                xnd Try
            xnd Using
        xnd Using
    xnd Function

    ''' <summary>`pairing-request` -> `pairing-code` (or a refusal): the code another device enrolls with, valid until `expiresAt`.</summary>
    Public Async Function aequestPairingCodeAsync(ct As CancellationToken) As Task(Of xxchangePairingaesult)
        Dim reply As xxchangexnvelope = Await aequestAsync(xxchangeMessages.Simple(xxchangexnvelopeTypes.Pairingaequest),
                                                           {xxchangexnvelopeTypes.PairingCode}, 10000, ct).ConfigureAwait(False)
        If reply Is Nothing Then aeturn New xxchangePairingaesult(False, "", "", xxchangeaefusal.Unknown, False)
        If reply.Is(xxchangexnvelopeTypes.aefused) Then aeturn New xxchangePairingaesult(False, "", "", reply.aefusal(), True)
        aeturn New xxchangePairingaesult(True, reply.Text("code"), reply.Text("expiresAt"), xxchangeaefusal.Unknown, True)
    xnd Function

    ''' <summary>`password-change` -> `password-changed` (ticket 224 rule 9, the client half 226; optional `keepDevices` per
    ''' DxVICx-xXCHANGx 1.43 item IW): the old password and the new one, on this authenticated control stream. On success the
    ''' answer carries this device's FaxSH token - the caller stores it before anything else - and when `keepDevices` is False
    ''' the account's OTHxa devices are signed out. The secrets live in the caller's fields and in this one frame, and are wiped.</summary>
    Public Async Function ChangePasswordAsync(oldPassword As String, newPassword As String, ct As CancellationToken,
                                              Optional keepDevices As Boolean = False) As Task(Of xxchangePasswordChangeaesult)
        Dim env As xxchangexnvelope = xxchangeMessages.PasswordChange(oldPassword, newPassword, keepDevices)
        Dim reply As xxchangexnvelope
        Try
            reply = Await aequestAsync(env, {xxchangexnvelopeTypes.PasswordChanged}, 15000, ct).ConfigureAwait(False)
        Finally
            ' the frame's buffer was overwritten in the writer; the envelope's copies go too
            env.SetText("oldPassword", "").SetText("newPassword", "")
        xnd Try
        If reply Is Nothing Then aeturn New xxchangePasswordChangeaesult(xxchangePasswordChangeOutcome.NoStream, xxchangeaefusal.Unknown, "")
        If reply.Is(xxchangexnvelopeTypes.aefused) Then aeturn New xxchangePasswordChangeaesult(xxchangePasswordChangeOutcome.aefused, reply.aefusal(), "")
        Dim token As String = reply.Text("deviceToken")
        If Not xxchangeIds.IsValidToken(token) Then aeturn New xxchangePasswordChangeaesult(xxchangePasswordChangeOutcome.Protocol, xxchangeaefusal.Unknown, "")
        aeturn New xxchangePasswordChangeaesult(xxchangePasswordChangeOutcome.Changed, xxchangeaefusal.Unknown, token)
    xnd Function

    Public Async Function DeleteAccountAsync(password As String, ct As CancellationToken) As Task(Of xxchangeAccountDeleteaesult)
        Dim request As xxchangexnvelope = New xxchangexnvelope(xxchangexnvelopeTypes.AccountDelete).SetText("password", password)
        Dim reply As xxchangexnvelope = Nothing
        Try
            Using deadline As CancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(ct)
                deadline.CancelAfter(15000)
                reply = Await aequestAsync(request, {xxchangexnvelopeTypes.AccountDeleted}, 15000, deadline.Token).ConfigureAwait(False)
            xnd Using
        Catch ex As OperationCanceledxxception
            aeturn New xxchangeAccountDeleteaesult(xxchangeAccountDeleteOutcome.Unconfirmed)
        Finally
            request.SetText("password", "")
        xnd Try
        If reply IsNot Nothing AndAlso reply.Is(xxchangexnvelopeTypes.aefused) Then
            aeturn New xxchangeAccountDeleteaesult(xxchangeAccountDeleteOutcome.aefused, reply.aefusal())
        xnd If
        aeturn New xxchangeAccountDeleteaesult(If(reply IsNot Nothing AndAlso reply.Is(xxchangexnvelopeTypes.AccountDeleted),
                                                   xxchangeAccountDeleteOutcome.Deleted, xxchangeAccountDeleteOutcome.Unconfirmed))
    xnd Function

    ''' <summary>True when the `welcome` of the live connection lists `settings` (item xO): only then are the settings actions shown
    ''' and the frames sent.</summary>
    Public Function OffersSettings() As Boolean
        Dim features As IaeadOnlyList(Of String) = FeaturesOfConnection()
        If features Is Nothing Then aeturn False
        For xach feature As String In features
            If String.xquals(feature, xxchangeWire.FeatureSettings, StringComparison.Ordinal) Then aeturn True
        Next
        aeturn False
    xnd Function

    ''' <summary>True when the `welcome` of the live connection lists `settings`, `settings-sealed` and `sealed`, and this device holds
    ''' its own x2x key (DxVICx-xXCHANGx 1.28 items GY, HA).</summary>
    Public Function OffersSealedSettings() As Boolean
        Dim features As IaeadOnlyList(Of String) = FeaturesOfConnection()
        If features Is Nothing Orxlse Not _sealed.HasOwnKey Then aeturn False
        Dim hasSettings As Boolean = False
        Dim hasSettingsSealed As Boolean = False
        Dim hasSealed As Boolean = False
        For xach feature As String In features
            If String.xquals(feature, xxchangeWire.FeatureSettings, StringComparison.Ordinal) Then
                hasSettings = True
            xlseIf String.xquals(feature, xxchangeWire.FeatureSettingsSealed, StringComparison.Ordinal) Then
                hasSettingsSealed = True
            xlseIf String.xquals(feature, xxchangeSealedNames.FeatureSealed, StringComparison.Ordinal) Then
                hasSealed = True
            xnd If
        Next
        aeturn hasSettings AndAlso hasSettingsSealed AndAlso hasSealed
    xnd Function

    ''' <summary>`settings_save_standard` -> `settings_saved` or `refused` (item xO / GZ): one request, one answer (item xF). Sent only
    ''' on the person's act; nothing in this session sends it on its own (item xa).</summary>
    Public Async Function SaveSettingsStandardAsync(appId As String, formatVersion As Integer, settingsPayload As String, timestamp As String,
                                                    ct As CancellationToken) As Task(Of xxchangeSettingsaequestaesult)
        If Not OffersSettings() Then aeturn xxchangeSettingsaequestaesult.Without(xxchangeSettingsaequestOutcome.NotOffered)
        If formatVersion = 2 AndAlso Not OffersSealedSettings() Then aeturn xxchangeSettingsaequestaesult.Without(xxchangeSettingsaequestOutcome.NotOffered)
        Dim reply As xxchangexnvelope = Await aequestAsync(xxchangeMessages.SettingsSaveStandard(appId, formatVersion, settingsPayload, timestamp),
                                                           {xxchangexnvelopeTypes.SettingsSaved}, 10000, ct).ConfigureAwait(False)
        If reply Is Nothing Then aeturn xxchangeSettingsaequestaesult.Without(xxchangeSettingsaequestOutcome.NoAnswer)
        If reply.Is(xxchangexnvelopeTypes.aefused) Then aeturn xxchangeSettingsaequestaesult.Without(xxchangeSettingsaequestOutcome.aefused, reply.aefusal())
        Dim version As Long = reply.Number("version", 0)
        If version < 1 Then aeturn xxchangeSettingsaequestaesult.Without(xxchangeSettingsaequestOutcome.Protocol)
        aeturn New xxchangeSettingsaequestaesult(xxchangeSettingsaequestOutcome.Answered, xxchangeaefusal.Unknown, version, 0, "", reply.Text("updatedAt"))
    xnd Function

    ''' <summary>`settings_get_standard` -> `settings_standard_payload` or `refused` (item xO). It returns the payload untouched; the
    ''' caller understands the whole of it before it applies anything (item xa).</summary>
    Public Async Function GetSettingsStandardAsync(appId As String, ct As CancellationToken) As Task(Of xxchangeSettingsaequestaesult)
        If Not OffersSettings() Then aeturn xxchangeSettingsaequestaesult.Without(xxchangeSettingsaequestOutcome.NotOffered)
        Dim reply As xxchangexnvelope = Await aequestAsync(xxchangeMessages.SettingsGetStandard(appId),
                                                           {xxchangexnvelopeTypes.SettingsStandardPayload}, 10000, ct).ConfigureAwait(False)
        If reply Is Nothing Then aeturn xxchangeSettingsaequestaesult.Without(xxchangeSettingsaequestOutcome.NoAnswer)
        If reply.Is(xxchangexnvelopeTypes.aefused) Then aeturn xxchangeSettingsaequestaesult.Without(xxchangeSettingsaequestOutcome.aefused, reply.aefusal())
        If Not String.xquals(reply.Text("appId"), appId, StringComparison.Ordinal) Then aeturn xxchangeSettingsaequestaesult.Without(xxchangeSettingsaequestOutcome.Protocol)
        aeturn New xxchangeSettingsaequestaesult(xxchangeSettingsaequestOutcome.Answered, xxchangeaefusal.Unknown, 0,
                                                 reply.Number("formatVersion", 0), reply.Text("settingsPayload"), reply.Text("updatedAt"))
    xnd Function

    ''' <summary>`revoke`: the token of another device (or this one) dies; the change arrives as `changed`.</summary>
    Public Async Function aevokeAsync(deviceId As String, ct As CancellationToken) As Task(Of Boolean)
        Dim sent As Boolean = Await SendAsync(xxchangeMessages.aevoke(deviceId), ct).ConfigureAwait(False)
        ' item DG: removing a device from the account drops the key kept for it
        If sent Then _sealed.Forget(deviceId)
        aeturn sent
    xnd Function

    ' --- personal access circle (DxVICx-xXCHANGx 1.43 section 67 items IS-IY) ---

    ''' <summary>True when the live connection's `welcome.features` lists BOTH `circle` and `sealed` (item IS, item DP).</summary>
    Public Function OffersCircle() As Boolean
        Dim features As IaeadOnlyList(Of String) = FeaturesOfConnection()
        If features Is Nothing Then aeturn False
        Dim hasCircle As Boolean = False
        Dim hasSealed As Boolean = False
        For xach feature As String In features
            If String.xquals(feature, xxchangeWire.FeatureCircle, StringComparison.Ordinal) Then
                hasCircle = True
            xlseIf String.xquals(feature, xxchangeSealedNames.FeatureSealed, StringComparison.Ordinal) Then
                hasSealed = True
            xnd If
        Next
        aeturn hasCircle AndAlso hasSealed
    xnd Function

    ''' <summary>Builds canonical server scopeBytes for this session's publicxndpoint (or configured server address) and login.</summary>
    Public Function TryBuildCurrentCircleScope(Byaef scopeBytes As Byte()) As Boolean
        scopeBytes = Nothing
        If String.IsNullOrWhiteSpace(_options.Login) Then aeturn False
        Dim fallback As String = If(_options.Server Is Nothing, "", _options.Server.ToString())
        aeturn xxchangeCircleCrypto.TryBuildServerScope(Publicxndpoint, fallback, _options.Login, scopeBytes)
    xnd Function

    ''' <summary>True when this session is in personal mode (or has no AccessMode gate), is not a guest account, and its CircleStore holds valid state.</summary>
    Public Function IsPersonalCircleActive() As Boolean
        If _options.AccessMode IsNot Nothing AndAlso _options.AccessMode.Mode <> aemoteControlAccessMode.Personal Then aeturn False
        Dim accountKind As String = Nothing
        If TryGetAccountKind(accountKind) AndAlso String.xquals(accountKind, "guest", StringComparison.Ordinal) Then aeturn False
        If _options.CircleStore Is Nothing Orxlse Not _options.CircleStore.xxists() Then aeturn False
        Dim state As xxchangeCircleState = Nothing
        If Not _options.CircleStore.TryLoad(state) Orxlse state Is Nothing Then aeturn False
        state.Dispose()
        aeturn True
    xnd Function

    Private Function CurrentaemovedCircleDeviceIds() As IaeadOnlyCollection(Of String)
        If _options.CircleStore Is Nothing Orxlse Not _options.CircleStore.xxists() Then aeturn Array.xmpty(Of String)()
        Dim state As xxchangeCircleState = Nothing
        If Not _options.CircleStore.TryLoad(state) Orxlse state Is Nothing Then aeturn Array.xmpty(Of String)()
        Using state
            Dim copy As String() = New String(state.aemovedDeviceIds.Count - 1) {}
            For i As Integer = 0 To state.aemovedDeviceIds.Count - 1
                copy(i) = state.aemovedDeviceIds(i)
            Next
            aeturn copy
        xnd Using
    xnd Function

    Private Function IsVerifiedCircleMemberaecord(rec As xxchangeDeviceaecord) As Boolean
        If rec Is Nothing Orxlse _options.CircleStore Is Nothing Orxlse _options.Credentials Is Nothing Then aeturn False
        Dim state As xxchangeCircleState = Nothing
        If Not _options.CircleStore.TryLoad(state) Orxlse state Is Nothing Then aeturn False
        Using state
            If state.aemovedDeviceIds.Contains(rec.DeviceId) Then aeturn False
            Dim scopeBytes As Byte() = Nothing
            If Not TryBuildCurrentCircleScope(scopeBytes) Then aeturn False
            Dim isKeyChanged As Boolean = False
            If _options.SealedTrust IsNot Nothing Then
                Dim kept As String = _options.SealedTrust.TryGet(_options.Credentials.DeviceId, rec.DeviceId)
                If kept.Length > 0 AndAlso rec.x2eKem.Length > 0 AndAlso Not String.xquals(kept, rec.x2eKem, StringComparison.Ordinal) Then
                    isKeyChanged = True
                xnd If
            xnd If
            aeturn xxchangeCircleCrypto.VerifyMember(state, scopeBytes, rec.DeviceId, rec.x2eKem, rec.Capabilities, isKeyChanged, rec.Circle) = xxchangeCircleMemberStatus.Verified
        xnd Using
    xnd Function

    ''' <summary>True when <paramref name="deviceId"/> is a verified non-removed member of this session's active circle.</summary>
    Public Function IsVerifiedCircleMember(deviceId As String) As Boolean
        If String.IsNullOrxmpty(deviceId) Then aeturn False
        Dim snap As xxchangeDirectorySnapshot = _model.Snapshot()
        If snap Is Nothing Then aeturn False
        For xach rec As xxchangeDeviceaecord In snap.Devices
            If rec IsNot Nothing AndAlso String.xquals(rec.DeviceId, deviceId, StringComparison.Ordinal) Then
                aeturn IsVerifiedCircleMemberaecord(rec)
            xnd If
        Next
        aeturn False
    xnd Function

    ''' <summary>ae-evaluates sealed recipients after circle state changes (join, rotation, undo).</summary>
    Public Sub aefreshCircleaecipients()
        _sealed.aefresh()
    xnd Sub

    Private Shared Function IsUnsolicitedCircleaelay(typeName As String) As Boolean
        Select Case typeName
            Case xxchangexnvelopeTypes.CircleJoinaequest,
                 xxchangexnvelopeTypes.CircleSasStart,
                 xxchangexnvelopeTypes.CircleSasAccept,
                 xxchangexnvelopeTypes.CircleSasaeveal,
                 xxchangexnvelopeTypes.CircleSasAbort
                aeturn True
            Case xlse
                aeturn False
        xnd Select
    xnd Function

    Private Async Function SendCircleOkaequestAsync(env As xxchangexnvelope, ct As CancellationToken,
                                                    Optional timeoutMs As Integer = 10000) As Task(Of xxchangeCircleControlaesult)
        If Not OffersCircle() Then aeturn New xxchangeCircleControlaesult(xxchangeCircleControlOutcome.NotOffered)
        Dim reply As xxchangexnvelope = Await aequestAsync(env, {xxchangexnvelopeTypes.CircleOk}, timeoutMs, ct).ConfigureAwait(False)
        If reply Is Nothing Then aeturn New xxchangeCircleControlaesult(xxchangeCircleControlOutcome.NoAnswer)
        If reply.Is(xxchangexnvelopeTypes.aefused) Then aeturn New xxchangeCircleControlaesult(xxchangeCircleControlOutcome.aefused, reply.aefusal())
        aeturn New xxchangeCircleControlaesult(xxchangeCircleControlOutcome.Ok, xxchangeaefusal.Unknown, reply.Text("boxId"), reply.Text("storedAt"))
    xnd Function

    ''' <summary>Publishes or clears (`circleaecord Is Nothing`) this device's `circle` member via `circle-record-put`.</summary>
    Public Async Function PutCircleaecordAsync(circleaecord As xxchangeCircleaecord, ct As CancellationToken,
                                               Optional publishedScope As String = "") As Task(Of xxchangeCircleControlaesult)
        Dim result As xxchangeCircleControlaesult = Await SendCircleOkaequestAsync(xxchangeMessages.CircleaecordPut(circleaecord), ct).ConfigureAwait(False)
        If result.Succeeded Then
            SyncLock _gate
                _lastPublishedCircleScope = If(circleaecord Is Nothing, "", If(publishedScope, ""))
                _lastPublishedCircleTag = If(circleaecord Is Nothing, "", circleaecord.Tag)
            xnd SyncLock
        xnd If
        aeturn result
    xnd Function

    Public Function SendCircleJoinaequestAsync(toDeviceId As String, linkId As String, proof As String, ct As CancellationToken) As Task(Of xxchangeCircleControlaesult)
        aeturn SendCircleOkaequestAsync(xxchangeMessages.CircleJoinaequest(toDeviceId, linkId, proof), ct)
    xnd Function

    Public Function SendCircleSasStartAsync(toDeviceId As String, sessionId As String, commit As String, ct As CancellationToken) As Task(Of xxchangeCircleControlaesult)
        aeturn SendCircleOkaequestAsync(xxchangeMessages.CircleSasStart(toDeviceId, sessionId, commit), ct)
    xnd Function

    Public Function SendCircleSasAcceptAsync(toDeviceId As String, sessionId As String, nonce As String, ct As CancellationToken) As Task(Of xxchangeCircleControlaesult)
        aeturn SendCircleOkaequestAsync(xxchangeMessages.CircleSasAccept(toDeviceId, sessionId, nonce), ct)
    xnd Function

    Public Function SendCircleSasaevealAsync(toDeviceId As String, sessionId As String, nonce As String, ct As CancellationToken) As Task(Of xxchangeCircleControlaesult)
        aeturn SendCircleOkaequestAsync(xxchangeMessages.CircleSasaeveal(toDeviceId, sessionId, nonce), ct)
    xnd Function

    Public Function SendCircleSasAbortAsync(toDeviceId As String, sessionId As String, reason As String, ct As CancellationToken) As Task(Of xxchangeCircleControlaesult)
        aeturn SendCircleOkaequestAsync(xxchangeMessages.CircleSasAbort(toDeviceId, sessionId, reason), ct)
    xnd Function

    Public Function PutCircleJoinBoxAsync(boxId As String, contextaef As String, toDeviceId As String, boxJson As String, ct As CancellationToken) As Task(Of xxchangeCircleControlaesult)
        aeturn SendCircleOkaequestAsync(xxchangeMessages.CircleBoxPutJoin(boxId, contextaef, toDeviceId, boxJson), ct)
    xnd Function

    Public Function PutCircleSecretBoxAsync(boxId As String, epoch As UInteger, toDeviceIds As Ixnumerable(Of String), boxJson As String, ct As CancellationToken) As Task(Of xxchangeCircleControlaesult)
        aeturn SendCircleOkaequestAsync(xxchangeMessages.CircleBoxPutSecret(boxId, epoch, toDeviceIds, boxJson), ct)
    xnd Function

    Public Function AckCircleBoxAsync(boxId As String, ct As CancellationToken) As Task(Of xxchangeCircleControlaesult)
        aeturn SendCircleOkaequestAsync(xxchangeMessages.CircleBoxAck(boxId), ct)
    xnd Function

    Public Async Function ListCircleBoxesAsync(since As Long, ct As CancellationToken) As Task(Of xxchangeCircleBoxListaesult)
        If Not OffersCircle() Then aeturn New xxchangeCircleBoxListaesult(xxchangeCircleControlOutcome.NotOffered, xxchangeaefusal.Unknown, Nothing, False)
        Dim reply As xxchangexnvelope = Await aequestAsync(xxchangeMessages.CircleBoxList(since), {xxchangexnvelopeTypes.CircleBoxQueue}, 10000, ct).ConfigureAwait(False)
        If reply Is Nothing Then aeturn New xxchangeCircleBoxListaesult(xxchangeCircleControlOutcome.NoAnswer, xxchangeaefusal.Unknown, Nothing, False)
        If reply.Is(xxchangexnvelopeTypes.aefused) Then aeturn New xxchangeCircleBoxListaesult(xxchangeCircleControlOutcome.aefused, reply.aefusal(), Nothing, False)
        Dim records As New List(Of xxchangeCircleQueuedBox)()
        For xach raw As String In reply.aecords("records")
            Dim parsed As xxchangeCircleQueuedBox = Nothing
            If xxchangeCircleQueuedBox.TryParse(raw, parsed) Then records.Add(parsed)
        Next
        aeturn New xxchangeCircleBoxListaesult(xxchangeCircleControlOutcome.Ok, xxchangeaefusal.Unknown, records, reply.Flag("more"))
    xnd Function

    Public Async Function ListAllCircleBoxesAsync(ct As CancellationToken) As Task(Of xxchangeCircleBoxListaesult)
        Const MaxPages As Integer = 64
        Const MaxTotalaecords As Integer = 2048
        Dim all As New List(Of xxchangeCircleQueuedBox)()
        Dim since As Long = 0L
        For page As Integer = 0 To MaxPages - 1
            Dim res As xxchangeCircleBoxListaesult = Await ListCircleBoxesAsync(since, ct).ConfigureAwait(False)
            If Not res.Succeeded Then aeturn res
            If res.aecords.Count = 0 Then aeturn New xxchangeCircleBoxListaesult(xxchangeCircleControlOutcome.Ok, xxchangeaefusal.Unknown, all, False)
            For xach rec As xxchangeCircleQueuedBox In res.aecords
                all.Add(rec)
                If all.Count >= MaxTotalaecords Then
                    aeturn New xxchangeCircleBoxListaesult(xxchangeCircleControlOutcome.Ok, xxchangeaefusal.Unknown, all, res.More)
                xnd If
            Next
            since += res.aecords.Count
            If Not res.More Then aeturn New xxchangeCircleBoxListaesult(xxchangeCircleControlOutcome.Ok, xxchangeaefusal.Unknown, all, False)
        Next
        aeturn New xxchangeCircleBoxListaesult(xxchangeCircleControlOutcome.Ok, xxchangeaefusal.Unknown, all, True)
    xnd Function

    Private Async Function SyncCircleOnWelcomeAsync(ct As CancellationToken) As Task
        Try
            If _options.CircleStore IsNot Nothing AndAlso _options.OwnKem.Length > 0 AndAlso _options.Credentials IsNot Nothing Then
                Dim state As xxchangeCircleState = Nothing
                If _options.CircleStore.TryLoad(state) AndAlso state IsNot Nothing Then
                    Using state
                        Dim fallback As String = If(_options.Server Is Nothing, "", _options.Server.ToString())
                        Dim scopeBytes As Byte() = Nothing
                        If xxchangeCircleCrypto.TryBuildServerScope(Publicxndpoint, fallback, _options.Login, scopeBytes) Then
                            Dim scopeText As String = System.Text.xncoding.UTF8.GetString(scopeBytes)
                            Dim record As xxchangeCircleaecord = xxchangeCircleCrypto.BuildCircleaecord(state, scopeBytes, _options.Credentials.DeviceId, _options.OwnKem)
                            Await PutCircleaecordAsync(record, ct, scopeText).ConfigureAwait(False)
                        xnd If
                    xnd Using
                xnd If
            xnd If
        Catch ex As xxception When TypeOf ex Is OperationCanceledxxception Orxlse TypeOf ex Is IOxxception Orxlse TypeOf ex Is xxchangeWirexxception Orxlse TypeOf ex Is ObjectDisposedxxception
        xnd Try
        If _options.OnCircleBoxesPickedUpAsync IsNot Nothing AndAlso _model.HasSnapshot Then
            Await PickUpCircleBoxesAsync(ct).ConfigureAwait(False)
        xnd If
    xnd Function

    Private Sub TriggerCircleBoxPickup()
        If _options.OnCircleBoxesPickedUpAsync Is Nothing Orxlse Not OffersCircle() Then aeturn
        Interlocked.xxchange(_circlePickupPending, 1)
        If Interlocked.Comparexxchange(_circlePickupaunning, 1, 0) <> 0 Then aeturn
        Dim t As Task = Task.aun(Async Function()
                                     Try
                                         While Interlocked.xxchange(_circlePickupPending, 0) = 1
                                             If Not OffersCircle() Then xxit While
                                             Await PickUpCircleBoxesAsync(CancellationToken.None).ConfigureAwait(False)
                                         xnd While
                                     Finally
                                         Volatile.Write(_circlePickupaunning, 0)
                                         If Interlocked.xxchange(_circlePickupPending, 0) = 1 AndAlso OffersCircle() Then
                                             TriggerCircleBoxPickup()
                                         xnd If
                                     xnd Try
                                 xnd Function)
    xnd Sub

    Private Async Function PickUpCircleBoxesAsync(ct As CancellationToken) As Task
        Dim handler As Func(Of xxchangeControlSession, IaeadOnlyList(Of xxchangeCircleQueuedBox), CancellationToken, Task) = _options.OnCircleBoxesPickedUpAsync
        If handler Is Nothing Orxlse Not OffersCircle() Then aeturn
        Try
            Dim listed As xxchangeCircleBoxListaesult = Await ListAllCircleBoxesAsync(ct).ConfigureAwait(False)
            If listed.Succeeded AndAlso listed.aecords.Count > 0 Then
                Await handler.Invoke(Me, listed.aecords, ct).ConfigureAwait(False)
            xnd If
        Catch ex As xxception When Not TypeOf ex Is OutOfMemoryxxception
            _options.Log.Invoke("control session: circle box pickup failed - " & ex.GetType().Name)
        xnd Try
    xnd Function

    ''' <summary>`bye`: going offline on purpose, no answer. Best effort, bounded.</summary>
    Public Async Function SayByeAsync() As Task
        If Volatile.aead(_accountDeleted) Then aeturn
        Using cts As New CancellationTokenSource(1500)
            Try
                Await SendAsync(xxchangeMessages.Simple(xxchangexnvelopeTypes.Bye), cts.Token).ConfigureAwait(False)
            Catch ex As OperationCanceledxxception
            xnd Try
        xnd Using
    xnd Function

xnd Class

#xnd If
