#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System
Imports System.Collections.Generic
Imports System.Globalization
Imports System.IO
Imports System.Security.Cryptography
Imports System.Text
Imports System.Threading
Imports Sza.FileEngineKit

' Thin host-neutral adapter over Sza.FileEngineKit (WINDOWS-FILE-ENGINE v0.1, FMSWIN-1310).
'
' Replaces the retired FileDoCli.vb wrapper across the .NET 10 viewer, File Manager,
' Share Manager, and ScheduledKit while keeping the net48 x86 fallback strictly in-process
' via the whole-file #If Not NETFRAMEWORK guard.
'
' Contract:
'   - Uses AppEnvPrefix="FMS" (honouring FMS_FILEDO_DISABLE=1 and FMS_FILEDO_EXE).
'   - Isolates state under %LOCALAPPDATA%\SZA\FastMediaSorter\filedo-state (FILEDO_STATE_DIR).
'   - Prefers Tier B resident NDJSON sessions with transparent Tier A downgrade when absent or
'     failed before mutation; FileEngineIsolation probes nohist from the manifest automatically.
'   - Never exposes or logs raw FileDO English message prose: structured operational failures
'     throw token-only FileEngineOperationException / standard .NET exceptions carrying matching
'     Win32 HRESULTs so PathFailure, FailureText, and ScheduledFailure classify them cleanly
'     without retrying operational errors via in-process fallback.

''' <summary>
''' Token-only exception for structured FileDO operational failures (zero raw English prose).
''' Inherits <see cref="IOException"/> with Win32 HRESULTs so existing classifiers stay intact.
''' </summary>
Friend NotInheritable Class FileEngineOperationException
    Inherits IOException

    Friend Sub New(
        outcomeKind As FileEngineOutcomeKind,
        exitCode As Integer,
        diagnosticToken As String,
        hresult As Integer,
        Optional clashCount As Long = 0L,
        Optional failedCount As Long = 0L,
        Optional holderNames As IReadOnlyList(Of String) = Nothing)

        MyBase.New(BuildTokenText(outcomeKind, diagnosticToken), hresult)
        Me.OutcomeKind = outcomeKind
        Me.ExitCode = exitCode
        Me.DiagnosticToken = FileEngineFallbackPolicy.SanitizeDiagnosticToken(diagnosticToken, outcomeKind.ToString().ToLowerInvariant())
        Me.ClashCount = Math.Max(0L, clashCount)
        Me.FailedCount = Math.Max(0L, failedCount)
        Me.HolderNames = If(holderNames, Array.Empty(Of String)())
    End Sub

    Friend ReadOnly Property OutcomeKind As FileEngineOutcomeKind
    Friend ReadOnly Property ExitCode As Integer
    Friend ReadOnly Property DiagnosticToken As String
    Friend ReadOnly Property ClashCount As Long
    Friend ReadOnly Property FailedCount As Long
    Friend ReadOnly Property HolderNames As IReadOnlyList(Of String)

    Private Shared Function BuildTokenText(outcomeKind As FileEngineOutcomeKind, diagnosticToken As String) As String
        Dim safeToken As String = FileEngineFallbackPolicy.SanitizeDiagnosticToken(diagnosticToken, outcomeKind.ToString().ToLowerInvariant())
        Return "file-engine:" & outcomeKind.ToString() & ":" & safeToken
    End Function

End Class

''' <summary>Structured result of <c>filedo list --json</c> (host-neutral DTO, FMSWIN-1312).</summary>
Friend NotInheritable Class FileEngineListResult
    Public Property Root As String = ""
    Public Property RelativePaths As IReadOnlyList(Of String) = Array.Empty(Of String)()
    Public Property MatchedBytes As Long?
    Public Property Incomplete As Boolean
    Public Property Truncated As Boolean
    Public Property UnreadablePaths As IReadOnlyList(Of String) = Array.Empty(Of String)()
    Public Property UnreadableEntries As Long
    Public Property RawResult As FileEngineExecutionResult
End Class

''' <summary>Structured result of <c>filedo sizes --json</c> (host-neutral DTO, FMSWIN-1312).</summary>
Friend NotInheritable Class FileEngineSizeResult
    Public Property TotalBytes As Long?
    Public Property Incomplete As Boolean
    Public Property Truncated As Boolean
    Public Property UnreadableEntries As Long
    Public Property RawResult As FileEngineExecutionResult
End Class

''' <summary>One logical drive from <c>filedo query drives --json</c> (host-neutral DTO, FMSWIN-1312).</summary>
Friend NotInheritable Class FileEngineDriveEntry
    Public Property Root As String = ""
    Public Property DriveTypeRaw As String = ""
    Public Property Status As String = ""
    Public Property IsReady As Boolean
    Public Property VolumeName As String = ""
    Public Property FileSystem As String = ""
    Public Property TotalBytes As Long
    Public Property FreeBytes As Long
    Public Property AvailableBytes As Long
End Class

''' <summary>OS and hardware summary from <c>filedo query system --json</c> (host-neutral DTO, FMSWIN-1312).</summary>
Friend NotInheritable Class FileEngineSystemInfo
    Public Property Architecture As String = ""
    Public Property OsVersion As String = ""
    Public Property OsCaption As String = ""
    Public Property LogicalProcessors As Integer
    Public Property PhysicalCores As Integer
    Public Property TotalPhysicalBytes As Long
    Public Property AvailablePhysicalBytes As Long
End Class

''' <summary>Physical memory facts from <c>filedo query memory --json</c> (host-neutral DTO, FMSWIN-1312).</summary>
Friend NotInheritable Class FileEngineMemoryInfo
    Public Property TotalPhysicalBytes As Long
    Public Property AvailablePhysicalBytes As Long
    Public Property LoadPercent As Integer
End Class

''' <summary>One socket entry from <c>filedo query ports --json</c> (host-neutral DTO, FMSWIN-1312).</summary>
Friend NotInheritable Class FileEnginePortEntry
    Public Property Protocol As String = ""
    Public Property LocalAddress As String = ""
    Public Property LocalPort As Integer
    Public Property State As String = ""
    Public Property Pid As Integer
    Public Property ProcessName As String = ""
End Class

''' <summary>One Windows service entry from <c>filedo query services --json</c> (host-neutral DTO, FMSWIN-1312).</summary>
Friend NotInheritable Class FileEngineServiceEntry
    Public Property Name As String = ""
    Public Property DisplayName As String = ""
    Public Property State As String = ""
    Public Property Startup As String = ""
    Public Property Pid As Integer
    Public Property Account As String = ""
    Public Property Executable As String = ""
End Class

''' <summary>One entry returned by <c>filedo archive list --json</c> (host-neutral DTO, FMSWIN-1313).</summary>
Friend NotInheritable Class FileEngineArchiveEntry
    Public Property Path As String = ""
    Public Property IsDirectory As Boolean
    Public Property UncompressedSize As Long
    Public Property CompressedSize As Long
    Public Property Crc32 As Long
End Class

''' <summary>Structured result of <c>filedo archive list --json</c> (host-neutral DTO, FMSWIN-1313).</summary>
Friend NotInheritable Class FileEngineArchiveListResult
    Public Property ArchivePath As String = ""
    Public Property Entries As IReadOnlyList(Of FileEngineArchiveEntry) = Array.Empty(Of FileEngineArchiveEntry)()
    Public Property RawResult As FileEngineExecutionResult
End Class

''' <summary>Structured result of <c>filedo archive test --json</c> (host-neutral DTO, FMSWIN-1313).</summary>
Friend NotInheritable Class FileEngineArchiveTestResult
    Public Property Passed As Boolean
    Public Property EntryCount As Long
    Public Property TestedEntries As Long
    Public Property BrokenEntries As Long
    Public Property UnreadableEntries As Long
    Public Property RawResult As FileEngineExecutionResult
End Class

''' <summary>Structured result of <c>filedo archive extract --json</c> (host-neutral DTO, FMSWIN-1313).</summary>
Friend NotInheritable Class FileEngineArchiveExtractResult
    Public Property Succeeded As Boolean
    Public Property WrittenFiles As Long
    Public Property RefusedEntries As Long
    Public Property BrokenEntries As Long
    Public Property Bytes As Long
    Public Property RawResult As FileEngineExecutionResult
End Class

''' <summary>Host-neutral outcome classification for <c>filedo fdsec verify --json</c> (FMSWIN-1313).</summary>
Friend Enum FileEngineFdSecVerifyOutcome
    FallbackRequired = 0
    Verified = 1
    CredentialOrTamper = 2
    Damaged = 3
    Unsupported = 4
    Stopped = 5
    IoError = 6
End Enum

