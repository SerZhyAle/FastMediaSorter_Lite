Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Globalization
Imports System.IO
Imports System.Linq
Imports System.Text.Json
Imports System.Text.RegularExpressions
Imports System.Threading
Imports System.Windows.Forms
Imports Sza.FileEngineKit

' Scheduled fill of free space (ticket L0299): FileDO's `fill <MB> del` driven unattended.
'
' OWNERSHIP IS BY CONSTRUCTION (Q299-4, section 4.0a of the specification). FileDO names its files with a run id it
' never publishes, so nothing it writes tells the caller which FILL_*.tmp files are this run's. Each run therefore makes
' its own work folder under the chosen place, writes an owner marker into it BEFORE FileDO starts, and points FileDO at
' that folder. Recovery looks only inside folders whose marker names this operation and removes only FileDO's exact file
' shapes there; anything else is left alone and stops the operation as a wall. FileDO's target-wide `clean` is never run.
'
' THE VERDICT is CLI-EVENT-STREAM 0.13's: the `result` event, cross-checked with the exit code (rules 10 and 11), the stop
' file this run created being authoritative unless the result says Failed (rule 15).

''' <summary>Finds FileDO's command-line program via <see cref="FileEngineDiscovery"/> (WINDOWS-FILE-ENGINE v0.1 rule 4,
''' SIBLING-INVOCATION 0.6 rules 1-2 and 7): disable switch, override, shared installed copies skipping
''' <c>filedo.carried</c>, private carried copy with <c>filedo.carried</c>, respecting <see cref="IScheduledKitFileDoOrder"/>
''' and service mode (<see cref="FindForService"/>). Only folders come from outside; the file name is ours.</summary>
Friend Module FileDoLocator

    Friend Const CliExe As String = "filedo.exe"
    Friend Const OverrideVariable As String = "FMS_FILEDO_EXE"
    ''' <summary>The folder beside the host's exe a bundled FileDO ships in (the Share Manager's "filedo").</summary>
    Friend Const BundleFolder As String = "filedo"

    Private ReadOnly _syncLock As New Object()
    Private _manifestCache As New FileEngineManifestCache()
    Private _discoveryEnvOverride As IFileEngineDiscoveryEnvironment
    Private _tierATransportOverride As IFileEngineProcessTransport
    Private _isolationOverride As FileEngineIsolationOptions
    Private _serviceExeLookupOverride As Func(Of String)

    ''' <summary>Replaces discovery, transport, isolation, and service lookup seams for unit tests.</summary>
    Friend Sub ConfigureForTests(
        Optional discoveryEnvironment As IFileEngineDiscoveryEnvironment = Nothing,
        Optional tierATransport As IFileEngineProcessTransport = Nothing,
        Optional isolation As FileEngineIsolationOptions = Nothing,
        Optional serviceExeLookup As Func(Of String) = Nothing)

        SyncLock _syncLock
            _discoveryEnvOverride = discoveryEnvironment
            _tierATransportOverride = tierATransport
            _isolationOverride = isolation
            _serviceExeLookupOverride = serviceExeLookup
            _manifestCache = New FileEngineManifestCache()
        End SyncLock
        FileDoBackupProbe.ResetForTests()
    End Sub

    ''' <summary>Restores default runtime discovery, transport, isolation, and manifest cache.</summary>
    Friend Sub ResetForTests()
        ConfigureForTests()
    End Sub

    Private Function CurrentBaseDiscoveryEnv() As IFileEngineDiscoveryEnvironment
        SyncLock _syncLock
            Return If(_discoveryEnvOverride, New DefaultFileEngineDiscoveryEnvironment())
        End SyncLock
    End Function

    Private Function CurrentDiscoveryEnv() As IFileEngineDiscoveryEnvironment
        SyncLock _syncLock
            If _discoveryEnvOverride IsNot Nothing Then
                Return New ScheduledDiscoveryEnvironment(_discoveryEnvOverride, isOverride:=True)
            End If
        End SyncLock
        Return New ScheduledDiscoveryEnvironment(New DefaultFileEngineDiscoveryEnvironment(), isOverride:=False)
    End Function

    Private Function CurrentManifestCache() As FileEngineManifestCache
        SyncLock _syncLock
            Return _manifestCache
        End SyncLock
    End Function

    Private Function CurrentServiceExe() As String
        Dim lookup As Func(Of String)
        SyncLock _syncLock
            lookup = _serviceExeLookupOverride
        End SyncLock
        If lookup IsNot Nothing Then Return If(lookup.Invoke(), "")
        Return ScheduledRegistry.InstalledExe("SerZhyAle.FileDO")
    End Function

    Private Function IsDisabledByEnv(env As IFileEngineDiscoveryEnvironment) As Boolean
        Dim raw As String = If(env.GetEnvironmentVariable(FileEngineBridge.DisableEnvVar), "").Trim()
        Return String.Equals(raw, "1", StringComparison.Ordinal) OrElse
               String.Equals(raw, "true", StringComparison.OrdinalIgnoreCase)
    End Function

    Private Function HasCarriedMarker(env As IFileEngineDiscoveryEnvironment, exePath As String) As Boolean
        Dim dir As String = ""
        Try
            dir = Path.GetDirectoryName(exePath)
        Catch ex As ArgumentException
            Return False
        End Try
        If String.IsNullOrEmpty(dir) Then Return False
        Dim marker As String = Path.Combine(dir, "filedo.carried")
        Return env.FileExists(marker)
    End Function

    Private Function NormalizePathSafe(rawPath As String) As String
        Return FileEngineBridge.NormalizeAbsolutePath(rawPath)
    End Function

    Private Function ResolveFinalSafe(env As IFileEngineDiscoveryEnvironment, rawPath As String) As String
        Dim normalized As String = NormalizePathSafe(rawPath)
        If normalized.Length = 0 Then Return ""
        Dim resolved As String = NormalizePathSafe(env.ResolveFinalPath(normalized))
        Return If(resolved.Length > 0, resolved, normalized)
    End Function

    ''' <summary>Discovery environment wrapper that merges Session 0 install records and host search places
    ''' during real runtime, while passing through injected test environments hermetically.</summary>
    Private NotInheritable Class ScheduledDiscoveryEnvironment
        Implements IFileEngineDiscoveryEnvironment

        Private ReadOnly _inner As IFileEngineDiscoveryEnvironment
        Private ReadOnly _isOverride As Boolean

        Friend Sub New(inner As IFileEngineDiscoveryEnvironment, isOverride As Boolean)
            _inner = inner
            _isOverride = isOverride
        End Sub

        Public Function GetEnvironmentVariable(name As String) As String Implements IFileEngineDiscoveryEnvironment.GetEnvironmentVariable
            Return _inner.GetEnvironmentVariable(name)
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
            Dim baseRecords As IReadOnlyList(Of FileEngineInstallRecord) = _inner.ReadInstallRecords()
            If _isOverride Then Return baseRecords

            Dim merged As New List(Of FileEngineInstallRecord)()
            Dim seen As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
            If baseRecords IsNot Nothing Then
                For Each rec As FileEngineInstallRecord In baseRecords
                    If rec Is Nothing Then Continue For
                    Dim norm As String = NormalizePathSafe(rec.Exe)
                    If norm.Length > 0 AndAlso seen.Add(norm) Then merged.Add(rec)
                Next
            End If

            Dim registeredExe As String = NormalizePathSafe(ScheduledRegistry.InstalledExe("SerZhyAle.FileDO"))
            If registeredExe.Length > 0 AndAlso
               String.Equals(Path.GetFileName(registeredExe), CliExe, StringComparison.OrdinalIgnoreCase) AndAlso
               seen.Add(registeredExe) Then
                merged.Add(New FileEngineInstallRecord With {
                    .ProductId = "SerZhyAle.FileDO",
                    .Exe = registeredExe
                })
            End If
            Return merged.AsReadOnly()
        End Function

        Public Function ReadRegisteredApplicationCommand(exeName As String) As String Implements IFileEngineDiscoveryEnvironment.ReadRegisteredApplicationCommand
            Return _inner.ReadRegisteredApplicationCommand(exeName)
        End Function

        Public Function GetPathDirectories() As IReadOnlyList(Of String) Implements IFileEngineDiscoveryEnvironment.GetPathDirectories
            Dim baseDirs As IReadOnlyList(Of String) = _inner.GetPathDirectories()
            If _isOverride Then Return baseDirs

            Dim merged As New List(Of String)()
            Dim seen As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
            For Each dir As String In ScheduledKitHost.Current.FileDoSearchPlaces()
                Dim norm As String = NormalizePathSafe(dir)
                If norm.Length > 0 AndAlso seen.Add(norm) Then merged.Add(norm)
            Next
            If baseDirs IsNot Nothing Then
                For Each dir As String In baseDirs
                    Dim norm As String = NormalizePathSafe(dir)
                    If norm.Length > 0 AndAlso seen.Add(norm) Then merged.Add(norm)
                Next
            End If
            Return merged.AsReadOnly()
        End Function

        Public Function GetRealApplicationDirectory() As String Implements IFileEngineDiscoveryEnvironment.GetRealApplicationDirectory
            Dim baseDir As String = _inner.GetRealApplicationDirectory()
            If _isOverride Then Return baseDir
#If DEBUG Then
            Dim normBase As String = NormalizePathSafe(baseDir)
            Dim bundled As String = If(normBase.Length > 0, Path.Combine(normBase, BundleFolder, CliExe), "")
            If bundled.Length = 0 OrElse Not _inner.FileExists(bundled) Then
                ' Development tree: <repo>\payload\filedo\filedo.exe near an ancestor of the build output.
                Dim cursor As String = normBase
                For level As Integer = 0 To 6
                    If String.IsNullOrEmpty(cursor) Then Exit For
                    Dim payloadDir As String = Path.Combine(cursor, "payload")
                    If _inner.FileExists(Path.Combine(payloadDir, BundleFolder, CliExe)) Then
                        Return payloadDir
                    End If
                    cursor = Path.GetDirectoryName(cursor)
                Next
            End If
#End If
            Return baseDir
        End Function

        Public Function ProbeManifest(exePath As String, timeoutMs As Integer) As FileEngineProbeOutput Implements IFileEngineDiscoveryEnvironment.ProbeManifest
            Return _inner.ProbeManifest(exePath, timeoutMs)
        End Function
    End Class

    ''' <summary>Restricts <see cref="FileEngineDiscovery"/> to the single registered service FileDO copy
    ''' while still skipping <c>filedo.carried</c> copies and validating the manifest.</summary>
    Private NotInheritable Class ServiceOnlyDiscoveryEnvironment
        Implements IFileEngineDiscoveryEnvironment

        Private ReadOnly _inner As IFileEngineDiscoveryEnvironment
        Private ReadOnly _serviceExe As String

        Friend Sub New(inner As IFileEngineDiscoveryEnvironment, serviceExe As String)
            _inner = inner
            _serviceExe = NormalizePathSafe(serviceExe)
        End Sub

        Public Function GetEnvironmentVariable(name As String) As String Implements IFileEngineDiscoveryEnvironment.GetEnvironmentVariable
            If String.Equals(name, FileEngineBridge.DisableEnvVar, StringComparison.OrdinalIgnoreCase) Then
                Return _inner.GetEnvironmentVariable(name)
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
            If _serviceExe.Length = 0 OrElse
               Not String.Equals(Path.GetFileName(_serviceExe), CliExe, StringComparison.OrdinalIgnoreCase) Then
                Return Array.Empty(Of FileEngineInstallRecord)()
            End If
            Return New FileEngineInstallRecord() {
                New FileEngineInstallRecord With {
                    .ProductId = "SerZhyAle.FileDO",
                    .Exe = _serviceExe
                }
            }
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

    ''' <summary>Yields every distinct existing absolute <c>filedo.exe</c> path in candidate order, skipping blank,
    ''' relative, or malformed entries. Lazy so <see cref="Locate"/> stops at the first existing candidate.</summary>
    Friend Iterator Function Enumerate(candidateDirs As IEnumerable(Of String), exists As Func(Of String, Boolean)) As IEnumerable(Of String)
        If candidateDirs Is Nothing OrElse exists Is Nothing Then Return
        Dim seen As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        For Each dir As String In candidateDirs
            If String.IsNullOrWhiteSpace(dir) Then Continue For
            Dim folder As String = dir.Trim().Trim(""""c)
            ' FMSWIN-0960 / SIBLING-INVOCATION rule 2: only an absolute path is ever started; a relative entry is skipped.
            If Not System.IO.Path.IsPathFullyQualified(folder) Then Continue For
            Dim path As String
            Try
                path = System.IO.Path.Combine(folder, CliExe)
            Catch ex As ArgumentException
                Continue For ' a malformed candidate is skipped; the next one still counts
            End Try
            Dim key As String = path
            Try
                key = System.IO.Path.GetFullPath(path)
            Catch ex As Exception When TypeOf ex Is ArgumentException OrElse TypeOf ex Is NotSupportedException OrElse TypeOf ex Is PathTooLongException
            End Try
            If Not seen.Add(key) Then Continue For
            If exists(path) Then Yield path
        Next
    End Function

    ''' <summary>The full path, or "" when no candidate exists. <paramref name="exists"/> is injected so the order is testable.</summary>
    Friend Function Locate(candidateDirs As IEnumerable(Of String), exists As Func(Of String, Boolean)) As String
        Return If(Enumerate(candidateDirs, exists).FirstOrDefault(), "")
    End Function

    ''' <summary>Resolves <c>filedo.exe</c> via <see cref="FileEngineDiscovery"/> with optional operation/option requirements.</summary>
    Friend Function Resolve(Optional requiredOperation As String = "",
                            Optional requiredOptions As IReadOnlyList(Of String) = Nothing) As FileEngineDiscoveryResult
        Dim env As IFileEngineDiscoveryEnvironment = CurrentDiscoveryEnv()
        Dim discovery As New FileEngineDiscovery(env, CurrentManifestCache())
        Dim opts As New FileEngineDiscoveryOptions With {
            .AppEnvPrefix = FileEngineBridge.AppEnvPrefix,
            .MinCliVersion = "1.0",
            .RequiredOperation = If(requiredOperation, ""),
            .RequiredOptions = requiredOptions
        }
        Return discovery.Resolve(opts)
    End Function

    Friend Function Find() As String
        If ScheduledServiceRuntime.IsServiceProcess Then Return FindForService()
        Dim env As IFileEngineDiscoveryEnvironment = CurrentDiscoveryEnv()
        If IsDisabledByEnv(env) Then Return ""
        ' FMSWIN-0960: a host that owns the order gets exactly its order.
        Dim ordered As IScheduledKitFileDoOrder = TryCast(ScheduledKitHost.Current, IScheduledKitFileDoOrder)
        If ordered IsNot Nothing Then
            Return Locate(ordered.FileDoSearchOrder(), AddressOf File.Exists)
        End If
        Dim res As FileEngineDiscoveryResult = Resolve()
        Return If(res.Resolved, res.ExePath, "")
    End Function

    ''' <summary>Every existing <c>filedo.exe</c> candidate in hybrid resolution order (FMSWIN-1134, FMSWIN-1311),
    ''' so a capability-aware caller can fall past a stale copy to a newer installed FileDO while still honouring
    ''' <see cref="IScheduledKitFileDoOrder"/> when the host supplies one.</summary>
    Friend Iterator Function FindAll() As IEnumerable(Of String)
        If ScheduledServiceRuntime.IsServiceProcess Then
            Dim serviceExe As String = FindForService()
            If serviceExe.Length > 0 Then Yield serviceExe
            Return
        End If
        Dim env As IFileEngineDiscoveryEnvironment = CurrentDiscoveryEnv()
        If IsDisabledByEnv(env) Then Return
        Dim ordered As IScheduledKitFileDoOrder = TryCast(ScheduledKitHost.Current, IScheduledKitFileDoOrder)
        If ordered IsNot Nothing Then
            For Each item As String In Enumerate(ordered.FileDoSearchOrder(), AddressOf File.Exists)
                Yield item
            Next
            Return
        End If

        Dim discovery As New FileEngineDiscovery(env, CurrentManifestCache())
        Dim primary As FileEngineDiscoveryResult = discovery.Resolve(New FileEngineDiscoveryOptions With {
            .AppEnvPrefix = FileEngineBridge.AppEnvPrefix,
            .MinCliVersion = "1.0"
        })
        If primary.Source = FileEngineSourceKind.Disabled Then Return

        Dim seen As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        If primary.Resolved AndAlso primary.ExePath.Length > 0 Then
            Dim primaryNorm As String = ResolveFinalSafe(env, primary.ExePath)
            If primaryNorm.Length > 0 AndAlso seen.Add(primaryNorm) Then
                Yield primaryNorm
            End If
        End If

        If primary.Source = FileEngineSourceKind.EnvironmentOverride Then Return

        ' Enumerate remaining distinct shared copies (skipping filedo.carried markers).
        Dim sharedExes As New List(Of String)()
        Dim records As IReadOnlyList(Of FileEngineInstallRecord) = env.ReadInstallRecords()
        If records IsNot Nothing Then
            For Each rec As FileEngineInstallRecord In records
                If rec IsNot Nothing AndAlso Not String.IsNullOrWhiteSpace(rec.Exe) Then
                    sharedExes.Add(rec.Exe)
                End If
            Next
        End If
        Dim appCmd As String = env.ReadRegisteredApplicationCommand(CliExe)
        If Not String.IsNullOrWhiteSpace(appCmd) Then
            Dim extracted As String = ExtractExeFromCommand(appCmd)
            If extracted.Length > 0 Then sharedExes.Add(extracted)
        End If
        Dim pathDirs As IReadOnlyList(Of String) = env.GetPathDirectories()
        If pathDirs IsNot Nothing Then
            For Each dir As String In pathDirs
                Dim normDir As String = NormalizePathSafe(dir)
                If normDir.Length > 0 Then sharedExes.Add(Path.Combine(normDir, CliExe))
            Next
        End If

        For Each rawExe As String In sharedExes
            Dim normRaw As String = NormalizePathSafe(rawExe)
            If normRaw.Length = 0 OrElse Not String.Equals(Path.GetFileName(normRaw), CliExe, StringComparison.OrdinalIgnoreCase) Then Continue For
            If Not env.FileExists(normRaw) Then Continue For
            Dim resolved As String = ResolveFinalSafe(env, normRaw)
            If resolved.Length = 0 Then Continue For
            If HasCarriedMarker(env, normRaw) OrElse HasCarriedMarker(env, resolved) Then Continue For
            If seen.Add(resolved) Then Yield resolved
        Next

        ' Private carried copy (<realAppDir>\filedo\filedo.exe + sibling filedo.carried).
        Dim realAppDir As String = NormalizePathSafe(env.GetRealApplicationDirectory())
        If realAppDir.Length > 0 Then
            Dim carriedLink As String = Path.Combine(realAppDir, BundleFolder, CliExe)
            If env.FileExists(carriedLink) Then
                Dim resolvedCarried As String = ResolveFinalSafe(env, carriedLink)
                If (HasCarriedMarker(env, carriedLink) OrElse HasCarriedMarker(env, resolvedCarried)) AndAlso
                   resolvedCarried.Length > 0 AndAlso seen.Add(resolvedCarried) Then
                    Yield resolvedCarried
                End If
            End If
        End If
    End Function

    Friend Function FindForService() As String
        Dim exe As String = CurrentServiceExe()
        If String.IsNullOrWhiteSpace(exe) Then Return ""
        Dim env As New ServiceOnlyDiscoveryEnvironment(CurrentBaseDiscoveryEnv(), exe)
        Dim discovery As New FileEngineDiscovery(env, CurrentManifestCache())
        Dim res As FileEngineDiscoveryResult = discovery.Resolve(New FileEngineDiscoveryOptions With {
            .AppEnvPrefix = FileEngineBridge.AppEnvPrefix,
            .MinCliVersion = "1.0"
        })
        Return If(res.Resolved, res.ExePath, "")
    End Function

    ''' <summary>Loads or retrieves the cached capability manifest for <paramref name="exePath"/> via <see cref="FileEngineManifestCache"/>.</summary>
    Friend Function TryGetManifest(exePath As String,
                                   ByRef manifest As FileEngineManifest,
                                   Optional ByRef failureKind As FileEngineFallbackKind = FileEngineFallbackKind.None,
                                   Optional ByRef diagnosticToken As String = "") As Boolean
        manifest = Nothing
        failureKind = FileEngineFallbackKind.MissingExecutable
        diagnosticToken = "missing-exe"

        Dim normalized As String = NormalizePathSafe(exePath)
        If normalized.Length = 0 Then Return False
        Dim env As IFileEngineDiscoveryEnvironment = CurrentBaseDiscoveryEnv()
        If Not env.FileExists(normalized) Then Return False
        Dim writeTimeUtc As DateTime = env.GetLastWriteTimeUtc(normalized)
        Return CurrentManifestCache().TryGetOrProbe(
            normalized,
            writeTimeUtc,
            expectedCliVersion:="",
            probe:=Function(path As String) env.ProbeManifest(path, 5000),
            manifest:=manifest,
            failureKind:=failureKind,
            diagnosticToken:=diagnosticToken)
    End Function

    ''' <summary>Cache key `(path, writeTimeUtc)` backed by the active discovery environment.</summary>
    Friend Function GetCacheKey(exePath As String) As String
        Dim normalized As String = NormalizePathSafe(exePath)
        If normalized.Length = 0 Then Return ""
        Dim env As IFileEngineDiscoveryEnvironment = CurrentBaseDiscoveryEnv()
        If Not env.FileExists(normalized) Then Return ""
        Dim writeTimeUtc As DateTime = env.GetLastWriteTimeUtc(normalized)
        Return normalized & "|" & writeTimeUtc.Ticks.ToString(CultureInfo.InvariantCulture)
    End Function

    ''' <summary>Creates a fresh <see cref="FileEngineIsolationOptions"/> clone without mutating shared defaults.</summary>
    Friend Function CreateIsolationOptions(useSharedState As Boolean, Optional suppressHistory As Boolean = True) As FileEngineIsolationOptions
        Dim baseOpts As FileEngineIsolationOptions
        SyncLock _syncLock
            baseOpts = If(_isolationOverride, FileEngineBridge.ActiveIsolation)
        End SyncLock
        Return New FileEngineIsolationOptions With {
            .ProductName = baseOpts.ProductName,
            .StateDirectory = baseOpts.StateDirectory,
            .UseIsolatedStateForVd = baseOpts.UseIsolatedStateForVd,
            .UseSharedState = useSharedState,
            .SuppressHistory = suppressHistory
        }
    End Function

    ''' <summary>Builds a <see cref="FileEngineTierARunner"/> bound to the active discovery environment, cache, and transport.</summary>
    Friend Function CreateTierARunner() As FileEngineTierARunner
        Dim transport As IFileEngineProcessTransport
        SyncLock _syncLock
            transport = _tierATransportOverride
        End SyncLock
        Dim discovery As New FileEngineDiscovery(CurrentDiscoveryEnv(), CurrentManifestCache())
        Return New FileEngineTierARunner(discovery, If(transport, New DefaultFileEngineProcessTransport()))
    End Function

    ''' <summary>Runs a raw bounded transport request (used for read-only <c>filedo help</c> fallback probing).</summary>
    Friend Function RunTransportRequest(request As FileEngineProcessRequest, ct As CancellationToken) As FileEngineProcessOutput
        Dim transport As IFileEngineProcessTransport
        SyncLock _syncLock
            transport = _tierATransportOverride
        End SyncLock
        Dim effective As IFileEngineProcessTransport = If(transport, New DefaultFileEngineProcessTransport())
        Return effective.Execute(request, ct)
    End Function

    Private Function ExtractExeFromCommand(commandText As String) As String
        If String.IsNullOrWhiteSpace(commandText) Then Return ""
        Dim trimmed As String = commandText.Trim()
        If trimmed.StartsWith("""", StringComparison.Ordinal) Then
            Dim closeIdx As Integer = trimmed.IndexOf(""""c, 1)
            If closeIdx > 1 Then Return NormalizePathSafe(trimmed.Substring(1, closeIdx - 1))
            Return ""
        End If
        Dim exePos As Integer = trimmed.IndexOf(".exe", StringComparison.OrdinalIgnoreCase)
        If exePos > 0 Then
            Return NormalizePathSafe(trimmed.Substring(0, exePos + 4))
        End If
        Dim spaceIdx As Integer = trimmed.IndexOf(" "c)
        Return NormalizePathSafe(If(spaceIdx > 0, trimmed.Substring(0, spaceIdx), trimmed))
    End Function

End Module

''' <summary>What the editor and the run need to know about the volume a place lies on.</summary>
Friend NotInheritable Class FillVolumeInfo
    Friend Property Known As Boolean
    Friend Property Root As String = ""
    Friend Property TotalBytes As Long
    Friend Property FreeBytes As Long
    Friend Property IsSystemVolume As Boolean
    Friend Property IsNetwork As Boolean

    Friend Shared Function Read(folder As String) As FillVolumeInfo
        Dim info As New FillVolumeInfo()
        Try
            Dim canonical As String = ScheduledPaths.CanonicalFolder(folder)
            If canonical.Length = 0 OrElse canonical.StartsWith("\\", StringComparison.Ordinal) Then
                info.IsNetwork = canonical.StartsWith("\\", StringComparison.Ordinal)
                Return info
            End If
            info.Root = System.IO.Path.GetPathRoot(canonical)
            Dim drive As New DriveInfo(info.Root)
            info.IsNetwork = drive.DriveType = DriveType.Network
            ' A disconnected mapped drive can take seconds to answer IsReady, and the editor asks on every keystroke.
            If info.IsNetwork Then Return info
            Dim systemRoot As String = System.IO.Path.GetPathRoot(Environment.SystemDirectory)
            info.IsSystemVolume = String.Equals(info.Root, systemRoot, StringComparison.OrdinalIgnoreCase)
            If drive.IsReady Then
                info.TotalBytes = drive.TotalSize
                info.FreeBytes = drive.AvailableFreeSpace
                info.Known = True
            End If
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is ArgumentException OrElse TypeOf ex Is UnauthorizedAccessException
        End Try
        Return info
    End Function
