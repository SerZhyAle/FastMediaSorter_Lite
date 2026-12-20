Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.IO
Imports System.Linq
Imports System.Text
Imports System.Text.Json.Nodes

' The one-time import of contract SCHEDULED-OPERATIONS 0.1 rule 29 (ticket FMSWIN-0935): the operations, run history, item
' journal and sealed-backup passwords this program kept in its own folder are carried into the shared store once.
'
' - An operation id the store already holds is never replaced; a journal the store already has is never replaced.
' - An operation file with no retryMissedRunsAtStart gets it from the old program-wide missed-run value; a new store.json
'   gets paused from the old pause value. The registry values are read, never deleted.
' - Every copy is read back and compared. Only when all of them match are the old files moved (never deleted) into
'   <old>\migrated-to-shared-store\, so an older build started again finds no list to run a second time.
' - Any failure leaves the old folder as it was, removes the copies this pass wrote (only while they still hold the bytes it
'   wrote) and is retried at the next start. The result is a code, never exception text.

Friend Enum ScheduledImportOutcome
    ''' <summary>The old folder holds nothing to carry: nothing was read or written.</summary>
    NothingToImport = 0
    Imported = 1
    ''' <summary>A copy did not read back as written: the copies were removed and nothing was moved.</summary>
    ReadBackDiffers = 2
    ''' <summary>An old file could not be read or moved, or the store could not be written: nothing was moved.</summary>
    Failed = 3
    ''' <summary>store.json names a layout newer than this program: nothing was written (rule 5).</summary>
    StoreTooNew = 4
    ''' <summary>The write lock was not obtained in time (rule 3).</summary>
    Busy = 5
End Enum

Friend Module ScheduledImport

    ''' <summary>The folder the old copies are moved into, inside the old folder.</summary>
    Friend Const MigratedFolderName As String = "migrated-to-shared-store"

    Private ReadOnly JournalNames As String() = {"history.log", "items.log"}
    Private ReadOnly NotOperations As String() = {"store", "host", "service"}

    ''' <summary>A test hook: given a copy's path and the bytes read back, returns the bytes compared. Nothing in production.</summary>
    Friend Property ReadBackFilter As Func(Of String, Byte(), Byte())

    ''' <summary>The folder this program kept its list in before the shared store: known only to the import.</summary>
    Friend Function LegacyFolder() As String
        Return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                            "SZA", "FastMediaSorter", "scheduled-operations")
    End Function

    Private NotInheritable Class OldFile
        Friend Source As String
        Friend Relative As String
        Friend Content As Byte()
    End Class

    ''' <summary>Carries the old folder into the store once (rule 29). A second call after success finds nothing to carry.</summary>
    Friend Function Run(oldFolder As String, storeFolder As String, missedRuns As MissedRunPolicy, oldPaused As Boolean) As ScheduledImportOutcome
        If String.IsNullOrWhiteSpace(oldFolder) OrElse String.IsNullOrWhiteSpace(storeFolder) Then Return ScheduledImportOutcome.NothingToImport
        If String.Equals(Path.GetFullPath(oldFolder).TrimEnd("\"c), Path.GetFullPath(storeFolder).TrimEnd("\"c), StringComparison.OrdinalIgnoreCase) Then
            Return ScheduledImportOutcome.NothingToImport
        End If
        If Not Directory.Exists(oldFolder) Then Return ScheduledImportOutcome.NothingToImport

        Dim files As New List(Of OldFile)()
        Dim heldStreams As New List(Of FileStream)()
        Try
            ' Every old file is opened unshared and read first: one held open stops the pass before any write.
            For Each source As String In CandidateFiles(oldFolder)
                Dim stream As New FileStream(source, FileMode.Open, FileAccess.Read, FileShare.None)
                heldStreams.Add(stream)
                Dim content(CInt(stream.Length) - 1) As Byte
                Dim offset As Integer = 0
                While offset < content.Length
                    Dim read As Integer = stream.Read(content, offset, content.Length - offset)
                    If read <= 0 Then Exit While
                    offset += read
                End While
                files.Add(New OldFile With {.Source = source, .Relative = Path.GetRelativePath(oldFolder, source), .Content = content})
            Next
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            CloseAll(heldStreams)
            AppFileLogger.WriteLine("Scheduled operations: import could not read the old folder (" & ex.GetType().Name & ")")
            Return ScheduledImportOutcome.Failed
        End Try
        If files.Count = 0 Then
            CloseAll(heldStreams)
            Return ScheduledImportOutcome.NothingToImport
        End If

        Dim written As New List(Of KeyValuePair(Of String, Byte()))()
        Dim carried As New List(Of OldFile)()
        Try
            If ScheduledStoreFiles.ReadLayoutVersion(storeFolder) > ScheduledStoreFiles.SupportedLayoutVersion Then
                CloseAll(heldStreams)
                Return ScheduledImportOutcome.StoreTooNew
            End If
            Using lockHandle As FileStream = ScheduledStoreFiles.AcquireWriteLock(storeFolder)
                If ScheduledStoreFiles.ReadLayoutVersion(storeFolder) > ScheduledStoreFiles.SupportedLayoutVersion Then
                    CloseAll(heldStreams)
                    Return ScheduledImportOutcome.StoreTooNew
                End If
                CopyAll(files, storeFolder, missedRuns, oldPaused, written, carried)
                For Each pair In written
                    Dim back As Byte() = File.ReadAllBytes(pair.Key)
                    Dim filter As Func(Of String, Byte(), Byte()) = ReadBackFilter
                    If filter IsNot Nothing Then back = filter(pair.Key, back)
                    If Not back.SequenceEqual(pair.Value) Then
                        RemoveCopies(written)
                        CloseAll(heldStreams)
                        AppFileLogger.WriteLine("Scheduled operations: import read-back differs; nothing moved")
                        Return ScheduledImportOutcome.ReadBackDiffers
                    End If
                Next
            End Using
        Catch ex As ScheduledStoreBusyException
            RemoveCopies(written)
            CloseAll(heldStreams)
            Return ScheduledImportOutcome.Busy
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse
                                   TypeOf ex Is System.Text.Json.JsonException OrElse TypeOf ex Is ArgumentException
            RemoveCopies(written)
            CloseAll(heldStreams)
            AppFileLogger.WriteLine("Scheduled operations: import could not write the store (" & ex.GetType().Name & ")")
            Return ScheduledImportOutcome.Failed
        End Try

        CloseAll(heldStreams)
        Return MoveOld(oldFolder, carried)
    End Function

    ''' <summary>The old operation files, journals and password blobs, top level only (the migrated folder is never read).</summary>
    Private Function CandidateFiles(oldFolder As String) As List(Of String)
        Dim result As New List(Of String)()
        For Each file As String In Directory.EnumerateFiles(oldFolder, "*.json")
            If NotOperations.Contains(Path.GetFileNameWithoutExtension(file), StringComparer.OrdinalIgnoreCase) Then Continue For
            result.Add(file)
        Next
        For Each name As String In JournalNames
            Dim file As String = Path.Combine(oldFolder, name)
            If System.IO.File.Exists(file) Then result.Add(file)
        Next
        Dim secrets As String = Path.Combine(oldFolder, ScheduledBackupCredentialStore.FolderName)
        If Directory.Exists(secrets) Then result.AddRange(Directory.EnumerateFiles(secrets, "*.dpapi"))
        Return result
    End Function

    Private Sub CopyAll(files As List(Of OldFile), storeFolder As String, missedRuns As MissedRunPolicy, oldPaused As Boolean,
                        written As List(Of KeyValuePair(Of String, Byte())), carried As List(Of OldFile))
        Dim importedIds As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        For Each item As OldFile In files.Where(Function(f) f.Relative.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
            Dim stem As String = Path.GetFileNameWithoutExtension(item.Source)
            Dim root As JsonObject = Nothing
            Try
                root = TryCast(JsonNode.Parse(Encoding.UTF8.GetString(item.Content)), JsonObject)
            Catch ex As System.Text.Json.JsonException
            End Try
            ' A file that is not an operation of its own name stays where it is (rule 6).
            If root Is Nothing OrElse Not IsSafeId(stem) OrElse
               Not String.Equals(ScheduledStoreFiles.ReadText(root, "id"), stem, StringComparison.OrdinalIgnoreCase) Then Continue For
            carried.Add(item)
            Dim target As String = Path.Combine(storeFolder, stem & ".json")
            If System.IO.File.Exists(target) Then Continue For
            If Not root.ContainsKey("retryMissedRunsAtStart") AndAlso
               ScheduledStoreFiles.ReadInteger(root, "version", 1) <= ScheduledStoreFiles.SupportedOperationVersion Then
                root("retryMissedRunsAtStart") = (missedRuns = MissedRunPolicy.RunOnceAtStart)
            End If
            Dim bytes As Byte() = New UTF8Encoding(False).GetBytes(ScheduledStoreFiles.ToText(root))
            ScheduledStoreFiles.ReplaceBytes(target, bytes)
            written.Add(New KeyValuePair(Of String, Byte())(target, bytes))
            importedIds.Add(stem)
        Next
        For Each item As OldFile In files.Where(Function(f) f.Relative.EndsWith(".dpapi", StringComparison.OrdinalIgnoreCase))
            Dim id As String = Path.GetFileNameWithoutExtension(item.Source)
            carried.Add(item)
            If Not importedIds.Contains(id) Then Continue For
            Dim folder As String = Path.Combine(storeFolder, ScheduledBackupCredentialStore.FolderName)
            Dim target As String = Path.Combine(folder, id & ".dpapi")
            If System.IO.File.Exists(target) Then Continue For
            Directory.CreateDirectory(folder)
            ScheduledStoreFiles.ReplaceBytes(target, item.Content)
            written.Add(New KeyValuePair(Of String, Byte())(target, item.Content))
        Next
        For Each item As OldFile In files.Where(Function(f) JournalNames.Contains(f.Relative, StringComparer.OrdinalIgnoreCase))
            carried.Add(item)
            Dim target As String = Path.Combine(storeFolder, item.Relative)
            If System.IO.File.Exists(target) Then Continue For
            ScheduledStoreFiles.ReplaceBytes(target, item.Content)
            written.Add(New KeyValuePair(Of String, Byte())(target, item.Content))
        Next
        Dim storeFile As String = Path.Combine(storeFolder, ScheduledStoreFiles.StoreFileName)
        If Not System.IO.File.Exists(storeFile) Then
            Dim seed As New JsonObject From {
                {"version", ScheduledStoreFiles.SupportedLayoutVersion},
                {"paused", oldPaused},
                {"changedAt", ScheduledJson.FormatTime(DateTime.Now)},
                {"changedBy", ScheduledElection.Product}}
            Dim bytes As Byte() = New UTF8Encoding(False).GetBytes(ScheduledStoreFiles.ToText(seed))
            ScheduledStoreFiles.ReplaceBytes(storeFile, bytes)
            written.Add(New KeyValuePair(Of String, Byte())(storeFile, bytes))
        End If
    End Sub

    Private Function IsSafeId(id As String) As Boolean
        Return id.Length > 0 AndAlso id.All(Function(c) Char.IsLetterOrDigit(c) OrElse c = "-"c)
    End Function

    ''' <summary>Removes the copies this pass wrote, each only while it still holds the bytes written.</summary>
    Private Sub RemoveCopies(written As List(Of KeyValuePair(Of String, Byte())))
        For Each pair In written
            Try
                If System.IO.File.Exists(pair.Key) AndAlso File.ReadAllBytes(pair.Key).SequenceEqual(pair.Value) Then File.Delete(pair.Key)
            Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
                AppFileLogger.WriteLine("Scheduled operations: import could not remove a copy (" & ex.GetType().Name & ")")
            End Try
        Next
    End Sub

    ''' <summary>Moves every carried old file into the migrated folder; one that fails puts back what was moved.</summary>
    Private Function MoveOld(oldFolder As String, carried As List(Of OldFile)) As ScheduledImportOutcome
        Dim migrated As String = Path.Combine(oldFolder, MigratedFolderName)
        Dim moved As New List(Of KeyValuePair(Of String, String))()
        Try
            For Each item As OldFile In carried
                Dim target As String = Path.Combine(migrated, item.Relative)
                Directory.CreateDirectory(Path.GetDirectoryName(target))
                If System.IO.File.Exists(target) Then target = target & "." & DateTime.Now.ToString("yyyyMMddHHmmss")
                File.Move(item.Source, target)
                moved.Add(New KeyValuePair(Of String, String)(item.Source, target))
            Next
            Return ScheduledImportOutcome.Imported
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            For Each pair In moved
                Try
                    File.Move(pair.Value, pair.Key)
                Catch inner As Exception When TypeOf inner Is IOException OrElse TypeOf inner Is UnauthorizedAccessException
                End Try
            Next
            AppFileLogger.WriteLine("Scheduled operations: import could not move the old files (" & ex.GetType().Name & ")")
            Return ScheduledImportOutcome.Failed
        End Try
    End Function

    Private Sub CloseAll(heldStreams As List(Of FileStream))
        For Each stream As FileStream In heldStreams
            stream.Dispose()
        Next
        heldStreams.Clear()
    End Sub

End Module
