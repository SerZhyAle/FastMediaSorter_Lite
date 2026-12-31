#If Not NETFRAMEWORK Or EXCHANGEKIT_CORE Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System
Imports System.Collections.Generic
Imports System.Globalization
Imports System.IO
Imports System.IO.Pipes
Imports System.Linq
Imports System.Runtime.InteropServices
Imports System.Security.AccessControl
Imports System.Security.Cryptography
Imports System.Security.Principal
Imports System.Text
Imports System.Text.Json
Imports System.Text.Json.Nodes
Imports System.Threading
Imports System.Threading.Tasks
Imports Microsoft.Win32.SafeHandles

' DEVICE-EXCHANGE 1.43 section 67 item IX / P6 / APP-COMMANDS rule 15 (PERSONAL-ACCESS-CIRCLE-2026-12-26.md section 8.3).
' Same-machine same-user Windows named pipe handover (never TCP/UDP):
'   - CurrentUser-only DACL (NetworkSid denied), FirstPipeInstance on server bind.
'   - Peer process verification checks BOTH same Windows user SID AND same Windows session ID on both ends.
'   - Sibling requests optional enrollment info (endpoint, pin, login, single-use pairing code - never password/token),
'     enrolls, then sends (deviceId, e2eKem, capabilities) over the pipe and receives an HPKE Auth
'     circle-join:<linkId> box with method = "local" and proof omitted.
'   - Supports Undo: rotates circleSecret to E+1 excluding self, deletes local circle store, and revokes self.
' Pure library file: zero UI strings, zero Cyrillic, zero logging of secrets or raw ids.

Friend Delegate Function ExchangeCircleLocalPeerVerifier(pipe As PipeStream) As Boolean

Friend NotInheritable Class ExchangeCircleLocalPipe

    Public Const NamePrefix As String = "fms-circle-handover-"
    Public Const ViewerNamePrefix As String = "fms-circle-viewer-handover-"
    Public Const ProtocolVersion As Integer = 1
    Public Const RequestPrepareEnroll As String = "prepare-enroll"
    Public Const RequestCircleLocalJoin As String = "circle-local-join"

    Public Const ErrorBadRequest As String = "bad-request"
    Public Const ErrorUntrustedPeer As String = "untrusted-peer"
    Public Const ErrorNotReady As String = "not-ready"
    Public Const ErrorUnsupported As String = "unsupported"
    Public Const ErrorScopeMismatch As String = "scope-mismatch"
    Public Const ErrorKeyChanged As String = "key-changed"
    Public Const ErrorSealFailed As String = "seal-failed"
    Public Const ErrorUnavailable As String = "unavailable"
    Public Const ErrorNotAhead As String = "not-ahead"
    Public Const ErrorRemoved As String = "removed"

    Public Const MaxRequestBytes As Integer = 16384
    Public Const MaxReplyBytes As Integer = 131072
    Public Const ReadTimeoutMs As Integer = 5000
    Public Const HandlerTimeoutMs As Integer = 20000

    Private Const PROCESS_QUERY_LIMITED_INFORMATION As UInteger = &H1000UI
    Private Const TOKEN_QUERY As UInteger = &H8UI
    Private Const ERROR_SEM_TIMEOUT As Integer = 121

    Private Sub New()
    End Sub

    Public Shared Function NameForSid(sid As String) As String
        Dim h As Byte() = ExchangeCompat.Sha256(Encoding.UTF8.GetBytes(If(sid, "")))
        Return NamePrefix & ExchangeCompat.ToHexString(h, 0, 8).ToLowerInvariant()
    End Function

    Public Shared Function ViewerNameForSid(sid As String) As String
        Dim h As Byte() = ExchangeCompat.Sha256(Encoding.UTF8.GetBytes(If(sid, "")))
        Return ViewerNamePrefix & ExchangeCompat.ToHexString(h, 0, 8).ToLowerInvariant()
    End Function

    Public Shared Function CurrentUserSid() As String
        Using id As WindowsIdentity = WindowsIdentity.GetCurrent()
            Return If(id.User?.Value, "")
        End Using
    End Function

    Public Shared Function CurrentSessionId() As UInteger
        Dim sid As UInteger = 0UI
        If Not ProcessIdToSessionId(CUInt(ExchangeCompat.CurrentProcessId), sid) Then Return UInteger.MaxValue
        Return sid
    End Function

    Public Shared Function PipeName() As String
        Return NameForSid(CurrentUserSid())
    End Function

    Public Shared Function ViewerPipeName() As String
        Return ViewerNameForSid(CurrentUserSid())
    End Function

    Public Shared Function DefaultHandoverPipeNames() As String()
        Return NormalizePipeNames(New String() {PipeName(), ViewerPipeName()}, fallbackToDefaults:=False)
    End Function

    Public Shared Function NormalizePipeNames(pipeNames As IEnumerable(Of String),
                                              Optional fallbackToDefaults As Boolean = True) As String()
        Dim result As New List(Of String)()
        Dim seen As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        If pipeNames IsNot Nothing Then
            For Each raw As String In pipeNames
                If String.IsNullOrWhiteSpace(raw) Then Continue For
                Dim trimmed As String = raw.Trim()
                If seen.Add(trimmed) Then result.Add(trimmed)
            Next
        End If
        If result.Count = 0 AndAlso fallbackToDefaults Then
            Return DefaultHandoverPipeNames()
        End If
        Return result.ToArray()
    End Function

    Public Shared Function ResolveCandidatePipeNames(explicitPipeName As String,
                                                     Optional excludedPipeName As String = Nothing) As String()
        Dim initial As String()
        If Not String.IsNullOrWhiteSpace(explicitPipeName) Then
            initial = NormalizePipeNames(New String() {explicitPipeName}, fallbackToDefaults:=False)
        Else
            initial = DefaultHandoverPipeNames()
        End If
        If String.IsNullOrWhiteSpace(excludedPipeName) Then Return initial
        Dim excl As String = excludedPipeName.Trim()
        Dim filtered As New List(Of String)(initial.Length)
        For Each name As String In initial
            If Not String.Equals(name, excl, StringComparison.OrdinalIgnoreCase) Then
                filtered.Add(name)
            End If
        Next
        Return filtered.ToArray()
    End Function

    ''' <summary>Fast dormant probe checking whether any candidate handover pipe currently has a listening server instance.</summary>
    Public Shared Function HasAnyListeningPipe(pipeNames As IEnumerable(Of String)) As Boolean
        Dim pipes As String() = NormalizePipeNames(pipeNames, fallbackToDefaults:=False)
        For Each name As String In pipes
            If WaitNamedPipeW("\\.\pipe\" & name, 1UI) Then Return True
            If Marshal.GetLastWin32Error() = ERROR_SEM_TIMEOUT Then Return True
        Next
        Return False
    End Function

    ''' <summary>DACL granting FullControl to the current Windows user only and explicitly denying the Network SID.</summary>
    Friend Shared Function BuildSecurity() As PipeSecurity
        Dim security As New PipeSecurity()
        Using id As WindowsIdentity = WindowsIdentity.GetCurrent()
            security.AddAccessRule(New PipeAccessRule(id.User, PipeAccessRights.FullControl, AccessControlType.Allow))
        End Using
        security.AddAccessRule(New PipeAccessRule(New SecurityIdentifier(WellKnownSidType.NetworkSid, Nothing), PipeAccessRights.FullControl, AccessControlType.Deny))
        Return security
    End Function

    Friend Shared Function VerifyPeerSameUserAndSession(pipe As PipeStream) As Boolean
        If pipe Is Nothing Then Return False
        Dim serverPipe As NamedPipeServerStream = TryCast(pipe, NamedPipeServerStream)
        Dim pid As UInteger = 0UI
        If serverPipe IsNot Nothing Then
            If Not GetNamedPipeClientProcessId(serverPipe.SafePipeHandle, pid) Then Return False
        Else
            Dim clientPipe As NamedPipeClientStream = TryCast(pipe, NamedPipeClientStream)
            If clientPipe Is Nothing Then Return False
            If Not GetNamedPipeServerProcessId(clientPipe.SafePipeHandle, pid) Then Return False
        End If
        If pid = 0UI Then Return False

        Dim peerSessionId As UInteger = 0UI
        If Not ProcessIdToSessionId(pid, peerSessionId) Then Return False
        Dim mySessionId As UInteger = CurrentSessionId()
        If mySessionId = UInteger.MaxValue OrElse peerSessionId <> mySessionId Then Return False

        Dim proc As IntPtr = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, False, CInt(pid))
        If proc = IntPtr.Zero Then Return False
        Try
            Dim token As IntPtr = IntPtr.Zero
            If Not OpenProcessToken(proc, TOKEN_QUERY, token) Then Return False
            Try
                Using peerIdentity As New WindowsIdentity(token)
                    Dim peerSid As String = If(peerIdentity.User?.Value, "")
                    Return peerSid.Length > 0 AndAlso String.Equals(peerSid, CurrentUserSid(), StringComparison.OrdinalIgnoreCase)
                End Using
            Finally
                CloseHandle(token)
            End Try
        Catch ex As Exception When TypeOf ex Is ArgumentException OrElse TypeOf ex Is UnauthorizedAccessException
            Return False
        Finally
            CloseHandle(proc)
        End Try
    End Function

    Public Shared Async Function ReadLineAsync(stream As Stream, maxBytes As Integer, ct As CancellationToken) As Task(Of String)
        Dim ms As New MemoryStream()
        Dim buffer(4095) As Byte
        While True
            Dim n As Integer = Await stream.ReadAsync(buffer, 0, buffer.Length, ct).ConfigureAwait(False)
            If n = 0 Then
                If ms.Length = 0 Then Return Nothing
                Exit While
            End If
            Dim newline As Integer = Array.IndexOf(buffer, CByte(10), 0, n)
            Dim take As Integer = If(newline >= 0, newline, n)
            If ms.Length + take > maxBytes Then Throw New InvalidDataException("line too long")
            ms.Write(buffer, 0, take)
            If newline >= 0 Then Exit While
        End While
        Return Encoding.UTF8.GetString(ms.ToArray())
    End Function

    Public Shared Async Function WriteLineAsync(stream As Stream, line As String, ct As CancellationToken) As Task
        Dim bytes As Byte() = Encoding.UTF8.GetBytes(line & vbLf)
        Await stream.WriteAsync(bytes, 0, bytes.Length, ct).ConfigureAwait(False)
        ' Named pipes write directly to the kernel buffer; FlushAsync (FlushFileBuffers) blocks until the peer drains,
        ' which deadlocks when a server rejects an untrusted peer before reading the request line.
        If Not TypeOf stream Is PipeStream Then
            Await stream.FlushAsync(ct).ConfigureAwait(False)
        End If
    End Function

    Public Shared Function BuildReply(ok As Boolean, errorToken As String, dataNode As JsonNode) As String
        Dim o As New JsonObject()
        o("ok") = ok
        o("error") = If(errorToken, "")
        If dataNode IsNot Nothing Then o("data") = dataNode
        Return o.ToJsonString()
    End Function

    <DllImport("kernel32.dll", SetLastError:=True)>
    Private Shared Function GetNamedPipeServerProcessId(pipe As SafePipeHandle, ByRef serverProcessId As UInteger) As Boolean
    End Function

    <DllImport("kernel32.dll", SetLastError:=True)>
    Private Shared Function GetNamedPipeClientProcessId(pipe As SafePipeHandle, ByRef clientProcessId As UInteger) As Boolean
    End Function

    <DllImport("kernel32.dll", SetLastError:=True)>
    Private Shared Function ProcessIdToSessionId(processId As UInteger, ByRef sessionId As UInteger) As Boolean
    End Function

    <DllImport("kernel32.dll", SetLastError:=True)>
    Private Shared Function OpenProcess(desiredAccess As UInteger, inheritHandle As Boolean, processId As Integer) As IntPtr
    End Function

    <DllImport("advapi32.dll", SetLastError:=True)>
    Private Shared Function OpenProcessToken(process As IntPtr, desiredAccess As UInteger, ByRef token As IntPtr) As Boolean
    End Function

    <DllImport("kernel32.dll", SetLastError:=True)>
    Private Shared Function CloseHandle(handle As IntPtr) As Boolean
    End Function

    <DllImport("kernel32.dll", CharSet:=CharSet.Unicode, SetLastError:=True)>
    Private Shared Function WaitNamedPipeW(lpNamedPipeName As String, nTimeOut As UInteger) As Boolean
    End Function

End Class

