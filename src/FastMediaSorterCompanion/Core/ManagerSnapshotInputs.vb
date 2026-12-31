Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Threading
Imports System.Threading.Tasks

''' <summary>Local SFTP usage counters copied from <see cref="WorkerStatus"/> at read time so no source object
''' reaches a snapshot consumer or UI row.</summary>
Friend NotInheritable Class SharingCounters
    Friend Property Reachable As Boolean
    Friend Property Running As Boolean
    Friend Property Port As Integer
    Friend Property HasStats As Boolean
    Friend Property LastConnectionAt As String = ""
    Friend Property LastConnectionAddress As String = ""
    Friend Property FirstConnectionAt As String = ""
    Friend Property TotalConnections As Long
    Friend Property ConnectionsSinceStart As Long
    Friend Property FilesServedTotal As Long
    Friend Property FilesServedSinceStart As Long

    Friend ReadOnly Property StateWords As String
        Get
            If Not Reachable Then Return Localization.T("нет связи с сервером")
            Return If(Running, Localization.TF("работает, порт {0}", Port), Localization.T("выключена"))
        End Get
    End Property

    Friend ReadOnly Property LastConnectionWords As String
        Get
            If Not Reachable Then Return "-"
            If Not HasStats Then Return Localization.T("нет данных")
            Dim lastAt As String = SharingFormat.LocalTime(LastConnectionAt)
            If lastAt.Length = 0 Then Return Localization.T("ещё не было")
            If String.IsNullOrEmpty(LastConnectionAddress) Then Return lastAt
            Return lastAt & "  -  " & LastConnectionAddress
        End Get
    End Property

    Friend ReadOnly Property ConnectionsWords As String
        Get
            If Not Reachable Then Return "-"
            If Not HasStats Then Return Localization.T("нет данных")
            Return Localization.TF("всего {0} (с запуска {1})", TotalConnections, ConnectionsSinceStart)
        End Get
    End Property

    Friend ReadOnly Property FilesWords As String
        Get
            If Not Reachable Then Return "-"
            If Not HasStats Then Return Localization.T("нет данных")
            Return Localization.TF("всего {0} (с запуска {1})", FilesServedTotal, FilesServedSinceStart)
        End Get
    End Property

    Friend ReadOnly Property FirstUseWords As String
        Get
            If Not Reachable Then Return "-"
            If Not HasStats Then Return Localization.T("нет данных")
            Dim firstAt As String = SharingFormat.LocalTime(FirstConnectionAt)
            Return If(firstAt.Length = 0, Localization.T("ещё не было"), firstAt)
        End Get
    End Property

    Friend Shared Function FromStatus(st As WorkerStatus) As SharingCounters
        Dim counters As New SharingCounters()
        If st Is Nothing Then Return counters
        counters.Reachable = True
        counters.Running = st.Running
        counters.Port = If(st.Running, st.ListenPort, If(st.DesiredPort > 0, st.DesiredPort, st.ListenPort))
        If st.Stats IsNot Nothing Then
            counters.HasStats = True
            counters.LastConnectionAt = If(st.Stats.LastConnectionAt, "")
            counters.LastConnectionAddress = If(st.Stats.LastConnectionAddress, "")
            counters.FirstConnectionAt = If(st.Stats.FirstConnectionAt, "")
            counters.TotalConnections = st.Stats.TotalConnections
            counters.ConnectionsSinceStart = st.Stats.ConnectionsSinceStart
            counters.FilesServedTotal = st.Stats.FilesServedTotal
            counters.FilesServedSinceStart = st.Stats.FilesServedSinceStart
        End If
        Return counters
    End Function
End Class

''' <summary>The objective facts behind the "Первые шаги" group (structure/sm-shell.md section 6).</summary>
Friend NotInheritable Class StepFacts
    Friend Property ServerFeaturesOn As Boolean
    Friend Property AnyFolder As Boolean
    Friend Property AnyConnectionSeen As Boolean
    Friend Property AutostartOn As Boolean
    Friend Property AutostartPackaged As Boolean
    Friend Property AnyOperation As Boolean
    Friend Property AccountStored As Boolean
    ''' <summary>Nothing until a full check inspects the local exchange server binary.</summary>
    Friend Property LocalServerHasAccount As Boolean?
    Friend Property WorkerAnswered As Boolean
    Friend Property OperationsRead As Boolean
    Friend Property Dismissed As Boolean
