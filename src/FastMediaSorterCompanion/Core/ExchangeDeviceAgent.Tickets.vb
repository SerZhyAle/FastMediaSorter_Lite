#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Text
Imports System.Text.Json
Imports System.Threading
Imports System.Threading.Tasks

' Ticket FMSWIN-0389 slice R2a, DEVICE-EXCHANGE 1.21 item GM (with GK, GQ, GR, GS): the Share Manager's ticket receiver inside the device
' agent. The pure parts are the core's (TicketPacket, TicketReceiver, TicketAgentState, TicketReceiveSettings); what is here is how THIS agent
' drives them over its control stream and its data streams.
'
' When it runs (otherwise ZERO ticket frames, no file read, no folder made):
'   the person switched the receiver on AND the inbox folder exists (ITicketReceiveSettings.IsActive), AND the entry's welcome lists both
'   `sealed` and `tickets`, AND this device is enrolled WITH the role `ticket-inbox` (TicketAgentState.RoleDeclared: what the last successful
'   `enroll` declared). The role is declared or withdrawn by the existing re-enrolment road (IsTicketRoleDue joins IsCommandDeclarationDue).
'
' What one tick does (on start and every TicketTickMs, and sooner on `ticket-arrived` or a verdict landing in `done/`/`failed/` while
' TicketAgentState.Pending holds a packet; the tick stays the fallback):
'   1. `ticket-list` -> per record, in the order of the contract:
'        - the box is opened under the context `ticket:<packetId>`, its `from` must be the record's `sourceDeviceId`, the key must be the one
'          trusted for that device (item DG): TicketPacket.OpenBox;
'        - Skipped (not for this device, an unknown version, an untrusted key): stays queued, no acknowledgement, no verdict;
'        - Refused (a box that does not open, TtlInvalid, PacketExpired, any item FC name): NO byte is fetched; `ticket-ack`, then the sealed
'          refusal verdict is owed to the sender (only when the sender is trusted; the packet is acknowledged anyway);
'        - Opened: the size is checked, `ticket-get` on a DATA stream stages exactly `size` bytes into a temp file, TicketReceiver.Deposit
'          opens them segment by segment and places the packet in `new/<packetId>/` with `manifest.json` last. Deposited or AlreadyPresent
'          -> the verdict is recorded as owed, then `ticket-ack` (a failed acknowledgement leaves the record: the next tick finds the folder and
'          only acknowledges again); Refused -> the same with the refusal verdict; Failed (an input/output error) -> no acknowledgement,
'          the failure is counted and the packet is not fetched again before its back-off ends (TicketAgentState.NoteFailure: 2, 5, 15, 60
'          minutes, then 6 hours).
'        - The list is read page by page; the `since` of the next request is the number of records of this pass that stay stored.
'   2. every packet in TicketAgentState.Pending: the verdict the listener wrote (`done/<id>/result.json`, else `failed/<id>/reason.json`) or
'      the receiver's own refusal is sealed under `ticket-result:<packetId>` to the sender device ALONE and sent as `ticket-result`
'      (TicketPacket.Fit measures the `ticket-states` frame it will become, item GS). `ticket-ok` ends it; `refused capacity` shortens the free
'      text one more step at the next tick; `not-found` / `duplicate` mean there is nothing left to answer.
'   3. `projects.json` of the inbox root, when it or the set of trusted recipients changed, is sealed under `ticket-projects` to every OTHER
'      device of the entry that holds `e2e-v1` and a trusted key (at most 40) and sent as `ticket-projects-put`.
' This class never files a ticket and never opens or executes a file of a packet. It logs only codes and the 8-hex tag of a packetId.