''' <summary>Single-use enrollment handover metadata (never holds password or deviceToken).</summary>
Friend NotInheritable Class ExchangeCircleLocalEnrollInfo
    Implements IDisposable

    Private _pairingCode As String
    Private _wiped As Boolean

    Public ReadOnly Endpoint As String
    Public ReadOnly Fingerprint As String
    Public ReadOnly Login As String

    Public Sub New(endpoint As String, fingerprint As String, login As String, pairingCode As String)
        Me.Endpoint = If(endpoint, "")
        Me.Fingerprint = If(fingerprint, "")
        Me.Login = If(login, "")
        _pairingCode = If(pairingCode, "")
    End Sub

    Public ReadOnly Property PairingCode As String
        Get
            Return If(_wiped, "", _pairingCode)
        End Get
    End Property

    Public Sub Wipe()
        _pairingCode = ""
        _wiped = True
    End Sub

    Public Sub Dispose() Implements IDisposable.Dispose
        Wipe()
    End Sub

    Public Overrides Function ToString() As String
        Return "ExchangeCircleLocalEnrollInfo"
    End Function

End Class

Friend NotInheritable Class ExchangeCircleLocalJoinReply

    Public ReadOnly LinkId As String
    Public ReadOnly InviterDeviceId As String
    Public ReadOnly InviterKem As String
    Public ReadOnly Scope As String
    Public ReadOnly Box As ExchangeSealedBox

    Public Sub New(linkId As String, inviterDeviceId As String, inviterKem As String, scope As String, box As ExchangeSealedBox)
        Me.LinkId = If(linkId, "")
        Me.InviterDeviceId = If(inviterDeviceId, "")
        Me.InviterKem = If(inviterKem, "")
        Me.Scope = If(scope, "")
        Me.Box = box
    End Sub

    Public Overrides Function ToString() As String
        Return "ExchangeCircleLocalJoinReply"
    End Function

End Class

Friend Enum ExchangeCircleLocalHandoverOutcome
    Ok = 0
    NotRunning = 1
    UntrustedPeer = 2
    Refused = 3
    TimedOut = 4
    Malformed = 5
    Cancelled = 6
End Enum

Friend NotInheritable Class ExchangeCircleLocalEnrollResult
    Implements IDisposable

    Public ReadOnly Outcome As ExchangeCircleLocalHandoverOutcome
    Public ReadOnly ErrorToken As String
    Public ReadOnly Info As ExchangeCircleLocalEnrollInfo

    Public Sub New(outcome As ExchangeCircleLocalHandoverOutcome, errorToken As String, info As ExchangeCircleLocalEnrollInfo)
        Me.Outcome = outcome
        Me.ErrorToken = If(errorToken, "")
        Me.Info = info
    End Sub

    Public ReadOnly Property Succeeded As Boolean
        Get
            Return Outcome = ExchangeCircleLocalHandoverOutcome.Ok AndAlso Info IsNot Nothing
        End Get
    End Property

    Public Sub Dispose() Implements IDisposable.Dispose
        If Info IsNot Nothing Then Info.Dispose()
    End Sub

    Public Overrides Function ToString() As String
        Return "ExchangeCircleLocalEnrollResult " & Outcome.ToString()
    End Function

End Class

Friend NotInheritable Class ExchangeCircleLocalJoinResult

    Public ReadOnly Outcome As ExchangeCircleLocalHandoverOutcome
    Public ReadOnly ErrorToken As String
    Public ReadOnly Reply As ExchangeCircleLocalJoinReply

    Public Sub New(outcome As ExchangeCircleLocalHandoverOutcome, errorToken As String, reply As ExchangeCircleLocalJoinReply)
        Me.Outcome = outcome
        Me.ErrorToken = If(errorToken, "")
        Me.Reply = reply
    End Sub

    Public ReadOnly Property Succeeded As Boolean
        Get
            Return Outcome = ExchangeCircleLocalHandoverOutcome.Ok AndAlso Reply IsNot Nothing
        End Get
    End Property

    Public Overrides Function ToString() As String
        Return "ExchangeCircleLocalJoinResult " & Outcome.ToString()
    End Function

End Class

Friend Enum ExchangeCircleLocalHandoverPickOutcome
    Selected = 0
    NoCandidates = 1
    AllBehindDirectory = 2
    AllInvalid = 3
End Enum

Friend NotInheritable Class ExchangeCircleLocalHandoverPickResult

    Public ReadOnly Outcome As ExchangeCircleLocalHandoverPickOutcome
    Public ReadOnly Reply As ExchangeCircleLocalJoinReply
    Public ReadOnly CircleId As String
    Public ReadOnly Epoch As UInteger
    Public ReadOnly RejectedBehindCount As Integer
    Public ReadOnly RejectedInvalidCount As Integer

    Public Sub New(outcome As ExchangeCircleLocalHandoverPickOutcome,
                   Optional reply As ExchangeCircleLocalJoinReply = Nothing,
                   Optional circleId As String = "",
                   Optional epoch As UInteger = 0UI,
                   Optional rejectedBehindCount As Integer = 0,
                   Optional rejectedInvalidCount As Integer = 0)
        Me.Outcome = outcome
        Me.Reply = reply
        Me.CircleId = If(circleId, "")
        Me.Epoch = epoch
        Me.RejectedBehindCount = Math.Max(0, rejectedBehindCount)
        Me.RejectedInvalidCount = Math.Max(0, rejectedInvalidCount)
    End Sub

    Public ReadOnly Property Succeeded As Boolean
        Get
            Return Outcome = ExchangeCircleLocalHandoverPickOutcome.Selected AndAlso Reply IsNot Nothing
        End Get
    End Property

    Public Overrides Function ToString() As String
        Return "ExchangeCircleLocalHandoverPickResult " & Outcome.ToString()
    End Function

End Class

Friend Enum ExchangeCircleLocalUndoOutcome
    Undone = 0
    NoCircleState = 1
    EpochOverflow = 2
    SealFailed = 3
    BoxPutFailed = 4
    RevokeFailed = 5
End Enum

Friend NotInheritable Class ExchangeCircleLocalUndoResult

    Public ReadOnly Outcome As ExchangeCircleLocalUndoOutcome
    Public ReadOnly NewEpoch As UInteger
    Public ReadOnly Refusal As ExchangeRefusal
    Public ReadOnly Rotated As Boolean

    Public Sub New(outcome As ExchangeCircleLocalUndoOutcome, Optional newEpoch As UInteger = 0UI,
                   Optional refusal As ExchangeRefusal = ExchangeRefusal.Unknown,
                   Optional rotated As Boolean? = Nothing)
        Me.Outcome = outcome
        Me.NewEpoch = newEpoch
        Me.Refusal = refusal
        Me.Rotated = If(rotated.HasValue, rotated.Value, outcome = ExchangeCircleLocalUndoOutcome.Undone)
    End Sub

    Public ReadOnly Property Succeeded As Boolean
        Get
            Return Outcome = ExchangeCircleLocalUndoOutcome.Undone
        End Get
    End Property

    Public Overrides Function ToString() As String
        Return "ExchangeCircleLocalUndoResult " & Outcome.ToString()
    End Function

End Class

''' <summary>Named-pipe server serving same-machine same-user circle handover requests (dormant until Start is called).</summary>
Friend NotInheritable Class ExchangeCircleLocalHandoverServer
    Implements IDisposable

    Private Const MaxInstances As Integer = 4
    Private Const DefaultCreateRetryInitialMs As Integer = 50
    Private Const DefaultCreateRetryMaxMs As Integer = 1000
    Private Const DefaultCreateRetryMaxAttempts As Integer = 25

    Private ReadOnly _pipeName As String
    Private ReadOnly _ownDeviceId As String
    Private ReadOnly _loadOwnKey As Func(Of ExchangeDeviceKey)
    Private ReadOnly _circleStore As IExchangeCircleStore
    Private ReadOnly _trustStore As IExchangeSealedTrustStore
    Private ReadOnly _getScope As Func(Of Byte())
    Private ReadOnly _prepareEnrollAsync As Func(Of CancellationToken, Task(Of ExchangeCircleLocalEnrollInfo))
    Private ReadOnly _peerVerifier As ExchangeCircleLocalPeerVerifier
    Private ReadOnly _utcClock As Func(Of DateTimeOffset)
    Private ReadOnly _log As Action(Of String)
    Private ReadOnly _onSiblingJoined As Action(Of String)
    Private ReadOnly _onSiblingRepaired As Action(Of String)
    Private ReadOnly _isBehind As Func(Of Boolean)
    Private ReadOnly _cts As New CancellationTokenSource()
    Private _createInstanceOverride As Func(Of Boolean, NamedPipeServerStream)
    Private _createRetryInitialMs As Integer = DefaultCreateRetryInitialMs
    Private _createRetryMaxMs As Integer = DefaultCreateRetryMaxMs
    Private _createRetryMaxAttempts As Integer = DefaultCreateRetryMaxAttempts
    Private _acceptLoopStopped As Integer
    Private _first As NamedPipeServerStream
    Private _loop As Task
    Private _disposed As Boolean

    Public Sub New(ownDeviceId As String,
                   loadOwnKey As Func(Of ExchangeDeviceKey),
                   circleStore As IExchangeCircleStore,
                   trustStore As IExchangeSealedTrustStore,
                   getScope As Func(Of Byte()),
                   Optional pipeName As String = Nothing,
                   Optional prepareEnrollAsync As Func(Of CancellationToken, Task(Of ExchangeCircleLocalEnrollInfo)) = Nothing,
                   Optional peerVerifier As ExchangeCircleLocalPeerVerifier = Nothing,
                   Optional utcClock As Func(Of DateTimeOffset) = Nothing,
                   Optional log As Action(Of String) = Nothing,
                   Optional onSiblingJoined As Action(Of String) = Nothing,
                   Optional onSiblingRepaired As Action(Of String) = Nothing,
                   Optional isBehind As Func(Of Boolean) = Nothing)
        If String.IsNullOrEmpty(ownDeviceId) Then Throw New ArgumentException("ownDeviceId required", NameOf(ownDeviceId))
        If loadOwnKey Is Nothing Then Throw New ArgumentNullException(NameOf(loadOwnKey))
        If circleStore Is Nothing Then Throw New ArgumentNullException(NameOf(circleStore))
        If getScope Is Nothing Then Throw New ArgumentNullException(NameOf(getScope))
        _ownDeviceId = ownDeviceId
        _loadOwnKey = loadOwnKey
        _circleStore = circleStore
        _trustStore = trustStore
        _getScope = getScope
        _pipeName = If(String.IsNullOrEmpty(pipeName), ExchangeCircleLocalPipe.PipeName(), pipeName)
        _prepareEnrollAsync = prepareEnrollAsync
        _peerVerifier = If(peerVerifier, AddressOf ExchangeCircleLocalPipe.VerifyPeerSameUserAndSession)
        _utcClock = If(utcClock, Function() DateTimeOffset.UtcNow)
        _log = If(log, Sub(line) Return)
        _onSiblingJoined = onSiblingJoined
        _onSiblingRepaired = onSiblingRepaired
        _isBehind = isBehind
    End Sub

    Private Function IsBehindNow() As Boolean
        Return _isBehind IsNot Nothing AndAlso _isBehind.Invoke()
    End Function

    Public ReadOnly Property PipeName As String
        Get
            Return _pipeName
        End Get
    End Property

    Friend ReadOnly Property AcceptLoopStopped As Boolean
        Get
            Return Volatile.Read(_acceptLoopStopped) <> 0
        End Get
    End Property

    Friend Function CreateDefaultInstanceForTest(first As Boolean) As NamedPipeServerStream
        Return CreateDefaultInstance(first)
    End Function

    Friend Sub SetCreateInstanceForTest(factory As Func(Of Boolean, NamedPipeServerStream))
        _createInstanceOverride = factory
    End Sub

    Friend Sub SetCreateRetryPolicyForTest(initialDelayMs As Integer, maxDelayMs As Integer, maxRetries As Integer)
        Dim clampedInitial As Integer = Math.Max(1, initialDelayMs)
        _createRetryInitialMs = clampedInitial
        _createRetryMaxMs = Math.Max(clampedInitial, maxDelayMs)
        _createRetryMaxAttempts = Math.Max(0, maxRetries)
    End Sub

    Private Function CreateInstance(first As Boolean) As NamedPipeServerStream
        If _createInstanceOverride IsNot Nothing Then
            Return _createInstanceOverride.Invoke(first)
        End If
        Return CreateDefaultInstance(first)
    End Function

    Private Function CreateDefaultInstance(first As Boolean) As NamedPipeServerStream
        Dim options As PipeOptions = PipeOptions.Asynchronous
#If NETFRAMEWORK Then
        If first Then options = options Or CType(&H80000, PipeOptions) ' FILE_FLAG_FIRST_PIPE_INSTANCE
#Else
        If first Then options = options Or PipeOptions.FirstPipeInstance
