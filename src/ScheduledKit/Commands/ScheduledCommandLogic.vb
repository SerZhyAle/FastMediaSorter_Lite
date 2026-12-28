Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Globalization
Imports System.IO
Imports System.Linq
Imports System.Text
Imports System.Threading.Tasks

''' <summary>The one implementation of the schedule verbs (FMSWIN-0964, was the Share Manager's ShareManagerScheduleCli,
''' tickets L0345 and FMSWIN-0858): resolution, matching, tokens, rows and messages. The Share Manager calls it over its
''' own engine, another host through <see cref="ScheduledKitSession"/>.</summary>
Friend Module ScheduledCommandLogic

    Friend Const DefaultHistoryLast As Integer = 50
    Friend Const MaxOperationNameLength As Integer = 120

    ' --- tokens and rows ---------------------------------------------------------------------------------

    Friend Function ActionToken(action As ScheduledAction) As String
        Select Case action
            Case ScheduledAction.Copy : Return ScheduledCommandTokens.ActionCopy
            Case ScheduledAction.Move : Return ScheduledCommandTokens.ActionMove
            Case ScheduledAction.Delete : Return ScheduledCommandTokens.ActionDelete
            Case ScheduledAction.Archive : Return ScheduledCommandTokens.ActionArchive
            Case ScheduledAction.FillFreeSpace : Return ScheduledCommandTokens.ActionFillFreeSpace
            Case ScheduledAction.Backup : Return ScheduledCommandTokens.ActionBackup
            Case Else : Return ScheduledCommandTokens.ActionUnknown
        End Select
    End Function

    Friend Function ResultToken(outcome As ScheduledRunOutcome) As String
        Select Case outcome
            Case ScheduledRunOutcome.None : Return ScheduledCommandTokens.ResultNone
            Case ScheduledRunOutcome.Ok : Return ScheduledCommandTokens.ResultOk
            Case ScheduledRunOutcome.Failed : Return ScheduledCommandTokens.ResultFailed
            Case ScheduledRunOutcome.Refused : Return ScheduledCommandTokens.ResultRefused
            Case ScheduledRunOutcome.Wall : Return ScheduledCommandTokens.ResultWall
            Case ScheduledRunOutcome.Cancelled : Return ScheduledCommandTokens.ResultCancelled
            Case ScheduledRunOutcome.Skipped : Return ScheduledCommandTokens.ResultSkipped
            Case Else : Return ScheduledCommandTokens.ResultUnknown
        End Select
    End Function

    Private Function IsoText(wallClock As DateTime, zone As TimeZoneInfo) As String
        Dim stamp As DateTime = DateTime.SpecifyKind(wallClock, DateTimeKind.Unspecified)
        Return New DateTimeOffset(stamp, zone.GetUtcOffset(stamp)).ToString("yyyy-MM-dd'T'HH:mm:sszzz", CultureInfo.InvariantCulture)
    End Function

    ''' <summary>The next run as ISO 8601 with the zone's offset, or Nothing while the scheduler does not arm the operation (it
    ''' is off, or parked until someone edits it). Computed by the one next-slot function the arming and the editor use, from the
    ''' clock - never read from the record, which is only as fresh as the last time a manager ran.</summary>
    Friend Function NextRunText(op As ScheduledOperation, now As DateTime, zone As TimeZoneInfo) As String
        If op Is Nothing OrElse Not op.IsArmable Then Return Nothing
        Dim tz As TimeZoneInfo = If(zone, TimeZoneInfo.Local)
        Return IsoText(ScheduleMath.NextSlot(op, now, tz), tz)
    End Function

    Friend Function RetentionToken(op As ScheduledOperation) As String
        If op Is Nothing OrElse op.BackupRetention <> BackupRetentionMode.Dated Then
            Return ScheduledCommandTokens.RetentionGenerations
        End If
        Return If(op.BackupKeepMonthly, ScheduledCommandTokens.RetentionKeepDaysMonthly, ScheduledCommandTokens.RetentionKeepDays)
    End Function

    ''' <summary>One row per operation. No file name, credential or error text of the record is read.</summary>
    Friend Function ListRows(operations As IEnumerable(Of ScheduledOperation), now As DateTime,
                             zone As TimeZoneInfo) As List(Of ScheduledOperationRow)
        Dim rows As New List(Of ScheduledOperationRow)()
        If operations Is Nothing Then Return rows
        For Each op As ScheduledOperation In operations
            If op Is Nothing Then Continue For
            Dim row As New ScheduledOperationRow With {
                .Id = If(op.Id, ""),
                .Name = If(op.Name, "").Trim(),
                .Action = ActionToken(op.Action),
                .Source = If(op.Source IsNot Nothing, If(op.DescribeSource(), ""), ""),
                .Destination = If(op.NeedsDestination AndAlso op.Destination IsNot Nothing, If(op.Destination.Describe(), ""), ""),
                .Enabled = op.Enabled,
                .StartTime = ScheduledText.TimeOfDay(op.AnchorMinutes),
                .IntervalMinutes = CLng(ScheduleMath.NormalizeInterval(op.IntervalMinutes)),
                .NextRun = NextRunText(op, now, zone),
                .LastResult = ResultToken(If(op.Record Is Nothing, ScheduledRunOutcome.None, op.Record.LastOutcome))}
            If op.Action = ScheduledAction.Backup Then
                row.Retention = RetentionToken(op)
                If op.BackupRetention = BackupRetentionMode.Dated Then
                    row.KeepDays = CLng(op.BackupKeepDays)
                Else
                    row.Keep = CLng(op.BackupKeepCount)
                End If
                row.KeepMonthly = op.BackupKeepMonthly
                row.SkipLinks = op.BackupSkipLinks
                row.ExcludeDirs = If(String.IsNullOrEmpty(op.BackupExcludeDirs), Nothing, op.BackupExcludeDirs)
                row.ExcludeFiles = If(String.IsNullOrEmpty(op.BackupExcludeFiles), Nothing, op.BackupExcludeFiles)
            End If
            rows.Add(row)
        Next
        Return rows
    End Function

    ''' <summary>Reads the operation files and answers: no engine, no timer, nothing run.</summary>
    Friend Function List(store As ScheduledStore, now As DateTime, zone As TimeZoneInfo) As ScheduledListAnswer
        Try
            Dim operations As List(Of ScheduledOperation) = store.LoadAll()
            Return New ScheduledListAnswer With {
                .Operations = ListRows(operations, now, zone),
                .Message = Localization.TF("Запланированных операций: {0}.", operations.Count)}
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            AppFileLogger.LogException("Scheduled commands: reading the scheduled operations", ex)
            Return New ScheduledListAnswer With {.Reason = ScheduledCommandTokens.ReasonError}
        End Try
    End Function

    ' --- history -----------------------------------------------------------------------------------------

    Friend Function HistoryRows(entries As IEnumerable(Of JournalEntry), zone As TimeZoneInfo) As List(Of ScheduledHistoryRow)
        Dim tz As TimeZoneInfo = If(zone, TimeZoneInfo.Local)
        Dim rows As New List(Of ScheduledHistoryRow)()
        If entries Is Nothing Then Return rows
        For Each entry As JournalEntry In entries
            If entry Is Nothing Then Continue For
            Dim isDated As Boolean = False
            Dim gen, retired, retiredCount, keptCount, keepDays, monthlyKept, skippedLinks As Long?
            BackupCommandLine.TryParseVerdict(entry.Verdict, isDated, gen, retired, retiredCount, keptCount, keepDays, monthlyKept, skippedLinks)
            rows.Add(New ScheduledHistoryRow With {
                .Time = IsoText(entry.Timestamp, tz),
                .OperationId = If(entry.OperationId, ""),
                .Operation = If(entry.OperationName, ""),
                .Kind = If(entry.Kind, ""),
                .Trigger = If(entry.Trigger, ""),
                .Outcome = If(entry.Code, ""),
                .Files = entry.Count,
                .Failed = entry.Failed,
                .Bytes = entry.Bytes,
                .DurationMs = entry.DurationMs,
                .Generation = gen,
                .RetiredGeneration = retired,
                .RetiredCount = retiredCount,
                .KeptCount = keptCount,
                .KeepDays = keepDays,
                .MonthlyKept = monthlyKept,
                .SkippedLinks = skippedLinks,
                .Detail = If(entry.Detail, ""),
                .LeftOut = entry.LeftOut})
        Next
        Return rows
    End Function

    Private Function Number(value As Long?) As String
        Return If(value.HasValue, value.Value.ToString(CultureInfo.InvariantCulture), "-")
    End Function

    Friend Function FormatHistory(rows As IReadOnlyList(Of ScheduledHistoryRow)) As String
        If rows Is Nothing OrElse rows.Count = 0 Then Return Localization.T("Журнал операций по расписанию пуст.")
        Dim sb As New StringBuilder()
        For Each row As ScheduledHistoryRow In rows
            If sb.Length > 0 Then sb.Append(Environment.NewLine)
            sb.Append(row.Time).Append(" | ").Append(row.Operation).Append(" | ")
            sb.Append(If(String.IsNullOrEmpty(row.Trigger), "-", row.Trigger)).Append(" | ")
            sb.Append(row.Outcome).Append(" | ")
            sb.Append("files=").Append(row.Files.ToString(CultureInfo.InvariantCulture)).Append(" | ")
            sb.Append("bytes=").Append(row.Bytes.ToString(CultureInfo.InvariantCulture))
            If row.Generation.HasValue OrElse row.RetiredGeneration.HasValue Then
                sb.Append(" | gen=").Append(Number(row.Generation))
                If row.RetiredGeneration.HasValue Then sb.Append(" retired=").Append(Number(row.RetiredGeneration))
            End If
            If row.KeepDays.HasValue OrElse row.KeptCount.HasValue OrElse row.RetiredCount.HasValue Then
                sb.Append(" | keepDays=").Append(Number(row.KeepDays))
                If row.KeptCount.HasValue Then sb.Append(" kept=").Append(Number(row.KeptCount))
                If row.RetiredCount.HasValue Then sb.Append(" retired=").Append(Number(row.RetiredCount))
                If row.MonthlyKept.HasValue Then sb.Append(" monthly=").Append(Number(row.MonthlyKept))
            End If
            If row.SkippedLinks.HasValue Then sb.Append(" | skippedLinks=").Append(Number(row.SkippedLinks))
            If Not String.IsNullOrEmpty(row.Detail) Then sb.Append(" | ").Append(row.Detail)
            For Each item As String In row.LeftOut
                sb.Append(Environment.NewLine).Append("  left-out | ").Append(item)
            Next
        Next
        Return sb.ToString()
    End Function

    Friend Function History(journal As ScheduledJournal, store As ScheduledStore, operationFilter As String, last As Integer,
                            zone As TimeZoneInfo) As ScheduledHistoryAnswer
        If last < 1 OrElse last > ScheduledJournal.HistoryKeepLines Then
            Return New ScheduledHistoryAnswer With {.Reason = ScheduledCommandTokens.ReasonBadArgument, .BadToken = "--last"}
        End If

        Dim opFilter As String = If(operationFilter, "").Trim()
        Dim matchedOpId As String = Nothing
        If opFilter.Length > 0 AndAlso store IsNot Nothing Then
            Dim resolved As ScheduledOperation = Nothing
            Dim ambiguous As Boolean = False
            If ResolveOperation(store.LoadAll(), opFilter, resolved, ambiguous) Then
                matchedOpId = resolved.Id
            ElseIf ambiguous Then
                Return New ScheduledHistoryAnswer With {.Reason = ScheduledCommandTokens.ReasonBadArgument,
                                                        .Message = AmbiguousText(opFilter)}
            End If
        End If

        Try
            Dim filtered As IEnumerable(Of JournalEntry) = journal.ReadRecent(ScheduledJournal.HistoryKeepLines)
            If opFilter.Length > 0 Then
                If matchedOpId IsNot Nothing Then
                    filtered = filtered.Where(Function(e) String.Equals(e.OperationId, matchedOpId, StringComparison.OrdinalIgnoreCase))
                Else
                    filtered = filtered.Where(Function(e) String.Equals(e.OperationId, opFilter, StringComparison.OrdinalIgnoreCase) OrElse
                                                          String.Equals(e.OperationName, opFilter, StringComparison.OrdinalIgnoreCase))
                End If
            End If
            Dim rows As List(Of ScheduledHistoryRow) = HistoryRows(filtered.Take(last).ToList(), zone)
            Return New ScheduledHistoryAnswer With {.Entries = rows, .Message = FormatHistory(rows)}
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            AppFileLogger.LogException("Scheduled commands: reading the scheduled operations journal", ex)
            Return New ScheduledHistoryAnswer With {.Reason = ScheduledCommandTokens.ReasonError}
        End Try
    End Function

    ' --- resolution and matching -------------------------------------------------------------------------

    ''' <summary>Resolves an operation by exact id (case-insensitive), then by trimmed Name, then by DisplayName.
    ''' Sets <paramref name="ambiguous"/> when more than one operation matches the name.</summary>
    Friend Function ResolveOperation(operations As IEnumerable(Of ScheduledOperation), target As String,
                                     ByRef resolved As ScheduledOperation, ByRef ambiguous As Boolean) As Boolean
        resolved = Nothing
        ambiguous = False
        Dim key As String = If(target, "").Trim()
        If key.Length = 0 OrElse operations Is Nothing Then Return False

        Dim list As New List(Of ScheduledOperation)()
        For Each op As ScheduledOperation In operations
            If op Is Nothing Then Continue For
            If String.Equals(op.Id, key, StringComparison.OrdinalIgnoreCase) Then
                resolved = op
                Return True
            End If
            list.Add(op)
        Next

        Dim byName As List(Of ScheduledOperation) = list.Where(
            Function(o) Not String.IsNullOrWhiteSpace(o.Name) AndAlso
                        String.Equals(o.Name.Trim(), key, StringComparison.OrdinalIgnoreCase)).ToList()
        If byName.Count = 1 Then
            resolved = byName(0)
            Return True
        End If
        If byName.Count > 1 Then
            ambiguous = True
            Return False
        End If

        Dim byDisplay As List(Of ScheduledOperation) = list.Where(
            Function(o) String.Equals(o.DisplayName(), key, StringComparison.OrdinalIgnoreCase)).ToList()
        If byDisplay.Count = 1 Then
            resolved = byDisplay(0)
            Return True
        End If
        If byDisplay.Count > 1 Then ambiguous = True
        Return False
    End Function

    ''' <summary>Finds an existing Backup operation matching action + normalized source + normalized destination (Q345-2).</summary>
    Friend Function FindMatchingBackup(operations As IEnumerable(Of ScheduledOperation), sourceFolder As String,
                                       destinationFolder As String) As ScheduledOperation
        If operations Is Nothing Then Return Nothing
        Dim src As String = FolderPaths.Clean(sourceFolder)
        Dim dst As String = FolderPaths.Clean(destinationFolder)
        For Each op As ScheduledOperation In operations
            If op Is Nothing OrElse op.Action <> ScheduledAction.Backup Then Continue For
            If op.Source.Kind <> ScheduledLocationKind.Path OrElse op.Destination.Kind <> ScheduledLocationKind.Path Then Continue For
            If String.Equals(FolderPaths.Clean(op.Source.Path), src, StringComparison.OrdinalIgnoreCase) AndAlso
               String.Equals(FolderPaths.Clean(op.Destination.Path), dst, StringComparison.OrdinalIgnoreCase) Then
                Return op
            End If
        Next
        Return Nothing
    End Function

    ' --- add and remove ----------------------------------------------------------------------------------

    ''' <summary>A full drive or UNC path without wildcards and no device path.</summary>
    Private Function IsFullFolderPath(folder As String) As Boolean
        Return Not String.IsNullOrWhiteSpace(folder) AndAlso Path.IsPathFullyQualified(folder) AndAlso
               folder.IndexOfAny({"*"c, "?"c}) < 0 AndAlso Not folder.StartsWith("\\.\", StringComparison.Ordinal)
    End Function

    Private Function CheckFolder(folder As String, isSource As Boolean) As ScheduledAddAnswer
        Dim prefix As String = If(isSource, "source", "destination")
        Dim detail As String
        Try
            If Not Directory.Exists(folder) Then
                detail = prefix & "-unreachable|" & folder
            Else
                Using enumerator As IEnumerator(Of String) = Directory.EnumerateFileSystemEntries(folder).GetEnumerator()
                    enumerator.MoveNext()
                End Using
                Return Nothing
            End If
        Catch ex As UnauthorizedAccessException
            detail = prefix & "-denied|" & folder
        Catch ex As Exception When TypeOf ex Is DirectoryNotFoundException OrElse TypeOf ex Is IOException OrElse
                                   TypeOf ex Is NotSupportedException OrElse TypeOf ex Is ArgumentException
            detail = prefix & "-unreachable|" & folder
        End Try
        Return New ScheduledAddAnswer With {.Reason = ScheduledCommandTokens.ReasonTargetMissing,
                                            .Message = ScheduledText.DescribeDetail(detail)}
    End Function

    Private Function BadValue(token As String) As ScheduledAddAnswer
        Return New ScheduledAddAnswer With {.Reason = ScheduledCommandTokens.ReasonBadArgument, .BadToken = token}
    End Function

    Private Function Refused(detail As String) As ScheduledAddAnswer
        Return New ScheduledAddAnswer With {.Reason = ScheduledCommandTokens.ReasonBadArgument,
                                            .Message = ScheduledText.DescribeDetail(detail)}
    End Function

    ''' <summary>Creates or updates a backup operation, matched by action, source and destination. The validation is the
    ''' editor's own; the engine writes the store by the rules of SCHEDULED-OPERATIONS.</summary>
    Friend Function AddBackup(engine As ScheduledEngine, request As ScheduledBackupRequest) As ScheduledAddAnswer
        If Not String.Equals(request.Action, ScheduledCommandTokens.ActionBackup, StringComparison.Ordinal) Then Return BadValue("--action")
        Dim sourceFolder As String = If(request.Source, "")
        If Not IsFullFolderPath(sourceFolder) Then Return BadValue("--source")
        Dim destinationFolder As String = If(request.Destination, "")
        If Not IsFullFolderPath(destinationFolder) Then Return BadValue("--destination")

        Dim anchorMinutes As Integer = 0
        If Not ScheduledRemoteText.ResolveDailyMinutes(request.Daily, anchorMinutes) Then Return BadValue("--daily")

        Dim hasKeep As Boolean = request.Keep.HasValue
        Dim hasKeepDays As Boolean = request.KeepDays.HasValue
        If hasKeep AndAlso hasKeepDays Then Return BadValue("--keep-days")
        Dim keepCount As Integer = request.Keep.GetValueOrDefault(ScheduledOperation.DefaultBackupKeepCount)
        If hasKeep AndAlso (keepCount < ScheduledOperation.MinBackupKeepCount OrElse keepCount > ScheduledOperation.MaxBackupKeepCount) Then
            Return BadValue("--keep")
        End If
        Dim keepDays As Integer = request.KeepDays.GetValueOrDefault(ScheduledOperation.DefaultBackupKeepDays)
        If hasKeepDays AndAlso (keepDays < ScheduledOperation.MinBackupKeepDays OrElse keepDays > ScheduledOperation.MaxBackupKeepDays) Then
            Return BadValue("--keep-days")
        End If
        Dim keepMonthly As Boolean = request.KeepMonthly
        If keepMonthly AndAlso Not hasKeepDays Then Return BadValue("--keep-monthly")
        Dim skipLinks As Boolean = request.SkipLinks.GetValueOrDefault()
        If request.ExcludeDirs IsNot Nothing Then
            Dim badDir As String = ScheduledValidation.FindInvalidBackupExclude(request.ExcludeDirs)
            If badDir.Length > 0 Then
                Dim text As String = ScheduledText.IssueText(New ScheduledIssue(ScheduledIssueCode.BackupExcludeInvalid, badDir))
                Return New ScheduledAddAnswer With {.Reason = ScheduledCommandTokens.ReasonBadArgument,
                                                    .Message = text, .Issues = New List(Of String) From {text}}
            End If
        End If
        If request.ExcludeFiles IsNot Nothing Then
            Dim badFile As String = ScheduledValidation.FindInvalidBackupExclude(request.ExcludeFiles)
            If badFile.Length > 0 Then
                Dim text As String = ScheduledText.IssueText(New ScheduledIssue(ScheduledIssueCode.BackupExcludeInvalid, badFile))
                Return New ScheduledAddAnswer With {.Reason = ScheduledCommandTokens.ReasonBadArgument,
                                                    .Message = text, .Issues = New List(Of String) From {text}}
            End If
        End If

        Dim sourceCheck As ScheduledAddAnswer = CheckFolder(sourceFolder, True)
        If sourceCheck IsNot Nothing Then Return sourceCheck
        Dim destinationCheck As ScheduledAddAnswer = CheckFolder(destinationFolder, False)
        If destinationCheck IsNot Nothing Then Return destinationCheck

        Dim existing As ScheduledOperation = FindMatchingBackup(
            engine.Snapshot().Select(Function(s) s.Operation), sourceFolder, destinationFolder)
        Dim created As Boolean = (existing Is Nothing)
        Dim effectiveDated As Boolean = If(hasKeepDays, True,
                                           If(hasKeep, False,
                                              If(existing IsNot Nothing, existing.BackupRetention = BackupRetentionMode.Dated, False)))
        Dim effectiveSkipLinks As Boolean = If(request.SkipLinks.HasValue, skipLinks,
                                               If(existing IsNot Nothing, existing.BackupSkipLinks, False))
        Dim effectiveExcludeDirs As String = If(request.ExcludeDirs IsNot Nothing,
                                                ScheduledValidation.NormalizeBackupExcludes(request.ExcludeDirs),
                                                If(existing IsNot Nothing, existing.BackupExcludeDirs, ""))
        Dim effectiveExcludeFiles As String = If(request.ExcludeFiles IsNot Nothing,
                                                 ScheduledValidation.NormalizeBackupExcludes(request.ExcludeFiles),
                                                 If(existing IsNot Nothing, existing.BackupExcludeFiles, ""))
        Dim hasExcludes As Boolean = effectiveExcludeDirs.Length > 0 OrElse effectiveExcludeFiles.Length > 0

        ' Match the editor / executor requirements for Backup: FileDO must be installed and support the selected options.
        Dim services As ScheduledServices = engine.EngineServices
        Dim resolution As BackupFileDoResolution = FileDoBackupProbe.ResolveForBackup(
            services, effectiveDated, effectiveSkipLinks, hasExcludes)
        If resolution.FailureCode.Length > 0 Then
            Return Refused(If(String.IsNullOrEmpty(resolution.FailureDetail), resolution.FailureCode, resolution.FailureDetail))
        End If

        Dim op As ScheduledOperation = If(existing IsNot Nothing, existing.Clone(), New ScheduledOperation With {.Action = ScheduledAction.Backup})
        op.Action = ScheduledAction.Backup
        op.Enabled = True
        op.Source = New ScheduledLocation With {.Kind = ScheduledLocationKind.Path, .Path = sourceFolder, .Recursive = True}
        op.Destination = New ScheduledLocation With {.Kind = ScheduledLocationKind.Path, .Path = destinationFolder}
        op.AnchorMinutes = anchorMinutes
        op.IntervalMinutes = ScheduleMath.MinutesPerDay
        op.RetryMissedRunsAtStart = True
        If hasKeepDays Then
            op.BackupRetention = BackupRetentionMode.Dated
            op.BackupKeepDays = keepDays
            op.BackupKeepMonthly = keepMonthly
        ElseIf hasKeep Then
            op.BackupRetention = BackupRetentionMode.Generations
            op.BackupKeepCount = keepCount
            op.BackupKeepMonthly = False
        ElseIf created Then
            op.BackupRetention = BackupRetentionMode.Generations
            op.BackupKeepCount = ScheduledOperation.DefaultBackupKeepCount
            op.BackupKeepMonthly = False
        End If
        If request.SkipLinks.HasValue Then
            op.BackupSkipLinks = skipLinks
        ElseIf created Then
            op.BackupSkipLinks = False
        End If
        op.BackupExcludeDirs = effectiveExcludeDirs
        op.BackupExcludeFiles = effectiveExcludeFiles
        If request.Name IsNot Nothing Then
            Dim trimmedName As String = request.Name.Trim()
            If trimmedName.Length > MaxOperationNameLength Then trimmedName = trimmedName.Substring(0, MaxOperationNameLength)
            op.Name = trimmedName
        End If

        Dim savedId As String = ""
        Dim issues As List(Of ScheduledIssue) = engine.Upsert(op, savedId)
        If issues.Count > 0 Then
            Dim texts As List(Of String) = issues.Select(Function(i) ScheduledText.IssueText(i)).ToList()
            Return New ScheduledAddAnswer With {.Reason = ScheduledCommandTokens.ReasonBadArgument,
                                                .Message = String.Join(" ", texts), .Issues = texts}
        End If

        Dim saved As ScheduledOperation = engine.TryGet(savedId)
        Dim now As DateTime = services.Clock.Invoke()
        Dim tz As TimeZoneInfo = If(services.TimeZone, Function() TimeZoneInfo.Local).Invoke()
        Return New ScheduledAddAnswer With {
            .Id = savedId,
            .Created = created,
            .NextRun = NextRunText(saved, now, tz),
            .Message = Localization.TF(If(created, "Операция по расписанию «{0}» создана.",
                                          "Операция по расписанию «{0}» обновлена."), saved.DisplayName())}
    End Function

    Private Function NotFoundText(target As String) As String
        Return Localization.TF("Операция по расписанию «{0}» не найдена.", target)
    End Function

    Private Function AmbiguousText(target As String) As String
        Return Localization.TF("Найдено несколько операций с именем «{0}». Укажите идентификатор.", target)
    End Function

    Friend Function Remove(engine As ScheduledEngine, target As String) As ScheduledRemoveAnswer
        Dim op As ScheduledOperation = Nothing
        Dim ambiguous As Boolean = False
        If Not ResolveOperation(engine.Snapshot().Select(Function(s) s.Operation), target, op, ambiguous) Then
            If ambiguous Then
                Return New ScheduledRemoveAnswer With {.Reason = ScheduledCommandTokens.ReasonBadArgument, .Message = AmbiguousText(target)}
            End If
            Return New ScheduledRemoveAnswer With {.Reason = ScheduledCommandTokens.ReasonTargetMissing, .Message = NotFoundText(target)}
        End If

        Dim display As String = op.DisplayName()
        engine.Delete(op.Id)
        Return New ScheduledRemoveAnswer With {.Id = op.Id,
                                               .Message = Localization.TF("Операция по расписанию «{0}» удалена.", display)}
    End Function

    ' --- run ---------------------------------------------------------------------------------------------

    Private Function RunRefused(reason As String, message As String, trigger As TriggerOutcome) As ScheduledRunAnswer
        Return New ScheduledRunAnswer With {.Reason = reason, .Message = message, .Trigger = trigger}
    End Function

    Private Function RunQueued(count As Integer, trigger As TriggerOutcome) As ScheduledRunAnswer
        Return New ScheduledRunAnswer With {
            .HasData = True, .Trigger = trigger, .QueuedCount = count, .Outcome = ScheduledCommandTokens.ResultQueued,
            .Message = Localization.TF("Поставлено в очередь операций: {0}.", count)}
    End Function

    Private Function CompletedText(succeeded As Integer, failed As Integer) As String
        Return Localization.TF("Выполнено операций: {0}; с ошибками: {1}.", succeeded, failed)
    End Function

    Private Function AlreadyRunningText(name As String) As String
        If String.IsNullOrEmpty(name) Then Return Localization.T("Операция уже выполняется или ждёт очереди.")
        Return Localization.TF("Операция «{0}» уже выполняется или ждёт очереди.", name)
    End Function

    Private Function StoreBusyText() As String
        Return ScheduledText.IssueText(New ScheduledIssue(ScheduledIssueCode.StoreBusy))
    End Function

    ''' <summary>Runs one operation or all enabled ones. With <paramref name="wait"/> the answer arrives when the runs have
    ''' ended; a run forwarded to another process's host is only accepted.</summary>
    Friend Async Function RunAsync(engine As ScheduledEngine, runAll As Boolean, wait As Boolean, target As String) As Task(Of ScheduledRunAnswer)
        If Not runAll AndAlso String.IsNullOrWhiteSpace(target) Then
            Return New ScheduledRunAnswer With {.Reason = ScheduledCommandTokens.ReasonBadArgument, .BadToken = "target"}
        End If

        If runAll Then
            Dim batchTask As Task(Of List(Of ScheduledRunResult)) = Nothing
            Dim queuedCount As Integer = 0
            Dim trigger As TriggerOutcome = engine.RunAllNowTracked(batchTask, queuedCount)
            Select Case trigger
                Case TriggerOutcome.StoreBusy
                    Return RunRefused(ScheduledCommandTokens.ReasonBusy, StoreBusyText(), trigger)
                Case TriggerOutcome.Paused
                    Return RunRefused(ScheduledCommandTokens.ReasonBusy, Localization.T("Расписание приостановлено: сначала возобновите его."), trigger)
                Case TriggerOutcome.NothingToRun
                    If engine.Snapshot().Any(Function(s) s.Operation IsNot Nothing AndAlso s.Operation.Enabled) Then
                        Return RunRefused(ScheduledCommandTokens.ReasonBusy, AlreadyRunningText(""), trigger)
                    End If
                    Return RunRefused(ScheduledCommandTokens.ReasonTargetMissing, Localization.T("Нет включённых операций."), trigger)
            End Select

            If Not wait OrElse trigger = TriggerOutcome.Requested Then Return RunQueued(queuedCount, trigger)

            Dim results As List(Of ScheduledRunResult) = Await batchTask.ConfigureAwait(False)
            Dim succeeded As Integer = results.Where(Function(r) r.Outcome = ScheduledRunOutcome.Ok).Count()
            Dim failed As Integer = results.Count - succeeded
            Dim firstFailure As ScheduledRunResult = results.FirstOrDefault(Function(r) r.Outcome <> ScheduledRunOutcome.Ok)
            Return New ScheduledRunAnswer With {
                .HasData = True, .Trigger = trigger, .QueuedCount = queuedCount, .Completed = True,
                .SucceededCount = succeeded, .FailedCount = failed,
                .Outcome = If(firstFailure Is Nothing, ScheduledCommandTokens.ResultOk, ResultToken(firstFailure.Outcome)),
                .Reason = If(firstFailure Is Nothing, "", ReasonForRunResult(firstFailure)),
                .Message = CompletedText(succeeded, failed)}
        End If

        Dim op As ScheduledOperation = Nothing
        Dim ambiguous As Boolean = False
        If Not ResolveOperation(engine.Snapshot().Select(Function(s) s.Operation), target, op, ambiguous) Then
            If ambiguous Then Return RunRefused(ScheduledCommandTokens.ReasonBadArgument, AmbiguousText(target), TriggerOutcome.NothingToRun)
            Return RunRefused(ScheduledCommandTokens.ReasonTargetMissing, NotFoundText(target), TriggerOutcome.NotFound)
        End If

        Dim runTask As Task(Of ScheduledRunResult) = Nothing
        Dim singleTrigger As TriggerOutcome = engine.RunNowTracked(op.Id, runTask)
        Select Case singleTrigger
            Case TriggerOutcome.NotFound
                Return RunRefused(ScheduledCommandTokens.ReasonTargetMissing, NotFoundText(target), singleTrigger)
            Case TriggerOutcome.AlreadyRunning
                Return RunRefused(ScheduledCommandTokens.ReasonBusy, AlreadyRunningText(op.DisplayName()), singleTrigger)
            Case TriggerOutcome.StoreBusy
                Return RunRefused(ScheduledCommandTokens.ReasonBusy, StoreBusyText(), singleTrigger)
            Case TriggerOutcome.NothingToRun
                Return RunRefused(ScheduledCommandTokens.ReasonBadArgument,
                                  ScheduledText.IssueText(New ScheduledIssue(ScheduledIssueCode.DefinitionUnreadable)), singleTrigger)
        End Select

        If Not wait OrElse singleTrigger = TriggerOutcome.Requested Then Return RunQueued(1, singleTrigger)

        Dim result As ScheduledRunResult = Await runTask.ConfigureAwait(False)
        Dim ok As Boolean = result IsNot Nothing AndAlso result.Outcome = ScheduledRunOutcome.Ok
        Dim answer As New ScheduledRunAnswer With {
            .HasData = True, .Trigger = singleTrigger, .QueuedCount = 1, .Completed = True,
            .SucceededCount = If(ok, 1, 0), .FailedCount = If(ok, 0, 1),
            .Outcome = If(result Is Nothing, ScheduledCommandTokens.ResultCancelled, ResultToken(result.Outcome)),
            .Message = CompletedText(If(ok, 1, 0), If(ok, 0, 1))}
        If result Is Nothing Then
            answer.Reason = ScheduledCommandTokens.ReasonCancelled
        ElseIf Not ok Then
            answer.Reason = ReasonForRunResult(result)
            Dim detailText As String = ScheduledText.DescribeDetail(If(result.Outcome = ScheduledRunOutcome.Failed, result.FirstError, result.Detail))
            If Not String.IsNullOrEmpty(detailText) Then answer.Message = detailText
        End If
        Return answer
    End Function

    Friend Function ReasonForRunResult(result As ScheduledRunResult) As String
        If result Is Nothing Then Return ScheduledCommandTokens.ReasonError
        Select Case result.Outcome
            Case ScheduledRunOutcome.Cancelled
                Return ScheduledCommandTokens.ReasonCancelled
            Case ScheduledRunOutcome.Skipped
                Return ScheduledCommandTokens.ReasonNetwork
            Case ScheduledRunOutcome.Wall
                Dim code As String = ""
                Dim arg As String = ""
                ScheduledText.SplitDetail(result.Detail, code, arg)
                Select Case code
                    Case "disk-full", "source-drive-full", "destination-drive-full"
                        Return ScheduledCommandTokens.ReasonNoSpace
                    Case "transport", "source-offline", "destination-offline", "source-drive-unavailable", "destination-drive-unavailable", "backup-remote-transport"
                        Return ScheduledCommandTokens.ReasonNetwork
                    Case "source-unreachable", "destination-unreachable", "resource-removed"
                        Return ScheduledCommandTokens.ReasonTargetMissing
                End Select
        End Select
        Return ScheduledCommandTokens.ReasonError
    End Function

End Module
