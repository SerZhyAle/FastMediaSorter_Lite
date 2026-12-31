#If Not NETFRAMEWORK Or EXCHANGEKIT_CORE Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System
Imports System.Collections.Generic
Imports System.Security.Cryptography
Imports System.Text
Imports System.Text.Json

' DEVICE-EXCHANGE 1.43 section 67 items IS, IT, IU, IY, IZ (PERSONAL-ACCESS-CIRCLE-2026-12-26.md sections 2-6).
' Core value types, constants, and zero-erasable secret holders for the personal access circle (circle-v1).
' Pure library types: no UI strings, no logging, no product references.

Friend NotInheritable Class ExchangeCircleConstants

    Private Sub New()
    End Sub

    Public Const FormatVersion As Integer = 1
    Public Const FeatureCircle As String = "circle"
    Public Const CapabilityCircle As String = "circle-v1"
    Public Const CapabilityE2e As String = "e2e-v1"

    Public Const CircleIdBytes As Integer = 16
    Public Const CircleIdLength As Integer = 22
    Public Const CircleSecretBytes As Integer = 32
    Public Const CircleSecretLength As Integer = 43

    Public Const LinkIdBytes As Integer = 16
    Public Const LinkIdLength As Integer = 22
    Public Const LinkSecretBytes As Integer = 32
    Public Const LinkSecretLength As Integer = 43

    Public Const NonceBytes As Integer = 32
    Public Const NonceLength As Integer = 43
    Public Const HashBytes As Integer = 32
    Public Const HashLength As Integer = 43
    Public Const TagBytes As Integer = 32
    Public Const TagLength As Integer = 43
    Public Const BoxHashBytes As Integer = 32
    Public Const BoxHashHexLength As Integer = 64

    Public Const MaxCircleRecordJsonBytes As Integer = 256
    Public Const MaxClearPayloadBytes As Integer = 65536
    Public Const MaxWireBoxBytes As Integer = 98304
    Public Const MaxRecipients As Integer = 40
    Public Const MaxRemovedDeviceIds As Integer = 40

    Public Const LinkTtlSeconds As Long = 600L
    Public Const SasTtlSeconds As Long = 180L
    Public Const SecretBoxRetentionSeconds As Long = 2592000L

    Public Const MinEpoch As UInteger = 1UI
    Public Const MaxEpoch As UInteger = UInteger.MaxValue

    Public Const ContextJoinPrefix As String = "circle-join:"
    Public Const ContextSecretPrefix As String = "circle-secret:"

    Public Const MethodLink As String = "link"
    Public Const MethodSas As String = "sas"
    Public Const MethodWatch As String = "watch"
    Public Const MethodLocal As String = "local"

    Public Const BoxKindJoin As String = "join"
    Public Const BoxKindSecret As String = "secret"

End Class

