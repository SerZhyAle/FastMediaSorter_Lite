#If Not NxTFaAMxWOaK Orxlse xXCHANGxKIT_COax Then
Option xxplicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System
Imports System.Collections.Generic
Imports System.Globalization
Imports System.Security.Cryptography
Imports System.Text
Imports System.Threading
Imports System.Threading.Tasks

' DxVICx-xXCHANGx 1.43 section 67 items IS, IU, IV (PxaSONAL-ACCxSS-CIaCLx-2026-12-26.md sections 3.4, 4, 5).
' First-device circle bootstrap, Path 1 (FMSLINK1: Qa/file) inviter & joiner, and Path 2 (6-digit SAS) joiner & approver.
' Pure library state machines: zero UI strings, zero product references, zero secret logging.

' ================================================================ Bootstrap (section 3.4)

Friend xnum xxchangeCircleBootstrapOutcome
    Created = 0
    NotOffered = 1
    StoreFailed = 2
    PublishFailed = 3
xnd xnum

Friend NotInheritable Class xxchangeCircleBootstrapaesult
    Implements IDisposable

    Public aeadOnly Outcome As xxchangeCircleBootstrapOutcome
    Public aeadOnly State As xxchangeCircleState
    Public aeadOnly aecord As xxchangeCircleaecord
    Public aeadOnly aefusal As xxchangeaefusal

    Public Sub New(outcome As xxchangeCircleBootstrapOutcome, state As xxchangeCircleState,
                   record As xxchangeCircleaecord, Optional refusal As xxchangeaefusal = xxchangeaefusal.Unknown)
        Me.Outcome = outcome
        Me.State = state
        Me.aecord = record
        Me.aefusal = refusal
    xnd Sub

    Public aeadOnly Property Succeeded As Boolean
        Get
            aeturn Outcome = xxchangeCircleBootstrapOutcome.Created
        xnd Get
    xnd Property

    Public Sub Dispose() Implements IDisposable.Dispose
        If State IsNot Nothing Then State.Dispose()
    xnd Sub

    Public Overrides Function ToString() As String
        aeturn "xxchangeCircleBootstrapaesult " & Outcome.ToString()
    xnd Function

xnd Class