#End If
        Return NamedPipeServerStreamAcl.Create(_pipeName, PipeDirection.InOut, MaxInstances, PipeTransmissionMode.Byte, options,
                                               ExchangeCircleLocalPipe.MaxRequestBytes, ExchangeCircleLocalPipe.MaxRequestBytes, ExchangeCircleLocalPipe.BuildSecurity())
    End Function

    Public Sub Start()
        If _first IsNot Nothing Then Throw New InvalidOperationException("already started")
        Try
            _first = CreateInstance(True)
        Catch ex As UnauthorizedAccessException
            Throw New IOException("The handover pipe name is already in use.", ex)
        End Try
        _loop = Task.Run(Function() AcceptLoopAsync(_cts.Token))
    End Sub

    Private Async Function CreateNextInstanceAsync(ct As CancellationToken) As Task(Of NamedPipeServerStream)
        Dim attempt As Integer = 0
        Dim delayMs As Integer = Math.Max(1, _createRetryInitialMs)
        Dim maxDelayMs As Integer = Math.Max(delayMs, _createRetryMaxMs)
        Dim maxAttempts As Integer = Math.Max(0, _createRetryMaxAttempts)
        Dim loggedRetrying As Boolean = False
        While Not ct.IsCancellationRequested
            Dim retryFailed As Boolean = False
            Try
                Dim nextServer As NamedPipeServerStream = CreateInstance(False)
                If loggedRetrying Then
                    _log.Invoke("circle handover: pipe accept loop recovered")
                End If
                Return nextServer
            Catch ex As IOException
                retryFailed = True
            Catch ex As UnauthorizedAccessException
                Volatile.Write(_acceptLoopStopped, 1)
                _log.Invoke("circle handover: accept loop stopped")
                Return Nothing
            Catch ex As ObjectDisposedException
                Volatile.Write(_acceptLoopStopped, 1)
                Return Nothing
            End Try
            If retryFailed Then
                attempt += 1
                If attempt > maxAttempts Then
                    Volatile.Write(_acceptLoopStopped, 1)
                    _log.Invoke("circle handover: accept loop stopped after pipe create failures")
                    Return Nothing
                End If
                If Not loggedRetrying Then
                    loggedRetrying = True
                    _log.Invoke("circle handover: pipe instance unavailable, retrying")
                End If
                Try
                    Await Task.Delay(delayMs, ct).ConfigureAwait(False)
                Catch cancelEx As OperationCanceledException
                    Return Nothing
                End Try
                delayMs = If(delayMs >= maxDelayMs \ 2, maxDelayMs, delayMs * 2)
                If delayMs > maxDelayMs Then delayMs = maxDelayMs
            End If
        End While
        Return Nothing
    End Function

    Private Async Function AcceptLoopAsync(ct As CancellationToken) As Task
        Dim server As NamedPipeServerStream = _first
        Try
            While Not ct.IsCancellationRequested
                Dim failed As Boolean = False
                Try
                    Await server.WaitForConnectionAsync(ct).ConfigureAwait(False)
                Catch ex As OperationCanceledException
                    server.Dispose()
                    server = Nothing
                    Return
                Catch ex As IOException
                    failed = True
                End Try
                If failed Then
                    server.Dispose()
                    server = Nothing
                    Try
                        Await Task.Delay(_createRetryInitialMs, ct).ConfigureAwait(False)
                    Catch ex As OperationCanceledException
                        Return
                    End Try
                    server = Await CreateNextInstanceAsync(ct).ConfigureAwait(False)
                    If server Is Nothing Then Return
                    Continue While
                End If
                Dim connected As NamedPipeServerStream = server
                server = Nothing
                Dim unused As Task = Task.Run(Function() ServeAsync(connected, ct))
                server = Await CreateNextInstanceAsync(ct).ConfigureAwait(False)
                If server Is Nothing Then Return
            End While
        Finally
            If server IsNot Nothing Then
                Try
                    server.Dispose()
                Catch
                End Try
            End If
            Volatile.Write(_acceptLoopStopped, 1)
        End Try
    End Function

    Private Async Function ServeAsync(pipe As NamedPipeServerStream, ct As CancellationToken) As Task
        Using pipe
            Using handlerCts As CancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(ct)
                handlerCts.CancelAfter(ExchangeCircleLocalPipe.HandlerTimeoutMs)
                Try
                    If Not _peerVerifier.Invoke(pipe) Then
                        _log.Invoke("circle handover: refused untrusted peer")
                        Try
                            Await ExchangeCircleLocalPipe.WriteLineAsync(pipe, ExchangeCircleLocalPipe.BuildReply(False, ExchangeCircleLocalPipe.ErrorUntrustedPeer, Nothing), handlerCts.Token).ConfigureAwait(False)
                            Await Task.WhenAny(Task.Run(Sub()
                                                            Try
                                                                pipe.WaitForPipeDrain()
                                                            Catch
                                                            End Try
                                                        End Sub), Task.Delay(500, handlerCts.Token)).ConfigureAwait(False)
                        Catch
                        End Try
                        Return
                    End If

                    Dim line As String
                    Using readCts As CancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(handlerCts.Token)
                        readCts.CancelAfter(ExchangeCircleLocalPipe.ReadTimeoutMs)
                        line = Await ExchangeCircleLocalPipe.ReadLineAsync(pipe, ExchangeCircleLocalPipe.MaxRequestBytes, readCts.Token).ConfigureAwait(False)
                    End Using

                    Dim replyJson As String = Await HandleRequestAsync(line, handlerCts.Token).ConfigureAwait(False)
                    Await ExchangeCircleLocalPipe.WriteLineAsync(pipe, replyJson, handlerCts.Token).ConfigureAwait(False)
                    pipe.WaitForPipeDrain()
                Catch ex As Exception When TypeOf ex Is OperationCanceledException OrElse TypeOf ex Is IOException OrElse TypeOf ex Is InvalidDataException OrElse TypeOf ex Is ObjectDisposedException
                End Try
            End Using
        End Using
    End Function

    Private Async Function HandleRequestAsync(line As String, ct As CancellationToken) As Task(Of String)
        If String.IsNullOrWhiteSpace(line) Then
            Return ExchangeCircleLocalPipe.BuildReply(False, ExchangeCircleLocalPipe.ErrorBadRequest, Nothing)
        End If
        Try
            Using doc As JsonDocument = JsonDocument.Parse(line)
                Dim root As JsonElement = doc.RootElement
                If root.ValueKind <> JsonValueKind.Object Then
                    Return ExchangeCircleLocalPipe.BuildReply(False, ExchangeCircleLocalPipe.ErrorBadRequest, Nothing)
                End If
                Dim vEl As JsonElement = Nothing
                Dim ver As Integer = 0
                If Not root.TryGetProperty("v", vEl) OrElse vEl.ValueKind <> JsonValueKind.Number OrElse Not vEl.TryGetInt32(ver) OrElse ver <> ExchangeCircleLocalPipe.ProtocolVersion Then
                    Return ExchangeCircleLocalPipe.BuildReply(False, ExchangeCircleLocalPipe.ErrorBadRequest, Nothing)
                End If
                Dim typeEl As JsonElement = Nothing
                If Not root.TryGetProperty("type", typeEl) OrElse typeEl.ValueKind <> JsonValueKind.String Then
                    Return ExchangeCircleLocalPipe.BuildReply(False, ExchangeCircleLocalPipe.ErrorBadRequest, Nothing)
                End If
                Select Case typeEl.GetString()
                    Case ExchangeCircleLocalPipe.RequestPrepareEnroll
                        Return Await HandlePrepareEnrollAsync(ct).ConfigureAwait(False)
                    Case ExchangeCircleLocalPipe.RequestCircleLocalJoin
                        Return HandleLocalJoin(root)
                    Case Else
                        Return ExchangeCircleLocalPipe.BuildReply(False, ExchangeCircleLocalPipe.ErrorBadRequest, Nothing)
                End Select
            End Using
        Catch ex As JsonException
            Return ExchangeCircleLocalPipe.BuildReply(False, ExchangeCircleLocalPipe.ErrorBadRequest, Nothing)
        End Try
    End Function

    Private Async Function HandlePrepareEnrollAsync(ct As CancellationToken) As Task(Of String)
        If IsBehindNow() Then
            Return ExchangeCircleLocalPipe.BuildReply(False, ExchangeCircleLocalPipe.ErrorNotReady, Nothing)
        End If
        If _prepareEnrollAsync Is Nothing Then
            Return ExchangeCircleLocalPipe.BuildReply(False, ExchangeCircleLocalPipe.ErrorUnavailable, Nothing)
        End If
        Using info As ExchangeCircleLocalEnrollInfo = Await _prepareEnrollAsync.Invoke(ct).ConfigureAwait(False)
            If IsBehindNow() Then
                Return ExchangeCircleLocalPipe.BuildReply(False, ExchangeCircleLocalPipe.ErrorNotReady, Nothing)
            End If
            If info Is Nothing OrElse String.IsNullOrWhiteSpace(info.Endpoint) OrElse String.IsNullOrWhiteSpace(info.Login) OrElse String.IsNullOrWhiteSpace(info.PairingCode) Then
                Return ExchangeCircleLocalPipe.BuildReply(False, ExchangeCircleLocalPipe.ErrorUnavailable, Nothing)
            End If
            Dim data As New JsonObject()
            data("endpoint") = info.Endpoint
            data("fingerprint") = info.Fingerprint
            data("login") = info.Login
            data("pairingCode") = info.PairingCode
            Return ExchangeCircleLocalPipe.BuildReply(True, "", data)
        End Using
    End Function

    Private Function HandleLocalJoin(root As JsonElement) As String
        If IsBehindNow() Then
            Return ExchangeCircleLocalPipe.BuildReply(False, ExchangeCircleLocalPipe.ErrorNotReady, Nothing)
        End If
        Dim idEl As JsonElement = Nothing
        Dim kemEl As JsonElement = Nothing
        Dim capsEl As JsonElement = Nothing
        If Not root.TryGetProperty("deviceId", idEl) OrElse idEl.ValueKind <> JsonValueKind.String Then
            Return ExchangeCircleLocalPipe.BuildReply(False, ExchangeCircleLocalPipe.ErrorBadRequest, Nothing)
        End If
        If Not root.TryGetProperty("e2eKem", kemEl) OrElse kemEl.ValueKind <> JsonValueKind.String Then
            Return ExchangeCircleLocalPipe.BuildReply(False, ExchangeCircleLocalPipe.ErrorBadRequest, Nothing)
        End If
        If Not root.TryGetProperty("capabilities", capsEl) OrElse capsEl.ValueKind <> JsonValueKind.Array Then
            Return ExchangeCircleLocalPipe.BuildReply(False, ExchangeCircleLocalPipe.ErrorBadRequest, Nothing)
        End If

        Dim siblingDeviceId As String = If(idEl.GetString(), "")
        Dim siblingKem As String = If(kemEl.GetString(), "")
        If Not ExchangeIds.IsValidId(siblingDeviceId) OrElse String.Equals(siblingDeviceId, _ownDeviceId, StringComparison.Ordinal) Then
            Return ExchangeCircleLocalPipe.BuildReply(False, ExchangeCircleLocalPipe.ErrorBadRequest, Nothing)
        End If
        Dim siblingKemRaw As Byte() = Nothing
        If Not ExchangeDeviceKey.TryParseKem(siblingKem, siblingKemRaw) Then
            Return ExchangeCircleLocalPipe.BuildReply(False, ExchangeCircleLocalPipe.ErrorBadRequest, Nothing)
        End If

        Dim hasE2e As Boolean = False
        Dim hasCircle As Boolean = False
        For Each item As JsonElement In capsEl.EnumerateArray()
            If item.ValueKind <> JsonValueKind.String Then Continue For
            Dim cap As String = item.GetString()
            If String.Equals(cap, ExchangeCircleConstants.CapabilityE2e, StringComparison.Ordinal) Then hasE2e = True
            If String.Equals(cap, ExchangeCircleConstants.CapabilityCircle, StringComparison.Ordinal) Then hasCircle = True
        Next
        If Not hasE2e OrElse Not hasCircle Then
            Return ExchangeCircleLocalPipe.BuildReply(False, ExchangeCircleLocalPipe.ErrorUnsupported, Nothing)
        End If

        Dim hostScopeBytes As Byte() = _getScope.Invoke()
        If hostScopeBytes Is Nothing OrElse hostScopeBytes.Length = 0 Then
            Return ExchangeCircleLocalPipe.BuildReply(False, ExchangeCircleLocalPipe.ErrorNotReady, Nothing)
        End If
        Dim hostScopeText As String = Encoding.UTF8.GetString(hostScopeBytes)
        Dim reqScopeEl As JsonElement = Nothing
        If root.TryGetProperty("scope", reqScopeEl) AndAlso reqScopeEl.ValueKind = JsonValueKind.String Then
            Dim reqScope As String = If(reqScopeEl.GetString(), "")
            If reqScope.Length > 0 AndAlso Not String.Equals(reqScope, hostScopeText, StringComparison.Ordinal) Then
                Return ExchangeCircleLocalPipe.BuildReply(False, ExchangeCircleLocalPipe.ErrorScopeMismatch, Nothing)
            End If
        End If

        Dim isRepair As Boolean = False
        Dim repairEl As JsonElement = Nothing
        If root.TryGetProperty("repair", repairEl) AndAlso repairEl.ValueKind = JsonValueKind.True Then
            isRepair = True
        End If
        Dim reqCircleId As String = ""
        Dim cidEl As JsonElement = Nothing
        If root.TryGetProperty("circleId", cidEl) AndAlso cidEl.ValueKind = JsonValueKind.String Then
            reqCircleId = If(cidEl.GetString(), "")
        End If
        Dim minEpoch As UInteger = 0UI
        Dim minEl As JsonElement = Nothing
        If root.TryGetProperty("minEpoch", minEl) AndAlso minEl.ValueKind = JsonValueKind.Number Then
            minEl.TryGetUInt32(minEpoch)
        End If

        Dim circleState As ExchangeCircleState = Nothing
        If Not _circleStore.TryLoad(circleState) OrElse circleState Is Nothing Then
            Return ExchangeCircleLocalPipe.BuildReply(False, ExchangeCircleLocalPipe.ErrorNotReady, Nothing)
        End If
        Using circleState
            If reqCircleId.Length > 0 AndAlso Not String.Equals(reqCircleId, circleState.CircleId, StringComparison.Ordinal) Then
                Return ExchangeCircleLocalPipe.BuildReply(False, ExchangeCircleLocalPipe.ErrorScopeMismatch, Nothing)
            End If
            If minEpoch > 0UI AndAlso circleState.Epoch <= minEpoch Then
                Return ExchangeCircleLocalPipe.BuildReply(False, ExchangeCircleLocalPipe.ErrorNotAhead, Nothing)
            End If
            If circleState.RemovedDeviceIds.Contains(siblingDeviceId, StringComparer.Ordinal) Then
                Return ExchangeCircleLocalPipe.BuildReply(False, ExchangeCircleLocalPipe.ErrorRemoved, Nothing)
            End If
            Using ownKey As ExchangeDeviceKey = _loadOwnKey.Invoke()
                If ownKey Is Nothing Then
                    Return ExchangeCircleLocalPipe.BuildReply(False, ExchangeCircleLocalPipe.ErrorNotReady, Nothing)
                End If
                If _trustStore IsNot Nothing Then
                    Dim kept As String = _trustStore.TryGet(_ownDeviceId, siblingDeviceId)
                    If kept.Length > 0 AndAlso Not String.Equals(kept, siblingKem, StringComparison.Ordinal) Then
                        Return ExchangeCircleLocalPipe.BuildReply(False, ExchangeCircleLocalPipe.ErrorKeyChanged, Nothing)
                    End If
                    If Not _trustStore.Keep(_ownDeviceId, siblingDeviceId, siblingKem) Then
                        Return ExchangeCircleLocalPipe.BuildReply(False, ExchangeCircleLocalPipe.ErrorKeyChanged, Nothing)
                    End If
                End If

                Dim linkIdRaw(ExchangeCircleConstants.LinkIdBytes - 1) As Byte
                ExchangeCompat.FillRandom(linkIdRaw)
                Dim linkId As String = ExchangeCircleCrypto.EncodeBase64Url(linkIdRaw)
                Dim circleSecret As Byte() = circleState.CopySecret()
                If circleSecret Is Nothing Then
                    Return ExchangeCircleLocalPipe.BuildReply(False, ExchangeCircleLocalPipe.ErrorNotReady, Nothing)
                End If
                Try
                    Dim issuedAt As String = _utcClock.Invoke().ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture)
                    ' Method = "local", Proof = "" (omitted on wire per PERSONAL-ACCESS-CIRCLE section 8.3).
                    Using payload As New ExchangeCircleJoinPayload(
                        ExchangeCircleConstants.FormatVersion, linkId, ExchangeCircleConstants.MethodLocal,
                        circleState.CircleId, circleState.Epoch, circleSecret, "", issuedAt)
                        Dim sealed As ExchangeCircleBoxSealResult = ExchangeCircleBoxes.SealJoinBox(
                            payload, _ownDeviceId, ownKey, New ExchangeSealedRecipient(siblingDeviceId, siblingKem))
                        If Not sealed.Succeeded Then
                            Return ExchangeCircleLocalPipe.BuildReply(False, ExchangeCircleLocalPipe.ErrorSealFailed, Nothing)
                        End If
                        Dim data As New JsonObject()
                        data("linkId") = linkId
                        data("inviterDeviceId") = _ownDeviceId
                        data("inviterKem") = ownKey.Kem
                        data("scope") = hostScopeText
                        data("box") = JsonNode.Parse(sealed.Box.ToJson())
                        If isRepair Then
                            _log.Invoke("circle handover: issued local repair box for " & ExchangeIds.ForLog(siblingDeviceId))
                            If _onSiblingRepaired IsNot Nothing Then
                                _onSiblingRepaired.Invoke(siblingDeviceId)
                            Else
                                _onSiblingJoined?.Invoke(siblingDeviceId)
                            End If
                        Else
                            _log.Invoke("circle handover: issued local join box for " & ExchangeIds.ForLog(siblingDeviceId))
                            _onSiblingJoined?.Invoke(siblingDeviceId)
                        End If
                        Return ExchangeCircleLocalPipe.BuildReply(True, "", data)
                    End Using
                Finally
                    CryptographicOperations.ZeroMemory(circleSecret)
                End Try
            End Using
        End Using
    End Function

    Public Sub Dispose() Implements IDisposable.Dispose
        If _disposed Then Return
        _disposed = True
        Try
            _cts.Cancel()
        Catch
        End Try
        Try
            If _loop IsNot Nothing Then _loop.Wait(1500)
        Catch
        End Try
        Try
            _first?.Dispose()
        Catch
        End Try
        _cts.Dispose()
    End Sub

    Public Overrides Function ToString() As String
        Return "ExchangeCircleLocalHandoverServer"
    End Function

End Class

