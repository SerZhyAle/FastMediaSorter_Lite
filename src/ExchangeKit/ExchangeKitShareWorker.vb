Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Diagnostics
Imports System.Globalization
Imports System.IO
Imports System.IO.Pipes
Imports System.Text
Imports System.Text.Json
Imports System.Text.Json.Nodes
Imports System.Threading

' FMSWIN-0901: the share worker as a component another host ships and starts for its own published
' folders (contract WORKER-IPC 0.21, WORKER-LAUNCH 1.2). The host supplies the worker exe, its own data
' folder and its own control pipe name; the worker is the prebuilt fms-share-worker.exe from the
' fms_companion repository and is never built here. The firewall/elevation gate stays the host's.

''' <summary>Where the host keeps its worker. All three are the host's choice.</summary>
Public NotInheritable Class ExchangeKitShareWorkerOptions
    ''' <summary>Full path of the host's copy of fms-share-worker.exe.</summary>
    Public Property WorkerPath As String = ""
    ''' <summary>The host's own state folder (host key, shares, stats). Never another host's.</summary>
    Public Property DataDir As String = ""
    ''' <summary>The host's own control pipe name (no \\.\pipe\ prefix).</summary>
    Public Property PipeName As String = ""
End Class

''' <summary>One root the host asks the worker to serve.</summary>
Public NotInheritable Class ExchangeKitSharedFolder
    Public Property Name As String = ""
    Public Property HostPath As String = ""
    Public Property [ReadOnly] As Boolean
    ''' <summary>FMSWIN-0957: the root's access PIN (WORKER-IPC 0.20 schema 3, DEVICE-EXCHANGE item AH). Nothing keeps the
    ''' worker's present lock, "" removes it, any other text sets it. The worker keeps it and never returns it. Never log it.</summary>
    Public Property AccessPin As String
End Class

''' <summary>FMSWIN-0957: one root as the worker reports it.</summary>
Public NotInheritable Class ExchangeKitServedRoot
    Public Property Name As String = ""
    Public Property HostPath As String = ""
    ''' <summary>The worker enforces an access PIN on this root.</summary>
    Public Property PinProtected As Boolean
    ''' <summary>The root belongs to this kind of host ("fms" or empty); another owner's root is not published by the kit.</summary>
    Public Property Owner As String = ""
    ''' <summary>FMSWIN-1338: deleting a file under this root moves it to the Recycle Bin of the user the worker runs as,
    ''' never deleting permanently (WORKER-IPC 0.21 item D). Absent or False means deletes are permanent. Trust this member
    ''' only when <see cref="ExchangeKitWorkerStatus.RecycleDeleteSupported"/> is True.</summary>
    Public Property RecycleBin As Boolean
End Class

''' <summary>The worker's answer: <c>ok</c>, its error text and the raw JSON for anything else.</summary>
Public NotInheritable Class ExchangeKitWorkerAnswer
    Public Property Ok As Boolean
    Public Property ErrorText As String = ""
    Public Property Json As String = ""
    ''' <summary>The worker's state, or Nothing when the answer carries none.</summary>
    Public Property Status As ExchangeKitWorkerStatus
End Class

''' <summary>What the worker says about itself. Holds the SFTP password: never log it, nor
''' <see cref="ExchangeKitWorkerAnswer.Json"/>.</summary>
Public NotInheritable Class ExchangeKitWorkerStatus
    Public Property Running As Boolean
    Public Property ListenPort As Integer
    ''' <summary>"SHA256:..." of the SSH host key.</summary>
    Public Property Fingerprint As String = ""
    Public Property Username As String = ""
    Public Property Password As String = ""
    Public Property LastError As String = ""
    ''' <summary>Why the last start of the server failed, else "". A start request can answer <c>Ok</c> and
    ''' still leave the server down: read this and <see cref="Running"/>.</summary>
    Public Property LastStartError As String = ""
    ''' <summary>FMSWIN-0957: the worker enforces per-root PINs (WORKER-IPC 0.20 schema 3).</summary>
    Public Property ResourcePinSupported As Boolean
    ''' <summary>FMSWIN-1338: the worker honours <c>SetSharedFolders.blockedPaths</c> (WORKER-IPC 0.21 item A).
    ''' Absent or False on an older worker: refuse to serve a drive root or any folder holding a secret store.</summary>
    Public Property BlockedPathsSupported As Boolean
    ''' <summary>FMSWIN-1338: the worker deletes files under roots marked <see cref="ExchangeKitServedRoot.RecycleBin"/>
    ''' to the Recycle Bin and reports that member per root (WORKER-IPC 0.21 items A and D). Absent or False means
    ''' deletes are permanent.</summary>
    Public Property RecycleDeleteSupported As Boolean
    ''' <summary>FMSWIN-0957: the LAN address the worker reports (reachability.lanAddress), else "".</summary>
    Public Property LanAddress As String = ""
    ''' <summary>FMSWIN-0957: the roots the worker serves.</summary>
    Public Property Roots As IReadOnlyList(Of ExchangeKitServedRoot) = Array.Empty(Of ExchangeKitServedRoot)()
