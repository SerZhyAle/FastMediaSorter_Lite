Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Threading
Imports System.Threading.Tasks

''' <summary>The repair and navigation actions of the Share Manager shell (structure/sm-shell.md 5.5; StartServer
''' added by FMSWIN-0932).</summary>
Friend Enum ShellAction
    None = 0
    EnableServerFeatures
    WorkerDetails
    ShowNetworkSettings
    RepairPort
    ShowInternetInstructions
    ShowAccount
    SignIn
    ShowExchangeService
    OpenScheduled
    ScheduledJournal
    ResumeSchedule
    PauseSchedule
    EnableAutostart
    StopLive
    OpenFolders
    OpenLive
    OpenBroadcasts
    ShowFirstSteps
    AddFolder
    ConnectPhone
    AddScheduledOperation
    SetUpExchangeServer
    ''' <summary>Starts a stopped server that has published folders, never stops one (FMSWIN-0932).</summary>
    StartServer
End Enum

''' <summary>
''' One handler for every overview, diagnostics, step and tray action (structure/sm-shell.md 5.5, spec 10-A2).
''' Pure mapping, elevation and availability rules plus the single execution point.
''' </summary>
Friend Module ShellActions

    ''' <summary>Optional hook raised after server features are enabled via elevation (used by the proposal queue).</summary>
    Friend Property OnServerFeaturesEnabled As Action

    ''' <summary>Spec 10-G1 alias for <see cref="OnServerFeaturesEnabled"/>.</summary>
    Friend Property AfterServerFeaturesEnabled As Action
        Get
            Return OnServerFeaturesEnabled
        End Get
        Set(value As Action)
            OnServerFeaturesEnabled = value
        End Set
    End Property

    ''' <summary>Optional hook to confirm port repair in a host without WinForms dependency in Core.</summary>
    Friend Property ConfirmPortRepair As Func(Of IntPtr, String, Boolean)

    ''' <summary>Maps every <see cref="DiagnosticAction"/> one-to-one to <see cref="ShellAction"/>.</summary>
    Friend Function From(action As DiagnosticAction) As ShellAction
        Select Case action
            Case DiagnosticAction.None : Return ShellAction.None
            Case DiagnosticAction.EnableAutostart : Return ShellAction.EnableAutostart
            Case DiagnosticAction.EnableServerFeatures : Return ShellAction.EnableServerFeatures
            Case DiagnosticAction.WorkerDetails : Return ShellAction.WorkerDetails
            Case DiagnosticAction.RevealNetworkPort : Return ShellAction.ShowNetworkSettings
            Case DiagnosticAction.PortRepair : Return ShellAction.RepairPort
            Case DiagnosticAction.InternetInstructions : Return ShellAction.ShowInternetInstructions
            Case DiagnosticAction.ResumeSchedule : Return ShellAction.ResumeSchedule
            Case DiagnosticAction.ScheduledJournal : Return ShellAction.ScheduledJournal
            Case DiagnosticAction.RevealScheduled : Return ShellAction.OpenScheduled
            Case DiagnosticAction.RevealAccount : Return ShellAction.ShowAccount
            Case DiagnosticAction.RevealExchangeService : Return ShellAction.ShowExchangeService
            Case DiagnosticAction.StartServer : Return ShellAction.StartServer
            Case Else : Return ShellAction.None
        End Select
    End Function

    ''' <summary>Maps legacy <see cref="OverviewAction"/> to <see cref="ShellAction"/>.</summary>
    Friend Function FromOverview(action As OverviewAction) As ShellAction
        Select Case action
            Case OverviewAction.None : Return ShellAction.None
            Case OverviewAction.EnableSharing : Return ShellAction.EnableServerFeatures
            Case OverviewAction.ShareFolders : Return ShellAction.ConnectPhone
            Case OverviewAction.OpenFolders : Return ShellAction.OpenFolders
            Case OverviewAction.SharingDetails : Return ShellAction.WorkerDetails
            Case OverviewAction.PortRepair : Return ShellAction.RepairPort
            Case OverviewAction.NetworkSettings : Return ShellAction.ShowNetworkSettings
            Case OverviewAction.AccountSettings : Return ShellAction.ShowAccount
            Case OverviewAction.OpenLiveBroadcast : Return ShellAction.OpenLive
            Case OverviewAction.OpenStreamsBroadcasts : Return ShellAction.OpenBroadcasts
            Case OverviewAction.OpenScheduled : Return ShellAction.OpenScheduled
            Case OverviewAction.ScheduledJournal : Return ShellAction.ScheduledJournal
            Case OverviewAction.EnableAutostart : Return ShellAction.EnableAutostart
            Case OverviewAction.ResumeSchedule : Return ShellAction.ResumeSchedule
            Case OverviewAction.ExchangeServerSettings : Return ShellAction.ShowExchangeService
            Case OverviewAction.StartServer : Return ShellAction.StartServer
            Case Else : Return ShellAction.None
        End Select
    End Function

    ''' <summary>True only for the two actions that show a Windows UAC prompt (structure/sm-shell.md 5.5).</summary>
    Friend Function IsElevated(action As ShellAction) As Boolean
        Return action = ShellAction.EnableServerFeatures OrElse action = ShellAction.RepairPort
    End Function

    Friend Function CanRun(action As ShellAction) As Boolean
        Return CanRun(action, AutostartManager.IsPackaged(), ServerFeatures.IsEnabled())
    End Function

    Friend Function CanRun(action As ShellAction, isPackaged As Boolean, serverFeaturesOn As Boolean) As Boolean
        Select Case action
            Case ShellAction.None
                Return False
            Case ShellAction.EnableAutostart
                Return Not isPackaged
            Case ShellAction.AddFolder, ShellAction.ConnectPhone, ShellAction.StartServer
                Return serverFeaturesOn
            Case Else
                Return True
        End Select
    End Function

    Friend Function DisabledReason(action As ShellAction) As String
        Return DisabledReason(action, AutostartManager.IsPackaged(), ServerFeatures.IsEnabled())
    End Function

    Friend Function DisabledReason(action As ShellAction, isPackaged As Boolean, serverFeaturesOn As Boolean) As String
        Select Case action
            Case ShellAction.EnableAutostart
                If isPackaged Then Return Localization.T("Автозапуск установленной версии из Store управляется в настройках Windows.")
            Case ShellAction.AddFolder, ShellAction.ConnectPhone, ShellAction.StartServer
                If Not serverFeaturesOn Then Return Localization.T("Сначала включите функции сервера.")
        End Select
        Return ""
    End Function

    ''' <summary>Resets SFTP usage counters through the worker. Returns Nothing on success or the refusal sentence
    ''' (<see cref="ShareController.ResetFailureText"/>) on failure; never returns exception text.</summary>
    Friend Async Function ResetCountersAsync() As Task(Of String)
        Try
            Dim current As ManagerSnapshot = ManagerSnapshotService.Instance.Current
            If current.Counters.TotalConnections > 0 Then
                ShareSettings.WriteFirstStepsPhoneSeen(True)
            End If
            Dim resp As WorkerResponse = Await ShareController.ResetStatsAsync().ConfigureAwait(False)
            Dim failure As String = ShareController.ResetFailureText(resp)
            If String.IsNullOrEmpty(failure) Then
                If resp IsNot Nothing AndAlso resp.Status IsNot Nothing Then
                    ManagerSnapshotService.Instance.NoteWorkerStatus(resp.Status)
                End If
                Await ManagerSnapshotService.Instance.RefreshLocalAsync(CancellationToken.None).ConfigureAwait(False)
                Return Nothing
            End If
            Return failure
        Catch ex As Exception
            AppFileLogger.LogException("Share Manager: reset counters", ex)
            Return ShareController.ResetFailureText(Nothing)
        End Try
    End Function

    ''' <summary>Runs one shell action against <paramref name="session"/>.</summary>
    Friend Async Function Run(action As ShellAction, session As IShellSession) As Task
        Await Run(action, session, CancellationToken.None).ConfigureAwait(False)
    End Function

    Friend Async Function Run(action As ShellAction, session As IShellSession, ct As CancellationToken) As Task
        Select Case action
            Case ShellAction.None
                Return

            Case ShellAction.EnableServerFeatures
                Dim res As ServerFeatures.EnableResult = Await Task.Run(Function() ServerFeatures.EnableViaElevation(), ct).ConfigureAwait(False)
                If res = ServerFeatures.EnableResult.Enabled Then
                    Await ManagerSnapshotService.Instance.RefreshLocalAsync(ct).ConfigureAwait(False)
                    OnServerFeaturesEnabled?.Invoke()
                ElseIf res = ServerFeatures.EnableResult.Declined Then
                    session?.Notify(HostingText.ManageResultLine(ServiceControl.ManageResult.Declined), True)
                Else
                    session?.Notify(Localization.T("Не удалось открыть порт в брандмауэре Windows."), True)
                End If

            Case ShellAction.RepairPort
                Await PortRepairFlow.RunAsync(session, ct).ConfigureAwait(False)

            Case ShellAction.EnableAutostart
                If AutostartManager.IsPackaged() Then
                    session?.Notify(DisabledReason(ShellAction.EnableAutostart, True, ServerFeatures.IsEnabled()), True)
                    Return
                End If
                AutostartManager.SetEnabled(True)
                Dim settings As New ShareSettings()
                settings.Load()
                settings.AutostartEnabled = AutostartManager.IsEnabled()
                settings.Save()
                Await ManagerSnapshotService.Instance.RefreshLocalAsync(ct).ConfigureAwait(False)

            Case ShellAction.ResumeSchedule
                If Not Await Task.Run(Function() ScheduledHost.Engine.TrySetPaused(False), ct).ConfigureAwait(False) Then
                    session?.Notify(ScheduledText.IssueText(New ScheduledIssue(ScheduledIssueCode.StoreBusy)), True)
                End If
                Await ManagerSnapshotService.Instance.RefreshLocalAsync(ct).ConfigureAwait(False)

            Case ShellAction.PauseSchedule
                If Await Task.Run(Function() ScheduledHost.Engine.TrySetPaused(True), ct).ConfigureAwait(False) Then
                    session?.Notify(Localization.T("Расписание приостановлено."), False)
                Else
                    session?.Notify(ScheduledText.IssueText(New ScheduledIssue(ScheduledIssueCode.StoreBusy)), True)
                End If
                Await ManagerSnapshotService.Instance.RefreshLocalAsync(ct).ConfigureAwait(False)

            Case ShellAction.StopLive
                LiveBroadcastHost.StopOnAir()
                Await ManagerSnapshotService.Instance.RefreshLocalAsync(ct).ConfigureAwait(False)

            Case ShellAction.WorkerDetails
                session?.Navigate("overview", "check.worker")

            Case ShellAction.ShowNetworkSettings
                session?.Navigate("network", "access")

            Case ShellAction.ShowInternetInstructions
                session?.Navigate("internet", "router")

            Case ShellAction.ShowAccount
                session?.Navigate("exchange-account", Nothing)

            Case ShellAction.SignIn
                session?.Navigate("exchange-account", "sign-in")

            Case ShellAction.ShowExchangeService
                session?.OpenWindow("exchange-server", "exchange-network")

            Case ShellAction.OpenScheduled
                session?.OpenWindow("scheduled-manager", "scheduled")

            Case ShellAction.ScheduledJournal
                session?.OpenWindow("scheduled-history", "scheduled-history")

            Case ShellAction.OpenFolders
                session?.Navigate("folders", Nothing)

            Case ShellAction.OpenLive
                session?.Navigate("live", Nothing)

            Case ShellAction.OpenBroadcasts
                session?.Navigate("broadcasts", Nothing)

            Case ShellAction.ShowFirstSteps
                session?.Navigate("overview", "first-steps")

            Case ShellAction.AddFolder
                If Not CanRun(ShellAction.AddFolder) Then
                    session?.Notify(DisabledReason(ShellAction.AddFolder), True)
                    Return
                End If
                session?.Navigate("folders", "add-folder")

            Case ShellAction.ConnectPhone
                If Not CanRun(ShellAction.ConnectPhone) Then
                    session?.Notify(DisabledReason(ShellAction.ConnectPhone), True)
                    Return
                End If
                session?.Navigate("phone", "code")

            Case ShellAction.AddScheduledOperation
                session?.OpenWindow("scheduled-manager", "scheduled:add")

            Case ShellAction.SetUpExchangeServer
                session?.OpenWindow("exchange-server", "setup")

            Case ShellAction.StartServer
                If Not CanRun(ShellAction.StartServer) Then
                    session?.Notify(DisabledReason(ShellAction.StartServer), True)
                    Return
                End If
                ' The folders were served before, so their access is already granted: no question is asked here.
                ' Stays on the caller's context: ShareServing.Changed listeners refresh the window.
                Dim outcome As ServeOutcome = Await ShareServing.Current.StartAsync(Nothing)
                If outcome IsNot Nothing AndAlso outcome.Hint.Length > 0 Then
                    session?.Notify(outcome.Hint, outcome.Refused.Length > 0 OrElse outcome.Kind = ServeOutcomeKind.NothingToServe)
                End If
                Await ManagerSnapshotService.Instance.RefreshLocalAsync(ct).ConfigureAwait(False)
        End Select
    End Function

End Module