End Class

''' <summary>One launch of FileDO, as the executor asks for it.</summary>
Friend NotInheritable Class FillLaunch
    Friend Property Exe As String = ""
    Friend Property OperationName As String = ""
    Friend Property Arguments As New List(Of String)()
    Friend Property EventsFile As String = ""
    Friend Property StopFile As String = ""
    Friend Property UseSharedState As Boolean = False
    ''' <summary>How long a stop request may take before the process is ended (FileDO's own writer join budget).</summary>
    Friend Property StopGrace As TimeSpan = TimeSpan.FromSeconds(30)
    ''' <summary>Variables set in the child's environment only, never in this process's own (L0298: a sealed backup's
    ''' password, read by FileDO through `pe:&lt;VARIABLE&gt;`, CLI-EVENT-STREAM 0.17 item H). Never logged.</summary>
    Friend Property ChildEnvironment As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)
End Class

''' <summary>How a launch ended.</summary>
Friend NotInheritable Class FillLaunchOutcome
    Friend Property Started As Boolean
    ''' <summary>Nothing when the process did not end by itself (it was ended after the grace period) or never started.</summary>
    Friend Property ExitCode As Integer?
    ''' <summary>The run created the stop file (it was cancelled).</summary>
    Friend Property StopRequested As Boolean
    Friend Property Killed As Boolean
End Class

''' <summary>What a fill's event file said, judged by CLI-EVENT-STREAM 0.13.</summary>
Friend Enum FillJudgement
    Passed = 0
    Failed = 1
    NotProven = 2
    Stopped = 3
