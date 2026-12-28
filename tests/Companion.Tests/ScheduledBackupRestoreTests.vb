Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.IO
Imports System.IO.Compression
Imports System.Text
Imports System.Threading
Imports FastMediaSorterCompanion
Imports Sza.FileEngineKit
Imports Xunit

''' <summary>
''' Unit facts for local scheduled backup copy discovery, pre-flight safety validation, FileDO restore
''' command-line/event classification, and localized messages (ticket FMSWIN-0824).
''' </summary>
<Collection(ScheduledCollection.Name)>
Public Class ScheduledBackupRestoreTests

    Private Shared Function TempFolder() As String
        Dim folder As String = Path.Combine(Path.GetTempPath(), "fms-restore-test-" & Guid.NewGuid().ToString("N"))
        Directory.CreateDirectory(folder)
        Return folder
    End Function

    Private Shared Function LocalBackupOp(Optional id As String = "0123456789abcdef0123456789abcdef",
                                           Optional retention As BackupRetentionMode = BackupRetentionMode.Generations,
                                           Optional sealed As Boolean = False,
                                           Optional source As String = "D:\Work\Photos",
                                           Optional destination As String = "E:\Backups\Photos") As ScheduledOperation
        Return New ScheduledOperation With {
            .Id = id,
            .Name = "Photos backup",
            .Action = ScheduledAction.Backup,
            .BackupRetention = retention,
            .BackupKeepCount = 5,
            .BackupKeepDays = 7,
            .BackupKeepMonthly = True,
            .BackupSealed = sealed,
            .Source = New ScheduledLocation With {.Kind = ScheduledLocationKind.Path, .Path = source},
            .Destination = New ScheduledLocation With {.Kind = ScheduledLocationKind.Path, .Path = destination}}
    End Function

    Private Shared Sub WriteValidZip(archivePath As String, ParamArray files As String())
        Using stream As New FileStream(archivePath, FileMode.Create, FileAccess.ReadWrite, FileShare.None)
            Using zip As New ZipArchive(stream, ZipArchiveMode.Create)
                For Each name As String In files
                    Dim entry As ZipArchiveEntry = zip.CreateEntry(name)
                    Using writer As New StreamWriter(entry.Open(), Encoding.UTF8)
                        writer.Write("content-" & name)
                    End Using
                Next
            End Using
        End Using
    End Sub

    ' --- policy & command gating ------------------------------------------------------------------

    <Fact, Trait("Kind", "Unit")>
    Public Sub Policy_allows_only_idle_unsealed_local_backup_operations()
        Dim okGen As ScheduledCommandState = ScheduledBackupRestorePolicy.CheckOperation(LocalBackupOp(), False, False)
        Assert.True(okGen.Enabled)
        Assert.Equal("", okGen.Reason)

        Dim okDated As ScheduledCommandState = ScheduledBackupRestorePolicy.CheckOperation(
            LocalBackupOp(retention:=BackupRetentionMode.Dated), False, False)
        Assert.True(okDated.Enabled)

        Dim copyOp As ScheduledOperation = LocalBackupOp()
        copyOp.Action = ScheduledAction.Copy
        Assert.False(ScheduledBackupRestorePolicy.CheckOperation(copyOp, False, False).Enabled)

        Dim sealedOp As ScheduledOperation = LocalBackupOp(sealed:=True)
        Assert.False(ScheduledBackupRestorePolicy.CheckOperation(sealedOp, False, False).Enabled)

        Dim uncOp As ScheduledOperation = LocalBackupOp(destination:="\\nas\backups\photos")
        Assert.False(ScheduledBackupRestorePolicy.CheckOperation(uncOp, False, False).Enabled)

        Dim resOp As ScheduledOperation = LocalBackupOp()
        resOp.Destination = New ScheduledLocation With {.Kind = ScheduledLocationKind.Resource, .ResourceId = "r1", .Path = "/bak"}
        Assert.False(ScheduledBackupRestorePolicy.CheckOperation(resOp, False, False).Enabled)

        Assert.False(ScheduledBackupRestorePolicy.CheckOperation(LocalBackupOp(), True, False).Enabled)
        Assert.False(ScheduledBackupRestorePolicy.CheckOperation(LocalBackupOp(), False, True).Enabled)

        Dim invalidOp As ScheduledOperation = LocalBackupOp()
        invalidOp.Halt = ScheduledHalt.InvalidDefinition
        Dim invalidState As ScheduledCommandState = ScheduledCommandPolicy.[For](
            ScheduledPageCommand.RestoreBackup,
            ScheduledListRows.Build({New ScheduledOperationState(invalidOp, False, False)}, False, True, DateTime.Now)(0),
            Array.Empty(Of ScheduledListRow)(), True, False)
        Assert.False(invalidState.Enabled)
        Assert.Equal(ScheduledText.IssueText(New ScheduledIssue(ScheduledIssueCode.DefinitionUnreadable)), invalidState.Reason)
    End Sub

    ' --- discovery & ordering ---------------------------------------------------------------------

    <Fact, Trait("Kind", "Unit")>
    Public Sub Scan_lists_numbered_generations_newest_first_and_ignores_unrelated_files()
        Dim root As String = TempFolder()
        Try
            Dim op As ScheduledOperation = LocalBackupOp(source:=Path.Combine(root, "Source"), destination:=Path.Combine(root, "Dest"))
            Directory.CreateDirectory(op.Destination.Path)
            Dim stem As String = op.BackupStem

            Dim gen1 As String = Path.Combine(op.Destination.Path, BackupCommandLine.GenerationName(stem, 1, False))
            Dim gen2 As String = Path.Combine(op.Destination.Path, BackupCommandLine.GenerationName(stem, 2, False))
            Dim sealedGen As String = Path.Combine(op.Destination.Path, BackupCommandLine.GenerationName(stem, 3, True))
            Dim otherStem As String = Path.Combine(op.Destination.Path, "Other_001.zip")
            Dim subDir As String = Path.Combine(op.Destination.Path, BackupCommandLine.GenerationName(stem, 4, False))

            WriteValidZip(gen1, "a.txt")
            WriteValidZip(gen2, "a.txt", "b.txt")
            File.WriteAllText(sealedGen, "sealed")
            WriteValidZip(otherStem, "other.txt")
            Directory.CreateDirectory(subDir)

            File.SetLastWriteTimeUtc(gen1, New DateTime(2026, 11, 20, 8, 0, 0, DateTimeKind.Utc))
            File.SetLastWriteTimeUtc(gen2, New DateTime(2026, 11, 22, 8, 0, 0, DateTimeKind.Utc))

            Dim scan As ScheduledBackupScanResult = ScheduledBackupCopies.Scan(op)
            Assert.False(scan.DestinationMissing)
            Assert.Equal("", scan.ScanErrorCode)
            Assert.Equal(2, scan.Copies.Count)
            Assert.Equal(2, scan.Copies(0).GenerationNumber)
            Assert.Equal(1, scan.Copies(1).GenerationNumber)
            Assert.Equal(gen2, scan.Copies(0).FullPath)
        Finally
            Directory.Delete(root, True)
        End Try
    End Sub

    <Fact, Trait("Kind", "Unit")>
    Public Sub Scan_lists_dated_copies_by_filename_timestamp_newest_first()
        Dim root As String = TempFolder()
        Try
            Dim op As ScheduledOperation = LocalBackupOp(
                retention:=BackupRetentionMode.Dated,
                source:=Path.Combine(root, "Source"),
                destination:=Path.Combine(root, "Dest"))
            Directory.CreateDirectory(op.Destination.Path)
            Dim stem As String = op.BackupStem

            Dim older As String = Path.Combine(op.Destination.Path, BackupCommandLine.DatedArchiveName(stem, New DateTime(2026, 11, 10, 9, 0, 0), False))
            Dim newer As String = Path.Combine(op.Destination.Path, BackupCommandLine.DatedArchiveName(stem, New DateTime(2026, 11, 25, 9, 0, 0), False))
            Dim badStamp As String = Path.Combine(op.Destination.Path, stem & "-9999999999.zip")

            WriteValidZip(older, "old.txt")
            WriteValidZip(newer, "new.txt")
            File.WriteAllText(badStamp, "ignored")

            Dim scan As ScheduledBackupScanResult = ScheduledBackupCopies.Scan(op)
            Assert.Equal(2, scan.Copies.Count)
            Assert.Equal(Path.GetFileName(newer), scan.Copies(0).FileName)
            Assert.Equal(Path.GetFileName(older), scan.Copies(1).FileName)
            Assert.Equal(Path.GetFileName(older), ScheduledBackupCopies.MatchPreferredFileName(scan.Copies, older))
            Assert.Equal(Path.GetFileName(newer), ScheduledBackupCopies.MatchPreferredFileName(scan.Copies, ""))
        Finally
            Directory.Delete(root, True)
        End Try
    End Sub

    <Fact, Trait("Kind", "Unit")>
    Public Sub Scan_handles_missing_and_empty_destination_folders()
        Dim root As String = TempFolder()
        Try
            Dim missingDest As String = Path.Combine(root, "DoesNotExist")
            Dim missingOp As ScheduledOperation = LocalBackupOp(destination:=missingDest)
            Dim missingScan As ScheduledBackupScanResult = ScheduledBackupCopies.Scan(missingOp)
            Assert.True(missingScan.DestinationMissing)
            Assert.Empty(missingScan.Copies)
            Assert.Contains("5", ScheduledBackupRestoreText.EmptyStateMessage(missingScan, missingOp))

            Directory.CreateDirectory(missingDest)
            Dim datedOp As ScheduledOperation = LocalBackupOp(retention:=BackupRetentionMode.Dated, destination:=missingDest)
            Dim emptyScan As ScheduledBackupScanResult = ScheduledBackupCopies.Scan(datedOp)
            Assert.False(emptyScan.DestinationMissing)
            Assert.Empty(emptyScan.Copies)
            Assert.Contains("7", ScheduledBackupRestoreText.EmptyStateMessage(emptyScan, datedOp))
        Finally
            Directory.Delete(root, True)
        End Try
    End Sub

    ' --- pre-flight safety validation -------------------------------------------------------------

    <Fact, Trait("Kind", "Unit")>
    Public Sub Validator_refuses_unsafe_or_corrupt_inputs_without_touching_files()
        Dim root As String = TempFolder()
        Try
            Dim srcFolder As String = Path.Combine(root, "LiveSource")
            Dim dstFolder As String = Path.Combine(root, "Backups")
            Directory.CreateDirectory(srcFolder)
            Directory.CreateDirectory(dstFolder)
            Dim op As ScheduledOperation = LocalBackupOp(source:=srcFolder, destination:=dstFolder)

            Dim validZip As String = Path.Combine(dstFolder, "Photos_001.zip")
            WriteValidZip(validZip, "photo.jpg")
            Dim copy As New ScheduledBackupCopy With {.FileName = "Photos_001.zip", .FullPath = validZip}

            Dim prot As New ProtectedFolders(New String() {Path.Combine(root, "ProtectedTree")}, Array.Empty(Of String)())

            Dim noFileDo As BackupRestoreValidationResult = ScheduledBackupRestoreValidator.ValidateAll(
                op, copy, Path.Combine(root, "Out"), False, prot)
            Assert.False(noFileDo.Ok)
            Assert.Equal(BackupRestoreFailureCode.FileDoMissing, noFileDo.Code)

            Dim noCopy As BackupRestoreValidationResult = ScheduledBackupRestoreValidator.ValidateAll(
                op, Nothing, Path.Combine(root, "Out"), True, prot)
            Assert.False(noCopy.Ok)
            Assert.Equal(BackupRestoreFailureCode.CopyNotSelected, noCopy.Code)

            Assert.Equal(BackupRestoreFailureCode.TargetMissing,
                         ScheduledBackupRestoreValidator.ValidateAll(op, copy, "   ", True, prot).Code)
            Assert.Equal(BackupRestoreFailureCode.TargetNotLocal,
                         ScheduledBackupRestoreValidator.ValidateAll(op, copy, "\\server\share\out", True, prot).Code)
            Assert.Equal(BackupRestoreFailureCode.TargetProtected,
                         ScheduledBackupRestoreValidator.ValidateAll(op, copy, Path.Combine(root, "ProtectedTree", "Sub"), True, prot).Code)
            Assert.Equal(BackupRestoreFailureCode.TargetInsideSource,
                         ScheduledBackupRestoreValidator.ValidateAll(op, copy, Path.Combine(srcFolder, "Sub"), True, prot).Code)

            Dim existingFile As String = Path.Combine(root, "existing.txt")
            File.WriteAllText(existingFile, "keep")
            Assert.Equal(BackupRestoreFailureCode.TargetIsFile,
                         ScheduledBackupRestoreValidator.ValidateAll(op, copy, existingFile, True, prot).Code)

            Dim nonEmpty As String = Path.Combine(root, "Occupied")
            Directory.CreateDirectory(nonEmpty)
            Dim sentinel As String = Path.Combine(nonEmpty, "keep.txt")
            File.WriteAllText(sentinel, "untouched")
            Dim nonEmptyRes As BackupRestoreValidationResult = ScheduledBackupRestoreValidator.ValidateAll(
                op, copy, nonEmpty, True, prot)
            Assert.False(nonEmptyRes.Ok)
            Assert.Equal(BackupRestoreFailureCode.TargetNotEmpty, nonEmptyRes.Code)
            Assert.Equal("untouched", File.ReadAllText(sentinel))

            Assert.Equal(BackupRestoreFailureCode.TargetParentMissing,
                         ScheduledBackupRestoreValidator.ValidateAll(op, copy, Path.Combine(root, "NoParent", "Target"), True, prot).Code)

            Dim corruptZip As String = Path.Combine(dstFolder, "Corrupt.zip")
            File.WriteAllText(corruptZip, "not-a-zip")
            Dim corruptCopy As New ScheduledBackupCopy With {.FileName = "Corrupt.zip", .FullPath = corruptZip}
            Assert.Equal(BackupRestoreFailureCode.ArchiveDamaged,
                         ScheduledBackupRestoreValidator.ValidateAll(op, corruptCopy, Path.Combine(root, "FreshNew"), True, prot).Code)

            Dim missingCopy As New ScheduledBackupCopy With {.FileName = "Missing.zip", .FullPath = Path.Combine(dstFolder, "Missing.zip")}
            Assert.Equal(BackupRestoreFailureCode.ArchiveMissing,
                         ScheduledBackupRestoreValidator.ValidateAll(op, missingCopy, Path.Combine(root, "FreshNew"), True, prot).Code)

            ' Empty existing folder and new folder inside existing parent both pass.
            Dim emptyDir As String = Path.Combine(root, "EmptyTarget")
            Directory.CreateDirectory(emptyDir)
            Assert.True(ScheduledBackupRestoreValidator.ValidateAll(op, copy, emptyDir, True, prot).Ok)
            Assert.True(ScheduledBackupRestoreValidator.ValidateAll(op, copy, Path.Combine(root, "NewFolder"), True, prot).Ok)
        Finally
            Directory.Delete(root, True)
        End Try
    End Sub

    ' --- FileDO command line, progress & classification -------------------------------------------

    <Fact, Trait("Kind", "Unit")>
    Public Sub Command_line_never_passes_y_suffix_or_del()
        Dim args As List(Of String) = BackupRestoreCommandLine.Arguments(
            "E:\Bak\Photos_001.zip", "D:\Restored", "C:\temp\ev.jsonl", "C:\temp\stop")
        Assert.Equal({"restore", "E:\Bak\Photos_001.zip", "to", "D:\Restored", "--no-ui", "--events", "C:\temp\ev.jsonl", "--stop-file", "C:\temp\stop"},
                     args.ToArray())
        Assert.DoesNotContain("y", args)
        Assert.DoesNotContain("suffix", args)
        Assert.DoesNotContain("del", args)
    End Sub

    <Fact, Trait("Kind", "Unit")>
    Public Sub Progress_parser_reads_latest_complete_line_and_skips_incomplete_tail()
        Dim jsonl As String =
            "{""schemaVersion"":1,""kind"":""progress"",""data"":{""doneItems"":3,""totalItems"":10,""doneBytes"":300,""totalBytes"":1000}}" & vbLf &
            "{""schemaVersion"":1,""kind"":""progress"",""data"":{""doneItems"":7,""totalItems"":10,""doneBytes"":700,""totalBytes"":1000}}" & vbLf &
            "{""schemaVersion"":1,""kind"":""progress"",""data"":{""doneItems"":9"
        Dim doneBytes, totalBytes, doneItems, totalItems As Long
        Assert.True(BackupRestoreCommandLine.TryReadProgress(jsonl, doneBytes, totalBytes, doneItems, totalItems))
        Assert.Equal(700L, doneBytes)
        Assert.Equal(1000L, totalBytes)
        Assert.Equal(7L, doneItems)
        Assert.Equal(10L, totalItems)
    End Sub

    <Fact, Trait("Kind", "Unit")>
    Public Sub Classify_maps_event_stream_verdicts_and_exit_codes()
        Dim doneEvents As FillEvents = FillEvents.Parse("{""schemaVersion"":1,""kind"":""result"",""data"":{""verdict"":""Done"",""numbers"":{""files"":5,""bytes"":1024}}}" & vbLf)
        Assert.Equal(BackupRestoreFailureCode.None, BackupRestoreCommandLine.Classify(doneEvents, 0, False))
        Assert.Equal(BackupRestoreFailureCode.RestoreNotProven, BackupRestoreCommandLine.Classify(doneEvents, 2, False))

        Dim failedEvents As FillEvents = FillEvents.Parse("{""schemaVersion"":1,""kind"":""result"",""data"":{""verdict"":""Failed""}}" & vbLf)
        Assert.Equal(BackupRestoreFailureCode.ArchiveDamaged, BackupRestoreCommandLine.Classify(failedEvents, 1, True))

        Dim stoppedEvents As FillEvents = FillEvents.Parse("{""schemaVersion"":1,""kind"":""result"",""data"":{""verdict"":""Stopped""}}" & vbLf)
        Assert.Equal(BackupRestoreFailureCode.Cancelled, BackupRestoreCommandLine.Classify(stoppedEvents, FillEvents.StoppedExit, True))

        Dim notProven As FillEvents = FillEvents.Parse("{""schemaVersion"":1,""kind"":""result"",""data"":{""verdict"":""Not proven""}}" & vbLf)
        Assert.Equal(BackupRestoreFailureCode.DiskFull, BackupRestoreCommandLine.Classify(notProven, 13, False))
        Assert.Equal(BackupRestoreFailureCode.RestoreRefused, BackupRestoreCommandLine.Classify(notProven, 10, False))
        Assert.Equal(BackupRestoreFailureCode.ArchiveMissing, BackupRestoreCommandLine.Classify(notProven, 11, False))
        Assert.Equal(BackupRestoreFailureCode.RestoreNotProven, BackupRestoreCommandLine.Classify(notProven, 15, False))
    End Sub

    <Fact, Trait("Kind", "Unit")>
    Public Sub Classify_maps_container_band_20_to_24_and_keeps_20_21_22_distinct()
        Dim failedEvents As FillEvents = FillEvents.Parse("{""schemaVersion"":1,""kind"":""result"",""data"":{""verdict"":""Failed""}}" & vbLf)
        Assert.Equal(BackupRestoreFailureCode.ContainerCredentialOrTamper, BackupRestoreCommandLine.Classify(failedEvents, 20, False))
        Assert.Equal(BackupRestoreFailureCode.ContainerCredentialOrTamper, BackupRestoreCommandLine.Classify(failedEvents, 20, True))
        Assert.Equal(BackupRestoreFailureCode.ArchiveDamaged, BackupRestoreCommandLine.Classify(failedEvents, 21, False))
        Assert.Equal(BackupRestoreFailureCode.ArchiveDamaged, BackupRestoreCommandLine.Classify(failedEvents, 21, True))
        Assert.Equal(BackupRestoreFailureCode.RestoreNotProven, BackupRestoreCommandLine.Classify(failedEvents, 22, False))
        Assert.Equal(BackupRestoreFailureCode.RestoreNotProven, BackupRestoreCommandLine.Classify(failedEvents, 23, False))
        Assert.Equal(BackupRestoreFailureCode.RestoreNotProven, BackupRestoreCommandLine.Classify(failedEvents, 24, False))

        Dim notProven As FillEvents = FillEvents.Parse("{""schemaVersion"":1,""kind"":""result"",""data"":{""verdict"":""Not proven""}}" & vbLf)
        Assert.Equal(BackupRestoreFailureCode.ContainerUnsupported, BackupRestoreCommandLine.Classify(notProven, 22, False))
        For Each code As Integer In {2, 12, 14, 15, 20, 21, 23, 24}
            Assert.Equal(BackupRestoreFailureCode.RestoreNotProven, BackupRestoreCommandLine.Classify(notProven, code, False))
        Next

        Dim stoppedEvents As FillEvents = FillEvents.Parse("{""schemaVersion"":1,""kind"":""result"",""data"":{""verdict"":""Stopped""}}" & vbLf)
        Assert.Equal(BackupRestoreFailureCode.RestoreNotProven, BackupRestoreCommandLine.Classify(stoppedEvents, 0, True))

        Assert.False(New BackupRestoreRunResult With {.Code = BackupRestoreFailureCode.ContainerCredentialOrTamper}.CanRetry)
        Assert.False(New BackupRestoreRunResult With {.Code = BackupRestoreFailureCode.ArchiveDamaged}.CanRetry)
        Assert.False(New BackupRestoreRunResult With {.Code = BackupRestoreFailureCode.ContainerUnsupported}.CanRetry)
        Assert.True(New BackupRestoreRunResult With {.Code = BackupRestoreFailureCode.RestoreNotProven}.CanRetry)

        Dim credMsg As String = ScheduledBackupRestoreText.FailureMessage(BackupRestoreFailureCode.ContainerCredentialOrTamper, "D:\Target", "Photos_001.fd-sec")
        Dim dmgMsg As String = ScheduledBackupRestoreText.FailureMessage(BackupRestoreFailureCode.ArchiveDamaged, "D:\Target", "Photos_001.fd-sec")
        Dim unsupMsg As String = ScheduledBackupRestoreText.FailureMessage(BackupRestoreFailureCode.ContainerUnsupported, "D:\Target", "Photos_001.fd-sec")
        Assert.Equal(3, New HashSet(Of String) From {credMsg, dmgMsg, unsupMsg}.Count)
    End Sub

    <Fact, Trait("Kind", "Unit")>
    Public Sub Failure_messages_exist_for_every_failure_code()
        For Each code As BackupRestoreFailureCode In [Enum].GetValues(GetType(BackupRestoreFailureCode))
            If code = BackupRestoreFailureCode.None Then Continue For
            Dim text As String = ScheduledBackupRestoreText.FailureMessage(code, "D:\Target", "Photos_001.zip")
            Assert.False(String.IsNullOrWhiteSpace(text), code.ToString())
        Next
    End Sub

    <Fact, Trait("Kind", "Unit")>
    Public Sub Scan_lists_suffixed_and_legacy_dated_copies_newest_sequence_first_and_validates_restore()
        Dim root As String = TempFolder()
        Try
            Dim op As ScheduledOperation = LocalBackupOp(
                retention:=BackupRetentionMode.Dated,
                source:=Path.Combine(root, "Source"),
                destination:=Path.Combine(root, "Dest"))
            Directory.CreateDirectory(op.Destination.Path)
            Dim restoreTarget As String = Path.Combine(root, "Restored")
            Dim stem As String = op.BackupStem
            Dim sameMinute As New DateTime(2026, 11, 25, 9, 0, 0)

            Dim older As String = Path.Combine(op.Destination.Path, BackupCommandLine.DatedArchiveName(stem, New DateTime(2026, 11, 10, 9, 0, 0), False))
            Dim seq1 As String = Path.Combine(op.Destination.Path, BackupCommandLine.DatedArchiveName(stem, sameMinute, False, 1))
            Dim seq2 As String = Path.Combine(op.Destination.Path, BackupCommandLine.DatedArchiveName(stem, sameMinute, False, 2))
            Dim seq10 As String = Path.Combine(op.Destination.Path, BackupCommandLine.DatedArchiveName(stem, sameMinute, False, 10))
            Dim bad0 As String = Path.Combine(op.Destination.Path, stem & "-2611250900-0.zip")
            Dim bad1 As String = Path.Combine(op.Destination.Path, stem & "-2611250900-1.zip")
            Dim badZeroPad As String = Path.Combine(op.Destination.Path, stem & "-2611250900-02.zip")
            Dim bad1000 As String = Path.Combine(op.Destination.Path, stem & "-2611250900-1000.zip")

            WriteValidZip(older, "old.txt")
            WriteValidZip(seq1, "one.txt")
            WriteValidZip(seq2, "two.txt")
            WriteValidZip(seq10, "ten.txt")
            WriteValidZip(bad0, "bad.txt")
            WriteValidZip(bad1, "bad.txt")
            WriteValidZip(badZeroPad, "bad.txt")
            WriteValidZip(bad1000, "bad.txt")

            Dim scan As ScheduledBackupScanResult = ScheduledBackupCopies.Scan(op)
            Assert.Equal(4, scan.Copies.Count)
            Assert.Equal(New String() {Path.GetFileName(seq10), Path.GetFileName(seq2), Path.GetFileName(seq1), Path.GetFileName(older)},
                         scan.Copies.Select(Function(c As ScheduledBackupCopy) c.FileName).ToArray())
            Assert.Equal(10, scan.Copies(0).SequenceNumber)
            Assert.Equal(2, scan.Copies(1).SequenceNumber)
            Assert.Equal(1, scan.Copies(2).SequenceNumber)
            Assert.Equal(Path.GetFileName(seq2), ScheduledBackupCopies.MatchPreferredFileName(scan.Copies, seq2))

            Dim check As BackupRestoreValidationResult = ScheduledBackupRestoreValidator.ValidateAll(
                op, scan.Copies(1), restoreTarget, fileDoAvailable:=True, protectedFolders:=Nothing)
            Assert.True(check.Ok, check.Code.ToString())
        Finally
            Directory.Delete(root, True)
        End Try
    End Sub

    Private NotInheritable Class RestoreFakeDiscoveryEnv
        Implements IFileEngineDiscoveryEnvironment

        Public ReadOnly ExePath As String
        Public Sub New(exePath As String)
            Me.ExePath = exePath
        End Sub

        Public Function GetEnvironmentVariable(name As String) As String Implements IFileEngineDiscoveryEnvironment.GetEnvironmentVariable
            Return ""
        End Function

        Public Function FileExists(path As String) As Boolean Implements IFileEngineDiscoveryEnvironment.FileExists
            Return String.Equals(path, ExePath, StringComparison.OrdinalIgnoreCase)
        End Function

        Public Function GetLastWriteTimeUtc(path As String) As DateTime Implements IFileEngineDiscoveryEnvironment.GetLastWriteTimeUtc
            Return New DateTime(2026, 12, 26, 12, 0, 0, DateTimeKind.Utc)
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
                .StandardOutput = "{""cliVersion"":""1.2"",""schemaVersion"":1,""product"":""filedo"",""families"":[{""name"":""target-first"",""operations"":[{""name"":""restore"",""options"":[""to"",""--no-ui"",""--events"",""--stop-file"",""--json"",""nohist""]}]}]}"
            }
        End Function
    End Class

    Private NotInheritable Class RestoreFakeTransport
        Implements IFileEngineProcessTransport

        Public LastRequest As FileEngineProcessRequest

        Public Function Execute(request As FileEngineProcessRequest, cancellationToken As CancellationToken) As FileEngineProcessOutput Implements IFileEngineProcessTransport.Execute
            LastRequest = request
            request.OnEvent?.Invoke(New FileEngineEvent With {
                .Kind = FileEngineEventKind.Progress,
                .DoneItems = 2,
                .TotalItems = 4,
                .DoneBytes = 512,
                .TotalBytes = 1024
            })
            If Not String.IsNullOrEmpty(request.EventsFilePath) Then
                File.WriteAllText(
                    request.EventsFilePath,
                    "{""schemaVersion"":1,""kind"":""result"",""data"":{""verdict"":""Done"",""numbers"":{""files"":4,""bytes"":1024}}}" & vbLf)
            End If
            Return New FileEngineProcessOutput With {.Started = True, .ExitCode = 0}
        End Function
    End Class

    <Fact, Trait("Kind", "Unit")>
    Public Sub Runner_routes_restore_through_FileEngineKit_with_isolated_state_and_live_progress()
        Dim root As String = TempFolder()
        Const stubExe As String = "C:\Stub\filedo.exe"
        Dim transport As New RestoreFakeTransport()
        Dim isolation As New FileEngineIsolationOptions With {
            .ProductName = "FastMediaSorter",
            .StateDirectory = Path.Combine(root, "filedo-state"),
            .SuppressHistory = True
        }
        Try
            Dim srcFolder As String = Path.Combine(root, "LiveSource")
            Dim dstFolder As String = Path.Combine(root, "Backups")
            Dim restoreTarget As String = Path.Combine(root, "Restored")
            Directory.CreateDirectory(srcFolder)
            Directory.CreateDirectory(dstFolder)
            Dim op As ScheduledOperation = LocalBackupOp(source:=srcFolder, destination:=dstFolder)
            Dim zipPath As String = Path.Combine(dstFolder, "Photos_001.zip")
            WriteValidZip(zipPath, "photo.jpg")
            Dim copy As New ScheduledBackupCopy With {.FileName = "Photos_001.zip", .FullPath = zipPath}

            FileDoLocator.ConfigureForTests(New RestoreFakeDiscoveryEnv(stubExe), transport, isolation)
            Dim progressSawHalf As Boolean = False
            Dim res As BackupRestoreRunResult = ScheduledBackupRestoreRunner.RunAsync(
                op,
                copy,
                restoreTarget,
                Sub(stage As Integer, frac As Double?, detail As String)
                    If frac.HasValue AndAlso Math.Abs(frac.Value - 0.5) < 0.01 Then progressSawHalf = True
                End Sub,
                CancellationToken.None,
                findFileDo:=Function() stubExe,
                protectedFolders:=New ProtectedFolders(Array.Empty(Of String)(), Array.Empty(Of String)())).GetAwaiter().GetResult()

            Assert.True(res.IsSuccess, res.Code.ToString())
            Assert.Equal(4L, res.FilesRestored)
            Assert.Equal(1024L, res.BytesRestored)
            Assert.True(progressSawHalf)
            Assert.NotNull(transport.LastRequest)
            Assert.Equal(isolation.StateDirectory, transport.LastRequest.EnvironmentVariables("FILEDO_STATE_DIR"))
            Assert.Contains("nohist", transport.LastRequest.Arguments)
            Assert.DoesNotContain("y", transport.LastRequest.Arguments)
            Assert.DoesNotContain("suffix", transport.LastRequest.Arguments)
            Assert.DoesNotContain("del", transport.LastRequest.Arguments)
        Finally
            FileDoLocator.ResetForTests()
            Directory.Delete(root, True)
        End Try
    End Sub

End Class
