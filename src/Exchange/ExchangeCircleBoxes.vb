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
Imports System.Text.Json

' DEVICE-EXCHANGE 1.43 section 67 items IS, IT, IY, IZ (PERSONAL-ACCESS-CIRCLE-2026-12-26.md sections 4-6).
' Typed HPKE Auth box helpers over ExchangeSealedBoxes (item DH, v: 1, info = "fmsx-e2e-v1")
' for circle-join:<linkId> and circle-secret:<epoch>. Zero UI strings, zero logging.

Friend NotInheritable Class ExchangeCircleContext

    Private Sub New()
    End Sub

    Public Shared Function Join(linkId As String) As String
        If String.IsNullOrEmpty(linkId) Then Throw New ArgumentException("linkId required", NameOf(linkId))
        Return ExchangeCircleConstants.ContextJoinPrefix & linkId
    End Function

    Public Shared Function Secret(epoch As UInteger) As String
        If epoch < ExchangeCircleConstants.MinEpoch Then Throw New ArgumentOutOfRangeException(NameOf(epoch))
        Return ExchangeCircleConstants.ContextSecretPrefix & epoch.ToString(CultureInfo.InvariantCulture)
    End Function

End Class

''' <summary>Clear payload of a `circle-join:&lt;linkId&gt;` box.</summary>
Friend NotInheritable Class ExchangeCircleJoinPayload
    Implements IDisposable

    Private _circleSecret As Byte()
    Private _wiped As Boolean

    Public ReadOnly Version As Integer
    Public ReadOnly LinkId As String
    Public ReadOnly Method As String
    Public ReadOnly CircleId As String
    Public ReadOnly Epoch As UInteger
    ''' <summary>43-char base64url proof for `link`/`sas`, or "" (omitted on wire) for `watch`/`local`.</summary>
    Public ReadOnly Proof As String
    Public ReadOnly IssuedAt As String

    Public Sub New(version As Integer, linkId As String, method As String, circleId As String,
                   epoch As UInteger, circleSecret As Byte(), proof As String, issuedAt As String)
        Me.Version = version
        Me.LinkId = If(linkId, "")
        Me.Method = If(method, "")
        Me.CircleId = If(circleId, "")
        Me.Epoch = epoch
        If circleSecret IsNot Nothing Then
            _circleSecret = New Byte(circleSecret.Length - 1) {}
            Buffer.BlockCopy(circleSecret, 0, _circleSecret, 0, circleSecret.Length)
        End If
        Me.Proof = If(proof, "")
        Me.IssuedAt = If(issuedAt, "")
    End Sub

    Public Function CopyCircleSecret() As Byte()
        If _wiped OrElse _circleSecret Is Nothing Then Return Nothing
        Dim copy(_circleSecret.Length - 1) As Byte
        Buffer.BlockCopy(_circleSecret, 0, copy, 0, _circleSecret.Length)
        Return copy
    End Function

    Public Sub Wipe()
        If _circleSecret IsNot Nothing Then
            CryptographicOperations.ZeroMemory(_circleSecret)
            _circleSecret = Nothing
        End If
        _wiped = True
    End Sub

    Public Sub Dispose() Implements IDisposable.Dispose
        Wipe()
    End Sub

    Public Overrides Function ToString() As String
        Return "ExchangeCircleJoinPayload"
    End Function

End Class