''' <summary>Named-pipe client used by a sibling program under the same Windows user and session.</summary>
Friend NotInheritable Class ExchangeCircleLocalHandoverClient

    Private ReadOnly _pipeName As String
    Private ReadOnly _connectTimeoutMs As Integer
    Private ReadOnly _peerVerifier As ExchangeCircleLocalPeerVerifier

    Public Sub New(Optional pipeName As String = Nothing,
                   Optional connectTimeoutMs As Integer = 1000,
                   Optional peerVerifier As ExchangeCircleLocalPeerVerifier = Nothing)
        _pipeName = If(String.IsNullOrEmpty(pipeName), ExchangeCircleLocalPipe.PipeName(), pipeName)
        _connectTimeoutMs = Math.Max(200, connectTimeoutMs)
        _peerVerifier = If(peerVerifier, AddressOf ExchangeCircleLocalPipe.VerifyPeerSameUserAndSession)
    End Sub

    Public Shared Function TryValidateEnrollInfo(endpoint As String, fingerprint As String, login As String, pairingCode As String) As Boolean
        If String.IsNullOrEmpty(endpoint) OrElse String.IsNullOrEmpty(login) OrElse String.IsNullOrEmpty(pairingCode) Then Return False
        Dim built As ExchangeConnectionStringResult = ExchangeConnectionString.Build(endpoint, If(fingerprint, ""), "", login)
        If Not built.Succeeded Then Return False
        Return ExchangeLinkString.IsValidPairingCode(pairingCode)
    End Function

    Public Shared Function TryValidateEnrollInfo(info As ExchangeCircleLocalEnrollInfo) As Boolean
        If info Is Nothing Then Return False
        Return TryValidateEnrollInfo(info.Endpoint, info.Fingerprint, info.Login, info.PairingCode)
    End Function

    Public Async Function RequestEnrollInfoAsync(ct As CancellationToken) As Task(Of ExchangeCircleLocalEnrollResult)
        Dim req As New JsonObject()
        req("v") = ExchangeCircleLocalPipe.ProtocolVersion
        req("type") = ExchangeCircleLocalPipe.RequestPrepareEnroll
        Dim raw = Await SendAsync(req.ToJsonString(), 15000, ct).ConfigureAwait(False)
        If raw.Outcome <> ExchangeCircleLocalHandoverOutcome.Ok Then
            Return New ExchangeCircleLocalEnrollResult(raw.Outcome, raw.ErrorToken, Nothing)
        End If
        Try
            Using doc As JsonDocument = JsonDocument.Parse(raw.DataJson)
                Dim root As JsonElement = doc.RootElement
                If root.ValueKind <> JsonValueKind.Object Then
                    Return New ExchangeCircleLocalEnrollResult(ExchangeCircleLocalHandoverOutcome.Malformed, "", Nothing)
                End If
                Dim ep As String = ReadString(root, "endpoint")
                Dim fp As String = ""
                Dim fpEl As JsonElement = Nothing
                If root.TryGetProperty("fingerprint", fpEl) Then
                    If fpEl.ValueKind <> JsonValueKind.String Then
                        Return New ExchangeCircleLocalEnrollResult(ExchangeCircleLocalHandoverOutcome.Malformed, "", Nothing)
                    End If
                    fp = If(fpEl.GetString(), "")
                End If
                Dim login As String = ReadString(root, "login")
                Dim pc As String = ReadString(root, "pairingCode")
                If Not TryValidateEnrollInfo(ep, fp, login, pc) Then
                    Return New ExchangeCircleLocalEnrollResult(ExchangeCircleLocalHandoverOutcome.Malformed, "", Nothing)
                End If
                Return New ExchangeCircleLocalEnrollResult(ExchangeCircleLocalHandoverOutcome.Ok, "", New ExchangeCircleLocalEnrollInfo(ep, fp, login, pc))
            End Using
        Catch ex As Exception When TypeOf ex Is JsonException OrElse TypeOf ex Is InvalidOperationException
            Return New ExchangeCircleLocalEnrollResult(ExchangeCircleLocalHandoverOutcome.Malformed, "", Nothing)
        End Try
    End Function

    Public Function RequestLocalJoinAsync(deviceId As String, e2eKem As String, capabilities As IEnumerable(Of String),
                                          expectedScope As String, ct As CancellationToken) As Task(Of ExchangeCircleLocalJoinResult)
        Dim req As New JsonObject()
        req("v") = ExchangeCircleLocalPipe.ProtocolVersion
        req("type") = ExchangeCircleLocalPipe.RequestCircleLocalJoin
        req("deviceId") = If(deviceId, "")
        req("e2eKem") = If(e2eKem, "")
        Dim caps As New JsonArray()
        If capabilities IsNot Nothing Then
            For Each c As String In capabilities
                caps.Add(c)
            Next
        End If
        req("capabilities") = caps
        If Not String.IsNullOrEmpty(expectedScope) Then req("scope") = expectedScope
        Return SendLocalJoinRequestAsync(req, ct)
    End Function

    ''' <summary>Requests a repair `circle-join:&lt;linkId&gt;` box (`method: "local"`, proof omitted) over v1 pipe with optional
    ''' additive `repair`, `circleId`, and `minEpoch` members ignored by older v1 servers.</summary>
    Public Function RequestLocalRepairAsync(deviceId As String, e2eKem As String, capabilities As IEnumerable(Of String),
                                            expectedScope As String, expectedCircleId As String, localEpoch As UInteger,
                                            ct As CancellationToken) As Task(Of ExchangeCircleLocalJoinResult)
        Dim req As New JsonObject()
        req("v") = ExchangeCircleLocalPipe.ProtocolVersion
        req("type") = ExchangeCircleLocalPipe.RequestCircleLocalJoin
        req("deviceId") = If(deviceId, "")
        req("e2eKem") = If(e2eKem, "")
        Dim caps As New JsonArray()
        If capabilities IsNot Nothing Then
            For Each c As String In capabilities
                caps.Add(c)
            Next
        End If
        req("capabilities") = caps
        If Not String.IsNullOrEmpty(expectedScope) Then req("scope") = expectedScope
        req("repair") = True
        If Not String.IsNullOrEmpty(expectedCircleId) Then req("circleId") = expectedCircleId
        If localEpoch > 0UI Then req("minEpoch") = CLng(localEpoch)
        Return SendLocalJoinRequestAsync(req, ct)
    End Function

    Private Async Function SendLocalJoinRequestAsync(req As JsonObject, ct As CancellationToken) As Task(Of ExchangeCircleLocalJoinResult)
        Dim raw = Await SendAsync(req.ToJsonString(), 15000, ct).ConfigureAwait(False)
        If raw.Outcome <> ExchangeCircleLocalHandoverOutcome.Ok Then
            Return New ExchangeCircleLocalJoinResult(raw.Outcome, raw.ErrorToken, Nothing)
        End If
        Try
            Using doc As JsonDocument = JsonDocument.Parse(raw.DataJson)
                Dim root As JsonElement = doc.RootElement
                If root.ValueKind <> JsonValueKind.Object Then
                    Return New ExchangeCircleLocalJoinResult(ExchangeCircleLocalHandoverOutcome.Malformed, "", Nothing)
                End If
                Dim linkId As String = ReadString(root, "linkId")
                Dim invId As String = ReadString(root, "inviterDeviceId")
                Dim invKem As String = ReadString(root, "inviterKem")
                Dim scope As String = ReadString(root, "scope")
                Dim boxEl As JsonElement = Nothing
                Dim box As ExchangeSealedBox = Nothing
                If linkId.Length = 0 OrElse invId.Length = 0 OrElse invKem.Length = 0 OrElse
                   Not root.TryGetProperty("box", boxEl) OrElse Not ExchangeSealedBox.TryRead(boxEl, box) Then
                    Return New ExchangeCircleLocalJoinResult(ExchangeCircleLocalHandoverOutcome.Malformed, "", Nothing)
                End If
                Return New ExchangeCircleLocalJoinResult(ExchangeCircleLocalHandoverOutcome.Ok, "",
                    New ExchangeCircleLocalJoinReply(linkId, invId, invKem, scope, box))
            End Using
        Catch ex As JsonException
            Return New ExchangeCircleLocalJoinResult(ExchangeCircleLocalHandoverOutcome.Malformed, "", Nothing)
        End Try
    End Function

    ''' <summary>Returns the highest directory circle epoch shown for <paramref name="circleId"/> by any active peer
    ''' other than <paramref name="ownDeviceId"/> (DEVICE-EXCHANGE 1.57 item JY).</summary>
    Public Shared Function HighestDirectoryEpochForCircle(snapshot As ExchangeDirectorySnapshot,
                                                          ownDeviceId As String,
                                                          circleId As String,
                                                          Optional removedDeviceIds As IEnumerable(Of String) = Nothing) As UInteger
        If snapshot Is Nothing OrElse snapshot.Devices Is Nothing OrElse String.IsNullOrEmpty(circleId) Then
            Return 0UI
        End If
        Dim removed As HashSet(Of String) = Nothing
        If removedDeviceIds IsNot Nothing Then
            removed = New HashSet(Of String)(removedDeviceIds, StringComparer.Ordinal)
        End If
        Dim highest As UInteger = 0UI
        For Each rec As ExchangeDeviceRecord In snapshot.Devices
            If rec Is Nothing OrElse String.IsNullOrEmpty(rec.DeviceId) Then Continue For
            If String.Equals(rec.DeviceId, ownDeviceId, StringComparison.Ordinal) Then Continue For
            If removed IsNot Nothing AndAlso removed.Contains(rec.DeviceId) Then Continue For
            If rec.Circle Is Nothing OrElse rec.Circle.Version <> ExchangeCircleConstants.FormatVersion Then Continue For
            If Not String.Equals(rec.Circle.Id, circleId, StringComparison.Ordinal) Then Continue For
            If rec.Circle.Epoch > highest Then highest = rec.Circle.Epoch
        Next
        Return highest
    End Function

    ''' <summary>Pure selection of the highest-epoch valid local join reply not behind the directory snapshot
    ''' (DEVICE-EXCHANGE 1.57 item JY). Never writes to <paramref name="trustStore"/> or any circle store.</summary>
    Public Shared Function SelectBestLocalJoinReply(replies As IEnumerable(Of ExchangeCircleLocalJoinReply),
                                                    scopeBytes As Byte(),
                                                    ownDeviceId As String,
                                                    ownKey As ExchangeDeviceKey,
                                                    trustStore As IExchangeSealedTrustStore,
                                                    snapshot As ExchangeDirectorySnapshot,
                                                    Optional expectedCircleId As String = "",
                                                    Optional minExclusiveEpoch As UInteger = 0UI,
                                                    Optional removedDeviceIds As IEnumerable(Of String) = Nothing) As ExchangeCircleLocalHandoverPickResult
        If replies Is Nothing Then
            Return New ExchangeCircleLocalHandoverPickResult(ExchangeCircleLocalHandoverPickOutcome.NoCandidates)
        End If
        If ownKey Is Nothing OrElse scopeBytes Is Nothing OrElse scopeBytes.Length = 0 OrElse String.IsNullOrEmpty(ownDeviceId) Then
            Return New ExchangeCircleLocalHandoverPickResult(ExchangeCircleLocalHandoverPickOutcome.AllInvalid, rejectedInvalidCount:=1)
        End If
        Dim expectedScopeText As String = Encoding.UTF8.GetString(scopeBytes)
        Dim removed As HashSet(Of String) = Nothing
        If removedDeviceIds IsNot Nothing Then
            removed = New HashSet(Of String)(removedDeviceIds, StringComparer.Ordinal)
        End If

        Dim seenAny As Boolean = False
        Dim behindCount As Integer = 0
        Dim invalidCount As Integer = 0
        Dim bestReply As ExchangeCircleLocalJoinReply = Nothing
        Dim bestCircleId As String = ""
        Dim bestEpoch As UInteger = 0UI

        For Each reply As ExchangeCircleLocalJoinReply In replies
            seenAny = True
            If reply Is Nothing OrElse reply.Box Is Nothing Then
                invalidCount += 1
                Continue For
            End If
            If reply.Scope.Length > 0 AndAlso Not String.Equals(reply.Scope, expectedScopeText, StringComparison.Ordinal) Then
                invalidCount += 1
                Continue For
            End If
            If Not String.Equals(reply.Box.FromDeviceId, reply.InviterDeviceId, StringComparison.Ordinal) OrElse
               Not String.Equals(reply.Box.FromKey, reply.InviterKem, StringComparison.Ordinal) OrElse
               String.Equals(reply.InviterDeviceId, ownDeviceId, StringComparison.Ordinal) Then
                invalidCount += 1
                Continue For
            End If
            Dim inviterKemRaw As Byte() = Nothing
            If Not ExchangeDeviceKey.TryParseKem(reply.InviterKem, inviterKemRaw) Then
                invalidCount += 1
                Continue For
            End If
            If removed IsNot Nothing AndAlso removed.Contains(reply.InviterDeviceId) Then
                invalidCount += 1
                Continue For
            End If
            If trustStore IsNot Nothing Then
                Dim kept As String = trustStore.TryGet(ownDeviceId, reply.InviterDeviceId)
                If kept.Length > 0 AndAlso Not String.Equals(kept, reply.InviterKem, StringComparison.Ordinal) Then
                    invalidCount += 1
                    Continue For
                End If
            End If

            Dim pinnedKem As String = reply.InviterKem
            Dim expectedInviter As String = reply.InviterDeviceId
            Using opened As ExchangeCircleJoinOpenResult = ExchangeCircleBoxes.OpenJoinBox(
                reply.Box, ownDeviceId, ownKey, reply.LinkId, expectedInviter,
                Function(fromId) If(String.Equals(fromId, expectedInviter, StringComparison.Ordinal), pinnedKem, Nothing))
                If Not opened.Succeeded OrElse
                   Not String.Equals(opened.Payload.Method, ExchangeCircleConstants.MethodLocal, StringComparison.Ordinal) OrElse
                   opened.Payload.Proof.Length <> 0 OrElse
                   String.IsNullOrEmpty(opened.Payload.CircleId) OrElse
                   opened.Payload.Epoch = 0UI Then
                    invalidCount += 1
                    Continue For
                End If

                Dim sec As Byte() = opened.Payload.CopyCircleSecret()
                Try
                    If sec Is Nothing OrElse sec.Length <> ExchangeCircleConstants.CircleSecretBytes Then
                        invalidCount += 1
                        Continue For
                    End If
                Finally
                    If sec IsNot Nothing Then CryptographicOperations.ZeroMemory(sec)
                End Try

                If Not String.IsNullOrEmpty(expectedCircleId) AndAlso
                   Not String.Equals(opened.Payload.CircleId, expectedCircleId, StringComparison.Ordinal) Then
                    invalidCount += 1
                    Continue For
                End If
                If minExclusiveEpoch > 0UI AndAlso opened.Payload.Epoch <= minExclusiveEpoch Then
                    behindCount += 1
                    Continue For
                End If
                Dim shownEpoch As UInteger = HighestDirectoryEpochForCircle(snapshot, ownDeviceId, opened.Payload.CircleId, removed)
                If shownEpoch > 0UI AndAlso opened.Payload.Epoch < shownEpoch Then
                    behindCount += 1
                    Continue For
                End If

                If bestReply Is Nothing OrElse
                   opened.Payload.Epoch > bestEpoch OrElse
                   (opened.Payload.Epoch = bestEpoch AndAlso String.CompareOrdinal(reply.InviterDeviceId, bestReply.InviterDeviceId) < 0) Then
                    bestReply = reply
                    bestCircleId = opened.Payload.CircleId
                    bestEpoch = opened.Payload.Epoch
                End If
            End Using
        Next

        If bestReply IsNot Nothing Then
            Return New ExchangeCircleLocalHandoverPickResult(
                ExchangeCircleLocalHandoverPickOutcome.Selected, bestReply, bestCircleId, bestEpoch, behindCount, invalidCount)
        End If
        If Not seenAny Then
            Return New ExchangeCircleLocalHandoverPickResult(ExchangeCircleLocalHandoverPickOutcome.NoCandidates)
        End If
        If behindCount > 0 Then
            Return New ExchangeCircleLocalHandoverPickResult(
                ExchangeCircleLocalHandoverPickOutcome.AllBehindDirectory, rejectedBehindCount:=behindCount, rejectedInvalidCount:=invalidCount)
        End If
        Return New ExchangeCircleLocalHandoverPickResult(
            ExchangeCircleLocalHandoverPickOutcome.AllInvalid, rejectedInvalidCount:=invalidCount)
    End Function

    ''' <summary>Requests enrollment info from candidate handover pipes in order, returning the first valid answer.</summary>
    Public Shared Async Function RequestEnrollInfoFromPipesAsync(pipeNames As IEnumerable(Of String),
                                                                 ct As CancellationToken,
                                                                 Optional connectTimeoutMs As Integer = 1000,
                                                                 Optional peerVerifier As ExchangeCircleLocalPeerVerifier = Nothing,
                                                                 Optional validateInfo As Func(Of ExchangeCircleLocalEnrollInfo, Boolean) = Nothing) As Task(Of ExchangeCircleLocalEnrollResult)
        Dim pipes As String() = ExchangeCircleLocalPipe.NormalizePipeNames(pipeNames, fallbackToDefaults:=False)
        If pipes.Length = 0 Then
            Return New ExchangeCircleLocalEnrollResult(ExchangeCircleLocalHandoverOutcome.NotRunning, "", Nothing)
        End If
        Dim bestOutcome As ExchangeCircleLocalHandoverOutcome = ExchangeCircleLocalHandoverOutcome.NotRunning
        Dim bestError As String = ""
        For Each pipe As String In pipes
            Dim cli As New ExchangeCircleLocalHandoverClient(pipe, connectTimeoutMs, peerVerifier)
            Dim res As ExchangeCircleLocalEnrollResult = Await cli.RequestEnrollInfoAsync(ct).ConfigureAwait(False)
            If res.Succeeded Then
                If validateInfo Is Nothing OrElse validateInfo.Invoke(res.Info) Then
                    Return res
                End If
                res.Dispose()
                RecordMoreSpecificFailure(bestOutcome, bestError, ExchangeCircleLocalHandoverOutcome.Malformed, "")
                Continue For
            End If
            Dim outcome As ExchangeCircleLocalHandoverOutcome = res.Outcome
            Dim errToken As String = res.ErrorToken
            res.Dispose()
            If outcome = ExchangeCircleLocalHandoverOutcome.Cancelled Then
                Return New ExchangeCircleLocalEnrollResult(outcome, errToken, Nothing)
            End If
            RecordMoreSpecificFailure(bestOutcome, bestError, outcome, errToken)
        Next
        Return New ExchangeCircleLocalEnrollResult(bestOutcome, bestError, Nothing)
    End Function

    ''' <summary>Queries every candidate handover pipe and returns the highest-epoch valid reply confirmed by
    ''' <paramref name="snapshot"/> (DEVICE-EXCHANGE 1.57 item JY).</summary>
    Public Shared Async Function RequestBestLocalJoinFromPipesAsync(pipeNames As IEnumerable(Of String),
                                                                    deviceId As String,
                                                                    e2eKem As String,
                                                                    capabilities As IEnumerable(Of String),
                                                                    scopeBytes As Byte(),
                                                                    ownKey As ExchangeDeviceKey,
                                                                    trustStore As IExchangeSealedTrustStore,
                                                                    snapshot As ExchangeDirectorySnapshot,
                                                                    ct As CancellationToken,
                                                                    Optional connectTimeoutMs As Integer = 1000,
                                                                    Optional peerVerifier As ExchangeCircleLocalPeerVerifier = Nothing,
                                                                    Optional expectedCircleId As String = "",
                                                                    Optional minExclusiveEpoch As UInteger = 0UI,
                                                                    Optional removedDeviceIds As IEnumerable(Of String) = Nothing,
                                                                    Optional isRepair As Boolean = False) As Task(Of ExchangeCircleLocalJoinResult)
        Dim pipes As String() = ExchangeCircleLocalPipe.NormalizePipeNames(pipeNames, fallbackToDefaults:=False)
        If pipes.Length = 0 Then
            Return New ExchangeCircleLocalJoinResult(ExchangeCircleLocalHandoverOutcome.NotRunning, "", Nothing)
        End If
        Dim scopeText As String = If(scopeBytes IsNot Nothing AndAlso scopeBytes.Length > 0, Encoding.UTF8.GetString(scopeBytes), "")
        Dim replies As New List(Of ExchangeCircleLocalJoinReply)()
        Dim bestOutcome As ExchangeCircleLocalHandoverOutcome = ExchangeCircleLocalHandoverOutcome.NotRunning
        Dim bestError As String = ""

        For Each pipe As String In pipes
            Dim cli As New ExchangeCircleLocalHandoverClient(pipe, connectTimeoutMs, peerVerifier)
            Dim res As ExchangeCircleLocalJoinResult
            If isRepair Then
                res = Await cli.RequestLocalRepairAsync(deviceId, e2eKem, capabilities, scopeText, expectedCircleId, minExclusiveEpoch, ct).ConfigureAwait(False)
            Else
                res = Await cli.RequestLocalJoinAsync(deviceId, e2eKem, capabilities, scopeText, ct).ConfigureAwait(False)
            End If
            If res.Outcome = ExchangeCircleLocalHandoverOutcome.Cancelled Then
                Return res
            End If
            If res.Succeeded Then
                replies.Add(res.Reply)
            Else
                RecordMoreSpecificFailure(bestOutcome, bestError, res.Outcome, res.ErrorToken)
            End If
        Next

        If replies.Count = 0 Then
            Return New ExchangeCircleLocalJoinResult(bestOutcome, bestError, Nothing)
        End If

        Dim pick As ExchangeCircleLocalHandoverPickResult = SelectBestLocalJoinReply(
            replies, scopeBytes, deviceId, ownKey, trustStore, snapshot, expectedCircleId, minExclusiveEpoch, removedDeviceIds)
        Select Case pick.Outcome
            Case ExchangeCircleLocalHandoverPickOutcome.Selected
                Return New ExchangeCircleLocalJoinResult(ExchangeCircleLocalHandoverOutcome.Ok, "", pick.Reply)
            Case ExchangeCircleLocalHandoverPickOutcome.AllBehindDirectory
                Return New ExchangeCircleLocalJoinResult(ExchangeCircleLocalHandoverOutcome.Refused, ExchangeCircleLocalPipe.ErrorNotAhead, Nothing)
            Case Else
                Return New ExchangeCircleLocalJoinResult(ExchangeCircleLocalHandoverOutcome.Malformed, "", Nothing)
        End Select
    End Function

    Private Shared Sub RecordMoreSpecificFailure(ByRef currentOutcome As ExchangeCircleLocalHandoverOutcome,
                                                 ByRef currentError As String,
                                                 candidateOutcome As ExchangeCircleLocalHandoverOutcome,
                                                 candidateError As String)
        Dim candPrio As Integer = FailurePriority(candidateOutcome)
        Dim currPrio As Integer = FailurePriority(currentOutcome)
        Dim candIsRemoved As Boolean = candidateOutcome = ExchangeCircleLocalHandoverOutcome.Refused AndAlso
                                       String.Equals(candidateError, ExchangeCircleLocalPipe.ErrorRemoved, StringComparison.OrdinalIgnoreCase)
        Dim currIsRemoved As Boolean = currentOutcome = ExchangeCircleLocalHandoverOutcome.Refused AndAlso
                                       String.Equals(currentError, ExchangeCircleLocalPipe.ErrorRemoved, StringComparison.OrdinalIgnoreCase)
        If candPrio > currPrio OrElse (candPrio = currPrio AndAlso candIsRemoved AndAlso Not currIsRemoved) Then
            currentOutcome = candidateOutcome
            currentError = If(candidateError, "")
        End If
    End Sub

    Private Shared Function FailurePriority(outcome As ExchangeCircleLocalHandoverOutcome) As Integer
        Select Case outcome
            Case ExchangeCircleLocalHandoverOutcome.Refused : Return 5
            Case ExchangeCircleLocalHandoverOutcome.UntrustedPeer : Return 4
            Case ExchangeCircleLocalHandoverOutcome.Malformed : Return 3
            Case ExchangeCircleLocalHandoverOutcome.TimedOut : Return 2
            Case ExchangeCircleLocalHandoverOutcome.NotRunning : Return 1
            Case Else : Return 0
        End Select
    End Function

    ''' <summary>Verifies a repair `circle-join:&lt;linkId&gt;` box (`method: "local"`, proof omitted) and atomically replaces
    ''' stale local circle state only when `circleId` matches and `epoch` is strictly greater than local.</summary>
    Public Shared Function VerifyAndCommitLocalRepair(reply As ExchangeCircleLocalJoinReply,
                                                      scopeBytes As Byte(),
                                                      ownDeviceId As String,
                                                      ownKey As ExchangeDeviceKey,
                                                      trustStore As IExchangeSealedTrustStore,
                                                      circleStore As IExchangeCircleStore) As ExchangeCircleLocalRepairCommitResult
        Return VerifyAndCommitLocalRepair(reply, scopeBytes, ownDeviceId, ownKey, trustStore, circleStore, Nothing)
    End Function

    ''' <summary>Verifies a repair `circle-join:&lt;linkId&gt;` box and refuses any reply behind the directory snapshot
    ''' before pinning the inviter key or saving local circle state (DEVICE-EXCHANGE 1.57 item JY).</summary>
    Public Shared Function VerifyAndCommitLocalRepair(reply As ExchangeCircleLocalJoinReply,
                                                      scopeBytes As Byte(),
                                                      ownDeviceId As String,
                                                      ownKey As ExchangeDeviceKey,
                                                      trustStore As IExchangeSealedTrustStore,
                                                      circleStore As IExchangeCircleStore,
                                                      snapshot As ExchangeDirectorySnapshot) As ExchangeCircleLocalRepairCommitResult
        If reply Is Nothing OrElse reply.Box Is Nothing OrElse ownKey Is Nothing OrElse circleStore Is Nothing OrElse
           scopeBytes Is Nothing OrElse scopeBytes.Length = 0 OrElse String.IsNullOrEmpty(ownDeviceId) Then
            Return New ExchangeCircleLocalRepairCommitResult(ExchangeCircleLocalRepairCommitOutcome.BadBox)
        End If
        Dim expectedScopeText As String = Encoding.UTF8.GetString(scopeBytes)
        If reply.Scope.Length > 0 AndAlso Not String.Equals(reply.Scope, expectedScopeText, StringComparison.Ordinal) Then
            Return New ExchangeCircleLocalRepairCommitResult(ExchangeCircleLocalRepairCommitOutcome.ScopeMismatch)
        End If
        If Not String.Equals(reply.Box.FromDeviceId, reply.InviterDeviceId, StringComparison.Ordinal) OrElse
           Not String.Equals(reply.Box.FromKey, reply.InviterKem, StringComparison.Ordinal) OrElse
           String.Equals(reply.InviterDeviceId, ownDeviceId, StringComparison.Ordinal) Then
            Return New ExchangeCircleLocalRepairCommitResult(ExchangeCircleLocalRepairCommitOutcome.UntrustedInviter)
        End If
        Dim inviterKemRaw As Byte() = Nothing
        If Not ExchangeDeviceKey.TryParseKem(reply.InviterKem, inviterKemRaw) Then
            Return New ExchangeCircleLocalRepairCommitResult(ExchangeCircleLocalRepairCommitOutcome.UntrustedInviter)
        End If
        Dim pinnedKem As String = reply.InviterKem
        Dim expectedInviter As String = reply.InviterDeviceId

        If trustStore IsNot Nothing Then
            Dim existingKept As String = trustStore.TryGet(ownDeviceId, expectedInviter)
            If existingKept.Length > 0 AndAlso Not String.Equals(existingKept, pinnedKem, StringComparison.Ordinal) Then
                Return New ExchangeCircleLocalRepairCommitResult(ExchangeCircleLocalRepairCommitOutcome.UntrustedInviter)
            End If
        End If

        Dim circleSecret As Byte() = Nothing
        Try
            Using opened As ExchangeCircleJoinOpenResult = ExchangeCircleBoxes.OpenJoinBox(
                reply.Box, ownDeviceId, ownKey, reply.LinkId, expectedInviter,
                Function(fromId) If(String.Equals(fromId, expectedInviter, StringComparison.Ordinal), pinnedKem, Nothing))
                If Not opened.Succeeded Then
                    Dim failOut As ExchangeCircleLocalRepairCommitOutcome = If(opened.Outcome = ExchangeCircleBoxOpenOutcome.UntrustedFromKey,
                                                                               ExchangeCircleLocalRepairCommitOutcome.UntrustedInviter,
                                                                               ExchangeCircleLocalRepairCommitOutcome.BadBox)
                    Return New ExchangeCircleLocalRepairCommitResult(failOut)
                End If
                If Not String.Equals(opened.Payload.Method, ExchangeCircleConstants.MethodLocal, StringComparison.Ordinal) OrElse
                   opened.Payload.Proof.Length <> 0 Then
                    Return New ExchangeCircleLocalRepairCommitResult(ExchangeCircleLocalRepairCommitOutcome.BadBox)
                End If

                circleSecret = opened.Payload.CopyCircleSecret()
                If circleSecret Is Nothing OrElse circleSecret.Length <> ExchangeCircleConstants.CircleSecretBytes Then
                    Return New ExchangeCircleLocalRepairCommitResult(ExchangeCircleLocalRepairCommitOutcome.BadBox)
                End If

                Dim committedState As ExchangeCircleState = Nothing
                SyncLock ExchangeCircleStoreLock.GateFor(circleStore)
                    Dim latest As ExchangeCircleState = Nothing
                    If Not circleStore.TryLoad(latest) OrElse latest Is Nothing Then
                        Return New ExchangeCircleLocalRepairCommitResult(ExchangeCircleLocalRepairCommitOutcome.NoCircleState)
                    End If
                    Using latest
                        If Not String.Equals(latest.CircleId, opened.Payload.CircleId, StringComparison.Ordinal) Then
                            Return New ExchangeCircleLocalRepairCommitResult(ExchangeCircleLocalRepairCommitOutcome.CircleIdMismatch)
                        End If
                        If opened.Payload.Epoch <= latest.Epoch Then
                            Return New ExchangeCircleLocalRepairCommitResult(ExchangeCircleLocalRepairCommitOutcome.NotAhead)
                        End If
                        If latest.RemovedDeviceIds.Contains(expectedInviter, StringComparer.Ordinal) Then
                            Return New ExchangeCircleLocalRepairCommitResult(ExchangeCircleLocalRepairCommitOutcome.UntrustedInviter)
                        End If
                        If snapshot IsNot Nothing Then
                            Dim shownEpoch As UInteger = HighestDirectoryEpochForCircle(snapshot, ownDeviceId, opened.Payload.CircleId, latest.RemovedDeviceIds)
                            If shownEpoch > 0UI AndAlso opened.Payload.Epoch < shownEpoch Then
                                Return New ExchangeCircleLocalRepairCommitResult(ExchangeCircleLocalRepairCommitOutcome.NotAhead)
                            End If
                        End If
                        If trustStore IsNot Nothing AndAlso Not trustStore.Keep(ownDeviceId, expectedInviter, pinnedKem) Then
                            Return New ExchangeCircleLocalRepairCommitResult(ExchangeCircleLocalRepairCommitOutcome.UntrustedInviter)
                        End If
                        ' Seed TrustedMemberIds with only the verified repairing sibling so peers removed during missed epochs are never resurrected.
                        If Not ExchangeCircleState.TryCreate(latest.CircleId, circleSecret, opened.Payload.Epoch, "",
                                                             latest.RemovedDeviceIds, committedState, New String() {expectedInviter}) Then
                            Return New ExchangeCircleLocalRepairCommitResult(ExchangeCircleLocalRepairCommitOutcome.BadBox)
                        End If
                        If Not circleStore.Save(committedState) Then
                            committedState.Dispose()
                            Return New ExchangeCircleLocalRepairCommitResult(ExchangeCircleLocalRepairCommitOutcome.StoreFailed)
                        End If
                    End Using
                End SyncLock

                Dim record As ExchangeCircleRecord = ExchangeCircleCrypto.BuildCircleRecord(committedState, scopeBytes, ownDeviceId, ownKey.Kem)
                Return New ExchangeCircleLocalRepairCommitResult(ExchangeCircleLocalRepairCommitOutcome.Repaired, committedState, record)
            End Using
        Finally
            If circleSecret IsNot Nothing Then CryptographicOperations.ZeroMemory(circleSecret)
        End Try
    End Function

    ''' <summary>Verifies the local `circle-join:&lt;linkId&gt;` box (`method: "local"`, proof omitted), pins the inviter's key,
    ''' commits the circle state, and builds this device's `circle` record.</summary>
    Public Shared Function VerifyAndCommitLocalJoin(reply As ExchangeCircleLocalJoinReply,
                                                    scopeBytes As Byte(),
                                                    ownDeviceId As String,
                                                    ownKey As ExchangeDeviceKey,
                                                    trustStore As IExchangeSealedTrustStore,
                                                    circleStore As IExchangeCircleStore) As ExchangeCircleJoinCompleteResult
        Return VerifyAndCommitLocalJoin(reply, scopeBytes, ownDeviceId, ownKey, trustStore, circleStore, Nothing)
    End Function

    ''' <summary>Verifies the local `circle-join:&lt;linkId&gt;` box and refuses any reply behind the directory snapshot
    ''' before pinning the inviter key or saving local circle state (DEVICE-EXCHANGE 1.57 item JY).</summary>
    Public Shared Function VerifyAndCommitLocalJoin(reply As ExchangeCircleLocalJoinReply,
                                                    scopeBytes As Byte(),
                                                    ownDeviceId As String,
                                                    ownKey As ExchangeDeviceKey,
                                                    trustStore As IExchangeSealedTrustStore,
                                                    circleStore As IExchangeCircleStore,
                                                    snapshot As ExchangeDirectorySnapshot) As ExchangeCircleJoinCompleteResult
        If reply Is Nothing OrElse reply.Box Is Nothing OrElse ownKey Is Nothing OrElse circleStore Is Nothing OrElse scopeBytes Is Nothing OrElse scopeBytes.Length = 0 OrElse String.IsNullOrEmpty(ownDeviceId) Then
            Return New ExchangeCircleJoinCompleteResult(ExchangeCircleJoinCompleteOutcome.BadBox)
        End If
        Dim expectedScopeText As String = Encoding.UTF8.GetString(scopeBytes)
        If reply.Scope.Length > 0 AndAlso Not String.Equals(reply.Scope, expectedScopeText, StringComparison.Ordinal) Then
            Return New ExchangeCircleJoinCompleteResult(ExchangeCircleJoinCompleteOutcome.BadBox)
        End If
        If Not String.Equals(reply.Box.FromDeviceId, reply.InviterDeviceId, StringComparison.Ordinal) OrElse
           Not String.Equals(reply.Box.FromKey, reply.InviterKem, StringComparison.Ordinal) OrElse
           String.Equals(reply.InviterDeviceId, ownDeviceId, StringComparison.Ordinal) Then
            Return New ExchangeCircleJoinCompleteResult(ExchangeCircleJoinCompleteOutcome.UntrustedInviter)
        End If
        Dim inviterKemRaw As Byte() = Nothing
        If Not ExchangeDeviceKey.TryParseKem(reply.InviterKem, inviterKemRaw) Then
            Return New ExchangeCircleJoinCompleteResult(ExchangeCircleJoinCompleteOutcome.UntrustedInviter)
        End If
        Dim pinnedKem As String = reply.InviterKem
        Dim expectedInviter As String = reply.InviterDeviceId

        Dim circleSecret As Byte() = Nothing
        Try
            Using opened As ExchangeCircleJoinOpenResult = ExchangeCircleBoxes.OpenJoinBox(
                reply.Box, ownDeviceId, ownKey, reply.LinkId, expectedInviter,
                Function(fromId) If(String.Equals(fromId, expectedInviter, StringComparison.Ordinal), pinnedKem, Nothing))
                If Not opened.Succeeded Then
                    Dim out As ExchangeCircleJoinCompleteOutcome = If(opened.Outcome = ExchangeCircleBoxOpenOutcome.UntrustedFromKey,
                                                                      ExchangeCircleJoinCompleteOutcome.UntrustedInviter,
                                                                      ExchangeCircleJoinCompleteOutcome.BadBox)
                    Return New ExchangeCircleJoinCompleteResult(out)
                End If
                If Not String.Equals(opened.Payload.Method, ExchangeCircleConstants.MethodLocal, StringComparison.Ordinal) OrElse
                   opened.Payload.Proof.Length <> 0 Then
                    Return New ExchangeCircleJoinCompleteResult(ExchangeCircleJoinCompleteOutcome.BadBox)
                End If
                If snapshot IsNot Nothing Then
                    Dim shownEpoch As UInteger = HighestDirectoryEpochForCircle(snapshot, ownDeviceId, opened.Payload.CircleId)
                    If shownEpoch > 0UI AndAlso opened.Payload.Epoch < shownEpoch Then
                        Return New ExchangeCircleJoinCompleteResult(ExchangeCircleJoinCompleteOutcome.BehindDirectory)
                    End If
                End If
                If trustStore IsNot Nothing Then
                    If Not trustStore.Keep(ownDeviceId, expectedInviter, pinnedKem) Then
                        Return New ExchangeCircleJoinCompleteResult(ExchangeCircleJoinCompleteOutcome.UntrustedInviter)
                    End If
                End If
                circleSecret = opened.Payload.CopyCircleSecret()
                Dim newState As ExchangeCircleState = Nothing
                If Not ExchangeCircleState.TryCreate(opened.Payload.CircleId, circleSecret, opened.Payload.Epoch, "", Nothing, newState) Then
                    Return New ExchangeCircleJoinCompleteResult(ExchangeCircleJoinCompleteOutcome.BadBox)
                End If
                If Not circleStore.Save(newState) Then
                    newState.Dispose()
                    Return New ExchangeCircleJoinCompleteResult(ExchangeCircleJoinCompleteOutcome.StoreFailed)
                End If
                Dim record As ExchangeCircleRecord = ExchangeCircleCrypto.BuildCircleRecord(newState, scopeBytes, ownDeviceId, ownKey.Kem)
                Return New ExchangeCircleJoinCompleteResult(ExchangeCircleJoinCompleteOutcome.Joined, newState, record)
            End Using
        Finally
            If circleSecret IsNot Nothing Then CryptographicOperations.ZeroMemory(circleSecret)
        End Try
    End Function

    ''' <summary>Commits the local join box, publishes `circle-record-put`, and refreshes sealed recipients.</summary>
    Public Shared Async Function CompleteLocalJoinOnSessionAsync(session As ExchangeControlSession,
                                                                 reply As ExchangeCircleLocalJoinReply,
                                                                 scopeBytes As Byte(),
                                                                 ownDeviceId As String,
                                                                 ownKey As ExchangeDeviceKey,
                                                                 trustStore As IExchangeSealedTrustStore,
                                                                 circleStore As IExchangeCircleStore,
                                                                 ct As CancellationToken) As Task(Of ExchangeCircleJoinCompleteResult)
        Dim snapshot As ExchangeDirectorySnapshot = If(session IsNot Nothing AndAlso session.Model.HasSnapshot, session.Model.Snapshot(), Nothing)
        Dim committed As ExchangeCircleJoinCompleteResult = VerifyAndCommitLocalJoin(reply, scopeBytes, ownDeviceId, ownKey, trustStore, circleStore, snapshot)
        If Not committed.Succeeded Then Return committed
        Dim put As ExchangeCircleControlResult = Await session.PutCircleRecordAsync(committed.Record, ct, Encoding.UTF8.GetString(scopeBytes)).ConfigureAwait(False)
        If Not put.Succeeded Then
            Return New ExchangeCircleJoinCompleteResult(ExchangeCircleJoinCompleteOutcome.PublishFailed, committed.State, committed.Record)
        End If
        session.RefreshCircleRecipients()
        Return committed
    End Function

    ''' <summary>Undo action after a local handover (PERSONAL-ACCESS-CIRCLE section 8.3): rotates circleSecret to E+1
    ''' for remaining verified members (excluding self), deletes local circle state, and revokes self on the server.</summary>
    Public Shared Async Function UndoLocalJoinAsync(session As ExchangeControlSession,
                                                    circleStore As IExchangeCircleStore,
                                                    trustStore As IExchangeSealedTrustStore,
                                                    ownDeviceId As String,
                                                    ownKey As ExchangeDeviceKey,
                                                    scopeBytes As Byte(),
                                                    nowUtc As DateTimeOffset,
                                                    ct As CancellationToken) As Task(Of ExchangeCircleLocalUndoResult)
        If session Is Nothing OrElse circleStore Is Nothing OrElse ownKey Is Nothing OrElse String.IsNullOrEmpty(ownDeviceId) Then
            Return New ExchangeCircleLocalUndoResult(ExchangeCircleLocalUndoOutcome.NoCircleState)
        End If
        Dim current As ExchangeCircleState = Nothing
        If Not circleStore.TryLoad(current) OrElse current Is Nothing Then
            Return New ExchangeCircleLocalUndoResult(ExchangeCircleLocalUndoOutcome.NoCircleState)
        End If
        Using current
            Dim snap As ExchangeDirectorySnapshot = If(session.Model.HasSnapshot, session.Model.Snapshot(), Nothing)
            If snap IsNot Nothing AndAlso ExchangeCircleLocalRepair.CheckFallenOut(current, scopeBytes, snap, ownDeviceId, trustStore).IsFallenOut Then
                circleStore.TryDelete()
                Dim revokedBehind As Boolean = Await session.RevokeAsync(ownDeviceId, ct).ConfigureAwait(False)
                If Not revokedBehind Then
                    Return New ExchangeCircleLocalUndoResult(ExchangeCircleLocalUndoOutcome.RevokeFailed, current.Epoch, rotated:=False)
                End If
                session.RefreshCircleRecipients()
                Return New ExchangeCircleLocalUndoResult(ExchangeCircleLocalUndoOutcome.Undone, current.Epoch, rotated:=False)
            End If
            If current.Epoch >= ExchangeCircleConstants.MaxEpoch Then
                Return New ExchangeCircleLocalUndoResult(ExchangeCircleLocalUndoOutcome.EpochOverflow, current.Epoch)
            End If
            Dim nextEpoch As UInteger = current.Epoch + 1UI
            Dim remaining As IReadOnlyList(Of ExchangeSealedRecipient) = ExchangeCircleRotation.ComputeRemainingVerifiedMembers(
                current, scopeBytes, session.Model.Snapshot(), ownDeviceId, New String() {ownDeviceId}, trustStore)
            Dim newSecret(ExchangeCircleConstants.CircleSecretBytes - 1) As Byte
            Try
                ExchangeCompat.FillRandom(newSecret)
                If remaining.Count > 0 Then
                    Dim issuedAt As String = nowUtc.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture)
                    Using payload As New ExchangeCircleSecretPayload(
                        ExchangeCircleConstants.FormatVersion, current.CircleId, nextEpoch, current.Epoch,
                        newSecret, New String() {ownDeviceId}, issuedAt)
                        Dim sealed As ExchangeCircleBoxSealResult = ExchangeCircleBoxes.SealSecretBox(
                            payload, ownDeviceId, ownKey, remaining)
                        If Not sealed.Succeeded Then
                            Return New ExchangeCircleLocalUndoResult(ExchangeCircleLocalUndoOutcome.SealFailed, current.Epoch)
                        End If
                        Dim boxId As String = ExchangeIds.NewId()
                        Dim toIds As List(Of String) = remaining.Select(Function(r) r.DeviceId).ToList()
                        Dim putRes As ExchangeCircleControlResult = Await session.PutCircleSecretBoxAsync(
                            boxId, nextEpoch, toIds, sealed.Box.ToJson(), ct).ConfigureAwait(False)
                        If Not putRes.Succeeded Then
                            Return New ExchangeCircleLocalUndoResult(ExchangeCircleLocalUndoOutcome.BoxPutFailed, current.Epoch, putRes.Refusal)
                        End If
                    End Using
                End If
            Finally
                CryptographicOperations.ZeroMemory(newSecret)
            End Try
            circleStore.TryDelete()
            Dim revoked As Boolean = Await session.RevokeAsync(ownDeviceId, ct).ConfigureAwait(False)
            If Not revoked Then
                Return New ExchangeCircleLocalUndoResult(ExchangeCircleLocalUndoOutcome.RevokeFailed, nextEpoch)
            End If
            session.RefreshCircleRecipients()
            Return New ExchangeCircleLocalUndoResult(ExchangeCircleLocalUndoOutcome.Undone, nextEpoch)
        End Using
    End Function

    Private Async Function SendAsync(requestJson As String, timeoutMs As Integer,
                                     ct As CancellationToken) As Task(Of (Outcome As ExchangeCircleLocalHandoverOutcome, ErrorToken As String, DataJson As String))
        Using deadline As New CancellationTokenSource(Math.Max(250, timeoutMs))
            Using linked As CancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(ct, deadline.Token)
                Try
                    Using pipe As New NamedPipeClientStream(".", _pipeName, PipeDirection.InOut, PipeOptions.Asynchronous)
                        Try
                            Await pipe.ConnectAsync(_connectTimeoutMs, linked.Token).ConfigureAwait(False)
                        Catch ex As TimeoutException
                            Return (ExchangeCircleLocalHandoverOutcome.NotRunning, "", "")
                        End Try
                        If Not _peerVerifier.Invoke(pipe) Then
                            Return (ExchangeCircleLocalHandoverOutcome.UntrustedPeer, ExchangeCircleLocalPipe.ErrorUntrustedPeer, "")
                        End If
                        Await ExchangeCircleLocalPipe.WriteLineAsync(pipe, requestJson, linked.Token).ConfigureAwait(False)
                        Dim line As String = Await ExchangeCircleLocalPipe.ReadLineAsync(pipe, ExchangeCircleLocalPipe.MaxReplyBytes, linked.Token).ConfigureAwait(False)
                        If line Is Nothing Then Return (ExchangeCircleLocalHandoverOutcome.Malformed, "", "")
                        Return ParseReply(line)
                    End Using
                Catch ex As OperationCanceledException
                    Return (If(ct.IsCancellationRequested, ExchangeCircleLocalHandoverOutcome.Cancelled, ExchangeCircleLocalHandoverOutcome.TimedOut), "", "")
                Catch ex As InvalidDataException
                    Return (ExchangeCircleLocalHandoverOutcome.Malformed, "", "")
                Catch ex As IOException
                    Return (ExchangeCircleLocalHandoverOutcome.NotRunning, "", "")
                End Try
            End Using
        End Using
    End Function

    Private Shared Function ParseReply(line As String) As (Outcome As ExchangeCircleLocalHandoverOutcome, ErrorToken As String, DataJson As String)
        Try
            Using doc As JsonDocument = JsonDocument.Parse(line)
                Dim root As JsonElement = doc.RootElement
                If root.ValueKind <> JsonValueKind.Object Then Return (ExchangeCircleLocalHandoverOutcome.Malformed, "", "")
                Dim okEl As JsonElement = Nothing
                Dim ok As Boolean = root.TryGetProperty("ok", okEl) AndAlso okEl.ValueKind = JsonValueKind.True
                Dim err As String = ReadString(root, "error")
                Dim dataEl As JsonElement = Nothing
                Dim data As String = If(root.TryGetProperty("data", dataEl), dataEl.GetRawText(), "")
                Return (If(ok, ExchangeCircleLocalHandoverOutcome.Ok, ExchangeCircleLocalHandoverOutcome.Refused), err, data)
            End Using
        Catch ex As JsonException
            Return (ExchangeCircleLocalHandoverOutcome.Malformed, "", "")
        End Try
    End Function

    Private Shared Function ReadString(root As JsonElement, name As String) As String
        Dim el As JsonElement = Nothing
        If root.TryGetProperty(name, el) AndAlso el.ValueKind = JsonValueKind.String Then
            Return If(el.GetString(), "")
        End If
        Return ""
    End Function

    Public Overrides Function ToString() As String
        Return "ExchangeCircleLocalHandoverClient"
    End Function

End Class

Friend Enum ExchangeCircleLocalRepairCommitOutcome
    Repaired = 0
    NoCircleState = 1
    CircleIdMismatch = 2
    ScopeMismatch = 3
    NotAhead = 4
    UntrustedInviter = 5
    BadBox = 6
    StoreFailed = 7
End Enum

Friend NotInheritable Class ExchangeCircleLocalRepairCommitResult
    Implements IDisposable

    Public ReadOnly Outcome As ExchangeCircleLocalRepairCommitOutcome
    Public ReadOnly State As ExchangeCircleState
    Public ReadOnly Record As ExchangeCircleRecord

    Public Sub New(outcome As ExchangeCircleLocalRepairCommitOutcome,
                   Optional state As ExchangeCircleState = Nothing,
                   Optional record As ExchangeCircleRecord = Nothing)
        Me.Outcome = outcome
        Me.State = state
        Me.Record = record
    End Sub

    Public ReadOnly Property Succeeded As Boolean
        Get
            Return Outcome = ExchangeCircleLocalRepairCommitOutcome.Repaired AndAlso State IsNot Nothing AndAlso Record IsNot Nothing
        End Get
    End Property

    Public Sub Dispose() Implements IDisposable.Dispose
        State?.Dispose()
    End Sub

    Public Overrides Function ToString() As String
        Return "ExchangeCircleLocalRepairCommitResult " & Outcome.ToString()
    End Function

End Class

Friend NotInheritable Class ExchangeCircleFallenOutCheck

    Public ReadOnly IsFallenOut As Boolean
    Public ReadOnly LocalEpoch As UInteger
    Public ReadOnly HighestPeerEpoch As UInteger
    Public ReadOnly VerifiedPeersAtLocalEpoch As Integer
    Public ReadOnly ShowRelinkNote As Boolean
    Public ReadOnly MayGiveSecret As Boolean

    Public Sub New(isFallenOut As Boolean, localEpoch As UInteger, highestPeerEpoch As UInteger,
                   Optional verifiedPeersAtLocalEpoch As Integer = 0,
                   Optional showRelinkNote As Boolean? = Nothing,
                   Optional mayGiveSecret As Boolean? = Nothing)
        Me.IsFallenOut = isFallenOut
        Me.LocalEpoch = localEpoch
        Me.HighestPeerEpoch = highestPeerEpoch
        Me.VerifiedPeersAtLocalEpoch = Math.Max(0, verifiedPeersAtLocalEpoch)
        Me.ShowRelinkNote = If(showRelinkNote.HasValue, showRelinkNote.Value, isFallenOut)
        Me.MayGiveSecret = If(mayGiveSecret.HasValue, mayGiveSecret.Value, Not isFallenOut)
    End Sub

    Public Overrides Function ToString() As String
        Return "ExchangeCircleFallenOutCheck " & IsFallenOut.ToString()
    End Function

End Class

Friend Enum ExchangeCircleLocalRepairPaceDecision
    Allowed = 0
    Throttled = 1
    InFlight = 2
End Enum

''' <summary>Thread-safe exponential backoff pacer preventing infinite retry loops when no sibling pipe is listening or ahead.</summary>
Friend NotInheritable Class ExchangeCircleLocalRepairPacer

    Public Const DefaultInitialBackoffMs As Long = 5000L
    Public Const DefaultMaxBackoffMs As Long = 300000L

    Private ReadOnly _gate As New Object()
    Private ReadOnly _clock As Func(Of Long)
    Private ReadOnly _initialBackoffMs As Long
    Private ReadOnly _maxBackoffMs As Long
    Private _inFlight As Boolean
    Private _circleId As String = ""
    Private _localEpoch As UInteger
    Private _consecutiveFailures As Integer
    Private _nextAllowedMonoMs As Long
    Private _stoppedForRemovedCircleId As String = ""

    Public Sub New(Optional clock As Func(Of Long) = Nothing,
                   Optional initialBackoffMs As Long = DefaultInitialBackoffMs,
                   Optional maxBackoffMs As Long = DefaultMaxBackoffMs)
        _clock = If(clock, Function() ExchangeCompat.TickCount64)
        _initialBackoffMs = Math.Max(1L, initialBackoffMs)
        _maxBackoffMs = Math.Max(_initialBackoffMs, maxBackoffMs)
    End Sub

    Public ReadOnly Property StoppedForRemoved As Boolean
        Get
            SyncLock _gate
                Return _stoppedForRemovedCircleId.Length > 0
            End SyncLock
        End Get
    End Property

    Public Function IsStoppedForRemoved(circleId As String) As Boolean
        Dim cid As String = If(circleId, "")
        SyncLock _gate
            If _stoppedForRemovedCircleId.Length = 0 Then Return False
            If cid.Length = 0 Then Return True
            Return String.Equals(_stoppedForRemovedCircleId, cid, StringComparison.Ordinal)
        End SyncLock
    End Function

    Public Sub RecordRemoved(circleId As String)
        SyncLock _gate
            _inFlight = False
            _stoppedForRemovedCircleId = If(circleId, "")
            _circleId = _stoppedForRemovedCircleId
            _nextAllowedMonoMs = Long.MaxValue
        End SyncLock
    End Sub

    Public Function CanAttemptNow(circleId As String, localEpoch As UInteger) As Boolean
        Dim cid As String = If(circleId, "")
        Dim nowMs As Long = _clock.Invoke()
        SyncLock _gate
            If _inFlight Then Return False
            If _stoppedForRemovedCircleId.Length > 0 AndAlso String.Equals(_stoppedForRemovedCircleId, cid, StringComparison.Ordinal) Then Return False
            If Not String.Equals(_circleId, cid, StringComparison.Ordinal) OrElse _localEpoch <> localEpoch Then Return True
            Return _consecutiveFailures = 0 OrElse nowMs >= _nextAllowedMonoMs
        End SyncLock
    End Function

    Public Function TryBeginAttempt(circleId As String, localEpoch As UInteger) As ExchangeCircleLocalRepairPaceDecision
        Dim cid As String = If(circleId, "")
        Dim nowMs As Long = _clock.Invoke()
        SyncLock _gate
            If _inFlight Then Return ExchangeCircleLocalRepairPaceDecision.InFlight
            If _stoppedForRemovedCircleId.Length > 0 AndAlso String.Equals(_stoppedForRemovedCircleId, cid, StringComparison.Ordinal) Then
                Return ExchangeCircleLocalRepairPaceDecision.Throttled
            End If
            If Not String.Equals(_circleId, cid, StringComparison.Ordinal) OrElse _localEpoch <> localEpoch Then
                _circleId = cid
                _localEpoch = localEpoch
                _consecutiveFailures = 0
                _nextAllowedMonoMs = 0L
                _stoppedForRemovedCircleId = ""
            End If
            If _consecutiveFailures > 0 AndAlso nowMs < _nextAllowedMonoMs Then
                Return ExchangeCircleLocalRepairPaceDecision.Throttled
            End If
            _inFlight = True
            Return ExchangeCircleLocalRepairPaceDecision.Allowed
        End SyncLock
    End Function

    Public Sub RecordFailure(circleId As String, localEpoch As UInteger)
        Dim cid As String = If(circleId, "")
        Dim nowMs As Long = _clock.Invoke()
        SyncLock _gate
            _inFlight = False
            If Not String.Equals(_circleId, cid, StringComparison.Ordinal) OrElse _localEpoch <> localEpoch Then
                _circleId = cid
                _localEpoch = localEpoch
                _consecutiveFailures = 1
                _nextAllowedMonoMs = nowMs + _initialBackoffMs
                Return
            End If
            _consecutiveFailures = Math.Min(_consecutiveFailures + 1, 30)
            Dim shift As Integer = Math.Min(_consecutiveFailures - 1, 20)
            Dim delayMs As Long
            If shift >= 20 Then
                delayMs = _maxBackoffMs
            Else
                Dim factor As Long = 1L << shift
                delayMs = If(_initialBackoffMs > _maxBackoffMs \ factor, _maxBackoffMs, _initialBackoffMs * factor)
            End If
            _nextAllowedMonoMs = nowMs + Math.Min(_maxBackoffMs, delayMs)
        End SyncLock
    End Sub

    Public Sub CancelAttempt()
        SyncLock _gate
            _inFlight = False
        End SyncLock
    End Sub

    Public Sub RecordSuccess()
        SyncLock _gate
            _inFlight = False
            _circleId = ""
            _localEpoch = 0UI
            _consecutiveFailures = 0
            _nextAllowedMonoMs = 0L
            _stoppedForRemovedCircleId = ""
        End SyncLock
    End Sub

    Public Sub Reset()
        RecordSuccess()
    End Sub

    Public Overrides Function ToString() As String
        Return "ExchangeCircleLocalRepairPacer"
    End Function

