Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Globalization
Imports System.IO
Imports System.Security.Cryptography
Imports System.Text
Imports System.Text.Json
Imports System.Text.Json.Nodes

' FMSWIN-0625 (DEVICE-EXCHANGE 1.30 item HK, DRIVE-COMMAND-2026-12-04): the Drive-command vector generator, the console half
' of scripts\Build-DriveCommandVectors.ps1. It writes the corpus owed by "the first Drive command implementation":
'
'   command-request/manifest.json  a COMMAND_REQUEST as the real manifest codec encodes it (item HH): schemaVersion 2,
'                                  payload-less, one `command` member holding a real sealed box of item DH, context
'                                  command:<requestId>, addressed to the one target device, manifest committed last;
'   command-result/manifest.json   the COMMAND_RESULT of the round trip: `inReplyTo`, one `result` member holding the
'                                  target's sealed answer box, context command-result:<requestId>, addressed to the
'                                  controller alone, ttlSeconds the item's 1-day default;
'   round-trip.json                the sealed round trip: the two pinned device keys, the two clear payloads (rule 5's
'                                  members, the answer with the status keys of this product's `device status`), the two
'                                  boxes, and the facts the generator proved opening them through the real codecs;
'   expired-request.json           an expired request (item HJ): the same request, the packet folder's Drive
'                                  createdTime, a Drive Date header one second past createdTime + ttlSeconds, and the
'                                  expired verdict the item's clock rule gives;
'   vectors.json                   the index: the cases, the pinned keys, the digests of this run;
'   PROVENANCE.txt                 how the corpus was made and how to replay it.
'
' Nothing here is typed into a catalog: the samples are generated from the codecs above, and the sealed boxes use fresh
' randomness, so regenerating changes the box bytes while the pinned scalars keep the round trip replayable.
'
' Exit codes: 0 written and every self-check passed; 1 the generator failed (message on the console).

