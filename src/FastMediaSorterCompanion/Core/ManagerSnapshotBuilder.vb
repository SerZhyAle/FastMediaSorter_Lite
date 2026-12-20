Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic

''' <summary>
''' Builds one immutable <see cref="ManagerSnapshot"/> from plain <see cref="ManagerSnapshotInputs"/>
''' (structure/sm-shell.md section 5). Pure: no I/O, no registry, no worker, no window types.
''' Reuses <see cref="DiagnosticsModel"/> check lines and <see cref="OverviewState"/> state sentences.
''' </summary>
Friend Module ManagerSnapshotBuilder

    Friend Function Build(inputs As ManagerSnapshotInputs, now As DateTime,
                          Optional fullRunAt As DateTime? = Nothing) As ManagerSnapshot
        If inputs Is Nothing Then
            Return New ManagerSnapshot(
                now, fullRunAt, Array.Empty(Of DiagnosticLine)(),
                New Dictionary(Of String, SnapshotPart)(StringComparer.Ordinal),
                New SharingCounters(), New StepFacts(), OverviewState.BackgroundHostLine(False),
                TrayState.Idle, 0, OverviewMark.Off, False, 0, False, "",
                New ScheduledHeadFact(), False, False, ExchangeRunKind.Unreadable,
                Array.Empty(Of DiagnosticLine)())
        End If

        Dim lines As List(Of DiagnosticLine) = BuildLines(inputs, now)
        Dim failedChecks As List(Of DiagnosticLine) = OrderFailedChecks(lines)
        Dim failedCount As Integer = failedChecks.Count

        Dim parts As Dictionary(Of String, SnapshotPart) = BuildParts(inputs, now, lines)

        Dim hasProblem As Boolean = False
        Dim worstTone As OverviewMark = OverviewMark.Off
        For Each part As SnapshotPart In parts.Values
            If part.Mark = OverviewMark.Problem Then hasProblem = True
            If part.Mark > worstTone Then worstTone = part.Mark
        Next
        For Each line As DiagnosticLine In failedChecks
            If IsProblemCheck(line.Check) Then hasProblem = True
        Next
        If hasProblem Then
            worstTone = OverviewMark.Problem
        ElseIf failedCount > 0 AndAlso worstTone < OverviewMark.Attention Then
            worstTone = OverviewMark.Attention
        End If

        Dim tray As TrayState = TrayState.Idle
        If inputs.LiveRunning Then
            tray = TrayState.OnAir
        ElseIf inputs.SftpRunning Then
            tray = TrayState.Sharing
        End If

        Dim counters As SharingCounters = If(inputs.Counters, New SharingCounters With {
            .Reachable = inputs.WorkerAnswered,
            .Running = inputs.SftpRunning,
            .Port = inputs.Port})

        Dim steps As StepFacts = BuildStepFacts(inputs, counters)

        Dim scheduledHead As New ScheduledHeadFact With {
            .Count = inputs.ScheduledCount,
            .Armed = inputs.ScheduledArmed,
            .Paused = inputs.ScheduledPaused,
            .NextRun = inputs.NextRun,
            .AutostartOn = inputs.AutostartOn.GetValueOrDefault()}

        Dim backgroundLine As String = OverviewState.BackgroundHostLine(inputs.ServiceHost)
        Dim enabledOps As Integer = If(inputs.EnabledOperations > 0, inputs.EnabledOperations, inputs.ScheduledArmed)

        Return New ManagerSnapshot(
            now, fullRunAt, lines, parts, counters, steps, backgroundLine, tray,
            failedCount, worstTone, hasProblem, enabledOps,
            inputs.LiveRunning, If(inputs.LiveRunning, If(inputs.LiveSource, ""), ""),
            scheduledHead, inputs.BroadcastsOffered,
            inputs.ExchangeServerInstalled, inputs.ExchangeServerKind, failedChecks,
            workerAnsweredOnce:=inputs.WorkerAnsweredOnce OrElse inputs.WorkerAnswered,
            broadcastsReason:=inputs.BroadcastsReason)
    End Function

    Private Function BuildLines(inputs As ManagerSnapshotInputs, now As DateTime) As List(Of DiagnosticLine)
        Dim readings As DiagnosticReadings = inputs.ToDiagnosticReadings()
        Dim lines As List(Of DiagnosticLine) = DiagnosticsModel.Checks(readings)

        For Each line As DiagnosticLine In lines
            If line Is Nothing OrElse line.TakenAt.HasValue Then Continue For
            If line.Part = DiagnosticPart.Sftp AndAlso inputs.StatusReadAt.HasValue Then
                line.TakenAt = inputs.StatusReadAt.Value
            Else
                line.TakenAt = now
            End If
        Next

        If inputs.InternetLine IsNot Nothing Then
            Dim internet As DiagnosticLine = CloneLine(inputs.InternetLine)
            If Not internet.TakenAt.HasValue Then
                internet.TakenAt = If(inputs.InternetReadAt.HasValue, inputs.InternetReadAt.Value, now)
            End If
            Dim insertAt As Integer = 0
            For i As Integer = 0 To lines.Count - 1
                If lines(i).Part <= DiagnosticPart.Sftp Then insertAt = i + 1
            Next
            lines.Insert(insertAt, internet)
        End If

        Return lines
    End Function

    Private Function CloneLine(line As DiagnosticLine) As DiagnosticLine
        Return New DiagnosticLine With {
            .TakenAt = line.TakenAt,
            .OperationIndex = line.OperationIndex,
            .Part = line.Part,
            .Check = line.Check,
            .Verdict = line.Verdict,
            .Title = line.Title,
            .ReportTitle = line.ReportTitle,
            .Reason = line.Reason,
            .ReportReason = line.ReportReason,
            .Action = line.Action,
            .ActionText = line.ActionText}
    End Function

    Private Function BuildParts(inputs As ManagerSnapshotInputs, now As DateTime,
                                lines As List(Of DiagnosticLine)) As Dictionary(Of String, SnapshotPart)
        Dim parts As New Dictionary(Of String, SnapshotPart)(StringComparer.Ordinal)
        Dim ov As OverviewInputs = inputs.ToOverviewInputs(now)

        If inputs.SftpInstalled Then
            parts("sharing") = BuildSharingPart(ov, lines)
        End If
        If inputs.ScheduledInstalled Then
            parts("scheduling") = BuildSchedulingPart(ov, lines)
        End If
        If inputs.AccountOffered Then
            parts("exchange-account") = BuildAccountPart(ov)
        End If
        If inputs.ExchangeServerInstalled Then
            parts("exchange-server") = BuildExchangeServerPart(ov)
        End If
        If inputs.LiveOffered Then
            parts("live") = BuildLivePart(ov)
        End If
        parts("program") = BuildProgramPart(inputs)
        Return parts
    End Function

    Private Function BuildSharingPart(ov As OverviewInputs, lines As List(Of DiagnosticLine)) As SnapshotPart
        Dim card As OverviewCard = OverviewState.BuildSftpCard(ov)
        Dim action As ShellAction = ShellAction.None
        Dim actionText As String = ""
        If Not ov.ServerFeaturesOn Then
            action = ShellAction.EnableServerFeatures
            actionText = DiagnosticsModel.ActionCaption(DiagnosticAction.EnableServerFeatures)
        ElseIf HasFailedCheck(lines, DiagnosticCheck.Worker) Then
            action = ShellAction.WorkerDetails
            actionText = DiagnosticsModel.ActionCaption(DiagnosticAction.WorkerDetails)
        ElseIf HasFailedCheck(lines, DiagnosticCheck.Listener) Then
            ' The state card offers what the "server on its port" line offers: a stopped server with published
            ' folders is started from here, a port problem goes to the network settings (FMSWIN-0932).
            Dim listenerAction As DiagnosticAction = FailedAction(lines, DiagnosticCheck.Listener)
            If listenerAction <> DiagnosticAction.StartServer Then listenerAction = DiagnosticAction.RevealNetworkPort
            action = ShellActions.From(listenerAction)
            actionText = DiagnosticsModel.ActionCaption(listenerAction)
        ElseIf HasFailedCheck(lines, DiagnosticCheck.Firewall) Then
            action = ShellAction.RepairPort
            actionText = DiagnosticsModel.ActionCaption(DiagnosticAction.PortRepair)
        End If
        Dim mark As OverviewMark = card.Mark
        If HasFailedCheck(lines, DiagnosticCheck.Worker) OrElse
           HasFailedCheck(lines, DiagnosticCheck.Listener) OrElse
           HasFailedCheck(lines, DiagnosticCheck.Firewall) Then
            mark = OverviewMark.Problem
        End If
        Return New SnapshotPart With {
            .Id = "sharing",
            .Words = card.StateLine,
            .Mark = mark,
            .Action = action,
            .ActionText = actionText}
    End Function

    Private Function BuildSchedulingPart(ov As OverviewInputs, lines As List(Of DiagnosticLine)) As SnapshotPart
        Dim card As OverviewCard = OverviewState.BuildScheduledCard(ov)
        Dim action As ShellAction = ShellAction.None
        Dim actionText As String = ""
        Dim mark As OverviewMark = card.Mark
        If ov.ScheduledPaused AndAlso ov.ScheduledCount > 0 Then
            action = ShellAction.ResumeSchedule
            actionText = DiagnosticsModel.ActionCaption(DiagnosticAction.ResumeSchedule)
            mark = OverviewMark.Attention
        ElseIf HasFailedCheck(lines, DiagnosticCheck.OperationLastRun) Then
            action = ShellAction.ScheduledJournal
            actionText = DiagnosticsModel.ActionCaption(DiagnosticAction.ScheduledJournal)
            If mark < OverviewMark.Attention Then mark = OverviewMark.Attention
        ElseIf ov.ScheduledCount <= 0 Then
            mark = OverviewMark.Off
        ElseIf ov.NextRun.HasValue AndAlso ov.ScheduledArmed > 0 Then
            mark = OverviewMark.Working
        Else
            mark = OverviewMark.Off
        End If
        Return New SnapshotPart With {
            .Id = "scheduling",
            .Words = card.StateLine,
            .Mark = mark,
            .Action = action,
            .ActionText = actionText}
    End Function

    Private Function BuildAccountPart(ov As OverviewInputs) As SnapshotPart
        Dim card As OverviewCard = OverviewState.BuildAccountCard(ov)
        Dim action As ShellAction = ShellAction.None
        Dim actionText As String = ""
        Dim busy As Boolean = False
        If Not ov.AccountConfigured Then
            action = ShellAction.SignIn
            actionText = Localization.T("Войти..")
        ElseIf card.Mark = OverviewMark.Problem Then
            action = ShellAction.ShowAccount
            actionText = DiagnosticsModel.ActionCaption(DiagnosticAction.RevealAccount)
        ElseIf ov.AccountState = ExchangeAgentState.Connecting OrElse ov.AccountState = ExchangeAgentState.Reconnecting Then
            busy = True
        End If
        Return New SnapshotPart With {
            .Id = "exchange-account",
            .Words = card.StateLine,
            .Mark = card.Mark,
            .Action = action,
            .ActionText = actionText,
            .Busy = busy}
    End Function

    Private Function BuildExchangeServerPart(ov As OverviewInputs) As SnapshotPart
        Dim card As OverviewCard = OverviewState.BuildExchangeServerCard(ov)
        Dim action As ShellAction = ShellAction.None
        Dim actionText As String = ""
        If ov.ExchangeServerKind = ExchangeRunKind.Stopped OrElse ov.ExchangeServerKind = ExchangeRunKind.ServiceStopped Then
            action = ShellAction.ShowExchangeService
            actionText = DiagnosticsModel.ActionCaption(DiagnosticAction.RevealExchangeService)
        End If
        Return New SnapshotPart With {
            .Id = "exchange-server",
            .Words = card.StateLine,
            .Mark = card.Mark,
            .Action = action,
            .ActionText = actionText}
    End Function

    Private Function BuildLivePart(ov As OverviewInputs) As SnapshotPart
        Dim card As OverviewCard = OverviewState.BuildLiveCard(ov)
        Dim action As ShellAction = If(ov.LiveRunning, ShellAction.StopLive, ShellAction.None)
        ' The live window's own stop words (an existing key; the slice adds none, spec 10-A1 "Strings").
        Dim actionText As String = If(ov.LiveRunning, Localization.T("Остановить трансляцию"), "")
        Return New SnapshotPart With {
            .Id = "live",
            .Words = card.StateLine,
            .Mark = card.Mark,
            .Action = action,
            .ActionText = actionText}
    End Function

    Private Function BuildProgramPart(inputs As ManagerSnapshotInputs) As SnapshotPart
        Dim autostartOn As Boolean = inputs.AutostartOn.GetValueOrDefault()
        Dim version As String = If(inputs.AppVersion, "").Trim()
        Dim words As String
        If version.Length > 0 Then
            If inputs.AutostartPackaged Then
                words = Localization.TF("запуск при входе: управляет Windows · версия {0}", version)
            ElseIf autostartOn Then
                words = Localization.TF("запуск при входе: вкл. · версия {0}", version)
            Else
                words = Localization.TF("запуск при входе: выкл. · версия {0}", version)
            End If
        Else
            words = OverviewState.AutostartLineFragment(autostartOn)
        End If
        Dim action As ShellAction = ShellAction.None
        Dim actionText As String = ""
        If Not autostartOn AndAlso Not inputs.AutostartPackaged Then
            action = ShellAction.EnableAutostart
            actionText = DiagnosticsModel.ActionCaption(DiagnosticAction.EnableAutostart)
        End If
        Return New SnapshotPart With {
            .Id = "program",
            .Words = words,
            .Mark = If(autostartOn OrElse inputs.AutostartPackaged, OverviewMark.Working, OverviewMark.Off),
            .Action = action,
            .ActionText = actionText}
    End Function

    Private Function BuildStepFacts(inputs As ManagerSnapshotInputs, counters As SharingCounters) As StepFacts
        If inputs.Steps IsNot Nothing Then Return inputs.Steps
        Return New StepFacts With {
            .ServerFeaturesOn = inputs.ServerFeaturesOn,
            .AnyFolder = inputs.FolderCount > 0,
            .AnyConnectionSeen = counters.TotalConnections > 0 OrElse inputs.PhoneSeenStored,
            .AutostartOn = inputs.AutostartOn.GetValueOrDefault(),
            .AutostartPackaged = inputs.AutostartPackaged,
            .AnyOperation = inputs.OperationsRead AndAlso inputs.ScheduledCount > 0,
            .AccountStored = inputs.AccountConfigured,
            .LocalServerHasAccount = inputs.LocalServerHasAccount,
            .WorkerAnswered = inputs.WorkerAnswered,
            .OperationsRead = inputs.OperationsRead,
            .Dismissed = inputs.FirstStepsDismissed}
    End Function

    Private Function FailedAction(lines As List(Of DiagnosticLine), check As DiagnosticCheck) As DiagnosticAction
        For Each line As DiagnosticLine In lines
            If line IsNot Nothing AndAlso line.Check = check AndAlso line.Verdict = DiagnosticVerdict.Fails Then Return line.Action
        Next
        Return DiagnosticAction.None
    End Function

    Private Function HasFailedCheck(lines As List(Of DiagnosticLine), check As DiagnosticCheck) As Boolean
        For Each line As DiagnosticLine In lines
            If line IsNot Nothing AndAlso line.Check = check AndAlso line.Verdict = DiagnosticVerdict.Fails Then
                Return True
            End If
        Next
        Return False
    End Function

    Private Function OrderFailedChecks(lines As List(Of DiagnosticLine)) As List(Of DiagnosticLine)
        Dim failed As New List(Of DiagnosticLine)()
        For Each line As DiagnosticLine In lines
            If line IsNot Nothing AndAlso line.Verdict = DiagnosticVerdict.Fails Then
                failed.Add(line)
            End If
        Next
        failed.Sort(Function(a, b)
                        Dim rankCmp As Integer = AttentionRank(a.Check).CompareTo(AttentionRank(b.Check))
                        If rankCmp <> 0 Then Return rankCmp
                        Return a.OperationIndex.CompareTo(b.OperationIndex)
                    End Function)
        Return failed
    End Function

    ''' <summary>Worst-first ordering of structure/sm-shell.md 4.4.</summary>
    Private Function AttentionRank(check As DiagnosticCheck) As Integer
        Select Case check
            Case DiagnosticCheck.ServerFeatures : Return 1
            Case DiagnosticCheck.Worker : Return 2
            Case DiagnosticCheck.Listener : Return 3
            Case DiagnosticCheck.Firewall : Return 4
            Case DiagnosticCheck.Internet : Return 5
            Case DiagnosticCheck.Account : Return 6
            Case DiagnosticCheck.LocalExchangeServer : Return 7
            Case DiagnosticCheck.SchedulePaused : Return 8
            Case DiagnosticCheck.OperationLastRun : Return 9
            Case DiagnosticCheck.FileDo : Return 10
            Case DiagnosticCheck.Autostart : Return 11
            Case Else : Return 99
        End Select
    End Function

    Private Function IsProblemCheck(check As DiagnosticCheck) As Boolean
        Select Case check
            Case DiagnosticCheck.ServerFeatures, DiagnosticCheck.Worker, DiagnosticCheck.Listener,
                 DiagnosticCheck.Firewall, DiagnosticCheck.Internet, DiagnosticCheck.Account,
                 DiagnosticCheck.LocalExchangeServer, DiagnosticCheck.FileDo
                Return True
            Case Else
                Return False
        End Select
    End Function

End Module