End Enum

Friend NotInheritable Class FillEvents
    ''' <summary>The `result` event's verdict word, "" when the run wrote none.</summary>
    Friend Property Verdict As String = ""
    Friend Property HasResult As Boolean
    ''' <summary>A carrier this reader must refuse: a newer MAJOR or a non-integer schemaVersion (section 3).</summary>
    Friend Property Refused As Boolean
    ''' <summary>The last `progress` event's doneBytes / doneItems (rule 7; 0 when there was none).</summary>
    Friend Property DoneBytes As Long
    Friend Property DoneItems As Long
    ''' <summary>The `result` event's integer `numbers` (rule 16). An absent key is "not reported", never zero (L0298: a backup's
    ''' `generation` and `retiredGeneration`).</summary>
    Friend ReadOnly Property Numbers As New Dictionary(Of String, Long)(StringComparer.Ordinal)
    ''' <summary>The `details.reason` tokens of the run's `error` findings (rule 17); a finding without one adds nothing.</summary>
    Friend ReadOnly Property Reasons As New HashSet(Of String)(StringComparer.Ordinal)
    ''' <summary>Links skipped when `backup .. skip-links` runs (`finding` `type="info"` `details.skippedLink`).</summary>
    Friend ReadOnly Property SkippedLinks As New List(Of String)()
    ''' <summary>CLI-EVENT-STREAM 0.24 item X.2 (FMSWIN-1156): validated paths of stale set `.filedo-partial` leftovers
    ''' removed after publish (`finding` `type="info"` `details.reason="partial-cleared"` `details.file`).</summary>
    Friend ReadOnly Property ClearedPartialFiles As New List(Of String)()
    ''' <summary>CLI-EVENT-STREAM 0.24 item X.2 (FMSWIN-1156): validated paths of stale set `.filedo-partial` leftovers
    ''' that could not be removed after publish (`finding` `type="warning"` `details.reason="partial-not-cleared"` `details.file`).</summary>
    Friend ReadOnly Property UnclearedPartialFiles As New List(Of String)()
    ''' <summary>CLI-EVENT-STREAM 0.22 item T (FMSWIN-0932): the token of the first `error` finding of a `backup` that named
    ''' its file - "file-in-use" or "file-changed" - and that path; "" when no such finding carried a usable `details.file`.
    ''' Only the code and the path are kept, never the finding's `message`.</summary>
    Friend Property OffendingReason As String = ""
    Friend Property OffendingFile As String = ""

    ''' <summary>CLI-EVENT-STREAM items P, T and AB (FMSWIN-1216): what a `backup` left out, one "code|path" per `warning`
    ''' finding with a usable `details.file` - "locked", "changed" or "name-unsupported". The path is kept exactly as sent.</summary>
    Friend ReadOnly Property LeftOut As New List(Of String)()

    ''' <summary>`details.leftOutFiles` of the `backup-incomplete` error finding, 0 when it had none.</summary>
    Private _leftOutInFinding As Long

    ''' <summary>True when the run published an archive without some of the source (`backup-incomplete`).</summary>
    Friend ReadOnly Property IsIncomplete As Boolean
        Get
            Return Reasons.Contains("backup-incomplete")
        End Get
    End Property

    ''' <summary>How many entries an incomplete run left out. `leftOutFiles` counts files; an empty folder is named but
    ''' may not be counted, so the larger of the number and the names wins.</summary>
    Friend ReadOnly Property LeftOutCount As Long
        Get
            Dim numbered As Long? = Number("leftOutFiles")
            Return Math.Max(If(numbered.HasValue, numbered.Value, _leftOutInFinding), LeftOut.Count)
        End Get
    End Property

    ''' <summary>A path longer than this is not a path a reader shows; it is treated as not reported.</summary>
    Friend Const OffendingFileMaxLength As Integer = 2048

    ''' <summary>A published number, or Nothing when the run did not report it.</summary>
    Friend Function Number(key As String) As Long?
        Dim value As Long
        If Numbers.TryGetValue(key, value) Then Return value
        Return Nothing
    End Function

    ''' <summary>CLI-EVENT-STREAM 0.17 item B: the files the fill created, Nothing when the run did not number them.</summary>
    Friend ReadOnly Property FilesCreated As Long?
        Get
            Return Number("filesCreated")
        End Get
    End Property

    ''' <summary>0.17 item B: the bytes the fill wrote, Nothing when the run did not number them.</summary>
    Friend ReadOnly Property BytesWritten As Long?
        Get
            Return Number("bytesWritten")
        End Get
    End Property

    ''' <summary>0.17 item C: the fill files of its own run that `del` could not remove (a `del` that leaves any ends Failed,
    ''' exit 1); Nothing when the run did not number them, which is "not reported", never zero.</summary>
    Friend ReadOnly Property FilesNotDeleted As Long?
        Get
            Return Number("filesNotDeleted")
        End Get
    End Property

    ''' <summary>CLI-EVENT-STREAM 0.24 item X.1 (FMSWIN-1156): stale set `.filedo-partial` leftovers removed after publish;
    ''' Nothing when the run did not report the key (older FileDO, incomplete, non-set, or pre-publish failure/stop).</summary>
    Friend ReadOnly Property ClearedPartials As Long?
        Get
            Return Number("clearedPartials")
        End Get
    End Property

    ''' <summary>True when the run numbered both what it created and what it wrote. When it did not (an older FileDO), the
    ''' journal falls back to the last `progress` event's doneItems / doneBytes and says so (0.17 item B).</summary>
    Friend ReadOnly Property NumbersReported As Boolean
        Get
            Return FilesCreated.HasValue AndAlso BytesWritten.HasValue
        End Get
    End Property

    ''' <summary>The items the run produced: the numbered `filesCreated`, else the last progress count.</summary>
    Friend Function ItemsProduced() As Long
        Dim created As Long? = FilesCreated
        Return Math.Max(0L, If(created.HasValue, created.Value, DoneItems))
    End Function

    ''' <summary>The bytes the run produced: the numbered `bytesWritten`, else the last progress count.</summary>
    Friend Function BytesProduced() As Long
        Dim written As Long? = BytesWritten
        Return Math.Max(0L, If(written.HasValue, written.Value, DoneBytes))
    End Function

    ''' <summary>What the item journal records as the fill's verdict: the judged word, then the facts a reader of the journal
    ''' needs and the word alone would hide - the files `del` left (item C) and that the counts came from `progress`
    ''' because the run numbered none (item B).</summary>
    Friend Function JournalVerdict(judged As FillJudgement) As String
        Dim text As String = judged.ToString()
        Dim left As Long? = FilesNotDeleted
        If left.HasValue AndAlso left.Value > 0L Then text &= ";not-deleted=" & left.Value.ToString(CultureInfo.InvariantCulture)
        If Not NumbersReported Then text &= ";counts=progress"
        Return text
    End Function

    ''' <summary>Reads the whole file after the process ended. A final line without its newline is a write in progress and is
    ''' not read (rule 4); an unreadable line or a member this reader does not know is ignored (rules 6 and 8).</summary>
    Friend Shared Function Parse(text As String) As FillEvents
        Dim events As New FillEvents()
        If String.IsNullOrEmpty(text) Then Return events
        Dim complete As Integer = text.LastIndexOf(ChrW(10))
        If complete < 0 Then Return events
        Dim decided As Boolean = False
        For Each rawLine As String In text.Substring(0, complete).Split(ChrW(10))
            Dim line As String = rawLine.Trim()
            If line.Length = 0 Then Continue For
            Try
                Using doc As JsonDocument = JsonDocument.Parse(line)
                    Dim root As JsonElement = doc.RootElement
                    If root.ValueKind <> JsonValueKind.Object Then Continue For
                    If Not decided Then
                        decided = True
                        Dim carrier As JsonElement
                        If root.TryGetProperty("schemaVersion", carrier) Then
                            Dim version As Integer
                            If carrier.ValueKind <> JsonValueKind.Number OrElse Not carrier.TryGetInt32(version) OrElse version > 1 Then
                                events.Refused = True
                                Return events
                            End If
                        End If
                    End If
                    Dim kind As JsonElement
                    If Not root.TryGetProperty("kind", kind) OrElse kind.ValueKind <> JsonValueKind.String Then Continue For
                    Dim data As JsonElement
                    Dim hasData As Boolean = root.TryGetProperty("data", data) AndAlso data.ValueKind = JsonValueKind.Object
                    Select Case kind.GetString()
                        Case "progress"
                            If hasData Then
                                events.DoneBytes = Math.Max(events.DoneBytes, ReadLong(data, "doneBytes"))
                                events.DoneItems = Math.Max(events.DoneItems, ReadLong(data, "doneItems"))
                            End If
                        Case "finding"
                            Dim findingType As JsonElement
                            Dim details As JsonElement
                            If hasData AndAlso data.TryGetProperty("type", findingType) AndAlso findingType.ValueKind = JsonValueKind.String AndAlso
                               data.TryGetProperty("details", details) AndAlso details.ValueKind = JsonValueKind.Object Then
                                Dim kindName As String = findingType.GetString()
                                If kindName = "error" Then
                                    Dim reason As JsonElement
                                    If details.TryGetProperty("reason", reason) AndAlso reason.ValueKind = JsonValueKind.String Then
                                        Dim token As String = reason.GetString()
                                        events.Reasons.Add(token)
                                        If token = "backup-incomplete" Then events._leftOutInFinding = ReadLong(details, "leftOutFiles")
                                        If events.OffendingFile.Length = 0 AndAlso (token = "file-in-use" OrElse token = "file-changed") Then
                                            Dim named As String = ReadOffendingFile(details)
                                            If named.Length > 0 Then
                                                events.OffendingReason = token
                                                events.OffendingFile = named
                                            End If
                                        End If
                                    End If
                                ElseIf kindName = "info" Then
                                    Dim skippedLink As JsonElement
                                    If details.TryGetProperty("skippedLink", skippedLink) AndAlso skippedLink.ValueKind = JsonValueKind.String Then
                                        Dim linkText As String = skippedLink.GetString()
                                        If Not String.IsNullOrEmpty(linkText) Then events.SkippedLinks.Add(linkText)
                                    End If
                                    Dim infoReason As JsonElement
                                    If details.TryGetProperty("reason", infoReason) AndAlso infoReason.ValueKind = JsonValueKind.String AndAlso
                                       String.Equals(infoReason.GetString(), "partial-cleared", StringComparison.Ordinal) Then
                                        Dim named As String = ReadOffendingFile(details)
                                        If named.Length > 0 Then events.ClearedPartialFiles.Add(named)
                                    End If
                                ElseIf kindName = "warning" Then
                                    Dim warnReason As JsonElement
                                    If details.TryGetProperty("reason", warnReason) AndAlso warnReason.ValueKind = JsonValueKind.String Then
                                        Dim named As String = ReadOffendingFile(details)
                                        If named.Length > 0 Then
                                            Select Case warnReason.GetString()
                                                Case "partial-not-cleared" : events.UnclearedPartialFiles.Add(named)
                                                Case "file-in-use" : events.LeftOut.Add(ScheduledFailure.Coded("locked", named))
                                                Case "file-changed" : events.LeftOut.Add(ScheduledFailure.Coded("changed", named))
                                                Case "name-unsupported" : events.LeftOut.Add(ScheduledFailure.Coded("name-unsupported", named))
                                            End Select
                                        End If
                                    End If
                                End If
                            End If
                        Case "result"
                            events.HasResult = True
                            Dim verdict As JsonElement
                            events.Verdict = If(hasData AndAlso data.TryGetProperty("verdict", verdict) AndAlso verdict.ValueKind = JsonValueKind.String,
                                                verdict.GetString(), "")
                            Dim numbers As JsonElement
                            If hasData AndAlso data.TryGetProperty("numbers", numbers) AndAlso numbers.ValueKind = JsonValueKind.Object Then
                                For Each member As JsonProperty In numbers.EnumerateObject()
                                    Dim number As Long
                                    If member.Value.ValueKind = JsonValueKind.Number AndAlso member.Value.TryGetInt64(number) Then
                                        events.Numbers(member.Name) = number
                                    End If
                                Next
                            End If
                    End Select
                End Using
            Catch ex As JsonException
            End Try
        Next
        Return events
    End Function

    ''' <summary>Item T4: absent, null, empty, not a string, over the length cap or carrying a control character is "not
    ''' reported" and gives "".</summary>
    Private Shared Function ReadOffendingFile(details As JsonElement) As String
        Dim member As JsonElement
        If Not details.TryGetProperty("file", member) OrElse member.ValueKind <> JsonValueKind.String Then Return ""
        Dim text As String = If(member.GetString(), "")
        If String.IsNullOrWhiteSpace(text) OrElse text.Length > OffendingFileMaxLength Then Return ""
        For Each c As Char In text
            If Char.IsControl(c) Then Return ""
        Next
        Return text
    End Function

    Private Shared Function ReadLong(data As JsonElement, name As String) As Long
        Dim value As JsonElement
        Dim number As Long
        If data.TryGetProperty(name, value) AndAlso value.ValueKind = JsonValueKind.Number AndAlso value.TryGetInt64(number) Then Return Math.Max(0L, number)
        Return 0L
    End Function

    ''' <summary>
    ''' Rules 10, 11, 12 and 15: no result, a refused carrier, an unknown verdict word or a verdict its exit code
    ''' contradicts is not proven; a stop this run requested is authoritative unless the result is Failed, which
    ''' outranks a stop.
    ''' The agreeing exit code is the CLI-EVENT-STREAM 0.19 rule 11 table: Passed / Done 0, Failed 1 or container
    ''' 20/21, Not proven 2, 10-15 or container 22-24, Stopped 16 (`reveal` clean sandbox removal keeps 0 on stop).
    ''' `fill` is not one of the rule 15 exceptions, so a Stopped that exits 0 contradicts its own code.
    ''' <paramref name="exitCode"/> is Nothing when the process was ended rather than exiting by itself.
    ''' </summary>
    Friend Function Judge(exitCode As Integer?, stopRequested As Boolean) As FillJudgement
        Dim agreed As Boolean
        Dim judged As FillJudgement = FillJudgement.NotProven
        If Not Refused AndAlso HasResult Then
            Select Case Verdict
                Case "Passed", "Done" : judged = FillJudgement.Passed : agreed = exitCode.HasValue AndAlso exitCode.Value = 0
                Case "Failed" : judged = FillJudgement.Failed : agreed = exitCode.HasValue AndAlso IsFailedExit(exitCode.Value)
                Case "Not proven" : judged = FillJudgement.NotProven : agreed = exitCode.HasValue AndAlso IsNotProvenExit(exitCode.Value)
                Case "Stopped" : judged = FillJudgement.Stopped : agreed = exitCode.HasValue AndAlso exitCode.Value = StoppedExit
            End Select
        End If
        If stopRequested Then
            If judged <> FillJudgement.Failed Then Return FillJudgement.Stopped
            Return If(agreed, FillJudgement.Failed, FillJudgement.NotProven)
        End If
        Return If(agreed, judged, FillJudgement.NotProven)
    End Function

    ''' <summary>The exit code of a Stopped result (0.19 rule 11).</summary>
    Friend Const StoppedExit As Integer = 16
    ''' <summary>Container exit 20: wrong credential, not a container, or tampering (0.19 rule 11, FDSEC-BEHAVIOUR 2.0).</summary>
    Friend Const ContainerCredentialOrTamperExit As Integer = 20
    ''' <summary>Container exit 21: damaged, truncated, or structurally impossible container (0.19 rule 11, FDSEC-BEHAVIOUR 2.0).</summary>
    Friend Const ContainerDamagedExit As Integer = 21
    ''' <summary>Container exit 22: unsupported version, suite, flag, slot kind, or build capability (0.19 rule 11, FDSEC-BEHAVIOUR 2.0).</summary>
    Friend Const ContainerUnsupportedExit As Integer = 22
    ''' <summary>Container exit 23: virtual-disk mount transport unavailable or missing elevation (0.19 rule 11).</summary>
    Friend Const ContainerTransportUnavailableExit As Integer = 23
    ''' <summary>Container exit 24: container mounted, locked, or held by another process (0.19 rule 11).</summary>
    Friend Const ContainerBusyExit As Integer = 24

    ''' <summary>The exit codes a Failed result may carry: 1, or container codes 20-21 (0.19 rule 11).</summary>
    Friend Shared Function IsFailedExit(exitCode As Integer) As Boolean
        Return exitCode = 1 OrElse exitCode = ContainerCredentialOrTamperExit OrElse exitCode = ContainerDamagedExit
    End Function

    ''' <summary>The exit codes a Not proven result may carry: 2, 10-15, or container codes 22-24 (0.19 rule 11).</summary>
    Friend Shared Function IsNotProvenExit(exitCode As Integer) As Boolean
        Return exitCode = 2 OrElse (exitCode >= 10 AndAlso exitCode <= 15) OrElse (exitCode >= 22 AndAlso exitCode <= 24)
    End Function
