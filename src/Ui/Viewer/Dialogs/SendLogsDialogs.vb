#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Globalization
Imports System.IO
Imports System.Windows.Forms
Imports Fms.UiKit.Model

''' <summary>The send-logs consent (q.send-logs, structure/v-dialogs.md 1.6) as a kit D1. The archive's entry list
''' is the details list; «Открыть архив» opens it in Explorer and keeps the frame open (K-D1).</summary>
Friend NotInheritable Class SendLogsDialogs

    Private Sub New()
    End Sub

    Friend Shared Function Consent(package As LogPackage.LogPackageResult, reveal As Action) As QuestionDialog
        Dim detail As String = Localization.TF("Готов архив {0} ({1}).",
                                                Localization.LtrValue(Path.GetFileName(package.Path)),
                                                Localization.LtrValue(LogPackage.DescribeSize(package.SizeBytes)))
        If package.OverSizeLimit Then
            Dim limitMb As String = (LogPackage.MaxPackageBytes \ (1024L * 1024L)).ToString(CultureInfo.InvariantCulture)
            detail &= Environment.NewLine & Environment.NewLine &
                Localization.TF("Архив получился больше {0} МБ - такое письмо почта не пропустит. Откройте архив и пришлите только нужное.", limitMb)
        End If
        detail &= Environment.NewLine & Environment.NewLine &
            Localization.T("В журнале есть пути и имена файлов, которые вы открывали, и названия ваших каталогов. Откройте архив и посмотрите, что уходит, если это важно.")
        Dim question As String = If(package.OverSizeLimit,
                                    Localization.T("Открыть архив журналов?"),
                                    Localization.T("Отправить журналы?"))
        Dim entries As IReadOnlyList(Of String) = If(package.Entries IsNot Nothing, package.Entries.ToArray(), Array.Empty(Of String)())
        Return New QuestionDialog("q.send-logs", Localization.T("Отправка журналов"), question) With {
            .Width = DialogWidth.Medium,
            .Severity = If(package.OverSizeLimit, Tone.Warning, Tone.Info),
            .Detail = detail,
            .Details = Function() entries,
            .Answers = {
                New DialogAnswer("open", Localization.T("Открыть архив"), AnswerRole.Other) With {
                    .Glyph = "nav.open-external", .OnPress = reveal, .IsDefault = package.OverSizeLimit},
                New DialogAnswer("cancel", Localization.T("Отмена"), AnswerRole.Cancel),
                New DialogAnswer("send", Localization.T("Отправить"), AnswerRole.Affirmative) With {
                    .Enabled = Not package.OverSizeLimit, .IsDefault = Not package.OverSizeLimit}}}
    End Function

    ''' <summary>True when the person pressed «Отправить». Esc, the close box and «Отмена» answer False; the caller
    ''' then deletes the archive as today.</summary>
    Friend Shared Function Confirm(owner As IWin32Window, package As LogPackage.LogPackageResult,
                                   reveal As Action) As Boolean
        Return String.Equals(KitDialogHost.Show(owner, Consent(package, reveal)).AnswerId, "send", StringComparison.Ordinal)
    End Function

End Class
#End If
