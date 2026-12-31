#If Not NETFRAMEWORK Then
Option Strict On
Option Explicit On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Globalization
Imports System.IO
Imports System.Runtime.InteropServices
Imports System.Security.Principal
Imports System.Text
Imports System.Threading
Imports System.Threading.Tasks
Imports System.Xml
Imports Microsoft.Win32
Imports Sza.AppCommandsKit

' Whole-file modern-only (#If Not NETFRAMEWORK): the net48 fallback ships no command line and compiles no device
' verbs, so the net48 LocalizationParityTests scan skips this file like every whole-file modern-only source.
'
' FMSWIN-0625 Phase 2 (REMOTE-CONTROL 0.11 rule 19): the OS-level `device *` verbs of the Windows platform - one verb one
' platform API, no shell, no script, no path to an executable, no elevation (rule 6). One shared file linked into the
' viewer (by the modern glob) and the Share Manager (by its <Compile Include> row); each program binds its own notice
' surface (`device notify`, `device ring`) through <see cref="IDeviceVerbSurface"/> and its power guard (rule 22).
'
' The 17 verbs the Windows platform runs - `flashlight` and `dnd-set` are omitted (rule 20); 0.12 adds `device screenshot`
' (rule 26) and `device exec` (rule 27, FMSWIN-0630) - the one verb that runs the controller's text, in cmd.exe as this
' program's own user, never elevated. Both command tables carry the same rows
' (<see cref="AddTo"/>), so a controller offers the same words for this target whatever program answers.
'
' The verbs are real local CLI verbs: what the manifest lists, the program runs. A remote request reaches the same
' <see cref="RunAsync"/> through the program's runner; a power verb opens the cancellable countdown of rule 22 first
' (REMOTE-CONTROL 0.11 rules 21 and 22; the notice and the pending state are src\RemoteControl\RemoteControlPower.vb
' and src\ExternalControl\RemotePowerNotice.vb).

