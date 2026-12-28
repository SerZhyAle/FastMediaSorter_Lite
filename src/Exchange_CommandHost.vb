#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Threading
Imports System.Threading.Tasks

' REMOTE-CONTROL 0.6 (ticket FMSWIN-0373 P4/P5), the viewer's host: the program-side join of the target library in src\Exchange\.
' One ExchangeCommandTarget per exchange entry (up to 16, each with its own device id, grants and files in that entry's own folder), the
' viewer's switch, a catalogue built once and the viewer's runner and question window - everything the program owns is a PORT here, so this
' file knows neither Main_Form nor the registry nor the entry store and the whole join is tested with fakes (ExchangeCommandHostTests).
'
' What it does, and when
'   - Dormant by default. With the switch off (the default) or no entry, Start only subscribes to the switch: no lease, no stream, no target,
'     no timer, no file read or written. Reading creates no key, value or folder.
'   - While the switch is on it holds one lease on the entry's ExchangeEntrySession for every entry (that is what keeps the control stream
'     open, so that a controller's request can arrive and the declaration of `command-v1` can be refreshed), reacts to entries added or
'     removed (a slow poll: nothing announces them) and to an entry whose server, pin or device id changed (its session is replaced).
'   - The switch turned OFF: the leases are released after starting the withdrawal. The targets remain so an in-flight
'     request and its replay use the same queue and ring even if listening is turned back on.
'   - A request arriving while the switch is off (another lease keeps the session open) still reaches a target, which refuses it.
'   - The routing is by entry id at the moment a frame arrives (ExchangeCommandHostHooks): a frame before Start or after Stop is dropped.
'
' Never here: the writer of the switch (only the settings window writes it, ExchangeRegistryCommandSwitch.SetByPerson), a log line with an
' id, a login or an argument, a user-facing string, a window. The question window and the runner are the main window's (Main_Form.RemoteControl).

''' <summary>A hold on one entry's session as the host sees it. The production one is <see cref="ExchangeEntrySessionHold"/>.</summary>
''' <summary>Optional facet of a hold: what the live welcome says about the account. A second interface, so existing holds keep
''' compiling and answer from the stored entry.</summary>
Friend Interface IExchangeCommandAccountHold
    ''' <summary>False while there is no welcomed stream.</summary>
    Function TryGetLiveGuest(ByRef isGuest As Boolean) As Boolean
End Interface

Friend Interface IExchangeCommandHold
    Inherits IDisposable

    ''' <summary>The live stream's channel, or Nothing while there is none.</summary>
    Function LiveChannel() As IExchangeCommandChannel

    ''' <summary>The devices of the account that hold `e2e-v1` and a key (the other devices only: not this one), with their names. Empty
    ''' while the directory has not been read.</summary>
    Function Controllers() As IReadOnlyList(Of ExchangeCommandController)

    ''' <summary>True when what this device declared differs from what its switch and key say (local only).</summary>
    Function IsDeclarationDue() As Boolean

    ''' <summary>Presents the declaration the switch now says; see <see cref="ExchangeEntrySession.RefreshDeclarationAsync"/>.</summary>
    Function RefreshDeclarationAsync(ct As CancellationToken) As Task(Of Boolean)
End Interface

''' <summary>A device of the account that can be a controller: it holds `e2e-v1` and a key this entry trusts. Immutable.</summary>
Friend NotInheritable Class ExchangeCommandController
    Public ReadOnly DeviceId As String
    Public ReadOnly DeviceName As String
    ''' <summary>The key the entry trusts for it (what a grant's <c>KeyId</c> must equal).</summary>
    Public ReadOnly KeyId As String
    ''' <summary>FMSWIN-0387 P1 (WINDOW.md T3): the directory shows the device online now. False when the host does not know.</summary>
    Public ReadOnly IsOnline As Boolean
    ''' <summary>FMSWIN-0387 P1: the directory's `lastSeen` (an RFC 3339 text), "" when it has none; the window shows it only while offline.</summary>
    Public ReadOnly LastSeen As String
    ''' <summary>FMSWIN-0387 P1: the directory record's `product` ("" when the record has none); the window names the program that way.</summary>
    Public ReadOnly Program As String
    ''' <summary>REMOTE-CONTROL 0.22 case W19: True when the directory record declares capability <c>command-v1</c>.</summary>
    Public ReadOnly DeclaresCommand As Boolean

    Public Sub New(deviceId As String, deviceName As String, keyId As String, Optional isOnline As Boolean = False, Optional lastSeen As String = "", Optional program As String = "", Optional declaresCommand As Boolean = True)
        Me.DeviceId = If(deviceId, String.Empty)
        Me.DeviceName = If(deviceName, String.Empty)
        Me.KeyId = If(keyId, String.Empty)
        Me.IsOnline = isOnline
        Me.LastSeen = If(lastSeen, String.Empty)
        Me.Program = If(program, String.Empty)
        Me.DeclaresCommand = declaresCommand
    End Sub

    Public Overrides Function ToString() As String
        Return NameOf(ExchangeCommandController)
    End Function
End Class

''' <summary>One account entry as the settings window lists it.</summary>
Friend NotInheritable Class ExchangeCommandEntryInfo
    Public ReadOnly EntryId As String
    ''' <summary>The server's own name, else its address (<see cref="ExchangeEntry.DisplayName"/>): a label, never an identity.</summary>
    Public ReadOnly DisplayName As String
    Public ReadOnly DeviceId As String
    ''' <summary>The stored entry names a guest account.</summary>
    Public ReadOnly IsGuest As Boolean

    Public Sub New(entryId As String, displayName As String, deviceId As String, Optional isGuest As Boolean = False)
        Me.IsGuest = isGuest
        Me.EntryId = If(entryId, String.Empty)
        Me.DisplayName = If(displayName, String.Empty)
        Me.DeviceId = If(deviceId, String.Empty)
    End Sub

    Public Overrides Function ToString() As String
        Return NameOf(ExchangeCommandEntryInfo)
    End Function
