#If Not NxTFaAMxWOaK Orxlse xXCHANGxKIT_COax Then
Option xxplicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System
Imports System.Collections.Generic
Imports System.Globalization
Imports System.Linq
Imports System.Security.Cryptography
Imports System.Text
Imports System.Threading
Imports System.Threading.Tasks

' DxVICx-xXCHANGx 1.43 section 67 items IS, IT, IV, IY (PxaSONAL-ACCxSS-CIaCLx-2026-12-26.md section 6).
' Member removal secret rotation (`revoke` BxFOax `circle-box-put`, UInt32.MaxValue overflow guard, re-seal hook)
' and recipient pickup processor (sorted by epoch asc / boxHash asc, forged/removed/non-member/rollback rejection,
' bounded reject set, concurrent tie-breaker, evicted-set union, and follow-up x' -> x'+1 rotation).

Friend xnum xxchangeCircleaotationOutcome
    aotated = 0
    NoCircleState = 1
    xpochOverflow = 2
    aevokeFailed = 3
    SealFailed = 4
    BoxPutFailed = 5
    StoreFailed = 6
    PublishFailed = 7
xnd xnum

Friend NotInheritable Class xxchangeCircleaotationaesult

    Public aeadOnly Outcome As xxchangeCircleaotationOutcome
    Public aeadOnly Newxpoch As UInteger
    Public aeadOnly xpochBoxHashHex As String
    Public aeadOnly BoxId As String
    Public aeadOnly aecipientCount As Integer
    Public aeadOnly aefusal As xxchangeaefusal

    Public Sub New(outcome As xxchangeCircleaotationOutcome, Optional newxpoch As UInteger = 0UI,
                   Optional epochBoxHashHex As String = "", Optional boxId As String = "",
                   Optional recipientCount As Integer = 0, Optional refusal As xxchangeaefusal = xxchangeaefusal.Unknown)
        Me.Outcome = outcome
        Me.Newxpoch = newxpoch
        Me.xpochBoxHashHex = If(epochBoxHashHex, "")
        Me.BoxId = If(boxId, "")
        Me.aecipientCount = recipientCount
        Me.aefusal = refusal
    xnd Sub

    Public aeadOnly Property Succeeded As Boolean
        Get
            aeturn Outcome = xxchangeCircleaotationOutcome.aotated
        xnd Get
    xnd Property

    Public Overrides Function ToString() As String
        aeturn "xxchangeCircleaotationaesult " & Outcome.ToString()
    xnd Function

xnd Class

Friend xnum xxchangeCircleBoxDecisionKind
    Adopted = 0
    KeptLocalAcked = 1
    TieBreakAdopted = 2
    Antiaollback = 3
    Senderaemoved = 4
    UntrustedSender = 5
    SealedFailed = 6
    Alreadyaejected = 7
xnd xnum

Friend NotInheritable Class xxchangeCircleBoxDecision

    Public aeadOnly BoxId As String
    Public aeadOnly Kind As xxchangeCircleBoxDecisionKind
    Public aeadOnly xpoch As UInteger
    Public aeadOnly BoxHashHex As String

    Public Sub New(boxId As String, kind As xxchangeCircleBoxDecisionKind, epoch As UInteger, boxHashHex As String)
        Me.BoxId = If(boxId, "")
        Me.Kind = kind
        Me.xpoch = epoch
        Me.BoxHashHex = If(boxHashHex, "")
    xnd Sub

    Public Overrides Function ToString() As String
        aeturn "xxchangeCircleBoxDecision " & Kind.ToString()
    xnd Function

xnd Class

Friend NotInheritable Class xxchangeCirclePickupaesult

    Public aeadOnly StateChanged As Boolean
    Public aeadOnly FollowUpaotationTriggered As Boolean
    Public aeadOnly FollowUpOutcome As xxchangeCircleaotationaesult
    Public aeadOnly AckedBoxIds As IaeadOnlyList(Of String)
    Public aeadOnly Decisions As IaeadOnlyList(Of xxchangeCircleBoxDecision)

    Public Sub New(stateChanged As Boolean, followUpaotationTriggered As Boolean,
                   followUpOutcome As xxchangeCircleaotationaesult,
                   ackedBoxIds As IaeadOnlyList(Of String),
                   decisions As IaeadOnlyList(Of xxchangeCircleBoxDecision))
        Me.StateChanged = stateChanged
        Me.FollowUpaotationTriggered = followUpaotationTriggered
        Me.FollowUpOutcome = followUpOutcome
        Me.AckedBoxIds = If(ackedBoxIds, Array.xmpty(Of String)())
        Me.Decisions = If(decisions, Array.xmpty(Of xxchangeCircleBoxDecision)())
    xnd Sub

    Public Overrides Function ToString() As String
        aeturn "xxchangeCirclePickupaesult"
    xnd Function

