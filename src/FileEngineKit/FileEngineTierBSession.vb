Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System
Imports System.Collections.Generic
Imports System.ComponentModel
Imports System.Diagnostics
Imports System.Globalization
Imports System.IO
Imports System.Text
Imports System.Threading
Imports System.Threading.Tasks

''' <summary>
''' Child process abstraction for a Tier B resident stdio NDJSON session.
''' </summary>
Public Interface IFileEngineSessionProcess
    Inherits IDisposable

    ReadOnly Property HasExited As Boolean
    ReadOnly Property ExitCode As Integer
    ReadOnly Property AssignedToJobObject As Boolean
    ReadOnly Property StandardInput As Stream
    ReadOnly Property StandardOutput As Stream

    Sub CloseStandardInput()
    Function WaitForExit(timeoutMs As Integer) As Boolean
    Function TryTerminate(exitCode As UInteger) As Boolean
End Interface

''' <summary>
''' Request handed to an <see cref="IFileEngineSessionProcessFactory"/> to spawn a resident session.
''' </summary>
Public NotInheritable Class FileEngineSessionStartRequest
    Public Property ExePath As String = ""
    Public Property Arguments As IReadOnlyList(Of String) = Array.Empty(Of String)()
    Public Property EnvironmentVariables As IReadOnlyDictionary(Of String, String) = New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)
    Public Property WorkingDirectory As String = ""
End Class

''' <summary>
''' Result of attempting to start a resident session child process.
''' </summary>
Public NotInheritable Class FileEngineSessionStartResult
    Public Property Started As Boolean
    Public Property BlockedOrQuarantined As Boolean
    Public Property FailureToken As String = ""
    Public Property Process As IFileEngineSessionProcess
End Class

''' <summary>
''' Injectable factory seam for spawning Tier B resident stdio NDJSON sessions.
''' </summary>
Public Interface IFileEngineSessionProcessFactory
    Function Start(request As FileEngineSessionStartRequest) As FileEngineSessionStartResult
End Interface

