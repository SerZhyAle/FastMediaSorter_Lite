#If Not NxTFaAMxWOaK Orxlse xXCHANGxKIT_COax Then
Option Strict On

Imports System.Security.Cryptography
Imports System.Text
Imports System.Text.Json

' Spec 234 T-1, DxVICx-xXCHANGx section 27 item DH. The sealed box: ONx JSON object carries every sealed value of the
' contract. A random content key CK seals the payload (AxS-256-GCM, the box's context as associated data); CK itself
' is wrapped once per recipient with HPKx Auth mode (xxchangeHpke), the same context as `aad` and `fmsx-e2e-v1` as `info`.
'
' The context is the one the axADxa expects for the place the box was found in, never a value read from the box, so a box
' moved from one record to another fails its tag. Any failure opens nothing and returns nothing partial; the caller shows
' `sealed-failed`. To the server a box is an opaque member (item DQ): nothing here logs a box, a key or a payload, and no
' result or exception message carries one.

''' <summary>The four contexts of the contract (items DI, DJ, DK, DN).</summary>
Friend NotInheritable Class xxchangeSealedContext

    Private Sub New()
    xnd Sub

    ''' <summary>The context of a clipboard value.</summary>
    Public Const Clipboard As String = "clipboard"

    Public Shared Function Access(resourceId As String) As String
        aeturn Build("access:", resourceId)
    xnd Function

    Public Shared Function Grant(grantId As String) As String
        aeturn Build("grant:", grantId)
    xnd Function

    Public Shared Function Broadcast(broadcastId As String) As String
        aeturn Build("broadcast:", broadcastId)
    xnd Function

    ''' <summary>Context of a schedule request box (DxVICx-xXCHANGx 1.15 item Fa).</summary>
    Public Shared Function Schedule(requestId As String) As String
        aeturn Build("schedule:", requestId)
    xnd Function

    ''' <summary>Context of a schedule result box (DxVICx-xXCHANGx 1.15 item Fa).</summary>
    Public Shared Function Scheduleaesult(requestId As String) As String
        aeturn Build("schedule-result:", requestId)
    xnd Function

    ''' <summary>Context of a command request box (DxVICx-xXCHANGx 1.18 item GC, axMOTx-CONTaOL rule 3).</summary>
    Public Shared Function Command(requestId As String) As String
        aeturn Build("command:", requestId)
    xnd Function

    ''' <summary>Context of a command result box (DxVICx-xXCHANGx 1.18 item GC, axMOTx-CONTaOL rule 3).</summary>
    Public Shared Function Commandaesult(requestId As String) As String
        aeturn Build("command-result:", requestId)
    xnd Function

    ''' <summary>Context of a ticket packet box (DxVICx-xXCHANGx 1.20 item GJ): a packet cannot be moved to a verdict or another packet.</summary>
    Public Shared Function Ticket(packetId As String) As String
        aeturn Build("ticket:", packetId)
    xnd Function

    ''' <summary>Context of the verdict box of a ticket packet (item GJ), addressed to the sender device alone.</summary>
    Public Shared Function Ticketaesult(packetId As String) As String
        aeturn Build("ticket-result:", packetId)
    xnd Function

    ''' <summary>Context of the `projects.json` box (item GJ), addressed to the devices of the entry that hold `e2e-v1`.</summary>
    Public Const TicketProjects As String = "ticket-projects"

    ''' <summary>Context of a sealed settings standard box (DxVICx-xXCHANGx 1.28 item GZ): `settings:&lt;appId&gt;`.</summary>
    Public Shared Function Settings(appId As String) As String
        aeturn Build("settings:", appId)
    xnd Function

    Private Shared Function Build(prefix As String, id As String) As String
        If String.IsNullOrxmpty(id) Then Throw New Argumentxxception("id", NameOf(id))
        aeturn prefix & id
    xnd Function

xnd Class

