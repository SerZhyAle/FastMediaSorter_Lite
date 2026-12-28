#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System
Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Security.Cryptography
Imports System.Text
Imports System.Text.Json
Imports Xunit

''' <summary>
''' Shared-library backward compatibility fixture reader tests (rules/SHARED_LIBRARIES.md section 5,
''' FMSWIN-1393): proves the current Sza.ExchangeKit reads committed earlier-release data, settings,
''' connection strings, store payloads, Drive records/manifests, access-mode, retained-peers, and
''' share-worker status answers (0.10.0..0.15.0) unchanged.
''' </summary>
Public NotInheritable Class ExchangeKitCompatFixtureTests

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

    Private Shared Function NewTempDir() As String
        Dim dir As String = Path.Combine(Path.GetTempPath(), "fms-exchangekit-compat-" & Guid.NewGuid().ToString("N"))
        Directory.CreateDirectory(dir)
        Return dir
    End Function

    ''' <summary>Deterministic passthrough cipher for reading portable plaintext FMSX* store fixtures.</summary>
    Private NotInheritable Class PassthroughCipher
        Implements IExchangeSecretCipher

        Public Function Protect(plain As Byte()) As Byte() Implements IExchangeSecretCipher.Protect
            Return CType(plain.Clone(), Byte())
        End Function

        Public Function Unprotect(blob As Byte()) As Byte() Implements IExchangeSecretCipher.Unprotect
            Return CType(blob.Clone(), Byte())
        End Function
    End Class

    Private NotInheritable Class DictionarySettingsPort
        Implements IExchangeSettingsPort

        Public ReadOnly Values As New Dictionary(Of String, String)(StringComparer.Ordinal)

        Public Function GetValue(name As String) As String Implements IExchangeSettingsPort.GetValue
            Dim value As String = Nothing
            Return If(Values.TryGetValue(name, value), value, "")
        End Function

        Public Sub SetValue(name As String, value As String) Implements IExchangeSettingsPort.SetValue
            Values(name) = value
        End Sub

        Public Sub DeleteValue(name As String) Implements IExchangeSettingsPort.DeleteValue
            Values.Remove(name)
        End Sub
    End Class

    <Fact>
    Public Sub ProvenanceHashesMatchEveryCommittedFixture()
        Dim provPath As String = Path.Combine(FixturesRoot(), "PROVENANCE.txt")
        Assert.True(File.Exists(provPath), "Missing PROVENANCE.txt in exchangekit-compat-fixtures")
        Dim lines As String() = File.ReadAllLines(provPath, Encoding.UTF8)
        Dim seen As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)

        For Each rawLine As String In lines
            Dim line As String = rawLine.Trim()
            If line.Length = 0 OrElse line.StartsWith("#", StringComparison.Ordinal) Then Continue For
            Dim sep As Integer = line.IndexOf("  ", StringComparison.Ordinal)
            Assert.True(sep = 64, "Invalid SHA-256 provenance line: " & line)
            Dim expectedHash As String = line.Substring(0, 64)
            Dim relPath As String = line.Substring(66)
            Dim fullPath As String = Path.Combine(FixturesRoot(), relPath.Replace("/"c, Path.DirectorySeparatorChar))
            Assert.True(File.Exists(fullPath), "Provenance lists missing fixture: " & relPath)
            Dim actualHash As String = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(fullPath))).ToLowerInvariant()
            Assert.Equal(expectedHash, actualHash)
            Assert.True(seen.Add(relPath), "Duplicate provenance entry: " & relPath)
        Next

        Dim diskFiles As String() = Directory.GetFiles(FixturesRoot(), "*", SearchOption.AllDirectories).
            Select(Function(p) Path.GetRelativePath(FixturesRoot(), p).Replace("\"c, "/"c)).
            Where(Function(r) Not String.Equals(r, "PROVENANCE.txt", StringComparison.OrdinalIgnoreCase)).
            ToArray()
        Assert.Equal(diskFiles.Length, seen.Count)
        For Each rel As String In diskFiles
            Assert.True(seen.Contains(rel), "Fixture missing from PROVENANCE.txt: " & rel)
        Next
    End Sub

    <Fact>
    Public Sub Release010ConnectionStringsParseUnchanged()
        Dim lines As String() = ReadFixtureText("0.10.0", "connection-strings.txt").
            Split(New Char() {ControlChars.Cr, ControlChars.Lf}, StringSplitOptions.RemoveEmptyEntries)
        Assert.Equal(4, lines.Length)

        Dim r0 = ExchangeConnectionString.Parse(lines(0))
        Assert.True(r0.Succeeded)
        Assert.Equal("192.0.2.10", r0.Value.Host)
        Assert.Equal(22022, r0.Value.Port)
        Assert.Equal(PinFingerprint, r0.Value.Fingerprint)
        Assert.Equal("", r0.Value.Login)

        Dim r1 = ExchangeConnectionString.Parse(lines(1))
        Assert.True(r1.Succeeded)
        Assert.Equal("exchange.example.test:8443", r1.Value.Endpoint)
        Assert.Equal(PinFingerprint, r1.Value.Fingerprint)
        Assert.Equal("Home Server", r1.Value.Name)
        Assert.Equal("alice", r1.Value.Login)

        Dim r2 = ExchangeConnectionString.Parse(lines(2))
        Assert.True(r2.Succeeded)
        Assert.Equal("[2001:db8::7]:22022", r2.Value.Endpoint)
        Assert.Equal(CircleId, r2.Value.Invitation)

        Dim r3 = ExchangeConnectionString.Parse(lines(3))
        Assert.True(r3.Succeeded)
        Assert.Equal("exchange.example.test:8443", r3.Value.Endpoint)
        Assert.Equal("alice", r3.Value.Login)
    End Sub

    <Fact>
    Public Sub Release010AccountAndViewerEntriesLoadUnchanged()
        Dim accountPort As New DictionarySettingsPort()
        Using doc As JsonDocument = JsonDocument.Parse(ReadFixtureBytes("0.10.0", "account-values.json"))
            For Each prop As JsonProperty In doc.RootElement.EnumerateObject()
                accountPort.Values(prop.Name) = prop.Value.GetString()
            Next
        End Using
        Dim accountStore As New ExchangeAccountStore(accountPort)
        Dim account As ExchangeAccount = accountStore.Load()
        Assert.NotNull(account)
        Assert.Equal(PcDeviceId, account.DeviceId)
        Assert.Equal("Desk PC (FMS Viewer)", account.DeviceName)
        Assert.Equal("exchange.example.test:8443", account.Server)
        Assert.Equal("alice", account.Login)
        Assert.Equal(PinFingerprint, account.Pin)
        Assert.Equal(KeyPinFingerprint, account.KeyPin)
        Assert.Equal(ExchangeCertificateKind.Pinned, account.Certificate)
        Assert.Equal("member", account.AccountKind)
        Assert.False(account.IsGuest)

        Dim entriesPort As New DictionarySettingsPort()
        entriesPort.Values(ExchangeEntryStore.ValueName) = ReadFixtureText("0.10.0", "viewer-entries.json")
        Dim entryStore As New ExchangeEntryStore(entriesPort)
        Dim entries As List(Of ExchangeEntry) = entryStore.Load()
        Assert.Equal(2, entries.Count)

        Dim first As ExchangeEntry = entries(0)
        Assert.Equal("0123456789abcdef0123456789abcdef", first.Id)
        Assert.Equal("exchange.example.test:8443", first.Server)
        Assert.Equal("alice", first.Login)
        Assert.Equal(PinFingerprint, first.Pin)
        Assert.Equal(KeyPinFingerprint, first.KeyPin)
        Assert.Equal(ExchangeCertificateKind.Pinned, first.Certificate)
        Assert.Equal(PcDeviceId, first.DeviceId)
        Assert.Equal("Home Server", first.Name)
        Assert.True(first.AutoAttach)
        Assert.Equal("member", first.AccountKind)
        Assert.Equal({PhoneDeviceId, TabletDeviceId}, first.Seen)

        Dim second As ExchangeEntry = entries(1)
        Assert.Equal("fedcba9876543210fedcba9876543210", second.Id)
        Assert.Equal("[2001:db8::7]:22022", second.Server)
        Assert.Equal(ExchangeCertificateKind.CaSigned, second.Certificate)
        Assert.True(second.IsGuest)
        Assert.False(second.AutoAttach)
    End Sub

    <Fact>
    Public Sub Release010DeviceKeyTokenTrustAndCircleStoresLoadUnchanged()
        Dim dir As String = NewTempDir()
        Try
            Dim cipher As New PassthroughCipher()
            File.WriteAllBytes(Path.Combine(dir, "device-key-" & PcDeviceId & ".dat"), ReadFixtureBytes("0.10.0", "device-key.txt"))
            File.WriteAllBytes(Path.Combine(dir, "device-token.dat"), ReadFixtureBytes("0.10.0", "device-token.txt"))
            File.WriteAllBytes(Path.Combine(dir, ExchangeSealedTrustStore.FileName), ReadFixtureBytes("0.10.0", "sealed-trust.json"))
            File.WriteAllBytes(Path.Combine(dir, ExchangeCircleStore.FileName), ReadFixtureBytes("0.10.0", "circle-state.txt"))

            Dim keyStore As New ExchangeDeviceKeyStore(dir, cipher)
            Using loadedKey As ExchangeDeviceKey = keyStore.TryLoad(PcDeviceId)
                Assert.NotNull(loadedKey)
                Assert.Equal(PcKem, loadedKey.Kem)
                Assert.Equal(PcCheckCode, loadedKey.CheckCode)
            End Using

            Dim tokenStore As New ExchangeCredentialStore(dir, cipher)
            Dim token As String = ""
            Assert.True(tokenStore.TryLoad(PcDeviceId, token))
            Assert.Equal(SampleToken, token)

            Dim trustStore As New ExchangeSealedTrustStore(dir)
            Assert.Equal(PhoneKem, trustStore.TryGet(PcDeviceId, PhoneDeviceId))
            Assert.Equal(TabletKem, trustStore.TryGet(PcDeviceId, ExchangeSealedTrustSlots.ForGrant(TabletDeviceId)))
            Assert.Equal("", trustStore.TryGet(PhoneDeviceId, PhoneDeviceId))

            Dim circleStore As New ExchangeCircleStore(dir, cipher)
            Dim state As ExchangeCircleState = Nothing
            Assert.True(circleStore.TryLoad(state))
            Using state
                Assert.Equal(CircleId, state.CircleId)
                Assert.Equal(1UI, state.Epoch)
                Assert.Equal("", state.EpochBoxHash)
                Assert.Equal({RemovedDeviceId}, state.RemovedDeviceIds)

                Dim deviceBody As Byte() = ReadFixtureBytes("0.10.0", "drive-device-record.json")
                Dim recordFile As ExchangeDriveRecordFile = Nothing
                Dim refusal As ExchangeDriveRecordRefusal
                Assert.True(ExchangeDriveRecords.TryDecode(deviceBody, ExchangeDriveRecordKind.Device, recordFile, refusal))
                Dim circleRec As ExchangeCircleRecord = Nothing
                Assert.True(ExchangeDriveRecords.TryReadCircleMember(recordFile.RecordJson, circleRec))
                Assert.Equal(ExchangeCircleMemberStatus.Verified,
                             ExchangeCircleCrypto.VerifyMember(state, ExchangeCircleCrypto.DriveScope(),
                                                               PcDeviceId, PcKem, {"e2e-v1", "circle-v1"}, False, circleRec))
            End Using
        Finally
            If Directory.Exists(dir) Then Directory.Delete(dir, True)
        End Try
    End Sub

    <Fact>
    Public Sub Release010DriveRecordsAndPacketManifestsDecodeUnchanged()
        Dim kind As ExchangeDriveRecordKind
        Dim id As String = ""
        Assert.True(ExchangeDriveRecords.TryParseFileName("fmsx-device-" & PcDeviceId & ".json", kind, id))
        Assert.Equal(ExchangeDriveRecordKind.Device, kind)
        Assert.Equal(PcDeviceId, id)

        Dim deviceFile As ExchangeDriveRecordFile = Nothing
        Dim recRefusal As ExchangeDriveRecordRefusal
        Assert.True(ExchangeDriveRecords.TryDecode(ReadFixtureBytes("0.10.0", "drive-device-record.json"),
                                                   ExchangeDriveRecordKind.Device, deviceFile, recRefusal))
        Assert.Equal(1, deviceFile.SchemaVersion)
        Assert.Equal(300, deviceFile.TtlSeconds)
        Dim driveNow As New DateTimeOffset(2026, 12, 26, 19, 55, 0, TimeSpan.Zero)
        Assert.Equal(ExchangeDriveRecordState.Live, ExchangeDriveRecords.Judge("2026-12-26T19:51:24Z", driveNow, deviceFile.TtlSeconds))

        Dim resourceFile As ExchangeDriveRecordFile = Nothing
        Assert.True(ExchangeDriveRecords.TryDecode(ReadFixtureBytes("0.10.0", "drive-resource-record.json"),
                                                   ExchangeDriveRecordKind.Resource, resourceFile, recRefusal))
        Assert.Equal(2, resourceFile.SchemaVersion)
        Assert.DoesNotContain("""access""", resourceFile.RecordJson, StringComparison.Ordinal)

        Dim mediaV1 = ExchangeKitDriveManifest.Decode(ReadFixtureBytes("0.10.0", "drive-packet-media-files-v1.json"))
        Assert.True(mediaV1.IsRead)
        Assert.Equal(1, mediaV1.SchemaVersion)
        Assert.Equal("MEDIA_FILES", mediaV1.PayloadKind)
        Assert.Equal("CLAIMED", mediaV1.Status)
        Assert.Equal({"a.jpg", "b.mp4"}, mediaV1.FileNames)

        Dim filesV2 = ExchangeKitDriveManifest.Decode(ReadFixtureBytes("0.10.0", "drive-packet-files-v2.json"))
        Assert.True(filesV2.IsRead)
        Assert.Equal(2, filesV2.SchemaVersion)
        Assert.Equal("FILES", filesV2.PayloadKind)
        Assert.Equal(600, filesV2.TtlSeconds)
        Assert.Single(filesV2.Files)
        Assert.Equal("holiday.jpg", filesV2.Files(0).Name)

        Dim clipV2 = ExchangeKitDriveManifest.Decode(ReadFixtureBytes("0.10.0", "drive-packet-clipboard-v2.json"))
        Assert.True(clipV2.IsRead)
        Assert.Equal("CLIPBOARD", clipV2.PayloadKind)
        Assert.Equal("text", clipV2.ClipKind)
        Assert.Equal(-1L, clipV2.LifetimeSeconds)

        Dim secretBox As ExchangeDrivePacketManifest = Nothing
        Dim pktRefusal As ExchangeDriveManifestRefusal
        Assert.True(ExchangeDrivePackets.TryDecode(ReadFixtureBytes("0.10.0", "drive-packet-circle-secret-box-v2.json"), secretBox, pktRefusal))
        Assert.Equal(ExchangeDrivePayloadKind.CircleSecretBox, secretBox.PayloadKind)
        Assert.Equal("2", secretBox.ContextRef)
        Assert.Equal(2UI, secretBox.Epoch.Value)
        Assert.Equal(2592000, secretBox.TtlSeconds)
        Assert.Contains("""kind""", secretBox.BoxJson, StringComparison.Ordinal)
    End Sub

    <Fact>
    Public Sub Release011AccessModeAnd013RetainedPeersLoadUnchanged()
        Dim dir As String = NewTempDir()
        Try
            Dim emptyMode As New ExchangeKitAccessModeStore(Path.Combine(dir, "missing"))
            Assert.Equal(RemoteControlAccessMode.Strict, emptyMode.Mode)

            File.WriteAllBytes(Path.Combine(dir, ExchangeKitAccessModeStore.FileName), ReadFixtureBytes("0.11.0", "access-mode-personal.txt"))
            Dim personalMode As New ExchangeKitAccessModeStore(dir)
            Assert.Equal(RemoteControlAccessMode.Personal, personalMode.Mode)

            File.WriteAllBytes(Path.Combine(dir, ExchangeRetainedPeersStore.FileName), ReadFixtureBytes("0.13.0", "retained-peers.json"))
            Dim retained As New ExchangeRetainedPeersStore(dir)
            Assert.True(retained.HasSnapshot(PcDeviceId))
            Assert.Equal(TabletKem, retained.TryGet(PcDeviceId, TabletDeviceId))
            Assert.Equal("", retained.TryGet(PcDeviceId, PhoneDeviceId))
            Assert.False(retained.HasSnapshot(PhoneDeviceId))
        Finally
            If Directory.Exists(dir) Then Directory.Delete(dir, True)
        End Try
    End Sub

    <Fact>
    Public Sub Release015WorkerStatusAnswersAndLegacyRequestsReadUnchanged()
        Dim legacy = ExchangeKitShareWorker.ParseAnswer(ReadFixtureText("0.15.0", "worker-status-legacy.json"))
        Assert.True(legacy.Ok)
        Assert.NotNull(legacy.Status)
        Assert.True(legacy.Status.Running)
        Assert.True(legacy.Status.ResourcePinSupported)
        Assert.False(legacy.Status.BlockedPathsSupported)
        Assert.False(legacy.Status.RecycleDeleteSupported)
        Assert.Single(legacy.Status.Roots)
        Assert.False(legacy.Status.Roots(0).RecycleBin)

        Dim v021 = ExchangeKitShareWorker.ParseAnswer(ReadFixtureText("0.15.0", "worker-status-v021.json"))
        Assert.True(v021.Ok)
        Assert.NotNull(v021.Status)
        Assert.True(v021.Status.BlockedPathsSupported)
        Assert.True(v021.Status.RecycleDeleteSupported)
        Assert.Single(v021.Status.Roots)
        Assert.True(v021.Status.Roots(0).RecycleBin)
        Assert.True(v021.Status.Roots(0).PinProtected)

        Dim folders = {New ExchangeKitSharedFolder With {.Name = "Photos", .HostPath = "D:\Photos", .[ReadOnly] = True}}
        Dim reqLegacy = ExchangeKitShareWorker.SetSharedFoldersRequest(folders)
        Assert.False(reqLegacy.ContainsKey("blockedPaths"))

        Dim reqBlocked = ExchangeKitShareWorker.SetSharedFoldersRequest(folders, {"D:\Photos\Secrets"})
        Assert.True(reqBlocked.ContainsKey("blockedPaths"))
    End Sub

End Class
#End If