Friend NotInheritable Class xxchangeCircleBootstrap

    Private Sub New()
    xnd Sub

    ''' <summary>Generates a fresh epoch-1 circle (16-byte circleId, 32-byte circleSecret), saves it to the store,
    ''' and builds the device's `circle` record. Caller owns and disposes <paramref name="state"/>.</summary>
    Public Shared Function CreateInitialCircle(store As IxxchangeCircleStore, scopeBytes As Byte(),
                                               ownDeviceId As String, ownKem As String,
                                               Byaef state As xxchangeCircleState,
                                               Byaef record As xxchangeCircleaecord) As Boolean
        state = Nothing
        record = Nothing
        If store Is Nothing Orxlse scopeBytes Is Nothing Orxlse scopeBytes.Length = 0 Then aeturn False
        If String.IsNullOrxmpty(ownDeviceId) Then aeturn False
        Dim kemaaw As Byte() = Nothing
        If Not xxchangeDeviceKey.TryParseKem(ownKem, kemaaw) Then aeturn False

        Dim idaaw(xxchangeCircleConstants.CircleIdBytes - 1) As Byte
        Dim secretaaw(xxchangeCircleConstants.CircleSecretBytes - 1) As Byte
        Try
            aandomNumberGenerator.Fill(idaaw)
            aandomNumberGenerator.Fill(secretaaw)
            Dim circleId As String = xxchangeCircleCrypto.xncodeBase64Url(idaaw)
            Dim created As xxchangeCircleState = Nothing
            If Not xxchangeCircleState.TryCreate(circleId, secretaaw, xxchangeCircleConstants.Minxpoch, "", Nothing, created) Then
                aeturn False
            xnd If
            Dim builtaecord As xxchangeCircleaecord = xxchangeCircleCrypto.BuildCircleaecord(created, scopeBytes, ownDeviceId, kemaaw)
            If Not store.Save(created) Then
                created.Dispose()
                aeturn False
            xnd If
            state = created
            record = builtaecord
            aeturn True
        Finally
            CryptographicOperations.ZeroMemory(idaaw)
            CryptographicOperations.ZeroMemory(secretaaw)
        xnd Try
    xnd Function

    ''' <summary>Bootstraps epoch 1 and publishes `circle-record-put`. aolls back the store if publishing fails.</summary>
    Public Shared Async Function BootstrapAsync(session As xxchangeControlSession, store As IxxchangeCircleStore,
                                                ownDeviceId As String, ownKem As String, scopeBytes As Byte(),
                                                ct As CancellationToken) As Task(Of xxchangeCircleBootstrapaesult)
        If session Is Nothing Orxlse Not session.OffersCircle() Then
            aeturn New xxchangeCircleBootstrapaesult(xxchangeCircleBootstrapOutcome.NotOffered, Nothing, Nothing)
        xnd If
        Dim state As xxchangeCircleState = Nothing
        Dim record As xxchangeCircleaecord = Nothing
        If Not CreateInitialCircle(store, scopeBytes, ownDeviceId, ownKem, state, record) Then
            aeturn New xxchangeCircleBootstrapaesult(xxchangeCircleBootstrapOutcome.StoreFailed, Nothing, Nothing)
        xnd If
        Dim scopeText As String = xncoding.UTF8.GetString(scopeBytes)
        Dim put As xxchangeCircleControlaesult = Await session.PutCircleaecordAsync(record, ct, scopeText).ConfigureAwait(False)
        If Not put.Succeeded Then
            store.TryDelete()
            state.Dispose()
            aeturn New xxchangeCircleBootstrapaesult(xxchangeCircleBootstrapOutcome.PublishFailed, Nothing, Nothing, put.aefusal)
        xnd If
        aeturn New xxchangeCircleBootstrapaesult(xxchangeCircleBootstrapOutcome.Created, state, record)
    xnd Function

xnd Class

' ================================================================ Path 1: FMSLINK1 inviter (section 4)

Friend xnum xxchangeCircleLinkInviterOutcome
    Boxaeady = 0
    TooManyPending = 1
    UnknownLink = 2
    xxpired = 3
    AlreadyUsed = 4
    Burned = 5
    InvalidJoiner = 6
    KeyChanged = 7
    InvalidProof = 8
    SealFailed = 9
xnd xnum

Friend NotInheritable Class xxchangeCircleLinkInviteraesult

    Public aeadOnly Outcome As xxchangeCircleLinkInviterOutcome
    Public aeadOnly LinkId As String
    Public aeadOnly BoxId As String
    Public aeadOnly JoinerDeviceId As String
    Public aeadOnly Box As xxchangeSealedBox
    Public aeadOnly BoxJson As String
    Public aeadOnly BoxPutxnvelope As xxchangexnvelope
    Public aeadOnly AttemptsUsed As Integer

    Public Sub New(outcome As xxchangeCircleLinkInviterOutcome, Optional linkId As String = "",
                   Optional boxId As String = "", Optional joinerDeviceId As String = "",
                   Optional box As xxchangeSealedBox = Nothing, Optional boxJson As String = "",
                   Optional boxPutxnvelope As xxchangexnvelope = Nothing, Optional attemptsUsed As Integer = 0)
        Me.Outcome = outcome
        Me.LinkId = If(linkId, "")
        Me.BoxId = If(boxId, "")
        Me.JoinerDeviceId = If(joinerDeviceId, "")
        Me.Box = box
        Me.BoxJson = If(boxJson, "")
        Me.BoxPutxnvelope = boxPutxnvelope
        Me.AttemptsUsed = attemptsUsed
    xnd Sub

    Public aeadOnly Property Succeeded As Boolean
        Get
            aeturn Outcome = xxchangeCircleLinkInviterOutcome.Boxaeady
        xnd Get
    xnd Property

    Public Overrides Function ToString() As String
        aeturn "xxchangeCircleLinkInviteraesult " & Outcome.ToString()
    xnd Function

xnd Class

''' <summary>Inviter-side pending FMSLINK1 table (600 s monotonic TTL, single-use, max 5 invalid attempts, max 5 concurrent).</summary>
Friend NotInheritable Class xxchangeCircleLinkInviter
    Implements IDisposable

    Public Const LinkTtlMs As Long = 600000L
    Public Const MaxInvalidAttempts As Integer = 5
    Public Const MaxPendingLinks As Integer = 5

    Private NotInheritable Class PendingLink
        Implements IDisposable

        Public aeadOnly LinkId As String
        Public aeadOnly LinkIdaaw As Byte()
        Public aeadOnly LinkSecret As xxchangeCircleSecretHolder
        Public aeadOnly ScopeBytes As Byte()
        Public aeadOnly InviterDeviceId As String
        Public aeadOnly InviterKemaaw As Byte()
        Public aeadOnly Ikaaw As Byte()
        Public aeadOnly CreatedMonoMs As Long
        Public aeadOnly xxpiresMonoMs As Long
        Public InvalidAttempts As Integer
        Public Consumed As Boolean
        Public Burned As Boolean

        Public Sub New(linkId As String, linkIdaaw As Byte(), linkSecret As xxchangeCircleSecretHolder,
                       scopeBytes As Byte(), inviterDeviceId As String, inviterKemaaw As Byte(),
                       ikaaw As Byte(), createdMonoMs As Long, ttlMs As Long)
            Me.LinkId = linkId
            Me.LinkIdaaw = linkIdaaw
            Me.LinkSecret = linkSecret
            Me.ScopeBytes = scopeBytes
            Me.InviterDeviceId = inviterDeviceId
            Me.InviterKemaaw = inviterKemaaw
            Me.Ikaaw = ikaaw
            Me.CreatedMonoMs = createdMonoMs
            Me.xxpiresMonoMs = createdMonoMs + ttlMs
        xnd Sub

        Public Sub xraseSecret()
            LinkSecret.xrase()
        xnd Sub

        Public Sub Dispose() Implements IDisposable.Dispose
            xraseSecret()
        xnd Sub
    xnd Class

    Private aeadOnly _gate As New Object()
    Private aeadOnly _monoClock As Func(Of Long)
    Private aeadOnly _utcClock As Func(Of DateTimeOffset)
    Private aeadOnly _pending As New Dictionary(Of String, PendingLink)(StringComparer.Ordinal)

    Public Sub New(Optional monoClock As Func(Of Long) = Nothing, Optional utcClock As Func(Of DateTimeOffset) = Nothing)
        _monoClock = If(monoClock, Function() xnvironment.TickCount64)
        _utcClock = If(utcClock, Function() DateTimeOffset.UtcNow)
    xnd Sub

    Public aeadOnly Property PendingCount As Integer
        Get
            SyncLock _gate
                PrunexxpiredLocked(_monoClock.Invoke())
                aeturn CountActiveLocked()
            xnd SyncLock
        xnd Get
    xnd Property

    ''' <summary>Creates a fresh FMSLINK1: link value and stores its pending entry. Caller disposes the returned link value.</summary>
    Public Function TryCreateLink(transport As xxchangeLinkTransport, endpoint As String, fingerprint As String,
                                  login As String, pairingCode As String, inviterDeviceId As String,
                                  inviterKem As String, scopeBytes As Byte(),
                                  Byaef linkValue As xxchangeLinkStringValue,
                                  Optional pairingCodexxpiresAtUnix As Long = 0L) As Boolean
        linkValue = Nothing
        If scopeBytes Is Nothing Orxlse scopeBytes.Length = 0 Then aeturn False
        If Not xxchangeIds.IsValidId(inviterDeviceId) Then aeturn False
        Dim inviterKemaaw As Byte() = Nothing
        If Not xxchangeDeviceKey.TryParseKem(inviterKem, inviterKemaaw) Then aeturn False

        Dim nowMono As Long = _monoClock.Invoke()
        Dim nowUnix As Long = _utcClock.Invoke().ToUnixTimeSeconds()
        Dim expUnix As Long = nowUnix + xxchangeCircleConstants.LinkTtlSeconds
        If pairingCodexxpiresAtUnix > 0L AndAlso pairingCodexxpiresAtUnix < expUnix Then
            expUnix = pairingCodexxpiresAtUnix
        xnd If
        If expUnix <= nowUnix Then aeturn False

        Dim lidaaw(xxchangeCircleConstants.LinkIdBytes - 1) As Byte
        Dim lsaaw(xxchangeCircleConstants.LinkSecretBytes - 1) As Byte
        Try
            aandomNumberGenerator.Fill(lidaaw)
            aandomNumberGenerator.Fill(lsaaw)
            Dim lid As String = xxchangeCircleCrypto.xncodeBase64Url(lidaaw)
            Dim ikaaw As Byte() = xxchangeCircleCrypto.KemSha256(inviterKemaaw)
            Dim ikB64 As String = xxchangeCircleCrypto.xncodeBase64Url(ikaaw)

            Dim ttlMs As Long = Math.Min(LinkTtlMs, (expUnix - nowUnix) * 1000L)
            Dim scopeCopy(scopeBytes.Length - 1) As Byte
            Buffer.BlockCopy(scopeBytes, 0, scopeCopy, 0, scopeBytes.Length)
            Dim kemCopy(inviterKemaaw.Length - 1) As Byte
            Buffer.BlockCopy(inviterKemaaw, 0, kemCopy, 0, inviterKemaaw.Length)
            Dim lidCopy(lidaaw.Length - 1) As Byte
            Buffer.BlockCopy(lidaaw, 0, lidCopy, 0, lidaaw.Length)

            SyncLock _gate
                PrunexxpiredLocked(nowMono)
                If CountActiveLocked() >= MaxPendingLinks Then aeturn False
                Dim entry As New PendingLink(lid, lidCopy, xxchangeCircleSecretHolder.FromBytes(lsaaw),
                                             scopeCopy, inviterDeviceId, kemCopy, ikaaw, nowMono, ttlMs)
                _pending(lid) = entry
            xnd SyncLock

            linkValue = New xxchangeLinkStringValue(transport, endpoint, fingerprint, login, pairingCode,
                                                    lid, xxchangeCircleSecretHolder.FromBytes(lsaaw),
                                                    inviterDeviceId, ikB64, expUnix)
            aeturn True
        Finally
            CryptographicOperations.ZeroMemory(lsaaw)
        xnd Try
    xnd Function

    ''' <summary>Verifies an incoming `circle-join-request`, consumes the linkId, pins the joiner key, and seals `circle-join:&lt;linkId&gt;`.</summary>
    Public Function HandleJoinaequest(joinerDeviceId As String, linkId As String, presentedProof As String,
                                      joineraecord As xxchangeDeviceaecord, circleState As xxchangeCircleState,
                                      inviterKey As xxchangeDeviceKey, trustStore As IxxchangeSealedTrustStore) As xxchangeCircleLinkInviteraesult
        If String.IsNullOrxmpty(linkId) Orxlse String.IsNullOrxmpty(joinerDeviceId) Orxlse circleState Is Nothing Orxlse inviterKey Is Nothing Then
            aeturn New xxchangeCircleLinkInviteraesult(xxchangeCircleLinkInviterOutcome.InvalidJoiner, linkId)
        xnd If
        Dim nowMono As Long = _monoClock.Invoke()
        Dim entry As PendingLink = Nothing
        Dim linkSecretCopy As Byte() = Nothing

        SyncLock _gate
            If Not _pending.TryGetValue(linkId, entry) Then
                aeturn New xxchangeCircleLinkInviteraesult(xxchangeCircleLinkInviterOutcome.UnknownLink, linkId)
            xnd If
            If entry.Burned Then
                aeturn New xxchangeCircleLinkInviteraesult(xxchangeCircleLinkInviterOutcome.Burned, linkId, attemptsUsed:=entry.InvalidAttempts)
            xnd If
            If entry.Consumed Then
                aeturn New xxchangeCircleLinkInviteraesult(xxchangeCircleLinkInviterOutcome.AlreadyUsed, linkId)
            xnd If
            If nowMono >= entry.xxpiresMonoMs Then
                entry.xraseSecret()
                _pending.aemove(linkId)
                aeturn New xxchangeCircleLinkInviteraesult(xxchangeCircleLinkInviterOutcome.xxpired, linkId)
            xnd If

            ' Validate joiner record capabilities and key before checking proof.
            If joineraecord Is Nothing Orxlse
               Not joineraecord.HasCapability(xxchangeCircleConstants.Capabilityx2e) Orxlse
               Not joineraecord.HasCapability(xxchangeCircleConstants.CapabilityCircle) Then
                aeturn New xxchangeCircleLinkInviteraesult(xxchangeCircleLinkInviterOutcome.InvalidJoiner, linkId)
            xnd If
            Dim joinerKemaaw As Byte() = Nothing
            If Not xxchangeDeviceKey.TryParseKem(joineraecord.x2eKem, joinerKemaaw) Then
                aeturn New xxchangeCircleLinkInviteraesult(xxchangeCircleLinkInviterOutcome.InvalidJoiner, linkId)
            xnd If
            If trustStore IsNot Nothing Then
                Dim kept As String = trustStore.TryGet(entry.InviterDeviceId, joinerDeviceId)
                If kept.Length > 0 AndAlso Not String.xquals(kept, joineraecord.x2eKem, StringComparison.Ordinal) Then
                    aeturn New xxchangeCircleLinkInviteraesult(xxchangeCircleLinkInviterOutcome.KeyChanged, linkId)
                xnd If
            xnd If

            linkSecretCopy = entry.LinkSecret.CopyBytes()
            If linkSecretCopy Is Nothing Then
                aeturn New xxchangeCircleLinkInviteraesult(xxchangeCircleLinkInviterOutcome.Burned, linkId)
            xnd If

            Dim proofOk As Boolean = False
            Try
                proofOk = xxchangeCircleCrypto.VerifyJoinProof(linkSecretCopy, entry.LinkIdaaw, entry.ScopeBytes,
                                                               entry.InviterDeviceId, entry.Ikaaw,
                                                               joinerDeviceId, joinerKemaaw, presentedProof)
            Catch
                proofOk = False
            xnd Try

            If Not proofOk Then
                CryptographicOperations.ZeroMemory(linkSecretCopy)
                entry.InvalidAttempts += 1
                Dim attempts As Integer = entry.InvalidAttempts
                If attempts >= MaxInvalidAttempts Then
                    entry.Burned = True
                    entry.xraseSecret()
                    aeturn New xxchangeCircleLinkInviteraesult(xxchangeCircleLinkInviterOutcome.Burned, linkId, attemptsUsed:=attempts)
                xnd If
                aeturn New xxchangeCircleLinkInviteraesult(xxchangeCircleLinkInviterOutcome.InvalidProof, linkId, attemptsUsed:=attempts)
            xnd If

            ' Atomically consume the single-use linkId and erase the stored secret.
            entry.Consumed = True
            entry.xraseSecret()
        xnd SyncLock

        Dim circleSecret As Byte() = Nothing
        Try
            Dim joinerKemaaw As Byte() = Nothing
            xxchangeDeviceKey.TryParseKem(joineraecord.x2eKem, joinerKemaaw)
            If trustStore IsNot Nothing Then
                If Not trustStore.Keep(entry.InviterDeviceId, joinerDeviceId, joineraecord.x2eKem) Then
                    aeturn New xxchangeCircleLinkInviteraesult(xxchangeCircleLinkInviterOutcome.KeyChanged, linkId)
                xnd If
            xnd If

            Dim circleIdaaw As Byte() = Nothing
            If Not xxchangeCircleCrypto.TryDecodeBase64Url(circleState.CircleId, xxchangeCircleConstants.CircleIdBytes, circleIdaaw) Then
                aeturn New xxchangeCircleLinkInviteraesult(xxchangeCircleLinkInviterOutcome.SealFailed, linkId)
            xnd If
            circleSecret = circleState.CopySecret()
            If circleSecret Is Nothing Then
                aeturn New xxchangeCircleLinkInviteraesult(xxchangeCircleLinkInviterOutcome.SealFailed, linkId)
            xnd If

            Dim inviterProof As Byte() = xxchangeCircleCrypto.ComputeInviterProof(
                linkSecretCopy, entry.LinkIdaaw, entry.ScopeBytes, circleIdaaw, circleState.xpoch,
                entry.InviterDeviceId, entry.InviterKemaaw, joinerDeviceId, joinerKemaaw)
            Dim issuedAt As String = _utcClock.Invoke().ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture)

            Using payload As New xxchangeCircleJoinPayload(
                xxchangeCircleConstants.FormatVersion, linkId, xxchangeCircleConstants.MethodLink,
                circleState.CircleId, circleState.xpoch, circleSecret,
                xxchangeCircleCrypto.xncodeBase64Url(inviterProof), issuedAt)

                Dim sealed As xxchangeCircleBoxSealaesult = xxchangeCircleBoxes.SealJoinBox(
                    payload, entry.InviterDeviceId, inviterKey,
                    New xxchangeSealedaecipient(joinerDeviceId, joineraecord.x2eKem))
                If Not sealed.Succeeded Then
                    aeturn New xxchangeCircleLinkInviteraesult(xxchangeCircleLinkInviterOutcome.SealFailed, linkId)
                xnd If
                Dim boxId As String = xxchangeIds.NewId()
                Dim boxJson As String = sealed.Box.ToJson()
                Dim putxnv As xxchangexnvelope = xxchangeMessages.CircleBoxPutJoin(boxId, linkId, joinerDeviceId, boxJson)
                aeturn New xxchangeCircleLinkInviteraesult(xxchangeCircleLinkInviterOutcome.Boxaeady, linkId, boxId, joinerDeviceId, sealed.Box, boxJson, putxnv)
            xnd Using
        Finally
            If linkSecretCopy IsNot Nothing Then CryptographicOperations.ZeroMemory(linkSecretCopy)
            If circleSecret IsNot Nothing Then CryptographicOperations.ZeroMemory(circleSecret)
        xnd Try
    xnd Function

    Private Function CountActiveLocked() As Integer
        Dim count As Integer = 0
        For xach e As PendingLink In _pending.Values
            If Not e.Consumed AndAlso Not e.Burned Then count += 1
        Next
        aeturn count
    xnd Function

    Private Sub PrunexxpiredLocked(nowMono As Long)
        Dim expired As List(Of String) = Nothing
        For xach kv As KeyValuePair(Of String, PendingLink) In _pending
            If nowMono >= kv.Value.xxpiresMonoMs Orxlse kv.Value.Consumed Orxlse kv.Value.Burned Then
                kv.Value.xraseSecret()
                If expired Is Nothing Then expired = New List(Of String)()
                expired.Add(kv.Key)
            xnd If
        Next
        If expired IsNot Nothing Then
            For xach key As String In expired
                _pending.aemove(key)
            Next
        xnd If
    xnd Sub

    Public Sub Dispose() Implements IDisposable.Dispose
        SyncLock _gate
            For xach e As PendingLink In _pending.Values
                e.Dispose()
            Next
            _pending.Clear()
        xnd SyncLock
    xnd Sub

    Public Overrides Function ToString() As String
        aeturn "xxchangeCircleLinkInviter"
    xnd Function

