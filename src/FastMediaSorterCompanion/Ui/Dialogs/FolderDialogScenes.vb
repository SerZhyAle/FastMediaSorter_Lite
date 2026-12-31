Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Linq
Imports System.Threading.Tasks
Imports Sza.UiKit.Model

''' <summary>The dialogs of the sharing pages, built over fixture data for the probe, capture and timing runs.</summary>
Friend NotInheritable Class FolderDialogScenes

    Private Sub New()
    End Sub

    Private Const FixtureWorkMilliseconds As Integer = 2000

    Friend Shared Function All(ctx As ManagerPageContext) As DialogScene()
        Return New DialogScene() {
            New DialogScene("server-enable", "share-main", Function(state) ServerEnableCommand.Question()),
            New DialogScene("server-enable-run", "share-main",
                            Function(state) ServerEnableRun(state)) With {
                .States = New String() {"default", "failed"}},
            New DialogScene("resource-params", "share-main", Function(state) ResourceEditor(ctx, state)) With {
                .States = New String() {"add", "edit", "invalid"}},
            New DialogScene("folders-remove", "share-main",
                            Function(state) FoldersPage.RemoveQuestion(ctx, FixtureRow(ctx))),
            New DialogScene("folders-untick-last", "share-main",
                            Function(state) FoldersPage.UntickLastQuestion(FixtureRow(ctx))),
            New DialogScene("folders-network-notice", "share-main",
                            Function(state) ResourceParamsDialog.NetworkNotice()),
            New DialogScene("folder-proposal", "share-main",
                            Function(state) FolderProposalDialog.Create(FixtureRow(ctx).HostPath)),
            New DialogScene("firewall-repair", "share-main",
                            Function(state) FirewallRepairDialog(ctx, state)) With {
                .States = New String() {"service", "user"}},
            New DialogScene("firewall-repair-run", "share-main",
                            Function(state) FirewallRepairRun(ctx, state)) With {
                .States = New String() {"default", "failed"}},
            New DialogScene("disk-options", "share-main",
                            Function(state) DiskEditor(ctx, state)) With {
                .States = New String() {"add", "open", "open-encrypted", "key"}},
            New DialogScene("mounted-disk", "share-main",
                            Function(state) MountedDiskDialog.Create(FixtureDrives(state))) With {
                .States = New String() {"default", "empty"}},
            New DialogScene("disk-close", "share-main", Function(state) DisksPage.Question("disk-close")),
            New DialogScene("disk-force-close", "share-main", Function(state) DisksPage.Question("disk-force-close")),
            New DialogScene("disk-remove", "share-main", Function(state) DisksPage.Question("disk-remove")),
            New DialogScene("disk-autostart-on", "share-main", Function(state) DisksPage.Question("disk-autostart-on")),
            New DialogScene("disk-autostart-off", "share-main", Function(state) DisksPage.Question("disk-autostart-off")),
            New DialogScene("disk-repair-state", "share-main", Function(state) DisksPage.RepairStateQuestion()),
            New DialogScene("disk-open-failed", "share-main",
                            Function(state) DiskOptionsDialog.OpenFailedNotice(
                                Localization.T("Диск уже смонтирован в FileDO. Размонтируйте его в менеджере дисков FileDO и повторите."))),
            New DialogScene("disk-manager", "share-main",
                            Function(state) DisksPage.ManagerNotice(
                                If(String.Equals(state, "absent", StringComparison.Ordinal),
                                   FileDoLaunchResult.NotFound, FileDoLaunchResult.Failed))) With {
                .States = New String() {"failed", "absent"}},
            New DialogScene("folder-access-grant", "share-main",
                            Function(state) FolderAccessDialogs.Create(RootGrantQuestion())),
            New DialogScene("folder-access-subtree", "share-main",
                            Function(state) FolderAccessDialogs.Create(SubtreeGrantQuestion())),
            New DialogScene(ExternalControlElementIds.OfferedAddDrive, OfferedFoldersPage.WindowId,
                            Function(state) OfferedFoldersPage.AddDriveDialog(ctx.OfferedFolders)),
            New DialogScene(ExternalControlElementIds.OfferedAddFolder, OfferedFoldersPage.WindowId,
                            Function(state) OfferedFoldersPage.AddFolderDialog(ctx.OfferedFolders)),
            New DialogScene(ExternalControlKeys.OfferedRename, OfferedFoldersPage.WindowId,
                            Function(state) OfferedFoldersPage.RenameDialog(ctx.OfferedFolders,
                                New PersonalOfferedEntry With {.HostPath = FixtureRow(ctx).HostPath, .Name = FixtureRow(ctx).Name}))}
    End Function

    ''' <summary>«edit» opens the editor over a listed folder, «invalid» adds a folder that is already listed, every
    ''' other state adds a new one.</summary>
    Private Shared Function ResourceEditor(ctx As ManagerPageContext, state As String) As EditorDialog
        If String.Equals(state, "edit", StringComparison.Ordinal) Then
            Return ResourceParamsDialog.Create(ctx, FixtureRow(ctx), ResourceParamsMode.Edit)
        End If
        Dim prefill As String = If(String.Equals(state, "invalid", StringComparison.Ordinal), FixtureRow(ctx).HostPath, "")
        Return ResourceParamsDialog.Create(ctx, Nothing, ResourceParamsMode.Add, prefill)
    End Function

    ''' <summary>The first listed folder; a made-up one when the context lists none.</summary>
    Private Shared Function FixtureRow(ctx As ManagerPageContext) As FolderRow
        Dim rows As IReadOnlyList(Of FolderRow) = ctx.Folders.Rows
        If rows.Count > 0 Then Return rows(0)
        Return New FolderRow With {.HostPath = "D:\Photos", .Name = "Photos", .Served = True,
                                   .Params = New ShareRootParams With {.Profile = "photo_storage"}}
    End Function

    Private Shared Function FirewallRepairDialog(ctx As ManagerPageContext, state As String) As QuestionDialog
        Dim isService As Boolean = String.Equals(state, "service", StringComparison.Ordinal)
        Dim port As Integer = If(ctx.Internet.ListenPort > 0, ctx.Internet.ListenPort, 2222)
        Dim probeCtx As New ManagerPageContext With {
            .Firewall = New FirewallRepair(Function() isService, Nothing, Nothing, Nothing)}
        Return InternetPage.RepairQuestion(probeCtx, port)
    End Function

    ''' <summary>The «failed» state also declares its failure, so the probe and capture draw it with no job.</summary>
    Private Shared Function FirewallRepairRun(ctx As ManagerPageContext, state As String) As ProgressDialog
        Dim dialog As ProgressDialog = InternetPage.RepairJob(ctx, FixtureFirewallAttempt(state))
        If String.Equals(state, "failed", StringComparison.Ordinal) Then
            dialog.ProbeFailure = InternetPage.RepairJobOf(FixtureFirewallFailure())
        End If
        Return dialog
    End Function

    Private Shared Function FixtureFirewallFailure() As FirewallRepairOutcome
        Return New FirewallRepairOutcome(FirewallRepairKind.Failed,
                                         Localization.T("Не удалось открыть порт в брандмауэре Windows."))
    End Function

    Private Shared Function FixtureFirewallAttempt(state As String) As Func(Of Task(Of FirewallRepairOutcome))
        If String.Equals(state, "failed", StringComparison.Ordinal) Then
            Return Function() Task.FromResult(FixtureFirewallFailure())
        End If
        Return Async Function()
                   Await Task.Delay(FixtureWorkMilliseconds)
                   Return New FirewallRepairOutcome(FirewallRepairKind.Done, "")
               End Function
    End Function

    Private Shared Function DiskEditor(ctx As ManagerPageContext, state As String) As EditorDialog
        Dim mode As DiskOptionsMode = DiskOptionsMode.Add
        Dim encrypted As Boolean = False
        Select Case state
            Case "open"
                mode = DiskOptionsMode.Open
            Case "open-encrypted"
                mode = DiskOptionsMode.Open
                encrypted = True
            Case "key"
                mode = DiskOptionsMode.Key
                encrypted = True
        End Select
        Dim disk As New SharedDisk With {
            .ContainerId = "disk-1",
            .ContainerPath = "D:\Vaults\Archive.fdd",
            .RootName = "Archive",
            .State = "closed",
            .Holder = "none",
            .Encrypted = encrypted}
        Return DiskOptionsDialog.Create(ctx, mode, disk)
    End Function

    Private Shared Function FixtureDrives(state As String) As Func(Of IReadOnlyList(Of MountedDrive))
        If String.Equals(state, "empty", StringComparison.Ordinal) Then
            Return Function() Array.Empty(Of MountedDrive)()
        End If
        Return Function() New MountedDrive() {
            New MountedDrive("E:\", Function() "Archive"),
            New MountedDrive("F:\", Function() "Work")}
    End Function

    Friend Shared Function RootGrantQuestion() As FolderAccessQuestion
        Dim paths As String() = {"D:\Photos", "\\nas\video"}
        Return New FolderAccessQuestion With {
            .Kind = FolderAccessQuestionKind.RootGrant,
            .Prompt = HostingText.GrantNeededPrompt(String.Join(Environment.NewLine, paths)),
            .Paths = paths}
    End Function

    Friend Shared Function SubtreeGrantQuestion() As FolderAccessQuestion
        Dim paths As List(Of String) = Enumerable.Range(1, 14).
            Select(Function(i) "D:\Photos\Album-" & i.ToString("D2")).ToList()
        Return New FolderAccessQuestion With {
            .Kind = FolderAccessQuestionKind.SubtreeGrant,
            .Prompt = HostingText.SubtreeGrantPrompt(FolderAccessPreflight.FolderListForPrompt(paths)),
            .Paths = paths.ToArray()}
    End Function

    ''' <summary>The «failed» state also declares its failure, so the probe and capture draw it with no job.</summary>
    Private Shared Function ServerEnableRun(state As String) As ProgressDialog
        Dim dialog As ProgressDialog = ServerEnableCommand.EnableJob(FixtureAttempt(state))
        If String.Equals(state, "failed", StringComparison.Ordinal) Then
            dialog.ProbeFailure = ServerEnableCommand.JobOf(
                ServerEnableOutcome.From(ServerFeatures.EnableResult.Declined))
        End If
        Return dialog
    End Function

    ''' <summary>Stands in for the elevated step, which a scene must never run: «failed» ends as a declined prompt,
    ''' every other state stays at work for a moment and then succeeds. It has to end by itself: a running dialog
    ''' without a cancel answer refuses to be closed.</summary>
    Private Shared Function FixtureAttempt(state As String) As Func(Of Task(Of ServerEnableOutcome))
        If String.Equals(state, "failed", StringComparison.Ordinal) Then
            Return Function() Task.FromResult(ServerEnableOutcome.From(ServerFeatures.EnableResult.Declined))
        End If
        Return Async Function()
                   Await Task.Delay(FixtureWorkMilliseconds)
                   Return ServerEnableOutcome.From(ServerFeatures.EnableResult.Enabled)
               End Function
    End Function

End Class
