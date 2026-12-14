Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks
Imports Sza.UiKit.Model

''' <summary>Guided local scheduled backup restore dialogs (picker D5, progress D2, completion report D3;
''' ticket FMSWIN-0824).</summary>
Friend NotInheritable Class ScheduledBackupRestoreDialog

    Private Sub New()
    End Sub

    Friend Shared Function BuildPicker(ctx As ManagerPageContext, op As ScheduledOperation,
                                       scan As ScheduledBackupScanResult,
                                       Optional preferredFileName As String = "",
                                       Optional initialTarget As String = "",
                                       Optional onAccepted As Action(Of ScheduledBackupCopy, String) = Nothing) As EditorDialog
        Dim d As New DraftValues()
        Dim fileDoPresent As Boolean = ctx.CreateVolumeProbe().FileDoPresent()
        Dim hasCopies As Boolean = scan IsNot Nothing AndAlso scan.Copies.Count > 0
        Dim initialCopyName As String = If(hasCopies, ScheduledBackupCopies.MatchPreferredFileName(scan.Copies, preferredFileName), "")
        Dim initialTargetText As String = If(initialTarget, "")

        Dim chosenCopy As Func(Of DraftValues, ScheduledBackupCopy) =
            Function(values)
                If Not hasCopies Then Return Nothing
                Dim selectedName As String = If(values IsNot Nothing AndAlso values.IsChanged("restore-copy"),
                                                values.Get(Of String)("restore-copy"),
                                                initialCopyName)
                If String.IsNullOrEmpty(selectedName) Then Return scan.Copies(0)
                Return scan.Copies.FirstOrDefault(
                    Function(c) String.Equals(c.FileName, selectedName, StringComparison.OrdinalIgnoreCase))
            End Function

        Dim targetText As Func(Of DraftValues, String) =
            Function(values)
                If values IsNot Nothing AndAlso values.IsChanged("restore-target") Then
                    Return If(values.Get(Of String)("restore-target"), "").Trim()
                End If
                Return initialTargetText.Trim()
            End Function

        Dim copyChoices As Func(Of ChoiceItem()) =
            Function()
                If Not hasCopies Then Return Array.Empty(Of ChoiceItem)()
                Return scan.Copies.Select(
                    Function(c) New ChoiceItem(c.FileName, c.DisplayTitle()) With {
                        .Description = Localization.LtrValue(c.FileName)}).ToArray()
            End Function

        Dim emptyMessage As Func(Of String) =
            Function() ScheduledBackupRestoreText.EmptyStateMessage(scan, op)
        Dim hasScanError As Boolean = scan IsNot Nothing AndAlso Not String.IsNullOrEmpty(scan.ScanErrorCode)

        Dim sourceGroup As New SettingGroup("restore-source", Localization.T("Резервная копия")) With {
            .InitiallyOpen = True,
            .Flow = GroupFlow.OneColumn,
            .Rows = New SettingBase() {
                New InfoSetting("restore-operation", Localization.T("Операция")) With {
                    .Value = Function() If(op IsNot Nothing, op.DisplayName(), "-")},
                New InfoSetting("restore-source-folder", Localization.T("Исходная папка")) With {
                    .IsData = True,
                    .Value = Function() If(op IsNot Nothing AndAlso op.Source IsNot Nothing, Localization.LtrValue(op.Source.Describe()), "-")},
                New InfoSetting("restore-backup-folder", Localization.T("Папка с копиями")) With {
                    .IsData = True,
                    .Value = Function() Localization.LtrValue(If(Not String.IsNullOrEmpty(scan?.DestinationFolder), scan.DestinationFolder, If(op?.Destination?.Path, "")))},
                New StateSetting("restore-empty", Localization.T("Доступные копии")) With {
                    .VisibleWhen = Function() Not hasCopies,
                    .State = Function() If(hasScanError, Availability.Broken(emptyMessage(), Nothing), Availability.Absent),
                    .Text = emptyMessage,
                    .Tone = Function() If(hasScanError, Tone.Danger, Tone.Warning)},
                New ChoiceSetting("restore-copy", Localization.T("Выберите копию")) With {
                    .VisibleWhen = Function() hasCopies,
                    .Style = If(hasCopies AndAlso scan.Copies.Count <= 8, ChoiceStyle.Radio, ChoiceStyle.DropDown),
                    .Read = Function() initialCopyName,
                    .Choices = copyChoices},
                New StateSetting("restore-filedo", Localization.T("Компонент FileDO")) With {
                    .VisibleWhen = Function() hasCopies AndAlso Not fileDoPresent,
                    .State = Function() Availability.Broken(Localization.T("Для этой операции требуется FileDO. Установите компонент FileDO."), Nothing),
                    .Text = Function() Localization.T("Для этой операции требуется FileDO. Установите компонент FileDO."),
                    .Tone = Function() Tone.Danger}}}

        Dim targetGroup As New SettingGroup("restore-target-group", Localization.T("Куда восстановить")) With {
            .InitiallyOpen = True,
            .Flow = GroupFlow.OneColumn,
            .VisibleWhen = Function() hasCopies,
            .Rows = New SettingBase() {
                New PathSetting("restore-target", Localization.T("Новая или пустая папка")) With {
                    .PathKind = PathKind.Folder,
                    .MustExist = False,
                    .Read = Function() initialTargetText,
                    .Description = Localization.T("Выберите пустую локальную папку или введите путь к новой папке. Существующие файлы и исходная рабочая папка не затрагиваются.")}}}

        Dim summaryGroup As New SettingGroup("restore-summary-group", Localization.T("Сводка перед восстановлением")) With {
            .InitiallyOpen = True,
            .Flow = GroupFlow.OneColumn,
            .VisibleWhen = Function() hasCopies,
            .Rows = New SettingBase() {
                New InfoSetting("restore-summary-copy", Localization.T("Выбранная копия")) With {
                    .Value = Function()
                                 Dim c As ScheduledBackupCopy = chosenCopy(d)
                                 If c Is Nothing Then Return "-"
                                 Return Localization.TF("{0} ({1})", c.DisplayTitle(), Localization.LtrValue(c.FileName))
                             End Function},
                New InfoSetting("restore-summary-target", Localization.T("Папка назначения")) With {
                    .IsData = True,
                    .Value = Function()
                                 Dim t As String = targetText(d)
                                 If t.Length = 0 Then Return Localization.T("Не выбрана")
                                 Return Localization.LtrValue(t)
                             End Function},
                New InfoSetting("restore-summary-safety", Localization.T("Безопасность")) With {
                    .Value = Function() Localization.T("Файлы будут восстановлены в выбранную папку. Исходная рабочая папка и сама резервная копия останутся без изменений.")}}}

        Dim canRestore As Boolean = hasCopies AndAlso fileDoPresent
        Dim validateAndCheck As Func(Of DraftValues, BackupRestoreValidationResult) =
            Function(values)
                Dim c As ScheduledBackupCopy = chosenCopy(values)
                Dim t As String = targetText(values)
                Return ctx.ValidateBackupRestore(op, c, t)
            End Function

        Dim refusalOf As Func(Of BackupRestoreValidationResult, ScheduledBackupCopy, String, DraftResult) =
            Function(check, c, rawTarget)
                Dim msg As String = ScheduledBackupRestoreText.FailureMessage(check.Code, rawTarget, If(c?.FileName, ""))
                Dim rowId As String = If(String.IsNullOrEmpty(check.RowId), Nothing, check.RowId)
                Return DraftResult.Refused(msg, rowId)
            End Function

        Return New EditorDialog("scheduled-backup-restore", Localization.T("Восстановление резервной копии"),
                                New SettingGroup() {sourceGroup, targetGroup, summaryGroup},
                                Function(values, ct)
                                    Dim c As ScheduledBackupCopy = chosenCopy(values)
                                    Dim t As String = targetText(values)
                                    Dim check As BackupRestoreValidationResult = validateAndCheck(values)
                                    If Not check.Ok Then Return Task.FromResult(refusalOf(check, c, t))
                                    onAccepted?.Invoke(c, check.CanonicalTarget)
                                    Return Task.FromResult(DraftResult.Applied)
                                End Function) With {
            .Draft = d,
            .Width = DialogWidth.Medium,
            .Flow = GroupFlow.OneColumn,
            .Resizable = True,
            .HelpSurface = "scheduled-manager",
            .InitialFocus = If(hasCopies, "restore-target", Nothing),
            .Validate = Function(values)
                            Dim c As ScheduledBackupCopy = chosenCopy(values)
                            Dim t As String = targetText(values)
                            Dim check As BackupRestoreValidationResult = validateAndCheck(values)
                            If Not check.Ok Then Return refusalOf(check, c, t)
                            Return DraftResult.Applied
                        End Function,
            .Answers = New DialogAnswer() {
                New DialogAnswer("cancel", Localization.T("Отмена"), AnswerRole.Cancel) With {.IsDefault = Not canRestore},
                New DialogAnswer("restore", Localization.T("Восстановить копию"), AnswerRole.Affirmative) With {
                    .Glyph = "action.unarchive",
                    .Enabled = canRestore,
                    .IsDefault = canRestore}}}
    End Function

    Friend Shared Function BuildProgress(ctx As ManagerPageContext, op As ScheduledOperation,
                                         copy As ScheduledBackupCopy, targetFolder As String,
                                         Optional probeFailure As JobResult = Nothing) As ProgressDialog
        Dim copyTitle As String = If(copy IsNot Nothing, copy.DisplayTitle(), "")
        Dim archiveName As String = If(copy?.FileName, "")
        Return New ProgressDialog("scheduled-backup-restore-run", Localization.T("Восстановление резервной копии"),
            Async Function(sink, ct)
                Dim res As BackupRestoreRunResult = Await ctx.RunBackupRestoreAsync(
                    op, copy, targetFolder,
                    Sub(stageIdx, frac, detail)
                        sink.Stage(stageIdx)
                        sink.Report(frac, detail)
                    End Sub,
                    ct)
                If res Is Nothing Then
                    Return JobResult.Failed(ScheduledBackupRestoreText.FailureMessage(BackupRestoreFailureCode.RestoreFailed, targetFolder, archiveName))
                End If
                If res.Code = BackupRestoreFailureCode.Cancelled Then
                    Return JobResult.Cancelled
                End If
                If Not res.IsSuccess Then
                    Return JobResult.Failed(ScheduledBackupRestoreText.FailureMessage(res.Code, targetFolder, archiveName), res.CanRetry)
                End If
                Return JobResult.Done(Localization.T("Резервная копия успешно восстановлена."), BuildSuccessReport(ctx, op, copy, res))
            End Function) With {
            .Subject = Localization.TF("{0} -> {1}", copyTitle, Localization.LtrValue(targetFolder)),
            .Stages = New String() {
                Localization.T("Проверка архива и папки назначения"),
                Localization.T("Восстановление файлов")},
            .CanCancel = True,
            .CloseWhenDone = False,
            .HelpSurface = "scheduled-manager",
            .ProbeFailure = probeFailure}
    End Function

    Friend Shared Function BuildSuccessReport(ctx As ManagerPageContext, op As ScheduledOperation,
                                              copy As ScheduledBackupCopy, result As BackupRestoreRunResult) As ReportDialog
        Dim opTitle As String = If(op IsNot Nothing, op.DisplayName(), Localization.T("Резервная копия"))
        Dim lines As New List(Of ReportLine)()
        If copy IsNot Nothing Then
            lines.Add(New ReportLine(Localization.T("Восстановленная копия"), copy.DisplayTitle()))
        End If
        Dim targetPath As String = If(result?.TargetFolder, "")
        lines.Add(New ReportLine(Localization.T("Папка назначения"), Localization.LtrValue(targetPath)))
        If result IsNot Nothing AndAlso result.FilesRestored.HasValue Then
            lines.Add(New ReportLine(Localization.T("Восстановлено файлов"), ScheduledText.FileCountText(result.FilesRestored.Value)))
        End If
        If result IsNot Nothing AndAlso result.BytesRestored.HasValue Then
            lines.Add(New ReportLine(Localization.T("Размер"), ScheduledBackupRestoreText.SizeText(result.BytesRestored.Value)))
        End If
        lines.Add(New ReportLine(Localization.T("Исходная папка"), Localization.T("Без изменений")) With {.Tone = Tone.Ok})

        Return New ReportDialog("scheduled-backup-restore-result", Localization.T("Восстановление резервной копии"),
                                Localization.T("Резервная копия успешно восстановлена.")) With {
            .Severity = Tone.Ok,
            .HelpSurface = "scheduled-manager",
            .Sections = New ReportSection() {New ReportSection(opTitle, lines.ToArray())},
            .Commands = New KitCommand() {
                New KitCommand("scheduledRestoreOpenFolder", Localization.T("Открыть папку"),
                    Function(c) ctx.OpenRestoredFolderAsync(targetPath, c.Session)) With {
                    .Glyph = "content.folder"}}}
    End Function

End Class