End Class

''' <summary>Starts and drives one host-owned share worker over its own control pipe.</summary>
Public NotInheritable Class ExchangeKitShareWorker

    ''' <summary>The Share Manager's frozen pipe (WORKER-IPC section 2 rule 2). Another host never uses it.</summary>
    Public Const ShareManagerPipeName As String = "fms-companion"

    ''' <summary>FMSWIN-0957: the path where the Sza.ExchangeKit package lays down the prebuilt share worker beside
    ''' the host's output (<c>&lt;base&gt;\fms-share-worker\fms-share-worker.exe</c>). A host may still pass any other
    ''' path in <see cref="ExchangeKitShareWorkerOptions.WorkerPath"/>.</summary>
    Public Shared Function PackagedWorkerPath(Optional baseDirectory As String = Nothing) As String
        Dim root As String = If(String.IsNullOrWhiteSpace(baseDirectory), AppContext.BaseDirectory, baseDirectory)
        Return Path.Combine(root, "fms-share-worker", "fms-share-worker.exe")
    End Function

    Private ReadOnly _options As ExchangeKitShareWorkerOptions

    Public Sub New(options As ExchangeKitShareWorkerOptions)
        If options Is Nothing Then Throw New ArgumentNullException(NameOf(options))
        Validate(options)
        _options = options
    End Sub

    Public ReadOnly Property Options As ExchangeKitShareWorkerOptions
        Get
            Return _options
        End Get
    End Property

    ''' <summary>Refuses options that would collide with the Share Manager's worker: a host-chosen pipe
    ''' needs an own data folder (WORKER-LAUNCH 1.2), and the frozen pipe belongs to the Share Manager.</summary>
    Friend Shared Sub Validate(options As ExchangeKitShareWorkerOptions)
        If String.IsNullOrWhiteSpace(options.WorkerPath) Then Throw New ArgumentException("WorkerPath is required.", NameOf(options))
        If String.IsNullOrWhiteSpace(options.DataDir) Then Throw New ArgumentException("DataDir is required.", NameOf(options))
        If String.IsNullOrWhiteSpace(options.PipeName) Then Throw New ArgumentException("PipeName is required.", NameOf(options))
        If String.Equals(options.PipeName, ShareManagerPipeName, StringComparison.OrdinalIgnoreCase) Then
            Throw New ArgumentException("The pipe name fms-companion belongs to the Share Manager.", NameOf(options))
        End If
        For Each c As Char In options.PipeName
            If Not (Char.IsLetterOrDigit(c) OrElse c = "-"c OrElse c = "_"c OrElse c = "."c) Then
                Throw New ArgumentException("PipeName may hold letters, digits, '-', '_' and '.' only.", NameOf(options))
            End If
        Next
    End Sub

    ''' <summary>The worker's command line: its own data folder and its own pipe, nothing else.</summary>
    Friend Shared Function LaunchArguments(options As ExchangeKitShareWorkerOptions) As List(Of String)
        Return New List(Of String) From {"--datadir", options.DataDir, "--pipe-name", options.PipeName}
    End Function

    ''' <summary>Starts the worker unless one already answers on this host's pipe. Returns the status answer,
    ''' or Nothing when the worker did not answer within <paramref name="totalWaitMs"/>. An older worker
    ''' refuses <c>--pipe-name</c> with exit 1; that ends the wait at once.</summary>
    Public Function EnsureRunning(Optional totalWaitMs As Integer = 8000) As ExchangeKitWorkerAnswer
        Dim status = TryStatus(400)
        If status IsNot Nothing Then Return status
        If Not File.Exists(_options.WorkerPath) Then Throw New FileNotFoundException("Worker not found.", _options.WorkerPath)
        Directory.CreateDirectory(_options.DataDir)
        Dim psi As New ProcessStartInfo(_options.WorkerPath) With {.UseShellExecute = False, .CreateNoWindow = True}
        For Each a In LaunchArguments(_options)
            psi.ArgumentList.Add(a)
        Next
        Using proc As Process = Process.Start(psi)
            Dim deadline = Environment.TickCount64 + Math.Max(500, totalWaitMs)
            Do While Environment.TickCount64 < deadline
                If proc Is Nothing OrElse proc.HasExited Then Return Nothing
                status = TryStatus(400)
                If status IsNot Nothing Then Return status
                Thread.Sleep(150)
            Loop
        End Using
        Return Nothing
    End Function

    Public Function TryStatus(timeoutMs As Integer) As ExchangeKitWorkerAnswer
        Try
            Return Send(New JsonObject From {{"type", "GetStatus"}}, timeoutMs)
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is TimeoutException OrElse TypeOf ex Is UnauthorizedAccessException
            Return Nothing
        End Try
    End Function

    ''' <summary>Replaces the worker's whole folder list with <paramref name="folders"/>. It names no blocked paths, so it
    ''' also clears the list an earlier call set (WORKER-IPC 0.21 item B): a host that protects paths uses the overload
    ''' with <c>blockedPaths</c> on every call.</summary>
    Public Function SetSharedFolders(folders As IEnumerable(Of ExchangeKitSharedFolder), Optional timeoutMs As Integer = 5000) As ExchangeKitWorkerAnswer
        Dim request = SetSharedFoldersRequest(folders)
        Return Send(request, timeoutMs, RequestSchema(request))
    End Function

    ''' <summary>FMSWIN-1338: replaces the worker's folder list and <paramref name="blockedPaths"/> list (WORKER-IPC 0.21
    ''' item B). Check <see cref="ExchangeKitWorkerStatus.BlockedPathsSupported"/> before offering a drive root or a folder
    ''' holding a secret store. Every call replaces the persisted list, so pass all of it each time. Passing Nothing omits
    ''' <c>blockedPaths</c> on the wire (byte-identical to the overload without it) and an empty sequence sends an empty
    ''' array; either way nothing stays blocked. A relative entry is refused by the worker with <c>Ok = False</c> and
    ''' changes nothing.</summary>
    Public Function SetSharedFolders(folders As IEnumerable(Of ExchangeKitSharedFolder), blockedPaths As IEnumerable(Of String), Optional timeoutMs As Integer = 5000) As ExchangeKitWorkerAnswer
        Dim request = SetSharedFoldersRequest(folders, blockedPaths)
        Return Send(request, timeoutMs, RequestSchema(request))
    End Function

    ''' <summary>FMSWIN-0957: the folder list request. A root that names a PIN state carries <c>accessPin</c>, and then the whole
    ''' request is schema 3 (WORKER-IPC 0.20 resource PIN); otherwise it stays the schema-1 request of 0.5. FMSWIN-1338: when
    ''' <paramref name="blockedPaths"/> is non-Nothing it is added as <c>blockedPaths</c> on either schema (WORKER-IPC 0.21).</summary>
    Friend Shared Function SetSharedFoldersRequest(folders As IEnumerable(Of ExchangeKitSharedFolder), Optional blockedPaths As IEnumerable(Of String) = Nothing) As JsonObject
        Dim list As New JsonArray()
        Dim pins As Boolean = False
        For Each f In folders
            Dim row As New JsonObject From {{"name", f.Name}, {"hostPath", f.HostPath}, {"readOnly", f.ReadOnly}, {"owner", "fms"}}
            If f.AccessPin IsNot Nothing Then
                row("accessPin") = f.AccessPin
                pins = True
            End If
            list.Add(row)
        Next
        Dim request As New JsonObject From {{"type", "SetSharedFolders"}, {"folders", list}}
        If blockedPaths IsNot Nothing Then
            Dim blocked As New JsonArray()
            For Each p In blockedPaths
                blocked.Add(If(p, ""))
            Next
            request("blockedPaths") = blocked
        End If
        If pins Then request(PinSchemaMarker) = True
        Return request
    End Function

    ''' <summary>FMSWIN-0957: ends every live PIN authorization of the worker (WORKER-IPC 0.20 schema 3). A host sends it before it
    ''' unpublishes a protected resource or changes its PIN (DEVICE-EXCHANGE item AH).</summary>
    Public Function InvalidatePinSessions(Optional timeoutMs As Integer = 5000) As ExchangeKitWorkerAnswer
        Return Send(New JsonObject From {{"type", "InvalidatePinSessions"}}, timeoutMs, PinSchema)
    End Function

    ''' <summary>The schema of the resource PIN requests.</summary>
    Friend Const PinSchema As Integer = 3

    ''' <summary>An in-memory mark on a request that must go as schema 3; never written to the pipe.</summary>
    Private Const PinSchemaMarker As String = "__pinSchema"

    ''' <summary>The schema a request goes with: 3 for the PIN requests, else 1. Removes the in-memory mark.</summary>
    Friend Shared Function RequestSchema(request As JsonObject) As Integer
        If request.ContainsKey(PinSchemaMarker) Then
            request.Remove(PinSchemaMarker)
            Return PinSchema
        End If
        Dim type As String = ""
        Dim node As JsonNode = Nothing
        If request.TryGetPropertyValue("type", node) AndAlso node IsNot Nothing Then type = node.GetValue(Of String)()
        Return If(String.Equals(type, "InvalidatePinSessions", StringComparison.Ordinal), PinSchema, UnderstoodSchema)
    End Function

    Public Function StartSharing(Optional timeoutMs As Integer = 10000) As ExchangeKitWorkerAnswer
        Return Send(New JsonObject From {{"type", "StartServer"}}, timeoutMs)
    End Function

    Public Function StopSharing(Optional timeoutMs As Integer = 10000) As ExchangeKitWorkerAnswer
        Return Send(New JsonObject From {{"type", "StopServer"}}, timeoutMs)
    End Function

    ''' <summary>The request body exactly as it goes on the pipe, schemaVersion first (WORKER-IPC schema 1, or 3 for the PIN
    ''' requests, FMSWIN-0957).</summary>
    Friend Shared Function SerializeRequest(request As JsonObject, Optional schema As Integer = UnderstoodSchema) As Byte()
        Dim body As New JsonObject From {{"schemaVersion", schema}}
        For Each kv In request.ToList()
            request.Remove(kv.Key)
            body(kv.Key) = kv.Value
        Next
        Return Encoding.UTF8.GetBytes(body.ToJsonString())
    End Function

    ''' <summary>The schema this component speaks (WORKER-IPC schema 1).</summary>
    Friend Const UnderstoodSchema As Integer = 1

    Private Shared Function ParseStatus(status As JsonElement) As ExchangeKitWorkerStatus
        Dim result As New ExchangeKitWorkerStatus
        For Each p In status.EnumerateObject()
            Select Case p.Value.ValueKind
                Case JsonValueKind.True, JsonValueKind.False
                    If p.NameEquals("running") Then result.Running = p.Value.GetBoolean()
                    If p.NameEquals("resourcePinSupported") Then result.ResourcePinSupported = p.Value.GetBoolean()
                    If p.NameEquals("blockedPathsSupported") Then result.BlockedPathsSupported = p.Value.GetBoolean()
                    If p.NameEquals("recycleDeleteSupported") Then result.RecycleDeleteSupported = p.Value.GetBoolean()
                Case JsonValueKind.Object
                    If p.NameEquals("reachability") Then
                        Dim lan As JsonElement
                        If p.Value.TryGetProperty("lanAddress", lan) AndAlso lan.ValueKind = JsonValueKind.String Then result.LanAddress = If(lan.GetString(), "")
                    End If
                Case JsonValueKind.Array
                    If p.NameEquals("roots") Then result.Roots = ParseRoots(p.Value)
                Case JsonValueKind.Number
                    Dim port As Integer
                    If p.NameEquals("listenPort") AndAlso p.Value.TryGetInt32(port) Then result.ListenPort = port
                Case JsonValueKind.String
                    Dim s As String = If(p.Value.GetString(), "")
                    If p.NameEquals("fingerprint") Then result.Fingerprint = s
                    If p.NameEquals("username") Then result.Username = s
                    If p.NameEquals("password") Then result.Password = s
                    If p.NameEquals("lastError") Then result.LastError = s
                    If p.NameEquals("lastStartError") Then result.LastStartError = s
            End Select
        Next
        Return result
    End Function

    ''' <summary>At most this many roots are read from one status (the Share Manager's bound).</summary>
    Private Const MaxRoots As Integer = 1024

    Private Shared Function ParseRoots(roots As JsonElement) As IReadOnlyList(Of ExchangeKitServedRoot)
        Dim list As New List(Of ExchangeKitServedRoot)
        For Each r In roots.EnumerateArray()
            If list.Count >= MaxRoots Then Exit For
            If r.ValueKind <> JsonValueKind.Object Then Continue For
            Dim root As New ExchangeKitServedRoot
            For Each m In r.EnumerateObject()
                If m.Value.ValueKind = JsonValueKind.String Then
                    Dim s As String = If(m.Value.GetString(), "")
                    If m.NameEquals("name") Then root.Name = s
                    If m.NameEquals("hostPath") Then root.HostPath = s
                    If m.NameEquals("owner") Then root.Owner = s
                ElseIf m.Value.ValueKind = JsonValueKind.True OrElse m.Value.ValueKind = JsonValueKind.False Then
                    If m.NameEquals("pinProtected") Then root.PinProtected = m.Value.GetBoolean()
                    If m.NameEquals("recycleBin") Then root.RecycleBin = m.Value.GetBoolean()
                End If
            Next
            list.Add(root)
        Next
        Return list.AsReadOnly()
    End Function

    ''' <summary>Reads <c>ok</c>, <c>error</c> and <c>status</c>. An answer with a <c>schemaVersion</c> above
    ''' <paramref name="understood"/> is refused (WORKER-IPC section 6 rule 3, FMSWIN-0924): <c>Ok</c> is False
    ''' and the error names the two versions, whatever the newer worker claimed. FMSWIN-0957: a PIN request (schema 3)
    ''' answered <c>ok</c> under another schema is refused too - that worker did not take the PIN.</summary>
    Friend Shared Function ParseAnswer(text As String, Optional understood As Integer = UnderstoodSchema) As ExchangeKitWorkerAnswer
        Dim answer As New ExchangeKitWorkerAnswer With {.Json = If(text, "")}
        Dim schema As Integer = 0
        Using doc = JsonDocument.Parse(text)
            For Each p In doc.RootElement.EnumerateObject()
                If String.Equals(p.Name, "ok", StringComparison.OrdinalIgnoreCase) AndAlso
                   (p.Value.ValueKind = JsonValueKind.True OrElse p.Value.ValueKind = JsonValueKind.False) Then answer.Ok = p.Value.GetBoolean()
                If String.Equals(p.Name, "error", StringComparison.OrdinalIgnoreCase) AndAlso p.Value.ValueKind = JsonValueKind.String Then answer.ErrorText = If(p.Value.GetString(), "")
                If String.Equals(p.Name, "status", StringComparison.OrdinalIgnoreCase) AndAlso p.Value.ValueKind = JsonValueKind.Object Then answer.Status = ParseStatus(p.Value)
                If String.Equals(p.Name, "schemaVersion",StringComparison.OrdinalIgnoreCase) AndAlso p.Value.ValueKind = JsonValueKind.Number Then
                    Dim v As Integer
                    If p.Value.TryGetInt32(v) Then schema = v
                End If
            Next
        End Using
        If schema > understood Then
            answer.Ok = False
            answer.Status = Nothing
            answer.ErrorText = "The worker answers with protocol version " & schema.ToString(CultureInfo.InvariantCulture) &
                               "; this component understands " & understood.ToString(CultureInfo.InvariantCulture) & "."
        ElseIf understood = PinSchema AndAlso answer.Ok AndAlso schema <> PinSchema Then
            answer.Ok = False
            answer.Status = Nothing
            answer.ErrorText = "The worker does not support resource PINs (protocol version " & PinSchema.ToString(CultureInfo.InvariantCulture) & ")."
        End If
        Return answer
    End Function

    ''' <summary>One request, one answer; the worker closes the pipe after replying. FMSWIN-0924: through the
    ''' kit's one exchange point (<see cref="ShareWorkerPipe"/>), so the whole exchange is bounded and the
    ''' pipe's server is checked before the folder list is written.</summary>
    Private Function Send(request As JsonObject, timeoutMs As Integer, Optional schema As Integer = UnderstoodSchema) As ExchangeKitWorkerAnswer
        Dim text As String
        Try
            text = ShareWorkerPipe.Exchange(SerializeRequest(request, schema), timeoutMs, _options.PipeName, AddressOf VerifyOwnWorker, MaxAnswerBytes)
        Catch ex As InvalidDataException
            Throw New IOException("Worker answer exceeds 1 MiB.", ex)
        End Try
        Return ParseAnswer(text, schema)
    End Function

    Private Const MaxAnswerBytes As Integer = 1024 * 1024

    ''' <summary>The worker on a host's own pipe is one this host started, so it runs as this host's account.
    ''' A server of another account gets nothing: the request may carry the host's folder list.</summary>
    Friend Shared Sub VerifyOwnWorker(pipe As NamedPipeClientStream)
        If ShareWorkerPipe.IsSameAccount(ShareWorkerPipe.ServerProcessId(pipe)) Then Return
        Throw New UnauthorizedAccessException("The control pipe is held by a process of another account.")
    End Sub

End Class