End Class

''' <summary>Runs FileDO hidden through <see cref="Sza.FileEngineKit"/> Tier A (Job Object kill-on-close,
''' CreateNoWindow, stop-file cancel grace, manifest capability check, and safe token-only logging).</summary>
Friend Module FillProcess

    Friend Function Run(launch As FillLaunch, ct As CancellationToken) As FillLaunchOutcome
        Dim outcome As New FillLaunchOutcome()
        If launch Is Nothing OrElse String.IsNullOrWhiteSpace(launch.Exe) Then Return outcome

        Dim opName As String = If(launch.OperationName, "").Trim()
        If opName.Length = 0 Then opName = InferOperationName(launch.Arguments)

        Dim eventsFile As String = If(launch.EventsFile, "").Trim()
        If eventsFile.Length = 0 Then eventsFile = ReadOptionValue(launch.Arguments, "--events")

        Dim manifest As FileEngineManifest = Nothing
        Dim failKind As FileEngineFallbackKind = FileEngineFallbackKind.None
        Dim diagToken As String = ""
        If Not FileDoLocator.TryGetManifest(launch.Exe, manifest, failKind, diagToken) Then
            AppFileLogger.WriteLine("Scheduled operations: FileDO verb=" &
                                    FileEngineFallbackPolicy.SanitizeDiagnosticToken(opName, "unknown") &
                                    " fallback=" & failKind.ToString() &
                                    " reason=" & FileEngineFallbackPolicy.SanitizeDiagnosticToken(diagToken, "manifest-failed"))
            Return outcome
        End If
        If opName.Length > 0 AndAlso Not manifest.HasOperation(opName) Then
            AppFileLogger.WriteLine("Scheduled operations: FileDO verb=" &
                                    FileEngineFallbackPolicy.SanitizeDiagnosticToken(opName, "unknown") &
                                    " fallback=" & FileEngineFallbackKind.UnsupportedVerbOrOption.ToString() &
                                    " reason=unsupported-op")
            Return outcome
        End If

        Dim stopGrace As TimeSpan = If(ScheduledServiceRuntime.IsServiceProcess AndAlso ScheduledServiceRuntime.HelperStopGrace < launch.StopGrace,
                                       ScheduledServiceRuntime.HelperStopGrace, launch.StopGrace)
        Dim runOpts As New FileEngineRunOptions With {
            .OperationName = opName,
            .Arguments = launch.Arguments,
            .Isolation = FileDoLocator.CreateIsolationOptions(useSharedState:=launch.UseSharedState, suppressHistory:=True),
            .EventsFilePath = eventsFile,
            .StopFilePath = launch.StopFile,
            .StopGraceMs = CInt(Math.Max(100.0, stopGrace.TotalMilliseconds)),
            .PollIntervalMs = 100,
            .ExtraEnvironment = launch.ChildEnvironment,
            .EnsureJsonFlag = False
        }

        Dim execResult As FileEngineExecutionResult = FileDoLocator.CreateTierARunner().RunWithResolvedEngine(
            launch.Exe, manifest, runOpts, ct)
        If execResult Is Nothing OrElse Not execResult.Started Then
            AppFileLogger.WriteLine("Scheduled operations: FileDO " &
                                    If(execResult IsNot Nothing, execResult.FormatSafeDiagnosticLog(), "no-result"))
            Return outcome
        End If

        If Not execResult.Succeeded Then
            AppFileLogger.WriteLine("Scheduled operations: FileDO " & execResult.FormatSafeDiagnosticLog())
        End If

        outcome.Started = True
        outcome.StopRequested = execResult.StopRequested
        outcome.Killed = execResult.TerminatedByJobObject
        outcome.ExitCode = If(Not execResult.TerminatedByJobObject, CType(execResult.ProcessExitCode, Integer?), Nothing)
        Return outcome
    End Function

    Private Function InferOperationName(args As IList(Of String)) As String
        If args Is Nothing OrElse args.Count = 0 Then Return ""
        Dim first As String = If(args(0), "").Trim()
        If String.Equals(first, "backup", StringComparison.OrdinalIgnoreCase) Then
            If args.Count >= 2 AndAlso String.Equals(If(args(1), "").Trim(), "set", StringComparison.OrdinalIgnoreCase) Then
                Return "backup set"
            End If
            Return "backup"
        End If
        If String.Equals(first, "restore", StringComparison.OrdinalIgnoreCase) Then Return "restore"
        If String.Equals(first, "folder", StringComparison.OrdinalIgnoreCase) AndAlso args.Count >= 3 AndAlso
           String.Equals(If(args(2), "").Trim(), "fill", StringComparison.OrdinalIgnoreCase) Then
            Return "fill"
        End If
        Return ""
    End Function

    Private Function ReadOptionValue(args As IList(Of String), optionName As String) As String
        If args Is Nothing Then Return ""
        For i As Integer = 0 To args.Count - 2
            If String.Equals(If(args(i), "").Trim(), optionName, StringComparison.OrdinalIgnoreCase) Then
                Return If(args(i + 1), "").Trim()
            End If
        Next
        Return ""
    End Function

