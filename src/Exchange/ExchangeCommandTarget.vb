#If Not NETFRAMEWORK Or EXCHANGEKIT_CORE Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.IO
Imports System.Text
Imports System.Text.Json
Imports System.Threading
Imports System.Threading.Tasks

' FMSWIN-0373 P4. REMOTE-CONTROL 0.6 rules 3, 4 and 8 to 13 on the DEVICE-EXCHANGE 1.18 items GC to GF wire: the program-independent
' binding of the decision core (src/RemoteControl) to the exchange control stream of ONE account entry. The viewer binds it once
' per entry, the Share Manager once for its account; neither adds a decision.
'
' One request, in order:
'   1. The frame is queued. ONE consumer takes the frames one at a time in the order they arrived (rule 12); an ask of rule 10 holds
'      the queue, so a later request is judged against the grants as they stand when ITS turn comes.
'   2. The box is opened with the context command:<requestId> and the key the entry trusts for the box's `from` (rule 4). A box that
'      does not open - another key, another request id, a `from` that is not the frame's clear fromDeviceId - is dropped with no
'      answer, and the person's log gets `sealed-failed` with the clear id marked unverified (rule 11). The controller is the box's
'      `from` and the key trusted for it, never the clear member of the frame.
'   3. The opened bytes are parsed (RemoteControlRequestParser), wiped, and judged (RemoteControlJudge) against a snapshot: the grants of
'      this entry from the store and the program's switch from IExchangeCommandSwitch (the file never carries the switch, rule 8).
'   4. Run goes through the ring (Begin before the verb, Complete after) and the verb runner; NeedConsent asks the prompt for at most
'      the consent window and then judges AGAIN against the settings as they stand after the answer (rule 9, case R10b); Replay answers
'      with the stored answer; Refuse answers with its refusal, recorded in the ring only when the judge says so.
'   5. The answer is sealed to the controller alone with the context command-result:<requestId> and sent as `command-result`. One
'      line per opened request goes to the person's log (RemoteControlLogWriter) before the answer leaves.
'
' The words of the confirmation are the program's (the prompt receives the facts, never a sentence). This file holds no window, no
' registry access and no viewer-only or Share-Manager-only symbol; the folder is linked into both programs.

''' <summary>Runs one remote verb of the program and returns its answer. Called only for a request the judge let through and the ring
''' recorded as begun. A verb that throws is answered as failed by the target; one that is cancelled leaves its ring entry running.</summary>
Friend Interface IRemoteControlVerbRunner

    ''' <param name="stillPermitted">Rules 8 and 9 as they stand at the moment of the call. A verb that waits before it acts (the
    ''' countdown of rule 22) asks this right before the action and answers not-permitted when it is False.</param>
    Function RunAsync(verb As String, argsJson As String, controller As RemoteControlControllerRef, ct As CancellationToken,
                      Optional stillPermitted As Func(Of Boolean) = Nothing) As Task(Of RemoteControlAnswer)

End Interface

''' <summary>The part of a verb that may only begin once its answer (done or accepted) has been sent: the program closes, the
''' device goes to sleep.</summary>
Friend Interface IRemoteControlAfterAnswer
    Sub AfterAnswer(verb As String)
End Interface

''' <summary>Optional pre-consent validator (runs only for requests that would prompt or run, before any UI confirmation).</summary>
Friend Interface IRemoteControlPreValidator
    Function ValidateBeforeConsent(verb As String, argsJson As String) As RemoteControlAnswer
End Interface

''' <summary>Optional runner capability for <c>commands</c> requests carrying per-controller live <c>remote.access</c>
''' metadata (REMOTE-CONTROL 0.20 rule 7).</summary>
Friend Interface IRemoteControlCommandsWithAccess
    Function RunCommandsAsync(argsJson As String, controller As RemoteControlControllerRef,
                              accessOf As Func(Of String, String), ct As CancellationToken) As Task(Of RemoteControlAnswer)
End Interface

''' <summary>Consent choices the person on this device can make for a request.</summary>
Friend Enum RemoteControlConsentOutcome
    Declined = 0
    Allow = 1
    AllowAndPublish = 2
End Enum

''' <summary>Optional consent prompt returning an explicit <see cref="RemoteControlConsentOutcome"/>.</summary>
Friend Interface IRemoteControlConsentOutcomePrompt
    Function AskOutcomeAsync(request As RemoteControlConsentRequest, ct As CancellationToken) As Task(Of RemoteControlConsentOutcome)
End Interface

''' <summary>Optional runner accepting the user's explicit <see cref="RemoteControlConsentOutcome"/>.</summary>
Friend Interface IRemoteControlConsentAwareRunner
    Function RunWithConsentAsync(verb As String, argsJson As String, controller As RemoteControlControllerRef,
                                 consent As RemoteControlConsentOutcome, ct As CancellationToken,
                                 Optional stillPermitted As Func(Of Boolean) = Nothing) As Task(Of RemoteControlAnswer)
End Interface

''' <summary>Optional runner receiving the entry id of the control stream the request arrived over (REMOTE-CONTROL 0.23 rule 29).</summary>
Friend Interface IRemoteControlEntryAwareRunner
    Function RunForEntryAsync(entryId As String, verb As String, argsJson As String, controller As RemoteControlControllerRef,
                              ct As CancellationToken, Optional stillPermitted As Func(Of Boolean) = Nothing) As Task(Of RemoteControlAnswer)
End Interface

''' <summary>Tri-state outcome for a live permission watch check (FMSWIN-1597).</summary>
Friend Enum ExchangeCommandPermissionCheckOutcome
    Permitted = 0
    Transient = 1
    HardRevoked = 2
End Enum

''' <summary>Live cancellation and recheck handle for a running remote job (REMOTE-CONTROL 0.38 rule 38).
''' Fires immediately on listening switch-off, controller revocation/key-change, grant removal, mode downgrade away from
''' personal without a strict grant, or target disposal. Transient contention, directory rebuilds, or epoch skew are
''' tolerated within a bounded grace window before revoking.</summary>
Friend NotInheritable Class ExchangeCommandPermissionWatch
    Implements IDisposable

    Friend Shared ReadOnly DefaultTransientGraceWindow As TimeSpan = TimeSpan.FromSeconds(15)

    Private ReadOnly _target As ExchangeCommandTarget
    Private ReadOnly _checkOutcome As Func(Of ExchangeCommandPermissionCheckOutcome)
    Private ReadOnly _clock As Func(Of DateTimeOffset)
    Private ReadOnly _graceWindow As TimeSpan
    Private ReadOnly _onRevoked As Action
    Private ReadOnly _cts As New CancellationTokenSource()
    Private ReadOnly _stateGate As New Object()
    Private _transientSinceUtc As Nullable(Of DateTimeOffset)
    Private _graceTimer As Timer
    Private _revoked As Integer
    Private _disposed As Integer

    Friend Sub New(target As ExchangeCommandTarget, check As Func(Of Boolean), onRevoked As Action)
        Me.New(target,
               Function() If(check IsNot Nothing AndAlso check.Invoke(),
                             ExchangeCommandPermissionCheckOutcome.Permitted,
                             ExchangeCommandPermissionCheckOutcome.HardRevoked),
               Function() DateTimeOffset.UtcNow,
               TimeSpan.Zero,
               onRevoked)
    End Sub

    Friend Sub New(target As ExchangeCommandTarget,
                   checkOutcome As Func(Of ExchangeCommandPermissionCheckOutcome),
                   clock As Func(Of DateTimeOffset),
                   graceWindow As TimeSpan,
                   onRevoked As Action)
        _target = target
        _checkOutcome = checkOutcome
        _clock = If(clock, Function() DateTimeOffset.UtcNow)
        _graceWindow = If(graceWindow < TimeSpan.Zero, TimeSpan.Zero, graceWindow)
        _onRevoked = onRevoked
    End Sub

    Public ReadOnly Property Token As CancellationToken
        Get
            Return _cts.Token
        End Get
    End Property

    Public ReadOnly Property IsRevoked As Boolean
        Get
            Return Volatile.Read(_revoked) <> 0
        End Get
    End Property

    Public ReadOnly Property IsPermitted As Boolean
        Get
            Return EvaluateNow()
        End Get
    End Property

    Friend Sub Recheck()
        EvaluateNow()
    End Sub

    Private Function EvaluateNow() As Boolean
        If Volatile.Read(_revoked) <> 0 OrElse Volatile.Read(_disposed) <> 0 Then Return False
        Dim outcome As ExchangeCommandPermissionCheckOutcome = ExchangeCommandPermissionCheckOutcome.HardRevoked
        Try
            If _checkOutcome IsNot Nothing Then outcome = _checkOutcome.Invoke()
        Catch ex As Exception
            outcome = ExchangeCommandPermissionCheckOutcome.HardRevoked
        End Try

        Select Case outcome
            Case ExchangeCommandPermissionCheckOutcome.Permitted
                ClearGraceTimer()
                Return True
            Case ExchangeCommandPermissionCheckOutcome.Transient
                If _graceWindow <= TimeSpan.Zero Then
                    ForceRevoke()
                    Return False
                End If
                Dim nowUtc As DateTimeOffset = _clock.Invoke()
                Dim expired As Boolean = False
                SyncLock _stateGate
                    If Volatile.Read(_revoked) <> 0 OrElse Volatile.Read(_disposed) <> 0 Then Return False
                    If Not _transientSinceUtc.HasValue Then
                        _transientSinceUtc = nowUtc
                        Dim dueMs As Integer = CInt(Math.Min(Integer.MaxValue, Math.Max(50L, CLng(_graceWindow.TotalMilliseconds) + 50L)))
                        _graceTimer = New Timer(Sub(state As Object) OnGraceTimer(), Nothing, dueMs, Timeout.Infinite)
                    ElseIf (nowUtc - _transientSinceUtc.Value) >= _graceWindow Then
                        expired = True
                    End If
                End SyncLock
                If expired Then
                    ForceRevoke()
                    Return False
                End If
                Return True
            Case Else
                ForceRevoke()
                Return False
        End Select
    End Function

    Private Sub OnGraceTimer()
        If Volatile.Read(_revoked) <> 0 OrElse Volatile.Read(_disposed) <> 0 Then Return
        Recheck()
    End Sub

    Private Sub ClearGraceTimer()
        Dim timerToDispose As Timer = Nothing
        SyncLock _stateGate
            _transientSinceUtc = Nothing
            timerToDispose = _graceTimer
            _graceTimer = Nothing
        End SyncLock
        If timerToDispose IsNot Nothing Then
            Try
                timerToDispose.Dispose()
            Catch ex As ObjectDisposedException
            End Try
        End If
    End Sub

    Friend Sub ForceRevoke()
        If Interlocked.Exchange(_revoked, 1) <> 0 Then Return
        ClearGraceTimer()
        Try
            _cts.Cancel()
        Catch ex As ObjectDisposedException
        End Try
        If _onRevoked IsNot Nothing Then
            Try
                _onRevoked.Invoke()
            Catch ex As Exception
            End Try
        End If
    End Sub

    Public Sub Dispose() Implements IDisposable.Dispose
        If Interlocked.Exchange(_disposed, 1) <> 0 Then Return
        ClearGraceTimer()
        _target.UnregisterPermissionWatch(Me)
        Try
            _cts.Dispose()
        Catch ex As ObjectDisposedException
        End Try
    End Sub