End Class

''' <summary>Plain values read for one snapshot: the union of <see cref="OverviewInputs"/> and
''' <see cref="DiagnosticReadings"/>, plus counters, step facts and the optional outside-probe line.
''' No source object (<c>WorkerStatus</c>, <c>ScheduledOperation</c>, <c>ExchangeDeviceStatus</c>) is stored.</summary>
Friend NotInheritable Class ManagerSnapshotInputs

    ' SFTP folders
    Friend Property SftpInstalled As Boolean
    Friend Property ServerFeaturesOn As Boolean
    Friend Property StrictServerFeaturesOn As Boolean
    Friend Property PersonalCircleActive As Boolean
    Friend Property ServiceHost As Boolean
    Friend Property WorkerAvailable As Boolean
    Friend Property WorkerAnswered As Boolean
    Friend Property SftpRunning As Boolean
    Friend Property Port As Integer
    Friend Property FolderCount As Integer
    Friend Property PortWarning As String = ""
    Friend Property PortVerdict As PortVerdict = PortVerdict.NotChecked
    Friend Property FirewallBlockRuleFound As Boolean
    Friend Property PortBlockedLine As String = ""
    Friend Property Refusal As String = ""

    ' Exchange account
    Friend Property AccountOffered As Boolean
    Friend Property AccountConfigured As Boolean
    Friend Property AccountState As ExchangeAgentState?
    Friend Property AccountLastReason As String = ""
    Friend Property ExchangeSharingLive As Boolean

    ' Live broadcast and StreamsPlayer broadcasts
    Friend Property LiveOffered As Boolean
    Friend Property LiveRunning As Boolean
    Friend Property LiveSource As String = ""
    Friend Property BroadcastsOffered As Boolean
    Friend Property BroadcastsReason As String = ""

    ' Scheduled operations
    Friend Property ScheduledInstalled As Boolean
    Friend Property OperationsRead As Boolean
    Friend Property PausedRead As Boolean?
    Friend Property ScheduledCount As Integer
    Friend Property ScheduledArmed As Integer
    Friend Property EnabledOperations As Integer
    Friend Property ScheduledPaused As Boolean
    Friend Property NextRun As DateTime?
    Friend Property FailedOperation As OverviewFailedOperation
    Friend ReadOnly Property Operations As New List(Of DiagnosticOperationReading)()
    Friend Property FileDoPresent As Boolean?

    ' Local exchange server
    Friend Property ExchangeServerInstalled As Boolean
    Friend Property ExchangeServerKind As ExchangeRunKind = ExchangeRunKind.Unreadable
    Friend Property LocalServerHasAccount As Boolean?

    ' Background and program
    Friend Property AutostartOn As Boolean?
    Friend Property AutostartPackaged As Boolean
    Friend Property AppVersion As String = ""

    ' Snapshot additions
    Friend Property Counters As New SharingCounters()
    Friend Property Steps As StepFacts
    Friend Property FirstStepsDismissed As Boolean
    Friend Property PhoneSeenStored As Boolean
    Friend Property WorkerAnsweredOnce As Boolean
    Friend Property StatusReadAt As DateTime?
    Friend Property InternetLine As DiagnosticLine
    Friend Property InternetReadAt As DateTime?
    Friend Property ExternalHost As String = ""
    Friend Property ExternalPort As Integer
    Friend Property IsCgnat As Boolean

    Friend Structure OverviewBackgroundRead
        Public ServiceHost As Boolean
        Public Autostart As Boolean
        Public AutostartRead As Boolean
        Public AutostartPackaged As Boolean
        Public Paused As Boolean
        Public PausedRead As Boolean?
        Public Operations As List(Of ScheduledOperation)
        Public ExchangeKind As ExchangeRunKind
        Public FileDoPresent As Boolean?
        Public LocalServerHasAccount As Boolean?
    End Structure

    ''' <summary>Local memory and fast-probe reads for the unified snapshot (structure/sm-shell.md 5.3).</summary>
    Friend Shared Function ReadLocalSnapshot(st As WorkerStatus, Optional statusReadAt As DateTime? = Nothing) As ManagerSnapshotInputs
        Dim inputs As New ManagerSnapshotInputs()
        Dim workerAvailable As Boolean = WorkerProcess.IsAvailable()
        inputs.WorkerAvailable = workerAvailable
        inputs.SftpInstalled = InstallComponentSelection.Current.Sharing AndAlso workerAvailable
        inputs.StrictServerFeaturesOn = ServerFeatures.IsStrictEnabled()
        inputs.PersonalCircleActive = ServerFeatures.IsPersonalCircleActive()
        inputs.ServerFeaturesOn = ServerFeatures.IsEnabled()
        inputs.WorkerAnswered = st IsNot Nothing
        inputs.StatusReadAt = statusReadAt
        inputs.Counters = SharingCounters.FromStatus(st)
        inputs.AccountOffered = ExchangeFeatures.IsEnabled()
        If inputs.AccountOffered Then
            Try
                Dim account As ExchangeDeviceStatus = ShareManagerObserve.CurrentExchangeStatus()
                inputs.AccountConfigured = account IsNot Nothing AndAlso account.Configured
                If account IsNot Nothing Then
                    inputs.AccountState = account.State
                    inputs.AccountLastReason = If(account.LastReason, "")
                End If
                inputs.ExchangeSharingLive = ShareManagerObserve.IsExchangeSharingLive()
            Catch ex As Exception
                AppFileLogger.LogException("Share Manager snapshot: exchange account state", ex)
            End Try
        End If
        If st IsNot Nothing Then
            inputs.SftpRunning = st.Running
            inputs.Port = If(st.Running, st.ListenPort, If(st.DesiredPort > 0, st.DesiredPort, st.ListenPort))
            inputs.FolderCount = If(st.Roots Is Nothing, 0, st.Roots.Count)
            inputs.PortWarning = If(ShareController.PortWarning(st), "")
            If st.Running AndAlso st.ListenPort > 0 Then
                inputs.PortVerdict = SharePortCheck.VerdictFor(st.ListenPort)
                inputs.PortBlockedLine = ShareText.PortBlockedLine(st.ListenPort, inputs.ExchangeSharingLive)
            End If
            If st.Reachability IsNot Nothing Then
                inputs.IsCgnat = st.Reachability.IsCgnat
                inputs.ExternalHost = If(st.Reachability.ExternalHost, "")
                inputs.ExternalPort = If(st.Reachability.ExternalPort > 0, st.Reachability.ExternalPort, st.ListenPort)
            End If
        ElseIf inputs.SftpInstalled AndAlso inputs.ServerFeaturesOn Then
            inputs.Refusal = If(ShareController.RefusalMessage(), "")
        End If
        inputs.BroadcastsOffered = BroadcastPage.ShouldOffer(st)
        inputs.LiveOffered = LiveBroadcastHost.Offered()
        If inputs.LiveOffered Then
            Dim live As LiveProducerState = LiveBroadcastHost.CurrentState()
            inputs.LiveRunning = live IsNot Nothing AndAlso live.Running
            If inputs.LiveRunning Then inputs.LiveSource = live.DisplayTitle()
        End If
        inputs.ExchangeServerInstalled = ExchangeProcess.IsAvailable()
        inputs.ScheduledInstalled = ScheduledHost.IsOffered()
        Try
            Dim saved As New ShareSettings()
            saved.Load()
            inputs.PhoneSeenStored = saved.FirstStepsPhoneSeen
            inputs.FirstStepsDismissed = FirstStepsModel.Seed()
        Catch
            inputs.PhoneSeenStored = False
            inputs.FirstStepsDismissed = False
        End Try
        Try
            inputs.AppVersion = AppFileLogger.VersionText()
        Catch
            inputs.AppVersion = ""
        End Try
        Return inputs
    End Function

    ''' <summary>The reads that may block for a moment: service manager, registry, operation files and the local
    ''' exchange server's process and service state.</summary>
    Friend Shared Function ReadBackground(exchangeInstalled As Boolean, scheduledInstalled As Boolean,
                                          Optional readFileDo As Boolean = False,
                                          Optional inspectLocalExchangeServer As Boolean = False) As OverviewBackgroundRead
        Dim result As New OverviewBackgroundRead With {.ExchangeKind = ExchangeRunKind.Unreadable}
        Try
            result.ServiceHost = ServerFeatures.HostMode() = ServerFeatures.ServerHostMode.SystemService
        Catch ex As Exception
            AppFileLogger.LogException("Share Manager overview: host mode", ex)
        End Try
        Try
            Dim state As AutostartState = AutostartManager.State()
            result.AutostartPackaged = state = AutostartState.Packaged
            result.Autostart = state = AutostartState.Packaged OrElse state = AutostartState.Active
            result.AutostartRead = True
        Catch ex As Exception
            AppFileLogger.LogException("Share Manager overview: autostart", ex)
        End Try
        If scheduledInstalled AndAlso ScheduledHost.IsOffered() Then
            Try
                Dim paused As Boolean = New ScheduledStore(ScheduledStore.DefaultFolder()).ReadPaused()
                result.Paused = paused
                result.PausedRead = paused
            Catch ex As Exception
                AppFileLogger.LogException("Share Manager overview: schedule paused", ex)
            End Try
            Try
                result.Operations = New ScheduledStore(ScheduledStore.DefaultFolder()).LoadAll()
            Catch ex As Exception
                AppFileLogger.LogException("Share Manager overview: scheduled operations", ex)
            End Try
            If readFileDo AndAlso result.Operations IsNot Nothing Then
                Dim needsFileDo As Boolean = False
                For Each op As ScheduledOperation In result.Operations
                    If op IsNot Nothing AndAlso (op.Action = ScheduledAction.FillFreeSpace OrElse op.Action = ScheduledAction.Backup) Then
                        needsFileDo = True
                        Exit For
                    End If
                Next
                If needsFileDo Then
                    Try
                        result.FileDoPresent = FileDoLocator.Find().Length > 0
                    Catch ex As Exception
                        AppFileLogger.LogException("Share Manager snapshot: FileDO lookup", ex)
                    End Try
                End If
            End If
        End If
        If exchangeInstalled Then
            Try
                Dim serviceExists As Boolean = ExchangeService.Exists()
                Dim state As ServiceControl.ServiceState = If(serviceExists, ExchangeService.QueryState(), ServiceControl.ServiceState.NotInstalled)
                result.ExchangeKind = ExchangeText.TrayKind(ExchangeProcess.RunningPid() > 0, serviceExists, state)
            Catch ex As Exception
                AppFileLogger.LogException("Share Manager overview: exchange server state", ex)
            End Try
            If inspectLocalExchangeServer Then
                Try
                    Dim dir As String = If(ExchangeService.Exists(), ExchangeAdmin.ServiceDataDir(), "")
                    Dim report As ExchangeProcess.InspectReport = If(dir.Length > 0, ExchangeProcess.InspectIn(dir), ExchangeProcess.Inspect())
                    If report IsNot Nothing AndAlso report.Answered Then
                        result.LocalServerHasAccount = report.Accounts > 0
                    End If
                Catch ex As Exception
                    AppFileLogger.LogException("Share Manager snapshot: local exchange inspect", ex)
                End Try
            End If
        End If
        Return result
    End Function

    Friend Shared Function ReadBackgroundAsync(exchangeInstalled As Boolean, scheduledInstalled As Boolean,
                                               Optional readFileDo As Boolean = False,
                                               Optional inspectLocalExchangeServer As Boolean = False,
                                               Optional ct As CancellationToken = Nothing) As Task(Of OverviewBackgroundRead)
        Return Task.Run(Function() ReadBackground(exchangeInstalled, scheduledInstalled, readFileDo, inspectLocalExchangeServer), ct)
    End Function

    ''' <summary>Populates the scheduled fields and diagnostic operation readings from a loaded list.</summary>
    Friend Sub ApplyBackground(background As OverviewBackgroundRead, now As DateTime)
        ServiceHost = background.ServiceHost
        AutostartPackaged = background.AutostartPackaged
        If background.AutostartRead Then AutostartOn = background.Autostart
        ScheduledPaused = background.Paused
        PausedRead = background.PausedRead
        FileDoPresent = background.FileDoPresent
        If background.LocalServerHasAccount.HasValue Then LocalServerHasAccount = background.LocalServerHasAccount
        If background.ExchangeKind = ExchangeRunKind.Stopped AndAlso LocalServerHasAccount.HasValue AndAlso Not LocalServerHasAccount.Value Then
            ExchangeServerKind = ExchangeRunKind.NotConfigured
        Else
            ExchangeServerKind = background.ExchangeKind
        End If
        ApplyScheduledOperations(background.Operations, now)
    End Sub

    Friend Sub ApplyScheduledOperations(loaded As IEnumerable(Of ScheduledOperation), now As DateTime)
        Operations.Clear()
        ScheduledCount = 0
        ScheduledArmed = 0
        EnabledOperations = 0
        NextRun = Nothing
        FailedOperation = Nothing
        If loaded Is Nothing Then
            OperationsRead = False
            Return
        End If
        OperationsRead = True
        Dim temp As New OverviewInputs()
        OverviewState.ReadScheduled(loaded, now, temp)
        ScheduledCount = temp.ScheduledCount
        ScheduledArmed = temp.ScheduledArmed
        NextRun = temp.NextRun
        FailedOperation = temp.FailedOperation
        For Each op As ScheduledOperation In loaded
            If op Is Nothing Then Continue For
            If op.Enabled Then EnabledOperations += 1
            Dim reason As String = OverviewState.FailureReason(op)
            Operations.Add(New DiagnosticOperationReading With {
                .Name = If(op.Name, ""),
                .LastRunFailed = reason IsNot Nothing,
                .Reason = If(reason, ""),
                .NeedsFileDo = op.Action = ScheduledAction.FillFreeSpace OrElse op.Action = ScheduledAction.Backup})
        Next
    End Sub

    ''' <summary>Adapts legacy <see cref="OverviewInputs"/> into <see cref="ManagerSnapshotInputs"/>.</summary>
    Friend Shared Function FromOverviewInputs(source As OverviewInputs) As ManagerSnapshotInputs
        Dim result As New ManagerSnapshotInputs()
        If source Is Nothing Then Return result
        result.SftpInstalled = source.SftpInstalled
        result.WorkerAvailable = source.SftpInstalled
        result.ServerFeaturesOn = source.ServerFeaturesOn
        result.StrictServerFeaturesOn = source.StrictServerFeaturesOn
        result.PersonalCircleActive = source.PersonalCircleActive
        result.ServiceHost = source.ServiceHost
        result.WorkerAnswered = source.WorkerAnswered
        result.SftpRunning = source.SftpRunning
        result.Port = source.Port
        result.FolderCount = source.FolderCount
        result.PortWarning = If(source.PortWarning, "")
        result.PortVerdict = source.PortVerdict
        result.FirewallBlockRuleFound = source.FirewallBlockRuleFound
        result.PortBlockedLine = If(source.PortBlockedLine, "")
        result.Refusal = If(source.Refusal, "")
        result.AccountOffered = source.AccountOffered
        result.AccountConfigured = source.AccountConfigured
        If source.AccountConfigured OrElse source.AccountState <> ExchangeAgentState.NotConfigured Then
            result.AccountState = source.AccountState
        End If
        result.AccountLastReason = If(source.AccountLastReason, "")
        result.LiveOffered = source.LiveOffered
        result.LiveRunning = source.LiveRunning
        result.LiveSource = If(source.LiveSource, "")
        result.BroadcastsOffered = source.BroadcastsOffered
        result.ScheduledInstalled = source.ScheduledInstalled
        result.ScheduledCount = source.ScheduledCount
        result.ScheduledArmed = source.ScheduledArmed
        result.EnabledOperations = source.ScheduledArmed
        result.ScheduledPaused = source.ScheduledPaused
        result.PausedRead = source.ScheduledPaused
        result.NextRun = source.NextRun
        result.FailedOperation = source.FailedOperation
        result.OperationsRead = True
        If source.FailedOperation IsNot Nothing Then
            result.Operations.Add(New DiagnosticOperationReading With {
                .Name = If(source.FailedOperation.Name, ""),
                .LastRunFailed = True,
                .Reason = If(source.FailedOperation.Reason, "")})
        End If
        result.ExchangeServerInstalled = source.ExchangeServerInstalled
        result.ExchangeServerKind = source.ExchangeServerKind
        result.AutostartOn = source.AutostartOn
        result.Counters = New SharingCounters With {
            .Reachable = source.WorkerAnswered,
            .Running = source.SftpRunning,
            .Port = source.Port}
        Return result
    End Function

    Friend Function ToOverviewInputs(now As DateTime) As OverviewInputs
        Return New OverviewInputs With {
            .SftpInstalled = SftpInstalled,
            .ServerFeaturesOn = ServerFeaturesOn,
            .StrictServerFeaturesOn = StrictServerFeaturesOn,
            .PersonalCircleActive = PersonalCircleActive,
            .ServiceHost = ServiceHost,
            .WorkerAnswered = WorkerAnswered,
            .SftpRunning = SftpRunning,
            .Port = Port,
            .FolderCount = FolderCount,
            .PortWarning = If(PortWarning, ""),
            .PortVerdict = PortVerdict,
            .FirewallBlockRuleFound = FirewallBlockRuleFound,
            .PortBlockedLine = If(PortBlockedLine, ""),
            .Refusal = If(Refusal, ""),
            .AccountOffered = AccountOffered,
            .AccountConfigured = AccountConfigured,
            .AccountState = If(AccountState.HasValue, AccountState.Value, ExchangeAgentState.NotConfigured),
            .AccountLastReason = If(AccountLastReason, ""),
            .LiveOffered = LiveOffered,
            .LiveRunning = LiveRunning,
            .LiveSource = If(LiveSource, ""),
            .BroadcastsOffered = BroadcastsOffered,
            .ScheduledInstalled = ScheduledInstalled,
            .ScheduledCount = ScheduledCount,
            .ScheduledArmed = ScheduledArmed,
            .ScheduledPaused = ScheduledPaused,
            .NextRun = NextRun,
            .FailedOperation = FailedOperation,
            .ExchangeServerInstalled = ExchangeServerInstalled,
            .ExchangeServerKind = ExchangeServerKind,
            .AutostartOn = AutostartOn.GetValueOrDefault(),
            .Now = now}
    End Function

    Friend Function ToDiagnosticReadings() As DiagnosticReadings
        Dim r As New DiagnosticReadings With {
            .AutostartOn = AutostartOn,
            .ArmedOperations = ScheduledArmed,
            .SftpInstalled = SftpInstalled,
            .ServerFeaturesOn = ServerFeaturesOn,
            .StrictServerFeaturesOn = StrictServerFeaturesOn,
            .PersonalCircleActive = PersonalCircleActive,
            .WorkerAvailable = WorkerAvailable,
            .Refusal = If(Refusal, ""),
            .WorkerAnswered = WorkerAnswered,
            .SftpRunning = SftpRunning,
            .Port = Port,
            .FolderCount = FolderCount,
            .PortWarning = If(PortWarning, ""),
            .PortVerdict = PortVerdict,
            .FirewallBlockRuleFound = FirewallBlockRuleFound,
            .ScheduledInstalled = ScheduledInstalled,
            .OperationsRead = OperationsRead,
            .PausedRead = PausedRead,
            .FileDoPresent = FileDoPresent,
            .AccountOffered = AccountOffered,
            .AccountConfigured = AccountConfigured,
            .AccountState = AccountState,
            .AccountLastReason = If(AccountLastReason, ""),
            .ExchangeSharingLive = ExchangeSharingLive,
            .ExchangeServerInstalled = ExchangeServerInstalled,
            .ExchangeServerKind = ExchangeServerKind}
        For Each op As DiagnosticOperationReading In Operations
            If op IsNot Nothing Then r.Operations.Add(op)
        Next
        Return r
    End Function

End Class