''' <summary>Device-record `circle` member: {v, id, epoch, tag} (max 256 bytes UTF-8 JSON).</summary>
Friend NotInheritable Class ExchangeCircleRecord

    Public ReadOnly Version As Integer
    Public ReadOnly Id As String
    Public ReadOnly Epoch As UInteger
    Public ReadOnly Tag As String

    Public Sub New(version As Integer, id As String, epoch As UInteger, tag As String)
        Me.Version = version
        Me.Id = If(id, "")
        Me.Epoch = epoch
        Me.Tag = If(tag, "")
    End Sub

    Public Function ToJson() As String
        Dim w As New ExchangeJsonWriter()
        w.BeginObject()
        w.Name("v")
        w.Number(Version)
        w.Name("id")
        w.Text(Id)
        w.Name("epoch")
        w.Number(CLng(Epoch))
        w.Name("tag")
        w.Text(Tag)
        w.EndObject()
        Return Encoding.UTF8.GetString(w.ToArray())
    End Function

    Public Shared Function TryParse(json As String, ByRef record As ExchangeCircleRecord) As Boolean
        record = Nothing
        If String.IsNullOrWhiteSpace(json) Then Return False
        If Encoding.UTF8.GetByteCount(json) > ExchangeCircleConstants.MaxCircleRecordJsonBytes Then Return False
        Try
            Using doc As JsonDocument = JsonDocument.Parse(json)
                Return TryRead(doc.RootElement, record)
            End Using
        Catch ex As JsonException
            Return False
        End Try
    End Function

    Public Shared Function TryRead(element As JsonElement, ByRef record As ExchangeCircleRecord) As Boolean
        record = Nothing
        If element.ValueKind <> JsonValueKind.Object Then Return False
        If Encoding.UTF8.GetByteCount(element.GetRawText()) > ExchangeCircleConstants.MaxCircleRecordJsonBytes Then Return False

        Try
            Dim vEl As JsonElement = Nothing
            Dim version As Integer = 0
            If Not element.TryGetProperty("v", vEl) OrElse vEl.ValueKind <> JsonValueKind.Number OrElse Not vEl.TryGetInt32(version) Then Return False
            If version <> ExchangeCircleConstants.FormatVersion Then Return False

            Dim idEl As JsonElement = Nothing
            If Not element.TryGetProperty("id", idEl) OrElse idEl.ValueKind <> JsonValueKind.String Then Return False
            Dim id As String = If(idEl.GetString(), "")
            Dim idRaw As Byte() = Nothing
            If Not ExchangeCircleCrypto.TryDecodeBase64Url(id, ExchangeCircleConstants.CircleIdBytes, idRaw) Then Return False

            Dim epochEl As JsonElement = Nothing
            Dim epoch As UInteger = 0UI
            If Not element.TryGetProperty("epoch", epochEl) OrElse epochEl.ValueKind <> JsonValueKind.Number OrElse Not epochEl.TryGetUInt32(epoch) Then Return False
            If epoch < ExchangeCircleConstants.MinEpoch Then Return False

            Dim tagEl As JsonElement = Nothing
            If Not element.TryGetProperty("tag", tagEl) OrElse tagEl.ValueKind <> JsonValueKind.String Then Return False
            Dim tag As String = If(tagEl.GetString(), "")
            Dim tagRaw As Byte() = Nothing
            If Not ExchangeCircleCrypto.TryDecodeBase64Url(tag, ExchangeCircleConstants.TagBytes, tagRaw) Then Return False

            record = New ExchangeCircleRecord(version, id, epoch, tag)
            Return True
        Catch ex As InvalidOperationException
            Return False
        End Try
    End Function

    Public Overrides Function ToString() As String
        Return "ExchangeCircleRecord"
    End Function

End Class

''' <summary>Persisted state of one personal access circle: (circleId, circleSecret, epoch, epochBoxHash, removedDeviceIds, trustedMemberIds, prevEpoch/prevCircleSecret).
''' Dispose or Wipe when no longer needed so secrets are zeroed in memory.</summary>
Friend NotInheritable Class ExchangeCircleState
    Implements IDisposable

    Private ReadOnly _gate As New Object()
    Private _circleSecret As Byte()
    Private _prevCircleSecret As Byte()
    Private _wiped As Boolean

    Public ReadOnly CircleId As String
    Public ReadOnly Epoch As UInteger
    ''' <summary>Lower-case 64-hex SHA-256 boxHash of the accepted epoch rotation box, or "" when none (epoch 1 or solo member).</summary>
    Public ReadOnly EpochBoxHash As String
    Public ReadOnly RemovedDeviceIds As IReadOnlyList(Of String)
    ''' <summary>Local-only ids evicted in a concurrent tie-breaker awaiting follow-up rotation E' -&gt; E'+1 (DEVICE-EXCHANGE 1.63 item KD).
    ''' Excluded from tag-verified directory healing until the follow-up rotation commits.</summary>
    Public ReadOnly PendingEvictionDeviceIds As IReadOnlyList(Of String)
    ''' <summary>Persisted trusted circle member device ids (DEVICE-EXCHANGE 1.53 item JO). Excludes removed ids.</summary>
    Public ReadOnly TrustedMemberIds As IReadOnlyList(Of String)
    ''' <summary>Immediately preceding epoch retained for concurrent equal-epoch prevProof tie-breaking, or 0 when none.</summary>
    Public ReadOnly PrevEpoch As UInteger

    Private Sub New(circleId As String, circleSecretCopy As Byte(), epoch As UInteger, epochBoxHash As String,
                    removedDeviceIds As IReadOnlyList(Of String), trustedMemberIds As IReadOnlyList(Of String),
                    prevEpoch As UInteger, prevCircleSecretCopy As Byte(),
                    pendingEvictionDeviceIds As IReadOnlyList(Of String))
        Me.CircleId = circleId
        _circleSecret = circleSecretCopy
        Me.Epoch = epoch
        Me.EpochBoxHash = epochBoxHash
        Me.RemovedDeviceIds = removedDeviceIds
        Me.TrustedMemberIds = trustedMemberIds
        Me.PrevEpoch = prevEpoch
        _prevCircleSecret = prevCircleSecretCopy
        Me.PendingEvictionDeviceIds = pendingEvictionDeviceIds
    End Sub

    Public Shared Function TryCreate(circleId As String, circleSecret As Byte(), epoch As UInteger,
                                     epochBoxHash As String, removedDeviceIds As IEnumerable(Of String),
                                     ByRef state As ExchangeCircleState,
                                     Optional trustedMemberIds As IEnumerable(Of String) = Nothing,
                                     Optional prevEpoch As UInteger = 0UI,
                                     Optional prevCircleSecret As Byte() = Nothing) As Boolean
        Return TryCreate(circleId, circleSecret, epoch, epochBoxHash, removedDeviceIds, state,
                         trustedMemberIds, prevEpoch, prevCircleSecret, Nothing)
    End Function

    Public Shared Function TryCreate(circleId As String, circleSecret As Byte(), epoch As UInteger,
                                     epochBoxHash As String, removedDeviceIds As IEnumerable(Of String),
                                     ByRef state As ExchangeCircleState,
                                     trustedMemberIds As IEnumerable(Of String),
                                     prevEpoch As UInteger,
                                     prevCircleSecret As Byte(),
                                     pendingEvictionDeviceIds As IEnumerable(Of String)) As Boolean
        state = Nothing
        Dim idRaw As Byte() = Nothing
        If Not ExchangeCircleCrypto.TryDecodeBase64Url(circleId, ExchangeCircleConstants.CircleIdBytes, idRaw) Then Return False
        If circleSecret Is Nothing OrElse circleSecret.Length <> ExchangeCircleConstants.CircleSecretBytes Then Return False
        If epoch < ExchangeCircleConstants.MinEpoch Then Return False

        Dim normalizedHash As String = If(epochBoxHash, "")
        If normalizedHash.Length > 0 Then
            If Not IsLowerHex64(normalizedHash) Then Return False
        End If

        Dim deduped As New List(Of String)()
        Dim seen As New HashSet(Of String)(StringComparer.Ordinal)
        If removedDeviceIds IsNot Nothing Then
            For Each rawId As String In removedDeviceIds
                If String.IsNullOrWhiteSpace(rawId) Then Return False
                If seen.Add(rawId) Then deduped.Add(rawId)
            Next
        End If

        Dim pendingDeduped As New List(Of String)()
        Dim pendingSeen As New HashSet(Of String)(StringComparer.Ordinal)
        If pendingEvictionDeviceIds IsNot Nothing Then
            For Each rawId As String In pendingEvictionDeviceIds
                If String.IsNullOrWhiteSpace(rawId) Then Return False
                If pendingSeen.Add(rawId) Then pendingDeduped.Add(rawId)
            Next
        End If

        Dim trustedDeduped As New List(Of String)()
        Dim trustedSeen As New HashSet(Of String)(StringComparer.Ordinal)
        If trustedMemberIds IsNot Nothing Then
            For Each rawId As String In trustedMemberIds
                If String.IsNullOrWhiteSpace(rawId) Then Return False
                If seen.Contains(rawId) Then Continue For
                If trustedSeen.Add(rawId) Then trustedDeduped.Add(rawId)
            Next
        End If

        Dim prevSecretCopy As Byte() = Nothing
        If prevEpoch = 0UI AndAlso prevCircleSecret Is Nothing Then
            ' Both absent: no retained previous secret.
        ElseIf prevEpoch >= ExchangeCircleConstants.MinEpoch AndAlso prevEpoch < epoch AndAlso
               prevCircleSecret IsNot Nothing AndAlso prevCircleSecret.Length = ExchangeCircleConstants.CircleSecretBytes Then
            prevSecretCopy = New Byte(ExchangeCircleConstants.CircleSecretBytes - 1) {}
            Buffer.BlockCopy(prevCircleSecret, 0, prevSecretCopy, 0, ExchangeCircleConstants.CircleSecretBytes)
        Else
            Return False
        End If

        Dim secretCopy(ExchangeCircleConstants.CircleSecretBytes - 1) As Byte
        Buffer.BlockCopy(circleSecret, 0, secretCopy, 0, ExchangeCircleConstants.CircleSecretBytes)
        state = New ExchangeCircleState(circleId, secretCopy, epoch, normalizedHash, deduped.AsReadOnly(),
                                        trustedDeduped.AsReadOnly(), prevEpoch, prevSecretCopy, pendingDeduped.AsReadOnly())
        Return True
    End Function

    Public ReadOnly Property IsWiped As Boolean
        Get
            SyncLock _gate
                Return _wiped
            End SyncLock
        End Get
    End Property

    ''' <summary>Returns a defensive copy of the 32-byte circleSecret, or Nothing if already wiped. Caller must zero the copy.</summary>
    Public Function CopySecret() As Byte()
        SyncLock _gate
            If _wiped OrElse _circleSecret Is Nothing Then Return Nothing
            Dim copy(_circleSecret.Length - 1) As Byte
            Buffer.BlockCopy(_circleSecret, 0, copy, 0, _circleSecret.Length)
            Return copy
        End SyncLock
    End Function

    ''' <summary>Returns a defensive copy of the retained 32-byte previous circleSecret, or Nothing if none or already wiped. Caller must zero the copy.</summary>
    Public Function CopyPrevSecret() As Byte()
        SyncLock _gate
            If _wiped OrElse PrevEpoch = 0UI OrElse _prevCircleSecret Is Nothing Then Return Nothing
            Dim copy(_prevCircleSecret.Length - 1) As Byte
            Buffer.BlockCopy(_prevCircleSecret, 0, copy, 0, _prevCircleSecret.Length)
            Return copy
        End SyncLock
    End Function

    ''' <summary>Creates a new state preserving secrets, epoch, hash, removed ids, pending evictions, and retained previous secret with an updated trusted member list.</summary>
    Public Function WithTrustedMembers(trustedMemberIds As IEnumerable(Of String), ByRef updated As ExchangeCircleState) As Boolean
        Return WithMembershipLists(trustedMemberIds, RemovedDeviceIds, PendingEvictionDeviceIds, updated)
    End Function

    ''' <summary>Creates a new state preserving secrets, epoch, hash, and retained previous secret with updated membership lists.</summary>
    Public Function WithMembershipLists(trustedMemberIds As IEnumerable(Of String),
                                        removedDeviceIds As IEnumerable(Of String),
                                        pendingEvictionDeviceIds As IEnumerable(Of String),
                                        ByRef updated As ExchangeCircleState) As Boolean
        updated = Nothing
        Dim secretCopy As Byte() = Nothing
        Dim prevSecretCopy As Byte() = Nothing
        Dim prevEp As UInteger = 0UI
        SyncLock _gate
            If _wiped OrElse _circleSecret Is Nothing Then Return False
            secretCopy = New Byte(_circleSecret.Length - 1) {}
            Buffer.BlockCopy(_circleSecret, 0, secretCopy, 0, _circleSecret.Length)
            If PrevEpoch > 0UI AndAlso _prevCircleSecret IsNot Nothing Then
                prevEp = PrevEpoch
                prevSecretCopy = New Byte(_prevCircleSecret.Length - 1) {}
                Buffer.BlockCopy(_prevCircleSecret, 0, prevSecretCopy, 0, _prevCircleSecret.Length)
            End If
        End SyncLock
        Try
            Return TryCreate(CircleId, secretCopy, Epoch, EpochBoxHash, removedDeviceIds, updated, trustedMemberIds, prevEp, prevSecretCopy, pendingEvictionDeviceIds)
        Finally
            If secretCopy IsNot Nothing Then CryptographicOperations.ZeroMemory(secretCopy)
            If prevSecretCopy IsNot Nothing Then CryptographicOperations.ZeroMemory(prevSecretCopy)
        End Try
    End Function

    Public Sub Wipe()
        SyncLock _gate
            If _circleSecret IsNot Nothing Then
                CryptographicOperations.ZeroMemory(_circleSecret)
                _circleSecret = Nothing
            End If
            If _prevCircleSecret IsNot Nothing Then
                CryptographicOperations.ZeroMemory(_prevCircleSecret)
                _prevCircleSecret = Nothing
            End If
            _wiped = True
        End SyncLock
    End Sub

    Public Sub Dispose() Implements IDisposable.Dispose
        Wipe()
    End Sub

    Friend Shared Function IsLowerHex64(value As String) As Boolean
        If value Is Nothing OrElse value.Length <> ExchangeCircleConstants.BoxHashHexLength Then Return False
        For Each c As Char In value
            Dim ok As Boolean = (c >= "0"c AndAlso c <= "9"c) OrElse (c >= "a"c AndAlso c <= "f"c)
            If Not ok Then Return False
        Next
        Return True
    End Function

    Public Overrides Function ToString() As String
        Return "ExchangeCircleState"
    End Function

