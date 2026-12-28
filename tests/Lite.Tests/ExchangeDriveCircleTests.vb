#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System
Imports System.Text
Imports System.Text.Json
Imports Xunit

''' <summary>
''' FMSWIN-1288: tests for Google Drive circle device record member (`scopeBytes = "drive"`)
''' and payload-less schema version 2 CIRCLE_JOIN_REQUEST, CIRCLE_JOIN_BOX, and CIRCLE_SECRET_BOX packets (item IX / P23).
''' </summary>
Public Class ExchangeDriveCircleTests

    Private Shared ReadOnly IdA As String = ExchangeIds.NewId()
    Private Shared ReadOnly IdB As String = ExchangeIds.NewId()
    Private Shared ReadOnly LinkId As String = ExchangeIds.NewId()
    Private Shared ReadOnly SampleBox As String = "{""v"":1,""from"":""" & IdA & """,""fromKey"":""BBtRMhTSFYyC-QkkcCYx2PI2QBoDtcfaCsDYvmc6bdV3gSAvtDd5_p1Z8XZvF6-pQsdAOmVpSqpICM2m0Cf-RmE"",""n"":""Fl2fGDFoAHxZigWZ"",""ct"":""AQID"",""keys"":[]}"

    <Fact>
    Public Sub Drive_device_record_uses_drive_scope_and_rejects_server_scope_tag()
        Using keyA As ExchangeDeviceKey = ExchangeDeviceKey.Generate()
            Dim store As New ExchangeMemoryCircleStore()
            Dim serverScope As Byte() = Encoding.UTF8.GetBytes("server/exchange.example.test:8443/alice")
            Dim state As ExchangeCircleState = Nothing
            Dim serverRecord As ExchangeCircleRecord = Nothing
            Assert.True(ExchangeCircleBootstrap.CreateInitialCircle(store, serverScope, IdA, keyA.Kem, state, serverRecord))

            Using state
                Dim driveRecord As ExchangeCircleRecord = ExchangeDriveRecords.BuildDriveCircleRecord(state, IdA, keyA.Kem)
                Assert.NotEqual(serverRecord.Tag, driveRecord.Tag)

                Dim baseDevJson As String = "{""deviceId"":""" & IdA & """,""deviceName"":""PC"",""product"":""fms-windows"",""capabilities"":[""e2e-v1"",""circle-v1""],""e2eKey"":{""v"":1,""kem"":""" & keyA.Kem & """}}"
                Dim withDriveCircle As String = ExchangeDriveRecords.WithCircleMember(baseDevJson, driveRecord)
                Assert.NotEmpty(withDriveCircle)

                Dim parsedCircle As ExchangeCircleRecord = Nothing
                Assert.True(ExchangeDriveRecords.TryReadCircleMember(withDriveCircle, parsedCircle))
                Assert.Equal(driveRecord.Tag, parsedCircle.Tag)

                Dim devRec As ExchangeDeviceRecord = Nothing
                Assert.True(ExchangeRecordReader.TryReadDevice(withDriveCircle, devRec))
                Assert.Equal(ExchangeCircleMemberStatus.Verified,
                             ExchangeDriveRecords.VerifyDriveCircleMember(state, devRec, False))

                ' Cross-carrier replay: server-scoped tag fails Drive verification.
                Dim withServerCircle As String = ExchangeDriveRecords.WithCircleMember(baseDevJson, serverRecord)
                Dim crossRec As ExchangeDeviceRecord = Nothing
                Assert.True(ExchangeRecordReader.TryReadDevice(withServerCircle, crossRec))
                Assert.Equal(ExchangeCircleMemberStatus.TagMismatch,
                             ExchangeDriveRecords.VerifyDriveCircleMember(state, crossRec, False))

                ' Removing circle leaves record intact for strict mode.
                Dim cleared As String = ExchangeDriveRecords.WithCircleMember(withDriveCircle, Nothing)
                Assert.False(ExchangeDriveRecords.TryReadCircleMember(cleared, parsedCircle))
            End Using
        End Using
    End Sub

    <Fact>
    Public Sub Circle_drive_packets_encode_payload_less_schema2_with_exact_ttls_and_stay_non_receivable()
        Dim proofBytes(31) As Byte
        proofBytes(0) = 1
        proofBytes(1) = 2
        proofBytes(2) = 3
        Dim proof As String = ExchangeCircleCrypto.EncodeBase64Url(proofBytes)

        Dim req As New ExchangeDrivePacketManifest With {
            .PacketId = ExchangeDrivePackets.NewPacketId(),
            .SenderDeviceId = IdB,
            .TargetDeviceId = IdA,
            .PayloadKind = ExchangeDrivePayloadKind.CircleJoinRequest,
            .LinkId = LinkId,
            .Proof = proof
        }
        Dim reqBytes As Byte() = ExchangeDrivePackets.Encode(req)
        Assert.NotNull(reqBytes)
        Dim reqDecoded As ExchangeDrivePacketManifest = Nothing
        Dim refusal As ExchangeDriveManifestRefusal = ExchangeDriveManifestRefusal.None
        Assert.True(ExchangeDrivePackets.TryDecode(reqBytes, reqDecoded, refusal))
        Assert.Equal(2, reqDecoded.SchemaVersion)
        Assert.Equal(ExchangeDrivePayloadKind.CircleJoinRequest, reqDecoded.PayloadKind)
        Assert.Equal(600, reqDecoded.TtlSeconds)
        Assert.Equal(600L, ExchangeDrivePackets.LifetimeSeconds(reqDecoded))
        Assert.Equal(LinkId, reqDecoded.LinkId)
        Assert.Equal(proof, reqDecoded.Proof)
        Assert.Empty(reqDecoded.FileNames)
        Assert.False(ExchangeDrivePackets.IsReceivableKind(reqDecoded.PayloadKind))

        Dim joinBox As New ExchangeDrivePacketManifest With {
            .PacketId = ExchangeDrivePackets.NewPacketId(),
            .SenderDeviceId = IdA,
            .TargetDeviceId = IdB,
            .PayloadKind = ExchangeDrivePayloadKind.CircleJoinBox,
            .ContextRef = LinkId,
            .BoxJson = SampleBox
        }
        Dim joinBytes As Byte() = ExchangeDrivePackets.Encode(joinBox)
        Assert.NotNull(joinBytes)
        Dim joinDecoded As ExchangeDrivePacketManifest = Nothing
        Assert.True(ExchangeDrivePackets.TryDecode(joinBytes, joinDecoded, refusal))
        Assert.Equal(2, joinDecoded.SchemaVersion)
        Assert.Equal(ExchangeDrivePayloadKind.CircleJoinBox, joinDecoded.PayloadKind)
        Assert.Equal(600, joinDecoded.TtlSeconds)
        Assert.Equal(600L, ExchangeDrivePackets.LifetimeSeconds(joinDecoded))
        Assert.Equal(LinkId, joinDecoded.ContextRef)
        Assert.False(joinDecoded.Epoch.HasValue)
        Assert.NotEmpty(joinDecoded.BoxJson)
        Assert.False(ExchangeDrivePackets.IsReceivableKind(joinDecoded.PayloadKind))

        Dim secretBox As New ExchangeDrivePacketManifest With {
            .PacketId = ExchangeDrivePackets.NewPacketId(),
            .SenderDeviceId = IdA,
            .PayloadKind = ExchangeDrivePayloadKind.CircleSecretBox,
            .ContextRef = "2",
            .Epoch = 2UI,
            .BoxJson = SampleBox
        }
        Dim secretBytes As Byte() = ExchangeDrivePackets.Encode(secretBox)
        Assert.NotNull(secretBytes)
        Dim secretDecoded As ExchangeDrivePacketManifest = Nothing
        Assert.True(ExchangeDrivePackets.TryDecode(secretBytes, secretDecoded, refusal))
        Assert.Equal(2, secretDecoded.SchemaVersion)
        Assert.Equal(ExchangeDrivePayloadKind.CircleSecretBox, secretDecoded.PayloadKind)
        Assert.Equal(2592000, secretDecoded.TtlSeconds)
        Assert.Equal(2592000L, ExchangeDrivePackets.LifetimeSeconds(secretDecoded))
        Assert.Equal("2", secretDecoded.ContextRef)
        Assert.Equal(2UI, secretDecoded.Epoch.Value)
        Assert.False(ExchangeDrivePackets.IsReceivableKind(secretDecoded.PayloadKind))

        ' Drive-clock expiry judgement honors 600 s and 2592000 s.
        Dim created As New DateTimeOffset(2026, 12, 26, 12, 0, 0, TimeSpan.Zero)
        Assert.Equal(ExchangeDriveRecordState.Live, ExchangeDrivePackets.Judge("2026-12-26T12:00:00Z", created.AddSeconds(599), reqDecoded))
        Assert.Equal(ExchangeDriveRecordState.Expired, ExchangeDrivePackets.Judge("2026-12-26T12:00:00Z", created.AddSeconds(600), reqDecoded))
        Assert.Equal(ExchangeDriveRecordState.Live, ExchangeDrivePackets.Judge("2026-12-26T12:00:00Z", created.AddSeconds(2591999), secretDecoded))
        Assert.Equal(ExchangeDriveRecordState.Expired, ExchangeDrivePackets.Judge("2026-12-26T12:00:00Z", created.AddSeconds(2592000), secretDecoded))
    End Sub

    <Fact>
    Public Sub Circle_drive_packets_refuse_invalid_shapes_and_legacy_schema_version()
        Dim badWithFile As New ExchangeDrivePacketManifest With {
            .PacketId = ExchangeDrivePackets.NewPacketId(),
            .PayloadKind = ExchangeDrivePayloadKind.CircleJoinBox,
            .ContextRef = LinkId,
            .BoxJson = SampleBox,
            .FileNames = New String() {"extra.bin"}
        }
        Assert.Null(ExchangeDrivePackets.Encode(badWithFile))

        Dim badMismatchEpoch As New ExchangeDrivePacketManifest With {
            .PacketId = ExchangeDrivePackets.NewPacketId(),
            .PayloadKind = ExchangeDrivePayloadKind.CircleSecretBox,
            .ContextRef = "3",
            .Epoch = 2UI,
            .BoxJson = SampleBox
        }
        Assert.Null(ExchangeDrivePackets.Encode(badMismatchEpoch))

        Dim badNonObjBox As New ExchangeDrivePacketManifest With {
            .PacketId = ExchangeDrivePackets.NewPacketId(),
            .PayloadKind = ExchangeDrivePayloadKind.CircleJoinBox,
            .ContextRef = LinkId,
            .BoxJson = """not-an-object"""
        }
        Assert.Null(ExchangeDrivePackets.Encode(badNonObjBox))

        ' Version below 2 is rejected via LacksRequiredSchemaVersion.
        Dim oldVer As New ExchangeDrivePacketManifest With {
            .PayloadKind = ExchangeDrivePayloadKind.CircleSecretBox,
            .SchemaVersion = 1
        }
        Assert.True(ExchangeDrivePackets.LacksRequiredSchemaVersion(oldVer))
    End Sub

End Class
#End If