End Class

''' <summary>The files of one entry's remote control, as the host reaches them: the grants, the ring of handled requests,
''' the person's log (with its tail reader) and the first-sign-in onboarding state.</summary>
Friend NotInheritable Class ExchangeCommandEntryStorage
    Public ReadOnly Store As IRemoteControlStore
    Public ReadOnly RingStorage As IRemoteControlRingStorage
    Public ReadOnly PersonLog As IRemoteControlLogSink
    Public ReadOnly TailOf As Func(Of Integer, IReadOnlyList(Of String))
    Public ReadOnly Onboarding As IExternalControlOnboardingStore

    Public Sub New(store As IRemoteControlStore, ringStorage As IRemoteControlRingStorage, personLog As IRemoteControlLogSink, tailOf As Func(Of Integer, IReadOnlyList(Of String)),
                   Optional onboarding As IExternalControlOnboardingStore = Nothing)
        Me.Store = store
        Me.RingStorage = ringStorage
        Me.PersonLog = personLog
        Me.TailOf = tailOf
        Me.Onboarding = onboarding
    End Sub

    ''' <summary>The real storage in one entry's folder (the folder of its token store). Constructing does no I/O.</summary>
    Friend Shared Function ForFolder(folder As String) As ExchangeCommandEntryStorage
        Dim log As New ExchangeCommandLogFile(folder)
        Return New ExchangeCommandEntryStorage(New ExchangeCommandSettingsStore(folder), New ExchangeCommandRingFile(folder), log, AddressOf log.Tail,
                                               New ExternalControlOnboardingFile(folder))
    End Function
End Class

''' <summary>Everything the host takes from its program. Required: Switch, Entries, StorageFor, Hold, Catalogue.</summary>
Friend NotInheritable Class ExchangeCommandHostPorts
    Public Property Switch As IExchangeCommandSwitch
    ''' <summary>The program's local-only target access mode store (REMOTE-CONTROL 0.29 rule 32).</summary>
    Public Property AccessMode As IExchangeAccessModeStore = ExchangeAccessModes.StrictOnly
    ''' <summary>True when an entry holds an active non-guest circle state (dormant read, creates nothing).</summary>
    Public Property HasActiveCircle As Func(Of ExchangeEntry, Boolean) = Nothing
    ''' <summary>True when (entryId, deviceId) is a verified member of an active personal circle.</summary>
    Public Property IsPersonalCircleMember As Func(Of String, String, Boolean) = Nothing
    ''' <summary>The entries of the viewer now (a pure read of the entry store).</summary>
    Public Property Entries As Func(Of IReadOnlyList(Of ExchangeEntry))
    Public Property StorageFor As Func(Of ExchangeEntry, ExchangeCommandEntryStorage)
    ''' <summary>Takes a lease on the entry's session (this is what opens the stream); Nothing when it cannot.</summary>
    Public Property Hold As Func(Of ExchangeEntry, IExchangeCommandHold)
    Public Property Catalogue As IRemoteControlVerbCatalogue
    Public Property Runner As IRemoteControlVerbRunner
    Public Property Prompt As IRemoteControlConsentPrompt
    Public Property Clock As Func(Of DateTimeOffset) = Function() DateTimeOffset.UtcNow
    ''' <summary>A line of words, never an id, a login, an argument or a key.</summary>
    Public Property Log As Action(Of String) = Sub(line) Return
    Public Property ConsentWindow As TimeSpan = TimeSpan.FromSeconds(RemoteControlLimits.ConsentWindowSeconds)

    ''' <summary>How a reaction to the switch leaves the thread that changed it (the handler must not block). Default: the thread pool.</summary>
    Public Property Post As Action(Of Action) = Sub(work)
                                                    Dim t As Task = Task.Run(work)
                                                End Sub

    ''' <summary>Starts the slow check for entries added or removed; the result stops it. Default: a timer of <see cref="Poll"/>.</summary>
    Public Property Ticker As Func(Of Action, IDisposable) = Nothing

    Public Property Poll As TimeSpan = TimeSpan.FromSeconds(15)

    ''' <summary>FMSWIN-0726 (REMOTE-CONTROL 0.15 rule 8): notified when a directory snapshot reveals newly joined
    ''' <c>e2e-v1</c> devices on an entry while listening is on.</summary>
    Public Property OnNewDevices As Action(Of String, IReadOnlyList(Of ExternalControlController)) = Nothing

    ''' <summary>REMOTE-CONTROL 0.26 rule 9: notified when newly joining devices automatically inherit the local <c>new-devices</c> template.</summary>
    Public Property OnInheritedDevices As Action(Of String, IReadOnlyList(Of RemoteControlGrant)) = Nothing

    Public Overrides Function ToString() As String
        Return NameOf(ExchangeCommandHostPorts)
    End Function
End Class

''' <summary>The production hold: a lease on the entry's <see cref="ExchangeEntrySession"/> and what the host reads from its live stream.</summary>
Friend NotInheritable Class ExchangeEntrySessionHold
    Implements IExchangeCommandHold, IExchangeCommandAccountHold

    Private ReadOnly _session As ExchangeEntrySession
    Private _lease As IDisposable

    Public Sub New(session As ExchangeEntrySession)
        If session Is Nothing Then Throw New ArgumentNullException(NameOf(session))
        _session = session
        _lease = session.Lease()
    End Sub

    Public Function LiveChannel() As IExchangeCommandChannel Implements IExchangeCommandHold.LiveChannel
        Dim live As ExchangeControlSession = _session.LiveControlSession()
        If live Is Nothing Then Return Nothing
        Return New ExchangeSessionCommandChannel(live)
    End Function

    Public Function TryGetLiveGuest(ByRef isGuest As Boolean) As Boolean Implements IExchangeCommandAccountHold.TryGetLiveGuest
        Dim live As ExchangeControlSession = _session.LiveControlSession()
        Dim kind As String = ""
        If live Is Nothing OrElse Not live.TryGetAccountKind(kind) Then Return False
        isGuest = String.Equals(kind, "guest", StringComparison.Ordinal)
        Return True
    End Function

    Public Function Controllers() As IReadOnlyList(Of ExchangeCommandController) Implements IExchangeCommandHold.Controllers
        Dim list As New List(Of ExchangeCommandController)()
        Dim live As ExchangeControlSession = _session.LiveControlSession()
        If live Is Nothing OrElse Not live.Model.HasSnapshot Then Return list.AsReadOnly()
        ' FMSWIN-0387 P1: the program of a device is the directory record's `product`; the sealed layer's own view does not carry it.
        Dim records As New Dictionary(Of String, ExchangeDeviceRecord)(StringComparer.Ordinal)
        For Each record As ExchangeDeviceRecord In live.Model.Snapshot().Devices
            records(record.DeviceId) = record
        Next
        For Each device As ExchangeSealedDevice In live.Sealed.Devices()
            If device.IsSelf OrElse device.State <> ExchangeSealState.Ready Then Continue For
            Dim record As ExchangeDeviceRecord = Nothing
            records.TryGetValue(device.DeviceId, record)
            Dim product As String = If(record IsNot Nothing AndAlso record.Product IsNot Nothing, record.Product, String.Empty)
            Dim declaresCommand As Boolean = record IsNot Nothing AndAlso record.HasCapability(ExchangeCommandDeclaration.Capability)
            list.Add(New ExchangeCommandController(device.DeviceId, device.DeviceName, device.Kem, device.IsOnline, device.LastSeen, product, declaresCommand))
        Next
        Return list.AsReadOnly()
    End Function

    Public Function IsDeclarationDue() As Boolean Implements IExchangeCommandHold.IsDeclarationDue
        Return _session.IsCommandDeclarationDue()
    End Function

    Public Function RefreshDeclarationAsync(ct As CancellationToken) As Task(Of Boolean) Implements IExchangeCommandHold.RefreshDeclarationAsync
        Return _session.RefreshDeclarationAsync(ct)
    End Function

    Public Sub Dispose() Implements IDisposable.Dispose
        Dim lease As IDisposable = Interlocked.Exchange(_lease, Nothing)
        If lease IsNot Nothing Then lease.Dispose()
    End Sub

    Public Overrides Function ToString() As String
        Return NameOf(ExchangeEntrySessionHold)
    End Function
