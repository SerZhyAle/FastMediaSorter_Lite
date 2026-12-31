Imports System.Collections.Generic
Imports System.Drawing
Imports System.Runtime.InteropServices
Imports System.Text
Imports System.Threading
Imports System.Windows.Forms
Imports AppCommandsLib = FastMediaSorterCompanion.AppCommands

''' <summary>
''' Tray-resident application host. Companion is ALWAYS tray-resident (its normal
''' state, not the close-to-tray crutch the viewer needed) - so a bare launch shows no
''' window, just the notify icon and a hidden receiver window for the
''' viewer -&gt; Companion wake handshake (WM_COPYDATA). Owns the single reusable
''' MainWindow and, on launch, silently resumes sharing if the user ever shared
''' before (ResumeShareIfEnabled analogue).
''' </summary>
Partial Friend NotInheritable Class TrayContext
    Inherits ApplicationContext

    Private ReadOnly _notifyIcon As NotifyIcon
    Private ReadOnly _messageWindow As MessageWindow
    Private _trayIcon As Icon
    Private _lightTaskbar As Boolean
    Private _trayState As TrayState = TrayState.Idle
    Private _trayTooltipText As String = ProductNames.ShareManager
    Private _trayMenuOpen As Boolean
    Private ReadOnly _uiSync As SynchronizationContext
    Private _serverDelegatesSet As Boolean
    Private _disposed As Boolean
    Private ReadOnly _freshProfile As Boolean
    Private _pendingStartupRequest As LandingRequest
    Private _pendingStartupFolder As String = ""
    Private _pendingStartupWelcomeDue As Boolean
    Private _pendingCircleSwitch As Boolean
    Private _pendingCircleOpenDrives As Boolean
    Private _pendingCircleSignOut As Boolean
    Private ReadOnly _circleNotifyGate As New Object()
    Private _circleNotifyTask As Task
    Private _trackedShellWindow As Sza.UiKit.Shell.KitWindow
    Private _lastRailBroadcastsOffered As Boolean
    Private _lastRailDiskSharingSupported As Boolean
    ''' <summary>Spec 230: the clipboard functions' one coordinator, shared with the main window - one operation at a time holds
    ''' across the window's buttons, these tray items and a desktop shortcut's wake.</summary>
    Private ReadOnly _clipboard As ClipboardCoordinator = ClipboardCoordinator.Current
    Private ReadOnly _diskLetterTimer As System.Windows.Forms.Timer
    Private _diskLetterFetchInFlight As Boolean

    ''' <param name="windowRequested">The launch itself asked for the window (the viewer's Share
    ''' Manager button, --show). Such a request always wins over the startup option.</param>
    ''' <param name="silentLaunch">The logon autostart (--tray). Suppresses even the
    ''' "I am in the tray" hint, so a boot stays completely quiet.</param>
    ''' <param name="addResourceRequested">Spec 215: the launch also asked for the guided add-resource flow.</param>
    ''' <param name="schedulePayload">Ticket 222: "::fms-schedule::" + a folder.</param>
    ''' <param name="addResourceCameraRequested">Spec 227: camera QR scan.</param>
    ''' <param name="broadcastPayload">Ticket L0316: "::fms-broadcast::" + a path.</param>
    ''' <param name="pageId">Spec 10-G2: optional <c>show --page</c> target on cold start.</param>
    Friend Sub New(initialFolder As String, Optional windowRequested As Boolean = False, Optional silentLaunch As Boolean = False,
                   Optional addResourceRequested As Boolean = False, Optional schedulePayload As String = "",
                   Optional addResourceCameraRequested As Boolean = False, Optional broadcastPayload As String = "",
                   Optional pageId As String = "", Optional exchangeServerRequested As Boolean = False,
                   Optional circleSwitchRequested As Boolean = False, Optional circleOpenDrivesRequested As Boolean = False,
                   Optional circleSignOutRequested As Boolean = False)
        ' Capture before resume or a window can write any manager settings. Silent/folder launches only leave the pending marker.
        _freshProfile = ManagerWelcomeStore.CaptureFreshProfile()
        Dim welcomeDue As Boolean = WorkerProcess.IsAvailable() AndAlso ManagerWelcomeModel.ShouldOpen(ManagerWelcomeStore.State(), _freshProfile, silentLaunch OrElse circleSwitchRequested OrElse circleOpenDrivesRequested OrElse circleSignOutRequested, Not String.IsNullOrEmpty(initialFolder))
        _lightTaskbar = ShareIcons.IsLightTaskbar()
        _trayIcon = ShareIcons.CreateTrayIcon(_lightTaskbar, _trayState)

        _notifyIcon = New NotifyIcon() With {
            .Icon = _trayIcon,
            .Text = ProductNames.ShareManager,
            .Visible = True
        }
        _notifyIcon.ContextMenuStrip = BuildMenu()
        _uiSync = SynchronizationContext.Current
        AddHandler _notifyIcon.MouseDown, AddressOf OnTrayIconMouseDown
        AddHandler _notifyIcon.MouseUp, AddressOf OnTrayIconMouseUp
        AddHandler _notifyIcon.DoubleClick, Sub() LandOn(LandingIntent.Overview, LandingSource.Tray)
        AddHandler UiLanguage.Changed, AddressOf OnLanguageChanged
        AddHandler _clipboard.StateChanged, AddressOf OnClipboardStateChanged
        AddHandler _clipboard.Finished, AddressOf OnClipboardFinished
        AddHandler ManagerSnapshotService.Instance.Changed, AddressOf OnSnapshotChanged
        AddHandler ExchangeDeviceHost.AgentChanged, AddressOf OnExchangeAgentChanged

        _messageWindow = New MessageWindow()
        _messageWindow.StageFolder = AddressOf StageFolder
        AddHandler _messageWindow.CommandAccepted, AddressOf OnPayloadReceived
        AddHandler _messageWindow.AppCommandReceived, AddressOf RunAppCommand
        AddHandler _messageWindow.TaskbarThemeChanged, AddressOf RefreshTaskbarInk
        AddHandler _messageWindow.DrivesChanged, AddressOf OnDrivesChanged
        AddHandler Application.Idle, AddressOf OnFirstIdle

        _diskLetterTimer = New System.Windows.Forms.Timer With {.Interval = 30000}
        AddHandler _diskLetterTimer.Tick, AddressOf OnDiskLetterTimerTick
        _diskLetterTimer.Start()
        StartProgramState()     ' PROGRAM-STATE 0.1 (TrayContext.ProgramState.vb)

        ' Resume sharing silently if it was ever started - covers the "dedicated
        ' server" scenario where Companion autostarts into the tray with no window.
        Dim resumed As Task = ResumeShareIfEnabled()

        ' The device agent of the exchange (ticket 180). Dormant unless the client gate is open AND an account is configured or a Google
        ' Drive sign-in is stored (ticket 269 P2: then the agent only serves the Drive listing, with no connection): with none of
        ' these, no agent is even constructed - no connection, no pipe, no registry value, no file.
        RegisterRemoteCommandHost()     ' FMSWIN-0373 P5: the host of remote commands, registered BEFORE the agent can receive one (TrayContext.RemoteCommand.vb)
        ExchangeDeviceHost.FilesReceivedHandler = AddressOf OnExchangeFilesReceived
        ' The offered drives and folders of personal mode reach the other devices without a click: after linking, after a switch to
        ' personal mode and at every start (FMSWIN-1444). Dormant outside a linked personal circle.
        ExchangeDeviceAgent.PersonalOfferedPublisher = AddressOf PublishPersonalOffered
        ShareServing.Current.ServedListTaken = AddressOf OnServedListTaken
        AddHandler ExchangeAccessModes.ShareManager.Changed, AddressOf OnAccessModeChanged
        ExchangeDeviceHost.StartIfConfigured()
        Dim offered As Task = PublishPersonalOfferedAtStartAsync(resumed)
        ' The Google Drive channel (spec 203 section 5.10). Same dormant rule: with the gate shut, or with no stored sign-in, nothing is
        ' constructed and nothing is asked of Google; with a stored sign-in the poller starts and tells the page if Google lost it.
        If ExchangeFeatures.IsEnabled() Then DriveChannelHosts.StartIfSignedIn()
        ' A PC that runs the exchange server joins it by itself: one silent, bounded background effort, only where the server component is
        ' installed, no account is configured and the person has not disconnected on purpose (ExchangeLocalJoin).
        ExchangeLocalJoinHost.Start()
        ' Scheduled file operations (ticket 222): the engine lives in this tray process and nowhere else - it
        ' loads the stored operations and arms them. Not behind the Share opt-in (no port, no firewall).
        ScheduledHost.NotifyErrorHandler = AddressOf OnScheduledNotifyError
        ' Window-to-window hooks routed through ShareLanding (spec 10-G1).
        ExternalControlLauncher.OpenManagerSettingsPage = AddressOf LandOnSettings
        ManagerPageContext.OpenShareManager = AddressOf LandOnOverview
        ServerWindowSpec.OpenShareManager = AddressOf LandOnOverview
        KitShellSession.OpenServerWindow = Sub(targetPage) ShowExchangeServerKit(targetPage)
        ShellActions.AfterServerFeaturesEnabled = AddressOf OnServerFeaturesEnabledFromShell
        ShellActions.ConfirmPortRepair = AddressOf ConfirmPortRepairPrompt
        ScheduledHost.Start()

        Dim startupFolder As String = ""
        If Not String.IsNullOrEmpty(initialFolder) Then
            Dim startupCommand As CompanionCommand = CompanionCommand.Parse(initialFolder)
            If startupCommand.Kind = CompanionCommandKind.ShareFolder Then
                StageFolder(startupCommand)
                startupFolder = startupCommand.Folder
            End If
        End If
        Dim startupPlan As New LaunchPlan With {
            .SilentTray = silentLaunch,
            .WindowRequested = windowRequested,
            .AddResourceRequested = addResourceRequested,
            .AddResourceCameraRequested = addResourceCameraRequested,
            .SchedulePayload = If(schedulePayload, ""),
            .BroadcastPayload = If(broadcastPayload, ""),
            .Folder = startupFolder,
            .PageId = If(pageId, ""),
            .ExchangeServerRequested = exchangeServerRequested,
            .CircleSwitchRequested = circleSwitchRequested,
            .CircleOpenDrivesRequested = circleOpenDrivesRequested,
            .CircleSignOutRequested = circleSignOutRequested
        }
        _pendingCircleSwitch = circleSwitchRequested
        _pendingCircleOpenDrives = circleOpenDrivesRequested
        _pendingCircleSignOut = circleSignOutRequested
        _pendingStartupRequest = ShareLanding.ColdStartRequest(startupPlan)
        _pendingStartupFolder = startupFolder
        _pendingStartupWelcomeDue = welcomeDue

        AddHandler LiveOnAirState.Current.Changed, AddressOf OnLiveOnAirChanged
        LiveOnAirState.Current.Attach()
        LiveChip.OpenPage = Sub(targetPageId) ShowShareMainKit(targetPageId)
        LiveChip.EnsureAttached(ManagerPageContext.Current)
    End Sub

    ''' <summary>The one on-air case the tray reports itself (structure/sm-broadcasts.md 6.4): the source ended while
    ''' W1 is hidden. Icon, tooltip and rows follow ManagerSnapshotService (10-F) through LiveBroadcastHost.StateChanged.</summary>
    Private NotInheritable Class HandleOwner
        Implements IWin32Window

        Private ReadOnly _handle As IntPtr

        Friend Sub New(handle As IntPtr)
            _handle = handle
        End Sub

        Public ReadOnly Property Handle As IntPtr Implements IWin32Window.Handle
            Get
                Return _handle
            End Get
        End Property
    End Class

    Private Shared Function ConfirmPortRepairPrompt(ownerHandle As IntPtr, prompt As String) As Boolean
        Dim owner As IWin32Window = If(ownerHandle <> IntPtr.Zero, New HandleOwner(ownerHandle), Nothing)
        Return ManagerBox.Show(owner, prompt, Localization.T("Брандмауэр Windows"),
                               MessageBoxButtons.YesNo, MessageBoxIcon.Question) = DialogResult.Yes
    End Function

    Private Sub OnLiveOnAirChanged(change As LiveOnAirChange)
        If change <> LiveOnAirChange.SourceEnded Then Return
        DispatchSourceEndedNotice(_uiSync, AddressOf ShowLiveSourceEndedNotice)
    End Sub

    Friend Shared Sub DispatchSourceEndedNotice(uiContext As SynchronizationContext, showNotice As Action)
        If uiContext IsNot Nothing AndAlso SynchronizationContext.Current IsNot uiContext Then
            ' A modal WPF frame can install a different context on the same thread.
            uiContext.Post(Sub(state) showNotice(), Nothing)
            Return
        End If
        showNotice()
    End Sub

    Private Sub ShowLiveSourceEndedNotice()
        If _disposed Then Return
        Dim w As Sza.UiKit.Shell.KitWindow = KitWindows.Find("share-main")
        Dim w1Shown As Boolean = (w IsNot Nothing AndAlso w.IsVisible)
        If w1Shown Then Return
        Dim sentence As String = LiveSessionState.Current.LastRefusal
        If String.IsNullOrEmpty(sentence) Then Return
        ShowTrayNotice(If(sentence.Length > 250, sentence.Substring(0, 250), sentence))
    End Sub

    Private Sub RefreshTaskbarInk()
        If _disposed Then Return
        ApplyTrayIcon(ShareIcons.IsLightTaskbar(), _trayState)
    End Sub

    Private Sub ApplyTrayIcon(lightTaskbar As Boolean, state As TrayState)
        If _disposed Then Return
        If lightTaskbar = _lightTaskbar AndAlso state = _trayState Then Return

        Dim nextIcon As Icon = ShareIcons.CreateTrayIcon(lightTaskbar, state)
        If nextIcon Is Nothing Then Return
        Dim previousIcon As Icon = _trayIcon
        Try
            _notifyIcon.Icon = nextIcon
        Catch
            nextIcon.Dispose()
            Throw
        End Try
        _trayIcon = nextIcon
        _lightTaskbar = lightTaskbar
        _trayState = state
        previousIcon?.Dispose()
    End Sub

    ''' <summary>The option that decides whether a plain start shows its window. Read fresh
    ''' from the settings store (the window may have flipped it in an earlier session);
    ''' any failure degrades to the default, off.</summary>
    Private Shared Function WantsWindowOnStartup() As Boolean
        Try
            Dim s As New ShareSettings()
            s.Load()
            Return s.OpenWindowOnStartup
        Catch
            Return False
        End Try
    End Function

    ''' <summary>"It did start, it is over here" - a brief balloon shown when a hand-made
    ''' launch keeps its window closed because the startup option is off. Never shown for
    ''' the logon autostart (that one must stay silent) and best-effort: a shell with
    ''' notifications suppressed simply drops it.</summary>
    Private Sub ShowTrayHint()
        Try
            _notifyIcon.ShowBalloonTip(4000,
                ProductNames.ShareManager,
                Localization.T("Менеджер работает в трее. Двойной щелчок по значку открывает окно."),
                ToolTipIcon.Info)
        Catch
        End Try
    End Sub

    ''' <summary>Pure menu shell with all named rows for unit tests (<c>TrayMenuTests</c>, spec 10-F).</summary>
    Friend Shared Function CreateMenuShellForTests() As ContextMenuStrip
        Return CreateMenuShell()
    End Function

    Private Shared Function CreateMenuShell() As ContextMenuStrip
        Dim menu As New ContextMenuStrip()

        ' Primary action - open the Share Manager window. No row sets a font: this menu is the system-menu variant.
        Dim miOpen As New ToolStripMenuItem(Localization.T("Открыть менеджер общего доступа")) With {.Name = "trayOpen"}
        menu.Items.Add(miOpen)
        menu.Items.Add(New ToolStripSeparator())

        ' "Share..": open the share / phone code flow.
        Dim miShare As New ToolStripMenuItem(Localization.T("Поделиться..")) With {.Name = "trayShare"}
        menu.Items.Add(miShare)

        ' Broadcasts for StreamsPlayer (spec 159): starts hidden until the snapshot confirms support.
        Dim miBroadcasts As New ToolStripMenuItem(Localization.T("Трансляции для StreamsPlayer..")) With {.Name = "trayBroadcasts", .Visible = False}
        menu.Items.Add(miBroadcasts)

        ' Live broadcast (ticket 199): starts hidden behind LiveBroadcastHost.Offered().
        Dim miLive As New ToolStripMenuItem(Localization.T("Живая трансляция..")) With {.Name = "trayLive", .Visible = False}
        menu.Items.Add(miLive)
        Dim miLiveStop As New ToolStripMenuItem(Localization.T("Остановить трансляцию")) With {.Name = "trayLiveStop", .Visible = False}
        menu.Items.Add(miLiveStop)

        ' Spec 230: clipboard through the server, hidden without an account.
        Dim miSend As New ToolStripMenuItem(Localization.T("Отправить буфер на сервер")) With {.Name = "clipboardTraySend", .Visible = False}
        Dim miGet As New ToolStripMenuItem(Localization.T("Получить буфер с сервера")) With {.Name = "clipboardTrayGet", .Visible = False}
        Dim miCancel As New ToolStripMenuItem(Localization.T("Отмена")) With {.Name = "clipboardTrayCancel", .Visible = False}
        menu.Items.Add(miSend)
        menu.Items.Add(miGet)
        menu.Items.Add(miCancel)

        ' Scheduled file operations (ticket 222): separator hides with the rows; trayRunAll retired in 10-F.
        Dim scheduledSeparator As New ToolStripSeparator With {.Name = "trayScheduledSeparator", .Available = False}
        menu.Items.Add(scheduledSeparator)
        Dim miScheduled As New ToolStripMenuItem(Localization.T("Операции по расписанию")) With {.Name = "trayScheduled", .Visible = False}
        menu.Items.Add(miScheduled)
        Dim miPause As New ToolStripMenuItem(Localization.T("Приостановить расписание")) With {.Name = "trayPause", .Visible = False}
        menu.Items.Add(miPause)

        Dim exchangeSeparator As New ToolStripSeparator With {.Name = "trayExchangeSeparator", .Available = False}
        menu.Items.Add(exchangeSeparator)
        Dim miExchange As New ToolStripMenuItem(ExchangeText.TrayItem(ExchangeRunKind.Unreadable)) With {.Name = "trayExchange", .Visible = False}
        menu.Items.Add(miExchange)

        menu.Items.Add(New ToolStripSeparator())
        Dim settingsItem As New ToolStripMenuItem(Localization.T("Настройки менеджера")) With {.Name = "traySettings"}
        menu.Items.Add(settingsItem)

        Dim miDesc As New ToolStripMenuItem(Localization.T("Описание..")) With {.Name = "trayDescription"}
        menu.Items.Add(miDesc)

        Dim miStop As New ToolStripMenuItem(Localization.T("Выключить общий доступ")) With {.Name = "trayStopSharing"}
        menu.Items.Add(miStop)

        menu.Items.Add(New ToolStripSeparator())

        Dim miViewer As New ToolStripMenuItem(Localization.TF("Открыть {0}", ProductNames.ShortLegacy)) With {.Name = "trayViewer"}
        menu.Items.Add(miViewer)

        Dim miExit As New ToolStripMenuItem(Localization.T("Выход")) With {.Name = "trayExit"}
        menu.Items.Add(miExit)

        Return menu
    End Function

    Private Function BuildMenu() As ContextMenuStrip
        Dim menu As ContextMenuStrip = CreateMenuShell()

        AddHandler Row(menu, "trayOpen").Click, Sub() LandOn(LandingIntent.Overview, LandingSource.Tray)
        AddHandler Row(menu, "trayShare").Click, Sub() LandOn(LandingIntent.Share, LandingSource.Tray)
        AddHandler Row(menu, "trayBroadcasts").Click, Sub() LandOn(LandingIntent.Broadcasts, LandingSource.Tray)
        AddHandler Row(menu, "trayLive").Click, Sub() LandOn(LandingIntent.Live, LandingSource.Tray)
        AddHandler Row(menu, "trayLiveStop").Click, Sub()
                                                        Dim t As Task = ShellActions.Run(ShellAction.StopLive, Nothing)
                                                    End Sub
        AddHandler Row(menu, "clipboardTraySend").Click, Sub() BeginClipboard(isSend:=True)
        AddHandler Row(menu, "clipboardTrayGet").Click, Sub() BeginClipboard(isSend:=False)
        AddHandler Row(menu, "clipboardTrayCancel").Click, Sub() _clipboard.Cancel()
        AddHandler Row(menu, "trayScheduled").Click, Sub() LandOn(LandingIntent.Scheduled, LandingSource.Tray)
        AddHandler Row(menu, "trayPause").Click, Sub() OnTrayPauseClicked()
        AddHandler Row(menu, "trayExchange").Click, Sub() LandOn(LandingIntent.Exchange, LandingSource.Tray)
        AddHandler Row(menu, "traySettings").Click, Sub() LandOn(LandingIntent.Settings, LandingSource.Tray)
        AddHandler Row(menu, "trayDescription").Click, Sub() NetworkInfo.OpenInBrowser(ShareLinks.Localized(ShareGuide.SiteGuideUrl))
        AddHandler Row(menu, "trayStopSharing").Click, Sub() TrayStop()
        AddHandler Row(menu, "trayViewer").Click, Sub() LaunchViewer()
        AddHandler Row(menu, "trayExit").Click, Sub() OnExitClicked()

        AddHandler menu.Opening, AddressOf OnTrayMenuOpening
        AddHandler menu.Closed, AddressOf OnTrayMenuClosed
        Return menu
    End Function

    ''' <summary>Pure helper: returns an empty tray tooltip while the tray context menu is open so Windows does not
    ''' leave the shell tooltip floating over the menu items (FMSWIN-1067).</summary>
    Friend Shared Function ResolveTrayTooltipText(menuOpen As Boolean, text As String) As String
        If menuOpen Then Return ""
        Return If(text, "")
    End Function

    Private Sub SetTrayTooltipText(text As String)
        _trayTooltipText = If(text, "")
        ApplyTrayTooltipText()
    End Sub

    Private Sub ApplyTrayTooltipText()
        If _disposed OrElse _notifyIcon Is Nothing Then Return
        Try
            _notifyIcon.Text = ResolveTrayTooltipText(_trayMenuOpen, _trayTooltipText)
        Catch ex As Exception When TypeOf ex Is ArgumentException OrElse TypeOf ex Is InvalidOperationException
        End Try
    End Sub

    Private Sub OnTrayIconMouseDown(sender As Object, e As MouseEventArgs)
        If _disposed OrElse e Is Nothing OrElse e.Button <> MouseButtons.Right Then Return
        If _notifyIcon Is Nothing Then Return
        Try
            _notifyIcon.Text = ""
        Catch ex As Exception When TypeOf ex Is ArgumentException OrElse TypeOf ex Is InvalidOperationException
        End Try
    End Sub

    Private Sub OnTrayIconMouseUp(sender As Object, e As MouseEventArgs)
        If _disposed OrElse e Is Nothing OrElse e.Button <> MouseButtons.Right Then Return
        If Not _trayMenuOpen Then ApplyTrayTooltipText()
    End Sub

    Private Sub OnTrayMenuClosed(sender As Object, e As ToolStripDropDownClosedEventArgs)
        If _disposed Then Return
        _trayMenuOpen = False
        ApplyTrayTooltipText()
    End Sub

    Private Sub OnTrayMenuOpening(sender As Object, e As System.ComponentModel.CancelEventArgs)
        Dim menu As ContextMenuStrip = TryCast(sender, ContextMenuStrip)
        If menu Is Nothing OrElse _disposed Then Return
        _trayMenuOpen = True
        ApplyTrayTooltipText()
        Try
            Dim snapshot As ManagerSnapshot = ManagerSnapshotService.Instance.Current
            Dim sharingInstalled As Boolean = KitParts().Has("sharing")
            Dim serverFeaturesOn As Boolean = ServerFeatures.IsEnabled()
            Dim liveOffered As Boolean = LiveBroadcastHost.Offered()
            Dim live As LiveProducerState = If(liveOffered, LiveBroadcastHost.Controller().State, Nothing)
            Dim liveRunning As Boolean = live IsNot Nothing AndAlso live.Running
            Dim liveSource As String = If(live IsNot Nothing, live.DisplayTitle(), "")
            Dim clipboardOffered As Boolean = _clipboard.IsOffered()
            Dim clipboardRunning As Boolean = _clipboard.IsRunning
            Dim scheduledOffered As Boolean = ScheduledHost.IsOffered()
            Dim scheduledCount As Integer = 0
            Dim scheduledPaused As Boolean = False
            Dim scheduledHint As String = ""
            If scheduledOffered Then
                Dim engine As ScheduledEngine = ScheduledHost.Engine
                scheduledCount = engine.Snapshot().Count
                scheduledPaused = engine.Paused
                Dim failure As ScheduledFailureInfo = engine.LastFailure
                scheduledHint = If(failure Is Nothing, "", ScheduledText.FailureHint(failure))
            End If
            Dim viewerPresent As Boolean = ViewerExePath().Length > 0

            ApplyTrayMenu(menu, snapshot, sharingInstalled, serverFeaturesOn,
                          liveOffered, liveRunning, liveSource,
                          clipboardOffered, clipboardRunning,
                          scheduledOffered, scheduledCount, scheduledPaused, scheduledHint,
                          viewerPresent)

            If DateTime.Now - snapshot.TakenAt > TimeSpan.FromSeconds(5) Then
                Dim ignored As Task = ManagerSnapshotService.Instance.RefreshLocalAsync(CancellationToken.None)
            End If
        Catch ex As Exception
            AppFileLogger.LogException("Tray: menu opening", ex)
        End Try
    End Sub

    ''' <summary>Pure memory-only application of snapshot and runtime flags to the tray menu (structure/sm-shell.md 7.1-7.2, spec 10-F).</summary>
    Friend Shared Sub ApplyTrayMenu(menu As ContextMenuStrip,
                                    snapshot As ManagerSnapshot,
                                    sharingInstalled As Boolean,
                                    serverFeaturesOn As Boolean,
                                    liveOffered As Boolean,
                                    liveRunning As Boolean,
                                    liveSource As String,
                                    clipboardOffered As Boolean,
                                    clipboardRunning As Boolean,
                                    scheduledOffered As Boolean,
                                    scheduledCount As Integer,
                                    scheduledPaused As Boolean,
                                    scheduledHint As String,
                                    viewerPresent As Boolean)
        If menu Is Nothing Then Return
        If snapshot Is Nothing Then snapshot = ManagerSnapshot.Empty

        Row(menu, "trayShare").Visible = sharingInstalled
        Row(menu, "trayBroadcasts").Visible = snapshot.BroadcastsOffered

        Dim miLive As ToolStripItem = Row(menu, "trayLive")
        miLive.Visible = liveOffered
        If liveOffered Then
            miLive.Text = If(liveRunning,
                             Localization.TF("Идёт живая трансляция - {0}.", If(liveSource, "")),
                             Localization.T("Живая трансляция.."))
        End If
        Row(menu, "trayLiveStop").Visible = liveOffered AndAlso liveRunning

        Dim miSend As ToolStripItem = Row(menu, "clipboardTraySend")
        Dim miGet As ToolStripItem = Row(menu, "clipboardTrayGet")
        Dim miCancel As ToolStripItem = Row(menu, "clipboardTrayCancel")
        miSend.Visible = clipboardOffered
        miGet.Visible = clipboardOffered
        If clipboardOffered Then
            miSend.Text = ClipboardCoordinator.ActionText(isSend:=True)
            miGet.Text = ClipboardCoordinator.ActionText(isSend:=False)
        End If
        miSend.Enabled = Not clipboardRunning
        miGet.Enabled = Not clipboardRunning
        miCancel.Visible = clipboardOffered AndAlso clipboardRunning

        Row(menu, "trayScheduledSeparator").Available = scheduledOffered
        Dim miScheduled As ToolStripItem = Row(menu, "trayScheduled")
        miScheduled.Visible = scheduledOffered
        miScheduled.ToolTipText = If(scheduledHint, "")
        Dim pauseVisible As Boolean = scheduledOffered AndAlso scheduledCount > 0
        Dim miPause As ToolStripItem = Row(menu, "trayPause")
        miPause.Visible = pauseVisible
        If pauseVisible Then
            miPause.Text = Localization.T(If(scheduledPaused, "Возобновить расписание", "Приостановить расписание"))
        End If

        Dim exchangeVisible As Boolean = snapshot.ExchangeServerInstalled
        Row(menu, "trayExchangeSeparator").Available = exchangeVisible
        Dim miExchange As ToolStripItem = Row(menu, "trayExchange")
        miExchange.Visible = exchangeVisible
        If exchangeVisible Then
            miExchange.Text = ExchangeText.TrayItem(snapshot.ExchangeServerKind)
        End If

        Row(menu, "trayDescription").Visible = sharingInstalled
        Dim miStop As ToolStripItem = Row(menu, "trayStopSharing")
        miStop.Visible = sharingInstalled AndAlso serverFeaturesOn
        miStop.Enabled = snapshot.Tray = TrayState.Sharing OrElse
                         (liveRunning AndAlso snapshot.Part("sharing").Mark = OverviewMark.Working)
        Row(menu, "trayViewer").Visible = viewerPresent
    End Sub

    Private Shared Function Row(menu As ContextMenuStrip, name As String) As ToolStripItem
        Return menu.Items(name)
    End Function

    Private Async Sub OnTrayPauseClicked()
        Try
            If Not ScheduledHost.IsOffered() Then Return
            Dim engine As ScheduledEngine = ScheduledHost.Engine
            Dim wasPaused As Boolean = engine.Paused
            Await ShellActions.Run(If(wasPaused, ShellAction.ResumeSchedule, ShellAction.PauseSchedule), Nothing)
            Dim notice As String = If(engine.Paused = wasPaused,
                                      ScheduledText.IssueText(New ScheduledIssue(ScheduledIssueCode.StoreBusy)),
                                      Localization.T(If(wasPaused, "Расписание возобновлено.", "Расписание приостановлено.")))
            Dim w As Sza.UiKit.Shell.KitWindow = KitWindows.Find("share-main")
            If w IsNot Nothing AndAlso w.IsVisible Then
                ManagerPageContext.LiveSession?.Notify(notice, Sza.UiKit.Model.Tone.Neutral)
            Else
                ShowTrayNotice(notice)
            End If
        Catch ex As Exception
            AppFileLogger.LogException("Tray: pause/resume schedule", ex)
        End Try
    End Sub

    Private _exitPromptOpen As Boolean

    Private Async Function IsWorkerServingNowAsync() As Task(Of Boolean)
        If Not WorkerProcess.IsAvailable() OrElse Not ServerFeatures.IsEnabled() Then Return False
        Try
            Dim st As WorkerStatus = Await ShareController.GetStatusAsync()
            Return st IsNot Nothing AndAlso st.Running
        Catch
            Return False
        End Try
    End Function

    Private Async Function StopSharingForExitAsync() As Task(Of Boolean)
        Try
            Await ShareController.StopServerAsync(ServerStopRecord.OriginUser)
        Catch
        End Try
        _sharingNow = False
        Return Not Await IsWorkerServingNowAsync()
    End Function

    ''' <summary>«Выход» (structure/sm-shell.md 7.6): asks when a broadcast, operation, clipboard exchange, or share worker runs.</summary>
    Private Async Sub OnExitClicked()
        If _exitPromptOpen OrElse _disposed Then Return
        _exitPromptOpen = True
        Try
            Dim workerRunning As Boolean = Await IsWorkerServingNowAsync()
            If _disposed Then Return
            Dim items As IReadOnlyList(Of String) = ShellDialogs.BusyItems(_clipboard.IsRunning)
            If workerRunning OrElse items.Count > 0 Then
                KitWindows.EnsureApp()
                Dim w As Sza.UiKit.Shell.KitWindow = KitWindows.Find("share-main")
                Dim owner As IntPtr = If(w IsNot Nothing AndAlso w.IsVisible,
                                         New System.Windows.Interop.WindowInteropHelper(w).Handle, IntPtr.Zero)
                Dim outcome As Sza.UiKit.Model.DialogOutcome = Sza.UiKit.Dialogs.KitDialogs.Show(owner, ShellDialogs.ExitBusy(items, workerRunning))
                If outcome Is Nothing Then Return
                If String.Equals(outcome.AnswerId, "exit-stop", StringComparison.Ordinal) Then
                    Await StopSharingForExitAsync()
                    If Not _disposed Then StopLiveThenExit()
                    Return
                End If
                If Not String.Equals(outcome.AnswerId, "exit", StringComparison.Ordinal) Then Return
            End If
        Catch ex As Exception
            AppFileLogger.LogException("Tray: exit-busy question", ex)
        Finally
            _exitPromptOpen = False
        End Try
        If Not _disposed Then StopLiveThenExit()
    End Sub

    ''' <summary>
    ''' Open windows refresh captions in place; rebuild the tray menu after a language change.
    ''' </summary>
    Private Sub OnLanguageChanged(sender As Object, e As EventArgs)
        If _disposed Then Return
        Try
            Dim old As ContextMenuStrip = _notifyIcon.ContextMenuStrip
            _notifyIcon.ContextMenuStrip = BuildMenu()
            ' Released POSTED, not here: a switch made while this menu is open (or being dismissed)
            ' must not lose the strip under that dispatch - a synchronous Dispose pulls it out and
            ' the dismissal crashes (ObjectDisposedException, the same defect the window
            ' language menu had - UiLanguage.ShowLanguageMenu, companion.log 2026-10-03).
            If old IsNot Nothing Then
                Dim sync As System.Threading.SynchronizationContext = System.Threading.SynchronizationContext.Current
                If sync IsNot Nothing Then
                    sync.Post(
                        Sub()
                            Try : old.Dispose() : Catch : End Try
                        End Sub, Nothing)
                End If
            End If
        Catch
        End Try
        Try
            ApplyTrayState(ManagerSnapshotService.Instance.Current)
        Catch
        End Try
    End Sub

    Private Sub ShowOverviewWindow()
        LandOnOverview()
    End Sub

    Private Sub LandOnOverview()
        LandOn(LandingIntent.Overview, LandingSource.Window)
    End Sub

    Private Sub LandOnSettings(page As String)
        If String.IsNullOrEmpty(page) Then
            LandOn(LandingIntent.Settings, LandingSource.Window)
        Else
            Dim req As New LandingRequest(LandingIntent.Page, LandingSource.Window) With {.PageId = page}
            LandAsync(req)
        End If
    End Sub

    Private Sub LandOn(intent As LandingIntent, source As LandingSource)
        LandAsync(New LandingRequest(intent, source))
    End Sub

    Private Async Sub LandAsync(req As LandingRequest, Optional folder As String = "")
        Await LandNowAsync(req, folder)
    End Sub

    ''' <summary>The landing itself, for a caller that goes on only once the window is on screen: a command is answered then
    ''' (APP-COMMANDS 0.4, conformance case C24).</summary>
    Private Async Function LandNowAsync(req As LandingRequest, Optional folder As String = "") As Task
        If _disposed OrElse req Is Nothing Then Return
        Try
            If NeedsWorkerStatusForLanding(req) AndAlso ManagerSnapshotService.Instance.LastWorkerStatus Is Nothing Then
                Await ManagerSnapshotService.Instance.EnsureWorkerStatusAsync(CancellationToken.None)
            End If
            If _disposed Then Return
            ApplyLanding(ShareLanding.Resolve(req, LandingFactsNow(folder:=folder)))
        Catch ex As Exception
            AppFileLogger.LogException("Companion landing", ex)
        End Try
    End Function

    ''' <summary>True when resolving or rendering <paramref name="req"/> depends on live worker status
    ''' (broadcasts/disks availability, sharing pages on W1).</summary>
    Friend Shared Function NeedsWorkerStatusForLanding(req As LandingRequest) As Boolean
        If req Is Nothing Then Return False
        Select Case req.Intent
            Case LandingIntent.Broadcasts, LandingIntent.BroadcastPath,
                 LandingIntent.Share, LandingIntent.Folder, LandingIntent.AddResource,
                 LandingIntent.Settings, LandingIntent.Overview
                Return True
            Case LandingIntent.Page
                Return ShareLanding.WindowOf(req.PageId) = LandingWindow.W1
            Case Else
                Return False
        End Select
    End Function

    Private Sub OnServerFeaturesEnabledFromShell()
        If _disposed OrElse _proposals.PendingCount = 0 Then Return
        If _uiSync IsNot Nothing Then
            _uiSync.Post(Sub() BeginInvokeProposals(), Nothing)
        Else
            BeginInvokeProposals()
        End If
    End Sub

    ''' <summary>Applies one resolved <see cref="Landing"/> from any entry point (structure/sm-shell.md 8.1, spec 10-G1).</summary>
    Private Sub ApplyLanding(landing As Landing)
        If _disposed OrElse landing Is Nothing Then Return
        If landing.Answer <> LandingAnswer.None Then NoteAbsent(landing)
        If landing.TrayHint Then ShowTrayHint()
        Dim dialogShown As Boolean = False
        Select Case landing.Window
            Case LandingWindow.None
                Return
            Case LandingWindow.W1
                ShowShareMainKit(landing.NodeId, landing.GroupId)
            Case LandingWindow.W2
                ShowScheduledOperations(landing.DialogArg, landing.NodeId, landing.Dialog = LandingDialog.ScheduledBackupEditor)
            Case LandingWindow.W3
                ShowExchangeServerKit(landing.NodeId)
            Case LandingWindow.W4
                ShowExternalControlKit(openedFromSwitchOn:=False)
            Case LandingWindow.W5
                ShowOfferedFoldersKit()
        End Select
        If landing.WriteLanded Then FirstStepsModel.WriteLanded()
        If Not dialogShown AndAlso landing.Dialog <> LandingDialog.None AndAlso landing.Window <> LandingWindow.W2 Then
            Dim target As Landing = landing
            If _uiSync IsNot Nothing Then
                _uiSync.Post(Sub() PostLandingDialog(target), Nothing)
            Else
                PostLandingDialog(target)
            End If
        End If
    End Sub

    Private Sub NoteAbsent(landing As Landing)
        Dim text As String = If(Not String.IsNullOrEmpty(landing.Notice),
                                landing.Notice,
                                If(landing.Answer = LandingAnswer.NotInstalled,
                                   Localization.T("Компонент недоступен. Проверьте установку приложения."),
                                   Localization.T("Эта страница сейчас недоступна.")))
        Dim w As Sza.UiKit.Shell.KitWindow = KitWindows.Find("share-main")
        If w IsNot Nothing AndAlso w.IsVisible AndAlso landing.Window = LandingWindow.W1 Then
            ManagerPageContext.LiveSession?.Notify(text, Sza.UiKit.Model.Tone.Warning)
        Else
            Try
                _notifyIcon.ShowBalloonTip(8000, ProductNames.ShareManager, text, ToolTipIcon.Info)
            Catch
            End Try
        End If
    End Sub

    Private Sub PostLandingDialog(landing As Landing)
        If _disposed OrElse landing Is Nothing Then Return
        Select Case landing.Dialog
            Case LandingDialog.FolderProposal
                BeginInvokeProposals()
            Case LandingDialog.ResourceAdd, LandingDialog.CameraScan
                BeginKitAddResource(landing.Dialog = LandingDialog.CameraScan)
            Case LandingDialog.BroadcastCreate
                ShowBroadcastsWindow(landing.DialogArg)
            Case LandingDialog.ScheduledEditor
                ShowScheduledOperations(landing.DialogArg)
            Case LandingDialog.ScheduledBackupEditor
                ShowScheduledOperations(landing.DialogArg, "scheduled", initialBackup:=True)
        End Select
    End Sub

    Private Function LandingFactsNow(Optional folder As String = "",
                                     Optional firstStartDueOverride As Boolean? = Nothing) As LandingFacts
        Dim parts As ManagerInstalledParts = KitParts()
        parts.Reload()
        Dim s As ManagerSnapshot = ManagerSnapshotService.Instance.Current
        Dim firstStartDue As Boolean = If(firstStartDueOverride.HasValue,
                                          firstStartDueOverride.Value,
                                          WorkerProcess.IsAvailable() AndAlso ManagerWelcomeModel.ShouldOpen(ManagerWelcomeStore.State(), _freshProfile, False, False))
        Return New LandingFacts With {
            .Installed = parts.InstalledIds(),
            .GateOpen = ServerFeatures.IsEnabled(),
            .SignedIn = s.Part("exchange-account").Mark = OverviewMark.Working,
            .DriveSignedIn = DriveChannelHosts.IsSignedInNow(),
            .LiveOffered = LiveBroadcastHost.Offered(),
            .BroadcastsDrawn = s.BroadcastsOffered,
            .BroadcastsReason = s.BroadcastsReason,
            .LocalServer = parts.Has("exchange-server"),
            .RemoteGate = parts.Has("remote-admin"),
            .FirstStartDue = firstStartDue,
            .OpenWindowAtStart = WantsWindowOnStartup(),
            .LastSettingsPage = ManagerPageContext.ReadLastPageId(),
            .AlreadyShared = Not String.IsNullOrEmpty(folder) AndAlso IsAlreadyShared(folder)
        }
    End Function

    Private Sub OnSnapshotChanged(sender As Object, e As EventArgs)
        If _disposed Then Return
        Dim snap As ManagerSnapshot = ManagerSnapshotService.Instance.Current
        If _uiSync IsNot Nothing Then
            _uiSync.Post(Sub() ApplyTrayState(snap), Nothing)
        Else
            ApplyTrayState(snap)
        End If
    End Sub

    ''' <summary>Applies the snapshot to the tray tooltip and icon state (structure/sm-shell.md 7.3-7.4, spec 10-F).</summary>
    Private Sub ApplyTrayState(snapshot As ManagerSnapshot)
        If _disposed OrElse _notifyIcon Is Nothing Then Return
        Dim snap As ManagerSnapshot = If(snapshot, ManagerSnapshot.Empty)
        _sharingNow = snap.Counters IsNot Nothing AndAlso snap.Counters.Running
        Try
            Dim operationWords As String = If(_clipboard.IsRunning, _clipboard.ProgressText, Nothing)
            SetTrayTooltipText(TrayText.Tooltip(snap, operationWords))
        Catch ex As Exception When TypeOf ex Is ArgumentException OrElse TypeOf ex Is InvalidOperationException
        End Try
        Try
            ApplyTrayIcon(_lightTaskbar, snap.Tray)
        Catch
        End Try
        Dim broadcastsNow As Boolean = snap.BroadcastsOffered
        Dim disksNow As Boolean = DiskSharing.Supported(ManagerSnapshotService.Instance.LastWorkerStatus)
        Dim railChanged As Boolean = (broadcastsNow <> _lastRailBroadcastsOffered) OrElse
                                     (disksNow <> _lastRailDiskSharingSupported)
        _lastRailBroadcastsOffered = broadcastsNow
        _lastRailDiskSharingSupported = disksNow
        Try
            Dim shell As Sza.UiKit.Shell.KitWindow = KitWindows.Find("share-main")
            If shell IsNot Nothing AndAlso shell.IsVisible Then
                If railChanged AndAlso shell.Session IsNot Nothing Then
                    shell.Dispatcher.BeginInvoke(New Action(Sub()
                                                                Dim ignoredRefresh As Task = shell.Session.RefreshAsync()
                                                            End Sub))
                Else
                    shell.Dispatcher.BeginInvoke(New Action(Sub() shell.RefreshStatus()))
                End If
            End If
        Catch
        End Try
    End Sub

    Private Async Sub OnDiskLetterTimerTick(sender As Object, e As EventArgs)
        If _disposed OrElse _diskLetterFetchInFlight Then Return
        _diskLetterFetchInFlight = True
        Try
            ' Poll only while this account has an alias. Never start a worker from a
            ' cleanup timer, nor treat an unavailable worker as a closed disk.
            If Not DiskDriveLetters.HasMappings() Then Return
            Dim status As WorkerStatus = Await ShareController.GetStatusAsync()
            If _disposed OrElse Not DiskSharing.Supported(status) Then Return
            Dim response As WorkerResponse = Await DiskSharing.SendAsync(New WorkerRequest With {.type = "disk-list"})
            ' An absent "disks" on an ok schema-2 answer is an empty list (zero disks shared), which
            ' DOES release the aliases; only an answer that is not ok is skipped.
            Dim disks As List(Of SharedDisk) = DiskSharing.DisksOf(response)
            If Not _disposed AndAlso disks IsNot Nothing Then DiskDriveLetters.Reconcile(disks)
        Catch ex As Exception
            AppFileLogger.LogException("Disk drive alias refresh", ex)
        Finally
            _diskLetterFetchInFlight = False
        End Try
    End Sub

    ''' <summary>Tray "Выключить общий доступ": stop the SFTP server, then refresh the tray.</summary>
    Private Async Sub TrayStop()
        Try
            Await ShareController.StopServerAsync(ServerStopRecord.OriginUser)
        Catch
        End Try
        RefreshTrayState(False)
        Dim ignored As Task = ManagerSnapshotService.Instance.RefreshLocalAsync(CancellationToken.None)
    End Sub

    Private _kitParts As ManagerInstalledParts

    Private Function KitParts() As ManagerInstalledParts
        If _kitParts Is Nothing Then
            _kitParts = New ManagerInstalledParts(AddressOf ViewerExePath, AddressOf ManagerInstalledParts.FileDoInstalled)
        End If
        Return _kitParts
    End Function

    ''' <summary>Opens or activates share-main on a page (KIT_API 8.2: one opener per window; INDEX C-3 returns KitWindow).</summary>
    Friend Function ShowShareMainKit(pageId As String, Optional rowId As String = Nothing) As Sza.UiKit.Shell.KitWindow
        Dim parts As ManagerInstalledParts = KitParts()
        parts.Reload()
        ManagerPageContext.SeedContextOnce(
            SettingsRoutes.ContextKey(SettingsDestination.Manager),
            SettingsRoutes.SftpContextKey,
            SettingsRoutes.LegacyContextKey)
        ManagerPageContext.UseShell(parts, Nothing)
        Dim window As Sza.UiKit.Shell.KitWindow = KitWindows.Open(
            Nothing,
            ManagerUiCatalog.ShareMain(ManagerPageContext.Current),
            pageId,
            rowId)
        If window IsNot Nothing Then
            TrackShellVisibility(window)
            ManagerPageContext.UseShell(parts, window.Session)
            If ServerAdminContext.Shared.ShowDiagnosis Is Nothing Then
                ServerAdminContext.Shared.ShowDiagnosis = AddressOf AccountWindows.RunDiagnosisAsync
            End If
            ForceToForeground(window)
        End If
        Return window
    End Function

    ''' <summary>FMSWIN-1539: keeps ManagerSnapshotService aware of share-main visibility so the 10 s visible tick runs.</summary>
    Private Sub TrackShellVisibility(window As Sza.UiKit.Shell.KitWindow)
        If window Is Nothing Then Return
        If Not Object.ReferenceEquals(_trackedShellWindow, window) Then
            DetachShellVisibility()
            _trackedShellWindow = window
            AddHandler window.IsVisibleChanged, AddressOf OnTrackedShellVisibleChanged
            AddHandler window.Closed, AddressOf OnTrackedShellClosed
        End If
        ManagerSnapshotService.Instance.SetWindowVisible(window.IsVisible)
    End Sub

    Private Sub DetachShellVisibility()
        Dim prev As Sza.UiKit.Shell.KitWindow = _trackedShellWindow
        _trackedShellWindow = Nothing
        If prev Is Nothing Then Return
        Try
            RemoveHandler prev.IsVisibleChanged, AddressOf OnTrackedShellVisibleChanged
            RemoveHandler prev.Closed, AddressOf OnTrackedShellClosed
        Catch
        End Try
    End Sub

    Private Sub OnExchangeAgentChanged(sender As Object, e As EventArgs)
        If _disposed Then Return
        ManagerSnapshotService.Instance.NotifyExchangeAgentChanged()
        WithdrawSharingWhenGateCloses()
    End Sub

    ''' <summary>1 once this process has seen sharing allowed: only the step from allowed to not allowed withdraws the
    ''' folders, so a copy that never shared leaves another copy's worker alone.</summary>
    Private _sharingGateSeenOpen As Integer

    ''' <summary>Removed from the person's devices, this computer stops serving its folders too: the window says "off" from
    ''' that moment, and the worker used to go on with the drives (FMSWIN-1595).</summary>
    Private Sub WithdrawSharingWhenGateCloses()
        Try
            If ServerFeatures.IsEnabled() Then
                Threading.Interlocked.Exchange(_sharingGateSeenOpen, 1)
                Return
            End If
            If Threading.Interlocked.Exchange(_sharingGateSeenOpen, 0) = 0 Then Return
            Dim unused As Task = Task.Run(AddressOf WithdrawSharingAsync)
        Catch ex As Exception
            AppFileLogger.LogException("Tray: withdraw sharing after unlink", ex)
        End Try
    End Sub

    Private Async Function WithdrawSharingAsync() As Task
        Try
            ' Linking again replaces the circle state: a gap of a moment is not a removal.
            Await Task.Delay(1500)
            If _disposed Then Return
            If Await ShareController.EnsureDormantIfUnlinkedAsync() Then
                ManagerSnapshotService.Instance.NotifyExchangeAgentChanged()
            Else
                Threading.Interlocked.Exchange(_sharingGateSeenOpen, 1)
            End If
        Catch ex As Exception
            AppFileLogger.LogException("Tray: withdraw sharing after unlink", ex)
        End Try
    End Function

    Private Sub OnTrackedShellVisibleChanged(sender As Object, e As System.Windows.DependencyPropertyChangedEventArgs)
        If _disposed Then Return
        Dim w As Sza.UiKit.Shell.KitWindow = TryCast(sender, Sza.UiKit.Shell.KitWindow)
        ManagerSnapshotService.Instance.SetWindowVisible(w IsNot Nothing AndAlso w.IsVisible)
    End Sub

    Private Sub OnTrackedShellClosed(sender As Object, e As EventArgs)
        DetachShellVisibility()
        ManagerSnapshotService.Instance.SetWindowVisible(False)
    End Sub

    ''' <summary>Opens or activates W3 «Сервер обмена» (default on, FMSWIN-0474).</summary>
    Friend Function ShowExchangeServerKit(Optional pageId As String = Nothing, Optional rowId As String = Nothing) As Sza.UiKit.Shell.KitWindow
        Dim parts As ManagerInstalledParts = KitParts()
        parts.Reload()
        ManagerPageContext.SeedContextOnce(
            SettingsRoutes.ContextKey(SettingsDestination.ExchangeServer),
            SettingsRoutes.LegacyContextKey)
        ManagerPageContext.UseShell(parts, ManagerPageContext.LiveSession)
        EnsureServerDelegates()
        Dim window As Sza.UiKit.Shell.KitWindow = KitWindows.Open(
            Nothing,
            ManagerUiCatalog.ExchangeServer(ManagerPageContext.Current),
            If(String.IsNullOrEmpty(pageId), Nothing, pageId),
            If(String.IsNullOrEmpty(rowId), Nothing, rowId))
        If window IsNot Nothing Then
            ForceToForeground(window)
        End If
        Return window
    End Function

    Private Sub EnsureServerDelegates()
        If _serverDelegatesSet Then Return
        Dim ctx As ServerAdminContext = ServerAdminContext.Shared
        ctx.ShowDiagnosis = AddressOf AccountWindows.RunDiagnosisAsync
        ctx.AddResource = Async Function() As Task
                              Dim w As Sza.UiKit.Shell.KitWindow = ShowShareMainKit("folders")
                              If _disposed OrElse w Is Nothing Then Return
                              Dim pageCtx As ManagerPageContext = ManagerPageContext.Current
                              pageCtx.Session = w.Session
                              Await pageCtx.OpenAddResourceAsync(w.Session)
                          End Function
        ctx.ReplayWelcome = Function() As Task
                                If ExchangeFirstRunModel.GateOpen() AndAlso ExchangeProcess.IsAvailable() Then
                                    ShareSettings.WriteExchangeWelcomeDismissed()
                                    Dim main As Sza.UiKit.Shell.KitWindow = KitWindows.Find("share-main")
                                    Dim owner As IntPtr = If(main IsNot Nothing AndAlso main.IsVisible, main.Session.OwnerHandle, IntPtr.Zero)
                                    Dim r As ExchangeWizardResult = ServerSetupDialogs.Current.ShowSetup(owner, Nothing, Nothing, False, True)
                                    If r IsNot Nothing Then r.Wipe()
                                End If
                                Return Task.CompletedTask
                            End Function
        ctx.ExternalHostHint = Function() As String
                                   Dim st As WorkerStatus = ManagerSnapshotService.Instance.LastWorkerStatus
                                   Return If(st IsNot Nothing AndAlso st.Reachability IsNot Nothing, st.Reachability.ExternalHost, "")
                               End Function
        _serverDelegatesSet = True
    End Sub

    <DllImport("user32.dll")>
    Private Shared Function SetForegroundWindow(hWnd As IntPtr) As Boolean
    End Function

    <DllImport("user32.dll")>
    Private Shared Function GetForegroundWindow() As IntPtr
    End Function

    Private Shared Sub ForceToForeground(w As System.Windows.Window)
        Try
            Dim handle As IntPtr = New System.Windows.Interop.WindowInteropHelper(w).Handle
            If handle = IntPtr.Zero Then
                w.Activate()
                Return
            End If
            SetForegroundWindow(handle)
            If GetForegroundWindow() <> handle Then
                w.Topmost = True
                w.Topmost = False
                w.Activate()
            End If
        Catch
        End Try
    End Sub

    Private Function ResumeShareIfEnabled() As Task
        If Not ServerFeatures.IsEnabled() OrElse Not WorkerProcess.IsAvailable() Then Return Task.CompletedTask
        Dim s As New ShareSettings()
        Try
            s.Load()
        Catch
        End Try
        If Not s.WorkerEverStarted Then Return Task.CompletedTask
        ' Not awaited by the start: bring the worker up and reconcile its enforced readOnly
        ' with what the .fmscfg advertises, then refresh the tray.
        Return ResumeAsync()
    End Function

    ''' <summary>After the resume, which starts the worker and reads the same list. Never throws.</summary>
    Private Shared Async Function PublishPersonalOfferedAtStartAsync(resumed As Task) As Task
        Await resumed.ConfigureAwait(False)
        Await Task.Run(Function() PersonalOfferedManager.Current.ApplyEffectiveListAsync(respectUserStop:=True)).ConfigureAwait(False)
    End Function

    Private Shared Sub PublishPersonalOffered()
        Dim unused As Task = Task.Run(Function() PersonalOfferedManager.Current.ApplyEffectiveListAsync())
    End Sub

    Private Shared Sub OnAccessModeChanged(sender As Object, e As EventArgs)
        If ExchangeAccessModes.ShareManager.Mode = RemoteControlAccessMode.Personal Then PublishPersonalOffered()
    End Sub

    Private Shared Sub OnServedListTaken(folders As IReadOnlyList(Of ShareFolder))
        PersonalOfferedManager.Current.TakeServedList(folders)
    End Sub

    Private Async Function ResumeAsync() As Task
        Dim running As Boolean = False
        Try
            Dim st As WorkerStatus = Await ShareController.EnsureRunningReconciledAsync()
            running = st IsNot Nothing AndAlso st.Running
            If st Is Nothing Then ShowRefusalOnce()
            ' A server found stopped with published folders and no recorded user Stop - after an update, a raw pipe
            ' StopServer - is started again and its port checked (FMSWIN-0932). A failure stays visible: the overview
            ' shows the stopped server with its start button.
            If ServerStopRecord.ShouldRestore(st, ServerStopRecord.UserStopped()) Then
                Dim restored As ServerRestoreOutcome = Await ServerStopRecord.RestoreIfStoppedAsync(st)
                running = (restored = ServerRestoreOutcome.Verified)
                Dim refresh As Task = ManagerSnapshotService.Instance.RefreshLocalAsync(CancellationToken.None)
            End If
        Catch
        End Try
        RefreshTrayState(running)
    End Function

    ''' <summary>The worker version this tray already told the user about, so a poll does not
    ''' repeat the balloon every tick. 0 = none shown.</summary>
    Private _refusalShownFor As Integer = 0

    ''' <summary>
    ''' WORKER-IPC section 6 rule 3 reaches the tray: a resident worker on a newer protocol
    ''' answers every request with something this app will not read, so sharing looks off for
    ''' no visible reason - the one failure the silent logon autostart must not keep quiet
    ''' about, because nothing else will ever say it. Once per worker version.
    ''' </summary>
    Private Sub ShowRefusalOnce()
        Dim refusal As WorkerVersionRefusedException = WorkerProcess.LastRefusal
        If refusal Is Nothing Then
            ShowProblemOnce()
            Return
        End If
        If refusal.WorkerVersion = _refusalShownFor Then Return
        _refusalShownFor = refusal.WorkerVersion
        Try
            _notifyIcon.ShowBalloonTip(8000,
                ProductNames.ShareManager,
                ShareController.RefusalMessage(refusal),
                ToolTipIcon.Warning)
        Catch
        End Try
    End Sub

    ''' <summary>The exchange problem this tray already told the user about. None = none shown.</summary>
    Private _problemShown As WorkerExchangeProblem = WorkerExchangeProblem.None

    ''' <summary>The same once-only balloon for a pipe that is held but unusable - above all a
    ''' pipe held by a process that is not our worker, which a silent logon start would
    ''' otherwise leave looking like "sharing is simply off" (ticket 054 H-10, H-26).</summary>
    Private Sub ShowProblemOnce()
        Dim problem As WorkerExchangeProblem = WorkerProcess.LastProblem
        If problem = WorkerExchangeProblem.None OrElse problem = _problemShown Then Return
        _problemShown = problem
        Try
            _notifyIcon.ShowBalloonTip(8000,
                ProductNames.ShareManager,
                ShareController.ProblemMessage(problem),
                ToolTipIcon.Warning)
        Catch
        End Try
    End Sub

    ''' <summary>Updates the tray tooltip to the current server state and refreshes the unified snapshot.</summary>
    Private Sub RefreshTrayState(running As Boolean)
        _sharingNow = running
        Try
            If _notifyIcon IsNot Nothing AndAlso Not _clipboard.IsRunning Then
                SetTrayTooltipText(If(running,
                    Localization.T("Общий доступ включён"),
                    ProductNames.ShareManager))
            End If
        Catch
        End Try
        Dim ignored As Task = ManagerSnapshotService.Instance.RefreshLocalAsync(CancellationToken.None)
    End Sub

    ''' <summary>Folders other processes asked this one to share. Never shared from here: each
    ''' goes to the user first (108 H01).</summary>
    Private ReadOnly _proposals As New FolderProposalQueue(AddressOf MonotonicClock.NowMs)
    Private _askingUser As Boolean

    ''' <summary>
    ''' Runs on the UI thread, AFTER the receiver has validated transport and command and
    ''' acknowledged. Every window-opening wake routes through <see cref="ShareLanding.Resolve"/>;
    ''' clipboard intents remain no-window operations.
    ''' </summary>
    Private Sub OnPayloadReceived(command As CompanionCommand)
        If command Is Nothing Then Return
        Select Case command.Kind
            Case CompanionCommandKind.ClipboardSend
                ' Spec 230: a desktop shortcut. The action IS the request - no window is raised for it.
                BeginClipboard(isSend:=True)
                Return
            Case CompanionCommandKind.ClipboardGet
                BeginClipboard(isSend:=False)
                Return
            Case CompanionCommandKind.CircleNotify
                BeginCircleNotify()
                Return
            Case CompanionCommandKind.CircleSwitch
                BeginCircleSwitch()
                Return
            Case CompanionCommandKind.CircleOpenDrives
                BeginCircleOpenDrives()
                Return
            Case CompanionCommandKind.CircleDeclineDrives
                BeginCircleDeclineDrives()
                Return
            Case CompanionCommandKind.CircleSignOut
                BeginCircleSignOut()
                Return
        End Select
        Dim folder As String = If(command.Kind = CompanionCommandKind.ShareFolder, command.Folder, "")
        Dim req As LandingRequest = ShareLanding.FromCompanionCommand(command, LandingSource.Marker)
        LandAsync(req, folder)
    End Sub

    Private Sub BeginCircleNotify()
        If _disposed OrElse Not ExchangeFeatures.IsEnabled() Then Return
        Dim run As Task = Task.Run(
            Async Function() As Task
                Try
                    Dim accounts As ExchangeAccountStore = ExchangeAccountStore.CreateDefault()
                    If Not accounts.IsConfigured() Then
                        If accounts.LocalJoinDeclined() Then Return
                        Dim agent As ExchangeDeviceAgent = ExchangeDeviceHost.GetOrCreate()
                        If agent IsNot Nothing Then
                            Await agent.HandleCircleNotifyAsync(CancellationToken.None).ConfigureAwait(False)
                        End If
                    Else
                        Dim agent As ExchangeDeviceAgent = ExchangeDeviceHost.Current
                        If agent IsNot Nothing Then
                            Await agent.HandleCircleNotifyAsync(CancellationToken.None).ConfigureAwait(False)
                        End If
                    End If
                    Await ManagerSnapshotService.Instance.RefreshLocalAsync(CancellationToken.None).ConfigureAwait(False)
                Catch ex As Exception
                    AppFileLogger.LogException("Companion circle notify", ex)
                End Try
            End Function)
        SyncLock _circleNotifyGate
            _circleNotifyTask = run
        End SyncLock
    End Sub

    Private Async Function AwaitInFlightCircleNotifyAsync() As Task
        Dim inflight As Task
        SyncLock _circleNotifyGate
            inflight = _circleNotifyTask
        End SyncLock
        If inflight IsNot Nothing AndAlso Not inflight.IsCompleted Then
            Try
                Await inflight.ConfigureAwait(False)
            Catch
            End Try
        End If
    End Function

    Private Sub BeginCircleOpenDrives()
        If _disposed OrElse Not ExchangeFeatures.IsEnabled() Then Return
        Dim unused As Task = Task.Run(
            Async Function() As Task
                Try
                    Await AwaitInFlightCircleNotifyAsync().ConfigureAwait(False)
                    Dim accounts As ExchangeAccountStore = ExchangeAccountStore.CreateDefault()
                    If Not accounts.IsConfigured() AndAlso Not accounts.LocalJoinDeclined() Then
                        Dim agent As ExchangeDeviceAgent = ExchangeDeviceHost.GetOrCreate()
                        If agent IsNot Nothing Then
                            Await agent.HandleCircleNotifyAsync(CancellationToken.None).ConfigureAwait(False)
                        End If
                    End If
                    Await PersonalOfferedManager.Current.AcceptOwnDrivesOfferAsync().ConfigureAwait(False)
                    Await ManagerSnapshotService.Instance.RefreshLocalAsync(CancellationToken.None).ConfigureAwait(False)
                Catch ex As Exception
                    AppFileLogger.LogException("Companion circle open drives", ex)
                End Try
            End Function)
    End Sub

    Private Sub BeginCircleDeclineDrives()
        If _disposed OrElse Not ExchangeFeatures.IsEnabled() Then Return
        Dim unused As Task = Task.Run(
            Async Function() As Task
                Try
                    Await AwaitInFlightCircleNotifyAsync().ConfigureAwait(False)
                    Await PersonalOfferedManager.Current.DeclineOwnDrivesOfferAsync().ConfigureAwait(False)
                    Await ManagerSnapshotService.Instance.RefreshLocalAsync(CancellationToken.None).ConfigureAwait(False)
                Catch ex As Exception
                    AppFileLogger.LogException("Companion circle decline drives", ex)
                End Try
            End Function)
    End Sub

    Private Sub BeginCircleSignOut()
        If _disposed OrElse Not ExchangeFeatures.IsEnabled() Then Return
        Dim unused As Task = Task.Run(
            Async Function() As Task
                Try
                    Dim accounts As ExchangeAccountStore = ExchangeAccountStore.CreateDefault()
                    If accounts.IsConfigured() Then
                        Dim agent As ExchangeDeviceAgent = ExchangeDeviceHost.GetOrCreate()
                        If agent IsNot Nothing Then
                            Await agent.DisconnectAsync().ConfigureAwait(False)
                        Else
                            ExchangeCredentialStore.CreateDefault().TryDelete()
                            accounts.SetLocalJoinDeclined(True)
                            accounts.Forget()
                        End If
                    End If
                    Await ManagerSnapshotService.Instance.RefreshLocalAsync(CancellationToken.None).ConfigureAwait(False)
                Catch ex As Exception
                    AppFileLogger.LogException("Companion circle sign-out", ex)
                End Try
            End Function)
    End Sub

    Private Sub BeginCircleSwitch()
        If _disposed OrElse Not ExchangeFeatures.IsEnabled() Then Return
        Dim unused As Task = Task.Run(
            Async Function() As Task
                Try
                    Dim agent As ExchangeDeviceAgent = ExchangeDeviceHost.GetOrCreate()
                    If agent IsNot Nothing Then
                        Await agent.SwitchToViewerAccountAsync(CancellationToken.None).ConfigureAwait(False)
                    End If
                    Await ManagerSnapshotService.Instance.RefreshLocalAsync(CancellationToken.None).ConfigureAwait(False)
                Catch ex As Exception
                    AppFileLogger.LogException("Companion circle switch", ex)
                End Try
            End Function)
    End Sub

    ' --- spec 230: the clipboard through the server --------------------------------------------------------

    ''' <summary>Starts one send or get. The coordinator never throws and tells a second press that one is under way.</summary>
    Private Sub BeginClipboard(isSend As Boolean)
        If _disposed Then Return
        Dim t As Task = _clipboard.RunAsync(isSend)
    End Sub

    ''' <summary>While an operation runs its progress words replace the tooltip; the composed tooltip returns when it ends.</summary>
    Private Sub OnClipboardStateChanged(sender As Object, e As EventArgs)
        If _disposed Then Return
        ApplyTrayState(ManagerSnapshotService.Instance.Current)
    End Sub

    ''' <summary>The one result line. In the main window when it is on screen (it shows it itself); otherwise one tray
    ''' notification - the shortcut run has no window to put a sentence in.</summary>
    Private Sub OnClipboardFinished(sender As Object, e As ClipboardFinishedEventArgs)
        If _disposed OrElse e.Text.Length = 0 Then Return
        Dim w As Sza.UiKit.Shell.KitWindow = KitWindows.Find("share-main")
        If w IsNot Nothing AndAlso w.IsVisible Then
            ManagerPageContext.LiveSession?.Notify(e.Text, If(e.Succeeded, Sza.UiKit.Model.Tone.Neutral, Sza.UiKit.Model.Tone.Warning))
            Return
        End If
        Try
            _notifyIcon.ShowBalloonTip(8000, ProductNames.ShareManager, If(e.Text.Length > 250, e.Text.Substring(0, 250), e.Text),
                                       If(e.Succeeded, ToolTipIcon.Info, ToolTipIcon.Warning))
        Catch ex As Exception When TypeOf ex Is ArgumentException OrElse TypeOf ex Is InvalidOperationException
        End Try
    End Sub

    Private Sub OnExchangeFilesReceived(sender As Object, e As ExchangeFilesReceivedEventArgs)
        If _disposed OrElse e Is Nothing OrElse e.FilePaths Is Nothing OrElse e.FilePaths.Count = 0 Then Return
        If _uiSync IsNot Nothing Then
            _uiSync.Post(Sub() ShowFilesReceivedNotification(e), Nothing)
        Else
            ShowFilesReceivedNotification(e)
        End If
    End Sub

    Private Sub ShowFilesReceivedNotification(e As ExchangeFilesReceivedEventArgs)
        If _disposed OrElse e Is Nothing OrElse e.FilePaths Is Nothing OrElse e.FilePaths.Count = 0 Then Return
        Dim deviceLabel As String = If(String.IsNullOrWhiteSpace(e.SourceDeviceName), Localization.T("Другое устройство"), e.SourceDeviceName)
        Dim text As String
        If e.FilePaths.Count = 1 Then
            text = Localization.TF("Получен файл с устройства {0}: {1}", deviceLabel, IO.Path.GetFileName(e.FilePaths(0)))
        Else
            text = Localization.TF("Получено файлов с устройства {0}: {1}", deviceLabel, e.FilePaths.Count)
        End If
        Dim w As Sza.UiKit.Shell.KitWindow = KitWindows.Find("share-main")
        If w IsNot Nothing AndAlso w.IsVisible Then
            ManagerPageContext.LiveSession?.Notify(text, Sza.UiKit.Model.Tone.Neutral)
            Return
        End If
        Try
            _notifyIcon.ShowBalloonTip(8000, ProductNames.ShareManager, If(text.Length > 250, text.Substring(0, 250), text), ToolTipIcon.Info)
        Catch ex As Exception When TypeOf ex Is ArgumentException OrElse TypeOf ex Is InvalidOperationException
        End Try
    End Sub

    ''' <summary>The add-resource and camera landings in the new main window (ticket FMSWIN-0466).</summary>
    Private Async Sub BeginKitAddResource(camera As Boolean)
        Try
            Dim window As Sza.UiKit.Shell.KitWindow = KitWindows.Find("share-main")
            If _disposed OrElse window Is Nothing Then Return
            Dim context As ManagerPageContext = ManagerPageContext.Current
            context.Session = window.Session
            If camera Then
                Await context.ScanPhoneCodeAsync(window.Session, AddressOf CameraScan.Show)
            Else
                Await context.OpenAddResourceAsync(window.Session)
            End If
        Catch ex As Exception
            AppFileLogger.LogException("Companion add-resource wake", ex)
        End Try
    End Sub

    Private Async Sub ShowBroadcastsWindow(targetPath As String)
        Try
            If Not ServerFeatures.IsEnabled() OrElse Not WorkerProcess.IsAvailable() Then
                ShowShareMainKit("overview")
                Return
            End If
            Dim status As WorkerStatus = Nothing
            If BroadcastPage.Offered Then status = Await ShareController.GetStatusAsync()
            If _disposed Then Return
            If Not BroadcastPage.ShouldOffer(status) Then
                AppFileLogger.WriteLine("Broadcasts: the page was asked for and is not offered (this build offers it: " &
                                        BroadcastPage.Offered.ToString() & "; the worker reports support: " &
                                        BroadcastController.IsSupported(status).ToString() & ")")
                Dim reason As String = BroadcastMessages.Text(BroadcastMessages.EntryReason(status, BroadcastPage.Offered))
                ShowShareMainKit("overview")?.Session?.Notify(reason, Sza.UiKit.Model.Tone.Warning)
                Return
            End If
            Dim window As Sza.UiKit.Shell.KitWindow = ShowShareMainKit("broadcasts")
            If window IsNot Nothing AndAlso Not String.IsNullOrEmpty(targetPath) Then
                Await BroadcastsPage.CreateOnPathAsync(window.Session, ManagerPageContext.Current, targetPath)
            End If
        Catch ex As Exception
            AppFileLogger.LogException("ShowBroadcastsWindow", ex)
        End Try
    End Sub

    ''' <summary>The message loop is running: ensure worker status when needed, then resolve and apply the cold-start landing.</summary>
    Private Async Sub OnFirstIdle(sender As Object, e As EventArgs)
        RemoveHandler Application.Idle, AddressOf OnFirstIdle
        ' APP-COMMANDS item AC (FMSWIN-0720): the tray, the message window and the loop are up, so a command waiting
        ' for this manager may send its request.
        AppCommandsLib.ColdStartHandOff.AnnounceListening()
        If _pendingCircleSwitch Then
            _pendingCircleSwitch = False
            BeginCircleSwitch()
        End If
        If _pendingCircleOpenDrives Then
            _pendingCircleOpenDrives = False
            BeginCircleOpenDrives()
        End If
        If _pendingCircleSignOut Then
            _pendingCircleSignOut = False
            BeginCircleSignOut()
        End If
        Dim req As LandingRequest = _pendingStartupRequest
        Dim folder As String = _pendingStartupFolder
        Dim welcomeDue As Boolean = _pendingStartupWelcomeDue
        _pendingStartupRequest = Nothing
        _pendingStartupFolder = ""
        If req Is Nothing OrElse _disposed Then Return
        Try
            If NeedsWorkerStatusForLanding(req) Then
                Await ManagerSnapshotService.Instance.EnsureWorkerStatusAsync(CancellationToken.None)
            End If
            If _disposed Then Return
            Dim pending As Landing = ShareLanding.Resolve(req, LandingFactsNow(folder:=folder, firstStartDueOverride:=welcomeDue))
            If pending IsNot Nothing Then ApplyLanding(pending)
        Catch ex As Exception
            AppFileLogger.LogException("Companion startup landing", ex)
        End Try
    End Sub
    ''' <summary>The receiver's decision for a validated folder request, taken synchronously so
    ''' that the acknowledgement reflects it: queued/duplicate/already-shared = accepted.</summary>
    Private Function StageFolder(command As CompanionCommand) As Boolean
        If _disposed Then Return False
        Dim verdict As ProposalVerdict = _proposals.Offer(command.Folder, AddressOf IsAlreadyShared, command.FromViewer)
        AppFileLogger.WriteLine("Companion: folder proposal " & verdict.ToString())
        Return verdict <> ProposalVerdict.Full
    End Function

    Private Function IsAlreadyShared(canonicalFolder As String) As Boolean
        Try
            Dim served As IReadOnlyList(Of String) = (New RegistryFolderStore()).Served()
            For Each item As String In served
                If String.Equals(item, canonicalFolder, StringComparison.OrdinalIgnoreCase) Then Return True
            Next
            Return False
        Catch
            Return False
        End Try
    End Function

    ''' <summary>Puts queued proposals to the user one at a time. While sharing is installed and the gate is shut,
    ''' proposals stay queued until server features are turned on (structure/sm-shell.md 8.2 row 4, Q-14).</summary>
    Friend Sub BeginInvokeProposals()
        If _disposed OrElse _askingUser Then Return
        If KitParts().Has("sharing") AndAlso Not ServerFeatures.IsEnabled() Then Return
        _askingUser = True
        Dim t As Task = AskUserAboutProposalsAsync()
    End Sub

    Private Async Function AskUserAboutProposalsAsync() As Task
        Try
            Await PutProposalToUserAsync()
        Finally
            _askingUser = False
        End Try
    End Function

    ''' <summary>The walk, its checks and the add are <see cref="FolderProposalFlow"/>'s (ticket FMSWIN-0400 slice
    ''' 11-B3); opens the kit D1 `folder-proposal` dialog (FMSWIN-0471: share-main default on).</summary>
    Private Function PutProposalToUserAsync() As Task
        Dim unavailable As Action = Sub() ShowShareMainKit("folders")
        Dim flow As New FolderProposalFlow(_proposals, Function() Not _disposed, unavailable,
                                           AddressOf ShareAcceptedProposalAsync)
        Return flow.NextAsync(Function(folder, fromViewer) FolderProposalDialog.Ask(folder, fromViewer))
    End Function

    ''' <summary>A yes: the window adds the folder (its row first, then the serve step) and shows it.</summary>
    Private Async Function ShareAcceptedProposalAsync(folder As String) As Task
        Dim w As Sza.UiKit.Shell.KitWindow = ShowShareMainKit("folders")
        If _disposed Then Return
        Dim ctx As ManagerPageContext = ManagerPageContext.Current
        If w IsNot Nothing AndAlso w.Session IsNot Nothing Then ctx.Session = w.Session
        Dim result As FolderCommandResult = Nothing
        If ctx.Folders.Commands IsNot Nothing Then
            result = Await ctx.Folders.Commands.AddFromProposalAsync(folder)
        End If
        If _disposed Then Return
        If result IsNot Nothing Then Await ctx.ShowFolderResultAsync(ctx.Session, result)
        ' The add takes seconds; a person who went to another page meanwhile stays there (FMSWIN-1518).
        If w IsNot Nothing AndAlso Not String.Equals(w.CurrentPageId, "folders", StringComparison.Ordinal) Then Return
        Await ctx.SelectFolderAsync(ctx.Session, folder)
    End Function
    ''' <summary>
    ''' The viewer exe to open from the tray, or "" when this machine has none.
    ''' Friend since spec 227: the phone-code relay asks the same question through
    ''' <c>MainWindow.ViewerExePathForPhoneRelay</c>, handed in once when the window is built.
    '''
    ''' Next to us FIRST - that is the User edition, where both programs share one
    ''' folder. The Server edition installs the Share Manager on its own, into its own
    ''' directory, so there is no viewer beside it: the lookup then falls back to the
    ''' User edition's recorded install location. Without that fallback the tray item
    ''' did nothing at all on a Server machine that has the viewer installed normally -
    ''' silently, because the old code just skipped a missing file.
    ''' </summary>
    Friend Function ViewerExePath() As String
        Return ViewerLauncher.ExePath()
    End Function

    Private Sub LaunchViewer()
        ViewerLauncher.Launch()
    End Sub

    ' --- scheduled file operations (ticket 222, 7.3) ---------------------------------------------------

    ''' <summary>Opens the standalone External control window (FMSWIN-0778, REMOTE-CONTROL 0.21, WINDOW.md section 3).</summary>
    Private Sub ShowExternalControlKit(openedFromSwitchOn As Boolean)
        If openedFromSwitchOn Then ExternalControlLauncher.MarkOpenedFromSwitchOn()
        Dim targetRow As String = If(openedFromSwitchOn, ExternalControlKeys.T3, Nothing)
        Dim window As Sza.UiKit.Shell.KitWindow = KitWindows.Open(Nothing, ManagerUiCatalog.ExternalControl(ManagerPageContext.Current), ExternalControlPage.WindowId, targetRow)
        If window IsNot Nothing Then ForceToForeground(window)
    End Sub

    ''' <summary>Opens the standalone "What is open to my devices" window (FMSWIN-1317, FMSWIN-1438, WINDOW.md 0.29 section 4b).</summary>
    Private Sub ShowOfferedFoldersKit()
        Dim window As Sza.UiKit.Shell.KitWindow = KitWindows.Open(Nothing, ManagerUiCatalog.OfferedFolders(ManagerPageContext.Current), OfferedFoldersPage.WindowId, Nothing)
        If window IsNot Nothing Then ForceToForeground(window)
    End Sub

    ''' <summary>Opens the standalone Scheduled operations window (L0297), on top of whoever woke us.</summary>
    Private Sub ShowScheduledOperations(folder As String, Optional pageId As String = "scheduled", Optional initialBackup As Boolean = False)
        Dim targetPage As String = If(String.IsNullOrEmpty(pageId), "scheduled", pageId)
        Dim initialAction As ScheduledAction = If(initialBackup, ScheduledAction.Backup, ScheduledAction.Copy)
        Dim window As Sza.UiKit.Shell.KitWindow = ScheduledWindow.Open(Nothing, targetPage, folder, initialAction)
        If window IsNot Nothing Then ForceToForeground(window)
    End Sub

    Private Sub ShowTrayNotice(text As String)
        Try
            _notifyIcon.ShowBalloonTip(3000, ProductNames.ShareManager, text, ToolTipIcon.Info)
        Catch
        End Try
    End Sub

    Private Sub OnScheduledNotifyError(op As ScheduledOperation, result As ScheduledRunResult)
        If _disposed OrElse op Is Nothing OrElse result Is Nothing Then Return
        Try
            ' The record's machine text, set from the run by the engine: a Failed run keeps its first error there, not in Detail.
            Dim failure As New ScheduledFailureInfo(op.Id, op.DisplayName(), result.Outcome, op.Record.LastError)
            Dim text As String = ScheduledText.FailureHint(failure)
            If text.Length = 0 Then Return
            _notifyIcon.ShowBalloonTip(8000, ProductNames.ShareManager, If(text.Length > 250, text.Substring(0, 250), text), ToolTipIcon.Warning)
        Catch
        End Try
    End Sub

    ''' <summary>The one way out while a broadcast may run (FMSWIN-0393 16-F; structure/sm-broadcasts.md 7.1): the
    ''' broadcast is stopped explicitly, so viewers get its end and not a cut, then the program leaves. The tray
    ''' «Выход» asks first (10-F OnExitClicked); the quit verb does not ask (owner question 9).</summary>
    Friend Sub StopLiveThenExit()
        Try
            LiveBroadcastHost.StopOnAir()
        Catch ex As Exception
            AppFileLogger.LogException("Live broadcast stop at exit", ex)
        End Try
        ExitApplication()
    End Sub

    Private Sub ExitApplication()
        ' Close the window while the message loop still runs, so its FormClosing writes
        ' the geometry; Dispose below repeats the Close as a backstop.
        Try
            KitWindows.Find("share-main")?.Close()
        Catch
        End Try
        Try
            KitWindows.Find("scheduled-manager")?.Close()
        Catch
        End Try
        Try
            KitWindows.Find(ExternalControlPage.WindowId)?.Close()
        Catch
        End Try
        Try
            KitWindows.Find("scheduled-history")?.Close()
        Catch
        End Try
        Try
            KitWindows.Find(ServerWindowSpec.WindowId)?.Close()
        Catch
        End Try
        RemoteExchangeContext.DisposeSharedForExit()
        ExitThread()
    End Sub

    Protected Overrides Sub Dispose(disposing As Boolean)
        If disposing AndAlso Not _disposed Then
            _disposed = True
            StopProgramState()
            UnregisterRemoteCommandHost()
            ShellActions.AfterServerFeaturesEnabled = Nothing
            ShellActions.ConfirmPortRepair = Nothing
            ManagerPageContext.OpenShareManager = Nothing
            ServerWindowSpec.OpenShareManager = Nothing
            KitShellSession.OpenServerWindow = Nothing
            Try
                DetachShellVisibility()
                ManagerSnapshotService.Instance.SetWindowVisible(False)
                RemoveHandler ExchangeDeviceHost.AgentChanged, AddressOf OnExchangeAgentChanged
                RemoveHandler ManagerSnapshotService.Instance.Changed, AddressOf OnSnapshotChanged
            Catch
            End Try
            Try
                RemoveHandler LiveOnAirState.Current.Changed, AddressOf OnLiveOnAirChanged
                LiveChip.Detach()
                LiveOnAirState.Current.Detach()
            Catch
            End Try
            Try
                _diskLetterTimer.Stop()
                _diskLetterTimer.Dispose()
                DiskDriveLetters.Reconcile(Array.Empty(Of SharedDisk)())
            Catch ex As Exception
                AppFileLogger.LogException("Disk drive alias cleanup at exit", ex)
            End Try
            Try
                RemoveHandler UiLanguage.Changed, AddressOf OnLanguageChanged
            Catch
            End Try
            ' The scheduler: timers stood down, a run in flight cancelled (a half-copied file never carries its final name).
            Try
                ScheduledHost.Shutdown()
            Catch e As Exception
                AppFileLogger.LogException("Scheduled operations: stopping at exit", e)
            End Try
            ' A clean exit says `bye` (presence goes offline at once) and closes the agent's stream and local channel.
            Try
                ExchangeLocalJoinHost.Stop()
                ExchangeDeviceHost.StopAtExit()
            Catch e As Exception
                AppFileLogger.LogException("Exchange: stopping the device agent at exit", e)
            End Try
            ' The Google Drive poller stops with the program; the sign-in stays for the next start. A host never created is not created here.
            Try
                DriveChannelHosts.Release()
            Catch e As Exception
                AppFileLogger.LogException("Google Drive: stopping the channel at exit", e)
            End Try
            ' A server THIS session started is stopped with it, unless the person asked to keep it running
            ' (Exchange_KeepRunningOnExit, default off). One that was already running is never touched.
            Try
                Dim exSettings As New ExchangeSettings()
                exSettings.Load()
                ExchangeProcess.StopStartedOnExit(exSettings.KeepRunningOnExit)
            Catch e As Exception
                AppFileLogger.LogException("Exchange: stopping the server at exit", e)
            End Try
            Try
                KitWindows.Find("share-main")?.Close()
            Catch
            End Try
            Try
                ExchangeDeviceHost.FilesReceivedHandler = Nothing
                RemoveHandler ExchangeAccessModes.ShareManager.Changed, AddressOf OnAccessModeChanged
                ExchangeDeviceAgent.PersonalOfferedPublisher = Nothing
                ShareServing.Current.ServedListTaken = Nothing
                RemoveHandler _clipboard.StateChanged, AddressOf OnClipboardStateChanged
                RemoveHandler _clipboard.Finished, AddressOf OnClipboardFinished
            Catch
            End Try
            Try
                _notifyIcon.Visible = False
                _notifyIcon.Dispose()
            Catch
            End Try
            Try
                RemoveHandler _messageWindow.TaskbarThemeChanged, AddressOf RefreshTaskbarInk
                RemoveHandler _messageWindow.DrivesChanged, AddressOf OnDrivesChanged
                _messageWindow.DestroyHandle()
            Catch
            End Try
            _trayIcon?.Dispose()
        End If
        MyBase.Dispose(disposing)
    End Sub

    Private Sub OnDrivesChanged()
        If _disposed Then Return
        Task.Run(Async Function()
                     Try
                         Await PersonalOfferedManager.Current.RefreshDrivesAsync().ConfigureAwait(False)
                     Catch ex As Exception
                         AppFileLogger.LogException("Personal offered folders: drive refresh", ex)
                     End Try
                 End Function)
    End Sub

    ''' <summary>
    ''' Hidden top-level window that receives WM_COPYDATA from a second instance /
    ''' from the viewer. Given a fixed caption so <c>FindWindowW</c> can locate it; never
    ''' shown, so it stays out of the taskbar and off-screen.
    ''' </summary>
    Friend NotInheritable Class MessageWindow
        Inherits NativeWindow

        ''' <summary>A request that passed every check and was acknowledged.</summary>
        Public Event CommandAccepted(command As CompanionCommand)
        Public Event TaskbarThemeChanged()
        Public Event DrivesChanged()

        ''' <summary>Ticket L0316: a command request of the profile (tag "FMSC") that was decoded, parsed and whose reply path
        ''' lies in this program's reply folder. Raised from a posted message, never from inside the sender's
        ''' SendMessage: the answer 1 has already been returned, so the work may show windows and wait.</summary>
        Public Event AppCommandReceived(request As Sza.AppCommandsKit.AppCommandRequest)

        ''' <summary>Stages a validated folder request (the receiver's synchronous half of the
        ''' decision); False means the queue is full and the sender gets ack 0.</summary>
        Public Property StageFolder As Func(Of CompanionCommand, Boolean)

        Private Const WM_APP_COMMAND As Integer = &H8000 + 41   ' WM_APP + 41: a taken command waits in the queue
        Private ReadOnly _taken As New System.Collections.Concurrent.ConcurrentQueue(Of Sza.AppCommandsKit.AppCommandRequest)()

        <DllImport("user32.dll", EntryPoint:="PostMessageW", ExactSpelling:=True, SetLastError:=True)>
        Private Shared Function PostMessageW(hWnd As IntPtr, msg As Integer, wParam As IntPtr, lParam As IntPtr) As Boolean
        End Function

        Public Sub New()
            Dim cp As New CreateParams() With {.Caption = Program.MessageWindowTitle}
            CreateHandle(cp)
        End Sub

        ''' <summary>The transport half of a command request: decode, parse, check the reply path and the age. 1 = taken (the
        ''' sender then waits for the reply file), 0 = refused here (the sender reads it as a copy that does not understand),
        ''' <c>CommandBounds.LateAnswer</c> = taken too late to run (the sender reads no answer).</summary>
        Private Function TakeAppCommand(cds As Program.COPYDATASTRUCT) As Integer
            Dim text As String = Nothing
            Dim refusal As PayloadRefusal
            If Not CopyDataTransport.TryDecode(cds.cbData, cds.lpData, text, refusal) Then
                AppFileLogger.WriteLine("App command: a request with invalid or excessive data - ignored")
                Return 0
            End If
            Dim request As Sza.AppCommandsKit.AppCommandRequest = Nothing
            If Not AppCommandsLib.AppCommandsProtocol.TryReadRequest(text, request) Then
                ' APP-COMMANDS 0.2 item I.3: a line that cannot be read as a request is answered `refused` with an empty
                ' requestId into the reply file it names (only this program's own reply folder), and the message is taken (1).
                Dim unreadablePath As String = Nothing
                Dim unreadableReason As String = Nothing
                If AppCommandsLib.AppCommandsProtocol.TryAnswerUnreadable(text, AppCommandsLib.ShareManagerCommandTable.ReplyFolder,
                                                                      unreadablePath, unreadableReason) Then
                    AppFileLogger.WriteLine("App command: a request line that could not be read - refused")
                    Try
                        Dim refused As Sza.AppCommandsKit.AppCommandResponse = AppCommandsLib.AppCommandsProtocol.ReasonResponse(
                            String.Empty, unreadableReason, ShareManagerCommandText.ForReason(unreadableReason))
                        AppCommandsLib.CommandFiles.WriteReplyLine(unreadablePath,
                            AppCommandsLib.AppCommandsProtocol.WriteResponseLine(refused))
                    Catch ex As Exception
                        AppFileLogger.LogException("App command: writing the answer to an unreadable line", ex)
                    End Try
                    Return 1
                End If
                AppFileLogger.WriteLine("App command: a request that is not a request line - ignored")
                Return 0
            End If
            If Not AppCommandsLib.CommandFiles.IsValidReplyPath(AppCommandsLib.ShareManagerCommandTable.ReplyFolder, request) Then
                ' Never write a file where a request says: only the one folder of this profile.
                AppFileLogger.WriteLine("App command: a request with a reply path outside the reply folder - ignored")
                Return 0
            End If
            If AppCommandsLib.AppCommandsProtocol.IsPastDelivery(request, AppCommandsLib.AppCommandsProtocol.MonotonicMs()) Then
                ' APP-COMMANDS item Y.1: this thread was busy past the delivery bound, so the sender has given up.
                AppFileLogger.WriteLine("App command: a request taken after the delivery bound - not run")
                Return AppCommandsLib.CommandBounds.LateAnswer
            End If
            _taken.Enqueue(request)
            If Not PostMessageW(Handle, WM_APP_COMMAND, IntPtr.Zero, IntPtr.Zero) Then
                Dim dropped As Sza.AppCommandsKit.AppCommandRequest = Nothing
                _taken.TryDequeue(dropped)
                Return 0
            End If
            Return 1
        End Function

        Protected Overrides Sub WndProc(ByRef m As Message)
            Const wmSettingChange As Integer = &H1A
            Const wmThemeChanged As Integer = &H31A
            Const wmDeviceChange As Integer = &H219
            Const dbtDevNodesChanged As Integer = &H7
            Const dbtDeviceArrival As Integer = &H8000
            Const dbtDeviceRemoveComplete As Integer = &H8004
            If m.Msg = wmDeviceChange Then
                Dim evt As Integer = m.WParam.ToInt32()
                If evt = dbtDeviceArrival OrElse evt = dbtDeviceRemoveComplete OrElse evt = dbtDevNodesChanged Then
                    Try
                        RaiseEvent DrivesChanged()
                    Catch ex As Exception
                        AppFileLogger.LogException("Share Manager drive change notification", ex)
                    End Try
                End If
            End If
            If m.Msg = wmThemeChanged OrElse m.Msg = wmSettingChange Then
                Try
                    RaiseEvent TaskbarThemeChanged()
                Catch ex As Exception
                    AppFileLogger.LogException("Share Manager tray icon refresh", ex)
                End Try
            End If
            If m.Msg = WM_APP_COMMAND Then
                Dim request As Sza.AppCommandsKit.AppCommandRequest = Nothing
                While _taken.TryDequeue(request)
                    Try
                        RaiseEvent AppCommandReceived(request)
                    Catch ex As Exception
                        AppFileLogger.LogException("App command", ex)
                    End Try
                End While
                Return
            End If
            If m.Msg = Program.WM_COPYDATA Then
                If m.LParam = IntPtr.Zero Then
                    m.Result = IntPtr.Zero
                    Return
                End If
                Try
                    Dim cds = CType(Marshal.PtrToStructure(m.LParam, GetType(Program.COPYDATASTRUCT)), Program.COPYDATASTRUCT)
                    If cds.dwData = ShareManagerCommandClient.TagPointer Then
                        m.Result = New IntPtr(TakeAppCommand(cds))
                        Return
                    End If
                    Dim command As CompanionCommand = Nothing
                    ' Transport and command are validated BEFORE anything is acknowledged. The
                    ' acknowledgement means "accepted for handling" - it says nothing about the
                    ' folder being shared, which only the user can decide.
                    Dim ack As Integer = ActivationReceiver.Evaluate(cds.dwData, cds.cbData, cds.lpData, StageFolder, command)
                    m.Result = New IntPtr(ack)
                    If ack = Program.Handled_Result AndAlso command IsNot Nothing Then
                        RaiseEvent CommandAccepted(command)
                    End If
                Catch ex As Exception
                    AppFileLogger.LogException("Companion WM_COPYDATA processing", ex)
                    m.Result = New IntPtr(0)
                End Try
                Return
            End If
            MyBase.WndProc(m)
        End Sub
    End Class

End Class
