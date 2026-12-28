Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System
Imports System.Collections.Generic
Imports System.ComponentModel
Imports System.Diagnostics
Imports System.IO
Imports System.Text
Imports System.Threading.Tasks
Imports Microsoft.Win32

''' <summary>
''' Selected source of a resolved filedo.exe binary.
''' </summary>
Public Enum FileEngineSourceKind
    None = 0
    Disabled = 1
    EnvironmentOverride = 2
    SharedInstalled = 3
    PrivateCarried = 4
End Enum

''' <summary>
''' Engine/transport fallback reason tokens per WINDOWS-FILE-ENGINE v0.1 rules 4 and 16.
''' </summary>
Public Enum FileEngineFallbackKind
    None = 0
    Disabled = 1
    MissingExecutable = 2
    MissingCarriedMarker = 3
    BlockedOrQuarantined = 4
    StartFailed = 5
    UnsupportedVerbOrOption = 6
    InvalidOutput = 7
    EngineCrashBeforeMutation = 8
End Enum

''' <summary>
''' One per-user install record under HKCU\Software\SZA\Programs\* (SIBLING-INVOCATION 0.6 rule 1).
''' </summary>
Public NotInheritable Class FileEngineInstallRecord
    Public Property ProductId As String = ""
    Public Property Exe As String = ""
    Public Property Channel As String = ""
    Public Property Version As String = ""
    Public Property ManifestVersion As String = ""
End Class

''' <summary>
''' Read-only OS seam for hybrid FileDO discovery (WINDOWS-FILE-ENGINE v0.1 rule 4).
''' </summary>
Public Interface IFileEngineDiscoveryEnvironment
    Function GetEnvironmentVariable(name As String) As String
    Function FileExists(path As String) As Boolean
    Function GetLastWriteTimeUtc(path As String) As DateTime
    Function ResolveFinalPath(path As String) As String
    Function ReadInstallRecords() As IReadOnlyList(Of FileEngineInstallRecord)
    Function ReadRegisteredApplicationCommand(exeName As String) As String
    Function GetPathDirectories() As IReadOnlyList(Of String)
    Function GetRealApplicationDirectory() As String
    Function ProbeManifest(exePath As String, timeoutMs As Integer) As FileEngineProbeOutput
End Interface

