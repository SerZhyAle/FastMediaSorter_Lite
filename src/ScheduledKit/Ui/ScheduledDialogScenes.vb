Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Linq
Imports Sza.UiKit.Model

''' <summary>The dialogs of the window W2 «Операции по расписанию», registered for the model checks, the layout probe
''' and the capture runner (ticket FMSWIN-0403, slices 14-B..14-F).</summary>
Friend NotInheritable Class ScheduledDialogScenes

    Private Sub New()
    End Sub

    Private Const SampleOperationName As String = "Backup"
    Private Const SealedSceneId As String = "sched-backup-nightly"

    Friend Shared Function All(ctx As ScheduledUiContext) As DialogScene()
        Return New DialogScene() {
            New DialogScene("sched-delete", "scheduled-manager",
                            Function(state) ScheduledPage.DeleteQuestion(SampleOperationName)) With {
                .States = New String() {"default"}},
            New DialogScene("sched-run-all", "scheduled-manager",
                            Function(state) ScheduledPage.RunAllQuestion(ctx)) With {
                .States = New String() {"default"}},
            New DialogScene("sched-clear-history", "scheduled-history",
                            Function(state) ScheduledHistoryPage.ClearQuestion()) With {
                .States = New String() {"default"}},
            New DialogScene("scheduled-operation", "scheduled-manager",
                            Function(state) OperationScene(ctx, state)) With {
                .States = New String() {
                    "default", "delete", "archive-remove", "fill", "backup", "backup-sealed",
                    "expanded", "invalid", "fill-no-filedo", "backup-no-filedo",
                    "resource", "resource-empty", "drive", "drive-empty",
                    "preview-files", "preview-problem", "preview-pending", "preview-failed"}},
            New DialogScene(ScheduledUncOffer.DialogId, "scheduled-manager",
                            Function(state) UncOfferScene()) With {
                .States = New String() {"default"}},
            New DialogScene("scheduled-import-result", "scheduled-manager",
                            Function(state) ImportScene(state)) With {
                .States = New String() {"default", "warning", "failed"}},
            New DialogScene("scheduled-export-failed", "scheduled-manager",
                            Function(state) ScheduledOutcomeDialogs.ExportFailed()) With {
                .States = New String() {"default"}},
            New DialogScene("scheduled-password-not-stored", "scheduled-manager",
                            Function(state) ScheduledOutcomeDialogs.PasswordNotStored()) With {
                .States = New String() {"default"}},
            New DialogScene("scheduled-backup-restore", "scheduled-manager",
                            Function(state) RestorePickerScene(ctx, state)) With {
                .States = New String() {"default", "empty", "backup-no-filedo"}},
            New DialogScene("scheduled-backup-restore-run", "scheduled-manager",
                            Function(state) RestoreRunScene(ctx, state)) With {
                .States = New String() {"default", "failed"}},
            New DialogScene("scheduled-backup-restore-result", "scheduled-manager",
                            Function(state) RestoreResultScene(ctx)) With {
                .States = New String() {"default"}},
            New DialogScene("scheduled-remote-picker", "scheduled-manager",
                            Function(state) RemotePickerScene()) With {
                .States = New String() {"default"}},
            New DialogScene("scheduled-remote-editor", "scheduled-manager",
                            Function(state) RemoteEditorScene()) With {
                .States = New String() {"default"}},
            New DialogScene("scheduled-remote-result", "scheduled-manager",
                            Function(state) RemoteResultScene()) With {
                .States = New String() {"default"}}}
    End Function

    Private Shared Function UncOfferScene() As QuestionDialog
        Dim side As New ScheduledLocation With {.Path = "Z:\Photos"}
        Return ScheduledUncOffer.Question(New ScheduledUncCandidate() {New ScheduledUncCandidate(side, "\\nas\media\Photos")})
    End Function

    Private Shared Function ImportScene(state As String) As ReportDialog
        Select Case If(state, "default")
            Case "warning" : Return ScheduledOutcomeDialogs.ImportResult(New ScheduledImportResult(True, 3, 1, Nothing))
            Case "failed" : Return ScheduledOutcomeDialogs.ImportResult(ScheduledImportResult.Unreadable())
            Case Else : Return ScheduledOutcomeDialogs.ImportResult(New ScheduledImportResult(True, 4, 0, Nothing))
        End Select
    End Function

    Private Shared Function OperationScene(ctx As ScheduledUiContext, state As String) As EditorDialog
        Dim s As String = If(state, "default")
        Dim sceneCtx As ScheduledUiContext = ForScene(ctx, s)
        Dim op As ScheduledOperation = SampleOperation(s)
        Dim preview As ScheduledEditorSides.PreviewHolder = SamplePreview(s)
        Return ScheduledOperationEditor.Build(sceneCtx, op, "", preview)
    End Function

    Private Shared Function ForScene(baseCtx As ScheduledUiContext, state As String) As ScheduledUiContext
        Dim probe As IVolumeProbe = baseCtx.CreateVolumeProbe()
        If state = "fill-no-filedo" OrElse state = "backup-no-filedo" Then
            probe = New SceneVolumeProbe(probe, fileDoPresent:=False)
        End If
        Dim readResources As Func(Of IReadOnlyList(Of ResourceDescriptor)) =
            If(state = "resource-empty",
               Function() CType(Array.Empty(Of ResourceDescriptor)(), IReadOnlyList(Of ResourceDescriptor)),
               Function() baseCtx.OfferedResources())
        Dim readDirectory As Func(Of ExchangeDirectorySnapshot) =
            If(state = "drive-empty",
               Function() ExchangeDirectorySnapshot.Empty,
               Function() baseCtx.DriveDirectory())
        Return New ScheduledUiContext With {
            .ReadIsFixture = Function() True,
            .Engine = baseCtx.Engine,
            .ReadIsPackaged = baseCtx.ReadIsPackaged,
            .ReadTurnOnAutostart = baseCtx.ReadTurnOnAutostart,
            .HostSettingName = baseCtx.HostSettingName,
            .AutostartEnabled = baseCtx.AutostartEnabled,
            .FeatureEnabled = baseCtx.FeatureEnabled,
            .SetFeatureEnabled = baseCtx.SetFeatureEnabled,
            .ScheduledClock = baseCtx.ScheduledClock,
            .ReadSchedulePaused = baseCtx.ReadSchedulePaused,
            .WriteSchedulePaused = baseCtx.WriteSchedulePaused,
            .ReadScheduledSnapshot = baseCtx.ReadScheduledSnapshot,
            .ReadLastFailure = baseCtx.ReadLastFailure,
            .ReadVolumeProbe = Function() probe,
            .ReadBackupHasPassword = Function(id) state = "backup-sealed" OrElse baseCtx.BackupHasPassword(id),
            .ReadDriveSignedIn = Function() True,
            .ReadOfferedResources = readResources,
            .ReadDriveDirectory = readDirectory}
    End Function

    Private Shared Function SampleOperation(state As String) As ScheduledOperation
        Dim op As New ScheduledOperation With {
            .Id = "sched-scene-" & state,
            .Name = "Camera photos",
            .Enabled = True,
            .Action = ScheduledAction.Copy,
            .Source = New ScheduledLocation With {.Path = "C:\Fixture\Camera", .Recursive = True},
            .Destination = New ScheduledLocation With {.Path = "D:\Photos"},
            .Conflict = ScheduledConflict.Skip,
            .StartDate = New DateTime(2026, 11, 25),
            .AnchorMinutes = 9 * 60,
            .IntervalMinutes = 60}
        Select Case state
            Case "delete"
                op.Name = "Clean temp"
                op.Action = ScheduledAction.Delete
                op.Source = New ScheduledLocation With {.Path = "C:\Fixture\Temp", .Recursive = True}
                op.Destination = New ScheduledLocation()
            Case "archive-remove"
                op.Name = "Monthly reports"
                op.Action = ScheduledAction.Archive
                op.Source = New ScheduledLocation With {.Path = "C:\Fixture\Reports", .Recursive = True}
                op.Destination = New ScheduledLocation With {.Path = "D:\Archive\Reports"}
                op.DeleteOriginalsAfterVerify = True
            Case "fill", "fill-no-filedo"
                op.Name = "Fill free space"
                op.Action = ScheduledAction.FillFreeSpace
                op.Source = New ScheduledLocation With {.Path = "E:\"}
                op.Destination = New ScheduledLocation()
                op.ChunkSizeMb = 256
            Case "backup"
                op.Name = "Nightly backup"
                op.Action = ScheduledAction.Backup
                op.Source = New ScheduledLocation With {.Path = "C:\Fixture\Documents", .Recursive = True}
                op.Destination = New ScheduledLocation With {.Path = "D:\Backups\Documents"}
                op.BackupRetention = BackupRetentionMode.Generations
                op.BackupKeepCount = 5
                op.BackupSkipLinks = True
                op.BackupSealed = False
            Case "backup-sealed", "backup-no-filedo"
                op.Id = SealedSceneId
                op.Name = "Nightly backup"
                op.Action = ScheduledAction.Backup
                op.Source = New ScheduledLocation With {.Path = "C:\Fixture\Documents", .Recursive = True}
                op.Destination = New ScheduledLocation With {.Path = "D:\Backups\Documents"}
                op.BackupRetention = BackupRetentionMode.Dated
                op.BackupKeepDays = 30
                op.BackupKeepMonthly = True
                op.BackupSkipLinks = True
                op.BackupSealed = True
            Case "expanded"
                op.Conditions = New ScheduledConditions With {
                    .TypeMask = ScheduledTypeMask.Images Or ScheduledTypeMask.Video,
                    .TimeFilter = ScheduledTimeFilter.LastDay,
                    .NameMask = "*.jpg;*.mp4",
                    .ExcludeMask = "TMP_*.*",
                    .MinAgeHours = 48L,
                    .MinSizeBytes = 10L * 1024L * 1024L,
                    .IncludeHidden = False}
            Case "invalid"
                op.Name = ""
                op.Source = New ScheduledLocation()
                op.Destination = New ScheduledLocation()
            Case "resource", "resource-empty"
                op.Source = New ScheduledLocation With {
                    .Kind = ScheduledLocationKind.Resource,
                    .ResourceId = "res-nas-sftp",
                    .ResourceName = "NAS SFTP",
                    .Path = "/photos",
                    .Recursive = True}
            Case "drive"
                op.Destination = ScheduledLocationEditor.WithDrive(New ScheduledDriveChoice("dev-phone", "Phone", "", "Phone"))
            Case "drive-empty"
                op.Destination = ScheduledLocationEditor.WithDrive(New ScheduledDriveChoice("", "", "", ""))
        End Select
        Return op
    End Function

    Private Shared Function SamplePreview(state As String) As ScheduledEditorSides.PreviewHolder
        Dim holder As New ScheduledEditorSides.PreviewHolder()
        Select Case state
            Case "preview-files"
                Dim preview As New ScheduledPreview With {
                    .WouldAct = 214,
                    .WouldSkip = 12,
                    .Bytes = 420L * 1024L * 1024L,
                    .Truncated = True}
                For i As Integer = 1 To 12
                    preview.Lines.Add("C:\Fixture\Camera\2026\IMG_" & i.ToString("D4") & ".jpg")
                Next
                holder.Finish(New ScheduledPreviewOutcome(ScheduledPreviewKind.Files, preview, Nothing))
                Return holder
            Case "preview-problem"
                Dim preview As New ScheduledPreview With {
                    .Problem = New SideProblem(SideProblemKind.Unreachable, "C:\Fixture\Camera")}
                holder.Finish(New ScheduledPreviewOutcome(ScheduledPreviewKind.Problem, preview, Nothing))
                Return holder
            Case "preview-pending"
                holder.Begin()
                Return holder
            Case "preview-failed"
                holder.Finish(New ScheduledPreviewOutcome(ScheduledPreviewKind.Failed, Nothing, Nothing))
                Return holder
            Case Else
                Return Nothing
        End Select
    End Function

    Private Shared Function RestorePickerScene(ctx As ScheduledUiContext, state As String) As EditorDialog
        Dim s As String = If(state, "default")
        Dim sceneCtx As ScheduledUiContext = ForScene(ctx, s)
        Dim op As ScheduledOperation = SampleOperation("backup")
        Dim scan As ScheduledBackupScanResult = SampleRestoreScan(op, s)
        Dim initialTarget As String = If(String.Equals(s, "empty", StringComparison.Ordinal), "", "D:\Restored\Documents")
        Return ScheduledBackupRestoreDialog.BuildPicker(sceneCtx, op, scan, "", initialTarget)
    End Function

    Private Shared Function RestoreRunScene(ctx As ScheduledUiContext, state As String) As ProgressDialog
        Dim s As String = If(state, "default")
        Dim sceneCtx As ScheduledUiContext = ForScene(ctx, s)
        Dim op As ScheduledOperation = SampleOperation("backup")
        Dim copy As ScheduledBackupCopy = SampleRestoreCopies()(0)
        Dim probeFailure As JobResult = If(String.Equals(s, "failed", StringComparison.Ordinal),
            JobResult.Failed(ScheduledBackupRestoreText.FailureMessage(BackupRestoreFailureCode.TargetNotEmpty, "D:\Restored\Documents", copy.FileName), canRetry:=False),
            Nothing)
        Return ScheduledBackupRestoreDialog.BuildProgress(sceneCtx, op, copy, "D:\Restored\Documents", probeFailure)
    End Function

    Private Shared Function RestoreResultScene(ctx As ScheduledUiContext) As ReportDialog
        Dim op As ScheduledOperation = SampleOperation("backup")
        Dim copy As ScheduledBackupCopy = SampleRestoreCopies()(0)
        Dim result As New BackupRestoreRunResult With {
            .Code = BackupRestoreFailureCode.None,
            .TargetFolder = "D:\Restored\Documents",
            .ArchivePath = copy.FullPath,
            .FilesRestored = 142L,
            .BytesRestored = 19293798L}
        Return ScheduledBackupRestoreDialog.BuildSuccessReport(ctx, op, copy, result)
    End Function

    Private Shared Function RemotePickerScene() As EditorDialog
        Dim devices As IReadOnlyList(Of ExchangeDeviceRecord) = New ExchangeDeviceRecord() {
            New ExchangeDeviceRecord("{}", "dev-phone", "Phone", "fms-android", "1.0", "Android",
                                     Array.Empty(Of String)(), "online", "",
                                     capabilities:=New String() {"e2e-v1", "schedule-v1"}),
            New ExchangeDeviceRecord("{}", "dev-watch", "Watch", "fms-wear", "1.0", "WearOS",
                                     Array.Empty(Of String)(), "online", "",
                                     capabilities:=New String() {"e2e-v1"})}
        Return ScheduledRemoteDialog.BuildDevicePicker(devices, Nothing)
    End Function

    Private Shared Function RemoteEditorScene() As EditorDialog
        Dim device As New ExchangeDeviceRecord("{}", "dev-phone", "Phone", "fms-android", "1.0", "Android",
                                             Array.Empty(Of String)(), "online", "",
                                             capabilities:=New String() {"e2e-v1", "schedule-v1"})
        Dim places As IReadOnlyList(Of RemoteSchedulePlace) = New RemoteSchedulePlace() {
            New RemoteSchedulePlace("dev-phone", "res-camera", "Camera", False),
            New RemoteSchedulePlace("dev-phone", "res-archive", "Archive", False)}
        Return ScheduledRemoteDialog.BuildOperationEditor(device, places, Nothing, Nothing)
    End Function

    Private Shared Function RemoteResultScene() As ReportDialog
        Return ScheduledRemoteDialog.BuildResultDialog(
            Localization.T("Расписание на другом устройстве"),
            ScheduledRemoteText.ItemFuText("unsupported"),
            Tone.Warning)
    End Function

    Private Shared Function SampleRestoreScan(op As ScheduledOperation, state As String) As ScheduledBackupScanResult
        Dim scan As New ScheduledBackupScanResult With {
            .DestinationFolder = op.Destination.Path}
        If String.Equals(state, "empty", StringComparison.Ordinal) Then
            scan.Copies = Array.Empty(Of ScheduledBackupCopy)()
        Else
            scan.Copies = SampleRestoreCopies()
        End If
        Return scan
    End Function

    Private Shared Function SampleRestoreCopies() As IReadOnlyList(Of ScheduledBackupCopy)
        Return New ScheduledBackupCopy() {
            New ScheduledBackupCopy With {
                .FileName = "Documents-schedsce_002.zip",
                .FullPath = "D:\Backups\Documents\Documents-schedsce_002.zip",
                .Timestamp = New DateTime(2026, 11, 25, 3, 0, 0, DateTimeKind.Unspecified),
                .SizeBytes = 19293798L,
                .GenerationNumber = 2,
                .Retention = BackupRetentionMode.Generations},
            New ScheduledBackupCopy With {
                .FileName = "Documents-schedsce_001.zip",
                .FullPath = "D:\Backups\Documents\Documents-schedsce_001.zip",
                .Timestamp = New DateTime(2026, 11, 24, 3, 0, 0, DateTimeKind.Unspecified),
                .SizeBytes = 18769510L,
                .GenerationNumber = 1,
                .Retention = BackupRetentionMode.Generations}}
    End Function

    Private NotInheritable Class SceneVolumeProbe
        Implements IVolumeProbe

        Private ReadOnly _inner As IVolumeProbe
        Private ReadOnly _fileDoPresent As Boolean

        Friend Sub New(inner As IVolumeProbe, fileDoPresent As Boolean)
            _inner = inner
            _fileDoPresent = fileDoPresent
        End Sub

        Public Function FillVolume(path As String) As FillVolumeInfo Implements IVolumeProbe.FillVolume
            Return _inner.FillVolume(path)
        End Function

        Public Function FileDoPresent() As Boolean Implements IVolumeProbe.FileDoPresent
            Return _fileDoPresent
        End Function

        Public Function DeleteVerdict(location As ScheduledLocation) As String Implements IVolumeProbe.DeleteVerdict
            Return _inner.DeleteVerdict(location)
        End Function
    End Class

End Class
