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
    RevokedWithoutRotation = 8
    SkippedBehind = 9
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
            Return Outcome = ExchangeCircleRotationOutcome.Rotated OrElse Outcome = ExchangeCircleRotationOutcome.RevokedWithoutRotation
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
    KeyChanged = 8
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
    Public ReadOnly HasRetryableUntrustedSender As Boolean

    Public Sub New(stateChanged As Boolean, followUpRotationTriggered As Boolean,
                   followUpOutcome As ExchangeCircleRotationResult,
                   ackedBoxIds As IReadOnlyList(Of String),
                   decisions As IReadOnlyList(Of ExchangeCircleBoxDecision),
                   Optional hasRetryableUntrustedSender As Boolean = False)
        Me.StateChanged = stateChanged
        Me.FollowUpRotationTriggered = followUpRotationTriggered
        Me.FollowUpOutcome = followUpOutcome
        Me.AckedBoxIds = If(ackedBoxIds, Array.Empty(Of String)())
        Me.Decisions = If(decisions, Array.Empty(Of ExchangeCircleBoxDecision)())
        Me.HasRetryableUntrustedSender = hasRetryableUntrustedSender
    End Sub

    Public Overrides Function ToString() As String
        Return "ExchangeCirclePickupResult"
    End Function

End Class

Friend Enum ExchangeCircleHealOutcome
    NotInRemovedList = 0
    PendingEviction = 1
    InvalidCapabilities = 2
    InvalidKemKey = 3
    KeyChanged = 4
    MissingCircle = 5
    CircleVersionMismatch = 6
    CircleIdMismatch = 7
    EpochNotLocal = 8
    InvalidTag = 9
    Healed = 10
End Enum

