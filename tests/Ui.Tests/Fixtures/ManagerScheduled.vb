Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Linq
Imports FastMediaSorterCompanion
Imports Sza.ScheduledKit

''' <summary>The scheduled-operations part of the manager fixture (ticket FMSWIN-0403, slice 14-B): seven operations - one
''' per action plus a second Copy - with one running, one skipped since its last success, one disabled and one walled.
''' The rows come through the context's snapshot reader, so no operation is stored in the engine, no timer is armed and the
''' registry is never read. States: <c>empty</c> (no operation), <c>off</c> (feature switch off, set by the fixture),
''' <c>broken</c> (no engine), <c>failed</c> (a last failure on the walled backup), <c>all-failing</c> (paused).</summary>
Friend NotInheritable Class ManagerScheduled

    Friend Const RunningId As String = "sched-copy-camera"
    Friend Const SkippedId As String = "sched-delete-temp"
    Friend Const WallId As String = "sched-backup-nightly"
    Friend Const DeleteId As String = SkippedId
    Friend Const CopyId As String = "sched-copy-nas"

    ''' <summary>States added by the scheduled-operations dialogs (slices 14-D..14-F).</summary>
    Friend Shared ReadOnly Property States As IReadOnlyList(Of String)
        Get
            Return New String() {
                "delete", "archive-remove", "fill", "backup", "backup-sealed",
                "fill-no-filedo", "backup-no-filedo",
                "resource", "resource-empty", "drive", "drive-empty",
                "preview-files", "preview-problem", "preview-pending", "preview-failed",
                "warning"}
        End Get
    End Property

    Private Shared ReadOnly Clock As New DateTime(2026, 11, 25, 12, 0, 0, DateTimeKind.Unspecified)

    Private Sub New()
    End Sub

    Friend Shared Sub Apply(ctx As ManagerPageContext, normalized As String)
        Dim paused As Boolean = String.Equals(normalized, "all-failing", StringComparison.Ordinal)
        ctx.IsFixture = True
        ctx.Scheduled.ScheduledClock = Function() Clock
        ctx.Scheduled.ReadSchedulePaused = Function() paused
        ctx.Scheduled.WriteSchedulePaused = Sub(v) paused = v

        Dim fileDoPresent As Boolean = (ctx.Parts Is Nothing OrElse ctx.Parts.Has("filedo")) AndAlso
                                       Not String.Equals(normalized, "fill-no-filedo", StringComparison.Ordinal) AndAlso
                                       Not String.Equals(normalized, "backup-no-filedo", StringComparison.Ordinal)
        ctx.Scheduled.ReadVolumeProbe = Function() New FixtureVolumeProbe(fileDoPresent)
        ctx.Scheduled.ReadBackupHasPassword = Function(id) String.Equals(id, WallId, StringComparison.Ordinal)
        ctx.Scheduled.ReadDriveSignedIn = Function() Not String.Equals(normalized, "off", StringComparison.Ordinal)
        ctx.Scheduled.ReadOfferedResources = Function() If(String.Equals(normalized, "resource-empty", StringComparison.Ordinal),
                                                 CType(Array.Empty(Of ResourceDescriptor)(), IReadOnlyList(Of ResourceDescriptor)),
                                                 SampleResources())
        ctx.Scheduled.ReadDriveDirectory = Function() If(String.Equals(normalized, "drive-empty", StringComparison.Ordinal),
                                               ExchangeDirectorySnapshot.Empty,
                                               SampleDirectory())

        If String.Equals(normalized, "broken", StringComparison.Ordinal) Then
            ctx.Engine = Nothing
            ctx.Scheduled.ReadScheduledSnapshot = Function() Array.Empty(Of ScheduledOperationState)()
            ctx.Scheduled.ReadLastFailure = Function() Nothing
            Return
        End If

        Dim operations As ScheduledOperation() = If(HasOperations(normalized), SevenOperations(), Array.Empty(Of ScheduledOperation)())
        Dim states As IReadOnlyList(Of ScheduledOperationState) =
            operations.Select(Function(op) New ScheduledOperationState(op, op.Id = RunningId, False)).ToList()
        ctx.Scheduled.ReadScheduledSnapshot = Function() states

        Dim failure As ScheduledFailureInfo = Nothing
        If String.Equals(normalized, "failed", StringComparison.Ordinal) AndAlso operations.Length > 0 Then
            failure = New ScheduledFailureInfo(WallId, "Nightly backup", ScheduledRunOutcome.Wall, "destination-unreachable|\\nas\backup\documents")
        End If
        ctx.Scheduled.ReadLastFailure = Function() failure

        ' The journal (slice 14-C): 24 entries, or an unreadable file in the state failed.
        Dim history As IReadOnlyList(Of JournalEntry) = If(operations.Length > 0, HistoryEntries(), Array.Empty(Of JournalEntry)())
        If String.Equals(normalized, "failed", StringComparison.Ordinal) Then
            ctx.Scheduled.ReadHistory = Function() Nothing
        Else
            ctx.Scheduled.ReadHistory = Function() history
        End If
    End Sub

    Friend Const UnknownCode As String = "zzz-future"

    ''' <summary>24 entries, newest first, over four operations: every run code, every note code, one code this build does
    ''' not know and two busy notes of one operation in the same second.</summary>
    Friend Shared Function HistoryEntries() As IReadOnlyList(Of JournalEntry)
        Dim t0 As DateTime = Clock.AddDays(-2)
        Dim busyAt As DateTime = t0.AddHours(8)
        Dim oldestFirst As New List(Of JournalEntry) From {
            Run(t0.AddHours(0), RunningId, "Camera photos", "ok", "schedule", 12, 0, 0, 3400000L),
            Run(t0.AddHours(1), "sched-move-downloads", "Downloads to archive", "ok", "runNow", 5, 0, 2, 0L),
            Note(t0.AddHours(2), SkippedId, "Clean temp", "missed", "2026-11-23T08:00:00"),
            Run(t0.AddHours(3), WallId, "Nightly backup", "failed", "schedule", 3, 1, 0, 0L),
            Note(t0.AddHours(4), RunningId, "Camera photos", "late", "2026-11-23T10:00:00"),
            Run(t0.AddHours(5), "sched-move-downloads", "Downloads to archive", "refused", "schedule", 0, 0, 0, 0L),
            Run(t0.AddHours(6), WallId, "Nightly backup", "wall", "schedule", 0, 0, 0, 0L),
            Note(busyAt, RunningId, "Camera photos", "busy", ""),
            Note(busyAt, RunningId, "Camera photos", "busy", ""),
            Note(t0.AddHours(9), "", "", "paused", ""),
            Note(t0.AddHours(10), WallId, "Nightly backup", "resumed", ""),
            Run(t0.AddHours(11), SkippedId, "Clean temp", "cancelled", "runAll", 2, 0, 0, 0L),
            Run(t0.AddHours(12), SkippedId, "Clean temp", "skipped", "catchUp", 0, 0, 0, 0L),
            Note(t0.AddHours(13), "sched-move-downloads", "Downloads to archive", "resource-removed", ""),
            Run(t0.AddHours(14), RunningId, "Camera photos", UnknownCode, "schedule", 0, 0, 0, 0L),
            Run(t0.AddHours(15), SkippedId, "Clean temp", "ok", "schedule", 7, 0, 0, 0L, "recycle"),
            Run(t0.AddHours(16), RunningId, "Camera photos", "ok", "schedule", 4, 0, 0, 1200000L),
            Run(t0.AddHours(17), "sched-move-downloads", "Downloads to archive", "ok", "schedule", 9, 0, 0, 0L),
            Run(t0.AddHours(18), WallId, "Nightly backup", "ok", "schedule", 1, 0, 0, 1200000000L),
            Run(t0.AddHours(19), RunningId, "Camera photos", "ok", "runNow", 2, 0, 0, 0L),
            Run(t0.AddHours(20), RunningId, "Camera photos", "failed", "schedule", 6, 2, 0, 0L),
            Run(t0.AddHours(21), "sched-move-downloads", "Downloads to archive", "ok", "schedule", 3, 0, 0, 0L),
            Run(t0.AddHours(22), SkippedId, "Clean temp", "ok", "schedule", 11, 0, 0, 0L, "permanent"),
            Run(t0.AddHours(23), RunningId, "Camera photos", "ok", "schedule", 8, 0, 0, 0L)}
        oldestFirst.Reverse()
        Return oldestFirst
    End Function

    Private Shared Function Run(at As DateTime, id As String, name As String, code As String, trigger As String,
                                count As Integer, failed As Integer, skipped As Integer, bytes As Long,
                                Optional verdict As String = "") As JournalEntry
        Return New JournalEntry With {
            .Timestamp = at, .Kind = "run", .Code = code, .OperationId = id, .OperationName = name, .Trigger = trigger,
            .Count = count, .Failed = failed, .Skipped = skipped, .Bytes = bytes, .DurationMs = 42000L, .Verdict = verdict,
            .Source = "C:\Fixture\Source", .Destination = If(id = SkippedId, "", "D:\Fixture\Destination")}
    End Function

    Private Shared Function Note(at As DateTime, id As String, name As String, code As String, detail As String) As JournalEntry
        Return New JournalEntry With {
            .Timestamp = at, .Kind = "note", .Code = code, .OperationId = id, .OperationName = name, .Detail = detail}
    End Function

    Private Shared Function HasOperations(normalized As String) As Boolean
        Select Case normalized
            Case "empty", "fresh", "half", "not-checked" : Return False
            Case Else : Return True
        End Select
    End Function

    Private Shared Function SevenOperations() As ScheduledOperation()
        Return {
            Op(RunningId, "Camera photos", ScheduledAction.Copy, "C:\Fixture\Camera", "D:\Photos", 60, True,
               ScheduledRunOutcome.Ok, Clock.AddHours(-1), Clock.AddHours(1)),
            Op("sched-move-downloads", "Downloads to archive", ScheduledAction.Move, "C:\Fixture\Downloads", "D:\Archive\Downloads", 1440, True,
               ScheduledRunOutcome.Ok, Clock.AddDays(-1), Clock.AddHours(6)),
            Op(SkippedId, "Clean temp", ScheduledAction.Delete, "C:\Fixture\Temp", "", 720, True,
               ScheduledRunOutcome.Skipped, Clock.AddHours(-12), Clock.AddHours(2), skipped:=True),
            Op("sched-archive-reports", "Monthly reports", ScheduledAction.Archive, "C:\Fixture\Reports", "D:\Archive\Reports", 10080, True,
               ScheduledRunOutcome.Ok, Clock.AddDays(-3), Clock.AddDays(4)),
            Op("sched-fill-free", "Fill free space", ScheduledAction.FillFreeSpace, "E:\", "", 1440, False,
               ScheduledRunOutcome.None, Nothing, Nothing),
            Op(WallId, "Nightly backup", ScheduledAction.Backup, "C:\Fixture\Documents", "\\nas\backup\documents", 1440, True,
               ScheduledRunOutcome.Wall, Clock.AddHours(-12), Clock.AddHours(12), halt:=ScheduledHalt.Wall,
               haltDetail:="destination-unreachable|\\nas\backup\documents"),
            Op(CopyId, "Copy to NAS", ScheduledAction.Copy, "C:\Fixture\Music", "\\nas\music", 240, True,
               ScheduledRunOutcome.None, Nothing, Clock.AddHours(3))}
    End Function

    Private Shared Function Op(id As String, name As String, action As ScheduledAction, source As String, destination As String,
                               intervalMinutes As Integer, enabled As Boolean, outcome As ScheduledRunOutcome,
                               lastRun As DateTime?, nextRun As DateTime?,
                               Optional skipped As Boolean = False,
                               Optional halt As ScheduledHalt = ScheduledHalt.None,
                               Optional haltDetail As String = "") As ScheduledOperation
        Return New ScheduledOperation With {
            .Id = id,
            .Name = name,
            .Enabled = enabled,
            .Action = action,
            .Source = New ScheduledLocation With {.Path = source},
            .Destination = New ScheduledLocation With {.Path = destination},
            .IntervalMinutes = intervalMinutes,
            .Halt = halt,
            .HaltDetail = haltDetail,
            .Record = New ScheduledRunRecord With {
                .LastRunAt = lastRun,
                .LastOutcome = outcome,
                .NextRunAt = nextRun,
                .SkippedSinceSuccess = skipped}}
    End Function

    Friend Shared Function SampleResources() As IReadOnlyList(Of ResourceDescriptor)
        Return New ResourceDescriptor() {
            New ResourceDescriptor With {
                .Id = "res-nas-sftp",
                .DisplayName = "NAS SFTP",
                .Kind = ResourceKind.Sftp,
                .Host = "nas.local",
                .Port = 22,
                .RootPath = "/photos"},
            New ResourceDescriptor With {
                .Id = "res-smb-archive",
                .DisplayName = "Archive SMB",
                .Kind = ResourceKind.Smb,
                .Host = "fileserver",
                .RootPath = "\\fileserver\archive"},
            New ResourceDescriptor With {
                .Id = "res-sftp-ro",
                .DisplayName = "Camera Read-Only",
                .Kind = ResourceKind.Sftp,
                .Host = "camera.local",
                .Port = 22,
                .RootPath = "/dcim",
                .ReadOnlyHint = True}}
    End Function

    Friend Shared Function SampleDirectory() As ExchangeDirectorySnapshot
        Dim devices As New List(Of ExchangeDeviceRecord) From {
            New ExchangeDeviceRecord("{}", "dev-phone", "Phone", "FMS_A", "2.0", "android",
                                     New String() {"consumer", "producer"}, "online", "2026-11-25T11:55:00Z"),
            New ExchangeDeviceRecord("{}", "dev-laptop", "Laptop", "FMS_Win", "26.11", "windows",
                                     New String() {"consumer", "producer"}, "online", "2026-11-25T11:50:00Z")}
        Dim resources As New List(Of ExchangeResourceRecord) From {
            New ExchangeResourceRecord("{}", "dres-camera", "dev-phone", "sftp", "Camera", "online", "")}
        Return New ExchangeDirectorySnapshot(1L, devices, resources, New List(Of ExchangeBroadcastRecord)())
    End Function

    Private NotInheritable Class FixtureVolumeProbe
        Implements IVolumeProbe

        Private ReadOnly _fileDoPresent As Boolean

        Friend Sub New(fileDoPresent As Boolean)
            _fileDoPresent = fileDoPresent
        End Sub

        Public Function FillVolume(path As String) As FillVolumeInfo Implements IVolumeProbe.FillVolume
            Dim root As String = If(String.IsNullOrWhiteSpace(path), "E:\",
                                    If(path.Length >= 2 AndAlso path(1) = ":"c, path.Substring(0, 2).ToUpperInvariant() & "\", "E:\"))
            Return New FillVolumeInfo With {
                .Known = True,
                .Root = root,
                .TotalBytes = 500L * 1024L * 1024L * 1024L,
                .FreeBytes = 120L * 1024L * 1024L * 1024L,
                .IsSystemVolume = String.Equals(root, "C:\", StringComparison.OrdinalIgnoreCase),
                .IsNetwork = False}
        End Function

        Public Function FileDoPresent() As Boolean Implements IVolumeProbe.FileDoPresent
            Return _fileDoPresent
        End Function

        Public Function DeleteVerdict(location As ScheduledLocation) As String Implements IVolumeProbe.DeleteVerdict
            Return ScheduledText.VerdictText(Nothing)
        End Function
    End Class

End Class
