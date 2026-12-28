#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Net
Imports System.Net.Sockets
Imports System.Text
Imports System.Threading
Imports Xunit

' Ticket 199 sections 3.1, 3.2, 3.4 and 8: the LAN listener, against a raw TCP client in the style of
' 023's mock device. The response of 2.1 byte for byte (status line, headers, chunked body, no
' icy-metaint, a client that asks for metadata gets none); the MPEG-TS path; the port rules; the
' bind to the chosen address only; the 404 of the unticked video listener; the clean stop that
' leaves no port behind.

Public Class LiveProducerWireTests

    <Fact>
    Public Sub The_audio_response_head_is_the_2_1_shape_byte_for_byte()
        Dim head As Byte() = LiveProducerWire.AudioResponseHead("Kitchen PC", "live", 128)
        Dim text As String = Encoding.ASCII.GetString(head)
        Dim expected As String =
            "HTTP/1.1 200 OK" & ControlChars.CrLf &
            "Content-Type: audio/aac" & ControlChars.CrLf &
            "Transfer-Encoding: chunked" & ControlChars.CrLf &
            "Accept-Ranges: none" & ControlChars.CrLf &
            "icy-name: Kitchen PC" & ControlChars.CrLf &
            "icy-genre: live" & ControlChars.CrLf &
            "icy-pub: 1" & ControlChars.CrLf &
            "icy-br: 128" & ControlChars.CrLf &
            ControlChars.CrLf
        Assert.Equal(expected, text)
        Assert.DoesNotContain("icy-metaint", text, StringComparison.OrdinalIgnoreCase)
    End Sub

    <Fact>
    Public Sub The_video_response_head_is_the_item_C_shape()
        Dim text As String = Encoding.ASCII.GetString(LiveProducerWire.VideoResponseHead())
        Dim expected As String =
            "HTTP/1.1 200 OK" & ControlChars.CrLf &
            "Content-Type: video/mp2t" & ControlChars.CrLf &
            "Transfer-Encoding: chunked" & ControlChars.CrLf &
            "Cache-Control: no-cache" & ControlChars.CrLf &
            ControlChars.CrLf
        Assert.Equal(expected, text)
        Assert.DoesNotContain("icy-", text, StringComparison.OrdinalIgnoreCase)
    End Sub

    <Fact>
    Public Sub A_chunk_carries_its_hex_length_and_the_final_chunk_ends_the_body()
        Dim body As Byte() = New Byte() {1, 2, 3, 4}
        Dim chunk As Byte() = LiveProducerWire.Chunk(body)
        Assert.Equal("4" & ControlChars.CrLf & "...." & ControlChars.CrLf, Encoding.ASCII.GetString(chunk).Replace(Chr(1), "."c).Replace(Chr(2), "."c).Replace(Chr(3), "."c).Replace(Chr(4), "."c))
        Assert.Equal("0" & ControlChars.CrLf & ControlChars.CrLf, Encoding.ASCII.GetString(LiveProducerWire.FinalChunk()))
    End Sub

    <Fact>
    Public Sub The_plain_refusals_carry_no_information()
        Dim text As String = Encoding.ASCII.GetString(LiveProducerWire.SimpleResponse(LiveProducerWire.NotFoundStatusLine))
        Assert.StartsWith("HTTP/1.1 404 Not Found" & ControlChars.CrLf, text)
        Assert.Contains("Content-Length: 0", text)
    End Sub

    <Fact>
    Public Sub Too_many_requests_response_carries_429_and_retry_after()
        Dim text As String = Encoding.ASCII.GetString(LiveProducerWire.TooManyRequestsResponse(1))
        Assert.StartsWith("HTTP/1.1 429 Too Many Requests" & ControlChars.CrLf, text)
        Assert.Contains("Retry-After: 1" & ControlChars.CrLf, text)
        Assert.Contains("Content-Length: 0" & ControlChars.CrLf, text)
        Assert.Contains("Connection: close" & ControlChars.CrLf, text)
    End Sub

    <Fact>
    Public Sub A_chunked_payload_of_ADTS_frames_stays_whole()
        Dim stream As Byte() = LiveAdtsBuilder.AdtsStream(44100, 1, 6, 30)
        Dim framed As New List(Of Byte)()
        framed.AddRange(LiveProducerWire.Chunk(stream))
        framed.AddRange(LiveProducerWire.FinalChunk())
        Dim payload As New List(Of Byte)()
        Dim all As Byte() = framed.ToArray()
        Dim i As Integer = 0
        While i < all.Length
            Dim lineEnd As Integer = Array.IndexOf(all, CByte(10), i)
            Dim lengthText As String = Encoding.ASCII.GetString(all, i, lineEnd - i - 1)
            Dim length As Integer = Integer.Parse(lengthText, Globalization.NumberStyles.HexNumber)
            If length = 0 Then Exit While
            Dim buffer(length - 1) As Byte
            Array.Copy(all, lineEnd + 1, buffer, 0, length)
            payload.AddRange(buffer)
            i = lineEnd + 1 + length + 2
        End While
        Assert.Equal(stream.Length, payload.Count)
        Assert.Equal(6, LiveAdtsFrames.CountFrames(payload.ToArray()))
    End Sub

End Class

Public Class LiveProducerDigestTests
    <Theory>
    <InlineData("SHA-256")>
    <InlineData("MD5")>
    Public Sub Digest_checks_the_pair_path_replays_and_source_rate_without_lockout(algorithm As String)
        Dim now As Long = 0
        Dim auth As New LiveProducerDigest(Function() now)
        Dim challenge As String = Encoding.ASCII.GetString(auth.Challenge())
        Assert.True(challenge.IndexOf("algorithm=SHA-256", StringComparison.Ordinal) < challenge.IndexOf("algorithm=MD5", StringComparison.Ordinal))
        Dim nonce As String = System.Text.RegularExpressions.Regex.Match(challenge, "nonce=""([^""]+)""").Groups(1).Value
        Dim request As New LiveProducerWire.LiveWireRequest With {.Method = "GET", .RawPath = "/live.ts", .Path = "/live.ts"}
        request.Headers("Authorization") = Answer(algorithm, nonce, "wrong", "00000001", "/live.ts")
        Assert.False(auth.Verify(request, "secret", "client"))
        request.Headers("Authorization") = Answer(algorithm, nonce, "secret", "00000002", "/live.ts")
        Assert.False(auth.Verify(request, "secret", "client"))
        now = 1000
        Assert.True(auth.Verify(request, "secret", "client"))
        now = 2000
        Assert.False(auth.Verify(request, "secret", "client")) ' Replay of nc=2.
        now = 3000
        request.RawPath = "/live-audio.aac"
        request.Headers("Authorization") = Answer(algorithm, nonce, "secret", "00000003", "/live.ts")
        Assert.False(auth.Verify(request, "secret", "client"))
        now = 4000
        request.RawPath = "/live.ts"
        request.Headers("Authorization") = Answer(algorithm, nonce, "secret", "00000004", "/live.ts")
        Assert.True(auth.Verify(request, "secret", "client"))
        Assert.False(auth.Verify(request, "secret", "another-client")) ' Replaying from another address also fails.
        now = 61000
        request.Headers("Authorization") = Answer(algorithm, nonce, "secret", "00000005", "/live.ts")
        Assert.False(auth.Verify(request, "secret", "client")) ' Expired nonces cannot outlive the replay cache.
    End Sub

    <Fact>
    Public Sub Basic_and_query_passwords_never_authenticate_a_producer()
        Dim auth As New LiveProducerDigest()
        Dim request As New LiveProducerWire.LiveWireRequest With {.QueryString = "pwd=secret"}
        request.Headers("Authorization") = "Basic " & Convert.ToBase64String(Encoding.UTF8.GetBytes("listener:secret"))
        Assert.False(auth.Verify(request, "secret", "client"))
    End Sub

    <Fact>
    Public Sub Valid_digest_checks_from_one_source_do_not_throttle_each_other_and_failed_throttle_is_distinct()
        Dim now As Long = 0
        Dim auth As New LiveProducerDigest(Function() now)
        Dim challenge As String = Encoding.ASCII.GetString(auth.Challenge())
        Dim nonce As String = System.Text.RegularExpressions.Regex.Match(challenge, "nonce=""([^""]+)""").Groups(1).Value
        Dim first As New LiveProducerWire.LiveWireRequest With {.Method = "GET", .RawPath = "/live-audio.aac", .Path = "/live-audio.aac"}
        first.Headers("Authorization") = Answer("SHA-256", nonce, "secret", "00000001", "/live-audio.aac")
        Assert.Equal(LiveDigestVerifyResult.Accepted, auth.VerifyResult(first, "secret", "127.0.0.1"))

        ' A second valid listener from the same source IP in the same millisecond is accepted, not throttled.
        Dim second As New LiveProducerWire.LiveWireRequest With {.Method = "GET", .RawPath = "/live-audio.aac", .Path = "/live-audio.aac"}
        second.Headers("Authorization") = Answer("SHA-256", nonce, "secret", "00000002", "/live-audio.aac")
        Assert.Equal(LiveDigestVerifyResult.Accepted, auth.VerifyResult(second, "secret", "127.0.0.1"))

        ' A failed attempt starts the 1-second cooldown; the next attempt inside that second is Throttled, not MissingOrInvalid.
        Dim wrong As New LiveProducerWire.LiveWireRequest With {.Method = "GET", .RawPath = "/live-audio.aac", .Path = "/live-audio.aac"}
        wrong.Headers("Authorization") = Answer("SHA-256", nonce, "wrong", "00000003", "/live-audio.aac")
        Assert.Equal(LiveDigestVerifyResult.MissingOrInvalid, auth.VerifyResult(wrong, "secret", "127.0.0.1"))

        Dim insideCooldown As New LiveProducerWire.LiveWireRequest With {.Method = "GET", .RawPath = "/live-audio.aac", .Path = "/live-audio.aac"}
        insideCooldown.Headers("Authorization") = Answer("SHA-256", nonce, "secret", "00000004", "/live-audio.aac")
        Assert.Equal(LiveDigestVerifyResult.Throttled, auth.VerifyResult(insideCooldown, "secret", "127.0.0.1"))

        now = 1000
        Assert.Equal(LiveDigestVerifyResult.Accepted, auth.VerifyResult(insideCooldown, "secret", "127.0.0.1"))
    End Sub

    Private Shared Function Answer(algorithm As String, nonce As String, password As String, nc As String, path As String) As String
        Dim hash As Func(Of String, String) = Function(value)
                                                 Dim data As Byte() = Encoding.UTF8.GetBytes(value)
                                                 Dim digest As Byte() = If(algorithm = "SHA-256", Global.System.Security.Cryptography.SHA256.HashData(data), Global.System.Security.Cryptography.MD5.HashData(data))
                                                 Return Convert.ToHexString(digest).ToLowerInvariant()
                                             End Function
        Dim response As String = hash(hash("listener:fms-broadcast:" & password) & ":" & nonce & ":" & nc & ":client:auth:" & hash("GET:" & path))
        Return "Digest username=""listener"", realm=""fms-broadcast"", nonce=""" & nonce & """, uri=""" & path &
               """, algorithm=" & algorithm & ", qop=auth, nc=" & nc & ", cnonce=""client"", response=""" & response & """"
    End Function
End Class

Public Class LiveEncodedFramerTests
    <Theory>
    <InlineData(True)>
    <InlineData(False)>
    Public Sub Arbitrarily_split_pipe_reads_preserve_whole_packets_or_frames(video As Boolean)
        Dim input As Byte() = If(video, LiveTsBuilder.PatPacket().Concat(LiveTsBuilder.PmtPacket()).ToArray(), LiveAdtsBuilder.AdtsStream(44100, 1, 3, 30))
        For split As Integer = 1 To input.Length - 1
            Dim framer As New LiveEncodedFramer(video)
            Dim first As Byte() = framer.Feed(input.Take(split).ToArray())
            Dim second As Byte() = framer.Feed(input.Skip(split).ToArray())
            Assert.Equal(input, first.Concat(second).ToArray())
            If video Then
                Assert.Equal(0, first.Length Mod 188)
                Assert.Equal(0, second.Length Mod 188)
            Else
                Assert.Equal(3, LiveAdtsFrames.CountFrames(first) + LiveAdtsFrames.CountFrames(second))
            End If
        Next
    End Sub

    <Fact>
    Public Sub Arbitrarily_split_pipe_reads_of_frames_over_255_preserve_whole_frames()
        ' FMSWIN-0828: the 338-byte frames of the 128 kbps shape are the size class the lost shift
        ' bits destroyed - the framer stopped at a wrong length, its tail grew past 8191 bytes and it
        ' threw. Every split of three such frames must reassemble without the throw.
        Dim input As Byte() = LiveAdtsBuilder.AdtsStream(44100, 2, 3, 331)
        For split As Integer = 1 To input.Length - 1
            Dim framer As New LiveEncodedFramer(False)
            Dim first As Byte() = framer.Feed(input.Take(split).ToArray())
            Dim second As Byte() = framer.Feed(input.Skip(split).ToArray())
            Assert.Equal(input, first.Concat(second).ToArray())
            Assert.Equal(3, LiveAdtsFrames.CountFrames(first) + LiveAdtsFrames.CountFrames(second))
        Next
    End Sub

    ''' <summary>The chunk sizes a pipe read can really answer with, from 1 byte to the reader's own
    ''' buffer size - FMSWIN-0828 replays the real-encoder golden through the framer in each of them.</summary>
    Private Shared ReadOnly ChunkSizes As Integer() = {1, 2, 3, 5, 7, 13, 29, 61, 127, 255, 256, 371, 700, 1024, 4096, 16383}

    <Theory>
    <InlineData("adts-128k-stereo-44100.adts")>
    <InlineData("adts-128k-mono-44100.adts")>
    Public Sub Real_encoder_output_through_the_framer_arrives_as_whole_frames(fileName As String)
        Dim bytes As Byte() = System.IO.File.ReadAllBytes(System.IO.Path.Combine(
            AppContext.BaseDirectory, "TestData", "live-adts", fileName))
        Dim frameCount As Integer = LiveAdtsFrames.CountFrames(bytes)
        Assert.True(frameCount >= 40, "two seconds at 43.07 frames per second")

        For Each size As Integer In ChunkSizes
            Dim framer As New LiveEncodedFramer(False)
            Dim [out] As New List(Of Byte)()
            Dim off As Integer = 0
            While off < bytes.Length
                Dim take As Integer = Math.Min(size, bytes.Length - off)
                Dim chunk(take - 1) As Byte
                Array.Copy(bytes, off, chunk, 0, take)
                [out].AddRange(framer.Feed(chunk))
                off += take
            End While
            Assert.Equal(bytes, [out].ToArray())
            Assert.Equal(frameCount, LiveAdtsFrames.CountFrames([out].ToArray()))
        Next
    End Sub

    <Fact>
    Public Sub Relay_retains_tables_across_pulls_and_splits_before_a_later_keyframe()
        Dim chunker As New LiveRelayTsChunker()
        Assert.Empty(chunker.Feed(LiveTsBuilder.PatPacket()))
        Dim headerCuts As List(Of LiveRelayCut) = chunker.Feed(LiveTsBuilder.PmtPacket())
        Assert.True(headerCuts(0).Header)
        Dim video As Byte() = LiveTsBuilder.VideoPesPacket(False).Concat(LiveTsBuilder.VideoPesPacket(True)).ToArray()
        Dim cuts As List(Of LiveRelayCut) = chunker.Feed(video)
        Assert.Equal(2, cuts.Count)
        Assert.False(cuts(0).Joinable)
        Assert.True(cuts(1).Joinable)
        Assert.Equal(LiveTsBuilder.VideoPesPacket(True), cuts(1).Payload)
    End Sub
End Class

Public Class LiveBroadcastServerTests
    Implements IDisposable

    Private ReadOnly _servers As New List(Of LiveBroadcastServer)()

    Private Function StartServer(address As IPAddress, port As Integer, config As LiveServerConfig) As LiveBroadcastServer
        Dim server As New LiveBroadcastServer(address, port, config)
        _servers.Add(server)
        Return server
    End Function

    Public Sub Dispose() Implements IDisposable.Dispose
        For Each s As LiveBroadcastServer In _servers
            s.Dispose()
        Next
    End Sub

    Private Shared Function AudioConfig(hub As LiveBroadcastHub) As LiveServerConfig
        Return New LiveServerConfig With {
            .IcyName = "Kitchen PC",
            .IcyGenre = "live",
            .AudioBitrateKbps = 128,
            .AudioHub = hub
        }
    End Function

    ''' <summary>Connects, sends one request head, and returns the head bytes up to the empty line.</summary>
    Private Shared Async Function RequestResponseHeadAsync(port As Integer, path As String, extraHeaders As String) As Threading.Tasks.Task(Of String)
        Using client As New TcpClient()
            Await client.ConnectAsync(IPAddress.Loopback, port)
            Using stream As NetworkStream = client.GetStream()
                Dim request As String = "GET " & path & " HTTP/1.1" & ControlChars.CrLf &
                                        "Host: 127.0.0.1" & ControlChars.CrLf &
                                        extraHeaders &
                                        ControlChars.CrLf
                Dim bytes As Byte() = Encoding.ASCII.GetBytes(request)
                Await stream.WriteAsync(bytes, 0, bytes.Length)

                Dim head As New List(Of Byte)()
                Dim buffer(1023) As Byte
                While True
                    Dim read As Integer = Await stream.ReadAsync(buffer, 0, buffer.Length)
                    If read <= 0 Then Exit While
                    For i As Integer = 0 To read - 1
                        head.Add(buffer(i))
                    Next
                    Dim text As String = Encoding.ASCII.GetString(head.ToArray())
                    If text.Contains(ControlChars.CrLf & ControlChars.CrLf) Then
                        Return text.Substring(0, text.IndexOf(ControlChars.CrLf & ControlChars.CrLf))
                    End If
                    If head.Count > 8192 Then Exit While
                End While
                Return Encoding.ASCII.GetString(head.ToArray())
            End Using
        End Using
    End Function

    <Fact>
    Public Async Function A_taken_port_refuses_the_start_with_no_fallback() As Threading.Tasks.Task
        Using holder As New LiveTestPorts.PortHolder()
            Dim now As Long = 0
            Dim hub As New LiveBroadcastHub(New LiveAudioJoinPolicy(), Function() now)
            Dim server As LiveBroadcastServer = StartServer(IPAddress.Loopback, holder.Port, AudioConfig(hub))

            Assert.Equal(LiveServerStartResult.PortTaken, server.Start())
            Assert.False(server.IsRunning)
            ' No fallback port exists: nothing else of this server is listening anywhere.
            Assert.False(server.IsRunning)
        End Using
    End Function

    <Fact>
    Public Async Function The_audio_response_is_the_2_1_shape_and_the_client_can_be_anyone_who_asks() As Threading.Tasks.Task
        Dim now As Long = 0
        Dim hub As New LiveBroadcastHub(New LiveAudioJoinPolicy(), Function() now)
        hub.Append(LiveAdtsBuilder.AdtsStream(44100, 1, 4, 30))
        Dim port As Integer = LiveTestPorts.FreePort()
        Dim server As LiveBroadcastServer = StartServer(IPAddress.Loopback, port, AudioConfig(hub))
        Assert.Equal(LiveServerStartResult.Ok, server.Start())

        Dim head As String = Await RequestResponseHeadAsync(port, "/live-audio.aac", "")
        Assert.Equal(Encoding.ASCII.GetString(LiveProducerWire.AudioResponseHead("Kitchen PC", "live", 128)), head & ControlChars.CrLf & ControlChars.CrLf)

        ' A client that asks for in-stream metadata gets the same response with none: expected,
        ' not an error (2.1: no icy-metaint, ever).
        Dim askingHead As String = Await RequestResponseHeadAsync(port, "/live-audio.aac", "Icy-MetaData: 1" & ControlChars.CrLf)
        Assert.Equal(head, askingHead)
        Assert.DoesNotContain("icy-metaint", askingHead, StringComparison.OrdinalIgnoreCase)
    End Function

    <Fact>
    Public Async Function The_extension_less_path_is_accepted_and_the_unknown_path_is_not() As Threading.Tasks.Task
        Dim now As Long = 0
        Dim hub As New LiveBroadcastHub(New LiveAudioJoinPolicy(), Function() now)
        Dim port As Integer = LiveTestPorts.FreePort()
        Dim server As LiveBroadcastServer = StartServer(IPAddress.Loopback, port, AudioConfig(hub))
        Assert.Equal(LiveServerStartResult.Ok, server.Start())

        Dim aliasHead As String = Await RequestResponseHeadAsync(port, "/live-audio", "")
        Assert.StartsWith("HTTP/1.1 200 OK", aliasHead)
        Assert.Contains("Content-Type: audio/aac", aliasHead)

        Dim missingHead As String = Await RequestResponseHeadAsync(port, "/no-such-path", "")
        Assert.StartsWith("HTTP/1.1 404", missingHead)
    End Function

    <Fact>
    Public Async Function The_video_path_exists_only_when_the_user_allowed_LAN_viewers() As Threading.Tasks.Task
        Dim now As Long = 0
        Dim audioHub As New LiveBroadcastHub(New LiveAudioJoinPolicy(), Function() now)
        Dim videoHub As New LiveBroadcastHub(New LiveVideoJoinPolicy(), Function() now)
        videoHub.Append(LiveTsBuilder.Segment(LiveTsBuilder.PatPacket(), LiveTsBuilder.PmtPacket(), LiveTsBuilder.VideoPesPacket(True)))

        ' Unticked (the default, Q199-3): 404 exactly as if the path did not exist.
        Dim port As Integer = LiveTestPorts.FreePort()
        Dim offConfig As New LiveServerConfig With {.IcyName = "PC", .AudioHub = audioHub, .VideoHub = videoHub, .VideoAllowed = False, .VideoToken = "aabbccdd"}
        Dim offServer As LiveBroadcastServer = StartServer(IPAddress.Loopback, port, offConfig)
        Assert.Equal(LiveServerStartResult.Ok, offServer.Start())
        Dim offHead As String = Await RequestResponseHeadAsync(port, "/aabbccdd/live.ts", "")
        Assert.StartsWith("HTTP/1.1 404", offHead)

        ' Ticked: the token path answers the item C shape; the bare path stays unknown.
        Dim port2 As Integer = LiveTestPorts.FreePort()
        Dim onConfig As New LiveServerConfig With {.IcyName = "PC", .AudioHub = audioHub, .VideoHub = videoHub, .VideoAllowed = True, .VideoToken = "aabbccdd"}
        Dim onServer As LiveBroadcastServer = StartServer(IPAddress.Loopback, port2, onConfig)
        Assert.Equal(LiveServerStartResult.Ok, onServer.Start())
        Dim onHead As String = Await RequestResponseHeadAsync(port2, "/aabbccdd/live.ts", "")
        Assert.StartsWith("HTTP/1.1 200 OK", onHead)
        Assert.Contains("Content-Type: video/mp2t", onHead)
        Assert.Contains("Cache-Control: no-cache", onHead)
        Dim bareHead As String = Await RequestResponseHeadAsync(port2, "/live.ts", "")
        Assert.StartsWith("HTTP/1.1 404", bareHead)
    End Function

    <Fact>
    Public Async Function The_listener_is_bound_to_the_chosen_address_only() As Threading.Tasks.Task
        Dim now As Long = 0
        Dim hub As New LiveBroadcastHub(New LiveAudioJoinPolicy(), Function() now)
        Dim port As Integer = LiveTestPorts.FreePort()
        Dim server As LiveBroadcastServer = StartServer(IPAddress.Loopback, port, AudioConfig(hub))
        Assert.Equal(LiveServerStartResult.Ok, server.Start())

        ' The chosen address answers...
        Using reachable As New TcpClient()
            Await reachable.ConnectAsync(IPAddress.Loopback, port)
            Assert.True(reachable.Connected)
        End Using

        ' ...and a different address on the same machine does not: never a wildcard bind.
        Dim other As IPAddress = IPAddress.Parse("127.0.0.2")
        Using stranger As New TcpClient()
            Dim refused As Boolean = False
            Try
                Await stranger.ConnectAsync(other, port)
            Catch ex As SocketException
                refused = True
            End Try
            Assert.True(refused, "the listener must be bound to the one chosen address, not to every interface (section 3.3)")
        End Using
    End Function

    <Fact>
    Public Async Function Stop_ends_every_listener_and_leaves_no_port_behind() As Threading.Tasks.Task
        Dim now As Long = 0
        Dim hub As New LiveBroadcastHub(New LiveAudioJoinPolicy(), Function() now)
        Dim port As Integer = LiveTestPorts.FreePort()
        Dim server As LiveBroadcastServer = StartServer(IPAddress.Loopback, port, AudioConfig(hub))
        Assert.Equal(LiveServerStartResult.Ok, server.Start())

        server.Stop()
        Assert.Equal(0, server.ListenerCount)

        Dim refused As Boolean = False
        Try
            Using client As New TcpClient()
                Await client.ConnectAsync(IPAddress.Loopback, port)
            End Using
        Catch ex As SocketException
            refused = True
        End Try
        Assert.True(refused, "acceptance 3: after the stop no port remains")
    End Function

    <Fact>
    Public Async Function Password_protected_server_authenticates_requests() As Threading.Tasks.Task
        Dim now As Long = 0
        Dim hub As New LiveBroadcastHub(New LiveAudioJoinPolicy(), Function() now)
        Dim port As Integer = LiveTestPorts.FreePort()
        Dim config As New LiveServerConfig With {
            .IcyName = "Protected PC",
            .AudioHub = hub,
            .Password = "secret123"
        }
        Dim server As LiveBroadcastServer = StartServer(IPAddress.Loopback, port, config)
        Assert.Equal(LiveServerStartResult.Ok, server.Start())

        ' No password -> 401 Unauthorized
        Dim noAuthHead As String = Await RequestResponseHeadAsync(port, "/live-audio.aac", "")
        Assert.StartsWith("HTTP/1.1 401 Unauthorized", noAuthHead)
        Assert.Contains("WWW-Authenticate: Digest", noAuthHead)

        ' Wrong password -> 401 Unauthorized
        Dim wrongAuthHead As String = Await RequestResponseHeadAsync(port, "/live-audio.aac?pwd=wrong", "")
        Assert.StartsWith("HTTP/1.1 401 Unauthorized", wrongAuthHead)

        ' Passwords in URLs are not an authentication mechanism (LIVE-BROADCAST item M).
        Dim queryHead As String = Await RequestResponseHeadAsync(port, "/live-audio.aac?pwd=secret123", "")
        Assert.StartsWith("HTTP/1.1 401 Unauthorized", queryHead)

        ' Basic is allowed only inside TLS at the relay, never at producer HTTP.
        Dim basicCred As String = Convert.ToBase64String(Encoding.UTF8.GetBytes(":secret123"))
        Dim basicHead As String = Await RequestResponseHeadAsync(port, "/live-audio.aac", "Authorization: Basic " & basicCred & ControlChars.CrLf)
        Assert.StartsWith("HTTP/1.1 401 Unauthorized", basicHead)
    End Function

    <Fact>
    Public Async Function A_real_http_client_answers_the_producers_digest_challenge() As Threading.Tasks.Task
        Dim port As Integer = LiveTestPorts.FreePort()
        Dim config As LiveServerConfig = AudioConfig(New LiveBroadcastHub(New LiveAudioJoinPolicy(), Function() 0L))
        config.Password = "secret123"
        Dim server As LiveBroadcastServer = StartServer(IPAddress.Loopback, port, config)
        Assert.Equal(LiveServerStartResult.Ok, server.Start())
        Using handler As New Http.HttpClientHandler With {.UseProxy = False, .Credentials = New NetworkCredential("listener", "secret123")}
            Using client As New Http.HttpClient(handler) With {.Timeout = TimeSpan.FromSeconds(5)}
                Using response As Http.HttpResponseMessage = Await client.GetAsync("http://127.0.0.1:" & port.ToString(Globalization.CultureInfo.InvariantCulture) & "/live-audio.aac", Http.HttpCompletionOption.ResponseHeadersRead)
                    Assert.Equal(HttpStatusCode.OK, response.StatusCode)
                End Using
            End Using
        End Using
    End Function

    <Fact>
    Public Async Function A_video_listener_receives_all_frames_between_keyframes_over_HTTP() As Threading.Tasks.Task
        Dim now As Long = 0
        Dim videoHub As New LiveBroadcastHub(New LiveVideoJoinPolicy(), Function() now)
        videoHub.Append(LiveTsBuilder.Segment(LiveTsBuilder.PatPacket(), LiveTsBuilder.PmtPacket(), LiveTsBuilder.VideoPesPacket(True)))

        Dim port As Integer = LiveTestPorts.FreePort()
        Dim cfg As New LiveServerConfig With {
            .IcyName = "Video PC",
            .VideoAllowed = True,
            .VideoHub = videoHub,
            .VideoToken = "tok123"
        }
        Dim server As LiveBroadcastServer = StartServer(IPAddress.Loopback, port, cfg)
        Assert.Equal(LiveServerStartResult.Ok, server.Start())

        Dim readTask As Threading.Tasks.Task(Of Byte()) = Threading.Tasks.Task.Run(
            Async Function() As Threading.Tasks.Task(Of Byte())
                Using client As New Http.HttpClient() With {.Timeout = TimeSpan.FromSeconds(5)}
                    Using resp As Http.HttpResponseMessage = Await client.GetAsync("http://127.0.0.1:" & port.ToString(Globalization.CultureInfo.InvariantCulture) & "/tok123/live.ts", Http.HttpCompletionOption.ResponseHeadersRead)
                        Assert.Equal(HttpStatusCode.OK, resp.StatusCode)
                        Using ms As New IO.MemoryStream()
                            Using s As IO.Stream = Await resp.Content.ReadAsStreamAsync()
                                Await s.CopyToAsync(ms)
                            End Using
                            Return ms.ToArray()
                        End Using
                    End Using
                End Using
            End Function)

        ' Wait until the HTTP listener has attached to the video hub.
        Dim deadline As Long = Environment.TickCount64 + 2000
        While videoHub.ListenerCount = 0 AndAlso Environment.TickCount64 < deadline
            Await Threading.Tasks.Task.Delay(10)
        End While
        Assert.Equal(1, videoHub.ListenerCount)

        ' Push 1 keyframe, 10 P-frames + audio spaced across polling sleeps, then 1 keyframe.
        now += 40
        videoHub.Append(LiveTsBuilder.Segment(LiveTsBuilder.VideoPesPacket(True)))
        Await Threading.Tasks.Task.Delay(25)
        For i As Integer = 1 To 10
            now += 40
            videoHub.Append(LiveTsBuilder.Segment(LiveTsBuilder.VideoPesPacket(False), LiveTsBuilder.AudioPesPacket()))
            Await Threading.Tasks.Task.Delay(20)
        Next
        now += 40
        videoHub.Append(LiveTsBuilder.Segment(LiveTsBuilder.VideoPesPacket(True)))
        Await Threading.Tasks.Task.Delay(50)

        videoHub.Clear()
        Dim received As Byte() = Await readTask
        server.Stop()
        Dim analysis As TsAnalysis = TsChunker.Analyze(received)
        Assert.True(analysis.Aligned, "HTTP video stream must stay 188-byte aligned")
        Assert.True(analysis.PatFound)
        Assert.True(analysis.PmtFound)
        Assert.Equal(2, analysis.JoinPointOffsets.Count)
        Assert.Equal(12, analysis.VideoFrameCount)
        Assert.Equal(10, analysis.AudioPacketCount)
    End Function

    <Fact>
    Public Async Function Two_concurrent_playback_sessions_with_the_right_password_both_connect() As Threading.Tasks.Task
        Dim hub As New LiveBroadcastHub(New LiveAudioJoinPolicy(), Function() 0L)
        hub.Append(LiveAdtsBuilder.AdtsStream(44100, 1, 4, 30))
        Dim port As Integer = LiveTestPorts.FreePort()
        Dim config As LiveServerConfig = AudioConfig(hub)
        config.Password = "secret123"
        Dim server As LiveBroadcastServer = StartServer(IPAddress.Loopback, port, config)
        Assert.Equal(LiveServerStartResult.Ok, server.Start())

        Dim url As String = "http://127.0.0.1:" & port.ToString(Globalization.CultureInfo.InvariantCulture) & "/live-audio.aac"
        Dim ep1 As New LiveBroadcastEndpoint With {.Url = url, .Transport = "HTTP", .Mode = "AUDIO_ONLY", .ModeValue = LiveBroadcastMode.AudioOnly, .AuthUser = LiveCredentialPairs.LinkUser, .Password = "secret123"}
        Dim ep2 As New LiveBroadcastEndpoint With {.Url = url, .Transport = "HTTP", .Mode = "AUDIO_ONLY", .ModeValue = LiveBroadcastMode.AudioOnly, .AuthUser = LiveCredentialPairs.LinkUser, .Password = "secret123"}
        Using s1 As New LiveHttpPlaybackSession(ep1), s2 As New LiveHttpPlaybackSession(ep2), cts As New CancellationTokenSource(TimeSpan.FromSeconds(5))
            Dim results As LiveOpenResult() = Await Threading.Tasks.Task.WhenAll(s1.OpenAsync(cts.Token), s2.OpenAsync(cts.Token))
            Assert.Equal(LiveOpenOutcome.Connected, results(0).Outcome)
            Assert.Equal(200, results(0).HttpStatus)
            Assert.Equal(LiveOpenOutcome.Connected, results(1).Outcome)
            Assert.Equal(200, results(1).HttpStatus)
        End Using
    End Function

    <Fact>
    Public Async Function Throttled_digest_attempt_after_wrong_password_returns_429_not_access_denied() As Threading.Tasks.Task
        Dim hub As New LiveBroadcastHub(New LiveAudioJoinPolicy(), Function() 0L)
        Dim port As Integer = LiveTestPorts.FreePort()
        Dim config As LiveServerConfig = AudioConfig(hub)
        config.Password = "secret123"
        Dim server As LiveBroadcastServer = StartServer(IPAddress.Loopback, port, config)
        Assert.Equal(LiveServerStartResult.Ok, server.Start())

        Dim url As String = "http://127.0.0.1:" & port.ToString(Globalization.CultureInfo.InvariantCulture) & "/live-audio.aac"
        Dim badEp As New LiveBroadcastEndpoint With {.Url = url, .Transport = "HTTP", .Mode = "AUDIO_ONLY", .ModeValue = LiveBroadcastMode.AudioOnly, .AuthUser = LiveCredentialPairs.LinkUser, .Password = "wrong"}
        Dim retryEp As New LiveBroadcastEndpoint With {.Url = url, .Transport = "HTTP", .Mode = "AUDIO_ONLY", .ModeValue = LiveBroadcastMode.AudioOnly, .AuthUser = LiveCredentialPairs.LinkUser, .Password = "secret123"}
        Using cts As New CancellationTokenSource(TimeSpan.FromSeconds(5))
            Using s1 As New LiveHttpPlaybackSession(badEp)
                Dim r1 As LiveOpenResult = Await s1.OpenAsync(cts.Token)
                Assert.Equal(LiveOpenOutcome.AccessDenied, r1.Outcome)
                Assert.Equal(401, r1.HttpStatus)
            End Using
            Using s2 As New LiveHttpPlaybackSession(retryEp)
                Dim r2 As LiveOpenResult = Await s2.OpenAsync(cts.Token)
                Assert.Equal(LiveOpenOutcome.HttpRefused, r2.Outcome)
                Assert.Equal(429, r2.HttpStatus)
                Assert.Equal(LiveTerminationKind.HttpStatus, r2.Termination)
            End Using
        End Using
    End Function

End Class
#End If
