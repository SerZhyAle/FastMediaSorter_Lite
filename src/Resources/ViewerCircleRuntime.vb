#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Text
Imports System.Threading
Imports System.Threading.Tasks

' FMSWIN-1318 (DEVICE-EXCHANGE 1.43 P6; REMOTE-CONTROL 0.29 rules 32, 35; WINDOW.md 0.29 sections 3 and 4a):
' Modern viewer circle runtime:
'   - Dormant until ExchangeFeatures.IsEnabled() and an account/sibling pipe exists.
'   - Automatic same-PC sibling join over same-user Windows named pipe (`method: "local"`), with Undo.
'   - Auto-attaches offered folders of verified linked circle members when in `personal` mode.
'   - Coordinates FMSLINK1: invites, joins, 6-digit SAS, one-act member removal + secret rotation, and join notices.
'   - Whole-file "#If Not NETFRAMEWORK": net48 x86 fallback untouched.
'   - Never logs tokens, passwords, pairing codes, `access`, raw deviceIds, or fingerprints.

Friend NotInheritable Class ViewerLinkInviteSession
    Implements IDisposable

    Friend ReadOnly EntryId As String
    Friend ReadOnly LinkId As String
    Friend ReadOnly LinkText As String
    Friend ReadOnly ExpiresAtUnix As Long
    Friend ReadOnly Inviter As ExchangeCircleLinkInviter
    Friend ReadOnly LinkValue As ExchangeLinkStringValue
    Private ReadOnly _lease As IDisposable
    Private ReadOnly _ownDeviceId As String
    Private ReadOnly _expectedCircleId As String
    Private ReadOnly _session As ExchangeControlSession
    Private ReadOnly _baselineDeviceIds As ISet(Of String)
    Private ReadOnly _usageTcs As New TaskCompletionSource(Of LinkInviteUsageOutcome)(TaskCreationOptions.RunContinuationsAsynchronously)
    Private _hadJoinRequest As Integer
    Private _disposed As Integer

    Friend Sub New(entryId As String,
                   lease As IDisposable,
                   inviter As ExchangeCircleLinkInviter,
                   linkValue As ExchangeLinkStringValue,
                   linkText As String,
                   Optional ownDeviceId As String = "",
                   Optional expectedCircleId As String = "",
                   Optional session As ExchangeControlSession = Nothing,
                   Optional baselineDeviceIds As ISet(Of String) = Nothing)
        Me.EntryId = If(entryId, String.Empty)
        _lease = lease
        Me.Inviter = inviter
        Me.LinkValue = linkValue
        Me.LinkId = If(linkValue?.LinkId, String.Empty)
        Me.LinkText = If(linkText, String.Empty)
        Me.ExpiresAtUnix = If(linkValue Is Nothing, 0L, linkValue.ExpiresAtUnix)
        _ownDeviceId = If(ownDeviceId, String.Empty)
        _expectedCircleId = If(expectedCircleId, String.Empty)
        _session = session
        _baselineDeviceIds = If(baselineDeviceIds, New HashSet(Of String)(StringComparer.Ordinal))
    End Sub

    Friend ReadOnly Property ExpiresUtc As DateTime?
        Get
            If ExpiresAtUnix <= 0L Then Return Nothing
            Return DateTimeOffset.FromUnixTimeSeconds(ExpiresAtUnix).UtcDateTime
        End Get
    End Property

    Friend ReadOnly Property IsDisposed As Boolean
        Get
            Return Volatile.Read(_disposed) <> 0
        End Get
    End Property

    Friend ReadOnly Property IsUsageCompleted As Boolean
        Get
            Return _usageTcs.Task.IsCompleted
        End Get
    End Property

    Friend Sub MarkJoinRequestSeen()
        Interlocked.Exchange(_hadJoinRequest, 1)
    End Sub

    Friend Sub ReportUsageOutcome(outcome As LinkInviteUsageOutcome)
        If outcome Is Nothing OrElse outcome.Kind = LinkInviteUsageKind.Pending Then Return
        _usageTcs.TrySetResult(outcome)
    End Sub

    Friend Function WaitForUsageAsync(ct As CancellationToken) As Task(Of LinkInviteUsageOutcome)
        Return LinkScreenDialogs.WaitForInviteUsageAsync(
            _usageTcs.Task,
            Function() Volatile.Read(_hadJoinRequest) <> 0,
            _session,
            _ownDeviceId,
            _expectedCircleId,
            _baselineDeviceIds,
            ct)
    End Function

    Friend Function WriteToFile(path As String) As Boolean
        If Volatile.Read(_disposed) <> 0 Then Return False
        Dim refusal As ExchangeLinkStringResult = Nothing
        Return ExchangeLinkString.TryWriteFile(path, LinkValue, refusal)
    End Function

    Public Sub Dispose() Implements IDisposable.Dispose
        If Interlocked.Exchange(_disposed, 1) <> 0 Then Return
        Try : LinkValue?.Dispose() : Catch : End Try
        Try : Inviter?.Dispose() : Catch : End Try
        Try : _lease?.Dispose() : Catch : End Try
    End Sub

    Public Overrides Function ToString() As String
        Return "ViewerLinkInviteSession"
    End Function

End Class

