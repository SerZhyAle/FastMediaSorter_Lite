Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System
Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Security.Cryptography
Imports System.Text
Imports System.Threading
Imports System.Threading.Tasks

' FMSWIN-1289: public personal access circle API for package hosts (DEVICE-EXCHANGE 1.43 section 67 items IS-IZ;
' PERSONAL-ACCESS-CIRCLE-2026-12-26.md sections 6 and 8.3). All cryptographic, wire, and IPC rules stay in src/Exchange/.

''' <summary>Classification of one account device in the unified "My devices" read model.</summary>
Public Enum ExchangeKitMyDeviceStatus
    ThisDevice = 0
    ''' <summary>Verified circle member (e2e-v1, circle-v1, valid key, matching circle id/epoch/tag, not removed).</summary>
    LinkedMember = 1
    ''' <summary>Account device with circle-v1 that is not a verified member (e.g. server-added, wrong tag, wrong epoch, removed).</summary>
    UnlinkedAccountDevice = 2
    ''' <summary>Pre-circle-v1 peer (lacks circle-v1 capability; P22 strict / update-needed).</summary>
    UpdateNeeded = 3
    ''' <summary>Pinned TOFU key changed (item DG).</summary>
    KeyChanged = 4
End Enum

''' <summary>One device in the unified "My devices" list.</summary>
Public NotInheritable Class ExchangeKitMyDevice
    Public ReadOnly Property DeviceId As String
    Public ReadOnly Property Name As String
    Public ReadOnly Property Product As String
    Public ReadOnly Property Presence As String
    Public ReadOnly Property IsThisDevice As Boolean
    Public ReadOnly Property Status As ExchangeKitMyDeviceStatus
    Public ReadOnly Property IsLinked As Boolean
    Public ReadOnly Property RequiresUpdate As Boolean
    Public ReadOnly Property CanReceiveFiles As Boolean
    Public ReadOnly Property CircleEpoch As UInteger

    Friend Sub New(deviceId As String, name As String, product As String, presence As String,
                   isThisDevice As Boolean, status As ExchangeKitMyDeviceStatus,
                   canReceiveFiles As Boolean, circleEpoch As UInteger)
        Me.DeviceId = If(deviceId, "")
        Me.Name = If(name, "")
        Me.Product = If(product, "")
        Me.Presence = If(presence, "")
        Me.IsThisDevice = isThisDevice
        Me.Status = status
        Me.IsLinked = (status = ExchangeKitMyDeviceStatus.ThisDevice AndAlso circleEpoch > 0UI) OrElse
                      (status = ExchangeKitMyDeviceStatus.LinkedMember)
        Me.RequiresUpdate = (status = ExchangeKitMyDeviceStatus.UpdateNeeded)
        Me.CanReceiveFiles = canReceiveFiles
        Me.CircleEpoch = circleEpoch
    End Sub

    Public Overrides Function ToString() As String
        Return "ExchangeKitMyDevice " & Status.ToString()
    End Function
End Class

''' <summary>Dormant snapshot of an entry's local personal access circle state.</summary>
Public NotInheritable Class ExchangeKitCircleStatus
    Public ReadOnly Property EntryId As String
    Public ReadOnly Property IsActive As Boolean
    Public ReadOnly Property CircleId As String
    Public ReadOnly Property Epoch As UInteger
    Public ReadOnly Property RemovedCount As Integer

    Friend Sub New(entryId As String, isActive As Boolean, circleId As String, epoch As UInteger, removedCount As Integer)
        Me.EntryId = If(entryId, "")
        Me.IsActive = isActive
        Me.CircleId = If(circleId, "")
        Me.Epoch = epoch
        Me.RemovedCount = removedCount
    End Sub

    Public Overrides Function ToString() As String
        Return "ExchangeKitCircleStatus " & If(IsActive, "Active", "Strict")
    End Function
End Class

Public NotInheritable Class ExchangeKitCircleStateChangedEventArgs
    Inherits EventArgs

    Public ReadOnly Property Status As ExchangeKitCircleStatus

    Friend Sub New(status As ExchangeKitCircleStatus)
        Me.Status = status
    End Sub
End Class

''' <summary>Outcome of circle operations (bootstrap, join, rotation, undo).</summary>
Public Enum ExchangeKitCircleOutcome
    Ok = 0
    NotOffered = 1
    NoCircleState = 2
    Offline = 3
    Expired = 4
    Refused = 5
    UntrustedPeer = 6
    ProofMismatch = 7
    BadInput = 8
    BadBox = 9
    StoreFailed = 10
    PublishFailed = 11
    RevokeFailed = 12
    EpochOverflow = 13
    NotRunning = 14
    Aborted = 15
    Cancelled = 16
    TimedOut = 17
    EnrollmentFailed = 18
End Enum

Public NotInheritable Class ExchangeKitCircleJoinResult
    Public ReadOnly Property Outcome As ExchangeKitCircleOutcome
    Public ReadOnly Property EntryId As String
    Public ReadOnly Property DeviceId As String
    Public ReadOnly Property CircleId As String
    Public ReadOnly Property Epoch As UInteger
    Public ReadOnly Property RefusalReason As String

    Friend Sub New(outcome As ExchangeKitCircleOutcome, Optional entryId As String = "", Optional deviceId As String = "",
                   Optional circleId As String = "", Optional epoch As UInteger = 0UI, Optional refusalReason As String = "")
        Me.Outcome = outcome
        Me.EntryId = If(entryId, "")
        Me.DeviceId = If(deviceId, "")
        Me.CircleId = If(circleId, "")
        Me.Epoch = epoch
        Me.RefusalReason = If(refusalReason, "")
    End Sub

    Public ReadOnly Property Succeeded As Boolean
        Get
            Return Outcome = ExchangeKitCircleOutcome.Ok
        End Get
    End Property

    Public Overrides Function ToString() As String
        Return "ExchangeKitCircleJoinResult " & Outcome.ToString()
    End Function
End Class

Public NotInheritable Class ExchangeKitCircleRotationResult
    Public ReadOnly Property Outcome As ExchangeKitCircleOutcome
    Public ReadOnly Property NewEpoch As UInteger
    Public ReadOnly Property RecipientCount As Integer
    Public ReadOnly Property RefusalReason As String

    Friend Sub New(outcome As ExchangeKitCircleOutcome, Optional newEpoch As UInteger = 0UI,
                   Optional recipientCount As Integer = 0, Optional refusalReason As String = "")
        Me.Outcome = outcome
        Me.NewEpoch = newEpoch
        Me.RecipientCount = recipientCount
        Me.RefusalReason = If(refusalReason, "")
    End Sub

    Public ReadOnly Property Succeeded As Boolean
        Get
            Return Outcome = ExchangeKitCircleOutcome.Ok
        End Get
    End Property

    Public Overrides Function ToString() As String
        Return "ExchangeKitCircleRotationResult " & Outcome.ToString()
    End Function
End Class

