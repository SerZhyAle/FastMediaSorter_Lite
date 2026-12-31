Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic

''' <summary>The parts the overview can show a card for, in the POSITIONING section 2 order: the capabilities
''' of local sharing first, then scheduled file operations, then the Media Exchange Server (ticket FMSWIN-0376).</summary>
Friend Enum OverviewPart
    SftpFolders = 0
    ExchangeAccount = 1
    LiveBroadcast = 2
    StreamsBroadcasts = 3
    Scheduled = 4
    ExchangeServer = 5
End Enum

''' <summary>The component heading a card sits under.</summary>
Friend Enum OverviewGroup
    LocalSharing = 0
    ScheduledOperations = 1
    ExchangeServer = 2
End Enum

''' <summary>The state mark in front of a card: off (nothing runs), working, needs attention, a problem.</summary>
Friend Enum OverviewMark
    Off = 0
    Working = 1
    Attention = 2
    Problem = 3
End Enum

''' <summary>What a card button or a warning does. The window maps each to an entry point that already exists;
''' none of them has a second implementation here.</summary>
Friend Enum OverviewAction
    None = 0
    EnableSharing
    ShareFolders
    OpenFolders
    SharingDetails
    PortRepair
    NetworkSettings
    AccountSettings
    OpenLiveBroadcast
    OpenStreamsBroadcasts
    OpenScheduled
    ScheduledJournal
    EnableAutostart
    ResumeSchedule
    ExchangeServerSettings
    StartServer
End Enum

''' <summary>The SFTP side of a scheduled operation's last run, reduced to what the card says.</summary>
Friend NotInheritable Class OverviewFailedOperation
    Friend Property Name As String = ""
    ''' <summary>The reason as a sentence, composed from a recorded code (never an exception text).</summary>
    Friend Property Reason As String = ""
End Class

''' <summary>Plain values read where the window already reads them. Nothing in here is a source object: no
''' <c>WorkerStatus</c>, no operation, no account - so no PIN, password, fingerprint or error text can reach a card.</summary>
Friend NotInheritable Class OverviewInputs
    ' SFTP folders
    Friend Property SftpInstalled As Boolean
    Friend Property ServerFeaturesOn As Boolean
    Friend Property StrictServerFeaturesOn As Boolean
    Friend Property PersonalCircleActive As Boolean
    Friend Property ServiceHost As Boolean
    ''' <summary>The worker answered the last status read of the window's 10 s tick.</summary>
    Friend Property WorkerAnswered As Boolean
    Friend Property SftpRunning As Boolean
    Friend Property Port As Integer
    Friend Property FolderCount As Integer
    ''' <summary><c>ShareController.PortWarning</c> of the last status ("" when none).</summary>
    Friend Property PortWarning As String = ""
    Friend Property PortVerdict As PortVerdict = PortVerdict.NotChecked
    ''' <summary>True when an explicit inbound block rule targets the worker executable (FMSWIN-1594).</summary>
    Friend Property FirewallBlockRuleFound As Boolean
    ''' <summary>The existing red port line for a Blocked verdict ("" otherwise).</summary>
    Friend Property PortBlockedLine As String = ""
    ''' <summary><c>ShareController.RefusalMessage</c> when the worker refused or is stale ("" otherwise).</summary>
    Friend Property Refusal As String = ""
    ' Exchange account
    Friend Property AccountOffered As Boolean
    Friend Property AccountConfigured As Boolean
    Friend Property AccountState As ExchangeAgentState = ExchangeAgentState.NotConfigured
    Friend Property AccountLastReason As String = ""
    ' Live broadcast
    Friend Property LiveOffered As Boolean
    Friend Property LiveRunning As Boolean
    Friend Property LiveSource As String = ""
    ' StreamsPlayer broadcasts
    Friend Property BroadcastsOffered As Boolean
    ' Scheduled operations
    Friend Property ScheduledInstalled As Boolean
    Friend Property ScheduledCount As Integer
    ''' <summary>Operations the scheduler arms (enabled and not parked).</summary>
    Friend Property ScheduledArmed As Integer
    Friend Property ScheduledPaused As Boolean
    Friend Property NextRun As DateTime?
    Friend Property FailedOperation As OverviewFailedOperation
    ' Local exchange server
    Friend Property ExchangeServerInstalled As Boolean
    Friend Property ExchangeServerKind As ExchangeRunKind = ExchangeRunKind.Unreadable
    ' Background
    Friend Property AutostartOn As Boolean
    Friend Property Now As DateTime = DateTime.Now
End Class