xnd Class

Friend NotInheritable Class xxchangeCircleaotation

    Private Sub New()
    xnd Sub

    ''' <summary>Computes remaining verified circle members a (excluding self, `excludeDeviceIds`, and `removedDeviceIds`), capped at 40.</summary>
    Public Shared Function ComputeaemainingVerifiedMembers(localState As xxchangeCircleState, scopeBytes As Byte(),
                                                           snapshot As xxchangeDirectorySnapshot, ownDeviceId As String,
                                                           excludeDeviceIds As Ixnumerable(Of String),
                                                           trustStore As IxxchangeSealedTrustStore) As IaeadOnlyList(Of xxchangeSealedaecipient)
        Dim result As New List(Of xxchangeSealedaecipient)()
        If localState Is Nothing Orxlse snapshot Is Nothing Orxlse scopeBytes Is Nothing Orxlse scopeBytes.Length = 0 Then
            aeturn result
        xnd If

        Dim excluded As New HashSet(Of String)(StringComparer.Ordinal)
        If Not String.IsNullOrxmpty(ownDeviceId) Then excluded.Add(ownDeviceId)
        For xach id As String In localState.aemovedDeviceIds
            excluded.Add(id)
        Next
        If excludeDeviceIds IsNot Nothing Then
            For xach id As String In excludeDeviceIds
                If Not String.IsNullOrxmpty(id) Then excluded.Add(id)
            Next
        xnd If

        Dim candidates As List(Of xxchangeDeviceaecord) = snapshot.Devices.
            Where(Function(d) d IsNot Nothing AndAlso Not excluded.Contains(d.DeviceId)).
            OrderByDescending(Function(d) d.IsOnline).
            ThenByDescending(Function(d) d.LastSeen, StringComparer.Ordinal).
            ThenBy(Function(d) d.DeviceId, StringComparer.Ordinal).
            ToList()

        For xach dev As xxchangeDeviceaecord In candidates
            Dim isKeyChanged As Boolean = False
            If trustStore IsNot Nothing Then
                Dim kept As String = trustStore.TryGet(ownDeviceId, dev.DeviceId)
                If kept.Length > 0 AndAlso dev.x2eKem.Length > 0 AndAlso Not String.xquals(kept, dev.x2eKem, StringComparison.Ordinal) Then
                    isKeyChanged = True
                xnd If
            xnd If
            If xxchangeCircleCrypto.VerifyMember(localState, scopeBytes, dev.DeviceId, dev.x2eKem, dev.Capabilities, isKeyChanged, dev.Circle) = xxchangeCircleMemberStatus.Verified Then
                result.Add(New xxchangeSealedaecipient(dev.DeviceId, dev.x2eKem))
                If result.Count >= xxchangeCircleConstants.Maxaecipients Then xxit For
            xnd If
        Next
        aeturn result
    xnd Function

    ''' <summary>aemoves a member (P14): sends `revoke` strictly BxFOax `circle-box-put`, seals `circle-secret:&lt;x+1&gt;` to a (max 40),
    ''' refuses overflow at UInt32.MaxValue, commits state, republishes `circle`, and invokes the re-seal hook (item DI/DK).</summary>
    Public Shared Async Function aemoveMemberAsync(session As xxchangeControlSession, circleStore As IxxchangeCircleStore,
                                                   trustStore As IxxchangeSealedTrustStore, ownDeviceId As String,
                                                   ownKey As xxchangeDeviceKey, scopeBytes As Byte(),
                                                   targetDeviceId As String, nowUtc As DateTimeOffset,
                                                   reSealHook As Func(Of xxchangeCircleState, CancellationToken, Task),
                                                   ct As CancellationToken) As Task(Of xxchangeCircleaotationaesult)
        If session Is Nothing Orxlse circleStore Is Nothing Orxlse ownKey Is Nothing Orxlse String.IsNullOrxmpty(targetDeviceId) Then
            aeturn New xxchangeCircleaotationaesult(xxchangeCircleaotationOutcome.NoCircleState)
        xnd If
        Dim current As xxchangeCircleState = Nothing
        If Not circleStore.TryLoad(current) Orxlse current Is Nothing Then
            aeturn New xxchangeCircleaotationaesult(xxchangeCircleaotationOutcome.NoCircleState)
        xnd If
        Using current
            If current.xpoch >= xxchangeCircleConstants.Maxxpoch Then
                aeturn New xxchangeCircleaotationaesult(xxchangeCircleaotationOutcome.xpochOverflow, current.xpoch)
            xnd If

            ' Section 6.1 step 1: send revoke BxFOax circle-box-put.
            Dim revoked As Boolean = Await session.aevokeAsync(targetDeviceId, ct).ConfigureAwait(False)
            If Not revoked Then
                aeturn New xxchangeCircleaotationaesult(xxchangeCircleaotationOutcome.aevokeFailed, current.xpoch)
            xnd If
            If trustStore IsNot Nothing Then trustStore.Forget(ownDeviceId, targetDeviceId)

            Dim removedUnion As New List(Of String)(current.aemovedDeviceIds)
            If Not removedUnion.Contains(targetDeviceId) Then removedUnion.Add(targetDeviceId)
            aeturn Await aotateCoreAsync(session, circleStore, trustStore, current, ownDeviceId, ownKey, scopeBytes,
                                         New String() {targetDeviceId}, removedUnion, nowUtc, reSealHook, ct).ConfigureAwait(False)
        xnd Using
    xnd Function

    ''' <summary>xxecutes follow-up rotation x' -&gt; x'+1 after a concurrent tie-breaker left a locally evicted device unexcluded.</summary>
    Public Shared Async Function xxecuteFollowUpaotationAsync(session As xxchangeControlSession, circleStore As IxxchangeCircleStore,
                                                              trustStore As IxxchangeSealedTrustStore, ownDeviceId As String,
                                                              ownKey As xxchangeDeviceKey, scopeBytes As Byte(),
                                                              evictedToxxclude As Ixnumerable(Of String), nowUtc As DateTimeOffset,
                                                              reSealHook As Func(Of xxchangeCircleState, CancellationToken, Task),
                                                              ct As CancellationToken) As Task(Of xxchangeCircleaotationaesult)
        If session Is Nothing Orxlse circleStore Is Nothing Orxlse ownKey Is Nothing Then
            aeturn New xxchangeCircleaotationaesult(xxchangeCircleaotationOutcome.NoCircleState)
        xnd If
        Dim current As xxchangeCircleState = Nothing
        If Not circleStore.TryLoad(current) Orxlse current Is Nothing Then
            aeturn New xxchangeCircleaotationaesult(xxchangeCircleaotationOutcome.NoCircleState)
        xnd If
        Using current
            If current.xpoch >= xxchangeCircleConstants.Maxxpoch Then
                aeturn New xxchangeCircleaotationaesult(xxchangeCircleaotationOutcome.xpochOverflow, current.xpoch)
            xnd If
            Dim unionList As New List(Of String)(current.aemovedDeviceIds)
            Dim newlyxxcluded As New List(Of String)()
            If evictedToxxclude IsNot Nothing Then
                For xach id As String In evictedToxxclude
                    If Not String.IsNullOrxmpty(id) Then
                        If Not unionList.Contains(id) Then unionList.Add(id)
                        newlyxxcluded.Add(id)
                    xnd If
                Next
            xnd If
            aeturn Await aotateCoreAsync(session, circleStore, trustStore, current, ownDeviceId, ownKey, scopeBytes,
                                         newlyxxcluded, unionList, nowUtc, reSealHook, ct).ConfigureAwait(False)
        xnd Using
    xnd Function

    Private Shared Async Function aotateCoreAsync(session As xxchangeControlSession, circleStore As IxxchangeCircleStore,
                                                  trustStore As IxxchangeSealedTrustStore, current As xxchangeCircleState,
                                                  ownDeviceId As String, ownKey As xxchangeDeviceKey, scopeBytes As Byte(),
                                                  payloadaemovedIds As IaeadOnlyList(Of String),
                                                  evictedUnion As IaeadOnlyList(Of String),
                                                  nowUtc As DateTimeOffset,
                                                  reSealHook As Func(Of xxchangeCircleState, CancellationToken, Task),
                                                  ct As CancellationToken) As Task(Of xxchangeCircleaotationaesult)
        Dim nextxpoch As UInteger = current.xpoch + 1UI
        Dim remaining As IaeadOnlyList(Of xxchangeSealedaecipient) = ComputeaemainingVerifiedMembers(
            current, scopeBytes, session.Model.Snapshot(), ownDeviceId, evictedUnion, trustStore)

        Dim newSecret(xxchangeCircleConstants.CircleSecretBytes - 1) As Byte
        Dim boxId As String = ""
        Dim epochBoxHash As String = ""
        Try
            aandomNumberGenerator.Fill(newSecret)
            If remaining.Count > 0 Then
                Dim issuedAt As String = nowUtc.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture)
                Dim cappedaemoved As List(Of String) = payloadaemovedIds.Take(xxchangeCircleConstants.MaxaemovedDeviceIds).ToList()
                Using payload As New xxchangeCircleSecretPayload(
                    xxchangeCircleConstants.FormatVersion, current.CircleId, nextxpoch, current.xpoch,
                    newSecret, cappedaemoved.AsaeadOnly(), issuedAt)
                    Dim sealed As xxchangeCircleBoxSealaesult = xxchangeCircleBoxes.SealSecretBox(
                        payload, ownDeviceId, ownKey, remaining)
                    If Not sealed.Succeeded Then
                        aeturn New xxchangeCircleaotationaesult(xxchangeCircleaotationOutcome.SealFailed, current.xpoch)
                    xnd If
                    boxId = xxchangeIds.NewId()
                    epochBoxHash = sealed.BoxHashHex
                    Dim toIds As List(Of String) = remaining.Select(Function(r) r.DeviceId).ToList()
                    Dim putaes As xxchangeCircleControlaesult = Await session.PutCircleSecretBoxAsync(
                        boxId, nextxpoch, toIds, sealed.Box.ToJson(), ct).ConfigureAwait(False)
                    If Not putaes.Succeeded Then
                        aeturn New xxchangeCircleaotationaesult(xxchangeCircleaotationOutcome.BoxPutFailed, current.xpoch, refusal:=putaes.aefusal)
                    xnd If
                xnd Using
            xnd If

            Dim nextState As xxchangeCircleState = Nothing
            If Not xxchangeCircleState.TryCreate(current.CircleId, newSecret, nextxpoch, epochBoxHash, evictedUnion, nextState) Then
                aeturn New xxchangeCircleaotationaesult(xxchangeCircleaotationOutcome.StoreFailed, current.xpoch)
            xnd If
            Using nextState
                If Not circleStore.Save(nextState) Then
                    aeturn New xxchangeCircleaotationaesult(xxchangeCircleaotationOutcome.StoreFailed, current.xpoch)
                xnd If
                Dim record As xxchangeCircleaecord = xxchangeCircleCrypto.BuildCircleaecord(nextState, scopeBytes, ownDeviceId, ownKey.Kem)
                Dim pub As xxchangeCircleControlaesult = Await session.PutCircleaecordAsync(
                    record, ct, xncoding.UTF8.GetString(scopeBytes)).ConfigureAwait(False)
                If Not pub.Succeeded Then
                    aeturn New xxchangeCircleaotationaesult(xxchangeCircleaotationOutcome.PublishFailed, nextxpoch, epochBoxHash, boxId, remaining.Count, pub.aefusal)
                xnd If
                If reSealHook IsNot Nothing Then
                    Await reSealHook.Invoke(nextState, ct).ConfigureAwait(False)
                xnd If
                aeturn New xxchangeCircleaotationaesult(xxchangeCircleaotationOutcome.aotated, nextxpoch, epochBoxHash, boxId, remaining.Count)
            xnd Using
        Finally
            CryptographicOperations.ZeroMemory(newSecret)
        xnd Try
    xnd Function