End Module

''' <summary>The run-owned work folders of a fill operation and their recovery (Q299-4).</summary>
Friend Module FillWorkFolders

    Friend Const Prefix As String = "FMS-FillFreeSpace-"
    Friend Const MarkerName As String = "fms-fill-owner.json"
    ''' <summary>The run's event file and stop file live in its work folder too, so a run leaves nothing anywhere else.</summary>
    Friend Const EventsName As String = "fms-fill-events.jsonl"
    Friend Const StopName As String = "fms-fill-stop"
    Private Const StampFormat As String = "yyyyMMddHHmmss"

    ' FileDO's own file shapes (capacity_plan.go, CAP-14): fill files, current and legacy, and its writability probe.
    Private ReadOnly FillFile As New Regex("^FILL_\d{3,}_(\d{8}_[0-9a-f]{8}|\d{6,8})\.tmp$", RegexOptions.CultureInvariant)
    Private ReadOnly ProbeFile As New Regex("^__filedo_(access_)?test_\d+\.tmp$", RegexOptions.CultureInvariant)
    Friend Const FatSubfolder As String = "FileDO_Test"

    Friend Function OperationTag(operationId As String) As String
        Return New String(If(operationId, "").Where(Function(c) Char.IsLetterOrDigit(c)).ToArray()).ToLowerInvariant()
    End Function

    Friend Function FolderName(operationId As String, startedAt As DateTime) As String
        Return Prefix & OperationTag(operationId) & "-" & startedAt.ToString(StampFormat, CultureInfo.InvariantCulture)
    End Function

    ''' <summary>Is <paramref name="name"/> one of this operation's work folders by its name?</summary>
    Friend Function IsOwnName(name As String, operationId As String) As Boolean
        Dim head As String = Prefix & OperationTag(operationId) & "-"
        If OperationTag(operationId).Length = 0 OrElse Not name.StartsWith(head, StringComparison.OrdinalIgnoreCase) Then Return False
        Dim stamp As String = name.Substring(head.Length)
        Return stamp.Length = StampFormat.Length AndAlso stamp.All(Function(c) Char.IsDigit(c))
    End Function

    ''' <summary>Creates the folder and its owner marker; the marker is written before FileDO ever sees the folder.</summary>
    Friend Function Create(place As String, operationId As String, startedAt As DateTime) As String
        Dim folder As String = Path.Combine(place, FolderName(operationId, startedAt))
        Directory.CreateDirectory(folder)
        Dim marker As String = JsonSerializer.Serialize(New Dictionary(Of String, String) From {
            {"operationId", operationId}, {"startedAt", startedAt.ToString("yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture)},
            {"owner", "FastMediaSorterCompanion"}})
        File.WriteAllText(Path.Combine(folder, MarkerName), marker)
        Return folder
    End Function

    ''' <summary>Does the folder's marker name this operation?</summary>
    Friend Function MarkerNames(folder As String, operationId As String) As Boolean
        Try
            Using doc As JsonDocument = JsonDocument.Parse(File.ReadAllText(Path.Combine(folder, MarkerName)))
                Dim id As JsonElement
                Return doc.RootElement.ValueKind = JsonValueKind.Object AndAlso doc.RootElement.TryGetProperty("operationId", id) AndAlso
                       id.ValueKind = JsonValueKind.String AndAlso String.Equals(id.GetString(), operationId, StringComparison.OrdinalIgnoreCase)
            End Using
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is JsonException
            Return False
        End Try
    End Function

    Private Function IsFileDoShape(name As String) As Boolean
        Return FillFile.IsMatch(name) OrElse ProbeFile.IsMatch(name)
    End Function

    Private Function IsRunFile(name As String) As Boolean
        Return String.Equals(name, EventsName, StringComparison.OrdinalIgnoreCase) OrElse String.Equals(name, StopName, StringComparison.OrdinalIgnoreCase)
    End Function

    ''' <summary>
    ''' Can <see cref="Clear"/> remove this folder, by its contents alone? Read-only: the pre-flight of a walled operation
    ''' asks this, and only <see cref="Clear"/> touches the disk.
    ''' </summary>
    Friend Function IsClearable(folder As String, operationId As String) As Boolean
        Try
            If Not Directory.Exists(folder) Then Return True
            If Not MarkerNames(folder, operationId) Then Return Not Directory.EnumerateFileSystemEntries(folder).Any()
            For Each entry As String In Directory.EnumerateFiles(folder)
                Dim name As String = Path.GetFileName(entry)
                If Not (String.Equals(name, MarkerName, StringComparison.OrdinalIgnoreCase) OrElse IsRunFile(name) OrElse IsFileDoShape(name)) Then Return False
            Next
            For Each subfolder As String In Directory.EnumerateDirectories(folder)
                If Not String.Equals(Path.GetFileName(subfolder), FatSubfolder, StringComparison.OrdinalIgnoreCase) Then Return False
                If Directory.EnumerateDirectories(subfolder).Any() Then Return False
                If Directory.EnumerateFiles(subfolder).Any(Function(entry) Not IsFileDoShape(Path.GetFileName(entry))) Then Return False
            Next
            Return True
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            Return False
        End Try
    End Function

    ''' <summary>
    ''' Empties and removes one work folder of this operation: FileDO's exact file shapes, its FAT subfolder, the run's own
    ''' event and stop files, then the marker and the folder. True when the folder is gone. A file of any other shape, a
    ''' folder whose marker does not name this operation, or a file that cannot be removed leaves the folder in place - its
    ''' ownership is not proven, or it is stuck - and the caller walls.
    ''' </summary>
    Friend Function Clear(folder As String, operationId As String) As Boolean
        If Not Directory.Exists(folder) Then Return True
        Try
            If Not MarkerNames(folder, operationId) Then
                ' A folder of our name without a readable marker: only an empty one (a run that died between the two writes) goes.
                If Directory.EnumerateFileSystemEntries(folder).Any() Then Return False
                Directory.Delete(folder)
                Return True
            End If
            Dim foreign As Boolean = False
            For Each entry As String In Directory.EnumerateFiles(folder)
                Dim name As String = Path.GetFileName(entry)
                If String.Equals(name, MarkerName, StringComparison.OrdinalIgnoreCase) Then Continue For
                If IsFileDoShape(name) OrElse IsRunFile(name) Then
                    File.Delete(entry)
                Else
                    foreign = True
                End If
            Next
            For Each subfolder As String In Directory.EnumerateDirectories(folder)
                If Not String.Equals(Path.GetFileName(subfolder), FatSubfolder, StringComparison.OrdinalIgnoreCase) Then
                    foreign = True
                    Continue For
                End If
                For Each entry As String In Directory.EnumerateFiles(subfolder)
                    If IsFileDoShape(Path.GetFileName(entry)) Then File.Delete(entry)
                Next
                If Directory.EnumerateFileSystemEntries(subfolder).Any() Then
                    foreign = True
                Else
                    Directory.Delete(subfolder)
                End If
            Next
            If foreign Then Return False
            File.Delete(Path.Combine(folder, MarkerName))
            Directory.Delete(folder)
            Return True
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            AppFileLogger.LogException("Scheduled operations: clearing " & folder, ex)
            Return False
        End Try
    End Function

    ''' <summary>The work folders of this operation in <paramref name="place"/>, by name; none when the place cannot be listed.</summary>
    Friend Function OwnFolders(place As String, operationId As String) As List(Of String)
        Try
            Return Directory.GetDirectories(place, Prefix & "*").Where(Function(folder) IsOwnName(Path.GetFileName(folder), operationId)).ToList()
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            Return New List(Of String)()
        End Try
    End Function

    ''' <summary>Every earlier work folder of this operation in <paramref name="place"/> that could not be cleared.</summary>
    Friend Function RecoverEarlier(place As String, operationId As String) As List(Of String)
        Return OwnFolders(place, operationId).Where(Function(folder) Not Clear(folder, operationId)).ToList()
    End Function

End Module

''' <summary>The command line of one fill, CLI-EVENT-STREAM's two flags included.</summary>
Friend Module FillCommandLine

    Friend Function Arguments(workFolder As String, chunkSizeMb As Integer, eventsFile As String, stopFile As String) As List(Of String)
        Return New List(Of String) From {
            "folder", workFolder, "fill", chunkSizeMb.ToString(CultureInfo.InvariantCulture), "del",
            "--no-ui", "--events", eventsFile, "--stop-file", stopFile}
    End Function

    ''' <summary>"fill:free=..;bytes=..;exit=.." - the run's verdict text. Machine words, read back by <see cref="ScheduledText"/>.</summary>
    Friend Function Verdict(freeAtStart As Long, bytesWritten As Long, exitCode As Integer?) As String
        Return String.Format(CultureInfo.InvariantCulture, "fill:free={0};bytes={1};exit={2}", freeAtStart, bytesWritten,
                             If(exitCode.HasValue, exitCode.Value.ToString(CultureInfo.InvariantCulture), "none"))
    End Function

    ''' <summary>Reads <see cref="Verdict"/> back; False for any other text.</summary>
    Friend Function TryReadVerdict(text As String, ByRef freeAtStart As Long, ByRef bytesWritten As Long) As Boolean
        freeAtStart = 0
        bytesWritten = 0
        If text Is Nothing OrElse Not text.StartsWith("fill:", StringComparison.Ordinal) Then Return False
        For Each part As String In text.Substring("fill:".Length).Split(";"c)
            Dim eq As Integer = part.IndexOf("="c)
            If eq < 0 Then Continue For
            Dim value As Long
            If Not Long.TryParse(part.Substring(eq + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, value) Then Continue For
            Select Case part.Substring(0, eq)
                Case "free" : freeAtStart = value
                Case "bytes" : bytesWritten = value
            End Select
        Next
        Return True
    End Function

End Module
