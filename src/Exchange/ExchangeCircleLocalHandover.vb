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

    Public Const MaxRequestBytes As Integer = 16384
    Public Const MaxReplyBytes As Integer = 131072
    Public Const ReadTimeoutMs As Integer = 5000
    Public Const HandlerTimeoutMs As Integer = 20000

    Private Const PROCESS_QUERY_LIMITED_INFORMATION As UInteger = &H1000UI
    Private Const TOKEN_QUERY As UInteger = &H8UI

    Private Sub New()
    End Sub

    Public Shared Function NameForSid(sid As String) As String
        Dim h As Byte() = ExchangeCompat.Sha256(Encoding.UTF8.GetBytes(If(sid, "")))
        Return NamePrefix & ExchangeCompat.ToHexString(h, 0, 8).ToLowerInvariant()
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

    Public Sub New(outcome As ExchangeCircleLocalUndoOutcome, Optional newEpoch As UInteger = 0UI,
                   Optional refusal As ExchangeRefusal = ExchangeRefusal.Unknown)
        Me.Outcome = outcome
        Me.NewEpoch = newEpoch
        Me.Refusal = refusal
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
    Private ReadOnly _cts As New CancellationTokenSource()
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
                   Optional onSiblingJoined As Action(Of String) = Nothing)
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
    End Sub

    Public ReadOnly Property PipeName As String
        Get
            Return _pipeName
        End Get
    End Property

    Private Function CreateInstance(first As Boolean) As NamedPipeServerStream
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

    Private Async Function AcceptLoopAsync(ct As CancellationToken) As Task
        Dim server As NamedPipeServerStream = _first
        While Not ct.IsCancellationRequested
            Dim failed As Boolean = False
            Try
                Await server.WaitForConnectionAsync(ct).ConfigureAwait(False)
            Catch ex As OperationCanceledException
                server.Dispose()
                Return
            Catch ex As IOException
                failed = True
            End Try
            If failed Then
                server.Dispose()
                Await Task.Delay(50, CancellationToken.None).ConfigureAwait(False)
                Try
                    server = CreateInstance(False)
                Catch ex As IOException
                    Return
                End Try
                Continue While
            End If
            Dim connected As NamedPipeServerStream = server
            Dim unused As Task = Task.Run(Function() ServeAsync(connected, ct))
            Try
                server = CreateInstance(False)
            Catch ex As IOException
                Return
            End Try
        End While
        server.Dispose()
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
        If _prepareEnrollAsync Is Nothing Then
            Return ExchangeCircleLocalPipe.BuildReply(False, ExchangeCircleLocalPipe.ErrorUnavailable, Nothing)
        End If
        Using info As ExchangeCircleLocalEnrollInfo = Await _prepareEnrollAsync.Invoke(ct).ConfigureAwait(False)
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

        Dim circleState As ExchangeCircleState = Nothing
        If Not _circleStore.TryLoad(circleState) OrElse circleState Is Nothing Then
            Return ExchangeCircleLocalPipe.BuildReply(False, ExchangeCircleLocalPipe.ErrorNotReady, Nothing)
        End If
        Using circleState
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
                        _log.Invoke("circle handover: issued local join box for " & ExchangeIds.ForLog(siblingDeviceId))
                        _onSiblingJoined?.Invoke(siblingDeviceId)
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
                Dim fp As String = ReadString(root, "fingerprint")
                Dim login As String = ReadString(root, "login")
                Dim pc As String = ReadString(root, "pairingCode")
                If ep.Length = 0 OrElse login.Length = 0 OrElse pc.Length = 0 Then
                    Return New ExchangeCircleLocalEnrollResult(ExchangeCircleLocalHandoverOutcome.Malformed, "", Nothing)
                End If
                Return New ExchangeCircleLocalEnrollResult(ExchangeCircleLocalHandoverOutcome.Ok, "", New ExchangeCircleLocalEnrollInfo(ep, fp, login, pc))
            End Using
        Catch ex As JsonException
            Return New ExchangeCircleLocalEnrollResult(ExchangeCircleLocalHandoverOutcome.Malformed, "", Nothing)
        End Try
    End Function

    Public Async Function RequestLocalJoinAsync(deviceId As String, e2eKem As String, capabilities As IEnumerable(Of String),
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

    ''' <summary>Verifies the local `circle-join:&lt;linkId&gt;` box (`method: "local"`, proof omitted), pins the inviter's key,
    ''' commits the circle state, and builds this device's `circle` record.</summary>
    Public Shared Function VerifyAndCommitLocalJoin(reply As ExchangeCircleLocalJoinReply,
                                                    scopeBytes As Byte(),
                                                    ownDeviceId As String,
                                                    ownKey As ExchangeDeviceKey,
                                                    trustStore As IExchangeSealedTrustStore,
                                                    circleStore As IExchangeCircleStore) As ExchangeCircleJoinCompleteResult
        If reply Is Nothing OrElse reply.Box Is Nothing OrElse ownKey Is Nothing OrElse circleStore Is Nothing OrElse scopeBytes Is Nothing OrElse scopeBytes.Length = 0 Then
            Return New ExchangeCircleJoinCompleteResult(ExchangeCircleJoinCompleteOutcome.BadBox)
        End If
        If Not String.Equals(reply.Box.FromDeviceId, reply.InviterDeviceId, StringComparison.Ordinal) OrElse
           Not String.Equals(reply.Box.FromKey, reply.InviterKem, StringComparison.Ordinal) Then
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
        Dim committed As ExchangeCircleJoinCompleteResult = VerifyAndCommitLocalJoin(reply, scopeBytes, ownDeviceId, ownKey, trustStore, circleStore)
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
#End If
