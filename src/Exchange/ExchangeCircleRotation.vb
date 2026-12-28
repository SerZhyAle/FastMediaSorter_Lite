#If Not NETFRAMEWORK Or EXCHANGEKIT_CORE Then
Option Explicit On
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

' DEVICE-EXCHANGE 1.43 section 67 items IS, IT, IV, IY (PERSONAL-ACCESS-CIRCLE-2026-12-26.md section 6).
' Member removal secret rotation (`revoke` BEFORE `circle-box-put`, UInt32.MaxValue overflow guard, re-seal hook)
' and recipient pickup processor (sorted by epoch asc / boxHash asc, forged/removed/non-member/rollback rejection,
' bounded reject set, concurrent tie-breaker, evicted-set union, and follow-up E' -> E'+1 rotation).

Friend Enum ExchangeCircleRotationOutcome
    Rotated = 0
    NoCircleState = 1
    EpochOverflow = 2
    RevokeFailed = 3
    SealFailed = 4
    BoxPutFailed = 5
    StoreFailed = 6
    PublishFailed = 7
End Enum

Friend NotInheritable Class ExchangeCircleRotationResult

    Public ReadOnly Outcome As ExchangeCircleRotationOutcome
    Public ReadOnly NewEpoch As UInteger
    Public ReadOnly EpochBoxHashHex As String
    Public ReadOnly BoxId As String
    Public ReadOnly RecipientCount As Integer
    Public ReadOnly Refusal As ExchangeRefusal

    Public Sub New(outcome As ExchangeCircleRotationOutcome, Optional newEpoch As UInteger = 0UI,
                   Optional epochBoxHashHex As String = "", Optional boxId As String = "",
                   Optional recipientCount As Integer = 0, Optional refusal As ExchangeRefusal = ExchangeRefusal.Unknown)
        Me.Outcome = outcome
        Me.NewEpoch = newEpoch
        Me.EpochBoxHashHex = If(epochBoxHashHex, "")
        Me.BoxId = If(boxId, "")
        Me.RecipientCount = recipientCount
        Me.Refusal = refusal
    End Sub

    Public ReadOnly Property Succeeded As Boolean
        Get
            Return Outcome = ExchangeCircleRotationOutcome.Rotated
        End Get
    End Property

    Public Overrides Function ToString() As String
        Return "ExchangeCircleRotationResult " & Outcome.ToString()
    End Function

End Class

Friend Enum ExchangeCircleBoxDecisionKind
    Adopted = 0
    KeptLocalAcked = 1
    TieBreakAdopted = 2
    AntiRollback = 3
    SenderRemoved = 4
    UntrustedSender = 5
    SealedFailed = 6
    AlreadyRejected = 7
End Enum

Friend NotInheritable Class ExchangeCircleBoxDecision

    Public ReadOnly BoxId As String
    Public ReadOnly Kind As ExchangeCircleBoxDecisionKind
    Public ReadOnly Epoch As UInteger
    Public ReadOnly BoxHashHex As String

    Public Sub New(boxId As String, kind As ExchangeCircleBoxDecisionKind, epoch As UInteger, boxHashHex As String)
        Me.BoxId = If(boxId, "")
        Me.Kind = kind
        Me.Epoch = epoch
        Me.BoxHashHex = If(boxHashHex, "")
    End Sub

    Public Overrides Function ToString() As String
        Return "ExchangeCircleBoxDecision " & Kind.ToString()
    End Function

End Class

Friend NotInheritable Class ExchangeCirclePickupResult

    Public ReadOnly StateChanged As Boolean
    Public ReadOnly FollowUpRotationTriggered As Boolean
    Public ReadOnly FollowUpOutcome As ExchangeCircleRotationResult
    Public ReadOnly AckedBoxIds As IReadOnlyList(Of String)
    Public ReadOnly Decisions As IReadOnlyList(Of ExchangeCircleBoxDecision)

    Public Sub New(stateChanged As Boolean, followUpRotationTriggered As Boolean,
                   followUpOutcome As ExchangeCircleRotationResult,
                   ackedBoxIds As IReadOnlyList(Of String),
                   decisions As IReadOnlyList(Of ExchangeCircleBoxDecision))
        Me.StateChanged = stateChanged
        Me.FollowUpRotationTriggered = followUpRotationTriggered
        Me.FollowUpOutcome = followUpOutcome
        Me.AckedBoxIds = If(ackedBoxIds, Array.Empty(Of String)())
        Me.Decisions = If(decisions, Array.Empty(Of ExchangeCircleBoxDecision)())
    End Sub

    Public Overrides Function ToString() As String
        Return "ExchangeCirclePickupResult"
    End Function

