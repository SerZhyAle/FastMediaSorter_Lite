Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.IO
Imports System.Linq
Imports System.Text
Imports System.Text.Json.Nodes
Imports Microsoft.VisualBasic

' The store of scheduled operations (ticket 222, section 4 "Storage"): one JSON file per operation under
' the user's own %LOCALAPPDATA%\SZA\FastMediaSorter\ tree - writable inside the MSIX package - and the
' machine-level switches in the shared SZA\FastMediaSorter hive.
'
' The worker's data directory (%LOCALAPPDATA%\FastMediaSorterCompanion\) is NEVER used or touched: it
' holds the host key every paired phone has pinned.
'
' TWO WRITERS, ONE FILE. The editor changes the DEFINITION on the UI thread; the run changes the RUN
' STATE (the record, the halt) on a pool thread. A whole-object write from either would silently undo
' the other's, so each writes only its own half: the definition is saved with the run state read back
' from disk, and the run state is patched into the stored document in place - which also means a file
' written by a newer build (a field, an action this one does not know) is never rewritten into
' something it did not say.
'
' SCHEDULED-OPERATIONS 0.1 (ticket FMSWIN-0936): every write is one read, patch and replace inside the store's write lock
' (rule 3), a patch keeps every member this program does not own at any depth (rule 8), an editor save is refused when the
' file's revision moved on (rule 9), loading changes no byte (rule 4), a newer store layout lists and writes nothing
' (rule 5) and an operation of a newer schema is held (rule 7). The helpers are in ScheduledStoreFiles.vb.
Friend NotInheritable Class ScheduledStore

    Private ReadOnly folder As String
    Private ReadOnly gate As New Object()

    ''' <summary>The members of the run state: the host's, never an editor's (rule 9).</summary>
    Private Shared ReadOnly RunStateMembers As String() = {"record", "halt", "haltDetail"}
    ''' <summary>The files of the store that are not operations (rule 2).</summary>
    Private Shared ReadOnly NotOperations As String() = {"store", "host", "service"}

    Friend Sub New(folder As String)
        Me.folder = folder
    End Sub

    ''' <summary>The shared store (rule 1): the folder named by SZA_SCHEDULED_OPERATIONS_DIR, else
    ''' %USERPROFILE%\SZA\ScheduledOperations. The old per-program folder is known only to ScheduledImport (rule 29,
    ''' FMSWIN-0935). Every caller sits behind ScheduledHost.IsOffered (rule 12).</summary>
    Friend Shared Function DefaultFolder() As String
        Return ScheduledStoreFiles.SharedFolder()
    End Function

    ''' <summary>True when store.json names a layout newer than this program's: nothing is listed, hosted or written (rule 5).</summary>
    Friend ReadOnly Property LayoutTooNew As Boolean
        Get
            Return ScheduledStoreFiles.ReadLayoutVersion(folder) > ScheduledStoreFiles.SupportedLayoutVersion
        End Get
    End Property

    Friend ReadOnly Property FolderPath As String
        Get
            Return folder
        End Get
    End Property

    ''' <summary>A read of the shared pause never creates or updates the store.</summary>
    Friend Function ReadPaused(Optional fallback As Boolean = False) As Boolean
        Try
            Dim path As String = IO.Path.Combine(folder, ScheduledStoreFiles.StoreFileName)
            If Not File.Exists(path) Then Return False
            Dim root As JsonObject = TryCast(JsonNode.Parse(File.ReadAllText(path, Encoding.UTF8),
                                                            New JsonNodeOptions With {.PropertyNameCaseInsensitive = True}), JsonObject)
            Dim value As JsonValue = TryCast(root?("paused"), JsonValue)
            Dim paused As Boolean
            Return value IsNot Nothing AndAlso value.TryGetValue(Of Boolean)(paused) AndAlso paused
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is System.Text.Json.JsonException
            AppFileLogger.WriteLine("Scheduled operations: shared pause could not be read (" & ex.GetType().Name & ")")
            Return fallback
        End Try
    End Function

    ''' <summary>Seeds only a missing store.json, or patches the shared pause under the store write lock.</summary>
    Friend Function WritePaused(value As Boolean, Optional seedOnly As Boolean = False) As Boolean
        Try
            If LayoutTooNew Then Return False
            Using lockHandle As FileStream = ScheduledStoreFiles.AcquireWriteLock(folder)
                If LayoutTooNew Then Return False
                Dim file As String = Path.Combine(folder, ScheduledStoreFiles.StoreFileName)
                Dim root As New JsonObject()
                If IO.File.Exists(file) Then
                    If seedOnly Then Return True
                    root = TryCast(JsonNode.Parse(IO.File.ReadAllText(file, Encoding.UTF8),
                                                 New JsonNodeOptions With {.PropertyNameCaseInsensitive = True}), JsonObject)
                    If root Is Nothing Then Return False
                    If ScheduledStoreFiles.ReadInteger(root, "version", 1) > ScheduledStoreFiles.SupportedLayoutVersion Then Return False
                End If
                If Not root.ContainsKey("version") Then root("version") = ScheduledStoreFiles.SupportedLayoutVersion
                root("paused") = value
                root("changedAt") = ScheduledJson.FormatTime(DateTime.Now)
                root("changedBy") = ScheduledElection.Product
                ScheduledStoreFiles.ReplaceText(file, ScheduledStoreFiles.ToText(root))
                Return True
            End Using
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is System.Text.Json.JsonException
            AppFileLogger.WriteLine("Scheduled operations: shared pause was not saved (" & ex.GetType().Name & ")")
            Return False
        End Try
    End Function

    Private Function FileFor(id As String) As String
        ' An id is a GUID this program wrote; anything else could name a path outside the folder.
        Dim safe As String = New String(id.Where(Function(c) Char.IsLetterOrDigit(c) OrElse c = "-"c).ToArray())
        If safe.Length = 0 OrElse safe <> id Then Throw New ArgumentException("Not an operation id.", NameOf(id))
        Return Path.Combine(folder, safe & ".json")
    End Function

    ''' <summary>Every readable operation, oldest first. A file that cannot be read is logged and skipped:
    ''' one damaged definition must not hide the rest.</summary>
    Friend Function LoadAll() As List(Of ScheduledOperation)
        Return LoadAll(Nothing)
    End Function

    ''' <summary>Every readable operation, oldest first. A file that cannot be read is logged and skipped (and its
    ''' file name added to <paramref name="skippedFiles"/> when provided): one damaged definition must not hide the rest.</summary>
    Friend Function LoadAll(skippedFiles As ICollection(Of String)) As List(Of ScheduledOperation)
        Dim result As New List(Of ScheduledOperation)()
        Dim skipped As New List(Of String)()
        Dim legacyPolicy As MissedRunPolicy = ScheduledSettings.MissedRuns
        SyncLock gate
            If Not Directory.Exists(folder) Then Return result
            If LayoutTooNew Then Return result
            For Each file As String In Directory.EnumerateFiles(folder, "*.json")
                Dim stem As String = Path.GetFileNameWithoutExtension(file)
                If NotOperations.Contains(stem, StringComparer.OrdinalIgnoreCase) Then Continue For
                Dim fileName As String = Path.GetFileName(file)
                Try
                    Dim op As ScheduledOperation = ReadOperation(file, stem)
                    If op Is Nothing Then
                        AppFileLogger.WriteLine("Scheduled operations: unreadable definition skipped: " & fileName)
                        skipped.Add(fileName)
                    Else
                        ' Rule 4: the old machine-level missed-run switch is applied in memory only; the one-time import
                        ' (rule 29, FMSWIN-0935) seeds it into the files, and a person's save writes what the editor shows.
                        If Not op.HasExplicitRetryMissedRuns AndAlso Not op.IsHeld Then
                            op.RetryMissedRunsAtStart = (legacyPolicy = MissedRunPolicy.RunOnceAtStart)
                        End If
                        result.Add(op)
                    End If
                Catch ex As Exception
                    AppFileLogger.LogException("Scheduled operations: reading " & fileName, ex)
                    skipped.Add(fileName)
                End Try
            Next
        End SyncLock
        If skippedFiles IsNot Nothing AndAlso skipped.Count > 0 Then
            skipped.Sort(StringComparer.OrdinalIgnoreCase)
            For Each name As String In skipped
                skippedFiles.Add(name)
            Next
        End If
        result.Sort(Function(a, b) a.CreatedAt.CompareTo(b.CreatedAt))
        Return result
    End Function

    Friend Function TryLoad(id As String) As ScheduledOperation
        SyncLock gate
            Try
                Dim file As String = FileFor(id)
                If Not System.IO.File.Exists(file) OrElse LayoutTooNew Then Return Nothing
                Dim op As ScheduledOperation = ReadOperation(file, id)
                If op IsNot Nothing AndAlso Not op.HasExplicitRetryMissedRuns AndAlso Not op.IsHeld Then
                    op.RetryMissedRunsAtStart = (ScheduledSettings.MissedRuns = MissedRunPolicy.RunOnceAtStart)
                End If
                Return op
            Catch ex As Exception
                AppFileLogger.LogException("Scheduled operations: loading " & id, ex)
                Return Nothing
            End Try
        End SyncLock
    End Function

    ''' <summary>One operation file, or Nothing when it is not a JSON object or its id is missing or differs from its name
    ''' (rule 6). A newer schema is read only for what a held operation shows, so a shape this program does not know
    ''' never hides it (rule 7, formats 4.5).</summary>
    Private Shared Function ReadOperation(file As String, expectedId As String) As ScheduledOperation
        Dim text As String = System.IO.File.ReadAllText(file, Encoding.UTF8)
        Dim root As JsonObject
        Try
            root = TryCast(JsonNode.Parse(text), JsonObject)
        Catch ex As System.Text.Json.JsonException
            Return Nothing
        End Try
        If root Is Nothing Then Return Nothing
        Dim id As String = ScheduledStoreFiles.ReadText(root, "id")
        If id.Length = 0 OrElse Not String.Equals(id, expectedId, StringComparison.OrdinalIgnoreCase) Then Return Nothing
        Dim version As Integer = ScheduledStoreFiles.ReadInteger(root, "version", 1)
        Dim op As ScheduledOperation
        If version > ScheduledStoreFiles.SupportedOperationVersion Then
            op = New ScheduledOperation With {
                .Id = id, .Name = ScheduledStoreFiles.ReadText(root, "name"), .SchemaVersion = version,
                .Halt = ScheduledHalt.InvalidDefinition, .HaltDetail = ScheduledStoreFiles.NewerVersionCode,
                .CreatedAt = If(ScheduledJson.ParseTime(ScheduledStoreFiles.ReadText(root, "createdAt")), DateTime.MinValue)}
        Else
            op = ScheduledJson.Deserialize(text)
            If op Is Nothing Then Return Nothing
        End If
        op.IsStored = True
        Return op
    End Function

    ''' <summary>
    ''' Writes the definition. The run state (record, halt) is read back from disk when the operation is
    ''' already stored, so an edit never undoes what a run wrote in between - except that an edit is the
    ''' user fixing the operation: <paramref name="clearHalt"/> lifts a wall.
    ''' </summary>
    ''' <remarks>Rule 9: when <paramref name="op"/> was read from the store (<see cref="ScheduledOperation.IsStored"/>) the
    ''' save is refused if the file's revision is not the one it carries, or the file is gone. A saved copy carries the new
    ''' revision afterwards.</remarks>
    Friend Function SaveDefinition(op As ScheduledOperation, Optional clearHalt As Boolean = False) As ScheduledSaveOutcome
        Return WritePatched(op, clearHalt, includeRunState:=False)
    End Function

    ''' <summary>Writes an imported operation with its fresh record and imported halt state, patched into a stored file of
    ''' the same id so members this program does not own stay.</summary>
    ''' <exception cref="IOException">The operation was not written.</exception>
    Friend Sub SaveImported(op As ScheduledOperation)
        Dim outcome As ScheduledSaveOutcome = WritePatched(op, clearHalt:=False, includeRunState:=True)
        If outcome <> ScheduledSaveOutcome.Saved Then Throw New IOException("The imported operation was not written: " & outcome.ToString())
    End Sub

    Private Function WritePatched(op As ScheduledOperation, clearHalt As Boolean, includeRunState As Boolean) As ScheduledSaveOutcome
        SyncLock gate
            If LayoutTooNew Then Return ScheduledSaveOutcome.StoreTooNew
            If op.IsHeld Then Return ScheduledSaveOutcome.Held
            Dim file As String = FileFor(op.Id)
            Dim lockHandle As FileStream = Nothing
            Try
                lockHandle = ScheduledStoreFiles.AcquireWriteLock(folder)
            Catch ex As ScheduledStoreBusyException
                AppFileLogger.WriteLine("Scheduled operations: the store is busy, a definition was not saved")
                Return ScheduledSaveOutcome.Busy
            End Try
            Using lockHandle
                Dim fresh As JsonObject = DirectCast(JsonNode.Parse(ScheduledJson.Serialize(op)), JsonObject)
                If clearHalt Then
                    fresh("halt") = ScheduledJson.HaltText(ScheduledHalt.None)
                    fresh("haltDetail") = ""
                End If
                Dim root As JsonObject = Nothing
                Dim newRevision As Integer
                If System.IO.File.Exists(file) Then
                    Try
                        root = TryCast(JsonNode.Parse(System.IO.File.ReadAllText(file, Encoding.UTF8)), JsonObject)
                    Catch ex As System.Text.Json.JsonException
                        root = Nothing
                    End Try
                    ' A file that is not an operation is never overwritten by an edit (rule 6).
                    If root Is Nothing Then Return ScheduledSaveOutcome.ChangedElsewhere
                    If ScheduledStoreFiles.ReadInteger(root, "version", 1) > ScheduledStoreFiles.SupportedOperationVersion Then
                        Return ScheduledSaveOutcome.Held
                    End If
                    Dim storedRevision As Integer = Math.Max(0, ScheduledStoreFiles.ReadInteger(root, "revision", 0))
                    If op.IsStored AndAlso Not includeRunState AndAlso storedRevision <> op.Revision Then
                        Return ScheduledSaveOutcome.ChangedElsewhere
                    End If
                    newRevision = storedRevision + 1
                    For Each member As String In fresh.Select(Function(p) p.Key).ToList()
                        If member = "revision" Then Continue For
                        If Not includeRunState AndAlso RunStateMembers.Contains(member) Then
                            ' The run state is the host's; only the editor's fix of a halt touches halt and haltDetail.
                            If Not (clearHalt AndAlso member <> "record") Then Continue For
                        End If
                        Dim patch As New JsonObject()
                        patch(member) = fresh(member)?.DeepClone()
                        ScheduledStoreFiles.MergeInto(root, patch)
                    Next
                    ' Owned optional backup-exclude members are omitted when empty or non-backup (SCHEDULED-OPERATIONS 0.4).
                    If Not fresh.ContainsKey("backupExcludeDirs") Then root.Remove("backupExcludeDirs")
                    If Not fresh.ContainsKey("backupExcludeFiles") Then root.Remove("backupExcludeFiles")
                    ' The set name leaves with the backup-set source (SCHEDULED-OPERATIONS 0.5).
                    If Not fresh.ContainsKey("backupSetName") Then root.Remove("backupSetName")
                Else
                    If op.IsStored AndAlso Not includeRunState Then Return ScheduledSaveOutcome.Removed
                    newRevision = Math.Max(0, op.Revision) + 1
                    root = fresh
                End If
                root("revision") = newRevision
                Directory.CreateDirectory(folder)
                ScheduledStoreFiles.ReplaceText(file, ScheduledStoreFiles.ToText(root))
                op.Revision = newRevision
                op.IsStored = True
                Return ScheduledSaveOutcome.Saved
            End Using
        End SyncLock
    End Function

    ''' <summary>Patches the run state into the stored document, leaving every other member as written (rules 8, 9).
    ''' Returns False when nothing was written: the operation is no longer stored (deleted while it ran), it is held, the
    ''' store layout is newer, or the store stayed busy.</summary>
    Friend Function SaveRunState(id As String, record As ScheduledRunRecord, halt As ScheduledHalt, haltDetail As String,
                                Optional expectedRevision As Integer? = Nothing, Optional runCompleted As Boolean = False) As Boolean
        SyncLock gate
            Dim file As String = FileFor(id)
            If Not System.IO.File.Exists(file) OrElse LayoutTooNew Then Return False
            Dim lockHandle As FileStream = Nothing
            Try
                lockHandle = ScheduledStoreFiles.AcquireWriteLock(folder)
            Catch ex As ScheduledStoreBusyException
                AppFileLogger.WriteLine("Scheduled operations: the store is busy, a run state was not saved")
                Return False
            End Try
            Using lockHandle
                If Not System.IO.File.Exists(file) OrElse LayoutTooNew Then Return False
                Dim node As JsonNode = JsonNode.Parse(System.IO.File.ReadAllText(file, Encoding.UTF8))
                Dim root As JsonObject = TryCast(node, JsonObject)
                If root Is Nothing Then Return False
                If ScheduledStoreFiles.ReadInteger(root, "version", 1) > ScheduledStoreFiles.SupportedOperationVersion Then Return False
                Dim sameRevision As Boolean = Not expectedRevision.HasValue OrElse
                    expectedRevision.Value = ScheduledStoreFiles.ReadInteger(root, "revision", 0)
                If Not sameRevision AndAlso Not runCompleted Then Return False
                Dim patch As New JsonObject()
                patch("record") = JsonNode.Parse(ScheduledJson.SerializeRecord(record))
                ' If an editor won the write lock first, retain the new definition's slot and halt.
                ' A completed run still owns its result fields.
                If Not sameRevision Then DirectCast(patch("record"), JsonObject).Remove("nextRunAt")
                ' The halt of a definition this build cannot read stays as its writer left it.
                If sameRevision AndAlso Not (root.ContainsKey("action") AndAlso Not IsKnownAction(root("action"))) Then
                    patch("halt") = ScheduledJson.HaltText(halt)
                    patch("haltDetail") = If(haltDetail, "")
                End If
                ScheduledStoreFiles.MergeInto(root, patch)
                ScheduledStoreFiles.ReplaceText(file, ScheduledStoreFiles.ToText(root))
                Return True
            End Using
        End SyncLock
    End Function

    Private Shared Function IsKnownAction(node As JsonNode) As Boolean
        Dim text As String = Nothing
        Try
            text = node?.GetValue(Of String)()
        Catch
        End Try
        Dim action As ScheduledAction
        Return ScheduledJson.TryParseAction(text, action)
    End Function

    ''' <summary>Deletes the operation and its password blob together, inside the write lock (rule 3). A held operation may
    ''' be deleted (formats 4.5).</summary>
    ''' <exception cref="IOException">The store layout is newer, or the store stayed busy: nothing was deleted.</exception>
    Friend Sub Delete(id As String)
        SyncLock gate
            Dim file As String = FileFor(id)
            If LayoutTooNew Then Throw New IOException("The scheduled operations store was made by a newer version.")
            Using ScheduledStoreFiles.AcquireWriteLock(folder)
                If System.IO.File.Exists(file) Then System.IO.File.Delete(file)
                ' A backup's password goes with its operation (L0298, P2.1).
                BackupCredentials.Delete(id)
            End Using
        End SyncLock
    End Sub

    ''' <summary>The passwords of this store's sealed backups (L0298).</summary>
    Friend ReadOnly Property BackupCredentials As ScheduledBackupCredentialStore
        Get
            Return New ScheduledBackupCredentialStore(folder)
        End Get
    End Property

End Class

''' <summary>
''' The machine-level switches of 4.4: this PC, not one operation. Kept in the shared hive, each read
''' fresh, each written the moment it changes - so the tray, the page and a second window agree and a
''' restart changes nothing.
''' </summary>
Friend NotInheritable Class ScheduledSettings

    Private Const FeatureKey As String = "Scheduled_FeatureEnabled"
    Private Const PausedKey As String = "Scheduled_Paused"
    Private Const MissedKey As String = "Scheduled_MissedRuns"
    Private Const MissedMigratedKey As String = "Scheduled_MissedRunsMigrated"
    ''' <summary>The viewer's own setting, read - never written - here (D3): the bin, where one exists.</summary>
    Private Const DeleteToBinKey As String = "DeleteToRecycleBin"

    ''' <summary>Master switch. Follows list emptiness: switched on when an operation is added and off
    ''' when the list becomes empty (<see cref="FollowList"/>); the user may also switch it off while
    ''' operations exist - the timers are then not armed.</summary>
    Friend Shared Property FeatureEnabled As Boolean
        Get
            Return Read(FeatureKey, "1") = "1"
        End Get
        Set(value As Boolean)
            Write(FeatureKey, If(value, "1", "0"))
        End Set
    End Property

    ''' <summary>Legacy pause used only to seed a missing store.json.</summary>
    Friend Shared ReadOnly Property LegacyPaused As Boolean
        Get
            Return Read(PausedKey, "0") = "1"
        End Get
    End Property

    ''' <summary>Legacy machine-level missed-run policy (ticket 222); migrated once into each operation's
    ''' <see cref="ScheduledOperation.RetryMissedRunsAtStart"/> on first load (ticket 231, 3.4).</summary>
    Friend Shared Property MissedRuns As MissedRunPolicy
        Get
            Return If(Read(MissedKey, "start") = "skip", MissedRunPolicy.Skip, MissedRunPolicy.RunOnceAtStart)
        End Get
        Set(value As MissedRunPolicy)
            Write(MissedKey, If(value = MissedRunPolicy.Skip, "skip", "start"))
        End Set
    End Property

    Friend Shared Property MissedRunsMigrated As Boolean
        Get
            Return Read(MissedMigratedKey, "0") = "1"
        End Get
        Set(value As Boolean)
            Write(MissedMigratedKey, If(value, "1", "0"))
        End Set
    End Property

    ''' <summary>The viewer's global "delete to the Recycle Bin" preference, default on, as the viewer
    ''' defaults it. Read at EVERY run (D3): a later change of the setting changes later runs.</summary>
    Friend Shared ReadOnly Property DeleteToRecycleBin As Boolean
        Get
            Return Read(DeleteToBinKey, "1") <> "0"
        End Get
    End Property

    ''' <summary>The feature switch follows the list: on with the first operation, off with the last.</summary>
    Friend Shared Sub FollowList(operationCount As Integer)
        Dim want As Boolean = operationCount > 0
        If FeatureEnabled <> want Then FeatureEnabled = want
    End Sub

    Private Shared Function Read(key As String, fallback As String) As String
        Try
            Return EngineSettings.Read(key, fallback)
        Catch
            Return fallback
        End Try
    End Function

    Private Shared Sub Write(key As String, value As String)
        Try
            EngineSettings.Write(key, value)
        Catch ex As Exception
            AppFileLogger.LogException("Scheduled operations: writing " & key, ex)
        End Try
    End Sub