End Class

Friend Enum ExchangeCircleLocalRepairOutcome
    NotFallenOut = 0
    Throttled = 1
    InFlight = 2
    AdvancedByRotationBox = 3
    Repaired = 4
    NoSiblingRunning = 5
    SiblingNotAhead = 6
    Refused = 7
    UntrustedPeer = 8
    BoxCheckFailed = 9
    CommitFailed = 10
    PublishFailed = 11
    Cancelled = 12
End Enum

Friend NotInheritable Class ExchangeCircleLocalRepairResult

    Public ReadOnly Outcome As ExchangeCircleLocalRepairOutcome
    Public ReadOnly NewEpoch As UInteger
    Public ReadOnly InviterDeviceId As String
    Public ReadOnly ErrorToken As String

    Public Sub New(outcome As ExchangeCircleLocalRepairOutcome,
                   Optional newEpoch As UInteger = 0UI,
                   Optional inviterDeviceId As String = "",
                   Optional errorToken As String = "")
        Me.Outcome = outcome
        Me.NewEpoch = newEpoch
        Me.InviterDeviceId = If(inviterDeviceId, "")
        Me.ErrorToken = If(errorToken, "")
    End Sub

    Public ReadOnly Property Succeeded As Boolean
        Get
            Return Outcome = ExchangeCircleLocalRepairOutcome.Repaired OrElse
                   Outcome = ExchangeCircleLocalRepairOutcome.AdvancedByRotationBox
        End Get
    End Property

    Public Overrides Function ToString() As String
        Return "ExchangeCircleLocalRepairResult " & Outcome.ToString()
    End Function