''' <summary>
''' Default Windows child process wrapper for Tier B resident sessions:
''' private anonymous UTF-8 stdin/stdout pipes, isolated bounded stderr drain,
''' zero TCP/UDP ports, zero elevation, and Job Object attachment.
''' </summary>
Friend NotInheritable Class DefaultFileEngineSessionProcess
    Implements IFileEngineSessionProcess

    Private Const MaxStderrChars As Integer = 8192

    Private ReadOnly _process As Process
    Private ReadOnly _job As FileEngineJobObject
    Private ReadOnly _assignedToJob As Boolean
    Private ReadOnly _stderrBuffer As New StringBuilder()
    Private ReadOnly _stderrLock As New Object()
    Private ReadOnly _stdinLock As New Object()
    Private _stdinClosed As Boolean
    Private _disposed As Boolean

    Friend Sub New(process As Process, job As FileEngineJobObject, assignedToJob As Boolean)
        _process = process
        _job = job
        _assignedToJob = assignedToJob
        StartStderrDrain()
    End Sub

    Public ReadOnly Property HasExited As Boolean Implements IFileEngineSessionProcess.HasExited
        Get
            If _disposed Then Return True
            Try
                Return _process.HasExited
            Catch ex As InvalidOperationException
                Return True
            Catch ex As ObjectDisposedException
                Return True
            End Try
        End Get
    End Property

    Public ReadOnly Property ExitCode As Integer Implements IFileEngineSessionProcess.ExitCode
        Get
            Try
                Return _process.ExitCode
            Catch ex As InvalidOperationException
                Return -1
            Catch ex As ObjectDisposedException
                Return -1
            End Try
        End Get
    End Property

    Public ReadOnly Property AssignedToJobObject As Boolean Implements IFileEngineSessionProcess.AssignedToJobObject
        Get
            Return _assignedToJob
        End Get
    End Property

    Public ReadOnly Property StandardInput As Stream Implements IFileEngineSessionProcess.StandardInput
        Get
            Return _process.StandardInput.BaseStream
        End Get
    End Property

    Public ReadOnly Property StandardOutput As Stream Implements IFileEngineSessionProcess.StandardOutput
        Get
            Return _process.StandardOutput.BaseStream
        End Get
    End Property

    Public Sub CloseStandardInput() Implements IFileEngineSessionProcess.CloseStandardInput
        SyncLock _stdinLock
            If _stdinClosed OrElse _disposed Then Return
            _stdinClosed = True
        End SyncLock
        Try
            _process.StandardInput.Close()
        Catch ex As IOException
        Catch ex As InvalidOperationException
        Catch ex As ObjectDisposedException
        End Try
    End Sub

    Public Function WaitForExit(timeoutMs As Integer) As Boolean Implements IFileEngineSessionProcess.WaitForExit
        If _disposed Then Return True
        Try
            If timeoutMs <= 0 Then Return _process.HasExited
            Return _process.WaitForExit(timeoutMs)
        Catch ex As InvalidOperationException
            Return True
        Catch ex As ObjectDisposedException
            Return True
        End Try
    End Function

    Public Function TryTerminate(exitCode As UInteger) As Boolean Implements IFileEngineSessionProcess.TryTerminate
        If _disposed Then Return True
        If _job IsNot Nothing AndAlso _job.IsValid AndAlso _assignedToJob Then
            If _job.TryTerminate(exitCode) Then
                Return True
            End If
        End If
        Try
            If Not _process.HasExited Then
#If NETFRAMEWORK Then
                _process.Kill()
#Else
                _process.Kill(entireProcessTree:=True)
#End If
            End If
            Return True
        Catch ex As InvalidOperationException
            Return True
        Catch ex As Win32Exception
            Return False
        Catch ex As ObjectDisposedException
            Return True
        End Try
    End Function

    Private Sub StartStderrDrain()
        Dim stderrReader As StreamReader = _process.StandardError
        Task.Run(
            Sub()
                Dim buf(511) As Char
                Try
                    While True
                        Dim read As Integer = stderrReader.Read(buf, 0, buf.Length)
                        If read <= 0 Then Exit While
                        SyncLock _stderrLock
                            Dim spaceLeft As Integer = MaxStderrChars - _stderrBuffer.Length
                            If spaceLeft > 0 Then
                                Dim take As Integer = If(read < spaceLeft, read, spaceLeft)
                                _stderrBuffer.Append(buf, 0, take)
                            End If
                        End SyncLock
                    End While
                Catch ex As IOException
                Catch ex As ObjectDisposedException
                Catch ex As InvalidOperationException
                End Try
            End Sub)
    End Sub

    Public Sub Dispose() Implements IDisposable.Dispose
        If _disposed Then Return
        _disposed = True
        Try
            _process.Dispose()
        Catch ex As Exception
        End Try
        If _job IsNot Nothing Then
            _job.Dispose()
        End If
    End Sub

End Class

''' <summary>
''' Default factory spawning resident filedo.exe stdio NDJSON sessions attached to the host Job Object.
''' </summary>
Public NotInheritable Class DefaultFileEngineSessionProcessFactory
    Implements IFileEngineSessionProcessFactory

    Private Const Win32AccessDenied As Integer = 5
    Private Const Win32BadExeFormat As Integer = 193
    Private Const Win32VirusInfected As Integer = 225
    Private Const Win32BlockedByGroupPolicy As Integer = 1260

    Public Function Start(request As FileEngineSessionStartRequest) As FileEngineSessionStartResult Implements IFileEngineSessionProcessFactory.Start
        If request Is Nothing Then Throw New ArgumentNullException(NameOf(request))

        Dim normalizedExe As String = FileEnginePaths.NormalizePath(request.ExePath)
        If normalizedExe.Length = 0 OrElse Not File.Exists(normalizedExe) Then
            Return New FileEngineSessionStartResult With {
                .Started = False,
                .FailureToken = "missing"
            }
        End If

        Dim workDir As String = FileEnginePaths.NormalizePath(request.WorkingDirectory)
        If workDir.Length = 0 Then
            workDir = If(Path.GetDirectoryName(normalizedExe), "")
        End If

        Dim utf8 As New UTF8Encoding(encoderShouldEmitUTF8Identifier:=False)
        Dim info As New ProcessStartInfo(normalizedExe) With {
            .UseShellExecute = False,
            .CreateNoWindow = True,
            .RedirectStandardInput = True,
            .RedirectStandardOutput = True,
            .RedirectStandardError = True,
            .StandardOutputEncoding = utf8,
            .StandardErrorEncoding = utf8,
            .WorkingDirectory = workDir
        }
        FileEngineCommandLine.ApplyArguments(info, request.Arguments)

        If request.EnvironmentVariables IsNot Nothing Then
            For Each kv As KeyValuePair(Of String, String) In request.EnvironmentVariables
                If Not String.IsNullOrWhiteSpace(kv.Key) Then
                    info.EnvironmentVariables(kv.Key) = If(kv.Value, "")
                End If
            Next
        End If

        Dim job As FileEngineJobObject = Nothing
        FileEngineJobObject.TryCreateKillOnClose(job)

        Dim child As Process
        Try
            child = Process.Start(info)
        Catch ex As Win32Exception
            If job IsNot Nothing Then job.Dispose()
            Dim blocked As Boolean = ex.NativeErrorCode = Win32AccessDenied OrElse
                                     ex.NativeErrorCode = Win32VirusInfected OrElse
                                     ex.NativeErrorCode = Win32BlockedByGroupPolicy OrElse
                                     ex.NativeErrorCode = Win32BadExeFormat
            Return New FileEngineSessionStartResult With {
                .Started = False,
                .BlockedOrQuarantined = blocked,
                .FailureToken = If(blocked,
                                   "blocked-win32-" & ex.NativeErrorCode.ToString(CultureInfo.InvariantCulture),
                                   "start-win32-" & ex.NativeErrorCode.ToString(CultureInfo.InvariantCulture))
            }
        Catch ex As UnauthorizedAccessException
            If job IsNot Nothing Then job.Dispose()
            Return New FileEngineSessionStartResult With {
                .Started = False,
                .BlockedOrQuarantined = True,
                .FailureToken = "access-denied"
            }
        Catch ex As Exception When TypeOf ex Is FileNotFoundException OrElse
                                   TypeOf ex Is InvalidOperationException OrElse
                                   TypeOf ex Is IOException
            If job IsNot Nothing Then job.Dispose()
            Return New FileEngineSessionStartResult With {
                .Started = False,
                .FailureToken = "start-failed"
            }
        End Try

        If child Is Nothing Then
            If job IsNot Nothing Then job.Dispose()
            Return New FileEngineSessionStartResult With {
                .Started = False,
                .FailureToken = "null-process"
            }
        End If

        Dim assigned As Boolean = False
        If job IsNot Nothing Then
            assigned = job.TryAssignProcess(child)
        End If

        Return New FileEngineSessionStartResult With {
            .Started = True,
            .Process = New DefaultFileEngineSessionProcess(child, job, assigned)
        }
    End Function

End Class

Friend Enum FileEngineNdjsonReadStatus
    Line = 0
    EndOfStream = 1
    TimedOut = 2
    CancelGraceExpired = 3
    Overflowed = 4
End Enum

Friend NotInheritable Class FileEngineNdjsonReadResult
    Public Property Status As FileEngineNdjsonReadStatus
    Public Property Line As String = ""
End Class

