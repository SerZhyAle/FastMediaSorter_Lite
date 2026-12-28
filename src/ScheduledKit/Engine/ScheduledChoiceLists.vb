Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Linq

' Scheduled file operations (ticket FMSWIN-0403, slice 14-A2) - the choices of the editor as (value, caption) pairs.
'
' One place for the order and the words of the drop-downs, so no control depends on "list index = enum value".
' The captions are the words of ScheduledText (the Russian keys of the string tables); nothing here reads a control.

Friend NotInheritable Class ScheduledChoiceLists

    Private Sub New()
    End Sub

    Friend Shared Function Actions() As IReadOnlyList(Of KeyValuePair(Of ScheduledAction, String))
        Dim result As New List(Of KeyValuePair(Of ScheduledAction, String))()
        For Each action As ScheduledAction In {ScheduledAction.Copy, ScheduledAction.Move, ScheduledAction.Delete, ScheduledAction.Archive,
                                               ScheduledAction.FillFreeSpace, ScheduledAction.Backup}
            result.Add(New KeyValuePair(Of ScheduledAction, String)(action, ScheduledText.ActionName(action)))
        Next
        Return result
    End Function

    Friend Shared Function Conflicts() As IReadOnlyList(Of KeyValuePair(Of ScheduledConflict, String))
        Dim result As New List(Of KeyValuePair(Of ScheduledConflict, String))()
        For Each mode As ScheduledConflict In {ScheduledConflict.Skip, ScheduledConflict.Overwrite, ScheduledConflict.KeepBoth}
            result.Add(New KeyValuePair(Of ScheduledConflict, String)(mode, ScheduledText.ConflictName(mode)))
        Next
        Return result
    End Function

    Friend Shared Function TimeFilters() As IReadOnlyList(Of KeyValuePair(Of ScheduledTimeFilter, String))
        Dim result As New List(Of KeyValuePair(Of ScheduledTimeFilter, String))()
        For Each filter As ScheduledTimeFilter In {ScheduledTimeFilter.All, ScheduledTimeFilter.SinceLastRun, ScheduledTimeFilter.LastHour, ScheduledTimeFilter.LastDay}
            result.Add(New KeyValuePair(Of ScheduledTimeFilter, String)(filter, ScheduledText.TimeFilterName(filter)))
        Next
        Return result
    End Function

    Friend Shared Function BackupSources() As IReadOnlyList(Of KeyValuePair(Of BackupSourceKind, String))
        Return New List(Of KeyValuePair(Of BackupSourceKind, String)) From {
            New KeyValuePair(Of BackupSourceKind, String)(BackupSourceKind.Folder, Localization.T("Одну папку")),
            New KeyValuePair(Of BackupSourceKind, String)(BackupSourceKind.BackupSet, Localization.T("Набор FileDO"))}
    End Function

    Friend Shared Function Retentions() As IReadOnlyList(Of KeyValuePair(Of BackupRetentionMode, String))
        Return New List(Of KeyValuePair(Of BackupRetentionMode, String)) From {
            New KeyValuePair(Of BackupRetentionMode, String)(BackupRetentionMode.Generations, Localization.T("Хранить последних копий (по номеру)")),
            New KeyValuePair(Of BackupRetentionMode, String)(BackupRetentionMode.Dated, Localization.T("Хранить за последние дни (по дате)"))}
    End Function

    ''' <summary>The chunk sizes of a fill, in megabytes (<see cref="ScheduledOperation.ChunkSizesMb"/>).</summary>
    Friend Shared Function FillChunks() As IReadOnlyList(Of Integer)
        Return Array.AsReadOnly(ScheduledOperation.ChunkSizesMb)
    End Function

    ''' <summary>Stable choice ids of the kit's keyed ChoiceSetting: the enum name in lower case ("copy", "fillfreespace").</summary>
    Friend Shared Function IdOf(value As [Enum]) As String
        Return value.ToString().ToLowerInvariant()
    End Function

    ''' <summary>Inverse of IdOf (used by 14-D's ToDraft): the member whose lower-case name is id; fallback for Nothing, "" or an
    ''' unknown id. Fact: FromId(IdOf(x), other) = x for every member of the four enums.</summary>
    Friend Shared Function FromId(Of TEnum As Structure)(id As String, fallback As TEnum) As TEnum
        If String.IsNullOrEmpty(id) Then Return fallback
        For Each member As TEnum In [Enum].GetValues(GetType(TEnum)).Cast(Of TEnum)()
            If String.Equals(member.ToString(), id, StringComparison.OrdinalIgnoreCase) Then Return member
        Next
        Return fallback
    End Function

End Class
