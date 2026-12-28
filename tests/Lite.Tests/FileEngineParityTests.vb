Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System
Imports System.Collections.Generic
Imports System.IO
Imports System.IO.Compression
Imports System.Linq
Imports System.Security.Cryptography
Imports System.Text
Imports System.Threading
Imports Xunit

#If Not NETFRAMEWORK Then
Imports Sza.FileEngineKit

''' <summary>
''' Unit and Rung 3 parity tests for FMSWIN-1313 (WINDOWS-FILE-ENGINE v0.1):
''' local ZIP routing, fdsec verify Tier A env-var credential handling, OcrPackDownload hash routing,
''' E14 (FMS_FILEDO_DISABLE=1), E15 (unsupported/blocked fallback + MinVersion preservation),
''' and E16 (payload/filedo/filedo.carried isolation).
''' </summary>
<Collection("FileEngineBridge")>
Public Class FileEngineParityTests
    Implements IDisposable

    Private ReadOnly _dir As String
    Private ReadOnly _isolatedStateDir As String
    Private ReadOnly _savedDisable As String

    Public Sub New()
        _dir = Path.Combine(Path.GetTempPath(), "fms_file_engine_parity_" & Guid.NewGuid().ToString("N"))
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

    Private Shared Function FindRepoRoot() As String
        Dim dir As String = AppContext.BaseDirectory
        While Not String.IsNullOrEmpty(dir)
            If File.Exists(Path.Combine(dir, "FastMediaSorter.sln")) Then Return dir
            dir = Path.GetDirectoryName(dir)
        End While
        Throw New InvalidOperationException("Could not find repository root from " & AppContext.BaseDirectory)
    End Function

    Private Shared Function BuildManifestJson(Optional includeArchiveTest As Boolean = True,
                                              Optional includeBulkExtract As Boolean = True,
                                              Optional cliVersion As String = "1.2") As String
        Dim archiveTestJson As String = If(includeArchiveTest,
            ",{""name"":""archive test"",""options"":[""--json"",""nohist""],""supportsJson"":true}",
            "")
        Dim extractOpts As String = If(includeBulkExtract,
            """--entry"",""--out"",""to"",""--max-files"",""--max-bytes"",""--permanent"",""--replace"",""--json"",""nohist""",
            """--entry"",""--out"",""--replace"",""--json"",""nohist""")
        Return "{""cliVersion"":""" & cliVersion & """,""schemaVersion"":1,""product"":""filedo"",""families"":[{""name"":""target-first"",""operations"":[" &
               "{""name"":""archive list"",""options"":[""--json"",""nohist""],""supportsJson"":true}," &
               "{""name"":""archive extract"",""options"":[" & extractOpts & "],""supportsJson"":true}," &
               "{""name"":""hash"",""options"":[""--algo"",""--json"",""nohist""],""supportsJson"":true}," &
               "{""name"":""compare"",""options"":[""--strict"",""--by-hash"",""--json"",""nohist""],""supportsJson"":true}," &
               "{""name"":""sizes"",""options"":[""--json"",""nohist""],""supportsJson"":true}," &
               "{""name"":""list"",""options"":[""--depth"",""--name"",""--type"",""--json"",""nohist""],""supportsJson"":true}" &
               archiveTestJson &
               "]},{""name"":""fdsec"",""operations"":[" &
               "{""name"":""fdsec verify"",""options"":[""pe:"",""--json"",""nohist""],""supportsJson"":true}" &
               "]}]}"
    End Function

    Private NotInheritable Class FakeDiscoveryEnvironment
        Implements IFileEngineDiscoveryEnvironment

        Public Property ExePath As String = ""
        Public Property ManifestJson As String = BuildManifestJson()
        Public Property InstallRecords As IReadOnlyList(Of FileEngineInstallRecord) = Array.Empty(Of FileEngineInstallRecord)()
        Public Property PathDirectories As IReadOnlyList(Of String) = Array.Empty(Of String)()
        Public Property RealAppDir As String = ""
        Public Property ExistingFiles As HashSet(Of String) = New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)

        Public Function GetEnvironmentVariable(name As String) As String Implements IFileEngineDiscoveryEnvironment.GetEnvironmentVariable
            If String.Equals(name, FileEngineBridge.DisableEnvVar, StringComparison.OrdinalIgnoreCase) Then
                Return If(Environment.GetEnvironmentVariable(FileEngineBridge.DisableEnvVar), "")
            End If
            If String.Equals(name, FileEngineBridge.OverrideEnvVar, StringComparison.OrdinalIgnoreCase) Then Return ExePath
            Return ""
        End Function

        Public Function FileExists(path As String) As Boolean Implements IFileEngineDiscoveryEnvironment.FileExists
            Dim norm As String = FileEngineBridge.NormalizeAbsolutePath(path)
            If norm.Length = 0 Then Return False
            If ExePath.Length > 0 AndAlso String.Equals(norm, FileEngineBridge.NormalizeAbsolutePath(ExePath), StringComparison.OrdinalIgnoreCase) Then
                Return True
            End If
            Return ExistingFiles.Contains(norm)
        End Function

        Public Function GetLastWriteTimeUtc(path As String) As DateTime Implements IFileEngineDiscoveryEnvironment.GetLastWriteTimeUtc
            Return New DateTime(2026, 12, 26, 18, 0, 0, DateTimeKind.Utc)
        End Function

        Public Function ResolveFinalPath(path As String) As String Implements IFileEngineDiscoveryEnvironment.ResolveFinalPath
            Return FileEngineBridge.NormalizeAbsolutePath(path)
        End Function

        Public Function ReadInstallRecords() As IReadOnlyList(Of FileEngineInstallRecord) Implements IFileEngineDiscoveryEnvironment.ReadInstallRecords
            Return InstallRecords
        End Function

        Public Function ReadRegisteredApplicationCommand(exeName As String) As String Implements IFileEngineDiscoveryEnvironment.ReadRegisteredApplicationCommand
            Return ""
        End Function

        Public Function GetPathDirectories() As IReadOnlyList(Of String) Implements IFileEngineDiscoveryEnvironment.GetPathDirectories
            Return PathDirectories
        End Function

        Public Function GetRealApplicationDirectory() As String Implements IFileEngineDiscoveryEnvironment.GetRealApplicationDirectory
            Return RealAppDir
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

    Private Function ConfigureFake(handler As Func(Of FileEngineProcessRequest, CancellationToken, FileEngineProcessOutput),
                                   Optional includeArchiveTest As Boolean = True,
                                   Optional includeBulkExtract As Boolean = True,
                                   Optional cliVersion As String = "1.2") As FakeProcessTransport
        Dim transport As New FakeProcessTransport With {.Handler = handler}
        Dim discEnv As New FakeDiscoveryEnvironment With {
            .ExePath = Path.Combine(_dir, "stub", "filedo.exe"),
            .ManifestJson = BuildManifestJson(includeArchiveTest, includeBulkExtract, cliVersion)
        }
        FileEngineBridge.ConfigureForTests(
            discoveryEnvironment:=discEnv,
            tierATransport:=transport,
            isolation:=IsolatedOptions())
        Return transport
    End Function

    Private Function CreateSampleZip(fileName As String, entries As Dictionary(Of String, Byte()), Optional symlinkEntry As String = "") As String
        Dim zipPath As String = Path.Combine(_dir, fileName)
        Using archive As ZipArchive = ZipFile.Open(zipPath, ZipArchiveMode.Create)
            For Each kv As KeyValuePair(Of String, Byte()) In entries
                Dim e As ZipArchiveEntry = archive.CreateEntry(kv.Key)
                If Not kv.Key.EndsWith("/", StringComparison.Ordinal) Then
                    Using s As Stream = e.Open()
                        s.Write(kv.Value, 0, kv.Value.Length)
                    End Using
                End If
            Next
            If symlinkEntry.Length > 0 Then
                Dim se As ZipArchiveEntry = archive.CreateEntry(symlinkEntry)
                se.ExternalAttributes = -1577123840 ' 0xA1FF0000 Unix symlink
                Using s As Stream = se.Open()
                    Dim b As Byte() = Encoding.ASCII.GetBytes("target")
                    s.Write(b, 0, b.Length)
                End Using
            End If
        End Using
        Return zipPath
    End Function

    Private Shared Function Crc32Hex(bytes As Byte()) As String
        Using ms As New MemoryStream(bytes)
            Return VerifiedZipWriter.Digest(ms, bytes.Length, CancellationToken.None).Crc32.ToString("x8")
        End Using
    End Function

    Private Shared Function Sha256Hex(bytes As Byte()) As String
        Return Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant()
    End Function

    ' ------------------------------------------------------------- argument builders ----

    <Fact>
    Public Sub Archive_and_fdsec_argument_builders_match_contract_and_omit_secret_values()
        Assert.Equal(New String() {"archive", "list", "C:\a.zip"}, FileEngineBridge.BuildArchiveListArguments("C:\a.zip"))
        Assert.Equal(New String() {"archive", "test", "C:\a.zip"}, FileEngineBridge.BuildArchiveTestArguments("C:\a.zip"))
        Assert.Equal(New String() {"archive", "extract", "C:\a.zip", "--entry", "dir/p.txt", "--out", "C:\out.txt"},
                     FileEngineBridge.BuildArchiveExtractEntryArguments("C:\a.zip", "dir/p.txt", "C:\out.txt"))
        Assert.Equal(New String() {"archive", "extract", "C:\a.zip", "to", "C:\out", "--permanent", "--max-files", "100", "--max-bytes", "2048"},
                     FileEngineBridge.BuildArchiveExtractDirectoryArguments("C:\a.zip", "C:\out", 100, 2048L))
        Assert.Equal(New String() {"fdsec", "verify", "C:\v.fd-sec", "pe:" & FileEngineBridge.FdSecVerifyEnvVar},
                     FileEngineBridge.BuildFdSecVerifyArguments("C:\v.fd-sec"))
    End Sub

    ' ----------------------------------------------------- area (a): local ZIP routing ----

    <Fact>
    Public Sub ArchiveExtractionReader_routes_local_zip_through_list_test_extract_and_populates_digest()
        Dim payloadBytes As Byte() = Encoding.UTF8.GetBytes("hello filedo")
        Dim zipPath As String = CreateSampleZip("local.zip", New Dictionary(Of String, Byte()) From {
            {"folder/hello.txt", payloadBytes}
        })
        Dim stage As String = Path.Combine(_dir, "stage_ok")
        Dim crcHex As String = Crc32Hex(payloadBytes)

        Dim transport As FakeProcessTransport = ConfigureFake(
            Function(req, ct)
                If req.Arguments(0) = "archive" AndAlso req.Arguments(1) = "list" Then
                    Return New FileEngineProcessOutput With {
                        .Started = True, .ExitCode = 0,
                        .StandardOutput = "{""schemaVersion"":1,""command"":""archive"",""status"":""done"",""verdict"":""Done"",""exitCode"":0,""data"":{""entries"":[{""path"":""folder/hello.txt"",""dir"":false,""uncompressedSize"":" & payloadBytes.Length & ",""compressedSize"":" & payloadBytes.Length & ",""crc32"":""" & crcHex & """}]}}"
                    }
                End If
                If req.Arguments(0) = "archive" AndAlso req.Arguments(1) = "test" Then
                    Return New FileEngineProcessOutput With {
                        .Started = True, .ExitCode = 0,
                        .StandardOutput = "{""schemaVersion"":1,""command"":""archive"",""status"":""done"",""verdict"":""Passed"",""exitCode"":0,""numbers"":{""entryCount"":1,""testedEntries"":1,""brokenEntries"":0,""unreadableEntries"":0}}"
                    }
                End If
                If req.Arguments(0) = "archive" AndAlso req.Arguments(1) = "extract" Then
                    Dim outIdx As Integer = -1
                    For i As Integer = 0 To req.Arguments.Count - 1
                        If req.Arguments(i) = "--out" Then outIdx = i + 1
                    Next
                    Assert.True(outIdx > 0 AndAlso outIdx < req.Arguments.Count)
                    File.WriteAllBytes(req.Arguments(outIdx), payloadBytes)
                    Return New FileEngineProcessOutput With {
                        .Started = True, .ExitCode = 0,
                        .StandardOutput = "{""schemaVersion"":1,""command"":""archive"",""status"":""done"",""verdict"":""Done"",""exitCode"":0,""numbers"":{""size"":" & payloadBytes.Length & "}}"
                    }
                End If
                Throw New InvalidOperationException("Unexpected verb")
            End Function)

        Dim plan As ArchiveExtractionPlan = ArchiveExtractionReader.Extract(zipPath, stage, CancellationToken.None)
        Assert.Equal(3, transport.Requests.Count)
        Assert.Single(plan.Items)
        Assert.NotNull(plan.Items(0).Digest)
        Assert.Equal(payloadBytes, File.ReadAllBytes(Path.Combine(stage, "folder", "hello.txt")))
        Assert.Equal(Sha256Hex(payloadBytes), Convert.ToHexString(plan.Items(0).Digest.Sha256).ToLowerInvariant())
    End Sub

    <Fact>
    Public Sub ArchiveExtractionReader_handles_v11_without_archive_test_and_refuses_symlinks_and_failed_test()
        Dim data As Byte() = Encoding.UTF8.GetBytes("ok")
        Dim zipPath As String = CreateSampleZip("v11.zip", New Dictionary(Of String, Byte()) From {{"a.txt", data}})
        Dim crcHex As String = Crc32Hex(data)

        ' cliVersion=1.1 without archive test succeeds via list + extract
        Dim v11Transport As FakeProcessTransport = ConfigureFake(
            Function(req, ct)
                If req.Arguments(1) = "list" Then
                    Return New FileEngineProcessOutput With {
                        .Started = True, .ExitCode = 0,
                        .StandardOutput = "{""schemaVersion"":1,""command"":""archive"",""status"":""done"",""verdict"":""Done"",""exitCode"":0,""data"":{""entries"":[{""path"":""a.txt"",""dir"":false,""uncompressedSize"":2,""compressedSize"":2,""crc32"":""" & crcHex & """}]}}"
                    }
                End If
                If req.Arguments(1) = "extract" Then
                    For i As Integer = 0 To req.Arguments.Count - 1
                        If req.Arguments(i) = "--out" Then File.WriteAllBytes(req.Arguments(i + 1), data)
                    Next
                    Return New FileEngineProcessOutput With {
                        .Started = True, .ExitCode = 0,
                        .StandardOutput = "{""schemaVersion"":1,""command"":""archive"",""status"":""done"",""verdict"":""Done"",""exitCode"":0,""numbers"":{""size"":2}}"
                    }
                End If
                Throw New InvalidOperationException("Unexpected v1.2 call on v1.1 manifest")
            End Function, includeArchiveTest:=False, includeBulkExtract:=False, cliVersion:="1.1")

        Dim stageV11 As String = Path.Combine(_dir, "stage_v11")
        ArchiveExtractionReader.Extract(zipPath, stageV11, CancellationToken.None)
        Assert.Equal(2, v11Transport.Requests.Count)
        Assert.Equal(data, File.ReadAllBytes(Path.Combine(stageV11, "a.txt")))

        ' Failed archive test refuses before creating stage directory
        ConfigureFake(
            Function(req, ct)
                If req.Arguments(1) = "list" Then
                    Return New FileEngineProcessOutput With {
                        .Started = True, .ExitCode = 0,
                        .StandardOutput = "{""schemaVersion"":1,""command"":""archive"",""status"":""done"",""verdict"":""Done"",""exitCode"":0,""data"":{""entries"":[{""path"":""a.txt"",""dir"":false,""uncompressedSize"":2,""compressedSize"":2,""crc32"":""" & crcHex & """}]}}"
                    }
                End If
                Return New FileEngineProcessOutput With {
                    .Started = True, .ExitCode = 1,
                    .StandardOutput = "{""schemaVersion"":1,""command"":""archive"",""status"":""defect"",""verdict"":""Failed"",""exitCode"":1,""numbers"":{""entryCount"":1,""testedEntries"":1,""brokenEntries"":1,""unreadableEntries"":0}}"
                }
            End Function)
        Dim stageBad As String = Path.Combine(_dir, "stage_badtest")
        Assert.Equal(ArchiveFailure.Verification,
                     Assert.Throws(Of ArchiveSafetyException)(Function() ArchiveExtractionReader.Extract(zipPath, stageBad, CancellationToken.None)).Reason)
        Assert.False(Directory.Exists(stageBad))

        ' Unix symlink entry refused by header pre-screen before any FileDO call or stage creation
        Dim symZip As String = CreateSampleZip("sym.zip", New Dictionary(Of String, Byte()) From {{"safe.txt", data}}, symlinkEntry:="link")
        Dim symTransport As FakeProcessTransport = ConfigureFake(
            Function(req, ct)
                Throw New InvalidOperationException("Must not call FileDO on symlink zip")
            End Function)
        Dim stageSym As String = Path.Combine(_dir, "stage_sym")
        Assert.Equal(ArchiveFailure.Link,
                     Assert.Throws(Of ArchiveSafetyException)(Function() ArchiveExtractionReader.Extract(symZip, stageSym, CancellationToken.None)).Reason)
        Assert.Empty(symTransport.Requests)
        Assert.False(Directory.Exists(stageSym))

        ' allowFileEngine:=False bypasses FileDO completely
        Dim bypassTransport As FakeProcessTransport = ConfigureFake(
            Function(req, ct)
                Throw New InvalidOperationException("Must bypass FileDO")
            End Function)
        Dim stageBypass As String = Path.Combine(_dir, "stage_bypass")
        ArchiveExtractionReader.Extract(zipPath, stageBypass, CancellationToken.None, allowFileEngine:=False)
        Assert.Empty(bypassTransport.Requests)
        Assert.Equal(data, File.ReadAllBytes(Path.Combine(stageBypass, "a.txt")))
    End Sub

    ' ------------------------------------------------------- area (b): fdsec verify ----

    <Fact>
    Public Sub FdSecVerify_passes_credential_only_in_child_env_omits_nohist_and_maps_outcomes()
        Dim container As String = Path.Combine(_dir, "vault.fd-sec")
        File.WriteAllBytes(container, New Byte(31) {})
        Dim secret As String = "s3cr3t-passphrase"
        Dim secretBytes As Byte() = Encoding.UTF8.GetBytes(secret)

        Dim transport As FakeProcessTransport = ConfigureFake(
            Function(req, ct)
                Assert.DoesNotContain(secret, req.Arguments)
                Assert.DoesNotContain("nohist", req.Arguments)
                Assert.Contains("pe:" & FileEngineBridge.FdSecVerifyEnvVar, req.Arguments)
                Assert.Equal(secret, req.EnvironmentVariables(FileEngineBridge.FdSecVerifyEnvVar))
                Assert.Equal(_isolatedStateDir, req.EnvironmentVariables(FileEngineIsolation.StateDirEnvVar))
                Assert.Null(Environment.GetEnvironmentVariable(FileEngineBridge.FdSecVerifyEnvVar))
                Return New FileEngineProcessOutput With {
                    .Started = True, .ExitCode = 0,
                    .StandardOutput = "{""schemaVersion"":1,""command"":""fdsec verify"",""status"":""done"",""verdict"":""Passed"",""exitCode"":0}"
                }
            End Function)

        Dim res As FileEngineFdSecVerifyResult = Nothing
        Assert.True(FileEngineBridge.TryVerifyFdSecContainer(container, secretBytes, CancellationToken.None, res))
        Assert.Equal(FileEngineFdSecVerifyOutcome.Verified, res.Outcome)
        Assert.Single(transport.Requests)

        ' Empty and NUL-containing credentials fall back immediately without spawning
        Dim emptyRes As FileEngineFdSecVerifyResult = Nothing
        Assert.False(FileEngineBridge.TryVerifyFdSecContainer(container, Array.Empty(Of Byte)(), CancellationToken.None, emptyRes))
        Assert.Equal(FileEngineFdSecVerifyOutcome.FallbackRequired, emptyRes.Outcome)
        Assert.False(FileEngineBridge.TryVerifyFdSecContainer(container, New Byte() {65, 0, 66}, CancellationToken.None, emptyRes))
        Assert.Equal(FileEngineFdSecVerifyOutcome.FallbackRequired, emptyRes.Outcome)
        Assert.Single(transport.Requests)

        ' Outcome mappings: 20, 21, 22, 16, 12
        Dim cases As (ExitCode As Integer, Reason As String, Expected As FileEngineFdSecVerifyOutcome)() = {
            (20, "credential-or-tamper", FileEngineFdSecVerifyOutcome.CredentialOrTamper),
            (21, "damaged", FileEngineFdSecVerifyOutcome.Damaged),
            (22, "unsupported", FileEngineFdSecVerifyOutcome.Unsupported),
            (16, "cancelled", FileEngineFdSecVerifyOutcome.Stopped),
            (12, "access-denied", FileEngineFdSecVerifyOutcome.IoError)
        }
        For Each c In cases
            ConfigureFake(Function(req, ct) New FileEngineProcessOutput With {
                .Started = True, .ExitCode = c.ExitCode,
                .StandardOutput = "{""schemaVersion"":1,""command"":""fdsec verify"",""status"":""defect"",""verdict"":""Failed"",""exitCode"":" & c.ExitCode & ",""reason"":""" & c.Reason & """}"
            })
            Dim outRes As FileEngineFdSecVerifyResult = Nothing
            Assert.True(FileEngineBridge.TryVerifyFdSecContainer(container, secretBytes, CancellationToken.None, outRes))
            Assert.Equal(c.Expected, outRes.Outcome)
        Next
    End Sub

    ' ----------------------------------------------- area (c): OcrPackDownload hash ----

    <Fact>
    Public Sub OcrPackDownload_VerifyDigest_routes_through_file_engine_hash()
        Dim target As String = Path.Combine(_dir, "rus.traineddata")
        Dim content As Byte() = Encoding.UTF8.GetBytes("traineddata bytes")
        File.WriteAllBytes(target, content)
        Dim expectedHex As String = Sha256Hex(content)

        Dim transport As FakeProcessTransport = ConfigureFake(
            Function(req, ct)
                Assert.Equal("hash", req.Arguments(0))
                Assert.Contains("--algo", req.Arguments)
                Assert.Contains("sha256", req.Arguments)
                Return New FileEngineProcessOutput With {
                    .Started = True, .ExitCode = 0,
                    .StandardOutput = "{""schemaVersion"":1,""command"":""hash"",""status"":""done"",""verdict"":""Done"",""exitCode"":0,""data"":{""hash"":""" & expectedHex & """}}"
                }
            End Function)

        Assert.True(OcrPackDownload.VerifyDigest(target, expectedHex.ToUpperInvariant()))
        Assert.Single(transport.Requests)
    End Sub

    ' ----------------------------------------------------- Rung 3 E14: disable parity ----

    <Fact>
    Public Sub E14_disable_switch_runs_all_migrated_flows_in_process_without_spawning()
        Dim fileA As String = Path.Combine(_dir, "a.bin")
        Dim data As Byte() = Encoding.UTF8.GetBytes("parity payload")
        File.WriteAllBytes(fileA, data)
        Dim hex As String = Sha256Hex(data)

        Dim dirLeft As String = Path.Combine(_dir, "cmp_l")
        Dim dirRight As String = Path.Combine(_dir, "cmp_r")
        Directory.CreateDirectory(dirLeft)
        Directory.CreateDirectory(dirRight)
        File.WriteAllBytes(Path.Combine(dirLeft, "f.bin"), data)
        File.WriteAllBytes(Path.Combine(dirRight, "f.bin"), data)

        Dim zipPath As String = CreateSampleZip("e14.zip", New Dictionary(Of String, Byte()) From {{"x.bin", data}})
        Dim stage As String = Path.Combine(_dir, "e14_stage")

        Dim transport As FakeProcessTransport = ConfigureFake(
            Function(req, ct)
                Throw New InvalidOperationException("Transport must not run when FMS_FILEDO_DISABLE=1")
            End Function)
        Environment.SetEnvironmentVariable(FileEngineBridge.DisableEnvVar, "1")

        Assert.Equal(SHA256.HashData(data), FileEngineBridge.ComputeFileSha256(fileA))
        Assert.True(FileEngineBridge.CompareDirectories(dirLeft, dirRight, byHash:=True))
        Assert.Equal(data.LongLength, CacheUsageMeasure.FlatBytes(dirLeft, "*.bin"))
        Assert.Equal(data.LongLength, CacheUsageMeasure.TreeBytes(dirLeft))
        Assert.Single(FolderScan.EnumerateFiles(dirLeft, True, CancellationToken.None))
        ArchiveExtractionReader.Extract(zipPath, stage, CancellationToken.None)
        Assert.Equal(data, File.ReadAllBytes(Path.Combine(stage, "x.bin")))
        Assert.True(OcrPackDownload.VerifyDigest(fileA, hex))

        Dim verifyRes As FileEngineFdSecVerifyResult = Nothing
        Assert.False(FileEngineBridge.TryVerifyFdSecContainer(fileA, Encoding.UTF8.GetBytes("pw"), CancellationToken.None, verifyRes))
        Assert.Equal(FileEngineFdSecVerifyOutcome.FallbackRequired, verifyRes.Outcome)
        Assert.Empty(transport.Requests)
    End Sub

    ' -------------------------------------------- Rung 3 E15: blocked & reach floor ----

    <Fact>
    Public Sub E15_blocked_engine_falls_back_silently_and_manifests_preserve_reach_floor()
        Dim filePath As String = Path.Combine(_dir, "blocked.bin")
        Dim data As Byte() = Encoding.UTF8.GetBytes("fallback works")
        File.WriteAllBytes(filePath, data)

        ConfigureFake(Function(req, ct) New FileEngineProcessOutput With {
            .Started = False,
            .BlockedOrQuarantined = True,
            .FailureToken = "blocked-win32-225"
        })
        Assert.Equal(SHA256.HashData(data), FileEngineBridge.ComputeFileSha256(filePath))
        Assert.True(OcrPackDownload.VerifyDigest(filePath, Sha256Hex(data)))

        Dim repoRoot As String = FindRepoRoot()
        Dim issText As String = File.ReadAllText(Path.Combine(repoRoot, "publishing", "installer", "FastMediaSorter.iss"))
        Assert.Contains("MinVersion=6.1", issText)

        Dim appxText As String = File.ReadAllText(Path.Combine(repoRoot, "publishing", "msix", "AppxManifest.xml"))
        Assert.Contains("MinVersion=""10.0.17763.0""", appxText)

        Dim net48Proj As String = File.ReadAllText(Path.Combine(repoRoot, "src", "FastMediaSorter.vbproj"))
        Assert.Contains("NETFRAMEWORK=True", net48Proj)
        Assert.Contains("<PlatformTarget>x86</PlatformTarget>", net48Proj)
        Assert.DoesNotContain("Sza.FileEngineKit", net48Proj)
    End Sub

    ' --------------------------------------------- Rung 3 E16: carried copy privacy ----

    <Fact>
    Public Sub E16_carried_payload_is_isolated_from_shared_discovery_and_install_records()
        Dim repoRoot As String = FindRepoRoot()
        Dim payloadDir As String = Path.Combine(repoRoot, "payload", "filedo")
        Assert.True(File.Exists(Path.Combine(payloadDir, "filedo.carried")))
        Assert.Equal(0L, New FileInfo(Path.Combine(payloadDir, "filedo.carried")).Length)
        Assert.True(File.Exists(Path.Combine(payloadDir, "LICENSE")))
        Assert.True(File.Exists(Path.Combine(payloadDir, "THIRD-PARTY-NOTICES.txt")))

        ' Fake discovery: a copy beside filedo.carried must be skipped during shared discovery
        ' and selected only as PrivateCarried.
        Dim appDir As String = Path.Combine(_dir, "app")
        Dim carriedDir As String = Path.Combine(appDir, "filedo")
        Dim carriedExe As String = Path.Combine(carriedDir, "filedo.exe")
        Dim marker As String = Path.Combine(carriedDir, "filedo.carried")
        Dim env As New FakeDiscoveryEnvironment With {
            .ExePath = "",
            .RealAppDir = appDir,
            .PathDirectories = New String() {carriedDir},
            .InstallRecords = New FileEngineInstallRecord() {
                New FileEngineInstallRecord With {.ProductId = "Fake", .Exe = carriedExe}
            },
            .ExistingFiles = New HashSet(Of String)(StringComparer.OrdinalIgnoreCase) From {carriedExe, marker}
        }
        Dim discovery As New FileEngineDiscovery(env)
        Dim resolved As FileEngineDiscoveryResult = discovery.Resolve(New FileEngineDiscoveryOptions With {.AppEnvPrefix = "FMS", .MinCliVersion = "1.0"})
        Assert.True(resolved.Resolved)
        Assert.Equal(FileEngineSourceKind.PrivateCarried, resolved.Source)
        Assert.Equal(FileEngineBridge.NormalizeAbsolutePath(carriedExe), resolved.ExePath)

        ' Packaging manifests must not register filedo.exe in HKCU\Software\SZA\Programs\* or MSIX <Application>.
        Dim issText As String = File.ReadAllText(Path.Combine(repoRoot, "publishing", "installer", "FastMediaSorter.iss"))
        Assert.DoesNotMatch("Software\\SZA\\Programs\\.*filedo", issText)
        Dim serverIssText As String = File.ReadAllText(Path.Combine(repoRoot, "publishing", "installer", "FastMediaSorterServer.iss"))
        Assert.DoesNotMatch("Software\\SZA\\Programs\\.*filedo", serverIssText)
        Dim appxText As String = File.ReadAllText(Path.Combine(repoRoot, "publishing", "msix", "AppxManifest.xml"))
        Assert.DoesNotContain("filedo.exe", appxText, StringComparison.OrdinalIgnoreCase)
    End Sub