''' <summary>Parsed one-time FMSLINK1: link input (QR picture, .fmslink file, or text). Dispose to erase the secret.</summary>
Public NotInheritable Class ExchangeKitCircleLinkInput
    Implements IDisposable

    Friend ReadOnly Property LinkValue As ExchangeLinkStringValue
    Friend ReadOnly Property SourceFilePath As String
    Public ReadOnly Property ReasonToken As String

    Private Sub New(linkValue As ExchangeLinkStringValue, sourceFilePath As String, reasonToken As String)
        Me.LinkValue = linkValue
        Me.SourceFilePath = If(sourceFilePath, "")
        Me.ReasonToken = If(reasonToken, "")
    End Sub

    Public ReadOnly Property IsUsable As Boolean
        Get
            Return LinkValue IsNot Nothing
        End Get
    End Property

    Public ReadOnly Property Endpoint As String
        Get
            Return If(LinkValue Is Nothing, "", LinkValue.Endpoint)
        End Get
    End Property

    Public ReadOnly Property ExpiresAtUnix As Long
        Get
            Return If(LinkValue Is Nothing, 0L, LinkValue.ExpiresAtUnix)
        End Get
    End Property

    Public Shared Function FromText(text As String) As ExchangeKitCircleLinkInput
        Dim res As ExchangeLinkStringResult = ExchangeLinkString.Parse(text)
        If Not res.Succeeded Then Return New ExchangeKitCircleLinkInput(Nothing, "", res.Reason)
        Return New ExchangeKitCircleLinkInput(res.Value, "", "")
    End Function

    Public Shared Function FromFile(filePath As String) As ExchangeKitCircleLinkInput
        If String.IsNullOrWhiteSpace(filePath) Then Return New ExchangeKitCircleLinkInput(Nothing, "", ExchangeLinkStringReason.NotALink)
        If ExchangeQrDecoder.IsImageFile(filePath) Then
            Dim decoded As String = ""
            If Not ExchangeQrDecoder.TryDecodeFile(filePath, decoded) Then
                Return New ExchangeKitCircleLinkInput(Nothing, "", ExchangeLinkStringReason.NotALink)
            End If
            Return FromText(decoded)
        End If
        Dim res As ExchangeLinkStringResult = ExchangeLinkString.TryReadFile(filePath)
        If Not res.Succeeded Then Return New ExchangeKitCircleLinkInput(Nothing, "", res.Reason)
        Return New ExchangeKitCircleLinkInput(res.Value, filePath, "")
    End Function

    Public Shared Function FromPicture(imageBytes As Byte()) As ExchangeKitCircleLinkInput
        Dim decoded As String = ""
        If Not ExchangeQrDecoder.TryDecodeBytes(imageBytes, decoded) Then
            Return New ExchangeKitCircleLinkInput(Nothing, "", ExchangeLinkStringReason.NotALink)
        End If
        Return FromText(decoded)
    End Function

    Public Sub Dispose() Implements IDisposable.Dispose
        LinkValue?.Dispose()
    End Sub

    Public Overrides Function ToString() As String
        Return "ExchangeKitCircleLinkInput " & If(IsUsable, "Usable", ReasonToken)
    End Function
End Class

''' <summary>Active FMSLINK1: invitation held by the inviter device. Dispose when finished or cancelled.</summary>
Public NotInheritable Class ExchangeKitCircleLinkInvite
    Implements IDisposable, IAsyncDisposable

    Private ReadOnly _client As ExchangeKitClient
    Private ReadOnly _entryId As String
    Private ReadOnly _held As ExchangeKitClient.SessionUse
    Private ReadOnly _inviter As ExchangeCircleLinkInviter
    Private ReadOnly _linkValue As ExchangeLinkStringValue
    Private ReadOnly _completion As New TaskCompletionSource(Of ExchangeKitCircleJoinResult)(TaskCreationOptions.RunContinuationsAsynchronously)
    Private ReadOnly _closeGate As New Object()
    Private _closeTask As Task
    Private _released As Integer

    Public ReadOnly Property LinkId As String
    Public ReadOnly Property LinkText As String
    Public ReadOnly Property ExpiresAtUnix As Long

    Friend Sub New(client As ExchangeKitClient, entryId As String, held As ExchangeKitClient.SessionUse,
                   inviter As ExchangeCircleLinkInviter, linkValue As ExchangeLinkStringValue, linkText As String)
        _client = client
        _entryId = entryId
        _held = held
        _inviter = inviter
        _linkValue = linkValue
        LinkId = linkValue.LinkId
        Me.LinkText = linkText
        ExpiresAtUnix = linkValue.ExpiresAtUnix
    End Sub

    Public Function WriteToFile(filePath As String) As Boolean
        Dim refusal As ExchangeLinkStringResult = Nothing
        Return ExchangeLinkString.TryWriteFile(filePath, _linkValue, refusal)
    End Function

    Public Async Function WaitForJoinAsync(timeoutMs As Integer, Optional ct As CancellationToken = Nothing) As Task(Of ExchangeKitCircleJoinResult)
        Using deadline As New CancellationTokenSource(Math.Max(500, timeoutMs))
            Using linked As CancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(ct, deadline.Token)
                Try
                    Return Await _completion.Task.WaitAsync(linked.Token).ConfigureAwait(False)
                Catch ex As OperationCanceledException
                    Return New ExchangeKitCircleJoinResult(If(ct.IsCancellationRequested, ExchangeKitCircleOutcome.Cancelled, ExchangeKitCircleOutcome.TimedOut), _entryId)
                End Try
            End Using
        End Using
    End Function

    Friend Async Function HandleJoinRequestAsync(session As ExchangeControlSession, message As ExchangeEnvelope,
                                                 circleStore As IExchangeCircleStore, trustStore As IExchangeSealedTrustStore,
                                                 ownDeviceId As String, loadOwnKey As Func(Of ExchangeDeviceKey)) As Task
        If Volatile.Read(_released) <> 0 Then Return
        Dim joinerId As String = message.Text("fromDeviceId")
        Dim linkId As String = message.Text("linkId")
        Dim proof As String = message.Text("proof")
        If Not String.Equals(linkId, Me.LinkId, StringComparison.Ordinal) OrElse String.IsNullOrEmpty(joinerId) Then Return

        ' Wait briefly for the directory snapshot to carry the newly enrolled joiner record.
        Dim joinerRec As ExchangeDeviceRecord = Nothing
        Dim waitUntil As Long = Environment.TickCount64 + 5000L
        While Environment.TickCount64 < waitUntil AndAlso Volatile.Read(_released) = 0
            Dim snap As ExchangeDirectorySnapshot = session.Model.Snapshot()
            If snap IsNot Nothing Then
                joinerRec = snap.Devices.FirstOrDefault(Function(d) d IsNot Nothing AndAlso String.Equals(d.DeviceId, joinerId, StringComparison.Ordinal))
                If joinerRec IsNot Nothing Then Exit While
            End If
            Await Task.Delay(100, CancellationToken.None).ConfigureAwait(False)
        End While
        If joinerRec Is Nothing Then
            _completion.TrySetResult(New ExchangeKitCircleJoinResult(ExchangeKitCircleOutcome.Offline, _entryId, joinerId))
            Return
        End If

        Dim state As ExchangeCircleState = Nothing
        If Not circleStore.TryLoad(state) OrElse state Is Nothing Then
            _completion.TrySetResult(New ExchangeKitCircleJoinResult(ExchangeKitCircleOutcome.NoCircleState, _entryId, joinerId))
            Return
        End If
        Using state
            Using ownKey As ExchangeDeviceKey = loadOwnKey.Invoke()
                If ownKey Is Nothing Then
                    _completion.TrySetResult(New ExchangeKitCircleJoinResult(ExchangeKitCircleOutcome.NoCircleState, _entryId, joinerId))
                    Return
                End If
                Dim res As ExchangeCircleLinkInviterResult = _inviter.HandleJoinRequest(
                    joinerId, linkId, proof, joinerRec, state, ownKey, trustStore)
                If Not res.Succeeded Then
                    If res.Outcome = ExchangeCircleLinkInviterOutcome.Burned OrElse res.Outcome = ExchangeCircleLinkInviterOutcome.Expired Then
                        _completion.TrySetResult(New ExchangeKitCircleJoinResult(ExchangeKitCircleOutcome.Expired, _entryId, joinerId))
                    End If
                    Return
                End If
                Dim putReply As ExchangeEnvelope = Await session.RequestAsync(
                    res.BoxPutEnvelope, {ExchangeEnvelopeTypes.CircleOk}, 10000, CancellationToken.None).ConfigureAwait(False)
                If putReply IsNot Nothing AndAlso putReply.Is(ExchangeEnvelopeTypes.CircleOk) Then
                    _client.RotationProcessorFor(_entryId).TrustMember(joinerId)
                    _completion.TrySetResult(New ExchangeKitCircleJoinResult(ExchangeKitCircleOutcome.Ok, _entryId, joinerId, state.CircleId, state.Epoch))
                Else
                    Dim reason As String = If(putReply IsNot Nothing AndAlso putReply.Is(ExchangeEnvelopeTypes.Refused), ExchangeRefusals.WireName(putReply.Refusal()), "")
                    _completion.TrySetResult(New ExchangeKitCircleJoinResult(ExchangeKitCircleOutcome.Refused, _entryId, joinerId, refusalReason:=reason))
                End If
            End Using
        End Using
    End Function

    Public Function DisposeAsync() As ValueTask Implements IAsyncDisposable.DisposeAsync
        Return New ValueTask(CloseAsync())
    End Function

    Public Sub Dispose() Implements IDisposable.Dispose
        CloseAsync().GetAwaiter().GetResult()
    End Sub

    Friend Function CloseAsync() As Task
        Dim tcs As TaskCompletionSource
        SyncLock _closeGate
            If _closeTask IsNot Nothing Then Return _closeTask
            Interlocked.Exchange(_released, 1)
            tcs = New TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously)
            _closeTask = tcs.Task
        End SyncLock
        Dim unused As Task = Task.Run(Async Function()
                                          Try
                                              _client.UntrackLinkInvite(Me.LinkId)
                                              _linkValue.Dispose()
                                              _inviter.Dispose()
                                              _completion.TrySetResult(New ExchangeKitCircleJoinResult(ExchangeKitCircleOutcome.Aborted, _entryId))
                                              Await _held.CloseAsync().ConfigureAwait(False)
                                              tcs.TrySetResult()
                                          Catch ex As Exception
                                              tcs.TrySetException(ex)
                                          End Try
                                      End Function)
        Return tcs.Task
    End Function

    Public Overrides Function ToString() As String
        Return "ExchangeKitCircleLinkInvite"
    End Function
End Class

''' <summary>6-digit SAS prompt facts presented to the approver host.</summary>
Public NotInheritable Class ExchangeKitCircleSasPrompt
    Public ReadOnly Property SessionId As String
    Public ReadOnly Property JoinerDeviceId As String
    Public ReadOnly Property JoinerDeviceName As String
    ''' <summary>Six zero-padded ASCII decimal digits formatted as "DDD DDD".</summary>
    Public ReadOnly Property SasCode As String

    Friend Sub New(sessionId As String, joinerDeviceId As String, joinerDeviceName As String, sasCode As String)
        Me.SessionId = If(sessionId, "")
        Me.JoinerDeviceId = If(joinerDeviceId, "")
        Me.JoinerDeviceName = If(joinerDeviceName, "")
        Me.SasCode = If(sasCode, "")
    End Sub
End Class

