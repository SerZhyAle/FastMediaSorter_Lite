Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Globalization
Imports System.Text.Json
Imports System.Text.Json.Serialization

' The on-disk shape of one scheduled operation (ticket 222, section 4: "one JSON file per operation").
'
' A DTO of strings and numbers, not the model itself: the file outlives the build that wrote it, so
' an enum travels as its NAME ("move"), never its number; a name this build does not know is read as a
' halted definition (<see cref="ScheduledHalt.InvalidDefinition"/>) rather than as a crash or, worse, as
' some other action. Times are wall-clock ISO text without an offset. NO SECRET is ever written here: a
' resource is referenced by its registry id and its credential stays in the DPAPI store.
Friend NotInheritable Class ScheduledOperationDto
    Public Property Version As Integer = 1
    Public Property Id As String = ""
    Public Property Name As String = ""
    Public Property Enabled As Boolean = True
    Public Property Action As String = "copy"
    Public Property Source As ScheduledLocationDto = New ScheduledLocationDto()
    Public Property Destination As ScheduledLocationDto = New ScheduledLocationDto()
    Public Property Conditions As ScheduledConditionsDto = New ScheduledConditionsDto()
    Public Property StartDate As String = ""
    Public Property AnchorMinutes As Integer
    Public Property IntervalMinutes As Integer = ScheduleMath.DefaultIntervalMinutes
    Public Property Conflict As String = "skip"
    Public Property DeleteOriginalsAfterVerify As Boolean
    ''' <summary>Fill free space only (L0299); absent on every other action, and ignored by a build that predates it.</summary>
    <JsonIgnore(Condition:=JsonIgnoreCondition.WhenWritingNull)>
    Public Property ChunkSizeMb As Integer?
    ''' <summary>Backup only (L0298, L0346); absent on every other action. The password of a sealed backup is never here.</summary>
    <JsonIgnore(Condition:=JsonIgnoreCondition.WhenWritingNull)>
    Public Property BackupRetention As String
    <JsonIgnore(Condition:=JsonIgnoreCondition.WhenWritingNull)>
    Public Property BackupKeepCount As Integer?
    <JsonIgnore(Condition:=JsonIgnoreCondition.WhenWritingNull)>
    Public Property BackupKeepDays As Integer?
    <JsonIgnore(Condition:=JsonIgnoreCondition.WhenWritingNull)>
    Public Property BackupKeepMonthly As Boolean?
    <JsonIgnore(Condition:=JsonIgnoreCondition.WhenWritingNull)>
    Public Property BackupSkipLinks As Boolean?
    <JsonIgnore(Condition:=JsonIgnoreCondition.WhenWritingNull)>
    Public Property BackupSealed As Boolean?
    <JsonIgnore(Condition:=JsonIgnoreCondition.WhenWritingNull)>
    Public Property BackupExcludeDirs As String
    <JsonIgnore(Condition:=JsonIgnoreCondition.WhenWritingNull)>
    Public Property BackupExcludeFiles As String
    ''' <summary>The FileDO backup set of a `backup_set` / `backup_set_dated` action (SCHEDULED-OPERATIONS 0.5).</summary>
    <JsonIgnore(Condition:=JsonIgnoreCondition.WhenWritingNull)>
    Public Property BackupSetName As String
    <JsonIgnore(Condition:=JsonIgnoreCondition.WhenWritingNull)>
    Public Property RetryMissedRunsAtStart As Boolean?
    Public Property ShowBalloonOnError As Boolean
    Public Property Halt As String = "none"
    Public Property HaltDetail As String = ""
    Public Property CreatedAt As String = ""
    ''' <summary>The editor saves of the definition (SCHEDULED-OPERATIONS rule 9); absent reads as 0.</summary>
    Public Property Revision As Integer
    Public Property Record As ScheduledRecordDto = New ScheduledRecordDto()
End Class

