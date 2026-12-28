Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Threading.Tasks
Imports Sza.UiKit.Model

''' <summary>What the service-mode row of the scheduled page shows (spec 222 7.7, SCHEDULED-OPERATIONS group J).</summary>
Friend Enum ScheduledServiceRowKind
    ''' <summary>The host offers no service mode, or this is not an x64 process.</summary>
    Hidden
    ''' <summary>A packaged (Store) copy: no switch, no action.</summary>
    StoreCopy
    Off
    Running
    Starting
    Stopped
    PasswordOutOfDate
    OtherProgram
    Unreadable
End Enum

' FMSWIN-0931: the row "Run my list when I am not signed in" and its actions. Shown only by a host that names a folder
' for the service image (ScheduledUiContext.ServiceProgramFolder); not behind the server-features gate.
Partial Friend NotInheritable Class ScheduledPage

    ''' <summary>Windows ERROR_CANCELLED: the person closed the UAC or the password prompt.</summary>
    Private Const ServiceActionCancelled As Integer = 1223

    ''' <summary>The status-to-row mapping. Friend: the facts hold it.</summary>
    Friend Shared Function ServiceRowKind(offered As Boolean, packaged As Boolean, x64 As Boolean,
                                          state As ScheduledServicePageState) As ScheduledServiceRowKind
        If Not offered OrElse Not x64 Then Return ScheduledServiceRowKind.Hidden
        If packaged Then Return ScheduledServiceRowKind.StoreCopy
        Select Case state
            Case ScheduledServicePageState.Gone : Return ScheduledServiceRowKind.Off
            Case ScheduledServicePageState.Running : Return ScheduledServiceRowKind.Running
            Case ScheduledServicePageState.Starting : Return ScheduledServiceRowKind.Starting
            Case ScheduledServicePageState.Stopped, ScheduledServicePageState.Stopping : Return ScheduledServiceRowKind.Stopped
            Case ScheduledServicePageState.CannotLogOn : Return ScheduledServiceRowKind.PasswordOutOfDate
            Case ScheduledServicePageState.OtherProgram : Return ScheduledServiceRowKind.OtherProgram
            Case Else : Return ScheduledServiceRowKind.Unreadable
        End Select
    End Function

    ''' <summary>True for the states where this program's own registration can be removed.</summary>
    Friend Shared Function ServiceCanBeRemoved(kind As ScheduledServiceRowKind) As Boolean
        Select Case kind
            Case ScheduledServiceRowKind.Running, ScheduledServiceRowKind.Starting, ScheduledServiceRowKind.Stopped,
                 ScheduledServiceRowKind.PasswordOutOfDate, ScheduledServiceRowKind.Unreadable
                Return True
            Case Else
                Return False
        End Select
    End Function

    Private Shared Function ServiceKind(ctx As ScheduledUiContext) As ScheduledServiceRowKind
        If String.IsNullOrEmpty(ctx.ServiceProgramFolder) Then Return ScheduledServiceRowKind.Hidden
        Return ServiceRowKind(True, ctx.IsPackaged, Environment.Is64BitProcess, ctx.ServiceInfo().State)
    End Function

    ''' <summary>True while a service, this program's or another's, is running the list.</summary>
    Private Shared Function ServiceRunsList(ctx As ScheduledUiContext) As Boolean
        If String.IsNullOrEmpty(ctx.ServiceProgramFolder) Then Return False
        Return ctx.ServiceInfo().ServiceState = ScheduledServicePageState.Running
    End Function

    Private Shared Function ServiceStatusText(ctx As ScheduledUiContext) As String
        Dim owner As String = ctx.ServiceInfo().Product
        Select Case ServiceKind(ctx)
            Case ScheduledServiceRowKind.StoreCopy
                Dim where As String = Localization.T("Этот режим есть в копии программы с сайта или из winget.")
                If Not ServiceRunsList(ctx) OrElse String.IsNullOrEmpty(owner) Then Return where
                Return Localization.TF("Список выполняет служба программы {0}.", Localization.LtrValue(owner)) & " " & where
            Case ScheduledServiceRowKind.Off
                Return Localization.T("Выключено. Список выполняется, только пока вы вошли в систему и программа открыта.")
            Case ScheduledServiceRowKind.Running
                Return Localization.T("Служба работает: список выполняется, даже когда вы не вошли в систему.")
            Case ScheduledServiceRowKind.Starting
                Return Localization.T("Служба расписания запускается..")
            Case ScheduledServiceRowKind.Stopped
                Return Localization.T("Служба остановлена.")
            Case ScheduledServiceRowKind.PasswordOutOfDate
                Return Localization.T("Пароль устарел: служба не может войти в систему.")
            Case ScheduledServiceRowKind.OtherProgram
                Return Localization.TF("Список выполняет служба программы {0}.", Localization.LtrValue(owner))
            Case Else
                Return Localization.T("Не удалось прочитать состояние службы.")
        End Select
    End Function

    Private Shared Function ServiceRow(ctx As ScheduledUiContext) As SettingBase
        Return New StateSetting("managerSchedService", Localization.T("Запускать мой список, когда я не вошёл в систему")) With {
            .VisibleWhen = Function() ServiceKind(ctx) <> ScheduledServiceRowKind.Hidden,
            .Busy = Function() ctx.ServiceBusy,
            .State = Function() ServiceAvailability(ctx),
            .Text = Function() ServiceStatusText(ctx),
            .Tone = Function() ServiceTone(ServiceKind(ctx))}
    End Function

    Private Shared Function ServiceRemoveRow(ctx As ScheduledUiContext) As SettingBase
        Return New ActionSetting("managerSchedServiceActions", Localization.T("Служба расписания")) With {
            .VisibleWhen = Function() ServiceCanBeRemoved(ServiceKind(ctx)),
            .Commands = New KitCommand() {
                New KitCommand("managerSchedServiceRemove", Localization.T("Удалить службу"),
                               Function(c) RunServiceActionAsync(ctx, c, ScheduledServiceAction.Remove)) With {.Glyph = "action.delete"}}}
    End Function

    Private Shared Function ServiceTone(kind As ScheduledServiceRowKind) As Tone
        Select Case kind
            Case ScheduledServiceRowKind.PasswordOutOfDate : Return Tone.Danger
            Case ScheduledServiceRowKind.Stopped, ScheduledServiceRowKind.Unreadable : Return Tone.Warning
            Case Else : Return Tone.Neutral
        End Select
    End Function

    Private Shared Function ServiceAvailability(ctx As ScheduledUiContext) As Availability
        Select Case ServiceKind(ctx)
            Case ScheduledServiceRowKind.StoreCopy
                Return Availability.Restricted(ServiceStatusText(ctx))
            Case ScheduledServiceRowKind.Off
                Return Availability.Off(ServiceStatusText(ctx), RegisterServiceCommand(ctx))
            Case ScheduledServiceRowKind.PasswordOutOfDate
                Return Availability.Broken(ServiceStatusText(ctx), UpdatePasswordCommand(ctx))
            Case Else
                Return Availability.Ready
        End Select
    End Function

    Private Shared Function RegisterServiceCommand(ctx As ScheduledUiContext) As KitCommand
        Return New KitCommand("managerSchedServiceOn", Localization.T("Включить службу.."),
                              Function(c) RunServiceActionAsync(ctx, c, ScheduledServiceAction.Register)) With {
            .Glyph = "media.play",
            .CanRun = Function(c) ctx.ScheduleFeatureOn(),
            .DisabledReason = Function(c) Localization.T("Сначала включите выполнение операций по расписанию."),
            .Confirm = Function(c) RegisterServiceQuestion()}
    End Function

    Private Shared Function UpdatePasswordCommand(ctx As ScheduledUiContext) As KitCommand
        Return New KitCommand("managerSchedServicePassword", Localization.T("Обновить пароль службы.."),
                              Function(c) RunServiceActionAsync(ctx, c, ScheduledServiceAction.UpdatePassword)) With {
            .Glyph = "action.edit",
            .Confirm = Function(c) UpdatePasswordQuestion()}
    End Function

    ''' <summary>The explanation the person reads before registration (rule 31: the service has the account's full
    ''' rights). Friend: the facts build it.</summary>
    Friend Shared Function RegisterServiceQuestion() As QuestionDialog
        Return New QuestionDialog("sched-service-register", Localization.T("Операции по расписанию"),
                                  Localization.T("Служба выполняет список с полными правами вашей учётной записи. Для учётной записи администратора это значит: любая программа, которая может изменить список или файлы службы, получает права администратора. Права определяются при запуске службы, поэтому они появятся и после повышения обычной учётной записи. Windows спросит разрешение и ваш пароль.")) With {
            .Severity = Tone.Warning,
            .Answers = New DialogAnswer() {
                New DialogAnswer("cancel", Localization.T("Отмена"), AnswerRole.Cancel) With {.IsDefault = True},
                New DialogAnswer("on", Localization.T("Включить службу.."), AnswerRole.Affirmative)}}
    End Function

    Friend Shared Function UpdatePasswordQuestion() As QuestionDialog
        Return New QuestionDialog("sched-service-password", Localization.T("Операции по расписанию"),
                                  Localization.T("Windows спросит разрешение и новый пароль. Права службы определяются при её запуске по вашей учётной записи.")) With {
            .Answers = New DialogAnswer() {
                New DialogAnswer("cancel", Localization.T("Отмена"), AnswerRole.Cancel) With {.IsDefault = True},
                New DialogAnswer("update", Localization.T("Обновить пароль службы.."), AnswerRole.Affirmative)}}
    End Function

    Private Shared Async Function RunServiceActionAsync(ctx As ScheduledUiContext, c As CommandContext,
                                                        action As ScheduledServiceAction) As Task
        If ctx.ServiceBusy Then Return
        ctx.ServiceBusy = True
        Try
            ' The registration calls wait for UAC and the password prompt: never on the UI thread.
            Dim result As ScheduledServiceResult = Await Task.Run(Function() ctx.RunServiceAction(action))
            If Not result.Success Then
                ScheduledKitHost.Current.Log("Scheduled service " & action.ToString() & ": " & result.ExitCode.ToString() & " - " & result.Message)
                ' The library's message is English log text; the person gets their own language and the code.
                c.Session?.Notify(If(result.ExitCode = ServiceActionCancelled,
                                     Localization.T("Действие со службой отменено."),
                                     Localization.TF("Не удалось изменить службу. Код Windows - {0}. Подробности в журнале программы.", result.ExitCode)),
                                  Tone.Warning)
            End If
        Finally
            ctx.ServiceBusy = False
            ctx.ForgetServiceInfo()
        End Try
        Await RefreshOf(c)
    End Function

    ''' <summary>The «О расписании» value: <see cref="FeatureSentence"/> without the running-program limit where the
    ''' autostart row of the same group already states it (no service mode, not packaged).</summary>
    Private Shared Function NoteSentence(ctx As ScheduledUiContext) As String
        If String.IsNullOrEmpty(ctx.ServiceProgramFolder) AndAlso Not ctx.IsPackaged Then
            Return Localization.TF("Файловые операции по расписанию - часть программы {0}: устанавливаются вместе с ней и выполняются ею.", Localization.HostName())
        End If
        Return FeatureSentence(ctx)
    End Function

    ''' <summary>The sentence of spec 222 section 0: a host with service mode names the optional service.</summary>
    Private Shared Function FeatureSentence(ctx As ScheduledUiContext) As String
        If String.IsNullOrEmpty(ctx.ServiceProgramFolder) OrElse ctx.IsPackaged Then
            Return Localization.TF("Файловые операции по расписанию - часть программы {0}: устанавливаются вместе с ней и выполняются ею. Расписание работает только пока она запущена.", Localization.HostName())
        End If
        Return Localization.TF("Файловые операции по расписанию - часть программы {0}: устанавливаются вместе с ней, выполняются ею или её необязательной службой и управляются в её настройках.", Localization.HostName())
    End Function
End Class