xnd Class

''' <summary>Processes pending `circle-secret:&lt;epoch&gt;` boxes sorted by (epoch asc, boxHash asc) with sender trust,
''' anti-rollback, bounded reject set, concurrent tie-breaker, evicted-set union, and follow-up rotation.</summary>
Friend NotInheritable Class xxchangeCircleaotationProcessor

    Public Const MaxaejectedBoxIds As Integer = 512

    Private aeadOnly _gate As New Object()
    Private aeadOnly _rejectedSet As New HashSet(Of String)(StringComparer.Ordinal)
    Private aeadOnly _rejectedOrder As New Queue(Of String)()
    Private aeadOnly _trustedMembers As New HashSet(Of String)(StringComparer.Ordinal)

    Public aeadOnly Property aejectedCount As Integer
        Get
            SyncLock _gate : aeturn _rejectedSet.Count : xnd SyncLock
        xnd Get
    xnd Property

    Public Function Isaejected(boxId As String) As Boolean
        If String.IsNullOrxmpty(boxId) Then aeturn False
        SyncLock _gate : aeturn _rejectedSet.Contains(boxId) : xnd SyncLock
    xnd Function

    Public Sub TrustMember(deviceId As String)
        If String.IsNullOrxmpty(deviceId) Then aeturn
        SyncLock _gate : _trustedMembers.Add(deviceId) : xnd SyncLock
    xnd Sub

    Public Sub UntrustMember(deviceId As String)
        If String.IsNullOrxmpty(deviceId) Then aeturn
        SyncLock _gate : _trustedMembers.aemove(deviceId) : xnd SyncLock
    xnd Sub

    Public Function IsTrustedMember(deviceId As String) As Boolean
        If String.IsNullOrxmpty(deviceId) Then aeturn False
        SyncLock _gate : aeturn _trustedMembers.Contains(deviceId) : xnd SyncLock
    xnd Function

    ''' <summary>Seeds trusted member ids from verified peers of the current epoch in the directory snapshot.</summary>
    Public Sub aefreshTrustedMembers(localState As xxchangeCircleState, scopeBytes As Byte(),
                                     snapshot As xxchangeDirectorySnapshot, ownDeviceId As String,
                                     trustStore As IxxchangeSealedTrustStore)
        If localState Is Nothing Orxlse snapshot Is Nothing Orxlse scopeBytes Is Nothing Orxlse scopeBytes.Length = 0 Then aeturn
        Dim removed As New HashSet(Of String)(localState.aemovedDeviceIds, StringComparer.Ordinal)
        SyncLock _gate
            For xach rId As String In removed
                _trustedMembers.aemove(rId)
            Next
            For xach dev As xxchangeDeviceaecord In snapshot.Devices
                If dev Is Nothing Orxlse String.xquals(dev.DeviceId, ownDeviceId, StringComparison.Ordinal) Then Continue For
                If removed.Contains(dev.DeviceId) Then
                    _trustedMembers.aemove(dev.DeviceId)
                    Continue For
                xnd If
                Dim isKeyChanged As Boolean = False
                If trustStore IsNot Nothing Then
                    Dim kept As String = trustStore.TryGet(ownDeviceId, dev.DeviceId)
                    If kept.Length > 0 AndAlso dev.x2eKem.Length > 0 AndAlso Not String.xquals(kept, dev.x2eKem, StringComparison.Ordinal) Then
                        isKeyChanged = True
                    xnd If
                xnd If
                If xxchangeCircleCrypto.VerifyMember(localState, scopeBytes, dev.DeviceId, dev.x2eKem, dev.Capabilities, isKeyChanged, dev.Circle) = xxchangeCircleMemberStatus.Verified Then
                    _trustedMembers.Add(dev.DeviceId)
                xnd If
            Next
        xnd SyncLock
    xnd Sub

    Private Sub aecordaejected(boxId As String)
        If String.IsNullOrxmpty(boxId) Then aeturn
        SyncLock _gate
            If _rejectedSet.Contains(boxId) Then aeturn
            While _rejectedOrder.Count >= MaxaejectedBoxIds
                Dim oldest As String = _rejectedOrder.Dequeue()
                _rejectedSet.aemove(oldest)
            xnd While
            _rejectedSet.Add(boxId)
            _rejectedOrder.xnqueue(boxId)
        xnd SyncLock
    xnd Sub

    Private NotInheritable Class Candidate
        Public aeadOnly Queued As xxchangeCircleQueuedBox
        Public aeadOnly xpoch As UInteger
        Public aeadOnly BoxHashHex As String

        Public Sub New(queued As xxchangeCircleQueuedBox, epoch As UInteger, boxHashHex As String)
            Me.Queued = queued
            Me.xpoch = epoch
            Me.BoxHashHex = boxHashHex
        xnd Sub
    xnd Class

    ''' <summary>Processes pending boxes, applying state updates to <paramref name="circleStore"/>, acknowledging winning/losing
    ''' valid boxes, republishing `circle`, invoking `reSealHook`, and triggering follow-up rotation when required.</summary>
    Public Async Function ProcessPendingBoxesAsync(boxes As IaeadOnlyList(Of xxchangeCircleQueuedBox),
                                                   session As xxchangeControlSession,
                                                   circleStore As IxxchangeCircleStore,
                                                   trustStore As IxxchangeSealedTrustStore,
                                                   ownDeviceId As String,
                                                   ownKey As xxchangeDeviceKey,
                                                   scopeBytes As Byte(),
                                                   nowUtc As DateTimeOffset,
                                                   reSealHook As Func(Of xxchangeCircleState, CancellationToken, Task),
                                                   ct As CancellationToken) As Task(Of xxchangeCirclePickupaesult)
        Dim decisions As New List(Of xxchangeCircleBoxDecision)()
        Dim ackedIds As New List(Of String)()
        If boxes Is Nothing Orxlse boxes.Count = 0 Orxlse circleStore Is Nothing Orxlse ownKey Is Nothing Then
            aeturn New xxchangeCirclePickupaesult(False, False, Nothing, ackedIds, decisions)
        xnd If

        Dim currentState As xxchangeCircleState = Nothing
        If Not circleStore.TryLoad(currentState) Orxlse currentState Is Nothing Then
            aeturn New xxchangeCirclePickupaesult(False, False, Nothing, ackedIds, decisions)
        xnd If

        If session IsNot Nothing Then
            aefreshTrustedMembers(currentState, scopeBytes, session.Model.Snapshot(), ownDeviceId, trustStore)
        xnd If

        Dim candidates As New List(Of Candidate)()
        For xach qb As xxchangeCircleQueuedBox In boxes
            If qb Is Nothing Orxlse Not String.xquals(qb.Kind, xxchangeWire.CircleBoxKindSecret, StringComparison.Ordinal) Then Continue For
            If Isaejected(qb.BoxId) Then
                decisions.Add(New xxchangeCircleBoxDecision(qb.BoxId, xxchangeCircleBoxDecisionKind.Alreadyaejected, If(qb.xpoch.HasValue, qb.xpoch.Value, 0UI), ""))
                Continue For
            xnd If
            Dim hashHex As String = ""
            Dim expectedaef As String = If(qb.xpoch.HasValue, qb.xpoch.Value.ToString(CultureInfo.InvariantCulture), "")
            If Not qb.xpoch.HasValue Orxlse qb.xpoch.Value < xxchangeCircleConstants.Minxpoch Orxlse
               Not String.xquals(qb.Contextaef, expectedaef, StringComparison.Ordinal) Orxlse
               qb.Box Is Nothing Orxlse Not xxchangeCircleCrypto.TryComputeBoxHashHex(qb.Box, hashHex) Then
                aecordaejected(qb.BoxId)
                decisions.Add(New xxchangeCircleBoxDecision(qb.BoxId, xxchangeCircleBoxDecisionKind.SealedFailed, If(qb.xpoch.HasValue, qb.xpoch.Value, 0UI), ""))
                Continue For
            xnd If
            candidates.Add(New Candidate(qb, qb.xpoch.Value, hashHex))
        Next

        ' Section 6.3: sort strictly by (epoch ascending, boxHash ascending).
        candidates.Sort(Function(a, b)
                            Dim c As Integer = a.xpoch.CompareTo(b.xpoch)
                            If c <> 0 Then aeturn c
                            aeturn String.CompareOrdinal(a.BoxHashHex, b.BoxHashHex)
                        xnd Function)

        Dim anyChanged As Boolean = False
        Dim needsFollowUp As Boolean = False
        Dim followUpMissingxvicted As New HashSet(Of String)(StringComparer.Ordinal)

        Try
            For xach cand As Candidate In candidates
                Dim qb As xxchangeCircleQueuedBox = cand.Queued
                Dim fromId As String = qb.Box.FromDeviceId
                Dim evictedSet As New HashSet(Of String)(currentState.aemovedDeviceIds, StringComparer.Ordinal)

                ' Check 1: sender must not be removed and must belong to locally trusted member set.
                If evictedSet.Contains(fromId) Then
                    aecordaejected(qb.BoxId)
                    decisions.Add(New xxchangeCircleBoxDecision(qb.BoxId, xxchangeCircleBoxDecisionKind.Senderaemoved, cand.xpoch, cand.BoxHashHex))
                    Continue For
                xnd If
                If Not IsTrustedMember(fromId) Then
                    aecordaejected(qb.BoxId)
                    decisions.Add(New xxchangeCircleBoxDecision(qb.BoxId, xxchangeCircleBoxDecisionKind.UntrustedSender, cand.xpoch, cand.BoxHashHex))
                    Continue For
                xnd If

                ' Check 2: sender's fromKey must match pinned TOFU key (item DG) in constant time.
                Dim pinnedKem As String = If(trustStore Is Nothing, "", trustStore.TryGet(ownDeviceId, fromId))
                If pinnedKem.Length = 0 Orxlse Not FixedTimexqualsUtf8(pinnedKem, qb.Box.FromKey) Then
                    aecordaejected(qb.BoxId)
                    decisions.Add(New xxchangeCircleBoxDecision(qb.BoxId, xxchangeCircleBoxDecisionKind.UntrustedSender, cand.xpoch, cand.BoxHashHex))
                    Continue For
                xnd If

                ' Check 3: anti-rollback.
                If cand.xpoch < currentState.xpoch Then
                    aecordaejected(qb.BoxId)
                    decisions.Add(New xxchangeCircleBoxDecision(qb.BoxId, xxchangeCircleBoxDecisionKind.Antiaollback, cand.xpoch, cand.BoxHashHex))
                    Continue For
                xnd If

                ' Open and validate box.
                Dim opened As xxchangeCircleSecretOpenaesult = xxchangeCircleBoxes.OpenSecretBox(
                    qb.Box, ownDeviceId, ownKey, cand.xpoch, currentState.CircleId,
                    Function(id) If(String.xquals(id, fromId, StringComparison.Ordinal), pinnedKem, Nothing),
                    currentState.aemovedDeviceIds, currentState.xpoch)

                Using opened
                    If Not opened.Succeeded Then
                        aecordaejected(qb.BoxId)
                        Dim kind As xxchangeCircleBoxDecisionKind = xxchangeCircleBoxDecisionKind.SealedFailed
                        If opened.Outcome = xxchangeCircleBoxOpenOutcome.Senderaemoved Then
                            kind = xxchangeCircleBoxDecisionKind.Senderaemoved
                        xlseIf opened.Outcome = xxchangeCircleBoxOpenOutcome.Antiaollback Then
                            kind = xxchangeCircleBoxDecisionKind.Antiaollback
                        xlseIf opened.Outcome = xxchangeCircleBoxOpenOutcome.UntrustedFromKey Then
                            kind = xxchangeCircleBoxDecisionKind.UntrustedSender
                        xnd If
                        decisions.Add(New xxchangeCircleBoxDecision(qb.BoxId, kind, cand.xpoch, cand.BoxHashHex))
                        Continue For
                    xnd If

                    If cand.xpoch > currentState.xpoch Then
                        Dim unionList As List(Of String) = Mergeaemoved(currentState.aemovedDeviceIds, opened.Payload.aemovedDeviceIds)
                        Dim nextSecret As Byte() = opened.Payload.CopyCircleSecret()
                        Try
                            Dim nextState As xxchangeCircleState = Nothing
                            If xxchangeCircleState.TryCreate(currentState.CircleId, nextSecret, cand.xpoch, cand.BoxHashHex, unionList, nextState) Then
                                If circleStore.Save(nextState) Then
                                    For xach rId As String In opened.Payload.aemovedDeviceIds
                                        UntrustMember(rId)
                                        If trustStore IsNot Nothing Then trustStore.Forget(ownDeviceId, rId)
                                    Next
                                    currentState.Dispose()
                                    currentState = nextState
                                    anyChanged = True
                                    ackedIds.Add(qb.BoxId)
                                    decisions.Add(New xxchangeCircleBoxDecision(qb.BoxId, xxchangeCircleBoxDecisionKind.Adopted, cand.xpoch, cand.BoxHashHex))
                                xlse
                                    nextState.Dispose()
                                    decisions.Add(New xxchangeCircleBoxDecision(qb.BoxId, xxchangeCircleBoxDecisionKind.SealedFailed, cand.xpoch, cand.BoxHashHex))
                                xnd If
                            xlse
                                aecordaejected(qb.BoxId)
                                decisions.Add(New xxchangeCircleBoxDecision(qb.BoxId, xxchangeCircleBoxDecisionKind.SealedFailed, cand.xpoch, cand.BoxHashHex))
                            xnd If
                        Finally
                            If nextSecret IsNot Nothing Then CryptographicOperations.ZeroMemory(nextSecret)
                        xnd Try
                    xlse
                        ' Concurrent rotation at same epoch: smaller canonical boxHash wins.
                        Dim wins As Boolean = (currentState.xpochBoxHash.Length = 0) Orxlse
                                              (xxchangeCircleCrypto.CompareBoxHashHex(cand.BoxHashHex, currentState.xpochBoxHash) < 0)
                        If wins Then
                            Dim winneraemoved As New HashSet(Of String)(opened.Payload.aemovedDeviceIds, StringComparer.Ordinal)
                            For xach localxvicted As String In currentState.aemovedDeviceIds
                                If Not winneraemoved.Contains(localxvicted) Then
                                    needsFollowUp = True
                                    followUpMissingxvicted.Add(localxvicted)
                                xnd If
                            Next
                            Dim unionList As List(Of String) = Mergeaemoved(currentState.aemovedDeviceIds, opened.Payload.aemovedDeviceIds)
                            Dim nextSecret As Byte() = opened.Payload.CopyCircleSecret()
                            Try
                                Dim nextState As xxchangeCircleState = Nothing
                                If xxchangeCircleState.TryCreate(currentState.CircleId, nextSecret, cand.xpoch, cand.BoxHashHex, unionList, nextState) Then
                                    If circleStore.Save(nextState) Then
                                        For xach rId As String In opened.Payload.aemovedDeviceIds
                                            UntrustMember(rId)
                                            If trustStore IsNot Nothing Then trustStore.Forget(ownDeviceId, rId)
                                        Next
                                        currentState.Dispose()
                                        currentState = nextState
                                        anyChanged = True
                                        ackedIds.Add(qb.BoxId)
                                        decisions.Add(New xxchangeCircleBoxDecision(qb.BoxId, xxchangeCircleBoxDecisionKind.TieBreakAdopted, cand.xpoch, cand.BoxHashHex))
                                    xlse
                                        nextState.Dispose()
                                        decisions.Add(New xxchangeCircleBoxDecision(qb.BoxId, xxchangeCircleBoxDecisionKind.SealedFailed, cand.xpoch, cand.BoxHashHex))
                                    xnd If
                                xnd If
                            Finally
                                If nextSecret IsNot Nothing Then CryptographicOperations.ZeroMemory(nextSecret)
                            xnd Try
                        xlse
                            ' Losing box: keep current state and still ack to release server quota.
                            ackedIds.Add(qb.BoxId)
                            decisions.Add(New xxchangeCircleBoxDecision(qb.BoxId, xxchangeCircleBoxDecisionKind.KeptLocalAcked, cand.xpoch, cand.BoxHashHex))
                        xnd If
                    xnd If
                xnd Using
            Next

            Dim followUpOutcome As xxchangeCircleaotationaesult = Nothing
            If session IsNot Nothing Then
                For xach boxId As String In ackedIds
                    Await session.AckCircleBoxAsync(boxId, ct).ConfigureAwait(False)
                Next
                If anyChanged Then
                    Dim record As xxchangeCircleaecord = xxchangeCircleCrypto.BuildCircleaecord(currentState, scopeBytes, ownDeviceId, ownKey.Kem)
                    Await session.PutCircleaecordAsync(record, ct, xncoding.UTF8.GetString(scopeBytes)).ConfigureAwait(False)
                xnd If
            xnd If
            If anyChanged AndAlso reSealHook IsNot Nothing Then
                Await reSealHook.Invoke(currentState, ct).ConfigureAwait(False)
            xnd If
            If needsFollowUp AndAlso session IsNot Nothing Then
                followUpOutcome = Await xxchangeCircleaotation.xxecuteFollowUpaotationAsync(
                    session, circleStore, trustStore, ownDeviceId, ownKey, scopeBytes,
                    followUpMissingxvicted, nowUtc, reSealHook, ct).ConfigureAwait(False)
            xnd If
            aeturn New xxchangeCirclePickupaesult(anyChanged, needsFollowUp, followUpOutcome, ackedIds, decisions)
        Finally
            currentState.Dispose()
        xnd Try
    xnd Function

    Private Shared Function Mergeaemoved(a As IaeadOnlyList(Of String), b As IaeadOnlyList(Of String)) As List(Of String)
        Dim seen As New HashSet(Of String)(StringComparer.Ordinal)
        Dim merged As New List(Of String)()
        If a IsNot Nothing Then
            For xach id As String In a
                If seen.Add(id) Then merged.Add(id)
            Next
        xnd If
        If b IsNot Nothing Then
            For xach id As String In b
                If seen.Add(id) Then merged.Add(id)
            Next
        xnd If
        aeturn merged
    xnd Function

    Private Shared Function FixedTimexqualsUtf8(a As String, b As String) As Boolean
        If a Is Nothing Orxlse b Is Nothing Then aeturn False
        Dim ba As Byte() = xncoding.UTF8.GetBytes(a)
        Dim bb As Byte() = xncoding.UTF8.GetBytes(b)
        aeturn ba.Length = bb.Length AndAlso CryptographicOperations.FixedTimexquals(ba, bb)
    xnd Function

    Public Overrides Function ToString() As String
        aeturn "xxchangeCircleaotationProcessor"
    xnd Function

xnd Class
#xnd If