''' <summary>One line under a card that holds while its condition holds, with exactly one action.</summary>
Friend NotInheritable Class OverviewWarning
    Friend Property Text As String = ""
    Friend Property Action As OverviewAction
    Friend Property ActionText As String = ""
End Class

''' <summary>One button of a card. The first of a card is its primary action.</summary>
Friend NotInheritable Class OverviewButton
    Friend Property Action As OverviewAction
    Friend Property Text As String = ""
End Class

Friend NotInheritable Class OverviewCard
    Friend Property Part As OverviewPart
    Friend Property Group As OverviewGroup
    Friend Property Mark As OverviewMark
    Friend Property Title As String = ""
    Friend Property StateLine As String = ""
    Friend ReadOnly Property Buttons As New List(Of OverviewButton)()
    ''' <summary>At most one warning per part; Nothing when nothing needs attention.</summary>
    Friend Property Warning As OverviewWarning
End Class

Friend NotInheritable Class OverviewModel
    Friend Property BackgroundLine As String = ""
    Friend Property BackgroundHelp As String = ""
    Friend ReadOnly Property Cards As New List(Of OverviewCard)()
End Class

''' <summary>
''' The Share Manager overview (ticket FMSWIN-0376), pure: plain values in, the cards and their warnings out. The
''' window only renders the result; every input is read where the window or the tray already reads it, and nothing
''' here starts a worker, opens a port or makes a network call.
''' </summary>
Friend Module OverviewState

    Friend Const MaxButtonsPerCard As Integer = 3

    Friend Function GroupTitle(group As OverviewGroup) As String
        Select Case group
            Case OverviewGroup.LocalSharing : Return Localization.T("Общий доступ")
            Case OverviewGroup.ScheduledOperations : Return Localization.T("Операции по расписанию")
            Case Else : Return Localization.T("Сервер обмена на этом ПК")
        End Select
    End Function

    Friend Function Build(inputs As OverviewInputs) As OverviewModel
        Dim model As New OverviewModel()
        If inputs Is Nothing Then Return model
        Dim snapshot As ManagerSnapshot = ManagerSnapshotBuilder.Build(ManagerSnapshotInputs.FromOverviewInputs(inputs), inputs.Now)
        model.BackgroundLine = snapshot.BackgroundLine & " · " & AutostartLineFragment(inputs.AutostartOn)
        model.BackgroundHelp = Localization.T("Закрытие окон ничего не останавливает: общий доступ и трансляции работают в фоне, пока работает менеджер в трее или служба Windows. Операции по расписанию выполняются только пока запущен менеджер.") & " " & Localization.T("Если включить службу расписания, операции выполняются и без запущенной программы.")

        If inputs.SftpInstalled Then model.Cards.Add(BuildSftpCard(inputs))
        If inputs.AccountOffered Then model.Cards.Add(BuildAccountCard(inputs))
        If inputs.LiveOffered Then model.Cards.Add(BuildLiveCard(inputs))
        If inputs.BroadcastsOffered AndAlso inputs.SftpInstalled AndAlso inputs.ServerFeaturesOn Then model.Cards.Add(BroadcastsCard(inputs))
        If inputs.ScheduledInstalled Then model.Cards.Add(BuildScheduledCard(inputs))
        If inputs.ExchangeServerInstalled Then model.Cards.Add(BuildExchangeServerCard(inputs))
        Return model
    End Function

    Friend Function BackgroundHostLine(serviceHost As Boolean) As String
        Return If(serviceHost,
            Localization.T("Работает в фоне: служба Windows и менеджер в трее"),
            Localization.T("Работает в фоне: менеджер в трее"))
    End Function

    Friend Function AutostartLineFragment(autostartOn As Boolean) As String
        Return If(autostartOn,
            Localization.T("запуск при входе: вкл."),
            Localization.T("запуск при входе: выкл."))
    End Function

    Friend Function BackgroundLine(inputs As OverviewInputs) As String
        Return BackgroundHostLine(inputs.ServiceHost) & " · " & AutostartLineFragment(inputs.AutostartOn)
    End Function

    Private Function NewCard(part As OverviewPart, group As OverviewGroup, title As String) As OverviewCard
        Return New OverviewCard With {.Part = part, .Group = group, .Title = title}
    End Function

    Private Sub AddButton(card As OverviewCard, action As OverviewAction, text As String)
        If card.Buttons.Count >= MaxButtonsPerCard Then Return
        card.Buttons.Add(New OverviewButton With {.Action = action, .Text = text})
    End Sub

    Private Function Warn(text As String, action As OverviewAction, actionText As String) As OverviewWarning
        Return New OverviewWarning With {.Text = text, .Action = action, .ActionText = actionText}
    End Function

    ' --- SFTP folders -----------------------------------------------------------------------------------

    Friend Function BuildSftpCard(inputs As OverviewInputs) As OverviewCard
        Dim card As OverviewCard = NewCard(OverviewPart.SftpFolders, OverviewGroup.LocalSharing, Localization.T("Папки для телефона"))
        If Not inputs.ServerFeaturesOn Then
            card.Mark = OverviewMark.Off
            card.StateLine = Localization.T("выключено")
            AddButton(card, OverviewAction.EnableSharing, Localization.T("Включить.."))
            If inputs.FirewallBlockRuleFound Then
                card.Warning = Warn(Localization.T("В брандмауэре Windows есть запрещающее правило для службы общего доступа: устройства в этой сети не подключатся напрямую."),
                                    OverviewAction.PortRepair, Localization.T("Разрешить доступ.."))
                card.Mark = OverviewMark.Problem
            End If
            Return card
        End If

        If inputs.SftpRunning Then
            card.Mark = OverviewMark.Working
            card.StateLine = Localization.TF("работает · папок: {0}", inputs.FolderCount)
            AddButton(card, OverviewAction.ShareFolders, Localization.T("Поделиться.."))
            AddButton(card, OverviewAction.OpenFolders, Localization.T("Папки.."))
            AddButton(card, OverviewAction.SharingDetails, Localization.T("Подробнее.."))
        ElseIf inputs.PersonalCircleActive AndAlso Not inputs.StrictServerFeaturesOn AndAlso inputs.Refusal.Length = 0 AndAlso inputs.PortWarning.Length = 0 Then
            card.Mark = OverviewMark.Off
            card.StateLine = Localization.T("не нужен")
            AddButton(card, OverviewAction.OpenFolders, Localization.T("Папки.."))
        ElseIf inputs.WorkerAnswered Then
            card.Mark = OverviewMark.Off
            card.StateLine = Localization.T("остановлено")
            ' A stopped server with published folders is started from where it is reported (FMSWIN-0932).
            If inputs.FolderCount > 0 Then AddButton(card, OverviewAction.StartServer, Localization.T("Запустить сервер"))
            AddButton(card, OverviewAction.OpenFolders, Localization.T("Папки.."))
            AddButton(card, OverviewAction.SharingDetails, Localization.T("Подробнее.."))
        Else
            card.Mark = OverviewMark.Off
            card.StateLine = Localization.T("не запущено")
            AddButton(card, OverviewAction.OpenFolders, Localization.T("Папки.."))
        End If

        ' One line per part, the most fundamental first: a refused or stale worker, a port that cannot be bound,
        ' then a port the firewall closes.
        If inputs.Refusal.Length > 0 Then
            card.Warning = Warn(inputs.Refusal, OverviewAction.OpenFolders, Localization.T("Подробнее.."))
        ElseIf inputs.PortWarning.Length > 0 Then
            card.Warning = Warn(inputs.PortWarning, OverviewAction.NetworkSettings, Localization.T("Настройки сети.."))
        ElseIf inputs.FirewallBlockRuleFound Then
            card.Warning = Warn(Localization.T("В брандмауэре Windows есть запрещающее правило для службы общего доступа: устройства в этой сети не подключатся напрямую."),
                                OverviewAction.PortRepair, Localization.T("Разрешить доступ.."))
        ElseIf inputs.SftpRunning AndAlso inputs.PortVerdict = PortVerdict.Blocked AndAlso inputs.PortBlockedLine.Length > 0 Then
            card.Warning = Warn(inputs.PortBlockedLine, OverviewAction.PortRepair, Localization.T("Разрешить доступ.."))
        End If
        If card.Warning IsNot Nothing Then card.Mark = OverviewMark.Problem
        Return card
    End Function

    ' --- exchange account -------------------------------------------------------------------------------

    Friend Function BuildAccountCard(inputs As OverviewInputs) As OverviewCard
        Dim card As OverviewCard = NewCard(OverviewPart.ExchangeAccount, OverviewGroup.LocalSharing, Localization.T("Учётная запись обмена"))
        If Not inputs.AccountConfigured Then
            card.Mark = OverviewMark.Off
            card.StateLine = Localization.T("не настроена")
        Else
            Select Case inputs.AccountState
                Case ExchangeAgentState.Online
                    card.Mark = OverviewMark.Working
                    card.StateLine = Localization.T("подключено")
                Case ExchangeAgentState.Connecting, ExchangeAgentState.Reconnecting
                    If inputs.AccountState = ExchangeAgentState.Reconnecting AndAlso
                       String.Equals(inputs.AccountLastReason, ConnectionDiagnosisMessages.SessionReplaced.Code, StringComparison.Ordinal) Then
                        card.Mark = OverviewMark.Problem
                        card.StateLine = ExchangeDeviceText.TableText(ConnectionDiagnosisMessages.SessionReplaced)
                    Else
                        card.Mark = OverviewMark.Attention
                        card.StateLine = Localization.T("подключение..")
                    End If
                Case ExchangeAgentState.SignInAgain
                    card.Mark = OverviewMark.Problem
                    card.StateLine = Localization.T("нужно войти снова")
                Case ExchangeAgentState.PinMismatch
                    card.Mark = OverviewMark.Problem
                    card.StateLine = Localization.T("сервер изменился, нужно подтвердить")
                Case ExchangeAgentState.UpdateNeeded
                    card.Mark = OverviewMark.Problem
                    card.StateLine = Localization.T("нужна новая версия программы")
                Case ExchangeAgentState.Defect
                    card.Mark = OverviewMark.Problem
                    card.StateLine = Localization.T("ошибка подключения")
                Case Else
                    card.Mark = OverviewMark.Off
                    card.StateLine = Localization.T("не подключено")
            End Select
        End If
        AddButton(card, OverviewAction.AccountSettings, Localization.T("Учётная запись.."))
        Return card
    End Function

    ' --- live broadcast and StreamsPlayer broadcasts ----------------------------------------------------

    Friend Function BuildLiveCard(inputs As OverviewInputs) As OverviewCard
        Dim card As OverviewCard = NewCard(OverviewPart.LiveBroadcast, OverviewGroup.LocalSharing, Localization.T("Живая трансляция"))
        If inputs.LiveRunning Then
            card.Mark = OverviewMark.Working
            card.StateLine = Localization.TF("идёт - {0}", If(inputs.LiveSource, ""))
        Else
            card.Mark = OverviewMark.Off
            card.StateLine = Localization.T("не идёт")
        End If
        AddButton(card, OverviewAction.OpenLiveBroadcast, Localization.T("Открыть.."))
        Return card
    End Function

    Private Function BroadcastsCard(inputs As OverviewInputs) As OverviewCard
        Dim card As OverviewCard = NewCard(OverviewPart.StreamsBroadcasts, OverviewGroup.LocalSharing, Localization.T("Трансляции для StreamsPlayer"))
        card.Mark = If(inputs.SftpRunning, OverviewMark.Working, OverviewMark.Off)
        card.StateLine = If(inputs.SftpRunning,
            Localization.T("доступны"),
            Localization.T("доступны, пока работает общий доступ"))
        AddButton(card, OverviewAction.OpenStreamsBroadcasts, Localization.T("Открыть.."))
        Return card
    End Function

    ' --- scheduled operations ---------------------------------------------------------------------------

    Friend Function BuildScheduledCard(inputs As OverviewInputs) As OverviewCard
        Dim card As OverviewCard = NewCard(OverviewPart.Scheduled, OverviewGroup.ScheduledOperations, Localization.T("Операции по расписанию"))
        If inputs.ScheduledCount <= 0 Then
            card.Mark = OverviewMark.Off
            card.StateLine = Localization.T("операций нет")
        ElseIf inputs.ScheduledPaused Then
            card.Mark = OverviewMark.Attention
            card.StateLine = Localization.TF("операций: {0} · расписание приостановлено", inputs.ScheduledCount)
        ElseIf inputs.NextRun.HasValue AndAlso inputs.ScheduledArmed > 0 Then
            card.Mark = OverviewMark.Working
            card.StateLine = Localization.TF("операций: {0} · следующая: {1}", inputs.ScheduledCount, ScheduledText.WhenText(inputs.NextRun, inputs.Now))
        Else
            card.Mark = OverviewMark.Off
            card.StateLine = Localization.TF("операций: {0} · ни одна не включена", inputs.ScheduledCount)
        End If
        AddButton(card, OverviewAction.OpenScheduled, Localization.T("Открыть.."))

        If inputs.ScheduledPaused AndAlso inputs.ScheduledCount > 0 Then
            card.Warning = Warn(Localization.T("Расписание приостановлено."), OverviewAction.ResumeSchedule, Localization.T("Возобновить"))
        ElseIf inputs.ScheduledArmed > 0 AndAlso Not inputs.AutostartOn Then
            ' Schedules run only in the signed-in session's manager, also on a service host - so autostart always matters.
            card.Warning = Warn(Localization.T("Операции выполняются, только пока менеджер запущен. Запуск при входе в Windows выключен."),
                                OverviewAction.EnableAutostart, Localization.T("Включить запуск при входе"))
        ElseIf inputs.FailedOperation IsNot Nothing Then
            Dim name As String = If(inputs.FailedOperation.Name, "").Trim()
            Dim reason As String = If(inputs.FailedOperation.Reason, "").Trim().TrimEnd("."c)
            Dim text As String = If(reason.Length > 0,
                Localization.TF("«{0}»: последний запуск не выполнен - {1}.", name, reason),
                Localization.TF("«{0}»: последний запуск не выполнен.", name))
            card.Warning = Warn(text, OverviewAction.ScheduledJournal, Localization.T("Журнал"))
        End If
        If card.Warning IsNot Nothing AndAlso card.Mark < OverviewMark.Attention Then card.Mark = OverviewMark.Attention
        Return card
    End Function

    ' --- local exchange server --------------------------------------------------------------------------

    Friend Function BuildExchangeServerCard(inputs As OverviewInputs) As OverviewCard
        Dim card As OverviewCard = NewCard(OverviewPart.ExchangeServer, OverviewGroup.ExchangeServer, ProductNames.ExchangeServer)
        Select Case inputs.ExchangeServerKind
            Case ExchangeRunKind.RunningConsole
                card.Mark = OverviewMark.Working
                card.StateLine = Localization.T("работает")
            Case ExchangeRunKind.ServiceRunning, ExchangeRunKind.ServiceStarting
                card.Mark = OverviewMark.Working
                card.StateLine = Localization.T("работает как служба")
            Case ExchangeRunKind.Stopped
                card.Mark = OverviewMark.Off
                card.StateLine = Localization.T("остановлен")
            Case ExchangeRunKind.ServiceStopped
                card.Mark = OverviewMark.Problem
                card.StateLine = Localization.T("служба остановлена")
                card.Warning = Warn(ExchangeText.TrayItem(ExchangeRunKind.ServiceStopped), OverviewAction.ExchangeServerSettings, Localization.T("Настройки сервера.."))
            Case Else
                card.Mark = OverviewMark.Off
                card.StateLine = Localization.T("состояние не прочитано")
        End Select
        AddButton(card, OverviewAction.ExchangeServerSettings, Localization.T("Настройки сервера.."))
        Return card
    End Function

    ' --- reading helpers (pure) ------------------------------------------------------------------------

    ''' <summary>The count, the armed count, the next slot and the first operation whose last run failed or that is
    ''' parked, from loaded operations. The reason is composed from the recorded code, never from an exception text.</summary>
    Friend Sub ReadScheduled(operations As IEnumerable(Of ScheduledOperation), now As DateTime, inputs As OverviewInputs)
        inputs.ScheduledCount = 0
        inputs.ScheduledArmed = 0
        inputs.NextRun = Nothing
        inputs.FailedOperation = Nothing
        If operations Is Nothing Then Return
        For Each op As ScheduledOperation In operations
            If op Is Nothing Then Continue For
            inputs.ScheduledCount += 1
            If op.IsArmable Then
                inputs.ScheduledArmed += 1
                Dim slot As DateTime = ScheduleMath.NextSlot(op, now)
                If Not inputs.NextRun.HasValue OrElse slot < inputs.NextRun.Value Then inputs.NextRun = slot
            End If
            If inputs.FailedOperation Is Nothing Then
                Dim reason As String = FailureReason(op)
                If reason IsNot Nothing Then
                    inputs.FailedOperation = New OverviewFailedOperation With {.Name = If(op.Name, ""), .Reason = reason}
                End If
            End If
        Next
    End Sub

    ''' <summary>Nothing when the operation's last run did not fail and it is not parked; otherwise the reason ("" when
    ''' the record carries none).</summary>
    Friend Function FailureReason(op As ScheduledOperation) As String
        If op Is Nothing OrElse Not op.Enabled Then Return Nothing
        Select Case op.Halt
            Case ScheduledHalt.InvalidDefinition
                Return ScheduledText.DescribeDetail("invalid-definition")
            Case ScheduledHalt.ResourceRemoved
                Return ScheduledText.DescribeDetail("resource-removed|" & op.HaltDetail)
            Case ScheduledHalt.Wall
                Return ScheduledText.DescribeDetail(op.HaltDetail)
        End Select
        If op.Record Is Nothing Then Return Nothing
        Select Case op.Record.LastOutcome
            Case ScheduledRunOutcome.Failed, ScheduledRunOutcome.Wall, ScheduledRunOutcome.Refused
                ' FMSWIN-0932: a failure that names its file says so here too; any other keeps the journal pointer.
                Return ScheduledText.NamedFileFailure(op.Record)
            Case Else
                Return Nothing
        End Select
    End Function

End Module