''' <summary>Active 6-digit SAS approver session on an already-linked device.</summary>
Public NotInheritable Class ExchangeKitCircleSasApproverHandle
    Implements IDisposable, IAsyncDisposable

    Private ReadOnly _client As ExchangeKitClient
    Private ReadOnly _entryId As String
    Private ReadOnly _held As ExchangeKitClient.SessionUse
    Private ReadOnly _approver As ExchangeCircleSasApprover
    Private ReadOnly _onPrompt As Func(Of ExchangeKitCircleSasPrompt, CancellationToken, Task(Of Boolean))
    Private ReadOnly _closeGate As New Object()
    Private _closeTask As Task
    Private _released As Integer

    Friend Sub New(client As ExchangeKitClient, entryId As String, held As ExchangeKitClient.SessionUse,
                   onPrompt As Func(Of ExchangeKitCircleSasPrompt, CancellationToken, Task(Of Boolean)))
        _client = client
        _entryId = entryId
        _held = held
        _approver = New ExchangeCircleSasApprover()
        _onPrompt = onPrompt
    End Sub

    Friend ReadOnly Property EntryId As String
        Get
            Return _entryId
        End Get
    End Property

    Friend Async Function HandleMessageAsync(session As ExchangeControlSession, message As ExchangeEnvelope,
                                             circleStore As IExchangeCircleStore, trustStore As IExchangeSealedTrustStore,
                                             ownDeviceId As String, loadOwnKey As Func(Of ExchangeDeviceKey)) As Task
        If Volatile.Read(_released) <> 0 Then Return
        Dim scopeBytes As Byte() = Nothing
        If Not session.TryBuildCurrentCircleScope(scopeBytes) Then Return
        Dim nowMono As Long = Environment.TickCount64

        If message.Is(ExchangeEnvelopeTypes.CircleSasStart) Then
            Dim joinerId As String = message.Text("fromDeviceId")
            Dim snap As ExchangeDirectorySnapshot = session.Model.Snapshot()
            Dim joinerRec As ExchangeDeviceRecord = If(snap Is Nothing, Nothing,
                snap.Devices.FirstOrDefault(Function(d) d IsNot Nothing AndAlso String.Equals(d.DeviceId, joinerId, StringComparison.Ordinal)))
            If joinerRec Is Nothing Then Return
            Dim stepRes As ExchangeCircleSasStepResult = _approver.HandleStart(message, joinerRec, scopeBytes, nowMono)
            If stepRes.Succeeded AndAlso stepRes.Envelope IsNot Nothing Then
                Await session.RequestAsync(stepRes.Envelope, {ExchangeEnvelopeTypes.CircleOk}, 10000, CancellationToken.None).ConfigureAwait(False)
            End If
        ElseIf message.Is(ExchangeEnvelopeTypes.CircleSasReveal) Then
            Using ownKey As ExchangeDeviceKey = loadOwnKey.Invoke()
                If ownKey Is Nothing Then Return
                Dim joinerId As String = message.Text("fromDeviceId")
                Dim stepRes As ExchangeCircleSasStepResult = _approver.HandleReveal(message, ownDeviceId, ownKey.PublicKey, nowMono)
                If Not stepRes.Succeeded Then
                    If stepRes.Envelope IsNot Nothing Then
                        Await session.RequestAsync(stepRes.Envelope, {ExchangeEnvelopeTypes.CircleOk}, 10000, CancellationToken.None).ConfigureAwait(False)
                    End If
                    Return
                End If
                Dim snap As ExchangeDirectorySnapshot = session.Model.Snapshot()
                Dim joinerRec As ExchangeDeviceRecord = If(snap Is Nothing, Nothing,
                    snap.Devices.FirstOrDefault(Function(d) d IsNot Nothing AndAlso String.Equals(d.DeviceId, joinerId, StringComparison.Ordinal)))
                Dim joinerName As String = If(joinerRec Is Nothing, "", joinerRec.DeviceName)
                Dim approved As Boolean = False
                If _onPrompt IsNot Nothing Then
                    Using promptCts As New CancellationTokenSource(TimeSpan.FromSeconds(ExchangeCircleConstants.SasTtlSeconds))
                        Try
                            approved = Await _onPrompt.Invoke(New ExchangeKitCircleSasPrompt(stepRes.SessionId, joinerId, joinerName, stepRes.SasCode), promptCts.Token).ConfigureAwait(False)
                        Catch
                            approved = False
                        End Try
                    End Using
                End If
                If approved Then
                    Dim state As ExchangeCircleState = Nothing
                    If circleStore.TryLoad(state) AndAlso state IsNot Nothing Then
                        Using state
                            Dim conf As ExchangeCircleSasStepResult = _approver.Confirm(state, ownDeviceId, ownKey, trustStore, Environment.TickCount64, DateTimeOffset.UtcNow)
                            If conf.Envelope IsNot Nothing Then
                                Await session.RequestAsync(conf.Envelope, {ExchangeEnvelopeTypes.CircleOk}, 10000, CancellationToken.None).ConfigureAwait(False)
                                _client.RotationProcessorFor(_entryId).TrustMember(joinerId)
                            End If
                        End Using
                    End If
                Else
                    Dim dec As ExchangeCircleSasStepResult = _approver.Decline(Environment.TickCount64)
                    If dec.Envelope IsNot Nothing Then
                        Await session.RequestAsync(dec.Envelope, {ExchangeEnvelopeTypes.CircleOk}, 10000, CancellationToken.None).ConfigureAwait(False)
                    End If
                End If
            End Using
        End If
    End Function

    Public Function DisposeAsync() As ValueTask Implements IAsyncDisposable.DisposeAsync
        Return New ValueTask(CloseAsync())
    End Function

    Public Sub Dispose() Implements IDisposable.Dispose
        CloseAsync().GetAwaiter().GetResult()
    End Sub

    Friend Function CloseAsync() As Task
        Dim tcs As TaskCompletionSource
        SyncLock _closeGate
            If _closeTask IsNot Nothing Then Return _closeTask
            Interlocked.Exchange(_released, 1)
            tcs = New TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously)
            _closeTask = tcs.Task
        End SyncLock
        Dim unused As Task = Task.Run(Async Function()
                                          Try
                                              _client.UntrackSasApprover(_entryId)
                                              _approver.Dispose()
                                              Await _held.CloseAsync().ConfigureAwait(False)
                                              tcs.TrySetResult()
                                          Catch ex As Exception
                                              tcs.TrySetException(ex)
                                          End Try
                                      End Function)
        Return tcs.Task
    End Function
End Class

''' <summary>Active 6-digit SAS join session on the joining device.</summary>
Public NotInheritable Class ExchangeKitCircleSasJoinHandle
    Implements IDisposable, IAsyncDisposable

    Private ReadOnly _client As ExchangeKitClient
    Private ReadOnly _entryId As String
    Private ReadOnly _approverDeviceId As String
    Private ReadOnly _held As ExchangeKitClient.SessionUse
    Private ReadOnly _joiner As ExchangeCircleSasJoiner
    Private ReadOnly _sasReady As New TaskCompletionSource(Of String)(TaskCreationOptions.RunContinuationsAsynchronously)
    Private ReadOnly _completion As New TaskCompletionSource(Of ExchangeKitCircleJoinResult)(TaskCreationOptions.RunContinuationsAsynchronously)
    Private ReadOnly _closeGate As New Object()
    Private _closeTask As Task
    Private _released As Integer

    Public ReadOnly Property SessionId As String
    Public ReadOnly Property SasCode As String
        Get
            Return _joiner.SasCode
        End Get
    End Property

    Friend Sub New(client As ExchangeKitClient, entryId As String, approverDeviceId As String,
                   held As ExchangeKitClient.SessionUse, joiner As ExchangeCircleSasJoiner, sessionId As String)
        _client = client
        _entryId = entryId
        _approverDeviceId = approverDeviceId
        _held = held
        _joiner = joiner
        Me.SessionId = sessionId
    End Sub

    Public Async Function WaitForSasCodeAsync(timeoutMs As Integer, Optional ct As CancellationToken = Nothing) As Task(Of String)
        Using deadline As New CancellationTokenSource(Math.Max(500, timeoutMs))
            Using linked As CancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(ct, deadline.Token)
                Try
                    Return Await _sasReady.Task.WaitAsync(linked.Token).ConfigureAwait(False)
                Catch ex As OperationCanceledException
                    Return ""
                End Try
            End Using
        End Using
    End Function

    Public Async Function WaitForCompletionAsync(timeoutMs As Integer, Optional ct As CancellationToken = Nothing) As Task(Of ExchangeKitCircleJoinResult)
        Using deadline As New CancellationTokenSource(Math.Max(500, timeoutMs))
            Using linked As CancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(ct, deadline.Token)
                Try
                    Return Await _completion.Task.WaitAsync(linked.Token).ConfigureAwait(False)
                Catch ex As OperationCanceledException
                    Return New ExchangeKitCircleJoinResult(If(ct.IsCancellationRequested, ExchangeKitCircleOutcome.Cancelled, ExchangeKitCircleOutcome.TimedOut), _entryId)
                End Try
            End Using
        End Using
    End Function

    Public Async Function AbortAsync(Optional ct As CancellationToken = Nothing) As Task
        Dim live As ExchangeControlSession = _held.Session.LiveControlSession()
        If live IsNot Nothing Then
            Await live.SendCircleSasAbortAsync(_approverDeviceId, SessionId, ExchangeWire.CircleSasAbortDeclined, ct).ConfigureAwait(False)
        End If
        _completion.TrySetResult(New ExchangeKitCircleJoinResult(ExchangeKitCircleOutcome.Aborted, _entryId))
    End Function

    Friend Async Function HandleMessageAsync(session As ExchangeControlSession, message As ExchangeEnvelope) As Task
        If Volatile.Read(_released) <> 0 Then Return
        If Not String.Equals(message.Text("sessionId"), SessionId, StringComparison.Ordinal) Then Return
        If message.Is(ExchangeEnvelopeTypes.CircleSasAccept) Then
            Dim res As ExchangeCircleSasStepResult = _joiner.HandleAccept(message, Environment.TickCount64)
            If res.Succeeded AndAlso res.Envelope IsNot Nothing Then
                _sasReady.TrySetResult(res.SasCode)
                Await session.RequestAsync(res.Envelope, {ExchangeEnvelopeTypes.CircleOk}, 10000, CancellationToken.None).ConfigureAwait(False)
            End If
        ElseIf message.Is(ExchangeEnvelopeTypes.CircleSasAbort) Then
            _joiner.HandleAbort(message)
            _sasReady.TrySetResult("")
            _completion.TrySetResult(New ExchangeKitCircleJoinResult(ExchangeKitCircleOutcome.Aborted, _entryId))
        End If
    End Function

    Friend Async Function HandleJoinBoxAsync(session As ExchangeControlSession, queued As ExchangeCircleQueuedBox,
                                             ownDeviceId As String, loadOwnKey As Func(Of ExchangeDeviceKey),
                                             trustStore As IExchangeSealedTrustStore, circleStore As IExchangeCircleStore) As Task(Of Boolean)
        If Volatile.Read(_released) <> 0 Then Return False
        Using ownKey As ExchangeDeviceKey = loadOwnKey.Invoke()
            If ownKey Is Nothing Then Return False
            Dim committed As ExchangeCircleJoinCompleteResult = _joiner.VerifyAndCommitJoinBox(
                queued, ownKey, trustStore, circleStore, Environment.TickCount64)
            If Not committed.Succeeded Then
                Dim out As ExchangeKitCircleOutcome = MapJoinOutcome(committed.Outcome)
                _completion.TrySetResult(New ExchangeKitCircleJoinResult(out, _entryId, ownDeviceId))
                Return False
            End If
            Using committed
                _client.RotationProcessorFor(_entryId).TrustMember(_approverDeviceId)
                Await session.AckCircleBoxAsync(queued.BoxId, CancellationToken.None).ConfigureAwait(False)
                Dim scopeText As String = ""
                Dim scopeBytes As Byte() = Nothing
                If session.TryBuildCurrentCircleScope(scopeBytes) Then scopeText = Encoding.UTF8.GetString(scopeBytes)
                Dim pub As ExchangeCircleControlResult = Await session.PutCircleRecordAsync(committed.Record, CancellationToken.None, scopeText).ConfigureAwait(False)
                session.RefreshCircleRecipients()
                If pub.Succeeded Then
                    _completion.TrySetResult(New ExchangeKitCircleJoinResult(ExchangeKitCircleOutcome.Ok, _entryId, ownDeviceId, committed.State.CircleId, committed.State.Epoch))
                Else
                    _completion.TrySetResult(New ExchangeKitCircleJoinResult(ExchangeKitCircleOutcome.PublishFailed, _entryId, ownDeviceId, refusalReason:=ExchangeRefusals.WireName(pub.Refusal)))
                End If
                Return pub.Succeeded
            End Using
        End Using
    End Function

    Private Shared Function MapJoinOutcome(outcome As ExchangeCircleJoinCompleteOutcome) As ExchangeKitCircleOutcome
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

    Public Function DisposeAsync() As ValueTask Implements IAsyncDisposable.DisposeAsync
        Return New ValueTask(CloseAsync())
    End Function

    Public Sub Dispose() Implements IDisposable.Dispose
        CloseAsync().GetAwaiter().GetResult()
    End Sub

    Friend Function CloseAsync() As Task
        Dim tcs As TaskCompletionSource
        SyncLock _closeGate
            If _closeTask IsNot Nothing Then Return _closeTask
            Interlocked.Exchange(_released, 1)
            tcs = New TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously)
            _closeTask = tcs.Task
        End SyncLock
        Dim unused As Task = Task.Run(Async Function()
                                          Try
                                              _client.UntrackSasJoin(SessionId)
                                              _joiner.Dispose()
                                              _sasReady.TrySetResult("")
                                              _completion.TrySetResult(New ExchangeKitCircleJoinResult(ExchangeKitCircleOutcome.Aborted, _entryId))
                                              Await _held.CloseAsync().ConfigureAwait(False)
                                              tcs.TrySetResult()
                                          Catch ex As Exception
                                              tcs.TrySetException(ex)
                                          End Try
                                      End Function)
        Return tcs.Task
    End Function
