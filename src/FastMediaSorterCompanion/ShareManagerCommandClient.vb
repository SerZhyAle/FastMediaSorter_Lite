Option Strict On
Option Explicit On

Imports System.Diagnostics
Imports System.IO
Imports System.Runtime.InteropServices
Imports System.Text
Imports System.Threading
Imports FastMediaSorterCompanion.AppCommands
Imports Sza.AppCommandsKit

''' <summary>
''' The second process of APP-COMMANDS for the Share Manager (ticket L0316, rules 6 to 10): it decides its role from the
''' command line before the single-instance mutex is touched, answers <c>commands</c> and <c>version</c> itself, hands every
''' other verb to the running manager over WM_COPYDATA with the profile's own tag, waits for the reply file the request names,
''' prints the answer to the console it was started from and exits with its code. What the verb does with NO manager
''' running is the verb's cold start (the manifest's <c>coldStart</c>): start the manager in the tray as a process of its
''' own and forward the request to it (0.4 item AC), answer by itself, or refuse. This process never becomes the manager.
'''
''' A command line that is not a command (the empty line, <c>--tray</c>, a folder path, every spelling the program shipped
''' before the table) is NOT touched here: <see cref="TryRun"/> returns False and <see cref="Program"/> sorts it as it always did.
''' </summary>
Friend Module ShareManagerCommandClient

    ''' <summary>"FMSC" - the dwData of a command request. The legacy tag of the program's own wake (<see cref="CopyDataTransport.CompanionTag"/>)
    ''' is unchanged, so an older manager answers this one with 0: DefWindowProc's answer.</summary>
    Friend Const Tag As Integer = &H464D5343

    Friend ReadOnly Property TagPointer As IntPtr
        Get
            Return New IntPtr(Tag)
        End Get
    End Property

    Private Const PollMs As Integer = 20
    Private Const RetryPauseMs As Integer = 100
    Private Const SMTO_ABORTIFHUNG As UInteger = &H2UI
    Private Const STD_OUTPUT_HANDLE As Integer = -11
    Private Const STD_ERROR_HANDLE As Integer = -12
    Private Const ATTACH_PARENT_PROCESS As Integer = -1

    Private Enum Delivery
        Delivered
        OlderCopy
        NoTarget
        NoAnswer
        Elevation
    End Enum

    Private Const ErrorAccessDenied As Integer = 5
    Private Const AccessDeniedAnswer As Integer = -2

    <DllImport("user32.dll", EntryPoint:="FindWindowW", ExactSpelling:=True, CharSet:=CharSet.Unicode, SetLastError:=True)>
    Private Function FindWindowW(lpClassName As String, lpWindowName As String) As IntPtr
    End Function

    <DllImport("user32.dll", EntryPoint:="SendMessageTimeoutW", ExactSpelling:=True, CharSet:=CharSet.Unicode, SetLastError:=True)>
    Private Function SendMessageTimeoutW(hWnd As IntPtr, Msg As Integer, wParam As IntPtr,
                                         ByRef lParam As Program.COPYDATASTRUCT, fuFlags As UInteger,
                                         uTimeout As UInteger, ByRef lpdwResult As IntPtr) As IntPtr
    End Function

    <DllImport("user32.dll")>
    Private Function GetWindowThreadProcessId(hwnd As IntPtr, ByRef pid As UInteger) As UInteger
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

    ''' <summary>
    ''' True when the command line was a command and this process is done: <paramref name="exitCode"/> is the process exit code.
    ''' False when it is an ordinary launch, and <see cref="Program"/> sorts the arguments as before.
    ''' </summary>
    Friend Function TryRun(args As String(), ByRef exitCode As Integer) As Boolean
        exitCode = AppExitCode.Done
        If Not ShareManagerCommandTable.IsCommandLine(args) Then Return False
        CompanionGlobals.LoadLanguage()

        Dim table As AppCommandManifest = ShareManagerCommandTable.Build()
        Dim result As AppCommandParseResult = AppCommandParser.Parse(ShareManagerCommandTable.BuildForParse(), args, AppCommandsProtocol.FmsParseOptions)
        Dim requestId As String = Guid.NewGuid().ToString("D")
        Dim refusal As AppCommandRefusal = If(result.IsRefused, result.Refusal,
            If(Not result.IsParsed, AppCommandRefusal.ForHost(AppCommandReason.UnknownVerb, AppCommandsProtocol.DetailUnknownVerb,
                                                             Nothing, Nothing, AppExitCode.Usage), Nothing))
        If refusal IsNot Nothing Then
            Dim json As Boolean = Array.IndexOf(args, "--json") >= 0
            exitCode = Emit(AppCommandsProtocol.ReasonResponse(requestId, refusal.Reason, ShareManagerCommandText.ForRefusal(refusal)), json, Nothing)
            Return True
        End If
        Dim parsed As AppParsedCommand = result.Parsed
        Dim wantsJson As Boolean = parsed.Flag("json")
        Dim resultPath As String = parsed.Value("result")
        Select Case parsed.Command.Name
            Case "commands"
                AttachOutput()
                Dim published As AppCommandManifest = table
                Console.Out.Write(If(wantsJson, published.ToJson(AppManifestWriteOptions.Default), AppCommandsProtocol.ToReadableList(published)))
                Console.Out.Flush()
                exitCode = AppExitCode.Done
                Return True
            Case "version"
                Dim data As AppJsonValue = AppCommandsProtocol.JsonObj()
                data.Add("version", AppJsonValue.Text(System.Windows.Forms.Application.ProductVersion))
                data.Add("cliVersion", AppJsonValue.Text(table.CliVersion))
                exitCode = Emit(AppCommandsProtocol.DoneResponse(requestId, System.Windows.Forms.Application.ProductVersion, data), wantsJson, resultPath, parsed.Command.Name)
                Return True
            Case AntivirusCommands.StatusVerb, AntivirusCommands.AddVerb, AntivirusCommands.RemoveVerb
                ' Oneshot, forward: never (APP-COMMANDS section 22, FMSWIN-1474): the change needs the caller's own
                ' administrator token, so it runs here, starts no manager, and the setting of rule 13 does not apply.
                Dim antivirus As AppCommandResponse = AntivirusCommands.RunKit(
                    parsed.Command.Name, parsed.Flag("yes"), requestId,
                    Path.GetDirectoryName(Environment.ProcessPath), SingleInstanceProtocol.IsProcessElevated())
                exitCode = Emit(antivirus, wantsJson, If(antivirus.ExitCode = AppExitCode.Done, resultPath, Nothing), parsed.Command.Name)
                Return True
        End Select

        ' The folder or path a verb names, checked here by the very function the manager applies (a relative path against THIS
        ' process's directory): a misspelt folder is refused with exit 10 before anything is delivered or started.
        Dim badToken As String = Nothing
        Dim target As String = LaunchArguments.TargetOf(parsed, Environment.CurrentDirectory, badToken)
        If badToken IsNot Nothing OrElse Not ShareManagerScheduleCli.ValidateClientArguments(parsed, Environment.CurrentDirectory, badToken) Then
            exitCode = Emit(AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.BadArgument, ShareManagerCommandText.BadValue(badToken)), wantsJson, resultPath, parsed.Command.Name)
            Return True
        End If

        Dim fromRemoteShell As Boolean = Not String.IsNullOrEmpty(Environment.GetEnvironmentVariable(DeviceVerbModel.ExecMarkVariable))
        Dim accountRefusal As AppCommandRefusal = Nothing
        If Not ShareManagerAccountCli.ValidateArguments(parsed, accountRefusal, fromRemoteShell) Then
            exitCode = Emit(AppCommandsProtocol.ReasonResponse(requestId, accountRefusal.Reason, ShareManagerCommandText.ForRefusal(accountRefusal)), wantsJson, resultPath, parsed.Command.Name)
            Return True
        End If

        ' FMSWIN-0747: a shell that device exec opened carries the mark, and the setup verbs do not exist in it.
        Dim setupRefusal As AppCommandRefusal = Nothing
        If Not ShareManagerSetupCli.ValidateArguments(parsed, setupRefusal, fromRemoteShell, Environment.CurrentDirectory) Then
            exitCode = Emit(AppCommandsProtocol.ReasonResponse(requestId, setupRefusal.Reason, ShareManagerCommandText.ForRefusal(setupRefusal)), wantsJson, resultPath, parsed.Command.Name)
            Return True
        End If

        Dim fileRefusal As AppCommandRefusal = Nothing
        If Not ShareManagerFileCli.ValidateArguments(parsed, fileRefusal, Environment.CurrentDirectory) Then
            exitCode = Emit(AppCommandsProtocol.ReasonResponse(requestId, fileRefusal.Reason, ShareManagerCommandText.ForRefusal(fileRefusal)), wantsJson, resultPath, parsed.Command.Name)
            Return True
        End If

        Dim askRefusal As AppCommandRefusal = Nothing
        If Not ShareManagerAskCli.ValidateArguments(parsed, askRefusal) Then
            exitCode = Emit(AppCommandsProtocol.ReasonResponse(requestId, askRefusal.Reason, ShareManagerCommandText.ForRefusal(askRefusal)), wantsJson, resultPath, parsed.Command.Name)
            Return True
        End If

        Dim remoteSchedRefusal As AppCommandRefusal = Nothing
        If Not ShareManagerRemoteScheduleCli.ValidateArguments(parsed, remoteSchedRefusal, Environment.CurrentDirectory) Then
            exitCode = Emit(AppCommandsProtocol.ReasonResponse(requestId, remoteSchedRefusal.Reason, ShareManagerCommandText.ForRefusal(remoteSchedRefusal)), wantsJson, resultPath, parsed.Command.Name)
            Return True
        End If

        ' Rule 13, once here so that no cold start (a manager this command starts, the clipboard on its own) gets round it; the
        ' manager decides again for what reaches it, because any program can send the tag.
        If Not AppCommandsProtocol.IsAdmittedByRisk(parsed.Command, False, AppCommandsSetting.IsAllowed()) Then
            exitCode = Emit(AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.SwitchOff,
                                                      ShareManagerCommandText.ForReason(AppCommandReason.SwitchOff)), wantsJson, resultPath, parsed.Command.Name)
            Return True
        End If

        Dim unavailable As AppCommandResponse = ShareManagerScheduleCli.CheckInstalled(requestId, parsed)
        If unavailable IsNot Nothing Then
            exitCode = Emit(unavailable, wantsJson, resultPath, parsed.Command.Name)
            Return True
        End If

        Dim requestArgs As New List(Of String)(parsed.ArgumentsAfterVerb)
        Dim request As New AppCommandRequest With {
            .SchemaVersion = AppCommandLines.SchemaVersion,
            .Command = parsed.Command.Name, .WorkingDir = Environment.CurrentDirectory, .Origin = CommandOrigin.Cli,
            .RequestId = requestId, .Wait = parsed.Command.Wait, .Args = requestArgs,
            .Extra = AppCommandsProtocol.CreateRequestExtra(Environment.ProcessId, SingleInstanceProtocol.IsProcessElevated()),
            .ReplyPath = CommandFiles.ReplyPathFor(ShareManagerCommandTable.ReplyFolder, requestId)}
        If resultPath IsNot Nothing Then request.ResultPath = SafeFullPath(resultPath)

        ' APP-COMMANDS 0.15 item AO.5: when --secret-stdin is supplied, read stdin once here and stage it in a
        ' private temp file under this program's reply folder (deleted and zeroed in Finally).
        Dim stdinSecretTemp As String = Nothing
        If String.Equals(parsed.Command.Name, ShareManagerAccountCli.SignInVerb, StringComparison.Ordinal) AndAlso parsed.Flag("secret-stdin") Then
            Dim stdinSecret As String = Nothing
            If Not CommandFiles.TryReadSecretFromStdin(stdinSecret) OrElse String.IsNullOrWhiteSpace(stdinSecret) Then
                exitCode = Emit(AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.BadArgument,
                    ShareManagerCommandText.BadValue("--secret-stdin")), wantsJson, resultPath, parsed.Command.Name)
                Return True
            End If
            Try
                Dim secretDir As String = CommandFiles.ReplyDirectory(ShareManagerCommandTable.ReplyFolder)
                Directory.CreateDirectory(secretDir)
                stdinSecretTemp = Path.Combine(secretDir, "stdin-" & requestId & ".secret")
                Dim rawBytes As Byte() = New UTF8Encoding(False).GetBytes(stdinSecret)
                Try
                    File.WriteAllBytes(stdinSecretTemp, rawBytes)
                    TryApplyCurrentUserFileAcl(stdinSecretTemp)
                Finally
                    Array.Clear(rawBytes, 0, rawBytes.Length)
                End Try
            Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
                CleanupTempSecret(stdinSecretTemp)
                exitCode = Emit(AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.IoError, ShareManagerCommandText.WriteFailed()), wantsJson, resultPath, parsed.Command.Name)
                Return True
            Finally
                stdinSecret = Nothing
            End Try
            RewriteStdinArgToSecretFile(requestArgs, stdinSecretTemp)
            request.Args = requestArgs
        End If

        Try
            ' Item AC: a command of cold start "start" finds a manager or brings one up, and one bound covers the start, the
            ' wait for it and the command itself.
            Dim mayStart As Boolean = (parsed.Command.ColdStart = "start")
            Dim waitBoundMs As Long = Math.Max(CLng(AppCommandsProtocol.CompletionMs(parsed.Command)),
                                               Math.Max(ShareManagerFileCli.ClientWaitBoundMs(parsed),
                                                        ShareManagerRemoteScheduleCli.ClientWaitBoundMs(parsed)))
            Dim deadlineMs As Long = AppCommandsProtocol.MonotonicMs() + waitBoundMs
            ' FMSWIN-0980: a same-user manager in another Windows session already holds the account
            ' connection, and its window is unreachable from here (no cold start can merge it). Answer
            ' that it runs elsewhere instead of starting a second connection for the same device.
            ' This return sits ahead of every StartDetached: the already-running path never starts one.
            If mayStart AndAlso CrossSessionGuard.SameUserCopyInOtherSession() AndAlso
               ColdStartHandOff.Observe(Program.MutexName) = InstanceState.None Then
                exitCode = Emit(AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.Busy,
                                                          ShareManagerCommandText.AlreadyRunningInAnotherSession()),
                                wantsJson, resultPath, parsed.Command.Name)
                Return True
            End If
            Dim startManager As Func(Of Func(Of Boolean)) = ColdStartHandOff.Once(
                Function() ColdStartHandOff.StartDetached(Environment.ProcessPath, Program.TrayFlag, ColdStartHandOff.MarkPlain))
            If mayStart AndAlso Not TryBringUpManager(requestId, wantsJson, startManager, deadlineMs, exitCode, parsed.Command.Name) Then Return True

            Dim outcome As Delivery = Deliver(request)
            While mayStart AndAlso outcome = Delivery.NoTarget AndAlso AppCommandsProtocol.MonotonicMs() < deadlineMs
                ' The manager that held the claim a moment ago has gone (a quit under way). Nothing was written to it, so the
                ' request may still go to the next one.
                Thread.Sleep(RetryPauseMs)
                If Not TryBringUpManager(requestId, wantsJson, startManager, deadlineMs, exitCode, parsed.Command.Name) Then Return True
                outcome = Deliver(request)
            End While
            Select Case outcome
                Case Delivery.NoTarget
                    exitCode = ColdStart(parsed, request, wantsJson, resultPath)
                    Return True
                Case Delivery.OlderCopy
                    exitCode = AnswerOlderCopy(parsed, requestId, target, wantsJson)
                    Return True
                Case Delivery.NoAnswer
                    exitCode = Emit(AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.Timeout,
                                                              ShareManagerCommandText.ForReason(AppCommandReason.Timeout)), wantsJson, Nothing, parsed.Command.Name)
                    Return True
                Case Delivery.Elevation
                    exitCode = Emit(AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.Elevation,
                                                              ShareManagerCommandText.ForReason(AppCommandReason.Elevation)), wantsJson, Nothing, parsed.Command.Name)
                    Return True
            End Select

            Dim replyMs As Integer = If(mayStart, CInt(Math.Max(0L, deadlineMs - AppCommandsProtocol.MonotonicMs())), CInt(Math.Min(CLng(Integer.MaxValue), waitBoundMs)))
            Dim response As AppCommandResponse = WaitForReply(request.ReplyPath, replyMs, requestId)
            If response Is Nothing Then
                response = AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.Timeout, ShareManagerCommandText.ForReason(AppCommandReason.Timeout))
            End If
            exitCode = Emit(response, wantsJson, If(response.Data IsNot Nothing, request.ResultPath, Nothing), parsed.Command.Name)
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
            Dim fileInfo As New FileInfo(path)
            System.IO.FileSystemAclExtensions.SetAccessControl(fileInfo, sec)
        Catch
        End Try
    End Sub

    Private Sub CleanupTempSecret(path As String)
        If String.IsNullOrEmpty(path) Then Return
        Try
            If File.Exists(path) Then
                Dim info As New FileInfo(path)
                If info.Length > 0 AndAlso info.Length <= CommandBounds.MaxSecretBytes Then
                    Dim zeros(CInt(info.Length) - 1) As Byte
                    File.WriteAllBytes(path, zeros)
                End If
                File.Delete(path)
            End If
        Catch
        End Try
    End Sub

    ''' <summary>
    ''' APP-COMMANDS 0.4 item AC, for a command of cold start <c>start</c>. True: a manager is there to take the request,
    ''' started here in the tray as a process of its own when none was. False: <paramref name="exitCode"/> is the answer
    ''' already printed - the manager did not come up, or the bound passed. A manager that was started is never killed.
    ''' </summary>
    Private Function TryBringUpManager(requestId As String, wantsJson As Boolean, startManager As Func(Of Func(Of Boolean)),
                                       deadlineMs As Long, ByRef exitCode As Integer, command As String) As Boolean
        Select Case ColdStartHandOff.EnsureListening(Program.MutexName, startManager, deadlineMs)
            Case HandOffResult.TimedOut
                exitCode = Emit(AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.Timeout,
                                                          ShareManagerCommandText.ForReason(AppCommandReason.Timeout)), wantsJson, Nothing, command)
                Return False
            Case HandOffResult.StartFailed
                exitCode = Emit(AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.[Error], ShareManagerCommandText.Failed()), wantsJson, Nothing, command)
                Return False
        End Select
        Return True
    End Function

    ''' <summary>The answer to a verb whose request found no manager (rule 10, the manifest's <c>coldStart</c>): the verb does
    ''' its work in this process, or says the manager is not running. Returns the exit code.</summary>
    Private Function ColdStart(parsed As AppParsedCommand, request As AppCommandRequest, wantsJson As Boolean, resultPath As String) As Integer
        Select Case parsed.Command.ColdStart
            Case "start"
                ' No instance holds the claim after the start: the command failed (item AC.3).
                Return Emit(AppCommandsProtocol.ReasonResponse(request.RequestId, AppCommandReason.[Error], ShareManagerCommandText.Failed()), wantsJson, Nothing, parsed.Command.Name)
            Case "oneshot"
                Select Case parsed.Command.Name
                    Case "clipboard send", "clipboard get"
                        Return RunClipboardAlone(parsed.Command.Name = "clipboard send", request.RequestId, wantsJson, resultPath, parsed.Command.Name)
                    Case "schedule list"
                        ' Reads the operation files and answers: no tray, no window, no scheduler, nothing runs (ticket L0319).
                        Return Emit(ShareManagerObserve.ScheduleListResponse(request.RequestId), wantsJson,
                                    If(resultPath IsNot Nothing, SafeFullPath(resultPath), Nothing), parsed.Command.Name)
                    Case "schedule history"
                        ' Reads the journal files and answers: no tray, no window, no scheduler, nothing runs (ticket L0345).
                        Return Emit(ShareManagerScheduleCli.ScheduleHistoryResponse(request.RequestId, parsed), wantsJson,
                                    If(resultPath IsNot Nothing, SafeFullPath(resultPath), Nothing), parsed.Command.Name)
                    Case "file received-folder"
                        ' Reads the one setting and answers: no tray, no window, no worker (ticket FMSWIN-0922).
                        Return Emit(ShareManagerObserve.ReceivedFolderResponse(request.RequestId), wantsJson,
                                    If(resultPath IsNot Nothing, SafeFullPath(resultPath), Nothing), parsed.Command.Name)
                    Case "exchange status"
                        ' No manager means no agent and no queue: whether an account is set up, read from disk, state stopped, nothing waiting.
                        Return Emit(ShareManagerObserve.ExchangeStatusResponse(request.RequestId, 0), wantsJson,
                                    If(resultPath IsNot Nothing, SafeFullPath(resultPath), Nothing), parsed.Command.Name)
                    Case Else
                        ' quit with nothing running is done (rule 17).
                        Return Emit(AppCommandsProtocol.DoneResponse(request.RequestId, ShareManagerCommandText.NotStarted()), wantsJson, resultPath, parsed.Command.Name)
                End Select
            Case Else
                Return Emit(AppCommandsProtocol.ReasonResponse(request.RequestId, AppCommandReason.NotRunning,
                                                      ShareManagerCommandText.ForReason(AppCommandReason.NotRunning)), wantsJson, resultPath, parsed.Command.Name)
        End Select
    End Function

    ''' <summary>The clipboard verbs with no manager: the same one action as the desktop shortcut (a tray icon, never the manager,
    ''' the worker or a window), its outcome answered through the standard output and <c>--result</c>.</summary>
    Private Function RunClipboardAlone(isSend As Boolean, requestId As String, wantsJson As Boolean, resultPath As String, command As String) As Integer
        Dim outcome As ShareManagerClipboardOutcome = Nothing
        Program.RunClipboardOneShot(isSend, outcome)
        Dim response As AppCommandResponse = outcome.ToResponse(requestId, outcome.Text)
        Return Emit(response, wantsJson, If(resultPath IsNot Nothing, SafeFullPath(resultPath), Nothing), command)
    End Function

    ''' <summary>An older manager answered 0: it does not know the tag. Rule 2 keeps what it does understand working over the old
    ''' transport (the spelling the program shipped for the same verb); the answer still says it must be restarted (exit 2).</summary>
    Private Function AnswerOlderCopy(parsed As AppParsedCommand, requestId As String, target As String, wantsJson As Boolean) As Integer
        Dim legacy As String = LaunchArguments.LegacyForwardOf(parsed, target)
        If legacy.Length > 0 Then
            Try
                Program.ForwardToRunningInstance(legacy)
            Catch ex As Exception
                AppFileLogger.LogException("App command: forward to an older copy", ex)
            End Try
        End If
        Return Emit(New AppCommandResponse With {.SchemaVersion = AppCommandLines.SchemaVersion, .RequestId = requestId,
                                                 .Status = AppCommandStatus.Failed, .ExitCode = AppExitCode.NotProven,
                                                 .Reason = AppCommandReason.Schema,
                                                 .Message = ShareManagerCommandText.OlderCopy()}, wantsJson, Nothing, parsed.Command.Name)
    End Function

    Private Function SafeFullPath(path As String) As String
        Try
            Return System.IO.Path.GetFullPath(path)
        Catch ex As Exception
            Return path
        End Try
    End Function

    ''' <summary>A manager holds the single-instance mutex. Access denied counts: an elevated manager's DACL excludes this token.</summary>
    Private Function ManagerMutexExists() As Boolean
        Try
            Dim existing As Mutex = Nothing
            If Mutex.TryOpenExisting(Program.MutexName, existing) Then
                existing.Dispose()
                Return True
            End If
            Return False
        Catch ex As UnauthorizedAccessException
            Return True
        Catch ex As Exception
            Return False
        End Try
    End Function

    ''' <summary>Rule 8: the delivery bound is one second for the whole attempt, every send inside it. No message window and no
    ''' mutex is "nothing runs" at once; a mutex without a window yet is a manager still starting, worth another try inside the bound.</summary>
    Private Function Deliver(request As AppCommandRequest) As Delivery
        Dim payload As Byte() = Nothing
        Dim refusal As PayloadRefusal
        Dim watch As Stopwatch = Stopwatch.StartNew()
        ' APP-COMMANDS item Y.1: the issue time of this attempt, so a manager that takes it past the bound does not run it.
        request.Extra = AppCommandsProtocol.CreateRequestExtra(AppCommandsProtocol.GetCallerPid(request),
                                                               AppCommandsProtocol.GetCallerElevated(request),
                                                               AppCommandsProtocol.MonotonicMs())
        If Not CopyDataTransport.TryEncode(AppCommandsProtocol.WriteRequestLine(request), payload, refusal) Then Return Delivery.NoAnswer
        Dim sawWindow As Boolean = False
        Do
            Dim remaining As Integer = CommandBounds.DeliveryMs - CInt(watch.ElapsedMilliseconds)
            If remaining <= 0 Then Exit Do
            Dim hwnd As IntPtr = FindWindowW(Nothing, Program.MessageWindowTitle)
            If hwnd = IntPtr.Zero Then
                If Not sawWindow AndAlso Not ManagerMutexExists() Then Return Delivery.NoTarget
            Else
                sawWindow = True
                Try
                    Dim pid As UInteger = 0
                    GetWindowThreadProcessId(hwnd, pid)
                    If pid <> 0UI Then AllowSetForegroundWindow(CInt(pid))
                Catch ex As Exception
                    ' The window may then stay behind another one; the answer is unaffected.
                End Try
                Dim answer As Integer = SendOnce(hwnd, payload, remaining)
                If answer = 1 Then Return Delivery.Delivered
                If answer = AccessDeniedAnswer Then Return Delivery.Elevation
                If answer = CommandBounds.LateAnswer Then Return Delivery.NoAnswer
                If answer = 0 Then Return Delivery.OlderCopy
            End If
            Thread.Sleep(50)
        Loop
        If Not sawWindow AndAlso Not ManagerMutexExists() Then Return Delivery.NoTarget
        Return Delivery.NoAnswer
    End Function

    ''' <summary>1 = taken by a manager that knows the tag, 0 = answered by one that does not,
    ''' <c>CommandBounds.LateAnswer</c> = taken too late to run, -1 = no answer.</summary>
    Private Function SendOnce(hwnd As IntPtr, payload As Byte(), timeoutMs As Integer) As Integer
        Dim ptr As IntPtr = Marshal.AllocHGlobal(payload.Length + 1)
        Try
            Marshal.Copy(payload, 0, ptr, payload.Length)
            Marshal.WriteByte(ptr, payload.Length, 0)
            Dim cds As New Program.COPYDATASTRUCT With {.dwData = TagPointer, .cbData = payload.Length, .lpData = ptr}
            Dim result As IntPtr = IntPtr.Zero
            Dim sent As Boolean = SendMessageTimeoutW(hwnd, Program.WM_COPYDATA, IntPtr.Zero, cds, SMTO_ABORTIFHUNG,
                                                      CUInt(Math.Max(1, timeoutMs)), result) <> IntPtr.Zero
            If Not sent Then
                If Marshal.GetLastWin32Error() = ErrorAccessDenied Then Return AccessDeniedAnswer
                Return -1
            End If
            If result.ToInt64() = CommandBounds.LateAnswer Then Return CommandBounds.LateAnswer
            Return If(result.ToInt64() = 1L, 1, 0)
        Catch ex As Exception
            Return -1
        Finally
            Marshal.FreeHGlobal(ptr)
        End Try
    End Function

    ''' <summary>The answer in the reply file. An answer whose <c>requestId</c> is empty or is not this request's (APP-COMMANDS 0.2
    ''' item I.3: the receiver could not read the line) is unreadable here: exit 2, never the answer's own code.</summary>
    Private Function WaitForReply(replyPath As String, completionMs As Integer, requestId As String) As AppCommandResponse
        Dim watch As Stopwatch = Stopwatch.StartNew()
        Try
            While watch.ElapsedMilliseconds < completionMs
                If File.Exists(replyPath) Then
                    Try
                        Dim text As String = File.ReadAllText(replyPath, Encoding.UTF8)
                        Dim reply As AppCommandResponse = Nothing
                        If AppCommandsProtocol.TryReadResponse(text, reply) Then
                            If AppCommandsProtocol.IsAnswerTo(reply, requestId) Then Return PublishedMembers(reply)
                            Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.Schema, ShareManagerCommandText.ForReason(AppCommandReason.Schema))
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

    ''' <summary>What this command prints of the manager's answer: the reply members of the contract. The product's extra
    ''' members (truncated, remoteMessage) belong to a remote controller and never reach the local output.</summary>
    Private Function PublishedMembers(reply As AppCommandResponse) As AppCommandResponse
        Return New AppCommandResponse With {
            .SchemaVersion = reply.SchemaVersion, .RequestId = reply.RequestId, .Command = reply.Command, .Status = reply.Status,
            .Verdict = If(String.IsNullOrEmpty(reply.Verdict), Nothing, reply.Verdict), .ExitCode = reply.ExitCode,
            .Reason = reply.Reason, .Message = reply.Message,
            .Data = If(reply.Data IsNot Nothing AndAlso reply.Data.Kind = AppJsonKind.Object, reply.Data, Nothing)}
    End Function

    ''' <summary>Rule 9: the sentence (or with --json the response line) on standard output, the data into --result, and the
    ''' exit code of the answer.</summary>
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
                                                        .ExitCode = AppExitCode.Failed, .Message = ShareManagerCommandText.WriteFailed()}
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

    ''' <summary>A window program has no console of its own: use a redirected standard output/error with UTF-8 without
    ''' BOM when redirected, otherwise attach to the parent's console without changing its code page (rule 9).</summary>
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