Namespace AppCommands

    ''' <summary>The program-owned surfaces the device verbs need: the local notice of <c>device notify</c> (never the
    ''' Windows Action Center - the assumption of FMSWIN-0625) and the find-my-device chime of <c>device ring</c>.</summary>
    Friend Interface IDeviceVerbSurface

        ''' <summary>Shows the program's own news notice with the given title and text; <paramref name="sound"/> adds the
        ''' notice sound. Fire and forget: the verb answers done once the notice is handed over.</summary>
        Sub Notify(title As String, text As String, sound As Boolean)

        ''' <summary>Plays the audible chime for <paramref name="seconds"/> (5 to 60), or stops a running chime when
        ''' <paramref name="stopIt"/> is True. Fire and forget.</summary>
        Sub Ring(seconds As Integer, stopIt As Boolean)

    End Interface

    ''' <summary>A transient comeback guard armed right before a non-forced OS restart or shutdown. Calling
    ''' <see cref="Cancel"/> disarms it when this process stays alive; disposing without cancelling leaves the guard
    ''' armed so the host comes back if Windows closed it and later aborted the shutdown.</summary>
    Friend Interface IShutdownRecoveryHandle
        Inherits IDisposable

        ''' <summary>Disarms the recovery guard because the host survived and answered the request.</summary>
        Sub Cancel()

    End Interface

    ''' <summary>What a program binds at startup so the device verbs can reach its UI: the notice surface, the power
    ''' guard of rule 22, the post to its UI thread and the visible name the power title names as the asker of a local
    ''' command line. Set by the viewer and the Share Manager; a test can set its own.</summary>
    Friend NotInheritable Class DeviceVerbHost

        ''' <summary>The visible name of the program (a ProductNames constant): the asker of the power title when the
        ''' command line is local and no controller asks.</summary>
        Public ReadOnly Program As String

        ''' <summary>Runs an action on the program's UI thread (posted; the caller does not wait).</summary>
        Public ReadOnly Post As Action(Of Action)

        ''' <summary>The program's notice surface; Nothing answers <c>device notify</c> and <c>device ring</c> failed.</summary>
        Public ReadOnly Surface As IDeviceVerbSurface

        ''' <summary>The countdown guard of REMOTE-CONTROL rule 22; Nothing answers a power verb failed (fail closed).</summary>
        Public ReadOnly PowerGuard As IRemoteControlPowerGuard

        ''' <summary>Rule 26 (0.12, FMSWIN-0630): where `device screenshot` saves its PNG - the received-files folder of the
        ''' exchange file feature, read at the moment the verb runs (the person's setting, the Downloads folder by default).
        ''' Nothing answers the verb failed (fail closed: no folder, no capture).</summary>
        Public ReadOnly FilesFolder As Func(Of String)

        ''' <summary>Optional recovery guard started right before a non-forced restart or shutdown so the Share Manager
        ''' returns if it was closed during a shutdown that Windows later aborted (FMSWIN-0758).</summary>
        Public ReadOnly StartShutdownGuard As Func(Of IShutdownRecoveryHandle)

        ''' <summary>Whether this program starts on sign-in for the current Windows user (Share Manager autostart active;
        ''' False for Viewer, which has no logon autostart).</summary>
        Public ReadOnly WillStartOnSignIn As Func(Of Boolean)

        ''' <summary>Registers this program with Windows Restart Manager (<c>RegisterApplicationRestart</c>) before an ARSO
        ''' restart when autostart is active, so it relaunches even if <c>HKCU\...\Run</c> is delayed (FMSWIN-0759).</summary>
        Public ReadOnly RegisterRestartForArso As Action

        Public Sub New(program As String, post As Action(Of Action), surface As IDeviceVerbSurface, powerGuard As IRemoteControlPowerGuard,
                       Optional filesFolder As Func(Of String) = Nothing,
                       Optional startShutdownGuard As Func(Of IShutdownRecoveryHandle) = Nothing,
                       Optional willStartOnSignIn As Func(Of Boolean) = Nothing,
                       Optional registerRestartForArso As Action = Nothing)
            Me.Program = If(program, String.Empty)
            Me.Post = post
            Me.Surface = surface
            Me.PowerGuard = powerGuard
            Me.FilesFolder = filesFolder
            Me.StartShutdownGuard = startShutdownGuard
            Me.WillStartOnSignIn = willStartOnSignIn
            Me.RegisterRestartForArso = registerRestartForArso
        End Sub

        Public Overrides Function ToString() As String
            Return NameOf(DeviceVerbHost)
        End Function

    End Class

    ''' <summary>The one registered host of this process, read at the moment a device verb runs (the pattern of
    ''' RemoteCommandHosts: the order of registration and of the first request does not matter).</summary>
    Friend NotInheritable Class DeviceVerbHosts

        Private Sub New()
        End Sub

        Private Shared ReadOnly Gate As New Object()
        Private Shared _current As DeviceVerbHost

        Friend Shared Function Current() As DeviceVerbHost
            SyncLock Gate
                Return _current
            End SyncLock
        End Function

        Friend Shared Sub Register(host As DeviceVerbHost)
            SyncLock Gate
                _current = host
            End SyncLock
        End Sub

        ''' <summary>Disarms the registration only when it is still <paramref name="host"/>.</summary>
        Friend Shared Sub Unregister(host As DeviceVerbHost)
            SyncLock Gate
                If Object.ReferenceEquals(_current, host) Then _current = Nothing
            End SyncLock
        End Sub

    End Class

    ''' <summary>Pure non-secret Windows session and policy snapshot for assessing whether <c>device restart</c> returns
    ''' by itself or only after manual sign-in (FMSWIN-0759).</summary>
    Friend NotInheritable Class RestartReturnFacts
        Public Property WindowsBuild As Integer
        Public Property IsRemoteSession As Boolean
        Public Property CurrentSessionId As UInteger
        Public Property ActiveConsoleSessionId As UInteger
        Public Property CurrentUserSid As String
        Public Property LastLoggedOnUserSid As String
        Public Property CurrentUserName As String
        Public Property CurrentUserDomainName As String
        Public Property MachineName As String
        Public Property IsDomainOrEntraManaged As Boolean
        Public Property AutoAdminLogon As String
        Public Property DefaultUserName As String
        Public Property DefaultDomainName As String
        Public Property AutoLogonCount As Integer?
        Public Property LegalNoticeCaption As String
        Public Property LegalNoticeText As String
        Public Property ForceSmartCard As Integer?
        Public Property DisableAutomaticRestartSignOn As Integer?
        Public Property AutomaticRestartSignOnConfig As Integer?
        Public Property UserArsoOptOut As Integer?
        Public Property LegacyArsoUserConsent As Integer?
        Public Property WillStartOnSignIn As Boolean
    End Class

    ''' <summary>Pure verdict of <see cref="DeviceVerbs.EvaluateRestartReturn"/>.</summary>
    Friend NotInheritable Class RestartReturnAssessment
        Public ReadOnly Property AutoAdminLogonEligible As Boolean
        Public ReadOnly Property ArsoEligible As Boolean
        Public ReadOnly Property WillStartOnSignIn As Boolean
        Public ReadOnly Property UseArso As Boolean
        Public ReadOnly Property ReturnsByItself As Boolean
        Public ReadOnly Property Token As String

        Public Sub New(autoAdminLogonEligible As Boolean, arsoEligible As Boolean, willStartOnSignIn As Boolean,
                       useArso As Boolean, returnsByItself As Boolean, token As String)
            Me.AutoAdminLogonEligible = autoAdminLogonEligible
            Me.ArsoEligible = arsoEligible
            Me.WillStartOnSignIn = willStartOnSignIn
            Me.UseArso = useArso
            Me.ReturnsByItself = returnsByItself
            Me.Token = token
        End Sub
    End Class

    Friend Module DeviceVerbs

        ''' <summary>The verb set and the `device-power` membership live in the rows file (DeviceVerbRows.vb), shared
        ''' with the command tables and the docs generator; this module runs the verbs.</summary>

        ''' <summary>The action in the product's words for the power title of the countdown (WINDOW.md section 5b:
        ''' <c>{deviceName} asks to {action}</c>).</summary>
        Friend Function ActionWord(verb As String) As String
            Select Case verb
                Case "device lock" : Return Localization.T("заблокировать компьютер")
                Case "device screen-off" : Return Localization.T("выключить экран")
                Case "device sleep" : Return Localization.T("перевести в спящий режим")
                Case "device hibernate" : Return Localization.T("перевести в режим гибернации")
                Case "device restart" : Return Localization.T("перезагрузить компьютер")
                Case "device shutdown" : Return Localization.T("выключить компьютер")
                Case Else : Return verb
            End Select
        End Function

        ''' <summary>The verb in the product's words, for the confirmation of rule 10 (RemoteConsentPrompt.VerbWords).</summary>
        Friend Function VerbWord(verb As String) As String
            Select Case verb
                Case "device status" : Return Localization.T("состояние устройства")
                Case "device volume-get" : Return Localization.T("уровень громкости устройства")
                Case "device volume-set" : Return Localization.T("настроить громкость устройства")
                Case "device media-control" : Return Localization.T("управлять воспроизведением")
                Case "device lock" : Return Localization.T("заблокировать компьютер")
                Case "device screen-off" : Return Localization.T("выключить экран")
                Case "device keep-awake" : Return Localization.T("не давать устройству спать")
                Case "device brightness-set" : Return Localization.T("настроить яркость экрана")
                Case "device notify" : Return Localization.T("показать уведомление")
                Case "device ring" : Return Localization.T("найти устройство звуком")
                Case "device screenshot" : Return Localization.T("сделать снимок экрана устройства")
                Case "device sleep" : Return Localization.T("перевести в спящий режим")
                Case "device hibernate" : Return Localization.T("перевести в режим гибернации")
                Case "device power-cancel" : Return Localization.T("отменить действие питания")
                Case "device restart" : Return Localization.T("перезагрузить компьютер")
                Case "device shutdown" : Return Localization.T("выключить компьютер")
                Case "device exec" : Return Localization.T("выполнить команду терминала на этом устройстве")
                Case Else : Return verb
            End Select
        End Function

        ' -----------------------------------------------------------------------------------------
        ' Running one verb (the same code for the local command line and a remote request)
        ' -----------------------------------------------------------------------------------------

        ''' <summary>Runs one parsed device verb. Pure argument checks first, then the OS action. A power verb opens
        ''' the cancellable countdown of rule 22 before its action; a cancel answers <c>power-cancelled</c> and nothing
        ''' ran. The controller's name (<paramref name="asker"/>) is the asker of the power title; the local command
        ''' line passes the program's own name. The answer carries <paramref name="requestId"/>: the program that waits for a
        ''' local answer takes only the one with its own id. A request of another device brings
        ''' <paramref name="stillPermitted"/>, asked once more when the countdown is over: the person may have taken the
        ''' permission back while it stood (rule 12). Whoever sends the answer calls <see cref="AfterAnswer"/> next.</summary>
        Friend Async Function RunAsync(parsed As AppParsedCommand, requestId As String, asker As String, ct As CancellationToken,
                                       Optional stillPermitted As Func(Of Boolean) = Nothing) As Task(Of AppCommandResponse)
            If parsed Is Nothing OrElse parsed.Command Is Nothing Then
                Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.UnknownVerb, AppCommandsText.ForReason(AppCommandReason.UnknownVerb))
            End If
            ct.ThrowIfCancellationRequested()
            Dim host As DeviceVerbHost = DeviceVerbHosts.Current()
            Dim request As New AppCommandRequest With {.Command = parsed.Command.Name, .RequestId = requestId, .WorkingDir = String.Empty}
            Dim name As String = parsed.Command.Name

            If DeviceVerbRows.IsPowerVerb(name) Then
                Dim delay As Integer
                If Not TryReadDelay(parsed, delay) Then Return BadValue(request, "delay-seconds")
                Dim guard As IRemoteControlPowerGuard = If(host Is Nothing, Nothing, host.PowerGuard)
                If guard Is Nothing Then
                    ' fail closed: no bound guard means no way to stop the action, so it does not run
                    Return FailedOs(request)
                End If
                Dim askerName As String = If(String.IsNullOrEmpty(asker), If(host Is Nothing, String.Empty, host.Program), asker)
                If Not Await guard.WaitAsync(name, ActionWord(name), askerName, delay, ct).ConfigureAwait(False) Then
                    Return AppCommandsProtocol.ReasonResponse(request.RequestId, AppCommandsProtocol.PowerCancelledReason, Localization.T("Отменено на этом устройстве."))
                End If
                If stillPermitted IsNot Nothing AndAlso Not stillPermitted.Invoke() Then
                    Return AppCommandsProtocol.ReasonResponse(request.RequestId, AppCommandReason.SwitchOff, AppCommandsText.ForReason(AppCommandReason.SwitchOff))
                End If
            End If

            Select Case name
                Case "device status"
                    Return RunStatus(request)
                Case "device volume-get"
                    Return RunVolumeGet(request)
                Case "device volume-set"
                    Return RunVolumeSet(request, parsed)
                Case "device media-control"
                    Return RunMediaControl(request, parsed)
                Case "device lock"
                    Return RunLock(request)
                Case "device screen-off"
                    Return RunScreenOff(request)
                Case "device keep-awake"
                    Return RunKeepAwake(request, parsed)
                Case "device brightness-set"
                    Return RunBrightness(request, parsed)
                Case "device notify"
                    Return RunNotify(request, parsed, host)
                Case "device ring"
                    Return RunRing(request, parsed, host)
                Case "device screenshot"
                    Return RunScreenshot(request, host)
                Case "device sleep", "device hibernate"
                    Return RunSuspend(request, String.Equals(name, "device hibernate", StringComparison.Ordinal))
                Case "device power-cancel"
                    Return RunPowerCancel(request)
                Case "device restart"
                    Return Await RunShutdownAsync(request, restart:=True, host:=host).ConfigureAwait(False)
                Case "device shutdown"
                    Return Await RunShutdownAsync(request, restart:=False, host:=host).ConfigureAwait(False)
                Case "device exec"
                    Return Await RunExecAsync(request, parsed, ct).ConfigureAwait(False)
                Case Else
                    Return AppCommandsProtocol.ReasonResponse(request.RequestId, AppCommandReason.UnknownVerb, AppCommandsText.ForReason(AppCommandReason.UnknownVerb))
            End Select
        End Function

        Private Function BadValue(request As AppCommandRequest, optionName As String) As AppCommandResponse
            Return AppCommandsProtocol.ReasonResponse(request.RequestId, AppCommandReason.BadArgument, Localization.TF("Недопустимое значение параметра «{0}».", optionName))
        End Function

        Private Function FailedOs(request As AppCommandRequest) As AppCommandResponse
            Return AppCommandsProtocol.ReasonResponse(request.RequestId, AppCommandReason.[Error], Localization.T("Команда не выполнена."))
        End Function

        ''' <summary>Reads --delay-seconds: a whole number 0 to 600 (REMOTE-CONTROL rule 22).</summary>
        Private Function TryReadDelay(parsed As AppParsedCommand, ByRef delaySeconds As Integer) As Boolean
            delaySeconds = 0
            Dim value As String = parsed.Value("delay-seconds")
            If String.IsNullOrEmpty(value) Then Return True
            Return RemotePowerCountdown.TryReadDelaySeconds(value, delaySeconds)
        End Function

        ' ---- the verbs -------------------------------------------------------------------------

        Private Function RunStatus(request As AppCommandRequest) As AppCommandResponse
            Dim data As AppJsonValue = AppCommandsProtocol.JsonObj()
            Dim power As System.Windows.Forms.PowerStatus = System.Windows.Forms.SystemInformation.PowerStatus
            data.Add("onBattery", AppJsonValue.Flag(power.PowerLineStatus = System.Windows.Forms.PowerLineStatus.Offline))
            Dim percent As Integer = -1
            If power.BatteryChargeStatus <> System.Windows.Forms.BatteryChargeStatus.NoSystemBattery Then
                percent = CInt(Math.Round(power.BatteryLifePercent * 100.0))
            End If
            data.Add("batteryPercent", AppJsonValue.Number(CLng(percent)))
            data.Add("charging", AppJsonValue.Flag((power.BatteryChargeStatus And System.Windows.Forms.BatteryChargeStatus.Charging) = System.Windows.Forms.BatteryChargeStatus.Charging))
            data.Add("uptimeSeconds", AppJsonValue.Number(CLng(CInt(Environment.TickCount64 \ 1000L))))
            data.Add("idleSeconds", AppJsonValue.Number(CLng(CInt(LastInputIdleMs() \ 1000L))))
            data.Add("screenOn", AppJsonValue.Flag(ScreenOn()))
            data.Add("locked", AppJsonValue.Flag(DesktopLocked()))
            Dim level As Integer = -1
            Dim muted As Boolean = False
            If Not TryReadVolume(level, muted) Then level = -1
            data.Add("volumePercent", AppJsonValue.Number(CLng(level)))
            data.Add("muted", AppJsonValue.Flag(muted))
            data.Add("keepAwake", AppJsonValue.Flag(KeepAwakeOn))
            Return AppCommandsProtocol.DoneResponse(request.RequestId, Localization.T("Команда выполнена."), data)
        End Function

        Private Function RunVolumeGet(request As AppCommandRequest) As AppCommandResponse
            Dim level As Integer = -1
            Dim muted As Boolean = False
            If Not TryReadVolume(level, muted) Then Return FailedOs(request)
            Return VolumeAnswer(request, level, muted)
        End Function

        Private Function VolumeAnswer(request As AppCommandRequest, level As Integer, muted As Boolean) As AppCommandResponse
            Dim data As AppJsonValue = AppCommandsProtocol.JsonObj()
            data.Add("level", AppJsonValue.Number(CLng(level)))
            data.Add("muted", AppJsonValue.Flag(muted))
            Return AppCommandsProtocol.DoneResponse(request.RequestId, Localization.T("Команда выполнена."), data)
        End Function

        Private Function RunVolumeSet(request As AppCommandRequest, parsed As AppParsedCommand) As AppCommandResponse
            ' The values are read before the audio device is opened: a wrong value is a bad argument on a PC with no sound too.
            Dim level As Integer = -1
            Dim delta As Integer = 0
            If parsed.Has("level") Then
                If Not TryReadPercent(parsed.Value("level"), level) Then Return BadValue(request, "level")
            ElseIf parsed.Has("delta") Then
                If Not TryReadDelta(parsed.Value("delta"), delta) Then Return BadValue(request, "delta")
            End If
            Dim endpoint As IAudioEndpointVolume = Nothing
            If Not TryOpenMasterVolume(endpoint) Then Return FailedOs(request)
            Try
                If parsed.Has("mute") Then
                    If endpoint.SetMute(parsed.Flag("mute"), IntPtr.Zero) < 0 Then Return FailedOs(request)
                End If
                If parsed.Has("delta") AndAlso level < 0 Then
                    Dim current As Single
                    If endpoint.GetMasterVolumeLevelScalar(current) < 0 Then Return FailedOs(request)
                    level = Math.Max(0, Math.Min(100, CInt(Math.Round(current * 100.0F)) + delta))
                End If
                If level >= 0 AndAlso endpoint.SetMasterVolumeLevelScalar(level / 100.0F, IntPtr.Zero) < 0 Then Return FailedOs(request)
                Dim levelNow As Integer = -1
                Dim mutedNow As Boolean = False
                If Not TryReadVolume(endpoint, levelNow, mutedNow) Then Return FailedOs(request)
                Return VolumeAnswer(request, levelNow, mutedNow)
            Finally
                Marshal.ReleaseComObject(endpoint)
            End Try
        End Function

        Private Function RunMediaControl(request As AppCommandRequest, parsed As AppParsedCommand) As AppCommandResponse
            Dim action As String = parsed.Value("action")
            Dim key As Byte
            Select Case If(action, String.Empty)
                Case "play-pause" : key = VK_MEDIA_PLAY_PAUSE
                Case "next" : key = VK_MEDIA_NEXT_TRACK
                Case "previous" : key = VK_MEDIA_PREV_TRACK
                Case "stop" : key = VK_MEDIA_STOP
                Case Else : Return BadValue(request, "action")
            End Select
            keybd_event(key, 0, 0, IntPtr.Zero)
            keybd_event(key, 0, KEYEVENTF_KEYUP, IntPtr.Zero)
            Return AppCommandsProtocol.DoneResponse(request.RequestId, Localization.T("Команда выполнена."))
        End Function

        Private Function RunLock(request As AppCommandRequest) As AppCommandResponse
            If Not LockWorkStation() Then Return FailedOs(request)
            Return AppCommandsProtocol.DoneResponse(request.RequestId, Localization.T("Команда выполнена."))
        End Function

        Private Function RunScreenOff(request As AppCommandRequest) As AppCommandResponse
            SendMessageTimeout(HWND_BROADCAST, WM_SYSCOMMAND, CType(SC_MONITORPOWER, IntPtr), CType(2, IntPtr),
                               SMTO_ABORTIFHUNG, 2000UI, Nothing)
            _screenOffByUs = True
            Return AppCommandsProtocol.DoneResponse(request.RequestId, Localization.T("Команда выполнена."))
        End Function

        Private Function RunKeepAwake(request As AppCommandRequest, parsed As AppParsedCommand) As AppCommandResponse
            Dim enabled As Boolean = parsed.Flag("enabled")
            Dim minutes As Integer = 0
            Dim minutesText As String = parsed.Value("minutes")
            If Not String.IsNullOrEmpty(minutesText) AndAlso
               (Not enabled OrElse
                Not Integer.TryParse(minutesText, NumberStyles.Integer, CultureInfo.InvariantCulture, minutes) OrElse
                minutes < 1 OrElse minutes > 1440) Then
                Return BadValue(request, "minutes")
            End If
            SetKeepAwake(enabled, minutes * 60000)
            Dim data As AppJsonValue = AppCommandsProtocol.JsonObj()
            data.Add("keepAwake", AppJsonValue.Flag(KeepAwakeOn))
            Return AppCommandsProtocol.DoneResponse(request.RequestId, Localization.T("Команда выполнена."), data)
        End Function

        Private Function RunBrightness(request As AppCommandRequest, parsed As AppParsedCommand) As AppCommandResponse
            Dim level As Integer
            If Not TryReadPercent(parsed.Value("level"), level) Then Return BadValue(request, "level")
            If Not SetBrightnessOverDdc(level) Then Return FailedOs(request)
            Return AppCommandsProtocol.DoneResponse(request.RequestId, Localization.T("Команда выполнена."))
        End Function

        Private Function RunNotify(request As AppCommandRequest, parsed As AppParsedCommand, host As DeviceVerbHost) As AppCommandResponse
            If host Is Nothing OrElse host.Surface Is Nothing Then Return FailedOs(request)
            Dim title As String = TruncateTo(parsed.Value("title"), 200)
            If String.IsNullOrEmpty(title) Then Return BadValue(request, "title")
            Dim text As String = TruncateTo(parsed.Value("text"), 500)
            Dim sound As Boolean = parsed.Flag("sound")
            Dim poster As Action(Of Action) = If(host.Post, DirectCast(Sub(action) action(), Action(Of Action)))
            poster.Invoke(Sub() host.Surface.Notify(title, text, sound))
            Return AppCommandsProtocol.DoneResponse(request.RequestId, Localization.T("Команда выполнена."))
        End Function

        Private Function RunRing(request As AppCommandRequest, parsed As AppParsedCommand, host As DeviceVerbHost) As AppCommandResponse
            If host Is Nothing OrElse host.Surface Is Nothing Then Return FailedOs(request)
            If parsed.Flag("stop") Then
                host.Surface.Ring(0, True)
                Return AppCommandsProtocol.DoneResponse(request.RequestId, Localization.T("Команда выполнена."))
            End If
            Dim seconds As Integer = 5
            Dim secondsText As String = parsed.Value("seconds")
            If Not String.IsNullOrEmpty(secondsText) AndAlso
               (Not Integer.TryParse(secondsText, NumberStyles.Integer, CultureInfo.InvariantCulture, seconds) OrElse
                seconds < 5 OrElse seconds > 60) Then
                Return BadValue(request, "seconds")
            End If
            host.Surface.Ring(seconds, False)
            Return AppCommandsProtocol.DoneResponse(request.RequestId, Localization.T("Команда выполнена."))
        End Function

        ''' <summary>Rule 22: whether this computer can do it and this program may ask is settled first; then the answer says
        ''' accepted, and the device goes to sleep only after the answer has left (<see cref="AfterAnswer"/>) - nothing can be
        ''' sent from a sleeping computer.</summary>
        Private Function RunSuspend(request As AppCommandRequest, hibernate As Boolean) As AppCommandResponse
            If Not If(hibernate, IsPwrHibernateAllowed(), IsPwrSuspendAllowed()) OrElse Not EnableShutdownPrivilege() Then Return FailedOs(request)
            Interlocked.Exchange(_suspendOwed, If(hibernate, SuspendHibernate, SuspendSleep))
            Return AcceptedByOs(request)
        End Function

        Private Const SuspendSleep As Integer = 1
        Private Const SuspendHibernate As Integer = 2
        Private _suspendOwed As Integer

        ''' <summary>How long the answer has to leave this computer once the program handed it over.</summary>
        Private Const AnswerLeavesMs As Integer = 500

        ''' <summary>The part of a verb that begins once its answer has been sent or written. Called after every device verb; it
        ''' does something only for a sleep or a hibernation that was answered accepted.</summary>
        Friend Sub AfterAnswer()
            Dim owed As Integer = Interlocked.Exchange(_suspendOwed, 0)
            If owed = 0 Then Return
            Dim state As System.Windows.Forms.PowerState = If(owed = SuspendHibernate, System.Windows.Forms.PowerState.Hibernate, System.Windows.Forms.PowerState.Suspend)
            Task.Run(
                Async Function()
                    Await Task.Delay(AnswerLeavesMs).ConfigureAwait(False)
                    If Not System.Windows.Forms.Application.SetSuspendState(state, False, False) Then
                        AppFileLogger.WriteLine("Device verb: Windows did not suspend (" & state.ToString() & ")")
                    End If
                End Function)
        End Sub

        ''' <summary>Windows took the request; that it happened can no longer be reported (APP-COMMANDS rule 8).</summary>
        Private Function AcceptedByOs(request As AppCommandRequest) As AppCommandResponse
            Return New AppCommandResponse With {.RequestId = request.RequestId, .Status = AppCommandStatus.Accepted, .ExitCode = AppExitCode.Done,
                                                .Message = Localization.T("Команда выполнена.")}
        End Function

        ''' <summary>Rule 22: answers done with data {cancelled: true..false} - false when no countdown stood.</summary>
        Private Function RunPowerCancel(request As AppCommandRequest) As AppCommandResponse
            Dim cancelled As Boolean = RemotePowerPending.Cancel()
            Dim data As AppJsonValue = AppCommandsProtocol.JsonObj()
            data.Add("cancelled", AppJsonValue.Flag(cancelled))
            Return AppCommandsProtocol.DoneResponse(request.RequestId, Localization.T("Команда выполнена."), data)
        End Function

        ''' <summary>Shutdown priority in the last application range (0x100..0x1FF): Windows closes ordinary
        ''' programs (default 0x280) first, so a program that vetoes shutdown does so while this process is still alive
        ''' to report <c>failed</c> (REMOTE-CONTROL rule 22, FMSWIN-0758). Session helpers use a lower level (0x140)
        ''' and the transient recovery guard uses 0x100.</summary>
        Friend Const LateShutdownLevel As UInteger = &H180UI
        Friend Const MinAppShutdownLevel As UInteger = &H100UI
        Friend Const MaxAppShutdownLevel As UInteger = &H1FFUI

        Friend Const ArsoMinWindowsBuild As Integer = 17763
        Friend Const NoConsoleSessionId As UInteger = &HFFFFFFFFUI
        Friend Const SHUTDOWN_RESTART As UInteger = &H4UI
        Friend Const SHUTDOWN_RESTARTAPPS As UInteger = &H80UI
        Friend Const SHUTDOWN_ARSO As UInteger = &H2000UI
        ''' <summary>Strictly non-forced ARSO restart flags for <c>InitiateShutdownW</c> (canon invariant 9: neither
        ''' <c>0x1</c> nor <c>0x2</c> force bit is ever included).</summary>
        Friend Const ArsoRestartFlags As UInteger = SHUTDOWN_RESTART Or SHUTDOWN_RESTARTAPPS Or SHUTDOWN_ARSO
        Friend Const RESTART_NO_CRASH As UInteger = &H1UI
        Friend Const RESTART_NO_HANG As UInteger = &H2UI
        Friend Const ArsoAppRestartFlags As UInteger = RESTART_NO_CRASH Or RESTART_NO_HANG

        Friend Function EvaluateRestartReturn(facts As RestartReturnFacts) As RestartReturnAssessment
            If facts Is Nothing Then
                Return New RestartReturnAssessment(False, False, False, False, False, DeviceRestartReturn.AfterSignIn)
            End If
            Dim hasLogonBlocker As Boolean =
                Not String.IsNullOrWhiteSpace(facts.LegalNoticeCaption) OrElse
                Not String.IsNullOrWhiteSpace(facts.LegalNoticeText) OrElse
                facts.ForceSmartCard.GetValueOrDefault(0) = 1

            Dim autoAdmin As Boolean = False
            If Not hasLogonBlocker AndAlso
               String.Equals(If(facts.AutoAdminLogon, String.Empty).Trim(), "1", StringComparison.Ordinal) AndAlso
               Not String.IsNullOrWhiteSpace(facts.DefaultUserName) AndAlso
               Not String.IsNullOrWhiteSpace(facts.CurrentUserName) AndAlso
               String.Equals(facts.DefaultUserName.Trim(), facts.CurrentUserName.Trim(), StringComparison.OrdinalIgnoreCase) AndAlso
               (Not facts.AutoLogonCount.HasValue OrElse facts.AutoLogonCount.Value > 0) Then
                Dim defaultDomain As String = If(facts.DefaultDomainName, String.Empty).Trim()
                autoAdmin = defaultDomain.Length = 0 OrElse
                            String.Equals(defaultDomain, ".", StringComparison.Ordinal) OrElse
                            (Not String.IsNullOrWhiteSpace(facts.CurrentUserDomainName) AndAlso
                             String.Equals(defaultDomain, facts.CurrentUserDomainName.Trim(), StringComparison.OrdinalIgnoreCase)) OrElse
                            (Not String.IsNullOrWhiteSpace(facts.MachineName) AndAlso
                             String.Equals(defaultDomain, facts.MachineName.Trim(), StringComparison.OrdinalIgnoreCase))
            End If

            Dim currentSid As String = If(facts.CurrentUserSid, String.Empty).Trim()
            Dim lastSid As String = If(facts.LastLoggedOnUserSid, String.Empty).Trim()
            Dim sidMatches As Boolean = lastSid.Length = 0 OrElse
                                        (currentSid.Length > 0 AndAlso String.Equals(lastSid, currentSid, StringComparison.OrdinalIgnoreCase))
            Dim managedAllowed As Boolean = If(facts.IsDomainOrEntraManaged,
                                               facts.AutomaticRestartSignOnConfig.GetValueOrDefault(0) = 2,
                                               facts.AutomaticRestartSignOnConfig.GetValueOrDefault(0) <> 1)
            Dim arso As Boolean =
                Not hasLogonBlocker AndAlso
                facts.WindowsBuild >= ArsoMinWindowsBuild AndAlso
                Not facts.IsRemoteSession AndAlso
                facts.ActiveConsoleSessionId <> NoConsoleSessionId AndAlso
                facts.CurrentSessionId = facts.ActiveConsoleSessionId AndAlso
                sidMatches AndAlso
                facts.DisableAutomaticRestartSignOn.GetValueOrDefault(0) = 0 AndAlso
                managedAllowed AndAlso
                facts.UserArsoOptOut.GetValueOrDefault(0) = 0 AndAlso
                (Not facts.LegacyArsoUserConsent.HasValue OrElse facts.LegacyArsoUserConsent.Value = 1)

            Dim returnsByItself As Boolean = (autoAdmin OrElse arso) AndAlso facts.WillStartOnSignIn
            Dim token As String = If(returnsByItself, DeviceRestartReturn.ByItself, DeviceRestartReturn.AfterSignIn)
            Return New RestartReturnAssessment(autoAdmin, arso, facts.WillStartOnSignIn, arso, returnsByItself, token)
        End Function

        Friend Function ProbeRestartReturnFacts(host As DeviceVerbHost) As RestartReturnFacts
            Dim facts As New RestartReturnFacts With {
                .WindowsBuild = Environment.OSVersion.Version.Build,
                .IsRemoteSession = SafeGetSystemMetrics(SM_REMOTESESSION) <> 0,
                .CurrentSessionId = SafeCurrentSessionId(),
                .ActiveConsoleSessionId = SafeActiveConsoleSessionId(),
                .CurrentUserSid = SafeCurrentUserSid(),
                .CurrentUserName = Environment.UserName,
                .CurrentUserDomainName = Environment.UserDomainName,
                .MachineName = Environment.MachineName,
                .IsDomainOrEntraManaged = IsMachineDomainOrEntraManaged(),
                .WillStartOnSignIn = SafeWillStartOnSignIn(host)
            }
            Try
                Using hklm As RegistryKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64)
                    Using winlogon As RegistryKey = hklm.OpenSubKey("SOFTWARE\Microsoft\Windows NT\CurrentVersion\Winlogon", writable:=False)
                        If winlogon IsNot Nothing Then
                            facts.AutoAdminLogon = TryReadRegString(winlogon, "AutoAdminLogon")
                            facts.DefaultUserName = TryReadRegString(winlogon, "DefaultUserName")
                            facts.DefaultDomainName = TryReadRegString(winlogon, "DefaultDomainName")
                            facts.AutoLogonCount = TryReadRegInt(winlogon, "AutoLogonCount")
                            facts.LegacyArsoUserConsent = TryReadRegInt(winlogon, "ARSOUserConsent")
                            If Not String.IsNullOrWhiteSpace(facts.CurrentUserSid) Then
                                Using userArso As RegistryKey = winlogon.OpenSubKey("UserARSO\" & facts.CurrentUserSid, writable:=False)
                                    If userArso IsNot Nothing Then
                                        facts.UserArsoOptOut = TryReadRegInt(userArso, "OptOut")
                                    End If
                                End Using
                            End If
                        End If
                    End Using
                    Using policies As RegistryKey = hklm.OpenSubKey("SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System", writable:=False)
                        If policies IsNot Nothing Then
                            facts.LegalNoticeCaption = TryReadRegString(policies, "legalnoticecaption")
                            facts.LegalNoticeText = TryReadRegString(policies, "legalnoticetext")
                            facts.ForceSmartCard = TryReadRegInt(policies, "scforceoption")
                            facts.DisableAutomaticRestartSignOn = TryReadRegInt(policies, "DisableAutomaticRestartSignOn")
                            facts.AutomaticRestartSignOnConfig = TryReadRegInt(policies, "AutomaticRestartSignOnConfig")
                        End If
                    End Using
                    Using logonUi As RegistryKey = hklm.OpenSubKey("SOFTWARE\Microsoft\Windows\CurrentVersion\Authentication\LogonUI", writable:=False)
                        If logonUi IsNot Nothing Then
                            facts.LastLoggedOnUserSid = TryReadRegString(logonUi, "LastLoggedOnUserSID")
                        End If
                    End Using
                End Using
            Catch
            End Try
            Return facts
        End Function

        Friend Function AssessRestartReturn(Optional host As DeviceVerbHost = Nothing) As RestartReturnAssessment
            Dim resolvedHost As DeviceVerbHost = If(host, DeviceVerbHosts.Current())
            Return EvaluateRestartReturn(ProbeRestartReturnFacts(resolvedHost))
        End Function

        Friend Function CurrentRestartReturnToken() As String
            Return AssessRestartReturn().Token
        End Function

        Friend Function TryRegisterApplicationRestart(commandLine As String) As Boolean
            Try
                Return RegisterApplicationRestart(commandLine, ArsoAppRestartFlags) = 0
            Catch
                Return False
            End Try
        End Function

        Private Function SafeWillStartOnSignIn(host As DeviceVerbHost) As Boolean
            If host Is Nothing OrElse host.WillStartOnSignIn Is Nothing Then Return False
            Try
                Return host.WillStartOnSignIn.Invoke()
            Catch
                Return False
            End Try
        End Function

        Private Function SafeGetSystemMetrics(index As Integer) As Integer
            Try
                Return GetSystemMetrics(index)
            Catch
                Return 0
            End Try
        End Function

        Private Function SafeCurrentSessionId() As UInteger
            Try
                Dim sid As UInteger = NoConsoleSessionId
                If ProcessIdToSessionId(GetCurrentProcessId(), sid) Then Return sid
            Catch
            End Try
            Return NoConsoleSessionId
        End Function

        Private Function SafeActiveConsoleSessionId() As UInteger
            Try
                Return WTSGetActiveConsoleSessionId()
            Catch
                Return NoConsoleSessionId
            End Try
        End Function

        Private Function SafeCurrentUserSid() As String
            Try
                Using identity As WindowsIdentity = WindowsIdentity.GetCurrent()
                    If identity IsNot Nothing AndAlso identity.User IsNot Nothing Then Return identity.User.Value
                End Using
            Catch
            End Try
            Return String.Empty
        End Function

        Private Function IsMachineDomainOrEntraManaged() As Boolean
            Dim buf As IntPtr = IntPtr.Zero
            Try
                Dim joinStatus As Integer = 0
                If NetGetJoinInformation(Nothing, buf, joinStatus) = 0 AndAlso joinStatus = NetSetupDomainName Then Return True
            Catch
            Finally
                If buf <> IntPtr.Zero Then
                    Try
                        NetApiBufferFree(buf)
                    Catch
                    End Try
                End If
            End Try
            Try
                Using hklm As RegistryKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64)
                    Using joinInfo As RegistryKey = hklm.OpenSubKey("SYSTEM\CurrentControlSet\Control\CloudDomainJoin\JoinInfo", writable:=False)
                        If joinInfo IsNot Nothing AndAlso joinInfo.SubKeyCount > 0 Then Return True
                    End Using
                End Using
            Catch
            End Try
            Return False
        End Function

        Private Function TryReadRegString(key As RegistryKey, valueName As String) As String
            Try
                Dim val As Object = key.GetValue(valueName)
                If val Is Nothing Then Return Nothing
                Return Convert.ToString(val, CultureInfo.InvariantCulture)
            Catch
                Return Nothing
            End Try
        End Function

        Private Function TryReadRegInt(key As RegistryKey, valueName As String) As Integer?
            Try
                Dim val As Object = key.GetValue(valueName)
                If val Is Nothing Then Return Nothing
                If TypeOf val Is Integer Then Return DirectCast(val, Integer)
                If TypeOf val Is Long Then
                    Dim n As Long = DirectCast(val, Long)
                    If n >= Integer.MinValue AndAlso n <= Integer.MaxValue Then Return CInt(n)
                    Return Nothing
                End If
                Dim parsed As Integer
                If Integer.TryParse(Convert.ToString(val, CultureInfo.InvariantCulture), NumberStyles.Integer, CultureInfo.InvariantCulture, parsed) Then
                    Return parsed
                End If
                Return Nothing
            Catch
                Return Nothing
            End Try
        End Function

        Friend Function BuildRestartAcceptedResponse(request As AppCommandRequest, returnsByItself As Boolean) As AppCommandResponse
            Dim token As String = If(returnsByItself, DeviceRestartReturn.ByItself, DeviceRestartReturn.AfterSignIn)
            Dim data As AppJsonValue = AppCommandsProtocol.JsonObj()
            data.Add("returns", AppJsonValue.Text(token))
            Dim localMsg As String = If(returnsByItself,
                                        Localization.T("Перезагрузка запущена. Устройство вернётся в сеть само после перезагрузки."),
                                        Localization.T("Перезагрузка запущена. Устройство вернётся в сеть только после входа пользователя в систему."))
            Dim remoteMsg As String = If(returnsByItself,
                                         "Restart accepted. The device will return by itself.",
                                         "Restart accepted. The device will return only after somebody signs in on it.")
            Return New AppCommandResponse With {
                .RequestId = request.RequestId,
                .Status = AppCommandStatus.Accepted,
                .ExitCode = AppExitCode.Done,
                .Message = localMsg,
                .Data = data,
                .Extra = AppCommandsProtocol.CreateResponseExtra(remoteMessage:=remoteMsg)}
        End Function

        Friend Function SubmitRestart(message As String, assessment As RestartReturnAssessment, registerForArso As Action,
                                      initiateArso As Func(Of String, UInteger, UInteger, UInteger),
                                      initiateStandard As Func(Of String, Boolean),
                                      ByRef actualReturnsByItself As Boolean) As Boolean
            actualReturnsByItself = False
            If assessment Is Nothing Then assessment = New RestartReturnAssessment(False, False, False, False, False, DeviceRestartReturn.AfterSignIn)
            If assessment.UseArso AndAlso initiateArso IsNot Nothing Then
                If registerForArso IsNot Nothing Then
                    Try
                        registerForArso.Invoke()
                    Catch ex As Exception
                        AppFileLogger.LogException("Device verb: RegisterApplicationRestart", ex)
                    End Try
                End If
                Dim rc As UInteger = initiateArso.Invoke(message, ArsoRestartFlags, SHTDN_REASON_FLAG_PLANNED)
                If rc = 0UI Then
                    actualReturnsByItself = assessment.ReturnsByItself
                    Return True
                End If
                AppFileLogger.WriteLine("Device verb: InitiateShutdownW(SHUTDOWN_ARSO) returned " & rc.ToString(CultureInfo.InvariantCulture) & "; falling back to standard restart")
            End If
            Dim ok As Boolean = initiateStandard IsNot Nothing AndAlso initiateStandard.Invoke(message)
            actualReturnsByItself = ok AndAlso assessment.AutoAdminLogonEligible AndAlso assessment.WillStartOnSignIn
            Return ok
        End Function

        ''' <summary>Asks Windows to close this process after ordinary applications during session shutdown. Returns
        ''' True when Windows accepted the priority; False when the level is outside the application range or the OS
        ''' refused.</summary>
        Friend Function RequestLateShutdownOrder(Optional level As UInteger = LateShutdownLevel) As Boolean
            If level < MinAppShutdownLevel OrElse level > MaxAppShutdownLevel Then Return False
            Try
                Return SetProcessShutdownParameters(level, 0UI)
            Catch ex As Exception
                Return False
            End Try
        End Function

        ''' <summary>Reads the current process shutdown priority and flags from Windows.</summary>
        Friend Function TryGetShutdownOrder(ByRef level As UInteger, ByRef flags As UInteger) As Boolean
            level = 0UI
            flags = 0UI
            Try
                Return GetProcessShutdownParameters(level, flags)
            Catch ex As Exception
                Return False
            End Try
        End Function

        ''' <summary>Builds the <c>failed</c> answer for a vetoed restart or shutdown, naming the blocking program in
        ''' both <c>message</c> (localized for CLI, English diagnostic for remote) and <c>data.blockedBy</c> when
        ''' Windows reported one.</summary>
        Friend Function BuildShutdownFailedResponse(request As AppCommandRequest, restart As Boolean, blockedBy As String) As AppCommandResponse
            Dim clean As String = ShutdownVetoLookup.SanitizeBlockingAppName(blockedBy)
            If Not String.IsNullOrEmpty(clean) Then
                Dim localMsg As String = If(restart,
                                            Localization.TF("Перезагрузка остановлена программой {0}.", clean),
                                            Localization.TF("Выключение остановлено программой {0}.", clean))
                Dim data As AppJsonValue = AppCommandsProtocol.JsonObj()
                data.Add("blockedBy", AppJsonValue.Text(clean))
                Dim remoteMsg As String = If(restart, "Restart was blocked by " & clean & ".", "Shutdown was blocked by " & clean & ".")
                Return AppCommandsProtocol.ReasonResponse(request.RequestId, AppCommandReason.[Error], localMsg, data:=data, remoteMessage:=remoteMsg)
            Else
                Dim remoteMsg As String = If(restart, "Restart was stopped by another application.", "Shutdown was stopped by another application.")
                Return AppCommandsProtocol.ReasonResponse(request.RequestId, AppCommandReason.[Error], Localization.T("Команда не выполнена."), remoteMessage:=remoteMsg)
            End If
        End Function

        ''' <summary>A non-forced restart or shutdown: the OS closes the session, and a program with unsaved work stops
        ''' it (canon invariant 9; nothing is force-killed). The countdown of rule 22 has already been waited out. Because
        ''' this process runs in the last application shutdown range (0x180), ordinary applications (0x280) are asked
        ''' first; if one vetoes, this process stays alive and answers <c>failed</c> within 15 seconds, naming the
        ''' blocking application from Winsrv event 10001 when present. A transient comeback guard armed before the call
        ''' brings the Share Manager back if it was ended anyway while the session continued.</summary>
        Private Async Function RunShutdownAsync(request As AppCommandRequest, restart As Boolean, host As DeviceVerbHost) As Task(Of AppCommandResponse)
            Dim message As String = If(restart, "This device restarts.", "This device shuts down.")
            If Not EnableShutdownPrivilege() Then Return FailedOs(request)
            RequestLateShutdownOrder()
            Dim startedUtc As DateTime = DateTime.UtcNow
            Dim recoveryGuard As IShutdownRecoveryHandle = Nothing
            If host IsNot Nothing AndAlso host.StartShutdownGuard IsNot Nothing Then
                Try
                    recoveryGuard = host.StartShutdownGuard.Invoke()
                Catch ex As Exception
                    AppFileLogger.LogException("Device verb: shutdown recovery guard start", ex)
                End Try
            End If
            Dim keepGuardArmed As Boolean = False
            Dim assessment As RestartReturnAssessment = If(restart, AssessRestartReturn(host), Nothing)
            Dim actualReturnsByItself As Boolean = False
            Try
                Using watch As SessionEndWatch = SessionEndWatch.Start()
                    Dim submitted As Boolean
                    If restart Then
                        submitted = SubmitRestart(message, assessment, If(host Is Nothing, Nothing, host.RegisterRestartForArso),
                                                  Function(msg, flags, reason) InitiateShutdownW(Nothing, msg, 0UI, flags, reason),
                                                  Function(msg) InitiateSystemShutdownEx(Nothing, msg, 0UI, False, True, SHTDN_REASON_FLAG_PLANNED),
                                                  actualReturnsByItself)
                    Else
                        submitted = InitiateSystemShutdownEx(Nothing, message, 0UI, False, False, SHTDN_REASON_FLAG_PLANNED)
                    End If
                    If Not submitted Then Return FailedOs(request)
                    If Await watch.EndsWithinAsync(TimeSpan.FromSeconds(VetoWatchSeconds)).ConfigureAwait(False) Then
                        keepGuardArmed = True
                        If restart Then Return BuildRestartAcceptedResponse(request, actualReturnsByItself)
                        Return AcceptedByOs(request)
                    End If
                End Using

                Dim sinceUtc As DateTime = startedUtc.AddSeconds(-2)
                Dim blockedBy As String = ShutdownVetoLookup.FindBlockingApp(sinceUtc)
                If String.IsNullOrEmpty(blockedBy) Then
                    Await Task.Delay(250).ConfigureAwait(False)
                    blockedBy = ShutdownVetoLookup.FindBlockingApp(sinceUtc)
                End If
                If Not String.IsNullOrEmpty(blockedBy) Then
                    AppFileLogger.WriteLine("Device verb: " & request.Command & " blocked by " & blockedBy)
                End If
                Return BuildShutdownFailedResponse(request, restart, blockedBy)
            Finally
                If recoveryGuard IsNot Nothing Then
                    Try
                        If Not keepGuardArmed Then recoveryGuard.Cancel()
                    Catch
                    End Try
                    Try
                        recoveryGuard.Dispose()
                    Catch
                    End Try
                End If
            End Try
        End Function

        ''' <summary>Reads Microsoft-Windows-Winsrv event 10001 from the Application event log to identify an
        ''' application that vetoed shutdown or restart. Pure parsing and sanitization are separated so unit tests
        ''' verify them without touching the live Event Log.</summary>
        Friend NotInheritable Class ShutdownVetoLookup

            Friend Const WinsrvProvider As String = "Microsoft-Windows-Winsrv"
            Friend Const WinsrvVetoEventId As Integer = 10001
            Private Const MaxEventXmlBytes As UInteger = 262144UI
            Private Const MaxAppNameLength As Integer = 128

            Private Sub New()
            End Sub

            Friend Shared Function BuildWinsrvVetoXPath(sinceUtc As DateTime) As String
                Dim stamp As String = sinceUtc.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture)
                Return "*[System[Provider[@Name='" & WinsrvProvider & "'] and EventID=" &
                       WinsrvVetoEventId.ToString(CultureInfo.InvariantCulture) &
                       " and TimeCreated[@SystemTime>='" & stamp & "']]]"
            End Function

            Friend Shared Function SanitizeBlockingAppName(raw As String) As String
                If String.IsNullOrWhiteSpace(raw) Then Return Nothing
                Dim sb As New StringBuilder(raw.Length)
                For Each ch As Char In raw
                    If AscW(ch) >= &H20 Then sb.Append(ch)
                Next
                Dim text As String = sb.ToString().Trim().TrimEnd("."c).Trim()
                If text.Length = 0 Then Return Nothing
                Dim lastSlash As Integer = Math.Max(text.LastIndexOf("\"c), text.LastIndexOf("/"c))
                If lastSlash >= 0 Then
                    text = text.Substring(lastSlash + 1).Trim()
                End If
                If text.Length = 0 Then Return Nothing
                If text.Length > MaxAppNameLength Then text = text.Substring(0, MaxAppNameLength)
                Return text
            End Function

            Friend Shared Function ParseBlockingAppFromEventXml(xml As String) As String
                If String.IsNullOrWhiteSpace(xml) Then Return Nothing
                Try
                    Dim settings As New XmlReaderSettings() With {
                        .DtdProcessing = DtdProcessing.Prohibit,
                        .XmlResolver = Nothing,
                        .IgnoreComments = True,
                        .IgnoreProcessingInstructions = True
                    }
                    Dim doc As New XmlDocument() With {.XmlResolver = Nothing}
                    Using sr As New StringReader(xml)
                        Using reader As XmlReader = XmlReader.Create(sr, settings)
                            doc.Load(reader)
                        End Using
                    End Using
                    Dim firstData As String = Nothing
                    For Each node As XmlNode In doc.SelectNodes("//*[local-name()='EventData']/*[local-name()='Data']")
                        Dim elem As XmlElement = TryCast(node, XmlElement)
                        If elem Is Nothing Then Continue For
                        Dim attrName As String = elem.GetAttribute("Name")
                        Dim content As String = elem.InnerText
                        If String.Equals(attrName, "AppName", StringComparison.OrdinalIgnoreCase) Then
                            Return SanitizeBlockingAppName(content)
                        End If
                        If firstData Is Nothing Then firstData = content
                    Next
                    Return SanitizeBlockingAppName(firstData)
                Catch ex As Exception
                    Return Nothing
                End Try
            End Function

            Friend Shared Function FindBlockingApp(sinceUtc As DateTime) As String
                Dim queryHandle As IntPtr = IntPtr.Zero
                Dim eventHandle As IntPtr = IntPtr.Zero
                Try
                    Dim xpath As String = BuildWinsrvVetoXPath(sinceUtc)
                    queryHandle = EvtQuery(IntPtr.Zero, "Application", xpath, EvtQueryChannelPath Or EvtQueryReverseDirection)
                    If queryHandle = IntPtr.Zero Then Return Nothing
                    Dim eventHandles(0) As IntPtr
                    Dim returned As UInteger = 0UI
                    If Not EvtNext(queryHandle, 1UI, eventHandles, 1000UI, 0UI, returned) OrElse returned = 0UI Then Return Nothing
                    eventHandle = eventHandles(0)
                    If eventHandle = IntPtr.Zero Then Return Nothing

                    Dim used As UInteger = 0UI
                    Dim propCount As UInteger = 0UI
                    EvtRender(IntPtr.Zero, eventHandle, EvtRenderEventXml, 0UI, Nothing, used, propCount)
                    If Marshal.GetLastWin32Error() <> ErrorInsufficientBuffer OrElse used = 0UI OrElse used > MaxEventXmlBytes Then Return Nothing
                    Dim buffer(CInt(used) - 1) As Byte
                    If Not EvtRender(IntPtr.Zero, eventHandle, EvtRenderEventXml, used, buffer, used, propCount) Then Return Nothing
                    Dim xml As String = Encoding.Unicode.GetString(buffer, 0, CInt(Math.Min(used, CUInt(buffer.Length)))).TrimEnd(ControlChars.NullChar)
                    Return ParseBlockingAppFromEventXml(xml)
                Catch ex As Exception
                    Return Nothing
                Finally
                    If eventHandle <> IntPtr.Zero Then EvtClose(eventHandle)
                    If queryHandle <> IntPtr.Zero Then EvtClose(queryHandle)
                End Try
            End Function

        End Class

        ''' <summary>Rule 22: how long a restart or a shutdown is watched for a program that stops it.</summary>
        Private Const VetoWatchSeconds As Integer = 15

        ''' <summary>A hidden top-level window on a thread of its own: Windows tells such a window whether the session ends
        ''' (WM_ENDSESSION). While it holds that message the answer still leaves this computer.</summary>
        Friend NotInheritable Class SessionEndWatch
            Inherits System.Windows.Forms.NativeWindow
            Implements IDisposable

            Friend Const WM_ENDSESSION As Integer = &H16
            Private Const WM_STOP_WATCH As Integer = &H8001      ' WM_APP + 1
            Private Const AnswerMs As Integer = 2500

            Private ReadOnly _ends As New TaskCompletionSource(Of Boolean)(TaskCreationOptions.RunContinuationsAsynchronously)

            Private Sub New()
            End Sub

            Friend Shared Function Start() As SessionEndWatch
                Dim watch As New SessionEndWatch()
                Dim ready As New TaskCompletionSource(Of Boolean)(TaskCreationOptions.RunContinuationsAsynchronously)
                Dim thread As New Thread(
                    Sub()
                        Try
                            watch.CreateHandle(New System.Windows.Forms.CreateParams())
                            ready.SetResult(True)
                        Catch ex As Exception
                            ready.SetException(ex)
                            Return
                        End Try
                        System.Windows.Forms.Application.Run()
                        watch.DestroyHandle()
                    End Sub) With {.IsBackground = True, .Name = "fms-session-end-watch"}
                thread.SetApartmentState(ApartmentState.STA)
                thread.Start()
                ready.Task.GetAwaiter().GetResult()
                Return watch
            End Function

            ''' <summary>True when the session ends; False when Windows says it does not, or says nothing in time.</summary>
            Friend Async Function EndsWithinAsync(limit As TimeSpan) As Task(Of Boolean)
                Dim first As Task = Await Task.WhenAny(_ends.Task, Task.Delay(limit)).ConfigureAwait(False)
                Return first Is _ends.Task AndAlso _ends.Task.Result
            End Function

            Protected Overrides Sub WndProc(ByRef m As System.Windows.Forms.Message)
                If m.Msg = WM_STOP_WATCH Then
                    System.Windows.Forms.Application.ExitThread()
                    Return
                End If
                MyBase.WndProc(m)
                If m.Msg <> WM_ENDSESSION Then Return
                Dim ends As Boolean = m.WParam <> IntPtr.Zero
                _ends.TrySetResult(ends)
                If ends Then Thread.Sleep(AnswerMs)
            End Sub

            Public Sub Dispose() Implements IDisposable.Dispose
                PostMessage(Handle, WM_STOP_WATCH, IntPtr.Zero, IntPtr.Zero)
            End Sub

        End Class

        ' ---- the two 0.12 verbs (rules 26 and 27, FMSWIN-0630) -------------------------------------------------

        ''' <summary>Rule 26: one GDI capture of the whole virtual screen, saved as one PNG into the received-files folder
        ''' under the product's own capture-time name. The answer carries the absolute path and no image byte (rule 5's bound
        ''' is normative); a capture the OS refuses answers failed with the verb's own message and captures nothing.</summary>
        Private Function RunScreenshot(request As AppCommandRequest, host As DeviceVerbHost) As AppCommandResponse
            Dim resolver As Func(Of String) = If(host Is Nothing, Nothing, host.FilesFolder)
            Dim folder As String = If(resolver Is Nothing, Nothing, resolver.Invoke())
            If String.IsNullOrWhiteSpace(folder) Then Return FailedOs(request)
            Dim bounds As Drawing.Rectangle = System.Windows.Forms.SystemInformation.VirtualScreen
            If bounds.Width <= 0 OrElse bounds.Height <= 0 Then Return FailedOs(request)
            Dim path As String = DeviceVerbModel.ScreenshotPath(folder, Date.Now)
            Try
                Using bmp As New Drawing.Bitmap(bounds.Width, bounds.Height, Drawing.Imaging.PixelFormat.Format24bppRgb)
                    Using g As Drawing.Graphics = Drawing.Graphics.FromImage(bmp)
                        g.CopyFromScreen(bounds.X, bounds.Y, 0, 0, New Drawing.Size(bounds.Width, bounds.Height))
                    End Using
                    bmp.Save(path, Drawing.Imaging.ImageFormat.Png)
                End Using
            Catch ex As Exception
                ' the capture or the write was refused (a locked session's desktop, a folder that cannot be written):
                ' nothing was saved, and the verb answers failed with its own message
                Return FailedOs(request)
            End Try
            Dim data As AppJsonValue = AppCommandsProtocol.JsonObj()
            data.Add("path", AppJsonValue.Text(System.IO.Path.GetFullPath(path)))
            Return AppCommandsProtocol.DoneResponse(request.RequestId, Localization.T("Команда выполнена."), data)
        End Function

        ''' <summary>Rule 27: one command in cmd.exe as this program's own user, never elevated - an elevated process
        ''' refuses the request as it refuses every remote verb, and a command that needs elevation fails with its own exit.
        ''' cmd.exe runs with /d, so no AutoRun script of the registry runs with it: the controller's command is the only text
        ''' that runs. stdout and stderr are combined and cut to rule 5's 65536-byte bound (truncated: true when it was cut);
        ''' past --timeout the command is stopped and the verb fails with reason timeout (exit 2).</summary>
        Private Async Function RunExecAsync(request As AppCommandRequest, parsed As AppParsedCommand, ct As CancellationToken) As Task(Of AppCommandResponse)
            If SingleInstanceProtocol.IsProcessElevated() Then
                Return AppCommandsProtocol.ReasonResponse(request.RequestId, AppCommandReason.Elevation, AppCommandsText.ForReason(AppCommandReason.Elevation))
            End If
            Dim command As String = Nothing
            If Not DeviceVerbModel.TryReadExecCommand(parsed.Value("command"), command) Then Return BadValue(request, "command")
            If DeviceVerbModel.StartsOwnSetup(command) Then Return BadValue(request, "command")
            Dim timeoutSeconds As Integer
            If Not DeviceVerbModel.TryReadExecTimeout(parsed.Value("timeout"), timeoutSeconds) Then Return BadValue(request, "timeout")

            Dim psi As New System.Diagnostics.ProcessStartInfo("cmd.exe", "/d /c " & command) With {
                .UseShellExecute = False,
                .CreateNoWindow = True,
                .RedirectStandardOutput = True,
                .RedirectStandardError = True}
            psi.Environment(DeviceVerbModel.ExecMarkVariable) = "1"
            Try
                Using shell As New System.Diagnostics.Process With {.StartInfo = psi}
                    shell.Start()
                    Dim stdoutTask As Task(Of String) = shell.StandardOutput.ReadToEndAsync()
                    Dim stderrTask As Task(Of String) = shell.StandardError.ReadToEndAsync()
                    Dim finished As Boolean
                    Using budget As CancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(ct)
                        budget.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds))
                        Try
                            Await shell.WaitForExitAsync(budget.Token).ConfigureAwait(False)
                            finished = True
                        Catch ex As OperationCanceledException
                            If ct.IsCancellationRequested Then Throw
                            finished = False
                        End Try
                    End Using
                    If Not finished Then
                        Try
                            shell.Kill(True)
                        Catch ex As Exception
                            ' the shell is ending on its own; the timeout answer stands either way
                        End Try
                        Return AppCommandsProtocol.ReasonResponse(request.RequestId, AppCommandReason.Timeout, AppCommandsText.ForReason(AppCommandReason.Timeout))
                    End If
                    Dim exitCode As Integer = shell.ExitCode
                    Dim cut As String = Nothing
                    Dim truncated As Boolean = DeviceVerbModel.CutToBytes(Await stdoutTask.ConfigureAwait(False) & Await stderrTask.ConfigureAwait(False),
                                                                          RemoteControlLimits.PayloadMaxBytes, cut)
                    Dim data As AppJsonValue = AppCommandsProtocol.JsonObj()
                    data.Add("exit", AppJsonValue.Number(CLng(exitCode)))
                    data.Add("output", AppJsonValue.Text(cut))
                    Return AppCommandsProtocol.DoneResponse(request.RequestId, Localization.T("Команда выполнена."), data, truncated:=truncated)
                End Using
            Catch ex As Exception When Not ct.IsCancellationRequested
                ' the shell refused to start or the answer could not be read: failed with the verb's own message
                Return FailedOs(request)
            End Try
        End Function

        ' ---- the received-files folder of rule 26 --------------------------------------------------------------

        ''' <summary>The registry value of the received-files folder. The Share Manager's clipboard feature owns the setting
        ''' (spec 230 rule 5, default 2); this is the same value name, so the person's one choice serves both features.</summary>
        Private Const ReceivedFolderValueName As String = "Share_ClipboardReceivedFolder"

        ''' <summary>Rule 26: the folder `device screenshot` saves its PNG into - the person's chosen received-files folder
        ''' when it is a fully qualified path, else the Downloads folder of the user. The same setting and the same default
        ''' the Share Manager's clipboard feature reads, read here so the viewer carries none of that feature's code.</summary>
        Friend Function ReceivedFilesFolder() As String
            Dim chosen As String = String.Empty
            Try
                chosen = Interaction.GetSetting(App_name, Second_App_Name, ReceivedFolderValueName, "").Trim()
            Catch ex As Exception When TypeOf ex Is ArgumentException OrElse TypeOf ex Is System.Security.SecurityException
                chosen = String.Empty
            End Try
            If chosen.Length > 0 AndAlso System.IO.Path.IsPathFullyQualified(chosen) Then Return chosen
            Return DownloadsFolder()
        End Function

        ''' <summary>The user's Downloads folder as the shell knows it, else "Downloads" under the profile.</summary>
        Private Function DownloadsFolder() As String
            Try
                Dim known As String = Nothing
                Dim downloads As New Guid("374DE290-123F-4565-9164-39C4925E467B")
                Dim pathPtr As IntPtr = IntPtr.Zero
                If SHGetKnownFolderPath(downloads, 0UI, IntPtr.Zero, pathPtr) = 0 Then
                    Try
                        known = Marshal.PtrToStringUni(pathPtr)
                    Finally
                        Marshal.FreeCoTaskMem(pathPtr)
                    End Try
                End If
                If Not String.IsNullOrWhiteSpace(known) Then Return known
            Catch ex As Exception When TypeOf ex Is System.Runtime.InteropServices.COMException OrElse TypeOf ex Is DllNotFoundException OrElse TypeOf ex Is EntryPointNotFoundException
            End Try
            Return System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads")
        End Function

        Private Function TruncateTo(value As String, maxLength As Integer) As String
            If String.IsNullOrEmpty(value) Then Return String.Empty
            If value.Length <= maxLength Then Return value
            Return value.Substring(0, maxLength)
        End Function

        Private Function TryReadPercent(text As String, ByRef percent As Integer) As Boolean
            percent = -1
            If String.IsNullOrEmpty(text) Then Return False
            If Not Integer.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, percent) Then Return False
            Return percent >= 0 AndAlso percent <= 100
        End Function

        Private Function TryReadDelta(text As String, ByRef delta As Integer) As Boolean
            delta = 0
            If String.IsNullOrEmpty(text) Then Return False
            If Not Integer.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, delta) Then Return False
            Return delta >= -100 AndAlso delta <= 100
        End Function

        ' ---- the OS state and actions ------------------------------------------------------------

        ''' <summary>True while this program asked for the screens off and nobody has typed since (Windows turns a
        ''' screen back on at the first input, which clears this). The OS publishes no monitor-power read.</summary>
        Private Function ScreenOn() As Boolean
            If Not _screenOffByUs Then Return True
            Return LastInputIdleMs() < 1000L
        End Function

        Private _screenOffByUs As Boolean

        Private Function DesktopLocked() As Boolean
            Dim desktop As IntPtr = OpenInputDesktop(0, False, 0)
            If desktop = IntPtr.Zero Then Return True
            CloseDesktop(desktop)
            Return False
        End Function

        Private Function LastInputIdleMs() As Long
            Dim info As New LASTINPUTINFO With {.cbSize = CUInt(Marshal.SizeOf(GetType(LASTINPUTINFO)))}
            If Not GetLastInputInfo(info) Then Return 0L
            Return IdleMs(Environment.TickCount64, info.dwTime)
        End Function

        ''' <summary>The time since an input. Windows gives the moment of the input as a 32-bit counter that starts again every
        ''' 49.7 days, so only the low 32 bits of the present moment are compared with it.</summary>
        Friend Function IdleMs(nowTick As Long, inputTick As UInteger) As Long
            Dim idle As Long = (nowTick And &HFFFFFFFFL) - CLng(inputTick)
            Return If(idle < 0L, idle + 4294967296L, idle)
        End Function

        ' ---- keep-awake (SetThreadExecutionState holds only while its thread lives, so a thread of our own holds it) ----

        Private NotInheritable Class KeepAwakeRequest
            Friend ReadOnly Ended As New ManualResetEventSlim(False)
            Friend ReadOnly LimitMs As Integer

            Friend Sub New(limitMs As Integer)
                Me.LimitMs = limitMs
            End Sub
        End Class

        Private ReadOnly KeepAwakeGate As New Object()
        Private _keepAwake As KeepAwakeRequest

        Friend ReadOnly Property KeepAwakeOn As Boolean
            Get
                SyncLock KeepAwakeGate
                    Return _keepAwake IsNot Nothing
                End SyncLock
            End Get
        End Property

        ''' <summary>Turns keep-awake on for a time (0: no limit) or off. A new call always ends the one before it, and the
        ''' end of the time turns it off.</summary>
        Friend Sub SetKeepAwake(enabled As Boolean, limitMs As Integer)
            SyncLock KeepAwakeGate
                If _keepAwake IsNot Nothing Then _keepAwake.Ended.Set()
                _keepAwake = Nothing
                If Not enabled Then Return
                Dim request As New KeepAwakeRequest(limitMs)
                _keepAwake = request
                Dim thread As New Thread(Sub() HoldAwake(request)) With {.IsBackground = True, .Name = "fms-device-keep-awake"}
                thread.Start()
            End SyncLock
        End Sub

        Private Sub HoldAwake(request As KeepAwakeRequest)
            NativeSetThreadExecutionState(ES_CONTINUOUS Or ES_DISPLAY_REQUIRED Or ES_SYSTEM_REQUIRED)
            request.Ended.Wait(If(request.LimitMs > 0, request.LimitMs, Threading.Timeout.Infinite))
            NativeSetThreadExecutionState(ES_CONTINUOUS)
            SyncLock KeepAwakeGate
                If _keepAwake Is request Then _keepAwake = Nothing
            End SyncLock
        End Sub

        ''' <summary>Turns on the shutdown privilege of this process. A normal program has it, but Windows keeps it off until the
        ''' program asks; without it restart and shutdown are refused. This is no elevation: an account without the right stays
        ''' without it, and the answer is False.</summary>
        Friend Function EnableShutdownPrivilege() As Boolean
            Dim token As IntPtr = IntPtr.Zero
            If Not OpenProcessToken(GetCurrentProcess(), TOKEN_ADJUST_PRIVILEGES Or TOKEN_QUERY, token) Then Return False
            Try
                Dim privilege As New TOKEN_PRIVILEGE With {.Count = 1UI, .Attributes = SE_PRIVILEGE_ENABLED}
                If Not LookupPrivilegeValue(Nothing, "SeShutdownPrivilege", privilege.Luid) Then Return False
                ' the call succeeds even when it changed nothing; the last error says whether the privilege is really on
                Return AdjustTokenPrivileges(token, False, privilege, 0UI, IntPtr.Zero, IntPtr.Zero) AndAlso Marshal.GetLastWin32Error() = 0
            Finally
                CloseHandle(token)
            End Try
        End Function

        ''' <summary>Brightness over DDC-CI (the VCP code 0x10 of every physical monitor of the primary screen); the
        ''' WMI path needs the System.Management dependency neither project carries (the assumption of FMSWIN-0625).</summary>
        Private Function SetBrightnessOverDdc(level As Integer) As Boolean
            Dim value As UInteger = CUInt(level)
            Dim taken As Boolean = False
            Dim primary As IntPtr = MonitorFromPoint(New POINT(0, 0), MONITOR_DEFAULTTOPRIMARY)
            If primary <> IntPtr.Zero Then
                Dim count As UInteger = 0
                If GetNumberOfPhysicalMonitorsFromHMONITOR(primary, count) AndAlso count > 0UI Then
                    Dim physical(CInt(count) - 1) As PHYSICAL_MONITOR
                    If GetPhysicalMonitorsFromHMONITOR(primary, count, physical) Then
                        For i As Integer = 0 To physical.Length - 1
                            If SetVCPFeature(physical(i).hPhysicalMonitor, VCP_BRIGHTNESS, value) Then taken = True
                            DestroyPhysicalMonitor(physical(i).hPhysicalMonitor)
                        Next
                    End If
                End If
            End If
            Return taken
        End Function

        ' ---- Core Audio: the master endpoint volume ----------------------------------------------

        Private Function TryReadVolume(ByRef level As Integer, ByRef muted As Boolean) As Boolean
            level = -1
            muted = False
            Dim endpoint As IAudioEndpointVolume = Nothing
            If Not TryOpenMasterVolume(endpoint) Then Return False
            Try
                Return TryReadVolume(endpoint, level, muted)
            Finally
                Marshal.ReleaseComObject(endpoint)
            End Try
        End Function

        Private Function TryReadVolume(endpoint As IAudioEndpointVolume, ByRef level As Integer, ByRef muted As Boolean) As Boolean
            level = -1
            muted = False
            Dim scalar As Single
            Dim isMuted As Boolean = False
            If endpoint.GetMasterVolumeLevelScalar(scalar) <> 0 OrElse endpoint.GetMute(isMuted) <> 0 Then Return False
            level = Math.Max(0, Math.Min(100, CInt(Math.Round(scalar * 100.0F))))
            muted = isMuted
            Return True
        End Function

        ''' <summary>Opens the default console-render endpoint of Core Audio; False when the device has no endpoint or
        ''' the service is down (the verb then answers failed).</summary>
        Private Function TryOpenMasterVolume(ByRef endpoint As IAudioEndpointVolume) As Boolean
            endpoint = Nothing
            Try
                Dim created As New MMDeviceEnumerator()
                Dim enumerator As IMMDeviceEnumerator = CType(created, IMMDeviceEnumerator)
                Dim device As IMMDevice = Nothing
                If enumerator.GetDefaultAudioEndpoint(eRender, eConsole, device) <> 0 OrElse device Is Nothing Then Return False
                Dim pointer As IntPtr = IntPtr.Zero
                Dim wanted As Guid = GetType(IAudioEndpointVolume).GUID
                If device.Activate(wanted, CLSCTX_ALL, IntPtr.Zero, pointer) <> 0 OrElse pointer = IntPtr.Zero Then Return False
                endpoint = CType(Marshal.GetTypedObjectForIUnknown(pointer, GetType(IAudioEndpointVolume)), IAudioEndpointVolume)
                Marshal.Release(pointer)
                Return endpoint IsNot Nothing
            Catch ex As Exception
                Return False
            End Try
        End Function

        ' ---- interop ----------------------------------------------------------------------------

        Private Const VK_MEDIA_NEXT_TRACK As Byte = &HB0
        Private Const VK_MEDIA_PREV_TRACK As Byte = &HB1
        Private Const VK_MEDIA_PLAY_PAUSE As Byte = &HB3
        Private Const VK_MEDIA_STOP As Byte = &HB2
        Private Const KEYEVENTF_KEYUP As Integer = &H2

        Private ReadOnly HWND_BROADCAST As New IntPtr(&HFFFF)
        Private Const WM_SYSCOMMAND As Integer = &H112
        Private Const SC_MONITORPOWER As Integer = &HF170
        Private Const SMTO_ABORTIFHUNG As Integer = &H2

        Private Const ES_CONTINUOUS As Integer = -2147483648 ' &H80000000: the SetThreadExecutionState continuation bit
        Private Const ES_DISPLAY_REQUIRED As Integer = &H2
        Private Const ES_SYSTEM_REQUIRED As Integer = &H1

        Private Const SHTDN_REASON_FLAG_PLANNED As UInteger = &H80000000UI
        Private Const SM_REMOTESESSION As Integer = &H1000
        Private Const NetSetupDomainName As Integer = 3
        Private Const EvtQueryChannelPath As UInteger = &H1UI
        Private Const EvtQueryReverseDirection As UInteger = &H200UI
        Private Const EvtRenderEventXml As UInteger = 1UI
        Private Const ErrorInsufficientBuffer As Integer = 122
        Private Const TOKEN_ADJUST_PRIVILEGES As UInteger = &H20UI
        Private Const TOKEN_QUERY As UInteger = &H8UI
        Private Const SE_PRIVILEGE_ENABLED As UInteger = &H2UI

        Private Const MONITOR_DEFAULTTOPRIMARY As Integer = 1
        Private Const VCP_BRIGHTNESS As Byte = &H10
        Private Const CLSCTX_ALL As Integer = &H17

        Private Const eRender As Integer = 0
        Private Const eConsole As Integer = 0

        <StructLayout(LayoutKind.Sequential)>
        Private Structure LASTINPUTINFO
            Public cbSize As UInteger
            Public dwTime As UInteger
        End Structure

        ''' <summary>TOKEN_PRIVILEGES with one entry; the LUID is aligned to 4 bytes, so the packing is 4.</summary>
        <StructLayout(LayoutKind.Sequential, Pack:=4)>
        Private Structure TOKEN_PRIVILEGE
            Public Count As UInteger
            Public Luid As Long
            Public Attributes As UInteger
        End Structure

        <StructLayout(LayoutKind.Sequential)>
        Private Structure POINT
            Public x As Integer
            Public y As Integer
            Public Sub New(x As Integer, y As Integer)
                Me.x = x
                Me.y = y
            End Sub
        End Structure

        <StructLayout(LayoutKind.Sequential, CharSet:=CharSet.Unicode)>
        Private Structure PHYSICAL_MONITOR
            Public hPhysicalMonitor As IntPtr
            <MarshalAs(UnmanagedType.ByValTStr, SizeConst:=128)> Public szPhysicalMonitorDescription As String
        End Structure

        <DllImport("user32", SetLastError:=True)> Private Function LockWorkStation() As <MarshalAs(UnmanagedType.Bool)> Boolean
        End Function

        <DllImport("user32", SetLastError:=True)> Private Function PostMessage(windowHandle As IntPtr, message As Integer, wParam As IntPtr, lParam As IntPtr) As <MarshalAs(UnmanagedType.Bool)> Boolean
        End Function

        <DllImport("powrprof")> Private Function IsPwrSuspendAllowed() As <MarshalAs(UnmanagedType.U1)> Boolean
        End Function

        <DllImport("powrprof")> Private Function IsPwrHibernateAllowed() As <MarshalAs(UnmanagedType.U1)> Boolean
        End Function

        <DllImport("user32", SetLastError:=True)> Private Function OpenInputDesktop(flags As Integer, <MarshalAs(UnmanagedType.Bool)> inherit As Boolean, access As Integer) As IntPtr
        End Function

        <DllImport("user32", SetLastError:=True)> Private Function CloseDesktop(handle As IntPtr) As <MarshalAs(UnmanagedType.Bool)> Boolean
        End Function

        <DllImport("user32")> Private Function GetLastInputInfo(ByRef plii As LASTINPUTINFO) As <MarshalAs(UnmanagedType.Bool)> Boolean
        End Function

        <DllImport("user32")> Private Sub keybd_event(vk As Byte, scan As Byte, flags As Integer, extra As IntPtr)
        End Sub

        <DllImport("user32", SetLastError:=True)> Private Function SendMessageTimeout(windowHandle As IntPtr, message As Integer, wParam As IntPtr, lParam As IntPtr,
                                                                                                 flags As Integer, timeout As UInteger, result As IntPtr) As IntPtr
        End Function

        <DllImport("user32")> Private Function MonitorFromPoint(pt As POINT, flags As Integer) As IntPtr
        End Function

        <DllImport("kernel32", EntryPoint:="SetThreadExecutionState", SetLastError:=True)>
        Private Function NativeSetThreadExecutionState(flags As Integer) As Integer
        End Function

        <DllImport("advapi32", SetLastError:=True, CharSet:=CharSet.Unicode)>
        Private Function InitiateSystemShutdownEx(machineName As String, message As String, timeout As UInteger,
                                                         <MarshalAs(UnmanagedType.Bool)> forceApps As Boolean,
                                                         <MarshalAs(UnmanagedType.Bool)> restartAfterShutdown As Boolean,
                                                         reason As UInteger) As <MarshalAs(UnmanagedType.Bool)> Boolean
        End Function

        <DllImport("advapi32", SetLastError:=False, CharSet:=CharSet.Unicode)>
        Private Function InitiateShutdownW(machineName As String, message As String, gracePeriod As UInteger,
                                           shutdownFlags As UInteger, reason As UInteger) As UInteger
        End Function

        <DllImport("kernel32", SetLastError:=False, CharSet:=CharSet.Unicode)>
        Private Function RegisterApplicationRestart(commandLine As String, flags As UInteger) As Integer
        End Function

        <DllImport("user32")> Private Function GetSystemMetrics(nIndex As Integer) As Integer
        End Function

        <DllImport("kernel32")> Private Function WTSGetActiveConsoleSessionId() As UInteger
        End Function

        <DllImport("kernel32")> Private Function GetCurrentProcessId() As UInteger
        End Function

        <DllImport("kernel32", SetLastError:=True)>
        Private Function ProcessIdToSessionId(dwProcessId As UInteger, ByRef pSessionId As UInteger) As <MarshalAs(UnmanagedType.Bool)> Boolean
        End Function

        <DllImport("netapi32", CharSet:=CharSet.Unicode)>
        Private Function NetGetJoinInformation(lpServer As String, ByRef lpNameBuffer As IntPtr, ByRef bufferType As Integer) As Integer
        End Function

        <DllImport("netapi32")>
        Private Function NetApiBufferFree(buffer As IntPtr) As Integer
        End Function

        <DllImport("kernel32")> Private Function GetCurrentProcess() As IntPtr
        End Function

        <DllImport("kernel32", SetLastError:=True)> Private Function SetProcessShutdownParameters(dwLevel As UInteger, dwFlags As UInteger) As <MarshalAs(UnmanagedType.Bool)> Boolean
        End Function

        <DllImport("kernel32", SetLastError:=True)> Private Function GetProcessShutdownParameters(ByRef lpdwLevel As UInteger, ByRef lpdwFlags As UInteger) As <MarshalAs(UnmanagedType.Bool)> Boolean
        End Function

        <DllImport("wevtapi.dll", SetLastError:=True, CharSet:=CharSet.Unicode)>
        Private Function EvtQuery(session As IntPtr, path As String, query As String, flags As UInteger) As IntPtr
        End Function

        <DllImport("wevtapi.dll", SetLastError:=True)>
        Private Function EvtNext(resultSet As IntPtr, eventsSize As UInteger, <Out> events() As IntPtr,
                                 timeout As UInteger, flags As UInteger, ByRef returned As UInteger) As <MarshalAs(UnmanagedType.Bool)> Boolean
        End Function

        <DllImport("wevtapi.dll", SetLastError:=True)>
        Private Function EvtRender(context As IntPtr, fragment As IntPtr, flags As UInteger, bufferSize As UInteger,
                                   <Out> buffer() As Byte, ByRef bufferUsed As UInteger, ByRef propertyCount As UInteger) As <MarshalAs(UnmanagedType.Bool)> Boolean
        End Function

        <DllImport("wevtapi.dll", SetLastError:=True)>
        Private Function EvtClose(handle As IntPtr) As <MarshalAs(UnmanagedType.Bool)> Boolean
        End Function

        <DllImport("kernel32", SetLastError:=True)> Private Function CloseHandle(handle As IntPtr) As <MarshalAs(UnmanagedType.Bool)> Boolean
        End Function

        <DllImport("advapi32", SetLastError:=True)> Private Function OpenProcessToken(process As IntPtr, access As UInteger, ByRef token As IntPtr) As <MarshalAs(UnmanagedType.Bool)> Boolean
        End Function

        <DllImport("advapi32", SetLastError:=True, CharSet:=CharSet.Unicode)>
        Private Function LookupPrivilegeValue(systemName As String, name As String, ByRef luid As Long) As <MarshalAs(UnmanagedType.Bool)> Boolean
        End Function

        <DllImport("advapi32", SetLastError:=True)>
        Private Function AdjustTokenPrivileges(token As IntPtr, <MarshalAs(UnmanagedType.Bool)> disableAll As Boolean, ByRef newState As TOKEN_PRIVILEGE,
                                               length As UInteger, previous As IntPtr, returned As IntPtr) As <MarshalAs(UnmanagedType.Bool)> Boolean
        End Function

        <DllImport("dxva2", SetLastError:=True)> Private Function GetNumberOfPhysicalMonitorsFromHMONITOR(monitor As IntPtr, ByRef count As UInteger) As <MarshalAs(UnmanagedType.Bool)> Boolean
        End Function

        <DllImport("dxva2", SetLastError:=True)> Private Function GetPhysicalMonitorsFromHMONITOR(monitor As IntPtr, count As UInteger, <Out> ByVal physical() As PHYSICAL_MONITOR) As <MarshalAs(UnmanagedType.Bool)> Boolean
        End Function

        <DllImport("dxva2", SetLastError:=True)> Private Function SetVCPFeature(monitor As IntPtr, code As Byte, value As UInteger) As <MarshalAs(UnmanagedType.Bool)> Boolean
        End Function

        <DllImport("dxva2", SetLastError:=True)> Private Function DestroyPhysicalMonitor(monitor As IntPtr) As <MarshalAs(UnmanagedType.Bool)> Boolean
        End Function

        ''' <summary>The user's Downloads folder (rule 26): the shell's known folder, not a guessed path under the profile.</summary>
        <DllImport("shell32", SetLastError:=False, CharSet:=CharSet.Unicode)>
        Private Function SHGetKnownFolderPath(<MarshalAs(UnmanagedType.LPStruct)> rfid As Guid,
                                               dwFlags As UInteger, hToken As IntPtr, ByRef ppszPath As IntPtr) As Integer
        End Function

        <ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")>
        Private Class MMDeviceEnumerator
        End Class

        <ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)>
        Private Interface IMMDeviceEnumerator
            <PreserveSig> Function EnumAudioEndpoints(dataFlow As Integer, stateMask As Integer, ByRef devices As IntPtr) As Integer
            <PreserveSig> Function GetDefaultAudioEndpoint(dataFlow As Integer, role As Integer, <Out> ByRef device As IMMDevice) As Integer
            <PreserveSig> Function GetDevice(<MarshalAs(UnmanagedType.LPWStr)> id As String, ByRef device As IntPtr) As Integer
            <PreserveSig> Function RegisterEndpointNotificationCallback(callback As IntPtr) As Integer
            <PreserveSig> Function UnregisterEndpointNotificationCallback(callback As IntPtr) As Integer
        End Interface

        <ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)>
        Private Interface IMMDevice
            <PreserveSig> Function Activate(ByRef riid As Guid, clsCtx As Integer, activationParams As IntPtr, ByRef pointer As IntPtr) As Integer
            <PreserveSig> Function OpenPropertyStore(stgm As Integer, ByRef store As IntPtr) As Integer
            <PreserveSig> Function GetId(<MarshalAs(UnmanagedType.LPWStr)> ByRef id As String) As Integer
            <PreserveSig> Function GetState(ByRef state As Integer) As Integer
        End Interface

        ''' <summary>IAudioEndpointVolume, vtable order preserved (Register.., Unregister.., channel counts, level,
        ''' level-scalar, mute, step info, steps, hardware support, range).</summary>
        <ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)>
        Private Interface IAudioEndpointVolume
            <PreserveSig> Function RegisterControlChangeCallback(callback As IntPtr) As Integer
            <PreserveSig> Function UnregisterControlChangeCallback(callback As IntPtr) As Integer
            <PreserveSig> Function GetChannelCount(ByRef count As Integer) As Integer
            <PreserveSig> Function SetMasterVolumeLevel(level As Single, context As IntPtr) As Integer
            <PreserveSig> Function SetMasterVolumeLevelScalar(level As Single, context As IntPtr) As Integer
            <PreserveSig> Function GetMasterVolumeLevel(ByRef level As Single) As Integer
            <PreserveSig> Function GetMasterVolumeLevelScalar(ByRef level As Single) As Integer
            <PreserveSig> Function SetChannelVolumeLevel(channel As Integer, level As Single, context As IntPtr) As Integer
            <PreserveSig> Function SetChannelVolumeLevelScalar(channel As Integer, level As Single, context As IntPtr) As Integer
            <PreserveSig> Function GetChannelVolumeLevel(channel As Integer, ByRef level As Single) As Integer
            <PreserveSig> Function GetChannelVolumeLevelScalar(channel As Integer, ByRef level As Single) As Integer
            <PreserveSig> Function SetMute(<MarshalAs(UnmanagedType.Bool)> mute As Boolean, context As IntPtr) As Integer
            <PreserveSig> Function GetMute(<MarshalAs(UnmanagedType.Bool)> ByRef mute As Boolean) As Integer
            <PreserveSig> Function GetVolumeStepInfo(ByRef [step] As Integer, ByRef stepCount As Integer) As Integer
            <PreserveSig> Function VolumeStepUp(context As IntPtr) As Integer
            <PreserveSig> Function VolumeStepDown(context As IntPtr) As Integer
            <PreserveSig> Function QueryHardwareSupport(ByRef support As Integer) As Integer
            <PreserveSig> Function GetVolumeRange(ByRef min As Single, ByRef max As Single, ByRef increment As Single) As Integer
        End Interface

    End Module

    ''' <summary>The find-my-device chime of `device ring` (rule 19): the system's exclamation sound, repeated until the
    ''' seconds are over or StopAll runs. Fire and forget; at most one chime plays per process.</summary>
    Friend NotInheritable Class DeviceChime

        Private Sub New()
        End Sub

        Private Shared ReadOnly Gate As New Object()
        Private Shared _cts As CancellationTokenSource

        Friend Shared Sub Play(duration As TimeSpan)
            StopAll()
            Dim cts As New CancellationTokenSource()
            SyncLock Gate
                _cts = cts
            End SyncLock
            Dim token As CancellationToken = cts.Token
            Task.Run(
                Async Function()
                    Dim until As Long = Environment.TickCount64 + CLng(duration.TotalMilliseconds)
                    Do
                        System.Media.SystemSounds.Exclamation.Play()
                        Await Task.Delay(700, token).ConfigureAwait(False)
                    Loop While Environment.TickCount64 < until
                End Function)
        End Sub

        Friend Shared Sub StopAll()
            SyncLock Gate
                If _cts IsNot Nothing Then
                    _cts.Cancel()
                    _cts.Dispose()
                    _cts = Nothing
                End If
            End SyncLock
        End Sub

    End Class

End Namespace

#End If