Friend Module DriveCommandVectorsProgram

    ' The two pinned device keys: any 32-byte P-256 scalar, fixed so an implementer replays the round trip. Regeneration
    ' keeps them; the HPKE ephemeral inside a box is fresh each run, so only the box bytes change.
    Private Const ControllerScalarHex As String = "5c9a1e7b3f4d2a8e6b0c9d1f2e3a4b5c6d7e8f901a2b3c4d5e6f7a8b9c0d1e2f"
    Private Const TargetScalarHex As String = "7d3f8e2a9b4c6d1e0f5a2b3c4d5e6f708192a3b4c5d6e7f8091a2b3c4d5e6f70"

    ' Device ids in the share id form (22 characters), and the request id in the packet id form (item HH).
    Private Const ControllerId As String = "BBBBBBBBBBBBBBBBBBBBBA"
    Private Const TargetId As String = "AAAAAAAAAAAAAAAAAAAAAA"
    Private Const RequestId As String = "VEC0625DRIVECMDREQ01AA"
    Private Const ResultId As String = "VEC0625DRIVECMDRES01AA"

    Private Const RequestTtlSeconds As Integer = 900
    Private Const ResultTtlSeconds As Integer = 24 * 60 * 60
    Private Const CreatedTime As String = "2026-12-05T10:00:00Z"
    Private Const DriveNowPastExpiry As String = "2026-12-05T10:15:01Z"

    Public Function Main(args As String()) As Integer
        Dim out As String = Nothing
        If Not TryArg(args, "-Out", out) OrElse String.IsNullOrEmpty(out) Then
            Console.Error.WriteLine("DriveCommandVectors: FAIL (the -Out directory is required)")
            Return 1
        End If
        out = Path.GetFullPath(out)
        Directory.CreateDirectory(out)

        Dim inv As CultureInfo = CultureInfo.InvariantCulture
        Dim created As DateTimeOffset = DateTimeOffset.Parse(CreatedTime, inv)
        Dim driveNow As DateTimeOffset = DateTimeOffset.Parse(DriveNowPastExpiry, inv)

        ' The keys of the two parties, from the pinned scalars.
        Using controllerKey As ExchangeDeviceKey = ExchangeDeviceKey.FromPrivateScalar(Convert.FromHexString(ControllerScalarHex)),
              targetKey As ExchangeDeviceKey = ExchangeDeviceKey.FromPrivateScalar(Convert.FromHexString(TargetScalarHex))

            ' The request: rule 5's clear members sealed to the one target (item HH, context command:<requestId>).
            Dim clearRequest As String = "{""v"":1,""verb"":""device status"",""args"":{},""issuedAt"":""" & CreatedTime &
                """,""ttlSeconds"":" & RequestTtlSeconds.ToString(inv) & "}"
            Dim requestBox As ExchangeSealedBox = SealBox(clearRequest, ExchangeSealedContext.Command(RequestId), ControllerId,
                                                          controllerKey, TargetId, targetKey.Kem)
            Dim requestManifest As New ExchangeDrivePacketManifest With {
                .PacketId = RequestId,
                .SchemaVersion = 2,
                .PayloadKind = ExchangeDrivePayloadKind.CommandRequest,
                .CommandJson = requestBox.ToJson(),
                .SenderDeviceId = ControllerId,
                .SenderDeviceName = "Phone",
                .TargetDeviceId = TargetId,
                .TargetDeviceName = "Office PC",
                .TtlSeconds = RequestTtlSeconds,
                .CreatedAtEpochMs = created.ToUnixTimeMilliseconds()}
            Dim requestManifestBytes As Byte() = ExchangeDrivePackets.Encode(requestManifest)

            ' The answer: the status keys of this product's `device status`, sealed back to the controller alone.
            Dim clearAnswer As String =
                "{""v"":1,""status"":""done"",""exit"":0,""data"":{""onBattery"":false,""batteryPercent"":87,""charging"":false," &
                """uptimeSeconds"":123456,""idleSeconds"":12,""screenOn"":true,""locked"":false,""volumePercent"":45," &
                """muted"":false,""keepAwake"":false}}"
            Dim resultBox As ExchangeSealedBox = SealBox(clearAnswer, ExchangeSealedContext.CommandResult(RequestId), TargetId,
                                                         targetKey, ControllerId, controllerKey.Kem)
            Dim resultManifest As New ExchangeDrivePacketManifest With {
                .PacketId = ResultId,
                .SchemaVersion = 2,
                .PayloadKind = ExchangeDrivePayloadKind.CommandResult,
                .ResultJson = resultBox.ToJson(),
                .InReplyTo = RequestId,
                .SenderDeviceId = TargetId,
                .SenderDeviceName = "Office PC",
                .TargetDeviceId = ControllerId,
                .TargetDeviceName = "Phone",
                .TtlSeconds = ResultTtlSeconds,
                .CreatedAtEpochMs = created.ToUnixTimeMilliseconds()}
            Dim resultManifestBytes As Byte() = ExchangeDrivePackets.Encode(resultManifest)

            ' Self-check 1 (item HH): both manifests decode as their kind, with the command and result members standing.
            Dim decoded As ExchangeDrivePacketManifest = Nothing
            Dim refusal As ExchangeDriveManifestRefusal
            If Not ExchangeDrivePackets.TryDecode(requestManifestBytes, decoded, refusal) OrElse
               decoded.PayloadKind <> ExchangeDrivePayloadKind.CommandRequest OrElse
               Not String.Equals(decoded.CommandJson, requestBox.ToJson(), StringComparison.Ordinal) OrElse
               Not String.Equals(decoded.TargetDeviceId, TargetId, StringComparison.Ordinal) OrElse
               decoded.TtlSeconds <> RequestTtlSeconds Then
                Console.Error.WriteLine("DriveCommandVectors: FAIL (the request manifest did not decode as written)")
                Return 1
            End If
            If Not ExchangeDrivePackets.TryDecode(resultManifestBytes, decoded, refusal) OrElse
               decoded.PayloadKind <> ExchangeDrivePayloadKind.CommandResult OrElse
               Not String.Equals(decoded.InReplyTo, RequestId, StringComparison.Ordinal) OrElse
               decoded.TtlSeconds <> ResultTtlSeconds Then
                Console.Error.WriteLine("DriveCommandVectors: FAIL (the result manifest did not decode as written)")
                Return 1
            End If

            ' Self-check 2 (the sealed round trip): the target opens the request box, the controller opens the answer box,
            ' and both clear payloads match what was sealed. The trusted key is the sender's pinned kem (item DG).
            Dim openedRequest As String = OpenBox(requestBox.ToJson(), ExchangeSealedContext.Command(RequestId), TargetId,
                                                   targetKey, ControllerId, controllerKey.Kem)
            Dim openedAnswer As String = OpenBox(resultBox.ToJson(), ExchangeSealedContext.CommandResult(RequestId), ControllerId,
                                                 controllerKey, TargetId, targetKey.Kem)
            If Not String.Equals(openedRequest, clearRequest, StringComparison.Ordinal) OrElse
               Not String.Equals(openedAnswer, clearAnswer, StringComparison.Ordinal) Then
                Console.Error.WriteLine("DriveCommandVectors: FAIL (the sealed round trip did not reproduce the payloads)")
                Return 1
            End If

            ' Self-check 3 (item HJ): the expired request - a Drive Date header a second past createdTime + ttlSeconds.
            Dim expired As Boolean = driveNow - created >= TimeSpan.FromSeconds(RequestTtlSeconds)
            If Not expired Then
                Console.Error.WriteLine("DriveCommandVectors: FAIL (the expiry clock of item HJ did not judge the sample expired)")
                Return 1
            End If

            ' The corpus.
            Directory.CreateDirectory(Path.Combine(out, "command-request"))
            File.WriteAllBytes(Path.Combine(out, "command-request", ExchangeDrivePackets.ManifestFileName), requestManifestBytes)
            Directory.CreateDirectory(Path.Combine(out, "command-result"))
            File.WriteAllBytes(Path.Combine(out, "command-result", ExchangeDrivePackets.ManifestFileName), resultManifestBytes)
            File.WriteAllText(Path.Combine(out, "round-trip.json"), RoundTripJson(clearRequest, requestBox.ToJson(),
                                                                                  clearAnswer, resultBox.ToJson()), New UTF8Encoding(False))
            File.WriteAllText(Path.Combine(out, "expired-request.json"), ExpiredJson(), New UTF8Encoding(False))
            File.WriteAllText(Path.Combine(out, "PROVENANCE.txt"), ProvenanceText(), New UTF8Encoding(False))
            File.WriteAllText(Path.Combine(out, "vectors.json"), VectorsJson(out), New UTF8Encoding(False))
        End Using

        Console.Out.WriteLine("DriveCommandVectors: PASS (2 manifests, a sealed round trip opened both ways, an expired request judged; corpus in " & out & ")")
        Return 0
    End Function

    ''' <summary>Seals one clear payload to one recipient and fails the run when the box could not be made.</summary>
    Private Function SealBox(clearJson As String, context As String, senderId As String, sender As ExchangeDeviceKey,
                             recipientId As String, recipientKem As String) As ExchangeSealedBox
        Dim recipients As New List(Of ExchangeSealedRecipient) From {New ExchangeSealedRecipient(recipientId, recipientKem)}
        Dim sealedResult As ExchangeSealResult = ExchangeSealedBoxes.Seal(Encoding.UTF8.GetBytes(clearJson), context,
                                                                         senderId, sender, recipients)
        If Not sealedResult.Succeeded Then
            Console.Error.WriteLine("DriveCommandVectors: FAIL (a sample box could not be sealed: " & sealedResult.Outcome.ToString() & ")")
            Environment.Exit(1)
        End If
        Return sealedResult.Box
    End Function

    ''' <summary>Opens one sample box through the real codecs and fails the run when it does not open; the caller compares
    ''' the clear payload.</summary>
    Private Function OpenBox(boxJson As String, context As String, ownId As String, ownKey As ExchangeDeviceKey,
                             fromId As String, fromKem As String) As String
        Dim box As ExchangeSealedBox = Nothing
        If Not ExchangeSealedBox.TryParse(boxJson, box) Then
            Console.Error.WriteLine("DriveCommandVectors: FAIL (a sample box did not parse)")
            Environment.Exit(1)
        End If
        Dim opened As ExchangeSealedOpenResult = ExchangeSealedBoxes.Open(box, ownId, ownKey, context,
            Function(id As String) If(String.Equals(id, fromId, StringComparison.Ordinal), fromKem, ""))
        If Not opened.Succeeded Then
            Console.Error.WriteLine("DriveCommandVectors: FAIL (a sample box did not open: " & opened.Outcome.ToString() & ")")
            Environment.Exit(1)
        End If
        Dim clear As String = Encoding.UTF8.GetString(opened.Payload)
        opened.Wipe()
        Return clear
    End Function

    Private Function RoundTripJson(clearRequest As String, requestBox As String, clearAnswer As String, resultBox As String) As String
        Dim root As New JsonObject()
        Dim keys As New JsonObject()
        keys("controller") = KeyNode("Phone", ControllerId, ControllerScalarHex)
        keys("target") = KeyNode("Office PC", TargetId, TargetScalarHex)
        root("keys") = keys
        root("request") = CaseMember("COMMAND_REQUEST", RequestId, ExchangeSealedContext.Command(RequestId), clearRequest, requestBox)
        root("result") = CaseMember("COMMAND_RESULT", ResultId, ExchangeSealedContext.CommandResult(RequestId), clearAnswer, resultBox)
        root("note") = "The boxes are the real sealed boxes of item DH (HPKE Auth, info fmsx-e2e-v1); the pinned private scalars let any implementation replay the round trip. A fresh run seals new boxes."
        Return Prettify(root)
    End Function

    Private Function CaseMember(kind As String, packetId As String, context As String, clearPayload As String, box As String) As JsonObject
        Dim member As New JsonObject()
        member("payloadKind") = kind
        member("packetId") = packetId
        member("context") = context
        member("clearPayload") = JsonValue.Parse(clearPayload)
        member("box") = JsonValue.Parse(box)
        Return member
    End Function

    Private Function KeyNode(name As String, deviceId As String, scalarHex As String) As JsonObject
        Dim node As New JsonObject()
        node("deviceName") = name
        node("deviceId") = deviceId
        node("privateScalarHex") = scalarHex
        node("kem") = ExchangeDeviceKey.FromPrivateScalar(Convert.FromHexString(scalarHex)).Kem
        Return node
    End Function

    Private Function ExpiredJson() As String
        Dim root As New JsonObject()
        root("case") = "expired-request"
        root("file") = "command-request/manifest.json"
        root("folderCreatedTime") = CreatedTime
        root("driveDateHeader") = DriveNowPastExpiry
        root("ttlSeconds") = RequestTtlSeconds
        root("expectedVerdict") = "expired"
        root("clockRule") = "Item HJ: the packet folder's Drive createdTime against the Date header of Drive's response, plus ttlSeconds; any device with the channel on deletes a command packet past its expiry, and a target deletes a request once it has written its answer."
        Return Prettify(root)
    End Function

    Private Function VectorsJson(out As String) As String
        Dim root As New JsonObject()
        root("schemaVersion") = 1
        root("generated") = DateTimeOffset.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture)
        root("generator") = "scripts/Build-DriveCommandVectors.ps1 (scripts/DriveCommandVectors, the real sealed-box and packet codecs)"
        root("contract") = "DEVICE-EXCHANGE 1.30 items HH, HJ and HK (DRIVE-COMMAND-2026-12-04)"
        Dim cases As New JsonArray()
        cases.Add(JsonValue.Parse("{""id"":""command-request"",""file"":""command-request/manifest.json"",""what"":""a sealed COMMAND_REQUEST, payload-less, the manifest committed last (item HH)""}"))
        cases.Add(JsonValue.Parse("{""id"":""command-result"",""file"":""command-result/manifest.json"",""what"":""the COMMAND_RESULT of the round trip, inReplyTo the request (item HH)""}"))
        cases.Add(JsonValue.Parse("{""id"":""round-trip"",""file"":""round-trip.json"",""what"":""the sealed round trip with the pinned keys and both clear payloads (items HH and DH)""}"))
        cases.Add(JsonValue.Parse("{""id"":""expired-request"",""file"":""expired-request.json"",""what"":""a request judged expired on Drive's clock and deleted (item HJ)""}"))
        root("cases") = cases
        Dim digests As New JsonObject()
        For Each name As String In {"command-request/manifest.json", "command-result/manifest.json",
                                     "round-trip.json", "expired-request.json", "PROVENANCE.txt"}
            Dim bytes As Byte() = File.ReadAllBytes(Path.Combine(out, name.Replace("/"c, Path.DirectorySeparatorChar)))
            digests(name) = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant()
        Next
        root("digests") = digests
        Return Prettify(root)
    End Function

    Private Function ProvenanceText() As String
        Return "Drive-command conformance vectors - DEVICE-EXCHANGE 1.30 item HK (DRIVE-COMMAND-2026-12-04)" & Environment.NewLine &
               Environment.NewLine &
               "Generated by scripts/Build-DriveCommandVectors.ps1 (scripts/DriveCommandVectors), which links the real sealed-box" & Environment.NewLine &
               "and packet codecs of this repository: the manifests are what ExchangeDrivePackets.Encode writes, the boxes are" & Environment.NewLine &
               "what ExchangeSealedBoxes.Seal seals. Never edited by hand: change the generator and run it again." & Environment.NewLine &
               Environment.NewLine &
               "The two device private scalars are pinned in the generator so any implementation can replay the round trip;" & Environment.NewLine &
               "the HPKE ephemeral inside a box is fresh each run, so regenerating changes the box bytes and the digests." & Environment.NewLine &
               Environment.NewLine &
               "Filed beside the contract as a proposal at the release of the build that owes it (FMSWIN-0625)." & Environment.NewLine
    End Function

    Private Function Prettify(node As JsonNode) As String
        Return node.ToJsonString(New JsonSerializerOptions With {.WriteIndented = True})
    End Function

    Private Function TryArg(args As String(), name As String, ByRef value As String) As Boolean
        value = Nothing
        If args Is Nothing Then Return False
        For i As Integer = 0 To args.Length - 2
            If String.Equals(args(i), name, StringComparison.OrdinalIgnoreCase) Then
                value = args(i + 1)
                Return True
            End If
        Next
        Return False
    End Function

End Module
