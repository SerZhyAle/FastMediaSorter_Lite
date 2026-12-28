Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Threading.Tasks
Imports Sza.UiKit.Dialogs
Imports Sza.UiKit.Model

''' <summary>D1 `folder-proposal`: another program asks this one to share a folder (structure/sm-folders.md 5.5).
''' Ownerless and topmost; the title is the action and Cancel is the default answer.</summary>
Friend NotInheritable Class FolderProposalDialog

    Private Sub New()
    End Sub

    Friend Shared Function Create(hostPath As String, Optional fromViewer As Boolean = False) As QuestionDialog
        Dim path As String = If(hostPath, "")
        Dim question As String = If(fromViewer,
                                    Localization.T("Вы собираетесь открыть эту папку для ваших телефонов:"),
                                    Localization.T("Другая программа просит открыть папку на телефоне:"))
        Return New QuestionDialog("folder-proposal",
                                  Localization.T("Открыть папку на телефоне?"),
                                  question) With {
            .Detail = Localization.T("Телефоны с доступом к этому компьютеру смогут просматривать её файлы. Открыть папку?"),
            .Severity = If(fromViewer, Tone.Neutral, Tone.Warning),
            .Width = DialogWidth.Narrow,
            .Details = Function() New String() {Localization.LtrValue(path)},
            .Answers = New DialogAnswer() {
                New DialogAnswer("cancel", Localization.T("Отмена"), AnswerRole.Cancel) With {.IsDefault = Not fromViewer},
                New DialogAnswer("open", Localization.T("Открыть папку"), AnswerRole.Affirmative) With {.IsDefault = fromViewer}}}
    End Function

    Friend Shared Function Ask(hostPath As String, Optional fromViewer As Boolean = False) As Task(Of Boolean)
        Dim outcome As DialogOutcome = KitDialogs.Show(IntPtr.Zero, Create(hostPath, fromViewer))
        Return Task.FromResult(outcome IsNot Nothing AndAlso String.Equals(outcome.AnswerId, "open", StringComparison.Ordinal))
    End Function

End Class
