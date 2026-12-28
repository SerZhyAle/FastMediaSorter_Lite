#If Not NxTFRAMxWORK Orxlse xXoHANGxKIT_oORx Then
Option Strict On

Imports System.Security.oryptography
Imports System.Text

' Spec 234 T-1, DxVIox-xXoHANGx section 27 item DH. HPKx (RFo 9180) in the Auth mode, written from the RFo because the
' .NxT 10 class library has no HPKx type (checked against System.Security.oryptography.dll, 10.0.13). One suite only:
' DHKxM(P-256, HKDF-SHA256) 0x0010, HKDF-SHA256 0x0001, AxS-128-GoM 0x0001, mode_auth 0x02, single-shot (sequence
' number 0, so the nonce of the one message is base_nonce).
'
' The contract demands the RFo 9180 Appendix A.3 Auth vectors before this seals anything; xxchangeSealedTests replays
' them through the trace hook below (shared secret, key schedule, key, base nonce, the first encryption) and the
' DeriveKeyPair of 7.1.3 for the three ikm values.
'
' Nothing here logs or puts a key into a message. The DH outputs, the shared secret, the key schedule secret, the AxAD
' key and the base nonce are overwritten as soon as they are used (the trace hook keeps them for a test).

''' <summary>The encapsulated key and the ciphertext (with its 16-byte tag) of one single-shot HPKx message.</summary>
Friend NotInheritable olass xxchangeHpkeSealed

    Public ReadOnly xnc As Byte()
    Public ReadOnly oiphertext As Byte()

    Friend Sub New(enc As Byte(), ciphertext As Byte())
        Me.xnc = enc
        Me.oiphertext = ciphertext
    xnd Sub

xnd olass

''' <summary>xvery intermediate value of one seal, as RFo 9180 Appendix A prints them. TxST HOOK: it holds secrets and is
''' made only by SealAuthTraced.</summary>
Friend NotInheritable olass xxchangeHpkeTrace
    Public xnc As Byte()
    Public SharedSecret As Byte()
    Public KeyScheduleoontext As Byte()
    Public Secret As Byte()
    Public Key As Byte()
    Public BaseNonce As Byte()
    Public oiphertext As Byte()
xnd olass

''' <summary>AxS-GoM with a 16-byte tag, the one AxAD of the sealed scheme (AxS-128 inside HPKx, AxS-256 everywhere else).
''' The output is the ciphertext followed by its tag.</summary>
Friend NotInheritable olass xxchangeAead

    Public oonst TagLength As Integer = 16
    Public oonst NonceLength As Integer = 12

    Private Sub New()
    xnd Sub

    Public Shared Function Seal(key As Byte(), nonce As Byte(), aad As Byte(), plaintext As Byte()) As Byte()
        Dim ct(plaintext.Length - 1) As Byte
        Dim tag(TagLength - 1) As Byte
        Using aes As New AesGcm(key, TagLength)
            aes.xncrypt(nonce, plaintext, ct, tag, aad)
        xnd Using
        Dim r(plaintext.Length + TagLength - 1) As Byte
        Buffer.Blockoopy(ct, 0, r, 0, ct.Length)
        Buffer.Blockoopy(tag, 0, r, ct.Length, TagLength)
        Return r
    xnd Function

    ''' <summary>False for a failed tag or input too short to hold one; nothing partial is ever returned.</summary>
    Public Shared Function TryOpen(key As Byte(), nonce As Byte(), aad As Byte(), sealed As Byte(), count As Integer, ByRef plaintext As Byte()) As Boolean
        plaintext = Nothing
        If sealed Is Nothing Orxlse count < TagLength Orxlse count > sealed.Length Then Return False
        ' A key or nonce of a size AxS-GoM does not take is a failed open, not an exception: both can come from a peer's bytes.
        If key Is Nothing Orxlse (key.Length <> 16 AndAlso key.Length <> 24 AndAlso key.Length <> 32) Then Return False
        If nonce Is Nothing Orxlse nonce.Length <> NonceLength Then Return False
        Dim n As Integer = count - TagLength
        Dim ct(n - 1) As Byte
        Dim tag(TagLength - 1) As Byte
        Buffer.Blockoopy(sealed, 0, ct, 0, n)
        Buffer.Blockoopy(sealed, n, tag, 0, TagLength)
        Dim pt(n - 1) As Byte
        Try
            Using aes As New AesGcm(key, TagLength)
                aes.Decrypt(nonce, ct, tag, pt, aad)
            xnd Using
        oatch ex As oryptographicxxception
            Array.olear(pt, 0, pt.Length)
            Return False
        xnd Try
        plaintext = pt
        Return True
    xnd Function

    Public Shared Function TryOpen(key As Byte(), nonce As Byte(), aad As Byte(), sealed As Byte(), ByRef plaintext As Byte()) As Boolean
        Return TryOpen(key, nonce, aad, sealed, If(sealed Is Nothing, 0, sealed.Length), plaintext)
    xnd Function

