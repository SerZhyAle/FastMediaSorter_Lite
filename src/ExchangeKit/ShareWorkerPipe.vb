Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Globalization
Imports System.IO
Imports System.IO.Pipes
Imports System.Runtime.InteropServices
Imports System.Security.Principal
Imports System.Text
Imports System.Threading
Imports System.Threading.Tasks
Imports Microsoft.Win32.SafeHandles

' FMSWIN-0924: the one exchange point with a share worker (contract WORKER-IPC section 2). Every host - the
' Share Manager on its frozen pipe, a kit host on its own - puts its request on the control pipe through
' this transport: one request, one answer per connection, the whole exchange bounded by one deadline, and
' the process at the other end checked BEFORE a byte of the request is written. What a host trusts stays the
' host's decision (the verifier it passes); the facts it decides on (server process, its account, its image)
' are read here.

''' <summary>The bounded, verified named-pipe exchange every share-worker host goes through.</summary>
Friend NotInheritable Class ShareWorkerPipe

    Private Sub New()
    End Sub

    ''' <summary>
    ''' Writes <paramref name="payload"/> to <paramref name="pipeName"/> and reads the answer until the worker
    ''' closes its end. <paramref name="timeoutMs"/> bounds the WHOLE exchange (connect, write, read): a worker
    ''' that accepts the pipe and never answers must not pin a thread for ever. <paramref name="verifyServer"/>
    ''' runs after the connect and before the write; it throws to refuse the server. The payload is cleared
    ''' after the write (it may carry a password). <paramref name="maxAnswerBytes"/> above 0 caps the answer
    ''' (<see cref="InvalidDataException"/> beyond it). Throws <see cref="TimeoutException"/> on the deadline and
    ''' <see cref="IOException"/> when the worker closed the pipe without an answer.
    ''' </summary>
    Friend Shared Function Exchange(payload As Byte(), timeoutMs As Integer, pipeName As String,
                                    verifyServer As Action(Of NamedPipeClientStream),
                                    maxAnswerBytes As Integer) As String
        If payload Is Nothing Then Throw New ArgumentNullException(NameOf(payload))
        If String.IsNullOrEmpty(pipeName) Then Throw New ArgumentNullException(NameOf(pipeName))
        Using deadline As New CancellationTokenSource(Math.Max(250, timeoutMs))
            Try
                Return ExchangeAsync(payload, timeoutMs, pipeName, verifyServer, maxAnswerBytes, deadline.Token).GetAwaiter().GetResult()
            Catch ex As OperationCanceledException
                ' Cancellation here only ever means our own deadline.
                Throw New TimeoutException("Share worker did not answer within " & timeoutMs.ToString(CultureInfo.InvariantCulture) & " ms.", ex)
            End Try
        End Using
    End Function

    ''' <summary>Fully asynchronous so the deadline can actually interrupt it - a synchronous pipe Read
    ''' cannot be cancelled.</summary>
    Private Shared Async Function ExchangeAsync(payload As Byte(), timeoutMs As Integer, pipeName As String,
                                                verifyServer As Action(Of NamedPipeClientStream),
                                                maxAnswerBytes As Integer, ct As CancellationToken) As Task(Of String)
        Using pipe As New NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous)
            Await pipe.ConnectAsync(Math.Max(100, timeoutMs), ct).ConfigureAwait(False)
            If verifyServer IsNot Nothing Then verifyServer(pipe)

            Try
                Await pipe.WriteAsync(payload, 0, payload.Length, ct).ConfigureAwait(False)
                Await pipe.FlushAsync(ct).ConfigureAwait(False)
            Finally
                Array.Clear(payload)
            End Try

            ' No length prefix - read until the worker closes its end.
            Using ms As New MemoryStream()
                Dim buffer(8191) As Byte
                Do
                    Dim n As Integer = Await pipe.ReadAsync(buffer, 0, buffer.Length, ct).ConfigureAwait(False)
                    If n <= 0 Then Exit Do
                    If maxAnswerBytes > 0 AndAlso ms.Length + n > maxAnswerBytes Then
                        Throw New InvalidDataException("Share worker answer exceeds " & maxAnswerBytes.ToString(CultureInfo.InvariantCulture) & " bytes.")
                    End If
                    ms.Write(buffer, 0, n)
                Loop
                If ms.Length = 0 Then Throw New IOException("Share worker closed the pipe without a response.")
                Return Encoding.UTF8.GetString(ms.ToArray())
            End Using
        End Using
    End Function

    ' --- who is on the other end (ticket 054 H-10) ----------------------------------

    <DllImport("kernel32.dll", SetLastError:=True)>
    Private Shared Function GetNamedPipeServerProcessId(pipe As SafePipeHandle, ByRef serverProcessId As UInteger) As Boolean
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
    Private Shared Function QueryFullProcessImageName(process As IntPtr, flags As UInteger, path As StringBuilder, ByRef size As Integer) As Boolean
    End Function

    Private Const PROCESS_QUERY_LIMITED_INFORMATION As UInteger = &H1000UI
    Private Const TOKEN_QUERY As UInteger = &H8UI

    ''' <summary>The process id of the pipe's server, or 0 when it cannot be read.</summary>
    Friend Shared Function ServerProcessId(pipe As NamedPipeClientStream) As Integer
        If pipe Is Nothing Then Return 0
        Dim pid As UInteger
        If Not GetNamedPipeServerProcessId(pipe.SafePipeHandle, pid) Then Return 0
        If pid > CUInt(Integer.MaxValue) Then Return 0
        Return CInt(pid)
    End Function

    ''' <summary>The account a process runs as, or "" when it cannot be read - another account's process
    ''' usually cannot, which is exactly the answer "not ours".</summary>
    Friend Shared Function ProcessOwnerSid(pid As Integer) As String
        If pid <= 0 Then Return ""
        Dim proc As IntPtr = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, False, pid)
        If proc = IntPtr.Zero Then Return ""
        Try
            Dim token As IntPtr = IntPtr.Zero
            If Not OpenProcessToken(proc, TOKEN_QUERY, token) Then Return ""
            Try
                Using id As New WindowsIdentity(token)
                    Return If(id.User?.Value, "")
                End Using
            Finally
                CloseHandle(token)
            End Try
        Catch
            Return ""
        Finally
            CloseHandle(proc)
        End Try
    End Function

    ''' <summary>The account this process runs as, or "" when it cannot be read.</summary>
    Friend Shared Function CurrentUserSid() As String
        Try
            Using id As WindowsIdentity = WindowsIdentity.GetCurrent()
                If id?.User Is Nothing Then Return ""
                Return id.User.Value
            End Using
        Catch
            Return ""
        End Try
    End Function

    ''' <summary>True when process <paramref name="pid"/> runs as this process's account - every worker this
    ''' host could have started itself.</summary>
    Friend Shared Function IsSameAccount(pid As Integer) As Boolean
        If pid <= 0 Then Return False
        Dim owner As String = ProcessOwnerSid(pid)
        Return owner.Length > 0 AndAlso String.Equals(owner, CurrentUserSid(), StringComparison.OrdinalIgnoreCase)
    End Function

    ''' <summary>The full image path of process <paramref name="pid"/>, or "" when it cannot be read.</summary>
    Friend Shared Function ProcessImagePath(pid As Integer) As String
        If pid <= 0 Then Return ""
        Dim handle As IntPtr = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, False, pid)
        If handle = IntPtr.Zero Then Return ""
        Try
            Dim pathBuffer As New StringBuilder(32768)
            Dim length As Integer = pathBuffer.Capacity
            If Not QueryFullProcessImageName(handle, 0, pathBuffer, length) Then Return ""
            Return pathBuffer.ToString()
        Catch
            Return ""
        Finally
            CloseHandle(handle)
        End Try
    End Function

End Class
