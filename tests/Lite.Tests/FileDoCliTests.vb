#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.IO
Imports System.Security.Cryptography
Imports System.Text
Imports System.Threading
Imports Sza.FileEngineKit
Imports Xunit

<CollectionDefinition("FileEngineBridge", DisableParallelization:=True)>
Public Class FileEngineBridgeCollection
End Class

''' <summary>
''' Unit tests for FileEngineBridge over Sza.FileEngineKit (WINDOWS-FILE-ENGINE v0.1, FMSWIN-1310):
''' manifest-driven nohist, FILEDO_STATE_DIR isolation, Tier B preference with Tier A downgrade,
''' FMS_FILEDO_DISABLE=1 fallback parity, structured operational failures with zero raw English
''' prose leakage, optional holders lookup, and live payload smoke tests.
''' Whole-file #If Not NETFRAMEWORK: the net48 x86 fallback keeps in-process operations.
''' </summary>
<Collection("FileEngineBridge")>
Public Class FileDoCliTests
    Implements IDisposable

    Private ReadOnly _dir As String
    Private ReadOnly _isolatedStateDir As String
    Private ReadOnly _savedDisable As String

    Public Sub New()
        _dir = Path.Combine(Path.GetTempPath(), "fms_file_engine_tests_" & Guid.NewGuid().ToString("N"))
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

    Private Shared Function FindPayloadFileDo() As String
        Dim dir As New DirectoryInfo(AppContext.BaseDirectory)
        While dir IsNot Nothing
            Dim candidate As String = Path.Combine(dir.FullName, "payload", "filedo", "filedo.exe")
            If File.Exists(candidate) Then Return candidate
            dir = dir.Parent
        End While
        Return ""
    End Function

    Private Shared Function BuildManifestJson(
        Optional includeNoHist As Boolean = True,
        Optional includeHolders As Boolean = False,
        Optional includeServe As Boolean = False) As String

        Dim nh As String = If(includeNoHist, ",""nohist""", "")
        Dim holdersEntry As String = If(includeHolders,
            ",{""name"":""holders"",""options"":[""--max-files"",""--json""" & nh & "],""supportsJson"":true}",
            "")
        Dim serveEntry As String = If(includeServe,
            ",{""name"":""engine serve"",""options"":[""--json""" & nh & "],""supportsJson"":true}",
            "")
        Return "{""cliVersion"":""1.2"",""schemaVersion"":1,""product"":""filedo"",""families"":[{""name"":""files"",""operations"":[" &
               "{""name"":""copy"",""options"":[""--replace"",""--permanent"",""--json""" & nh & "],""supportsJson"":true}," &
               "{""name"":""move"",""options"":[""--replace"",""--yes"",""--permanent"",""--json""" & nh & "],""supportsJson"":true}," &
               "{""name"":""delete"",""options"":[""--yes"",""--permanent"",""--json""" & nh & "],""supportsJson"":true}," &
               "{""name"":""hash"",""options"":[""--algo"",""--json""" & nh & "],""supportsJson"":true}," &
               "{""name"":""compare"",""options"":[""--strict"",""--by-hash"",""--json""" & nh & "],""supportsJson"":true}," &
               "{""name"":""undo"",""options"":[""--json""" & nh & "],""supportsJson"":true}" &
               holdersEntry & serveEntry &
               "]}]}"
    End Function

    Private NotInheritable Class FakeDiscoveryEnvironment
        Implements IFileEngineDiscoveryEnvironment

        Public Property ExePath As String = ""
        Public Property ManifestJson As String = BuildManifestJson()
        Public Property Disabled As String = ""
        Public Property ProbeStarted As Boolean = True
        Public Property ProbeCount As Integer

        Public Function GetEnvironmentVariable(name As String) As String Implements IFileEngineDiscoveryEnvironment.GetEnvironmentVariable
            If String.Equals(name, FileEngineBridge.DisableEnvVar, StringComparison.OrdinalIgnoreCase) Then Return Disabled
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
            ProbeCount += 1
            Return New FileEngineProbeOutput With {
                .Started = ProbeStarted,
                .ExitCode = If(ProbeStarted, 0, -1),
                .StandardOutput = If(ProbeStarted, ManifestJson, ""),
                .FailureReason = If(ProbeStarted, "", "blocked")
            }
        End Function
    End Class

    Private NotInheritable Class FakeProcessTransport
        Implements IFileEngineProcessTransport

        Public ReadOnly Requests As New List(Of FileEngineProcessRequest)()
        Public Property Handler As Func(Of FileEngineProcessRequest, CancellationToken, FileEngineProcessOutput)

        Public Function Execute(request As FileEngineProcessRequest, cancellationToken As CancellationToken) As FileEngineProcessOutput Implements IFileEngineProcessTransport.Execute
            Requests.Add(request)
            If Handler IsNot Nothing Then Return Handler.Invoke(request, cancellationToken)
            Return New FileEngineProcessOutput With {.Started = False, .FailureToken = "unhandled"}
        End Function
    End Class

    Private NotInheritable Class FailingSessionFactory
        Implements IFileEngineSessionProcessFactory

        Public Property StartAttempts As Integer

        Public Function Start(request As FileEngineSessionStartRequest) As FileEngineSessionStartResult Implements IFileEngineSessionProcessFactory.Start
            StartAttempts += 1
            Return New FileEngineSessionStartResult With {
                .Started = False,
                .FailureToken = "start-failed"
            }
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

    ' -------------------------------------------------- argument builders & isolation ----

    <Fact>
    Public Sub Argument_builders_leave_json_and_nohist_to_isolation_manifest_probe()
        Assert.Equal(Of String)(New String() {"copy", "C:\a.txt", "C:\b.txt", "--replace", "--permanent"},
                                FileEngineBridge.BuildCopyArguments("C:\a.txt", "C:\b.txt", overwrite:=True, permanentReplace:=True))
        Assert.Equal(Of String)(New String() {"move", "C:\a.txt", "C:\b.txt", "--yes", "--permanent"},
                                FileEngineBridge.BuildMoveArguments("C:\a.txt", "C:\b.txt", overwrite:=False, permanentReplace:=True))
        Assert.Equal(Of String)(New String() {"delete", "C:\a.txt", "--yes"},
                                FileEngineBridge.BuildDeleteArguments("C:\a.txt", permanent:=False))
        Assert.Equal(Of String)(New String() {"delete", "C:\a.txt", "--yes", "--permanent"},
                                FileEngineBridge.BuildDeleteArguments("C:\a.txt", permanent:=True))
        Assert.Equal(Of String)(New String() {"hash", "C:\a.txt", "--algo", "sha256"},
                                FileEngineBridge.BuildHashArguments("C:\a.txt"))
        Assert.Equal(Of String)(New String() {"compare", "C:\d1", "C:\d2", "--strict", "--by-hash"},
                                FileEngineBridge.BuildCompareArguments("C:\d1", "C:\d2", byHash:=True))
        Assert.Equal(Of String)(New String() {"undo", "42"},
                                FileEngineBridge.BuildUndoArguments(42L))

        Dim withNoHist As FileEngineManifest = Nothing
        Dim err As String = ""
        Assert.True(FileEngineManifest.TryParse(BuildManifestJson(includeNoHist:=True), "C:\stub\filedo.exe", DateTime.UtcNow, withNoHist, err))
        Dim planWith As FileEngineLaunchPlan = FileEngineIsolation.BuildLaunchPlan("copy", FileEngineBridge.BuildCopyArguments("C:\a", "C:\b", False, True), withNoHist, FileEngineBridge.DefaultIsolationOptions())
        Assert.Contains("--json", planWith.Arguments)
        Assert.Contains("nohist", planWith.Arguments)
        Assert.EndsWith(Path.Combine("SZA", "FastMediaSorter", "filedo-state"), planWith.EnvironmentVariables("FILEDO_STATE_DIR"), StringComparison.OrdinalIgnoreCase)

        Dim withoutNoHist As FileEngineManifest = Nothing
        Assert.True(FileEngineManifest.TryParse(BuildManifestJson(includeNoHist:=False), "C:\stub\filedo.exe", DateTime.UtcNow, withoutNoHist, err))
        Dim planWithout As FileEngineLaunchPlan = FileEngineIsolation.BuildLaunchPlan("copy", FileEngineBridge.BuildCopyArguments("C:\a", "C:\b", False, True), withoutNoHist, FileEngineBridge.DefaultIsolationOptions())
        Assert.Contains("--json", planWithout.Arguments)
        Assert.DoesNotContain("nohist", planWithout.Arguments)
    End Sub

    ' ------------------------------------------ Tier B preference & Tier A downgrade ----

    <Fact>
    Public Sub TierB_preferred_and_transparently_downgrades_to_TierA_before_mutation()
        Dim fakeExe As String = Path.Combine(_dir, "stub_tierb", "filedo.exe")
        Dim discEnv As New FakeDiscoveryEnvironment With {
            .ExePath = fakeExe,
            .ManifestJson = BuildManifestJson(includeNoHist:=True, includeServe:=True)
        }
        Dim failingSession As New FailingSessionFactory()
        Dim transport As New FakeProcessTransport With {
            .Handler = Function(req, ct)
                           Assert.Equal(_isolatedStateDir, req.EnvironmentVariables("FILEDO_STATE_DIR"))
                           Assert.Contains("--json", req.Arguments)
                           Assert.Contains("nohist", req.Arguments)
                           Return New FileEngineProcessOutput With {
                               .Started = True,
                               .ExitCode = 0,
                               .StandardOutput = "{""schemaVersion"":1,""command"":""delete"",""status"":""done"",""verdict"":""Done"",""exitCode"":0}"
                           }
                       End Function
        }

        FileEngineBridge.ConfigureForTests(
            discoveryEnvironment:=discEnv,
            tierATransport:=transport,
            sessionProcessFactory:=failingSession,
            isolation:=IsolatedOptions())

        Dim result As FileEngineExecutionResult = Nothing
        Assert.True(FileEngineBridge.TryDeleteFile(Path.Combine(_dir, "sample.txt"), permanent:=True, CancellationToken.None, result))
        Assert.True(result.Succeeded)
        Assert.True(failingSession.StartAttempts >= 1)
        Assert.Single(transport.Requests)
    End Sub

    ' ------------------------------------------- structured errors & zero raw leakage ----

    <Fact>
    Public Sub ToException_and_FailureText_map_busy_cancel_partial_and_standard_errors_without_raw_english()
        Const rawSecret As String = "RAW-FILEDO-ENGLISH-SECRET-DETAIL"

        Dim fileInUseRes As FileEngineExecutionResult = FileEngineFallbackPolicy.ClassifyOutcome(
            2, "{""schemaVersion"":1,""command"":""move"",""status"":""not-proven"",""verdict"":""Not proven"",""exitCode"":2,""reason"":""file-in-use"",""message"":""" & rawSecret & """}")
        Dim lockedEx As Exception = FileEngineBridge.ToException(fileInUseRes, "C:\locked.jpg", lookupHolders:=False)
        Assert.IsType(Of FileEngineOperationException)(lockedEx)
        Assert.Equal(PathFailure.PathFailureKind.Locked, PathFailure.Classify(lockedEx))
        Assert.DoesNotContain(rawSecret, FailureText.Describe(lockedEx))

        Dim busyContainerRes As FileEngineExecutionResult = FileEngineFallbackPolicy.ClassifyOutcome(
            24, "{""schemaVersion"":1,""command"":""move"",""status"":""refused"",""verdict"":""Not proven"",""exitCode"":24,""reason"":""container-busy"",""message"":""" & rawSecret & """}")
        Dim busyEx As Exception = FileEngineBridge.ToException(busyContainerRes, "C:\vault.fdd", lookupHolders:=False)
        Assert.IsType(Of FileEngineOperationException)(busyEx)
        Assert.Equal(PathFailure.PathFailureKind.Locked, PathFailure.Classify(busyEx))
        Assert.DoesNotContain(rawSecret, FailureText.Describe(busyEx))
        Dim containerKey As String = "Защищённый контейнер занят другой программой. Закройте её и повторите попытку."
        Dim validContainerTexts As New System.Collections.Generic.HashSet(Of String)(StringComparer.Ordinal) From {containerKey}
        For Each kv In Localization.All
            If kv.Key = containerKey Then
                For Each slot As String In kv.Value
                    validContainerTexts.Add(slot)
                Next
            End If
        Next
        Assert.Contains(FailureText.Describe(busyEx), validContainerTexts)

        Dim stoppedRes As FileEngineExecutionResult = FileEngineFallbackPolicy.ClassifyOutcome(
            16, "{""schemaVersion"":1,""command"":""copy"",""status"":""stopped"",""verdict"":""Stopped"",""exitCode"":16,""reason"":""cancelled"",""message"":""" & rawSecret & """}")
        Dim stoppedEx As Exception = FileEngineBridge.ToException(stoppedRes, "C:\src.jpg", lookupHolders:=False)
        Assert.IsType(Of OperationCanceledException)(stoppedEx)
        Assert.DoesNotContain(rawSecret, FailureText.Describe(stoppedEx))

        Dim partialRes As FileEngineExecutionResult = FileEngineFallbackPolicy.ClassifyOutcome(
            0, "{""schemaVersion"":1,""command"":""copy"",""status"":""done"",""verdict"":""Done"",""exitCode"":0,""message"":""" & rawSecret & """,""clashList"":[""C:\\dst\\a.jpg""],""failedList"":[""C:\\src\\b.jpg""]}")
        Assert.Equal(FileEngineOutcomeKind.PartialFailure, partialRes.OutcomeKind)
        Assert.False(partialRes.Succeeded)
        Assert.False(partialRes.ShouldFallback)
        Dim partialEx As Exception = FileEngineBridge.ToException(partialRes, "C:\src", lookupHolders:=False)
        Dim partialTyped As FileEngineOperationException = Assert.IsType(Of FileEngineOperationException)(partialEx)
        Assert.Equal(1L, partialTyped.ClashCount)
        Assert.Equal(1L, partialTyped.FailedCount)
        Assert.DoesNotContain(rawSecret, FailureText.Describe(partialEx))

        Dim deniedEx As Exception = FileEngineBridge.ToException(FileEngineFallbackPolicy.ClassifyOutcome(
            12, "{""schemaVersion"":1,""command"":""delete"",""status"":""refused"",""verdict"":""Not proven"",""exitCode"":12,""reason"":""access-denied"",""message"":""" & rawSecret & """}"), lookupHolders:=False)
        Assert.Equal(PathFailure.PathFailureKind.Denied, PathFailure.Classify(deniedEx))
        Assert.DoesNotContain(rawSecret, FailureText.Describe(deniedEx))

        Dim missingEx As Exception = FileEngineBridge.ToException(FileEngineFallbackPolicy.ClassifyOutcome(
            11, "{""schemaVersion"":1,""command"":""delete"",""status"":""refused"",""verdict"":""Not proven"",""exitCode"":11,""reason"":""target-missing"",""message"":""" & rawSecret & """}"), "C:\missing.jpg", lookupHolders:=False)
        Assert.Equal(PathFailure.PathFailureKind.Missing, PathFailure.Classify(missingEx))

        Dim noSpaceEx As Exception = FileEngineBridge.ToException(FileEngineFallbackPolicy.ClassifyOutcome(
            13, "{""schemaVersion"":1,""command"":""copy"",""status"":""refused"",""verdict"":""Not proven"",""exitCode"":13,""reason"":""no-space"",""message"":""" & rawSecret & """}"), lookupHolders:=False)
        Assert.Equal(FailureText.FailureCause.DiskFull, FailureText.CauseOf(noSpaceEx))

        Dim existsEx As Exception = FileEngineBridge.ToException(FileEngineFallbackPolicy.ClassifyOutcome(
            2, "{""schemaVersion"":1,""command"":""copy"",""status"":""not-proven"",""verdict"":""Not proven"",""exitCode"":2,""reason"":""incomplete"",""numbers"":{""keptFiles"":1},""message"":""" & rawSecret & """}"), lookupHolders:=False)
        Assert.Equal(PathFailure.PathFailureKind.Exists, PathFailure.Classify(existsEx))

        Dim badArgEx As Exception = FileEngineBridge.ToException(FileEngineFallbackPolicy.ClassifyOutcome(
            10, "{""schemaVersion"":1,""command"":""move"",""status"":""refused"",""verdict"":""Not proven"",""exitCode"":10,""reason"":""bad-argument"",""message"":""" & rawSecret & """}"), lookupHolders:=False)
        Assert.Equal(PathFailure.PathFailureKind.Invalid, PathFailure.Classify(badArgEx))

        Dim undoConflictEx As Exception = FileEngineBridge.ToException(FileEngineFallbackPolicy.ClassifyOutcome(
            2, "{""schemaVersion"":1,""command"":""undo"",""status"":""not-proven"",""verdict"":""Not proven"",""exitCode"":2,""reason"":""incomplete"",""numbers"":{""conflictCount"":1},""message"":""" & rawSecret & """}"), lookupHolders:=False)
        Assert.Equal(PathFailure.PathFailureKind.Exists, PathFailure.Classify(undoConflictEx))

        Dim undoLostEx As Exception = FileEngineBridge.ToException(FileEngineFallbackPolicy.ClassifyOutcome(
            2, "{""schemaVersion"":1,""command"":""undo"",""status"":""not-proven"",""verdict"":""Not proven"",""exitCode"":2,""reason"":""incomplete"",""numbers"":{""lostCount"":1},""message"":""" & rawSecret & """}"), "C:\gone.jpg", lookupHolders:=False)
        Assert.Equal(PathFailure.PathFailureKind.Missing, PathFailure.Classify(undoLostEx))
    End Sub

    <Fact>
    Public Sub FileInUse_uses_optional_holders_lookup_when_advertised_and_never_retries_in_process()
        Dim fakeExe As String = Path.Combine(_dir, "stub_holders", "filedo.exe")
        Dim discEnv As New FakeDiscoveryEnvironment With {
            .ExePath = fakeExe,
            .ManifestJson = BuildManifestJson(includeNoHist:=True, includeHolders:=True)
        }
        Dim transport As New FakeProcessTransport With {
            .Handler = Function(req, ct)
                           If req.Arguments.Count > 0 AndAlso req.Arguments(0) = "holders" Then
                               Return New FileEngineProcessOutput With {
                                   .Started = True,
                                   .ExitCode = 0,
                                   .StandardOutput = "{""schemaVersion"":1,""command"":""holders"",""status"":""done"",""verdict"":""Done"",""exitCode"":0,""data"":{""holders"":[{""pid"":1234,""name"":""MediaEditor.exe""}]}}"
                               }
                           End If
                           Return New FileEngineProcessOutput With {
                               .Started = True,
                               .ExitCode = 2,
                               .StandardOutput = "{""schemaVersion"":1,""command"":""delete"",""status"":""not-proven"",""verdict"":""Not proven"",""exitCode"":2,""reason"":""file-in-use"",""message"":""RAW-LOCK-TEXT""}"
                           }
                       End Function
        }
        FileEngineBridge.ConfigureForTests(discoveryEnvironment:=discEnv, tierATransport:=transport, isolation:=IsolatedOptions())

        Dim src As String = Path.Combine(_dir, "still_here.txt")
        File.WriteAllText(src, "keep")

        Dim ex As FileEngineOperationException = Assert.Throws(Of FileEngineOperationException)(Sub() FileManager.DeleteFileViaFileDo(src))
        Assert.Equal(FileEngineOutcomeKind.FileInUse, ex.OutcomeKind)
        Assert.Contains("MediaEditor.exe", ex.HolderNames)
        Assert.True(File.Exists(src))
        Dim described As String = FailureText.Describe(ex)
        Assert.Contains("MediaEditor.exe", described)
        Assert.DoesNotContain("RAW-LOCK-TEXT", described)
    End Sub

    <Fact>
    Public Sub TryUndoRun_classifies_restored_conflict_lost_failed_and_fallback_required()
        Dim fakeExe As String = Path.Combine(_dir, "stub_undo", "filedo.exe")
        Dim discEnv As New FakeDiscoveryEnvironment With {.ExePath = fakeExe}
        Dim responseJson As String = ""
        Dim responseExit As Integer = 0
        Dim started As Boolean = True
        Dim transport As New FakeProcessTransport With {
            .Handler = Function(req, ct)
                           Assert.Equal(_isolatedStateDir, req.EnvironmentVariables("FILEDO_STATE_DIR"))
                           Return New FileEngineProcessOutput With {.Started = started, .ExitCode = responseExit, .StandardOutput = responseJson, .FailureToken = If(started, "", "blocked")}
                       End Function
        }
        FileEngineBridge.ConfigureForTests(discoveryEnvironment:=discEnv, tierATransport:=transport, isolation:=IsolatedOptions())

        Dim u As FileEngineUndoResult = Nothing

        responseExit = 0
        responseJson = "{""schemaVersion"":1,""command"":""undo"",""status"":""done"",""verdict"":""Done"",""exitCode"":0,""numbers"":{""restoredCount"":1,""conflictCount"":0,""lostCount"":0,""failedCount"":0,""runId"":10}}"
        Assert.Equal(FileEngineUndoOutcomeKind.Restored, FileEngineBridge.TryUndoRun(10L, CancellationToken.None, u))
        Assert.Equal(1L, u.Restored)

        responseExit = 2
        responseJson = "{""schemaVersion"":1,""command"":""undo"",""status"":""not-proven"",""verdict"":""Not proven"",""exitCode"":2,""reason"":""incomplete"",""numbers"":{""restoredCount"":0,""conflictCount"":1,""lostCount"":0,""failedCount"":0,""runId"":10}}"
        Assert.Equal(FileEngineUndoOutcomeKind.Conflict, FileEngineBridge.TryUndoRun(10L, CancellationToken.None, u))
        Assert.Equal(1L, u.Conflict)

        responseExit = 2
        responseJson = "{""schemaVersion"":1,""command"":""undo"",""status"":""not-proven"",""verdict"":""Not proven"",""exitCode"":2,""reason"":""incomplete"",""numbers"":{""restoredCount"":0,""conflictCount"":0,""lostCount"":1,""failedCount"":0,""runId"":10}}"
        Assert.Equal(FileEngineUndoOutcomeKind.Lost, FileEngineBridge.TryUndoRun(10L, CancellationToken.None, u))
        Assert.Equal(1L, u.Lost)

        responseExit = 12
        responseJson = "{""schemaVersion"":1,""command"":""undo"",""status"":""refused"",""verdict"":""Not proven"",""exitCode"":12,""reason"":""access-denied"",""message"":""denied""}"
        Assert.Equal(FileEngineUndoOutcomeKind.Failed, FileEngineBridge.TryUndoRun(10L, CancellationToken.None, u))

        started = False
        Assert.Equal(FileEngineUndoOutcomeKind.FallbackRequired, FileEngineBridge.TryUndoRun(10L, CancellationToken.None, u))
        Assert.Equal(FileEngineUndoOutcomeKind.FallbackRequired, FileEngineBridge.TryUndoRun(0L, CancellationToken.None, u))
    End Sub

    ' ------------------------------------------- FMS_FILEDO_DISABLE=1 fallback parity ----

    <Fact>
    Public Sub Disabled_or_unstartable_filedo_falls_back_in_process_for_copy_move_delete_rename_hash_compare()
        Environment.SetEnvironmentVariable(FileEngineBridge.DisableEnvVar, "1")
        FileEngineBridge.ConfigureForTests(isolation:=IsolatedOptions())

        Dim src As String = Path.Combine(_dir, "src.txt")
        Dim copied As String = Path.Combine(_dir, "copied.txt")
        Dim moved As String = Path.Combine(_dir, "moved.txt")
        File.WriteAllText(src, "fallback payload")

        FileManager.CopyFileViaFileDo(src, copied, overwrite:=False)
        Assert.Equal("fallback payload", File.ReadAllText(copied))
        Assert.ThrowsAny(Of IOException)(Sub() FileManager.CopyFileViaFileDo(src, copied, overwrite:=False))

        FileManager.MoveFileViaFileDo(copied, moved, overwrite:=False)
        Assert.False(File.Exists(copied))
        Assert.Equal("fallback payload", File.ReadAllText(moved))

        Dim digest As Byte() = FileEngineBridge.ComputeFileSha256(moved)
        Dim expected As Byte() = SHA256.HashData(File.ReadAllBytes(moved))
        Assert.Equal(expected, digest)

        FileManager.DeleteFileViaFileDo(moved)
        Assert.False(File.Exists(moved))

        Dim leftDir As String = Path.Combine(_dir, "cmp_left")
        Dim rightDir As String = Path.Combine(_dir, "cmp_right")
        Directory.CreateDirectory(leftDir)
        Directory.CreateDirectory(rightDir)
        File.WriteAllText(Path.Combine(leftDir, "a.txt"), "same")
        File.WriteAllText(Path.Combine(rightDir, "a.txt"), "same")
        Assert.True(FileEngineBridge.CompareDirectories(leftDir, rightDir, byHash:=True))

        File.WriteAllText(Path.Combine(rightDir, "a.txt"), "diff")
        Assert.False(FileEngineBridge.CompareDirectories(leftDir, rightDir, byHash:=True))

        ' Quarantined / failed-to-start exe falls back identically.
        Environment.SetEnvironmentVariable(FileEngineBridge.DisableEnvVar, Nothing)
        Dim fakeExe As String = Path.Combine(_dir, "quarantined", "filedo.exe")
        FileEngineBridge.ConfigureForTests(
            discoveryEnvironment:=New FakeDiscoveryEnvironment With {.ExePath = fakeExe, .ProbeStarted = False},
            isolation:=IsolatedOptions())
        FileManager.CopyFileViaFileDo(src, copied, overwrite:=False)
        Assert.Equal("fallback payload", File.ReadAllText(copied))

        Dim renRunId As Long = 99L
        Dim renamed As String = FileManager.RenameFileViaFileDo(copied, "renamed.txt", renRunId, keepUndo:=True)
        Assert.Equal(0L, renRunId)
        Assert.True(File.Exists(renamed))

        Dim caseRenamed As String = FileManager.RenameFileViaFileDo(renamed, "RENAMED.txt", renRunId, keepUndo:=True)
        Assert.Equal(0L, renRunId)
        Assert.Equal("RENAMED.txt", Path.GetFileName(Directory.GetFiles(_dir, "renamed.txt")(0)))

        FileManager.UndoRenameViaFileDo(caseRenamed, renamed, 0L)
        Assert.Equal("renamed.txt", Path.GetFileName(Directory.GetFiles(_dir, "renamed.txt")(0)))

        Dim movedRunId As Long = 99L
        FileManager.MoveFileViaFileDo(renamed, moved, overwrite:=False, undoRunId:=movedRunId, keepUndo:=True)
        Assert.Equal(0L, movedRunId)
        FileManager.UndoMoveViaFileDo(moved, renamed, 0L)
        Assert.True(File.Exists(renamed))
        Assert.False(File.Exists(moved))

        Dim missingParentTarget As String = Path.Combine(_dir, "deleted_parent", "gone.txt")
        Assert.Equal(BinRestoreResult.SourceFolderGone, FileManager.RestoreFromBinViaFileDo(missingParentTarget, DateTime.UtcNow, missingParentTarget, 123L))

        Dim provider As New LocalProvider(Function() False)
        Dim dirA As String = Path.Combine(_dir, "dir_a")
        Dim dirB As String = Path.Combine(_dir, "dir_b")
        Directory.CreateDirectory(dirA)
        provider.Rename(dirA, dirB)
        Assert.False(Directory.Exists(dirA))
        Assert.True(Directory.Exists(dirB))
    End Sub

    ' ------------------------------------------------------------- live payload smoke ----

    <Fact>
    Public Sub Live_staged_filedo_executes_copy_move_delete_hash_and_compare_with_isolated_state()
        Dim exe As String = FindPayloadFileDo()
        If exe.Length = 0 Then Return

        FileEngineBridge.ConfigureForTests(isolation:=IsolatedOptions())

        Dim src As String = Path.Combine(_dir, "live_src.txt")
        Dim dst As String = Path.Combine(_dir, "live_dst.txt")
        Dim moved As String = Path.Combine(_dir, "live_moved.txt")
        File.WriteAllText(src, "live filedo verification", New UTF8Encoding(False))

        Dim copyRes As FileEngineExecutionResult = Nothing
        Assert.True(FileEngineBridge.TryCopyFile(src, dst, overwrite:=False, permanentReplace:=True, CancellationToken.None, copyRes, exe))
        Assert.True(copyRes.Succeeded)
        Assert.Equal("live filedo verification", File.ReadAllText(dst))

        Dim hashBytes As Byte() = Nothing
        Assert.True(FileEngineBridge.TryHashFileSha256(dst, CancellationToken.None, hashBytes, exe))
        Assert.Equal(SHA256.HashData(File.ReadAllBytes(dst)), hashBytes)

        Dim moveRes As FileEngineExecutionResult = Nothing
        Assert.True(FileEngineBridge.TryMoveFile(dst, moved, overwrite:=False, permanentReplace:=True, CancellationToken.None, moveRes, exe))
        Assert.True(moveRes.Succeeded)
        Assert.False(File.Exists(dst))
        Assert.True(File.Exists(moved))

        Dim delRes As FileEngineExecutionResult = Nothing
        Assert.True(FileEngineBridge.TryDeleteFile(moved, permanent:=True, CancellationToken.None, delRes, exe))
        Assert.True(delRes.Succeeded)
        Assert.False(File.Exists(moved))

        Dim d1 As String = Path.Combine(_dir, "live_cmp_1")
        Dim d2 As String = Path.Combine(_dir, "live_cmp_2")
        Directory.CreateDirectory(d1)
        Directory.CreateDirectory(d2)
        File.WriteAllText(Path.Combine(d1, "f.txt"), "equal")
        File.WriteAllText(Path.Combine(d2, "f.txt"), "equal")

        Dim equal As Boolean = False
        Dim cmpRes As FileEngineExecutionResult = Nothing
        Assert.True(FileEngineBridge.TryCompareDirectories(d1, d2, byHash:=True, CancellationToken.None, equal, cmpRes, exe))
        Assert.True(equal)

        File.WriteAllText(Path.Combine(d2, "f.txt"), "changed")
        Assert.True(FileEngineBridge.TryCompareDirectories(d1, d2, byHash:=True, CancellationToken.None, equal, cmpRes, exe))
        Assert.False(equal)
    End Sub

    <Fact>
    Public Sub Live_staged_filedo_executes_interactive_move_rename_case_only_recycle_delete_and_undo()
        Dim exe As String = FindPayloadFileDo()
        If exe.Length = 0 Then Return

        Environment.SetEnvironmentVariable(FileEngineBridge.OverrideEnvVar, exe)
        Try
            FileEngineBridge.ConfigureForTests(isolation:=IsolatedOptions())

            Dim src As String = Path.Combine(_dir, "sort_src.txt")
            Dim dst As String = Path.Combine(_dir, "sort_dst.txt")
            File.WriteAllText(src, "photo-new", New UTF8Encoding(False))
            File.WriteAllText(dst, "photo-old", New UTF8Encoding(False))

            Dim moveRunId As Long = 0L
            FileManager.MoveFileViaFileDo(src, dst, overwrite:=True, undoRunId:=moveRunId, keepUndo:=True)
            Assert.True(moveRunId > 0L)
            Assert.False(File.Exists(src))
            Assert.Equal("photo-new", File.ReadAllText(dst))

            FileManager.UndoMoveViaFileDo(dst, src, moveRunId)
            Assert.Equal("photo-new", File.ReadAllText(src))
            Assert.Equal("photo-old", File.ReadAllText(dst))

            Dim renRunId As Long = 0L
            Dim renamed As String = FileManager.RenameFileViaFileDo(src, "sort_renamed.txt", renRunId, keepUndo:=True)
            Assert.True(renRunId > 0L)
            Assert.True(File.Exists(renamed))
            Assert.False(File.Exists(src))

            FileManager.UndoRenameViaFileDo(renamed, src, renRunId)
            Assert.True(File.Exists(src))
            Assert.False(File.Exists(renamed))

            Dim caseRunId As Long = 0L
            Dim upper As String = FileManager.RenameFileViaFileDo(src, "SORT_SRC.txt", caseRunId, keepUndo:=True)
            Assert.Equal(0L, caseRunId)
            Assert.Equal("SORT_SRC.txt", Path.GetFileName(Directory.GetFiles(_dir, "sort_src.txt")(0)))
            FileManager.UndoRenameViaFileDo(upper, src, 0L)
            Assert.Equal("sort_src.txt", Path.GetFileName(Directory.GetFiles(_dir, "sort_src.txt")(0)))

            Dim delRunId As Long = 0L
            Dim sentAt As DateTime = DateTime.UtcNow
            Dim fellThrough As Boolean = FileManager.RecycleDeleteViaFileDo(src, sentAt, delRunId)
            Assert.False(fellThrough)
            Assert.True(delRunId > 0L)
            Assert.False(File.Exists(src))

            Assert.Equal(BinRestoreResult.Restored, FileManager.RestoreFromBinViaFileDo(src, sentAt, src, delRunId))
            Assert.Equal("photo-new", File.ReadAllText(src))

            Dim provider As New LocalProvider(Function() False)
            Dim folderA As String = Path.Combine(_dir, "live_folder_a")
            Dim folderB As String = Path.Combine(_dir, "live_folder_b")
            Directory.CreateDirectory(folderA)
            File.WriteAllText(Path.Combine(folderA, "inner.txt"), "inside")
            provider.Rename(folderA, folderB)
            Assert.False(Directory.Exists(folderA))
            Assert.True(File.Exists(Path.Combine(folderB, "inner.txt")))
        Finally
            Environment.SetEnvironmentVariable(FileEngineBridge.OverrideEnvVar, Nothing)
        End Try
    End Sub

End Class
#End If