''' <summary>Clear payload of a `circle-secret:&lt;epoch&gt;` box.</summary>
Friend NotInheritable Class ExchangeCircleSecretPayload
    Implements IDisposable

    Private _circleSecret As Byte()
    Private _wiped As Boolean

    Public ReadOnly Version As Integer
    Public ReadOnly CircleId As String
    Public ReadOnly Epoch As UInteger
    Public ReadOnly PrevEpoch As UInteger
    Public ReadOnly RemovedDeviceIds As IReadOnlyList(Of String)
    ''' <summary>Optional 43-char base64url HMAC-SHA256 proof under prevCircleSecret (DEVICE-EXCHANGE 1.53 item JQ).</summary>
    Public ReadOnly PrevProof As String
    Public ReadOnly IssuedAt As String

    Public Sub New(version As Integer, circleId As String, epoch As UInteger, prevEpoch As UInteger,
                   circleSecret As Byte(), removedDeviceIds As IReadOnlyList(Of String), issuedAt As String,
                   Optional prevProof As String = "")
        Me.Version = version
        Me.CircleId = If(circleId, "")
        Me.Epoch = epoch
        Me.PrevEpoch = prevEpoch
        If circleSecret IsNot Nothing Then
            _circleSecret = New Byte(circleSecret.Length - 1) {}
            Buffer.BlockCopy(circleSecret, 0, _circleSecret, 0, circleSecret.Length)
        End If
        Me.RemovedDeviceIds = If(removedDeviceIds, Array.Empty(Of String)())
        Me.PrevProof = If(prevProof, "")
        Me.IssuedAt = If(issuedAt, "")
    End Sub

    Public Function CopyCircleSecret() As Byte()
        If _wiped OrElse _circleSecret Is Nothing Then Return Nothing
        Dim copy(_circleSecret.Length - 1) As Byte
        Buffer.BlockCopy(_circleSecret, 0, copy, 0, _circleSecret.Length)
        Return copy
    End Function

    Public Sub Wipe()
        If _circleSecret IsNot Nothing Then
            CryptographicOperations.ZeroMemory(_circleSecret)
            _circleSecret = Nothing
        End If
        _wiped = True
    End Sub

    Public Sub Dispose() Implements IDisposable.Dispose
        Wipe()
    End Sub

    Public Overrides Function ToString() As String
        Return "ExchangeCircleSecretPayload"
    End Function

End Class

Friend Enum ExchangeCircleBoxSealOutcome
    Sealed = 0
    InvalidPayload = 1
    PayloadTooLarge = 2
    BoxTooLarge = 3
    NoRecipients = 4
    TooManyRecipients = 5
    InvalidRecipient = 6
End Enum

Friend NotInheritable Class ExchangeCircleBoxSealResult

    Public ReadOnly Outcome As ExchangeCircleBoxSealOutcome
    Public ReadOnly Box As ExchangeSealedBox
    Public ReadOnly BoxHashHex As String

    Friend Sub New(outcome As ExchangeCircleBoxSealOutcome, box As ExchangeSealedBox, boxHashHex As String)
        Me.Outcome = outcome
        Me.Box = box
        Me.BoxHashHex = If(boxHashHex, "")
    End Sub

    Public ReadOnly Property Succeeded As Boolean
        Get
            Return Outcome = ExchangeCircleBoxSealOutcome.Sealed
        End Get
    End Property

    Public Overrides Function ToString() As String
        Return Outcome.ToString()
    End Function

End Class

Friend Enum ExchangeCircleBoxOpenOutcome
    Opened = 0
    NoEntry = 1
    UnknownVersion = 2
    UntrustedFromKey = 3
    SenderRemoved = 4
    AntiRollback = 5
    TagFailed = 6
    InvalidPayload = 7
End Enum

Friend NotInheritable Class ExchangeCircleJoinOpenResult
    Implements IDisposable

    Public ReadOnly Outcome As ExchangeCircleBoxOpenOutcome
    Public ReadOnly Payload As ExchangeCircleJoinPayload
    Public ReadOnly BoxHashHex As String

    Friend Sub New(outcome As ExchangeCircleBoxOpenOutcome, payload As ExchangeCircleJoinPayload, boxHashHex As String)
        Me.Outcome = outcome
        Me.Payload = payload
        Me.BoxHashHex = If(boxHashHex, "")
    End Sub

    Public ReadOnly Property Succeeded As Boolean
        Get
            Return Outcome = ExchangeCircleBoxOpenOutcome.Opened
        End Get
    End Property

    Public Sub Wipe()
        If Payload IsNot Nothing Then Payload.Wipe()
    End Sub

    Public Sub Dispose() Implements IDisposable.Dispose
        Wipe()
    End Sub

    Public Overrides Function ToString() As String
        Return Outcome.ToString()
    End Function

End Class

Friend NotInheritable Class ExchangeCircleSecretOpenResult
    Implements IDisposable

    Public ReadOnly Outcome As ExchangeCircleBoxOpenOutcome
    Public ReadOnly Payload As ExchangeCircleSecretPayload
    Public ReadOnly BoxHashHex As String

    Friend Sub New(outcome As ExchangeCircleBoxOpenOutcome, payload As ExchangeCircleSecretPayload, boxHashHex As String)
        Me.Outcome = outcome
        Me.Payload = payload
        Me.BoxHashHex = If(boxHashHex, "")
    End Sub

    Public ReadOnly Property Succeeded As Boolean
        Get
            Return Outcome = ExchangeCircleBoxOpenOutcome.Opened
        End Get
    End Property

    Public Sub Wipe()
        If Payload IsNot Nothing Then Payload.Wipe()
    End Sub

    Public Sub Dispose() Implements IDisposable.Dispose
        Wipe()
    End Sub

    Public Overrides Function ToString() As String
        Return Outcome.ToString()
    End Function

