Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Threading.Tasks
Imports Sza.UiKit.Model

''' <summary>D6 `mounted-disk`: pick an already-mounted drive root to hand to D5 resource add (structure/sm-folders.md 5.3).</summary>
Friend NotInheritable Class MountedDiskDialog

    Private Sub New()
    End Sub

    Friend Shared Async Function OpenAsync(session As IPageSession, ctx As ManagerPageContext) As Task
        If session Is Nothing Then Return
        Dim outcome As DialogOutcome = Await session.ShowAsync(Create(ctx.MountedDrivesLoader))
        If outcome Is Nothing OrElse Not outcome.IsAffirmative OrElse String.IsNullOrEmpty(outcome.Picked) Then Return
        Await ResourceParamsDialog.OpenAsync(session, ctx, Nothing, ResourceParamsMode.Add, prefill:=outcome.Picked)
    End Function

    Friend Shared Function Create(Optional loadDrives As Func(Of IReadOnlyList(Of MountedDrive)) = Nothing) As PickerDialog
        Dim load As Func(Of System.Threading.CancellationToken, Task(Of IReadOnlyList(Of MountedDrive)))
        If loadDrives IsNot Nothing Then
            load = Function(ct) Task.FromResult(loadDrives())
        Else
            load = Function(ct) Task.Run(Function() MountedDrives.List(), ct)
        End If
        Dim candidates As New ListSpec(Of MountedDrive)(
            "mounted-disk.list",
            Function(d) d.Name,
            load) With {
            .MultiSelect = False,
            .Filter = False,
            .Sizing = ColumnSizing.Computed,
            .Empty = Function() New EmptyState(Localization.T("Нет готовых дисков.")) With {
                .Detail = Localization.T("Выберите диск, который уже смонтирован в Windows, например .fdd, открытый в FileDO. Его корень добавится в список папок.")},
            .Columns = New ListColumn(Of MountedDrive)() {
                New ListColumn(Of MountedDrive)("drive", Localization.T("Диск"), Function(d) d.Name) With {
                    .MinWidth = 60, .Weight = 0, .Required = True},
                New ListColumn(Of MountedDrive)("label", Localization.T("Метка тома"), Function(d) d.VolumeLabel) With {
                    .MinWidth = 140, .Weight = 1, .Priority = 1, .Trim = ColumnTrim.End}}}

        Return New PickerDialog("mounted-disk", Localization.T("Смонтированный диск"), PickerKind.Candidates) With {
            .Width = DialogWidth.Narrow,
            .HelpSurface = "share-disks",
            .Candidates = candidates,
            .Answers = New DialogAnswer() {
                New DialogAnswer("cancel", Localization.T("Отмена"), AnswerRole.Cancel),
                New DialogAnswer("add", Localization.T("Добавить"), AnswerRole.Affirmative) With {.IsDefault = True}}}
    End Function

End Class
