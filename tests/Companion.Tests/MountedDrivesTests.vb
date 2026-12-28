Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System
Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Threading
Imports FastMediaSorterCompanion
Imports Sza.FileEngineKit
Imports Xunit

''' <summary>
''' Unit tests for MountedDrives routing through FileEngineBridge query drives --json
''' with DriveInfo.GetDrives() fallback parity (FMSWIN-1312).
''' </summary>
<Collection(ScheduledCollection.Name)>
Public Class MountedDrivesTests
    Implements IDisposable

    Private ReadOnly _savedDisable As String

    Public Sub New()
        _savedDisable = Environment.GetEnvironmentVariable(FileEngineBridge.DisableEnvVar)
        Environment.SetEnvironmentVariable(FileEngineBridge.DisableEnvVar, Nothing)
        FileEngineBridge.ResetForTests()
    End Sub

    Public Sub Dispose() Implements IDisposable.Dispose
        FileEngineBridge.ResetForTests()
        Environment.SetEnvironmentVariable(FileEngineBridge.DisableEnvVar, _savedDisable)
    End Sub

    Private NotInheritable Class FakeDiscoveryEnvironment
        Implements IFileEngineDiscoveryEnvironment

        Public Property ExePath As String = "C:\stub\filedo.exe"

        Public Function GetEnvironmentVariable(name As String) As String Implements IFileEngineDiscoveryEnvironment.GetEnvironmentVariable
            If String.Equals(name, FileEngineBridge.DisableEnvVar, StringComparison.OrdinalIgnoreCase) Then
                Return If(Environment.GetEnvironmentVariable(FileEngineBridge.DisableEnvVar), "")
            End If
            If String.Equals(name, FileEngineBridge.OverrideEnvVar, StringComparison.OrdinalIgnoreCase) Then Return ExePath
            Return ""
        End Function

        Public Function FileExists(path As String) As Boolean Implements IFileEngineDiscoveryEnvironment.FileExists
            Return String.Equals(FileEngineBridge.NormalizeAbsolutePath(path), FileEngineBridge.NormalizeAbsolutePath(ExePath), StringComparison.OrdinalIgnoreCase)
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
                .StandardOutput = "{""cliVersion"":""1.1"",""schemaVersion"":1,""product"":""filedo"",""families"":[{""name"":""query"",""operations"":[{""name"":""query drives"",""options"":[""--json"",""nohist""],""supportsJson"":true}]}]}"
            }
        End Function
    End Class

    Private NotInheritable Class FakeProcessTransport
        Implements IFileEngineProcessTransport

        Public Property Handler As Func(Of FileEngineProcessRequest, CancellationToken, FileEngineProcessOutput)

        Public Function Execute(request As FileEngineProcessRequest, cancellationToken As CancellationToken) As FileEngineProcessOutput Implements IFileEngineProcessTransport.Execute
            Return Handler.Invoke(request, cancellationToken)
        End Function
    End Class

    <Fact>
    Public Sub List_filters_ready_drives_preserves_labels_and_falls_back_when_incomplete_or_disabled()
        Using tree As New ScratchTree()
            Dim isolation As New FileEngineIsolationOptions With {
                .ProductName = FileEngineBridge.StateProductSegment,
                .StateDirectory = tree.Dir("state"),
                .SuppressHistory = True
            }
            FileEngineBridge.ConfigureForTests(
                discoveryEnvironment:=New FakeDiscoveryEnvironment(),
                tierATransport:=New FakeProcessTransport With {
                    .Handler = Function(req, ct)
                                   Return New FileEngineProcessOutput With {
                                       .Started = True,
                                       .ExitCode = 0,
                                       .StandardOutput = "{""schemaVersion"":1,""command"":""query drives"",""status"":""done"",""verdict"":""Done"",""exitCode"":0,""data"":{""incomplete"":false,""drives"":[{""root"":""X:"",""type"":""fixed"",""status"":""ready"",""volumeName"":""MEDIA""},{""root"":""Y:\\"",""type"":""cdrom"",""status"":""not-ready"",""volumeName"":""EMPTY""}]}}"
                                   }
                               End Function
                },
                isolation:=isolation)

            Dim drives As IReadOnlyList(Of MountedDrive) = MountedDrives.List()
            Assert.Single(drives)
            Assert.Equal("X:\", drives(0).Name)
            Assert.Equal("MEDIA", drives(0).VolumeLabel)

            ' incomplete: true must fall back to DriveInfo.GetDrives()
            FileEngineBridge.ConfigureForTests(
                discoveryEnvironment:=New FakeDiscoveryEnvironment(),
                tierATransport:=New FakeProcessTransport With {
                    .Handler = Function(req, ct)
                                   Return New FileEngineProcessOutput With {
                                       .Started = True,
                                       .ExitCode = 0,
                                       .StandardOutput = "{""schemaVersion"":1,""command"":""query drives"",""status"":""done"",""verdict"":""Done"",""exitCode"":0,""data"":{""incomplete"":true,""drives"":[{""root"":""X:\\"",""type"":""fixed"",""status"":""ready"",""volumeName"":""FAKE""}]}}"
                                   }
                               End Function
                },
                isolation:=isolation)
            Dim fallbackFromIncomplete As IReadOnlyList(Of MountedDrive) = MountedDrives.List()
            Assert.NotEmpty(fallbackFromIncomplete)
            Assert.DoesNotContain(fallbackFromIncomplete, Function(d) d.VolumeLabel = "FAKE")

            ' FMS_FILEDO_DISABLE=1 falls back to DriveInfo.GetDrives()
            Environment.SetEnvironmentVariable(FileEngineBridge.DisableEnvVar, "1")
            FileEngineBridge.ConfigureForTests(isolation:=isolation)
            Dim fallbackDisabled As IReadOnlyList(Of MountedDrive) = MountedDrives.List()
            Assert.NotEmpty(fallbackDisabled)
        End Using
    End Sub

End Class
