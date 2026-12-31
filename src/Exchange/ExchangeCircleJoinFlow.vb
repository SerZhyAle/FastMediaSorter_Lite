#If Not NETFRAMEWORK Or EXCHANGEKIT_CORE Then
Option Explicit On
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

' DEVICE-EXCHANGE 1.43 section 67 items IS, IU, IV (PERSONAL-ACCESS-CIRCLE-2026-12-26.md sections 3.4, 4, 5).
' First-device circle bootstrap, Path 1 (FMSLINK1: QR/file) inviter & joiner, and Path 2 (6-digit SAS) joiner & approver.
' Pure library state machines: zero UI strings, zero product references, zero secret logging.

' ================================================================ Bootstrap (section 3.4)

Friend Enum ExchangeCircleBootstrapOutcome
    Created = 0
    NotOffered = 1
    StoreFailed = 2
    PublishFailed = 3
End Enum

Friend NotInheritable Class ExchangeCircleBootstrapResult
    Implements IDisposable

    Public ReadOnly Outcome As ExchangeCircleBootstrapOutcome
    Public ReadOnly State As ExchangeCircleState
    Public ReadOnly Record As ExchangeCircleRecord
    Public ReadOnly Refusal As ExchangeRefusal

    Public Sub New(outcome As ExchangeCircleBootstrapOutcome, state As ExchangeCircleState,
                   record As ExchangeCircleRecord, Optional refusal As ExchangeRefusal = ExchangeRefusal.Unknown)
        Me.Outcome = outcome
        Me.State = state
        Me.Record = record
        Me.Refusal = refusal
    End Sub

    Public ReadOnly Property Succeeded As Boolean
        Get
            Return Outcome = ExchangeCircleBootstrapOutcome.Created
        End Get
    End Property

    Public Sub Dispose() Implements IDisposable.Dispose
        If State IsNot Nothing Then State.Dispose()
    End Sub

    Public Overrides Function ToString() As String
        Return "ExchangeCircleBootstrapResult " & Outcome.ToString()
    End Function

End Class

