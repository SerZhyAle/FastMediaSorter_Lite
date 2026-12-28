#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System
Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Threading
Imports Sza.FileEngineKit
Imports Xunit

''' <summary>
''' Unit tests for FMSWIN-1312 FileDO read/query routing (areas a-d):
''' argument builders, CacheUsageMeasure (FlatBytes/TreeBytes), FolderScan (EnumerateFiles),
''' FilePanelPlaces (ParseDriveType/TryQueryLocalDrives/ReadLocalDrives),
''' HostingProbesLive (ReadOs/ReadSockets/ReadService + privacy scope), and FMS_FILEDO_DISABLE=1
''' fallback parity.
''' </summary>
<Collection("FileEngineBridge")>
Public Class FileEngineQueriesTests
    Implements IDisposable

    Private ReadOnly _dir As String
    Private ReadOnly _isolatedStateDir As String
    Private ReadOnly _savedDisable As String

    Public Sub New()
        _dir = Path.Combine(Path.GetTempPath(), "fms_file_engine_queries_" & Guid.NewGuid().ToString("N"))
        _isolatedStateDir = Path.Combine(_dir, "state")
        Directory.CreateDirectory(_dir)
        Directory.CreateDirectory(_isolatedStateDir)
        _savedDisable = Environment.GetEnvironmentVariable(FileEngineBridge.DisableEnvVar)
        Environment.SetEnvironmentVariable(FileEngineBridge.DisableEnvVar, Nothing)
        FileEngineBridge.ResetForTests()
    End Sub

    Public Sub Dispose() Implements IDisposable.Dispose
        FileEngineBridge.ResetForTests()
        Environment.SetEnvironmentVariable(FileEngineBridge.DisableEnvVar, _savedDisable)
        Try
            If Directory.Exists(_dir) Then Directory.Delete(_dir, True)
        Catch
        End Try
    End Sub

    Private Shared Function BuildManifestJson(Optional includeV12Queries As Boolean = True) As String
        Dim v12 As String = If(includeV12Queries,
            ",{""name"":""query memory"",""options"":[""--json"",""nohist""],""supportsJson"":true}" &
            ",{""name"":""query ports"",""options"":[""--listen"",""--protocol"",""--json"",""nohist""],""supportsJson"":true}" &
            ",{""name"":""query services"",""options"":[""--match"",""--json"",""nohist""],""supportsJson"":true}",
            "")
        Return "{""cliVersion"":""" & If(includeV12Queries, "1.2", "1.1") & """,""schemaVersion"":1,""product"":""filedo"",""families"":[{""name"":""queries"",""operations"":[" &
               "{""name"":""sizes"",""options"":[""--json"",""nohist""],""supportsJson"":true}," &
               "{""name"":""list"",""options"":[""--depth"",""--name"",""--type"",""--json"",""nohist""],""supportsJson"":true}," &
               "{""name"":""query drives"",""options"":[""--json"",""nohist""],""supportsJson"":true}," &
               "{""name"":""query system"",""options"":[""--json"",""nohist""],""supportsJson"":true}" &
               v12 &
               "]}]}"
    End Function

    Private NotInheritable Class FakeDiscoveryEnvironment
        Implements IFileEngineDiscoveryEnvironment

        Public Property ExePath As String = ""
        Public Property ManifestJson As String = BuildManifestJson()

        Public Function GetEnvironmentVariable(name As String) As String Implements IFileEngineDiscoveryEnvironment.GetEnvironmentVariable
            If String.Equals(name, FileEngineBridge.DisableEnvVar, StringComparison.OrdinalIgnoreCase) Then
                Return If(Environment.GetEnvironmentVariable(FileEngineBridge.DisableEnvVar), "")
            End If
            If String.Equals(name, FileEngineBridge.OverrideEnvVar, StringComparison.OrdinalIgnoreCase) Then Return ExePath
            Return ""
        End Function

        Public Function FileExists(path As String) As Boolean Implements IFileEngineDiscoveryEnvironment.FileExists
            Return ExePath.Length > 0 AndAlso String.Equals(FileEngineBridge.NormalizeAbsolutePath(path), FileEngineBridge.NormalizeAbsolutePath(ExePath), StringComparison.OrdinalIgnoreCase)
        End Function

        Public Function GetLastWriteTimeUtc(path As String) As DateTime Implements IFileEngineDiscoveryEnvironment.GetLastWriteTimeUtc
            Return New DateTime(2026, 12, 26, 12, 0, 0, DateTimeKind.Utc)
        End Function

        Public Function ResolveFinalPath(path As String) As String Implements IFileEngineDiscoveryEnvironment.ResolveFinalPath
            Return FileEngineBridge.NormalizeAbsolutePath(path)
        End Function

        Public Function ReadInstallRecords() As IReadOnlyList(Of FileEngineInstallRecord) Implements IFileEngineDiscoveryEnvironment.ReadInstallRecords
            Return Array.Empty(Of FileEngineInstallRecord)()
        End Function

        Public Function ReadRegisteredApplicationCommand(exeName As String) As String Implements IFileEngineDiscoveryEnvironment.ReadRegisteredApplicationCommand
            Return ""
        End Function

        Public Function GetPathDirectories() As IReadOnlyList(Of String) Implements IFileEngineDiscoveryEnvironment.GetPathDirectories
            Return Array.Empty(Of String)()
        End Function

        Public Function GetRealApplicationDirectory() As String Implements IFileEngineDiscoveryEnvironment.GetRealApplicationDirectory
            Return ""
        End Function

        Public Function ProbeManifest(exePath As String, timeoutMs As Integer) As FileEngineProbeOutput Implements IFileEngineDiscoveryEnvironment.ProbeManifest
            Return New FileEngineProbeOutput With {
                .Started = True,
                .ExitCode = 0,
                .StandardOutput = ManifestJson
            }
        End Function
    End Class

    Private NotInheritable Class FakeProcessTransport
        Implements IFileEngineProcessTransport

        Public ReadOnly Requests As New List(Of FileEngineProcessRequest)()
        Public Property Handler As Func(Of FileEngineProcessRequest, CancellationToken, FileEngineProcessOutput)

        Public Function Execute(request As FileEngineProcessRequest, cancellationToken As CancellationToken) As FileEngineProcessOutput Implements IFileEngineProcessTransport.Execute
            Requests.Add(request)
            Return Handler.Invoke(request, cancellationToken)
        End Function
    End Class

    Private Function IsolatedOptions() As FileEngineIsolationOptions
        Return New FileEngineIsolationOptions With {
            .ProductName = FileEngineBridge.StateProductSegment,
            .StateDirectory = _isolatedStateDir,
            .SuppressHistory = True,
            .UseIsolatedStateForVd = False
        }
    End Function

    Private Sub ConfigureFake(handler As Func(Of FileEngineProcessRequest, CancellationToken, FileEngineProcessOutput), Optional includeV12 As Boolean = True)
        Dim discEnv As New FakeDiscoveryEnvironment With {
            .ExePath = Path.Combine(_dir, "stub", "filedo.exe"),
            .ManifestJson = BuildManifestJson(includeV12)
        }
        FileEngineBridge.ConfigureForTests(
            discoveryEnvironment:=discEnv,
            tierATransport:=New FakeProcessTransport With {.Handler = handler},
            isolation:=IsolatedOptions())
    End Sub

    ' ------------------------------------------------------------- argument builders ----

    <Fact>
    Public Sub Query_argument_builders_omit_json_and_nohist_and_shape_flags()
        Assert.Equal(New String() {"sizes", "C:\cache"}, FileEngineBridge.BuildSizesArguments("C:\cache"))
        Assert.Equal(New String() {"list", "C:\cache", "--depth", "1", "--name", "*.cache", "--type", "file"},
                     FileEngineBridge.BuildListArguments("C:\cache", includeSubfolders:=False, filePattern:="*.cache"))
        Assert.Equal(New String() {"list", "C:\photos", "--type", "file"},
                     FileEngineBridge.BuildListArguments("C:\photos", includeSubfolders:=True, filePattern:="*.*"))
        Assert.Equal(New String() {"query", "drives"}, FileEngineBridge.BuildQueryDrivesArguments())
        Assert.Equal(New String() {"query", "system"}, FileEngineBridge.BuildQuerySystemArguments())
        Assert.Equal(New String() {"query", "memory"}, FileEngineBridge.BuildQueryMemoryArguments())
        Assert.Equal(New String() {"query", "ports", "--listen", "--protocol", "tcp"},
                     FileEngineBridge.BuildQueryPortsArguments(listeningOnly:=True, protocol:="tcp"))
        Assert.Equal(New String() {"query", "services", "--match", "FastMediaSorter"},
                     FileEngineBridge.BuildQueryServicesArguments("FastMediaSorter"))
        Assert.Equal(New String() {"query", "services"},
                     FileEngineBridge.BuildQueryServicesArguments(""))
    End Sub

    ' ------------------------------------------------------- area (a): CacheUsageMeasure ----

    <Fact>
    Public Sub CacheUsageMeasure_parses_sizes_and_list_json_and_preserves_missing_file_and_denied()
        Dim treeDir As String = Path.Combine(_dir, "cache_tree")
        Directory.CreateDirectory(treeDir)
        Dim blockerFile As String = Path.Combine(_dir, "not_a_dir.txt")
        File.WriteAllText(blockerFile, "x")
        Dim missingDir As String = Path.Combine(_dir, "does_not_exist")

        ConfigureFake(Function(req, ct)
                          Assert.Contains("--json", req.Arguments)
                          Assert.Contains("nohist", req.Arguments)
                          If req.Arguments(0) = "list" Then
                              Dim target As String = req.Arguments(1)
                              If target = missingDir Then
                                  Return New FileEngineProcessOutput With {.Started = True, .ExitCode = 11,
                                      .StandardOutput = "{""schemaVersion"":1,""command"":""list"",""status"":""not-proven"",""verdict"":""Not proven"",""exitCode"":11,""reason"":""target-missing""}"}
                              End If
                              If target = blockerFile Then
                                  Return New FileEngineProcessOutput With {.Started = True, .ExitCode = 10,
                                      .StandardOutput = "{""schemaVersion"":1,""command"":""list"",""status"":""refused"",""verdict"":""Not proven"",""exitCode"":10,""reason"":""bad-argument""}"}
                              End If
                              If target = treeDir Then
                                  Return New FileEngineProcessOutput With {.Started = True, .ExitCode = 0,
                                      .StandardOutput = "{""schemaVersion"":1,""command"":""list"",""status"":""done"",""verdict"":""Done"",""exitCode"":0,""numbers"":{""matchedBytes"":420,""unreadableEntries"":0},""data"":{""incomplete"":false,""truncated"":false,""files"":[{""path"":""a.cache"",""sizeBytes"":420}]}}"}
                              End If
                              Return New FileEngineProcessOutput With {.Started = True, .ExitCode = 12,
                                  .StandardOutput = "{""schemaVersion"":1,""command"":""list"",""status"":""refused"",""verdict"":""Not proven"",""exitCode"":12,""reason"":""permission""}"}
                          End If
                          ' sizes
                          Return New FileEngineProcessOutput With {.Started = True, .ExitCode = 0,
                              .StandardOutput = "{""schemaVersion"":1,""command"":""sizes"",""status"":""done"",""verdict"":""Done"",""exitCode"":0,""numbers"":{""totalBytes"":12345,""unreadableEntries"":0},""data"":{""incomplete"":false,""truncated"":false,""unreadable"":[]}}"}
                      End Function)

        Assert.Equal(420L, CacheUsageMeasure.FlatBytes(treeDir, "*.cache"))
        Assert.Equal(0L, CacheUsageMeasure.FlatBytes(missingDir, "*.cache"))
        Assert.Throws(Of IOException)(Function() CacheUsageMeasure.FlatBytes(blockerFile, "*.cache"))
        Assert.Throws(Of UnauthorizedAccessException)(Function() CacheUsageMeasure.FlatBytes(Path.Combine(_dir, "denied_flat"), "*.cache"))

        Assert.Equal(12345L, CacheUsageMeasure.TreeBytes(treeDir))
        Assert.Equal(0L, CacheUsageMeasure.TreeBytes(missingDir))
        Assert.Throws(Of IOException)(Function() CacheUsageMeasure.TreeBytes(blockerFile))

        ' Incomplete/unreadable tree must throw rather than returning a partial sum.
        ConfigureFake(Function(req, ct)
                          Return New FileEngineProcessOutput With {.Started = True, .ExitCode = 0,
                              .StandardOutput = "{""schemaVersion"":1,""command"":""sizes"",""status"":""done"",""verdict"":""Done"",""exitCode"":0,""numbers"":{""totalBytes"":100,""unreadableEntries"":1},""data"":{""incomplete"":true,""truncated"":false,""unreadable"":[{""path"":""sub""}]}}"}
                      End Function)
        Assert.Throws(Of IOException)(Function() CacheUsageMeasure.TreeBytes(treeDir))
    End Sub

    <Fact>
    Public Sub CacheUsageMeasure_disabled_falls_back_in_process()
        Dim dir As String = Path.Combine(_dir, "flat_fb")
        Directory.CreateDirectory(dir)
        File.WriteAllBytes(Path.Combine(dir, "one.cache"), New Byte(99) {})
        File.WriteAllBytes(Path.Combine(dir, "two.txt"), New Byte(49) {})

        Environment.SetEnvironmentVariable(FileEngineBridge.DisableEnvVar, "1")
        FileEngineBridge.ConfigureForTests(isolation:=IsolatedOptions())

        Assert.Equal(100L, CacheUsageMeasure.FlatBytes(dir, "*.cache"))
        Assert.Equal(150L, CacheUsageMeasure.TreeBytes(dir))
        Assert.Equal(0L, CacheUsageMeasure.TreeBytes(Path.Combine(_dir, "missing_fb")))
    End Sub

    ' -------------------------------------------------------------- area (b): FolderScan ----

    <Fact>
    Public Sub FolderScan_parses_list_json_skips_child_denial_and_throws_root_and_transport_errors()
        Dim scanRoot As String = Path.Combine(_dir, "scan_root")
        Directory.CreateDirectory(scanRoot)

        ' Success with forward-slash relative path and traversal entry filtered out.
        ConfigureFake(Function(req, ct)
                          Return New FileEngineProcessOutput With {.Started = True, .ExitCode = 0,
                              .StandardOutput = "{""schemaVersion"":1,""command"":""list"",""status"":""done"",""verdict"":""Done"",""exitCode"":0,""numbers"":{""unreadableEntries"":0},""data"":{""root"":""" & scanRoot.Replace("\", "\\") & """,""incomplete"":false,""truncated"":false,""files"":[{""path"":""a.jpg"",""sizeBytes"":10},{""path"":""sub/b.jpg"",""sizeBytes"":20},{""path"":""../escape.jpg"",""sizeBytes"":30}]}}"}
                      End Function)
        Dim okFiles As List(Of FileInfo) = FolderScan.EnumerateFiles(scanRoot, True, CancellationToken.None)
        Assert.Equal(2, okFiles.Count)
        Assert.Equal(Path.Combine(scanRoot, "a.jpg"), okFiles(0).FullName)
        Assert.Equal(Path.Combine(scanRoot, "sub", "b.jpg"), okFiles(1).FullName)

        ' Child denial on recursive scan skips denied child and returns readable files.
        ConfigureFake(Function(req, ct)
                          Return New FileEngineProcessOutput With {.Started = True, .ExitCode = 12,
                              .StandardOutput = "{""schemaVersion"":1,""command"":""list"",""status"":""refused"",""verdict"":""Not proven"",""exitCode"":12,""reason"":""permission"",""numbers"":{""unreadableEntries"":1},""data"":{""root"":""" & scanRoot.Replace("\", "\\") & """,""incomplete"":true,""truncated"":false,""files"":[{""path"":""ok.jpg"",""sizeBytes"":10}],""unreadable"":[{""path"":""denied_child""}]}}"}
                      End Function)
        Dim partialFiles As List(Of FileInfo) = FolderScan.EnumerateFiles(scanRoot, True, CancellationToken.None)
        Assert.Single(partialFiles)
        Assert.Equal(Path.Combine(scanRoot, "ok.jpg"), partialFiles(0).FullName)

        ' Flat scan with exit 12 throws UnauthorizedAccessException.
        Assert.Throws(Of UnauthorizedAccessException)(Function() FolderScan.EnumerateFiles(scanRoot, False, CancellationToken.None))

        ' Root denial on recursive scan throws UnauthorizedAccessException.
        ConfigureFake(Function(req, ct)
                          Return New FileEngineProcessOutput With {.Started = True, .ExitCode = 12,
                              .StandardOutput = "{""schemaVersion"":1,""command"":""list"",""status"":""refused"",""verdict"":""Not proven"",""exitCode"":12,""reason"":""permission"",""numbers"":{""unreadableEntries"":1},""data"":{""root"":""" & scanRoot.Replace("\", "\\") & """,""incomplete"":true,""truncated"":false,""files"":[],""unreadable"":[{""path"":""" & scanRoot.Replace("\", "\\") & """}]}}"}
                      End Function)
        Assert.Throws(Of UnauthorizedAccessException)(Function() FolderScan.EnumerateFiles(scanRoot, True, CancellationToken.None))

        ' Missing root throws DirectoryNotFoundException.
        ConfigureFake(Function(req, ct)
                          Return New FileEngineProcessOutput With {.Started = True, .ExitCode = 11,
                              .StandardOutput = "{""schemaVersion"":1,""command"":""list"",""status"":""not-proven"",""verdict"":""Not proven"",""exitCode"":11,""reason"":""target-missing""}"}
                      End Function)
        Assert.Throws(Of DirectoryNotFoundException)(Function() FolderScan.EnumerateFiles(scanRoot, True, CancellationToken.None))

        ' Network/IO error maps to Transport failure.
        ConfigureFake(Function(req, ct)
                          Return New FileEngineProcessOutput With {.Started = True, .ExitCode = 15,
                              .StandardOutput = "{""schemaVersion"":1,""command"":""list"",""status"":""not-proven"",""verdict"":""Not proven"",""exitCode"":15,""reason"":""network""}"}
                      End Function)
        Dim transportEx As Exception = Assert.Throws(Of FileEngineOperationException)(Function() FolderScan.EnumerateFiles(scanRoot, True, CancellationToken.None))
        Assert.Equal(PathFailure.PathFailureKind.Transport, PathFailure.Classify(transportEx))

        ' Truncated listing falls back to ScanTree instead of returning a truncated list.
        File.WriteAllText(Path.Combine(scanRoot, "disk_file.jpg"), "hello")
        ConfigureFake(Function(req, ct)
                          Return New FileEngineProcessOutput With {.Started = True, .ExitCode = 0,
                              .StandardOutput = "{""schemaVersion"":1,""command"":""list"",""status"":""done"",""verdict"":""Done"",""exitCode"":0,""data"":{""root"":""" & scanRoot.Replace("\", "\\") & """,""incomplete"":false,""truncated"":true,""files"":[{""path"":""wrong.jpg"",""sizeBytes"":1}]}}"}
                      End Function)
        Dim fallbackFiles As List(Of FileInfo) = FolderScan.EnumerateFiles(scanRoot, True, CancellationToken.None)
        Assert.Single(fallbackFiles)
        Assert.Equal("disk_file.jpg", fallbackFiles(0).Name)

        ' Cancellation throws OperationCanceledException.
        Using cts As New CancellationTokenSource()
            cts.Cancel()
            Assert.Throws(Of OperationCanceledException)(Function() FolderScan.EnumerateFiles(scanRoot, True, cts.Token))
        End Using
    End Sub

    <Fact>
    Public Sub FolderScan_disabled_falls_back_in_process()
        Dim scanRoot As String = Path.Combine(_dir, "scan_fb")
        Directory.CreateDirectory(Path.Combine(scanRoot, "nested"))
        File.WriteAllText(Path.Combine(scanRoot, "a.jpg"), "1")
        File.WriteAllText(Path.Combine(scanRoot, "nested", "b.jpg"), "2")

        Environment.SetEnvironmentVariable(FileEngineBridge.DisableEnvVar, "1")
        FileEngineBridge.ConfigureForTests(isolation:=IsolatedOptions())

        Assert.Single(FolderScan.EnumerateFiles(scanRoot, False, CancellationToken.None))
        Assert.Equal(2, FolderScan.EnumerateFiles(scanRoot, True, CancellationToken.None).Count)
    End Sub

    ' ----------------------------------------------------- area (d): HostingProbesLive ----

    <Fact>
    Public Sub HostingProbesLive_routes_system_memory_drives_ports_and_services_with_privacy()
        Dim sysRoot As String = Path.GetPathRoot(Environment.SystemDirectory)
        If Not sysRoot.EndsWith("\", StringComparison.Ordinal) Then sysRoot &= "\"

        ConfigureFake(Function(req, ct)
                          Dim cmd As String = req.Arguments(0) & If(req.Arguments.Count > 1, " " & req.Arguments(1), "")
                          Select Case cmd
                              Case "query system"
                                  Return New FileEngineProcessOutput With {.Started = True, .ExitCode = 0,
                                      .StandardOutput = "{""schemaVersion"":1,""command"":""query system"",""status"":""done"",""verdict"":""Done"",""exitCode"":0,""data"":{""architecture"":""x64"",""osVersion"":""10.0.26100"",""osCaption"":""Microsoft Windows 11 Pro"",""logicalProcessors"":16,""totalPhysicalBytes"":17179869184}}"}
                              Case "query memory"
                                  Return New FileEngineProcessOutput With {.Started = True, .ExitCode = 0,
                                      .StandardOutput = "{""schemaVersion"":1,""command"":""query memory"",""status"":""done"",""verdict"":""Done"",""exitCode"":0,""data"":{""memory"":{""totalPhysicalBytes"":34359738368,""availablePhysicalBytes"":8589934592,""loadPercent"":75}}}"}
                              Case "query drives"
                                  Return New FileEngineProcessOutput With {.Started = True, .ExitCode = 0,
                                      .StandardOutput = "{""schemaVersion"":1,""command"":""query drives"",""status"":""done"",""verdict"":""Done"",""exitCode"":0,""data"":{""incomplete"":false,""drives"":[{""root"":""" & sysRoot.Replace("\", "\\") & """,""type"":""fixed"",""status"":""ready"",""totalBytes"":1048576000,""freeBytes"":524288000,""availableBytes"":262144000}]}}"}
                              Case "query ports"
                                  Return New FileEngineProcessOutput With {.Started = True, .ExitCode = 0,
                                      .StandardOutput = "{""schemaVersion"":1,""command"":""query ports"",""status"":""done"",""verdict"":""Done"",""exitCode"":0,""data"":{""ports"":[{""protocol"":""tcp"",""localAddress"":""192.168.1.42"",""localPort"":22022,""state"":""LISTEN"",""pid"":4321,""name"":""fms-exchange-server.exe""},{""protocol"":""tcp"",""localAddress"":""127.0.0.1"",""localPort"":22023,""state"":""LISTEN"",""pid"":555,""name"":""fms-share-worker.exe""},{""protocol"":""tcp"",""localAddress"":""0.0.0.0"",""localPort"":80,""state"":""LISTEN"",""pid"":999,""name"":""unrelated.exe""}]}}"}
                              Case "query services"
                                  Return New FileEngineProcessOutput With {.Started = True, .ExitCode = 0,
                                      .StandardOutput = "{""schemaVersion"":1,""command"":""query services"",""status"":""done"",""verdict"":""Done"",""exitCode"":0,""numbers"":{""refused"":0},""data"":{""services"":[{""name"":""FastMediaSorterCompanionSFTP"",""state"":""running"",""startup"":""automatic-delayed"",""account"":""NT AUTHORITY\\LocalService""}]}}"}
                              Case Else
                                  Return New FileEngineProcessOutput With {.Started = False, .FailureToken = "unexpected"}
                          End Select
                      End Function)

        Dim os As HostingReport.OsFacts = HostingProbesLive.ReadOs()
        Assert.True(os.Known)
        Assert.Equal("10.0.26100", os.Version)
        Assert.Equal(16, os.ProcessorCount)
        Assert.True(os.Is64BitOs)
        Assert.Equal(32768L, os.TotalMemoryMb)
        Assert.Equal(250L, os.SystemDriveFreeMb)
        Assert.Equal(1000L, os.SystemDriveTotalMb)

        Dim sockets As List(Of HostingReport.SocketFacts) = HostingProbesLive.ReadSockets()
        Assert.Equal(2, sockets.Count)
        Assert.Equal("fms-exchange-server", sockets(0).Process)
        Assert.Equal("one address", sockets(0).Scope)
        Assert.DoesNotContain("192.168.1.42", sockets(0).Scope)
        Assert.Equal("loopback", sockets(1).Scope)

        Assert.Equal("any IPv4", HostingProbesLive.ScopeOfAddressText("0.0.0.0"))
        Assert.Equal("any IPv6", HostingProbesLive.ScopeOfAddressText("::"))
        Assert.Equal("loopback", HostingProbesLive.ScopeOfAddressText("127.0.0.1"))
        Assert.Equal("loopback", HostingProbesLive.ScopeOfAddressText("::1"))
        Assert.Equal("one address", HostingProbesLive.ScopeOfAddressText("10.0.0.5"))

        Dim svc As HostingReport.ServiceFacts = HostingProbesLive.ReadService("FastMediaSorterCompanionSFTP")
        Assert.True(svc.Registered)
        Assert.Equal("Running", svc.State)
        Assert.Equal("Automatic (delayed)", svc.StartType)
        Assert.Equal("NT AUTHORITY\LocalService", svc.Account)

        Dim missingSvc As HostingReport.ServiceFacts = HostingProbesLive.ReadService("NoSuchService_FmsTest")
        Assert.False(missingSvc.Registered)

        ' Fallback parity when disabled
        Environment.SetEnvironmentVariable(FileEngineBridge.DisableEnvVar, "1")
        FileEngineBridge.ConfigureForTests(isolation:=IsolatedOptions())
        Dim fbOs As HostingReport.OsFacts = HostingProbesLive.ReadOs()
        Assert.True(fbOs.Known)
        Assert.True(fbOs.TotalMemoryMb > 0L)
        Assert.NotNull(HostingProbesLive.ReadSockets())
        Assert.False(HostingProbesLive.ReadService("NoSuchService_FmsTest_2").Registered)
    End Sub

    <Fact>
    Public Sub HostingProbesLive_falls_back_gracefully_on_cliVersion_1_1_manifest()
        ConfigureFake(Function(req, ct)
                          Dim cmd As String = req.Arguments(0) & If(req.Arguments.Count > 1, " " & req.Arguments(1), "")
                          Select Case cmd
                              Case "query system"
                                  Return New FileEngineProcessOutput With {.Started = True, .ExitCode = 0,
                                      .StandardOutput = "{""schemaVersion"":1,""command"":""query system"",""status"":""done"",""verdict"":""Done"",""exitCode"":0,""data"":{""architecture"":""x64"",""osVersion"":""10.0.26200"",""logicalProcessors"":8,""totalPhysicalBytes"":8589934592}}"}
                              Case "query drives"
                                  Return New FileEngineProcessOutput With {.Started = True, .ExitCode = 0,
                                      .StandardOutput = "{""schemaVersion"":1,""command"":""query drives"",""status"":""done"",""verdict"":""Done"",""exitCode"":0,""data"":{""incomplete"":false,""drives"":[{""root"":""C:\\"",""type"":""fixed"",""status"":""ready"",""totalBytes"":104857600,""freeBytes"":52428800}]}}"}
                              Case Else
                                  Throw New InvalidOperationException("Unexpected v1.2 call on v1.1 manifest: " & cmd)
                          End Select
                      End Function, includeV12:=False)

        Dim os As HostingReport.OsFacts = HostingProbesLive.ReadOs()
        Assert.True(os.Known)
        Assert.Equal(8192L, os.TotalMemoryMb)
        Assert.NotNull(HostingProbesLive.ReadSockets())
        Assert.False(HostingProbesLive.ReadService("NoSuchService_FmsTest_v11").Registered)
    End Sub

End Class
#End If