''' <summary>
''' Default strictly read-only Windows discovery environment.
''' Never searches CWD, never elevates, never auto-installs, and never probes external services.
''' </summary>
Public NotInheritable Class DefaultFileEngineDiscoveryEnvironment
    Implements IFileEngineDiscoveryEnvironment

    Private Const ProgramsRegistryKey As String = "Software\SZA\Programs"
    Private Const Win32AccessDenied As Integer = 5
    Private Const Win32BadExeFormat As Integer = 193
    Private Const Win32VirusInfected As Integer = 225
    Private Const Win32BlockedByGroupPolicy As Integer = 1260

    Public Function GetEnvironmentVariable(name As String) As String Implements IFileEngineDiscoveryEnvironment.GetEnvironmentVariable
        If String.IsNullOrWhiteSpace(name) Then Return ""
        Return If(Environment.GetEnvironmentVariable(name), "")
    End Function

    Public Function FileExists(path As String) As Boolean Implements IFileEngineDiscoveryEnvironment.FileExists
        Dim normalized As String = FileEnginePaths.NormalizePath(path)
        If normalized.Length = 0 Then Return False
        Try
            Return File.Exists(normalized)
        Catch ex As ArgumentException
            Return False
        Catch ex As IOException
            Return False
        Catch ex As UnauthorizedAccessException
            Return False
        End Try
    End Function

    Public Function GetLastWriteTimeUtc(path As String) As DateTime Implements IFileEngineDiscoveryEnvironment.GetLastWriteTimeUtc
        Dim normalized As String = FileEnginePaths.NormalizePath(path)
        If normalized.Length = 0 Then Return DateTime.MinValue
        Try
            Return File.GetLastWriteTimeUtc(normalized)
        Catch ex As ArgumentException
            Return DateTime.MinValue
        Catch ex As IOException
            Return DateTime.MinValue
        Catch ex As UnauthorizedAccessException
            Return DateTime.MinValue
        End Try
    End Function

    Public Function ResolveFinalPath(path As String) As String Implements IFileEngineDiscoveryEnvironment.ResolveFinalPath
        Return FileEnginePaths.ResolveFinalFilePath(path)
    End Function

    Public Function ReadInstallRecords() As IReadOnlyList(Of FileEngineInstallRecord) Implements IFileEngineDiscoveryEnvironment.ReadInstallRecords
        Dim records As New List(Of FileEngineInstallRecord)()
        Try
            Using programsKey As RegistryKey = Registry.CurrentUser.OpenSubKey(ProgramsRegistryKey, writable:=False)
                If programsKey Is Nothing Then Return records.AsReadOnly()
                For Each subKeyName As String In programsKey.GetSubKeyNames()
                    Try
                        Using subKey As RegistryKey = programsKey.OpenSubKey(subKeyName, writable:=False)
                            If subKey Is Nothing Then Continue For
                            Dim exeValue As String = TryCast(subKey.GetValue("Exe"), String)
                            Dim normalizedExe As String = FileEnginePaths.NormalizePath(exeValue)
                            If normalizedExe.Length = 0 Then Continue For
                            If Not String.Equals(Path.GetFileName(normalizedExe), FileEngineDiscovery.CliExeName, StringComparison.OrdinalIgnoreCase) Then
                                Continue For
                            End If
                            records.Add(New FileEngineInstallRecord With {
                                .ProductId = subKeyName,
                                .Exe = normalizedExe,
                                .Channel = If(TryCast(subKey.GetValue("Channel"), String), ""),
                                .Version = If(TryCast(subKey.GetValue("Version"), String), ""),
                                .ManifestVersion = If(TryCast(subKey.GetValue("ManifestVersion"), String), "")
                            })
                        End Using
                    Catch ex As UnauthorizedAccessException
                    Catch ex As IOException
                    End Try
                Next
            End Using
        Catch ex As UnauthorizedAccessException
        Catch ex As IOException
        Catch ex As Security.SecurityException
        End Try
        Return records.AsReadOnly()
    End Function

    Public Function ReadRegisteredApplicationCommand(exeName As String) As String Implements IFileEngineDiscoveryEnvironment.ReadRegisteredApplicationCommand
        If String.IsNullOrWhiteSpace(exeName) Then Return ""
        Dim subKeyPath As String = "Software\Classes\Applications\" & exeName.Trim() & "\shell\open\command"
        Dim hkcuCmd As String = ReadDefaultRegistryValue(Registry.CurrentUser, subKeyPath)
        If hkcuCmd.Length > 0 Then
            Dim hkcuExe As String = FileEnginePaths.ExtractExecutableFromShellCommand(hkcuCmd)
            If hkcuExe.Length > 0 AndAlso FileExists(hkcuExe) Then Return hkcuCmd
        End If
        Dim hklmCmd As String = ReadDefaultRegistryValue(Registry.LocalMachine, subKeyPath)
        If hklmCmd.Length > 0 Then Return hklmCmd
        Return hkcuCmd
    End Function

    Private Shared Function ReadDefaultRegistryValue(rootKey As RegistryKey, subKeyPath As String) As String
        Try
            Using key As RegistryKey = rootKey.OpenSubKey(subKeyPath, writable:=False)
                If key Is Nothing Then Return ""
                Return If(TryCast(key.GetValue(""), String), "")
            End Using
        Catch ex As UnauthorizedAccessException
            Return ""
        Catch ex As IOException
            Return ""
        Catch ex As Security.SecurityException
            Return ""
        End Try
    End Function

    Public Function GetPathDirectories() As IReadOnlyList(Of String) Implements IFileEngineDiscoveryEnvironment.GetPathDirectories
        Dim dirs As New List(Of String)()
        Dim seen As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)

        Dim pathEnv As String = If(Environment.GetEnvironmentVariable("PATH"), "")
        Dim entries As String() = pathEnv.Split(New Char() {";"c}, StringSplitOptions.RemoveEmptyEntries)
        For Each entry As String In entries
            Dim normalized As String = FileEnginePaths.NormalizePath(entry)
            If normalized.Length > 0 AndAlso seen.Add(normalized) Then
                dirs.Add(normalized)
            End If
        Next

        Dim localAppData As String = ""
        Try
            localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)
        Catch ex As Exception
            localAppData = ""
        End Try
        If Not String.IsNullOrWhiteSpace(localAppData) Then
            Dim wingetLinks As String = FileEnginePaths.NormalizePath(Path.Combine(localAppData, "Microsoft", "WinGet", "Links"))
            If wingetLinks.Length > 0 AndAlso seen.Add(wingetLinks) Then
                dirs.Add(wingetLinks)
            End If
        End If

        Return dirs.AsReadOnly()
    End Function

    Public Function GetRealApplicationDirectory() As String Implements IFileEngineDiscoveryEnvironment.GetRealApplicationDirectory
        Dim exePath As String = ""
