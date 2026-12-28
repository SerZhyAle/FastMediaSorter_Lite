Option Strict On

Imports System.IO
Imports System.Security.Cryptography
Imports System.Text.Json.Nodes
Imports FastMediaSorterCompanion
Imports Xunit

''' <summary>
''' Contract SCHEDULED-OPERATIONS 0.1 on the store (ticket FMSWIN-0936, done criteria D2 and D3 of FMSWIN-0926): the folder
''' override, the write lock and the replace, the patch that keeps unknown members, the revision check, a load that changes
''' no byte, the layout gate of store.json and the held operation.
''' </summary>
<Collection(ScheduledCollection.Name)>
Public Class ScheduledSharedStoreTests

    Private Shared Function Sample(id As String, tree As ScratchTree) As ScheduledOperation
        Dim op As New ScheduledOperation With {.Id = id, .Name = "nightly", .Action = ScheduledAction.Copy,
            .AnchorMinutes = 180, .IntervalMinutes = 1440, .StartDate = New DateTime(2026, 12, 1), .CreatedAt = New DateTime(2026, 12, 1, 9, 0, 0)}
        op.Source.Path = tree.Dir("src-" & id)
        op.Destination.Path = tree.Dir("dst-" & id)
        Return op
    End Function

    Private Shared Function Hashes(folder As String) As Dictionary(Of String, String)
        Dim result As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)
        For Each file As String In Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
            result(Path.GetRelativePath(folder, file)) = Convert.ToHexString(SHA256.HashData(System.IO.File.ReadAllBytes(file)))
        Next
        Return result
    End Function

    Private Shared Function ReadObject(file As String) As JsonObject
        Return DirectCast(JsonNode.Parse(System.IO.File.ReadAllText(file)), JsonObject)
    End Function

    ' --- rule 1: the folder -----------------------------------------------------------------------------------

    <Fact>
    Public Sub The_environment_names_the_store_folder()
        Dim previous As String = Environment.GetEnvironmentVariable(ScheduledStoreFiles.FolderVariable)
        Using tree As New ScratchTree()
            Try
                Dim named As String = tree.Dir("elsewhere")
                Environment.SetEnvironmentVariable(ScheduledStoreFiles.FolderVariable, named)
                Assert.Equal(Path.GetFullPath(named), ScheduledStore.DefaultFolder())
                Assert.Equal(Path.GetFullPath(named), ScheduledStoreFiles.SharedFolder())
                Environment.SetEnvironmentVariable(ScheduledStoreFiles.FolderVariable, Nothing)
                Dim profile As String = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)
                Assert.Equal(Path.Combine(profile, "SZA", "ScheduledOperations"), ScheduledStoreFiles.SharedFolder())
            Finally
                Environment.SetEnvironmentVariable(ScheduledStoreFiles.FolderVariable, previous)
            End Try
        End Using
    End Sub

    <Fact>
    Public Sub A_packaged_copy_refuses_a_folder_under_AppData()
        Dim profile As String = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)
        Dim underAppData As String = Path.Combine(profile, "AppData", "Local", "SZA", "ScheduledOperations")
        Assert.True(ScheduledStoreFiles.IsRefusedForPackaged(underAppData, isPackaged:=True))
        Assert.False(ScheduledStoreFiles.IsRefusedForPackaged(underAppData, isPackaged:=False))
        Assert.False(ScheduledStoreFiles.IsRefusedForPackaged(Path.Combine(profile, "SZA", "ScheduledOperations"), isPackaged:=True))
        Assert.False(ScheduledStoreFiles.IsRefusedForPackaged(Path.Combine(profile, "AppDataX"), isPackaged:=True))
    End Sub

    <Fact>
    Public Sub A_packaged_legacy_host_neither_imports_nor_reads_a_folder_under_AppData()
        Dim previous As String = Environment.GetEnvironmentVariable(ScheduledStoreFiles.FolderVariable)
        Dim profile As String = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)
        ' Never created: the refusal must come before anything touches it.
        Dim refused As String = Path.Combine(profile, "AppData", "Local", "FMS-test-refused-" & Guid.NewGuid().ToString("N"))
        Using tree As New ScratchTree()
            Dim old As String = tree.Dir("legacy")
            Dim oldFile As String = Path.Combine(old, "aaa.json")
            System.IO.File.WriteAllText(oldFile, "{}")
            Try
                Environment.SetEnvironmentVariable(ScheduledStoreFiles.FolderVariable, refused)
                ScheduledHost.OfferedOverride = Function() True
                ScheduledHost.PackagedOverride = Function() True
                ScheduledHost.LegacyFolder = Function() old

                Assert.False(ScheduledHost.IsOffered())
                Assert.True(ScheduledHost.IsStoreRefused())
                Assert.Equal(ScheduledImportOutcome.NothingToImport, ScheduledHost.ImportLegacy())
                ScheduledHost.Start()
                Assert.False(ScheduledHost.HasEnabledOperations())
                Assert.Equal("", New ScheduledServices().BackupPassword("aaa"))
                Assert.False(Directory.Exists(refused))
                Assert.True(System.IO.File.Exists(oldFile))

                ' The same folder is fine for an unpackaged copy.
                ScheduledHost.PackagedOverride = Function() False
                Assert.True(ScheduledHost.IsOffered())
                Assert.False(ScheduledHost.IsStoreRefused())
            Finally
                ScheduledHost.OfferedOverride = Nothing
                ScheduledHost.PackagedOverride = Nothing
                ScheduledHost.LegacyFolder = AddressOf ScheduledImport.LegacyFolder
                Environment.SetEnvironmentVariable(ScheduledStoreFiles.FolderVariable, previous)
            End Try
        End Using
    End Sub

    ' --- rule 2: what the folder holds ------------------------------------------------------------------------

    <Fact>
    Public Sub Backup_run_files_are_kept_outside_the_store()
        Dim previous As String = Environment.GetEnvironmentVariable(ScheduledStoreFiles.FolderVariable)
        Using tree As New ScratchTree()
            Try
                Dim store As String = tree.Dir("ops")
                Environment.SetEnvironmentVariable(ScheduledStoreFiles.FolderVariable, store)
                Dim runs As String = New ScheduledServices().BackupRunFolder.Invoke()

                Assert.False(ScheduledStoreFiles.IsInside(runs, store))
                Assert.True(ScheduledStoreFiles.IsInside(runs, Path.GetTempPath()))
                ' One store has one run folder, however its path is spelled; another store has another.
                Assert.Equal(runs, ScheduledStoreFiles.BackupRunFolder(store.ToUpperInvariant() & Path.DirectorySeparatorChar))
                Assert.NotEqual(runs, ScheduledStoreFiles.BackupRunFolder(tree.Dir("other")))
            Finally
                Environment.SetEnvironmentVariable(ScheduledStoreFiles.FolderVariable, previous)
            End Try
        End Using
    End Sub

    ' --- rule 3: the lock and the replace ---------------------------------------------------------------------

    <Fact>
    Public Sub A_held_write_lock_leaves_the_file_as_it_was_and_says_busy()
        Using tree As New ScratchTree()
            Dim folder As String = tree.Dir("ops")
            Dim store As New ScheduledStore(folder)
            Dim op As ScheduledOperation = Sample("aaa", tree)
            Assert.Equal(ScheduledSaveOutcome.Saved, store.SaveDefinition(op))
            Dim before As Dictionary(Of String, String) = Hashes(folder)
            op.Name = "renamed"
            Using New FileStream(Path.Combine(folder, ScheduledStoreFiles.LockFileName), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None)
                Assert.Equal(ScheduledSaveOutcome.Busy, store.SaveDefinition(op))
                Assert.False(store.SaveRunState("aaa", New ScheduledRunRecord(), ScheduledHalt.None, ""))
            End Using
            Assert.Equal(before("aaa.json"), Hashes(folder)("aaa.json"))
            Assert.Equal(ScheduledSaveOutcome.Saved, store.SaveDefinition(op))
            Assert.Equal("renamed", store.TryLoad("aaa").Name)
        End Using
    End Sub

    <Fact>
    Public Sub The_temporary_name_is_the_target_a_dot_eight_hex_digits_and_tmp_and_none_is_left()
        Dim name As String = Path.GetFileName(ScheduledStoreFiles.TemporaryNameFor("C:\store\aaa.json"))
        Assert.Matches("^aaa\.json\.[0-9a-f]{8}\.tmp$", name)
        Using tree As New ScratchTree()
            Dim folder As String = tree.Dir("ops")
            Dim store As New ScheduledStore(folder)
            store.SaveDefinition(Sample("aaa", tree))
            store.SaveRunState("aaa", New ScheduledRunRecord With {.LastOutcome = ScheduledRunOutcome.Ok}, ScheduledHalt.None, "")
            Assert.Empty(Directory.GetFiles(folder, "*.tmp"))
            Assert.True(System.IO.File.Exists(Path.Combine(folder, ScheduledStoreFiles.LockFileName)))
        End Using
    End Sub

    ' --- rule 4: reading never writes -------------------------------------------------------------------------

    <Fact>
    Public Sub Loading_changes_no_byte_of_any_file()
        Using tree As New ScratchTree()
            Using hive As New ScratchHive()
                ScheduledSettings.MissedRuns = MissedRunPolicy.Skip
                Dim folder As String = tree.Dir("ops")
                Dim store As New ScheduledStore(folder)
                ' An operation without the missed-run member: the old in-load migration rewrote exactly this one.
                Dim legacy As ScheduledOperation = Sample("aaa", tree)
                store.SaveDefinition(legacy)
                store.SaveDefinition(Sample("bbb", tree))
                Dim held As JsonObject = ReadObject(Path.Combine(folder, "bbb.json"))
                held("version") = 2
                System.IO.File.WriteAllText(Path.Combine(folder, "bbb.json"), held.ToJsonString())
                System.IO.File.WriteAllText(Path.Combine(folder, "store.json"), "{""version"":1,""paused"":false,""futureSwitch"":7}")
                Dim before As Dictionary(Of String, String) = Hashes(folder)
                Dim stamps As DateTime() = Directory.GetFiles(folder).Select(Function(f) System.IO.File.GetLastWriteTimeUtc(f)).ToArray()

                Assert.Equal(2, store.LoadAll().Count)
                Assert.NotNull(store.TryLoad("aaa"))
                Assert.NotNull(store.TryLoad("bbb"))

                Assert.Equal(before, Hashes(folder))
                Assert.Equal(stamps, Directory.GetFiles(folder).Select(Function(f) System.IO.File.GetLastWriteTimeUtc(f)).ToArray())
            End Using
        End Using
    End Sub

    ' --- rule 8: nothing not understood is lost ---------------------------------------------------------------

    <Fact>
    Public Sub An_edit_keeps_unknown_members_at_any_depth_and_never_touches_the_record()
        Using tree As New ScratchTree()
            Dim folder As String = tree.Dir("ops")
            Dim store As New ScheduledStore(folder)
            store.SaveDefinition(Sample("aaa", tree))
            Dim file As String = Path.Combine(folder, "aaa.json")
            Dim node As JsonObject = ReadObject(file)
            node("futureTop") = "top"
            DirectCast(node("source"), JsonObject)("futureSide") = "side"
            DirectCast(node("conditions"), JsonObject)("futureCondition") = New JsonObject From {{"nested", JsonValue.Create(3)}}
            DirectCast(node("record"), JsonObject)("futureRecord") = "run"
            DirectCast(node("record"), JsonObject)("lastError") = "written-by-the-host"
            System.IO.File.WriteAllText(file, node.ToJsonString())

            Dim editing As ScheduledOperation = store.TryLoad("aaa")
            editing.Name = "renamed"
            editing.Record.LastError = "editor-copy"
            Assert.Equal(ScheduledSaveOutcome.Saved, store.SaveDefinition(editing, clearHalt:=True))

            Dim after As JsonObject = ReadObject(file)
            Assert.Equal("renamed", after("name").GetValue(Of String)())
            Assert.Equal("top", after("futureTop").GetValue(Of String)())
            Assert.Equal("side", after("source")("futureSide").GetValue(Of String)())
            Assert.Equal(3, after("conditions")("futureCondition")("nested").GetValue(Of Integer)())
            Assert.Equal("run", after("record")("futureRecord").GetValue(Of String)())
            Assert.Equal("written-by-the-host", after("record")("lastError").GetValue(Of String)())
            Assert.Equal(2, after("revision").GetValue(Of Integer)())

            ' A run's patch keeps them as well, and does not count as an editor save.
            store.SaveRunState("aaa", New ScheduledRunRecord With {.LastError = "run-code"}, ScheduledHalt.None, "")
            Dim afterRun As JsonObject = ReadObject(file)
            Assert.Equal("run", afterRun("record")("futureRecord").GetValue(Of String)())
            Assert.Equal("run-code", afterRun("record")("lastError").GetValue(Of String)())
            Assert.Equal("side", afterRun("source")("futureSide").GetValue(Of String)())
            Assert.Equal(2, afterRun("revision").GetValue(Of Integer)())
        End Using
    End Sub

    ' --- rule 9: the revision check ---------------------------------------------------------------------------

    <Fact>
    Public Sub An_editor_save_with_a_stale_revision_is_refused()
        Using tree As New ScratchTree()
            Dim folder As String = tree.Dir("ops")
            Dim store As New ScheduledStore(folder)
            store.SaveDefinition(Sample("aaa", tree))
            Dim mine As ScheduledOperation = store.TryLoad("aaa")
            Dim theirs As ScheduledOperation = store.TryLoad("aaa")
            Assert.Equal(1, mine.Revision)

            theirs.Name = "theirs"
            Assert.Equal(ScheduledSaveOutcome.Saved, store.SaveDefinition(theirs))
            Assert.Equal(2, theirs.Revision)

            mine.Name = "mine"
            Assert.Equal(ScheduledSaveOutcome.ChangedElsewhere, store.SaveDefinition(mine))
            Assert.Equal("theirs", store.TryLoad("aaa").Name)

            ' The same editor saving again after its own save is not stale.
            theirs.Name = "theirs again"
            Assert.Equal(ScheduledSaveOutcome.Saved, store.SaveDefinition(theirs))
            Assert.Equal(3, store.TryLoad("aaa").Revision)
        End Using
    End Sub

    <Fact>
    Public Sub An_editor_save_of_an_operation_removed_elsewhere_is_refused()
        Using tree As New ScratchTree()
            Dim folder As String = tree.Dir("ops")
            Dim store As New ScheduledStore(folder)
            store.SaveDefinition(Sample("aaa", tree))
            Dim mine As ScheduledOperation = store.TryLoad("aaa")
            store.Delete("aaa")
            mine.Name = "mine"
            Assert.Equal(ScheduledSaveOutcome.Removed, store.SaveDefinition(mine))
            Assert.False(System.IO.File.Exists(Path.Combine(folder, "aaa.json")))
            Assert.False(store.SaveRunState("aaa", New ScheduledRunRecord(), ScheduledHalt.None, ""))
        End Using
    End Sub

    <Fact>
    Public Sub The_engine_refuses_a_save_over_another_programs_save_and_shows_the_stored_one()
        Using tree As New ScratchTree()
            Using hive As New ScratchHive()
                Dim folder As String = tree.Dir("state")
                Dim store As New ScheduledStore(folder)
                Dim engine As New ScheduledEngine(store, New ScheduledJournal(folder), New ScheduledServices With {
                    .Clock = Function() New DateTime(2026, 12, 18, 10, 0, 0)}, New RecordingTimers())
                Using engine
                    store.SaveDefinition(Sample("aaa", tree))
                    engine.Start()
                    Dim edit As ScheduledOperation = engine.TryGet("aaa")

                    ' Another program saves the operation (a second store over the same folder).
                    Dim other As ScheduledOperation = New ScheduledStore(folder).TryLoad("aaa")
                    other.Name = "from the other program"
                    Assert.Equal(ScheduledSaveOutcome.Saved, New ScheduledStore(folder).SaveDefinition(other))

                    edit.Name = "from here"
                    Dim issues As List(Of ScheduledIssue) = engine.Upsert(edit)
                    Assert.Contains(issues, Function(i) i.Code = ScheduledIssueCode.ChangedElsewhere)
                    Assert.Equal("from the other program", engine.TryGet("aaa").Name)
                    Assert.Equal("from the other program", store.TryLoad("aaa").Name)

                    ' Reloaded, the next save goes through and a second save of the same edit is not stale.
                    Dim again As ScheduledOperation = engine.TryGet("aaa")
                    again.Name = "from here"
                    Assert.Empty(engine.Upsert(again))
                    again.Name = "from here, twice"
                    Assert.Empty(engine.Upsert(again))
                    Assert.Equal("from here, twice", store.TryLoad("aaa").Name)
                End Using
            End Using
        End Using
    End Sub

    ' --- rule 5: the layout gate ------------------------------------------------------------------------------

    <Fact>
    Public Sub A_newer_store_layout_lists_nothing_and_writes_nothing()
        Using tree As New ScratchTree()
            Dim folder As String = tree.Dir("ops")
            Dim store As New ScheduledStore(folder)
            Dim op As ScheduledOperation = Sample("aaa", tree)
            store.SaveDefinition(op)
            Assert.False(store.LayoutTooNew)
            System.IO.File.WriteAllText(Path.Combine(folder, "store.json"), "{""version"":2}")
            Dim before As Dictionary(Of String, String) = Hashes(folder)

            Assert.True(store.LayoutTooNew)
            Assert.Empty(store.LoadAll())
            Assert.Null(store.TryLoad("aaa"))
            op.Name = "renamed"
            Assert.Equal(ScheduledSaveOutcome.StoreTooNew, store.SaveDefinition(op))
            Assert.Equal(ScheduledSaveOutcome.StoreTooNew, store.SaveDefinition(Sample("bbb", tree)))
            Assert.False(store.SaveRunState("aaa", New ScheduledRunRecord(), ScheduledHalt.None, ""))
            Assert.Throws(Of IOException)(Sub() store.Delete("aaa"))
            Assert.Throws(Of IOException)(Sub() store.SaveImported(Sample("ccc", tree)))

            Assert.Equal(before, Hashes(folder))
            Assert.False(String.IsNullOrWhiteSpace(ScheduledText.StoreTooNewText()))
        End Using
    End Sub

    <Fact>
    Public Sub A_missing_or_version_one_store_file_is_layout_one()
        Using tree As New ScratchTree()
            Dim folder As String = tree.Dir("ops")
            Assert.Equal(1, ScheduledStoreFiles.ReadLayoutVersion(folder))
            System.IO.File.WriteAllText(Path.Combine(folder, "store.json"), "{""paused"":true}")
            Assert.Equal(1, ScheduledStoreFiles.ReadLayoutVersion(folder))
            System.IO.File.WriteAllText(Path.Combine(folder, "store.json"), "{""version"":1}")
            Assert.False(New ScheduledStore(folder).LayoutTooNew)
        End Using
    End Sub

    <Fact>
    Public Sub The_engine_on_a_newer_store_arms_nothing_and_refuses_a_save()
        Using tree As New ScratchTree()
            Using hive As New ScratchHive()
                Dim folder As String = tree.Dir("state")
                Dim store As New ScheduledStore(folder)
                store.SaveDefinition(Sample("aaa", tree))
                System.IO.File.WriteAllText(Path.Combine(folder, "store.json"), "{""version"":2}")
                Dim timers As New RecordingTimers()
                Dim engine As New ScheduledEngine(store, New ScheduledJournal(folder), New ScheduledServices With {
                    .Clock = Function() New DateTime(2026, 12, 18, 10, 0, 0)}, timers)
                Using engine
                    engine.Start()
                    Assert.True(engine.StoreTooNew)
                    Assert.Empty(engine.Snapshot())
                    Assert.Empty(timers.Live)
                    Assert.Contains(engine.Upsert(Sample("bbb", tree)), Function(i) i.Code = ScheduledIssueCode.StoreTooNew)
                    Assert.False(System.IO.File.Exists(Path.Combine(folder, "bbb.json")))
                End Using
            End Using
        End Using
    End Sub

    ' --- rule 7: the held operation ---------------------------------------------------------------------------

    <Fact>
    Public Sub An_operation_of_a_newer_schema_is_listed_held_and_never_written()
        Using tree As New ScratchTree()
            Dim folder As String = tree.Dir("ops")
            Dim store As New ScheduledStore(folder)
            store.SaveDefinition(Sample("aaa", tree))
            Dim file As String = Path.Combine(folder, "aaa.json")
            ' A newer schema may change a member's shape: the program still lists it by id and name.
            Dim node As JsonObject = ReadObject(file)
            node("version") = 2
            node("conditions") = "a shape this program does not know"
            System.IO.File.WriteAllText(file, node.ToJsonString())
            Dim before As Dictionary(Of String, String) = Hashes(folder)

            Dim held As ScheduledOperation = store.LoadAll().Single()
            Assert.Equal("aaa", held.Id)
            Assert.Equal("nightly", held.Name)
            Assert.True(held.IsHeld)
            Assert.False(held.IsArmable)
            Assert.Equal(ScheduledStoreFiles.NewerVersionCode, held.HaltDetail)

            held.Name = "renamed"
            Assert.Equal(ScheduledSaveOutcome.Held, store.SaveDefinition(held))
            ' Even a copy that does not know it is held is refused by the file's own version.
            Dim blind As ScheduledOperation = Sample("aaa", tree)
            Assert.Equal(ScheduledSaveOutcome.Held, store.SaveDefinition(blind))
            Assert.False(store.SaveRunState("aaa", New ScheduledRunRecord With {.LastOutcome = ScheduledRunOutcome.Ok}, ScheduledHalt.Wall, "x"))
            Assert.Equal(before, Hashes(folder))

            ' The person may delete it.
            store.Delete("aaa")
            Assert.False(System.IO.File.Exists(file))
        End Using
    End Sub

    <Fact>
    Public Sub The_engine_never_runs_a_held_operation()
        Using tree As New ScratchTree()
            Using hive As New ScratchHive()
                Dim folder As String = tree.Dir("state")
                Dim store As New ScheduledStore(folder)
                Dim op As ScheduledOperation = Sample("aaa", tree)
                System.IO.File.WriteAllText(Path.Combine(op.Source.Path, "a.txt"), "A")
                store.SaveDefinition(op)
                Dim file As String = Path.Combine(folder, "aaa.json")
                Dim node As JsonObject = ReadObject(file)
                node("version") = 2
                System.IO.File.WriteAllText(file, node.ToJsonString())
                Dim before As String = System.IO.File.ReadAllText(file)

                Dim timers As New RecordingTimers()
                Dim engine As New ScheduledEngine(store, New ScheduledJournal(folder), New ScheduledServices With {
                    .Clock = Function() New DateTime(2026, 12, 18, 10, 0, 0)}, timers)
                Using engine
                    engine.Start()
                    Assert.Single(engine.Snapshot())
                    Assert.Empty(timers.Live)
                    Assert.Equal(TriggerOutcome.NothingToRun, engine.RunNow("aaa"))
                    Assert.Equal(TriggerOutcome.NothingToRun, engine.RunAllNow())
                    engine.WhenIdleAsync().GetAwaiter().GetResult()
                    ' An edit of it is refused (it is never edited, formats 4.5).
                    Assert.NotEmpty(engine.Upsert(engine.TryGet("aaa")))
                End Using
                Assert.Equal(before, System.IO.File.ReadAllText(file))
                Assert.False(System.IO.File.Exists(Path.Combine(op.Destination.Path, "a.txt")))
            End Using
        End Using
    End Sub

    ' --- Sza.AtomicFile migration (FMSWIN-1407) ---------------------------------------------------------------

    <Fact>
    Public Sub ReplaceText_and_ReplaceBytes_create_and_replace_with_exact_utf8_no_bom_bytes_and_no_tmp_leak()
        Using tree As New ScratchTree()
            Dim folder As String = tree.Dir("atomic")
            Dim target As String = Path.Combine(folder, "sample.json")
            Dim text As String = "{""name"":""Операція""}"
            Dim expectedTextBytes As Byte() = New System.Text.UTF8Encoding(False).GetBytes(text)

            ScheduledStoreFiles.ReplaceText(target, text)
            Assert.Equal(expectedTextBytes, System.IO.File.ReadAllBytes(target))
            Assert.Empty(Directory.GetFiles(folder, "*.tmp"))

            Dim updated As Byte() = New Byte() {0, 1, 2, 255}
            ScheduledStoreFiles.ReplaceBytes(target, updated)
            Assert.Equal(updated, System.IO.File.ReadAllBytes(target))
            Assert.Empty(Directory.GetFiles(folder, "*.tmp"))
        End Using
    End Sub

    <Fact>
    Public Sub ReplaceBytes_retries_past_a_transient_lock_and_leaves_no_tmp()
        Using tree As New ScratchTree()
            Dim folder As String = tree.Dir("atomic-transient")
            Dim target As String = Path.Combine(folder, "sample.json")
            ScheduledStoreFiles.ReplaceText(target, "before")
            Using ready As New System.Threading.ManualResetEventSlim(False),
                  release As New System.Threading.ManualResetEventSlim(False)
                Dim holder As System.Threading.Tasks.Task = System.Threading.Tasks.Task.Run(
                    Sub()
                        Using lockStream As New FileStream(target, FileMode.Open, FileAccess.Read, FileShare.Read)
                            ready.Set()
                            release.Wait(100)
                        End Using
                    End Sub)
                Assert.True(ready.Wait(5000))
                ScheduledStoreFiles.ReplaceText(target, "after")
                holder.GetAwaiter().GetResult()
            End Using
            Assert.Equal("after", System.IO.File.ReadAllText(target, New System.Text.UTF8Encoding(False)))
            Assert.Empty(Directory.GetFiles(folder, "*.tmp"))
        End Using
    End Sub

    <Fact>
    Public Sub ReplaceBytes_surfaces_error_on_persistent_lock_keeps_old_file_and_leaves_no_tmp()
        Using tree As New ScratchTree()
            Dim folder As String = tree.Dir("atomic-persistent")
            Dim target As String = Path.Combine(folder, "sample.json")
            Dim before As Byte() = New System.Text.UTF8Encoding(False).GetBytes("before")
            ScheduledStoreFiles.ReplaceBytes(target, before)
            Dim thrown As Exception = Nothing
            Using lockStream As New FileStream(target, FileMode.Open, FileAccess.Read, FileShare.Read)
                Try
                    ScheduledStoreFiles.ReplaceText(target, "after")
                Catch ex As Exception
                    thrown = ex
                End Try
            End Using
            Assert.True(TypeOf thrown Is IOException OrElse TypeOf thrown Is UnauthorizedAccessException)
            Assert.Equal(before, System.IO.File.ReadAllBytes(target))
            Assert.Empty(Directory.GetFiles(folder, "*.tmp"))
        End Using
    End Sub

End Class
