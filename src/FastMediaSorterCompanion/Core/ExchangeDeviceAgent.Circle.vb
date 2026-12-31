Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Globalization
Imports System.Linq
Imports System.Text
Imports System.Threading
Imports System.Threading.Tasks

' FMSWIN-1319 (DEVICE-EXCHANGE 1.43 P6/P8/P14/P22; REMOTE-CONTROL 0.29 rules 32, 35; WINDOW.md 0.29 section 4a):
' Circle runtime partial of ExchangeDeviceAgent:
'   - Unified My devices snapshot & list (never starts a connection when dormant).
'   - FMSLINK1: invite creation & link join (zero password typed).
'   - 6-digit SAS commit-before-reveal join & incoming approver prompts.
'   - One-act member removal (revoke + epoch+1 rotation + republish/re-seal).
'   - Same-user Windows named pipe local handover server started when Share Manager is linked.
'   - Coalesced quiet join notices & rotation box pickup.
' Never logs tokens, passwords, pairing codes, FMSLINK1: strings, access, raw deviceIds, or fingerprints.

Friend NotInheritable Class ExchangeDeviceRemoveResult
    Public ReadOnly Succeeded As Boolean
    Public ReadOnly CircleRotated As Boolean
    Public ReadOnly CircleEpoch As UInteger

    Friend Sub New(succeeded As Boolean, Optional circleRotated As Boolean = False, Optional circleEpoch As UInteger = 0UI)
        Me.Succeeded = succeeded
        Me.CircleRotated = circleRotated
        Me.CircleEpoch = circleEpoch
    End Sub
End Class

Friend Enum ExchangeCircleLinkCreateOutcome
    Ok = 0
    NotConfigured = 1
    Offline = 2
    NotOffered = 3
    Failed = 4
    ''' <summary>The server does not yet list this device with `circle-v1`, so it would refuse every device using a link.</summary>
    NotDeclared = 5
    ''' <summary>This device is behind in the personal access circle and may not issue links (DEVICE-EXCHANGE 1.57 item JX).</summary>
    Behind = 6
End Enum

Friend NotInheritable Class ExchangeCircleLinkCreateResult
    Implements IDisposable

    Private _disposed As Integer

    Public ReadOnly Succeeded As Boolean
    Public ReadOnly Outcome As ExchangeCircleLinkCreateOutcome
    Public ReadOnly LinkValue As ExchangeLinkStringValue
    Public ReadOnly ExpiresAtUnix As Long

    Friend Sub New(outcome As ExchangeCircleLinkCreateOutcome,
                   Optional linkValue As ExchangeLinkStringValue = Nothing,
                   Optional expiresAtUnix As Long = 0L)
        Me.Outcome = outcome
        Me.Succeeded = (outcome = ExchangeCircleLinkCreateOutcome.Ok AndAlso linkValue IsNot Nothing)
        Me.LinkValue = linkValue
        Me.ExpiresAtUnix = expiresAtUnix
    End Sub

    Public Sub Dispose() Implements IDisposable.Dispose
        If Interlocked.Exchange(_disposed, 1) <> 0 Then Return
        Try : LinkValue?.Wipe() : Catch : End Try
    End Sub

    Public Overrides Function ToString() As String
        Return "ExchangeCircleLinkCreateResult(" & Outcome.ToString() & ")"
    End Function
End Class

Friend Enum ExchangeCircleJoinCliOutcome
    Ok = 0
    Untrusted = 1
    Expired = 2
    Network = 3
    NotOffered = 4
    Failed = 5
End Enum

Friend NotInheritable Class ExchangeCircleJoinCliResult
    Public ReadOnly Succeeded As Boolean
    Public ReadOnly Outcome As ExchangeCircleJoinCliOutcome
    Public ReadOnly SeenFingerprint As String
    Public ReadOnly RefusalMessage As String
    Public ReadOnly CircleEpoch As UInteger

    Friend Sub New(outcome As ExchangeCircleJoinCliOutcome,
                   Optional seenFingerprint As String = "",
                   Optional refusalMessage As String = "",
                   Optional circleEpoch As UInteger = 0UI)
        Me.Outcome = outcome
        Me.Succeeded = (outcome = ExchangeCircleJoinCliOutcome.Ok)
        Me.SeenFingerprint = If(seenFingerprint, String.Empty)
        Me.RefusalMessage = If(refusalMessage, String.Empty)
        Me.CircleEpoch = circleEpoch
    End Sub

    Public Overrides Function ToString() As String
        Return "ExchangeCircleJoinCliResult(" & Outcome.ToString() & ")"
    End Function
End Class

Friend NotInheritable Class ManagerCircleLinkInvite
    Implements IDisposable

    Private ReadOnly _owner As ExchangeDeviceAgent
    Private ReadOnly _inviter As ExchangeCircleLinkInviter
    Private ReadOnly _linkValue As ExchangeLinkStringValue
    Private ReadOnly _ownDeviceId As String
    Private ReadOnly _expectedCircleId As String
    Private ReadOnly _session As ExchangeControlSession
    Private ReadOnly _baselineDeviceIds As ISet(Of String)
    Private ReadOnly _usageTcs As New TaskCompletionSource(Of LinkInviteUsageOutcome)(TaskCreationOptions.RunContinuationsAsynchronously)
    Private _hadJoinRequest As Integer
    Private _disposed As Integer

    Friend ReadOnly LinkId As String
    Friend ReadOnly LinkText As String
    Friend ReadOnly ExpiresAtUnix As Long

    Friend ReadOnly Property LinkValue As ExchangeLinkStringValue
        Get
            Return _linkValue
        End Get
    End Property

    Friend Sub New(owner As ExchangeDeviceAgent,
                   inviter As ExchangeCircleLinkInviter,
                   linkValue As ExchangeLinkStringValue,
                   linkText As String,
                   Optional ownDeviceId As String = "",
                   Optional expectedCircleId As String = "",
                   Optional session As ExchangeControlSession = Nothing,
                   Optional baselineDeviceIds As ISet(Of String) = Nothing)
        _owner = owner
        _inviter = inviter
        _linkValue = linkValue
        _ownDeviceId = If(ownDeviceId, String.Empty)
        _expectedCircleId = If(expectedCircleId, String.Empty)
        _session = session
        _baselineDeviceIds = If(baselineDeviceIds, New HashSet(Of String)(StringComparer.Ordinal))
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

    Friend Function WriteToFile(filePath As String) As Boolean
        If Volatile.Read(_disposed) <> 0 OrElse String.IsNullOrWhiteSpace(filePath) Then Return False
        Dim refusal As ExchangeLinkStringResult = Nothing
        Return ExchangeLinkString.TryWriteFile(filePath, _linkValue, refusal)
    End Function

    Friend Async Function HandleJoinRequestAsync(session As ExchangeControlSession,
                                                 message As ExchangeEnvelope,
                                                 circleStore As IExchangeCircleStore,
                                                 trustStore As IExchangeSealedTrustStore,
                                                 ownDeviceId As String,
                                                 loadOwnKey As Func(Of ExchangeDeviceKey)) As Task
        If Volatile.Read(_disposed) <> 0 OrElse session Is Nothing OrElse message Is Nothing Then Return
        Dim joinerId As String = message.Text("fromDeviceId")
        Dim msgLinkId As String = message.Text("linkId")
        Dim proof As String = message.Text("proof")
        If Not String.Equals(msgLinkId, Me.LinkId, StringComparison.Ordinal) OrElse String.IsNullOrEmpty(joinerId) Then Return
        Interlocked.Exchange(_hadJoinRequest, 1)

        If _owner IsNot Nothing AndAlso _owner.IsLocallyFallenOut(session) Then
            ReportUsageOutcome(LinkInviteUsageOutcome.Failed())
            _owner.EnforceBehindGuards()
            Dispose()
            Return
        End If

        Dim joinerRec As ExchangeDeviceRecord = Nothing
        Dim waitUntil As Long = Environment.TickCount64 + 5000L
        While Environment.TickCount64 < waitUntil AndAlso Volatile.Read(_disposed) = 0
            Dim snap As ExchangeDirectorySnapshot = session.Model.Snapshot()
            If snap IsNot Nothing Then
                joinerRec = snap.Devices.FirstOrDefault(
                    Function(d) d IsNot Nothing AndAlso String.Equals(d.DeviceId, joinerId, StringComparison.Ordinal))
                If joinerRec IsNot Nothing Then Exit While
            End If
            Await Task.Delay(100, CancellationToken.None).ConfigureAwait(False)
        End While
        If joinerRec Is Nothing OrElse Volatile.Read(_disposed) <> 0 Then
            ReportUsageOutcome(LinkInviteUsageOutcome.Failed())
            Return
        End If
        If _owner IsNot Nothing AndAlso _owner.IsLocallyFallenOut(session) Then
            ReportUsageOutcome(LinkInviteUsageOutcome.Failed())
            _owner.EnforceBehindGuards()
            Dispose()
            Return
        End If

        Dim state As ExchangeCircleState = Nothing
        If circleStore Is Nothing OrElse Not circleStore.TryLoad(state) OrElse state Is Nothing Then
            ReportUsageOutcome(LinkInviteUsageOutcome.Failed())
            Return
        End If
        Dim confirmedCircleId As String = String.Empty
        Dim fallbackName As String = joinerRec.DeviceName
        Dim putSucceeded As Boolean = False
        Using state
            confirmedCircleId = state.CircleId
            Using ownKey As ExchangeDeviceKey = loadOwnKey.Invoke()
                If ownKey Is Nothing Then
                    ReportUsageOutcome(LinkInviteUsageOutcome.Failed())
                    Return
                End If
                Dim res As ExchangeCircleLinkInviterResult = _inviter.HandleJoinRequest(
                    joinerId, msgLinkId, proof, joinerRec, state, ownKey, trustStore)
                If Not res.Succeeded OrElse res.BoxPutEnvelope Is Nothing Then
                    ReportUsageOutcome(LinkInviteUsageOutcome.Failed())
                    Return
                End If
                Dim putReply As ExchangeEnvelope = Await session.RequestAsync(
                    res.BoxPutEnvelope, {ExchangeEnvelopeTypes.CircleOk}, 10000, CancellationToken.None).ConfigureAwait(False)
                If putReply IsNot Nothing AndAlso putReply.Is(ExchangeEnvelopeTypes.CircleOk) Then
                    putSucceeded = True
                    _owner?.OnCircleLinkJoinApproved(joinerId, session)
                Else
                    ReportUsageOutcome(LinkInviteUsageOutcome.Failed())
                    Return
                End If
            End Using
        End Using
        If putSucceeded Then
            Dim outcome As LinkInviteUsageOutcome = Await LinkScreenDialogs.WaitForCircleDeviceConfirmAsync(
                session, joinerId, confirmedCircleId, fallbackName,
                Function() Volatile.Read(_disposed) <> 0 OrElse _usageTcs.Task.IsCompleted).ConfigureAwait(False)
            ReportUsageOutcome(outcome)
            Dispose()
        End If
    End Function

    Public Sub Dispose() Implements IDisposable.Dispose
        If Interlocked.Exchange(_disposed, 1) <> 0 Then Return
        _owner?.UntrackCircleLinkInvite(Me.LinkId)
        Try : _linkValue?.Dispose() : Catch : End Try
        Try : _inviter?.Dispose() : Catch : End Try
    End Sub

    Public Overrides Function ToString() As String
        Return "ManagerCircleLinkInvite"
    End Function

End Class

