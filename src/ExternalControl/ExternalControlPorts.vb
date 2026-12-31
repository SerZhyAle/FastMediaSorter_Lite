#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows.Forms

' FMSWIN-0387 P2: everything the External control window takes from the program that opens it (WINDOW.md section 4), as plain delegates and
' small immutable values. The window file names neither the viewer's host nor the Share Manager's agent, neither the viewer's dialog layer
' nor the Share Manager's question box, neither registry: each program fills one ExternalControlPorts and calls ExternalControlForm.ShowOrActivate.
' The viewer fills it in src\ExternalControlViewerHost.vb, the Share Manager in Forms\ExternalControlLauncher.vb.
'
' Whole-file "#If Not NETFRAMEWORK": the feature is not in the x86 fallback, and no net48 project lists this file.
'
' The open requests of T2 (ExternalControlPendingRequest, IExternalControlPending) and their registry live in ExternalControlPendingList.vb
' (phase P3): that file is pure, so the facts of Lite.Tests link it without this one.

' The two small values the ports carry, ExternalControlController and ExternalControlEntry, live in ExternalControlEntries.vb (FMSWIN-0402
' 13-C3): ExternalControlModel.vb names them, and that file is pure, so Lite.Tests links it without this one.

''' <summary>The ports of <see cref="ExternalControlForm"/>. Required: <see cref="Switch"/>, <see cref="Entries"/>, <see cref="ReadLog"/>. Every other
''' member may stay Nothing and the part of the window that needs it is simply absent (no action button, no T2, no T4 lines, bounds not kept).</summary>
Friend NotInheritable Class ExternalControlPorts

    ''' <summary>The program's own switch (rule 8). The window writes it only through <c>SetByPerson</c> and listens to <c>Changed</c>.</summary>
    Public Property Switch As ExchangeRegistryCommandSwitch

    ''' <summary>The program's local-only target access mode store (REMOTE-CONTROL 0.29 rule 32).</summary>
    Public Property AccessMode As IExchangeAccessModeStore

    ''' <summary>True while the program is in personal mode and holds a linked circle: it then accepts commands from the linked
    ''' devices whatever the switch says (REMOTE-CONTROL rules 8 and 32). Nothing reads as False.</summary>
    Public Property PersonalLinked As Func(Of Boolean)

    ''' <summary>The entries of the program now, in the order they were added. Called on a worker thread.</summary>
    Public Property Entries As Func(Of IReadOnlyList(Of ExternalControlEntry))

    ''' <summary>The program's remote verbs (the entries of its manifest that carry <c>remote</c>, rule 7), for T3's class rows and T4.</summary>
    Public Property Verbs As Func(Of IReadOnlyList(Of RemoteControlVerbInfo))

    ''' <summary>A verb's summary in the product's words (<c>RemoteConsentPrompt.VerbWords</c>); Nothing shows the verb name.</summary>
    Public Property VerbSummary As Func(Of String, String)

    ''' <summary>At most the last <c>count</c> lines of the person's log across the entries, oldest first (fewer when the log is shorter). The window asks for 200 lines
    ''' for the recent-commands group and up to 5000 for the log window; a host never has to return more than the count it was given.</summary>
    Public Property ReadLog As Func(Of Integer, IReadOnlyList(Of String))

    ''' <summary>T1 action <c>open-exchange</c>: opens the program's Settings page that holds the exchange connection. Nothing hides the button.</summary>
    Public Property OpenExchangeSettings As Action

    ''' <summary>T1 action <c>sign-in</c>: leads the person to signing in again. Nothing hides the button.</summary>
    Public Property SignIn As Action

    ''' <summary>The open requests for T2 (phase P3). Nothing: T2 never shows.</summary>
    Public Property Pending As IExternalControlPending

    ''' <summary>The remembered rectangle as text (the window writes and reads its own format); empty or Nothing when there is none.</summary>
    Public Property LoadBounds As Func(Of String)

    ''' <summary>Keeps the rectangle text the window hands over.</summary>
    Public Property SaveBounds As Action(Of String)

    ''' <summary>The program's question window: shows the spec over the owner and returns the index of the answer (Escape gives the spec's
    ''' cancel index). Required for choosing <c>always</c>; without it that choice is refused.</summary>
    Public Property Ask As Func(Of IWin32Window, AskSpec, Integer)

    ''' <summary>How the program shows a non-modal window (the viewer goes through its dialog layer so that the window opens in the viewer's
    ''' band). Nothing: <c>Show(owner)</c>.</summary>
    Public Property ShowWindow As Action(Of Form, IWin32Window)

    ''' <summary>FMSWIN-0625 (WINDOW.md C1 to C3): the controller role's run-time - the ONE object per program, assigned by the
    ''' same host that fills the target ports above. Nothing: the window shows its target half alone.</summary>
    Public Property Controller As ExternalControlControllerHost

    ''' <summary>WINDOW.md 0.20 section 4: remembered last active view key (<c>view-control</c> or <c>view-this</c>).</summary>
    Public Property LoadLastView As Func(Of String)

    ''' <summary>WINDOW.md 0.20 section 4: persists the last active view key locally (never exchanged).</summary>
    Public Property SaveLastView As Action(Of String)

    ''' <summary>WINDOW.md 0.20 section 2 item 5: True when opened by turning on the listening switch from Settings.</summary>
    Public Property OpenedFromSwitchOn As Func(Of Boolean)

    ''' <summary>Maps known device ids from <paramref name="ports"/> (controllers and targets) to item CX program display names for T5 log rows (DEVICE-EXCHANGE item JA, DN-3).</summary>
    Friend Shared Function DeviceProgramsById(ports As ExternalControlPorts) As IReadOnlyDictionary(Of String, String)
        Dim map As New Dictionary(Of String, String)(StringComparer.Ordinal)
        If ports Is Nothing Then Return map
        If ports.Entries IsNot Nothing Then
            Dim entries As IReadOnlyList(Of ExternalControlEntry) = Nothing
            Try
                entries = ports.Entries.Invoke()
            Catch ex As Exception When Not TypeOf ex Is OutOfMemoryException
            End Try
            If entries IsNot Nothing Then
                For Each entry As ExternalControlEntry In entries
                    If entry Is Nothing OrElse entry.Controllers Is Nothing Then Continue For
                    Dim controllers As IReadOnlyList(Of ExternalControlController) = Nothing
                    Try
                        controllers = entry.Controllers.Invoke()
                    Catch ex As Exception When Not TypeOf ex Is OutOfMemoryException
                    End Try
                    If controllers Is Nothing Then Continue For
                    For Each ctl As ExternalControlController In controllers
                        If ctl Is Nothing OrElse String.IsNullOrEmpty(ctl.DeviceId) Then Continue For
                        Dim label As String = ExternalControlWords.ProgramDisplayName(ctl.Program)
                        If label.Length > 0 Then map(ctl.DeviceId) = label
                    Next
                Next
            End If
        End If
        If ports.Controller IsNot Nothing Then
            For Each target As RemoteControlTargetDevice In ports.Controller.DevicesNow()
                If target Is Nothing OrElse String.IsNullOrEmpty(target.DeviceId) Then Continue For
                Dim label As String = ExternalControlWords.ProgramDisplayName(target.ProgramName)
                If label.Length > 0 AndAlso Not map.ContainsKey(target.DeviceId) Then map(target.DeviceId) = label
            Next
        End If
        Return map
    End Function

    Public Overrides Function ToString() As String
        Return NameOf(ExternalControlPorts)
    End Function