''' <summary>The one ticket-receiving switch object for the life of the process, so the settings window that writes it and the agent that
''' listens to it are the SAME object (the way <see cref="ExchangeCommandSwitches"/> does it). Creating it reads nothing.</summary>
Friend NotInheritable Class ExchangeTicketReceive

    Private Sub New()
    End Sub

    Private Shared ReadOnly _settings As New TicketReceiveSettings()
    Private Shared ReadOnly _off As ITicketReceiveSettings = New OffSettings()

    ''' <summary>The registry-backed switch and inbox root of this process. The settings window calls <c>SetEnabled</c> / <c>SetInboxFolder</c> on
    ''' THIS object; the production agent listens to its <c>Changed</c>.</summary>
    Friend Shared ReadOnly Property Settings As TicketReceiveSettings
        Get
            Return _settings
        End Get
    End Property

    ''' <summary>A receiver that is never active: the default of the agent's ports, so a test that hands in nothing reads no registry.</summary>
    Friend Shared ReadOnly Property Off As ITicketReceiveSettings
        Get
            Return _off
        End Get
    End Property

    Private NotInheritable Class OffSettings
        Implements ITicketReceiveSettings

        Public Event Changed As EventHandler Implements ITicketReceiveSettings.Changed

        Public Function IsEnabled() As Boolean Implements ITicketReceiveSettings.IsEnabled
            Return False
        End Function

        Public Function InboxFolder() As String Implements ITicketReceiveSettings.InboxFolder
            Return ""
        End Function

        Public Function IsActive() As Boolean Implements ITicketReceiveSettings.IsActive
            Return False
        End Function

    End Class

End Class

Partial Friend NotInheritable Class ExchangeDeviceAgent

    Private Const TicketRequestTimeoutMs As Integer = 15000
    ''' <summary>A data stream that is silent this long is given up (the packet is tried again at the next tick).</summary>
    Private Const TicketIdleMs As Integer = 60000
    ''' <summary>Re-lists in one tick while the server says `more` and the last pass made progress.</summary>
    Private Const TicketMaxPasses As Integer = 8
    Private Const TicketCopyBufferBytes As Integer = 81920

    ''' <summary>The tick of the receiver, in milliseconds (60 s; a test shortens it).</summary>
    Friend Property TicketTickMs As Integer = 60000
    ''' <summary>Coalescing delay of the inbox verdict watcher, in milliseconds (a test shortens it).</summary>
    Friend Property TicketWatcherDebounceMs As Integer = TicketInboxWatcher.DefaultDebounceMs
    ''' <summary>How long a tick waits for the directory of this connection (it is not loaded when the welcome is handled).</summary>
    Friend Property TicketDirectoryWaitMs As Integer = 30000
    ''' <summary>The receiver's clock, epoch milliseconds (a test hands in its own).</summary>
    Friend Property TicketClockMs As Func(Of Long) = Function() DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()

    Private ReadOnly _ticketWake As New SemaphoreSlim(0, 1)
    ''' <summary>One tick at a time over the inbox, also across a reconnect (a loop of the old connection may still be finishing).</summary>
    Private ReadOnly _ticketRunGate As New SemaphoreSlim(1, 1)
    Private ReadOnly _ticketLock As New Object()
    ''' <summary>Refusal verdicts of this receiver not yet delivered (no listener file carries them). Guarded by <c>_ticketLock</c>.</summary>
    Private ReadOnly _ticketRefusals As New Dictionary(Of String, TicketVerdict)(StringComparer.Ordinal)
    ''' <summary>Item GS: the frame size a verdict may not reach any more after the server refused `capacity`. Guarded by <c>_ticketLock</c>.</summary>
    Private ReadOnly _ticketFrameLimits As New Dictionary(Of String, Integer)(StringComparer.Ordinal)
    ''' <summary>Watches <c>done/</c> and <c>failed/</c> while <c>TicketAgentState.Pending</c> is non-empty (FMSWIN-0756). Guarded by <c>_ticketLock</c>.</summary>
    Private _ticketWatcher As TicketInboxWatcher
    Private _ticketWatcherSession As ExchangeControlSession
    Private _ticketWatcherDisposed As Boolean
    Private _ticketState As TicketAgentState
    Private _ticketStateDeviceId As String = ""
    Private _hookedTicketSettings As ITicketReceiveSettings
    Private _ticketWelcomeSession As ExchangeControlSession
    Private _ticketWelcomeCt As CancellationToken
    Private _ticketLoop As Task
    Private _ticketLoopCt As CancellationToken
    Private Shared _ticketTempSwept As Integer

    ' ---------------------------------------------------------------------------------------------- state and the role

    ''' <summary>ONE state object per device id for the agent's life: the object's lock is what keeps two writers of one file apart.</summary>
    Private Function TicketStateFor(deviceId As String) As TicketAgentState
        SyncLock _gate
            If _ticketState Is Nothing OrElse Not String.Equals(_ticketStateDeviceId, deviceId, StringComparison.Ordinal) Then
                Dim created As New TicketAgentState(_ports.Credentials.FolderPath, deviceId)
                ' the state class is pure: it hands the number of owed verdicts it had to drop at its cap to this line of the log (a count, no id)
                created.PendingDropped = Sub(dropped As Integer) _ports.Log.Invoke("Exchange agent: " & dropped.ToString(System.Globalization.CultureInfo.InvariantCulture) & " owed ticket verdict(s) dropped, the list is full")
                _ticketState = created
                _ticketStateDeviceId = deviceId
            End If
            Return _ticketState
        End SyncLock
    End Function

    Private Function TicketNow() As Long
        Return TicketClockMs.Invoke()
    End Function

    ''' <summary>The server lists the ticket channel: `sealed` and `tickets` in the `features` of this connection's welcome.</summary>
    Private Shared Function TicketFeaturesOffered(session As ExchangeControlSession) As Boolean
        If session Is Nothing Then Return False
        Dim features As IReadOnlyList(Of String) = session.Features
        Return features IsNot Nothing AndAlso features.Contains(ExchangeSealedNames.FeatureSealed) AndAlso features.Contains(ExchangeWire.FeatureTickets)
    End Function

    ''' <summary>After an `enroll` or `register` that succeeded: what it declared is what the server holds for the id (the role `ticket-inbox`).</summary>
    Private Sub RecordTicketRoleDeclared(deviceId As String, declared As Boolean)
        If String.IsNullOrEmpty(deviceId) Then Return
        TicketStateFor(deviceId).SetRoleDeclared(declared)
    End Sub

    ''' <summary>The account was left: the state file of its device id and everything the receiver held in memory go.</summary>
    Private Sub ForgetTicketState(deviceId As String)
        ' a pass of the stopped connection may still be finishing: wait for it (briefly) so it cannot write the file again
        Dim held As Boolean = _ticketRunGate.Wait(2000)
        Try
            If Not String.IsNullOrEmpty(deviceId) Then TicketStateFor(deviceId).Forget()
            DisarmTicketWatcher()
            SyncLock _ticketLock
                _ticketRefusals.Clear()
                _ticketFrameLimits.Clear()
            End SyncLock
        Finally
            If held Then _ticketRunGate.Release()
        End Try
    End Sub

    ''' <summary>True when the `enroll` that was just built asked for the role `ticket-inbox`.</summary>
    Private Shared Function DeclaresTicketRole(description As ExchangeDeviceDescription) As Boolean
        Return description IsNot Nothing AndAlso description.Roles IsNot Nothing AndAlso description.Roles.Contains(ExchangeWire.RoleTicketInbox)
    End Function

    ''' <summary>True when the role `ticket-inbox` this device declared at its last `enroll` differs from what the settings say it should be:
    ''' declared with the receiver off or its folder gone (withdraw), or not declared with the receiver active (declare). Local only - no
    ''' connection and no frame. With a <paramref name="session"/> that does not list the ticket channel the role is not declared (a server
    ''' without `tickets` has nothing to send), but a declared role is always withdrawn.</summary>
    Friend Function IsTicketRoleDue(deviceId As String, Optional session As ExchangeControlSession = Nothing) As Boolean
        Dim settings As ITicketReceiveSettings = _ports.TicketReceive
        If settings Is Nothing OrElse String.IsNullOrEmpty(deviceId) Then Return False
        Dim wanted As Boolean = settings.IsActive()
        If Not wanted AndAlso Not File.Exists(TicketStateFor(deviceId).FilePath) Then Return False
        Dim declared As Boolean = TicketStateFor(deviceId).RoleDeclared()
        If wanted = declared Then Return False
        If wanted AndAlso session IsNot Nothing AndAlso Not TicketFeaturesOffered(session) Then Return False
        Return True
    End Function

    ''' <summary>True when the last successful `enroll` of the current account's device declared the role <c>ticket-inbox</c>.
    ''' Local read only: creates no file and makes no network call.</summary>
    Friend Function IsTicketRoleDeclared() As Boolean
        Dim account As ExchangeAccount = _ports.Accounts.Load()
        If account Is Nothing OrElse String.IsNullOrEmpty(account.DeviceId) Then Return False
        Return TicketStateFor(account.DeviceId).RoleDeclared()
    End Function

    ' ---------------------------------------------------------------------------------------------- listening to the settings

    ''' <summary>Starts to listen to the receiver's settings: a change asks for the refresh of the declaration and a pass of the loop. Called by
    ''' the constructor; calling it again changes nothing. <see cref="Dispose"/> lets go of it.</summary>
    Friend Sub ListenToTicketSettings()
        Dim settings As ITicketReceiveSettings = _ports.TicketReceive
        If settings Is Nothing Then Return
        SyncLock _gate
            If _disposed OrElse _hookedTicketSettings IsNot Nothing Then Return
            _hookedTicketSettings = settings
        End SyncLock
        AddHandler settings.Changed, AddressOf OnTicketSettingsChanged
    End Sub

    Private Sub StopListeningToTicketSettings()
        Dim hooked As ITicketReceiveSettings
        SyncLock _gate
            hooked = _hookedTicketSettings
            _hookedTicketSettings = Nothing
        End SyncLock
        If hooked IsNot Nothing Then RemoveHandler hooked.Changed, AddressOf OnTicketSettingsChanged
    End Sub

    Private Sub OnTicketSettingsChanged(sender As Object, e As EventArgs)
        Dim t As Task = Task.Run(Function() RefreshAfterTicketSettingsAsync())
    End Sub

    ''' <summary>The re-enrolment road of the command declaration (PresentDeviceKeyAsync with refresh) carries the new roles; when it cannot run
    ''' now (offline, a broadcast on the stream, no `pairing`, the pause of the gate) the role is declared at the next session start, because
    ''' <see cref="IsCommandDeclarationDue"/> asks for it at every change of the state or the directory.</summary>
    Private Async Function RefreshAfterTicketSettingsAsync() As Task
        Try
            Await RefreshDeclarationAsync().ConfigureAwait(False)
            TryStartTicketLoop()
            SignalTicketWake()
        Catch ex As Exception When TypeOf ex Is OperationCanceledException OrElse TypeOf ex Is IOException OrElse TypeOf ex Is ExchangeWireException OrElse TypeOf ex Is ObjectDisposedException
            _ports.Log.Invoke("Exchange agent: refreshing the ticket role did not finish: " & ex.GetType().Name)
        End Try
    End Function

    ' ---------------------------------------------------------------------------------------------- the stream

    ''' <summary>Called from <see cref="OnWelcomeAsync"/>: remembers the connection and starts the loop when everything allows it. Never awaits.</summary>
    Private Sub NoteTicketWelcome(session As ExchangeControlSession, ct As CancellationToken)
        SyncLock _gate
            _ticketWelcomeSession = session
            _ticketWelcomeCt = ct
        End SyncLock
        TryStartTicketLoop()
        SignalTicketWake()
    End Sub

    ''' <summary>Starts the loop of the current connection unless one already runs for it. Local reads only; with the receiver off nothing starts.</summary>
    Private Sub TryStartTicketLoop()
        Dim session As ExchangeControlSession
        Dim ct As CancellationToken
        SyncLock _gate
            If _disposed Then Return
            session = _ticketWelcomeSession
            ct = _ticketWelcomeCt
        End SyncLock
        If session Is Nothing OrElse ct.IsCancellationRequested Then Return
        If Not TicketLoopWanted(session) Then Return
        SyncLock _gate
            If _disposed OrElse Not ReferenceEquals(session, _session) Then Return
            If _ticketLoop IsNot Nothing AndAlso Not _ticketLoop.IsCompleted AndAlso _ticketLoopCt.Equals(ct) Then Return
            _ticketLoopCt = ct
            _ticketLoop = Task.Run(Function() RunTicketLoopAsync(session, ct))
        End SyncLock
    End Sub

    ''' <summary>The settings are active, the server lists the channel and this device declared the role.</summary>
    Private Function TicketLoopWanted(session As ExchangeControlSession) As Boolean
        Dim settings As ITicketReceiveSettings = _ports.TicketReceive
        If settings Is Nothing OrElse Not settings.IsActive() Then Return False
        If Not TicketFeaturesOffered(session) Then Return False
        Return TicketStateFor(session.ConnectionOptions.Credentials.DeviceId).RoleDeclared()
    End Function

    ''' <summary>The same, and the session is online, current, able to seal and has its directory.</summary>
    Private Function TicketPassAllowed(session As ExchangeControlSession) As Boolean
        If _disposed OrElse session Is Nothing OrElse session.State <> ExchangeAgentState.Online Then Return False
        SyncLock _gate
            If Not ReferenceEquals(session, _session) Then Return False
        End SyncLock
        If Not TicketLoopWanted(session) Then Return False
        Return session.Model.HasSnapshot AndAlso session.Sealed.HasOwnKey AndAlso session.Sealed.ServerSealed
    End Function

    ''' <summary>A `ticket-arrived` hint, a settings change or a welcome: the loop runs a pass now instead of at its next tick.</summary>
    Friend Sub SignalTicketWake()
        Try
            _ticketWake.Release()
        Catch ex As SemaphoreFullException
            ' a wake is already waiting
        End Try
    End Sub

    ''' <summary>The ticket frames the server may send unasked (called by <see cref="OnMessage"/>). `ticket-arrived` only wakes the loop; every
    ''' other ticket frame is the late answer of a request that gave up waiting, and is dropped.</summary>
    Private Sub HandleTicketMessage(session As ExchangeControlSession, message As ExchangeEnvelope)
        If message.Is(ExchangeEnvelopeTypes.TicketArrived) AndAlso TicketLoopWanted(session) Then SignalTicketWake()
    End Sub

    Private Shared Function IsTicketFrame(message As ExchangeEnvelope) As Boolean
        Return message IsNot Nothing AndAlso message.Type.StartsWith("ticket-", StringComparison.Ordinal)
    End Function

    Private Async Function RunTicketLoopAsync(session As ExchangeControlSession, ct As CancellationToken) As Task
        _ports.Log.Invoke("Exchange agent: ticket receiver started")
        Try
            While Not ct.IsCancellationRequested AndAlso Not _disposed
                Try
                    Await RunTicketPassAsync(session, ct).ConfigureAwait(False)
                Catch ex As Exception When Not TypeOf ex Is OperationCanceledException AndAlso Not TypeOf ex Is OutOfMemoryException
                    ' a pass that fails is tried again at the next tick; only the end of the connection ends the loop
                    _ports.Log.Invoke("Exchange agent: a ticket pass did not finish: " & ex.GetType().Name)
                End Try
                Await _ticketWake.WaitAsync(Math.Max(1, TicketTickMs), ct).ConfigureAwait(False)
            End While
        Catch ex As OperationCanceledException
            ' the connection ended
        Catch ex As Exception When Not TypeOf ex Is OutOfMemoryException
            _ports.Log.Invoke("Exchange agent: the ticket receiver stopped on an unexpected " & ex.GetType().Name)
        Finally
            DisarmTicketWatcher(session)
        End Try
        _ports.Log.Invoke("Exchange agent: ticket receiver ended")
    End Function

    Private Async Function RunTicketPassAsync(session As ExchangeControlSession, ct As CancellationToken) As Task
        Await _ticketRunGate.WaitAsync(ct).ConfigureAwait(False)
        Try
            If Not TicketLoopWanted(session) Then
                DisarmTicketWatcher(session)
                Return
            End If
            If Not Await WaitForTicketDirectoryAsync(session, ct).ConfigureAwait(False) Then
                DisarmTicketWatcher(session)
                Return
            End If
            If Not TicketPassAllowed(session) Then
                DisarmTicketWatcher(session)
                Return
            End If
            Dim ownDeviceId As String = session.ConnectionOptions.Credentials.DeviceId
            Using ownKey As ExchangeDeviceKey = KeyStore().TryLoad(ownDeviceId)
                If ownKey Is Nothing Then
                    DisarmTicketWatcher(session)
                    Return
                End If
                Dim ctx As New TicketPassContext(session, ownDeviceId, ownKey, _ports.TicketReceive.InboxFolder(), TicketStateFor(ownDeviceId))
                Await ReceiveTicketQueueAsync(ctx, ct).ConfigureAwait(False)
                Dim pending As IReadOnlyList(Of TicketPendingVerdict) = ctx.State.Pending(TicketNow())
                SyncTicketWatcher(ctx, pending.Count > 0)
                If pending.Count > 0 Then
                    Await SendTicketVerdictsAsync(ctx, pending, ct).ConfigureAwait(False)
                    SyncTicketWatcher(ctx, ctx.State.Pending(TicketNow()).Count > 0)
                End If
                Await PublishTicketProjectsAsync(ctx, ct).ConfigureAwait(False)
            End Using
        Finally
            _ticketRunGate.Release()
        End Try
    End Function

    Private Function IsCurrentTicketSession(session As ExchangeControlSession) As Boolean
        If _disposed OrElse session Is Nothing Then Return False
        SyncLock _gate
            Return ReferenceEquals(session, _session)
        End SyncLock
    End Function

    ''' <summary>Arms the verdict watcher while <paramref name="hasPending"/> is True and the session is still current; disarms otherwise.</summary>
    Private Sub SyncTicketWatcher(ctx As TicketPassContext, hasPending As Boolean)
        If Not hasPending OrElse Not IsCurrentTicketSession(ctx.Session) Then
            DisarmTicketWatcher(ctx.Session)
            Return
        End If
        SyncLock _ticketLock
            If _ticketWatcherDisposed OrElse _disposed Then Return
            If _ticketWatcher Is Nothing Then
                _ticketWatcher = New TicketInboxWatcher(AddressOf SignalTicketWake, TicketWatcherDebounceMs, AddressOf LogTicketWatcherFallback)
            End If
            _ticketWatcherSession = ctx.Session
            _ticketWatcher.Sync(ctx.InboxRoot, True)
        End SyncLock
        If Not IsCurrentTicketSession(ctx.Session) Then DisarmTicketWatcher(ctx.Session)
    End Sub

    ''' <summary>Disarms the verdict watcher synchronously. When <paramref name="onlySession"/> is given, ignores a watcher already owned by a newer session.</summary>
    Private Sub DisarmTicketWatcher(Optional onlySession As ExchangeControlSession = Nothing)
        SyncLock _ticketLock
            If onlySession IsNot Nothing AndAlso _ticketWatcherSession IsNot Nothing AndAlso Not ReferenceEquals(_ticketWatcherSession, onlySession) Then Return
            _ticketWatcherSession = Nothing
            If _ticketWatcher IsNot Nothing Then _ticketWatcher.Disarm()
        End SyncLock
    End Sub

    ''' <summary>Permanently disposes the verdict watcher and its coalescing timer during agent disposal.</summary>
    Private Sub DisposeTicketWatcher()
        Dim watcher As TicketInboxWatcher = Nothing
        SyncLock _ticketLock
            _ticketWatcherDisposed = True
            _ticketWatcherSession = Nothing
            watcher = _ticketWatcher
            _ticketWatcher = Nothing
        End SyncLock
        If watcher IsNot Nothing Then watcher.Dispose()
    End Sub

    Private Sub LogTicketWatcherFallback(kind As String)
        _ports.Log.Invoke("Exchange agent: ticket inbox watcher fallback (" & If(kind, "error") & ")")
    End Sub

    ''' <summary>The directory is not loaded when the welcome is handled: the pass waits for it, up to <see cref="TicketDirectoryWaitMs"/>.</summary>
    Private Async Function WaitForTicketDirectoryAsync(session As ExchangeControlSession, ct As CancellationToken) As Task(Of Boolean)
        Dim waited As Integer = 0
        While Not session.Model.HasSnapshot AndAlso waited < TicketDirectoryWaitMs
            Await Task.Delay(250, ct).ConfigureAwait(False)
            waited += 250
        End While
        Return session.Model.HasSnapshot
    End Function

    ' ---------------------------------------------------------------------------------------------- 1. the queue

    Private Async Function ReceiveTicketQueueAsync(ctx As TicketPassContext, ct As CancellationToken) As Task
        ' The server's `since` is an OFFSET: the number of packets it still stores, oldest first, to skip. A record this pass could not take
        ' off the queue (skipped, failed, backed off, unreadable: not acknowledged) stays stored, so the next page asks to skip as many as
        ' were seen staying, and a page made only of such records no longer hides the pages behind it. Acknowledged records have left
        ' the list and are not counted. Every pass starts again at 0.
        Dim staying As Long = 0L
        For pass As Integer = 1 To TicketMaxPasses
            If ct.IsCancellationRequested Then Return
            Dim reply As ExchangeEnvelope = Await ctx.Session.RequestAsync(ExchangeMessages.TicketList(staying), New String() {ExchangeEnvelopeTypes.TicketQueue},
                                                                           TicketRequestTimeoutMs, ct).ConfigureAwait(False)
            If reply Is Nothing Then Return
            If Not reply.Is(ExchangeEnvelopeTypes.TicketQueue) Then
                _ports.Log.Invoke("Exchange agent: ticket-list refused: " & TicketReason(reply))
                Return
            End If
            Dim seen As Integer = 0
            For Each raw As String In reply.Records("records")
                If ct.IsCancellationRequested Then Return
                seen += 1
                Dim record As TicketQueueRecord = Nothing
                Dim taken As Boolean = False
                If TicketQueueRecord.TryParse(raw, record) Then taken = Await ProcessTicketRecordAsync(ctx, record, ct).ConfigureAwait(False)
                If Not taken Then staying += 1L
            Next
            If Not reply.Flag("more") OrElse seen = 0 Then Return
        Next
    End Function

    ''' <summary>One queued packet. True when it was acknowledged (it leaves the queue), False when it stays for the next tick.</summary>
    Private Async Function ProcessTicketRecordAsync(ctx As TicketPassContext, record As TicketQueueRecord, ct As CancellationToken) As Task(Of Boolean)
        Dim tag As String = ExchangeIds.ForLog(record.PacketId)
        Dim box As ExchangeSealedBox = Nothing
        If Not TicketPacket.IsValidPacketId(record.PacketId) OrElse Not ExchangeSealedBox.TryParse(record.BoxJson, box) Then
            _ports.Log.Invoke("Exchange agent: ticket " & tag & " left queued (no readable box)")
            Return False
        End If
        Dim session As ExchangeControlSession = ctx.Session
        Dim opened As TicketOpenedBox = TicketPacket.OpenBox(box, record.PacketId, record.SourceDeviceId, ctx.OwnDeviceId, ctx.OwnKey,
                                                             Function(fromDevice As String) session.Sealed.TrustedKeyOf(fromDevice), TicketNow())
        Dim acknowledged As Boolean = False
        Try
            If opened.Status = TicketBoxStatus.Skipped Then
                _ports.Log.Invoke("Exchange agent: ticket " & tag & " left queued (box not judged here)")
            ElseIf opened.Status = TicketBoxStatus.Refused Then
                acknowledged = Await RefuseTicketAsync(ctx, record, opened.Refusal, opened.Detail, ct).ConfigureAwait(False)
            Else
                acknowledged = Await DepositTicketAsync(ctx, record, opened, ct).ConfigureAwait(False)
            End If
        Finally
            opened.Wipe()
        End Try
        ' it left the queue: whatever failures were counted for it are over
        If acknowledged Then ctx.State.ClearAttempt(record.PacketId)
        Return acknowledged
    End Function

    Private Async Function DepositTicketAsync(ctx As TicketPassContext, record As TicketQueueRecord, opened As TicketOpenedBox, ct As CancellationToken) As Task(Of Boolean)
        Dim tag As String = ExchangeIds.ForLog(record.PacketId)
        Dim payload As TicketPayload = opened.Payload
        ' a packet that is already in the inbox is not fetched again (a lost acknowledgement, a second path): it is only acknowledged
        If TicketReceiver.IsPresent(ctx.InboxRoot, record.PacketId) Then
            _ports.Log.Invoke("Exchange agent: ticket " & tag & " already in the inbox")
            Return Await AcknowledgeAndOweAsync(ctx, record, ct).ConfigureAwait(False)
        End If
        If record.Size <> payload.SealedSize Then
            Return Await RefuseTicketAsync(ctx, record, TicketRefusal.TotalSizeMismatch, Nothing, ct).ConfigureAwait(False)
        End If

        ' a packet whose last fetch or deposit failed is not fetched again before its back-off ends (item GM liveness: the same sealed
        ' packet is never downloaded in full at every tick). It stays queued; the tick after the back-off tries it again.
        If ctx.State.IsBackedOff(record.PacketId, TicketNow()) Then Return False

        Dim fetched As TicketFetched = Await FetchTicketBytesAsync(ctx, record.PacketId, record.Size, ct).ConfigureAwait(False)
        If fetched.Outcome <> TicketFetchOutcome.Fetched Then
            Return NoteTicketFailure(ctx, record.PacketId, "not fetched (" & fetched.Outcome.ToString() & ")")
        End If
        Dim result As TicketDepositResult = Nothing
        Try
            Using source As New FileStream(fetched.TempPath, FileMode.Open, FileAccess.Read, FileShare.Read, TicketCopyBufferBytes, FileOptions.SequentialScan)
                result = TicketReceiver.Deposit(ctx.InboxRoot, payload, source, record.Size, opened.ValueKey)
            End Using
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            Return NoteTicketFailure(ctx, record.PacketId, "could not be read back (" & ex.GetType().Name & ")")
        Finally
            DeleteTicketTemp(fetched.TempPath)
        End Try

        Select Case result.Outcome
            Case TicketDepositOutcome.Deposited, TicketDepositOutcome.AlreadyPresent
                _ports.Log.Invoke("Exchange agent: ticket " & tag & " " & result.Outcome.ToString())
                Return Await AcknowledgeAndOweAsync(ctx, record, ct).ConfigureAwait(False)
            Case TicketDepositOutcome.Refused
                Return Await RefuseTicketAsync(ctx, record, result.Refusal, result.Detail, ct).ConfigureAwait(False)
            Case Else
                Return NoteTicketFailure(ctx, record.PacketId, "not deposited")
        End Select
    End Function

    ''' <summary>A fetch or a deposit of the packet failed: the failure is counted and the packet is not fetched again before its back-off
    ''' ends (2, 5, 15, 60 minutes, then every 6 hours). Always False, for the caller to return: the packet stays queued. The log line
    ''' carries the 8-hex tag, the count and the wait, nothing else.</summary>
    Private Function NoteTicketFailure(ctx As TicketPassContext, packetId As String, what As String) As Boolean
        Dim tag As String = ExchangeIds.ForLog(packetId)
        Dim attempts As Integer = ctx.State.NoteFailure(packetId, TicketNow())
        If attempts > 0 Then
            Dim minutes As Long = TicketAgentState.BackoffMs(attempts) \ 60000L
            _ports.Log.Invoke("Exchange agent: ticket " & tag & " " & what & ", failure " & attempts.ToString(System.Globalization.CultureInfo.InvariantCulture) &
                              ", not fetched again for " & minutes.ToString(System.Globalization.CultureInfo.InvariantCulture) & " min")
        Else
            _ports.Log.Invoke("Exchange agent: ticket " & tag & " " & what & ", tried again at the next pass")
        End If
        Return False
    End Function

    ''' <summary>The verdict is owed: the entry goes into the state file FIRST (from where the verdict pass sends it), then `ticket-ack`. An
    ''' entry for a packet the server still holds is harmless: when the acknowledgement does not get through, the entry stays, the next tick
    ''' finds the folder in the inbox (no second deposit, no fetch) and acknowledges again. An acknowledgement with no entry behind it would be a
    ''' verdict nobody owes, so when the entry cannot be kept the packet is NOT acknowledged and stays queued.</summary>
    Private Async Function AcknowledgeAndOweAsync(ctx As TicketPassContext, record As TicketQueueRecord, ct As CancellationToken) As Task(Of Boolean)
        If Not ctx.State.AddPending(record.PacketId, record.SourceDeviceId, TicketNow()) Then
            _ports.Log.Invoke("Exchange agent: ticket " & ExchangeIds.ForLog(record.PacketId) & " not acknowledged, its verdict could not be kept")
            Return False
        End If
        Return Await AckTicketAsync(ctx, record.PacketId, ct).ConfigureAwait(False)
    End Function

    ''' <summary>Item GQ: the packet is discarded whole. The sealed refusal verdict is owed (recorded first) and `ticket-ack` follows - but the
    ''' verdict only to a sender whose key this device trusts (an untrusted sender cannot be sealed to; the packet is acknowledged anyway).</summary>
    Private Async Function RefuseTicketAsync(ctx As TicketPassContext, record As TicketQueueRecord, refusal As String, detail As String, ct As CancellationToken) As Task(Of Boolean)
        Dim tag As String = ExchangeIds.ForLog(record.PacketId)
        _ports.Log.Invoke("Exchange agent: ticket " & tag & " refused: " & If(refusal, "unknown"))
        ' an untrusted sender cannot be sealed to: nothing is owed, the packet is only acknowledged
        If String.IsNullOrEmpty(ctx.Session.Sealed.TrustedKeyOf(record.SourceDeviceId)) Then
            Return Await AckTicketAsync(ctx, record.PacketId, ct).ConfigureAwait(False)
        End If
        ' the debt first, then the acknowledgement (see AcknowledgeAndOweAsync): a refusal whose acknowledgement does not get through is
        ' judged and recorded the same way at the next tick
        SyncLock _ticketLock
            _ticketRefusals(record.PacketId) = TicketPacket.RefusalVerdict(refusal, detail)
        End SyncLock
        If Not ctx.State.AddPending(record.PacketId, record.SourceDeviceId, TicketNow()) Then
            ForgetTicketMemory(record.PacketId)
            _ports.Log.Invoke("Exchange agent: ticket " & tag & " not acknowledged, its verdict could not be kept")
            Return False
        End If
        Return Await AckTicketAsync(ctx, record.PacketId, ct).ConfigureAwait(False)
    End Function

    Private Async Function AckTicketAsync(ctx As TicketPassContext, packetId As String, ct As CancellationToken) As Task(Of Boolean)
        Dim tag As String = ExchangeIds.ForLog(packetId)
        Dim reply As ExchangeEnvelope = Await ctx.Session.RequestAsync(ExchangeMessages.TicketAck(packetId), New String() {ExchangeEnvelopeTypes.TicketOk},
                                                                       TicketRequestTimeoutMs, ct).ConfigureAwait(False)
        If reply Is Nothing Then
            _ports.Log.Invoke("Exchange agent: ticket-ack of " & tag & " not answered")
            Return False
        End If
        If reply.Is(ExchangeEnvelopeTypes.TicketOk) Then Return True
        Dim why As String = TicketReason(reply)
        ' the server no longer holds it (another receiver acknowledged it, or it expired): the queue matches what was wanted
        If String.Equals(why, "not-found", StringComparison.Ordinal) Then Return True
        _ports.Log.Invoke("Exchange agent: ticket-ack of " & tag & " refused: " & why)
        Return False
    End Function

    ' ---------------------------------------------------------------------------------------------- the data stream

    Private Enum TicketFetchOutcome
        Fetched = 0
        NotFound = 1
        Failed = 2
    End Enum

    Private NotInheritable Class TicketFetched

        Public ReadOnly Outcome As TicketFetchOutcome
        Public ReadOnly TempPath As String

        Public Sub New(outcome As TicketFetchOutcome, tempPath As String)
            Me.Outcome = outcome
            Me.TempPath = tempPath
        End Sub

    End Class

    ''' <summary>`ticket-get` on a data stream of its own: the answer `ticket-data`, then exactly `size` raw sealed bytes, staged into a temp file
    ''' (the opening stream reads synchronously and a deposit needs the bytes twice-checked before anything is placed). The caller deletes the file.</summary>
    Private Async Function FetchTicketBytesAsync(ctx As TicketPassContext, packetId As String, expectedSize As Long, ct As CancellationToken) As Task(Of TicketFetched)
        Dim options As ExchangeControlOptions = ctx.Session.ConnectionOptions
        Dim dataStream As ExchangeOpenResult = Await ExchangeSessions.HelloAsync(options.Transport, options.Server, options.Pin, options.Credentials,
                                                                                 options.ProductVersion, 0, ct).ConfigureAwait(False)
        Dim tempPath As String = Nothing
        Try
            If Not dataStream.IsConnected Then Return New TicketFetched(TicketFetchOutcome.Failed, Nothing)
            Await dataStream.Writer.WriteAsync(ExchangeMessages.TicketGet(packetId), ct).ConfigureAwait(False)
            Dim reply As ExchangeEnvelope = Await ReadTicketReplyAsync(dataStream.Reader, ct).ConfigureAwait(False)
            If reply.Is(ExchangeEnvelopeTypes.Refused) Then
                Return New TicketFetched(If(String.Equals(TicketReason(reply), "not-found", StringComparison.Ordinal), TicketFetchOutcome.NotFound, TicketFetchOutcome.Failed), Nothing)
            End If
            If Not reply.Is(ExchangeEnvelopeTypes.TicketData) OrElse Not String.Equals(reply.Text("packetId"), packetId, StringComparison.Ordinal) OrElse reply.Number("size") <> expectedSize Then
                Return New TicketFetched(TicketFetchOutcome.Failed, Nothing)
            End If
            tempPath = Path.Combine(TicketTempFolder(), Guid.NewGuid().ToString("N") & ".fmsticket")
            If Not Await CopyExactAsync(dataStream.Stream, tempPath, expectedSize, ct).ConfigureAwait(False) Then Return New TicketFetched(TicketFetchOutcome.Failed, Nothing)
            Dim staged As String = tempPath
            tempPath = Nothing
            Return New TicketFetched(TicketFetchOutcome.Fetched, staged)
        Catch ex As Exception When TypeOf ex Is OperationCanceledException OrElse TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is ExchangeWireException OrElse TypeOf ex Is ObjectDisposedException
            Return New TicketFetched(TicketFetchOutcome.Failed, Nothing)
        Finally
            dataStream.Dispose()
            If tempPath IsNot Nothing Then DeleteTicketTemp(tempPath)
        End Try
    End Function

    ''' <summary>The next known envelope, bounded by the idle time: a server that goes silent ends the exchange.</summary>
    Private Shared Async Function ReadTicketReplyAsync(reader As ExchangeFrameReader, ct As CancellationToken) As Task(Of ExchangeEnvelope)
        Using linked As CancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(ct)
            linked.CancelAfter(TicketIdleMs)
            Return Await ExchangeSessions.ReadKnownAsync(reader, linked.Token).ConfigureAwait(False)
        End Using
    End Function

    ''' <summary>Copies exactly <paramref name="size"/> bytes of the stream into a new file; False when the stream ends early.</summary>
    Private Shared Async Function CopyExactAsync(source As Stream, path As String, size As Long, ct As CancellationToken) As Task(Of Boolean)
        Dim buffer(TicketCopyBufferBytes - 1) As Byte
        Dim remaining As Long = size
        Using target As New FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, TicketCopyBufferBytes, True)
            Using linked As CancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(ct)
                While remaining > 0
                    linked.CancelAfter(TicketIdleMs)
                    Dim got As Integer = Await source.ReadAsync(buffer, 0, CInt(Math.Min(remaining, CLng(buffer.Length))), linked.Token).ConfigureAwait(False)
                    If got <= 0 Then Return False
                    Await target.WriteAsync(buffer, 0, got, ct).ConfigureAwait(False)
                    remaining -= got
                End While
            End Using
            Await target.FlushAsync(ct).ConfigureAwait(False)
        End Using
        Return True
    End Function

    Private Shared Function TicketTempFolder() As String
        Dim folder As String = Path.Combine(Path.GetTempPath(), "FastMediaSorter-tickets")
        Directory.CreateDirectory(folder)
        If Interlocked.Exchange(_ticketTempSwept, 1) = 0 Then SweepTicketTemp(folder)
        Return folder
    End Function

    ''' <summary>A staged file a crash left behind (sealed bytes, nothing readable) is removed once it is a day old.</summary>
    Private Shared Sub SweepTicketTemp(folder As String)
        Try
            Dim limit As DateTime = DateTime.UtcNow.AddDays(-1)
            For Each stale As String In Directory.EnumerateFiles(folder, "*.fmsticket")
                If File.GetLastWriteTimeUtc(stale) < limit Then DeleteTicketTemp(stale)
            Next
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
        End Try
    End Sub

    Private Shared Sub DeleteTicketTemp(path As String)
        Try
            If Not String.IsNullOrEmpty(path) AndAlso File.Exists(path) Then File.Delete(path)
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
        End Try
    End Sub

    ' ---------------------------------------------------------------------------------------------- 2. the verdicts

    ''' <summary>Every acknowledged packet whose verdict is not yet delivered: the verdict is sealed to the sender alone and sent as
    ''' `ticket-result`.</summary>
    Private Async Function SendTicketVerdictsAsync(ctx As TicketPassContext, pending As IReadOnlyList(Of TicketPendingVerdict), ct As CancellationToken) As Task
        For Each owed As TicketPendingVerdict In pending
            If ct.IsCancellationRequested Then Return
            Dim packetId As String = owed.PacketId
            Dim senderId As String = owed.SenderDeviceId
            Dim tag As String = ExchangeIds.ForLog(packetId)
            Dim verdict As TicketVerdict = TicketVerdictOf(ctx, packetId)
            If verdict Is Nothing Then Continue For
            Dim senderKey As String = ctx.Session.Sealed.TrustedKeyOf(senderId)
            If String.IsNullOrEmpty(senderKey) Then Continue For

            Dim sealer As Func(Of Byte(), String) = Function(clear As Byte()) SealTicketVerdict(ctx, packetId, senderId, senderKey, clear)
            Dim fitted As TicketFittedVerdict = TicketPacket.Fit(packetId, verdict, sealer, FrameLimitFor(packetId))
            If Not fitted.Fits Then
                If fitted.FrameBytes > 0 Then
                    ' even the shortest text does not fit: nothing more can be done for this packet
                    _ports.Log.Invoke("Exchange agent: verdict of ticket " & tag & " does not fit a frame, dropped")
                    ctx.State.RemovePending(packetId)
                    ForgetTicketMemory(packetId)
                Else
                    _ports.Log.Invoke("Exchange agent: verdict of ticket " & tag & " could not be sealed")
                End If
                Continue For
            End If

            Dim reply As ExchangeEnvelope = Await ctx.Session.RequestAsync(ExchangeMessages.TicketResult(packetId, fitted.BoxJson), New String() {ExchangeEnvelopeTypes.TicketOk},
                                                                           TicketRequestTimeoutMs, ct).ConfigureAwait(False)
            If reply Is Nothing Then Return
            If reply.Is(ExchangeEnvelopeTypes.TicketOk) Then
                ctx.State.RemovePending(packetId)
                ForgetTicketMemory(packetId)
                _ports.Log.Invoke("Exchange agent: verdict of ticket " & tag & " delivered")
                Continue For
            End If
            Dim why As String = TicketReason(reply)
            Select Case why
                Case "capacity"
                    ' item GS: the frame was too large for the server; one more step of the ladder at the next tick
                    SyncLock _ticketLock
                        _ticketFrameLimits(packetId) = Math.Max(1, fitted.FrameBytes - 1)
                    End SyncLock
                    _ports.Log.Invoke("Exchange agent: verdict of ticket " & tag & " refused capacity, shortened at the next pass")
                Case "not-found", "duplicate"
                    ' the server holds no such packet, or already holds its verdict: nothing is left to answer
                    ctx.State.RemovePending(packetId)
                    ForgetTicketMemory(packetId)
                    _ports.Log.Invoke("Exchange agent: verdict of ticket " & tag & " needs no answer (" & why & ")")
                Case Else
                    _ports.Log.Invoke("Exchange agent: verdict of ticket " & tag & " refused: " & why)
            End Select
        Next
    End Function

    ''' <summary>The receiver's own refusal first (no listener file carries it), else what the listener wrote in the inbox.</summary>
    Private Function TicketVerdictOf(ctx As TicketPassContext, packetId As String) As TicketVerdict
        SyncLock _ticketLock
            Dim own As TicketVerdict = Nothing
            If _ticketRefusals.TryGetValue(packetId, own) Then Return own
        End SyncLock
        Return TicketReceiver.ReadVerdict(ctx.InboxRoot, packetId)
    End Function

    Private Function FrameLimitFor(packetId As String) As Integer
        SyncLock _ticketLock
            Dim limit As Integer
            If _ticketFrameLimits.TryGetValue(packetId, limit) Then Return limit
        End SyncLock
        Return ExchangeWire.MaxFrameAuthenticated
    End Function

    Private Sub ForgetTicketMemory(packetId As String)
        SyncLock _ticketLock
            _ticketRefusals.Remove(packetId)
            _ticketFrameLimits.Remove(packetId)
        End SyncLock
    End Sub

    ''' <summary>The verdict, sealed under `ticket-result:&lt;packetId&gt;` to the sender device alone with the key this device trusts for it
    ''' (never the key the packet's box carried). The box JSON, or Nothing when it cannot be sealed.</summary>
    Private Shared Function SealTicketVerdict(ctx As TicketPassContext, packetId As String, senderDeviceId As String, senderKem As String, clear As Byte()) As String
        Dim sealed As ExchangeSealResult = ExchangeSealedBoxes.Seal(clear, ExchangeSealedContext.TicketResult(packetId), ctx.OwnDeviceId, ctx.OwnKey,
                                                                    New ExchangeSealedRecipient() {New ExchangeSealedRecipient(senderDeviceId, senderKem)})
        If Not sealed.Succeeded OrElse sealed.Box Is Nothing Then Return Nothing
        Return sealed.Box.ToJson()
    End Function

    ' ---------------------------------------------------------------------------------------------- 3. projects.json

    ''' <summary>`projects.json` of the inbox root is published (sealed, to the other devices of the entry that can read it) whenever it or the
    ''' set of those devices changed since the last `ticket-ok`.</summary>
    Private Async Function PublishTicketProjectsAsync(ctx As TicketPassContext, ct As CancellationToken) As Task
        If ct.IsCancellationRequested Then Return
        Dim bytes As Byte() = TicketReceiver.ReadProjects(ctx.InboxRoot)
        If bytes Is Nothing OrElse bytes.Length = 0 OrElse bytes.Length > TicketPacket.MaxBoxPayloadBytes Then Return
        If Not IsWellFormedJson(bytes) Then Return
        Dim recipients As IReadOnlyList(Of ExchangeSealedRecipient) = ctx.Session.Sealed.Recipients(False)
        If recipients.Count = 0 Then Return
        Dim mark As String = ProjectsMark(bytes, recipients)
        If String.Equals(ctx.State.ProjectsSha256(), mark, StringComparison.Ordinal) Then Return

        Dim sealed As ExchangeSealResult = ExchangeSealedBoxes.Seal(bytes, ExchangeSealedContext.TicketProjects, ctx.OwnDeviceId, ctx.OwnKey, recipients)
        If Not sealed.Succeeded OrElse sealed.Box Is Nothing Then
            _ports.Log.Invoke("Exchange agent: projects could not be sealed: " & sealed.Outcome.ToString())
            Return
        End If
        Dim reply As ExchangeEnvelope = Await ctx.Session.RequestAsync(ExchangeMessages.TicketProjectsPut(sealed.Box.ToJson()), New String() {ExchangeEnvelopeTypes.TicketOk},
                                                                       TicketRequestTimeoutMs, ct).ConfigureAwait(False)
        If reply Is Nothing Then Return
        If reply.Is(ExchangeEnvelopeTypes.TicketOk) Then
            ctx.State.SetProjectsSha256(mark)
            _ports.Log.Invoke("Exchange agent: projects published to " & recipients.Count.ToString(Globalization.CultureInfo.InvariantCulture) & " device(s)")
        Else
            _ports.Log.Invoke("Exchange agent: projects refused: " & TicketReason(reply))
        End If
    End Function

    Private Shared Function IsWellFormedJson(bytes As Byte()) As Boolean
        Try
            Using doc As JsonDocument = JsonDocument.Parse(bytes)
                Return True
            End Using
        Catch ex As JsonException
            Return False
        End Try
    End Function

    ''' <summary>The mark of what was published: the SHA-256 of the file folded with the (sorted) set of recipients and their keys, so a
    ''' device that joined, lost its key or changed it makes the next tick publish again.</summary>
    Private Shared Function ProjectsMark(bytes As Byte(), recipients As IReadOnlyList(Of ExchangeSealedRecipient)) As String
        Dim sb As New StringBuilder(TicketPacket.Sha256Hex(bytes))
        For Each line As String In recipients.Select(Function(r As ExchangeSealedRecipient) r.DeviceId & "=" & r.Kem).OrderBy(Function(s As String) s, StringComparer.Ordinal)
            sb.Append("|"c).Append(line)
        Next
        Return TicketPacket.Sha256Hex(Encoding.UTF8.GetBytes(sb.ToString()))
    End Function

    ' ---------------------------------------------------------------------------------------------- small pieces

    Private Shared ReadOnly TicketReasons As String() = {"not-permitted", "limit-reached", "capacity", "no-receiver", "duplicate", "not-found"}

    ''' <summary>The `refused.reason` of an answer as a name that is safe to log and to branch on: one of the six of item GK, a name of the
    ''' append-only table, or "other".</summary>
    Private Shared Function TicketReason(reply As ExchangeEnvelope) As String
        Dim raw As String = reply.Text("reason")
        If Array.IndexOf(TicketReasons, raw) >= 0 Then Return raw
        Dim known As String = ExchangeRefusals.WireName(ExchangeRefusals.Parse(raw))
        Return If(known.Length > 0, known, "other")
    End Function

    ''' <summary>What one pass holds: the connection, this device's id and key, the inbox root and the state file. Holds a key: its text is the type name.</summary>
    Private NotInheritable Class TicketPassContext

        Public ReadOnly Session As ExchangeControlSession
        Public ReadOnly OwnDeviceId As String
        Public ReadOnly OwnKey As ExchangeDeviceKey
        Public ReadOnly InboxRoot As String
        Public ReadOnly State As TicketAgentState

        Public Sub New(session As ExchangeControlSession, ownDeviceId As String, ownKey As ExchangeDeviceKey, inboxRoot As String, state As TicketAgentState)
            Me.Session = session
            Me.OwnDeviceId = ownDeviceId
            Me.OwnKey = ownKey
            Me.InboxRoot = inboxRoot
            Me.State = state
        End Sub

        Public Overrides Function ToString() As String
            Return NameOf(TicketPassContext)
        End Function

    End Class

    ''' <summary>One record of a `ticket-queue` (item GK): `packetId`, `size`, `sourceDeviceId` and the `box` as the raw JSON it came with.</summary>
    Private NotInheritable Class TicketQueueRecord

        Public ReadOnly PacketId As String
        Public ReadOnly SourceDeviceId As String
        Public ReadOnly Size As Long
        Public ReadOnly BoxJson As String

        Private Sub New(packetId As String, sourceDeviceId As String, size As Long, boxJson As String)
            Me.PacketId = packetId
            Me.SourceDeviceId = sourceDeviceId
            Me.Size = size
            Me.BoxJson = boxJson
        End Sub

        Public Shared Function TryParse(raw As String, ByRef record As TicketQueueRecord) As Boolean
            record = Nothing
            If String.IsNullOrEmpty(raw) Then Return False
            Try
                Using doc As JsonDocument = JsonDocument.Parse(raw)
                    Dim root As JsonElement = doc.RootElement
                    If root.ValueKind <> JsonValueKind.Object Then Return False
                    Dim packetId As JsonElement = Nothing
                    Dim source As JsonElement = Nothing
                    Dim size As JsonElement = Nothing
                    Dim box As JsonElement = Nothing
                    Dim sizeValue As Long
                    If Not root.TryGetProperty("packetId", packetId) OrElse packetId.ValueKind <> JsonValueKind.String Then Return False
                    If Not root.TryGetProperty("sourceDeviceId", source) OrElse source.ValueKind <> JsonValueKind.String Then Return False
                    If Not root.TryGetProperty("size", size) OrElse size.ValueKind <> JsonValueKind.Number OrElse Not size.TryGetInt64(sizeValue) OrElse sizeValue < 0 Then Return False
                    If Not root.TryGetProperty("box", box) OrElse box.ValueKind <> JsonValueKind.Object Then Return False
                    record = New TicketQueueRecord(packetId.GetString(), source.GetString(), sizeValue, box.GetRawText())
                    Return True
                End Using
            Catch ex As JsonException
                Return False
            End Try
        End Function

        Public Overrides Function ToString() As String
            Return NameOf(TicketQueueRecord)
        End Function

    End Class

End Class
#End If