#If NETFRAMEWORK Then
        Try
            Dim proc As Process = Process.GetCurrentProcess()
            If proc IsNot Nothing AndAlso proc.MainModule IsNot Nothing Then
                exePath = proc.MainModule.FileName
            End If
        Catch ex As Win32Exception
        Catch ex As InvalidOperationException
        Catch ex As NotSupportedException
        End Try
#Else
        exePath = If(Environment.ProcessPath, "")
#End If
        If Not String.IsNullOrWhiteSpace(exePath) Then
            Dim finalExe As String = FileEnginePaths.ResolveFinalFilePath(exePath)
            If finalExe.Length > 0 Then
                Dim dir As String = Path.GetDirectoryName(finalExe)
                If Not String.IsNullOrEmpty(dir) Then Return dir
            End If
        End If

        Dim baseDir As String = AppDomain.CurrentDomain.BaseDirectory
        If Not String.IsNullOrWhiteSpace(baseDir) Then
            Dim trimmed As String = baseDir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            Dim finalDir As String = FileEnginePaths.ResolveFinalFilePath(trimmed)
            If finalDir.Length > 0 Then Return finalDir
            Return FileEnginePaths.NormalizePath(trimmed)
        End If
        Return ""
    End Function

    Public Function ProbeManifest(exePath As String, timeoutMs As Integer) As FileEngineProbeOutput Implements IFileEngineDiscoveryEnvironment.ProbeManifest
        Dim normalizedExe As String = FileEnginePaths.NormalizePath(exePath)
        If normalizedExe.Length = 0 OrElse Not FileExists(normalizedExe) Then
            Return New FileEngineProbeOutput With {
                .Started = False,
                .FailureReason = "missing"
            }
        End If

        Dim effectiveTimeout As Integer = If(timeoutMs > 0, timeoutMs, 5000)
        Dim workDir As String = If(Path.GetDirectoryName(normalizedExe), "")
        Dim utf8 As New UTF8Encoding(False)
        Dim info As New ProcessStartInfo(normalizedExe, "commands --json") With {
            .UseShellExecute = False,
            .CreateNoWindow = True,
            .RedirectStandardInput = True,
            .RedirectStandardOutput = True,
            .RedirectStandardError = True,
            .StandardOutputEncoding = utf8,
            .StandardErrorEncoding = utf8,
            .WorkingDirectory = workDir
        }
        info.EnvironmentVariables("FILEDO_AUTO_CONFIRM") = "1"
        info.EnvironmentVariables("FILEDO_NO_UI") = "1"

        Dim child As Process
        Try
            child = Process.Start(info)
        Catch ex As Win32Exception
            Dim blocked As Boolean = ex.NativeErrorCode = Win32AccessDenied OrElse
                                     ex.NativeErrorCode = Win32VirusInfected OrElse
                                     ex.NativeErrorCode = Win32BlockedByGroupPolicy OrElse
                                     ex.NativeErrorCode = Win32BadExeFormat
            Return New FileEngineProbeOutput With {
                .Started = False,
                .BlockedOrQuarantined = blocked,
                .FailureReason = If(blocked, "blocked-win32-" & ex.NativeErrorCode.ToString(Globalization.CultureInfo.InvariantCulture), "start-win32-" & ex.NativeErrorCode.ToString(Globalization.CultureInfo.InvariantCulture))
            }
        Catch ex As UnauthorizedAccessException
            Return New FileEngineProbeOutput With {
                .Started = False,
                .BlockedOrQuarantined = True,
                .FailureReason = "access-denied"
            }
        Catch ex As Exception When TypeOf ex Is FileNotFoundException OrElse
                                   TypeOf ex Is InvalidOperationException OrElse
                                   TypeOf ex Is IOException
            Return New FileEngineProbeOutput With {
                .Started = False,
                .FailureReason = "start-failed"
            }
        End Try

        If child Is Nothing Then
            Return New FileEngineProbeOutput With {
                .Started = False,
                .FailureReason = "null-process"
            }
        End If

        Using child
            Try
                child.StandardInput.Close()
            Catch ex As IOException
            Catch ex As InvalidOperationException
            End Try

            Dim stdoutTask As Task(Of String) = child.StandardOutput.ReadToEndAsync()
            Dim stderrTask As Task(Of String) = child.StandardError.ReadToEndAsync()

            If Not child.WaitForExit(effectiveTimeout) Then
                Try
