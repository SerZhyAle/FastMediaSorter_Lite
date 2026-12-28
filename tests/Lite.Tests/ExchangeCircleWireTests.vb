#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System
Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Text
Imports System.Text.Json
Imports System.Threading
Imports System.Threading.Tasks
Imports Xunit

''' <summary>
''' FMSWIN-1288: tests for circle-* wire envelopes, feature/capability coupling,
''' ExchangeDirectory optional circle member, 05-password-change-keep-devices.json replay,
''' automatic reconnect endpoint-change tag recomputation, and circle-box-list pickup.
''' </summary>
Public Class ExchangeCircleWireTests

    Private Const SampleCircleId As String = "24Ns3GBEVMb94CSQCJMrog"
    Private Const SampleTag As String = "zKcLnzT0t-GGImh3_169nU06KVjIKWOsJ9pjxPFOaeA"
    Private Const SampleIdA As String = "cvICdUgbsDuahhItEKwSOg"
    Private Const SampleIdB As String = "AKk0ezqEzqIl49NMi8S2bg"
    Private Const SampleIdC As String = "C20Vfo8GTwPCaJScr6UgGQ"
    Private Const SampleBox As String = "{""v"":1,""from"":""cvICdUgbsDuahhItEKwSOg"",""fromKey"":""BBtRMhTSFYyC-QkkcCYx2PI2QBoDtcfaCsDYvmc6bdV3gSAvtDd5_p1Z8XZvF6-pQsdAOmVpSqpICM2m0Cf-RmE"",""n"":""Fl2fGDFoAHxZigWZ"",""ct"":""AQID"",""keys"":[]}"

    Private Shared Function Utf8(bytes As Byte()) As String
        Return Encoding.UTF8.GetString(bytes)
    End Function

    <Fact>
    Public Sub All_twelve_circle_envelopes_round_trip_matching_go_wire_json()
        Dim recJson As String = "{""v"":1,""id"":""" & SampleCircleId & """,""epoch"":1,""tag"":""" & SampleTag & """}"
        Dim at As String = "2026-12-26T12:00:00Z"

        Dim cases As New List(Of Tuple(Of ExchangeEnvelope, String)) From {
            Tuple.Create(ExchangeMessages.CircleRecordPutRaw(recJson),
                         "{""schemaVersion"":2,""type"":""circle-record-put"",""circle"":" & recJson & "}"),
            Tuple.Create(ExchangeMessages.CircleRecordPut(Nothing),
                         "{""schemaVersion"":2,""type"":""circle-record-put"",""circle"":null}"),
            Tuple.Create(ExchangeMessages.CircleJoinRequest(SampleIdB, SampleIdA, SampleTag),
                         "{""schemaVersion"":2,""type"":""circle-join-request"",""toDeviceId"":""" & SampleIdB & """,""linkId"":""" & SampleIdA & """,""proof"":""" & SampleTag & """}"),
            Tuple.Create(ExchangeMessages.CircleSasStart(SampleIdB, SampleIdA, SampleTag),
                         "{""schemaVersion"":2,""type"":""circle-sas-start"",""toDeviceId"":""" & SampleIdB & """,""sessionId"":""" & SampleIdA & """,""commit"":""" & SampleTag & """}"),
            Tuple.Create(ExchangeMessages.CircleSasAccept(SampleIdB, SampleIdA, SampleTag),
                         "{""schemaVersion"":2,""type"":""circle-sas-accept"",""toDeviceId"":""" & SampleIdB & """,""sessionId"":""" & SampleIdA & """,""nonce"":""" & SampleTag & """}"),
            Tuple.Create(ExchangeMessages.CircleSasReveal(SampleIdB, SampleIdA, SampleTag),
                         "{""schemaVersion"":2,""type"":""circle-sas-reveal"",""toDeviceId"":""" & SampleIdB & """,""sessionId"":""" & SampleIdA & """,""nonce"":""" & SampleTag & """}"),
            Tuple.Create(ExchangeMessages.CircleSasAbort(SampleIdB, SampleIdA, ExchangeWire.CircleSasAbortDeclined),
                         "{""schemaVersion"":2,""type"":""circle-sas-abort"",""toDeviceId"":""" & SampleIdB & """,""sessionId"":""" & SampleIdA & """,""reason"":""declined""}"),
            Tuple.Create(ExchangeMessages.CircleBoxPutJoin(SampleIdA, SampleIdC, SampleIdB, SampleBox),
                         "{""schemaVersion"":2,""type"":""circle-box-put"",""boxId"":""" & SampleIdA & """,""kind"":""join"",""contextRef"":""" & SampleIdC & """,""toDeviceIds"":[""" & SampleIdB & """],""box"":" & SampleBox & "}"),
            Tuple.Create(ExchangeMessages.CircleBoxPutSecret(SampleIdA, 2UI, New String() {SampleIdB, SampleIdC}, SampleBox),
                         "{""schemaVersion"":2,""type"":""circle-box-put"",""boxId"":""" & SampleIdA & """,""kind"":""secret"",""contextRef"":""2"",""epoch"":2,""toDeviceIds"":[""" & SampleIdB & """,""" & SampleIdC & """],""box"":" & SampleBox & "}"),
            Tuple.Create(New ExchangeEnvelope(ExchangeEnvelopeTypes.CircleBoxArrived).SetNumber("count", 3),
                         "{""schemaVersion"":2,""type"":""circle-box-arrived"",""count"":3}"),
            Tuple.Create(ExchangeMessages.CircleBoxList(0),
                         "{""schemaVersion"":2,""type"":""circle-box-list"",""since"":0}"),
            Tuple.Create(New ExchangeEnvelope(ExchangeEnvelopeTypes.CircleBoxQueue).SetFlag("more", False),
                         "{""schemaVersion"":2,""type"":""circle-box-queue"",""records"":[],""more"":false}"),
            Tuple.Create(ExchangeMessages.CircleBoxAck(SampleIdA),
                         "{""schemaVersion"":2,""type"":""circle-box-ack"",""boxId"":""" & SampleIdA & """}"),
            Tuple.Create(New ExchangeEnvelope(ExchangeEnvelopeTypes.CircleOk).SetText("boxId", SampleIdA).SetText("storedAt", at),
                         "{""schemaVersion"":2,""type"":""circle-ok"",""boxId"":""" & SampleIdA & """,""storedAt"":""" & at & """}")
        }

        For Each c In cases
            Dim encoded As Byte() = ExchangeEnvelopeCodec.Encode(c.Item1)
            Assert.Equal(c.Item2, Utf8(encoded))
            Dim decoded As ExchangeEnvelope = ExchangeEnvelopeCodec.Decode(encoded)
            Assert.True(decoded.IsKnown, c.Item1.Type)
            Assert.Equal(c.Item2, Utf8(ExchangeEnvelopeCodec.Encode(decoded)))
        Next
        ' Zero new 7.10 refusal reasons.
        Assert.Equal(24, ExchangeRefusals.All().Length)
    End Sub

    <Fact>
    Public Sub Welcome_and_enrolled_carry_optional_circle_limits_when_set()
        Dim w As New ExchangeEnvelope(ExchangeEnvelopeTypes.Welcome)
        w.SetText("account", "alice").SetText("publicEndpoint", "exchange.example.test:8443").
          SetNumber("keepaliveSeconds", 30).SetTextList("features", {"sealed", "circle"}).
          SetText("serverVersion", "26.12").SetNumber("circleBoxesPerAccount", 32).SetNumber("circleBytesPerAccount", 4194304)
        Dim json As String = Utf8(ExchangeEnvelopeCodec.Encode(w))
        Assert.Contains("""circleBoxesPerAccount"":32", json)
        Assert.Contains("""circleBytesPerAccount"":4194304", json)
        Dim decoded As ExchangeEnvelope = ExchangeEnvelopeCodec.Decode(Encoding.UTF8.GetBytes(json))
        Assert.Equal(32L, decoded.Number("circleBoxesPerAccount"))
        Assert.Equal(4194304L, decoded.Number("circleBytesPerAccount"))

        ' Omitted when unset (backward compatible with older servers).
        Dim oldW As New ExchangeEnvelope(ExchangeEnvelopeTypes.Welcome)
        oldW.SetText("account", "alice").SetText("publicEndpoint", "exchange.example.test:8443").
             SetNumber("keepaliveSeconds", 30).SetTextList("features", {"directory"}).SetText("serverVersion", "26.10")
        Dim oldJson As String = Utf8(ExchangeEnvelopeCodec.Encode(oldW))
        Assert.DoesNotContain("circleBoxesPerAccount", oldJson)
        Assert.DoesNotContain("circleBytesPerAccount", oldJson)
    End Sub

    <Fact>
    Public Sub Capability_circle_v1_is_declared_only_with_e2e_v1_and_key()
        Using key As ExchangeDeviceKey = ExchangeDeviceKey.Generate()
            Dim noKey As New ExchangeDeviceDescription(SampleIdA, "PC", ExchangeWire.ProductWindows, "1.0", "windows",
                                                       New String() {ExchangeWire.RoleResourceConsumer}, "")
            Dim noKeyEnv As ExchangeEnvelope = ExchangeMessages.Enroll("alice", "pw", "", noKey, 30)
            Assert.DoesNotContain(ExchangeWire.CapabilityCircle, noKeyEnv.TextList("capabilities"))
            Assert.DoesNotContain(ExchangeSealedNames.CapabilityE2e, noKeyEnv.TextList("capabilities"))
            Assert.False(noKeyEnv.Has("circle"))

            Dim circleJson As String = "{""v"":1,""id"":""" & SampleCircleId & """,""epoch"":1,""tag"":""" & SampleTag & """}"
            Dim withKey As New ExchangeDeviceDescription(SampleIdA, "PC", ExchangeWire.ProductWindows, "1.0", "windows",
                                                         New String() {ExchangeWire.RoleResourceConsumer}, "", key.Kem, False, circleJson)
            Dim withKeyEnv As ExchangeEnvelope = ExchangeMessages.Enroll("alice", "pw", "", withKey, 30)
            Assert.Contains(ExchangeSealedNames.CapabilityE2e, withKeyEnv.TextList("capabilities"))
            Assert.Contains(ExchangeWire.CapabilityCircle, withKeyEnv.TextList("capabilities"))
            Assert.Equal(circleJson, withKeyEnv.Record("circle"))

            ' Verify optional circle member on register as well.
            Dim regEnv As ExchangeEnvelope = ExchangeMessages.Register("INVITE", "", "alice", "pw", withKey, 30)
            Assert.Contains(ExchangeWire.CapabilityCircle, regEnv.TextList("capabilities"))
            Assert.Equal(circleJson, regEnv.Record("circle"))
        End Using
    End Sub

    <Fact>
    Public Sub Directory_reads_optional_circle_member_and_ignores_invalid_or_missing_circle()
        Dim validRaw As String = "{""deviceId"":""" & SampleIdA & """,""deviceName"":""PC"",""product"":""fms-windows"",""presence"":""online"",""capabilities"":[""e2e-v1"",""circle-v1""],""circle"":{""v"":1,""id"":""" & SampleCircleId & """,""epoch"":2,""tag"":""" & SampleTag & """}}"
        Dim rec As ExchangeDeviceRecord = Nothing
        Assert.True(ExchangeRecordReader.TryReadDevice(validRaw, rec))
        Assert.True(rec.HasCircle)
        Assert.Equal(1, rec.Circle.Version)
        Assert.Equal(SampleCircleId, rec.Circle.Id)
        Assert.Equal(2UI, rec.Circle.Epoch)
        Assert.Equal(SampleTag, rec.Circle.Tag)

        ' WithoutSecrets preserves public circle metadata.
        Dim stripped As String = ExchangeRecordReader.WithoutSecrets(validRaw)
        Assert.Contains("""circle"":", stripped)

        ' Mixed account: device without circle still reads cleanly.
        Dim legacyRaw As String = "{""deviceId"":""" & SampleIdB & """,""deviceName"":""Old Phone"",""product"":""fms-android"",""presence"":""online"",""capabilities"":[""e2e-v1""]}"
        Dim legacyRec As ExchangeDeviceRecord = Nothing
        Assert.True(ExchangeRecordReader.TryReadDevice(legacyRaw, legacyRec))
        Assert.False(legacyRec.HasCircle)
        Assert.Null(legacyRec.Circle)

        ' Malformed circle is ignored without dropping the device record.
        Dim badCircleRaw As String = "{""deviceId"":""" & SampleIdC & """,""deviceName"":""Bad"",""product"":""fms-windows"",""presence"":""online"",""circle"":{""v"":99}}"
        Dim badRec As ExchangeDeviceRecord = Nothing
        Assert.True(ExchangeRecordReader.TryReadDevice(badCircleRaw, badRec))
        Assert.False(badRec.HasCircle)
    End Sub

    <Fact>
    Public Sub Replay_05_password_change_keep_devices_vectors_and_unchanged_circle_tag()
        Dim path As String = IO.Path.Combine(ExchangeWireTestKit.RepoRoot(), "tests", "Lite.Tests", "TestData", "circle-v1", "05-password-change-keep-devices.json")
        Using doc As JsonDocument = JsonDocument.Parse(File.ReadAllText(path))
            For Each c As JsonElement In doc.RootElement.GetProperty("cases").EnumerateArray()
                Dim name As String = c.GetProperty("name").GetString()
                Dim req As JsonElement = c.GetProperty("request")
                Dim oldPw As String = req.GetProperty("currentPassword").GetString()
                Dim newPw As String = req.GetProperty("newPassword").GetString()
                Dim keepFlag As Boolean = False
                Dim kdEl As JsonElement = Nothing
                If req.TryGetProperty("keepDevices", kdEl) AndAlso kdEl.ValueKind = JsonValueKind.True Then
                    keepFlag = True
                End If

                Dim env As ExchangeEnvelope = ExchangeMessages.PasswordChange(oldPw, newPw, keepFlag)
                Dim encoded As String = Utf8(ExchangeEnvelopeCodec.Encode(env))
                If name = "keep-devices-true" Then
                    Assert.Contains("""keepDevices"":true", encoded)
                    Dim expRec As JsonElement = c.GetProperty("expected").GetProperty("unchangedCircleRecord")
                    Dim circleRec As ExchangeCircleRecord = Nothing
                    Assert.True(ExchangeCircleRecord.TryRead(expRec, circleRec))
                    Assert.Equal(SampleCircleId, circleRec.Id)
                    Assert.Equal(1UI, circleRec.Epoch)
                    Assert.Equal(SampleTag, circleRec.Tag)
                Else
                    ' Both false and absent omit keepDevices on the wire (preserving legacy bytes).
                    Assert.DoesNotContain("keepDevices", encoded)
                End If
                Dim decoded As ExchangeEnvelope = ExchangeEnvelopeCodec.Decode(Encoding.UTF8.GetBytes(encoded))
                Assert.Equal(keepFlag, decoded.Flag("keepDevices"))
            Next
        End Using
    End Sub

    <Fact>
    Public Async Function Control_session_requires_both_sealed_and_circle_recomputes_tag_on_endpoint_change_and_picks_up_boxes() As Task
        Using key As ExchangeDeviceKey = ExchangeDeviceKey.Generate()
            Dim circleStore As New ExchangeMemoryCircleStore()
            Dim secretBytes(31) As Byte
            secretBytes(0) = &H42
            Dim state As ExchangeCircleState = Nothing
            Assert.True(ExchangeCircleState.TryCreate(SampleCircleId, secretBytes, 1UI, "", Nothing, state))
            Using state
                Assert.True(circleStore.Save(state))
            End Using

            Dim pickedUp As New List(Of String)()
            Dim pickedUpTcs As New TaskCompletionSource(Of Boolean)(TaskCreationOptions.RunContinuationsAsynchronously)
            Dim putPublishedTcs As New TaskCompletionSource(Of ExchangeEnvelope)(TaskCreationOptions.RunContinuationsAsynchronously)
            Dim listCount As Integer = 0
            Dim boxRecordJson As String = "{""boxId"":""" & SampleIdB & """,""kind"":""join"",""contextRef"":""" & SampleIdC & """,""storedAt"":""2026-12-26T12:00:00Z"",""sourceDeviceId"":""" & SampleIdC & """,""box"":" & SampleBox & "}"
            Dim fake As New CircleLoopbackTransport(
                welcomeFeatures:={"directory", "sealed", "circle"},
                welcomeEndpoint:="moved.example.test:9443",
                onFrame:=Function(env)
                             If env.Is(ExchangeEnvelopeTypes.CircleRecordPut) Then
                                 putPublishedTcs.TrySetResult(env)
                                 Return New ExchangeEnvelope(ExchangeEnvelopeTypes.CircleOk)
                             ElseIf env.Is(ExchangeEnvelopeTypes.CircleBoxList) Then
                                 Interlocked.Increment(listCount)
                                 Dim q As New ExchangeEnvelope(ExchangeEnvelopeTypes.CircleBoxQueue)
                                 q.SetRecords("records", New String() {boxRecordJson}).SetFlag("more", False)
                                 Return q
                             End If
                             Return Nothing
                         End Function)

            Dim opts As New ExchangeControlOptions With {
                .Server = New ExchangeServerAddress("old.example.test", 8443),
                .Credentials = New ExchangeDeviceCredentials(SampleIdA, New String("A"c, 43)),
                .Transport = fake,
                .OwnKem = key.Kem,
                .Login = "alice",
                .CircleStore = circleStore,
                .KeepaliveUnitMs = 200,
                .OnCircleBoxesPickedUpAsync = Function(s, recs, ct)
                                                  SyncLock pickedUp
                                                      For Each r In recs
                                                          pickedUp.Add(r.BoxId)
                                                      Next
                                                  End SyncLock
                                                  pickedUpTcs.TrySetResult(True)
                                                  Return Task.CompletedTask
                                              End Function
            }
            Dim session As New ExchangeControlSession(opts, Nothing)
            Using cts As New CancellationTokenSource(5000)
                Dim runTask As Task = session.RunAsync(cts.Token)
                Dim pubEnv As ExchangeEnvelope = Await putPublishedTcs.Task.WaitAsync(TimeSpan.FromSeconds(3))
                Assert.True(Await pickedUpTcs.Task.WaitAsync(TimeSpan.FromSeconds(3)))
                Assert.True(session.OffersCircle())
                Assert.Equal("server/moved.example.test:9443/alice", session.LastPublishedCircleScope)

                ' Verify the published tag matches the NEW endpoint scope, not the old one.
                Dim expectedScope As Byte() = Nothing
                Assert.True(ExchangeCircleCrypto.TryBuildServerScope("moved.example.test:9443", "old.example.test:8443", "alice", expectedScope))
                Dim expectedRec As ExchangeCircleRecord = Nothing
                Dim loaded As ExchangeCircleState = Nothing
                Assert.True(circleStore.TryLoad(loaded))
                Using loaded
                    expectedRec = ExchangeCircleCrypto.BuildCircleRecord(loaded, expectedScope, SampleIdA, key.Kem)
                End Using
                Dim actualRec As ExchangeCircleRecord = Nothing
                Assert.True(ExchangeCircleRecord.TryParse(pubEnv.Record("circle"), actualRec))
                Assert.Equal(expectedRec.Tag, actualRec.Tag)
                Assert.True(listCount >= 1)
                Assert.Contains(SampleIdB, pickedUp)

                ' Verify circle-box-arrived triggers a second circle-box-list pickup.
                Dim beforeCount As Integer = Volatile.Read(listCount)
                fake.PushToClient(New ExchangeEnvelope(ExchangeEnvelopeTypes.CircleBoxArrived).SetNumber("count", 1))
                Dim deadline As Long = Environment.TickCount64 + 2000
                While Volatile.Read(listCount) <= beforeCount AndAlso Environment.TickCount64 < deadline
                    Await Task.Delay(20)
                End While
                Assert.True(Volatile.Read(listCount) > beforeCount)

                cts.Cancel()
                Await Task.WhenAny(runTask, Task.Delay(1000))
            End Using
        End Using
    End Function

    <Fact>
    Public Async Function OffersCircle_is_false_when_server_lists_circle_without_sealed() As Task
        Dim fake As New CircleLoopbackTransport(
            welcomeFeatures:={"directory", "circle"},
            welcomeEndpoint:="exchange.example.test:8443",
            onFrame:=Function(env) Nothing)
        Dim opts As New ExchangeControlOptions With {
            .Server = New ExchangeServerAddress("exchange.example.test", 8443),
            .Credentials = New ExchangeDeviceCredentials(SampleIdA, New String("A"c, 43)),
            .Transport = fake,
            .KeepaliveUnitMs = 200
        }
        Dim session As New ExchangeControlSession(opts, Nothing)
        Using cts As New CancellationTokenSource(3000)
            Dim runTask As Task = session.RunAsync(cts.Token)
            Dim deadline As Long = Environment.TickCount64 + 2000
            While session.State <> ExchangeAgentState.Online AndAlso Environment.TickCount64 < deadline
                Await Task.Delay(15)
            End While
            Assert.Equal(ExchangeAgentState.Online, session.State)
            Assert.False(session.OffersCircle())
            Dim res As ExchangeCircleControlResult = Await session.PutCircleRecordAsync(Nothing, cts.Token)
            Assert.Equal(ExchangeCircleControlOutcome.NotOffered, res.Outcome)
            cts.Cancel()
            Await Task.WhenAny(runTask, Task.Delay(1000))
        End Using
    End Function

End Class

''' <summary>Minimal in-memory bidirectional IExchangeTransport for fast unit tests of ExchangeControlSession.</summary>
Friend NotInheritable Class CircleLoopbackTransport
    Implements IExchangeTransport

    Private ReadOnly _features As String()
    Private ReadOnly _endpoint As String
    Private ReadOnly _onFrame As Func(Of ExchangeEnvelope, ExchangeEnvelope)
    Private _serverWriter As ExchangeFrameWriter
    Private ReadOnly _writeGate As New SemaphoreSlim(1, 1)

    Public Sub New(welcomeFeatures As String(), welcomeEndpoint As String,
                   onFrame As Func(Of ExchangeEnvelope, ExchangeEnvelope))
        _features = welcomeFeatures
        _endpoint = welcomeEndpoint
        _onFrame = onFrame
    End Sub

    Public Sub PushToClient(env As ExchangeEnvelope)
        Dim w As ExchangeFrameWriter = _serverWriter
        If w Is Nothing Then Return
        _writeGate.Wait()
        Try
            w.WriteAsync(env, CancellationToken.None).GetAwaiter().GetResult()
        Catch
        Finally
            _writeGate.Release()
        End Try
    End Sub

    Public Function ConnectAsync(host As String, port As Integer, pin As String, ct As CancellationToken) As Task(Of ExchangeTlsConnection) Implements IExchangeTransport.ConnectAsync
        Dim clientToServer As New BlockingPipeStream()
        Dim serverToClient As New BlockingPipeStream()
        Dim clientDuplex As New DuplexStream(serverToClient, clientToServer)
        Dim serverDuplex As New DuplexStream(clientToServer, serverToClient)
        Dim serverReader As New ExchangeFrameReader(serverDuplex)
        Dim serverWriter As New ExchangeFrameWriter(serverDuplex)
        _serverWriter = serverWriter

        Dim t As Task = Task.Run(Async Function()
                                     Try
                                         Dim first As ExchangeEnvelope = Await serverReader.ReadAsync(CancellationToken.None).ConfigureAwait(False)
                                         If first.Is(ExchangeEnvelopeTypes.Hello) Then
                                             Dim w As New ExchangeEnvelope(ExchangeEnvelopeTypes.Welcome)
                                             w.SetText("account", "alice").SetText("publicEndpoint", _endpoint).
                                               SetNumber("keepaliveSeconds", 30).SetTextList("features", _features).
                                               SetText("serverVersion", "test")
                                             Await WriteServerAsync(serverWriter, w).ConfigureAwait(False)
                                             serverReader.MarkAuthenticated()
                                             serverWriter.MarkAuthenticated()
                                         End If
                                         While True
                                             Dim env As ExchangeEnvelope = Await serverReader.ReadAsync(CancellationToken.None).ConfigureAwait(False)
                                             If env.Is(ExchangeEnvelopeTypes.List) Then
                                                 Dim d As New ExchangeEnvelope(ExchangeEnvelopeTypes.Directory)
                                                 d.SetNumber("revision", 1)
                                                 Await WriteServerAsync(serverWriter, d).ConfigureAwait(False)
                                             ElseIf env.Is(ExchangeEnvelopeTypes.Keepalive) Then
                                                 Await WriteServerAsync(serverWriter, env).ConfigureAwait(False)
                                             ElseIf env.Is(ExchangeEnvelopeTypes.Subscribe) Then
                                                 ' no reply
                                             Else
                                                 Dim reply As ExchangeEnvelope = _onFrame.Invoke(env)
                                                 If reply IsNot Nothing Then Await WriteServerAsync(serverWriter, reply).ConfigureAwait(False)
                                             End If
                                         End While
                                     Catch
                                     End Try
                                 End Function)

        Return Task.FromResult(New ExchangeTlsConnection(clientDuplex, "SHA256:" & New String("B"c, 43), ExchangeTrustVerdict.PlatformValid, ""))
    End Function

    Private Async Function WriteServerAsync(w As ExchangeFrameWriter, env As ExchangeEnvelope) As Task
        Await _writeGate.WaitAsync().ConfigureAwait(False)
        Try
            Await w.WriteAsync(env, CancellationToken.None).ConfigureAwait(False)
        Finally
            _writeGate.Release()
        End Try
    End Function

    Private NotInheritable Class BlockingPipeStream
        Inherits Stream

        Private ReadOnly _gate As New Object()
        Private ReadOnly _buf As New Queue(Of Byte)()
        Private ReadOnly _waiters As New Queue(Of TaskCompletionSource(Of Boolean))()
        Private _closed As Boolean

        Public Overrides ReadOnly Property CanRead As Boolean = True
        Public Overrides ReadOnly Property CanSeek As Boolean = False
        Public Overrides ReadOnly Property CanWrite As Boolean = True
        Public Overrides ReadOnly Property Length As Long
            Get
                Throw New NotSupportedException()
            End Get
        End Property
        Public Overrides Property Position As Long
            Get
                Throw New NotSupportedException()
            End Get
            Set(value As Long)
                Throw New NotSupportedException()
            End Set
        End Property

        Public Overrides Sub Flush()
        End Sub

        Private Function TryDequeueBytes(buffer As Byte(), offset As Integer, count As Integer) As Integer
            Dim n As Integer = Math.Min(count, _buf.Count)
            For i As Integer = 0 To n - 1
                buffer(offset + i) = _buf.Dequeue()
            Next
            Return n
        End Function

        Public Overrides Function Read(buffer As Byte(), offset As Integer, count As Integer) As Integer
            Return ReadAsync(buffer, offset, count, CancellationToken.None).GetAwaiter().GetResult()
        End Function

        Public Overrides Function ReadAsync(buffer As Byte(), offset As Integer, count As Integer, cancellationToken As CancellationToken) As Task(Of Integer)
            Return ReadIntoArrayAsync(buffer, offset, count, cancellationToken)
        End Function

        Public Overrides Function ReadAsync(buffer As Memory(Of Byte), Optional cancellationToken As CancellationToken = Nothing) As ValueTask(Of Integer)
            Return New ValueTask(Of Integer)(ReadIntoMemoryAsync(buffer, cancellationToken))
        End Function

        Private Async Function ReadIntoMemoryAsync(buffer As Memory(Of Byte), cancellationToken As CancellationToken) As Task(Of Integer)
            Dim temp(buffer.Length - 1) As Byte
            Dim n As Integer = Await ReadIntoArrayAsync(temp, 0, temp.Length, cancellationToken).ConfigureAwait(False)
            If n > 0 Then temp.AsMemory(0, n).CopyTo(buffer)
            Return n
        End Function

        Private Async Function ReadIntoArrayAsync(buffer As Byte(), offset As Integer, count As Integer, cancellationToken As CancellationToken) As Task(Of Integer)
            While True
                Dim waiter As TaskCompletionSource(Of Boolean) = Nothing
                SyncLock _gate
                    If _buf.Count > 0 Then
                        Return TryDequeueBytes(buffer, offset, count)
                    End If
                    If _closed Then Return 0
                    waiter = New TaskCompletionSource(Of Boolean)(TaskCreationOptions.RunContinuationsAsynchronously)
                    _waiters.Enqueue(waiter)
                End SyncLock
                Using cancellationToken.Register(Sub() waiter.TrySetCanceled(cancellationToken))
                    Await waiter.Task.ConfigureAwait(False)
                End Using
            End While
            Return 0
        End Function

        Public Overrides Sub Write(buffer As Byte(), offset As Integer, count As Integer)
            SyncLock _gate
                If _closed Then Throw New IOException("closed")
                For i As Integer = 0 To count - 1
                    _buf.Enqueue(buffer(offset + i))
                Next
                While _waiters.Count > 0
                    _waiters.Dequeue().TrySetResult(True)
                End While
            End SyncLock
        End Sub

        Public Overrides Function WriteAsync(buffer As Byte(), offset As Integer, count As Integer, cancellationToken As CancellationToken) As Task
            If cancellationToken.IsCancellationRequested Then Return Task.FromCanceled(cancellationToken)
            Write(buffer, offset, count)
            Return Task.CompletedTask
        End Function

        Public Overrides Function WriteAsync(buffer As ReadOnlyMemory(Of Byte), Optional cancellationToken As CancellationToken = Nothing) As ValueTask
            If cancellationToken.IsCancellationRequested Then Return ValueTask.FromCanceled(cancellationToken)
            Dim arr As Byte() = buffer.ToArray()
            Write(arr, 0, arr.Length)
            Return ValueTask.CompletedTask
        End Function

        Protected Overrides Sub Dispose(disposing As Boolean)
            If disposing Then
                SyncLock _gate
                    _closed = True
                    While _waiters.Count > 0
                        _waiters.Dequeue().TrySetResult(True)
                    End While
                End SyncLock
            End If
            MyBase.Dispose(disposing)
        End Sub

        Public Overrides Function Seek(offset As Long, origin As SeekOrigin) As Long
            Throw New NotSupportedException()
        End Function

        Public Overrides Sub SetLength(value As Long)
            Throw New NotSupportedException()
        End Sub
    End Class

    Private NotInheritable Class DuplexStream
        Inherits Stream

        Private ReadOnly _in As BlockingPipeStream
        Private ReadOnly _out As BlockingPipeStream

        Public Sub New(input As BlockingPipeStream, output As BlockingPipeStream)
            _in = input
            _out = output
        End Sub

        Public Overrides ReadOnly Property CanRead As Boolean = True
        Public Overrides ReadOnly Property CanSeek As Boolean = False
        Public Overrides ReadOnly Property CanWrite As Boolean = True
        Public Overrides ReadOnly Property Length As Long
            Get
                Throw New NotSupportedException()
            End Get
        End Property
        Public Overrides Property Position As Long
            Get
                Throw New NotSupportedException()
            End Get
            Set(value As Long)
                Throw New NotSupportedException()
            End Set
        End Property

        Public Overrides Sub Flush()
            _out.Flush()
        End Sub

        Public Overrides Function Read(buffer As Byte(), offset As Integer, count As Integer) As Integer
            Return _in.Read(buffer, offset, count)
        End Function

        Public Overrides Function ReadAsync(buffer As Byte(), offset As Integer, count As Integer, cancellationToken As CancellationToken) As Task(Of Integer)
            Return _in.ReadAsync(buffer, offset, count, cancellationToken)
        End Function

        Public Overrides Function ReadAsync(buffer As Memory(Of Byte), Optional cancellationToken As CancellationToken = Nothing) As ValueTask(Of Integer)
            Return _in.ReadAsync(buffer, cancellationToken)
        End Function

        Public Overrides Sub Write(buffer As Byte(), offset As Integer, count As Integer)
            _out.Write(buffer, offset, count)
        End Sub

        Public Overrides Function WriteAsync(buffer As Byte(), offset As Integer, count As Integer, cancellationToken As CancellationToken) As Task
            Return _out.WriteAsync(buffer, offset, count, cancellationToken)
        End Function

        Public Overrides Function WriteAsync(buffer As ReadOnlyMemory(Of Byte), Optional cancellationToken As CancellationToken = Nothing) As ValueTask
            Return _out.WriteAsync(buffer, cancellationToken)
        End Function

        Protected Overrides Sub Dispose(disposing As Boolean)
            If disposing Then
                _in.Dispose()
                _out.Dispose()
            End If
            MyBase.Dispose(disposing)
        End Sub

        Public Overrides Function Seek(offset As Long, origin As SeekOrigin) As Long
            Throw New NotSupportedException()
        End Function

        Public Overrides Sub SetLength(value As Long)
            Throw New NotSupportedException()
        End Sub
    End Class

End Class
#End If