End Class

''' <summary>Execution context handed to <see cref="IRemoteControlContextAwareRunner"/> implementations (REMOTE-CONTROL 0.38 rule 38).</summary>
Friend NotInheritable Class RemoteControlExecutionContext

    Private ReadOnly _target As ExchangeCommandTarget
    Private ReadOnly _channel As IExchangeCommandChannel

    Public ReadOnly Property EntryId As String
    Public ReadOnly Property RequestId As String
    Public ReadOnly Property Controller As RemoteControlControllerRef
    Public ReadOnly Property Verb As String
    Public ReadOnly Property Consent As RemoteControlConsentOutcome
    Public ReadOnly Property StillPermitted As Func(Of Boolean)

    Friend Sub New(target As ExchangeCommandTarget, channel As IExchangeCommandChannel, entryId As String, requestId As String,
                   controller As RemoteControlControllerRef, verb As String, consent As RemoteControlConsentOutcome,
                   stillPermitted As Func(Of Boolean))
        _target = target
        _channel = channel
        Me.EntryId = If(entryId, String.Empty)
        Me.RequestId = If(requestId, String.Empty)
        Me.Controller = controller
        Me.Verb = If(verb, String.Empty)
        Me.Consent = consent
        Me.StillPermitted = stillPermitted
    End Sub

    ''' <summary>Registers a live permission watch for the lifetime of an asynchronous job.</summary>
    Public Function WatchPermission(Optional onRevoked As Action = Nothing) As ExchangeCommandPermissionWatch
        Return _target.CreatePermissionWatch(_channel, Controller, Verb, onRevoked)
    End Function

    Public Overrides Function ToString() As String
        Return NameOf(RemoteControlExecutionContext)
    End Function

End Class

''' <summary>Optional runner receiving the full <see cref="RemoteControlExecutionContext"/> (request id, entry id, consent,
''' live permission recheck, and revocation watch seam; REMOTE-CONTROL 0.38 rule 38).</summary>
Friend Interface IRemoteControlContextAwareRunner
    Function RunWithContextAsync(context As RemoteControlExecutionContext, argsJson As String, ct As CancellationToken) As Task(Of RemoteControlAnswer)
End Interface

''' <summary>What the program needs to ask the person on this device (rule 10): who asks, which verb, with which arguments and of
''' which class. Carries no sentence; the program composes the words in its own language. Its ToString names the type only, because
''' the arguments are data of the controller.</summary>
Friend NotInheritable Class RemoteControlConsentRequest

    Public ReadOnly Property EntryId As String
    Public ReadOnly Property ControllerDeviceId As String

    ''' <summary>The controller's name from this target's own list (the grant), never anything the controller wrote.</summary>
    Public ReadOnly Property ControllerDeviceName As String
    Public ReadOnly Property Verb As String

    ''' <summary>The arguments as one JSON object text, as the controller sent them.</summary>
    Public ReadOnly Property ArgsJson As String
    Public ReadOnly Property Risk As RemoteControlRisk

    ''' <summary>Device means the verb asks whatever the grants say (rule 10).</summary>
    Public ReadOnly Property Confirm As RemoteControlConfirm

    Public Sub New(entryId As String, controllerDeviceId As String, controllerDeviceName As String, verb As String, argsJson As String, risk As RemoteControlRisk, confirm As RemoteControlConfirm)
        Me.EntryId = If(entryId, String.Empty)
        Me.ControllerDeviceId = If(controllerDeviceId, String.Empty)
        Me.ControllerDeviceName = If(controllerDeviceName, String.Empty)
        Me.Verb = If(verb, String.Empty)
        Me.ArgsJson = If(argsJson, "{}")
        Me.Risk = risk
        Me.Confirm = confirm
    End Sub

    Public Overrides Function ToString() As String
        Return NameOf(RemoteControlConsentRequest)
    End Function

End Class

''' <summary>Asks the person on this device whether to run a request. True runs it, False answers `declined`. The target cancels
''' <paramref name="ct"/> when its 60 seconds are over or the program stops, and does not wait for a prompt that ignores it.</summary>
Friend Interface IRemoteControlConsentPrompt
    Function AskAsync(request As RemoteControlConsentRequest, ct As CancellationToken) As Task(Of Boolean)
End Interface

