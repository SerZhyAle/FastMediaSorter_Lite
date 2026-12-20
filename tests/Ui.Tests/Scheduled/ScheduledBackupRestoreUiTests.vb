Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks
Imports FastMediaSorterCompanion
Imports Sza.UiKit.Model
Imports Xunit

''' <summary>
''' UI model facts for the guided scheduled backup copy restore entry points, copy/destination picker,
''' live summary, progress dialog, completion report, and catalog scenes (ticket FMSWIN-0824).
''' </summary>
<Collection("UiSerial")>
<Trait("Kind", "UiModel")>
Public Class ScheduledBackupRestoreUiTests

    Private NotInheritable Class RecordingSession
        Implements IPageSession

        Friend ReadOnly Shown As New List(Of DialogSpec)()
        Friend ReadOnly Ran As New List(Of ProgressDialog)()
        Friend OpenedFolder As String = ""
        Friend OnShow As Func(Of DialogSpec, DialogOutcome)

        Public ReadOnly Property OwnerHandle As IntPtr Implements IPageSession.OwnerHandle
            Get
                Return IntPtr.Zero
            End Get
        End Property

        Public ReadOnly Property Cancel As CancellationToken Implements IPageSession.Cancel
            Get
                Return CancellationToken.None
            End Get
        End Property

        Public Function RefreshAsync() As Task Implements IPageSession.RefreshAsync
            Return Task.CompletedTask
        End Function

        Public Sub Notify(text As String, Optional tone As Tone = Tone.Neutral) Implements IPageSession.Notify
        End Sub

        Public Sub Navigate(pageId As String, Optional rowId As String = Nothing) Implements IPageSession.Navigate
        End Sub

        Public Sub OpenWindow(windowId As String, Optional pageId As String = Nothing) Implements IPageSession.OpenWindow
        End Sub

        Public Function ShowAsync(dialog As DialogSpec) As Task(Of DialogOutcome) Implements IPageSession.ShowAsync
            Shown.Add(dialog)
            If OnShow IsNot Nothing Then Return Task.FromResult(OnShow.Invoke(dialog))
            Return Task.FromResult(Of DialogOutcome)(Nothing)
        End Function

        Public Function RunAsync(job As ProgressDialog) As Task(Of DialogOutcome) Implements IPageSession.RunAsync
            Ran.Add(job)
            Return Task.FromResult(Of DialogOutcome)(Nothing)
        End Function

        Public Sub CloseWindow(Optional result As Object = Nothing) Implements IPageSession.CloseWindow
        End Sub

        Public Function RunInStatusAsync(caption As String, work As Func(Of IProgressSink, CancellationToken, Task)) As Task Implements IPageSession.RunInStatusAsync
            Return Task.CompletedTask
        End Function

        Public Sub SetTitleDetail(text As String) Implements IPageSession.SetTitleDetail
        End Sub

        Public Sub SetStatus(text As String, Optional tone As Tone = Tone.Neutral) Implements IPageSession.SetStatus
        End Sub
    End Class

    Private Shared Function LocalBackupOperation(Optional id As String = "op-local-backup") As ScheduledOperation
        Return New ScheduledOperation With {
            .Id = id,
            .Name = "Local backup",
            .Enabled = True,
            .Action = ScheduledAction.Backup,
            .BackupRetention = BackupRetentionMode.Generations,
            .BackupKeepCount = 5,
            .Source = New ScheduledLocation With {.Kind = ScheduledLocationKind.Path, .Path = "C:\Fixture\Source"},
            .Destination = New ScheduledLocation With {.Kind = ScheduledLocationKind.Path, .Path = "D:\Fixture\Backups"}}
    End Function

    Private Shared Function SampleCopies() As ScheduledBackupScanResult
        Return New ScheduledBackupScanResult With {
            .DestinationFolder = "D:\Fixture\Backups",
            .Copies = New ScheduledBackupCopy() {
                New ScheduledBackupCopy With {
                    .FileName = "Source-oplocalb_002.zip",
                    .FullPath = "D:\Fixture\Backups\Source-oplocalb_002.zip",
                    .Timestamp = New DateTime(2026, 11, 25, 3, 0, 0, DateTimeKind.Unspecified),
                    .SizeBytes = 2048L * 1024L,
                    .GenerationNumber = 2,
                    .Retention = BackupRetentionMode.Generations},
                New ScheduledBackupCopy With {
                    .FileName = "Source-oplocalb_001.zip",
                    .FullPath = "D:\Fixture\Backups\Source-oplocalb_001.zip",
                    .Timestamp = New DateTime(2026, 11, 24, 3, 0, 0, DateTimeKind.Unspecified),
                    .SizeBytes = 1024L * 1024L,
                    .GenerationNumber = 1,
                    .Retention = BackupRetentionMode.Generations}}}
    End Function

    Private Shared Function RowOf(dialog As EditorDialog, id As String) As SettingBase
        Return dialog.Groups.SelectMany(Function(g) g.Rows).Single(Function(r) r.Id = id)
    End Function

    Private Shared Function GroupOf(dialog As EditorDialog, id As String) As SettingGroup
        Return dialog.Groups.Single(Function(g) g.Id = id)
    End Function

    Private Shared Function Visible(group As SettingGroup) As Boolean
        Return group.VisibleWhen Is Nothing OrElse group.VisibleWhen.Invoke()
    End Function

    Private Shared Function Visible(row As SettingBase) As Boolean
        Return row.VisibleWhen Is Nothing OrElse row.VisibleWhen.Invoke()
    End Function

    <Fact>
    Public Sub Scheduled_page_offers_restore_only_for_idle_local_unsealed_backup_rows()
        Using SceneLanguage.Apply("ru")
            Dim ctx As ManagerPageContext = ManagerFixture.Context("default", "sharing")
            Dim localOp As ScheduledOperation = LocalBackupOperation()
            Dim existing As List(Of ScheduledOperationState) = ctx.Scheduled.LastRows.Select(Function(r) r.State).ToList()
            existing.Add(New ScheduledOperationState(localOp, False, False))
            ctx.Scheduled.ReadScheduledSnapshot = Function() existing
            ctx.Scheduled.LoadScheduledRows()

            Dim list = DirectCast(ScheduledPage.Build(ctx.Scheduled).List, ListSpec(Of ScheduledListRow))
            Dim restoreCmd As KitCommand = list.Commands.Single(Function(c) c.Id = "managerSchedRestoreBackup")
            Assert.Equal(CommandPlace.Bar Or CommandPlace.RowMenu, restoreCmd.Place)

            Dim localRow As ScheduledListRow = ctx.Scheduled.LastRows.Single(Function(r) r.Id = localOp.Id)
            Assert.True(restoreCmd.CanRun.Invoke(New CommandContext({localRow.Id}, {CObj(localRow)}, Nothing)))

            Dim uncRow As ScheduledListRow = ctx.Scheduled.LastRows.Single(Function(r) r.Id = ManagerScheduled.WallId)
            Dim uncCtx As New CommandContext({uncRow.Id}, {CObj(uncRow)}, Nothing)
            Assert.False(restoreCmd.CanRun.Invoke(uncCtx))
            Assert.False(String.IsNullOrWhiteSpace(restoreCmd.DisabledReason.Invoke(uncCtx)))

            Dim copyRow As ScheduledListRow = ctx.Scheduled.LastRows.Single(Function(r) r.Id = ManagerScheduled.CopyId)
            Assert.False(restoreCmd.CanRun.Invoke(New CommandContext({copyRow.Id}, {CObj(copyRow)}, Nothing)))
        End Using
    End Sub

    <Fact>
    Public Sub History_page_exposes_restore_and_enables_for_local_backup_entries()
        Using SceneLanguage.Apply("ru")
            Dim ctx As ManagerPageContext = ManagerFixture.Context("default", "sharing")
            Dim localOp As ScheduledOperation = LocalBackupOperation()
            Dim existing As List(Of ScheduledOperationState) = ctx.Scheduled.LastRows.Select(Function(r) r.State).ToList()
            existing.Add(New ScheduledOperationState(localOp, False, False))
            ctx.Scheduled.ReadScheduledSnapshot = Function() existing
            ctx.Scheduled.LoadScheduledRows()

            Dim localEntry As New JournalEntry With {
                .Timestamp = New DateTime(2026, 11, 25, 3, 0, 0),
                .Kind = "run",
                .Code = "ok",
                .OperationId = localOp.Id,
                .OperationName = localOp.Name,
                .Destination = "D:\Fixture\Backups\Source-oplocalb_002.zip"}

            Dim list = DirectCast(ScheduledHistoryPage.Build(ctx.Scheduled).List, ListSpec(Of JournalEntry))
            Dim restoreCmd As KitCommand = list.Commands.Single(Function(c) c.Id = "managerSchedHistoryRestoreBackup")
            Assert.Equal(CommandPlace.Bar Or CommandPlace.RowMenu, restoreCmd.Place)

            Assert.True(restoreCmd.CanRun.Invoke(New CommandContext({"k1"}, {CObj(localEntry)}, Nothing)))

            Dim uncEntry As JournalEntry = ctx.Scheduled.LoadHistory().First(Function(e) e.OperationId = ManagerScheduled.WallId)
            Assert.False(restoreCmd.CanRun.Invoke(New CommandContext({"k2"}, {CObj(uncEntry)}, Nothing)))
        End Using
    End Sub

    <Fact>
    Public Sub Picker_empty_state_explains_retention_and_disables_restore_button()
        Using SceneLanguage.Apply("ru")
            Dim ctx As ManagerPageContext = ManagerFixture.Context("default", "sharing")
            Dim op As ScheduledOperation = LocalBackupOperation()
            Dim emptyScan As New ScheduledBackupScanResult With {.DestinationFolder = op.Destination.Path, .DestinationMissing = True}

            Dim picker As EditorDialog = ScheduledBackupRestoreDialog.BuildPicker(ctx.Scheduled, op, emptyScan)
            Assert.True(Visible(RowOf(picker, "restore-empty")))
            Assert.False(Visible(RowOf(picker, "restore-copy")))
            Assert.False(Visible(GroupOf(picker, "restore-target-group")))
            Assert.False(Visible(GroupOf(picker, "restore-summary-group")))

            Dim restoreAnswer As DialogAnswer = picker.Answers.Single(Function(a) a.Id = "restore")
            Assert.False(restoreAnswer.Enabled)
            Assert.True(picker.Answers.Single(Function(a) a.Id = "cancel").IsDefault)
        End Using
    End Sub

    <Fact>
    Public Sub Picker_updates_summary_live_and_validates_target_before_restore()
        Using SceneLanguage.Apply("ru")
            Dim ctx As ManagerPageContext = ManagerFixture.Context("default", "sharing")
            ctx.Scheduled.ValidateBackupRestoreHook = Function(opArg, copyArg, rawTarget)
                                                If String.IsNullOrWhiteSpace(rawTarget) Then
                                                    Return BackupRestoreValidationResult.Failed(BackupRestoreFailureCode.TargetMissing, "restore-target")
                                                End If
                                                Return BackupRestoreValidationResult.Passed("D:\Restored\Check")
                                            End Function

            Dim op As ScheduledOperation = LocalBackupOperation()
            Dim scan As ScheduledBackupScanResult = SampleCopies()
            Dim picker As EditorDialog = ScheduledBackupRestoreDialog.BuildPicker(ctx.Scheduled, op, scan, scan.Copies(1).FullPath)

            Dim copySetting = DirectCast(RowOf(picker, "restore-copy"), ChoiceSetting)
            Assert.Equal("Source-oplocalb_001.zip", copySetting.Read.Invoke())
            Dim items As ChoiceItem() = copySetting.Choices.Invoke()
            Assert.Equal(2, items.Length)
            Assert.Equal("Source-oplocalb_002.zip", items(0).Id)
            Assert.Equal("Source-oplocalb_001.zip", items(1).Id)

            Dim summaryTarget = DirectCast(RowOf(picker, "restore-summary-target"), InfoSetting)
            Assert.Equal(Localization.T("Не выбрана"), summaryTarget.Value.Invoke())

            picker.Draft.SetValue("restore-target", "D:\Restored\Check")
            Assert.Contains("D:\Restored\Check", summaryTarget.Value.Invoke())

            Dim invalidPicker As EditorDialog = ScheduledBackupRestoreDialog.BuildPicker(ctx.Scheduled, op, scan)
            Dim validation As DraftResult = invalidPicker.Validate.Invoke(invalidPicker.Draft)
            Assert.False(validation.IsApplied)
            Assert.Contains(validation.Issues, Function(i) i.RowId = "restore-target")

            Dim validCheck As DraftResult = picker.Validate.Invoke(picker.Draft)
            Assert.True(validCheck.IsApplied)
        End Using
    End Sub

    <Fact>
    Public Sub Picker_disables_restore_when_FileDO_is_missing()
        Using SceneLanguage.Apply("ru")
            Dim ctx As ManagerPageContext = ManagerFixture.Context("backup-no-filedo", "sharing")
            Dim picker As EditorDialog = ScheduledBackupRestoreDialog.BuildPicker(ctx.Scheduled, LocalBackupOperation(), SampleCopies())
            Assert.True(Visible(RowOf(picker, "restore-filedo")))
            Assert.False(picker.Answers.Single(Function(a) a.Id = "restore").Enabled)
        End Using
    End Sub

    <Fact>
    Public Async Function Progress_and_report_wire_open_folder_command_and_scenes_render() As Task
        Using SceneLanguage.Apply("ru")
            Dim ctx As ManagerPageContext = ManagerFixture.Context("default", "sharing")
            Dim opened As String = ""
            ctx.Scheduled.OpenRestoredFolderHook = Function(path, session)
                                             opened = path
                                             Return Task.CompletedTask
                                         End Function
            ctx.Scheduled.RunBackupRestoreHook = Function(opArg, copyArg, targetArg, progressSink, ct)
                                           Return Task.FromResult(New BackupRestoreRunResult With {
                                               .Code = BackupRestoreFailureCode.None,
                                               .TargetFolder = targetArg,
                                               .ArchivePath = copyArg.FullPath,
                                               .FilesRestored = 12L,
                                               .BytesRestored = 4096L})
                                       End Function

            Dim op As ScheduledOperation = LocalBackupOperation()
            Dim copy As ScheduledBackupCopy = SampleCopies().Copies(0)
            Dim progress As ProgressDialog = ScheduledBackupRestoreDialog.BuildProgress(ctx.Scheduled, op, copy, "D:\Restored\Final")

            Dim report As ReportDialog = ScheduledBackupRestoreDialog.BuildSuccessReport(
                ctx.Scheduled, op, copy, New BackupRestoreRunResult With {
                    .Code = BackupRestoreFailureCode.None,
                    .TargetFolder = "D:\Restored\Final",
                    .ArchivePath = copy.FullPath,
                    .FilesRestored = 12L,
                    .BytesRestored = 4096L})
            Assert.Equal(Tone.Ok, report.Severity)
            Dim openCmd As KitCommand = report.Commands.Single(Function(c) c.Id = "scheduledRestoreOpenFolder")
            Await openCmd.Run.Invoke(New CommandContext(Array.Empty(Of String)(), Array.Empty(Of Object)(), New RecordingSession()))
            Assert.Equal("D:\Restored\Final", opened)

            Dim scenes = ScheduledDialogScenes.All(ctx.Scheduled)
            For Each id As String In {"scheduled-backup-restore", "scheduled-backup-restore-run", "scheduled-backup-restore-result"}
                Dim scene As DialogScene = scenes.Single(Function(s) s.Id = id)
                For Each st As String In scene.States
                    Assert.NotNull(scene.Build.Invoke(st))
                Next
            Next
        End Using
    End Function

End Class