Friend NotInheritable Class ScheduledLocationDto
    Public Property Kind As String = "path"
    Public Property Path As String = ""
    Public Property ResourceId As String = ""
    Public Property ResourceName As String = ""
    Public Property Recursive As Boolean = True
    Public Property DriveResourceId As String = ""
    Public Property DriveDeviceName As String = ""
End Class

Friend NotInheritable Class ScheduledConditionsDto
    Public Property Types As String = "all"
    Public Property Time As String = "all"
    Public Property NameMask As String = ""
    Public Property ExcludeMask As String = ""
    <JsonIgnore(Condition:=JsonIgnoreCondition.WhenWritingNull)>
    Public Property MinAgeHours As Long?
    <JsonIgnore(Condition:=JsonIgnoreCondition.WhenWritingNull)>
    Public Property MaxAgeHours As Long?
    <JsonIgnore(Condition:=JsonIgnoreCondition.WhenWritingNull)>
    Public Property MinSizeBytes As Long?
    <JsonIgnore(Condition:=JsonIgnoreCondition.WhenWritingNull)>
    Public Property MaxSizeBytes As Long?
    Public Property IncludeHidden As Boolean
End Class

Friend NotInheritable Class ScheduledRecordDto
    Public Property LastRunAt As String = ""
    Public Property LastSuccessAt As String = ""
    Public Property LastOutcome As String = "none"
    Public Property LastTrigger As String = "schedule"
    Public Property LastFileCount As Integer
    Public Property LastFailedCount As Integer
    Public Property LastError As String = ""
    Public Property NextRunAt As String = ""
    Public Property SkippedSinceSuccess As Boolean
    Public Property DriveMark As String = ""
End Class