End Class

''' <summary>Outcome of verifying a peer device record against local circle state (section 3.4).</summary>
Friend Enum ExchangeCircleMemberStatus
    Verified = 0
    MissingE2eCapability = 1
    MissingCircleCapability = 2
    InvalidKem = 3
    KeyChanged = 4
    MissingCircleRecord = 5
    UnsupportedVersion = 6
    CircleIdMismatch = 7
    EpochMismatch = 8
    TagMismatch = 9
End Enum

''' <summary>Single-use secret byte holder with zero-erase semantics for linkSecret and ephemeral secrets.</summary>
Friend NotInheritable Class ExchangeCircleSecretHolder
    Implements IDisposable

    Private ReadOnly _gate As New Object()
    Private _bytes As Byte()
    Private _erased As Boolean

    Private Sub New(bytesCopy As Byte())
        _bytes = bytesCopy
    End Sub

    Public Shared Function FromBytes(bytes As Byte()) As ExchangeCircleSecretHolder
        If bytes Is Nothing OrElse bytes.Length = 0 Then Throw New ArgumentException("secret bytes required", NameOf(bytes))
        Dim copy(bytes.Length - 1) As Byte
        Buffer.BlockCopy(bytes, 0, copy, 0, bytes.Length)
        Return New ExchangeCircleSecretHolder(copy)
    End Function

    Public ReadOnly Property IsErased As Boolean
        Get
            SyncLock _gate
                Return _erased
            End SyncLock
        End Get
    End Property

    Public ReadOnly Property Length As Integer
        Get
            SyncLock _gate
                Return If(_erased OrElse _bytes Is Nothing, 0, _bytes.Length)
            End SyncLock
        End Get
    End Property

    ''' <summary>Returns a copy of the secret without erasing it, or Nothing if already erased. Caller must zero the copy.</summary>
    Public Function CopyBytes() As Byte()
        SyncLock _gate
            If _erased OrElse _bytes Is Nothing Then Return Nothing
            Dim copy(_bytes.Length - 1) As Byte
            Buffer.BlockCopy(_bytes, 0, copy, 0, _bytes.Length)
            Return copy
        End SyncLock
    End Function

    ''' <summary>Returns a copy of the secret and zero-erases the internal buffer immediately. Subsequent calls return Nothing.</summary>
    Public Function ConsumeBytes() As Byte()
        SyncLock _gate
            If _erased OrElse _bytes Is Nothing Then Return Nothing
            Dim copy(_bytes.Length - 1) As Byte
            Buffer.BlockCopy(_bytes, 0, copy, 0, _bytes.Length)
            EraseCore()
            Return copy
        End SyncLock
    End Function

    Public Sub [Erase]()
        SyncLock _gate
            EraseCore()
        End SyncLock
    End Sub

    Public Sub Dispose() Implements IDisposable.Dispose
        [Erase]()
    End Sub

    Private Sub EraseCore()
        If _bytes IsNot Nothing Then
            CryptographicOperations.ZeroMemory(_bytes)
            _bytes = Nothing
        End If
        _erased = True
    End Sub

    Public Overrides Function ToString() As String
        Return "ExchangeCircleSecretHolder"
    End Function

End Class
#End If
