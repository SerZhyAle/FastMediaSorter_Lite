Option Strict On

Imports System.IO
Imports System.Threading
Imports FastMediaSorterCompanion
Imports Xunit

''' <summary>
''' Backup of a folder (ticket L0298): the definition and its JSON, the seam an older build parks it at, the per-operation
''' DPAPI password that never reaches the JSON or the export, the `numbers` of CLI-EVENT-STREAM 0.17's `result`, and the wall a
''' run stops at while FileDO has no generation set.
''' </summary>
<Collection(ScheduledCollection.Name)>
Public Class ScheduledBackupTests

    Private Shared Function BackupOp(Optional id As String = "0123456789abcdef0123456789abcdef") As ScheduledOperation
        Dim o As New ScheduledOperation With {.Id = id, .Name = "backup", .Action = ScheduledAction.Backup}
        o.Source.Path = "D:\Photos"
        o.Destination.Path = "E:\Backups"
        Return o
    End Function

    Private Shared Function TempFolder() As String
        Dim folder As String = Path.Combine(Path.GetTempPath(), "fms-l0298-" & Guid.NewGuid().ToString("N"))
        Directory.CreateDirectory(folder)
        Return folder
    End Function

    ' --- the definition --------------------------------------------------------------------------------

    <Fact>
    Public Sub Json_keeps_the_keep_count_and_the_seal_and_never_a_password()
        Dim op As ScheduledOperation = BackupOp()
        op.BackupKeepCount = 30
        op.BackupSealed = True
        Dim text As String = ScheduledJson.Serialize(op)
        Assert.Contains("""backup""", text)
        Assert.DoesNotContain("password", text, StringComparison.OrdinalIgnoreCase)
        Dim read As ScheduledOperation = ScheduledJson.Deserialize(text)
        Assert.Equal(ScheduledAction.Backup, read.Action)
        Assert.Equal(30, read.BackupKeepCount)
        Assert.True(read.BackupSealed)
        Assert.Equal(ScheduledHalt.None, read.Halt)
    End Sub

    <Fact>
    Public Sub Json_of_another_action_carries_no_backup_option()
        Dim copy As New ScheduledOperation With {.Id = "c1", .Action = ScheduledAction.Copy, .BackupSealed = True}
        Dim text As String = ScheduledJson.Serialize(copy)
        Assert.DoesNotContain("backupKeepCount", text)
        Assert.DoesNotContain("backupSealed", text)
        Dim read As ScheduledOperation = ScheduledJson.Deserialize("{""id"":""c2"",""action"":""copy"",""backupSealed"":true,""backupKeepCount"":5}")
        Assert.False(read.BackupSealed)
        Assert.Equal(ScheduledOperation.DefaultBackupKeepCount, read.BackupKeepCount)
    End Sub

    <Fact>
    Public Sub An_action_this_build_does_not_know_still_parks_the_definition()
        Dim read As ScheduledOperation = ScheduledJson.Deserialize("{""id"":""n1"",""action"":""backup_v2""}")
        Assert.Equal(ScheduledHalt.InvalidDefinition, read.Halt)
    End Sub

    <Fact>
    Public Sub Keep_count_is_clamped_into_one_to_999()
        Assert.Equal(1, ScheduledValidation.NormalizeKeepCount(0))
        Assert.Equal(999, ScheduledValidation.NormalizeKeepCount(5000))
        Dim read As ScheduledOperation = ScheduledJson.Deserialize("{""id"":""k1"",""action"":""backup"",""backupKeepCount"":-3}")
        Assert.Equal(1, read.BackupKeepCount)
    End Sub

    <Fact>
    Public Sub Normalize_takes_the_whole_folder_and_clears_the_selection()
        Dim op As ScheduledOperation = BackupOp()
        op.Source.Recursive = False
        op.Conditions.NameMask = "*.jpg"
        op.Conflict = ScheduledConflict.Overwrite
        op.DeleteOriginalsAfterVerify = True
        ScheduledValidation.Normalize(op)
        Assert.True(op.Source.Recursive)
        Assert.Equal("", op.Conditions.NameMask)
        Assert.Equal(ScheduledConflict.Skip, op.Conflict)
        Assert.False(op.DeleteOriginalsAfterVerify)
        Assert.False(op.IsDestructive)
        Assert.True(op.NeedsDestination)
        Assert.False(op.SelectsFiles)
    End Sub

    <Fact>
    Public Sub Stem_is_one_file_name_part_and_differs_per_operation()
        Dim a As ScheduledOperation = BackupOp("aaaaaaaa11112222")
        Dim b As ScheduledOperation = BackupOp("bbbbbbbb11112222")
        a.Source.Path = "D:\My Photos_2026"
        b.Source.Path = "D:\My Photos_2026"
        Assert.Equal("My-Photos-2026-aaaaaaaa", a.BackupStem)
        Assert.NotEqual(a.BackupStem, b.BackupStem)
        Assert.DoesNotContain("_", a.BackupStem)
        Assert.Equal(-1, a.BackupStem.IndexOfAny(Path.GetInvalidFileNameChars()))
    End Sub

    <Fact>
    Public Sub Validate_takes_resource_sides_keeps_a_set_outside_its_source_and_refuses_a_drive_and_a_seal_without_a_password()
        Dim facts As Func(Of String, ScheduledResourceFacts) =
            Function(id As String) New ScheduledResourceFacts With {.Exists = True, .DisplayName = id,
                .IsSmb = id.StartsWith("smb", StringComparison.Ordinal),
                .RootPath = If(id.StartsWith("smb", StringComparison.Ordinal), "\\nas\" & id, "/" & id)}

        ' L0342: an SMB share on either side is a folder FileDO opens by its UNC path. L0343: an SFTP resource on
        ' either side is staged by the run; the definition names the same resource on both sides, and the check that
        ' keeps a set out of its own source follows the server's "/" spelling too.
        Dim smb As ScheduledOperation = BackupOp()
        smb.Source = New ScheduledLocation With {.Kind = ScheduledLocationKind.Resource, .ResourceId = "smb1", .Path = "\\nas\smb1\Photos"}
        smb.Destination = New ScheduledLocation With {.Kind = ScheduledLocationKind.Resource, .ResourceId = "smb2", .Path = ""}
        Assert.Empty(ScheduledValidation.Validate(smb, Nothing, facts))

        Dim sftp As ScheduledOperation = BackupOp()
        sftp.Source = New ScheduledLocation With {.Kind = ScheduledLocationKind.Resource, .ResourceId = "r1", .Path = "/r1/photos"}
        sftp.Destination = New ScheduledLocation With {.Kind = ScheduledLocationKind.Resource, .ResourceId = "r1", .Path = "/r1/sets"}
        Assert.Empty(ScheduledValidation.Validate(sftp, Nothing, facts))

        Dim sftpBothSides As ScheduledOperation = BackupOp()
        sftpBothSides.Source = New ScheduledLocation With {.Kind = ScheduledLocationKind.Resource, .ResourceId = "r1", .Path = "/r1/photos"}
        sftpBothSides.Destination = New ScheduledLocation With {.Kind = ScheduledLocationKind.Resource, .ResourceId = "r2", .Path = "/r2/sets"}
        Assert.Empty(ScheduledValidation.Validate(sftpBothSides, Nothing, facts))

        Dim sftpInside As ScheduledOperation = BackupOp()
        sftpInside.Source = New ScheduledLocation With {.Kind = ScheduledLocationKind.Resource, .ResourceId = "r1", .Path = ""}
        sftpInside.Destination = New ScheduledLocation With {.Kind = ScheduledLocationKind.Resource, .ResourceId = "r1", .Path = "/r1/sets"}
        Assert.Contains(ScheduledValidation.Validate(sftpInside, Nothing, facts), Function(i) i.Code = ScheduledIssueCode.DestinationInsideSource)

        Dim drive As ScheduledOperation = BackupOp()
        drive.Destination = New ScheduledLocation With {.Kind = ScheduledLocationKind.Drive, .ResourceId = "d1"}
        Assert.Contains(ScheduledValidation.Validate(drive, Nothing, facts), Function(i) i.Code = ScheduledIssueCode.BackupNeedsPaths)

        Dim smbInside As ScheduledOperation = BackupOp()
        smbInside.Source = New ScheduledLocation With {.Kind = ScheduledLocationKind.Resource, .ResourceId = "smb1", .Path = ""}
        smbInside.Destination = New ScheduledLocation With {.Kind = ScheduledLocationKind.Resource, .ResourceId = "smb1", .Path = "\\nas\smb1\sets"}
        Assert.Contains(ScheduledValidation.Validate(smbInside, Nothing, facts), Function(i) i.Code = ScheduledIssueCode.DestinationInsideSource)

        Dim inside As ScheduledOperation = BackupOp()
        inside.Destination.Path = "D:\Photos\backups"
        Assert.Contains(ScheduledValidation.Validate(inside, Nothing), Function(i) i.Code = ScheduledIssueCode.DestinationInsideSource)

        Dim sealedOp As ScheduledOperation = BackupOp()
        sealedOp.BackupSealed = True
        Assert.Contains(ScheduledValidation.Validate(sealedOp, Nothing, Nothing, Function(id) False), Function(i) i.Code = ScheduledIssueCode.BackupPasswordMissing)
        Assert.Empty(ScheduledValidation.Validate(sealedOp, Nothing, Nothing, Function(id) True))
    End Sub

    ' --- the password ----------------------------------------------------------------------------------

    <Fact>
    Public Sub Password_round_trips_under_DPAPI_and_goes_with_its_operation()
        Dim folder As String = TempFolder()
        Try
            Dim store As New ScheduledStore(folder)
            Dim op As ScheduledOperation = BackupOp()
            op.BackupSealed = True
            store.SaveDefinition(op)
            Assert.True(store.BackupCredentials.Write(op.Id, "correct horse battery"))
            Assert.Equal("correct horse battery", store.BackupCredentials.Read(op.Id))
            Dim blob As String = Path.Combine(folder, ScheduledBackupCredentialStore.FolderName, op.Id & ".dpapi")
            Assert.DoesNotContain("correct horse", File.ReadAllText(blob))
            Assert.DoesNotContain("correct horse", File.ReadAllText(Path.Combine(folder, op.Id & ".json")))
            Assert.Single(store.LoadAll())
            store.Delete(op.Id)
            Assert.False(store.BackupCredentials.Has(op.Id))
        Finally
            Directory.Delete(folder, recursive:=True)
        End Try
    End Sub

    <Fact>
    Public Sub Trivial_passwords_are_refused()
        Assert.True(ScheduledBackupCredentialStore.IsTrivial(""))
        Assert.True(ScheduledBackupCredentialStore.IsTrivial("1234567"))
        Assert.True(ScheduledBackupCredentialStore.IsTrivial("aaaaaaaaaa"))
        Assert.False(ScheduledBackupCredentialStore.IsTrivial("12345678"))
    End Sub

    <Fact>
    Public Sub Export_carries_no_password_and_import_parks_a_sealed_backup_without_one()
        Dim source As String = TempFolder()
        Dim target As String = TempFolder()
        Try
            Dim from As New ScheduledStore(source)
            Dim op As ScheduledOperation = BackupOp()
            op.BackupSealed = True
            from.SaveDefinition(op)
            Assert.True(from.BackupCredentials.Write(op.Id, "correct horse battery"))
            Dim exported As String = ScheduledExportPackage.ExportToJson(from)
            Assert.DoesNotContain("correct horse", exported)
            Assert.DoesNotContain("password", exported, StringComparison.OrdinalIgnoreCase)

            Dim [to] As New ScheduledStore(target)
            Dim result As ScheduledExportImportResult = ScheduledExportPackage.ImportFromJson(exported, [to], Function(id) Nothing)
            Assert.Equal(1, result.Imported)
            Dim parked As ScheduledOperation = [to].TryLoad(op.Id)
            Assert.Equal(ScheduledHalt.Wall, parked.Halt)
            Assert.Equal(ScheduledExportPackage.BackupNoPasswordCode, parked.HaltDetail)
            Assert.True(parked.BackupSealed)
        Finally
            Directory.Delete(source, recursive:=True)
            Directory.Delete(target, recursive:=True)
        End Try
    End Sub

    ' --- the event stream (CLI-EVENT-STREAM 0.17, rule 16) -------------------------------------------------

    <Fact>
    Public Sub Result_numbers_are_read_and_an_absent_key_is_not_reported()
        Dim text As String =
            "{""schemaVersion"":1,""kind"":""run"",""data"":{}}" & vbLf &
            "{""schemaVersion"":1,""kind"":""result"",""data"":{""verdict"":""Done"",""numbers"":{""files"":12,""generation"":3,""retiredGeneration"":0,""keepCount"":7,""note"":""x""}}}" & vbLf
        Dim events As FillEvents = FillEvents.Parse(text)
        Assert.Equal(3L, events.Number("generation"))
        Assert.Equal(0L, events.Number("retiredGeneration"))
        Assert.Equal(7L, events.Number("keepCount"))
        Assert.Null(events.Number("archiveBytes"))
        Assert.Null(events.Number("note"))
        Assert.Equal(FillJudgement.Passed, events.Judge(0, False))
    End Sub

    ' --- the run ---------------------------------------------------------------------------------------

    Private Shared Function Services(present As Boolean, password As String) As ScheduledServices
        Return New ScheduledServices With {
            .Clock = Function() New DateTime(2026, 11, 12, 3, 0, 0),
            .LocateFileDo = Function() If(present, "C:\stub\filedo.exe", ""),
            .BackupPassword = Function(id As String) password,
            .LaunchFill = Function(launch As FillLaunch, ct As CancellationToken) As FillLaunchOutcome
                              Throw New InvalidOperationException("a backup must not start FileDO before its options are published")
                          End Function}
    End Function

    <Fact>
    Public Sub A_run_without_FileDO_or_without_its_generation_set_walls_and_starts_nothing()
        Dim source As String = TempFolder()
        Dim destination As String = TempFolder()
        Try
            Dim op As ScheduledOperation = BackupOp()
            op.Source.Path = source
            op.Destination.Path = destination
            Dim missing As ScheduledRunResult = New ScheduledExecutor(Services(False, "")).Run(op, CancellationToken.None)
            Assert.Equal(ScheduledRunOutcome.Wall, missing.Outcome)
            Assert.Equal("filedo-missing", missing.Detail)

            Dim unsupported As ScheduledRunResult = New ScheduledExecutor(Services(True, "")).Run(op, CancellationToken.None)
            Assert.Equal(ScheduledRunOutcome.Wall, unsupported.Outcome)
            Assert.StartsWith("backup-filedo-unsupported|", unsupported.Detail)
            Assert.Contains("C:\stub\filedo.exe", unsupported.Detail)
            Assert.Empty(Directory.GetFiles(destination))
        Finally
            Directory.Delete(source, recursive:=True)
            Directory.Delete(destination, recursive:=True)
        End Try
    End Sub

    <Fact>
    Public Sub A_sealed_run_without_a_password_waits_at_the_wall()
        Dim op As ScheduledOperation = BackupOp()
        op.BackupSealed = True
        Dim result As ScheduledRunResult = New ScheduledExecutor(Services(True, "")).Run(op, CancellationToken.None)
        Assert.Equal(ScheduledRunOutcome.Wall, result.Outcome)
        Assert.Equal(ScheduledExportPackage.BackupNoPasswordCode, result.Detail)
    End Sub

    ' --- the FileDO run (P4.1, FileDO SP-0208 spelling) --------------------------------------------------------

    <Fact>
    Public Sub Arguments_name_the_set_and_never_the_password()
        Dim args As List(Of String) = BackupCommandLine.Arguments("D:\Photos", "E:\Bak", 7, "Photos-01234567", True, "ev.jsonl", "stop")
        Assert.Equal(New String() {"backup", "D:\Photos", "to", "E:\Bak", "gen", "7", "stem", "Photos-01234567", "sec",
                                   "pe:" & BackupCommandLine.PasswordVariable, "y", "--no-ui", "--events", "ev.jsonl", "--stop-file", "stop"},
                     args.ToArray())
        Dim plain As List(Of String) = BackupCommandLine.Arguments("D:\Photos", "E:\Bak", 3, "s", False, "e", "s")
        Assert.DoesNotContain("sec", plain)
        Assert.DoesNotContain(plain, Function(a) a.StartsWith("pe:", StringComparison.Ordinal))
        Assert.Equal("Photos-01234567_003.fd-sec", BackupCommandLine.GenerationName("Photos-01234567", 3, True))
        Assert.Equal("s_120.zip", BackupCommandLine.GenerationName("s", 120, False))
    End Sub

    <Fact>
    Public Sub Help_probe_needs_both_gen_and_stem()
        Assert.True(FileDoBackupProbe.HelpNamesGenerations("filedo.exe backup D:\Photos to E:\Bak gen 7 stem Docs sec"))
        Assert.False(FileDoBackupProbe.HelpNamesGenerations("filedo.exe backup D:\Photos to E:\Bak level 9 sec"))
        Assert.False(FileDoBackupProbe.HelpNamesGenerations(""))
        Assert.False(FileDoBackupProbe.HasGenerations("C:\no-such-folder\filedo.exe"))
    End Sub

    Private Shared Function Ended(verdict As String, Optional reason As String = "") As FillEvents
        Dim text As String = ""
        If reason.Length > 0 Then
            text &= "{""schemaVersion"":1,""kind"":""finding"",""data"":{""type"":""error"",""message"":""m"",""details"":{""reason"":""" & reason & """}}}" & vbLf
        End If
        text &= "{""schemaVersion"":1,""kind"":""result"",""data"":{""verdict"":""" & verdict & """}}" & vbLf
        Return FillEvents.Parse(text)
    End Function

    <Fact>
    Public Sub Endings_follow_the_exit_classes_of_item_F()
        Assert.Equal(BackupEnding.Done, BackupCommandLine.Classify(Ended("Done"), 0, False))
        Assert.Equal(BackupEnding.NotProven, BackupCommandLine.Classify(Ended("Done"), 2, False))
        Assert.Equal(BackupEnding.Failed, BackupCommandLine.Classify(Ended("Failed"), 1, True))
        Assert.Equal(BackupEnding.DefinitionRefused, BackupCommandLine.Classify(Ended("Not proven", "backup-source-refused"), 10, False))
        Assert.Equal(BackupEnding.Obstacle, BackupCommandLine.Classify(Ended("Not proven"), 11, False))
        Assert.Equal(BackupEnding.Obstacle, BackupCommandLine.Classify(Ended("Not proven", "volume-full"), 13, False))
        Assert.Equal(BackupEnding.Obstacle, BackupCommandLine.Classify(Ended("Not proven"), 15, False))
        Assert.Equal(BackupEnding.Obstacle, BackupCommandLine.Classify(Ended("Not proven", "file-in-use"), 2, False))
        Assert.Equal(BackupEnding.NotProven, BackupCommandLine.Classify(Ended("Not proven"), 2, False))
        Assert.Equal(BackupEnding.NotProven, BackupCommandLine.Classify(Ended("Not proven"), 12, False))
        Assert.Equal(BackupEnding.Stopped, BackupCommandLine.Classify(Ended("Stopped"), 16, True))
        Assert.Equal(BackupEnding.NotProven, BackupCommandLine.Classify(Ended("Stopped"), 16, False))
        Assert.Equal(BackupEnding.NotProven, BackupCommandLine.Classify(FillEvents.Parse(""), 0, False))
        Dim refused As FillEvents = Ended("Not proven", "backup-destination-refused")
        Assert.Equal("backup-destination-refused|E:\Bak", BackupCommandLine.WallDetail(BackupEnding.DefinitionRefused, refused, 10, "D:\P", "E:\Bak", True))
        Assert.Equal("disk-full|E:\Bak", BackupCommandLine.WallDetail(BackupEnding.Obstacle, Ended("Not proven"), 13, "D:\P", "E:\Bak", True))
        Assert.Equal("source-unreachable|D:\P", BackupCommandLine.WallDetail(BackupEnding.Obstacle, Ended("Not proven"), 11, "D:\P", "E:\Bak", False))
    End Sub

    Private Shared Function Named(verdict As String, reason As String, fileJson As String) As FillEvents
        Dim text As String =
            "{""schemaVersion"":1,""kind"":""finding"",""data"":{""type"":""error"",""message"":""producer sentence"",""details"":{""reason"":""" &
            reason & """" & If(fileJson.Length > 0, ",""file"":" & fileJson, "") & "}}}" & vbLf &
            "{""schemaVersion"":1,""kind"":""result"",""data"":{""verdict"":""" & verdict & """}}" & vbLf
        Return FillEvents.Parse(text)
    End Function

    <Fact>
    Public Sub Offending_file_is_read_from_details_file_of_item_T()
        Dim inUse As FillEvents = Named("Not proven", "file-in-use", """P:\\A\\temp\\33604""")
        Assert.Equal("file-in-use", inUse.OffendingReason)
        Assert.Equal("P:\A\temp\33604", inUse.OffendingFile)
        Dim changed As FillEvents = Named("Not proven", "file-changed", """P:\\W\\PLAN\\RELEASE_QUEUE.md""")
        Assert.Equal("file-changed", changed.OffendingReason)
        Assert.Equal("P:\W\PLAN\RELEASE_QUEUE.md", changed.OffendingFile)
        ' T4: absent, null, empty, not a string is not reported.
        Assert.Equal("", Named("Not proven", "file-in-use", "").OffendingFile)
        Assert.Equal("", Named("Not proven", "file-in-use", "null").OffendingFile)
        Assert.Equal("", Named("Not proven", "file-in-use", """  """).OffendingFile)
        Assert.Equal("", Named("Not proven", "file-in-use", "7").OffendingFile)
        ' Only the two tokens carry a path.
        Assert.Equal("", Named("Not proven", "volume-full", """E:\\x""").OffendingFile)
        Assert.Equal("", Named("Not proven", "file-in-use", """" & New String("a"c, FillEvents.OffendingFileMaxLength + 1) & """").OffendingFile)
    End Sub

    <Fact>
    Public Sub Wall_and_failure_name_the_file_and_never_the_folder_as_a_file()
        Dim inUse As FillEvents = Named("Not proven", "file-in-use", """P:\\A\\temp\\33604""")
        Assert.Equal(BackupEnding.Obstacle, BackupCommandLine.Classify(inUse, 2, False))
        Assert.Equal("locked|P:\A\temp\33604", BackupCommandLine.WallDetail(BackupEnding.Obstacle, inUse, 2, "P:\A", "E:\Bak", True))
        Assert.Equal("locked-in-folder|P:\A", BackupCommandLine.WallDetail(BackupEnding.Obstacle, Ended("Not proven", "file-in-use"), 2, "P:\A", "E:\Bak", True))
        Assert.Equal("locked|E:\Bak", BackupCommandLine.WallDetail(BackupEnding.Obstacle, Ended("Not proven"), 24, "D:\P", "E:\Bak", True))

        Dim changed As FillEvents = Named("Not proven", "file-changed", """P:\\W\\PLAN\\RELEASE_QUEUE.md""")
        Assert.Equal(BackupEnding.NotProven, BackupCommandLine.Classify(changed, 2, False))
        Assert.Equal("changed|P:\W\PLAN\RELEASE_QUEUE.md", BackupCommandLine.FailureDetail(BackupEnding.NotProven, changed, "P:\W"))
        Assert.Equal("backup-not-proven|P:\W", BackupCommandLine.FailureDetail(BackupEnding.NotProven, Ended("Not proven", "file-changed"), "P:\W"))
        Assert.Equal("backup-failed|P:\W", BackupCommandLine.FailureDetail(BackupEnding.Failed, Ended("Failed"), "P:\W"))
        Assert.DoesNotContain("producer sentence", BackupCommandLine.FailureDetail(BackupEnding.NotProven, changed, "P:\W"))
    End Sub

    <Fact>
    Public Sub Last_result_names_the_file_of_a_coded_failure()
        Dim record As New ScheduledRunRecord With {.LastOutcome = ScheduledRunOutcome.Failed, .LastError = "changed|P:\W\q.md"}
        Assert.Equal(ScheduledText.DescribeDetail("changed|P:\W\q.md"), ScheduledText.NamedFileFailure(record))
        Assert.Contains("P:\W\q.md", ScheduledText.NamedFileFailure(record))
        record.LastError = "backup-not-proven|P:\W"
        Assert.Equal("", ScheduledText.NamedFileFailure(record))
        record.LastError = "locked|"
        Assert.Equal("", ScheduledText.NamedFileFailure(record))
        Dim ok As New ScheduledRunRecord With {.LastOutcome = ScheduledRunOutcome.Ok, .LastError = "locked|P:\x"}
        Assert.Equal("", ScheduledText.NamedFileFailure(ok))
        Assert.NotEqual(ScheduledText.DescribeDetail("locked|P:\A"), ScheduledText.DescribeDetail("locked-in-folder|P:\A"))
    End Sub

    Private Shared Function Launching(runFolder As String, password As String, events As String, exitCode As Integer,
                                      seen As List(Of FillLaunch)) As ScheduledServices
        Return New ScheduledServices With {
            .Clock = Function() New DateTime(2026, 11, 13, 3, 0, 0),
            .LocateFileDo = Function() "C:\stub\filedo.exe",
            .FileDoHasBackupGenerations = Function(exe As String) True,
            .BackupPassword = Function(id As String) password,
            .BackupRunFolder = Function() runFolder,
            .LaunchFill = Function(launch As FillLaunch, ct As CancellationToken) As FillLaunchOutcome
                              seen.Add(launch)
                              File.WriteAllText(launch.Arguments(launch.Arguments.IndexOf("--events") + 1), events)
                              Return New FillLaunchOutcome With {.Started = True, .ExitCode = exitCode}
                          End Function}
    End Function

    <Fact>
    Public Sub A_done_run_journals_the_generation_and_the_retired_slot_and_passes_the_password_by_environment()
        Dim source As String = TempFolder()
        Dim destination As String = TempFolder()
        Dim runs As String = TempFolder()
        Try
            Dim op As ScheduledOperation = BackupOp()
            op.Source.Path = source
            op.Destination.Path = destination
            op.BackupSealed = True
            op.BackupKeepCount = 3
            Dim seen As New List(Of FillLaunch)()
            Dim items As New List(Of ItemJournalEntry)()
            Dim events As String =
                "{""schemaVersion"":1,""kind"":""result"",""data"":{""verdict"":""Done"",""numbers"":{""files"":4,""bytes"":100,""generation"":2,""retiredGeneration"":2,""keepCount"":3}}}" & vbLf
            Dim services As ScheduledServices = Launching(runs, "correct horse battery", events, 0, seen)
            services.ItemJournal = Sub(e As ItemJournalEntry) items.Add(e)
            Dim result As ScheduledRunResult = New ScheduledExecutor(services).Run(op, CancellationToken.None)
            Assert.Equal(ScheduledRunOutcome.Ok, result.Outcome)
            Assert.Equal(4, result.Files)
            Assert.Equal(100L, result.Bytes)
            Assert.EndsWith(op.BackupStem & "_002.fd-sec", result.ArchivePath)
            Assert.Single(seen)
            Assert.DoesNotContain(seen(0).Arguments, Function(a) a.Contains("correct horse"))
            Assert.Equal("correct horse battery", seen(0).ChildEnvironment(BackupCommandLine.PasswordVariable))
            Assert.Contains(items, Function(i) i.Verb = "backup-retire" AndAlso i.Verdict = "replaced")
            Assert.Contains(items, Function(i) i.Verb = "backup" AndAlso i.Verdict = "done")
            Assert.DoesNotContain("correct horse", result.Verdict)
        Finally
            Directory.Delete(source, recursive:=True)
            Directory.Delete(destination, recursive:=True)
            Directory.Delete(runs, recursive:=True)
        End Try
    End Sub

    <Fact>
    Public Sub A_refused_definition_is_parked_and_does_not_come_back_at_its_slots()
        Dim source As String = TempFolder()
        Dim destination As String = TempFolder()
        Dim runs As String = TempFolder()
        Try
            Dim op As ScheduledOperation = BackupOp()
            op.Source.Path = source
            op.Destination.Path = destination
            Dim events As String =
                "{""schemaVersion"":1,""kind"":""finding"",""data"":{""type"":""error"",""message"":""m"",""details"":{""reason"":""backup-source-refused""}}}" & vbLf &
                "{""schemaVersion"":1,""kind"":""result"",""data"":{""verdict"":""Not proven""}}" & vbLf
            Dim executor As New ScheduledExecutor(Launching(runs, "", events, 10, New List(Of FillLaunch)()))
            Dim result As ScheduledRunResult = executor.Run(op, CancellationToken.None)
            Assert.Equal(ScheduledRunOutcome.Wall, result.Outcome)
            Assert.StartsWith("backup-source-refused|", result.Detail)
            op.Halt = result.Halt
            op.HaltDetail = result.Detail
            Assert.True(executor.Preflight(op).IsProblem)
        Finally
            Directory.Delete(source, recursive:=True)
            Directory.Delete(destination, recursive:=True)
            Directory.Delete(runs, recursive:=True)
        End Try
    End Sub

    <Fact>
    Public Sub Backup_outcomes_are_worded_from_their_codes()
        Assert.NotEqual(ScheduledText.DescribeDetail("backup-x|y"), ScheduledText.DescribeDetail("backup-source-refused|y"))
        Assert.NotEqual(ScheduledText.DescribeDetail("backup-x|y"), ScheduledText.DescribeDetail("backup-not-proven|y"))
        Assert.NotEqual(ScheduledText.DescribeDetail("backup-x|y"), ScheduledText.DescribeDetail("backup-filedo-unsupported"))
        Assert.NotEqual(ScheduledText.DescribeDetail("backup-x|y"), ScheduledText.DescribeDetail(FileDoBackupProbe.UnsupportedDatedCode))
        Assert.NotEqual(ScheduledText.DescribeDetail("backup-x|y"), ScheduledText.DescribeDetail(FileDoBackupProbe.UnsupportedSkipLinksCode))
        Assert.NotEqual(ScheduledText.DescribeDetail("backup-x|y"), ScheduledText.DescribeDetail(FileDoBackupProbe.UnsupportedExcludesCode))
        Assert.NotEqual(ScheduledText.DescribeDetail("backup-filedo-unsupported"), ScheduledText.DescribeDetail(FileDoBackupProbe.UnsupportedDatedCode))
        Assert.NotEqual(ScheduledText.DescribeDetail("backup-filedo-unsupported"), ScheduledText.DescribeDetail(FileDoBackupProbe.UnsupportedSkipLinksCode))
        Assert.NotEqual(ScheduledText.DescribeDetail("backup-filedo-unsupported"), ScheduledText.DescribeDetail(FileDoBackupProbe.UnsupportedExcludesCode))
        Assert.Contains("C:\stub\filedo.exe", ScheduledText.DescribeDetail(FileDoBackupProbe.FormatFailureDetail(FileDoBackupProbe.UnsupportedExcludesCode, "26.12.16.1400", "C:\stub\filedo.exe")))
        Assert.Contains("26.12.16.1400", ScheduledText.DescribeDetail(FileDoBackupProbe.FormatFailureDetail(FileDoBackupProbe.UnsupportedExcludesCode, "26.12.16.1400", "C:\stub\filedo.exe")))
        Assert.NotEqual(ScheduledText.DescribeDetail("backup-x|y"), ScheduledText.DescribeDetail(ScheduledExportPackage.BackupNoPasswordCode))
        Assert.NotEqual(ScheduledText.ActionName(ScheduledAction.Copy), ScheduledText.ActionName(ScheduledAction.Backup))
    End Sub

    ' --- dated retention + monthly-first + skip-links (ticket L0346) ----------------------------------------

    <Fact>
    Public Sub Json_keeps_dated_retention_monthly_and_skip_links_and_parks_unknown_retention()
        Dim op As ScheduledOperation = BackupOp()
        op.BackupRetention = BackupRetentionMode.Dated
        op.BackupKeepDays = 14
        op.BackupKeepMonthly = True
        op.BackupSkipLinks = True
        op.BackupSealed = True

        Dim text As String = ScheduledJson.Serialize(op)
        Assert.Contains("""backup_dated""", text)
        Assert.DoesNotContain("""action"": ""backup""", text)
        Assert.Contains("""backupRetention"": ""dated""", text)
        Assert.Contains("""backupKeepDays"": 14", text)
        Assert.Contains("""backupKeepMonthly"": true", text)
        Assert.Contains("""backupSkipLinks"": true", text)
        Assert.DoesNotContain("password", text, StringComparison.OrdinalIgnoreCase)

        Dim read As ScheduledOperation = ScheduledJson.Deserialize(text)
        Assert.Equal(ScheduledAction.Backup, read.Action)
        Assert.Equal(BackupRetentionMode.Dated, read.BackupRetention)
        Assert.Equal(14, read.BackupKeepDays)
        Assert.True(read.BackupKeepMonthly)
        Assert.True(read.BackupSkipLinks)
        Assert.True(read.BackupSealed)
        Assert.Equal(ScheduledHalt.None, read.Halt)

        ' An unknown retention mode parks the definition instead of silently running numbered generations.
        Dim badRetention As ScheduledOperation = ScheduledJson.Deserialize("{""id"":""n2"",""action"":""backup"",""backupRetention"":""yearly""}")
        Assert.Equal(ScheduledHalt.InvalidDefinition, badRetention.Halt)
    End Sub

    <Fact>
    Public Sub Dated_arguments_probe_and_timestamp_parser_follow_contract_018()
        Dim datedArgs As List(Of String) = BackupCommandLine.Arguments(
            "D:\Photos", "E:\Bak", BackupRetentionMode.Dated, 7, 7, True, True, "Photos-01234567", True, "ev.jsonl", "stop")
        Assert.Equal(New String() {"backup", "D:\Photos", "to", "E:\Bak", "keep-days", "7", "keep-monthly", "stem",
                                   "Photos-01234567", "skip-links", "sec", "pe:" & BackupCommandLine.PasswordVariable,
                                   "y", "--no-ui", "--events", "ev.jsonl", "--stop-file", "stop"},
                     datedArgs.ToArray())

        Dim genSkipArgs As List(Of String) = BackupCommandLine.Arguments(
            "D:\Photos", "E:\Bak", BackupRetentionMode.Generations, 5, 7, False, True, "Photos-01234567", False, "ev.jsonl", "stop")
        Assert.Contains("gen", genSkipArgs)
        Assert.Contains("skip-links", genSkipArgs)
        Assert.DoesNotContain("keep-days", genSkipArgs)

        Assert.True(FileDoBackupProbe.HelpNamesDatedRetention("filedo.exe backup D:\P to E:\B stem Docs keep-days 7 keep-monthly sec"))
        Assert.False(FileDoBackupProbe.HelpNamesDatedRetention("filedo.exe backup D:\P to E:\B gen 7 stem Docs sec"))
        Assert.False(FileDoBackupProbe.HelpNamesDatedRetention("filedo.exe backup D:\P to E:\B keep-days 7 stem Docs"))
        Assert.True(FileDoBackupProbe.HelpNamesSkipLinks("filedo.exe backup D:\Data skip-links"))
        Assert.False(FileDoBackupProbe.HelpNamesSkipLinks("filedo.exe backup D:\Data gen 7"))
        Assert.False(FileDoBackupProbe.HasDatedRetention("C:\no-such-folder\filedo.exe"))
        Assert.False(FileDoBackupProbe.HasSkipLinks("C:\no-such-folder\filedo.exe"))

        Dim stamp As DateTime
        Assert.True(BackupCommandLine.TryParseDatedArchiveStamp("Photos-01234567-2611171300.zip", "Photos-01234567", ".zip", stamp))
        Assert.Equal(New DateTime(2026, 11, 17, 13, 0, 0), stamp)
        Assert.False(BackupCommandLine.TryParseDatedArchiveStamp("Photos-01234567-2602291300.zip", "Photos-01234567", ".zip", stamp))
        Assert.False(BackupCommandLine.TryParseDatedArchiveStamp("Other-2611171300.zip", "Photos-01234567", ".zip", stamp))
    End Sub

    <Fact>
    Public Sub Dated_run_without_dated_filedo_support_walls_without_falling_back_to_generations()
        Dim source As String = TempFolder()
        Dim destination As String = TempFolder()
        Dim runs As String = TempFolder()
        Try
            Dim op As ScheduledOperation = BackupOp()
            op.Source.Path = source
            op.Destination.Path = destination
            op.BackupRetention = BackupRetentionMode.Dated
            op.BackupKeepDays = 7
            op.BackupKeepMonthly = True
            Dim launched As Boolean = False
            Dim services As New ScheduledServices With {
                .LocateFileDo = Function() "C:\stub\filedo.exe",
                .FileDoHasBackupGenerations = Function(exe As String) True,
                .FileDoHasBackupDatedRetention = Function(exe As String) False,
                .BackupRunFolder = Function() runs,
                .LaunchFill = Function(launch As FillLaunch, ct As CancellationToken) As FillLaunchOutcome
                                  launched = True
                                  Return New FillLaunchOutcome With {.Started = True, .ExitCode = 0}
                              End Function}
            Dim result As ScheduledRunResult = New ScheduledExecutor(services).Run(op, CancellationToken.None)
            Assert.Equal(ScheduledRunOutcome.Wall, result.Outcome)
            Assert.StartsWith(FileDoBackupProbe.UnsupportedDatedCode & "|", result.Detail)
            Assert.Contains("C:\stub\filedo.exe", result.Detail)
            Assert.False(launched)
        Finally
            Directory.Delete(source, recursive:=True)
            Directory.Delete(destination, recursive:=True)
            Directory.Delete(runs, recursive:=True)
        End Try
    End Sub

    <Fact>
    Public Sub Dated_done_run_journals_published_file_every_retired_file_skipped_links_and_numbers()
        Dim source As String = TempFolder()
        Dim destination As String = TempFolder()
        Dim runs As String = TempFolder()
        Try
            Dim op As ScheduledOperation = BackupOp()
            op.Source.Path = source
            op.Destination.Path = destination
            op.BackupRetention = BackupRetentionMode.Dated
            op.BackupKeepDays = 7
            op.BackupKeepMonthly = True
            op.BackupSkipLinks = True
            Dim stem As String = op.BackupStem

            Dim monthlyKeep As String = Path.Combine(destination, stem & "-2610011300.zip")
            Dim retiredA As String = Path.Combine(destination, stem & "-2610021300.zip")
            Dim retiredB As String = Path.Combine(destination, stem & "-2610051300.zip")
            Dim foreign As String = Path.Combine(destination, "notes.txt")
            File.WriteAllText(monthlyKeep, "keep")
            File.WriteAllText(retiredA, "old-a")
            File.WriteAllText(retiredB, "old-b")
            File.WriteAllText(foreign, "other")

            Dim seen As New List(Of FillLaunch)()
            Dim items As New List(Of ItemJournalEntry)()
            Dim events As String =
                "{""schemaVersion"":1,""kind"":""finding"",""data"":{""type"":""info"",""message"":""Link skipped"",""details"":{""skippedLink"":""D:\\Photos\\linkA""}}}" & vbLf &
                "{""schemaVersion"":1,""kind"":""result"",""data"":{""verdict"":""Done"",""numbers"":{""files"":10,""bytes"":2048,""archiveBytes"":1024,""retiredCount"":2,""keptCount"":2,""keepDays"":7,""monthlyKept"":1}}}" & vbLf
            Dim services As New ScheduledServices With {
                .Clock = Function() New DateTime(2026, 11, 17, 13, 0, 0),
                .LocateFileDo = Function() "C:\stub\filedo.exe",
                .FileDoHasBackupGenerations = Function(exe As String) True,
                .FileDoHasBackupDatedRetention = Function(exe As String) True,
                .FileDoHasBackupSkipLinks = Function(exe As String) True,
                .BackupRunFolder = Function() runs,
                .ItemJournal = Sub(e As ItemJournalEntry) items.Add(e),
                .LaunchFill = Function(launch As FillLaunch, ct As CancellationToken) As FillLaunchOutcome
                                  seen.Add(launch)
                                  File.Delete(retiredA)
                                  File.Delete(retiredB)
                                  File.WriteAllText(Path.Combine(destination, stem & "-2611171300.zip"), "new")
                                  File.WriteAllText(launch.Arguments(launch.Arguments.IndexOf("--events") + 1), events)
                                  Return New FillLaunchOutcome With {.Started = True, .ExitCode = 0}
                              End Function}

            Dim result As ScheduledRunResult = New ScheduledExecutor(services).Run(op, CancellationToken.None)
            Assert.Equal(ScheduledRunOutcome.Ok, result.Outcome)
            Assert.Equal(10, result.Files)
            Assert.Equal(2048L, result.Bytes)
            Assert.Equal(1, result.Skipped)
            Assert.EndsWith(stem & "-2611171300.zip", result.ArchivePath)
            Assert.Contains("mode=dated;retiredCount=2;keptCount=2;keepDays=7;monthlyKept=1", result.Verdict)
            Assert.Contains("skippedLinks=1", result.Verdict)
            Assert.False(String.IsNullOrWhiteSpace(ScheduledText.RecordedVerdictText(result.Verdict)))
            Assert.Contains(items, Function(i) i.Verb = "backup-retire" AndAlso i.Source = retiredA AndAlso i.Verdict = "retired")
            Assert.Contains(items, Function(i) i.Verb = "backup-retire" AndAlso i.Source = retiredB AndAlso i.Verdict = "retired")
            Assert.Contains(items, Function(i) i.Verb = "backup-skip-link" AndAlso i.Source = "D:\Photos\linkA" AndAlso i.Verdict = "skipped")
            Assert.Contains(items, Function(i) i.Verb = "backup" AndAlso i.Destination = result.ArchivePath AndAlso i.Verdict = "done")
        Finally
            Directory.Delete(source, recursive:=True)
            Directory.Delete(destination, recursive:=True)
            Directory.Delete(runs, recursive:=True)
        End Try
    End Sub

    <Fact>
    Public Sub Container_exit_codes_20_to_24_keep_outcomes_distinct_and_follow_cli_event_stream_0_19()
        Assert.Equal(BackupEnding.ContainerCredentialOrTamper, BackupCommandLine.Classify(Ended("Failed"), 20, False))
        Assert.Equal(BackupEnding.ContainerCredentialOrTamper, BackupCommandLine.Classify(Ended("Failed"), 20, True))
        Assert.Equal(BackupEnding.ContainerDamaged, BackupCommandLine.Classify(Ended("Failed"), 21, False))
        Assert.Equal(BackupEnding.ContainerDamaged, BackupCommandLine.Classify(Ended("Failed"), 21, True))
        Assert.Equal(BackupEnding.NotProven, BackupCommandLine.Classify(Ended("Failed"), 22, False))
        Assert.Equal(BackupEnding.NotProven, BackupCommandLine.Classify(Ended("Failed"), 23, False))
        Assert.Equal(BackupEnding.NotProven, BackupCommandLine.Classify(Ended("Failed"), 24, False))

        Assert.Equal(BackupEnding.ContainerUnsupported, BackupCommandLine.Classify(Ended("Not proven"), 22, False))
        Assert.Equal(BackupEnding.NotProven, BackupCommandLine.Classify(Ended("Not proven"), 23, False))
        Assert.Equal(BackupEnding.Obstacle, BackupCommandLine.Classify(Ended("Not proven"), 24, False))
        Assert.Equal("locked|E:\Bak", BackupCommandLine.WallDetail(BackupEnding.Obstacle, Ended("Not proven"), 24, "D:\P", "E:\Bak", True))
        Assert.Equal(BackupEnding.NotProven, BackupCommandLine.Classify(Ended("Not proven"), 12, False))
        Assert.Equal(BackupEnding.NotProven, BackupCommandLine.Classify(Ended("Not proven"), 14, False))
        Assert.Equal(BackupEnding.NotProven, BackupCommandLine.Classify(Ended("Not proven"), 20, False))
        Assert.Equal(BackupEnding.NotProven, BackupCommandLine.Classify(Ended("Not proven"), 21, False))
        Assert.Equal(BackupEnding.NotProven, BackupCommandLine.Classify(Ended("Stopped"), 0, True))

        Dim fallback As String = ScheduledText.DescribeDetail("backup-x|D:\P")
        Dim credMsg As String = ScheduledText.DescribeDetail("backup-container-credential|D:\P")
        Dim dmgMsg As String = ScheduledText.DescribeDetail("backup-container-damaged|D:\P")
        Dim unsupMsg As String = ScheduledText.DescribeDetail("backup-container-unsupported|D:\P")
        Assert.NotEqual(fallback, credMsg)
        Assert.NotEqual(fallback, dmgMsg)
        Assert.NotEqual(fallback, unsupMsg)
        Assert.Equal(3, New HashSet(Of String) From {credMsg, dmgMsg, unsupMsg}.Count)
    End Sub

    <Fact>
    Public Sub Sealed_backup_executor_records_distinct_container_errors_for_20_21_22()
        Dim source As String = TempFolder()
        Dim destination As String = TempFolder()
        Dim runs As String = TempFolder()
        Try
            For Each spec In {
                Tuple.Create("Failed", 20, "backup-container-credential", "container-credential-or-tamper"),
                Tuple.Create("Failed", 21, "backup-container-damaged", "container-damaged"),
                Tuple.Create("Not proven", 22, "backup-container-unsupported", "container-unsupported")
            }
                Dim op As ScheduledOperation = BackupOp()
                op.Source.Path = source
                op.Destination.Path = destination
                op.BackupSealed = True
                Dim items As New List(Of ItemJournalEntry)()
                Dim events As String = "{""schemaVersion"":1,""kind"":""result"",""data"":{""verdict"":""" & spec.Item1 & """}}" & vbLf
                Dim services As ScheduledServices = Launching(runs, "secret-pass", events, spec.Item2, New List(Of FillLaunch)())
                services.ItemJournal = Sub(e As ItemJournalEntry) items.Add(e)
                Dim result As ScheduledRunResult = New ScheduledExecutor(services).Run(op, CancellationToken.None)
                Assert.Equal(ScheduledRunOutcome.Failed, result.Outcome)
                Assert.Equal(spec.Item3 & "|" & source, result.FirstError)
                Assert.Contains(items, Function(i) i.Verb = "backup" AndAlso i.Verdict = spec.Item4)
            Next
        Finally
            Directory.Delete(source, recursive:=True)
            Directory.Delete(destination, recursive:=True)
            Directory.Delete(runs, recursive:=True)
        End Try
    End Sub

    <Fact>
    Public Sub Backup_excludes_round_trip_through_json_store_and_omit_when_empty_or_non_backup()
        Dim op As ScheduledOperation = BackupOp()
        op.BackupExcludeDirs = " obj ; bin ; "
        op.BackupExcludeFiles = " *.tmp ; *.bak "

        Dim cloned As ScheduledOperation = op.Clone()
        Assert.Equal(op.BackupExcludeDirs, cloned.BackupExcludeDirs)
        Assert.Equal(op.BackupExcludeFiles, cloned.BackupExcludeFiles)

        Dim json As String = ScheduledJson.Serialize(op)
        Assert.Contains("""backupExcludeDirs"": ""obj;bin""", json)
        Assert.Contains("""backupExcludeFiles"": ""*.tmp;*.bak""", json)

        Dim read As ScheduledOperation = ScheduledJson.Deserialize(json)
        Assert.Equal("obj;bin", read.BackupExcludeDirs)
        Assert.Equal("*.tmp;*.bak", read.BackupExcludeFiles)

        ' Absent fields read as empty and are omitted when empty or non-backup (SCHEDULED-OPERATIONS 0.4).
        Dim emptyOp As ScheduledOperation = BackupOp()
        Dim emptyJson As String = ScheduledJson.Serialize(emptyOp)
        Assert.DoesNotContain("backupExcludeDirs", emptyJson)
        Assert.DoesNotContain("backupExcludeFiles", emptyJson)
        Dim readEmpty As ScheduledOperation = ScheduledJson.Deserialize(emptyJson)
        Assert.Equal("", readEmpty.BackupExcludeDirs)
        Assert.Equal("", readEmpty.BackupExcludeFiles)

        Dim copyOp As ScheduledOperation = BackupOp()
        copyOp.Action = ScheduledAction.Copy
        copyOp.BackupExcludeDirs = "obj"
        copyOp.BackupExcludeFiles = "*.tmp"
        Dim copyJson As String = ScheduledJson.Serialize(copyOp)
        Assert.DoesNotContain("backupExcludeDirs", copyJson)
        Assert.DoesNotContain("backupExcludeFiles", copyJson)

        ' Store patch removes owned optional exclude members when cleared on a later save.
        Dim folder As String = TempFolder()
        Try
            Dim store As New ScheduledStore(folder)
            Assert.Equal(ScheduledSaveOutcome.Saved, store.SaveDefinition(read))
            Dim storedPath As String = Path.Combine(folder, read.Id & ".json")
            Assert.Contains("backupExcludeDirs", File.ReadAllText(storedPath))

            read.BackupExcludeDirs = ""
            read.BackupExcludeFiles = ""
            Assert.Equal(ScheduledSaveOutcome.Saved, store.SaveDefinition(read))
            Dim updatedText As String = File.ReadAllText(storedPath)
            Assert.DoesNotContain("backupExcludeDirs", updatedText)
            Assert.DoesNotContain("backupExcludeFiles", updatedText)
        Finally
            Directory.Delete(folder, recursive:=True)
        End Try
    End Sub

    <Fact>
    Public Sub Backup_command_line_emits_repeatable_exclude_flags_and_stays_identical_when_empty()
        Dim baseline As List(Of String) = BackupCommandLine.Arguments(
            "D:\Work", "E:\Backups", BackupRetentionMode.Generations, 7, 7, False, False,
            "work-01", False, "C:\t\e.jsonl", "C:\t\s.stop")
        Dim emptyExcludes As List(Of String) = BackupCommandLine.Arguments(
            "D:\Work", "E:\Backups", BackupRetentionMode.Generations, 7, 7, False, False,
            "work-01", False, "C:\t\e.jsonl", "C:\t\s.stop", "", "")
        Assert.Equal(baseline, emptyExcludes)

        Dim withExcludes As List(Of String) = BackupCommandLine.Arguments(
            "D:\Work", "E:\Backups", BackupRetentionMode.Generations, 7, 7, False, True,
            "work-01", False, "C:\t\e.jsonl", "C:\t\s.stop", "obj;bin", "*.tmp;*.bak")
        Assert.Equal(New String() {
            "backup", "D:\Work", "to", "E:\Backups", "gen", "7", "stem", "work-01", "skip-links",
            "--exclude-dir", "obj", "--exclude-dir", "bin",
            "--exclude-file", "*.tmp", "--exclude-file", "*.bak",
            "y", "--no-ui", "--events", "C:\t\e.jsonl", "--stop-file", "C:\t\s.stop"
        }, withExcludes.ToArray())
    End Sub

    <Fact>
    Public Sub Backup_exclude_probe_matches_backup_usage_only_not_copy()
        Dim copyOnlyHelp As String =
            "  copy" & vbLf &
            "    Usage: filedo copy <src> <dst> [--exclude-dir <name>] [--exclude-file <glob>]" & vbLf &
            "  backup" & vbLf &
            "    Usage: filedo backup <src> [to <dst>] [gen <N>] [stem <stem>]"
        Assert.False(FileDoBackupProbe.HelpNamesBackupExcludes(copyOnlyHelp))

        Dim backupWithExcludes As String =
            "  backup (aliases: -backup)" & vbLf &
            "    Usage: filedo backup <src> [to <dst>] [skip-links] [gen <N>] [--exclude-dir <name>] [--exclude-file <glob>] [y]"
        Assert.True(FileDoBackupProbe.HelpNamesBackupExcludes(backupWithExcludes))
    End Sub

    <Fact>
    Public Sub Backup_executor_passes_exclude_flags_and_walls_when_filedo_lacks_support()
        Dim source As String = TempFolder()
        Dim destination As String = TempFolder()
        Dim runs As String = TempFolder()
        Try
            Dim op As ScheduledOperation = BackupOp()
            op.Source.Path = source
            op.Destination.Path = destination
            op.BackupExcludeDirs = "obj;node_modules"
            op.BackupExcludeFiles = "*.tmp"

            Dim unsupportedServices As ScheduledServices = Launching(runs, "", "", 0, New List(Of FillLaunch)())
            unsupportedServices.FileDoHasBackupExcludes = Function(exe As String) False
            Dim walled As ScheduledRunResult = New ScheduledExecutor(unsupportedServices).Run(op, CancellationToken.None)
            Assert.Equal(ScheduledRunOutcome.Wall, walled.Outcome)
            Assert.StartsWith(FileDoBackupProbe.UnsupportedExcludesCode & "|", walled.Detail)
            Assert.Contains("C:\stub\filedo.exe", walled.Detail)

            Dim seen As New List(Of FillLaunch)()
            Dim events As String = "{""schemaVersion"":1,""kind"":""result"",""data"":{""verdict"":""Done"",""numbers"":{""generation"":1,""keepCount"":7,""files"":2,""bytes"":64}}}" & vbLf
            Dim services As ScheduledServices = Launching(runs, "", events, 0, seen)
            services.FileDoHasBackupExcludes = Function(exe As String) True
            Dim result As ScheduledRunResult = New ScheduledExecutor(services).Run(op, CancellationToken.None)
            Assert.Equal(ScheduledRunOutcome.Ok, result.Outcome)
            Assert.Single(seen)
            Dim args As List(Of String) = seen(0).Arguments
            Dim dirIndex As Integer = args.IndexOf("--exclude-dir")
            Assert.True(dirIndex > 0)
            Assert.Equal("obj", args(dirIndex + 1))
            Assert.Equal("--exclude-dir", args(dirIndex + 2))
            Assert.Equal("node_modules", args(dirIndex + 3))
            Dim fileIndex As Integer = args.IndexOf("--exclude-file")
            Assert.True(fileIndex > 0)
            Assert.Equal("*.tmp", args(fileIndex + 1))
        Finally
            Directory.Delete(source, recursive:=True)
            Directory.Delete(destination, recursive:=True)
            Directory.Delete(runs, recursive:=True)
        End Try
    End Sub

    <Fact>
    Public Sub Backup_falls_back_past_stale_filedo_to_capable_candidate_and_reports_specific_missing_capability()
        Dim source As String = TempFolder()
        Dim destination As String = TempFolder()
        Dim runs As String = TempFolder()
        Try
            Dim op As ScheduledOperation = BackupOp()
            op.Source.Path = source
            op.Destination.Path = destination
            op.BackupRetention = BackupRetentionMode.Dated
            op.BackupKeepDays = 7
            op.BackupKeepMonthly = True
            op.BackupSkipLinks = True
            op.BackupExcludeDirs = "cache"

            Dim staleExe As String = "C:\bundled\filedo\filedo.exe"
            Dim newerExe As String = "C:\Program Files\FileDO\filedo.exe"
            Dim ancientExe As String = "C:\old\filedo.exe"

            ' Stale bundled lacks excludes, newer installed supports all options -> launches newerExe.
            Dim seen As New List(Of FillLaunch)()
            Dim events As String = "{""schemaVersion"":1,""kind"":""result"",""data"":{""verdict"":""Done"",""numbers"":{""keptCount"":1,""retiredCount"":0,""keepDays"":7,""monthlyKept"":0,""files"":2,""bytes"":64}}}" & vbLf
            Dim fallbackServices As ScheduledServices = Launching(runs, "", events, 0, seen)
            fallbackServices.LocateFileDoCandidates = Function() New String() {staleExe, newerExe}
            fallbackServices.FileDoHasBackupDatedRetention = Function(exe As String) True
            fallbackServices.FileDoHasBackupSkipLinks = Function(exe As String) True
            fallbackServices.FileDoHasBackupExcludes = Function(exe As String) String.Equals(exe, newerExe, StringComparison.OrdinalIgnoreCase)

            Dim okResult As ScheduledRunResult = New ScheduledExecutor(fallbackServices).Run(op, CancellationToken.None)
            Assert.Equal(ScheduledRunOutcome.Ok, okResult.Outcome)
            Assert.Single(seen)
            Assert.Equal(newerExe, seen(0).Exe)

            ' Skip-links missing -> distinct skip-links code.
            Dim noSkipServices As ScheduledServices = Launching(runs, "", "", 0, New List(Of FillLaunch)())
            noSkipServices.LocateFileDoCandidates = Function() New String() {staleExe}
            noSkipServices.FileDoHasBackupDatedRetention = Function(exe As String) True
            noSkipServices.FileDoHasBackupSkipLinks = Function(exe As String) False
            noSkipServices.FileDoHasBackupExcludes = Function(exe As String) True
            Dim skipWall As ScheduledRunResult = New ScheduledExecutor(noSkipServices).Run(op, CancellationToken.None)
            Assert.Equal(ScheduledRunOutcome.Wall, skipWall.Outcome)
            Assert.StartsWith(FileDoBackupProbe.UnsupportedSkipLinksCode & "|", skipWall.Detail)
            Assert.Contains(staleExe, skipWall.Detail)

            ' When neither candidate satisfies all options, report the best-matching candidate's missing capability.
            Dim twoIncapableServices As ScheduledServices = Launching(runs, "", "", 0, New List(Of FillLaunch)())
            twoIncapableServices.LocateFileDoCandidates = Function() New String() {staleExe, ancientExe}
            twoIncapableServices.FileDoHasBackupDatedRetention = Function(exe As String) String.Equals(exe, staleExe, StringComparison.OrdinalIgnoreCase)
            twoIncapableServices.FileDoHasBackupSkipLinks = Function(exe As String) String.Equals(exe, staleExe, StringComparison.OrdinalIgnoreCase)
            twoIncapableServices.FileDoHasBackupExcludes = Function(exe As String) False
            Dim bestWall As ScheduledRunResult = New ScheduledExecutor(twoIncapableServices).Run(op, CancellationToken.None)
            Assert.Equal(ScheduledRunOutcome.Wall, bestWall.Outcome)
            Assert.StartsWith(FileDoBackupProbe.UnsupportedExcludesCode & "|", bestWall.Detail)
            Assert.Contains(staleExe, bestWall.Detail)
        Finally
            Directory.Delete(source, recursive:=True)
            Directory.Delete(destination, recursive:=True)
            Directory.Delete(runs, recursive:=True)
        End Try
    End Sub

    <Fact>
    Public Sub Cleared_and_uncleared_partial_findings_are_read_with_item_t4_safety_and_number_is_optional()
        Dim text As String =
            "{""schemaVersion"":1,""kind"":""finding"",""data"":{""type"":""info"",""message"":""removed"",""details"":{""reason"":""partial-cleared"",""file"":""E:\\Bak\\set-2612010100.zip.filedo-partial""}}}" & vbLf &
            "{""schemaVersion"":1,""kind"":""finding"",""data"":{""type"":""warning"",""message"":""locked"",""details"":{""reason"":""partial-not-cleared"",""file"":""E:\\Bak\\set-2612020100.zip.filedo-partial""}}}" & vbLf &
            "{""schemaVersion"":1,""kind"":""finding"",""data"":{""type"":""warning"",""message"":""source busy"",""details"":{""reason"":""file-in-use"",""file"":""D:\\Src\\busy.bin""}}}" & vbLf &
            "{""schemaVersion"":1,""kind"":""finding"",""data"":{""type"":""info"",""message"":""wrong type"",""details"":{""reason"":""partial-not-cleared"",""file"":""E:\\Bak\\wrong1.filedo-partial""}}}" & vbLf &
            "{""schemaVersion"":1,""kind"":""finding"",""data"":{""type"":""warning"",""message"":""wrong type"",""details"":{""reason"":""partial-cleared"",""file"":""E:\\Bak\\wrong2.filedo-partial""}}}" & vbLf &
            "{""schemaVersion"":1,""kind"":""finding"",""data"":{""type"":""info"",""details"":{""reason"":""partial-cleared""}}}" & vbLf &
            "{""schemaVersion"":1,""kind"":""finding"",""data"":{""type"":""info"",""details"":{""reason"":""partial-cleared"",""file"":null}}}" & vbLf &
            "{""schemaVersion"":1,""kind"":""finding"",""data"":{""type"":""info"",""details"":{""reason"":""partial-cleared"",""file"":""   ""}}}" & vbLf &
            "{""schemaVersion"":1,""kind"":""finding"",""data"":{""type"":""warning"",""details"":{""reason"":""partial-not-cleared"",""file"":42}}}" & vbLf &
            "{""schemaVersion"":1,""kind"":""finding"",""data"":{""type"":""warning"",""details"":{""reason"":""partial-not-cleared"",""file"":""E:\\Bak\\bad\u0007name.filedo-partial""}}}" & vbLf &
            "{""schemaVersion"":1,""kind"":""finding"",""data"":{""type"":""info"",""details"":{""reason"":""partial-cleared"",""file"":""" & New String("a"c, FillEvents.OffendingFileMaxLength + 1) & """}}}" & vbLf &
            "{""schemaVersion"":1,""kind"":""result"",""data"":{""verdict"":""Done"",""numbers"":{""clearedPartials"":1}}}" & vbLf
        Dim parsed As FillEvents = FillEvents.Parse(text)
        Assert.Equal(1L, parsed.ClearedPartials)
        Assert.Single(parsed.ClearedPartialFiles)
        Assert.Equal("E:\Bak\set-2612010100.zip.filedo-partial", parsed.ClearedPartialFiles(0))
        Assert.Single(parsed.UnclearedPartialFiles)
        Assert.Equal("E:\Bak\set-2612020100.zip.filedo-partial", parsed.UnclearedPartialFiles(0))
        Assert.Equal("", parsed.OffendingFile)

        Dim older As FillEvents = FillEvents.Parse(
            "{""schemaVersion"":1,""kind"":""result"",""data"":{""verdict"":""Done"",""numbers"":{""files"":2,""bytes"":64}}}" & vbLf)
        Assert.False(older.ClearedPartials.HasValue)
        Assert.Empty(older.ClearedPartialFiles)
        Assert.Empty(older.UnclearedPartialFiles)

        Dim zero As FillEvents = FillEvents.Parse(
            "{""schemaVersion"":1,""kind"":""result"",""data"":{""verdict"":""Done"",""numbers"":{""clearedPartials"":0}}}" & vbLf)
        Assert.Equal(0L, zero.ClearedPartials)
    End Sub

    <Fact>
    Public Sub Verdict_includes_cleared_partials_only_when_positive_and_round_trips()
        Dim isDated As Boolean = False
        Dim gen, retiredGen, retiredCount, keptCount, keepDays, monthlyKept, skippedLinks, clearedPartials As Long?

        ' Older FileDO (absent clearedPartials) and explicit 0 both omit clearedPartials from Verdict.
        Dim absentEvents As FillEvents = FillEvents.Parse(
            "{""schemaVersion"":1,""kind"":""result"",""data"":{""verdict"":""Done"",""numbers"":{""generation"":2,""keepCount"":3,""files"":4,""bytes"":100}}}" & vbLf)
        Dim absentVerdict As String = BackupCommandLine.Verdict(absentEvents, 0, BackupRetentionMode.Generations, 0)
        Assert.DoesNotContain("clearedPartials", absentVerdict)
        BackupCommandLine.TryParseVerdict(absentVerdict, isDated, gen, retiredGen, retiredCount, keptCount, keepDays, monthlyKept, skippedLinks, clearedPartials)
        Assert.False(clearedPartials.HasValue)

        Dim zeroEvents As FillEvents = FillEvents.Parse(
            "{""schemaVersion"":1,""kind"":""result"",""data"":{""verdict"":""Done"",""numbers"":{""generation"":2,""keepCount"":3,""files"":4,""bytes"":100,""clearedPartials"":0}}}" & vbLf)
        Dim zeroVerdict As String = BackupCommandLine.Verdict(zeroEvents, 0, BackupRetentionMode.Generations, 0)
        Assert.DoesNotContain("clearedPartials", zeroVerdict)

        ' Positive clearedPartials round-trips for both numbered and dated sets.
        Dim genEvents As FillEvents = FillEvents.Parse(
            "{""schemaVersion"":1,""kind"":""result"",""data"":{""verdict"":""Done"",""numbers"":{""generation"":2,""keepCount"":3,""files"":4,""bytes"":100,""clearedPartials"":2}}}" & vbLf)
        Dim genVerdict As String = BackupCommandLine.Verdict(genEvents, 0, BackupRetentionMode.Generations, 1)
        Assert.EndsWith(";clearedPartials=2", genVerdict)
        BackupCommandLine.TryParseVerdict(genVerdict, isDated, gen, retiredGen, retiredCount, keptCount, keepDays, monthlyKept, skippedLinks, clearedPartials)
        Assert.False(isDated)
        Assert.Equal(2L, gen)
        Assert.Equal(1L, skippedLinks)
        Assert.Equal(2L, clearedPartials)

        Dim datedEvents As FillEvents = FillEvents.Parse(
            "{""schemaVersion"":1,""kind"":""result"",""data"":{""verdict"":""Done"",""numbers"":{""retiredCount"":1,""keptCount"":2,""keepDays"":7,""monthlyKept"":0,""files"":4,""bytes"":100,""clearedPartials"":3}}}" & vbLf)
        Dim datedVerdict As String = BackupCommandLine.Verdict(datedEvents, 0, BackupRetentionMode.Dated, 0)
        Assert.EndsWith(";clearedPartials=3", datedVerdict)
        BackupCommandLine.TryParseVerdict(datedVerdict, isDated, gen, retiredGen, retiredCount, keptCount, keepDays, monthlyKept, skippedLinks, clearedPartials)
        Assert.True(isDated)
        Assert.Equal(7L, keepDays)
        Assert.Equal(3L, clearedPartials)

        ' Legacy 9-argument overload still parses existing fields cleanly.
        BackupCommandLine.TryParseVerdict(datedVerdict, isDated, gen, retiredGen, retiredCount, keptCount, keepDays, monthlyKept, skippedLinks)
        Assert.True(isDated)
        Assert.Equal(7L, keepDays)

        ' Explicit 0 parses as 0; negative values stay Nothing.
        BackupCommandLine.TryParseVerdict("backup:gen=1;clearedPartials=0;exit=0", isDated, gen, retiredGen, retiredCount, keptCount, keepDays, monthlyKept, skippedLinks, clearedPartials)
        Assert.Equal(0L, clearedPartials)
        BackupCommandLine.TryParseVerdict("backup:gen=1;clearedPartials=-1;exit=0", isDated, gen, retiredGen, retiredCount, keptCount, keepDays, monthlyKept, skippedLinks, clearedPartials)
        Assert.False(clearedPartials.HasValue)
    End Sub

    <Fact>
    Public Sub Generations_and_dated_local_done_runs_journal_cleared_and_uncleared_partials()
        Dim source As String = TempFolder()
        Dim destination As String = TempFolder()
        Dim runs As String = TempFolder()
        Try
            Dim clearedPath As String = Path.Combine(destination, "old.zip.filedo-partial")
            Dim leftoverPath As String = Path.Combine(destination, "locked.zip.filedo-partial")
            Dim escapedCleared As String = clearedPath.Replace("\", "\\")
            Dim escapedLeftover As String = leftoverPath.Replace("\", "\\")

            ' Numbered generation set.
            Dim genOp As ScheduledOperation = BackupOp()
            genOp.Source.Path = source
            genOp.Destination.Path = destination
            Dim genItems As New List(Of ItemJournalEntry)()
            Dim genEvents As String =
                "{""schemaVersion"":1,""kind"":""finding"",""data"":{""type"":""info"",""message"":""removed"",""details"":{""reason"":""partial-cleared"",""file"":""" & escapedCleared & """}}}" & vbLf &
                "{""schemaVersion"":1,""kind"":""finding"",""data"":{""type"":""warning"",""message"":""locked"",""details"":{""reason"":""partial-not-cleared"",""file"":""" & escapedLeftover & """}}}" & vbLf &
                "{""schemaVersion"":1,""kind"":""result"",""data"":{""verdict"":""Done"",""numbers"":{""files"":3,""bytes"":90,""generation"":1,""keepCount"":3,""clearedPartials"":1}}}" & vbLf
            Dim genServices As ScheduledServices = Launching(runs, "", genEvents, 0, New List(Of FillLaunch)())
            genServices.ItemJournal = Sub(e As ItemJournalEntry) genItems.Add(e)
            Dim genResult As ScheduledRunResult = New ScheduledExecutor(genServices).Run(genOp, CancellationToken.None)
            Assert.Equal(ScheduledRunOutcome.Ok, genResult.Outcome)
            Assert.Contains(";clearedPartials=1", genResult.Verdict)
            Assert.Contains(genItems, Function(i) i.Verb = "backup-partial-clear" AndAlso i.Source = clearedPath AndAlso i.Destination = genResult.ArchivePath AndAlso i.Verdict = "cleared")
            Assert.Contains(genItems, Function(i) i.Verb = "backup-partial-clear" AndAlso i.Source = leftoverPath AndAlso i.Destination = genResult.ArchivePath AndAlso i.Verdict = "leftover")

            ' Dated retention set.
            Dim datedOp As ScheduledOperation = BackupOp()
            datedOp.Source.Path = source
            datedOp.Destination.Path = destination
            datedOp.BackupRetention = BackupRetentionMode.Dated
            datedOp.BackupKeepDays = 7
            Dim stem As String = datedOp.BackupStem
            Dim datedItems As New List(Of ItemJournalEntry)()
            Dim datedEvents As String =
                "{""schemaVersion"":1,""kind"":""finding"",""data"":{""type"":""info"",""message"":""removed"",""details"":{""reason"":""partial-cleared"",""file"":""" & escapedCleared & """}}}" & vbLf &
                "{""schemaVersion"":1,""kind"":""finding"",""data"":{""type"":""warning"",""message"":""locked"",""details"":{""reason"":""partial-not-cleared"",""file"":""" & escapedLeftover & """}}}" & vbLf &
                "{""schemaVersion"":1,""kind"":""result"",""data"":{""verdict"":""Done"",""numbers"":{""files"":3,""bytes"":90,""retiredCount"":0,""keptCount"":1,""keepDays"":7,""monthlyKept"":0,""clearedPartials"":1}}}" & vbLf
            Dim datedServices As New ScheduledServices With {
                .Clock = Function() New DateTime(2026, 12, 23, 4, 0, 0),
                .LocateFileDo = Function() "C:\stub\filedo.exe",
                .FileDoHasBackupGenerations = Function(exe As String) True,
                .FileDoHasBackupDatedRetention = Function(exe As String) True,
                .BackupRunFolder = Function() runs,
                .ItemJournal = Sub(e As ItemJournalEntry) datedItems.Add(e),
                .LaunchFill = Function(launch As FillLaunch, ct As CancellationToken) As FillLaunchOutcome
                                  File.WriteAllText(Path.Combine(destination, stem & "-2612230400.zip"), "new")
                                  File.WriteAllText(launch.Arguments(launch.Arguments.IndexOf("--events") + 1), datedEvents)
                                  Return New FillLaunchOutcome With {.Started = True, .ExitCode = 0}
                              End Function}
            Dim datedResult As ScheduledRunResult = New ScheduledExecutor(datedServices).Run(datedOp, CancellationToken.None)
            Assert.Equal(ScheduledRunOutcome.Ok, datedResult.Outcome)
            Assert.Contains(";clearedPartials=1", datedResult.Verdict)
            Assert.Contains(datedItems, Function(i) i.Verb = "backup-partial-clear" AndAlso i.Source = clearedPath AndAlso i.Destination = datedResult.ArchivePath AndAlso i.Verdict = "cleared")
            Assert.Contains(datedItems, Function(i) i.Verb = "backup-partial-clear" AndAlso i.Source = leftoverPath AndAlso i.Destination = datedResult.ArchivePath AndAlso i.Verdict = "leftover")

            ' Older FileDO output without clearedPartials or findings emits no partial-clear entries or verdict key.
            Dim olderItems As New List(Of ItemJournalEntry)()
            Dim olderEvents As String = "{""schemaVersion"":1,""kind"":""result"",""data"":{""verdict"":""Done"",""numbers"":{""files"":3,""bytes"":90,""generation"":1,""keepCount"":3}}}" & vbLf
            Dim olderServices As ScheduledServices = Launching(runs, "", olderEvents, 0, New List(Of FillLaunch)())
            olderServices.ItemJournal = Sub(e As ItemJournalEntry) olderItems.Add(e)
            Dim olderResult As ScheduledRunResult = New ScheduledExecutor(olderServices).Run(genOp, CancellationToken.None)
            Assert.Equal(ScheduledRunOutcome.Ok, olderResult.Outcome)
            Assert.DoesNotContain("clearedPartials", olderResult.Verdict)
            Assert.DoesNotContain(olderItems, Function(i) i.Verb = "backup-partial-clear")

            ' Non-Done runs never journal partial-clear entries even if findings were present.
            Dim failedItems As New List(Of ItemJournalEntry)()
            Dim failedEvents As String =
                "{""schemaVersion"":1,""kind"":""finding"",""data"":{""type"":""info"",""message"":""removed"",""details"":{""reason"":""partial-cleared"",""file"":""" & escapedCleared & """}}}" & vbLf &
                "{""schemaVersion"":1,""kind"":""result"",""data"":{""verdict"":""Failed""}}" & vbLf
            Dim failedServices As ScheduledServices = Launching(runs, "", failedEvents, 1, New List(Of FillLaunch)())
            failedServices.ItemJournal = Sub(e As ItemJournalEntry) failedItems.Add(e)
            Dim failedResult As ScheduledRunResult = New ScheduledExecutor(failedServices).Run(genOp, CancellationToken.None)
            Assert.Equal(ScheduledRunOutcome.Failed, failedResult.Outcome)
            Assert.DoesNotContain(failedItems, Function(i) i.Verb = "backup-partial-clear")
        Finally
            Directory.Delete(source, recursive:=True)
            Directory.Delete(destination, recursive:=True)
            Directory.Delete(runs, recursive:=True)
        End Try
    End Sub

    <Fact>
    Public Sub Dated_collision_suffix_parser_and_name_builder_follow_contract_025()
        Dim baseStamp As New DateTime(2026, 11, 17, 13, 0, 0)
        Assert.Equal("X-2611171300.zip", BackupCommandLine.DatedArchiveName("X", baseStamp, False))
        Assert.Equal("X-2611171300.zip", BackupCommandLine.DatedArchiveName("X", baseStamp, False, 1))
        Assert.Equal("X-2611171300-2.zip", BackupCommandLine.DatedArchiveName("X", baseStamp, False, 2))
        Assert.Equal("X-2611171300-999.fd-sec", BackupCommandLine.DatedArchiveName("X", baseStamp, True, 999))
        Assert.Throws(Of ArgumentOutOfRangeException)(Sub() BackupCommandLine.DatedArchiveName("X", baseStamp, False, 0))
        Assert.Throws(Of ArgumentOutOfRangeException)(Sub() BackupCommandLine.DatedArchiveName("X", baseStamp, False, 1000))

        Dim stamp As DateTime
        Dim seq As Integer
        ' Valid membership cases (CLI-EVENT-STREAM 0.25 item Z.1 / backup-retention-suffix-v1.jsonl)
        Assert.True(BackupCommandLine.TryParseDatedArchiveStamp("X-2611171300.zip", "X", ".zip", stamp, seq))
        Assert.Equal(baseStamp, stamp)
        Assert.Equal(1, seq)

        For Each validSeq As Integer In New Integer() {2, 9, 10, 99, 999}
            Dim name As String = "X-2611171300-" & validSeq.ToString(System.Globalization.CultureInfo.InvariantCulture) & ".zip"
            Assert.True(BackupCommandLine.TryParseDatedArchiveStamp(name, "X", ".zip", stamp, seq), name)
            Assert.Equal(baseStamp, stamp)
            Assert.Equal(validSeq, seq)
        Next

        Assert.True(BackupCommandLine.TryParseDatedArchiveStamp("x-2611171300-2.ZIP", "X", ".zip", stamp, seq))
        Assert.Equal(2, seq)
        Assert.True(BackupCommandLine.TryParseDatedArchiveStamp("X-2611171300-2.fd-sec", "X", ".fd-sec", stamp, seq))
        Assert.Equal(2, seq)
        Assert.True(BackupCommandLine.TryParseDatedArchiveStamp("my-app-2611171300-2.zip", "my-app", ".zip", stamp, seq))
        Assert.Equal(2, seq)
        Assert.True(BackupCommandLine.TryParseDatedArchiveStamp("foo-2611171300-2611171400.zip", "foo-2611171300", ".zip", stamp, seq))
        Assert.Equal(New DateTime(2026, 11, 17, 14, 0, 0), stamp)
        Assert.Equal(1, seq)

        ' Rejected cases (CLI-EVENT-STREAM 0.25 item Z.1 / backup-retention-suffix-v1.jsonl)
        Dim rejected As String() = {
            "X-2611171300-0.zip",
            "X-2611171300-1.zip",
            "X-2611171300-02.zip",
            "X-2611171300-002.zip",
            "X-2611171300-1000.zip",
            "X-2611171300-2611171400.zip",
            "X-2611171300-2-3.zip",
            "X-2611171300-2a.zip",
            "X-2611171300-.zip",
            "X-2602291300-2.zip",
            "X-2611171300-2.fd-sec",
            "XY-2611171300-2.zip",
            "X-2611171300-2.zip.filedo-partial"
        }
        For Each bad As String In rejected
            Assert.False(BackupCommandLine.TryParseDatedArchiveStamp(bad, "X", ".zip", stamp, seq), bad)
        Next
    End Sub

    <Fact>
    Public Sub Dated_local_same_minute_run_tracks_suffixed_publish_and_retires_suffixed_and_legacy_copies()
        Dim source As String = TempFolder()
        Dim destination As String = TempFolder()
        Dim runs As String = TempFolder()
        Try
            Dim op As ScheduledOperation = BackupOp()
            op.Source.Path = source
            op.Destination.Path = destination
            op.BackupRetention = BackupRetentionMode.Dated
            op.BackupKeepDays = 7
            op.BackupKeepMonthly = True
            Dim stem As String = op.BackupStem

            Dim firstSameMinute As String = Path.Combine(destination, stem & "-2611171300.zip")
            Dim monthlyFirst As String = Path.Combine(destination, stem & "-2610011200.zip")
            Dim retiredSuffixed As String = Path.Combine(destination, stem & "-2610011200-2.zip")
            Dim retiredLegacy As String = Path.Combine(destination, stem & "-2610051200.zip")
            Dim ignoredBadSuffix As String = Path.Combine(destination, stem & "-2611171300-02.zip")
            File.WriteAllText(firstSameMinute, "first")
            File.WriteAllText(monthlyFirst, "keep")
            File.WriteAllText(retiredSuffixed, "old-suffix")
            File.WriteAllText(retiredLegacy, "old-legacy")
            File.WriteAllText(ignoredBadSuffix, "foreign")

            Dim scanned As Dictionary(Of String, String) = BackupCommandLine.ScanDatedSet(destination, stem, False)
            Assert.Equal(4, scanned.Count)
            Assert.True(scanned.ContainsKey(Path.GetFileName(retiredSuffixed)))
            Assert.False(scanned.ContainsKey(Path.GetFileName(ignoredBadSuffix)))

            Dim items As New List(Of ItemJournalEntry)()
            Dim events As String =
                "{""schemaVersion"":1,""kind"":""result"",""data"":{""verdict"":""Done"",""numbers"":{""files"":5,""bytes"":512,""archiveBytes"":256,""retiredCount"":2,""keptCount"":3,""keepDays"":7,""monthlyKept"":1}}}" & vbLf
            Dim services As New ScheduledServices With {
                .Clock = Function() New DateTime(2026, 11, 17, 13, 0, 0),
                .LocateFileDo = Function() "C:\stub\filedo.exe",
                .FileDoHasBackupGenerations = Function(exe As String) True,
                .FileDoHasBackupDatedRetention = Function(exe As String) True,
                .BackupRunFolder = Function() runs,
                .ItemJournal = Sub(e As ItemJournalEntry) items.Add(e),
                .LaunchFill = Function(launch As FillLaunch, ct As CancellationToken) As FillLaunchOutcome
                                  File.Delete(retiredSuffixed)
                                  File.Delete(retiredLegacy)
                                  File.WriteAllText(Path.Combine(destination, stem & "-2611171300-2.zip"), "second")
                                  File.WriteAllText(launch.Arguments(launch.Arguments.IndexOf("--events") + 1), events)
                                  Return New FillLaunchOutcome With {.Started = True, .ExitCode = 0}
                              End Function}

            Dim result As ScheduledRunResult = New ScheduledExecutor(services).Run(op, CancellationToken.None)
            Assert.Equal(ScheduledRunOutcome.Ok, result.Outcome)
            Assert.EndsWith(stem & "-2611171300-2.zip", result.ArchivePath)
            Assert.Contains(items, Function(i) i.Verb = "backup-retire" AndAlso i.Source = retiredSuffixed AndAlso i.Verdict = "retired")
            Assert.Contains(items, Function(i) i.Verb = "backup-retire" AndAlso i.Source = retiredLegacy AndAlso i.Verdict = "retired")
            Assert.Contains(items, Function(i) i.Verb = "backup" AndAlso i.Destination = result.ArchivePath AndAlso i.Verdict = "done")
        Finally
            Directory.Delete(source, recursive:=True)
            Directory.Delete(destination, recursive:=True)
            Directory.Delete(runs, recursive:=True)
        End Try
    End Sub

    <Fact>
    Public Sub Incomplete_backup_keeps_the_left_out_paths_as_sent_and_survives_the_history_line()
        Dim text As String =
            "{""schemaVersion"":1,""kind"":""finding"",""data"":{""type"":""warning"",""details"":{""reason"":""name-unsupported"",""file"":""D:\\s\\a ""}}}" & vbLf &
            "{""schemaVersion"":1,""kind"":""finding"",""data"":{""type"":""error"",""details"":{""reason"":""backup-incomplete"",""leftOutFiles"":2}}}" & vbLf &
            "{""schemaVersion"":1,""kind"":""result"",""data"":{""verdict"":""Not proven""}}" & vbLf
        Dim events As FillEvents = FillEvents.Parse(text)
        Assert.Equal("name-unsupported|D:\s\a ", Assert.Single(events.LeftOut))
        Assert.Equal(2L, events.LeftOutCount)
        Assert.Equal("backup-incomplete|2|D:\s", BackupCommandLine.FailureDetail(BackupEnding.NotProven, events, "D:\s"))
        Dim line As String = "v1" & vbTab & "2026-12-24T10:00:00" & String.Concat(Enumerable.Repeat(vbTab, 14))
        Assert.Empty(ScheduledJournal.ParseHistoryLine(line).LeftOut)
        Assert.Equal(2, ScheduledJournal.ParseHistoryLine(line & vbTab & "locked|a\nchanged|b").LeftOut.Count)
    End Sub

End Class