Friend NotInheritable Class ManagerCircleSasJoinHandle
    Implements IDisposable

    Private ReadOnly _owner As ExchangeDeviceAgent
    Private ReadOnly _approverDeviceId As String
    Private ReadOnly _joiner As ExchangeCircleSasJoiner
    Private ReadOnly _sasReady As New TaskCompletionSource(Of String)(TaskCreationOptions.RunContinuationsAsynchronously)
    Private ReadOnly _completion As New TaskCompletionSource(Of ExchangeKitCircleJoinResult)(TaskCreationOptions.RunContinuationsAsynchronously)
    Private _disposed As Integer

    Friend ReadOnly SessionId As String

    Friend Sub New(owner As ExchangeDeviceAgent,
                   approverDeviceId As String,
                   joiner As ExchangeCircleSasJoiner,
                   sessionId As String)
        _owner = owner
        _approverDeviceId = If(approverDeviceId, String.Empty)
        _joiner = joiner
        Me.SessionId = If(sessionId, String.Empty)
    End Sub

    Friend Async Function WaitForSasCodeAsync(timeoutMs As Integer, Optional ct As CancellationToken = Nothing) As Task(Of String)
        Using deadline As New CancellationTokenSource(Math.Max(500, timeoutMs))
            Using linked As CancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(ct, deadline.Token)
                Try
                    Return Await _sasReady.Task.WaitAsync(linked.Token).ConfigureAwait(False)
                Catch ex As OperationCanceledException
                    Return String.Empty
                End Try
            End Using
        End Using
    End Function

    Friend Async Function WaitForCompletionAsync(timeoutMs As Integer, Optional ct As CancellationToken = Nothing) As Task(Of ExchangeKitCircleJoinResult)
        Using deadline As New CancellationTokenSource(Math.Max(500, timeoutMs))
            Using linked As CancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(ct, deadline.Token)
                Try
                    Return Await _completion.Task.WaitAsync(linked.Token).ConfigureAwait(False)
                Catch ex As OperationCanceledException
                    Return New ExchangeKitCircleJoinResult(If(ct.IsCancellationRequested, ExchangeKitCircleOutcome.Cancelled, ExchangeKitCircleOutcome.TimedOut))
                End Try
            End Using
        End Using
    End Function

    Friend Async Function AbortAsync(session As ExchangeControlSession, Optional ct As CancellationToken = Nothing) As Task
        If session IsNot Nothing Then
            Await session.SendCircleSasAbortAsync(_approverDeviceId, Me.SessionId, ExchangeWire.CircleSasAbortDeclined, ct).ConfigureAwait(False)
        End If
        _sasReady.TrySetResult(String.Empty)
        _completion.TrySetResult(New ExchangeKitCircleJoinResult(ExchangeKitCircleOutcome.Aborted))
    End Function

    Friend Async Function HandleMessageAsync(session As ExchangeControlSession, message As ExchangeEnvelope) As Task
        If Volatile.Read(_disposed) <> 0 OrElse session Is Nothing OrElse message Is Nothing Then Return
        If Not String.Equals(message.Text("sessionId"), Me.SessionId, StringComparison.Ordinal) Then Return
        If message.Is(ExchangeEnvelopeTypes.CircleSasAccept) Then
            Dim res As ExchangeCircleSasStepResult = _joiner.HandleAccept(message, Environment.TickCount64)
            If res.Succeeded AndAlso res.Envelope IsNot Nothing Then
                _sasReady.TrySetResult(res.SasCode)
                Await session.RequestAsync(res.Envelope, {ExchangeEnvelopeTypes.CircleOk}, 10000, CancellationToken.None).ConfigureAwait(False)
            End If
        ElseIf message.Is(ExchangeEnvelopeTypes.CircleSasAbort) Then
            _joiner.HandleAbort(message)
            _sasReady.TrySetResult(String.Empty)
            _completion.TrySetResult(New ExchangeKitCircleJoinResult(ExchangeKitCircleOutcome.Aborted))
        End If
    End Function

    Friend Async Function HandleJoinBoxAsync(session As ExchangeControlSession,
                                             queued As ExchangeCircleQueuedBox,
                                             ownDeviceId As String,
                                             loadOwnKey As Func(Of ExchangeDeviceKey),
                                             trustStore As IExchangeSealedTrustStore,
                                             circleStore As IExchangeCircleStore) As Task(Of Boolean)
        If Volatile.Read(_disposed) <> 0 Then Return False
        Using ownKey As ExchangeDeviceKey = loadOwnKey.Invoke()
            If ownKey Is Nothing Then Return False
            Dim committed As ExchangeCircleJoinCompleteResult = _joiner.VerifyAndCommitJoinBox(
                queued, ownKey, trustStore, circleStore, Environment.TickCount64)
            If Not committed.Succeeded Then
                _completion.TrySetResult(New ExchangeKitCircleJoinResult(
                    ExchangeDeviceAgent.MapCircleJoinOutcomeForManager(committed.Outcome), deviceId:=ownDeviceId))
                Return False
            End If
            Using committed
                _owner?.TrustCircleMemberPersisted(_approverDeviceId)
                Await session.AckCircleBoxAsync(queued.BoxId, CancellationToken.None).ConfigureAwait(False)
                Dim scopeText As String = String.Empty
                Dim scopeBytes As Byte() = Nothing
                If session.TryBuildCurrentCircleScope(scopeBytes) Then scopeText = Encoding.UTF8.GetString(scopeBytes)
                Dim pub As ExchangeCircleControlResult = Await session.PutCircleRecordAsync(committed.Record, CancellationToken.None, scopeText).ConfigureAwait(False)
                session.RefreshCircleRecipients()
                If pub.Succeeded Then
                    _owner?.OnCircleJoinedLocally(_approverDeviceId, session)
                    _completion.TrySetResult(New ExchangeKitCircleJoinResult(
                        ExchangeKitCircleOutcome.Ok, deviceId:=ownDeviceId, circleId:=committed.State.CircleId, epoch:=committed.State.Epoch))
                Else
                    _completion.TrySetResult(New ExchangeKitCircleJoinResult(
                        ExchangeKitCircleOutcome.PublishFailed, deviceId:=ownDeviceId, refusalReason:=ExchangeRefusals.WireName(pub.Refusal)))
                End If
                Return pub.Succeeded
            End Using
        End Using
    End Function

    Public Sub Dispose() Implements IDisposable.Dispose
        If Interlocked.Exchange(_disposed, 1) <> 0 Then Return
        _owner?.UntrackCircleSasJoin(Me.SessionId)
        _sasReady.TrySetResult(String.Empty)
        _completion.TrySetResult(New ExchangeKitCircleJoinResult(ExchangeKitCircleOutcome.Aborted))
        Try : _joiner?.Dispose() : Catch : End Try
    End Sub

    Public Overrides Function ToString() As String
        Return "ManagerCircleSasJoinHandle"
    End Function

End Class