''' <summary>One computer as "Open files" sees it; holds the session lease while the dialog is up.</summary>
Friend NotInheritable Class ViewerPeerContext
    Implements IDisposable

    Private ReadOnly _records As Dictionary(Of String, ExchangeResourceRecord)
    Private ReadOnly _lease As IDisposable

    Friend Sub New(deviceName As String, entryId As String, decision As ViewerPeerFolderDecision,
                   records As Dictionary(Of String, ExchangeResourceRecord), sync As ExchangeSync,
                   signInCuresMissingAccess As Boolean, lease As IDisposable,
                   Optional deviceId As String = "")
        Me.DeviceName = deviceName
        Me.EntryId = entryId
        Me.Decision = decision
        _records = records
        Me.Sync = sync
        Me.SignInCuresMissingAccess = signInCuresMissingAccess
        Me.DeviceId = If(deviceId, String.Empty)
        _lease = lease
    End Sub

    Friend ReadOnly Property DeviceName As String
    Friend ReadOnly Property EntryId As String
    Friend ReadOnly Property DeviceId As String
    Friend ReadOnly Property Decision As ViewerPeerFolderDecision
    Friend ReadOnly Property Sync As ExchangeSync
    Friend ReadOnly Property SignInCuresMissingAccess As Boolean

    Friend Function RecordOf(resourceId As String) As ExchangeResourceRecord
        Dim record As ExchangeResourceRecord = Nothing
        _records.TryGetValue(resourceId, record)
        Return record
    End Function

    Public Sub Dispose() Implements IDisposable.Dispose
        _lease?.Dispose()
    End Sub

End Class

Friend NotInheritable Class ViewerCircleRuntime

    Private Shared ReadOnly Gate As New Object()
    Private Shared _current As ViewerCircleRuntime

    Private ReadOnly _circleGate As New Object()
    Private ReadOnly _rotations As New Dictionary(Of String, ExchangeCircleRotationProcessor)(StringComparer.Ordinal)
    Private ReadOnly _repairPacers As New Dictionary(Of String, ExchangeCircleLocalRepairPacer)(StringComparer.Ordinal)
    Private ReadOnly _linkInvites As New Dictionary(Of String, ViewerLinkInviteSession)(StringComparer.Ordinal)
    Private ReadOnly _linkJoinWaiters As New Dictionary(Of String, TaskCompletionSource(Of ExchangeCircleQueuedBox))(StringComparer.Ordinal)
    Private ReadOnly _noticeCoalescer As New ViewerJoinNoticeCoalescer()
    Private _undoneInRun As Boolean
    Private _autoJoinInFlight As Integer
    Private _viewerHandoverServer As ExchangeCircleLocalHandoverServer
    Private _viewerHandoverEntryId As String = String.Empty
    Private _viewerHandoverScopeBytes As Byte()
    Private _viewerHandoverJoinCount As Integer

    Friend Property LocalHandoverPipeName As String = Nothing
    Friend Property LocalHandoverPipeNames As IReadOnlyList(Of String) = Nothing
    Friend Property ViewerLocalHandoverPipeName As String = Nothing
    Friend Property AccountStoreForMismatch As ExchangeAccountStore = Nothing
    Friend Property EntryStoreForMismatch As ExchangeEntryStore = Nothing
    Friend Property NotifyShareManagerAsyncHook As Func(Of CancellationToken, Task(Of Boolean)) = Nothing
    Friend Property SwitchShareManagerAsyncHook As Func(Of CancellationToken, Task(Of Boolean)) = Nothing
    Friend Property SwitchPollTimeoutMs As Integer = 25000
    Friend Property SwitchPollIntervalMs As Integer = 200

    Friend ReadOnly Property IsViewerLocalHandoverRunning As Boolean
        Get
            SyncLock _circleGate
                Return _viewerHandoverServer IsNot Nothing
            End SyncLock
        End Get
    End Property

    Friend Function EffectiveViewerLocalHandoverPipeName() As String
        Return If(String.IsNullOrEmpty(ViewerLocalHandoverPipeName),
                  ExchangeCircleLocalPipe.ViewerPipeName(),
                  ViewerLocalHandoverPipeName)
    End Function

    Private Function ResolveHandoverCandidatePipes() As String()
        Dim configured As IEnumerable(Of String)
        If LocalHandoverPipeNames IsNot Nothing AndAlso LocalHandoverPipeNames.Count > 0 Then
            configured = LocalHandoverPipeNames
        ElseIf Not String.IsNullOrWhiteSpace(LocalHandoverPipeName) Then
            configured = New String() {LocalHandoverPipeName}
        Else
            configured = ExchangeCircleLocalPipe.DefaultHandoverPipeNames()
        End If
        Dim normalized As String() = ExchangeCircleLocalPipe.NormalizePipeNames(configured, fallbackToDefaults:=False)
        Dim hostedPipe As String = ""
        SyncLock _circleGate
            If _viewerHandoverServer IsNot Nothing Then hostedPipe = _viewerHandoverServer.PipeName
        End SyncLock
        If String.IsNullOrEmpty(hostedPipe) Then Return normalized
        Dim filtered As New List(Of String)(normalized.Length)
        For Each p As String In normalized
            If Not String.Equals(p, hostedPipe, StringComparison.OrdinalIgnoreCase) Then
                filtered.Add(p)
            End If
        Next
        Return filtered.ToArray()
    End Function

    ''' <summary>Dormant read-only mismatch report between Share Manager and viewer active circle entries.</summary>
    Friend Function DetectShareManagerMismatch() As ExchangeAccountMismatchReport
        If Not ExchangeFeatures.IsEnabled() Then Return ExchangeAccountMismatchReport.NoMismatch
        Dim accounts As ExchangeAccountStore = If(AccountStoreForMismatch, ExchangeAccountStore.CreateDefault())
        Dim entries As ExchangeEntryStore = If(EntryStoreForMismatch, ExchangeEntryStore.CreateDefault())
        Return ExchangeAccountMismatch.Detect(accounts, entries)
    End Function

    Friend Function IsEntryBehind(entry As ExchangeEntry, session As ExchangeControlSession) As Boolean
        If entry Is Nothing OrElse entry.IsGuest OrElse session Is Nothing OrElse Not session.OffersCircle() OrElse Not session.Model.HasSnapshot Then
            Return False
        End If
        Dim entries As ExchangeEntryStore = If(EntryStoreForMismatch, ExchangeEntryStore.CreateDefault())
        Dim circleStore As IExchangeCircleStore = entries.CircleStoreFor(entry.Id)
        If circleStore Is Nothing OrElse Not circleStore.Exists() Then Return False
        Dim localState As ExchangeCircleState = Nothing
        If Not circleStore.TryLoad(localState) OrElse localState Is Nothing Then Return False
        Using localState
            Dim checkScope As Byte() = Nothing
            If Not session.TryBuildCurrentCircleScope(checkScope) Then Return False
            Return ExchangeCircleLocalRepair.CheckFallenOut(
                localState, checkScope, session.Model.Snapshot(), entry.DeviceId, entries.TrustStoreFor(entry.Id)).IsFallenOut
        End Using
    End Function

    Private Sub DropUnusedLinkInvitesForEntry(entryId As String)
        Dim toDispose As New List(Of ViewerLinkInviteSession)()
        SyncLock _circleGate
            For Each kv As KeyValuePair(Of String, ViewerLinkInviteSession) In _linkInvites.ToList()
                If String.IsNullOrEmpty(entryId) OrElse String.Equals(kv.Value.EntryId, entryId, StringComparison.Ordinal) Then
                    _linkInvites.Remove(kv.Key)
                    toDispose.Add(kv.Value)
                End If
            Next
        End SyncLock
        For Each inv As ViewerLinkInviteSession In toDispose
            inv.Dispose()
        Next
    End Sub

    Friend Sub EnforceBehindGuardsForEntry(entryId As String)
        Dim matchesHosted As Boolean = False
        SyncLock _circleGate
            matchesHosted = String.IsNullOrEmpty(entryId) OrElse String.Equals(_viewerHandoverEntryId, entryId, StringComparison.Ordinal)
        End SyncLock
        If matchesHosted Then StopViewerLocalHandoverServer()
        DropUnusedLinkInvitesForEntry(entryId)
    End Sub

    Friend Sub EnsureViewerLocalHandoverServerStarted(entry As ExchangeEntry, session As ExchangeControlSession)
        If Not ExchangeFeatures.IsEnabled() OrElse MultiWindowPolicy.IsSecondaryInstance() Then Return
        If entry Is Nothing OrElse entry.IsGuest OrElse session Is Nothing OrElse Not session.OffersCircle() Then Return
        Dim entries As ExchangeEntryStore = If(EntryStoreForMismatch, ExchangeEntryStore.CreateDefault())
        Dim circleStore As IExchangeCircleStore = entries.CircleStoreFor(entry.Id)
        If circleStore Is Nothing OrElse Not circleStore.Exists() Then Return
        If IsEntryBehind(entry, session) Then
            EnforceBehindGuardsForEntry(entry.Id)
            Return
        End If
        Dim scopeBytes As Byte() = Nothing
        If Not session.TryBuildCurrentCircleScope(scopeBytes) Then Return
        Dim needRestart As Boolean = False
        SyncLock _circleGate
            _viewerHandoverScopeBytes = CType(scopeBytes.Clone(), Byte())
            If _viewerHandoverServer IsNot Nothing Then
                If String.Equals(_viewerHandoverEntryId, entry.Id, StringComparison.Ordinal) Then Return
                needRestart = True
            End If
        End SyncLock
        If needRestart Then StopViewerLocalHandoverServer()

        Dim capturedEntryId As String = entry.Id
        Dim capturedDeviceId As String = entry.DeviceId
        Dim capturedEntries As ExchangeEntryStore = entries
        Dim pipeName As String = EffectiveViewerLocalHandoverPipeName()
        SyncLock _circleGate
            If _viewerHandoverServer IsNot Nothing AndAlso String.Equals(_viewerHandoverEntryId, capturedEntryId, StringComparison.Ordinal) Then Return
            Try
                Dim server As New ExchangeCircleLocalHandoverServer(
                    capturedDeviceId,
                    Function() capturedEntries.DeviceKeysFor(capturedEntryId).TryLoad(capturedDeviceId),
                    capturedEntries.CircleStoreFor(capturedEntryId),
                    capturedEntries.TrustStoreFor(capturedEntryId),
                    Function()
                        Dim liveNow As ExchangeControlSession = ExchangeViewerHub.Current()?.TryGetSession(capturedEntryId)?.LiveControlSession()
                        Dim s As Byte() = Nothing
                        If liveNow IsNot Nothing AndAlso liveNow.TryBuildCurrentCircleScope(s) Then Return s
                        SyncLock _circleGate
                            Return _viewerHandoverScopeBytes
                        End SyncLock
                    End Function,
                    pipeName:=pipeName,
                    prepareEnrollAsync:=Async Function(token)
                                            Dim latestEntry As ExchangeEntry = capturedEntries.Find(capturedEntryId)
                                            If latestEntry Is Nothing OrElse latestEntry.IsGuest Then Return Nothing
                                            Dim entrySession As ExchangeEntrySession = ExchangeViewerHub.Current()?.TryGetSession(capturedEntryId)
                                            Dim liveNow As ExchangeControlSession = If(entrySession Is Nothing, Nothing, entrySession.LiveControlSession())
                                            Dim tempLease As IDisposable = Nothing
                                            Try
                                                If liveNow Is Nothing OrElse liveNow.State <> ExchangeAgentState.Online Then
                                                    entrySession = ExchangeViewerHub.Instance().SessionFor(latestEntry)
                                                    If entrySession Is Nothing Then Return Nothing
                                                    tempLease = entrySession.Lease()
                                                    liveNow = Await WaitForCircleSessionAsync(entrySession, 10000, token).ConfigureAwait(False)
                                                    If liveNow Is Nothing OrElse liveNow.State <> ExchangeAgentState.Online Then Return Nothing
                                                End If
                                                Dim pairing As ExchangePairingResult = Await liveNow.RequestPairingCodeAsync(token).ConfigureAwait(False)
                                                If Not pairing.Succeeded Then Return Nothing
                                                Dim ep As String = If(String.IsNullOrWhiteSpace(liveNow.PublicEndpoint),
                                                                      latestEntry.Server,
                                                                      liveNow.PublicEndpoint)
                                                Return New ExchangeCircleLocalEnrollInfo(ep, latestEntry.Pin, latestEntry.Login, pairing.Code)
                                            Finally
                                                tempLease?.Dispose()
                                            End Try
                                        End Function,
                    log:=Sub(line) AppFileLogger.WriteLine(line),
                    onSiblingJoined:=Sub(sibId)
                                         RotationFor(capturedEntryId).TrustMember(sibId, capturedEntries.CircleStoreFor(capturedEntryId))
                                         Interlocked.Increment(_viewerHandoverJoinCount)
                                         RaiseChanged()
                                     End Sub,
                    onSiblingRepaired:=Sub(sibId)
                                           RotationFor(capturedEntryId).TrustMember(sibId, capturedEntries.CircleStoreFor(capturedEntryId))
                                           Interlocked.Increment(_viewerHandoverJoinCount)
                                           RaiseChanged()
                                       End Sub,
                    isBehind:=Function()
                                  Dim latestEntry As ExchangeEntry = If(capturedEntries.Find(capturedEntryId), entry)
                                  Dim liveNow As ExchangeControlSession = If(ExchangeViewerHub.Current()?.TryGetSession(capturedEntryId)?.LiveControlSession(), session)
                                  Return IsEntryBehind(latestEntry, liveNow)
                              End Function)
                server.Start()
                _viewerHandoverServer = server
                _viewerHandoverEntryId = capturedEntryId
            Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is InvalidOperationException
                AppFileLogger.WriteLine("Viewer circle: local handover pipe not started: " & ex.GetType().Name)
            End Try
        End SyncLock
    End Sub

    Friend Sub StopViewerLocalHandoverServer()
        Dim srv As ExchangeCircleLocalHandoverServer
        SyncLock _circleGate
            srv = _viewerHandoverServer
            _viewerHandoverServer = Nothing
            _viewerHandoverEntryId = String.Empty
            _viewerHandoverScopeBytes = Nothing
        End SyncLock
        If srv IsNot Nothing Then
            Try : srv.Dispose() : Catch : End Try
        End If
    End Sub

    Private Sub ResetKnownMembers(entryId As String, Optional entries As ExchangeEntryStore = Nothing)
        If String.IsNullOrEmpty(entryId) Then Return
        _noticeCoalescer.Reset(entryId)
        If ExchangeEntryStore.IsValidEntryId(entryId) Then
            Try
                Dim store As ExchangeEntryStore = If(entries, ExchangeEntryStore.CreateDefault())
                store.KnownMembersFor(entryId).Clear()
            Catch
            End Try
        End If
    End Sub

    Private Sub ForgetKnownMember(entryId As String, deviceId As String, Optional entries As ExchangeEntryStore = Nothing)
        If String.IsNullOrEmpty(entryId) OrElse String.IsNullOrEmpty(deviceId) Then Return
        _noticeCoalescer.Forget(entryId, deviceId)
        If ExchangeEntryStore.IsValidEntryId(entryId) Then
            Try
                Dim store As ExchangeEntryStore = If(entries, ExchangeEntryStore.CreateDefault())
                store.KnownMembersFor(entryId).Forget(deviceId)
            Catch
            End Try
        End If
    End Sub

    Private Sub ObserveDirectoryJoinNotice(entry As ExchangeEntry,
                                           snapshot As ExchangeDirectorySnapshot,
                                           state As ExchangeCircleState,
                                           scopeBytes As Byte(),
                                           trust As IExchangeSealedTrustStore,
                                           offersCircle As Boolean,
                                           entries As ExchangeEntryStore,
                                           Optional priorTrusted As IReadOnlyList(Of String) = Nothing)
        If entry Is Nothing OrElse snapshot Is Nothing OrElse state Is Nothing OrElse entries Is Nothing Then Return
        Dim sameCircleIds As IReadOnlyList(Of String) = ExchangeCircleKnownMembers.CollectSameCircleIds(snapshot, entry.DeviceId, state)
        Dim knownStore As IExchangeCircleKnownMembersStore = entries.KnownMembersFor(entry.Id)
        Dim fallen As Boolean = ExchangeCircleLocalRepair.CheckFallenOut(state, scopeBytes, snapshot, entry.DeviceId, trust).IsFallenOut
        If fallen Then
            If Not knownStore.HasMemory(state.CircleId) Then
                _noticeCoalescer.Observe(entry.Id, Array.Empty(Of ViewerMyDeviceItem)(), priorTrusted, state.CircleId,
                                         knownStore, sameCircleIds, state.RemovedDeviceIds)
            End If
            Return
        End If
        Dim snapModel As ViewerMyDevicesSnapshot = ViewerCircleModel.ClassifySnapshot(
            entry.Id, snapshot, entry.DeviceId, state, scopeBytes, trust, offersCircle, ExchangeAccessModes.Viewer.Mode)
        Dim ownComputerName As String = If(Not String.IsNullOrWhiteSpace(snapModel.OwnDeviceName),
                                           snapModel.OwnDeviceName,
                                           If(Not String.IsNullOrWhiteSpace(entry.DeviceName), entry.DeviceName, Environment.MachineName))
        Dim joinNotice As ViewerJoinNotice = _noticeCoalescer.Observe(
            entry.Id, snapModel.LinkedMembers, priorTrusted, state.CircleId,
            knownStore, sameCircleIds, state.RemovedDeviceIds,
            ownComputerName:=ownComputerName)
        If joinNotice IsNot Nothing Then RaiseNotice(joinNotice)
    End Sub

    Friend Sub OnEntryRemoved(entryId As String)
        If Not String.IsNullOrEmpty(entryId) Then
            ResetKnownMembers(entryId)
            RepairPacerFor(entryId).Reset()
            ResetRotationFor(entryId)
        End If
        Dim matchesHosted As Boolean = False
        SyncLock _circleGate
            matchesHosted = String.Equals(_viewerHandoverEntryId, If(entryId, String.Empty), StringComparison.Ordinal)
        End SyncLock
        If matchesHosted OrElse Not HasAnyActiveCircle() Then
            StopViewerLocalHandoverServer()
        End If
        DropUnusedLinkInvitesForEntry(entryId)
        RaiseChanged()
    End Sub

    Friend Sub Shutdown()
        StopViewerLocalHandoverServer()
        DropUnusedLinkInvitesForEntry(String.Empty)
    End Sub

    Private Sub NotifyShareManagerAfterCircleJoin(entry As ExchangeEntry, live As ExchangeControlSession)
        EnsureViewerLocalHandoverServerStarted(entry, live)
        Dim hook As Func(Of CancellationToken, Task(Of Boolean)) = If(NotifyShareManagerAsyncHook, AddressOf Main_Form.NotifyShareManagerCircleAsync)
        Dim unused As Task = Task.Run(Async Function() As Task
                                          Try
                                              Await hook.Invoke(CancellationToken.None).ConfigureAwait(False)
                                          Catch ex As Exception
                                              AppFileLogger.WriteLine("Viewer circle: manager notify skipped - " & ex.GetType().Name)
                                          End Try
                                      End Function)
    End Sub

    ''' <summary>Explicitly triggered only by the user's "Use my devices here too" action: ensures viewer's handover
    ''' server is live, asks Share Manager to switch, and polls boundedly for mismatch resolution.</summary>
    Friend Async Function SwitchShareManagerToMyDevicesAsync(ct As CancellationToken) As Task(Of Boolean)
        If Not ExchangeFeatures.IsEnabled() Then Return False
        Dim mismatch As ExchangeAccountMismatchReport = DetectShareManagerMismatch()
        If mismatch.Kind = ExchangeAccountMismatchKind.None Then Return True

        Dim entries As ExchangeEntryStore = If(EntryStoreForMismatch, ExchangeEntryStore.CreateDefault())
        Dim entry As ExchangeEntry = Nothing
        If Not String.IsNullOrEmpty(mismatch.ViewerEntryId) Then
            entry = entries.Find(mismatch.ViewerEntryId)
        End If
        If entry Is Nothing OrElse entry.IsGuest Then
            entry = entries.Load().FirstOrDefault(
                Function(e) e IsNot Nothing AndAlso Not e.IsGuest AndAlso
                            entries.CircleStoreFor(e.Id) IsNot Nothing AndAlso
                            entries.CircleStoreFor(e.Id).Exists())
        End If
        If entry Is Nothing Then Return False

        Dim session As ExchangeEntrySession = ExchangeViewerHub.Instance().SessionFor(entry)
        If session Is Nothing Then Return False
        Using lease As IDisposable = session.Lease()
            Dim live As ExchangeControlSession = Await WaitForCircleSessionAsync(session, 10000, ct).ConfigureAwait(False)
            If live Is Nothing OrElse Not live.OffersCircle() Then Return False
            EnsureViewerLocalHandoverServerStarted(entry, live)
            If Not IsViewerLocalHandoverRunning Then Return False

            Dim joinCountBefore As Integer = Volatile.Read(_viewerHandoverJoinCount)
            Dim requireHandoverJoin As Boolean = (SwitchShareManagerAsyncHook Is Nothing)
            Dim isComplete As Func(Of Boolean) =
                Function() As Boolean
                    If DetectShareManagerMismatch().Kind <> ExchangeAccountMismatchKind.None Then Return False
                    Return (Not requireHandoverJoin) OrElse Volatile.Read(_viewerHandoverJoinCount) > joinCountBefore
                End Function

            Dim trigger As Func(Of CancellationToken, Task(Of Boolean)) = If(SwitchShareManagerAsyncHook, AddressOf Main_Form.SwitchShareManagerCircleAsync)
            Dim dispatched As Boolean = Await trigger.Invoke(ct).ConfigureAwait(False)
            If Not dispatched Then Return False

            Dim pollInterval As Integer = Math.Max(20, SwitchPollIntervalMs)
            Dim deadline As Long = Environment.TickCount64 + Math.Max(500, SwitchPollTimeoutMs)
            While Environment.TickCount64 < deadline AndAlso Not ct.IsCancellationRequested
                If isComplete.Invoke() Then
                    RaiseChanged()
                    Return True
                End If
                Await Task.Delay(pollInterval, ct).ConfigureAwait(False)
            End While
            If isComplete.Invoke() Then
                RaiseChanged()
                Return True
            End If
            Return False
        End Using
    End Function

    ''' <summary>FMSWIN-1539: test hooks for the viewer's post-link "Yes" / "Not now" own-drives hand-off.</summary>
    Friend Shared Property OpenOwnDrivesAsyncHook As Func(Of CancellationToken, Task(Of Boolean))
    Friend Shared Property DeclineOwnDrivesAsyncHook As Func(Of CancellationToken, Task(Of Boolean))
    ''' <summary>FMSWIN-1540: test hook for signing out the Share Manager on this PC.</summary>
    Friend Shared Property SignOutShareManagerAsyncHook As Func(Of CancellationToken, Task(Of Boolean))

    ''' <summary>FMSWIN-1540: marks this program as explicitly signed out so the automatic same-PC join does not re-link it, now or after a restart.</summary>
    Friend Sub MarkSignedOutLocally()
        DeclineLocalJoin()
        RaiseChanged()
    End Sub

    ''' <summary>The person took this program out of the linked devices (DEVICE-EXCHANGE 1.51 item JK): kept across restarts.</summary>
    Private Sub DeclineLocalJoin()
        _undoneInRun = True
        KeepLocalJoinDeclined(True)
    End Sub

    ''' <summary>The person linked this program by hand: the earlier "no" is over.</summary>
    Private Sub AllowLocalJoin()
        _undoneInRun = False
        KeepLocalJoinDeclined(False)
    End Sub

    Private Sub KeepLocalJoinDeclined(declined As Boolean)
        Try
            Dim entries As ExchangeEntryStore = If(EntryStoreForMismatch, ExchangeEntryStore.CreateDefault())
            entries.SetLocalJoinDeclined(declined)
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is System.Security.SecurityException
            AppFileLogger.WriteLine("Viewer circle: the local join choice was not kept - " & ex.GetType().Name)
        End Try
    End Sub

    ''' <summary>The person changed the access mode by hand. `strict` is a "no" to the same-PC join too; back to `personal` while still linked takes it back.</summary>
    Friend Sub RememberModeChosenByPerson(mode As RemoteControlAccessMode)
        If mode = RemoteControlAccessMode.Strict Then
            KeepLocalJoinDeclined(True)
        ElseIf HasAnyActiveCircle() Then
            KeepLocalJoinDeclined(False)
        End If
    End Sub

    ''' <summary>FMSWIN-1540: asks the Share Manager on this PC to sign out; falls back to clearing its local store
    ''' when Share Manager is not installed.</summary>
    Friend Async Function SignOutShareManagerAsync(ct As CancellationToken) As Task(Of Boolean)
        If Not ExchangeFeatures.IsEnabled() Then Return False
        Dim hook As Func(Of CancellationToken, Task(Of Boolean)) = If(SignOutShareManagerAsyncHook, AddressOf Main_Form.SignOutShareManagerCircleAsync)
        Dim dispatched As Boolean = False
        Try
            dispatched = Await hook.Invoke(ct).ConfigureAwait(False)
        Catch ex As OperationCanceledException
            Return False
        Catch ex As Exception
            AppFileLogger.WriteLine("Viewer circle: share manager sign-out dispatch failed - " & ex.GetType().Name)
        End Try
        If dispatched Then
            RaiseChanged()
            Return True
        End If
        Dim accounts As ExchangeAccountStore = If(AccountStoreForMismatch, ExchangeAccountStore.CreateDefault())
        If accounts.IsConfigured() AndAlso Not Main_Form.IsShareComponentInstalled() Then
            Try
                ExchangeCredentialStore.CreateDefault().TryDelete()
                accounts.SetLocalJoinDeclined(True)
                accounts.Forget()
                RaiseChanged()
                Return True
            Catch ex As Exception
                AppFileLogger.WriteLine("Viewer circle: local manager store clear failed - " & ex.GetType().Name)
            End Try
        End If
        Return False
    End Function

    ''' <summary>FMSWIN-1540: silently clears all viewer entries in response to a coordinated sign-out from Share Manager.</summary>
    Friend Sub SignOutAllLocalFromSibling()
        If Not ExchangeFeatures.IsEnabled() Then Return
        DeclineLocalJoin()
        Dim entries As ExchangeEntryStore = If(EntryStoreForMismatch, ExchangeEntryStore.CreateDefault())
        Dim hub As ExchangeEntryHub = ExchangeViewerHub.Current()
        Dim existing As List(Of ExchangeEntry) = entries.Load()
        For Each entry As ExchangeEntry In existing
            If entry Is Nothing Then Continue For
            Try : hub?.Forget(entry.Id) : Catch : End Try
            Try : ResourcePinMemory.ForgetEntry(entry.Id) : Catch : End Try
            Try : ExternalControlOnboardingFile.DeleteIfExists(entries.TokenStoreFor(entry.Id).FolderPath) : Catch : End Try
            Try : entries.Remove(entry.Id) : Catch : End Try
            OnEntryRemoved(entry.Id)
        Next
        Try : Main_Form.ApplyResourceChanges(Array.Empty(Of String)()) : Catch : End Try
        RaiseChanged()
    End Sub

    ''' <summary>FMSWIN-1539: ensures the viewer's local handover server is live (best-effort) and asks Share Manager
    ''' to open this computer's drives without showing a window.</summary>
    Friend Async Function OpenOwnDrivesInShareManagerAsync(ct As CancellationToken) As Task(Of Boolean)
        If Not ExchangeFeatures.IsEnabled() Then Return False
        Try
            If Not IsViewerLocalHandoverRunning Then
                Dim entries As ExchangeEntryStore = If(EntryStoreForMismatch, ExchangeEntryStore.CreateDefault())
                Dim entry As ExchangeEntry = entries.Load().FirstOrDefault(
                    Function(e) e IsNot Nothing AndAlso Not e.IsGuest AndAlso
                                entries.CircleStoreFor(e.Id) IsNot Nothing AndAlso
                                entries.CircleStoreFor(e.Id).Exists())
                If entry IsNot Nothing Then
                    Dim session As ExchangeEntrySession = ExchangeViewerHub.Instance().SessionFor(entry)
                    If session IsNot Nothing Then
                        Using lease As IDisposable = session.Lease()
                            Dim live As ExchangeControlSession = Await WaitForCircleSessionAsync(session, 5000, ct).ConfigureAwait(False)
                            If live IsNot Nothing AndAlso live.OffersCircle() Then
                                EnsureViewerLocalHandoverServerStarted(entry, live)
                            End If
                        End Using
                    End If
                End If
            End If
        Catch ex As OperationCanceledException
            Return False
        Catch ex As Exception
            AppFileLogger.WriteLine("Viewer circle: handover prep before open drives skipped - " & ex.GetType().Name)
        End Try
        Dim hook As Func(Of CancellationToken, Task(Of Boolean)) = If(OpenOwnDrivesAsyncHook, AddressOf Main_Form.OpenOwnDrivesInShareManagerAsync)
        Return Await hook.Invoke(ct).ConfigureAwait(False)
    End Function

    ''' <summary>FMSWIN-1539: tells an already-running Share Manager that the user chose "Not now" for own drives.</summary>
    Friend Function DeclineOwnDrivesInShareManagerAsync(ct As CancellationToken) As Task(Of Boolean)
        If Not ExchangeFeatures.IsEnabled() Then Return Task.FromResult(False)
        Dim hook As Func(Of CancellationToken, Task(Of Boolean)) = If(DeclineOwnDrivesAsyncHook, AddressOf Main_Form.DeclineOwnDrivesInShareManagerAsync)
        Return hook.Invoke(ct)
    End Function

    Friend Event Changed As EventHandler
    Friend Event FoldersChanged As EventHandler
    Friend Event NoticeRaised As EventHandler(Of ViewerJoinNotice)

    Private Sub New()
    End Sub

    ''' <summary>Process-wide dormant runtime. Constructing it reads/writes nothing and starts no thread or connection.</summary>
    Friend Shared ReadOnly Property Current As ViewerCircleRuntime
        Get
            SyncLock Gate
                If _current Is Nothing Then _current = New ViewerCircleRuntime()
                Return _current
            End SyncLock
        End Get
    End Property

    ''' <summary>Wires the circle hooks onto <see cref="ExchangeViewerHub"/> from inside the entries' own files.</summary>
    Friend Sub InstallHubHooks()
        ExchangeViewerHub.CircleBoxesPickedUpHook = AddressOf HandleCircleBoxesPickedUpAsync
        ExchangeViewerHub.CircleSessionHooksWrapper = Function(entry, inner) WrapSessionHooks(entry, inner)
    End Sub

    ''' <summary>Callback wired into <see cref="ExchangeConsumerPorts.OnCircleBoxesPickedUpAsync"/>.</summary>
    Friend Shared Function HandleCircleBoxesPickedUpAsync(session As ExchangeControlSession,
                                                          boxes As IReadOnlyList(Of ExchangeCircleQueuedBox),
                                                          ct As CancellationToken) As Task
        Return Current.ProcessPickedUpBoxesAsync(session, boxes, ct)
    End Function

    Friend Function WrapSessionHooks(entry As ExchangeEntry, inner As IExchangeSessionHooks) As IExchangeSessionHooks
        Return New CircleSessionHooks(Me, If(entry Is Nothing, String.Empty, entry.Id), inner)
    End Function

    Private Function RotationFor(entryId As String) As ExchangeCircleRotationProcessor
        SyncLock _circleGate
            Dim proc As ExchangeCircleRotationProcessor = Nothing
            If Not _rotations.TryGetValue(entryId, proc) Then
                proc = New ExchangeCircleRotationProcessor()
                _rotations(entryId) = proc
            End If
            Return proc
        End SyncLock
    End Function

    Private Function ResetRotationFor(entryId As String) As ExchangeCircleRotationProcessor
        SyncLock _circleGate
            Dim proc As New ExchangeCircleRotationProcessor()
            _rotations(entryId) = proc
            Return proc
        End SyncLock
    End Function

    Private Function RepairPacerFor(entryId As String) As ExchangeCircleLocalRepairPacer
        SyncLock _circleGate
            Dim pacer As ExchangeCircleLocalRepairPacer = Nothing
            If Not _repairPacers.TryGetValue(entryId, pacer) Then
                pacer = New ExchangeCircleLocalRepairPacer()
                _repairPacers(entryId) = pacer
            End If
            Return pacer
        End SyncLock
    End Function

    Private Sub RaiseChanged()
        RaiseEvent Changed(Me, EventArgs.Empty)
    End Sub

    Private Sub RaiseFoldersChanged()
        RaiseEvent FoldersChanged(Me, EventArgs.Empty)
    End Sub

    Private Sub RaiseNotice(notice As ViewerJoinNotice)
        If notice Is Nothing Then Return
        RaiseEvent NoticeRaised(Me, notice)
    End Sub

    Friend Function SubscribeChanged(onChanged As Action) As IDisposable
        If onChanged Is Nothing Then Return Nothing
        Dim handler As EventHandler = Sub(s, e) onChanged()
        AddHandler Changed, handler
        Return New DelegateDisposable(Sub() RemoveHandler Changed, handler)
    End Function

    Friend Function SubscribeFoldersChanged(onChanged As Action) As IDisposable
        If onChanged Is Nothing Then Return Nothing
        Dim handler As EventHandler = Sub(s, e) onChanged()
        AddHandler FoldersChanged, handler
        Return New DelegateDisposable(Sub() RemoveHandler FoldersChanged, handler)
    End Function

    ''' <summary>Dormant check: True when any stored viewer entry currently holds a circle state file on disk.</summary>
    Friend Function HasAnyActiveCircle() As Boolean
        If Not ExchangeFeatures.IsEnabled() Then Return False
        Dim store As ExchangeEntryStore = ExchangeEntryStore.CreateDefault()
        For Each entry As ExchangeEntry In store.Load()
            If entry Is Nothing OrElse entry.IsGuest Then Continue For
            Dim circleStore As IExchangeCircleStore = store.CircleStoreFor(entry.Id)
            If circleStore IsNot Nothing AndAlso circleStore.Exists() Then Return True
        Next
        Return False
    End Function

    ''' <summary>Dormant read of whether <paramref name="deviceId"/> is a verified member of <paramref name="entryId"/>'s active circle
    ''' while the viewer is in `personal` mode.</summary>
    Friend Function IsPersonalCircleResource(entryId As String, deviceId As String) As Boolean
        If String.IsNullOrEmpty(entryId) OrElse String.IsNullOrEmpty(deviceId) Then Return False
        If ExchangeAccessModes.Viewer.Mode <> RemoteControlAccessMode.Personal Then Return False
        Dim hub As ExchangeEntryHub = ExchangeViewerHub.Current()
        If hub Is Nothing Then Return False
        Dim entrySession As ExchangeEntrySession = hub.TryGetSession(entryId)
        Dim live As ExchangeControlSession = If(entrySession Is Nothing, Nothing, entrySession.LiveControlSession())
        Return live IsNot Nothing AndAlso live.IsPersonalCircleActive() AndAlso live.IsVerifiedCircleMember(deviceId)
    End Function

    ''' <summary>Dormant snapshot across stored entries (opens no connection when unconfigured or offline).</summary>
    Friend Function BuildMyDevicesSnapshot() As ViewerMyDevicesSnapshot
        Dim mode As RemoteControlAccessMode = ExchangeAccessModes.Viewer.Mode
        If Not ExchangeFeatures.IsEnabled() Then
            Return New ViewerMyDevicesSnapshot(0, False, mode, False, False,
                                               Array.Empty(Of ViewerMyDeviceItem)(), Array.Empty(Of ViewerMyDeviceItem)(), String.Empty)
        End If
        Dim store As ExchangeEntryStore = If(EntryStoreForMismatch, ExchangeEntryStore.CreateDefault())
        Dim entries As List(Of ExchangeEntry) = store.Load()
        If entries.Count = 0 Then
            Return New ViewerMyDevicesSnapshot(0, False, mode, False, False,
                                               Array.Empty(Of ViewerMyDeviceItem)(), Array.Empty(Of ViewerMyDeviceItem)(), String.Empty)
        End If
        Dim hub As ExchangeEntryHub = ExchangeViewerHub.Current()
        Dim perEntry As New List(Of ViewerMyDevicesSnapshot)(entries.Count)
        For Each entry As ExchangeEntry In entries
            If entry Is Nothing Then Continue For
            Dim entrySession As ExchangeEntrySession = If(hub Is Nothing, Nothing, hub.TryGetSession(entry.Id))
            Dim live As ExchangeControlSession = If(entrySession Is Nothing, Nothing, entrySession.LiveControlSession())
            Dim snap As ExchangeDirectorySnapshot = If(live Is Nothing OrElse Not live.Model.HasSnapshot, Nothing, live.Model.Snapshot())
            Dim isOnline As Boolean = live IsNot Nothing AndAlso live.State = ExchangeAgentState.Online
            Dim offersCircle As Boolean = live IsNot Nothing AndAlso live.OffersCircle()
            Dim state As ExchangeCircleState = Nothing
            store.CircleStoreFor(entry.Id).TryLoad(state)
            Try
                Dim scopeBytes As Byte() = Nothing
                If live IsNot Nothing Then live.TryBuildCurrentCircleScope(scopeBytes)
                Dim stoppedForRemoved As Boolean = state IsNot Nothing AndAlso RepairPacerFor(entry.Id).IsStoppedForRemoved(state.CircleId)
                perEntry.Add(ViewerCircleModel.ClassifySnapshot(
                    entry.Id, snap, entry.DeviceId, state, scopeBytes,
                    store.TrustStoreFor(entry.Id), offersCircle, mode, ownDeviceName:=entry.DeviceName, isOnline:=isOnline,
                    stoppedForRemoved:=stoppedForRemoved))
            Finally
                state?.Dispose()
            End Try
        Next
        Dim mismatch As ExchangeAccountMismatchReport = DetectShareManagerMismatch()
        Dim shareManagerMismatch As Boolean = (mismatch.Kind = ExchangeAccountMismatchKind.DifferentAccount)
        Dim accounts As ExchangeAccountStore = If(AccountStoreForMismatch, ExchangeAccountStore.CreateDefault())
        Dim shareManagerSignedOut As Boolean = (mismatch.Kind = ExchangeAccountMismatchKind.ShareManagerNotConfigured AndAlso
                                                accounts.LocalJoinDeclined())
        Return ViewerCircleModel.MergeSnapshots(entries.Count, mode, perEntry,
                                                shareManagerAccountMismatch:=shareManagerMismatch,
                                                shareManagerSignedOut:=shareManagerSignedOut)
    End Function

    ''' <summary>Runs once on viewer startup: probes same-PC Share Manager handover pipe when unlinked,
    ''' and refreshes/auto-attaches linked circle folders when already in `personal` mode.</summary>
    Friend Async Function StartOnViewerShownAsync(ct As CancellationToken) As Task
        If Not ExchangeFeatures.IsEnabled() OrElse MultiWindowPolicy.IsSecondaryInstance() Then Return
        Try
            If Not HasAnyActiveCircle() Then
                Await TryAutoJoinSamePcAsync(ct).ConfigureAwait(False)
            ElseIf ExchangeAccessModes.Viewer.Mode = RemoteControlAccessMode.Personal Then
                Await AutoSyncAllActiveCirclesAsync(ct).ConfigureAwait(False)
            End If
        Catch ex As OperationCanceledException
        Catch ex As Exception
            AppFileLogger.WriteLine("Viewer circle startup failed: " & ex.GetType().Name)
        End Try
    End Function

    ''' <summary>Automatic same-PC sibling join over same-user Windows named pipe (`method: "local"`, DEVICE-EXCHANGE 1.43 P6, 1.51 items JK/JM).
    ''' Completely dormant when Share Manager is not running or not linked.</summary>
    Friend Async Function TryAutoJoinSamePcAsync(ct As CancellationToken) As Task(Of Boolean)
        If Not ExchangeFeatures.IsEnabled() OrElse MultiWindowPolicy.IsSecondaryInstance() Then Return False
        If _undoneInRun OrElse HasAnyActiveCircle() Then Return False
        If If(EntryStoreForMismatch, ExchangeEntryStore.CreateDefault()).LocalJoinDeclined() Then Return False
        If Interlocked.CompareExchange(_autoJoinInFlight, 1, 0) <> 0 Then Return False
        Try
            Dim candidatePipes As String() = ResolveHandoverCandidatePipes()
            If Not ExchangeCircleLocalPipe.HasAnyListeningPipe(candidatePipes) Then Return False
            Dim entries As ExchangeEntryStore = If(EntryStoreForMismatch, ExchangeEntryStore.CreateDefault())
            Dim existingEntries As List(Of ExchangeEntry) = entries.Load()
            Dim needsReenrollFallback As Boolean = False
            Dim failedStep1Ids As New HashSet(Of String)(StringComparer.Ordinal)

            ' Step 1 (DEVICE-EXCHANGE 1.51 items JK/JM): try existing entries without requesting a pairing code.
            If existingEntries.Count > 0 Then
                Dim ordered As New List(Of ExchangeEntry)(existingEntries.Count)
                Dim managerAccount As ExchangeAccount = If(AccountStoreForMismatch, ExchangeAccountStore.CreateDefault()).Load()
                If managerAccount IsNot Nothing Then
                    Dim mgrIdentity As String = ExchangeEntryStore.IdentityOf(managerAccount.Server, managerAccount.Login)
                    Dim mgrLogin As String = If(managerAccount.Login, "").Trim()
                    Dim hasMgrPin As Boolean = ExchangeTrust.IsFingerprint(managerAccount.Pin)
                    Dim hasMgrKeyPin As Boolean = ExchangeTrust.IsFingerprint(managerAccount.KeyPin)
                    For Each e As ExchangeEntry In existingEntries
                        If e Is Nothing Then Continue For
                        Dim isMatch As Boolean = String.Equals(e.IdentityKey, mgrIdentity, StringComparison.Ordinal) OrElse
                            (String.Equals(e.Login, mgrLogin, StringComparison.OrdinalIgnoreCase) AndAlso
                             ((hasMgrPin AndAlso String.Equals(e.Pin, managerAccount.Pin, StringComparison.Ordinal)) OrElse
                              (hasMgrKeyPin AndAlso String.Equals(e.KeyPin, managerAccount.KeyPin, StringComparison.Ordinal))))
                        If isMatch Then ordered.Add(e)
                    Next
                End If
                For Each e As ExchangeEntry In existingEntries
                    If e Is Nothing OrElse ordered.Contains(e) Then Continue For
                    ordered.Add(e)
                Next

                For Each existing As ExchangeEntry In ordered
                    If existing Is Nothing Then Continue For
                    If existing.IsGuest OrElse
                       Not entries.TokenStoreFor(existing.Id).Exists() OrElse
                       Not entries.DeviceKeysFor(existing.Id).Exists(existing.DeviceId) Then
                        failedStep1Ids.Add(existing.Id)
                        needsReenrollFallback = True
                        Continue For
                    End If
                    Dim existingSession As ExchangeEntrySession = ExchangeViewerHub.Instance().SessionFor(existing)
                    If existingSession Is Nothing Then
                        failedStep1Ids.Add(existing.Id)
                        needsReenrollFallback = True
                        Continue For
                    End If
                    Using lease As IDisposable = existingSession.Lease()
                        Dim live As ExchangeControlSession = Await WaitForCircleSessionAsync(existingSession, 10000, ct).ConfigureAwait(False)
                        If live Is Nothing Then
                            failedStep1Ids.Add(existing.Id)
                            needsReenrollFallback = True
                            Continue For
                        End If
                        If Not live.OffersCircle() Then Continue For
                        If Await existingSession.EnsureCircleDeclaredAsync(ct).ConfigureAwait(False) Then
                            live = Await WaitForCircleSessionAsync(existingSession, 10000, ct).ConfigureAwait(False)
                        End If
                        If live Is Nothing Then
                            failedStep1Ids.Add(existing.Id)
                            needsReenrollFallback = True
                            Continue For
                        End If
                        Dim scopeBytes As Byte() = Nothing
                        If Not live.TryBuildCurrentCircleScope(scopeBytes) Then
                            failedStep1Ids.Add(existing.Id)
                            needsReenrollFallback = True
                            Continue For
                        End If
                        Using ownKey As ExchangeDeviceKey = entries.DeviceKeysFor(existing.Id).TryLoad(existing.DeviceId)
                            If ownKey Is Nothing Then
                                failedStep1Ids.Add(existing.Id)
                                needsReenrollFallback = True
                                Continue For
                            End If
                            Dim joinRes As ExchangeCircleLocalJoinResult = Await ExchangeCircleLocalHandoverClient.RequestBestLocalJoinFromPipesAsync(
                                candidatePipes, existing.DeviceId, ownKey.Kem,
                                {ExchangeCircleConstants.CapabilityE2e, ExchangeCircleConstants.CapabilityCircle},
                                scopeBytes, ownKey, entries.TrustStoreFor(existing.Id), live.Model.Snapshot(), ct, connectTimeoutMs:=400).ConfigureAwait(False)
                            If Not joinRes.Succeeded Then Continue For
                            Using done As ExchangeCircleJoinCompleteResult = Await ExchangeCircleLocalHandoverClient.CompleteLocalJoinOnSessionAsync(
                                live, joinRes.Reply, scopeBytes, existing.DeviceId, ownKey,
                                entries.TrustStoreFor(existing.Id), entries.CircleStoreFor(existing.Id), ct).ConfigureAwait(False)
                                If Not done.Succeeded Then Continue For
                                ResetKnownMembers(existing.Id, entries)
                                RotationFor(existing.Id).TrustMember(joinRes.Reply.InviterDeviceId, entries.CircleStoreFor(existing.Id))
                                Await RetireSameAccountDuplicatesAsync(entries, existing, live, ct).ConfigureAwait(False)
                            End Using
                        End Using

                        ExchangeAccessModes.Viewer.SetLocally(RemoteControlAccessMode.Personal)
                        Await AutoSyncEntryFoldersInternalAsync(existing, existingSession, live, ct).ConfigureAwait(False)
                    End Using

                    AppFileLogger.WriteLine("Viewer circle: joined same-PC sibling")
                    RaiseNotice(ViewerJoinNoticeCoalescer.BuildSamePcJoinedNotice(existing.Id, ProductNames.Compact))
                    RaiseChanged()
                    Return True
                Next
                If Not needsReenrollFallback Then Return False
            End If

            ' Step 2: fresh install (no entries) or re-enrollment fallback for a matching entry that lacked a usable session/token/key.
            Dim entry As ExchangeEntry = Nothing
            Using infoRes As ExchangeCircleLocalEnrollResult = Await ExchangeCircleLocalHandoverClient.RequestEnrollInfoFromPipesAsync(
                candidatePipes, ct, connectTimeoutMs:=400).ConfigureAwait(False)
                If Not infoRes.Succeeded Then Return False
                Dim info As ExchangeCircleLocalEnrollInfo = infoRes.Info
                Dim plan As ExchangeSamePcJoinPlan = entries.PlanSamePcAutoJoin(
                    info.Endpoint, info.Login, info.Fingerprint,
                    hasUsableToken:=Function(e) Not failedStep1Ids.Contains(e.Id) AndAlso
                                                entries.TokenStoreFor(e.Id).Exists() AndAlso
                                                entries.DeviceKeysFor(e.Id).Exists(e.DeviceId))
                If plan.Action = ExchangeSamePcJoinAction.SkipOtherAccounts Then
                    AppFileLogger.WriteLine("Viewer circle: same-PC auto-join skipped (other account configured)")
                    Return False
                End If
                If plan.Action = ExchangeSamePcJoinAction.ReuseExisting Then
                    entry = plan.Entry
                Else
                    Dim beforeIds As New HashSet(Of String)(
                        entries.Load().Where(Function(e) e IsNot Nothing).Select(Function(e) e.Id),
                        StringComparer.Ordinal)
                    Dim connRes As ExchangeConnectionStringResult = ExchangeConnectionString.Build(info.Endpoint, info.Fingerprint, "", info.Login)
                    If Not connRes.Succeeded Then Return False
                    Dim fmtRefusal As ExchangeConnectionStringResult = Nothing
                    Dim connText As String = ExchangeConnectionString.Format(connRes.Value, fmtRefusal)
                    If connText Is Nothing Then Return False
                    Dim classified As ExchangeConnectInput = ExchangeConnectInput.Classify(connText)
                    Dim ports As ExchangeConsumerPorts = ExchangeConsumerPortsFactory.Create()
                    ports.Entries = entries
                    Dim enrolled As ExchangeConnectResult = Await ExchangeConnectFlow.RunClassifiedAsync(
                        classified, info.Login, info.PairingCode, "", "", ports,
                        confirmTrust:=Function(s, fp) String.IsNullOrEmpty(info.Fingerprint) OrElse String.Equals(fp, info.Fingerprint, StringComparison.Ordinal),
                        ct:=ct, usePairingCode:=True).ConfigureAwait(False)
                    If enrolled.Kind <> ExchangeConnectResultKind.Added OrElse enrolled.Entry Is Nothing Then
                        AppFileLogger.WriteLine("Viewer circle: local sibling enroll skipped")
                        Return False
                    End If
                    entry = enrolled.Entry
                    Dim hub As ExchangeEntryHub = ExchangeViewerHub.Current()
                    If plan.Action = ExchangeSamePcJoinAction.ReenrollExisting Then
                        hub?.Forget(entry.Id)
                    End If
                    If hub IsNot Nothing AndAlso beforeIds.Count > 0 Then
                        Dim afterIds As New HashSet(Of String)(
                            entries.Load().Where(Function(e) e IsNot Nothing).Select(Function(e) e.Id),
                            StringComparer.Ordinal)
                        For Each oldId As String In beforeIds
                            If Not afterIds.Contains(oldId) Then hub.Forget(oldId)
                        Next
                    End If
                End If
            End Using

            Dim session As ExchangeEntrySession = ExchangeViewerHub.Instance().SessionFor(entry)
            If session Is Nothing Then Return False
            Using lease As IDisposable = session.Lease()
                Dim live As ExchangeControlSession = Await WaitForCircleSessionAsync(session, 10000, ct).ConfigureAwait(False)
                If live Is Nothing Then Return False
                If Await session.EnsureCircleDeclaredAsync(ct).ConfigureAwait(False) Then
                    live = Await WaitForCircleSessionAsync(session, 10000, ct).ConfigureAwait(False)
                End If
                If live Is Nothing Then Return False
                Dim scopeBytes As Byte() = Nothing
                If Not live.TryBuildCurrentCircleScope(scopeBytes) Then Return False
                Using ownKey As ExchangeDeviceKey = entries.DeviceKeysFor(entry.Id).TryLoad(entry.DeviceId)
                    If ownKey Is Nothing Then Return False
                    Dim joinRes As ExchangeCircleLocalJoinResult = Await ExchangeCircleLocalHandoverClient.RequestBestLocalJoinFromPipesAsync(
                        candidatePipes, entry.DeviceId, ownKey.Kem,
                        {ExchangeCircleConstants.CapabilityE2e, ExchangeCircleConstants.CapabilityCircle},
                        scopeBytes, ownKey, entries.TrustStoreFor(entry.Id), live.Model.Snapshot(), ct, connectTimeoutMs:=400).ConfigureAwait(False)
                    If Not joinRes.Succeeded Then Return False
                    Using done As ExchangeCircleJoinCompleteResult = Await ExchangeCircleLocalHandoverClient.CompleteLocalJoinOnSessionAsync(
                        live, joinRes.Reply, scopeBytes, entry.DeviceId, ownKey,
                        entries.TrustStoreFor(entry.Id), entries.CircleStoreFor(entry.Id), ct).ConfigureAwait(False)
                        If Not done.Succeeded Then Return False
                        ResetKnownMembers(entry.Id, entries)
                        RotationFor(entry.Id).TrustMember(joinRes.Reply.InviterDeviceId, entries.CircleStoreFor(entry.Id))
                        Await RetireSameAccountDuplicatesAsync(entries, entry, live, ct).ConfigureAwait(False)
                    End Using
                End Using

                ExchangeAccessModes.Viewer.SetLocally(RemoteControlAccessMode.Personal)
                Await AutoSyncEntryFoldersInternalAsync(entry, session, live, ct).ConfigureAwait(False)
            End Using

            AppFileLogger.WriteLine("Viewer circle: joined same-PC sibling")
            RaiseNotice(ViewerJoinNoticeCoalescer.BuildSamePcJoinedNotice(entry.Id, ProductNames.Compact))
            RaiseChanged()
            Return True
        Catch ex As OperationCanceledException
            Return False
        Catch ex As Exception
            AppFileLogger.WriteLine("Viewer circle: same-PC auto-join failed - " & ex.GetType().Name)
            Return False
        Finally
            Interlocked.Exchange(_autoJoinInFlight, 0)
        End Try
    End Function

    Private Async Function RetireSameAccountDuplicatesAsync(entries As ExchangeEntryStore,
                                                            kept As ExchangeEntry,
                                                            live As ExchangeControlSession,
                                                            ct As CancellationToken) As Task
        If entries Is Nothing OrElse kept Is Nothing Then Return
        Dim duplicates As List(Of ExchangeEntry) = entries.FindAllByAccount(kept.Server, kept.Login, kept.Pin, kept.KeyPin).
            FindAll(Function(e) e IsNot Nothing AndAlso Not String.Equals(e.Id, kept.Id, StringComparison.Ordinal))
        If duplicates.Count = 0 Then Return
        Dim hub As ExchangeEntryHub = ExchangeViewerHub.Current()
        For Each dup As ExchangeEntry In duplicates
            If live IsNot Nothing AndAlso ExchangeIds.IsValidId(dup.DeviceId) AndAlso
               Not String.Equals(dup.DeviceId, kept.DeviceId, StringComparison.Ordinal) Then
                Try
                    Await live.RevokeAsync(dup.DeviceId, ct).ConfigureAwait(False)
                Catch ex As Exception When TypeOf ex Is OperationCanceledException OrElse TypeOf ex Is IOException OrElse TypeOf ex Is ExchangeWireException OrElse TypeOf ex Is ObjectDisposedException
                End Try
            End If
            hub?.Forget(dup.Id)
            entries.Remove(dup.Id, rememberForRetire:=False)
        Next
    End Function

    ''' <summary>Undo for automatic same-PC sibling join: rotates circle secret to E+1 excluding self, deletes local circle state,
    ''' revokes self, and switches viewer back to `strict` mode.</summary>
    Friend Async Function UndoSamePcJoinAsync(entryId As String, ct As CancellationToken) As Task(Of Boolean)
        DeclineLocalJoin()
        Dim entries As ExchangeEntryStore = ExchangeEntryStore.CreateDefault()
        Dim entry As ExchangeEntry = entries.Find(entryId)
        If entry Is Nothing Then
            ExchangeAccessModes.Viewer.SetLocally(RemoteControlAccessMode.Strict)
            RaiseChanged()
            Return False
        End If
        Dim session As ExchangeEntrySession = ExchangeViewerHub.Instance().SessionFor(entry)
        If session Is Nothing Then Return False
        Dim undone As Boolean = False
        Using lease As IDisposable = session.Lease()
            Dim live As ExchangeControlSession = Await WaitForCircleSessionAsync(session, 10000, ct).ConfigureAwait(False)
            If live IsNot Nothing Then
                If IsEntryBehind(entry, live) Then
                    undone = Await live.RevokeAsync(entry.DeviceId, ct).ConfigureAwait(False)
                    If undone Then
                        Try : entries.CircleStoreFor(entry.Id).TryDelete() : Catch : End Try
                    End If
                Else
                    Dim scopeBytes As Byte() = Nothing
                    If live.TryBuildCurrentCircleScope(scopeBytes) Then
                        Using ownKey As ExchangeDeviceKey = entries.DeviceKeysFor(entry.Id).TryLoad(entry.DeviceId)
                            If ownKey IsNot Nothing Then
                                Dim res As ExchangeCircleLocalUndoResult = Await ExchangeCircleLocalHandoverClient.UndoLocalJoinAsync(
                                    live, entries.CircleStoreFor(entry.Id), entries.TrustStoreFor(entry.Id),
                                    entry.DeviceId, ownKey, scopeBytes, DateTimeOffset.UtcNow, ct).ConfigureAwait(False)
                                undone = res.Succeeded
                            End If
                        End Using
                    End If
                End If
            End If
        End Using
        StopViewerLocalHandoverServer()
        ExchangeAccessModes.Viewer.SetLocally(RemoteControlAccessMode.Strict)
        ResetKnownMembers(entry.Id, entries)
        RepairPacerFor(entry.Id).Reset()
        ResetRotationFor(entry.Id)
        If undone Then
            ExchangeViewerHub.Instance().Forget(entry.Id)
            entries.Remove(entry.Id, rememberForRetire:=True)
        End If
        RaiseChanged()
        RaiseFoldersChanged()
        Return undone
    End Function

    ''' <summary>Refreshes and auto-attaches offered folders for all active circle entries while in `personal` mode.</summary>
    Friend Async Function AutoSyncAllActiveCirclesAsync(ct As CancellationToken) As Task
        If Not ExchangeFeatures.IsEnabled() OrElse ExchangeAccessModes.Viewer.Mode <> RemoteControlAccessMode.Personal Then Return
        Dim entries As ExchangeEntryStore = ExchangeEntryStore.CreateDefault()
        For Each entry As ExchangeEntry In entries.Load()
            If entry Is Nothing OrElse entry.IsGuest Then Continue For
            If Not entries.CircleStoreFor(entry.Id).Exists() Then Continue For
            Await AutoSyncEntryFoldersAsync(entry, ct).ConfigureAwait(False)
        Next
    End Function

    Friend Async Function AutoSyncEntryFoldersAsync(entry As ExchangeEntry, ct As CancellationToken) As Task(Of Integer)
        If entry Is Nothing OrElse Not ExchangeFeatures.IsEnabled() Then Return 0
        If ExchangeAccessModes.Viewer.Mode <> RemoteControlAccessMode.Personal Then Return 0
        Dim entries As ExchangeEntryStore = ExchangeEntryStore.CreateDefault()
        If Not entries.CircleStoreFor(entry.Id).Exists() Then Return 0
        Dim session As ExchangeEntrySession = ExchangeViewerHub.Instance().SessionFor(entry)
        If session Is Nothing Then Return 0
        Using lease As IDisposable = session.Lease()
            Dim live As ExchangeControlSession = Await WaitForCircleSessionAsync(session, 10000, ct).ConfigureAwait(False)
            If live Is Nothing Then Return 0
            Return Await AutoSyncEntryFoldersInternalAsync(entry, session, live, ct).ConfigureAwait(False)
        End Using
    End Function

    Private Async Function AutoSyncEntryFoldersInternalAsync(entry As ExchangeEntry,
                                                             session As ExchangeEntrySession,
                                                             live As ExchangeControlSession,
                                                             ct As CancellationToken) As Task(Of Integer)
        Dim entries As ExchangeEntryStore = ExchangeEntryStore.CreateDefault()
        Dim state As ExchangeCircleState = Nothing
        If Not entries.CircleStoreFor(entry.Id).TryLoad(state) OrElse state Is Nothing Then Return 0
        Try
            Dim scopeBytes As Byte() = Nothing
            If Not live.TryBuildCurrentCircleScope(scopeBytes) Then Return 0
            Dim api As New ExchangeEntryApi(session)
            Dim dir As ExchangeAgentDirectoryResult = Await api.GetDirectoryAsync(-1, 0, ct).ConfigureAwait(False)
            If Not dir.Reply.IsOk OrElse dir.Snapshot Is Nothing Then Return 0
            Dim trust As IExchangeSealedTrustStore = entries.TrustStoreFor(entry.Id)
            Dim priorTrusted As IReadOnlyList(Of String) = If(state.TrustedMemberIds, Array.Empty(Of String)())
            Dim healed As IReadOnlyList(Of String) = RotationFor(entry.Id).RefreshTrustedMembersAndHeal(
                state, scopeBytes, dir.Snapshot, entry.DeviceId, trust, entries.CircleStoreFor(entry.Id))
            If healed.Count > 0 Then
                For Each hId As String In healed
                    live.NotifyCircleMemberHealed(hId)
                Next
                Dim reloadedHealed As ExchangeCircleState = Nothing
                If entries.CircleStoreFor(entry.Id).TryLoad(reloadedHealed) AndAlso reloadedHealed IsNot Nothing Then
                    state.Dispose()
                    state = reloadedHealed
                End If
            End If

            If ExchangeCircleLocalRepair.CheckFallenOut(state, scopeBytes, dir.Snapshot, entry.DeviceId, trust).IsFallenOut Then
                EnforceBehindGuardsForEntry(entry.Id)
                Dim rep As ExchangeCircleLocalRepairResult = Await TryAutoRepairEntryFromSamePcAsync(entry, live, ct).ConfigureAwait(False)
                If rep.Succeeded Then
                    Dim reloaded As ExchangeCircleState = Nothing
                    If entries.CircleStoreFor(entry.Id).TryLoad(reloaded) AndAlso reloaded IsNot Nothing Then
                        state.Dispose()
                        state = reloaded
                    End If
                End If
            End If

            ObserveDirectoryJoinNotice(entry, dir.Snapshot, state, scopeBytes, trust, live.OffersCircle(), entries, priorTrusted)
            EnsureViewerLocalHandoverServerStarted(entry, live)

            Dim ids As HashSet(Of String) = ViewerCircleFolderPolicy.SelectAutoAttachResourceIds(
                dir.Snapshot, entry.DeviceId, state, scopeBytes, trust)
            Dim stInfo As New ExchangeAgentStateInfo(True, ExchangeAgentState.Online, Array.Empty(Of String)(), entry.DeviceId, String.Empty, String.Empty)
            Dim devicesState As New ExchangeDevicesState(ExchangeDevicesAvailability.Ready, stInfo, dir.Snapshot)
            Dim sync As ExchangeSync = ExchangeSync.CreateFor(entry, api)
            Dim changed As List(Of String) = Await sync.FollowAllAsync(devicesState, ct).ConfigureAwait(False)
            Dim attached As Integer = 0
            If ids.Count > 0 Then
                Dim attachRes As ExchangeAttachAllResult = Await sync.AttachListedAsync(devicesState, ids, ct).ConfigureAwait(False)
                attached = attachRes.Attached
            End If
            If attached > 0 OrElse changed.Count > 0 Then
                RaiseFoldersChanged()
            End If
            RaiseChanged()
            Return attached
        Finally
            state?.Dispose()
        End Try
    End Function

    ''' <summary>Creates a single-use FMSLINK1: invite session (bootstrapping epoch 1 if absent).</summary>
    Friend Async Function CreateLinkInviteAsync(entryId As String, ct As CancellationToken) As Task(Of ViewerLinkInviteSession)
        Dim entries As ExchangeEntryStore = ExchangeEntryStore.CreateDefault()
        Dim entry As ExchangeEntry = If(String.IsNullOrEmpty(entryId),
                                        entries.Load().FirstOrDefault(Function(e) e IsNot Nothing AndAlso Not e.IsGuest),
                                        entries.Find(entryId))
        If entry Is Nothing Then Throw New InvalidOperationException("no exchange entry configured")
        Dim session As ExchangeEntrySession = ExchangeViewerHub.Instance().SessionFor(entry)
        Dim lease As IDisposable = session.Lease()
        Dim handedOff As Boolean = False
        Try
            Dim live As ExchangeControlSession = Await WaitForCircleSessionAsync(session, 10000, ct).ConfigureAwait(False)
            If live Is Nothing OrElse Not live.OffersCircle() Then
                Throw New InvalidOperationException("circle feature is not offered by server")
            End If
            ' a record left from before an update would make the server refuse every device that uses the link (FMSWIN-1445)
            If Not Await session.EnsureCircleDeclaredAsync(ct).ConfigureAwait(False) Then Throw New ExchangeCircleNotDeclaredException()
            live = Await WaitForCircleSessionAsync(session, 10000, ct).ConfigureAwait(False)   ' the refresh swaps the stream
            If live Is Nothing Then Throw New InvalidOperationException("no session after the declaration")
            Dim scopeBytes As Byte() = Nothing
            If Not live.TryBuildCurrentCircleScope(scopeBytes) Then
                Throw New InvalidOperationException("circle scope cannot be determined")
            End If
            Dim circleStore As IExchangeCircleStore = entries.CircleStoreFor(entry.Id)
            If circleStore.Exists() AndAlso IsEntryBehind(entry, live) Then
                EnforceBehindGuardsForEntry(entry.Id)
                Throw New InvalidOperationException("circle is behind; cannot create link invitation")
            End If
            Using ownKey As ExchangeDeviceKey = entries.DeviceKeysFor(entry.Id).TryLoad(entry.DeviceId)
                If ownKey Is Nothing Then Throw New InvalidOperationException("own device key missing")
                If Not circleStore.Exists() Then
                    Using boot As ExchangeCircleBootstrapResult = Await ExchangeCircleBootstrap.BootstrapAsync(live, circleStore, entry.DeviceId, ownKey.Kem, scopeBytes, ct).ConfigureAwait(False)
                        If Not boot.Succeeded Then Throw New InvalidOperationException("circle bootstrap failed")
                        AllowLocalJoin()
                        ResetKnownMembers(entry.Id, entries)
                        live.RefreshCircleRecipients()
                        NotifyShareManagerAfterCircleJoin(entry, live)
                        RaiseChanged()
                    End Using
                Else
                    EnsureViewerLocalHandoverServerStarted(entry, live)
                End If
                Dim pairing As ExchangePairingResult = Await live.RequestPairingCodeAsync(ct).ConfigureAwait(False)
                If Not pairing.Succeeded Then Throw New InvalidOperationException("pairing code request failed")
                Dim liveAfterPairing As ExchangeControlSession = If(session.LiveControlSession(), live)
                If circleStore.Exists() AndAlso IsEntryBehind(entry, liveAfterPairing) Then
                    EnforceBehindGuardsForEntry(entry.Id)
                    Throw New InvalidOperationException("circle is behind; cannot create link invitation")
                End If
                Dim expUnix As Long = 0L
                Dim parsedExp As DateTimeOffset
                If DateTimeOffset.TryParse(pairing.ExpiresAt, Globalization.CultureInfo.InvariantCulture,
                                           Globalization.DateTimeStyles.AssumeUniversal Or Globalization.DateTimeStyles.AdjustToUniversal, parsedExp) Then
                    expUnix = parsedExp.ToUnixTimeSeconds()
                End If
                Dim endpoint As String = If(String.IsNullOrWhiteSpace(live.PublicEndpoint), entry.Server, live.PublicEndpoint)
                Dim inviter As New ExchangeCircleLinkInviter()
                Dim linkVal As ExchangeLinkStringValue = Nothing
                If Not inviter.TryCreateLink(ExchangeLinkTransport.Server, endpoint, entry.Pin, entry.Login, pairing.Code, entry.DeviceId, ownKey.Kem, scopeBytes, linkVal, expUnix) Then
                    inviter.Dispose()
                    Throw New InvalidOperationException("could not create link invitation")
                End If
                Dim refusal As ExchangeLinkStringResult = Nothing
                Dim linkText As String = ExchangeLinkString.Format(linkVal, refusal)
                If linkText Is Nothing Then
                    linkVal.Dispose()
                    inviter.Dispose()
                    Throw New InvalidOperationException("could not format link invitation")
                End If
                Dim liveBeforeStore As ExchangeControlSession = If(session.LiveControlSession(), liveAfterPairing)
                If circleStore.Exists() AndAlso IsEntryBehind(entry, liveBeforeStore) Then
                    linkVal.Dispose()
                    inviter.Dispose()
                    EnforceBehindGuardsForEntry(entry.Id)
                    Throw New InvalidOperationException("circle is behind; cannot create link invitation")
                End If
                Dim expectedCircleId As String = String.Empty
                Dim currentState As ExchangeCircleState = Nothing
                If circleStore.TryLoad(currentState) AndAlso currentState IsNot Nothing Then
                    Using currentState
                        expectedCircleId = currentState.CircleId
                    End Using
                End If
                Dim baselineDeviceIds As New HashSet(Of String)(StringComparer.Ordinal)
                Dim baselineSnap As ExchangeDirectorySnapshot = liveBeforeStore.Model.Snapshot()
                If baselineSnap IsNot Nothing AndAlso baselineSnap.Devices IsNot Nothing Then
                    For Each d As ExchangeDeviceRecord In baselineSnap.Devices
                        If d IsNot Nothing AndAlso Not String.IsNullOrEmpty(d.DeviceId) Then
                            baselineDeviceIds.Add(d.DeviceId)
                        End If
                    Next
                End If
                Dim nowUnix As Long = DateTimeOffset.UtcNow.ToUnixTimeSeconds()
                Dim expiredInvites As New List(Of ViewerLinkInviteSession)()
                Dim invite As New ViewerLinkInviteSession(entry.Id, lease, inviter, linkVal, linkText,
                                                          entry.DeviceId, expectedCircleId, liveBeforeStore, baselineDeviceIds)
                SyncLock _circleGate
                    For Each kv As KeyValuePair(Of String, ViewerLinkInviteSession) In _linkInvites.ToList()
                        If kv.Value Is Nothing OrElse (kv.Value.ExpiresAtUnix > 0L AndAlso kv.Value.ExpiresAtUnix <= nowUnix) Then
                            _linkInvites.Remove(kv.Key)
                            If kv.Value IsNot Nothing Then expiredInvites.Add(kv.Value)
                        End If
                    Next
                    _linkInvites(invite.LinkId) = invite
                End SyncLock
                For Each oldInv As ViewerLinkInviteSession In expiredInvites
                    oldInv.Dispose()
                Next
                handedOff = True
                Return invite
            End Using
        Finally
            If Not handedOff Then lease.Dispose()
        End Try
    End Function

    ''' <summary>Enrolls and joins a circle using a one-time FMSLINK1: link input with zero password typed.</summary>
    Friend Async Function JoinByLinkInputAsync(input As ExchangeKitCircleLinkInput,
                                               confirmTrust As Func(Of String, String, Boolean),
                                               ct As CancellationToken,
                                               Optional deviceName As String = "") As Task(Of ExchangeKitCircleJoinResult)
        If input Is Nothing OrElse Not input.IsUsable Then
            Return New ExchangeKitCircleJoinResult(ExchangeKitCircleOutcome.BadInput)
        End If
        Dim link As ExchangeLinkStringValue = input.LinkValue
        If ExchangeCircleLinkJoiner.IsLinkExpired(link, DateTimeOffset.UtcNow.ToUnixTimeSeconds()) Then
            Return New ExchangeKitCircleJoinResult(ExchangeKitCircleOutcome.Expired)
        End If
        Dim connRes As ExchangeConnectionStringResult = ExchangeConnectionString.Build(link.Endpoint, link.Fingerprint, "", link.Login)
        If Not connRes.Succeeded Then Return New ExchangeKitCircleJoinResult(ExchangeKitCircleOutcome.BadInput)
        Dim fmtRefusal As ExchangeConnectionStringResult = Nothing
        Dim connText As String = ExchangeConnectionString.Format(connRes.Value, fmtRefusal)
        If connText Is Nothing Then Return New ExchangeKitCircleJoinResult(ExchangeKitCircleOutcome.BadInput)
        Dim classified As ExchangeConnectInput = ExchangeConnectInput.Classify(connText)
        Dim ports As ExchangeConsumerPorts = ExchangeConsumerPortsFactory.Create()
        Dim existingByAccount As ExchangeEntry = ports.Entries.FindByAccount(link.Endpoint, link.Login, link.Fingerprint)
        Dim forceFresh As Boolean = (existingByAccount IsNot Nothing AndAlso
                                     (ports.Entries.CircleStoreFor(existingByAccount.Id).Exists() OrElse
                                      ports.Entries.RetiredDeviceIdsFor(link.Endpoint, link.Login, link.Fingerprint).Count > 0))
        Dim enrollRes As ExchangeConnectResult = Await ExchangeConnectFlow.RunClassifiedAsync(
            classified, link.Login, link.PairingCode, "", If(deviceName, String.Empty).Trim(), ports, confirmTrust, ct, True, forceFresh).ConfigureAwait(False)
        If enrollRes.Kind <> ExchangeConnectResultKind.Added OrElse enrollRes.Entry Is Nothing Then
            Return New ExchangeKitCircleJoinResult(ExchangeKitCircleOutcome.EnrollmentFailed,
                                                   refusalReason:=If(enrollRes.Refusal <> ExchangeRefusal.Unknown, ExchangeRefusals.WireName(enrollRes.Refusal),
                                                                     If(enrollRes.Kind = ExchangeConnectResultKind.Failed, enrollRes.Enroll.ToString(), enrollRes.Kind.ToString())))
        End If

        Dim entry As ExchangeEntry = enrollRes.Entry
        Dim entries As ExchangeEntryStore = ExchangeEntryStore.CreateDefault()
        Dim waiter As New TaskCompletionSource(Of ExchangeCircleQueuedBox)(TaskCreationOptions.RunContinuationsAsynchronously)
        SyncLock _circleGate
            _linkJoinWaiters(link.LinkId) = waiter
        End SyncLock
        Try
            Dim session As ExchangeEntrySession = ExchangeViewerHub.Instance().SessionFor(entry)
            Using lease As IDisposable = session.Lease()
                Dim live As ExchangeControlSession = Await WaitForCircleSessionAsync(session, 15000, ct).ConfigureAwait(False)
                If live Is Nothing OrElse Not live.OffersCircle() Then
                    Return New ExchangeKitCircleJoinResult(ExchangeKitCircleOutcome.NotOffered, entry.Id, entry.DeviceId)
                End If
                Dim scopeBytes As Byte() = Nothing
                If Not live.TryBuildCurrentCircleScope(scopeBytes) Then
                    Return New ExchangeKitCircleJoinResult(ExchangeKitCircleOutcome.BadInput, entry.Id, entry.DeviceId)
                End If
                Using ownKey As ExchangeDeviceKey = entries.DeviceKeysFor(entry.Id).TryLoad(entry.DeviceId)
                    If ownKey Is Nothing Then Return New ExchangeKitCircleJoinResult(ExchangeKitCircleOutcome.BadInput, entry.Id, entry.DeviceId)
                    Dim joinReq As ExchangeEnvelope = ExchangeCircleLinkJoiner.BuildJoinRequest(link, scopeBytes, entry.DeviceId, ownKey.PublicKey)
                    Dim reqReply As ExchangeEnvelope = Await live.RequestAsync(joinReq, {ExchangeEnvelopeTypes.CircleOk}, 10000, ct).ConfigureAwait(False)
                    If reqReply Is Nothing Then Return New ExchangeKitCircleJoinResult(ExchangeKitCircleOutcome.Offline, entry.Id, entry.DeviceId)
                    If reqReply.Is(ExchangeEnvelopeTypes.Refused) Then
                        Return New ExchangeKitCircleJoinResult(ExchangeKitCircleOutcome.Refused, entry.Id, entry.DeviceId,
                                                               refusalReason:=ExchangeRefusals.WireName(reqReply.Refusal()))
                    End If

                    Dim queuedBox As ExchangeCircleQueuedBox = Nothing
                    Dim deadline As Long = Environment.TickCount64 + 30000L
                    While Environment.TickCount64 < deadline AndAlso queuedBox Is Nothing
                        If waiter.Task.IsCompleted Then
                            queuedBox = Await waiter.Task.ConfigureAwait(False)
                            Exit While
                        End If
                        Dim listed As ExchangeCircleBoxListResult = Await live.ListAllCircleBoxesAsync(ct).ConfigureAwait(False)
                        If listed.Succeeded Then
                            queuedBox = listed.Records.FirstOrDefault(Function(b) b.Kind = ExchangeWire.CircleBoxKindJoin AndAlso String.Equals(b.ContextRef, link.LinkId, StringComparison.Ordinal))
                            If queuedBox IsNot Nothing Then Exit While
                        End If
                        Await Task.WhenAny(waiter.Task, Task.Delay(200, ct)).ConfigureAwait(False)
                    End While
                    If queuedBox Is Nothing Then Return New ExchangeKitCircleJoinResult(ExchangeKitCircleOutcome.TimedOut, entry.Id, entry.DeviceId)

                    Using done As ExchangeCircleJoinCompleteResult = Await ExchangeCircleLinkJoiner.CompleteOnSessionAsync(
                        live, link, queuedBox, scopeBytes, entry.DeviceId, ownKey,
                        entries.TrustStoreFor(entry.Id), entries.CircleStoreFor(entry.Id), ct, input.SourceFilePath).ConfigureAwait(False)
                        If done.Succeeded Then
                            AllowLocalJoin()
                            ResetKnownMembers(entry.Id, entries)
                            ResetRotationFor(entry.Id).TrustMember(link.InviterDeviceId, entries.CircleStoreFor(entry.Id))
                            ExchangeAccessModes.Viewer.SetLocally(RemoteControlAccessMode.Personal)
                            Await AutoSyncEntryFoldersInternalAsync(entry, session, live, ct).ConfigureAwait(False)
                            NotifyShareManagerAfterCircleJoin(entry, live)
                            RaiseChanged()
                            Return New ExchangeKitCircleJoinResult(ExchangeKitCircleOutcome.Ok, entry.Id, entry.DeviceId, done.State.CircleId, done.State.Epoch)
                        End If
                        Return New ExchangeKitCircleJoinResult(ExchangeKitCircleOutcome.BadBox, entry.Id, entry.DeviceId)
                    End Using
                End Using
            End Using
        Finally
            SyncLock _circleGate
                _linkJoinWaiters.Remove(link.LinkId)
            End SyncLock
        End Try
    End Function

    ''' <summary>One-act member removal (P14): sends `revoke` before `circle-box-put` and rotates circle secret to `epoch + 1`.</summary>
    Friend Async Function RemoveCircleMemberAsync(entryId As String, targetDeviceId As String, ct As CancellationToken) As Task(Of ExchangeKitCircleRotationResult)
        Dim entries As ExchangeEntryStore = ExchangeEntryStore.CreateDefault()
        Dim entry As ExchangeEntry = entries.Find(entryId)
        If entry Is Nothing Then Return New ExchangeKitCircleRotationResult(ExchangeKitCircleOutcome.NoCircleState)
        Dim session As ExchangeEntrySession = ExchangeViewerHub.Instance().SessionFor(entry)
        Using lease As IDisposable = session.Lease()
            Dim live As ExchangeControlSession = Await WaitForCircleSessionAsync(session, 10000, ct).ConfigureAwait(False)
            If live Is Nothing OrElse Not live.OffersCircle() Then
                Return New ExchangeKitCircleRotationResult(ExchangeKitCircleOutcome.NotOffered)
            End If
            Dim scopeBytes As Byte() = Nothing
            If Not live.TryBuildCurrentCircleScope(scopeBytes) Then
                Return New ExchangeKitCircleRotationResult(ExchangeKitCircleOutcome.BadInput)
            End If
            Using ownKey As ExchangeDeviceKey = entries.DeviceKeysFor(entry.Id).TryLoad(entry.DeviceId)
                If ownKey Is Nothing Then Return New ExchangeKitCircleRotationResult(ExchangeKitCircleOutcome.BadInput)
                Dim res As ExchangeCircleRotationResult = Await ExchangeCircleRotation.RemoveMemberAsync(
                    live, entries.CircleStoreFor(entry.Id), entries.TrustStoreFor(entry.Id),
                    entry.DeviceId, ownKey, scopeBytes, targetDeviceId, DateTimeOffset.UtcNow,
                    Function(newState, tok)
                        live.RefreshCircleRecipients()
                        RaiseChanged()
                        RaiseFoldersChanged()
                        Return Task.CompletedTask
                    End Function,
                    ct).ConfigureAwait(False)
                If res.Succeeded Then
                    If res.Outcome = ExchangeCircleRotationOutcome.RevokedWithoutRotation Then
                        RotationFor(entry.Id).UntrustMember(targetDeviceId)
                        ForgetKnownMember(entry.Id, targetDeviceId, entries)
                        live.RefreshCircleRecipients()
                        RaiseChanged()
                        RaiseFoldersChanged()
                        Return New ExchangeKitCircleRotationResult(ExchangeKitCircleOutcome.Ok, res.NewEpoch, 0, rotated:=False)
                    End If
                    RotationFor(entry.Id).UntrustMember(targetDeviceId, entries.CircleStoreFor(entry.Id))
                    ForgetKnownMember(entry.Id, targetDeviceId, entries)
                    RaiseChanged()
                    RaiseFoldersChanged()
                    Return New ExchangeKitCircleRotationResult(ExchangeKitCircleOutcome.Ok, res.NewEpoch, res.RecipientCount)
                End If
                Return New ExchangeKitCircleRotationResult(ExchangeKitCircleOutcome.Refused, res.NewEpoch, res.RecipientCount,
                                                           If(res.Refusal = ExchangeRefusal.Unknown, "", ExchangeRefusals.WireName(res.Refusal)))
            End Using
        End Using
    End Function

    ''' <summary>Removes an unlinked account device (rotating the circle secret when this device is in a circle,
    ''' otherwise revoking the device token on the server).</summary>
    Friend Async Function RemoveAccountDeviceAsync(entryId As String, targetDeviceId As String, ct As CancellationToken) As Task(Of Boolean)
        If String.IsNullOrEmpty(targetDeviceId) Then Return False
        Dim entries As ExchangeEntryStore = ExchangeEntryStore.CreateDefault()
        Dim entry As ExchangeEntry = entries.Find(entryId)
        If entry Is Nothing OrElse String.Equals(targetDeviceId, entry.DeviceId, StringComparison.Ordinal) Then Return False
        Dim session As ExchangeEntrySession = ExchangeViewerHub.Instance().SessionFor(entry)
        Using lease As IDisposable = session.Lease()
            Dim live As ExchangeControlSession = Await WaitForCircleSessionAsync(session, 10000, ct).ConfigureAwait(False)
            If live Is Nothing Then Return False
            Dim circleStore As IExchangeCircleStore = entries.CircleStoreFor(entry.Id)
            If circleStore IsNot Nothing AndAlso circleStore.Exists() AndAlso live.OffersCircle() Then
                Dim rot As ExchangeKitCircleRotationResult = Await RemoveCircleMemberAsync(entry.Id, targetDeviceId, ct).ConfigureAwait(False)
                If rot.Succeeded Then Return True
                If rot.Outcome <> ExchangeKitCircleOutcome.NoCircleState Then Return False
            End If
            Dim revoked As Boolean = Await live.RevokeAsync(targetDeviceId, ct).ConfigureAwait(False)
            If revoked Then
                ForgetKnownMember(entry.Id, targetDeviceId, entries)
                RaiseChanged()
                RaiseFoldersChanged()
            End If
            Return revoked
        End Using
    End Function

    ''' <summary>Revokes a batch of unlinked account devices grouped by entry, rotating each entry's circle at most once.</summary>
    Friend Async Function RemoveAccountDevicesBatchAsync(targets As IReadOnlyList(Of KeyValuePair(Of String, String)), ct As CancellationToken) As Task(Of Integer)
        If targets Is Nothing OrElse targets.Count = 0 Then Return 0
        Dim entries As ExchangeEntryStore = ExchangeEntryStore.CreateDefault()
        Dim total As Integer = 0
        For Each grp As IGrouping(Of String, KeyValuePair(Of String, String)) In targets.Where(Function(p) Not String.IsNullOrEmpty(p.Key) AndAlso Not String.IsNullOrEmpty(p.Value)).GroupBy(Function(p) p.Key, StringComparer.Ordinal)
            Dim entry As ExchangeEntry = entries.Find(grp.Key)
            If entry Is Nothing Then Continue For
            Dim deviceIds As List(Of String) = grp.Select(Function(p) p.Value).Where(Function(id) Not String.Equals(id, entry.DeviceId, StringComparison.Ordinal)).Distinct(StringComparer.Ordinal).ToList()
            If deviceIds.Count = 0 Then Continue For
            Dim session As ExchangeEntrySession = ExchangeViewerHub.Instance().SessionFor(entry)
            If session Is Nothing Then Continue For
            Using lease As IDisposable = session.Lease()
                Dim live As ExchangeControlSession = Await WaitForCircleSessionAsync(session, 10000, ct).ConfigureAwait(False)
                If live Is Nothing Then Continue For
                Dim scopeBytes As Byte() = Nothing
                live.TryBuildCurrentCircleScope(scopeBytes)
                Dim circleStore As IExchangeCircleStore = entries.CircleStoreFor(entry.Id)
                Dim trustStore As IExchangeSealedTrustStore = entries.TrustStoreFor(entry.Id)
                Using ownKey As ExchangeDeviceKey = entries.DeviceKeysFor(entry.Id).TryLoad(entry.DeviceId)
                    Dim removed As Integer = Await ExchangeCircleRotation.RemoveMembersBatchAsync(
                        live, circleStore, trustStore, entry.DeviceId, ownKey, scopeBytes, deviceIds, DateTimeOffset.UtcNow,
                        Function(newState, tok)
                            live.RefreshCircleRecipients()
                            RaiseChanged()
                            RaiseFoldersChanged()
                            Return Task.CompletedTask
                        End Function,
                        ct).ConfigureAwait(False)
                    If removed > 0 Then
                        For Each id As String In deviceIds
                            RotationFor(entry.Id).UntrustMember(id, circleStore)
                            ForgetKnownMember(entry.Id, id, entries)
                        Next
                        total += removed
                    End If
                End Using
            End Using
        Next
        If total > 0 Then
            RaiseChanged()
            RaiseFoldersChanged()
        End If
        Return total
    End Function

    ''' <summary>Whether the viewer is signed in to an account of its own; a guest entry is not one.</summary>
    Friend Shared Function HasOwnAccount() As Boolean
        Return ExchangeEntryStore.CreateDefault().Load().Any(Function(e) e IsNot Nothing AndAlso Not e.IsGuest)
    End Function

    ''' <summary>One "Open files" context per linked computer of the person, in directory order (FMSWIN-1460). Each holds a session
    ''' lease: dispose all of them.</summary>
    Friend Async Function ReadLinkedFoldersAsync(ct As CancellationToken) As Task(Of List(Of KeyValuePair(Of String, ViewerPeerContext)))
        Dim result As New List(Of KeyValuePair(Of String, ViewerPeerContext))()
        Dim store As ExchangeEntryStore = ExchangeEntryStore.CreateDefault()
        Dim complete As Boolean = False
        Try
            For Each entry As ExchangeEntry In store.Load()
                If entry Is Nothing OrElse entry.IsGuest Then Continue For
                Dim session As ExchangeEntrySession = ExchangeViewerHub.Instance().SessionFor(entry)
                If session Is Nothing Then Continue For
                Using session.Lease()
                    Dim live As ExchangeControlSession = Await WaitForCircleSessionAsync(session, 10000, ct)
                    If live Is Nothing Then Continue For
                    Dim dir As ExchangeAgentDirectoryResult = Await New ExchangeEntryApi(session).GetDirectoryAsync(-1, 0, ct)
                    If Not dir.Reply.IsOk Then Continue For
                    Dim members As IReadOnlyList(Of ViewerMyDeviceItem)
                    Dim state As ExchangeCircleState = Nothing
                    store.CircleStoreFor(entry.Id).TryLoad(state)
                    Try
                        Dim scopeBytes As Byte() = Nothing
                        live.TryBuildCurrentCircleScope(scopeBytes)
                        members = ViewerCircleModel.ClassifySnapshot(entry.Id, dir.Snapshot, entry.DeviceId, state, scopeBytes,
                            store.TrustStoreFor(entry.Id), live.OffersCircle(), ExchangeAccessModes.Viewer.Mode).LinkedMembers
                    Finally
                        state?.Dispose()
                    End Try
                    For Each member As ViewerMyDeviceItem In members
                        Dim rawComputer As String = If(String.IsNullOrWhiteSpace(member.DeviceName), member.DisplayLabel(), member.DeviceName)
                        result.Add(New KeyValuePair(Of String, ViewerPeerContext)(MyDevicesListModel.ComputerName(rawComputer),
                            Await ReadPeerFoldersAsync(entry.Id, member.DeviceId, ct)))
                    Next
                End Using
            Next
            complete = True
        Finally
            ' a failure part way gives back the leases already taken
            If Not complete Then result.ForEach(Sub(p) p.Value.Dispose())
        End Try
        Return result
    End Function

    ''' <summary>Everything "Open files" needs about one computer of the person (FMSWIN-1451). With no <paramref name="entryId"/> the entry
    ''' whose directory holds <paramref name="peerDeviceId"/> is found here. The result holds the session lease: dispose it.</summary>
    Friend Async Function ReadPeerFoldersAsync(entryId As String, peerDeviceId As String, ct As CancellationToken) As Task(Of ViewerPeerContext)
        ' FMSWIN-1447: only the command road comes with no entry, and a viewer the Share Manager has just started may still be
        ' joining that account over the same-PC pipe. Asking before it is done would answer "sign in" to a signed-in person.
        If String.IsNullOrEmpty(entryId) Then
            Await TryAutoJoinSamePcAsync(ct)
            While Volatile.Read(_autoJoinInFlight) = 1
                Await Task.Delay(200, ct)
            End While
        End If
        Dim entries As ExchangeEntryStore = ExchangeEntryStore.CreateDefault()
        Dim candidates As List(Of ExchangeEntry) = entries.Load().Where(
            Function(e) e IsNot Nothing AndAlso
                        If(String.IsNullOrEmpty(entryId), Not e.IsGuest, String.Equals(e.Id, entryId, StringComparison.Ordinal))).ToList()
        Dim unread As ViewerPeerContext = Nothing
        Dim anyRead As Boolean = False

        For Each entry As ExchangeEntry In candidates
            If String.IsNullOrEmpty(peerDeviceId) Then Exit For
            Dim session As ExchangeEntrySession = ExchangeViewerHub.Instance().SessionFor(entry)
            If session Is Nothing Then Continue For
            Dim lease As IDisposable = session.Lease()
            Dim handedOff As Boolean = False
            Try
                Dim snapshot As ExchangeDirectorySnapshot = Nothing
                Dim api As New ExchangeEntryApi(session)
                Dim live As ExchangeControlSession = Await WaitForCircleSessionAsync(session, 10000, ct).ConfigureAwait(False)
                If live IsNot Nothing Then
                    Dim dir As ExchangeAgentDirectoryResult = Await api.GetDirectoryAsync(-1, 0, ct).ConfigureAwait(False)
                    If dir.Reply.IsOk Then snapshot = dir.Snapshot
                End If
                Dim dev As ExchangeDeviceRecord = snapshot?.Devices.FirstOrDefault(
                    Function(d) d IsNot Nothing AndAlso String.Equals(d.DeviceId, peerDeviceId, StringComparison.Ordinal))
                ' FMSWIN-1452: a command may name the computer instead; an ambiguous name finds nothing.
                If dev Is Nothing AndAlso snapshot IsNot Nothing Then
                    Dim named As List(Of ExchangeDeviceRecord) = snapshot.Devices.Where(
                        Function(d) d IsNot Nothing AndAlso String.Equals(d.DeviceName, peerDeviceId, StringComparison.OrdinalIgnoreCase)).ToList()
                    If named.Count = 1 Then dev = named(0)
                End If
                Dim deviceId As String = If(dev Is Nothing, peerDeviceId, dev.DeviceId)
                If snapshot IsNot Nothing Then anyRead = True

                Dim attached As List(Of ResourceDescriptor) = ResourceRegistry.Load().Where(
                    Function(r) ResourceOrigin.IsExchange(r) AndAlso
                                String.Equals(r.ExchangeEntryId, entry.Id, StringComparison.Ordinal) AndAlso
                                String.Equals(r.ExchangeDeviceId, deviceId, StringComparison.Ordinal)).ToList()
                If dev Is Nothing AndAlso attached.Count = 0 Then Continue For

                Dim online As Boolean = dev IsNot Nothing AndAlso dev.IsOnline
                Dim records As New Dictionary(Of String, ExchangeResourceRecord)(StringComparer.Ordinal)
                Dim rows As New List(Of ViewerPeerFolderRow)()
                If dev IsNot Nothing Then
                    For Each rec As ExchangeResourceRecord In snapshot.Resources
                        If rec Is Nothing OrElse Not String.Equals(rec.DeviceId, deviceId, StringComparison.Ordinal) Then Continue For
                        records(rec.ResourceId) = rec
                        rows.Add(New ViewerPeerFolderRow(rec.ResourceId, rec.Name, rec.IsProtected, rec.IsSupportedKind, rec.CanAuthorize,
                                                         ResourceOrigin.FindByExchangeId(attached, rec.ResourceId, entry.Id) IsNot Nothing))
                    Next
                End If
                ' a folder the directory no longer lists still opens while the computer cannot say anything newer
                If Not online Then
                    For Each kept As ResourceDescriptor In attached
                        If records.ContainsKey(kept.ExchangeResourceId) Then Continue For
                        rows.Add(New ViewerPeerFolderRow(kept.ExchangeResourceId, kept.DisplayName, kept.PinRequired, True, True, True))
                    Next
                End If

                Dim rawName As String = If(dev Is Nothing, attached(0).ExchangeDeviceName, dev.DeviceName)
                Dim name As String = MyDevicesListModel.ComputerName(rawName)
                If String.IsNullOrEmpty(name) Then name = ExchangeResourceText.SectionTitle()
                Dim context As New ViewerPeerContext(
                    name, entry.Id,
                    ViewerPeerFolderPolicy.Decide(dev IsNot Nothing, online, dev IsNot Nothing AndAlso dev.IsSharePaused, rows),
                    records, ExchangeSync.CreateFor(entry, api), session.SignInCuresMissingAccess, lease,
                    deviceId:=deviceId)
                handedOff = True
                If dev IsNot Nothing Then
                    unread?.Dispose()
                    Return context
                End If
                If unread Is Nothing Then unread = context Else context.Dispose()
            Finally
                If Not handedOff Then lease.Dispose()
            End Try
        Next

        If unread IsNot Nothing Then Return unread
        Return New ViewerPeerContext(
            ExchangeResourceText.SectionTitle(), String.Empty,
            ViewerPeerFolderPolicy.Decide(anyRead, False, False, Nothing),
            New Dictionary(Of String, ExchangeResourceRecord)(StringComparer.Ordinal), Nothing, False, Nothing)
    End Function

    Friend Sub NotifyPeerFolderAttached()
        RaiseFoldersChanged()
    End Sub

    ''' <summary>Silently repairs fallen-out viewer circle state from a running linked same-PC sibling.</summary>
    Friend Async Function TryAutoRepairEntryFromSamePcAsync(entry As ExchangeEntry,
                                                            session As ExchangeControlSession,
                                                            ct As CancellationToken) As Task(Of ExchangeCircleLocalRepairResult)
        If Not ExchangeFeatures.IsEnabled() OrElse MultiWindowPolicy.IsSecondaryInstance() OrElse _undoneInRun Then
            Return New ExchangeCircleLocalRepairResult(ExchangeCircleLocalRepairOutcome.NotFallenOut)
        End If
        If entry Is Nothing OrElse entry.IsGuest OrElse session Is Nothing OrElse
           Not session.OffersCircle() OrElse Not session.Model.HasSnapshot Then
            Return New ExchangeCircleLocalRepairResult(ExchangeCircleLocalRepairOutcome.NotFallenOut)
        End If
        Dim scopeBytes As Byte() = Nothing
        If Not session.TryBuildCurrentCircleScope(scopeBytes) Then
            Return New ExchangeCircleLocalRepairResult(ExchangeCircleLocalRepairOutcome.NotFallenOut)
        End If
        Dim entries As ExchangeEntryStore = ExchangeEntryStore.CreateDefault()
        Dim circleStore As IExchangeCircleStore = entries.CircleStoreFor(entry.Id)
        Dim trustStore As IExchangeSealedTrustStore = entries.TrustStoreFor(entry.Id)
        If IsEntryBehind(entry, session) Then
            EnforceBehindGuardsForEntry(entry.Id)
        End If
        Using ownKey As ExchangeDeviceKey = entries.DeviceKeysFor(entry.Id).TryLoad(entry.DeviceId)
            If ownKey Is Nothing Then
                Return New ExchangeCircleLocalRepairResult(ExchangeCircleLocalRepairOutcome.NotFallenOut)
            End If
            Dim candidatePipes As String() = ResolveHandoverCandidatePipes()
            Dim res As ExchangeCircleLocalRepairResult = Await ExchangeCircleLocalRepair.TryAutoRepairFromPipesAsync(
                session, circleStore, trustStore, RotationFor(entry.Id), RepairPacerFor(entry.Id),
                entry.DeviceId, ownKey, scopeBytes, DateTimeOffset.UtcNow,
                Function(newState, tok)
                    session.RefreshCircleRecipients()
                    RaiseChanged()
                    RaiseFoldersChanged()
                    Return Task.CompletedTask
                End Function,
                ct,
                pipeNames:=candidatePipes,
                onRepairedResetProcessor:=Function()
                                              ResetKnownMembers(entry.Id, entries)
                                              Return ResetRotationFor(entry.Id)
                                          End Function).ConfigureAwait(False)
            If res.Outcome = ExchangeCircleLocalRepairOutcome.Repaired Then
                AppFileLogger.WriteLine("Viewer circle: repaired via same-PC sibling")
            ElseIf res.Outcome = ExchangeCircleLocalRepairOutcome.Refused AndAlso
                   String.Equals(res.ErrorToken, ExchangeCircleLocalPipe.ErrorRemoved, StringComparison.OrdinalIgnoreCase) Then
                Try : entries.RememberRetiredDeviceId(entry) : Catch : End Try
                RaiseChanged()
                AppFileLogger.WriteLine("Viewer circle: local repair stopped because this device was removed")
            End If
            Return res
        End Using
    End Function

    Friend Sub RefreshCircleTrustFromSession(entryId As String, session As ExchangeControlSession)
        If String.IsNullOrEmpty(entryId) OrElse session Is Nothing OrElse Not session.Model.HasSnapshot Then Return
        Dim entries As ExchangeEntryStore = ExchangeEntryStore.CreateDefault()
        Dim entry As ExchangeEntry = entries.Find(entryId)
        If entry Is Nothing OrElse entry.IsGuest Then Return
        Dim circleStore As IExchangeCircleStore = entries.CircleStoreFor(entry.Id)
        If circleStore Is Nothing OrElse Not circleStore.Exists() Then Return
        Dim state As ExchangeCircleState = Nothing
        If Not circleStore.TryLoad(state) OrElse state Is Nothing Then Return
        Dim triggerRepair As Boolean = False
        Using state
            Dim scopeBytes As Byte() = Nothing
            If session.TryBuildCurrentCircleScope(scopeBytes) Then
                Dim trust As IExchangeSealedTrustStore = entries.TrustStoreFor(entry.Id)
                Dim priorTrusted As IReadOnlyList(Of String) = If(state.TrustedMemberIds, Array.Empty(Of String)())
                Dim healed As IReadOnlyList(Of String) = RotationFor(entry.Id).RefreshTrustedMembersAndHeal(
                    state, scopeBytes, session.Model.Snapshot(), entry.DeviceId, trust, circleStore)
                Dim activeState As ExchangeCircleState = state
                Dim reloadedHealed As ExchangeCircleState = Nothing
                If healed.Count > 0 Then
                    For Each hId As String In healed
                        session.NotifyCircleMemberHealed(hId)
                    Next
                    If circleStore.TryLoad(reloadedHealed) AndAlso reloadedHealed IsNot Nothing Then
                        activeState = reloadedHealed
                    End If
                End If
                Try
                    If ExchangeAccessModes.Viewer.Mode = RemoteControlAccessMode.Personal Then
                        ObserveDirectoryJoinNotice(entry, session.Model.Snapshot(), activeState, scopeBytes, trust, session.OffersCircle(), entries, priorTrusted)
                    End If
                    If session.OffersCircle() Then
                        Dim check As ExchangeCircleFallenOutCheck = ExchangeCircleLocalRepair.CheckFallenOut(
                            activeState, scopeBytes, session.Model.Snapshot(), entry.DeviceId, trust)
                        If check.IsFallenOut Then
                            EnforceBehindGuardsForEntry(entry.Id)
                            If Not MultiWindowPolicy.IsSecondaryInstance() AndAlso Not _undoneInRun AndAlso RepairPacerFor(entry.Id).CanAttemptNow(activeState.CircleId, activeState.Epoch) Then
                                triggerRepair = True
                            End If
                        End If
                    End If
                Finally
                    reloadedHealed?.Dispose()
                End Try
            End If
        End Using
        If triggerRepair Then
            Dim capturedEntry As ExchangeEntry = entry
            Dim unused As Task = Task.Run(Async Function()
                                              Dim rep As ExchangeCircleLocalRepairResult = Await TryAutoRepairEntryFromSamePcAsync(capturedEntry, session, CancellationToken.None).ConfigureAwait(False)
                                              If rep.Succeeded AndAlso ExchangeAccessModes.Viewer.Mode = RemoteControlAccessMode.Personal Then
                                                  Await AutoSyncEntryFoldersAsync(capturedEntry, CancellationToken.None).ConfigureAwait(False)
                                              End If
                                          End Function)
        End If
    End Sub

    Private Async Function ProcessPickedUpBoxesAsync(session As ExchangeControlSession,
                                                     boxes As IReadOnlyList(Of ExchangeCircleQueuedBox),
                                                     ct As CancellationToken) As Task
        If session Is Nothing OrElse boxes Is Nothing OrElse boxes.Count = 0 Then Return
        Dim ownId As String = session.Sealed.OwnDeviceId
        Dim entries As ExchangeEntryStore = ExchangeEntryStore.CreateDefault()
        Dim entry As ExchangeEntry = entries.Load().FirstOrDefault(Function(e) String.Equals(e.DeviceId, ownId, StringComparison.Ordinal))
        If entry Is Nothing Then Return

        Dim secretBoxes As New List(Of ExchangeCircleQueuedBox)()
        For Each box As ExchangeCircleQueuedBox In boxes
            If box.Kind = ExchangeWire.CircleBoxKindJoin Then
                Dim waiter As TaskCompletionSource(Of ExchangeCircleQueuedBox) = Nothing
                SyncLock _circleGate
                    _linkJoinWaiters.TryGetValue(box.ContextRef, waiter)
                End SyncLock
                If waiter IsNot Nothing Then waiter.TrySetResult(box)
            ElseIf box.Kind = ExchangeWire.CircleBoxKindSecret Then
                secretBoxes.Add(box)
            End If
        Next

        If secretBoxes.Count > 0 AndAlso session.Model.HasSnapshot Then
            Dim circleStore As IExchangeCircleStore = entries.CircleStoreFor(entry.Id)
            If circleStore.Exists() Then
                Dim scopeBytes As Byte() = Nothing
                If session.TryBuildCurrentCircleScope(scopeBytes) Then
                    Using ownKey As ExchangeDeviceKey = entries.DeviceKeysFor(entry.Id).TryLoad(entry.DeviceId)
                        If ownKey IsNot Nothing Then
                            Dim pickup As ExchangeCirclePickupResult = Await RotationFor(entry.Id).ProcessPendingBoxesAsync(
                                secretBoxes, session, circleStore, entries.TrustStoreFor(entry.Id),
                                entry.DeviceId, ownKey, scopeBytes, DateTimeOffset.UtcNow,
                                Function(newState, tok)
                                    session.RefreshCircleRecipients()
                                    RaiseChanged()
                                    RaiseFoldersChanged()
                                    Return Task.CompletedTask
                                End Function,
                                ct).ConfigureAwait(False)
                            If pickup.HasRetryableUntrustedSender Then
                                session.MarkCircleBoxRetryPending()
                            End If
                            If pickup.StateChanged Then
                                session.RefreshCircleRecipients()
                                RaiseChanged()
                                RaiseFoldersChanged()
                            End If
                            Dim afterState As ExchangeCircleState = Nothing
                            If circleStore.TryLoad(afterState) AndAlso afterState IsNot Nothing Then
                                Dim needsRepair As Boolean = False
                                Using afterState
                                    Dim check As ExchangeCircleFallenOutCheck = ExchangeCircleLocalRepair.CheckFallenOut(
                                        afterState, scopeBytes, session.Model.Snapshot(), entry.DeviceId, entries.TrustStoreFor(entry.Id))
                                    If check.IsFallenOut Then
                                        EnforceBehindGuardsForEntry(entry.Id)
                                        needsRepair = RepairPacerFor(entry.Id).CanAttemptNow(afterState.CircleId, afterState.Epoch)
                                    End If
                                End Using
                                If needsRepair Then
                                    Await TryAutoRepairEntryFromSamePcAsync(entry, session, ct).ConfigureAwait(False)
                                End If
                            End If
                        End If
                    End Using
                End If
            End If
        End If
    End Function

    Friend Sub DisposeLinkInvite(invite As ViewerLinkInviteSession)
        If invite Is Nothing Then Return
        SyncLock _circleGate
            Dim existing As ViewerLinkInviteSession = Nothing
            If _linkInvites.TryGetValue(invite.LinkId, existing) AndAlso Object.ReferenceEquals(existing, invite) Then
                _linkInvites.Remove(invite.LinkId)
            End If
        End SyncLock
        invite.Dispose()
    End Sub

    Private Async Function HandleIncomingJoinRequestAsync(entryId As String,
                                                          session As ExchangeControlSession,
                                                          message As ExchangeEnvelope) As Task
        Dim linkId As String = message.Text("linkId")
        Dim joinerId As String = message.Text("fromDeviceId")
        Dim proof As String = message.Text("proof")
        Dim invite As ViewerLinkInviteSession = Nothing
        SyncLock _circleGate
            _linkInvites.TryGetValue(linkId, invite)
        End SyncLock
        If invite Is Nothing OrElse String.IsNullOrEmpty(joinerId) Then Return
        invite.MarkJoinRequestSeen()

        Dim entries As ExchangeEntryStore = ExchangeEntryStore.CreateDefault()
        Dim entry As ExchangeEntry = entries.Find(entryId)
        If entry IsNot Nothing AndAlso IsEntryBehind(entry, session) Then
            invite.ReportUsageOutcome(LinkInviteUsageOutcome.Failed())
            EnforceBehindGuardsForEntry(entryId)
            Return
        End If
        Dim joinerRec As ExchangeDeviceRecord = Nothing
        Dim waitUntil As Long = Environment.TickCount64 + 5000L
        While Environment.TickCount64 < waitUntil
            Dim snap As ExchangeDirectorySnapshot = session.Model.Snapshot()
            If snap IsNot Nothing Then
                joinerRec = snap.Devices.FirstOrDefault(Function(d) d IsNot Nothing AndAlso String.Equals(d.DeviceId, joinerId, StringComparison.Ordinal))
                If joinerRec IsNot Nothing Then Exit While
            End If
            Await Task.Delay(100, CancellationToken.None).ConfigureAwait(False)
        End While
        If joinerRec Is Nothing Then
            invite.ReportUsageOutcome(LinkInviteUsageOutcome.Failed())
            Return
        End If
        If entry IsNot Nothing AndAlso IsEntryBehind(entry, session) Then
            invite.ReportUsageOutcome(LinkInviteUsageOutcome.Failed())
            EnforceBehindGuardsForEntry(entryId)
            Return
        End If

        Dim state As ExchangeCircleState = Nothing
        If Not entries.CircleStoreFor(entryId).TryLoad(state) OrElse state Is Nothing Then
            invite.ReportUsageOutcome(LinkInviteUsageOutcome.Failed())
            Return
        End If
        Dim confirmedCircleId As String = String.Empty
        Dim fallbackName As String = joinerRec.DeviceName
        Dim putSucceeded As Boolean = False
        Using state
            confirmedCircleId = state.CircleId
            Using ownKey As ExchangeDeviceKey = entries.DeviceKeysFor(entryId).TryLoad(session.Sealed.OwnDeviceId)
                If ownKey Is Nothing Then
                    invite.ReportUsageOutcome(LinkInviteUsageOutcome.Failed())
                    Return
                End If
                Dim res As ExchangeCircleLinkInviterResult = invite.Inviter.HandleJoinRequest(
                    joinerId, linkId, proof, joinerRec, state, ownKey, entries.TrustStoreFor(entryId))
                If Not res.Succeeded OrElse res.BoxPutEnvelope Is Nothing Then
                    invite.ReportUsageOutcome(LinkInviteUsageOutcome.Failed())
                    Return
                End If
                Dim reply As ExchangeEnvelope = Await session.RequestAsync(
                    res.BoxPutEnvelope, {ExchangeEnvelopeTypes.CircleOk}, 10000, CancellationToken.None).ConfigureAwait(False)
                If reply IsNot Nothing AndAlso reply.Is(ExchangeEnvelopeTypes.CircleOk) Then
                    putSucceeded = True
                    RotationFor(entryId).LiftRemovedAndTrustMember(joinerId, entries.CircleStoreFor(entryId))
                    session.NotifyCircleMemberHealed(joinerId)
                    RaiseChanged()
                Else
                    invite.ReportUsageOutcome(LinkInviteUsageOutcome.Failed())
                    Return
                End If
            End Using
        End Using
        If putSucceeded Then
            Dim outcome As LinkInviteUsageOutcome = Await LinkScreenDialogs.WaitForCircleDeviceConfirmAsync(
                session, joinerId, confirmedCircleId, fallbackName,
                Function() invite.IsDisposed OrElse invite.IsUsageCompleted).ConfigureAwait(False)
            invite.ReportUsageOutcome(outcome)
            DisposeLinkInvite(invite)
        End If
    End Function

    Private Shared Async Function WaitForCircleSessionAsync(session As ExchangeEntrySession,
                                                            timeoutMs As Integer,
                                                            ct As CancellationToken) As Task(Of ExchangeControlSession)
        Dim deadline As Long = Environment.TickCount64 + Math.Max(500, timeoutMs)
        While Environment.TickCount64 < deadline AndAlso Not ct.IsCancellationRequested
            Dim live As ExchangeControlSession = session.LiveControlSession()
            If live IsNot Nothing AndAlso live.State = ExchangeAgentState.Online AndAlso live.Model.HasSnapshot Then
                Return live
            End If
            Await Task.Delay(150, ct).ConfigureAwait(False)
        End While
        Return Nothing
    End Function

    Private NotInheritable Class CircleSessionHooks
        Implements IExchangeSessionHooks

        Private ReadOnly _owner As ViewerCircleRuntime
        Private ReadOnly _entryId As String
        Private ReadOnly _inner As IExchangeSessionHooks

        Friend Sub New(owner As ViewerCircleRuntime, entryId As String, inner As IExchangeSessionHooks)
            _owner = owner
            _entryId = entryId
            _inner = inner
        End Sub

        Public Async Function OnWelcomeAsync(session As ExchangeControlSession, ct As CancellationToken) As Task Implements IExchangeSessionHooks.OnWelcomeAsync
            If session IsNot Nothing Then
                RemoveHandler session.DirectoryChanged, AddressOf OnDirectoryChanged
                AddHandler session.DirectoryChanged, AddressOf OnDirectoryChanged
            End If
            If _inner IsNot Nothing Then
                Await _inner.OnWelcomeAsync(session, ct).ConfigureAwait(False)
            End If
            If session IsNot Nothing AndAlso session.OffersCircle() Then
                _owner.RefreshCircleTrustFromSession(_entryId, session)
                Dim entryStore As ExchangeEntryStore = ExchangeEntryStore.CreateDefault()
                If entryStore.CircleStoreFor(_entryId).Exists() Then
                    Dim entry As ExchangeEntry = entryStore.Find(_entryId)
                    If entry IsNot Nothing AndAlso Not entry.IsGuest Then
                        _owner.EnsureViewerLocalHandoverServerStarted(entry, session)
                        If ExchangeAccessModes.Viewer.Mode = RemoteControlAccessMode.Personal Then
                            Dim entrySession As ExchangeEntrySession = ExchangeViewerHub.Current()?.TryGetSession(_entryId)
                            If entrySession IsNot Nothing Then
                                Dim unused As Task = Task.Run(Function() _owner.AutoSyncEntryFoldersInternalAsync(entry, entrySession, session, CancellationToken.None))
                            End If
                        End If
                    End If
                End If
            End If
        End Function

        Private Sub OnDirectoryChanged(sender As Object, e As EventArgs)
            Dim session As ExchangeControlSession = TryCast(sender, ExchangeControlSession)
            If session IsNot Nothing AndAlso session.OffersCircle() Then
                _owner.RefreshCircleTrustFromSession(_entryId, session)
            End If
        End Sub

        Public Sub OnMessage(session As ExchangeControlSession, message As ExchangeEnvelope) Implements IExchangeSessionHooks.OnMessage
            If message IsNot Nothing AndAlso message.Is(ExchangeEnvelopeTypes.CircleJoinRequest) Then
                Dim unused As Task = Task.Run(Function() _owner.HandleIncomingJoinRequestAsync(_entryId, session, message))
                Return
            End If
            _inner?.OnMessage(session, message)
        End Sub

    End Class

    Private NotInheritable Class DelegateDisposable
        Implements IDisposable
        Private _dispose As Action
        Friend Sub New(dispose As Action)
            _dispose = dispose
        End Sub
        Public Sub Dispose() Implements IDisposable.Dispose
            Interlocked.Exchange(_dispose, Nothing)?.Invoke()
        End Sub
    End Class

End Class
#End If