''' <summary>The part of the control session the target uses: who this device is, the key to trust for a sender, this device's own key,
''' the way out and the directory. A session adapter is <see cref="ExchangeSessionCommandChannel"/>; a test passes a memory one.</summary>
Friend Interface IExchangeCommandChannel
    ReadOnly Property OwnDeviceId As String

    ''' <summary>The `kem` the entry trusts for the device, "" for none (a missing, changed or unknown device).</summary>
    Function TrustedKeyOf(deviceId As String) As String

    ''' <summary>This device's own key for ONE use; the caller disposes it. Nothing when there is none.</summary>
    Function LoadOwnKey() As ExchangeDeviceKey

    ''' <summary>Sends one envelope. False when there is no stream.</summary>
    Function SendAsync(env As ExchangeEnvelope, ct As CancellationToken) As Task(Of Boolean)

    ''' <summary>The devices of the account as the directory lists them now, or Nothing while the directory has not been read (a
    ''' reconcile against nothing would drop every controller).</summary>
    Function DirectoryDevices() As IReadOnlyList(Of RemoteControlDirectoryDevice)
End Interface

''' <summary>Optional diagnostics capability allowing live permission watches to distinguish transient contention/rebuild/skew
''' from genuine hard revocation (FMSWIN-1597).</summary>
Friend Interface IExchangeCommandChannelDiagnostics
    Function EvaluateControllerTrust(deviceId As String, expectedKeyId As String, personalMode As Boolean) As ExchangeCommandPermissionCheckOutcome
End Interface

''' <summary>The channel of a live <see cref="ExchangeControlSession"/>.</summary>
Friend NotInheritable Class ExchangeSessionCommandChannel
    Implements IExchangeCommandChannel, IExchangeCommandChannelDiagnostics

    Private ReadOnly _session As ExchangeControlSession
    Private ReadOnly _ownKey As Func(Of ExchangeDeviceKey)

    ''' <param name="ownKey">Loads this device's key for one use; Nothing takes <c>session.ConnectionOptions.OwnKey</c>.</param>
    Public Sub New(session As ExchangeControlSession, Optional ownKey As Func(Of ExchangeDeviceKey) = Nothing)
        If session Is Nothing Then Throw New ArgumentNullException(NameOf(session))
        _session = session
        _ownKey = ownKey
    End Sub

    Public ReadOnly Property OwnDeviceId As String Implements IExchangeCommandChannel.OwnDeviceId
        Get
            Return _session.Sealed.OwnDeviceId
        End Get
    End Property

    Public Function TrustedKeyOf(deviceId As String) As String Implements IExchangeCommandChannel.TrustedKeyOf
        ' DEVICE-EXCHANGE 1.47 item JH: accept verified circle members and active retained peers only;
        ' post-link unpinned or terminated non-members return "" and are dropped as sealed-failed.
        ' Retained peers are still judged by strict rules in ExchangeCommandTarget (never personal trust).
        Return _session.Sealed.ManualTrustedKeyOf(deviceId)
    End Function

    Public Function EvaluateControllerTrust(deviceId As String, expectedKeyId As String,
                                            personalMode As Boolean) As ExchangeCommandPermissionCheckOutcome Implements IExchangeCommandChannelDiagnostics.EvaluateControllerTrust
        Return _session.EvaluateControllerPermission(deviceId, expectedKeyId, personalMode)
    End Function

    Public Function LoadOwnKey() As ExchangeDeviceKey Implements IExchangeCommandChannel.LoadOwnKey
        Dim loader As Func(Of ExchangeDeviceKey) = _ownKey
        If loader Is Nothing AndAlso _session.ConnectionOptions IsNot Nothing Then loader = _session.ConnectionOptions.OwnKey
        If loader Is Nothing Then Return Nothing
        Return loader.Invoke()
    End Function

    Public Function SendAsync(env As ExchangeEnvelope, ct As CancellationToken) As Task(Of Boolean) Implements IExchangeCommandChannel.SendAsync
        Return _session.SendAsync(env, ct)
    End Function

    Public Function DirectoryDevices() As IReadOnlyList(Of RemoteControlDirectoryDevice) Implements IExchangeCommandChannel.DirectoryDevices
        If Not _session.Model.HasSnapshot Then Return Nothing
        Dim list As New List(Of RemoteControlDirectoryDevice)()
        For Each device As ExchangeSealedDevice In _session.Sealed.Devices()
            list.Add(New RemoteControlDirectoryDevice(device.DeviceId, device.Kem, device.State = ExchangeSealState.Ready, device.DeviceName))
        Next
        Return list.AsReadOnly()
    End Function

    Public Overrides Function ToString() As String
        Return NameOf(ExchangeSessionCommandChannel)
    End Function

End Class

''' <summary>The ports of one <see cref="ExchangeCommandTarget"/>: everything it reads, writes or asks. Required: Store, Ring, Catalogue
''' and Switch. A missing Runner answers every verb as failed; a missing Prompt declines every ask; a missing PersonLog writes no line.</summary>
Friend NotInheritable Class ExchangeCommandPorts

    ''' <summary>The grants of this entry (file: <see cref="ExchangeCommandSettingsStore"/>). Its listening member is never read.</summary>
    Public Property Store As IRemoteControlStore

    ''' <summary>The handled requests (storage: <see cref="ExchangeCommandRingFile"/>).</summary>
    Public Property Ring As RemoteControlRing

    ''' <summary>The person's log of rule 11 (file: <see cref="ExchangeCommandLogFile"/>).</summary>
    Public Property PersonLog As IRemoteControlLogSink

    ''' <summary>The remote verbs of the program's manifest.</summary>
    Public Property Catalogue As IRemoteControlVerbCatalogue

    ''' <summary>Rule 8. Only read here.</summary>
    Public Property Switch As IExchangeCommandSwitch

    Public Property Runner As IRemoteControlVerbRunner
    Public Property Prompt As IRemoteControlConsentPrompt

    ''' <summary>The target's own clock (rule 12).</summary>
    Public Property Clock As Func(Of DateTimeOffset) = Function() DateTimeOffset.UtcNow

    ''' <summary>The exchange client's log: a line of words, never a token, key, id or argument.</summary>
    Public Property Log As Action(Of String) = Sub(line) Return

    ''' <summary>How long an ask stays open: 60 seconds (rule 10). A test shortens it.</summary>
    Public Property ConsentWindow As TimeSpan = TimeSpan.FromSeconds(RemoteControlLimits.ConsentWindowSeconds)

    ''' <summary>Optional shared lock synchronizing Store reads/writes across per-carrier targets sharing one grants file.</summary>
    Public Property SettingsGate As Object

    ''' <summary>REMOTE-CONTROL 0.26 rule 9: notified when newly joining devices automatically inherit the local <c>new-devices</c> template.</summary>
    Public Property OnInheritedDevices As Action(Of IReadOnlyList(Of RemoteControlGrant))

    ''' <summary>Optional predicate returning True for verified members of an active personal access circle (DEVICE-EXCHANGE 1.43).
    ''' Grants are synthesized in memory (never persisted to disk) and strict grants remain untouched.</summary>
    Public Property IsPersonalCircleMember As Func(Of String, Boolean)

    ''' <summary>Optional tri-state personal-circle permission check distinguishing transient skew/contention from hard revocation (FMSWIN-1597).</summary>
    Public Property EvaluatePersonalCircleMember As Func(Of String, String, ExchangeCommandPermissionCheckOutcome)

    ''' <summary>Grace window during which a live permission watch tolerates transient contention, directory rebuilds, or epoch skew.</summary>
    Public Property PermissionWatchGraceWindow As TimeSpan = ExchangeCommandPermissionWatch.DefaultTransientGraceWindow

    ''' <summary>Optional local-only target access mode store (REMOTE-CONTROL 0.29 rule 32). Nothing reads as Strict.</summary>
    Public Property AccessMode As IExchangeAccessModeStore

    Public Overrides Function ToString() As String
        Return NameOf(ExchangeCommandPorts)
    End Function

End Class

''' <summary>The target of one account entry: queues the `command-request` frames, answers them one at a time and keeps the grants
''' in step with the directory. One instance per entry (the viewer) or per account (the Share Manager).</summary>
Friend NotInheritable Class ExchangeCommandTarget
    Implements IDisposable

    ''' <summary>Frames waiting for their turn. Beyond it a frame is dropped with a log line, no answer: a device of the account
    ''' that floods the queue gains nothing but a lost request of its own.</summary>
    Friend Const MaxQueued As Integer = 64

    ''' <summary>The one verb that does not wait for its turn while a power action waits (rule 12).</summary>
    Private Const PowerCancelVerb As String = "device power-cancel"

    Private Const FailedMessage As String = "The verb failed."
    Private Const NotRecordedMessage As String = "The request could not be recorded, so it was not run."

    Private NotInheritable Class PendingRequest
        Public ReadOnly Channel As IExchangeCommandChannel
        Public ReadOnly Message As ExchangeEnvelope
        Public ReadOnly Ct As CancellationToken
        Public ReadOnly Done As New TaskCompletionSource(Of Boolean)(TaskCreationOptions.RunContinuationsAsynchronously)

        Public Property RanVerb As Boolean

        ''' <summary>Already peeked for out-of-band dispatch (rule 12 / rule 38). Read and written under the queue's lock.</summary>
        Public Property Peeked As Boolean
        Public Property PeekedVerb As String = String.Empty
        Public Property OutOfBandClaimed As Boolean

        Public Sub New(channel As IExchangeCommandChannel, message As ExchangeEnvelope, ct As CancellationToken)
            Me.Channel = channel
            Me.Message = message
            Me.Ct = ct
        End Sub
    End Class

    Private ReadOnly _entryId As String
    Private ReadOnly _ports As ExchangeCommandPorts
    Private ReadOnly _settingsGate As Object
    Private ReadOnly _ringLoadGate As New Object()
    Private ReadOnly _watchGate As New Object()
    Private ReadOnly _watches As New List(Of ExchangeCommandPermissionWatch)()
    Private ReadOnly _queueGate As New Object()
    Private ReadOnly _queue As New LinkedList(Of PendingRequest)()
    Private ReadOnly _lifetime As New CancellationTokenSource()
    Private _draining As Boolean
    Private _oobRunning As Boolean
    Private _oobRescan As Boolean

    ''' <summary>A power verb of this target is running: its wait may stand for up to 600 seconds (rule 22).</summary>
    Private _powerRunning As Boolean
    Private _disposed As Boolean
    Private _ringLoaded As Boolean
    Private _latestChannel As IExchangeCommandChannel

    ''' <summary>Raised whenever listening switch, access mode, stored grants, or directory trust may have changed.</summary>
    Public Event PermissionsChanged As EventHandler

    ''' <param name="entryId">The entry this target belongs to: the key of its grants in the store and the entry id the judge sees.</param>
    Public Sub New(entryId As String, ports As ExchangeCommandPorts)
        If ports Is Nothing Then Throw New ArgumentNullException(NameOf(ports))
        If ports.Store Is Nothing Then Throw New ArgumentException("Store", NameOf(ports))
        If ports.Ring Is Nothing Then Throw New ArgumentException("Ring", NameOf(ports))
        If ports.Catalogue Is Nothing Then Throw New ArgumentException("Catalogue", NameOf(ports))
        If ports.Switch Is Nothing Then Throw New ArgumentException("Switch", NameOf(ports))
        _entryId = If(entryId, String.Empty)
        _ports = ports
        _settingsGate = If(ports.SettingsGate, New Object())
        AddHandler _ports.Switch.Changed, AddressOf OnPolicyStateChanged
        If _ports.AccessMode IsNot Nothing Then AddHandler _ports.AccessMode.Changed, AddressOf OnPolicyStateChanged
    End Sub

    Private Sub OnPolicyStateChanged(sender As Object, e As EventArgs)
        NotifyPermissionsChanged()
    End Sub

    ''' <summary>Rechecks every live permission watch and notifies subscribers (REMOTE-CONTROL 0.38 rule 38).</summary>
    Public Sub NotifyPermissionsChanged()
        Dim snapshot As ExchangeCommandPermissionWatch()
        SyncLock _watchGate
            snapshot = _watches.ToArray()
        End SyncLock
        For Each watch As ExchangeCommandPermissionWatch In snapshot
            watch.Recheck()
        Next
        RaiseEvent PermissionsChanged(Me, EventArgs.Empty)
    End Sub

    ''' <summary>Re-evaluates rules 8 and 9, trusted key identity, and access mode for an active job (REMOTE-CONTROL 0.38 rule 38).</summary>
    Public Function IsStillPermitted(channel As IExchangeCommandChannel, controller As RemoteControlControllerRef, verbName As String) As Boolean
        If _disposed OrElse channel Is Nothing OrElse controller Is Nothing OrElse String.IsNullOrEmpty(verbName) Then Return False
        Dim verb As RemoteControlVerbInfo = _ports.Catalogue.TryGet(verbName)
        If verb Is Nothing Then Return False
        Dim inbound As New RemoteControlInbound(_entryId, controller, String.Empty,
            RemoteControlParseOutcome.Ok(New RemoteControlRequest(verbName, _ports.Clock.Invoke(), RemoteControlLimits.TtlDefaultSeconds, Array.Empty(Of RemoteControlArg)())))
        Return StillPermitted(channel, inbound, verb)
    End Function

    ''' <summary>Evaluates live permission watch status for an active job, distinguishing transient contention/rebuild/skew
    ''' from hard revocation (FMSWIN-1597).</summary>
    Friend Function EvaluatePermissionForWatch(channel As IExchangeCommandChannel, controller As RemoteControlControllerRef,
                                               verbName As String) As ExchangeCommandPermissionCheckOutcome
        If _disposed OrElse channel Is Nothing OrElse controller Is Nothing OrElse String.IsNullOrEmpty(verbName) Then
            Return ExchangeCommandPermissionCheckOutcome.HardRevoked
        End If
        Dim verb As RemoteControlVerbInfo = _ports.Catalogue.TryGet(verbName)
        If verb Is Nothing Then Return ExchangeCommandPermissionCheckOutcome.HardRevoked

        Dim snap As RemoteControlSettings = Snapshot()
        Dim inbound As New RemoteControlInbound(_entryId, controller, String.Empty,
            RemoteControlParseOutcome.Ok(New RemoteControlRequest(verbName, _ports.Clock.Invoke(), RemoteControlLimits.TtlDefaultSeconds, Array.Empty(Of RemoteControlArg)())))
        Dim strictAllowed As Boolean = RemoteControlJudge.StillPermitted(snap, inbound, verb, _ports.Catalogue)

        If snap.AccessMode <> RemoteControlAccessMode.Personal Then
            If Not strictAllowed Then Return ExchangeCommandPermissionCheckOutcome.HardRevoked
            Return EvaluateChannelKeyTrust(channel, controller, personalMode:=False)
        End If

        Dim directTrustedKey As String = channel.TrustedKeyOf(controller.DeviceId)
        If directTrustedKey.Length > 0 AndAlso Not String.Equals(directTrustedKey, controller.KeyId, StringComparison.Ordinal) Then
            Return ExchangeCommandPermissionCheckOutcome.HardRevoked
        End If

        Dim personalOutcome As ExchangeCommandPermissionCheckOutcome
        If _ports.EvaluatePersonalCircleMember IsNot Nothing Then
            personalOutcome = _ports.EvaluatePersonalCircleMember.Invoke(controller.DeviceId, controller.KeyId)
        Else
            Dim diag As IExchangeCommandChannelDiagnostics = TryCast(channel, IExchangeCommandChannelDiagnostics)
            If diag IsNot Nothing Then
                personalOutcome = diag.EvaluateControllerTrust(controller.DeviceId, controller.KeyId, personalMode:=True)
            Else
                Dim isMember As Boolean = IsVerifiedPersonalMember(snap, controller)
                Dim devices As IReadOnlyList(Of RemoteControlDirectoryDevice) = channel.DirectoryDevices()
                If isMember AndAlso String.Equals(directTrustedKey, controller.KeyId, StringComparison.Ordinal) Then
                    personalOutcome = ExchangeCommandPermissionCheckOutcome.Permitted
                ElseIf directTrustedKey.Length = 0 AndAlso (devices Is Nothing OrElse devices.Count = 0) Then
                    personalOutcome = ExchangeCommandPermissionCheckOutcome.Transient
                ElseIf isMember AndAlso devices IsNot Nothing AndAlso devices.Count > 0 Then
                    Dim found As RemoteControlDirectoryDevice = Nothing
                    For Each d As RemoteControlDirectoryDevice In devices
                        If d IsNot Nothing AndAlso String.Equals(d.DeviceId, controller.DeviceId, StringComparison.Ordinal) Then
                            found = d
                            Exit For
                        End If
                    Next
                    If found IsNot Nothing AndAlso found.HoldsE2e AndAlso String.Equals(found.KeyId, controller.KeyId, StringComparison.Ordinal) Then
                        personalOutcome = ExchangeCommandPermissionCheckOutcome.Transient
                    Else
                        personalOutcome = ExchangeCommandPermissionCheckOutcome.HardRevoked
                    End If
                Else
                    personalOutcome = ExchangeCommandPermissionCheckOutcome.HardRevoked
                End If
            End If
        End If

        If personalOutcome = ExchangeCommandPermissionCheckOutcome.Permitted Then
            Return ExchangeCommandPermissionCheckOutcome.Permitted
        End If
        If personalOutcome = ExchangeCommandPermissionCheckOutcome.Transient Then
            Return ExchangeCommandPermissionCheckOutcome.Transient
        End If
        If strictAllowed AndAlso String.Equals(directTrustedKey, controller.KeyId, StringComparison.Ordinal) Then
            Return ExchangeCommandPermissionCheckOutcome.Permitted
        End If
        Return ExchangeCommandPermissionCheckOutcome.HardRevoked
    End Function

    Private Shared Function EvaluateChannelKeyTrust(channel As IExchangeCommandChannel, controller As RemoteControlControllerRef,
                                                    personalMode As Boolean) As ExchangeCommandPermissionCheckOutcome
        Dim diag As IExchangeCommandChannelDiagnostics = TryCast(channel, IExchangeCommandChannelDiagnostics)
        If diag IsNot Nothing Then
            Return diag.EvaluateControllerTrust(controller.DeviceId, controller.KeyId, personalMode)
        End If
        Dim trustedKey As String = channel.TrustedKeyOf(controller.DeviceId)
        If String.Equals(trustedKey, controller.KeyId, StringComparison.Ordinal) Then
            Return ExchangeCommandPermissionCheckOutcome.Permitted
        End If
        If trustedKey.Length > 0 Then
            Return ExchangeCommandPermissionCheckOutcome.HardRevoked
        End If
        Dim devices As IReadOnlyList(Of RemoteControlDirectoryDevice) = channel.DirectoryDevices()
        If devices Is Nothing OrElse devices.Count = 0 Then
            Return ExchangeCommandPermissionCheckOutcome.Transient
        End If
        Return ExchangeCommandPermissionCheckOutcome.HardRevoked
    End Function

    ''' <summary>Registers a live permission watch that cancels immediately when the caller loses permission or this target disposes.</summary>
    Public Function CreatePermissionWatch(channel As IExchangeCommandChannel, controller As RemoteControlControllerRef, verbName As String,
                                          Optional onRevoked As Action = Nothing) As ExchangeCommandPermissionWatch
        Dim watch As New ExchangeCommandPermissionWatch(
            Me,
            Function() EvaluatePermissionForWatch(If(Volatile.Read(_latestChannel), channel), controller, verbName),
            _ports.Clock,
            _ports.PermissionWatchGraceWindow,
            onRevoked)
        Dim disposedNow As Boolean = False
        SyncLock _watchGate
            If _disposed Then
                disposedNow = True
            Else
                _watches.Add(watch)
            End If
        End SyncLock
        If disposedNow Then
            watch.ForceRevoke()
        Else
            watch.Recheck()
        End If
        Return watch
    End Function

    Friend Sub UnregisterPermissionWatch(watch As ExchangeCommandPermissionWatch)
        If watch Is Nothing Then Return
        SyncLock _watchGate
            _watches.Remove(watch)
        End SyncLock
    End Sub

    Public ReadOnly Property EntryId As String
        Get
            Return _entryId
        End Get
    End Property

    ' --- the settings of this entry ---

    ''' <summary>The grants of this entry as stored, with the switch and local access mode as they stand now. Reading creates nothing.</summary>
    Public Function Snapshot() As RemoteControlSettings
        Dim stored As RemoteControlSettings = Nothing
        SyncLock _settingsGate
            stored = _ports.Store.Load()
        End SyncLock
        If stored Is Nothing Then stored = RemoteControlSettings.Off
        Dim cat As RemoteControlVerbCatalogue = TryCast(_ports.Catalogue, RemoteControlVerbCatalogue)
        If cat IsNot Nothing Then stored = stored.MigrateForCatalogue(cat.Verbs())
        Return stored.WithListening(_ports.Switch.IsOn).WithAccessMode(CurrentAccessMode())
    End Function

    Private Function CurrentAccessMode() As RemoteControlAccessMode
        Return If(_ports.AccessMode Is Nothing, RemoteControlAccessMode.Strict, _ports.AccessMode.Mode)
    End Function

    ''' <summary>Changes the stored grants of this entry in one step (load, change, save under the target's lock), so a tick in the
    ''' program's window and a reconcile of a directory change never overwrite each other. True when it is saved or nothing changed;
    ''' False when the store could not be written.</summary>
    Public Function UpdateSettings(change As Func(Of RemoteControlSettings, RemoteControlSettings)) As Boolean
        If change Is Nothing Then Throw New ArgumentNullException(NameOf(change))
        Dim didSave As Boolean = False
        Dim result As Boolean = True
        SyncLock _settingsGate
            Dim current As RemoteControlSettings = _ports.Store.Load()
            If current Is Nothing Then current = RemoteControlSettings.Off
            Dim cat As RemoteControlVerbCatalogue = TryCast(_ports.Catalogue, RemoteControlVerbCatalogue)
            Dim prepared As RemoteControlSettings = If(cat IsNot Nothing, current.MigrateForCatalogue(cat.Verbs()), current)
            Dim changed As RemoteControlSettings = change.Invoke(prepared)
            If changed Is Nothing OrElse Object.ReferenceEquals(changed, prepared) Then Return True
            If cat IsNot Nothing Then changed = changed.MigrateForCatalogue(cat.Verbs())
            Try
                _ports.Store.Save(changed)
                didSave = True
            Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
                _ports.Log.Invoke("Remote command grants could not be saved")
                result = False
            End Try
        End SyncLock
        If didSave Then NotifyPermissionsChanged()
        Return result
    End Function

    ''' <summary>Rule 9: the account's directory changed. A controller that is gone from the account, no longer holds `e2e-v1` or
    ''' presents another key drops out of the list with its grants and the file is saved. Nothing happens while the directory has not
    ''' been read. Call it from the session's DirectoryChanged event.</summary>
    Public Function OnDirectoryChanged(session As ExchangeControlSession) As Boolean
        If session Is Nothing Then Throw New ArgumentNullException(NameOf(session))
        Return OnDirectoryChanged(New ExchangeSessionCommandChannel(session))
    End Function

    Public Function OnDirectoryChanged(channel As IExchangeCommandChannel) As Boolean
        If channel Is Nothing Then Throw New ArgumentNullException(NameOf(channel))
        Volatile.Write(_latestChannel, channel)
        Dim devices As IReadOnlyList(Of RemoteControlDirectoryDevice) = channel.DirectoryDevices()
        If devices Is Nothing Then Return False
        Dim cat As RemoteControlVerbCatalogue = TryCast(_ports.Catalogue, RemoteControlVerbCatalogue)
        Dim catVerbs As IReadOnlyList(Of RemoteControlVerbInfo) = If(cat Is Nothing, Array.Empty(Of RemoteControlVerbInfo)(), cat.Verbs())
        Dim inherited As IReadOnlyList(Of RemoteControlGrant) = Nothing
        Dim saved As Boolean = UpdateSettings(
            Function(settings)
                Dim currentInherited As IReadOnlyList(Of RemoteControlGrant) = Nothing
                Dim nextSettings As RemoteControlSettings = settings.Reconcile(
                    _entryId, devices, catVerbs, channel.OwnDeviceId, currentInherited,
                    allowInheritance:=_ports.Switch.IsOn AndAlso CurrentAccessMode() = RemoteControlAccessMode.Strict)
                inherited = currentInherited
                Return nextSettings
            End Function)
        If saved AndAlso inherited IsNot Nothing AndAlso inherited.Count > 0 Then
            For Each grant As RemoteControlGrant In inherited
                Dim summaryToken As String = SummarizeInheritedGrant(grant, catVerbs)
                WritePersonLog(RemoteControlLogWriter.InheritedFromNewDevices(_ports.Clock.Invoke(), grant.DeviceName, grant.DeviceId, summaryToken))
                _ports.Log.Invoke("Remote command grants inherited from new-devices template for " & ExchangeIds.ForLog(grant.DeviceId))
            Next
            _ports.OnInheritedDevices?.Invoke(inherited)
        End If
        NotifyPermissionsChanged()
        Return saved
    End Function

    Friend Shared Function SummarizeInheritedGrant(grant As RemoteControlGrant, verbs As IReadOnlyList(Of RemoteControlVerbInfo)) As String
        If grant Is Nothing OrElse verbs Is Nothing OrElse verbs.Count = 0 Then Return "custom"
        Dim safeOnly As Boolean = True
        Dim allMax As Boolean = True
        For Each v As RemoteControlVerbInfo In verbs
            Dim lvl As RemoteControlGrantLevel = grant.LevelFor(v, verbs)
            Dim maxLvl As RemoteControlGrantLevel = RemoteControlGrantLevels.ClampFor(v.Confirm, RemoteControlGrantLevel.Always)
            If lvl <> maxLvl Then allMax = False
            If v.Risk = RemoteControlRisk.Safe Then
                If lvl <> maxLvl Then safeOnly = False
            Else
                If lvl <> RemoteControlGrantLevel.NoAccess Then safeOnly = False
            End If
        Next
        If safeOnly Then Return "safe"
        If allMax Then Return "all"
        Return "custom"
    End Function

    ' --- the queue ---

    ''' <summary>Queues a `command-request` frame. The returned task ends when that request has been handled (answered, refused or
    ''' dropped); a caller that does not care ignores it. It never throws for a bad frame.</summary>
    Public Function HandleRequestAsync(session As ExchangeControlSession, message As ExchangeEnvelope, ct As CancellationToken) As Task
        If session Is Nothing Then Throw New ArgumentNullException(NameOf(session))
        Return HandleRequestAsync(New ExchangeSessionCommandChannel(session), message, ct)
    End Function

    Public Function HandleRequestAsync(channel As IExchangeCommandChannel, message As ExchangeEnvelope, ct As CancellationToken) As Task
        If channel Is Nothing Then Throw New ArgumentNullException(NameOf(channel))
        If message Is Nothing Then Throw New ArgumentNullException(NameOf(message))
        Dim item As New PendingRequest(channel, message, ct)
        Dim startConsumer As Boolean = False
        Dim refused As Boolean = False
        Dim startOob As Boolean = False
        SyncLock _queueGate
            If _disposed OrElse _queue.Count >= MaxQueued Then
                refused = True
            Else
                _queue.AddLast(item)
                If Not _draining Then
                    _draining = True
                    startConsumer = True
                Else
                    startOob = ScheduleOutOfBandScanLocked()
                End If
            End If
        End SyncLock
        If refused Then
            _ports.Log.Invoke("Remote command frame dropped (queue full or stopped)")
            item.Done.TrySetResult(False)
            Return item.Done.Task
        End If
        If startConsumer Then Task.Run(Function() DrainAsync())
        If startOob Then Task.Run(Function() ServeOutOfBandAsync())
        Return item.Done.Task
    End Function

    Private Function ScheduleOutOfBandScanLocked() As Boolean
        If _disposed Then Return False
        If _oobRunning Then
            _oobRescan = True
            Return False
        End If
        _oobRunning = True
        _oobRescan = False
        Return True
    End Function

    Private Async Function DrainAsync() As Task
        Do
            Dim item As PendingRequest = Nothing
            SyncLock _queueGate
                If _queue.Count = 0 OrElse _disposed Then
                    _draining = False
                    Exit Do
                End If
                item = _queue.First.Value
                _queue.RemoveFirst()
            End SyncLock
            Await HandleOneAsync(item).ConfigureAwait(False)
        Loop
    End Function

    Private Async Function HandleOneAsync(item As PendingRequest) As Task
        Try
            Await ProcessAsync(item).ConfigureAwait(False)
            item.Done.TrySetResult(True)
        Catch ex As OperationCanceledException
            item.Done.TrySetResult(False)
        Catch ex As Exception
            ' the consumer must outlive one bad request; the person's log and the answer are the record
            _ports.Log.Invoke("Remote command request ended without an answer")
            item.Done.TrySetResult(False)
        End Try
    End Function

    ' --- rules 12 and 38: out-of-band bypass for `device power-cancel`, `share peer-copy-status`, and `share peer-copy-cancel` ---

    ''' <summary>True for verbs eligible to bypass the serial queue while slow verbs or consent prompts are active.</summary>
    Friend Shared Function IsOutOfBandVerb(verb As String) As Boolean
        Return String.Equals(verb, PowerCancelVerb, StringComparison.Ordinal) OrElse
               IsImmediateOutOfBandVerb(verb)
    End Function

    ''' <summary>True for rule 38 status/cancel verbs that bypass any occupied serial queue slot without waiting for a countdown.</summary>
    Private Shared Function IsImmediateOutOfBandVerb(verb As String) As Boolean
        Return String.Equals(verb, RemoteControlPeerCopyVerbs.Status, StringComparison.Ordinal) OrElse
               String.Equals(verb, RemoteControlPeerCopyVerbs.Cancel, StringComparison.Ordinal)
    End Function

    ''' <summary>Scans waiting queue entries and dispatches eligible out-of-band verbs immediately under all protocol rules
    ''' (rules 4, 8, 9, 10, 11, time window, and replay ring). Every other verb stays strictly in arrival order.</summary>
    Private Async Function ServeOutOfBandAsync() As Task
        Do
            Dim item As PendingRequest = Nothing
            Dim needsPeek As Boolean = False
            Dim claimPowerCancel As Boolean = False
            SyncLock _queueGate
                If _disposed Then
                    _oobRunning = False
                    _oobRescan = False
                    Return
                End If
                For Each waiting As PendingRequest In _queue
                    If Not waiting.Peeked Then
                        waiting.Peeked = True
                        item = waiting
                        needsPeek = True
                        Exit For
                    End If
                    If _powerRunning AndAlso Not waiting.OutOfBandClaimed AndAlso
                       String.Equals(waiting.PeekedVerb, PowerCancelVerb, StringComparison.Ordinal) Then
                        waiting.OutOfBandClaimed = True
                        item = waiting
                        claimPowerCancel = True
                        Exit For
                    End If
                Next
                If item Is Nothing Then
                    If _oobRescan Then
                        _oobRescan = False
                        Continue Do
                    End If
                    _oobRunning = False
                    Return
                End If
            End SyncLock

            Dim verb As String = item.PeekedVerb
            If needsPeek Then
                verb = TryPeekOutOfBandVerb(item)
                SyncLock _queueGate
                    item.PeekedVerb = verb
                    If _disposed Then
                        _oobRunning = False
                        _oobRescan = False
                        Return
                    End If
                End SyncLock
            End If

            If IsImmediateOutOfBandVerb(verb) Then
                Dim removed As Boolean = False
                SyncLock _queueGate
                    If Not _disposed Then removed = _queue.Remove(item)
                End SyncLock
                If removed Then
                    Dim dispatched As PendingRequest = item
                    Dim ignored As Task = Task.Run(Function() HandleOneAsync(dispatched))
                End If
            ElseIf claimPowerCancel OrElse (String.Equals(verb, PowerCancelVerb, StringComparison.Ordinal) AndAlso IsPowerRunning()) Then
                If Not claimPowerCancel Then
                    SyncLock _queueGate
                        If item.OutOfBandClaimed Then Continue Do
                        item.OutOfBandClaimed = True
                    End SyncLock
                End If
                Await UntilCountdownStandsAsync().ConfigureAwait(False)
                Dim removed As Boolean = False
                SyncLock _queueGate
                    If Not _disposed Then removed = _queue.Remove(item)
                End SyncLock
                If removed Then
                    Dim dispatched As PendingRequest = item
                    Dim ignored As Task = Task.Run(Function() HandleOneAsync(dispatched))
                End If
            End If
        Loop
    End Function

    Private Function IsPowerRunning() As Boolean
        SyncLock _queueGate
            Return _powerRunning
        End SyncLock
    End Function

    ''' <summary>A cancel that was already waiting when the power verb got its turn must find the countdown, not the moment before
    ''' it. Ends at once when the verb has ended.</summary>
    Private Async Function UntilCountdownStandsAsync() As Task
        For i As Integer = 1 To 50
            SyncLock _queueGate
                If Not _powerRunning Then Return
            End SyncLock
            If RemotePowerPending.Standing Then Return
            Await Task.Delay(20).ConfigureAwait(False)
        Next
    End Function

    ''' <summary>Opens the sealed request only to inspect whether it names an out-of-band verb; who may ask it is judged
    ''' when ProcessAsync handles it. Returns empty string on any malformed or untrusted frame.</summary>
    Private Shared Function TryPeekOutOfBandVerb(item As PendingRequest) As String
        Dim requestId As String = If(item.Message.Text("requestId"), String.Empty)
        Dim box As ExchangeSealedBox = Nothing
        If Not IsValidRequestId(requestId) OrElse Not ExchangeSealedBox.TryParse(If(item.Message.Record("box"), String.Empty), box) Then Return String.Empty
        Dim clear As Byte() = Nothing
        Try
            clear = OpenBox(item.Channel, box, requestId, item.Channel.TrustedKeyOf(box.FromDeviceId))
            If clear Is Nothing Then Return String.Empty
            Dim request As RemoteControlRequest = RemoteControlRequestParser.Parse(clear).Request
            If request IsNot Nothing AndAlso IsOutOfBandVerb(request.Verb) Then Return request.Verb
            Return String.Empty
        Catch ex As Exception
            Return String.Empty      ' its own turn decides what it is
        Finally
            If clear IsNot Nothing Then Array.Clear(clear, 0, clear.Length)
        End Try
    End Function

    Private Sub SetPowerRunning(running As Boolean)
        Dim startOob As Boolean = False
        SyncLock _queueGate
            _powerRunning = running
            If running Then startOob = ScheduleOutOfBandScanLocked()
        End SyncLock
        If startOob Then Task.Run(Function() ServeOutOfBandAsync())
    End Sub

    ' --- one request ---

    Private Async Function ProcessAsync(item As PendingRequest) As Task
        Using linked As CancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token, item.Ct)
            Dim ct As CancellationToken = linked.Token
            Dim channel As IExchangeCommandChannel = item.Channel
            Dim clearFrom As String = If(item.Message.Text("fromDeviceId"), String.Empty)
            Dim requestId As String = If(item.Message.Text("requestId"), String.Empty)
            Dim boxJson As String = If(item.Message.Record("box"), String.Empty)
            If Not IsValidRequestId(requestId) OrElse boxJson.Length = 0 Then
                _ports.Log.Invoke("Remote command frame dropped (no usable request id or box)")
                Return
            End If

            Dim box As ExchangeSealedBox = Nothing
            Dim clear As Byte() = Nothing
            Dim trustedKey As String = Nothing
            If ExchangeSealedBox.TryParse(boxJson, box) AndAlso (clearFrom.Length = 0 OrElse String.Equals(clearFrom, box.FromDeviceId, StringComparison.Ordinal)) Then
                trustedKey = channel.TrustedKeyOf(box.FromDeviceId)
                clear = OpenBox(channel, box, requestId, trustedKey)
            End If
            If clear Is Nothing Then
                _ports.Log.Invoke("Remote command box dropped (sealed-failed)")
                WritePersonLog(RemoteControlLogWriter.SealedFailed(_ports.Clock.Invoke(), clearFrom))
                Return
            End If

            Dim parsed As RemoteControlParseOutcome = Nothing
            Try
                parsed = RemoteControlRequestParser.Parse(clear)
            Finally
                Array.Clear(clear, 0, clear.Length)
            End Try

            Dim controllerId As String = box.FromDeviceId
            Dim settings As RemoteControlSettings = Snapshot()
            Dim grant As RemoteControlGrant = settings.Controller(_entryId, controllerId)
            Dim controllerName As String = If(grant Is Nothing, String.Empty, grant.DeviceName)
            Dim devices = channel.DirectoryDevices()
            If devices IsNot Nothing Then
                For Each device As RemoteControlDirectoryDevice In devices
                    If device.DeviceId = controllerId AndAlso device.KeyId = trustedKey AndAlso device.DeviceName.Length > 0 Then
                        controllerName = device.DeviceName
                        Exit For
                    End If
                Next
            End If

            Dim controller As New RemoteControlControllerRef(controllerId, trustedKey, controllerName)
            Dim inbound As New RemoteControlInbound(_entryId, controller, requestId, parsed)

            EnsureRingLoaded()
            Dim answer As RemoteControlAnswer = Await DecideAsync(item, inbound, settings, controllerName, ct).ConfigureAwait(False)

            Dim request As RemoteControlRequest = parsed.Request
            Dim verbInfo As RemoteControlVerbInfo = If(request Is Nothing, Nothing, _ports.Catalogue.TryGet(request.Verb))
            WritePersonLog(RemoteControlLogWriter.ForRequest(_ports.Clock.Invoke(), controllerName, controllerId, request, verbInfo, answer))

            Try
                If Not Await SendAnswerAsync(channel, requestId, controllerId, trustedKey, answer, ct).ConfigureAwait(False) Then
                    _ports.Log.Invoke("Remote command answer was not sent")
                End If
            Finally
                Dim completion As IRemoteControlAfterAnswer = TryCast(_ports.Runner, IRemoteControlAfterAnswer)
                If completion IsNot Nothing AndAlso item.RanVerb AndAlso
                   (answer.Status = RemoteControlStatus.Done OrElse answer.Status = RemoteControlStatus.Accepted) Then
                    completion.AfterAnswer(request.Verb)
                End If
            End Try
        End Using
    End Function

    ''' <summary>The clear bytes of the box, or Nothing when it does not open for this device, this request and the key trusted for
    ''' its sender.</summary>
    Private Shared Function OpenBox(channel As IExchangeCommandChannel, box As ExchangeSealedBox, requestId As String, trustedKey As String) As Byte()
        Using ownKey As ExchangeDeviceKey = channel.LoadOwnKey()
            If ownKey Is Nothing Then Return Nothing
            Dim result As ExchangeSealedOpenResult = ExchangeSealedBoxes.Open(box, channel.OwnDeviceId, ownKey, ExchangeSealedContext.Command(requestId),
                                                                              Function(deviceId As String) trustedKey)
            Dim clear As Byte() = Nothing
            If result.Succeeded AndAlso result.Payload IsNot Nothing Then
                clear = result.Payload
                result.Payload = Nothing
            End If
            result.Wipe()
            Return clear
        End Using
    End Function

    Private Async Function DecideAsync(item As PendingRequest, inbound As RemoteControlInbound, settings As RemoteControlSettings, controllerName As String, ct As CancellationToken) As Task(Of RemoteControlAnswer)
        Dim decision As RemoteControlDecision = JudgeCurrent(item.Channel, settings, inbound, False)
        Dim consentOutcome As RemoteControlConsentOutcome = RemoteControlConsentOutcome.Allow

        If decision.Kind = RemoteControlDecisionKind.NeedConsent Then
            Dim validator As IRemoteControlPreValidator = TryCast(_ports.Runner, IRemoteControlPreValidator)
            If validator IsNot Nothing Then
                Dim preRefusal As RemoteControlAnswer = validator.ValidateBeforeConsent(decision.Request.Verb, ArgsJson(decision.Request))
                If preRefusal IsNot Nothing Then
                    RecordInRing(inbound, decision.Request, preRefusal)
                    Return preRefusal
                End If
            End If
            consentOutcome = Await AskOutcomeAsync(inbound, decision, controllerName, ct).ConfigureAwait(False)
            If consentOutcome = RemoteControlConsentOutcome.Declined Then
                Dim declined As RemoteControlAnswer = RemoteControlAnswer.FromRefusal(RemoteControlRefusal.Declined)
                RecordInRing(inbound, decision.Request, declined)
                Return declined
            End If
            ' rule 9: the request is judged against the grants as they stand when the ask is answered (R10b)
            decision = JudgeCurrent(item.Channel, Snapshot(), inbound, True)
        End If

        Select Case decision.Kind
            Case RemoteControlDecisionKind.Refuse
                Dim refusal As RemoteControlAnswer = decision.AnswerToSend()
                If decision.RecordInRing Then RecordInRing(inbound, decision.Request, refusal)
                Return refusal
            Case RemoteControlDecisionKind.Replay
                Return decision.AnswerToSend()
            Case Else
                Return Await RunVerbAsync(item, inbound, decision, consentOutcome, ct).ConfigureAwait(False)
        End Select
    End Function

    Private Function IsVerifiedPersonalMember(settings As RemoteControlSettings, controller As RemoteControlControllerRef) As Boolean
        If settings Is Nothing OrElse settings.AccessMode <> RemoteControlAccessMode.Personal Then Return False
        If controller Is Nothing OrElse String.IsNullOrEmpty(controller.KeyId) Then Return False
        If _ports.IsPersonalCircleMember Is Nothing Then Return False
        Return _ports.IsPersonalCircleMember.Invoke(controller.DeviceId)
    End Function

    Private Function WithPersonalVerification(settings As RemoteControlSettings, inbound As RemoteControlInbound) As RemoteControlInbound
        Dim verified As Boolean = IsVerifiedPersonalMember(settings, inbound.Controller)
        If verified = inbound.Controller.IsVerifiedCircleMember Then Return inbound
        Dim controller As New RemoteControlControllerRef(inbound.Controller.DeviceId, inbound.Controller.KeyId, inbound.Controller.DeviceName, verified)
        Return New RemoteControlInbound(inbound.EntryId, controller, inbound.RequestId, inbound.Parsed)
    End Function

    Private Function JudgeCurrent(channel As IExchangeCommandChannel, settings As RemoteControlSettings,
                                  inbound As RemoteControlInbound, consentGiven As Boolean) As RemoteControlDecision
        Dim stillTrusted As String = channel.TrustedKeyOf(inbound.Controller.DeviceId)
        If Not String.Equals(stillTrusted, inbound.Controller.KeyId, StringComparison.Ordinal) Then
            Return RemoteControlDecision.Refused(RemoteControlRefusal.NotPermitted, False, inbound.Parsed.Request)
        End If
        Dim evaluated As RemoteControlInbound = WithPersonalVerification(settings, inbound)
        Return RemoteControlJudge.Judge(settings, evaluated, _ports.Clock.Invoke(), _ports.Catalogue, _ports.Ring, consentGiven)
    End Function

    ''' <summary>Rule 12: rules 8 and 9 again for a request that waited, right before its action.</summary>
    Private Function StillPermitted(channel As IExchangeCommandChannel, inbound As RemoteControlInbound, verb As RemoteControlVerbInfo) As Boolean
        Dim snap As RemoteControlSettings = Snapshot()
        Dim evaluated As RemoteControlInbound = WithPersonalVerification(snap, inbound)
        Return String.Equals(channel.TrustedKeyOf(inbound.Controller.DeviceId), inbound.Controller.KeyId, StringComparison.Ordinal) AndAlso
               RemoteControlJudge.StillPermitted(snap, evaluated, verb, _ports.Catalogue)
    End Function

    ''' <summary>Builds a live per-command <c>remote.access</c> lookup for the asking controller (REMOTE-CONTROL 0.20 rule 7, 0.29 rule 32).</summary>
    Private Function BuildAccessLookup(controller As RemoteControlControllerRef) As Func(Of String, String)
        Dim snap As RemoteControlSettings = Snapshot()
        Dim cat As RemoteControlVerbCatalogue = TryCast(_ports.Catalogue, RemoteControlVerbCatalogue)
        If IsVerifiedPersonalMember(snap, controller) Then
            Return Function(verbName As String)
                       If cat Is Nothing OrElse cat.TryGet(verbName) Is Nothing Then Return RemoteControlGrantLevels.Token(RemoteControlGrantLevel.NoAccess)
                       Return RemoteControlGrantLevels.Token(RemoteControlGrantLevel.Always)
                   End Function
        End If
        Dim allVerbs As IReadOnlyList(Of RemoteControlVerbInfo) = If(cat Is Nothing, Array.Empty(Of RemoteControlVerbInfo)(), cat.Verbs())
        Dim grant As RemoteControlGrant = If(controller Is Nothing, Nothing, snap.Controller(_entryId, controller.DeviceId))
        Dim valid As Boolean = snap.ListeningOn AndAlso controller IsNot Nothing AndAlso grant IsNot Nothing AndAlso
                               String.Equals(grant.KeyId, controller.KeyId, StringComparison.Ordinal)
        Return Function(verbName As String)
                   If Not valid OrElse cat Is Nothing Then Return RemoteControlGrantLevels.Token(RemoteControlGrantLevel.NoAccess)
                   Dim info As RemoteControlVerbInfo = cat.TryGet(verbName)
                   If info Is Nothing Then Return RemoteControlGrantLevels.Token(RemoteControlGrantLevel.NoAccess)
                   Return RemoteControlGrantLevels.Token(grant.LevelFor(info, allVerbs))
               End Function
    End Function

    Private Async Function AskOutcomeAsync(inbound As RemoteControlInbound, decision As RemoteControlDecision, controllerName As String, ct As CancellationToken) As Task(Of RemoteControlConsentOutcome)
        Dim prompt As IRemoteControlConsentPrompt = _ports.Prompt
        If prompt Is Nothing Then Return RemoteControlConsentOutcome.Declined
        Dim outcomePrompt As IRemoteControlConsentOutcomePrompt = TryCast(prompt, IRemoteControlConsentOutcomePrompt)
        Dim question As New RemoteControlConsentRequest(_entryId, inbound.Controller.DeviceId, controllerName, decision.Request.Verb,
                                                        ArgsJson(decision.Request), decision.Verb.Risk, decision.Verb.Confirm)
        Using window As CancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(ct)
            Using limit As CancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(ct)
                Dim asking As Task(Of RemoteControlConsentOutcome) = Nothing
                Try
                    If outcomePrompt IsNot Nothing Then
                        asking = outcomePrompt.AskOutcomeAsync(question, window.Token)
                    Else
                        Dim boolTask As Task(Of Boolean) = prompt.AskAsync(question, window.Token)
                        asking = boolTask.ContinueWith(Function(t) If(t.Status = TaskStatus.RanToCompletion AndAlso t.Result,
                                                                      RemoteControlConsentOutcome.Allow,
                                                                      RemoteControlConsentOutcome.Declined),
                                                       TaskContinuationOptions.ExecuteSynchronously)
                    End If
                Catch ex As Exception
                    Return RemoteControlConsentOutcome.Declined
                End Try
                Dim timer As Task = Task.Delay(_ports.ConsentWindow, limit.Token)
                Dim first As Task = Await Task.WhenAny(New Task() {asking, timer}).ConfigureAwait(False)
                If Object.ReferenceEquals(first, asking) Then
                    limit.Cancel()
                    Try
                        Return Await asking.ConfigureAwait(False)
                    Catch ex As Exception
                        Return RemoteControlConsentOutcome.Declined
                    End Try
                End If
                ' the window is over or the target stops: withdraw the question, do not wait for it
                window.Cancel()
                ct.ThrowIfCancellationRequested()
                Return RemoteControlConsentOutcome.Declined
            End Using
        End Using
    End Function

    Private Async Function RunVerbAsync(item As PendingRequest, inbound As RemoteControlInbound, decision As RemoteControlDecision,
                                        consentOutcome As RemoteControlConsentOutcome, ct As CancellationToken) As Task(Of RemoteControlAnswer)
        Dim request As RemoteControlRequest = decision.Request
        Dim ring As RemoteControlRing = _ports.Ring
        Dim controllerId As String = inbound.Controller.DeviceId
        Select Case ring.Begin(controllerId, inbound.RequestId, request.IssuedAt, request.TtlSeconds, _ports.Clock.Invoke())
            Case RemoteControlRingBegin.Started
                Dim answer As RemoteControlAnswer = Nothing
                Dim runner As IRemoteControlVerbRunner = _ports.Runner
                If runner IsNot Nothing Then
                    Dim risk As RemoteControlRisk = decision.Verb.Risk
                    Dim waits As Boolean = risk = RemoteControlRisk.DevicePower
                    If waits Then SetPowerRunning(True)
                    Try
                        Dim commandsRunner As IRemoteControlCommandsWithAccess = If(String.Equals(request.Verb, "commands", StringComparison.Ordinal),
                                                                                  TryCast(runner, IRemoteControlCommandsWithAccess), Nothing)
                        Dim contextRunner As IRemoteControlContextAwareRunner = TryCast(runner, IRemoteControlContextAwareRunner)
                        Dim awareRunner As IRemoteControlConsentAwareRunner = TryCast(runner, IRemoteControlConsentAwareRunner)
                        Dim entryRunner As IRemoteControlEntryAwareRunner = TryCast(runner, IRemoteControlEntryAwareRunner)
                        Dim stillAllowed As Func(Of Boolean) = Function() StillPermitted(If(Volatile.Read(_latestChannel), item.Channel), inbound, decision.Verb)
                        If commandsRunner IsNot Nothing Then
                            answer = Await commandsRunner.RunCommandsAsync(ArgsJson(request), inbound.Controller,
                                                                           BuildAccessLookup(inbound.Controller), ct).ConfigureAwait(False)
                        ElseIf contextRunner IsNot Nothing Then
                            Dim execContext As New RemoteControlExecutionContext(Me, item.Channel, _entryId, inbound.RequestId,
                                                                                 inbound.Controller, request.Verb, consentOutcome, stillAllowed)
                            answer = Await contextRunner.RunWithContextAsync(execContext, ArgsJson(request), ct).ConfigureAwait(False)
                        ElseIf awareRunner IsNot Nothing Then
                            answer = Await awareRunner.RunWithConsentAsync(request.Verb, ArgsJson(request), inbound.Controller, consentOutcome, ct,
                                                                           stillAllowed).ConfigureAwait(False)
                        ElseIf entryRunner IsNot Nothing Then
                            answer = Await entryRunner.RunForEntryAsync(_entryId, request.Verb, ArgsJson(request), inbound.Controller, ct,
                                                                        stillAllowed).ConfigureAwait(False)
                        Else
                            answer = Await runner.RunAsync(request.Verb, ArgsJson(request), inbound.Controller, ct,
                                                           stillAllowed).ConfigureAwait(False)
                        End If
                    Catch ex As OperationCanceledException
                        Throw
                    Catch ex As Exception
                        answer = Nothing
                    Finally
                        If waits Then SetPowerRunning(False)
                    End Try
                End If
                If answer Is Nothing Then answer = RemoteControlAnswer.Failed(Nothing, FailedMessage)
                If Not ring.Complete(controllerId, inbound.RequestId, request.IssuedAt, request.TtlSeconds, answer) Then
                    _ports.Log.Invoke("Remote command ring could not be written after the verb ended")
                    Return RemoteControlAnswer.Failed(Nothing, FailedMessage)
                End If
                item.RanVerb = True
                Return answer
            Case RemoteControlRingBegin.Exists
                Dim entry As RemoteControlRingEntry = ring.TryGet(controllerId, inbound.RequestId, _ports.Clock.Invoke())
                If entry IsNot Nothing AndAlso entry.State = RemoteControlRingState.Completed AndAlso entry.Answer IsNot Nothing Then Return entry.Answer
                Return RemoteControlAnswer.FromRefusal(RemoteControlRefusal.Busy)
            Case RemoteControlRingBegin.Full
                Return RemoteControlAnswer.FromRefusal(RemoteControlRefusal.Busy)
            Case Else
                _ports.Log.Invoke("Remote command ring could not be written before the verb")
                Return RemoteControlAnswer.Failed(Nothing, NotRecordedMessage)
        End Select
    End Function

    ''' <summary>Enters a refusal in the ring (judge: RecordInRing; a declined ask), so a box repeated later is answered the same.</summary>
    Private Sub RecordInRing(inbound As RemoteControlInbound, request As RemoteControlRequest, answer As RemoteControlAnswer)
        If request Is Nothing OrElse answer Is Nothing Then Return
        If Not _ports.Ring.RememberRefusal(inbound.Controller.DeviceId, inbound.RequestId, request.IssuedAt, request.TtlSeconds,
                                          answer, _ports.Clock.Invoke()) Then
            _ports.Log.Invoke("Remote command ring could not be written for a refusal")
        End If
    End Sub

    ''' <summary>Seals the answer to the controller alone (context command-result:requestId) and sends it. A replay is sealed anew.</summary>
    Private Async Function SendAnswerAsync(channel As IExchangeCommandChannel, requestId As String, controllerId As String, controllerKem As String, answer As RemoteControlAnswer, ct As CancellationToken) As Task(Of Boolean)
        Dim plain As Byte() = answer.ToClearBytes()
        Try
            Using ownKey As ExchangeDeviceKey = channel.LoadOwnKey()
                If ownKey Is Nothing Then Return False
                Dim recipients As New List(Of ExchangeSealedRecipient) From {New ExchangeSealedRecipient(controllerId, controllerKem)}
                Dim sealResult As ExchangeSealResult = ExchangeSealedBoxes.Seal(plain, ExchangeSealedContext.CommandResult(requestId), channel.OwnDeviceId, ownKey, recipients)
                If Not sealResult.Succeeded OrElse sealResult.Box Is Nothing Then Return False
                Dim env As New ExchangeEnvelope(ExchangeEnvelopeTypes.CommandResult)
                env.SetText("toDeviceId", controllerId).SetText("requestId", requestId).SetRecord("box", sealResult.Box.ToJson())
                Return Await channel.SendAsync(env, ct).ConfigureAwait(False)
            End Using
        Finally
            Array.Clear(plain, 0, plain.Length)
        End Try
    End Function

    Private Sub WritePersonLog(entry As RemoteControlLogEntry)
        Try
            RemoteControlLogWriter.Write(_ports.PersonLog, entry)
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            _ports.Log.Invoke("Remote command log line could not be written")
        End Try
    End Sub

    Private Sub EnsureRingLoaded()
        SyncLock _ringLoadGate
            If _ringLoaded Then Return
            _ringLoaded = True
            If Not _ports.Ring.Load(_ports.Clock.Invoke()) Then _ports.Log.Invoke("Remote command ring is unreadable. Remote verbs are disabled for this entry.")
        End SyncLock
    End Sub

    ''' <summary>The request id of the frame: 1 to 64 characters of a-z, A-Z, 0-9, _ and - (the Go relay's rule).</summary>
    Friend Shared Function IsValidRequestId(requestId As String) As Boolean
        If String.IsNullOrEmpty(requestId) OrElse requestId.Length > 64 Then Return False
        For Each c As Char In requestId
            Dim ok As Boolean = (c >= "a"c AndAlso c <= "z"c) OrElse (c >= "A"c AndAlso c <= "Z"c) OrElse (c >= "0"c AndAlso c <= "9"c) OrElse c = "_"c OrElse c = "-"c
            If Not ok Then Return False
        Next
        Return True
    End Function

    ''' <summary>The request's arguments as one JSON object text (names escaped, values as the controller sent them).</summary>
    Friend Shared Function ArgsJson(request As RemoteControlRequest) As String
        Using stream As New MemoryStream()
            Using writer As New Utf8JsonWriter(stream)
                writer.WriteStartObject()
                For Each arg As RemoteControlArg In request.Args
                    writer.WritePropertyName(arg.Name)
                    writer.WriteRawValue(arg.RawJson, skipInputValidation:=True)
                Next
                writer.WriteEndObject()
            End Using
            Return Encoding.UTF8.GetString(stream.ToArray())
        End Using
    End Function

    ''' <summary>Stops the consumer: the request in progress is cancelled, live permission watches revoke, and the frames waiting are dropped unanswered.</summary>
    Public Sub Dispose() Implements IDisposable.Dispose
        Dim pending As New List(Of PendingRequest)()
        SyncLock _queueGate
            If _disposed Then Return
            _disposed = True
            pending.AddRange(_queue)
            _queue.Clear()
            _oobRescan = False
        End SyncLock
        RemoveHandler _ports.Switch.Changed, AddressOf OnPolicyStateChanged
        If _ports.AccessMode IsNot Nothing Then RemoveHandler _ports.AccessMode.Changed, AddressOf OnPolicyStateChanged
        Dim watches As ExchangeCommandPermissionWatch()
        SyncLock _watchGate
            watches = _watches.ToArray()
            _watches.Clear()
        End SyncLock
        For Each watch As ExchangeCommandPermissionWatch In watches
            watch.ForceRevoke()
        Next
        _lifetime.Cancel()
        For Each item As PendingRequest In pending
            item.Done.TrySetResult(False)
        Next
    End Sub

    Public Overrides Function ToString() As String
        Return NameOf(ExchangeCommandTarget)
    End Function

End Class

''' <summary>The session hooks of an entry that takes commands: routes `command-request` to the target and leaves every other frame
''' to the hooks the entry already has (<paramref name="inner"/>).</summary>
Friend NotInheritable Class ExchangeCommandHooks
    Implements IExchangeSessionHooks

    Private ReadOnly _target As ExchangeCommandTarget
    Private ReadOnly _inner As IExchangeSessionHooks

    Public Sub New(target As ExchangeCommandTarget, Optional inner As IExchangeSessionHooks = Nothing)
        If target Is Nothing Then Throw New ArgumentNullException(NameOf(target))
        _target = target
        _inner = inner
    End Sub

    Public Function OnWelcomeAsync(session As ExchangeControlSession, ct As CancellationToken) As Task Implements IExchangeSessionHooks.OnWelcomeAsync
        If _inner Is Nothing Then Return Task.CompletedTask
        Return _inner.OnWelcomeAsync(session, ct)
    End Function

    Public Sub OnMessage(session As ExchangeControlSession, message As ExchangeEnvelope) Implements IExchangeSessionHooks.OnMessage
        If message IsNot Nothing AndAlso message.Is(ExchangeEnvelopeTypes.CommandRequest) Then
            ' queued; the target answers on its own task and never throws into the session's reader
            _target.HandleRequestAsync(session, message, CancellationToken.None)
            Return
        End If
        If _inner IsNot Nothing Then _inner.OnMessage(session, message)
    End Sub

    Public Overrides Function ToString() As String
        Return NameOf(ExchangeCommandHooks)
    End Function

End Class
#End If
