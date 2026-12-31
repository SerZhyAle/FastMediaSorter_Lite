#If Not NETFRAMEWORK Or EXCHANGEKIT_CORE Then
Option Strict On

Imports System.Collections.Generic
Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks

' Ticket 187 T-3 and rules 5, 7, 8. The viewer's OWN session with one server for one entry - the road that replaces the Share
' Manager's agent for the consumer (Q187-1: one road, never "the agent's when it runs").
'
'   - It answers the three questions the "My devices" feed and the sync ask (state, directory, access - the shape of the viewer's
'     IExchangeAgentApi, which a thin adapter in src\Resources puts over this class), from the entry's own control stream, so the view and the
'     sync are unchanged above it. It lives in the shared library so the Share Manager's tests drive it against the same stub server.
'   - The control stream is open only while a LEASE is held - the directory view is open, or an attached resource is being opened
'     (rule 8) - and `bye` is said when the last lease ends. Nothing keeps a connection to a server for a feature nobody opened.
'   - The token comes from the entry's own DPAPI store; with none (a revoked device, a removed token) the state is `SignInAgain`
'     and nothing connects. A `device-revoked` answer discards the token and leaves the entry (the user signs in again with the
'     server and login already known).
'   - The directory is the account's full list with THIS entry's device removed (its own records are hidden from it, 9.1); another
'     program's records on the same machine are another device's, which is how this PC's shared folders appear next to the others.
'   - The entry holds its own device key (DEVICE-EXCHANGE 27 item DF), so a box sealed to this device opens here (items DI, DP). An
'     entry enrolled before it had a key presents its first one on its own over the live stream (ExchangeKeyUpgrade), and an access
'     request waits the short while the producers need to seal to the new key instead of refusing in that moment.
'
' It never logs a server, a login, a fingerprint, a token or an `access` - only names of states and the log form of an id.