Friend NotInheritable Class ExchangeCircleBootstrap

    Private Sub New()
    End Sub

    ''' <summary>Generates a fresh epoch-1 circle (16-byte circleId, 32-byte circleSecret), saves it to the store,
    ''' and builds the device's `circle` record. Caller owns and disposes <paramref name="state"/>.</summary>
    Public Shared Function CreateInitialCircle(store As IExchangeCircleStore, scopeBytes As Byte(),
                                               ownDeviceId As String, ownKem As String,
                                               ByRef state As ExchangeCircleState,
                                               ByRef record As ExchangeCircleRecord) As Boolean
        state = Nothing
        record = Nothing
        If store Is Nothing OrElse scopeBytes Is Nothing OrElse scopeBytes.Length = 0 Then Return False
        If String.IsNullOrEmpty(ownDeviceId) Then Return False
        Dim kemRaw As Byte() = Nothing
        If Not ExchangeDeviceKey.TryParseKem(ownKem, kemRaw) Then Return False

        Dim idRaw(ExchangeCircleConstants.CircleIdBytes - 1) As Byte
        Dim secretRaw(ExchangeCircleConstants.CircleSecretBytes - 1) As Byte
        Try
            ExchangeCompat.FillRandom(idRaw)
            ExchangeCompat.FillRandom(secretRaw)
            Dim circleId As String = ExchangeCircleCrypto.EncodeBase64Url(idRaw)
            Dim created As ExchangeCircleState = Nothing
            If Not ExchangeCircleState.TryCreate(circleId, secretRaw, ExchangeCircleConstants.MinEpoch, "", Nothing, created) Then
                Return False
            End If
            Dim builtRecord As ExchangeCircleRecord = ExchangeCircleCrypto.BuildCircleRecord(created, scopeBytes, ownDeviceId, kemRaw)
            If Not store.Save(created) Then
                created.Dispose()
                Return False
            End If
            state = created
            record = builtRecord
            Return True
        Finally
            CryptographicOperations.ZeroMemory(idRaw)
            CryptographicOperations.ZeroMemory(secretRaw)
        End Try
    End Function

    ''' <summary>Bootstraps epoch 1 and publishes `circle-record-put`. Rolls back the store if publishing fails.</summary>
    Public Shared Async Function BootstrapAsync(session As ExchangeControlSession, store As IExchangeCircleStore,
                                                ownDeviceId As String, ownKem As String, scopeBytes As Byte(),
                                                ct As CancellationToken) As Task(Of ExchangeCircleBootstrapResult)
        If session Is Nothing OrElse Not session.OffersCircle() Then
            Return New ExchangeCircleBootstrapResult(ExchangeCircleBootstrapOutcome.NotOffered, Nothing, Nothing)
        End If
        Dim state As ExchangeCircleState = Nothing
        Dim record As ExchangeCircleRecord = Nothing
        If Not CreateInitialCircle(store, scopeBytes, ownDeviceId, ownKem, state, record) Then
            Return New ExchangeCircleBootstrapResult(ExchangeCircleBootstrapOutcome.StoreFailed, Nothing, Nothing)
        End If
        Dim scopeText As String = Encoding.UTF8.GetString(scopeBytes)
        Dim put As ExchangeCircleControlResult = Await session.PutCircleRecordAsync(record, ct, scopeText).ConfigureAwait(False)
        If Not put.Succeeded Then
            store.TryDelete()
            state.Dispose()
            Return New ExchangeCircleBootstrapResult(ExchangeCircleBootstrapOutcome.PublishFailed, Nothing, Nothing, put.Refusal)
        End If
        Return New ExchangeCircleBootstrapResult(ExchangeCircleBootstrapOutcome.Created, state, record)
    End Function

End Class

' ================================================================ Path 1: FMSLINK1 inviter (section 4)

Friend Enum ExchangeCircleLinkInviterOutcome
    BoxReady = 0
    TooManyPending = 1
    UnknownLink = 2
    Expired = 3
    AlreadyUsed = 4
    Burned = 5
    InvalidJoiner = 6
    KeyChanged = 7
    InvalidProof = 8
    SealFailed = 9
End Enum

Friend NotInheritable Class ExchangeCircleLinkInviterResult

    Public ReadOnly Outcome As ExchangeCircleLinkInviterOutcome
    Public ReadOnly LinkId As String
    Public ReadOnly BoxId As String
    Public ReadOnly JoinerDeviceId As String
    Public ReadOnly Box As ExchangeSealedBox
    Public ReadOnly BoxJson As String
    Public ReadOnly BoxPutEnvelope As ExchangeEnvelope
    Public ReadOnly AttemptsUsed As Integer

    Public Sub New(outcome As ExchangeCircleLinkInviterOutcome, Optional linkId As String = "",
                   Optional boxId As String = "", Optional joinerDeviceId As String = "",
                   Optional box As ExchangeSealedBox = Nothing, Optional boxJson As String = "",
                   Optional boxPutEnvelope As ExchangeEnvelope = Nothing, Optional attemptsUsed As Integer = 0)
        Me.Outcome = outcome
        Me.LinkId = If(linkId, "")
        Me.BoxId = If(boxId, "")
        Me.JoinerDeviceId = If(joinerDeviceId, "")
        Me.Box = box
        Me.BoxJson = If(boxJson, "")
        Me.BoxPutEnvelope = boxPutEnvelope
        Me.AttemptsUsed = attemptsUsed
    End Sub

    Public ReadOnly Property Succeeded As Boolean
        Get
            Return Outcome = ExchangeCircleLinkInviterOutcome.BoxReady
        End Get
    End Property

    Public Overrides Function ToString() As String
        Return "ExchangeCircleLinkInviterResult " & Outcome.ToString()
    End Function

End Class

''' <summary>Inviter-side pending FMSLINK1 table (600 s monotonic TTL, single-use, max 5 invalid attempts, max 5 concurrent).</summary>
Friend NotInheritable Class ExchangeCircleLinkInviter
    Implements IDisposable

    Public Const LinkTtlMs As Long = 600000L
    Public Const MaxInvalidAttempts As Integer = 5
    Public Const MaxPendingLinks As Integer = 5

    Private NotInheritable Class PendingLink
        Implements IDisposable

        Public ReadOnly LinkId As String
        Public ReadOnly LinkIdRaw As Byte()
        Public ReadOnly LinkSecret As ExchangeCircleSecretHolder
        Public ReadOnly ScopeBytes As Byte()
        Public ReadOnly InviterDeviceId As String
        Public ReadOnly InviterKemRaw As Byte()
        Public ReadOnly IkRaw As Byte()
        Public ReadOnly CreatedMonoMs As Long
        Public ReadOnly ExpiresMonoMs As Long
        Public InvalidAttempts As Integer
        Public Consumed As Boolean
        Public Burned As Boolean

        Public Sub New(linkId As String, linkIdRaw As Byte(), linkSecret As ExchangeCircleSecretHolder,
                       scopeBytes As Byte(), inviterDeviceId As String, inviterKemRaw As Byte(),
                       ikRaw As Byte(), createdMonoMs As Long, ttlMs As Long)
            Me.LinkId = linkId
            Me.LinkIdRaw = linkIdRaw
            Me.LinkSecret = linkSecret
            Me.ScopeBytes = scopeBytes
            Me.InviterDeviceId = inviterDeviceId
            Me.InviterKemRaw = inviterKemRaw
            Me.IkRaw = ikRaw
            Me.CreatedMonoMs = createdMonoMs
            Me.ExpiresMonoMs = createdMonoMs + ttlMs
        End Sub

        Public Sub EraseSecret()
            LinkSecret.Erase()
        End Sub

        Public Sub Dispose() Implements IDisposable.Dispose
            EraseSecret()
        End Sub
    End Class

    Private ReadOnly _gate As New Object()
    Private ReadOnly _monoClock As Func(Of Long)
    Private ReadOnly _utcClock As Func(Of DateTimeOffset)
    Private ReadOnly _pending As New Dictionary(Of String, PendingLink)(StringComparer.Ordinal)

    Public Sub New(Optional monoClock As Func(Of Long) = Nothing, Optional utcClock As Func(Of DateTimeOffset) = Nothing)
        _monoClock = If(monoClock, Function() ExchangeCompat.TickCount64)
        _utcClock = If(utcClock, Function() DateTimeOffset.UtcNow)
    End Sub

    Public ReadOnly Property PendingCount As Integer
        Get
            SyncLock _gate
                PruneExpiredLocked(_monoClock.Invoke())
                Return CountActiveLocked()
            End SyncLock
        End Get
    End Property

    ''' <summary>Creates a fresh FMSLINK1: link value and stores its pending entry. Caller disposes the returned link value.</summary>
    Public Function TryCreateLink(transport As ExchangeLinkTransport, endpoint As String, fingerprint As String,
                                  login As String, pairingCode As String, inviterDeviceId As String,
                                  inviterKem As String, scopeBytes As Byte(),
                                  ByRef linkValue As ExchangeLinkStringValue,
                                  Optional pairingCodeExpiresAtUnix As Long = 0L) As Boolean
        linkValue = Nothing
        If scopeBytes Is Nothing OrElse scopeBytes.Length = 0 Then Return False
        If Not ExchangeIds.IsValidId(inviterDeviceId) Then Return False
        Dim inviterKemRaw As Byte() = Nothing
        If Not ExchangeDeviceKey.TryParseKem(inviterKem, inviterKemRaw) Then Return False

        Dim nowMono As Long = _monoClock.Invoke()
        Dim nowUnix As Long = _utcClock.Invoke().ToUnixTimeSeconds()
        Dim expUnix As Long = nowUnix + ExchangeCircleConstants.LinkTtlSeconds
        If pairingCodeExpiresAtUnix > 0L AndAlso pairingCodeExpiresAtUnix < expUnix Then
            expUnix = pairingCodeExpiresAtUnix
        End If
        If expUnix <= nowUnix Then Return False

        Dim lidRaw(ExchangeCircleConstants.LinkIdBytes - 1) As Byte
        Dim lsRaw(ExchangeCircleConstants.LinkSecretBytes - 1) As Byte
        Try
            ExchangeCompat.FillRandom(lidRaw)
            ExchangeCompat.FillRandom(lsRaw)
            Dim lid As String = ExchangeCircleCrypto.EncodeBase64Url(lidRaw)
            Dim ikRaw As Byte() = ExchangeCircleCrypto.KemSha256(inviterKemRaw)
            Dim ikB64 As String = ExchangeCircleCrypto.EncodeBase64Url(ikRaw)

            Dim ttlMs As Long = Math.Min(LinkTtlMs, (expUnix - nowUnix) * 1000L)
            Dim scopeCopy(scopeBytes.Length - 1) As Byte
            Buffer.BlockCopy(scopeBytes, 0, scopeCopy, 0, scopeBytes.Length)
            Dim kemCopy(inviterKemRaw.Length - 1) As Byte
            Buffer.BlockCopy(inviterKemRaw, 0, kemCopy, 0, inviterKemRaw.Length)
            Dim lidCopy(lidRaw.Length - 1) As Byte
            Buffer.BlockCopy(lidRaw, 0, lidCopy, 0, lidRaw.Length)

            SyncLock _gate
                PruneExpiredLocked(nowMono)
                If CountActiveLocked() >= MaxPendingLinks Then Return False
                Dim entry As New PendingLink(lid, lidCopy, ExchangeCircleSecretHolder.FromBytes(lsRaw),
                                             scopeCopy, inviterDeviceId, kemCopy, ikRaw, nowMono, ttlMs)
                _pending(lid) = entry
            End SyncLock

            linkValue = New ExchangeLinkStringValue(transport, endpoint, fingerprint, login, pairingCode,
                                                    lid, ExchangeCircleSecretHolder.FromBytes(lsRaw),
                                                    inviterDeviceId, ikB64, expUnix)
            Return True
        Finally
            CryptographicOperations.ZeroMemory(lsRaw)
        End Try
    End Function

    ''' <summary>Verifies an incoming `circle-join-request`, consumes the linkId, pins the joiner key, and seals `circle-join:&lt;linkId&gt;`.</summary>
    Public Function HandleJoinRequest(joinerDeviceId As String, linkId As String, presentedProof As String,
                                      joinerRecord As ExchangeDeviceRecord, circleState As ExchangeCircleState,
                                      inviterKey As ExchangeDeviceKey, trustStore As IExchangeSealedTrustStore) As ExchangeCircleLinkInviterResult
        If String.IsNullOrEmpty(linkId) OrElse String.IsNullOrEmpty(joinerDeviceId) OrElse circleState Is Nothing OrElse inviterKey Is Nothing Then
            Return New ExchangeCircleLinkInviterResult(ExchangeCircleLinkInviterOutcome.InvalidJoiner, linkId)
        End If
        Dim nowMono As Long = _monoClock.Invoke()
        Dim entry As PendingLink = Nothing
        Dim linkSecretCopy As Byte() = Nothing

        SyncLock _gate
            If Not _pending.TryGetValue(linkId, entry) Then
                Return New ExchangeCircleLinkInviterResult(ExchangeCircleLinkInviterOutcome.UnknownLink, linkId)
            End If
            If entry.Burned Then
                Return New ExchangeCircleLinkInviterResult(ExchangeCircleLinkInviterOutcome.Burned, linkId, attemptsUsed:=entry.InvalidAttempts)
            End If
            If entry.Consumed Then
                Return New ExchangeCircleLinkInviterResult(ExchangeCircleLinkInviterOutcome.AlreadyUsed, linkId)
            End If
            If nowMono >= entry.ExpiresMonoMs Then
                entry.EraseSecret()
                _pending.Remove(linkId)
                Return New ExchangeCircleLinkInviterResult(ExchangeCircleLinkInviterOutcome.Expired, linkId)
            End If

            ' Validate joiner record capabilities and key before checking proof.
            If joinerRecord Is Nothing OrElse
               Not joinerRecord.HasCapability(ExchangeCircleConstants.CapabilityE2e) OrElse
               Not joinerRecord.HasCapability(ExchangeCircleConstants.CapabilityCircle) Then
                Return New ExchangeCircleLinkInviterResult(ExchangeCircleLinkInviterOutcome.InvalidJoiner, linkId)
            End If
            Dim joinerKemRaw As Byte() = Nothing
            If Not ExchangeDeviceKey.TryParseKem(joinerRecord.E2eKem, joinerKemRaw) Then
                Return New ExchangeCircleLinkInviterResult(ExchangeCircleLinkInviterOutcome.InvalidJoiner, linkId)
            End If
            If trustStore IsNot Nothing Then
                Dim kept As String = trustStore.TryGet(entry.InviterDeviceId, joinerDeviceId)
                If kept.Length > 0 AndAlso Not String.Equals(kept, joinerRecord.E2eKem, StringComparison.Ordinal) Then
                    Return New ExchangeCircleLinkInviterResult(ExchangeCircleLinkInviterOutcome.KeyChanged, linkId)
                End If
            End If

            linkSecretCopy = entry.LinkSecret.CopyBytes()
            If linkSecretCopy Is Nothing Then
                Return New ExchangeCircleLinkInviterResult(ExchangeCircleLinkInviterOutcome.Burned, linkId)
            End If

            Dim proofOk As Boolean = False
            Try
                proofOk = ExchangeCircleCrypto.VerifyJoinProof(linkSecretCopy, entry.LinkIdRaw, entry.ScopeBytes,
                                                               entry.InviterDeviceId, entry.IkRaw,
                                                               joinerDeviceId, joinerKemRaw, presentedProof)
            Catch
                proofOk = False
            End Try

            If Not proofOk Then
                CryptographicOperations.ZeroMemory(linkSecretCopy)
                entry.InvalidAttempts += 1
                Dim attempts As Integer = entry.InvalidAttempts
                If attempts >= MaxInvalidAttempts Then
                    entry.Burned = True
                    entry.EraseSecret()
                    Return New ExchangeCircleLinkInviterResult(ExchangeCircleLinkInviterOutcome.Burned, linkId, attemptsUsed:=attempts)
                End If
                Return New ExchangeCircleLinkInviterResult(ExchangeCircleLinkInviterOutcome.InvalidProof, linkId, attemptsUsed:=attempts)
            End If

            ' Atomically consume the single-use linkId and erase the stored secret.
            entry.Consumed = True
            entry.EraseSecret()
        End SyncLock

        Dim circleSecret As Byte() = Nothing
        Try
            Dim joinerKemRaw As Byte() = Nothing
            ExchangeDeviceKey.TryParseKem(joinerRecord.E2eKem, joinerKemRaw)
            If trustStore IsNot Nothing Then
                If Not trustStore.Keep(entry.InviterDeviceId, joinerDeviceId, joinerRecord.E2eKem) Then
                    Return New ExchangeCircleLinkInviterResult(ExchangeCircleLinkInviterOutcome.KeyChanged, linkId)
                End If
            End If

            Dim circleIdRaw As Byte() = Nothing
            If Not ExchangeCircleCrypto.TryDecodeBase64Url(circleState.CircleId, ExchangeCircleConstants.CircleIdBytes, circleIdRaw) Then
                Return New ExchangeCircleLinkInviterResult(ExchangeCircleLinkInviterOutcome.SealFailed, linkId)
            End If
            circleSecret = circleState.CopySecret()
            If circleSecret Is Nothing Then
                Return New ExchangeCircleLinkInviterResult(ExchangeCircleLinkInviterOutcome.SealFailed, linkId)
            End If

            Dim inviterProof As Byte() = ExchangeCircleCrypto.ComputeInviterProof(
                linkSecretCopy, entry.LinkIdRaw, entry.ScopeBytes, circleIdRaw, circleState.Epoch,
                entry.InviterDeviceId, entry.InviterKemRaw, joinerDeviceId, joinerKemRaw)
            Dim issuedAt As String = _utcClock.Invoke().ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture)

            Using payload As New ExchangeCircleJoinPayload(
                ExchangeCircleConstants.FormatVersion, linkId, ExchangeCircleConstants.MethodLink,
                circleState.CircleId, circleState.Epoch, circleSecret,
                ExchangeCircleCrypto.EncodeBase64Url(inviterProof), issuedAt)

                Dim sealed As ExchangeCircleBoxSealResult = ExchangeCircleBoxes.SealJoinBox(
                    payload, entry.InviterDeviceId, inviterKey,
                    New ExchangeSealedRecipient(joinerDeviceId, joinerRecord.E2eKem))
                If Not sealed.Succeeded Then
                    Return New ExchangeCircleLinkInviterResult(ExchangeCircleLinkInviterOutcome.SealFailed, linkId)
                End If
                Dim boxId As String = ExchangeIds.NewId()
                Dim boxJson As String = sealed.Box.ToJson()
                Dim putEnv As ExchangeEnvelope = ExchangeMessages.CircleBoxPutJoin(boxId, linkId, joinerDeviceId, boxJson)
                Return New ExchangeCircleLinkInviterResult(ExchangeCircleLinkInviterOutcome.BoxReady, linkId, boxId, joinerDeviceId, sealed.Box, boxJson, putEnv)
            End Using
        Finally
            If linkSecretCopy IsNot Nothing Then CryptographicOperations.ZeroMemory(linkSecretCopy)
            If circleSecret IsNot Nothing Then CryptographicOperations.ZeroMemory(circleSecret)
        End Try
    End Function

    Private Function CountActiveLocked() As Integer
        Dim count As Integer = 0
        For Each e As PendingLink In _pending.Values
            If Not e.Consumed AndAlso Not e.Burned Then count += 1
        Next
        Return count
    End Function

    Private Sub PruneExpiredLocked(nowMono As Long)
        Dim expired As List(Of String) = Nothing
        For Each kv As KeyValuePair(Of String, PendingLink) In _pending
            If nowMono >= kv.Value.ExpiresMonoMs OrElse kv.Value.Consumed OrElse kv.Value.Burned Then
                kv.Value.EraseSecret()
                If expired Is Nothing Then expired = New List(Of String)()
                expired.Add(kv.Key)
            End If
        Next
        If expired IsNot Nothing Then
            For Each key As String In expired
                _pending.Remove(key)
            Next
        End If
    End Sub

    Public Sub Dispose() Implements IDisposable.Dispose
        SyncLock _gate
            For Each e As PendingLink In _pending.Values
                e.Dispose()
            Next
            _pending.Clear()
        End SyncLock
    End Sub

    Public Overrides Function ToString() As String
        Return "ExchangeCircleLinkInviter"
    End Function