End Class

Friend NotInheritable Class ExchangeCircleBoxes

    Private Sub New()
    End Sub

    ' ---------------------------------------------------------------- circle-join:<linkId>

    Public Shared Function SealJoinBox(payload As ExchangeCircleJoinPayload, senderDeviceId As String,
                                       senderKey As ExchangeDeviceKey, recipient As ExchangeSealedRecipient) As ExchangeCircleBoxSealResult
        If recipient Is Nothing Then Return New ExchangeCircleBoxSealResult(ExchangeCircleBoxSealOutcome.NoRecipients, Nothing, "")
        If Not IsValidJoinPayload(payload) Then Return New ExchangeCircleBoxSealResult(ExchangeCircleBoxSealOutcome.InvalidPayload, Nothing, "")

        Dim secret As Byte() = payload.CopyCircleSecret()
        If secret Is Nothing OrElse secret.Length <> ExchangeCircleConstants.CircleSecretBytes Then
            Return New ExchangeCircleBoxSealResult(ExchangeCircleBoxSealOutcome.InvalidPayload, Nothing, "")
        End If

        Dim w As New ExchangeJsonWriter()
        Dim payloadBytes As Byte() = Nothing
        Try
            w.BeginObject()
            w.Name("v")
            w.Number(payload.Version)
            w.Name("linkId")
            w.Text(payload.LinkId)
            w.Name("method")
            w.Text(payload.Method)
            w.Name("circleId")
            w.Text(payload.CircleId)
            w.Name("epoch")
            w.Number(CLng(payload.Epoch))
            w.Name("circleSecret")
            w.Text(ExchangeCircleCrypto.EncodeBase64Url(secret))
            If payload.Proof.Length > 0 Then
                w.Name("proof")
                w.Text(payload.Proof)
            End If
            w.Name("issuedAt")
            w.Text(payload.IssuedAt)
            w.EndObject()

            payloadBytes = w.ToArray()
            If payloadBytes.Length > ExchangeCircleConstants.MaxClearPayloadBytes Then
                Return New ExchangeCircleBoxSealResult(ExchangeCircleBoxSealOutcome.PayloadTooLarge, Nothing, "")
            End If

            Dim sealed As ExchangeSealResult = ExchangeSealedBoxes.Seal(
                payloadBytes,
                ExchangeCircleContext.Join(payload.LinkId),
                senderDeviceId,
                senderKey,
                New ExchangeSealedRecipient() {recipient})

            If Not sealed.Succeeded Then
                Return New ExchangeCircleBoxSealResult(MapSealOutcome(sealed.Outcome), Nothing, "")
            End If

            Dim wireBytes As Integer = Encoding.UTF8.GetByteCount(sealed.Box.ToJson())
            If wireBytes > ExchangeCircleConstants.MaxWireBoxBytes Then
                Return New ExchangeCircleBoxSealResult(ExchangeCircleBoxSealOutcome.BoxTooLarge, Nothing, "")
            End If

            Dim hashHex As String = ""
            If Not ExchangeCircleCrypto.TryComputeBoxHashHex(sealed.Box, hashHex) Then
                Return New ExchangeCircleBoxSealResult(ExchangeCircleBoxSealOutcome.InvalidPayload, Nothing, "")
            End If
            Return New ExchangeCircleBoxSealResult(ExchangeCircleBoxSealOutcome.Sealed, sealed.Box, hashHex)
        Finally
            w.Clear()
            CryptographicOperations.ZeroMemory(secret)
            If payloadBytes IsNot Nothing Then CryptographicOperations.ZeroMemory(payloadBytes)
        End Try
    End Function

    Public Shared Function OpenJoinBox(box As ExchangeSealedBox, ownDeviceId As String, ownKey As ExchangeDeviceKey,
                                       expectedLinkId As String, expectedFromDeviceId As String,
                                       trustedKeyForFrom As Func(Of String, String)) As ExchangeCircleJoinOpenResult
        If box Is Nothing OrElse String.IsNullOrEmpty(expectedLinkId) Then
            Return New ExchangeCircleJoinOpenResult(ExchangeCircleBoxOpenOutcome.TagFailed, Nothing, "")
        End If
        If Not String.IsNullOrEmpty(expectedFromDeviceId) AndAlso
           Not String.Equals(box.FromDeviceId, expectedFromDeviceId, StringComparison.Ordinal) Then
            Return New ExchangeCircleJoinOpenResult(ExchangeCircleBoxOpenOutcome.UntrustedFromKey, Nothing, "")
        End If

        Dim openRes As ExchangeSealedOpenResult = ExchangeSealedBoxes.Open(
            box, ownDeviceId, ownKey, ExchangeCircleContext.Join(expectedLinkId), trustedKeyForFrom)
        Try
            If Not openRes.Succeeded Then
                Return New ExchangeCircleJoinOpenResult(MapOpenOutcome(openRes.Outcome), Nothing, "")
            End If
            If openRes.Payload Is Nothing OrElse openRes.Payload.Length > ExchangeCircleConstants.MaxClearPayloadBytes Then
                Return New ExchangeCircleJoinOpenResult(ExchangeCircleBoxOpenOutcome.InvalidPayload, Nothing, "")
            End If

            Dim payload As ExchangeCircleJoinPayload = Nothing
            If Not TryParseJoinPayload(openRes.Payload, expectedLinkId, payload) Then
                Return New ExchangeCircleJoinOpenResult(ExchangeCircleBoxOpenOutcome.InvalidPayload, Nothing, "")
            End If

            Dim hashHex As String = ""
            If Not ExchangeCircleCrypto.TryComputeBoxHashHex(box, hashHex) Then
                payload.Dispose()
                Return New ExchangeCircleJoinOpenResult(ExchangeCircleBoxOpenOutcome.InvalidPayload, Nothing, "")
            End If
            Return New ExchangeCircleJoinOpenResult(ExchangeCircleBoxOpenOutcome.Opened, payload, hashHex)
        Finally
            openRes.Wipe()
        End Try
    End Function

    ''' <summary>Opens a `circle-join:&lt;linkId&gt;` box authenticated by the out-of-band `ik = SHA-256(inviterKemRaw)` pin from FMSLINK1:.</summary>
    Public Shared Function OpenJoinBoxWithIkPin(box As ExchangeSealedBox, ownDeviceId As String, ownKey As ExchangeDeviceKey,
                                                expectedLinkId As String, expectedFromDeviceId As String,
                                                expectedIkRaw As Byte()) As ExchangeCircleJoinOpenResult
        If box Is Nothing OrElse String.IsNullOrEmpty(expectedFromDeviceId) Then
            Return New ExchangeCircleJoinOpenResult(ExchangeCircleBoxOpenOutcome.UntrustedFromKey, Nothing, "")
        End If
        If Not String.Equals(box.FromDeviceId, expectedFromDeviceId, StringComparison.Ordinal) Then
            Return New ExchangeCircleJoinOpenResult(ExchangeCircleBoxOpenOutcome.UntrustedFromKey, Nothing, "")
        End If
        If Not ExchangeCircleCrypto.VerifyKemPin(box.FromKey, expectedIkRaw) Then
            Return New ExchangeCircleJoinOpenResult(ExchangeCircleBoxOpenOutcome.UntrustedFromKey, Nothing, "")
        End If
        Dim pinnedKem As String = box.FromKey
        Return OpenJoinBox(box, ownDeviceId, ownKey, expectedLinkId, expectedFromDeviceId,
                           Function(fromId) If(String.Equals(fromId, expectedFromDeviceId, StringComparison.Ordinal), pinnedKem, Nothing))
    End Function

    ' ---------------------------------------------------------------- circle-secret:<epoch>

    Public Shared Function SealSecretBox(payload As ExchangeCircleSecretPayload, senderDeviceId As String,
                                         senderKey As ExchangeDeviceKey,
                                         recipients As IReadOnlyList(Of ExchangeSealedRecipient)) As ExchangeCircleBoxSealResult
        If recipients Is Nothing OrElse recipients.Count = 0 Then
            Return New ExchangeCircleBoxSealResult(ExchangeCircleBoxSealOutcome.NoRecipients, Nothing, "")
        End If
        If recipients.Count > ExchangeCircleConstants.MaxRecipients Then
            Return New ExchangeCircleBoxSealResult(ExchangeCircleBoxSealOutcome.TooManyRecipients, Nothing, "")
        End If
        If Not IsValidSecretPayload(payload) Then
            Return New ExchangeCircleBoxSealResult(ExchangeCircleBoxSealOutcome.InvalidPayload, Nothing, "")
        End If

        Dim secret As Byte() = payload.CopyCircleSecret()
        If secret Is Nothing OrElse secret.Length <> ExchangeCircleConstants.CircleSecretBytes Then
            Return New ExchangeCircleBoxSealResult(ExchangeCircleBoxSealOutcome.InvalidPayload, Nothing, "")
        End If

        Dim w As New ExchangeJsonWriter()
        Dim payloadBytes As Byte() = Nothing
        Try
            w.BeginObject()
            w.Name("v")
            w.Number(payload.Version)
            w.Name("circleId")
            w.Text(payload.CircleId)
            w.Name("epoch")
            w.Number(CLng(payload.Epoch))
            w.Name("prevEpoch")
            w.Number(CLng(payload.PrevEpoch))
            w.Name("circleSecret")
            w.Text(ExchangeCircleCrypto.EncodeBase64Url(secret))
            w.Name("removedDeviceIds")
            w.BeginArray()
            For Each removedId As String In payload.RemovedDeviceIds
                w.Text(removedId)
            Next
            w.EndArray()
            If payload.PrevProof.Length > 0 Then
                w.Name("prevProof")
                w.Text(payload.PrevProof)
            End If
            w.Name("issuedAt")
            w.Text(payload.IssuedAt)
            w.EndObject()

            payloadBytes = w.ToArray()
            If payloadBytes.Length > ExchangeCircleConstants.MaxClearPayloadBytes Then
                Return New ExchangeCircleBoxSealResult(ExchangeCircleBoxSealOutcome.PayloadTooLarge, Nothing, "")
            End If

            Dim sealed As ExchangeSealResult = ExchangeSealedBoxes.Seal(
                payloadBytes,
                ExchangeCircleContext.Secret(payload.Epoch),
                senderDeviceId,
                senderKey,
                recipients)

            If Not sealed.Succeeded Then
                Return New ExchangeCircleBoxSealResult(MapSealOutcome(sealed.Outcome), Nothing, "")
            End If

            Dim wireBytes As Integer = Encoding.UTF8.GetByteCount(sealed.Box.ToJson())
            If wireBytes > ExchangeCircleConstants.MaxWireBoxBytes Then
                Return New ExchangeCircleBoxSealResult(ExchangeCircleBoxSealOutcome.BoxTooLarge, Nothing, "")
            End If

            Dim hashHex As String = ""
            If Not ExchangeCircleCrypto.TryComputeBoxHashHex(sealed.Box, hashHex) Then
                Return New ExchangeCircleBoxSealResult(ExchangeCircleBoxSealOutcome.InvalidPayload, Nothing, "")
            End If
            Return New ExchangeCircleBoxSealResult(ExchangeCircleBoxSealOutcome.Sealed, sealed.Box, hashHex)
        Finally
            w.Clear()
            CryptographicOperations.ZeroMemory(secret)
            If payloadBytes IsNot Nothing Then CryptographicOperations.ZeroMemory(payloadBytes)
        End Try
    End Function

    Public Shared Function OpenSecretBox(box As ExchangeSealedBox, ownDeviceId As String, ownKey As ExchangeDeviceKey,
                                         expectedEpoch As UInteger, expectedCircleId As String,
                                         trustedKeyForFrom As Func(Of String, String),
                                         Optional removedDeviceIds As IReadOnlyCollection(Of String) = Nothing,
                                         Optional localEpoch As UInteger = 0UI) As ExchangeCircleSecretOpenResult
        If box Is Nothing Then
            Return New ExchangeCircleSecretOpenResult(ExchangeCircleBoxOpenOutcome.TagFailed, Nothing, "")
        End If
        If box.Version <> ExchangeSealedBox.CurrentVersion Then
            Return New ExchangeCircleSecretOpenResult(ExchangeCircleBoxOpenOutcome.UnknownVersion, Nothing, "")
        End If
        If expectedEpoch < ExchangeCircleConstants.MinEpoch Then
            Return New ExchangeCircleSecretOpenResult(ExchangeCircleBoxOpenOutcome.InvalidPayload, Nothing, "")
        End If
        If localEpoch > 0UI AndAlso expectedEpoch < localEpoch Then
            Return New ExchangeCircleSecretOpenResult(ExchangeCircleBoxOpenOutcome.AntiRollback, Nothing, "")
        End If
        If removedDeviceIds IsNot Nothing Then
            For Each rId As String In removedDeviceIds
                If String.Equals(rId, box.FromDeviceId, StringComparison.Ordinal) Then
                    Return New ExchangeCircleSecretOpenResult(ExchangeCircleBoxOpenOutcome.SenderRemoved, Nothing, "")
                End If
            Next
        End If

        Dim openRes As ExchangeSealedOpenResult = ExchangeSealedBoxes.Open(
            box, ownDeviceId, ownKey, ExchangeCircleContext.Secret(expectedEpoch), trustedKeyForFrom)
        Try
            If Not openRes.Succeeded Then
                Return New ExchangeCircleSecretOpenResult(MapOpenOutcome(openRes.Outcome), Nothing, "")
            End If
            If openRes.Payload Is Nothing OrElse openRes.Payload.Length > ExchangeCircleConstants.MaxClearPayloadBytes Then
                Return New ExchangeCircleSecretOpenResult(ExchangeCircleBoxOpenOutcome.InvalidPayload, Nothing, "")
            End If

            Dim payload As ExchangeCircleSecretPayload = Nothing
            If Not TryParseSecretPayload(openRes.Payload, expectedEpoch, expectedCircleId, payload) Then
                Return New ExchangeCircleSecretOpenResult(ExchangeCircleBoxOpenOutcome.InvalidPayload, Nothing, "")
            End If

            Dim hashHex As String = ""
            If Not ExchangeCircleCrypto.TryComputeBoxHashHex(box, hashHex) Then
                payload.Dispose()
                Return New ExchangeCircleSecretOpenResult(ExchangeCircleBoxOpenOutcome.InvalidPayload, Nothing, "")
            End If
            Return New ExchangeCircleSecretOpenResult(ExchangeCircleBoxOpenOutcome.Opened, payload, hashHex)
        Finally
            openRes.Wipe()
        End Try
    End Function

    ' ---------------------------------------------------------------- validation & parsing

    Private Shared Function IsValidJoinPayload(payload As ExchangeCircleJoinPayload) As Boolean
        If payload Is Nothing Then Return False
        If payload.Version <> ExchangeCircleConstants.FormatVersion Then Return False
        Dim linkIdRaw As Byte() = Nothing
        If Not ExchangeCircleCrypto.TryDecodeBase64Url(payload.LinkId, ExchangeCircleConstants.LinkIdBytes, linkIdRaw) Then Return False
        Dim circleIdRaw As Byte() = Nothing
        If Not ExchangeCircleCrypto.TryDecodeBase64Url(payload.CircleId, ExchangeCircleConstants.CircleIdBytes, circleIdRaw) Then Return False
        If payload.Epoch < ExchangeCircleConstants.MinEpoch Then Return False
        If Not IsValidIssuedAt(payload.IssuedAt) Then Return False

        Select Case payload.Method
            Case ExchangeCircleConstants.MethodLink, ExchangeCircleConstants.MethodSas
                Dim proofRaw As Byte() = Nothing
                Return ExchangeCircleCrypto.TryDecodeBase64Url(payload.Proof, ExchangeCircleConstants.HashBytes, proofRaw)
            Case ExchangeCircleConstants.MethodWatch, ExchangeCircleConstants.MethodLocal
                Return payload.Proof.Length = 0
            Case Else
                Return False
        End Select
    End Function

    Private Shared Function IsValidSecretPayload(payload As ExchangeCircleSecretPayload) As Boolean
        If payload Is Nothing Then Return False
        If payload.Version <> ExchangeCircleConstants.FormatVersion Then Return False
        Dim circleIdRaw As Byte() = Nothing
        If Not ExchangeCircleCrypto.TryDecodeBase64Url(payload.CircleId, ExchangeCircleConstants.CircleIdBytes, circleIdRaw) Then Return False
        If payload.Epoch < ExchangeCircleConstants.MinEpoch Then Return False
        If payload.PrevEpoch >= payload.Epoch Then Return False
        If Not IsValidIssuedAt(payload.IssuedAt) Then Return False
        If payload.RemovedDeviceIds Is Nothing OrElse payload.RemovedDeviceIds.Count > ExchangeCircleConstants.MaxRemovedDeviceIds Then Return False
        Dim seenRemoved As New HashSet(Of String)(StringComparer.Ordinal)
        For Each rId As String In payload.RemovedDeviceIds
            If String.IsNullOrWhiteSpace(rId) Then Return False
            If Not seenRemoved.Add(rId) Then Return False
        Next
        If payload.PrevProof.Length > 0 Then
            Dim proofRaw As Byte() = Nothing
            If Not ExchangeCircleCrypto.TryDecodeBase64Url(payload.PrevProof, ExchangeCircleConstants.HashBytes, proofRaw) Then Return False
        End If
        Return True
    End Function

    Private Shared Function TryParseJoinPayload(bytes As Byte(), expectedLinkId As String, ByRef payload As ExchangeCircleJoinPayload) As Boolean
        payload = Nothing
        Dim secret As Byte() = Nothing
        Try
            Using doc As JsonDocument = JsonDocument.Parse(bytes)
                Dim root As JsonElement = doc.RootElement
                If root.ValueKind <> JsonValueKind.Object Then Return False

                Dim v As Integer = 0
                Dim vEl As JsonElement = Nothing
                If Not root.TryGetProperty("v", vEl) OrElse vEl.ValueKind <> JsonValueKind.Number OrElse Not vEl.TryGetInt32(v) OrElse v <> ExchangeCircleConstants.FormatVersion Then Return False

                Dim linkId As String = ""
                Dim method As String = ""
                Dim circleId As String = ""
                Dim issuedAt As String = ""
                If Not TryGetString(root, "linkId", linkId) OrElse Not String.Equals(linkId, expectedLinkId, StringComparison.Ordinal) Then Return False
                If Not TryGetString(root, "method", method) Then Return False
                If Not TryGetString(root, "circleId", circleId) Then Return False
                If Not TryGetString(root, "issuedAt", issuedAt) Then Return False

                Dim epoch As UInteger = 0UI
                Dim epochEl As JsonElement = Nothing
                If Not root.TryGetProperty("epoch", epochEl) OrElse epochEl.ValueKind <> JsonValueKind.Number OrElse Not epochEl.TryGetUInt32(epoch) Then Return False

                Dim secretB64 As String = ""
                If Not TryGetString(root, "circleSecret", secretB64) Then Return False
                If Not ExchangeCircleCrypto.TryDecodeBase64Url(secretB64, ExchangeCircleConstants.CircleSecretBytes, secret) Then Return False

                Dim proof As String = ""
                Dim proofEl As JsonElement = Nothing
                Dim hasProof As Boolean = root.TryGetProperty("proof", proofEl)
                If hasProof Then
                    If proofEl.ValueKind <> JsonValueKind.String Then Return False
                    proof = If(proofEl.GetString(), "")
                End If

                Select Case method
                    Case ExchangeCircleConstants.MethodLink, ExchangeCircleConstants.MethodSas
                        If Not hasProof Then Return False
                    Case ExchangeCircleConstants.MethodWatch, ExchangeCircleConstants.MethodLocal
                        If hasProof Then Return False
                    Case Else
                        Return False
                End Select

                Dim candidate As New ExchangeCircleJoinPayload(v, linkId, method, circleId, epoch, secret, proof, issuedAt)
                If Not IsValidJoinPayload(candidate) Then
                    candidate.Dispose()
                    Return False
                End If
                payload = candidate
                Return True
            End Using
        Catch ex As JsonException
            Return False
        Catch ex As InvalidOperationException
            Return False
        Finally
            If secret IsNot Nothing Then CryptographicOperations.ZeroMemory(secret)
        End Try
    End Function

    Private Shared Function TryParseSecretPayload(bytes As Byte(), expectedEpoch As UInteger, expectedCircleId As String, ByRef payload As ExchangeCircleSecretPayload) As Boolean
        payload = Nothing
        Dim secret As Byte() = Nothing
        Try
            Using doc As JsonDocument = JsonDocument.Parse(bytes)
                Dim root As JsonElement = doc.RootElement
                If root.ValueKind <> JsonValueKind.Object Then Return False

                Dim v As Integer = 0
                Dim vEl As JsonElement = Nothing
                If Not root.TryGetProperty("v", vEl) OrElse vEl.ValueKind <> JsonValueKind.Number OrElse Not vEl.TryGetInt32(v) OrElse v <> ExchangeCircleConstants.FormatVersion Then Return False

                Dim circleId As String = ""
                Dim issuedAt As String = ""
                If Not TryGetString(root, "circleId", circleId) Then Return False
                If Not String.IsNullOrEmpty(expectedCircleId) AndAlso Not String.Equals(circleId, expectedCircleId, StringComparison.Ordinal) Then Return False
                If Not TryGetString(root, "issuedAt", issuedAt) Then Return False

                Dim epoch As UInteger = 0UI
                Dim prevEpoch As UInteger = 0UI
                Dim epochEl As JsonElement = Nothing
                Dim prevEl As JsonElement = Nothing
                If Not root.TryGetProperty("epoch", epochEl) OrElse epochEl.ValueKind <> JsonValueKind.Number OrElse Not epochEl.TryGetUInt32(epoch) Then Return False
                If epoch <> expectedEpoch Then Return False
                If Not root.TryGetProperty("prevEpoch", prevEl) OrElse prevEl.ValueKind <> JsonValueKind.Number OrElse Not prevEl.TryGetUInt32(prevEpoch) Then Return False

                Dim secretB64 As String = ""
                If Not TryGetString(root, "circleSecret", secretB64) Then Return False
                If Not ExchangeCircleCrypto.TryDecodeBase64Url(secretB64, ExchangeCircleConstants.CircleSecretBytes, secret) Then Return False

                Dim removedEl As JsonElement = Nothing
                If Not root.TryGetProperty("removedDeviceIds", removedEl) OrElse removedEl.ValueKind <> JsonValueKind.Array Then Return False
                If removedEl.GetArrayLength() > ExchangeCircleConstants.MaxRemovedDeviceIds Then Return False
                Dim removed As New List(Of String)(removedEl.GetArrayLength())
                For Each item As JsonElement In removedEl.EnumerateArray()
                    If item.ValueKind <> JsonValueKind.String Then Return False
                    Dim id As String = If(item.GetString(), "")
                    If String.IsNullOrWhiteSpace(id) Then Return False
                    removed.Add(id)
                Next

                Dim prevProof As String = ""
                Dim prevProofEl As JsonElement = Nothing
                If root.TryGetProperty("prevProof", prevProofEl) Then
                    If prevProofEl.ValueKind <> JsonValueKind.String Then Return False
                    prevProof = If(prevProofEl.GetString(), "")
                    If prevProof.Length = 0 Then Return False
                End If

                Dim candidate As New ExchangeCircleSecretPayload(v, circleId, epoch, prevEpoch, secret, removed.AsReadOnly(), issuedAt, prevProof)
                If Not IsValidSecretPayload(candidate) Then
                    candidate.Dispose()
                    Return False
                End If
                payload = candidate
                Return True
            End Using
        Catch ex As JsonException
            Return False
        Catch ex As InvalidOperationException
            Return False
        Finally
            If secret IsNot Nothing Then CryptographicOperations.ZeroMemory(secret)
        End Try
    End Function

    Private Shared Function TryGetString(root As JsonElement, name As String, ByRef value As String) As Boolean
        value = ""
        Dim el As JsonElement = Nothing
        Try
            If Not root.TryGetProperty(name, el) OrElse el.ValueKind <> JsonValueKind.String Then Return False
            value = If(el.GetString(), "")
        Catch ex As InvalidOperationException
            Return False
        End Try
        Return value.Length > 0
    End Function

    Private Shared Function IsValidIssuedAt(value As String) As Boolean
        If String.IsNullOrEmpty(value) OrElse Not value.EndsWith("Z", StringComparison.Ordinal) Then Return False
        Dim parsed As DateTimeOffset
        Return DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal Or DateTimeStyles.AdjustToUniversal, parsed)
    End Function

    Private Shared Function MapSealOutcome(outcome As ExchangeSealOutcome) As ExchangeCircleBoxSealOutcome
        Select Case outcome
            Case ExchangeSealOutcome.NoRecipients : Return ExchangeCircleBoxSealOutcome.NoRecipients
            Case ExchangeSealOutcome.TooManyRecipients : Return ExchangeCircleBoxSealOutcome.TooManyRecipients
            Case ExchangeSealOutcome.InvalidRecipient : Return ExchangeCircleBoxSealOutcome.InvalidRecipient
            Case Else : Return ExchangeCircleBoxSealOutcome.InvalidPayload
        End Select
    End Function

    Private Shared Function MapOpenOutcome(outcome As ExchangeSealedOpenOutcome) As ExchangeCircleBoxOpenOutcome
        Select Case outcome
            Case ExchangeSealedOpenOutcome.NoEntry : Return ExchangeCircleBoxOpenOutcome.NoEntry
            Case ExchangeSealedOpenOutcome.UnknownVersion : Return ExchangeCircleBoxOpenOutcome.UnknownVersion
            Case ExchangeSealedOpenOutcome.UntrustedFromKey : Return ExchangeCircleBoxOpenOutcome.UntrustedFromKey
            Case Else : Return ExchangeCircleBoxOpenOutcome.TagFailed
        End Select
    End Function

End Class
#End If