End Class

''' <summary>
''' Share Manager settings export and import (ticket 231, 3.8): carries the scheduled operations
''' (definitions, enable flags, per-operation options, no run state, no secret; resources by id and
''' last-known name). On import, an operation whose resource id is absent on the target PC is imported
''' disabled with <see cref="ScheduledHalt.ResourceRemoved"/> until the user re-points it.
''' </summary>
Friend NotInheritable Class ScheduledExportPackageDto
    Public Property Version As Integer = 1
    Public Property Operations As New List(Of ScheduledOperationDto)()
End Class

''' <summary>What an import did: whether the file read as an export at all, and how many operations went in or were left out.</summary>
Friend NotInheritable Class ScheduledExportImportResult
    Friend Property Readable As Boolean
    Friend Property Imported As Integer
    Friend Property NotImported As Integer
End Class

Friend Module ScheduledExportPackage

    ''' <summary>The halt detail of a sealed backup with no password on this PC; the editor's save with a password clears it.</summary>
    Friend Const BackupNoPasswordCode As String = "backup-no-password"

    Private ReadOnly ExportJsonOptions As New System.Text.Json.JsonSerializerOptions With {
        .WriteIndented = True,
        .PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase,
        .PropertyNameCaseInsensitive = True,
        .DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull}

    Friend Function ExportToJson(store As ScheduledStore) As String
        Dim package As New ScheduledExportPackageDto With {.Version = 1}
        If store IsNot Nothing Then
            For Each op As ScheduledOperation In store.LoadAll()
                Dim dto As ScheduledOperationDto = ScheduledJson.ToDto(op)
                ' Ticket 231, 3.8: no run state, no halt state, and no secret in an exported settings file.
                dto.Record = Nothing
                dto.Halt = "none"
                dto.HaltDetail = ""
                package.Operations.Add(dto)
            Next
        End If
        Return System.Text.Json.JsonSerializer.Serialize(package, ExportJsonOptions)
    End Function

    Friend Sub ExportToFile(store As ScheduledStore, filePath As String)
        Dim json As String = ExportToJson(store)
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(filePath)))
        ScheduledStoreFiles.ReplaceText(filePath, json)
    End Sub

    ''' <summary>Imports the operations of an export. One operation that cannot be saved is counted and skipped, never
    ''' the end of the rest. No machine state is taken from the file: the pause and the feature switch stay this PC's own.</summary>
    Friend Function ImportFromJson(json As String, store As ScheduledStore,
                                   Optional resourceFacts As Func(Of String, ScheduledResourceFacts) = Nothing,
                                   Optional engine As ScheduledEngine = Nothing) As ScheduledExportImportResult
        Dim result As New ScheduledExportImportResult()
        If String.IsNullOrWhiteSpace(json) OrElse store Is Nothing Then Return result
        Dim package As ScheduledExportPackageDto
        Try
            package = System.Text.Json.JsonSerializer.Deserialize(Of ScheduledExportPackageDto)(json, ExportJsonOptions)
        Catch ex As System.Text.Json.JsonException
            Return result
        End Try
        If package Is Nothing OrElse package.Operations Is Nothing Then Return result
        result.Readable = True
        Dim lookup As Func(Of String, ScheduledResourceFacts) = If(resourceFacts, New Func(Of String, ScheduledResourceFacts)(AddressOf ScheduledResourceRegistry.Lookup))
        For Each dto As ScheduledOperationDto In package.Operations
            If dto Is Nothing OrElse String.IsNullOrWhiteSpace(dto.Id) Then
                result.NotImported += 1
                Continue For
            End If
            Try
                dto.Record = New ScheduledRecordDto()
                Dim op As ScheduledOperation = ScheduledJson.FromDto(dto)
                op.Record = New ScheduledRunRecord()
                ' An action this build does not know stays an invalid definition (it must never become a runnable copy); any
                ' other halt of the writer's PC means nothing here.
                If op.Halt <> ScheduledHalt.InvalidDefinition Then
                    op.Halt = ScheduledHalt.None
                    op.HaltDetail = ""
                End If
                Dim missingResourceName As String = FindMissingResourceName(op, lookup)
                If missingResourceName.Length > 0 Then
                    op.Enabled = False
                    op.Halt = ScheduledHalt.ResourceRemoved
                    op.HaltDetail = missingResourceName
                ElseIf op.Action = ScheduledAction.Backup AndAlso op.BackupSealed AndAlso op.Halt = ScheduledHalt.None AndAlso
                       Not store.BackupCredentials.Has(op.Id) Then
                    ' An export never carries the password (231 rule 7): the sealed backup waits until it is entered here.
                    op.Halt = ScheduledHalt.Wall
                    op.HaltDetail = BackupNoPasswordCode
                End If
                store.SaveImported(op)
                engine?.ReloadImported(op)
                result.Imported += 1
            Catch ex As Exception
                ' The class only: an id or a path from a foreign file does not belong in a log.
                AppFileLogger.WriteLine("Scheduled operations: one imported operation was not saved (" & ex.GetType().Name & ")")
                result.NotImported += 1
            End Try
        Next
        ScheduledSettings.FollowList(store.LoadAll().Count)
        Return result
    End Function

    Friend Function ImportFromFile(filePath As String, store As ScheduledStore,
                                   Optional resourceFacts As Func(Of String, ScheduledResourceFacts) = Nothing,
                                   Optional engine As ScheduledEngine = Nothing) As ScheduledExportImportResult
        If Not File.Exists(filePath) Then Return New ScheduledExportImportResult()
        Return ImportFromJson(File.ReadAllText(filePath, Encoding.UTF8), store, resourceFacts, engine)
    End Function

    Private Function FindMissingResourceName(op As ScheduledOperation, lookup As Func(Of String, ScheduledResourceFacts)) As String
        If op.Source.Kind = ScheduledLocationKind.Resource Then
            Dim facts As ScheduledResourceFacts = lookup.Invoke(op.Source.ResourceId)
            If facts Is Nothing OrElse Not facts.Exists Then
                Return If(String.IsNullOrEmpty(op.Source.ResourceName), op.Source.ResourceId, op.Source.ResourceName)
            End If
        End If
        If op.NeedsDestination AndAlso op.Destination.Kind = ScheduledLocationKind.Resource Then
            Dim facts As ScheduledResourceFacts = lookup.Invoke(op.Destination.ResourceId)
            If facts Is Nothing OrElse Not facts.Exists Then
                Return If(String.IsNullOrEmpty(op.Destination.ResourceName), op.Destination.ResourceId, op.Destination.ResourceName)
            End If
        End If
        Return ""
    End Function

End Module
