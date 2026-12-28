Option Strict On

Imports System.IO

' FMSWIN-0902: signs in (enroll) to a test exchange server and prints the account's devices.
'   ExchangeKit.SampleHost <connectionString> <login> <registryKeyPath> <secretsFolder>   (password on stdin)
' Exit codes: 0 = the list holds this device, 1 = failed, 2 = bad arguments.
Friend Module Program

    Friend Function Main(args As String()) As Integer
        Try
            If args.Length = 4 AndAlso args(0) = "--drive-config" Then
                Return CheckDriveConfigAsync(args(1), args(2), Path.GetFullPath(args(3))).GetAwaiter().GetResult()
            End If
            If (args.Length = 3 OrElse args.Length = 5) AndAlso args(0) = "--offline-smoke" Then
                Dim expectedVersion As String = ""
                If args.Length = 5 Then
                    If args(3) <> "--expect-version" Then Return 2
                    expectedVersion = args(4)
                End If
                Return RunOfflineSmokeAsync(args(1), Path.GetFullPath(args(2)), expectedVersion).GetAwaiter().GetResult()
            End If
            If args.Length = 5 AndAlso args(0) = "--share-worker" Then
                Return ServeOwnFolder(Path.GetFullPath(args(1)), Path.GetFullPath(args(2)), args(3), Path.GetFullPath(args(4)))
            End If
            If args.Length = 12 AndAlso args(0) = "--publish" Then
                Dim workerPath As String = If(args(1) = "-", ExchangeKitShareWorker.PackagedWorkerPath(), Path.GetFullPath(args(1)))
                Dim client = NewClient(args(7), Path.GetFullPath(args(8)), "resource-producer")
                Return PublishOwnFolderAsync(client, workerPath, Path.GetFullPath(args(2)), args(3), Path.GetFullPath(args(4)),
                                             args(5), args(6), Console.ReadLine(),
                                             Path.GetFullPath(args(9)), Path.GetFullPath(args(10)), Path.GetFullPath(args(11))).GetAwaiter().GetResult()
            End If
            If args.Length = 9 AndAlso args(0) = "--browse-published" Then
                Dim client = NewClient(args(5), Path.GetFullPath(args(6)))
                Return BrowsePublishedAsync(client, args(1), args(2), args(3), args(4), Console.ReadLine(),
                                            Path.GetFullPath(args(7)), Path.GetFullPath(args(8))).GetAwaiter().GetResult()
            End If
            If args.Length = 6 AndAlso args(0) = "--files" Then
                Dim client = NewClient(args(4), Path.GetFullPath(args(5)), "file-inbox")
                Return FilesAsync(client, args(1), args(2), args(3), Console.ReadLine(), Path.GetFullPath(args(5)) & "-received").GetAwaiter().GetResult()
            End If
            If args.Length = 6 AndAlso (args(0) = "--account" OrElse args(0) = "--changed-key") Then
                Dim client = NewClient(args(4), Path.GetFullPath(args(5)))
                If args(0) = "--changed-key" Then Return ChangedKeyAsync(client, args(2), args(3), Console.ReadLine()).GetAwaiter().GetResult()
                Return AccountAsync(client, args(1), args(2), args(3), Console.ReadLine(), Path.GetFullPath(args(5))).GetAwaiter().GetResult()
            End If
            If args.Length <> 4 Then
                Console.Error.WriteLine("usage: ExchangeKit.SampleHost <connectionString> <login> <registryKeyPath> <secretsFolder>  (password on stdin)")
                Console.Error.WriteLine("       ExchangeKit.SampleHost --drive-config <default|partial|complete> <registryKeyPath> <secretsFolder>")
                Console.Error.WriteLine("       ExchangeKit.SampleHost --offline-smoke <registryKeyPath> <secretsFolder> [--expect-version <version>]")
                Console.Error.WriteLine("       ExchangeKit.SampleHost --share-worker <workerExe> <dataDir> <pipeName> <folder>")
                Console.Error.WriteLine("       ExchangeKit.SampleHost --publish <workerExe|-> <dataDir> <pipeName> <folder> <connectionString> <login> <registryKeyPath> <secretsFolder> <readyFile> <stopFile> <goneFile>  (password on stdin)")
                Console.Error.WriteLine("       ExchangeKit.SampleHost --browse-published <resourceId> <expectedFile> <connectionString> <login> <registryKeyPath> <secretsFolder> <stopFile> <goneFile>  (password on stdin)")
                Console.Error.WriteLine("       ExchangeKit.SampleHost --account|--changed-key <controlAddr|-> <connectionString> <login> <registryKeyPath> <secretsFolder>  (password on stdin)")
                Console.Error.WriteLine("       ExchangeKit.SampleHost --files <controlAddr> <connectionString> <login> <registryKeyPath> <secretsFolder>  (password on stdin)")
                Return 2
            End If
            Return RunAsync(args(0), args(1), Console.ReadLine(), args(2), Path.GetFullPath(args(3))).GetAwaiter().GetResult()
        Catch ex As Exception
            Console.Error.WriteLine(ex.GetType().Name & ": " & ex.Message)
            Return 1
        End Try
    End Function

    ' FMSWIN-0921: the share worker through the package - its own pipe and data folder, one folder served.
    Private Function ServeOwnFolder(workerPath As String, dataDir As String, pipeName As String, folder As String) As Integer
        Dim worker As New ExchangeKitShareWorker(New ExchangeKitShareWorkerOptions With {
            .WorkerPath = workerPath, .DataDir = dataDir, .PipeName = pipeName})
        If worker.EnsureRunning() Is Nothing Then
            Console.Error.WriteLine("the worker did not answer")
            Return 1
        End If
        Dim shared_ = worker.SetSharedFolders({New ExchangeKitSharedFolder With {.Name = "sample", .HostPath = folder, .[ReadOnly] = True}})
        If Not shared_.Ok Then
            Console.Error.WriteLine("set folders: " & shared_.ErrorText)
            Return 1
        End If
        Dim started = worker.StartSharing()
        Dim state = started.Status
        If Not started.Ok OrElse state Is Nothing OrElse Not state.Running Then
            Console.Error.WriteLine($"start: {started.ErrorText} {state?.LastStartError}")
            Return 1
        End If
        ' the outcome is real only if the port speaks SSH
        Dim banner As String
        Using tcp As New Net.Sockets.TcpClient()
            tcp.Connect(Net.IPAddress.Loopback, state.ListenPort)
            tcp.ReceiveTimeout = 5000
            Using reader As New StreamReader(tcp.GetStream())
                banner = reader.ReadLine()
            End Using
        End Using
        Dim stopped = worker.StopSharing()
        Console.WriteLine($"  share worker: port={state.ListenPort} key={state.Fingerprint} banner={banner} stopped={stopped.Ok}")
        Return If(banner IsNot Nothing AndAlso banner.StartsWith("SSH-2.0", StringComparison.Ordinal) AndAlso stopped.Ok, 0, 1)
    End Function

    ' FMSWIN-0957: publish one folder of the host's own share worker, hold it until the second device lists files
    ' through the tunnel, then unpublish and clean up.
    Private Async Function PublishOwnFolderAsync(client As ExchangeKitClient, workerPath As String, dataDir As String,
                                                 pipeName As String, folder As String, connectionString As String,
                                                 login As String, password As String, readyFile As String,
                                                 stopFile As String, goneFile As String) As Task(Of Integer)
        Require(File.Exists(workerPath), "worker binary resolved at " & workerPath)
        Dim worker As New ExchangeKitShareWorker(New ExchangeKitShareWorkerOptions With {
            .WorkerPath = workerPath, .DataDir = dataDir, .PipeName = pipeName})
        Require(worker.EnsureRunning() IsNot Nothing, "publish worker answered")
        Dim setFolders = worker.SetSharedFolders({New ExchangeKitSharedFolder With {.Name = "sample", .HostPath = folder, .[ReadOnly] = True}})
        Require(setFolders.Ok, "publish worker set shared folders")
        Dim started = worker.StartSharing()
        Require(started.Ok AndAlso started.Status IsNot Nothing AndAlso started.Status.Running, "publish worker started sharing")
        Try
            Dim added = Await SignInAsync(client, ExchangeKitSignInInput.FromText(connectionString), login, password)
            Require(added.Outcome = ExchangeKitSignInOutcome.Added, "publisher signed in")
            Dim entry = client.ListEntries().Single()
            Dim published = Await client.PublishFolderAsync(entry.EntryId, worker,
                New ExchangeKitPublishRequest With {.FolderName = "sample", .DisplayName = "Kit Sample Folder"}, 15000)
            Require(published.Outcome = ExchangeKitPublishOutcome.Published AndAlso published.ResourceId.Length > 0,
                    "folder published (" & published.Outcome.ToString() & " " & published.RefusalReason & ")")
            Dim listed = client.ListPublished(entry.EntryId)
            Require(listed.Count = 1 AndAlso listed(0).ResourceId = published.ResourceId AndAlso
                    listed(0).FolderName = "sample" AndAlso listed(0).State = ExchangeKitPublishedState.Published,
                    "ListPublished holds the published resource")
            File.WriteAllText(readyFile, published.ResourceId)

            Dim deadline As Long = Environment.TickCount64 + 60000L
            While Not File.Exists(stopFile) AndAlso Environment.TickCount64 < deadline
                Await Task.Delay(200)
            End While
            Require(File.Exists(stopFile), "consumer signalled unpublish")

            Dim gone = Await client.UnpublishAsync(entry.EntryId, published.ResourceId, 15000)
            Require(gone.Outcome = ExchangeKitPublishOutcome.Unpublished AndAlso client.ListPublished(entry.EntryId).Count = 0,
                    "resource unpublished")
            Dim cleared = Await client.UnpublishAllAsync(entry.EntryId, 15000)
            Require(cleared.Outcome = ExchangeKitPublishOutcome.Unpublished, "UnpublishAllAsync idempotent")
            File.WriteAllText(goneFile, "gone")
            Await client.SignOutAsync(entry.EntryId, 15000)
            Return 0
        Finally
            Try
                worker.StopSharing()
            Catch
            End Try
        End Try
    End Function

    ' FMSWIN-0957: second device of the account lists the published folder, opens it over the tunnel, lists its files,
    ' signals unpublish, and confirms the folder disappears from the account's directory.
    Private Async Function BrowsePublishedAsync(client As ExchangeKitClient, resourceId As String, expectedFile As String,
                                                connectionString As String, login As String, password As String,
                                                stopFile As String, goneFile As String) As Task(Of Integer)
        Dim added = Await SignInAsync(client, ExchangeKitSignInInput.FromText(connectionString), login, password)
        Require(added.Outcome = ExchangeKitSignInOutcome.Added, "consumer signed in")
        Dim entry = client.ListEntries().Single()

        Dim found As ExchangeKitResource = Nothing
        Dim findDeadline As Long = Environment.TickCount64 + 15000L
        While found Is Nothing AndAlso Environment.TickCount64 < findDeadline
            Dim resources = Await client.ListResourcesAsync(entry.EntryId, 15000)
            found = resources.FirstOrDefault(Function(r) r.ResourceId = resourceId AndAlso r.IsOnline AndAlso r.CanOpen)
            If found Is Nothing Then Await Task.Delay(300)
        End While
        Require(found IsNot Nothing, "second device sees published resource online")

        Dim access As ExchangeKitAccess = Await client.GetResourceAccessAsync(entry.EntryId, resourceId, 15000)
        Using tunnel As ExchangeKitTunnel = client.OpenTunnel(entry.EntryId, resourceId)
            Using sftp As New Renci.SshNet.SftpClient(tunnel.Host, tunnel.Port, access.Username, access.Password)
                Dim pinned As Boolean = False
                AddHandler sftp.HostKeyReceived, Sub(sender, e)
                                                     Dim fp As String = "SHA256:" & Convert.ToBase64String(Security.Cryptography.SHA256.HashData(e.HostKey)).TrimEnd("="c)
                                                     pinned = String.Equals(fp, access.HostKeyFingerprint, StringComparison.Ordinal)
                                                     e.CanTrust = pinned
                                                 End Sub
                sftp.Connect()
                Require(pinned, "tunnel SFTP host key matched pinned fingerprint")
                Dim names = sftp.ListDirectory(access.RootPath).Select(Function(item) item.Name).ToList()
                Require(names.Contains(expectedFile, StringComparer.Ordinal), "listed expected file through tunnel: " & expectedFile)
                sftp.Disconnect()
            End Using
        End Using

        File.WriteAllText(stopFile, "stop")
        Dim goneDeadline As Long = Environment.TickCount64 + 15000L
        While Not File.Exists(goneFile) AndAlso Environment.TickCount64 < goneDeadline
            Await Task.Delay(200)
        End While
        Require(File.Exists(goneFile), "publisher finished unpublish")

        Dim stillListed As Boolean = True
        Dim vanishDeadline As Long = Environment.TickCount64 + 10000L
        While stillListed AndAlso Environment.TickCount64 < vanishDeadline
            Dim after = Await client.ListResourcesAsync(entry.EntryId, 15000)
            stillListed = after.Any(Function(r) r.ResourceId = resourceId)
            If stillListed Then Await Task.Delay(300)
        End While
        Require(Not stillListed, "second device sees published resource gone after unpublish")
        Await client.SignOutAsync(entry.EntryId, 15000)
        Return 0
    End Function

    Private Async Function CheckDriveConfigAsync(mode As String, registryKeyPath As String, secretsFolder As String) As Task(Of Integer)
        Dim host As New ExchangeKitHost With {
            .Product = "exchange-kit-sample", .RegistryKeyPath = registryKeyPath, .SecretsDirectory = secretsFolder}
        Dim clientId = Guid.NewGuid().ToString("N")
        Select Case mode
            Case "partial"
                host.DriveConfig = New ExchangeKitDriveConfig(clientId, Nothing)
            Case "complete"
                host.DriveConfig = New ExchangeKitDriveConfig(clientId, Guid.NewGuid().ToString("N"))
            Case "default"
                ' Exercise a host that omitted the optional configuration.
            Case Else
                Return 2
        End Select

        Dim client As New ExchangeKitClient(host)
        If client.IsDriveConfigured <> (mode = "complete") OrElse client.IsDriveSignedIn() Then Return 1
        Dim callbackCalled As Boolean = False
        Dim expectedConsent As Boolean = False
        Dim outcome = Await client.SignInToDriveAsync(
            Function(url)
                callbackCalled = True
                Dim query = New Uri(url).Query.TrimStart("?"c).Split("&"c).Select(AddressOf Uri.UnescapeDataString).ToArray()
                expectedConsent = query.Contains("client_id=" & clientId) AndAlso
                                  query.Where(Function(value) value.StartsWith("scope=", StringComparison.Ordinal)).SequenceEqual(
                                      {"scope=https://www.googleapis.com/auth/drive.appdata"}) AndAlso
                                  query.Contains("code_challenge_method=S256")
                Return False
            End Function, "")
        Dim expected = If(mode = "complete", ExchangeKitDriveSignInOutcome.NoBrowser, ExchangeKitDriveSignInOutcome.NotConfigured)
        If outcome <> expected OrElse callbackCalled <> (mode = "complete") Then Return 1
        If callbackCalled AndAlso Not expectedConsent Then Return 1
        If Await client.SignOutOfDriveAsync() Then Return 1
        Try
            Await client.ListDriveDevicesAsync()
            Return 1
        Catch ex As InvalidOperationException
            ' Discovery must refuse while signed out.
        End Try

        If Directory.Exists(secretsFolder) Then Return 1
        Console.WriteLine($"  drive config {mode}: {outcome}")
        Return 0
    End Function

    ' FMSWIN-1393: offline public-API smoke check exercising only APIs present in both baseline (0.15.0) and current releases.
    Private Async Function RunOfflineSmokeAsync(registryKeyPath As String, secretsFolder As String, expectedVersion As String) As Task(Of Integer)
        Dim kitAsm As Reflection.Assembly = GetType(ExchangeKitClient).Assembly
        Dim infoAttr As Reflection.AssemblyInformationalVersionAttribute =
            CType(Attribute.GetCustomAttribute(kitAsm, GetType(Reflection.AssemblyInformationalVersionAttribute)), Reflection.AssemblyInformationalVersionAttribute)
        Dim rawVersion As String = If(infoAttr IsNot Nothing, infoAttr.InformationalVersion, kitAsm.GetName().Version.ToString())
        If expectedVersion.Length > 0 Then
            Require(NormalizeVersion(rawVersion) = NormalizeVersion(expectedVersion),
                    $"loaded Sza.ExchangeKit version '{rawVersion}' matches expected '{expectedVersion}'")
        End If
        Console.WriteLine($"  loaded Sza.ExchangeKit: {rawVersion}")

        For Each driveMode As String In {"default", "partial", "complete"}
            Dim driveExit As Integer = Await CheckDriveConfigAsync(driveMode, registryKeyPath & "\drive-" & driveMode, Path.Combine(secretsFolder, "drive-" & driveMode))
            Require(driveExit = 0, "offline Drive configuration check passed for " & driveMode)
        Next

        Dim client As ExchangeKitClient = NewClient(registryKeyPath & "\dormant", Path.Combine(secretsFolder, "dormant"))
        Require(client.ListEntries().Count = 0, "dormant host lists zero entries")

        Dim goodInput As ExchangeKitSignInInput = ExchangeKitSignInInput.FromText(
            "FMSEXCH1:x=exchange.example.test%3A8443&fp=SHA256%3AUl2rC03A44auS8B7ibLjJaAApHooIx%2F4R%2BSSgDTXUtY&n=Home+Server&u=alice")
        Require(goodInput.IsUsable AndAlso goodInput.Server = "exchange.example.test:8443", "valid FMSEXCH1 input parsed")
        Require(Not ExchangeKitSignInInput.FromText("invalid-connection-text").IsUsable, "invalid connection text refused")

        Dim manifestJson As String = "{""packetId"":""p-compat-1"",""schemaVersion"":2,""createdAtEpochMs"":1798300000000," &
            """senderDeviceName"":""Home PC"",""targetDeviceName"":null,""payloadKind"":""FILES"",""fileNames"":[""photo.jpg""]," &
            """files"":[{""name"":""photo.jpg"",""size"":128,""mimeType"":""image/jpeg""}],""totalSizeBytes"":128,""ttlDays"":7,""ttlSeconds"":600,""status"":""PENDING""}"
        Dim decoded As ExchangeKitDriveManifest = ExchangeKitDriveManifest.Decode(Text.Encoding.UTF8.GetBytes(manifestJson))
        Require(decoded.IsRead AndAlso decoded.PayloadKind = "FILES" AndAlso decoded.Files.Count = 1, "FILES v2 manifest decoded")

        Dim workerPath As String = ExchangeKitShareWorker.PackagedWorkerPath()
        Require(Not String.IsNullOrWhiteSpace(workerPath) AndAlso workerPath.EndsWith("fms-share-worker.exe", StringComparison.OrdinalIgnoreCase),
                "PackagedWorkerPath resolved")

        Console.WriteLine("  offline smoke: ok")
        Return 0
    End Function

    Private Function NormalizeVersion(raw As String) As String
        If String.IsNullOrWhiteSpace(raw) Then Return ""
        Dim trimmed As String = raw.Trim()
        Dim plusIdx As Integer = trimmed.IndexOf("+"c)
        If plusIdx >= 0 Then trimmed = trimmed.Substring(0, plusIdx)
        Dim parts As String() = trimmed.Split("."c)
        Dim normalized As New List(Of String)(parts.Length)
        For Each p As String In parts
            Dim s As String = p.TrimStart("0"c)
            normalized.Add(If(s.Length > 0, s, "0"))
        Next
        Return String.Join(".", normalized)
    End Function

    Private Function NewClient(registryKeyPath As String, secretsFolder As String, ParamArray moreRoles As String()) As ExchangeKitClient
        Return New ExchangeKitClient(New ExchangeKitHost With {
            .Product = "exchange-kit-sample",
            .Roles = {"resource-consumer"}.Concat(moreRoles).ToArray(),
            .RegistryKeyPath = registryKeyPath,
            .SecretsDirectory = secretsFolder,
            .Log = Sub(line) Console.Error.WriteLine(line)})
    End Function

    Private Async Function SignInAsync(client As ExchangeKitClient, input As ExchangeKitSignInInput, login As String,
                                       password As String) As Task(Of ExchangeKitSignInResult)
        ' the server checks at most one password a second
        Await Task.Delay(1100)
        Dim result = Await client.SignInAsync(input, login, password, Environment.MachineName & " (kit sample)")
        Console.WriteLine($"  sign-in {result.Outcome} failure={result.Failure} reason={result.RefusalReason}")
        Return result
    End Function

    Private Sub Require(condition As Boolean, what As String)
        If Not condition Then Throw New InvalidOperationException("expected: " & what)
        Console.WriteLine("  ok: " & what)
    End Sub

    Private Async Function AsksAgainAsync(client As ExchangeKitClient, entryId As String) As Task(Of ExchangeKitSignInRequiredException)
        Try
            Await client.ListDevicesAsync(entryId, 15000)
            Return Nothing
        Catch ex As ExchangeKitSignInRequiredException
            Return ex
        End Try
    End Function

    ' FMSWIN-0939: a file each way with the fixture peer - it sends to this host, then this host sends to it.
    Private Async Function FilesAsync(client As ExchangeKitClient, controlAddr As String, connectionString As String,
                                      login As String, password As String, folder As String) As Task(Of Integer)
        Dim added = Await SignInAsync(client, ExchangeKitSignInInput.FromText(connectionString), login, password)
        Require(added.Outcome = ExchangeKitSignInOutcome.Added, "signed in with the file-inbox role")
        Dim entry = client.ListEntries().Single()
        Directory.CreateDirectory(folder)
        Using http As New Net.Http.HttpClient()
            Const greeting As String = "hello from the peer"
            Dim order = Text.Json.JsonSerializer.Serialize(New Dictionary(Of String, String) From {
                {"toDeviceId", entry.DeviceId}, {"name", "from-peer.txt"}, {"text", greeting}})
            Using body As New Net.Http.StringContent(order, Text.Encoding.UTF8, "application/json")
                Using response = Await http.PostAsync("http://" & controlAddr & "/files/send", body)
                    response.EnsureSuccessStatusCode()
                End Using
            End Using
            Dim received = Await client.ReceiveFilesAsync(entry.EntryId, Path.Combine(folder, "in"), 15000)
            Require(received.Outcome = ExchangeKitReceiveOutcome.Done AndAlso received.Files.Count = 1 AndAlso
                    received.Files(0).Acknowledged, "one transfer received and acknowledged")
            Dim saved = received.Files(0).FilePaths.Single()
            Require(File.ReadAllText(saved) = greeting, "the file on disk holds what the peer sent")
            Console.WriteLine($"  received: {saved} from {received.Files(0).SourceDeviceName}")

            Dim outgoing = Path.Combine(folder, "to-peer.bin")
            File.WriteAllBytes(outgoing, Security.Cryptography.RandomNumberGenerator.GetBytes(200000))
            Dim peer = (Await client.ListDevicesAsync(entry.EntryId, 15000)).Single(
                Function(d) d.CanReceiveFiles AndAlso d.Name = "Conformance Fixture Peer")
            Dim sent = Await client.SendFilesAsync(entry.EntryId, peer.DeviceId, {outgoing}, 15000, 30)
            Require(sent.Outcome = ExchangeKitSendOutcome.Delivered, "the peer took the file sent to it")
            Using listed = Text.Json.JsonDocument.Parse(Await http.GetStringAsync("http://" & controlAddr & "/files"))
                Dim entryFile = listed.RootElement.GetProperty("files").EnumerateArray().Single(Function(f) f.GetProperty("name").GetString() = "to-peer.bin")
                Require(entryFile.GetProperty("size").GetInt64() = 200000L,
                        "the peer lists its name and size")
            End Using
        End Using
        Await client.SignOutAsync(entry.EntryId, 15000)
        Return 0
    End Function

    ' FMSWIN-0925: every input kind, the typed outcomes, the stored entries, a revoked device and sign-out.
    Private Async Function AccountAsync(client As ExchangeKitClient, controlAddr As String, connectionString As String,
                                        login As String, password As String, secretsFolder As String) As Task(Of Integer)
        Require(client.ListEntries().Count = 0, "a new host is signed out")
        Require(Not ExchangeKitSignInInput.FromText("not a string at all").IsUsable, "junk text is refused")
        Dim junk = Await client.SignInAsync(ExchangeKitSignInInput.FromText("FMSEXCH1:?"), login, password, "sample")
        Require(junk.Outcome = ExchangeKitSignInOutcome.InputRefused AndAlso junk.Input.ReasonToken.Length > 0, "a damaged string is InputRefused with its reason")

        Directory.CreateDirectory(secretsFolder)
        Dim invitation As String = Path.Combine(secretsFolder, "server.fmsexch")
        File.WriteAllText(invitation, connectionString)
        Dim fromFile = ExchangeKitSignInInput.FromFile(invitation)
        Require(fromFile.IsUsable AndAlso fromFile.Server.Length > 0, "the invitation file is read")

        Dim picture As Byte()
        Dim writer As New ZXing.Windows.Compatibility.BarcodeWriter With {
            .Format = ZXing.BarcodeFormat.QR_CODE, .Options = New ZXing.Common.EncodingOptions With {.Width = 600, .Height = 600}}
        Using bitmap = writer.Write(connectionString)
            Using stream As New MemoryStream()
                bitmap.Save(stream, Drawing.Imaging.ImageFormat.Png)
                picture = stream.ToArray()
            End Using
        End Using
        Dim fromPicture = ExchangeKitSignInInput.FromPicture(picture)
        Require(fromPicture.IsUsable AndAlso fromPicture.Server = fromFile.Server, "the QR picture is read")

        Dim wrong = Await SignInAsync(client, fromFile, login, password & "x")
        Require(wrong.Outcome = ExchangeKitSignInOutcome.JoinFailed AndAlso wrong.RefusalReason = "bad-credentials", "a wrong password is bad-credentials")
        Dim added = Await SignInAsync(client, fromFile, login, password)
        Require(added.Outcome = ExchangeKitSignInOutcome.Added, "signed in from the invitation file")
        Dim again = Await SignInAsync(client, fromPicture, login, password)
        Require(again.EntryId = added.EntryId, "signing in again from the picture keeps the entry")

        Dim entry = client.ListEntries().Single()
        Require(entry.EntryId = added.EntryId AndAlso entry.DeviceId.Length > 0 AndAlso entry.ServerLabel.Length > 0 AndAlso
                entry.DeviceName.Length > 0 AndAlso Not entry.NeedsSignIn, "the entry is listed")
        Require((Await client.ListDevicesAsync(entry.EntryId, 15000)).Any(Function(d) d.IsThisDevice), "the device list holds this device")

        Using http As New Net.Http.HttpClient()
            Using body As New Net.Http.StringContent("{""revokeDevices"":true}", Text.Encoding.UTF8, "application/json")
                Using response = Await http.PostAsync("http://" & controlAddr & "/reset", body)
                    response.EnsureSuccessStatusCode()
                End Using
            End Using
        End Using
        Dim revoked = Await AsksAgainAsync(client, entry.EntryId)
        Require(revoked IsNot Nothing AndAlso revoked.Reason = ExchangeKitSignInRequiredReason.DeviceRevoked, "a revoked device asks again: DeviceRevoked")
        Require(client.ListEntries().Single().NeedsSignIn, "the revoked entry needs a sign-in")
        Require((Await SignInAsync(client, fromFile, login, password)).EntryId = entry.EntryId, "signed in again after the revocation")

        Dim left = Await client.SignOutAsync(entry.EntryId, 15000)
        Require(left.ServerTold AndAlso client.ListEntries().Count = 0, "signed out, the server told")
        Require(Not Directory.Exists(Path.Combine(secretsFolder, "entries", entry.EntryId)), "the token and the key are deleted")

        ' left signed in for the changed-key step
        Require((Await SignInAsync(client, ExchangeKitSignInInput.FromText(connectionString), login, password)).Outcome = ExchangeKitSignInOutcome.Added,
                "signed in from the connection string")
        Return 0
    End Function

    ' FMSWIN-0925: the same address now presents another certificate. The old string and the stored entry are used.
    Private Async Function ChangedKeyAsync(client As ExchangeKitClient, connectionString As String, login As String,
                                           password As String) As Task(Of Integer)
        Dim entry = client.ListEntries().Single()
        Dim asks = Await AsksAgainAsync(client, entry.EntryId)
        Require(asks IsNot Nothing AndAlso asks.Reason = ExchangeKitSignInRequiredReason.ServerKeyChanged, "a changed server key asks again: ServerKeyChanged")
        Dim refused = Await SignInAsync(client, ExchangeKitSignInInput.FromText(connectionString), login, password)
        Require(refused.Outcome = ExchangeKitSignInOutcome.PinMismatch AndAlso refused.ExpectedFingerprint.Length > 0 AndAlso
                refused.SeenFingerprint.Length > 0 AndAlso refused.ExpectedFingerprint <> refused.SeenFingerprint, "PinMismatch with both fingerprints")
        Dim left = Await client.SignOutAsync(entry.EntryId, 15000)
        Require(Not left.ServerTold AndAlso client.ListEntries().Count = 0, "signed out without a server to tell")
        Return 0
    End Function

    Private Async Function RunAsync(connectionString As String, login As String, password As String,
                                    registryKeyPath As String, secretsFolder As String) As Task(Of Integer)
        Dim client As ExchangeKitClient = NewClient(registryKeyPath, secretsFolder)
        Dim entryId As String = (Await SignInAsync(client, ExchangeKitSignInInput.FromText(connectionString), login, password)).EntryId
        If entryId.Length = 0 Then Return 1
        Dim devices As IReadOnlyList(Of ExchangeKitDevice)
        Using hold As ExchangeKitConnectionHold = Await client.HoldConnectionAsync(entryId)
            devices = Await client.ListDevicesAsync(entryId, 15000)
            Console.WriteLine($"  hold active={hold.IsHeld} state={client.GetConnectionState(entryId)}")
            Await hold.StopAsync()
        End Using

        For Each device As ExchangeKitDevice In devices
            Console.WriteLine($"{If(device.IsThisDevice, "*", " ")} {device.Name}  [{device.Product}]  {device.Presence}")
        Next
        ' FMSWIN-0916: resource browsing - list, access, PIN answers, tunnel
        For Each resource As ExchangeKitResource In Await client.ListResourcesAsync(entryId, 15000)
            Console.WriteLine($"  folder {resource.Name}  [{resource.DeviceName}]  online={resource.IsOnline} pin={resource.RequiresPin}")
            If Not resource.CanOpen OrElse Not resource.IsOnline Then Continue For
            Dim access As ExchangeKitAccess = Await client.GetResourceAccessAsync(entryId, resource.ResourceId, 15000)
            Dim answers = access.AnswerPinPrompts({"Resource", "Password", "PIN"}, "0000")
            Using tunnel As ExchangeKitTunnel = client.OpenTunnel(entryId, resource.ResourceId)
                Console.WriteLine($"    direct={String.Join(",", access.Hosts)}:{access.Port} root={access.RootPath} key={access.HostKeyFingerprint} tunnel={tunnel.Host}:{tunnel.Port} pinAnswers={answers IsNot Nothing} failure={tunnel.LastFailure}")
            End Using
        Next
        ' FMSWIN-0917: targeted file delivery - this program's own file to the first device that takes files
        Dim target As ExchangeKitDevice = devices.FirstOrDefault(Function(d) d.CanReceiveFiles)
        If target IsNot Nothing Then
            Dim sent As ExchangeKitSendResult = Await client.SendFilesAsync(entryId, target.DeviceId, {Environment.ProcessPath}, 15000)
            Console.WriteLine($"  send to {target.Name}: {sent.Outcome} files={sent.FileCount} bytes={sent.TotalBytes} reason={sent.RefusalReason}")
            If sent.Outcome <> ExchangeKitSendOutcome.Stored Then Return 1
        End If

        ' FMSWIN-0918: clipboard - send a text and take it back, then a picture and a file
        Dim put As ExchangeKitClipboardResult = Await client.SendClipboardTextAsync(entryId, "kit sample", 15000)
        Dim got As ExchangeKitClipboardResult = Await client.GetClipboardAsync(entryId, Path.Combine(secretsFolder, "received"), 15000)
        Console.WriteLine($"  clipboard send={put.Outcome} {put.RefusalReason} get={got.Outcome} kind={got.Kind} from={got.SourceDeviceName} match={got.Text = "kit sample"}")
        If put.Outcome = ExchangeKitClipboardOutcome.Done Then
            Dim picture As ExchangeKitClipboardResult = Await client.SendClipboardImageAsync(entryId, {CByte(1), CByte(2)}, 15000)
            Dim sentFile As ExchangeKitClipboardResult = Await client.SendClipboardFileAsync(entryId, Environment.ProcessPath, 15000)
            Console.WriteLine($"  clipboard image={picture.Outcome} file={sentFile.Outcome}")
            If got.Outcome <> ExchangeKitClipboardOutcome.Done Then Return 1
        End If

        ' FMSWIN-0919: remote commands - this host's own declared one, then the account's other devices
        Dim options As New ExchangeKitListenerOptions With {
            .Version = "1",
            .Confirm = Function(question, ct) Task.FromResult(False),
            .Commands = {New ExchangeKitHostCommand With {
                .Name = "sample ping", .Summary = "Answers.", .Risk = ExchangeKitCommandRisk.Safe,
                .Args = {New ExchangeKitCommandArg With {.Name = "text"}},
                .Run = Function(request, ct) Task.FromResult(ExchangeKitCommandReply.Done(request.ArgsJson))}}}
        Using listener As ExchangeKitCommandListener = Await client.StartListeningAsync(entryId, options, 15000)
            Console.WriteLine($"  listening declared={listener.IsDeclared}")
            For Each controller As ExchangeKitController In listener.ListControllers()
                Console.WriteLine($"  controller {controller.Name} allowed={controller.IsAllowed}")
                If listener.Allow(controller.DeviceId) Then
                    listener.SetAccess(controller.DeviceId, "sample ping", ExchangeKitCommandAccess.Ask)
                    listener.Remove(controller.DeviceId)
                End If
            Next
            For Each other As ExchangeKitCommandTarget In Await client.ListCommandTargetsAsync(entryId, 15000)
                If Not other.CanAsk OrElse Not other.IsOnline Then Continue For
                Dim offered = Await client.GetRemoteCommandsAsync(entryId, other.DeviceId, 15000)
                Dim status As ExchangeKitRemoteCommand = offered.FirstOrDefault(Function(c) c.Name = "status" AndAlso c.IsAllowed)
                If status Is Nothing Then Continue For
                Dim answer As ExchangeKitCommandResult = Await client.RunCommandAsync(entryId, other.DeviceId, status.Name, "", 15000, status)
                Console.WriteLine($"  {other.Name} status: {answer.Status} exit={answer.ExitCode} {answer.Reason}")
            Next
            Await listener.StopAsync()
        End Using

        Return If(devices.Any(Function(d) d.IsThisDevice), 0, 1)
    End Function

End Module