Friend NotInheritable Class ExchangeEntrySession
    Implements IDisposable

    ''' <summary>Longest an access request waits for the first directory of a session opened just for it.</summary>
    Friend Const AccessOpenWaitMs As Integer = 12000

    Private ReadOnly _entry As ExchangeEntry
    Private ReadOnly _ports As ExchangeConsumerPorts
    Private ReadOnly _configure As Action(Of ExchangeControlOptions)
    Private ReadOnly _gate As New Object()
    Private _session As ExchangeControlSession
    Private _cts As CancellationTokenSource
    Private _run As Task
    Private _adoptedReady As Task
    Private _leases As Integer
    Private _closeCompletion As TaskCompletionSource(Of Boolean)
    Private _idleState As ExchangeAgentState = ExchangeAgentState.Stopped
    Private _idleReason As String = ""
    Private _lastReportedState As ExchangeAgentState = ExchangeAgentState.Stopped
    Private _lastReportedReason As String = ""
    Private _hasReportedState As Boolean
    Private _disposed As Boolean
    Private _waiter As TaskCompletionSource(Of Boolean)
    Private ReadOnly _upgradeGate As New ExchangeKeyUpgradeGate()
    ''' <summary>Paces the refresh of the declaration of `command-v1` on its own, apart from the key upgrade (FMSWIN-0373 P5).</summary>
    Private ReadOnly _declarationGate As New ExchangeKeyUpgradeGate()
    ''' <summary>Keeps what the server lists for this device equal to what this build can declare (DEVICE-EXCHANGE item JM).</summary>
    Private ReadOnly _capabilityDeclaration As ExchangeCapabilityDeclaration
    ''' <summary>The old stream is gone and the new one is being enrolled: nobody may start another session meanwhile.</summary>
    Private _swapping As Boolean
    Private _swapCompletion As TaskCompletionSource(Of Boolean)
    Private _trust As IExchangeSealedTrustStore
    Private _retainedPeers As IExchangeRetainedPeersStore

    ''' <summary>Raised outside the session lock when the entry's effective state or reason code changes.</summary>
    Friend Event ConnectionStateChanged As EventHandler(Of ExchangeAgentStateInfo)

    ''' <summary>Longest an access request waits for the session and for a producer to seal to this device. A test shortens it.</summary>
    Friend Property AccessWaitMs As Integer = AccessOpenWaitMs

    ''' <param name="configure">A test's way to shorten the keepalive, the backoff and the clock of the control session.</param>
    Friend Sub New(entry As ExchangeEntry, ports As ExchangeConsumerPorts, Optional configure As Action(Of ExchangeControlOptions) = Nothing)
        If entry Is Nothing Then Throw New ArgumentNullException(NameOf(entry))
        _entry = entry
        _ports = If(ports, New ExchangeConsumerPorts())
        _configure = configure
        _capabilityDeclaration = New ExchangeCapabilityDeclaration(_ports.CommandDeclared)
        ' the person's own change of the switch asks for the refresh of what this device declares; the session lets go of it in Dispose
        If _ports.CommandSwitch IsNot Nothing Then AddHandler _ports.CommandSwitch.Changed, AddressOf OnCommandSwitchChanged
        If _ports.AccessMode IsNot Nothing Then AddHandler _ports.AccessMode.Changed, AddressOf OnCommandSwitchChanged
    End Sub

    Friend ReadOnly Property Entry As ExchangeEntry
        Get
            Return _entry
        End Get
    End Property

    ''' <summary>The `publicEndpoint` of the last `welcome` ("" while there is no stream): what the server says the clients' address is.
    ''' Ask 2 of the entries proposal: the caller compares it with the entry's own address and offers the in-place edit - never a silent switch.</summary>
    Friend ReadOnly Property PublicEndpoint As String
        Get
            Dim s As ExchangeControlSession = Current()
            Return If(s Is Nothing, "", s.PublicEndpoint)
        End Get
    End Property

    ''' <summary>A hold on the session: it opens with the first lease and closes (with `bye`) when the last one is disposed.</summary>
    Friend Function Lease() As IDisposable
        Dim pending As ExchangeAgentStateInfo = Nothing
        SyncLock _gate
            If _disposed OrElse _closeCompletion IsNot Nothing Then Return New LeaseToken(Nothing)
            _leases += 1
            If _session Is Nothing AndAlso Not _swapping Then pending = StartLocked()
        End SyncLock
        RaiseStateChange(pending)
        Return New LeaseToken(Me)
    End Function

    Private NotInheritable Class LeaseToken
        Implements IDisposable

        Private _owner As ExchangeEntrySession

        Friend Sub New(owner As ExchangeEntrySession)
            _owner = owner
        End Sub

        Public Sub Dispose() Implements IDisposable.Dispose
            Dim o As ExchangeEntrySession = Interlocked.Exchange(_owner, Nothing)
            If o IsNot Nothing Then o.ReleaseLease()
        End Sub
    End Class

    Private Sub ReleaseLease()
        Dim stopIt As Boolean
        SyncLock _gate
            If _leases > 0 Then _leases -= 1
            stopIt = _leases = 0 AndAlso (_session IsNot Nothing OrElse _closeCompletion IsNot Nothing)
        End SyncLock
        If stopIt Then
            Dim t As Task = StopAsync()
        End If
    End Sub

    ' ---- the session ----------------------------------------------------------------------------------------

    ''' <param name="adopted">A stream `enroll` just opened: the session's first connection, instead of a `hello`. This method owns it.</param>
    Private Function StartLocked(Optional adopted As ExchangeOpenResult = Nothing) As ExchangeAgentStateInfo
        Dim address As ExchangeServerAddress = Nothing
        Dim token As String = ""
        If Not _entry.TryGetAddress(address) OrElse Not _ports.Entries.TokenStoreFor(_entry.Id).TryLoad(_entry.DeviceId, token) Then
            _idleState = ExchangeAgentState.SignInAgain
            _idleReason = "no-token"
            If adopted IsNot Nothing Then adopted.Dispose()
            Return CaptureStateChangeLocked(_idleState, _idleReason)
        End If
        Dim keys As IExchangeDeviceKeyStore = _ports.Entries.DeviceKeysFor(_entry.Id)
        Dim ownKem As String = ""
        Using key As ExchangeDeviceKey = keys.TryLoad(_entry.DeviceId)
            If key IsNot Nothing Then ownKem = key.Kem
        End Using
        Dim options As New ExchangeControlOptions With {
            .Server = address, .Pin = _entry.Pin, .Credentials = New ExchangeDeviceCredentials(_entry.DeviceId, token),
            .ProductVersion = _ports.ProductVersion, .Transport = _ports.Entries.TransportFor(_entry, _ports.Transport), .Log = _ports.Log,
            .OwnKem = ownKem, .SealedTrust = TrustStore(), .RetainedPeers = RetainedPeersStore(), .OwnKey = Function() keys.TryLoad(_entry.DeviceId),
            .Login = _entry.Login, .CircleStore = _ports.Entries.CircleStoreFor(_entry.Id),
            .AccessMode = If(_ports.AccessModeFor Is Nothing, _ports.AccessMode, _ports.AccessModeFor.Invoke(_entry)),
            .OnCircleBoxesPickedUpAsync = _ports.OnCircleBoxesPickedUpAsync}
        If _configure IsNot Nothing Then _configure.Invoke(options)
        Dim session As New ExchangeControlSession(options, HooksForSession())
        AddHandler session.StateChanged, AddressOf OnStateChanged
        AddHandler session.DirectoryChanged, AddressOf OnChanged
        AddHandler session.DeviceRevoked, AddressOf OnRevoked
        _idleState = ExchangeAgentState.Connecting
        _idleReason = ""
        _session = session
        _cts = New CancellationTokenSource()
        Dim cts As CancellationTokenSource = _cts
        If adopted Is Nothing Then
            _run = Task.Run(Function() session.RunAsync(cts.Token))
            Return CaptureStateChangeLocked(_idleState, _idleReason)
        End If

        ' The adopted stream is already authenticated. Close can arrive before its writer is installed.
        Dim ready As New TaskCompletionSource(Of Boolean)(TaskCreationOptions.RunContinuationsAsynchronously)
        Dim markReady As EventHandler = Sub(sender, args)
                                            If session.State = ExchangeAgentState.Online Then ready.TrySetResult(True)
                                        End Sub
        AddHandler session.StateChanged, markReady
        _adoptedReady = ready.Task
        _run = Task.Run(Async Function()
                            Try
                                Await session.RunAsync(cts.Token, adopted).ConfigureAwait(False)
                            Finally
                                RemoveHandler session.StateChanged, markReady
                                ready.TrySetResult(True)
                            End Try
                        End Function)
        Return CaptureStateChangeLocked(_idleState, _idleReason)
    End Function

    ''' <summary>The hooks the program's factory (<see cref="ExchangeConsumerPorts.SessionHooks"/>) makes for a session of this entry, or Nothing
    ''' (no factory, or a factory that failed: the session then runs as before, without hooks).</summary>
    Private Function HooksForSession() As IExchangeSessionHooks
        Dim factory As Func(Of ExchangeEntry, IExchangeSessionHooks) = _ports.SessionHooks
        If factory Is Nothing Then Return Nothing
        Try
            Return factory.Invoke(_entry)
        Catch ex As Exception When Not TypeOf ex Is OutOfMemoryException
            _ports.Log.Invoke("Exchange: the session hooks could not be made: " & ex.GetType().Name)
            Return Nothing
        End Try
    End Function

    ''' <summary>The live control session of this entry, or Nothing while there is none (the viewer's remote-control host reads the directory
    ''' and the devices of the account from it, FMSWIN-0373 P4). Does not start a session: only a lease does.</summary>
    Friend Function LiveControlSession() As ExchangeControlSession
        Return Current()
    End Function

    ''' <summary>The entry's kept first-seen keys: one object for the entry, so that every session of it sees the same trust (item DG).</summary>
    Private Function TrustStore() As IExchangeSealedTrustStore
        SyncLock _gate
            If _trust Is Nothing Then _trust = _ports.Entries.TrustStoreFor(_entry.Id)
            Return _trust
        End SyncLock
    End Function

    ''' <summary>The entry's write-once retained-peers snapshot (DEVICE-EXCHANGE 1.46 item JG), one object per entry.</summary>
    Private Function RetainedPeersStore() As IExchangeRetainedPeersStore
        SyncLock _gate
            If _retainedPeers Is Nothing Then _retainedPeers = _ports.Entries.RetainedPeersFor(_entry.Id)
            Return _retainedPeers
        End SyncLock
    End Function

    Private Async Function StopAsync() As Task
        Dim session As ExchangeControlSession
        Dim cts As CancellationTokenSource
        Dim run As Task
        Dim adoptedReady As Task
        Dim swap As Task
        Dim completion As TaskCompletionSource(Of Boolean)
        Dim wasIdleTerminal As Boolean
        SyncLock _gate
            If _leases > 0 Then Return
            completion = _closeCompletion
            If completion IsNot Nothing Then
                If _disposed Then Return
                _disposed = True
            End If
            swap = _swapCompletion?.Task
            session = _session
            cts = _cts
            run = _run
            adoptedReady = _adoptedReady
            wasIdleTerminal = IsTerminalState(_idleState)
            _adoptedReady = Nothing
            _session = Nothing
            _cts = Nothing
            _run = Nothing
            _idleState = ExchangeAgentState.Stopped
            _idleReason = ""
        End SyncLock
        Try
            Dim pendingState As ExchangeAgentStateInfo = Nothing
            If session IsNot Nothing Then
                If completion IsNot Nothing AndAlso adoptedReady IsNot Nothing Then Await adoptedReady.ConfigureAwait(False)
                Try
                    Await session.SayByeAsync().ConfigureAwait(False)
                Catch ex As Exception When TypeOf ex Is OperationCanceledException OrElse TypeOf ex Is ObjectDisposedException
                End Try
                Await EndLoopAsync(session, cts, run).ConfigureAwait(False)
                Dim endedState As ExchangeAgentState = session.State
                Dim endedReason As String = session.LastReason
                SyncLock _gate
                    If _session Is Nothing Then
                        If IsTerminalState(endedState) Then
                            pendingState = CaptureStateChangeLocked(endedState, endedReason)
                        Else
                            pendingState = CaptureStateChangeLocked(ExchangeAgentState.Stopped, "")
                        End If
                    End If
                End SyncLock
            ElseIf Not wasIdleTerminal Then
                SyncLock _gate
                    If _session Is Nothing AndAlso Not _swapping Then
                        pendingState = CaptureStateChangeLocked(ExchangeAgentState.Stopped, "")
                    End If
                End SyncLock
            End If
            RaiseStateChange(pendingState)
            If completion IsNot Nothing Then
                If swap IsNot Nothing Then Await swap.ConfigureAwait(False)
                If _ports.CommandSwitch IsNot Nothing Then RemoveHandler _ports.CommandSwitch.Changed, AddressOf OnCommandSwitchChanged
                If _ports.AccessMode IsNot Nothing Then RemoveHandler _ports.AccessMode.Changed, AddressOf OnCommandSwitchChanged
            End If
            WakeWaiters()
            completion?.TrySetResult(True)
        Catch ex As Exception When completion IsNot Nothing
            completion.TrySetException(ex)
        End Try
    End Function

    ''' <summary>The session's loop ends, bounded, and the session is let go of.</summary>
    Private Async Function EndLoopAsync(session As ExchangeControlSession, cts As CancellationTokenSource, run As Task) As Task
        Try
            cts?.Cancel()
            If run IsNot Nothing Then Await Task.WhenAny(run, Task.Delay(2000)).ConfigureAwait(False)
        Catch ex As Exception When TypeOf ex Is OperationCanceledException OrElse TypeOf ex Is ObjectDisposedException
        End Try
        RemoveHandler session.StateChanged, AddressOf OnStateChanged
        RemoveHandler session.DirectoryChanged, AddressOf OnChanged
        RemoveHandler session.DeviceRevoked, AddressOf OnRevoked
        Try : cts?.Dispose() : Catch ex As ObjectDisposedException : End Try
    End Function

    ' ---- presenting the first key (ExchangeKeyUpgrade) -------------------------------------------------------

    Private Sub ConsiderKeyUpgrade(session As ExchangeControlSession)
        If Not ExchangeKeyUpgrade.IsDue(session) Then Return
        SyncLock _gate
            If _disposed OrElse _swapping OrElse Not Object.ReferenceEquals(session, _session) Then Return
            If Not _upgradeGate.TryBegin(ExchangeCompat.TickCount64) Then Return
        End SyncLock
        Dim t As Task = Task.Run(Function() UpgradeAsync(session))
    End Sub

    Private Async Function UpgradeAsync(session As ExchangeControlSession) As Task
        Try
            Await TryPresentKeyAsync(session).ConfigureAwait(False)
        Catch ex As Exception When TypeOf ex Is OperationCanceledException OrElse TypeOf ex Is System.IO.IOException OrElse TypeOf ex Is ExchangeWireException OrElse TypeOf ex Is ObjectDisposedException
            _ports.Log.Invoke("Exchange: presenting the device key did not finish: " & ex.GetType().Name)
        Finally
            _upgradeGate.Finish(ExchangeCompat.TickCount64)
            WakeWaiters()
        End Try
    End Function

    ' ---- the declaration of `command-v1` (FMSWIN-0373 P5, ExchangeCommandDeclaration) -----------------------

    Private Function HasOwnKey() As Boolean
        Return _ports.Entries.DeviceKeysFor(_entry.Id).Exists(_entry.DeviceId)
    End Function

    ''' <summary>True when what this device declared at its last `enroll` differs from what its switch and key say it should, or the server's
    ''' record of it differs from what this build can declare (an update in place, item JM): a refresh is owed. No connection, no frame - it
    ''' reads the directory of the given or the current session. The binding of the viewer reads it, and the session asks it at every change
    ''' of state or directory.</summary>
    Friend Function IsCommandDeclarationDue(Optional session As ExchangeControlSession = Nothing) As Boolean
        Dim own As ExchangeDeviceRecord = ExchangeKeyUpgrade.OwnRecordOf(If(session, Current()))
        Dim consumer As Boolean = ExchangeHost.Current.Roles.Contains(ExchangeWire.RoleResourceConsumer)
        If _capabilityDeclaration.IsDue(own, consumer) AndAlso HasOwnKey() Then Return True
        Dim commandSwitch As IExchangeCommandSwitch = _ports.CommandSwitch
        Dim personalActive As Boolean = ExchangeConsumer.IsPersonalCircleActive(_entry, _ports)
        Dim hasKey As Boolean = (personalActive OrElse (commandSwitch IsNot Nothing AndAlso commandSwitch.IsOn)) AndAlso HasOwnKey()
        Dim wanted As Boolean = ExchangeCommandDeclaration.Wanted(commandSwitch, hasKey, personalActive)
        Dim declared As Boolean = _ports.CommandDeclared IsNot Nothing AndAlso _ports.CommandDeclared.IsDeclared(_entry.DeviceId)
        Return ExchangeCommandDeclaration.IsDue(wanted, declared)
    End Function

    ''' <summary>The refresh starts by itself when it is owed and the live stream can carry it. Not while another swap runs, and never faster than
    ''' the gate allows: a refusal or a lost answer is asked again at the next session start or change of the directory, not in a loop.</summary>
    Private Sub ConsiderCommandDeclaration(session As ExchangeControlSession)
        If Not ExchangeKeyUpgrade.CanPresentDeclaration(session) OrElse Not IsCommandDeclarationDue(session) Then Return
        SyncLock _gate
            If _disposed OrElse _swapping OrElse Not Object.ReferenceEquals(session, _session) Then Return
            If Not _declarationGate.TryBegin(ExchangeCompat.TickCount64) Then Return
        End SyncLock
        Dim t As Task = Task.Run(Function() DeclareAsync(session))
    End Sub

    ''' <summary>One refresh try. The caller took <c>_declarationGate.TryBegin</c> and the result of this call ends it.</summary>
    Private Async Function DeclareAsync(session As ExchangeControlSession) As Task(Of Boolean)
        Dim done As Boolean = False
        Try
            done = Await TryPresentKeyAsync(session, False).ConfigureAwait(False)
        Catch ex As Exception When TypeOf ex Is OperationCanceledException OrElse TypeOf ex Is System.IO.IOException OrElse TypeOf ex Is ExchangeWireException OrElse TypeOf ex Is ObjectDisposedException
            _ports.Log.Invoke("Exchange: presenting the declaration did not finish: " & ex.GetType().Name)
        Finally
            If done Then _declarationGate.FinishSucceeded() Else _declarationGate.Finish(ExchangeCompat.TickCount64)
            WakeWaiters()
        End Try
        Return done
    End Function

    Private Sub OnCommandSwitchChanged(sender As Object, e As EventArgs)
        SyncLock _gate
            If _disposed Then Return
        End SyncLock
        Dim t As Task = Task.Run(Function() RefreshOnSwitchAsync())
    End Sub

    Private Async Function RefreshOnSwitchAsync() As Task
        Try
            Await RefreshDeclarationAsync(CancellationToken.None).ConfigureAwait(False)
        Catch ex As Exception When TypeOf ex Is OperationCanceledException OrElse TypeOf ex Is System.IO.IOException OrElse TypeOf ex Is ExchangeWireException OrElse TypeOf ex Is ObjectDisposedException
            _ports.Log.Invoke("Exchange: refreshing the declaration did not finish: " & ex.GetType().Name)
        End Try
    End Function

    ''' <summary>Before this device hands out a circle link: a server that does not yet list it with `circle-v1` would refuse every device
    ''' using the link, so the declaration is refreshed and waited for first. False when the server still does not list it.</summary>
    Friend Function EnsureCircleDeclaredAsync(ct As CancellationToken) As Task(Of Boolean)
        Return ExchangeCapabilityDeclaration.EnsureLinkableAsync(Function() Current(), Function() RefreshDeclarationAsync(ct), ct)
    End Function

    ''' <summary>Presents what the switch now says by an `enroll` under this device's id, with a pairing code asked from the live stream (item AG;
    ''' the key is kept and the token rotates, item DF). It holds a lease of its own while it works, so a switch turned OFF - whose binding has let go
    ''' of its lease - still withdraws the declaration, and the stream goes with `bye` after. Returns True when nothing is owed afterwards;
    ''' False when it could not be done now (no token, offline, a server without pairing, the pause of the gate): the switch stays as the person
    ''' set it and the next session start asks again.</summary>
    Friend Async Function RefreshDeclarationAsync(ct As CancellationToken) As Task(Of Boolean)
        If Not IsCommandDeclarationDue() Then Return True
        Using hold As IDisposable = Lease()
            Dim deadline As Long = ExchangeCompat.TickCount64 + AccessWaitMs
            While ExchangeCompat.TickCount64 < deadline
                ct.ThrowIfCancellationRequested()
                ' the waiter before the look: a change right after the look must end this wait
                Dim waiter As TaskCompletionSource(Of Boolean) = RegisterWaiter()
                If Not IsCommandDeclarationDue() Then Return True
                Dim session As ExchangeControlSession = Current()
                If session Is Nothing Then
                    If Not IsSwapping() Then Return False       ' nothing started: no token, no address, or the entry is gone
                ElseIf ExchangeKeyUpgrade.CanPresentDeclaration(session) Then
                    Dim started As Boolean
                    SyncLock _gate
                        started = Not _disposed AndAlso Not _swapping AndAlso Object.ReferenceEquals(session, _session) AndAlso _declarationGate.TryBegin(ExchangeCompat.TickCount64)
                    End SyncLock
                    If started Then
                        Await DeclareAsync(session).ConfigureAwait(False)
                        Return Not IsCommandDeclarationDue()
                    End If
                    If Not _declarationGate.IsPending(ExchangeCompat.TickCount64) Then Return False   ' paused after a try: the next start asks again
                End If
                Await Task.WhenAny(waiter.Task, Task.Delay(500, ct)).ConfigureAwait(False)
            End While
        End Using
        Return Not IsCommandDeclarationDue()
    End Function

    ''' <param name="createKey">True for the key upgrade (the key is the device's from here on, made when it has none). False for the refresh
    ''' of the declaration of `command-v1`: it presents the key the device already holds and never makes one - a key lost under a live id is
    ''' not replaced by a refresh (a replaced key reads as KeyChanged to every other device).</param>
    Private Async Function TryPresentKeyAsync(session As ExchangeControlSession, Optional createKey As Boolean = True) As Task(Of Boolean)
        Dim kem As String
        Dim keys As IExchangeDeviceKeyStore = _ports.Entries.DeviceKeysFor(_entry.Id)
        Using key As ExchangeDeviceKey = If(createKey, ExchangeDeviceKeys.LoadOrCreate(keys, _entry.DeviceId), keys.TryLoad(_entry.DeviceId))
            If key Is Nothing Then
                _ports.Log.Invoke(If(createKey, "Exchange: the device key could not be kept on this computer - it was not presented",
                                     "Exchange: the device holds no key, so nothing was declared"))
                Return False
            End If
            kem = key.Kem
        End Using

        Dim pairing As ExchangePairingResult = Await session.RequestPairingCodeAsync(CancellationToken.None).ConfigureAwait(False)
        If Not pairing.Succeeded Then
            _ports.Log.Invoke("Exchange: no code to present the device key with: " & If(pairing.Answered, ExchangeRefusals.WireName(pairing.Refusal), "no answer"))
            Return False
        End If

        Dim options As ExchangeControlOptions = session.ConnectionOptions
        Dim description As ExchangeDeviceDescription = ExchangeConsumer.DescriptionOf(_entry, _ports, ExchangeKeyUpgrade.NameFor(session, _entry.DeviceName), kem)

        ' the old stream goes first and without `bye`: to the server this device stays what it was until `enrolled`
        Dim oldCts As CancellationTokenSource
        Dim oldRun As Task
        Dim swap As New TaskCompletionSource(Of Boolean)(TaskCreationOptions.RunContinuationsAsynchronously)
        SyncLock _gate
            If Not Object.ReferenceEquals(session, _session) Then Return False
            oldCts = _cts
            oldRun = _run
            _adoptedReady = Nothing
            _session = Nothing
            _cts = Nothing
            _run = Nothing
            _swapping = True
            _swapCompletion = swap
            _idleState = ExchangeAgentState.Online      ' a moment of the same connection, not an outage the view should show
            _idleReason = ""
        End SyncLock
        Dim adopted As ExchangeOpenResult = Nothing
        Dim resumeTask As Task
        Try
            Await EndLoopAsync(session, oldCts, oldRun).ConfigureAwait(False)
            adopted = Await EnrollWithKeyAsync(options, pairing.Code, description).ConfigureAwait(False)
        Finally
            resumeTask = ResumeAfterSwapAsync(adopted, swap)
        End Try
        Await resumeTask.ConfigureAwait(False)
        Return adopted IsNot Nothing
    End Function

    ''' <summary>`enroll` with the code and the key, and the new token kept. The stream when all of that held; Nothing leaves the old token in charge.</summary>
    Private Async Function EnrollWithKeyAsync(options As ExchangeControlOptions, code As String, description As ExchangeDeviceDescription) As Task(Of ExchangeOpenResult)
        Dim opened As ExchangeOpenResult = Await ExchangeKeyUpgrade.PresentFirstKeyAsync(options, _entry.Login, code, description, CancellationToken.None).ConfigureAwait(False)
        If Not opened.IsConnected Then
            Dim refusal As String = If(opened.Outcome = ExchangeOpenOutcome.Refused, ExchangeRefusals.WireName(opened.Refusal), "")
            _ports.Log.Invoke("Exchange: the device key was not accepted: " & opened.Outcome.ToString() & " " & refusal)
            opened.Dispose()
            Return Nothing
        End If
        Dim token As String = opened.Welcome.Text("deviceToken")
        If Not ExchangeIds.IsValidToken(token) OrElse _ports.Entries.Find(_entry.Id) Is Nothing OrElse
           Not _ports.Entries.TokenStoreFor(_entry.Id).Save(_entry.DeviceId, token) Then
            _ports.Log.Invoke("Exchange: the device key was accepted, but the new key of the connection could not be kept")
            opened.Dispose()
            Return Nothing
        End If
        ' what this `enroll` declared is what the server holds now: the refresh of the declaration compares the switch with it
        If _ports.CommandDeclared IsNot Nothing Then _ports.CommandDeclared.Record(_entry.DeviceId, description.CarriesCommandCapability())
        _capabilityDeclaration.RecordAccepted(_entry.DeviceId,
            ExchangeCapabilityDeclaration.Declarable(description.Roles.Contains(ExchangeWire.RoleResourceConsumer), True))
        _ports.Log.Invoke("Exchange: device " & ExchangeIds.ForLog(_entry.DeviceId) & " presented its key")
        Return opened
    End Function

    ''' <summary>The swap is over. With somebody still interested the session starts again - on the stream `enroll` opened, or on the kept token;
    ''' with nobody the new stream says `bye` and goes (rule 8).</summary>
    Private Async Function ResumeAfterSwapAsync(adopted As ExchangeOpenResult, swap As TaskCompletionSource(Of Boolean)) As Task
        Try
            Dim toClose As ExchangeOpenResult = Nothing
            Dim pendingState As ExchangeAgentStateInfo = Nothing
            SyncLock _gate
                _swapping = False
                If _disposed OrElse _leases = 0 Then
                    _idleState = ExchangeAgentState.Stopped
                    _idleReason = ""
                    pendingState = CaptureStateChangeLocked(_idleState, _idleReason)
                    toClose = adopted
                Else
                    pendingState = StartLocked(adopted)
                End If
            End SyncLock
            RaiseStateChange(pendingState)
            If toClose IsNot Nothing Then Await SayByeAndCloseAsync(toClose).ConfigureAwait(False)
            WakeWaiters()
        Finally
            SyncLock _gate
                If Object.ReferenceEquals(_swapCompletion, swap) Then _swapCompletion = Nothing
            End SyncLock
            swap.TrySetResult(True)
        End Try
    End Function

    Private Shared Async Function SayByeAndCloseAsync(opened As ExchangeOpenResult) As Task
        Using opened
            Try
                Using cts As New CancellationTokenSource(1500)
                    Await opened.Writer.WriteAsync(ExchangeMessages.Simple(ExchangeEnvelopeTypes.Bye), cts.Token).ConfigureAwait(False)
                End Using
            Catch ex As Exception When TypeOf ex Is OperationCanceledException OrElse TypeOf ex Is System.IO.IOException OrElse TypeOf ex Is ExchangeWireException OrElse TypeOf ex Is ObjectDisposedException
            End Try
        End Using
    End Function

    ''' <summary>False when signing in again would change nothing for a record the server keeps from this device: the device holds a key, so
    ''' it already enrolled with everything it can do, or it is on its way to that by itself. The view then has nothing to ask of the person.</summary>
    Friend ReadOnly Property SignInCuresMissingAccess As Boolean
        Get
            Dim session As ExchangeControlSession
            SyncLock _gate
                If _swapping Then Return False
                session = _session
            End SyncLock
            If session Is Nothing Then Return True
            Dim own As ExchangeDeviceRecord = ExchangeKeyUpgrade.OwnRecordOf(session)
            If own IsNot Nothing AndAlso own.E2eKem.Length > 0 Then Return False
            Return Not (ExchangeKeyUpgrade.IsDue(session) AndAlso _upgradeGate.IsPending(ExchangeCompat.TickCount64))
        End Get
    End Property

    Private Function IsSwapping() As Boolean
        SyncLock _gate
            Return _swapping
        End SyncLock
    End Function

    Private Sub OnRevoked(sender As Object, e As EventArgs)
        ' the server no longer knows this device: its token, circle state, known members, and device key are retired
        ' (DEVICE-EXCHANGE 1.63 item KC); the entry stays so the view can say "sign in again"
        Try
            _ports.Entries.TokenStoreFor(_entry.Id).Delete()
        Catch ex As ArgumentException
        End Try
        Try
            _ports.Entries.CircleStoreFor(_entry.Id)?.TryDelete()
        Catch ex As Exception When TypeOf ex Is ArgumentException OrElse TypeOf ex Is System.IO.IOException OrElse TypeOf ex Is UnauthorizedAccessException
        End Try
        Try
            _ports.Entries.KnownMembersFor(_entry.Id)?.Clear()
        Catch ex As Exception When TypeOf ex Is ArgumentException OrElse TypeOf ex Is System.IO.IOException OrElse TypeOf ex Is UnauthorizedAccessException
        End Try
        Try
            _ports.Entries.DeviceKeysFor(_entry.Id)?.Delete(_entry.DeviceId)
        Catch ex As Exception When TypeOf ex Is ArgumentException OrElse TypeOf ex Is System.IO.IOException OrElse TypeOf ex Is UnauthorizedAccessException
        End Try
        Try
            _ports.Entries.RememberRetiredDeviceId(_entry)
            _ports.Entries.DeclineLocalJoinAfterRevoke(_entry)
        Catch ex As Exception When TypeOf ex Is ArgumentException OrElse TypeOf ex Is System.IO.IOException OrElse TypeOf ex Is UnauthorizedAccessException
        End Try
        _ports.Log.Invoke("Exchange: a device of the viewer was revoked - the token and identity were retired")
    End Sub

    Private Sub OnStateChanged(sender As Object, e As EventArgs)
        Dim session As ExchangeControlSession = TryCast(sender, ExchangeControlSession)
        If session IsNot Nothing Then PublishConnectionState(session)
        OnChanged(sender, e)
    End Sub

    Private Sub PublishConnectionState(session As ExchangeControlSession)
        Dim state As ExchangeAgentState = session.State
        Dim reason As String = session.LastReason
        Dim pending As ExchangeAgentStateInfo = Nothing
        SyncLock _gate
            If Not Object.ReferenceEquals(session, _session) Then Return
            If state = ExchangeAgentState.Stopped AndAlso _run IsNot Nothing AndAlso Not _run.IsCompleted Then
                state = ExchangeAgentState.Connecting
            End If
            pending = CaptureStateChangeLocked(state, reason)
        End SyncLock
        RaiseStateChange(pending)
    End Sub

    Private Function CaptureStateChangeLocked(state As ExchangeAgentState, reason As String) As ExchangeAgentStateInfo
        Dim normalizedReason As String = If(reason, "")
        If _hasReportedState AndAlso _lastReportedState = state AndAlso
           String.Equals(_lastReportedReason, normalizedReason, StringComparison.Ordinal) Then
            Return Nothing
        End If
        _hasReportedState = True
        _lastReportedState = state
        _lastReportedReason = normalizedReason
        Return New ExchangeAgentStateInfo(True, state, Array.Empty(Of String)(), _entry.DeviceId, _entry.DeviceName, normalizedReason)
    End Function

    Private Sub RaiseStateChange(info As ExchangeAgentStateInfo)
        If info Is Nothing Then Return
        RaiseEvent ConnectionStateChanged(Me, info)
    End Sub

    Private Shared Function IsTerminalState(state As ExchangeAgentState) As Boolean
        Return state = ExchangeAgentState.SignInAgain OrElse
               state = ExchangeAgentState.PinMismatch OrElse
               state = ExchangeAgentState.UpdateNeeded OrElse
               state = ExchangeAgentState.Defect
    End Function

    Private Sub OnChanged(sender As Object, e As EventArgs)
        RecordAccountKind(TryCast(sender, ExchangeControlSession))
        ConsiderKeyUpgrade(TryCast(sender, ExchangeControlSession))
        ConsiderCommandDeclaration(TryCast(sender, ExchangeControlSession))
        WakeWaiters()
    End Sub

    ''' <summary>The `accountKind` of a live welcome goes into the stored entry, so guest status holds while offline.</summary>
    Private Sub RecordAccountKind(session As ExchangeControlSession)
        Dim kind As String = ""
        If session Is Nothing OrElse Not session.TryGetAccountKind(kind) Then Return
        Try
            _ports.Entries.RecordAccountKind(_entry.Id, kind)
        Catch ex As Exception When TypeOf ex Is System.IO.IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is System.Security.SecurityException
            _ports.Log.Invoke("Exchange: the account kind could not be kept: " & ex.GetType().Name)
        End Try
    End Sub

    Private Sub WakeWaiters()
        Dim w As TaskCompletionSource(Of Boolean)
        SyncLock _gate
            w = _waiter
            _waiter = Nothing
        End SyncLock
        If w IsNot Nothing Then w.TrySetResult(True)
    End Sub

    Private Function RegisterWaiter() As TaskCompletionSource(Of Boolean)
        SyncLock _gate
            If _waiter Is Nothing Then _waiter = New TaskCompletionSource(Of Boolean)(TaskCreationOptions.RunContinuationsAsynchronously)
            Return _waiter
        End SyncLock
    End Function

    ''' <summary>FMSWIN-0902: the current directory with this device's own records, Nothing before the first one.</summary>
    Friend Function FullSnapshot() As ExchangeDirectorySnapshot
        Dim session As ExchangeControlSession = Current()
        If session Is Nothing OrElse Not session.Model.HasSnapshot Then Return Nothing
        Return session.Model.Snapshot()
    End Function

    ''' <summary>Releases the kit's lease and waits for goodbye and shutdown after the remaining leases end.</summary>
    Friend Function CloseAsync(lease As IDisposable) As Task
        Dim completion As TaskCompletionSource(Of Boolean)
        SyncLock _gate
            If _closeCompletion Is Nothing Then _closeCompletion = New TaskCompletionSource(Of Boolean)(TaskCreationOptions.RunContinuationsAsynchronously)
            completion = _closeCompletion
        End SyncLock
        lease.Dispose()
        Return completion.Task
    End Function

    Private Function Current() As ExchangeControlSession
        SyncLock _gate
            Return _session
        End SyncLock
    End Function

    ''' <summary>The session's state, except that a session whose loop has not yet moved off its initial `Stopped` (the task was only
    ''' just started) is `Connecting`: a question asked at that instant must wait, not conclude that nothing will arrive.</summary>
    Private Function StateOf(session As ExchangeControlSession) As ExchangeAgentState
        Dim state As ExchangeAgentState = session.State
        If state = ExchangeAgentState.Stopped Then
            SyncLock _gate
                If Object.ReferenceEquals(session, _session) AndAlso _run IsNot Nothing AndAlso Not _run.IsCompleted Then Return ExchangeAgentState.Connecting
            End SyncLock
        End If
        Return state
    End Function

    ' ---- the three questions --------------------------------------------------------------------------------

    Public Function GetStateAsync(ct As CancellationToken) As Task(Of ExchangeAgentStateResult)
        Dim session As ExchangeControlSession = Current()
        Dim state As ExchangeAgentState
        Dim reason As String
        Dim features As IReadOnlyList(Of String) = Array.Empty(Of String)()
        If session Is Nothing Then
            SyncLock _gate
                state = _idleState
                reason = _idleReason
            End SyncLock
        Else
            state = StateOf(session)
            reason = session.LastReason
            features = session.Features
        End If
        Dim info As New ExchangeAgentStateInfo(True, state, features, _entry.DeviceId, _entry.DeviceName, reason)
        Return Task.FromResult(New ExchangeAgentStateResult(New ExchangeAgentReply(ExchangeAgentReplyKind.Ok, "", ""), info))
    End Function

    Public Async Function GetDirectoryAsync(sinceRevision As Long, waitMs As Integer, ct As CancellationToken) As Task(Of ExchangeAgentDirectoryResult)
        Dim notReady As New ExchangeAgentDirectoryResult(New ExchangeAgentReply(ExchangeAgentReplyKind.NotRunning, "", ""), Nothing)
        Dim deadline As Long = ExchangeCompat.TickCount64 + Math.Max(0, waitMs)
        While True
            ct.ThrowIfCancellationRequested()
            ' the waiter before the look: a change right after the look must end this wait
            Dim waiter As TaskCompletionSource(Of Boolean) = RegisterWaiter()
            Dim session As ExchangeControlSession = Current()
            If session Is Nothing Then
                If Not IsSwapping() Then Return notReady
            ElseIf StateOf(session) = ExchangeAgentState.Online AndAlso session.Model.HasSnapshot Then
                If session.Model.Revision <> sinceRevision OrElse sinceRevision = 0 Then Return Answer(session)
            ElseIf StateOf(session) <> ExchangeAgentState.Online AndAlso StateOf(session) <> ExchangeAgentState.Connecting AndAlso StateOf(session) <> ExchangeAgentState.Reconnecting Then
                Return notReady     ' stopped for a reason (sign in again, a pin mismatch, update): nothing will arrive
            End If
            Dim remaining As Long = deadline - ExchangeCompat.TickCount64
            If remaining <= 0 Then
                If session IsNot Nothing AndAlso StateOf(session) = ExchangeAgentState.Online AndAlso session.Model.HasSnapshot Then Return Answer(session)
                Return notReady
            End If
            Await Task.WhenAny(waiter.Task, Task.Delay(CInt(Math.Min(remaining, Integer.MaxValue)), ct)).ConfigureAwait(False)
        End While
        Return notReady
    End Function

    Private Function Answer(session As ExchangeControlSession) As ExchangeAgentDirectoryResult
        Dim snapshot As ExchangeDirectorySnapshot = session.Model.Snapshot().WithoutDevice(_entry.DeviceId)
        Return New ExchangeAgentDirectoryResult(New ExchangeAgentReply(ExchangeAgentReplyKind.Ok, "", ""), snapshot)
    End Function

    Public Async Function GetAccessAsync(resourceId As String, ct As CancellationToken) As Task(Of ExchangeAgentAccessResult)
        Dim notRunning As New ExchangeAgentAccessResult(New ExchangeAgentReply(ExchangeAgentReplyKind.NotRunning, "", ""), "")
        Dim lastRefusal As String = ""
        ' a session opened just for this: a lease for the length of the question (rule 8), the first directory awaited
        Using lease As IDisposable = Me.Lease()
            Dim started As Long = ExchangeCompat.TickCount64
            While ExchangeCompat.TickCount64 - started < AccessWaitMs
                ct.ThrowIfCancellationRequested()
                ' the waiter before the look: a change right after the look must end this wait
                Dim waiter As TaskCompletionSource(Of Boolean) = RegisterWaiter()
                Dim session As ExchangeControlSession = Current()
                If session Is Nothing Then
                    If Not IsSwapping() Then Return If(lastRefusal.Length > 0, RefusedAs(lastRefusal), notRunning)
                ElseIf StateOf(session) = ExchangeAgentState.Online AndAlso session.Model.HasSnapshot Then
                    Dim record As ExchangeResourceRecord = session.Model.Snapshot().Resources.FirstOrDefault(Function(r) String.Equals(r.ResourceId, resourceId, StringComparison.Ordinal))
                    If record Is Nothing Then Return RefusedAs(ExchangeAgentPipe.ErrorUnknownResource)
                    ' spec 234 items DI and DP: only a box sealed to this device's key opens. A clear `access` that came through the server is
                    ' never used, not even from an older producer: it is answered with the typed state instead of "no access".
                    Dim resolved As ExchangeSealedAccessResult
                    Using ownKey As ExchangeDeviceKey = _ports.Entries.DeviceKeysFor(_entry.Id).TryLoad(_entry.DeviceId)
                        resolved = ExchangeSealedAccess.Resolve(record, session.Sealed, TrustStore(), ownKey)
                    End Using
                    If resolved.Opened Then Return New ExchangeAgentAccessResult(New ExchangeAgentReply(ExchangeAgentReplyKind.Ok, "", ""), resolved.AccessJson)
                    Dim token As String = If(resolved.State IsNot Nothing, resolved.State.Code, ExchangeAgentPipe.ErrorNoAccess)
                    If Not IsSettling(session, record, resolved) Then Return RefusedAs(token)
                    lastRefusal = token
                ElseIf StateOf(session) <> ExchangeAgentState.Online AndAlso StateOf(session) <> ExchangeAgentState.Connecting AndAlso StateOf(session) <> ExchangeAgentState.Reconnecting Then
                    Return If(lastRefusal.Length > 0, RefusedAs(lastRefusal), notRunning)
                End If
                Await Task.WhenAny(waiter.Task, Task.Delay(500, ct)).ConfigureAwait(False)
            End While
        End Using
        Return If(lastRefusal.Length > 0, RefusedAs(lastRefusal), notRunning)
    End Function

    Private Shared Function RefusedAs(token As String) As ExchangeAgentAccessResult
        Return New ExchangeAgentAccessResult(New ExchangeAgentReply(ExchangeAgentReplyKind.Refused, token, ""), "")
    End Function

    ''' <summary>True while the answer can still change by itself: this device is presenting its key, or it holds one and an online producer has
    ''' not sealed to it yet (a producer seals within seconds of seeing a key). A protection this client cannot honour, a producer that is
    ''' away, a changed key or a damaged box will not mend while anyone waits.</summary>
    Private Function IsSettling(session As ExchangeControlSession, record As ExchangeResourceRecord, resolved As ExchangeSealedAccessResult) As Boolean
        ConsiderKeyUpgrade(session)
        If IsSwapping() Then Return True
        If ExchangeKeyUpgrade.IsDue(session) AndAlso _upgradeGate.IsPending(ExchangeCompat.TickCount64) Then Return True
        If Not session.Sealed.HasOwnKey OrElse Not record.CanAuthorize Then Return False
        If Not String.Equals(record.Presence, ExchangeWire.PresenceOnline, StringComparison.Ordinal) Then Return False
        If resolved.State Is Nothing Then Return True
        Select Case resolved.State.Code
            Case ExchangeAgentPipe.ErrorE2eMissing, ExchangeAgentPipe.ErrorE2eMissingPeer
                Return True
            Case ExchangeAgentPipe.ErrorSealedFailed
                Return WaitsForBox(record)
            Case Else
                Return False
        End Select
    End Function

    ''' <summary>True when the record holds no box for this device yet. A box this device IS in, that did not open, is damaged: no reason to wait.</summary>
    Private Function WaitsForBox(record As ExchangeResourceRecord) As Boolean
        Dim json As String = If(record.GrantId.Length > 0, record.SealedGrantJson, record.SealedAccessJson)
        If json.Length = 0 Then Return True
        Dim box As ExchangeSealedBox = Nothing
        If Not ExchangeSealedBox.TryParse(json, box) Then Return False
        Return Not box.Keys.Any(Function(k) String.Equals(k.ToDeviceId, _entry.DeviceId, StringComparison.Ordinal))
    End Function

    ''' <summary>226 rule 4: change the account's password over this entry's own control stream. On success the fresh key of the answer
    ''' replaces the stored one (224 rule 9: THIS device stays signed in), and the account's other devices are signed out - the
    ''' surface's sentence says so. The caller rebuilds the session afterwards, so a later reconnect speaks with the fresh key.
    ''' Nothing is deleted on a refusal, and the agent never retries it on its own (218: one outcome per failure class).</summary>
    Friend Async Function ChangePasswordAsync(oldPassword As String, newPassword As String, ct As CancellationToken,
                                              Optional keepDevices As Boolean = False) As Task(Of ExchangePasswordChangeResult)
        Dim session As ExchangeControlSession = Current()
        If session Is Nothing Then Return New ExchangePasswordChangeResult(ExchangePasswordChangeOutcome.NoStream, ExchangeRefusal.Unknown, "")
        Dim result As ExchangePasswordChangeResult = Await session.ChangePasswordAsync(oldPassword, newPassword, ct, keepDevices).ConfigureAwait(False)
        If result.Outcome = ExchangePasswordChangeOutcome.Changed Then
            If Not _ports.Entries.TokenStoreFor(_entry.Id).Save(_entry.DeviceId, result.FreshToken) Then
                _ports.Log.Invoke("Exchange: the account's key changed, but the new one could not be stored on this computer")
                Return New ExchangePasswordChangeResult(ExchangePasswordChangeOutcome.NoStream, ExchangeRefusal.Unknown, "")
            End If
            _ports.Log.Invoke("Exchange: this account's key was changed - the other devices sign in again")
        End If
        Return result
    End Function

    ''' <summary>True while this entry's live connection lists both `circle` and `sealed` (DEVICE-EXCHANGE 1.43 item IS).</summary>
    Friend Function OffersCircle() As Boolean
        Dim session As ExchangeControlSession = Current()
        Return session IsNot Nothing AndAlso session.State = ExchangeAgentState.Online AndAlso session.OffersCircle()
    End Function

    ''' <summary>The DPAPI circle secret store for this entry.</summary>
    Friend Function CircleStore() As IExchangeCircleStore
        Return _ports.Entries.CircleStoreFor(_entry.Id)
    End Function

    ''' <summary>Ticket L0296: True while this entry's live connection lists `settings` (item EO); the settings actions show only then.</summary>
    Friend Function OffersSettings() As Boolean
        Dim session As ExchangeControlSession = Current()
        Return session IsNot Nothing AndAlso session.State = ExchangeAgentState.Online AndAlso session.OffersSettings()
    End Function

    ''' <summary>Ticket FMSWIN-0520, DEVICE-EXCHANGE 1.28 items GY, HA: True while this entry's live connection lists `settings`,
    ''' `settings-sealed` and `sealed`, and this device holds its own E2E key.</summary>
    Friend Function OffersSealedSettings() As Boolean
        Dim session As ExchangeControlSession = Current()
        Return session IsNot Nothing AndAlso session.State = ExchangeAgentState.Online AndAlso session.OffersSealedSettings()
    End Function

    ''' <summary>Loads this entry's own P-256 device key for one sealed operation (the caller disposes it), or Nothing when absent.</summary>
    Friend Function LoadOwnDeviceKey() As ExchangeDeviceKey
        Return _ports.Entries.DeviceKeysFor(_entry.Id).TryLoad(_entry.DeviceId)
    End Function

    ''' <summary>The kept TOFU keys of this entry (item DG).</summary>
    Friend Function SealedTrustStore() As IExchangeSealedTrustStore
        Return TrustStore()
    End Function

    ''' <summary>The live sealed directory of this entry, or Nothing while there is no live control session.</summary>
    Friend Function SealedDirectory() As IExchangeSealedDirectory
        Dim session As ExchangeControlSession = Current()
        Return If(session Is Nothing, Nothing, session.Sealed)
    End Function

    ''' <summary>Ticket L0296: the person's "Save as STANDARD" over this entry's own control stream (item EO).</summary>
    Friend Async Function SaveSettingsStandardAsync(appId As String, formatVersion As Integer, settingsPayload As String, timestamp As String,
                                                    ct As CancellationToken) As Task(Of ExchangeSettingsRequestResult)
        Dim session As ExchangeControlSession = Current()
        If session Is Nothing Then Return ExchangeSettingsRequestResult.Without(ExchangeSettingsRequestOutcome.NoAnswer)
        Return Await session.SaveSettingsStandardAsync(appId, formatVersion, settingsPayload, timestamp, ct).ConfigureAwait(False)
    End Function

    ''' <summary>Ticket L0296: the person's "Read STANDARD" over this entry's own control stream (item EO); the payload comes back untouched.</summary>
    Friend Async Function GetSettingsStandardAsync(appId As String, ct As CancellationToken) As Task(Of ExchangeSettingsRequestResult)
        Dim session As ExchangeControlSession = Current()
        If session Is Nothing Then Return ExchangeSettingsRequestResult.Without(ExchangeSettingsRequestOutcome.NoAnswer)
        Return Await session.GetSettingsStandardAsync(appId, ct).ConfigureAwait(False)
    End Function

    Public Sub Dispose() Implements IDisposable.Dispose
        If _ports.CommandSwitch IsNot Nothing Then RemoveHandler _ports.CommandSwitch.Changed, AddressOf OnCommandSwitchChanged
        If _ports.AccessMode IsNot Nothing Then RemoveHandler _ports.AccessMode.Changed, AddressOf OnCommandSwitchChanged
        SyncLock _gate
            _disposed = True
            _leases = 0
        End SyncLock
        Dim t As Task = StopAsync()
    End Sub

End Class

''' <summary>The viewer's sessions, one per entry, kept while the program runs and closed with it. Nothing is created for an entry
''' until something asks (a view opens, a resource opens): with no entry the hub is empty and nothing connects (204 dual mode).</summary>
Friend NotInheritable Class ExchangeEntryHub
    Implements IDisposable

    Private ReadOnly _ports As ExchangeConsumerPorts
    Private ReadOnly _gate As New Object()
    Private ReadOnly _sessions As New Dictionary(Of String, ExchangeEntrySession)(StringComparer.Ordinal)

    Friend Sub New(ports As ExchangeConsumerPorts)
        _ports = If(ports, New ExchangeConsumerPorts())
    End Sub

    Friend ReadOnly Property Ports As ExchangeConsumerPorts
        Get
            Return _ports
        End Get
    End Property

    ''' <summary>Returns the existing session for <paramref name="entryId"/> without creating or opening one (dormant read).</summary>
    Friend Function TryGetSession(entryId As String) As ExchangeEntrySession
        If String.IsNullOrEmpty(entryId) Then Return Nothing
        SyncLock _gate
            Dim existing As ExchangeEntrySession = Nothing
            If _sessions.TryGetValue(entryId, existing) Then Return existing
            Return Nothing
        End SyncLock
    End Function

    ''' <summary>The session of this entry. A changed entry (another pin, address or name) replaces the old session, which closes.</summary>
    Friend Function SessionFor(entry As ExchangeEntry) As ExchangeEntrySession
        If entry Is Nothing Then Return Nothing
        Dim old As ExchangeEntrySession = Nothing
        SyncLock _gate
            Dim current As ExchangeEntrySession = Nothing
            If _sessions.TryGetValue(entry.Id, current) Then
                Dim e As ExchangeEntry = current.Entry
                If String.Equals(e.Server, entry.Server, StringComparison.Ordinal) AndAlso String.Equals(e.Pin, entry.Pin, StringComparison.Ordinal) AndAlso
                   String.Equals(e.DeviceId, entry.DeviceId, StringComparison.Ordinal) Then Return current
                old = current
            End If
            Dim fresh As New ExchangeEntrySession(entry, _ports)
            _sessions(entry.Id) = fresh
            If old IsNot Nothing Then old.Dispose()
            Return fresh
        End SyncLock
    End Function

    ''' <summary>The entry's session is closed and forgotten (the entry was removed or its token replaced).</summary>
    Friend Sub Forget(entryId As String)
        Dim old As ExchangeEntrySession = Nothing
        SyncLock _gate
            If _sessions.TryGetValue(entryId, old) Then _sessions.Remove(entryId)
        End SyncLock
        If old IsNot Nothing Then old.Dispose()
    End Sub

    Public Sub Dispose() Implements IDisposable.Dispose
        Dim all As List(Of ExchangeEntrySession)
        SyncLock _gate
            all = _sessions.Values.ToList()
            _sessions.Clear()
        End SyncLock
        For Each s As ExchangeEntrySession In all
            s.Dispose()
        Next
    End Sub

End Class
#End If