''' <summary>Structured result of <c>filedo fdsec verify --json</c> (host-neutral DTO, FMSWIN-1313).</summary>
Friend NotInheritable Class FileEngineFdSecVerifyResult
    Public Property Outcome As FileEngineFdSecVerifyOutcome = FileEngineFdSecVerifyOutcome.FallbackRequired
    Public Property RawResult As FileEngineExecutionResult
End Class

''' <summary>
''' Host-neutral bridge from viewer / File Manager / ScheduledKit operations to Sza.FileEngineKit.
''' </summary>
Friend Module FileEngineBridge

    Friend Const AppEnvPrefix As String = "FMS"
    Friend Const DisableEnvVar As String = "FMS_FILEDO_DISABLE"
    Friend Const OverrideEnvVar As String = "FMS_FILEDO_EXE"
    Friend Const FdSecVerifyEnvVar As String = "FMS_FDSEC_VERIFY_CRED"
    Friend Const StateVendorSegment As String = "SZA"
    Friend Const StateProductSegment As String = "FastMediaSorter"
    Friend Const StateFolderName As String = "filedo-state"

    Friend Const HResultFileExists As Integer = &H80070050
    Friend Const HResultSharingViolation As Integer = &H80070020
    Friend Const HResultDiskFull As Integer = &H80070070
    Friend Const HResultIoGeneric As Integer = &H80131620

    Private Const DefaultHoldersMaxFiles As Integer = 8
    Private Const MaxReportedHolders As Integer = 3

    Private ReadOnly _syncLock As New Object()
    Private ReadOnly _explicitClients As New Dictionary(Of String, FileEngineClient)(StringComparer.OrdinalIgnoreCase)
    Private ReadOnly _sharedManifestCache As New FileEngineManifestCache()
    Private _defaultClient As FileEngineClient
    Private _injectedClient As FileEngineClient
    Private _discoveryEnv As IFileEngineDiscoveryEnvironment
    Private _tierATransport As IFileEngineProcessTransport
    Private _sessionProcessFactory As IFileEngineSessionProcessFactory
    Private _isolationOverride As FileEngineIsolationOptions
    Private _processExitHooked As Boolean

    ' ------------------------------------------------------------- isolation & seams ----

    Friend Function NormalizeAbsolutePath(rawPath As String) As String
        If String.IsNullOrWhiteSpace(rawPath) Then Return ""
        Dim trimmed As String = rawPath.Trim().Trim(""""c)
        If trimmed.Length = 0 OrElse Not Path.IsPathFullyQualified(trimmed) Then Return ""
        Try
            Return Path.GetFullPath(trimmed)
        Catch ex As Exception When TypeOf ex Is ArgumentException OrElse TypeOf ex Is NotSupportedException OrElse TypeOf ex Is PathTooLongException
            Return ""
        End Try
    End Function

    Friend Function DefaultStateDirectory() As String
        Try
            Dim localAppData As String = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)
            If String.IsNullOrWhiteSpace(localAppData) Then Return ""
            Return NormalizeAbsolutePath(Path.Combine(localAppData, StateVendorSegment, StateProductSegment, StateFolderName))
        Catch ex As Exception When TypeOf ex Is ArgumentException OrElse TypeOf ex Is PlatformNotSupportedException
            Return ""
        End Try
    End Function

    Friend Function DefaultIsolationOptions() As FileEngineIsolationOptions
        Return New FileEngineIsolationOptions With {
            .ProductName = StateProductSegment,
            .StateDirectory = DefaultStateDirectory(),
            .SuppressHistory = True,
            .UseIsolatedStateForVd = False
        }
    End Function

    Friend Function DefaultDiscoveryOptions() As FileEngineDiscoveryOptions
        Return New FileEngineDiscoveryOptions With {
            .AppEnvPrefix = AppEnvPrefix,
            .MinCliVersion = "1.0"
        }
    End Function

    Friend ReadOnly Property ActiveIsolation As FileEngineIsolationOptions
        Get
            SyncLock _syncLock
                Return If(_isolationOverride, DefaultIsolationOptions())
            End SyncLock
        End Get
    End Property

    ''' <summary>
    ''' Replaces client/discovery/transport/session/isolation hooks for unit tests.
    ''' Caller retains ownership of an injected <paramref name="client"/>; bridge-owned cached clients are disposed
    ''' and the shared capability manifest cache is cleared.
    ''' </summary>
    Friend Sub ConfigureForTests(
        Optional client As FileEngineClient = Nothing,
        Optional discoveryEnvironment As IFileEngineDiscoveryEnvironment = Nothing,
        Optional tierATransport As IFileEngineProcessTransport = Nothing,
        Optional sessionProcessFactory As IFileEngineSessionProcessFactory = Nothing,
        Optional isolation As FileEngineIsolationOptions = Nothing)

        Dim toDispose As List(Of FileEngineClient) = Nothing
        SyncLock _syncLock
            toDispose = DrainOwnedClientsLocked()
            _sharedManifestCache.Clear()
            _injectedClient = client
            _discoveryEnv = discoveryEnvironment
            _tierATransport = tierATransport
            _sessionProcessFactory = sessionProcessFactory
            _isolationOverride = isolation
        End SyncLock
        DisposeClients(toDispose)
    End Sub

    ''' <summary>Restores default discovery/isolation/transport wiring and disposes cached bridge clients.</summary>
    Friend Sub ResetForTests()
        ConfigureForTests()
    End Sub

    Private Function DrainOwnedClientsLocked() As List(Of FileEngineClient)
        Dim list As New List(Of FileEngineClient)()
        If _defaultClient IsNot Nothing Then
            list.Add(_defaultClient)
            _defaultClient = Nothing
        End If
        For Each kv As KeyValuePair(Of String, FileEngineClient) In _explicitClients
            If kv.Value IsNot Nothing Then list.Add(kv.Value)
        Next
        _explicitClients.Clear()
        Return list
    End Function

    Private Sub DisposeClients(clients As List(Of FileEngineClient))
        If clients Is Nothing Then Return
        For Each c As FileEngineClient In clients
            Try
                c.Dispose()
            Catch ex As Exception
            End Try
        Next
    End Sub

    Private Sub EnsureProcessExitHookLocked()
        If _processExitHooked Then Return
        _processExitHooked = True
        AddHandler AppDomain.CurrentDomain.ProcessExit, AddressOf OnProcessExit
    End Sub

    Private Sub OnProcessExit(sender As Object, e As EventArgs)
        Dim toDispose As List(Of FileEngineClient) = Nothing
        SyncLock _syncLock
            toDispose = DrainOwnedClientsLocked()
        End SyncLock
        DisposeClients(toDispose)
    End Sub

    Private Function GetOrCreateDefaultClient() As FileEngineClient
        SyncLock _syncLock
            EnsureProcessExitHookLocked()
            If _injectedClient IsNot Nothing Then Return _injectedClient
            If _defaultClient Is Nothing Then
                Dim isolation As FileEngineIsolationOptions = If(_isolationOverride, DefaultIsolationOptions())
                Dim discEnv As IFileEngineDiscoveryEnvironment = If(_discoveryEnv, New DefaultFileEngineDiscoveryEnvironment())
                Dim discovery As New FileEngineDiscovery(discEnv, _sharedManifestCache)
                Dim opts As New FileEngineClientOptions With {
                    .DiscoveryOptions = DefaultDiscoveryOptions(),
                    .Isolation = isolation,
                    .PreferTierB = True
                }
                _defaultClient = New FileEngineClient(opts, discovery, _tierATransport, _sessionProcessFactory)
            End If
            Return _defaultClient
        End SyncLock
    End Function

    Private Function GetOrCreateExplicitClient(normalizedExe As String) As FileEngineClient
        SyncLock _syncLock
            EnsureProcessExitHookLocked()
            If _injectedClient IsNot Nothing Then Return _injectedClient
            Dim existing As FileEngineClient = Nothing
            If _explicitClients.TryGetValue(normalizedExe, existing) AndAlso existing IsNot Nothing Then
                Return existing
            End If
            Dim isolation As FileEngineIsolationOptions = If(_isolationOverride, DefaultIsolationOptions())
            Dim innerEnv As IFileEngineDiscoveryEnvironment = If(_discoveryEnv, New DefaultFileEngineDiscoveryEnvironment())
            Dim scopedEnv As New ExplicitExeDiscoveryEnvironment(innerEnv, normalizedExe)
            Dim discovery As New FileEngineDiscovery(scopedEnv, _sharedManifestCache)
            Dim opts As New FileEngineClientOptions With {
                .DiscoveryOptions = DefaultDiscoveryOptions(),
                .Isolation = isolation,
                .PreferTierB = True
            }
            Dim created As New FileEngineClient(opts, discovery, _tierATransport, _sessionProcessFactory)
            _explicitClients(normalizedExe) = created
            Return created
        End SyncLock
    End Function

    ''' <summary>
    ''' Scopes discovery to a single explicit executable path without falling through to PATH/registry,
    ''' while still honouring FMS_FILEDO_DISABLE from the underlying environment.
    ''' </summary>
    Private NotInheritable Class ExplicitExeDiscoveryEnvironment
        Implements IFileEngineDiscoveryEnvironment

        Private ReadOnly _inner As IFileEngineDiscoveryEnvironment
        Private ReadOnly _explicitExe As String

        Friend Sub New(inner As IFileEngineDiscoveryEnvironment, explicitExe As String)
            _inner = inner
            _explicitExe = explicitExe
        End Sub

        Public Function GetEnvironmentVariable(name As String) As String Implements IFileEngineDiscoveryEnvironment.GetEnvironmentVariable
            If String.Equals(name, DisableEnvVar, StringComparison.OrdinalIgnoreCase) Then
                Return _inner.GetEnvironmentVariable(name)
            End If
            If String.Equals(name, OverrideEnvVar, StringComparison.OrdinalIgnoreCase) Then
                Return _explicitExe
            End If
            Return ""
        End Function

        Public Function FileExists(path As String) As Boolean Implements IFileEngineDiscoveryEnvironment.FileExists
            Return _inner.FileExists(path)
        End Function

        Public Function GetLastWriteTimeUtc(path As String) As DateTime Implements IFileEngineDiscoveryEnvironment.GetLastWriteTimeUtc
            Return _inner.GetLastWriteTimeUtc(path)
        End Function

        Public Function ResolveFinalPath(path As String) As String Implements IFileEngineDiscoveryEnvironment.ResolveFinalPath
            Return _inner.ResolveFinalPath(path)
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
            Return _inner.ProbeManifest(exePath, timeoutMs)
        End Function

    End Class

    ' ------------------------------------------------------------- argument builders ----
    ' Raw operation arguments intentionally omit --json and nohist so FileEngineIsolation
    ' attaches --json and probes nohist dynamically from the manifest.

    Friend Function BuildCopyArguments(sourcePath As String, destPath As String, overwrite As Boolean, permanentReplace As Boolean) As IReadOnlyList(Of String)
        Dim args As New List(Of String)(5) From {"copy", sourcePath, destPath}
        If overwrite Then args.Add("--replace")
        If permanentReplace Then args.Add("--permanent")
        Return args
    End Function

    Friend Function BuildMoveArguments(sourcePath As String, destPath As String, overwrite As Boolean, permanentReplace As Boolean) As IReadOnlyList(Of String)
        Dim args As New List(Of String)(6) From {"move", sourcePath, destPath}
        If overwrite Then args.Add("--replace")
        args.Add("--yes")
        If permanentReplace Then args.Add("--permanent")
        Return args
    End Function

    Friend Function BuildDeleteArguments(targetPath As String, permanent As Boolean) As IReadOnlyList(Of String)
        Dim args As New List(Of String)(4) From {"delete", targetPath, "--yes"}
        If permanent Then args.Add("--permanent")
        Return args
    End Function

    Friend Function BuildHashArguments(targetPath As String, Optional algorithm As String = "sha256") As IReadOnlyList(Of String)
        Dim algo As String = If(String.IsNullOrWhiteSpace(algorithm), "sha256", algorithm.Trim().ToLowerInvariant())
        Return New List(Of String)(4) From {"hash", targetPath, "--algo", algo}
    End Function

    Friend Function BuildCompareArguments(sourceDir As String, destDir As String, Optional byHash As Boolean = True) As IReadOnlyList(Of String)
        Dim args As New List(Of String)(5) From {"compare", sourceDir, destDir, "--strict"}
        If byHash Then args.Add("--by-hash")
        Return args
    End Function

    Friend Function BuildUndoArguments(runId As Long) As IReadOnlyList(Of String)
        Return New List(Of String)(2) From {"undo", runId.ToString(CultureInfo.InvariantCulture)}
    End Function

    Friend Function BuildHoldersArguments(targetPath As String, Optional maxFiles As Integer = DefaultHoldersMaxFiles) As IReadOnlyList(Of String)
        Dim args As New List(Of String)(4) From {"holders", targetPath}
        If maxFiles > 0 Then
            args.Add("--max-files")
            args.Add(maxFiles.ToString(CultureInfo.InvariantCulture))
        End If
        Return args
    End Function

    Friend Function BuildSizesArguments(rootPath As String) As IReadOnlyList(Of String)
        Return New List(Of String)(2) From {"sizes", rootPath}
    End Function

    Friend Function BuildListArguments(rootPath As String, includeSubfolders As Boolean, Optional filePattern As String = "") As IReadOnlyList(Of String)
        Dim args As New List(Of String)(8) From {"list", rootPath}
        If Not includeSubfolders Then
            args.Add("--depth")
            args.Add("1")
        End If
        Dim trimmedPattern As String = If(filePattern, "").Trim()
        If trimmedPattern.Length > 0 AndAlso
           Not String.Equals(trimmedPattern, "*", StringComparison.Ordinal) AndAlso
           Not String.Equals(trimmedPattern, "*.*", StringComparison.Ordinal) Then
            args.Add("--name")
            args.Add(trimmedPattern)
        End If
        args.Add("--type")
        args.Add("file")
        Return args
    End Function

    Friend Function BuildQueryDrivesArguments() As IReadOnlyList(Of String)
        Return New List(Of String)(2) From {"query", "drives"}
    End Function

    Friend Function BuildQuerySystemArguments() As IReadOnlyList(Of String)
        Return New List(Of String)(2) From {"query", "system"}
    End Function

    Friend Function BuildQueryMemoryArguments() As IReadOnlyList(Of String)
        Return New List(Of String)(2) From {"query", "memory"}
    End Function

    Friend Function BuildQueryPortsArguments(Optional listeningOnly As Boolean = True, Optional protocol As String = "tcp") As IReadOnlyList(Of String)
        Dim args As New List(Of String)(5) From {"query", "ports"}
        If listeningOnly Then args.Add("--listen")
        Dim proto As String = If(protocol, "").Trim().ToLowerInvariant()
        If proto.Length > 0 Then
            args.Add("--protocol")
            args.Add(proto)
        End If
        Return args
    End Function

    Friend Function BuildQueryServicesArguments(Optional matchText As String = "") As IReadOnlyList(Of String)
        Dim args As New List(Of String)(4) From {"query", "services"}
        Dim trimmedMatch As String = If(matchText, "").Trim()
        If trimmedMatch.Length > 0 Then
            args.Add("--match")
            args.Add(trimmedMatch)
        End If
        Return args
    End Function

    Friend Function BuildArchiveListArguments(archivePath As String) As IReadOnlyList(Of String)
        Return New List(Of String)(3) From {"archive", "list", archivePath}
    End Function

    Friend Function BuildArchiveTestArguments(archivePath As String) As IReadOnlyList(Of String)
        Return New List(Of String)(3) From {"archive", "test", archivePath}
    End Function

    Friend Function BuildArchiveExtractEntryArguments(
        archivePath As String,
        entryPath As String,
        outputFilePath As String,
        Optional replace As Boolean = False) As IReadOnlyList(Of String)

        Dim args As New List(Of String)(8) From {"archive", "extract", archivePath, "--entry", entryPath, "--out", outputFilePath}
        If replace Then args.Add("--replace")
        Return args
    End Function

    Friend Function BuildArchiveExtractDirectoryArguments(
        archivePath As String,
        outputDir As String,
        maxFiles As Integer,
        maxBytes As Long,
        Optional replace As Boolean = False) As IReadOnlyList(Of String)

        Dim args As New List(Of String)(11) From {"archive", "extract", archivePath, "to", outputDir, "--permanent"}
        If maxFiles > 0 Then
            args.Add("--max-files")
            args.Add(maxFiles.ToString(CultureInfo.InvariantCulture))
        End If
        If maxBytes > 0L Then
            args.Add("--max-bytes")
            args.Add(maxBytes.ToString(CultureInfo.InvariantCulture))
        End If
        If replace Then args.Add("--replace")
        Return args
    End Function

    Friend Function BuildFdSecVerifyArguments(
        containerPath As String,
        Optional credentialEnvVar As String = FdSecVerifyEnvVar) As IReadOnlyList(Of String)

        Dim envName As String = If(String.IsNullOrWhiteSpace(credentialEnvVar), FdSecVerifyEnvVar, credentialEnvVar.Trim())
        Return New List(Of String)(4) From {"fdsec", "verify", containerPath, "pe:" & envName}
    End Function

    ' ---------------------------------------------------------------- core execution ----

    Friend Function Execute(
        options As FileEngineRunOptions,
        Optional exePath As String = Nothing,
        Optional ct As CancellationToken = Nothing,
        Optional isMutatingOperation As Boolean? = Nothing) As FileEngineClientCallResult

        If options Is Nothing Then Throw New ArgumentNullException(NameOf(options))
        If options.Isolation Is Nothing Then
            options.Isolation = ActiveIsolation
        End If

        If exePath IsNot Nothing Then
            Dim trimmed As String = exePath.Trim()
            If trimmed.Length = 0 Then
                Return New FileEngineClientCallResult With {
                    .TransportUsed = FileEngineTransportKind.Fallback,
                    .Result = FileEngineFallbackPolicy.CreateFallbackResult(
                        FileEngineFallbackKind.MissingExecutable,
                        "missing-explicit-exe",
                        options.OperationName,
                        ct.IsCancellationRequested)
                }
            End If
            Dim normalizedExe As String = NormalizeAbsolutePath(trimmed)
            If normalizedExe.Length = 0 Then
                Return New FileEngineClientCallResult With {
                    .TransportUsed = FileEngineTransportKind.Fallback,
                    .Result = FileEngineFallbackPolicy.CreateFallbackResult(
                        FileEngineFallbackKind.MissingExecutable,
                        "invalid-explicit-exe",
                        options.OperationName,
                        ct.IsCancellationRequested)
                }
            End If
            Dim explicitClient As FileEngineClient = GetOrCreateExplicitClient(normalizedExe)
            Return explicitClient.Execute(options, cancellationToken:=ct, isMutatingOperation:=isMutatingOperation)
        End If

        Dim client As FileEngineClient = GetOrCreateDefaultClient()
        Return client.Execute(options, cancellationToken:=ct, isMutatingOperation:=isMutatingOperation)
    End Function

    ''' <summary>
    ''' Executes a call strictly over Tier A one-shot CLI so per-call <c>ExtraEnvironment</c>
    ''' reaches the child <c>ProcessStartInfo.EnvironmentVariables</c> (Tier B NDJSON frames cannot carry env vars).
    ''' </summary>
    Friend Function ExecuteTierAOnly(
        options As FileEngineRunOptions,
        Optional exePath As String = Nothing,
        Optional ct As CancellationToken = Nothing) As FileEngineClientCallResult

        If options Is Nothing Then Throw New ArgumentNullException(NameOf(options))
        If options.Isolation Is Nothing Then
            options.Isolation = ActiveIsolation
        End If

        Dim injected As FileEngineClient = Nothing
        Dim discEnv As IFileEngineDiscoveryEnvironment = Nothing
        Dim transport As IFileEngineProcessTransport = Nothing
        SyncLock _syncLock
            injected = _injectedClient
            discEnv = _discoveryEnv
            transport = _tierATransport
        End SyncLock

        If injected IsNot Nothing Then
            Return injected.Execute(options, cancellationToken:=ct, isMutatingOperation:=False)
        End If

        Dim baseEnv As IFileEngineDiscoveryEnvironment = If(discEnv, New DefaultFileEngineDiscoveryEnvironment())
        Dim effectiveEnv As IFileEngineDiscoveryEnvironment = baseEnv
        If exePath IsNot Nothing Then
            Dim trimmed As String = exePath.Trim()
            If trimmed.Length = 0 Then
                Return New FileEngineClientCallResult With {
                    .TransportUsed = FileEngineTransportKind.Fallback,
                    .Result = FileEngineFallbackPolicy.CreateFallbackResult(
                        FileEngineFallbackKind.MissingExecutable,
                        "missing-explicit-exe",
                        options.OperationName,
                        ct.IsCancellationRequested)
                }
            End If
            Dim normalizedExe As String = NormalizeAbsolutePath(trimmed)
            If normalizedExe.Length = 0 Then
                Return New FileEngineClientCallResult With {
                    .TransportUsed = FileEngineTransportKind.Fallback,
                    .Result = FileEngineFallbackPolicy.CreateFallbackResult(
                        FileEngineFallbackKind.MissingExecutable,
                        "invalid-explicit-exe",
                        options.OperationName,
                        ct.IsCancellationRequested)
                }
            End If
            effectiveEnv = New ExplicitExeDiscoveryEnvironment(baseEnv, normalizedExe)
        End If

        If options.DiscoveryOptions Is Nothing Then
            Dim discOpts As FileEngineDiscoveryOptions = DefaultDiscoveryOptions()
            discOpts.RequiredOperation = options.OperationName
            discOpts.RequiredOptions = options.RequiredOptions
            options.DiscoveryOptions = discOpts
        End If

        Dim discovery As New FileEngineDiscovery(effectiveEnv, _sharedManifestCache)
        Dim runner As New FileEngineTierARunner(discovery, transport)
        Dim execResult As FileEngineExecutionResult = runner.Run(options, ct)
        Return New FileEngineClientCallResult With {
            .TransportUsed = If(execResult IsNot Nothing AndAlso execResult.ShouldFallback,
                                FileEngineTransportKind.Fallback,
                                FileEngineTransportKind.TierA),
            .Result = execResult
        }
    End Function

    ' ----------------------------------------------------- optional holders lookup ----

    ''' <summary>
    ''' Performs an optional non-elevated <c>filedo holders --json</c> lookup when advertised in the manifest.
    ''' Never throws and never fails a caller when <c>holders</c> is absent or returns no entries.
    ''' </summary>
    Friend Function TryLookupHolders(
        targetPath As String,
        ct As CancellationToken,
        ByRef holdersResult As FileEngineHoldersResult,
        Optional maxFiles As Integer = DefaultHoldersMaxFiles,
        Optional exePath As String = Nothing) As Boolean

        holdersResult = Nothing
        If String.IsNullOrWhiteSpace(targetPath) Then Return False
        Try
            Dim opts As New FileEngineRunOptions With {
                .OperationName = "holders",
                .Arguments = BuildHoldersArguments(targetPath, maxFiles),
                .Isolation = ActiveIsolation,
                .EnsureJsonFlag = True
            }
            Dim callRes As FileEngineClientCallResult = Execute(opts, exePath, ct, isMutatingOperation:=False)
            Dim parsed As FileEngineHoldersResult = FileEngineFallbackPolicy.ParseHoldersResult(callRes.Result)
            If parsed Is Nothing OrElse parsed.ShouldFallback OrElse Not parsed.Succeeded Then
                Return False
            End If
            holdersResult = parsed
            Return parsed.Holders.Count > 0
        Catch ex As Exception
            Return False
        End Try
    End Function

    Private Function ResolveHolderProcessNames(targetPath As String, exePath As String, ct As CancellationToken) As IReadOnlyList(Of String)
        Dim holdersResult As FileEngineHoldersResult = Nothing
        If Not TryLookupHolders(targetPath, ct, holdersResult, DefaultHoldersMaxFiles, exePath) Then
            Return Array.Empty(Of String)()
        End If
        Dim names As New List(Of String)(MaxReportedHolders)
        Dim seen As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        For Each entry As FileEngineHolderEntry In holdersResult.Holders
            If entry Is Nothing Then Continue For
            Dim name As String = If(entry.ProcessName, "").Trim()
            If name.Length = 0 OrElse Not seen.Add(name) Then Continue For
            names.Add(name)
            If names.Count >= MaxReportedHolders Then Exit For
        Next
        Return names.AsReadOnly()
    End Function

    ' ------------------------------------------------------------- exception mapping ----

    ''' <summary>
    ''' Maps a structured non-success <see cref="FileEngineExecutionResult"/> to a typed .NET exception
    ''' with matching Win32 HRESULT and token-only text (zero raw FileDO English prose).
    ''' </summary>
    Friend Function ToException(
        result As FileEngineExecutionResult,
        Optional targetPath As String = "",
        Optional exePath As String = Nothing,
        Optional ct As CancellationToken = Nothing,
        Optional lookupHolders As Boolean = True) As Exception

        If result Is Nothing Then
            Return New FileEngineOperationException(FileEngineOutcomeKind.OperationalFailure, -1, "no-result", HResultIoGeneric)
        End If

        Dim safeToken As String = FileEngineFallbackPolicy.SanitizeDiagnosticToken(
            If(String.IsNullOrWhiteSpace(result.DiagnosticToken), result.Reason, result.DiagnosticToken),
            result.OutcomeKind.ToString().ToLowerInvariant())

        If result.OutcomeKind = FileEngineOutcomeKind.Stopped OrElse
           result.ProcessExitCode = 16 OrElse
           String.Equals(result.Status, "stopped", StringComparison.OrdinalIgnoreCase) Then
            Return New OperationCanceledException(safeToken)
        End If

        If result.OutcomeKind = FileEngineOutcomeKind.ContainerBusy OrElse result.ProcessExitCode = 24 Then
            Return New FileEngineOperationException(FileEngineOutcomeKind.ContainerBusy, result.ProcessExitCode, safeToken, HResultSharingViolation)
        End If

        If result.OutcomeKind = FileEngineOutcomeKind.FileInUse Then
            Dim holderNames As IReadOnlyList(Of String) = Array.Empty(Of String)()
            If lookupHolders AndAlso Not String.IsNullOrWhiteSpace(targetPath) Then
                holderNames = ResolveHolderProcessNames(targetPath, exePath, ct)
            End If
            Return New FileEngineOperationException(
                FileEngineOutcomeKind.FileInUse,
                result.ProcessExitCode,
                safeToken,
                HResultSharingViolation,
                holderNames:=holderNames)
        End If

        Dim undoConflict As Long = ReadCount(result.Counts, "conflictCount", "Conflict", "conflict")
        Dim undoLost As Long = ReadCount(result.Counts, "lostCount", "Lost", "lost")
        Dim undoFailed As Long = ReadCount(result.Counts, "failedCount", "Failed", "failed")
        If undoConflict > 0L Then
            Return New FileEngineOperationException(
                FileEngineOutcomeKind.AlreadyExists,
                result.ProcessExitCode,
                safeToken,
                HResultFileExists,
                clashCount:=undoConflict,
                failedCount:=undoFailed)
        End If
        If undoLost > 0L AndAlso undoFailed = 0L Then
            Return New FileNotFoundException(safeToken, If(targetPath, ""))
        End If

        Dim clashCount As Long = Math.Max(CLng(result.ClashList.Count), result.Counts.ClashCount)
        Dim failedListCount As Long = Math.Max(CLng(result.FailedList.Count), result.Counts.FailedListCount)
        Dim failedCount As Long = Math.Max(failedListCount, result.Counts.FailedFiles)
        If result.OutcomeKind = FileEngineOutcomeKind.PartialFailure OrElse
           clashCount > 0L OrElse failedCount > 0L Then
            Dim partialHResult As Integer = If(clashCount > 0L AndAlso failedCount = 0L, HResultFileExists, HResultIoGeneric)
            Return New FileEngineOperationException(
                FileEngineOutcomeKind.PartialFailure,
                result.ProcessExitCode,
                safeToken,
                partialHResult,
                clashCount:=clashCount,
                failedCount:=failedCount)
        End If

        If result.OutcomeKind = FileEngineOutcomeKind.AlreadyExists OrElse
           (result.ProcessExitCode = 2 AndAlso result.Counts.KeptFiles > 0L) Then
            Return New FileEngineOperationException(FileEngineOutcomeKind.AlreadyExists, result.ProcessExitCode, safeToken, HResultFileExists)
        End If

        If result.OutcomeKind = FileEngineOutcomeKind.VolumeFull OrElse result.ProcessExitCode = 13 Then
            Return New FileEngineOperationException(FileEngineOutcomeKind.VolumeFull, result.ProcessExitCode, safeToken, HResultDiskFull)
        End If

        If result.OutcomeKind = FileEngineOutcomeKind.AccessDenied OrElse result.ProcessExitCode = 12 Then
            Return New UnauthorizedAccessException(safeToken)
        End If

        If result.OutcomeKind = FileEngineOutcomeKind.TargetMissing OrElse result.ProcessExitCode = 11 Then
            Return New FileNotFoundException(safeToken, If(targetPath, ""))
        End If

        If result.OutcomeKind = FileEngineOutcomeKind.BadArgument OrElse result.ProcessExitCode = 10 Then
            Return New ArgumentException(safeToken)
        End If

        If result.OutcomeKind = FileEngineOutcomeKind.ContainerError OrElse
           (result.ProcessExitCode >= 20 AndAlso result.ProcessExitCode <= 23) Then
            Return New InvalidDataException(safeToken)
        End If

        If result.OutcomeKind = FileEngineOutcomeKind.IoOrNetworkError OrElse
           result.ProcessExitCode = 14 OrElse result.ProcessExitCode = 15 Then
            Return New FileEngineOperationException(FileEngineOutcomeKind.IoOrNetworkError, result.ProcessExitCode, safeToken, HResultIoGeneric)
        End If

        Return New FileEngineOperationException(FileEngineOutcomeKind.OperationalFailure, result.ProcessExitCode, safeToken, HResultIoGeneric)
    End Function

    Private Function ReadCount(counts As FileEngineCounts, ParamArray keys As String()) As Long
        If counts Is Nothing OrElse counts.AllNumbers Is Nothing OrElse keys Is Nothing Then Return 0L
        For i As Integer = 0 To keys.Length - 1
            Dim val As Long
            If counts.AllNumbers.TryGetValue(keys(i), val) Then Return val
        Next
        Return 0L
    End Function

    ' ------------------------------------------------------------- operation helpers ----

    Friend Function TryCopyFile(
        sourcePath As String,
        destPath As String,
        overwrite As Boolean,
        permanentReplace As Boolean,
        ct As CancellationToken,
        ByRef result As FileEngineExecutionResult,
        Optional exePath As String = Nothing) As Boolean

        ct.ThrowIfCancellationRequested()
        Dim opts As New FileEngineRunOptions With {
            .OperationName = "copy",
            .Arguments = BuildCopyArguments(sourcePath, destPath, overwrite, permanentReplace),
            .SourceSeen = File.Exists(sourcePath),
            .Isolation = ActiveIsolation,
            .EnsureJsonFlag = True
        }
        Dim callRes As FileEngineClientCallResult = Execute(opts, exePath, ct, isMutatingOperation:=True)
        result = callRes.Result
        If result IsNot Nothing AndAlso result.Succeeded Then Return True
        If result IsNot Nothing AndAlso result.ShouldFallback Then
            If result.Started Then AppFileLogger.WriteLine("FileEngineBridge: " & result.FormatSafeDiagnosticLog())
            Return False
        End If
        If result IsNot Nothing Then AppFileLogger.WriteLine("FileEngineBridge: " & result.FormatSafeDiagnosticLog())
        Throw ToException(result, sourcePath, exePath, ct)
    End Function

    Friend Function TryMoveFile(
        sourcePath As String,
        destPath As String,
        overwrite As Boolean,
        permanentReplace As Boolean,
        ct As CancellationToken,
        ByRef result As FileEngineExecutionResult,
        Optional exePath As String = Nothing) As Boolean

        ct.ThrowIfCancellationRequested()
        Dim opts As New FileEngineRunOptions With {
            .OperationName = "move",
            .Arguments = BuildMoveArguments(sourcePath, destPath, overwrite, permanentReplace),
            .SourceSeen = File.Exists(sourcePath),
            .Isolation = ActiveIsolation,
            .EnsureJsonFlag = True
        }
        Dim callRes As FileEngineClientCallResult = Execute(opts, exePath, ct, isMutatingOperation:=True)
        result = callRes.Result
        If result IsNot Nothing AndAlso result.Succeeded Then Return True
        If result IsNot Nothing AndAlso result.ShouldFallback Then
            If result.Started Then AppFileLogger.WriteLine("FileEngineBridge: " & result.FormatSafeDiagnosticLog())
            Return False
        End If
        If result IsNot Nothing Then AppFileLogger.WriteLine("FileEngineBridge: " & result.FormatSafeDiagnosticLog())
        Throw ToException(result, sourcePath, exePath, ct)
    End Function

    Friend Function TryDeleteFile(
        targetPath As String,
        permanent As Boolean,
        ct As CancellationToken,
        ByRef result As FileEngineExecutionResult,
        Optional exePath As String = Nothing) As Boolean

        ct.ThrowIfCancellationRequested()
        Dim opts As New FileEngineRunOptions With {
            .OperationName = "delete",
            .Arguments = BuildDeleteArguments(targetPath, permanent),
            .SourceSeen = File.Exists(targetPath),
            .Isolation = ActiveIsolation,
            .EnsureJsonFlag = True
        }
        Dim callRes As FileEngineClientCallResult = Execute(opts, exePath, ct, isMutatingOperation:=True)
        result = callRes.Result
        If result IsNot Nothing AndAlso result.Succeeded Then Return True
        If result IsNot Nothing AndAlso result.ShouldFallback Then
            If result.Started Then AppFileLogger.WriteLine("FileEngineBridge: " & result.FormatSafeDiagnosticLog())
            Return False
        End If
        If result IsNot Nothing Then AppFileLogger.WriteLine("FileEngineBridge: " & result.FormatSafeDiagnosticLog())
        Throw ToException(result, targetPath, exePath, ct)
    End Function

    Friend Function TryUndoRun(
        runId As Long,
        ct As CancellationToken,
        ByRef undoResult As FileEngineUndoResult,
        Optional exePath As String = Nothing) As FileEngineUndoOutcomeKind

        ct.ThrowIfCancellationRequested()
        If runId <= 0L Then
            undoResult = New FileEngineUndoResult With {
                .RunId = runId,
                .Outcome = FileEngineUndoOutcomeKind.FallbackRequired,
                .FallbackKind = FileEngineFallbackKind.UnsupportedVerbOrOption,
                .ShouldFallback = True,
                .DiagnosticToken = "invalid-run-id"
            }
            Return FileEngineUndoOutcomeKind.FallbackRequired
        End If

        Dim opts As New FileEngineRunOptions With {
            .OperationName = "undo",
            .Arguments = BuildUndoArguments(runId),
            .Isolation = ActiveIsolation,
            .EnsureJsonFlag = True
        }
        Dim callRes As FileEngineClientCallResult = Execute(opts, exePath, ct, isMutatingOperation:=True)
        undoResult = FileEngineFallbackPolicy.ClassifyUndoResult(runId, callRes.Result)
        If undoResult.ShouldFallback AndAlso callRes.Result IsNot Nothing AndAlso callRes.Result.Started Then
            AppFileLogger.WriteLine("FileEngineBridge: " & callRes.Result.FormatSafeDiagnosticLog())
        ElseIf Not undoResult.ShouldFallback AndAlso undoResult.Outcome <> FileEngineUndoOutcomeKind.Restored AndAlso callRes.Result IsNot Nothing Then
            AppFileLogger.WriteLine("FileEngineBridge: " & callRes.Result.FormatSafeDiagnosticLog())
        End If
        Return undoResult.Outcome
    End Function

    Friend Function TryHashFileSha256(
        filePath As String,
        ct As CancellationToken,
        ByRef hashBytes As Byte(),
        Optional exePath As String = Nothing) As Boolean

        hashBytes = Nothing
        ct.ThrowIfCancellationRequested()
        Dim opts As New FileEngineRunOptions With {
            .OperationName = "hash",
            .Arguments = BuildHashArguments(filePath, "sha256"),
            .Isolation = ActiveIsolation,
            .EnsureJsonFlag = True
        }
        Dim callRes As FileEngineClientCallResult = Execute(opts, exePath, ct, isMutatingOperation:=False)
        Dim result As FileEngineExecutionResult = callRes.Result
        If result Is Nothing OrElse result.ShouldFallback Then
            If result IsNot Nothing AndAlso result.Started Then
                AppFileLogger.WriteLine("FileEngineBridge: " & result.FormatSafeDiagnosticLog())
            End If
            Return False
        End If
        If Not result.Succeeded Then
            AppFileLogger.WriteLine("FileEngineBridge: " & result.FormatSafeDiagnosticLog())
            Throw ToException(result, filePath, exePath, ct, lookupHolders:=False)
        End If

        Dim hashHex As String = ReadStringValue(result.Data, "hash")
        If hashHex.Length <> 64 Then
            AppFileLogger.WriteLine("FileEngineBridge: hash-invalid-output")
            Return False
        End If
        Try
            Dim bytes As Byte() = Convert.FromHexString(hashHex)
            If bytes.Length <> 32 Then Return False
            hashBytes = bytes
            Return True
        Catch ex As FormatException
            Return False
        End Try
    End Function

    Friend Function ComputeFileSha256(
        filePath As String,
        Optional ct As CancellationToken = Nothing,
        Optional exePath As String = Nothing) As Byte()

        Dim digest As Byte() = Nothing
        If TryHashFileSha256(filePath, ct, digest, exePath) Then Return digest
        ct.ThrowIfCancellationRequested()
        Return ComputeSha256InProcess(filePath)
    End Function

    Friend Function TryCompareDirectories(
        sourceDir As String,
        destDir As String,
        byHash As Boolean,
        ct As CancellationToken,
        ByRef equal As Boolean,
        ByRef result As FileEngineExecutionResult,
        Optional exePath As String = Nothing) As Boolean

        equal = False
        ct.ThrowIfCancellationRequested()
        Dim opts As New FileEngineRunOptions With {
            .OperationName = "compare",
            .Arguments = BuildCompareArguments(sourceDir, destDir, byHash),
            .Isolation = ActiveIsolation,
            .EnsureJsonFlag = True
        }
        Dim callRes As FileEngineClientCallResult = Execute(opts, exePath, ct, isMutatingOperation:=False)
        result = callRes.Result
        If result Is Nothing OrElse result.ShouldFallback Then
            If result IsNot Nothing AndAlso result.Started Then
                AppFileLogger.WriteLine("FileEngineBridge: " & result.FormatSafeDiagnosticLog())
            End If
            Return False
        End If
        If result.Succeeded Then
            equal = True
            Return True
        End If
        If result.ProcessExitCode = 1 AndAlso
           (String.Equals(result.Reason, "compare-differs", StringComparison.OrdinalIgnoreCase) OrElse
            result.Counts.DifferentFiles > 0L OrElse result.Counts.OnlyInSource > 0L OrElse result.Counts.OnlyInTarget > 0L) Then
            equal = False
            Return True
        End If
        AppFileLogger.WriteLine("FileEngineBridge: " & result.FormatSafeDiagnosticLog())
        Throw ToException(result, sourceDir, exePath, ct, lookupHolders:=False)
    End Function

    Friend Function CompareDirectories(
        sourceDir As String,
        destDir As String,
        Optional byHash As Boolean = True,
        Optional ct As CancellationToken = Nothing,
        Optional exePath As String = Nothing) As Boolean

        Dim equal As Boolean = False
        Dim result As FileEngineExecutionResult = Nothing
        If TryCompareDirectories(sourceDir, destDir, byHash, ct, equal, result, exePath) Then
            Return equal
        End If
        Return CompareDirectoriesInProcess(sourceDir, destDir, byHash, ct)
    End Function

    Friend Function CompareDirectoriesInProcess(sourceDir As String, destDir As String, byHash As Boolean, ct As CancellationToken) As Boolean
        ct.ThrowIfCancellationRequested()
        If Not Directory.Exists(sourceDir) Then Throw New DirectoryNotFoundException("Directory not found.")
        If Not Directory.Exists(destDir) Then Throw New DirectoryNotFoundException("Directory not found.")

        Dim leftFiles As Dictionary(Of String, FileInfo) = CollectTreeFiles(sourceDir, ct)
        Dim rightFiles As Dictionary(Of String, FileInfo) = CollectTreeFiles(destDir, ct)
        If leftFiles.Count <> rightFiles.Count Then Return False

        For Each pair As KeyValuePair(Of String, FileInfo) In leftFiles
            ct.ThrowIfCancellationRequested()
            Dim other As FileInfo = Nothing
            If Not rightFiles.TryGetValue(pair.Key, other) Then Return False
            If pair.Value.Length <> other.Length Then Return False
            If byHash Then
                Dim leftHash As Byte() = ComputeSha256InProcess(pair.Value.FullName)
                Dim rightHash As Byte() = ComputeSha256InProcess(other.FullName)
                If Not CryptographicOperations.FixedTimeEquals(leftHash, rightHash) Then Return False
            Else
                If pair.Value.LastWriteTimeUtc <> other.LastWriteTimeUtc Then Return False
            End If
        Next
        Return True
    End Function

    Private Function CollectTreeFiles(rootDir As String, ct As CancellationToken) As Dictionary(Of String, FileInfo)
        Dim fullRoot As String = Path.GetFullPath(rootDir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
        Dim result As New Dictionary(Of String, FileInfo)(StringComparer.OrdinalIgnoreCase)
        Dim stack As New Stack(Of DirectoryInfo)()
        stack.Push(New DirectoryInfo(fullRoot))
        While stack.Count > 0
            ct.ThrowIfCancellationRequested()
            Dim current As DirectoryInfo = stack.Pop()
            For Each entry As FileSystemInfo In current.EnumerateFileSystemInfos("*", SearchOption.TopDirectoryOnly)
                ct.ThrowIfCancellationRequested()
                If (entry.Attributes And FileAttributes.ReparsePoint) <> 0 Then Continue For
                Dim subDir As DirectoryInfo = TryCast(entry, DirectoryInfo)
                If subDir IsNot Nothing Then
                    stack.Push(subDir)
                Else
                    Dim fileEntry As FileInfo = TryCast(entry, FileInfo)
                    If fileEntry IsNot Nothing Then
                        Dim relative As String = Path.GetRelativePath(fullRoot, fileEntry.FullName)
                        result(relative) = fileEntry
                    End If
                End If
            Next
        End While
        Return result
    End Function

    Private Function ComputeSha256InProcess(filePath As String) As Byte()
        Using stream As New FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite Or FileShare.Delete, 81920)
            Using sha As SHA256 = SHA256.Create()
                Return sha.ComputeHash(stream)
            End Using
        End Using
    End Function

    ' -------------------------------------------------- read & query operations (FMSWIN-1312) ----

    Friend Function TryMeasureSizes(
        rootPath As String,
        ct As CancellationToken,
        ByRef sizeResult As FileEngineSizeResult,
        Optional exePath As String = Nothing) As Boolean

        sizeResult = Nothing
        ct.ThrowIfCancellationRequested()
        If String.IsNullOrWhiteSpace(rootPath) Then Return False

        Dim opts As New FileEngineRunOptions With {
            .OperationName = "sizes",
            .Arguments = BuildSizesArguments(rootPath),
            .Isolation = ActiveIsolation,
            .EnsureJsonFlag = True
        }
        Dim callRes As FileEngineClientCallResult = Execute(opts, exePath, ct, isMutatingOperation:=False)
        Dim result As FileEngineExecutionResult = callRes.Result
        If result Is Nothing OrElse result.ShouldFallback Then
            If result IsNot Nothing AndAlso result.Started Then
                AppFileLogger.WriteLine("FileEngineBridge: " & result.FormatSafeDiagnosticLog())
            End If
            Return False
        End If

        Dim incomplete As Boolean = False
        Dim truncated As Boolean = False
        TryReadBool(result.Data, "incomplete", incomplete)
        TryReadBool(result.Data, "truncated", truncated)

        Dim unreadableArr As Object() = Nothing
        Dim unreadableEntries As Long = ReadCount(result.Counts, "unreadableEntries")
        If TryReadArray(result.Data, "unreadable", unreadableArr) AndAlso CLng(unreadableArr.Length) > unreadableEntries Then
            unreadableEntries = CLng(unreadableArr.Length)
        End If

        Dim totalBytes As Long? = Nothing
        Dim parsedTotal As Long
        If result.Counts IsNot Nothing AndAlso result.Counts.AllNumbers IsNot Nothing AndAlso
           result.Counts.AllNumbers.TryGetValue("totalBytes", parsedTotal) Then
            totalBytes = parsedTotal
        End If

        sizeResult = New FileEngineSizeResult With {
            .TotalBytes = totalBytes,
            .Incomplete = incomplete,
            .Truncated = truncated,
            .UnreadableEntries = unreadableEntries,
            .RawResult = result
        }
        Return True
    End Function

    Friend Function TryListFiles(
        rootPath As String,
        includeSubfolders As Boolean,
        ct As CancellationToken,
        ByRef listResult As FileEngineListResult,
        Optional filePattern As String = "",
        Optional exePath As String = Nothing) As Boolean

        listResult = Nothing
        ct.ThrowIfCancellationRequested()
        If String.IsNullOrWhiteSpace(rootPath) Then Return False

        Dim opts As New FileEngineRunOptions With {
            .OperationName = "list",
            .Arguments = BuildListArguments(rootPath, includeSubfolders, filePattern),
            .Isolation = ActiveIsolation,
            .EnsureJsonFlag = True
        }
        Dim callRes As FileEngineClientCallResult = Execute(opts, exePath, ct, isMutatingOperation:=False)
        Dim result As FileEngineExecutionResult = callRes.Result
        If result Is Nothing OrElse result.ShouldFallback Then
            If result IsNot Nothing AndAlso result.Started Then
                AppFileLogger.WriteLine("FileEngineBridge: " & result.FormatSafeDiagnosticLog())
            End If
            Return False
        End If

        Dim reportedRoot As String = ReadStringCaseInsensitive(result.Data, "root")
        Dim incomplete As Boolean = False
        Dim truncated As Boolean = False
        TryReadBool(result.Data, "incomplete", incomplete)
        TryReadBool(result.Data, "truncated", truncated)

        Dim paths As New List(Of String)()
        Dim summedBytes As Long = 0L
        Dim filesArr As Object() = Nothing
        If TryReadArray(result.Data, "files", filesArr) Then
            For i As Integer = 0 To filesArr.Length - 1
                Dim fileDict As IDictionary(Of String, Object) = TryCast(filesArr(i), IDictionary(Of String, Object))
                If fileDict Is Nothing Then Continue For
                Dim relPath As String = ReadStringCaseInsensitive(fileDict, "path")
                If relPath.Length > 0 Then paths.Add(relPath)
                Dim fileSize As Long
                If TryReadLong(fileDict, "sizeBytes", fileSize) AndAlso fileSize > 0L Then
                    summedBytes += fileSize
                End If
            Next
        End If

        Dim matchedBytes As Long? = Nothing
        Dim parsedMatched As Long
        If result.Counts IsNot Nothing AndAlso result.Counts.AllNumbers IsNot Nothing AndAlso
           result.Counts.AllNumbers.TryGetValue("matchedBytes", parsedMatched) Then
            matchedBytes = parsedMatched
        ElseIf filesArr IsNot Nothing Then
            matchedBytes = summedBytes
        End If

        Dim unreadablePaths As New List(Of String)()
        Dim unreadableArr As Object() = Nothing
        If TryReadArray(result.Data, "unreadable", unreadableArr) Then
            For i As Integer = 0 To unreadableArr.Length - 1
                Dim itemDict As IDictionary(Of String, Object) = TryCast(unreadableArr(i), IDictionary(Of String, Object))
                If itemDict IsNot Nothing Then
                    Dim p As String = ReadStringCaseInsensitive(itemDict, "path")
                    unreadablePaths.Add(p)
                Else
                    Dim s As String = TryCast(unreadableArr(i), String)
                    If s IsNot Nothing Then unreadablePaths.Add(s)
                End If
            Next
        End If

        Dim unreadableEntries As Long = ReadCount(result.Counts, "unreadableEntries")
        If CLng(unreadablePaths.Count) > unreadableEntries Then
            unreadableEntries = CLng(unreadablePaths.Count)
        End If

        listResult = New FileEngineListResult With {
            .Root = reportedRoot,
            .RelativePaths = paths.AsReadOnly(),
            .MatchedBytes = matchedBytes,
            .Incomplete = incomplete,
            .Truncated = truncated,
            .UnreadablePaths = unreadablePaths.AsReadOnly(),
            .UnreadableEntries = unreadableEntries,
            .RawResult = result
        }
        Return True
    End Function

    Friend Function TryQueryDrives(
        ByRef drives As IReadOnlyList(Of FileEngineDriveEntry),
        Optional ct As CancellationToken = Nothing,
        Optional exePath As String = Nothing) As Boolean

        drives = Nothing
        ct.ThrowIfCancellationRequested()
        Dim opts As New FileEngineRunOptions With {
            .OperationName = "query drives",
            .Arguments = BuildQueryDrivesArguments(),
            .Isolation = ActiveIsolation,
            .EnsureJsonFlag = True
        }
        Dim callRes As FileEngineClientCallResult = Execute(opts, exePath, ct, isMutatingOperation:=False)
        Dim result As FileEngineExecutionResult = callRes.Result
        If result Is Nothing OrElse result.ShouldFallback OrElse Not result.Succeeded Then
            If result IsNot Nothing AndAlso result.Started Then
                AppFileLogger.WriteLine("FileEngineBridge: " & result.FormatSafeDiagnosticLog())
            End If
            Return False
        End If

        Dim incomplete As Boolean = False
        If TryReadBool(result.Data, "incomplete", incomplete) AndAlso incomplete Then Return False

        Dim drivesArr As Object() = Nothing
        If Not TryReadArray(result.Data, "drives", drivesArr) OrElse drivesArr.Length = 0 Then Return False

        Dim parsed As New List(Of FileEngineDriveEntry)(drivesArr.Length)
        For i As Integer = 0 To drivesArr.Length - 1
            Dim dDict As IDictionary(Of String, Object) = TryCast(drivesArr(i), IDictionary(Of String, Object))
            If dDict Is Nothing Then Continue For
            Dim root As String = ReadStringCaseInsensitive(dDict, "root").Trim()
            If root.Length = 0 Then Continue For
            If root.Length = 2 AndAlso root(1) = ":"c Then
                root &= "\"
            ElseIf root.Length >= 2 AndAlso root(1) = ":"c AndAlso Not root.EndsWith("\", StringComparison.Ordinal) Then
                root &= "\"
            End If
            Dim status As String = ReadStringCaseInsensitive(dDict, "status").Trim()
            Dim totalBytes As Long = 0L
            Dim freeBytes As Long = 0L
            Dim availBytes As Long = 0L
            TryReadLong(dDict, "totalBytes", totalBytes)
            TryReadLong(dDict, "freeBytes", freeBytes)
            If Not TryReadLong(dDict, "availableBytes", availBytes) Then
                availBytes = freeBytes
            End If
            parsed.Add(New FileEngineDriveEntry With {
                .Root = root,
                .DriveTypeRaw = ReadStringCaseInsensitive(dDict, "type").Trim(),
                .Status = status,
                .IsReady = String.Equals(status, "ready", StringComparison.OrdinalIgnoreCase),
                .VolumeName = ReadStringCaseInsensitive(dDict, "volumeName").Trim(),
                .FileSystem = ReadStringCaseInsensitive(dDict, "fileSystem").Trim(),
                .TotalBytes = totalBytes,
                .FreeBytes = freeBytes,
                .AvailableBytes = availBytes
            })
        Next

        If parsed.Count = 0 Then Return False
        drives = parsed.AsReadOnly()
        Return True
    End Function

    Friend Function TryQuerySystem(
        ByRef info As FileEngineSystemInfo,
        Optional ct As CancellationToken = Nothing,
        Optional exePath As String = Nothing) As Boolean

        info = Nothing
        ct.ThrowIfCancellationRequested()
        Dim opts As New FileEngineRunOptions With {
            .OperationName = "query system",
            .Arguments = BuildQuerySystemArguments(),
            .Isolation = ActiveIsolation,
            .EnsureJsonFlag = True
        }
        Dim callRes As FileEngineClientCallResult = Execute(opts, exePath, ct, isMutatingOperation:=False)
        Dim result As FileEngineExecutionResult = callRes.Result
        If result Is Nothing OrElse result.ShouldFallback OrElse Not result.Succeeded OrElse result.Data Is Nothing OrElse result.Data.Count = 0 Then
            If result IsNot Nothing AndAlso result.Started AndAlso Not result.Succeeded Then
                AppFileLogger.WriteLine("FileEngineBridge: " & result.FormatSafeDiagnosticLog())
            End If
            Return False
        End If

        Dim logicalProcessors As Integer = 0
        Dim physicalCores As Integer = 0
        Dim totalPhysicalBytes As Long = 0L
        Dim availablePhysicalBytes As Long = 0L
        TryReadInt32(result.Data, "logicalProcessors", logicalProcessors)
        TryReadInt32(result.Data, "physicalCores", physicalCores)
        TryReadLong(result.Data, "totalPhysicalBytes", totalPhysicalBytes)
        TryReadLong(result.Data, "availablePhysicalBytes", availablePhysicalBytes)

        info = New FileEngineSystemInfo With {
            .Architecture = ReadStringCaseInsensitive(result.Data, "architecture").Trim(),
            .OsVersion = ReadStringCaseInsensitive(result.Data, "osVersion").Trim(),
            .OsCaption = ReadStringCaseInsensitive(result.Data, "osCaption").Trim(),
            .LogicalProcessors = logicalProcessors,
            .PhysicalCores = physicalCores,
            .TotalPhysicalBytes = totalPhysicalBytes,
            .AvailablePhysicalBytes = availablePhysicalBytes
        }
        Return True
    End Function

    Friend Function TryQueryMemory(
        ByRef info As FileEngineMemoryInfo,
        Optional ct As CancellationToken = Nothing,
        Optional exePath As String = Nothing) As Boolean

        info = Nothing
        ct.ThrowIfCancellationRequested()
        Dim opts As New FileEngineRunOptions With {
            .OperationName = "query memory",
            .Arguments = BuildQueryMemoryArguments(),
            .Isolation = ActiveIsolation,
            .EnsureJsonFlag = True
        }
        Dim callRes As FileEngineClientCallResult = Execute(opts, exePath, ct, isMutatingOperation:=False)
        Dim result As FileEngineExecutionResult = callRes.Result
        If result Is Nothing OrElse result.ShouldFallback OrElse Not result.Succeeded Then Return False

        Dim memDict As IDictionary(Of String, Object) = Nothing
        If Not TryReadObject(result.Data, "memory", memDict) OrElse memDict Is Nothing Then Return False

        Dim totalPhysicalBytes As Long = 0L
        Dim availablePhysicalBytes As Long = 0L
        Dim loadPercent As Integer = 0
        TryReadLong(memDict, "totalPhysicalBytes", totalPhysicalBytes)
        TryReadLong(memDict, "availablePhysicalBytes", availablePhysicalBytes)
        TryReadInt32(memDict, "loadPercent", loadPercent)
        If totalPhysicalBytes <= 0L Then Return False

        info = New FileEngineMemoryInfo With {
            .TotalPhysicalBytes = totalPhysicalBytes,
            .AvailablePhysicalBytes = availablePhysicalBytes,
            .LoadPercent = loadPercent
        }
        Return True
    End Function

    Friend Function TryQueryListeningPorts(
        ByRef ports As IReadOnlyList(Of FileEnginePortEntry),
        Optional ct As CancellationToken = Nothing,
        Optional exePath As String = Nothing) As Boolean

        ports = Nothing
        ct.ThrowIfCancellationRequested()
        Dim opts As New FileEngineRunOptions With {
            .OperationName = "query ports",
            .Arguments = BuildQueryPortsArguments(listeningOnly:=True, protocol:="tcp"),
            .Isolation = ActiveIsolation,
            .EnsureJsonFlag = True
        }
        Dim callRes As FileEngineClientCallResult = Execute(opts, exePath, ct, isMutatingOperation:=False)
        Dim result As FileEngineExecutionResult = callRes.Result
        If result Is Nothing OrElse result.ShouldFallback OrElse Not result.Succeeded Then Return False

        Dim portsArr As Object() = Nothing
        If Not TryReadArray(result.Data, "ports", portsArr) Then Return False

        Dim parsed As New List(Of FileEnginePortEntry)(portsArr.Length)
        For i As Integer = 0 To portsArr.Length - 1
            Dim pDict As IDictionary(Of String, Object) = TryCast(portsArr(i), IDictionary(Of String, Object))
            If pDict Is Nothing Then Continue For
            Dim localPort As Integer = 0
            Dim pid As Integer = 0
            TryReadInt32(pDict, "localPort", localPort)
            TryReadInt32(pDict, "pid", pid)
            parsed.Add(New FileEnginePortEntry With {
                .Protocol = ReadStringCaseInsensitive(pDict, "protocol").Trim(),
                .LocalAddress = ReadStringCaseInsensitive(pDict, "localAddress").Trim(),
                .LocalPort = localPort,
                .State = ReadStringCaseInsensitive(pDict, "state").Trim(),
                .Pid = pid,
                .ProcessName = ReadStringCaseInsensitive(pDict, "name").Trim()
            })
        Next
        ports = parsed.AsReadOnly()
        Return True
    End Function

    Friend Function TryQueryServices(
        matchText As String,
        ByRef services As IReadOnlyList(Of FileEngineServiceEntry),
        ByRef refusedCount As Long,
        Optional ct As CancellationToken = Nothing,
        Optional exePath As String = Nothing) As Boolean

        services = Nothing
        refusedCount = 0L
        ct.ThrowIfCancellationRequested()
        Dim opts As New FileEngineRunOptions With {
            .OperationName = "query services",
            .Arguments = BuildQueryServicesArguments(matchText),
            .Isolation = ActiveIsolation,
            .EnsureJsonFlag = True
        }
        Dim callRes As FileEngineClientCallResult = Execute(opts, exePath, ct, isMutatingOperation:=False)
        Dim result As FileEngineExecutionResult = callRes.Result
        If result Is Nothing OrElse result.ShouldFallback OrElse Not result.Succeeded Then Return False

        Dim svcArr As Object() = Nothing
        If Not TryReadArray(result.Data, "services", svcArr) Then Return False

        refusedCount = ReadCount(result.Counts, "refused")

        Dim parsed As New List(Of FileEngineServiceEntry)(svcArr.Length)
        For i As Integer = 0 To svcArr.Length - 1
            Dim sDict As IDictionary(Of String, Object) = TryCast(svcArr(i), IDictionary(Of String, Object))
            If sDict Is Nothing Then Continue For
            Dim pid As Integer = 0
            TryReadInt32(sDict, "pid", pid)
            parsed.Add(New FileEngineServiceEntry With {
                .Name = ReadStringCaseInsensitive(sDict, "name").Trim(),
                .DisplayName = ReadStringCaseInsensitive(sDict, "displayName").Trim(),
                .State = ReadStringCaseInsensitive(sDict, "state").Trim(),
                .Startup = ReadStringCaseInsensitive(sDict, "startup").Trim(),
                .Pid = pid,
                .Account = ReadStringCaseInsensitive(sDict, "account").Trim(),
                .Executable = ReadStringCaseInsensitive(sDict, "executable").Trim()
            })
        Next
        services = parsed.AsReadOnly()
        Return True
    End Function

    ' ------------------------------------------- archive & fdsec operations (FMSWIN-1313) ----

    Friend Function TryListArchive(
        archivePath As String,
        ct As CancellationToken,
        ByRef listResult As FileEngineArchiveListResult,
        Optional exePath As String = Nothing) As Boolean

        listResult = Nothing
        ct.ThrowIfCancellationRequested()
        If String.IsNullOrWhiteSpace(archivePath) Then Return False

        Dim opts As New FileEngineRunOptions With {
            .OperationName = "archive list",
            .Arguments = BuildArchiveListArguments(archivePath),
            .Isolation = ActiveIsolation,
            .EnsureJsonFlag = True
        }
        Dim callRes As FileEngineClientCallResult = Execute(opts, exePath, ct, isMutatingOperation:=False)
        Dim result As FileEngineExecutionResult = callRes.Result
        If result Is Nothing OrElse result.ShouldFallback Then
            If result IsNot Nothing AndAlso result.Started Then
                AppFileLogger.WriteLine("FileEngineBridge: " & result.FormatSafeDiagnosticLog())
            End If
            Return False
        End If

        If Not result.Succeeded Then
            AppFileLogger.WriteLine("FileEngineBridge: " & result.FormatSafeDiagnosticLog())
            listResult = New FileEngineArchiveListResult With {
                .ArchivePath = archivePath,
                .Entries = Array.Empty(Of FileEngineArchiveEntry)(),
                .RawResult = result
            }
            Return True
        End If

        Dim entries As New List(Of FileEngineArchiveEntry)()
        Dim entryArr As Object() = Nothing
        If TryReadArray(result.Data, "entries", entryArr) Then
            For i As Integer = 0 To entryArr.Length - 1
                Dim eDict As IDictionary(Of String, Object) = TryCast(entryArr(i), IDictionary(Of String, Object))
                If eDict Is Nothing Then Continue For
                Dim entryPath As String = ReadStringCaseInsensitive(eDict, "path")
                If entryPath.Length = 0 Then Continue For
                Dim isDir As Boolean = False
                TryReadBool(eDict, "dir", isDir)
                Dim uncompressedSize As Long = 0L
                Dim compressedSize As Long = 0L
                TryReadLong(eDict, "uncompressedSize", uncompressedSize)
                TryReadLong(eDict, "compressedSize", compressedSize)
                Dim crc32 As Long = 0L
                TryReadCrc32(eDict, "crc32", crc32)
                entries.Add(New FileEngineArchiveEntry With {
                    .Path = entryPath,
                    .IsDirectory = isDir,
                    .UncompressedSize = uncompressedSize,
                    .CompressedSize = compressedSize,
                    .Crc32 = crc32
                })
            Next
        End If

        listResult = New FileEngineArchiveListResult With {
            .ArchivePath = ReadStringCaseInsensitive(result.Data, "archive"),
            .Entries = entries.AsReadOnly(),
            .RawResult = result
        }
        Return True
    End Function

    Friend Function TryTestArchive(
        archivePath As String,
        ct As CancellationToken,
        ByRef testResult As FileEngineArchiveTestResult,
        Optional exePath As String = Nothing) As Boolean

        testResult = Nothing
        ct.ThrowIfCancellationRequested()
        If String.IsNullOrWhiteSpace(archivePath) Then Return False

        Dim opts As New FileEngineRunOptions With {
            .OperationName = "archive test",
            .Arguments = BuildArchiveTestArguments(archivePath),
            .Isolation = ActiveIsolation,
            .EnsureJsonFlag = True
        }
        Dim callRes As FileEngineClientCallResult = Execute(opts, exePath, ct, isMutatingOperation:=False)
        Dim result As FileEngineExecutionResult = callRes.Result
        If result Is Nothing OrElse result.ShouldFallback Then
            If result IsNot Nothing AndAlso result.Started Then
                AppFileLogger.WriteLine("FileEngineBridge: " & result.FormatSafeDiagnosticLog())
            End If
            Return False
        End If

        Dim entryCount As Long = ReadCount(result.Counts, "entryCount")
        Dim testedEntries As Long = ReadCount(result.Counts, "testedEntries")
        Dim brokenEntries As Long = ReadCount(result.Counts, "brokenEntries")
        Dim unreadableEntries As Long = ReadCount(result.Counts, "unreadableEntries")
        Dim passed As Boolean = result.Succeeded AndAlso brokenEntries = 0L AndAlso unreadableEntries = 0L
        If Not passed Then
            AppFileLogger.WriteLine("FileEngineBridge: " & result.FormatSafeDiagnosticLog())
        End If

        testResult = New FileEngineArchiveTestResult With {
            .Passed = passed,
            .EntryCount = entryCount,
            .TestedEntries = testedEntries,
            .BrokenEntries = brokenEntries,
            .UnreadableEntries = unreadableEntries,
            .RawResult = result
        }
        Return True
    End Function

    Friend Function TryExtractArchiveEntry(
        archivePath As String,
        entryPath As String,
        outputFilePath As String,
        ct As CancellationToken,
        ByRef extractResult As FileEngineArchiveExtractResult,
        Optional replace As Boolean = False,
        Optional exePath As String = Nothing) As Boolean

        extractResult = Nothing
        ct.ThrowIfCancellationRequested()
        If String.IsNullOrWhiteSpace(archivePath) OrElse String.IsNullOrWhiteSpace(entryPath) OrElse String.IsNullOrWhiteSpace(outputFilePath) Then
            Return False
        End If

        Dim opts As New FileEngineRunOptions With {
            .OperationName = "archive extract",
            .RequiredOptions = New String() {"--entry", "--out"},
            .Arguments = BuildArchiveExtractEntryArguments(archivePath, entryPath, outputFilePath, replace),
            .Isolation = ActiveIsolation,
            .EnsureJsonFlag = True
        }
        Dim callRes As FileEngineClientCallResult = Execute(opts, exePath, ct, isMutatingOperation:=True)
        Dim result As FileEngineExecutionResult = callRes.Result
        If result Is Nothing OrElse result.ShouldFallback Then
            If result IsNot Nothing AndAlso result.Started Then
                AppFileLogger.WriteLine("FileEngineBridge: " & result.FormatSafeDiagnosticLog())
            End If
            Return False
        End If

        If Not result.Succeeded Then
            AppFileLogger.WriteLine("FileEngineBridge: " & result.FormatSafeDiagnosticLog())
        End If

        extractResult = New FileEngineArchiveExtractResult With {
            .Succeeded = result.Succeeded,
            .WrittenFiles = If(result.Succeeded, 1L, 0L),
            .RefusedEntries = ReadCount(result.Counts, "refusedEntries"),
            .BrokenEntries = ReadCount(result.Counts, "brokenEntries"),
            .Bytes = ReadCount(result.Counts, "size", "bytes"),
            .RawResult = result
        }
        Return True
    End Function

    Friend Function TryExtractArchiveToDirectory(
        archivePath As String,
        outputDir As String,
        maxFiles As Integer,
        maxBytes As Long,
        ct As CancellationToken,
        ByRef extractResult As FileEngineArchiveExtractResult,
        Optional replace As Boolean = False,
        Optional exePath As String = Nothing) As Boolean

        extractResult = Nothing
        ct.ThrowIfCancellationRequested()
        If String.IsNullOrWhiteSpace(archivePath) OrElse String.IsNullOrWhiteSpace(outputDir) Then
            Return False
        End If

        Dim opts As New FileEngineRunOptions With {
            .OperationName = "archive extract",
            .RequiredOptions = New String() {"to", "--max-files", "--max-bytes", "--permanent"},
            .Arguments = BuildArchiveExtractDirectoryArguments(archivePath, outputDir, maxFiles, maxBytes, replace),
            .Isolation = ActiveIsolation,
            .EnsureJsonFlag = True
        }
        Dim callRes As FileEngineClientCallResult = Execute(opts, exePath, ct, isMutatingOperation:=True)
        Dim result As FileEngineExecutionResult = callRes.Result
        If result Is Nothing OrElse result.ShouldFallback Then
            If result IsNot Nothing AndAlso result.Started Then
                AppFileLogger.WriteLine("FileEngineBridge: " & result.FormatSafeDiagnosticLog())
            End If
            Return False
        End If

        If Not result.Succeeded Then
            AppFileLogger.WriteLine("FileEngineBridge: " & result.FormatSafeDiagnosticLog())
        End If

        extractResult = New FileEngineArchiveExtractResult With {
            .Succeeded = result.Succeeded,
            .WrittenFiles = ReadCount(result.Counts, "writtenFiles"),
            .RefusedEntries = ReadCount(result.Counts, "refusedEntries"),
            .BrokenEntries = ReadCount(result.Counts, "brokenEntries"),
            .Bytes = ReadCount(result.Counts, "bytes"),
            .RawResult = result
        }
        Return True
    End Function

    ''' <summary>
    ''' Verifies a <c>.fd-sec</c> container through Tier A <c>fdsec verify &lt;path&gt; pe:FMS_FDSEC_VERIFY_CRED</c>.
    ''' The credential is passed strictly in the child process environment (never CLI args, never host env).
    ''' Empty or NUL-containing credentials fall back immediately because Windows env vars drop empty values and reject NUL.
    ''' <c>SuppressHistory</c> is turned off on this call to avoid FileDO 1.1 rejecting trailing <c>nohist</c> while keeping <c>FILEDO_STATE_DIR</c> isolated.
    ''' </summary>
    Friend Function TryVerifyFdSecContainer(
        containerPath As String,
        credentialUtf8 As Byte(),
        ct As CancellationToken,
        ByRef verifyResult As FileEngineFdSecVerifyResult,
        Optional exePath As String = Nothing) As Boolean

        verifyResult = New FileEngineFdSecVerifyResult With {.Outcome = FileEngineFdSecVerifyOutcome.FallbackRequired}
        ct.ThrowIfCancellationRequested()

        If String.IsNullOrWhiteSpace(containerPath) Then Return False
        If credentialUtf8 Is Nothing OrElse credentialUtf8.Length = 0 Then Return False
        If Array.IndexOf(credentialUtf8, CByte(0)) >= 0 Then Return False

        Dim activeIso As FileEngineIsolationOptions = ActiveIsolation
        Dim verifyIsolation As New FileEngineIsolationOptions With {
            .ProductName = activeIso.ProductName,
            .StateDirectory = activeIso.StateDirectory,
            .UseIsolatedStateForVd = activeIso.UseIsolatedStateForVd,
            .UseSharedState = activeIso.UseSharedState,
            .SuppressHistory = False
        }

        Dim credText As String = Encoding.UTF8.GetString(credentialUtf8)
        Dim extraEnv As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase) From {
            {FdSecVerifyEnvVar, credText}
        }
        Dim opts As New FileEngineRunOptions With {
            .OperationName = "fdsec verify",
            .RequiredOptions = New String() {"pe:"},
            .Arguments = BuildFdSecVerifyArguments(containerPath, FdSecVerifyEnvVar),
            .Isolation = verifyIsolation,
            .ExtraEnvironment = extraEnv,
            .EnsureJsonFlag = True
        }

        Dim callRes As FileEngineClientCallResult = ExecuteTierAOnly(opts, exePath, ct)
        Dim result As FileEngineExecutionResult = callRes.Result
        If result Is Nothing OrElse result.ShouldFallback Then
            If result IsNot Nothing AndAlso result.Started Then
                AppFileLogger.WriteLine("FileEngineBridge: " & result.FormatSafeDiagnosticLog())
            End If
            verifyResult = New FileEngineFdSecVerifyResult With {
                .Outcome = FileEngineFdSecVerifyOutcome.FallbackRequired,
                .RawResult = result
            }
            Return False
        End If

        Dim outcome As FileEngineFdSecVerifyOutcome
        If result.Succeeded Then
            outcome = FileEngineFdSecVerifyOutcome.Verified
        ElseIf result.OutcomeKind = FileEngineOutcomeKind.Stopped OrElse result.ProcessExitCode = 16 Then
            outcome = FileEngineFdSecVerifyOutcome.Stopped
        ElseIf result.ProcessExitCode = 20 OrElse String.Equals(result.Reason, "credential-or-tamper", StringComparison.OrdinalIgnoreCase) Then
            outcome = FileEngineFdSecVerifyOutcome.CredentialOrTamper
        ElseIf result.ProcessExitCode = 21 OrElse String.Equals(result.Reason, "damaged", StringComparison.OrdinalIgnoreCase) Then
            outcome = FileEngineFdSecVerifyOutcome.Damaged
        ElseIf result.ProcessExitCode = 22 OrElse String.Equals(result.Reason, "unsupported", StringComparison.OrdinalIgnoreCase) Then
            outcome = FileEngineFdSecVerifyOutcome.Unsupported
        Else
            outcome = FileEngineFdSecVerifyOutcome.IoError
        End If

        If outcome <> FileEngineFdSecVerifyOutcome.Verified Then
            AppFileLogger.WriteLine("FileEngineBridge: " & result.FormatSafeDiagnosticLog())
        End If

        verifyResult = New FileEngineFdSecVerifyResult With {
            .Outcome = outcome,
            .RawResult = result
        }
        Return True
    End Function

    ' ------------------------------------------------------------- typed JSON helpers ----

    Private Function TryReadCrc32(dict As IDictionary(Of String, Object), key As String, ByRef value As Long) As Boolean
        value = 0L
        Dim raw As Object = Nothing
        If Not TryGetValueCaseInsensitive(dict, key, raw) OrElse raw Is Nothing Then Return False
        Dim hex As String = TryCast(raw, String)
        If hex IsNot Nothing Then
            Dim trimmed As String = hex.Trim()
            If trimmed.StartsWith("0x", StringComparison.OrdinalIgnoreCase) Then
                trimmed = trimmed.Substring(2)
            End If
            Dim parsed As UInteger
            If UInteger.TryParse(trimmed, NumberStyles.HexNumber, CultureInfo.InvariantCulture, parsed) Then
                value = CLng(parsed)
                Return True
            End If
            Return False
        End If
        Dim asLong As Long
        If TryConvertToLong(raw, asLong) Then
            value = asLong And &HFFFFFFFFL
            Return True
        End If
        Return False
    End Function

    Private Function TryReadBool(dict As IDictionary(Of String, Object), key As String, ByRef value As Boolean) As Boolean
        value = False
        Dim raw As Object = Nothing
        If Not TryGetValueCaseInsensitive(dict, key, raw) OrElse raw Is Nothing Then Return False
        If TypeOf raw Is Boolean Then
            value = DirectCast(raw, Boolean)
            Return True
        End If
        Return False
    End Function

    Private Function TryGetValueCaseInsensitive(dict As IReadOnlyDictionary(Of String, Object), key As String, ByRef value As Object) As Boolean
        value = Nothing
        If dict Is Nothing OrElse String.IsNullOrEmpty(key) Then Return False
        If dict.TryGetValue(key, value) Then Return True
        For Each kv As KeyValuePair(Of String, Object) In dict
            If String.Equals(kv.Key, key, StringComparison.OrdinalIgnoreCase) Then
                value = kv.Value
                Return True
            End If
        Next
        Return False
    End Function

    Private Function TryGetValueCaseInsensitive(dict As IDictionary(Of String, Object), key As String, ByRef value As Object) As Boolean
        value = Nothing
        If dict Is Nothing OrElse String.IsNullOrEmpty(key) Then Return False
        If dict.TryGetValue(key, value) Then Return True
        For Each kv As KeyValuePair(Of String, Object) In dict
            If String.Equals(kv.Key, key, StringComparison.OrdinalIgnoreCase) Then
                value = kv.Value
                Return True
            End If
        Next
        Return False
    End Function

    Private Function TryReadObject(dict As IReadOnlyDictionary(Of String, Object), key As String, ByRef obj As IDictionary(Of String, Object)) As Boolean
        obj = Nothing
        Dim raw As Object = Nothing
        If Not TryGetValueCaseInsensitive(dict, key, raw) OrElse raw Is Nothing Then Return False
        obj = TryCast(raw, IDictionary(Of String, Object))
        Return obj IsNot Nothing
    End Function

    Private Function TryReadArray(dict As IReadOnlyDictionary(Of String, Object), key As String, ByRef arr As Object()) As Boolean
        arr = Nothing
        Dim raw As Object = Nothing
        If Not TryGetValueCaseInsensitive(dict, key, raw) OrElse raw Is Nothing Then Return False
        Dim direct As Object() = TryCast(raw, Object())
        If direct IsNot Nothing Then
            arr = direct
            Return True
        End If
        Dim listObj As IList(Of Object) = TryCast(raw, IList(Of Object))
        If listObj IsNot Nothing Then
            Dim copy(listObj.Count - 1) As Object
            listObj.CopyTo(copy, 0)
            arr = copy
            Return True
        End If
        Return False
    End Function

    Private Function TryReadBool(dict As IReadOnlyDictionary(Of String, Object), key As String, ByRef value As Boolean) As Boolean
        value = False
        Dim raw As Object = Nothing
        If Not TryGetValueCaseInsensitive(dict, key, raw) OrElse raw Is Nothing Then Return False
        If TypeOf raw Is Boolean Then
            value = DirectCast(raw, Boolean)
            Return True
        End If
        Return False
    End Function

    Private Function TryReadLong(dict As IDictionary(Of String, Object), key As String, ByRef value As Long) As Boolean
        value = 0L
        Dim raw As Object = Nothing
        If Not TryGetValueCaseInsensitive(dict, key, raw) OrElse raw Is Nothing Then Return False
        Return TryConvertToLong(raw, value)
    End Function

    Private Function TryReadLong(dict As IReadOnlyDictionary(Of String, Object), key As String, ByRef value As Long) As Boolean
        value = 0L
        Dim raw As Object = Nothing
        If Not TryGetValueCaseInsensitive(dict, key, raw) OrElse raw Is Nothing Then Return False
        Return TryConvertToLong(raw, value)
    End Function

    Private Function TryReadInt32(dict As IDictionary(Of String, Object), key As String, ByRef value As Integer) As Boolean
        value = 0
        Dim asLong As Long
        If Not TryReadLong(dict, key, asLong) Then Return False
        If asLong < Integer.MinValue OrElse asLong > Integer.MaxValue Then Return False
        value = CInt(asLong)
        Return True
    End Function

    Private Function TryReadInt32(dict As IReadOnlyDictionary(Of String, Object), key As String, ByRef value As Integer) As Boolean
        value = 0
        Dim asLong As Long
        If Not TryReadLong(dict, key, asLong) Then Return False
        If asLong < Integer.MinValue OrElse asLong > Integer.MaxValue Then Return False
        value = CInt(asLong)
        Return True
    End Function

    Private Function TryConvertToLong(raw As Object, ByRef value As Long) As Boolean
        value = 0L
        If TypeOf raw Is Long Then
            value = DirectCast(raw, Long)
            Return True
        End If
        If TypeOf raw Is Integer Then
            value = CLng(DirectCast(raw, Integer))
            Return True
        End If
        If TypeOf raw Is Short Then
            value = CLng(DirectCast(raw, Short))
            Return True
        End If
        If TypeOf raw Is Byte Then
            value = CLng(DirectCast(raw, Byte))
            Return True
        End If
        If TypeOf raw Is SByte Then
            value = CLng(DirectCast(raw, SByte))
            Return True
        End If
        If TypeOf raw Is UShort Then
            value = CLng(DirectCast(raw, UShort))
            Return True
        End If
        If TypeOf raw Is UInteger Then
            value = CLng(DirectCast(raw, UInteger))
            Return True
        End If
        If TypeOf raw Is ULong Then
            Dim ul As ULong = DirectCast(raw, ULong)
            If ul > CULng(Long.MaxValue) Then Return False
            value = CLng(ul)
            Return True
        End If
        If TypeOf raw Is Double Then
            Dim d As Double = DirectCast(raw, Double)
            If Double.IsNaN(d) OrElse Double.IsInfinity(d) Then Return False
            If d < CDbl(Long.MinValue) OrElse d > CDbl(Long.MaxValue) OrElse Math.Truncate(d) <> d Then Return False
            value = CLng(d)
            Return True
        End If
        Return False
    End Function

    Private Function ReadStringCaseInsensitive(dict As IDictionary(Of String, Object), key As String) As String
        Dim raw As Object = Nothing
        If Not TryGetValueCaseInsensitive(dict, key, raw) OrElse raw Is Nothing Then Return ""
        Dim text As String = TryCast(raw, String)
        If text IsNot Nothing Then Return text
        Return ""
    End Function

    Private Function ReadStringCaseInsensitive(dict As IReadOnlyDictionary(Of String, Object), key As String) As String
        Dim raw As Object = Nothing
        If Not TryGetValueCaseInsensitive(dict, key, raw) OrElse raw Is Nothing Then Return ""
        Dim text As String = TryCast(raw, String)
        If text IsNot Nothing Then Return text
        Return ""
    End Function

    Private Function ReadStringValue(data As IReadOnlyDictionary(Of String, Object), key As String) As String
        If data Is Nothing OrElse String.IsNullOrEmpty(key) Then Return ""
        Dim raw As Object = Nothing
        If data.TryGetValue(key, raw) AndAlso raw IsNot Nothing Then
            Dim text As String = TryCast(raw, String)
            If text IsNot Nothing Then Return text
        End If
        Return ""
    End Function

End Module
#End If
