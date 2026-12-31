Imports System.Drawing
Imports System.Diagnostics
Imports System.Runtime.InteropServices
Imports System.Text
Imports System.Threading
Imports System.Windows.Forms

''' <summary>
''' Entry point for the Share Manager (see ProductNames.ShareManager). Owns single-instance
''' enforcement and the viewer -&gt; Companion wake handshake, then hands off to the
''' tray-resident <see cref="TrayContext"/>. This is the Companion analogue of
''' the viewer's <c>Application_Events.vb</c> (mutex + WM_COPYDATA), with the roles
''' reversed: the viewer is the sender, Companion the receiver.
''' </summary>
Friend Module Program

    ''' <summary>Frozen technical anchor (CLAUDE.md light-rebrand rule) - never renamed.</summary>
    Public Const MutexName As String = "FastMediaSorterCompanionSingleInstanceMutex"

    ''' <summary>WM_COPYDATA payload meaning "just show your window" - no folder to share.
    ''' Frozen: the viewer sends this exact string (Main_Form.ShareLauncher.vb).</summary>
    Public Const ShowWindowCommand As String = "::fms-show-window::"

    ''' <summary>WM_COPYDATA payload meaning "programmatic plain start with no explicit show request".
    ''' The running instance obeys the "Open the manager window at startup" option (or first-start
    ''' greeting), unlike a bare manual launch which always opens the window.</summary>
    Public Const PlainStartCommand As String = "::fms-plain-start::"

    ''' <summary>Title of the hidden receiver window, used by a second instance to find the first.</summary>
    Friend Const MessageWindowTitle As String = "FastMediaSorterCompanionMessageWindow_{2f6a1c94}"

    ''' <summary>Tag for WM_COPYDATA messages to a Share Manager - one value for the viewer's wake
    ''' and this program's own second-instance forward (see <see cref="CopyDataTransport"/>).</summary>
    Friend Const CopyDataTag As Integer = CopyDataTransport.CompanionTag

    Private _uiInitialized As Boolean
    Private ReadOnly CrashHooksGate As New Object()
    Private _earlyCrashHooksAttachCount As Integer
    Private _threadExceptionHookAttached As Boolean
    Friend ReadOnly Property CopyDataTagPointer As IntPtr
        Get
            Return New IntPtr(CopyDataTag)
        End Get
    End Property
    Friend Const MaxPayloadBytes As Integer = CopyDataTransport.MaxPayloadBytes
    Friend Const Handled_Result As Integer = 1
    ''' <summary>Autostart passes this so a logon launch stays silently in the tray
    ''' (spec §4.5.1). A bare manual launch (without this flag and not an MSIX StartupTask)
    ''' always opens the window; only logon autostart and programmatic <c>start</c> /
    ''' <c>::fms-plain-start::</c> stay in the tray.</summary>
    Public Const TrayFlag As String = "--tray"

    ''' <summary>Command line form of <see cref="ShowWindowCommand"/>: "the user asked for the
    ''' window", so it opens whatever the "Open the manager window at startup" option says.
    ''' The viewer's Share Manager button passes it when it COLD-STARTS us (a running instance gets
    ''' the same intent over WM_COPYDATA instead).</summary>
    Public Const ShowWindowFlag As String = "--show"

    ''' <summary>WM_COPYDATA payload meaning "show the window and open the guided add-resource flow" (spec 215: the
    ''' viewer's welcome wizard, on a server row that is green). An intent with no path in it; a receiver that does not
    ''' know it is never sent it (<see cref="ShareActivationPolicy.IsAddResourceCapable"/>).</summary>
    Public Const AddResourceCommand As String = "::fms-add-resource::"
    Public Const AddResourceCameraCommand As String = "::fms-add-resource-camera::"

    ''' <summary>Command line form of <see cref="AddResourceCommand"/>, for a cold start.</summary>
    Public Const AddResourceFlag As String = "--add-resource"
    Public Const AddResourceCameraFlag As String = "--add-resource-camera"

    ''' <summary>Spec 230: the two clipboard intents - WM_COPYDATA payloads to a running manager and the command-line
    ''' switches of the two desktop shortcuts. Intents with no path in them; a receiver that does not know them is never
    ''' sent them (<see cref="ShareActivationPolicy.IsClipboardCapable"/>). Frozen once they ship: the shortcuts a person
    ''' keeps on the desktop carry the switches.</summary>
    Public Const ClipboardSendCommand As String = "::fms-clipboard-send::"
    Public Const ClipboardGetCommand As String = "::fms-clipboard-get::"
    Public Const ClipboardSendFlag As String = "--clipboard-send"
    Public Const ClipboardGetFlag As String = "--clipboard-get"

    ''' <summary>FMSWIN-0521: open the Media Exchange Server window (W3).</summary>
    Public Const ExchangeServerCommand As String = CompanionCommand.ExchangeCommand
    Public Const ExchangeServerFlag As String = "--exchange-server"

    ''' <summary>FMSWIN-1507: viewer-to-manager circle notify and explicit safe account switch markers/flag.</summary>
    Public Const CircleNotifyCommand As String = CompanionCommand.CircleNotifyCommand
    Public Const CircleSwitchCommand As String = CompanionCommand.CircleSwitchCommand
    Public Const CircleSwitchFlag As String = "--circle-switch"
    ''' <summary>FMSWIN-1539: viewer-to-manager post-link own-drives choice markers/flag.</summary>
    Public Const CircleOpenDrivesCommand As String = CompanionCommand.CircleOpenDrivesCommand
    Public Const CircleOpenDrivesFlag As String = "--circle-open-drives"
    Public Const CircleDeclineDrivesCommand As String = CompanionCommand.CircleDeclineDrivesCommand
    ''' <summary>FMSWIN-1540: viewer-to-manager silent sign-out marker/flag.</summary>
    Public Const CircleSignOutCommand As String = CompanionCommand.CircleSignOutCommand
    Public Const CircleSignOutFlag As String = "--circle-sign-out"

    ''' <summary>Held by the one cold-start operation of the clipboard functions: a second shortcut press while one runs
    ''' is told so in a sentence instead of starting a second operation.</summary>
    Friend Const ClipboardOneShotMutexName As String = "FastMediaSorterCompanionClipboardOneShotMutex"

    ''' <summary>What a command-line argument says about the clipboard functions.</summary>
    Friend Enum ClipboardSwitch
        None = 0
        Send = 1
        Receive = 2
    End Enum

    ''' <summary>Where a launch goes once its instance role is known (spec 230 rule 3): to the running manager, to ONE cold-start
    ''' action that exits, or on to the tray manager.</summary>
    Friend Enum LaunchRoute
        ForwardToRunning = 0
        ClipboardOneShot = 1
        TrayManager = 2
    End Enum

    ''' <summary>The switch an argument is: the dash form, the slash form or the marker form of one of the two functions. The marker
    ''' form is exact (it is a payload, not a person's typing); the flags are not case-sensitive.</summary>
    Friend Function ClipboardSwitchOf(arg As String) As ClipboardSwitch
        If arg Is Nothing Then Return ClipboardSwitch.None
        If String.Equals(arg, ClipboardSendFlag, StringComparison.OrdinalIgnoreCase) OrElse
           String.Equals(arg, "/clipboard-send", StringComparison.OrdinalIgnoreCase) OrElse
           String.Equals(arg, ClipboardSendCommand, StringComparison.Ordinal) Then Return ClipboardSwitch.Send
        If String.Equals(arg, ClipboardGetFlag, StringComparison.OrdinalIgnoreCase) OrElse
           String.Equals(arg, "/clipboard-get", StringComparison.OrdinalIgnoreCase) OrElse
           String.Equals(arg, ClipboardGetCommand, StringComparison.Ordinal) Then Return ClipboardSwitch.Receive
        Return ClipboardSwitch.None
    End Function

    ''' <summary>The payload a second instance forwards for the switches given, or "" when neither was given. Both at once is a
    ''' mistake of whoever wrote the command line; the send is the one that cannot lose data.</summary>
    Friend Function ClipboardPayloadOf(sendRequested As Boolean, getRequested As Boolean) As String
        If sendRequested Then Return ClipboardSendCommand
        If getRequested Then Return ClipboardGetCommand
        Return ""
    End Function

    ''' <summary>A running manager gets the request forwarded; with none running a clipboard switch does its one action and exits,
    ''' and anything else is the tray manager.</summary>
    Friend Function RouteOf(role As InstanceRole, clipboardRequested As Boolean) As LaunchRoute
        If role = InstanceRole.Existing Then Return LaunchRoute.ForwardToRunning
        If clipboardRequested Then Return LaunchRoute.ClipboardOneShot
        Return LaunchRoute.TrayManager
    End Function

    <STAThread>
    Friend Sub Main(args As String())
        ' FMSWIN-1387: attach process-wide and unobserved-task crash hooks at the very start of Main
        ' so failures during early startup (temp folder, service/CLI switches, mutex, language, hosting)
        ' reach companion.log without waiting for UI initialization.
        EnsureEarlyCrashHooksAttached()
        ' FMSWIN-1180: before anything makes a temporary file or starts a child process.
        TempFolderSetting.Apply()
        ' FMSWIN-0758: transient windowless comeback guard exits before any UI/WinForms/WPF initialization.
        If ShutdownRecoveryGuard.TryRunIfRequested(args) Then
            Environment.ExitCode = 0
            Return
        End If
        ManagerAskKitSeam.Install()
        FmsWinProductExchangeHost.Install() ' FMSWIN-0900: the product side of the exchange kit's host seam
        ShareManagerScheduledHost.Install() ' FMSWIN-0941: the Share Manager's side of the scheduled kit's host seam
        Connection_Diagnosis_Dialog.KitDoor = AddressOf ConnectionDiagnosisDialogs.RunAndShowAsync
        AppFileLogger.Initialize()
        TempFolderSetting.LogFailure()
        ' FMSWIN-0956: the service image the system starts and the elevated register / password helpers answer here, before
        ' the command client, the mutex or any window.
        Dim serviceExit As Integer = 0
        If ShareManagerScheduledHost.TryRunServiceSwitch(args, serviceExit) Then
            Environment.ExitCode = serviceExit
            Return
        End If
        ' APP-COMMANDS (ticket L0316): a command line that IS a command (a verb word that names no file) is answered here, or
        ' handed to the running manager, before the mutex is touched or anything is shown. Every other line - the empty one,
        ' --tray, a folder, each spelling the program shipped - is sorted below exactly as it always was.
        Dim commandExit As Integer = 0
        If ShareManagerCommandClient.TryRun(args, commandExit) Then
            Environment.ExitCode = commandExit
            Return
        End If
        ' A manager a command started carries a mark (APP-COMMANDS item AC); it is read once and not passed on.
        AppCommands.ColdStartHandOff.TakeMark()
        ' SIBLING-INVOCATION rules 1 and 7 (FMSWIN-0907, FMSWIN-1363): write the install record via Sza.FileEngineKit.
        Try
            Dim exePath As String = System.IO.Path.GetFullPath(System.Diagnostics.Process.GetCurrentProcess().MainModule.FileName)
            Dim isPackaged As Boolean = Sza.ActivationKit.PackageInfo.IsPackaged
            Dim aliasPath As String = String.Empty
            If isPackaged Then
                Dim family As String = Sza.ActivationKit.PackageInfo.FamilyName
                If Not String.IsNullOrEmpty(family) Then
                    aliasPath = System.IO.Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                        "Microsoft", "WindowsApps", family, System.IO.Path.GetFileName(exePath))
                End If
            End If
            Dim self As New Sza.FileEngineKit.SiblingSelf With {
                .ProductId = AppCommands.ShareManagerCommandTable.ProductId,
                .ExePath = exePath,
                .Version = If(System.Diagnostics.FileVersionInfo.GetVersionInfo(exePath).FileVersion, String.Empty),
                .ManifestVersion = AppCommands.ShareManagerCommandTable.CliVersion,
                .IsPackaged = isPackaged,
                .AliasPath = aliasPath,
                .Channel = If(isPackaged, "msix", "copy")
            }
            Sza.FileEngineKit.SiblingRecordWriter.EnsureOwnRecord(self)
        Catch
            ' A missing record only means a finder falls back to the later steps of rule 2.
        End Try
        ' What only this program knows (host mode, the worker's reachability), for the hosting report
        ' of "Send the log to the author" (ticket 182 L-4) - registered before anything can ask.
        HostingContext.Register()
        ' Sort the arguments into: silent-tray flag, explicit show-window request, folder.
        Dim plan As LaunchPlan = LaunchArguments.Classify(args, IsPackagedStartupTaskLaunch())
        Dim silentTray As Boolean = plan.SilentTray
        Dim windowRequested As Boolean = plan.WindowRequested
        Dim addResourceRequested As Boolean = plan.AddResourceRequested
        Dim addResourceCameraRequested As Boolean = plan.AddResourceCameraRequested
        ' Spec 230: the two clipboard shortcuts. Neither asks for the window: the action is the whole request.
        Dim clipboardSendRequested As Boolean = plan.ClipboardSendRequested
        Dim clipboardGetRequested As Boolean = plan.ClipboardGetRequested
        ' Ticket 222: the viewer's schedule launcher passes ONE token ("::fms-schedule::" + a folder) - never a bare
        ' folder, which this program would take for a folder to share. The broadcast launcher's marker likewise (L0316).
        Dim schedulePayload As String = plan.SchedulePayload
        Dim broadcastPayload As String = plan.BroadcastPayload
        Dim folder As String = plan.Folder

        ' What a second instance forwards to the first: the folder, an explicit show-window
        ' request, or the plain-start marker (which the running instance answers per the
        ' startup option). A silent logon launch that finds us already up forwards NOTHING -
        ' there is nothing to do and a boot must stay quiet.
        Dim payload As String = plan.ForwardPayload()

        ' From before the claim on, a command that finds no manager listening yet waits for this process (item AC).
        AppCommands.ColdStartHandOff.Announce(MutexName)

        Dim lockResult As Sza.ActivationKit.SingleInstanceLockResult = Sza.ActivationKit.SingleInstanceLockResult.AccessDenied
        Dim mtx As Sza.ActivationKit.SingleInstanceLock = Nothing
        Dim mutexFailure As Exception = Nothing
        Try
            lockResult = Sza.ActivationKit.SingleInstanceLock.TryAcquire(MutexName, TimeSpan.Zero, mtx)
        Catch ex As Exception
            mutexFailure = ex
        End Try
        Dim createdNew As Boolean = (lockResult = Sza.ActivationKit.SingleInstanceLockResult.Acquired)
        If mutexFailure Is Nothing AndAlso lockResult = Sza.ActivationKit.SingleInstanceLockResult.AccessDenied Then
            mutexFailure = New UnauthorizedAccessException("Single-instance mutex could not be opened (access denied).")
        End If

        ' The decision is a function of what the call did (InstanceOwnership): access denied is
        ' "an instance exists" (an elevated one's DACL excludes our token), and an UNEXPECTED
        ' failure is never "first" - that used to start a second tray icon and a second manager
        ' over one worker pipe, with nothing in the log.
        Dim role As InstanceRole = InstanceOwnership.Decide(createdNew, mutexFailure)
        ' FMSWIN-0980: the mutex above is per Windows session, so it cannot see a same-user
        ' manager in another session (RDP plus a lab or service session). A second one would sign
        ' in with the same device identity and flap the account connection, so it takes the
        ' Existing role here: forward where reachable, otherwise refuse - never connect.
        Dim crossSessionSecond As Boolean = False
        If role = InstanceRole.Primary Then
            crossSessionSecond = CrossSessionGuard.SameUserCopyInOtherSession()
            If crossSessionSecond Then
                role = InstanceRole.Existing
                AppFileLogger.WriteLine("Share Manager already running in another session for this user: refusing a second connection")
            End If
        End If
        If role <> InstanceRole.Primary Then AppCommands.ColdStartHandOff.Withdraw()
        If InstanceOwnership.IsUnexpected(mutexFailure) Then
            AppFileLogger.LogException("Share Manager single-instance mutex", mutexFailure)
        ElseIf mutexFailure IsNot Nothing Then
            AppFileLogger.WriteLine("Mutex creation denied (UnauthorizedAccessException) - an instance exists")
        End If

        Try
            If role = InstanceRole.Unavailable Then
                AppFileLogger.WriteLine("Share Manager not started: the single-instance mutex could not be examined")
                CompanionGlobals.LoadLanguage()
                EnsureUiInitialized()
                ManagerBox.Show(Localization.T("Не удалось определить, запущен ли Share Manager. Второй экземпляр не запускается."),
                                ProductNames.ShareManager, MessageBoxButtons.OK, MessageBoxIcon.Error)
                Return
            End If

            If role = InstanceRole.Existing Then
                ' Another instance already owns the tray - forward our intent to it and exit.
                ' Never start a competing manager: if it cannot be reached, say so. A silent
                ' logon launch that found a manager already up forwards NOTHING and stays quiet,
                ' so only a visible cross-session launch is told (FMSWIN-0980).
                If payload.Length > 0 Then
                    Dim forwarded As ForwardOutcome = ForwardToRunningInstance(payload)
                    If forwarded <> ForwardOutcome.Delivered AndAlso Not (silentTray AndAlso (plan.CircleSwitchRequested OrElse plan.CircleNotifyRequested OrElse plan.CircleOpenDrivesRequested OrElse plan.CircleDeclineDrivesRequested OrElse plan.CircleSignOutRequested)) Then ReportForwardFailure()
                ElseIf crossSessionSecond AndAlso Not silentTray Then
                    ReportForwardFailure()
                End If
                Return
            End If

            ' Spec 230: a clipboard shortcut that finds NO manager running does its one action and exits - it never starts the
            ' tray manager, the worker or the exchange agent. The manager's mutex is let go first: the action is seconds long,
            ' and a manager the person starts meanwhile must be the primary, not a launch that forwards to a message window
            ' that does not exist. The action has its own mutex, so a second press is told so instead of racing the first.
            If RouteOf(role, clipboardSendRequested OrElse clipboardGetRequested) = LaunchRoute.ClipboardOneShot Then
                If role = InstanceRole.Primary AndAlso mtx IsNot Nothing Then
                    mtx.Dispose()
                    mtx = Nothing
                    role = InstanceRole.Existing   ' nothing left to release in Finally
                    AppCommands.ColdStartHandOff.Withdraw()
                End If
                Environment.ExitCode = RunClipboardOneShot(clipboardSendRequested)
                Return
            End If

            ' FMSWIN-0758 (REMOTE-CONTROL rule 22): ask Windows to close the Share Manager after ordinary
            ' applications (0x100..0x1FF) so another program's shutdown veto happens while we still run.
            AppCommands.DeviceVerbs.RequestLateShutdownOrder()

            ' Read the shared UI-language flag before any Share text is built, so
            ' Companion matches the viewer's language (invariant 9).
            CompanionGlobals.LoadLanguage()

            ManagerWelcomeStore.CaptureFreshProfile()

            ' ONE line about the machine this log came from (ticket 182 L-8): version, OS and build,
            ' Server or client, session and RDP, host mode, the components, the two services. Only
            ' the primary instance writes it - a forwarding launch exits before this point.
            HostingContext.LogStartState()

            ' Load samples for a long-run study (debug-logging build, or FMS_LOAD_SAMPLE_SECONDS): this
            ' process plus the share worker and the exchange server, found by name in any session, so the
            ' Server edition's service processes are measured too.
            LoadSampler.Start(AddressOf AppFileLogger.WriteLine, WorkerProcess.ProcessName, ExchangeProcess.ProcessName)

            ' Upgrade migration (spec §9.3): if logon autostart still points at the
            ' bare worker (old viewer behavior), repoint it at Companion.exe so the
            ' tray icon appears at logon. No-op otherwise.
            AutostartManager.MigrateRunTargetIfNeeded()

            ' Server edition only, once per account: register our own logon autostart, so a
            ' reboot leaves the tray icon behind and not just a running service with no way
            ' to reach it. Deliberately silent about a decision already taken - see
            ' AutostartManager.ShouldOfferAutostart. Must run AFTER the migration above so
            ' it reads the migrated value instead of racing it.
            AutostartManager.OfferForSystemServiceHostOnce()

            ' FMSWIN-0956: a registered scheduled-operations service runs a private copy of this exe; after an upgrade it
            ' is brought up to date here, without elevation. A no-op when no service is registered.
            ShareManagerScheduledHost.RefreshServiceImageInBackground()

            EnsureUiInitialized()

            ' Who decides whether the window shows: a manual launch (bare start, shortcut, --show,
            ' or a folder to share) always opens the window; logon autostart (--tray or MSIX
            ' StartupTask) stays silent in the tray, and programmatic start / ::fms-plain-start::
            ' obeys the "Open the manager window at startup" option (off by default).
            Dim initialFolderArg As String = If(plan.FromViewer AndAlso Not String.IsNullOrEmpty(folder),
                                                CompanionCommand.ViewerShareCommandPrefix & folder, folder)
            Using ctx As New TrayContext(initialFolderArg, windowRequested, silentTray, addResourceRequested, schedulePayload, addResourceCameraRequested, broadcastPayload, plan.PageId, plan.ExchangeServerRequested, plan.CircleSwitchRequested, plan.CircleOpenDrivesRequested, plan.CircleSignOutRequested)
                Application.Run(ctx)
            End Using
        Finally
            If mtx IsNot Nothing Then
                mtx.Dispose()
            End If
        End Try
    End Sub

    ''' <summary>True when Windows launched this MSIX-packaged copy through its logon StartupTask
    ''' (which passes no command-line arguments). Always False for unpackaged builds.</summary>
    Private Function IsPackagedStartupTaskLaunch() As Boolean
        If Not Sza.ActivationKit.PackageInfo.IsPackaged Then Return False
        Try
            Dim activated As Windows.ApplicationModel.Activation.IActivatedEventArgs =
                Windows.ApplicationModel.AppInstance.GetActivatedEventArgs()
            Return activated IsNot Nothing AndAlso
                   activated.Kind = Windows.ApplicationModel.Activation.ActivationKind.StartupTask
        Catch
            Return False
        End Try
    End Function

    ''' <summary>Initializes WinForms visual/DPI defaults, theme service, and glyph opener once before any kit dialog or window.</summary>
    Private Sub EnsureUiInitialized()
        If _uiInitialized Then Return
        _uiInitialized = True
        PrepareUi()
        ThemeService.Initialize()
        ButtonGlyphs.AssetOpener = AddressOf CompanionAssets.OpenBundledAsset
    End Sub

    Friend ReadOnly Property EarlyCrashHooksAttached As Boolean
        Get
            Return AppFileLogger.CrashCaptureInstalled
        End Get
    End Property

    Friend ReadOnly Property EarlyCrashHooksAttachCount As Integer
        Get
            SyncLock CrashHooksGate
                Return _earlyCrashHooksAttachCount
            End SyncLock
        End Get
    End Property

    ''' <summary>Installs Sza.DiagnosticsKit.CrashCapture once before UI initialization so early
    ''' startup crashes reach crash.log without double-subscribing UnhandledException or
    ''' UnobservedTaskException.</summary>
    Friend Function EnsureEarlyCrashHooksAttached() As Boolean
        SyncLock CrashHooksGate
            If Not AppFileLogger.InstallEarlyCrashCapture() Then Return False
            _earlyCrashHooksAttachCount += 1
            Return True
        End SyncLock
    End Function

    ''' <summary>Tests only: detaches CrashCapture so tests leave no leaked handlers.</summary>
    Friend Sub DetachEarlyCrashHooksForTesting()
        SyncLock CrashHooksGate
            AppFileLogger.DetachCrashCaptureForTesting()
        End SyncLock
    End Sub

    ''' <summary>What every process that shows anything needs before its first control: crash logging, visual styles, DPI mode
    ''' and the one app-wide font. Shared by the tray manager and the clipboard one-shot.</summary>
    Private Sub PrepareUi()
        ' Crash logging, the way the viewer has it (ticket 054 H-11). Without it an
        ' exception escaping an Async Sub handler reached the user as the raw WinForms
        ' "Unhandled exception" dialog of a tray app, and nothing of it reached
        ' companion.log - the file "Send the log to the author" ships. Before the first
        ' window: the mode can only be set while no control exists on this thread.
        EnsureEarlyCrashHooksAttached()
        SyncLock CrashHooksGate
            If Not _threadExceptionHookAttached Then
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException)
                AddHandler Application.ThreadException, AddressOf OnThreadException
                _threadExceptionHookAttached = True
            End If
        End SyncLock

        Application.EnableVisualStyles()
        Application.SetCompatibleTextRenderingDefault(False)
        Try
            Application.SetHighDpiMode(HighDpiMode.PerMonitorV2)
        Catch
            ' Older shells may reject PerMonitorV2 at runtime - the manifest still covers it.
        End Try
        ' Set the UI font ONCE, app-wide. Doing this (instead of Me.Font on each form)
        ' keeps the AutoScaleMode.Font baseline consistent, so forms scale correctly at
        ' 125/150/175% DPI instead of shrinking (the fixed-ClientSize-came-out-small bug).
        Try
            Application.SetDefaultFont(New Font("Segoe UI", 9.0F))
        Catch
        End Try
    End Sub

    ''' <summary>
    ''' Spec 230: the cold start of a clipboard shortcut - the action runs, its one result line is shown as a tray
    ''' notification, and the process ends. Returns the exit code (0 = done, 1 = not done).
    ''' </summary>
    Private Function RunClipboardOneShot(isSend As Boolean) As Integer
        Dim outcome As ShareManagerClipboardOutcome = Nothing
        Return RunClipboardOneShot(isSend, outcome)
    End Function

    ''' <summary>The same one action, also handing back what the command line's clipboard verbs answer (L0316): the closed
    ''' outcome token, the byte count, the contract's exit code and the sentence. The returned code is still 0 or 1.</summary>
    Friend Function RunClipboardOneShot(isSend As Boolean, ByRef outcome As ShareManagerClipboardOutcome) As Integer
        CompanionGlobals.LoadLanguage()
        Dim oneShot As Sza.ActivationKit.SingleInstanceLock = Nothing
        Dim alreadyRunning As Boolean = False
        Try
            Try
                Dim oneShotResult As Sza.ActivationKit.SingleInstanceLockResult =
                    Sza.ActivationKit.SingleInstanceLock.TryAcquire(ClipboardOneShotMutexName, TimeSpan.Zero, oneShot)
                alreadyRunning = (oneShotResult <> Sza.ActivationKit.SingleInstanceLockResult.Acquired)
            Catch ex As Exception
                AppFileLogger.LogException("Clipboard one-shot mutex", ex)
            End Try
            ' The theme too: this process shows a tray menu, and the palette must reach it (UI-SIZING section 8).
            EnsureUiInitialized()
            Return ClipboardOneShot.Run(isSend, alreadyRunning, outcome)
        Finally
            If oneShot IsNot Nothing Then
                oneShot.Dispose()
            End If
        End Try
    End Function

    ' --- crash logging (ticket 054 H-11) ------------------------------------------

    ''' <summary>An exception escaping a UI event handler. Logged, recorded as contained in crash.log,
    ''' and the tray app carries on - the default dialog offered "Continue" anyway, with a stack trace
    ''' nobody could act on.</summary>
    Private Sub OnThreadException(sender As Object, e As ThreadExceptionEventArgs)
        AppFileLogger.LogException("Unhandled UI exception", e.Exception)
        AppFileLogger.RecordCrash(Sza.DiagnosticsKit.CrashKind.Contained, e.Exception)
    End Sub

    ''' <summary>Testable redacting exception helper retained for unit tests (live process-wide
    ''' UnhandledException is owned solely by Sza.DiagnosticsKit.CrashCapture.Install).</summary>
    Friend Sub HandleUnhandledException(exceptionObject As Object, isTerminating As Boolean)
        Try
            Dim ex As Exception = TryCast(exceptionObject, Exception)
            If ex IsNot Nothing Then
                AppFileLogger.LogException("Unhandled exception (terminating=" & isTerminating.ToString() & ")", ex)
            Else
                Dim detail As String = If(exceptionObject IsNot Nothing, exceptionObject.ToString(), "<null>")
                AppFileLogger.LogStamped("Unhandled non-exception object (terminating=" & isTerminating.ToString() & "): " & detail)
            End If
        Catch
            ' Logging must never add a second failure during crash handling.
        End Try
    End Sub

    ''' <summary>Testable redacting unobserved-task helper retained for unit tests (live process-wide
    ''' UnobservedTaskException is owned solely by Sza.DiagnosticsKit.CrashCapture.Install).</summary>
    Friend Sub HandleUnobservedTaskException(ex As AggregateException, Optional setObserved As Action = Nothing)
        Try
            AppFileLogger.LogException("Unobserved task exception", ex)
        Catch
        End Try
        If setObserved IsNot Nothing Then
            Try : setObserved() : Catch : End Try
        End If
    End Sub

    ' --- WM_COPYDATA forward to the already-running instance ------------------

    ''' <summary>
    ''' Hands the request to the running instance. The payload is refused whole if it cannot be sent
    ''' whole - never truncated, because a shorter path can name a different folder. One monotonic
    ''' deadline bounds the window search and every send; the first acknowledgement stops it. A
    ''' send that timed out has an UNCERTAIN outcome: the folder request is therefore never replayed
    ''' as a mutation by a fallback - the receiver de-duplicates what it did get.
    ''' </summary>
    Friend Function ForwardToRunningInstance(payload As String) As ForwardOutcome
        Dim bytes As Byte() = Nothing
        Dim refusal As PayloadRefusal
        If CompanionCommand.Parse(payload).Kind = CompanionCommandKind.Invalid OrElse
           Not CopyDataTransport.TryEncode(payload, bytes, refusal) Then
            AppFileLogger.WriteLine("Companion forward: payload refused (" & refusal.ToString() & "), not sent")
            Return ForwardOutcome.TimedOut
        End If

        Dim manualAdvice As Boolean = False
        Dim outcome As ForwardOutcome = CopyDataTransport.RunForward(
            AddressOf MonotonicClock.NowMs,
            Sub(pauseMs) Thread.Sleep(pauseMs),
            Function(sendTimeoutMs) SendOnce(bytes, sendTimeoutMs, manualAdvice))
        If outcome = ForwardOutcome.Delivered AndAlso manualAdvice Then
            CompanionGlobals.LoadLanguage()
            EnsureUiInitialized()
            ManagerBox.Show(Localization.TF("Share Manager старой версии не умеет безопасно принимать папку отсюда. Обновите его или добавьте папку в нём вручную:" & vbCrLf & "{0}", payload),
                            ProductNames.ShareManager, MessageBoxButtons.OK, MessageBoxIcon.Information)
        End If
        AppFileLogger.WriteLine("Companion forward: " & outcome.ToString())
        Return outcome
    End Function

    Private Function SendOnce(bytes As Byte(), sendTimeoutMs As Integer, ByRef manualAdvice As Boolean) As ForwardAttempt
        Dim hwnd As IntPtr = FindWindowW(Nothing, MessageWindowTitle)
        ' The instance exists (we do not hold the mutex) but may not have created its message
        ' window yet: that is worth another try inside the deadline.
        If hwnd = IntPtr.Zero Then Return ForwardAttempt.NotAcknowledged

        Dim payload As String = Encoding.UTF8.GetString(bytes)
        Dim receiverVersion As Version = VersionForWindow(hwnd)
        Dim forwarded As String = CompatiblePayload(payload, receiverVersion)
        manualAdvice = String.Equals(forwarded, ShowWindowCommand, StringComparison.Ordinal) AndAlso
                       CompanionCommand.Parse(payload).Kind = CompanionCommandKind.ShareFolder
        bytes = Encoding.UTF8.GetBytes(forwarded)

        Dim unmanaged As IntPtr = Marshal.AllocHGlobal(bytes.Length)
        Try
            Marshal.Copy(bytes, 0, unmanaged, bytes.Length)
            Dim cds As New COPYDATASTRUCT With {
                .dwData = CopyDataTagPointer,
                .cbData = bytes.Length,
                .lpData = unmanaged
            }
            Dim result As IntPtr = IntPtr.Zero
            Dim sent As Boolean = SendMessageTimeoutW(hwnd, WM_COPYDATA, IntPtr.Zero, cds,
                                                        SMTO_ABORTIFHUNG, CUInt(sendTimeoutMs), result) <> IntPtr.Zero
            ' Delivered only when the send succeeded AND the window answered Handled_Result.
            Return If(sent AndAlso result = New IntPtr(Handled_Result), ForwardAttempt.Acknowledged, ForwardAttempt.NotAcknowledged)
        Finally
            Marshal.FreeHGlobal(unmanaged)
        End Try
    End Function

    Friend Function CompatiblePayload(payload As String, receiverVersion As Version) As String
        Dim command As CompanionCommand = CompanionCommand.Parse(payload)
        If command.Kind = CompanionCommandKind.ShareFolder Then
            If ShareActivationPolicy.PlanFor(command.Folder, receiverVersion) <> ActivationPlan.SendFolder Then Return ShowWindowCommand
            If command.FromViewer AndAlso Not ShareActivationPolicy.IsViewerShareCapable(receiverVersion) Then Return command.Folder
        End If
        If command.Kind = CompanionCommandKind.PlainStart AndAlso Not ShareActivationPolicy.IsConsentCapable(receiverVersion) Then Return ShowWindowCommand
        ' Spec 215: the add-resource intent never reaches a receiver that is not known to understand it - the plain
        ' wake is what an older Share Manager gets, and it opens its window as it always did.
        If command.Kind = CompanionCommandKind.AddResource AndAlso Not ShareActivationPolicy.IsAddResourceCapable(receiverVersion) Then Return ShowWindowCommand
        ' Ticket 222: the schedule intent likewise never reaches a receiver that is not known to understand it.
        If command.Kind = CompanionCommandKind.Schedule AndAlso Not ShareActivationPolicy.IsScheduleCapable(receiverVersion) Then Return ShowWindowCommand
        ' FMSWIN-0518: downgrade scheduled-backup prefill to plain schedule (or plain wake) on older receivers.
        If command.Kind = CompanionCommandKind.ScheduleBackup AndAlso Not ShareActivationPolicy.IsScheduleBackupCapable(receiverVersion) Then
            Return If(ShareActivationPolicy.IsScheduleCapable(receiverVersion),
                      CompanionCommand.ScheduleCommandPrefix & command.TargetPath,
                      ShowWindowCommand)
        End If
        ' Spec 230: the clipboard intents likewise - an older receiver would refuse the unknown payload, so it gets the plain wake.
        If (command.Kind = CompanionCommandKind.ClipboardSend OrElse command.Kind = CompanionCommandKind.ClipboardGet) AndAlso
           Not ShareActivationPolicy.IsClipboardCapable(receiverVersion) Then Return ShowWindowCommand
        ' FMSWIN-0521: the exchange-server window intent never reaches a receiver not known to understand it.
        If command.Kind = CompanionCommandKind.ExchangeServer AndAlso Not ShareActivationPolicy.IsExchangeWindowCapable(receiverVersion) Then Return ShowWindowCommand
        Return payload
    End Function

    Private Function VersionForWindow(hwnd As IntPtr) As Version
        Try
            Dim pid As UInteger
            GetWindowThreadProcessId(hwnd, pid)
            If pid = 0 Then Return Nothing
            Using process As Process = Process.GetProcessById(CInt(pid))
                Dim info As FileVersionInfo = FileVersionInfo.GetVersionInfo(process.MainModule.FileName)
                Return ShareActivationPolicy.VersionOf(info.FileMajorPart, info.FileMinorPart, info.FileBuildPart, info.FilePrivatePart)
            End Using
        Catch
            Return Nothing ' Unknown is wake-only, never permission to publish a folder.
        End Try
    End Function

    <DllImport("user32.dll")>
    Private Function GetWindowThreadProcessId(hwnd As IntPtr, ByRef pid As UInteger) As UInteger
    End Function

    ''' <summary>The running Share Manager could not be reached. Said once, plainly, instead of a
    ''' second manager appearing or nothing happening at all.</summary>
    Private Sub ReportForwardFailure()
        Try
            CompanionGlobals.LoadLanguage()
            EnsureUiInitialized()
            ManagerBox.Show(Localization.T("Share Manager уже запущен, но не ответил на запрос. Подождите немного и повторите; второй экземпляр не запускается."),
                            ProductNames.ShareManager, MessageBoxButtons.OK, MessageBoxIcon.Information)
        Catch ex As Exception
            AppFileLogger.LogException("Share Manager: reporting an unreachable instance", ex)
        End Try
    End Sub
    Friend Const WM_COPYDATA As Integer = &H4A
    Private Const SMTO_ABORTIFHUNG As UInteger = &H2

    <StructLayout(LayoutKind.Sequential)>
    Friend Structure COPYDATASTRUCT
        Public dwData As IntPtr
        Public cbData As Integer
        Public lpData As IntPtr
    End Structure

    <DllImport("user32.dll", EntryPoint:="FindWindowW", ExactSpelling:=True, CharSet:=CharSet.Unicode, SetLastError:=True)>
    Private Function FindWindowW(lpClassName As String, lpWindowName As String) As IntPtr
    End Function

    <DllImport("user32.dll", EntryPoint:="SendMessageTimeoutW", ExactSpelling:=True, CharSet:=CharSet.Unicode, SetLastError:=True)>
    Private Function SendMessageTimeoutW(hWnd As IntPtr, Msg As Integer, wParam As IntPtr,
                                         ByRef lParam As COPYDATASTRUCT, fuFlags As UInteger,
                                         uTimeout As UInteger, ByRef lpdwResult As IntPtr) As IntPtr
    End Function

End Module
