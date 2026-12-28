Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System
Imports System.Collections.Generic
Imports System.IO
Imports Sza.FileEngineKit
Imports Xunit

''' <summary>
''' WINDOWS-FILE-ENGINE v0.1 conformance case E2: hybrid discovery order, tie-break, and carried-marker filtering.
''' </summary>
Public NotInheritable Class FileEngineDiscoveryTests

    Private NotInheritable Class FakeDiscoveryEnvironment
        Implements IFileEngineDiscoveryEnvironment

        Public ReadOnly EnvVars As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)
        Public ReadOnly Files As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        Public ReadOnly WriteTimes As New Dictionary(Of String, DateTime)(StringComparer.OrdinalIgnoreCase)
        Public ReadOnly FinalPaths As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)
        Public ReadOnly InstallRecords As New List(Of FileEngineInstallRecord)()
        Public RegisteredAppCommand As String = ""
        Public ReadOnly PathDirs As New List(Of String)()
        Public RealAppDir As String = ""
        Public ReadOnly ProbeOutputs As New Dictionary(Of String, FileEngineProbeOutput)(StringComparer.OrdinalIgnoreCase)
        Public ReadOnly ProbedPaths As New List(Of String)()
        Public RegistryReads As Integer

        Public Sub AddExecutable(path As String, version As String, Optional operationsJson As String = Nothing, Optional writeTimeUtc As DateTime? = Nothing)
            Files.Add(path)
            WriteTimes(path) = If(writeTimeUtc.HasValue, writeTimeUtc.Value, New DateTime(2026, 12, 26, 5, 0, 0, DateTimeKind.Utc))
            Dim json As String = If(operationsJson, BuildManifestJson(version))
            ProbeOutputs(path) = New FileEngineProbeOutput With {
                .Started = True,
                .ExitCode = 0,
                .StandardOutput = json
            }
        End Sub

        Public Shared Function BuildManifestJson(version As String, Optional opName As String = "copy", Optional includeNoHist As Boolean = True) As String
            Dim optionsJson As String = If(includeNoHist, """--json"",""nohist""", """--json""")
            Return "{""schemaVersion"":1,""product"":""FileDO"",""cliVersion"":""" & version & """," &
                   """families"":[{""name"":""target-first"",""operations"":[{""name"":""" & opName & """,""aliases"":[],""options"":[" & optionsJson & "],""supportsJson"":true}]}]," &
                   """commands"":[{""name"":""commands""}]}"
        End Function

        Public Function GetEnvironmentVariable(name As String) As String Implements IFileEngineDiscoveryEnvironment.GetEnvironmentVariable
            Dim value As String = ""
            If EnvVars.TryGetValue(name, value) Then Return value
            Return ""
        End Function

        Public Function FileExists(path As String) As Boolean Implements IFileEngineDiscoveryEnvironment.FileExists
            Return Files.Contains(path)
        End Function

        Public Function GetLastWriteTimeUtc(path As String) As DateTime Implements IFileEngineDiscoveryEnvironment.GetLastWriteTimeUtc
            Dim dt As DateTime
            If WriteTimes.TryGetValue(path, dt) Then Return dt
            Return New DateTime(2026, 12, 26, 5, 0, 0, DateTimeKind.Utc)
        End Function

        Public Function ResolveFinalPath(path As String) As String Implements IFileEngineDiscoveryEnvironment.ResolveFinalPath
            Dim target As String = ""
            If FinalPaths.TryGetValue(path, target) Then Return target
            Return path
        End Function

        Public Function ReadInstallRecords() As IReadOnlyList(Of FileEngineInstallRecord) Implements IFileEngineDiscoveryEnvironment.ReadInstallRecords
            RegistryReads += 1
            Return InstallRecords.AsReadOnly()
        End Function

        Public Function ReadRegisteredApplicationCommand(exeName As String) As String Implements IFileEngineDiscoveryEnvironment.ReadRegisteredApplicationCommand
            RegistryReads += 1
            Return RegisteredAppCommand
        End Function

        Public Function GetPathDirectories() As IReadOnlyList(Of String) Implements IFileEngineDiscoveryEnvironment.GetPathDirectories
            Return PathDirs.AsReadOnly()
        End Function

        Public Function GetRealApplicationDirectory() As String Implements IFileEngineDiscoveryEnvironment.GetRealApplicationDirectory
            Return RealAppDir
        End Function

        Public Function ProbeManifest(exePath As String, timeoutMs As Integer) As FileEngineProbeOutput Implements IFileEngineDiscoveryEnvironment.ProbeManifest
            ProbedPaths.Add(exePath)
            Dim output As FileEngineProbeOutput = Nothing
            If ProbeOutputs.TryGetValue(exePath, output) Then Return output
            Return New FileEngineProbeOutput With {.Started = False, .FailureReason = "missing"}
        End Function
    End Class

    <Theory>
    <InlineData("1")>
    <InlineData("true")>
    <InlineData("TRUE")>
    Public Sub DisableSwitchForcesImmediateFallbackWithZeroProbes(flag As String)
        Dim env As New FakeDiscoveryEnvironment()
        env.EnvVars("APP_FILEDO_DISABLE") = flag
        env.EnvVars("APP_FILEDO_EXE") = "C:\Override\filedo.exe"
        env.AddExecutable("C:\Override\filedo.exe", "2.0")

        Dim discovery As New FileEngineDiscovery(env)
        Dim result As FileEngineDiscoveryResult = discovery.Resolve(New FileEngineDiscoveryOptions With {.AppEnvPrefix = "APP"})

        Assert.False(result.Resolved)
        Assert.Equal(FileEngineSourceKind.Disabled, result.Source)
        Assert.Equal(FileEngineFallbackKind.Disabled, result.FallbackKind)
        Assert.Equal(0, env.ProbedPaths.Count)
        Assert.Equal(0, env.RegistryReads)
    End Sub

    <Fact>
    Public Sub EnvironmentOverrideWinsWhenAbsoluteAndValidAndIgnoresRelativePath()
        Dim env As New FakeDiscoveryEnvironment()
        Dim overrideExe As String = "C:\Custom\filedo.exe"
        Dim sharedExe As String = "C:\Shared\filedo.exe"
        env.AddExecutable(overrideExe, "1.0")
        env.AddExecutable(sharedExe, "2.5")
        env.InstallRecords.Add(New FileEngineInstallRecord With {.ProductId = "SerZhyAle.FileDO", .Exe = sharedExe, .ManifestVersion = "2.5"})
        env.EnvVars("FMS_FILEDO_EXE") = overrideExe

        Dim discovery As New FileEngineDiscovery(env)
        Dim result As FileEngineDiscoveryResult = discovery.Resolve(New FileEngineDiscoveryOptions With {.AppEnvPrefix = "FMS", .MinCliVersion = "1.5"})

        Assert.True(result.Resolved)
        Assert.Equal(FileEngineSourceKind.EnvironmentOverride, result.Source)
        Assert.Equal(overrideExe, result.ExePath)

        ' Relative override must be ignored (no CWD search).
        env.EnvVars("FMS_FILEDO_EXE") = "filedo.exe"
        Dim fallbackShared As FileEngineDiscoveryResult = discovery.Resolve(New FileEngineDiscoveryOptions With {.AppEnvPrefix = "FMS", .MinCliVersion = "1.5"})
        Assert.True(fallbackShared.Resolved)
        Assert.Equal(FileEngineSourceKind.SharedInstalled, fallbackShared.Source)
        Assert.Equal(sharedExe, fallbackShared.ExePath)
    End Sub

    <Fact>
    Public Sub SharedDiscoverySkipsCarriedStaleAndNonFileDoRecordsAndResolvesSymlinks()
        Dim env As New FakeDiscoveryEnvironment()
        Dim staleExe As String = "C:\Missing\filedo.exe"
        Dim otherProductExe As String = "C:\OtherApp\FastMediaSorter_LITE.exe"
        Dim carriedLink As String = "C:\CarriedPath\filedo.exe"
        Dim carriedMarker As String = "C:\CarriedPath\filedo.carried"
        Dim wingetLink As String = "C:\Users\u\AppData\Local\Microsoft\WinGet\Links\filedo.exe"
        Dim realShared As String = "C:\WinGetPkg\filedo.exe"

        env.InstallRecords.Add(New FileEngineInstallRecord With {.ProductId = "SerZhyAle.FileDO", .Exe = staleExe, .ManifestVersion = "9.9"})
        env.InstallRecords.Add(New FileEngineInstallRecord With {.ProductId = "SerZhyAle.FastMediaSorter", .Exe = otherProductExe, .ManifestVersion = "9.9"})
        env.AddExecutable(otherProductExe, "9.9")

        env.AddExecutable(carriedLink, "3.0")
        env.Files.Add(carriedMarker)
        env.PathDirs.Add("C:\CarriedPath")

        env.Files.Add(wingetLink)
        env.FinalPaths(wingetLink) = realShared
        env.AddExecutable(realShared, "1.4")
        env.PathDirs.Add("C:\Users\u\AppData\Local\Microsoft\WinGet\Links")

        Dim result As FileEngineDiscoveryResult = New FileEngineDiscovery(env).Resolve(New FileEngineDiscoveryOptions With {.MinCliVersion = "1.0"})

        Assert.True(result.Resolved)
        Assert.Equal(FileEngineSourceKind.SharedInstalled, result.Source)
        Assert.Equal(realShared, result.ExePath)
        Assert.DoesNotContain(carriedLink, env.ProbedPaths)
        Assert.DoesNotContain(otherProductExe, env.ProbedPaths)
    End Sub

    <Fact>
    Public Sub SharedDiscoveryPrefersHighestVersionAndSkipsBelowMinCliVersion()
        Dim env As New FakeDiscoveryEnvironment()
        Dim tooOld As String = "C:\Old\filedo.exe"
        Dim regExe As String = "C:\Reg\filedo.exe"
        Dim pathExe As String = "C:\Path\filedo.exe"

        env.AddExecutable(tooOld, "0.9")
        env.AddExecutable(regExe, "1.2")
        env.AddExecutable(pathExe, "1.5")
        env.InstallRecords.Add(New FileEngineInstallRecord With {.ProductId = "SerZhyAle.FileDO", .Exe = tooOld, .ManifestVersion = "0.9"})
        env.RegisteredAppCommand = """" & regExe & """ ""%1"""
        env.PathDirs.Add("C:\Path")

        Dim result As FileEngineDiscoveryResult = New FileEngineDiscovery(env).Resolve(New FileEngineDiscoveryOptions With {.MinCliVersion = "1.0"})

        Assert.True(result.Resolved)
        Assert.Equal(FileEngineSourceKind.SharedInstalled, result.Source)
        Assert.Equal(pathExe, result.ExePath)
    End Sub

    <Theory>
    <InlineData("1.5", "1.4", FileEngineSourceKind.SharedInstalled)>
    <InlineData("1.4", "1.4", FileEngineSourceKind.SharedInstalled)>
    <InlineData("1.3", "1.4", FileEngineSourceKind.PrivateCarried)>
    Public Sub TieBreakPrefersSharedOnTieOrNewerAndCarriedWhenNewer(sharedVer As String, carriedVer As String, expectedSource As FileEngineSourceKind)
        Dim env As New FakeDiscoveryEnvironment()
        Dim sharedExe As String = "C:\Shared\filedo.exe"
        Dim appDir As String = "C:\MyApp"
        Dim carriedExe As String = Path.Combine(appDir, "filedo", "filedo.exe")
        Dim carriedMarker As String = Path.Combine(appDir, "filedo", "filedo.carried")

        env.AddExecutable(sharedExe, sharedVer)
        env.InstallRecords.Add(New FileEngineInstallRecord With {.ProductId = "SerZhyAle.FileDO", .Exe = sharedExe, .ManifestVersion = sharedVer})
        env.AddExecutable(carriedExe, carriedVer)
        env.Files.Add(carriedMarker)
        env.RealAppDir = appDir

        Dim result As FileEngineDiscoveryResult = New FileEngineDiscovery(env).Resolve(New FileEngineDiscoveryOptions With {.MinCliVersion = "1.0"})

        Assert.True(result.Resolved)
        Assert.Equal(expectedSource, result.Source)
        If expectedSource = FileEngineSourceKind.SharedInstalled Then
            Assert.Equal(sharedExe, result.ExePath)
        Else
            Assert.Equal(carriedExe, result.ExePath)
        End If
    End Sub

    <Fact>
    Public Sub CarriedCopyWithoutMarkerFailsWithMissingCarriedMarker()
        Dim env As New FakeDiscoveryEnvironment()
        Dim appDir As String = "C:\MyApp"
        Dim carriedExe As String = Path.Combine(appDir, "filedo", "filedo.exe")
        env.AddExecutable(carriedExe, "1.5")
        env.RealAppDir = appDir

        Dim result As FileEngineDiscoveryResult = New FileEngineDiscovery(env).Resolve()

        Assert.False(result.Resolved)
        Assert.Equal(FileEngineSourceKind.None, result.Source)
        Assert.Equal(FileEngineFallbackKind.MissingCarriedMarker, result.FallbackKind)
        Assert.Equal(0, env.ProbedPaths.Count)
    End Sub

    <Fact>
    Public Sub RequiredOperationAndOptionsFilterCandidates()
        Dim env As New FakeDiscoveryEnvironment()
        Dim sharedExe As String = "C:\Shared\filedo.exe"
        env.AddExecutable(sharedExe, "1.2", FakeDiscoveryEnvironment.BuildManifestJson("1.2", "copy", includeNoHist:=False))
        env.InstallRecords.Add(New FileEngineInstallRecord With {.ProductId = "SerZhyAle.FileDO", .Exe = sharedExe, .ManifestVersion = "1.2"})

        Dim opts As New FileEngineDiscoveryOptions With {
            .RequiredOperation = "copy",
            .RequiredOptions = New String() {"nohist"}
        }
        Dim result As FileEngineDiscoveryResult = New FileEngineDiscovery(env).Resolve(opts)

        Assert.False(result.Resolved)
        Assert.Equal(FileEngineFallbackKind.UnsupportedVerbOrOption, result.FallbackKind)
    End Sub

    <Fact>
    Public Sub EmptyDiscoveryReturnsMissingExecutableWithPathFreeToken()
        Dim env As New FakeDiscoveryEnvironment()
        Dim result As FileEngineDiscoveryResult = New FileEngineDiscovery(env).Resolve()

        Assert.False(result.Resolved)
        Assert.Equal(FileEngineSourceKind.None, result.Source)
        Assert.Equal(FileEngineFallbackKind.MissingExecutable, result.FallbackKind)
        Assert.Equal("not-found", result.DiagnosticToken)
        Assert.DoesNotContain("\", result.DiagnosticToken)
    End Sub

    <Fact>
    Public Sub PathHelpersValidateAbsolutePathsAndCarriedMarkerInTempFolder()
        Assert.True(FileEnginePaths.IsAbsoluteWindowsPath("C:\Tools\filedo.exe"))
        Assert.True(FileEnginePaths.IsAbsoluteWindowsPath("\\server\share\filedo.exe"))
        Assert.False(FileEnginePaths.IsAbsoluteWindowsPath("filedo.exe"))
        Assert.False(FileEnginePaths.IsAbsoluteWindowsPath("C:filedo.exe"))
        Assert.False(FileEnginePaths.IsAbsoluteWindowsPath("\Tools\filedo.exe"))

        Dim tempDir As String = Path.Combine(Path.GetTempPath(), "fms-fek-" & Guid.NewGuid().ToString("N"))
        Directory.CreateDirectory(tempDir)
        Try
            Dim exePath As String = Path.Combine(tempDir, "filedo.exe")
            Dim markerPath As String = FileEnginePaths.GetCarriedMarkerPath(exePath)
            Assert.Equal(Path.Combine(tempDir, "filedo.carried"), markerPath)
            Assert.Equal("""C:\Program Files\FileDO\filedo.exe""".Trim(""""c), FileEnginePaths.ExtractExecutableFromShellCommand("""C:\Program Files\FileDO\filedo.exe"" ""%1"""))
        Finally
            If Directory.Exists(tempDir) Then Directory.Delete(tempDir, recursive:=True)
        End Try
    End Sub

End Class
