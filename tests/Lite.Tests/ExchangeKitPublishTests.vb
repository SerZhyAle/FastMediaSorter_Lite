#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.IO
Imports System.Text
Imports System.Text.Json
Imports System.Text.RegularExpressions
Imports System.Threading
Imports System.Threading.Tasks
Imports Xunit

''' <summary>FMSWIN-0957: unit facts for the kit's resource-producer surface (Gate, BuildAccess, sealed-only record,
''' PIN enforcement and invalidation order, tunnel cap, packaged worker path, guard hygiene).</summary>
Public Class ExchangeKitPublishTests

    Private Const ValidFp As String = "SHA256:8f6TQvCbXjDMOyu4A9JzKcWlEHmR5pNsGgVaU2wYqhk"
    Private Const ProducerId As String = "AAECAwQFBgcICQoLDA0ODw"
    Private Const ConsumerId As String = "AQIDBAUGBwgJCgsMDQ4PEA"
    Private Const ResourceId As String = "EBESExQVFhcYGRobHB0eHw"

    Private Shared Function ReadyStatus(Optional lanAddress As String = "192.168.1.50",
                                        Optional pinSupported As Boolean = False,
                                        Optional pinProtected As Boolean = False,
                                        Optional owner As String = "fms") As ExchangeKitWorkerStatus
        Return New ExchangeKitWorkerStatus With {
            .Running = True,
            .ListenPort = 2222,
            .Username = "fms",
            .Password = "Zk7PmQ2wXr9TzS4vGnHb3JdL",
            .Fingerprint = ValidFp,
            .ResourcePinSupported = pinSupported,
            .LanAddress = lanAddress,
            .Roots = New List(Of ExchangeKitServedRoot) From {
                New ExchangeKitServedRoot With {
                    .Name = "Photos",
                    .HostPath = "C:\__kit_test__\Photos",
                    .PinProtected = pinProtected,
                    .Owner = owner
                }
            }
        }
    End Function

    ' ---- Gate outcomes --------------------------------------------------------------------------------------

    <Fact>
    Public Sub GateMapsEveryRefusalInPriorityOrder()
        Assert.Equal(ExchangeKitPublishOutcome.SignInAgain,
                     ExchangeKitPublisher.Gate(True, True, True, True, True, True, True, False))
        Assert.Equal(ExchangeKitPublishOutcome.Offline,
                     ExchangeKitPublisher.Gate(False, False, True, True, True, True, True, False))
        Assert.Equal(ExchangeKitPublishOutcome.UnsupportedByServer,
                     ExchangeKitPublisher.Gate(False, True, False, True, True, True, True, False))
        Assert.Equal(ExchangeKitPublishOutcome.MissingOwnKey,
                     ExchangeKitPublisher.Gate(False, True, True, False, True, True, True, False))
        Assert.Equal(ExchangeKitPublishOutcome.NoOtherDevice,
                     ExchangeKitPublisher.Gate(False, True, True, True, False, False, True, False))
        Assert.Equal(ExchangeKitPublishOutcome.MissingOwnKey,
                     ExchangeKitPublisher.Gate(False, True, True, True, False, True, True, False))
        Assert.Equal(ExchangeKitPublishOutcome.WorkerNotReady,
                     ExchangeKitPublisher.Gate(False, True, True, True, True, True, False, False))
        Assert.Equal(ExchangeKitPublishOutcome.PinUnsupportedByWorker,
                     ExchangeKitPublisher.Gate(False, True, True, True, True, True, True, True))
        Assert.False(ExchangeKitPublisher.Gate(False, True, True, True, True, True, True, False).HasValue)
    End Sub

    ' ---- BuildAccess ----------------------------------------------------------------------------------------

    <Fact>
    Public Sub BuildAccessProducesDescriptorWithLanAddressAndRoot()
        Dim accessJson As String = ""
        Dim root As ExchangeKitServedRoot = Nothing
        Assert.True(ExchangeKitPublisher.BuildAccess(ReadyStatus("192.168.1.50"), "Photos", accessJson, root))
        Assert.NotNull(root)
        Assert.Equal("Photos", root.Name)
        Dim info As ExchangeAccessInfo = Nothing
        Assert.True(ExchangeResourceAccess.TryRead(accessJson, "Photos", info))
        Assert.Equal(New String() {"192.168.1.50"}, info.Code.Hosts)
        Assert.Equal(2222, info.Code.Port)
        Assert.Equal("fms", info.Code.Username)
        Assert.Equal(ValidFp, info.Code.Fingerprint)
        Assert.Equal("/Photos", info.Root)
    End Sub

    <Fact>
    Public Sub BuildAccessAllowsEmptyLanAddressForTunnelOnlyHost()
        ' DEVICE-EXCHANGE item HO: an empty host list is valid in a resource record (consumers use the tunnel)
        Dim accessJson As String = ""
        Dim root As ExchangeKitServedRoot = Nothing
        Assert.True(ExchangeKitPublisher.BuildAccess(ReadyStatus(lanAddress:=""), "Photos", accessJson, root))
        Dim info As ExchangeAccessInfo = Nothing
        Assert.True(ExchangeResourceAccess.TryRead(accessJson, "Photos", info))
        Assert.Empty(info.Code.Hosts)
        Assert.Equal("/Photos", info.Root)
    End Sub

    <Fact>
    Public Sub BuildAccessRefusesUnreadyWorkerMissingRootOrExternalOwner()
        Dim accessJson As String = ""
        Dim root As ExchangeKitServedRoot = Nothing

        Dim stopped = ReadyStatus()
        stopped.Running = False
        Assert.False(ExchangeKitPublisher.BuildAccess(stopped, "Photos", accessJson, root))

        Dim noPort = ReadyStatus()
        noPort.ListenPort = 0
        Assert.False(ExchangeKitPublisher.BuildAccess(noPort, "Photos", accessJson, root))

        Dim noUser = ReadyStatus()
        noUser.Username = ""
        Assert.False(ExchangeKitPublisher.BuildAccess(noUser, "Photos", accessJson, root))

        Dim badFp = ReadyStatus()
        badFp.Fingerprint = "not-a-pin"
        Assert.False(ExchangeKitPublisher.BuildAccess(badFp, "Photos", accessJson, root))

        Assert.False(ExchangeKitPublisher.BuildAccess(ReadyStatus(), "OtherFolder", accessJson, root))
        Assert.False(ExchangeKitPublisher.BuildAccess(ReadyStatus(owner:="disk"), "Photos", accessJson, root))
    End Sub

    ' ---- Sealed-only record (items DI, DP) ------------------------------------------------------------------

    <Fact>
    Public Sub RecordCarriesSealedAccessAndNoClearAccessAndOpensForPeer()
        Dim accessJson As String = ""
        Dim root As ExchangeKitServedRoot = Nothing
        Assert.True(ExchangeKitPublisher.BuildAccess(ReadyStatus("10.0.0.5"), "Photos", accessJson, root))

        Using producerKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate(),
              consumerKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate()
            Dim recipients = New List(Of ExchangeSealedRecipient) From {
                New ExchangeSealedRecipient(ProducerId, producerKey.Kem),
                New ExchangeSealedRecipient(ConsumerId, consumerKey.Kem)
            }
            Dim recordJson As String = ""
            Assert.True(ExchangeKitPublisher.TryBuildRecord(ResourceId, ProducerId, "Photos", "My Photos",
                                                            accessJson, False, producerKey, recipients,
                                                            New DateTime(2026, 12, 19, 10, 0, 0, DateTimeKind.Utc), recordJson))

            Using doc As JsonDocument = JsonDocument.Parse(recordJson)
                Dim el As JsonElement = doc.RootElement
                Dim clearAccess As JsonElement = Nothing
                Dim sealedBox As JsonElement = Nothing
                Assert.False(el.TryGetProperty("access", clearAccess), "item DI: published record must carry no clear access")
                Assert.True(el.TryGetProperty("sealedAccess", sealedBox), "item DI: published record must carry sealedAccess")
                Dim recycleEl As JsonElement = Nothing
                Assert.False(el.TryGetProperty("recycleBin", recycleEl), "item JI: recycleBin omitted when False")
                Assert.Equal(ValidFp, el.GetProperty("hostKeyFingerprint").GetString())
                Assert.Equal("/Photos", el.GetProperty("root").GetString())
                Assert.Equal("My Photos", el.GetProperty("name").GetString())

                Dim box As ExchangeSealedBox = Nothing
                Assert.True(ExchangeSealedBox.TryParse(sealedBox.GetRawText(), box))
                Dim opened As ExchangeSealedOpenResult = ExchangeSealedBoxes.Open(
                    box, ConsumerId, consumerKey, ExchangeSealedContext.Access(ResourceId),
                    Function(fromId) If(fromId = ProducerId, producerKey.Kem, ""))
                Assert.True(opened.Succeeded)
                Dim openedText As String = Encoding.UTF8.GetString(opened.Payload)
                opened.Wipe()
                Assert.True(ExchangeResourceAccess.SameAccess(accessJson, openedText, "Photos"))
            End Using
        End Using
    End Sub

    <Fact>
    Public Sub RecordRefusesWithoutClearFallbackWhenSealingCannotRun()
        ' DEVICE-EXCHANGE item DP: if a folder cannot be sealed, nothing is built or published
        Dim accessJson As String = ""
        Dim root As ExchangeKitServedRoot = Nothing
        Assert.True(ExchangeKitPublisher.BuildAccess(ReadyStatus(), "Photos", accessJson, root))

        Dim recordJson As String = ""
        Using producerKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate()
            Assert.False(ExchangeKitPublisher.TryBuildRecord(ResourceId, ProducerId, "Photos", "",
                                                             accessJson, False, Nothing,
                                                             New List(Of ExchangeSealedRecipient) From {New ExchangeSealedRecipient(ProducerId, producerKey.Kem)},
                                                             DateTime.UtcNow, recordJson))
            Assert.Equal("", recordJson)

            Assert.False(ExchangeKitPublisher.TryBuildRecord(ResourceId, ProducerId, "Photos", "",
                                                             accessJson, False, producerKey,
                                                             Array.Empty(Of ExchangeSealedRecipient)(),
                                                             DateTime.UtcNow, recordJson))
            Assert.Equal("", recordJson)
        End Using
    End Sub

    ' ---- PIN protection and InvalidatePinSessions order (items AG-AH) ---------------------------------------

    <Fact>
    Public Sub PinProtectedFolderRequiresWorkerPinSupportAndWritesProtectionMember()
        Dim unsupported = ReadyStatus(pinSupported:=False, pinProtected:=True)
        Assert.True(ExchangeKitPublisher.IsPinUnsupported(False, unsupported, unsupported.Roots(0)))
        Assert.True(ExchangeKitPublisher.IsPinUnsupported(True, unsupported, unsupported.Roots(0)))

        Dim unlockedRoot = ReadyStatus(pinSupported:=True, pinProtected:=False)
        Assert.False(ExchangeKitPublisher.IsPinUnsupported(False, unlockedRoot, unlockedRoot.Roots(0)))
        Assert.True(ExchangeKitPublisher.IsPinUnsupported(True, unlockedRoot, unlockedRoot.Roots(0)))

        Dim locked = ReadyStatus(pinSupported:=True, pinProtected:=True)
        Assert.False(ExchangeKitPublisher.IsPinUnsupported(False, locked, locked.Roots(0)))
        Assert.False(ExchangeKitPublisher.IsPinUnsupported(True, locked, locked.Roots(0)))

        Dim accessJson As String = ""
        Dim root As ExchangeKitServedRoot = Nothing
        Assert.True(ExchangeKitPublisher.BuildAccess(locked, "Photos", accessJson, root))
        Using producerKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate()
            Dim recordJson As String = ""
            Assert.True(ExchangeKitPublisher.TryBuildRecord(ResourceId, ProducerId, "Photos", "Locked",
                                                            accessJson, True, producerKey,
                                                            New List(Of ExchangeSealedRecipient) From {New ExchangeSealedRecipient(ProducerId, producerKey.Kem)},
                                                            DateTime.UtcNow, recordJson))
            Assert.Contains("""protection"":{""scheme"":""pin-v1""}", recordJson)
            Assert.DoesNotContain("accessPin", recordJson)
        End Using
    End Sub

    <Fact>
    Public Async Function UnpublishInvalidatesPinSessionsBeforeSendingUnpublish() As Task
        Dim worker As New ExchangeKitShareWorker(New ExchangeKitShareWorkerOptions With {
            .WorkerPath = "C:\host\fms-share-worker.exe", .DataDir = "C:\host\data", .PipeName = "fmswin0957-unit"})
        Dim order As New List(Of String)()

        Dim ok As Boolean = Await ExchangeKitPublisher.RunUnpublishStepsAsync(
            New String() {ResourceId},
            New ExchangeKitShareWorker() {worker},
            Function(w)
                order.Add("invalidate-pin")
                Return Task.CompletedTask
            End Function,
            Function(id, ct)
                order.Add("unpublish:" & id)
                Return Task.FromResult(True)
            End Function,
            CancellationToken.None)
        Assert.True(ok)
        Assert.Equal(New String() {"invalidate-pin", "unpublish:" & ResourceId}, order)

        ' Unprotected resource sends unpublish without invalidating PIN sessions
        order.Clear()
        Dim okPlain As Boolean = Await ExchangeKitPublisher.RunUnpublishStepsAsync(
            New String() {ResourceId},
            Array.Empty(Of ExchangeKitShareWorker)(),
            Function(w)
                order.Add("invalidate-pin")
                Return Task.CompletedTask
            End Function,
            Function(id, ct)
                order.Add("unpublish:" & id)
                Return Task.FromResult(True)
            End Function,
            CancellationToken.None)
        Assert.True(okPlain)
        Assert.Equal(New String() {"unpublish:" & ResourceId}, order)
    End Function

    <Fact>
    Public Async Function UnannouncedResourceIsNotReportedUnpublishedWithoutAStream() As Task
        Dim publisher As New ExchangeKitPublisher("entry-1", ProducerId, Nothing, Nothing)
        Dim answer As ExchangeKitPublishResult = Await publisher.UnpublishOneAsync(ResourceId, 1000, CancellationToken.None)
        Assert.Equal(ExchangeKitPublishOutcome.Offline, answer.Outcome)
        Assert.Equal(ResourceId, answer.ResourceId)

        Dim listed As ExchangeKitPublishResult = Await publisher.UnpublishAllAsync(1000, CancellationToken.None, Nothing, New String() {ResourceId})
        Assert.Equal(ExchangeKitPublishOutcome.Offline, listed.Outcome)
    End Function

    ' ---- Tunnel cap and unknown resource refusal ------------------------------------------------------------

    <Fact>
    Public Sub TunnelSlotCapsAtSixteenAndRefusesUnknownOrPendingResource()
        Dim publisher As New ExchangeKitPublisher("entry-1", ProducerId, Nothing, Nothing)
        Dim port As Integer = 0
        Assert.False(publisher.TryAcquireTunnelSlot(ResourceId, port))

        publisher.SeedPublishedForTest(ResourceId, "Photos", 2222, state:=ExchangeKitPublishedState.Pending)
        Assert.False(publisher.TryAcquireTunnelSlot(ResourceId, port))

        publisher.SeedPublishedForTest(ResourceId, "Photos", 2222, state:=ExchangeKitPublishedState.Published)
        For i As Integer = 1 To ExchangeKitPublisher.MaxTunnelsPerResource
            Assert.True(publisher.TryAcquireTunnelSlot(ResourceId, port))
            Assert.Equal(2222, port)
        Next
        Assert.Equal(ExchangeKitPublisher.MaxTunnelsPerResource, publisher.ActiveTunnels())
        Assert.False(publisher.TryAcquireTunnelSlot(ResourceId, port))

        publisher.ReleaseTunnelSlot(ResourceId)
        Assert.Equal(ExchangeKitPublisher.MaxTunnelsPerResource - 1, publisher.ActiveTunnels())
        Assert.True(publisher.TryAcquireTunnelSlot(ResourceId, port))
    End Sub

    ' ---- Packaged worker path and kit guard hygiene ---------------------------------------------------------

    <Fact>
    Public Sub PackagedWorkerPathResolvesBesideHostOutput()
        Assert.Equal(Path.Combine("C:\host", "fms-share-worker", "fms-share-worker.exe"),
                     ExchangeKitShareWorker.PackagedWorkerPath("C:\host"))
        Assert.EndsWith(Path.Combine("fms-share-worker", "fms-share-worker.exe"),
                        ExchangeKitShareWorker.PackagedWorkerPath())
    End Sub

    <Fact>
    Public Sub PublishSourceHasNoUserFacingStringsOrRawSecretLogs()
        Dim root As String = ExchangeWireTestKit.RepoRoot()
        Dim filePath As String = Path.Combine(root, "src", "ExchangeKit", "ExchangeKitPublish.vb")
        Dim text As String = File.ReadAllText(filePath)
        Assert.False(Regex.IsMatch(text, "\p{IsCyrillic}"), "ExchangeKitPublish.vb must not hold Cyrillic strings")
        Assert.DoesNotContain("Localization.", text)
        Assert.DoesNotContain("MessageBox", text)

        Dim forbidden As New Regex("(?i)(token|password|pairingcode|accessjson|\.access\b|deviceid|resourceid|shareid|tunnelid|fingerprint|\bpin\b)")
        For Each line As String In File.ReadAllLines(filePath)
            If Not line.Contains("_log.Invoke(") Then Continue For
            Dim cleaned As String = Regex.Replace(line, """([^""]|"""")*""", """""")
            cleaned = Regex.Replace(cleaned, "ExchangeIds\.ForLog\([^()]*\)", "ID")
            Assert.False(forbidden.IsMatch(cleaned), "unsafe log line: " & line)
        Next
    End Sub

    <Fact>
    Public Sub TryBuildRecordAndExchangeKitResourceExposeRecycleBin()
        Dim accessJson As String = ""
        Dim root As ExchangeKitServedRoot = Nothing
        Assert.True(ExchangeKitPublisher.BuildAccess(ReadyStatus("10.0.0.5"), "Photos", accessJson, root))
        Using producerKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate()
            Dim recordJson As String = ""
            Assert.True(ExchangeKitPublisher.TryBuildRecord(ResourceId, ProducerId, "Photos", "Photos",
                                                            accessJson, False, producerKey,
                                                            New List(Of ExchangeSealedRecipient) From {New ExchangeSealedRecipient(ProducerId, producerKey.Kem)},
                                                            New DateTime(2026, 12, 27, 17, 0, 0, DateTimeKind.Utc), recordJson, recycleBin:=True))
            Assert.Contains("""recycleBin"":true", recordJson, StringComparison.Ordinal)
            Assert.DoesNotContain("""access"":", recordJson, StringComparison.Ordinal)

            Dim rec As ExchangeResourceRecord = Nothing
            Assert.True(ExchangeRecordReader.TryReadResource(recordJson, rec))
            Assert.True(rec.RecycleBin)
            Dim listed As New ExchangeKitResource(rec, "PC", True)
            Assert.True(listed.RecycleBin)

            Dim plainRec As New ExchangeResourceRecord("{}", ResourceId, ProducerId, ExchangeWire.KindSftpShare, "Plain", ExchangeWire.PresenceOnline, "")
            Assert.False(New ExchangeKitResource(plainRec, "PC", True).RecycleBin)
        End Using
    End Sub

    <Fact>
    Public Sub PublishRequestAndExchangeKitResourceExposeDriveMetadataAndOmitForFolders()
        Dim accessJson As String = ""
        Dim root As ExchangeKitServedRoot = Nothing
        Assert.True(ExchangeKitPublisher.BuildAccess(ReadyStatus("10.0.0.5"), "Photos", accessJson, root))
        Dim req As New ExchangeKitPublishRequest With {
            .FolderName = "D",
            .DisplayName = "Films",
            .Drive = New ExchangeKitResourceDrive("d:\", "sz840gb", "fixed", 227633266688L, 901943132160L)
        }
        Assert.Equal("D", req.Drive.Letter)
        Using producerKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate()
            Dim driveJson As String = ""
            Assert.True(ExchangeKitPublisher.TryBuildRecord(ResourceId, ProducerId, "D", req.DisplayName,
                                                            accessJson, False, producerKey,
                                                            New List(Of ExchangeSealedRecipient) From {New ExchangeSealedRecipient(ProducerId, producerKey.Kem)},
                                                            New DateTime(2026, 12, 29, 8, 0, 0, DateTimeKind.Utc), driveJson,
                                                            recycleBin:=False, drive:=req.Drive.ToCore()))
            Assert.Contains("""drive"":{""letter"":""D"",""volumeLabel"":""sz840gb"",""driveType"":""fixed"",""freeBytes"":227633266688,""totalBytes"":901943132160}", driveJson, StringComparison.Ordinal)
            Assert.DoesNotContain("""access"":", driveJson, StringComparison.Ordinal)

            Dim rec As ExchangeResourceRecord = Nothing
            Assert.True(ExchangeRecordReader.TryReadResource(driveJson, rec))
            Dim listed As New ExchangeKitResource(rec, "PC", True)
            Assert.True(listed.IsDrive)
            Assert.NotNull(listed.Drive)
            Assert.Equal("D", listed.Drive.Letter)
            Assert.Equal("sz840gb", listed.Drive.VolumeLabel)
            Assert.Equal("fixed", listed.Drive.DriveType)
            Assert.Equal(227633266688L, listed.Drive.FreeBytes)
            Assert.Equal(901943132160L, listed.Drive.TotalBytes)

            Dim folderJson As String = ""
            Assert.True(ExchangeKitPublisher.TryBuildRecord(ResourceId, ProducerId, "Photos", "Photos",
                                                            accessJson, False, producerKey,
                                                            New List(Of ExchangeSealedRecipient) From {New ExchangeSealedRecipient(ProducerId, producerKey.Kem)},
                                                            New DateTime(2026, 12, 29, 8, 0, 0, DateTimeKind.Utc), folderJson))
            Assert.DoesNotContain("""drive"":", folderJson, StringComparison.Ordinal)
            Dim folderRec As ExchangeResourceRecord = Nothing
            Assert.True(ExchangeRecordReader.TryReadResource(folderJson, folderRec))
            Dim listedFolder As New ExchangeKitResource(folderRec, "PC", True)
            Assert.False(listedFolder.IsDrive)
            Assert.Null(listedFolder.Drive)
        End Using
    End Sub

End Class
#End If
