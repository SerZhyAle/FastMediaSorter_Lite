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
''' Prepared process invocation handed to an <see cref="IFileEngineProcessTransport"/>.
''' </summary>
Public NotInheritable Class FileEngineProcessRequest
    Public Property ExePath As String = ""
    Public Property Arguments As IReadOnlyList(Of String) = Array.Empty(Of String)()
    Public Property EnvironmentVariables As IReadOnlyDictionary(Of String, String) = New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)
    Public Property WorkingDirectory As String = ""
    Public Property EventsFilePath As String = ""
    Public Property StopFilePath As String = ""
    Public Property StopGraceMs As Integer = FileEngineTierARunner.DefaultStopGraceMs
    Public Property PollIntervalMs As Integer = 100
    Public Property OnEvent As Action(Of FileEngineEvent)
End Class

''' <summary>
''' Raw process result returned by an <see cref="IFileEngineProcessTransport"/>.
''' </summary>
Public NotInheritable Class FileEngineProcessOutput
    Public Property Started As Boolean
    Public Property BlockedOrQuarantined As Boolean
    Public Property FailureToken As String = ""
    Public Property ExitCode As Integer = -1
    Public Property StandardOutput As String = ""
    Public Property StandardError As String = ""
    Public Property Events As IReadOnlyList(Of FileEngineEvent) = Array.Empty(Of FileEngineEvent)()
    Public Property StopRequested As Boolean
    Public Property TerminatedByJobObject As Boolean
    Public Property MutatedBeforeCrash As Boolean
End Class

''' <summary>
''' Injectable Tier A process transport seam for unit testing.
''' </summary>
Public Interface IFileEngineProcessTransport
    Function Execute(request As FileEngineProcessRequest, cancellationToken As CancellationToken) As FileEngineProcessOutput
End Interface

