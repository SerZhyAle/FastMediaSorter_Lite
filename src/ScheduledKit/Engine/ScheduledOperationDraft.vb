Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

' Scheduled file operations (ticket FMSWIN-0403, slice 14-A2) - the flat editable values of one operation.
'
' Pure data and conversions: no WinForms, no registry, no file system. The old editor (Scheduled_Operation_Form) and the
' kit's page of the Share Manager both read a draft from their controls and write it back through ToOperation, so the
' mapping lives in one place. A row that is hidden for the action keeps its value in the draft (structure/sm-scheduled.md
' 5.2); ToOperation writes a field only for the action that uses it.

''' <summary>The flat editable values of one operation (structure/sm-scheduled.md 5.4-5.8); the row ids of D5 are
''' its member names in kebab case. Hidden rows keep their values (5.2 decision).</summary>
Friend NotInheritable Class ScheduledOperationDraft
    Friend Property Name As String = ""
    Friend Property Action As ScheduledAction = ScheduledAction.Copy
    Friend Property Source As ScheduledLocation = New ScheduledLocation()
    Friend Property SourceRecursive As Boolean = True
    Friend Property Destination As ScheduledLocation = New ScheduledLocation()
    Friend Property Conflict As ScheduledConflict = ScheduledConflict.Skip
    Friend Property DeleteOriginals As Boolean
    ''' <summary>One of <see cref="ScheduledOperation.ChunkSizesMb"/>.</summary>
    Friend Property ChunkSizeMb As Integer = ScheduledOperation.DefaultChunkSizeMb
    Friend Property Retention As BackupRetentionMode = BackupRetentionMode.Generations
    ''' <summary>1 .. 999; used while <see cref="Retention"/> is Generations.</summary>
    Friend Property KeepCount As Integer = ScheduledOperation.DefaultBackupKeepCount
    ''' <summary>1 .. 999; used while <see cref="Retention"/> is Dated.</summary>
    Friend Property KeepDays As Integer = ScheduledOperation.DefaultBackupKeepDays
    Friend Property KeepMonthly As Boolean
    Friend Property SkipLinks As Boolean
    Friend Property Sealed As Boolean
    Friend Property ExcludeDirs As String = ""
    Friend Property ExcludeFiles As String = ""
    ''' <summary>Backup only (FMSWIN-1208): a folder, or the FileDO backup set <see cref="BackupSetName"/>.</summary>
    Friend Property BackupSource As BackupSourceKind = BackupSourceKind.Folder
    Friend Property BackupSetName As String = ""
    Friend Property Types As ScheduledTypeMask = ScheduledTypeMask.AllFiles
    Friend Property TimeFilter As ScheduledTimeFilter = ScheduledTimeFilter.All
    Friend Property Masks As String = ""
    Friend Property ExcludeMasks As String = ""
    ''' <summary>Nothing = no bound. Hours (days x 24 + hours of the editor).</summary>
    Friend Property OlderThanHours As Integer?
    Friend Property YoungerThanHours As Integer?
    ''' <summary>Nothing = no bound. Whole megabytes (1024 x 1024 bytes).</summary>
    Friend Property LargerThanMb As Integer?
    Friend Property SmallerThanMb As Integer?
    Friend Property Hidden As Boolean
    ''' <summary>0 .. 1439.</summary>
    Friend Property AnchorMinutes As Integer
    ''' <summary><see cref="ScheduleMath.MinIntervalMinutes"/> .. <see cref="ScheduleMath.MaxIntervalMinutes"/>.</summary>
    Friend Property IntervalMinutes As Integer = ScheduleMath.DefaultIntervalMinutes
    Friend Property Enabled As Boolean = True
    Friend Property Retry As Boolean = True
    Friend Property Balloon As Boolean

    Private Const BytesPerMegabyte As Long = 1024L * 1024L

    Friend Shared Function FromOperation(op As ScheduledOperation) As ScheduledOperationDraft
        Dim c As ScheduledConditions = op.Conditions
        Dim chunk As Integer = op.ChunkSizeMb
        If Array.IndexOf(ScheduledOperation.ChunkSizesMb, chunk) < 0 Then chunk = ScheduledOperation.DefaultChunkSizeMb
        Return New ScheduledOperationDraft With {
            .Name = op.Name,
            .Action = op.Action,
            .Source = op.Source.Clone(),
            .SourceRecursive = op.Source.Recursive,
            .Destination = op.Destination.Clone(),
            .Conflict = op.Conflict,
            .DeleteOriginals = op.DeleteOriginalsAfterVerify,
            .ChunkSizeMb = chunk,
            .Retention = op.BackupRetention,
            .KeepCount = ScheduledValidation.NormalizeKeepCount(op.BackupKeepCount),
            .KeepDays = ScheduledValidation.NormalizeKeepCount(op.BackupKeepDays),
            .KeepMonthly = op.BackupKeepMonthly,
            .SkipLinks = op.BackupSkipLinks,
            .Sealed = op.BackupSealed,
            .ExcludeDirs = op.BackupExcludeDirs,
            .ExcludeFiles = op.BackupExcludeFiles,
            .BackupSource = op.BackupSource,
            .BackupSetName = op.BackupSetName,
            .Types = c.TypeMask,
            .TimeFilter = c.TimeFilter,
            .Masks = c.NameMask,
            .ExcludeMasks = c.ExcludeMask,
            .OlderThanHours = HoursOf(c.MinAgeHours),
            .YoungerThanHours = HoursOf(c.MaxAgeHours),
            .LargerThanMb = MegabytesOf(c.MinSizeBytes),
            .SmallerThanMb = MegabytesOf(c.MaxSizeBytes),
            .Hidden = c.IncludeHidden,
            .AnchorMinutes = op.AnchorMinutes,
            .IntervalMinutes = op.IntervalMinutes,
            .Enabled = op.Enabled,
            .Retry = op.RetryMissedRunsAtStart,
            .Balloon = op.ShowBalloonOnError}
    End Function

    ''' <summary>NewDefinition of Scheduled_Operation_Form.vb:148: Copy, anchor = now, 1440 min, enabled; a prefill
    ''' folder becomes a Path source.</summary>
    Friend Shared Function NewDefault(prefillSource As String, now As DateTime,
                                      Optional initialAction As ScheduledAction = ScheduledAction.Copy) As ScheduledOperationDraft
        Dim draft As New ScheduledOperationDraft With {
            .Action = initialAction,
            .AnchorMinutes = now.Hour * 60 + now.Minute,
            .IntervalMinutes = ScheduleMath.DefaultIntervalMinutes,
            .Enabled = True}
        If Not String.IsNullOrWhiteSpace(prefillSource) Then draft.Source.Path = prefillSource
        Return draft
    End Function

    ''' <summary>basis = the stored operation (cloned) or a new one; writes a field only for the action that uses it.</summary>
    Friend Function ToOperation(basis As ScheduledOperation) As ScheduledOperation
        Dim op As ScheduledOperation = If(basis IsNot Nothing, basis.Clone(), New ScheduledOperation())
        op.Name = If(Name, "").Trim()
        op.Action = Action
        op.Source = If(Source, New ScheduledLocation()).Clone()
        op.Source.Recursive = SourceRecursive
        op.Destination = If(op.NeedsDestination, If(Destination, New ScheduledLocation()).Clone(), New ScheduledLocation())
        op.Conflict = Conflict
        op.DeleteOriginalsAfterVerify = Action = ScheduledAction.Archive AndAlso DeleteOriginals
        If Action = ScheduledAction.FillFreeSpace Then
            op.ChunkSizeMb = If(Array.IndexOf(ScheduledOperation.ChunkSizesMb, ChunkSizeMb) >= 0, ChunkSizeMb, ScheduledOperation.DefaultChunkSizeMb)
        End If
        If Action = ScheduledAction.Backup Then
            op.BackupRetention = Retention
            If Retention = BackupRetentionMode.Dated Then
                op.BackupKeepDays = KeepDays
                op.BackupKeepMonthly = KeepMonthly
            Else
                op.BackupKeepCount = KeepCount
                op.BackupKeepMonthly = False
            End If
            op.BackupSkipLinks = SkipLinks
            op.BackupSealed = Sealed
            op.BackupExcludeDirs = ScheduledValidation.NormalizeBackupExcludes(ExcludeDirs)
            op.BackupExcludeFiles = ScheduledValidation.NormalizeBackupExcludes(ExcludeFiles)
            op.BackupSource = BackupSource
            op.BackupSetName = If(BackupSource = BackupSourceKind.BackupSet, If(BackupSetName, "").Trim(), "")
            ' A set names its own folders: a folder picked before the switch is not part of the definition.
            If BackupSource = BackupSourceKind.BackupSet Then op.Source = New ScheduledLocation()
        End If
        op.Conditions = New ScheduledConditions With {
            .TypeMask = Types,
            .TimeFilter = TimeFilter,
            .NameMask = If(Masks, "").Trim(),
            .ExcludeMask = If(ExcludeMasks, "").Trim(),
            .MinAgeHours = Widen(OlderThanHours),
            .MaxAgeHours = Widen(YoungerThanHours),
            .MinSizeBytes = Bytes(LargerThanMb),
            .MaxSizeBytes = Bytes(SmallerThanMb),
            .IncludeHidden = Hidden}
        op.AnchorMinutes = AnchorMinutes
        op.IntervalMinutes = IntervalMinutes
        op.Enabled = Enabled
        op.RetryMissedRunsAtStart = Retry
        op.ShowBalloonOnError = Balloon
        Return op
    End Function

    ''' <summary>True when no condition differs from the default (IsDefaultConditions, :699): all files, any time, no masks,
    ''' no bounds, hidden off.</summary>
    Friend Function ConditionsAreDefault() As Boolean
        Return Types = ScheduledTypeMask.AllFiles AndAlso TimeFilter = ScheduledTimeFilter.All AndAlso
               String.IsNullOrEmpty(Masks) AndAlso String.IsNullOrEmpty(ExcludeMasks) AndAlso
               Not OlderThanHours.HasValue AndAlso Not YoungerThanHours.HasValue AndAlso
               Not LargerThanMb.HasValue AndAlso Not SmallerThanMb.HasValue AndAlso Not Hidden
    End Function

    Private Shared Function HoursOf(value As Long?) As Integer?
        If Not value.HasValue Then Return Nothing
        Return CInt(Math.Max(0L, Math.Min(value.Value, CLng(Integer.MaxValue))))
    End Function

    Private Shared Function MegabytesOf(bytes As Long?) As Integer?
        If Not bytes.HasValue Then Return Nothing
        Return CInt(Math.Max(0L, Math.Min(bytes.Value \ BytesPerMegabyte, CLng(Integer.MaxValue))))
    End Function

    Private Shared Function Widen(value As Integer?) As Long?
        If Not value.HasValue Then Return Nothing
        Return CLng(value.Value)
    End Function

    Private Shared Function Bytes(megabytes As Integer?) As Long?
        If Not megabytes.HasValue Then Return Nothing
        Return CLng(megabytes.Value) * BytesPerMegabyte
    End Function

End Class
