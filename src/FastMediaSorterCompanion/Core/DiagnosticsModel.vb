Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Globalization
Imports System.IO
Imports System.Text
Imports System.Text.Encodings.Web
Imports System.Text.Json

''' <summary>The three answers of a check. "Could not check" is its own answer and is never folded into a pass.</summary>
Friend Enum DiagnosticVerdict
    Works = 0
    Fails = 1
    NotChecked = 2
End Enum

''' <summary>The parts of the Share Manager a check belongs to, in the order the list shows them (table 3.2 of
''' ticket FMSWIN-0379). The JSON tokens are stable English: background, sftp, schedules, exchange-account,
''' exchange-server.</summary>
Friend Enum DiagnosticPart
    Background = 0
    Sftp = 1
    Schedules = 2
    ExchangeAccount = 3
    ExchangeServer = 4
End Enum

''' <summary>One enum member per row of table 3.2. The JSON tokens are stable English kebab words
''' (<see cref="DiagnosticsModel.CheckToken"/>).</summary>
Friend Enum DiagnosticCheck
    Autostart = 0
    ServerFeatures
    Worker
    Listener
    Firewall
    Internet
    SchedulePaused
    OperationLastRun
    FileDo
    Account
    LocalExchangeServer
End Enum

''' <summary>What a failing line offers. The window maps each member to an entry point that already exists
''' (settings row, repair, journal); the model runs nothing and has no second implementation of any of them.</summary>
Friend Enum DiagnosticAction
    None = 0
    EnableAutostart
    EnableServerFeatures
    WorkerDetails
    RevealNetworkPort
    PortRepair
    InternetInstructions
    ResumeSchedule
    ScheduledJournal
    RevealScheduled
    RevealAccount
    RevealExchangeService
    ''' <summary>Starts a stopped server that has published folders (FMSWIN-0932).</summary>
    StartServer
End Enum

''' <summary>One enum member per row of table 3.1: a task the user can start from the overview.</summary>
Friend Enum DiagnosticTaskKind
    OpenFolderOnPhone = 0
    ScheduleFolder
    ConnectToExchange
    SetUpExchangeServer
    Broadcast
    ReplaySetup
    PhoneCannotConnect
End Enum

''' <summary>One scheduled operation, reduced to what a check needs. <see cref="Name"/> is the user's own text and
''' is for the window only; <see cref="Reason"/> is a sentence composed from a recorded code and may name a place.
''' Neither ever reaches the JSON.</summary>
Friend NotInheritable Class DiagnosticOperationReading
    Friend Property Name As String = ""
    Friend Property LastRunFailed As Boolean
    ''' <summary>The recorded reason as a sentence ("" when the record carries none).</summary>
    Friend Property Reason As String = ""
    ''' <summary>The operation is a fill-free-space or backup action: it cannot run without FileDO.</summary>
    Friend Property NeedsFileDo As Boolean
End Class

''' <summary>
''' Plain values read where the window already reads them. Nothing in here is a source object: no
''' <c>WorkerStatus</c>, no scheduled operation, no <c>ExchangeDeviceStatus</c> - so no PIN, password, login, server
''' address, fingerprint, folder path or exception text can enter. A value that can fail to be read is a nullable or
''' has an explicit "read" flag whose default is False: a reading nobody filled in is "could not check", never a pass.
''' </summary>
Friend NotInheritable Class DiagnosticReadings
    ' Background
    ''' <summary>Nothing = not read.</summary>
    Friend Property AutostartOn As Boolean?
    ''' <summary>Operations the scheduler arms (enabled and not parked); meaningful with <see cref="OperationsRead"/>.</summary>
    Friend Property ArmedOperations As Integer

    ' SFTP folders
    Friend Property SftpInstalled As Boolean
    Friend Property ServerFeaturesOn As Boolean
    Friend Property StrictServerFeaturesOn As Boolean
    Friend Property PersonalCircleActive As Boolean
    ''' <summary><c>WorkerProcess.IsAvailable()</c>: the worker payload is present.</summary>
    Friend Property WorkerAvailable As Boolean
    ''' <summary><c>ShareController.RefusalMessage</c> when the worker refused or is stale ("" none). For the window only.</summary>
    Friend Property Refusal As String = ""
    ''' <summary>The worker answered the last status read.</summary>
    Friend Property WorkerAnswered As Boolean
    Friend Property SftpRunning As Boolean
    Friend Property Port As Integer
    ''' <summary>Folders the worker holds (served or not), from the last status read.</summary>
    Friend Property FolderCount As Integer
    ''' <summary><c>ShareController.PortWarning</c> of the last status ("" none). For the window only.</summary>
    Friend Property PortWarning As String = ""
    Friend Property PortVerdict As PortVerdict = PortVerdict.NotChecked
    ''' <summary>True when an explicit inbound block rule targets the worker executable (FMSWIN-1594).</summary>
    Friend Property FirewallBlockRuleFound As Boolean

    ' Scheduled operations
    Friend Property ScheduledInstalled As Boolean
    ''' <summary>The store was read; False = the operation list below is not a reading.</summary>
    Friend Property OperationsRead As Boolean
    ''' <summary>Nothing = not read, True = the schedule is paused, False = it is not.</summary>
    Friend Property PausedRead As Boolean?
    Friend ReadOnly Property Operations As New List(Of DiagnosticOperationReading)()
    ''' <summary>Nothing = not looked up.</summary>
    Friend Property FileDoPresent As Boolean?

    ' Exchange account
    Friend Property AccountOffered As Boolean
    Friend Property AccountConfigured As Boolean
    ''' <summary>Nothing = not read.</summary>
    Friend Property AccountState As ExchangeAgentState?
    Friend Property AccountLastReason As String = ""
    Friend Property ExchangeSharingLive As Boolean

    ' Local exchange server
    Friend Property ExchangeServerInstalled As Boolean
    Friend Property ExchangeServerKind As ExchangeRunKind = ExchangeRunKind.Unreadable
End Class

Friend NotInheritable Class DiagnosticTaskInputs
    Friend Property SftpInstalled As Boolean
    Friend Property ScheduledInstalled As Boolean
    Friend Property AccountOffered As Boolean
    Friend Property ExchangeServerInstalled As Boolean
    Friend Property LiveOffered As Boolean
End Class

Friend NotInheritable Class DiagnosticTask
    Friend Property Kind As DiagnosticTaskKind
    Friend Property Caption As String = ""
End Class

''' <summary>One line of the list. <see cref="Title"/> and <see cref="Reason"/> are for the window and may carry an
''' operation's name or a sentence that names a place; <see cref="ReportTitle"/> and <see cref="ReportReason"/> are
''' the only text the JSON carries and are composed by the model from the check and the verdict alone.</summary>
Friend NotInheritable Class DiagnosticLine
    Friend Property TakenAt As DateTime?
    Friend Property OperationIndex As Integer
    Friend Property Part As DiagnosticPart
    Friend Property Check As DiagnosticCheck
    Friend Property Verdict As DiagnosticVerdict
    Friend Property Title As String = ""
    Friend Property ReportTitle As String = ""
    Friend Property Reason As String = ""
    Friend Property ReportReason As String = ""
    Friend Property Action As DiagnosticAction
    ''' <summary>The button caption of <see cref="Action"/> ("" when there is none).</summary>
    Friend Property ActionText As String = ""
End Class

''' <summary>
''' The Share Manager's task list and "is everything working" checks (ticket FMSWIN-0379, phase P1), pure: plain values
''' in, lines out. Nothing here starts a worker, reads a registry value, opens a port, elevates or makes a network
''' call; every repair is an action the window maps to an entry point that already exists.
'''
''' Privacy rule: the JSON of <see cref="ToEnvelopeJson"/> is built from the model's own sentences only
''' (<see cref="DiagnosticLine.ReportTitle"/>, <see cref="DiagnosticLine.ReportReason"/>, the tokens and the action
''' caption). A sentence that arrived in a reading (a refusal, a port warning, an operation's reason) or a name the
''' user typed is shown in the window and goes no further (DIAGNOSTIC-REPORT 0.15 section 8.B).
''' </summary>
Friend Module DiagnosticsModel

    ''' <summary>The last envelope the window built in this session ("" before the first run). The "send logs" flow
    ''' attaches it only when it is set; nothing starts a run to fill it.</summary>
    Friend Property LastEnvelopeJson As String = ""

    ' --- tokens and captions ----------------------------------------------------------------------------

    Friend Function VerdictToken(verdict As DiagnosticVerdict) As String
        Select Case verdict
            Case DiagnosticVerdict.Works : Return "works"
            Case DiagnosticVerdict.Fails : Return "fails"
            Case Else : Return "not-checked"
        End Select
    End Function

    Friend Function VerdictCaption(verdict As DiagnosticVerdict) As String
        Select Case verdict
            Case DiagnosticVerdict.Works : Return Localization.T("Работает")
            Case DiagnosticVerdict.Fails : Return Localization.T("Не работает")
            Case Else : Return Localization.T("Не удалось проверить")
        End Select
    End Function

    Friend Function PartToken(part As DiagnosticPart) As String
        Select Case part
            Case DiagnosticPart.Background : Return "background"
            Case DiagnosticPart.Sftp : Return "sftp"
            Case DiagnosticPart.Schedules : Return "schedules"
            Case DiagnosticPart.ExchangeAccount : Return "exchange-account"
            Case Else : Return "exchange-server"
        End Select
    End Function

    Friend Function PartTitle(part As DiagnosticPart) As String
        Select Case part
            Case DiagnosticPart.Background : Return Localization.T("Работа в фоне")
            Case DiagnosticPart.Sftp : Return Localization.T("Папки для телефона")
            Case DiagnosticPart.Schedules : Return Localization.T("Операции по расписанию")
            Case DiagnosticPart.ExchangeAccount : Return Localization.T("Учётная запись обмена")
            Case Else : Return Localization.T("Сервер обмена на этом ПК")
        End Select
    End Function

    Friend Function CheckToken(check As DiagnosticCheck) As String
        Select Case check
            Case DiagnosticCheck.Autostart : Return "autostart"
            Case DiagnosticCheck.ServerFeatures : Return "server-features"
            Case DiagnosticCheck.Worker : Return "worker"
            Case DiagnosticCheck.Listener : Return "listener"
            Case DiagnosticCheck.Firewall : Return "firewall"
            Case DiagnosticCheck.Internet : Return "internet"
            Case DiagnosticCheck.SchedulePaused : Return "schedule-paused"
            Case DiagnosticCheck.OperationLastRun : Return "operation-last-run"
            Case DiagnosticCheck.FileDo : Return "filedo"
            Case DiagnosticCheck.Account : Return "account"
            Case Else : Return "local-exchange-server"
        End Select
    End Function

    ''' <summary>The button caption of an action; reuses the captions the overview and the settings already show.</summary>
    Friend Function ActionCaption(action As DiagnosticAction) As String
        Select Case action
            Case DiagnosticAction.EnableAutostart : Return Localization.T("Включить запуск при входе")
            Case DiagnosticAction.EnableServerFeatures : Return Localization.T("Включить функции сервера..")
            Case DiagnosticAction.WorkerDetails : Return Localization.T("Подробнее..")
            Case DiagnosticAction.RevealNetworkPort : Return Localization.T("Настройки сети..")
            Case DiagnosticAction.PortRepair : Return Localization.T("Разрешить доступ..")
            Case DiagnosticAction.InternetInstructions : Return Localization.T("Инструкция по пробросу порта")
            Case DiagnosticAction.ResumeSchedule : Return Localization.T("Возобновить")
            Case DiagnosticAction.ScheduledJournal : Return Localization.T("Журнал")
            Case DiagnosticAction.RevealScheduled : Return Localization.T("Открыть..")
            Case DiagnosticAction.RevealAccount : Return Localization.T("Учётная запись..")
            Case DiagnosticAction.RevealExchangeService : Return Localization.T("Настройки сервера..")
            Case DiagnosticAction.StartServer : Return Localization.T("Запустить сервер")
            Case Else : Return ""
        End Select
    End Function

    ' --- the task list (table 3.1) ----------------------------------------------------------------------

    Friend Function TaskCaption(kind As DiagnosticTaskKind) As String
        Select Case kind
            Case DiagnosticTaskKind.OpenFolderOnPhone : Return Localization.T("Открыть папку на телефоне")
            Case DiagnosticTaskKind.ScheduleFolder : Return Localization.T("Регулярно копировать, переносить или архивировать папку")
            Case DiagnosticTaskKind.ConnectToExchange : Return Localization.T("Подключить этот ПК к серверу обмена")
            Case DiagnosticTaskKind.SetUpExchangeServer : Return Localization.T("Настроить свой сервер обмена")
            Case DiagnosticTaskKind.Broadcast : Return Localization.T("Транслировать экран или звук")
            Case DiagnosticTaskKind.ReplaySetup : Return Localization.T("Пройти первоначальную настройку заново")
            Case Else : Return Localization.T("С телефона не подключается")
        End Select
    End Function

    ''' <summary>The tasks to list, in the order of table 3.1; a task whose part is not installed or offered is not
    ''' listed. The replay menu has entries only for the folder sharing and the exchange server welcomes, so
    ''' <see cref="DiagnosticTaskKind.ReplaySetup"/> needs one of them.</summary>
    Friend Function Tasks(inputs As DiagnosticTaskInputs) As List(Of DiagnosticTask)
        Dim list As New List(Of DiagnosticTask)()
        If inputs Is Nothing Then Return list
        If inputs.SftpInstalled Then AddTask(list, DiagnosticTaskKind.OpenFolderOnPhone)
        If inputs.ScheduledInstalled Then AddTask(list, DiagnosticTaskKind.ScheduleFolder)
        If inputs.AccountOffered Then AddTask(list, DiagnosticTaskKind.ConnectToExchange)
        If inputs.ExchangeServerInstalled Then AddTask(list, DiagnosticTaskKind.SetUpExchangeServer)
        If inputs.LiveOffered Then AddTask(list, DiagnosticTaskKind.Broadcast)
        If inputs.SftpInstalled OrElse inputs.ExchangeServerInstalled Then AddTask(list, DiagnosticTaskKind.ReplaySetup)
        If inputs.SftpInstalled Then AddTask(list, DiagnosticTaskKind.PhoneCannotConnect)
        Return list
    End Function

    Private Sub AddTask(list As List(Of DiagnosticTask), kind As DiagnosticTaskKind)
        list.Add(New DiagnosticTask With {.Kind = kind, .Caption = TaskCaption(kind)})
    End Sub

    ' --- the checks (table 3.2) -------------------------------------------------------------------------

    ''' <summary>The lines in the order of table 3.2; a part that is not installed or offered yields no line, an unread
    ''' value yields "could not check". The connect-back through a third party is not here: it has its own button
    ''' (<see cref="InternetLine"/>).</summary>
    Friend Function Checks(r As DiagnosticReadings) As List(Of DiagnosticLine)
        Dim lines As New List(Of DiagnosticLine)()
        If r Is Nothing Then Return lines
        AddBackground(r, lines)
        If r.SftpInstalled Then AddSftp(r, lines)
        If r.ScheduledInstalled Then AddSchedules(r, lines)
        If r.AccountOffered Then AddAccount(r, lines)
        If r.ExchangeServerInstalled Then AddExchangeServer(r, lines)
        Return lines
    End Function

    ''' <summary>The own-button connect-back line. <paramref name="reason"/> is the sentence the window shows (the
    ''' access test's own words); the report carries the model's fixed sentence of the verdict instead.</summary>
    Friend Function InternetLine(verdict As DiagnosticVerdict, reason As String) As DiagnosticLine
        Dim title As String = Localization.T("Доступ к серверу из интернета")
        Dim fixedReason As String
        Select Case verdict
            Case DiagnosticVerdict.Works : fixedReason = Localization.T("Сервер виден из интернета.")
            Case DiagnosticVerdict.Fails : fixedReason = Localization.T("Из интернета сервер не виден: проверьте проброс порта на роутере.")
            Case Else : fixedReason = Localization.T("Не удалось проверить доступ из интернета.")
        End Select
        Dim shown As String = If(String.IsNullOrWhiteSpace(reason), fixedReason, reason.Trim())
        Return ReportLine(DiagnosticPart.Sftp, DiagnosticCheck.Internet, verdict, title, title, shown, fixedReason,
                          If(verdict = DiagnosticVerdict.Fails, DiagnosticAction.InternetInstructions, DiagnosticAction.None))
    End Function

    ''' <summary>A line whose every text the model composed itself: the report carries what the window shows.</summary>
    Private Function PlainLine(part As DiagnosticPart, check As DiagnosticCheck, verdict As DiagnosticVerdict,
                               title As String, reason As String, action As DiagnosticAction) As DiagnosticLine
        Return ReportLine(part, check, verdict, title, title, reason, reason, action)
    End Function

    ''' <summary>A line whose window texts may carry a name or a sentence from a reading: the report texts are given
    ''' apart, and the caller passes only model-composed ones.</summary>
    Private Function ReportLine(part As DiagnosticPart, check As DiagnosticCheck, verdict As DiagnosticVerdict,
                                title As String, reportTitle As String, reason As String, reportReason As String,
                                action As DiagnosticAction) As DiagnosticLine
        Return New DiagnosticLine With {
            .Part = part, .Check = check, .Verdict = verdict,
            .Title = title, .ReportTitle = reportTitle, .Reason = reason, .ReportReason = reportReason,
            .Action = action, .ActionText = ActionCaption(action)}
    End Function

    ' --- background -------------------------------------------------------------------------------------

    Private Sub AddBackground(r As DiagnosticReadings, lines As List(Of DiagnosticLine))
        Dim title As String = Localization.T("Запуск менеджера при входе в Windows")
        Const part As DiagnosticPart = DiagnosticPart.Background
        ' The armed count is a reading only when the operations were read (or there is no scheduler to read).
        Dim armedKnown As Boolean = (Not r.ScheduledInstalled) OrElse r.OperationsRead
        Dim armed As Integer = If(armedKnown, Math.Max(0, r.ArmedOperations), 0)

        If Not r.AutostartOn.HasValue Then
            lines.Add(PlainLine(part, DiagnosticCheck.Autostart, DiagnosticVerdict.NotChecked, title,
                                Localization.T("Не удалось прочитать, включён ли запуск при входе."), DiagnosticAction.None))
        ElseIf r.AutostartOn.Value Then
            lines.Add(PlainLine(part, DiagnosticCheck.Autostart, DiagnosticVerdict.Works, title,
                                Localization.T("Менеджер запускается при входе в Windows."), DiagnosticAction.None))
        ElseIf Not armedKnown Then
            lines.Add(PlainLine(part, DiagnosticCheck.Autostart, DiagnosticVerdict.NotChecked, title,
                                Localization.T("Не удалось прочитать список операций по расписанию, поэтому неизвестно, нужен ли запуск при входе."),
                                DiagnosticAction.None))
        ElseIf armed > 0 Then
            lines.Add(PlainLine(part, DiagnosticCheck.Autostart, DiagnosticVerdict.Fails, title,
                                Localization.TF("Запуск при входе выключен, а операций по расписанию: {0}. Они выполняются, только пока менеджер запущен.", armed) & " " & Localization.T("Если включить службу расписания, операции выполняются и без запущенной программы."),
                                DiagnosticAction.EnableAutostart))
        Else
            lines.Add(PlainLine(part, DiagnosticCheck.Autostart, DiagnosticVerdict.Works, title,
                                Localization.T("Запуск при входе выключен. Операций по расписанию, которым он нужен, нет."),
                                DiagnosticAction.None))
        End If
    End Sub

    ' --- SFTP folders -----------------------------------------------------------------------------------

    Private Sub AddSftp(r As DiagnosticReadings, lines As List(Of DiagnosticLine))
        Const part As DiagnosticPart = DiagnosticPart.Sftp
        Dim featuresTitle As String = Localization.T("Функции сервера общего доступа")
        Dim workerTitle As String = Localization.T("Служба общего доступа")
        Dim listenerTitle As String = Localization.T("Сервер на своём порту")
        Dim firewallTitle As String = Localization.T("Брандмауэр Windows")

        ' 1. server features - every later check needs them. Off by choice on a new PC is neutral (FMSWIN-1596).
        If Not r.ServerFeaturesOn Then
            lines.Add(PlainLine(part, DiagnosticCheck.ServerFeatures, DiagnosticVerdict.NotChecked, featuresTitle,
                                Localization.T("Функции сервера выключены: пока их не включить, папки не раздаются."),
                                DiagnosticAction.EnableServerFeatures))
            Dim needFeatures As String = Localization.T("Сначала нужно включить функции сервера.")
            lines.Add(PlainLine(part, DiagnosticCheck.Worker, DiagnosticVerdict.NotChecked, workerTitle, needFeatures, DiagnosticAction.None))
            lines.Add(PlainLine(part, DiagnosticCheck.Listener, DiagnosticVerdict.NotChecked, listenerTitle, needFeatures, DiagnosticAction.None))
            If r.FirewallBlockRuleFound Then
                lines.Add(PlainLine(part, DiagnosticCheck.Firewall, DiagnosticVerdict.Fails, firewallTitle,
                                    BlockRuleMessage(r.ExchangeSharingLive), DiagnosticAction.PortRepair))
            Else
                lines.Add(PlainLine(part, DiagnosticCheck.Firewall, DiagnosticVerdict.NotChecked, firewallTitle, needFeatures, DiagnosticAction.None))
            End If
            Return
        End If
        lines.Add(PlainLine(part, DiagnosticCheck.ServerFeatures, DiagnosticVerdict.Works, featuresTitle,
                            Localization.T("Функции сервера включены."), DiagnosticAction.None))

        ' 2. the worker: present, compatible, and answering. A refusal sentence is for the window; the report says
        '    the same thing in the model's own words.
        Dim refusal As String = If(r.Refusal, "").Trim()
        If Not r.WorkerAvailable Then
            lines.Add(PlainLine(part, DiagnosticCheck.Worker, DiagnosticVerdict.Fails, workerTitle,
                                Localization.T("Служба общего доступа не найдена среди файлов программы. Переустановите программу, чтобы вернуть её."),
                                DiagnosticAction.WorkerDetails))
        ElseIf refusal.Length > 0 Then
            lines.Add(ReportLine(part, DiagnosticCheck.Worker, DiagnosticVerdict.Fails, workerTitle, workerTitle, refusal,
                                 Localization.T("Служба общего доступа не подошла: её версия не совпадает с программой или канал управления занят."),
                                 DiagnosticAction.WorkerDetails))
        ElseIf r.WorkerAnswered Then
            lines.Add(PlainLine(part, DiagnosticCheck.Worker, DiagnosticVerdict.Works, workerTitle,
                                Localization.T("Служба общего доступа на месте, отвечает и подходит по версии."), DiagnosticAction.None))
        Else
            lines.Add(PlainLine(part, DiagnosticCheck.Worker, DiagnosticVerdict.NotChecked, workerTitle,
                                Localization.T("Служба общего доступа на месте, но не отвечает, поэтому её версия не проверена."),
                                DiagnosticAction.None))
        End If

        If (Not r.WorkerAvailable) OrElse refusal.Length > 0 Then
            Dim needWorker As String = Localization.T("Сначала нужна исправная служба общего доступа.")
            lines.Add(PlainLine(part, DiagnosticCheck.Listener, DiagnosticVerdict.NotChecked, listenerTitle, needWorker, DiagnosticAction.None))
            lines.Add(PlainLine(part, DiagnosticCheck.Firewall, DiagnosticVerdict.NotChecked, firewallTitle, needWorker, DiagnosticAction.None))
            Return
        End If

        ' 3. the server on its port.
        Dim warning As String = If(r.PortWarning, "").Trim()
        If Not r.WorkerAnswered Then
            lines.Add(PlainLine(part, DiagnosticCheck.Listener, DiagnosticVerdict.NotChecked, listenerTitle,
                                Localization.T("Служба общего доступа не ответила, поэтому состояние сервера неизвестно."), DiagnosticAction.None))
        ElseIf warning.Length > 0 Then
            lines.Add(ReportLine(part, DiagnosticCheck.Listener, DiagnosticVerdict.Fails, listenerTitle, listenerTitle, warning,
                                 Localization.T("Сервер не удалось запустить на выбранном порту."), DiagnosticAction.RevealNetworkPort))
        ElseIf r.SftpRunning Then
            lines.Add(PlainLine(part, DiagnosticCheck.Listener, DiagnosticVerdict.Works, listenerTitle,
                                If(r.Port > 0,
                                   Localization.TF("Сервер принимает подключения на порту {0}.", r.Port),
                                   Localization.T("Сервер принимает подключения.")),
                                DiagnosticAction.None))
        ElseIf r.PersonalCircleActive AndAlso Not r.StrictServerFeaturesOn Then
            lines.Add(PlainLine(part, DiagnosticCheck.Listener, DiagnosticVerdict.NotChecked, listenerTitle,
                                Localization.T("Не нужен: устройства подключаются через сервер обмена."),
                                DiagnosticAction.None))
        Else
            lines.Add(PlainLine(part, DiagnosticCheck.Listener, DiagnosticVerdict.Fails, listenerTitle,
                                If(r.Port > 0,
                                   Localization.TF("Сервер остановлен (порт {0}): телефон не сможет подключиться.", r.Port),
                                   Localization.T("Сервер остановлен: телефон не сможет подключиться.")),
                                If(r.FolderCount > 0, DiagnosticAction.StartServer, DiagnosticAction.RevealNetworkPort)))
        End If

        ' 4. explicit blocking rule left by Cancel (FMSWIN-1594) or live port verdict while the server runs.
        If r.FirewallBlockRuleFound AndAlso (Not (r.WorkerAnswered AndAlso r.SftpRunning) OrElse r.PortVerdict = PortVerdict.Blocked) Then
            lines.Add(PlainLine(part, DiagnosticCheck.Firewall, DiagnosticVerdict.Fails, firewallTitle,
                                BlockRuleMessage(r.ExchangeSharingLive),
                                DiagnosticAction.PortRepair))
            Return
        End If
        If Not (r.WorkerAnswered AndAlso r.SftpRunning) Then
            lines.Add(PlainLine(part, DiagnosticCheck.Firewall, DiagnosticVerdict.NotChecked, firewallTitle,
                                Localization.T("Брандмауэр проверяется, только пока сервер работает."), DiagnosticAction.None))
            Return
        End If
        Select Case r.PortVerdict
            Case PortVerdict.Open
                lines.Add(PlainLine(part, DiagnosticCheck.Firewall, DiagnosticVerdict.Works, firewallTitle,
                                    Localization.T("Брандмауэр пропускает подключения к серверу."), DiagnosticAction.None))
            Case PortVerdict.Blocked
                Dim blockedMsg As String = If(r.ExchangeSharingLive,
                    Localization.T("Брандмауэр закрывает порт: устройства в этой сети не подключатся напрямую; устройства учётной записи подключаются через сервер обмена."),
                    Localization.T("Брандмауэр закрывает порт: устройства в этой сети не подключатся напрямую."))
                lines.Add(PlainLine(part, DiagnosticCheck.Firewall, DiagnosticVerdict.Fails, firewallTitle,
                                    blockedMsg,
                                    DiagnosticAction.PortRepair))
            Case Else
                lines.Add(PlainLine(part, DiagnosticCheck.Firewall, DiagnosticVerdict.NotChecked, firewallTitle,
                                    Localization.T("Не удалось определить, пропускает ли брандмауэр подключения к серверу."), DiagnosticAction.None))
        End Select
    End Sub

    Private Function BlockRuleMessage(exchangeSharingLive As Boolean) As String
        Return If(exchangeSharingLive,
            Localization.T("В брандмауэре Windows есть запрещающее правило для службы общего доступа: устройства в этой сети не подключатся напрямую; устройства учётной записи подключаются через сервер обмена."),
            Localization.T("В брандмауэре Windows есть запрещающее правило для службы общего доступа: устройства в этой сети не подключатся напрямую."))
    End Function

    ' --- scheduled operations ---------------------------------------------------------------------------

    Private Sub AddSchedules(r As DiagnosticReadings, lines As List(Of DiagnosticLine))
        Const part As DiagnosticPart = DiagnosticPart.Schedules
        Dim pausedTitle As String = Localization.T("Расписание операций")
        Dim runTitle As String = Localization.T("Последний запуск операций по расписанию")

        If Not r.PausedRead.HasValue Then
            lines.Add(PlainLine(part, DiagnosticCheck.SchedulePaused, DiagnosticVerdict.NotChecked, pausedTitle,
                                Localization.T("Не удалось прочитать, приостановлено ли расписание."), DiagnosticAction.None))
        ElseIf r.PausedRead.Value Then
            lines.Add(PlainLine(part, DiagnosticCheck.SchedulePaused, DiagnosticVerdict.Fails, pausedTitle,
                                Localization.T("Расписание приостановлено: операции не запускаются, пока его не возобновят."),
                                DiagnosticAction.ResumeSchedule))
        Else
            lines.Add(PlainLine(part, DiagnosticCheck.SchedulePaused, DiagnosticVerdict.Works, pausedTitle,
                                Localization.T("Расписание не приостановлено."), DiagnosticAction.None))
        End If

        If Not r.OperationsRead Then
            lines.Add(PlainLine(part, DiagnosticCheck.OperationLastRun, DiagnosticVerdict.NotChecked, runTitle,
                                Localization.T("Не удалось прочитать список операций по расписанию."), DiagnosticAction.None))
            Return
        End If

        ' One line per operation whose last run failed, then one line for the rest. An operation's number is its
        ' place in the list; the window shows its name, the report only the number.
        Dim index As Integer = 0
        Dim failed As Integer = 0
        Dim needsFileDo As Boolean = False
        For Each op As DiagnosticOperationReading In r.Operations
            If op Is Nothing Then Continue For
            index += 1
            If op.NeedsFileDo Then needsFileDo = True
            If Not op.LastRunFailed Then Continue For
            failed += 1
            Dim reportTitle As String = Localization.TF("Операция {0}: последний запуск", index)
            Dim name As String = If(op.Name, "").Trim()
            Dim shownTitle As String = If(name.Length > 0, Localization.TF("«{0}»: последний запуск", name), reportTitle)
            Dim fallback As String = Localization.T("Последний запуск не удался. Откройте журнал, чтобы увидеть подробности.")
            Dim detail As String = If(op.Reason, "").Trim()
            Dim line As DiagnosticLine = ReportLine(part, DiagnosticCheck.OperationLastRun, DiagnosticVerdict.Fails, shownTitle, reportTitle,
                                                    If(detail.Length > 0, detail, fallback), fallback, DiagnosticAction.ScheduledJournal)
            line.OperationIndex = index
            lines.Add(line)
        Next
        Dim rest As Integer = index - failed
        If rest > 0 Then
            lines.Add(PlainLine(part, DiagnosticCheck.OperationLastRun, DiagnosticVerdict.Works, runTitle,
                                If(failed = 0,
                                   Localization.TF("Операций: {0}. В последнем запуске сбоев нет.", rest),
                                   Localization.TF("Остальных операций: {0}. В последнем запуске сбоев нет.", rest)),
                                DiagnosticAction.None))
        End If

        ' FileDO matters only when some operation cannot run without it.
        If needsFileDo Then
            Dim fileDoTitle As String = Localization.T("FileDO для заполнения места и резервных копий")
            If Not r.FileDoPresent.HasValue Then
                lines.Add(PlainLine(part, DiagnosticCheck.FileDo, DiagnosticVerdict.NotChecked, fileDoTitle,
                                    Localization.T("Не удалось проверить, установлен ли FileDO."), DiagnosticAction.None))
            ElseIf r.FileDoPresent.Value Then
                lines.Add(PlainLine(part, DiagnosticCheck.FileDo, DiagnosticVerdict.Works, fileDoTitle,
                                    Localization.T("FileDO найден: заполнение свободного места и резервные копии могут работать."), DiagnosticAction.None))
            Else
                lines.Add(PlainLine(part, DiagnosticCheck.FileDo, DiagnosticVerdict.Fails, fileDoTitle,
                                    Localization.T("FileDO не найден: установите компонент FileDO"), DiagnosticAction.RevealScheduled))
            End If
        End If
    End Sub

    ' --- exchange account -------------------------------------------------------------------------------

    Private Sub AddAccount(r As DiagnosticReadings, lines As List(Of DiagnosticLine))
        Const part As DiagnosticPart = DiagnosticPart.ExchangeAccount
        Dim title As String = Localization.T("Вход в учётную запись и ответ сервера обмена")
        If Not r.AccountConfigured Then
            lines.Add(PlainLine(part, DiagnosticCheck.Account, DiagnosticVerdict.NotChecked, title,
                                Localization.T("Учётная запись обмена не настроена."), DiagnosticAction.RevealAccount))
            Return
        End If
        If Not r.AccountState.HasValue Then
            lines.Add(PlainLine(part, DiagnosticCheck.Account, DiagnosticVerdict.NotChecked, title,
                                Localization.T("Не удалось прочитать состояние учётной записи обмена."), DiagnosticAction.None))
            Return
        End If
        Select Case r.AccountState.Value
            Case ExchangeAgentState.Online
                lines.Add(PlainLine(part, DiagnosticCheck.Account, DiagnosticVerdict.Works, title,
                                    Localization.T("Вход выполнен, сервер обмена отвечает."), DiagnosticAction.None))
            Case ExchangeAgentState.SignInAgain
                lines.Add(PlainLine(part, DiagnosticCheck.Account, DiagnosticVerdict.Fails, title,
                                    Localization.T("Нужно войти в учётную запись обмена заново."), DiagnosticAction.RevealAccount))
            Case ExchangeAgentState.PinMismatch
                lines.Add(PlainLine(part, DiagnosticCheck.Account, DiagnosticVerdict.Fails, title,
                                    Localization.T("Сертификат сервера обмена изменился: подключение остановлено."), DiagnosticAction.RevealAccount))
            Case ExchangeAgentState.UpdateNeeded
                lines.Add(PlainLine(part, DiagnosticCheck.Account, DiagnosticVerdict.Fails, title,
                                    Localization.T("Версии программы и сервера обмена не совпадают: нужна новая версия программы."), DiagnosticAction.RevealAccount))
            Case ExchangeAgentState.Defect
                lines.Add(PlainLine(part, DiagnosticCheck.Account, DiagnosticVerdict.Fails, title,
                                    Localization.T("Подключение к серверу обмена остановлено из-за ошибки."), DiagnosticAction.RevealAccount))
            Case ExchangeAgentState.Connecting, ExchangeAgentState.Reconnecting
                If r.AccountState.Value = ExchangeAgentState.Reconnecting AndAlso
                   String.Equals(r.AccountLastReason, ConnectionDiagnosisMessages.SessionReplaced.Code, StringComparison.Ordinal) Then
                    lines.Add(PlainLine(part, DiagnosticCheck.Account, DiagnosticVerdict.Fails, title,
                                        ExchangeDeviceText.TableText(ConnectionDiagnosisMessages.SessionReplaced), DiagnosticAction.RevealAccount))
                Else
                    lines.Add(PlainLine(part, DiagnosticCheck.Account, DiagnosticVerdict.NotChecked, title,
                                        Localization.T("Подключение к серверу обмена ещё идёт, ответа пока нет."), DiagnosticAction.None))
                End If
            Case Else
                lines.Add(PlainLine(part, DiagnosticCheck.Account, DiagnosticVerdict.NotChecked, title,
                                    Localization.T("Подключение к серверу обмена остановлено."), DiagnosticAction.None))
        End Select
    End Sub

    ' --- local exchange server --------------------------------------------------------------------------

    Private Sub AddExchangeServer(r As DiagnosticReadings, lines As List(Of DiagnosticLine))
        Const part As DiagnosticPart = DiagnosticPart.ExchangeServer
        Dim title As String = Localization.T("Процесс или служба сервера обмена")
        Select Case r.ExchangeServerKind
            Case ExchangeRunKind.RunningConsole
                lines.Add(PlainLine(part, DiagnosticCheck.LocalExchangeServer, DiagnosticVerdict.Works, title,
                                    Localization.T("Сервер обмена запущен."), DiagnosticAction.None))
            Case ExchangeRunKind.ServiceRunning
                lines.Add(PlainLine(part, DiagnosticCheck.LocalExchangeServer, DiagnosticVerdict.Works, title,
                                    Localization.T("Сервер обмена работает как служба."), DiagnosticAction.None))
            Case ExchangeRunKind.ServiceStarting
                lines.Add(PlainLine(part, DiagnosticCheck.LocalExchangeServer, DiagnosticVerdict.Works, title,
                                    Localization.T("Служба сервера обмена запускается."), DiagnosticAction.None))
            Case ExchangeRunKind.Stopped
                lines.Add(PlainLine(part, DiagnosticCheck.LocalExchangeServer, DiagnosticVerdict.Fails, title,
                                    Localization.T("Сервер обмена остановлен."), DiagnosticAction.RevealExchangeService))
            Case ExchangeRunKind.ServiceStopped
                lines.Add(PlainLine(part, DiagnosticCheck.LocalExchangeServer, DiagnosticVerdict.Fails, title,
                                    Localization.T("Служба сервера обмена остановлена."), DiagnosticAction.RevealExchangeService))
            Case ExchangeRunKind.NotConfigured
                ' No account yet: the server refuses to serve nobody, so there is nothing that could be running.
                lines.Add(PlainLine(part, DiagnosticCheck.LocalExchangeServer, DiagnosticVerdict.NotChecked, title,
                                    Localization.T("На сервере обмена ещё нет учётной записи, запускать нечего."), DiagnosticAction.RevealExchangeService))
            Case ExchangeRunKind.ServiceStopping
                lines.Add(PlainLine(part, DiagnosticCheck.LocalExchangeServer, DiagnosticVerdict.NotChecked, title,
                                    Localization.T("Служба сервера обмена останавливается."), DiagnosticAction.None))
            Case Else
                lines.Add(PlainLine(part, DiagnosticCheck.LocalExchangeServer, DiagnosticVerdict.NotChecked, title,
                                    Localization.T("Не удалось прочитать состояние сервера обмена."), DiagnosticAction.None))
        End Select
    End Sub

    ' --- the clipboard envelope -------------------------------------------------------------------------

    ''' <summary>
    ''' The result as the diagnostic envelope of contract <c>DIAGNOSTIC-REPORT</c> 0.15 section 8.A: indented JSON,
    ''' the UI language kept readable (<see cref="JavaScriptEncoder.UnsafeRelaxedJsonEscaping"/>). Member order:
    ''' <c>schemaVersion</c>, <c>timestamp</c>, <c>app</c> {<c>id</c>, <c>version</c>, <c>edition</c>},
    ''' <c>environment</c> {<c>os</c>, <c>arch</c>, <c>locale</c>}, <c>checks</c> [{<c>part</c>, <c>check</c>,
    ''' <c>verdict</c>, <c>title</c>, <c>reason</c>, <c>action</c>}]. The part, check and verdict are stable English
    ''' tokens; title, reason and action are the report texts of the line, never a name, path, PIN, password, login,
    ''' fingerprint or exception text.
    ''' </summary>
    Friend Function ToEnvelopeJson(lines As IEnumerable(Of DiagnosticLine), appVersion As String, edition As String,
                                   generatedUtc As DateTime, os As String, arch As String, locale As String) As String
        Dim options As New JsonWriterOptions With {.Indented = True, .Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping}
        Using stream As New MemoryStream()
            Using writer As New Utf8JsonWriter(stream, options)
                writer.WriteStartObject()
                writer.WriteNumber("schemaVersion", 1)
                writer.WriteString("timestamp", UtcStamp(generatedUtc))
                writer.WriteStartObject("app")
                writer.WriteString("id", "fms-share-manager")
                writer.WriteString("version", If(appVersion, ""))
                writer.WriteString("edition", If(edition, ""))
                writer.WriteEndObject()
                writer.WriteStartObject("environment")
                writer.WriteString("os", If(os, ""))
                writer.WriteString("arch", If(arch, ""))
                writer.WriteString("locale", If(locale, ""))
                writer.WriteEndObject()
                writer.WriteStartArray("checks")
                If lines IsNot Nothing Then
                    For Each line As DiagnosticLine In lines
                        If line Is Nothing Then Continue For
                        writer.WriteStartObject()
                        writer.WriteString("part", PartToken(line.Part))
                        writer.WriteString("check", CheckToken(line.Check))
                        writer.WriteString("verdict", VerdictToken(line.Verdict))
                        writer.WriteString("title", If(line.ReportTitle, ""))
                        writer.WriteString("reason", If(line.ReportReason, ""))
                        writer.WriteString("action", If(line.Action = DiagnosticAction.None, "", If(line.ActionText, "")))
                        writer.WriteEndObject()
                    Next
                End If
                writer.WriteEndArray()
                writer.WriteEndObject()
            End Using
            Return Encoding.UTF8.GetString(stream.ToArray())
        End Using
    End Function

    ''' <summary>UTC ISO-8601 to the second; a Local value is converted, an Unspecified one is taken as UTC.</summary>
    Private Function UtcStamp(value As DateTime) As String
        Dim utc As DateTime = If(value.Kind = DateTimeKind.Local, value.ToUniversalTime(), value)
        Return utc.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture)
    End Function

End Module