''' <summary>
''' Default Tier A one-shot CLI process transport (WINDOWS-FILE-ENGINE v0.1 rules 8 and 13):
''' UseShellExecute=False, CreateNoWindow=True, safe argv/quoting, stdin closed,
''' attached Windows Job Object (JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE), --events tailer,
''' and --stop-file graceful cancellation followed by bounded Job Object termination.
''' </summary>
Public NotInheritable Class DefaultFileEngineProcessTransport
    Implements IFileEngineProcessTransport

    Private Const Win32AccessDenied As Integer = 5
    Private Const Win32BadExeFormat As Integer = 193
    Private Const Win32VirusInfected As Integer = 225
    Private Const Win32BlockedByGroupPolicy As Integer = 1260

    Public Function Execute(request As FileEngineProcessRequest, cancellationToken As CancellationToken) As FileEngineProcessOutput Implements IFileEngineProcessTransport.Execute
        If request Is Nothing Then Throw New ArgumentNullException(NameOf(request))

        Dim normalizedExe As String = FileEnginePaths.NormalizePath(request.ExePath)
        If normalizedExe.Length = 0 OrElse Not File.Exists(normalizedExe) Then
            Return New FileEngineProcessOutput With {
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
        Dim createdStopFile As Boolean = False
        Dim stopPath As String = If(request.StopFilePath, "").Trim()
        Dim tailer As FileEngineEventTailer =
            If(Not String.IsNullOrWhiteSpace(request.EventsFilePath),
               New FileEngineEventTailer(request.EventsFilePath),
               Nothing)

        Try
            FileEngineJobObject.TryCreateKillOnClose(job)

            Dim child As Process
            Try
                child = Process.Start(info)
            Catch ex As Win32Exception
                Dim blocked As Boolean = ex.NativeErrorCode = Win32AccessDenied OrElse
                                         ex.NativeErrorCode = Win32VirusInfected OrElse
                                         ex.NativeErrorCode = Win32BlockedByGroupPolicy OrElse
                                         ex.NativeErrorCode = Win32BadExeFormat
                Return New FileEngineProcessOutput With {
                    .Started = False,
                    .BlockedOrQuarantined = blocked,
                    .FailureToken = If(blocked,
                                       "blocked-win32-" & ex.NativeErrorCode.ToString(CultureInfo.InvariantCulture),
                                       "start-win32-" & ex.NativeErrorCode.ToString(CultureInfo.InvariantCulture))
                }
            Catch ex As UnauthorizedAccessException
                Return New FileEngineProcessOutput With {
                    .Started = False,
                    .BlockedOrQuarantined = True,
                    .FailureToken = "access-denied"
                }
            Catch ex As Exception When TypeOf ex Is FileNotFoundException OrElse
                                       TypeOf ex Is InvalidOperationException OrElse
                                       TypeOf ex Is IOException
                Return New FileEngineProcessOutput With {
                    .Started = False,
                    .FailureToken = "start-failed"
                }
            End Try

            If child Is Nothing Then
                Return New FileEngineProcessOutput With {
                    .Started = False,
                    .FailureToken = "null-process"
                }
            End If

            Using child
                If job IsNot Nothing Then
                    job.TryAssignProcess(child)
                End If

                Try
                    child.StandardInput.Close()
                Catch ex As IOException
                Catch ex As InvalidOperationException
                End Try

                Dim stdoutTask As Task(Of String) = child.StandardOutput.ReadToEndAsync()
                Dim stderrTask As Task(Of String) = child.StandardError.ReadToEndAsync()

                Dim stopRequested As Boolean = False
                Dim terminatedByJob As Boolean = False
                Dim pollMs As Integer = If(request.PollIntervalMs > 0, request.PollIntervalMs, 100)
                Dim graceMs As Integer = If(request.StopGraceMs > 0, request.StopGraceMs, FileEngineTierARunner.DefaultStopGraceMs)
                Dim cancelTimer As Stopwatch = Nothing

                While Not child.WaitForExit(pollMs)
                    If tailer IsNot Nothing Then
                        tailer.Poll(request.OnEvent)
                    End If

                    If cancellationToken.IsCancellationRequested AndAlso Not stopRequested Then
                        stopRequested = True
                        createdStopFile = TryCreateStopFile(stopPath)
                        cancelTimer = Stopwatch.StartNew()
                    End If

                    If stopRequested AndAlso cancelTimer IsNot Nothing AndAlso cancelTimer.ElapsedMilliseconds >= CLng(graceMs) Then
                        If job IsNot Nothing AndAlso job.TryTerminate(16UI) Then
                            terminatedByJob = True
                        Else
                            Try
#If NETFRAMEWORK Then
                                child.Kill()
#Else
                                child.Kill(entireProcessTree:=True)
#End If
                                terminatedByJob = True
                            Catch ex As InvalidOperationException
                            Catch ex As Win32Exception
                            End Try
                        End If
                        Exit While
                    End If
                End While

                If terminatedByJob Then
                    child.WaitForExit(2000)
                End If

                If tailer IsNot Nothing Then
                    tailer.Poll(request.OnEvent)
                End If

                Dim stdoutText As String = ""
                Dim stderrText As String = ""
                Try
                    If stdoutTask.Wait(1000) Then stdoutText = If(stdoutTask.Result, "")
                Catch ex As AggregateException
                End Try
                Try
                    If stderrTask.Wait(500) Then stderrText = If(stderrTask.Result, "")
                Catch ex As AggregateException
                End Try

                Dim exitCode As Integer = 16
                Try
                    exitCode = child.ExitCode
                Catch ex As InvalidOperationException
                    exitCode = If(terminatedByJob, 16, -1)
                End Try

                Return New FileEngineProcessOutput With {
                    .Started = True,
                    .ExitCode = exitCode,
                    .StandardOutput = stdoutText,
                    .StandardError = stderrText,
                    .Events = If(tailer IsNot Nothing, tailer.Events, Array.Empty(Of FileEngineEvent)()),
                    .StopRequested = stopRequested,
                    .TerminatedByJobObject = terminatedByJob
                }
            End Using
        Finally
            If job IsNot Nothing Then
                job.Dispose()
            End If
            If createdStopFile AndAlso stopPath.Length > 0 Then
                Try
                    If File.Exists(stopPath) Then File.Delete(stopPath)
                Catch ex As IOException
                Catch ex As UnauthorizedAccessException
                End Try
            End If
        End Try
    End Function

    Private Shared Function TryCreateStopFile(stopPath As String) As Boolean
        If String.IsNullOrWhiteSpace(stopPath) Then Return False
        Try
            Dim normalized As String = FileEnginePaths.NormalizePath(stopPath)
            If normalized.Length = 0 Then Return False
            Dim dir As String = Path.GetDirectoryName(normalized)
            If Not String.IsNullOrEmpty(dir) AndAlso Not Directory.Exists(dir) Then
                Directory.CreateDirectory(dir)
            End If
            If File.Exists(normalized) Then Return False
            Using fs As New FileStream(normalized, FileMode.CreateNew, FileAccess.Write, FileShare.ReadWrite Or FileShare.Delete)
                ' Empty stop marker; only presence matters per CLI-EVENT-STREAM 0.27 rule 14.
            End Using
            Return True
        Catch ex As IOException
            Return False
        Catch ex As UnauthorizedAccessException
            Return False
        End Try
    End Function

End Class

''' <summary>
''' Options for one Tier A FileDO operation run.
''' </summary>
Public NotInheritable Class FileEngineRunOptions
    Public Property OperationName As String = ""
    Public Property Arguments As IReadOnlyList(Of String) = Array.Empty(Of String)()
    Public Property RequiredOptions As IReadOnlyList(Of String)
    Public Property DiscoveryOptions As FileEngineDiscoveryOptions
    Public Property Isolation As FileEngineIsolationOptions
    Public Property WorkingDirectory As String = ""
    Public Property EventsFilePath As String = ""
    Public Property StopFilePath As String = ""
    Public Property StopGraceMs As Integer = FileEngineTierARunner.DefaultStopGraceMs
    Public Property PollIntervalMs As Integer = 100
    Public Property ExtraEnvironment As IDictionary(Of String, String)
    Public Property OnEvent As Action(Of FileEngineEvent)
    Public Property EnsureJsonFlag As Boolean = True

    ''' <summary>The host saw the source just before the call (WINDOWS-FILE-ENGINE v0.3 rule 16).</summary>
    Public Property SourceSeen As Boolean

    ''' <summary>Test seam for the Controlled Folder Access block mode; Nothing reads the registry.</summary>
    Public Property ControlledFolderAccessProbe As Func(Of Boolean)
End Class

''' <summary>
''' Tier A one-shot CLI runner implementing WINDOWS-FILE-ENGINE v0.1 rules 6, 8, and 13-18.
''' </summary>
Public NotInheritable Class FileEngineTierARunner

    Public Const DefaultStopGraceMs As Integer = 5000

    Private ReadOnly _discovery As FileEngineDiscovery
    Private ReadOnly _transport As IFileEngineProcessTransport

    Public Sub New(
        Optional discovery As FileEngineDiscovery = Nothing,
        Optional transport As IFileEngineProcessTransport = Nothing)
        _discovery = If(discovery, New FileEngineDiscovery())
        _transport = If(transport, New DefaultFileEngineProcessTransport())
    End Sub

    Public Function Run(
        options As FileEngineRunOptions,
        Optional cancellationToken As CancellationToken = Nothing) As FileEngineExecutionResult

        If options Is Nothing Then Throw New ArgumentNullException(NameOf(options))

        Dim discOpts As FileEngineDiscoveryOptions = options.DiscoveryOptions
        If discOpts Is Nothing Then
            discOpts = New FileEngineDiscoveryOptions With {
                .RequiredOperation = options.OperationName,
                .RequiredOptions = options.RequiredOptions
            }
        ElseIf String.IsNullOrWhiteSpace(discOpts.RequiredOperation) AndAlso Not String.IsNullOrWhiteSpace(options.OperationName) Then
            discOpts = New FileEngineDiscoveryOptions With {
                .AppEnvPrefix = discOpts.AppEnvPrefix,
                .MinCliVersion = discOpts.MinCliVersion,
                .RealAppDirectory = discOpts.RealAppDirectory,
                .RequiredOperation = options.OperationName,
                .RequiredOptions = If(discOpts.RequiredOptions, options.RequiredOptions),
                .ProbeTimeoutMs = discOpts.ProbeTimeoutMs
            }
        End If

        Dim resolved As FileEngineDiscoveryResult = _discovery.Resolve(discOpts)
        If Not resolved.Resolved Then
            Return FileEngineFallbackPolicy.CreateFallbackResult(
                resolved.FallbackKind,
                resolved.DiagnosticToken,
                options.OperationName,
                cancellationToken.IsCancellationRequested)
        End If

        Return RunWithResolvedEngine(resolved.ExePath, resolved.Manifest, options, cancellationToken)
    End Function

    Public Function RunWithResolvedEngine(
        exePath As String,
        manifest As FileEngineManifest,
        options As FileEngineRunOptions,
        Optional cancellationToken As CancellationToken = Nothing) As FileEngineExecutionResult

        If options Is Nothing Then Throw New ArgumentNullException(NameOf(options))
        If String.IsNullOrWhiteSpace(exePath) Then
            Return FileEngineFallbackPolicy.CreateFallbackResult(
                FileEngineFallbackKind.MissingExecutable,
                "missing-exe",
                options.OperationName,
                cancellationToken.IsCancellationRequested)
        End If

        Dim plan As FileEngineLaunchPlan = FileEngineIsolation.BuildLaunchPlan(
            options.OperationName,
            options.Arguments,
            manifest,
            options.Isolation,
            options.EventsFilePath,
            options.StopFilePath,
            options.ExtraEnvironment,
            options.EnsureJsonFlag)

        Dim req As New FileEngineProcessRequest With {
            .ExePath = exePath,
            .Arguments = plan.Arguments,
            .EnvironmentVariables = plan.EnvironmentVariables,
            .WorkingDirectory = options.WorkingDirectory,
            .EventsFilePath = options.EventsFilePath,
            .StopFilePath = options.StopFilePath,
            .StopGraceMs = If(options.StopGraceMs > 0, options.StopGraceMs, DefaultStopGraceMs),
            .PollIntervalMs = If(options.PollIntervalMs > 0, options.PollIntervalMs, 100),
            .OnEvent = options.OnEvent
        }

        Dim output As FileEngineProcessOutput = _transport.Execute(req, cancellationToken)
        If output Is Nothing Then
            Return FileEngineFallbackPolicy.CreateFallbackResult(
                FileEngineFallbackKind.StartFailed,
                "null-transport-output",
                options.OperationName,
                cancellationToken.IsCancellationRequested)
        End If

        If Not output.Started Then
            Dim kind As FileEngineFallbackKind = If(output.BlockedOrQuarantined,
                                                    FileEngineFallbackKind.BlockedOrQuarantined,
                                                    FileEngineFallbackKind.StartFailed)
            Return FileEngineFallbackPolicy.CreateFallbackResult(
                kind,
                If(String.IsNullOrWhiteSpace(output.FailureToken), kind.ToString(), output.FailureToken),
                options.OperationName,
                output.StopRequested)
        End If

        Dim classified As FileEngineExecutionResult = FileEngineFallbackPolicy.ClassifyOutcome(
            output.ExitCode,
            output.StandardOutput,
            output.Events,
            output.StopRequested,
            output.MutatedBeforeCrash,
            FileEngineFallbackKind.None,
            options.OperationName)
        classified.TerminatedByJobObject = output.TerminatedByJobObject
        Return FileEngineControlledFolderAccess.Apply(classified, options)
    End Function

    ''' <summary>
    ''' Executes undo &lt;runId&gt; --json against the same isolated FILEDO_STATE_DIR
    ''' (WINDOWS-FILE-ENGINE v0.1 rule 15).
    ''' </summary>
    Public Function Undo(
        runId As Long,
        isolation As FileEngineIsolationOptions,
        Optional cancellationToken As CancellationToken = Nothing,
        Optional discoveryOptions As FileEngineDiscoveryOptions = Nothing) As FileEngineUndoResult

        If runId <= 0L Then
            Return New FileEngineUndoResult With {
                .RunId = runId,
                .Outcome = FileEngineUndoOutcomeKind.FallbackRequired,
                .FallbackKind = FileEngineFallbackKind.UnsupportedVerbOrOption,
                .ShouldFallback = True,
                .DiagnosticToken = "invalid-run-id"
            }
        End If

        Dim opts As New FileEngineRunOptions With {
            .OperationName = "undo",
            .Arguments = New String() {"undo", runId.ToString(CultureInfo.InvariantCulture)},
            .Isolation = isolation,
            .DiscoveryOptions = discoveryOptions,
            .EnsureJsonFlag = True
        }
        Dim execResult As FileEngineExecutionResult = Run(opts, cancellationToken)
        Return FileEngineFallbackPolicy.ClassifyUndoResult(runId, execResult)
    End Function

    ''' <summary>
    ''' Non-elevated helper invoking filedo holders &lt;targetPath&gt; [--max-files N] --json
    ''' to inspect holding processes after a file-in-use outcome (WINDOWS-FILE-ENGINE v0.1 rule 14).
    ''' </summary>
    Public Function LookupHolders(
        targetPath As String,
        Optional maxFiles As Integer = 0,
        Optional isolation As FileEngineIsolationOptions = Nothing,
        Optional cancellationToken As CancellationToken = Nothing,
        Optional discoveryOptions As FileEngineDiscoveryOptions = Nothing) As FileEngineHoldersResult

        If String.IsNullOrWhiteSpace(targetPath) Then
            Return New FileEngineHoldersResult With {
                .Succeeded = False,
                .ShouldFallback = True,
                .FallbackKind = FileEngineFallbackKind.UnsupportedVerbOrOption,
                .DiagnosticToken = "missing-target"
            }
        End If

        Dim args As New List(Of String)(4) From {"holders", targetPath}
        If maxFiles > 0 Then
            args.Add("--max-files")
            args.Add(maxFiles.ToString(CultureInfo.InvariantCulture))
        End If

        Dim opts As New FileEngineRunOptions With {
            .OperationName = "holders",
            .Arguments = args,
            .Isolation = isolation,
            .DiscoveryOptions = discoveryOptions,
            .EnsureJsonFlag = True
        }
        Dim execResult As FileEngineExecutionResult = Run(opts, cancellationToken)
        Return FileEngineFallbackPolicy.ParseHoldersResult(execResult)
    End Function

End Class
