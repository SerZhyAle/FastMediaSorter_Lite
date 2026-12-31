Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System
Imports System.Collections.Generic
Imports System.IO
Imports System.Text
Imports System.Threading
Imports System.Threading.Tasks
Imports Sza.FileEngineKit
Imports Xunit

''' <summary>
''' Rung 1 unit tests for conformance case E5 (WINDOWS-FILE-ENGINE v0.1 rule 9 and section 3):
''' dynamic session discovery, NDJSON framing and partial/split-UTF8 chunked reads,
''' unknown member/kind tolerance, strict schemaVersion refusal as Not proven,
''' in-band cancel, idle auto-shutdown, independent concurrent sessions, and
''' transparent automatic downgrade to Tier A.
''' </summary>
Public NotInheritable Class FileEngineTierBTests

    Private Const ManifestWithSession As String =
        "{""schemaVersion"":1,""product"":""FileDO"",""cliVersion"":""1.2""," &
        """families"":[" &
        "{""name"":""target-first"",""operations"":[" &
        "{""name"":""exists"",""aliases"":[],""options"":[""--json"",""nohist""],""supportsJson"":true}," &
        "{""name"":""copy"",""aliases"":[],""options"":[""--json"",""nohist""],""supportsJson"":true}," &
        "{""name"":""engine serve"",""aliases"":[],""options"":[""--json"",""nohist""],""supportsJson"":true}" &
        "]}," &
        "{""name"":""vd"",""operations"":[" &
        "{""name"":""vd list"",""aliases"":[],""options"":[""--json""],""supportsJson"":true}" &
        "]}]}"

    Private Const ManifestWithoutSession As String =
        "{""schemaVersion"":1,""product"":""FileDO"",""cliVersion"":""1.2""," &
        """commands"":[{""name"":""engine serve"",""kind"":""window""}]," &
        """families"":[{""name"":""target-first"",""operations"":[" &
        "{""name"":""exists"",""aliases"":[],""options"":[""--json"",""nohist""],""supportsJson"":true}" &
        "]}]}"

    Private NotInheritable Class InMemoryPipeStream
        Inherits Stream

        Private ReadOnly _sync As New Object()
        Private ReadOnly _queue As New Queue(Of Byte)()
        Private _eof As Boolean
        Private _pendingTcs As TaskCompletionSource(Of Integer)
        Private _pendingBuf As Byte()
        Private _pendingOffset As Integer
        Private _pendingCount As Integer

        Public Overrides ReadOnly Property CanRead As Boolean
            Get
                Return True
            End Get
        End Property

        Public Overrides ReadOnly Property CanSeek As Boolean
            Get
                Return False
            End Get
        End Property

        Public Overrides ReadOnly Property CanWrite As Boolean
            Get
                Return False
            End Get
        End Property

        Public Overrides ReadOnly Property Length As Long
            Get
                Throw New NotSupportedException()
            End Get
        End Property

        Public Overrides Property Position As Long
            Get
                Throw New NotSupportedException()
            End Get
            Set(value As Long)
                Throw New NotSupportedException()
            End Set
        End Property

        Public Sub PushText(text As String)
            If String.IsNullOrEmpty(text) Then Return
            Dim bytes As Byte() = New UTF8Encoding(False).GetBytes(text)
            PushBytes(bytes, 0, bytes.Length)
        End Sub

        Public Sub PushBytes(data As Byte(), offset As Integer, count As Integer)
            Dim tcsToComplete As TaskCompletionSource(Of Integer) = Nothing
            Dim delivered As Integer = 0
            SyncLock _sync
                For i As Integer = 0 To count - 1
                    _queue.Enqueue(data(offset + i))
                Next
                If _pendingTcs IsNot Nothing AndAlso _queue.Count > 0 Then
                    delivered = DrainLocked(_pendingBuf, _pendingOffset, _pendingCount)
                    tcsToComplete = _pendingTcs
                    _pendingTcs = Nothing
                    _pendingBuf = Nothing
                End If
            End SyncLock
            If tcsToComplete IsNot Nothing Then
                tcsToComplete.TrySetResult(delivered)
            End If
        End Sub

        Public Sub ClosePipe()
            Dim tcsToComplete As TaskCompletionSource(Of Integer) = Nothing
            SyncLock _sync
                _eof = True
                If _pendingTcs IsNot Nothing Then
                    tcsToComplete = _pendingTcs
                    _pendingTcs = Nothing
                    _pendingBuf = Nothing
                End If
            End SyncLock
            If tcsToComplete IsNot Nothing Then
                tcsToComplete.TrySetResult(0)
            End If
        End Sub

        Public Overrides Function ReadAsync(buffer As Byte(), offset As Integer, count As Integer, cancellationToken As CancellationToken) As Task(Of Integer)
            If buffer Is Nothing Then Throw New ArgumentNullException(NameOf(buffer))
            SyncLock _sync
                If _queue.Count > 0 Then
                    Return Task.FromResult(DrainLocked(buffer, offset, count))
                End If
                If _eof Then
                    Return Task.FromResult(0)
                End If
                Dim tcs As New TaskCompletionSource(Of Integer)(TaskCreationOptions.RunContinuationsAsynchronously)
                _pendingTcs = tcs
                _pendingBuf = buffer
                _pendingOffset = offset
                _pendingCount = count
                Return tcs.Task
            End SyncLock
        End Function

        Public Overrides Function Read(buffer As Byte(), offset As Integer, count As Integer) As Integer
            Return ReadAsync(buffer, offset, count, CancellationToken.None).GetAwaiter().GetResult()
        End Function

        Public Overrides Sub Flush()
        End Sub

        Public Overrides Function Seek(offset As Long, origin As SeekOrigin) As Long
            Throw New NotSupportedException()
        End Function

        Public Overrides Sub SetLength(value As Long)
            Throw New NotSupportedException()
        End Sub

        Public Overrides Sub Write(buffer As Byte(), offset As Integer, count As Integer)
            Throw New NotSupportedException()
        End Sub

        Private Function DrainLocked(buffer As Byte(), offset As Integer, count As Integer) As Integer
            Dim n As Integer = If(count < _queue.Count, count, _queue.Count)
            For i As Integer = 0 To n - 1
                buffer(offset + i) = _queue.Dequeue()
            Next
            Return n
        End Function
    End Class

    Private NotInheritable Class CallbackInputStream
        Inherits Stream

        Private ReadOnly _lineBuffer As New FileEngineNdjsonLineBuffer()
        Private ReadOnly _onLine As Action(Of String)
        Private _closed As Boolean

        Public ReadOnly ReceivedLines As New List(Of String)()

        Public Sub New(onLine As Action(Of String))
            _onLine = onLine
        End Sub

        Public ReadOnly Property IsClosed As Boolean
            Get
                Return _closed
            End Get
        End Property

        Public Overrides ReadOnly Property CanRead As Boolean
            Get
                Return False
            End Get
        End Property

        Public Overrides ReadOnly Property CanSeek As Boolean
            Get
                Return False
            End Get
        End Property

        Public Overrides ReadOnly Property CanWrite As Boolean
            Get
                Return True
            End Get
        End Property

        Public Overrides ReadOnly Property Length As Long
            Get
                Throw New NotSupportedException()
            End Get
        End Property

        Public Overrides Property Position As Long
            Get
                Throw New NotSupportedException()
            End Get
            Set(value As Long)
                Throw New NotSupportedException()
            End Set
        End Property

        Public Overrides Sub Write(buffer As Byte(), offset As Integer, count As Integer)
            If _closed Then Throw New IOException("stdin closed")
            Dim lines As New List(Of String)()
            SyncLock ReceivedLines
                _lineBuffer.Append(buffer, offset, count)
                Dim line As String = ""
                While _lineBuffer.TryDequeueLine(line)
                    ReceivedLines.Add(line)
                    lines.Add(line)
                End While
            End SyncLock
            If _onLine IsNot Nothing Then
                For i As Integer = 0 To lines.Count - 1
                    _onLine(lines(i))
                Next
            End If
        End Sub

        Public Overrides Sub Close()
            _closed = True
            MyBase.Close()
        End Sub

        Public Overrides Sub Flush()
        End Sub

        Public Overrides Function Read(buffer As Byte(), offset As Integer, count As Integer) As Integer
            Throw New NotSupportedException()
        End Function

        Public Overrides Function Seek(offset As Long, origin As SeekOrigin) As Long
            Throw New NotSupportedException()
        End Function

        Public Overrides Sub SetLength(value As Long)
            Throw New NotSupportedException()
        End Sub
    End Class

    Private NotInheritable Class FakeSessionProcess
        Implements IFileEngineSessionProcess

        Public ReadOnly Stdout As New InMemoryPipeStream()
        Public ReadOnly Stdin As CallbackInputStream
        Public StdinClosed As Boolean
        Public Terminated As Boolean
        Public Disposed As Boolean
        Private _hasExited As Boolean
        Private _exitCode As Integer
        Private ReadOnly _closeExitsImmediately As Boolean

        Public Sub New(
            onLine As Action(Of FakeSessionProcess, String),
            Optional closeExitsImmediately As Boolean = True)
            _closeExitsImmediately = closeExitsImmediately
            Stdin = New CallbackInputStream(
                Sub(line As String)
                    If onLine IsNot Nothing Then
                        onLine(Me, line)
                    End If
                End Sub)
        End Sub

        Public ReadOnly Property HasExited As Boolean Implements IFileEngineSessionProcess.HasExited
            Get
                Return _hasExited
            End Get
        End Property

        Public ReadOnly Property ExitCode As Integer Implements IFileEngineSessionProcess.ExitCode
            Get
                Return _exitCode
            End Get
        End Property

        Public ReadOnly Property AssignedToJobObject As Boolean Implements IFileEngineSessionProcess.AssignedToJobObject
            Get
                Return True
            End Get
        End Property

        Public ReadOnly Property StandardInput As Stream Implements IFileEngineSessionProcess.StandardInput
            Get
                Return Stdin
            End Get
        End Property

        Public ReadOnly Property StandardOutput As Stream Implements IFileEngineSessionProcess.StandardOutput
            Get
                Return Stdout
            End Get
        End Property

        Public Sub CloseStandardInput() Implements IFileEngineSessionProcess.CloseStandardInput
            StdinClosed = True
            Stdin.Close()
            If _closeExitsImmediately Then
                _hasExited = True
                Stdout.ClosePipe()
            End If
        End Sub

        Public Function WaitForExit(timeoutMs As Integer) As Boolean Implements IFileEngineSessionProcess.WaitForExit
            Return _hasExited
        End Function

        Public Function TryTerminate(exitCode As UInteger) As Boolean Implements IFileEngineSessionProcess.TryTerminate
            Terminated = True
            _hasExited = True
            _exitCode = CInt(exitCode)
            Stdout.ClosePipe()
            Return True
        End Function

        Public Sub Dispose() Implements IDisposable.Dispose
            Disposed = True
            Stdout.ClosePipe()
        End Sub
    End Class

    Private NotInheritable Class FakeSessionProcessFactory
        Implements IFileEngineSessionProcessFactory

        Public ReadOnly StartedRequests As New List(Of FileEngineSessionStartRequest)()
        Public ReadOnly CreatedProcesses As New List(Of FakeSessionProcess)()
        Public OnLine As Action(Of FakeSessionProcess, String)
        Public StartFailure As FileEngineSessionStartResult
        ' False models a child that stays alive after stdin EOF, so only TryTerminate ends it.
        Public CloseExitsImmediately As Boolean = True

        Public Function Start(request As FileEngineSessionStartRequest) As FileEngineSessionStartResult Implements IFileEngineSessionProcessFactory.Start
            SyncLock StartedRequests
                StartedRequests.Add(request)
            End SyncLock
            If StartFailure IsNot Nothing Then
                Return StartFailure
            End If
            Dim proc As New FakeSessionProcess(OnLine, CloseExitsImmediately)
            SyncLock CreatedProcesses
                CreatedProcesses.Add(proc)
            End SyncLock
            Return New FileEngineSessionStartResult With {
                .Started = True,
                .Process = proc
            }
        End Function
    End Class

    Private NotInheritable Class FakeDiscoveryEnv
        Implements IFileEngineDiscoveryEnvironment

        Public ExePath As String = "C:\Tools\filedo.exe"
        Public ManifestJson As String = ManifestWithSession

        Public Function GetEnvironmentVariable(name As String) As String Implements IFileEngineDiscoveryEnvironment.GetEnvironmentVariable
            If String.Equals(name, "FMS_FILEDO_EXE", StringComparison.OrdinalIgnoreCase) Then Return ExePath
            Return ""
        End Function

        Public Function FileExists(path As String) As Boolean Implements IFileEngineDiscoveryEnvironment.FileExists
            Return String.Equals(path, ExePath, StringComparison.OrdinalIgnoreCase)
        End Function

        Public Function GetLastWriteTimeUtc(path As String) As DateTime Implements IFileEngineDiscoveryEnvironment.GetLastWriteTimeUtc
            Return New DateTime(2026, 12, 26, 5, 30, 0, DateTimeKind.Utc)
        End Function

        Public Function ResolveFinalPath(path As String) As String Implements IFileEngineDiscoveryEnvironment.ResolveFinalPath
            Return path
        End Function

        Public Function ReadInstallRecords() As IReadOnlyList(Of FileEngineInstallRecord) Implements IFileEngineDiscoveryEnvironment.ReadInstallRecords
            Return Array.Empty(Of FileEngineInstallRecord)()
        End Function

        Public Function ReadRegisteredApplicationCommand(exeName As String) As String Implements IFileEngineDiscoveryEnvironment.ReadRegisteredApplicationCommand
            Return ""
        End Function

        Public Function GetPathDirectories() As IReadOnlyList(Of String) Implements IFileEngineDiscoveryEnvironment.GetPathDirectories
            Return Array.Empty(Of String)()
        End Function

        Public Function GetRealApplicationDirectory() As String Implements IFileEngineDiscoveryEnvironment.GetRealApplicationDirectory
            Return ""
        End Function

        Public Function ProbeManifest(exePath As String, timeoutMs As Integer) As FileEngineProbeOutput Implements IFileEngineDiscoveryEnvironment.ProbeManifest
            Return New FileEngineProbeOutput With {
                .Started = True,
                .ExitCode = 0,
                .StandardOutput = ManifestJson
            }
        End Function
    End Class

    Private NotInheritable Class FakeTierATransport
        Implements IFileEngineProcessTransport

        Public CallCount As Integer
        Public LastRequest As FileEngineProcessRequest
        Public ResponseJson As String = "{""schemaVersion"":1,""command"":""exists"",""status"":""done"",""verdict"":""Done"",""exitCode"":0,""data"":{""exists"":true}}"

        Public Function Execute(request As FileEngineProcessRequest, cancellationToken As CancellationToken) As FileEngineProcessOutput Implements IFileEngineProcessTransport.Execute
            Interlocked.Increment(CallCount)
            LastRequest = request
            Return New FileEngineProcessOutput With {
                .Started = True,
                .ExitCode = 0,
                .StandardOutput = ResponseJson
            }
        End Function
    End Class

    Private Shared Function ParseManifest(json As String) As FileEngineManifest
        Dim manifest As FileEngineManifest = Nothing
        Dim err As String = ""
        Assert.True(FileEngineManifest.TryParse(json, "C:\Tools\filedo.exe", New DateTime(2026, 12, 26, 5, 30, 0, DateTimeKind.Utc), manifest, err), err)
        Return manifest
    End Function

    Private Shared Function ExtractRequestId(jsonLine As String) As String
        Dim dict As Dictionary(Of String, Object) = Nothing
        If Not FileEngineJson.TryDeserializeDictionary(jsonLine, dict) Then Return ""
        Return FileEngineJson.GetString(dict, "requestId")
    End Function

    Private Shared Function ExtractKind(jsonLine As String) As String
        Dim dict As Dictionary(Of String, Object) = Nothing
        If Not FileEngineJson.TryDeserializeDictionary(jsonLine, dict) Then Return ""
        Return FileEngineJson.GetString(dict, "kind")
    End Function

    <Fact>
    Public Sub SessionCommandDiscoveredOnlyFromFamiliesOperations()
        Dim withSession As FileEngineManifest = ParseManifest(ManifestWithSession)
        Dim argv As IReadOnlyList(Of String) = Nothing
        Assert.True(FileEngineSessionDiscovery.TryDiscoverSessionCommand(withSession, argv))
        Assert.Equal(New String() {"engine", "serve"}, argv)
        Assert.True(FileEngineSessionDiscovery.SupportsResidentSession(withSession))

        ' Present only in commands[] (window command) must NOT be treated as an engine session command.
        Dim withoutSession As FileEngineManifest = ParseManifest(ManifestWithoutSession)
        Dim absentArgv As IReadOnlyList(Of String) = Nothing
        Assert.False(FileEngineSessionDiscovery.TryDiscoverSessionCommand(withoutSession, absentArgv))
        Assert.False(FileEngineSessionDiscovery.SupportsResidentSession(withoutSession))
        Assert.Empty(absentArgv)
    End Sub

    <Fact>
    Public Sub LineBufferHandlesOneByteChunkedReadsSplitUtf8BomCrlfAndBlankLines()
        Dim utf8 As New UTF8Encoding(False)
        Dim streamText As String =
            "{""schemaVersion"":1,""kind"":""note"",""msg"":""Привет мир""}" & vbCrLf &
            vbLf &
            "   " & vbLf &
            "{""schemaVersion"":1,""kind"":""result"",""msg"":""Файл""}" & vbLf
        Dim payload As Byte() = utf8.GetBytes(streamText)
        Dim withBom(payload.Length + 2) As Byte
        withBom(0) = &HEF
        withBom(1) = &HBB
        withBom(2) = &HBF
        Buffer.BlockCopy(payload, 0, withBom, 3, payload.Length)

        Dim buf As New FileEngineNdjsonLineBuffer()
        Dim lines As New List(Of String)()
        For i As Integer = 0 To withBom.Length - 1
            buf.Append(withBom, i, 1)
            Dim line As String = ""
            While buf.TryDequeueLine(line)
                lines.Add(line)
            End While
        Next

        Assert.Equal(2, lines.Count)
        Assert.Equal("{""schemaVersion"":1,""kind"":""note"",""msg"":""Привет мир""}", lines(0))
        Assert.Equal("{""schemaVersion"":1,""kind"":""result"",""msg"":""Файл""}", lines(1))
        Assert.False(buf.HasPendingBytes)
    End Sub

    <Fact>
    Public Sub ProtocolToleratesUnknownMembersUnknownEventKindsAndUnknownFrameKinds()
        Dim eventLine As String =
            "{""schemaVersion"":1,""kind"":""event"",""requestId"":""r1"",""extraOuter"":123," &
            """event"":{""schemaVersion"":1,""kind"":""future-kind"",""timestamp"":""2026-12-26T05:30:00Z"",""unknownField"":true,""data"":{""message"":""hi"",""x"":1}}}"
        Dim parsedEvent As FileEngineTierBFrameParseResult = FileEngineTierBProtocol.ParseResponseLine(eventLine)
        Assert.True(parsedEvent.Succeeded)
        Assert.Equal(FileEngineTierBFrameKind.[Event], parsedEvent.Frame.Kind)
        Assert.Equal("r1", parsedEvent.Frame.RequestId)
        Assert.Equal(FileEngineEventKind.Unknown, parsedEvent.Frame.EventPayload.Kind)
        Assert.Equal("future-kind", parsedEvent.Frame.EventPayload.KindRaw)

        Dim resultLine As String =
            "{""schemaVersion"":1,""kind"":""result"",""requestId"":""r1"",""futureMeta"":{""a"":1}," &
            """command"":""exists"",""status"":""done"",""verdict"":""Done"",""exitCode"":0,""reason"":"""",""message"":""ok"",""data"":{""exists"":true,""extra"":42}}"
        Dim parsedResult As FileEngineTierBFrameParseResult = FileEngineTierBProtocol.ParseResponseLine(resultLine)
        Assert.True(parsedResult.Succeeded)
        Assert.Equal(FileEngineTierBFrameKind.Result, parsedResult.Frame.Kind)
        Assert.Equal(FileEngineVerdict.Done, parsedResult.Frame.Verdict)
        Assert.Equal(0, parsedResult.Frame.ExitCode)

        Dim unknownOuter As String = "{""schemaVersion"":1,""kind"":""heartbeat"",""requestId"":""r1"",""seq"":9}"
        Dim parsedOuter As FileEngineTierBFrameParseResult = FileEngineTierBProtocol.ParseResponseLine(unknownOuter)
        Assert.True(parsedOuter.Succeeded)
        Assert.Equal(FileEngineTierBFrameKind.Unknown, parsedOuter.Frame.Kind)
    End Sub

    <Theory>
    <InlineData("{""kind"":""result"",""requestId"":""r1"",""status"":""done"",""verdict"":""Done"",""exitCode"":0}")>
    <InlineData("{""schemaVersion"":""1"",""kind"":""result"",""requestId"":""r1"",""status"":""done"",""verdict"":""Done"",""exitCode"":0}")>
    <InlineData("{""schemaVersion"":1.5,""kind"":""result"",""requestId"":""r1"",""status"":""done"",""verdict"":""Done"",""exitCode"":0}")>
    <InlineData("{""schemaVersion"":true,""kind"":""result"",""requestId"":""r1"",""status"":""done"",""verdict"":""Done"",""exitCode"":0}")>
    <InlineData("{""schemaVersion"":null,""kind"":""result"",""requestId"":""r1"",""status"":""done"",""verdict"":""Done"",""exitCode"":0}")>
    <InlineData("{""schemaVersion"":0,""kind"":""result"",""requestId"":""r1"",""status"":""done"",""verdict"":""Done"",""exitCode"":0}")>
    <InlineData("{""schemaVersion"":2,""kind"":""result"",""requestId"":""r1"",""status"":""done"",""verdict"":""Done"",""exitCode"":0}")>
    <InlineData("{""schemaVersion"":1,""kind"":""event"",""requestId"":""r1"",""event"":{""schemaVersion"":2,""kind"":""step""}}")>
    <InlineData("{""schemaVersion"":1,""kind"":""event"",""requestId"":""r1"",""event"":{""schemaVersion"":""1"",""kind"":""step""}}")>
    Public Sub ProtocolAndSessionRefuseBadOrHigherMajorSchemaVersionAsNotProven(line As String)
        Dim parsed As FileEngineTierBFrameParseResult = FileEngineTierBProtocol.ParseResponseLine(line)
        Assert.True(parsed.RefusedSchemaVersion)
        Assert.Equal(FileEngineVerdict.NotProven, parsed.Verdict)

        Dim factory As New FakeSessionProcessFactory With {
            .OnLine = Sub(proc, reqLine)
                          Dim reqId As String = ExtractRequestId(reqLine)
                          proc.Stdout.PushText(line.Replace("""r1""", """" & reqId & """") & vbLf)
                      End Sub
        }
        Dim tierA As New FakeTierATransport()
        Dim clientOpts As New FileEngineClientOptions With {
            .Isolation = New FileEngineIsolationOptions With {.ProductName = "TestApp", .StateDirectory = "C:\Isolated\TestApp\filedo-state"}
        }
        Using client As New FileEngineClient(clientOpts, New FileEngineDiscovery(New FakeDiscoveryEnv()), tierA, factory)
            Dim outcome As FileEngineClientCallResult = client.Execute(New FileEngineRunOptions With {
                .OperationName = "exists",
                .Arguments = New String() {"exists", "C:\Work\a.txt"}
            })
            Assert.Equal(FileEngineTierBFailureKind.SchemaVersionRefused, outcome.TierBFailureKind)
            Assert.False(outcome.DowngradedToTierA)
            Assert.True(outcome.ChildCleanedUp)
            Assert.Equal(0, tierA.CallCount)
            Assert.False(outcome.Result.Succeeded)
            Assert.Equal(FileEngineVerdict.NotProven, outcome.Result.Verdict)
        End Using
    End Sub

    <Fact>
    Public Sub SessionEmitsExpectedCallFrameReusesChildIsolatesStateAndDeliversEvents()
        Dim factory As New FakeSessionProcessFactory With {
            .OnLine = Sub(proc, reqLine)
                          Dim reqId As String = ExtractRequestId(reqLine)
                          Dim stepFrame As String = "{""schemaVersion"":1,""kind"":""event"",""requestId"":""" & reqId & """,""event"":{""schemaVersion"":1,""kind"":""step"",""data"":{""name"":""scan"",""description"":""Checking""}}}" & vbLf
                          Dim progressFrame As String = "{""schemaVersion"":1,""kind"":""event"",""requestId"":""" & reqId & """,""event"":{""schemaVersion"":1,""kind"":""progress"",""data"":{""doneItems"":0,""totalItems"":0,""doneBytes"":0,""totalBytes"":0}}}" & vbLf
                          Dim resultFrame As String = "{""schemaVersion"":1,""kind"":""result"",""requestId"":""" & reqId & """,""command"":""exists"",""status"":""done"",""verdict"":""Done"",""exitCode"":0,""reason"":"""",""message"":""ok"",""data"":{""exists"":true}}" & vbLf
                          ' Split across multiple partial writes to exercise streaming framing.
                          proc.Stdout.PushText(stepFrame.Substring(0, 25))
                          proc.Stdout.PushText(stepFrame.Substring(25) & progressFrame & resultFrame.Substring(0, 18))
                          proc.Stdout.PushText(resultFrame.Substring(18))
                      End Sub
        }

        Dim receivedEvents As New List(Of FileEngineEvent)()
        Dim sessionOpts As New FileEngineTierBSessionOptions With {
            .Isolation = New FileEngineIsolationOptions With {
                .ProductName = "TestApp",
                .StateDirectory = "C:\Isolated\TestApp\filedo-state"
            },
            .WorkingDirectory = "C:\Work"
        }
        Dim manifest As FileEngineManifest = ParseManifest(ManifestWithSession)

        Using session As New FileEngineTierBSession(sessionOpts, factory)
            Dim runOpts As New FileEngineRunOptions With {
                .OperationName = "exists",
                .Arguments = New String() {"exists", "C:\Work\file.txt"},
                .OnEvent = Sub(e) receivedEvents.Add(e)
            }

            Dim out1 As FileEngineTierBCallOutcome = session.ExecuteCall("C:\Tools\filedo.exe", manifest, runOpts, timeoutMs:=5000, streamEvents:=True)
            Dim out2 As FileEngineTierBCallOutcome = session.ExecuteCall("C:\Tools\filedo.exe", manifest, runOpts, timeoutMs:=5000, streamEvents:=True)

            Assert.Equal(FileEngineTierBFailureKind.None, out1.FailureKind)
            Assert.True(out1.Result.Succeeded)
            Assert.Equal(FileEngineTierBFailureKind.None, out2.FailureKind)
            Assert.True(out2.Result.Succeeded)
            Assert.Equal(1, session.StartCount)
            Assert.Equal(1, factory.StartedRequests.Count)
            Assert.Equal(New String() {"engine", "serve"}, factory.StartedRequests(0).Arguments)
            Assert.Equal("C:\Isolated\TestApp\filedo-state", factory.StartedRequests(0).EnvironmentVariables(FileEngineIsolation.StateDirEnvVar))
            Assert.Equal("1", factory.StartedRequests(0).EnvironmentVariables(FileEngineIsolation.AutoConfirmEnvVar))
            Assert.Equal("1", factory.StartedRequests(0).EnvironmentVariables(FileEngineIsolation.NoUiEnvVar))

            Assert.Equal(4, receivedEvents.Count)
            Assert.Equal(FileEngineEventKind.[Step], receivedEvents(0).Kind)
            Assert.Equal(FileEngineEventKind.Progress, receivedEvents(1).Kind)
            Assert.True(receivedEvents(1).IsIndeterminate)

            Dim firstSent As Dictionary(Of String, Object) = Nothing
            Assert.True(FileEngineJson.TryDeserializeDictionary(factory.CreatedProcesses(0).Stdin.ReceivedLines(0), firstSent))
            Assert.Equal(1, CInt(firstSent("schemaVersion")))
            Assert.Equal("call", CStr(firstSent("kind")))
            Assert.Equal("C:\Work", CStr(firstSent("workingDir")))
            Assert.True(CBool(firstSent("streamEvents")))
            Assert.Equal(5000, CInt(firstSent("timeoutMs")))
            Dim sentArgv As List(Of String) = FileEngineJson.GetStringList(firstSent, "argv")
            Assert.Contains("--json", sentArgv)
            Assert.Contains("nohist", sentArgv)
        End Using

        Assert.True(factory.CreatedProcesses(0).StdinClosed)
        Assert.True(factory.CreatedProcesses(0).Disposed)
    End Sub

    <Fact>
    Public Sub InBandCancelCleanStopKeepsSessionAliveDefectStaysFailedAndGraceExpiryTerminates()
        Dim manifest As FileEngineManifest = ParseManifest(ManifestWithSession)

        ' 1. Clean stop ends Stopped (exit 16) and keeps the session alive.
        Dim factoryClean As New FakeSessionProcessFactory With {
            .OnLine = Sub(proc, reqLine)
                          If ExtractKind(reqLine) = "cancel" Then
                              Dim reqId As String = ExtractRequestId(reqLine)
                              proc.Stdout.PushText("{""schemaVersion"":1,""kind"":""result"",""requestId"":""" & reqId & """,""command"":""copy"",""status"":""stopped"",""verdict"":""Stopped"",""exitCode"":16,""reason"":""cancelled""}" & vbLf)
                          End If
                      End Sub
        }
        Using session As New FileEngineTierBSession(New FileEngineTierBSessionOptions(), factoryClean)
            Using cts As New CancellationTokenSource()
                cts.CancelAfter(40)
                Dim outClean As FileEngineTierBCallOutcome = session.ExecuteCall(
                    "C:\Tools\filedo.exe",
                    manifest,
                    New FileEngineRunOptions With {.OperationName = "copy", .Arguments = New String() {"copy", "a", "b"}, .StopGraceMs = 1500},
                    timeoutMs:=5000,
                    streamEvents:=True,
                    cancellationToken:=cts.Token)
                Assert.True(outClean.CancelFrameSent)
                Assert.Equal(FileEngineTierBFailureKind.None, outClean.FailureKind)
                Assert.False(outClean.ShouldDowngradeToTierA)
                Assert.Equal(FileEngineOutcomeKind.Stopped, outClean.Result.OutcomeKind)
                Assert.Equal(16, outClean.Result.ProcessExitCode)
                Assert.True(session.IsProcessRunning)
                Assert.Equal("cancel", ExtractKind(factoryClean.CreatedProcesses(0).Stdin.ReceivedLines(1)))
            End Using
        End Using

        ' 2. Defect recorded before stop stays Failed (exit 1).
        Dim factoryDefect As New FakeSessionProcessFactory With {
            .OnLine = Sub(proc, reqLine)
                          If ExtractKind(reqLine) = "cancel" Then
                              Dim reqId As String = ExtractRequestId(reqLine)
                              proc.Stdout.PushText("{""schemaVersion"":1,""kind"":""event"",""requestId"":""" & reqId & """,""event"":{""schemaVersion"":1,""kind"":""finding"",""data"":{""type"":""error"",""details"":{""reason"":""damaged""}}}}" & vbLf)
                              proc.Stdout.PushText("{""schemaVersion"":1,""kind"":""result"",""requestId"":""" & reqId & """,""command"":""copy"",""status"":""failed"",""verdict"":""Failed"",""exitCode"":1,""reason"":""damaged""}" & vbLf)
                          End If
                      End Sub
        }
        Using session As New FileEngineTierBSession(New FileEngineTierBSessionOptions(), factoryDefect)
            Using cts As New CancellationTokenSource()
                cts.CancelAfter(40)
                Dim outDefect As FileEngineTierBCallOutcome = session.ExecuteCall(
                    "C:\Tools\filedo.exe",
                    manifest,
                    New FileEngineRunOptions With {.OperationName = "copy", .Arguments = New String() {"copy", "a", "b"}, .StopGraceMs = 1500},
                    timeoutMs:=5000,
                    cancellationToken:=cts.Token)
                Assert.Equal(FileEngineVerdict.Failed, outDefect.Result.Verdict)
                Assert.Equal(1, outDefect.Result.ProcessExitCode)
                Assert.False(outDefect.ShouldDowngradeToTierA)
            End Using
        End Using

        ' 3. Cancel grace expiry terminates child without downgrading to Tier A.
        Dim factoryHang As New FakeSessionProcessFactory With {.CloseExitsImmediately = False}
        Using session As New FileEngineTierBSession(New FileEngineTierBSessionOptions(), factoryHang)
            Using cts As New CancellationTokenSource()
                cts.CancelAfter(30)
                Dim outHang As FileEngineTierBCallOutcome = session.ExecuteCall(
                    "C:\Tools\filedo.exe",
                    manifest,
                    New FileEngineRunOptions With {.OperationName = "copy", .Arguments = New String() {"copy", "a", "b"}, .StopGraceMs = 80},
                    timeoutMs:=5000,
                    cancellationToken:=cts.Token)
                Assert.Equal(FileEngineTierBFailureKind.CancelGraceExpired, outHang.FailureKind)
                Assert.False(outHang.ShouldDowngradeToTierA)
                Assert.True(outHang.ChildCleanedUp)
                Assert.True(outHang.Result.TerminatedByJobObject)
                Assert.True(factoryHang.CreatedProcesses(0).Terminated)
            End Using
        End Using
    End Sub

    <Fact>
    Public Sub IdleAutoShutdownClosesChildAndNextCallRestartsLazily()
        Dim manifest As FileEngineManifest = ParseManifest(ManifestWithSession)
        Dim factory As New FakeSessionProcessFactory With {
            .OnLine = Sub(proc, reqLine)
                          Dim reqId As String = ExtractRequestId(reqLine)
                          proc.Stdout.PushText("{""schemaVersion"":1,""kind"":""result"",""requestId"":""" & reqId & """,""command"":""exists"",""status"":""done"",""verdict"":""Done"",""exitCode"":0}" & vbLf)
                      End Sub
        }
        Dim opts As New FileEngineTierBSessionOptions With {.IdleTimeoutMs = 80}

        Using session As New FileEngineTierBSession(opts, factory)
            Dim runOpts As New FileEngineRunOptions With {.OperationName = "exists", .Arguments = New String() {"exists", "C:\Work\a.txt"}}
            Assert.True(session.ExecuteCall("C:\Tools\filedo.exe", manifest, runOpts).Result.Succeeded)
            Assert.Equal(1, session.StartCount)

            Dim sw As System.Diagnostics.Stopwatch = System.Diagnostics.Stopwatch.StartNew()
            While session.IdleShutdownCount = 0 AndAlso sw.ElapsedMilliseconds < 2000
                Thread.Sleep(20)
            End While

            Assert.True(session.IdleShutdownCount >= 1)
            Assert.True(factory.CreatedProcesses(0).StdinClosed)
            Assert.False(session.IsProcessRunning)

            Assert.True(session.ExecuteCall("C:\Tools\filedo.exe", manifest, runOpts).Result.Succeeded)
            Assert.Equal(2, session.StartCount)
        End Using
    End Sub

    <Fact>
    Public Sub ConcurrentIndependentSessionsKeepIsolatedStateAndZeroCrossTalk()
        Dim manifest As FileEngineManifest = ParseManifest(ManifestWithSession)
        Dim factoryA As New FakeSessionProcessFactory With {
            .OnLine = Sub(proc, reqLine)
                          Dim reqId As String = ExtractRequestId(reqLine)
                          proc.Stdout.PushText("{""schemaVersion"":1,""kind"":""result"",""requestId"":""" & reqId & """,""command"":""exists"",""status"":""done"",""verdict"":""Done"",""exitCode"":0,""data"":{""owner"":""A""}}" & vbLf)
                      End Sub
        }
        Dim factoryB As New FakeSessionProcessFactory With {
            .OnLine = Sub(proc, reqLine)
                          Dim reqId As String = ExtractRequestId(reqLine)
                          proc.Stdout.PushText("{""schemaVersion"":1,""kind"":""result"",""requestId"":""" & reqId & """,""command"":""exists"",""status"":""done"",""verdict"":""Done"",""exitCode"":0,""data"":{""owner"":""B""}}" & vbLf)
                      End Sub
        }

        Using sessionA As New FileEngineTierBSession(New FileEngineTierBSessionOptions With {
            .Isolation = New FileEngineIsolationOptions With {.ProductName = "HostA", .StateDirectory = "C:\Isolated\HostA\filedo-state"}
        }, factoryA),
              sessionB As New FileEngineTierBSession(New FileEngineTierBSessionOptions With {
            .Isolation = New FileEngineIsolationOptions With {.ProductName = "HostB", .StateDirectory = "C:\Isolated\HostB\filedo-state"}
        }, factoryB)
            Dim runOpts As New FileEngineRunOptions With {.OperationName = "exists", .Arguments = New String() {"exists", "C:\Work\f.txt"}}
            Dim taskA As Task(Of FileEngineTierBCallOutcome) = Task.Run(Function() sessionA.ExecuteCall("C:\Tools\filedo.exe", manifest, runOpts))
            Dim taskB As Task(Of FileEngineTierBCallOutcome) = Task.Run(Function() sessionB.ExecuteCall("C:\Tools\filedo.exe", manifest, runOpts))
            Task.WaitAll(taskA, taskB)

            Assert.Equal("A", CStr(taskA.Result.Result.Data("owner")))
            Assert.Equal("B", CStr(taskB.Result.Result.Data("owner")))
            Assert.Equal("C:\Isolated\HostA\filedo-state", factoryA.StartedRequests(0).EnvironmentVariables(FileEngineIsolation.StateDirEnvVar))
            Assert.Equal("C:\Isolated\HostB\filedo-state", factoryB.StartedRequests(0).EnvironmentVariables(FileEngineIsolation.StateDirEnvVar))
        End Using
    End Sub

    <Theory>
    <InlineData(False)>
    <InlineData(True)>
    Public Sub ClientRoutesExtraEnvironmentDirectlyToTierA(warmSession As Boolean)
        Dim tierA As New FakeTierATransport()
        Dim frameCount As Integer = 0
        Dim factory As New FakeSessionProcessFactory With {
            .OnLine = Sub(proc, line)
                          Interlocked.Increment(frameCount)
                          Dim reqId As String = ExtractRequestId(line)
                          proc.Stdout.PushText("{""schemaVersion"":1,""kind"":""result"",""requestId"":""" & reqId & """,""command"":""exists"",""status"":""done"",""verdict"":""Done"",""exitCode"":0,""data"":{""exists"":true}}" & vbLf)
                      End Sub
        }
        Dim options As New FileEngineRunOptions With {
            .OperationName = "exists",
            .Arguments = New String() {"exists", "C:\Work\a.txt"},
            .ExtraEnvironment = New Dictionary(Of String, String)()
        }
        Using client As New FileEngineClient(New FileEngineClientOptions(), New FileEngineDiscovery(New FakeDiscoveryEnv()), tierA, factory)
            If warmSession Then
                Assert.Equal(FileEngineTransportKind.TierB, client.Execute(options, timeoutMs:=2000).TransportUsed)
                Assert.Equal(1, frameCount)
            End If

            options.ExtraEnvironment.Add("TEST_CHILD_TOKEN", "test-only-value")
            Dim outcome As FileEngineClientCallResult = client.Execute(options, timeoutMs:=2000)

            Assert.Equal(FileEngineTransportKind.TierA, outcome.TransportUsed)
            Assert.False(outcome.DowngradedToTierA)
            Assert.Equal(FileEngineTierBFailureKind.None, outcome.TierBFailureKind)
            Assert.Equal(1, tierA.CallCount)
            Assert.Equal("test-only-value", tierA.LastRequest.EnvironmentVariables("TEST_CHILD_TOKEN"))
            Assert.DoesNotContain("test-only-value", String.Join(" ", tierA.LastRequest.Arguments))
            Assert.Equal(If(warmSession, 1, 0), factory.StartedRequests.Count)
            Assert.Equal(If(warmSession, 1, 0), frameCount)
        End Using
    End Sub

    <Fact>
    Public Sub ClientAutomaticallyDowngradesToTierAOnAbsentCrashMalformedAndTimeout()
        ' 1. Absent session command.
        Dim envAbsent As New FakeDiscoveryEnv With {.ManifestJson = ManifestWithoutSession}
        Dim tierAAbsent As New FakeTierATransport()
        Dim factoryAbsent As New FakeSessionProcessFactory()
        Using client As New FileEngineClient(New FileEngineClientOptions(), New FileEngineDiscovery(envAbsent), tierAAbsent, factoryAbsent)
            Dim res As FileEngineClientCallResult = client.Execute(New FileEngineRunOptions With {.OperationName = "exists", .Arguments = New String() {"exists", "C:\Work\a.txt"}})
            Assert.True(res.DowngradedToTierA)
            Assert.Equal(FileEngineTransportKind.TierA, res.TransportUsed)
            Assert.Equal(FileEngineTierBFailureKind.SessionCommandAbsent, res.TierBFailureKind)
            Assert.Equal(1, tierAAbsent.CallCount)
            Assert.Empty(factoryAbsent.CreatedProcesses)
        End Using

        ' 2. Child crash (immediate EOF).
        Dim tierACrash As New FakeTierATransport()
        Dim factoryCrash As New FakeSessionProcessFactory With {
            .CloseExitsImmediately = False,
            .OnLine = Sub(proc, reqLine) proc.Stdout.ClosePipe()
        }
        Using client As New FileEngineClient(New FileEngineClientOptions(), New FileEngineDiscovery(New FakeDiscoveryEnv()), tierACrash, factoryCrash)
            Dim res As FileEngineClientCallResult = client.Execute(New FileEngineRunOptions With {.OperationName = "exists", .Arguments = New String() {"exists", "C:\Work\a.txt"}})
            Assert.True(res.DowngradedToTierA)
            Assert.True(res.ChildCleanedUp)
            Assert.Equal(FileEngineTierBFailureKind.ProcessCrashed, res.TierBFailureKind)
            Assert.Equal(1, tierACrash.CallCount)
            Assert.True(factoryCrash.CreatedProcesses(0).Terminated)
        End Using

        ' 3. Malformed NDJSON.
        Dim tierAMalformed As New FakeTierATransport()
        Dim factoryMalformed As New FakeSessionProcessFactory With {
            .OnLine = Sub(proc, reqLine) proc.Stdout.PushText("{not-valid-json" & vbLf)
        }
        Using client As New FileEngineClient(New FileEngineClientOptions(), New FileEngineDiscovery(New FakeDiscoveryEnv()), tierAMalformed, factoryMalformed)
            Dim res As FileEngineClientCallResult = client.Execute(New FileEngineRunOptions With {.OperationName = "exists", .Arguments = New String() {"exists", "C:\Work\a.txt"}})
            Assert.True(res.DowngradedToTierA)
            Assert.True(res.ChildCleanedUp)
            Assert.Equal(FileEngineTierBFailureKind.MalformedNdjson, res.TierBFailureKind)
            Assert.Equal(1, tierAMalformed.CallCount)
        End Using

        ' 4. Request timeout before mutation.
        Dim tierATimeout As New FakeTierATransport()
        Dim factoryTimeout As New FakeSessionProcessFactory With {.CloseExitsImmediately = False}
        Using client As New FileEngineClient(New FileEngineClientOptions(), New FileEngineDiscovery(New FakeDiscoveryEnv()), tierATimeout, factoryTimeout)
            Dim res As FileEngineClientCallResult = client.Execute(
                New FileEngineRunOptions With {.OperationName = "exists", .Arguments = New String() {"exists", "C:\Work\a.txt"}},
                timeoutMs:=80)
            Assert.True(res.DowngradedToTierA)
            Assert.True(res.ChildCleanedUp)
            Assert.Equal(FileEngineTierBFailureKind.TimedOut, res.TierBFailureKind)
            Assert.Equal(1, tierATimeout.CallCount)
            Assert.True(factoryTimeout.CreatedProcesses(0).Terminated)
        End Using

        ' 5. Crash AFTER observed mutation progress does NOT downgrade/retry on Tier A.
        Dim tierAPostMutation As New FakeTierATransport()
        Dim factoryPostMutation As New FakeSessionProcessFactory With {
            .OnLine = Sub(proc, reqLine)
                          Dim reqId As String = ExtractRequestId(reqLine)
                          proc.Stdout.PushText("{""schemaVersion"":1,""kind"":""event"",""requestId"":""" & reqId & """,""event"":{""schemaVersion"":1,""kind"":""progress"",""data"":{""doneItems"":1,""totalItems"":2,""doneBytes"":10,""totalBytes"":20}}}" & vbLf)
                          proc.Stdout.ClosePipe()
                      End Sub
        }
        Using client As New FileEngineClient(New FileEngineClientOptions(), New FileEngineDiscovery(New FakeDiscoveryEnv()), tierAPostMutation, factoryPostMutation)
            Dim res As FileEngineClientCallResult = client.Execute(
                New FileEngineRunOptions With {.OperationName = "copy", .Arguments = New String() {"copy", "a", "b"}},
                isMutatingOperation:=True)
            Assert.False(res.DowngradedToTierA)
            Assert.True(res.ChildCleanedUp)
            Assert.Equal(0, tierAPostMutation.CallCount)
            Assert.Equal(FileEngineTierBFailureKind.ProcessCrashed, res.TierBFailureKind)
        End Using

        ' 6. Disk-Manager vd call routes directly to Tier A without private FILEDO_STATE_DIR.
        Dim tierAVd As New FakeTierATransport With {
            .ResponseJson = "{""schemaVersion"":1,""command"":""vd list"",""status"":""done"",""verdict"":""Done"",""exitCode"":0}"
        }
        Dim factoryVd As New FakeSessionProcessFactory()
        Using client As New FileEngineClient(
            New FileEngineClientOptions With {.Isolation = New FileEngineIsolationOptions With {.ProductName = "TestApp", .StateDirectory = "C:\Isolated\TestApp\filedo-state"}},
            New FileEngineDiscovery(New FakeDiscoveryEnv()),
            tierAVd,
            factoryVd)
            Dim res As FileEngineClientCallResult = client.Execute(New FileEngineRunOptions With {.OperationName = "vd list", .Arguments = New String() {"vd", "list"}})
            Assert.True(res.DowngradedToTierA)
            Assert.Equal(FileEngineTierBFailureKind.VirtualDiskRequiresSharedState, res.TierBFailureKind)
            Assert.Equal(1, tierAVd.CallCount)
            Assert.False(tierAVd.LastRequest.EnvironmentVariables.ContainsKey(FileEngineIsolation.StateDirEnvVar))
            Assert.Empty(factoryVd.CreatedProcesses)
        End Using
    End Sub

End Class
