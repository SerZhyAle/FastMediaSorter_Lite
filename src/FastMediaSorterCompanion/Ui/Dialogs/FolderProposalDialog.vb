Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Threading.Tasks
Imports Fms.UiKit.Dialogs
Imports Fms.UiKit.Model

''' <summary>D1 `folder-proposal`: another program asks this one to share a folder (structure/sm-folders.md 5.5).
''' Ownerless and topmost; the title is the action and Cancel is the default answer.</summary>
Friend NotInheritable Class FolderProposalDialog

    Private Sub New()
    End Sub

    Friend Shared Function Create(hostPath As String) As QuestionDialog
        Dim path As String = If(hostPath, "")
        Return New QuestionDialog("folder-proposal",
                                  Localization.T("Открыть папку на телефоне?"),
                                  Localization.T("Другая программа просит открыть папку на телефоне:")) With {
            .Detail = Localization.T("Телефоны с доступом к этому компьютеру смогут просматривать её файлы. Открыть папку?"),
            .Severity = Tone.Warning,
            .Width = DialogWidth.Narrow,
            .Details = Function() New String() {Localization.LtrValue(path)},
            .Answers = New DialogAnswer() {
                New DialogAnswer("cancel", Localization.T("Отмена"), AnswerRole.Cancel) With {.IsDefault = True},
                New DialogAnswer("open", Localization.T("Открыть папку"), AnswerRole.Affirmative)}}
    End Function

    Friend Shared Function Ask(hostPath As String) As Task(Of Boolean)
        Dim outcome As DialogOutcome = KitDialogs.Show(IntPtr.Zero, Create(hostPath))
        Return Task.FromResult(outcome IsNot Nothing AndAlso String.Equals(outcome.AnswerId, "open", StringComparison.Ordinal))
    End Function

End Class