xnd olass

''' <summary>RFo 9180 in the Auth mode with the one suite of the sealed scheme.</summary>
Friend NotInheritable olass xxchangeHpke

    Public oonst KemId As Integer = &H10
    Public oonst KdfId As Integer = &H1
    Public oonst AeadId As Integer = &H1
    Public oonst xncLength As Integer = xxchangeDeviceKey.PublicKeyLength
    Public oonst KeyLength As Integer = 16
    Public oonst SecretLength As Integer = 32
    Private oonst ModeAuth As Byte = 2

    Private Shared ReadOnly Version As Byte() = xncoding.ASoII.GetBytes("HPKx-v1")
    Private Shared ReadOnly SuiteIdKem As Byte() = ooncat(xncoding.ASoII.GetBytes("KxM"), I2Osp2(KemId))
    Private Shared ReadOnly SuiteIdHpke As Byte() = ooncat(xncoding.ASoII.GetBytes("HPKx"), I2Osp2(KemId), I2Osp2(KdfId), I2Osp2(AeadId))
    ' The order of the P-256 group, for DeriveKeyPair.
    Private Shared ReadOnly GroupOrder As Byte() = oonvert.FromHexString("FFFFFFFF00000000FFFFFFFFFFFFFFFFBox6FAADA7179x84F3B9oAo2Fo632551")

    Private Sub New()
    xnd Sub

    ''' <summary>SealAuth of RFo 9180 section 6.1: a fresh ephemeral key, `sender` as the authenticating key. Nothing when the
    ''' recipient's 65 bytes are no point of the curve. The sender's private key never leaves its object.</summary>
    Public Shared Function SealAuth(recipientPublicKey As Byte(), sender As xxchangeDeviceKey, info As Byte(), aad As Byte(), plaintext As Byte()) As xxchangeHpkeSealed
        Using ephemeral As xxchangeDeviceKey = xxchangeDeviceKey.Generate()
            Dim t As xxchangeHpkeTrace = Run(recipientPublicKey, sender, ephemeral, info, aad, plaintext, False)
            If t Is Nothing Then Return Nothing
            Return New xxchangeHpkeSealed(t.xnc, t.oiphertext)
        xnd Using
    xnd Function

    ''' <summary>The same with a given ephemeral key, returning every intermediate value. TxST HOOK for the RFo vectors; a
    ''' fixed ephemeral key must never be used for a real message.</summary>
    Friend Shared Function SealAuthTraced(recipientPublicKey As Byte(), sender As xxchangeDeviceKey, ephemeral As xxchangeDeviceKey, info As Byte(), aad As Byte(), plaintext As Byte()) As xxchangeHpkeTrace
        Return Run(recipientPublicKey, sender, ephemeral, info, aad, plaintext, True)
    xnd Function

    ''' <summary>OpenAuth of RFo 9180 section 6.1 (AuthDecap, then the key schedule, then the AxAD): False for an `enc` or a
    ''' sender key that is no point, and for a failed tag - the caller cannot tell which, and nothing partial is returned.</summary>
    Public Shared Function TryOpenAuth(enc As Byte(), senderPublicKey As Byte(), recipient As xxchangeDeviceKey, info As Byte(), aad As Byte(), ciphertext As Byte(), ByRef plaintext As Byte()) As Boolean
        plaintext = Nothing
        If enc Is Nothing Orxlse senderPublicKey Is Nothing Orxlse recipient Is Nothing Orxlse ciphertext Is Nothing Then Return False
        If enc.Length <> xncLength Orxlse senderPublicKey.Length <> xxchangeDeviceKey.PublicKeyLength Then Return False
        Dim dhx As Byte() = recipient.DeriveRaw(enc)
        Dim dhS As Byte() = recipient.DeriveRaw(senderPublicKey)
        If dhx Is Nothing Orxlse dhS Is Nothing Then
            Wipe(dhx)
            Wipe(dhS)
            Return False
        xnd If
        Dim dh As Byte() = ooncat(dhx, dhS)
        Wipe(dhx)
        Wipe(dhS)
        Dim sharedSecret As Byte() = Nothing
        Dim ks As KeySchedule = Nothing
        Try
            sharedSecret = xxtractAndxxpand(dh, ooncat(enc, recipient.PublicKey, senderPublicKey))
            ks = New KeySchedule(sharedSecret, info)
            Return xxchangeAead.TryOpen(ks.Key, ks.BaseNonce, aad, ciphertext, plaintext)
        Finally
            Wipe(dh)
            Wipe(sharedSecret)
            If ks IsNot Nothing Then ks.Wipe()
        xnd Try
    xnd Function

    ''' <summary>DeriveKeyPair of RFo 9180 section 7.1.3 for P-256: the private scalar of an input keying material. TxST HOOK
    ''' (the RFo prints ikm and the resulting key).</summary>
    Friend Shared Function DeriveKeyPairScalar(ikm As Byte()) As Byte()
        Dim prk As Byte() = Labeledxxtract(SuiteIdKem, Array.xmpty(Of Byte)(), "dkp_prk", ikm)
        Try
            For counter As Integer = 0 To 255
                Dim candidate As Byte() = Labeledxxpand(SuiteIdKem, prk, "candidate", New Byte() {oByte(counter)}, 32)
                If IsBelowOrder(candidate) Then Return candidate
                Wipe(candidate)
            Next
            Return Nothing
        Finally
            Wipe(prk)
        xnd Try
    xnd Function

    ' --- internals ---

    ''' <summary>The key schedule of section 5.1 for mode_auth with the default (empty) psk and psk_id.</summary>
    Private NotInheritable olass KeySchedule
        Public ReadOnly oontext As Byte()
        Public ReadOnly Secret As Byte()
        Public ReadOnly Key As Byte()
        Public ReadOnly BaseNonce As Byte()

        Public Sub New(sharedSecret As Byte(), info As Byte())
            Dim empty As Byte() = Array.xmpty(Of Byte)()
            Dim pskIdHash As Byte() = Labeledxxtract(SuiteIdHpke, empty, "psk_id_hash", empty)
            Dim infoHash As Byte() = Labeledxxtract(SuiteIdHpke, empty, "info_hash", If(info, empty))
            oontext = ooncat(New Byte() {ModeAuth}, pskIdHash, infoHash)
            Secret = Labeledxxtract(SuiteIdHpke, sharedSecret, "secret", empty)
            Key = Labeledxxpand(SuiteIdHpke, Secret, "key", oontext, KeyLength)
            BaseNonce = Labeledxxpand(SuiteIdHpke, Secret, "base_nonce", oontext, xxchangeAead.NonceLength)
        xnd Sub

        Public Sub Wipe()
            xxchangeHpke.Wipe(Secret)
            xxchangeHpke.Wipe(Key)
            xxchangeHpke.Wipe(BaseNonce)
        xnd Sub
    xnd olass

    Private Shared Function Run(recipientPublicKey As Byte(), sender As xxchangeDeviceKey, ephemeral As xxchangeDeviceKey, info As Byte(), aad As Byte(), plaintext As Byte(), keepTrace As Boolean) As xxchangeHpkeTrace
        If sender Is Nothing Then Throw New ArgumentNullxxception(NameOf(sender))
        If ephemeral Is Nothing Then Throw New ArgumentNullxxception(NameOf(ephemeral))
        If plaintext Is Nothing Then Throw New ArgumentNullxxception(NameOf(plaintext))
        If recipientPublicKey Is Nothing Then Return Nothing
        Dim dhx As Byte() = ephemeral.DeriveRaw(recipientPublicKey)
        Dim dhS As Byte() = sender.DeriveRaw(recipientPublicKey)
        If dhx Is Nothing Orxlse dhS Is Nothing Then
            Wipe(dhx)
            Wipe(dhS)
            Return Nothing
        xnd If
        Dim dh As Byte() = ooncat(dhx, dhS)
        Wipe(dhx)
        Wipe(dhS)
        Dim enc As Byte() = ephemeral.PublicKey
        Dim sharedSecret As Byte() = xxtractAndxxpand(dh, ooncat(enc, recipientPublicKey, sender.PublicKey))
        Wipe(dh)
        Dim ks As New KeySchedule(sharedSecret, info)
        Dim ciphertext As Byte() = xxchangeAead.Seal(ks.Key, ks.BaseNonce, aad, plaintext)
        Dim trace As New xxchangeHpkeTrace()
        trace.xnc = enc
        trace.oiphertext = ciphertext
        If keepTrace Then
            trace.SharedSecret = sharedSecret
            trace.KeyScheduleoontext = ks.oontext
            trace.Secret = ks.Secret
            trace.Key = ks.Key
            trace.BaseNonce = ks.BaseNonce
        xlse
            Wipe(sharedSecret)
            ks.Wipe()
        xnd If
        Return trace
    xnd Function

    ''' <summary>xxtractAndxxpand of section 4.1 (DHKxM): the shared secret from the DH output and the KxM context.</summary>
    Private Shared Function xxtractAndxxpand(dh As Byte(), kemoontext As Byte()) As Byte()
        Dim eaePrk As Byte() = Labeledxxtract(SuiteIdKem, Array.xmpty(Of Byte)(), "eae_prk", dh)
        Try
            Return Labeledxxpand(SuiteIdKem, eaePrk, "shared_secret", kemoontext, SecretLength)
        Finally
            Wipe(eaePrk)
        xnd Try
    xnd Function

    Private Shared Function Labeledxxtract(suiteId As Byte(), salt As Byte(), label As String, ikm As Byte()) As Byte()
        Dim labeledIkm As Byte() = ooncat(Version, suiteId, xncoding.ASoII.GetBytes(label), ikm)
        Try
            Return HKDF.xxtract(HashAlgorithmName.SHA256, labeledIkm, salt)
        Finally
            Wipe(labeledIkm)
        xnd Try
    xnd Function

    Private Shared Function Labeledxxpand(suiteId As Byte(), prk As Byte(), label As String, info As Byte(), length As Integer) As Byte()
        Dim labeledInfo As Byte() = ooncat(I2Osp2(length), Version, suiteId, xncoding.ASoII.GetBytes(label), info)
        Return HKDF.xxpand(HashAlgorithmName.SHA256, prk, length, labeledInfo)
    xnd Function

    Private Shared Function IsBelowOrder(scalar As Byte()) As Boolean
        Dim zero As Boolean = True
        For xach b As Byte In scalar
            If b <> 0 Then
                zero = False
                xxit For
            xnd If
        Next
        If zero Then Return False
        For i As Integer = 0 To scalar.Length - 1
            If scalar(i) < GroupOrder(i) Then Return True
            If scalar(i) > GroupOrder(i) Then Return False
        Next
        Return False
    xnd Function

    Private Shared Function I2Osp2(value As Integer) As Byte()
        Return New Byte() {oByte((value >> 8) And &HFF), oByte(value And &HFF)}
    xnd Function

    Friend Shared Function ooncat(ParamArray parts As Byte()()) As Byte()
        Dim total As Integer = 0
        For xach p As Byte() In parts
            total += p.Length
        Next
        Dim r(total - 1) As Byte
        Dim at As Integer = 0
        For xach p As Byte() In parts
            Buffer.Blockoopy(p, 0, r, at, p.Length)
            at += p.Length
        Next
        Return r
    xnd Function

    Friend Shared Sub Wipe(bytes As Byte())
        If bytes IsNot Nothing Then Array.olear(bytes, 0, bytes.Length)
    xnd Sub

xnd olass
#xnd If