#If NETFRAMEWORK Then
                    child.Kill()
#Else
                    child.Kill(entireProcessTree:=True)
#End If
                Catch ex As InvalidOperationException
                Catch ex As Win32Exception
                End Try
                Return New FileEngineProbeOutput With {
                    .Started = False,
                    .FailureReason = "probe-timeout"
                }
            End If

            Dim stdout As String = ""
            Try
                If stdoutTask.Wait(1000) Then stdout = stdoutTask.Result
            Catch ex As AggregateException
            End Try
            Try
                stderrTask.Wait(250)
            Catch ex As AggregateException
            End Try

            Return New FileEngineProbeOutput With {
                .Started = True,
                .ExitCode = child.ExitCode,
                .StandardOutput = If(stdout, "")
            }
        End Using
    End Function

End Class

''' <summary>
''' Options controlling one FileDO discovery resolution pass.
''' </summary>
Public NotInheritable Class FileEngineDiscoveryOptions
    Public Property AppEnvPrefix As String = "FMS"
    Public Property MinCliVersion As String = "1.0"
    Public Property RealAppDirectory As String = ""
    Public Property RequiredOperation As String = ""
    Public Property RequiredOptions As IReadOnlyList(Of String)
    Public Property ProbeTimeoutMs As Integer = 5000
End Class

''' <summary>
''' Result of hybrid FileDO discovery. DiagnosticToken holds safe status tokens only (never raw paths).
''' </summary>
Public NotInheritable Class FileEngineDiscoveryResult
    Public Property Resolved As Boolean
    Public Property Source As FileEngineSourceKind
    Public Property ExePath As String = ""
    Public Property Manifest As FileEngineManifest
    Public Property FallbackKind As FileEngineFallbackKind
    Public Property DiagnosticToken As String = ""
End Class

