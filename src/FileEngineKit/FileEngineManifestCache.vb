Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System
Imports System.Collections.Generic

''' <summary>
''' Cache key for a probed FileDO capability manifest: (ExePath, LastWriteTimeUtc, CliVersion)
''' per WINDOWS-FILE-ENGINE v0.1 rule 3 and SIBLING-INVOCATION 0.6 rule 4.
''' </summary>
Public Structure FileEngineManifestCacheKey
    Implements IEquatable(Of FileEngineManifestCacheKey)

    Public ReadOnly Property ExePath As String
    Public ReadOnly Property LastWriteTimeUtcTicks As Long
    Public ReadOnly Property CliVersion As String

    Public Sub New(exePath As String, lastWriteTimeUtc As DateTime, cliVersion As String)
        Dim normalized As String = FileEnginePaths.NormalizePath(exePath)
        If normalized.Length = 0 Then normalized = If(exePath, "").Trim()
        Me.ExePath = normalized
        Me.LastWriteTimeUtcTicks = lastWriteTimeUtc.ToUniversalTime().Ticks
        Me.CliVersion = If(cliVersion, "").Trim()
    End Sub

    Public Overloads Function Equals(other As FileEngineManifestCacheKey) As Boolean Implements IEquatable(Of FileEngineManifestCacheKey).Equals
        Return LastWriteTimeUtcTicks = other.LastWriteTimeUtcTicks AndAlso
               String.Equals(ExePath, other.ExePath, StringComparison.OrdinalIgnoreCase) AndAlso
               String.Equals(CliVersion, other.CliVersion, StringComparison.OrdinalIgnoreCase)
    End Function

    Public Overrides Function Equals(obj As Object) As Boolean
        If TypeOf obj Is FileEngineManifestCacheKey Then
            Return Equals(DirectCast(obj, FileEngineManifestCacheKey))
        End If
        Return False
    End Function

    Public Overrides Function GetHashCode() As Integer
        Dim h1 As Integer = StringComparer.OrdinalIgnoreCase.GetHashCode(If(ExePath, ""))
        Dim h2 As Integer = LastWriteTimeUtcTicks.GetHashCode()
        Dim h3 As Integer = StringComparer.OrdinalIgnoreCase.GetHashCode(If(CliVersion, ""))
#If NETFRAMEWORK Then
        Return FileEngineVersion.CombineHash3(h1, h2, h3)
#Else
        Return HashCode.Combine(h1, h2, h3)
#End If
    End Function

    Public Shared Operator =(left As FileEngineManifestCacheKey, right As FileEngineManifestCacheKey) As Boolean
        Return left.Equals(right)
    End Operator

    Public Shared Operator <>(left As FileEngineManifestCacheKey, right As FileEngineManifestCacheKey) As Boolean
        Return Not left.Equals(right)
    End Operator

End Structure