End Class

''' <summary>FMSWIN-0625 (WINDOW.md C1 to C3, REMOTE-CONTROL 0.11 rules 13, 14, 22 and 24): the controller role's run-time - the
''' ONE object per program that owns the chosen device, the cached `commands` answers (rule 14), the argument fields of C2, the
''' answers shown under the verbs, the sent-commands record of C3 and the send flow with the wait of rules 13, 22 and 24. Pure
''' state and pure reads: the carriers are handed in by the host program (the server carrier of the session whose directory lists
''' the device, the Share Manager's Drive carrier), the words are the window's, and nothing here names a window, a registry or the
''' network. Guarded by one gate; every member may be called from any thread.</summary>
Friend NotInheritable Class ExternalControlControllerHost

    ''' <summary>The C3 record keeps as many lines as T5 does (WINDOW.md section 4: the line shape of T5).</summary>
    Private Const SentLimit As Integer = ExternalControlModel.RecentLineLimit

    Private Const CommandsVerb As String = "commands"
    Private Const StatusVerb As String = "device status"
    Private Const DelayArg As String = "delay-seconds"

    Private ReadOnly _gate As New Object()
    Private ReadOnly _cache As New RemoteControlCommandsCache()
    Private ReadOnly _loaded As New Dictionary(Of String, RemoteControlOfferedManifest)(StringComparer.Ordinal)
    Private ReadOnly _lastVersion As New Dictionary(Of String, String)(StringComparer.Ordinal)
    Private ReadOnly _argTexts As New Dictionary(Of String, String)(StringComparer.Ordinal)
    Private ReadOnly _answers As New Dictionary(Of String, RemoteControlSendOutcome)(StringComparer.Ordinal)
    Private ReadOnly _sent As New List(Of RemoteControlSentCommand)
    Private ReadOnly _statusLines As New Dictionary(Of String, String)(StringComparer.Ordinal)
    Private ReadOnly _groupAsks As New Dictionary(Of String, Integer)(StringComparer.Ordinal)
    Private ReadOnly _groupAnswers As New Dictionary(Of String, RemoteControlSendOutcome)(StringComparer.Ordinal)
    Private ReadOnly _groupLastVerbs As New Dictionary(Of String, String)(StringComparer.Ordinal)
    Private ReadOnly _listData As New Dictionary(Of String, String)(StringComparer.Ordinal)
    Private ReadOnly _statusReady As New Dictionary(Of String, Boolean?)(StringComparer.Ordinal)
    Private ReadOnly _exchangeStates As New Dictionary(Of String, String)(StringComparer.Ordinal)
    Private ReadOnly _deviceReadings As New Dictionary(Of String, ExternalControlDeviceReadings)(StringComparer.Ordinal)
    Private ReadOnly _brightnessValues As New Dictionary(Of String, Integer)(StringComparer.Ordinal)
    Private ReadOnly _powerUntilUtc As New Dictionary(Of String, DateTimeOffset)(StringComparer.Ordinal)
    Private ReadOnly _autoStateAsked As New HashSet(Of String)(StringComparer.Ordinal)
    Private _chosen As RemoteControlTargetDevice
    Private _manifest As RemoteControlOfferedManifest
    Private _expandedVerb As String = String.Empty
    Private _showMoreArgs As Boolean
    Private _initialPickTried As Boolean
    Private _requestCounter As Long
    Private _asksRunning As Integer

    ''' <summary>C1: the devices of the account that declare command-v1, each with the transport that reaches it (rule 14).
    ''' Nothing: no controller half is wired and the window shows none of it.</summary>
    Public Property Devices As Func(Of IReadOnlyList(Of RemoteControlTargetDevice))

    ''' <summary>C2: the carrier that carries one ask to its device (the server carrier of the session whose directory lists it;
    ''' the Share Manager's Drive carrier for a device the server does not reach, rules 23 to 25). Nothing or a Nothing answer:
    ''' the ask ends in the controller's own timeout verdict (rule 13) - the outcome not proven, never done.</summary>
    Public Property CarrierOf As Func(Of RemoteControlTargetDevice, IRemoteCommandCarrier)

    ''' <summary>C2: the Drive polling delay to expect for a device reached via GD, in minutes (rule 24, `waiting-gd`);
    ''' Nothing hides the Drive delay (the viewer holds no Drive channel).</summary>
    Public Property DriveDelayMinutes As Func(Of RemoteControlTargetDevice, Integer?)

    ''' <summary>Active UI language tag passed to <c>commands --lang &lt;tag&gt;</c> (REMOTE-CONTROL 0.20 rule 7).</summary>
    Public Property CurrentLanguage As Func(Of String) = Function() Localization.CurrentCode

    ''' <summary>Remembered C1 target device id (WINDOW.md 0.20 section 4 C1; never exchanged).</summary>
    Public Property LoadLastTargetId As Func(Of String)

    ''' <summary>Persists the picked C1 target device id locally (never exchanged).</summary>
    Public Property SaveLastTargetId As Action(Of String)

    ''' <summary>A line of words, never an id, a key or an argument.</summary>
    Public Property Log As Action(Of String) = Sub(line As String) Return

    ''' <summary>Raised when the controller state changed (a device picked, an ask ended) so the window can refresh. Any thread.</summary>
    Public Event Changed As EventHandler

    ''' <summary>How many asks (a send of C2, a `commands` ask) are running right now; the waiting line shows while one runs.</summary>
    Public ReadOnly Property AsksRunning As Integer
        Get
            SyncLock _gate
                Return _asksRunning
            End SyncLock
        End Get
    End Property

    ''' <summary>The C1 rows as the program lists them (rule 14); empty when no seam is wired or the read failed.</summary>
    Public Function DevicesNow() As IReadOnlyList(Of RemoteControlTargetDevice)
        Dim read As Func(Of IReadOnlyList(Of RemoteControlTargetDevice)) = Me.Devices
        If read Is Nothing Then Return Array.Empty(Of RemoteControlTargetDevice)()
        Try
            Return If(read.Invoke(), Array.Empty(Of RemoteControlTargetDevice)())
        Catch ex As Exception When Not TypeOf ex Is OutOfMemoryException
            Log.Invoke("External control: the device list could not be read (" & ex.GetType().Name & ")")
            Return Array.Empty(Of RemoteControlTargetDevice)()
        End Try
    End Function

    ''' <summary>Ensures an initial reachable C1 device (remembered or first reachable) is picked when the panel opens.</summary>
    Public Function EnsureInitialTargetPicked() As RemoteControlTargetDevice
        Dim existing As RemoteControlTargetDevice = ChosenDevice()
        If existing IsNot Nothing Then Return existing
        Dim shouldTry As Boolean = False
        SyncLock _gate
            If Not _initialPickTried Then
                _initialPickTried = True
                shouldTry = True
            End If
        End SyncLock
        If Not shouldTry Then Return Nothing
        Dim remembered As String = If(LoadLastTargetId Is Nothing, Nothing, LoadLastTargetId.Invoke())
        Dim targetId As String = ExternalControlPanelModel.ResolveInitialTarget(DevicesNow(), remembered)
        If Not String.IsNullOrEmpty(targetId) AndAlso Pick(targetId, savePick:=False) Then
            Dim ignore As Task = LoadCommandsAsync(CancellationToken.None)
        End If
        Return ChosenDevice()
    End Function

    ''' <summary>The device the person picked (C2); Nothing while none is picked.</summary>
    Public Function ChosenDevice() As RemoteControlTargetDevice
        SyncLock _gate
            Return _chosen
        End SyncLock
    End Function

    ''' <summary>Picks one reachable device of <see cref="DevicesNow"/> for C2 (WINDOW.md C1: unreachable devices cannot be picked).
    ''' False when the device is no longer listed or is unreachable; the pick resets transient fields of the device before it.</summary>
    Public Function Pick(deviceId As String) As Boolean
        Return Pick(deviceId, savePick:=True)
    End Function

    Private Function Pick(deviceId As String, savePick As Boolean) As Boolean
        Dim found As RemoteControlTargetDevice = Nothing
        For Each device As RemoteControlTargetDevice In DevicesNow()
            If String.Equals(device.DeviceId, If(deviceId, String.Empty), StringComparison.Ordinal) Then
                found = device
                Exit For
            End If
        Next
        If found IsNot Nothing AndAlso Not ExternalControlPanelModel.IsTargetReachable(found) Then
            Return False
        End If
        Dim langTag As String = ResolveLangTag()
        SyncLock _gate
            _chosen = found
            _manifest = Nothing
            _expandedVerb = String.Empty
            _showMoreArgs = False
            _argTexts.Clear()
            _answers.Clear()
            _groupAnswers.Clear()
            _groupLastVerbs.Clear()
            If found IsNot Nothing Then
                Dim version As String = Nothing
                Dim cached As RemoteControlOfferedManifest = Nothing
                If _lastVersion.TryGetValue(found.DeviceId, version) AndAlso
                   (_cache.TryGet(found.DeviceId, version, langTag, cached) OrElse _cache.TryGet(found.DeviceId, version, cached)) Then
                    _manifest = cached
                End If
            End If
        End SyncLock
        If savePick AndAlso found IsNot Nothing Then
            SaveLastTargetId?.Invoke(found.DeviceId)
        End If
        RaiseChanged()
        Return found IsNot Nothing
    End Function

    ''' <summary>The offered manifest of the chosen device as its last `commands` answer parsed it (rule 14); Nothing before the
    ''' first ask or after a new pick.</summary>
    Public Function OfferedManifest() As RemoteControlOfferedManifest
        SyncLock _gate
            Return _manifest
        End SyncLock
    End Function

    ''' <summary>Asks the chosen device its remote `commands` (rule 14, with <c>--lang</c> when advertised) unless cached for
    ''' deviceId + cliVersion + language. Sends <c>status</c>, <c>exchange status</c>, and <c>device status</c> for C1 auto-state
    ''' once loaded.</summary>
    Public Async Function LoadCommandsAsync(ct As CancellationToken, Optional forceRefresh As Boolean = False) As Task
        Dim device As RemoteControlTargetDevice = ChosenDevice()
        If device Is Nothing Then Return
        Dim langTag As String = ResolveLangTag()
        Dim knownSupportsLang As Boolean = False
        Dim cachedHit As RemoteControlOfferedManifest = Nothing
        SyncLock _gate
            Dim version As String = Nothing
            If Not forceRefresh AndAlso _lastVersion.TryGetValue(device.DeviceId, version) Then
                If _cache.TryGet(device.DeviceId, version, langTag, cachedHit) Then
                    _manifest = cachedHit
                ElseIf String.Equals(langTag, "en", StringComparison.OrdinalIgnoreCase) AndAlso _cache.TryGet(device.DeviceId, version, cachedHit) Then
                    _manifest = cachedHit
                End If
            End If
            Dim prior As RemoteControlOfferedManifest = Nothing
            If _loaded.TryGetValue(device.DeviceId, prior) AndAlso prior IsNot Nothing Then
                knownSupportsLang = prior.SupportsLang
            End If
        End SyncLock
        If Not forceRefresh AndAlso cachedHit IsNot Nothing Then
            RaiseChanged()
            Await LoadAutoStateIfNeededAsync(device, cachedHit, ct).ConfigureAwait(False)
            Return
        End If
        Dim initialVerb As New RemoteControlOfferedVerb(CommandsVerb, String.Empty, RemoteControlRisk.Safe, RemoteControlConfirm.Grant,
                                                        If(knownSupportsLang, New String() {"lang"}, Array.Empty(Of String)()), 0)
        Dim args As IReadOnlyDictionary(Of String, String) = If(knownSupportsLang,
                                                                New Dictionary(Of String, String)(StringComparer.Ordinal) From {{"lang", langTag}},
                                                                Nothing)
        Await SendWithArgsAsync(device, initialVerb, args, ct, recordInC3:=False, refreshOnNotPermitted:=False).ConfigureAwait(False)
        Dim loadedManifest As RemoteControlOfferedManifest = OfferedManifest()
        If loadedManifest IsNot Nothing AndAlso Not knownSupportsLang AndAlso loadedManifest.SupportsLang AndAlso
           Not String.Equals(langTag, "en", StringComparison.OrdinalIgnoreCase) Then
            Dim langVerb As New RemoteControlOfferedVerb(CommandsVerb, String.Empty, RemoteControlRisk.Safe, RemoteControlConfirm.Grant,
                                                         New String() {"lang"}, 0)
            Dim langArgs As New Dictionary(Of String, String)(StringComparer.Ordinal) From {{"lang", langTag}}
            Await SendWithArgsAsync(device, langVerb, langArgs, ct, recordInC3:=False, refreshOnNotPermitted:=False).ConfigureAwait(False)
            loadedManifest = OfferedManifest()
        End If
        If loadedManifest IsNot Nothing Then
            Await LoadAutoStateIfNeededAsync(device, loadedManifest, ct).ConfigureAwait(False)
        End If
    End Function

    Private Function ResolveLangTag() As String
        Dim raw As String = If(CurrentLanguage Is Nothing, Nothing, CurrentLanguage.Invoke())
        Return If(String.IsNullOrWhiteSpace(raw), "en", raw.Trim().ToLowerInvariant())
    End Function

    Private Async Function LoadAutoStateIfNeededAsync(device As RemoteControlTargetDevice, manifest As RemoteControlOfferedManifest, ct As CancellationToken) As Task
        If device Is Nothing OrElse manifest Is Nothing OrElse Not device.CanSeal Then Return
        Dim shouldQuery As Boolean = False
        SyncLock _gate
            If _autoStateAsked.Add(device.DeviceId) Then shouldQuery = True
        End SyncLock
        If Not shouldQuery Then Return
        For Each probeName As String In New String() {"status", "exchange status", StatusVerb, "device volume-get"}
            Dim verb As RemoteControlOfferedVerb = FindOfferedVerb(manifest, probeName)
            If verb Is Nothing Then Continue For
            If Not verb.IsAllowedHere Then Continue For
            If String.Equals(verb.RemoteAccess, "ask", StringComparison.Ordinal) OrElse verb.Confirm = RemoteControlConfirm.Device Then Continue For
            If String.Equals(probeName, "device volume-get", StringComparison.Ordinal) Then
                Dim alreadyVolume As Boolean = False
                SyncLock _gate
                    Dim r As ExternalControlDeviceReadings = Nothing
                    If _deviceReadings.TryGetValue(device.DeviceId, r) AndAlso r IsNot Nothing AndAlso r.VolumePercent.HasValue Then
                        alreadyVolume = True
                    End If
                End SyncLock
                If alreadyVolume Then Continue For
            End If
            Await SendWithArgsAsync(device, verb, Nothing, ct, recordInC3:=False, refreshOnNotPermitted:=False).ConfigureAwait(False)
        Next
    End Function

    Private Shared Function FindOfferedVerb(manifest As RemoteControlOfferedManifest, verbName As String) As RemoteControlOfferedVerb
        If manifest Is Nothing OrElse manifest.Verbs Is Nothing Then Return Nothing
        For Each v As RemoteControlOfferedVerb In manifest.Verbs
            If v IsNot Nothing AndAlso String.Equals(v.Name, verbName, StringComparison.Ordinal) Then Return v
        Next
        Return Nothing
    End Function

    ''' <summary>The currently open <c>..</c> verb name in C2, or empty.</summary>
    Public Function ExpandedVerb() As String
        SyncLock _gate
            Return _expandedVerb
        End SyncLock
    End Function

    ''' <summary>Opens or closes an inline <c>..</c> form in C2 (one command open at a time; resets <see cref="ShowMoreArgs"/>).</summary>
    Public Sub ToggleExpandedVerb(verbName As String)
        Dim nextVerb As String = If(verbName, String.Empty)
        SyncLock _gate
            If String.Equals(_expandedVerb, nextVerb, StringComparison.Ordinal) Then
                _expandedVerb = String.Empty
            Else
                _expandedVerb = nextVerb
            End If
            _showMoreArgs = False
        End SyncLock
        RaiseChanged()
    End Sub

    Public Function ShowMoreArgs() As Boolean
        SyncLock _gate
            Return _showMoreArgs
        End SyncLock
    End Function

    Public Sub ToggleShowMoreArgs()
        SyncLock _gate
            _showMoreArgs = Not _showMoreArgs
        End SyncLock
        RaiseChanged()
    End Sub

    Public Function IsPowerCountdownActive(deviceId As String) As Boolean
        SyncLock _gate
            Dim untilUtc As DateTimeOffset
            If Not _powerUntilUtc.TryGetValue(If(deviceId, String.Empty), untilUtc) Then Return False
            If DateTimeOffset.UtcNow >= untilUtc Then
                _powerUntilUtc.Remove(If(deviceId, String.Empty))
                Return False
            End If
            Return True
        End SyncLock
    End Function

    Public Function GroupAsksRunning(deviceId As String, kind As ExternalControlPanelGroupKind) As Integer
        SyncLock _gate
            Dim count As Integer = 0
            _groupAsks.TryGetValue(GroupKey(deviceId, kind), count)
            Return count
        End SyncLock
    End Function

    Public Function GroupAnswerOf(deviceId As String, kind As ExternalControlPanelGroupKind) As RemoteControlSendOutcome
        SyncLock _gate
            Dim outcome As RemoteControlSendOutcome = Nothing
            _groupAnswers.TryGetValue(GroupKey(deviceId, kind), outcome)
            Return outcome
        End SyncLock
    End Function

    Public Function GroupVerbOf(deviceId As String, kind As ExternalControlPanelGroupKind) As String
        SyncLock _gate
            Dim verb As String = Nothing
            _groupLastVerbs.TryGetValue(GroupKey(deviceId, kind), verb)
            Return If(verb, String.Empty)
        End SyncLock
    End Function

    Public Function ListDataJson(deviceId As String, listVerb As String) As String
        SyncLock _gate
            Dim json As String = Nothing
            _listData.TryGetValue(If(deviceId, String.Empty) & ControlChars.Lf & If(listVerb, String.Empty), json)
            Return If(json, String.Empty)
        End SyncLock
    End Function

    Public Function AutoStateLine(deviceId As String) As String
        Dim statusReady As Boolean? = Nothing
        Dim exState As String = String.Empty
        Dim readings As ExternalControlDeviceReadings = Nothing
        SyncLock _gate
            Dim id As String = If(deviceId, String.Empty)
            _statusReady.TryGetValue(id, statusReady)
            _exchangeStates.TryGetValue(id, exState)
            _deviceReadings.TryGetValue(id, readings)
        End SyncLock
        If readings Is Nothing Then
            Return ExternalControlWords.FormatAutoStateLine(statusReady, exState, Nothing, Nothing, Nothing, Nothing, Nothing, Nothing, Nothing)
        End If
        Return ExternalControlWords.FormatAutoStateLine(statusReady, exState, readings.BatteryPercent, readings.Charging,
                                                        readings.ScreenOn, readings.Locked, readings.VolumePercent,
                                                        readings.Muted, readings.KeepAwake)
    End Function

    Public Function VolumePercent(deviceId As String) As Integer
        SyncLock _gate
            Dim r As ExternalControlDeviceReadings = Nothing
            If _deviceReadings.TryGetValue(If(deviceId, String.Empty), r) AndAlso r IsNot Nothing AndAlso r.VolumePercent.HasValue Then
                Return Math.Max(0, Math.Min(100, r.VolumePercent.Value))
            End If
            Return 50
        End SyncLock
    End Function

    Public Function VolumeMuted(deviceId As String) As Boolean
        SyncLock _gate
            Dim r As ExternalControlDeviceReadings = Nothing
            If _deviceReadings.TryGetValue(If(deviceId, String.Empty), r) AndAlso r IsNot Nothing AndAlso r.Muted.HasValue Then
                Return r.Muted.Value
            End If
            Return False
        End SyncLock
    End Function

    Public Function BrightnessPercent(deviceId As String) As Integer
        SyncLock _gate
            Dim v As Integer = 0
            If _brightnessValues.TryGetValue(If(deviceId, String.Empty), v) Then Return Math.Max(0, Math.Min(100, v))
            Return 70
        End SyncLock
    End Function

    ''' <summary>The text of one argument field of C2 (empty until the person types).</summary>
    Public Function ArgText(verb As String, arg As String) As String
        SyncLock _gate
            Dim text As String = Nothing
            _argTexts.TryGetValue(ArgKey(verb, arg), text)
            Return If(text, String.Empty)
        End SyncLock
    End Function

    ''' <summary>Keeps the text of one argument field of C2 while the window is open.</summary>
    Public Sub SetArgText(verb As String, arg As String, text As String)
        SyncLock _gate
            _argTexts(ArgKey(verb, arg)) = If(text, String.Empty)
        End SyncLock
    End Sub

    ''' <summary>The answer the window shows under one verb (C2): the outcome of the last ask of the chosen device, Nothing before any.</summary>
    Public Function AnswerOf(verb As String) As RemoteControlSendOutcome
        Dim device As RemoteControlTargetDevice = ChosenDevice()
        If device Is Nothing Then Return Nothing
        SyncLock _gate
            Dim outcome As RemoteControlSendOutcome = Nothing
            _answers.TryGetValue(device.DeviceId & ControlChars.Lf & If(verb, String.Empty), outcome)
            Return outcome
        End SyncLock
    End Function

    ''' <summary>The C3 record (WINDOW.md section 4): what the controller sent, newest first, in the line shape of T5 with the
    ''' target's deviceName in place of the controller's.</summary>
    Public Function SentNewestFirst() As IReadOnlyList(Of RemoteControlSentCommand)
        SyncLock _gate
            Return _sent.ToArray()
        End SyncLock
    End Function

    ''' <summary>The state line of a device's `status` answer (C1: shown once asked); Nothing while none was asked or the last
    ''' one was not done.</summary>
    Public Function StatusLine(deviceId As String) As String
        SyncLock _gate
            Dim line As String = Nothing
            If Not _statusLines.TryGetValue(If(deviceId, String.Empty), line) Then Return Nothing
            Return line
        End SyncLock
    End Function

    ''' <summary>Sends one offered verb of the chosen device with the arguments as the person filled the fields (C2, rule 14): the
    ''' payload of rule 5 through the carrier that reaches the device, awaited at most the wait of rules 13, 22 and 24, its answer
    ''' shown under the verb and its record kept in C3. A carrier that does not reach the device ends in the controller's own
    ''' timeout verdict (rule 13): failed, exit 2, the outcome not proven.</summary>
    Public Async Function SendAsync(verb As RemoteControlOfferedVerb, ct As CancellationToken) As Task
        Dim device As RemoteControlTargetDevice = ChosenDevice()
        If device Is Nothing OrElse verb Is Nothing Then Return
        Await SendWithArgsAsync(device, verb, Nothing, ct, recordInC3:=True, refreshOnNotPermitted:=True).ConfigureAwait(False)
    End Function

    ''' <summary>Sends one offered verb with explicit argument values (sliders, inline row buttons, or inline forms).</summary>
    Public Async Function SendWithArgsAsync(verb As RemoteControlOfferedVerb,
                                            explicitArgs As IReadOnlyDictionary(Of String, String),
                                            ct As CancellationToken,
                                            Optional recordInC3 As Boolean = True) As Task
        Dim device As RemoteControlTargetDevice = ChosenDevice()
        If device Is Nothing OrElse verb Is Nothing Then Return
        Await SendWithArgsAsync(device, verb, explicitArgs, ct, recordInC3:=recordInC3, refreshOnNotPermitted:=recordInC3).ConfigureAwait(False)
    End Function

    Private Async Function SendWithArgsAsync(device As RemoteControlTargetDevice,
                                            verb As RemoteControlOfferedVerb,
                                            explicitArgs As IReadOnlyDictionary(Of String, String),
                                            ct As CancellationToken,
                                            recordInC3 As Boolean,
                                            refreshOnNotPermitted As Boolean) As Task
        Dim args As New List(Of RemoteControlArg)()
        Dim explicitBrightness As Integer? = Nothing
        For Each argName As String In verb.ArgNames
            Dim rawValue As String = Nothing
            If explicitArgs IsNot Nothing AndAlso explicitArgs.TryGetValue(argName, rawValue) Then
                rawValue = If(rawValue, String.Empty)
            ElseIf explicitArgs Is Nothing Then
                rawValue = ArgText(verb.Name, argName)
            Else
                rawValue = String.Empty
            End If
            Dim raw As String = ArgJson(rawValue)
            If raw.Length > 0 Then
                args.Add(New RemoteControlArg(argName, raw))
                If String.Equals(verb.Name, "device brightness-set", StringComparison.Ordinal) AndAlso
                   String.Equals(argName, "level", StringComparison.Ordinal) Then
                    Dim lvl As Integer
                    If Integer.TryParse(rawValue.Trim(), Globalization.NumberStyles.Integer, Globalization.CultureInfo.InvariantCulture, lvl) Then
                        explicitBrightness = lvl
                    End If
                End If
            End If
        Next
        Dim isPower As Boolean = verb.Risk = RemoteControlRisk.DevicePower
        Dim effectiveWait As Integer = 0
        If isPower Then
            Dim delay As Integer = 0
            Dim delayText As String = ArgText(verb.Name, DelayArg)
            If explicitArgs IsNot Nothing Then explicitArgs.TryGetValue(DelayArg, delayText)
            If Integer.TryParse(If(delayText, String.Empty), Globalization.NumberStyles.Integer,
                                Globalization.CultureInfo.InvariantCulture, delay) Then
                effectiveWait = RemoteControlWaits.EffectiveWaitSeconds(delay)
            Else
                effectiveWait = RemoteControlWaits.EffectiveWaitSeconds(0)
            End If
        End If
        Dim requestId As String = "c" & Interlocked.Increment(_requestCounter).ToString(Globalization.CultureInfo.InvariantCulture)
        Dim waitMs As Integer = RemoteControlWaits.WaitMs(device.Transport, verb.TimeoutMs, RemoteControlLimits.TtlDefaultSeconds,
                                                           isPower, effectiveWait)
        Dim carrier As IRemoteCommandCarrier = Nothing
        Dim carrierRead As Func(Of RemoteControlTargetDevice, IRemoteCommandCarrier) = Me.CarrierOf
        If carrierRead IsNot Nothing Then
            Try
                carrier = carrierRead.Invoke(device)
            Catch ex As Exception When Not TypeOf ex Is OutOfMemoryException
                Log.Invoke("External control: the carrier could not be made (" & ex.GetType().Name & ")")
            End Try
        End If

        Dim grpKind As ExternalControlPanelGroupKind = ExternalControlPanelModel.ClassifyGroup(verb.Name)
        Dim grpKey As String = GroupKey(device.DeviceId, grpKind)
        Dim langRequested As String = String.Empty
        If String.Equals(verb.Name, CommandsVerb, StringComparison.Ordinal) AndAlso explicitArgs IsNot Nothing Then
            explicitArgs.TryGetValue("lang", langRequested)
        End If

        Dim outcome As RemoteControlSendOutcome
        SyncLock _gate
            _asksRunning += 1
            If recordInC3 Then
                Dim n As Integer = 0
                _groupAsks.TryGetValue(grpKey, n)
                _groupAsks(grpKey) = n + 1
                _groupLastVerbs(grpKey) = verb.Name
            End If
            If isPower AndAlso recordInC3 Then
                _powerUntilUtc(device.DeviceId) = DateTimeOffset.UtcNow.AddSeconds(Math.Max(RemoteControlLimits.PowerCountdownSeconds, effectiveWait))
            End If
        End SyncLock
        If recordInC3 Then RaiseChanged()
        Try
            Dim ask As New RemoteControlAsk(device, verb.Name, args, requestId, DateTimeOffset.UtcNow,
                                             RemoteControlLimits.TtlDefaultSeconds, verb.TimeoutMs, isPower, effectiveWait)
            If carrier Is Nothing Then
                Dim timedOut As RemoteControlAnswer = RemoteControlTimeoutAnswer.Create()
                outcome = RemoteControlSendOutcome.OfAnswer(timedOut, RemoteControlRefusalRow.Timeout,
                    RemoteControlSentCommand.OfTimeout(DateTimeOffset.UtcNow, device.DeviceId, device.DeviceName, verb.Name))
            Else
                outcome = Await RemoteControlController.SendAsync(carrier, ask, waitMs, DateTimeOffset.UtcNow, ct).ConfigureAwait(False)
            End If
        Catch ex As OperationCanceledException
            ' the ask was cancelled (the window closed): no record - nothing ran on the target
            Return
        Catch ex As Exception When Not TypeOf ex Is OutOfMemoryException
            Dim failed As RemoteControlAnswer = RemoteControlAnswer.Failed(Nothing, Nothing)
            Dim sent As RemoteControlSentCommand = RemoteControlSentCommand.OfAnswer(DateTimeOffset.UtcNow, device.DeviceId,
                                                                                      device.DeviceName, verb.Name, failed)
            outcome = RemoteControlSendOutcome.OfAnswer(failed, RemoteControlRefusalRow.None, sent)
            Log.Invoke("External control: the ask could not be sent (" & ex.GetType().Name & ")")
        Finally
            SyncLock _gate
                _asksRunning -= 1
                If recordInC3 Then
                    Dim n As Integer = 0
                    If _groupAsks.TryGetValue(grpKey, n) AndAlso n > 1 Then
                        _groupAsks(grpKey) = n - 1
                    Else
                        _groupAsks.Remove(grpKey)
                    End If
                End If
            End SyncLock
        End Try
        Record(device, verb.Name, grpKind, outcome, langRequested, explicitBrightness, recordInC3)

        ' REMOTE-CONTROL 0.20 rule 14 & case W14: re-query `commands` when a command is refused `not-permitted`
        ' so live `remote.access` updates and moves commands between groups and `not-allowed-there` without restart.
        If refreshOnNotPermitted AndAlso Not String.Equals(verb.Name, CommandsVerb, StringComparison.Ordinal) AndAlso
           outcome IsNot Nothing AndAlso outcome.Answer IsNot Nothing AndAlso
           outcome.Answer.Status = RemoteControlStatus.Refused AndAlso
           String.Equals(outcome.Answer.Reason, "not-permitted", StringComparison.Ordinal) Then
            _cache.Forget(device.DeviceId)
            Await LoadCommandsAsync(ct, forceRefresh:=True).ConfigureAwait(False)
        End If

        ' Refresh list output immediately after a row action (`broadcast stop`, `share remove`, `schedule remove`).
        If recordInC3 AndAlso outcome IsNot Nothing AndAlso outcome.Answer IsNot Nothing AndAlso
           outcome.Answer.Status = RemoteControlStatus.Done Then
            Dim listRefreshVerb As String = ListVerbForRowAction(verb.Name)
            If listRefreshVerb IsNot Nothing Then
                Dim listVerbObj As RemoteControlOfferedVerb = FindOfferedVerb(OfferedManifest(), listRefreshVerb)
                If listVerbObj IsNot Nothing AndAlso listVerbObj.IsAllowedHere Then
                    Await SendWithArgsAsync(device, listVerbObj, Nothing, ct, recordInC3:=False, refreshOnNotPermitted:=False).ConfigureAwait(False)
                End If
            End If
        End If
    End Function

    ''' <summary>One waiting question per device (FMSWIN-0909); cancelling its source withdraws it.</summary>
    Private ReadOnly _questions As New Dictionary(Of String, CancellationTokenSource)(StringComparer.Ordinal)

    ''' <summary>True while a question this controller sent to the device waits for its answer.</summary>
    Public Function IsQuestionWaiting(deviceId As String) As Boolean
        SyncLock _gate
            Return _questions.ContainsKey(If(deviceId, String.Empty))
        End SyncLock
    End Function

    ''' <summary>C2 withdraw (rule 30): stops the wait; the fan-out then sends `device ask-cancel` to the device.</summary>
    Public Sub WithdrawQuestion(deviceId As String)
        Dim stopper As CancellationTokenSource = Nothing
        SyncLock _gate
            _questions.TryGetValue(If(deviceId, String.Empty), stopper)
        End SyncLock
        Try
            stopper?.Cancel()
        Catch ex As ObjectDisposedException
            ' the question ended in the meantime: nothing to withdraw
        End Try
    End Sub

    ''' <summary>C2 (rule 30): asks the chosen device one question with two to four answers and keeps the result under `g-find`
    ''' and in C3. The sending, the wait and the withdrawal are <see cref="RemoteControlPhoneAsk"/>'s. Arguments that do not keep
    ''' rule 30 send nothing and are explained under the group.</summary>
    Public Async Function AskQuestionAsync(questionText As String, options As IReadOnlyList(Of String), timeoutSeconds As Integer) As Task
        Dim device As RemoteControlTargetDevice = ChosenDevice()
        If device Is Nothing Then Return
        Dim key As String = GroupKey(device.DeviceId, ExternalControlPanelGroupKind.Find)
        Dim question As RemoteControlPhoneQuestion = Nothing
        If RemoteControlPhoneQuestion.TryCreate(ExchangeIds.NewId(), questionText, options, timeoutSeconds, question) IsNot Nothing Then
            Dim bad As RemoteControlAnswer = RemoteControlAnswer.Create(RemoteControlStatus.Refused, 2, "bad-argument", Nothing, Nothing)
            Dim why As String = Localization.TF(
                "Напишите вопрос (до {0} знаков) и от {1} до {2} разных ответов (до {3} знаков). Ждать можно от {4} до {5} секунд.",
                RemoteControlPhoneQuestion.MaxQuestionChars, RemoteControlPhoneQuestion.MinOptions, RemoteControlPhoneQuestion.MaxOptions,
                RemoteControlPhoneQuestion.MaxOptionChars, RemoteControlPhoneQuestion.MinimumSeconds, RemoteControlPhoneQuestion.MaximumSeconds)
            SyncLock _gate
                _groupLastVerbs(key) = RemoteControlPhoneQuestion.AskVerb
                _groupAnswers(key) = RemoteControlSendOutcome.OfAnswer(bad, RemoteControlRefusalRow.None,
                    RemoteControlSentCommand.OfAnswer(DateTimeOffset.UtcNow, device.DeviceId, device.DeviceName,
                                                      RemoteControlPhoneQuestion.AskVerb, bad, why))
            End SyncLock
            RaiseChanged()
            Return
        End If

        Dim stopper As New CancellationTokenSource()
        SyncLock _gate
            If _questions.ContainsKey(device.DeviceId) Then
                stopper.Dispose()
                Return
            End If
            _questions(device.DeviceId) = stopper
            Dim running As Integer = 0
            _groupAsks.TryGetValue(key, running)
            _groupAsks(key) = running + 1
            _groupLastVerbs(key) = RemoteControlPhoneQuestion.AskVerb
        End SyncLock
        RaiseChanged()

        Dim outcome As RemoteControlSendOutcome
        Try
            Dim result As PhoneQuestionResult = Await RemoteControlPhoneAsk.AskAsync(
                question, New RemoteControlTargetDevice() {device}, AddressOf QuestionCarrier, 0, stopper.Token).ConfigureAwait(False)
            outcome = QuestionOutcome(device, result)
        Catch ex As Exception When Not TypeOf ex Is OutOfMemoryException
            outcome = QuestionOutcome(device, Nothing)
            Log.Invoke("External control: the question could not be sent (" & ex.GetType().Name & ")")
        Finally
            SyncLock _gate
                _questions.Remove(device.DeviceId)
                Dim running As Integer = 0
                If _groupAsks.TryGetValue(key, running) AndAlso running > 1 Then
                    _groupAsks(key) = running - 1
                Else
                    _groupAsks.Remove(key)
                End If
            End SyncLock
            stopper.Dispose()
        End Try

        SyncLock _gate
            _groupAnswers(key) = outcome
            _groupLastVerbs(key) = RemoteControlPhoneQuestion.AskVerb
            _sent.Insert(0, outcome.Sent)
            If _sent.Count > SentLimit Then _sent.RemoveRange(SentLimit, _sent.Count - SentLimit)
        End SyncLock
        RaiseChanged()

        If outcome.Row = RemoteControlRefusalRow.NotPermitted Then
            _cache.Forget(device.DeviceId)
            Await LoadCommandsAsync(CancellationToken.None, forceRefresh:=True).ConfigureAwait(False)
        End If
    End Function

    Private Function QuestionCarrier(device As RemoteControlTargetDevice) As IRemoteCommandCarrier
        Try
            Return Me.CarrierOf?.Invoke(device)
        Catch ex As Exception When Not TypeOf ex Is OutOfMemoryException
            Log.Invoke("External control: the carrier could not be made (" & ex.GetType().Name & ")")
            Return Nothing
        End Try
    End Function

    ''' <summary>The end of one question as the window words every verb's answer: rule 30's three outcomes from the fan-out,
    ''' anything else from the device's own reply.</summary>
    Private Shared Function QuestionOutcome(device As RemoteControlTargetDevice, result As PhoneQuestionResult) As RemoteControlSendOutcome
        Dim answer As RemoteControlAnswer
        Dim detail As String = Nothing
        Dim row As RemoteControlRefusalRow = RemoteControlRefusalRow.None
        Select Case If(result Is Nothing, PhoneQuestionOutcomes.Failed, result.Outcome)
            Case PhoneQuestionOutcomes.Answered
                answer = RemoteControlAnswer.Done()
                detail = result.Answer
            Case PhoneQuestionOutcomes.NoReply
                answer = RemoteControlAnswer.Create(RemoteControlStatus.Failed, 2, "no-reply", Nothing, Nothing)
            Case PhoneQuestionOutcomes.Withdrawn
                answer = RemoteControlAnswer.Create(RemoteControlStatus.Refused, 16, "ask-withdrawn", Nothing, Nothing)
            Case Else
                Dim reply As RemoteControlSendOutcome = If(result Is Nothing OrElse result.Targets.Count = 0, Nothing, result.Targets(0).Reply)
                If reply IsNot Nothing AndAlso reply.Answer IsNot Nothing AndAlso
                   reply.Answer.Status <> RemoteControlStatus.Done AndAlso reply.Answer.Status <> RemoteControlStatus.Accepted Then Return reply
                answer = RemoteControlAnswer.Failed(Nothing, Nothing)
                If result IsNot Nothing AndAlso result.Outcome = PhoneQuestionOutcomes.Unreachable Then row = RemoteControlRefusalRow.Unavailable
        End Select
        Return RemoteControlSendOutcome.OfAnswer(answer, row,
            RemoteControlSentCommand.OfAnswer(DateTimeOffset.UtcNow, device.DeviceId, device.DeviceName,
                                              RemoteControlPhoneQuestion.AskVerb, answer, detail))
    End Function

    Private Shared Function ListVerbForRowAction(verbName As String) As String
        Select Case verbName
            Case "broadcast stop" : Return "broadcast list"
            Case "share remove" : Return "share list"
            Case "schedule remove" : Return "schedule list"
            Case Else : Return Nothing
        End Select
    End Function

    Private Sub Record(device As RemoteControlTargetDevice, verb As String, grpKind As ExternalControlPanelGroupKind,
                       outcome As RemoteControlSendOutcome, langRequested As String, explicitBrightness As Integer?, recordInC3 As Boolean)
        If device Is Nothing OrElse outcome Is Nothing Then Return
        SyncLock _gate
            _answers(device.DeviceId & ControlChars.Lf & If(verb, String.Empty)) = outcome
            If recordInC3 Then
                Dim gk As String = GroupKey(device.DeviceId, grpKind)
                _groupAnswers(gk) = outcome
                _groupLastVerbs(gk) = If(verb, String.Empty)
                _sent.Insert(0, outcome.Sent)
                If _sent.Count > SentLimit Then _sent.RemoveRange(SentLimit, _sent.Count - SentLimit)
            End If
            If outcome.Answer IsNot Nothing Then
                If outcome.Answer.Status = RemoteControlStatus.Done Then
                    Select Case verb
                        Case StatusVerb
                            _statusLines(device.DeviceId) = ExternalControlWords.DataLine(outcome.Answer.DataJson)
                            Dim parsed As ExternalControlDeviceReadings = ExternalControlPanelModel.ParseDeviceReadings(outcome.Answer.DataJson)
                            _deviceReadings(device.DeviceId) = parsed
                        Case "device volume-get", "device volume-set"
                            Dim volParsed As ExternalControlDeviceReadings = ExternalControlPanelModel.ParseDeviceReadings(outcome.Answer.DataJson)
                            Dim existing As ExternalControlDeviceReadings = Nothing
                            If Not _deviceReadings.TryGetValue(device.DeviceId, existing) OrElse existing Is Nothing Then
                                existing = New ExternalControlDeviceReadings()
                                _deviceReadings(device.DeviceId) = existing
                            End If
                            If volParsed.VolumePercent.HasValue Then existing.VolumePercent = volParsed.VolumePercent
                            If volParsed.Muted.HasValue Then existing.Muted = volParsed.Muted
                        Case "device brightness-set"
                            If explicitBrightness.HasValue Then _brightnessValues(device.DeviceId) = explicitBrightness.Value
                        Case "status"
                            _statusReady(device.DeviceId) = ExternalControlPanelModel.ParseStatusReady(outcome.Answer.DataJson)
                        Case "exchange status"
                            _exchangeStates(device.DeviceId) = ExternalControlPanelModel.ParseExchangeState(outcome.Answer.DataJson)
                        Case "broadcast list", "share list", "schedule list"
                            _listData(device.DeviceId & ControlChars.Lf & verb) = If(outcome.Answer.DataJson, String.Empty)
                        Case "device power-cancel"
                            _powerUntilUtc.Remove(device.DeviceId)
                    End Select
                ElseIf outcome.Answer.Status = RemoteControlStatus.Refused OrElse outcome.Answer.Status = RemoteControlStatus.Failed Then
                    If grpKind = ExternalControlPanelGroupKind.Power Then
                        _powerUntilUtc.Remove(device.DeviceId)
                    End If
                End If
            End If
            If String.Equals(verb, CommandsVerb, StringComparison.Ordinal) AndAlso outcome.Answer IsNot Nothing AndAlso
               outcome.Answer.Status = RemoteControlStatus.Done Then
                Dim parsed As RemoteControlOfferedManifest = RemoteControlOfferedManifest.Parse(outcome.Answer.DataJson)
                If parsed IsNot Nothing Then
                    _manifest = parsed
                    _loaded(device.DeviceId) = parsed
                    _lastVersion(device.DeviceId) = parsed.CliVersion
                    If String.IsNullOrWhiteSpace(langRequested) Then
                        _cache.Store(device.DeviceId, parsed.CliVersion, parsed)
                    Else
                        _cache.Store(device.DeviceId, parsed.CliVersion, langRequested, parsed)
                    End If
                End If
            End If
        End SyncLock
        RaiseChanged()
    End Sub

    Private Shared Function GroupKey(deviceId As String, kind As ExternalControlPanelGroupKind) As String
        Return If(deviceId, String.Empty) & ControlChars.Lf & CInt(kind).ToString(Globalization.CultureInfo.InvariantCulture)
    End Function

    ''' <summary>One field's value as the clear payload carries it (rule 5: one JSON member per argument): a whole number or a
    ''' boolean as it was typed, anything else as a JSON string, an empty field as no member at all.</summary>
    Private Shared Function ArgJson(text As String) As String
        Dim trimmed As String = If(text, String.Empty).Trim()
        If trimmed.Length = 0 Then Return String.Empty
        Dim number As Long
        If Long.TryParse(trimmed, Globalization.NumberStyles.Integer, Globalization.CultureInfo.InvariantCulture, number) Then Return trimmed
        If String.Equals(trimmed, "true", StringComparison.OrdinalIgnoreCase) OrElse
           String.Equals(trimmed, "false", StringComparison.OrdinalIgnoreCase) Then Return trimmed.ToLowerInvariant()
        Return Chr(34) & trimmed.Replace(Chr(92), Chr(92) & Chr(92)).Replace(Chr(34), Chr(92) & Chr(34)) & Chr(34)
    End Function

    Private Shared Function ArgKey(verb As String, arg As String) As String
        Return If(verb, String.Empty) & ControlChars.Lf & If(arg, String.Empty)
    End Function

    Private Sub RaiseChanged()
        Try
            RaiseEvent Changed(Me, EventArgs.Empty)
        Catch ex As Exception When TypeOf ex Is ObjectDisposedException OrElse TypeOf ex Is InvalidOperationException
            ' a window that is closing: nothing to tell
        End Try
    End Sub

    Public Overrides Function ToString() As String
        Return NameOf(ExternalControlControllerHost)
    End Function

End Class
#End If
