Option Strict On

Imports System
Imports System.Collections.Generic
Imports System.Diagnostics
Imports System.IO
Imports System.Linq
Imports System.Net
Imports System.Net.Sockets
Imports System.Text
Imports System.Text.Json
Imports System.Threading
Imports System.Threading.Tasks
Imports Microsoft.Win32
Imports Xunit

''' <summary>FMSWIN-1289: live integration tests driving Sza.ExchangeKit hosts through a real disposable
''' fms-exchange-server instance (plus old-server compatibility stub), proving all 5 personal-circle cases.</summary>
<Collection("Exchange device host")>
Public Class ExchangeKitCircleLiveTests
    Implements IDisposable

    Private ReadOnly _savedHost As IExchangeHost
    Private ReadOnly _workDir As String
    Private ReadOnly _regKeys As New List(Of String)()
    Private ReadOnly _token As String
    Private _serverProc As Process
    Private _serverEndpoint As String
    Private _serverFp As String
    Private Const AccountLogin As String = "alice"
    Private Const AccountPassword As String = "CircleLive-Test-99!"
    Private Shared ReadOnly _serverExeGate As New Object()
    Private Shared _cachedServerExe As String = ""

    Public Sub New()
        _savedHost = ExchangeHost.Current
        _token = Guid.NewGuid().ToString("N").Substring(0, 10)
        _workDir = Path.Combine(Path.GetTempPath(), "fmswin-1289-live-" & _token)
        Directory.CreateDirectory(_workDir)
    End Sub

    Public Sub Dispose() Implements IDisposable.Dispose
        ExchangeHost.Current = _savedHost
        StopServer()
        For Each reg In _regKeys
            Try
                Registry.CurrentUser.DeleteSubKeyTree(reg, throwOnMissingSubKey:=False)
            Catch
            End Try
        Next
        Try
            If Directory.Exists(_workDir) Then Directory.Delete(_workDir, True)
        Catch
        End Try
    End Sub

    Private Function CreateClient(label As String, Optional roles As String() = Nothing) As ExchangeKitClient
        Dim regPath As String = "Software\SZA\FastMediaSorter_KitCircle_" & _token & "_" & label
        If Not _regKeys.Contains(regPath) Then _regKeys.Add(regPath)
        Dim secrets As String = Path.Combine(_workDir, "secrets-" & label)
        Directory.CreateDirectory(secrets)
        Dim client As New ExchangeKitClient(New ExchangeKitHost With {
            .Product = "kit-circle-" & label,
            .Roles = If(roles, New String() {"resource-consumer", "file-inbox"}),
            .RegistryKeyPath = regPath,
            .SecretsDirectory = secrets
        })
        client.LocalHandoverPipeName = "fms-circle-live-unused-" & _token
        Return client
    End Function

    ''' <summary>Simulates a cold process restart over the same registry key and DPAPI secrets folder (empty in-memory processor caches).</summary>
    Private Function ReopenClient(label As String, Optional roles As String() = Nothing) As ExchangeKitClient
        Return CreateClient(label, roles)
    End Function

    Private Function SecretsDirFor(label As String) As String
        Return Path.Combine(_workDir, "secrets-" & label)
    End Function

    Private Shared Function FindFreePort() As Integer
        Dim l As New TcpListener(IPAddress.Loopback, 0)
        l.Start()
        Dim port As Integer = CType(l.LocalEndpoint, IPEndPoint).Port
        l.Stop()
        Return port
    End Function

    Private Shared Function LocateOrBuildServerExe(workDir As String) As String
        Dim envExe As String = Environment.GetEnvironmentVariable("FMS_EXCHANGE_TEST_SERVER_EXE")
        If Not String.IsNullOrWhiteSpace(envExe) AndAlso File.Exists(envExe) Then Return envExe

        SyncLock _serverExeGate
            If _cachedServerExe.Length > 0 AndAlso File.Exists(_cachedServerExe) Then Return _cachedServerExe

            Dim repoRoot As String = ExchangeWireTestKit.RepoRoot()
            Dim cacheDir As String = Path.Combine(Path.GetTempPath(), "fmswin-1289-srv-bin-" & Environment.ProcessId.ToString())
            Directory.CreateDirectory(cacheDir)
            Dim outExe As String = Path.Combine(cacheDir, "fms-exchange-server.exe")
            Dim goExe As String = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Go", "bin", "go.exe")
            If Not File.Exists(goExe) Then goExe = "go"
            Dim psi As New ProcessStartInfo(goExe, "build -buildvcs=false -o """ & outExe & """ ./cmd/fms-exchange-server") With {
                .WorkingDirectory = Path.Combine(repoRoot, "exchange-server"),
                .UseShellExecute = False,
                .RedirectStandardOutput = True,
                .RedirectStandardError = True,
                .CreateNoWindow = True
            }
            psi.Environment("GOARCH") = "amd64"
            psi.Environment("CGO_ENABLED") = "0"
            Using p As Process = Process.Start(psi)
                Dim stdoutTask As Task(Of String) = p.StandardOutput.ReadToEndAsync()
                Dim stderrTask As Task(Of String) = p.StandardError.ReadToEndAsync()
                If Not p.WaitForExit(120000) Then
                    Try
                        p.Kill(True)
                    Catch
                    End Try
                    Throw New TimeoutException("Timed out building fms-exchange-server")
                End If
                Dim stdoutText As String = stdoutTask.GetAwaiter().GetResult()
                Dim errOut As String = stderrTask.GetAwaiter().GetResult()
                If p.ExitCode <> 0 OrElse Not File.Exists(outExe) Then
                    Throw New InvalidOperationException("Failed to build fms-exchange-server: " & errOut & " " & stdoutText)
                End If
            End Using
            _cachedServerExe = outExe
            Return outExe
        End SyncLock
    End Function

    Private Shared Function RunServerCmd(exe As String, args As String, Optional stdinText As String = Nothing) As String
        Dim psi As New ProcessStartInfo(exe, args) With {
            .UseShellExecute = False,
            .RedirectStandardInput = stdinText IsNot Nothing,
            .RedirectStandardOutput = True,
            .RedirectStandardError = True,
            .CreateNoWindow = True
        }
        Using p As Process = Process.Start(psi)
            If stdinText IsNot Nothing Then
                p.StandardInput.WriteLine(stdinText)
                p.StandardInput.WriteLine(stdinText)
                p.StandardInput.Close()
            End If
            Dim stdoutTask As Task(Of String) = p.StandardOutput.ReadToEndAsync()
            Dim stderrTask As Task(Of String) = p.StandardError.ReadToEndAsync()
            If Not p.WaitForExit(30000) Then
                Try
                    p.Kill(True)
                Catch
                End Try
                Throw New TimeoutException($"fms-exchange-server {args} timed out after 30s")
            End If
            Dim stdout As String = stdoutTask.GetAwaiter().GetResult()
            Dim stderr As String = stderrTask.GetAwaiter().GetResult()
            If p.ExitCode <> 0 Then
                Throw New InvalidOperationException($"fms-exchange-server {args} exited {p.ExitCode}: {stderr} {stdout}")
            End If
            Return stdout.Trim()
        End Using
    End Function

    Private Sub StartRealServer()
        Dim exe As String = LocateOrBuildServerExe(_workDir)
        Dim dataDir As String = Path.Combine(_workDir, "server-data")
        Directory.CreateDirectory(dataDir)
        Dim cfgPath As String = Path.Combine(dataDir, "config.json")
        Dim port As Integer = FindFreePort()
        _serverEndpoint = "127.0.0.1:" & port.ToString()

        RunServerCmd(exe, $"set-listen --config ""{cfgPath}"" {_serverEndpoint}")
        RunServerCmd(exe, $"account add {AccountLogin} --config ""{cfgPath}""", AccountPassword)
        Dim cfgNode As System.Text.Json.Nodes.JsonObject = CType(System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(cfgPath)), System.Text.Json.Nodes.JsonObject)
        Dim limitsNode As System.Text.Json.Nodes.JsonObject = TryCast(cfgNode("limits"), System.Text.Json.Nodes.JsonObject)
        If limitsNode Is Nothing Then
            limitsNode = New System.Text.Json.Nodes.JsonObject()
            cfgNode("limits") = limitsNode
        End If
        limitsNode("codesPerAccount") = 32
        limitsNode("pairingRequestRate") = New System.Text.Json.Nodes.JsonObject From {
            {"perMinute", 120},
            {"burst", 120}
        }
        limitsNode("connectionRate") = New System.Text.Json.Nodes.JsonObject From {
            {"perMinute", 600},
            {"burst", 200}
        }
        File.WriteAllText(cfgPath, cfgNode.ToJsonString())

        Dim psi As New ProcessStartInfo(exe, $"serve --config ""{cfgPath}""") With {
            .UseShellExecute = False,
            .RedirectStandardOutput = True,
            .RedirectStandardError = True,
            .CreateNoWindow = True
        }
        _serverProc = Process.Start(psi)
        AddHandler _serverProc.OutputDataReceived, Sub(s, e)
                                                   End Sub
        AddHandler _serverProc.ErrorDataReceived, Sub(s, e)
                                                  End Sub
        _serverProc.BeginOutputReadLine()
        _serverProc.BeginErrorReadLine()
        Dim deadline As Long = Environment.TickCount64 + 30000L
        Dim ready As Boolean = False
        While Environment.TickCount64 < deadline
            If _serverProc.HasExited Then Throw New InvalidOperationException("fms-exchange-server exited early with code " & _serverProc.ExitCode)
            Try
                Using tcp As New TcpClient()
                    tcp.Connect(IPAddress.Loopback, port)
                    ready = True
                    Exit While
                End Using
            Catch
                Thread.Sleep(100)
            End Try
        End While
        If Not ready Then Throw New TimeoutException("fms-exchange-server did not start listening on " & _serverEndpoint)
        Dim certInfo As ExchangeCertificateInfo = ExchangeTlsTransport.ProbeAsync("127.0.0.1", port, CancellationToken.None).GetAwaiter().GetResult()
        _serverFp = certInfo.Fingerprint
        Assert.True(ExchangeTrust.IsFingerprint(_serverFp), "invalid probed server fingerprint: " & _serverFp)
    End Sub

    Private Sub StopServer()
        If _serverProc IsNot Nothing Then
            Try
                If Not _serverProc.HasExited Then _serverProc.Kill(True)
                _serverProc.WaitForExit(5000)
            Catch
            End Try
            _serverProc.Dispose()
            _serverProc = Nothing
        End If
    End Sub

    Private Async Function SignInPasswordAsync(client As ExchangeKitClient, deviceName As String) As Task(Of ExchangeKitEntry)
        Dim conn As ExchangeConnectionStringResult = ExchangeConnectionString.Build(_serverEndpoint, _serverFp, "", AccountLogin)
        Assert.True(conn.Succeeded)
        Dim refusal As ExchangeConnectionStringResult = Nothing
        Dim text As String = ExchangeConnectionString.Format(conn.Value, refusal)
        Dim res As ExchangeKitSignInResult = Await client.SignInAsync(ExchangeKitSignInInput.FromText(text), AccountLogin, AccountPassword, deviceName)
        Assert.Equal(ExchangeKitSignInOutcome.Added, res.Outcome)
        Return client.ListEntries().Single(Function(e) e.EntryId = res.EntryId)
    End Function

    ''' <summary>Executes all 5 required live scenarios against a real disposable fms-exchange-server plus an old-server stub.</summary>
    <Fact>
    Public Async Function Live_two_host_personal_circle_proves_all_five_cases() As Task
        StartRealServer()

        ' ==== Case 1: Two kit hosts link via FMSLINK1: with ZERO password typed ====
        Dim hostA As ExchangeKitClient = CreateClient("A")
        Dim hostB As ExchangeKitClient = CreateClient("B")
        Dim entryA As ExchangeKitEntry = Await SignInPasswordAsync(hostA, "Host-A")
        Dim statusA0 As ExchangeKitCircleStatus = Await hostA.EnsureCircleAsync(entryA.EntryId, 20000)
        Assert.True(statusA0.IsActive)
        Assert.Equal(1UI, statusA0.Epoch)

        Dim joinResB As ExchangeKitCircleJoinResult = Nothing
        Dim entryBId As String = ""
        Using invite As ExchangeKitCircleLinkInvite = Await hostA.CreateCircleLinkAsync(entryA.EntryId, 20000)
            Assert.StartsWith("FMSLINK1:", invite.LinkText, StringComparison.Ordinal)
            Using linkInput As ExchangeKitCircleLinkInput = ExchangeKitCircleLinkInput.FromText(invite.LinkText)
                Assert.True(linkInput.IsUsable)
                Dim joinTask As Task(Of ExchangeKitCircleJoinResult) = hostB.JoinCircleByLinkAsync(linkInput, "Host-B", 30000)
                Dim invWait As ExchangeKitCircleJoinResult = Await invite.WaitForJoinAsync(30000)
                Assert.True(invWait.Succeeded, "inviter wait failed: " & invWait.Outcome.ToString() & " " & invWait.RefusalReason)
                joinResB = Await joinTask
                Assert.True(joinResB.Succeeded, "joiner failed: " & joinResB.Outcome.ToString() & " " & joinResB.RefusalReason)
                entryBId = joinResB.EntryId
            End Using
        End Using
        Dim entryB As ExchangeKitEntry = hostB.ListEntries().Single(Function(e) e.EntryId = entryBId)

        Dim listA As IReadOnlyList(Of ExchangeKitMyDevice) = Await hostA.ListMyDevicesAsync(entryA.EntryId, 20000)
        Dim listB As IReadOnlyList(Of ExchangeKitMyDevice) = Await hostB.ListMyDevicesAsync(entryB.EntryId, 20000)
        Assert.Contains(listA, Function(d) d.DeviceId = entryB.DeviceId AndAlso d.Status = ExchangeKitMyDeviceStatus.LinkedMember AndAlso d.IsLinked)
        Assert.Contains(listB, Function(d) d.DeviceId = entryA.DeviceId AndAlso d.Status = ExchangeKitMyDeviceStatus.LinkedMember AndAlso d.IsLinked)

        ' ==== Case 2: Device added by server alone (no circleSecret) is NOT trusted, linked, or sealed to ====
        Dim rogue As ExchangeKitClient = CreateClient("Rogue")
        Dim entryRogue As ExchangeKitEntry = Await SignInPasswordAsync(rogue, "Rogue-ServerAdded")
        Dim listAWithRogue As IReadOnlyList(Of ExchangeKitMyDevice) = Await hostA.ListMyDevicesAsync(entryA.EntryId, 20000)
        Dim rogueRow As ExchangeKitMyDevice = listAWithRogue.Single(Function(d) d.DeviceId = entryRogue.DeviceId)
        Assert.False(rogueRow.IsLinked)
        Assert.NotEqual(ExchangeKitMyDeviceStatus.LinkedMember, rogueRow.Status)

        Dim sealRecips As IReadOnlyList(Of String) = Await hostA.GetCircleSealRecipientsAsync(entryA.EntryId, 20000, includeSelf:=False)
        Assert.Contains(entryB.DeviceId, sealRecips)
        Assert.DoesNotContain(entryRogue.DeviceId, sealRecips)

        ' ==== Case 3: Removed device opens nothing and offline third member adopts E+1 on reconnect ====
        Dim hostC As ExchangeKitClient = CreateClient("C")
        Dim entryCId As String = ""
        Using inviteC As ExchangeKitCircleLinkInvite = Await hostA.CreateCircleLinkAsync(entryA.EntryId, 20000)
            Using linkInputC As ExchangeKitCircleLinkInput = ExchangeKitCircleLinkInput.FromText(inviteC.LinkText)
                Dim joinTaskC = hostC.JoinCircleByLinkAsync(linkInputC, "Host-C", 30000)
                Assert.True((Await inviteC.WaitForJoinAsync(30000)).Succeeded)
                Dim joinResC = Await joinTaskC
                Assert.True(joinResC.Succeeded)
                entryCId = joinResC.EntryId
            End Using
        End Using
        Dim entryC As ExchangeKitEntry = hostC.ListEntries().Single(Function(e) e.EntryId = entryCId)
        ' Host C is now offline (no held session lease).
        ' Host A removes Host B -> revoke + rotate to epoch 2.
        Dim rot As ExchangeKitCircleRotationResult = Await hostA.RemoveCircleMemberAsync(entryA.EntryId, entryB.DeviceId, 20000)
        Assert.True(rot.Succeeded, "remove failed: " & rot.Outcome.ToString())
        Assert.Equal(2UI, rot.NewEpoch)

        ' Removed Host B cannot list devices (revoked token -> SignInAgain).
        Await Assert.ThrowsAsync(Of ExchangeKitSignInRequiredException)(Function() hostB.ListDevicesAsync(entryB.EntryId, 5000))

        ' Offline Host C reconnects and automatically adopts epoch 2 from queued circle-secret box.
        Using holdC As ExchangeKitConnectionHold = Await hostC.HoldConnectionAsync(entryC.EntryId)
            Dim adopted As Boolean = Await ExchangeStubAccount.WaitUntilAsync(
                Function() hostC.GetCircleStatus(entryC.EntryId).Epoch = 2UI, 25)
            Assert.True(adopted, "Host C did not adopt epoch 2 on reconnect")
            Assert.True(Await WaitForPeerEpochOnServerAsync(hostA, entryA.EntryId, entryC.DeviceId, 2UI, 25),
                        "Host C did not publish epoch 2 circle record to server before disconnect")
        End Using

        ' ==== Case 4: Same-machine sibling handover joins without typing + Undo revokes/rotates ====
        Dim pipeName As String = "fms-circle-live-" & _token
        Dim hostSibling As ExchangeKitClient = CreateClient("Sibling")
        Dim sibEntryId As String = ""
        Dim sibDeviceId As String = ""
        Using localSrv As ExchangeKitLocalHandoverServer = Await hostA.StartLocalHandoverServerAsync(entryA.EntryId, 20000, pipeName)
            Dim sibJoin As ExchangeKitCircleJoinResult = Await hostSibling.JoinCircleLocalAsync("Host-Sibling", 30000, pipeName)
            Assert.True(sibJoin.Succeeded, "local sibling join failed: " & sibJoin.Outcome.ToString() & " " & sibJoin.RefusalReason)
            Assert.Equal(2UI, sibJoin.Epoch)
            sibEntryId = sibJoin.EntryId
            sibDeviceId = sibJoin.DeviceId
        End Using
        Dim listAAfterSib = Await hostA.ListMyDevicesAsync(entryA.EntryId, 20000)
        Assert.Contains(listAAfterSib, Function(d) d.DeviceId = sibDeviceId AndAlso d.Status = ExchangeKitMyDeviceStatus.LinkedMember AndAlso d.IsLinked)

        Dim undoRes As ExchangeKitCircleRotationResult = Await hostSibling.UndoLocalCircleJoinAsync(sibEntryId, 20000)
        Assert.True(undoRes.Succeeded, "undo failed: " & undoRes.Outcome.ToString())
        Assert.Equal(3UI, undoRes.NewEpoch)
        Assert.False(hostSibling.GetCircleStatus(sibEntryId).IsActive)
        ' Host A adopts epoch 3 automatically on reconnect.
        Using holdA As ExchangeKitConnectionHold = Await hostA.HoldConnectionAsync(entryA.EntryId)
            Assert.True(Await ExchangeStubAccount.WaitUntilAsync(Function() hostA.GetCircleStatus(entryA.EntryId).Epoch = 3UI, 25))
        End Using

        ' ==== Case 5: Old client (UpdateNeeded) & old server (no circle feature) compatibility ====
        ' Pre-circle-v1 peer simulation via pure classifier (no circle-v1 capability).
        Dim oldClientRec As ExchangeDeviceRecord = Nothing
        Dim oldRaw As String = "{""deviceId"":""" & ExchangeIds.NewId() & """,""deviceName"":""Legacy"",""product"":""fms-windows"",""productVersion"":""0.1"",""platform"":""windows"",""roles"":[""resource-consumer""],""presence"":""online"",""lastSeen"":""2026-12-26T12:00:00Z"",""capabilities"":[""e2e-v1""]}"
        Assert.True(ExchangeRecordReader.TryReadDevice(oldRaw, oldClientRec))
        Dim snapWithLegacy As New ExchangeDirectorySnapshot(1, {oldClientRec}, Array.Empty(Of ExchangeResourceRecord)(), Array.Empty(Of ExchangeBroadcastRecord)())
        Dim legacyClassified = ExchangeKitClient.ClassifyMyDevices(snapWithLegacy, entryA.DeviceId, Nothing, Nothing, Nothing, True)
        Assert.Single(legacyClassified)
        Assert.Equal(ExchangeKitMyDeviceStatus.UpdateNeeded, legacyClassified(0).Status)
        Assert.True(legacyClassified(0).RequiresUpdate)
        Assert.False(legacyClassified(0).IsLinked)

        ' Old server without "circle" feature via ExchangeStubAccount.
        Using oldSrv As New ExchangeStubAccount() With {
            .Features = {"directory", "tunnel", "pairing", "sealed"},
            .ListEnrolledDevices = True
        }
            Dim oldHost As ExchangeKitClient = CreateClient("OldServer")
            Dim oldSignIn = Await oldHost.SignInAsync(
                ExchangeKitSignInInput.FromText(oldSrv.Address),
                ExchangeStubAccount.Login, ExchangeStubAccount.Password, "OLD-SRV-PC",
                confirmTrust:=Function(s, fp) String.Equals(fp, oldSrv.Fingerprint, StringComparison.Ordinal))
            Assert.Equal(ExchangeKitSignInOutcome.Added, oldSignIn.Outcome)
            Dim statusOld = Await oldHost.EnsureCircleAsync(oldSignIn.EntryId, 5000)
            Assert.False(statusOld.IsActive)
            Dim devsOld = Await oldHost.ListDevicesAsync(oldSignIn.EntryId, 5000)
            Assert.NotEmpty(devsOld)
            Dim pwRes = Await oldHost.ChangePasswordAsync(oldSignIn.EntryId, ExchangeStubAccount.Password, "NewPass-OldSrv-1!", keepDevices:=True)
            Assert.Equal(ExchangeKitPasswordChangeOutcome.Changed, pwRes.Outcome)
        End Using
    End Function

    Private Async Function LinkMemberAsync(inviter As ExchangeKitClient, inviterEntryId As String,
                                           joiner As ExchangeKitClient, joinerName As String) As Task(Of ExchangeKitEntry)
        Dim joinEntryId As String = ""
        Using invite As ExchangeKitCircleLinkInvite = Await inviter.CreateCircleLinkAsync(inviterEntryId, 20000)
            Using linkInput As ExchangeKitCircleLinkInput = ExchangeKitCircleLinkInput.FromText(invite.LinkText)
                Assert.True(linkInput.IsUsable)
                Dim joinTask As Task(Of ExchangeKitCircleJoinResult) = joiner.JoinCircleByLinkAsync(linkInput, joinerName, 30000)
                Dim invWait As ExchangeKitCircleJoinResult = Await invite.WaitForJoinAsync(30000)
                Assert.True(invWait.Succeeded, "inviter wait failed: " & invWait.Outcome.ToString() & " " & invWait.RefusalReason)
                Dim joinRes As ExchangeKitCircleJoinResult = Await joinTask
                Assert.True(joinRes.Succeeded, "joiner failed: " & joinRes.Outcome.ToString() & " " & joinRes.RefusalReason)
                joinEntryId = joinRes.EntryId
            End Using
        End Using
        Return joiner.ListEntries().Single(Function(e) e.EntryId = joinEntryId)
    End Function

    Private Function CircleStoreForClient(label As String, entryId As String) As ExchangeCircleStore
        Return New ExchangeCircleStore(Path.Combine(SecretsDirFor(label), "entries", entryId))
    End Function

    Private Shared Async Function WaitForPeerEpochOnServerAsync(observer As ExchangeKitClient, observerEntryId As String,
                                                                targetDeviceId As String, expectedEpoch As UInteger,
                                                                Optional timeoutSeconds As Double = 25) As Task(Of Boolean)
        Using hold As ExchangeKitConnectionHold = Await observer.HoldConnectionAsync(observerEntryId)
            Dim deadline As DateTime = DateTime.UtcNow.AddSeconds(timeoutSeconds)
            While DateTime.UtcNow < deadline
                Dim devices As IReadOnlyList(Of ExchangeKitMyDevice) = Await observer.ListMyDevicesAsync(observerEntryId, 20000)
                If devices.Any(Function(d) String.Equals(d.DeviceId, targetDeviceId, StringComparison.Ordinal) AndAlso
                                           d.IsLinked AndAlso d.CircleEpoch = expectedEpoch) Then
                    Return True
                End If
                Await Task.Delay(100)
            End While
            Return False
        End Using
    End Function

    <Fact>
    Public Async Function Live_restarted_offline_host_adopts_single_double_and_new_remover_rotations() As Task
        StartRealServer()

        Dim hostA As ExchangeKitClient = CreateClient("RA")
        Dim hostC As ExchangeKitClient = CreateClient("RC")
        Dim hostD As ExchangeKitClient = CreateClient("RD")
        Dim hostE As ExchangeKitClient = CreateClient("RE")
        Dim hostF As ExchangeKitClient = CreateClient("RF")

        Dim entryA As ExchangeKitEntry = Await SignInPasswordAsync(hostA, "Restart-A")
        Assert.Equal(1UI, (Await hostA.EnsureCircleAsync(entryA.EntryId, 20000)).Epoch)

        Dim entryC As ExchangeKitEntry = Await LinkMemberAsync(hostA, entryA.EntryId, hostC, "Restart-C")
        Dim entryD As ExchangeKitEntry = Await LinkMemberAsync(hostA, entryA.EntryId, hostD, "Restart-D")
        Dim entryE As ExchangeKitEntry = Await LinkMemberAsync(hostA, entryA.EntryId, hostE, "Restart-E")
        Dim entryF As ExchangeKitEntry = Await LinkMemberAsync(hostA, entryA.EntryId, hostF, "Restart-F")

        ' Ensure A has persisted all linked members before any removal.
        Dim initialA = Await hostA.ListMyDevicesAsync(entryA.EntryId, 20000)
        Assert.Contains(initialA, Function(d) d.DeviceId = entryC.DeviceId AndAlso d.IsLinked)

        ' (a) Root-cause reproduction: C is offline and cold-restarted while A removes D -> epoch 2.
        Dim rot1 As ExchangeKitCircleRotationResult = Await hostA.RemoveCircleMemberAsync(entryA.EntryId, entryD.DeviceId, 20000)
        Assert.True(rot1.Succeeded)
        Assert.Equal(2UI, rot1.NewEpoch)

        hostC = ReopenClient("RC")
        Using holdC1 As ExchangeKitConnectionHold = Await hostC.HoldConnectionAsync(entryC.EntryId)
            Assert.True(Await ExchangeStubAccount.WaitUntilAsync(Function() hostC.GetCircleStatus(entryC.EntryId).Epoch = 2UI, 25),
                        "Cold-restarted host C did not adopt epoch 2 after single removal (current=" & hostC.GetCircleStatus(entryC.EntryId).Epoch & ")")
            Assert.True(Await WaitForPeerEpochOnServerAsync(hostA, entryA.EntryId, entryC.DeviceId, 2UI, 25),
                        "Cold-restarted host C did not publish epoch 2 circle record to server")
        End Using

        ' (b) Two consecutive removals while C is offline at epoch 2 -> epoch 3 then epoch 4.
        Dim rot2 As ExchangeKitCircleRotationResult = Await hostA.RemoveCircleMemberAsync(entryA.EntryId, entryE.DeviceId, 20000)
        Assert.True(rot2.Succeeded)
        Assert.Equal(3UI, rot2.NewEpoch)
        Dim rot3 As ExchangeKitCircleRotationResult = Await hostA.RemoveCircleMemberAsync(entryA.EntryId, entryF.DeviceId, 20000)
        Assert.True(rot3.Succeeded)
        Assert.Equal(4UI, rot3.NewEpoch)

        hostC = ReopenClient("RC")
        Using holdC2 As ExchangeKitConnectionHold = Await hostC.HoldConnectionAsync(entryC.EntryId)
            Assert.True(Await ExchangeStubAccount.WaitUntilAsync(Function() hostC.GetCircleStatus(entryC.EntryId).Epoch = 4UI, 25),
                        "Cold-restarted host C did not adopt epoch 4 after two consecutive removals (current=" & hostC.GetCircleStatus(entryC.EntryId).Epoch & ")")
            Assert.True(Await WaitForPeerEpochOnServerAsync(hostA, entryA.EntryId, entryC.DeviceId, 4UI, 25),
                        "Cold-restarted host C did not publish epoch 4 circle record to server")
        End Using

        ' (c) Unknown remover R joins while C is offline at epoch 4, then R removes G -> epoch 5 with prevProof.
        Dim hostR As ExchangeKitClient = CreateClient("RR")
        Dim hostG As ExchangeKitClient = CreateClient("RG")
        Dim entryR As ExchangeKitEntry = Await LinkMemberAsync(hostA, entryA.EntryId, hostR, "Restart-R")
        Dim entryG As ExchangeKitEntry = Await LinkMemberAsync(hostA, entryA.EntryId, hostG, "Restart-G")

        Dim listR = Await hostR.ListMyDevicesAsync(entryR.EntryId, 20000)
        Assert.Contains(listR, Function(d) d.DeviceId = entryC.DeviceId AndAlso d.IsLinked)
        Dim rot4 As ExchangeKitCircleRotationResult = Await hostR.RemoveCircleMemberAsync(entryR.EntryId, entryG.DeviceId, 20000)
        Assert.True(rot4.Succeeded)
        Assert.Equal(5UI, rot4.NewEpoch)

        hostC = ReopenClient("RC")
        Using holdC3 As ExchangeKitConnectionHold = Await hostC.HoldConnectionAsync(entryC.EntryId)
            Assert.True(Await ExchangeStubAccount.WaitUntilAsync(Function() hostC.GetCircleStatus(entryC.EntryId).Epoch = 5UI, 25),
                        "Cold-restarted host C did not adopt epoch 5 from unknown remover via prevProof (current=" & hostC.GetCircleStatus(entryC.EntryId).Epoch & ")")
            Assert.True(Await WaitForPeerEpochOnServerAsync(hostR, entryR.EntryId, entryC.DeviceId, 5UI, 25),
                        "Cold-restarted host C did not publish epoch 5 circle record to server")
        End Using

        Dim loadedStateC As ExchangeCircleState = Nothing
        Assert.True(CircleStoreForClient("RC", entryC.EntryId).TryLoad(loadedStateC))
        Using loadedStateC
            Assert.Equal(5UI, loadedStateC.Epoch)
            Assert.Contains(entryR.DeviceId, loadedStateC.TrustedMemberIds)
        End Using
    End Function

    <Fact>
    Public Async Function Loopback_delta_refresh_triggers_one_coalesced_retry_and_preserves_permanent_refusals() As Task
        Dim ownId As String = ExchangeIds.NewId()
        Dim senderId As String = ExchangeIds.NewId()
        Dim otherId As String = ExchangeIds.NewId()
        Dim removedId As String = ExchangeIds.NewId()
        Dim circleIdBytes(ExchangeCircleConstants.CircleIdBytes - 1) As Byte
        circleIdBytes(0) = &H11
        Dim circleId As String = ExchangeCircleCrypto.EncodeBase64Url(circleIdBytes)
        Dim secret1(ExchangeCircleConstants.CircleSecretBytes - 1) As Byte
        secret1(0) = &H21
        Dim secret2(ExchangeCircleConstants.CircleSecretBytes - 1) As Byte
        secret2(0) = &H22
        Dim secret3(ExchangeCircleConstants.CircleSecretBytes - 1) As Byte
        secret3(0) = &H23

        Dim scopeBytes As Byte() = Nothing
        Assert.True(ExchangeCircleCrypto.TryBuildServerScope("delta.example.test:8443", "delta.example.test:8443", "alice", scopeBytes))

        Using ownKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate(),
              senderKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate(),
              evilKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate()
            Dim circleStore As New ExchangeMemoryCircleStore()
            Dim trustStore As New ExchangeMemorySealedTrustStore()
            Dim state1 As ExchangeCircleState = Nothing
            Assert.True(ExchangeCircleState.TryCreate(circleId, secret1, 1UI, "", Nothing, state1))
            Dim senderRec1 As ExchangeCircleRecord
            Using state1
                Assert.True(circleStore.Save(state1))
                senderRec1 = ExchangeCircleCrypto.BuildCircleRecord(state1, scopeBytes, senderId, senderKey.Kem)
            End Using

            ' Legacy rotation box (no prevProof) sealed by senderId before senderId appears in directory.
            Dim boxId2 As String = ExchangeIds.NewId()
            Dim boxJson2 As String
            Using payload2 As New ExchangeCircleSecretPayload(
                ExchangeCircleConstants.FormatVersion, circleId, 2UI, 1UI, secret2, New String() {removedId}, "2026-12-29T00:00:00Z")
                Dim sealed2 As ExchangeCircleBoxSealResult = ExchangeCircleBoxes.SealSecretBox(
                    payload2, senderId, senderKey, New ExchangeSealedRecipient() {New ExchangeSealedRecipient(ownId, ownKey.Kem)})
                Assert.True(sealed2.Succeeded)
                boxJson2 = "{""boxId"":""" & boxId2 & """,""kind"":""secret"",""contextRef"":""2"",""epoch"":2,""storedAt"":""2026-12-29T00:00:00Z"",""sourceDeviceId"":""" & senderId & """,""box"":" & sealed2.Box.ToJson() & "}"
            End Using

            ' Forged/key-changed box claiming senderId but signed by evilKey.
            Dim boxIdForged As String = ExchangeIds.NewId()
            Dim boxJsonForged As String
            Using payload3 As New ExchangeCircleSecretPayload(
                ExchangeCircleConstants.FormatVersion, circleId, 3UI, 2UI, secret3, New String() {otherId}, "2026-12-29T00:01:00Z")
                Dim sealed3 As ExchangeCircleBoxSealResult = ExchangeCircleBoxes.SealSecretBox(
                    payload3, senderId, evilKey, New ExchangeSealedRecipient() {New ExchangeSealedRecipient(ownId, ownKey.Kem)})
                Assert.True(sealed3.Succeeded)
                boxJsonForged = "{""boxId"":""" & boxIdForged & """,""kind"":""secret"",""contextRef"":""3"",""epoch"":3,""storedAt"":""2026-12-29T00:01:00Z"",""sourceDeviceId"":""" & senderId & """,""box"":" & sealed3.Box.ToJson() & "}"
            End Using

            Dim transport As New CircleDeltaLoopbackTransport("delta.example.test:8443", New String() {boxJson2})
            Dim proc As New ExchangeCircleRotationProcessor()
            Dim firstPickupDone As New TaskCompletionSource(Of Boolean)(TaskCreationOptions.RunContinuationsAsynchronously)
            Dim forgedPickupDone As New TaskCompletionSource(Of Boolean)(TaskCreationOptions.RunContinuationsAsynchronously)
            Dim sessionRef As ExchangeControlSession = Nothing

            Dim opts As New ExchangeControlOptions With {
                .Server = New ExchangeServerAddress("delta.example.test", 8443),
                .Credentials = New ExchangeDeviceCredentials(ownId, New String("A"c, 43)),
                .Transport = transport,
                .OwnKem = ownKey.Kem,
                .Login = "alice",
                .CircleStore = circleStore,
                .SealedTrust = trustStore,
                .KeepaliveUnitMs = 200,
                .OnCircleBoxesPickedUpAsync = Async Function(s, recs, ct)
                                                  Dim res As ExchangeCirclePickupResult = Await proc.ProcessPendingBoxesAsync(
                                                      recs, s, circleStore, trustStore, ownId, ownKey, scopeBytes, DateTimeOffset.UtcNow, Nothing, ct).ConfigureAwait(False)
                                                  If res.HasRetryableUntrustedSender Then s.MarkCircleBoxRetryPending()
                                                  If recs.Any(Function(r) r.BoxId = boxId2) Then firstPickupDone.TrySetResult(True)
                                                  If recs.Any(Function(r) r.BoxId = boxIdForged) Then forgedPickupDone.TrySetResult(True)
                                              End Function
            }
            sessionRef = New ExchangeControlSession(opts, Nothing)
            AddHandler sessionRef.DirectoryChanged, Sub(s, e)
                                                        Dim st As ExchangeCircleState = Nothing
                                                        If circleStore.TryLoad(st) AndAlso st IsNot Nothing Then
                                                            Using st
                                                                proc.RefreshTrustedMembers(st, scopeBytes, sessionRef.Model.Snapshot(), ownId, trustStore, circleStore)
                                                            End Using
                                                        End If
                                                    End Sub

            Using cts As New CancellationTokenSource(20000)
                Dim runTask As Task = sessionRef.RunAsync(cts.Token)
                Assert.True(Await firstPickupDone.Task.WaitAsync(TimeSpan.FromSeconds(10)))
                Await Task.Delay(120, cts.Token)
                Assert.Equal(1, transport.ListCount)
                Assert.False(proc.IsRejected(boxId2))
                Assert.DoesNotContain(boxId2, transport.AckedBoxIds)

                ' Delta adds senderId -> refreshes & persists trust + triggers ONE coalesced retry -> adopts epoch 2.
                Dim senderDeviceJson As String = "{""deviceId"":""" & senderId & """,""deviceName"":""Sender"",""product"":""fms-windows"",""productVersion"":""1"",""platform"":""windows"",""roles"":[""resource-consumer""],""presence"":""online"",""lastSeen"":""2026-12-29T00:00:00Z"",""capabilities"":[""e2e-v1"",""circle-v1""],""e2eKey"":{""v"":1,""kem"":""" & senderKey.Kem & """},""circle"":" & senderRec1.ToJson() & "}"
                Dim up1 As New ExchangeRecordSets()
                up1.Devices.Add(senderDeviceJson)
                transport.PushToClient(New ExchangeEnvelope(ExchangeEnvelopeTypes.Changed).SetNumber("revision", 2).SetUpserts(up1).SetRemovals(New ExchangeIdSets()))

                Assert.True(Await ExchangeStubAccount.WaitUntilAsync(Function()
                                                                         Dim st As ExchangeCircleState = Nothing
                                                                         If Not circleStore.TryLoad(st) OrElse st Is Nothing Then Return False
                                                                         Using st
                                                                             Return st.Epoch = 2UI AndAlso transport.AckedBoxIds.Contains(boxId2)
                                                                         End Using
                                                                     End Function, 15))
                Assert.Equal(2, transport.ListCount)
                Assert.Contains(boxId2, transport.AckedBoxIds)

                ' Two unrelated deltas must trigger ZERO extra circle-box-list calls.
                Dim otherDeviceJson As String = "{""deviceId"":""" & otherId & """,""deviceName"":""Other"",""product"":""fms-windows"",""productVersion"":""1"",""platform"":""windows"",""roles"":[""resource-consumer""],""presence"":""online"",""lastSeen"":""2026-12-29T00:00:01Z"",""capabilities"":[""e2e-v1"",""circle-v1""]}"
                Dim up2 As New ExchangeRecordSets()
                up2.Devices.Add(otherDeviceJson)
                transport.PushToClient(New ExchangeEnvelope(ExchangeEnvelopeTypes.Changed).SetNumber("revision", 3).SetUpserts(up2).SetRemovals(New ExchangeIdSets()))
                Dim up3 As New ExchangeRecordSets()
                up3.Devices.Add(otherDeviceJson.Replace("""online""", """offline"""))
                transport.PushToClient(New ExchangeEnvelope(ExchangeEnvelopeTypes.Changed).SetNumber("revision", 4).SetUpserts(up3).SetRemovals(New ExchangeIdSets()))
                Await Task.Delay(150, cts.Token)
                Assert.Equal(2, transport.ListCount)

                ' Forged/key-changed box is permanently rejected and subsequent delta triggers ZERO retries.
                transport.AddBox(boxJsonForged)
                transport.PushToClient(New ExchangeEnvelope(ExchangeEnvelopeTypes.CircleBoxArrived).SetNumber("count", 1))
                Assert.True(Await forgedPickupDone.Task.WaitAsync(TimeSpan.FromSeconds(10)))
                Assert.True(proc.IsRejected(boxIdForged))
                Dim listBeforeUnrelated As Integer = transport.ListCount
                Dim up4 As New ExchangeRecordSets()
                up4.Devices.Add(otherDeviceJson)
                transport.PushToClient(New ExchangeEnvelope(ExchangeEnvelopeTypes.Changed).SetNumber("revision", 5).SetUpserts(up4).SetRemovals(New ExchangeIdSets()))
                Await Task.Delay(150, cts.Token)
                Assert.Equal(listBeforeUnrelated, transport.ListCount)

                cts.Cancel()
                Await Task.WhenAny(runTask, Task.Delay(1000))
            End Using
        End Using
    End Function

    <Fact>
    Public Async Function Loopback_racing_delta_during_in_flight_pickup_still_triggers_one_retry() As Task
        Dim ownId As String = ExchangeIds.NewId()
        Dim senderId As String = ExchangeIds.NewId()
        Dim removedId As String = ExchangeIds.NewId()
        Dim circleIdBytes(ExchangeCircleConstants.CircleIdBytes - 1) As Byte
        circleIdBytes(0) = &H31
        Dim circleId As String = ExchangeCircleCrypto.EncodeBase64Url(circleIdBytes)
        Dim secret1(ExchangeCircleConstants.CircleSecretBytes - 1) As Byte
        secret1(0) = &H41
        Dim secret2(ExchangeCircleConstants.CircleSecretBytes - 1) As Byte
        secret2(0) = &H42

        Dim scopeBytes As Byte() = Nothing
        Assert.True(ExchangeCircleCrypto.TryBuildServerScope("race.example.test:8443", "race.example.test:8443", "alice", scopeBytes))

        Using ownKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate(),
              senderKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate()
            Dim circleStore As New ExchangeMemoryCircleStore()
            Dim trustStore As New ExchangeMemorySealedTrustStore()
            Dim state1 As ExchangeCircleState = Nothing
            Assert.True(ExchangeCircleState.TryCreate(circleId, secret1, 1UI, "", Nothing, state1))
            Dim senderRec1 As ExchangeCircleRecord
            Using state1
                Assert.True(circleStore.Save(state1))
                senderRec1 = ExchangeCircleCrypto.BuildCircleRecord(state1, scopeBytes, senderId, senderKey.Kem)
            End Using

            Dim boxId2 As String = ExchangeIds.NewId()
            Dim boxJson2 As String
            Using payload2 As New ExchangeCircleSecretPayload(
                ExchangeCircleConstants.FormatVersion, circleId, 2UI, 1UI, secret2, New String() {removedId}, "2026-12-29T00:00:00Z")
                Dim sealed2 As ExchangeCircleBoxSealResult = ExchangeCircleBoxes.SealSecretBox(
                    payload2, senderId, senderKey, New ExchangeSealedRecipient() {New ExchangeSealedRecipient(ownId, ownKey.Kem)})
                Assert.True(sealed2.Succeeded)
                boxJson2 = "{""boxId"":""" & boxId2 & """,""kind"":""secret"",""contextRef"":""2"",""epoch"":2,""storedAt"":""2026-12-29T00:00:00Z"",""sourceDeviceId"":""" & senderId & """,""box"":" & sealed2.Box.ToJson() & "}"
            End Using

            Dim transport As New CircleDeltaLoopbackTransport("race.example.test:8443", New String() {boxJson2})
            Dim proc As New ExchangeCircleRotationProcessor()
            Dim pickupStarted As New TaskCompletionSource(Of Boolean)(TaskCreationOptions.RunContinuationsAsynchronously)
            Dim releasePickup As New TaskCompletionSource(Of Boolean)(TaskCreationOptions.RunContinuationsAsynchronously)
            Dim firstCall As Integer = 0
            Dim sessionRef As ExchangeControlSession = Nothing

            Dim opts As New ExchangeControlOptions With {
                .Server = New ExchangeServerAddress("race.example.test", 8443),
                .Credentials = New ExchangeDeviceCredentials(ownId, New String("A"c, 43)),
                .Transport = transport,
                .OwnKem = ownKey.Kem,
                .Login = "alice",
                .CircleStore = circleStore,
                .SealedTrust = trustStore,
                .KeepaliveUnitMs = 200,
                .OnCircleBoxesPickedUpAsync = Async Function(s, recs, ct)
                                                  Dim res As ExchangeCirclePickupResult = Await proc.ProcessPendingBoxesAsync(
                                                      recs, s, circleStore, trustStore, ownId, ownKey, scopeBytes, DateTimeOffset.UtcNow, Nothing, ct).ConfigureAwait(False)
                                                  If Interlocked.Increment(firstCall) = 1 Then
                                                      pickupStarted.TrySetResult(True)
                                                      Await releasePickup.Task.ConfigureAwait(False)
                                                  End If
                                                  If res.HasRetryableUntrustedSender Then s.MarkCircleBoxRetryPending()
                                              End Function
            }
            sessionRef = New ExchangeControlSession(opts, Nothing)
            AddHandler sessionRef.DirectoryChanged, Sub(s, e)
                                                        Dim st As ExchangeCircleState = Nothing
                                                        If circleStore.TryLoad(st) AndAlso st IsNot Nothing Then
                                                            Using st
                                                                proc.RefreshTrustedMembers(st, scopeBytes, sessionRef.Model.Snapshot(), ownId, trustStore, circleStore)
                                                            End Using
                                                        End If
                                                    End Sub

            Using cts As New CancellationTokenSource(20000)
                Dim runTask As Task = sessionRef.RunAsync(cts.Token)
                Assert.True(Await pickupStarted.Task.WaitAsync(TimeSpan.FromSeconds(10)))

                ' Delta arrives while pickup #1 is still in flight.
                Dim senderDeviceJson As String = "{""deviceId"":""" & senderId & """,""deviceName"":""Sender"",""product"":""fms-windows"",""productVersion"":""1"",""platform"":""windows"",""roles"":[""resource-consumer""],""presence"":""online"",""lastSeen"":""2026-12-29T00:00:00Z"",""capabilities"":[""e2e-v1"",""circle-v1""],""e2eKey"":{""v"":1,""kem"":""" & senderKey.Kem & """},""circle"":" & senderRec1.ToJson() & "}"
                Dim up As New ExchangeRecordSets()
                up.Devices.Add(senderDeviceJson)
                transport.PushToClient(New ExchangeEnvelope(ExchangeEnvelopeTypes.Changed).SetNumber("revision", 2).SetUpserts(up).SetRemovals(New ExchangeIdSets()))
                Assert.True(Await ExchangeStubAccount.WaitUntilAsync(Function() sessionRef.Model.Revision = 2L, 10))

                ' Wait briefly until handler sees updated snapshot or simply release pickup #1 now (WaitUntil above guarantees DirectoryChanged ran).
                releasePickup.TrySetResult(True)
                Assert.True(Await ExchangeStubAccount.WaitUntilAsync(Function()
                                                                         Dim st As ExchangeCircleState = Nothing
                                                                         If Not circleStore.TryLoad(st) OrElse st Is Nothing Then Return False
                                                                         Using st
                                                                             Return st.Epoch = 2UI
                                                                         End Using
                                                                     End Function, 15))
                Assert.Equal(2, transport.ListCount)

                cts.Cancel()
                Await Task.WhenAny(runTask, Task.Delay(1000))
            End Using
        End Using
    End Function

    <Fact>
    Public Sub Concurrent_stale_refresh_never_overwrites_adopted_epoch_in_circle_store()
        Dim ownId As String = ExchangeIds.NewId()
        Dim peerB As String = ExchangeIds.NewId()
        Dim peerC As String = ExchangeIds.NewId()
        Dim peerD As String = ExchangeIds.NewId()
        Dim circleIdBytes(ExchangeCircleConstants.CircleIdBytes - 1) As Byte
        circleIdBytes(0) = &H55
        Dim circleId As String = ExchangeCircleCrypto.EncodeBase64Url(circleIdBytes)
        Dim secret1(ExchangeCircleConstants.CircleSecretBytes - 1) As Byte
        secret1(0) = &H61
        Dim secret2(ExchangeCircleConstants.CircleSecretBytes - 1) As Byte
        secret2(0) = &H62
        Dim scopeBytes As Byte() = Encoding.UTF8.GetBytes("server/stale.example.test:8443/alice")
        Dim storeDir As String = Path.Combine(_workDir, "stale-refresh-" & Guid.NewGuid().ToString("N").Substring(0, 8))
        Dim circleStore As New ExchangeCircleStore(storeDir)
        Dim trustStore As New ExchangeMemorySealedTrustStore()

        Using keyB As ExchangeDeviceKey = ExchangeDeviceKey.Generate(),
              keyC As ExchangeDeviceKey = ExchangeDeviceKey.Generate(),
              keyD As ExchangeDeviceKey = ExchangeDeviceKey.Generate()
            Dim state1 As ExchangeCircleState = Nothing
            Assert.True(ExchangeCircleState.TryCreate(circleId, secret1, 1UI, "", Nothing, state1, New String() {peerB, peerC}))
            Assert.True(circleStore.Save(state1))

            Dim staleState As ExchangeCircleState = Nothing
            Assert.True(circleStore.TryLoad(staleState))

            Dim recB As ExchangeCircleRecord
            Dim recC As ExchangeCircleRecord
            Dim recD As ExchangeCircleRecord
            Using state1
                recB = ExchangeCircleCrypto.BuildCircleRecord(state1, scopeBytes, peerB, keyB.Kem)
                recC = ExchangeCircleCrypto.BuildCircleRecord(state1, scopeBytes, peerC, keyC.Kem)
                recD = ExchangeCircleCrypto.BuildCircleRecord(state1, scopeBytes, peerD, keyD.Kem)
            End Using

            ' Disk advances to epoch 2 removing peerC.
            Dim state2 As ExchangeCircleState = Nothing
            Assert.True(ExchangeCircleState.TryCreate(circleId, secret2, 2UI, New String("a"c, 64), New String() {peerC}, state2, New String() {peerB}, 1UI, secret1))
            Using state2
                Assert.True(circleStore.Save(state2))
            End Using

            Dim devB As New ExchangeDeviceRecord("{}", peerB, "B", ExchangeWire.ProductWindows, "1", "windows", Array.Empty(Of String)(), ExchangeWire.PresenceOnline, "", capabilities:={ExchangeCircleConstants.CapabilityE2e, ExchangeCircleConstants.CapabilityCircle}, e2eKem:=keyB.Kem, circle:=recB)
            Dim devC As New ExchangeDeviceRecord("{}", peerC, "C", ExchangeWire.ProductWindows, "1", "windows", Array.Empty(Of String)(), ExchangeWire.PresenceOnline, "", capabilities:={ExchangeCircleConstants.CapabilityE2e, ExchangeCircleConstants.CapabilityCircle}, e2eKem:=keyC.Kem, circle:=recC)
            Dim devD As New ExchangeDeviceRecord("{}", peerD, "D", ExchangeWire.ProductWindows, "1", "windows", Array.Empty(Of String)(), ExchangeWire.PresenceOnline, "", capabilities:={ExchangeCircleConstants.CapabilityE2e, ExchangeCircleConstants.CapabilityCircle}, e2eKem:=keyD.Kem, circle:=recD)
            Dim snap As New ExchangeDirectorySnapshot(1, {devB, devC, devD}, Array.Empty(Of ExchangeResourceRecord)(), Array.Empty(Of ExchangeBroadcastRecord)())

            Dim proc As New ExchangeCircleRotationProcessor()
            Using staleState
                proc.RefreshTrustedMembers(staleState, scopeBytes, snap, ownId, trustStore, circleStore)
            End Using

            Dim after As ExchangeCircleState = Nothing
            Assert.True(circleStore.TryLoad(after))
            Using after
                Assert.Equal(2UI, after.Epoch)
                Assert.Contains(peerC, after.RemovedDeviceIds)
                Assert.DoesNotContain(peerC, after.TrustedMemberIds)
                Assert.Contains(peerB, after.TrustedMemberIds)
                Assert.Contains(peerD, after.TrustedMemberIds)
            End Using
        End Using
    End Sub

    Private NotInheritable Class CircleDeltaLoopbackTransport
        Implements IExchangeTransport

        Private ReadOnly _endpoint As String
        Private ReadOnly _boxGate As New Object()
        Private ReadOnly _boxes As New List(Of String)()
        Private ReadOnly _acked As New HashSet(Of String)(StringComparer.Ordinal)
        Private ReadOnly _writeGate As New SemaphoreSlim(1, 1)
        Private _serverWriter As ExchangeFrameWriter
        Private _listCount As Integer

        Public Sub New(endpoint As String, initialBoxes As IEnumerable(Of String))
            _endpoint = endpoint
            If initialBoxes IsNot Nothing Then _boxes.AddRange(initialBoxes)
        End Sub

        Public ReadOnly Property ListCount As Integer
            Get
                Return Volatile.Read(_listCount)
            End Get
        End Property

        Public ReadOnly Property AckedBoxIds As IReadOnlyList(Of String)
            Get
                SyncLock _boxGate
                    Return _acked.ToList().AsReadOnly()
                End SyncLock
            End Get
        End Property

        Public Sub AddBox(boxRecordJson As String)
            SyncLock _boxGate
                _boxes.Add(boxRecordJson)
            End SyncLock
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

        Private Function SnapshotBoxes() As String()
            SyncLock _boxGate
                Return _boxes.ToArray()
            End SyncLock
        End Function

        Private Sub AckBox(boxId As String)
            If String.IsNullOrEmpty(boxId) Then Return
            SyncLock _boxGate
                _acked.Add(boxId)
                _boxes.RemoveAll(Function(b) b.Contains("""boxId"":""" & boxId & """", StringComparison.Ordinal))
            End SyncLock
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
                                                   SetNumber("keepaliveSeconds", 30).SetTextList("features", {"directory", "sealed", "circle"}).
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
                                                 ElseIf env.Is(ExchangeEnvelopeTypes.CircleRecordPut) Then
                                                     Await WriteServerAsync(serverWriter, New ExchangeEnvelope(ExchangeEnvelopeTypes.CircleOk)).ConfigureAwait(False)
                                                 ElseIf env.Is(ExchangeEnvelopeTypes.CircleBoxList) Then
                                                     Interlocked.Increment(_listCount)
                                                     Dim q As New ExchangeEnvelope(ExchangeEnvelopeTypes.CircleBoxQueue)
                                                     q.SetRecords("records", SnapshotBoxes()).SetFlag("more", False)
                                                     Await WriteServerAsync(serverWriter, q).ConfigureAwait(False)
                                                 ElseIf env.Is(ExchangeEnvelopeTypes.CircleBoxAck) Then
                                                     AckBox(env.Text("boxId"))
                                                     Await WriteServerAsync(serverWriter, New ExchangeEnvelope(ExchangeEnvelopeTypes.CircleOk)).ConfigureAwait(False)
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
                        If _buf.Count > 0 Then Return TryDequeueBytes(buffer, offset, count)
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

End Class