End Class
#Else
''' <summary>
''' Rung 3 E15 (net48 x86 leg, FMSWIN-1313): proves net48 executes in-process with zero Sza.FileEngineKit load.
''' </summary>
Public Class FileEngineParityNet48Tests

    <Fact>
    Public Sub E15_net48_hashes_in_process_without_loading_FileEngineKit()
        Dim tempFile As String = Path.Combine(Path.GetTempPath(), "fms_net48_e15_" & Guid.NewGuid().ToString("N") & ".bin")
        Try
            Dim payload As Byte() = Encoding.UTF8.GetBytes("net48 in-process")
            File.WriteAllBytes(tempFile, payload)
            Dim expected As String
            Using sha As SHA256 = SHA256.Create()
                expected = BitConverter.ToString(sha.ComputeHash(payload)).Replace("-", "").ToLowerInvariant()
            End Using
            Assert.True(OcrPackDownload.VerifyDigest(tempFile, expected))
            Assert.DoesNotContain(AppDomain.CurrentDomain.GetAssemblies(),
                                  Function(a) String.Equals(a.GetName().Name, "Sza.FileEngineKit", StringComparison.OrdinalIgnoreCase))
        Finally
            Try
                If File.Exists(tempFile) Then File.Delete(tempFile)
            Catch
            End Try
        End Try
    End Sub

End Class
#End If
