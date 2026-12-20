Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Linq
Imports System.Security
Imports System.Threading
Imports System.Threading.Tasks
Imports FastMediaSorterCompanion
Imports Sza.UiKit.Model
Imports Xunit

''' <summary>Model facts of D5 «Операция по расписанию» and its side / preview groups
''' (ticket FMSWIN-0403, specification 14-sm-scheduled, slices 14-D and 14-E).</summary>
<Collection("UiSerial")>
<Trait("Kind", "UiModel")>
Public Class ScheduledEditorTests

    Private Shared Function GroupOf(dialog As EditorDialog, id As String) As SettingGroup
        Return dialog.Groups.Single(Function(g) g.Id = id)
    End Function

    Private Shared Function RowOf(dialog As EditorDialog, id As String) As SettingBase
        Return dialog.Groups.SelectMany(Function(g) g.Rows).Single(Function(r) r.Id = id)
    End Function

    Private Shared Function Visible(group As SettingGroup) As Boolean
        Return group.VisibleWhen Is Nothing OrElse group.VisibleWhen.Invoke()
    End Function

    Private Shared Function Visible(row As SettingBase) As Boolean
        Return row.VisibleWhen Is Nothing OrElse row.VisibleWhen.Invoke()
    End Function

    Private Shared Function Visible(picker As ValuePicker(Of ScheduledLocation)) As Boolean
        Return picker.VisibleWhen Is Nothing OrElse picker.VisibleWhen.Invoke()
    End Function

    Private Shared Function MakeSecret(text As String) As SecureString
        Dim s As New SecureString()
        For Each ch As Char In text
            s.AppendChar(ch)
        Next
        s.MakeReadOnly()
        Return s
    End Function

    Private Shared Function SampleOp(action As ScheduledAction,
                                     Optional deleteOriginals As Boolean = False,
                                     Optional retention As BackupRetentionMode = BackupRetentionMode.Generations,
                                     Optional sealed As Boolean = False) As ScheduledOperation
        Return New ScheduledOperation With {
            .Id = "op-1",
            .Name = "Sample",
            .Enabled = True,
            .Action = action,
            .Source = New ScheduledLocation With {.Path = "C:\Fixture\Source", .Recursive = True},
            .Destination = New ScheduledLocation With {.Path = "D:\Fixture\Dest"},
            .DeleteOriginalsAfterVerify = deleteOriginals,
            .BackupRetention = retention,
            .BackupKeepCount = 7,
            .BackupKeepDays = 30,
            .BackupSealed = sealed,
            .AnchorMinutes = 600,
            .IntervalMinutes = 60}
    End Function

    Private NotInheritable Class FakeEditorSession
        Implements IEditorSession, IPageSession

        Friend ReadOnly Revealed As New List(Of String)()
        Friend ReadOnly Notices As New List(Of Tuple(Of String, Tone))()
        Private ReadOnly _values As DraftValues
        Private ReadOnly _cancel As CancellationToken

        Friend Sub New(values As DraftValues, Optional cancel As CancellationToken = Nothing)
            _values = values
            _cancel = cancel
        End Sub

        Public ReadOnly Property Values As DraftValues Implements IEditorSession.Values
            Get
                Return _values
            End Get
        End Property

        Public ReadOnly Property Cancel As CancellationToken Implements IEditorSession.Cancel, IPageSession.Cancel
            Get
                Return _cancel
            End Get
        End Property

        Public ReadOnly Property OwnerHandle As IntPtr Implements IEditorSession.OwnerHandle, IPageSession.OwnerHandle
            Get
                Return IntPtr.Zero
            End Get
        End Property

        Public Sub Reveal(groupId As String) Implements IEditorSession.Reveal
            Revealed.Add(groupId)
        End Sub

        Public Sub Refresh() Implements IEditorSession.Refresh
        End Sub

        Public Sub Notify(text As String, Optional tone As Tone = Tone.Neutral) Implements IEditorSession.Notify, IPageSession.Notify
            Notices.Add(Tuple.Create(text, tone))
        End Sub

        Public Function RefreshAsync() As Task Implements IPageSession.RefreshAsync
            Return Task.CompletedTask
        End Function

        Public Sub Navigate(pageId As String, Optional rowId As String = Nothing) Implements IPageSession.Navigate
        End Sub

        Public Sub OpenWindow(windowId As String, Optional pageId As String = Nothing) Implements IPageSession.OpenWindow
        End Sub

        Public Function ShowAsync(dialog As DialogSpec) As Task(Of DialogOutcome) Implements IPageSession.ShowAsync
            Return Task.FromResult(Of DialogOutcome)(Nothing)
        End Function

        Public Function RunAsync(job As ProgressDialog) As Task(Of DialogOutcome) Implements IPageSession.RunAsync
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

    ' ---- 14-D core editor facts ---------------------------------------------------------------------------

    <Theory>
    <InlineData(CInt(ScheduledAction.Copy), True, True, True, False, False, False, False, True, True, True, True, True)>
    <InlineData(CInt(ScheduledAction.Move), True, True, True, False, False, False, False, True, True, True, True, True)>
    <InlineData(CInt(ScheduledAction.Delete), True, False, False, False, True, False, False, True, True, False, False, False)>
    <InlineData(CInt(ScheduledAction.Archive), True, True, False, True, False, False, False, True, False, False, True, True)>
    <InlineData(CInt(ScheduledAction.FillFreeSpace), False, False, False, False, False, True, False, False, False, False, False, False)>
    <InlineData(CInt(ScheduledAction.Backup), False, True, False, False, False, False, True, False, True, True, False, False)>
    Public Sub Visibility_matrix_matches_spec_for_all_six_actions(
        actionValue As Integer,
        recursive As Boolean, destination As Boolean, conflict As Boolean, deleteOriginals As Boolean, verdict As Boolean,
        fillGroup As Boolean, backupGroup As Boolean, conditionsGroup As Boolean,
        sourceResource As Boolean, destResource As Boolean, sourceDrive As Boolean, destDrive As Boolean)

        Using SceneLanguage.Apply("ru")
            Dim action As ScheduledAction = CType(actionValue, ScheduledAction)
            Dim ctx As ManagerPageContext = ManagerFixture.Context("default", "sharing")
            Dim dialog As EditorDialog = ScheduledOperationEditor.Build(ctx.Scheduled, SampleOp(action), "")

            Assert.Equal(recursive, Visible(RowOf(dialog, "source-recursive")))
            Assert.Equal(destination, Visible(RowOf(dialog, "destination")))
            Assert.Equal(conflict, Visible(RowOf(dialog, "conflict")))
            Assert.Equal(deleteOriginals, Visible(RowOf(dialog, "delete-originals")))
            Assert.Equal(verdict, Visible(RowOf(dialog, "verdict")))
            Assert.Equal(fillGroup, Visible(GroupOf(dialog, "fill")))
            Assert.Equal(backupGroup, Visible(GroupOf(dialog, "backup")))
            Assert.Equal(conditionsGroup, Visible(GroupOf(dialog, "conditions")))
            Assert.Equal(sourceResource, Visible(GroupOf(dialog, "source-resource")))
            Assert.Equal(destResource, Visible(GroupOf(dialog, "destination-resource")))
            Assert.Equal(sourceDrive, Visible(GroupOf(dialog, "source-drive")))
            Assert.Equal(destDrive, Visible(GroupOf(dialog, "destination-drive")))

            Dim srcPick = DirectCast(RowOf(dialog, "source"), PickSetting(Of ScheduledLocation))
            Dim dstPick = DirectCast(RowOf(dialog, "destination"), PickSetting(Of ScheduledLocation))
            Assert.Equal(sourceResource, Visible(srcPick.Pickers.Single(Function(p) p.Id = "resource")))
            Assert.Equal(sourceDrive, Visible(srcPick.Pickers.Single(Function(p) p.Id = "drive")))
            Assert.Equal(destResource, Visible(dstPick.Pickers.Single(Function(p) p.Id = "resource")))
            Assert.Equal(destDrive, Visible(dstPick.Pickers.Single(Function(p) p.Id = "drive")))
        End Using
    End Sub

    <Fact>
    Public Sub Destination_survives_switching_copy_to_delete_and_back_to_copy()
        Using SceneLanguage.Apply("ru")
            Dim ctx As ManagerPageContext = ManagerFixture.Context("default", "sharing")
            Dim startOp As ScheduledOperation = SampleOp(ScheduledAction.Copy)
            Dim startDraft As ScheduledOperationDraft = ScheduledOperationDraft.FromOperation(startOp)
            Dim dialog As EditorDialog = ScheduledOperationEditor.Build(ctx.Scheduled, startOp, "")

            dialog.Draft.SetPending("destination", New ScheduledLocation With {.Path = "E:\Archive\Photos"})
            dialog.Draft.SetPending("action", ScheduledChoiceLists.IdOf(ScheduledAction.Delete))
            Assert.False(Visible(RowOf(dialog, "destination")))

            dialog.Draft.SetPending("action", ScheduledChoiceLists.IdOf(ScheduledAction.Copy))
            Assert.True(Visible(RowOf(dialog, "destination")))

            Dim after As ScheduledOperationDraft = ScheduledOperationEditor.ToDraft(ctx.Scheduled, dialog.Draft, startDraft)
            Assert.Equal("E:\Archive\Photos", after.Destination.Path)
        End Using
    End Sub

    <Fact>
    Public Sub Keep_count_and_keep_days_stay_independent_across_retention_switch()
        Using SceneLanguage.Apply("ru")
            Dim ctx As ManagerPageContext = ManagerFixture.Context("default", "sharing")
            Dim startOp As ScheduledOperation = SampleOp(ScheduledAction.Backup, retention:=BackupRetentionMode.Generations)
            Dim startDraft As ScheduledOperationDraft = ScheduledOperationDraft.FromOperation(startOp)
            Dim dialog As EditorDialog = ScheduledOperationEditor.Build(ctx.Scheduled, startOp, "")

            Assert.True(Visible(RowOf(dialog, "keep-count")))
            Assert.False(Visible(RowOf(dialog, "keep-days")))
            Assert.False(Visible(RowOf(dialog, "keep-monthly")))

            dialog.Draft.SetPending("keep-count", 12)
            dialog.Draft.SetPending("retention", ScheduledChoiceLists.IdOf(BackupRetentionMode.Dated))
            Assert.False(Visible(RowOf(dialog, "keep-count")))
            Assert.True(Visible(RowOf(dialog, "keep-days")))
            Assert.True(Visible(RowOf(dialog, "keep-monthly")))

            dialog.Draft.SetPending("keep-days", 90)
            dialog.Draft.SetPending("retention", ScheduledChoiceLists.IdOf(BackupRetentionMode.Generations))

            Dim draft As ScheduledOperationDraft = ScheduledOperationEditor.ToDraft(ctx.Scheduled, dialog.Draft, startDraft)
            Assert.Equal(12, draft.KeepCount)
            Assert.Equal(90, draft.KeepDays)
        End Using
    End Sub

    <Fact>
    Public Sub Save_is_destructive_only_for_delete_and_archive_with_delete_originals()
        Using SceneLanguage.Apply("ru")
            Dim ctx As ManagerPageContext = ManagerFixture.Context("default", "sharing")
            Assert.False(ScheduledOperationEditor.Build(ctx.Scheduled, SampleOp(ScheduledAction.Copy), "").SaveIsDestructive.Invoke(New DraftValues()))
            Assert.False(ScheduledOperationEditor.Build(ctx.Scheduled, SampleOp(ScheduledAction.Move), "").SaveIsDestructive.Invoke(New DraftValues()))
            Assert.True(ScheduledOperationEditor.Build(ctx.Scheduled, SampleOp(ScheduledAction.Delete), "").SaveIsDestructive.Invoke(New DraftValues()))
            Assert.False(ScheduledOperationEditor.Build(ctx.Scheduled, SampleOp(ScheduledAction.Archive, deleteOriginals:=False), "").SaveIsDestructive.Invoke(New DraftValues()))
            Assert.True(ScheduledOperationEditor.Build(ctx.Scheduled, SampleOp(ScheduledAction.Archive, deleteOriginals:=True), "").SaveIsDestructive.Invoke(New DraftValues()))
            Assert.False(ScheduledOperationEditor.Build(ctx.Scheduled, SampleOp(ScheduledAction.FillFreeSpace), "").SaveIsDestructive.Invoke(New DraftValues()))
            Assert.False(ScheduledOperationEditor.Build(ctx.Scheduled, SampleOp(ScheduledAction.Backup), "").SaveIsDestructive.Invoke(New DraftValues()))

            ' Toggling delete-originals live in the draft flips SaveIsDestructive immediately.
            Dim archive As EditorDialog = ScheduledOperationEditor.Build(ctx.Scheduled, SampleOp(ScheduledAction.Archive, deleteOriginals:=False), "")
            Assert.False(archive.SaveIsDestructive.Invoke(archive.Draft))
            archive.Draft.SetPending("delete-originals", True)
            Assert.True(archive.SaveIsDestructive.Invoke(archive.Draft))
        End Using
    End Sub

    <Fact>
    Public Async Function Trivial_password_is_refused_under_backup_password_and_nothing_is_saved() As Task
        Using SceneLanguage.Apply("ru")
            Dim ctx As ManagerPageContext = ManagerFixture.Context("default", "sharing")
            Dim beforeCount As Integer = ctx.Engine.Snapshot().Count
            Dim dialog As EditorDialog = ScheduledOperationEditor.Build(ctx.Scheduled, SampleOp(ScheduledAction.Backup, sealed:=True), "")

            dialog.Draft.SetSecret("backup-password", MakeSecret("aaaaaaaa"))
            Dim result As DraftResult = Await dialog.Save.Invoke(dialog.Draft, CancellationToken.None)

            Assert.False(result.IsApplied)
            Assert.Contains(result.Issues, Function(i) i.RowId = "backup-password")
            Assert.Equal(beforeCount, ctx.Engine.Snapshot().Count)
        End Using
    End Function

    <Fact>
    Public Sub Interval_row_refuses_14_minutes_and_accepts_15_minutes()
        Using SceneLanguage.Apply("ru")
            Dim ctx As ManagerPageContext = ManagerFixture.Context("default", "sharing")
            Dim dialog As EditorDialog = ScheduledOperationEditor.Build(ctx.Scheduled, SampleOp(ScheduledAction.Copy), "")
            Dim interval As DurationSetting = DirectCast(RowOf(dialog, "interval"), DurationSetting)

            Assert.Equal(Localization.TF("Самый короткий интервал - {0} мин.", ScheduleMath.MinIntervalMinutes),
                         interval.Validate.Invoke(14))
            Assert.Null(interval.Validate.Invoke(15))
        End Using
    End Sub

    <Fact>
    Public Sub Backup_password_secret_row_never_exposes_a_typed_secret()
        Using SceneLanguage.Apply("ru")
            Dim ctx As ManagerPageContext = ManagerFixture.Context("default", "sharing")
            Dim dialog As EditorDialog = ScheduledOperationEditor.Build(ctx.Scheduled, SampleOp(ScheduledAction.Backup, sealed:=True), "")
            Dim secretRow As SecretSetting = DirectCast(RowOf(dialog, "backup-password"), SecretSetting)

            Assert.True(Visible(secretRow))
            dialog.Draft.SetSecret("backup-password", MakeSecret("TopSecret!99"))
            Assert.Null(dialog.Draft.Get(Of String)("backup-password"))

            For Each row As SettingBase In dialog.Groups.SelectMany(Function(g) g.Rows)
                Dim info As InfoSetting = TryCast(row, InfoSetting)
                If info IsNot Nothing AndAlso info.Value IsNot Nothing Then
                    Assert.DoesNotContain("TopSecret!99", If(info.Value.Invoke(), ""))
                End If
                Dim textRow As TextSetting = TryCast(row, TextSetting)
                If textRow IsNot Nothing AndAlso textRow.Read IsNot Nothing Then
                    Assert.DoesNotContain("TopSecret!99", If(textRow.Read.Invoke(), ""))
                End If
            Next
        End Using
    End Sub

    ' ---- 14-E resource, Drive and preview facts -----------------------------------------------------------

    <Fact>
    Public Async Function Choosing_resource_picker_reveals_group_and_displays_resource_name() As Task
        Using SceneLanguage.Apply("ru")
            Dim ctx As ManagerPageContext = ManagerFixture.Context("default", "sharing")
            Dim startOp As ScheduledOperation = SampleOp(ScheduledAction.Copy)
            Dim startDraft As ScheduledOperationDraft = ScheduledOperationDraft.FromOperation(startOp)
            Dim dialog As EditorDialog = ScheduledOperationEditor.Build(ctx.Scheduled, startOp, "")

            Dim srcRow = DirectCast(RowOf(dialog, "source"), PickSetting(Of ScheduledLocation))
            Dim resPicker = srcRow.Pickers.Single(Function(p) p.Id = "resource")
            Dim fakeSession As New FakeEditorSession(dialog.Draft)

            Dim picked As ScheduledLocation = Await resPicker.Pick.Invoke(fakeSession, startOp.Source)
            Assert.NotNull(picked)
            Assert.Equal(ScheduledLocationKind.Resource, picked.Kind)
            Assert.Contains("source-resource", fakeSession.Revealed)

            dialog.Draft.SetPending("source", picked)
            Assert.True(GroupOf(dialog, "source-resource").OpenWhen.Invoke().GetValueOrDefault())
            Assert.Contains("NAS SFTP", srcRow.Display.Invoke(picked))

            dialog.Draft.SetPending("source-resource-folder", "/photos/2026")
            Dim after As ScheduledOperationDraft = ScheduledOperationEditor.ToDraft(ctx.Scheduled, dialog.Draft, startDraft)
            Assert.Equal(ScheduledLocationKind.Resource, after.Source.Kind)
            Assert.Equal("res-nas-sftp", after.Source.ResourceId)
            Assert.Equal("/photos/2026", after.Source.Path)
        End Using
    End Function

    <Fact>
    Public Sub Empty_offered_resources_show_absent_row_and_hide_pick_and_folder()
        Using SceneLanguage.Apply("ru")
            Dim ctx As ManagerPageContext = ManagerFixture.Context("resource-empty", "sharing")
            Dim dialog As EditorDialog = ScheduledOperationEditor.Build(ctx.Scheduled, SampleOp(ScheduledAction.Copy), "")

            Dim noneRow = DirectCast(RowOf(dialog, "source-resource-none"), StateSetting)
            Assert.True(Visible(noneRow))
            Assert.Equal(PartState.Absent, noneRow.State.Invoke().State)
            Assert.False(Visible(RowOf(dialog, "source-resource-pick")))
            Assert.False(Visible(RowOf(dialog, "source-resource-folder")))
        End Using
    End Sub

    <Fact>
    Public Sub Drive_group_hidden_when_signed_out_unless_side_is_already_drive()
        Using SceneLanguage.Apply("ru")
            Dim ctx As ManagerPageContext = ManagerFixture.Context("default", "sharing")
            ctx.Scheduled.ReadDriveSignedIn = Function() False

            Dim plainDialog As EditorDialog = ScheduledOperationEditor.Build(ctx.Scheduled, SampleOp(ScheduledAction.Copy), "")
            Assert.False(Visible(GroupOf(plainDialog, "source-drive")))
            Assert.False(Visible(GroupOf(plainDialog, "destination-drive")))

            Dim existingDrive As ScheduledOperation = SampleOp(ScheduledAction.Copy)
            existingDrive.Destination = ScheduledLocationEditor.WithDrive(New ScheduledDriveChoice("dev-unlisted", "Old tablet", "", "Old tablet"))
            Dim driveDialog As EditorDialog = ScheduledOperationEditor.Build(ctx.Scheduled, existingDrive, "")
            Assert.True(Visible(GroupOf(driveDialog, "destination-drive")))
            Assert.True(GroupOf(driveDialog, "destination-drive").OpenWhen.Invoke().GetValueOrDefault())

            Dim pickRow = DirectCast(RowOf(driveDialog, "destination-drive-pick"), ChoiceSetting)
            Assert.Contains(pickRow.Choices.Invoke(), Function(c) c.Id.Contains("dev-unlisted"))
        End Using
    End Sub

    <Fact>
    Public Async Function Preview_command_handles_all_outcomes_busy_cap_and_cancellation() As Task
        Using SceneLanguage.Apply("ru")
            ' 1. Files outcome over 200 lines -> capped at 200, truncated mark visible, busy disabled reason while running.
            Dim ctx As ManagerPageContext = ManagerFixture.Context("default", "sharing")
            Dim gate As New TaskCompletionSource(Of ScheduledPreviewOutcome)()
            ctx.Scheduled.RunScheduledPreview = Function(draft, basis, ct) gate.Task

            Dim holder As New ScheduledEditorSides.PreviewHolder()
            Dim dialog As EditorDialog = ScheduledOperationEditor.Build(ctx.Scheduled, SampleOp(ScheduledAction.Copy), "", holder)
            Dim cmd As EditorCommand = dialog.Commands.Single(Function(c) c.Id = "preview")
            Dim session As New FakeEditorSession(dialog.Draft)

            Assert.False(Visible(GroupOf(dialog, "preview")))
            Dim runningTask As Task = cmd.Run.Invoke(session)
            Assert.Equal(Localization.T("Считаем файлы.."), cmd.DisabledReason.Invoke(dialog.Draft))
            Assert.True(Visible(GroupOf(dialog, "preview")))

            Dim bigPreview As New ScheduledPreview With {
                .WouldAct = 250, .WouldSkip = 5, .Bytes = 50L * 1024L * 1024L, .Truncated = False}
            For i As Integer = 1 To 220
                bigPreview.Lines.Add("C:\Fixture\Source\file_" & i.ToString() & ".jpg")
            Next
            gate.SetResult(New ScheduledPreviewOutcome(ScheduledPreviewKind.Files, bigPreview, Nothing))
            Await runningTask

            Assert.Null(cmd.DisabledReason.Invoke(dialog.Draft))
            Dim summary = DirectCast(RowOf(dialog, "preview-summary"), InfoSetting)
            Assert.Equal(Tone.Neutral, summary.Tone.Invoke())
            Assert.Equal(Localization.TF("Будет обработано файлов: {0}; будет пропущено: {1}; всего {2} МБ.", 250, 5, 50),
                         summary.Value.Invoke())
            Dim previewRow = Assert.IsType(Of ListSetting)(RowOf(dialog, "preview-list"))
            Assert.Equal(8, previewRow.MaxRows)
            Assert.True(Visible(previewRow))
            Assert.Equal(ScheduledExecutor.PreviewLineCap, holder.Lines().Count)
            Assert.True(Visible(RowOf(dialog, "preview-truncated")))

            ' 2. Problem outcome -> Warning tone.
            ctx.Scheduled.RunScheduledPreview = Function(draft, basis, ct)
                                          Dim p As New ScheduledPreview With {.Problem = New SideProblem(SideProblemKind.Unreachable, "C:\missing")}
                                          Return Task.FromResult(New ScheduledPreviewOutcome(ScheduledPreviewKind.Problem, p, Nothing))
                                      End Function
            Await cmd.Run.Invoke(session)
            Assert.Equal(Tone.Warning, summary.Tone.Invoke())
            Assert.Equal(Localization.TF("Папка недоступна: {0}", "C:\missing"), summary.Value.Invoke())

            ' 3. DriveSource outcome -> exact sentence.
            ctx.Scheduled.RunScheduledPreview = Function(draft, basis, ct)
                                          Return Task.FromResult(New ScheduledPreviewOutcome(ScheduledPreviewKind.DriveSource, New ScheduledPreview With {.DriveSource = True}, Nothing))
                                      End Function
            Await cmd.Run.Invoke(session)
            Assert.Equal(Localization.T("Что придёт через Google Drive, станет известно при запуске."), summary.Value.Invoke())

            ' 4. Failed outcome -> Danger tone.
            ctx.Scheduled.RunScheduledPreview = Function(draft, basis, ct)
                                          Return Task.FromResult(New ScheduledPreviewOutcome(ScheduledPreviewKind.Failed, Nothing, Nothing))
                                      End Function
            Await cmd.Run.Invoke(session)
            Assert.Equal(Tone.Danger, summary.Tone.Invoke())
            Assert.Equal(Localization.T("Не удалось получить список."), summary.Value.Invoke())

            ' 5. Issues outcome -> Notify with first issue and preview group hidden.
            ctx.Scheduled.RunScheduledPreview = Function(draft, basis, ct)
                                          Dim issues As IReadOnlyList(Of ScheduledIssue) = {New ScheduledIssue(ScheduledIssueCode.SourceMissing)}
                                          Return Task.FromResult(New ScheduledPreviewOutcome(ScheduledPreviewKind.Issues, Nothing, issues))
                                      End Function
            Await cmd.Run.Invoke(session)
            Assert.False(Visible(GroupOf(dialog, "preview")))
            Assert.Single(session.Notices)
            Assert.Equal(Tone.Warning, session.Notices(0).Item2)

            ' 6. Cancelled session -> preview group stays hidden.
            Using cts As New CancellationTokenSource()
                cts.Cancel()
                Dim cancelledSession As New FakeEditorSession(dialog.Draft, cts.Token)
                ctx.Scheduled.RunScheduledPreview = Function(draft, basis, ct)
                                              Return Task.FromResult(New ScheduledPreviewOutcome(ScheduledPreviewKind.Cancelled, Nothing, Nothing))
                                          End Function
                Await cmd.Run.Invoke(cancelledSession)
                Assert.False(Visible(GroupOf(dialog, "preview")))
            End Using
        End Using
    End Function

    <Theory>
    <InlineData(CInt(ScheduledAction.FillFreeSpace), True)>
    <InlineData(CInt(ScheduledAction.Backup), True)>
    <InlineData(CInt(ScheduledAction.Copy), False)>
    <InlineData(CInt(ScheduledAction.Move), False)>
    <InlineData(CInt(ScheduledAction.Delete), False)>
    <InlineData(CInt(ScheduledAction.Archive), False)>
    Public Sub Preview_command_is_disabled_with_reason_for_fill_and_backup(actionValue As Integer, expectDisabled As Boolean)
        Using SceneLanguage.Apply("ru")
            Dim action As ScheduledAction = CType(actionValue, ScheduledAction)
            Dim ctx As ManagerPageContext = ManagerFixture.Context("default", "sharing")
            Dim dialog As EditorDialog = ScheduledOperationEditor.Build(ctx.Scheduled, SampleOp(action), "")
            Dim cmd As EditorCommand = dialog.Commands.Single(Function(c) c.Id = "preview")
            Dim reason As String = cmd.DisabledReason.Invoke(dialog.Draft)

            If expectDisabled Then
                Assert.Equal(Localization.T("Для этого действия предпросмотр не предусмотрен."), reason)
            Else
                Assert.Null(reason)
            End If
        End Using
    End Sub

    <Theory>
    <InlineData("resource-side")>
    <InlineData("drive-side")>
    <InlineData("preview")>
    Public Sub Scheduled_operation_help_anchors_resolve_to_declared_sections(anchor As String)
        Dim map As Global.fmsl.ContextHelp.HelpMap = FixtureHost.RepositoryHelpMap()
        Assert.True(Global.fmsl.ContextHelp.HasTarget(map, "scheduled-operation", anchor))
        Assert.Equal("ru/scheduled-operation.html#" & anchor,
                     Global.fmsl.ContextHelp.Resolve("scheduled-operation", "ru", anchor))
    End Sub

End Class