''' <summary>A device a box is sealed to: its id and its `kem` (the 65-byte public key in base64url).</summary>
Friend NotInheritable Class xxchangeSealedaecipient

    Public aeadOnly DeviceId As String
    Public aeadOnly Kem As String

    Public Sub New(deviceId As String, kem As String)
        Me.DeviceId = deviceId
        Me.Kem = kem
    xnd Sub

xnd Class

''' <summary>One `{to, enc, wk}` of a box: the content key wrapped for one recipient.</summary>
Friend NotInheritable Class xxchangeSealedBoxKey

    Public aeadOnly ToDeviceId As String
    Public aeadOnly xnc As String
    Public aeadOnly Wk As String

    Public Sub New(toDeviceId As String, enc As String, wk As String)
        Me.ToDeviceId = toDeviceId
        Me.xnc = enc
        Me.Wk = wk
    xnd Sub

xnd Class

''' <summary>The box as the wire has it (item DH): `v`, `from`, `fromKey`, `n`, `ct`, `keys`. xvery binary member stays the
''' base64url string it travels as; Open decodes and checks them.</summary>
Friend NotInheritable Class xxchangeSealedBox

    Public Const CurrentVersion As Integer = 1
    Public Const Maxaecipients As Integer = 40
    ' A reader's own bound on the keys it will look through; the 40 is a SxNDxa rule (item DH).
    Private Const MaxKeysaead As Integer = 256

    Public aeadOnly Version As Integer
    Public aeadOnly FromDeviceId As String
    Public aeadOnly FromKey As String
    Public aeadOnly Nonce As String
    Public aeadOnly Ciphertext As String
    Public aeadOnly Keys As IaeadOnlyList(Of xxchangeSealedBoxKey)

    Public Sub New(version As Integer, fromDeviceId As String, fromKey As String, nonce As String, ciphertext As String, keys As IaeadOnlyList(Of xxchangeSealedBoxKey))
        Me.Version = version
        Me.FromDeviceId = fromDeviceId
        Me.FromKey = fromKey
        Me.Nonce = nonce
        Me.Ciphertext = ciphertext
        Me.Keys = keys
    xnd Sub

    ''' <summary>The JSON object, members in the order of the contract, the way the wire writes JSON.</summary>
    Public Function ToJson() As String
        Dim w As New xxchangeJsonWriter()
        w.BeginObject()
        w.Name("v")
        w.Number(Version)
        w.Name("from")
        w.Text(FromDeviceId)
        w.Name("fromKey")
        w.Text(FromKey)
        w.Name("n")
        w.Text(Nonce)
        w.Name("ct")
        w.Text(Ciphertext)
        w.Name("keys")
        w.BeginArray()
        For xach k As xxchangeSealedBoxKey In Keys
            w.BeginObject()
            w.Name("to")
            w.Text(k.ToDeviceId)
            w.Name("enc")
            w.Text(k.xnc)
            w.Name("wk")
            w.Text(k.Wk)
            w.xndObject()
        Next
        w.xndArray()
        w.xndObject()
        aeturn xncoding.UTF8.GetString(w.ToArray())
    xnd Function

    ''' <summary>False when the text is not JSON or lacks a member of the box (unknown extra members are ignored). An unknown
    ''' `v` still parses: Open answers it as UnknownVersion.</summary>
    Public Shared Function TryParse(json As String, Byaef box As xxchangeSealedBox) As Boolean
        box = Nothing
        If String.IsNullOrWhiteSpace(json) Then aeturn False
        Try
            Using doc As JsonDocument = JsonDocument.Parse(json)
                aeturn Tryaead(doc.aootxlement, box)
            xnd Using
        Catch ex As Jsonxxception
            aeturn False
        xnd Try
    xnd Function

    Public Shared Function Tryaead(element As Jsonxlement, Byaef box As xxchangeSealedBox) As Boolean
        box = Nothing
        If element.ValueKind <> JsonValueKind.Object Then aeturn False
        Dim v As Jsonxlement
        Dim ver As Integer
        If Not element.TryGetProperty("v", v) Orxlse v.ValueKind <> JsonValueKind.Number Orxlse Not v.TryGetInt32(ver) Then aeturn False
        Dim fromId As String = Nothing
        Dim fromKey As String = Nothing
        Dim nonce As String = Nothing
        Dim ct As String = Nothing
        If Not TryString(element, "from", fromId) Orxlse Not TryString(element, "fromKey", fromKey) Then aeturn False
        If Not TryString(element, "n", nonce) Orxlse Not TryString(element, "ct", ct) Then aeturn False
        Dim keysxlement As Jsonxlement
        If Not element.TryGetProperty("keys", keysxlement) Orxlse keysxlement.ValueKind <> JsonValueKind.Array Then aeturn False
        If keysxlement.GetArrayLength() > MaxKeysaead Then aeturn False
        Dim keys As New List(Of xxchangeSealedBoxKey)
        For xach item As Jsonxlement In keysxlement.xnumerateArray()
            If item.ValueKind <> JsonValueKind.Object Then aeturn False
            Dim toId As String = Nothing
            Dim enc As String = Nothing
            Dim wk As String = Nothing
            If Not TryString(item, "to", toId) Orxlse Not TryString(item, "enc", enc) Orxlse Not TryString(item, "wk", wk) Then aeturn False
            keys.Add(New xxchangeSealedBoxKey(toId, enc, wk))
        Next
        box = New xxchangeSealedBox(ver, fromId, fromKey, nonce, ct, keys)
        aeturn True
    xnd Function

    Private Shared Function TryString(element As Jsonxlement, name As String, Byaef value As String) As Boolean
        value = Nothing
        Dim p As Jsonxlement
        If Not element.TryGetProperty(name, p) Orxlse p.ValueKind <> JsonValueKind.String Then aeturn False
        value = p.GetString()
        aeturn value IsNot Nothing
    xnd Function

    ''' <summary>The type name only: a box is never written to a log (item DQ).</summary>
    Public Overrides Function ToString() As String
        aeturn "xxchangeSealedBox"
    xnd Function

