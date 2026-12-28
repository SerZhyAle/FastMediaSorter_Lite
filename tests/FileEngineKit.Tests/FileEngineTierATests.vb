Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System
Imports System.Collections.Generic
Imports System.IO
Imports System.Text
Imports System.Threading
Imports Sza.FileEngineKit
Imports Xunit

''' <summary>
''' Rung 1 unit tests for Tier A event tailer, stop-file/cancel semantics,
''' busy file &amp; holders lookup, isolated undo, and partial failure parsing
''' (WINDOWS-FILE-ENGINE v0.1 rules 8, 13-16).
''' </summary>
Public NotInheritable Class FileEngineTierATests
    Implements IDisposable

    Private ReadOnly _tempDir As String

    Public Sub New()
        _tempDir = Path.Combine(Path.GetTempPath(), "fms-fek-tiera-" & Guid.NewGuid().ToString("N"))
        Directory.CreateDirectory(_tempDir)
    End Sub

    Public Sub Dispose() Implements IDisposable.Dispose
        Try
            If Directory.Exists(_tempDir) Then Directory.Delete(_tempDir, recursive:=True)
        Catch
        End Try
    End Sub

    Private NotInheritable Class FakeDiscoveryEnv
        Implements IFileEngineDiscoveryEnvironment

        Public ExePath As String = "C:\Tools\filedo.exe"
        Public ManifestJson As String =
            "{""schemaVersion"":1,""product"":""FileDO"",""cliVersion"":""1.2""," &
            """families"":[{""name"":""target-first"",""operations"":[" &
            "{""name"":""copy"",""aliases"":[],""options"":[""--json"",""nohist""],""supportsJson"":true}," &
            "{""name"":""undo"",""aliases"":[],""options"":[""--json"",""nohist""],""supportsJson"":true}," &
            "{""name"":""holders"",""aliases"":[],""options"":[""--json"",""nohist""],""supportsJson"":true}" &
            "]}]}"

        Public Function GetEnvironmentVariable(name As String) As String Implements IFileEngineDiscoveryEnvironment.GetEnvironmentVariable
            If String.Equals(name, "FMS_FILEDO_EXE", StringComparison.OrdinalIgnoreCase) Then Return ExePath
            Return ""
        End Function

        Public Function FileExists(path As String) As Boolean Implements IFileEngineDiscoveryEnvironment.FileExists
            Return String.Equals(path, ExePath, StringComparison.OrdinalIgnoreCase)
        End Function

        Public Function GetLastWriteTimeUtc(path As String) As DateTime Implements IFileEngineDiscoveryEnvironment.GetLastWriteTimeUtc
            Return New DateTime(2026, 12, 26, 5, 0, 0, DateTimeKind.Utc)
        End Function

        Public Function ResolveFinalPath(path As String) As String Implements IFileEngineDiscoveryEnvironment.ResolveFinalPath
            Return path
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

    Private NotInheritable Class FakeTransport
        Implements IFileEngineProcessTransport

        Public LastRequest As FileEngineProcessRequest
        Public ResponseFactory As Func(Of FileEngineProcessRequest, CancellationToken, FileEngineProcessOutput)

        Public Function Execute(request As FileEngineProcessRequest, cancellationToken As CancellationToken) As FileEngineProcessOutput Implements IFileEngineProcessTransport.Execute
            LastRequest = request
            Return ResponseFactory(request, cancellationToken)
        End Function
    End Class

    <Fact>
    Public Sub EventTailerLeavesIncompleteLineAtByteOffsetUntilNewlineArrives()
        Dim eventsFile As String = Path.Combine(_tempDir, "stream.jsonl")
        Dim utf8 As New UTF8Encoding(False)
        Dim tailer As New FileEngineEventTailer(eventsFile)

        Dim firstHalf As String = "{""schemaVersion"":1,""kind"":""step"",""timestamp"":""2026-12-26T05:00:00Z"",""data"":{""name"":""copy"","
        File.WriteAllText(eventsFile, firstHalf, utf8)

        Dim poll1 As IReadOnlyList(Of FileEngineEvent) = tailer.Poll()
        Assert.Equal(0, poll1.Count)
        Assert.Equal(0L, tailer.ByteOffset)

        Dim secondHalf As String = """description"":""Copying""}}" & vbLf &
            "{""schemaVersion"":1,""kind"":""progress"",""timestamp"":""2026-12-26T05:00:01Z"",""data"":{""doneItems"":1,""totalItems"":0,""doneBytes"":512,""totalBytes"":0,""speedBps"":128.5,""secondsLeft"":4.2}}" & vbLf &
            "{""schemaVersion"":1,""kind"":""partial-next"","
        File.AppendAllText(eventsFile, secondHalf, utf8)

        Dim poll2 As IReadOnlyList(Of FileEngineEvent) = tailer.Poll()
        Assert.Equal(2, poll2.Count)
        Assert.Equal(FileEngineEventKind.[Step], poll2(0).Kind)
        Assert.Equal("copy", poll2(0).StepName)
        Assert.Equal(FileEngineEventKind.Progress, poll2(1).Kind)
        Assert.True(poll2(1).IsIndeterminate)
        Assert.Equal(128.5R, poll2(1).SpeedBps, 2)
        Assert.True(poll2(1).SecondsLeft.HasValue)
        Assert.Equal(4.2R, poll2(1).SecondsLeft.Value, 2)
        Assert.True(tailer.ByteOffset > 0L)

        Dim offsetBeforeTail As Long = tailer.ByteOffset
        Dim finishThird As String = """data"":{}}" & vbLf &
            "{""schemaVersion"":1,""kind"":""progress"",""timestamp"":""2026-12-26T05:00:02Z"",""data"":{""doneItems"":2,""totalItems"":2,""doneBytes"":1024,""totalBytes"":1024}}" & vbLf
        File.AppendAllText(eventsFile, finishThird, utf8)

        Dim poll3 As IReadOnlyList(Of FileEngineEvent) = tailer.Poll()
        Assert.Equal(2, poll3.Count)
        Assert.Equal(FileEngineEventKind.Unknown, poll3(0).Kind)
        Assert.False(poll3(1).IsIndeterminate)
        Assert.True(tailer.ByteOffset > offsetBeforeTail)
    End Sub

    <Theory>
    <InlineData("{""schemaVersion"":2,""kind"":""run""}")>
    <InlineData("{""schemaVersion"":""1"",""kind"":""run""}")>
    <InlineData("{""schemaVersion"":1.5,""kind"":""run""}")>
    Public Sub EventTailerRefusesHigherMajorOrNonIntegerSchemaVersion(badLine As String)
        Dim eventsFile As String = Path.Combine(_tempDir, "bad-" & Guid.NewGuid().ToString("N") & ".jsonl")
        File.WriteAllText(eventsFile, badLine & vbLf, New UTF8Encoding(False))

        Dim tailer As New FileEngineEventTailer(eventsFile)
        Dim polled As IReadOnlyList(Of FileEngineEvent) = tailer.Poll()

        Assert.Equal(0, polled.Count)
        Assert.True(tailer.Refused)
    End Sub

    <Fact>
    Public Sub CleanStopEndsStoppedWhileRecordedDefectBeforeStopStaysFailed()
        Dim stoppedEvt As New FileEngineEvent With {.Kind = FileEngineEventKind.Result, .VerdictRaw = "Stopped", .Verdict = FileEngineVerdict.Stopped}
        Dim failedEvt As New FileEngineEvent With {.Kind = FileEngineEventKind.Result, .VerdictRaw = "Failed", .Verdict = FileEngineVerdict.Failed}

        Assert.Equal(FileEngineVerdict.Stopped, FileEngineEventTailer.JudgeOutcome(16, stoppedEvt, refusedSchema:=False, stopRequested:=True))
        Assert.Equal(FileEngineVerdict.Failed, FileEngineEventTailer.JudgeOutcome(1, failedEvt, refusedSchema:=False, stopRequested:=True))
        Assert.Equal(FileEngineVerdict.NotProven, FileEngineEventTailer.JudgeOutcome(0, failedEvt, refusedSchema:=False, stopRequested:=False))
        Assert.Equal(FileEngineVerdict.NotProven, FileEngineEventTailer.JudgeOutcome(16, Nothing, refusedSchema:=False, stopRequested:=True))
        Assert.Equal(FileEngineVerdict.Stopped, FileEngineEventTailer.JudgeOutcome(0, stoppedEvt, refusedSchema:=False, stopRequested:=True, isRevealVerb:=True))

        Dim cleanStopRes As FileEngineExecutionResult = FileEngineFallbackPolicy.ClassifyOutcome(
            16, "", New FileEngineEvent() {stoppedEvt}, stopRequested:=True, verbHint:="copy")
        Assert.False(cleanStopRes.ShouldFallback)
        Assert.Equal(FileEngineOutcomeKind.Stopped, cleanStopRes.OutcomeKind)
        Assert.Equal(FileEngineVerdict.Stopped, cleanStopRes.Verdict)

        Dim defectStopRes As FileEngineExecutionResult = FileEngineFallbackPolicy.ClassifyOutcome(
            1, "", New FileEngineEvent() {failedEvt}, stopRequested:=True, verbHint:="check")
        Assert.False(defectStopRes.ShouldFallback)
        Assert.Equal(FileEngineOutcomeKind.OperationalFailure, defectStopRes.OutcomeKind)
        Assert.Equal(FileEngineVerdict.Failed, defectStopRes.Verdict)
    End Sub

    <Fact>
    Public Sub BusyFileAndContainerBusyDoNotFallbackAndHoldersLookupParsesEntries()
        Dim busyJson As String = "{""schemaVersion"":1,""command"":""move"",""status"":""not-proven"",""verdict"":""Not proven"",""exitCode"":2,""reason"":""file-in-use""}"
        Dim busyRes As FileEngineExecutionResult = FileEngineFallbackPolicy.ClassifyOutcome(2, busyJson)
        Assert.True(busyRes.IsBusyFile)
        Assert.Equal(FileEngineOutcomeKind.FileInUse, busyRes.OutcomeKind)
        Assert.False(busyRes.ShouldFallback)

        Dim containerBusyJson As String = "{""schemaVersion"":1,""command"":""vd mount"",""status"":""not-proven"",""verdict"":""Not proven"",""exitCode"":24,""reason"":""container-busy""}"
        Dim containerRes As FileEngineExecutionResult = FileEngineFallbackPolicy.ClassifyOutcome(24, containerBusyJson)
        Assert.True(containerRes.IsBusyFile)
        Assert.Equal(FileEngineOutcomeKind.ContainerBusy, containerRes.OutcomeKind)
        Assert.False(containerRes.ShouldFallback)

        Dim transport As New FakeTransport With {
            .ResponseFactory = Function(req, ct) New FileEngineProcessOutput With {
                .Started = True,
                .ExitCode = 0,
                .StandardOutput = "{""schemaVersion"":1,""command"":""holders"",""status"":""done"",""verdict"":""Done"",""exitCode"":0,""numbers"":{""checkedFiles"":1,""holderCount"":1},""data"":{""files"":1,""incomplete"":false,""truncated"":false,""holders"":[{""pid"":4242,""name"":""notepad.exe"",""exe"":""C:\\Windows\\notepad.exe"",""file"":""C:\\Work\\a.txt""}]}}"
            }
        }
        Dim runner As New FileEngineTierARunner(New FileEngineDiscovery(New FakeDiscoveryEnv()), transport)
        Dim holders As FileEngineHoldersResult = runner.LookupHolders("C:\Work\a.txt", maxFiles:=10)

        Assert.True(holders.Succeeded)
        Assert.False(holders.ShouldFallback)
        Assert.Equal(1L, holders.CheckedFiles)
        Assert.Equal(1L, holders.HolderCount)
        Assert.Single(holders.Holders)
        Assert.Equal(4242, holders.Holders(0).ProcessId)
        Assert.Equal("notepad.exe", holders.Holders(0).ProcessName)
        Assert.Contains("--max-files", transport.LastRequest.Arguments)
    End Sub

    <Fact>
    Public Sub IsolatedUndoParsesMetadataAndReusesStateDirAcrossAllOutcomes()
        Dim flatUndoJson As String = "{""schemaVersion"":1,""command"":""move"",""status"":""done"",""verdict"":""Done"",""exitCode"":0,""undoAvailable"":true,""undoRunId"":77}"
        Dim moveRes As FileEngineExecutionResult = FileEngineFallbackPolicy.ClassifyOutcome(0, flatUndoJson)
        Assert.True(moveRes.Succeeded)
        Assert.True(moveRes.UndoAvailable)
        Assert.Equal(77L, moveRes.UndoRunId)

        Dim nestedUndoJson As String = "{""schemaVersion"":1,""command"":""delete"",""status"":""done"",""verdict"":""Done"",""exitCode"":0,""undo"":{""available"":true,""storage"":""recycle-bin"",""runId"":88}}"
        Dim delRes As FileEngineExecutionResult = FileEngineFallbackPolicy.ClassifyOutcome(0, nestedUndoJson)
        Assert.True(delRes.UndoAvailable)
        Assert.Equal(88L, delRes.UndoRunId)
        Assert.Equal("recycle-bin", delRes.UndoStorage)

        Dim isolation As New FileEngineIsolationOptions With {
            .ProductName = "TestHost",
            .StateDirectory = "C:\Isolated\TestHost\filedo-state"
        }

        Dim transport As New FakeTransport()
        Dim runner As New FileEngineTierARunner(New FileEngineDiscovery(New FakeDiscoveryEnv()), transport)

        transport.ResponseFactory = Function(req, ct) New FileEngineProcessOutput With {
            .Started = True,
            .ExitCode = 0,
            .StandardOutput = "{""schemaVersion"":1,""command"":""undo"",""status"":""done"",""verdict"":""Done"",""exitCode"":0,""numbers"":{""restoredCount"":2,""conflictCount"":0,""lostCount"":0,""failedCount"":0}}"
        }
        Dim restored As FileEngineUndoResult = runner.Undo(77L, isolation)
        Assert.Equal(FileEngineUndoOutcomeKind.Restored, restored.Outcome)
        Assert.Equal(2L, restored.Restored)
        Assert.Equal("C:\Isolated\TestHost\filedo-state", transport.LastRequest.EnvironmentVariables(FileEngineIsolation.StateDirEnvVar))
        Assert.Contains("nohist", transport.LastRequest.Arguments)

        transport.ResponseFactory = Function(req, ct) New FileEngineProcessOutput With {
            .Started = True,
            .ExitCode = 2,
            .StandardOutput = "{""schemaVersion"":1,""command"":""undo"",""status"":""not-proven"",""verdict"":""Not proven"",""exitCode"":2,""reason"":""incomplete"",""numbers"":{""restoredCount"":1,""conflictCount"":1,""lostCount"":0,""failedCount"":0}}"
        }
        Dim conflict As FileEngineUndoResult = runner.Undo(77L, isolation)
        Assert.Equal(FileEngineUndoOutcomeKind.Conflict, conflict.Outcome)
        Assert.Equal(1L, conflict.Conflict)

        transport.ResponseFactory = Function(req, ct) New FileEngineProcessOutput With {
            .Started = True,
            .ExitCode = 2,
            .StandardOutput = "{""schemaVersion"":1,""command"":""undo"",""status"":""not-proven"",""verdict"":""Not proven"",""exitCode"":2,""reason"":""incomplete"",""numbers"":{""restoredCount"":0,""conflictCount"":0,""lostCount"":1,""failedCount"":0}}"
        }
        Dim lost As FileEngineUndoResult = runner.Undo(77L, isolation)
        Assert.Equal(FileEngineUndoOutcomeKind.Lost, lost.Outcome)
        Assert.Equal(1L, lost.Lost)

        transport.ResponseFactory = Function(req, ct) New FileEngineProcessOutput With {
            .Started = True,
            .ExitCode = 1,
            .StandardOutput = "{""schemaVersion"":1,""command"":""undo"",""status"":""failed"",""verdict"":""Failed"",""exitCode"":1,""numbers"":{""restoredCount"":0,""conflictCount"":0,""lostCount"":0,""failedCount"":1}}"
        }
        Dim failed As FileEngineUndoResult = runner.Undo(77L, isolation)
        Assert.Equal(FileEngineUndoOutcomeKind.Failed, failed.Outcome)
        Assert.Equal(1L, failed.Failed)
    End Sub

    <Fact>
    Public Sub PartialFailureParsesClashListFailedListAndCounts()
        Dim json As String =
            "{""schemaVersion"":1,""command"":""copy"",""status"":""failed"",""verdict"":""Failed"",""exitCode"":1,""reason"":""incomplete""," &
            """numbers"":{""copiedFiles"":3,""failedFiles"":1,""skippedFiles"":1}," &
            """data"":{""clashList"":[""C:\\Dst\\dup.txt"",{""path"":""C:\\Src\\c.txt"",""target"":""C:\\Dst\\c.txt"",""reason"":""exists""}]," &
            """failedList"":[{""path"":""C:\\Src\\locked.txt"",""reason"":""file-in-use""}]}}"

        Dim result As FileEngineExecutionResult = FileEngineFallbackPolicy.ClassifyOutcome(1, json)

        Assert.False(result.Succeeded)
        Assert.False(result.ShouldFallback)
        Assert.Equal(FileEngineOutcomeKind.PartialFailure, result.OutcomeKind)
        Assert.Equal(3L, result.Counts.CopiedFiles)
        Assert.Equal(1L, result.Counts.FailedFiles)
        Assert.Equal(1L, result.Counts.SkippedFiles)
        Assert.Equal(2, result.ClashList.Count)
        Assert.Equal("C:\Dst\dup.txt", result.ClashList(0).Path)
        Assert.Equal("exists", result.ClashList(1).Reason)
        Assert.Single(result.FailedList)
        Assert.Equal("C:\Src\locked.txt", result.FailedList(0).Path)
        Assert.Equal("file-in-use", result.FailedList(0).Reason)
    End Sub

End Class