Partial Friend NotInheritable Class ExchangeDeviceAgent

    Private ReadOnly _circleGate As New Object()
    Private _circleRotation As New ExchangeCircleRotationProcessor()
    Private ReadOnly _localRepairPacer As New ExchangeCircleLocalRepairPacer()
    Private ReadOnly _linkInvites As New Dictionary(Of String, ManagerCircleLinkInvite)(StringComparer.Ordinal)
    Private ReadOnly _linkJoinWaiters As New Dictionary(Of String, TaskCompletionSource(Of ExchangeCircleQueuedBox))(StringComparer.Ordinal)
    Private ReadOnly _sasJoiners As New Dictionary(Of String, ManagerCircleSasJoinHandle)(StringComparer.Ordinal)
    Private ReadOnly _joinCoalescer As New ManagerJoinNoticeCoalescer()
    Private _sasApprover As ExchangeCircleSasApprover
    Private _activeSasPromptCts As CancellationTokenSource
    Private _localHandoverServer As ExchangeCircleLocalHandoverServer
    Private _viewerCircleOpInFlight As Integer

    Private Function CurrentCircleRotation() As ExchangeCircleRotationProcessor
        SyncLock _circleGate
            Return _circleRotation
        End SyncLock
    End Function

    Private Function ResetCircleRotation() As ExchangeCircleRotationProcessor
        SyncLock _circleGate
            _circleRotation = New ExchangeCircleRotationProcessor()
            Return _circleRotation
        End SyncLock
    End Function

    Public Event CircleStateChanged As EventHandler

    Friend ReadOnly Property IsLocalHandoverRunning As Boolean
        Get
            SyncLock _circleGate
                Return _localHandoverServer IsNot Nothing
            End SyncLock
        End Get
    End Property

    Friend Sub UntrackCircleLinkInvite(linkId As String)
        If String.IsNullOrEmpty(linkId) Then Return
        SyncLock _circleGate
            _linkInvites.Remove(linkId)
        End SyncLock
    End Sub

    Friend Sub UntrackCircleSasJoin(sessionId As String)
        If String.IsNullOrEmpty(sessionId) Then Return
        SyncLock _circleGate
            _sasJoiners.Remove(sessionId)
        End SyncLock
    End Sub

    Private Sub RaiseCircleStateChanged()
        ExistingCommandTarget()?.NotifyPermissionsChanged()
        RaiseEvent CircleStateChanged(Me, EventArgs.Empty)
    End Sub

    Private Function IsGuestAccountNow(account As ExchangeAccount, session As ExchangeControlSession) As Boolean
        If account IsNot Nothing AndAlso String.Equals(account.AccountKind, "guest", StringComparison.Ordinal) Then Return True
        If session IsNot Nothing Then
            Dim liveKind As String = Nothing
            If session.TryGetAccountKind(liveKind) AndAlso String.Equals(liveKind, "guest", StringComparison.Ordinal) Then Return True
        End If
        Return False
    End Function

    Private Sub SetLocalAccessModePersonal()
        Dim reg As ExchangeRegistryAccessModeStore = TryCast(_ports.AccessMode, ExchangeRegistryAccessModeStore)
        If reg IsNot Nothing Then
            reg.SetLocally(RemoteControlAccessMode.Personal)
        End If
        Try : ServerFeatures.Refresh() : Catch : End Try
    End Sub

    ''' <summary>Pure dormant read of the Share Manager "My devices" model; opens no connection and writes no file.</summary>
    Friend Function GetMyDevicesSnapshot() As ManagerMyDevicesSnapshot
        Dim account As ExchangeAccount = _ports.Accounts.Load()
        Dim mode As RemoteControlAccessMode = If(_ports.AccessMode Is Nothing, RemoteControlAccessMode.Strict, _ports.AccessMode.Mode)
        If account Is Nothing Then
            Return New ManagerMyDevicesSnapshot(False, False, mode, False, False, False,
                                                Array.Empty(Of ManagerMyDeviceItem)(), Array.Empty(Of ManagerMyDeviceItem)(), String.Empty)
        End If

        Dim session As ExchangeControlSession
        SyncLock _gate
            session = _session
        End SyncLock

        Dim isOnline As Boolean = session IsNot Nothing AndAlso session.State = ExchangeAgentState.Online
        Dim offersCircle As Boolean = session IsNot Nothing AndAlso session.OffersCircle()
        Dim snap As ExchangeDirectorySnapshot = If(session Is Nothing OrElse Not session.Model.HasSnapshot, Nothing, session.Model.Snapshot())
        Dim state As ExchangeCircleState = Nothing
        CircleStore().TryLoad(state)
        Dim viewerMismatch As Boolean = (DetectViewerAccountMismatch().Kind = ExchangeAccountMismatchKind.DifferentAccount)
        Try
            Dim scopeBytes As Byte() = Nothing
            If session IsNot Nothing Then session.TryBuildCurrentCircleScope(scopeBytes)
            Dim stoppedForRemoved As Boolean = state IsNot Nothing AndAlso _localRepairPacer.IsStoppedForRemoved(state.CircleId)
            Return ManagerCircleModel.ClassifySnapshot(
                configured:=True,
                isOnline:=isOnline,
                snapshot:=snap,
                ownDeviceId:=account.DeviceId,
                localState:=state,
                scopeBytes:=scopeBytes,
                trustStore:=TrustStore(),
                serverOffersCircle:=offersCircle,
                accessMode:=mode,
                viewerAccountMismatch:=viewerMismatch,
                stoppedForRemoved:=stoppedForRemoved)
        Finally
            state?.Dispose()
        End Try
    End Function

    ''' <summary>Refreshes trusted circle members against the live directory and returns the updated My devices snapshot.</summary>
    Friend Async Function ListMyDevicesAsync(ct As CancellationToken) As Task(Of ManagerMyDevicesSnapshot)
        Dim session As ExchangeControlSession
        SyncLock _gate
            session = _session
        End SyncLock
        RefreshCircleTrustFromSession(session)
        Await Task.CompletedTask.ConfigureAwait(False)
        Return GetMyDevicesSnapshot()
    End Function

    Friend Function TryGetCurrentCircleScope(ByRef scopeBytes As Byte()) As Boolean
        scopeBytes = Nothing
        Dim session As ExchangeControlSession
        SyncLock _gate
            session = _session
        End SyncLock
        If session Is Nothing Then Return False
        Return session.TryBuildCurrentCircleScope(scopeBytes)
    End Function

    ''' <summary>CLI helper (FMSWIN-1320): removes a device, rotating the circle secret when this device is in a circle.</summary>
    Friend Async Function RemoveDeviceWithCircleRotationAsync(targetDeviceId As String, ct As CancellationToken) As Task(Of ExchangeDeviceRemoveResult)
        Dim account As ExchangeAccount = _ports.Accounts.Load()
        Dim session As ExchangeControlSession
        SyncLock _gate
            session = _session
        End SyncLock
        Dim inCircle As Boolean = account IsNot Nothing AndAlso
                                  CircleStore().Exists() AndAlso
                                  session IsNot Nothing AndAlso
                                  session.OffersCircle() AndAlso
                                  Not String.Equals(targetDeviceId, account.DeviceId, StringComparison.Ordinal)
        If inCircle Then
            Dim core As Tuple(Of ExchangeKitCircleRotationResult, Boolean) = Await RemoveCircleMemberCoreAsync(targetDeviceId, ct).ConfigureAwait(False)
            Dim rot As ExchangeKitCircleRotationResult = core.Item1
            If rot.Succeeded Then
                Return New ExchangeDeviceRemoveResult(True, core.Item2, If(core.Item2, rot.NewEpoch, 0UI))
            End If
            If rot.Outcome <> ExchangeKitCircleOutcome.NoCircleState Then
                Return New ExchangeDeviceRemoveResult(False, False, 0UI)
            End If
        End If
        Dim revoked As Boolean = Await RevokeAsync(targetDeviceId, ct).ConfigureAwait(False)
        If revoked Then ForgetCircleKnownMember(targetDeviceId)
        Return New ExchangeDeviceRemoveResult(revoked, False, 0UI)
    End Function

    ''' <summary>CLI helper (FMSWIN-1320): creates a single-use FMSLINK1: link invitation for <c>exchange link --out</c>.</summary>
    Friend Async Function CreateCircleLinkAsync(ct As CancellationToken) As Task(Of ExchangeCircleLinkCreateResult)
        Dim account As ExchangeAccount = _ports.Accounts.Load()
        If account Is Nothing Then Return New ExchangeCircleLinkCreateResult(ExchangeCircleLinkCreateOutcome.NotConfigured)
        Dim session As ExchangeControlSession
        SyncLock _gate
            session = _session
        End SyncLock
        If session Is Nothing OrElse session.State <> ExchangeAgentState.Online Then
            Return New ExchangeCircleLinkCreateResult(ExchangeCircleLinkCreateOutcome.Offline)
        End If
        If Not session.OffersCircle() OrElse IsGuestAccountNow(account, session) Then
            Return New ExchangeCircleLinkCreateResult(ExchangeCircleLinkCreateOutcome.NotOffered)
        End If
        If CircleStore().Exists() AndAlso IsLocallyFallenOut(session) Then
            EnforceBehindGuards()
            Return New ExchangeCircleLinkCreateResult(ExchangeCircleLinkCreateOutcome.Behind)
        End If
        If Not Await EnsureOwnCircleDeclaredAsync(ct).ConfigureAwait(False) Then
            Return New ExchangeCircleLinkCreateResult(ExchangeCircleLinkCreateOutcome.NotDeclared)
        End If
        SyncLock _gate
            session = _session
        End SyncLock
        If session Is Nothing OrElse session.State <> ExchangeAgentState.Online Then
            Return New ExchangeCircleLinkCreateResult(ExchangeCircleLinkCreateOutcome.Offline)
        End If
        If CircleStore().Exists() AndAlso IsLocallyFallenOut(session) Then
            EnforceBehindGuards()
            Return New ExchangeCircleLinkCreateResult(ExchangeCircleLinkCreateOutcome.Behind)
        End If
        Dim invite As ManagerCircleLinkInvite = Await CreateCircleLinkInviteAsync(ct).ConfigureAwait(False)
        If invite Is Nothing OrElse invite.LinkValue Is Nothing Then
            SyncLock _gate
                session = _session
            End SyncLock
            If CircleStore().Exists() AndAlso IsLocallyFallenOut(session) Then
                EnforceBehindGuards()
                Return New ExchangeCircleLinkCreateResult(ExchangeCircleLinkCreateOutcome.Behind)
            End If
            Return New ExchangeCircleLinkCreateResult(ExchangeCircleLinkCreateOutcome.Failed)
        End If
        Return New ExchangeCircleLinkCreateResult(ExchangeCircleLinkCreateOutcome.Ok, invite.LinkValue, invite.ExpiresAtUnix)
    End Function

    ''' <summary>Creates a single-use FMSLINK1: link invitation (bootstrapping epoch-1 circle if needed).</summary>
    Friend Async Function CreateCircleLinkInviteAsync(ct As CancellationToken) As Task(Of ManagerCircleLinkInvite)
        Dim account As ExchangeAccount = _ports.Accounts.Load()
        Dim session As ExchangeControlSession
        SyncLock _gate
            session = _session
        End SyncLock
        If account Is Nothing OrElse session Is Nothing OrElse Not session.OffersCircle() OrElse IsGuestAccountNow(account, session) Then
            Return Nothing
        End If
        Dim scopeBytes As Byte() = Nothing
        If Not session.TryBuildCurrentCircleScope(scopeBytes) Then Return Nothing
        Dim store As IExchangeCircleStore = CircleStore()
        If store.Exists() AndAlso IsLocallyFallenOut(session) Then
            EnforceBehindGuards()
            Return Nothing
        End If
        Using ownKey As ExchangeDeviceKey = KeyStore().TryLoad(account.DeviceId)
            If ownKey Is Nothing Then Return Nothing
            If Not store.Exists() Then
                Using boot As ExchangeCircleBootstrapResult = Await ExchangeCircleBootstrap.BootstrapAsync(
                    session, store, account.DeviceId, ownKey.Kem, scopeBytes, ct).ConfigureAwait(False)
                    If Not boot.Succeeded Then Return Nothing
                End Using
                ResetCircleKnownMembers()
                SetLocalAccessModePersonal()
                session.RefreshCircleRecipients()
                EnsureLocalHandoverServerStarted(session)
                PublishPersonalOffered()
                RaiseCircleStateChanged()
            End If

            Dim pairing As ExchangePairingResult = Await session.RequestPairingCodeAsync(ct).ConfigureAwait(False)
            If Not pairing.Succeeded Then Return Nothing
            Dim liveAfterPairing As ExchangeControlSession
            SyncLock _gate
                liveAfterPairing = If(_session, session)
            End SyncLock
            If store.Exists() AndAlso IsLocallyFallenOut(liveAfterPairing) Then
                EnforceBehindGuards()
                Return Nothing
            End If
            Dim expUnix As Long = 0L
            Dim parsedExp As DateTimeOffset
            If DateTimeOffset.TryParse(pairing.ExpiresAt, CultureInfo.InvariantCulture,
                                       DateTimeStyles.AssumeUniversal Or DateTimeStyles.AdjustToUniversal, parsedExp) Then
                expUnix = parsedExp.ToUnixTimeSeconds()
            End If
            Dim endpoint As String = If(String.IsNullOrWhiteSpace(session.PublicEndpoint), account.Server, session.PublicEndpoint)
            Dim inviter As New ExchangeCircleLinkInviter()
            Dim linkVal As ExchangeLinkStringValue = Nothing
            If Not inviter.TryCreateLink(ExchangeLinkTransport.Server, endpoint, account.Pin, account.Login,
                                         pairing.Code, account.DeviceId, ownKey.Kem, scopeBytes, linkVal, expUnix) Then
                inviter.Dispose()
                Return Nothing
            End If
            Dim refusal As ExchangeLinkStringResult = Nothing
            Dim linkText As String = ExchangeLinkString.Format(linkVal, refusal)
            If linkText Is Nothing Then
                linkVal.Dispose()
                inviter.Dispose()
                Return Nothing
            End If
            Dim liveBeforeStore As ExchangeControlSession
            SyncLock _gate
                liveBeforeStore = If(_session, liveAfterPairing)
            End SyncLock
            If store.Exists() AndAlso IsLocallyFallenOut(liveBeforeStore) Then
                linkVal.Dispose()
                inviter.Dispose()
                EnforceBehindGuards()
                Return Nothing
            End If
            Dim expectedCircleId As String = String.Empty
            Dim currentState As ExchangeCircleState = Nothing
            If store.TryLoad(currentState) AndAlso currentState IsNot Nothing Then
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
            Dim expiredInvites As New List(Of ManagerCircleLinkInvite)()
            Dim invite As New ManagerCircleLinkInvite(Me, inviter, linkVal, linkText,
                                                      account.DeviceId, expectedCircleId, liveBeforeStore, baselineDeviceIds)
            SyncLock _circleGate
                For Each kv As KeyValuePair(Of String, ManagerCircleLinkInvite) In _linkInvites.ToList()
                    If kv.Value Is Nothing OrElse (kv.Value.ExpiresAtUnix > 0L AndAlso kv.Value.ExpiresAtUnix <= nowUnix) Then
                        _linkInvites.Remove(kv.Key)
                        If kv.Value IsNot Nothing Then expiredInvites.Add(kv.Value)
                    End If
                Next
                _linkInvites(invite.LinkId) = invite
            End SyncLock
            For Each oldInv As ManagerCircleLinkInvite In expiredInvites
                oldInv.Dispose()
            Next
            Return invite
        End Using
    End Function

    ''' <summary>CLI helper (FMSWIN-1320): enrolls and joins a circle from a parsed FMSLINK1: value without auto-trusting unknown certs.</summary>
    Friend Async Function JoinCircleFromLinkAsync(linkVal As ExchangeLinkStringValue,
                                                  deviceName As String,
                                                  ct As CancellationToken,
                                                  Optional probe As Func(Of String, CancellationToken, Task(Of ExchangeCertificateInfo)) = Nothing) As Task(Of ExchangeCircleJoinCliResult)
        If linkVal Is Nothing OrElse ExchangeCircleLinkJoiner.IsLinkExpired(linkVal, DateTimeOffset.UtcNow.ToUnixTimeSeconds()) Then
            Return New ExchangeCircleJoinCliResult(ExchangeCircleJoinCliOutcome.Expired)
        End If

        Dim platformValid As Boolean = False
        Dim acceptedPin As String = If(linkVal.Fingerprint, String.Empty)
        If acceptedPin.Length = 0 Then
            Try
                Dim prober As Func(Of String, CancellationToken, Task(Of ExchangeCertificateInfo)) = If(probe, AddressOf ProbeCertificateAsync)
                Dim info As ExchangeCertificateInfo = Await prober.Invoke(linkVal.Endpoint, ct).ConfigureAwait(False)
                If info Is Nothing Then
                    Return New ExchangeCircleJoinCliResult(ExchangeCircleJoinCliOutcome.Network)
                End If
                platformValid = info.PlatformValid
                If Not platformValid Then
                    Return New ExchangeCircleJoinCliResult(ExchangeCircleJoinCliOutcome.Untrusted, seenFingerprint:=info.Fingerprint)
                End If
            Catch ex As OperationCanceledException
                Return New ExchangeCircleJoinCliResult(ExchangeCircleJoinCliOutcome.Network)
            Catch
                Return New ExchangeCircleJoinCliResult(ExchangeCircleJoinCliOutcome.Network)
            End Try
        End If

        Dim chosenName As String = If(String.IsNullOrWhiteSpace(deviceName), "", deviceName.Trim())
        Dim req As New ExchangeEnrollRequest With {
            .Server = linkVal.Endpoint,
            .Login = linkVal.Login,
            .PairingCode = linkVal.PairingCode,
            .DeviceName = chosenName,
            .PlatformValid = platformValid,
            .AcceptedFingerprint = acceptedPin,
            .ForceFreshDeviceId = CircleStore().Exists() OrElse _ports.Accounts.IsDeviceIdRefused()}
        Dim enrollRes As ExchangeEnrollResult = Await EnrollAsync(req, ct).ConfigureAwait(False)
        If enrollRes.Outcome <> ExchangeEnrollOutcome.Enrolled Then
            Dim reason As String = If(enrollRes.Refusal = ExchangeRefusal.Unknown, enrollRes.Outcome.ToString(), ExchangeRefusals.WireName(enrollRes.Refusal))
            Return New ExchangeCircleJoinCliResult(ExchangeCircleJoinCliOutcome.Failed, refusalMessage:=reason)
        End If
        Dim enrolledAccount As ExchangeAccount = _ports.Accounts.Load()
        If enrolledAccount IsNot Nothing Then
            ' A freshly enrolled device joining directly into a circle had no pre-link pins.
            RetainedPeersStore().CaptureOnce(enrolledAccount.DeviceId, Array.Empty(Of KeyValuePair(Of String, String))())
        End If

        Dim joined As ExchangeKitCircleJoinResult = Await CompleteCircleLinkJoinOnSessionAsync(linkVal, String.Empty, ct).ConfigureAwait(False)
        Select Case joined.Outcome
            Case ExchangeKitCircleOutcome.Ok
                Return New ExchangeCircleJoinCliResult(ExchangeCircleJoinCliOutcome.Ok, circleEpoch:=joined.Epoch)
            Case ExchangeKitCircleOutcome.Expired
                Return New ExchangeCircleJoinCliResult(ExchangeCircleJoinCliOutcome.Expired)
            Case ExchangeKitCircleOutcome.Offline
                Return New ExchangeCircleJoinCliResult(ExchangeCircleJoinCliOutcome.Network)
            Case ExchangeKitCircleOutcome.NotOffered
                Return New ExchangeCircleJoinCliResult(ExchangeCircleJoinCliOutcome.NotOffered)
            Case ExchangeKitCircleOutcome.UntrustedPeer
                Return New ExchangeCircleJoinCliResult(ExchangeCircleJoinCliOutcome.Untrusted)
            Case Else
                Return New ExchangeCircleJoinCliResult(ExchangeCircleJoinCliOutcome.Failed, refusalMessage:=joined.RefusalReason)
        End Select
    End Function

    ''' <summary>Enrolls and joins a personal access circle from a single-use FMSLINK1: link with zero password typed.</summary>
    Friend Async Function JoinCircleFromLinkAsync(input As ExchangeKitCircleLinkInput,
                                                  confirmTrust As Func(Of String, String, Boolean),
                                                  ct As CancellationToken) As Task(Of ExchangeKitCircleJoinResult)
        If input Is Nothing OrElse Not input.IsUsable Then
            Return New ExchangeKitCircleJoinResult(ExchangeKitCircleOutcome.BadInput, refusalReason:=If(input Is Nothing, "", input.ReasonToken))
        End If
        Dim link As ExchangeLinkStringValue = input.LinkValue
        If ExchangeCircleLinkJoiner.IsLinkExpired(link, DateTimeOffset.UtcNow.ToUnixTimeSeconds()) Then
            Return New ExchangeKitCircleJoinResult(ExchangeKitCircleOutcome.Expired)
        End If

        Dim platformValid As Boolean = False
        Dim acceptedPin As String = If(link.Fingerprint, String.Empty)
        If acceptedPin.Length = 0 Then
            Try
                Dim probe As ExchangeCertificateInfo = Await ProbeCertificateAsync(link.Endpoint, ct).ConfigureAwait(False)
                platformValid = probe.PlatformValid
                If Not platformValid Then
                    If confirmTrust Is Nothing OrElse Not confirmTrust.Invoke(link.Endpoint, probe.Fingerprint) Then
                        Return New ExchangeKitCircleJoinResult(ExchangeKitCircleOutcome.UntrustedPeer)
                    End If
                    acceptedPin = probe.Fingerprint
                End If
            Catch ex As OperationCanceledException
                Return New ExchangeKitCircleJoinResult(ExchangeKitCircleOutcome.Cancelled)
            Catch
                Return New ExchangeKitCircleJoinResult(ExchangeKitCircleOutcome.Offline)
            End Try
        End If

        Dim req As New ExchangeEnrollRequest With {
            .Server = link.Endpoint,
            .Login = link.Login,
            .PairingCode = link.PairingCode,
            .DeviceName = "",
            .PlatformValid = platformValid,
            .AcceptedFingerprint = acceptedPin,
            .ForceFreshDeviceId = CircleStore().Exists() OrElse _ports.Accounts.IsDeviceIdRefused()}
        Dim enrollRes As ExchangeEnrollResult = Await EnrollAsync(req, ct).ConfigureAwait(False)
        If enrollRes.Outcome <> ExchangeEnrollOutcome.Enrolled Then
            Return New ExchangeKitCircleJoinResult(ExchangeKitCircleOutcome.EnrollmentFailed,
                                                   refusalReason:=If(enrollRes.Refusal = ExchangeRefusal.Unknown, enrollRes.Outcome.ToString(), ExchangeRefusals.WireName(enrollRes.Refusal)))
        End If
        Dim enrolledAccount As ExchangeAccount = _ports.Accounts.Load()
        If enrolledAccount IsNot Nothing Then
            ' A freshly enrolled device joining directly into a circle had no pre-link pins.
            RetainedPeersStore().CaptureOnce(enrolledAccount.DeviceId, Array.Empty(Of KeyValuePair(Of String, String))())
        End If

        Return Await CompleteCircleLinkJoinOnSessionAsync(link, input.SourceFilePath, ct).ConfigureAwait(False)
    End Function

    Private Async Function CompleteCircleLinkJoinOnSessionAsync(link As ExchangeLinkStringValue,
                                                                sourceFilePath As String,
                                                                ct As CancellationToken) As Task(Of ExchangeKitCircleJoinResult)
        Dim waiter As New TaskCompletionSource(Of ExchangeCircleQueuedBox)(TaskCreationOptions.RunContinuationsAsynchronously)
        SyncLock _circleGate
            _linkJoinWaiters(link.LinkId) = waiter
        End SyncLock
        Try
            Dim session As ExchangeControlSession = Await WaitForOnlineCircleSessionAsync(10000, ct).ConfigureAwait(False)
            If session Is Nothing OrElse Not session.OffersCircle() Then
                Return New ExchangeKitCircleJoinResult(If(session Is Nothing, ExchangeKitCircleOutcome.Offline, ExchangeKitCircleOutcome.NotOffered))
            End If
            Dim account As ExchangeAccount = _ports.Accounts.Load()
            If account Is Nothing Then Return New ExchangeKitCircleJoinResult(ExchangeKitCircleOutcome.EnrollmentFailed)
            Dim scopeBytes As Byte() = Nothing
            If Not session.TryBuildCurrentCircleScope(scopeBytes) Then
                Return New ExchangeKitCircleJoinResult(ExchangeKitCircleOutcome.BadInput, deviceId:=account.DeviceId)
            End If
            Using ownKey As ExchangeDeviceKey = KeyStore().TryLoad(account.DeviceId)
                If ownKey Is Nothing Then Return New ExchangeKitCircleJoinResult(ExchangeKitCircleOutcome.BadInput, deviceId:=account.DeviceId)
                Dim joinReq As ExchangeEnvelope = ExchangeCircleLinkJoiner.BuildJoinRequest(link, scopeBytes, account.DeviceId, ownKey.PublicKey)
                Dim reqReply As ExchangeEnvelope = Await session.RequestAsync(joinReq, {ExchangeEnvelopeTypes.CircleOk}, 10000, ct).ConfigureAwait(False)
                If reqReply Is Nothing Then
                    Return New ExchangeKitCircleJoinResult(ExchangeKitCircleOutcome.Offline, deviceId:=account.DeviceId)
                End If
                If reqReply.Is(ExchangeEnvelopeTypes.Refused) Then
                    Return New ExchangeKitCircleJoinResult(ExchangeKitCircleOutcome.Refused, deviceId:=account.DeviceId,
                                                           refusalReason:=ExchangeRefusals.WireName(reqReply.Refusal()))
                End If

                Dim queuedBox As ExchangeCircleQueuedBox = Nothing
                Dim deadline As Long = Environment.TickCount64 + 10000L
                While Environment.TickCount64 < deadline AndAlso queuedBox Is Nothing
                    If waiter.Task.IsCompleted Then
                        queuedBox = Await waiter.Task.ConfigureAwait(False)
                        Exit While
                    End If
                    Dim listed As ExchangeCircleBoxListResult = Await session.ListAllCircleBoxesAsync(ct).ConfigureAwait(False)
                    If listed.Succeeded Then
                        queuedBox = listed.Records.FirstOrDefault(
                            Function(b) b.Kind = ExchangeWire.CircleBoxKindJoin AndAlso String.Equals(b.ContextRef, link.LinkId, StringComparison.Ordinal))
                        If queuedBox IsNot Nothing Then Exit While
                    End If
                    Await Task.WhenAny(waiter.Task, Task.Delay(150, ct)).ConfigureAwait(False)
                End While
                If queuedBox Is Nothing Then
                    Return New ExchangeKitCircleJoinResult(ExchangeKitCircleOutcome.TimedOut, deviceId:=account.DeviceId)
                End If

                Using done As ExchangeCircleJoinCompleteResult = Await ExchangeCircleLinkJoiner.CompleteOnSessionAsync(
                    session, link, queuedBox, scopeBytes, account.DeviceId, ownKey,
                    TrustStore(), CircleStore(), ct, sourceFilePath).ConfigureAwait(False)
                    If done.Succeeded Then
                        OnCircleJoinedLocally(link.InviterDeviceId, session)
                        Return New ExchangeKitCircleJoinResult(ExchangeKitCircleOutcome.Ok, deviceId:=account.DeviceId,
                                                               circleId:=done.State.CircleId, epoch:=done.State.Epoch)
                    End If
                    Return New ExchangeKitCircleJoinResult(MapCircleJoinOutcomeForManager(done.Outcome), deviceId:=account.DeviceId)
                End Using
            End Using
        Finally
            SyncLock _circleGate
                _linkJoinWaiters.Remove(link.LinkId)
            End SyncLock
        End Try
    End Function

    ''' <summary>Starts a 6-digit SAS commit-before-reveal join toward <paramref name="approverDeviceId"/>.</summary>
    Friend Async Function StartCircleSasJoinAsync(approverDeviceId As String, ct As CancellationToken) As Task(Of ManagerCircleSasJoinHandle)
        Dim account As ExchangeAccount = _ports.Accounts.Load()
        Dim session As ExchangeControlSession
        SyncLock _gate
            session = _session
        End SyncLock
        If account Is Nothing OrElse session Is Nothing OrElse Not session.OffersCircle() OrElse Not session.Model.HasSnapshot Then
            Return Nothing
        End If
        Dim approverRec As ExchangeDeviceRecord = session.Model.Snapshot().Devices.FirstOrDefault(
            Function(d) d IsNot Nothing AndAlso String.Equals(d.DeviceId, approverDeviceId, StringComparison.Ordinal))
        If approverRec Is Nothing Then Return Nothing
        Dim scopeBytes As Byte() = Nothing
        If Not session.TryBuildCurrentCircleScope(scopeBytes) Then Return Nothing
        Using ownKey As ExchangeDeviceKey = KeyStore().TryLoad(account.DeviceId)
            If ownKey Is Nothing Then Return Nothing
            Dim joiner As New ExchangeCircleSasJoiner()
            Dim startRes As ExchangeCircleSasStepResult = joiner.Start(
                approverDeviceId, approverRec.E2eKem, scopeBytes, account.DeviceId, ownKey.Kem, Environment.TickCount64)
            If Not startRes.Succeeded OrElse startRes.Envelope Is Nothing Then
                joiner.Dispose()
                Return Nothing
            End If
            Dim handle As New ManagerCircleSasJoinHandle(Me, approverDeviceId, joiner, startRes.SessionId)
            SyncLock _circleGate
                _sasJoiners(handle.SessionId) = handle
            End SyncLock
            Dim sent As ExchangeEnvelope = Await session.RequestAsync(startRes.Envelope, {ExchangeEnvelopeTypes.CircleOk}, 10000, ct).ConfigureAwait(False)
            If sent Is Nothing OrElse Not sent.Is(ExchangeEnvelopeTypes.CircleOk) Then
                handle.Dispose()
                Return Nothing
            End If
            Return handle
        End Using
    End Function

    ''' <summary>One-act removal (P14): revokes member BEFORE rotating circle secret to E+1, republishes circle and re-seals.</summary>
    Friend Async Function RemoveCircleMemberAsync(targetDeviceId As String, ct As CancellationToken) As Task(Of ExchangeKitCircleRotationResult)
        Dim core As Tuple(Of ExchangeKitCircleRotationResult, Boolean) = Await RemoveCircleMemberCoreAsync(targetDeviceId, ct).ConfigureAwait(False)
        Return core.Item1
    End Function

    ''' <summary>FMSWIN-1595: revokes all program records of a computer with at most one circle rotation.</summary>
    Friend Function RemoveCircleMembersAsync(targetDeviceIds As IReadOnlyList(Of String), ct As CancellationToken) As Task(Of Integer)
        Return RemoveLongOfflineUnlinkedAsync(targetDeviceIds, ct)
    End Function

    Private Async Function RemoveCircleMemberCoreAsync(targetDeviceId As String, ct As CancellationToken) As Task(Of Tuple(Of ExchangeKitCircleRotationResult, Boolean))
        Dim account As ExchangeAccount = _ports.Accounts.Load()
        Dim session As ExchangeControlSession
        SyncLock _gate
            session = _session
        End SyncLock
        If account Is Nothing OrElse String.IsNullOrEmpty(targetDeviceId) Then
            Return Tuple.Create(New ExchangeKitCircleRotationResult(ExchangeKitCircleOutcome.NoCircleState), False)
        End If
        If String.Equals(targetDeviceId, account.DeviceId, StringComparison.Ordinal) Then
            If session IsNot Nothing AndAlso CircleStore().Exists() AndAlso Not IsLocallyFallenOut(session) Then
                Dim scopeSelf As Byte() = Nothing
                If session.TryBuildCurrentCircleScope(scopeSelf) Then
                    Using ownKeySelf As ExchangeDeviceKey = KeyStore().TryLoad(account.DeviceId)
                        If ownKeySelf IsNot Nothing Then
                            Dim undoRes As ExchangeCircleLocalUndoResult = Await ExchangeCircleLocalHandoverClient.UndoLocalJoinAsync(
                                session, CircleStore(), TrustStore(), account.DeviceId, ownKeySelf, scopeSelf, DateTimeOffset.UtcNow, ct).ConfigureAwait(False)
                            If undoRes.Succeeded Then
                                Await DisconnectAsync(retireIdentity:=True).ConfigureAwait(False)
                                RaiseCircleStateChanged()
                                Return Tuple.Create(New ExchangeKitCircleRotationResult(ExchangeKitCircleOutcome.Ok, undoRes.NewEpoch), True)
                            End If
                        End If
                    End Using
                End If
            End If
            Dim leftOk As Boolean = Await LeaveAccountAsync(ct).ConfigureAwait(False)
            Return Tuple.Create(New ExchangeKitCircleRotationResult(If(leftOk, ExchangeKitCircleOutcome.Ok, ExchangeKitCircleOutcome.RevokeFailed)), False)
        End If
        If session Is Nothing OrElse Not session.OffersCircle() Then
            Return Tuple.Create(New ExchangeKitCircleRotationResult(ExchangeKitCircleOutcome.NotOffered), False)
        End If
        Dim scopeBytes As Byte() = Nothing
        If Not session.TryBuildCurrentCircleScope(scopeBytes) Then
            Return Tuple.Create(New ExchangeKitCircleRotationResult(ExchangeKitCircleOutcome.BadInput), False)
        End If
        Using ownKey As ExchangeDeviceKey = KeyStore().TryLoad(account.DeviceId)
            If ownKey Is Nothing Then Return Tuple.Create(New ExchangeKitCircleRotationResult(ExchangeKitCircleOutcome.BadInput), False)
            Dim res As ExchangeCircleRotationResult = Await ExchangeCircleRotation.RemoveMemberAsync(
                session, CircleStore(), TrustStore(), account.DeviceId, ownKey, scopeBytes, targetDeviceId, DateTimeOffset.UtcNow,
                Async Function(newState, tok)
                    session.RefreshCircleRecipients()
                    Dim producer As IExchangeProducerHooks = _ports.Producer
                    If producer IsNot Nothing Then Await producer.OnWelcomeAsync(session, tok).ConfigureAwait(False)
                    RaiseCircleStateChanged()
                End Function,
                ct).ConfigureAwait(False)
            If res.Succeeded Then
                If res.Outcome = ExchangeCircleRotationOutcome.RevokedWithoutRotation Then
                    CurrentCircleRotation().UntrustMember(targetDeviceId)
                    ForgetCircleKnownMember(targetDeviceId)
                    session.RefreshCircleRecipients()
                    RaiseCircleStateChanged()
                    Return Tuple.Create(New ExchangeKitCircleRotationResult(ExchangeKitCircleOutcome.Ok, res.NewEpoch, 0, rotated:=False), False)
                End If
                CurrentCircleRotation().UntrustMember(targetDeviceId, CircleStore())
                ForgetCircleKnownMember(targetDeviceId)
                Return Tuple.Create(New ExchangeKitCircleRotationResult(ExchangeKitCircleOutcome.Ok, res.NewEpoch, res.RecipientCount), True)
            End If
            Dim out As ExchangeKitCircleOutcome
            Select Case res.Outcome
                Case ExchangeCircleRotationOutcome.NoCircleState : out = ExchangeKitCircleOutcome.NoCircleState
                Case ExchangeCircleRotationOutcome.EpochOverflow : out = ExchangeKitCircleOutcome.EpochOverflow
                Case ExchangeCircleRotationOutcome.RevokeFailed : out = ExchangeKitCircleOutcome.RevokeFailed
                Case ExchangeCircleRotationOutcome.BoxPutFailed : out = ExchangeKitCircleOutcome.Refused
                Case ExchangeCircleRotationOutcome.StoreFailed : out = ExchangeKitCircleOutcome.StoreFailed
                Case ExchangeCircleRotationOutcome.PublishFailed : out = ExchangeKitCircleOutcome.PublishFailed
                Case Else : out = ExchangeKitCircleOutcome.BadBox
            End Select
            Return Tuple.Create(New ExchangeKitCircleRotationResult(out, res.NewEpoch, res.RecipientCount,
                                                                    If(res.Refusal = ExchangeRefusal.Unknown, "", ExchangeRefusals.WireName(res.Refusal))), False)
        End Using
    End Function

    ''' <summary>Revokes a batch of long-offline unlinked records with at most one circle rotation if any belonged to the circle.</summary>
    Friend Async Function RemoveLongOfflineUnlinkedAsync(targetDeviceIds As IReadOnlyList(Of String), ct As CancellationToken) As Task(Of Integer)
        Dim account As ExchangeAccount = _ports.Accounts.Load()
        Dim session As ExchangeControlSession
        SyncLock _gate
            session = _session
        End SyncLock
        If account Is Nothing OrElse session Is Nothing OrElse targetDeviceIds Is Nothing OrElse targetDeviceIds.Count = 0 Then Return 0
        Dim scopeBytes As Byte() = Nothing
        session.TryBuildCurrentCircleScope(scopeBytes)
        Using ownKey As ExchangeDeviceKey = KeyStore().TryLoad(account.DeviceId)
            Dim removed As Integer = Await ExchangeCircleRotation.RemoveMembersBatchAsync(
                session, CircleStore(), TrustStore(), account.DeviceId, ownKey, scopeBytes, targetDeviceIds, DateTimeOffset.UtcNow,
                Async Function(newState, tok)
                    session.RefreshCircleRecipients()
                    Dim producer As IExchangeProducerHooks = _ports.Producer
                    If producer IsNot Nothing Then Await producer.OnWelcomeAsync(session, tok).ConfigureAwait(False)
                    RaiseCircleStateChanged()
                End Function,
                ct).ConfigureAwait(False)
            If removed > 0 Then
                Dim store As IExchangeCircleStore = CircleStore()
                For Each id As String In targetDeviceIds
                    If Not String.IsNullOrEmpty(id) AndAlso Not String.Equals(id, account.DeviceId, StringComparison.Ordinal) Then
                        CurrentCircleRotation().UntrustMember(id, store)
                        ForgetCircleKnownMember(id)
                    End If
                Next
                RaiseCircleStateChanged()
            End If
            Return removed
        End Using
    End Function

    Friend Sub TrustCircleMemberPersisted(deviceId As String)
        CurrentCircleRotation().TrustMember(deviceId, CircleStore())
    End Sub

    Private Sub RefreshCircleTrustFromSession(session As ExchangeControlSession)
        If session Is Nothing OrElse Not session.Model.HasSnapshot Then Return
        Dim store As IExchangeCircleStore = CircleStore()
        If store Is Nothing OrElse Not store.Exists() Then Return
        Dim account As ExchangeAccount = _ports.Accounts.Load()
        If account Is Nothing Then Return
        Dim state As ExchangeCircleState = Nothing
        If store.TryLoad(state) AndAlso state IsNot Nothing Then
            Using state
                Dim scopeBytes As Byte() = Nothing
                If session.TryBuildCurrentCircleScope(scopeBytes) Then
                    Dim healed As IReadOnlyList(Of String) = CurrentCircleRotation().RefreshTrustedMembersAndHeal(
                        state, scopeBytes, session.Model.Snapshot(), account.DeviceId, TrustStore(), store)
                    If healed.Count > 0 Then
                        For Each hId As String In healed
                            session.NotifyCircleMemberHealed(hId)
                        Next
                        RaiseCircleStateChanged()
                    End If
                End If
            End Using
        End If
    End Sub

    Friend Sub OnCircleLinkJoinApproved(joinerDeviceId As String, session As ExchangeControlSession)
        CurrentCircleRotation().LiftRemovedAndTrustMember(joinerDeviceId, CircleStore())
        session?.NotifyCircleMemberHealed(joinerDeviceId)
        RaiseCircleStateChanged()
    End Sub

    Friend Sub OnCircleJoinedLocally(inviterDeviceId As String, session As ExchangeControlSession)
        ResetCircleKnownMembers()
        ResetCircleRotation().TrustMember(inviterDeviceId, CircleStore())
        RefreshCircleTrustFromSession(session)
        If session IsNot Nothing AndAlso session.Model.HasSnapshot Then
            ObserveCircleDirectoryForNotice(session, Array.Empty(Of String)(), String.Empty)
        End If
        SetLocalAccessModePersonal()
        session?.RefreshCircleRecipients()
        EnsureLocalHandoverServerStarted(session)
        PublishPersonalOffered()
        RaiseCircleStateChanged()
    End Sub

    ''' <summary>Publishes the offered drives and folders right after linking. The running Share Manager sets it; without it
    ''' (a test, another host) linking touches no worker and no stored list.</summary>
    Friend Shared Property PersonalOfferedPublisher As Action

    Private Sub PublishPersonalOffered()
        Try
            If _ports.OnPersonalOfferedApply IsNot Nothing Then
                _ports.OnPersonalOfferedApply.Invoke()
            Else
                PersonalOfferedPublisher?.Invoke()
            End If
        Catch ex As Exception
            _ports.Log.Invoke("Exchange agent: the offered folders were not published after linking: " & ex.GetType().Name)
        End Try
    End Sub

    Private Function ResolveViewerLocalHandoverPipeName() As String
        Return If(String.IsNullOrEmpty(_ports.ViewerLocalHandoverPipeName),
                  ExchangeCircleLocalPipe.ViewerPipeName(),
                  _ports.ViewerLocalHandoverPipeName)
    End Function

    Private Function ResolveHandoverCandidatePipes(preferViewerFirst As Boolean) As String()
        Dim configured As New List(Of String)(2)
        If Not String.IsNullOrEmpty(_ports.ViewerLocalHandoverPipeName) OrElse
           Not String.IsNullOrEmpty(_ports.LocalHandoverPipeName) Then
            If preferViewerFirst Then
                If Not String.IsNullOrEmpty(_ports.ViewerLocalHandoverPipeName) Then configured.Add(_ports.ViewerLocalHandoverPipeName)
                If Not String.IsNullOrEmpty(_ports.LocalHandoverPipeName) Then configured.Add(_ports.LocalHandoverPipeName)
            Else
                If Not String.IsNullOrEmpty(_ports.LocalHandoverPipeName) Then configured.Add(_ports.LocalHandoverPipeName)
                If Not String.IsNullOrEmpty(_ports.ViewerLocalHandoverPipeName) Then configured.Add(_ports.ViewerLocalHandoverPipeName)
            End If
        ElseIf preferViewerFirst Then
            configured.Add(ExchangeCircleLocalPipe.ViewerPipeName())
            configured.Add(ExchangeCircleLocalPipe.PipeName())
        Else
            configured.Add(ExchangeCircleLocalPipe.PipeName())
            configured.Add(ExchangeCircleLocalPipe.ViewerPipeName())
        End If
        Dim normalized As String() = ExchangeCircleLocalPipe.NormalizePipeNames(configured, fallbackToDefaults:=False)
        Dim hostedPipe As String = ""
        SyncLock _circleGate
            If _localHandoverServer IsNot Nothing Then hostedPipe = _localHandoverServer.PipeName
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

    Private Sub EnableSharePublishingAfterSwitch()
        Try
            If _ports.OnEnableSharePublishing IsNot Nothing Then
                _ports.OnEnableSharePublishing.Invoke()
            ElseIf Me.Publisher IsNot Nothing Then
                Me.Publisher.Settings.SetPublishShares(True)
                Me.Publisher.Notify()
            End If
        Catch ex As Exception
            _ports.Log.Invoke("Exchange agent: share publishing was not enabled after switch: " & ex.GetType().Name)
        End Try
    End Sub

    Private Shared Function IsSameExchangeAccount(viewerServer As String, viewerLogin As String, viewerFp As String,
                                                  existing As ExchangeAccount) As Boolean
        If existing Is Nothing Then Return False
        Dim viewerIdentity As String = ExchangeEntryStore.IdentityOf(viewerServer, viewerLogin)
        Dim existingIdentity As String = ExchangeEntryStore.IdentityOf(existing.Server, existing.Login)
        If String.Equals(viewerIdentity, existingIdentity, StringComparison.Ordinal) Then Return True
        Dim loginA As String = If(viewerLogin, "").Trim()
        Dim loginB As String = If(existing.Login, "").Trim()
        If loginA.Length > 0 AndAlso
           String.Equals(loginA, loginB, StringComparison.OrdinalIgnoreCase) AndAlso
           ExchangeTrust.IsFingerprint(viewerFp) AndAlso
           String.Equals(viewerFp, existing.Pin, StringComparison.Ordinal) Then
            Return True
        End If
        Return False
    End Function

    Private Shared Function IsUsableViewerEnrollInfo(info As ExchangeCircleLocalEnrollInfo) As Boolean
        If info Is Nothing Then Return False
        Dim address As ExchangeServerAddress = Nothing
        If Not ExchangeServerAddress.TryParse(info.Endpoint, address) Then Return False
        If String.IsNullOrWhiteSpace(info.Login) OrElse String.IsNullOrWhiteSpace(info.PairingCode) Then Return False
        If info.Fingerprint.Length > 0 AndAlso Not ExchangeTrust.IsFingerprint(info.Fingerprint) Then Return False
        Return True
    End Function

    ''' <summary>Dormant read-only mismatch detector comparing Share Manager's account store with viewer active circle entries.</summary>
    Friend Function DetectViewerAccountMismatch() As ExchangeAccountMismatchReport
        Return ExchangeAccountMismatch.Detect(_ports.Accounts, If(_ports.ViewerEntries, ExchangeEntryStore.CreateDefault()))
    End Function

    ''' <summary>Handles ::fms-circle-notify::: auto-joins when unconfigured and not declined; when already configured,
    ''' never replaces or mutates the existing account and only raises CircleStateChanged.</summary>
    Friend Async Function HandleCircleNotifyAsync(ct As CancellationToken) As Task(Of Boolean)
        If _disposed Then Return False
        If _ports.Accounts.IsConfigured() Then
            RaiseCircleStateChanged()
            Return False
        End If
        Return Await TryAutoJoinFromViewerAsync(ct).ConfigureAwait(False)
    End Function

    ''' <summary>Automatically joins the viewer's circle over ViewerPipeName() when Share Manager has NO configured account
    ''' and has not declined local join.</summary>
    Friend Async Function TryAutoJoinFromViewerAsync(ct As CancellationToken) As Task(Of Boolean)
        If _disposed OrElse _ports.Accounts.IsConfigured() OrElse _ports.Accounts.LocalJoinDeclined() Then Return False
        If Interlocked.CompareExchange(_viewerCircleOpInFlight, 1, 0) <> 0 Then Return False
        Try
            Dim candidatePipes As String() = ResolveHandoverCandidatePipes(preferViewerFirst:=True)
            Using infoRes As ExchangeCircleLocalEnrollResult = Await ExchangeCircleLocalHandoverClient.RequestEnrollInfoFromPipesAsync(
                candidatePipes, ct, connectTimeoutMs:=1000, validateInfo:=AddressOf IsUsableViewerEnrollInfo).ConfigureAwait(False)
                If Not infoRes.Succeeded Then Return False
                If _ports.Accounts.IsConfigured() OrElse _ports.Accounts.LocalJoinDeclined() Then Return False
                Dim info As ExchangeCircleLocalEnrollInfo = infoRes.Info
                Dim req As New ExchangeEnrollRequest With {
                    .Server = info.Endpoint,
                    .Login = info.Login,
                    .PairingCode = info.PairingCode,
                    .DeviceName = "",
                    .PlatformValid = (info.Fingerprint.Length = 0),
                    .AcceptedFingerprint = info.Fingerprint,
                    .ForceFreshDeviceId = CircleStore().Exists() OrElse _ports.Accounts.IsDeviceIdRefused()}
                Dim enrollRes As ExchangeEnrollResult = Await EnrollAsync(req, ct).ConfigureAwait(False)
                If enrollRes.Outcome <> ExchangeEnrollOutcome.Enrolled Then
                    RaiseCircleStateChanged()
                    Return False
                End If
            End Using

            Dim enrolledAccount As ExchangeAccount = _ports.Accounts.Load()
            If enrolledAccount Is Nothing Then Return False
            RetainedPeersStore().CaptureOnce(enrolledAccount.DeviceId, Array.Empty(Of KeyValuePair(Of String, String))())

            Dim session As ExchangeControlSession = Await WaitForOnlineCircleSessionAsync(10000, ct).ConfigureAwait(False)
            If session Is Nothing OrElse Not session.OffersCircle() Then Return False
            Dim scopeBytes As Byte() = Nothing
            If Not session.TryBuildCurrentCircleScope(scopeBytes) Then Return False
            Using ownKey As ExchangeDeviceKey = KeyStore().TryLoad(enrolledAccount.DeviceId)
                If ownKey Is Nothing Then Return False
                Dim joinRes As ExchangeCircleLocalJoinResult = Await ExchangeCircleLocalHandoverClient.RequestBestLocalJoinFromPipesAsync(
                    candidatePipes, enrolledAccount.DeviceId, ownKey.Kem,
                    {ExchangeCircleConstants.CapabilityE2e, ExchangeCircleConstants.CapabilityCircle},
                    scopeBytes, ownKey, TrustStore(), session.Model.Snapshot(), ct, connectTimeoutMs:=1000).ConfigureAwait(False)
                If Not joinRes.Succeeded Then Return False
                Using done As ExchangeCircleJoinCompleteResult = Await ExchangeCircleLocalHandoverClient.CompleteLocalJoinOnSessionAsync(
                    session, joinRes.Reply, scopeBytes, enrolledAccount.DeviceId, ownKey,
                    TrustStore(), CircleStore(), ct).ConfigureAwait(False)
                    If Not done.Succeeded Then Return False
                    EnableSharePublishingAfterSwitch()
                    OnCircleJoinedLocally(joinRes.Reply.InviterDeviceId, session)
                    Return True
                End Using
            End Using
        Catch ex As OperationCanceledException
            Return False
        Catch ex As Exception
            _ports.Log.Invoke("Exchange agent: viewer circle auto-join failed - " & ex.GetType().Name)
            Return False
        Finally
            Interlocked.Exchange(_viewerCircleOpInFlight, 0)
        End Try
    End Function

    ''' <summary>Explicit user-triggered switch to the viewer's circle account.
    ''' Step 1 acquires valid enrollment info from ViewerPipeName() BEFORE mutating any existing account store.
    ''' Step 2 disconnects locally without account-delete, rotates device id if different account, enrolls via pairing code,
    ''' completes circle-local-join, sets Personal mode, enables publishing, applies offered folders, and starts local handover.</summary>
    Friend Async Function SwitchToViewerAccountAsync(ct As CancellationToken) As Task(Of Boolean)
        If _disposed Then Return False
        If Interlocked.CompareExchange(_viewerCircleOpInFlight, 1, 0) <> 0 Then Return False
        Try
            Dim candidatePipes As String() = ResolveHandoverCandidatePipes(preferViewerFirst:=True)
            Using infoRes As ExchangeCircleLocalEnrollResult = Await ExchangeCircleLocalHandoverClient.RequestEnrollInfoFromPipesAsync(
                candidatePipes, ct, connectTimeoutMs:=1500, validateInfo:=AddressOf IsUsableViewerEnrollInfo).ConfigureAwait(False)
                If Not infoRes.Succeeded Then
                    _ports.Log.Invoke("Exchange agent: circle switch aborted before mutation (" & infoRes.Outcome.ToString() & ")")
                    Return False
                End If
                Dim info As ExchangeCircleLocalEnrollInfo = infoRes.Info

                Dim previousAccount As ExchangeAccount = _ports.Accounts.Load()
                Dim isDifferentAccount As Boolean = previousAccount IsNot Nothing AndAlso
                    Not IsSameExchangeAccount(info.Endpoint, info.Login, info.Fingerprint, previousAccount)

                If previousAccount IsNot Nothing Then
                    Await DisconnectAsync().ConfigureAwait(False)
                End If
                If isDifferentAccount Then
                    _ports.Accounts.MarkDeviceIdRefused()
                End If

                Dim req As New ExchangeEnrollRequest With {
                    .Server = info.Endpoint,
                    .Login = info.Login,
                    .PairingCode = info.PairingCode,
                    .DeviceName = "",
                    .PlatformValid = (info.Fingerprint.Length = 0),
                    .AcceptedFingerprint = info.Fingerprint,
                    .ForceFreshDeviceId = CircleStore().Exists() OrElse _ports.Accounts.IsDeviceIdRefused()}
                Dim enrollRes As ExchangeEnrollResult = Await EnrollAsync(req, ct).ConfigureAwait(False)
                If enrollRes.Outcome <> ExchangeEnrollOutcome.Enrolled Then
                    RaiseCircleStateChanged()
                    Return False
                End If
            End Using

            Dim enrolledAccount As ExchangeAccount = _ports.Accounts.Load()
            If enrolledAccount Is Nothing Then Return False
            RetainedPeersStore().CaptureOnce(enrolledAccount.DeviceId, Array.Empty(Of KeyValuePair(Of String, String))())

            Dim session As ExchangeControlSession = Await WaitForOnlineCircleSessionAsync(10000, ct).ConfigureAwait(False)
            If session Is Nothing OrElse Not session.OffersCircle() Then
                RaiseCircleStateChanged()
                Return False
            End If
            Dim scopeBytes As Byte() = Nothing
            If Not session.TryBuildCurrentCircleScope(scopeBytes) Then
                RaiseCircleStateChanged()
                Return False
            End If
            Using ownKey As ExchangeDeviceKey = KeyStore().TryLoad(enrolledAccount.DeviceId)
                If ownKey Is Nothing Then
                    RaiseCircleStateChanged()
                    Return False
                End If
                Dim joinRes As ExchangeCircleLocalJoinResult = Await ExchangeCircleLocalHandoverClient.RequestBestLocalJoinFromPipesAsync(
                    candidatePipes, enrolledAccount.DeviceId, ownKey.Kem,
                    {ExchangeCircleConstants.CapabilityE2e, ExchangeCircleConstants.CapabilityCircle},
                    scopeBytes, ownKey, TrustStore(), session.Model.Snapshot(), ct, connectTimeoutMs:=1500).ConfigureAwait(False)
                If Not joinRes.Succeeded Then
                    RaiseCircleStateChanged()
                    Return False
                End If
                Using done As ExchangeCircleJoinCompleteResult = Await ExchangeCircleLocalHandoverClient.CompleteLocalJoinOnSessionAsync(
                    session, joinRes.Reply, scopeBytes, enrolledAccount.DeviceId, ownKey,
                    TrustStore(), CircleStore(), ct).ConfigureAwait(False)
                    If Not done.Succeeded Then
                        RaiseCircleStateChanged()
                        Return False
                    End If
                    EnableSharePublishingAfterSwitch()
                    OnCircleJoinedLocally(joinRes.Reply.InviterDeviceId, session)
                    Return True
                End Using
            End Using
        Catch ex As OperationCanceledException
            Return False
        Catch ex As Exception
            _ports.Log.Invoke("Exchange agent: viewer circle switch failed - " & ex.GetType().Name)
            Return False
        Finally
            Interlocked.Exchange(_viewerCircleOpInFlight, 0)
        End Try
    End Function

    Private Async Function WaitForOnlineCircleSessionAsync(timeoutMs As Integer, ct As CancellationToken) As Task(Of ExchangeControlSession)
        Dim deadline As Long = Environment.TickCount64 + Math.Max(1000, timeoutMs)
        While Environment.TickCount64 < deadline AndAlso Not ct.IsCancellationRequested
            Dim session As ExchangeControlSession
            SyncLock _gate
                session = _session
            End SyncLock
            If session IsNot Nothing AndAlso session.State = ExchangeAgentState.Online AndAlso session.Model.HasSnapshot Then
                Return session
            End If
            Await Task.Delay(100, ct).ConfigureAwait(False)
        End While
        Return Nothing
    End Function

    Private Sub OnCircleWelcome(session As ExchangeControlSession)
        RefreshCircleTrustFromSession(session)
        EnsureLocalHandoverServerStarted(session)
        RaiseCircleStateChanged()
    End Sub

    Private Sub OnCircleSessionChanged(session As ExchangeControlSession)
        If session IsNot Nothing AndAlso session.State = ExchangeAgentState.Online Then
            EnsureLocalHandoverServerStarted(session)
        End If
        RaiseCircleStateChanged()
    End Sub

    Private Function LoadPriorTrustedMemberIds(ByRef circleId As String) As IReadOnlyList(Of String)
        circleId = String.Empty
        Dim state As ExchangeCircleState = Nothing
        If Not CircleStore().TryLoad(state) OrElse state Is Nothing Then Return Array.Empty(Of String)()
        Using state
            circleId = state.CircleId
            Return If(state.TrustedMemberIds, Array.Empty(Of String)())
        End Using
    End Function

    Private Sub ResetCircleKnownMembers()
        _joinCoalescer.Reset()
        KnownMembersStore().Clear()
    End Sub

    Private Sub ForgetCircleKnownMember(deviceId As String)
        If String.IsNullOrEmpty(deviceId) Then Return
        _joinCoalescer.Forget(deviceId)
        KnownMembersStore().Forget(deviceId)
    End Sub

    Private Sub ObserveCircleDirectoryForNotice(session As ExchangeControlSession,
                                                priorTrusted As IReadOnlyList(Of String),
                                                priorCircleId As String)
        If session Is Nothing OrElse Not session.Model.HasSnapshot Then Return
        Dim account As ExchangeAccount = _ports.Accounts.Load()
        If account Is Nothing Then Return
        Dim state As ExchangeCircleState = Nothing
        If Not CircleStore().TryLoad(state) OrElse state Is Nothing Then Return
        Using state
            Dim circleId As String = If(String.IsNullOrEmpty(state.CircleId), priorCircleId, state.CircleId)
            Dim sameCircleIds As IReadOnlyList(Of String) = ExchangeCircleKnownMembers.CollectSameCircleIds(
                session.Model.Snapshot(), account.DeviceId, state)
            Dim knownStore As IExchangeCircleKnownMembersStore = KnownMembersStore()
            If IsLocallyFallenOut(session) Then
                If Not knownStore.HasMemory(circleId) Then
                    _joinCoalescer.Observe(Array.Empty(Of ManagerMyDeviceItem)(), priorTrusted, circleId,
                                           knownStore, sameCircleIds, state.RemovedDeviceIds)
                End If
                Return
            End If
            Dim ownComputerName As String = If(account.DeviceName, String.Empty).Trim()
            If ownComputerName.Length = 0 AndAlso Not String.IsNullOrEmpty(account.DeviceId) Then
                Dim dirSnap As ExchangeDirectorySnapshot = session.Model.Snapshot()
                If dirSnap IsNot Nothing AndAlso dirSnap.Devices IsNot Nothing Then
                    For Each d As ExchangeDeviceRecord In dirSnap.Devices
                        If d IsNot Nothing AndAlso String.Equals(d.DeviceId, account.DeviceId, StringComparison.Ordinal) Then
                            ownComputerName = If(d.DeviceName, String.Empty).Trim()
                            Exit For
                        End If
                    Next
                End If
            End If
            If ownComputerName.Length = 0 Then ownComputerName = Environment.MachineName
            Dim snap As ManagerMyDevicesSnapshot = GetMyDevicesSnapshot()
            Dim notice As ManagerJoinNotice = _joinCoalescer.Observe(
                snap.LinkedMembers, priorTrusted, circleId,
                knownStore, sameCircleIds, state.RemovedDeviceIds,
                ownComputerName:=ownComputerName)
            If notice IsNot Nothing Then
                _ports.OnCircleJoinNotice?.Invoke(notice)
            End If
        End Using
    End Sub

    Private Sub OnCircleDirectoryChanged(session As ExchangeControlSession)
        If session Is Nothing OrElse Not CircleStore().Exists() Then Return
        Dim account As ExchangeAccount = _ports.Accounts.Load()
        If account Is Nothing OrElse Not session.Model.HasSnapshot Then Return
        Dim priorCircleId As String = String.Empty
        Dim priorTrusted As IReadOnlyList(Of String) = LoadPriorTrustedMemberIds(priorCircleId)
        RefreshCircleTrustFromSession(session)
        TriggerAutoRepairIfFallenOut(session)
        ObserveCircleDirectoryForNotice(session, priorTrusted, priorCircleId)
        RaiseCircleStateChanged()
    End Sub

    Friend Function IsLocallyFallenOut(session As ExchangeControlSession) As Boolean
        If session Is Nothing OrElse Not session.OffersCircle() OrElse Not session.Model.HasSnapshot Then Return False
        Dim account As ExchangeAccount = _ports.Accounts.Load()
        If account Is Nothing Then Return False
        Dim state As ExchangeCircleState = Nothing
        If Not CircleStore().TryLoad(state) OrElse state Is Nothing Then Return False
        Using state
            Dim scopeBytes As Byte() = Nothing
            If Not session.TryBuildCurrentCircleScope(scopeBytes) Then Return False
            Return ExchangeCircleLocalRepair.CheckFallenOut(
                state, scopeBytes, session.Model.Snapshot(), account.DeviceId, TrustStore()).IsFallenOut
        End Using
    End Function

    Friend Function IsBehindNow() As Boolean
        Dim session As ExchangeControlSession
        SyncLock _gate
            session = _session
        End SyncLock
        Return IsLocallyFallenOut(session)
    End Function

    Private Sub DropUnusedLinkInvites()
        Dim invites As List(Of ManagerCircleLinkInvite)
        SyncLock _circleGate
            invites = _linkInvites.Values.ToList()
            _linkInvites.Clear()
        End SyncLock
        For Each inv As ManagerCircleLinkInvite In invites
            inv.Dispose()
        Next
    End Sub

    Private Sub CancelActiveSasPromptForBehind()
        Dim cts As CancellationTokenSource
        SyncLock _circleGate
            cts = _activeSasPromptCts
        End SyncLock
        If cts IsNot Nothing Then
            Try : cts.Cancel() : Catch : End Try
        End If
    End Sub

    Friend Sub EnforceBehindGuards()
        StopLocalHandoverServer()
        DropUnusedLinkInvites()
        CancelActiveSasPromptForBehind()
    End Sub

    Private Sub TriggerAutoRepairIfFallenOut(session As ExchangeControlSession)
        If session Is Nothing OrElse Not session.OffersCircle() OrElse Not session.Model.HasSnapshot Then Return
        Dim account As ExchangeAccount = _ports.Accounts.Load()
        If account Is Nothing OrElse IsGuestAccountNow(account, session) Then Return
        Dim state As ExchangeCircleState = Nothing
        If Not CircleStore().TryLoad(state) OrElse state Is Nothing Then Return
        Using state
            Dim scopeBytes As Byte() = Nothing
            If Not session.TryBuildCurrentCircleScope(scopeBytes) Then Return
            Dim check As ExchangeCircleFallenOutCheck = ExchangeCircleLocalRepair.CheckFallenOut(
                state, scopeBytes, session.Model.Snapshot(), account.DeviceId, TrustStore())
            If Not check.IsFallenOut Then Return
            EnforceBehindGuards()
            If Not _localRepairPacer.CanAttemptNow(state.CircleId, state.Epoch) Then Return
        End Using
        Dim unused As Task = Task.Run(Function() TryAutoRepairFromSamePcAsync(session, CancellationToken.None))
    End Sub

    ''' <summary>Silently repairs fallen-out Share Manager circle state from a running linked same-PC sibling.</summary>
    Friend Async Function TryAutoRepairFromSamePcAsync(session As ExchangeControlSession,
                                                       ct As CancellationToken) As Task(Of ExchangeCircleLocalRepairResult)
        Dim account As ExchangeAccount = _ports.Accounts.Load()
        If account Is Nothing OrElse session Is Nothing OrElse Not session.OffersCircle() OrElse
           Not session.Model.HasSnapshot OrElse IsGuestAccountNow(account, session) OrElse
           Not CircleStore().Exists() Then
            Return New ExchangeCircleLocalRepairResult(ExchangeCircleLocalRepairOutcome.NotFallenOut)
        End If
        Dim scopeBytes As Byte() = Nothing
        If Not session.TryBuildCurrentCircleScope(scopeBytes) Then
            Return New ExchangeCircleLocalRepairResult(ExchangeCircleLocalRepairOutcome.NotFallenOut)
        End If
        If IsLocallyFallenOut(session) Then
            EnforceBehindGuards()
        End If
        Using ownKey As ExchangeDeviceKey = KeyStore().TryLoad(account.DeviceId)
            If ownKey Is Nothing Then
                Return New ExchangeCircleLocalRepairResult(ExchangeCircleLocalRepairOutcome.NotFallenOut)
            End If
            Dim candidatePipes As String() = ResolveHandoverCandidatePipes(preferViewerFirst:=False)
            Dim res As ExchangeCircleLocalRepairResult = Await ExchangeCircleLocalRepair.TryAutoRepairFromPipesAsync(
                session, CircleStore(), TrustStore(), CurrentCircleRotation(), _localRepairPacer,
                account.DeviceId, ownKey, scopeBytes, DateTimeOffset.UtcNow,
                Async Function(newState, tok)
                    session.RefreshCircleRecipients()
                    Dim producer As IExchangeProducerHooks = _ports.Producer
                    If producer IsNot Nothing Then Await producer.OnWelcomeAsync(session, tok).ConfigureAwait(False)
                    EnsureLocalHandoverServerStarted(session)
                    RaiseCircleStateChanged()
                End Function,
                ct,
                pipeNames:=candidatePipes,
                onRepairedResetProcessor:=Function()
                                              ResetCircleKnownMembers()
                                              Return ResetCircleRotation()
                                          End Function).ConfigureAwait(False)
            If res.Outcome = ExchangeCircleLocalRepairOutcome.Repaired Then
                If session.Model.HasSnapshot Then
                    ObserveCircleDirectoryForNotice(session, Array.Empty(Of String)(), String.Empty)
                End If
                _ports.Log.Invoke("Exchange agent: circle repaired via same-PC sibling")
            ElseIf res.Outcome = ExchangeCircleLocalRepairOutcome.Refused AndAlso
                   String.Equals(res.ErrorToken, ExchangeCircleLocalPipe.ErrorRemoved, StringComparison.OrdinalIgnoreCase) Then
                _ports.Accounts.RetireDeviceId(account.Server, account.Login, account.Pin, account.DeviceId)
                RaiseCircleStateChanged()
                _ports.Log.Invoke("Exchange agent: local circle repair stopped because this device was removed")
            End If
            Return res
        End Using
    End Function

    Private Sub EnsureLocalHandoverServerStarted(session As ExchangeControlSession)
        If session Is Nothing OrElse Not session.OffersCircle() Then Return
        Dim account As ExchangeAccount = _ports.Accounts.Load()
        If account Is Nothing OrElse IsGuestAccountNow(account, session) Then Return
        If Not CircleStore().Exists() Then Return
        If IsLocallyFallenOut(session) Then
            EnforceBehindGuards()
            Return
        End If

        SyncLock _circleGate
            If _localHandoverServer IsNot Nothing Then Return
            Dim capturedSession As ExchangeControlSession = session
            Dim capturedDeviceId As String = account.DeviceId
            Dim capturedAccount As ExchangeAccount = account
            Try
                Dim server As New ExchangeCircleLocalHandoverServer(
                    capturedDeviceId,
                    Function() KeyStore().TryLoad(capturedDeviceId),
                    CircleStore(),
                    TrustStore(),
                    Function()
                        Dim s As Byte() = Nothing
                        capturedSession.TryBuildCurrentCircleScope(s)
                        Return s
                    End Function,
                    pipeName:=_ports.LocalHandoverPipeName,
                    prepareEnrollAsync:=Async Function(token)
                                            Dim pairing As ExchangePairingResult = Await capturedSession.RequestPairingCodeAsync(token).ConfigureAwait(False)
                                            If Not pairing.Succeeded Then Return Nothing
                                            Dim ep As String = If(String.IsNullOrWhiteSpace(capturedSession.PublicEndpoint),
                                                                  capturedAccount.Server,
                                                                  capturedSession.PublicEndpoint)
                                            Return New ExchangeCircleLocalEnrollInfo(ep, capturedAccount.Pin, capturedAccount.Login, pairing.Code)
                                        End Function,
                    log:=_ports.Log,
                    onSiblingJoined:=Sub(sibId)
                                         CurrentCircleRotation().TrustMember(sibId, CircleStore())
                                         RaiseCircleStateChanged()
                                         _ports.OnCircleJoinNotice?.Invoke(
                                             ManagerJoinNoticeCoalescer.BuildSamePcJoinedNotice(ProductNames.Compact, sibId))
                                     End Sub,
                    onSiblingRepaired:=Sub(sibId)
                                           CurrentCircleRotation().TrustMember(sibId, CircleStore())
                                           RaiseCircleStateChanged()
                                       End Sub,
                    isBehind:=Function()
                                  Dim liveNow As ExchangeControlSession
                                  SyncLock _gate
                                      liveNow = If(_session, capturedSession)
                                  End SyncLock
                                  Return IsLocallyFallenOut(liveNow)
                              End Function)
                server.Start()
                _localHandoverServer = server
            Catch ex As Exception When TypeOf ex Is IO.IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is InvalidOperationException
                _ports.Log.Invoke("Exchange agent: local handover pipe not started: " & ex.GetType().Name)
            End Try
        End SyncLock
    End Sub

    Private Sub StopLocalHandoverServer()
        Dim srv As ExchangeCircleLocalHandoverServer
        SyncLock _circleGate
            srv = _localHandoverServer
            _localHandoverServer = Nothing
        End SyncLock
        If srv IsNot Nothing Then
            Try : srv.Dispose() : Catch : End Try
        End If
    End Sub

    Private Sub DisposeCircleState()
        StopCircleRuntimeHandles()
    End Sub

    Private Sub HandleCircleJoinRequest(session As ExchangeControlSession, message As ExchangeEnvelope)
        HandleCircleControlMessage(session, message)
    End Sub

    Private Sub StopCircleRuntimeHandles()
        StopLocalHandoverServer()
        _localRepairPacer.Reset()
        ResetCircleRotation()
        Dim invites As List(Of ManagerCircleLinkInvite)
        Dim joiners As List(Of ManagerCircleSasJoinHandle)
        Dim approver As ExchangeCircleSasApprover
        SyncLock _circleGate
            invites = _linkInvites.Values.ToList()
            _linkInvites.Clear()
            joiners = _sasJoiners.Values.ToList()
            _sasJoiners.Clear()
            approver = _sasApprover
            _sasApprover = Nothing
        End SyncLock
        For Each inv As ManagerCircleLinkInvite In invites
            inv.Dispose()
        Next
        For Each j As ManagerCircleSasJoinHandle In joiners
            j.Dispose()
        Next
        approver?.Dispose()
    End Sub

    Private Sub ForgetCircleState()
        StopCircleRuntimeHandles()
        ResetCircleKnownMembers()
        Try : CircleStore().TryDelete() : Catch : End Try
        RaiseCircleStateChanged()
    End Sub

    Private Shared Function IsCircleControlFrame(message As ExchangeEnvelope) As Boolean
        If message Is Nothing Then Return False
        Return message.Is(ExchangeEnvelopeTypes.CircleJoinRequest) OrElse
               message.Is(ExchangeEnvelopeTypes.CircleSasStart) OrElse
               message.Is(ExchangeEnvelopeTypes.CircleSasReveal) OrElse
               message.Is(ExchangeEnvelopeTypes.CircleSasAccept) OrElse
               message.Is(ExchangeEnvelopeTypes.CircleSasAbort)
    End Function

    Private Sub HandleCircleControlMessage(session As ExchangeControlSession, message As ExchangeEnvelope)
        Dim account As ExchangeAccount = _ports.Accounts.Load()
        If account Is Nothing OrElse session Is Nothing OrElse message Is Nothing Then Return
        If message.Is(ExchangeEnvelopeTypes.CircleJoinRequest) Then
            If IsLocallyFallenOut(session) Then
                EnforceBehindGuards()
                Return
            End If
            Dim linkId As String = message.Text("linkId")
            Dim invite As ManagerCircleLinkInvite = Nothing
            SyncLock _circleGate
                _linkInvites.TryGetValue(linkId, invite)
            End SyncLock
            If invite IsNot Nothing Then
                Dim unused As Task = Task.Run(Function() invite.HandleJoinRequestAsync(
                    session, message, CircleStore(), TrustStore(), account.DeviceId,
                    Function() KeyStore().TryLoad(account.DeviceId)))
            End If
        ElseIf message.Is(ExchangeEnvelopeTypes.CircleSasStart) OrElse message.Is(ExchangeEnvelopeTypes.CircleSasReveal) Then
            If Not CircleStore().Exists() OrElse IsGuestAccountNow(account, session) Then Return
            If IsLocallyFallenOut(session) Then
                EnforceBehindGuards()
                Return
            End If
            Dim unused As Task = Task.Run(Function() HandleIncomingSasAsync(session, account, message))
        ElseIf message.Is(ExchangeEnvelopeTypes.CircleSasAccept) OrElse message.Is(ExchangeEnvelopeTypes.CircleSasAbort) Then
            Dim sid As String = message.Text("sessionId")
            Dim joiner As ManagerCircleSasJoinHandle = Nothing
            SyncLock _circleGate
                _sasJoiners.TryGetValue(sid, joiner)
            End SyncLock
            If joiner IsNot Nothing Then
                Dim unused As Task = Task.Run(Function() joiner.HandleMessageAsync(session, message))
            End If
        End If
    End Sub

    Private Async Function HandleIncomingSasAsync(session As ExchangeControlSession,
                                                  account As ExchangeAccount,
                                                  message As ExchangeEnvelope) As Task
        Dim scopeBytes As Byte() = Nothing
        If Not session.TryBuildCurrentCircleScope(scopeBytes) OrElse Not session.Model.HasSnapshot Then Return
        If IsLocallyFallenOut(session) Then
            EnforceBehindGuards()
            Return
        End If
        Dim approver As ExchangeCircleSasApprover
        SyncLock _circleGate
            If _sasApprover Is Nothing Then _sasApprover = New ExchangeCircleSasApprover()
            approver = _sasApprover
        End SyncLock

        Dim nowMono As Long = Environment.TickCount64
        If message.Is(ExchangeEnvelopeTypes.CircleSasStart) Then
            Dim joinerId As String = message.Text("fromDeviceId")
            Dim joinerRec As ExchangeDeviceRecord = session.Model.Snapshot().Devices.FirstOrDefault(
                Function(d) d IsNot Nothing AndAlso String.Equals(d.DeviceId, joinerId, StringComparison.Ordinal))
            If joinerRec Is Nothing Then Return
            Dim stepRes As ExchangeCircleSasStepResult = approver.HandleStart(message, joinerRec, scopeBytes, nowMono)
            If stepRes.Succeeded AndAlso stepRes.Envelope IsNot Nothing Then
                Await session.RequestAsync(stepRes.Envelope, {ExchangeEnvelopeTypes.CircleOk}, 10000, CancellationToken.None).ConfigureAwait(False)
            End If
        ElseIf message.Is(ExchangeEnvelopeTypes.CircleSasReveal) Then
            Using ownKey As ExchangeDeviceKey = KeyStore().TryLoad(account.DeviceId)
                If ownKey Is Nothing Then Return
                Dim joinerId As String = message.Text("fromDeviceId")
                Dim stepRes As ExchangeCircleSasStepResult = approver.HandleReveal(message, account.DeviceId, ownKey.PublicKey, nowMono)
                If Not stepRes.Succeeded Then
                    If stepRes.Envelope IsNot Nothing Then
                        Await session.RequestAsync(stepRes.Envelope, {ExchangeEnvelopeTypes.CircleOk}, 10000, CancellationToken.None).ConfigureAwait(False)
                    End If
                    Return
                End If
                Dim joinerRec As ExchangeDeviceRecord = session.Model.Snapshot().Devices.FirstOrDefault(
                    Function(d) d IsNot Nothing AndAlso String.Equals(d.DeviceId, joinerId, StringComparison.Ordinal))
                Dim joinerName As String = If(joinerRec Is Nothing, String.Empty, joinerRec.DeviceName)
                Dim approved As Boolean = False
                If IsLocallyFallenOut(session) Then
                    EnforceBehindGuards()
                ElseIf _ports.OnCircleSasPrompt IsNot Nothing Then
                    Using promptCts As New CancellationTokenSource(TimeSpan.FromSeconds(ExchangeCircleConstants.SasTtlSeconds))
                        SyncLock _circleGate
                            _activeSasPromptCts = promptCts
                        End SyncLock
                        Try
                            approved = Await _ports.OnCircleSasPrompt.Invoke(
                                New ExchangeKitCircleSasPrompt(stepRes.SessionId, joinerId, joinerName, stepRes.SasCode),
                                promptCts.Token).ConfigureAwait(False)
                        Catch
                            approved = False
                        Finally
                            SyncLock _circleGate
                                If Object.ReferenceEquals(_activeSasPromptCts, promptCts) Then
                                    _activeSasPromptCts = Nothing
                                End If
                            End SyncLock
                        End Try
                    End Using
                End If
                If approved AndAlso IsLocallyFallenOut(session) Then
                    EnforceBehindGuards()
                    approved = False
                End If
                If approved Then
                    Dim state As ExchangeCircleState = Nothing
                    If CircleStore().TryLoad(state) AndAlso state IsNot Nothing Then
                        Using state
                            Dim conf As ExchangeCircleSasStepResult = approver.Confirm(
                                state, account.DeviceId, ownKey, TrustStore(), Environment.TickCount64, DateTimeOffset.UtcNow)
                            If conf.Envelope IsNot Nothing Then
                                Await session.RequestAsync(conf.Envelope, {ExchangeEnvelopeTypes.CircleOk}, 10000, CancellationToken.None).ConfigureAwait(False)
                                CurrentCircleRotation().LiftRemovedAndTrustMember(joinerId, CircleStore())
                                session.NotifyCircleMemberHealed(joinerId)
                                RaiseCircleStateChanged()
                            End If
                        End Using
                    End If
                Else
                    Dim dec As ExchangeCircleSasStepResult = approver.Decline(Environment.TickCount64)
                    If dec.Envelope IsNot Nothing Then
                        Await session.RequestAsync(dec.Envelope, {ExchangeEnvelopeTypes.CircleOk}, 10000, CancellationToken.None).ConfigureAwait(False)
                    End If
                End If
            End Using
        End If
    End Function

    Private Async Function HandleCircleBoxesPickedUpAsync(session As ExchangeControlSession,
                                                          boxes As IReadOnlyList(Of ExchangeCircleQueuedBox),
                                                          ct As CancellationToken) As Task
        If session Is Nothing OrElse boxes Is Nothing OrElse boxes.Count = 0 Then Return
        Dim account As ExchangeAccount = _ports.Accounts.Load()
        If account Is Nothing Then Return

        Dim secretBoxes As New List(Of ExchangeCircleQueuedBox)()
        For Each box As ExchangeCircleQueuedBox In boxes
            If box Is Nothing Then Continue For
            If box.Kind = ExchangeWire.CircleBoxKindJoin Then
                Dim waiter As TaskCompletionSource(Of ExchangeCircleQueuedBox) = Nothing
                Dim sasJoiner As ManagerCircleSasJoinHandle = Nothing
                SyncLock _circleGate
                    _linkJoinWaiters.TryGetValue(box.ContextRef, waiter)
                    _sasJoiners.TryGetValue(box.ContextRef, sasJoiner)
                End SyncLock
                If waiter IsNot Nothing Then
                    waiter.TrySetResult(box)
                ElseIf sasJoiner IsNot Nothing Then
                    Await sasJoiner.HandleJoinBoxAsync(
                        session, box, account.DeviceId,
                        Function() KeyStore().TryLoad(account.DeviceId),
                        TrustStore(), CircleStore()).ConfigureAwait(False)
                    RaiseCircleStateChanged()
                End If
            ElseIf box.Kind = ExchangeWire.CircleBoxKindSecret Then
                secretBoxes.Add(box)
            End If
        Next

        If secretBoxes.Count > 0 AndAlso session.Model.HasSnapshot AndAlso CircleStore().Exists() Then
            Dim scopeBytes As Byte() = Nothing
            If session.TryBuildCurrentCircleScope(scopeBytes) Then
                Using ownKey As ExchangeDeviceKey = KeyStore().TryLoad(account.DeviceId)
                    If ownKey IsNot Nothing Then
                        Dim pickup As ExchangeCirclePickupResult = Await CurrentCircleRotation().ProcessPendingBoxesAsync(
                            secretBoxes, session, CircleStore(), TrustStore(),
                            account.DeviceId, ownKey, scopeBytes, DateTimeOffset.UtcNow,
                            Async Function(newState, tok)
                                session.RefreshCircleRecipients()
                                Dim producer As IExchangeProducerHooks = _ports.Producer
                                If producer IsNot Nothing Then Await producer.OnWelcomeAsync(session, tok).ConfigureAwait(False)
                                RaiseCircleStateChanged()
                            End Function,
                            ct).ConfigureAwait(False)
                        If pickup.HasRetryableUntrustedSender Then
                            session.MarkCircleBoxRetryPending()
                        End If
                        If pickup.StateChanged Then
                            session.RefreshCircleRecipients()
                            RaiseCircleStateChanged()
                        End If
                        TriggerAutoRepairIfFallenOut(session)
                    End If
                End Using
            End If
        End If
    End Function

    Friend Shared Function MapCircleJoinOutcomeForManager(outcome As ExchangeCircleJoinCompleteOutcome) As ExchangeKitCircleOutcome
        Select Case outcome
            Case ExchangeCircleJoinCompleteOutcome.Joined : Return ExchangeKitCircleOutcome.Ok
            Case ExchangeCircleJoinCompleteOutcome.Expired : Return ExchangeKitCircleOutcome.Expired
            Case ExchangeCircleJoinCompleteOutcome.UntrustedInviter : Return ExchangeKitCircleOutcome.UntrustedPeer
            Case ExchangeCircleJoinCompleteOutcome.ProofMismatch : Return ExchangeKitCircleOutcome.ProofMismatch
            Case ExchangeCircleJoinCompleteOutcome.StoreFailed : Return ExchangeKitCircleOutcome.StoreFailed
            Case ExchangeCircleJoinCompleteOutcome.PublishFailed : Return ExchangeKitCircleOutcome.PublishFailed
            Case ExchangeCircleJoinCompleteOutcome.Aborted : Return ExchangeKitCircleOutcome.Aborted
            Case Else : Return ExchangeKitCircleOutcome.BadBox
        End Select
    End Function

End Class