End Class

''' <summary>Running same-machine same-user Windows named pipe handover server.</summary>
Public NotInheritable Class ExchangeKitLocalHandoverServer
    Implements IDisposable, IAsyncDisposable

    Private ReadOnly _client As ExchangeKitClient
    Private ReadOnly _entryId As String
    Private ReadOnly _held As ExchangeKitClient.SessionUse
    Private ReadOnly _server As ExchangeCircleLocalHandoverServer
    Private ReadOnly _closeGate As New Object()
    Private _closeTask As Task

    Public ReadOnly Property PipeName As String
        Get
            Return _server.PipeName
        End Get
    End Property

    Friend Sub New(client As ExchangeKitClient, entryId As String, held As ExchangeKitClient.SessionUse, server As ExchangeCircleLocalHandoverServer)
        _client = client
        _entryId = entryId
        _held = held
        _server = server
    End Sub

    Public Function DisposeAsync() As ValueTask Implements IAsyncDisposable.DisposeAsync
        Return New ValueTask(CloseAsync())
    End Function

    Public Sub Dispose() Implements IDisposable.Dispose
        CloseAsync().GetAwaiter().GetResult()
    End Sub

    Friend Function CloseAsync() As Task
        Dim tcs As TaskCompletionSource
        SyncLock _closeGate
            If _closeTask IsNot Nothing Then Return _closeTask
            tcs = New TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously)
            _closeTask = tcs.Task
        End SyncLock
        Dim unused As Task = Task.Run(Async Function()
                                          Try
                                              _client.UntrackLocalServer(_entryId)
                                              _server.Dispose()
                                              Await _held.CloseAsync().ConfigureAwait(False)
                                              tcs.TrySetResult()
                                          Catch ex As Exception
                                              tcs.TrySetException(ex)
                                          End Try
                                      End Function)
        Return tcs.Task
    End Function

    Public Overrides Function ToString() As String
        Return "ExchangeKitLocalHandoverServer"
    End Function
End Class

Partial Public NotInheritable Class ExchangeKitClient

    Private ReadOnly _circleGate As New Object()
    Private ReadOnly _linkInvites As New Dictionary(Of String, ExchangeKitCircleLinkInvite)(StringComparer.Ordinal)
    Private ReadOnly _linkJoinWaiters As New Dictionary(Of String, TaskCompletionSource(Of ExchangeCircleQueuedBox))(StringComparer.Ordinal)
    Private ReadOnly _sasApprovers As New Dictionary(Of String, ExchangeKitCircleSasApproverHandle)(StringComparer.Ordinal)
    Private ReadOnly _sasJoiners As New Dictionary(Of String, ExchangeKitCircleSasJoinHandle)(StringComparer.Ordinal)
    Private ReadOnly _localServers As New Dictionary(Of String, ExchangeKitLocalHandoverServer)(StringComparer.Ordinal)
    Private ReadOnly _rotationProcessors As New Dictionary(Of String, ExchangeCircleRotationProcessor)(StringComparer.Ordinal)

    Public Event CircleStateChanged As EventHandler(Of ExchangeKitCircleStateChangedEventArgs)

    Private Sub WireCircle()
        _ports.OnCircleBoxesPickedUpAsync = AddressOf HandleCircleBoxesPickedUpAsync
    End Sub

    Friend Function RotationProcessorFor(entryId As String) As ExchangeCircleRotationProcessor
        SyncLock _circleGate
            Dim proc As ExchangeCircleRotationProcessor = Nothing
            If Not _rotationProcessors.TryGetValue(entryId, proc) Then
                proc = New ExchangeCircleRotationProcessor()
                _rotationProcessors(entryId) = proc
            End If
            Return proc
        End SyncLock
    End Function

    Friend Sub UntrackLinkInvite(linkId As String)
        SyncLock _circleGate
            _linkInvites.Remove(linkId)
        End SyncLock
    End Sub

    Friend Sub UntrackSasApprover(entryId As String)
        SyncLock _circleGate
            _sasApprovers.Remove(entryId)
        End SyncLock
    End Sub

    Friend Sub UntrackSasJoin(sessionId As String)
        SyncLock _circleGate
            _sasJoiners.Remove(sessionId)
        End SyncLock
    End Sub

    Friend Sub UntrackLocalServer(entryId As String)
        SyncLock _circleGate
            _localServers.Remove(entryId)
        End SyncLock
    End Sub

    Private Sub RaiseCircleStateChanged(entryId As String)
        Dim status As ExchangeKitCircleStatus = ReadCircleStatusInternal(entryId)
        RaiseEvent CircleStateChanged(Me, New ExchangeKitCircleStateChangedEventArgs(status))
    End Sub

    Private Function ReadCircleStatusInternal(entryId As String) As ExchangeKitCircleStatus
        If Not ExchangeEntryStore.IsValidEntryId(entryId) Then
            Return New ExchangeKitCircleStatus(entryId, False, "", 0UI, 0)
        End If
        Dim store As IExchangeCircleStore = _ports.Entries.CircleStoreFor(entryId)
        If Not store.Exists() Then Return New ExchangeKitCircleStatus(entryId, False, "", 0UI, 0)
        Dim state As ExchangeCircleState = Nothing
        If Not store.TryLoad(state) OrElse state Is Nothing Then
            Return New ExchangeKitCircleStatus(entryId, False, "", 0UI, 0)
        End If
        Using state
            Return New ExchangeKitCircleStatus(entryId, True, state.CircleId, state.Epoch, state.RemovedDeviceIds.Count)
        End Using
    End Function

    ''' <summary>Dormant read of this entry's local personal access circle state. Creates nothing and opens no connection.</summary>
    Public Function GetCircleStatus(entryId As String) As ExchangeKitCircleStatus
        Dim entry As ExchangeEntry = EntryOf(entryId)
        Return ReadCircleStatusInternal(entry.Id)
    End Function

    ''' <summary>Pure classifier for the unified "My devices" read model. Server-added unlinked devices are never marked linked.</summary>
    Friend Shared Function ClassifyMyDevices(snapshot As ExchangeDirectorySnapshot,
                                             ownDeviceId As String,
                                             localState As ExchangeCircleState,
                                             scopeBytes As Byte(),
                                             trustStore As IExchangeSealedTrustStore,
                                             Optional serverInboxAvailable As Boolean = True) As IReadOnlyList(Of ExchangeKitMyDevice)
        Dim result As New List(Of ExchangeKitMyDevice)()
        If snapshot Is Nothing Then Return result.AsReadOnly()
        Dim removedSet As HashSet(Of String) = If(localState Is Nothing, Nothing, New HashSet(Of String)(localState.RemovedDeviceIds, StringComparer.Ordinal))

        For Each rec As ExchangeDeviceRecord In snapshot.Devices
            If rec Is Nothing Then Continue For
            Dim isSelf As Boolean = String.Equals(rec.DeviceId, ownDeviceId, StringComparison.Ordinal)
            Dim canFiles As Boolean = serverInboxAvailable AndAlso Not isSelf AndAlso rec.Roles IsNot Nothing AndAlso
                                      rec.Roles.Contains(ExchangeWire.RoleFileInbox) AndAlso rec.HasCapability(ExchangeSealedNames.CapabilityE2e)
            Dim recEpoch As UInteger = If(rec.Circle IsNot Nothing, rec.Circle.Epoch, 0UI)

            If isSelf Then
                Dim ownEpoch As UInteger = If(localState IsNot Nothing, localState.Epoch, 0UI)
                result.Add(New ExchangeKitMyDevice(rec.DeviceId, rec.DeviceName, rec.Product, rec.Presence, True, ExchangeKitMyDeviceStatus.ThisDevice, False, ownEpoch))
                Continue For
            End If

            If Not rec.HasCapability(ExchangeCircleConstants.CapabilityCircle) Then
                result.Add(New ExchangeKitMyDevice(rec.DeviceId, rec.DeviceName, rec.Product, rec.Presence, False, ExchangeKitMyDeviceStatus.UpdateNeeded, canFiles AndAlso localState Is Nothing, recEpoch))
                Continue For
            End If

            Dim isKeyChanged As Boolean = False
            If trustStore IsNot Nothing Then
                Dim kept As String = trustStore.TryGet(ownDeviceId, rec.DeviceId)
                If kept.Length > 0 AndAlso rec.E2eKem.Length > 0 AndAlso Not String.Equals(kept, rec.E2eKem, StringComparison.Ordinal) Then
                    isKeyChanged = True
                End If
            End If

            If isKeyChanged Then
                result.Add(New ExchangeKitMyDevice(rec.DeviceId, rec.DeviceName, rec.Product, rec.Presence, False, ExchangeKitMyDeviceStatus.KeyChanged, False, recEpoch))
                Continue For
            End If

            If localState Is Nothing OrElse scopeBytes Is Nothing OrElse scopeBytes.Length = 0 Then
                result.Add(New ExchangeKitMyDevice(rec.DeviceId, rec.DeviceName, rec.Product, rec.Presence, False, ExchangeKitMyDeviceStatus.UnlinkedAccountDevice, canFiles AndAlso localState Is Nothing, recEpoch))
                Continue For
            End If

            If removedSet IsNot Nothing AndAlso removedSet.Contains(rec.DeviceId) Then
                result.Add(New ExchangeKitMyDevice(rec.DeviceId, rec.DeviceName, rec.Product, rec.Presence, False, ExchangeKitMyDeviceStatus.UnlinkedAccountDevice, False, recEpoch))
                Continue For
            End If

            Dim verifyStatus As ExchangeCircleMemberStatus = ExchangeCircleCrypto.VerifyMember(
                localState, scopeBytes, rec.DeviceId, rec.E2eKem, rec.Capabilities, False, rec.Circle)
            If verifyStatus = ExchangeCircleMemberStatus.Verified Then
                result.Add(New ExchangeKitMyDevice(rec.DeviceId, rec.DeviceName, rec.Product, rec.Presence, False, ExchangeKitMyDeviceStatus.LinkedMember, canFiles, recEpoch))
            Else
                result.Add(New ExchangeKitMyDevice(rec.DeviceId, rec.DeviceName, rec.Product, rec.Presence, False, ExchangeKitMyDeviceStatus.UnlinkedAccountDevice, False, recEpoch))
            End If
        Next
        Return result.AsReadOnly()
    End Function

    ''' <summary>Unified "My devices" read model distinguishing linked circle members, unlinked account devices, and pre-circle-v1 peers.</summary>
    Public Async Function ListMyDevicesAsync(entryId As String, timeoutMs As Integer,
                                             Optional ct As CancellationToken = Nothing) As Task(Of IReadOnlyList(Of ExchangeKitMyDevice))
        Dim entry As ExchangeEntry = EntryOf(entryId)
        Return Await WithSessionAsync(Of IReadOnlyList(Of ExchangeKitMyDevice))(entry, ct, Async Function(session)
            Await DirectoryOfAsync(session, timeoutMs, ct).ConfigureAwait(False)
            Dim live As ExchangeControlSession = session.LiveControlSession()
            If live Is Nothing Then Throw New InvalidOperationException("no device list: offline")
            Dim snap As ExchangeDirectorySnapshot = live.Model.Snapshot()
            Dim state As ExchangeCircleState = Nothing
            _ports.Entries.CircleStoreFor(entry.Id).TryLoad(state)
            Try
                Dim scopeBytes As Byte() = Nothing
                live.TryBuildCurrentCircleScope(scopeBytes)
                If state IsNot Nothing AndAlso scopeBytes IsNot Nothing AndAlso scopeBytes.Length > 0 Then
                    RotationProcessorFor(entry.Id).RefreshTrustedMembers(state, scopeBytes, snap, entry.DeviceId, _ports.Entries.TrustStoreFor(entry.Id))
                End If
                Return ClassifyMyDevices(snap, entry.DeviceId, state, scopeBytes, _ports.Entries.TrustStoreFor(entry.Id), True)
            Finally
                state?.Dispose()
            End Try
        End Function).ConfigureAwait(False)
    End Function

    ''' <summary>Returns the device ids eligible for sealing/broadcast-update (filtered to verified circle members when personal mode is active).</summary>
    Public Async Function GetCircleSealRecipientsAsync(entryId As String, timeoutMs As Integer,
                                                       Optional includeSelf As Boolean = False,
                                                       Optional ct As CancellationToken = Nothing) As Task(Of IReadOnlyList(Of String))
        Dim entry As ExchangeEntry = EntryOf(entryId)
        Return Await WithSessionAsync(Of IReadOnlyList(Of String))(entry, ct, Async Function(session)
            Await DirectoryOfAsync(session, timeoutMs, ct).ConfigureAwait(False)
            Dim live As ExchangeControlSession = session.LiveControlSession()
            If live Is Nothing Then Return Array.Empty(Of String)()
            Return live.Sealed.Recipients(includeSelf).Select(Function(r) r.DeviceId).ToList().AsReadOnly()
        End Function).ConfigureAwait(False)
    End Function

    ''' <summary>Ensures an epoch-1 personal access circle exists on this entry (bootstrapping and publishing if absent).</summary>
    Public Async Function EnsureCircleAsync(entryId As String, timeoutMs As Integer,
                                            Optional ct As CancellationToken = Nothing) As Task(Of ExchangeKitCircleStatus)
        Dim entry As ExchangeEntry = EntryOf(entryId)
        Return Await WithSessionAsync(Of ExchangeKitCircleStatus)(entry, ct, Async Function(session)
            Await DirectoryOfAsync(session, timeoutMs, ct).ConfigureAwait(False)
            Dim live As ExchangeControlSession = session.LiveControlSession()
            If live Is Nothing OrElse Not live.OffersCircle() Then
                Return New ExchangeKitCircleStatus(entry.Id, False, "", 0UI, 0)
            End If
            Dim store As IExchangeCircleStore = _ports.Entries.CircleStoreFor(entry.Id)
            If store.Exists() Then
                Return ReadCircleStatusInternal(entry.Id)
            End If
            Dim scopeBytes As Byte() = Nothing
            If Not live.TryBuildCurrentCircleScope(scopeBytes) Then
                Return New ExchangeKitCircleStatus(entry.Id, False, "", 0UI, 0)
            End If
            Using ownKey As ExchangeDeviceKey = _ports.Entries.DeviceKeysFor(entry.Id).TryLoad(entry.DeviceId)
                If ownKey Is Nothing Then Return New ExchangeKitCircleStatus(entry.Id, False, "", 0UI, 0)
                Using boot As ExchangeCircleBootstrapResult = Await ExchangeCircleBootstrap.BootstrapAsync(live, store, entry.DeviceId, ownKey.Kem, scopeBytes, ct).ConfigureAwait(False)
                    If boot.Succeeded Then
                        live.RefreshCircleRecipients()
                        RaiseCircleStateChanged(entry.Id)
                    End If
                End Using
            End Using
            Return ReadCircleStatusInternal(entry.Id)
        End Function).ConfigureAwait(False)
    End Function

    ''' <summary>Creates a one-time FMSLINK1: link invitation (bootstrapping circle if needed) and listens for the joiner's request.</summary>
    Public Async Function CreateCircleLinkAsync(entryId As String, timeoutMs As Integer,
                                                Optional ct As CancellationToken = Nothing) As Task(Of ExchangeKitCircleLinkInvite)
        Dim entry As ExchangeEntry = EntryOf(entryId)
        Dim held As SessionUse = Await AcquireAsync(entry, ct).ConfigureAwait(False)
        Dim handedOff As Boolean = False
        Try
            Await DirectoryOfAsync(held.Session, timeoutMs, ct).ConfigureAwait(False)
            Dim live As ExchangeControlSession = held.Session.LiveControlSession()
            If live Is Nothing OrElse Not live.OffersCircle() Then
                Throw New InvalidOperationException("circle feature is not offered by server")
            End If
            Dim scopeBytes As Byte() = Nothing
            If Not live.TryBuildCurrentCircleScope(scopeBytes) Then
                Throw New InvalidOperationException("circle scope cannot be determined")
            End If
            Dim store As IExchangeCircleStore = _ports.Entries.CircleStoreFor(entry.Id)
            Using ownKey As ExchangeDeviceKey = _ports.Entries.DeviceKeysFor(entry.Id).TryLoad(entry.DeviceId)
                If ownKey Is Nothing Then Throw New InvalidOperationException("own device key missing")
                If Not store.Exists() Then
                    Using boot As ExchangeCircleBootstrapResult = Await ExchangeCircleBootstrap.BootstrapAsync(live, store, entry.DeviceId, ownKey.Kem, scopeBytes, ct).ConfigureAwait(False)
                        If Not boot.Succeeded Then Throw New InvalidOperationException("circle bootstrap failed: " & boot.Outcome.ToString())
                        live.RefreshCircleRecipients()
                        RaiseCircleStateChanged(entry.Id)
                    End Using
                End If
                Dim pairing As ExchangePairingResult = Await live.RequestPairingCodeAsync(ct).ConfigureAwait(False)
                If Not pairing.Succeeded Then Throw New InvalidOperationException("pairing code request failed")
                Dim expUnix As Long = 0L
                Dim parsedExp As DateTimeOffset
                If DateTimeOffset.TryParse(pairing.ExpiresAt, Globalization.CultureInfo.InvariantCulture, Globalization.DateTimeStyles.AssumeUniversal Or Globalization.DateTimeStyles.AdjustToUniversal, parsedExp) Then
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
                    Throw New InvalidOperationException("could not format link invitation: " & If(refusal Is Nothing, "", refusal.Reason))
                End If
                Dim invite As New ExchangeKitCircleLinkInvite(Me, entry.Id, held, inviter, linkVal, linkText)
                SyncLock _circleGate
                    _linkInvites(invite.LinkId) = invite
                End SyncLock
                handedOff = True
                Return invite
            End Using
        Catch ex As Exception
            If Not handedOff Then
                Try
                    held.CloseAsync().GetAwaiter().GetResult()
                Catch
                End Try
            End If
            Throw
        End Try
    End Function

    ''' <summary>Enrolls and joins a circle from a one-time FMSLINK1: link with ZERO password typed.</summary>
    Public Async Function JoinCircleByLinkAsync(input As ExchangeKitCircleLinkInput, deviceName As String, timeoutMs As Integer,
                                                Optional confirmTrust As Func(Of String, String, Boolean) = Nothing,
                                                Optional ct As CancellationToken = Nothing) As Task(Of ExchangeKitCircleJoinResult)
        If input Is Nothing OrElse Not input.IsUsable Then
            Return New ExchangeKitCircleJoinResult(ExchangeKitCircleOutcome.BadInput, refusalReason:=If(input Is Nothing, "", input.ReasonToken))
        End If
        Dim link As ExchangeLinkStringValue = input.LinkValue
        If ExchangeCircleLinkJoiner.IsLinkExpired(link, DateTimeOffset.UtcNow.ToUnixTimeSeconds()) Then
            Return New ExchangeKitCircleJoinResult(ExchangeKitCircleOutcome.Expired)
        End If
        Dim connRes As ExchangeConnectionStringResult = ExchangeConnectionString.Build(link.Endpoint, link.Fingerprint, "", link.Login)
        If Not connRes.Succeeded Then
            Return New ExchangeKitCircleJoinResult(ExchangeKitCircleOutcome.BadInput, refusalReason:=connRes.Reason)
        End If
        Dim fmtRefusal As ExchangeConnectionStringResult = Nothing
        Dim connText As String = ExchangeConnectionString.Format(connRes.Value, fmtRefusal)
        If connText Is Nothing Then
            Return New ExchangeKitCircleJoinResult(ExchangeKitCircleOutcome.BadInput)
        End If
        Dim classified As ExchangeConnectInput = ExchangeConnectInput.Classify(connText)
        Dim enrollRes As ExchangeConnectResult = Await ExchangeConnectFlow.RunClassifiedAsync(
            classified, link.Login, link.PairingCode, "", deviceName, _ports, confirmTrust, ct, usePairingCode:=True).ConfigureAwait(False)
        If enrollRes.Kind <> ExchangeConnectResultKind.Added OrElse enrollRes.Entry Is Nothing Then
            Return New ExchangeKitCircleJoinResult(ExchangeKitCircleOutcome.EnrollmentFailed,
                                                   refusalReason:=If(enrollRes.Refusal = ExchangeRefusal.Unknown, enrollRes.Kind.ToString(), ExchangeRefusals.WireName(enrollRes.Refusal)))
        End If
        Dim entry As ExchangeEntry = enrollRes.Entry
        ' A freshly enrolled device joining directly into a circle had no pre-link pins.
        _ports.Entries.RetainedPeersFor(entry.Id).CaptureOnce(entry.DeviceId, Array.Empty(Of KeyValuePair(Of String, String))())
        Dim waiter As New TaskCompletionSource(Of ExchangeCircleQueuedBox)(TaskCreationOptions.RunContinuationsAsynchronously)
        SyncLock _circleGate
            _linkJoinWaiters(link.LinkId) = waiter
        End SyncLock
        Try
            Return Await WithSessionAsync(Of ExchangeKitCircleJoinResult)(entry, ct, Async Function(session)
                Await DirectoryOfAsync(session, timeoutMs, ct).ConfigureAwait(False)
                Dim live As ExchangeControlSession = session.LiveControlSession()
                If live Is Nothing OrElse Not live.OffersCircle() Then
                    Return New ExchangeKitCircleJoinResult(ExchangeKitCircleOutcome.NotOffered, entry.Id, entry.DeviceId)
                End If
                Dim scopeBytes As Byte() = Nothing
                If Not live.TryBuildCurrentCircleScope(scopeBytes) Then
                    Return New ExchangeKitCircleJoinResult(ExchangeKitCircleOutcome.BadInput, entry.Id, entry.DeviceId)
                End If
                Using ownKey As ExchangeDeviceKey = _ports.Entries.DeviceKeysFor(entry.Id).TryLoad(entry.DeviceId)
                    If ownKey Is Nothing Then Return New ExchangeKitCircleJoinResult(ExchangeKitCircleOutcome.BadInput, entry.Id, entry.DeviceId)
                    Dim joinReq As ExchangeEnvelope = ExchangeCircleLinkJoiner.BuildJoinRequest(link, scopeBytes, entry.DeviceId, ownKey.PublicKey)
                    Dim reqReply As ExchangeEnvelope = Await live.RequestAsync(joinReq, {ExchangeEnvelopeTypes.CircleOk}, Math.Max(timeoutMs, 5000), ct).ConfigureAwait(False)
                    If reqReply Is Nothing Then
                        Return New ExchangeKitCircleJoinResult(ExchangeKitCircleOutcome.Offline, entry.Id, entry.DeviceId)
                    End If
                    If reqReply.Is(ExchangeEnvelopeTypes.Refused) Then
                        Return New ExchangeKitCircleJoinResult(ExchangeKitCircleOutcome.Refused, entry.Id, entry.DeviceId, refusalReason:=ExchangeRefusals.WireName(reqReply.Refusal()))
                    End If

                    ' Wait for the join box via push hint OR polling fallback.
                    Dim queuedBox As ExchangeCircleQueuedBox = Nothing
                    Dim deadline As Long = Environment.TickCount64 + Math.Max(timeoutMs, 5000)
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
                        Await Task.WhenAny(waiter.Task, Task.Delay(150, ct)).ConfigureAwait(False)
                    End While
                    If queuedBox Is Nothing Then
                        Return New ExchangeKitCircleJoinResult(ExchangeKitCircleOutcome.TimedOut, entry.Id, entry.DeviceId)
                    End If

                    Using done As ExchangeCircleJoinCompleteResult = Await ExchangeCircleLinkJoiner.CompleteOnSessionAsync(
                        live, link, queuedBox, scopeBytes, entry.DeviceId, ownKey,
                        _ports.Entries.TrustStoreFor(entry.Id), _ports.Entries.CircleStoreFor(entry.Id),
                        ct, input.SourceFilePath).ConfigureAwait(False)
                        If done.Succeeded Then
                            RotationProcessorFor(entry.Id).TrustMember(link.InviterDeviceId)
                            live.RefreshCircleRecipients()
                            RaiseCircleStateChanged(entry.Id)
                            Return New ExchangeKitCircleJoinResult(ExchangeKitCircleOutcome.Ok, entry.Id, entry.DeviceId, done.State.CircleId, done.State.Epoch)
                        End If
                        Return New ExchangeKitCircleJoinResult(MapCircleJoinOutcome(done.Outcome), entry.Id, entry.DeviceId)
                    End Using
                End Using
            End Function).ConfigureAwait(False)
        Finally
            SyncLock _circleGate
                _linkJoinWaiters.Remove(link.LinkId)
            End SyncLock
        End Try
    End Function

    ''' <summary>Starts listening for incoming 6-digit SAS join requests on an already-linked entry.</summary>
    Public Async Function StartCircleSasApproverAsync(entryId As String,
                                                      onPrompt As Func(Of ExchangeKitCircleSasPrompt, CancellationToken, Task(Of Boolean)),
                                                      timeoutMs As Integer,
                                                      Optional ct As CancellationToken = Nothing) As Task(Of ExchangeKitCircleSasApproverHandle)
        Dim entry As ExchangeEntry = EntryOf(entryId)
        Dim held As SessionUse = Await AcquireAsync(entry, ct).ConfigureAwait(False)
        Dim handedOff As Boolean = False
        Try
            Await DirectoryOfAsync(held.Session, timeoutMs, ct).ConfigureAwait(False)
            Dim live As ExchangeControlSession = held.Session.LiveControlSession()
            If live Is Nothing OrElse Not live.OffersCircle() Then Throw New InvalidOperationException("circle feature is not offered by server")
            Dim handle As New ExchangeKitCircleSasApproverHandle(Me, entry.Id, held, onPrompt)
            SyncLock _circleGate
                _sasApprovers(entry.Id) = handle
            End SyncLock
            handedOff = True
            Return handle
        Catch ex As Exception
            If Not handedOff Then
                Try
                    held.CloseAsync().GetAwaiter().GetResult()
                Catch
                End Try
            End If
            Throw
        End Try
    End Function

    ''' <summary>Starts a 6-digit SAS commit-before-reveal join toward <paramref name="approverDeviceId"/>.</summary>
    Public Async Function StartCircleSasJoinAsync(entryId As String, approverDeviceId As String, timeoutMs As Integer,
                                                  Optional ct As CancellationToken = Nothing) As Task(Of ExchangeKitCircleSasJoinHandle)
        Dim entry As ExchangeEntry = EntryOf(entryId)
        Dim held As SessionUse = Await AcquireAsync(entry, ct).ConfigureAwait(False)
        Dim handedOff As Boolean = False
        Try
            Await DirectoryOfAsync(held.Session, timeoutMs, ct).ConfigureAwait(False)
            Dim live As ExchangeControlSession = held.Session.LiveControlSession()
            If live Is Nothing OrElse Not live.OffersCircle() Then Throw New InvalidOperationException("circle feature is not offered by server")
            Dim snap As ExchangeDirectorySnapshot = live.Model.Snapshot()
            Dim approverRec As ExchangeDeviceRecord = snap.Devices.FirstOrDefault(Function(d) d IsNot Nothing AndAlso String.Equals(d.DeviceId, approverDeviceId, StringComparison.Ordinal))
            If approverRec Is Nothing Then Throw New ArgumentException("approver device not found", NameOf(approverDeviceId))
            Dim scopeBytes As Byte() = Nothing
            If Not live.TryBuildCurrentCircleScope(scopeBytes) Then Throw New InvalidOperationException("circle scope cannot be determined")
            Using ownKey As ExchangeDeviceKey = _ports.Entries.DeviceKeysFor(entry.Id).TryLoad(entry.DeviceId)
                If ownKey Is Nothing Then Throw New InvalidOperationException("own device key missing")
                Dim joiner As New ExchangeCircleSasJoiner()
                Dim startRes As ExchangeCircleSasStepResult = joiner.Start(approverDeviceId, approverRec.E2eKem, scopeBytes, entry.DeviceId, ownKey.Kem, Environment.TickCount64)
                If Not startRes.Succeeded OrElse startRes.Envelope Is Nothing Then
                    joiner.Dispose()
                    Throw New InvalidOperationException("could not start SAS join: " & startRes.Outcome.ToString())
                End If
                Dim handle As New ExchangeKitCircleSasJoinHandle(Me, entry.Id, approverDeviceId, held, joiner, startRes.SessionId)
                SyncLock _circleGate
                    _sasJoiners(handle.SessionId) = handle
                End SyncLock
                Dim sent As ExchangeEnvelope = Await live.RequestAsync(startRes.Envelope, {ExchangeEnvelopeTypes.CircleOk}, Math.Max(timeoutMs, 5000), ct).ConfigureAwait(False)
                If sent Is Nothing OrElse Not sent.Is(ExchangeEnvelopeTypes.CircleOk) Then
                    SyncLock _circleGate
                        _sasJoiners.Remove(handle.SessionId)
                    End SyncLock
                    joiner.Dispose()
                    Throw New InvalidOperationException("SAS start refused or offline")
                End If
                handedOff = True
                Return handle
            End Using
        Catch ex As Exception
            If Not handedOff Then
                Try
                    held.CloseAsync().GetAwaiter().GetResult()
                Catch
                End Try
            End If
            Throw
        End Try
    End Function

    ''' <summary>Starts the same-machine same-user Windows named pipe handover server for sibling family programs.</summary>
    Public Async Function StartLocalHandoverServerAsync(entryId As String, timeoutMs As Integer,
                                                        Optional pipeName As String = Nothing,
                                                        Optional ct As CancellationToken = Nothing) As Task(Of ExchangeKitLocalHandoverServer)
        Dim entry As ExchangeEntry = EntryOf(entryId)
        Dim held As SessionUse = Await AcquireAsync(entry, ct).ConfigureAwait(False)
        Dim handedOff As Boolean = False
        Try
            Await DirectoryOfAsync(held.Session, timeoutMs, ct).ConfigureAwait(False)
            Dim live As ExchangeControlSession = held.Session.LiveControlSession()
            If live Is Nothing OrElse Not live.OffersCircle() Then Throw New InvalidOperationException("circle feature is not offered by server")
            Dim store As IExchangeCircleStore = _ports.Entries.CircleStoreFor(entry.Id)
            If Not store.Exists() Then
                Dim scopeBytes As Byte() = Nothing
                If Not live.TryBuildCurrentCircleScope(scopeBytes) Then Throw New InvalidOperationException("circle scope cannot be determined")
                Using ownKey As ExchangeDeviceKey = _ports.Entries.DeviceKeysFor(entry.Id).TryLoad(entry.DeviceId)
                    If ownKey Is Nothing Then Throw New InvalidOperationException("own device key missing")
                    Using boot As ExchangeCircleBootstrapResult = Await ExchangeCircleBootstrap.BootstrapAsync(live, store, entry.DeviceId, ownKey.Kem, scopeBytes, ct).ConfigureAwait(False)
                        If Not boot.Succeeded Then Throw New InvalidOperationException("circle bootstrap failed")
                        live.RefreshCircleRecipients()
                        RaiseCircleStateChanged(entry.Id)
                    End Using
                End Using
            End If
            Dim server As New ExchangeCircleLocalHandoverServer(
                entry.DeviceId,
                Function() _ports.Entries.DeviceKeysFor(entry.Id).TryLoad(entry.DeviceId),
                store,
                _ports.Entries.TrustStoreFor(entry.Id),
                Function()
                    Dim s As Byte() = Nothing
                    live.TryBuildCurrentCircleScope(s)
                    Return s
                End Function,
                pipeName,
                Async Function(token)
                    Dim pairing As ExchangePairingResult = Await live.RequestPairingCodeAsync(token).ConfigureAwait(False)
                    If Not pairing.Succeeded Then Return Nothing
                    Dim ep As String = If(String.IsNullOrWhiteSpace(live.PublicEndpoint), entry.Server, live.PublicEndpoint)
                    Return New ExchangeCircleLocalEnrollInfo(ep, entry.Pin, entry.Login, pairing.Code)
                End Function,
                log:=Sub(line) _adapter.Log(line),
                onSiblingJoined:=Sub(sibId) RotationProcessorFor(entry.Id).TrustMember(sibId))
            server.Start()
            Dim handle As New ExchangeKitLocalHandoverServer(Me, entry.Id, held, server)
            SyncLock _circleGate
                _localServers(entry.Id) = handle
            End SyncLock
            handedOff = True
            Return handle
        Catch ex As Exception
            If Not handedOff Then
                Try
                    held.CloseAsync().GetAwaiter().GetResult()
                Catch
                End Try
            End If
            Throw
        End Try
    End Function

    ''' <summary>Joins the circle of an already-linked family program on the same Windows user and session without typing.</summary>
    Public Async Function JoinCircleLocalAsync(deviceName As String, timeoutMs As Integer,
                                               Optional pipeName As String = Nothing,
                                               Optional existingEntryId As String = "",
                                               Optional ct As CancellationToken = Nothing) As Task(Of ExchangeKitCircleJoinResult)
        Dim ipc As New ExchangeCircleLocalHandoverClient(pipeName)
        Dim entry As ExchangeEntry = Nothing
        If Not String.IsNullOrEmpty(existingEntryId) Then
            entry = EntryOf(existingEntryId)
        Else
            Using infoRes As ExchangeCircleLocalEnrollResult = Await ipc.RequestEnrollInfoAsync(ct).ConfigureAwait(False)
                If Not infoRes.Succeeded Then
                    Return New ExchangeKitCircleJoinResult(MapLocalOutcome(infoRes.Outcome), refusalReason:=infoRes.ErrorToken)
                End If
                Dim info As ExchangeCircleLocalEnrollInfo = infoRes.Info
                Dim connRes As ExchangeConnectionStringResult = ExchangeConnectionString.Build(info.Endpoint, info.Fingerprint, "", info.Login)
                If Not connRes.Succeeded Then
                    Return New ExchangeKitCircleJoinResult(ExchangeKitCircleOutcome.BadInput, refusalReason:=connRes.Reason)
                End If
                Dim fmtRefusal As ExchangeConnectionStringResult = Nothing
                Dim connText As String = ExchangeConnectionString.Format(connRes.Value, fmtRefusal)
                Dim classified As ExchangeConnectInput = ExchangeConnectInput.Classify(connText)
                Dim enrollRes As ExchangeConnectResult = Await ExchangeConnectFlow.RunClassifiedAsync(
                    classified, info.Login, info.PairingCode, "", deviceName, _ports,
                    confirmTrust:=Function(s, fp) String.IsNullOrEmpty(info.Fingerprint) OrElse String.Equals(fp, info.Fingerprint, StringComparison.Ordinal),
                    ct:=ct, usePairingCode:=True).ConfigureAwait(False)
                If enrollRes.Kind <> ExchangeConnectResultKind.Added OrElse enrollRes.Entry Is Nothing Then
                    Return New ExchangeKitCircleJoinResult(ExchangeKitCircleOutcome.EnrollmentFailed,
                                                           refusalReason:=If(enrollRes.Refusal = ExchangeRefusal.Unknown, enrollRes.Kind.ToString(), ExchangeRefusals.WireName(enrollRes.Refusal)))
                End If
                entry = enrollRes.Entry
                ' A freshly enrolled sibling joining directly into a circle had no pre-link pins.
                _ports.Entries.RetainedPeersFor(entry.Id).CaptureOnce(entry.DeviceId, Array.Empty(Of KeyValuePair(Of String, String))())
            End Using
        End If

        Return Await WithSessionAsync(Of ExchangeKitCircleJoinResult)(entry, ct, Async Function(session)
            Await DirectoryOfAsync(session, timeoutMs, ct).ConfigureAwait(False)
            Dim live As ExchangeControlSession = session.LiveControlSession()
            If live Is Nothing OrElse Not live.OffersCircle() Then
                Return New ExchangeKitCircleJoinResult(ExchangeKitCircleOutcome.NotOffered, entry.Id, entry.DeviceId)
            End If
            Dim scopeBytes As Byte() = Nothing
            If Not live.TryBuildCurrentCircleScope(scopeBytes) Then
                Return New ExchangeKitCircleJoinResult(ExchangeKitCircleOutcome.BadInput, entry.Id, entry.DeviceId)
            End If
            Using ownKey As ExchangeDeviceKey = _ports.Entries.DeviceKeysFor(entry.Id).TryLoad(entry.DeviceId)
                If ownKey Is Nothing Then Return New ExchangeKitCircleJoinResult(ExchangeKitCircleOutcome.BadInput, entry.Id, entry.DeviceId)
                Dim joinRes As ExchangeCircleLocalJoinResult = Await ipc.RequestLocalJoinAsync(
                    entry.DeviceId, ownKey.Kem,
                    {ExchangeCircleConstants.CapabilityE2e, ExchangeCircleConstants.CapabilityCircle},
                    Encoding.UTF8.GetString(scopeBytes), ct).ConfigureAwait(False)
                If Not joinRes.Succeeded Then
                    Return New ExchangeKitCircleJoinResult(MapLocalOutcome(joinRes.Outcome), entry.Id, entry.DeviceId, refusalReason:=joinRes.ErrorToken)
                End If
                Using done As ExchangeCircleJoinCompleteResult = Await ExchangeCircleLocalHandoverClient.CompleteLocalJoinOnSessionAsync(
                    live, joinRes.Reply, scopeBytes, entry.DeviceId, ownKey,
                    _ports.Entries.TrustStoreFor(entry.Id), _ports.Entries.CircleStoreFor(entry.Id), ct).ConfigureAwait(False)
                    If done.Succeeded Then
                        RotationProcessorFor(entry.Id).TrustMember(joinRes.Reply.InviterDeviceId)
                        RaiseCircleStateChanged(entry.Id)
                        Return New ExchangeKitCircleJoinResult(ExchangeKitCircleOutcome.Ok, entry.Id, entry.DeviceId, done.State.CircleId, done.State.Epoch)
                    End If
                    Return New ExchangeKitCircleJoinResult(MapCircleJoinOutcome(done.Outcome), entry.Id, entry.DeviceId)
                End Using
            End Using
        End Function).ConfigureAwait(False)
    End Function

    ''' <summary>Undo after a same-machine local handover: rotates secret to E+1 for remaining members, deletes local circle state, and revokes self.</summary>
    Public Async Function UndoLocalCircleJoinAsync(entryId As String, timeoutMs As Integer,
                                                   Optional ct As CancellationToken = Nothing) As Task(Of ExchangeKitCircleRotationResult)
        Dim entry As ExchangeEntry = EntryOf(entryId)
        Return Await WithSessionAsync(Of ExchangeKitCircleRotationResult)(entry, ct, Async Function(session)
            Await DirectoryOfAsync(session, timeoutMs, ct).ConfigureAwait(False)
            Dim live As ExchangeControlSession = session.LiveControlSession()
            If live Is Nothing OrElse Not live.OffersCircle() Then
                Return New ExchangeKitCircleRotationResult(ExchangeKitCircleOutcome.NotOffered)
            End If
            Dim scopeBytes As Byte() = Nothing
            If Not live.TryBuildCurrentCircleScope(scopeBytes) Then
                Return New ExchangeKitCircleRotationResult(ExchangeKitCircleOutcome.BadInput)
            End If
            Using ownKey As ExchangeDeviceKey = _ports.Entries.DeviceKeysFor(entry.Id).TryLoad(entry.DeviceId)
                If ownKey Is Nothing Then Return New ExchangeKitCircleRotationResult(ExchangeKitCircleOutcome.BadInput)
                Dim res As ExchangeCircleLocalUndoResult = Await ExchangeCircleLocalHandoverClient.UndoLocalJoinAsync(
                    live, _ports.Entries.CircleStoreFor(entry.Id), _ports.Entries.TrustStoreFor(entry.Id),
                    entry.DeviceId, ownKey, scopeBytes, DateTimeOffset.UtcNow, ct).ConfigureAwait(False)
                If res.Succeeded Then
                    RaiseCircleStateChanged(entry.Id)
                    Return New ExchangeKitCircleRotationResult(ExchangeKitCircleOutcome.Ok, res.NewEpoch)
                End If
                Dim out As ExchangeKitCircleOutcome
                Select Case res.Outcome
                    Case ExchangeCircleLocalUndoOutcome.NoCircleState : out = ExchangeKitCircleOutcome.NoCircleState
                    Case ExchangeCircleLocalUndoOutcome.EpochOverflow : out = ExchangeKitCircleOutcome.EpochOverflow
                    Case ExchangeCircleLocalUndoOutcome.BoxPutFailed : out = ExchangeKitCircleOutcome.Refused
                    Case ExchangeCircleLocalUndoOutcome.RevokeFailed : out = ExchangeKitCircleOutcome.RevokeFailed
                    Case Else : out = ExchangeKitCircleOutcome.BadBox
                End Select
                Return New ExchangeKitCircleRotationResult(out, res.NewEpoch, refusalReason:=If(res.Refusal = ExchangeRefusal.Unknown, "", ExchangeRefusals.WireName(res.Refusal)))
            End Using
        End Function).ConfigureAwait(False)
    End Function

    ''' <summary>Removes a member (P14): sends revoke BEFORE circle-box-put, rotates circle secret to E+1, republishes circle and sealed records.</summary>
    Public Async Function RemoveCircleMemberAsync(entryId As String, targetDeviceId As String, timeoutMs As Integer,
                                                  Optional ct As CancellationToken = Nothing) As Task(Of ExchangeKitCircleRotationResult)
        Dim entry As ExchangeEntry = EntryOf(entryId)
        Return Await WithSessionAsync(Of ExchangeKitCircleRotationResult)(entry, ct, Async Function(session)
            Await DirectoryOfAsync(session, timeoutMs, ct).ConfigureAwait(False)
            Dim live As ExchangeControlSession = session.LiveControlSession()
            If live Is Nothing OrElse Not live.OffersCircle() Then
                Return New ExchangeKitCircleRotationResult(ExchangeKitCircleOutcome.NotOffered)
            End If
            Dim scopeBytes As Byte() = Nothing
            If Not live.TryBuildCurrentCircleScope(scopeBytes) Then
                Return New ExchangeKitCircleRotationResult(ExchangeKitCircleOutcome.BadInput)
            End If
            Using ownKey As ExchangeDeviceKey = _ports.Entries.DeviceKeysFor(entry.Id).TryLoad(entry.DeviceId)
                If ownKey Is Nothing Then Return New ExchangeKitCircleRotationResult(ExchangeKitCircleOutcome.BadInput)
                Dim res As ExchangeCircleRotationResult = Await ExchangeCircleRotation.RemoveMemberAsync(
                    live, _ports.Entries.CircleStoreFor(entry.Id), _ports.Entries.TrustStoreFor(entry.Id),
                    entry.DeviceId, ownKey, scopeBytes, targetDeviceId, DateTimeOffset.UtcNow,
                    Async Function(newState, tok)
                        live.RefreshCircleRecipients()
                        Await RepublishForCircleAsync(entry.Id, live, tok).ConfigureAwait(False)
                        RaiseCircleStateChanged(entry.Id)
                    End Function,
                    ct).ConfigureAwait(False)
                If res.Succeeded Then
                    RotationProcessorFor(entry.Id).UntrustMember(targetDeviceId)
                    Return New ExchangeKitCircleRotationResult(ExchangeKitCircleOutcome.Ok, res.NewEpoch, res.RecipientCount)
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
                Return New ExchangeKitCircleRotationResult(out, res.NewEpoch, res.RecipientCount,
                                                           If(res.Refusal = ExchangeRefusal.Unknown, "", ExchangeRefusals.WireName(res.Refusal)))
            End Using
        End Function).ConfigureAwait(False)
    End Function

    Friend Sub HandleCircleMessage(entryId As String, session As ExchangeControlSession, message As ExchangeEnvelope)
        If session Is Nothing OrElse message Is Nothing Then Return
        Dim entry As ExchangeEntry = _ports.Entries.Find(entryId)
        If entry Is Nothing Then Return
        If message.Is(ExchangeEnvelopeTypes.CircleJoinRequest) Then
            Dim linkId As String = message.Text("linkId")
            Dim invite As ExchangeKitCircleLinkInvite = Nothing
            SyncLock _circleGate
                _linkInvites.TryGetValue(linkId, invite)
            End SyncLock
            If invite IsNot Nothing Then
                Dim unused As Task = Task.Run(Function() invite.HandleJoinRequestAsync(
                    session, message, _ports.Entries.CircleStoreFor(entry.Id), _ports.Entries.TrustStoreFor(entry.Id),
                    entry.DeviceId, Function() _ports.Entries.DeviceKeysFor(entry.Id).TryLoad(entry.DeviceId)))
            End If
        ElseIf message.Is(ExchangeEnvelopeTypes.CircleSasStart) OrElse message.Is(ExchangeEnvelopeTypes.CircleSasReveal) Then
            Dim approver As ExchangeKitCircleSasApproverHandle = Nothing
            SyncLock _circleGate
                _sasApprovers.TryGetValue(entryId, approver)
            End SyncLock
            If approver IsNot Nothing Then
                Dim unused As Task = Task.Run(Function() approver.HandleMessageAsync(
                    session, message, _ports.Entries.CircleStoreFor(entry.Id), _ports.Entries.TrustStoreFor(entry.Id),
                    entry.DeviceId, Function() _ports.Entries.DeviceKeysFor(entry.Id).TryLoad(entry.DeviceId)))
            End If
        ElseIf message.Is(ExchangeEnvelopeTypes.CircleSasAccept) OrElse message.Is(ExchangeEnvelopeTypes.CircleSasAbort) Then
            Dim sid As String = message.Text("sessionId")
            Dim joiner As ExchangeKitCircleSasJoinHandle = Nothing
            SyncLock _circleGate
                _sasJoiners.TryGetValue(sid, joiner)
            End SyncLock
            If joiner IsNot Nothing Then
                Dim unused As Task = Task.Run(Function() joiner.HandleMessageAsync(session, message))
            End If
        End If
    End Sub

    Private Async Function HandleCircleBoxesPickedUpAsync(session As ExchangeControlSession,
                                                          boxes As IReadOnlyList(Of ExchangeCircleQueuedBox),
                                                          ct As CancellationToken) As Task
        If session Is Nothing OrElse boxes Is Nothing OrElse boxes.Count = 0 Then Return
        Dim ownId As String = session.Sealed.OwnDeviceId
        Dim entry As ExchangeEntry = _ports.Entries.Load().FirstOrDefault(Function(e) String.Equals(e.DeviceId, ownId, StringComparison.Ordinal))
        If entry Is Nothing Then Return

        Dim secretBoxes As New List(Of ExchangeCircleQueuedBox)()
        For Each box As ExchangeCircleQueuedBox In boxes
            If box.Kind = ExchangeWire.CircleBoxKindJoin Then
                Dim waiter As TaskCompletionSource(Of ExchangeCircleQueuedBox) = Nothing
                Dim sasJoiner As ExchangeKitCircleSasJoinHandle = Nothing
                SyncLock _circleGate
                    _linkJoinWaiters.TryGetValue(box.ContextRef, waiter)
                    _sasJoiners.TryGetValue(box.ContextRef, sasJoiner)
                End SyncLock
                If waiter IsNot Nothing Then
                    waiter.TrySetResult(box)
                ElseIf sasJoiner IsNot Nothing Then
                    Await sasJoiner.HandleJoinBoxAsync(
                        session, box, entry.DeviceId,
                        Function() _ports.Entries.DeviceKeysFor(entry.Id).TryLoad(entry.DeviceId),
                        _ports.Entries.TrustStoreFor(entry.Id), _ports.Entries.CircleStoreFor(entry.Id)).ConfigureAwait(False)
                    RaiseCircleStateChanged(entry.Id)
                End If
            ElseIf box.Kind = ExchangeWire.CircleBoxKindSecret Then
                secretBoxes.Add(box)
            End If
        Next

        If secretBoxes.Count > 0 AndAlso session.Model.HasSnapshot Then
            Dim store As IExchangeCircleStore = _ports.Entries.CircleStoreFor(entry.Id)
            If store.Exists() Then
                Dim scopeBytes As Byte() = Nothing
                If session.TryBuildCurrentCircleScope(scopeBytes) Then
                    Using ownKey As ExchangeDeviceKey = _ports.Entries.DeviceKeysFor(entry.Id).TryLoad(entry.DeviceId)
                        If ownKey IsNot Nothing Then
                            Dim proc As ExchangeCircleRotationProcessor = RotationProcessorFor(entry.Id)
                            Dim pickup As ExchangeCirclePickupResult = Await proc.ProcessPendingBoxesAsync(
                                secretBoxes, session, store, _ports.Entries.TrustStoreFor(entry.Id),
                                entry.DeviceId, ownKey, scopeBytes, DateTimeOffset.UtcNow,
                                Async Function(newState, tok)
                                    session.RefreshCircleRecipients()
                                    Await RepublishForCircleAsync(entry.Id, session, tok).ConfigureAwait(False)
                                    RaiseCircleStateChanged(entry.Id)
                                End Function,
                                ct).ConfigureAwait(False)
                            If pickup.StateChanged Then
                                session.RefreshCircleRecipients()
                                RaiseCircleStateChanged(entry.Id)
                            End If
                        End If
                    End Using
                End If
            End If
        End If
    End Function

    Friend Async Function ReleaseCircleHandlesAsync(entryId As String) As Task
        Dim invites As New List(Of ExchangeKitCircleLinkInvite)()
        Dim approver As ExchangeKitCircleSasApproverHandle = Nothing
        Dim localSrv As ExchangeKitLocalHandoverServer = Nothing
        Dim joiners As New List(Of ExchangeKitCircleSasJoinHandle)()
        SyncLock _circleGate
            For Each inv As ExchangeKitCircleLinkInvite In _linkInvites.Values.ToList()
                invites.Add(inv)
            Next
            _sasApprovers.TryGetValue(entryId, approver)
            _localServers.TryGetValue(entryId, localSrv)
            For Each j As ExchangeKitCircleSasJoinHandle In _sasJoiners.Values.ToList()
                joiners.Add(j)
            Next
        End SyncLock
        If localSrv IsNot Nothing Then Await localSrv.CloseAsync().ConfigureAwait(False)
        If approver IsNot Nothing Then Await approver.CloseAsync().ConfigureAwait(False)
        For Each inv As ExchangeKitCircleLinkInvite In invites
            Await inv.CloseAsync().ConfigureAwait(False)
        Next
        For Each j As ExchangeKitCircleSasJoinHandle In joiners
            Await j.CloseAsync().ConfigureAwait(False)
        Next
    End Function

    Private Shared Function MapCircleJoinOutcome(outcome As ExchangeCircleJoinCompleteOutcome) As ExchangeKitCircleOutcome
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

    Private Shared Function MapLocalOutcome(outcome As ExchangeCircleLocalHandoverOutcome) As ExchangeKitCircleOutcome
        Select Case outcome
            Case ExchangeCircleLocalHandoverOutcome.Ok : Return ExchangeKitCircleOutcome.Ok
            Case ExchangeCircleLocalHandoverOutcome.NotRunning : Return ExchangeKitCircleOutcome.NotRunning
            Case ExchangeCircleLocalHandoverOutcome.UntrustedPeer : Return ExchangeKitCircleOutcome.UntrustedPeer
            Case ExchangeCircleLocalHandoverOutcome.TimedOut : Return ExchangeKitCircleOutcome.TimedOut
            Case ExchangeCircleLocalHandoverOutcome.Cancelled : Return ExchangeKitCircleOutcome.Cancelled
            Case ExchangeCircleLocalHandoverOutcome.Refused : Return ExchangeKitCircleOutcome.Refused
            Case Else : Return ExchangeKitCircleOutcome.BadBox
        End Select
    End Function

End Class
