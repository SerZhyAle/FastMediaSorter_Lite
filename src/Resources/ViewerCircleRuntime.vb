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
    Private _disposed As Integer

    Friend Sub New(entryId As String,
                   lease As IDisposable,
                   inviter As ExchangeCircleLinkInviter,
                   linkValue As ExchangeLinkStringValue,
                   linkText As String)
        Me.EntryId = If(entryId, String.Empty)
        _lease = lease
        Me.Inviter = inviter
        Me.LinkValue = linkValue
        Me.LinkId = If(linkValue?.LinkId, String.Empty)
        Me.LinkText = If(linkText, String.Empty)
        Me.ExpiresAtUnix = If(linkValue Is Nothing, 0L, linkValue.ExpiresAtUnix)
    End Sub

    Friend ReadOnly Property ExpiresUtc As DateTime?
        Get
            If ExpiresAtUnix <= 0L Then Return Nothing
            Return DateTimeOffset.FromUnixTimeSeconds(ExpiresAtUnix).UtcDateTime
        End Get
    End Property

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

Friend NotInheritable Class ViewerCircleRuntime

    Private Shared ReadOnly Gate As New Object()
    Private Shared _current As ViewerCircleRuntime

    Private ReadOnly _circleGate As New Object()
    Private ReadOnly _rotations As New Dictionary(Of String, ExchangeCircleRotationProcessor)(StringComparer.Ordinal)
    Private ReadOnly _linkInvites As New Dictionary(Of String, ViewerLinkInviteSession)(StringComparer.Ordinal)
    Private ReadOnly _linkJoinWaiters As New Dictionary(Of String, TaskCompletionSource(Of ExchangeCircleQueuedBox))(StringComparer.Ordinal)
    Private ReadOnly _noticeCoalescer As New ViewerJoinNoticeCoalescer()
    Private _undoneInRun As Boolean
    Private _autoJoinInFlight As Integer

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
        Dim store As ExchangeEntryStore = ExchangeEntryStore.CreateDefault()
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
            Dim offersCircle As Boolean = live IsNot Nothing AndAlso live.OffersCircle()
            Dim state As ExchangeCircleState = Nothing
            store.CircleStoreFor(entry.Id).TryLoad(state)
            Try
                Dim scopeBytes As Byte() = Nothing
                If live IsNot Nothing Then live.TryBuildCurrentCircleScope(scopeBytes)
                perEntry.Add(ViewerCircleModel.ClassifySnapshot(
                    entry.Id, snap, entry.DeviceId, state, scopeBytes,
                    store.TrustStoreFor(entry.Id), offersCircle, mode))
            Finally
                state?.Dispose()
            End Try
        Next
        Return ViewerCircleModel.MergeSnapshots(entries.Count, mode, perEntry)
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

    ''' <summary>Automatic same-PC sibling join over same-user Windows named pipe (`method: "local"`, DEVICE-EXCHANGE 1.43 P6).
    ''' Completely dormant when Share Manager is not running or not linked.</summary>
    Friend Async Function TryAutoJoinSamePcAsync(ct As CancellationToken) As Task(Of Boolean)
        If Not ExchangeFeatures.IsEnabled() OrElse MultiWindowPolicy.IsSecondaryInstance() Then Return False
        If _undoneInRun OrElse HasAnyActiveCircle() Then Return False
        If Interlocked.CompareExchange(_autoJoinInFlight, 1, 0) <> 0 Then Return False
        Try
            Dim ipc As New ExchangeCircleLocalHandoverClient(connectTimeoutMs:=400)
            Dim entries As ExchangeEntryStore = ExchangeEntryStore.CreateDefault()
            Dim entry As ExchangeEntry = Nothing
            Using infoRes As ExchangeCircleLocalEnrollResult = Await ipc.RequestEnrollInfoAsync(ct).ConfigureAwait(False)
                If Not infoRes.Succeeded Then Return False
                Dim info As ExchangeCircleLocalEnrollInfo = infoRes.Info
                entry = entries.Load().FirstOrDefault(
                    Function(e) e IsNot Nothing AndAlso Not e.IsGuest AndAlso
                                String.Equals(e.Server, info.Endpoint, StringComparison.OrdinalIgnoreCase) AndAlso
                                String.Equals(e.Login, info.Login, StringComparison.Ordinal) AndAlso
                                entries.TokenStoreFor(e.Id).Exists())
                If entry Is Nothing Then
                    Dim connRes As ExchangeConnectionStringResult = ExchangeConnectionString.Build(info.Endpoint, info.Fingerprint, "", info.Login)
                    If Not connRes.Succeeded Then Return False
                    Dim fmtRefusal As ExchangeConnectionStringResult = Nothing
                    Dim connText As String = ExchangeConnectionString.Format(connRes.Value, fmtRefusal)
                    If connText Is Nothing Then Return False
                    Dim classified As ExchangeConnectInput = ExchangeConnectInput.Classify(connText)
                    Dim ports As ExchangeConsumerPorts = ExchangeConsumerPortsFactory.Create()
                    Dim enrolled As ExchangeConnectResult = Await ExchangeConnectFlow.RunClassifiedAsync(
                        classified, info.Login, info.PairingCode, "", "", ports,
                        confirmTrust:=Function(s, fp) String.IsNullOrEmpty(info.Fingerprint) OrElse String.Equals(fp, info.Fingerprint, StringComparison.Ordinal),
                        ct:=ct, usePairingCode:=True).ConfigureAwait(False)
                    If enrolled.Kind <> ExchangeConnectResultKind.Added OrElse enrolled.Entry Is Nothing Then
                        AppFileLogger.WriteLine("Viewer circle: local sibling enroll skipped")
                        Return False
                    End If
                    entry = enrolled.Entry
                End If
            End Using

            Dim session As ExchangeEntrySession = ExchangeViewerHub.Instance().SessionFor(entry)
            If session Is Nothing Then Return False
            Using lease As IDisposable = session.Lease()
                Dim live As ExchangeControlSession = Await WaitForCircleSessionAsync(session, 10000, ct).ConfigureAwait(False)
                If live Is Nothing Then Return False
                Dim scopeBytes As Byte() = Nothing
                If Not live.TryBuildCurrentCircleScope(scopeBytes) Then Return False
                Using ownKey As ExchangeDeviceKey = entries.DeviceKeysFor(entry.Id).TryLoad(entry.DeviceId)
                    If ownKey Is Nothing Then Return False
                    Dim joinRes As ExchangeCircleLocalJoinResult = Await ipc.RequestLocalJoinAsync(
                        entry.DeviceId, ownKey.Kem,
                        {ExchangeCircleConstants.CapabilityE2e, ExchangeCircleConstants.CapabilityCircle},
                        Encoding.UTF8.GetString(scopeBytes), ct).ConfigureAwait(False)
                    If Not joinRes.Succeeded Then Return False
                    Using done As ExchangeCircleJoinCompleteResult = Await ExchangeCircleLocalHandoverClient.CompleteLocalJoinOnSessionAsync(
                        live, joinRes.Reply, scopeBytes, entry.DeviceId, ownKey,
                        entries.TrustStoreFor(entry.Id), entries.CircleStoreFor(entry.Id), ct).ConfigureAwait(False)
                        If Not done.Succeeded Then Return False
                        RotationFor(entry.Id).TrustMember(joinRes.Reply.InviterDeviceId)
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

    ''' <summary>Undo for automatic same-PC sibling join: rotates circle secret to E+1 excluding self, deletes local circle state,
    ''' revokes self, and switches viewer back to `strict` mode.</summary>
    Friend Async Function UndoSamePcJoinAsync(entryId As String, ct As CancellationToken) As Task(Of Boolean)
        _undoneInRun = True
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
        End Using
        ExchangeAccessModes.Viewer.SetLocally(RemoteControlAccessMode.Strict)
        _noticeCoalescer.Reset(entry.Id)
        If undone Then
            ExchangeViewerHub.Instance().Forget(entry.Id)
            entries.Remove(entry.Id)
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
        Using state
            Dim scopeBytes As Byte() = Nothing
            If Not live.TryBuildCurrentCircleScope(scopeBytes) Then Return 0
            Dim api As New ExchangeEntryApi(session)
            Dim dir As ExchangeAgentDirectoryResult = Await api.GetDirectoryAsync(-1, 0, ct).ConfigureAwait(False)
            If Not dir.Reply.IsOk OrElse dir.Snapshot Is Nothing Then Return 0
            Dim trust As IExchangeSealedTrustStore = entries.TrustStoreFor(entry.Id)
            RotationFor(entry.Id).RefreshTrustedMembers(state, scopeBytes, dir.Snapshot, entry.DeviceId, trust)

            Dim snapModel As ViewerMyDevicesSnapshot = ViewerCircleModel.ClassifySnapshot(
                entry.Id, dir.Snapshot, entry.DeviceId, state, scopeBytes, trust, live.OffersCircle(), ExchangeAccessModes.Viewer.Mode)
            Dim joinNotice As ViewerJoinNotice = _noticeCoalescer.Observe(entry.Id, snapModel.LinkedMembers)
            If joinNotice IsNot Nothing Then RaiseNotice(joinNotice)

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
        End Using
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
            Dim scopeBytes As Byte() = Nothing
            If Not live.TryBuildCurrentCircleScope(scopeBytes) Then
                Throw New InvalidOperationException("circle scope cannot be determined")
            End If
            Dim circleStore As IExchangeCircleStore = entries.CircleStoreFor(entry.Id)
            Using ownKey As ExchangeDeviceKey = entries.DeviceKeysFor(entry.Id).TryLoad(entry.DeviceId)
                If ownKey Is Nothing Then Throw New InvalidOperationException("own device key missing")
                If Not circleStore.Exists() Then
                    Using boot As ExchangeCircleBootstrapResult = Await ExchangeCircleBootstrap.BootstrapAsync(live, circleStore, entry.DeviceId, ownKey.Kem, scopeBytes, ct).ConfigureAwait(False)
                        If Not boot.Succeeded Then Throw New InvalidOperationException("circle bootstrap failed")
                        live.RefreshCircleRecipients()
                        RaiseChanged()
                    End Using
                End If
                Dim pairing As ExchangePairingResult = Await live.RequestPairingCodeAsync(ct).ConfigureAwait(False)
                If Not pairing.Succeeded Then Throw New InvalidOperationException("pairing code request failed")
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
                Dim invite As New ViewerLinkInviteSession(entry.Id, lease, inviter, linkVal, linkText)
                SyncLock _circleGate
                    _linkInvites(invite.LinkId) = invite
                End SyncLock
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
        Dim enrollRes As ExchangeConnectResult = Await ExchangeConnectFlow.RunClassifiedAsync(
            classified, link.Login, link.PairingCode, "", If(deviceName, String.Empty).Trim(), ports, confirmTrust, ct, usePairingCode:=True).ConfigureAwait(False)
        If enrollRes.Kind <> ExchangeConnectResultKind.Added OrElse enrollRes.Entry Is Nothing Then
            Return New ExchangeKitCircleJoinResult(ExchangeKitCircleOutcome.EnrollmentFailed,
                                                   refusalReason:=If(enrollRes.Refusal = ExchangeRefusal.Unknown, enrollRes.Kind.ToString(), ExchangeRefusals.WireName(enrollRes.Refusal)))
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
                            RotationFor(entry.Id).TrustMember(link.InviterDeviceId)
                            ExchangeAccessModes.Viewer.SetLocally(RemoteControlAccessMode.Personal)
                            Await AutoSyncEntryFoldersInternalAsync(entry, session, live, ct).ConfigureAwait(False)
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
                    RotationFor(entry.Id).UntrustMember(targetDeviceId)
                    RaiseChanged()
                    RaiseFoldersChanged()
                    Return New ExchangeKitCircleRotationResult(ExchangeKitCircleOutcome.Ok, res.NewEpoch, res.RecipientCount)
                End If
                Return New ExchangeKitCircleRotationResult(ExchangeKitCircleOutcome.Refused, res.NewEpoch, res.RecipientCount,
                                                           If(res.Refusal = ExchangeRefusal.Unknown, "", ExchangeRefusals.WireName(res.Refusal)))
            End Using
        End Using
    End Function

    ''' <summary>Finds an already-attached resource of <paramref name="peerDeviceId"/> or attaches its first supported online resource with zero prompts.</summary>
    Friend Async Function ResolveOrAttachPeerResourceAsync(entryId As String, peerDeviceId As String, ct As CancellationToken) As Task(Of ResourceDescriptor)
        If String.IsNullOrEmpty(entryId) OrElse String.IsNullOrEmpty(peerDeviceId) Then Return Nothing
        Dim existing As ResourceDescriptor = ResourceRegistry.Load().FirstOrDefault(
            Function(r) ResourceOrigin.IsExchange(r) AndAlso
                        String.Equals(r.ExchangeEntryId, entryId, StringComparison.Ordinal) AndAlso
                        String.Equals(r.ExchangeDeviceId, peerDeviceId, StringComparison.Ordinal))
        If existing IsNot Nothing Then Return existing

        Dim entries As ExchangeEntryStore = ExchangeEntryStore.CreateDefault()
        Dim entry As ExchangeEntry = entries.Find(entryId)
        If entry Is Nothing Then Return Nothing
        Dim session As ExchangeEntrySession = ExchangeViewerHub.Instance().SessionFor(entry)
        Using lease As IDisposable = session.Lease()
            Dim live As ExchangeControlSession = Await WaitForCircleSessionAsync(session, 10000, ct).ConfigureAwait(False)
            If live Is Nothing Then Return Nothing
            Dim api As New ExchangeEntryApi(session)
            Dim dir As ExchangeAgentDirectoryResult = Await api.GetDirectoryAsync(-1, 0, ct).ConfigureAwait(False)
            If Not dir.Reply.IsOk OrElse dir.Snapshot Is Nothing Then Return Nothing
            Dim rec As ExchangeResourceRecord = dir.Snapshot.Resources.FirstOrDefault(
                Function(r) r IsNot Nothing AndAlso
                            String.Equals(r.DeviceId, peerDeviceId, StringComparison.Ordinal) AndAlso
                            r.IsSupportedKind AndAlso r.CanAuthorize AndAlso Not r.IsProtected AndAlso
                            String.Equals(r.Presence, ExchangeWire.PresenceOnline, StringComparison.Ordinal))
            If rec Is Nothing Then Return Nothing
            Dim dev As ExchangeDeviceRecord = dir.Snapshot.Devices.FirstOrDefault(Function(d) d IsNot Nothing AndAlso String.Equals(d.DeviceId, peerDeviceId, StringComparison.Ordinal))
            Dim devName As String = If(dev Is Nothing, String.Empty,
                                       ExternalControlModel.DeviceWithProgram(dev.DeviceName, ExternalControlWords.ProgramDisplayName(dev.Product)))
            Dim sync As ExchangeSync = ExchangeSync.CreateFor(entry, api)
            Dim outcome As ExchangeAttachOutcome = Await sync.AttachAsync(rec, devName, ct).ConfigureAwait(False)
            If outcome = ExchangeAttachOutcome.Attached OrElse outcome = ExchangeAttachOutcome.AlreadyAttached Then
                RaiseFoldersChanged()
                Return ResourceOrigin.FindByExchangeId(ResourceRegistry.Load(), rec.ResourceId, entryId)
            End If
        End Using
        Return Nothing
    End Function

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
                            If pickup.StateChanged Then
                                session.RefreshCircleRecipients()
                                RaiseChanged()
                                RaiseFoldersChanged()
                            End If
                        End If
                    End Using
                End If
            End If
        End If
    End Function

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
        If joinerRec Is Nothing Then Return

        Dim entries As ExchangeEntryStore = ExchangeEntryStore.CreateDefault()
        Dim state As ExchangeCircleState = Nothing
        If Not entries.CircleStoreFor(entryId).TryLoad(state) OrElse state Is Nothing Then Return
        Using state
            Using ownKey As ExchangeDeviceKey = entries.DeviceKeysFor(entryId).TryLoad(session.Sealed.OwnDeviceId)
                If ownKey Is Nothing Then Return
                Dim res As ExchangeCircleLinkInviterResult = invite.Inviter.HandleJoinRequest(
                    joinerId, linkId, proof, joinerRec, state, ownKey, entries.TrustStoreFor(entryId))
                If Not res.Succeeded OrElse res.BoxPutEnvelope Is Nothing Then Return
                Dim reply As ExchangeEnvelope = Await session.RequestAsync(
                    res.BoxPutEnvelope, {ExchangeEnvelopeTypes.CircleOk}, 10000, CancellationToken.None).ConfigureAwait(False)
                If reply IsNot Nothing AndAlso reply.Is(ExchangeEnvelopeTypes.CircleOk) Then
                    RotationFor(entryId).TrustMember(joinerId)
                    SyncLock _circleGate
                        _linkInvites.Remove(linkId)
                    End SyncLock
                    invite.Dispose()
                    RaiseChanged()
                End If
            End Using
        End Using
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
            If _inner IsNot Nothing Then
                Await _inner.OnWelcomeAsync(session, ct).ConfigureAwait(False)
            End If
            If session IsNot Nothing AndAlso session.OffersCircle() AndAlso
               ExchangeAccessModes.Viewer.Mode = RemoteControlAccessMode.Personal AndAlso
               ExchangeEntryStore.CreateDefault().CircleStoreFor(_entryId).Exists() Then
                Dim entry As ExchangeEntry = ExchangeEntryStore.CreateDefault().Find(_entryId)
                If entry IsNot Nothing Then
                    Dim entrySession As ExchangeEntrySession = ExchangeViewerHub.Current()?.TryGetSession(_entryId)
                    If entrySession IsNot Nothing Then
                        Dim unused As Task = Task.Run(Function() _owner.AutoSyncEntryFoldersInternalAsync(entry, entrySession, session, CancellationToken.None))
                    End If
                End If
            End If
        End Function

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
