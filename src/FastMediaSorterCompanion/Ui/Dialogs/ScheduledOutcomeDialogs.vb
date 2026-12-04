Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports Sza.UiKit.Model

''' <summary>D3 outcomes of structure/sm-scheduled.md 7.3, 7.4, 7.6 (ticket FMSWIN-0403, slice 14-F).
''' One answer «Закрыть» (the frame's default).</summary>
Friend NotInheritable Class ScheduledOutcomeDialogs

    Private Sub New()
    End Sub

    Friend Shared Function ImportResult(result As ScheduledImportResult) As ReportDialog
        Dim title As String = Localization.T("Импорт операций по расписанию")
        If result Is Nothing OrElse Not result.Readable Then
            Return New ReportDialog("scheduled-import-result", title,
                                    Localization.T("Импорт не удался: файл не читается как экспорт операций по расписанию.")) With {
                .Severity = Tone.Danger}
        End If
        Return New ReportDialog("scheduled-import-result", title,
                                Localization.TF("Импортировано операций: {0}. Не импортировано: {1}.", result.Imported, result.NotImported)) With {
            .Severity = If(result.NotImported = 0, Tone.Info, Tone.Warning)}
    End Function

    Friend Shared Function ExportFailed() As ReportDialog
        Return New ReportDialog("scheduled-export-failed", Localization.T("Экспорт операций по расписанию"),
                                Localization.T("Не удалось записать файл экспорта.")) With {
            .Severity = Tone.Danger}
    End Function

    Friend Shared Function PasswordNotStored() As ReportDialog
        Return New ReportDialog("scheduled-password-not-stored", Localization.T("Операция по расписанию"),
                                Localization.T("Не удалось сохранить пароль на этом компьютере. Операция сохранена, но запустится только после того, как пароль будет сохранён.")) With {
            .Severity = Tone.Warning}
    End Function

End Class
