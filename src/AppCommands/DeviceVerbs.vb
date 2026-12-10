#If Not NETFRAMEWORK Then
Option Strict On
Option Explicit On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Globalization
Imports System.Runtime.InteropServices
Imports System.Threading
Imports System.Threading.Tasks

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

        Public Sub New(program As String, post As Action(Of Action), surface As IDeviceVerbSurface, powerGuard As IRemoteControlPowerGuard,
                       Optional filesFolder As Func(Of String) = Nothing)
            Me.Program = If(program, String.Empty)
            Me.Post = post
            Me.Surface = surface
            Me.PowerGuard = powerGuard
            Me.FilesFolder = filesFolder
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

        Friend Shared Sub Unregister(host As DeviceVerbHost)
            SyncLock Gate
                If Object.ReferenceEquals(_current, host) Then _current = Nothing
            End SyncLock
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
        ''' line passes the program's own name.</summary>
        Friend Async Function RunAsync(parsed As ParsedCommand, asker As String, ct As CancellationToken) As Task(Of CommandResponse)
            If parsed Is Nothing OrElse parsed.Spec Is Nothing Then
                Return CommandResponse.ForReason(String.Empty, CommandReasons.UnknownVerb, AppCommandsText.ForReason(CommandReasons.UnknownVerb))
            End If
            ct.ThrowIfCancellationRequested()
            Dim host As DeviceVerbHost = DeviceVerbHosts.Current()
            Dim request As New CommandRequest With {.Command = parsed.Spec.Name, .RequestId = "device", .WorkingDir = String.Empty}
            Dim name As String = parsed.Spec.Name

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
                    Return CommandResponse.ForReason(request.RequestId, CommandReasons.PowerCancelled, Localization.T("Отменено на этом устройстве."))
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
                    Return RunShutdown(request, restart:=True)
                Case "device shutdown"
                    Return RunShutdown(request, restart:=False)
                Case "device exec"
                    Return Await RunExecAsync(request, parsed, ct).ConfigureAwait(False)
                Case Else
                    Return CommandResponse.ForReason(request.RequestId, CommandReasons.UnknownVerb, AppCommandsText.ForReason(CommandReasons.UnknownVerb))
            End Select
        End Function

        Private Function BadValue(request As CommandRequest, optionName As String) As CommandResponse
            Return CommandResponse.ForReason(request.RequestId, CommandReasons.BadArgument, Localization.TF("Недопустимое значение параметра «{0}».", optionName))
        End Function

        Private Function FailedOs(request As CommandRequest) As CommandResponse
            Return CommandResponse.ForReason(request.RequestId, CommandReasons.OperationFailed, Localization.T("Команда не выполнена."))
        End Function

        ''' <summary>Reads --delay-seconds: a whole number 0 to 600 (REMOTE-CONTROL rule 22).</summary>
        Private Function TryReadDelay(parsed As ParsedCommand, ByRef delaySeconds As Integer) As Boolean
            delaySeconds = 0
            Dim value As String = parsed.Value("delay-seconds")
            If String.IsNullOrEmpty(value) Then Return True
            Return RemotePowerCountdown.TryReadDelaySeconds(value, delaySeconds)
        End Function

        ' ---- the verbs -------------------------------------------------------------------------

        Private Function RunStatus(request As CommandRequest) As CommandResponse
            Dim data As New JsonObject()
            Dim power As System.Windows.Forms.PowerStatus = System.Windows.Forms.SystemInformation.PowerStatus
            data.Add("onBattery", power.PowerLineStatus = System.Windows.Forms.PowerLineStatus.Offline)
            Dim percent As Integer = -1
            If power.BatteryChargeStatus <> System.Windows.Forms.BatteryChargeStatus.NoSystemBattery Then
                percent = CInt(Math.Round(power.BatteryLifePercent * 100.0))
            End If
            data.Add("batteryPercent", percent)
            data.Add("charging", (power.BatteryChargeStatus And System.Windows.Forms.BatteryChargeStatus.Charging) = System.Windows.Forms.BatteryChargeStatus.Charging)
            data.Add("uptimeSeconds", CInt(Environment.TickCount64 \ 1000L))
            data.Add("idleSeconds", CInt(LastInputIdleMs() \ 1000L))
            data.Add("screenOn", ScreenOn())
            data.Add("locked", DesktopLocked())
            Dim level As Integer = -1
            Dim muted As Boolean = False
            If Not TryReadVolume(level, muted) Then level = -1
            data.Add("volumePercent", level)
            data.Add("muted", muted)
            data.Add("keepAwake", KeepAwakeOn)
            Return CommandResponse.Done(request.RequestId, Localization.T("Команда выполнена."), data)
        End Function

        Private Function RunVolumeGet(request As CommandRequest) As CommandResponse
            Dim level As Integer = -1
            Dim muted As Boolean = False
            If Not TryReadVolume(level, muted) Then Return FailedOs(request)
            Return VolumeAnswer(request, level, muted)
        End Function

        Private Function VolumeAnswer(request As CommandRequest, level As Integer, muted As Boolean) As CommandResponse
            Dim data As New JsonObject()
            data.Add("level", level)
            data.Add("muted", muted)
            Return CommandResponse.Done(request.RequestId, Localization.T("Команда выполнена."), data)
        End Function

        Private Function RunVolumeSet(request As CommandRequest, parsed As ParsedCommand) As CommandResponse
            Dim endpoint As IAudioEndpointVolume = Nothing
            If Not TryOpenMasterVolume(endpoint) Then Return FailedOs(request)
            Try
                If parsed.Has("mute") Then
                    If endpoint.SetMute(parsed.Flag("mute"), IntPtr.Zero) <> 0 Then Return FailedOs(request)
                End If
                If parsed.Has("level") Then
                    Dim level As Integer
                    If Not TryReadPercent(parsed.Value("level"), level) Then Return BadValue(request, "level")
                    If endpoint.SetMasterVolumeLevelScalar(level / 100.0F, IntPtr.Zero) <> 0 Then Return FailedOs(request)
                ElseIf parsed.Has("delta") Then
                    Dim delta As Integer
                    If Not TryReadDelta(parsed.Value("delta"), delta) Then Return BadValue(request, "delta")
                    Dim current As Single
                    If endpoint.GetMasterVolumeLevelScalar(current) <> 0 Then Return FailedOs(request)
                    Dim level As Integer = Math.Max(0, Math.Min(100, CInt(Math.Round(current * 100.0F)) + delta))
                    If endpoint.SetMasterVolumeLevelScalar(level / 100.0F, IntPtr.Zero) <> 0 Then Return FailedOs(request)
                End If
                Dim levelNow As Integer = -1
                Dim mutedNow As Boolean = False
                If Not TryReadVolume(endpoint, levelNow, mutedNow) Then Return FailedOs(request)
                Return VolumeAnswer(request, levelNow, mutedNow)
            Finally
                Marshal.ReleaseComObject(endpoint)
            End Try
        End Function

        Private Function RunMediaControl(request As CommandRequest, parsed As ParsedCommand) As CommandResponse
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
            Return CommandResponse.Done(request.RequestId, Localization.T("Команда выполнена."))
        End Function

        Private Function RunLock(request As CommandRequest) As CommandResponse
            If Not LockWorkStation() Then Return FailedOs(request)
            Return CommandResponse.Done(request.RequestId, Localization.T("Команда выполнена."))
        End Function

        Private Function RunScreenOff(request As CommandRequest) As CommandResponse
            SendMessageTimeout(HWND_BROADCAST, WM_SYSCOMMAND, CType(SC_MONITORPOWER, IntPtr), CType(2, IntPtr),
                               SMTO_ABORTIFHUNG, 2000UI, Nothing)
            _screenOffByUs = True
            Return CommandResponse.Done(request.RequestId, Localization.T("Команда выполнена."))
        End Function

        Private Function RunKeepAwake(request As CommandRequest, parsed As ParsedCommand) As CommandResponse
            Dim enabled As Boolean = parsed.Flag("enabled")
            Dim minutes As Integer = 0
            Dim minutesText As String = parsed.Value("minutes")
            If Not String.IsNullOrEmpty(minutesText) AndAlso
               (Not Integer.TryParse(minutesText, NumberStyles.Integer, CultureInfo.InvariantCulture, minutes) OrElse
                (enabled AndAlso (minutes < 1 OrElse minutes > 1440))) Then
                Return BadValue(request, "minutes")
            End If
            SetKeepAwake(enabled, minutes)
            Dim data As New JsonObject()
            data.Add("keepAwake", KeepAwakeOn)
            Return CommandResponse.Done(request.RequestId, Localization.T("Команда выполнена."), data)
        End Function

        Private Function RunBrightness(request As CommandRequest, parsed As ParsedCommand) As CommandResponse
            Dim level As Integer
            If Not TryReadPercent(parsed.Value("level"), level) Then Return BadValue(request, "level")
            If Not SetBrightnessOverDdc(level) Then Return FailedOs(request)
            Return CommandResponse.Done(request.RequestId, Localization.T("Команда выполнена."))
        End Function

        Private Function RunNotify(request As CommandRequest, parsed As ParsedCommand, host As DeviceVerbHost) As CommandResponse
            If host Is Nothing OrElse host.Surface Is Nothing Then Return FailedOs(request)
            Dim title As String = TruncateTo(parsed.Value("title"), 200)
            If String.IsNullOrEmpty(title) Then Return BadValue(request, "title")
            Dim text As String = TruncateTo(parsed.Value("text"), 500)
            Dim sound As Boolean = parsed.Flag("sound")
            Dim poster As Action(Of Action) = If(host.Post, DirectCast(Sub(action) action(), Action(Of Action)))
            poster.Invoke(Sub() host.Surface.Notify(title, text, sound))
            Return CommandResponse.Done(request.RequestId, Localization.T("Команда выполнена."))
        End Function

        Private Function RunRing(request As CommandRequest, parsed As ParsedCommand, host As DeviceVerbHost) As CommandResponse
            If host Is Nothing OrElse host.Surface Is Nothing Then Return FailedOs(request)
            If parsed.Flag("stop") Then
                host.Surface.Ring(0, True)
                Return CommandResponse.Done(request.RequestId, Localization.T("Команда выполнена."))
            End If
            Dim seconds As Integer = 5
            Dim secondsText As String = parsed.Value("seconds")
            If Not String.IsNullOrEmpty(secondsText) AndAlso
               (Not Integer.TryParse(secondsText, NumberStyles.Integer, CultureInfo.InvariantCulture, seconds) OrElse
                seconds < 5 OrElse seconds > 60) Then
                Return BadValue(request, "seconds")
            End If
            host.Surface.Ring(seconds, False)
            Return CommandResponse.Done(request.RequestId, Localization.T("Команда выполнена."))
        End Function

        Private Function RunSuspend(request As CommandRequest, hibernate As Boolean) As CommandResponse
            Dim state As System.Windows.Forms.PowerState = If(hibernate, System.Windows.Forms.PowerState.Hibernate, System.Windows.Forms.PowerState.Suspend)
            If Not System.Windows.Forms.Application.SetSuspendState(state, False, False) Then
                Return FailedOs(request)
            End If
            Return CommandResponse.Done(request.RequestId, Localization.T("Команда выполнена."))
        End Function

        ''' <summary>Rule 22: answers done with data {cancelled: true..false} - false when no countdown stood.</summary>
        Private Function RunPowerCancel(request As CommandRequest) As CommandResponse
            Dim cancelled As Boolean = RemotePowerPending.Cancel()
            Dim data As New JsonObject()
            data.Add("cancelled", cancelled)
            Return CommandResponse.Done(request.RequestId, Localization.T("Команда выполнена."), data)
        End Function

        ''' <summary>A non-forced restart or shutdown: the OS closes the session, and a program with unsaved work stops
        ''' it (canon invariant 9; nothing is force-killed). The countdown of rule 22 has already been waited out.</summary>
        Private Function RunShutdown(request As CommandRequest, restart As Boolean) As CommandResponse
            Dim message As String = If(restart, "This device restarts.", "This device shuts down.")
            If Not InitiateSystemShutdownEx(Nothing, message, 0, False, restart) Then Return FailedOs(request)
            Return CommandResponse.Done(request.RequestId, Localization.T("Команда выполнена."))
        End Function

        ' ---- the two 0.12 verbs (rules 26 and 27, FMSWIN-0630) -------------------------------------------------

        ''' <summary>Rule 26: one GDI capture of the whole virtual screen, saved as one PNG into the received-files folder
        ''' under the product's own capture-time name. The answer carries the absolute path and no image byte (rule 5's bound
        ''' is normative); a capture the OS refuses answers failed with the verb's own message and captures nothing.</summary>
        Private Function RunScreenshot(request As CommandRequest, host As DeviceVerbHost) As CommandResponse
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
            Dim data As New JsonObject()
            data.Add("path", System.IO.Path.GetFullPath(path))
            Return CommandResponse.Done(request.RequestId, Localization.T("Команда выполнена."), data)
        End Function

        ''' <summary>Rule 27: one command in cmd.exe as this program's own user, never elevated - an elevated process
        ''' refuses the request as it refuses every remote verb, and a command that needs elevation fails with its own exit.
        ''' cmd.exe runs with /d, so no AutoRun script of the registry runs with it: the controller's command is the only text
        ''' that runs. stdout and stderr are combined and cut to rule 5's 65536-byte bound (truncated: true when it was cut);
        ''' past --timeout the command is stopped and the verb fails with reason timeout (exit 2).</summary>
        Private Async Function RunExecAsync(request As CommandRequest, parsed As ParsedCommand, ct As CancellationToken) As Task(Of CommandResponse)
            If SingleInstanceProtocol.IsProcessElevated() Then
                Return CommandResponse.ForReason(request.RequestId, CommandReasons.Elevation, AppCommandsText.ForReason(CommandReasons.Elevation))
            End If
            Dim command As String = Nothing
            If Not DeviceVerbModel.TryReadExecCommand(parsed.Value("command"), command) Then Return BadValue(request, "command")
            Dim timeoutSeconds As Integer
            If Not DeviceVerbModel.TryReadExecTimeout(parsed.Value("timeout"), timeoutSeconds) Then Return BadValue(request, "timeout")

            Dim psi As New System.Diagnostics.ProcessStartInfo("cmd.exe", "/d /c " & command) With {
                .UseShellExecute = False,
                .CreateNoWindow = True,
                .RedirectStandardOutput = True,
                .RedirectStandardError = True}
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
                        Return CommandResponse.ForReason(request.RequestId, CommandReasons.Timeout, AppCommandsText.ForReason(CommandReasons.Timeout))
                    End If
                    Dim exitCode As Integer = shell.ExitCode
                    Dim cut As String = Nothing
                    Dim truncated As Boolean = DeviceVerbModel.CutToBytes(Await stdoutTask.ConfigureAwait(False) & Await stderrTask.ConfigureAwait(False),
                                                                          RemoteControlLimits.PayloadMaxBytes, cut)
                    Dim data As New JsonObject()
                    data.Add("exit", exitCode)
                    data.Add("output", cut)
                    Dim answer As CommandResponse = CommandResponse.Done(request.RequestId, Localization.T("Команда выполнена."), data)
                    answer.Truncated = truncated
                    Return answer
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
            Dim info As New LASTINPUTINFO With {.cbSize = CUShort(Marshal.SizeOf(GetType(LASTINPUTINFO)))}
            If Not GetLastInputInfo(info) Then Return 0L
            Dim idle As Long = Environment.TickCount64 - CLng(info.dwTime)
            If idle < 0L Then idle += 4294967296L
            Return Math.Max(0L, idle)
        End Function

        ' ---- keep-awake (SetThreadExecutionState holds only while its thread lives, so a thread of our own holds it) ----

        Private ReadOnly KeepAwakeGate As New Object()
        Private _keepAwakeOn As Boolean
        Private _keepAwakeStop As Boolean
        Private _keepAwakeThread As Thread

        Private ReadOnly Property KeepAwakeOn As Boolean
            Get
                SyncLock KeepAwakeGate
                    Return _keepAwakeOn
                End SyncLock
            End Get
        End Property

        Private Sub SetKeepAwake(enabled As Boolean, minutes As Integer)
            SyncLock KeepAwakeGate
                If _keepAwakeOn Then _keepAwakeStop = True
                If Not enabled Then
                    _keepAwakeOn = False
                    Return
                End If
                _keepAwakeOn = True
                _keepAwakeStop = False
                Dim untilTick As Long = 0L
                If minutes > 0 Then untilTick = Environment.TickCount64 + CLng(minutes) * 60000L
                Dim thread As New Thread(AddressOf KeepAwakeLoop) With {.IsBackground = True, .Name = "fms-device-keep-awake"}
                _keepAwakeThread = thread
                thread.Start(untilTick)
            End SyncLock
        End Sub

        Private Sub KeepAwakeLoop(state As Object)
            Dim untilTick As Long = CLng(state)
            NativeSetThreadExecutionState(ES_CONTINUOUS Or ES_DISPLAY_REQUIRED Or ES_SYSTEM_REQUIRED)
            Do
                SyncLock KeepAwakeGate
                    If Not _keepAwakeOn OrElse _keepAwakeStop Then Exit Do
                End SyncLock
                If untilTick > 0L AndAlso Environment.TickCount64 >= untilTick Then Exit Do
                Thread.Sleep(15000)
            Loop
            NativeSetThreadExecutionState(ES_CONTINUOUS)
            SyncLock KeepAwakeGate
                If _keepAwakeThread Is Thread.CurrentThread Then _keepAwakeThread = Nothing
                _keepAwakeStop = False
            End SyncLock
        End Sub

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
                If device.Activate(GetType(IAudioEndpointVolume).GUID, CLSCTX_ALL, IntPtr.Zero, pointer) <> 0 OrElse pointer = IntPtr.Zero Then Return False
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

        Private Const MONITOR_DEFAULTTOPRIMARY As Integer = 1
        Private Const VCP_BRIGHTNESS As Byte = &H10
        Private Const CLSCTX_ALL As Integer = &H17

        Private Const eRender As Integer = 0
        Private Const eConsole As Integer = 0

        <StructLayout(LayoutKind.Sequential)>
        Private Structure LASTINPUTINFO
            Public cbSize As UShort
            Public dwTime As UInteger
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
                                                         <MarshalAs(UnmanagedType.Bool)> restartAfterShutdown As Boolean) As <MarshalAs(UnmanagedType.Bool)> Boolean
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

        <ComImport, Guid("A95664D2-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)>
        Private Interface IMMDeviceEnumerator
            <PreserveSig> Function EnumAudioEndpoints(dataFlow As Integer, stateMask As Integer, ByRef devices As IntPtr) As Integer
            <PreserveSig> Function GetDefaultAudioEndpoint(dataFlow As Integer, role As Integer, <Out> ByRef device As IMMDevice) As Integer
            <PreserveSig> Function GetDevice(<MarshalAs(UnmanagedType.LPWStr)> id As String, ByRef device As IntPtr) As Integer
            <PreserveSig> Function RegisterEndpointNotificationCallback(callback As IntPtr) As Integer
            <PreserveSig> Function UnregisterEndpointNotificationCallback(callback As IntPtr) As Integer
        End Interface

        <ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)>
        Private Interface IMMDevice
            <PreserveSig> Function Activate(riid As Guid, clsCtx As Integer, activationParams As IntPtr, ByRef pointer As IntPtr) As Integer
            <PreserveSig> Function OpenPropertyStore(stgm As Integer, ByRef store As IntPtr) As Integer
            <PreserveSig> Function GetId(<MarshalAs(UnmanagedType.LPWStr)> ByRef id As String) As Integer
            <PreserveSig> Function GetState(ByRef state As Integer) As Integer
        End Interface

        ''' <summary>IAudioEndpointVolume, vtable order preserved (Register.., Unregister.., channel counts, level,
        ''' level-scalar, mute, step info, steps, hardware support, range).</summary>
        <ComImport, Guid("5CDF2C82-841E-4546-9722-0CF740FA4693"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)>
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