Friend Module ScheduledJson

    Private ReadOnly Options As New JsonSerializerOptions With {
        .WriteIndented = True,
        .PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        .PropertyNameCaseInsensitive = True,
        .DefaultIgnoreCondition = JsonIgnoreCondition.Never}

    Private Const TimeFormat As String = "yyyy-MM-dd'T'HH:mm:ss"
    Private Const DateFormat As String = "yyyy-MM-dd"

    ' --- text <-> enum ---------------------------------------------------------------------------

    Friend Function ActionName(action As ScheduledAction) As String
        Select Case action
            Case ScheduledAction.Move : Return "move"
            Case ScheduledAction.Delete : Return "delete"
            Case ScheduledAction.Archive : Return "archive"
            Case ScheduledAction.FillFreeSpace : Return "fill_free_space"
            Case ScheduledAction.Backup : Return "backup"
            Case Else : Return "copy"
        End Select
    End Function

    ''' <summary>False for a name this build does not know - the caller halts the definition.</summary>
    Friend Function TryParseAction(text As String, ByRef action As ScheduledAction) As Boolean
        Select Case If(text, "").Trim().ToLowerInvariant()
            Case "copy" : action = ScheduledAction.Copy : Return True
            Case "move" : action = ScheduledAction.Move : Return True
            Case "delete" : action = ScheduledAction.Delete : Return True
            Case "archive" : action = ScheduledAction.Archive : Return True
            Case "fill_free_space", "fill" : action = ScheduledAction.FillFreeSpace : Return True
            Case "backup", "backup_dated", "backup_set", "backup_set_dated" : action = ScheduledAction.Backup : Return True
        End Select
        action = ScheduledAction.Copy
        Return False
    End Function

    Private Function ConflictName(mode As ScheduledConflict) As String
        Select Case mode
            Case ScheduledConflict.Overwrite : Return "overwrite"
            Case ScheduledConflict.KeepBoth : Return "keepBoth"
            Case Else : Return "skip"
        End Select
    End Function

    ''' <summary>An unknown conflict mode reads as the safe default, "skip".</summary>
    Private Function ParseConflict(text As String) As ScheduledConflict
        Select Case If(text, "").Trim().ToLowerInvariant()
            Case "overwrite" : Return ScheduledConflict.Overwrite
            Case "keepboth" : Return ScheduledConflict.KeepBoth
            Case Else : Return ScheduledConflict.Skip
        End Select
    End Function

    Private Function TimeFilterName(filter As ScheduledTimeFilter) As String
        Select Case filter
            Case ScheduledTimeFilter.SinceLastRun : Return "sinceLastRun"
            Case ScheduledTimeFilter.LastHour : Return "lastHour"
            Case ScheduledTimeFilter.LastDay : Return "lastDay"
            Case Else : Return "all"
        End Select
    End Function

    Private Function ParseTimeFilter(text As String) As ScheduledTimeFilter
        Select Case If(text, "").Trim().ToLowerInvariant()
            Case "sincelastrun" : Return ScheduledTimeFilter.SinceLastRun
            Case "lasthour" : Return ScheduledTimeFilter.LastHour
            Case "lastday" : Return ScheduledTimeFilter.LastDay
            Case Else : Return ScheduledTimeFilter.All
        End Select
    End Function

    ''' <summary>"all", or a comma list of "images,audio,video,documents".</summary>
    Private Function TypesName(mask As ScheduledTypeMask) As String
        If (mask And ScheduledTypeMask.AllFiles) <> 0 Then Return "all"
        Dim parts As New List(Of String)()
        If (mask And ScheduledTypeMask.Images) <> 0 Then parts.Add("images")
        If (mask And ScheduledTypeMask.Audio) <> 0 Then parts.Add("audio")
        If (mask And ScheduledTypeMask.Video) <> 0 Then parts.Add("video")
        If (mask And ScheduledTypeMask.Documents) <> 0 Then parts.Add("documents")
        Return String.Join(",", parts)
    End Function

    ''' <summary>An empty or unreadable list reads as "none selected" - refused at the next save,
    ''' and never as "everything", which would widen what a destructive operation touches.</summary>
    Private Function ParseTypes(text As String) As ScheduledTypeMask
        Dim mask As ScheduledTypeMask = ScheduledTypeMask.None
        For Each part As String In If(text, "").Split(","c)
            Select Case part.Trim().ToLowerInvariant()
                Case "all" : Return ScheduledTypeMask.AllFiles
                Case "images" : mask = mask Or ScheduledTypeMask.Images
                Case "audio" : mask = mask Or ScheduledTypeMask.Audio
                Case "video" : mask = mask Or ScheduledTypeMask.Video
                Case "documents" : mask = mask Or ScheduledTypeMask.Documents
            End Select
        Next
        Return mask
    End Function

    Friend Function HaltText(halt As ScheduledHalt) As String
        Select Case halt
            Case ScheduledHalt.Wall : Return "wall"
            Case ScheduledHalt.ResourceRemoved : Return "resourceRemoved"
            Case ScheduledHalt.InvalidDefinition : Return "invalidDefinition"
            Case Else : Return "none"
        End Select
    End Function

    Private Function ParseHalt(text As String) As ScheduledHalt
        Select Case If(text, "").Trim().ToLowerInvariant()
            Case "wall" : Return ScheduledHalt.Wall
            Case "resourceremoved" : Return ScheduledHalt.ResourceRemoved
            Case "invaliddefinition" : Return ScheduledHalt.InvalidDefinition
            Case Else : Return ScheduledHalt.None
        End Select
    End Function

    Private Function OutcomeName(outcome As ScheduledRunOutcome) As String
        Select Case outcome
            Case ScheduledRunOutcome.Ok : Return "ok"
            Case ScheduledRunOutcome.Failed : Return "failed"
            Case ScheduledRunOutcome.Refused : Return "refused"
            Case ScheduledRunOutcome.Wall : Return "wall"
            Case ScheduledRunOutcome.Cancelled : Return "cancelled"
            Case ScheduledRunOutcome.Skipped : Return "skipped"
            Case Else : Return "none"
        End Select
    End Function

    Friend Function ParseOutcome(text As String) As ScheduledRunOutcome
        Select Case If(text, "").Trim().ToLowerInvariant()
            Case "ok" : Return ScheduledRunOutcome.Ok
            Case "failed" : Return ScheduledRunOutcome.Failed
            Case "refused" : Return ScheduledRunOutcome.Refused
            Case "wall" : Return ScheduledRunOutcome.Wall
            Case "cancelled" : Return ScheduledRunOutcome.Cancelled
            Case "skipped" : Return ScheduledRunOutcome.Skipped
            Case Else : Return ScheduledRunOutcome.None
        End Select
    End Function

    Friend Function OutcomeText(outcome As ScheduledRunOutcome) As String
        Return OutcomeName(outcome)
    End Function

    Friend Function TriggerName(trigger As ScheduledTrigger) As String
        Select Case trigger
            Case ScheduledTrigger.RunNow : Return "runNow"
            Case ScheduledTrigger.RunAll : Return "runAll"
            Case ScheduledTrigger.CatchUp : Return "catchUp"
            Case Else : Return "schedule"
        End Select
    End Function

    Friend Function ParseTrigger(text As String) As ScheduledTrigger
        Select Case If(text, "").Trim().ToLowerInvariant()
            Case "runnow" : Return ScheduledTrigger.RunNow
            Case "runall" : Return ScheduledTrigger.RunAll
            Case "catchup" : Return ScheduledTrigger.CatchUp
            Case Else : Return ScheduledTrigger.Schedule
        End Select
    End Function

    ' --- times ----------------------------------------------------------------------------------

    Friend Function FormatTime(value As DateTime?) As String
        If Not value.HasValue Then Return ""
        Return value.Value.ToString(TimeFormat, CultureInfo.InvariantCulture)
    End Function

    Friend Function ParseTime(text As String) As DateTime?
        Dim parsed As DateTime
        If DateTime.TryParseExact(If(text, ""), TimeFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, parsed) Then
            Return DateTime.SpecifyKind(parsed, DateTimeKind.Unspecified)
        End If
        Return Nothing
    End Function

    Private Function ParseDate(text As String, fallback As DateTime) As DateTime
        Dim parsed As DateTime
        If DateTime.TryParseExact(If(text, ""), DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, parsed) Then
            Return DateTime.SpecifyKind(parsed, DateTimeKind.Unspecified)
        End If
        Return fallback
    End Function

    ' --- model <-> DTO ---------------------------------------------------------------------------

    ''' <summary>The wire action of an operation. Dated retention and a backup set have their own names, so a build that
    ''' predates either holds the operation instead of running it wrongly (L0346, FMSWIN-1208).</summary>
    Friend Function WireAction(op As ScheduledOperation) As String
        Dim isDated As Boolean = op.Action = ScheduledAction.Backup AndAlso op.BackupRetention = BackupRetentionMode.Dated
        If op.IsBackupSet Then Return If(isDated, "backup_set_dated", "backup_set")
        Return If(isDated, "backup_dated", ActionName(op.Action))
    End Function

    Friend Function ToDto(op As ScheduledOperation) As ScheduledOperationDto
        Dim isBackup As Boolean = (op.Action = ScheduledAction.Backup)
        Dim isDated As Boolean = isBackup AndAlso op.BackupRetention = BackupRetentionMode.Dated
        ' `backup set run` takes no excludes (they belong to the set), so none is written for a set (0.5).
        Dim isFolderBackup As Boolean = isBackup AndAlso Not op.IsBackupSet
        Dim actionWire As String = WireAction(op)
        Return New ScheduledOperationDto With {
            .Id = op.Id, .Name = op.Name, .Enabled = op.Enabled, .Action = actionWire,
            .Source = LocationToDto(op.Source), .Destination = LocationToDto(op.Destination),
            .Conditions = New ScheduledConditionsDto With {
                .Types = TypesName(op.Conditions.TypeMask), .Time = TimeFilterName(op.Conditions.TimeFilter),
                .NameMask = op.Conditions.NameMask, .ExcludeMask = op.Conditions.ExcludeMask,
                .MinAgeHours = op.Conditions.MinAgeHours, .MaxAgeHours = op.Conditions.MaxAgeHours,
                .MinSizeBytes = op.Conditions.MinSizeBytes, .MaxSizeBytes = op.Conditions.MaxSizeBytes,
                .IncludeHidden = op.Conditions.IncludeHidden},
            .StartDate = op.StartDate.ToString(DateFormat, CultureInfo.InvariantCulture),
            .AnchorMinutes = op.AnchorMinutes, .IntervalMinutes = op.IntervalMinutes,
            .Conflict = ConflictName(op.Conflict), .DeleteOriginalsAfterVerify = op.DeleteOriginalsAfterVerify,
            .ChunkSizeMb = If(op.Action = ScheduledAction.FillFreeSpace, CType(op.ChunkSizeMb, Integer?), Nothing),
            .BackupRetention = If(isDated, "dated", Nothing),
            .BackupKeepCount = If(isBackup AndAlso Not isDated, CType(op.BackupKeepCount, Integer?), Nothing),
            .BackupKeepDays = If(isDated, CType(op.BackupKeepDays, Integer?), Nothing),
            .BackupKeepMonthly = If(isDated, CType(op.BackupKeepMonthly, Boolean?), Nothing),
            .BackupSkipLinks = If(isBackup AndAlso op.BackupSkipLinks, CType(True, Boolean?), Nothing),
            .BackupSealed = If(isBackup, CType(op.BackupSealed, Boolean?), Nothing),
            .BackupExcludeDirs = If(isFolderBackup AndAlso Not String.IsNullOrWhiteSpace(op.BackupExcludeDirs), ScheduledValidation.NormalizeBackupExcludes(op.BackupExcludeDirs), Nothing),
            .BackupExcludeFiles = If(isFolderBackup AndAlso Not String.IsNullOrWhiteSpace(op.BackupExcludeFiles), ScheduledValidation.NormalizeBackupExcludes(op.BackupExcludeFiles), Nothing),
            .BackupSetName = If(op.IsBackupSet AndAlso Not String.IsNullOrWhiteSpace(op.BackupSetName), op.BackupSetName, Nothing),
            .RetryMissedRunsAtStart = If(op.HasExplicitRetryMissedRuns, CType(op.RetryMissedRunsAtStart, Boolean?), Nothing),
            .ShowBalloonOnError = op.ShowBalloonOnError,
            .Halt = HaltText(op.Halt), .HaltDetail = op.HaltDetail,
            .CreatedAt = FormatTime(op.CreatedAt), .Revision = op.Revision, .Record = RecordToDto(op.Record)}
    End Function

    Friend Function LocationToDto(location As ScheduledLocation) As ScheduledLocationDto
        Dim kindName As String = "path"
        If location.Kind = ScheduledLocationKind.Resource Then
            kindName = "resource"
        ElseIf location.Kind = ScheduledLocationKind.Drive Then
            kindName = "drive"
        End If
        Return New ScheduledLocationDto With {
            .Kind = kindName,
            .Path = location.Path, .ResourceId = location.ResourceId, .ResourceName = location.ResourceName,
            .Recursive = location.Recursive, .DriveResourceId = location.DriveResourceId, .DriveDeviceName = location.DriveDeviceName}
    End Function

    Friend Function RecordToDto(record As ScheduledRunRecord) As ScheduledRecordDto
        Return New ScheduledRecordDto With {
            .LastRunAt = FormatTime(record.LastRunAt), .LastSuccessAt = FormatTime(record.LastSuccessAt),
            .LastOutcome = OutcomeName(record.LastOutcome), .LastTrigger = TriggerName(record.LastTrigger),
            .LastFileCount = record.LastFileCount, .LastFailedCount = record.LastFailedCount,
            .LastError = record.LastError, .NextRunAt = FormatTime(record.NextRunAt),
            .SkippedSinceSuccess = record.SkippedSinceSuccess, .DriveMark = record.DriveMark}
    End Function

    Friend Function FromDto(dto As ScheduledOperationDto) As ScheduledOperation
        Dim op As New ScheduledOperation()
        op.Id = If(dto.Id, "")
        op.Name = If(dto.Name, "")
        op.Enabled = dto.Enabled
        op.SchemaVersion = dto.Version
        op.Revision = Math.Max(0, dto.Revision)
        Dim action As ScheduledAction
        If op.IsHeld Then
            ' SCHEDULED-OPERATIONS rule 7: a newer schema is held - listed, never armed, run, edited or written.
            op.Halt = ScheduledHalt.InvalidDefinition
            op.HaltDetail = ScheduledStoreFiles.NewerVersionCode
        ElseIf Not TryParseAction(dto.Action, action) Then
            op.Halt = ScheduledHalt.InvalidDefinition
            op.HaltDetail = "unknown action: " & If(dto.Action, "")
        End If
        op.Action = action
        op.Source = LocationFromDto(dto.Source)
        op.Destination = LocationFromDto(dto.Destination)
        Dim c As ScheduledConditionsDto = If(dto.Conditions, New ScheduledConditionsDto())
        op.Conditions = New ScheduledConditions With {
            .TypeMask = ParseTypes(c.Types), .TimeFilter = ParseTimeFilter(c.Time),
            .NameMask = If(c.NameMask, ""), .ExcludeMask = If(c.ExcludeMask, ""),
            .MinAgeHours = c.MinAgeHours, .MaxAgeHours = c.MaxAgeHours,
            .MinSizeBytes = c.MinSizeBytes, .MaxSizeBytes = c.MaxSizeBytes, .IncludeHidden = c.IncludeHidden}
        op.CreatedAt = If(ParseTime(dto.CreatedAt), DateTime.Now)
        op.StartDate = ParseDate(dto.StartDate, op.CreatedAt.Date)
        op.AnchorMinutes = ScheduleMath.NormalizeAnchor(dto.AnchorMinutes)
        op.IntervalMinutes = ScheduleMath.NormalizeInterval(dto.IntervalMinutes)
        op.Conflict = ParseConflict(dto.Conflict)
        op.DeleteOriginalsAfterVerify = dto.DeleteOriginalsAfterVerify AndAlso action = ScheduledAction.Archive
        op.ChunkSizeMb = ScheduledValidation.NormalizeChunkSize(dto.ChunkSizeMb.GetValueOrDefault(ScheduledOperation.DefaultChunkSizeMb))
        If action = ScheduledAction.Backup Then
            op.BackupKeepCount = ScheduledValidation.NormalizeKeepCount(dto.BackupKeepCount.GetValueOrDefault(ScheduledOperation.DefaultBackupKeepCount))
            op.BackupKeepDays = ScheduledValidation.NormalizeKeepCount(dto.BackupKeepDays.GetValueOrDefault(ScheduledOperation.DefaultBackupKeepDays))
            Dim retentionRaw As String = If(dto.BackupRetention, "").Trim().ToLowerInvariant()
            If retentionRaw.Length > 0 AndAlso retentionRaw <> "generations" AndAlso retentionRaw <> "dated" Then
                op.Halt = ScheduledHalt.InvalidDefinition
                op.HaltDetail = "unknown backup retention: " & dto.BackupRetention
            End If
            Dim actionRaw As String = If(dto.Action, "").Trim().ToLowerInvariant()
            Dim isDated As Boolean = actionRaw = "backup_dated" OrElse actionRaw = "backup_set_dated" OrElse retentionRaw = "dated"
            If actionRaw = "backup_set" OrElse actionRaw = "backup_set_dated" Then
                op.BackupSource = BackupSourceKind.BackupSet
                op.BackupSetName = If(dto.BackupSetName, "").Trim()
            End If
            op.BackupRetention = If(isDated, BackupRetentionMode.Dated, BackupRetentionMode.Generations)
            op.BackupKeepMonthly = isDated AndAlso dto.BackupKeepMonthly.GetValueOrDefault(False)
            op.BackupSkipLinks = dto.BackupSkipLinks.GetValueOrDefault(False)
            op.BackupSealed = dto.BackupSealed.GetValueOrDefault(False)
            op.BackupExcludeDirs = ScheduledValidation.NormalizeBackupExcludes(dto.BackupExcludeDirs)
            op.BackupExcludeFiles = ScheduledValidation.NormalizeBackupExcludes(dto.BackupExcludeFiles)
        End If
        If dto.RetryMissedRunsAtStart.HasValue Then
            op.RetryMissedRunsAtStart = dto.RetryMissedRunsAtStart.Value
        End If
        op.ShowBalloonOnError = dto.ShowBalloonOnError
        If op.Halt = ScheduledHalt.None Then
            op.Halt = ParseHalt(dto.Halt)
            op.HaltDetail = If(dto.HaltDetail, "")
        End If
        op.Record = RecordFromDto(dto.Record)
        Return op
    End Function

    Friend Function LocationFromDto(dto As ScheduledLocationDto) As ScheduledLocation
        If dto Is Nothing Then Return New ScheduledLocation()
        Dim kind As ScheduledLocationKind = ScheduledLocationKind.Path
        If String.Equals(dto.Kind, "resource", StringComparison.OrdinalIgnoreCase) Then
            kind = ScheduledLocationKind.Resource
        ElseIf String.Equals(dto.Kind, "drive", StringComparison.OrdinalIgnoreCase) Then
            kind = ScheduledLocationKind.Drive
        End If
        Return New ScheduledLocation With {
            .Kind = kind,
            .Path = If(dto.Path, ""), .ResourceId = If(dto.ResourceId, ""), .ResourceName = If(dto.ResourceName, ""),
            .Recursive = dto.Recursive, .DriveResourceId = If(dto.DriveResourceId, ""), .DriveDeviceName = If(dto.DriveDeviceName, "")}
    End Function

    Friend Function RecordFromDto(dto As ScheduledRecordDto) As ScheduledRunRecord
        If dto Is Nothing Then Return New ScheduledRunRecord()
        Return New ScheduledRunRecord With {
            .LastRunAt = ParseTime(dto.LastRunAt), .LastSuccessAt = ParseTime(dto.LastSuccessAt),
            .LastOutcome = ParseOutcome(dto.LastOutcome), .LastTrigger = ParseTrigger(dto.LastTrigger),
            .LastFileCount = Math.Max(0, dto.LastFileCount), .LastFailedCount = Math.Max(0, dto.LastFailedCount),
            .LastError = If(dto.LastError, ""), .NextRunAt = ParseTime(dto.NextRunAt),
            .SkippedSinceSuccess = dto.SkippedSinceSuccess, .DriveMark = If(dto.DriveMark, "")}
    End Function

    ' --- text ------------------------------------------------------------------------------------

    Friend Function Serialize(op As ScheduledOperation) As String
        Return JsonSerializer.Serialize(ToDto(op), Options)
    End Function

    ''' <summary>Nothing when the text is not a readable operation; the store logs and skips it.</summary>
    Friend Function Deserialize(text As String) As ScheduledOperation
        Try
            Dim dto As ScheduledOperationDto = JsonSerializer.Deserialize(Of ScheduledOperationDto)(text, Options)
            If dto Is Nothing OrElse String.IsNullOrWhiteSpace(dto.Id) Then Return Nothing
            Return FromDto(dto)
        Catch ex As JsonException
            Return Nothing
        Catch ex As NotSupportedException
            Return Nothing
        End Try
    End Function

    Friend Function SerializeRecord(record As ScheduledRunRecord) As String
        Return JsonSerializer.Serialize(RecordToDto(record), Options)
    End Function

End Module