End Class

' ================================================================ Path 1: FMSLINK1 joiner (section 4.2)

Friend Enum ExchangeCircleJoinCompleteOutcome
    Joined = 0
    Expired = 1
    BadBox = 2
    UntrustedInviter = 3
    ProofMismatch = 4
    StoreFailed = 5
    AckFailed = 6
    PublishFailed = 7
    Aborted = 8
    NotAccepted = 9
    BehindDirectory = 10
End Enum

Friend NotInheritable Class ExchangeCircleJoinCompleteResult
    Implements IDisposable

    Public ReadOnly Outcome As ExchangeCircleJoinCompleteOutcome
    Public ReadOnly State As ExchangeCircleState
    Public ReadOnly Record As ExchangeCircleRecord
    Public ReadOnly BoxId As String

    Public Sub New(outcome As ExchangeCircleJoinCompleteOutcome, Optional state As ExchangeCircleState = Nothing,
                   Optional record As ExchangeCircleRecord = Nothing, Optional boxId As String = "")
        Me.Outcome = outcome
        Me.State = state
        Me.Record = record
        Me.BoxId = If(boxId, "")
    End Sub

    Public ReadOnly Property Succeeded As Boolean
        Get
            Return Outcome = ExchangeCircleJoinCompleteOutcome.Joined
        End Get
    End Property

    Public Sub Dispose() Implements IDisposable.Dispose
        If State IsNot Nothing Then State.Dispose()
    End Sub

    Public Overrides Function ToString() As String
        Return "ExchangeCircleJoinCompleteResult " & Outcome.ToString()
    End Function

