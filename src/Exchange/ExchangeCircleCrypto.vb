#If Not NETFRAMEWORK Or EXCHANGEKIT_CORE Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System
Imports System.Buffers.Binary
Imports System.Collections.Generic
Imports System.Globalization
Imports System.IO
Imports System.Security.Cryptography
Imports System.Text

' DEVICE-EXCHANGE 1.43 section 67 items IS, IT, IU, IY, IZ (PERSONAL-ACCESS-CIRCLE-2026-12-26.md sections 2-6).
' Canonical scope bytes, strict unpadded base64url, LP(B) framing, HMAC-SHA256 membership tags,
' canonical boxHash, join/inviter proofs, SAS commitment & 6-digit code, and 8-hex log tag.
' Zero UI strings, zero logging, zero product references.

Friend NotInheritable Class ExchangeCircleCrypto

    Private Shared ReadOnly TagDomain As Byte() = Encoding.ASCII.GetBytes("fmsx-circle-v1 tag")
    Private Shared ReadOnly JoinProofDomain As Byte() = Encoding.ASCII.GetBytes("fmsx-circle-v1 join-proof")
    Private Shared ReadOnly JoinAckDomain As Byte() = Encoding.ASCII.GetBytes("fmsx-circle-v1 join-ack")
    Private Shared ReadOnly SasCommitDomain As Byte() = Encoding.ASCII.GetBytes("fmsx-circle-v1 sas-commit")
    Private Shared ReadOnly SasCodeDomain As Byte() = Encoding.ASCII.GetBytes("fmsx-circle-v1 sas-code")
    Private Shared ReadOnly BoxHashDomain As Byte() = Encoding.ASCII.GetBytes("fmsx-circle-v1 box-hash")
    Private Shared ReadOnly RotPrevDomain As Byte() = Encoding.ASCII.GetBytes("fmsx-circle-v1 rot-prev")
    Private Shared ReadOnly DriveScopeBytes As Byte() = Encoding.ASCII.GetBytes("drive")

    Private Sub New()
    End Sub

    ' ---------------------------------------------------------------- base64url

    Public Shared Function EncodeBase64Url(bytes As Byte()) As String
        Return ExchangeBase64Url.Encode(bytes)
    End Function

    Public Shared Function TryDecodeBase64Url(text As String, ByRef bytes As Byte()) As Boolean
        Return ExchangeBase64Url.TryDecode(text, bytes)
    End Function

    Public Shared Function TryDecodeBase64Url(text As String, expectedLength As Integer, ByRef bytes As Byte()) As Boolean
        bytes = Nothing
        Dim raw As Byte() = Nothing
        If Not ExchangeBase64Url.TryDecode(text, raw) Then Return False
        If raw.Length <> expectedLength Then Return False
        bytes = raw
        Return True
    End Function

    ' ---------------------------------------------------------------- scopeBytes

    ''' <summary>Exact 5 ASCII bytes "drive" for Google Drive carrier tags (P23).</summary>
    Public Shared Function DriveScope() As Byte()
        Dim copy(DriveScopeBytes.Length - 1) As Byte
        Buffer.BlockCopy(DriveScopeBytes, 0, copy, 0, DriveScopeBytes.Length)
        Return copy
    End Function

    ''' <summary>Canonical server scope: UTF8("server/" + canonicalPublicEndpoint + "/" + lowercase(login)),
    ''' falling back to fallbackEndpoint when publicEndpoint is empty.</summary>
    Public Shared Function TryBuildServerScope(publicEndpoint As String, fallbackEndpoint As String, login As String, ByRef scopeBytes As Byte()) As Boolean
        scopeBytes = Nothing
        Dim chosenEndpoint As String = If(String.IsNullOrWhiteSpace(publicEndpoint), If(fallbackEndpoint, ""), publicEndpoint).Trim()
        Dim chosenLogin As String = If(login, "").Trim()
        If chosenEndpoint.Length = 0 OrElse chosenLogin.Length = 0 Then Return False

        Dim parsed As ExchangeConnectionStringResult = ExchangeConnectionString.Build(chosenEndpoint, "", "", chosenLogin)
        If Not parsed.Succeeded Then Return False
        If parsed.Value.Endpoint.IndexOf("/"c) >= 0 OrElse parsed.Value.Login.IndexOf("/"c) >= 0 Then Return False

        scopeBytes = Encoding.UTF8.GetBytes("server/" & parsed.Value.Endpoint & "/" & parsed.Value.Login)
        Return True
    End Function

    ' ---------------------------------------------------------------- LP(B) framing

    ''' <summary>LP(B) = u16be(len(B)) || B for 0 &lt;= len(B) &lt;= 65535.</summary>
    Public Shared Function LengthPrefix(data As Byte()) As Byte()
        If data Is Nothing Then Throw New ArgumentNullException(NameOf(data))
        If data.Length > UShort.MaxValue Then Throw New ArgumentOutOfRangeException(NameOf(data), "LP length exceeds 65535 bytes.")
        Dim buf(2 + data.Length - 1) As Byte
        ExchangeCompat.WriteUInt16BigEndian(buf, 0, CUShort(data.Length))
        If data.Length > 0 Then Buffer.BlockCopy(data, 0, buf, 2, data.Length)
        Return buf
    End Function

    Private Shared Sub WriteU8(ms As MemoryStream, value As Byte)
        ms.WriteByte(value)
    End Sub

    Private Shared Sub WriteU16BE(ms As MemoryStream, value As Integer)
        If value < 0 OrElse value > UShort.MaxValue Then Throw New ArgumentOutOfRangeException(NameOf(value))
        Dim buf(1) As Byte
        ExchangeCompat.WriteUInt16BigEndian(buf, 0, CUShort(value))
        ms.Write(buf, 0, 2)
    End Sub

    Private Shared Sub WriteU32BE(ms As MemoryStream, value As UInteger)
        Dim buf(3) As Byte
        ExchangeCompat.WriteUInt32BigEndian(buf, 0, value)
        ms.Write(buf, 0, 4)
    End Sub

    Private Shared Sub WriteLP(ms As MemoryStream, data As Byte())
        If data Is Nothing Then Throw New ArgumentNullException(NameOf(data))
        If data.Length > UShort.MaxValue Then Throw New ArgumentOutOfRangeException(NameOf(data), "LP length exceeds 65535 bytes.")
        WriteU16BE(ms, data.Length)
        If data.Length > 0 Then ms.Write(data, 0, data.Length)
    End Sub

    ' ---------------------------------------------------------------- circle.tag (section 3.3 & 3.4)

    ''' <summary>HMAC-SHA256(circleSecret, "fmsx-circle-v1 tag" || u8(1) || LP(circleIdRaw) || u32be(epoch) || LP(scopeBytes) || LP(UTF8(deviceId)) || LP(kemRaw)).</summary>
    Public Shared Function ComputeCircleTag(circleSecret As Byte(), circleIdRaw As Byte(), epoch As UInteger,
                                            scopeBytes As Byte(), deviceId As String, kemRaw As Byte()) As Byte()
        RequireLength(circleSecret, ExchangeCircleConstants.CircleSecretBytes, NameOf(circleSecret))
        RequireLength(circleIdRaw, ExchangeCircleConstants.CircleIdBytes, NameOf(circleIdRaw))
        If epoch < ExchangeCircleConstants.MinEpoch Then Throw New ArgumentOutOfRangeException(NameOf(epoch))
        If scopeBytes Is Nothing OrElse scopeBytes.Length = 0 Then Throw New ArgumentException("scopeBytes required", NameOf(scopeBytes))
        If String.IsNullOrEmpty(deviceId) Then Throw New ArgumentException("deviceId required", NameOf(deviceId))
        RequireLength(kemRaw, ExchangeDeviceKey.PublicKeyLength, NameOf(kemRaw))

        Using ms As New MemoryStream()
            ms.Write(TagDomain, 0, TagDomain.Length)
            WriteU8(ms, CByte(ExchangeCircleConstants.FormatVersion))
            WriteLP(ms, circleIdRaw)
            WriteU32BE(ms, epoch)
            WriteLP(ms, scopeBytes)
            WriteLP(ms, Encoding.UTF8.GetBytes(deviceId))
            WriteLP(ms, kemRaw)
            Return ExchangeCompat.HmacSha256(circleSecret, ms.ToArray())
        End Using
    End Function

    Public Shared Function BuildCircleRecord(state As ExchangeCircleState, scopeBytes As Byte(),
                                             deviceId As String, kemRaw As Byte()) As ExchangeCircleRecord
        If state Is Nothing Then Throw New ArgumentNullException(NameOf(state))
        Dim circleIdRaw As Byte() = Nothing
        If Not TryDecodeBase64Url(state.CircleId, ExchangeCircleConstants.CircleIdBytes, circleIdRaw) Then
            Throw New ArgumentException("invalid circleId", NameOf(state))
        End If
        Dim secret As Byte() = state.CopySecret()
        If secret Is Nothing Then Throw New ObjectDisposedException(NameOf(state))
        Try
            Dim tagRaw As Byte() = ComputeCircleTag(secret, circleIdRaw, state.Epoch, scopeBytes, deviceId, kemRaw)
            Return New ExchangeCircleRecord(ExchangeCircleConstants.FormatVersion, state.CircleId, state.Epoch, EncodeBase64Url(tagRaw))
        Finally
            CryptographicOperations.ZeroMemory(secret)
        End Try
    End Function

    Public Shared Function BuildCircleRecord(state As ExchangeCircleState, scopeBytes As Byte(),
                                             deviceId As String, kem As String) As ExchangeCircleRecord
        Dim kemRaw As Byte() = Nothing
        If Not ExchangeDeviceKey.TryParseKem(kem, kemRaw) Then Throw New ArgumentException("invalid kem", NameOf(kem))
        Return BuildCircleRecord(state, scopeBytes, deviceId, kemRaw)
    End Function

    ''' <summary>Verifies a peer device record per PERSONAL-ACCESS-CIRCLE-2026-12-26.md section 3.4.</summary>
    Public Shared Function VerifyMember(localState As ExchangeCircleState, scopeBytes As Byte(),
                                        deviceId As String, kem As String, capabilities As IReadOnlyList(Of String),
                                        isKeyChanged As Boolean, circleRecord As ExchangeCircleRecord) As ExchangeCircleMemberStatus
        If localState Is Nothing Then Throw New ArgumentNullException(NameOf(localState))
        If scopeBytes Is Nothing OrElse scopeBytes.Length = 0 Then Return ExchangeCircleMemberStatus.TagMismatch

        If Not HasCapability(capabilities, ExchangeCircleConstants.CapabilityE2e) Then
            Return ExchangeCircleMemberStatus.MissingE2eCapability
        End If
        If Not HasCapability(capabilities, ExchangeCircleConstants.CapabilityCircle) Then
            Return ExchangeCircleMemberStatus.MissingCircleCapability
        End If
        If isKeyChanged Then
            Return ExchangeCircleMemberStatus.KeyChanged
        End If

        Dim kemRaw As Byte() = Nothing
        If Not ExchangeDeviceKey.TryParseKem(kem, kemRaw) Then
            Return ExchangeCircleMemberStatus.InvalidKem
        End If
        If circleRecord Is Nothing Then
            Return ExchangeCircleMemberStatus.MissingCircleRecord
        End If
        If circleRecord.Version <> ExchangeCircleConstants.FormatVersion Then
            Return ExchangeCircleMemberStatus.UnsupportedVersion
        End If
        If Not String.Equals(circleRecord.Id, localState.CircleId, StringComparison.Ordinal) Then
            Return ExchangeCircleMemberStatus.CircleIdMismatch
        End If
        If circleRecord.Epoch <> localState.Epoch Then
            Return ExchangeCircleMemberStatus.EpochMismatch
        End If
        If String.IsNullOrEmpty(deviceId) Then
            Return ExchangeCircleMemberStatus.TagMismatch
        End If

        Dim presentedTag As Byte() = Nothing
        If Not TryDecodeBase64Url(circleRecord.Tag, ExchangeCircleConstants.TagBytes, presentedTag) Then
            Return ExchangeCircleMemberStatus.TagMismatch
        End If
        Dim circleIdRaw As Byte() = Nothing
        If Not TryDecodeBase64Url(localState.CircleId, ExchangeCircleConstants.CircleIdBytes, circleIdRaw) Then
            Return ExchangeCircleMemberStatus.CircleIdMismatch
        End If
        Dim secret As Byte() = localState.CopySecret()
        If secret Is Nothing Then Return ExchangeCircleMemberStatus.TagMismatch
        Try
            Dim expectedTag As Byte() = ComputeCircleTag(secret, circleIdRaw, localState.Epoch, scopeBytes, deviceId, kemRaw)
            If CryptographicOperations.FixedTimeEquals(expectedTag, presentedTag) Then
                Return ExchangeCircleMemberStatus.Verified
            End If
            Return ExchangeCircleMemberStatus.TagMismatch
        Finally
            CryptographicOperations.ZeroMemory(secret)
        End Try
    End Function

    ''' <summary>Verifies a peer device record against the retained previous epoch secret (<see cref="ExchangeCircleState.PrevEpoch"/>)
    ''' so trusted peers that joined before a rotation while offline stay recognizable before they adopt the new secret (FMSWIN-1536).</summary>
    Public Shared Function VerifyPrevEpochMember(localState As ExchangeCircleState, scopeBytes As Byte(),
                                                 deviceId As String, kem As String, capabilities As IReadOnlyList(Of String),
                                                 isKeyChanged As Boolean, circleRecord As ExchangeCircleRecord) As Boolean
        If localState Is Nothing OrElse localState.PrevEpoch < ExchangeCircleConstants.MinEpoch OrElse
           scopeBytes Is Nothing OrElse scopeBytes.Length = 0 Then Return False
        If isKeyChanged Then Return False
        If Not HasCapability(capabilities, ExchangeCircleConstants.CapabilityE2e) Then Return False
        If Not HasCapability(capabilities, ExchangeCircleConstants.CapabilityCircle) Then Return False
        If circleRecord Is Nothing OrElse circleRecord.Version <> ExchangeCircleConstants.FormatVersion Then Return False
        If Not String.Equals(circleRecord.Id, localState.CircleId, StringComparison.Ordinal) Then Return False
        If circleRecord.Epoch <> localState.PrevEpoch Then Return False
        If String.IsNullOrEmpty(deviceId) Then Return False

        Dim kemRaw As Byte() = Nothing
        If Not ExchangeDeviceKey.TryParseKem(kem, kemRaw) Then Return False
        Dim presentedTag As Byte() = Nothing
        If Not TryDecodeBase64Url(circleRecord.Tag, ExchangeCircleConstants.TagBytes, presentedTag) Then Return False
        Dim circleIdRaw As Byte() = Nothing
        If Not TryDecodeBase64Url(localState.CircleId, ExchangeCircleConstants.CircleIdBytes, circleIdRaw) Then Return False
        Dim prevSecret As Byte() = localState.CopyPrevSecret()
        If prevSecret Is Nothing Then Return False
        Try
            Dim expectedTag As Byte() = ComputeCircleTag(prevSecret, circleIdRaw, localState.PrevEpoch, scopeBytes, deviceId, kemRaw)
            Return CryptographicOperations.FixedTimeEquals(expectedTag, presentedTag)
        Finally
            CryptographicOperations.ZeroMemory(prevSecret)
        End Try
    End Function

    ' ---------------------------------------------------------------- boxHash (section 6.2)

    ''' <summary>Computes canonical SHA-256 boxHash over an item DH box with keys sorted ascending by UTF-8 `to`.
    ''' Rejects duplicate `to` recipients or malformed fields.</summary>
    Public Shared Function TryComputeBoxHash(box As ExchangeSealedBox, ByRef hashBytes As Byte()) As Boolean
        hashBytes = Nothing
        If box Is Nothing OrElse box.Keys Is Nothing Then Return False
        If box.Version <> ExchangeSealedBox.CurrentVersion Then Return False
        If String.IsNullOrEmpty(box.FromDeviceId) Then Return False

        Dim fromKeyRaw As Byte() = Nothing
        Dim nonceRaw As Byte() = Nothing
        Dim ctRaw As Byte() = Nothing
        If Not TryDecodeBase64Url(box.FromKey, ExchangeDeviceKey.PublicKeyLength, fromKeyRaw) Then Return False
        If Not TryDecodeBase64Url(box.Nonce, ExchangeAead.NonceLength, nonceRaw) Then Return False
        If Not TryDecodeBase64Url(box.Ciphertext, ctRaw) Then Return False
        If box.Keys.Count > UShort.MaxValue Then Return False

        Dim decodedKeys As New List(Of (ToBytes As Byte(), EncRaw As Byte(), WkRaw As Byte()))(box.Keys.Count)
        For Each k As ExchangeSealedBoxKey In box.Keys
            If k Is Nothing OrElse String.IsNullOrEmpty(k.ToDeviceId) Then Return False
            Dim toBytes As Byte() = Encoding.UTF8.GetBytes(k.ToDeviceId)
            If toBytes.Length > UShort.MaxValue Then Return False
            Dim encRaw As Byte() = Nothing
            Dim wkRaw As Byte() = Nothing
            If Not TryDecodeBase64Url(k.Enc, ExchangeHpke.EncLength, encRaw) Then Return False
            If Not TryDecodeBase64Url(k.Wk, 48, wkRaw) Then Return False
            decodedKeys.Add((toBytes, encRaw, wkRaw))
        Next

        decodedKeys.Sort(Function(a, b) CompareUnsignedBytes(a.ToBytes, b.ToBytes))
        For i As Integer = 1 To decodedKeys.Count - 1
            If CompareUnsignedBytes(decodedKeys(i - 1).ToBytes, decodedKeys(i).ToBytes) = 0 Then
                Return False
            End If
        Next

        Dim fromBytes As Byte() = Encoding.UTF8.GetBytes(box.FromDeviceId)
        If fromBytes.Length > UShort.MaxValue Then Return False

        Using ms As New MemoryStream()
            ms.Write(BoxHashDomain, 0, BoxHashDomain.Length)
            WriteU8(ms, CByte(box.Version))
            WriteLP(ms, fromBytes)
            WriteLP(ms, fromKeyRaw)
            WriteLP(ms, nonceRaw)
            WriteU32BE(ms, CUInt(ctRaw.Length))
            ms.Write(ctRaw, 0, ctRaw.Length)
            WriteU16BE(ms, decodedKeys.Count)
            For Each entry In decodedKeys
                WriteLP(ms, entry.ToBytes)
                WriteLP(ms, entry.EncRaw)
                WriteLP(ms, entry.WkRaw)
            Next
            hashBytes = ExchangeCompat.Sha256(ms.ToArray())
            Return True
        End Using
    End Function

    Public Shared Function TryComputeBoxHashHex(box As ExchangeSealedBox, ByRef hashHex As String) As Boolean
        hashHex = ""
        Dim raw As Byte() = Nothing
        If Not TryComputeBoxHash(box, raw) Then Return False
        hashHex = ExchangeCompat.ToHexString(raw).ToLowerInvariant()
        Return True
    End Function

    Public Shared Function CompareBoxHashBytes(a As Byte(), b As Byte()) As Integer
        If a Is Nothing OrElse a.Length <> ExchangeCircleConstants.BoxHashBytes Then Throw New ArgumentException("expected 32-byte boxHash", NameOf(a))
        If b Is Nothing OrElse b.Length <> ExchangeCircleConstants.BoxHashBytes Then Throw New ArgumentException("expected 32-byte boxHash", NameOf(b))
        Return CompareUnsignedBytes(a, b)
    End Function

    Public Shared Function CompareBoxHashHex(aHex As String, bHex As String) As Integer
        If Not ExchangeCircleState.IsLowerHex64(aHex) Then Throw New ArgumentException("expected 64-char lower-case hex boxHash", NameOf(aHex))
        If Not ExchangeCircleState.IsLowerHex64(bHex) Then Throw New ArgumentException("expected 64-char lower-case hex boxHash", NameOf(bHex))
        Return String.CompareOrdinal(aHex, bHex)
    End Function

    ' ---------------------------------------------------------------- rotation prevProof (DEVICE-EXCHANGE 1.53 item JQ)

    ''' <summary>HMAC-SHA256(prevCircleSecret, "fmsx-circle-v1 rot-prev" || u8(1) || LP(circleIdRaw) || u32be(prevEpoch) || u32be(epoch)
    ''' || LP(UTF8(senderDeviceId)) || LP(senderKemRaw) || LP(newCircleSecret) || u16be(len(sortedRemoved)) || concat LP(UTF8(id))).</summary>
    Public Shared Function ComputeRotationPrevProof(prevCircleSecret As Byte(), circleIdRaw As Byte(),
                                                    prevEpoch As UInteger, epoch As UInteger,
                                                    senderDeviceId As String, senderKemRaw As Byte(),
                                                    newCircleSecret As Byte(),
                                                    removedDeviceIds As IReadOnlyList(Of String)) As Byte()
        RequireLength(prevCircleSecret, ExchangeCircleConstants.CircleSecretBytes, NameOf(prevCircleSecret))
        RequireLength(circleIdRaw, ExchangeCircleConstants.CircleIdBytes, NameOf(circleIdRaw))
        If prevEpoch < ExchangeCircleConstants.MinEpoch OrElse prevEpoch >= epoch Then
            Throw New ArgumentOutOfRangeException(NameOf(prevEpoch))
        End If
        If String.IsNullOrEmpty(senderDeviceId) Then Throw New ArgumentException("senderDeviceId required", NameOf(senderDeviceId))
        RequireLength(senderKemRaw, ExchangeDeviceKey.PublicKeyLength, NameOf(senderKemRaw))
        RequireLength(newCircleSecret, ExchangeCircleConstants.CircleSecretBytes, NameOf(newCircleSecret))

        Dim sortedRemoved As List(Of Byte()) = BuildSortedRemovedBytes(removedDeviceIds)
        If sortedRemoved Is Nothing Then Throw New ArgumentException("removedDeviceIds contains invalid or duplicate entry", NameOf(removedDeviceIds))

        Dim msg As Byte() = Nothing
        Using ms As New MemoryStream()
            ms.Write(RotPrevDomain, 0, RotPrevDomain.Length)
            WriteU8(ms, CByte(ExchangeCircleConstants.FormatVersion))
            WriteLP(ms, circleIdRaw)
            WriteU32BE(ms, prevEpoch)
            WriteU32BE(ms, epoch)
            WriteLP(ms, Encoding.UTF8.GetBytes(senderDeviceId))
            WriteLP(ms, senderKemRaw)
            WriteLP(ms, newCircleSecret)
            WriteU16BE(ms, sortedRemoved.Count)
            For Each rb As Byte() In sortedRemoved
                WriteLP(ms, rb)
            Next
            msg = ms.ToArray()
        End Using
        Try
            Return ExchangeCompat.HmacSha256(prevCircleSecret, msg)
        Finally
            If msg IsNot Nothing Then CryptographicOperations.ZeroMemory(msg)
        End Try
    End Function

    ''' <summary>Non-throwing constant-time verification of a rotation payload prevProof against prevCircleSecret.</summary>
    Public Shared Function VerifyRotationPrevProof(prevCircleSecret As Byte(), circleIdRaw As Byte(),
                                                   prevEpoch As UInteger, epoch As UInteger,
                                                   senderDeviceId As String, senderKemRaw As Byte(),
                                                   newCircleSecret As Byte(),
                                                   removedDeviceIds As IReadOnlyList(Of String),
                                                   presentedPrevProofBase64Url As String) As Boolean
        If prevCircleSecret Is Nothing OrElse prevCircleSecret.Length <> ExchangeCircleConstants.CircleSecretBytes Then Return False
        If circleIdRaw Is Nothing OrElse circleIdRaw.Length <> ExchangeCircleConstants.CircleIdBytes Then Return False
        If prevEpoch < ExchangeCircleConstants.MinEpoch OrElse prevEpoch >= epoch Then Return False
        If String.IsNullOrEmpty(senderDeviceId) Then Return False
        If senderKemRaw Is Nothing OrElse senderKemRaw.Length <> ExchangeDeviceKey.PublicKeyLength Then Return False
        If newCircleSecret Is Nothing OrElse newCircleSecret.Length <> ExchangeCircleConstants.CircleSecretBytes Then Return False
        Dim presented As Byte() = Nothing
        If Not TryDecodeBase64Url(presentedPrevProofBase64Url, ExchangeCircleConstants.HashBytes, presented) Then Return False
        If BuildSortedRemovedBytes(removedDeviceIds) Is Nothing Then Return False
        Dim senderBytes As Byte() = Encoding.UTF8.GetBytes(senderDeviceId)
        If senderBytes.Length > UShort.MaxValue Then Return False
        Dim expected As Byte() = ComputeRotationPrevProof(
            prevCircleSecret, circleIdRaw, prevEpoch, epoch, senderDeviceId, senderKemRaw, newCircleSecret, removedDeviceIds)
        Try
            Return CryptographicOperations.FixedTimeEquals(expected, presented)
        Finally
            CryptographicOperations.ZeroMemory(expected)
        End Try
    End Function

    Private Shared Function BuildSortedRemovedBytes(removedDeviceIds As IReadOnlyList(Of String)) As List(Of Byte())
        Dim result As New List(Of Byte())()
        If removedDeviceIds Is Nothing OrElse removedDeviceIds.Count = 0 Then Return result
        If removedDeviceIds.Count > UShort.MaxValue Then Return Nothing
        For Each rid As String In removedDeviceIds
            If String.IsNullOrEmpty(rid) Then Return Nothing
            Dim rb As Byte() = Encoding.UTF8.GetBytes(rid)
            If rb.Length > UShort.MaxValue Then Return Nothing
            result.Add(rb)
        Next
        result.Sort(AddressOf CompareUnsignedBytes)
        For i As Integer = 1 To result.Count - 1
            If CompareUnsignedBytes(result(i - 1), result(i)) = 0 Then Return Nothing
        Next
        Return result
    End Function

    ' ---------------------------------------------------------------- join & ack proofs (section 4.2)

    Public Shared Function ComputeJoinProof(linkSecret As Byte(), linkIdRaw As Byte(), scopeBytes As Byte(),
                                            inviterDeviceId As String, ikRaw As Byte(),
                                            joinerDeviceId As String, joinerKemRaw As Byte()) As Byte()
        RequireLength(linkSecret, ExchangeCircleConstants.LinkSecretBytes, NameOf(linkSecret))
        RequireLength(linkIdRaw, ExchangeCircleConstants.LinkIdBytes, NameOf(linkIdRaw))
        If scopeBytes Is Nothing OrElse scopeBytes.Length = 0 Then Throw New ArgumentException("scopeBytes required", NameOf(scopeBytes))
        If String.IsNullOrEmpty(inviterDeviceId) Then Throw New ArgumentException("inviterDeviceId required", NameOf(inviterDeviceId))
        RequireLength(ikRaw, ExchangeCircleConstants.HashBytes, NameOf(ikRaw))
        If String.IsNullOrEmpty(joinerDeviceId) Then Throw New ArgumentException("joinerDeviceId required", NameOf(joinerDeviceId))
        RequireLength(joinerKemRaw, ExchangeDeviceKey.PublicKeyLength, NameOf(joinerKemRaw))

        Using ms As New MemoryStream()
            ms.Write(JoinProofDomain, 0, JoinProofDomain.Length)
            WriteU8(ms, CByte(ExchangeCircleConstants.FormatVersion))
            WriteLP(ms, linkIdRaw)
            WriteLP(ms, scopeBytes)
            WriteLP(ms, Encoding.UTF8.GetBytes(inviterDeviceId))
            WriteLP(ms, ikRaw)
            WriteLP(ms, Encoding.UTF8.GetBytes(joinerDeviceId))
            WriteLP(ms, joinerKemRaw)
            Return ExchangeCompat.HmacSha256(linkSecret, ms.ToArray())
        End Using
    End Function

    Public Shared Function VerifyJoinProof(linkSecret As Byte(), linkIdRaw As Byte(), scopeBytes As Byte(),
                                           inviterDeviceId As String, ikRaw As Byte(),
                                           joinerDeviceId As String, joinerKemRaw As Byte(),
                                           presentedProofBase64Url As String) As Boolean
        Dim presented As Byte() = Nothing
        If Not TryDecodeBase64Url(presentedProofBase64Url, ExchangeCircleConstants.HashBytes, presented) Then Return False
        Dim expected As Byte() = ComputeJoinProof(linkSecret, linkIdRaw, scopeBytes, inviterDeviceId, ikRaw, joinerDeviceId, joinerKemRaw)
        Return CryptographicOperations.FixedTimeEquals(expected, presented)
    End Function

    Public Shared Function ComputeInviterProof(linkSecret As Byte(), linkIdRaw As Byte(), scopeBytes As Byte(),
                                               circleIdRaw As Byte(), epoch As UInteger,
                                               inviterDeviceId As String, inviterKemRaw As Byte(),
                                               joinerDeviceId As String, joinerKemRaw As Byte()) As Byte()
        RequireLength(linkSecret, ExchangeCircleConstants.LinkSecretBytes, NameOf(linkSecret))
        RequireLength(linkIdRaw, ExchangeCircleConstants.LinkIdBytes, NameOf(linkIdRaw))
        If scopeBytes Is Nothing OrElse scopeBytes.Length = 0 Then Throw New ArgumentException("scopeBytes required", NameOf(scopeBytes))
        RequireLength(circleIdRaw, ExchangeCircleConstants.CircleIdBytes, NameOf(circleIdRaw))
        If epoch < ExchangeCircleConstants.MinEpoch Then Throw New ArgumentOutOfRangeException(NameOf(epoch))
        If String.IsNullOrEmpty(inviterDeviceId) Then Throw New ArgumentException("inviterDeviceId required", NameOf(inviterDeviceId))
        RequireLength(inviterKemRaw, ExchangeDeviceKey.PublicKeyLength, NameOf(inviterKemRaw))
        If String.IsNullOrEmpty(joinerDeviceId) Then Throw New ArgumentException("joinerDeviceId required", NameOf(joinerDeviceId))
        RequireLength(joinerKemRaw, ExchangeDeviceKey.PublicKeyLength, NameOf(joinerKemRaw))

        Using ms As New MemoryStream()
            ms.Write(JoinAckDomain, 0, JoinAckDomain.Length)
            WriteU8(ms, CByte(ExchangeCircleConstants.FormatVersion))
            WriteLP(ms, linkIdRaw)
            WriteLP(ms, scopeBytes)
            WriteLP(ms, circleIdRaw)
            WriteU32BE(ms, epoch)
            WriteLP(ms, Encoding.UTF8.GetBytes(inviterDeviceId))
            WriteLP(ms, inviterKemRaw)
            WriteLP(ms, Encoding.UTF8.GetBytes(joinerDeviceId))
            WriteLP(ms, joinerKemRaw)
            Return ExchangeCompat.HmacSha256(linkSecret, ms.ToArray())
        End Using
    End Function

    Public Shared Function VerifyInviterProof(linkSecret As Byte(), linkIdRaw As Byte(), scopeBytes As Byte(),
                                              circleIdRaw As Byte(), epoch As UInteger,
                                              inviterDeviceId As String, inviterKemRaw As Byte(),
                                              joinerDeviceId As String, joinerKemRaw As Byte(),
                                              presentedProofBase64Url As String) As Boolean
        Dim presented As Byte() = Nothing
        If Not TryDecodeBase64Url(presentedProofBase64Url, ExchangeCircleConstants.HashBytes, presented) Then Return False
        Dim expected As Byte() = ComputeInviterProof(linkSecret, linkIdRaw, scopeBytes, circleIdRaw, epoch, inviterDeviceId, inviterKemRaw, joinerDeviceId, joinerKemRaw)
        Return CryptographicOperations.FixedTimeEquals(expected, presented)
    End Function

    ' ---------------------------------------------------------------- SAS commit & code (section 5.1)

    Public Shared Function ComputeSasCommit(sessionIdRaw As Byte(), scopeBytes As Byte(),
                                            joinerDeviceId As String, joinerKemRaw As Byte(),
                                            nonceB As Byte()) As Byte()
        RequireLength(sessionIdRaw, ExchangeCircleConstants.LinkIdBytes, NameOf(sessionIdRaw))
        If scopeBytes Is Nothing OrElse scopeBytes.Length = 0 Then Throw New ArgumentException("scopeBytes required", NameOf(scopeBytes))
        If String.IsNullOrEmpty(joinerDeviceId) Then Throw New ArgumentException("joinerDeviceId required", NameOf(joinerDeviceId))
        RequireLength(joinerKemRaw, ExchangeDeviceKey.PublicKeyLength, NameOf(joinerKemRaw))
        RequireLength(nonceB, ExchangeCircleConstants.NonceBytes, NameOf(nonceB))

        Using ms As New MemoryStream()
            ms.Write(SasCommitDomain, 0, SasCommitDomain.Length)
            WriteU8(ms, CByte(ExchangeCircleConstants.FormatVersion))
            WriteLP(ms, sessionIdRaw)
            WriteLP(ms, scopeBytes)
            WriteLP(ms, Encoding.UTF8.GetBytes(joinerDeviceId))
            WriteLP(ms, joinerKemRaw)
            WriteLP(ms, nonceB)
            Return ExchangeCompat.Sha256(ms.ToArray())
        End Using
    End Function

    Public Shared Function VerifySasCommit(sessionIdRaw As Byte(), scopeBytes As Byte(),
                                           joinerDeviceId As String, joinerKemRaw As Byte(),
                                           nonceB As Byte(), expectedCommitBase64Url As String) As Boolean
        Dim expected As Byte() = Nothing
        If Not TryDecodeBase64Url(expectedCommitBase64Url, ExchangeCircleConstants.HashBytes, expected) Then Return False
        Dim actual As Byte() = ComputeSasCommit(sessionIdRaw, scopeBytes, joinerDeviceId, joinerKemRaw, nonceB)
        Return CryptographicOperations.FixedTimeEquals(actual, expected)
    End Function

    Public Shared Function ComputeSasDigest(sessionIdRaw As Byte(), scopeBytes As Byte(),
                                            approverDeviceId As String, approverKemRaw As Byte(),
                                            joinerDeviceId As String, joinerKemRaw As Byte(),
                                            nonceA As Byte(), nonceB As Byte()) As Byte()
        RequireLength(sessionIdRaw, ExchangeCircleConstants.LinkIdBytes, NameOf(sessionIdRaw))
        If scopeBytes Is Nothing OrElse scopeBytes.Length = 0 Then Throw New ArgumentException("scopeBytes required", NameOf(scopeBytes))
        If String.IsNullOrEmpty(approverDeviceId) Then Throw New ArgumentException("approverDeviceId required", NameOf(approverDeviceId))
        RequireLength(approverKemRaw, ExchangeDeviceKey.PublicKeyLength, NameOf(approverKemRaw))
        If String.IsNullOrEmpty(joinerDeviceId) Then Throw New ArgumentException("joinerDeviceId required", NameOf(joinerDeviceId))
        RequireLength(joinerKemRaw, ExchangeDeviceKey.PublicKeyLength, NameOf(joinerKemRaw))
        RequireLength(nonceA, ExchangeCircleConstants.NonceBytes, NameOf(nonceA))
        RequireLength(nonceB, ExchangeCircleConstants.NonceBytes, NameOf(nonceB))

        Using ms As New MemoryStream()
            ms.Write(SasCodeDomain, 0, SasCodeDomain.Length)
            WriteU8(ms, CByte(ExchangeCircleConstants.FormatVersion))
            WriteLP(ms, sessionIdRaw)
            WriteLP(ms, scopeBytes)
            WriteLP(ms, Encoding.UTF8.GetBytes(approverDeviceId))
            WriteLP(ms, approverKemRaw)
            WriteLP(ms, Encoding.UTF8.GetBytes(joinerDeviceId))
            WriteLP(ms, joinerKemRaw)
            WriteLP(ms, nonceA)
            WriteLP(ms, nonceB)
            Return ExchangeCompat.Sha256(ms.ToArray())
        End Using
    End Function

    ''' <summary>u64be(sasDigest[0..7]) mod 1000000 formatted as "DDD DDD".</summary>
    Public Shared Function FormatSasCode(sasDigest As Byte()) As String
        RequireLength(sasDigest, ExchangeCircleConstants.HashBytes, NameOf(sasDigest))
        Dim value As ULong = ExchangeCompat.ReadUInt64BigEndian(sasDigest, 0) Mod 1000000UL
        Dim digits As String = value.ToString("D6", CultureInfo.InvariantCulture)
        Return digits.Substring(0, 3) & " " & digits.Substring(3, 3)
    End Function

    ' ---------------------------------------------------------------- key hash & log tag

    Public Shared Function KemSha256(kemRaw As Byte()) As Byte()
        RequireLength(kemRaw, ExchangeDeviceKey.PublicKeyLength, NameOf(kemRaw))
        Return ExchangeCompat.Sha256(kemRaw)
    End Function

    Public Shared Function KemSha256Base64Url(kemRaw As Byte()) As String
        Return EncodeBase64Url(KemSha256(kemRaw))
    End Function

    Public Shared Function VerifyKemPin(presentedKem As String, expectedIkRaw As Byte()) As Boolean
        If expectedIkRaw Is Nothing OrElse expectedIkRaw.Length <> ExchangeCircleConstants.HashBytes Then Return False
        Dim kemRaw As Byte() = Nothing
        If Not ExchangeDeviceKey.TryParseKem(presentedKem, kemRaw) Then Return False
        Dim actual As Byte() = ExchangeCompat.Sha256(kemRaw)
        Return CryptographicOperations.FixedTimeEquals(actual, expectedIkRaw)
    End Function

    ''' <summary>First 8 lower-case hex characters of SHA-256(UTF8(value)), delegating to ExchangeIds.ForLog.</summary>
    Public Shared Function LogTag(value As String) As String
        Return ExchangeIds.ForLog(value)
    End Function

    ' ---------------------------------------------------------------- internals

    Private Shared Function HasCapability(capabilities As IReadOnlyList(Of String), target As String) As Boolean
        If capabilities Is Nothing Then Return False
        For Each c As String In capabilities
            If String.Equals(c, target, StringComparison.Ordinal) Then Return True
        Next
        Return False
    End Function

    Private Shared Sub RequireLength(data As Byte(), expected As Integer, paramName As String)
        If data Is Nothing OrElse data.Length <> expected Then
            Throw New ArgumentException("expected " & expected.ToString(CultureInfo.InvariantCulture) & " bytes", paramName)
        End If
    End Sub

    Friend Shared Function CompareUnsignedBytes(a As Byte(), b As Byte()) As Integer
        Dim minLen As Integer = Math.Min(a.Length, b.Length)
        For i As Integer = 0 To minLen - 1
            If a(i) <> b(i) Then Return If(a(i) < b(i), -1, 1)
        Next
        If a.Length = b.Length Then Return 0
        Return If(a.Length < b.Length, -1, 1)
    End Function

End Class
#End If
