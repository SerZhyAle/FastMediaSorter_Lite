Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Diagnostics
Imports System.Globalization
Imports System.IO
Imports System.IO.Compression
Imports System.Linq
Imports System.Text.Json
Imports System.Threading
Imports System.Threading.Tasks
Imports Sza.FileEngineKit

' Guided restore of a retained local scheduled folder backup copy (ticket FMSWIN-0824).
'
' Discovers unsealed local `.zip` copies written by FileDO's `backup` command (numbered generations
' `<stem>_<NNN>.zip` or dated retention `<stem>-<yyMMddHHmm>.zip`), enforces safe pre-flight checks
' (never touches the live working folder or any non-empty destination), and invokes FileDO's `restore`
' verb without `y`, `suffix`, or `del`.

Friend Module ScheduledBackupRestorePolicy

    ''' <summary>True when the backup destination is a local drive folder (neither UNC nor a resource/Drive channel).</summary>
    Friend Function IsLocalBackupDestination(location As ScheduledLocation) As Boolean
        If location Is Nothing OrElse location.Kind <> ScheduledLocationKind.Path Then Return False
        Dim canonical As String = ScheduledPaths.CanonicalFolder(location.Path)
        If canonical.Length = 0 Then Return False
        Return Not canonical.StartsWith("\\", StringComparison.Ordinal)
    End Function

    ''' <summary>Whether "Restore copy.." may run for this operation right now, and the reason otherwise.</summary>
    Friend Function CheckOperation(op As ScheduledOperation, isRunning As Boolean, isQueued As Boolean) As ScheduledCommandState
        If op Is Nothing Then Return New ScheduledCommandState(False, "")
        If op.Halt = ScheduledHalt.InvalidDefinition Then
            Return New ScheduledCommandState(False, ScheduledText.IssueText(New ScheduledIssue(ScheduledIssueCode.DefinitionUnreadable)))
        End If
        If op.Action <> ScheduledAction.Backup Then
            Return New ScheduledCommandState(False, Localization.T("Восстановление доступно только для операций резервного копирования папки."))
        End If
        If op.IsBackupSet Then
            ' `filedo restore` is the folder verb; a set's archive returns through `backup set restore` (FMSWIN-1208).
            Return New ScheduledCommandState(False, Localization.T("Набор резервного копирования восстанавливается в самой FileDO."))
        End If
        If op.BackupSealed Then
            Return New ScheduledCommandState(False, Localization.T("Восстановление доступно только для незашифрованных локальных резервных копий."))
        End If
        If Not IsLocalBackupDestination(op.Destination) Then
            Return New ScheduledCommandState(False, Localization.T("Восстановление доступно только для локальных папок с резервными копиями."))
        End If
        If isRunning OrElse isQueued Then
            Return New ScheduledCommandState(False, Localization.T("Эта операция сейчас выполняется. Дождитесь завершения перед восстановлением."))
        End If
        Return New ScheduledCommandState(True, "")
    End Function

End Module

''' <summary>One retained local backup archive found in an operation's destination folder.</summary>
Friend NotInheritable Class ScheduledBackupCopy

    Friend Property FileName As String = ""
    Friend Property FullPath As String = ""
    Friend Property Timestamp As DateTime
    Friend Property SizeBytes As Long
    Friend Property GenerationNumber As Integer?
    Friend Property SequenceNumber As Integer = 1
    Friend Property Retention As BackupRetentionMode = BackupRetentionMode.Generations

    Friend Function CopyLabel() As String
        If Retention = BackupRetentionMode.Generations AndAlso GenerationNumber.HasValue Then
            Return Localization.TF("Копия #{0}", GenerationNumber.Value.ToString("000", CultureInfo.InvariantCulture))
        End If
        Return Localization.T("Копия по дате")
    End Function

    Friend Function DisplayTitle() As String
        Dim whenText As String = Localization.LtrValue(ScheduledText.ShortDateTimeText(Timestamp))
        Return Localization.TF("{0} - {1} ({2})", whenText, CopyLabel(), ScheduledBackupRestoreText.SizeText(SizeBytes))
    End Function

End Class

''' <summary>Result of scanning an operation's local backup destination folder.</summary>
Friend NotInheritable Class ScheduledBackupScanResult

    Friend Property DestinationFolder As String = ""
    Friend Property Copies As IReadOnlyList(Of ScheduledBackupCopy) = Array.Empty(Of ScheduledBackupCopy)()
    Friend Property DestinationMissing As Boolean
    ''' <summary>"" when readable, else "denied" or "unreadable".</summary>
    Friend Property ScanErrorCode As String = ""

End Class

''' <summary>Scans a local backup destination for retained `.zip` copies belonging to one operation.</summary>
Friend Module ScheduledBackupCopies

    Friend Function Scan(op As ScheduledOperation) As ScheduledBackupScanResult
        Dim result As New ScheduledBackupScanResult()
        If op Is Nothing OrElse op.Destination Is Nothing Then
            result.DestinationMissing = True
            Return result
        End If
        Dim dest As String = ScheduledPaths.CanonicalFolder(op.Destination.Path)
        result.DestinationFolder = If(dest.Length > 0, dest, If(op.Destination.Path, "").Trim())
        If dest.Length = 0 OrElse Not Directory.Exists(dest) Then
            result.DestinationMissing = True
            Return result
        End If

        Dim found As New List(Of ScheduledBackupCopy)()
        Dim stem As String = op.BackupStem
        Try
            Dim dir As New DirectoryInfo(dest)
            For Each entry As FileInfo In dir.EnumerateFiles()
                If (entry.Attributes And FileAttributes.ReparsePoint) <> 0 Then Continue For
                If op.BackupRetention = BackupRetentionMode.Dated Then
                    Dim stamp As DateTime
                    Dim sequence As Integer
                    If BackupCommandLine.TryParseDatedArchiveStamp(entry.Name, stem, BackupRemoteSet.ZipExtension, stamp, sequence) Then
                        found.Add(New ScheduledBackupCopy With {
                            .FileName = entry.Name,
                            .FullPath = entry.FullName,
                            .Timestamp = stamp,
                            .SizeBytes = entry.Length,
                            .GenerationNumber = Nothing,
                            .SequenceNumber = sequence,
                            .Retention = BackupRetentionMode.Dated})
                    End If
                Else
                    Dim slot As Integer = BackupRemoteSet.SlotNumberOf(entry.Name, stem, BackupRemoteSet.ZipExtension, ScheduledOperation.MaxBackupKeepCount)
                    If slot > 0 Then
                        found.Add(New ScheduledBackupCopy With {
                            .FileName = entry.Name,
                            .FullPath = entry.FullName,
                            .Timestamp = DateTime.SpecifyKind(entry.LastWriteTimeUtc.ToLocalTime(), DateTimeKind.Unspecified),
                            .SizeBytes = entry.Length,
                            .GenerationNumber = slot,
                            .Retention = BackupRetentionMode.Generations})
                    End If
                End If
            Next
            result.Copies = found.
                OrderByDescending(Function(c) c.Timestamp).
                ThenByDescending(Function(c) If(c.GenerationNumber, c.SequenceNumber)).
                ThenByDescending(Function(c) c.FileName, StringComparer.OrdinalIgnoreCase).
                ToList()
        Catch ex As UnauthorizedAccessException
            AppFileLogger.LogException("Scheduled operations: reading backup copies in " & dest, ex)
            result.ScanErrorCode = "denied"
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is ArgumentException OrElse TypeOf ex Is NotSupportedException
            AppFileLogger.LogException("Scheduled operations: reading backup copies in " & dest, ex)
            result.ScanErrorCode = "unreadable"
        End Try
        Return result
    End Function

    Friend Function MatchPreferredFileName(copies As IReadOnlyList(Of ScheduledBackupCopy), preferredPath As String) As String
        If copies Is Nothing OrElse copies.Count = 0 Then Return ""
        If Not String.IsNullOrWhiteSpace(preferredPath) Then
            Dim trimmed As String = preferredPath.Trim()
            Dim preferredName As String = ""
            Try
                preferredName = Path.GetFileName(trimmed)
            Catch ex As ArgumentException
                preferredName = ""
            End Try
            For Each copy As ScheduledBackupCopy In copies
                If String.Equals(copy.FullPath, trimmed, StringComparison.OrdinalIgnoreCase) OrElse
                   (preferredName.Length > 0 AndAlso String.Equals(copy.FileName, preferredName, StringComparison.OrdinalIgnoreCase)) Then
                    Return copy.FileName
                End If
            Next
        End If
        Return copies(0).FileName
    End Function

End Module

Friend Enum BackupRestoreFailureCode
    None = 0
    FileDoMissing = 1
    CopyNotSelected = 2
    ArchiveMissing = 3
    ArchiveUnreadable = 4
    ArchiveDamaged = 5
    TargetMissing = 6
    TargetNotLocal = 7
    TargetProtected = 8
    TargetInsideSource = 9
    TargetIsFile = 10
    TargetNotEmpty = 11
    TargetParentMissing = 12
    TargetNoWriteAccess = 13
    DiskFull = 14
    FileDoStartFailed = 15
    RestoreRefused = 16
    RestoreFailed = 17
    RestoreNotProven = 18
    Cancelled = 19
    ContainerCredentialOrTamper = 20
    ContainerUnsupported = 21
End Enum

Friend Structure BackupRestoreValidationResult

    Friend ReadOnly Ok As Boolean
    Friend ReadOnly Code As BackupRestoreFailureCode
    Friend ReadOnly CanonicalTarget As String
    Friend ReadOnly RowId As String

    Private Sub New(ok As Boolean, code As BackupRestoreFailureCode, canonicalTarget As String, rowId As String)
        Me.Ok = ok
        Me.Code = code
        Me.CanonicalTarget = If(canonicalTarget, "")
        Me.RowId = If(rowId, "")
    End Sub

    Friend Shared Function Passed(canonicalTarget As String) As BackupRestoreValidationResult
        Return New BackupRestoreValidationResult(True, BackupRestoreFailureCode.None, canonicalTarget, "")
    End Function

    Friend Shared Function Failed(code As BackupRestoreFailureCode, Optional rowId As String = "") As BackupRestoreValidationResult
        Return New BackupRestoreValidationResult(False, code, "", rowId)
    End Function

End Structure

''' <summary>Pre-flight safety checks that refuse unsafe or damaged restores before anything is written.</summary>
Friend Module ScheduledBackupRestoreValidator

    Private Const RestoreTargetRowId As String = "restore-target"
    Private Const RestoreCopyRowId As String = "restore-copy"

    Friend Function ValidateTargetPath(rawTarget As String, op As ScheduledOperation,
                                       protectedFolders As ProtectedFolders) As BackupRestoreValidationResult
        If String.IsNullOrWhiteSpace(rawTarget) Then
            Return BackupRestoreValidationResult.Failed(BackupRestoreFailureCode.TargetMissing, RestoreTargetRowId)
        End If
        Dim canonical As String = ScheduledPaths.CanonicalFolder(rawTarget)
        If canonical.Length = 0 OrElse canonical.StartsWith("\\", StringComparison.Ordinal) Then
            Return BackupRestoreValidationResult.Failed(BackupRestoreFailureCode.TargetNotLocal, RestoreTargetRowId)
        End If
        If protectedFolders IsNot Nothing AndAlso protectedFolders.Covers(canonical) Then
            Return BackupRestoreValidationResult.Failed(BackupRestoreFailureCode.TargetProtected, RestoreTargetRowId)
        End If
        If op IsNot Nothing AndAlso op.Source IsNot Nothing AndAlso op.Source.Kind = ScheduledLocationKind.Path Then
            Dim canonicalSource As String = ScheduledPaths.CanonicalFolder(op.Source.Path)
            If canonicalSource.Length > 0 AndAlso
               (FolderPaths.IsSameOrInside(canonical, canonicalSource) OrElse FolderPaths.IsSameOrInside(canonicalSource, canonical)) Then
                Return BackupRestoreValidationResult.Failed(BackupRestoreFailureCode.TargetInsideSource, RestoreTargetRowId)
            End If
        End If
        Return BackupRestoreValidationResult.Passed(canonical)
    End Function

    Friend Function ValidateTargetDisk(canonicalTarget As String) As BackupRestoreFailureCode
        If String.IsNullOrEmpty(canonicalTarget) Then Return BackupRestoreFailureCode.TargetMissing
        Try
            If File.Exists(canonicalTarget) Then Return BackupRestoreFailureCode.TargetIsFile
            If Directory.Exists(canonicalTarget) Then
                If Directory.EnumerateFileSystemEntries(canonicalTarget).Any() Then
                    Return BackupRestoreFailureCode.TargetNotEmpty
                End If
                Return ProbeWritable(canonicalTarget)
            End If
            Dim parent As String = Path.GetDirectoryName(canonicalTarget)
            If String.IsNullOrEmpty(parent) OrElse Not Directory.Exists(parent) Then
                Return BackupRestoreFailureCode.TargetParentMissing
            End If
            Return ProbeWritable(parent)
        Catch ex As UnauthorizedAccessException
            AppFileLogger.LogException("Scheduled operations: checking restore target " & canonicalTarget, ex)
            Return BackupRestoreFailureCode.TargetNoWriteAccess
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is ArgumentException OrElse TypeOf ex Is NotSupportedException
            AppFileLogger.LogException("Scheduled operations: checking restore target " & canonicalTarget, ex)
            Return BackupRestoreFailureCode.TargetNoWriteAccess
        End Try
    End Function

    Private Function ProbeWritable(folder As String) As BackupRestoreFailureCode
        Dim probe As String = Path.Combine(folder, ".fms-restore-probe-" & Guid.NewGuid().ToString("N") & ".tmp")
        Try
            Using stream As New FileStream(probe, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1)
                stream.WriteByte(0)
            End Using
            Return BackupRestoreFailureCode.None
        Catch ex As Exception When TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is IOException
            AppFileLogger.LogException("Scheduled operations: probing write permission in " & folder, ex)
            Return BackupRestoreFailureCode.TargetNoWriteAccess
        Finally
            Try
                If File.Exists(probe) Then File.Delete(probe)
            Catch ex As Exception When TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is IOException
            End Try
        End Try
    End Function

    Friend Function ValidateArchiveDisk(archivePath As String) As BackupRestoreFailureCode
        If String.IsNullOrWhiteSpace(archivePath) OrElse Not File.Exists(archivePath) Then
            Return BackupRestoreFailureCode.ArchiveMissing
        End If
        Try
            Using stream As New FileStream(archivePath, FileMode.Open, FileAccess.Read, FileShare.Read)
                Using archive As New ZipArchive(stream, ZipArchiveMode.Read)
                    Dim ignored As Integer = archive.Entries.Count
                End Using
            End Using
            Return BackupRestoreFailureCode.None
        Catch ex As InvalidDataException
            AppFileLogger.LogException("Scheduled operations: damaged backup archive " & archivePath, ex)
            Return BackupRestoreFailureCode.ArchiveDamaged
        Catch ex As Exception When TypeOf ex Is FileNotFoundException OrElse TypeOf ex Is DirectoryNotFoundException
            Return BackupRestoreFailureCode.ArchiveMissing
        Catch ex As Exception When TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is IOException
            AppFileLogger.LogException("Scheduled operations: unreadable backup archive " & archivePath, ex)
            Return BackupRestoreFailureCode.ArchiveUnreadable
        End Try
    End Function

    Friend Function ValidateAll(op As ScheduledOperation, copy As ScheduledBackupCopy, rawTarget As String,
                                fileDoAvailable As Boolean, protectedFolders As ProtectedFolders) As BackupRestoreValidationResult
        If Not fileDoAvailable Then
            Return BackupRestoreValidationResult.Failed(BackupRestoreFailureCode.FileDoMissing)
        End If
        If copy Is Nothing OrElse String.IsNullOrWhiteSpace(copy.FullPath) Then
            Return BackupRestoreValidationResult.Failed(BackupRestoreFailureCode.CopyNotSelected, RestoreCopyRowId)
        End If
        Dim pathCheck As BackupRestoreValidationResult = ValidateTargetPath(rawTarget, op, protectedFolders)
        If Not pathCheck.Ok Then Return pathCheck
        Dim diskProblem As BackupRestoreFailureCode = ValidateTargetDisk(pathCheck.CanonicalTarget)
        If diskProblem <> BackupRestoreFailureCode.None Then
            Return BackupRestoreValidationResult.Failed(diskProblem, RestoreTargetRowId)
        End If
        Dim archiveProblem As BackupRestoreFailureCode = ValidateArchiveDisk(copy.FullPath)
        If archiveProblem <> BackupRestoreFailureCode.None Then
            Return BackupRestoreValidationResult.Failed(archiveProblem, RestoreCopyRowId)
        End If
        Return BackupRestoreValidationResult.Passed(pathCheck.CanonicalTarget)
    End Function

End Module

''' <summary>Builds FileDO `restore` CLI arguments and parses progress/outcome from its `--events` stream.</summary>
Friend Module BackupRestoreCommandLine

    ''' <summary>`restore &lt;archive&gt; to &lt;target&gt; --no-ui --events .. --stop-file ..` (no `y`, `suffix`, or `del`).</summary>
    Friend Function Arguments(archivePath As String, targetFolder As String, eventsFile As String, stopFile As String) As List(Of String)
        Return New List(Of String) From {
            "restore", archivePath, "to", targetFolder, "--no-ui", "--events", eventsFile, "--stop-file", stopFile}
    End Function

    Friend Function TryReadProgress(eventsText As String, ByRef doneBytes As Long, ByRef totalBytes As Long,
                                    ByRef doneItems As Long, ByRef totalItems As Long) As Boolean
        doneBytes = 0L
        totalBytes = 0L
        doneItems = 0L
        totalItems = 0L
        If String.IsNullOrEmpty(eventsText) Then Return False
        Dim complete As Integer = eventsText.LastIndexOf(ChrW(10))
        If complete < 0 Then Return False
        Dim found As Boolean = False
        Dim versionChecked As Boolean = False
        For Each rawLine As String In eventsText.Substring(0, complete).Split(ChrW(10))
            Dim line As String = rawLine.Trim()
            If line.Length = 0 Then Continue For
            Try
                Using doc As JsonDocument = JsonDocument.Parse(line)
                    Dim root As JsonElement = doc.RootElement
                    If root.ValueKind <> JsonValueKind.Object Then Continue For
                    If Not versionChecked Then
                        versionChecked = True
                        Dim carrier As JsonElement
                        If root.TryGetProperty("schemaVersion", carrier) Then
                            Dim version As Integer
                            If carrier.ValueKind <> JsonValueKind.Number OrElse Not carrier.TryGetInt32(version) OrElse version > 1 Then
                                Return False
                            End If
                        End If
                    End If
                    Dim kind As JsonElement
                    If Not root.TryGetProperty("kind", kind) OrElse kind.ValueKind <> JsonValueKind.String Then Continue For
                    If Not String.Equals(kind.GetString(), "progress", StringComparison.Ordinal) Then Continue For
                    Dim data As JsonElement
                    If Not root.TryGetProperty("data", data) OrElse data.ValueKind <> JsonValueKind.Object Then Continue For
                    doneBytes = Math.Max(0L, ReadLong(data, "doneBytes"))
                    totalBytes = Math.Max(0L, ReadLong(data, "totalBytes"))
                    doneItems = Math.Max(0L, ReadLong(data, "doneItems"))
                    totalItems = Math.Max(0L, ReadLong(data, "totalItems"))
                    found = True
                End Using
            Catch ex As JsonException
            End Try
        Next
        Return found
    End Function

    Private Function ReadLong(data As JsonElement, name As String) As Long
        Dim value As JsonElement
        Dim number As Long
        If data.TryGetProperty(name, value) AndAlso value.ValueKind = JsonValueKind.Number AndAlso value.TryGetInt64(number) Then
            Return number
        End If
        Return 0L
    End Function

    Friend Function Classify(events As FillEvents, exitCode As Integer?, stopRequested As Boolean) As BackupRestoreFailureCode
        If events Is Nothing OrElse events.Refused OrElse Not events.HasResult Then
            Return If(stopRequested, BackupRestoreFailureCode.Cancelled, BackupRestoreFailureCode.RestoreNotProven)
        End If
        Dim code As Integer = If(exitCode.HasValue, exitCode.Value, -1)
        Select Case events.Verdict
            Case "Failed"
                Select Case code
                    Case 1, FillEvents.ContainerDamagedExit : Return BackupRestoreFailureCode.ArchiveDamaged
                    Case FillEvents.ContainerCredentialOrTamperExit : Return BackupRestoreFailureCode.ContainerCredentialOrTamper
                    Case Else : Return BackupRestoreFailureCode.RestoreNotProven
                End Select
            Case "Done", "Passed"
                If stopRequested Then Return BackupRestoreFailureCode.Cancelled
                Return If(code = 0, BackupRestoreFailureCode.None, BackupRestoreFailureCode.RestoreNotProven)
            Case "Stopped"
                Return If(stopRequested AndAlso code = FillEvents.StoppedExit,
                          BackupRestoreFailureCode.Cancelled,
                          BackupRestoreFailureCode.RestoreNotProven)
            Case "Not proven"
                If stopRequested Then Return BackupRestoreFailureCode.Cancelled
                Select Case code
                    Case 13 : Return BackupRestoreFailureCode.DiskFull
                    Case 10 : Return BackupRestoreFailureCode.RestoreRefused
                    Case 11 : Return BackupRestoreFailureCode.ArchiveMissing
                    Case FillEvents.ContainerUnsupportedExit : Return BackupRestoreFailureCode.ContainerUnsupported
                    Case 2, 12, 14, 15, FillEvents.ContainerTransportUnavailableExit, FillEvents.ContainerBusyExit
                        Return BackupRestoreFailureCode.RestoreNotProven
                    Case Else : Return BackupRestoreFailureCode.RestoreNotProven
                End Select
            Case Else
                Return If(stopRequested, BackupRestoreFailureCode.Cancelled, BackupRestoreFailureCode.RestoreNotProven)
        End Select
    End Function

End Module

Friend NotInheritable Class BackupRestoreRunResult

    Friend Property Code As BackupRestoreFailureCode = BackupRestoreFailureCode.None
    Friend Property TargetFolder As String = ""
    Friend Property ArchivePath As String = ""
    Friend Property FilesRestored As Long?
    Friend Property BytesRestored As Long?

    Friend ReadOnly Property IsSuccess As Boolean
        Get
            Return Code = BackupRestoreFailureCode.None
        End Get
    End Property

    Friend ReadOnly Property CanRetry As Boolean
        Get
            Select Case Code
                Case BackupRestoreFailureCode.DiskFull,
                     BackupRestoreFailureCode.FileDoStartFailed,
                     BackupRestoreFailureCode.RestoreFailed,
                     BackupRestoreFailureCode.RestoreNotProven,
                     BackupRestoreFailureCode.ArchiveUnreadable,
                     BackupRestoreFailureCode.TargetNoWriteAccess
                    Return True
                Case Else
                    Return False
            End Select
        End Get
    End Property

End Class

''' <summary>Runs pre-flight validation and FileDO `restore` off the UI thread with live progress and safe cancellation.</summary>
Friend Module ScheduledBackupRestoreRunner

    Private ReadOnly StopGrace As TimeSpan = TimeSpan.FromSeconds(30)

    Friend Function RunAsync(op As ScheduledOperation, copy As ScheduledBackupCopy, rawTarget As String,
                             report As Action(Of Integer, Double?, String), ct As CancellationToken,
                             Optional findFileDo As Func(Of String) = Nothing,
                             Optional protectedFolders As ProtectedFolders = Nothing) As Task(Of BackupRestoreRunResult)
        Return Task.Run(Function() RunSync(op, copy, rawTarget, report, ct, findFileDo, protectedFolders))
    End Function

    Private Function RunSync(op As ScheduledOperation, copy As ScheduledBackupCopy, rawTarget As String,
                             report As Action(Of Integer, Double?, String), ct As CancellationToken,
                             findFileDo As Func(Of String), protectedFolders As ProtectedFolders) As BackupRestoreRunResult
        report?.Invoke(0, Nothing, Localization.T("Проверка архива и папки назначения"))
        Dim exe As String = If(findFileDo IsNot Nothing, findFileDo.Invoke(), FileDoLocator.Find())
        Dim effectiveProtected As ProtectedFolders = If(protectedFolders, ProtectedFolders.ForThisMachine())
        Dim check As BackupRestoreValidationResult = ScheduledBackupRestoreValidator.ValidateAll(
            op, copy, rawTarget, Not String.IsNullOrWhiteSpace(exe), effectiveProtected)
        Dim archivePath As String = If(copy?.FullPath, "")
        If Not check.Ok Then
            Return New BackupRestoreRunResult With {
                .Code = check.Code,
                .TargetFolder = If(rawTarget, "").Trim(),
                .ArchivePath = archivePath}
        End If
        If ct.IsCancellationRequested Then
            Return New BackupRestoreRunResult With {
                .Code = BackupRestoreFailureCode.Cancelled,
                .TargetFolder = check.CanonicalTarget,
                .ArchivePath = archivePath}
        End If

        Dim runDir As String = Path.Combine(Path.GetTempPath(), "FastMediaSorter-backup-restore", Guid.NewGuid().ToString("N"))
        Dim eventsFile As String = Path.Combine(runDir, "restore-events.jsonl")
        Dim stopFile As String = Path.Combine(runDir, "restore-stop")
        Dim removedEmptyTarget As Boolean = False
        Dim restoredSucceeded As Boolean = False
        Try
            If Directory.Exists(check.CanonicalTarget) AndAlso Not String.IsNullOrEmpty(Path.GetDirectoryName(check.CanonicalTarget)) Then
                Try
                    ' Hand an existing empty folder to FileDO as an exact destination so files unpack directly inside it
                    ' rather than under a nested subfolder; non-recursive Delete fails atomically if a file appeared.
                    Directory.Delete(check.CanonicalTarget, False)
                    removedEmptyTarget = True
                Catch ex As IOException
                    AppFileLogger.LogException("Scheduled operations: preparing empty restore target " & check.CanonicalTarget, ex)
                    Dim codeOnBusy As BackupRestoreFailureCode = If(
                        Directory.Exists(check.CanonicalTarget) AndAlso Directory.EnumerateFileSystemEntries(check.CanonicalTarget).Any(),
                        BackupRestoreFailureCode.TargetNotEmpty,
                        BackupRestoreFailureCode.TargetNoWriteAccess)
                    Return New BackupRestoreRunResult With {
                        .Code = codeOnBusy,
                        .TargetFolder = check.CanonicalTarget,
                        .ArchivePath = archivePath}
                Catch ex As UnauthorizedAccessException
                    AppFileLogger.LogException("Scheduled operations: preparing empty restore target " & check.CanonicalTarget, ex)
                    Return New BackupRestoreRunResult With {
                        .Code = BackupRestoreFailureCode.TargetNoWriteAccess,
                        .TargetFolder = check.CanonicalTarget,
                        .ArchivePath = archivePath}
                End Try
            End If

            Directory.CreateDirectory(runDir)
            report?.Invoke(1, Nothing, Localization.T("Восстановление файлов"))

            Dim manifest As FileEngineManifest = Nothing
            Dim failKind As FileEngineFallbackKind = FileEngineFallbackKind.None
            Dim diagToken As String = ""
            If Not FileDoLocator.TryGetManifest(exe, manifest, failKind, diagToken) OrElse Not manifest.HasOperation("restore") Then
                AppFileLogger.WriteLine("Scheduled operations: FileDO restore fallback=" & failKind.ToString() &
                                        " reason=" & FileEngineFallbackPolicy.SanitizeDiagnosticToken(diagToken, "unsupported"))
                Return New BackupRestoreRunResult With {
                    .Code = BackupRestoreFailureCode.FileDoStartFailed,
                    .TargetFolder = check.CanonicalTarget,
                    .ArchivePath = archivePath}
            End If

            Dim effectiveStopGrace As TimeSpan = If(
                ScheduledServiceRuntime.IsServiceProcess AndAlso ScheduledServiceRuntime.HelperStopGrace < StopGrace,
                ScheduledServiceRuntime.HelperStopGrace, StopGrace)

            Dim runOpts As New FileEngineRunOptions With {
                .OperationName = "restore",
                .Arguments = BackupRestoreCommandLine.Arguments(archivePath, check.CanonicalTarget, eventsFile, stopFile),
                .Isolation = FileDoLocator.CreateIsolationOptions(useSharedState:=False, suppressHistory:=True),
                .EventsFilePath = eventsFile,
                .StopFilePath = stopFile,
                .StopGraceMs = CInt(Math.Max(100.0, effectiveStopGrace.TotalMilliseconds)),
                .PollIntervalMs = 150,
                .EnsureJsonFlag = False,
                .OnEvent = Sub(evt As FileEngineEvent)
                               If report Is Nothing OrElse evt Is Nothing OrElse evt.Kind <> FileEngineEventKind.Progress Then Return
                               Dim frac As Double? = Nothing
                               If evt.TotalBytes > 0L Then
                                   frac = Math.Max(0.0, Math.Min(1.0, evt.DoneBytes / CDbl(evt.TotalBytes)))
                               End If
                               report.Invoke(1, frac, ScheduledBackupRestoreText.ProgressDetail(
                                   evt.DoneItems, evt.TotalItems, evt.DoneBytes, evt.TotalBytes))
                           End Sub
            }

            Dim execResult As FileEngineExecutionResult = FileDoLocator.CreateTierARunner().RunWithResolvedEngine(
                exe, manifest, runOpts, ct)
            If execResult Is Nothing OrElse Not execResult.Started Then
                AppFileLogger.WriteLine("Scheduled operations: FileDO restore " &
                                        If(execResult IsNot Nothing, execResult.FormatSafeDiagnosticLog(), "no-result"))
                Return New BackupRestoreRunResult With {
                    .Code = BackupRestoreFailureCode.FileDoStartFailed,
                    .TargetFolder = check.CanonicalTarget,
                    .ArchivePath = archivePath}
            End If

            Dim exitCode As Integer? = If(Not execResult.TerminatedByJobObject, CType(execResult.ProcessExitCode, Integer?), Nothing)
            Dim events As FillEvents = ReadEvents(eventsFile)
            Dim code As BackupRestoreFailureCode = BackupRestoreCommandLine.Classify(events, exitCode, execResult.StopRequested)
            If code = BackupRestoreFailureCode.None Then
                restoredSucceeded = True
            Else
                AppFileLogger.WriteLine("Scheduled operations: FileDO restore " & execResult.FormatSafeDiagnosticLog())
            End If
            Return New BackupRestoreRunResult With {
                .Code = code,
                .TargetFolder = check.CanonicalTarget,
                .ArchivePath = archivePath,
                .FilesRestored = events?.Number("files"),
                .BytesRestored = events?.Number("bytes")}
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            AppFileLogger.LogException("Scheduled operations: running backup restore", ex)
            Return New BackupRestoreRunResult With {
                .Code = BackupRestoreFailureCode.RestoreFailed,
                .TargetFolder = check.CanonicalTarget,
                .ArchivePath = archivePath}
        Finally
            If removedEmptyTarget AndAlso Not restoredSucceeded AndAlso Not Directory.Exists(check.CanonicalTarget) Then
                Try
                    Directory.CreateDirectory(check.CanonicalTarget)
                Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
                End Try
            End If
            Try
                If Directory.Exists(runDir) Then Directory.Delete(runDir, True)
            Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            End Try
        End Try
    End Function

    Private Function ReadEvents(eventsFile As String) As FillEvents
        Dim text As String = ReadEventsTextShared(eventsFile)
        If text.Length = 0 Then Return Nothing
        Return FillEvents.Parse(text)
    End Function

    Private Function ReadEventsTextShared(eventsFile As String) As String
        If Not File.Exists(eventsFile) Then Return ""
        Try
            Using stream As New FileStream(eventsFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite Or FileShare.Delete)
                Using reader As New StreamReader(stream)
                    Return reader.ReadToEnd()
                End Using
            End Using
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            Return ""
        End Try
    End Function

End Module

''' <summary>Plain-language localized sentences for backup copy display, retention hints, and restore errors.</summary>
Friend Module ScheduledBackupRestoreText

    Friend Function SizeText(bytes As Long) As String
        Const Kilobyte As Double = 1024.0
        Const Megabyte As Double = Kilobyte * 1024.0
        Const Gigabyte As Double = Megabyte * 1024.0
        Dim value As Double = Math.Max(0L, bytes)
        If value < Kilobyte Then
            Return Localization.TF("{0} Б", Math.Round(value).ToString("0", CultureInfo.CurrentCulture))
        End If
        If value < Megabyte Then
            Return Localization.TF("{0} КБ", (value / Kilobyte).ToString("0.0", CultureInfo.CurrentCulture))
        End If
        If value < Gigabyte Then
            Dim fmt As String = If(value < 10.0 * Megabyte, "0.0", "0")
            Return Localization.TF("{0} МБ", (value / Megabyte).ToString(fmt, CultureInfo.CurrentCulture))
        End If
        Return Localization.TF("{0} ГБ", (value / Gigabyte).ToString("0.0", CultureInfo.CurrentCulture))
    End Function

    Friend Function RetentionExplanation(op As ScheduledOperation) As String
        Dim dest As String = Localization.LtrValue(If(op?.Destination?.Path, ""))
        If op IsNot Nothing AndAlso op.BackupRetention = BackupRetentionMode.Dated Then
            If op.BackupKeepMonthly Then
                Return Localization.TF("Копии хранятся в папке {0}. Операция хранит копии за {1} дн. и первую копию каждого месяца.", dest, op.BackupKeepDays)
            End If
            Return Localization.TF("Копии хранятся в папке {0}. Операция хранит копии за {1} дн.", dest, op.BackupKeepDays)
        End If
        Dim keepCount As Integer = If(op IsNot Nothing, op.BackupKeepCount, ScheduledOperation.DefaultBackupKeepCount)
        Return Localization.TF("Копии хранятся в папке {0}. Операция сохраняет до {1} последних пронумерованных копий.", dest, keepCount)
    End Function

    Friend Function EmptyStateMessage(scan As ScheduledBackupScanResult, op As ScheduledOperation) As String
        Dim dest As String = Localization.LtrValue(If(Not String.IsNullOrEmpty(scan?.DestinationFolder), scan.DestinationFolder, If(op?.Destination?.Path, "")))
        If scan IsNot Nothing Then
            If String.Equals(scan.ScanErrorCode, "denied", StringComparison.Ordinal) Then
                Return Localization.TF("Нет доступа к папке с резервными копиями: {0}. Проверьте права доступа к папке.", dest)
            End If
            If String.Equals(scan.ScanErrorCode, "unreadable", StringComparison.Ordinal) Then
                Return Localization.TF("Не удалось прочитать папку с резервными копиями: {0}.", dest)
            End If
            If scan.DestinationMissing Then
                Return Localization.TF("В папке назначения ещё нет резервных копий - сама папка ещё не создана. {0}", RetentionExplanation(op))
            End If
        End If
        Return Localization.TF("В папке назначения пока нет ни одной резервной копии этой операции. {0}", RetentionExplanation(op))
    End Function

    Friend Function ProgressDetail(doneItems As Long, totalItems As Long, doneBytes As Long, totalBytes As Long) As String
        If totalItems > 0L Then
            Return Localization.TF("Файлов: {0} из {1} ({2} из {3})",
                                   ScheduledText.FormatCount(doneItems),
                                   ScheduledText.FormatCount(totalItems),
                                   SizeText(doneBytes),
                                   SizeText(totalBytes))
        End If
        Return Localization.TF("Обработано файлов: {0} ({1})", ScheduledText.FormatCount(doneItems), SizeText(doneBytes))
    End Function

    Friend Function FailureMessage(code As BackupRestoreFailureCode, targetFolder As String, archiveName As String) As String
        Dim targetShown As String = Localization.LtrValue(If(targetFolder, "").Trim())
        Dim archiveShown As String = Localization.LtrValue(If(archiveName, "").Trim())
        Select Case code
            Case BackupRestoreFailureCode.FileDoMissing
                Return Localization.T("Для этой операции требуется FileDO. Установите компонент FileDO.")
            Case BackupRestoreFailureCode.CopyNotSelected
                Return Localization.T("Выберите резервную копию для восстановления.")
            Case BackupRestoreFailureCode.ArchiveMissing
                Return Localization.TF("Выбранный файл резервной копии не найден: {0}.", archiveShown)
            Case BackupRestoreFailureCode.ArchiveUnreadable
                Return Localization.TF("Не удалось прочитать файл резервной копии: {0}. Проверьте права доступа.", archiveShown)
            Case BackupRestoreFailureCode.ArchiveDamaged
                Return Localization.TF("Файл резервной копии повреждён и не открывается: {0}. Существующие файлы не затронуты.", archiveShown)
            Case BackupRestoreFailureCode.TargetMissing
                Return Localization.T("Укажите новую или пустую папку для восстановления.")
            Case BackupRestoreFailureCode.TargetNotLocal
                Return Localization.T("Папка для восстановления должна быть полным локальным путём на диске этого компьютера.")
            Case BackupRestoreFailureCode.TargetProtected
                Return Localization.TF("Системные и программные папки нельзя использовать для восстановления: {0}.", targetShown)
            Case BackupRestoreFailureCode.TargetInsideSource
                Return Localization.TF("Выберите другую пустую папку: нельзя восстанавливать в текущую рабочую папку или рядом с ней внутри неё ({0}).", targetShown)
            Case BackupRestoreFailureCode.TargetIsFile
                Return Localization.TF("По указанному пути уже находится файл, а не папка: {0}. Существующие файлы не затронуты.", targetShown)
            Case BackupRestoreFailureCode.TargetNotEmpty
                Return Localization.TF("Выбранная папка уже содержит файлы: {0}. Выберите новую или пустую папку; существующие файлы не затронуты.", targetShown)
            Case BackupRestoreFailureCode.TargetParentMissing
                Return Localization.TF("Родительская папка не существует: {0}. Создайте её или выберите другую папку.", targetShown)
            Case BackupRestoreFailureCode.TargetNoWriteAccess
                Return Localization.TF("Нет прав на запись в выбранную папку: {0}. Существующие файлы не затронуты.", targetShown)
            Case BackupRestoreFailureCode.DiskFull
                Return Localization.TF("На диске недостаточно свободного места для восстановления в {0}. Существующие файлы не затронуты.", targetShown)
            Case BackupRestoreFailureCode.FileDoStartFailed
                Return Localization.T("Не удалось запустить FileDO для восстановления копии. Существующие файлы не затронуты.")
            Case BackupRestoreFailureCode.RestoreRefused
                Return Localization.TF("Восстановление остановлено до записи, чтобы не перезаписать существующие файлы в {0}.", targetShown)
            Case BackupRestoreFailureCode.RestoreFailed
                Return Localization.TF("Не удалось завершить восстановление копии {0}. Исходная папка и резервная копия не изменены.", archiveShown)
            Case BackupRestoreFailureCode.RestoreNotProven
                Return Localization.TF("FileDO не подтвердил успешное завершение восстановления {0}. Проверьте содержимое папки назначения.", archiveShown)
            Case BackupRestoreFailureCode.Cancelled
                Return Localization.T("Восстановление прервано. Резервная копия и исходная папка не изменены.")
            Case BackupRestoreFailureCode.ContainerCredentialOrTamper
                Return Localization.TF("Не удалось открыть защищённую резервную копию {0}: пароль может быть неверным, файл может не быть контейнером, либо его изменили. Существующие файлы не затронуты.", archiveShown)
            Case BackupRestoreFailureCode.ContainerUnsupported
                Return Localization.TF("Формат защищённой резервной копии {0} не поддерживается этой версией FileDO. Существующие файлы не затронуты.", archiveShown)
            Case Else
                Return Localization.T("Не удалось восстановить резервную копию.")
        End Select
    End Function

End Module
