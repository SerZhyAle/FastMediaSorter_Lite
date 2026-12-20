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
Imports Xunit

<CollectionDefinition("FileDoCli", DisableParallelization:=True)>
Public Class FileDoCliCollection
End Class

''' <summary>
''' Unit tests for the shared FileDO CLI runner, JSON verdict parser, error mapping,
''' live filedo.exe batch operations and in-process fallbacks (FMSWIN-0976).
''' Whole-file #If Not NETFRAMEWORK: the net48 x86 fallback keeps in-process operations.
''' </summary>
<Collection("FileDoCli")>
Public Class FileDoCliTests
    Implements IDisposable

    Private ReadOnly _dir As String
    Private ReadOnly _savedLocate As Func(Of String)
    Private ReadOnly _savedRun As Func(Of String, IReadOnlyList(Of String), CancellationToken, FileDoCliVerdict)

    Public Sub New()
        _dir = Path.Combine(Path.GetTempPath(), "fms_filedo_cli_tests_" & Guid.NewGuid().ToString("N"))
        Directory.CreateDirectory(_dir)
        _savedLocate = FileDoCli.LocateExecutable
        _savedRun = FileDoCli.RunProcess
    End Sub

    Public Sub Dispose() Implements IDisposable.Dispose
        FileDoCli.LocateExecutable = _savedLocate
        FileDoCli.RunProcess = _savedRun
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

    ' ------------------------------------------------------------- argument builders ----

    <Fact>
    Public Sub Argument_builders_always_include_json_and_nohist()
        Dim copyArgs As IReadOnlyList(Of String) = FileDoCli.BuildCopyArguments("C:\a.txt", "C:\b.txt", overwrite:=True, permanentReplace:=True)
        Assert.Equal(Of String)(New String() {"copy", "C:\a.txt", "C:\b.txt", "--replace", "--permanent", "--json", "nohist"}, copyArgs)

        Dim moveArgs As IReadOnlyList(Of String) = FileDoCli.BuildMoveArguments("C:\a.txt", "C:\b.txt", overwrite:=False, permanentReplace:=True)
        Assert.Equal(Of String)(New String() {"move", "C:\a.txt", "C:\b.txt", "--yes", "--permanent", "--json", "nohist"}, moveArgs)

        Dim recycleDel As IReadOnlyList(Of String) = FileDoCli.BuildDeleteArguments("C:\a.txt", permanent:=False)
        Assert.Equal(Of String)(New String() {"delete", "C:\a.txt", "--yes", "--json", "nohist"}, recycleDel)

        Dim permDel As IReadOnlyList(Of String) = FileDoCli.BuildDeleteArguments("C:\a.txt", permanent:=True)
        Assert.Equal(Of String)(New String() {"delete", "C:\a.txt", "--yes", "--permanent", "--json", "nohist"}, permDel)

        Dim hashArgs As IReadOnlyList(Of String) = FileDoCli.BuildHashArguments("C:\a.txt")
        Assert.Equal(Of String)(New String() {"hash", "C:\a.txt", "--algo", "sha256", "--json", "nohist"}, hashArgs)

        Dim cmpArgs As IReadOnlyList(Of String) = FileDoCli.BuildCompareArguments("C:\d1", "C:\d2", byHash:=True)
        Assert.Equal(Of String)(New String() {"compare", "C:\d1", "C:\d2", "--strict", "--by-hash", "--json", "nohist"}, cmpArgs)

        Dim undoArgs As IReadOnlyList(Of String) = FileDoCli.BuildUndoArguments(42L)
        Assert.Equal(Of String)(New String() {"undo", "42", "--json", "nohist"}, undoArgs)
    End Sub

    ' ------------------------------------------------------------------ JSON parsing ----

    <Fact>
    Public Sub ParseResponse_reads_recycle_delete_verdict_and_undo_metadata()
        Dim json As String = "{""schemaVersion"":1,""command"":""delete"",""status"":""done"",""verdict"":""Done"",""exitCode"":0,""numbers"":{""deletedFiles"":1,""runId"":42},""undo"":{""available"":true,""storage"":""recycle-bin"",""runId"":42}}"
        Dim v As FileDoCliVerdict = FileDoCli.ParseResponse(0, json)

        Assert.True(v.Started)
        Assert.True(v.UsableAnswer)
        Assert.True(v.Succeeded)
        Assert.Equal("delete", v.Command)
        Assert.Equal("done", v.Status)
        Assert.Equal("Done", v.Verdict)
        Assert.Equal(1L, v.DeletedFiles)
        Assert.True(v.UndoAvailable)
        Assert.Equal("recycle-bin", v.UndoStorage)
        Assert.Equal(42L, v.UndoRunId)
    End Sub

    <Fact>
    Public Sub ParseResponse_reads_sha256_hash_and_compare_numbers()
        Dim hex As String = New String("a"c, 64)
        Dim hashJson As String = "{""schemaVersion"":1,""command"":""hash"",""status"":""done"",""verdict"":""Done"",""exitCode"":0,""data"":{""algorithm"":""sha256"",""hash"":""" & hex & """}}"
        Dim hv As FileDoCliVerdict = FileDoCli.ParseResponse(0, hashJson)
        Assert.True(hv.Succeeded)
        Assert.Equal(hex, hv.HashHex)

        Dim cmpJson As String = "{""schemaVersion"":1,""command"":""compare"",""status"":""defect"",""verdict"":""Failed"",""exitCode"":1,""reason"":""compare-differs"",""numbers"":{""differentFiles"":2,""onlyInSource"":1,""onlyInTarget"":0,""sameFiles"":3}}"
        Dim cv As FileDoCliVerdict = FileDoCli.ParseResponse(1, cmpJson)
        Assert.True(cv.UsableAnswer)
        Assert.False(cv.Succeeded)
        Assert.Equal("compare-differs", cv.Reason)
        Assert.Equal(2L, cv.DifferentFiles)
        Assert.Equal(1L, cv.OnlyInSource)
        Assert.Equal(3L, cv.SameFiles)
    End Sub

    <Fact>
    Public Sub ParseResponse_rejects_malformed_json_and_exit_code_mismatch()
        Dim bad As FileDoCliVerdict = FileDoCli.ParseResponse(0, "not json at all")
        Assert.True(bad.Started)
        Assert.False(bad.UsableAnswer)
        Assert.False(bad.Succeeded)

        Dim mismatch As FileDoCliVerdict = FileDoCli.ParseResponse(1, "{""schemaVersion"":1,""command"":""copy"",""status"":""done"",""verdict"":""Done"",""exitCode"":0}")
        Assert.False(mismatch.UsableAnswer)
        Assert.False(mismatch.Succeeded)
    End Sub

    <Fact>
    Public Sub TryUndoRun_classifies_restored_conflict_lost_failed_and_unavailable()
        FileDoCli.LocateExecutable = Function() Path.Combine(_dir, "fake_filedo.exe")

        FileDoCli.RunProcess = Function(exe, args, ct) FileDoCli.ParseResponse(0, "{""schemaVersion"":1,""command"":""undo"",""status"":""done"",""verdict"":""Done"",""exitCode"":0,""numbers"":{""restoredCount"":1,""conflictCount"":0,""lostCount"":0,""failedCount"":0,""runId"":10}}")
        Dim v As FileDoCliVerdict = Nothing
        Assert.Equal(FileDoUndoOutcome.Restored, FileDoCli.TryUndoRun(10L, CancellationToken.None, v))
        Assert.Equal(1L, v.UndoRestoredCount)

        FileDoCli.RunProcess = Function(exe, args, ct) FileDoCli.ParseResponse(2, "{""schemaVersion"":1,""command"":""undo"",""status"":""not-proven"",""verdict"":""Not proven"",""exitCode"":2,""reason"":""incomplete"",""numbers"":{""restoredCount"":0,""conflictCount"":1,""lostCount"":0,""failedCount"":0,""runId"":10}}")
        Assert.Equal(FileDoUndoOutcome.Conflict, FileDoCli.TryUndoRun(10L, CancellationToken.None, v))
        Assert.Equal(1L, v.UndoConflictCount)

        FileDoCli.RunProcess = Function(exe, args, ct) FileDoCli.ParseResponse(2, "{""schemaVersion"":1,""command"":""undo"",""status"":""not-proven"",""verdict"":""Not proven"",""exitCode"":2,""reason"":""incomplete"",""numbers"":{""restoredCount"":0,""conflictCount"":0,""lostCount"":1,""failedCount"":0,""runId"":10}}")
        Assert.Equal(FileDoUndoOutcome.Lost, FileDoCli.TryUndoRun(10L, CancellationToken.None, v))
        Assert.Equal(1L, v.UndoLostCount)

        FileDoCli.RunProcess = Function(exe, args, ct) FileDoCli.ParseResponse(12, "{""schemaVersion"":1,""command"":""undo"",""status"":""refused"",""verdict"":""Not proven"",""exitCode"":12,""reason"":""access-denied"",""message"":""denied""}")
        Assert.Equal(FileDoUndoOutcome.Failed, FileDoCli.TryUndoRun(10L, CancellationToken.None, v))

        FileDoCli.RunProcess = Function(exe, args, ct) FileDoCliVerdict.NotStarted("Win32Exception")
        Assert.Equal(FileDoUndoOutcome.Unavailable, FileDoCli.TryUndoRun(10L, CancellationToken.None, v))
        Assert.Equal(FileDoUndoOutcome.Unavailable, FileDoCli.TryUndoRun(0L, CancellationToken.None, v))
    End Sub

    ' ------------------------------------------------------------- exception mapping ----

    <Fact>
    Public Sub ToException_maps_filedo_reasons_to_path_failure_categories()
        Dim locked As Exception = FileDoCli.ToException(New FileDoCliVerdict With {.ProcessExitCode = 2, .Reason = "file-in-use", .Message = "locked"})
        Assert.Equal(PathFailure.PathFailureKind.Locked, PathFailure.Classify(locked))

        Dim exists As Exception = FileDoCli.ToException(New FileDoCliVerdict With {.ProcessExitCode = 2, .Reason = "incomplete", .KeptFiles = 1, .Message = "kept"})
        Assert.Equal(PathFailure.PathFailureKind.Exists, PathFailure.Classify(exists))

        Dim denied As Exception = FileDoCli.ToException(New FileDoCliVerdict With {.ProcessExitCode = 12, .Reason = "access-denied", .Message = "denied"})
        Assert.Equal(PathFailure.PathFailureKind.Denied, PathFailure.Classify(denied))

        Dim missing As Exception = FileDoCli.ToException(New FileDoCliVerdict With {.ProcessExitCode = 11, .Reason = "target-missing", .Message = "missing"}, "C:\missing.jpg")
        Assert.Equal(PathFailure.PathFailureKind.Missing, PathFailure.Classify(missing))

        Dim noSpace As Exception = FileDoCli.ToException(New FileDoCliVerdict With {.ProcessExitCode = 13, .Reason = "no-space", .Message = "full"})
        Assert.IsType(Of IOException)(noSpace)
        Assert.Equal(&H70, noSpace.HResult And &HFFFF)
        Assert.Equal(FailureText.FailureCause.DiskFull, FailureText.CauseOf(noSpace))

        Dim undoConflict As Exception = FileDoCli.ToException(New FileDoCliVerdict With {.ProcessExitCode = 2, .Reason = "incomplete", .UndoConflictCount = 1, .Message = "conflict"})
        Assert.Equal(PathFailure.PathFailureKind.Exists, PathFailure.Classify(undoConflict))

        Dim undoLost As Exception = FileDoCli.ToException(New FileDoCliVerdict With {.ProcessExitCode = 2, .Reason = "incomplete", .UndoLostCount = 1, .Message = "lost"}, "C:\gone.jpg")
        Assert.Equal(PathFailure.PathFailureKind.Missing, PathFailure.Classify(undoLost))

        Dim protectedTarget As Exception = FileDoCli.ToException(New FileDoCliVerdict With {.ProcessExitCode = 12, .Reason = "protected-target", .Message = "protected"})
        Assert.Equal(PathFailure.PathFailureKind.Denied, PathFailure.Classify(protectedTarget))

        Dim badArg As Exception = FileDoCli.ToException(New FileDoCliVerdict With {.ProcessExitCode = 10, .Reason = "bad-argument", .Message = "bad path"})
        Assert.Equal(PathFailure.PathFailureKind.Invalid, PathFailure.Classify(badArg))

        Dim stopped As Exception = FileDoCli.ToException(New FileDoCliVerdict With {.ProcessExitCode = 16, .Status = "stopped", .Message = "stopped"})
        Assert.IsType(Of OperationCanceledException)(stopped)
    End Sub

    ' ------------------------------------------------------------ in-process fallback ----

    <Fact>
    Public Sub Missing_or_unstartable_filedo_falls_back_in_process_for_copy_move_delete_hash_compare()
        FileDoCli.LocateExecutable = Function() ""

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

        Dim digest As Byte() = FileDoCli.ComputeFileSha256(moved)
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
        Assert.True(FileDoCli.CompareDirectories(leftDir, rightDir, byHash:=True))

        File.WriteAllText(Path.Combine(rightDir, "a.txt"), "diff")
        Assert.False(FileDoCli.CompareDirectories(leftDir, rightDir, byHash:=True))

        ' Quarantined / failed-to-start exe falls back identically.
        FileDoCli.LocateExecutable = Function() Path.Combine(_dir, "quarantined_filedo.exe")
        FileDoCli.RunProcess = Function(exe, args, ct) FileDoCliVerdict.NotStarted("Win32Exception")
        FileManager.CopyFileViaFileDo(src, copied, overwrite:=False)
        Assert.Equal("fallback payload", File.ReadAllText(copied))

        ' Interactive rename (including case-only), undo move/rename, restore parent-missing check, and directory rename fall back cleanly.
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
    Public Sub Live_staged_filedo_executes_copy_move_delete_hash_and_compare_with_json()
        Dim exe As String = FindPayloadFileDo()
        If exe.Length = 0 Then Return

        FileDoCli.LocateExecutable = Function() exe
        FileDoCli.RunProcess = AddressOf FileDoCli.ExecuteProcess

        Dim src As String = Path.Combine(_dir, "live_src.txt")
        Dim dst As String = Path.Combine(_dir, "live_dst.txt")
        Dim moved As String = Path.Combine(_dir, "live_moved.txt")
        File.WriteAllText(src, "live filedo verification", New UTF8Encoding(False))

        Dim copyVerdict As FileDoCliVerdict = Nothing
        Assert.True(FileDoCli.TryCopyFile(src, dst, overwrite:=False, permanentReplace:=True, CancellationToken.None, copyVerdict, exe))
        Assert.True(copyVerdict.Succeeded)
        Assert.Equal("live filedo verification", File.ReadAllText(dst))

        Dim hashBytes As Byte() = Nothing
        Assert.True(FileDoCli.TryHashFileSha256(dst, CancellationToken.None, hashBytes, exe))
        Assert.Equal(SHA256.HashData(File.ReadAllBytes(dst)), hashBytes)

        Dim moveVerdict As FileDoCliVerdict = Nothing
        Assert.True(FileDoCli.TryMoveFile(dst, moved, overwrite:=False, permanentReplace:=True, CancellationToken.None, moveVerdict, exe))
        Assert.True(moveVerdict.Succeeded)
        Assert.False(File.Exists(dst))
        Assert.True(File.Exists(moved))

        Dim delVerdict As FileDoCliVerdict = Nothing
        Assert.True(FileDoCli.TryDeleteFile(moved, permanent:=True, CancellationToken.None, delVerdict, exe))
        Assert.True(delVerdict.Succeeded)
        Assert.False(File.Exists(moved))

        Dim d1 As String = Path.Combine(_dir, "live_cmp_1")
        Dim d2 As String = Path.Combine(_dir, "live_cmp_2")
        Directory.CreateDirectory(d1)
        Directory.CreateDirectory(d2)
        File.WriteAllText(Path.Combine(d1, "f.txt"), "equal")
        File.WriteAllText(Path.Combine(d2, "f.txt"), "equal")

        Dim equal As Boolean = False
        Dim cmpVerdict As FileDoCliVerdict = Nothing
        Assert.True(FileDoCli.TryCompareDirectories(d1, d2, byHash:=True, CancellationToken.None, equal, cmpVerdict, exe))
        Assert.True(equal)

        File.WriteAllText(Path.Combine(d2, "f.txt"), "changed")
        Assert.True(FileDoCli.TryCompareDirectories(d1, d2, byHash:=True, CancellationToken.None, equal, cmpVerdict, exe))
        Assert.False(equal)
    End Sub

    <Fact>
    Public Sub Live_staged_filedo_executes_interactive_move_rename_case_only_recycle_delete_and_undo()
        Dim exe As String = FindPayloadFileDo()
        If exe.Length = 0 Then Return

        FileDoCli.LocateExecutable = Function() exe
        FileDoCli.RunProcess = AddressOf FileDoCli.ExecuteProcess

        ' 1. Interactive move + FileDO undo runId (including overwrite restoring both files).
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

        ' 2. Interactive rename + FileDO undo runId, plus two-step case-only rename.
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

        ' 3. Interactive Recycle Bin delete + FileDO undo runId restore.
        Dim delRunId As Long = 0L
        Dim sentAt As DateTime = DateTime.UtcNow
        Dim fellThrough As Boolean = FileManager.RecycleDeleteViaFileDo(src, sentAt, delRunId)
        Assert.False(fellThrough)
        Assert.True(delRunId > 0L)
        Assert.False(File.Exists(src))

        Assert.Equal(BinRestoreResult.Restored, FileManager.RestoreFromBinViaFileDo(src, sentAt, src, delRunId))
        Assert.Equal("photo-new", File.ReadAllText(src))

        ' 4. File-manager LocalProvider directory rename through FileDO.
        Dim provider As New LocalProvider(Function() False)
        Dim folderA As String = Path.Combine(_dir, "live_folder_a")
        Dim folderB As String = Path.Combine(_dir, "live_folder_b")
        Directory.CreateDirectory(folderA)
        File.WriteAllText(Path.Combine(folderA, "inner.txt"), "inside")
        provider.Rename(folderA, folderB)
        Assert.False(Directory.Exists(folderA))
        Assert.True(File.Exists(Path.Combine(folderB, "inner.txt")))
    End Sub

End Class
#End If
