Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Linq
Imports System.Threading.Tasks
Imports Sza.UiKit.Model

''' <summary>The eight service command kinds of the Hosting page (structure/sm-settings.md 5.2, 8.2.3; ticket FMSWIN-0401 slice 12-D1).</summary>
Friend Enum ServiceCommandKind
    Switch = 0
    ReturnToUser = 1
    Start = 2
    [Stop] = 3
    Restart = 4
    Repair = 5
    Grant = 6
    Remove = 7
End Enum

''' <summary>Command factories and dialog builders for the Windows service hosting actions (ticket FMSWIN-0401 slice 12-D1).</summary>
Friend NotInheritable Class ServiceCommands

    Private Sub New()
    End Sub

    Friend Shared Function Switch(probe As Func(Of HostingProbe)) As KitCommand
        Return BuildCommand("hosting.switch", HostingText.SwitchToServiceButton(), "action.convert",
                            CommandRank.Normal, ServiceCommandKind.Switch, probe, 0)
    End Function

    Friend Shared Function ReturnToUser() As KitCommand
        Return BuildCommand("hosting.return", HostingText.ReturnToUserButton(), "nav.back",
                            CommandRank.Normal, ServiceCommandKind.ReturnToUser, Nothing, 0)
    End Function

    Friend Shared Function Start() As KitCommand
        Return BuildCommand("hosting.start", HostingText.StartServiceButton(), "action.run",
                            CommandRank.Normal, ServiceCommandKind.Start, Nothing, 0)
    End Function

    Friend Shared Function [Stop]() As KitCommand
        Return BuildCommand("hosting.stop", HostingText.StopServiceButton(), "media.stop",
                            CommandRank.Destructive, ServiceCommandKind.Stop, Nothing, 0)
    End Function

    Friend Shared Function Restart() As KitCommand
        Return BuildCommand("hosting.restart", HostingText.RestartServiceButton(), "action.refresh",
                            CommandRank.Normal, ServiceCommandKind.Restart, Nothing, 0)
    End Function

    Friend Shared Function Repair(port As Integer) As KitCommand
        Return BuildCommand("hosting.repair", HostingText.RepairServiceButton(), "action.reconnect",
                            CommandRank.Normal, ServiceCommandKind.Repair, Nothing, port)
    End Function

    Friend Shared Function Grant(probe As Func(Of HostingProbe)) As KitCommand
        Return BuildCommand("hosting.grant", HostingText.GrantRootsButton(), "action.share",
                            CommandRank.Normal, ServiceCommandKind.Grant, probe, 0)
    End Function

    Friend Shared Function Remove() As KitCommand
        Return BuildCommand("hosting.remove", HostingText.RemoveRoleButton(), "action.delete",
                            CommandRank.Destructive, ServiceCommandKind.Remove, Nothing, 0)
    End Function

    Friend Shared Function OpenServerPage(Optional id As String = "hosting.serverPage",
                                          Optional caption As String = Nothing,
                                          Optional glyph As String = "nav.back") As KitCommand
        Dim cap As String = If(String.IsNullOrEmpty(caption), HostingText.ReturnToUserButton(), caption)
        Return New KitCommand(id, cap,
            Async Function(c)
                Dim r As AddressOpenResult = AddressOpener.OpenAddress(ShareLinks.Localized(HostingText.ServerEditionUrl))
                If Not r.Opened Then
                    Await c.Session.ShowAsync(HelpPage.LinkFailed(r.ManualAddress))
                End If
            End Function) With {
            .Glyph = glyph}
    End Function

    Private Shared Function BuildCommand(id As String, caption As String, glyph As String, rank As CommandRank,
                                         kind As ServiceCommandKind, probe As Func(Of HostingProbe),
                                         port As Integer) As KitCommand
        Return New KitCommand(id, caption,
            Async Function(c)
                Dim p As HostingProbe = If(probe IsNot Nothing, probe(), Nothing)
                Await c.Session.RunAsync(RunJob(kind, p))
                Await c.Session.RefreshAsync()
            End Function) With {
            .Glyph = glyph,
            .Rank = rank,
            .Elevated = True,
            .Confirm = Function(c) Question(kind, If(probe IsNot Nothing, probe(), Nothing), port)}
    End Function

    Friend Shared Function Question(kind As ServiceCommandKind, probe As HostingProbe, port As Integer) As QuestionDialog
        Dim id As String
        Dim title As String = TitleOf(kind)
        Dim message As String
        Dim detail As String
        Dim severity As Tone = Tone.Neutral
        Dim answerId As String
        Dim answerCaption As String
        Dim answerRole As AnswerRole = AnswerRole.Affirmative
        Dim details As Func(Of IReadOnlyList(Of String)) = Nothing

        Select Case kind
            Case ServiceCommandKind.Switch
                id = "service-switch"
                message = Localization.T("Раздачу папок возьмёт на себя служба Windows: она стартует вместе с системой и работает, даже когда в систему никто не вошёл.")
                detail = Localization.T("Windows запросит подтверждение администратора один раз. Будут: перенесены ваши настройки, папки и ключ узла в общее машинное хранилище, зарегистрирована служба, добавлено правило брандмауэра и выдан доступ к выбранным папкам. Ключ узла сохраняется, поэтому уже подключённые телефоны подключать заново не придётся. Вернуться к обычному режиму можно здесь же, кнопкой «Вернуться к пользовательской редакции..».")
                answerId = "switch"
                answerCaption = Localization.T("Перевести")

            Case ServiceCommandKind.ReturnToUser
                id = "service-return"
                message = Localization.T("Вернуть раздачу этой программе?")
                detail = Localization.T("Служба Windows будет остановлена и удалена, ваши настройки, папки и ключ узла вернутся в пользовательское хранилище, а правило брандмауэра будет указывать на эту программу. Телефонам подключаться заново не придётся - ключ узла сохраняется. Раздача снова будет работать, пока вы в системе и менеджер запущен. Windows запросит подтверждение администратора один раз.")
                answerId = "return"
                answerCaption = Localization.T("Вернуть")

            Case ServiceCommandKind.Start
                id = "service-start"
                message = Localization.T("Запустить службу раздачи?")
                detail = Localization.T("Служба снова начнёт раздавать папки. Ей заново выдадут доступ к папкам из списка. Windows запросит подтверждение администратора один раз.")
                answerId = "start"
                answerCaption = Localization.T("Запустить")

            Case ServiceCommandKind.Stop
                id = "service-stop"
                message = Localization.T("Остановить службу раздачи?")
                detail = Localization.T("Раздача папок прекратится, пока служба не запущена снова; подключённые телефоны будут отключены. Настройки, ключ узла и список папок не меняются. Windows запросит подтверждение администратора один раз.")
                severity = Tone.Warning
                answerId = "stop"
                answerCaption = Localization.T("Остановить")

            Case ServiceCommandKind.Restart
                id = "service-restart"
                message = Localization.T("Перезапустить службу раздачи?")
                detail = Localization.T("Раздача прервётся на несколько секунд, подключённые телефоны подключатся снова. Windows запросит подтверждение администратора один раз.")
                answerId = "restart"
                answerCaption = Localization.T("Перезапустить")

            Case ServiceCommandKind.Repair
                id = "service-repair"
                message = Localization.T("Восстановить регистрацию службы?")
                detail = If(port > 0,
                    Localization.TF("Правило брандмауэра для порта {0} будет создано заново. Рабочая копия и служба будут установлены заново, затем служба перезапустится: раздача прервётся на несколько секунд. Ключ узла, пароль и список папок не меняются. Windows запросит подтверждение администратора один раз.", port),
                    Localization.T("Рабочая копия и служба будут установлены заново, затем служба перезапустится: раздача прервётся на несколько секунд. Ключ узла, пароль и список папок не меняются. Windows запросит подтверждение администратора один раз."))
                answerId = "repair"
                answerCaption = Localization.T("Восстановить")

            Case ServiceCommandKind.Grant
                id = "service-grant"
                message = Localization.T("Выдать службе Windows доступ к этим папкам?")
                detail = Localization.T("Служба работает от имени LOCAL SERVICE. Папкам для чтения выдаётся чтение, остальным - чтение и запись. Windows запросит подтверждение администратора один раз.")
                details = Function() GrantDetails(probe)
                answerId = "grant"
                answerCaption = Localization.T("Выдать")

            Case Else
                id = "service-remove"
                message = Localization.T("Удалить роль сервера?")
                detail = HostingText.RemoveNote()
                severity = Tone.Warning
                answerId = "remove"
                answerCaption = Localization.T("Удалить")
                answerRole = AnswerRole.Destructive
        End Select

        Return New QuestionDialog(id, title, message) With {
            .Detail = detail,
            .Severity = severity,
            .Details = details,
            .Width = DialogWidth.Medium,
            .Answers = New DialogAnswer() {
                New DialogAnswer("cancel", Localization.T("Отмена"), AnswerRole.Cancel) With {.IsDefault = True},
                New DialogAnswer(answerId, answerCaption, answerRole) With {.Elevated = True}}}
    End Function

    Private Shared Function GrantDetails(probe As HostingProbe) As IReadOnlyList(Of String)
        If probe Is Nothing OrElse probe.GrantRoots Is Nothing OrElse probe.GrantRoots.Count = 0 Then
            Return Array.Empty(Of String)()
        End If
        Dim readOnlySet As New HashSet(Of String)(
            If(probe.GrantReadOnlyRoots, Enumerable.Empty(Of String)()),
            StringComparer.OrdinalIgnoreCase)
        Dim lines As New List(Of String)(probe.GrantRoots.Count)
        For Each path As String In probe.GrantRoots
            If readOnlySet.Contains(path) Then
                lines.Add(Localization.TF("{0} (только чтение)", path))
            Else
                lines.Add(path)
            End If
        Next
        Return lines
    End Function

    Friend Shared Function TitleOf(kind As ServiceCommandKind) As String
        Select Case kind
            Case ServiceCommandKind.Switch : Return Localization.T("Перевод раздачи в режим службы")
            Case ServiceCommandKind.ReturnToUser : Return Localization.T("Возврат раздачи программе")
            Case ServiceCommandKind.Start : Return Localization.T("Запуск службы")
            Case ServiceCommandKind.Stop : Return Localization.T("Остановка службы")
            Case ServiceCommandKind.Restart : Return Localization.T("Перезапуск службы")
            Case ServiceCommandKind.Repair : Return Localization.T("Восстановление регистрации службы")
            Case ServiceCommandKind.Grant : Return Localization.T("Доступ службы к папкам")
            Case Else : Return Localization.T("Удаление роли сервера")
        End Select
    End Function

    Private Shared Function ActionOf(kind As ServiceCommandKind) As ServiceControl.ManageAction
        Select Case kind
            Case ServiceCommandKind.Switch : Return ServiceControl.ManageAction.MigrateToServer
            Case ServiceCommandKind.ReturnToUser : Return ServiceControl.ManageAction.MigrateToUser
            Case ServiceCommandKind.Start : Return ServiceControl.ManageAction.StartService
            Case ServiceCommandKind.Stop : Return ServiceControl.ManageAction.StopService
            Case ServiceCommandKind.Restart : Return ServiceControl.ManageAction.RestartService
            Case ServiceCommandKind.Repair : Return ServiceControl.ManageAction.Repair
            Case ServiceCommandKind.Grant : Return ServiceControl.ManageAction.GrantRoots
            Case Else : Return ServiceControl.ManageAction.Remove
        End Select
    End Function

    Friend Shared Function JobOf(r As ServiceControl.ManageResult) As JobResult
        Select Case r
            Case ServiceControl.ManageResult.Succeeded
                Return JobResult.Done(Localization.T("Готово."))
            Case ServiceControl.ManageResult.Declined
                Return JobResult.Failed(HostingText.ManageResultLine(ServiceControl.ManageResult.Declined), canRetry:=True)
            Case ServiceControl.ManageResult.Unavailable
                Return JobResult.Failed(HostingText.ManageUnavailable(), canRetry:=False)
            Case Else
                Return JobResult.Failed(HostingText.ManageFailedLine(), canRetry:=True)
        End Select
    End Function

    Friend Shared Function RunJob(kind As ServiceCommandKind, probe As HostingProbe,
                                  Optional attempt As Func(Of Task(Of ServiceControl.ManageResult)) = Nothing) As ProgressDialog
        Dim work As Func(Of Task(Of ServiceControl.ManageResult)) = attempt
        If work Is Nothing Then
            Dim action As ServiceControl.ManageAction = ActionOf(kind)
            Dim roots As List(Of String) = Nothing
            Dim roRoots As List(Of String) = Nothing
            If (kind = ServiceCommandKind.Switch OrElse kind = ServiceCommandKind.Grant) AndAlso probe IsNot Nothing Then
                roots = probe.GrantRoots
                roRoots = probe.GrantReadOnlyRoots
            End If
            work = Function() ServiceCommandRunner.RunAsync(action, roots, roRoots)
        End If
        Return New ProgressDialog("service-run", TitleOf(kind),
            Async Function(sink, ct)
                sink.Report(Nothing, HostingText.ManageWorking())
                Dim r As ServiceControl.ManageResult = Await work()
                Return JobOf(r)
            End Function) With {
            .Width = DialogWidth.Narrow,
            .CanCancel = False,
            .CloseWhenDone = True}
    End Function

End Class