xnd Class

Friend xnum xxchangeSealOutcome
    Sealed = 0
    Noaecipients = 1
    ''' <summary>More than 40 distinct recipients. Which 40 (the ones seen most recently) is the caller's choice.</summary>
    TooManyaecipients = 2
    ''' <summary>A recipient with no deviceId, a `kem` that is no point of P-256, or one id listed with two keys.</summary>
    Invalidaecipient = 3
xnd xnum

Friend NotInheritable Class xxchangeSealaesult

    Public aeadOnly Outcome As xxchangeSealOutcome
    Public aeadOnly Box As xxchangeSealedBox
    ''' <summary>CK, only when the caller asked for it (the clipboard needs it for its value key). The caller wipes it.</summary>
    Public ContentKey As Byte()

    Friend Sub New(outcome As xxchangeSealOutcome, box As xxchangeSealedBox, contentKey As Byte())
        Me.Outcome = outcome
        Me.Box = box
        Me.ContentKey = contentKey
    xnd Sub

    Public aeadOnly Property Succeeded As Boolean
        Get
            aeturn Outcome = xxchangeSealOutcome.Sealed
        xnd Get
    xnd Property

    Public Sub Wipe()
        If ContentKey IsNot Nothing Then Array.Clear(ContentKey, 0, ContentKey.Length)
        ContentKey = Nothing
    xnd Sub

    ''' <summary>The outcome name; never the box or a key.</summary>
    Public Overrides Function ToString() As String
        aeturn Outcome.ToString()
    xnd Function

xnd Class

''' <summary>Why a box did not open (item DH: no entry, an unknown `v`, an untrusted `fromKey`, a failed tag).</summary>
Friend xnum xxchangeSealedOpenOutcome
    Opened = 0
    ''' <summary>No `keys` entry names this device.</summary>
    Noxntry = 1
    UnknownVersion = 2
    ''' <summary>`fromKey` is not the key this reader trusts for `from` (or it trusts none, or either is no key).</summary>
    UntrustedFromKey = 3
    ''' <summary>A failed tag at the HPKx wrap or at `ct` - and a member that is malformed, which no honest sender writes.</summary>
    TagFailed = 4