''' <summary>
''' Raw result of invoking filedo commands --json.
''' </summary>
Public NotInheritable Class FileEngineProbeOutput

    Public Property Started As Boolean
    Public Property ExitCode As Integer = -1
    Public Property StandardOutput As String = ""
    Public Property FailureReason As String = ""
    Public Property BlockedOrQuarantined As Boolean

End Class

''' <summary>
''' Thread-safe capability manifest cache keyed by (ExePath, LastWriteTimeUtc, CliVersion).
''' </summary>
Public NotInheritable Class FileEngineManifestCache

    Private ReadOnly _gate As New Object()
    Private ReadOnly _entries As New Dictionary(Of FileEngineManifestCacheKey, FileEngineManifest)()
    Private ReadOnly _versionByFile As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)

    Public ReadOnly Property Count As Integer
        Get
            SyncLock _gate
                Return _entries.Count
            End SyncLock
        End Get
    End Property

    Public Function TryGet(key As FileEngineManifestCacheKey, ByRef manifest As FileEngineManifest) As Boolean
        SyncLock _gate
            Return _entries.TryGetValue(key, manifest)
        End SyncLock
    End Function

    Public Sub Put(manifest As FileEngineManifest)
        If manifest Is Nothing Then Throw New ArgumentNullException(NameOf(manifest))
        Dim key As New FileEngineManifestCacheKey(manifest.ExePath, manifest.LastWriteTimeUtc, manifest.CliVersionText)
        Dim fileKey As String = BuildFileStampKey(key.ExePath, key.LastWriteTimeUtcTicks)
        SyncLock _gate
            _entries(key) = manifest
            _versionByFile(fileKey) = key.CliVersion
        End SyncLock
    End Sub

    Public Sub Clear()
        SyncLock _gate
            _entries.Clear()
            _versionByFile.Clear()
        End SyncLock
    End Sub

    Public Function TryGetOrProbe(
        exePath As String,
        lastWriteTimeUtc As DateTime,
        expectedCliVersion As String,
        probe As Func(Of String, FileEngineProbeOutput),
        ByRef manifest As FileEngineManifest,
        ByRef failureKind As FileEngineFallbackKind,
        ByRef diagnosticToken As String) As Boolean

        manifest = Nothing
        failureKind = FileEngineFallbackKind.None
        diagnosticToken = ""

        Dim normalizedExe As String = FileEnginePaths.NormalizePath(exePath)
        If normalizedExe.Length = 0 Then
            failureKind = FileEngineFallbackKind.MissingExecutable
            diagnosticToken = "non-absolute-exe"
            Return False
        End If

        Dim utcTime As DateTime = lastWriteTimeUtc.ToUniversalTime()
        Dim hint As String = If(expectedCliVersion, "").Trim()
        If hint.Length > 0 Then
            Dim exactKey As New FileEngineManifestCacheKey(normalizedExe, utcTime, hint)
            If TryGet(exactKey, manifest) Then Return True
        Else
            Dim fileKey As String = BuildFileStampKey(normalizedExe, utcTime.Ticks)
            SyncLock _gate
                Dim cachedVersion As String = ""
                If _versionByFile.TryGetValue(fileKey, cachedVersion) Then
                    Dim lookupKey As New FileEngineManifestCacheKey(normalizedExe, utcTime, cachedVersion)
                    If _entries.TryGetValue(lookupKey, manifest) Then Return True
                End If
            End SyncLock
        End If

        If probe Is Nothing Then
            failureKind = FileEngineFallbackKind.StartFailed
            diagnosticToken = "probe-missing"
            Return False
        End If

        Dim probeResult As FileEngineProbeOutput = probe(normalizedExe)
        If probeResult Is Nothing OrElse Not probeResult.Started Then
            If probeResult IsNot Nothing AndAlso probeResult.BlockedOrQuarantined Then
                failureKind = FileEngineFallbackKind.BlockedOrQuarantined
                diagnosticToken = If(String.IsNullOrWhiteSpace(probeResult.FailureReason), "blocked", probeResult.FailureReason)
            Else
                failureKind = FileEngineFallbackKind.StartFailed
                diagnosticToken = If(probeResult IsNot Nothing AndAlso Not String.IsNullOrWhiteSpace(probeResult.FailureReason), probeResult.FailureReason, "start-failed")
            End If
            Return False
        End If

        If probeResult.ExitCode <> 0 Then
            failureKind = FileEngineFallbackKind.InvalidOutput
            diagnosticToken = "probe-exit-nonzero"
            Return False
        End If

        Dim parseError As String = ""
        If Not FileEngineManifest.TryParse(probeResult.StandardOutput, normalizedExe, utcTime, manifest, parseError) Then
            failureKind = FileEngineFallbackKind.InvalidOutput
            diagnosticToken = If(parseError.Length > 0, parseError, "invalid-manifest")
            Return False
        End If

        Put(manifest)
        Return True
    End Function

    Private Shared Function BuildFileStampKey(normalizedExe As String, utcTicks As Long) As String
        Return normalizedExe & "|" & utcTicks.ToString(Globalization.CultureInfo.InvariantCulture)
    End Function

End Class