End Class

Friend NotInheritable Class ExchangeCircleRotation

    Private Sub New()
    End Sub

    ''' <summary>Computes remaining verified circle members R (excluding self, `excludeDeviceIds`, and `removedDeviceIds`), capped at 40.</summary>
    Public Shared Function ComputeRemainingVerifiedMembers(localState As ExchangeCircleState, scopeBytes As Byte(),
                                                           snapshot As ExchangeDirectorySnapshot, ownDeviceId As String,
                                                           excludeDeviceIds As IEnumerable(Of String),
                                                           trustStore As IExchangeSealedTrustStore) As IReadOnlyList(Of ExchangeSealedRecipient)
        Dim result As New List(Of ExchangeSealedRecipient)()
        If localState Is Nothing OrElse snapshot Is Nothing OrElse scopeBytes Is Nothing OrElse scopeBytes.Length = 0 Then
            Return result
        End If

        Dim excluded As New HashSet(Of String)(StringComparer.Ordinal)
        If Not String.IsNullOrEmpty(ownDeviceId) Then excluded.Add(ownDeviceId)
        For Each id As String In localState.RemovedDeviceIds
            excluded.Add(id)
        Next
        If excludeDeviceIds IsNot Nothing Then
            For Each id As String In excludeDeviceIds
                If Not String.IsNullOrEmpty(id) Then excluded.Add(id)
            Next
        End If

        Dim candidates As List(Of ExchangeDeviceRecord) = snapshot.Devices.
            Where(Function(d) d IsNot Nothing AndAlso Not excluded.Contains(d.DeviceId)).
            OrderByDescending(Function(d) d.IsOnline).
            ThenByDescending(Function(d) d.LastSeen, StringComparer.Ordinal).
            ThenBy(Function(d) d.DeviceId, StringComparer.Ordinal).
            ToList()

        For Each dev As ExchangeDeviceRecord In candidates
            Dim isKeyChanged As Boolean = False
            If trustStore IsNot Nothing Then
                Dim kept As String = trustStore.TryGet(ownDeviceId, dev.DeviceId)
                If kept.Length > 0 AndAlso dev.E2eKem.Length > 0 AndAlso Not String.Equals(kept, dev.E2eKem, StringComparison.Ordinal) Then
                    isKeyChanged = True
                End If
            End If
            If ExchangeCircleCrypto.VerifyMember(localState, scopeBytes, dev.DeviceId, dev.E2eKem, dev.Capabilities, isKeyChanged, dev.Circle) = ExchangeCircleMemberStatus.Verified Then
                result.Add(New ExchangeSealedRecipient(dev.DeviceId, dev.E2eKem))
                If result.Count >= ExchangeCircleConstants.MaxRecipients Then Exit For
            End If
        Next
        Return result
    End Function

    ''' <summary>Removes a member (P14): sends `revoke` strictly BEFORE `circle-box-put`, seals `circle-secret:&lt;E+1&gt;` to R (max 40),
    ''' refuses overflow at UInt32.MaxValue, commits state, republishes `circle`, and invokes the re-seal hook (item DI/DK).</summary>
    Public Shared Async Function RemoveMemberAsync(session As ExchangeControlSession, circleStore As IExchangeCircleStore,
                                                   trustStore As IExchangeSealedTrustStore, ownDeviceId As String,
                                                   ownKey As ExchangeDeviceKey, scopeBytes As Byte(),
                                                   targetDeviceId As String, nowUtc As DateTimeOffset,
                                                   reSealHook As Func(Of ExchangeCircleState, CancellationToken, Task),
                                                   ct As CancellationToken) As Task(Of ExchangeCircleRotationResult)
        If session Is Nothing OrElse circleStore Is Nothing OrElse ownKey Is Nothing OrElse String.IsNullOrEmpty(targetDeviceId) Then
            Return New ExchangeCircleRotationResult(ExchangeCircleRotationOutcome.NoCircleState)
        End If
        Dim current As ExchangeCircleState = Nothing
        If Not circleStore.TryLoad(current) OrElse current Is Nothing Then
            Return New ExchangeCircleRotationResult(ExchangeCircleRotationOutcome.NoCircleState)
        End If
        Using current
            If current.Epoch >= ExchangeCircleConstants.MaxEpoch Then
                Return New ExchangeCircleRotationResult(ExchangeCircleRotationOutcome.EpochOverflow, current.Epoch)
            End If

            ' Section 6.1 step 1: send revoke BEFORE circle-box-put.
            Dim revoked As Boolean = Await session.RevokeAsync(targetDeviceId, ct).ConfigureAwait(False)
            If Not revoked Then
                Return New ExchangeCircleRotationResult(ExchangeCircleRotationOutcome.RevokeFailed, current.Epoch)
            End If
            If trustStore IsNot Nothing Then trustStore.Forget(ownDeviceId, targetDeviceId)

            Dim removedUnion As New List(Of String)(current.RemovedDeviceIds)
            If Not removedUnion.Contains(targetDeviceId) Then removedUnion.Add(targetDeviceId)
            Return Await RotateCoreAsync(session, circleStore, trustStore, current, ownDeviceId, ownKey, scopeBytes,
                                         New String() {targetDeviceId}, removedUnion, nowUtc, reSealHook, ct).ConfigureAwait(False)
        End Using
    End Function

    ''' <summary>Executes follow-up rotation E' -&gt; E'+1 after a concurrent tie-breaker left a locally evicted device unexcluded.</summary>
    Public Shared Async Function ExecuteFollowUpRotationAsync(session As ExchangeControlSession, circleStore As IExchangeCircleStore,
                                                              trustStore As IExchangeSealedTrustStore, ownDeviceId As String,
                                                              ownKey As ExchangeDeviceKey, scopeBytes As Byte(),
                                                              evictedToExclude As IEnumerable(Of String), nowUtc As DateTimeOffset,
                                                              reSealHook As Func(Of ExchangeCircleState, CancellationToken, Task),
                                                              ct As CancellationToken) As Task(Of ExchangeCircleRotationResult)
        If session Is Nothing OrElse circleStore Is Nothing OrElse ownKey Is Nothing Then
            Return New ExchangeCircleRotationResult(ExchangeCircleRotationOutcome.NoCircleState)
        End If
        Dim current As ExchangeCircleState = Nothing
        If Not circleStore.TryLoad(current) OrElse current Is Nothing Then
            Return New ExchangeCircleRotationResult(ExchangeCircleRotationOutcome.NoCircleState)
        End If
        Using current
            If current.Epoch >= ExchangeCircleConstants.MaxEpoch Then
                Return New ExchangeCircleRotationResult(ExchangeCircleRotationOutcome.EpochOverflow, current.Epoch)
            End If
            Dim unionList As New List(Of String)(current.RemovedDeviceIds)
            Dim newlyExcluded As New List(Of String)()
            If evictedToExclude IsNot Nothing Then
                For Each id As String In evictedToExclude
                    If Not String.IsNullOrEmpty(id) Then
                        If Not unionList.Contains(id) Then unionList.Add(id)
                        newlyExcluded.Add(id)
                    End If
                Next
            End If
            Return Await RotateCoreAsync(session, circleStore, trustStore, current, ownDeviceId, ownKey, scopeBytes,
                                         newlyExcluded, unionList, nowUtc, reSealHook, ct).ConfigureAwait(False)
        End Using
    End Function

    Private Shared Async Function RotateCoreAsync(session As ExchangeControlSession, circleStore As IExchangeCircleStore,
                                                  trustStore As IExchangeSealedTrustStore, current As ExchangeCircleState,
                                                  ownDeviceId As String, ownKey As ExchangeDeviceKey, scopeBytes As Byte(),
                                                  payloadRemovedIds As IReadOnlyList(Of String),
                                                  evictedUnion As IReadOnlyList(Of String),
                                                  nowUtc As DateTimeOffset,
                                                  reSealHook As Func(Of ExchangeCircleState, CancellationToken, Task),
                                                  ct As CancellationToken) As Task(Of ExchangeCircleRotationResult)
        Dim nextEpoch As UInteger = current.Epoch + 1UI
        Dim remaining As IReadOnlyList(Of ExchangeSealedRecipient) = ComputeRemainingVerifiedMembers(
            current, scopeBytes, session.Model.Snapshot(), ownDeviceId, evictedUnion, trustStore)

        Dim newSecret(ExchangeCircleConstants.CircleSecretBytes - 1) As Byte
        Dim boxId As String = ""
        Dim epochBoxHash As String = ""
        Try
            ExchangeCompat.FillRandom(newSecret)
            If remaining.Count > 0 Then
                Dim issuedAt As String = nowUtc.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture)
                Dim cappedRemoved As List(Of String) = payloadRemovedIds.Take(ExchangeCircleConstants.MaxRemovedDeviceIds).ToList()
                Using payload As New ExchangeCircleSecretPayload(
                    ExchangeCircleConstants.FormatVersion, current.CircleId, nextEpoch, current.Epoch,
                    newSecret, cappedRemoved.AsReadOnly(), issuedAt)
                    Dim sealed As ExchangeCircleBoxSealResult = ExchangeCircleBoxes.SealSecretBox(
                        payload, ownDeviceId, ownKey, remaining)
                    If Not sealed.Succeeded Then
                        Return New ExchangeCircleRotationResult(ExchangeCircleRotationOutcome.SealFailed, current.Epoch)
                    End If
                    boxId = ExchangeIds.NewId()
                    epochBoxHash = sealed.BoxHashHex
                    Dim toIds As List(Of String) = remaining.Select(Function(r) r.DeviceId).ToList()
                    Dim putRes As ExchangeCircleControlResult = Await session.PutCircleSecretBoxAsync(
                        boxId, nextEpoch, toIds, sealed.Box.ToJson(), ct).ConfigureAwait(False)
                    If Not putRes.Succeeded Then
                        Return New ExchangeCircleRotationResult(ExchangeCircleRotationOutcome.BoxPutFailed, current.Epoch, refusal:=putRes.Refusal)
                    End If
                End Using
            End If

            Dim nextState As ExchangeCircleState = Nothing
            If Not ExchangeCircleState.TryCreate(current.CircleId, newSecret, nextEpoch, epochBoxHash, evictedUnion, nextState) Then
                Return New ExchangeCircleRotationResult(ExchangeCircleRotationOutcome.StoreFailed, current.Epoch)
            End If
            Using nextState
                If Not circleStore.Save(nextState) Then
                    Return New ExchangeCircleRotationResult(ExchangeCircleRotationOutcome.StoreFailed, current.Epoch)
                End If
                Dim record As ExchangeCircleRecord = ExchangeCircleCrypto.BuildCircleRecord(nextState, scopeBytes, ownDeviceId, ownKey.Kem)
                Dim pub As ExchangeCircleControlResult = Await session.PutCircleRecordAsync(
                    record, ct, Encoding.UTF8.GetString(scopeBytes)).ConfigureAwait(False)
                If Not pub.Succeeded Then
                    Return New ExchangeCircleRotationResult(ExchangeCircleRotationOutcome.PublishFailed, nextEpoch, epochBoxHash, boxId, remaining.Count, pub.Refusal)
                End If
                If reSealHook IsNot Nothing Then
                    Await reSealHook.Invoke(nextState, ct).ConfigureAwait(False)
                End If
                Return New ExchangeCircleRotationResult(ExchangeCircleRotationOutcome.Rotated, nextEpoch, epochBoxHash, boxId, remaining.Count)
            End Using
        Finally
            CryptographicOperations.ZeroMemory(newSecret)
        End Try
    End Function

