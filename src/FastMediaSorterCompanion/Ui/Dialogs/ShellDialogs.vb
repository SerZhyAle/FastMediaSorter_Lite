Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Linq
Imports Fms.UiKit.Model

''' <summary>The D1 questions of the shell (structure/sm-shell.md 9.1, 9.2, 9.4).</summary>
Friend NotInheritable Class ShellDialogs

    Private Sub New()
    End Sub

    ''' <summary>9.1. One page: its caption in the message. Several pages: the window sentence and the list.</summary>
    Friend Shared Function DraftLeave(pageCaptions As IReadOnlyList(Of String)) As QuestionDialog
        Dim captions As IReadOnlyList(Of String) = If(pageCaptions, Array.Empty(Of String)())
        Dim message As String = If(captions.Count = 1,
            Localization.TF("На странице «{0}» есть изменения, которые ещё не применены.", captions(0)),
            Localization.T("В окне есть изменения, которые ещё не применены."))
        Return New QuestionDialog("draft-leave", Localization.T("Несохранённые изменения"), message) With {
            .Detail = Localization.T("Применить - сохранить изменения, Отбросить - вернуть прежние значения, Отмена - продолжить правку."),
            .Severity = Tone.Neutral,
            .Details = If(captions.Count > 1, Function() captions, Nothing),
            .HelpSurface = "share-main",
            .Width = DialogWidth.Narrow,
            .Answers = New DialogAnswer() {
                New DialogAnswer("stay", Localization.T("Отмена"), AnswerRole.Cancel) With {.IsDefault = True},
                New DialogAnswer("discard", Localization.T("Отбросить"), AnswerRole.Negative),
                New DialogAnswer("apply", Localization.T("Применить"), AnswerRole.Affirmative)}}
    End Function

    ''' <summary>9.2. Asked by the tray only when BusyItems() is not empty.</summary>
    Friend Shared Function ExitBusy(items As IReadOnlyList(Of String)) As QuestionDialog
        Dim list As IReadOnlyList(Of String) = If(items, Array.Empty(Of String)())
        Return New QuestionDialog("exit-busy", Localization.T("Выход"),
                                  Localization.T("Выход остановит то, что выполняется сейчас. Выйти из программы?")) With {
            .Severity = Tone.Warning,
            .Details = Function() list,
            .Width = DialogWidth.Narrow,
            .Answers = New DialogAnswer() {
                New DialogAnswer("stay", Localization.T("Отмена"), AnswerRole.Cancel) With {.IsDefault = True},
                New DialogAnswer("exit", Localization.T("Выход"), AnswerRole.Affirmative)}}
    End Function

    ''' <summary>9.2: memory reads only, in the order broadcast, operations, clipboard.</summary>
    Friend Shared Function BusyItems(clipboardRunning As Boolean) As IReadOnlyList(Of String)
        Dim live As LiveProducerState = If(LiveBroadcastHost.Offered(), LiveBroadcastHost.Controller().State, Nothing)
        Dim runningOps As IEnumerable(Of String) = Array.Empty(Of String)()
        If ScheduledHost.IsOffered() Then
            runningOps = ScheduledHost.Engine.Snapshot().
                Where(Function(s) s IsNot Nothing AndAlso s.IsRunning AndAlso s.Operation IsNot Nothing).
                Select(Function(s) s.Operation.Name)
        End If
        Return BuildBusyItems(
            live IsNot Nothing AndAlso live.Running,
            If(live IsNot Nothing, live.SourceName, ""),
            runningOps,
            clipboardRunning)
    End Function

    ''' <summary>Pure builder for <see cref="BusyItems"/> in the fixed order broadcast, operations, clipboard.</summary>
    Friend Shared Function BuildBusyItems(liveRunning As Boolean, liveSource As String,
                                          runningOperations As IEnumerable(Of String),
                                          clipboardRunning As Boolean) As IReadOnlyList(Of String)
        Dim items As New List(Of String)
        If liveRunning Then
            items.Add(If(String.IsNullOrEmpty(liveSource), Localization.T("Живая трансляция"),
                         Localization.TF("Живая трансляция: {0}", liveSource)))
        End If
        If runningOperations IsNot Nothing Then
            For Each opName As String In runningOperations
                If Not String.IsNullOrEmpty(opName) Then
                    items.Add(Localization.TF("Операция по расписанию: {0}", opName))
                End If
            Next
        End If
        If clipboardRunning Then items.Add(Localization.T("Обмен буфером обмена"))
        Return items
    End Function

    ''' <summary>9.4, the Confirm of the command counters-reset.</summary>
    Friend Shared Function CountersReset() As QuestionDialog
        Return New QuestionDialog("counters-reset", Localization.T("Сбросить счётчики"),
                                  Localization.T("Обнулить счётчики подключений и файлов? Прежние значения восстановить не получится.")) With {
            .Severity = Tone.Warning,
            .Width = DialogWidth.Narrow,
            .Answers = New DialogAnswer() {
                New DialogAnswer("stay", Localization.T("Отмена"), AnswerRole.Cancel) With {.IsDefault = True},
                New DialogAnswer("reset", Localization.T("Сбросить счётчики"), AnswerRole.Destructive)}}
    End Function

End Class
