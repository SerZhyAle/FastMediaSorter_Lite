#If Not NETFRAMEWORK Then
Option Strict On
Option Explicit On

Imports System.Diagnostics
Imports System.Collections.Generic
Imports System.IO
Imports System.Runtime.InteropServices
Imports System.Text
Imports System.Threading

' The second process of APP-COMMANDS (rules 6 to 10): it decides its role from the command line
' before anything else of the viewer is loaded, answers "commands" and "version" itself, hands
' every other verb to the running copy over WM_COPYDATA with its own tag, waits for the reply file
' the request names, prints the answer to the console it was started from and exits with its code.
' With nothing running, a command that needs the viewer starts it as a process of its own and then
' does the same (0.4 item AC): this process never becomes the viewer.
' Called from MyApplication_Startup before the single-instance mutex; the mainline only.
Namespace AppCommands

    Friend Module ViewerCommandClient

        ''' <summary>"FMSC" - the dwData of a command request. The file-forward tag "FMSV" is unchanged, so
        ''' an older viewer or the x86 build answers this one with 0: DefWindowProc's answer.</summary>
        Friend Const Tag As Integer = &H464D5343

        Friend ReadOnly Property Tag_Pointer As IntPtr
            Get
                Return New IntPtr(Tag)
            End Get
        End Property

        Private Const PollMs As Integer = 20
        Private Const RetryPauseMs As Integer = 100

        Private Enum Delivery
            Delivered
            OlderCopy
            NoTarget
            NoAnswer
        End Enum

        <DllImport("user32.dll", CharSet:=CharSet.Auto)>
        Private Function SendMessageTimeout(hWnd As IntPtr, msg As Integer, wParam As IntPtr,
                                            ByRef lParam As Main_Form.COPYDATASTRUCT,
                                            flags As Integer, timeout As Integer,
                                            ByRef result As IntPtr) As IntPtr
        End Function

        <DllImport("user32.dll", SetLastError:=True)>
        Private Function AllowSetForegroundWindow(dwProcessId As Integer) As Boolean
        End Function

        <DllImport("kernel32.dll", SetLastError:=True)>
        Private Function AttachConsole(dwProcessId As Integer) As Boolean
        End Function

        <DllImport("kernel32.dll", SetLastError:=True)>
        Private Function GetStdHandle(nStdHandle As Integer) As IntPtr
        End Function

        Private Const WM_COPYDATA As Integer = &H4A
        Private Const SMTO_ABORTIFHUNG As Integer = &H2
        Private Const STD_OUTPUT_HANDLE As Integer = -11
        Private Const ATTACH_PARENT_PROCESS As Integer = -1

        ''' <summary>
        ''' True when the command line was a command and this process is done: <paramref name="exitCode"/>
        ''' is the process exit code. False when it is an ordinary launch (a path, an empty line, a frozen
        ''' spelling), and the viewer starts as before.
        ''' </summary>
        Friend Function TryRun(args As String(), ByRef exitCode As Integer) As Boolean
            exitCode = CommandExit.Done
            If Not ViewerCommandTable.IsCommandLine(args) Then Return False
            Try
                Localization.LoadFromSettings()
            Catch ex As Exception
                ' English stays; the answer still carries its code.
            End Try

            Dim manifest As CommandManifest = ViewerCommandTable.Build()
            Dim parsed As ParsedCommand = Nothing
            Dim refusal As ParseRefusal = CommandLineParser.Parse(args, manifest, parsed)
            Dim requestId As String = Guid.NewGuid().ToString("D")
            If refusal IsNot Nothing Then
                Dim json As Boolean = Array.IndexOf(args, "--json") >= 0
                exitCode = Emit(CommandResponse.ForReason(requestId, refusal.Reason, AppCommandsText.ForRefusal(refusal)), json, Nothing)
                Return True
            End If

            Dim wantsJson As Boolean = parsed.Flag("json")
            Dim resultPath As String = parsed.Value("result")

            Dim accountRefusal As ParseRefusal = Nothing
            If Not ViewerExchangeAccountCli.ValidateArguments(parsed, accountRefusal) Then
                exitCode = Emit(CommandResponse.ForReason(requestId, accountRefusal.Reason, AppCommandsText.ForRefusal(accountRefusal)),
                                wantsJson, Nothing, parsed.Spec.Name)
                Return True
            End If

            ' FMSWIN-0747 / FMSWIN-0876: a shell that device exec opened carries the mark, and setup verbs do not exist in it.
            Dim setupRefusal As ParseRefusal = Nothing
            If Not ViewerSetupCli.ValidateArguments(parsed, setupRefusal,
                    Not String.IsNullOrEmpty(Environment.GetEnvironmentVariable(DeviceVerbModel.ExecMarkVariable))) Then
                exitCode = Emit(CommandResponse.ForReason(requestId, setupRefusal.Reason, AppCommandsText.ForRefusal(setupRefusal)),
                                wantsJson, Nothing, parsed.Spec.Name)
                Return True
            End If

            Select Case parsed.Spec.Name
                Case "commands"
                    AttachOutput()
                    Console.Out.Write(If(wantsJson, manifest.ToJsonText(), manifest.ToReadableList(parsed.Flag("developer"))))
                    Console.Out.Flush()
                    exitCode = CommandExit.Done
                    Return True
                Case "version"
                    Dim data As New JsonObject()
                    data.Add("version", System.Windows.Forms.Application.ProductVersion)
                    data.Add("cliVersion", manifest.CliVersion)
                    exitCode = Emit(CommandResponse.Done(requestId, System.Windows.Forms.Application.ProductVersion, data), wantsJson, resultPath, parsed.Spec.Name)
                    Return True
                Case "stream-catalog build", "stream-catalog check"
                    ' Oneshot (rule 10): runs in this process, never touches the mutex or a window.
                    exitCode = RunStreamCatalog(parsed, requestId, wantsJson, resultPath)
                    Return True
                Case "page status"
                    exitCode = Emit(ViewerPageCommands.BuildPageStatusResponse(
                        requestId, ViewerPageCommands.ReadHtmlViewerEnabled(), HtmlRuntimeService.PlatformOutcome(),
                        Function() HtmlRuntimeService.Detect().Status), wantsJson, resultPath, parsed.Spec.Name)
                    Return True
                Case "picture info", "picture crop", "picture resize", "picture sheet", "picture compare"
                    ' Oneshot (FMSWIN-0802): runs in this process, never touches the mutex or opens a viewer window.
                    Dim picResponse As CommandResponse = PictureCliRunner.Run(parsed, requestId, Environment.CurrentDirectory)
                    exitCode = Emit(picResponse, wantsJson, If(picResponse.ExitCode = CommandExit.Done, resultPath, Nothing), parsed.Spec.Name)
                    Return True
                Case "page open"
                    Dim resolvedFolder As String = Nothing
                    If Not ViewerPageCommands.ResolveFolderArgument(Environment.CurrentDirectory, parsed.Value("in"), resolvedFolder) Then
                        exitCode = Emit(CommandResponse.ForReason(requestId, CommandReasons.BadArgument, AppCommandsText.ForRefusal(
                            New ParseRefusal With {.Reason = CommandReasons.BadArgument, .Detail = CommandLineParser.DetailBadValue, .Token = "--in"})),
                            wantsJson, Nothing, parsed.Spec.Name)
                        Return True
                    End If
                Case "open"
                    Dim explicitFiles As List(Of String) = Nothing
                    Dim hasExplicitFiles As Boolean = parsed.Options.TryGetValue("file", explicitFiles)
                    If parsed.Options.ContainsKey("target-file") AndAlso hasExplicitFiles Then
                        exitCode = Emit(CommandResponse.ForReason(requestId, CommandReasons.BadArgument, AppCommandsText.ForRefusal(
                            New ParseRefusal With {.Reason = CommandReasons.BadArgument, .Detail = CommandLineParser.DetailExtraValue})),
                            wantsJson, Nothing, parsed.Spec.Name)
                        Return True
                    End If
                    If parsed.Options.ContainsKey("target-file") Then
                        ' Item H.2: the target is read here, once, and stands in the request as the positional it replaces.
                        Dim targetFile As String = SafeFullPath(parsed.Value("target-file"))
                        If targetFile Is Nothing OrElse Not IO.File.Exists(targetFile) Then
                            exitCode = Emit(CommandResponse.ForReason(requestId, CommandReasons.TargetMissing,
                                                                      Localization.T("Файл или папка не найдены.")), wantsJson, Nothing, parsed.Spec.Name)
                            Return True
                        End If
                        Dim fromFile As String = Nothing
                        If Not CommandFiles.TryReadSecret(targetFile, fromFile) OrElse String.IsNullOrWhiteSpace(fromFile) OrElse
                           fromFile.IndexOf(ControlChars.Cr) >= 0 OrElse fromFile.IndexOf(ControlChars.Lf) >= 0 Then
                            exitCode = Emit(CommandResponse.ForReason(requestId, CommandReasons.BadArgument, AppCommandsText.ForRefusal(
                                New ParseRefusal With {.Reason = CommandReasons.BadArgument, .Detail = CommandLineParser.DetailBadValue, .Token = "--target-file"})),
                                wantsJson, Nothing, parsed.Spec.Name)
                            Return True
                        End If
                        CommandLineParser.InlineFileValue(parsed, "target-file", fromFile.Trim())
                    End If
                    If hasExplicitFiles Then
                        Dim resolvedFiles As String() = Nothing
                        Dim startIndex As Integer
                        If Not OpenTargets.TryResolveExplicitFiles(Environment.CurrentDirectory, explicitFiles,
                                                                    parsed.Value("start-file"), resolvedFiles, startIndex) Then
                            exitCode = Emit(CommandResponse.ForReason(requestId, CommandReasons.BadArgument, AppCommandsText.ForRefusal(
                                New ParseRefusal With {.Reason = CommandReasons.BadArgument, .Detail = CommandLineParser.DetailBadValue,
                                                       .Token = If(parsed.Value("start-file") Is Nothing, "--file", "--start-file")})),
                                wantsJson, Nothing, parsed.Spec.Name)
                            Return True
                        End If
                        For Each selectedPath As String In resolvedFiles
                            If IO.Directory.Exists(selectedPath) Then
                                exitCode = Emit(CommandResponse.ForReason(requestId, CommandReasons.BadArgument, AppCommandsText.ForRefusal(
                                    New ParseRefusal With {.Reason = CommandReasons.BadArgument, .Detail = CommandLineParser.DetailBadValue,
                                                           .Token = "--file"})), wantsJson, Nothing, parsed.Spec.Name)
                                Return True
                            End If
                            If Not IO.File.Exists(selectedPath) Then
                                exitCode = Emit(CommandResponse.ForReason(requestId, CommandReasons.TargetMissing,
                                                                          Localization.T("Файл или папка не найдены.")), wantsJson, Nothing, parsed.Spec.Name)
                                Return True
                            End If
                        Next
                    Else
                        If parsed.Options.ContainsKey("start-file") Then
                            exitCode = Emit(CommandResponse.ForReason(requestId, CommandReasons.BadArgument, AppCommandsText.ForRefusal(
                                New ParseRefusal With {.Reason = CommandReasons.BadArgument, .Detail = CommandLineParser.DetailBadValue,
                                                       .Token = "--start-file"})), wantsJson, Nothing, parsed.Spec.Name)
                            Return True
                        End If
                        Dim targetClass As OpenTargetClass = OpenTargets.Classify(parsed.Positionals(0))
                        If targetClass = OpenTargetClass.Internal OrElse targetClass = OpenTargetClass.Empty OrElse
                           OpenTargets.ResolveAgainst(Environment.CurrentDirectory, parsed.Positionals(0)) Is Nothing Then
                            exitCode = Emit(CommandResponse.ForReason(requestId, CommandReasons.BadArgument, AppCommandsText.ForRefusal(
                                New ParseRefusal With {.Reason = CommandReasons.BadArgument, .Detail = CommandLineParser.DetailBadValue, .Token = "target"})),
                                wantsJson, Nothing, parsed.Spec.Name)
                            Return True
                        End If
                    End If
            End Select

            Dim request As New CommandRequest With {
                .Command = parsed.Spec.Name, .WorkingDir = Environment.CurrentDirectory, .Origin = CommandOrigin.Cli,
                .RequestId = requestId, .Wait = parsed.Spec.Wait, .CallerPid = Environment.ProcessId,
                .CallerElevated = SingleInstanceProtocol.IsProcessElevated(),
                .ReplyPath = CommandFiles.ReplyPathFor(ViewerCommandTable.ReplyFolder, requestId)}
            request.Args.AddRange(parsed.RawArgs)
            If resultPath IsNot Nothing Then request.ResultPath = SafeFullPath(resultPath)

            ' Item AC: a command of cold start "start" finds a viewer or brings one up, and one bound covers the
            ' start, the wait for it and the command itself.
            Dim mayStart As Boolean = (parsed.Spec.ColdStart = "start")
            Dim deadlineMs As Long = CommandRequest.MonotonicMs() + parsed.Spec.CompletionMs()
            Dim startViewer As Func(Of Func(Of Boolean)) = ColdStartHandOff.Once(
                Function() ColdStartHandOff.StartDetached(Environment.ProcessPath, String.Empty,
                    If(parsed.Spec.Name = "open" OrElse parsed.Spec.Name = "page open", ColdStartHandOff.MarkTargetFollows, ColdStartHandOff.MarkPlain)))
            If mayStart AndAlso Not TryBringUpViewer(parsed, requestId, wantsJson, resultPath, startViewer, deadlineMs, exitCode) Then Return True

            Dim outcome As Delivery = Deliver(request)
            While mayStart AndAlso outcome = Delivery.NoTarget AndAlso CommandRequest.MonotonicMs() < deadlineMs
                ' The instance that held the claim a moment ago has gone (a quit under way). Nothing was written to
                ' it, so the request may still go to the next one.
                Thread.Sleep(RetryPauseMs)
                If Not TryBringUpViewer(parsed, requestId, wantsJson, resultPath, startViewer, deadlineMs, exitCode) Then Return True
                outcome = Deliver(request)
            End While
            Select Case outcome
                Case Delivery.NoTarget
                    Select Case parsed.Spec.ColdStart
                        Case "start"
                            ' No instance holds the claim after the start: the command failed (item AC.3).
                            exitCode = Emit(CommandResponse.ForReason(requestId, CommandReasons.OperationFailed,
                                                                      AppCommandsText.ForReason(CommandReasons.OperationFailed)), wantsJson, resultPath, parsed.Spec.Name)
                            Return True
                        Case "oneshot"
                            Select Case parsed.Spec.Name
                                Case "exchange status"
                                    exitCode = Emit(ViewerExchangeObserve.ExchangeStatusResponse(requestId, running:=False), wantsJson, resultPath, parsed.Spec.Name)
                                    Return True
                                Case "resource list"
                                    If Not CommandDispatch.IsAdmittedByRisk(parsed.Spec, False, AppCommandsSetting.IsAllowed()) Then
                                        exitCode = Emit(CommandResponse.ForReason(requestId, CommandReasons.SwitchOff,
                                                                                  AppCommandsText.ForReason(CommandReasons.SwitchOff)), wantsJson, Nothing, parsed.Spec.Name)
                                        Return True
                                    End If
                                    exitCode = Emit(ViewerExchangeObserve.ResourceListResponse(requestId), wantsJson, resultPath, parsed.Spec.Name)
                                    Return True
                                Case Else
                                    ' quit with nothing running is done (rule 17).
                                    exitCode = Emit(CommandResponse.Done(requestId, Localization.T("Приложение не было запущено.")), wantsJson, resultPath, parsed.Spec.Name)
                                    Return True
                            End Select
                        Case Else
                            exitCode = Emit(CommandResponse.ForReason(requestId, CommandReasons.NotRunning,
                                                                      AppCommandsText.ForReason(CommandReasons.NotRunning)), wantsJson, resultPath, parsed.Spec.Name)
                            Return True
                    End Select
                Case Delivery.OlderCopy
                    If parsed.Spec.Name = "show" Then ForwardLegacyShow()
                    If parsed.Spec.Name = "open" Then ForwardLegacyOpen(parsed)
                    exitCode = Emit(New CommandResponse With {.RequestId = requestId, .Status = CommandStatus.Failed,
                                                              .ExitCode = CommandExit.NotProven, .Reason = CommandReasons.Schema,
                                                              .Message = AppCommandsText.OlderCopy()}, wantsJson, Nothing, parsed.Spec.Name)
                    Return True
                Case Delivery.NoAnswer
                    exitCode = Emit(CommandResponse.ForReason(requestId, CommandReasons.Timeout,
                                                              AppCommandsText.ForReason(CommandReasons.Timeout)), wantsJson, Nothing, parsed.Spec.Name)
                    Return True
            End Select

            Dim replyMs As Integer = If(mayStart, CInt(Math.Max(0L, deadlineMs - CommandRequest.MonotonicMs())), parsed.Spec.CompletionMs())
            Dim response As CommandResponse = WaitForReply(request.ReplyPath, replyMs, requestId)
            If response Is Nothing Then
                response = CommandResponse.ForReason(requestId, CommandReasons.Timeout, AppCommandsText.ForReason(CommandReasons.Timeout))
            End If
            exitCode = Emit(response, wantsJson, If(response.ExitCode = CommandExit.Done OrElse response.Data IsNot Nothing, request.ResultPath, Nothing), parsed.Spec.Name)
            Return True
        End Function

        ''' <summary>
        ''' APP-COMMANDS 0.4 item AC, for a command of cold start <c>start</c>. True: a viewer is there to take the
        ''' request, started here as a process of its own when none was. False: <paramref name="exitCode"/> is the
        ''' answer already printed - the command is refused before anything starts (item AC.5), the viewer did not come
        ''' up, or the bound passed. A viewer that was started is never killed.
        ''' </summary>
        Private Function TryBringUpViewer(parsed As ParsedCommand, requestId As String, wantsJson As Boolean, resultPath As String,
                                          startViewer As Func(Of Func(Of Boolean)), deadlineMs As Long, ByRef exitCode As Integer) As Boolean
            If ColdStartHandOff.Observe(Main_Form.app_Mutex_Name) = InstanceState.None Then
                Dim refused As CommandResponse = RefusalWithoutStart(parsed, requestId)
                If refused IsNot Nothing Then
                    exitCode = Emit(refused, wantsJson, resultPath, parsed.Spec.Name)
                    Return False
                End If
            End If
            Select Case ColdStartHandOff.EnsureListening(Main_Form.app_Mutex_Name, startViewer, deadlineMs)
                Case HandOffResult.TimedOut
                    exitCode = Emit(CommandResponse.ForReason(requestId, CommandReasons.Timeout,
                                                              AppCommandsText.ForReason(CommandReasons.Timeout)), wantsJson, Nothing, parsed.Spec.Name)
                    Return False
                Case HandOffResult.StartFailed
                    exitCode = Emit(CommandResponse.ForReason(requestId, CommandReasons.OperationFailed,
                                                              AppCommandsText.ForReason(CommandReasons.OperationFailed)), wantsJson, resultPath, parsed.Spec.Name)
                    Return False
            End Select
            Return True
        End Function

        ''' <summary>What a command that would only be refused answers without starting the viewer for it: the setting
        ''' of rule 13 is off, or the file it names is not there. Nothing when the viewer is to be started.</summary>
        Private Function RefusalWithoutStart(parsed As ParsedCommand, requestId As String) As CommandResponse
            If parsed.Spec.Name = "page open" Then
                Dim availabilityRefusal As CommandResponse = ViewerPageCommands.RefusalForAvailability(
                    requestId, ViewerPageCommands.ReadHtmlViewerEnabled(), HtmlRuntimeService.PlatformOutcome(),
                    Function() HtmlRuntimeService.Detect().Status)
                If availabilityRefusal IsNot Nothing Then Return availabilityRefusal
                Dim resolvedFolder As String = Nothing
                If Not ViewerPageCommands.ResolveFolderArgument(Environment.CurrentDirectory, parsed.Value("in"), resolvedFolder) Then
                    Return CommandResponse.ForReason(requestId, CommandReasons.BadArgument, AppCommandsText.ForRefusal(
                        New ParseRefusal With {.Reason = CommandReasons.BadArgument, .Detail = CommandLineParser.DetailBadValue, .Token = "--in"}))
                End If
                Dim result As DocHtmlResult = DocHtmlResultReader.ReadStandaloneOutputDirectory(resolvedFolder)
                Return ViewerPageCommands.RefusalForResult(requestId, result)
            End If
            If parsed.Spec.Name = ViewerExchangeAccountCli.SignInVerb OrElse parsed.Spec.Name = ViewerExchangeAccountCli.SignOutVerb Then
                If Not CommandDispatch.IsAdmittedByRisk(parsed.Spec, False, AppCommandsSetting.IsAllowed()) Then
                    Return CommandResponse.ForReason(requestId, CommandReasons.SwitchOff, AppCommandsText.ForReason(CommandReasons.SwitchOff))
                End If
                If parsed.Spec.Name = ViewerExchangeAccountCli.SignInVerb Then
                    If Not IO.File.Exists(SafeFullPath(parsed.Value("secret-file"))) Then
                        Return CommandResponse.ForReason(requestId, CommandReasons.TargetMissing,
                            AppCommandsText.ForRefusal(New ParseRefusal With {.Reason = CommandReasons.BadArgument,
                                                                              .Detail = CommandLineParser.DetailBadValue, .Token = "--secret-file"}))
                    End If
                    If parsed.Has("connection-file") AndAlso Not IO.File.Exists(SafeFullPath(parsed.Value("connection-file"))) Then
                        Return CommandResponse.ForReason(requestId, CommandReasons.TargetMissing,
                            AppCommandsText.ForRefusal(New ParseRefusal With {.Reason = CommandReasons.BadArgument,
                                                                              .Detail = CommandLineParser.DetailBadValue, .Token = "--connection-file"}))
                    End If
                    If parsed.Has("invitation-word-file") AndAlso Not IO.File.Exists(SafeFullPath(parsed.Value("invitation-word-file"))) Then
                        Return CommandResponse.ForReason(requestId, CommandReasons.TargetMissing,
                            AppCommandsText.ForRefusal(New ParseRefusal With {.Reason = CommandReasons.BadArgument,
                                                                              .Detail = CommandLineParser.DetailBadValue, .Token = "--invitation-word-file"}))
                    End If
                End If
                Return Nothing
            End If
            If parsed.Spec.Name <> "phone-code receive" Then Return Nothing
            If Not CommandDispatch.IsAdmittedByRisk(parsed.Spec, False, AppCommandsSetting.IsAllowed()) Then
                Return CommandResponse.ForReason(requestId, CommandReasons.SwitchOff, AppCommandsText.ForReason(CommandReasons.SwitchOff))
            End If
            If Not IO.File.Exists(SafeFullPath(parsed.Value("secret-file"))) Then
                Return CommandResponse.ForReason(requestId, CommandReasons.TargetMissing, Localization.T("Файл или папка не найдены."))
            End If
            Return Nothing
        End Function

        ''' <summary>
        ''' <c>stream-catalog build</c> and <c>check</c> (L0317): the same producer and validator as the shipped switch
        ''' spellings, with the table of rule 11 for the exit code. Developer verbs this process does itself (items C, D
        ''' and Z): the setting of rule 13 holds neither the verbs nor the shipped spellings.
        ''' </summary>
        Private Function RunStreamCatalog(parsed As ParsedCommand, requestId As String, wantsJson As Boolean, resultPath As String) As Integer
            ' The producer prints its report as it always did: to the console this process was started from.
            AttachOutput()
            Dim run As Streams.StreamCatalogRunResult
            Dim isBuild As Boolean = (parsed.Spec.Name = "stream-catalog build")
            Try
                If isBuild Then
                    run = Streams.StreamCatalogCli.BuildCore(parsed.Positionals(0), parsed.Value("out"), parsed.Flag("force"), parsed.Flag("overwrite"))
                Else
                    run = Streams.StreamCatalogCli.CheckCore(parsed.Positionals(0))
                End If
            Catch ex As Exception
                AppFileLogger.LogException("App command: stream-catalog", ex)
                Return Emit(New CommandResponse With {.RequestId = requestId, .Status = CommandStatus.Failed,
                                                      .ExitCode = CommandExit.Failed, .Message = Localization.T("Команда не выполнена.")},
                            wantsJson, Nothing, parsed.Spec.Name)
            End Try

            Dim response As CommandResponse
            Select Case run.ExitCode
                Case Streams.StreamCatalogCli.ExitPass
                    Dim data As New JsonObject()
                    If isBuild Then
                        data.Add("rows", run.Rows)
                        data.Add("passed", run.Passed)
                        response = CommandResponse.Done(requestId, Localization.TF("Каталог собран: {0}. Строк: {1}.", run.OutputPath, run.Rows), data)
                    Else
                        data.Add("passed", run.Passed)
                        data.Add("failedChecks", run.FailedChecks)
                        response = CommandResponse.Done(requestId, Localization.TF("Проверка каталога пройдена: {0}.", run.OutputPath), data)
                    End If
                Case Streams.StreamCatalogCli.ExitInputMissing
                    response = CommandResponse.ForReason(requestId, CommandReasons.TargetMissing, Localization.T("Файл или папка не найдены."))
                Case Else
                    If isBuild AndAlso run.Detail = CommandReasons.Exists Then
                        ' Item V.3: the archive is there and --overwrite is absent.
                        response = CommandResponse.ForReason(requestId, CommandReasons.Exists, AppCommandsText.ForReason(CommandReasons.Exists))
                    Else
                        response = New CommandResponse With {.RequestId = requestId, .Status = CommandStatus.Failed, .ExitCode = CommandExit.Failed,
                            .Message = If(isBuild, Localization.TF("Каталог не собран: {0}", run.Detail),
                                          Localization.TF("Проверка каталога не пройдена, нарушений: {0}.", run.FailedChecks))}
                    End If
            End Select
            Return Emit(response, wantsJson, If(response.ExitCode = CommandExit.Done, resultPath, Nothing), parsed.Spec.Name)
        End Function

        Private Function SafeFullPath(path As String) As String
            Try
                Return IO.Path.GetFullPath(path)
            Catch ex As Exception
                Return path
            End Try
        End Function

        ''' <summary>Rule 8: the delivery bound is one second for the whole attempt, every send inside it.</summary>
        Private Function Deliver(request As CommandRequest) As Delivery
            Dim payload As Byte() = Nothing
            Dim refusal As PayloadRefusal
            Dim watch As Stopwatch = Stopwatch.StartNew()
            ' Item Y.1: the issue time of this attempt, so a viewer that takes it past the bound does not run it.
            request.IssuedAtMs = CommandRequest.MonotonicMs()
            If Not CopyDataTransport.TryEncode(request.ToLine(), payload, refusal) Then Return Delivery.NoAnswer
            Dim sawViewer As Boolean = False
            Dim sawZero As Boolean = False
            Do
                Dim remaining As Integer = CommandBounds.DeliveryMs - CInt(watch.ElapsedMilliseconds)
                If remaining <= 0 Then Exit Do
                Dim targets As List(Of ViewerProcessTarget) = My.MyApplication.GetRunningViewerTargets(Environment.ProcessId)
                If targets.Count = 0 Then
                    If Not sawViewer Then Return Delivery.NoTarget
                Else
                    sawViewer = True
                End If
                For Each target As ViewerProcessTarget In targets
                    Dim windowHandles As List(Of IntPtr) = ViewerProcessDiscovery.CandidateHandles(target)
                    Try
                        AllowSetForegroundWindow(target.Pid)
                    Catch ex As Exception
                    End Try
                    For Each handle As IntPtr In windowHandles
                        remaining = CommandBounds.DeliveryMs - CInt(watch.ElapsedMilliseconds)
                        If remaining <= 0 Then Exit For
                        Dim answer As Integer = SendOnce(handle, payload, remaining)
                        If answer = 1 Then Return Delivery.Delivered
                        If answer = CommandBounds.LateAnswer Then Return Delivery.NoAnswer
                        If answer = 0 Then sawZero = True
                    Next
                Next
                Thread.Sleep(50)
            Loop
            If Not sawViewer Then Return Delivery.NoTarget
            Return If(sawZero, Delivery.OlderCopy, Delivery.NoAnswer)
        End Function

        ''' <summary>1 = taken by a viewer that knows the tag, 0 = answered by something that does not,
        ''' <c>CommandBounds.LateAnswer</c> = taken too late to run, -1 = no answer.</summary>
        Private Function SendOnce(handle As IntPtr, payload As Byte(), timeoutMs As Integer) As Integer
            Dim ptr As IntPtr = Marshal.AllocHGlobal(payload.Length + 1)
            Try
                Marshal.Copy(payload, 0, ptr, payload.Length)
                Marshal.WriteByte(ptr, payload.Length, 0)
                Dim cds As New Main_Form.COPYDATASTRUCT()
                cds.dwData = Tag_Pointer
                cds.cbData = payload.Length
                cds.lpData = ptr
                Dim result As IntPtr = IntPtr.Zero
                Dim sent As Boolean = SendMessageTimeout(handle, WM_COPYDATA, IntPtr.Zero, cds, SMTO_ABORTIFHUNG, timeoutMs, result) <> IntPtr.Zero
                If Not sent Then Return -1
                If result.ToInt64() = CommandBounds.LateAnswer Then Return CommandBounds.LateAnswer
                Return If(result.ToInt64() = 1, 1, 0)
            Catch ex As Exception
                Return -1
            Finally
                Marshal.FreeHGlobal(ptr)
            End Try
        End Function

        ''' <summary>Rule 2 kept for an older running copy: <c>show</c> still brings its window back over the
        ''' old transport, and the answer still says it must be restarted (exit 2).</summary>
        Private Sub ForwardLegacyShow()
            Try
                Dim payload As Byte() = Nothing
                Dim refusal As PayloadRefusal
                If CopyDataTransport.TryEncode(Main_Form.Show_Window_Command, payload, refusal) Then
                    My.MyApplication.TryForwardOnce(payload, Environment.ProcessId, CommandBounds.DeliveryMs)
                End If
            Catch ex As Exception
                AppFileLogger.LogException("App command: show to an older copy", ex)
            End Try
        End Sub

        ''' <summary>Rule 2 kept for an older running copy, as for <c>show</c>: the target goes out in the spelling the older copy
        ''' reads (the path, and its shipped switch after it), resolved against this caller's working folder. The answer still
        ''' says it must be restarted (exit 2); a target that is no path is never forwarded.</summary>
        Private Sub ForwardLegacyOpen(parsed As ParsedCommand)
            Try
                Dim full As String = OpenTargets.ResolveAgainst(Environment.CurrentDirectory, parsed.Positionals(0))
                If full Is Nothing Then Return
                Dim payload As Byte() = Nothing
                Dim refusal As PayloadRefusal
                If CopyDataTransport.TryEncode(OpenTargets.ToLegacyArgument(full, parsed.Flag("no-back")), payload, refusal) Then
                    My.MyApplication.TryForwardOnce(payload, Environment.ProcessId, CommandBounds.DeliveryMs)
                End If
            Catch ex As Exception
                AppFileLogger.LogException("App command: open to an older copy", ex)
            End Try
        End Sub

        ''' <summary>The answer in the reply file. An answer whose <c>requestId</c> is empty or is not this request's
        ''' (APP-COMMANDS 0.2 item I.3: the receiver could not read the line) is unreadable here: exit 2, never the
        ''' answer's own code.</summary>
        Private Function WaitForReply(replyPath As String, completionMs As Integer, requestId As String) As CommandResponse
            Dim watch As Stopwatch = Stopwatch.StartNew()
            Try
                While watch.ElapsedMilliseconds < completionMs
                    If File.Exists(replyPath) Then
                        Try
                            Dim text As String = File.ReadAllText(replyPath, Encoding.UTF8)
                            Dim response As CommandResponse = Nothing
                            If CommandResponse.TryParse(text, response) Then
                                If response.IsAnswerTo(requestId) Then Return response
                                Return CommandResponse.ForReason(requestId, CommandReasons.Schema, AppCommandsText.ForReason(CommandReasons.Schema))
                            End If
                        Catch ex As IOException
                            ' Being moved into place this instant; the next look reads it whole.
                        End Try
                    End If
                    Thread.Sleep(PollMs)
                End While
                Return Nothing
            Finally
                Try
                    If File.Exists(replyPath) Then File.Delete(replyPath)
                Catch ex As Exception
                End Try
            End Try
        End Function

        ''' <summary>Rule 9: the sentence (or with --json the response line) on standard output, the data into
        ''' --result, and the exit code of the answer.</summary>
        Private Function Emit(response As CommandResponse, json As Boolean, resultPath As String, Optional command As String = Nothing) As Integer
            If String.IsNullOrEmpty(response.Command) AndAlso Not String.IsNullOrEmpty(command) Then
                response.Command = command
            End If
            If resultPath IsNot Nothing Then
                Try
                    CommandFiles.WriteResult(SafeFullPath(resultPath), response.Data)
                Catch ex As Exception
                    response = New CommandResponse With {.RequestId = response.RequestId, .Command = response.Command,
                                                         .Status = CommandStatus.Failed, .ExitCode = CommandExit.Failed,
                                                         .Message = Localization.T("Не удалось записать файл результата.")}
                End Try
            End If
            AttachOutput()
            Try
                If json Then
                    Console.Out.Write(response.ToLine() & ControlChars.Lf)
                ElseIf Not String.IsNullOrEmpty(response.Message) Then
                    Console.Out.Write(response.Message & Environment.NewLine)
                End If
                Console.Out.Flush()
            Catch ex As IOException
                ' No console and nothing redirected: the exit code is the answer.
            End Try
            Return response.ExitCode
        End Function

        Private attached As Boolean

        ''' <summary>A window program has no console of its own: use a redirected standard output when there
        ''' is one, otherwise the console of the process that started us (rule 9).</summary>
        Private Sub AttachOutput()
            If attached Then Return
            attached = True
            Try
                Dim handle As IntPtr = GetStdHandle(STD_OUTPUT_HANDLE)
                If handle = IntPtr.Zero OrElse handle = New IntPtr(-1) Then
                    ' The parent's console keeps its own code page: it is not ours to change.
                    AttachConsole(ATTACH_PARENT_PROCESS)
                Else
                    ' Redirected into a file or a pipe: UTF-8, as every file of this profile.
                    Console.OutputEncoding = New UTF8Encoding(False)
                End If
            Catch ex As Exception
            End Try
        End Sub

    End Module

End Namespace
#End If
