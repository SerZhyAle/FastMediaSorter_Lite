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
        _regKeys.Add(regPath)
        Dim secrets As String = Path.Combine(_workDir, "secrets-" & label)
        Directory.CreateDirectory(secrets)
        Return New ExchangeKitClient(New ExchangeKitHost With {
            .Product = "kit-circle-" & label,
            .Roles = If(roles, New String() {"resource-consumer", "file-inbox"}),
            .RegistryKeyPath = regPath,
            .SecretsDirectory = secrets
        })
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

        Dim repoRoot As String = ExchangeWireTestKit.RepoRoot()
        Dim outExe As String = Path.Combine(workDir, "fms-exchange-server.exe")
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
            Dim errOut As String = p.StandardError.ReadToEnd()
            p.WaitForExit(120000)
            If p.ExitCode <> 0 OrElse Not File.Exists(outExe) Then
                Throw New InvalidOperationException("Failed to build fms-exchange-server: " & errOut)
            End If
        End Using
        Return outExe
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
            Dim stdout As String = p.StandardOutput.ReadToEnd()
            Dim stderr As String = p.StandardError.ReadToEnd()
            p.WaitForExit(30000)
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

        Dim psi As New ProcessStartInfo(exe, $"serve --config ""{cfgPath}""") With {
            .UseShellExecute = False,
            .RedirectStandardOutput = True,
            .RedirectStandardError = True,
            .CreateNoWindow = True
        }
        _serverProc = Process.Start(psi)
        Dim deadline As Long = Environment.TickCount64 + 15000L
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
        Dim statusA0 As ExchangeKitCircleStatus = Await hostA.EnsureCircleAsync(entryA.EntryId, 10000)
        Assert.True(statusA0.IsActive)
        Assert.Equal(1UI, statusA0.Epoch)

        Dim joinResB As ExchangeKitCircleJoinResult = Nothing
        Dim entryBId As String = ""
        Using invite As ExchangeKitCircleLinkInvite = Await hostA.CreateCircleLinkAsync(entryA.EntryId, 10000)
            Assert.StartsWith("FMSLINK1:", invite.LinkText, StringComparison.Ordinal)
            Using linkInput As ExchangeKitCircleLinkInput = ExchangeKitCircleLinkInput.FromText(invite.LinkText)
                Assert.True(linkInput.IsUsable)
                Dim joinTask As Task(Of ExchangeKitCircleJoinResult) = hostB.JoinCircleByLinkAsync(linkInput, "Host-B", 15000)
                Dim invWait As ExchangeKitCircleJoinResult = Await invite.WaitForJoinAsync(15000)
                Assert.True(invWait.Succeeded, "inviter wait failed: " & invWait.Outcome.ToString())
                joinResB = Await joinTask
                Assert.True(joinResB.Succeeded, "joiner failed: " & joinResB.Outcome.ToString())
                entryBId = joinResB.EntryId
            End Using
        End Using
        Dim entryB As ExchangeKitEntry = hostB.ListEntries().Single(Function(e) e.EntryId = entryBId)

        Dim listA As IReadOnlyList(Of ExchangeKitMyDevice) = Await hostA.ListMyDevicesAsync(entryA.EntryId, 10000)
        Dim listB As IReadOnlyList(Of ExchangeKitMyDevice) = Await hostB.ListMyDevicesAsync(entryB.EntryId, 10000)
        Assert.Contains(listA, Function(d) d.DeviceId = entryB.DeviceId AndAlso d.Status = ExchangeKitMyDeviceStatus.LinkedMember AndAlso d.IsLinked)
        Assert.Contains(listB, Function(d) d.DeviceId = entryA.DeviceId AndAlso d.Status = ExchangeKitMyDeviceStatus.LinkedMember AndAlso d.IsLinked)

        ' ==== Case 2: Device added by server alone (no circleSecret) is NOT trusted, linked, or sealed to ====
        Dim rogue As ExchangeKitClient = CreateClient("Rogue")
        Dim entryRogue As ExchangeKitEntry = Await SignInPasswordAsync(rogue, "Rogue-ServerAdded")
        Dim listAWithRogue As IReadOnlyList(Of ExchangeKitMyDevice) = Await hostA.ListMyDevicesAsync(entryA.EntryId, 10000)
        Dim rogueRow As ExchangeKitMyDevice = listAWithRogue.Single(Function(d) d.DeviceId = entryRogue.DeviceId)
        Assert.False(rogueRow.IsLinked)
        Assert.NotEqual(ExchangeKitMyDeviceStatus.LinkedMember, rogueRow.Status)

        Dim sealRecips As IReadOnlyList(Of String) = Await hostA.GetCircleSealRecipientsAsync(entryA.EntryId, 10000, includeSelf:=False)
        Assert.Contains(entryB.DeviceId, sealRecips)
        Assert.DoesNotContain(entryRogue.DeviceId, sealRecips)

        ' ==== Case 3: Removed device opens nothing and offline third member adopts E+1 on reconnect ====
        Dim hostC As ExchangeKitClient = CreateClient("C")
        Dim entryCId As String = ""
        Using inviteC As ExchangeKitCircleLinkInvite = Await hostA.CreateCircleLinkAsync(entryA.EntryId, 10000)
            Using linkInputC As ExchangeKitCircleLinkInput = ExchangeKitCircleLinkInput.FromText(inviteC.LinkText)
                Dim joinTaskC = hostC.JoinCircleByLinkAsync(linkInputC, "Host-C", 15000)
                Assert.True((Await inviteC.WaitForJoinAsync(15000)).Succeeded)
                Dim joinResC = Await joinTaskC
                Assert.True(joinResC.Succeeded)
                entryCId = joinResC.EntryId
            End Using
        End Using
        Dim entryC As ExchangeKitEntry = hostC.ListEntries().Single(Function(e) e.EntryId = entryCId)
        ' Host C is now offline (no held session lease).
        ' Host A removes Host B -> revoke + rotate to epoch 2.
        Dim rot As ExchangeKitCircleRotationResult = Await hostA.RemoveCircleMemberAsync(entryA.EntryId, entryB.DeviceId, 10000)
        Assert.True(rot.Succeeded, "remove failed: " & rot.Outcome.ToString())
        Assert.Equal(2UI, rot.NewEpoch)

        ' Removed Host B cannot list devices (revoked token -> SignInAgain).
        Await Assert.ThrowsAsync(Of ExchangeKitSignInRequiredException)(Function() hostB.ListDevicesAsync(entryB.EntryId, 5000))

        ' Offline Host C reconnects and automatically adopts epoch 2 from queued circle-secret box.
        Using holdC As ExchangeKitConnectionHold = Await hostC.HoldConnectionAsync(entryC.EntryId)
            Dim adopted As Boolean = Await ExchangeStubAccount.WaitUntilAsync(
                Function() hostC.GetCircleStatus(entryC.EntryId).Epoch = 2UI, 10)
            Assert.True(adopted, "Host C did not adopt epoch 2 on reconnect")
        End Using

        ' ==== Case 4: Same-machine sibling handover joins without typing + Undo revokes/rotates ====
        Dim pipeName As String = "fms-circle-live-" & _token
        Dim hostSibling As ExchangeKitClient = CreateClient("Sibling")
        Dim sibEntryId As String = ""
        Dim sibDeviceId As String = ""
        Using localSrv As ExchangeKitLocalHandoverServer = Await hostA.StartLocalHandoverServerAsync(entryA.EntryId, 10000, pipeName)
            Dim sibJoin As ExchangeKitCircleJoinResult = Await hostSibling.JoinCircleLocalAsync("Host-Sibling", 15000, pipeName)
            Assert.True(sibJoin.Succeeded, "local sibling join failed: " & sibJoin.Outcome.ToString() & " " & sibJoin.RefusalReason)
            Assert.Equal(2UI, sibJoin.Epoch)
            sibEntryId = sibJoin.EntryId
            sibDeviceId = sibJoin.DeviceId
        End Using
        Dim listAAfterSib = Await hostA.ListMyDevicesAsync(entryA.EntryId, 10000)
        Assert.Contains(listAAfterSib, Function(d) d.DeviceId = sibDeviceId AndAlso d.Status = ExchangeKitMyDeviceStatus.LinkedMember AndAlso d.IsLinked)

        Dim undoRes As ExchangeKitCircleRotationResult = Await hostSibling.UndoLocalCircleJoinAsync(sibEntryId, 10000)
        Assert.True(undoRes.Succeeded, "undo failed: " & undoRes.Outcome.ToString())
        Assert.Equal(3UI, undoRes.NewEpoch)
        Assert.False(hostSibling.GetCircleStatus(sibEntryId).IsActive)
        ' Host A adopts epoch 3 automatically on reconnect.
        Using holdA As ExchangeKitConnectionHold = Await hostA.HoldConnectionAsync(entryA.EntryId)
            Assert.True(Await ExchangeStubAccount.WaitUntilAsync(Function() hostA.GetCircleStatus(entryA.EntryId).Epoch = 3UI, 10))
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

End Class