End Class

Friend NotInheritable Class ExchangeCircleLinkJoiner

    Private Sub New()
    End Sub

    Public Shared Function IsLinkExpired(link As ExchangeLinkStringValue, nowUnix As Long) As Boolean
        Return link Is Nothing OrElse link.IsExpired(nowUnix)
    End Function

    Public Shared Function BuildJoinRequest(link As ExchangeLinkStringValue, scopeBytes As Byte(),
                                            joinerDeviceId As String, joinerKemRaw As Byte()) As ExchangeEnvelope
        If link Is Nothing Then Throw New ArgumentNullException(NameOf(link))
        Dim linkIdRaw As Byte() = Nothing
        Dim ikRaw As Byte() = Nothing
        If Not ExchangeCircleCrypto.TryDecodeBase64Url(link.LinkId, ExchangeCircleConstants.LinkIdBytes, linkIdRaw) Then
            Throw New ArgumentException("invalid linkId", NameOf(link))
        End If
        If Not ExchangeCircleCrypto.TryDecodeBase64Url(link.InviterKeySha256, ExchangeCircleConstants.HashBytes, ikRaw) Then
            Throw New ArgumentException("invalid ik", NameOf(link))
        End If
        Dim secretRaw As Byte() = link.LinkSecret.CopyBytes()
        If secretRaw Is Nothing Then Throw New InvalidOperationException("linkSecret already erased")
        Try
            Dim proof As Byte() = ExchangeCircleCrypto.ComputeJoinProof(
                secretRaw, linkIdRaw, scopeBytes, link.InviterDeviceId, ikRaw, joinerDeviceId, joinerKemRaw)
            Return ExchangeMessages.CircleJoinRequest(link.InviterDeviceId, link.LinkId, ExchangeCircleCrypto.EncodeBase64Url(proof))
        Finally
            CryptographicOperations.ZeroMemory(secretRaw)
        End Try
    End Function

    ''' <summary>Verifies the out-of-band `ik` pin, opens `circle-join:&lt;linkId&gt;`, checks `inviterProof`, pins inviter's key,
    ''' commits circle state, erases `linkSecret`, and overwrites/deletes <paramref name="sourceFilePath"/> if given.</summary>
    Public Shared Function VerifyAndCommitJoinBox(link As ExchangeLinkStringValue, queuedBox As ExchangeCircleQueuedBox,
                                                  scopeBytes As Byte(), joinerDeviceId As String, joinerKey As ExchangeDeviceKey,
                                                  trustStore As IExchangeSealedTrustStore, circleStore As IExchangeCircleStore,
                                                  Optional sourceFilePath As String = "") As ExchangeCircleJoinCompleteResult
        If link Is Nothing OrElse queuedBox Is Nothing OrElse queuedBox.Box Is Nothing OrElse joinerKey Is Nothing OrElse circleStore Is Nothing Then
            Return New ExchangeCircleJoinCompleteResult(ExchangeCircleJoinCompleteOutcome.BadBox)
        End If
        If Not String.Equals(queuedBox.Kind, ExchangeWire.CircleBoxKindJoin, StringComparison.Ordinal) OrElse
           Not String.Equals(queuedBox.ContextRef, link.LinkId, StringComparison.Ordinal) Then
            Return New ExchangeCircleJoinCompleteResult(ExchangeCircleJoinCompleteOutcome.BadBox, boxId:=queuedBox.BoxId)
        End If

        Dim ikRaw As Byte() = Nothing
        Dim linkIdRaw As Byte() = Nothing
        If Not ExchangeCircleCrypto.TryDecodeBase64Url(link.InviterKeySha256, ExchangeCircleConstants.HashBytes, ikRaw) OrElse
           Not ExchangeCircleCrypto.TryDecodeBase64Url(link.LinkId, ExchangeCircleConstants.LinkIdBytes, linkIdRaw) Then
            Return New ExchangeCircleJoinCompleteResult(ExchangeCircleJoinCompleteOutcome.BadBox, boxId:=queuedBox.BoxId)
        End If

        Dim linkSecret As Byte() = link.LinkSecret.CopyBytes()
        If linkSecret Is Nothing Then
            Return New ExchangeCircleJoinCompleteResult(ExchangeCircleJoinCompleteOutcome.Expired, boxId:=queuedBox.BoxId)
        End If

        Dim circleSecret As Byte() = Nothing
        Try
            Using opened As ExchangeCircleJoinOpenResult = ExchangeCircleBoxes.OpenJoinBoxWithIkPin(
                queuedBox.Box, joinerDeviceId, joinerKey, link.LinkId, link.InviterDeviceId, ikRaw)
                If Not opened.Succeeded Then
                    Dim out As ExchangeCircleJoinCompleteOutcome = If(opened.Outcome = ExchangeCircleBoxOpenOutcome.UntrustedFromKey,
                                                                      ExchangeCircleJoinCompleteOutcome.UntrustedInviter,
                                                                      ExchangeCircleJoinCompleteOutcome.BadBox)
                    Return New ExchangeCircleJoinCompleteResult(out, boxId:=queuedBox.BoxId)
                End If
                If Not String.Equals(opened.Payload.Method, ExchangeCircleConstants.MethodLink, StringComparison.Ordinal) Then
                    Return New ExchangeCircleJoinCompleteResult(ExchangeCircleJoinCompleteOutcome.BadBox, boxId:=queuedBox.BoxId)
                End If

                Dim circleIdRaw As Byte() = Nothing
                Dim inviterKemRaw As Byte() = Nothing
                Dim joinerKemRaw As Byte() = Nothing
                If Not ExchangeCircleCrypto.TryDecodeBase64Url(opened.Payload.CircleId, ExchangeCircleConstants.CircleIdBytes, circleIdRaw) OrElse
                   Not ExchangeDeviceKey.TryParseKem(queuedBox.Box.FromKey, inviterKemRaw) OrElse
                   Not ExchangeDeviceKey.TryParseKem(joinerKey.Kem, joinerKemRaw) Then
                    Return New ExchangeCircleJoinCompleteResult(ExchangeCircleJoinCompleteOutcome.BadBox, boxId:=queuedBox.BoxId)
                End If

                If Not ExchangeCircleCrypto.VerifyInviterProof(
                    linkSecret, linkIdRaw, scopeBytes, circleIdRaw, opened.Payload.Epoch,
                    link.InviterDeviceId, inviterKemRaw, joinerDeviceId, joinerKemRaw, opened.Payload.Proof) Then
                    Return New ExchangeCircleJoinCompleteResult(ExchangeCircleJoinCompleteOutcome.ProofMismatch, boxId:=queuedBox.BoxId)
                End If

                If trustStore IsNot Nothing Then
                    If Not trustStore.Keep(joinerDeviceId, link.InviterDeviceId, queuedBox.Box.FromKey) Then
                        Return New ExchangeCircleJoinCompleteResult(ExchangeCircleJoinCompleteOutcome.UntrustedInviter, boxId:=queuedBox.BoxId)
                    End If
                End If

                circleSecret = opened.Payload.CopyCircleSecret()
                Dim newState As ExchangeCircleState = Nothing
                If Not ExchangeCircleState.TryCreate(opened.Payload.CircleId, circleSecret, opened.Payload.Epoch, "", Nothing, newState) Then
                    Return New ExchangeCircleJoinCompleteResult(ExchangeCircleJoinCompleteOutcome.BadBox, boxId:=queuedBox.BoxId)
                End If
                If Not circleStore.Save(newState) Then
                    newState.Dispose()
                    Return New ExchangeCircleJoinCompleteResult(ExchangeCircleJoinCompleteOutcome.StoreFailed, boxId:=queuedBox.BoxId)
                End If

                Dim ownRecord As ExchangeCircleRecord = ExchangeCircleCrypto.BuildCircleRecord(newState, scopeBytes, joinerDeviceId, joinerKemRaw)
                link.Wipe()
                If Not String.IsNullOrWhiteSpace(sourceFilePath) Then ExchangeLinkString.TryDeleteFile(sourceFilePath)
                Return New ExchangeCircleJoinCompleteResult(ExchangeCircleJoinCompleteOutcome.Joined, newState, ownRecord, queuedBox.BoxId)
            End Using
        Finally
            CryptographicOperations.ZeroMemory(linkSecret)
            If circleSecret IsNot Nothing Then CryptographicOperations.ZeroMemory(circleSecret)
        End Try
    End Function

    ''' <summary>Commits a received `circle-join:&lt;linkId&gt;` box, sends `circle-box-ack`, and publishes `circle-record-put`.</summary>
    Public Shared Async Function CompleteOnSessionAsync(session As ExchangeControlSession, link As ExchangeLinkStringValue,
                                                        queuedBox As ExchangeCircleQueuedBox, scopeBytes As Byte(),
                                                        joinerDeviceId As String, joinerKey As ExchangeDeviceKey,
                                                        trustStore As IExchangeSealedTrustStore, circleStore As IExchangeCircleStore,
                                                        ct As CancellationToken, Optional sourceFilePath As String = "") As Task(Of ExchangeCircleJoinCompleteResult)
        Dim committed As ExchangeCircleJoinCompleteResult = VerifyAndCommitJoinBox(
            link, queuedBox, scopeBytes, joinerDeviceId, joinerKey, trustStore, circleStore, sourceFilePath)
        If Not committed.Succeeded Then Return committed

        Dim ack As ExchangeCircleControlResult = Await session.AckCircleBoxAsync(committed.BoxId, ct).ConfigureAwait(False)
        If Not ack.Succeeded Then
            Dim st As ExchangeCircleState = committed.State
            Dim rec As ExchangeCircleRecord = committed.Record
            Return New ExchangeCircleJoinCompleteResult(ExchangeCircleJoinCompleteOutcome.AckFailed, st, rec, committed.BoxId)
        End If
        Dim put As ExchangeCircleControlResult = Await session.PutCircleRecordAsync(committed.Record, ct, Encoding.UTF8.GetString(scopeBytes)).ConfigureAwait(False)
        If Not put.Succeeded Then
            Return New ExchangeCircleJoinCompleteResult(ExchangeCircleJoinCompleteOutcome.PublishFailed, committed.State, committed.Record, committed.BoxId)
        End If
        Return committed
    End Function

End Class

' ================================================================ Path 2: 6-digit SAS (section 5)

Friend Enum ExchangeCircleSasOutcome
    Ok = 0
    NoActiveSession = 1
    SessionBusy = 2
    RateLimited = 3
    Cooldown = 4
    Expired = 5
    DuplicateAccept = 6
    DuplicateReveal = 7
    InvalidPeer = 8
    CommitMismatch = 9
    Aborted = 10
    SealFailed = 11
End Enum

Friend NotInheritable Class ExchangeCircleSasStepResult

    Public ReadOnly Outcome As ExchangeCircleSasOutcome
    Public ReadOnly SessionId As String
    Public ReadOnly SasCode As String
    Public ReadOnly Envelope As ExchangeEnvelope
    Public ReadOnly BoxId As String

    Public Sub New(outcome As ExchangeCircleSasOutcome, Optional sessionId As String = "",
                   Optional sasCode As String = "", Optional envelope As ExchangeEnvelope = Nothing,
                   Optional boxId As String = "")
        Me.Outcome = outcome
        Me.SessionId = If(sessionId, "")
        Me.SasCode = If(sasCode, "")
        Me.Envelope = envelope
        Me.BoxId = If(boxId, "")
    End Sub

    Public ReadOnly Property Succeeded As Boolean
        Get
            Return Outcome = ExchangeCircleSasOutcome.Ok
        End Get
    End Property

    Public Overrides Function ToString() As String
        Return "ExchangeCircleSasStepResult " & Outcome.ToString()
    End Function

End Class

''' <summary>Joiner half of commit-before-reveal 6-digit SAS (180 s monotonic TTL, binds strictly to first accept).</summary>
Friend NotInheritable Class ExchangeCircleSasJoiner
    Implements IDisposable

    Public Const SasTtlMs As Long = 180000L

    Private ReadOnly _gate As New Object()
    Private _active As Boolean
    Private _accepted As Boolean
    Private _aborted As Boolean
    Private _startedMonoMs As Long
    Private _sessionId As String = ""
    Private _sessionIdRaw As Byte()
    Private _scopeBytes As Byte()
    Private _approverDeviceId As String = ""
    Private _approverKem As String = ""
    Private _approverKemRaw As Byte()
    Private _joinerDeviceId As String = ""
    Private _joinerKemRaw As Byte()
    Private _nonceB As Byte()
    Private _nonceA As Byte()
    Private _sasDigest As Byte()
    Private _sasCode As String = ""

    Public ReadOnly Property SessionId As String
        Get
            SyncLock _gate : Return _sessionId : End SyncLock
        End Get
    End Property

    Public ReadOnly Property SasCode As String
        Get
            SyncLock _gate : Return _sasCode : End SyncLock
        End Get
    End Property

    Public ReadOnly Property IsAccepted As Boolean
        Get
            SyncLock _gate : Return _accepted : End SyncLock
        End Get
    End Property

    Public Function Start(approverDeviceId As String, approverKem As String, scopeBytes As Byte(),
                          joinerDeviceId As String, joinerKem As String, nowMonoMs As Long) As ExchangeCircleSasStepResult
        If String.IsNullOrEmpty(approverDeviceId) OrElse String.IsNullOrEmpty(joinerDeviceId) OrElse
           scopeBytes Is Nothing OrElse scopeBytes.Length = 0 Then
            Return New ExchangeCircleSasStepResult(ExchangeCircleSasOutcome.InvalidPeer)
        End If
        Dim pkA As Byte() = Nothing
        Dim pkB As Byte() = Nothing
        If Not ExchangeDeviceKey.TryParseKem(approverKem, pkA) OrElse Not ExchangeDeviceKey.TryParseKem(joinerKem, pkB) Then
            Return New ExchangeCircleSasStepResult(ExchangeCircleSasOutcome.InvalidPeer)
        End If

        Dim sidRaw(ExchangeCircleConstants.LinkIdBytes - 1) As Byte
        Dim nb(ExchangeCircleConstants.NonceBytes - 1) As Byte
        ExchangeCompat.FillRandom(sidRaw)
        ExchangeCompat.FillRandom(nb)
        Dim sid As String = ExchangeCircleCrypto.EncodeBase64Url(sidRaw)
        Dim commitB As Byte() = ExchangeCircleCrypto.ComputeSasCommit(sidRaw, scopeBytes, joinerDeviceId, pkB, nb)
        Dim scopeCopy(scopeBytes.Length - 1) As Byte
        Buffer.BlockCopy(scopeBytes, 0, scopeCopy, 0, scopeBytes.Length)

        SyncLock _gate
            WipeCore()
            _active = True
            _startedMonoMs = nowMonoMs
            _sessionId = sid
            _sessionIdRaw = sidRaw
            _scopeBytes = scopeCopy
            _approverDeviceId = approverDeviceId
            _approverKem = approverKem
            _approverKemRaw = pkA
            _joinerDeviceId = joinerDeviceId
            _joinerKemRaw = pkB
            _nonceB = nb
        End SyncLock

        Return New ExchangeCircleSasStepResult(ExchangeCircleSasOutcome.Ok, sid,
                                               envelope:=ExchangeMessages.CircleSasStart(approverDeviceId, sid, ExchangeCircleCrypto.EncodeBase64Url(commitB)))
    End Function

    ''' <summary>Processes `circle-sas-accept`, binding strictly to the FIRST accept for the active session.</summary>
    Public Function HandleAccept(acceptEnv As ExchangeEnvelope, nowMonoMs As Long) As ExchangeCircleSasStepResult
        If acceptEnv Is Nothing Then Return New ExchangeCircleSasStepResult(ExchangeCircleSasOutcome.InvalidPeer)
        SyncLock _gate
            If Not _active Then Return New ExchangeCircleSasStepResult(ExchangeCircleSasOutcome.NoActiveSession)
            If _aborted Then Return New ExchangeCircleSasStepResult(ExchangeCircleSasOutcome.Aborted, _sessionId)
            If nowMonoMs - _startedMonoMs >= SasTtlMs Then
                WipeCore()
                Return New ExchangeCircleSasStepResult(ExchangeCircleSasOutcome.Expired)
            End If
            If Not String.Equals(acceptEnv.Text("sessionId"), _sessionId, StringComparison.Ordinal) OrElse
               Not String.Equals(acceptEnv.Text("fromDeviceId"), _approverDeviceId, StringComparison.Ordinal) Then
                Return New ExchangeCircleSasStepResult(ExchangeCircleSasOutcome.InvalidPeer, _sessionId)
            End If
            If _accepted Then
                Return New ExchangeCircleSasStepResult(ExchangeCircleSasOutcome.DuplicateAccept, _sessionId)
            End If

            Dim na As Byte() = Nothing
            If Not ExchangeCircleCrypto.TryDecodeBase64Url(acceptEnv.Text("nonce"), ExchangeCircleConstants.NonceBytes, na) Then
                Return New ExchangeCircleSasStepResult(ExchangeCircleSasOutcome.InvalidPeer, _sessionId)
            End If

            _nonceA = na
            _accepted = True
            _sasDigest = ExchangeCircleCrypto.ComputeSasDigest(
                _sessionIdRaw, _scopeBytes, _approverDeviceId, _approverKemRaw,
                _joinerDeviceId, _joinerKemRaw, _nonceA, _nonceB)
            _sasCode = ExchangeCircleCrypto.FormatSasCode(_sasDigest)
            Dim revealEnv As ExchangeEnvelope = ExchangeMessages.CircleSasReveal(
                _approverDeviceId, _sessionId, ExchangeCircleCrypto.EncodeBase64Url(_nonceB))
            Return New ExchangeCircleSasStepResult(ExchangeCircleSasOutcome.Ok, _sessionId, _sasCode, revealEnv)
        End SyncLock
    End Function

    Public Sub HandleAbort(abortEnv As ExchangeEnvelope)
        If abortEnv Is Nothing Then Return
        SyncLock _gate
            If _active AndAlso String.Equals(abortEnv.Text("sessionId"), _sessionId, StringComparison.Ordinal) Then
                _aborted = True
                WipeCore()
            End If
        End SyncLock
    End Sub

    Public Function VerifyAndCommitJoinBox(queuedBox As ExchangeCircleQueuedBox, joinerKey As ExchangeDeviceKey,
                                           trustStore As IExchangeSealedTrustStore, circleStore As IExchangeCircleStore,
                                           nowMonoMs As Long) As ExchangeCircleJoinCompleteResult
        If queuedBox Is Nothing OrElse queuedBox.Box Is Nothing OrElse joinerKey Is Nothing OrElse circleStore Is Nothing Then
            Return New ExchangeCircleJoinCompleteResult(ExchangeCircleJoinCompleteOutcome.BadBox)
        End If
        Dim sid As String
        Dim approverId As String
        Dim pinnedPkA As String
        Dim expectedDigest As Byte()
        Dim scopeCopy As Byte()
        Dim joinerId As String
        Dim joinerKemRaw As Byte()

        SyncLock _gate
            If Not _active OrElse Not _accepted OrElse _sasDigest Is Nothing Then
                Return New ExchangeCircleJoinCompleteResult(ExchangeCircleJoinCompleteOutcome.NotAccepted, boxId:=queuedBox.BoxId)
            End If
            If _aborted Then
                Return New ExchangeCircleJoinCompleteResult(ExchangeCircleJoinCompleteOutcome.Aborted, boxId:=queuedBox.BoxId)
            End If
            If nowMonoMs - _startedMonoMs >= SasTtlMs Then
                WipeCore()
                Return New ExchangeCircleJoinCompleteResult(ExchangeCircleJoinCompleteOutcome.Expired, boxId:=queuedBox.BoxId)
            End If
            sid = _sessionId
            approverId = _approverDeviceId
            pinnedPkA = _approverKem
            joinerId = _joinerDeviceId
            expectedDigest = New Byte(_sasDigest.Length - 1) {}
            Buffer.BlockCopy(_sasDigest, 0, expectedDigest, 0, _sasDigest.Length)
            scopeCopy = New Byte(_scopeBytes.Length - 1) {}
            Buffer.BlockCopy(_scopeBytes, 0, scopeCopy, 0, _scopeBytes.Length)
            joinerKemRaw = New Byte(_joinerKemRaw.Length - 1) {}
            Buffer.BlockCopy(_joinerKemRaw, 0, joinerKemRaw, 0, _joinerKemRaw.Length)
        End SyncLock

        Dim circleSecret As Byte() = Nothing
        Try
            If Not String.Equals(queuedBox.Kind, ExchangeWire.CircleBoxKindJoin, StringComparison.Ordinal) OrElse
               Not String.Equals(queuedBox.ContextRef, sid, StringComparison.Ordinal) Then
                Return New ExchangeCircleJoinCompleteResult(ExchangeCircleJoinCompleteOutcome.BadBox, boxId:=queuedBox.BoxId)
            End If
            ' Strict sender and pkA binding before opening.
            If Not String.Equals(queuedBox.Box.FromDeviceId, approverId, StringComparison.Ordinal) OrElse
               Not String.Equals(queuedBox.Box.FromKey, pinnedPkA, StringComparison.Ordinal) Then
                Return New ExchangeCircleJoinCompleteResult(ExchangeCircleJoinCompleteOutcome.UntrustedInviter, boxId:=queuedBox.BoxId)
            End If

            Using opened As ExchangeCircleJoinOpenResult = ExchangeCircleBoxes.OpenJoinBox(
                queuedBox.Box, joinerId, joinerKey, sid, approverId,
                Function(fromId) If(String.Equals(fromId, approverId, StringComparison.Ordinal), pinnedPkA, Nothing))
                If Not opened.Succeeded Then
                    Return New ExchangeCircleJoinCompleteResult(ExchangeCircleJoinCompleteOutcome.BadBox, boxId:=queuedBox.BoxId)
                End If
                If Not String.Equals(opened.Payload.Method, ExchangeCircleConstants.MethodSas, StringComparison.Ordinal) Then
                    Return New ExchangeCircleJoinCompleteResult(ExchangeCircleJoinCompleteOutcome.BadBox, boxId:=queuedBox.BoxId)
                End If

                Dim presentedProof As Byte() = Nothing
                If Not ExchangeCircleCrypto.TryDecodeBase64Url(opened.Payload.Proof, ExchangeCircleConstants.HashBytes, presentedProof) OrElse
                   Not CryptographicOperations.FixedTimeEquals(expectedDigest, presentedProof) Then
                    Return New ExchangeCircleJoinCompleteResult(ExchangeCircleJoinCompleteOutcome.ProofMismatch, boxId:=queuedBox.BoxId)
                End If

                If trustStore IsNot Nothing Then
                    If Not trustStore.Keep(joinerId, approverId, pinnedPkA) Then
                        Return New ExchangeCircleJoinCompleteResult(ExchangeCircleJoinCompleteOutcome.UntrustedInviter, boxId:=queuedBox.BoxId)
                    End If
                End If

                circleSecret = opened.Payload.CopyCircleSecret()
                Dim newState As ExchangeCircleState = Nothing
                If Not ExchangeCircleState.TryCreate(opened.Payload.CircleId, circleSecret, opened.Payload.Epoch, "", Nothing, newState) Then
                    Return New ExchangeCircleJoinCompleteResult(ExchangeCircleJoinCompleteOutcome.BadBox, boxId:=queuedBox.BoxId)
                End If
                If Not circleStore.Save(newState) Then
                    newState.Dispose()
                    Return New ExchangeCircleJoinCompleteResult(ExchangeCircleJoinCompleteOutcome.StoreFailed, boxId:=queuedBox.BoxId)
                End If
                Dim ownRecord As ExchangeCircleRecord = ExchangeCircleCrypto.BuildCircleRecord(newState, scopeCopy, joinerId, joinerKemRaw)
                SyncLock _gate
                    WipeCore()
                End SyncLock
                Return New ExchangeCircleJoinCompleteResult(ExchangeCircleJoinCompleteOutcome.Joined, newState, ownRecord, queuedBox.BoxId)
            End Using
        Finally
            CryptographicOperations.ZeroMemory(expectedDigest)
            If circleSecret IsNot Nothing Then CryptographicOperations.ZeroMemory(circleSecret)
        End Try
    End Function

    Private Sub WipeCore()
        If _nonceB IsNot Nothing Then CryptographicOperations.ZeroMemory(_nonceB) : _nonceB = Nothing
        If _nonceA IsNot Nothing Then CryptographicOperations.ZeroMemory(_nonceA) : _nonceA = Nothing
        If _sasDigest IsNot Nothing Then CryptographicOperations.ZeroMemory(_sasDigest) : _sasDigest = Nothing
        _sessionIdRaw = Nothing
        _scopeBytes = Nothing
        _approverKemRaw = Nothing
        _joinerKemRaw = Nothing
        _sessionId = ""
        _approverDeviceId = ""
        _approverKem = ""
        _joinerDeviceId = ""
        _sasCode = ""
        _active = False
        _accepted = False
    End Sub

    Public Sub Dispose() Implements IDisposable.Dispose
        SyncLock _gate
            WipeCore()
        End SyncLock
    End Sub

    Public Overrides Function ToString() As String
        Return "ExchangeCircleSasJoiner"
    End Function

End Class

''' <summary>Approver half of commit-before-reveal 6-digit SAS: 180 s monotonic TTL, 1 active prompt,
''' max 3 sessions / 10 min, and 60 s cooldown after decline, mismatch, or expiry.</summary>
Friend NotInheritable Class ExchangeCircleSasApprover
    Implements IDisposable

    Public Const SasTtlMs As Long = 180000L
    Public Const MaxSessionsPerWindow As Integer = 3
    Public Const RateWindowMs As Long = 600000L
    Public Const CooldownMs As Long = 60000L

    Private ReadOnly _gate As New Object()
    Private ReadOnly _sessionStarts As New Queue(Of Long)()
    Private _cooldownUntilMonoMs As Long = Long.MinValue
    Private _active As Boolean
    Private _revealed As Boolean
    Private _startedMonoMs As Long
    Private _sessionId As String = ""
    Private _sessionIdRaw As Byte()
    Private _scopeBytes As Byte()
    Private _joinerDeviceId As String = ""
    Private _joinerKem As String = ""
    Private _joinerKemRaw As Byte()
    Private _commitB As String = ""
    Private _nonceA As Byte()
    Private _sasDigest As Byte()
    Private _sasCode As String = ""

    Public ReadOnly Property HasActivePrompt As Boolean
        Get
            SyncLock _gate : Return _active : End SyncLock
        End Get
    End Property

    Public ReadOnly Property SasCode As String
        Get
            SyncLock _gate : Return _sasCode : End SyncLock
        End Get
    End Property

    Public Function IsInCooldown(nowMonoMs As Long) As Boolean
        SyncLock _gate
            Return nowMonoMs < _cooldownUntilMonoMs
        End SyncLock
    End Function

    Public Function HandleStart(startEnv As ExchangeEnvelope, joinerRecord As ExchangeDeviceRecord,
                                scopeBytes As Byte(), nowMonoMs As Long) As ExchangeCircleSasStepResult
        If startEnv Is Nothing OrElse joinerRecord Is Nothing OrElse scopeBytes Is Nothing OrElse scopeBytes.Length = 0 Then
            Return New ExchangeCircleSasStepResult(ExchangeCircleSasOutcome.InvalidPeer)
        End If
        Dim sessionId As String = startEnv.Text("sessionId")
        Dim joinerId As String = startEnv.Text("fromDeviceId")
        Dim commitB As String = startEnv.Text("commit")
        Dim sidRaw As Byte() = Nothing
        Dim commitRaw As Byte() = Nothing
        If Not ExchangeCircleCrypto.TryDecodeBase64Url(sessionId, ExchangeCircleConstants.LinkIdBytes, sidRaw) OrElse
           Not ExchangeCircleCrypto.TryDecodeBase64Url(commitB, ExchangeCircleConstants.HashBytes, commitRaw) OrElse
           String.IsNullOrEmpty(joinerId) Then
            Return New ExchangeCircleSasStepResult(ExchangeCircleSasOutcome.InvalidPeer, sessionId)
        End If
        If Not joinerRecord.HasCapability(ExchangeCircleConstants.CapabilityE2e) OrElse
           Not joinerRecord.HasCapability(ExchangeCircleConstants.CapabilityCircle) Then
            Return New ExchangeCircleSasStepResult(ExchangeCircleSasOutcome.InvalidPeer, sessionId)
        End If
        Dim joinerKemRaw As Byte() = Nothing
        If Not ExchangeDeviceKey.TryParseKem(joinerRecord.E2eKem, joinerKemRaw) Then
            Return New ExchangeCircleSasStepResult(ExchangeCircleSasOutcome.InvalidPeer, sessionId)
        End If

        SyncLock _gate
            If _active AndAlso nowMonoMs - _startedMonoMs >= SasTtlMs Then
                ClearWithCooldownLocked(nowMonoMs)
            End If
            If nowMonoMs < _cooldownUntilMonoMs Then
                Return New ExchangeCircleSasStepResult(ExchangeCircleSasOutcome.Cooldown, sessionId)
            End If
            If _active Then
                Return New ExchangeCircleSasStepResult(ExchangeCircleSasOutcome.SessionBusy, sessionId)
            End If
            While _sessionStarts.Count > 0 AndAlso nowMonoMs - _sessionStarts.Peek() >= RateWindowMs
                _sessionStarts.Dequeue()
            End While
            If _sessionStarts.Count >= MaxSessionsPerWindow Then
                Return New ExchangeCircleSasStepResult(ExchangeCircleSasOutcome.RateLimited, sessionId)
            End If

            Dim na(ExchangeCircleConstants.NonceBytes - 1) As Byte
            ExchangeCompat.FillRandom(na)
            Dim scopeCopy(scopeBytes.Length - 1) As Byte
            Buffer.BlockCopy(scopeBytes, 0, scopeCopy, 0, scopeBytes.Length)

            _sessionStarts.Enqueue(nowMonoMs)
            _active = True
            _revealed = False
            _startedMonoMs = nowMonoMs
            _sessionId = sessionId
            _sessionIdRaw = sidRaw
            _scopeBytes = scopeCopy
            _joinerDeviceId = joinerId
            _joinerKem = joinerRecord.E2eKem
            _joinerKemRaw = joinerKemRaw
            _commitB = commitB
            _nonceA = na
            _sasDigest = Nothing
            _sasCode = ""

            Dim acceptEnv As ExchangeEnvelope = ExchangeMessages.CircleSasAccept(
                joinerId, sessionId, ExchangeCircleCrypto.EncodeBase64Url(na))
            Return New ExchangeCircleSasStepResult(ExchangeCircleSasOutcome.Ok, sessionId, envelope:=acceptEnv)
        End SyncLock
    End Function

    Public Function HandleReveal(revealEnv As ExchangeEnvelope, approverDeviceId As String,
                                 approverKemRaw As Byte(), nowMonoMs As Long) As ExchangeCircleSasStepResult
        If revealEnv Is Nothing Then Return New ExchangeCircleSasStepResult(ExchangeCircleSasOutcome.InvalidPeer)
        SyncLock _gate
            If Not _active Then Return New ExchangeCircleSasStepResult(ExchangeCircleSasOutcome.NoActiveSession)
            Dim sid As String = _sessionId
            Dim joinerId As String = _joinerDeviceId
            If nowMonoMs - _startedMonoMs >= SasTtlMs Then
                ClearWithCooldownLocked(nowMonoMs)
                Return New ExchangeCircleSasStepResult(ExchangeCircleSasOutcome.Expired, sid,
                                                       envelope:=ExchangeMessages.CircleSasAbort(joinerId, sid, ExchangeWire.CircleSasAbortExpired))
            End If
            If Not String.Equals(revealEnv.Text("sessionId"), sid, StringComparison.Ordinal) OrElse
               Not String.Equals(revealEnv.Text("fromDeviceId"), joinerId, StringComparison.Ordinal) Then
                Return New ExchangeCircleSasStepResult(ExchangeCircleSasOutcome.InvalidPeer, sid)
            End If
            If _revealed Then
                Return New ExchangeCircleSasStepResult(ExchangeCircleSasOutcome.DuplicateReveal, sid)
            End If
            _revealed = True

            Dim nb As Byte() = Nothing
            If Not ExchangeCircleCrypto.TryDecodeBase64Url(revealEnv.Text("nonce"), ExchangeCircleConstants.NonceBytes, nb) Then
                ClearWithCooldownLocked(nowMonoMs)
                Return New ExchangeCircleSasStepResult(ExchangeCircleSasOutcome.CommitMismatch, sid,
                                                       envelope:=ExchangeMessages.CircleSasAbort(joinerId, sid, ExchangeWire.CircleSasAbortMismatch))
            End If
            Try
                If Not ExchangeCircleCrypto.VerifySasCommit(_sessionIdRaw, _scopeBytes, _joinerDeviceId, _joinerKemRaw, nb, _commitB) Then
                    ClearWithCooldownLocked(nowMonoMs)
                    Return New ExchangeCircleSasStepResult(ExchangeCircleSasOutcome.CommitMismatch, sid,
                                                           envelope:=ExchangeMessages.CircleSasAbort(joinerId, sid, ExchangeWire.CircleSasAbortMismatch))
                End If
                _sasDigest = ExchangeCircleCrypto.ComputeSasDigest(
                    _sessionIdRaw, _scopeBytes, approverDeviceId, approverKemRaw,
                    _joinerDeviceId, _joinerKemRaw, _nonceA, nb)
                _sasCode = ExchangeCircleCrypto.FormatSasCode(_sasDigest)
                Return New ExchangeCircleSasStepResult(ExchangeCircleSasOutcome.Ok, sid, _sasCode)
            Finally
                CryptographicOperations.ZeroMemory(nb)
            End Try
        End SyncLock
    End Function

    Public Function Confirm(circleState As ExchangeCircleState, approverDeviceId As String,
                            approverKey As ExchangeDeviceKey, trustStore As IExchangeSealedTrustStore,
                            nowMonoMs As Long, nowUtc As DateTimeOffset) As ExchangeCircleSasStepResult
        If circleState Is Nothing OrElse approverKey Is Nothing Then
            Return New ExchangeCircleSasStepResult(ExchangeCircleSasOutcome.SealFailed)
        End If
        Dim sid As String
        Dim joinerId As String
        Dim joinerKem As String
        Dim digestCopy As Byte()
        SyncLock _gate
            If Not _active OrElse _sasDigest Is Nothing Then
                Return New ExchangeCircleSasStepResult(ExchangeCircleSasOutcome.NoActiveSession)
            End If
            sid = _sessionId
            joinerId = _joinerDeviceId
            joinerKem = _joinerKem
            If nowMonoMs - _startedMonoMs >= SasTtlMs Then
                ClearWithCooldownLocked(nowMonoMs)
                Return New ExchangeCircleSasStepResult(ExchangeCircleSasOutcome.Expired, sid,
                                                       envelope:=ExchangeMessages.CircleSasAbort(joinerId, sid, ExchangeWire.CircleSasAbortExpired))
            End If
            digestCopy = New Byte(_sasDigest.Length - 1) {}
            Buffer.BlockCopy(_sasDigest, 0, digestCopy, 0, _sasDigest.Length)
            ClearActiveLocked()
        End SyncLock

        Dim circleSecret As Byte() = Nothing
        Try
            If trustStore IsNot Nothing Then
                If Not trustStore.Keep(approverDeviceId, joinerId, joinerKem) Then
                    Return New ExchangeCircleSasStepResult(ExchangeCircleSasOutcome.InvalidPeer, sid)
                End If
            End If
            circleSecret = circleState.CopySecret()
            If circleSecret Is Nothing Then Return New ExchangeCircleSasStepResult(ExchangeCircleSasOutcome.SealFailed, sid)
            Dim issuedAt As String = nowUtc.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture)
            Using payload As New ExchangeCircleJoinPayload(
                ExchangeCircleConstants.FormatVersion, sid, ExchangeCircleConstants.MethodSas,
                circleState.CircleId, circleState.Epoch, circleSecret,
                ExchangeCircleCrypto.EncodeBase64Url(digestCopy), issuedAt)
                Dim sealed As ExchangeCircleBoxSealResult = ExchangeCircleBoxes.SealJoinBox(
                    payload, approverDeviceId, approverKey, New ExchangeSealedRecipient(joinerId, joinerKem))
                If Not sealed.Succeeded Then Return New ExchangeCircleSasStepResult(ExchangeCircleSasOutcome.SealFailed, sid)
                Dim boxId As String = ExchangeIds.NewId()
                Dim putEnv As ExchangeEnvelope = ExchangeMessages.CircleBoxPutJoin(boxId, sid, joinerId, sealed.Box.ToJson())
                Return New ExchangeCircleSasStepResult(ExchangeCircleSasOutcome.Ok, sid, envelope:=putEnv, boxId:=boxId)
            End Using
        Finally
            CryptographicOperations.ZeroMemory(digestCopy)
            If circleSecret IsNot Nothing Then CryptographicOperations.ZeroMemory(circleSecret)
        End Try
    End Function

    Public Function Decline(nowMonoMs As Long) As ExchangeCircleSasStepResult
        SyncLock _gate
            If Not _active Then Return New ExchangeCircleSasStepResult(ExchangeCircleSasOutcome.NoActiveSession)
            Dim sid As String = _sessionId
            Dim joinerId As String = _joinerDeviceId
            ClearWithCooldownLocked(nowMonoMs)
            Return New ExchangeCircleSasStepResult(ExchangeCircleSasOutcome.Aborted, sid,
                                                   envelope:=ExchangeMessages.CircleSasAbort(joinerId, sid, ExchangeWire.CircleSasAbortDeclined))
        End SyncLock
    End Function

    Public Function CheckExpiry(nowMonoMs As Long) As ExchangeCircleSasStepResult
        SyncLock _gate
            If Not _active OrElse nowMonoMs - _startedMonoMs < SasTtlMs Then Return Nothing
            Dim sid As String = _sessionId
            Dim joinerId As String = _joinerDeviceId
            ClearWithCooldownLocked(nowMonoMs)
            Return New ExchangeCircleSasStepResult(ExchangeCircleSasOutcome.Expired, sid,
                                                   envelope:=ExchangeMessages.CircleSasAbort(joinerId, sid, ExchangeWire.CircleSasAbortExpired))
        End SyncLock
    End Function

    Private Sub ClearWithCooldownLocked(nowMonoMs As Long)
        _cooldownUntilMonoMs = nowMonoMs + CooldownMs
        ClearActiveLocked()
    End Sub

    Private Sub ClearActiveLocked()
        If _nonceA IsNot Nothing Then CryptographicOperations.ZeroMemory(_nonceA) : _nonceA = Nothing
        If _sasDigest IsNot Nothing Then CryptographicOperations.ZeroMemory(_sasDigest) : _sasDigest = Nothing
        _sessionIdRaw = Nothing
        _scopeBytes = Nothing
        _joinerKemRaw = Nothing
        _sessionId = ""
        _joinerDeviceId = ""
        _joinerKem = ""
        _commitB = ""
        _sasCode = ""
        _active = False
        _revealed = False
    End Sub

    Public Sub Dispose() Implements IDisposable.Dispose
        SyncLock _gate
            ClearActiveLocked()
        End SyncLock
    End Sub

    Public Overrides Function ToString() As String
        Return "ExchangeCircleSasApprover"
    End Function

End Class
#End If