''' <summary>
''' Non-overlapping async NDJSON stream reader wrapping <see cref="FileEngineNdjsonLineBuffer"/>.
''' Keeps a single pending ReadAsync task so cancel/timeout waits never issue concurrent reads,
''' and cancels/disposes delay timers immediately to avoid accumulation across 1,000+ calls.
''' </summary>
Friend NotInheritable Class FileEngineNdjsonStreamReader

    Private Const ReadChunkSize As Integer = 4096

    Private ReadOnly _stream As Stream
    Private ReadOnly _buffer As FileEngineNdjsonLineBuffer
    Private ReadOnly _readChunk(ReadChunkSize - 1) As Byte
    Private _pendingRead As Task(Of Integer)
    Private _eof As Boolean

    Friend Sub New(stream As Stream, Optional maxLineBytes As Integer = FileEngineNdjsonLineBuffer.DefaultMaxLineBytes)
        If stream Is Nothing Then Throw New ArgumentNullException(NameOf(stream))
        _stream = stream
        _buffer = New FileEngineNdjsonLineBuffer(maxLineBytes)
    End Sub

    Friend Function ReadLine(
        deadlineTicks As Long,
        ByRef cancelSent As Boolean,
        stopGraceMs As Integer,
        cancellationToken As CancellationToken,
        onCancelRequested As Action) As FileEngineNdjsonReadResult

        While True
            Dim queuedLine As String = ""
            If _buffer.TryDequeueLine(queuedLine) Then
                Return New FileEngineNdjsonReadResult With {
                    .Status = FileEngineNdjsonReadStatus.Line,
                    .Line = queuedLine
                }
            End If
            If _buffer.Overflowed Then
                Return New FileEngineNdjsonReadResult With {
                    .Status = FileEngineNdjsonReadStatus.Overflowed
                }
            End If
            If _eof Then
                Return New FileEngineNdjsonReadResult With {
                    .Status = FileEngineNdjsonReadStatus.EndOfStream
                }
            End If

            If Not cancelSent AndAlso cancellationToken.CanBeCanceled AndAlso cancellationToken.IsCancellationRequested Then
                cancelSent = True
                If onCancelRequested IsNot Nothing Then onCancelRequested()
                deadlineTicks = Stopwatch.GetTimestamp() + MillisecondsToStopwatchTicks(stopGraceMs)
            End If

            If _pendingRead Is Nothing Then
                Try
                    _pendingRead = _stream.ReadAsync(_readChunk, 0, _readChunk.Length)
                Catch ex As IOException
                    _eof = True
                    Return New FileEngineNdjsonReadResult With {.Status = FileEngineNdjsonReadStatus.EndOfStream}
                Catch ex As ObjectDisposedException
                    _eof = True
                    Return New FileEngineNdjsonReadResult With {.Status = FileEngineNdjsonReadStatus.EndOfStream}
                Catch ex As InvalidOperationException
                    _eof = True
                    Return New FileEngineNdjsonReadResult With {.Status = FileEngineNdjsonReadStatus.EndOfStream}
                End Try
            End If

            Dim remainingMs As Integer = ComputeRemainingMs(deadlineTicks)
            If remainingMs <= 0 Then
                Return New FileEngineNdjsonReadResult With {
                    .Status = If(cancelSent,
                                 FileEngineNdjsonReadStatus.CancelGraceExpired,
                                 FileEngineNdjsonReadStatus.TimedOut)
                }
            End If

            Dim delayCts As CancellationTokenSource = Nothing
            Dim cancelReg As CancellationTokenRegistration = Nothing
            Try
                If Not cancelSent AndAlso cancellationToken.CanBeCanceled Then
                    delayCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken)
                Else
                    delayCts = New CancellationTokenSource()
                End If

                Dim delayTask As Task = Task.Delay(remainingMs, delayCts.Token)
                Dim completed As Task = Task.WhenAny(_pendingRead, delayTask).GetAwaiter().GetResult()

                If Object.ReferenceEquals(completed, _pendingRead) Then
                    Dim readTask As Task(Of Integer) = _pendingRead
                    _pendingRead = Nothing
                    Dim bytesRead As Integer
                    Try
                        bytesRead = readTask.GetAwaiter().GetResult()
                    Catch ex As IOException
                        _eof = True
                        Return New FileEngineNdjsonReadResult With {.Status = FileEngineNdjsonReadStatus.EndOfStream}
                    Catch ex As ObjectDisposedException
                        _eof = True
                        Return New FileEngineNdjsonReadResult With {.Status = FileEngineNdjsonReadStatus.EndOfStream}
                    End Try

                    If bytesRead <= 0 Then
                        _eof = True
                    Else
                        _buffer.Append(_readChunk, 0, bytesRead)
                    End If
                Else
                    If Not cancelSent AndAlso cancellationToken.CanBeCanceled AndAlso cancellationToken.IsCancellationRequested Then
                        cancelSent = True
                        If onCancelRequested IsNot Nothing Then onCancelRequested()
                        deadlineTicks = Stopwatch.GetTimestamp() + MillisecondsToStopwatchTicks(stopGraceMs)
                    Else
                        Return New FileEngineNdjsonReadResult With {
                            .Status = If(cancelSent,
                                         FileEngineNdjsonReadStatus.CancelGraceExpired,
                                         FileEngineNdjsonReadStatus.TimedOut)
                        }
                    End If
                End If
            Finally
                cancelReg.Dispose()
                If delayCts IsNot Nothing Then
                    Try
                        delayCts.Cancel()
                    Catch ex As ObjectDisposedException
                    End Try
                    delayCts.Dispose()
                End If
            End Try
        End While
    End Function

    Friend Shared Function MillisecondsToStopwatchTicks(ms As Integer) As Long
        Dim clamped As Long = If(ms > 0, CLng(ms), 1L)
        Return CLng((clamped * CDbl(Stopwatch.Frequency)) / 1000.0R)
    End Function

    Private Shared Function ComputeRemainingMs(deadlineTicks As Long) As Integer
        Dim remainingTicks As Long = deadlineTicks - Stopwatch.GetTimestamp()
        If remainingTicks <= 0L Then Return 0
        Dim ms As Double = (CDbl(remainingTicks) * 1000.0R) / CDbl(Stopwatch.Frequency)
        If ms >= CDbl(Integer.MaxValue) Then Return Integer.MaxValue
        Dim rounded As Integer = CInt(Math.Ceiling(ms))
        Return If(rounded < 1, 1, rounded)
    End Function

End Class

''' <summary>
''' Options controlling a Tier B resident stdio NDJSON session.
''' </summary>
Public NotInheritable Class FileEngineTierBSessionOptions
    Public Const DefaultIdleTimeoutMs As Integer = 60000
    Public Const StandardCallTimeoutMs As Integer = 30000
    Public Const DefaultStopGraceMs As Integer = 5000
    Public Const DefaultShutdownGraceMs As Integer = 2000

    Public Property IdleTimeoutMs As Integer = DefaultIdleTimeoutMs
    Public Property DefaultCallTimeoutMs As Integer = StandardCallTimeoutMs
    Public Property StopGraceMs As Integer = DefaultStopGraceMs
    Public Property ShutdownGraceMs As Integer = DefaultShutdownGraceMs
    Public Property MaxLineBytes As Integer = FileEngineNdjsonLineBuffer.DefaultMaxLineBytes
    Public Property Isolation As FileEngineIsolationOptions
    Public Property WorkingDirectory As String = ""
    Public Property SessionCommandCandidates As IReadOnlyList(Of String)
    Public Property ExtraEnvironment As IDictionary(Of String, String)
