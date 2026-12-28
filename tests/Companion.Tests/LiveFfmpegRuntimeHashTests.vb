Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System
Imports System.Collections.Generic
Imports System.IO
Imports System.Security.Cryptography
Imports System.Text
Imports System.Threading
Imports FastMediaSorterCompanion
Imports Sza.FileEngineKit
Imports Xunit

''' <summary>
''' Unit tests for LiveFfmpegRuntime.Sha256OfFile routing through FileEngineBridge hash --algo sha256
''' with FMS_FILEDO_DISABLE=1 in-process fallback parity (FMSWIN-1313, E14).
''' </summary>
<Collection(ScheduledCollection.Name)>
Public Class LiveFfmpegRuntimeHashTests
    Implements IDisposable

    Private ReadOnly _dir As String
    Private ReadOnly _savedDisable As String

    Public Sub New()
        _dir = Path.Combine(Path.GetTempPath(), "fms_live_ffmpeg_hash_" & Guid.NewGuid().ToString("N"))
        Directory.CreateDirectory(_dir)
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

    Private NotInheritable Class FakeDiscoveryEnvironment
        Implements IFileEngineDiscoveryEnvironment

        Public Property ExePath As String = ""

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
            Return New DateTime(2026, 12, 26, 18, 0, 0, DateTimeKind.Utc)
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
                .StandardOutput = "{""cliVersion"":""1.2"",""schemaVersion"":1,""product"":""filedo"",""families"":[{""name"":""target-first"",""operations"":[{""name"":""hash"",""options"":[""--algo"",""--json"",""nohist""],""supportsJson"":true}]}]}"
            }
        End Function
    End Class

    Private NotInheritable Class FakeTransport
        Implements IFileEngineProcessTransport

        Public ReadOnly Requests As New List(Of FileEngineProcessRequest)()
        Public Property Handler As Func(Of FileEngineProcessRequest, CancellationToken, FileEngineProcessOutput)

        Public Function Execute(request As FileEngineProcessRequest, cancellationToken As CancellationToken) As FileEngineProcessOutput Implements IFileEngineProcessTransport.Execute
            Requests.Add(request)
            Return Handler.Invoke(request, cancellationToken)
        End Function
    End Class

    <Fact>
    Public Sub Sha256OfFile_routes_through_file_engine_and_falls_back_when_disabled()
        Dim filePath As String = Path.Combine(_dir, "ffmpeg.zip")
        Dim content As Byte() = Encoding.UTF8.GetBytes("ffmpeg zip bytes")
        File.WriteAllBytes(filePath, content)
        Dim expectedHex As String = Convert.ToHexString(SHA256.HashData(content)).ToLowerInvariant()

        Dim transport As New FakeTransport With {
            .Handler = Function(req, ct)
                           Assert.Equal("hash", req.Arguments(0))
                           Assert.Contains("--algo", req.Arguments)
                           Assert.Contains("sha256", req.Arguments)
                           Return New FileEngineProcessOutput With {
                               .Started = True,
                               .ExitCode = 0,
                               .StandardOutput = "{""schemaVersion"":1,""command"":""hash"",""status"":""done"",""verdict"":""Done"",""exitCode"":0,""data"":{""hash"":""" & expectedHex & """}}"
                           }
                       End Function
        }
        FileEngineBridge.ConfigureForTests(
            discoveryEnvironment:=New FakeDiscoveryEnvironment With {.ExePath = Path.Combine(_dir, "stub", "filedo.exe")},
            tierATransport:=transport,
            isolation:=New FileEngineIsolationOptions With {
                .ProductName = FileEngineBridge.StateProductSegment,
                .StateDirectory = Path.Combine(_dir, "state"),
                .SuppressHistory = True
            })

        Assert.Equal(expectedHex, LiveFfmpegRuntime.Sha256OfFile(filePath, CancellationToken.None))
        Assert.Single(transport.Requests)

        Environment.SetEnvironmentVariable(FileEngineBridge.DisableEnvVar, "1")
        Assert.Equal(expectedHex, LiveFfmpegRuntime.Sha256OfFile(filePath, CancellationToken.None))
        Assert.Single(transport.Requests)
    End Sub

End Class