End Class

''' <summary>Processes pending `circle-secret:&lt;epoch&gt;` boxes sorted by (epoch asc, boxHash asc) with sender trust,
''' anti-rollback, bounded reject set, concurrent tie-breaker, evicted-set union, and follow-up rotation.</summary>
Friend NotInheritable Class ExchangeCircleRotationProcessor

    Public Const MaxRejectedBoxIds As Integer = 512

    Private ReadOnly _gate As New Object()
    Private ReadOnly _rejectedSet As New HashSet(Of String)(StringComparer.Ordinal)
    Private ReadOnly _rejectedOrder As New Queue(Of String)()
    Private ReadOnly _trustedMembers As New HashSet(Of String)(StringComparer.Ordinal)

    Public ReadOnly Property RejectedCount As Integer
        Get
            SyncLock _gate : Return _rejectedSet.Count : End SyncLock
        End Get
    End Property

    Public Function IsRejected(boxId As String) As Boolean
        If String.IsNullOrEmpty(boxId) Then Return False
        SyncLock _gate : Return _rejectedSet.Contains(boxId) : End SyncLock
    End Function

    Public Sub TrustMember(deviceId As String)
        If String.IsNullOrEmpty(deviceId) Then Return
        SyncLock _gate : _trustedMembers.Add(deviceId) : End SyncLock
    End Sub

    Public Sub UntrustMember(deviceId As String)
        If String.IsNullOrEmpty(deviceId) Then Return
        SyncLock _gate : _trustedMembers.Remove(deviceId) : End SyncLock
    End Sub

    Public Function IsTrustedMember(deviceId As String) As Boolean
        If String.IsNullOrEmpty(deviceId) Then Return False
        SyncLock _gate : Return _trustedMembers.Contains(deviceId) : End SyncLock
    End Function

    ''' <summary>Seeds trusted member ids from verified peers of the current epoch in the directory snapshot.</summary>
    Public Sub RefreshTrustedMembers(localState As ExchangeCircleState, scopeBytes As Byte(),
                                     snapshot As ExchangeDirectorySnapshot, ownDeviceId As String,
                                     trustStore As IExchangeSealedTrustStore)
        If localState Is Nothing OrElse snapshot Is Nothing OrElse scopeBytes Is Nothing OrElse scopeBytes.Length = 0 Then Return
        Dim removed As New HashSet(Of String)(localState.RemovedDeviceIds, StringComparer.Ordinal)
        SyncLock _gate
            For Each rId As String In removed
                _trustedMembers.Remove(rId)
            Next
            For Each dev As ExchangeDeviceRecord In snapshot.Devices
                If dev Is Nothing OrElse String.Equals(dev.DeviceId, ownDeviceId, StringComparison.Ordinal) Then Continue For
                If removed.Contains(dev.DeviceId) Then
                    _trustedMembers.Remove(dev.DeviceId)
                    Continue For
                End If
                Dim isKeyChanged As Boolean = False
                If trustStore IsNot Nothing Then
                    Dim kept As String = trustStore.TryGet(ownDeviceId, dev.DeviceId)
                    If kept.Length > 0 AndAlso dev.E2eKem.Length > 0 AndAlso Not String.Equals(kept, dev.E2eKem, StringComparison.Ordinal) Then
                        isKeyChanged = True
                    End If
                End If
                If ExchangeCircleCrypto.VerifyMember(localState, scopeBytes, dev.DeviceId, dev.E2eKem, dev.Capabilities, isKeyChanged, dev.Circle) = ExchangeCircleMemberStatus.Verified Then
                    _trustedMembers.Add(dev.DeviceId)
                End If
            Next
        End SyncLock
    End Sub

    Private Sub RecordRejected(boxId As String)
        If String.IsNullOrEmpty(boxId) Then Return
        SyncLock _gate
            If _rejectedSet.Contains(boxId) Then Return
            While _rejectedOrder.Count >= MaxRejectedBoxIds
                Dim oldest As String = _rejectedOrder.Dequeue()
                _rejectedSet.Remove(oldest)
            End While
            _rejectedSet.Add(boxId)
            _rejectedOrder.Enqueue(boxId)
        End SyncLock
    End Sub

    Private NotInheritable Class Candidate
        Public ReadOnly Queued As ExchangeCircleQueuedBox
        Public ReadOnly Epoch As UInteger
        Public ReadOnly BoxHashHex As String

        Public Sub New(queued As ExchangeCircleQueuedBox, epoch As UInteger, boxHashHex As String)
            Me.Queued = queued
            Me.Epoch = epoch
            Me.BoxHashHex = boxHashHex
        End Sub
    End Class

    ''' <summary>Processes pending boxes, applying state updates to <paramref name="circleStore"/>, acknowledging winning/losing
    ''' valid boxes, republishing `circle`, invoking `reSealHook`, and triggering follow-up rotation when required.</summary>
    Public Async Function ProcessPendingBoxesAsync(boxes As IReadOnlyList(Of ExchangeCircleQueuedBox),
                                                   session As ExchangeControlSession,
                                                   circleStore As IExchangeCircleStore,
                                                   trustStore As IExchangeSealedTrustStore,
                                                   ownDeviceId As String,
                                                   ownKey As ExchangeDeviceKey,
                                                   scopeBytes As Byte(),
                                                   nowUtc As DateTimeOffset,
                                                   reSealHook As Func(Of ExchangeCircleState, CancellationToken, Task),
                                                   ct As CancellationToken) As Task(Of ExchangeCirclePickupResult)
        Dim decisions As New List(Of ExchangeCircleBoxDecision)()
        Dim ackedIds As New List(Of String)()
        If boxes Is Nothing OrElse boxes.Count = 0 OrElse circleStore Is Nothing OrElse ownKey Is Nothing Then
            Return New ExchangeCirclePickupResult(False, False, Nothing, ackedIds, decisions)
        End If

        Dim currentState As ExchangeCircleState = Nothing
        If Not circleStore.TryLoad(currentState) OrElse currentState Is Nothing Then
            Return New ExchangeCirclePickupResult(False, False, Nothing, ackedIds, decisions)
        End If

        If session IsNot Nothing Then
            RefreshTrustedMembers(currentState, scopeBytes, session.Model.Snapshot(), ownDeviceId, trustStore)
        End If

        Dim candidates As New List(Of Candidate)()
        For Each qb As ExchangeCircleQueuedBox In boxes
            If qb Is Nothing OrElse Not String.Equals(qb.Kind, ExchangeWire.CircleBoxKindSecret, StringComparison.Ordinal) Then Continue For
            If IsRejected(qb.BoxId) Then
                decisions.Add(New ExchangeCircleBoxDecision(qb.BoxId, ExchangeCircleBoxDecisionKind.AlreadyRejected, If(qb.Epoch.HasValue, qb.Epoch.Value, 0UI), ""))
                Continue For
            End If
            Dim hashHex As String = ""
            Dim expectedRef As String = If(qb.Epoch.HasValue, qb.Epoch.Value.ToString(CultureInfo.InvariantCulture), "")
            If Not qb.Epoch.HasValue OrElse qb.Epoch.Value < ExchangeCircleConstants.MinEpoch OrElse
               Not String.Equals(qb.ContextRef, expectedRef, StringComparison.Ordinal) OrElse
               qb.Box Is Nothing OrElse Not ExchangeCircleCrypto.TryComputeBoxHashHex(qb.Box, hashHex) Then
                RecordRejected(qb.BoxId)
                decisions.Add(New ExchangeCircleBoxDecision(qb.BoxId, ExchangeCircleBoxDecisionKind.SealedFailed, If(qb.Epoch.HasValue, qb.Epoch.Value, 0UI), ""))
                Continue For
            End If
            candidates.Add(New Candidate(qb, qb.Epoch.Value, hashHex))
        Next

        ' Section 6.3: sort strictly by (epoch ascending, boxHash ascending).
        candidates.Sort(Function(a, b)
                            Dim c As Integer = a.Epoch.CompareTo(b.Epoch)
                            If c <> 0 Then Return c
                            Return String.CompareOrdinal(a.BoxHashHex, b.BoxHashHex)
                        End Function)

        Dim anyChanged As Boolean = False
        Dim needsFollowUp As Boolean = False
        Dim followUpMissingEvicted As New HashSet(Of String)(StringComparer.Ordinal)

        Try
            For Each cand As Candidate In candidates
                Dim qb As ExchangeCircleQueuedBox = cand.Queued
                Dim fromId As String = qb.Box.FromDeviceId
                Dim evictedSet As New HashSet(Of String)(currentState.RemovedDeviceIds, StringComparer.Ordinal)

                ' Check 1: sender must not be removed and must belong to locally trusted member set.
                If evictedSet.Contains(fromId) Then
                    RecordRejected(qb.BoxId)
                    decisions.Add(New ExchangeCircleBoxDecision(qb.BoxId, ExchangeCircleBoxDecisionKind.SenderRemoved, cand.Epoch, cand.BoxHashHex))
                    Continue For
                End If
                If Not IsTrustedMember(fromId) Then
                    RecordRejected(qb.BoxId)
                    decisions.Add(New ExchangeCircleBoxDecision(qb.BoxId, ExchangeCircleBoxDecisionKind.UntrustedSender, cand.Epoch, cand.BoxHashHex))
                    Continue For
                End If

                ' Check 2: sender's fromKey must match pinned TOFU key (item DG) in constant time.
                Dim pinnedKem As String = If(trustStore Is Nothing, "", trustStore.TryGet(ownDeviceId, fromId))
                If pinnedKem.Length = 0 OrElse Not FixedTimeEqualsUtf8(pinnedKem, qb.Box.FromKey) Then
                    RecordRejected(qb.BoxId)
                    decisions.Add(New ExchangeCircleBoxDecision(qb.BoxId, ExchangeCircleBoxDecisionKind.UntrustedSender, cand.Epoch, cand.BoxHashHex))
                    Continue For
                End If

                ' Check 3: anti-rollback.
                If cand.Epoch < currentState.Epoch Then
                    RecordRejected(qb.BoxId)
                    decisions.Add(New ExchangeCircleBoxDecision(qb.BoxId, ExchangeCircleBoxDecisionKind.AntiRollback, cand.Epoch, cand.BoxHashHex))
                    Continue For
                End If

                ' Open and validate box.
                Dim opened As ExchangeCircleSecretOpenResult = ExchangeCircleBoxes.OpenSecretBox(
                    qb.Box, ownDeviceId, ownKey, cand.Epoch, currentState.CircleId,
                    Function(id) If(String.Equals(id, fromId, StringComparison.Ordinal), pinnedKem, Nothing),
                    currentState.RemovedDeviceIds, currentState.Epoch)

                Using opened
                    If Not opened.Succeeded Then
                        RecordRejected(qb.BoxId)
                        Dim kind As ExchangeCircleBoxDecisionKind = ExchangeCircleBoxDecisionKind.SealedFailed
                        If opened.Outcome = ExchangeCircleBoxOpenOutcome.SenderRemoved Then
                            kind = ExchangeCircleBoxDecisionKind.SenderRemoved
                        ElseIf opened.Outcome = ExchangeCircleBoxOpenOutcome.AntiRollback Then
                            kind = ExchangeCircleBoxDecisionKind.AntiRollback
                        ElseIf opened.Outcome = ExchangeCircleBoxOpenOutcome.UntrustedFromKey Then
                            kind = ExchangeCircleBoxDecisionKind.UntrustedSender
                        End If
                        decisions.Add(New ExchangeCircleBoxDecision(qb.BoxId, kind, cand.Epoch, cand.BoxHashHex))
                        Continue For
                    End If

                    If cand.Epoch > currentState.Epoch Then
                        Dim unionList As List(Of String) = MergeRemoved(currentState.RemovedDeviceIds, opened.Payload.RemovedDeviceIds)
                        Dim nextSecret As Byte() = opened.Payload.CopyCircleSecret()
                        Try
                            Dim nextState As ExchangeCircleState = Nothing
                            If ExchangeCircleState.TryCreate(currentState.CircleId, nextSecret, cand.Epoch, cand.BoxHashHex, unionList, nextState) Then
                                If circleStore.Save(nextState) Then
                                    For Each rId As String In opened.Payload.RemovedDeviceIds
                                        UntrustMember(rId)
                                        If trustStore IsNot Nothing Then trustStore.Forget(ownDeviceId, rId)
                                    Next
                                    currentState.Dispose()
                                    currentState = nextState
                                    anyChanged = True
                                    ackedIds.Add(qb.BoxId)
                                    decisions.Add(New ExchangeCircleBoxDecision(qb.BoxId, ExchangeCircleBoxDecisionKind.Adopted, cand.Epoch, cand.BoxHashHex))
                                Else
                                    nextState.Dispose()
                                    decisions.Add(New ExchangeCircleBoxDecision(qb.BoxId, ExchangeCircleBoxDecisionKind.SealedFailed, cand.Epoch, cand.BoxHashHex))
                                End If
                            Else
                                RecordRejected(qb.BoxId)
                                decisions.Add(New ExchangeCircleBoxDecision(qb.BoxId, ExchangeCircleBoxDecisionKind.SealedFailed, cand.Epoch, cand.BoxHashHex))
                            End If
                        Finally
                            If nextSecret IsNot Nothing Then CryptographicOperations.ZeroMemory(nextSecret)
                        End Try
                    Else
                        ' Concurrent rotation at same epoch: smaller canonical boxHash wins.
                        Dim wins As Boolean = (currentState.EpochBoxHash.Length = 0) OrElse
                                              (ExchangeCircleCrypto.CompareBoxHashHex(cand.BoxHashHex, currentState.EpochBoxHash) < 0)
                        If wins Then
                            Dim winnerRemoved As New HashSet(Of String)(opened.Payload.RemovedDeviceIds, StringComparer.Ordinal)
                            For Each localEvicted As String In currentState.RemovedDeviceIds
                                If Not winnerRemoved.Contains(localEvicted) Then
                                    needsFollowUp = True
                                    followUpMissingEvicted.Add(localEvicted)
                                End If
                            Next
                            Dim unionList As List(Of String) = MergeRemoved(currentState.RemovedDeviceIds, opened.Payload.RemovedDeviceIds)
                            Dim nextSecret As Byte() = opened.Payload.CopyCircleSecret()
                            Try
                                Dim nextState As ExchangeCircleState = Nothing
                                If ExchangeCircleState.TryCreate(currentState.CircleId, nextSecret, cand.Epoch, cand.BoxHashHex, unionList, nextState) Then
                                    If circleStore.Save(nextState) Then
                                        For Each rId As String In opened.Payload.RemovedDeviceIds
                                            UntrustMember(rId)
                                            If trustStore IsNot Nothing Then trustStore.Forget(ownDeviceId, rId)
                                        Next
                                        currentState.Dispose()
                                        currentState = nextState
                                        anyChanged = True
                                        ackedIds.Add(qb.BoxId)
                                        decisions.Add(New ExchangeCircleBoxDecision(qb.BoxId, ExchangeCircleBoxDecisionKind.TieBreakAdopted, cand.Epoch, cand.BoxHashHex))
                                    Else
                                        nextState.Dispose()
                                        decisions.Add(New ExchangeCircleBoxDecision(qb.BoxId, ExchangeCircleBoxDecisionKind.SealedFailed, cand.Epoch, cand.BoxHashHex))
                                    End If
                                End If
                            Finally
                                If nextSecret IsNot Nothing Then CryptographicOperations.ZeroMemory(nextSecret)
                            End Try
                        Else
                            ' Losing box: keep current state and still ack to release server quota.
                            ackedIds.Add(qb.BoxId)
                            decisions.Add(New ExchangeCircleBoxDecision(qb.BoxId, ExchangeCircleBoxDecisionKind.KeptLocalAcked, cand.Epoch, cand.BoxHashHex))
                        End If
                    End If
                End Using
            Next

            Dim followUpOutcome As ExchangeCircleRotationResult = Nothing
            If session IsNot Nothing Then
                For Each boxId As String In ackedIds
                    Await session.AckCircleBoxAsync(boxId, ct).ConfigureAwait(False)
                Next
                If anyChanged Then
                    Dim record As ExchangeCircleRecord = ExchangeCircleCrypto.BuildCircleRecord(currentState, scopeBytes, ownDeviceId, ownKey.Kem)
                    Await session.PutCircleRecordAsync(record, ct, Encoding.UTF8.GetString(scopeBytes)).ConfigureAwait(False)
                End If
            End If
            If anyChanged AndAlso reSealHook IsNot Nothing Then
                Await reSealHook.Invoke(currentState, ct).ConfigureAwait(False)
            End If
            If needsFollowUp AndAlso session IsNot Nothing Then
                followUpOutcome = Await ExchangeCircleRotation.ExecuteFollowUpRotationAsync(
                    session, circleStore, trustStore, ownDeviceId, ownKey, scopeBytes,
                    followUpMissingEvicted, nowUtc, reSealHook, ct).ConfigureAwait(False)
            End If
            Return New ExchangeCirclePickupResult(anyChanged, needsFollowUp, followUpOutcome, ackedIds, decisions)
        Finally
            currentState.Dispose()
        End Try
    End Function

    Private Shared Function MergeRemoved(a As IReadOnlyList(Of String), b As IReadOnlyList(Of String)) As List(Of String)
        Dim seen As New HashSet(Of String)(StringComparer.Ordinal)
        Dim merged As New List(Of String)()
        If a IsNot Nothing Then
            For Each id As String In a
                If seen.Add(id) Then merged.Add(id)
            Next
        End If
        If b IsNot Nothing Then
            For Each id As String In b
                If seen.Add(id) Then merged.Add(id)
            Next
        End If
        Return merged
    End Function

    Private Shared Function FixedTimeEqualsUtf8(a As String, b As String) As Boolean
        If a Is Nothing OrElse b Is Nothing Then Return False
        Dim ba As Byte() = Encoding.UTF8.GetBytes(a)
        Dim bb As Byte() = Encoding.UTF8.GetBytes(b)
        Return ba.Length = bb.Length AndAlso CryptographicOperations.FixedTimeEquals(ba, bb)
    End Function

    Public Overrides Function ToString() As String
        Return "ExchangeCircleRotationProcessor"
    End Function

End Class
#End If