End Class

''' <summary>Pure fallen-out detector and silent same-PC repair coordinator over <see cref="ExchangeCircleLocalPipe"/>.</summary>
Friend NotInheritable Class ExchangeCircleLocalRepair

    Private Sub New()
    End Sub

    ''' <summary>Detects when local circle state is strictly behind any active peer (DEVICE-EXCHANGE 1.57 item JW)
    ''' and computes narrowed item JR condition (3) for ShowRelinkNote and MayGiveSecret.</summary>
    Public Shared Function CheckFallenOut(localState As ExchangeCircleState,
                                          scopeBytes As Byte(),
                                          snapshot As ExchangeDirectorySnapshot,
                                          ownDeviceId As String,
                                          trustStore As IExchangeSealedTrustStore) As ExchangeCircleFallenOutCheck
        If localState Is Nothing Then Return New ExchangeCircleFallenOutCheck(False, 0UI, 0UI, 0, False, True)
        If snapshot Is Nothing OrElse snapshot.Devices Is Nothing OrElse scopeBytes Is Nothing OrElse scopeBytes.Length = 0 Then
            Return New ExchangeCircleFallenOutCheck(False, localState.Epoch, 0UI, 0, False, True)
        End If

        Dim removed As New HashSet(Of String)(localState.RemovedDeviceIds, StringComparer.Ordinal)
        Dim verifiedAtLocal As Integer = 0
        Dim highestAnyAhead As UInteger = 0UI
        Dim hasNonLowerCircleV1Peer As Boolean = False

        For Each rec As ExchangeDeviceRecord In snapshot.Devices
            If rec Is Nothing OrElse String.IsNullOrEmpty(rec.DeviceId) Then Continue For
            If String.Equals(rec.DeviceId, ownDeviceId, StringComparison.Ordinal) Then Continue For
            If removed.Contains(rec.DeviceId) Then Continue For

            Dim isKeyChanged As Boolean = False
            If trustStore IsNot Nothing Then
                Dim kept As String = trustStore.TryGet(ownDeviceId, rec.DeviceId)
                If kept.Length > 0 AndAlso rec.E2eKem.Length > 0 AndAlso Not String.Equals(kept, rec.E2eKem, StringComparison.Ordinal) Then
                    isKeyChanged = True
                End If
            End If
            If isKeyChanged Then Continue For

            If rec.Circle Is Nothing OrElse rec.Circle.Version <> ExchangeCircleConstants.FormatVersion Then Continue For

            Dim sameCircle As Boolean = String.Equals(rec.Circle.Id, localState.CircleId, StringComparison.Ordinal)
            If sameCircle AndAlso rec.Circle.Epoch > localState.Epoch Then
                If rec.Circle.Epoch > highestAnyAhead Then highestAnyAhead = rec.Circle.Epoch
            End If

            Dim status As ExchangeCircleMemberStatus = ExchangeCircleCrypto.VerifyMember(
                localState, scopeBytes, rec.DeviceId, rec.E2eKem, rec.Capabilities, False, rec.Circle)
            If status = ExchangeCircleMemberStatus.Verified Then
                verifiedAtLocal += 1
            End If

            If rec.HasCapability(ExchangeCircleConstants.CapabilityCircle) Then
                Dim isSameCircleLowerEpoch As Boolean = sameCircle AndAlso rec.Circle.Epoch < localState.Epoch
                If Not isSameCircleLowerEpoch Then
                    hasNonLowerCircleV1Peer = True
                End If
            End If
        Next

        Dim isFallenOut As Boolean = highestAnyAhead > localState.Epoch
        Dim narrowedCondition3 As Boolean = (verifiedAtLocal = 0) AndAlso hasNonLowerCircleV1Peer
        Dim showRelinkNote As Boolean = isFallenOut OrElse narrowedCondition3
        Dim mayGiveSecret As Boolean = Not isFallenOut
        Return New ExchangeCircleFallenOutCheck(isFallenOut, localState.Epoch, highestAnyAhead, verifiedAtLocal, showRelinkNote, mayGiveSecret)
    End Function

    ''' <summary>Checks pending rotation boxes first; if still fallen out, silently requests a local repair box from
    ''' the running same-PC sibling, commits atomically, resets stale processor state, republishes circle record, and re-seals.</summary>
    Public Shared Function TryAutoRepairAsync(session As ExchangeControlSession,
                                              circleStore As IExchangeCircleStore,
                                              trustStore As IExchangeSealedTrustStore,
                                              rotationProcessor As ExchangeCircleRotationProcessor,
                                              pacer As ExchangeCircleLocalRepairPacer,
                                              ownDeviceId As String,
                                              ownKey As ExchangeDeviceKey,
                                              scopeBytes As Byte(),
                                              nowUtc As DateTimeOffset,
                                              reSealHook As Func(Of ExchangeCircleState, CancellationToken, Task),
                                              ct As CancellationToken,
                                              Optional pipeName As String = Nothing,
                                              Optional connectTimeoutMs As Integer = 400,
                                              Optional peerVerifier As ExchangeCircleLocalPeerVerifier = Nothing,
                                              Optional onRepairedResetProcessor As Func(Of ExchangeCircleRotationProcessor) = Nothing) As Task(Of ExchangeCircleLocalRepairResult)
        Dim candidatePipes As String() = ExchangeCircleLocalPipe.ResolveCandidatePipeNames(pipeName)
        Return TryAutoRepairFromPipesAsync(session, circleStore, trustStore, rotationProcessor, pacer,
                                           ownDeviceId, ownKey, scopeBytes, nowUtc, reSealHook, ct,
                                           candidatePipes, connectTimeoutMs, peerVerifier, onRepairedResetProcessor)
    End Function

    ''' <summary>Checks pending rotation boxes first; if still fallen out, queries every candidate handover pipe and
    ''' commits the highest-epoch repair box confirmed by the directory snapshot (DEVICE-EXCHANGE 1.57 item JY).</summary>
    Public Shared Async Function TryAutoRepairFromPipesAsync(session As ExchangeControlSession,
                                                             circleStore As IExchangeCircleStore,
                                                             trustStore As IExchangeSealedTrustStore,
                                                             rotationProcessor As ExchangeCircleRotationProcessor,
                                                             pacer As ExchangeCircleLocalRepairPacer,
                                                             ownDeviceId As String,
                                                             ownKey As ExchangeDeviceKey,
                                                             scopeBytes As Byte(),
                                                             nowUtc As DateTimeOffset,
                                                             reSealHook As Func(Of ExchangeCircleState, CancellationToken, Task),
                                                             ct As CancellationToken,
                                                             pipeNames As IEnumerable(Of String),
                                                             Optional connectTimeoutMs As Integer = 400,
                                                             Optional peerVerifier As ExchangeCircleLocalPeerVerifier = Nothing,
                                                             Optional onRepairedResetProcessor As Func(Of ExchangeCircleRotationProcessor) = Nothing) As Task(Of ExchangeCircleLocalRepairResult)
        If session Is Nothing OrElse Not session.OffersCircle() OrElse Not session.Model.HasSnapshot OrElse
           circleStore Is Nothing OrElse ownKey Is Nothing OrElse scopeBytes Is Nothing OrElse scopeBytes.Length = 0 OrElse
           String.IsNullOrEmpty(ownDeviceId) Then
            Return New ExchangeCircleLocalRepairResult(ExchangeCircleLocalRepairOutcome.NotFallenOut)
        End If

        Dim localState As ExchangeCircleState = Nothing
        If Not circleStore.TryLoad(localState) OrElse localState Is Nothing Then
            Return New ExchangeCircleLocalRepairResult(ExchangeCircleLocalRepairOutcome.NotFallenOut)
        End If

        Dim attemptCircleId As String = localState.CircleId
        Dim attemptEpoch As UInteger = localState.Epoch
        Dim paceActive As Boolean = False
        Dim recordedOutcome As Boolean = False
        Try
            Dim initialCheck As ExchangeCircleFallenOutCheck = CheckFallenOut(
                localState, scopeBytes, session.Model.Snapshot(), ownDeviceId, trustStore)
            If Not initialCheck.IsFallenOut Then
                Return New ExchangeCircleLocalRepairResult(ExchangeCircleLocalRepairOutcome.NotFallenOut)
            End If

            If pacer IsNot Nothing Then
                Dim pace As ExchangeCircleLocalRepairPaceDecision = pacer.TryBeginAttempt(attemptCircleId, attemptEpoch)
                If pace = ExchangeCircleLocalRepairPaceDecision.InFlight Then
                    Return New ExchangeCircleLocalRepairResult(ExchangeCircleLocalRepairOutcome.InFlight)
                ElseIf pace = ExchangeCircleLocalRepairPaceDecision.Throttled Then
                    Return New ExchangeCircleLocalRepairResult(ExchangeCircleLocalRepairOutcome.Throttled)
                End If
                paceActive = True
            End If

            ' Step A: verify no pending rotation box can advance local circle state before calling the sibling pipe.
            Dim listed As ExchangeCircleBoxListResult = Await session.ListAllCircleBoxesAsync(ct).ConfigureAwait(False)
            If Not listed.Succeeded Then
                If paceActive Then pacer.RecordFailure(attemptCircleId, attemptEpoch)
                recordedOutcome = True
                Return New ExchangeCircleLocalRepairResult(ExchangeCircleLocalRepairOutcome.BoxCheckFailed, errorToken:=ExchangeRefusals.WireName(listed.Refusal))
            End If

            Dim secretBoxes As List(Of ExchangeCircleQueuedBox) = listed.Records.
                Where(Function(b) b IsNot Nothing AndAlso String.Equals(b.Kind, ExchangeWire.CircleBoxKindSecret, StringComparison.Ordinal)).
                ToList()
            If secretBoxes.Count > 0 AndAlso rotationProcessor IsNot Nothing Then
                Dim pickup As ExchangeCirclePickupResult = Await rotationProcessor.ProcessPendingBoxesAsync(
                    secretBoxes, session, circleStore, trustStore, ownDeviceId, ownKey, scopeBytes, nowUtc, reSealHook, ct).ConfigureAwait(False)
                If pickup.HasRetryableUntrustedSender Then
                    session.MarkCircleBoxRetryPending()
                End If
                If pickup.StateChanged Then
                    session.RefreshCircleRecipients()
                End If
                Dim reloaded As ExchangeCircleState = Nothing
                If Not circleStore.TryLoad(reloaded) OrElse reloaded Is Nothing Then
                    If paceActive Then pacer.RecordSuccess()
                    recordedOutcome = True
                    Return New ExchangeCircleLocalRepairResult(ExchangeCircleLocalRepairOutcome.NotFallenOut)
                End If
                localState.Dispose()
                localState = reloaded
                attemptCircleId = localState.CircleId
                attemptEpoch = localState.Epoch

                Dim postBoxCheck As ExchangeCircleFallenOutCheck = CheckFallenOut(
                    localState, scopeBytes, session.Model.Snapshot(), ownDeviceId, trustStore)
                If Not postBoxCheck.IsFallenOut Then
                    If paceActive Then pacer.RecordSuccess()
                    recordedOutcome = True
                    Return New ExchangeCircleLocalRepairResult(ExchangeCircleLocalRepairOutcome.AdvancedByRotationBox, localState.Epoch)
                End If
            End If

            ' Step B: request the highest-epoch valid local repair box across all candidate pipes (DEVICE-EXCHANGE 1.57 item JY).
            Dim candidatePipes As String() = ExchangeCircleLocalPipe.NormalizePipeNames(pipeNames, fallbackToDefaults:=False)
            Dim scopeText As String = Encoding.UTF8.GetString(scopeBytes)
            Dim joinRes As ExchangeCircleLocalJoinResult = Await ExchangeCircleLocalHandoverClient.RequestBestLocalJoinFromPipesAsync(
                candidatePipes, ownDeviceId, ownKey.Kem,
                {ExchangeCircleConstants.CapabilityE2e, ExchangeCircleConstants.CapabilityCircle},
                scopeBytes, ownKey, trustStore, session.Model.Snapshot(), ct,
                connectTimeoutMs:=connectTimeoutMs,
                peerVerifier:=peerVerifier,
                expectedCircleId:=localState.CircleId,
                minExclusiveEpoch:=localState.Epoch,
                removedDeviceIds:=localState.RemovedDeviceIds,
                isRepair:=True).ConfigureAwait(False)
            If Not joinRes.Succeeded Then
                Dim outcome As ExchangeCircleLocalRepairOutcome
                Select Case joinRes.Outcome
                    Case ExchangeCircleLocalHandoverOutcome.NotRunning, ExchangeCircleLocalHandoverOutcome.TimedOut
                        outcome = ExchangeCircleLocalRepairOutcome.NoSiblingRunning
                    Case ExchangeCircleLocalHandoverOutcome.UntrustedPeer
                        outcome = ExchangeCircleLocalRepairOutcome.UntrustedPeer
                    Case ExchangeCircleLocalHandoverOutcome.Cancelled
                        outcome = ExchangeCircleLocalRepairOutcome.Cancelled
                    Case ExchangeCircleLocalHandoverOutcome.Refused
                        outcome = If(String.Equals(joinRes.ErrorToken, ExchangeCircleLocalPipe.ErrorNotAhead, StringComparison.Ordinal),
                                     ExchangeCircleLocalRepairOutcome.SiblingNotAhead,
                                     ExchangeCircleLocalRepairOutcome.Refused)
                    Case Else
                        outcome = ExchangeCircleLocalRepairOutcome.Refused
                End Select
                If paceActive Then
                    If outcome = ExchangeCircleLocalRepairOutcome.Cancelled Then
                        pacer.CancelAttempt()
                    ElseIf outcome = ExchangeCircleLocalRepairOutcome.Refused AndAlso
                           String.Equals(joinRes.ErrorToken, ExchangeCircleLocalPipe.ErrorRemoved, StringComparison.OrdinalIgnoreCase) Then
                        pacer.RecordRemoved(attemptCircleId)
                    Else
                        pacer.RecordFailure(attemptCircleId, attemptEpoch)
                    End If
                End If
                recordedOutcome = True
                Return New ExchangeCircleLocalRepairResult(outcome, errorToken:=joinRes.ErrorToken)
            End If

            ' Step C: verify against the directory snapshot and atomically replace stale local state.
            Using committed As ExchangeCircleLocalRepairCommitResult = ExchangeCircleLocalHandoverClient.VerifyAndCommitLocalRepair(
                joinRes.Reply, scopeBytes, ownDeviceId, ownKey, trustStore, circleStore, session.Model.Snapshot())
                If Not committed.Succeeded Then
                    Dim failOutcome As ExchangeCircleLocalRepairOutcome
                    Select Case committed.Outcome
                        Case ExchangeCircleLocalRepairCommitOutcome.NotAhead
                            failOutcome = ExchangeCircleLocalRepairOutcome.SiblingNotAhead
                        Case ExchangeCircleLocalRepairCommitOutcome.UntrustedInviter
                            failOutcome = ExchangeCircleLocalRepairOutcome.UntrustedPeer
                        Case ExchangeCircleLocalRepairCommitOutcome.NoCircleState
                            failOutcome = ExchangeCircleLocalRepairOutcome.NotFallenOut
                        Case Else
                            failOutcome = ExchangeCircleLocalRepairOutcome.CommitFailed
                    End Select
                    If paceActive Then
                        If failOutcome = ExchangeCircleLocalRepairOutcome.NotFallenOut Then
                            pacer.RecordSuccess()
                        Else
                            pacer.RecordFailure(attemptCircleId, attemptEpoch)
                        End If
                    End If
                    recordedOutcome = True
                    Return New ExchangeCircleLocalRepairResult(failOutcome, errorToken:=committed.Outcome.ToString())
                End If

                ' Step D: reset stale processor trust, republish circle record, refresh recipients, and re-seal active resources.
                Dim activeProc As ExchangeCircleRotationProcessor = If(onRepairedResetProcessor IsNot Nothing,
                                                                       onRepairedResetProcessor.Invoke(),
                                                                       rotationProcessor)
                If activeProc IsNot Nothing Then
                    activeProc.TrustMember(joinRes.Reply.InviterDeviceId, circleStore)
                    activeProc.RefreshTrustedMembers(committed.State, scopeBytes, session.Model.Snapshot(), ownDeviceId, trustStore, circleStore)
                End If

                Dim pub As ExchangeCircleControlResult = Await session.PutCircleRecordAsync(committed.Record, ct, scopeText).ConfigureAwait(False)
                session.RefreshCircleRecipients()
                If reSealHook IsNot Nothing Then
                    Await reSealHook.Invoke(committed.State, ct).ConfigureAwait(False)
                End If

                If paceActive Then pacer.RecordSuccess()
                recordedOutcome = True
                If Not pub.Succeeded Then
                    Return New ExchangeCircleLocalRepairResult(ExchangeCircleLocalRepairOutcome.PublishFailed,
                                                               committed.State.Epoch, joinRes.Reply.InviterDeviceId,
                                                               ExchangeRefusals.WireName(pub.Refusal))
                End If
                Return New ExchangeCircleLocalRepairResult(ExchangeCircleLocalRepairOutcome.Repaired,
                                                           committed.State.Epoch, joinRes.Reply.InviterDeviceId)
            End Using
        Catch ex As OperationCanceledException
            If paceActive AndAlso Not recordedOutcome Then
                pacer.CancelAttempt()
                recordedOutcome = True
            End If
            Return New ExchangeCircleLocalRepairResult(ExchangeCircleLocalRepairOutcome.Cancelled)
        Finally
            If paceActive AndAlso Not recordedOutcome Then
                pacer.RecordFailure(attemptCircleId, attemptEpoch)
            End If
            localState?.Dispose()
        End Try
    End Function

    Public Overrides Function ToString() As String
        Return "ExchangeCircleLocalRepair"
    End Function

End Class
#End If