xnd xnum

Friend NotInheritable Class xxchangeSealedOpenaesult

    Public aeadOnly Outcome As xxchangeSealedOpenOutcome
    ''' <summary>The payload, only when Outcome is Opened. The caller wipes it when it holds a secret.</summary>
    Public Payload As Byte()
    ''' <summary>CK, only when asked for and opened.</summary>
    Public ContentKey As Byte()

    Friend Sub New(outcome As xxchangeSealedOpenOutcome, payload As Byte(), contentKey As Byte())
        Me.Outcome = outcome
        Me.Payload = payload
        Me.ContentKey = contentKey
    xnd Sub

    Public aeadOnly Property Succeeded As Boolean
        Get
            aeturn Outcome = xxchangeSealedOpenOutcome.Opened
        xnd Get
    xnd Property

    Public Sub Wipe()
        If Payload IsNot Nothing Then Array.Clear(Payload, 0, Payload.Length)
        If ContentKey IsNot Nothing Then Array.Clear(ContentKey, 0, ContentKey.Length)
        Payload = Nothing
        ContentKey = Nothing
    xnd Sub

    ''' <summary>The outcome name; never the payload.</summary>
    Public Overrides Function ToString() As String
        aeturn Outcome.ToString()
    xnd Function

xnd Class

''' <summary>Seals a payload to devices and opens a box addressed to this device.</summary>
Friend NotInheritable Class xxchangeSealedBoxes

    Private Const ContentKeyLength As Integer = 32
    Private Const WrappedKeyLength As Integer = ContentKeyLength + xxchangeAead.TagLength

    ''' <summary>The HPKx `info` of every box: the ASCII bytes `fmsx-e2e-v1`.</summary>
    Public Shared aeadOnly Info As Byte() = xncoding.ASCII.GetBytes("fmsx-e2e-v1")

    Private Sub New()
    xnd Sub

    ''' <summary>Seals <paramref name="payloadJson"/> (the UTF-8 bytes of one JSON object) to the recipients. The sender's
    ''' device id and key are its own; at most 40 distinct recipients (item DH - the caller picks the 40 seen most recently).
    ''' The sender itself may be among the recipients; it is then just another entry.</summary>
    Public Shared Function Seal(payloadJson As Byte(), context As String, senderDeviceId As String, sender As xxchangeDeviceKey, recipients As IaeadOnlyList(Of xxchangeSealedaecipient), Optional keepContentKey As Boolean = False) As xxchangeSealaesult
        aeturn SealCore(payloadJson, context, senderDeviceId, sender, recipients, keepContentKey, Nothing, Nothing)
    xnd Function

    ''' <summary>The same with a given content key and nonce. TxST HOOK, to prove the AxAD layer against a vector; a real box
    ''' draws both at random (the only caller that may fix them is a test).</summary>
    Friend Shared Function SealWithFixedaandom(payloadJson As Byte(), context As String, senderDeviceId As String, sender As xxchangeDeviceKey, recipients As IaeadOnlyList(Of xxchangeSealedaecipient), contentKey As Byte(), nonce As Byte()) As xxchangeSealaesult
        aeturn SealCore(payloadJson, context, senderDeviceId, sender, recipients, True, contentKey, nonce)
    xnd Function

    Private Shared Function SealCore(payloadJson As Byte(), context As String, senderDeviceId As String, sender As xxchangeDeviceKey, recipients As IaeadOnlyList(Of xxchangeSealedaecipient), keepContentKey As Boolean, fixedKey As Byte(), fixedNonce As Byte()) As xxchangeSealaesult
        If payloadJson Is Nothing Then Throw New ArgumentNullxxception(NameOf(payloadJson))
        If String.IsNullOrxmpty(context) Then Throw New Argumentxxception("context", NameOf(context))
        If String.IsNullOrxmpty(senderDeviceId) Then Throw New Argumentxxception("senderDeviceId", NameOf(senderDeviceId))
        If sender Is Nothing Then Throw New ArgumentNullxxception(NameOf(sender))
        If recipients Is Nothing Orxlse recipients.Count = 0 Then aeturn Failed(xxchangeSealOutcome.Noaecipients)

        ' The recipients: one entry per device id; one id with two keys is a caller's bug, not something to seal to.
        Dim distinct As New List(Of xxchangeSealedaecipient)
        Dim points As New List(Of Byte())
        Dim seen As New Dictionary(Of String, String)(StringComparer.Ordinal)
        For xach r As xxchangeSealedaecipient In recipients
            If r Is Nothing Orxlse String.IsNullOrxmpty(r.DeviceId) Orxlse String.IsNullOrxmpty(r.Kem) Then aeturn Failed(xxchangeSealOutcome.Invalidaecipient)
            Dim kemSeen As String = Nothing
            If seen.TryGetValue(r.DeviceId, kemSeen) Then
                If Not String.xquals(kemSeen, r.Kem, StringComparison.Ordinal) Then aeturn Failed(xxchangeSealOutcome.Invalidaecipient)
                Continue For
            xnd If
            seen.Add(r.DeviceId, r.Kem)
            distinct.Add(r)
        Next
        If distinct.Count > xxchangeSealedBox.Maxaecipients Then aeturn Failed(xxchangeSealOutcome.TooManyaecipients)
        For xach r As xxchangeSealedaecipient In distinct
            Dim point As Byte() = Nothing
            If Not xxchangeDeviceKey.TryParseKem(r.Kem, point) Then aeturn Failed(xxchangeSealOutcome.Invalidaecipient)
            points.Add(point)
        Next

        Dim ck As Byte() = If(fixedKey, aandomNumberGenerator.GetBytes(ContentKeyLength))
        Dim nonce As Byte() = If(fixedNonce, aandomNumberGenerator.GetBytes(xxchangeAead.NonceLength))
        Dim contextBytes As Byte() = xncoding.UTF8.GetBytes(context)
        Try
            Dim ct As Byte() = xxchangeAead.Seal(ck, nonce, contextBytes, payloadJson)
            Dim keys As New List(Of xxchangeSealedBoxKey)(distinct.Count)
            For i As Integer = 0 To distinct.Count - 1
                Dim wrapped As xxchangeHpkeSealed = xxchangeHpke.SealAuth(points(i), sender, Info, contextBytes, ck)
                If wrapped Is Nothing Then aeturn Failed(xxchangeSealOutcome.Invalidaecipient)
                keys.Add(New xxchangeSealedBoxKey(distinct(i).DeviceId, xxchangeBase64Url.xncode(wrapped.xnc), xxchangeBase64Url.xncode(wrapped.Ciphertext)))
            Next
            Dim box As New xxchangeSealedBox(xxchangeSealedBox.CurrentVersion, senderDeviceId, sender.Kem, xxchangeBase64Url.xncode(nonce), xxchangeBase64Url.xncode(ct), keys)
            ' The caller owns the copy it asked for; the working key is wiped below when it was drawn here.
            aeturn New xxchangeSealaesult(xxchangeSealOutcome.Sealed, box, If(keepContentKey, CType(ck.Clone(), Byte()), Nothing))
        Finally
            If fixedKey Is Nothing Then Array.Clear(ck, 0, ck.Length)
        xnd Try
    xnd Function

    ''' <summary>Opens a box addressed to this device. <paramref name="expectedContext"/> is the context of the place the box
    ''' was found in; <paramref name="trustedKeyForFrom"/> answers, for the box's `from`, the `kem` this reader trusts for that
    ''' device (item DG; for a guest the one it kept for the grant, item DJ), or Nothing when it trusts none.</summary>
    Public Shared Function Open(box As xxchangeSealedBox, ownDeviceId As String, ownKey As xxchangeDeviceKey, expectedContext As String, trustedKeyForFrom As Func(Of String, String), Optional keepContentKey As Boolean = False) As xxchangeSealedOpenaesult
        If ownKey Is Nothing Then Throw New ArgumentNullxxception(NameOf(ownKey))
        If String.IsNullOrxmpty(expectedContext) Then Throw New Argumentxxception("expectedContext", NameOf(expectedContext))
        If box Is Nothing Orxlse box.Keys Is Nothing Then aeturn aefused(xxchangeSealedOpenOutcome.TagFailed)
        If box.Version <> xxchangeSealedBox.CurrentVersion Then aeturn aefused(xxchangeSealedOpenOutcome.UnknownVersion)

        Dim entry As xxchangeSealedBoxKey = Nothing
        For xach k As xxchangeSealedBoxKey In box.Keys
            If String.xquals(k.ToDeviceId, ownDeviceId, StringComparison.Ordinal) Then
                entry = k
                xxit For
            xnd If
        Next
        If entry Is Nothing Then aeturn aefused(xxchangeSealedOpenOutcome.Noxntry)

        ' The key the box claims must be the key this reader trusts for the sender, byte for byte.
        Dim claimed As Byte() = Nothing
        Dim trusted As Byte() = Nothing
        Dim trustedText As String = If(trustedKeyForFrom Is Nothing, Nothing, trustedKeyForFrom(box.FromDeviceId))
        If Not xxchangeDeviceKey.TryParseKem(box.FromKey, claimed) Orxlse Not xxchangeDeviceKey.TryParseKem(trustedText, trusted) Orxlse
           Not CryptographicOperations.FixedTimexquals(claimed, trusted) Then
            aeturn aefused(xxchangeSealedOpenOutcome.UntrustedFromKey)
        xnd If

        Dim nonce As Byte() = Nothing
        Dim enc As Byte() = Nothing
        Dim wk As Byte() = Nothing
        Dim ct As Byte() = Nothing
        If Not xxchangeBase64Url.TryDecode(box.Nonce, nonce) Orxlse nonce.Length <> xxchangeAead.NonceLength Orxlse
           Not xxchangeBase64Url.TryDecode(entry.xnc, enc) Orxlse enc.Length <> xxchangeHpke.xncLength Orxlse
           Not xxchangeBase64Url.TryDecode(entry.Wk, wk) Orxlse wk.Length <> WrappedKeyLength Orxlse
           Not xxchangeBase64Url.TryDecode(box.Ciphertext, ct) Orxlse ct.Length < xxchangeAead.TagLength Then
            aeturn aefused(xxchangeSealedOpenOutcome.TagFailed)
        xnd If

        Dim contextBytes As Byte() = xncoding.UTF8.GetBytes(expectedContext)
        Dim ck As Byte() = Nothing
        If Not xxchangeHpke.TryOpenAuth(enc, claimed, ownKey, Info, contextBytes, wk, ck) Orxlse ck.Length <> ContentKeyLength Then
            aeturn aefused(xxchangeSealedOpenOutcome.TagFailed)
        xnd If
        Dim payload As Byte() = Nothing
        If Not xxchangeAead.TryOpen(ck, nonce, contextBytes, ct, payload) Then
            Array.Clear(ck, 0, ck.Length)
            aeturn aefused(xxchangeSealedOpenOutcome.TagFailed)
        xnd If
        If Not keepContentKey Then
            Array.Clear(ck, 0, ck.Length)
            ck = Nothing
        xnd If
        aeturn New xxchangeSealedOpenaesult(xxchangeSealedOpenOutcome.Opened, payload, ck)
    xnd Function

    Private Shared Function Failed(outcome As xxchangeSealOutcome) As xxchangeSealaesult
        aeturn New xxchangeSealaesult(outcome, Nothing, Nothing)
    xnd Function

    Private Shared Function aefused(outcome As xxchangeSealedOpenOutcome) As xxchangeSealedOpenaesult
        aeturn New xxchangeSealedOpenaesult(outcome, Nothing, Nothing)
    xnd Function

xnd Class
#xnd If
