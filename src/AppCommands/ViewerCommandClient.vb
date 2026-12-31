#If Not NETFRAMEWORK Then
Option Strict On
Option Explicit On

Imports System.Diagnostics
Imports System.Collections.Generic
Imports System.IO
Imports System.Runtime.InteropServices
Imports System.Text
Imports System.Threading
Imports Sza.AppCommandsKit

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
            TooLarge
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
        Private Const STD_ERROR_HANDLE As Integer = -12
        Private Const ATTACH_PARENT_PROCESS As Integer = -1

        ''' <summary>
        ''' True when the command line was a command and this process is done: <paramref name="exitCode"/>
        ''' is the process exit code. False when it is an ordinary launch (a path, an empty line, a frozen
        ''' spelling), and the viewer starts as before.
        ''' </summary>
        Friend Function TryRun(args As String(), ByRef exitCode As Integer) As Boolean
            exitCode = AppExitCode.Done
            If Not ViewerCommandTable.IsCommandLine(args) Then Return False
            Try
                Localization.LoadFromSettings()
            Catch ex As Exception
                ' English stays; the answer still carries its code.
            End Try

            Dim manifest As AppCommandManifest = ViewerCommandTable.Build()
            Dim parseResult As AppCommandParseResult = AppCommandParser.Parse(manifest, args, AppCommandsProtocol.FmsParseOptions)
            Dim requestId As String = Guid.NewGuid().ToString("D")
            Dim refusal As AppCommandRefusal = If(parseResult.IsRefused, parseResult.Refusal,
                If(Not parseResult.IsParsed, AppCommandRefusal.ForHost(AppCommandReason.UnknownVerb, AppCommandsProtocol.DetailUnknownVerb, Nothing, Nothing, AppExitCode.Usage), Nothing))
            If refusal IsNot Nothing Then
                Dim json As Boolean = Array.IndexOf(args, "--json") >= 0
                exitCode = Emit(AppCommandsProtocol.ReasonResponse(requestId, refusal.Reason, AppCommandsText.ForRefusal(refusal)), json, Nothing)
                Return True
            End If
            Dim parsed As AppParsedCommand = parseResult.Parsed

            Dim wantsJson As Boolean = parsed.Flag("json")
            Dim resultPath As String = parsed.Value("result")

            Dim fromRemoteShell As Boolean = Not String.IsNullOrEmpty(Environment.GetEnvironmentVariable(DeviceVerbModel.ExecMarkVariable))
            Dim accountRefusal As AppCommandRefusal = Nothing
            If Not ViewerExchangeAccountCli.ValidateArguments(parsed, accountRefusal, fromRemoteShell) Then
                exitCode = Emit(AppCommandsProtocol.ReasonResponse(requestId, accountRefusal.Reason, AppCommandsText.ForRefusal(accountRefusal)),
                                wantsJson, Nothing, parsed.Command.Name)
                Return True
            End If

            ' FMSWIN-0747 / FMSWIN-0876: a shell that device exec opened carries the mark, and setup verbs do not exist in it.
            Dim setupRefusal As AppCommandRefusal = Nothing
            If Not ViewerSetupCli.ValidateArguments(parsed, setupRefusal, fromRemoteShell) Then
                exitCode = Emit(AppCommandsProtocol.ReasonResponse(requestId, setupRefusal.Reason, AppCommandsText.ForRefusal(setupRefusal)),
                                wantsJson, Nothing, parsed.Command.Name)
                Return True
            End If

            ' FMSWIN-1233: validate sort verb options before forwarding or running oneshot.
            Dim sortRefusal As AppCommandRefusal = Nothing
            If Not ViewerSortCommands.ValidateArguments(parsed, Environment.CurrentDirectory, sortRefusal) Then
                exitCode = Emit(AppCommandsProtocol.ReasonResponse(requestId, sortRefusal.Reason, AppCommandsText.ForRefusal(sortRefusal)),
                                wantsJson, Nothing, parsed.Command.Name)
                Return True
            End If

            Select Case parsed.Command.Name
                Case "commands"
                    AttachOutput()
                    Console.Out.Write(If(wantsJson, manifest.ToJson(AppManifestWriteOptions.Default), AppCommandsProtocol.ToReadableList(manifest, parsed.Flag("developer"))))
                    Console.Out.Flush()
                    exitCode = AppExitCode.Done
                    Return True
                Case "version"
                    Dim data As AppJsonValue = AppCommandsProtocol.JsonObj()
                    data.Add("version", AppJsonValue.Text(System.Windows.Forms.Application.ProductVersion))
                    data.Add("cliVersion", AppJsonValue.Text(manifest.CliVersion))
                    exitCode = Emit(AppCommandsProtocol.DoneResponse(requestId, System.Windows.Forms.Application.ProductVersion, data), wantsJson, resultPath, parsed.Command.Name)
                    Return True
                Case "stream-catalog build", "stream-catalog check"
                    ' Oneshot (rule 10): runs in this process, never touches the mutex or a window.
                    exitCode = RunStreamCatalog(parsed, requestId, wantsJson, resultPath)
                    Return True
                Case "page status"
                    exitCode = Emit(ViewerPageCommands.BuildPageStatusResponse(
                        requestId, ViewerPageCommands.ReadHtmlViewerEnabled(), HtmlRuntimeService.PlatformOutcome(),
                        Function() HtmlRuntimeService.Detect().Status), wantsJson, resultPath, parsed.Command.Name)
                    Return True
                Case "picture info", "picture crop", "picture resize", "picture sheet", "picture compare"
                    ' Oneshot, forward: never (FMSWIN-0802, APP-COMMANDS item C.4): runs in this process with the
                    ' caller's own rights, never touches the mutex or a viewer window, and is not held by
                    ' AllowAppCommands (AppCommandsProtocol.IsAdmittedByRisk admits IsNeverForwarded verbs).
                    Dim picResponse As AppCommandResponse = PictureCliRunner.Run(parsed, requestId, Environment.CurrentDirectory)
                    exitCode = Emit(picResponse, wantsJson, If(picResponse.ExitCode = AppExitCode.Done, resultPath, Nothing), parsed.Command.Name)
                    Return True
                Case AntivirusCommands.StatusVerb, AntivirusCommands.AddVerb, AntivirusCommands.RemoveVerb
                    ' Oneshot, forward: never (APP-COMMANDS section 22, FMSWIN-1469): the change needs the caller's own
                    ' administrator token, so it runs here and the setting of rule 13 does not apply.
                    Dim avResponse As AppCommandResponse = AntivirusCommands.RunKit(
                        parsed.Command.Name, parsed.Flag("yes"), requestId,
                        IO.Path.GetDirectoryName(Environment.ProcessPath), SingleInstanceProtocol.IsProcessElevated())
                    exitCode = Emit(avResponse, wantsJson, If(avResponse.ExitCode = AppExitCode.Done, resultPath, Nothing), parsed.Command.Name)
                    Return True
                Case "page open"
                    Dim resolvedFolder As String = Nothing
                    If Not ViewerPageCommands.ResolveFolderArgument(Environment.CurrentDirectory, parsed.Value("in"), resolvedFolder) Then
                        exitCode = Emit(AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.BadArgument, AppCommandsText.ForRefusal(
                            AppCommandRefusal.ForHost(AppCommandReason.BadArgument, AppCommandsProtocol.DetailBadValue, "--in", parsed.Command, AppExitCode.Usage))),
                            wantsJson, Nothing, parsed.Command.Name)
                        Return True
                    End If
                Case "open"
                    Dim explicitFiles As IReadOnlyList(Of String) = Nothing
                    Dim hasExplicitFiles As Boolean = parsed.Options.TryGetValue("file", explicitFiles)
                    If parsed.Options.ContainsKey("target-file") AndAlso hasExplicitFiles Then
                        exitCode = Emit(AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.BadArgument, AppCommandsText.ForRefusal(
                            AppCommandRefusal.ForHost(AppCommandReason.BadArgument, AppCommandsProtocol.DetailExtraValue, Nothing, parsed.Command, AppExitCode.Usage))),
                            wantsJson, Nothing, parsed.Command.Name)
                        Return True
                    End If
                    If parsed.Options.ContainsKey("target-file") Then
                        ' Item H.2: the target is read here, once, and stands in the request as the positional it replaces.
                        Dim targetFile As String = SafeFullPath(parsed.Value("target-file"))
                        If targetFile Is Nothing OrElse Not IO.File.Exists(targetFile) Then
                            exitCode = Emit(AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.TargetMissing,
                                                                               Localization.T("Файл или папка не найдены.")), wantsJson, Nothing, parsed.Command.Name)
                            Return True
                        End If
                        Dim fromFile As String = Nothing
                        If Not CommandFiles.TryReadSecret(targetFile, fromFile) OrElse String.IsNullOrWhiteSpace(fromFile) OrElse
                           fromFile.IndexOf(ControlChars.Cr) >= 0 OrElse fromFile.IndexOf(ControlChars.Lf) >= 0 Then
                            exitCode = Emit(AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.BadArgument, AppCommandsText.ForRefusal(
                                AppCommandRefusal.ForHost(AppCommandReason.BadArgument, AppCommandsProtocol.DetailBadValue, "--target-file", parsed.Command, AppExitCode.Usage))),
                                wantsJson, Nothing, parsed.Command.Name)
                            Return True
                        End If
                        parsed = AppCommandsProtocol.InlineFileValue(parsed, "target-file", fromFile.Trim())
                    End If
                    If hasExplicitFiles Then
                        Dim resolvedFiles As String() = Nothing
                        Dim startIndex As Integer
                        If Not OpenTargets.TryResolveExplicitFiles(Environment.CurrentDirectory, New List(Of String)(explicitFiles),
                                                                    parsed.Value("start-file"), resolvedFiles, startIndex) Then
                            exitCode = Emit(AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.BadArgument, AppCommandsText.ForRefusal(
                                AppCommandRefusal.ForHost(AppCommandReason.BadArgument, AppCommandsProtocol.DetailBadValue,
                                                          If(parsed.Value("start-file") Is Nothing, "--file", "--start-file"), parsed.Command, AppExitCode.Usage))),
                                wantsJson, Nothing, parsed.Command.Name)
                            Return True
                        End If
                        For Each selectedPath As String In resolvedFiles
                            If IO.Directory.Exists(selectedPath) Then
                                exitCode = Emit(AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.BadArgument, AppCommandsText.ForRefusal(
                                    AppCommandRefusal.ForHost(AppCommandReason.BadArgument, AppCommandsProtocol.DetailBadValue, "--file", parsed.Command, AppExitCode.Usage))),
                                    wantsJson, Nothing, parsed.Command.Name)
                                Return True
                            End If
                            If Not IO.File.Exists(selectedPath) Then
                                exitCode = Emit(AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.TargetMissing,
                                                                                   Localization.T("Файл или папка не найдены.")), wantsJson, Nothing, parsed.Command.Name)
                                Return True
                            End If
                        Next
                    Else
                        If parsed.Options.ContainsKey("start-file") Then
                            exitCode = Emit(AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.BadArgument, AppCommandsText.ForRefusal(
                                AppCommandRefusal.ForHost(AppCommandReason.BadArgument, AppCommandsProtocol.DetailBadValue, "--start-file", parsed.Command, AppExitCode.Usage))),
                                wantsJson, Nothing, parsed.Command.Name)
                            Return True
                        End If
                        Dim targetClass As OpenTargetClass = OpenTargets.Classify(parsed.Values(0))
                        If targetClass = OpenTargetClass.Internal OrElse targetClass = OpenTargetClass.Empty OrElse
                           OpenTargets.ResolveAgainst(Environment.CurrentDirectory, parsed.Values(0)) Is Nothing Then
                            exitCode = Emit(AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.BadArgument, AppCommandsText.ForRefusal(
                                AppCommandRefusal.ForHost(AppCommandReason.BadArgument, AppCommandsProtocol.DetailBadValue, "target", parsed.Command, AppExitCode.Usage))),
                                wantsJson, Nothing, parsed.Command.Name)
                            Return True
                        End If
                    End If
            End Select

            Dim requestArgs As New List(Of String)(parsed.ArgumentsAfterVerb)
            Dim request As New AppCommandRequest With {
                .SchemaVersion = AppCommandLines.SchemaVersion,
                .Command = parsed.Command.Name,
                .WorkingDir = Environment.CurrentDirectory,
                .Origin = CommandOrigin.Cli,
                .RequestId = requestId,
                .Wait = parsed.Command.Wait,
                .Args = requestArgs,
                .Extra = AppCommandsProtocol.CreateRequestExtra(Environment.ProcessId, SingleInstanceProtocol.IsProcessElevated()),
                .ReplyPath = CommandFiles.ReplyPathFor(ViewerCommandTable.ReplyFolder, requestId)}
            If resultPath IsNot Nothing Then request.ResultPath = SafeFullPath(resultPath)

            ' APP-COMMANDS 0.15 item AO.5: stage --secret-stdin once in a private ACL temp file (zeroed and deleted in Finally).
            Dim stdinSecretTemp As String = Nothing
            If String.Equals(parsed.Command.Name, ViewerExchangeAccountCli.SignInVerb, StringComparison.Ordinal) AndAlso parsed.Flag("secret-stdin") Then
                Dim stdinSecret As String = Nothing
                If Not CommandFiles.TryReadSecretFromStdin(stdinSecret) OrElse String.IsNullOrWhiteSpace(stdinSecret) Then
                    exitCode = Emit(AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.BadArgument,
                        AppCommandsText.ForRefusal(AppCommandRefusal.ForHost(AppCommandReason.BadArgument, AppCommandsProtocol.DetailBadValue, "--secret-stdin", parsed.Command, AppExitCode.Usage))),
                        wantsJson, Nothing, parsed.Command.Name)
                    Return True
                End If
                Try
                    Dim secretDir As String = CommandFiles.ReplyDirectory(ViewerCommandTable.ReplyFolder)
                    IO.Directory.CreateDirectory(secretDir)
                    stdinSecretTemp = IO.Path.Combine(secretDir, "stdin-" & requestId & ".secret")
                    Dim rawBytes As Byte() = New UTF8Encoding(False).GetBytes(stdinSecret)
                    Try
                        IO.File.WriteAllBytes(stdinSecretTemp, rawBytes)
                        TryApplyCurrentUserFileAcl(stdinSecretTemp)
                    Finally
                        Array.Clear(rawBytes, 0, rawBytes.Length)
                    End Try
                Catch ex As Exception When TypeOf ex Is IO.IOException OrElse TypeOf ex Is UnauthorizedAccessException
                    CleanupTempSecret(stdinSecretTemp)
                    exitCode = Emit(AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.IoError, AppCommandsText.ForReason(AppCommandReason.[Error])),
                                    wantsJson, Nothing, parsed.Command.Name)
                    Return True
                Finally
                    stdinSecret = Nothing
                End Try
                RewriteStdinArgToSecretFile(requestArgs, stdinSecretTemp)
                request.Args = requestArgs
            End If

            Try
                ' Item AC: a command of cold start "start" finds a viewer or brings one up, and one bound covers the
                ' start, the wait for it and the command itself.
                Dim mayStart As Boolean = (parsed.Command.ColdStart = AppColdStart.Start)
                Dim deadlineMs As Long = AppCommandsProtocol.MonotonicMs() + AppCommandsProtocol.CompletionMs(parsed.Command)
                Dim startViewer As Func(Of Func(Of Boolean)) = ColdStartHandOff.Once(
                    Function() ColdStartHandOff.StartDetached(Environment.ProcessPath, String.Empty,
                        If(parsed.Command.Name = "open" OrElse parsed.Command.Name = "page open" OrElse parsed.Command.Name = "exchange open-files",
                           ColdStartHandOff.MarkTargetFollows, ColdStartHandOff.MarkPlain)))
                If mayStart AndAlso Not TryBringUpViewer(parsed, requestId, wantsJson, resultPath, startViewer, deadlineMs, exitCode) Then Return True

                Dim outcome As Delivery = Deliver(request)
                While mayStart AndAlso outcome = Delivery.NoTarget AndAlso AppCommandsProtocol.MonotonicMs() < deadlineMs
                    ' The instance that held the claim a moment ago has gone (a quit under way). Nothing was written to
                    ' it, so the request may still go to the next one.
                    Thread.Sleep(RetryPauseMs)
                    If Not TryBringUpViewer(parsed, requestId, wantsJson, resultPath, startViewer, deadlineMs, exitCode) Then Return True
                    outcome = Deliver(request)
                End While
                Select Case outcome
                    Case Delivery.NoTarget
                        Select Case parsed.Command.ColdStart
                            Case AppColdStart.Start
                                ' No instance holds the claim after the start: the command failed (item AC.3).
                                exitCode = Emit(AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.[Error],
                                                                                   AppCommandsText.ForReason(AppCommandReason.[Error])), wantsJson, resultPath, parsed.Command.Name)
                                Return True
                            Case AppColdStart.Oneshot
                                Select Case parsed.Command.Name
                                    Case "exchange status"
                                        exitCode = Emit(ViewerExchangeObserve.ExchangeStatusResponse(requestId, running:=False), wantsJson, resultPath, parsed.Command.Name)
                                        Return True
                                    Case "resource list"
                                        If Not AppCommandsProtocol.IsAdmittedByRisk(parsed.Command, False, AppCommandsSetting.IsAllowed()) Then
                                            exitCode = Emit(AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.SwitchOff,
                                                                                               AppCommandsText.ForReason(AppCommandReason.SwitchOff)), wantsJson, Nothing, parsed.Command.Name)
                                            Return True
                                        End If
                                        exitCode = Emit(ViewerExchangeObserve.ResourceListResponse(requestId), wantsJson, resultPath, parsed.Command.Name)
                                        Return True
                                    Case ViewerSortCommands.DestinationsVerb
                                        If Not AppCommandsProtocol.IsAdmittedByRisk(parsed.Command, False, AppCommandsSetting.IsAllowed()) Then
                                            exitCode = Emit(AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.SwitchOff,
                                                                                               AppCommandsText.ForReason(AppCommandReason.SwitchOff)), wantsJson, Nothing, parsed.Command.Name)
                                            Return True
                                        End If
                                        exitCode = Emit(ViewerSortCommands.ReadDestinationsFromSettingsResponse(requestId), wantsJson, resultPath, parsed.Command.Name)
                                        Return True
                                    Case ViewerSortCommands.SetVerb
                                        If Not AppCommandsProtocol.IsAdmittedByRisk(parsed.Command, False, AppCommandsSetting.IsAllowed()) Then
                                            exitCode = Emit(AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.SwitchOff,
                                                                                               AppCommandsText.ForReason(AppCommandReason.SwitchOff)), wantsJson, Nothing, parsed.Command.Name)
                                            Return True
                                        End If
                                        Dim setResp As AppCommandResponse = ViewerSortCommands.SetDestinationInSettingsResponse(requestId, parsed, Environment.CurrentDirectory)
                                        exitCode = Emit(setResp, wantsJson, If(setResp.ExitCode = AppExitCode.Done OrElse setResp.Data IsNot Nothing, resultPath, Nothing), parsed.Command.Name)
                                        Return True
                                    Case ViewerSortCommands.HistoryVerb
                                        If Not AppCommandsProtocol.IsAdmittedByRisk(parsed.Command, False, AppCommandsSetting.IsAllowed()) Then
                                            exitCode = Emit(AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.SwitchOff,
                                                                                               AppCommandsText.ForReason(AppCommandReason.SwitchOff)), wantsJson, Nothing, parsed.Command.Name)
                                            Return True
                                        End If
                                        Dim histResp As AppCommandResponse = ViewerSortCommands.HistoryResponse(requestId, parsed, useLiveStore:=False)
                                        exitCode = Emit(histResp, wantsJson, If(histResp.ExitCode = AppExitCode.Done OrElse histResp.Data IsNot Nothing, resultPath, Nothing), parsed.Command.Name)
                                        Return True
                                    Case Else
                                        ' quit with nothing running is done (rule 17).
                                        exitCode = Emit(AppCommandsProtocol.DoneResponse(requestId, Localization.T("Приложение не было запущено.")), wantsJson, resultPath, parsed.Command.Name)
                                        Return True
                                End Select
                            Case Else
                                exitCode = Emit(AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.NotRunning,
                                                                                   AppCommandsText.ForReason(AppCommandReason.NotRunning)), wantsJson, resultPath, parsed.Command.Name)
                                Return True
                        End Select
                    Case Delivery.OlderCopy
                        If parsed.Command.Name = "show" Then ForwardLegacyShow()
                        If parsed.Command.Name = "open" Then ForwardLegacyOpen(parsed)
                        exitCode = Emit(New AppCommandResponse With {.SchemaVersion = AppCommandLines.SchemaVersion, .RequestId = requestId,
                                                                     .Status = AppCommandStatus.Failed, .ExitCode = AppExitCode.NotProven,
                                                                     .Reason = AppCommandReason.Schema, .Message = AppCommandsText.OlderCopy()},
                                        wantsJson, Nothing, parsed.Command.Name)
                        Return True
                    Case Delivery.NoAnswer
                        exitCode = Emit(AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.Timeout,
                                                                           AppCommandsText.ForReason(AppCommandReason.Timeout)), wantsJson, Nothing, parsed.Command.Name)
                        Return True
                    Case Delivery.TooLarge
                        exitCode = Emit(AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.TooLarge,
                                                                           AppCommandsText.ForReason(AppCommandReason.TooLarge)), wantsJson, Nothing, parsed.Command.Name)
                        Return True
                End Select

                Dim replyMs As Integer = If(mayStart, CInt(Math.Max(0L, deadlineMs - AppCommandsProtocol.MonotonicMs())), AppCommandsProtocol.CompletionMs(parsed.Command))
                Dim response As AppCommandResponse = WaitForReply(request.ReplyPath, replyMs, requestId)
                If response Is Nothing Then
                    response = AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.Timeout, AppCommandsText.ForReason(AppCommandReason.Timeout))
                End If
                exitCode = Emit(response, wantsJson, If(response.ExitCode = AppExitCode.Done OrElse response.Data IsNot Nothing, request.ResultPath, Nothing), parsed.Command.Name)
                Return True
            Finally
                CleanupTempSecret(stdinSecretTemp)
            End Try
        End Function

        Private Sub RewriteStdinArgToSecretFile(argsList As List(Of String), secretPath As String)
            If argsList Is Nothing Then Return
            For i As Integer = argsList.Count - 1 To 0 Step -1
                Dim tok As String = argsList(i)
                If String.Equals(tok, "--secret-stdin", StringComparison.OrdinalIgnoreCase) OrElse
                   tok.StartsWith("--secret-stdin=", StringComparison.OrdinalIgnoreCase) Then
                    argsList.RemoveAt(i)
                End If
            Next
            Dim sepIndex As Integer = argsList.IndexOf("--")
            If sepIndex >= 0 Then
                argsList.Insert(sepIndex, secretPath)
                argsList.Insert(sepIndex, "--secret-file")
            Else
                argsList.Add("--secret-file")
                argsList.Add(secretPath)
            End If
        End Sub

        Private Sub TryApplyCurrentUserFileAcl(path As String)
            Try
                Dim user As System.Security.Principal.SecurityIdentifier = System.Security.Principal.WindowsIdentity.GetCurrent().User
                If user Is Nothing Then Return
                Dim sec As New System.Security.AccessControl.FileSecurity()
                sec.SetAccessRuleProtection(True, False)
                sec.AddAccessRule(New System.Security.AccessControl.FileSystemAccessRule(
                    user, System.Security.AccessControl.FileSystemRights.FullControl, System.Security.AccessControl.AccessControlType.Allow))
                Dim fileInfo As New IO.FileInfo(path)
                System.IO.FileSystemAclExtensions.SetAccessControl(fileInfo, sec)
            Catch
            End Try
        End Sub

        Private Sub CleanupTempSecret(path As String)
            If String.IsNullOrEmpty(path) Then Return
            Try
                If IO.File.Exists(path) Then
                    Dim info As New IO.FileInfo(path)
                    If info.Length > 0 AndAlso info.Length <= CommandBounds.MaxSecretBytes Then
                        Dim zeros(CInt(info.Length) - 1) As Byte
                        IO.File.WriteAllBytes(path, zeros)
                    End If
                    IO.File.Delete(path)
                End If
            Catch
            End Try
        End Sub

        ''' <summary>
        ''' APP-COMMANDS 0.4 item AC, for a command of cold start <c>start</c>. True: a viewer is there to take the
        ''' request, started here as a process of its own when none was. False: <paramref name="exitCode"/> is the
        ''' answer already printed - the command is refused before anything starts (item AC.5), the viewer did not come
        ''' up, or the bound passed. A viewer that was started is never killed.
        ''' </summary>
        Private Function TryBringUpViewer(parsed As AppParsedCommand, requestId As String, wantsJson As Boolean, resultPath As String,
                                          startViewer As Func(Of Func(Of Boolean)), deadlineMs As Long, ByRef exitCode As Integer) As Boolean
            If ColdStartHandOff.Observe(Main_Form.app_Mutex_Name) = InstanceState.None Then
                Dim refused As AppCommandResponse = RefusalWithoutStart(parsed, requestId)
                If refused IsNot Nothing Then
                    exitCode = Emit(refused, wantsJson, resultPath, parsed.Command.Name)
                    Return False
                End If
            End If
            Select Case ColdStartHandOff.EnsureListening(Main_Form.app_Mutex_Name, startViewer, deadlineMs)
                Case HandOffResult.TimedOut
                    exitCode = Emit(AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.Timeout,
                                                                       AppCommandsText.ForReason(AppCommandReason.Timeout)), wantsJson, Nothing, parsed.Command.Name)
                    Return False
                Case HandOffResult.StartFailed
                    exitCode = Emit(AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.[Error],
                                                                       AppCommandsText.ForReason(AppCommandReason.[Error])), wantsJson, resultPath, parsed.Command.Name)
                    Return False
            End Select
            Return True
        End Function

        ''' <summary>What a command that would only be refused answers without starting the viewer for it: the setting
        ''' of rule 13 is off, or the file it names is not there. Nothing when the viewer is to be started.</summary>
        Private Function RefusalWithoutStart(parsed As AppParsedCommand, requestId As String) As AppCommandResponse
            If parsed.Command.Name = "page open" Then
                Dim availabilityRefusal As AppCommandResponse = ViewerPageCommands.RefusalForAvailability(
                    requestId, ViewerPageCommands.ReadHtmlViewerEnabled(), HtmlRuntimeService.PlatformOutcome(),
                    Function() HtmlRuntimeService.Detect().Status)
                If availabilityRefusal IsNot Nothing Then Return availabilityRefusal
                Dim resolvedFolder As String = Nothing
                If Not ViewerPageCommands.ResolveFolderArgument(Environment.CurrentDirectory, parsed.Value("in"), resolvedFolder) Then
                    Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.BadArgument, AppCommandsText.ForRefusal(
                        AppCommandRefusal.ForHost(AppCommandReason.BadArgument, AppCommandsProtocol.DetailBadValue, "--in", parsed.Command, AppExitCode.Usage)))
                End If
                Dim result As DocHtmlResult = DocHtmlResultReader.ReadStandaloneOutputDirectory(resolvedFolder)
                Dim resultRefusal As AppCommandResponse = ViewerPageCommands.RefusalForResult(requestId, result)
                Return resultRefusal
            End If
            If parsed.Command.Name = ViewerExchangeAccountCli.SignInVerb OrElse parsed.Command.Name = ViewerExchangeAccountCli.SignOutVerb Then
                If Not AppCommandsProtocol.IsAdmittedByRisk(parsed.Command, False, AppCommandsSetting.IsAllowed()) Then
                    Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.SwitchOff, AppCommandsText.ForReason(AppCommandReason.SwitchOff))
                End If
                If parsed.Command.Name = ViewerExchangeAccountCli.SignInVerb Then
                    If Not IO.File.Exists(SafeFullPath(parsed.Value("secret-file"))) Then
                        Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.TargetMissing,
                            AppCommandsText.ForRefusal(AppCommandRefusal.ForHost(AppCommandReason.BadArgument,
                                                                                 AppCommandsProtocol.DetailBadValue, "--secret-file", parsed.Command, AppExitCode.Usage)))
                    End If
                    If parsed.Has("connection-file") AndAlso Not IO.File.Exists(SafeFullPath(parsed.Value("connection-file"))) Then
                        Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.TargetMissing,
                            AppCommandsText.ForRefusal(AppCommandRefusal.ForHost(AppCommandReason.BadArgument,
                                                                                 AppCommandsProtocol.DetailBadValue, "--connection-file", parsed.Command, AppExitCode.Usage)))
                    End If
                    If parsed.Has("invitation-word-file") AndAlso Not IO.File.Exists(SafeFullPath(parsed.Value("invitation-word-file"))) Then
                        Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.TargetMissing,
                            AppCommandsText.ForRefusal(AppCommandRefusal.ForHost(AppCommandReason.BadArgument,
                                                                                 AppCommandsProtocol.DetailBadValue, "--invitation-word-file", parsed.Command, AppExitCode.Usage)))
                    End If
                End If
                Return Nothing
            End If
            If parsed.Command.Name <> "phone-code receive" Then Return Nothing
            If Not AppCommandsProtocol.IsAdmittedByRisk(parsed.Command, False, AppCommandsSetting.IsAllowed()) Then
                Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.SwitchOff, AppCommandsText.ForReason(AppCommandReason.SwitchOff))
            End If
            If Not IO.File.Exists(SafeFullPath(parsed.Value("secret-file"))) Then
                Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.TargetMissing, Localization.T("Файл или папка не найдены."))
            End If
            Return Nothing
        End Function

        ''' <summary>
        ''' <c>stream-catalog build</c> and <c>check</c> (L0317): the same producer and validator as the shipped switch
        ''' spellings, with the table of rule 11 for the exit code. Developer verbs this process does itself (items C, D
        ''' and Z): the setting of rule 13 holds neither the verbs nor the shipped spellings.
        ''' </summary>
        Private Function RunStreamCatalog(parsed As AppParsedCommand, requestId As String, wantsJson As Boolean, resultPath As String) As Integer
            ' The producer prints its report as it always did: to the console this process was started from.
            AttachOutput()
            Dim run As Streams.StreamCatalogRunResult
            Dim isBuild As Boolean = (parsed.Command.Name = "stream-catalog build")
            Try
                If isBuild Then
                    run = Streams.StreamCatalogCli.BuildCore(parsed.Values(0), parsed.Value("out"), parsed.Flag("force"), parsed.Flag("overwrite"))
                Else
                    run = Streams.StreamCatalogCli.CheckCore(parsed.Values(0))
                End If
            Catch ex As Exception
                AppFileLogger.LogException("App command: stream-catalog", ex)
                Return Emit(New AppCommandResponse With {.SchemaVersion = AppCommandLines.SchemaVersion, .RequestId = requestId,
                                                         .Status = AppCommandStatus.Failed, .ExitCode = AppExitCode.Failed,
                                                         .Message = Localization.T("Команда не выполнена.")},
                            wantsJson, Nothing, parsed.Command.Name)
            End Try

            Dim response As AppCommandResponse
            Select Case run.ExitCode
                Case Streams.StreamCatalogCli.ExitPass
                    Dim data As AppJsonValue = AppCommandsProtocol.JsonObj()
                    If isBuild Then
                        data.Add("rows", AppJsonValue.Number(CLng(run.Rows)))
                        data.Add("passed", AppJsonValue.Flag(run.Passed))
                        response = AppCommandsProtocol.DoneResponse(requestId, Localization.TF("Каталог собран: {0}. Строк: {1}.", run.OutputPath, run.Rows), data)
                    Else
                        data.Add("passed", AppJsonValue.Flag(run.Passed))
                        data.Add("failedChecks", AppJsonValue.Number(CLng(run.FailedChecks)))
                        response = AppCommandsProtocol.DoneResponse(requestId, Localization.TF("Проверка каталога пройдена: {0}.", run.OutputPath), data)
                    End If
                Case Streams.StreamCatalogCli.ExitInputMissing
                    response = AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.TargetMissing, Localization.T("Файл или папка не найдены."))
                Case Else
                    If isBuild AndAlso run.Detail = AppCommandReason.Exists Then
                        ' Item V.3: the archive is there and --overwrite is absent.
                        response = AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.Exists, AppCommandsText.ForReason(AppCommandReason.Exists))
                    Else
                        response = New AppCommandResponse With {.SchemaVersion = AppCommandLines.SchemaVersion, .RequestId = requestId,
                            .Status = AppCommandStatus.Failed, .ExitCode = AppExitCode.Failed,
                            .Message = If(isBuild, Localization.TF("Каталог не собран: {0}", run.Detail),
                                          Localization.TF("Проверка каталога не пройдена, нарушений: {0}.", run.FailedChecks))}
                    End If
            End Select
            Return Emit(response, wantsJson, If(response.ExitCode = AppExitCode.Done, resultPath, Nothing), parsed.Command.Name)
        End Function

        Private Function SafeFullPath(path As String) As String
            Try
                Return IO.Path.GetFullPath(path)
            Catch ex As Exception
                Return path
            End Try
        End Function

        ''' <summary>Rule 8: the delivery bound is one second for the whole attempt, every send inside it.</summary>
        Private Function Deliver(request As AppCommandRequest) As Delivery
            Dim payload As Byte() = Nothing
            Dim refusal As PayloadRefusal
            Dim watch As Stopwatch = Stopwatch.StartNew()
            ' Item Y.1: the issue time of this attempt, so a viewer that takes it past the bound does not run it.
            request.Extra = AppCommandsProtocol.CreateRequestExtra(
                AppCommandsProtocol.GetCallerPid(request),
                AppCommandsProtocol.GetCallerElevated(request),
                AppCommandsProtocol.MonotonicMs())
            If Not CopyDataTransport.TryEncode(AppCommandsProtocol.WriteRequestLine(request), payload, refusal) Then
                Return If(refusal = PayloadRefusal.TooLarge, Delivery.TooLarge, Delivery.NoAnswer)
            End If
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
        Private Sub ForwardLegacyOpen(parsed As AppParsedCommand)
            Try
                Dim full As String = OpenTargets.ResolveAgainst(Environment.CurrentDirectory, parsed.Values(0))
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
        Private Function WaitForReply(replyPath As String, completionMs As Integer, requestId As String) As AppCommandResponse
            Dim watch As Stopwatch = Stopwatch.StartNew()
            Try
                While watch.ElapsedMilliseconds < completionMs
                    If File.Exists(replyPath) Then
                        Try
                            Dim text As String = File.ReadAllText(replyPath, Encoding.UTF8)
                            Dim response As AppCommandResponse = Nothing
                            If AppCommandsProtocol.TryReadResponse(text, response) Then
                                If AppCommandsProtocol.IsAnswerTo(response, requestId) Then Return response
                                Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.Schema, AppCommandsText.ForReason(AppCommandReason.Schema))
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
        Private Function Emit(response As AppCommandResponse, json As Boolean, resultPath As String, Optional command As String = Nothing) As Integer
            If String.IsNullOrEmpty(response.Command) AndAlso Not String.IsNullOrEmpty(command) Then
                response.Command = command
            End If
            If resultPath IsNot Nothing Then
                Try
                    CommandFiles.WriteResult(SafeFullPath(resultPath), response.Data)
                Catch ex As Exception
                    response = New AppCommandResponse With {.SchemaVersion = AppCommandLines.SchemaVersion, .RequestId = response.RequestId,
                                                            .Command = response.Command, .Status = AppCommandStatus.Failed,
                                                            .ExitCode = AppExitCode.Failed, .Message = Localization.T("Не удалось записать файл результата.")}
                End Try
            End If
            AttachOutput()
            Try
                If json Then
                    Console.Out.Write(AppCommandsProtocol.WriteResponseLine(response) & ControlChars.Lf)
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

        ''' <summary>A window program has no console of its own: use a redirected standard output/error with UTF-8
        ''' without BOM when redirected, otherwise attach to the parent's console without changing its code page (rule 9).</summary>
        Private Sub AttachOutput()
            If attached Then Return
            attached = True
            Dim utf8 As New UTF8Encoding(False)
            Dim outHandle As IntPtr = IntPtr.Zero
            Dim errHandle As IntPtr = IntPtr.Zero
            Try
                outHandle = GetStdHandle(STD_OUTPUT_HANDLE)
            Catch ex As Exception
            End Try
            Try
                errHandle = GetStdHandle(STD_ERROR_HANDLE)
            Catch ex As Exception
            End Try

            Dim hasOutHandle As Boolean = (outHandle <> IntPtr.Zero AndAlso outHandle <> New IntPtr(-1))
            Dim hasErrHandle As Boolean = (errHandle <> IntPtr.Zero AndAlso errHandle <> New IntPtr(-1))

            If Not hasOutHandle Then
                ' No redirected stdout handle: attach to the parent's console and keep its code page.
                Try
                    AttachConsole(ATTACH_PARENT_PROCESS)
                Catch ex As Exception
                End Try
            End If

            Dim outRedirected As Boolean = False
            Dim errRedirected As Boolean = False
            If hasOutHandle Then
                Try
                    outRedirected = Console.IsOutputRedirected
                Catch ex As Exception
                End Try
            End If
            If hasErrHandle Then
                Try
                    errRedirected = Console.IsErrorRedirected
                Catch ex As Exception
                End Try
            End If

            If outRedirected Then
                ' Redirected into a file or a pipe: UTF-8 without BOM, as every file of this profile.
                Try
                    Console.OutputEncoding = utf8
                Catch ex As Exception
                End Try
                Try
                    Console.SetOut(New StreamWriter(Console.OpenStandardOutput(), utf8) With {.AutoFlush = True})
                Catch ex As Exception
                End Try
            End If

            If errRedirected Then
                Try
                    Console.SetError(New StreamWriter(Console.OpenStandardError(), utf8) With {.AutoFlush = True})
                Catch ex As Exception
                End Try
            End If
        End Sub

    End Module

End Namespace
#End If
