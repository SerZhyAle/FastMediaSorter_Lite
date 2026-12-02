#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Threading.Tasks
Imports System.Windows.Forms
Imports Fms.UiKit.Model

''' <summary>The replace-with-video confirmation (q.video-replace) and conversion progress (video-convert) as kit dialogs.</summary>
Friend NotInheritable Class VideoConvertDialogs

    Private Sub New()
    End Sub

    Friend Shared Function ReplaceQuestion(sourceName As String, targetName As String, hasAlpha As Boolean) As QuestionDialog
        Return New QuestionDialog("q.video-replace",
                                  Localization.T("Преобразование в видео"),
                                  Localization.TF("{0} будет преобразован в {1}. Оригинал будет удалён безвозвратно, минуя Корзину.",
                                                  sourceName, targetName)) With {
            .Width = DialogWidth.Medium,
            .Severity = Tone.Warning,
            .Detail = If(hasAlpha, Localization.T("Прозрачность будет залита чёрным."), Nothing),
            .Option = New DialogOption(Localization.T("Не спрашивать до закрытия программы")),
            .Answers = {
                New DialogAnswer("cancel", Localization.T("Отмена"), AnswerRole.Cancel) With {
                    .Glyph = "action.cancel", .IsDefault = True},
                New DialogAnswer("convert", Localization.T("Преобразовать"), AnswerRole.Destructive) With {
                    .Glyph = "action.convert"}}}
    End Function

    Friend Shared Function ConfirmReplace(owner As IWin32Window, sourceName As String, targetName As String,
                                          hasAlpha As Boolean, ByRef skipRest As Boolean) As Boolean
        Dim outcome = KitDialogHost.Show(owner, ReplaceQuestion(sourceName, targetName, hasAlpha))
        If String.Equals(outcome.AnswerId, "convert", StringComparison.Ordinal) Then
            If outcome.OptionChecked Then skipRest = True
            Return True
        End If
        Return False
    End Function

    ''' <summary>video-convert (structure/v-dialogs.md 2.1): one job, Cancel only, closes itself on every ending;
    ''' the caller reports the outcome on the status line as today.</summary>
    Friend Shared Function Progress(job As VideoConvertJob) As ProgressDialog
        Return New ProgressDialog("video-convert", Localization.T("Преобразование в видео"), AddressOf job.Run) With {
            .Width = DialogWidth.Narrow,
            .Subject = Localization.T("Создаю видео.."),
            .CanCancel = True,
            .CloseWhenDone = True,
            .HelpSurface = "video-convert"}
    End Function

    Friend Shared Function Run(owner As IWin32Window, job As VideoConvertJob) As Task(Of AnimationToVideo.EncoderRun)
        Dim unused As DialogOutcome = KitDialogHost.Show(owner, Progress(job))
        ' The frame closes only after Run returned, so the encoder has stopped before a temp file is touched.
        Return Task.FromResult(If(job.Outcome, New AnimationToVideo.EncoderRun With {.Cancelled = True}))
    End Function

End Class
#End If
