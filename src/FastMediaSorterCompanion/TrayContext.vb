Imports System.Drawing
Imports System.Runtime.InteropServices
Imports System.Text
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
    Private _mainWindow As MainWindow
    Private _disposed As Boolean
    Private _pendingStartupProposals As Boolean
    Private _pendingStartupAddResource As Boolean
    Private _pendingStartupAddResourceCamera As Boolean
    Private _pendingStartupSchedule As Boolean
    Private _pendingStartupScheduleFolder As String = ""
    Private _pendingStartupBroadcast As Boolean
    Private _pendingStartupBroadcastPath As String = ""
    ''' <summary>Spec 230: the clipboard functions' one coordinator, shared with the main window - one operation at a time holds
    ''' across the window's buttons, these tray items and a desktop shortcut's wake.</summary>
    Private ReadOnly _clipboard As ClipboardCoordinator = ClipboardCoordinator.Current
    ''' <summary>The tooltip this icon had when a clipboard operation took it over for its progress; Nothing when it is not taken.</summary>
    Private _tooltipBeforeClipboard As String
    Private ReadOnly _statsTimer As Timer   ' keeps the tooltip's usage counters reasonably fresh while serving
    Private ReadOnly _diskLetterTimer As Timer
    Private _diskLetterFetchInFlight As Boolean

    ''' <param name="windowRequested">The launch itself asked for the window (the viewer's Share
    ''' Manager button, --show). Such a request always wins over the startup option.</param>
    ''' <param name="silentLaunch">The logon autostart (--tray). Suppresses even the
    ''' "I am in the tray" hint, so a boot stays completely quiet.</param>
    ''' <param name="addResourceRequested">Spec 215: the launch also asked for the guided add-resource flow (the viewer's
    ''' welcome wizard, on a green server row). It follows the window the same way a folder follows it - after the message
    ''' loop runs - and yields to the manager's own first-run welcome, whose handover leads to the same flow.</param>
    ''' <param name="schedulePayload">Ticket 222: the viewer's schedule launcher cold-started this exe with
    ''' "::fms-schedule::" + a folder; the page opens once the message loop runs, the folder pre-filling an editor.</param>
    ''' <param name="addResourceCameraRequested">Spec 227: the launch asked to scan a QR code with the PC's camera.</param>
    ''' <param name="broadcastPayload">Ticket L0316: "::fms-broadcast::" + a path (the viewer's broadcast launcher, or
    ''' <c>broadcast open --path</c>, cold-started this exe); the broadcasts window opens once the message loop runs.</param>
    Friend Sub New(initialFolder As String, Optional windowRequested As Boolean = False, Optional silentLaunch As Boolean = False,
                   Optional addResourceRequested As Boolean = False, Optional schedulePayload As String = "",
                   Optional addResourceCameraRequested As Boolean = False, Optional broadcastPayload As String = "")
        ' Capture before resume or a window can write any manager settings. Silent/folder launches only leave the pending marker.
        Dim fresh As Boolean = ManagerWelcomeStore.CaptureFreshProfile()
        Dim welcomeDue As Boolean = FolderWelcomeDue(fresh, silentLaunch, Not String.IsNullOrEmpty(initialFolder))
        _lightTaskbar = ShareIcons.IsLightTaskbar()
        _trayIcon = ShareIcons.CreateTrayIcon(_lightTaskbar)

        _notifyIcon = New NotifyIcon() With {
            .Icon = _trayIcon,
            .Text = ProductNames.ShareManager,
            .Visible = True
        }
        _notifyIcon.ContextMenuStrip = BuildMenu()
        AddHandler _notifyIcon.DoubleClick, Sub() ShowMainWindow(Nothing)
        AddHandler UiLanguage.Changed, AddressOf OnLanguageChanged
        AddHandler _clipboard.StateChanged, AddressOf OnClipboardStateChanged
        AddHandler _clipboard.Finished, AddressOf OnClipboardFinished

        _messageWindow = New MessageWindow()
        _messageWindow.StageFolder = AddressOf StageFolder
        AddHandler _messageWindow.CommandAccepted, AddressOf OnPayloadReceived
        AddHandler _messageWindow.AppCommandReceived, AddressOf RunAppCommand
        AddHandler _messageWindow.TaskbarThemeChanged, AddressOf RefreshTaskbarInk
        AddHandler Application.Idle, AddressOf OnFirstIdle

        _statsTimer = New Timer With {.Interval = 30000}
        AddHandler _statsTimer.Tick, AddressOf OnStatsTimerTick
        _diskLetterTimer = New Timer With {.Interval = 30000}
        AddHandler _diskLetterTimer.Tick, AddressOf OnDiskLetterTimerTick
        _diskLetterTimer.Start()

        ' Resume sharing silently if it was ever started - covers the "dedicated
        ' server" scenario where Companion autostarts into the tray with no window.
        ResumeShareIfEnabled()

        ' The device agent of the exchange (ticket 180). Dormant unless the client gate is open AND an account is configured or a Google
        ' Drive sign-in is stored (ticket 269 P2: then the agent only serves the Drive listing, with no connection): with none of
        ' these, no agent is even constructed - no connection, no pipe, no registry value, no file.
        RegisterRemoteCommandHost()     ' FMSWIN-0373 P5: the host of remote commands, registered BEFORE the agent can receive one (TrayContext.RemoteCommand.vb)
        ExchangeDeviceHost.StartIfConfigured()
        ' The Google Drive channel (spec 203 section 5.10). Same dormant rule: with the gate shut, or with no stored sign-in, nothing is
        ' constructed and nothing is asked of Google; with a stored sign-in the poller starts and tells the page if Google lost it.
        If ExchangeFeatures.IsEnabled() Then DriveChannelHosts.StartIfSignedIn()
        ' A PC that runs the exchange server joins it by itself: one silent, bounded background effort, only where the server component is
        ' installed, no account is configured and the person has not disconnected on purpose (ExchangeLocalJoin).
        ExchangeLocalJoinHost.Start()
        ' Scheduled file operations (ticket 222): the engine lives in this tray process and nowhere else - it
        ' loads the stored operations and arms them. Not behind the Share opt-in (no port, no firewall).
        ScheduledHost.NotifyErrorHandler = AddressOf OnScheduledNotifyError
        ' L0297: the standalone scheduling window routes its autostart link here - this class owns the
        ' Manager settings window, so it is the one that can open its startup page.
        Scheduled_Manager_Form.OpenManagerSettingsPage = AddressOf ShowSettingsPageFromTray
        ' L0332: the live broadcast window's link to its standing preferences ("Live broadcast" page of the Manager settings).
        Live_Broadcast_Form.OpenManagerSettingsPage = AddressOf ShowSettingsPageFromTray
        ' FMSWIN-0387 P2: the External control window's two T1 actions lead to the Manager settings page of the exchange account.
        ExternalControlLauncher.OpenManagerSettingsPage = AddressOf ShowSettingsPageFromTray
        Live_Broadcast_Form.OpenOverviewWindow = AddressOf ShowOverviewWindow
        Scheduled_Manager_Form.OpenOverviewWindow = AddressOf ShowOverviewWindow
        ScheduledHost.Start()

        ' Who gets a window. An EXPLICIT gesture always does: a folder argument ("share
        ' this folder", jumps to the package wizard) or windowRequested (the viewer's Share
        ' Manager button / --show). Everything else - logon autostart, a double-click on
        ' the exe, a script - is a plain start and obeys the "Открывать окно менеджера
        ' при запуске" option, which is OFF by default: the program then lives in the
        ' tray exactly as it does at logon (spec §4.5.1 / §4.3). A plain start that is
        ' not the silent logon one leaves a short tray hint instead, so a user who
        ' double-clicked the exe is not left wondering whether anything started.
        If Not String.IsNullOrEmpty(initialFolder) Then
            ' A folder handed over on the command line is another process's request too: it is
            ' staged and put to the user like one that arrives over WM_COPYDATA.
            Dim startupCommand As CompanionCommand = CompanionCommand.Parse(initialFolder)
            If startupCommand.Kind = CompanionCommandKind.ShareFolder Then
                StageFolder(startupCommand)
                _pendingStartupProposals = True
            ElseIf windowRequested OrElse WantsWindowOnStartup() Then
                ShowMainWindow(Nothing)
            End If
        ElseIf welcomeDue OrElse windowRequested OrElse WantsWindowOnStartup() Then
            ShowMainWindow(Nothing, welcomeDue, Not silentLaunch)
            ' The welcome greets a fresh manager (212); its own handover opens the add flow (214 E-3). Never both.
            If addResourceRequested AndAlso Not welcomeDue Then _pendingStartupAddResource = True
            If addResourceCameraRequested AndAlso Not welcomeDue Then _pendingStartupAddResourceCamera = True
            If Not String.IsNullOrEmpty(schedulePayload) AndAlso Not welcomeDue Then
                _pendingStartupSchedule = True
                _pendingStartupScheduleFolder = CompanionCommand.Parse(schedulePayload).TargetPath
            End If
            If Not String.IsNullOrEmpty(broadcastPayload) AndAlso Not welcomeDue Then
                _pendingStartupBroadcast = True
                _pendingStartupBroadcastPath = CompanionCommand.Parse(broadcastPayload).TargetPath
            End If
        ElseIf Not silentLaunch Then
            ShowTrayHint()
        End If
    End Sub

    Private Sub RefreshTaskbarInk()
        If _disposed Then Return
        Dim lightTaskbar As Boolean = ShareIcons.IsLightTaskbar()
        If lightTaskbar = _lightTaskbar Then Return

        Dim nextIcon As Icon = ShareIcons.CreateTrayIcon(lightTaskbar)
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

    Private Function BuildMenu() As ContextMenuStrip
        Dim menu As New ContextMenuStrip()

        ' Primary action (bold) - open the Share Manager window.
        Dim miOpen As New ToolStripMenuItem(Localization.T("Открыть менеджер общего доступа"))
        Dim boldFont As New Font(menu.Font, FontStyle.Bold)
        miOpen.Font = boldFont
        AddHandler menu.Disposed,
            Sub()
                Try
                    boldFont.Dispose()
                Catch
                End Try
            End Sub
        AddHandler miOpen.Click, Sub() ShowOverviewWindow()
        menu.Items.Add(miOpen)
        menu.Items.Add(New ToolStripSeparator())

        ' "Share..": open the package wizard so the user first picks WHAT to share and
        ' with WHICH settings, then gets the QR - instead of dumping one fixed QR.
        Dim miShare As New ToolStripMenuItem(Localization.T("Поделиться.."))
        AddHandler miShare.Click, Sub() TrayShare()
        menu.Items.Add(miShare)
        AddHandler menu.Opening, Sub() miShare.Visible = WorkerProcess.IsAvailable()

        ' Broadcasts for StreamsPlayer (spec 159): absent - not disabled - unless this build offers the page
        ' AND the last status the worker gave says it serves the broadcast verbs. Decided on Opening, like the
        ' exchange item below; nothing is started by showing it.
        Dim miBroadcasts As New ToolStripMenuItem(Localization.T("Трансляции для StreamsPlayer..")) With {.Visible = False}
        AddHandler miBroadcasts.Click, Sub() ShowBroadcastsWindow("")
        menu.Items.Add(miBroadcasts)
        AddHandler menu.Opening, Sub() RefreshBroadcastTrayItem(miBroadcasts)

        ' Live broadcast (ticket 199): the producer of a live broadcast - the microphone, system audio
        ' or screen - in its own window, a vocabulary deliberately separate from the StreamsPlayer item
        ' above. Absent, not disabled, while the gate is shut (safety rule 6): LiveBroadcastHost.Offered
        ' is the gate (the owner's constant or the developer switch), decided on Opening so a switched-on
        ' machine needs no restart. Nothing is started by showing it; the window alone starts a broadcast.
        Dim miLive As New ToolStripMenuItem(Localization.T("Живая трансляция..")) With {.Visible = False}
        AddHandler miLive.Click, Sub() ShowLiveBroadcastWindow()
        menu.Items.Add(miLive)
        ' Visibility is the gate; the TEXT is the on-air state (safety rule 2): a broadcast that is
        ' running names what it captures, so the tray alone says "on air" before the window is opened.
        AddHandler menu.Opening, Sub()
                                      miLive.Visible = LiveBroadcastHost.Offered()
                                      If Not miLive.Available Then Return
                                      Dim state As LiveProducerState = LiveBroadcastHost.Controller().State
                                      If state.Running Then
                                          miLive.Text = Localization.TF("Идёт живая трансляция - {0}.", state.SourceName)
                                      Else
                                          miLive.Text = Localization.T("Живая трансляция..")
                                      End If
                                  End Sub

        BuildClipboardMenuItems(menu)
        If ScheduledHost.IsOffered() Then
            menu.Items.Add(New ToolStripSeparator())
            BuildScheduledMenuItems(menu)
        End If

        Dim exchangeSeparator As New ToolStripSeparator With {.Available = False}
        menu.Items.Add(exchangeSeparator)
        ' The asynchronous state refresh updates the label without starting the local server.
        Dim miExchange As New ToolStripMenuItem(ExchangeText.TrayItem(ExchangeRunKind.Unreadable)) With {.Visible = False}
        AddHandler miExchange.Click, Sub() ShowSettingsWindow(SettingsDestination.ExchangeServer, "exchange")
        menu.Items.Add(miExchange)
        AddHandler menu.Opening, Sub()
                                     RefreshExchangeTrayItem(miExchange)
                                     exchangeSeparator.Available = miExchange.Available
                                 End Sub

        menu.Items.Add(New ToolStripSeparator())
        Dim settingsItem As New ToolStripMenuItem(Localization.T("Настройки менеджера"))
        AddHandler settingsItem.Click, Sub() ShowSettingsWindow(SettingsDestination.Manager)
        menu.Items.Add(settingsItem)

        ' Online "publish your folders for Android" guide.
        Dim miDesc As New ToolStripMenuItem(Localization.T("Описание.."))
        AddHandler miDesc.Click, Sub() NetworkInfo.OpenInBrowser(ShareLinks.Localized(ShareGuide.SiteGuideUrl))
        menu.Items.Add(miDesc)
        AddHandler menu.Opening, Sub() miDesc.Visible = WorkerProcess.IsAvailable()

        ' Stop the SFTP server (worker process keeps running).
        Dim miStop As New ToolStripMenuItem(Localization.T("Выключить общий доступ"))
        AddHandler miStop.Click, Sub() TrayStop()
        menu.Items.Add(miStop)
        AddHandler menu.Opening, Sub() miStop.Visible = WorkerProcess.IsAvailable()

        menu.Items.Add(New ToolStripSeparator())

        ' Suite cross-link: open the viewer. Hidden when there is no viewer to
        ' open - the Server edition installs the Share Manager alone, so next to THAT
        ' exe there is none. Deciding on Opening rather than here: the menu is built
        ' once, and a viewer installed later would otherwise stay unreachable until
        ' the next restart. A menu item that silently does nothing is worse than one
        ' that is not there.
        Dim miViewer As New ToolStripMenuItem(Localization.TF("Открыть {0}", ProductNames.ShortLegacy))
        AddHandler miViewer.Click, Sub() LaunchViewer()
        menu.Items.Add(miViewer)
        AddHandler menu.Opening, Sub() miViewer.Visible = ViewerExePath().Length > 0

        ' The language picker and the log commands (open, folder, export for the author) are not
        ' here on purpose: the tray stays short, and they live in the Manager's settings -
        ' "Startup" (language), "Help" (open the log, its folder) and "About" (export the logs).
        Dim miExit As New ToolStripMenuItem(Localization.T("Выход"))
        AddHandler miExit.Click, Sub() ExitApplication()
        menu.Items.Add(miExit)

        Return menu
    End Function

    ''' <summary>The last status a worker gave this tray, for the broadcasts item only. Nothing means the worker
    ''' did not answer, and an item the worker has not vouched for is not shown.</summary>
    Private _broadcastStatus As WorkerStatus

    ''' <summary>Shows the broadcasts item from the last known status, then re-reads the status in the
    ''' background. A build that does not offer the page never asks the worker at all.</summary>
    Private Sub RefreshBroadcastTrayItem(item As ToolStripMenuItem)
        Try
            item.Visible = BroadcastPage.ShouldOffer(_broadcastStatus)
            If Not BroadcastPage.Offered Then Return
            Dim t As Task = RefreshBroadcastTrayVisibilityAsync(item)
        Catch ex As Exception
            AppFileLogger.LogException("Tray: broadcasts item", ex)
        End Try
    End Sub

    Private Async Function RefreshBroadcastTrayVisibilityAsync(item As ToolStripMenuItem) As Task
        Dim st As WorkerStatus = Await ShareController.GetStatusAsync()
        If _disposed OrElse item.IsDisposed Then Return
        _broadcastStatus = st
        item.Visible = BroadcastPage.ShouldOffer(st)
    End Function

    ''' <summary>Shows or hides the exchange item for the component's presence, then refreshes its text from a
    ''' background read. The read never starts, stops or changes anything.</summary>
    Private Sub RefreshExchangeTrayItem(item As ToolStripMenuItem)
        Try
            item.Visible = ExchangeProcess.IsAvailable()
            If Not item.Available Then Return
            Dim t As Task = RefreshExchangeTrayTextAsync(item)
        Catch ex As Exception
            AppFileLogger.LogException("Tray: exchange item", ex)
        End Try
    End Sub

    ''' <summary>The last state line the tray logged, so a change is written once and a menu opened ten times
    ''' on the same state writes nothing.</summary>
    Private _exchangeTrayLogged As String = ""

    Private Async Function RefreshExchangeTrayTextAsync(item As ToolStripMenuItem) As Task
        Try
            Dim read = Await Task.Run(
                Function()
                    Dim serviceExists As Boolean = ExchangeService.Exists()
                    Dim state As ServiceControl.ServiceState = If(serviceExists, ExchangeService.QueryState(), ServiceControl.ServiceState.NotInstalled)
                    Dim pid As Integer = ExchangeProcess.RunningPid()
                    Return (Kind:=ExchangeText.TrayKind(pid > 0, serviceExists, state), ServiceExists:=serviceExists, State:=state, Pid:=pid)
                End Function)
            If _disposed OrElse item.IsDisposed Then Return
            item.Text = ExchangeText.TrayItem(read.Kind)
            Dim line As String = "kind=" & read.Kind.ToString() & "; service exists=" & read.ServiceExists.ToString() &
                                 ", state=" & read.State.ToString() & "; console pid=" & read.Pid.ToString(Globalization.CultureInfo.InvariantCulture)
            If line <> _exchangeTrayLogged Then
                _exchangeTrayLogged = line
                AppFileLogger.LogStamped("Tray: exchange server item shows " & line)
            End If
        Catch ex As Exception
            ' Never a silent placeholder: the item keeps the bare name and the log says why.
            AppFileLogger.LogException("Tray: reading the exchange server state", ex)
        End Try
    End Function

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
            RefreshTrayState(_statsTimer.Enabled)
        Catch
        End Try
        Try
            If _mainWindow Is Nothing OrElse _mainWindow.IsDisposed Then Return
            _mainWindow.RefreshInterfaceLanguage()
        Catch
        End Try
    End Sub

    ''' <summary>Tray "Поделиться..": open the Share Manager window and route straight
    ''' into the package wizard, where the user chooses which folders + per-folder
    ''' settings to publish and then gets the QR. The window owns the running-server
    ''' check and folder list, so the wizard opens only once status is ready.</summary>
    Private Sub TrayShare()
        ShowMainWindow(Nothing)
        Try
            If _mainWindow IsNot Nothing AndAlso Not _mainWindow.IsDisposed Then _mainWindow.OpenShareWizardFromTray()
        Catch
        End Try
    End Sub

    Private Sub ShowOverviewWindow()
        ShowMainWindow(Nothing, overviewRequested:=True)
    End Sub

    ''' <summary>Set while a stats fetch is out. Without it a worker that stopped answering
    ''' collected one fire-and-forget request every 30 s - roughly 2900 a day, each holding a
    ''' thread and a pipe handle - because nothing marked the previous one as unfinished.</summary>
    Private _statsFetchInFlight As Boolean = False

    Private Sub OnStatsTimerTick(sender As Object, e As EventArgs)
        If _statsFetchInFlight Then Return
        Dim t As Task = UpdateTooltipStatsAsync()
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

    ''' <summary>Enriches the tray tooltip with a concise usage line while serving
    ''' (NotifyIcon.Text is capped ~63 chars). Fire-and-forget; never blocks the UI.</summary>
    Private Async Function UpdateTooltipStatsAsync() As Task
        _statsFetchInFlight = True
        Dim st As WorkerStatus
        Try
            st = Await ShareController.GetStatusAsync()
        Finally
            _statsFetchInFlight = False
        End Try
        If _disposed OrElse _notifyIcon Is Nothing Then Return
        ' If sharing was turned off while this fetch was in flight, RefreshTrayState(False)
        ' already stopped the poll timer and set the idle tooltip - don't clobber it back.
        If Not _statsTimer.Enabled Then Return
        Dim txt As String
        If st IsNot Nothing AndAlso st.Running Then
            txt = Localization.T("Общий доступ включён")
            If st.Stats IsNot Nothing Then
                txt &= Localization.TF(" · подключений: {0}", st.Stats.TotalConnections)
                Dim last As String = Share_Status_Form.ShortTime(st.Stats.LastConnectionAt)
                If last.Length > 0 Then txt &= Localization.TF(" · посл.: {0}", last)
            End If
        Else
            ' The worker is gone (stopped from elsewhere, crashed, or never came up) - or it
            ' was replaced by one on a newer protocol, which says so once. Stop
            ' polling it: this tick fires every 30 s for as long as Companion sits in the
            ' tray - weeks - and each one was a pointless pipe round-trip against something
            ' that is not there. RefreshTrayState(False) sets the idle tooltip and menu too.
            If st Is Nothing Then ShowRefusalOnce()
            RefreshTrayState(False)
            Return
        End If
        If txt.Length > 63 Then txt = txt.Substring(0, 63)
        Try
            _notifyIcon.Text = txt
        Catch
        End Try
    End Function

    ''' <summary>Tray "Выключить общий доступ": stop the SFTP server, then refresh the tray.</summary>
    Private Async Sub TrayStop()
        Try
            Await ShareController.StopServerAsync()
        Catch
        End Try
        RefreshTrayState(False)
        ' An open window kept "running" in its header after this (ticket 054 H-12).
        Try
            If _mainWindow IsNot Nothing AndAlso Not _mainWindow.IsDisposed Then
                Dim t As Task = _mainWindow.RefreshFromWorkerAsync()
            End If
        Catch
        End Try
    End Sub

    ''' <summary>Shows (creating/reusing) the main window and brings it to front. A
    ''' non-empty <paramref name="initialFolder"/> requests the "share this folder"
    ''' flow - handed to the constructor for a fresh window, routed into the live one
    ''' when a window is already up.</summary>
    Private Sub ShowMainWindow(initialFolder As String, Optional requestWelcome As Boolean = False, Optional allowWelcome As Boolean = False,
                               Optional overviewRequested As Boolean = False)
        Try
            Dim reused As Boolean = _mainWindow IsNot Nothing AndAlso Not _mainWindow.IsDisposed
            If Not reused Then
                _mainWindow = CreateMainWindow(initialFolder)
            ElseIf overviewRequested OrElse (Not _mainWindow.Visible AndAlso String.IsNullOrEmpty(initialFolder)) Then
                ' A plain open always lands on the overview; the view shown last is not remembered (FMSWIN-0376).
                _mainWindow.ShowOverview()
            End If
            If overviewRequested AndAlso _mainWindow.Enabled Then _mainWindow.HideOwnedViewsForOverview()
            If allowWelcome OrElse requestWelcome Then _mainWindow.RequestManagerWelcome(requestWelcome)
            If Not _mainWindow.Visible Then _mainWindow.Show()
            If _mainWindow.WindowState = FormWindowState.Minimized Then _mainWindow.WindowState = FormWindowState.Normal
            _mainWindow.Activate()
            _mainWindow.BringToFront()
            ForceToForeground(_mainWindow)

            ' The constructor only sees initialFolder for a NEW window. Reusing one used to
            ' throw the folder away silently - see MainWindow.ShareFolderFromWakeAsync.
            If reused AndAlso Not String.IsNullOrEmpty(initialFolder) Then
                Dim live As MainWindow = _mainWindow
                Dim folder As String = initialFolder
                ' Posted so the wake handler returns before the share flow (which awaits the
                ' worker and can open the wizard) starts.
                live.BeginInvoke(New Action(Sub()
                                                If live.IsDisposed Then Return
                                                Dim t As Task = live.ShareFolderFromWakeAsync(folder)
                                            End Sub))
            End If
        Catch
        End Try
    End Sub

    ''' <summary>Construct a settings owner without showing the main window's worker-start flow.</summary>
    Private Sub ShowSettingsWindow(destination As SettingsDestination, Optional page As String = "", Optional folder As String = "")
        If _disposed Then Return
        If _mainWindow Is Nothing OrElse _mainWindow.IsDisposed Then
            _mainWindow = CreateMainWindow(Nothing)
        End If
        _mainWindow.OpenSettings(destination, page, folder)
    End Sub

    ''' <summary>The one place a main window is made, with the tray's hooks - including the two windows the tray owns
    ''' that the overview's cards open (FMSWIN-0376).</summary>
    Private Function CreateMainWindow(initialFolder As String) As MainWindow
        Dim window As New MainWindow(initialFolder)
        window.ViewerExePathForPhoneRelay = AddressOf ViewerExePath
        window.OpenOverviewWindow = AddressOf ShowOverviewWindow
        window.OpenLiveBroadcastWindow = AddressOf ShowLiveBroadcastWindow
        window.OpenStreamsBroadcastsWindow = Sub() ShowBroadcastsWindow("")
        AddHandler window.ServerStateChanged, AddressOf RefreshTrayState
        AddHandler window.WelcomeDeclined, Sub() ShowTrayHint()
        Return window
    End Function

    <DllImport("user32.dll")>
    Private Shared Function SetForegroundWindow(hWnd As IntPtr) As Boolean
    End Function

    <DllImport("user32.dll")>
    Private Shared Function GetForegroundWindow() As IntPtr
    End Function

    ''' <summary>Pulls a just-shown window truly in front. Companion is a background
    ''' (tray) process, so <c>Show</c>/<c>Activate</c> alone often lands the window
    ''' BEHIND whoever woke us (the viewer). The viewer grants us the foreground right
    ''' (AllowSetForegroundWindow) right before the wake, so SetForegroundWindow now
    ''' succeeds; the brief TopMost toggle is a belt-and-suspenders fallback for when
    ''' that grant window was missed.</summary>
    Private Shared Sub ForceToForeground(f As Form)
        Try
            SetForegroundWindow(f.Handle)
            If GetForegroundWindow() <> f.Handle Then
                f.TopMost = True
                f.TopMost = False
                f.Activate()
            End If
        Catch
        End Try
    End Sub

    Private Sub ResumeShareIfEnabled()
        If Not ServerFeatures.IsEnabled() OrElse Not WorkerProcess.IsAvailable() Then Return
        Dim s As New ShareSettings()
        Try
            s.Load()
        Catch
        End Try
        If Not s.WorkerEverStarted Then Return
        ' Fire-and-forget: bring the worker up and reconcile its enforced readOnly
        ' with what the .fmscfg advertises, then refresh the tray.
        Dim t As Task = ResumeAsync()
    End Sub

    Private Async Function ResumeAsync() As Task
        Dim running As Boolean = False
        Try
            Dim st As WorkerStatus = Await ShareController.EnsureRunningReconciledAsync()
            running = st IsNot Nothing AndAlso st.Running
            If st Is Nothing Then ShowRefusalOnce()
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

    ''' <summary>Updates the tray tooltip to the current server state. Takes the
    ''' running flag directly (never re-fetches on the UI thread - a blocking
    ''' await there can deadlock).</summary>
    Private Sub RefreshTrayState(running As Boolean)
        _sharingNow = running   ' what the "status" command reports (L0316); the tooltip below is the same fact in words
        Try
            If _notifyIcon Is Nothing Then Return
            _notifyIcon.Text = If(running,
                Localization.T("Общий доступ включён"),
                ProductNames.ShareManager)
        Catch
        End Try
        ' While serving, keep the tooltip's usage counters fresh (immediate + every 30s).
        Try
            If running Then
                Dim t As Task = UpdateTooltipStatsAsync()
                _statsTimer.Start()
            Else
                _statsTimer.Stop()
            End If
        Catch
        End Try
    End Sub

    ''' <summary>Folders other processes asked this one to share. Never shared from here: each
    ''' goes to the user first (108 H01).</summary>
    Private ReadOnly _proposals As New FolderProposalQueue(AddressOf MonotonicClock.NowMs)
    Private _askingUser As Boolean

    ''' <summary>
    ''' Runs on the UI thread, AFTER the receiver has validated transport and command and
    ''' acknowledged. A show-window request shows the window; a folder only ever becomes a
    ''' proposal, answered by the user before AddShareRow/ApplySharedFolders can run.
    ''' </summary>
    Private Sub OnPayloadReceived(command As CompanionCommand)
        Select Case command.Kind
            Case CompanionCommandKind.ShowWindow
                ShowMainWindow(Nothing, FolderWelcomeDue(), True, overviewRequested:=True)
            Case CompanionCommandKind.PlainStart
                ' The exe was run again with nothing attached - same rule as a first plain
                ' start, and the running instance is the only one that can show the hint.
                If FolderWelcomeDue() Then
                    ShowMainWindow(Nothing, True)
                ElseIf WantsWindowOnStartup() Then
                    ShowMainWindow(Nothing, False, True)
                Else
                    ShowTrayHint()
                End If
            Case CompanionCommandKind.ShareFolder
                ' Already staged by the receiver (the verdict was part of the acknowledgement).
                If IsAlreadyShared(command.Folder) Then
                    ShowMainWindow(Nothing)
                    _mainWindow.SelectSharedFolder(command.Folder)
                    Return
                End If
                BeginInvokeProposals()
            Case CompanionCommandKind.Broadcast
                ShowBroadcastsWindow(command.TargetPath)
            Case CompanionCommandKind.Schedule
                ' Ticket 222 (7.4): the viewer's one launcher entry. The folder only PRE-FILLS the editor of a new
                ' operation; nothing is scheduled until the user saves it.
                ShowScheduledOperations(command.TargetPath)
            Case CompanionCommandKind.AddResource
                ' Spec 215: the window is shown exactly as a show-window wake shows it; when the manager's own welcome
                ' is due it greets and the add flow waits for its handover (214 E-3) instead of stacking on it.
                Dim welcomeDue As Boolean = FolderWelcomeDue()
                ShowMainWindow(Nothing, welcomeDue, True)
                If Not welcomeDue Then BeginOpenAddResource()
            Case CompanionCommandKind.AddResourceCamera
                ' Spec 227: camera QR scan
                Dim welcomeDue As Boolean = FolderWelcomeDue()
                ShowMainWindow(Nothing, welcomeDue, True)
                If Not welcomeDue Then BeginOpenAddResource(camera:=True)
            Case CompanionCommandKind.ClipboardSend
                ' Spec 230: a desktop shortcut. The action IS the request - no window is raised for it.
                BeginClipboard(isSend:=True)
            Case CompanionCommandKind.ClipboardGet
                BeginClipboard(isSend:=False)
        End Select
    End Sub

    Private Shared Function FolderWelcomeDue(Optional fresh As Boolean = False, Optional silent As Boolean = False,
                                             Optional folderLaunch As Boolean = False) As Boolean
        Return WorkerProcess.IsAvailable() AndAlso ManagerWelcomeModel.ShouldOpen(ManagerWelcomeStore.State(), fresh, silent, folderLaunch)
    End Function

    ' --- spec 230: the clipboard through the server --------------------------------------------------------

    ''' <summary>The two items and the cancel, absent (not disabled) with no account - decided on Opening, like the
    ''' exchange item, so an account added meanwhile needs no restart. Nothing is read by showing them.</summary>
    Private Sub BuildClipboardMenuItems(menu As ContextMenuStrip)
        Dim miSend As New ToolStripMenuItem(Localization.T("Отправить буфер на сервер")) With {.Visible = False}
        Dim miGet As New ToolStripMenuItem(Localization.T("Получить буфер с сервера")) With {.Visible = False}
        Dim miCancel As New ToolStripMenuItem(Localization.T("Отмена")) With {.Visible = False}
        miSend.Name = "clipboardTraySend"
        miGet.Name = "clipboardTrayGet"
        AddHandler miSend.Click, Sub() BeginClipboard(isSend:=True)
        AddHandler miGet.Click, Sub() BeginClipboard(isSend:=False)
        AddHandler miCancel.Click, Sub() _clipboard.Cancel()
        menu.Items.Add(miSend)
        menu.Items.Add(miGet)
        menu.Items.Add(miCancel)
        AddHandler menu.Opening,
            Sub()
                Dim offered As Boolean = _clipboard.IsOffered()
                Dim running As Boolean = _clipboard.IsRunning
                miSend.Visible = offered
                miGet.Visible = offered
                If offered Then
                    miSend.Text = ClipboardCoordinator.ActionText(isSend:=True)
                    miGet.Text = ClipboardCoordinator.ActionText(isSend:=False)
                End If
                miSend.Enabled = Not running
                miGet.Enabled = Not running
                miCancel.Visible = offered AndAlso running
            End Sub
    End Sub

    ''' <summary>Starts one send or get. The coordinator never throws and tells a second press that one is under way.</summary>
    Private Sub BeginClipboard(isSend As Boolean)
        If _disposed Then Return
        Dim t As Task = _clipboard.RunAsync(isSend)
    End Sub

    ''' <summary>While an operation runs its progress words replace the tooltip; the tooltip it had comes back when it ends.</summary>
    Private Sub OnClipboardStateChanged(sender As Object, e As EventArgs)
        If _disposed Then Return
        Try
            If _clipboard.IsRunning Then
                If _tooltipBeforeClipboard Is Nothing Then _tooltipBeforeClipboard = _notifyIcon.Text
                Dim words As String = _clipboard.ProgressText
                ' A notification-area tooltip is 63 characters at most; a longer one throws.
                _notifyIcon.Text = If(words.Length > 63, words.Substring(0, 63), words)
            ElseIf _tooltipBeforeClipboard IsNot Nothing Then
                _notifyIcon.Text = _tooltipBeforeClipboard
                _tooltipBeforeClipboard = Nothing
            End If
        Catch ex As Exception When TypeOf ex Is ArgumentException OrElse TypeOf ex Is InvalidOperationException
            ' a tooltip that cannot be set is not worth an operation
        End Try
    End Sub

    ''' <summary>The one result line. In the main window when it is on screen (it shows it itself); otherwise one tray
    ''' notification - the shortcut run has no window to put a sentence in.</summary>
    Private Sub OnClipboardFinished(sender As Object, e As ClipboardFinishedEventArgs)
        If _disposed OrElse e.Text.Length = 0 Then Return
        If _mainWindow IsNot Nothing AndAlso Not _mainWindow.IsDisposed AndAlso _mainWindow.ShowsClipboardNotice() Then Return
        Try
            _notifyIcon.ShowBalloonTip(8000, ProductNames.ShareManager, If(e.Text.Length > 250, e.Text.Substring(0, 250), e.Text),
                                       If(e.Succeeded, ToolTipIcon.Info, ToolTipIcon.Warning))
        Catch ex As Exception When TypeOf ex Is ArgumentException OrElse TypeOf ex Is InvalidOperationException
        End Try
    End Sub

    ''' <summary>Posts the guided add-resource flow to the window's own UI turn, after the wake handler has returned
    ''' its acknowledgement. The window decides whether it can open it (a worker that is missing or a busy window
    ''' leaves the plain window, never an error).</summary>
    Private Sub BeginOpenAddResource(Optional camera As Boolean = False)
        If _disposed OrElse _mainWindow Is Nothing OrElse _mainWindow.IsDisposed Then Return
        Dim live As MainWindow = _mainWindow
        Try
            live.BeginInvoke(New Action(Sub()
                                            If live.IsDisposed Then Return
                                            Dim t As Task = live.OpenResourceAddFromWakeAsync(camera:=camera)
                                        End Sub))
        Catch ex As Exception
            AppFileLogger.LogException("Companion add-resource wake", ex)
        End Try
    End Sub

    ''' <summary>
    ''' Every way into the broadcasts page (the tray item, a launch forwarded by the viewer) goes through the
    ''' same predicate as the item itself (spec 159 section 3.2). When it says no, the answer is one line in the
    ''' Share Manager window, not a page the user cannot use. The status is read fresh: a worker can be
    ''' replaced under a tray that has been up for weeks.
    ''' </summary>
    ''' <summary>The live broadcast window (ticket 199): one instance, shown on top. Opening it starts
    ''' nothing - safety rule 1 says a broadcast starts only by the user's act inside the window.</summary>
    Private _liveBroadcastWindow As Live_Broadcast_Form

    Private Sub ShowLiveBroadcastWindow()
        If _liveBroadcastWindow Is Nothing OrElse _liveBroadcastWindow.IsDisposed Then
            _liveBroadcastWindow = New Live_Broadcast_Form()
        End If
        Try
            _liveBroadcastWindow.Show()
            _liveBroadcastWindow.Activate()
        Catch
        End Try
    End Sub

    Private Async Sub ShowBroadcastsWindow(targetPath As String)
        Try
            If Not ServerFeatures.IsEnabled() OrElse Not WorkerProcess.IsAvailable() Then
                ShowMainWindow(Nothing)
                Return
            End If
            Dim status As WorkerStatus = Nothing
            If BroadcastPage.Offered Then status = Await ShareController.GetStatusAsync()
            If _disposed Then Return
            _broadcastStatus = status
            If Not BroadcastPage.ShouldOffer(status) Then
                AppFileLogger.WriteLine("Broadcasts: the page was asked for and is not offered (this build offers it: " &
                                        BroadcastPage.Offered.ToString() & "; the worker reports support: " &
                                        BroadcastController.IsSupported(status).ToString() & ")")
                ShowMainWindow(Nothing)
                If _mainWindow IsNot Nothing AndAlso Not _mainWindow.IsDisposed Then
                    Dim t As Task = _mainWindow.ShowNoticeAsync(
                        BroadcastMessages.Text(BroadcastMessages.EntryReason(status, BroadcastPage.Offered)))
                End If
                Return
            End If
            Dim result As DialogResult
            Using dlg As New Share_Broadcasts_Form(targetPath)
                If _mainWindow IsNot Nothing AndAlso _mainWindow.Visible AndAlso Not _mainWindow.IsDisposed Then
                    result = dlg.ShowDialog(_mainWindow)
                Else
                    result = dlg.ShowDialog()
                End If
            End Using
            If result = Share_Broadcasts_Form.OverviewResult Then ShowOverviewWindow()
        Catch ex As Exception
            AppFileLogger.LogException("ShowBroadcastsWindow", ex)
        End Try
    End Sub

    ''' <summary>The message loop is running: a folder handed over on the command line is put to
    ''' the user now, not from inside the constructor.</summary>
    Private Sub OnFirstIdle(sender As Object, e As EventArgs)
        RemoveHandler Application.Idle, AddressOf OnFirstIdle
        If _pendingStartupProposals Then
            _pendingStartupProposals = False
            BeginInvokeProposals()
        End If
        If _pendingStartupAddResource Then
            _pendingStartupAddResource = False
            BeginOpenAddResource()
        End If
        If _pendingStartupAddResourceCamera Then
            _pendingStartupAddResourceCamera = False
            BeginOpenAddResource(camera:=True)
        End If
        If _pendingStartupSchedule Then
            _pendingStartupSchedule = False
            ShowScheduledOperations(_pendingStartupScheduleFolder)
        End If
        If _pendingStartupBroadcast Then
            _pendingStartupBroadcast = False
            ShowBroadcastsWindow(_pendingStartupBroadcastPath)
        End If
    End Sub
    ''' <summary>The receiver's decision for a validated folder request, taken synchronously so
    ''' that the acknowledgement reflects it: queued/duplicate/already-shared = accepted.</summary>
    Private Function StageFolder(command As CompanionCommand) As Boolean
        If _disposed Then Return False
        Dim verdict As ProposalVerdict = _proposals.Offer(command.Folder, AddressOf IsAlreadyShared)
        AppFileLogger.WriteLine("Companion: folder proposal " & verdict.ToString())
        Return verdict <> ProposalVerdict.Full
    End Function

    Private Function IsAlreadyShared(canonicalFolder As String) As Boolean
        Try
            If _mainWindow Is Nothing OrElse _mainWindow.IsDisposed Then Return False
            Return _mainWindow.HasShareRow(canonicalFolder)
        Catch
            Return False
        End Try
    End Function

    ''' <summary>Puts queued proposals to the user one at a time. Posted, so the wake handler has
    ''' already returned its acknowledgement and the dialog never runs inside WndProc.</summary>
    Friend Sub BeginInvokeProposals()
        If _disposed OrElse _askingUser Then Return
        _askingUser = True
        Dim t As Task = AskUserAboutProposalsAsync()
    End Sub

    Private Async Function AskUserAboutProposalsAsync() As Task
        Try
            Await Task.Yield()
            Dim folder As String = _proposals.TakeNext()
            While folder.Length > 0 AndAlso Not _disposed
                Try
                    Await PutProposalToUserAsync(folder)
                Finally
                    _proposals.Complete(folder)
                End Try
                folder = _proposals.TakeNext()
            End While
        Catch ex As Exception
            AppFileLogger.LogException("Share Manager: putting a folder request to the user", ex)
        Finally
            _askingUser = False
        End Try
    End Function

    Private Async Function PutProposalToUserAsync(folder As String) As Task
        ' The existence check can block on a share that stopped answering: never on the UI thread.
        Dim exists As Boolean = Await Task.Run(Function()
                                                   Try
                                                       Return IO.Directory.Exists(folder)
                                                   Catch
                                                       Return False
                                                   End Try
                                               End Function)
        If _disposed Then Return
        If Not exists Then
            AppFileLogger.WriteLine("Share Manager: a requested folder does not exist - dropped")
            Return
        End If
        If Not ServerFeatures.IsEnabled() OrElse Not WorkerProcess.IsAvailable() Then
            ' Sharing is not available here; the window explains that. Nothing is queued.
            ShowMainWindow(Nothing)
            Return
        End If
        Dim answer As DialogResult = ManagerBox.Show(
            Localization.TF("Другая программа просит открыть папку на телефоне:" & vbCrLf & "{0}" & vbCrLf & vbCrLf &
                            "Телефоны с доступом к этому компьютеру смогут просматривать её файлы. Открыть папку?", folder),
            ProductNames.ShareManager, MessageBoxButtons.OKCancel, MessageBoxIcon.Warning,
            MessageBoxDefaultButton.Button2)
        If answer <> DialogResult.OK Then Return
        If _disposed Then Return
        ShowMainWindow(Nothing)
        If _disposed OrElse _mainWindow Is Nothing OrElse _mainWindow.IsDisposed Then Return
        Await _mainWindow.ShareFolderFromWakeAsync(folder)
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
        Try
            Dim beside As String = FirstViewerIn(IO.Path.GetDirectoryName(Application.ExecutablePath))
            If beside.Length > 0 Then Return beside
        Catch
        End Try

        ' The User edition's frozen Inno AppId - the same key its own installer writes
        ' and the Server installer reads to detect it. Per-user installs land in HKCU,
        ' machine-wide ones in HKLM (and under Wow6432Node on some upgrade paths).
        Const userEditionKey As String = InstallComponentSelection.UserEditionKey
        For Each hive As Microsoft.Win32.RegistryKey In {Microsoft.Win32.Registry.CurrentUser, Microsoft.Win32.Registry.LocalMachine}
            For Each sub_key As String In {userEditionKey, userEditionKey.Replace("Software\", "Software\WOW6432Node\")}
                Try
                    Using k As Microsoft.Win32.RegistryKey = hive.OpenSubKey(sub_key, False)
                        If k Is Nothing Then Continue For
                        Dim loc As String = TryCast(k.GetValue("InstallLocation"), String)
                        If String.IsNullOrWhiteSpace(loc) Then Continue For
                        Dim found As String = FirstViewerIn(loc.Trim().TrimEnd(IO.Path.DirectorySeparatorChar))
                        If found.Length > 0 Then Return found
                    End Using
                Catch
                End Try
            Next
        Next
        Return ""
    End Function

    ''' <summary>The mainline exe in that folder, else its 32-bit sibling, else "".</summary>
    Private Function FirstViewerIn(dir As String) As String
        If String.IsNullOrEmpty(dir) Then Return ""
        For Each name As String In {"FastMediaSorter_LITE.exe", "FastMediaSorter_x86.exe"}
            Try
                Dim candidate As String = IO.Path.Combine(dir, name)
                If IO.File.Exists(candidate) Then Return candidate
            Catch
            End Try
        Next
        Return ""
    End Function

    Private Sub LaunchViewer()
        Try
            Dim exe As String = ViewerExePath()
            If exe.Length > 0 Then
                Process.Start(New ProcessStartInfo(exe) With {.UseShellExecute = True})
            End If
        Catch
        End Try
    End Sub

    ' --- scheduled file operations (ticket 222, 7.3) ---------------------------------------------------

    ''' <summary>Run all now, Pause all / Resume all, and the page. The last failure rides as the item's hint.
    ''' What is offered is decided on Opening, from the engine - nothing is started by showing the menu.</summary>
    Private Sub BuildScheduledMenuItems(menu As ContextMenuStrip)
        Dim miOpen As New ToolStripMenuItem(Localization.T("Файловые операции по расписанию.."))
        AddHandler miOpen.Click, Sub() ShowScheduledOperations("")
        menu.Items.Add(miOpen)

        Dim miRunAll As New ToolStripMenuItem(Localization.T("Запустить все операции сейчас")) With {.Visible = False}
        AddHandler miRunAll.Click, Sub()
                                       Select Case ScheduledHost.Engine.RunAllNow()
                                           Case TriggerOutcome.Paused
                                               ShowTrayNotice(Localization.T("Расписание приостановлено: сначала возобновите его."))
                                           Case TriggerOutcome.NothingToRun
                                               ShowTrayNotice(Localization.T("Нет включённых операций."))
                                       End Select
                                   End Sub
        menu.Items.Add(miRunAll)

        Dim miPause As New ToolStripMenuItem(Localization.T("Приостановить расписание")) With {.Visible = False}
        AddHandler miPause.Click, Sub()
                                      Dim engine As ScheduledEngine = ScheduledHost.Engine
                                      engine.Paused = Not engine.Paused
                                  End Sub
        menu.Items.Add(miPause)

        AddHandler menu.Opening,
            Sub()
                Try
                    Dim engine As ScheduledEngine = ScheduledHost.Engine
                    Dim any As Boolean = engine.Snapshot().Count > 0
                    miRunAll.Visible = any
                    miPause.Visible = any
                    miPause.Text = If(engine.Paused, Localization.T("Возобновить расписание"), Localization.T("Приостановить расписание"))
                    ' The last failure as the hint, so the tray alone says that something did not run.
                    Dim failure As ScheduledFailureInfo = engine.LastFailure
                    miOpen.ToolTipText = If(failure Is Nothing, "", ScheduledText.FailureHint(failure))
                Catch ex As Exception
                    AppFileLogger.LogException("Tray: scheduled operations items", ex)
                End Try
            End Sub
    End Sub

    ''' <summary>Opens the standalone Scheduled operations window (L0297), on top of whoever woke us.</summary>
    Private Sub ShowScheduledOperations(folder As String)
        Dim window As Scheduled_Manager_Form = Scheduled_Manager_Form.OpenScheduledManager(folder, Nothing)
        If window IsNot Nothing AndAlso window.IsHandleCreated Then ForceToForeground(window)
    End Sub

    ''' <summary>The standalone scheduling window's autostart link: the Manager settings window's
    ''' startup page (L0297); also the live broadcast window's link to its "Live broadcast" page (L0332).</summary>
    Private Sub ShowSettingsPageFromTray(page As String)
        ShowSettingsWindow(SettingsDestination.Manager, page)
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

    Private Sub ExitApplication()
        ' Close the window while the message loop still runs, so its FormClosing writes
        ' the geometry; Dispose below repeats the Close as a backstop.
        Try
            If _mainWindow IsNot Nothing AndAlso Not _mainWindow.IsDisposed Then _mainWindow.Close()
        Catch
        End Try
        Share_Settings_Form.CloseRemoteWindowsForExit()
        ExitThread()
    End Sub

    Protected Overrides Sub Dispose(disposing As Boolean)
        If disposing AndAlso Not _disposed Then
            _disposed = True
            UnregisterRemoteCommandHost()
            Live_Broadcast_Form.OpenOverviewWindow = Nothing
            Scheduled_Manager_Form.OpenOverviewWindow = Nothing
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
            Try
                _statsTimer.Stop()
                _statsTimer.Dispose()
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
                ' Close BEFORE Dispose, as the language switch above does: FormClosing is
                ' where the window writes its geometry, and a bare Dispose skipped it, so
                ' Exit from the tray forgot where the window was (spec 028 phase 1).
                If _mainWindow IsNot Nothing AndAlso Not _mainWindow.IsDisposed Then
                    _mainWindow.Close()
                    _mainWindow.Dispose()
                End If
            Catch
            End Try
            Try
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
                _messageWindow.DestroyHandle()
            Catch
            End Try
            _trayIcon?.Dispose()
        End If
        MyBase.Dispose(disposing)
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

        ''' <summary>Ticket L0316: a command request of the profile (tag "FMSC") that was decoded, parsed and whose reply path
        ''' lies in this program's reply folder. Raised from a posted message, never from inside the sender's
        ''' SendMessage: the answer 1 has already been returned, so the work may show windows and wait.</summary>
        Public Event AppCommandReceived(request As AppCommandsLib.CommandRequest)

        ''' <summary>Stages a validated folder request (the receiver's synchronous half of the
        ''' decision); False means the queue is full and the sender gets ack 0.</summary>
        Public Property StageFolder As Func(Of CompanionCommand, Boolean)

        Private Const WM_APP_COMMAND As Integer = &H8000 + 41   ' WM_APP + 41: a taken command waits in the queue
        Private ReadOnly _taken As New System.Collections.Concurrent.ConcurrentQueue(Of AppCommandsLib.CommandRequest)()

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
            Dim request As AppCommandsLib.CommandRequest = Nothing
            If Not AppCommandsLib.CommandRequest.TryParse(text, request) Then
                ' APP-COMMANDS 0.2 item I.3: a line that cannot be read as a request is answered `refused` with an empty
                ' requestId into the reply file it names (only this program's own reply folder), and the message is taken (1).
                Dim unreadablePath As String = Nothing
                Dim unreadableReason As String = Nothing
                If AppCommandsLib.CommandDispatch.TryAnswerUnreadable(text, AppCommandsLib.ShareManagerCommandTable.ReplyFolder,
                                                                      unreadablePath, unreadableReason) Then
                    AppFileLogger.WriteLine("App command: a request line that could not be read - refused")
                    Try
                        Dim refused As AppCommandsLib.CommandResponse = AppCommandsLib.CommandResponse.ForReason(
                            String.Empty, unreadableReason, ShareManagerCommandText.ForReason(unreadableReason))
                        AppCommandsLib.CommandFiles.WriteWholeText(unreadablePath, refused.ToLine() & ControlChars.Lf)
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
            If AppCommandsLib.CommandDispatch.IsPastDelivery(request, AppCommandsLib.CommandRequest.MonotonicMs()) Then
                ' APP-COMMANDS item Y.1: this thread was busy past the delivery bound, so the sender has given up.
                AppFileLogger.WriteLine("App command: a request taken after the delivery bound - not run")
                Return AppCommandsLib.CommandBounds.LateAnswer
            End If
            _taken.Enqueue(request)
            If Not PostMessageW(Handle, WM_APP_COMMAND, IntPtr.Zero, IntPtr.Zero) Then
                Dim dropped As AppCommandsLib.CommandRequest = Nothing
                _taken.TryDequeue(dropped)
                Return 0
            End If
            Return 1
        End Function

        Protected Overrides Sub WndProc(ByRef m As Message)
            Const wmSettingChange As Integer = &H1A
            Const wmThemeChanged As Integer = &H31A
            If m.Msg = wmThemeChanged OrElse m.Msg = wmSettingChange Then
                Try
                    RaiseEvent TaskbarThemeChanged()
                Catch ex As Exception
                    AppFileLogger.LogException("Share Manager tray icon refresh", ex)
                End Try
            End If
            If m.Msg = WM_APP_COMMAND Then
                Dim request As AppCommandsLib.CommandRequest = Nothing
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
