Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Threading.Tasks
Imports Sza.UiKit.Model

''' <summary>The Windows Defender exclusion row of the help page, group <c>about</c> (FMSWIN-1476, APP-COMMANDS
''' section 22): the same targets, confirmation and result sentences as the viewer's About page. Building the row touches
''' nothing; each command names its targets and asks before anything runs.</summary>
Friend NotInheritable Class DefenderExclusionRow

    Friend Const RowId As String = "managerDefenderExclusion"
    Friend Const RemoveCommandId As String = "managerDefenderExclusionRemove"

    Private Sub New()
    End Sub

    ''' <summary>The folder of the running Share Manager, or an empty string; a test replaces it.</summary>
    Friend Shared ResolveFolder As Func(Of String) = Function() AntivirusExclusion.NormalizeFolder(AppContext.BaseDirectory)

    ''' <summary>Whether this process already holds administrator rights; a test replaces it.</summary>
    Friend Shared IsCallerElevated As Func(Of Boolean) = AddressOf SingleInstanceProtocol.IsProcessElevated

    ''' <summary>Adds the program to the Defender exclusions; a test replaces it so no UAC prompt opens.</summary>
    Friend Shared AddExclusion As Func(Of String, Boolean, AntivirusExclusionResult) = AddressOf AntivirusExclusion.Add

    ''' <summary>Takes the program out of the Defender exclusions; a test replaces it so no UAC prompt opens.</summary>
    Friend Shared RemoveExclusion As Func(Of String, Boolean, AntivirusExclusionResult) = AddressOf AntivirusExclusion.Remove

    Friend Shared Function Row() As ActionSetting
        Dim add As New KitCommand(RowId, Localization.T("Добавить в исключения"),
            Function(c) RunFromPageAsync(c, remove:=False)) With {
            .Glyph = "action.secure",
            .Confirm = Function(c) Confirm(remove:=False)}
        Dim takeBack As New KitCommand(RemoveCommandId, Localization.T("Убрать из исключений"),
            Function(c) RunFromPageAsync(c, remove:=True)) With {
            .Glyph = "action.remove",
            .Confirm = Function(c) Confirm(remove:=True)}
        Return New ActionSetting(RowId, Localization.T("Исключения Защитника Windows")) With {
            .Description = Localization.T("Добавляет файлы программы в исключения Защитника Windows по путям и процессам или убирает их оттуда. Папка целиком добавляется, только если изменять её могут одни администраторы. Потребуются права администратора."),
            .Commands = New KitCommand() {add, takeBack}}
    End Function

    ''' <summary>Nothing when there is nothing to name: the engine then refuses without any elevation prompt.</summary>
    Friend Shared Function Confirm(remove As Boolean) As QuestionDialog
        Dim folder As String = ResolveFolder.Invoke()
        If String.IsNullOrEmpty(folder) Then Return Nothing
        Dim targets As AntivirusExclusionTargets =
            If(remove, AntivirusExclusion.PlanRemoveTargets(folder), AntivirusExclusion.PlanAddTargets(folder))
        If targets.Processes.Count = 0 Then Return Nothing
        Return Question(targets, remove)
    End Function

    Friend Shared Function Question(targets As AntivirusExclusionTargets, remove As Boolean) As QuestionDialog
        Dim paths As String = TargetLines(targets.Paths)
        Dim processes As String = TargetLines(targets.Processes)
        Dim message As String =
            If(remove,
               Localization.TF("Убрать программу из исключений Защитника Windows? Потребуются права администратора. Пути: {0} Процессы: {1}",
                               paths, processes),
               Localization.TF("Добавить программу в исключения Защитника Windows? Потребуются права администратора. Пути: {0} Процессы: {1}",
                               paths, processes))
        Return New QuestionDialog(If(remove, "q.defender-exclusion-remove", "q.defender-exclusion"),
                                  Localization.T("Исключения Защитника Windows"),
                                  message) With {
            .Answers = New DialogAnswer() {
                New DialogAnswer("cancel", Localization.T("Отмена"), AnswerRole.Cancel),
                New DialogAnswer("yes", If(remove, Localization.T("Убрать из исключений"), Localization.T("Добавить в исключения")),
                                 AnswerRole.Affirmative) With {.IsDefault = True}}}
    End Function

    Private Shared Function TargetLines(values As IReadOnlyList(Of String)) As String
        Dim lines As New System.Text.StringBuilder()
        For Each value As String In values
            lines.Append(vbLf).Append(Localization.LtrValue(value))
        Next
        Return lines.Append(vbLf).ToString()
    End Function

    Private Shared Function RunFromPageAsync(c As CommandContext, remove As Boolean) As Task
        Return RunAsync(remove,
                        Sub(text, tone)
                            ' The window may have closed while Windows asked for elevation.
                            If c.Session.Cancel.IsCancellationRequested Then Return
                            c.Session.Notify(text, tone)
                        End Sub)
    End Function

    ''' <summary>Runs the engine off the UI thread and hands the outcome's sentence to <paramref name="notify"/>.</summary>
    Friend Shared Async Function RunAsync(remove As Boolean, notify As Action(Of String, Tone)) As Task
        Dim folder As String = ResolveFolder.Invoke()
        Dim elevated As Boolean = IsCallerElevated.Invoke()
        Dim change As Func(Of String, Boolean, AntivirusExclusionResult) = If(remove, RemoveExclusion, AddExclusion)
        Dim result As AntivirusExclusionResult = Await Task.Run(Function() change.Invoke(folder, elevated))
        Dim sentence = Answer(result.Outcome, remove)
        notify(sentence.Text, sentence.Tone)
    End Function

    ''' <summary>One sentence for every outcome of the engine.</summary>
    Friend Shared Function Answer(outcome As AntivirusExclusionOutcome, remove As Boolean) As (Text As String, Tone As Tone)
        Select Case outcome
            Case AntivirusExclusionOutcome.Done
                Return (If(remove,
                           Localization.T("Программа убрана из исключений антивируса."),
                           Localization.T("Программа добавлена в исключения антивируса.")), Tone.Ok)
            Case AntivirusExclusionOutcome.NotConfirmed
                Return (Localization.T("Защитник Windows не подтвердил изменение. Проверьте защиту от подделки и политику компьютера."), Tone.Warning)
            Case AntivirusExclusionOutcome.NotActive
                Return (Localization.T("Защитник Windows сейчас не является действующим антивирусом."), Tone.Warning)
            Case AntivirusExclusionOutcome.Cancelled
                Return (Localization.T("Запрос прав администратора отменён."), Tone.Warning)
            Case AntivirusExclusionOutcome.InvalidFolder
                Return (Localization.T("Не удалось найти файлы программы для исключений Защитника Windows."), Tone.Warning)
            Case AntivirusExclusionOutcome.PowerShellMissing
                Return (Localization.T("Не удалось найти Windows PowerShell для настройки исключений Защитника Windows."), Tone.Warning)
            Case Else
                Return (Localization.T("Не удалось изменить исключения Защитника Windows. Возможно, Защитник отключён или управляется политикой системы."), Tone.Warning)
        End Select
    End Function

End Class