Friend NotInheritable Class ExchangeCircleRotation

    Private Sub New()
    End Sub

    ''' <summary>Pure evaluation of strict-localEpoch tag-verified directory healing (DEVICE-EXCHANGE 1.63 item KD, C22/R55).
    ''' Never mutates <paramref name="trustStore"/> or <paramref name="localState"/> and never accepts prevEpoch.</summary>
    Public Shared Function EvaluateDirectoryHeal(localState As ExchangeCircleState, scopeBytes As Byte(),
                                                 peer As ExchangeDeviceRecord, ownDeviceId As String,
                                                 trustStore As IExchangeSealedTrustStore) As ExchangeCircleHealOutcome
        If localState Is Nothing OrElse peer Is Nothing OrElse String.IsNullOrEmpty(peer.DeviceId) Then
            Return ExchangeCircleHealOutcome.NotInRemovedList
        End If
        If String.Equals(peer.DeviceId, ownDeviceId, StringComparison.Ordinal) Then
            Return ExchangeCircleHealOutcome.NotInRemovedList
        End If
        Dim inRemoved As Boolean = False
        For Each id As String In localState.RemovedDeviceIds
            If String.Equals(id, peer.DeviceId, StringComparison.Ordinal) Then
                inRemoved = True
                Exit For
            End If
        Next
        If Not inRemoved Then Return ExchangeCircleHealOutcome.NotInRemovedList

        If localState.PendingEvictionDeviceIds IsNot Nothing Then
            For Each id As String In localState.PendingEvictionDeviceIds
                If String.Equals(id, peer.DeviceId, StringComparison.Ordinal) Then
                    Return ExchangeCircleHealOutcome.PendingEviction
                End If
            Next
        End If

        Dim kept As String = If(trustStore IsNot Nothing, trustStore.TryGet(ownDeviceId, peer.DeviceId), "")
        Dim isKeyChanged As Boolean = kept.Length > 0 AndAlso peer.E2eKem.Length > 0 AndAlso
                                      Not String.Equals(kept, peer.E2eKem, StringComparison.Ordinal)

        Dim status As ExchangeCircleMemberStatus = ExchangeCircleCrypto.VerifyMember(
            localState, scopeBytes, peer.DeviceId, peer.E2eKem, peer.Capabilities, isKeyChanged, peer.Circle)
        Select Case status
            Case ExchangeCircleMemberStatus.Verified
                Return ExchangeCircleHealOutcome.Healed
            Case ExchangeCircleMemberStatus.MissingE2eCapability, ExchangeCircleMemberStatus.MissingCircleCapability
                Return ExchangeCircleHealOutcome.InvalidCapabilities
            Case ExchangeCircleMemberStatus.InvalidKem
                Return ExchangeCircleHealOutcome.InvalidKemKey
            Case ExchangeCircleMemberStatus.KeyChanged
                Return ExchangeCircleHealOutcome.KeyChanged
            Case ExchangeCircleMemberStatus.MissingCircleRecord
                Return ExchangeCircleHealOutcome.MissingCircle
            Case ExchangeCircleMemberStatus.UnsupportedVersion
                Return ExchangeCircleHealOutcome.CircleVersionMismatch
            Case ExchangeCircleMemberStatus.CircleIdMismatch
                Return ExchangeCircleHealOutcome.CircleIdMismatch
            Case ExchangeCircleMemberStatus.EpochMismatch
                Return ExchangeCircleHealOutcome.EpochNotLocal
            Case Else
                Return ExchangeCircleHealOutcome.InvalidTag
        End Select
    End Function

    ''' <summary>Computes remaining trusted circle members R (verified at current epoch OR present in persisted TrustedMemberIds
    ''' with a valid non-key-changed key and e2e-v1/circle-v1 capabilities; excluding self, `excludeDeviceIds`, and `removedDeviceIds`), capped at 40.</summary>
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

        Dim persistedTrusted As New HashSet(Of String)(StringComparer.Ordinal)
        If localState.TrustedMemberIds IsNot Nothing Then
            For Each id As String In localState.TrustedMemberIds
                If Not String.IsNullOrEmpty(id) AndAlso Not excluded.Contains(id) Then
                    persistedTrusted.Add(id)
                End If
            Next
        End If

        Dim candidates As List(Of ExchangeDeviceRecord) = snapshot.Devices.
            Where(Function(d) d IsNot Nothing AndAlso Not excluded.Contains(d.DeviceId)).
            OrderByDescending(Function(d) d.IsOnline).
            ThenByDescending(Function(d) d.LastSeen, StringComparer.Ordinal).
            ThenBy(Function(d) d.DeviceId, StringComparer.Ordinal).
            ToList()

        For Each dev As ExchangeDeviceRecord In candidates
            Dim kept As String = If(trustStore IsNot Nothing, trustStore.TryGet(ownDeviceId, dev.DeviceId), "")
            Dim isKeyChanged As Boolean = kept.Length > 0 AndAlso dev.E2eKem.Length > 0 AndAlso Not String.Equals(kept, dev.E2eKem, StringComparison.Ordinal)
            If isKeyChanged Then Continue For

            If ExchangeCircleCrypto.VerifyMember(localState, scopeBytes, dev.DeviceId, dev.E2eKem, dev.Capabilities, False, dev.Circle) = ExchangeCircleMemberStatus.Verified Then
                result.Add(New ExchangeSealedRecipient(dev.DeviceId, If(kept.Length > 0, kept, dev.E2eKem)))
                If result.Count >= ExchangeCircleConstants.MaxRecipients Then Exit For
            ElseIf persistedTrusted.Contains(dev.DeviceId) AndAlso
                   HasCapability(dev.Capabilities, ExchangeCircleConstants.CapabilityE2e) AndAlso
                   HasCapability(dev.Capabilities, ExchangeCircleConstants.CapabilityCircle) Then
                Dim kemToUse As String = If(kept.Length > 0, kept, dev.E2eKem)
                Dim kemRaw As Byte() = Nothing
                If ExchangeDeviceKey.TryParseKem(kemToUse, kemRaw) Then
                    result.Add(New ExchangeSealedRecipient(dev.DeviceId, kemToUse))
                    If result.Count >= ExchangeCircleConstants.MaxRecipients Then Exit For
                End If
            End If
        Next
        Return result
    End Function

    Private Shared Function HasCapability(capabilities As IReadOnlyList(Of String), target As String) As Boolean
        If capabilities Is Nothing Then Return False
        For Each c As String In capabilities
            If String.Equals(c, target, StringComparison.Ordinal) Then Return True
        Next
        Return False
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
            Dim snapBefore As ExchangeDirectorySnapshot = If(session.Model.HasSnapshot, session.Model.Snapshot(), Nothing)
            Dim isBehindBefore As Boolean = ExchangeCircleLocalRepair.CheckFallenOut(
                current, scopeBytes, snapBefore, ownDeviceId, trustStore).IsFallenOut
            If Not isBehindBefore AndAlso current.Epoch >= ExchangeCircleConstants.MaxEpoch Then
                Return New ExchangeCircleRotationResult(ExchangeCircleRotationOutcome.EpochOverflow, current.Epoch)
            End If

            ' Section 6.1 step 1: send revoke BEFORE circle-box-put.
            Dim revoked As Boolean = Await session.RevokeAsync(targetDeviceId, ct).ConfigureAwait(False)
            If Not revoked Then
                Return New ExchangeCircleRotationResult(ExchangeCircleRotationOutcome.RevokeFailed, current.Epoch)
            End If
            If trustStore IsNot Nothing Then trustStore.Forget(ownDeviceId, targetDeviceId)

            Dim snapAfter As ExchangeDirectorySnapshot = If(session.Model.HasSnapshot, session.Model.Snapshot(), Nothing)
            Dim isBehindAfter As Boolean = ExchangeCircleLocalRepair.CheckFallenOut(
                current, scopeBytes, snapAfter, ownDeviceId, trustStore).IsFallenOut
            If isBehindBefore OrElse isBehindAfter Then
                Return New ExchangeCircleRotationResult(ExchangeCircleRotationOutcome.RevokedWithoutRotation, current.Epoch)
            End If

            Dim removedUnion As New List(Of String)(current.RemovedDeviceIds)
            If Not removedUnion.Contains(targetDeviceId) Then removedUnion.Add(targetDeviceId)
            Return Await RotateCoreAsync(session, circleStore, trustStore, current, ownDeviceId, ownKey, scopeBytes,
                                         New String() {targetDeviceId}, removedUnion, nowUtc, reSealHook, ct).ConfigureAwait(False)
        End Using
    End Function

    ''' <summary>Revokes a batch of devices and performs at most one circle rotation if any revoked device was a circle member.</summary>
    Public Shared Async Function RemoveMembersBatchAsync(session As ExchangeControlSession, circleStore As IExchangeCircleStore,
                                                         trustStore As IExchangeSealedTrustStore, ownDeviceId As String,
                                                         ownKey As ExchangeDeviceKey, scopeBytes As Byte(),
                                                         targetDeviceIds As IReadOnlyList(Of String), nowUtc As DateTimeOffset,
                                                         reSealHook As Func(Of ExchangeCircleState, CancellationToken, Task),
                                                         ct As CancellationToken) As Task(Of Integer)
        If session Is Nothing OrElse targetDeviceIds Is Nothing OrElse targetDeviceIds.Count = 0 Then Return 0
        Dim targets As New List(Of String)()
        Dim seen As New HashSet(Of String)(StringComparer.Ordinal)
        For Each id As String In targetDeviceIds
            If Not String.IsNullOrEmpty(id) AndAlso
               Not String.Equals(id, ownDeviceId, StringComparison.Ordinal) AndAlso
               seen.Add(id) Then
                targets.Add(id)
            End If
        Next
        If targets.Count = 0 Then Return 0

        Dim current As ExchangeCircleState = Nothing
        If circleStore IsNot Nothing Then circleStore.TryLoad(current)
        Try
            Dim snap As ExchangeDirectorySnapshot = If(session.Model.HasSnapshot, session.Model.Snapshot(), Nothing)
            Dim circleRecordIds As New HashSet(Of String)(StringComparer.Ordinal)
            If snap IsNot Nothing AndAlso snap.Devices IsNot Nothing Then
                For Each dev As ExchangeDeviceRecord In snap.Devices
                    If dev IsNot Nothing AndAlso dev.Circle IsNot Nothing AndAlso Not String.IsNullOrEmpty(dev.DeviceId) Then
                        circleRecordIds.Add(dev.DeviceId)
                    End If
                Next
            End If
            Dim trustedIds As New HashSet(Of String)(StringComparer.Ordinal)
            If current IsNot Nothing AndAlso current.TrustedMemberIds IsNot Nothing Then
                For Each tid As String In current.TrustedMemberIds
                    If Not String.IsNullOrEmpty(tid) Then trustedIds.Add(tid)
                Next
            End If

            Dim isBehindBefore As Boolean = current IsNot Nothing AndAlso
                                              scopeBytes IsNot Nothing AndAlso scopeBytes.Length > 0 AndAlso
                                              ExchangeCircleLocalRepair.CheckFallenOut(current, scopeBytes, snap, ownDeviceId, trustStore).IsFallenOut

            Dim revokedIds As New List(Of String)()
            Dim anyCircleMember As Boolean = False
            For Each targetId As String In targets
                Dim ok As Boolean = Await session.RevokeAsync(targetId, ct).ConfigureAwait(False)
                If Not ok Then Continue For
                revokedIds.Add(targetId)
                If trustStore IsNot Nothing Then trustStore.Forget(ownDeviceId, targetId)
                If trustedIds.Contains(targetId) OrElse circleRecordIds.Contains(targetId) Then
                    anyCircleMember = True
                End If
            Next

            Dim snapAfter As ExchangeDirectorySnapshot = If(session.Model.HasSnapshot, session.Model.Snapshot(), Nothing)
            Dim isBehindAfter As Boolean = current IsNot Nothing AndAlso
                                             scopeBytes IsNot Nothing AndAlso scopeBytes.Length > 0 AndAlso
                                             ExchangeCircleLocalRepair.CheckFallenOut(current, scopeBytes, snapAfter, ownDeviceId, trustStore).IsFallenOut

            If revokedIds.Count > 0 AndAlso current IsNot Nothing AndAlso anyCircleMember AndAlso
               Not isBehindBefore AndAlso Not isBehindAfter AndAlso
               session.OffersCircle() AndAlso ownKey IsNot Nothing AndAlso
               scopeBytes IsNot Nothing AndAlso scopeBytes.Length > 0 AndAlso
               current.Epoch < ExchangeCircleConstants.MaxEpoch Then
                Dim removedUnion As New List(Of String)(current.RemovedDeviceIds)
                For Each rid As String In revokedIds
                    If Not removedUnion.Contains(rid) Then removedUnion.Add(rid)
                Next
                Await RotateCoreAsync(session, circleStore, trustStore, current, ownDeviceId, ownKey, scopeBytes,
                                      revokedIds, removedUnion, nowUtc, reSealHook, ct).ConfigureAwait(False)
            End If
            Return revokedIds.Count
        Finally
            current?.Dispose()
        End Try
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
            Dim snap As ExchangeDirectorySnapshot = If(session.Model.HasSnapshot, session.Model.Snapshot(), Nothing)
            If ExchangeCircleLocalRepair.CheckFallenOut(current, scopeBytes, snap, ownDeviceId, trustStore).IsFallenOut Then
                Return New ExchangeCircleRotationResult(ExchangeCircleRotationOutcome.SkippedBehind, current.Epoch)
            End If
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
        Dim snap As ExchangeDirectorySnapshot = session.Model.Snapshot()
        Dim evictedSet As New HashSet(Of String)(evictedUnion, StringComparer.Ordinal)
        Dim keyChangedSet As New HashSet(Of String)(StringComparer.Ordinal)
        Dim verifiedNow As New List(Of String)()
        If snap IsNot Nothing AndAlso scopeBytes IsNot Nothing AndAlso scopeBytes.Length > 0 Then
            For Each dev As ExchangeDeviceRecord In snap.Devices
                If dev Is Nothing OrElse String.Equals(dev.DeviceId, ownDeviceId, StringComparison.Ordinal) Then Continue For
                If evictedSet.Contains(dev.DeviceId) Then Continue For
                Dim kept As String = If(trustStore IsNot Nothing, trustStore.TryGet(ownDeviceId, dev.DeviceId), "")
                If kept.Length > 0 AndAlso dev.E2eKem.Length > 0 AndAlso Not String.Equals(kept, dev.E2eKem, StringComparison.Ordinal) Then
                    keyChangedSet.Add(dev.DeviceId)
                    Continue For
                End If
                If ExchangeCircleCrypto.VerifyMember(current, scopeBytes, dev.DeviceId, dev.E2eKem, dev.Capabilities, False, dev.Circle) = ExchangeCircleMemberStatus.Verified Then
                    If kept.Length = 0 AndAlso trustStore IsNot Nothing Then
                        If Not trustStore.Keep(ownDeviceId, dev.DeviceId, dev.E2eKem) Then
                            keyChangedSet.Add(dev.DeviceId)
                            Continue For
                        End If
                    End If
                    verifiedNow.Add(dev.DeviceId)
                End If
            Next
        End If

        Dim updatedTrusted As New List(Of String)()
        Dim trustedSeen As New HashSet(Of String)(StringComparer.Ordinal)
        For Each id As String In current.TrustedMemberIds
            If Not String.IsNullOrEmpty(id) AndAlso Not String.Equals(id, ownDeviceId, StringComparison.Ordinal) AndAlso
               Not evictedSet.Contains(id) AndAlso Not keyChangedSet.Contains(id) AndAlso trustedSeen.Add(id) Then
                updatedTrusted.Add(id)
            End If
        Next
        For Each id As String In verifiedNow
            If trustedSeen.Add(id) Then updatedTrusted.Add(id)
        Next

        Dim refreshedCurrent As ExchangeCircleState = Nothing
        If Not current.WithTrustedMembers(updatedTrusted, refreshedCurrent) Then
            Return New ExchangeCircleRotationResult(ExchangeCircleRotationOutcome.StoreFailed, current.Epoch)
        End If

        Dim prevSecret As Byte() = current.CopySecret()
        Dim circleIdRaw As Byte() = Nothing
        If prevSecret Is Nothing OrElse Not ExchangeCircleCrypto.TryDecodeBase64Url(current.CircleId, ExchangeCircleConstants.CircleIdBytes, circleIdRaw) Then
            If prevSecret IsNot Nothing Then CryptographicOperations.ZeroMemory(prevSecret)
            refreshedCurrent.Dispose()
            Return New ExchangeCircleRotationResult(ExchangeCircleRotationOutcome.StoreFailed, current.Epoch)
        End If

        Dim remaining As IReadOnlyList(Of ExchangeSealedRecipient) = Nothing
        Using refreshedCurrent
            remaining = ComputeRemainingVerifiedMembers(refreshedCurrent, scopeBytes, snap, ownDeviceId, evictedUnion, trustStore)
        End Using

        Dim newSecret(ExchangeCircleConstants.CircleSecretBytes - 1) As Byte
        Dim boxId As String = ""
        Dim epochBoxHash As String = ""
        Try
            ExchangeCompat.FillRandom(newSecret)
            If remaining.Count > 0 Then
                Dim issuedAt As String = nowUtc.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture)
                Dim cappedRemoved As New List(Of String)()
                Dim removedSeen As New HashSet(Of String)(StringComparer.Ordinal)
                For Each rId As String In payloadRemovedIds
                    If Not String.IsNullOrWhiteSpace(rId) AndAlso removedSeen.Add(rId) Then
                        cappedRemoved.Add(rId)
                        If cappedRemoved.Count >= ExchangeCircleConstants.MaxRemovedDeviceIds Then Exit For
                    End If
                Next
                Dim prevProofBytes As Byte() = ExchangeCircleCrypto.ComputeRotationPrevProof(
                    prevSecret, circleIdRaw, current.Epoch, nextEpoch, ownDeviceId, ownKey.PublicKey, newSecret, cappedRemoved.AsReadOnly())
                Dim prevProof As String = ""
                Try
                    prevProof = ExchangeCircleCrypto.EncodeBase64Url(prevProofBytes)
                Finally
                    CryptographicOperations.ZeroMemory(prevProofBytes)
                End Try
                Using payload As New ExchangeCircleSecretPayload(
                    ExchangeCircleConstants.FormatVersion, current.CircleId, nextEpoch, current.Epoch,
                    newSecret, cappedRemoved.AsReadOnly(), issuedAt, prevProof)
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
            Dim storeSaved As Boolean = False
            SyncLock ExchangeCircleStoreLock.GateFor(circleStore)
                Dim latest As ExchangeCircleState = Nothing
                If Not circleStore.TryLoad(latest) OrElse latest Is Nothing Then
                    Return New ExchangeCircleRotationResult(ExchangeCircleRotationOutcome.StoreFailed, current.Epoch)
                End If
                Using latest
                    If Not String.Equals(latest.CircleId, current.CircleId, StringComparison.Ordinal) Then
                        Return New ExchangeCircleRotationResult(ExchangeCircleRotationOutcome.StoreFailed, current.Epoch)
                    End If
                    If latest.Epoch > nextEpoch Then
                        Return New ExchangeCircleRotationResult(ExchangeCircleRotationOutcome.StoreFailed, latest.Epoch)
                    End If
                    If latest.Epoch = nextEpoch AndAlso latest.EpochBoxHash.Length > 0 AndAlso
                       (epochBoxHash.Length = 0 OrElse ExchangeCircleCrypto.CompareBoxHashHex(latest.EpochBoxHash, epochBoxHash) <= 0) Then
                        Return New ExchangeCircleRotationResult(ExchangeCircleRotationOutcome.StoreFailed, latest.Epoch)
                    End If
                    Dim mergedRemoved As New List(Of String)()
                    Dim removedMergedSeen As New HashSet(Of String)(StringComparer.Ordinal)
                    For Each id As String In latest.RemovedDeviceIds
                        If Not String.IsNullOrEmpty(id) AndAlso removedMergedSeen.Add(id) Then mergedRemoved.Add(id)
                    Next
                    For Each id As String In evictedUnion
                        If Not String.IsNullOrEmpty(id) AndAlso removedMergedSeen.Add(id) Then mergedRemoved.Add(id)
                    Next
                    Dim mergedTrusted As New List(Of String)()
                    Dim trustedMergedSeen As New HashSet(Of String)(StringComparer.Ordinal)
                    For Each id As String In latest.TrustedMemberIds
                        If Not String.IsNullOrEmpty(id) AndAlso Not String.Equals(id, ownDeviceId, StringComparison.Ordinal) AndAlso
                           Not removedMergedSeen.Contains(id) AndAlso Not keyChangedSet.Contains(id) AndAlso trustedMergedSeen.Add(id) Then
                            mergedTrusted.Add(id)
                        End If
                    Next
                    For Each id As String In updatedTrusted
                        If Not String.IsNullOrEmpty(id) AndAlso Not String.Equals(id, ownDeviceId, StringComparison.Ordinal) AndAlso
                           Not removedMergedSeen.Contains(id) AndAlso Not keyChangedSet.Contains(id) AndAlso trustedMergedSeen.Add(id) Then
                            mergedTrusted.Add(id)
                        End If
                    Next
                    Dim remainingPending As New List(Of String)()
                    If latest.PendingEvictionDeviceIds IsNot Nothing Then
                        For Each pid As String In latest.PendingEvictionDeviceIds
                            If Not String.IsNullOrEmpty(pid) AndAlso Not removedMergedSeen.Contains(pid) Then
                                remainingPending.Add(pid)
                            End If
                        Next
                    End If
                    Dim basePrevEpoch As UInteger = If(latest.Epoch < nextEpoch, latest.Epoch, current.Epoch)
                    Dim basePrevSecret As Byte() = If(latest.Epoch < nextEpoch, latest.CopySecret(), Nothing)
                    Try
                        Dim secretForPrev As Byte() = If(basePrevSecret, prevSecret)
                        If Not ExchangeCircleState.TryCreate(current.CircleId, newSecret, nextEpoch, epochBoxHash, mergedRemoved, nextState,
                                                             mergedTrusted, basePrevEpoch, secretForPrev, remainingPending) Then
                            Return New ExchangeCircleRotationResult(ExchangeCircleRotationOutcome.StoreFailed, current.Epoch)
                        End If
                        storeSaved = circleStore.Save(nextState)
                    Finally
                        If basePrevSecret IsNot Nothing Then CryptographicOperations.ZeroMemory(basePrevSecret)
                    End Try
                End Using
            End SyncLock
            If Not storeSaved Then
                nextState?.Dispose()
                Return New ExchangeCircleRotationResult(ExchangeCircleRotationOutcome.StoreFailed, current.Epoch)
            End If
            Using nextState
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
            CryptographicOperations.ZeroMemory(prevSecret)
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

    Public Sub TrustMember(deviceId As String, Optional circleStore As IExchangeCircleStore = Nothing)
        If String.IsNullOrEmpty(deviceId) Then Return
        SyncLock _gate : _trustedMembers.Add(deviceId) : End SyncLock
        If circleStore IsNot Nothing Then
            SyncLock ExchangeCircleStoreLock.GateFor(circleStore)
                Dim state As ExchangeCircleState = Nothing
                If circleStore.TryLoad(state) AndAlso state IsNot Nothing Then
                    Using state
                        If Not ContainsOrdinal(state.RemovedDeviceIds, deviceId) AndAlso Not ContainsOrdinal(state.TrustedMemberIds, deviceId) Then
                            Dim merged As New List(Of String)(state.TrustedMemberIds)
                            merged.Add(deviceId)
                            Dim updated As ExchangeCircleState = Nothing
                            If state.WithTrustedMembers(merged, updated) AndAlso updated IsNot Nothing Then
                                Using updated
                                    circleStore.Save(updated)
                                End Using
                            End If
                        End If
                    End Using
                End If
            End SyncLock
        End If
    End Sub

    Public Sub UntrustMember(deviceId As String, Optional circleStore As IExchangeCircleStore = Nothing)
        If String.IsNullOrEmpty(deviceId) Then Return
        SyncLock _gate : _trustedMembers.Remove(deviceId) : End SyncLock
        If circleStore IsNot Nothing Then
            SyncLock ExchangeCircleStoreLock.GateFor(circleStore)
                Dim state As ExchangeCircleState = Nothing
                If circleStore.TryLoad(state) AndAlso state IsNot Nothing Then
                    Using state
                        If ContainsOrdinal(state.TrustedMemberIds, deviceId) Then
                            Dim filtered As New List(Of String)()
                            For Each id As String In state.TrustedMemberIds
                                If Not String.Equals(id, deviceId, StringComparison.Ordinal) Then filtered.Add(id)
                            Next
                            Dim updated As ExchangeCircleState = Nothing
                            If state.WithTrustedMembers(filtered, updated) AndAlso updated IsNot Nothing Then
                                Using updated
                                    circleStore.Save(updated)
                                End Using
                            End If
                        End If
                    End Using
                End If
            End SyncLock
        End If
    End Sub

    Public Function IsTrustedMember(deviceId As String) As Boolean
        If String.IsNullOrEmpty(deviceId) Then Return False
        SyncLock _gate : Return _trustedMembers.Contains(deviceId) : End SyncLock
    End Function

    ''' <summary>Explicit out-of-band inviter lift (DEVICE-EXCHANGE 1.63 item KD): removes <paramref name="deviceId"/> from
    ''' <c>removedDeviceIds</c> and <c>pendingEvictionDeviceIds</c>, adds it to <c>trustedMemberIds</c>, and persists.</summary>
    Public Function LiftRemovedAndTrustMember(deviceId As String, Optional circleStore As IExchangeCircleStore = Nothing) As Boolean
        If String.IsNullOrEmpty(deviceId) Then Return False
        SyncLock _gate : _trustedMembers.Add(deviceId) : End SyncLock
        If circleStore Is Nothing Then Return True
        SyncLock ExchangeCircleStoreLock.GateFor(circleStore)
            Dim latest As ExchangeCircleState = Nothing
            If Not circleStore.TryLoad(latest) OrElse latest Is Nothing Then Return False
            Using latest
                Dim nextRemoved As New List(Of String)()
                Dim removedChanged As Boolean = False
                For Each id As String In latest.RemovedDeviceIds
                    If String.Equals(id, deviceId, StringComparison.Ordinal) Then
                        removedChanged = True
                    Else
                        nextRemoved.Add(id)
                    End If
                Next
                Dim nextPending As New List(Of String)()
                Dim pendingChanged As Boolean = False
                If latest.PendingEvictionDeviceIds IsNot Nothing Then
                    For Each id As String In latest.PendingEvictionDeviceIds
                        If String.Equals(id, deviceId, StringComparison.Ordinal) Then
                            pendingChanged = True
                        Else
                            nextPending.Add(id)
                        End If
                    Next
                End If
                Dim nextTrusted As New List(Of String)(latest.TrustedMemberIds)
                Dim trustedChanged As Boolean = False
                If Not ContainsOrdinal(nextTrusted, deviceId) Then
                    nextTrusted.Add(deviceId)
                    trustedChanged = True
                End If
                If Not removedChanged AndAlso Not pendingChanged AndAlso Not trustedChanged Then Return False
                Dim updated As ExchangeCircleState = Nothing
                If latest.WithMembershipLists(nextTrusted, nextRemoved, nextPending, updated) AndAlso updated IsNot Nothing Then
                    Using updated
                        Return circleStore.Save(updated)
                    End Using
                End If
                Return False
            End Using
        End SyncLock
    End Function

    ''' <summary>Seeds trusted member ids from persisted state and verified peers of the current epoch in the directory snapshot,
    ''' persisting updates when <paramref name="circleStore"/> is provided.</summary>
    Public Sub RefreshTrustedMembers(localState As ExchangeCircleState, scopeBytes As Byte(),
                                     snapshot As ExchangeDirectorySnapshot, ownDeviceId As String,
                                     trustStore As IExchangeSealedTrustStore,
                                     Optional circleStore As IExchangeCircleStore = Nothing)
        RefreshTrustedMembersAndHeal(localState, scopeBytes, snapshot, ownDeviceId, trustStore, circleStore)
    End Sub

    ''' <summary>Evaluates strict-localEpoch tag-verified healing for removed peers in <paramref name="snapshot"/>,
    ''' persists healed lifts under StoreLock, refreshes trusted members, and returns healed device ids (DEVICE-EXCHANGE 1.63 item KD).</summary>
    Public Function RefreshTrustedMembersAndHeal(localState As ExchangeCircleState, scopeBytes As Byte(),
                                                 snapshot As ExchangeDirectorySnapshot, ownDeviceId As String,
                                                 trustStore As IExchangeSealedTrustStore,
                                                 Optional circleStore As IExchangeCircleStore = Nothing) As IReadOnlyList(Of String)
        Dim healedIds As New List(Of String)()
        If localState Is Nothing Then Return healedIds
        SeedTrustedFromState(localState, ownDeviceId)
        If snapshot Is Nothing OrElse scopeBytes Is Nothing OrElse scopeBytes.Length = 0 Then Return healedIds

        Dim removed As New HashSet(Of String)(localState.RemovedDeviceIds, StringComparer.Ordinal)
        Dim healCandidates As New List(Of ExchangeDeviceRecord)()
        For Each dev As ExchangeDeviceRecord In snapshot.Devices
            If dev Is Nothing OrElse Not removed.Contains(dev.DeviceId) Then Continue For
            If ExchangeCircleRotation.EvaluateDirectoryHeal(localState, scopeBytes, dev, ownDeviceId, trustStore) = ExchangeCircleHealOutcome.Healed Then
                healCandidates.Add(dev)
            End If
        Next

        Dim healedSet As New HashSet(Of String)(StringComparer.Ordinal)
        If healCandidates.Count > 0 AndAlso circleStore IsNot Nothing Then
            ' Strict lock order: StoreLock -> _gate. Re-check latest epoch and pendingEvictionDeviceIds before lifting.
            SyncLock ExchangeCircleStoreLock.GateFor(circleStore)
                Dim latest As ExchangeCircleState = Nothing
                If circleStore.TryLoad(latest) AndAlso latest IsNot Nothing Then
                    Using latest
                        If String.Equals(latest.CircleId, localState.CircleId, StringComparison.Ordinal) AndAlso
                           latest.Epoch = localState.Epoch Then
                            Dim latestRemoved As New HashSet(Of String)(latest.RemovedDeviceIds, StringComparer.Ordinal)
                            Dim latestPending As New HashSet(Of String)(If(latest.PendingEvictionDeviceIds, Array.Empty(Of String)()), StringComparer.Ordinal)
                            Dim nextTrusted As New List(Of String)(latest.TrustedMemberIds)
                            Dim trustedSeen As New HashSet(Of String)(nextTrusted, StringComparer.Ordinal)
                            For Each dev As ExchangeDeviceRecord In healCandidates
                                If Not latestRemoved.Contains(dev.DeviceId) Then Continue For
                                If latestPending.Contains(dev.DeviceId) Then Continue For
                                If trustStore IsNot Nothing AndAlso Not trustStore.Keep(ownDeviceId, dev.DeviceId, dev.E2eKem) Then
                                    Continue For
                                End If
                                latestRemoved.Remove(dev.DeviceId)
                                If trustedSeen.Add(dev.DeviceId) Then nextTrusted.Add(dev.DeviceId)
                                healedIds.Add(dev.DeviceId)
                                healedSet.Add(dev.DeviceId)
                            Next
                            If healedIds.Count > 0 Then
                                Dim nextRemoved As New List(Of String)()
                                For Each rId As String In latest.RemovedDeviceIds
                                    If Not healedSet.Contains(rId) Then nextRemoved.Add(rId)
                                Next
                                Dim updated As ExchangeCircleState = Nothing
                                If latest.WithMembershipLists(nextTrusted, nextRemoved, latest.PendingEvictionDeviceIds, updated) AndAlso updated IsNot Nothing Then
                                    Using updated
                                        If Not circleStore.Save(updated) Then
                                            healedIds.Clear()
                                            healedSet.Clear()
                                        End If
                                    End Using
                                Else
                                    healedIds.Clear()
                                    healedSet.Clear()
                                End If
                            End If
                        End If
                    End Using
                End If
            End SyncLock
        End If

        For Each hId As String In healedSet
            removed.Remove(hId)
        Next

        Dim keyChanged As New HashSet(Of String)(StringComparer.Ordinal)
        SyncLock _gate
            For Each rId As String In removed
                _trustedMembers.Remove(rId)
            Next
            For Each hId As String In healedSet
                _trustedMembers.Add(hId)
            Next
            If Not String.IsNullOrEmpty(ownDeviceId) Then _trustedMembers.Remove(ownDeviceId)
            For Each dev As ExchangeDeviceRecord In snapshot.Devices
                If dev Is Nothing OrElse String.Equals(dev.DeviceId, ownDeviceId, StringComparison.Ordinal) Then Continue For
                If removed.Contains(dev.DeviceId) Then
                    _trustedMembers.Remove(dev.DeviceId)
                    Continue For
                End If
                Dim kept As String = If(trustStore IsNot Nothing, trustStore.TryGet(ownDeviceId, dev.DeviceId), "")
                If kept.Length > 0 AndAlso dev.E2eKem.Length > 0 AndAlso Not String.Equals(kept, dev.E2eKem, StringComparison.Ordinal) Then
                    _trustedMembers.Remove(dev.DeviceId)
                    keyChanged.Add(dev.DeviceId)
                    Continue For
                End If
                If ExchangeCircleCrypto.VerifyMember(localState, scopeBytes, dev.DeviceId, dev.E2eKem, dev.Capabilities, False, dev.Circle) = ExchangeCircleMemberStatus.Verified OrElse
                   ExchangeCircleCrypto.VerifyPrevEpochMember(localState, scopeBytes, dev.DeviceId, dev.E2eKem, dev.Capabilities, False, dev.Circle) Then
                    If kept.Length = 0 AndAlso trustStore IsNot Nothing Then
                        If Not trustStore.Keep(ownDeviceId, dev.DeviceId, dev.E2eKem) Then
                            _trustedMembers.Remove(dev.DeviceId)
                            keyChanged.Add(dev.DeviceId)
                            Continue For
                        End If
                    End If
                    _trustedMembers.Add(dev.DeviceId)
                End If
            Next
        End SyncLock
        If circleStore IsNot Nothing Then
            ' Strict lock order: StoreLock -> _gate. Reload latest state so a stale snapshot never downgrades epoch or resurrects removed peers.
            SyncLock ExchangeCircleStoreLock.GateFor(circleStore)
                Dim latest As ExchangeCircleState = Nothing
                If circleStore.TryLoad(latest) AndAlso latest IsNot Nothing Then
                    Using latest
                        If Not String.Equals(latest.CircleId, localState.CircleId, StringComparison.Ordinal) Then Return healedIds
                        Dim latestRemoved As New HashSet(Of String)(latest.RemovedDeviceIds, StringComparer.Ordinal)
                        Dim mergedSnapshot As List(Of String)
                        SyncLock _gate
                            For Each rId As String In latestRemoved
                                _trustedMembers.Remove(rId)
                            Next
                            If Not String.IsNullOrEmpty(ownDeviceId) Then _trustedMembers.Remove(ownDeviceId)
                            mergedSnapshot = BuildTrustedListLocked(latest.TrustedMemberIds, latestRemoved, ownDeviceId, keyChanged)
                        End SyncLock
                        If Not SequenceEqualOrdinal(latest.TrustedMemberIds, mergedSnapshot) Then
                            Dim updated As ExchangeCircleState = Nothing
                            If latest.WithTrustedMembers(mergedSnapshot, updated) AndAlso updated IsNot Nothing Then
                                Using updated
                                    circleStore.Save(updated)
                                End Using
                            End If
                        End If
                    End Using
                End If
            End SyncLock
        End If
        Return healedIds
    End Function

    Private Sub SeedTrustedFromState(state As ExchangeCircleState, ownDeviceId As String)
        If state Is Nothing Then Return
        Dim removed As New HashSet(Of String)(state.RemovedDeviceIds, StringComparer.Ordinal)
        SyncLock _gate
            For Each rId As String In removed
                _trustedMembers.Remove(rId)
            Next
            If Not String.IsNullOrEmpty(ownDeviceId) Then _trustedMembers.Remove(ownDeviceId)
            If state.TrustedMemberIds IsNot Nothing Then
                For Each tId As String In state.TrustedMemberIds
                    If Not String.IsNullOrEmpty(tId) AndAlso Not removed.Contains(tId) AndAlso
                       Not String.Equals(tId, ownDeviceId, StringComparison.Ordinal) Then
                        _trustedMembers.Add(tId)
                    End If
                Next
            End If
        End SyncLock
    End Sub

    Private Function BuildTrustedListLocked(baseList As IReadOnlyList(Of String), removed As HashSet(Of String),
                                            ownDeviceId As String, keyChanged As HashSet(Of String)) As List(Of String)
        Dim result As New List(Of String)()
        Dim seen As New HashSet(Of String)(StringComparer.Ordinal)
        If baseList IsNot Nothing Then
            For Each id As String In baseList
                If Not String.IsNullOrEmpty(id) AndAlso Not removed.Contains(id) AndAlso
                   Not String.Equals(id, ownDeviceId, StringComparison.Ordinal) AndAlso
                   (keyChanged Is Nothing OrElse Not keyChanged.Contains(id)) AndAlso
                   seen.Add(id) Then
                    result.Add(id)
                End If
            Next
        End If
        For Each id As String In _trustedMembers
            If Not String.IsNullOrEmpty(id) AndAlso Not removed.Contains(id) AndAlso
               Not String.Equals(id, ownDeviceId, StringComparison.Ordinal) AndAlso
               (keyChanged Is Nothing OrElse Not keyChanged.Contains(id)) AndAlso
               seen.Add(id) Then
                result.Add(id)
            End If
        Next
        Return result
    End Function

    Private Function CollectTrustedForSave(baseList As IReadOnlyList(Of String), removedIds As IReadOnlyList(Of String),
                                           ownDeviceId As String) As List(Of String)
        Dim removed As New HashSet(Of String)(StringComparer.Ordinal)
        If removedIds IsNot Nothing Then
            For Each rId As String In removedIds
                If Not String.IsNullOrEmpty(rId) Then removed.Add(rId)
            Next
        End If
        SyncLock _gate
            Return BuildTrustedListLocked(baseList, removed, ownDeviceId, Nothing)
        End SyncLock
    End Function

    Private Shared Function ContainsOrdinal(list As IReadOnlyList(Of String), target As String) As Boolean
        If list Is Nothing Then Return False
        For Each item As String In list
            If String.Equals(item, target, StringComparison.Ordinal) Then Return True
        Next
        Return False
    End Function

    Private Shared Function SequenceEqualOrdinal(a As IReadOnlyList(Of String), b As IReadOnlyList(Of String)) As Boolean
        If a Is Nothing OrElse b Is Nothing Then Return (a Is Nothing AndAlso b Is Nothing)
        If a.Count <> b.Count Then Return False
        For i As Integer = 0 To a.Count - 1
            If Not String.Equals(a(i), b(i), StringComparison.Ordinal) Then Return False
        Next
        Return True
    End Function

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

        SeedTrustedFromState(currentState, ownDeviceId)
        If session IsNot Nothing Then
            RefreshTrustedMembers(currentState, scopeBytes, session.Model.Snapshot(), ownDeviceId, trustStore, circleStore)
            Dim reloaded As ExchangeCircleState = Nothing
            If circleStore.TryLoad(reloaded) AndAlso reloaded IsNot Nothing Then
                currentState.Dispose()
                currentState = reloaded
            End If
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
        Dim hasRetryableUntrusted As Boolean = False
        Dim followUpMissingEvicted As New HashSet(Of String)(StringComparer.Ordinal)

        Try
            For Each cand As Candidate In candidates
                Dim qb As ExchangeCircleQueuedBox = cand.Queued
                Dim fromId As String = qb.Box.FromDeviceId
                Dim evictedSet As New HashSet(Of String)(currentState.RemovedDeviceIds, StringComparer.Ordinal)

                ' Unconditional pre-checks (DEVICE-EXCHANGE 1.53 section 6.3 step 1): removed and key-changed ALWAYS win over prevProof.
                If qb.Box.Version <> ExchangeSealedBox.CurrentVersion Then
                    RecordRejected(qb.BoxId)
                    decisions.Add(New ExchangeCircleBoxDecision(qb.BoxId, ExchangeCircleBoxDecisionKind.SealedFailed, cand.Epoch, cand.BoxHashHex))
                    Continue For
                End If
                If String.Equals(fromId, ownDeviceId, StringComparison.Ordinal) Then
                    RecordRejected(qb.BoxId)
                    decisions.Add(New ExchangeCircleBoxDecision(qb.BoxId, ExchangeCircleBoxDecisionKind.UntrustedSender, cand.Epoch, cand.BoxHashHex))
                    Continue For
                End If
                If evictedSet.Contains(fromId) Then
                    RecordRejected(qb.BoxId)
                    decisions.Add(New ExchangeCircleBoxDecision(qb.BoxId, ExchangeCircleBoxDecisionKind.SenderRemoved, cand.Epoch, cand.BoxHashHex))
                    Continue For
                End If

                Dim pinnedKem As String = If(trustStore Is Nothing, "", trustStore.TryGet(ownDeviceId, fromId))
                If pinnedKem.Length > 0 AndAlso Not FixedTimeEqualsUtf8(pinnedKem, qb.Box.FromKey) Then
                    RecordRejected(qb.BoxId)
                    decisions.Add(New ExchangeCircleBoxDecision(qb.BoxId, ExchangeCircleBoxDecisionKind.KeyChanged, cand.Epoch, cand.BoxHashHex))
                    Continue For
                End If

                ' Anti-rollback (permanent rejection).
                If cand.Epoch < currentState.Epoch Then
                    RecordRejected(qb.BoxId)
                    decisions.Add(New ExchangeCircleBoxDecision(qb.BoxId, ExchangeCircleBoxDecisionKind.AntiRollback, cand.Epoch, cand.BoxHashHex))
                    Continue For
                End If

                Dim isPathA As Boolean = IsTrustedMember(fromId) AndAlso pinnedKem.Length > 0
                Dim senderKemRaw As Byte() = Nothing
                If Not isPathA Then
                    If Not ExchangeDeviceKey.TryParseKem(qb.Box.FromKey, senderKemRaw) Then
                        RecordRejected(qb.BoxId)
                        decisions.Add(New ExchangeCircleBoxDecision(qb.BoxId, ExchangeCircleBoxDecisionKind.SealedFailed, cand.Epoch, cand.BoxHashHex))
                        Continue For
                    End If
                End If

                Dim expectedFromKem As String = If(isPathA, pinnedKem, qb.Box.FromKey)
                Dim opened As ExchangeCircleSecretOpenResult = ExchangeCircleBoxes.OpenSecretBox(
                    qb.Box, ownDeviceId, ownKey, cand.Epoch, currentState.CircleId,
                    Function(id) If(String.Equals(id, fromId, StringComparison.Ordinal), expectedFromKem, Nothing),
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
                            kind = ExchangeCircleBoxDecisionKind.KeyChanged
                        End If
                        decisions.Add(New ExchangeCircleBoxDecision(qb.BoxId, kind, cand.Epoch, cand.BoxHashHex))
                        Continue For
                    End If

                    Dim introducedViaPrevProof As Boolean = False
                    If Not isPathA Then
                        ' Path B (DEVICE-EXCHANGE 1.53 item JQ): unknown sender.
                        If opened.Payload.PrevProof.Length = 0 Then
                            ' Retryable SENDER_NOT_MEMBER: do NOT blacklist and do NOT ack.
                            hasRetryableUntrusted = True
                            decisions.Add(New ExchangeCircleBoxDecision(qb.BoxId, ExchangeCircleBoxDecisionKind.UntrustedSender, cand.Epoch, cand.BoxHashHex))
                            Continue For
                        End If

                        Dim kPrev As Byte() = Nothing
                        If opened.Payload.PrevEpoch = currentState.Epoch Then
                            kPrev = currentState.CopySecret()
                        ElseIf cand.Epoch = currentState.Epoch AndAlso currentState.PrevEpoch > 0UI AndAlso opened.Payload.PrevEpoch = currentState.PrevEpoch Then
                            kPrev = currentState.CopyPrevSecret()
                        ElseIf opened.Payload.PrevEpoch > currentState.Epoch Then
                            ' Waiting on an earlier epoch box to advance localEpoch: retryable.
                            hasRetryableUntrusted = True
                            decisions.Add(New ExchangeCircleBoxDecision(qb.BoxId, ExchangeCircleBoxDecisionKind.UntrustedSender, cand.Epoch, cand.BoxHashHex))
                            Continue For
                        Else
                            RecordRejected(qb.BoxId)
                            decisions.Add(New ExchangeCircleBoxDecision(qb.BoxId, ExchangeCircleBoxDecisionKind.SealedFailed, cand.Epoch, cand.BoxHashHex))
                            Continue For
                        End If

                        Dim circleIdRaw As Byte() = Nothing
                        Dim newSecretForProof As Byte() = opened.Payload.CopyCircleSecret()
                        Dim proofOk As Boolean = False
                        Try
                            If kPrev IsNot Nothing AndAlso newSecretForProof IsNot Nothing AndAlso
                               ExchangeCircleCrypto.TryDecodeBase64Url(currentState.CircleId, ExchangeCircleConstants.CircleIdBytes, circleIdRaw) Then
                                proofOk = ExchangeCircleCrypto.VerifyRotationPrevProof(
                                    kPrev, circleIdRaw, opened.Payload.PrevEpoch, opened.Payload.Epoch,
                                    fromId, senderKemRaw, newSecretForProof, opened.Payload.RemovedDeviceIds, opened.Payload.PrevProof)
                            End If
                        Finally
                            If kPrev IsNot Nothing Then CryptographicOperations.ZeroMemory(kPrev)
                            If newSecretForProof IsNot Nothing Then CryptographicOperations.ZeroMemory(newSecretForProof)
                        End Try

                        If Not proofOk Then
                            RecordRejected(qb.BoxId)
                            decisions.Add(New ExchangeCircleBoxDecision(qb.BoxId, ExchangeCircleBoxDecisionKind.SealedFailed, cand.Epoch, cand.BoxHashHex))
                            Continue For
                        End If
                        If trustStore IsNot Nothing AndAlso Not trustStore.Keep(ownDeviceId, fromId, qb.Box.FromKey) Then
                            RecordRejected(qb.BoxId)
                            decisions.Add(New ExchangeCircleBoxDecision(qb.BoxId, ExchangeCircleBoxDecisionKind.KeyChanged, cand.Epoch, cand.BoxHashHex))
                            Continue For
                        End If
                        TrustMember(fromId)
                        introducedViaPrevProof = True
                    End If

                    ' Serialize read-modify-save under StoreLock (strict order: StoreLock -> _gate) so concurrent updates never clobber epochs or trust.
                    Dim committedState As ExchangeCircleState = Nothing
                    Dim commitKind As ExchangeCircleBoxDecisionKind = ExchangeCircleBoxDecisionKind.SealedFailed
                    Dim commitAck As Boolean = False
                    Dim commitChanged As Boolean = False
                    Dim commitRejected As Boolean = False
                    Dim commitStopCircle As Boolean = False
                    Dim commitForgetRemoved As Boolean = False
                    Dim commitFollowUpEvicted As New List(Of String)()

                    SyncLock ExchangeCircleStoreLock.GateFor(circleStore)
                        Dim latest As ExchangeCircleState = Nothing
                        If Not circleStore.TryLoad(latest) OrElse latest Is Nothing OrElse
                           Not String.Equals(latest.CircleId, currentState.CircleId, StringComparison.Ordinal) Then
                            latest?.Dispose()
                            commitStopCircle = True
                        Else
                            Using latest
                                If cand.Epoch < latest.Epoch Then
                                    ' A newer epoch was already committed concurrently; supersede this box.
                                    Dim kept As ExchangeCircleState = Nothing
                                    If latest.WithTrustedMembers(latest.TrustedMemberIds, kept) Then
                                        committedState = kept
                                    End If
                                    commitRejected = True
                                    commitKind = ExchangeCircleBoxDecisionKind.AntiRollback
                                ElseIf cand.Epoch > latest.Epoch Then
                                    Dim unionList As List(Of String) = MergeRemoved(latest.RemovedDeviceIds, opened.Payload.RemovedDeviceIds)
                                    Dim payloadRemovedSet As New HashSet(Of String)(opened.Payload.RemovedDeviceIds, StringComparer.Ordinal)
                                    Dim nextPending As New List(Of String)()
                                    If latest.PendingEvictionDeviceIds IsNot Nothing Then
                                        For Each pid As String In latest.PendingEvictionDeviceIds
                                            If Not String.IsNullOrEmpty(pid) AndAlso Not payloadRemovedSet.Contains(pid) Then
                                                nextPending.Add(pid)
                                            End If
                                        Next
                                    End If
                                    Dim nextTrusted As List(Of String) = CollectTrustedForSave(latest.TrustedMemberIds, unionList, ownDeviceId)
                                    Dim nextSecret As Byte() = opened.Payload.CopyCircleSecret()
                                    Dim oldEpoch As UInteger = latest.Epoch
                                    Dim oldSecret As Byte() = latest.CopySecret()
                                    Try
                                        Dim nextState As ExchangeCircleState = Nothing
                                        If ExchangeCircleState.TryCreate(latest.CircleId, nextSecret, cand.Epoch, cand.BoxHashHex, unionList, nextState,
                                                                         nextTrusted, oldEpoch, oldSecret, nextPending) Then
                                            If circleStore.Save(nextState) Then
                                                committedState = nextState
                                                commitChanged = True
                                                commitAck = True
                                                commitForgetRemoved = True
                                                commitKind = ExchangeCircleBoxDecisionKind.Adopted
                                            Else
                                                nextState.Dispose()
                                                commitKind = ExchangeCircleBoxDecisionKind.SealedFailed
                                            End If
                                        Else
                                            commitRejected = True
                                            commitKind = ExchangeCircleBoxDecisionKind.SealedFailed
                                        End If
                                    Finally
                                        If nextSecret IsNot Nothing Then CryptographicOperations.ZeroMemory(nextSecret)
                                        If oldSecret IsNot Nothing Then CryptographicOperations.ZeroMemory(oldSecret)
                                    End Try
                                Else
                                    ' Concurrent rotation at same epoch: smaller canonical boxHash wins.
                                    Dim wins As Boolean = (latest.EpochBoxHash.Length = 0) OrElse
                                                          (ExchangeCircleCrypto.CompareBoxHashHex(cand.BoxHashHex, latest.EpochBoxHash) < 0)
                                    If wins Then
                                        Dim winnerRemoved As New HashSet(Of String)(opened.Payload.RemovedDeviceIds, StringComparer.Ordinal)
                                        For Each localEvicted As String In latest.RemovedDeviceIds
                                            If Not winnerRemoved.Contains(localEvicted) Then
                                                commitFollowUpEvicted.Add(localEvicted)
                                            End If
                                        Next
                                        Dim nextPending As New List(Of String)()
                                        Dim pendingSeen As New HashSet(Of String)(StringComparer.Ordinal)
                                        If latest.PendingEvictionDeviceIds IsNot Nothing Then
                                            For Each pid As String In latest.PendingEvictionDeviceIds
                                                If Not String.IsNullOrEmpty(pid) AndAlso Not winnerRemoved.Contains(pid) AndAlso pendingSeen.Add(pid) Then
                                                    nextPending.Add(pid)
                                                End If
                                            Next
                                        End If
                                        For Each pid As String In commitFollowUpEvicted
                                            If Not String.IsNullOrEmpty(pid) AndAlso Not winnerRemoved.Contains(pid) AndAlso pendingSeen.Add(pid) Then
                                                nextPending.Add(pid)
                                            End If
                                        Next
                                        Dim unionList As List(Of String) = MergeRemoved(latest.RemovedDeviceIds, opened.Payload.RemovedDeviceIds)
                                        Dim nextTrusted As List(Of String) = CollectTrustedForSave(latest.TrustedMemberIds, unionList, ownDeviceId)
                                        Dim nextSecret As Byte() = opened.Payload.CopyCircleSecret()
                                        Dim keptPrevEpoch As UInteger = latest.PrevEpoch
                                        Dim keptPrevSecret As Byte() = latest.CopyPrevSecret()
                                        Try
                                            Dim nextState As ExchangeCircleState = Nothing
                                            If ExchangeCircleState.TryCreate(latest.CircleId, nextSecret, cand.Epoch, cand.BoxHashHex, unionList, nextState,
                                                                             nextTrusted, keptPrevEpoch, keptPrevSecret, nextPending) Then
                                                If circleStore.Save(nextState) Then
                                                    committedState = nextState
                                                    commitChanged = True
                                                    commitAck = True
                                                    commitForgetRemoved = True
                                                    commitKind = ExchangeCircleBoxDecisionKind.TieBreakAdopted
                                                Else
                                                    nextState.Dispose()
                                                    commitKind = ExchangeCircleBoxDecisionKind.SealedFailed
                                                End If
                                            End If
                                        Finally
                                            If nextSecret IsNot Nothing Then CryptographicOperations.ZeroMemory(nextSecret)
                                            If keptPrevSecret IsNot Nothing Then CryptographicOperations.ZeroMemory(keptPrevSecret)
                                        End Try
                                    Else
                                        ' Losing box: persist newly introduced trusted peer if applicable, keep latest state, and still ack to release server quota.
                                        If introducedViaPrevProof Then
                                            Dim nextTrusted As List(Of String) = CollectTrustedForSave(latest.TrustedMemberIds, latest.RemovedDeviceIds, ownDeviceId)
                                            Dim updatedState As ExchangeCircleState = Nothing
                                            If latest.WithTrustedMembers(nextTrusted, updatedState) AndAlso updatedState IsNot Nothing Then
                                                If circleStore.Save(updatedState) Then
                                                    committedState = updatedState
                                                Else
                                                    updatedState.Dispose()
                                                End If
                                            End If
                                        End If
                                        If committedState Is Nothing Then
                                            Dim kept As ExchangeCircleState = Nothing
                                            If latest.WithTrustedMembers(latest.TrustedMemberIds, kept) Then
                                                committedState = kept
                                            End If
                                        End If
                                        commitAck = True
                                        commitKind = ExchangeCircleBoxDecisionKind.KeptLocalAcked
                                    End If
                                End If
                            End Using
                        End If
                    End SyncLock

                    If commitStopCircle Then
                        decisions.Add(New ExchangeCircleBoxDecision(qb.BoxId, ExchangeCircleBoxDecisionKind.SealedFailed, cand.Epoch, cand.BoxHashHex))
                        Continue For
                    End If
                    If committedState IsNot Nothing Then
                        currentState.Dispose()
                        currentState = committedState
                    End If
                    If commitRejected Then RecordRejected(qb.BoxId)
                    If commitForgetRemoved Then
                        For Each rId As String In opened.Payload.RemovedDeviceIds
                            UntrustMember(rId)
                            If trustStore IsNot Nothing Then trustStore.Forget(ownDeviceId, rId)
                        Next
                    End If
                    If commitFollowUpEvicted.Count > 0 Then
                        needsFollowUp = True
                        For Each evId As String In commitFollowUpEvicted
                            followUpMissingEvicted.Add(evId)
                        Next
                    End If
                    If commitChanged Then anyChanged = True
                    If commitAck Then ackedIds.Add(qb.BoxId)
                    decisions.Add(New ExchangeCircleBoxDecision(qb.BoxId, commitKind, cand.Epoch, cand.BoxHashHex))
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
            Dim followUpTriggered As Boolean = needsFollowUp
            If needsFollowUp AndAlso session IsNot Nothing Then
                followUpOutcome = Await ExchangeCircleRotation.ExecuteFollowUpRotationAsync(
                    session, circleStore, trustStore, ownDeviceId, ownKey, scopeBytes,
                    followUpMissingEvicted, nowUtc, reSealHook, ct).ConfigureAwait(False)
                If followUpOutcome IsNot Nothing AndAlso followUpOutcome.Outcome = ExchangeCircleRotationOutcome.SkippedBehind Then
                    followUpTriggered = False
                End If
            End If
            Return New ExchangeCirclePickupResult(anyChanged, followUpTriggered, followUpOutcome, ackedIds, decisions, hasRetryableUntrusted)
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
