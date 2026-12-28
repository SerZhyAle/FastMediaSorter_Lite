#If NETFRAMEWORK Then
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
''' FMSWIN-1358: verifies the packed Sza.ExchangeKit.Core net48 asset directly in Lite.Tests on .NET Framework 4.8:
''' DEVICE-EXCHANGE vector and transcript replay, dormancy, 0.10.0 stored-data compatibility with real DPAPI round-trip,
''' and zero WinForms/WPF/ZXing/outer-kit dependencies in the Core assembly.
''' </summary>
Public NotInheritable Class ExchangeCoreNet48Tests

    Private Const PcDeviceId As String = "cvICdUgbsDuahhItEKwSOg"
    Private Const PcKem As String = "BBtRMhTSFYyC-QkkcCYx2PI2QBoDtcfaCsDYvmc6bdV3gSAvtDd5_p1Z8XZvF6-pQsdAOmVpSqpICM2m0Cf-RmE"
    Private Const PcCheckCode As String = "2837 2276 0817"
    Private Const PhoneDeviceId As String = "AKk0ezqEzqIl49NMi8S2bg"
    Private Const PhoneKem As String = "BBy6lkYepXrgvojy5gcuiibfLVbnhNaphGTXRI0hhtI9xSYNraaFPrnG1U5EK38tMeVoLP0jq3JxoabJnPFndJo"
    Private Const TabletDeviceId As String = "C20Vfo8GTwPCaJScr6UgGQ"
    Private Const TabletKem As String = "BCDGKmv3xM75_tGAMGto-qow3O6mtinTSaWdj4nQf5ejOACT4av0jTN3gdgMcQlcPhOYy6OBwFs1LqI_1q9rHfk"
    Private Const RemovedDeviceId As String = "7mcPz3ssh_n8B6a0ZGvDbA"
    Private Const CircleId As String = "24Ns3GBEVMb94CSQCJMrog"
    Private Const PinFingerprint As String = "SHA256:Ul2rC03A44auS8B7ibLjJaAApHooIx/4R+SSgDTXUtY"
    Private Const KeyPinFingerprint As String = "SHA256:++++////NA+xR01JbXXB5CJm2pgMG7SRVTB8msjcGFw"
    Private Const SampleToken As String = "TTTTTTTTTTTTTTTTTTTTTTTTTTTTTTTTTTTTTTTTTTA"

    Private NotInheritable Class MemorySettings
        Implements IExchangeSettingsPort

        Public ReadOnly Values As New Dictionary(Of String, String)(StringComparer.Ordinal)
        Public Writes As Integer

        Public Function GetValue(name As String) As String Implements IExchangeSettingsPort.GetValue
            Dim value As String = Nothing
            Return If(Values.TryGetValue(name, value), value, "")
        End Function

        Public Sub SetValue(name As String, value As String) Implements IExchangeSettingsPort.SetValue
            Writes += 1
            Values(name) = value
        End Sub

        Public Sub DeleteValue(name As String) Implements IExchangeSettingsPort.DeleteValue
            Writes += 1
            Values.Remove(name)
        End Sub
    End Class

    Private NotInheritable Class PassthroughCipher
        Implements IExchangeSecretCipher

        Public Function Protect(plain As Byte()) As Byte() Implements IExchangeSecretCipher.Protect
            Return CType(plain.Clone(), Byte())
        End Function

        Public Function Unprotect(blob As Byte()) As Byte() Implements IExchangeSecretCipher.Unprotect
            Return CType(blob.Clone(), Byte())
        End Function
    End Class

    Private NotInheritable Class RejectTransport
        Implements IExchangeTransport

        Public Attempts As Integer

        Public Function ConnectAsync(host As String, port As Integer, pin As String, ct As CancellationToken) As Task(Of ExchangeTlsConnection) Implements IExchangeTransport.ConnectAsync
            Interlocked.Increment(Attempts)
            Throw New InvalidOperationException("An unconfigured net48 surface attempted a connection.")
        End Function
    End Class

    Private Shared Function RepoRoot() As String
        Dim dir As String = AppContext.BaseDirectory
        While Not String.IsNullOrEmpty(dir)
            If File.Exists(Path.Combine(dir, "FastMediaSorter.sln")) Then Return dir
            dir = Path.GetDirectoryName(dir)
        End While
        Return ""
    End Function

    Private Shared Function FixturesRoot() As String
        Return Path.Combine(AppContext.BaseDirectory, "TestData", "exchangekit-compat-fixtures")
    End Function

    Private Shared Function ReadFixtureBytes(releaseFolder As String, fileName As String) As Byte()
        Dim fullPath As String = Path.Combine(FixturesRoot(), releaseFolder, fileName)
        Assert.True(File.Exists(fullPath), "Missing committed compat fixture: " & fullPath)
        Return File.ReadAllBytes(fullPath)
    End Function

    Private Shared Function ReadFixtureText(releaseFolder As String, fileName As String) As String
        Return Encoding.UTF8.GetString(ReadFixtureBytes(releaseFolder, fileName))
    End Function

    Private Shared Function HexOf(bytes As Byte()) As String
        Return ExchangeCompat.ToHexString(bytes).ToLowerInvariant()
    End Function

    Private Shared Function NewTempDir(prefix As String) As String
        Return Path.Combine(Path.GetTempPath(), prefix & Guid.NewGuid().ToString("N"))
    End Function

    <Fact>
    Public Async Function Every_canonical_vector_round_trips_byte_for_byte_on_net48() As Task
        Dim root As String = RepoRoot()
        Assert.False(String.IsNullOrEmpty(root), "Could not locate repository root")
        Dim vectorsPath As String = Path.Combine(root, "exchange-server", "internal", "wire", "testdata", "vectors.json")
        Assert.True(File.Exists(vectorsPath), "Missing canonical vectors: " & vectorsPath)

        Dim count As Integer = 0
        Using doc As JsonDocument = JsonDocument.Parse(File.ReadAllText(vectorsPath, New UTF8Encoding(False)))
            For Each item As JsonElement In doc.RootElement.EnumerateArray()
                Dim name As String = item.GetProperty("name").GetString()
                Dim jsonText As String = item.GetProperty("json").GetString()
                Dim expectedHex As String = item.GetProperty("hex").GetString().ToLowerInvariant()
                Dim body As Byte() = Encoding.UTF8.GetBytes(jsonText)

                Dim env As ExchangeEnvelope = ExchangeEnvelopeCodec.Decode(body)
                Assert.True(env.IsKnown, name & ": unknown envelope type")
                Assert.True(body.SequenceEqual(ExchangeEnvelopeCodec.Encode(env)), name & ": body differs on net48")

                Dim frame As Byte() = ExchangeFrameWriter.BuildFrame(env, ExchangeWire.MaxFrameAuthenticated)
                Assert.Equal(expectedHex, HexOf(frame))

                Dim reader As New ExchangeFrameReader(New MemoryStream(ExchangeCompat.FromHexString(expectedHex)))
                reader.MarkAuthenticated()
                Dim decodedBody As Byte() = Await reader.ReadBodyAsync(CancellationToken.None)
                Assert.Equal(jsonText, Encoding.UTF8.GetString(decodedBody))
                count += 1
            Next
        End Using
        Assert.True(count > 0, "Expected at least one canonical vector")
    End Function

    <Fact>
    Public Async Function Every_transcript_and_chunk_vector_replays_on_net48() As Task
        Dim transcriptPath As String = Path.Combine(AppContext.BaseDirectory, "TestData", "exchange-vectors", "frames-v2.json")
        Assert.True(File.Exists(transcriptPath), "Missing transcript vectors: " & transcriptPath)

        Dim replayed As Integer = 0
        Dim chunksChecked As Integer = 0
        Using doc As JsonDocument = JsonDocument.Parse(File.ReadAllText(transcriptPath, New UTF8Encoding(False)))
            Assert.Equal(ExchangeWire.MaxFrameAuthenticated, doc.RootElement.GetProperty("constants").GetProperty("maxFrameAuth").GetInt32())
            Assert.Equal(ExchangeWire.MaxFramePreAuth, doc.RootElement.GetProperty("constants").GetProperty("maxFrame").GetInt32())
            Assert.Equal(ExchangeWire.MaxChunkLengthField, doc.RootElement.GetProperty("constants").GetProperty("maxChunkLength").GetInt32())

            For Each transcript As JsonElement In doc.RootElement.GetProperty("transcripts").EnumerateArray()
                For Each stepEl As JsonElement In transcript.GetProperty("steps").EnumerateArray()
                    Dim jsonEl As JsonElement = Nothing
                    Dim hexEl As JsonElement = Nothing
                    If Not stepEl.TryGetProperty("json", jsonEl) OrElse Not stepEl.TryGetProperty("hex", hexEl) Then Continue For
                    Dim body As Byte() = Encoding.UTF8.GetBytes(jsonEl.GetString())
                    Dim env As ExchangeEnvelope
                    Try
                        env = ExchangeEnvelopeCodec.Decode(body)
                    Catch ex As ExchangeWireException
                        Using opening As JsonDocument = JsonDocument.Parse(body)
                            Assert.Equal(1, opening.RootElement.GetProperty("schemaVersion").GetInt32())
                        End Using
                        Assert.Equal(ExchangeWireError.Schema, ex.Error)
                        Continue For
                    End Try
                    Assert.True(env.IsKnown)
                    Assert.True(body.SequenceEqual(ExchangeEnvelopeCodec.Encode(env)))
                    Assert.Equal(hexEl.GetString().ToLowerInvariant(), HexOf(ExchangeFrameWriter.BuildFrame(env, ExchangeWire.MaxFrameAuthenticated)))
                    replayed += 1
                Next
            Next

            For Each v As JsonElement In doc.RootElement.GetProperty("chunks").EnumerateArray()
                Dim bytes As Byte() = ExchangeCompat.FromHexString(v.GetProperty("hex").GetString())
                Dim verdict As String = v.GetProperty("verdict").GetString()
                Dim el As JsonElement = Nothing
                Select Case verdict
                    Case "ends-the-broadcast"
                        Assert.Null(Await ExchangeChunks.ReadAsync(New MemoryStream(bytes), CancellationToken.None))
                    Case "closes-the-stream"
                        Await Assert.ThrowsAsync(Of ExchangeWireException)(Function() ExchangeChunks.ReadAsync(New MemoryStream(bytes), CancellationToken.None))
                    Case Else
                        Dim chunk As ExchangeChunk = Await ExchangeChunks.ReadAsync(New MemoryStream(bytes), CancellationToken.None)
                        Assert.NotNull(chunk)
                        Dim flags As Integer = If(v.TryGetProperty("flags", el), el.GetInt32(), 0)
                        Dim payload As Byte() = If(v.TryGetProperty("payloadHex", el), ExchangeCompat.FromHexString(el.GetString()), Array.Empty(Of Byte)())
                        Assert.Equal(CByte(flags), chunk.Flags)
                        Assert.Equal(payload, chunk.Payload)
                        Assert.Equal(bytes, ExchangeChunks.Build(CByte(flags), payload))
                End Select
                chunksChecked += 1
            Next
        End Using
        Assert.True(replayed > 100, "Expected >100 replayed transcript frames on net48, got " & replayed.ToString())
        Assert.True(chunksChecked >= 5, "Expected >=5 chunk vectors on net48, got " & chunksChecked.ToString())
    End Function

    <Theory>
    <InlineData("FMSEXCH1:x=127.0.0.1%3A1&i=AAAAAAAAAAAAAAAAAAAAAA", "", "password")>
    <InlineData("FMSEXCH1:x=127.0.0.1%3A1&i=AAAAAAAAAAAAAAAAAAAAAA", "alice", "")>
    <InlineData("FMSEXCH1:x=127.0.0.1%3A1", "alice", "password")>
    Public Async Function Incomplete_registration_is_dormant_on_net48(input As String, login As String, password As String) As Task
        Dim settings As New MemorySettings()
        Dim folder As String = NewTempDir("fms-net48-dormant-reg-")
        Dim transport As New RejectTransport()
        Dim ports As New ExchangeConsumerPorts With {
            .Entries = New ExchangeEntryStore(settings, folder), .Transport = transport}
        Dim trustQuestions As Integer = 0
        Dim result As ExchangeConnectResult = Await ExchangeConnectFlow.RegisterAsync(
            input, login, password, "", "PC", ports,
            Function(server, fingerprint)
                trustQuestions += 1
                Return False
            End Function,
            CancellationToken.None)

        Assert.True(result.Input.IsUsable)
        Assert.Equal(If(result.Input.HasInvitation, ExchangeConnectResultKind.Failed, ExchangeConnectResultKind.InputRefused), result.Kind)
        Assert.Equal(ExchangeConsumerEnrollOutcome.BadInput, result.Enroll)
        Assert.Equal(0, transport.Attempts)
        Assert.Equal(0, trustQuestions)
        Assert.Equal(0, settings.Writes)
        Assert.Empty(settings.Values)
        Assert.False(Directory.Exists(folder))
    End Function

    <Fact>
    Public Sub Repeated_empty_device_refreshes_are_dormant_on_net48()
        Dim settings As New MemorySettings()
        Dim folder As String = NewTempDir("fms-net48-dormant-ref-")
        Dim entries As New ExchangeEntryStore(settings, folder)
        Dim transport As New RejectTransport()
        Using hub As New ExchangeEntryHub(New ExchangeConsumerPorts With {.Entries = entries, .Transport = transport})
            For refresh As Integer = 1 To 20
                Assert.Empty(entries.Load())
                Assert.Equal(0, entries.Count())
                Assert.Null(hub.SessionFor(entries.Find("missing")))
                hub.Forget("missing")
            Next
        End Using
        Assert.Equal(0, transport.Attempts)
        Assert.Equal(0, settings.Writes)
        Assert.Empty(settings.Values)
        Assert.False(Directory.Exists(folder))
    End Sub

    <Fact>
    Public Sub Existing_010_account_entries_keys_tokens_pins_and_dpapi_survive_on_net48()
        Dim lines As String() = ReadFixtureText("0.10.0", "connection-strings.txt").
            Split(New Char() {ControlChars.Cr, ControlChars.Lf}, StringSplitOptions.RemoveEmptyEntries)
        Assert.Equal(4, lines.Length)
        Assert.True(ExchangeConnectionString.Parse(lines(0)).Succeeded)
        Assert.Equal("Home Server", ExchangeConnectionString.Parse(lines(1)).Value.Name)

        Dim accountPort As New MemorySettings()
        Using doc As JsonDocument = JsonDocument.Parse(ReadFixtureBytes("0.10.0", "account-values.json"))
            For Each prop As JsonProperty In doc.RootElement.EnumerateObject()
                accountPort.Values(prop.Name) = prop.Value.GetString()
            Next
        End Using
        Dim account As ExchangeAccount = New ExchangeAccountStore(accountPort).Load()
        Assert.NotNull(account)
        Assert.Equal(PcDeviceId, account.DeviceId)
        Assert.Equal(PinFingerprint, account.Pin)
        Assert.Equal(KeyPinFingerprint, account.KeyPin)

        Dim entriesPort As New MemorySettings()
        entriesPort.Values(ExchangeEntryStore.ValueName) = ReadFixtureText("0.10.0", "viewer-entries.json")
        Dim entries As List(Of ExchangeEntry) = New ExchangeEntryStore(entriesPort).Load()
        Assert.Equal(2, entries.Count)
        Assert.Equal(PcDeviceId, entries(0).DeviceId)
        Assert.Equal({PhoneDeviceId, TabletDeviceId}, entries(0).Seen)

        Dim dir As String = NewTempDir("fms-net48-compat-")
        Dim dpapiDir As String = NewTempDir("fms-net48-dpapi-")
        Try
            Directory.CreateDirectory(dir)
            Directory.CreateDirectory(dpapiDir)
            Dim pass As New PassthroughCipher()
            File.WriteAllBytes(Path.Combine(dir, "device-key-" & PcDeviceId & ".dat"), ReadFixtureBytes("0.10.0", "device-key.txt"))
            File.WriteAllBytes(Path.Combine(dir, "device-token.dat"), ReadFixtureBytes("0.10.0", "device-token.txt"))
            File.WriteAllBytes(Path.Combine(dir, ExchangeSealedTrustStore.FileName), ReadFixtureBytes("0.10.0", "sealed-trust.json"))
            File.WriteAllBytes(Path.Combine(dir, ExchangeCircleStore.FileName), ReadFixtureBytes("0.10.0", "circle-state.txt"))

            Dim trustStore As New ExchangeSealedTrustStore(dir)
            Assert.Equal(PhoneKem, trustStore.TryGet(PcDeviceId, PhoneDeviceId))
            Assert.Equal(TabletKem, trustStore.TryGet(PcDeviceId, ExchangeSealedTrustSlots.ForGrant(TabletDeviceId)))

            Dim tokenStore As New ExchangeCredentialStore(dir, pass)
            Dim loadedToken As String = ""
            Assert.True(tokenStore.TryLoad(PcDeviceId, loadedToken))
            Assert.Equal(SampleToken, loadedToken)

            Dim keyStore As New ExchangeDeviceKeyStore(dir, pass)
            Using loadedKey As ExchangeDeviceKey = keyStore.TryLoad(PcDeviceId)
                Assert.NotNull(loadedKey)
                Assert.Equal(PcKem, loadedKey.Kem)
                Assert.Equal(PcCheckCode, loadedKey.CheckCode)

                ' Real Windows DPAPI round-trip on net48 using product entropy ciphers.
                Dim dpapiTokens As New ExchangeCredentialStore(dpapiDir, ExchangeDpapiCipher.Instance)
                Assert.True(dpapiTokens.Save(PcDeviceId, loadedToken))
                Dim roundTrippedToken As String = ""
                Assert.True(dpapiTokens.TryLoad(PcDeviceId, roundTrippedToken))
                Assert.Equal(SampleToken, roundTrippedToken)

                Dim dpapiKeys As New ExchangeDeviceKeyStore(dpapiDir, ExchangeDeviceKeyCipher.Instance)
                Assert.True(dpapiKeys.Save(PcDeviceId, loadedKey))
                Using roundTrippedKey As ExchangeDeviceKey = dpapiKeys.TryLoad(PcDeviceId)
                    Assert.NotNull(roundTrippedKey)
                    Assert.Equal(PcKem, roundTrippedKey.Kem)
                    Assert.Equal(PcCheckCode, roundTrippedKey.CheckCode)
                End Using
            End Using

            Dim circleStore As New ExchangeCircleStore(dir, pass)
            Dim state As ExchangeCircleState = Nothing
            Assert.True(circleStore.TryLoad(state))
            Using state
                Assert.Equal(CircleId, state.CircleId)
                Assert.Equal({RemovedDeviceId}, state.RemovedDeviceIds)
            End Using
        Finally
            If Directory.Exists(dir) Then Directory.Delete(dir, True)
            If Directory.Exists(dpapiDir) Then Directory.Delete(dpapiDir, True)
        End Try
    End Sub

    <Fact>
    Public Sub Core_assembly_excludes_winforms_wpf_zxing_and_outer_kit()
        Dim coreAsm As Reflection.Assembly = GetType(QrCodeMatrix).Assembly
        Assert.Equal("Sza.ExchangeKit.Core", coreAsm.GetName().Name)
        For Each refAsm As Reflection.AssemblyName In coreAsm.GetReferencedAssemblies()
            Assert.DoesNotContain("Windows.Forms", refAsm.Name, StringComparison.OrdinalIgnoreCase)
            Assert.DoesNotContain("PresentationFramework", refAsm.Name, StringComparison.OrdinalIgnoreCase)
            Assert.DoesNotContain("PresentationCore", refAsm.Name, StringComparison.OrdinalIgnoreCase)
            Assert.DoesNotContain("ZXing", refAsm.Name, StringComparison.OrdinalIgnoreCase)
            Assert.NotEqual("Sza.ExchangeKit", refAsm.Name, StringComparer.OrdinalIgnoreCase)
        Next

        Dim qr As QrCodeMatrix = QrCodeMatrix.Encode("https://example.invalid/net48", QrErrorCorrectionLevel.Medium)
        Assert.True(qr.Size >= 21)

        Dim doc As String = "{""schemaVersion"":1,""kind"":""broadcast"",""protocol"":""http"",""path"":""/b/net48test"",""accessPaths"":[{""kind"":""lan"",""host"":""192.0.2.10"",""port"":8080}]}"
        Dim read As BroadcastResourceRead = BroadcastResourceReader.Read(doc)
        Assert.True(read.IsAccepted)
        Assert.Equal("/b/net48test", read.Resource.Path)
    End Sub

End Class
#End If
