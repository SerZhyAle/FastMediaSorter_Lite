Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Threading.Tasks
Imports Sza.UiKit.Model

''' <summary>Draws a <see cref="FolderAccessQuestion"/> (slice 11-B1) as a kit D1 (slice 11-H).
''' The message is today's prompt verbatim, folder list included; only the two titles are new.
''' Cancel is declared before Affirmative for M21 AnswerRules.Order; OK stays default (R-20).</summary>
Friend NotInheritable Class FolderAccessDialogs

    Private Sub New()
    End Sub

    Friend Shared Function AskerFor(session As IPageSession) As Func(Of FolderAccessQuestion, Task(Of Boolean))
        If session Is Nothing Then Return Function(q) Task.FromResult(False)
        Return Async Function(q)
                   Dim outcome As DialogOutcome = Await session.ShowAsync(Create(q))
                   Return outcome IsNot Nothing AndAlso String.Equals(outcome.AnswerId, "grant", StringComparison.Ordinal)
               End Function
    End Function

    Friend Shared Function Create(q As FolderAccessQuestion) As QuestionDialog
        Dim subtree As Boolean = q IsNot Nothing AndAlso q.Kind = FolderAccessQuestionKind.SubtreeGrant
        Dim prompt As String = If(q?.Prompt, "")
        Return New QuestionDialog(If(subtree, "folder-access-subtree", "folder-access-grant"),
                                  If(subtree, Localization.T("Доступ службы к подпапкам"), Localization.T("Доступ службы к папкам")),
                                  prompt) With {
            .Severity = If(subtree, Tone.Warning, Tone.Neutral),
            .Width = DialogWidth.Medium,
            .Answers = New DialogAnswer() {
                New DialogAnswer("cancel", Localization.T("Отмена"), AnswerRole.Cancel),
                New DialogAnswer("grant", Localization.T("ОК"), AnswerRole.Affirmative) With {.IsDefault = True, .Elevated = True}}}
    End Function

End Class
