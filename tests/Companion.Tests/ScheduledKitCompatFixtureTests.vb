Option Strict On

Imports System
Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Security.Cryptography
Imports System.Text
Imports System.Text.Json.Nodes
Imports FastMediaSorterCompanion
Imports Xunit

''' <summary>
''' Shared-library backward compatibility fixture reader tests (rules/SHARED_LIBRARIES.md section 5,
''' FMSWIN-1395): proves the current Sza.ScheduledKit reads committed earlier-release 0.8.x store,
''' service, election notice, operation JSON, export package, and v1 journal files unchanged.
''' </summary>
<Collection(ScheduledCollection.Name)>
Public NotInheritable Class ScheduledKitCompatFixtureTests

    Private Const CopyId As String = "11111111111141118111111111111101"
    Private Const SealedBackupId As String = "11111111111141118111111111111102"
    Private Const DatedBackupId As String = "11111111111141118111111111111103"
    Private Const FillId As String = "11111111111141118111111111111104"
    Private Const ResourceDriveArchiveId As String = "11111111111141118111111111111105"
    Private Const UnknownActionId As String = "88888888888848888888888888888888"
    Private Const HeldV2Id As String = "99999999999949998999999999999999"

    Private Shared Function FixturesRoot() As String
        Return Path.Combine(AppContext.BaseDirectory, "TestData", "scheduledkit-compat-fixtures")
    End Function

    Private Shared Function CopyFixtureFolder(tree As ScratchTree, releaseFolder As String) As String
        Dim src As String = Path.Combine(FixturesRoot(), releaseFolder)
        Assert.True(Directory.Exists(src), "Missing compat fixture folder: " & src)
        Dim dst As String = tree.Dir(releaseFolder)
        For Each filePath As String In Directory.GetFiles(src)
            File.Copy(filePath, Path.Combine(dst, Path.GetFileName(filePath)), overwrite:=True)
        Next
        Return dst
    End Function

    Private Shared Function HashBytes(filePath As String) As String
        Return Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(filePath))).ToLowerInvariant()
    End Function

    <Fact>
    Public Sub ProvenanceHashesMatchEveryCommittedFixture()
        Dim provPath As String = Path.Combine(FixturesRoot(), "PROVENANCE.txt")
        Assert.True(File.Exists(provPath), "Missing PROVENANCE.txt in scheduledkit-compat-fixtures")
        Dim lines As String() = File.ReadAllLines(provPath, Encoding.UTF8)
        Dim seen As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)

        For Each rawLine As String In lines
            Dim line As String = rawLine.Trim()
            If line.Length = 0 OrElse line.StartsWith("#", StringComparison.Ordinal) Then Continue For
            Dim sep As Integer = line.IndexOf("  ", StringComparison.Ordinal)
            Assert.True(sep = 64, "Invalid SHA-256 provenance line: " & line)
            Dim expectedHash As String = line.Substring(0, 64)
            Dim relPath As String = line.Substring(66)
            Dim fullPath As String = Path.Combine(FixturesRoot(), relPath.Replace("/"c, Path.DirectorySeparatorChar))
            Assert.True(File.Exists(fullPath), "Provenance lists missing fixture: " & relPath)
            Assert.Equal(expectedHash, HashBytes(fullPath))
            Assert.True(seen.Add(relPath), "Duplicate provenance entry: " & relPath)
        Next

        Dim diskFiles As String() = Directory.GetFiles(FixturesRoot(), "*", SearchOption.AllDirectories).
            Select(Function(p) Path.GetRelativePath(FixturesRoot(), p).Replace("\"c, "/"c)).
            Where(Function(r) Not String.Equals(r, "PROVENANCE.txt", StringComparison.OrdinalIgnoreCase)).
            ToArray()
        Assert.Equal(diskFiles.Length, seen.Count)
        For Each rel As String In diskFiles
            Assert.True(seen.Contains(rel), "Fixture missing from PROVENANCE.txt: " & rel)
        Next
    End Sub

    <Fact>
    Public Sub StoreJson_080_ReadsLayoutAndPausedAndPreservesUnknownMemberOnPatch()
        Using tree As New ScratchTree()
            Dim folder As String = CopyFixtureFolder(tree, "0.8.0")
            Dim storeFile As String = Path.Combine(folder, ScheduledStoreFiles.StoreFileName)
            Dim beforeHash As String = HashBytes(storeFile)

            Dim store As New ScheduledStore(folder)
            Assert.Equal(1, ScheduledStoreFiles.ReadLayoutVersion(folder))
            Assert.False(store.LayoutTooNew)
            Assert.True(store.ReadPaused())
            Assert.Equal(beforeHash, HashBytes(storeFile))

            Assert.True(store.WritePaused(False))
            Dim patched As JsonObject = DirectCast(JsonNode.Parse(File.ReadAllText(storeFile, Encoding.UTF8)), JsonObject)
            Assert.False(patched("paused").GetValue(Of Boolean)())
            Assert.Equal(1, patched("version").GetValue(Of Integer)())
            Assert.Equal("keep-me", patched("futureStoreKey").GetValue(Of String)())
        End Using
    End Sub

    <Fact>
    Public Sub ServiceJson_080_ReadsAllFieldsWithoutRewriting()
        Using tree As New ScratchTree()
            Dim folder As String = CopyFixtureFolder(tree, "0.8.0")
            Dim serviceFile As String = Path.Combine(folder, ScheduledServiceRecord.FileName)
            Dim beforeHash As String = HashBytes(serviceFile)

            Dim record As ScheduledServiceRecord = ScheduledServiceRecord.TryRead(folder)
            Assert.NotNull(record)
            Assert.Equal(1, record.Version)
            Assert.Equal("FastMediaSorterCompanion", record.Product)
            Assert.Equal("FastMediaSorterCompanionScheduled_1a2b3c4d", record.ServiceName)
            Assert.Equal("DOMAIN\sample-user", record.Account)
            Assert.Equal("C:\Program Files\FastMediaSorter\FastMediaSorterCompanion.exe", record.Image)
            Assert.Equal("C:\Program Files\FastMediaSorter\FastMediaSorterCompanion.exe", record.Origin)
            Assert.Equal(New DateTime(2026, 12, 22, 9, 15, 30), record.RegisteredAt)
            Assert.True(record.NamesService)
            Assert.Equal(beforeHash, HashBytes(serviceFile))
        End Using
    End Sub

    <Fact>
    Public Sub HostJson_080_DefaultsAbsentKindToAppAndReadsCapabilities()
        Using tree As New ScratchTree()
            Dim folder As String = CopyFixtureFolder(tree, "0.8.0")
            Using election As New ScheduledElection(folder)
                election.ReadNotice()
                Assert.Equal("FastMediaSorterCompanion", election.HostProduct)
                Assert.Equal("app", election.HostKind)
                Assert.Equal(4242, election.HostPid)
                Assert.Contains("backup_dated", election.Capabilities)
                Assert.Contains("side:drive", election.Capabilities)
            End Using
        End Using
    End Sub

    <Fact>
    Public Sub Operations_080_LoadAllReadsEveryShapeWithoutRewritingAndPreservesUnknownFields()
        Using hive As New ScratchHive(), tree As New ScratchTree()
            ScheduledSettings.MissedRuns = MissedRunPolicy.Skip
            Dim folder As String = CopyFixtureFolder(tree, "0.8.0")
            ' export-package.json is a portable export file, not a store entry.
            File.Delete(Path.Combine(folder, "export-package.json"))
            Dim jsonFiles As String() = Directory.GetFiles(folder, "*.json")
            Dim hashesBefore As Dictionary(Of String, String) = jsonFiles.ToDictionary(
                Function(f) f, AddressOf HashBytes, StringComparer.OrdinalIgnoreCase)

            Dim store As New ScheduledStore(folder)
            Dim skipped As New List(Of String)()
            Dim loaded As List(Of ScheduledOperation) = store.LoadAll(skipped)
            Assert.Empty(skipped)
            Assert.Equal(7, loaded.Count)
            For Each f As String In jsonFiles
                Assert.Equal(hashesBefore(f), HashBytes(f))
            Next

            Dim byId As Dictionary(Of String, ScheduledOperation) = loaded.ToDictionary(Function(o) o.Id, StringComparer.OrdinalIgnoreCase)

            Dim copyOp As ScheduledOperation = byId(CopyId)
            Assert.Equal("Nightly photo copy", copyOp.Name)
            Assert.Equal(ScheduledAction.Copy, copyOp.Action)
            Assert.Equal(ScheduledConflict.KeepBoth, copyOp.Conflict)
            Assert.Equal("D:\Photos", copyOp.Source.Path)
            Assert.False(copyOp.Source.Recursive)
            Assert.Equal("\\nas\backup\photos", copyOp.Destination.Path)
            Assert.Equal(ScheduledTypeMask.Images Or ScheduledTypeMask.Video, copyOp.Conditions.TypeMask)
            Assert.Equal(ScheduledTimeFilter.SinceLastRun, copyOp.Conditions.TimeFilter)
            Assert.Equal("*.jpg;*.mp4", copyOp.Conditions.NameMask)
            Assert.Equal("*_thumb*", copyOp.Conditions.ExcludeMask)
            Assert.Equal(24L, copyOp.Conditions.MinAgeHours)
            Assert.Equal(1024L, copyOp.Conditions.MinSizeBytes)
            Assert.Equal(5368709120L, copyOp.Conditions.MaxSizeBytes)
            Assert.True(copyOp.Conditions.IncludeHidden)
            Assert.Equal(210, copyOp.AnchorMinutes)
            Assert.Equal(360, copyOp.IntervalMinutes)
            Assert.Equal(New DateTime(2026, 12, 1), copyOp.StartDate)
            Assert.Equal(2, copyOp.Revision)
            Dim rawCopyOp As ScheduledOperation = ScheduledJson.Deserialize(File.ReadAllText(Path.Combine(folder, CopyId & ".json"), Encoding.UTF8))
            Assert.NotNull(rawCopyOp)
            Assert.False(rawCopyOp.HasExplicitRetryMissedRuns)
            ' LoadAll applies the legacy MissedRuns policy (Skip) in memory when the JSON omits retryMissedRunsAtStart.
            Assert.False(copyOp.RetryMissedRunsAtStart)
            Assert.Equal(New DateTime(2026, 12, 22, 3, 30, 0), copyOp.Record.LastRunAt)
            Assert.Equal(New DateTime(2026, 12, 21, 3, 30, 0), copyOp.Record.LastSuccessAt)
            Assert.Equal(New DateTime(2026, 12, 23, 9, 30, 0), copyOp.Record.NextRunAt)
            Assert.Equal(ScheduledRunOutcome.Failed, copyOp.Record.LastOutcome)
            Assert.Equal(12, copyOp.Record.LastFileCount)
            Assert.Equal(2, copyOp.Record.LastFailedCount)
            Assert.Equal("IMG_001.jpg: locked", copyOp.Record.LastError)
            Assert.True(copyOp.Record.SkippedSinceSuccess)

            Dim sealedBackup As ScheduledOperation = byId(SealedBackupId)
            Assert.Equal(ScheduledAction.Backup, sealedBackup.Action)
            Assert.Equal(BackupRetentionMode.Generations, sealedBackup.BackupRetention)
            Assert.Equal(5, sealedBackup.BackupKeepCount)
            Assert.True(sealedBackup.BackupSealed)
            Assert.Equal("node_modules;bin", sealedBackup.BackupExcludeDirs)
            Assert.Equal("*.tmp;*.log", sealedBackup.BackupExcludeFiles)
            Assert.True(sealedBackup.HasExplicitRetryMissedRuns)
            Assert.False(sealedBackup.RetryMissedRunsAtStart)
            Assert.True(sealedBackup.ShowBalloonOnError)
            Assert.Equal(ScheduledHalt.Wall, sealedBackup.Halt)
            Assert.Equal("disk-full", sealedBackup.HaltDetail)
            Assert.Equal(ScheduledTrigger.RunNow, sealedBackup.Record.LastTrigger)

            Dim datedBackup As ScheduledOperation = byId(DatedBackupId)
            Assert.Equal(ScheduledAction.Backup, datedBackup.Action)
            Assert.Equal(BackupRetentionMode.Dated, datedBackup.BackupRetention)
            Assert.Equal(14, datedBackup.BackupKeepDays)
            Assert.True(datedBackup.BackupKeepMonthly)
            Assert.True(datedBackup.BackupSkipLinks)
            Assert.False(datedBackup.BackupSealed)
            Assert.Equal(ScheduledRunOutcome.Ok, datedBackup.Record.LastOutcome)
            Assert.Equal(ScheduledTrigger.CatchUp, datedBackup.Record.LastTrigger)
            Assert.Equal(310, datedBackup.Record.LastFileCount)

            Dim fillOp As ScheduledOperation = byId(FillId)
            Assert.Equal(ScheduledAction.FillFreeSpace, fillOp.Action)
            Assert.False(fillOp.Enabled)
            Assert.Equal(2000, fillOp.ChunkSizeMb)

            Dim resArchive As ScheduledOperation = byId(ResourceDriveArchiveId)
            Assert.Equal(ScheduledAction.Archive, resArchive.Action)
            Assert.True(resArchive.DeleteOriginalsAfterVerify)
            Assert.Equal(ScheduledLocationKind.Resource, resArchive.Source.Kind)
            Assert.Equal("res-phone-1", resArchive.Source.ResourceId)
            Assert.Equal("/Camera/2026", resArchive.Source.Path)
            Assert.Equal(ScheduledLocationKind.Drive, resArchive.Destination.Kind)
            Assert.Equal("dev-peer-1", resArchive.Destination.ResourceId)
            Assert.Equal("drv-res-1", resArchive.Destination.DriveResourceId)
            Assert.Equal("Inbox", resArchive.Destination.Path)
            Assert.Equal(ScheduledTypeMask.Documents Or ScheduledTypeMask.Audio, resArchive.Conditions.TypeMask)
            Assert.Equal(ScheduledTimeFilter.LastDay, resArchive.Conditions.TimeFilter)
            Assert.Equal(ScheduledConflict.Overwrite, resArchive.Conflict)
            Assert.Equal("dev-peer-1/res-phone-1/Camera/2026|2026-12-22T14:00:00Z", resArchive.Record.DriveMark)

            Dim unknownOp As ScheduledOperation = byId(UnknownActionId)
            Assert.Equal(ScheduledHalt.InvalidDefinition, unknownOp.Halt)
            Assert.Equal("unknown action: future_sync", unknownOp.HaltDetail)
            Assert.False(unknownOp.IsArmable)

            Dim heldOp As ScheduledOperation = byId(HeldV2Id)
            Assert.True(heldOp.IsHeld)
            Assert.Equal(2, heldOp.SchemaVersion)
            Assert.Equal(ScheduledHalt.InvalidDefinition, heldOp.Halt)
            Assert.Equal(ScheduledStoreFiles.NewerVersionCode, heldOp.HaltDetail)
            Assert.False(heldOp.IsArmable)
            Dim heldFile As String = Path.Combine(folder, HeldV2Id & ".json")
            Assert.Equal(ScheduledSaveOutcome.Held, store.SaveDefinition(heldOp))
            Assert.Equal(hashesBefore(heldFile), HashBytes(heldFile))

            ' Patching run state keeps unknown fields from 0.8.0 untouched.
            Dim newRecord As ScheduledRunRecord = copyOp.Record.Clone()
            newRecord.LastOutcome = ScheduledRunOutcome.Ok
            Assert.True(store.SaveRunState(CopyId, newRecord, ScheduledHalt.None, ""))
            Dim copyJson As JsonObject = DirectCast(JsonNode.Parse(File.ReadAllText(Path.Combine(folder, CopyId & ".json"), Encoding.UTF8)), JsonObject)
            Assert.Equal("preserve-me", copyJson("futureField").GetValue(Of String)())
        End Using
    End Sub

    <Fact>
    Public Sub ExportPackage_080_ImportsWithMissingResourceAndSealedBackupHalts()
        Using hive As New ScratchHive(), tree As New ScratchTree()
            Dim exportFile As String = Path.Combine(FixturesRoot(), "0.8.0", "export-package.json")
            Assert.True(File.Exists(exportFile))
            Dim store As New ScheduledStore(tree.Dir("imported"))

            Dim result As ScheduledExportImportResult = ScheduledExportPackage.ImportFromFile(
                exportFile, store, Function(id) New ScheduledResourceFacts With {.Exists = False})
            Assert.True(result.Readable)
            Assert.Equal(3, result.Imported)
            Assert.Equal(0, result.NotImported)

            Dim byId As Dictionary(Of String, ScheduledOperation) = store.LoadAll().ToDictionary(Function(o) o.Id, StringComparer.OrdinalIgnoreCase)
            Dim copyOp As ScheduledOperation = byId("22222222222242228222222222222201")
            Assert.True(copyOp.Enabled)
            Assert.Equal(ScheduledHalt.None, copyOp.Halt)

            Dim missingResOp As ScheduledOperation = byId("22222222222242228222222222222202")
            Assert.False(missingResOp.Enabled)
            Assert.Equal(ScheduledHalt.ResourceRemoved, missingResOp.Halt)
            Assert.Equal("NAS archive", missingResOp.HaltDetail)

            Dim sealedOp As ScheduledOperation = byId("22222222222242228222222222222203")
            Assert.Equal(ScheduledHalt.Wall, sealedOp.Halt)
            Assert.Equal(ScheduledExportPackage.BackupNoPasswordCode, sealedOp.HaltDetail)
        End Using
    End Sub

    <Fact>
    Public Sub Journal_080_Reads16FieldV1LinesAndUnescapesFields()
        Using tree As New ScratchTree()
            Dim folder As String = CopyFixtureFolder(tree, "0.8.0")
            Dim journal As New ScheduledJournal(folder)
            Dim entries As List(Of JournalEntry) = journal.ReadRecent()
            Assert.Equal(3, entries.Count)

            Assert.Equal("note", entries(0).Kind)
            Assert.Equal("missed", entries(0).Code)
            Assert.Equal(CopyId, entries(0).OperationId)
            Assert.Equal("2026-12-22T09:30:00", entries(0).Detail)
            Assert.Empty(entries(0).LeftOut)

            Assert.Equal("run", entries(1).Kind)
            Assert.Equal("failed", entries(1).Code)
            Assert.Equal("Nightly" & vbTab & "backup" & vbLf & "v\0.8", entries(1).OperationName)
            Assert.Equal("line1" & vbCr & "line2", entries(1).Detail)
            Assert.Equal(2, entries(1).Failed)
            Assert.Equal(1, entries(1).Skipped)
            Assert.Equal(123456789012L, entries(1).Bytes)
            Assert.Empty(entries(1).LeftOut)

            Assert.Equal("run", entries(2).Kind)
            Assert.Equal("ok", entries(2).Code)
            Assert.Equal("recycle", entries(2).Verdict)
            Assert.Empty(entries(2).LeftOut)
        End Using
    End Sub

    <Fact>
    Public Sub Journal_083_Reads17FieldLeftOutHistoryAndItemsLog()
        Using tree As New ScratchTree()
            Dim folder As String = CopyFixtureFolder(tree, "0.8.3")
            Dim journal As New ScheduledJournal(folder)
            Dim entries As List(Of JournalEntry) = journal.ReadRecent()
            Assert.Equal(2, entries.Count)

            Assert.Equal("run", entries(0).Kind)
            Assert.Equal("backup-incomplete", entries(0).Code)
            Assert.Equal(DatedBackupId, entries(0).OperationId)
            Assert.Equal(3, entries(0).LeftOut.Count)
            Assert.Equal("locked|C:\Work\open.tmp", entries(0).LeftOut(0))
            Assert.Equal("changed|C:\Work\doc.docx", entries(0).LeftOut(1))
            Assert.Equal("name-unsupported|C:\Work\bad.", entries(0).LeftOut(2))

            Assert.Equal("run", entries(1).Kind)
            Assert.Equal("ok", entries(1).Code)
            Assert.Empty(entries(1).LeftOut)

            Dim items As List(Of ItemJournalEntry) = journal.ReadItems()
            Assert.Equal(9, items.Count)
            Dim verbs As HashSet(Of String) = items.Select(Function(i) i.Verb).ToHashSet(StringComparer.Ordinal)
            For Each expectedVerb As String In New String() {
                "move", "delete", "archive-delete", "fill-free-space", "backup",
                "backup-retire", "backup-partial-clear", "backup-left-out", "backup-skip-link"
            }
                Assert.Contains(expectedVerb, verbs)
            Next
            Assert.Equal("skipped", items(0).Verdict)
            Assert.Equal("backup-skip-link", items(0).Verb)
            Assert.Equal("recycle", items(items.Count - 2).Verdict)
            Assert.Equal("delete", items(items.Count - 2).Verb)
        End Using
    End Sub

End Class