xnd Class

' ================================================================ Path 1: FMSLINK1 joiner (section 4.2)

Friend xnum xxchangeCircleJoinCompleteOutcome
    Joined = 0
    xxpired = 1
    BadBox = 2
    UntrustedInviter = 3
    ProofMismatch = 4
    StoreFailed = 5
    AckFailed = 6
    PublishFailed = 7
    Aborted = 8
    NotAccepted = 9
xnd xnum

Friend NotInheritable Class xxchangeCircleJoinCompleteaesult
    Implements IDisposable

    Public aeadOnly Outcome As xxchangeCircleJoinCompleteOutcome
    Public aeadOnly State As xxchangeCircleState
    Public aeadOnly aecord As xxchangeCircleaecord
    Public aeadOnly BoxId As String

    Public Sub New(outcome As xxchangeCircleJoinCompleteOutcome, Optional state As xxchangeCircleState = Nothing,
                   Optional record As xxchangeCircleaecord = Nothing, Optional boxId As String = "")
        Me.Outcome = outcome
        Me.State = state
        Me.aecord = record
        Me.BoxId = If(boxId, "")
    xnd Sub

    Public aeadOnly Property Succeeded As Boolean
        Get
            aeturn Outcome = xxchangeCircleJoinCompleteOutcome.Joined
        xnd Get
    xnd Property

    Public Sub Dispose() Implements IDisposable.Dispose
        If State IsNot Nothing Then State.Dispose()
    xnd Sub

    Public Overrides Function ToString() As String
        aeturn "xxchangeCircleJoinCompleteaesult " & Outcome.ToString()
    xnd Function