End Class

''' <summary>The hooks of one entry's control session: `command-request` goes to the host, the directory of the account goes to the target's
''' reconcile. The host is read at the moment a frame arrives, so a session that opened before the host started (or after it stopped) is
''' routed correctly and a frame with no host is dropped. Never throws into the session's reader.</summary>
Friend NotInheritable Class ExchangeCommandHostHooks
    Implements IExchangeSessionHooks

    Private ReadOnly _host As Func(Of ExchangeCommandHost)
    Private ReadOnly _entryId As String
    Private _subscribed As Integer

    Public Sub New(host As Func(Of ExchangeCommandHost), entryId As String)
        If host Is Nothing Then Throw New ArgumentNullException(NameOf(host))
        _host = host
        _entryId = If(entryId, String.Empty)
    End Sub

    Public Function OnWelcomeAsync(session As ExchangeControlSession, ct As CancellationToken) As Task Implements IExchangeSessionHooks.OnWelcomeAsync
        If session IsNot Nothing AndAlso Interlocked.Exchange(_subscribed, 1) = 0 Then
            AddHandler session.DirectoryChanged, AddressOf OnDirectoryChanged
        End If
        Dim current As ExchangeCommandHost = _host.Invoke()
        If current IsNot Nothing Then current.NoteSessionStarted(_entryId)
        Return Task.CompletedTask
    End Function

    Public Sub OnMessage(session As ExchangeControlSession, message As ExchangeEnvelope) Implements IExchangeSessionHooks.OnMessage
        If session Is Nothing OrElse message Is Nothing OrElse Not message.Is(ExchangeEnvelopeTypes.CommandRequest) Then Return
        Dim current As ExchangeCommandHost = _host.Invoke()
        If current Is Nothing Then Return
        ' queued by the target; the returned task ends when that request has been handled, which nobody here waits for
        Dim handled As Task = current.RouteRequest(_entryId, New ExchangeSessionCommandChannel(session), message)
    End Sub

    Private Sub OnDirectoryChanged(sender As Object, e As EventArgs)
        Dim session As ExchangeControlSession = TryCast(sender, ExchangeControlSession)
        Dim current As ExchangeCommandHost = _host.Invoke()
        If session Is Nothing OrElse current Is Nothing Then Return
        current.RouteDirectoryChanged(_entryId, New ExchangeSessionCommandChannel(session))
    End Sub

    Public Overrides Function ToString() As String
        Return NameOf(ExchangeCommandHostHooks)
    End Function
End Class

''' <summary>The viewer's remote-control host. See the header of the file.</summary>
Friend NotInheritable Class ExchangeCommandHost
    Implements IDisposable

    Private NotInheritable Class Handle
        Public ReadOnly Entry As ExchangeEntry
        Public ReadOnly Identity As String
        Public ReadOnly Storage As ExchangeCommandEntryStorage
        Public ReadOnly Target As ExchangeCommandTarget
        Public Hold As IExchangeCommandHold

        Public Sub New(entry As ExchangeEntry, identity As String, storage As ExchangeCommandEntryStorage, target As ExchangeCommandTarget)
            Me.Entry = entry
            Me.Identity = identity
            Me.Storage = storage
            Me.Target = target
        End Sub
    End Class

    Private NotInheritable Class Pinned
        Implements IDisposable

        Private _owner As ExchangeCommandHost
        Private ReadOnly _entryId As String
        Private ReadOnly _hold As IExchangeCommandHold

        Public Sub New(owner As ExchangeCommandHost, entryId As String, hold As IExchangeCommandHold)
            _owner = owner
            _entryId = entryId
            _hold = hold
        End Sub

        Public Sub Dispose() Implements IDisposable.Dispose
            Dim owner As ExchangeCommandHost = Interlocked.Exchange(_owner, Nothing)
            If owner Is Nothing Then Return
            owner.Unpin(_entryId, _hold)
            _hold.Dispose()
        End Sub
    End Class

    Private ReadOnly _ports As ExchangeCommandHostPorts
    Private ReadOnly _gate As New Object()
    Private ReadOnly _reconcileGate As New Object()
    Private ReadOnly _handles As New Dictionary(Of String, Handle)(StringComparer.Ordinal)
    Private ReadOnly _pinned As New Dictionary(Of String, List(Of IExchangeCommandHold))(StringComparer.Ordinal)
    Private _started As Boolean
    Private _disposed As Boolean
    Private _cts As CancellationTokenSource
    Private _ticker As IDisposable

    Public Sub New(ports As ExchangeCommandHostPorts)
        If ports Is Nothing Then Throw New ArgumentNullException(NameOf(ports))
        If ports.Switch Is Nothing Then Throw New ArgumentException("Switch", NameOf(ports))
        If ports.Entries Is Nothing Then Throw New ArgumentException("Entries", NameOf(ports))
        If ports.StorageFor Is Nothing Then Throw New ArgumentException("StorageFor", NameOf(ports))
        If ports.Hold Is Nothing Then Throw New ArgumentException("Hold", NameOf(ports))
        If ports.Catalogue Is Nothing Then Throw New ArgumentException("Catalogue", NameOf(ports))
        _ports = ports
    End Sub

    ' ---- life ------------------------------------------------------------------------------------------------

    ''' <summary>True between <see cref="Start"/> and <see cref="[Stop]"/>.</summary>
    Public ReadOnly Property IsStarted As Boolean
        Get
            SyncLock _gate
                Return _started
            End SyncLock
        End Get
    End Property

    ''' <summary>The viewer's switch as it stands now.</summary>
    Public ReadOnly Property SwitchIsOn As Boolean
        Get
            Return _ports.Switch.IsOn
        End Get
    End Property

    ''' <summary>The listening state of the answer to <c>status</c> (REMOTE-CONTROL rule 8, 0.29 rule 32): the host runs and either
    ''' the strict switch is on or personal mode is active with at least one linked circle.</summary>
    Public ReadOnly Property IsListening As Boolean
        Get
            Return IsStarted AndAlso EffectiveListeningOn()
        End Get
    End Property

    Private Function CurrentAccessMode() As RemoteControlAccessMode
        Return If(_ports.AccessMode Is Nothing, RemoteControlAccessMode.Strict, _ports.AccessMode.Mode)
    End Function

    Private Function AnyEntryHasCircle() As Boolean
        If _ports.HasActiveCircle Is Nothing Then Return False
        For Each e As ExchangeEntry In ReadEntries()
            If e IsNot Nothing AndAlso _ports.HasActiveCircle.Invoke(e) Then Return True
        Next
        Return False
    End Function

    Friend Function EffectiveListeningOn() As Boolean
        If _ports.Switch.IsOn Then Return True
        Return CurrentAccessMode() = RemoteControlAccessMode.Personal AndAlso AnyEntryHasCircle()
    End Function

    ''' <summary>Starts the host: it follows the switch from now on. Does nothing else while the switch is off. Safe to call twice.</summary>
    Public Sub Start()
        SyncLock _gate
            If _started OrElse _disposed Then Return
            _started = True
            _cts = New CancellationTokenSource()
            AddHandler _ports.Switch.Changed, AddressOf OnSwitchChanged
            If _ports.AccessMode IsNot Nothing Then AddHandler _ports.AccessMode.Changed, AddressOf OnSwitchChanged
        End SyncLock
        _ports.Post.Invoke(AddressOf ReconcileQuietly)
    End Sub

    ''' <summary>Stops the host: releases every lease, disposes every target (an ask on the screen closes), cancels what is running. The
    ''' switch value stays as the person left it.</summary>
    Public Sub [Stop]()
        Dim drop As List(Of Handle)
        Dim ticker As IDisposable
        Dim cts As CancellationTokenSource
        SyncLock _gate
            If Not _started Then Return
            _started = False
            RemoveHandler _ports.Switch.Changed, AddressOf OnSwitchChanged
            If _ports.AccessMode IsNot Nothing Then RemoveHandler _ports.AccessMode.Changed, AddressOf OnSwitchChanged
            drop = New List(Of Handle)(_handles.Values)
            _handles.Clear()
            ticker = _ticker
            _ticker = Nothing
            cts = _cts
            _cts = Nothing
        End SyncLock
        If ticker IsNot Nothing Then ticker.Dispose()
        For Each h As Handle In drop
            ReleaseHandle(h)
        Next
        If cts IsNot Nothing Then
            Try
                cts.Cancel()
            Catch ex As ObjectDisposedException
            End Try
            cts.Dispose()
        End If
    End Sub

    Public Sub Dispose() Implements IDisposable.Dispose
        [Stop]()
        SyncLock _gate
            _disposed = True
        End SyncLock
    End Sub

    ''' <summary>While listening is on, holds a lease and a target for each entry. Turning listening off releases those leases.
    ''' The switch notification and the entry poll call this method.</summary>
    Public Sub Reconcile()
        SyncLock _reconcileGate
            If Not IsStarted Then Return
            If EffectiveListeningOn() Then
                ApplyOn(ReadEntries())
            Else
                ApplyOff()
            End If
        End SyncLock
    End Sub

    Private Sub OnSwitchChanged(sender As Object, e As EventArgs)
        _ports.Post.Invoke(AddressOf ReconcileQuietly)
    End Sub

    Private Sub ReconcileQuietly()
        Try
            Reconcile()
        Catch ex As Exception When Not TypeOf ex Is OutOfMemoryException
            _ports.Log.Invoke("Remote commands: the host could not follow the switch: " & ex.GetType().Name)
        End Try
    End Sub

    Private Function ReadEntries() As IReadOnlyList(Of ExchangeEntry)
        Dim list As IReadOnlyList(Of ExchangeEntry) = _ports.Entries.Invoke()
        If list Is Nothing Then Return Array.Empty(Of ExchangeEntry)()
        Return list
    End Function

    Private Shared Function IdentityOf(entry As ExchangeEntry) As String
        ' what makes the hub replace an entry's session: its address, its pin or its device id
        Return entry.Id & "|" & entry.DeviceId & "|" & entry.Server & "|" & entry.Pin
    End Function

    Private Sub ApplyOff()
        Dim leases As New List(Of IExchangeCommandHold)()
        Dim ticker As IDisposable
        SyncLock _gate
            If Not _started Then Return
            For Each h As Handle In _handles.Values
                If h.Hold Is Nothing Then Continue For
                leases.Add(h.Hold)
                h.Hold = Nothing
            Next
            ticker = _ticker
            _ticker = Nothing
        End SyncLock
        If ticker IsNot Nothing Then ticker.Dispose()
        For Each hold As IExchangeCommandHold In leases
            StartRefresh(hold)
            ReleaseHold(hold)
        Next
    End Sub

    Private Sub ApplyOn(entries As IReadOnlyList(Of ExchangeEntry))
        Dim wanted As New Dictionary(Of String, ExchangeEntry)(StringComparer.Ordinal)
        For Each e As ExchangeEntry In entries
            If e IsNot Nothing Then wanted(e.Id) = e
        Next
        Dim stale As New List(Of Handle)()
        SyncLock _gate
            If Not _started Then Return
            For Each pair As KeyValuePair(Of String, Handle) In New List(Of KeyValuePair(Of String, Handle))(_handles)
                Dim current As ExchangeEntry = Nothing
                If Not wanted.TryGetValue(pair.Key, current) OrElse Not String.Equals(IdentityOf(current), pair.Value.Identity, StringComparison.Ordinal) Then
                    stale.Add(pair.Value)
                    _handles.Remove(pair.Key)
                End If
            Next
            If _ticker Is Nothing Then _ticker = StartTicker()
        End SyncLock
        For Each h As Handle In stale
            ReleaseHandle(h)
        Next
        For Each e As ExchangeEntry In wanted.Values
            Dim h As Handle = Nothing
            SyncLock _gate
                _handles.TryGetValue(e.Id, h)
            End SyncLock
            If h Is Nothing Then
                Dim made As Handle = NewHandle(e)
                Dim lost As Boolean
                SyncLock _gate
                    lost = Not _started OrElse _handles.ContainsKey(e.Id)
                    If Not lost Then _handles(e.Id) = made
                End SyncLock
                If lost Then
                    ReleaseHandle(made)
                    Continue For
                End If
                h = made
            End If
            If h.Hold Is Nothing Then
                Dim hold As IExchangeCommandHold = TakeHold(e)
                Dim retained As Boolean
                SyncLock _gate
                    Dim active As Handle = Nothing
                    retained = _started AndAlso _handles.TryGetValue(e.Id, active) AndAlso active Is h
                    If retained Then h.Hold = hold
                End SyncLock
                If hold Is Nothing Then Continue For
                If retained Then
                    AfterHold(h, hold)
                Else
                    hold.Dispose()
                End If
            End If
        Next
    End Sub

    ''' <summary>A lease was just taken for this entry: a declaration that is owed is asked for, and the grants are brought in step with the
    ''' directory when the stream is already live.</summary>
    Private Sub AfterHold(h As Handle, hold As IExchangeCommandHold)
        If hold.IsDeclarationDue() Then StartRefresh(hold)
        Dim channel As IExchangeCommandChannel = hold.LiveChannel()
        If channel IsNot Nothing Then
            h.Target.OnDirectoryChanged(channel)
            ReconcileOnboarding(h, channel)
        End If
    End Sub

    Private Sub ReconcileOnboarding(h As Handle, channel As IExchangeCommandChannel)
        If h Is Nothing OrElse h.Storage Is Nothing OrElse h.Storage.Onboarding Is Nothing OrElse channel Is Nothing Then Return
        Dim devices As IReadOnlyList(Of RemoteControlDirectoryDevice) = channel.DirectoryDevices()
        If devices Is Nothing Then Return
        Dim ownId As String = channel.OwnDeviceId
        Dim controllers As New List(Of ExternalControlController)()
        For Each d As RemoteControlDirectoryDevice In devices
            If d Is Nothing OrElse Not d.HoldsE2e OrElse String.IsNullOrEmpty(d.DeviceId) OrElse String.IsNullOrEmpty(d.KeyId) Then Continue For
            If String.Equals(d.DeviceId, ownId, StringComparison.Ordinal) Then Continue For
            controllers.Add(New ExternalControlController(d.DeviceId, d.KeyId, d.DeviceName))
        Next
        Dim newlyJoined As IReadOnlyList(Of ExternalControlController) = ExternalControlFirstSignIn.ProcessDirectorySnapshot(
            h.Storage.Onboarding,
            _ports.Switch.IsOn,
            h.Target.Snapshot(),
            AddressOf h.Target.UpdateSettings,
            h.Entry.Id,
            controllers)
        If newlyJoined.Count > 0 Then
            _ports.OnNewDevices?.Invoke(h.Entry.Id, newlyJoined)
        End If
    End Sub

    Private Function TakeHold(entry As ExchangeEntry) As IExchangeCommandHold
        Try
            Return _ports.Hold.Invoke(entry)
        Catch ex As Exception When TypeOf ex Is System.IO.IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is InvalidOperationException
            _ports.Log.Invoke("Remote commands: a session could not be held: " & ex.GetType().Name)
            Return Nothing
        End Try
    End Function

    Private Function NewHandle(entry As ExchangeEntry) As Handle
        Dim storage As ExchangeCommandEntryStorage = _ports.StorageFor.Invoke(entry)
        Return New Handle(entry, IdentityOf(entry), storage, NewTarget(entry, storage))
    End Function

    Private Function NewTarget(entry As ExchangeEntry, storage As ExchangeCommandEntryStorage) As ExchangeCommandTarget
        Dim entryId As String = entry.Id
        Dim memberCheck As Func(Of String, Boolean) = Nothing
        If _ports.IsPersonalCircleMember IsNot Nothing Then
            memberCheck = Function(devId As String) _ports.IsPersonalCircleMember.Invoke(entryId, devId)
        End If
        Dim targetPorts As New ExchangeCommandPorts With {
            .Store = storage.Store, .Ring = New RemoteControlRing(storage.RingStorage), .PersonLog = storage.PersonLog,
            .Catalogue = _ports.Catalogue, .Switch = _ports.Switch, .Runner = _ports.Runner, .Prompt = _ports.Prompt,
            .Clock = _ports.Clock, .Log = _ports.Log, .ConsentWindow = _ports.ConsentWindow,
            .AccessMode = _ports.AccessMode,
            .IsPersonalCircleMember = memberCheck,
            .OnInheritedDevices = Sub(grants) HandleInheritedDevices(entryId, storage, grants)}
        Return New ExchangeCommandTarget(entryId, targetPorts)
    End Function

    Private Sub HandleInheritedDevices(entryId As String, storage As ExchangeCommandEntryStorage, grants As IReadOnlyList(Of RemoteControlGrant))
        If grants Is Nothing OrElse grants.Count = 0 Then Return
        If storage IsNot Nothing AndAlso storage.Onboarding IsNot Nothing Then
            Dim ids As New List(Of String)(grants.Count)
            For Each g As RemoteControlGrant In grants
                If g IsNot Nothing AndAlso Not String.IsNullOrEmpty(g.DeviceId) Then ids.Add(g.DeviceId)
            Next
            ExternalControlFirstSignIn.MarkSeen(storage.Onboarding, ids)
        End If
        _ports.OnInheritedDevices?.Invoke(entryId, grants)
    End Sub

    Private Sub ReleaseHandle(h As Handle)
        Dim hold As IExchangeCommandHold = h.Hold
        h.Hold = Nothing
        ReleaseHold(hold)
        Try
            h.Target.Dispose()
        Catch ex As ObjectDisposedException
        End Try
    End Sub

    Private Shared Sub ReleaseHold(hold As IExchangeCommandHold)
        Try
            If hold IsNot Nothing Then hold.Dispose()
        Catch ex As ObjectDisposedException
        End Try
    End Sub

    Private Function CurrentToken() As CancellationToken
        SyncLock _gate
            If _cts Is Nothing Then Return New CancellationToken(True)
            Return _cts.Token
        End SyncLock
    End Function

    Private Sub StartRefresh(hold As IExchangeCommandHold)
        Dim running As Task = RefreshQuietlyAsync(hold, CurrentToken())
    End Sub

    Private Async Function RefreshQuietlyAsync(hold As IExchangeCommandHold, ct As CancellationToken) As Task
        Try
            Await hold.RefreshDeclarationAsync(ct).ConfigureAwait(False)
        Catch ex As Exception When TypeOf ex Is OperationCanceledException OrElse TypeOf ex Is System.IO.IOException OrElse TypeOf ex Is ObjectDisposedException OrElse TypeOf ex Is ExchangeWireException
            _ports.Log.Invoke("Remote commands: the declaration could not be refreshed now")
        End Try
    End Function

    Private Function StartTicker() As IDisposable
        If _ports.Ticker IsNot Nothing Then Return _ports.Ticker.Invoke(AddressOf ReconcileQuietly)
        Dim period As TimeSpan = If(_ports.Poll > TimeSpan.Zero, _ports.Poll, TimeSpan.FromSeconds(15))
        Return New System.Threading.Timer(Sub(state) ReconcileQuietly(), Nothing, period, period)
    End Function

    ' ---- routing (the hooks call these) ------------------------------------------------------------------------

    ''' <summary>A session of this entry started its stream: a declaration that is owed is asked for (the session asks too; the two are
    ''' paced by the same gate).</summary>
    Friend Sub NoteSessionStarted(entryId As String)
        If Not EffectiveListeningOn() Then Return
        Dim hold As IExchangeCommandHold = Nothing
        SyncLock _gate
            If Not _started Then Return
            Dim h As Handle = Nothing
            If _handles.TryGetValue(If(entryId, String.Empty), h) Then hold = h.Hold
        End SyncLock
        If hold IsNot Nothing AndAlso hold.IsDeclarationDue() Then StartRefresh(hold)
    End Sub

    ''' <summary>A `command-request` of this entry's stream. A frame with no running host is dropped (no answer); with the switch off the
    ''' target answers it with a refusal.</summary>
    Friend Function RouteRequest(entryId As String, channel As IExchangeCommandChannel, message As ExchangeEnvelope) As Task
        Dim target As ExchangeCommandTarget = TargetForRequest(entryId)
        If target Is Nothing Then Return Task.CompletedTask
        Return target.HandleRequestAsync(channel, message, CurrentToken())
    End Function

    ''' <summary>The directory of this entry's account changed: the grants of a controller that left, lost `e2e-v1` or changed its key are
    ''' dropped (rule 9). While the switch is off nothing is touched; the next time it is turned on the live directory is applied.</summary>
    Friend Function RouteDirectoryChanged(entryId As String, channel As IExchangeCommandChannel) As Boolean
        If Not EffectiveListeningOn() Then Return False
        Dim target As ExchangeCommandTarget = TargetForRequest(entryId)
        If target Is Nothing Then Return False
        Dim changed As Boolean = target.OnDirectoryChanged(channel)
        Dim h As Handle = Nothing
        SyncLock _gate
            _handles.TryGetValue(If(entryId, String.Empty), h)
        End SyncLock
        ReconcileOnboarding(h, channel)
        Return changed
    End Function

    Private Function TargetForRequest(entryId As String) As ExchangeCommandTarget
        Dim id As String = If(entryId, String.Empty)
        SyncLock _gate
            If Not _started Then Return Nothing
            Dim existing As Handle = Nothing
            If _handles.TryGetValue(id, existing) Then Return existing.Target
        End SyncLock
        ' a request through a session another lease keeps open, while the switch is off: a target of its own, which refuses
        Dim entry As ExchangeEntry = FindEntry(id)
        If entry Is Nothing Then Return Nothing
        Dim made As Handle = NewHandle(entry)
        Dim lost As Boolean
        Dim result As ExchangeCommandTarget = made.Target
        SyncLock _gate
            Dim existing As Handle = Nothing
            lost = Not _started OrElse _handles.TryGetValue(id, existing)
            If Not lost Then
                _handles(id) = made
            ElseIf existing IsNot Nothing Then
                result = existing.Target
            Else
                result = Nothing
            End If
        End SyncLock
        If lost Then ReleaseHandle(made)
        Return result
    End Function

    Private Function FindEntry(entryId As String) As ExchangeEntry
        For Each e As ExchangeEntry In ReadEntries()
            If e IsNot Nothing AndAlso String.Equals(e.Id, entryId, StringComparison.Ordinal) Then Return e
        Next
        Return Nothing
    End Function

    ' ---- the surface of the settings window --------------------------------------------------------------------

    ''' <summary>The entries the viewer holds an account on, in the order they were added.</summary>
    Public Function Entries() As IReadOnlyList(Of ExchangeCommandEntryInfo)
        Dim list As New List(Of ExchangeCommandEntryInfo)()
        For Each e As ExchangeEntry In ReadEntries()
            If e IsNot Nothing Then list.Add(New ExchangeCommandEntryInfo(e.Id, e.DisplayName, e.DeviceId, e.IsGuest))
        Next
        Return list.AsReadOnly()
    End Function

    ''' <summary>The grants of one entry as stored, with the switch as it stands now; <see cref="RemoteControlSettings.Off"/> for an entry
    ''' that does not exist. A pure read.</summary>
    Public Function Snapshot(entryId As String) As RemoteControlSettings
        Dim target As ExchangeCommandTarget = Nothing
        Dim temporary As Boolean
        If Not TargetForSettings(entryId, target, temporary) Then Return RemoteControlSettings.Off.WithListening(_ports.Switch.IsOn).WithAccessMode(CurrentAccessMode())
        Try
            Return target.Snapshot()
        Finally
            If temporary Then target.Dispose()
        End Try
    End Function

    ''' <summary>Changes the grants of one entry in one step (load, change, save). False when the entry does not exist or the file could not
    ''' be written. The only way a window changes grants and the consent per controller and class.</summary>
    Public Function UpdateSettings(entryId As String, change As Func(Of RemoteControlSettings, RemoteControlSettings)) As Boolean
        If change Is Nothing Then Throw New ArgumentNullException(NameOf(change))
        Dim target As ExchangeCommandTarget = Nothing
        Dim temporary As Boolean
        If Not TargetForSettings(entryId, target, temporary) Then Return False
        Try
            Return target.UpdateSettings(change)
        Finally
            If temporary Then target.Dispose()
        End Try
    End Function

    Private Function TargetForSettings(entryId As String, ByRef target As ExchangeCommandTarget, ByRef temporary As Boolean) As Boolean
        Dim id As String = If(entryId, String.Empty)
        SyncLock _gate
            Dim existing As Handle = Nothing
            If _handles.TryGetValue(id, existing) Then
                target = existing.Target
                temporary = False
                Return True
            End If
        End SyncLock
        Dim entry As ExchangeEntry = FindEntry(id)
        If entry Is Nothing Then Return False
        target = NewTarget(entry, _ports.StorageFor.Invoke(entry))
        temporary = True
        Return True
    End Function

    ''' <summary>The devices of the entry's account that hold `e2e-v1` and a key, with their names: the controllers a grant can name. Read
    ''' from the live stream, so it is empty while the entry has no stream and the directory has not been read; with the switch on the host
    ''' holds the stream, otherwise a window takes <see cref="HoldSession"/> first.</summary>
    Public Function Controllers(entryId As String) As IReadOnlyList(Of ExchangeCommandController)
        Dim hold As IExchangeCommandHold = HoldOf(entryId)
        If hold Is Nothing Then Return Array.Empty(Of ExchangeCommandController)()
        Return hold.Controllers()
    End Function

    ''' <summary>FMSWIN-0387 P2: True while the entry has a live control stream (the host or a window holds its session and the stream is
    ''' up), for the state line of the External control window. A pure read: it opens nothing.</summary>
    Public Function HasLiveStream(entryId As String) As Boolean
        Dim hold As IExchangeCommandHold = HoldOf(entryId)
        Return hold IsNot Nothing AndAlso hold.LiveChannel() IsNot Nothing
    End Function

    ''' <summary>True when the entry's account is a guest one: the live welcome when there is one, else the stored entry.</summary>
    Public Function IsGuestAccount(entryId As String) As Boolean
        Dim facet As IExchangeCommandAccountHold = TryCast(HoldOf(entryId), IExchangeCommandAccountHold)
        Dim live As Boolean
        If facet IsNot Nothing AndAlso facet.TryGetLiveGuest(live) Then Return live
        Dim entry As ExchangeEntry = FindEntry(entryId)
        Return entry IsNot Nothing AndAlso entry.IsGuest
    End Function

    ''' <summary>The hold the host or a settings window keeps on the entry's session, or Nothing.</summary>
    Private Function HoldOf(entryId As String) As IExchangeCommandHold
        Dim id As String = If(entryId, String.Empty)
        Dim hold As IExchangeCommandHold = Nothing
        SyncLock _gate
            Dim existing As Handle = Nothing
            If _handles.TryGetValue(id, existing) Then hold = existing.Hold
            Dim extra As List(Of IExchangeCommandHold) = Nothing
            If hold Is Nothing AndAlso _pinned.TryGetValue(id, extra) AndAlso extra.Count > 0 Then hold = extra(0)
        End SyncLock
        Return hold
    End Function

    ''' <summary>A lease of the settings window on one entry's session while the window is open, so that <see cref="Controllers"/> has a
    ''' stream to read even with the switch off. The caller disposes it when the window closes; it never outlives <see cref="Stop"/>'s caller.</summary>
    Public Function HoldSession(entryId As String) As IDisposable
        Dim id As String = If(entryId, String.Empty)
        Dim entry As ExchangeEntry = FindEntry(id)
        If entry Is Nothing Then Return New EmptyHold()
        Dim hold As IExchangeCommandHold = TakeHold(entry)
        If hold Is Nothing Then Return New EmptyHold()
        SyncLock _gate
            Dim list As List(Of IExchangeCommandHold) = Nothing
            If Not _pinned.TryGetValue(id, list) Then
                list = New List(Of IExchangeCommandHold)()
                _pinned(id) = list
            End If
            list.Add(hold)
        End SyncLock
        Return New Pinned(Me, id, hold)
    End Function

    Private Sub Unpin(entryId As String, hold As IExchangeCommandHold)
        SyncLock _gate
            Dim list As List(Of IExchangeCommandHold) = Nothing
            If _pinned.TryGetValue(entryId, list) Then
                list.Remove(hold)
                If list.Count = 0 Then _pinned.Remove(entryId)
            End If
        End SyncLock
    End Sub

    Private NotInheritable Class EmptyHold
        Implements IDisposable

        Public Sub Dispose() Implements IDisposable.Dispose
        End Sub
    End Class

    ''' <summary>The last <paramref name="count"/> lines of the person's log across the entries, oldest first (every line starts with its UTC
    ''' time). Nothing is created; a missing file contributes nothing.</summary>
    Public Function LastLines(count As Integer) As IReadOnlyList(Of String)
        Dim all As New List(Of String)()
        If count <= 0 Then Return all.AsReadOnly()
        For Each e As ExchangeEntry In ReadEntries()
            If e Is Nothing Then Continue For
            Dim storage As ExchangeCommandEntryStorage = _ports.StorageFor.Invoke(e)
            If storage Is Nothing OrElse storage.TailOf Is Nothing Then Continue For
            all.AddRange(storage.TailOf.Invoke(count))
        Next
        all.Sort(StringComparer.Ordinal)
        Dim skip As Integer = Math.Max(0, all.Count - count)
        Return all.GetRange(skip, all.Count - skip).AsReadOnly()
    End Function

    ''' <summary>The number of entries the host holds a lease for right now (a test and diagnostics read it).</summary>
    Friend Function HeldCount() As Integer
        SyncLock _gate
            Dim n As Integer = 0
            For Each h As Handle In _handles.Values
                If h.Hold IsNot Nothing Then n += 1
            Next
            Return n
        End SyncLock
    End Function

    ''' <summary>The hooks for the session of one entry, bound to this host.</summary>
    Friend Function HooksFor(entry As ExchangeEntry) As IExchangeSessionHooks
        Return New ExchangeCommandHostHooks(Function() Me, If(entry Is Nothing, String.Empty, entry.Id))
    End Function

    Public Overrides Function ToString() As String
        Return NameOf(ExchangeCommandHost)
    End Function
End Class
#End If
