#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Collections.Generic
Imports System.Net
Imports System.Net.NetworkInformation
Imports System.Net.Sockets
Imports System.Text
Imports Xunit

' Ticket 199 sections 3, 5, 6 and 8: the controller. The gate guard (a shut gate reads nothing, opens
' nothing, writes nothing), producer rule 1 (no address, no broadcast, no descriptor), the port with
' no fallback, one broadcast at a time, and a whole fake broadcast whose hand-off round-trips through
' this product's own reader and whose bytes really cross a socket.

Public Class LiveProducerControllerTests
    Implements IDisposable

    Private ReadOnly _servers As New List(Of LiveBroadcastServer)()

    Public Sub Dispose() Implements IDisposable.Dispose
        For Each s As LiveBroadcastServer In _servers
            s.Dispose()
        Next
    End Sub

    ''' <summary>The full port set, with everything fake: a fake encoder that turns PCM into real ADTS
    ''' frames, a fake microphone, a dictionary hive, a fixed clock and a free port.</summary>
    Private Class FakeHarness

        Public Property GateOn As Boolean = True
        Public ReadOnly Encoder As New FakeEncoder()
        Public ReadOnly Source As New FakeAudioSource()
        Public ReadOnly VideoSource As New FakeVideoSource()
        Public Property AudioKindSeen As LiveProducerSourceKind? = Nothing
        Public Property VideoKindSeen As LiveProducerSourceKind? = Nothing
        Public ReadOnly Store As New Dictionary(Of String, String)(StringComparer.Ordinal)
        Public Property Port As Integer = LiveTestPorts.FreePort()
        Public Property FailEncoder As Boolean = False
        Public Property EnrolledId As String = ""
        ''' <summary>Section 3.4's tick: video starts only with it while the exchange half does not
        ''' exist, so the video tests turn it on the way the window's checkbox would.</summary>
        Public Property AllowVideo As Boolean = False
        Public Property MicrophoneGain As Double = 1.0
        ''' <summary>The address the controller binds and publishes. A fictional one for the refusal
        ''' tests; LiveTestMachine.LanAddress() for the ones that really bind.</summary>
        Public Property Address As String = "192.168.1.50"
        Public Property NowMs As Long = 0L

        Public Function Ports() As LiveProducerPorts
            Dim harness As FakeHarness = Me
            Return New LiveProducerPorts With {
                .GateEnabled = Function() harness.GateOn,
                .PickAddress = Function() harness.Address,
                .LoadSettings = Function() New LiveProducerSettings With {
                    .AudioPort = harness.Port,
                    .AllowLanVideoViewers = harness.AllowVideo,
                    .MicrophoneGain = harness.MicrophoneGain
                },
                .EnrolledDeviceId = Function() harness.EnrolledId,
                .ReadStored = Function(key)
                                  Dim value As String = Nothing
                                  If harness.Store.TryGetValue(key, value) Then Return value
                                  Return Nothing
                              End Function,
                .WriteStored = Sub(key, value) harness.Store(key) = value,
                .CreateEncoder = Function()
                                     harness.Encoder.FailAtStart = If(harness.FailEncoder, "no runtime", "")
                                     Return harness.Encoder
                                 End Function,
                .CreateAudioSource = Function(kind)
                                         harness.AudioKindSeen = kind
                                         Return harness.Source
                                     End Function,
                .CreateVideoSource = Function(kind)
                                         harness.VideoKindSeen = kind
                                         Return harness.VideoSource
                                     End Function,
                .ClockMs = Function() harness.NowMs,
                .NewToken = Function() "aabbccdd"
            }
        End Function

    End Class

    Private Shared Function MicrophoneRequest(title As String) As LiveStartRequest
        Return New LiveStartRequest With {.Kind = LiveProducerSourceKind.Microphone, .Mode = "AUDIO_ONLY", .Title = title}
    End Function

    <Fact>
    Public Sub Lan_choice_updates_the_same_broadcast_without_restarting_capture()
        Dim address As String = LiveTestMachine.LanAddress()
        If address.Length = 0 Then Throw Xunit.Sdk.SkipException.ForSkip("No LAN address is available for the listener rebind")
        Dim harness As New FakeHarness With {.Address = address, .AllowVideo = True}
        Dim ports As LiveProducerPorts = harness.Ports()
        ports.ExchangeEndpointInfo = Function() Tuple.Create("relay.example:443", "sha256:" & New String("a"c, 64))
        Dim updates As New List(Of String)()
        ports.BroadcastChanged = Sub(s) updates.Add(s.RecordDescriptorJson)
        Dim controller As New LiveBroadcastController(ports)
        Try
            Assert.True(controller.Start(New LiveStartRequest With {.Kind = LiveProducerSourceKind.Screen, .Mode = "VIDEO_ONLY", .Password = "secret"}).Ok)
            Dim id As String = controller.State.BroadcastId
            Dim started As Date = controller.State.StartedAtUtc
            Dim token As String = controller.State.VideoToken
            Assert.True(controller.UpdateNetwork(False).Ok)
            Assert.False(controller.State.LanEndpointOn)
            Assert.Equal("127.0.0.1", controller.State.ListenerAddress)
            Assert.DoesNotContain(address, controller.State.DescriptorJson)
            Assert.Contains("192.0.2.1", controller.State.DescriptorJson)
            Assert.True(controller.UpdateNetwork(True).Ok)
            Assert.True(controller.State.LanEndpointOn)
            Assert.Equal(address, controller.State.ListenerAddress)
            Assert.Equal(id, controller.State.BroadcastId)
            Assert.Equal(started, controller.State.StartedAtUtc)
            Assert.Equal(token, controller.State.VideoToken)
            Assert.False(harness.Encoder.Stopped)
            Assert.False(harness.VideoSource.Stopped)
            Assert.Equal(2, updates.Count)
            Assert.True(controller.UpdateNetwork().Ok)
            Assert.Equal(2, updates.Count)
        Finally
            controller.Stop()
        End Try
    End Sub

    <Fact>
    Public Sub Rotating_the_link_password_on_air_replaces_the_link_pair_and_publishes_the_same_broadcast()
        ' Ticket 263 Q263-5: the link pair gets a new password, the own pair and the broadcast stay, the agent is told once.
        Dim harness As New FakeHarness With {.Address = ""}
        Dim ports As LiveProducerPorts = harness.Ports()
        ports.ExchangeEndpointInfo = Function() Tuple.Create("relay.example:443", "sha256:" & New String("a"c, 64))
        Dim changed As Integer
        ports.BroadcastChanged = Sub(s) changed += 1
        Dim controller As New LiveBroadcastController(ports)
        Assert.False(controller.CanRotateLinkPassword)
        Assert.False(controller.RotateLinkPassword("fresh-pass"))
        Try
            Assert.True(controller.Start(New LiveStartRequest With {.Kind = LiveProducerSourceKind.Microphone, .Mode = "AUDIO_ONLY", .Password = "secret"}).Ok)
            Dim id As String = controller.State.BroadcastId
            Dim ownPassword As String = controller.State.Credentials.PasswordFor(LiveCredentialPairs.OwnUser)
            Dim descriptor As String = controller.State.DescriptorJson
            Assert.True(controller.CanRotateLinkPassword)

            Assert.True(controller.RotateLinkPassword("fresh-pass"))
            Assert.Equal("fresh-pass", controller.State.Credentials.PasswordFor(LiveCredentialPairs.LinkUser))
            Assert.Equal(ownPassword, controller.State.Credentials.PasswordFor(LiveCredentialPairs.OwnUser))
            Assert.Equal("fresh-pass", controller.State.Password)
            Assert.Equal(id, controller.State.BroadcastId)
            Assert.Equal(descriptor, controller.State.DescriptorJson)    ' the link carries no password: the same link stays valid
            Assert.Equal(1, changed)
            Assert.False(harness.Encoder.Stopped)
            Assert.False(controller.RotateLinkPassword("fresh-pass"))      ' unchanged: nothing to announce
            Assert.Equal(1, changed)
        Finally
            controller.Stop()
        End Try
        Assert.False(controller.RotateLinkPassword("after-stop"))
    End Sub

    <Fact>
    Public Sub A_broadcast_without_a_link_password_has_no_link_password_to_rotate()
        Dim harness As New FakeHarness With {.Address = ""}
        Dim ports As LiveProducerPorts = harness.Ports()
        ports.ExchangeEndpointInfo = Function() Tuple.Create("relay.example:443", "sha256:" & New String("a"c, 64))
        Dim changed As Integer
        ports.BroadcastChanged = Sub(s) changed += 1
        Dim controller As New LiveBroadcastController(ports)
        Try
            Assert.True(controller.Start(MicrophoneRequest("Open")).Ok)
            Assert.False(controller.CanRotateLinkPassword)
            Assert.False(controller.RotateLinkPassword("fresh-pass"))
            Assert.Equal(0, changed)
        Finally
            controller.Stop()
        End Try
    End Sub

    <Fact>
    Public Sub Losing_the_lan_address_moves_an_exchange_broadcast_to_the_private_listener()
        Dim address As String = LiveTestMachine.LanAddress()
        If address.Length = 0 Then Throw Xunit.Sdk.SkipException.ForSkip("No LAN address is available for the listener rebind")
        Dim harness As New FakeHarness With {.Address = address}
        Dim ports As LiveProducerPorts = harness.Ports()
        ports.ExchangeEndpointInfo = Function() Tuple.Create("relay.example:443", "sha256:" & New String("a"c, 64))
        Dim changed As Integer
        ports.BroadcastChanged = Sub(s) changed += 1
        Dim controller As New LiveBroadcastController(ports)
        Try
            Assert.True(controller.Start(MicrophoneRequest("Network test")).Ok)
            Dim id As String = controller.State.BroadcastId
            harness.Address = ""
            Assert.True(controller.UpdateNetwork().Ok)
            Assert.False(controller.State.LanEndpointOn)
            Assert.Equal("127.0.0.1", controller.State.ListenerAddress)
            Assert.Equal(id, controller.State.BroadcastId)
            Assert.Equal(1, changed)
            Assert.DoesNotContain(address, controller.State.RecordDescriptorJson)
            Assert.Contains("192.0.2.1", controller.State.RecordDescriptorJson)
            harness.Address = address
            Assert.True(controller.UpdateNetwork().Ok)
            Assert.True(controller.State.LanEndpointOn)
            Assert.Equal(2, changed)
            Assert.False(harness.Encoder.Stopped)
        Finally
            controller.Stop()
        End Try
    End Sub

    <Fact>
    Public Sub A_shut_gate_refuses_the_start_and_touches_nothing()
        Dim harness As New FakeHarness() With {.GateOn = False}
        Dim controller As New LiveBroadcastController(harness.Ports())

        Dim result As LiveStartResult = controller.Start(MicrophoneRequest(""))

        Assert.False(result.Ok)
        Assert.Equal(LiveStartRefusal.GateShut, result.Refusal)
        ' The dormant state (section 8): no listener, no process, no registry value while off.
        Assert.False(controller.State.Running)
        Assert.Empty(harness.Store)
        Assert.False(harness.Encoder.Started)
        Assert.Equal(0, harness.Source.PushedChunks)
        Assert.Equal("", controller.State.DescriptorJson)
    End Sub

    <Fact>
    Public Sub No_LAN_address_means_no_broadcast_and_no_descriptor()
        Dim harness As New FakeHarness()
        Dim ports As LiveProducerPorts = harness.Ports()
        ports.PickAddress = Function() ""
        Dim controller As New LiveBroadcastController(ports)

        Dim result As LiveStartResult = controller.Start(MicrophoneRequest(""))

        Assert.False(result.Ok)
        Assert.Equal(LiveStartRefusal.NoLanAddress, result.Refusal)
        ' Producer rule 1: NEITHER source opens and no descriptor exists.
        Assert.False(harness.Encoder.Started)
        Assert.Equal(0, harness.Source.PushedChunks)
        Assert.Equal("", controller.State.DescriptorJson)
        Assert.Empty(harness.Store)
    End Sub

    <Fact>
    Public Sub A_taken_port_refuses_the_start_with_no_fallback()
        Dim machine As String = LiveTestMachine.LanAddress()
        If machine.Length = 0 Then Return ' NOT RUN: this machine has no LAN address to bind
        Using holder As New LiveTestPorts.PortHolder(machine)
            Dim harness As New FakeHarness() With {.Port = holder.Port, .Address = machine}
            Dim controller As New LiveBroadcastController(harness.Ports())

            Dim result As LiveStartResult = controller.Start(MicrophoneRequest(""))

            Assert.False(result.Ok)
            Assert.Equal(LiveStartRefusal.PortTaken, result.Refusal)
            Assert.False(controller.State.Running)
            ' Nothing else was started either: the refusal undoes the encoder and the source.
            Assert.False(harness.Encoder.Started)
            Assert.Equal(0, harness.Source.PushedChunks)
        End Using
    End Sub

    <Fact>
    Public Sub A_failed_encoder_refuses_the_start_and_releases_everything_it_had_opened()
        Dim machine As String = LiveTestMachine.LanAddress()
        If machine.Length = 0 Then Return ' NOT RUN: this machine has no LAN address to bind
        Dim harness As New FakeHarness() With {.FailEncoder = True, .Address = machine}
        Dim controller As New LiveBroadcastController(harness.Ports())

        Dim result As LiveStartResult = controller.Start(MicrophoneRequest(""))

        Assert.False(result.Ok)
        Assert.Equal(LiveStartRefusal.EncoderUnavailable, result.Refusal)
        Assert.False(controller.State.Running)
        Assert.True(harness.Encoder.Stopped, "the source was opened first and must be released again")
    End Sub

    <Fact>
    Public Sub An_encoder_that_ends_on_its_own_stops_the_broadcast_and_reports_it()
        ' FMSWIN-0828: the page kept saying on air while the encoder was dead and every listener
        ' received nothing. The broadcast must stop through the ordinary stop, the exchange record
        ' must be withdrawn and the SourceEnded reason must reach the page and the tray.
        Dim harness As New FakeHarness With {.Address = ""}
        Dim ports As LiveProducerPorts = harness.Ports()
        ports.ExchangeEndpointInfo = Function() Tuple.Create("relay.example:443", "sha256:" & New String("a"c, 64))
        Dim stoppedIds As New List(Of String)()
        ports.BroadcastStopped = Sub(stoppedId) stoppedIds.Add(stoppedId)
        Dim controller As New LiveBroadcastController(ports)
        Assert.True(controller.Start(New LiveStartRequest With {
            .Kind = LiveProducerSourceKind.Microphone, .Mode = "AUDIO_ONLY",
            .Title = "t", .Password = "pw", .BroadcastId = "fixed-id"}).Ok)
        Dim id As String = controller.State.BroadcastId
        Assert.True(controller.State.Running)

        Dim ended As New List(Of String)()
        AddHandler controller.SourceEnded, Sub(reason) ended.Add(reason)
        harness.Encoder.RaiseEnded("encoder-ended")

        ' The stop is queued to the pool (the encoder's stop joins its reader thread).
        Dim deadline As Long = Environment.TickCount64 + 5000
        While controller.State.Running AndAlso Environment.TickCount64 < deadline
            System.Threading.Thread.Sleep(10)
        End While
        Assert.False(controller.State.Running, "the broadcast must leave the on-air state")
        Assert.Equal(id, Assert.Single(stoppedIds))
        Assert.Equal("encoder-ended", Assert.Single(ended))
        Assert.True(harness.Encoder.Stopped)
        Assert.True(harness.Source.Stopped, "the capture device must be released")
        Assert.Equal("", controller.State.DescriptorJson) ' no descriptor of a dead broadcast stays published
    End Sub

    <Fact>
    Public Sub A_broadcast_runs_and_its_descriptor_round_trips()
        Dim machine As String = LiveTestMachine.LanAddress()
        If machine.Length = 0 Then Return ' NOT RUN: this machine has no LAN address to bind
        Dim harness As New FakeHarness() With {.EnrolledId = "device-7", .Address = machine}
        Dim controller As New LiveBroadcastController(harness.Ports())

        Dim result As LiveStartResult = controller.Start(MicrophoneRequest("Kitchen PC"))
        Assert.True(result.Ok)

        Dim state As LiveProducerState = controller.State
        Assert.True(state.Running)
        Assert.Equal("http://" & machine & ":" & harness.Port.ToString(Globalization.CultureInfo.InvariantCulture) & "/live-audio.aac", state.Url)
        Assert.Equal("device-7", JsonSourceId(state.DescriptorJson))

        ' The three channels carry the SAME description (producer rule 3), and the reader accepts it.
        Dim fromText As LiveBroadcastReadResult = LiveBroadcastReader.ReadText(state.DescriptorJson)
        Dim fromBarcode As LiveBroadcastReadResult = LiveBroadcastReader.ReadText(state.BarcodeText)
        Assert.Equal(LiveReadStatus.Ok, fromText.Status)
        Assert.Equal(LiveReadStatus.Ok, fromBarcode.Status)
        Assert.Equal(fromText.Descriptor.Url, fromBarcode.Descriptor.Url)
        Assert.Equal("Kitchen PC", fromBarcode.Descriptor.Title)
        Assert.Equal("device-7", fromBarcode.Descriptor.SourceId)

        ' The enrolled device id won, so nothing was drawn into the hive.
        Assert.Empty(harness.Store)

        controller.Stop()
        Assert.False(controller.State.Running)
        Assert.True(harness.Encoder.Stopped)
    End Sub

    Private Shared Function JsonSourceId(json As String) As String
        Dim result As LiveBroadcastReadResult = LiveBroadcastReader.ReadText(json)
        Assert.Equal(LiveReadStatus.Ok, result.Status)
        Return result.Descriptor.SourceId
    End Function

    <Fact>
    Public Sub An_unenrolled_device_draws_one_stable_sourceId_into_the_hive()
        Dim machine As String = LiveTestMachine.LanAddress()
        If machine.Length = 0 Then Return ' NOT RUN: this machine has no LAN address to bind
        Dim harness As New FakeHarness() With {.Address = machine}
        Dim controller As New LiveBroadcastController(harness.Ports())
        Assert.True(controller.Start(MicrophoneRequest("")).Ok)
        Assert.Single(harness.Store)
        Assert.True(harness.Store.ContainsKey(LiveProducerContract.SourceIdRegistryValue))
        Dim first As String = harness.Store(LiveProducerContract.SourceIdRegistryValue)
        Assert.StartsWith("fmsw-", first)
        controller.Stop()

        ' The next broadcast keeps it: stable per device.
        Assert.True(controller.Start(MicrophoneRequest("")).Ok)
        Assert.Equal(first, harness.Store(LiveProducerContract.SourceIdRegistryValue))
        controller.Stop()
    End Sub

    <Fact>
    Public Sub One_live_broadcast_at_a_time_the_second_start_is_refused()
        Dim machine As String = LiveTestMachine.LanAddress()
        If machine.Length = 0 Then Return ' NOT RUN: this machine has no LAN address to bind
        Dim harness As New FakeHarness() With {.Address = machine}
        Dim controller As New LiveBroadcastController(harness.Ports())
        Assert.True(controller.Start(MicrophoneRequest("one")).Ok)

        Dim second As LiveStartResult = controller.Start(MicrophoneRequest("two"))
        Assert.False(second.Ok)
        Assert.Equal(LiveStartRefusal.AlreadyRunning, second.Refusal)
        Assert.Equal("one", LiveBroadcastReader.ReadText(controller.State.DescriptorJson).Descriptor.Title)

        controller.Stop()
        ' After the stop a new broadcast may start.
        Assert.True(controller.Start(MicrophoneRequest("three")).Ok)
        controller.Stop()
    End Sub

    <Fact>
    Public Sub A_whole_fake_broadcast_crosses_a_real_socket_the_producer_side_of_acceptance_1()
        Dim machine As String = LiveTestMachine.LanAddress()
        If machine.Length = 0 Then Return ' NOT RUN: this machine has no LAN address to bind
        Dim harness As New FakeHarness() With {.Address = machine}
        Dim controller As New LiveBroadcastController(harness.Ports())
        Assert.True(controller.Start(MicrophoneRequest("")).Ok)

        ' The capture pushes, the encoder turns PCM into ADTS frames, the hub fans out, the listener
        ' drinks the bytes over a real TCP connection - every layer in place except the device.
        harness.Source.Emit(10)
        Dim port As Integer = controller.State.Port
        System.Threading.Thread.Sleep(150)

        Using client As New TcpClient()
            client.Connect(System.Net.IPAddress.Parse(machine), port)
            Using stream As NetworkStream = client.GetStream()
                Dim request As Byte() = Encoding.ASCII.GetBytes("GET /live-audio.aac HTTP/1.1" & ControlChars.CrLf & "Host: pc" & ControlChars.CrLf & ControlChars.CrLf)
                stream.Write(request, 0, request.Length)
                stream.ReadTimeout = 3000

                Dim head As New List(Of Byte)()
                Dim buffer(16383) As Byte
                Dim headDone As Boolean = False
                While Not headDone
                    Dim read As Integer = stream.Read(buffer, 0, buffer.Length)
                    If read <= 0 Then Exit While
                    For i As Integer = 0 To read - 1
                        head.Add(buffer(i))
                    Next
                    Dim text As String = Encoding.ASCII.GetString(head.ToArray())
                    If text.Contains(ControlChars.CrLf & ControlChars.CrLf) Then headDone = True
                End While
                Dim headText As String = Encoding.ASCII.GetString(head.ToArray())
                Assert.StartsWith("HTTP/1.1 200 OK", headText)
                Assert.Contains("Content-Type: audio/aac", headText)
                Assert.Contains("Transfer-Encoding: chunked", headText)
                Assert.Contains("Accept-Ranges: none", headText)
                Assert.Contains("icy-br: 128", headText)
                Assert.DoesNotContain("icy-metaint", headText, StringComparison.OrdinalIgnoreCase)

                ' More capture flows while the listener is attached: the listener receives it.
                Dim before As Integer = harness.Source.PushedChunks
                harness.Source.Emit(6)
                Dim body As New List(Of Byte)()
                Dim deadline As Date = Date.UtcNow.AddSeconds(5)
                While Date.UtcNow < deadline AndAlso body.Count < 300
                    Try
                        Dim read As Integer = stream.Read(buffer, 0, buffer.Length)
                        If read <= 0 Then Exit While
                        For i As Integer = 0 To read - 1
                            body.Add(buffer(i))
                        Next
                    Catch ex As Exception
                        Exit While
                    End Try
                End While

                Dim bodyText As String = Encoding.ASCII.GetString(body.ToArray())
                Assert.True(body.Count > 0, "the listener must receive bytes after the attach")

                ' Unwrap the chunked body and count whole ADTS frames: frames decode.
                Dim payload As New List(Of Byte)()
                Dim all As Byte() = body.ToArray()
                Dim i2 As Integer = 0
                While i2 < all.Length
                    Dim lineEnd As Integer = Array.IndexOf(all, CByte(10), i2)
                    If lineEnd < 0 Then Exit While
                    Dim lengthText As String = Encoding.ASCII.GetString(all, i2, lineEnd - i2 - 1).Trim()
                    Dim length As Integer
                    If Not Integer.TryParse(lengthText, Globalization.NumberStyles.HexNumber, Globalization.CultureInfo.InvariantCulture, length) Then Exit While
                    If length = 0 Then Exit While
                    Dim chunk(length - 1) As Byte
                    If lineEnd + 1 + length > all.Length Then Exit While
                    Array.Copy(all, lineEnd + 1, chunk, 0, length)
                    payload.AddRange(chunk)
                    i2 = lineEnd + 1 + length + 2
                End While
                Assert.True(payload.Count > 0, "at least one whole chunked frame reached the listener")
                Assert.True(LiveAdtsFrames.CountFrames(payload.ToArray()) > 0, "the payload decodes as ADTS frames")

                ' The listener count is visible to the window's state (safety rule 2).
                Dim counted As Integer = 0
                Dim waited As Integer = 0
                While counted = 0 AndAlso waited < 50
                    counted = controller.State.Listeners
                    System.Threading.Thread.Sleep(50)
                    waited += 1
                End While
                Assert.True(counted >= 1, "the controller counts the attached listener")
            End Using
        End Using

        controller.Stop()
        Assert.False(controller.State.Running)
        ' Acceptance 3: after the stop the port is gone.
        Dim refused As Boolean = False
        Try
            Using probe As New TcpClient()
                probe.Connect(System.Net.IPAddress.Parse(machine), port)
            End Using
        Catch ex As SocketException
            refused = True
        End Try
        Assert.True(refused, "no port remains after the stop")
    End Sub

    <Fact>
    Public Sub A_video_start_without_the_LAN_tick_is_refused_until_the_exchange_half_exists()
        ' Section 3.4: video starts exchange-only (173) unless the user ticks "Allow viewers on my
        ' network". With the tick off and 173 not built, there is no reachable endpoint of any
        ' transport, and producer rule 1 as amended says no start.
        Dim harness As New FakeHarness()
        Dim controller As New LiveBroadcastController(harness.Ports())
        Dim request As New LiveStartRequest With {.Kind = LiveProducerSourceKind.Screen, .Mode = "VIDEO_AUDIO"}

        Dim result As LiveStartResult = controller.Start(request)
        Assert.False(result.Ok)
        Assert.Equal(LiveStartRefusal.NoLanAddress, result.Refusal)
        Assert.False(harness.Encoder.Started)
    End Sub

    <Fact>
    Public Sub Exchange_only_video_uses_a_private_listener_and_cleans_up_after_publication_errors()
        Dim harness As New FakeHarness()
        harness.VideoSource.FramesPerSecond = 15
        harness.Encoder.EmitVideoOnStart = True
        Dim ports As LiveProducerPorts = harness.Ports()
        ports.ExchangeEndpointInfo = Function() Tuple.Create("relay.example:443", "sha256:" & New String("a"c, 64))
        ports.BroadcastStarted = Sub(state, audio, video)
                                     Assert.Equal(0, audio.RetainedSegments)
                                     Assert.Equal(1, video.RetainedSegments)
                                 End Sub
        Dim controller As New LiveBroadcastController(ports)
        Try
            Dim result As LiveStartResult = controller.Start(New LiveStartRequest With {.Kind = LiveProducerSourceKind.Camera, .Mode = "VIDEO_ONLY"})
            Assert.True(result.Ok, result.SeamReason)
            Assert.Equal("127.0.0.1", controller.State.ListenerAddress)
            Assert.Equal(15, harness.Encoder.LastOptions.VideoFps)
            ' Ticket 239 CR-15: no password and no LAN endpoint, so there is nothing the person may hand out (the window then asks
            ' for a password); the account's own directory record keeps its exchange endpoints.
            Assert.Equal("", controller.State.DescriptorJson)
            Assert.Equal("", controller.State.BarcodeText)
            Assert.True(controller.State.HandOffWithheld)
            Dim descriptor As LiveBroadcastReadResult = LiveBroadcastReader.ReadText(controller.State.RecordDescriptorJson)
            Assert.DoesNotContain(descriptor.Descriptor.Endpoints, Function(endpoint) endpoint.Transport = "HTTP")
            Using client As New TcpClient()
                client.Connect(IPAddress.Loopback, harness.Port)
            End Using
            Using client As New TcpClient()
                Assert.Throws(Of SocketException)(Sub() client.Connect(IPAddress.Parse(harness.Address), harness.Port))
            End Using
            ports.BroadcastStopped = Sub(id)
                                         Throw New IO.IOException("publication unavailable")
                                     End Sub
        Finally
            controller.Stop()
        End Try
        Assert.True(harness.VideoSource.Stopped)
        Assert.True(harness.Encoder.Stopped)
        Assert.False(controller.State.Running)
        Using client As New TcpClient()
            Assert.Throws(Of SocketException)(Sub() client.Connect(IPAddress.Loopback, harness.Port))
        End Using
    End Sub

    <Fact>
    Public Sub A_protected_exchange_broadcast_never_advertises_the_unprotected_relay()
        Dim harness As New FakeHarness()
        Dim ports As LiveProducerPorts = harness.Ports()
        ports.ExchangeEndpointInfo = Function() Tuple.Create("relay.example:443", "sha256:" & New String("a"c, 64))
        Dim controller As New LiveBroadcastController(ports)
        Try
            Dim result As LiveStartResult = controller.Start(New LiveStartRequest With {.Kind = LiveProducerSourceKind.Screen,
                .Mode = "VIDEO_ONLY", .Password = "separate-secret"})
            Assert.True(result.Ok, result.SeamReason)
            Dim descriptor As LiveBroadcastReadResult = LiveBroadcastReader.ReadText(controller.State.DescriptorJson)
            Assert.Equal("password-v1", descriptor.Descriptor.AuthScheme)
            Assert.Equal("", controller.State.RelayUrl)
            Assert.Single(descriptor.Descriptor.Endpoints)
            Assert.Equal("TUNNEL", descriptor.Descriptor.Endpoints(0).Transport)
            Assert.DoesNotContain("separate-secret", controller.State.BarcodeText)
            Assert.DoesNotContain("separate-secret", controller.State.DescriptorJson)
            ' Ticket 239 CR-15: a protected broadcast is handed out whole, so nothing is withheld and the record needs no split
            Assert.False(controller.State.HandOffWithheld)
            Assert.Equal("listener", controller.State.AuthUser)
            Assert.Equal("", controller.State.RecordDescriptorJson)
        Finally
            controller.Stop()
        End Try
    End Sub

    <Fact>
    Public Sub Without_a_password_an_exchange_only_broadcast_has_no_hand_out_but_keeps_its_record()
        ' Ticket 239 CR-15 (LIVE-BROADCAST item M): video with the LAN tick off reaches the world through the exchange only. With no
        ' password the link, the code and the file have nothing they may carry, so they are empty and the window says why.
        Dim harness As New FakeHarness()
        Dim ports As LiveProducerPorts = harness.Ports()
        ports.ExchangeEndpointInfo = Function() Tuple.Create("relay.example:443", "sha256:" & New String("a"c, 64))
        Dim controller As New LiveBroadcastController(ports)
        Try
            Dim result As LiveStartResult = controller.Start(New LiveStartRequest With {.Kind = LiveProducerSourceKind.Screen, .Mode = "VIDEO_ONLY"})
            Assert.True(result.Ok, result.SeamReason)
            Dim state As LiveProducerState = controller.State
            Assert.True(state.Running)
            Assert.True(state.HandOffWithheld)
            Assert.Equal("", state.DescriptorJson)
            Assert.Equal("", state.BarcodeText)
            ' the account's own directory record is unchanged: relay and tunnel are in it
            Dim record As LiveBroadcastReadResult = LiveBroadcastReader.ReadText(state.RecordDescriptorJson)
            Assert.Equal(LiveReadStatus.Ok, record.Status)
            Assert.Contains(record.Descriptor.Endpoints, Function(endpoint) endpoint.Transport = "RELAY")
            Assert.Contains(record.Descriptor.Endpoints, Function(endpoint) endpoint.Transport = "TUNNEL")
        Finally
            controller.Stop()
        End Try
    End Sub

    <Fact>
    Public Sub Without_a_password_the_hand_out_is_the_LAN_alone_while_the_record_keeps_every_endpoint()
        Dim machine As String = LiveTestMachine.LanAddress()
        If machine.Length = 0 Then Return ' NOT RUN: this machine has no LAN address to bind
        Dim harness As New FakeHarness() With {.Address = machine}
        Dim ports As LiveProducerPorts = harness.Ports()
        ports.ExchangeEndpointInfo = Function() Tuple.Create("relay.example:443", "sha256:" & New String("a"c, 64))
        Dim controller As New LiveBroadcastController(ports)
        Try
            Assert.True(controller.Start(MicrophoneRequest("Kitchen PC")).Ok)
            Dim state As LiveProducerState = controller.State
            Assert.True(state.HandOffWithheld)

            ' the three channels are built from the one hand-out descriptor: the LAN endpoint alone
            Dim fromText As LiveBroadcastReadResult = LiveBroadcastReader.ReadText(state.DescriptorJson)
            Dim fromBarcode As LiveBroadcastReadResult = LiveBroadcastReader.ReadText(state.BarcodeText)
            Assert.Equal(LiveReadStatus.Ok, fromText.Status)
            Assert.Equal(LiveReadStatus.Ok, fromBarcode.Status)
            Assert.Single(fromText.Descriptor.Endpoints)
            Assert.Single(fromBarcode.Descriptor.Endpoints)
            Assert.Equal("HTTP", fromBarcode.Descriptor.Endpoints(0).Transport)
            Assert.DoesNotContain("relay.example", state.DescriptorJson)

            ' while the account's own record has every endpoint
            Dim record As LiveBroadcastReadResult = LiveBroadcastReader.ReadText(state.RecordDescriptorJson)
            Assert.Equal(LiveReadStatus.Ok, record.Status)
            Assert.Equal(3, record.Descriptor.Endpoints.Count)
            Assert.Contains("relay.example", state.RecordDescriptorJson)
        Finally
            controller.Stop()
        End Try
    End Sub

    <Fact>
    Public Sub A_throwing_source_factory_does_not_leave_an_encoder_or_listener_open()
        Dim harness As New FakeHarness()
        Dim ports As LiveProducerPorts = harness.Ports()
        ports.ExchangeEndpointInfo = Function() Tuple.Create("relay.example:443", "sha256:" & New String("a"c, 64))
        ports.CreateVideoSource = Function(kind)
                                      Throw New InvalidOperationException("capture unavailable")
                                  End Function
        Dim controller As New LiveBroadcastController(ports)
        Dim result As LiveStartResult = controller.Start(New LiveStartRequest With {.Kind = LiveProducerSourceKind.Screen, .Mode = "VIDEO_ONLY"})
        Assert.False(result.Ok)
        Assert.False(controller.State.Running)
        Assert.Equal("", controller.State.DescriptorJson)
        Assert.True(harness.Encoder.Stopped)
        Using client As New TcpClient()
            Assert.Throws(Of SocketException)(Sub() client.Connect(IPAddress.Loopback, harness.Port))
        End Using
    End Sub

    <Fact>
    Public Sub Exchange_only_start_without_a_lan_address_uses_the_documentation_host_in_inner()
        Dim harness As New FakeHarness With {.Address = ""}
        Dim ports As LiveProducerPorts = harness.Ports()
        ports.ExchangeEndpointInfo = Function() Tuple.Create("relay.example:443", "sha256:" & New String("a"c, 64))
        Dim controller As New LiveBroadcastController(ports)
        Try
            Dim result As LiveStartResult = controller.Start(New LiveStartRequest With {.Kind = LiveProducerSourceKind.Screen, .Mode = "VIDEO_ONLY"})
            Assert.True(result.Ok, result.SeamReason)
            Assert.Equal("127.0.0.1", controller.State.ListenerAddress)
            ' Ticket 239 CR-15: the inner address lives in the account's own record; with no password nothing is handed out.
            Assert.Equal("", controller.State.DescriptorJson)
            Assert.True(controller.State.HandOffWithheld)
            Dim descriptor As LiveBroadcastReadResult = LiveBroadcastReader.ReadText(controller.State.RecordDescriptorJson)
            Assert.DoesNotContain(descriptor.Descriptor.Endpoints, Function(endpoint) endpoint.Transport = "HTTP")
            Assert.Contains("http://192.0.2.1:", controller.State.RecordDescriptorJson)
            Assert.DoesNotContain("127.0.0.1", controller.State.RecordDescriptorJson)
        Finally
            controller.Stop()
        End Try
    End Sub

    <Fact>
    Public Sub Video_with_a_lan_address_but_the_lan_listener_off_uses_the_documentation_host_in_inner()
        ' LIVE-BROADCAST item J names both cases: no usable LAN address (above) and the video LAN listener off. Here the machine HAS a
        ' publishable address, but the tick is off: the server binds loopback for the tunnel, no HTTP endpoint is written, and `inner`
        ' keeps the scheme / port / token / path on 192.0.2.1 so the private address never rides inside the record.
        Dim harness As New FakeHarness With {.Address = "192.168.1.50", .AllowVideo = False}
        Dim ports As LiveProducerPorts = harness.Ports()
        ports.ExchangeEndpointInfo = Function() Tuple.Create("relay.example:443", "sha256:" & New String("a"c, 64))
        Dim controller As New LiveBroadcastController(ports)
        Try
            Dim result As LiveStartResult = controller.Start(New LiveStartRequest With {.Kind = LiveProducerSourceKind.Screen, .Mode = "VIDEO_ONLY"})
            Assert.True(result.Ok, result.SeamReason)
            Assert.Equal("127.0.0.1", controller.State.ListenerAddress)
            Dim record As LiveBroadcastReadResult = LiveBroadcastReader.ReadText(controller.State.RecordDescriptorJson)
            Assert.Equal(LiveReadStatus.Ok, record.Status)
            Assert.DoesNotContain(record.Descriptor.Endpoints, Function(endpoint) endpoint.Transport = "HTTP")
            Dim tunnel As LiveBroadcastEndpoint = record.Descriptor.Endpoints.Find(Function(endpoint) endpoint.Transport = "TUNNEL")
            Assert.NotNull(tunnel)
            Assert.Equal("http://192.0.2.1:" & harness.Port.ToString(Globalization.CultureInfo.InvariantCulture) & "/aabbccdd" & LiveProducerContract.VideoPath, tunnel.Inner)
            Assert.DoesNotContain("192.168.1.50", controller.State.RecordDescriptorJson)
            Assert.DoesNotContain("192.168.1.50", controller.State.DescriptorJson)
            ' the state still names the machine's own address for the window; only the document leaves it out
            Assert.Equal("192.168.1.50", controller.State.Address)
        Finally
            controller.Stop()
        End Try
    End Sub

    <Fact>
    Public Sub Video_with_the_lan_listener_on_keeps_the_lan_address_in_inner_and_in_the_http_endpoint()
        Dim machine As String = LiveTestMachine.LanAddress()
        If machine.Length = 0 Then Return ' NOT RUN: this machine has no LAN address to bind
        Dim harness As New FakeHarness With {.Address = machine, .AllowVideo = True}
        Dim ports As LiveProducerPorts = harness.Ports()
        ports.ExchangeEndpointInfo = Function() Tuple.Create("relay.example:443", "sha256:" & New String("a"c, 64))
        Dim controller As New LiveBroadcastController(ports)
        Try
            Dim result As LiveStartResult = controller.Start(New LiveStartRequest With {.Kind = LiveProducerSourceKind.Screen, .Mode = "VIDEO_ONLY"})
            Assert.True(result.Ok, result.SeamReason)
            Assert.Equal(machine, controller.State.ListenerAddress)
            Dim record As LiveBroadcastReadResult = LiveBroadcastReader.ReadText(controller.State.RecordDescriptorJson)
            Assert.Equal(LiveReadStatus.Ok, record.Status)
            Assert.Contains(record.Descriptor.Endpoints, Function(endpoint) endpoint.Transport = "HTTP")
            Dim tunnel As LiveBroadcastEndpoint = record.Descriptor.Endpoints.Find(Function(endpoint) endpoint.Transport = "TUNNEL")
            Assert.NotNull(tunnel)
            Assert.StartsWith("http://" & machine & ":", tunnel.Inner, StringComparison.Ordinal)
            Assert.DoesNotContain("192.0.2.1", controller.State.RecordDescriptorJson)
        Finally
            controller.Stop()
        End Try
    End Sub

    <Fact>
    Public Sub A_camera_start_opens_the_camera_source_of_the_asked_kind()
        ' Phase B3: the camera is a video source like the screen - the same seam carries the KIND
        ' to the host's factory, so the source that opens is the camera's and nothing else, and
        ' VIDEO_ONLY opens no audio source at all.
        Dim machine As String = LiveTestMachine.LanAddress()
        If machine.Length = 0 Then Return ' NOT RUN: this machine has no LAN address to bind
        Dim harness As New FakeHarness() With {.AllowVideo = True, .Address = machine}
        Dim controller As New LiveBroadcastController(harness.Ports())
        Dim request As New LiveStartRequest With {
            .Kind = LiveProducerSourceKind.Camera, .Mode = "VIDEO_ONLY", .Title = "doorbell"
        }

        Dim result As LiveStartResult = controller.Start(request)
        Assert.True(result.Ok)

        ' The factory was asked for the CAMERA, and the camera's source really started.
        Assert.Equal(LiveProducerSourceKind.Camera, harness.VideoKindSeen)
        Assert.True(harness.VideoSource.Started)
        Assert.Equal("fake camera", controller.State.SourceName)

        ' VIDEO_ONLY: no audio source opened, the encoder was told the video shape.
        Assert.Equal(0, harness.Source.PushedChunks)
        Assert.True(harness.Encoder.LastOptions.WithVideo)
        Assert.False(harness.Encoder.LastOptions.WithAudio)

        ' The descriptor is the video mode's, and the video URL carries the opaque token (item H).
        Assert.Contains("/aabbccdd/live.ts", controller.State.Url)

        controller.Stop()
        Assert.False(controller.State.Running)
        Assert.True(harness.VideoSource.Stopped)
        Assert.True(harness.Encoder.Stopped)
    End Sub

    <Fact>
    Public Sub Late_video_listener_on_loopback_tunnel_target_requests_an_immediate_keyframe()
        ' Exchange-only video binds 127.0.0.1 for the tunnel bridge (ExchangeDeviceAgent.HandleBroadcastOpenAsync):
        ' connecting to the tokenized video path must trigger ILiveEncoder.RequestKeyframe() immediately.
        Dim harness As New FakeHarness() With {.Address = ""}
        Dim ports As LiveProducerPorts = harness.Ports()
        ports.ExchangeEndpointInfo = Function() Tuple.Create("relay.example:443", "sha256:" & New String("a"c, 64))
        Dim controller As New LiveBroadcastController(ports)
        Try
            Assert.True(controller.Start(New LiveStartRequest With {.Kind = LiveProducerSourceKind.Screen, .Mode = "VIDEO_ONLY"}).Ok)
            Assert.Equal(0, harness.Encoder.KeyframeRequests)

            Using client As New TcpClient()
                client.Connect(IPAddress.Loopback, harness.Port)
                Using stream As NetworkStream = client.GetStream()
                    Dim req As Byte() = Encoding.ASCII.GetBytes("GET /aabbccdd/live.ts HTTP/1.1" & ControlChars.CrLf & "Host: 127.0.0.1" & ControlChars.CrLf & ControlChars.CrLf)
                    stream.Write(req, 0, req.Length)
                    stream.ReadTimeout = 3000
                    Dim buf(511) As Byte
                    Dim read As Integer = stream.Read(buf, 0, buf.Length)
                    Assert.True(read > 0)
                    Assert.StartsWith("HTTP/1.1 200 OK", Encoding.ASCII.GetString(buf, 0, read))
                End Using
            End Using

            Assert.Equal(1, harness.Encoder.KeyframeRequests)
        Finally
            controller.Stop()
        End Try
    End Sub

    <Fact>
    Public Sub Late_video_listener_on_LAN_requests_an_immediate_keyframe()
        Dim machine As String = LiveTestMachine.LanAddress()
        If machine.Length = 0 Then Return ' NOT RUN: this machine has no LAN address to bind
        Dim harness As New FakeHarness() With {.Address = machine, .AllowVideo = True}
        Dim controller As New LiveBroadcastController(harness.Ports())
        Try
            Assert.True(controller.Start(New LiveStartRequest With {.Kind = LiveProducerSourceKind.Screen, .Mode = "VIDEO_AUDIO"}).Ok)
            Assert.Equal(0, harness.Encoder.KeyframeRequests)

            Using client As New TcpClient()
                client.Connect(IPAddress.Parse(machine), harness.Port)
                Using stream As NetworkStream = client.GetStream()
                    Dim req As Byte() = Encoding.ASCII.GetBytes("GET /aabbccdd/live.ts HTTP/1.1" & ControlChars.CrLf & "Host: " & machine & ControlChars.CrLf & ControlChars.CrLf)
                    stream.Write(req, 0, req.Length)
                    stream.ReadTimeout = 3000
                    Dim buf(511) As Byte
                    Dim read As Integer = stream.Read(buf, 0, buf.Length)
                    Assert.True(read > 0)
                    Assert.StartsWith("HTTP/1.1 200 OK", Encoding.ASCII.GetString(buf, 0, read))
                End Using
            End Using

            Assert.Equal(1, harness.Encoder.KeyframeRequests)
        Finally
            controller.Stop()
        End Try
    End Sub

    <Fact>
    Public Sub Relay_keyframe_hint_shares_cooldown_across_attaches_and_checks_active_video_id()
        Dim harness As New FakeHarness() With {.Address = "", .NowMs = 1000L}
        Dim ports As LiveProducerPorts = harness.Ports()
        ports.ExchangeEndpointInfo = Function() Tuple.Create("relay.example:443", "sha256:" & New String("a"c, 64))
        Dim controller As New LiveBroadcastController(ports)
        Try
            Assert.True(controller.Start(New LiveStartRequest With {
                .BroadcastId = "BCAST-VIDEO-1",
                .Kind = LiveProducerSourceKind.Screen,
                .Mode = "VIDEO_ONLY"
            }).Ok)
            Assert.Equal(0, harness.Encoder.KeyframeRequests)

            ' Wrong or empty broadcastId never requests a keyframe.
            controller.RequestVideoKeyframeFor("")
            controller.RequestVideoKeyframeFor("OTHER-BCAST")
            Assert.Equal(0, harness.Encoder.KeyframeRequests)

            ' First relay hint triggers immediately; second within 250 ms cooldown is dropped.
            controller.RequestVideoKeyframeFor("BCAST-VIDEO-1")
            Assert.Equal(1, harness.Encoder.KeyframeRequests)
            harness.NowMs += 200L
            controller.RequestVideoKeyframeFor("BCAST-VIDEO-1")
            Assert.Equal(1, harness.Encoder.KeyframeRequests)

            ' Shared cooldown also blocks a tunnel attach inside 250 ms, then allows after 250 ms passes.
            harness.NowMs += 50L
            Using client As New TcpClient()
                client.Connect(IPAddress.Loopback, harness.Port)
                Using stream As NetworkStream = client.GetStream()
                    Dim req As Byte() = Encoding.ASCII.GetBytes("GET /aabbccdd/live.ts HTTP/1.1" & ControlChars.CrLf & "Host: 127.0.0.1" & ControlChars.CrLf & ControlChars.CrLf)
                    stream.Write(req, 0, req.Length)
                    stream.ReadTimeout = 3000
                    Dim buf(511) As Byte
                    Assert.True(stream.Read(buf, 0, buf.Length) > 0)
                End Using
            End Using
            Assert.Equal(2, harness.Encoder.KeyframeRequests)

            ' Relay hint immediately after tunnel attach shares the same 250 ms cooldown.
            harness.NowMs += 100L
            controller.RequestVideoKeyframeFor("BCAST-VIDEO-1")
            Assert.Equal(2, harness.Encoder.KeyframeRequests)

            harness.NowMs += 150L
            controller.RequestVideoKeyframeFor("BCAST-VIDEO-1")
            Assert.Equal(3, harness.Encoder.KeyframeRequests)
        Finally
            controller.Stop()
        End Try

        ' Audio-only broadcast never triggers encoder keyframe requests on relay hint.
        Dim audioHarness As New FakeHarness() With {.Address = "", .NowMs = 5000L}
        Dim audioPorts As LiveProducerPorts = audioHarness.Ports()
        audioPorts.ExchangeEndpointInfo = Function() Tuple.Create("relay.example:443", "sha256:" & New String("a"c, 64))
        Dim audioController As New LiveBroadcastController(audioPorts)
        Try
            Assert.True(audioController.Start(New LiveStartRequest With {
                .BroadcastId = "BCAST-AUDIO-1",
                .Kind = LiveProducerSourceKind.Microphone,
                .Mode = "AUDIO_ONLY"
            }).Ok)
            audioController.RequestVideoKeyframeFor("BCAST-AUDIO-1")
            Assert.Equal(0, audioHarness.Encoder.KeyframeRequests)
        Finally
            audioController.Stop()
        End Try
    End Sub

    <Fact>
    Public Sub DisplayTitle_prefers_typed_title_and_falls_back_to_source_name()
        Dim typed As New LiveProducerState With {.Title = "  LAB CLOCK  ", .SourceName = "Screen of MARK"}
        Assert.Equal("LAB CLOCK", typed.DisplayTitle())

        Dim untyped As New LiveProducerState With {.Title = "   ", .SourceName = "Screen of MARK"}
        Assert.Equal("Screen of MARK", untyped.DisplayTitle())

        Dim empty As New LiveProducerState()
        Assert.Equal("", empty.DisplayTitle())
    End Sub

    <Fact>
    Public Sub Screen_with_system_audio_opens_loopback_stereo_without_microphone_gain()
        Dim harness As New FakeHarness() With {.Address = "", .MicrophoneGain = 2.5}
        Dim ports As LiveProducerPorts = harness.Ports()
        ports.ExchangeEndpointInfo = Function() Tuple.Create("relay.example:443", "sha256:" & New String("a"c, 64))
        Dim controller As New LiveBroadcastController(ports)
        Try
            Dim result As LiveStartResult = controller.Start(New LiveStartRequest With {
                .Kind = LiveProducerSourceKind.Screen,
                .AudioKind = LiveProducerSourceKind.SystemAudio,
                .Mode = "VIDEO_AUDIO"
            })
            Assert.True(result.Ok, result.SeamReason)
            Assert.Equal(LiveProducerSourceKind.SystemAudio, harness.AudioKindSeen)
            Assert.Equal(LiveProducerSourceKind.Screen, harness.VideoKindSeen)
            Assert.Equal(1.0, harness.Source.Gain, 5)
            Assert.True(harness.Encoder.LastOptions.WithVideo)
            Assert.True(harness.Encoder.LastOptions.WithAudio)
            Assert.Equal(LiveProducerContract.StereoChannels, harness.Encoder.LastOptions.Channels)

            Dim descriptor As LiveBroadcastReadResult = LiveBroadcastReader.ReadText(controller.State.RecordDescriptorJson)
            Assert.Equal(LiveReadStatus.Ok, descriptor.Status)
            Assert.Equal("VIDEO_AUDIO", descriptor.Descriptor.Mode)
            Using doc As System.Text.Json.JsonDocument = System.Text.Json.JsonDocument.Parse(controller.State.RecordDescriptorJson)
                Dim endpoints As System.Text.Json.JsonElement = doc.RootElement.GetProperty("endpoints")
                Assert.True(endpoints.GetArrayLength() > 0)
                For Each ep As System.Text.Json.JsonElement In endpoints.EnumerateArray()
                    Assert.Equal(2, ep.GetProperty("channels").GetInt32())
                Next
            End Using
        Finally
            controller.Stop()
        End Try
    End Sub

    <Fact>
    Public Sub Screen_with_microphone_opens_microphone_mono_with_microphone_gain()
        Dim harness As New FakeHarness() With {.Address = "", .MicrophoneGain = 2.5}
        Dim ports As LiveProducerPorts = harness.Ports()
        ports.ExchangeEndpointInfo = Function() Tuple.Create("relay.example:443", "sha256:" & New String("a"c, 64))
        Dim controller As New LiveBroadcastController(ports)
        Try
            Dim result As LiveStartResult = controller.Start(New LiveStartRequest With {
                .Kind = LiveProducerSourceKind.Screen,
                .AudioKind = LiveProducerSourceKind.Microphone,
                .Mode = "VIDEO_AUDIO"
            })
            Assert.True(result.Ok, result.SeamReason)
            Assert.Equal(LiveProducerSourceKind.Microphone, harness.AudioKindSeen)
            Assert.Equal(2.5, harness.Source.Gain, 5)
            Assert.Equal(LiveProducerContract.MonoChannels, harness.Encoder.LastOptions.Channels)
        Finally
            controller.Stop()
        End Try
    End Sub

    <Fact>
    Public Sub Upload_rate_meter_tracks_sliding_window_and_decays_to_zero()
        Dim nowMs As Long = 0L
        Dim meter As New LiveUploadRateMeter(Function() nowMs)
        Assert.Equal(0L, meter.BytesPerSecond())
        Assert.Equal(0L, meter.TotalBytes)

        ' Non-positive writes are ignored.
        meter.Record(0)
        meter.Record(-42)
        Assert.Equal(0L, meter.BytesPerSecond())
        Assert.Equal(0L, meter.TotalBytes)

        ' Initial ramp-up clamps denominator to 1000 ms to avoid spikes.
        meter.Record(50000)
        Assert.Equal(50000L, meter.BytesPerSecond())
        nowMs = 500L
        meter.Record(50000)
        Assert.Equal(100000L, meter.BytesPerSecond())
        nowMs = 1000L
        Assert.Equal(100000L, meter.BytesPerSecond())

        ' Steady state: 10,000 bytes every 100 ms -> 100,000 B/s.
        meter.Reset()
        Assert.Equal(0L, meter.BytesPerSecond())
        For stepIdx As Integer = 1 To 50
            nowMs = CLng(stepIdx) * 100L
            meter.Record(10000)
        Next
        Assert.Equal(100000L, meter.BytesPerSecond())
        Assert.Equal(500000L, meter.TotalBytes)

        ' Silence longer than the 2 s window decays the measured rate back to 0.
        nowMs = 7100L
        Assert.Equal(0L, meter.BytesPerSecond())
    End Sub

    <Fact>
    Public Sub Controller_measures_upload_rate_from_relay_and_resets_on_stop()
        Dim harness As New FakeHarness() With {.Address = ""}
        Dim ports As LiveProducerPorts = harness.Ports()
        ports.ExchangeEndpointInfo = Function() Tuple.Create("relay.example:443", "sha256:" & New String("a"c, 64))
        Dim controller As New LiveBroadcastController(ports)
        Try
            Dim result As LiveStartResult = controller.Start(MicrophoneRequest("Rate check"))
            Assert.True(result.Ok, result.SeamReason)
            Assert.Equal(0L, controller.State.UploadBytesPerSecond)

            harness.NowMs = 0L
            controller.State.RecordUploadBytes(65536)
            harness.NowMs = 1000L
            Assert.Equal(65536L, controller.State.UploadBytesPerSecond)

            harness.NowMs = 3100L
            Assert.Equal(0L, controller.State.UploadBytesPerSecond)
        Finally
            controller.Stop()
        End Try
        Assert.Equal(0L, controller.State.UploadBytesPerSecond)
    End Sub

    <Fact>
    Public Sub Server_reports_streaming_bytes_and_excludes_404_responses()
        Dim hub As New LiveBroadcastHub(New LiveAudioJoinPolicy(), Function() 0L)
        Dim reported As Long = 0L
        Dim config As New LiveServerConfig With {
            .IcyName = "RateTest",
            .AudioHub = hub,
            .OnBytesSent = Sub(n) System.Threading.Interlocked.Add(reported, n)
        }
        Dim port As Integer = LiveTestPorts.FreePort()
        Dim server As New LiveBroadcastServer(IPAddress.Loopback, port, config)
        _servers.Add(server)
        Assert.Equal(LiveServerStartResult.Ok, server.Start())

        ' 404 request must not increment streaming upload bytes.
        Using missClient As New TcpClient()
            missClient.Connect(IPAddress.Loopback, port)
            Dim reqBytes As Byte() = Encoding.ASCII.GetBytes("GET /does-not-exist HTTP/1.1" & ControlChars.CrLf & "Host: localhost" & ControlChars.CrLf & ControlChars.CrLf)
            missClient.GetStream().Write(reqBytes, 0, reqBytes.Length)
            Dim respBuf(255) As Byte
            Dim nRead As Integer = missClient.GetStream().Read(respBuf, 0, respBuf.Length)
            Assert.True(nRead > 0)
        End Using
        Assert.Equal(0L, System.Threading.Interlocked.Read(reported))

        ' Streaming audio listener receives head + chunk and reports positive wire bytes.
        Using okClient As New TcpClient()
            okClient.ReceiveTimeout = 2000
            okClient.Connect(IPAddress.Loopback, port)
            Dim reqBytes As Byte() = Encoding.ASCII.GetBytes("GET /live-audio.aac HTTP/1.1" & ControlChars.CrLf & "Host: localhost" & ControlChars.CrLf & ControlChars.CrLf)
            okClient.GetStream().Write(reqBytes, 0, reqBytes.Length)
            Dim adts As Byte() = LiveAdtsBuilder.AdtsStream(44100, 1, 2, 30)
            Dim sw As System.Diagnostics.Stopwatch = System.Diagnostics.Stopwatch.StartNew()
            While server.ListenerCount = 0 AndAlso sw.ElapsedMilliseconds < 1500
                System.Threading.Thread.Sleep(10)
            End While
            hub.Append(adts)
            Dim buf(1023) As Byte
            Dim totalRead As Integer = 0
            While totalRead < adts.Length AndAlso sw.ElapsedMilliseconds < 1500
                Dim r As Integer = okClient.GetStream().Read(buf, 0, buf.Length)
                If r <= 0 Then Exit While
                totalRead += r
            End While
            Assert.True(System.Threading.Interlocked.Read(reported) >= adts.Length)
        End Using
    End Sub

End Class
#End If