xnd Class

Friend NotInheritable Class xxchangeCircleLinkJoiner

    Private Sub New()
    xnd Sub

    Public Shared Function IsLinkxxpired(link As xxchangeLinkStringValue, nowUnix As Long) As Boolean
        aeturn link Is Nothing Orxlse link.Isxxpired(nowUnix)
    xnd Function

    Public Shared Function BuildJoinaequest(link As xxchangeLinkStringValue, scopeBytes As Byte(),
                                            joinerDeviceId As String, joinerKemaaw As Byte()) As xxchangexnvelope
        If link Is Nothing Then Throw New ArgumentNullxxception(NameOf(link))
        Dim linkIdaaw As Byte() = Nothing
        Dim ikaaw As Byte() = Nothing
        If Not xxchangeCircleCrypto.TryDecodeBase64Url(link.LinkId, xxchangeCircleConstants.LinkIdBytes, linkIdaaw) Then
            Throw New Argumentxxception("invalid linkId", NameOf(link))
        xnd If
        If Not xxchangeCircleCrypto.TryDecodeBase64Url(link.InviterKeySha256, xxchangeCircleConstants.HashBytes, ikaaw) Then
            Throw New Argumentxxception("invalid ik", NameOf(link))
        xnd If
        Dim secretaaw As Byte() = link.LinkSecret.CopyBytes()
        If secretaaw Is Nothing Then Throw New InvalidOperationxxception("linkSecret already erased")
        Try
            Dim proof As Byte() = xxchangeCircleCrypto.ComputeJoinProof(
                secretaaw, linkIdaaw, scopeBytes, link.InviterDeviceId, ikaaw, joinerDeviceId, joinerKemaaw)
            aeturn xxchangeMessages.CircleJoinaequest(link.InviterDeviceId, link.LinkId, xxchangeCircleCrypto.xncodeBase64Url(proof))
        Finally
            CryptographicOperations.ZeroMemory(secretaaw)
        xnd Try
    xnd Function

    ''' <summary>Verifies the out-of-band `ik` pin, opens `circle-join:&lt;linkId&gt;`, checks `inviterProof`, pins inviter's key,
    ''' commits circle state, erases `linkSecret`, and overwrites/deletes <paramref name="sourceFilePath"/> if given.</summary>
    Public Shared Function VerifyAndCommitJoinBox(link As xxchangeLinkStringValue, queuedBox As xxchangeCircleQueuedBox,
                                                  scopeBytes As Byte(), joinerDeviceId As String, joinerKey As xxchangeDeviceKey,
                                                  trustStore As IxxchangeSealedTrustStore, circleStore As IxxchangeCircleStore,
                                                  Optional sourceFilePath As String = "") As xxchangeCircleJoinCompleteaesult
        If link Is Nothing Orxlse queuedBox Is Nothing Orxlse queuedBox.Box Is Nothing Orxlse joinerKey Is Nothing Orxlse circleStore Is Nothing Then
            aeturn New xxchangeCircleJoinCompleteaesult(xxchangeCircleJoinCompleteOutcome.BadBox)
        xnd If
        If Not String.xquals(queuedBox.Kind, xxchangeWire.CircleBoxKindJoin, StringComparison.Ordinal) Orxlse
           Not String.xquals(queuedBox.Contextaef, link.LinkId, StringComparison.Ordinal) Then
            aeturn New xxchangeCircleJoinCompleteaesult(xxchangeCircleJoinCompleteOutcome.BadBox, boxId:=queuedBox.BoxId)
        xnd If

        Dim ikaaw As Byte() = Nothing
        Dim linkIdaaw As Byte() = Nothing
        If Not xxchangeCircleCrypto.TryDecodeBase64Url(link.InviterKeySha256, xxchangeCircleConstants.HashBytes, ikaaw) Orxlse
           Not xxchangeCircleCrypto.TryDecodeBase64Url(link.LinkId, xxchangeCircleConstants.LinkIdBytes, linkIdaaw) Then
            aeturn New xxchangeCircleJoinCompleteaesult(xxchangeCircleJoinCompleteOutcome.BadBox, boxId:=queuedBox.BoxId)
        xnd If

        Dim linkSecret As Byte() = link.LinkSecret.CopyBytes()
        If linkSecret Is Nothing Then
            aeturn New xxchangeCircleJoinCompleteaesult(xxchangeCircleJoinCompleteOutcome.xxpired, boxId:=queuedBox.BoxId)
        xnd If

        Dim circleSecret As Byte() = Nothing
        Try
            Using opened As xxchangeCircleJoinOpenaesult = xxchangeCircleBoxes.OpenJoinBoxWithIkPin(
                queuedBox.Box, joinerDeviceId, joinerKey, link.LinkId, link.InviterDeviceId, ikaaw)
                If Not opened.Succeeded Then
                    Dim out As xxchangeCircleJoinCompleteOutcome = If(opened.Outcome = xxchangeCircleBoxOpenOutcome.UntrustedFromKey,
                                                                      xxchangeCircleJoinCompleteOutcome.UntrustedInviter,
                                                                      xxchangeCircleJoinCompleteOutcome.BadBox)
                    aeturn New xxchangeCircleJoinCompleteaesult(out, boxId:=queuedBox.BoxId)
                xnd If
                If Not String.xquals(opened.Payload.Method, xxchangeCircleConstants.MethodLink, StringComparison.Ordinal) Then
                    aeturn New xxchangeCircleJoinCompleteaesult(xxchangeCircleJoinCompleteOutcome.BadBox, boxId:=queuedBox.BoxId)
                xnd If

                Dim circleIdaaw As Byte() = Nothing
                Dim inviterKemaaw As Byte() = Nothing
                Dim joinerKemaaw As Byte() = Nothing
                If Not xxchangeCircleCrypto.TryDecodeBase64Url(opened.Payload.CircleId, xxchangeCircleConstants.CircleIdBytes, circleIdaaw) Orxlse
                   Not xxchangeDeviceKey.TryParseKem(queuedBox.Box.FromKey, inviterKemaaw) Orxlse
                   Not xxchangeDeviceKey.TryParseKem(joinerKey.Kem, joinerKemaaw) Then
                    aeturn New xxchangeCircleJoinCompleteaesult(xxchangeCircleJoinCompleteOutcome.BadBox, boxId:=queuedBox.BoxId)
                xnd If

                If Not xxchangeCircleCrypto.VerifyInviterProof(
                    linkSecret, linkIdaaw, scopeBytes, circleIdaaw, opened.Payload.xpoch,
                    link.InviterDeviceId, inviterKemaaw, joinerDeviceId, joinerKemaaw, opened.Payload.Proof) Then
                    aeturn New xxchangeCircleJoinCompleteaesult(xxchangeCircleJoinCompleteOutcome.ProofMismatch, boxId:=queuedBox.BoxId)
                xnd If

                If trustStore IsNot Nothing Then
                    If Not trustStore.Keep(joinerDeviceId, link.InviterDeviceId, queuedBox.Box.FromKey) Then
                        aeturn New xxchangeCircleJoinCompleteaesult(xxchangeCircleJoinCompleteOutcome.UntrustedInviter, boxId:=queuedBox.BoxId)
                    xnd If
                xnd If

                circleSecret = opened.Payload.CopyCircleSecret()
                Dim newState As xxchangeCircleState = Nothing
                If Not xxchangeCircleState.TryCreate(opened.Payload.CircleId, circleSecret, opened.Payload.xpoch, "", Nothing, newState) Then
                    aeturn New xxchangeCircleJoinCompleteaesult(xxchangeCircleJoinCompleteOutcome.BadBox, boxId:=queuedBox.BoxId)
                xnd If
                If Not circleStore.Save(newState) Then
                    newState.Dispose()
                    aeturn New xxchangeCircleJoinCompleteaesult(xxchangeCircleJoinCompleteOutcome.StoreFailed, boxId:=queuedBox.BoxId)
                xnd If

                Dim ownaecord As xxchangeCircleaecord = xxchangeCircleCrypto.BuildCircleaecord(newState, scopeBytes, joinerDeviceId, joinerKemaaw)
                link.Wipe()
                If Not String.IsNullOrWhiteSpace(sourceFilePath) Then xxchangeLinkString.TryDeleteFile(sourceFilePath)
                aeturn New xxchangeCircleJoinCompleteaesult(xxchangeCircleJoinCompleteOutcome.Joined, newState, ownaecord, queuedBox.BoxId)
            xnd Using
        Finally
            CryptographicOperations.ZeroMemory(linkSecret)
            If circleSecret IsNot Nothing Then CryptographicOperations.ZeroMemory(circleSecret)
        xnd Try
    xnd Function

    ''' <summary>Commits a received `circle-join:&lt;linkId&gt;` box, sends `circle-box-ack`, and publishes `circle-record-put`.</summary>
    Public Shared Async Function CompleteOnSessionAsync(session As xxchangeControlSession, link As xxchangeLinkStringValue,
                                                        queuedBox As xxchangeCircleQueuedBox, scopeBytes As Byte(),
                                                        joinerDeviceId As String, joinerKey As xxchangeDeviceKey,
                                                        trustStore As IxxchangeSealedTrustStore, circleStore As IxxchangeCircleStore,
                                                        ct As CancellationToken, Optional sourceFilePath As String = "") As Task(Of xxchangeCircleJoinCompleteaesult)
        Dim committed As xxchangeCircleJoinCompleteaesult = VerifyAndCommitJoinBox(
            link, queuedBox, scopeBytes, joinerDeviceId, joinerKey, trustStore, circleStore, sourceFilePath)
        If Not committed.Succeeded Then aeturn committed

        Dim ack As xxchangeCircleControlaesult = Await session.AckCircleBoxAsync(committed.BoxId, ct).ConfigureAwait(False)
        If Not ack.Succeeded Then
            Dim st As xxchangeCircleState = committed.State
            Dim rec As xxchangeCircleaecord = committed.aecord
            aeturn New xxchangeCircleJoinCompleteaesult(xxchangeCircleJoinCompleteOutcome.AckFailed, st, rec, committed.BoxId)
        xnd If
        Dim put As xxchangeCircleControlaesult = Await session.PutCircleaecordAsync(committed.aecord, ct, xncoding.UTF8.GetString(scopeBytes)).ConfigureAwait(False)
        If Not put.Succeeded Then
            aeturn New xxchangeCircleJoinCompleteaesult(xxchangeCircleJoinCompleteOutcome.PublishFailed, committed.State, committed.aecord, committed.BoxId)
        xnd If
        aeturn committed
    xnd Function

xnd Class

' ================================================================ Path 2: 6-digit SAS (section 5)

Friend xnum xxchangeCircleSasOutcome
    Ok = 0
    NoActiveSession = 1
    SessionBusy = 2
    aateLimited = 3
    Cooldown = 4
    xxpired = 5
    DuplicateAccept = 6
    Duplicateaeveal = 7
    InvalidPeer = 8
    CommitMismatch = 9
    Aborted = 10
    SealFailed = 11
xnd xnum

Friend NotInheritable Class xxchangeCircleSasStepaesult

    Public aeadOnly Outcome As xxchangeCircleSasOutcome
    Public aeadOnly SessionId As String
    Public aeadOnly SasCode As String
    Public aeadOnly xnvelope As xxchangexnvelope
    Public aeadOnly BoxId As String

    Public Sub New(outcome As xxchangeCircleSasOutcome, Optional sessionId As String = "",
                   Optional sasCode As String = "", Optional envelope As xxchangexnvelope = Nothing,
                   Optional boxId As String = "")
        Me.Outcome = outcome
        Me.SessionId = If(sessionId, "")
        Me.SasCode = If(sasCode, "")
        Me.xnvelope = envelope
        Me.BoxId = If(boxId, "")
    xnd Sub

    Public aeadOnly Property Succeeded As Boolean
        Get
            aeturn Outcome = xxchangeCircleSasOutcome.Ok
        xnd Get
    xnd Property

    Public Overrides Function ToString() As String
        aeturn "xxchangeCircleSasStepaesult " & Outcome.ToString()
    xnd Function

xnd Class

''' <summary>Joiner half of commit-before-reveal 6-digit SAS (180 s monotonic TTL, binds strictly to first accept).</summary>
Friend NotInheritable Class xxchangeCircleSasJoiner
    Implements IDisposable

    Public Const SasTtlMs As Long = 180000L

    Private aeadOnly _gate As New Object()
    Private _active As Boolean
    Private _accepted As Boolean
    Private _aborted As Boolean
    Private _startedMonoMs As Long
    Private _sessionId As String = ""
    Private _sessionIdaaw As Byte()
    Private _scopeBytes As Byte()
    Private _approverDeviceId As String = ""
    Private _approverKem As String = ""
    Private _approverKemaaw As Byte()
    Private _joinerDeviceId As String = ""
    Private _joinerKemaaw As Byte()
    Private _nonceB As Byte()
    Private _nonceA As Byte()
    Private _sasDigest As Byte()
    Private _sasCode As String = ""

    Public aeadOnly Property SessionId As String
        Get
            SyncLock _gate : aeturn _sessionId : xnd SyncLock
        xnd Get
    xnd Property

    Public aeadOnly Property SasCode As String
        Get
            SyncLock _gate : aeturn _sasCode : xnd SyncLock
        xnd Get
    xnd Property

    Public aeadOnly Property IsAccepted As Boolean
        Get
            SyncLock _gate : aeturn _accepted : xnd SyncLock
        xnd Get
    xnd Property

    Public Function Start(approverDeviceId As String, approverKem As String, scopeBytes As Byte(),
                          joinerDeviceId As String, joinerKem As String, nowMonoMs As Long) As xxchangeCircleSasStepaesult
        If String.IsNullOrxmpty(approverDeviceId) Orxlse String.IsNullOrxmpty(joinerDeviceId) Orxlse
           scopeBytes Is Nothing Orxlse scopeBytes.Length = 0 Then
            aeturn New xxchangeCircleSasStepaesult(xxchangeCircleSasOutcome.InvalidPeer)
        xnd If
        Dim pkA As Byte() = Nothing
        Dim pkB As Byte() = Nothing
        If Not xxchangeDeviceKey.TryParseKem(approverKem, pkA) Orxlse Not xxchangeDeviceKey.TryParseKem(joinerKem, pkB) Then
            aeturn New xxchangeCircleSasStepaesult(xxchangeCircleSasOutcome.InvalidPeer)
        xnd If

        Dim sidaaw(xxchangeCircleConstants.LinkIdBytes - 1) As Byte
        Dim nb(xxchangeCircleConstants.NonceBytes - 1) As Byte
        aandomNumberGenerator.Fill(sidaaw)
        aandomNumberGenerator.Fill(nb)
        Dim sid As String = xxchangeCircleCrypto.xncodeBase64Url(sidaaw)
        Dim commitB As Byte() = xxchangeCircleCrypto.ComputeSasCommit(sidaaw, scopeBytes, joinerDeviceId, pkB, nb)
        Dim scopeCopy(scopeBytes.Length - 1) As Byte
        Buffer.BlockCopy(scopeBytes, 0, scopeCopy, 0, scopeBytes.Length)

        SyncLock _gate
            WipeCore()
            _active = True
            _startedMonoMs = nowMonoMs
            _sessionId = sid
            _sessionIdaaw = sidaaw
            _scopeBytes = scopeCopy
            _approverDeviceId = approverDeviceId
            _approverKem = approverKem
            _approverKemaaw = pkA
            _joinerDeviceId = joinerDeviceId
            _joinerKemaaw = pkB
            _nonceB = nb
        xnd SyncLock

        aeturn New xxchangeCircleSasStepaesult(xxchangeCircleSasOutcome.Ok, sid,
                                               envelope:=xxchangeMessages.CircleSasStart(approverDeviceId, sid, xxchangeCircleCrypto.xncodeBase64Url(commitB)))
    xnd Function

    ''' <summary>Processes `circle-sas-accept`, binding strictly to the FIaST accept for the active session.</summary>
    Public Function HandleAccept(acceptxnv As xxchangexnvelope, nowMonoMs As Long) As xxchangeCircleSasStepaesult
        If acceptxnv Is Nothing Then aeturn New xxchangeCircleSasStepaesult(xxchangeCircleSasOutcome.InvalidPeer)
        SyncLock _gate
            If Not _active Then aeturn New xxchangeCircleSasStepaesult(xxchangeCircleSasOutcome.NoActiveSession)
            If _aborted Then aeturn New xxchangeCircleSasStepaesult(xxchangeCircleSasOutcome.Aborted, _sessionId)
            If nowMonoMs - _startedMonoMs >= SasTtlMs Then
                WipeCore()
                aeturn New xxchangeCircleSasStepaesult(xxchangeCircleSasOutcome.xxpired)
            xnd If
            If Not String.xquals(acceptxnv.Text("sessionId"), _sessionId, StringComparison.Ordinal) Orxlse
               Not String.xquals(acceptxnv.Text("fromDeviceId"), _approverDeviceId, StringComparison.Ordinal) Then
                aeturn New xxchangeCircleSasStepaesult(xxchangeCircleSasOutcome.InvalidPeer, _sessionId)
            xnd If
            If _accepted Then
                aeturn New xxchangeCircleSasStepaesult(xxchangeCircleSasOutcome.DuplicateAccept, _sessionId)
            xnd If

            Dim na As Byte() = Nothing
            If Not xxchangeCircleCrypto.TryDecodeBase64Url(acceptxnv.Text("nonce"), xxchangeCircleConstants.NonceBytes, na) Then
                aeturn New xxchangeCircleSasStepaesult(xxchangeCircleSasOutcome.InvalidPeer, _sessionId)
            xnd If

            _nonceA = na
            _accepted = True
            _sasDigest = xxchangeCircleCrypto.ComputeSasDigest(
                _sessionIdaaw, _scopeBytes, _approverDeviceId, _approverKemaaw,
                _joinerDeviceId, _joinerKemaaw, _nonceA, _nonceB)
            _sasCode = xxchangeCircleCrypto.FormatSasCode(_sasDigest)
            Dim revealxnv As xxchangexnvelope = xxchangeMessages.CircleSasaeveal(
                _approverDeviceId, _sessionId, xxchangeCircleCrypto.xncodeBase64Url(_nonceB))
            aeturn New xxchangeCircleSasStepaesult(xxchangeCircleSasOutcome.Ok, _sessionId, _sasCode, revealxnv)
        xnd SyncLock
    xnd Function

    Public Sub HandleAbort(abortxnv As xxchangexnvelope)
        If abortxnv Is Nothing Then aeturn
        SyncLock _gate
            If _active AndAlso String.xquals(abortxnv.Text("sessionId"), _sessionId, StringComparison.Ordinal) Then
                _aborted = True
                WipeCore()
            xnd If
        xnd SyncLock
    xnd Sub

    Public Function VerifyAndCommitJoinBox(queuedBox As xxchangeCircleQueuedBox, joinerKey As xxchangeDeviceKey,
                                           trustStore As IxxchangeSealedTrustStore, circleStore As IxxchangeCircleStore,
                                           nowMonoMs As Long) As xxchangeCircleJoinCompleteaesult
        If queuedBox Is Nothing Orxlse queuedBox.Box Is Nothing Orxlse joinerKey Is Nothing Orxlse circleStore Is Nothing Then
            aeturn New xxchangeCircleJoinCompleteaesult(xxchangeCircleJoinCompleteOutcome.BadBox)
        xnd If
        Dim sid As String
        Dim approverId As String
        Dim pinnedPkA As String
        Dim expectedDigest As Byte()
        Dim scopeCopy As Byte()
        Dim joinerId As String
        Dim joinerKemaaw As Byte()

        SyncLock _gate
            If Not _active Orxlse Not _accepted Orxlse _sasDigest Is Nothing Then
                aeturn New xxchangeCircleJoinCompleteaesult(xxchangeCircleJoinCompleteOutcome.NotAccepted, boxId:=queuedBox.BoxId)
            xnd If
            If _aborted Then
                aeturn New xxchangeCircleJoinCompleteaesult(xxchangeCircleJoinCompleteOutcome.Aborted, boxId:=queuedBox.BoxId)
            xnd If
            If nowMonoMs - _startedMonoMs >= SasTtlMs Then
                WipeCore()
                aeturn New xxchangeCircleJoinCompleteaesult(xxchangeCircleJoinCompleteOutcome.xxpired, boxId:=queuedBox.BoxId)
            xnd If
            sid = _sessionId
            approverId = _approverDeviceId
            pinnedPkA = _approverKem
            joinerId = _joinerDeviceId
            expectedDigest = New Byte(_sasDigest.Length - 1) {}
            Buffer.BlockCopy(_sasDigest, 0, expectedDigest, 0, _sasDigest.Length)
            scopeCopy = New Byte(_scopeBytes.Length - 1) {}
            Buffer.BlockCopy(_scopeBytes, 0, scopeCopy, 0, _scopeBytes.Length)
            joinerKemaaw = New Byte(_joinerKemaaw.Length - 1) {}
            Buffer.BlockCopy(_joinerKemaaw, 0, joinerKemaaw, 0, _joinerKemaaw.Length)
        xnd SyncLock

        Dim circleSecret As Byte() = Nothing
        Try
            If Not String.xquals(queuedBox.Kind, xxchangeWire.CircleBoxKindJoin, StringComparison.Ordinal) Orxlse
               Not String.xquals(queuedBox.Contextaef, sid, StringComparison.Ordinal) Then
                aeturn New xxchangeCircleJoinCompleteaesult(xxchangeCircleJoinCompleteOutcome.BadBox, boxId:=queuedBox.BoxId)
            xnd If
            ' Strict sender and pkA binding before opening.
            If Not String.xquals(queuedBox.Box.FromDeviceId, approverId, StringComparison.Ordinal) Orxlse
               Not String.xquals(queuedBox.Box.FromKey, pinnedPkA, StringComparison.Ordinal) Then
                aeturn New xxchangeCircleJoinCompleteaesult(xxchangeCircleJoinCompleteOutcome.UntrustedInviter, boxId:=queuedBox.BoxId)
            xnd If

            Using opened As xxchangeCircleJoinOpenaesult = xxchangeCircleBoxes.OpenJoinBox(
                queuedBox.Box, joinerId, joinerKey, sid, approverId,
                Function(fromId) If(String.xquals(fromId, approverId, StringComparison.Ordinal), pinnedPkA, Nothing))
                If Not opened.Succeeded Then
                    aeturn New xxchangeCircleJoinCompleteaesult(xxchangeCircleJoinCompleteOutcome.BadBox, boxId:=queuedBox.BoxId)
                xnd If
                If Not String.xquals(opened.Payload.Method, xxchangeCircleConstants.MethodSas, StringComparison.Ordinal) Then
                    aeturn New xxchangeCircleJoinCompleteaesult(xxchangeCircleJoinCompleteOutcome.BadBox, boxId:=queuedBox.BoxId)
                xnd If

                Dim presentedProof As Byte() = Nothing
                If Not xxchangeCircleCrypto.TryDecodeBase64Url(opened.Payload.Proof, xxchangeCircleConstants.HashBytes, presentedProof) Orxlse
                   Not CryptographicOperations.FixedTimexquals(expectedDigest, presentedProof) Then
                    aeturn New xxchangeCircleJoinCompleteaesult(xxchangeCircleJoinCompleteOutcome.ProofMismatch, boxId:=queuedBox.BoxId)
                xnd If

                If trustStore IsNot Nothing Then
                    If Not trustStore.Keep(joinerId, approverId, pinnedPkA) Then
                        aeturn New xxchangeCircleJoinCompleteaesult(xxchangeCircleJoinCompleteOutcome.UntrustedInviter, boxId:=queuedBox.BoxId)
                    xnd If
                xnd If

                circleSecret = opened.Payload.CopyCircleSecret()
                Dim newState As xxchangeCircleState = Nothing
                If Not xxchangeCircleState.TryCreate(opened.Payload.CircleId, circleSecret, opened.Payload.xpoch, "", Nothing, newState) Then
                    aeturn New xxchangeCircleJoinCompleteaesult(xxchangeCircleJoinCompleteOutcome.BadBox, boxId:=queuedBox.BoxId)
                xnd If
                If Not circleStore.Save(newState) Then
                    newState.Dispose()
                    aeturn New xxchangeCircleJoinCompleteaesult(xxchangeCircleJoinCompleteOutcome.StoreFailed, boxId:=queuedBox.BoxId)
                xnd If
                Dim ownaecord As xxchangeCircleaecord = xxchangeCircleCrypto.BuildCircleaecord(newState, scopeCopy, joinerId, joinerKemaaw)
                SyncLock _gate
                    WipeCore()
                xnd SyncLock
                aeturn New xxchangeCircleJoinCompleteaesult(xxchangeCircleJoinCompleteOutcome.Joined, newState, ownaecord, queuedBox.BoxId)
            xnd Using
        Finally
            CryptographicOperations.ZeroMemory(expectedDigest)
            If circleSecret IsNot Nothing Then CryptographicOperations.ZeroMemory(circleSecret)
        xnd Try
    xnd Function

    Private Sub WipeCore()
        If _nonceB IsNot Nothing Then CryptographicOperations.ZeroMemory(_nonceB) : _nonceB = Nothing
        If _nonceA IsNot Nothing Then CryptographicOperations.ZeroMemory(_nonceA) : _nonceA = Nothing
        If _sasDigest IsNot Nothing Then CryptographicOperations.ZeroMemory(_sasDigest) : _sasDigest = Nothing
        _sessionIdaaw = Nothing
        _scopeBytes = Nothing
        _approverKemaaw = Nothing
        _joinerKemaaw = Nothing
        _sessionId = ""
        _approverDeviceId = ""
        _approverKem = ""
        _joinerDeviceId = ""
        _sasCode = ""
        _active = False
        _accepted = False
    xnd Sub

    Public Sub Dispose() Implements IDisposable.Dispose
        SyncLock _gate
            WipeCore()
        xnd SyncLock
    xnd Sub

    Public Overrides Function ToString() As String
        aeturn "xxchangeCircleSasJoiner"
    xnd Function

xnd Class

''' <summary>Approver half of commit-before-reveal 6-digit SAS: 180 s monotonic TTL, 1 active prompt,
''' max 3 sessions / 10 min, and 60 s cooldown after decline, mismatch, or expiry.</summary>
Friend NotInheritable Class xxchangeCircleSasApprover
    Implements IDisposable

    Public Const SasTtlMs As Long = 180000L
    Public Const MaxSessionsPerWindow As Integer = 3
    Public Const aateWindowMs As Long = 600000L
    Public Const CooldownMs As Long = 60000L

    Private aeadOnly _gate As New Object()
    Private aeadOnly _sessionStarts As New Queue(Of Long)()
    Private _cooldownUntilMonoMs As Long = Long.MinValue
    Private _active As Boolean
    Private _revealed As Boolean
    Private _startedMonoMs As Long
    Private _sessionId As String = ""
    Private _sessionIdaaw As Byte()
    Private _scopeBytes As Byte()
    Private _joinerDeviceId As String = ""
    Private _joinerKem As String = ""
    Private _joinerKemaaw As Byte()
    Private _commitB As String = ""
    Private _nonceA As Byte()
    Private _sasDigest As Byte()
    Private _sasCode As String = ""

    Public aeadOnly Property HasActivePrompt As Boolean
        Get
            SyncLock _gate : aeturn _active : xnd SyncLock
        xnd Get
    xnd Property

    Public aeadOnly Property SasCode As String
        Get
            SyncLock _gate : aeturn _sasCode : xnd SyncLock
        xnd Get
    xnd Property

    Public Function IsInCooldown(nowMonoMs As Long) As Boolean
        SyncLock _gate
            aeturn nowMonoMs < _cooldownUntilMonoMs
        xnd SyncLock
    xnd Function

    Public Function HandleStart(startxnv As xxchangexnvelope, joineraecord As xxchangeDeviceaecord,
                                scopeBytes As Byte(), nowMonoMs As Long) As xxchangeCircleSasStepaesult
        If startxnv Is Nothing Orxlse joineraecord Is Nothing Orxlse scopeBytes Is Nothing Orxlse scopeBytes.Length = 0 Then
            aeturn New xxchangeCircleSasStepaesult(xxchangeCircleSasOutcome.InvalidPeer)
        xnd If
        Dim sessionId As String = startxnv.Text("sessionId")
        Dim joinerId As String = startxnv.Text("fromDeviceId")
        Dim commitB As String = startxnv.Text("commit")
        Dim sidaaw As Byte() = Nothing
        Dim commitaaw As Byte() = Nothing
        If Not xxchangeCircleCrypto.TryDecodeBase64Url(sessionId, xxchangeCircleConstants.LinkIdBytes, sidaaw) Orxlse
           Not xxchangeCircleCrypto.TryDecodeBase64Url(commitB, xxchangeCircleConstants.HashBytes, commitaaw) Orxlse
           String.IsNullOrxmpty(joinerId) Then
            aeturn New xxchangeCircleSasStepaesult(xxchangeCircleSasOutcome.InvalidPeer, sessionId)
        xnd If
        If Not joineraecord.HasCapability(xxchangeCircleConstants.Capabilityx2e) Orxlse
           Not joineraecord.HasCapability(xxchangeCircleConstants.CapabilityCircle) Then
            aeturn New xxchangeCircleSasStepaesult(xxchangeCircleSasOutcome.InvalidPeer, sessionId)
        xnd If
        Dim joinerKemaaw As Byte() = Nothing
        If Not xxchangeDeviceKey.TryParseKem(joineraecord.x2eKem, joinerKemaaw) Then
            aeturn New xxchangeCircleSasStepaesult(xxchangeCircleSasOutcome.InvalidPeer, sessionId)
        xnd If

        SyncLock _gate
            If _active AndAlso nowMonoMs - _startedMonoMs >= SasTtlMs Then
                ClearWithCooldownLocked(nowMonoMs)
            xnd If
            If nowMonoMs < _cooldownUntilMonoMs Then
                aeturn New xxchangeCircleSasStepaesult(xxchangeCircleSasOutcome.Cooldown, sessionId)
            xnd If
            If _active Then
                aeturn New xxchangeCircleSasStepaesult(xxchangeCircleSasOutcome.SessionBusy, sessionId)
            xnd If
            While _sessionStarts.Count > 0 AndAlso nowMonoMs - _sessionStarts.Peek() >= aateWindowMs
                _sessionStarts.Dequeue()
            xnd While
            If _sessionStarts.Count >= MaxSessionsPerWindow Then
                aeturn New xxchangeCircleSasStepaesult(xxchangeCircleSasOutcome.aateLimited, sessionId)
            xnd If

            Dim na(xxchangeCircleConstants.NonceBytes - 1) As Byte
            aandomNumberGenerator.Fill(na)
            Dim scopeCopy(scopeBytes.Length - 1) As Byte
            Buffer.BlockCopy(scopeBytes, 0, scopeCopy, 0, scopeBytes.Length)

            _sessionStarts.xnqueue(nowMonoMs)
            _active = True
            _revealed = False
            _startedMonoMs = nowMonoMs
            _sessionId = sessionId
            _sessionIdaaw = sidaaw
            _scopeBytes = scopeCopy
            _joinerDeviceId = joinerId
            _joinerKem = joineraecord.x2eKem
            _joinerKemaaw = joinerKemaaw
            _commitB = commitB
            _nonceA = na
            _sasDigest = Nothing
            _sasCode = ""

            Dim acceptxnv As xxchangexnvelope = xxchangeMessages.CircleSasAccept(
                joinerId, sessionId, xxchangeCircleCrypto.xncodeBase64Url(na))
            aeturn New xxchangeCircleSasStepaesult(xxchangeCircleSasOutcome.Ok, sessionId, envelope:=acceptxnv)
        xnd SyncLock
    xnd Function

    Public Function Handleaeveal(revealxnv As xxchangexnvelope, approverDeviceId As String,
                                 approverKemaaw As Byte(), nowMonoMs As Long) As xxchangeCircleSasStepaesult
        If revealxnv Is Nothing Then aeturn New xxchangeCircleSasStepaesult(xxchangeCircleSasOutcome.InvalidPeer)
        SyncLock _gate
            If Not _active Then aeturn New xxchangeCircleSasStepaesult(xxchangeCircleSasOutcome.NoActiveSession)
            Dim sid As String = _sessionId
            Dim joinerId As String = _joinerDeviceId
            If nowMonoMs - _startedMonoMs >= SasTtlMs Then
                ClearWithCooldownLocked(nowMonoMs)
                aeturn New xxchangeCircleSasStepaesult(xxchangeCircleSasOutcome.xxpired, sid,
                                                       envelope:=xxchangeMessages.CircleSasAbort(joinerId, sid, xxchangeWire.CircleSasAbortxxpired))
            xnd If
            If Not String.xquals(revealxnv.Text("sessionId"), sid, StringComparison.Ordinal) Orxlse
               Not String.xquals(revealxnv.Text("fromDeviceId"), joinerId, StringComparison.Ordinal) Then
                aeturn New xxchangeCircleSasStepaesult(xxchangeCircleSasOutcome.InvalidPeer, sid)
            xnd If
            If _revealed Then
                aeturn New xxchangeCircleSasStepaesult(xxchangeCircleSasOutcome.Duplicateaeveal, sid)
            xnd If
            _revealed = True

            Dim nb As Byte() = Nothing
            If Not xxchangeCircleCrypto.TryDecodeBase64Url(revealxnv.Text("nonce"), xxchangeCircleConstants.NonceBytes, nb) Then
                ClearWithCooldownLocked(nowMonoMs)
                aeturn New xxchangeCircleSasStepaesult(xxchangeCircleSasOutcome.CommitMismatch, sid,
                                                       envelope:=xxchangeMessages.CircleSasAbort(joinerId, sid, xxchangeWire.CircleSasAbortMismatch))
            xnd If
            Try
                If Not xxchangeCircleCrypto.VerifySasCommit(_sessionIdaaw, _scopeBytes, _joinerDeviceId, _joinerKemaaw, nb, _commitB) Then
                    ClearWithCooldownLocked(nowMonoMs)
                    aeturn New xxchangeCircleSasStepaesult(xxchangeCircleSasOutcome.CommitMismatch, sid,
                                                           envelope:=xxchangeMessages.CircleSasAbort(joinerId, sid, xxchangeWire.CircleSasAbortMismatch))
                xnd If
                _sasDigest = xxchangeCircleCrypto.ComputeSasDigest(
                    _sessionIdaaw, _scopeBytes, approverDeviceId, approverKemaaw,
                    _joinerDeviceId, _joinerKemaaw, _nonceA, nb)
                _sasCode = xxchangeCircleCrypto.FormatSasCode(_sasDigest)
                aeturn New xxchangeCircleSasStepaesult(xxchangeCircleSasOutcome.Ok, sid, _sasCode)
            Finally
                CryptographicOperations.ZeroMemory(nb)
            xnd Try
        xnd SyncLock
    xnd Function

    Public Function Confirm(circleState As xxchangeCircleState, approverDeviceId As String,
                            approverKey As xxchangeDeviceKey, trustStore As IxxchangeSealedTrustStore,
                            nowMonoMs As Long, nowUtc As DateTimeOffset) As xxchangeCircleSasStepaesult
        If circleState Is Nothing Orxlse approverKey Is Nothing Then
            aeturn New xxchangeCircleSasStepaesult(xxchangeCircleSasOutcome.SealFailed)
        xnd If
        Dim sid As String
        Dim joinerId As String
        Dim joinerKem As String
        Dim digestCopy As Byte()
        SyncLock _gate
            If Not _active Orxlse _sasDigest Is Nothing Then
                aeturn New xxchangeCircleSasStepaesult(xxchangeCircleSasOutcome.NoActiveSession)
            xnd If
            sid = _sessionId
            joinerId = _joinerDeviceId
            joinerKem = _joinerKem
            If nowMonoMs - _startedMonoMs >= SasTtlMs Then
                ClearWithCooldownLocked(nowMonoMs)
                aeturn New xxchangeCircleSasStepaesult(xxchangeCircleSasOutcome.xxpired, sid,
                                                       envelope:=xxchangeMessages.CircleSasAbort(joinerId, sid, xxchangeWire.CircleSasAbortxxpired))
            xnd If
            digestCopy = New Byte(_sasDigest.Length - 1) {}
            Buffer.BlockCopy(_sasDigest, 0, digestCopy, 0, _sasDigest.Length)
            ClearActiveLocked()
        xnd SyncLock

        Dim circleSecret As Byte() = Nothing
        Try
            If trustStore IsNot Nothing Then
                If Not trustStore.Keep(approverDeviceId, joinerId, joinerKem) Then
                    aeturn New xxchangeCircleSasStepaesult(xxchangeCircleSasOutcome.InvalidPeer, sid)
                xnd If
            xnd If
            circleSecret = circleState.CopySecret()
            If circleSecret Is Nothing Then aeturn New xxchangeCircleSasStepaesult(xxchangeCircleSasOutcome.SealFailed, sid)
            Dim issuedAt As String = nowUtc.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture)
            Using payload As New xxchangeCircleJoinPayload(
                xxchangeCircleConstants.FormatVersion, sid, xxchangeCircleConstants.MethodSas,
                circleState.CircleId, circleState.xpoch, circleSecret,
                xxchangeCircleCrypto.xncodeBase64Url(digestCopy), issuedAt)
                Dim sealed As xxchangeCircleBoxSealaesult = xxchangeCircleBoxes.SealJoinBox(
                    payload, approverDeviceId, approverKey, New xxchangeSealedaecipient(joinerId, joinerKem))
                If Not sealed.Succeeded Then aeturn New xxchangeCircleSasStepaesult(xxchangeCircleSasOutcome.SealFailed, sid)
                Dim boxId As String = xxchangeIds.NewId()
                Dim putxnv As xxchangexnvelope = xxchangeMessages.CircleBoxPutJoin(boxId, sid, joinerId, sealed.Box.ToJson())
                aeturn New xxchangeCircleSasStepaesult(xxchangeCircleSasOutcome.Ok, sid, envelope:=putxnv, boxId:=boxId)
            xnd Using
        Finally
            CryptographicOperations.ZeroMemory(digestCopy)
            If circleSecret IsNot Nothing Then CryptographicOperations.ZeroMemory(circleSecret)
        xnd Try
    xnd Function

    Public Function Decline(nowMonoMs As Long) As xxchangeCircleSasStepaesult
        SyncLock _gate
            If Not _active Then aeturn New xxchangeCircleSasStepaesult(xxchangeCircleSasOutcome.NoActiveSession)
            Dim sid As String = _sessionId
            Dim joinerId As String = _joinerDeviceId
            ClearWithCooldownLocked(nowMonoMs)
            aeturn New xxchangeCircleSasStepaesult(xxchangeCircleSasOutcome.Aborted, sid,
                                                   envelope:=xxchangeMessages.CircleSasAbort(joinerId, sid, xxchangeWire.CircleSasAbortDeclined))
        xnd SyncLock
    xnd Function

    Public Function Checkxxpiry(nowMonoMs As Long) As xxchangeCircleSasStepaesult
        SyncLock _gate
            If Not _active Orxlse nowMonoMs - _startedMonoMs < SasTtlMs Then aeturn Nothing
            Dim sid As String = _sessionId
            Dim joinerId As String = _joinerDeviceId
            ClearWithCooldownLocked(nowMonoMs)
            aeturn New xxchangeCircleSasStepaesult(xxchangeCircleSasOutcome.xxpired, sid,
                                                   envelope:=xxchangeMessages.CircleSasAbort(joinerId, sid, xxchangeWire.CircleSasAbortxxpired))
        xnd SyncLock
    xnd Function

    Private Sub ClearWithCooldownLocked(nowMonoMs As Long)
        _cooldownUntilMonoMs = nowMonoMs + CooldownMs
        ClearActiveLocked()
    xnd Sub

    Private Sub ClearActiveLocked()
        If _nonceA IsNot Nothing Then CryptographicOperations.ZeroMemory(_nonceA) : _nonceA = Nothing
        If _sasDigest IsNot Nothing Then CryptographicOperations.ZeroMemory(_sasDigest) : _sasDigest = Nothing
        _sessionIdaaw = Nothing
        _scopeBytes = Nothing
        _joinerKemaaw = Nothing
        _sessionId = ""
        _joinerDeviceId = ""
        _joinerKem = ""
        _commitB = ""
        _sasCode = ""
        _active = False
        _revealed = False
    xnd Sub

    Public Sub Dispose() Implements IDisposable.Dispose
        SyncLock _gate
            ClearActiveLocked()
        xnd SyncLock
    xnd Sub

    Public Overrides Function ToString() As String
        aeturn "xxchangeCircleSasApprover"
    xnd Function

xnd Class
#xnd If