End Class

''' <summary>
''' Failure categories produced by <see cref="FileEngineTierBSession"/>.
''' </summary>
Public Enum FileEngineTierBFailureKind
    None = 0
    SessionCommandAbsent = 1
    StartFailed = 2
    BlockedOrQuarantined = 3
    SchemaVersionRefused = 4
    MalformedNdjson = 5
    ProcessCrashed = 6
    TimedOut = 7
    CancelGraceExpired = 8
    Disposed = 9
    VirtualDiskRequiresSharedState = 10
End Enum

''' <summary>
''' Detailed outcome of one call executed on a <see cref="FileEngineTierBSession"/>.
''' </summary>
Public NotInheritable Class FileEngineTierBCallOutcome
    Public Property Result As FileEngineExecutionResult
    Public Property FailureKind As FileEngineTierBFailureKind = FileEngineTierBFailureKind.None
    Public Property ShouldDowngradeToTierA As Boolean
    Public Property MutatedBeforeFailure As Boolean
    Public Property ChildCleanedUp As Boolean
    Public Property RequestId As String = ""
    Public Property CancelFrameSent As Boolean
End Class

''' <summary>
''' Independent per-client Tier B resident stdio NDJSON session implementing
''' WINDOWS-FILE-ENGINE v0.1 rule 9 and section 3:
''' dynamic command discovery, UTF-8 NDJSON pipes, host-isolated FILEDO_STATE_DIR,
''' default nohist per call, in-band cancel, idle auto-shutdown timer, and clean EOF/Dispose exit.
''' </summary>
Public NotInheritable Class FileEngineTierBSession
    Implements IDisposable

    Private Shared ReadOnly Utf8NoBom As New UTF8Encoding(encoderShouldEmitUTF8Identifier:=False)

    Private ReadOnly _options As FileEngineTierBSessionOptions
    Private ReadOnly _processFactory As IFileEngineSessionProcessFactory
    Private ReadOnly _callGate As New SemaphoreSlim(1, 1)
    Private ReadOnly _syncLock As New Object()
    Private _idleTimer As Timer
    Private _activeProcess As IFileEngineSessionProcess
    Private _activeReader As FileEngineNdjsonStreamReader
    Private _activeExePath As String = ""
    Private _activeManifestWriteTimeUtc As DateTime = DateTime.MinValue
    Private _activeSessionArgv As IReadOnlyList(Of String) = Array.Empty(Of String)()
    Private _isolatedStateDir As String = ""
    Private _inFlightCalls As Integer
    Private _lastActivityTicks As Long
    Private _requestCounter As Long
    Private _startCount As Integer
    Private _idleShutdownCount As Integer
    Private _disposed As Boolean

    Public Sub New(
        Optional options As FileEngineTierBSessionOptions = Nothing,
        Optional processFactory As IFileEngineSessionProcessFactory = Nothing)
        _options = If(options, New FileEngineTierBSessionOptions())
        _processFactory = If(processFactory, New DefaultFileEngineSessionProcessFactory())
        _lastActivityTicks = Stopwatch.GetTimestamp()
        _idleTimer = New Timer(AddressOf OnIdleTimerTick, Nothing, Timeout.Infinite, Timeout.Infinite)
    End Sub

    Public ReadOnly Property IsProcessRunning As Boolean
        Get
            SyncLock _syncLock
                Return _activeProcess IsNot Nothing AndAlso Not _activeProcess.HasExited
            End SyncLock
        End Get
    End Property

    Public ReadOnly Property StartCount As Integer
        Get
            SyncLock _syncLock
                Return _startCount
            End SyncLock
        End Get
    End Property

    Public ReadOnly Property IdleShutdownCount As Integer
        Get
            SyncLock _syncLock
                Return _idleShutdownCount
            End SyncLock
        End Get
    End Property

    Public ReadOnly Property IsolatedStateDirectory As String
        Get
            SyncLock _syncLock
                Return _isolatedStateDir
            End SyncLock
        End Get
    End Property

    Public Function ExecuteCall(
        exePath As String,
        manifest As FileEngineManifest,
        options As FileEngineRunOptions,
        Optional timeoutMs As Integer = 0,
        Optional streamEvents As Boolean = False,
        Optional cancellationToken As CancellationToken = Nothing,
        Optional isMutatingOperation As Boolean? = Nothing) As FileEngineTierBCallOutcome

        If options Is Nothing Then Throw New ArgumentNullException(NameOf(options))

        If IsDisposed() Then
            Return New FileEngineTierBCallOutcome With {
                .FailureKind = FileEngineTierBFailureKind.Disposed,
                .ShouldDowngradeToTierA = False,
                .Result = FileEngineFallbackPolicy.CreateFallbackResult(
                    FileEngineFallbackKind.StartFailed,
                    "session-disposed",
                    options.OperationName,
                    cancellationToken.IsCancellationRequested)
            }
        End If

        ' Rule 6: Disk-Manager vd calls must omit the private FILEDO_STATE_DIR redirect.
        Dim effectiveIsolation As FileEngineIsolationOptions = If(options.Isolation, _options.Isolation)
        Dim useIsolatedForVd As Boolean = effectiveIsolation IsNot Nothing AndAlso effectiveIsolation.UseIsolatedStateForVd
        If FileEngineIsolation.IsVirtualDiskOperation(options.OperationName, manifest) AndAlso Not useIsolatedForVd Then
            Return New FileEngineTierBCallOutcome With {
                .FailureKind = FileEngineTierBFailureKind.VirtualDiskRequiresSharedState,
                .ShouldDowngradeToTierA = True
            }
        End If

        Dim sessionArgv As IReadOnlyList(Of String) = Nothing
        If Not FileEngineSessionDiscovery.TryDiscoverSessionCommand(manifest, sessionArgv, _options.SessionCommandCandidates) Then
            Return New FileEngineTierBCallOutcome With {
                .FailureKind = FileEngineTierBFailureKind.SessionCommandAbsent,
                .ShouldDowngradeToTierA = True
            }
        End If

        Dim gateEntered As Boolean = False
        Try
            _callGate.Wait()
            gateEntered = True
        Catch ex As ObjectDisposedException
            Return New FileEngineTierBCallOutcome With {
                .FailureKind = FileEngineTierBFailureKind.Disposed,
                .ShouldDowngradeToTierA = False
            }
        End Try

        Try
            If IsDisposed() Then
                Return New FileEngineTierBCallOutcome With {
                    .FailureKind = FileEngineTierBFailureKind.Disposed,
                    .ShouldDowngradeToTierA = False
                }
            End If

            SyncLock _syncLock
                _inFlightCalls += 1
                DisarmIdleTimerLocked()
            End SyncLock

            Try
                Return ExecuteCallCore(
                    exePath,
                    manifest,
                    sessionArgv,
                    effectiveIsolation,
                    options,
                    timeoutMs,
                    streamEvents,
                    cancellationToken,
                    isMutatingOperation)
            Finally
                SyncLock _syncLock
                    _inFlightCalls -= 1
                    _lastActivityTicks = Stopwatch.GetTimestamp()
                    If Not _disposed AndAlso _activeProcess IsNot Nothing AndAlso Not _activeProcess.HasExited Then
                        ArmIdleTimerLocked()
                    End If
                End SyncLock
            End Try
        Finally
            If gateEntered Then
                Try
                    _callGate.Release()
                Catch ex As ObjectDisposedException
                End Try
            End If
        End Try
    End Function

    Private Function ExecuteCallCore(
        exePath As String,
        manifest As FileEngineManifest,
        sessionArgv As IReadOnlyList(Of String),
        effectiveIsolation As FileEngineIsolationOptions,
        options As FileEngineRunOptions,
        timeoutMs As Integer,
        streamEvents As Boolean,
        cancellationToken As CancellationToken,
        isMutatingOperation As Boolean?) As FileEngineTierBCallOutcome

        Dim normalizedExe As String = FileEnginePaths.NormalizePath(exePath)
        If normalizedExe.Length = 0 Then
            Return New FileEngineTierBCallOutcome With {
                .FailureKind = FileEngineTierBFailureKind.StartFailed,
                .ShouldDowngradeToTierA = True,
                .Result = FileEngineFallbackPolicy.CreateFallbackResult(
                    FileEngineFallbackKind.MissingExecutable,
                    "missing-exe",
                    options.OperationName,
                    cancellationToken.IsCancellationRequested)
            }
        End If

        Dim proc As IFileEngineSessionProcess = Nothing
        Dim reader As FileEngineNdjsonStreamReader = Nothing
        Dim startOutcome As FileEngineTierBCallOutcome = EnsureProcessStarted(
            normalizedExe,
            manifest,
            sessionArgv,
            effectiveIsolation,
            options.WorkingDirectory,
            proc,
            reader)
        If startOutcome IsNot Nothing Then
            Return startOutcome
        End If

        Dim callPlan As FileEngineLaunchPlan = FileEngineIsolation.BuildLaunchPlan(
            options.OperationName,
            options.Arguments,
            manifest,
            effectiveIsolation,
            "",
            "",
            options.ExtraEnvironment,
            options.EnsureJsonFlag)

        Dim requestId As String = "r" & Interlocked.Increment(_requestCounter).ToString(CultureInfo.InvariantCulture)
        Dim effectiveTimeoutMs As Integer =
            If(timeoutMs > 0,
               timeoutMs,
               If(_options.DefaultCallTimeoutMs > 0, _options.DefaultCallTimeoutMs, FileEngineTierBSessionOptions.StandardCallTimeoutMs))
        Dim stopGraceMs As Integer =
            If(options.StopGraceMs > 0,
               options.StopGraceMs,
               If(_options.StopGraceMs > 0, _options.StopGraceMs, FileEngineTierBSessionOptions.DefaultStopGraceMs))
        Dim workDir As String = If(Not String.IsNullOrWhiteSpace(options.WorkingDirectory),
                                   options.WorkingDirectory,
                                   If(_options.WorkingDirectory, ""))

        Dim callFrame As String = FileEngineTierBProtocol.SerializeCallFrame(
            requestId,
            callPlan.Arguments,
            workDir,
            streamEvents,
            effectiveTimeoutMs)

        If Not TryWriteFrame(proc, callFrame) Then
            DetachAndShutdownProcess(proc, forceTerminate:=True)
            Return New FileEngineTierBCallOutcome With {
                .RequestId = requestId,
                .FailureKind = FileEngineTierBFailureKind.ProcessCrashed,
                .ShouldDowngradeToTierA = True,
                .MutatedBeforeFailure = False,
                .ChildCleanedUp = True
            }
        End If

        Dim events As New List(Of FileEngineEvent)()
        Dim observedMutation As Boolean = False
        Dim cancelSent As Boolean = False
        Dim deadlineTicks As Long = Stopwatch.GetTimestamp() + FileEngineNdjsonStreamReader.MillisecondsToStopwatchTicks(effectiveTimeoutMs)

        Dim onCancel As Action = Sub()
                                     Dim cancelFrame As String = FileEngineTierBProtocol.SerializeCancelFrame(requestId)
                                     TryWriteFrame(proc, cancelFrame)
                                 End Sub

        While True
            Dim readResult As FileEngineNdjsonReadResult = reader.ReadLine(
                deadlineTicks,
                cancelSent,
                stopGraceMs,
                cancellationToken,
                onCancel)

            Select Case readResult.Status
                Case FileEngineNdjsonReadStatus.EndOfStream
                    DetachAndShutdownProcess(proc, forceTerminate:=True)
                    Return New FileEngineTierBCallOutcome With {
                        .RequestId = requestId,
                        .CancelFrameSent = cancelSent,
                        .FailureKind = FileEngineTierBFailureKind.ProcessCrashed,
                        .ShouldDowngradeToTierA = Not observedMutation,
                        .MutatedBeforeFailure = observedMutation,
                        .ChildCleanedUp = True
                    }

                Case FileEngineNdjsonReadStatus.Overflowed
                    DetachAndShutdownProcess(proc, forceTerminate:=True)
                    Return New FileEngineTierBCallOutcome With {
                        .RequestId = requestId,
                        .CancelFrameSent = cancelSent,
                        .FailureKind = FileEngineTierBFailureKind.MalformedNdjson,
                        .ShouldDowngradeToTierA = Not observedMutation,
                        .MutatedBeforeFailure = observedMutation,
                        .ChildCleanedUp = True
                    }

                Case FileEngineNdjsonReadStatus.TimedOut
                    DetachAndShutdownProcess(proc, forceTerminate:=True)
                    Return New FileEngineTierBCallOutcome With {
                        .RequestId = requestId,
                        .CancelFrameSent = cancelSent,
                        .FailureKind = FileEngineTierBFailureKind.TimedOut,
                        .ShouldDowngradeToTierA = Not observedMutation,
                        .MutatedBeforeFailure = observedMutation,
                        .ChildCleanedUp = True
                    }

                Case FileEngineNdjsonReadStatus.CancelGraceExpired
                    DetachAndShutdownProcess(proc, forceTerminate:=True, terminateExitCode:=16UI)
                    Dim stoppedResult As New FileEngineExecutionResult With {
                        .Started = True,
                        .UsableAnswer = True,
                        .Succeeded = False,
                        .ShouldFallback = False,
                        .FallbackKind = FileEngineFallbackKind.None,
                        .OutcomeKind = FileEngineOutcomeKind.Stopped,
                        .ProcessExitCode = 16,
                        .JsonExitCode = 16,
                        .Command = If(options.OperationName, "").Trim(),
                        .Status = "stopped",
                        .Verdict = FileEngineVerdict.Stopped,
                        .VerdictRaw = "Stopped",
                        .Reason = "cancelled",
                        .Events = events.AsReadOnly(),
                        .StopRequested = True,
                        .TerminatedByJobObject = True,
                        .DiagnosticToken = "cancelled"
                    }
                    Return New FileEngineTierBCallOutcome With {
                        .RequestId = requestId,
                        .CancelFrameSent = True,
                        .FailureKind = FileEngineTierBFailureKind.CancelGraceExpired,
                        .ShouldDowngradeToTierA = False,
                        .MutatedBeforeFailure = observedMutation,
                        .ChildCleanedUp = True,
                        .Result = stoppedResult
                    }

                Case FileEngineNdjsonReadStatus.Line
                    Dim parsed As FileEngineTierBFrameParseResult = FileEngineTierBProtocol.ParseResponseLine(readResult.Line)
                    If parsed.RefusedSchemaVersion Then
                        DetachAndShutdownProcess(proc, forceTerminate:=True)
                        Dim refusedResult As New FileEngineExecutionResult With {
                            .Started = True,
                            .UsableAnswer = False,
                            .Succeeded = False,
                            .ShouldFallback = False,
                            .FallbackKind = FileEngineFallbackKind.None,
                            .OutcomeKind = FileEngineOutcomeKind.OperationalFailure,
                            .ProcessExitCode = 2,
                            .Command = If(options.OperationName, "").Trim(),
                            .Status = "not-proven",
                            .Verdict = FileEngineVerdict.NotProven,
                            .VerdictRaw = "Not proven",
                            .Reason = "unsupported-schema-version",
                            .Events = events.AsReadOnly(),
                            .StopRequested = cancelSent,
                            .DiagnosticToken = parsed.DiagnosticToken
                        }
                        Return New FileEngineTierBCallOutcome With {
                            .RequestId = requestId,
                            .CancelFrameSent = cancelSent,
                            .FailureKind = FileEngineTierBFailureKind.SchemaVersionRefused,
                            .ShouldDowngradeToTierA = False,
                            .MutatedBeforeFailure = False,
                            .ChildCleanedUp = True,
                            .Result = refusedResult
                        }
                    End If

                    If Not parsed.Succeeded Then
                        DetachAndShutdownProcess(proc, forceTerminate:=True)
                        Return New FileEngineTierBCallOutcome With {
                            .RequestId = requestId,
                            .CancelFrameSent = cancelSent,
                            .FailureKind = FileEngineTierBFailureKind.MalformedNdjson,
                            .ShouldDowngradeToTierA = Not observedMutation,
                            .MutatedBeforeFailure = observedMutation,
                            .ChildCleanedUp = True
                        }
                    End If

                    Dim frame As FileEngineTierBFrame = parsed.Frame
                    If frame.RequestId.Length > 0 AndAlso Not String.Equals(frame.RequestId, requestId, StringComparison.Ordinal) Then
                        DetachAndShutdownProcess(proc, forceTerminate:=True)
                        Return New FileEngineTierBCallOutcome With {
                            .RequestId = requestId,
                            .CancelFrameSent = cancelSent,
                            .FailureKind = FileEngineTierBFailureKind.MalformedNdjson,
                            .ShouldDowngradeToTierA = Not observedMutation,
                            .MutatedBeforeFailure = observedMutation,
                            .ChildCleanedUp = True
                        }
                    End If

                    Select Case frame.Kind
                        Case FileEngineTierBFrameKind.Unknown
                            ' Forward compatibility: skip unknown outer frame kinds cleanly.
                            Continue While

                        Case FileEngineTierBFrameKind.[Event]
                            If frame.EventPayload IsNot Nothing Then
                                events.Add(frame.EventPayload)
                                Dim mayMutate As Boolean = If(isMutatingOperation.HasValue, isMutatingOperation.Value, True)
                                If mayMutate AndAlso
                                   frame.EventPayload.Kind = FileEngineEventKind.Progress AndAlso
                                   (frame.EventPayload.DoneItems > 0L OrElse frame.EventPayload.DoneBytes > 0L) Then
                                    observedMutation = True
                                End If
                                If options.OnEvent IsNot Nothing Then
                                    options.OnEvent.Invoke(frame.EventPayload)
                                End If
                            End If

                        Case FileEngineTierBFrameKind.Result
                            Dim classified As FileEngineExecutionResult = FileEngineFallbackPolicy.ClassifyEnvelopeDictionary(
                                frame.ResultDictionary,
                                frame.ExitCode,
                                events.AsReadOnly(),
                                cancelSent,
                                options.OperationName,
                                requireProcessExitMatch:=False)
                            classified = FileEngineControlledFolderAccess.Apply(classified, options)
                            Return New FileEngineTierBCallOutcome With {
                                .RequestId = requestId,
                                .CancelFrameSent = cancelSent,
                                .FailureKind = FileEngineTierBFailureKind.None,
                                .ShouldDowngradeToTierA = False,
                                .MutatedBeforeFailure = observedMutation,
                                .ChildCleanedUp = False,
                                .Result = classified
                            }
                    End Select
            End Select
        End While
    End Function

    Private Function EnsureProcessStarted(
        normalizedExe As String,
        manifest As FileEngineManifest,
        sessionArgv As IReadOnlyList(Of String),
        effectiveIsolation As FileEngineIsolationOptions,
        callWorkingDir As String,
        ByRef proc As IFileEngineSessionProcess,
        ByRef reader As FileEngineNdjsonStreamReader) As FileEngineTierBCallOutcome

        proc = Nothing
        reader = Nothing
        Dim manifestTime As DateTime = If(manifest IsNot Nothing, manifest.LastWriteTimeUtc, DateTime.MinValue)

        Dim staleProcess As IFileEngineSessionProcess = Nothing
        SyncLock _syncLock
            If _activeProcess IsNot Nothing Then
                Dim sameExe As Boolean = String.Equals(_activeExePath, normalizedExe, StringComparison.OrdinalIgnoreCase)
                Dim sameStamp As Boolean = _activeManifestWriteTimeUtc = manifestTime
                Dim sameArgv As Boolean = StringListsEqual(_activeSessionArgv, sessionArgv)
                If sameExe AndAlso sameStamp AndAlso sameArgv AndAlso Not _activeProcess.HasExited Then
                    proc = _activeProcess
                    reader = _activeReader
                    Return Nothing
                End If
                staleProcess = _activeProcess
                _activeProcess = Nothing
                _activeReader = Nothing
                _activeExePath = ""
                _activeManifestWriteTimeUtc = DateTime.MinValue
                _activeSessionArgv = Array.Empty(Of String)()
            End If
        End SyncLock

        If staleProcess IsNot Nothing Then
            ShutdownProcessInstance(staleProcess, forceTerminate:=False, terminateExitCode:=0UI)
        End If

        Dim sessionLaunchPlan As FileEngineLaunchPlan = FileEngineIsolation.BuildLaunchPlan(
            "",
            sessionArgv,
            manifest,
            effectiveIsolation,
            "",
            "",
            _options.ExtraEnvironment,
            ensureJsonFlag:=False)

        Dim workDir As String = If(Not String.IsNullOrWhiteSpace(_options.WorkingDirectory),
                                   _options.WorkingDirectory,
                                   If(callWorkingDir, ""))

        Dim startReq As New FileEngineSessionStartRequest With {
            .ExePath = normalizedExe,
            .Arguments = sessionLaunchPlan.Arguments,
            .EnvironmentVariables = sessionLaunchPlan.EnvironmentVariables,
            .WorkingDirectory = workDir
        }

        Dim started As FileEngineSessionStartResult = _processFactory.Start(startReq)
        If started Is Nothing OrElse Not started.Started OrElse started.Process Is Nothing Then
            Dim blocked As Boolean = started IsNot Nothing AndAlso started.BlockedOrQuarantined
            Dim token As String = If(started IsNot Nothing AndAlso Not String.IsNullOrWhiteSpace(started.FailureToken),
                                     started.FailureToken,
                                     If(blocked, "blocked", "start-failed"))
            Return New FileEngineTierBCallOutcome With {
                .FailureKind = If(blocked,
                                  FileEngineTierBFailureKind.BlockedOrQuarantined,
                                  FileEngineTierBFailureKind.StartFailed),
                .ShouldDowngradeToTierA = True,
                .ChildCleanedUp = True,
                .Result = FileEngineFallbackPolicy.CreateFallbackResult(
                    If(blocked, FileEngineFallbackKind.BlockedOrQuarantined, FileEngineFallbackKind.StartFailed),
                    token,
                    "engine serve")
            }
        End If

        Dim newReader As New FileEngineNdjsonStreamReader(started.Process.StandardOutput, _options.MaxLineBytes)
        SyncLock _syncLock
            _activeProcess = started.Process
            _activeReader = newReader
            _activeExePath = normalizedExe
            _activeManifestWriteTimeUtc = manifestTime
            _activeSessionArgv = sessionArgv
            _isolatedStateDir = sessionLaunchPlan.IsolatedStateDirectory
            _startCount += 1
        End SyncLock

        proc = started.Process
        reader = newReader
        Return Nothing
    End Function

    Private Shared Function TryWriteFrame(proc As IFileEngineSessionProcess, frame As String) As Boolean
        If proc Is Nothing OrElse String.IsNullOrEmpty(frame) Then Return False
        Try
            Dim bytes As Byte() = Utf8NoBom.GetBytes(frame)
            proc.StandardInput.Write(bytes, 0, bytes.Length)
            proc.StandardInput.Flush()
            Return True
        Catch ex As IOException
            Return False
        Catch ex As ObjectDisposedException
            Return False
        Catch ex As InvalidOperationException
            Return False
        End Try
    End Function

    Private Sub DetachAndShutdownProcess(
        proc As IFileEngineSessionProcess,
        forceTerminate As Boolean,
        Optional terminateExitCode As UInteger = 1UI)

        SyncLock _syncLock
            If Object.ReferenceEquals(_activeProcess, proc) Then
                _activeProcess = Nothing
                _activeReader = Nothing
                _activeExePath = ""
                _activeManifestWriteTimeUtc = DateTime.MinValue
                _activeSessionArgv = Array.Empty(Of String)()
                DisarmIdleTimerLocked()
            End If
        End SyncLock

        If proc IsNot Nothing Then
            ShutdownProcessInstance(proc, forceTerminate, terminateExitCode)
        End If
    End Sub

    Private Sub ShutdownProcessInstance(
        proc As IFileEngineSessionProcess,
        forceTerminate As Boolean,
        terminateExitCode As UInteger)

        Dim graceMs As Integer = If(_options.ShutdownGraceMs > 0, _options.ShutdownGraceMs, FileEngineTierBSessionOptions.DefaultShutdownGraceMs)
        Try
            proc.CloseStandardInput()
            If forceTerminate Then
                If Not proc.HasExited Then
                    proc.TryTerminate(terminateExitCode)
                End If
                proc.WaitForExit(graceMs)
            ElseIf Not proc.WaitForExit(graceMs) Then
                proc.TryTerminate(terminateExitCode)
                proc.WaitForExit(1000)
            End If
        Finally
            proc.Dispose()
        End Try
    End Sub

    Private Sub ArmIdleTimerLocked()
        If _disposed OrElse _idleTimer Is Nothing Then Return
        Dim idleMs As Integer = _options.IdleTimeoutMs
        If idleMs <= 0 Then
            _idleTimer.Change(Timeout.Infinite, Timeout.Infinite)
            Return
        End If
        _idleTimer.Change(idleMs, Timeout.Infinite)
    End Sub

    Private Sub DisarmIdleTimerLocked()
        If _idleTimer Is Nothing Then Return
        Try
            _idleTimer.Change(Timeout.Infinite, Timeout.Infinite)
        Catch ex As ObjectDisposedException
        End Try
    End Sub

    Private Sub OnIdleTimerTick(state As Object)
        Dim toClose As IFileEngineSessionProcess = Nothing
        SyncLock _syncLock
            If _disposed OrElse _inFlightCalls > 0 OrElse _activeProcess Is Nothing Then Return
            Dim idleMs As Integer = _options.IdleTimeoutMs
            If idleMs <= 0 Then Return
            Dim elapsedTicks As Long = Stopwatch.GetTimestamp() - _lastActivityTicks
            Dim thresholdTicks As Long = FileEngineNdjsonStreamReader.MillisecondsToStopwatchTicks(idleMs)
            If elapsedTicks < thresholdTicks Then
                Dim remainingMs As Integer = CInt(Math.Ceiling((CDbl(thresholdTicks - elapsedTicks) * 1000.0R) / CDbl(Stopwatch.Frequency)))
                If remainingMs < 1 Then remainingMs = 1
                Try
                    _idleTimer.Change(remainingMs, Timeout.Infinite)
                Catch ex As ObjectDisposedException
                End Try
                Return
            End If
            toClose = _activeProcess
            _activeProcess = Nothing
            _activeReader = Nothing
            _activeExePath = ""
            _activeManifestWriteTimeUtc = DateTime.MinValue
            _activeSessionArgv = Array.Empty(Of String)()
            _idleShutdownCount += 1
            DisarmIdleTimerLocked()
        End SyncLock

        If toClose IsNot Nothing Then
            ShutdownProcessInstance(toClose, forceTerminate:=False, terminateExitCode:=0UI)
        End If
    End Sub

    Private Function IsDisposed() As Boolean
        SyncLock _syncLock
            Return _disposed
        End SyncLock
    End Function

    Private Shared Function StringListsEqual(left As IReadOnlyList(Of String), right As IReadOnlyList(Of String)) As Boolean
        If Object.ReferenceEquals(left, right) Then Return True
        If left Is Nothing OrElse right Is Nothing Then Return False
        If left.Count <> right.Count Then Return False
        For i As Integer = 0 To left.Count - 1
            If Not String.Equals(left(i), right(i), StringComparison.OrdinalIgnoreCase) Then Return False
        Next
        Return True
    End Function

    Public Sub Dispose() Implements IDisposable.Dispose
        Dim toClose As IFileEngineSessionProcess = Nothing
        Dim timerToDispose As Timer = Nothing
        SyncLock _syncLock
            If _disposed Then Return
            _disposed = True
            toClose = _activeProcess
            _activeProcess = Nothing
            _activeReader = Nothing
            _activeExePath = ""
            _activeManifestWriteTimeUtc = DateTime.MinValue
            _activeSessionArgv = Array.Empty(Of String)()
            timerToDispose = _idleTimer
            _idleTimer = Nothing
        End SyncLock

        If timerToDispose IsNot Nothing Then
            Try
                timerToDispose.Change(Timeout.Infinite, Timeout.Infinite)
            Catch ex As ObjectDisposedException
            End Try
            timerToDispose.Dispose()
        End If

        If toClose IsNot Nothing Then
            ShutdownProcessInstance(toClose, forceTerminate:=False, terminateExitCode:=0UI)
        End If

        Try
            _callGate.Dispose()
        Catch ex As ObjectDisposedException
        End Try
    End Sub

End Class