''' <summary>
''' Hybrid read-only FileDO executable discovery per WINDOWS-FILE-ENGINE v0.1 rule 4
''' and SIBLING-INVOCATION 0.6 rules 1-2, 4, and 7.
''' </summary>
Public NotInheritable Class FileEngineDiscovery

    Public Const CliExeName As String = "filedo.exe"
    Public Const CarriedFolderName As String = "filedo"

    Private ReadOnly _env As IFileEngineDiscoveryEnvironment
    Private ReadOnly _cache As FileEngineManifestCache

    Private NotInheritable Class ResolvedCandidate
        Public Property ExePath As String = ""
        Public Property Manifest As FileEngineManifest
    End Class

    Private NotInheritable Class CandidateRef
        Public Property RawExePath As String = ""
        Public Property ExpectedCliVersion As String = ""
    End Class

    Public Sub New(
        Optional environment As IFileEngineDiscoveryEnvironment = Nothing,
        Optional manifestCache As FileEngineManifestCache = Nothing)
        _env = If(environment, New DefaultFileEngineDiscoveryEnvironment())
        _cache = If(manifestCache, New FileEngineManifestCache())
    End Sub

    Public ReadOnly Property ManifestCache As FileEngineManifestCache
        Get
            Return _cache
        End Get
    End Property

    Public Function Resolve(Optional options As FileEngineDiscoveryOptions = Nothing) As FileEngineDiscoveryResult
        Dim opts As FileEngineDiscoveryOptions = If(options, New FileEngineDiscoveryOptions())
        Dim prefix As String = NormalizeEnvPrefix(opts.AppEnvPrefix)
        Dim disableVar As String = prefix & "_FILEDO_DISABLE"
        Dim overrideVar As String = prefix & "_FILEDO_EXE"

        ' 1. Immediate disable switch (<APP>_FILEDO_DISABLE=1 or true).
        Dim disableRaw As String = If(_env.GetEnvironmentVariable(disableVar), "").Trim()
        If String.Equals(disableRaw, "1", StringComparison.Ordinal) OrElse
           String.Equals(disableRaw, "true", StringComparison.OrdinalIgnoreCase) Then
            Return New FileEngineDiscoveryResult With {
                .Resolved = False,
                .Source = FileEngineSourceKind.Disabled,
                .FallbackKind = FileEngineFallbackKind.Disabled,
                .DiagnosticToken = "disabled-by-env"
            }
        End If

        Dim minVersion As FileEngineVersion = Nothing
        If Not FileEngineVersion.TryParse(opts.MinCliVersion, minVersion) Then
            minVersion = New FileEngineVersion(1, 0, 0, "1.0")
        End If

        Dim timeoutMs As Integer = If(opts.ProbeTimeoutMs > 0, opts.ProbeTimeoutMs, 5000)
        Dim bestFailure As FileEngineFallbackKind = FileEngineFallbackKind.MissingExecutable
        Dim bestToken As String = "not-found"

        ' 2. Explicit environment override (<APP>_FILEDO_EXE).
        Dim overrideRaw As String = If(_env.GetEnvironmentVariable(overrideVar), "").Trim()
        If overrideRaw.Length > 0 Then
            Dim overrideExe As String = FileEnginePaths.NormalizePath(overrideRaw)
            If overrideExe.Length = 0 Then
                RecordFailure(bestFailure, bestToken, FileEngineFallbackKind.MissingExecutable, "override-not-absolute")
            ElseIf Not _env.FileExists(overrideExe) Then
                RecordFailure(bestFailure, bestToken, FileEngineFallbackKind.MissingExecutable, "override-missing")
            Else
                Dim resolvedOverride As String = ResolveFinalOrNormalized(overrideExe)
                Dim failureKind As FileEngineFallbackKind = FileEngineFallbackKind.None
                Dim token As String = ""
                Dim overrideManifest As FileEngineManifest = Nothing
                If TryValidateCandidate(resolvedOverride, "", Nothing, opts, timeoutMs, overrideManifest, failureKind, token) Then
                    Return New FileEngineDiscoveryResult With {
                        .Resolved = True,
                        .Source = FileEngineSourceKind.EnvironmentOverride,
                        .ExePath = resolvedOverride,
                        .Manifest = overrideManifest,
                        .FallbackKind = FileEngineFallbackKind.None,
                        .DiagnosticToken = "ok-env-override"
                    }
                End If
                RecordFailure(bestFailure, bestToken, failureKind, "override-" & token)
            End If
        End If

        ' 3. Shared installed copies (SIBLING-INVOCATION 0.6 rules 1-2, skipping filedo.carried).
        Dim sharedCandidates As List(Of CandidateRef) = CollectSharedCandidates()
        Dim seenShared As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        Dim bestShared As ResolvedCandidate = Nothing

        For Each candidate As CandidateRef In sharedCandidates
            Dim normalizedRaw As String = FileEnginePaths.NormalizePath(candidate.RawExePath)
            If normalizedRaw.Length = 0 Then Continue For
            If Not _env.FileExists(normalizedRaw) Then Continue For

            Dim resolvedPath As String = ResolveFinalOrNormalized(normalizedRaw)
            If resolvedPath.Length = 0 Then Continue For
            If Not seenShared.Add(resolvedPath) Then Continue For

            ' Rule 7: skip any copy marked with a sibling filedo.carried marker (link or resolved location).
            If HasCarriedMarker(normalizedRaw) OrElse HasCarriedMarker(resolvedPath) Then
                Continue For
            End If

            Dim failureKind As FileEngineFallbackKind = FileEngineFallbackKind.None
            Dim token As String = ""
            Dim candidateManifest As FileEngineManifest = Nothing
            If TryValidateCandidate(resolvedPath, candidate.ExpectedCliVersion, minVersion, opts, timeoutMs, candidateManifest, failureKind, token) Then
                If bestShared Is Nothing OrElse candidateManifest.CliVersion > bestShared.Manifest.CliVersion Then
                    bestShared = New ResolvedCandidate With {
                        .ExePath = resolvedPath,
                        .Manifest = candidateManifest
                    }
                End If
            Else
                RecordFailure(bestFailure, bestToken, failureKind, token)
            End If
        Next

        ' 4. Private carried copy (<realAppDir>\filedo\filedo.exe + sibling filedo.carried).
        Dim carriedCandidate As ResolvedCandidate = Nothing
        Dim realAppDir As String = If(String.IsNullOrWhiteSpace(opts.RealAppDirectory), _env.GetRealApplicationDirectory(), opts.RealAppDirectory)
        Dim normalizedAppDir As String = FileEnginePaths.NormalizePath(realAppDir)
        If normalizedAppDir.Length > 0 Then
            Dim carriedLinkPath As String = Path.Combine(normalizedAppDir, CarriedFolderName, CliExeName)
            If _env.FileExists(carriedLinkPath) Then
                Dim resolvedCarried As String = ResolveFinalOrNormalized(carriedLinkPath)
                If Not HasCarriedMarker(carriedLinkPath) AndAlso Not HasCarriedMarker(resolvedCarried) Then
                    RecordFailure(bestFailure, bestToken, FileEngineFallbackKind.MissingCarriedMarker, "missing-carried-marker")
                Else
                    Dim failureKind As FileEngineFallbackKind = FileEngineFallbackKind.None
                    Dim token As String = ""
                    Dim carriedManifest As FileEngineManifest = Nothing
                    If TryValidateCandidate(resolvedCarried, "", Nothing, opts, timeoutMs, carriedManifest, failureKind, token) Then
                        carriedCandidate = New ResolvedCandidate With {
                            .ExePath = resolvedCarried,
                            .Manifest = carriedManifest
                        }
                    Else
                        RecordFailure(bestFailure, bestToken, failureKind, token)
                    End If
                End If
            End If
        End If

        ' 5. Tie-break: prefer shared whenever shared.cliVersion >= carried.cliVersion (including ties).
        If bestShared IsNot Nothing AndAlso carriedCandidate IsNot Nothing Then
            If bestShared.Manifest.CliVersion >= carriedCandidate.Manifest.CliVersion Then
                Return New FileEngineDiscoveryResult With {
                    .Resolved = True,
                    .Source = FileEngineSourceKind.SharedInstalled,
                    .ExePath = bestShared.ExePath,
                    .Manifest = bestShared.Manifest,
                    .FallbackKind = FileEngineFallbackKind.None,
                    .DiagnosticToken = "ok-shared"
                }
            End If
            Return New FileEngineDiscoveryResult With {
                .Resolved = True,
                .Source = FileEngineSourceKind.PrivateCarried,
                .ExePath = carriedCandidate.ExePath,
                .Manifest = carriedCandidate.Manifest,
                .FallbackKind = FileEngineFallbackKind.None,
                .DiagnosticToken = "ok-carried-newer"
            }
        End If

        If bestShared IsNot Nothing Then
            Return New FileEngineDiscoveryResult With {
                .Resolved = True,
                .Source = FileEngineSourceKind.SharedInstalled,
                .ExePath = bestShared.ExePath,
                .Manifest = bestShared.Manifest,
                .FallbackKind = FileEngineFallbackKind.None,
                .DiagnosticToken = "ok-shared"
            }
        End If

        If carriedCandidate IsNot Nothing Then
            Return New FileEngineDiscoveryResult With {
                .Resolved = True,
                .Source = FileEngineSourceKind.PrivateCarried,
                .ExePath = carriedCandidate.ExePath,
                .Manifest = carriedCandidate.Manifest,
                .FallbackKind = FileEngineFallbackKind.None,
                .DiagnosticToken = "ok-carried"
            }
        End If

        ' 6. No qualifying copy -> in-process fallback with safe token.
        Return New FileEngineDiscoveryResult With {
            .Resolved = False,
            .Source = FileEngineSourceKind.None,
            .FallbackKind = bestFailure,
            .DiagnosticToken = bestToken
        }
    End Function

    Private Function CollectSharedCandidates() As List(Of CandidateRef)
        Dim result As New List(Of CandidateRef)()

        ' (a) Per-user install records: HKCU\Software\SZA\Programs\*
        Dim records As IReadOnlyList(Of FileEngineInstallRecord) = _env.ReadInstallRecords()
        If records IsNot Nothing Then
            For Each rec As FileEngineInstallRecord In records
                If rec Is Nothing OrElse String.IsNullOrWhiteSpace(rec.Exe) Then Continue For
                Dim normalizedExe As String = FileEnginePaths.NormalizePath(rec.Exe)
                If normalizedExe.Length = 0 Then Continue For
                If Not String.Equals(Path.GetFileName(normalizedExe), CliExeName, StringComparison.OrdinalIgnoreCase) Then
                    Continue For
                End If
                result.Add(New CandidateRef With {
                    .RawExePath = normalizedExe,
                    .ExpectedCliVersion = If(rec.ManifestVersion, "").Trim()
                })
            Next
        End If

        ' (b) Applications\filedo.exe\shell\open\command
        Dim appCmd As String = _env.ReadRegisteredApplicationCommand(CliExeName)
        If Not String.IsNullOrWhiteSpace(appCmd) Then
            Dim appExe As String = FileEnginePaths.ExtractExecutableFromShellCommand(appCmd)
            If appExe.Length > 0 Then
                result.Add(New CandidateRef With {
                    .RawExePath = appExe,
                    .ExpectedCliVersion = ""
                })
            End If
        End If

        ' (c) PATH and WinGet Links (absolute paths only; never CWD).
        Dim pathDirs As IReadOnlyList(Of String) = _env.GetPathDirectories()
        If pathDirs IsNot Nothing Then
            For Each dir As String In pathDirs
                Dim normalizedDir As String = FileEnginePaths.NormalizePath(dir)
                If normalizedDir.Length = 0 Then Continue For
                result.Add(New CandidateRef With {
                    .RawExePath = Path.Combine(normalizedDir, CliExeName),
                    .ExpectedCliVersion = ""
                })
            Next
        End If

        Return result
    End Function

    Private Function TryValidateCandidate(
        resolvedExe As String,
        expectedCliVersion As String,
        minCliVersion As FileEngineVersion,
        opts As FileEngineDiscoveryOptions,
        timeoutMs As Integer,
        ByRef manifest As FileEngineManifest,
        ByRef failureKind As FileEngineFallbackKind,
        ByRef token As String) As Boolean

        manifest = Nothing
        failureKind = FileEngineFallbackKind.None
        token = ""

        Dim writeTimeUtc As DateTime = _env.GetLastWriteTimeUtc(resolvedExe)
        If Not _cache.TryGetOrProbe(
            resolvedExe,
            writeTimeUtc,
            expectedCliVersion,
            Function(path As String) _env.ProbeManifest(path, timeoutMs),
            manifest,
            failureKind,
            token) Then
            Return False
        End If

        If minCliVersion IsNot Nothing AndAlso manifest.CliVersion < minCliVersion Then
            failureKind = FileEngineFallbackKind.UnsupportedVerbOrOption
            token = "version-below-min"
            manifest = Nothing
            Return False
        End If

        If Not String.IsNullOrWhiteSpace(opts.RequiredOperation) Then
            If Not manifest.SupportsOperationAndOptions(opts.RequiredOperation, opts.RequiredOptions) Then
                failureKind = FileEngineFallbackKind.UnsupportedVerbOrOption
                token = "unsupported-op-or-option"
                manifest = Nothing
                Return False
            End If
        End If

        Return True
    End Function

    Private Function HasCarriedMarker(exePath As String) As Boolean
        Dim markerPath As String = FileEnginePaths.GetCarriedMarkerPath(exePath)
        If markerPath.Length = 0 Then Return False
        Return _env.FileExists(markerPath)
    End Function

    Private Function ResolveFinalOrNormalized(exePath As String) As String
        Dim normalized As String = FileEnginePaths.NormalizePath(exePath)
        If normalized.Length = 0 Then Return ""
        Dim resolved As String = _env.ResolveFinalPath(normalized)
        Dim resolvedNormalized As String = FileEnginePaths.NormalizePath(resolved)
        If resolvedNormalized.Length > 0 Then Return resolvedNormalized
        Return normalized
    End Function

    Private Shared Function NormalizeEnvPrefix(rawPrefix As String) As String
        If String.IsNullOrWhiteSpace(rawPrefix) Then Return "FMS"
        Dim trimmed As String = rawPrefix.Trim().TrimEnd("_"c)
        If trimmed.Length = 0 Then Return "FMS"
        Return trimmed
    End Function

    Private Shared Sub RecordFailure(
        ByRef bestFailure As FileEngineFallbackKind,
        ByRef bestToken As String,
        candidateFailure As FileEngineFallbackKind,
        candidateToken As String)
        If FailurePriority(candidateFailure) > FailurePriority(bestFailure) Then
            bestFailure = candidateFailure
            bestToken = If(String.IsNullOrWhiteSpace(candidateToken), candidateFailure.ToString(), candidateToken)
        End If
    End Sub

    Private Shared Function FailurePriority(kind As FileEngineFallbackKind) As Integer
        Select Case kind
            Case FileEngineFallbackKind.UnsupportedVerbOrOption
                Return 6
            Case FileEngineFallbackKind.MissingCarriedMarker
                Return 5
            Case FileEngineFallbackKind.InvalidOutput
                Return 4
            Case FileEngineFallbackKind.BlockedOrQuarantined
                Return 3
            Case FileEngineFallbackKind.StartFailed
                Return 2
            Case FileEngineFallbackKind.MissingExecutable
                Return 1
            Case Else
                Return 0
        End Select
    End Function

End Class
