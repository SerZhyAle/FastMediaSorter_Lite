#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Threading
Imports System.Threading.Tasks

' FMSWIN-0373 P5. The Share Manager's half of the declaration of `command-v1` (REMOTE-CONTROL 0.6 rule 1, discovery opt-in). The decisions are
' ExchangeCommandDeclaration's (WANTED = the program's switch is on AND the device holds its key; DECLARED = what the last successful `enroll` of
' this device id carried; DUE = they differ), the same as the viewer's per-entry session makes them. What is here is how THIS host acts on them.
'
' The person turns the switch on or off in the Share Manager's own window. That applies at once (the target reads the switch itself, rule 8);
' what the server holds changes only at the next `enroll`, so the device presents its new declaration by an `enroll` under the SAME device id
' with a pairing code asked from its own live stream - the road a first key takes (PresentDeviceKeyAsync with refresh:=True). The key is kept,
' the token rotates, nothing is asked of the person and no password is held. A refresh that cannot run (offline, a server without pairing, a
' broadcast or a cast on the stream, the pause of the gate) or fails leaves the switch as the person set it and is asked again at the next
' session start or change of the directory; ExchangeKeyUpgradeGate keeps it from becoming a retry storm.
'
' Nothing here is a second writer of the switch: the agent only READS it (ExchangeRegistryCommandSwitch.SetByPerson belongs to the settings window and the
' local command `setup listen`).

Partial Friend NotInheritable Class ExchangeDeviceAgent

    ''' <summary>Paces the refresh of the declaration on its own, apart from the first-key upgrade (<see cref="_keyUpgradeGate"/>).</summary>
    Private ReadOnly _declarationGate As New ExchangeKeyUpgradeGate()
    ''' <summary>The switch this agent listens to, so the handler is taken off again. Guarded by <c>_gate</c>.</summary>
    Private _hookedSwitch As IExchangeCommandSwitch
    ''' <summary>The local access mode store this agent listens to, so the handler is taken off again. Guarded by <c>_gate</c>.</summary>
    Private _hookedAccessMode As IExchangeAccessModeStore
    ''' <summary>Keeps what the server lists for this device equal to what this build can declare (DEVICE-EXCHANGE item JM).</summary>
    Private _capabilityDeclaration As ExchangeCapabilityDeclaration

    Private ReadOnly Property CapabilityDeclaration As ExchangeCapabilityDeclaration
        Get
            If _capabilityDeclaration Is Nothing Then _capabilityDeclaration = New ExchangeCapabilityDeclaration(_ports.CommandDeclared)
            Return _capabilityDeclaration
        End Get
    End Property

    ''' <summary>True when the server's record of this device differs from what this build can declare - the ordinary state after an update
    ''' in place (item JM). Reads the directory of the given connection; no frame.</summary>
    Private Function IsCapabilityDeclarationDue(deviceId As String, session As ExchangeControlSession) As Boolean
        Dim own As ExchangeDeviceRecord = ExchangeKeyUpgrade.OwnRecordOf(session)
        If own Is Nothing OrElse Not String.Equals(own.DeviceId, deviceId, StringComparison.Ordinal) Then Return False
        Dim consumer As Boolean = ExchangeRoles.Compute(_ports.RoleFacts).Contains(ExchangeWire.RoleResourceConsumer)
        Return CapabilityDeclaration.IsDue(own, consumer) AndAlso KeyStore().Exists(deviceId)
    End Function

    ''' <summary>Before this device hands out a circle link: a server that does not yet list it with `circle-v1` would refuse every device
    ''' using the link, so the declaration is refreshed and waited for first. False when the server still does not list it.</summary>
    Friend Function EnsureOwnCircleDeclaredAsync(ct As CancellationToken) As Task(Of Boolean)
        Return ExchangeCapabilityDeclaration.EnsureLinkableAsync(Function()
                                                                     SyncLock _gate
                                                                         Return _session
                                                                     End SyncLock
                                                                 End Function,
                                                                 Function() RefreshDeclarationAsync(), ct)
    End Function

    ''' <summary>What a description built now should ask for: True while the switch is on or personal circle mode is active. The frame itself carries `command-v1` only beside a key
    ''' (<see cref="ExchangeDeviceDescription.CarriesCommandCapability"/>), so a fresh enrollment with the switch off omits it (case R1a).</summary>
    Private Function CommandDeclarationWish() As Boolean
        Return ExchangeCommandDeclaration.Wanted(_ports.CommandSwitch, True, IsPersonalCircleActive())
    End Function

    ''' <summary>After an `enroll` or `register` that succeeded: what it declared is what the server holds for the id.</summary>
    Private Sub RecordCommandDeclared(deviceId As String, declared As Boolean)
        Dim store As IExchangeCommandDeclaredStore = _ports.CommandDeclared
        If store IsNot Nothing Then store.Record(deviceId, declared)
    End Sub

    ''' <summary>The account was left: nothing about its device id is kept.</summary>
    Private Sub ForgetCommandDeclared(deviceId As String)
        Dim store As IExchangeCommandDeclaredStore = _ports.CommandDeclared
        If store IsNot Nothing Then store.Forget(deviceId)
    End Sub

    ''' <summary>True when what this device declared at its last `enroll` differs from what its switch and key say it should: a refresh is owed.
    ''' Local only - no connection and no frame; with the switch off and nothing declared it reads no key.</summary>
    ''' <param name="session">The live connection, when the caller has one: the role `ticket-inbox` (FMSWIN-0389 R2a, ExchangeDeviceAgent.Tickets.vb) is
    ''' owed only on a server whose welcome lists `tickets`; a declared role is owed its withdrawal on any.</param>
    Friend Function IsCommandDeclarationDue(Optional session As ExchangeControlSession = Nothing) As Boolean
        Dim account As ExchangeAccount = _ports.Accounts.Load()
        If account Is Nothing Then Return False
        If IsCapabilityDeclarationDue(account.DeviceId, session) Then Return True   ' FMSWIN-1445: an update in place is declared
        If IsTicketRoleDue(account.DeviceId, session) Then Return True     ' FMSWIN-0389 R2a: the receiver's role is declared or withdrawn by the same refresh
        If IsFileInboxRoleDue(account.DeviceId, session) Then Return True   ' FMSWIN-0801: ensure enrolled devices declare `file-inbox` when server offers `files`
        Dim commandSwitch As IExchangeCommandSwitch = _ports.CommandSwitch
        Dim store As IExchangeCommandDeclaredStore = _ports.CommandDeclared
        Dim declared As Boolean = store IsNot Nothing AndAlso store.IsDeclared(account.DeviceId)
        Dim switchOn As Boolean = commandSwitch IsNot Nothing AndAlso commandSwitch.IsOn
        Dim personalActive As Boolean = IsPersonalCircleActive()
        If Not switchOn AndAlso Not personalActive AndAlso Not declared Then Return False
        Dim hasKey As Boolean = (switchOn OrElse personalActive) AndAlso KeyStore().Exists(account.DeviceId)
        Return ExchangeCommandDeclaration.IsDue(ExchangeCommandDeclaration.Wanted(commandSwitch, hasKey, personalActive), declared)
    End Function

    ''' <summary>The refresh starts by itself when it is owed and the live stream can carry it. Not while a live broadcast or a cast runs on the
    ''' stream (the swap would cut it) and never faster than the gate allows. Called wherever the agent considers the first-key upgrade.</summary>
    Private Sub ConsiderCommandDeclaration(session As ExchangeControlSession)
        If Not ExchangeKeyUpgrade.CanPresentDeclaration(session) OrElse Not IsCommandDeclarationDue(session) Then Return
        SyncLock _gate
            If _disposed OrElse Not ReferenceEquals(session, _session) OrElse StreamCarriesSomethingLocked() Then Return
            If Not _declarationGate.TryBegin(Environment.TickCount64) Then Return
        End SyncLock
        Dim t As Task = Task.Run(Function() DeclareCommandAsync(session))
    End Sub

    ''' <summary>One refresh try. The caller took <c>_declarationGate.TryBegin</c> and this call ends it. True when nothing is owed afterwards.</summary>
    Private Async Function DeclareCommandAsync(session As ExchangeControlSession) As Task(Of Boolean)
        Dim done As Boolean = False
        Try
            Await PresentDeviceKeyAsync(session, refresh:=True).ConfigureAwait(False)
            done = Not IsCommandDeclarationDue(session)
        Catch ex As Exception When TypeOf ex Is OperationCanceledException OrElse TypeOf ex Is IO.IOException OrElse TypeOf ex Is ExchangeWireException OrElse TypeOf ex Is ObjectDisposedException
            _ports.Log.Invoke("Exchange agent: presenting the declaration did not finish: " & ex.GetType().Name)
        Finally
            If done Then _declarationGate.FinishSucceeded() Else _declarationGate.Finish(Environment.TickCount64)
        End Try
        Return done
    End Function

    ''' <summary>Asks for the refresh now, as the settings window does after the person changed the switch. True when nothing is owed afterwards;
    ''' False when it could not be done now (no session, not online, a stream that carries a broadcast or a cast, the pause of the gate): the switch
    ''' stays as set and the next session start asks again.</summary>
    Friend Async Function RefreshDeclarationAsync() As Task(Of Boolean)
        Dim session As ExchangeControlSession
        SyncLock _gate
            session = _session
        End SyncLock
        If Not IsCommandDeclarationDue(session) Then Return True
        If Not ExchangeKeyUpgrade.CanPresentDeclaration(session) Then Return False
        SyncLock _gate
            If _disposed OrElse Not ReferenceEquals(session, _session) OrElse StreamCarriesSomethingLocked() Then Return False
            If Not _declarationGate.TryBegin(Environment.TickCount64) Then Return False
        End SyncLock
        Return Await DeclareCommandAsync(session).ConfigureAwait(False)
    End Function

    ' ---- the person's change of the switch ----------------------------------------------------------------

    ''' <summary>Starts to listen to the program's switch: a change by the person asks for the refresh. Called by the constructor; calling it again
    ''' changes nothing. <see cref="Dispose"/> lets go of it.</summary>
    Friend Sub ListenToCommandSwitch()
        Dim commandSwitch As IExchangeCommandSwitch = _ports.CommandSwitch
        Dim accessMode As IExchangeAccessModeStore = _ports.AccessMode
        Dim hookSwitch As Boolean = False
        Dim hookMode As Boolean = False
        SyncLock _gate
            If _disposed Then Return
            If commandSwitch IsNot Nothing AndAlso _hookedSwitch Is Nothing Then
                _hookedSwitch = commandSwitch
                hookSwitch = True
            End If
            If accessMode IsNot Nothing AndAlso _hookedAccessMode Is Nothing Then
                _hookedAccessMode = accessMode
                hookMode = True
            End If
        End SyncLock
        If hookSwitch Then AddHandler commandSwitch.Changed, AddressOf OnCommandSwitchChanged
        If hookMode Then AddHandler accessMode.Changed, AddressOf OnCommandSwitchChanged
    End Sub

    Private Sub StopListeningToCommandSwitch()
        Dim hooked As IExchangeCommandSwitch
        Dim hookedMode As IExchangeAccessModeStore
        SyncLock _gate
            hooked = _hookedSwitch
            _hookedSwitch = Nothing
            hookedMode = _hookedAccessMode
            _hookedAccessMode = Nothing
        End SyncLock
        If hooked IsNot Nothing Then RemoveHandler hooked.Changed, AddressOf OnCommandSwitchChanged
        If hookedMode IsNot Nothing Then RemoveHandler hookedMode.Changed, AddressOf OnCommandSwitchChanged
    End Sub

    Private Sub OnCommandSwitchChanged(sender As Object, e As EventArgs)
        Dim modeChanged As Boolean = False
        Dim liveSession As ExchangeControlSession = Nothing
        SyncLock _gate
            modeChanged = (_hookedAccessMode IsNot Nothing AndAlso ReferenceEquals(sender, _hookedAccessMode))
            If modeChanged Then liveSession = _session
        End SyncLock
        If modeChanged Then
            If liveSession IsNot Nothing Then liveSession.RefreshCircleRecipients()
            Try : ServerFeatures.Refresh() : Catch : End Try
        End If
        Dim t As Task = Task.Run(Function() RefreshOnSwitchAsync())
    End Sub

    Private Async Function RefreshOnSwitchAsync() As Task
        Try
            Await RefreshDeclarationAsync().ConfigureAwait(False)
        Catch ex As Exception When TypeOf ex Is OperationCanceledException OrElse TypeOf ex Is IO.IOException OrElse TypeOf ex Is ExchangeWireException OrElse TypeOf ex Is ObjectDisposedException
            _ports.Log.Invoke("Exchange agent: refreshing the declaration did not finish: " & ex.GetType().Name)
        End Try
    End Function

End Class
#End If
