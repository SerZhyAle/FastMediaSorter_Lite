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
    Private _chosen As RemoteControlTargetDevice
    Private _manifest As RemoteControlOfferedManifest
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

    ''' <summary>The device the person picked (C2); Nothing while none is picked.</summary>
    Public Function ChosenDevice() As RemoteControlTargetDevice
        SyncLock _gate
            Return _chosen
        End SyncLock
    End Function

    ''' <summary>Picks one device of <see cref="DevicesNow"/> for C2 (WINDOW.md C1: picking a row opens C2 for it). False when the
    ''' device is no longer listed; the pick resets the fields and the answers of the device before it.</summary>
    Public Function Pick(deviceId As String) As Boolean
        Dim found As RemoteControlTargetDevice = Nothing
        For Each device As RemoteControlTargetDevice In DevicesNow()
            If String.Equals(device.DeviceId, If(deviceId, String.Empty), StringComparison.Ordinal) Then
                found = device
                Exit For
            End If
        Next
        SyncLock _gate
            _chosen = found
            _manifest = Nothing
            _argTexts.Clear()
            _answers.Clear()
        End SyncLock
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

    ''' <summary>Asks the chosen device its remote `commands` (rule 14) unless the cache holds its answer at the cliVersion it last
    ''' reported - a newer cliVersion never reuses the key, so a device that updated its command set is asked again. The ask is a
    ''' send like any other (its record lands in C3); a failed ask leaves the last manifest standing.</summary>
    Public Async Function LoadCommandsAsync(ct As CancellationToken) As Task
        Dim device As RemoteControlTargetDevice = ChosenDevice()
        If device Is Nothing Then Return
        SyncLock _gate
            If _manifest IsNot Nothing Then Return
            Dim version As String = Nothing
            Dim cached As RemoteControlOfferedManifest = Nothing
            If _lastVersion.TryGetValue(device.DeviceId, version) AndAlso _cache.TryGet(device.DeviceId, version, cached) Then
                _manifest = cached
            End If
        End SyncLock
        If OfferedManifest() IsNot Nothing Then
            RaiseChanged()
            Return
        End If
        Dim verb As New RemoteControlOfferedVerb(CommandsVerb, String.Empty, RemoteControlRisk.Safe, RemoteControlConfirm.Grant,
                                                 Array.Empty(Of String)(), 0)
        Await SendAsync(device, verb, ct).ConfigureAwait(False)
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
        Await SendAsync(device, verb, ct).ConfigureAwait(False)
    End Function

    Private Async Function SendAsync(device As RemoteControlTargetDevice, verb As RemoteControlOfferedVerb,
                                      ct As CancellationToken) As Task
        Dim args As New List(Of RemoteControlArg)()
        For Each argName As String In verb.ArgNames
            Dim raw As String = ArgJson(ArgText(verb.Name, argName))
            If raw.Length > 0 Then args.Add(New RemoteControlArg(argName, raw))
        Next
        Dim isPower As Boolean = verb.Risk = RemoteControlRisk.DevicePower
        Dim effectiveWait As Integer = 0
        If isPower Then
            Dim delay As Integer = 0
            If Integer.TryParse(ArgText(verb.Name, DelayArg), Globalization.NumberStyles.Integer,
                                Globalization.CultureInfo.InvariantCulture, delay) Then
                effectiveWait = RemoteControlWaits.EffectiveWaitSeconds(delay)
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

        Dim outcome As RemoteControlSendOutcome
        SyncLock _gate
            _asksRunning += 1
        End SyncLock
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
            End SyncLock
        End Try
        Record(device, verb.Name, outcome)
    End Function

    Private Sub Record(device As RemoteControlTargetDevice, verb As String, outcome As RemoteControlSendOutcome)
        If device Is Nothing OrElse outcome Is Nothing Then Return
        SyncLock _gate
            _answers(device.DeviceId & ControlChars.Lf & If(verb, String.Empty)) = outcome
            _sent.Insert(0, outcome.Sent)
            If _sent.Count > SentLimit Then _sent.RemoveRange(SentLimit, _sent.Count - SentLimit)
            If String.Equals(verb, StatusVerb, StringComparison.Ordinal) AndAlso outcome.Answer IsNot Nothing AndAlso
               outcome.Answer.Status = RemoteControlStatus.Done Then
                _statusLines(device.DeviceId) = ExternalControlWords.DataLine(outcome.Answer.DataJson)
            End If
            If String.Equals(verb, CommandsVerb, StringComparison.Ordinal) AndAlso outcome.Answer IsNot Nothing AndAlso
               outcome.Answer.Status = RemoteControlStatus.Done Then
                Dim parsed As RemoteControlOfferedManifest = RemoteControlOfferedManifest.Parse(outcome.Answer.DataJson)
                If parsed IsNot Nothing Then
                    _manifest = parsed
                    _loaded(device.DeviceId) = parsed
                    _lastVersion(device.DeviceId) = parsed.CliVersion
                    _cache.Store(device.DeviceId, parsed.CliVersion, parsed)
                End If
            End If
        End SyncLock
        RaiseChanged()
    End Sub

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
